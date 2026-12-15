using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;

namespace Horde
{
    // ---- the title's entry, and its choices as rounds ---------------------------------------------
    //
    // Once a visit, when the loading screen goes: letterbox bars, the camera craning down out of the sky onto the
    // burning city while a gunship rakes it and the men below fire back, then INVASION slams in with a blast and a
    // shake, and the choices fire in one after another like rounds: each streaks in from the left trailing a tracer,
    // hits with a flash, its word stamped, and a spent case rings down. Under three seconds; any key, click or touch
    // ends it at once. Afterwards a choice kicks like a rifle under the pointer and a press fires it, the shot wiping
    // to what it opens. Drawn only: the effects are the field's pictures (Fx) and sounds, and nothing the game decides.
    public partial class Hud
    {
        static bool entrySeen;
        bool entryOn;
        float entryT = -1f, entryHitAt;
        int entryHits;
        bool entrySlammed;
        VisualElement barTop, barBottom, tag;
        readonly List<VisualElement> trails = new List<VisualElement>();
        readonly List<VisualElement> flashes = new List<VisualElement>();
        readonly List<bool> cased = new List<bool>();
        readonly List<float> hitAt = new List<float>(), kick = new List<float>(), hoverX = new List<float>();
        readonly List<bool> hovered = new List<bool>();
        float fxT;
        static Texture2D flashTex, trailTex;

        const float EntryLogo = 1.3f, EntrySlam = 0.16f, EntryItems = 1.68f, EntryStep = 0.1f, EntryFly = 0.13f;

        float EntryEnd { get { return EntryItems + titleMenu.items.Count * EntryStep + 0.45f; } }

        void DressEntry()
        {
            if (flashTex == null) { flashTex = Blob(); trailTex = Trail(); }
            tag = titleMenu.list.Q(className: "tag");
            for (int i = 0; i < titleMenu.items.Count; i++)
            {
                var b = titleMenu.items[i];
                // The tracer it trails as it flies in, and the flash at its muzzle end.
                var tr = Ui.Box(b, "t-trail");
                tr.style.backgroundImage = trailTex;
                Ui.Show(tr, false);
                trails.Add(tr);
                var fl = Ui.Box(b, "t-flash");
                fl.style.backgroundImage = flashTex;
                fl.style.opacity = 0f;
                flashes.Add(fl);
                hitAt.Add(-9f);
                cased.Add(false);
                kick.Add(0f);
                hoverX.Add(0f);
                hovered.Add(false);
                int k = i;
                b.hover = on =>
                {
                    hovered[k] = on && !Ui.Touch;
                    if (on && !Ui.Touch && Ui.Shown(titleRoot) && !entryOn) { Kick(k, 0.5f); game.sfx.Ui(game.sfx.click, 0.12f, 1.7f); }
                };
                b.RegisterCallback<PointerDownEvent>(e => { if (!entryOn) Kick(k, 1f); }, TrickleDown.TrickleDown);
                // A press fires: a shot, the tracer across, then what it does (PLAY wipes to the field first).
                var was = b.click;
                System.Action fire = () => Fire(k, was);
                b.click = fire;
                titleMenu.acts[i] = fire;
            }

            barTop = Ui.Box(titleRoot, "t-bar t-bar-top");
            barBottom = Ui.Box(titleRoot, "t-bar t-bar-bottom");
            if (entrySeen || game.state != GameState.Title || game.mode != Mode.Solo || Bench.On)
            {
                Ui.Show(barTop, false);
                Ui.Show(barBottom, false);
                return;
            }
            entrySeen = true;
            entryOn = true;
            game.rig.entry = true;
            ApplyEntry(0f);
        }

        void Kick(int k, float force)
        {
            kick[k] = Mathf.Max(kick[k], force);
            flashes[k].style.opacity = 0.9f * force + 0.1f;
        }

