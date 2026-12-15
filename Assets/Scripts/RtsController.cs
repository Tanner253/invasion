using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
using UnityEngine.InputSystem.EnhancedTouch;
using UnityEngine.Rendering;

namespace Horde
{
    public enum OrderMode { None, Build, Airstrike, Gunship, Spectre, Rally }
    public enum TouchTool { None, Box, Line }

    // What a mouse, a keyboard or fingers do: picking squads, sending them, drawing lines of men or of wall, and
    // aiming support. A mouse gives orders with its right button. Fingers move the view; a tap picks, and with
    // something picked a tap sends it; a drag from a soldier sends him with an arrow; a finger held still on the
    // ground and then dragged draws a box; a finger held on a soldier adds his squad; on a building, opens its card.
    public partial class RtsController : MonoBehaviour
    {
        public readonly List<Unit> selected = new List<Unit>();
        public readonly List<Structure> picked = new List<Structure>();
        public Building house;
        public OrderMode mode;
        public StructType placing;
        public TouchTool tool;
        public Vector2 pointer;
        public string tip, touchTip;
        public bool tipBad, didMove;
        // The groups a phone has chips for: the same lists Shift and Alt with 1 to 3 use.
        public const int PhoneGroups = 3;
        const float HoldTime = 0.35f;

        Game game;
        float lastClickT, lastGroupT;
        Unit lastClicked;
        int lastGroup = -1;
        public const int Groups = 9;
        readonly List<Unit>[] groups = new List<Unit>[Groups];

        public void Init(Game g)
        {
            game = g;
            ghostOk = Mats.Alpha(null, Palette.A(Palette.Accent, 0.06f));
            ghostBad = Mats.Alpha(null, Palette.A(Palette.Danger, 0.09f));
            softOk = Mats.Alpha(null, Palette.A(Palette.Accent, 0.04f));
            softBad = Mats.Alpha(null, Palette.A(Palette.Danger, 0.05f));
            markMat = Mats.Unlit(Palette.Good, 1.5f);
            ringMat = Mats.Unlit(Palette.Accent, 1.3f);
        }

        // ---- what is picked ----------------------------------------------------------------------

        public int Foot { get { int n = 0; foreach (var u in selected) if (u != null && u.Infantry && !u.dead && !u.Sheltered) n++; return n; } }

        void Select(Unit u, bool add)
        {
            if (!add) ClearSelection();
            if (u == null || u.dead || selected.Contains(u)) return;
            selected.Add(u);
            u.SetSelected(true);
            game.didSelect = true;
        }

        void SelectSquad(Unit u, bool add)
        {
            if (!add) ClearSelection();
            foreach (var o in game.units) if (o.squad == u.squad && !o.dead) Select(o, true);
        }

        public void SelectOnly(List<Unit> us)
        {
            ClearSelection();
            Unpick();
            foreach (var u in us) Select(u, true);
        }

        public void SelectAll()
        {
            if (mode != OrderMode.None) Cancel();
            ClearSelection();
            Unpick();
            foreach (var u in game.units) Select(u, true);
            game.sfx.Ui(game.sfx.click, 0.35f, 1.3f);
        }

        public void SelectType(UnitType t)
        {
            var k = Keyboard.current;
            bool add = k != null && k.shiftKey.isPressed;
            if (mode != OrderMode.None) Cancel();
            if (!add) ClearSelection();
            Unpick();
            foreach (var u in game.units) if (u.type == t) Select(u, true);
            game.sfx.Ui(game.sfx.click, 0.35f, 1.3f);
        }

        public void JumpTo(UnitType t)
        {
            scratch.Clear();
            foreach (var u in game.units) if (u.type == t && !u.dead) scratch.Add(u);
            CentreOn(scratch);
        }

        readonly List<Unit> scratch = new List<Unit>();

        // The view goes to the one of them nearest their middle: the middle of two squads at opposite ends of town is
        // an empty street.
        public void CentreOn(List<Unit> set)
        {
            Vector3 c = Vector3.zero;
            int n = 0;
            foreach (var u in set) if (u != null && !u.dead) { c += u.transform.position; n++; }
            if (n == 0) return;
            c /= n;
            Unit best = null;
            float bd = float.MaxValue;
            foreach (var u in set)
            {
                if (u == null || u.dead) continue;
                float d = (u.transform.position - c).sqrMagnitude;
                if (d < bd) { bd = d; best = u; }
            }
            game.rig.MoveTo(best.transform.position);
        }

        // A kind added to what is picked, or taken out of it if all of them are in.
        public void ToggleType(UnitType t)
        {
            if (mode != OrderMode.None) Cancel();
            Unpick();
            bool all = true;
            int n = 0;
            foreach (var u in game.units) if (u.type == t && !u.dead) { n++; if (!u.selected) all = false; }
            if (n == 0) return;
            if (all)
            {
                for (int i = selected.Count - 1; i >= 0; i--)
                    if (selected[i] != null && selected[i].type == t) { selected[i].SetSelected(false); selected.RemoveAt(i); }
            }
            else foreach (var u in game.units) if (u.type == t) Select(u, true);
            game.sfx.Ui(game.sfx.click, 0.4f, all ? 0.9f : 1.5f);
        }

        // Everyone standing about with nothing to do; centred, the view goes to the one nearest the middle of it.
        public void SelectIdle(bool centre)
        {
            if (mode != OrderMode.None) Cancel();
            ClearSelection();
            Unpick();
            foreach (var u in game.units) if (u.Idle) Select(u, true);
            game.sfx.Ui(game.sfx.click, 0.35f, 1.3f);
            if (!centre || selected.Count == 0) return;
            Vector3 mid = game.rig.transform.position;
            Unit best = null;
            float bd = float.MaxValue;
            foreach (var u in selected)
            {
                float d = (u.transform.position - mid).sqrMagnitude;
                if (d < bd) { bd = d; best = u; }
            }
            game.rig.MoveTo(best.transform.position);
        }

        // The control groups, for the chips.
        public List<Unit> Group(int i)
        {
            var g = groups[i];
            if (g != null) g.RemoveAll(u => u == null || u.dead);
            return g;
        }

        // A man has just died: the words for it if he was the last of a numbered group or of the picked troops, or null.
        public string LastOf(Unit u)
        {
            for (int i = 0; i < groups.Length; i++)
                if (groups[i] != null && groups[i].Contains(u) && !groups[i].Exists(o => o != null && !o.dead)) return L.F("Group {0} lost", i + 1);
            return selected.Contains(u) && !selected.Exists(o => o != null && !o.dead) ? L.T("Squad lost") : null;
        }

        public void SetGroup(int i) { groups[i] = new List<Unit>(selected); }
        public void ClearGroup(int i) { groups[i] = null; }

        public int FreeGroup()
        {
            for (int i = 0; i < PhoneGroups; i++) { var g = Group(i); if (g == null || g.Count == 0) return i; }
            return -1;
        }

        public void ClearSelection()
        {
            foreach (var u in selected) if (u != null) u.SetSelected(false);
            selected.Clear();
        }

        public void ClearAll()
        {
            ClearSelection();
            Unpick();
            tool = TouchTool.None;
        }

        public void Pick(Structure s)
        {
            Unpick();
            picked.AddRange(game.Run(s));
        }

        Structure lastSite;
        float lastSiteT;

        // A building of yours picked, or on a second click or tap within a moment every finished one of its kind
        // (the card trains at whichever of them is least busy).
        void PickSite(Structure s)
        {
            bool dbl = s.works != null && s != game.hq && lastSite != null && lastSite.type == s.type && Time.unscaledTime - lastSiteT < 0.35f;
            lastSite = s;
            lastSiteT = Time.unscaledTime;
            Pick(s);
            if (!dbl) return;
            lastSite = null;
            foreach (var o in game.structures)
                if (o != s && o.type == s.type && !o.dead && o.works != null && o.works.Done) picked.Add(o);
            if (picked.Count > 1) game.hud.Toast(s.type == StructType.Barracks ? L.F("All {0} {1} picked: each order goes to the least busy", picked.Count, L.T(s.works.spec.name)) : L.F("All {0} {1}s picked: each order goes to the least busy", picked.Count, L.T(s.works.spec.name)));
        }

        public void Pick(Building b)
        {
            Unpick();
            house = b;
        }

        public void Unpick()
        {
            picked.Clear();
            house = null;
            removeAsked = -9f;
        }

