using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace Horde
{
    // Marks over things in the world: buildings you hold or could hold, and, pinned to the edge of the screen when
    // they are out of sight, where the next wave will come from, supply drops and trouble.
    public partial class Hud
    {
        class Mark { public Btn el; public Label text, tag; public VisualElement bar, icon; public Building house; }
        class Pin { public Btn el; public Glyph arrow; public Label text; public Action act; public Vector2 at; }
        int pinsUp;
        Building orderedHouse;
        float orderTime;

        readonly List<Mark> marks = new List<Mark>();
        readonly List<Pin> pins = new List<Pin>();

        void BuildMarks()
        {
            for (int i = 0; i < 20; i++)
            {
                var m = new Mark();
                m.el = Ui.Button(markLayer, "", "mark", () => ClickMark(m));
                m.icon = Ui.Icon(m.el, icons[16], "");
                m.text = Ui.Text(m.el, "", "mark-text name");
                m.tag = Ui.Text(m.el, "", "mark-tag sh");
                m.bar = Ui.Box(m.el, "mark-bar");
                Ui.Show(m.el, false);
                marks.Add(m);
            }
            for (int i = 0; i < 12; i++)
            {
                var p = new Pin();
                p.el = new Btn("", () => { if (p.act != null) p.act(); });
                p.el.AddToClassList("edge-mark");
                markLayer.Add(p.el);
                p.arrow = new Glyph("arrow", 20);
                p.arrow.AddToClassList("edge-arrow");
                p.el.Add(p.arrow);
                p.text = Ui.Text(Ui.Box(p.el, "edge-caption"), "", "edge-text name");
                Ui.Show(p.el, false);
                pins.Add(p);
            }
            BuildSiteMarks();
        }

        // Selected troops go in; with nobody selected, whoever is inside is picked up.
        void ClickMark(Mark m)
        {
            if (m.house == null) return;
            // Charges set: nobody can go in, so open its card, where Disarm is.
            if (m.house.Charged) { ctrl.Pick(m.house); return; }
            var send = new List<Unit>();
            foreach (var u in ctrl.selected) if (u != null && u.Infantry && u.house != m.house && !u.Sheltered) send.Add(u);
            if (send.Count > 0 && m.house.garrison.Count < Building.MaxGarrison)
            {
                if (game.SendIn(m.house, send))
                {
                    orderedHouse = m.house;
                    orderTime = Time.unscaledTime;
                }
            }
            else if (m.house.garrison.Count > 0) ctrl.SelectOnly(new List<Unit>(m.house.garrison));
            else ctrl.Pick(m.house);
        }

        readonly List<Building> near = new List<Building>();

        // The part of the screen the marks may use, in units: clear of the bars. On a phone that is everything
        // between the top bar and whatever has the bottom edge (the strip, an order row, a drawer or a card);
        // the map and the alert pills are kept clear of separately (Blocked, Clear).
        Rect Field()
        {
            float top = Ui.Shown(coach) || Ui.Shown(banner) ? 1f : 0f;
            if (!Ui.Compact) return Rect.MinMaxRect(Margin + 70, 140 + top * 50, Ui.Size.x - Margin - 70, Ui.Size.y - 262);
            float w = Ui.Size.x - Ui.Safe.x - Ui.Safe.y, h = Ui.Size.y - Ui.Safe.z - Ui.Safe.w, low = h - 56f;
            Rect b = bottom.worldBound;
            if (!float.IsNaN(b.yMin) && b.height > 1f) low = Mathf.Min(low, b.yMin - Ui.Safe.z - 4f);
            return Rect.MinMaxRect(8f, 40f + (stack.visible ? top * 44f : 0f), w - 8f, Mathf.Max(120f, low));
        }

        void UpdateMarks()
        {
            if (game.Held) { markLayer.visible = false; return; }
            markLayer.visible = true;
            float orderAge = Time.unscaledTime - orderTime;
            if (orderAge >= 0.45f) orderedHouse = null;
            bool foot = false;
            Vector3 at = Vector3.zero;
            int c = 0, n = 0;
            foreach (var u in ctrl.selected) if (u != null && u.Infantry && !u.dead && !u.OnRoof) { foot = true; at += u.Drawn; c++; }
            if (c > 0) at /= c;
            near.Clear();
            foreach (var b in game.city.buildings)
            {
                if (b.destroyed) continue;
                // Occupied buildings always say so; empty ones only near the troops you could send.
                bool flare = game.rescue != null && game.rescue.house == b || b.Charged;
                if (b == orderedHouse || b.garrison.Count > 0 || flare || (foot && ctrl.mode == OrderMode.None && game.rig.distance < 150f && (b.center - at).magnitude < 34f + b.Radius)) near.Add(b);
            }
            near.Sort((x, y) => (y.Charged || y.garrison.Count > 0).CompareTo(x.Charged || x.garrison.Count > 0) * 1000 + (x.center - at).sqrMagnitude.CompareTo((y.center - at).sqrMagnitude));
            int free = 0;
            foreach (var b in near)
            {
                if (n >= marks.Count) break;
                bool held = b.garrison.Count > 0;
                var m = marks[n];
                // A building with charges on it has its countdown low on the wall, where it is in view.
                Vector3 sp = game.cam.WorldToScreenPoint(b.center + Vector3.up * (b.Charged ? 4f : b.height + 2.5f));
                if (sp.z < 0) continue;
                Vector2 p = Local(sp);
                var f0 = Field();
                if (p.x < f0.xMin || p.x > f0.xMax || p.y < f0.yMin || p.y > f0.yMax + (Ui.Compact ? 0 : 60) || Blocked(p)) continue;
                if (!held && !b.Charged && b != orderedHouse && ++free > 5) continue;
                n++;
                m.house = b;
                Ui.Show(m.el, true);
                m.el.style.translate = new Translate(p.x, p.y);
                Ui.Set(m.text, b.garrison.Count + " / " + Building.MaxGarrison);
                m.text.style.color = held ? Bone : Dim;
                float f = Mathf.Clamp01(b.door / Building.DoorHp);
                bool sos = game.rescue != null && game.rescue.house == b;
                string tag = held && f < 0.98f ? L.F("DOOR {0}%", Mathf.CeilToInt(f * 100))
                    : sos ? L.F("SURVIVORS  {0} s", Mathf.CeilToInt(game.rescue.life))
                    : held && !b.searched ? L.F("SEARCHING {0}%", Mathf.FloorToInt(b.search * 100))
                    : held ? "" : b.searched ? L.T("OCCUPY") : L.F("SEARCH  +{0}", b.loot);
                // Charges set: the countdown, and a red bar running out.
                if (b.Charged) { tag = L.T("CHARGES SET"); f = b.fuse / Game.ChargeFuse; Ui.Set(m.text, L.F("{0} s", Mathf.CeilToInt(b.fuse))); m.text.style.color = Red; }
                Ui.Show(m.icon, !b.Charged);
                // Keep the acknowledgement on the building as visible marks are recycled.
                bool acknowledged = b == orderedHouse && !b.Charged;
                if (acknowledged) m.text.style.color = Green;
                float pulse = acknowledged && !Ui.Calm ? Mathf.Clamp01(1f - orderAge / 0.28f) : 0f;
                m.icon.style.scale = new Scale(Vector3.one * (1f + 0.35f * pulse * pulse));
                Ui.Set(m.tag, tag);
                m.tag.style.color = held && f < 0.98f || sos || b.Charged ? Red : held ? Green : Amber;
                m.bar.style.width = held || b.Charged ? 82f * f : 0f;
                m.bar.style.backgroundColor = b.Charged ? Red : Color.Lerp(Red, Green, f);
            }
            for (int i = n; i < marks.Count; i++) Ui.Show(marks[i].el, false);

            int k = 0;
            foreach (var push in game.pushes)
            {
                if (game.waveActive && push.left <= 0) continue;
                float wait = game.waveActive ? push.start - game.waveClock : game.waveTimer + push.start;
                string label = wait > 0.5f ? L.F("{0}  {1} s", L.T(push.side), Mathf.CeilToInt(wait)) : L.F("{0}  {1} more", L.T(push.side), push.left);
                k = PinAt(k, push.at, label, Red, 0, push.at);
            }
            if (game.waveActive && game.breakerUp) k = PinAt(k, game.breakerAt, L.T("BREAKERS"), Red, 0, game.breakerAt);
            k = StragglerPins(k);
            if (game.rescue != null) k = PinAt(k, game.rescue.house.center, L.F("SURVIVORS  {0} s", Mathf.CeilToInt(game.rescue.life)), Green, 4, game.rescue.house.center);
            for (int i = 0; i < game.dropPoints.Count; i++)
            {
                Vector3 d = game.dropPoints[i];
                k = PinAt(k, d, L.F("SUPPLY +{0}   {1} s", Game.CratePay, Mathf.CeilToInt(game.DropLife(i))), Amber, 1, d);
            }
            foreach (var a in game.alarms) k = PinAt(k, a.pos, a.text, Red, 2, a.pos, a.site);
            if (game.hasRally) k = PinAt(k, game.rally, L.T("RALLY"), Green, 3, game.rally);
            for (int i = k; i < pins.Count; i++) Ui.Show(pins[i].el, false);
            pinsUp = k;
            UpdateSiteMarks();
        }

        // On a phone a building's badge and a pin held at the top of the field often land on the same spot: the pin
        // steps aside, to whichever side of the badge has room.
        void Dodge(Vector2 p, bool named)
        {
            float half = named ? 70f : 52f;
            Rect badge = Rect.MinMaxRect(p.x - half, p.y - (named ? 62f : 44f), p.x + half, p.y - 6f);
            Rect f = Field();
            for (int i = 0; i < pinsUp; i++)
            {
                var pin = pins[i];
                Vector2 q = pin.at;
                if (!Rect.MinMaxRect(q.x - 46f, q.y - 21f, q.x + 46f, q.y + 44f).Overlaps(badge)) continue;
                float left = badge.xMin - 48f, right = badge.xMax + 48f;
                q.x = q.x < p.x && left > f.xMin + 30f || right > f.xMax - 30f ? left : right;
                pin.at = q;
                pin.el.style.translate = new Translate(q.x, q.y);
            }
        }

        Vector2 Local(Vector3 screen) { return Ui.ToPanel(screen) - new Vector2(Ui.Safe.x, Ui.Safe.z); }

        // "+N" where a big score was made (a multikill, a clean wave, a brute stopped short): it rises and fades.
        class ScorePop { public Label el; public Vector3 at; public float life; }
        readonly List<ScorePop> pops = new List<ScorePop>();
        const float PopLife = 1.3f;

        public void Pop(Vector3 at, string pts, string what)
        {
            ScorePop p = null;
            foreach (var q in pops) if (q.life <= 0) { p = q; break; }
            if (p == null)
            {
                if (pops.Count >= 8) { p = pops[0]; foreach (var q in pops) if (q.life < p.life) p = q; }
                else { p = new ScorePop { el = Ui.Text(markLayer, "", "score-pop num amber sh") }; pops.Add(p); }
            }
            p.at = at;
            p.life = PopLife;
            Ui.Set(p.el, pts + "  <size=70%>" + what + "</size>");
            Ui.Show(p.el, true);
        }

        void UpdatePops(float dt)
        {
            for (int i = 0; i < pops.Count; i++)
            {
                var p = pops[i];
                if (p.life <= 0) continue;
                p.life -= dt;
                Vector3 sp = game.cam.WorldToScreenPoint(p.at);
                if (p.life <= 0 || sp.z < 0) { p.life = 0; Ui.Show(p.el, false); continue; }
                float k = 1f - p.life / PopLife;
                Vector2 l = Local(sp);
                p.el.style.left = l.x - 80f;
                p.el.style.top = l.y - 30f - 40f * k;
                p.el.style.opacity = k < 0.7f ? 1f : (1f - k) / 0.3f;
            }
        }

        public void MultChanged(bool up) { multUp = up; multFlash = 0.7f; MultCallout(up); }

        int PinAt(int k, Vector3 world, string text, Color ink, int kind, Vector3 target, Structure site = null)
        {
            if (k >= pins.Count) return k;
            Vector3 sp = game.cam.WorldToScreenPoint(world + Vector3.up * 2f);
            Vector2 p = Local(sp);
            var f = Field();
            // On a phone a pin is held a whole pin's size inside the field, so its arrow and words stay off the
            // top bar, a banner and whatever has the bottom edge.
            if (Ui.Compact) f = Rect.MinMaxRect(f.xMin + 30f, f.yMin + 22f, f.xMax - 30f, Mathf.Max(f.yMin + 60f, f.yMax - 24f));
            Vector2 mid = f.center;
            if (sp.z < 0) p = mid - (p - mid) * 50f;
            bool off = !f.Contains(p);
            if (off && kind == 3) return k;
            float turn = 180f;
            if (off)
            {
                Vector2 d = p - mid;
                float s = Mathf.Min(f.width * 0.5f / Mathf.Max(0.01f, Mathf.Abs(d.x)), f.height * 0.5f / Mathf.Max(0.01f, Mathf.Abs(d.y)));
                p = Clear(mid + d * s);
                turn = Mathf.Atan2(d.x, -d.y) * Mathf.Rad2Deg;
            }
            // The NEXT line covers the top of the field: a pin under it steps down below it, so a wave's mark is not
            // hidden by the line telling you to get ready for it.
            if (coachUp)
            {
                Rect c = Covered(coach);
                if (c.height > 1f && p.x > c.xMin - 60f && p.x < c.xMax + 60f && p.y > c.yMin - 28f && p.y < c.yMax + 20f) p.y = c.yMax + 30f;
            }
            // Two pins on one spot (a crate by the survivors' building, a gate behind a crate) would print their words
            // over each other: the later one steps down below the earlier. The test is a little tighter than the step,
            // so a step whose sum rounds down still clears the pin and the loop always ends.
            for (int i = 0; i < k; i++)
            {
                Vector2 q = pins[i].at;
                if (Mathf.Abs(q.x - p.x) < 110f && Mathf.Abs(q.y - p.y) < 33.5f) { p.y = q.y + 34f; i = -1; }
            }
            var pin = pins[k];
            Ui.Show(pin.el, true);
            pin.at = p;
            pin.el.style.translate = new Translate(p.x, p.y);
            pin.arrow.style.rotate = new Rotate(turn);
            pin.arrow.Ink(ink);
            Ui.Set(pin.text, text);
            pin.text.style.color = Color.Lerp(ink, Color.white, 0.28f);
            float beat = kind == 2 || kind == 0 && !game.waveActive ? 0.72f + 0.28f * Mathf.Sin(Time.unscaledTime * (kind == 2 ? 9f : 3.5f)) : 1f;
            pin.arrow.style.opacity = Ui.Calm ? 1f : beat;
            pin.act = () =>
            {
                game.sfx.Ui(game.sfx.click, 0.5f);
                if (kind == 1) ctrl.Fetch(target);
                else game.rig.MoveTo(target);
                // A building of yours under attack: its card opens too, with Repair on it.
                if (site != null && !site.dead && game.state == GameState.Playing) { ctrl.ClearSelection(); ctrl.Pick(site); refresh = 0; }
            };
            return k + 1;
        }
    }
}