        // Every frame the title is up: the entry's timeline while it runs, then the choices' kick and hover.
        void UpdateEntry(float dt)
        {
            if (entryOn)
            {
                if (WebWarm.Busy) return;
                if (entryT < 0f) entryT = 0f;
                else entryT += Mathf.Min(dt, 0.05f);
                // Skipped by a press, and with Reduce motion and flashing never played: its blasts, jolt and flashes.
                if (AnyPress() || Ui.Calm) entryT = Mathf.Max(entryT, EntryEnd);
                EntryField(dt);
                ApplyEntry(entryT);
                if (entryT >= EntryEnd) EndEntry();
                return;
            }
            for (int i = 0; i < kick.Count; i++)
            {
                var b = titleMenu.items[i];
                hoverX[i] = Mathf.MoveTowards(hoverX[i], hovered[i] ? 8f : 0f, 80f * dt);
                if (kick[i] > 0f) kick[i] = Mathf.Max(0f, kick[i] - dt * 7f);
                float f = flashes[i].resolvedStyle.opacity;
                if (f > 0f) flashes[i].style.opacity = Mathf.Max(0f, f - dt * 5f);
                // Recoil: back sharply, home again.
                float x = hoverX[i] - kick[i] * kick[i] * 9f;
                b.style.translate = new Translate(x, 0);
            }
        }

        static bool AnyPress()
        {
            var k = Keyboard.current;
            if (k != null && k.anyKey.wasPressedThisFrame) return true;
            var m = Mouse.current;
            if (m != null && (m.leftButton.wasPressedThisFrame || m.rightButton.wasPressedThisFrame)) return true;
            var t = Touchscreen.current;
            return t != null && t.primaryTouch.press.wasPressedThisFrame;
        }

        // The city under the crane: the gunship's rounds raking across, the men at the post firing back, two blasts
        // and their fires. Only through the first second and a bit, and only pictures and sound.
        void EntryField(float dt)
        {
            if (entryT > EntryLogo + EntrySlam || game.fx == null || game.hq == null) return;
            if ((fxT -= dt) > 0f) return;
            fxT = 0.06f;
            Vector3 c = game.hq.pos;
            Quaternion q = Quaternion.Euler(0, CameraRig.NorthYaw, 0);
            float r() => (float)tDice.NextDouble() * 2f - 1f;
            // The gunship's line walks across the street in front of the post.
            float sweep = Mathf.Lerp(-45f, 45f, entryT / EntryLogo);
            Vector3 hit = c + q * new Vector3(sweep + r() * 4f, 0, 34f + r() * 6f);
            game.fx.Tracer(hit + new Vector3(-30f + r() * 3f, 70f, -20f), hit);
            if (tDice.NextDouble() < 0.5) game.fx.Spark(hit);
            // The men fire back, outward.
            if (game.units.Count > 0)
            {
                var u = game.units[tDice.Next(0, game.units.Count)];
                if (u != null && !u.dead)
                {
                    Vector3 p = u.transform.position + Vector3.up * 1.3f;
                    Vector3 to = c + q * new Vector3(r() * 30f, 0.5f, 45f + r() * 10f);
                    game.fx.Muzzle(p, 0.7f, (to - p).normalized);
                    game.fx.Tracer(p, to);
                }
            }
            if (entryHits == 0 && entryT > 0.45f) { entryHits = 1; Blast(c + q * new Vector3(-20f, 0, 30f)); game.sfx.Ui(game.sfx.jet, 0.45f); }
            if (entryHits == 1 && entryT > 0.95f) { entryHits = 2; Blast(c + q * new Vector3(18f, 0, 40f)); }
        }

        void Blast(Vector3 p)
        {
            game.fx.Explosion(p, 7f);
            game.fx.Flame(p, 1.6f);
            game.fx.Smoke(p + Vector3.up * 2f, 6f, 9f);
        }