        // Removing a run of more than one wall or gun asks once: the first press (Remove on the card, or Delete) arms
        // it for three seconds and the second removes. One piece still goes at once.
        float removeAsked = -9f;
        public bool RemoveArmed { get { return picked.Count > 1 && Time.unscaledTime - removeAsked < 3f; } }

        public void RemovePicked()
        {
            if (picked.Count == 0 || picked[0].type == StructType.HQ || picked[0].type == StructType.Fob || picked[0].works != null) return;
            if (picked.Count > 1 && !RemoveArmed)
            {
                removeAsked = Time.unscaledTime;
                game.sfx.Ui(game.sfx.click, 0.5f, 0.7f);
                return;
            }
            game.OrderPieces(Op.Remove, picked);
            Unpick();
        }

        // Z, or UNDO on the placing strip. It says so when there is nothing to take back.
        public void UndoLast()
        {
            if (game.CanUndo) { game.Do(Op.Undo); return; }
            game.sfx.Ui(game.sfx.deny, 0.4f);
            game.hud.Toast(L.T("Nothing to undo"));
        }

        // ---- modes -------------------------------------------------------------------------------

        bool aimed;
        Vector3 aim;
        float aimYaw, wallYaw;

        public void Cancel()
        {
            mode = OrderMode.None;
            tool = TouchTool.None;
            boxing = lining = rightDown = laying = false;
            aimed = false;
            siteAimed = false;
            rallyFor = null;
            tip = null;
            game.hud.SetSelectionBox(false, Vector2.zero, Vector2.zero);
            HideGhosts();
            ShowSlots(false);
        }

        // Something is in hand: a thing being placed or aimed, an order being drawn, a finger down or a mouse button
        // held. The draft does not open under it.
        public bool Busy
        {
            get
            {
                if (mode != OrderMode.None || boxing || rightDown || laying) return true;
                if (UseTestFingers) return TestFingers.Count > 0;
                var m = Mouse.current;
                if (m != null && (m.leftButton.isPressed || m.rightButton.isPressed)) return true;
                var ts = Touchscreen.current;
                if (ts != null) foreach (var t in ts.touches) if (t.press.isPressed) return true;
                return false;
            }
        }

        public void SetTool(TouchTool t)
        {
            var want = tool == t ? TouchTool.None : t;
            if (mode != OrderMode.None) Cancel();
            tool = want;
        }

        public void Place(StructType t)
        {
            bool off = mode == OrderMode.Build && placing == t;
            Cancel();
            Unpick();
            if (off) return;
            // Not unlocked yet: say what it needs and show where that is in the tech tree.
            string need = game.SiteNeeds(t, false);
            if (need != null)
            {
                game.sfx.Ui(game.sfx.deny, 0.5f);
                game.hud.Toast(need);
                game.hud.OpenTech(true, Hud.TechFor(t));
                return;
            }
            mode = OrderMode.Build;
            placing = t;
            if (SiteSpec.Placeable(t)) StartSite();
        }

        public void SetMode(OrderMode m)
        {
            bool off = mode == m;
            Cancel();
            if (off) return;
            mode = m;
            aimYaw = Mathf.Round(game.rig.yaw / 45f) * 45f;
        }

        public bool CanTurn { get { return mode == OrderMode.Airstrike || mode == OrderMode.Build && (StructSpec.Of(placing).wall || Siting); } }
        public bool NeedsConfirm { get { return Ui.Touch && (aimed && (mode == OrderMode.Airstrike || mode == OrderMode.Gunship || mode == OrderMode.Spectre) || Siting && siteAimed); } }

        public void Turn()
        {
            if (mode == OrderMode.Airstrike) aimYaw = Mathf.Repeat(aimYaw + 45f, 180f);
            else if (Siting) { siteRot = (siteRot + 1) & 3; siteDirty = true; }
            else wallYaw = Mathf.Repeat(wallYaw + 45f, 180f);
            game.sfx.Ui(game.sfx.click, 0.4f, 1.2f);
        }

        // A call being aimed (airstrike, gunship, AC-130), whether a spot has been touched for it, what it costs and
        // whether it could go now: the phone's strip keeps CONFIRM in place for all of the aim and shows these on it.
        public bool IsCall { get { return mode == OrderMode.Airstrike || mode == OrderMode.Gunship || mode == OrderMode.Spectre; } }
        public bool Aimed { get { return aimed; } }
        public int CallPrice { get { return mode == OrderMode.Airstrike ? game.AirstrikePrice : mode == OrderMode.Gunship ? game.GunshipPrice : game.SpectrePrice; } }
        public bool CallReady
        {
            get
            {
                float wait = mode == OrderMode.Airstrike ? game.airstrikeReady : mode == OrderMode.Gunship ? game.gunshipReady : game.spectreReady;
                bool busy = mode == OrderMode.Airstrike ? game.airstrikeBusy : mode == OrderMode.Gunship ? game.gunship != null : game.spectre != null;
                return wait <= 0 && !busy && game.supply >= CallPrice;
            }
        }

        public void Confirm()
        {
            if (Siting) { if (siteAimed) BuildSite(false); return; }
            if (!aimed) { if (IsCall) game.sfx.Ui(game.sfx.deny, 0.4f); return; }
            Call();
        }

        public string Prompt
        {
            get
            {
                bool t = Ui.Touch;
                if (t && laying && !string.IsNullOrEmpty(tip)) return tip;
                switch (mode)
                {
                    case OrderMode.Build:
                        if (Siting) return SitePrompt;
                        // What one piece costs comes first, so a line can be planned against the supply.
                        string each = StructSpec.Of(placing).wall ? L.F("{0}  {1} a piece.", L.T(StructSpec.Of(placing).name), Game.PriceOf(placing)) + "  " : L.T(StructSpec.Of(placing).name) + "  " + Game.PriceOf(placing) + ".  ";
                        if (StructSpec.Of(placing).wall) return each + (t ? L.T("Drag to draw a line. Two fingers move the view.") : L.T("Click, or drag to draw a line."));
                        return each + (placing == StructType.Fob ? (t ? L.T("Touch open ground or rubble.") : L.T("Click open ground or rubble.")) : t ? L.T("Touch where it should go.") : L.T("Click where it should go."));
                    // Once a spot is touched the strip says what each button will do: CONFIRM is the one that spends.
                    case OrderMode.Airstrike:
                        if (t && aimed) return L.T("Drag to move, TURN to swing, CONFIRM to call.") + (game.up.safe ? "" : L.T(" Hurts your own men in the line."));
                        return t ? L.T("Touch where the bombs should fall.") : L.T("Click to call it. Hold and drag to turn the line.");
                    case OrderMode.Gunship: return t && aimed ? L.T("Drag to move, CONFIRM to call.") : t ? L.T("Touch where it should hunt.") : L.T("Click where it should hunt.");
                    case OrderMode.Spectre: return t && aimed ? L.T("Drag to move, CONFIRM to take the guns.") : t ? L.T("Touch where to begin.") : L.T("Click where to begin. You can fly anywhere from there.");
                    case OrderMode.Rally:
                        if (rallyFor != null) return t ? L.F("Tap where new men from the {0} should go. On a building they go in; on a soldier they join him.", L.T(rallyFor.works.spec.name)) : L.F("Click where new men from the {0} should go. On a building they go in; on a soldier they join him.", L.T(rallyFor.works.spec.name));
                        return t ? L.T("Touch where new troops should go.") : L.T("Click where new troops should go.");
                }
                return "";
            }
        }

        void Call()
        {
            // Asked for here, sent as an order: the simulation says no (with its reason) if it cannot be.
            var m = mode;
            bool ok = !tipBad && game.CallNeeds(m, false) == null;
            if (ok && m == OrderMode.Airstrike) game.OrderStrike(aim, Quaternion.Euler(0, aimYaw, 0) * Vector3.right);
            else if (ok && m == OrderMode.Gunship) game.OrderAt(Op.Gunship, aim);
            else if (ok && m == OrderMode.Spectre) game.OrderSpectre(aim, game.rig.yaw);
            if (ok) { game.didCall = true; Cancel(); }
            else game.sfx.Ui(game.sfx.deny, 0.4f);
        }

        // ---- every frame -------------------------------------------------------------------------