        void ApplyEntry(float e)
        {
            // Skipped: everything where it ends, without the sounds of all of it at once.
            bool quiet = e >= EntryEnd;
            float h = Ui.Size.y;
            // Letterbox bars, drawn back as the name lands.
            float bars = Ease.OutCubic(Mathf.Clamp01((e - EntryLogo + 0.1f) / 0.35f));
            barTop.style.translate = new Translate(0, -bars * h * 0.14f);
            barBottom.style.translate = new Translate(0, bars * h * 0.14f);
            // The name falls in from big to its size, and lands.
            if (tLogo != null)
            {
                float k = Mathf.Clamp01((e - EntryLogo) / EntrySlam);
                tLogo.style.opacity = k;
                tLogo.style.scale = new Scale(Vector2.one * Mathf.Lerp(2.8f, 1f, k * k));
                if (k >= 1f && !entrySlammed)
                {
                    entrySlammed = true;
                    entryHitAt = quiet ? -9f : e;
                    if (!quiet)
                    {
                        game.sfx.Ui(game.sfx.boom, 0.55f, 0.9f);
                        game.sfx.Ui(game.sfx.heavy, 0.4f);
                        game.rig.Shake(1.2f, game.rig.transform.position);
                        tGlitchIn = 0f;
                    }
                }
                // The screen jolts with it.
                float s = e - entryHitAt;
                float jolt = entrySlammed && s < 0.3f ? (1f - s / 0.3f) : 0f;
                titleMenu.list.style.translate = new Translate(Mathf.Sin(s * 90f) * 7f * jolt, Mathf.Cos(s * 70f) * 4f * jolt);
            }
            float words = Mathf.Clamp01((e - EntryLogo - 0.25f) / 0.25f);
            if (tKicker != null) tKicker.style.opacity = words;
            if (tag != null) tag.style.opacity = words;
            // The choices, one round at a time.
            for (int i = 0; i < titleMenu.items.Count; i++)
            {
                var b = titleMenu.items[i];
                float s = EntryItems + i * EntryStep;
                float k = Mathf.Clamp01((e - s) / EntryFly);
                float w = b.layout.width;
                float from = -(float.IsNaN(w) ? 400f : w + 420f);
                b.style.translate = new Translate(Mathf.Lerp(from, 0f, Ease.OutCubic(k)), 0);
                b.style.opacity = k > 0f ? 1f : 0f;
                Ui.Show(trails[i], k > 0f && e - s < EntryFly + 0.14f);
                trails[i].style.opacity = k < 1f ? 1f : Mathf.Clamp01(1f - (e - s - EntryFly) / 0.14f);
                if (k >= 1f && hitAt[i] < 0f)
                {
                    hitAt[i] = e;
                    if (!quiet) game.sfx.Ui(game.sfx.shot, 0.22f, 1.15f + 0.05f * i);
                }
                if (hitAt[i] >= 0f)
                {
                    float since = e - hitAt[i];
                    flashes[i].style.opacity = Mathf.Clamp01(1f - since / 0.12f);
                    b.label.style.scale = new Scale(Vector2.one * (1f + 0.3f * Mathf.Clamp01(1f - since / 0.12f)));
                    // The spent case, a moment after.
                    if (since >= 0.13f && !cased[i]) { cased[i] = true; if (!quiet) game.sfx.Ui(game.sfx.click, 0.22f, 2.3f + 0.1f * (i % 3)); }
                }
            }
            float rest = Ease.OutCubic(Mathf.Clamp01((e - (EntryItems + titleMenu.items.Count * EntryStep + 0.05f)) / 0.35f));
            if (bestText != null) bestText.style.opacity = rest;
            titleMenu.body.style.opacity = rest;
            titleMenu.body.style.translate = new Translate((1f - rest) * 90f, 0);
            if (tFx != null) tFx.style.opacity = Mathf.Max(bars, 0.0f);
        }

        void EndEntry()
        {
            entryOn = false;
            ApplyEntry(99f);
            Ui.Show(barTop, false);
            Ui.Show(barBottom, false);
            // What the timeline set goes back to the style sheet.
            foreach (var b in titleMenu.items)
            {
                b.style.translate = StyleKeyword.Null;
                b.style.opacity = StyleKeyword.Null;
                b.label.style.scale = StyleKeyword.Null;
            }
            foreach (var t in trails) Ui.Show(t, false);
            foreach (var f in flashes) f.style.opacity = 0f;
            titleMenu.list.style.translate = StyleKeyword.Null;
            titleMenu.body.style.opacity = StyleKeyword.Null;
            titleMenu.body.style.translate = StyleKeyword.Null;
            if (tLogo != null) { tLogo.style.opacity = StyleKeyword.Null; tLogo.style.scale = StyleKeyword.Null; }
            if (tKicker != null) tKicker.style.opacity = StyleKeyword.Null;
            if (tag != null) tag.style.opacity = StyleKeyword.Null;
            if (bestText != null) bestText.style.opacity = StyleKeyword.Null;
            if (tFx != null) tFx.style.opacity = StyleKeyword.Null;
        }

        // A choice pressed: a shot, the round's streak across the screen at its height, then what it does. PLAY wipes
        // to the field: the streak, a flash that closes over the screen, the run, and the flash fading off it.
        void Fire(int k, System.Action act)
        {
            if (entryOn) { entryT = EntryEnd; return; }
            Kick(k, 1f);
            game.sfx.Ui(game.sfx.shot, 0.35f, 1.1f);
            var b = titleMenu.items[k];
            bool play = k == 0 && game.state == GameState.Title;
            var streak = Ui.Box(root, "t-streak");
            streak.style.backgroundImage = trailTex;
            Rect r = b.worldBound;
            Vector2 at = root.WorldToLocal(new Vector2(r.xMax, r.center.y));
            streak.style.top = at.y - 2f;
            streak.style.left = at.x;
            StartCoroutine(Ease.Tween(0.14f, t =>
            {
                streak.style.width = (Ui.Size.x - at.x) * t;
                streak.style.opacity = 1f - t * 0.6f;
            }, Ease.OutCubic));
            StartCoroutine(Later(0.18f, () => streak.RemoveFromHierarchy()));
            // A phone asks for the whole screen as PLAY is pressed (Deploy), which a browser allows only then: no wait.
            if (play && Ui.Touch) play = false;
            if (!play)
            {
                act?.Invoke();
                if (Ui.Shown(titleMenu.body)) StartCoroutine(Ease.Tween(0.18f, t => titleMenu.body.style.opacity = Mathf.Lerp(0.35f, 1f, t), Ease.OutCubic));
                return;
            }
            var wipe = Ui.Box(root, "fill t-wipe");
            wipe.style.top = at.y;
            wipe.style.bottom = Ui.Size.y - at.y;
            StartCoroutine(WipeThen(wipe, at.y, act));
        }

        IEnumerator WipeThen(VisualElement wipe, float y, System.Action act)
        {
            yield return Ease.Tween(0.2f, t =>
            {
                wipe.style.top = y * (1f - t);
                wipe.style.bottom = (Ui.Size.y - y) * (1f - t);
            }, Ease.OutCubic);
            act?.Invoke();
            yield return Ease.Tween(0.35f, t => wipe.style.opacity = 1f - t, Ease.OutCubic);
            wipe.RemoveFromHierarchy();
        }

        static IEnumerator Later(float s, System.Action a)
        {
            yield return new WaitForSecondsRealtime(s);
            a();
        }

        static Texture2D Blob()
        {
            const int n = 48;
            var t = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float dx = (x + 0.5f) / n * 2f - 1f, dy = (y + 0.5f) / n * 2f - 1f;
                    // A star of four points round a hot core.
                    float d = Mathf.Sqrt(dx * dx + dy * dy), star = Mathf.Max(0f, 1f - Mathf.Abs(dx * dy) * 14f) * (1f - d);
                    float a = Mathf.Clamp01(Mathf.Max(1f - d * 1.6f, star * 1.4f));
                    t.SetPixel(x, y, Color.Lerp(new Color(1f, 0.55f, 0.15f, a), new Color(1f, 0.95f, 0.75f, a), Mathf.Clamp01(1f - d * 2.2f)));
                }
            t.Apply();
            return t;
        }

        static Texture2D Trail()
        {
            var t = new Texture2D(64, 1, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            for (int x = 0; x < 64; x++) { float k = x / 63f; t.SetPixel(x, 0, new Color(1f, 0.8f, 0.45f, k * k)); }
            t.Apply();
            return t;
        }
    }
}