        void Update()
        {
            if (game == null) return;
            var k = Keyboard.current;
            // The page's own screen over the game (Overlay "1"): its keys and clicks are not ours.
            if (game.state == GameState.Title || game.spectre != null || Game.Covered) { DropDrags(); Stale(); return; }
            tip = null;
            tipBad = false;
            if (k != null) Keys(k);
            // The opening film too: a finger held to skip it would otherwise land on whatever the film's camera shows.
            if (game.state != GameState.Playing || game.Held || Intro.Running)
            {
                DropDrags();
                HideGhosts();
                ShowSlots(false);
                fingers.Clear();
                gesture = Gesture.None;
                Stale();
                return;
            }
            // A call that locked again while it was being aimed (its tower sold or lost) is put away, with the reason.
            if (IsCall)
            {
                string why = game.CallNeeds(mode, false);
                if (why != null) { Cancel(); game.sfx.Ui(game.sfx.deny, 0.5f); game.hud.Toast(why); }
            }
            for (int i = picked.Count - 1; i >= 0; i--) if (picked[i].dead) picked.RemoveAt(i);
            if (house != null && house.destroyed && !house.rubble) house = null;
            for (int i = selected.Count - 1; i >= 0; i--) if (selected[i] == null || selected[i].dead) selected.RemoveAt(i);
            if (Ui.Touch)
            {
                // No pointer hovers on a touch screen; and a building being placed is drawn every frame, so it shows
                // as soon as its card is picked and follows each tap, not only while a finger drags it.
                hoverSite = null;
                UpdateTouch();
                if (Siting) DrawSite();
            }
            else if (Mouse.current != null) UpdateMouse(Mouse.current, k);
            ShowPicked();
            ShowGoals();
            // On a touch screen a picked man's ring is at least 14 CSS px across, however far out the view is.
            if (selected.Count > 0)
            {
                float perMetre = Screen.height / (2f * Mathf.Max(1f, game.rig.distance) * Mathf.Tan(15f * Mathf.Deg2Rad)) / Ui.Dpr;
                float rk = Ui.Touch ? Mathf.Max(1f, 14f / (1.42f * perMetre)) : 1f;
                foreach (var u in selected) if (u != null) u.RingScale(rk);
            }
        }

        // C: the idle troops, and the view to them. With none it says so and leaves whoever is picked alone.
        void PickIdle()
        {
            foreach (var u in game.units) if (u.Idle) { SelectIdle(true); return; }
            game.hud.Toast(L.T("No idle troops"));
        }

        float lastAll = -1f;
        KeyControl[] digits;

        void Keys(Keyboard k)
        {
            // Ctrl belongs to the browser (Ctrl+P prints, Ctrl+R reloads, Ctrl+F finds, Ctrl+L, Ctrl+1 changes tab):
            // with it held no game key acts, but Ctrl and a number, which stores a group as it does in other games.
            bool ctrlKey = k.ctrlKey.isPressed, pause = k.pKey.wasPressedThisFrame && !ctrlKey;
            if (k.escapeKey.wasPressedThisFrame || pause)
            {
                if (game.state != GameState.Playing || pause) game.AskPause();
                else if (game.Drafting) { game.Do(Op.Later); game.OpenDraft(false); }
                else if (game.techOpen) game.hud.OpenTech(false);
                else if (mode != OrderMode.None) Cancel();
                else if (Trainer != null && Trainer.works.queue.Count > 0) game.Do(Op.Unqueue, Trainer.id, Trainer.works.queue.Count - 1);
                else if (picked.Count > 0 || house != null) Unpick();
                else game.AskPause();
            }
            if (game.state != GameState.Playing) return;
            // No game keys during the opening film: Space held is how it is skipped, and Space calls the wave.
            if (Intro.Running) return;
            if (digits == null) digits = new[] { k.digit1Key, k.digit2Key, k.digit3Key, k.digit4Key, k.digit5Key, k.digit6Key, k.digit7Key, k.digit8Key, k.digit9Key, k.digit0Key, k.minusKey, k.equalsKey };
            if (ctrlKey)
            {
                if (!game.Held) for (int i = 0; i < 9; i++) if (digits[i].wasPressedThisFrame) StoreGroup(i);
                return;
            }
            if (game.Drafting)
            {
                // The same digits train troops and take deck cards, and the draft opens by itself: its keys wait until
                // the cards have been up a moment, and a digit down before then (held, or still being tapped) puts
                // that moment off, so every digit has been let go since the cards went up. In co-op the fight goes
                // on under the cards, so the other keys still work there.
                bool coop = game.mode == Mode.Coop;
                if (!game.hud.DraftReady)
                {
                    bool down = false;
                    for (int i = 0; i < 3; i++) if (digits[i].isPressed) { game.hud.DraftHold(0.4f); down = true; }
                    if (!coop || down) return;
                }
                else
                {
                    for (int i = 0; i < 3; i++) if (digits[i].wasPressedThisFrame) { game.hud.Take(i); return; }
                    if (!coop) return;
                }
            }
            // Y: the tech tree, open or shut (T stays the cutaway key).
            if (k.yKey.wasPressedThisFrame) { game.hud.OpenTech(!game.techOpen); return; }
            if (game.techOpen) return;
            if (k.rKey.wasPressedThisFrame) { if (CanTurn) Turn(); else game.hud.OpenDeck(0, true); }
            if (k.bKey.wasPressedThisFrame) game.hud.OpenDeck(1, true);
            if (k.vKey.wasPressedThisFrame) game.hud.OpenDeck(2, true);
            if (k.lKey.wasPressedThisFrame) game.CycleSpeed();
            if (k.tabKey.wasPressedThisFrame) game.rig.ToggleStreet();
            if (k.tKey.wasPressedThisFrame) game.cutawayAll = !game.cutawayAll;
            if (k.spaceKey.wasPressedThisFrame) { game.didCall = true; game.Do(Op.Wave); }
            // M: a mark on the ground under the pointer, for the other players (and the player himself).
            if (k.mKey.wasPressedThisFrame && game.GroundPoint(pointer, out Vector3 mark)) game.OrderAt(Op.Ping, mark);
            if (k.xKey.wasPressedThisFrame) StopAll();
            if (k.gKey.wasPressedThisFrame) FallBack();
            if (k.zKey.wasPressedThisFrame) UndoLast();
            if (k.fKey.wasPressedThisFrame)
            {
                SelectAll();
                if (Time.unscaledTime - lastAll < .35f) CentreOn(selected);
                lastAll = Time.unscaledTime;
            }
            if (k.cKey.wasPressedThisFrame) PickIdle();
            if (k.hKey.wasPressedThisFrame) game.rig.Home();
            if (k.jKey.wasPressedThisFrame) game.hud.FocusWave();
            // ` (left of 1): the next building with nothing to train.
            if (k.backquoteKey.wasPressedThisFrame) game.hud.NextIdleSite();
            if (k.deleteKey.wasPressedThisFrame) RemovePicked();
            // Debug keys are for desktop testing only; the wave-100 jump is too heavy for a browser.
            if (Application.platform != RuntimePlatform.WebGLPlayer && game.mode == Mode.Solo)
            {
                if (k.f10Key.wasPressedThisFrame) { game.autopilot = !game.autopilot; game.hud.Toast(game.autopilot ? L.T("Autopilot on") : L.T("Autopilot off")); }
                if (k.f9Key.wasPressedThisFrame) game.DebugWave(100, 13000);
            }
            // 1 to 0, then - and = for the eleventh and twelfth card (the BUILD drawer has twelve).
            for (int i = 0; i < digits.Length; i++)
            {
                if (!digits[i].wasPressedThisFrame) continue;
                // Numbers take cards. Shift stores a group, Alt recalls it: in a browser Ctrl with a number changes tab.
                if (i < 9 && k.shiftKey.isPressed) StoreGroup(i);
                else if (k.altKey.isPressed) { if (i < 9) Recall(i); }
                else game.hud.DeckKey(i);
            }
        }

        // Shift (or Ctrl) and a number. With nobody picked it stores nothing: it used to wipe the group.
        void StoreGroup(int i)
        {
            if (selected.Count == 0) { game.hud.Toast(L.F("Pick troops first: Shift+{0} keeps them as group {0}", i + 1)); return; }
            groups[i] = new List<Unit>(selected);
            game.hud.Toast(L.F("Group {0} set. Alt+{0} picks it again", i + 1));
        }

        public void Recall(int i)
        {
            if (groups[i] == null) return;
            groups[i].RemoveAll(u => u == null || u.dead);
            if (groups[i].Count == 0) return;
            SelectOnly(groups[i]);
            if (lastGroup == i && Time.unscaledTime - lastGroupT < 0.35f)
            {
                CentreOn(groups[i]);
            }
            lastGroup = i;
            lastGroupT = Time.unscaledTime;
        }

        // ---- the mouse ---------------------------------------------------------------------------

        bool boxing, lining, rightDown, laying, offMap;
        Vector2 downAt, rightAt;
        Vector3 lineFrom;

        // A drag cut off by a pause, a draft or a screen over the game is dropped (what was being placed stays in
        // hand): otherwise it would go off when play comes back, from where it began to wherever the pointer is then.
        void DropDrags()
        {
            if (!boxing && !rightDown && !laying && gesture != Gesture.Box) return;
            boxing = rightDown = laying = false;
            if (gesture == Gesture.Box) gesture = Gesture.Dead;
            game.hud.SetSelectionBox(false, Vector2.zero, Vector2.zero);
            HideGhosts();
            ShowSlots(false);
        }

        void UpdateMouse(Mouse m, Keyboard k)
        {
            Vector2 mp = pointer = m.position.ReadValue();
            bool overUi = Ui.Over(mp), shift = k != null && k.shiftKey.isPressed, alt = k != null && k.altKey.isPressed;
            // Ground past the edge of the map is no ground: an order or a call aimed there would only land on the edge.
            bool ground = game.GroundPoint(mp, out Vector3 gp);
            bool hasGround = ground && Game.OnMap(gp);
            offMap = ground && !hasGround && !overUi;
            if (mode != OrderMode.None)
            {
                Outline(null);
                if (m.rightButton.wasPressedThisFrame && !overUi) { Cancel(); return; }
                Aim(gp, hasGround && !overUi, m.leftButton.wasPressedThisFrame && !overUi, m.leftButton.isPressed, m.leftButton.wasReleasedThisFrame, true);
                return;
            }
            HideGhosts();
            hoverSite = !overUi ? game.SiteUnder(game.cam.ScreenPointToRay(mp)) : null;

            if (m.leftButton.wasPressedThisFrame && !overUi)
            {
                boxing = true;
                downAt = mp;
            }
            if (boxing)
            {
                bool box = (mp - downAt).magnitude > Ui.Px(7f);
                game.hud.SetSelectionBox(box, downAt, mp);
                if (!m.leftButton.isPressed)
                {
                    boxing = false;
                    game.hud.SetSelectionBox(false, downAt, mp);
                    if (box) BoxSelect(downAt, mp, shift);
                    else Click(mp, hasGround, gp, shift, alt);
                }
            }

            bool foot = Foot > 0;
            var under = !overUi && !boxing ? game.BuildingUnder(game.cam.ScreenPointToRay(mp)) : null;
            Outline(house ?? (foot && !rightDown ? under : null));
            if (foot && under != null && !rightDown)
            {
                tipBad = under.garrison.Count >= Building.MaxGarrison;
                tip = tipBad ? L.T("Full") : L.F("Right-click: occupy   {0} / {1}", under.garrison.Count, Building.MaxGarrison);
            }
            if (m.rightButton.wasPressedThisFrame && !overUi)
            {
                if (selected.Count == 0)
                {
                    // A building that trains is picked: right-click says where its new men go.
                    if (Trainer != null && hasGround) RallyClick(mp, gp);
                    else Unpick();
                }
                else if (hasGround)
                {
                    rightDown = true;
                    lineFrom = gp;
                    rightAt = mp;
                }
            }
            if (!rightDown) { ShowSlots(false); return; }
            bool line = (mp - rightAt).magnitude > Ui.Px(12f) && hasGround;
            if (line) PlanLine(lineFrom, gp);
            ShowSlots(line);
            if (m.rightButton.isPressed) return;
            rightDown = false;
            ShowSlots(false);
            if (line) OrderLine();
            else if (foot && under != null) { game.SendIn(under, selected); didMove = true; }
            else Send(lineFrom, shift);
        }

        // ---- fingers -----------------------------------------------------------------------------

        enum Gesture { None, Wait, Pan, Box, Line, Aim, Two, Dead, Arrow, Hold }
        class Finger { public int id; public Vector2 start, pos, was; public float t; public bool ui, live; }
        readonly List<Finger> fingers = new List<Finger>();
        Gesture gesture;
        Unit downUnit, lastTapped;
        Vector2 lastTapAt;
        Vector3 boxWorld, arrowTo;
        bool boxWorldSet, turning;
        float twist;

        // For trying gestures in the Editor: fingers as (id, x, y) in screen pixels. While UseTestFingers is on the
        // touchscreen is not read; a finger taken out of the list has been lifted.
        public static bool UseTestFingers;
        public static readonly List<Vector3> TestFingers = new List<Vector3>();

        struct Raw { public int id; public Vector2 pos; public bool up; }
        readonly List<Raw> raw = new List<Raw>();
        // Fingers that were already down while the world took no fingers (the film, a menu, the tree, a draft, the
        // title, the gunship): when it takes them again, those never reach it. Lifting one ends it as usual.
        readonly List<int> stale = new List<int>();

        void Stale()
        {
            ReadFingers();
            stale.Clear();
            foreach (var r in raw) if (!r.up) stale.Add(r.id);
        }

        // Every touch this frame, those that ended in it included, so a tap shorter than a frame still counts.
        void ReadFingers()
        {
            raw.Clear();
            if (UseTestFingers)
            {
                foreach (var v in TestFingers) raw.Add(new Raw { id = (int)v.x, pos = new Vector2(v.y, v.z) });
                return;
            }
            if (Touchscreen.current == null) return;
            if (!EnhancedTouchSupport.enabled) EnhancedTouchSupport.Enable();
            foreach (var t in UnityEngine.InputSystem.EnhancedTouch.Touch.activeTouches)
            {
                var ph = t.phase;
                raw.Add(new Raw { id = t.touchId, pos = t.screenPosition, up = ph == UnityEngine.InputSystem.TouchPhase.Ended || ph == UnityEngine.InputSystem.TouchPhase.Canceled });
            }
        }

        void UpdateTouch()
        {
            Outline(house);
            touchTip = null;
            ReadFingers();
            for (int i = stale.Count - 1; i >= 0; i--)
            {
                bool still = false;
                foreach (var r in raw) if (r.id == stale[i]) still = true;
                if (!still) stale.RemoveAt(i);
            }
            foreach (var f in fingers) f.live = false;
            foreach (var r in raw)
            {
                Finger f = null;
                for (int i = 0; i < fingers.Count; i++) if (fingers[i].id == r.id) { f = fingers[i]; break; }
                if (f == null)
                {
                    f = new Finger { id = r.id, start = r.pos, pos = r.pos, was = r.pos, t = Time.unscaledTime, ui = Ui.Over(r.pos) || stale.Contains(r.id) };
                    fingers.Add(f);
                }
                f.was = f.pos;
                f.pos = r.pos;
                f.live = !r.up;
            }
            Finger a = null, b = null;
            foreach (var f in fingers)
            {
                if (f.ui) continue;
                if (a == null) a = f; else if (b == null) b = f;
            }
            if (b != null && a.live && b.live)
            {
                // A second finger: whatever the first was drawing is dropped, and the two move the view. Turning
                // starts only once the pair has twisted 15 degrees, so a pinch does not also spin the city.
                if (gesture != Gesture.Two)
                {
                    StopGesture();
                    gesture = Gesture.Two;
                    a.was = a.pos;
                    b.was = b.pos;
                    twist = 0;
                    turning = false;
                }
                Vector2 d0 = b.was - a.was, d1 = b.pos - a.pos;
                if (d0.magnitude > 1f && d1.magnitude > 1f)
                {
                    game.rig.ZoomBy(d0.magnitude / d1.magnitude, (a.was + b.was) * .5f);
                    float turn = Vector2.SignedAngle(d0, d1);
                    if (turning) game.rig.TurnBy(turn);
                    else if (Mathf.Abs(twist += turn) > 15f) turning = true;
                }
                game.rig.PanBy((a.was + b.was) * 0.5f, (a.pos + b.pos) * 0.5f);
            }
            else if (a != null) One(a);
            for (int i = fingers.Count - 1; i >= 0; i--) if (!fingers[i].live) fingers.RemoveAt(i);
            bool any = false;
            foreach (var f in fingers) if (!f.ui) any = true;
            if (!any) { if (gesture == Gesture.Arrow) StopGesture(); gesture = Gesture.None; }
            else if (gesture == Gesture.Two && (a == null || b == null || !a.live || !b.live)) gesture = Gesture.Dead;
            if (mode == OrderMode.None) HideGhosts();
            else if (gesture != Gesture.Aim) Aim(aim, aimed, false, false, false, false);
            if (gesture != Gesture.Line) ShowSlots(false);
            if (gesture != Gesture.Arrow) ShowArrow(false, Vector3.zero, Vector3.zero);
        }

        void StopGesture()
        {
            if (gesture == Gesture.Box) game.hud.SetSelectionBox(false, Vector2.zero, Vector2.zero);
            if (gesture == Gesture.Aim && mode == OrderMode.Build) { laying = false; aimed = false; HideGhosts(); }
            if (gesture == Gesture.Arrow) { ShowArrow(false, Vector3.zero, Vector3.zero); touchTip = null; }
            boxing = lining = false;
        }

        void One(Finger f)
        {
            pointer = f.pos;
            bool hasGround = game.GroundPoint(f.pos, out Vector3 gp) && Game.OnMap(gp);
            bool up = !f.live;
            if (gesture == Gesture.None)
            {
                downUnit = null;
                // Placing a building: a finger on the ghost drags it; anywhere else a tap moves it there and a drag moves the view.
                if (Siting) { if (siteAimed && hasGround && OnGhost(gp)) { gesture = Gesture.Aim; Aim(gp, hasGround, true, true, false, false); } else gesture = Gesture.Wait; }
                else if (mode != OrderMode.None) { gesture = Gesture.Aim; Aim(gp, hasGround, true, true, false, false); }
                // LINE UP was pressed: this drag is the line.
                // It keeps hold of the ground it started on, so the view can be pushed along under it.
                else if (tool == TouchTool.Line && selected.Count > 0) { gesture = hasGround ? Gesture.Line : Gesture.Dead; lineFrom = gp; }
                else { gesture = Gesture.Wait; downUnit = UnitAt(f.start, 26f); }
            }
            float moved = (f.pos - f.start).magnitude, slop = Ui.Px(10f), held = Time.unscaledTime - f.t;
            switch (gesture)
            {
                case Gesture.Wait:
                    if (up)
                    {
                        Tap(f.pos, hasGround, gp);
                        break;
                    }
                    if (downUnit != null && mode == OrderMode.None)
                    {
                        // A drag that starts on a soldier is an order for him (or for everyone picked, if he is one).
                        if (moved > Ui.Px(12f)) StartArrow();
                        else if (held > HoldTime) HoldUnit();
                    }
                    else if (moved > slop) { gesture = Gesture.Pan; f.was = f.pos; }
                    else if (held > HoldTime && mode == OrderMode.None) HoldGround(f, hasGround, gp);
                    break;
                case Gesture.Pan:
                    game.rig.PanBy(f.was, f.pos);
                    break;
                case Gesture.Box:
                {
                    // The box keeps hold of the ground it started on, so the view can be pushed along under it.
                    Vector2 from = f.start;
                    if (boxWorldSet) { Vector3 bs = game.cam.WorldToScreenPoint(boxWorld); if (bs.z > 0) from = bs; }
                    if (!up) EdgePush(f.pos);
                    bool big = (f.pos - from).magnitude > slop;
                    game.hud.SetSelectionBox(!up && big, from, f.pos);
                    if (!up) break;
                    if (big) BoxSelect(from, f.pos, false);
                    break;
                }
                case Gesture.Arrow:
                    Arrow(f, up, hasGround, gp);
                    break;
                case Gesture.Line:
                {
                    if (!up) EdgePush(f.pos);
                    bool line = moved > slop && hasGround;
                    if (line) PlanLine(lineFrom, gp);
                    ShowSlots(line && !up);
                    if (!up) break;
                    if (line) OrderLine();
                    tool = TouchTool.None;
                    break;
                }
                case Gesture.Aim:
                    if (!up && (laying || Siting)) EdgePush(f.pos);
                    Aim(gp, hasGround, false, !up, up, false);
                    break;
            }
        }

        // A finger held still on a soldier: his squad is added to what is picked, or taken out if it is in.
        void HoldUnit()
        {
            var u = downUnit;
            gesture = Gesture.Hold;
            lastTapped = null;
            Unpick();
            bool all = true;
            foreach (var o in game.units) if (o.squad == u.squad && !o.dead && !o.selected) { all = false; break; }
            if (all && selected.Count > 0)
            {
                for (int i = selected.Count - 1; i >= 0; i--)
                    if (selected[i] != null && selected[i].squad == u.squad) { selected[i].SetSelected(false); selected.RemoveAt(i); }
            }
            else SelectSquad(u, true);
            game.fx.Ping(u.transform.position);
            game.sfx.Ui(game.sfx.click, 0.45f, all ? 0.9f : 1.6f);
        }

        // A finger held still on a building opens its card, whatever is picked; on open ground it starts a box.
        void HoldGround(Finger f, bool hasGround, Vector3 gp)
        {
            var ray = game.cam.ScreenPointToRay(f.pos);
            var s = game.SiteUnder(ray) ?? (hasGround ? game.StructureAt(gp) : null);
            var b = game.BuildingUnder(ray);
            lastTapped = null;
            if (s != null && (s.works != null || b == null)) { Pick(s); gesture = Gesture.Hold; game.sfx.Ui(game.sfx.click, 0.45f, 1.2f); return; }
            if (b != null) { Pick(b); gesture = Gesture.Hold; game.sfx.Ui(game.sfx.click, 0.45f, 1.2f); return; }
            gesture = Gesture.Box;
            boxWorldSet = game.GroundPoint(f.start, out boxWorld);
            if (hasGround) game.fx.Ping(gp);
            game.sfx.Ui(game.sfx.click, 0.4f, 1.5f);
        }

        // A drag from a soldier: his squad is picked unless he is already among the picked, and an arrow follows the finger.
        void StartArrow()
        {
            gesture = Gesture.Arrow;
            lastTapped = null;
            Unpick();
            if (!downUnit.selected) SelectSquad(downUnit, false);
            game.sfx.Ui(game.sfx.click, 0.3f, 1.3f);
        }

        void Arrow(Finger f, bool up, bool hasGround, Vector3 gp)
        {
            if (downUnit == null || downUnit.dead || selected.Count == 0) { gesture = Gesture.Dead; ShowArrow(false, Vector3.zero, Vector3.zero); return; }
            bool overUi = Ui.Over(f.pos), near = (f.pos - f.start).magnitude < Ui.Px(20f);
            var b = !overUi && !near ? game.BuildingUnder(game.cam.ScreenPointToRay(f.pos)) : null;
            if (b != null && (b.rubble || Foot == 0)) b = null;
            if (hasGround && !overUi) arrowTo = gp;
            if (!up)
            {
                EdgePush(f.pos);
                bool show = !overUi && !near && hasGround;
                ShowArrow(show, downUnit.Drawn, b != null ? b.center : arrowTo);
                if (b != null)
                {
                    tipBad = b.garrison.Count >= Building.MaxGarrison || b.Charged;
                    touchTip = b.Charged ? L.T("CHARGES SET") : tipBad ? L.T("FULL") : L.F("TAKE ROOF   {0} / {1}", b.garrison.Count, Building.MaxGarrison);
                }
                else if (show) touchTip = L.T("MOVE");
                return;
            }
            // Let go: on the interface or close to where it began, nothing; on a building they go in; else they go there.
            ShowArrow(false, Vector3.zero, Vector3.zero);
            gesture = Gesture.Dead;
            if (overUi || near || !hasGround) return;
            if (b != null) { game.SendIn(b, selected); didMove = true; }
            else Send(arrowTo, false);
        }

        // Near the edge of the screen a finger that is drawing pushes the view that way, faster the nearer it is.
        void EdgePush(Vector2 screen)
        {
            Vector2 p = Ui.ToPanel(screen);
            const float reach = 28f;
            float l = p.x - Ui.Safe.x, r = Ui.Size.x - Ui.Safe.y - p.x, t = p.y - Ui.Safe.z, b = Ui.Size.y - Ui.Safe.w - p.y;
            Vector2 dir = Vector2.zero;
            if (l < reach) dir.x -= 1f - Mathf.Max(0, l) / reach;
            if (r < reach) dir.x += 1f - Mathf.Max(0, r) / reach;
            if (t < reach) dir.y += 1f - Mathf.Max(0, t) / reach;
            if (b < reach) dir.y -= 1f - Mathf.Max(0, b) / reach;
            if (dir != Vector2.zero) game.rig.Push(dir, Time.unscaledDeltaTime);
        }

        // With troops picked a tap sends them; otherwise it picks whatever is there.
        void Tap(Vector2 at, bool hasGround, Vector3 gp)
        {
            if (Siting) { if (hasGround) { MoveSite(gp); siteAimed = true; } return; }
            var u = UnitAt(at, 26f);
            if (u != null)
            {
                // Twice quickly: all of his kind on screen. Again later on one of the squad already picked: only him.
                bool dbl = lastTapped != null && lastTapped.type == u.type && Time.unscaledTime - lastClickT < 0.35f && (at - lastTapAt).magnitude < Ui.Px(24f);
                bool squadOnly = selected.Count > 1 && selected.Contains(u);
                if (squadOnly) foreach (var o in selected) if (o != null && o.squad != u.squad) { squadOnly = false; break; }
                lastClickT = Time.unscaledTime;
                lastTapped = u;
                lastTapAt = at;
                Unpick();
                if (dbl) { ClearSelection(); foreach (var o in game.units) if (o.type == u.type && OnScreen(o)) Select(o, true); }
                else if (squadOnly) Select(u, false);
                else SelectSquad(u, false);
                game.sfx.Ui(game.sfx.click, 0.35f, 1.3f);
                return;
            }
            lastTapped = null;
            var ray = game.cam.ScreenPointToRay(at);
            var b = game.BuildingUnder(ray);
            var s = game.SiteUnder(ray) ?? (hasGround ? game.StructureAt(gp) : null);
            if (s == null && hasGround) s = game.StructureAt(gp - Quaternion.Euler(0, game.rig.yaw, 0) * Vector3.forward * 2f) is Structure n && (n.type == StructType.HQ || n.type == StructType.Fob) ? n : null;
            if (s != null && s.works != null) b = null;
            if (b != null && b.rubble) b = null;
            if (selected.Count > 0)
            {
                // Your own building, wall or gun opens its card and the troops stay picked; a city building takes them in.
                if (s != null && s.type != StructType.Wire && b == null) { PickSite(s); game.sfx.Ui(game.sfx.click, 0.35f, 1.1f); return; }
                if (b != null && Foot > 0) { Unpick(); game.SendIn(b, selected); didMove = true; return; }
                if (hasGround) { Unpick(); Send(gp, false); }
                return;
            }
            if (s != null && b == null) PickSite(s);
            else if (b != null) Pick(b);
            else if (hasGround && game.BuildingAny(gp) is Building r && r.rubble && r.fob == null) Pick(r);
            else Unpick();
        }

        // ---- the order arrow ---------------------------------------------------------------------

        MeshRenderer orderArrow;
        Mesh arrowMesh;
        readonly Vector3[] arrowV = new Vector3[7];
        static readonly int[] ArrowT = { 0, 1, 2, 0, 2, 3, 4, 5, 6, 0, 2, 1, 0, 3, 2, 4, 6, 5 };

        // A flat arrow on the ground from the soldier to the finger, as thick as it needs to be to be seen.
        void ShowArrow(bool on, Vector3 from, Vector3 to)
        {
            if (!on) { if (orderArrow != null && orderArrow.gameObject.activeSelf) orderArrow.gameObject.SetActive(false); return; }
            if (orderArrow == null)
            {
                arrowMesh = new Mesh { name = "OrderArrow" };
                arrowMesh.MarkDynamic();
                orderArrow = Piece("OrderArrow", arrowMesh, markMat);
            }
            from.y = to.y = 0.25f;
            Vector3 d = to - from;
            float len = d.magnitude;
            if (len < 0.5f) { ShowArrow(false, from, to); return; }
            d /= len;
            Vector3 side = new Vector3(d.z, 0, -d.x);
            float w = Mathf.Clamp(game.rig.distance * 0.006f, 0.2f, 1.2f), head = Mathf.Min(len * 0.5f, w * 5f);
            Vector3 neck = to - d * head;
            arrowV[0] = from - side * w * 0.5f; arrowV[1] = from + side * w * 0.5f;
            arrowV[2] = neck + side * w * 0.5f; arrowV[3] = neck - side * w * 0.5f;
            arrowV[4] = neck - side * w * 1.6f; arrowV[5] = neck + side * w * 1.6f; arrowV[6] = to;
            // Drawn from both sides, so it shows whichever way it points.
            arrowMesh.vertices = arrowV;
            arrowMesh.triangles = ArrowT;
            arrowMesh.RecalculateBounds();
            if (!orderArrow.gameObject.activeSelf) orderArrow.gameObject.SetActive(true);
        }

        // ---- picking -----------------------------------------------------------------------------

        Unit UnitAt(Vector2 at, float reach)
        {
            Unit best = null;
            float bd = Ui.Px(reach);
            foreach (var u in game.units)
            {
                if (u.dead || u.Sheltered && !u.OnRoof && !u.Air) continue;
                Vector3 sp = game.cam.WorldToScreenPoint(u.Drawn + Vector3.up);
                float d = ((Vector2)sp - at).magnitude - (u.Infantry ? 0f : Ui.Px(14f));
                if (sp.z > 0 && d < bd) { bd = d; best = u; }
            }
            return best;
        }

        bool OnScreen(Unit u)
        {
            Vector3 vp = game.cam.WorldToViewportPoint(u.Drawn);
            return vp.z > 0 && vp.x > 0 && vp.x < 1 && vp.y > 0 && vp.y < 1;
        }

        void BoxSelect(Vector2 a, Vector2 b, bool add)
        {
            if (!add) ClearSelection();
            Unpick();
            Rect r = Rect.MinMaxRect(Mathf.Min(a.x, b.x), Mathf.Min(a.y, b.y), Mathf.Max(a.x, b.x), Mathf.Max(a.y, b.y));
            foreach (var u in game.units)
            {
                Vector3 sp = game.cam.WorldToScreenPoint(u.Drawn + Vector3.up);
                if (sp.z > 0 && r.Contains(sp)) Select(u, true);
            }
            if (selected.Count > 0) game.sfx.Ui(game.sfx.click, 0.35f, 1.3f);
        }

        void Click(Vector2 at, bool hasGround, Vector3 gp, bool shift, bool alt)
        {
            var u = UnitAt(at, 18f);
            if (u != null)
            {
                bool dbl = lastClicked != null && lastClicked.type == u.type && Time.unscaledTime - lastClickT < 0.35f;
                lastClickT = Time.unscaledTime;
                lastClicked = u;
                Unpick();
                if (dbl)
                {
                    if (!shift) ClearSelection();
                    foreach (var o in game.units) if (o.type == u.type && OnScreen(o)) Select(o, true);
                }
                else if (alt) Select(u, shift);
                else SelectSquad(u, shift);
                game.sfx.Ui(game.sfx.click, 0.35f, 1.3f);
                return;
            }
            lastClicked = null;
            var site = game.SiteUnder(game.cam.ScreenPointToRay(at));
            if (site != null) { if (!shift) ClearSelection(); PickSite(site); game.sfx.Ui(game.sfx.click, 0.35f, 1.1f); return; }
            var s = hasGround ? game.StructureAt(gp) : null;
            if (s == null && hasGround) s = game.StructureAt(gp - Quaternion.Euler(0, game.rig.yaw, 0) * Vector3.forward * 2f) is Structure n && (n.type == StructType.HQ || n.type == StructType.Fob) ? n : null;
            var b = game.BuildingUnder(game.cam.ScreenPointToRay(at));
            if (s != null && b == null) { if (!shift) ClearSelection(); Pick(s); game.sfx.Ui(game.sfx.click, 0.35f, 1.1f); }
            else if (b != null) { Pick(b); game.sfx.Ui(game.sfx.click, 0.35f, 1.1f); }
            else if (hasGround && game.BuildingAny(gp) is Building r && r.rubble && r.fob == null) Pick(r);
            else { if (!shift) ClearSelection(); Unpick(); }
        }

        // ---- orders ------------------------------------------------------------------------------

        // Who stands in front: short reach first, long reach behind, the medic at the back.
        static readonly int[] Rank = { 2, 1, 0, 3, 5, 4, 0, 6, 7, 8 };

        List<Unit> Sorted(bool foot)
        {
            var l = selected.FindAll(u => u != null && !u.dead && u.Infantry == foot);
            l.Sort((x, y) => { int c = Rank[(int)x.type] - Rank[(int)y.type]; return c != 0 ? c : x.id - y.id; });
            return l;
        }

        // The formation itself is worked out in the simulation (Game.SendCrew), from the group sent with the order.
        void Send(Vector3 dest, bool after)
        {
            if (selected.Count == 0) return;
            game.OrderMove(selected, dest, after);
            didMove = true;
            game.fx.Ping(dest);
            game.sfx.Ui(game.sfx.click, 0.4f, 0.8f);
            game.sfx.Ack();
        }

        public void Fetch(Vector3 p)
        {
            var who = selected.Count > 0 ? new List<Unit>(selected) : game.NearestSquad(p, false);
            if (who.Count == 0) return;
            if (selected.Count == 0) SelectOnly(who);
            Send(p, false);
            game.hud.Toast(L.T("On the way to the supply drop"));
        }

        public void StopAll() { if (selected.Count > 0) game.OrderGroup(selected, Op.Stop); }

        public void ComeOut() { if (selected.Count > 0) game.OrderGroup(selected, Op.Out); }

        public void FallBack()
        {
            if (selected.Count == 0) return;
            game.OrderGroup(selected, Op.Back);
            game.sfx.Ui(game.sfx.click, 0.4f, 0.8f);
            game.sfx.Ack();
        }

        public void OccupyNearest() { if (selected.Count > 0) game.OrderGroup(selected, Op.Occupy); }

        // ---- a line of men -----------------------------------------------------------------------

        class Slot { public Vector3 p; public Unit u; }
        readonly List<Slot> slots = new List<Slot>();
        float lineYaw;

        // The preview of a line comes from the same planner the order runs (Game.PlanLine).
        readonly List<Vector3> slotAt = new List<Vector3>();
        readonly List<Unit> slotMen = new List<Unit>();
        Vector3 lineA, lineB;

        void PlanLine(Vector3 a, Vector3 b)
        {
            lineA = a;
            lineB = b;
            lineYaw = game.PlanLine(selected, a, b, slotAt, slotMen);
            slots.Clear();
            for (int i = 0; i < slotAt.Count; i++) slots.Add(new Slot { p = slotAt[i], u = slotMen[i] });
        }

        void OrderLine()
        {
            game.didLine = didMove = true;
            game.OrderLine(selected, lineA, lineB);
            game.sfx.Ui(game.sfx.click, 0.4f, 0.8f);
            game.sfx.Ack();
        }

        // ---- placing and aiming ------------------------------------------------------------------

        readonly List<Vector2Int> cells = new List<Vector2Int>();
        readonly List<float> yaws = new List<float>();
        Vector2Int layFrom;

        void Aim(Vector3 gp, bool hasGround, bool press, bool held, bool release, bool mouse)
        {
            if (mode == OrderMode.Build) { AimBuild(gp, hasGround, press, held, release); return; }
            if (mode == OrderMode.Rally)
            {
                HideGhosts();
                if (!hasGround) return;
                if (mouse || held) { aim = gp; aimed = true; }
                if (press && mouse || release)
                {
                    if (rallyFor != null && !rallyFor.dead)
                    {
                        var who = UnitAt(pointer, Ui.Touch ? 26f : 18f);
                        game.OrderRally(rallyFor, aim, who == null ? game.BuildingUnder(game.cam.ScreenPointToRay(pointer)) : null, who);
                    }
                    else game.OrderRally(null, aim, null, null);
                    Cancel();
                }
                return;
            }
            int price = mode == OrderMode.Airstrike ? game.AirstrikePrice : mode == OrderMode.Gunship ? game.GunshipPrice : game.SpectrePrice;
            float wait = mode == OrderMode.Airstrike ? game.airstrikeReady : mode == OrderMode.Gunship ? game.gunshipReady : game.spectreReady;
            bool busy = mode == OrderMode.Airstrike ? game.airstrikeBusy : mode == OrderMode.Gunship ? game.gunship != null : game.spectre != null;
            tipBad = wait > 0 || busy || game.supply < price;
            tip = busy ? L.T("Still on station") : wait > 0 ? L.F("Ready in {0} s", Mathf.CeilToInt(wait)) : price.ToString();
            if (mouse && offMap && !laying) { tipBad = true; tip = L.T("Off the map"); }
            if (mouse)
            {
                if (!hasGround && !laying) { HideGhosts(); return; }
                if (press) { laying = true; aim = gp; aimed = true; }
                if (laying && held && mode == OrderMode.Airstrike)
                {
                    Vector3 d = gp - aim;
                    if (d.magnitude > 5f) aimYaw = Mathf.Repeat(Mathf.Atan2(-d.z, d.x) * Mathf.Rad2Deg, 180f);
                }
                else if (!laying) aim = gp;
                if (laying && !held)
                {
                    laying = false;
                    Call();
                    if (mode == OrderMode.None) return;
                }
            }
            else if (held && hasGround) { aim = gp; aimed = true; }
            if (!mouse && !aimed) { HideGhosts(); return; }
            HideGhosts();
            if (mode == OrderMode.Airstrike)
            {
                var g = Ghost(0, tipBad);
                ghosts[0].sharedMaterial = tipBad ? softBad : softOk;
                g.position = aim + Vector3.up * 0.3f;
                g.rotation = Quaternion.Euler(0, aimYaw, 0);
                g.localScale = new Vector3((game.up.strikes - 1) * 6.2f + 14f * game.up.blast, 0.4f, 15f * game.up.blast);
            }
            // The AC-130 sight is not tied to where it starts, so it gets no ring.
            else if (mode == OrderMode.Gunship) Circle(0, aim, Gunship.Reach);
        }

        void AimBuild(Vector3 gp, bool hasGround, bool press, bool held, bool release)
        {
            if (Siting) { AimSite(gp, hasGround, press, held, Ui.Touch == false); return; }
            HideGhosts();
            if (!hasGround && !laying) return;
            var spec = StructSpec.Of(placing);
            int price = Game.PriceOf(placing);
            if (placing == StructType.Fob)
            {
                if (press) laying = true;
                if (!hasGround) return;
                bool can = game.CanFob(gp, out Building rb, out _, out _), rich = game.supply >= price;
                Vector3 at = rb != null ? rb.center : MapGrid.Center(MapGrid.CX(gp.x), MapGrid.CY(gp.z)) + new Vector3(1f, 0, 0);
                if (rb == null || rb.rubble)
                {
                    var g = Ghost(0, !can || !rich);
                    g.position = at + Vector3.up * 0.8f;
                    g.rotation = Quaternion.identity;
                    g.localScale = rb != null ? new Vector3(rb.width, 1.6f, rb.depth) : new Vector3(12f, 1.6f, 10f);
                    Circle(0, at, spec.range);
                }
                tipBad = !can || !rich;
                tip = !can ? (rb != null && !rb.rubble ? L.T("Demolish it first") : L.T("Not enough room")) : price.ToString();
                if (laying && !held)
                {
                    laying = false;
                    if (can && game.supply >= price) { game.OrderAt(Op.FobAt, gp); Cancel(); }
                    else game.sfx.Ui(game.sfx.deny, 0.4f);
                }
                return;
            }
            var cell = new Vector2Int(MapGrid.CX(gp.x), MapGrid.CY(gp.z));
            if (press) { laying = true; layFrom = cell; }
            if (!laying && !held && Ui.Touch) return;
            Run(laying ? layFrom : cell, cell, spec.wall);
            int ok = 0, paid = game.supply / Mathf.Max(1, price);
            for (int i = 0; i < cells.Count; i++)
            {
                bool can = game.CanPlace(placing, cells[i].x, cells[i].y);
                if (can) ok++;
                var g = Ghost(i, !can || ok > paid);
                float h = placing == StructType.Wire ? 0.9f : placing == StructType.Mortar || placing == StructType.Nest ? 1.3f : 1.05f;
                bool slant = Mathf.Abs(Mathf.Repeat(yaws[i], 90f) - 45f) < 10f;
                g.position = MapGrid.Center(cells[i].x, cells[i].y) + Vector3.up * h * 0.5f;
                g.rotation = Quaternion.Euler(0, yaws[i], 0);
                g.localScale = spec.wall ? new Vector3(slant ? 2.8f : 2f, h, 0.9f) : new Vector3(2f, h, 2f);
            }
            if (spec.range > 0 && cells.Count > 0) Circle(0, MapGrid.Center(cells[0].x, cells[0].y), spec.range);
            int buy = Mathf.Min(ok, paid);
            tipBad = buy < cells.Count;
            tip = ok == 0 ? (cells.Count > 0 ? BlockedBy(cells[cells.Count - 1]) : L.T("Blocked")) : paid == 0 ? L.F("{0}   not enough supply", price) : buy > 1 ? buy + "  x  " + price + "  =  " + buy * price : price.ToString();
            if (laying && !held)
            {
                laying = false;
                game.OrderLay(placing, cells, yaws);
            }
        }

        // Why a wall or gun cannot go on this cell (the tests are CanPlace's), for the tip beside the pointer.
        string BlockedBy(Vector2Int cell)
        {
            int cx = cell.x, cy = cell.y;
            if (!MapGrid.In(cx, cy) || cy > MapGrid.N - 8 || cx < 2 || cy < 2) return L.T("Blocked: the edge of the map");
            int c = cy * MapGrid.N + cx;
            var s = game.grid.structAt[c];
            if (s != null) return L.F("Blocked by your {0}", L.T(s.works != null ? s.works.spec.name : StructSpec.Of(s.type).name));
            if (game.grid.buildingAt[c] >= 0) return L.T("Blocked by a building");
            if (game.grid.solid[c] == MapGrid.Wall) return L.T("Blocked by something in the street");
            return L.T("Blocked");
        }

        // The cells from one towards another, along whichever of the eight directions is nearest, so that pieces meet.
        void Run(Vector2Int a, Vector2Int b, bool wall)
        {
            cells.Clear();
            yaws.Clear();
            int dx = b.x - a.x, dy = b.y - a.y;
            if (!wall || (dx == 0 && dy == 0))
            {
                cells.Add(b);
                yaws.Add(wall ? wallYaw : Mathf.Round(game.rig.yaw / 90f) * 90f);
                return;
            }
            int ax = Mathf.Abs(dx), ay = Mathf.Abs(dy), n = Mathf.Min(60, Mathf.Max(ax, ay));
            int sx = ay > ax * 2 ? 0 : System.Math.Sign(dx), sy = ax > ay * 2 ? 0 : System.Math.Sign(dy);
            float yaw = Mathf.Atan2(-sy, sx) * Mathf.Rad2Deg;
            for (int i = 0; i <= n; i++)
            {
                // A diagonal can run past the edge on one axis: it stops there, as a cell off the grid would be sent
                // as one on the far side of the map.
                var c = new Vector2Int(a.x + sx * i, a.y + sy * i);
                if (!MapGrid.In(c.x, c.y)) break;
                cells.Add(c);
                yaws.Add(yaw);
            }
            wallYaw = Mathf.Repeat(yaw, 180f);
        }

        // ---- what is drawn on the ground ---------------------------------------------------------

        Material ghostOk, ghostBad, softOk, softBad, markMat, ringMat;
        readonly List<MeshRenderer> ghosts = new List<MeshRenderer>();
        readonly Dictionary<int, Mesh> rings = new Dictionary<int, Mesh>();
        readonly List<MeshRenderer> circles = new List<MeshRenderer>();
        readonly List<Transform> marks = new List<Transform>(), plots = new List<Transform>();
        Transform arrow;

        MeshRenderer Piece(string n, Mesh m, Material mat)
        {
            var go = new GameObject(n);
            go.transform.SetParent(transform, false);
            go.AddComponent<MeshFilter>().sharedMesh = m;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = ShadowCastingMode.Off;
            return r;
        }

        Transform Ghost(int i, bool bad)
        {
            while (ghosts.Count <= i) ghosts.Add(Piece("Ghost", game.meshCube, ghostOk));
            var g = ghosts[i];
            g.sharedMaterial = bad ? ghostBad : ghostOk;
            if (!g.gameObject.activeSelf) g.gameObject.SetActive(true);
            return g.transform;
        }

        void Circle(int i, Vector3 at, float radius)
        {
            while (circles.Count <= i) circles.Add(Piece("Circle", null, ringMat));
            int key = Mathf.RoundToInt(radius);
            if (!rings.TryGetValue(key, out Mesh m)) rings[key] = m = MeshGen.Ring(radius - 0.45f, radius, 72);
            circles[i].GetComponent<MeshFilter>().sharedMesh = m;
            circles[i].transform.position = new Vector3(at.x, 0.16f, at.z);
            if (!circles[i].gameObject.activeSelf) circles[i].gameObject.SetActive(true);
        }

        void HideGhosts()
        {
            foreach (var g in ghosts) if (g.gameObject.activeSelf) g.gameObject.SetActive(false);
            foreach (var c in circles) if (c.gameObject.activeSelf) c.gameObject.SetActive(false);
            HideSite();
        }

        Transform outline;
        Building outlined;

        // A thin frame round the roof and down the corners.
        void Outline(Building b)
        {
            if (b == outlined) return;
            outlined = b;
            if (outline != null) Destroy(outline.gameObject);
            outline = null;
            if (b == null) return;
            var mb = new MeshBuilder();
            float w = b.width * 0.5f + 0.45f, d = b.depth * 0.5f + 0.45f, h = (b.rubble ? 1.5f : b.height) + 0.95f, t = 0.14f;
            foreach (float y in new[] { h, 0.1f })
            {
                mb.Box(new Vector3(0, y, d), new Vector3(w * 2 + t, t, t));
                mb.Box(new Vector3(0, y, -d), new Vector3(w * 2 + t, t, t));
                mb.Box(new Vector3(w, y, 0), new Vector3(t, t, d * 2));
                mb.Box(new Vector3(-w, y, 0), new Vector3(t, t, d * 2));
            }
            foreach (float x in new[] { -w, w })
            foreach (float z in new[] { -d, d })
                mb.Box(new Vector3(x, h * 0.5f, z), new Vector3(t, h, t));
            outline = Piece("Outline", mb.Build("Outline"), markMat).transform;
            outline.position = b.center;
        }

        // Where each man of the line will stand, and which way it faces.
        void ShowSlots(bool on)
        {
            lining = on;
            if (arrow == null)
            {
                var mb = new MeshBuilder();
                mb.Box(new Vector3(0, 0, 1.1f), new Vector3(0.16f, 0.05f, 2.2f));
                mb.Box(new Vector3(0.35f, 0, 1.95f), new Vector3(0.16f, 0.05f, 1.1f), Quaternion.Euler(0, -45, 0));
                mb.Box(new Vector3(-0.35f, 0, 1.95f), new Vector3(0.16f, 0.05f, 1.1f), Quaternion.Euler(0, 45, 0));
                arrow = Piece("Facing", mb.Build("Arrow"), markMat).transform;
            }
            if (arrow.gameObject.activeSelf != on) arrow.gameObject.SetActive(on);
            if (!on || slots.Count == 0) return;
            Vector3 mid = Vector3.zero;
            foreach (var s in slots) mid += s.p;
            arrow.position = mid / slots.Count + Vector3.up * 0.15f;
            arrow.rotation = Quaternion.Euler(0, lineYaw, 0);
        }

        // Small rings where the picked troops are headed, or will stand.
        void ShowGoals()
        {
            int n = 0;
            if (lining) foreach (var s in slots) n = MarkAt(n, s.p);
            else foreach (var u in selected) if (u.Goal(out Vector3 g)) n = MarkAt(n, g);
            for (int i = n; i < marks.Count; i++) if (marks[i].gameObject.activeSelf) marks[i].gameObject.SetActive(false);
        }

        int MarkAt(int n, Vector3 p)
        {
            if (n >= 100) return n;
            if (marks.Count <= n) marks.Add(Piece("Mark", MeshGen.Ring(0.3f, 0.42f), markMat).transform);
            if (!marks[n].gameObject.activeSelf) marks[n].gameObject.SetActive(true);
            marks[n].position = new Vector3(p.x, 0.1f, p.z);
            return n + 1;
        }

        // A plate of light under every piece of what is picked, and the reach of a gun.
        void ShowPicked()
        {
            int n = 0;
            foreach (var s in picked)
            {
                if (n >= 120) break;
                if (plots.Count <= n) plots.Add(Piece("Plot", game.meshCube, ghostOk).transform);
                var t = plots[n++];
                if (!t.gameObject.activeSelf) t.gameObject.SetActive(true);
                bool post = s.type == StructType.HQ || s.type == StructType.Fob;
                t.position = s.pos + Vector3.up * 0.1f;
                t.localScale = s.works != null ? new Vector3(s.works.w * MapGrid.Cell + 0.6f, 0.2f, s.works.h * MapGrid.Cell + 0.6f)
                    : post ? new Vector3(Mathf.Max(10f, 0), 0.2f, 7f) : new Vector3(2.1f, 0.2f, 2.1f);
            }
            for (int i = n; i < plots.Count; i++) if (plots[i].gameObject.activeSelf) plots[i].gameObject.SetActive(false);
            ShowRally();
            ShowDanger();
            if (mode != OrderMode.None || picked.Count == 0) return;
            float r = StructSpec.Of(picked[0].type).range;
            if (r > 0) Circle(0, picked[0].pos, r);
        }
    }
}
