using UnityEngine;
using UnityEngine.UIElements;

namespace Horde
{
    // ---- the title screen's dressing ---------------------------------------------------------------
    //
    // The city behind the title is shown as the feed from a camera over the quarantine zone: darkened edges, grain,
    // scan lines and a slow sweep over it, marks in its corners, LIVE and a running timecode. The name glitches now and
    // then like a program misbehaving, a radio line types itself out along the bottom and a threat readout pulses.
    // Drawn only, from the unscaled clock and dice of its own: nothing the game decides is read or changed.
    public partial class Hud
    {
        // Every new line of words here (and RESTART RUN in the pause menu) goes through this, to be translated in one place.
        static string Tx(string s) { return L.T(s); }

        static readonly string[] RadioLines =
        {
            "ALL UNITS, HOLD THE CORDON",
            "GRIDMIND DRONES OVER THE RIVER",
            "NO RESPONSE FROM THE NORTH SIDE",
            "SUPPLY DROP INBOUND",
            "SURVIVORS SIGHTED, MOVING TO YOU",
            "COMMAND, THIS IS THE LAST CORDON",
        };

        VisualElement tFx, tGrain, tSweep, tDot;
        Label tLogo, tGhostA, tGhostB, tCode, tRadio, tThreatV, tCount, tKicker;
        string tLogoText;
        float tGlitchIn = 3f, tGlitchLeft, tGlitchStep, tJitterT, tCodeT, tRadioT, tShownAt = -1f;
        int tLine = -1, tTyped;
        double tInfected;
        readonly System.Random tDice = new System.Random(20261210);

        void DressTitle()
        {
            // Behind the menu, over the city: one layer for the whole feed.
            tFx = Ui.Box(null, "t-fx");
            titleRoot.Insert(0, tFx);
            var vignette = Ui.Box(tFx, "t-layer");
            vignette.style.backgroundImage = Vignette();
            var lines = Ui.Box(tFx, "t-layer t-lines");
            lines.style.backgroundImage = Lines();
            // One tile the full width and 384 high (a tile is a quad: a small one repeated would be thousands).
            lines.style.backgroundRepeat = new BackgroundRepeat(Repeat.NoRepeat, Repeat.Repeat);
            lines.style.backgroundSize = new BackgroundSize(Length.Percent(100), new Length(384));
            tGrain = Ui.Box(tFx, "t-grain");
            tGrain.style.backgroundImage = Grain();
            tGrain.style.backgroundRepeat = new BackgroundRepeat(Repeat.Repeat, Repeat.Repeat);
            tGrain.style.backgroundSize = new BackgroundSize(new Length(128), new Length(128));
            tSweep = Ui.Box(tFx, "t-sweep");
            tSweep.style.backgroundImage = Sweep();

            // The camera's marks: corners, LIVE and the timecode, where the feed came from.
            foreach (var c in new[] { "t-tl", "t-tr", "t-bl", "t-br" }) Ui.Box(tFx, "t-corner " + c);
            var live = Ui.Box(tFx, "t-live");
            tDot = Ui.Box(live, "t-dot");
            Ui.Text(live, Tx("LIVE"), "t-live-text name");
            tCode = Ui.Text(live, "", "t-code num");
            // Under LIVE: the token this game is paired with, a link to its site (a new tab; the click is the gesture
            // the browser asks for, and the frame that handles it runs well inside it).
            var pair = Ui.Box(tFx, "t-pair");
            Ui.Text(pair, "PAIRED WITH", "t-pair-l name").pickingMode = PickingMode.Ignore;
            Ui.Text(pair, "$SKYNET", "t-pair-v display").pickingMode = PickingMode.Ignore;
            Ui.Text(pair, ">", "t-pair-go name").pickingMode = PickingMode.Ignore;
            pair.pickingMode = PickingMode.Position;
            pair.RegisterCallback<ClickEvent>(e => { e.StopPropagation(); Application.OpenURL(PairUrl); });
            // Along the bottom: the radio and the threat.
            var radio = Ui.Box(tFx, "t-radio");
            Ui.Text(radio, Tx("RADIO"), "t-radio-tag name");
            tRadio = Ui.Text(radio, "", "t-radio-text name");
            var threat = Ui.Box(tFx, "t-threat");
            var row = Ui.Box(threat, "t-threat-row");
            Ui.Text(row, Tx("THREAT LEVEL"), "t-threat-l name dim");
            tThreatV = Ui.Text(row, Tx("SEVERE"), "t-threat-v name");
            var row2 = Ui.Box(threat, "t-threat-row");
            Ui.Text(row2, Tx("MACHINES, EST."), "t-threat-l name dim");
            tCount = Ui.Text(row2, "", "t-count num");
            tInfected = 2400000 + tDice.Next(0, 400000);

            // Over the name: where this is, stencilled.
            tLogo = titleMenu.list.Q<Label>(className: "logo");
            if (tLogo != null)
            {
                tKicker = new Label(Tx("CORDON ZONE") + "  //  " + Tx("SECTOR") + " " + (1 + (game.seed % 9 + 9) % 9)) { pickingMode = PickingMode.Ignore };
                tKicker.AddToClassList("t-kicker");
                tKicker.AddToClassList("name");
                titleMenu.list.Insert(titleMenu.list.IndexOf(tLogo), tKicker);
                tLogoText = tLogo.text;
                int dot = tLogoText.LastIndexOf('.');
                // The program's own name, in the colour of the program: the part from the last dot (a name without
                // one, such as INVASION, is drawn in a single colour).
                if (dot > 0) tLogo.text = tLogoText.Substring(0, dot) + "<color=#F0AC42>" + tLogoText.Substring(dot) + "</color>";
                tGhostA = Ghost("t-ghost-a");
                tGhostB = Ghost("t-ghost-b");
            }

            foreach (var b in titleMenu.items) b.AddToClassList("t-item");
            // The entry, and the choices as rounds (Hud.Entry); PLAY, the prize and the crowd (Hud.Front).
            DressEntry();
            BuildFront();
        }

        const string PairUrl = "https://skynetis.live/";

        Label Ghost(string cls)
        {
            var g = new Label(tLogoText) { pickingMode = PickingMode.Ignore };
            g.AddToClassList("logo");
            g.AddToClassList("display");
            g.AddToClassList("t-ghost");
            g.AddToClassList(cls);
            tLogo.Add(g);
            Ui.Show(g, false);
            return g;
        }

        void UpdateTitle(float dt)
        {
            bool on = game.state == GameState.Title;
            // Auto keeps its step while the title is up (Ui.Hold).
            Ui.Hold = on;
            if (!on || tFx == null || !Ui.Shown(titleRoot)) { tShownAt = -1f; return; }
            float t = Time.unscaledTime;
            if (tShownAt < 0f) tShownAt = t;
            dt = Mathf.Min(dt, 0.1f);
            UpdateEntry(dt);
            UpdateFront(dt);

            // Grain: the noise jumps a few times a second; the sweep rolls down the picture every nine seconds.
            if (!Ui.Calm && (tJitterT -= dt) <= 0f)
            {
                tJitterT = 0.07f;
                tGrain.style.translate = new Translate(-tDice.Next(0, 128), -tDice.Next(0, 128));
            }
            float h = tFx.layout.height;
            Ui.Show(tSweep, !Ui.Calm);
            if (!Ui.Calm && !float.IsNaN(h)) tSweep.style.translate = new Translate(0, Mathf.Repeat(t / 9f, 1f) * (h + 240f) - 240f);

            // LIVE blinks; the timecode runs (hours, minutes, seconds, frames).
            tDot.style.opacity = Ui.Calm || Mathf.Repeat(t, 1.2f) < 0.75f ? 1f : 0.15f;
            if ((tCodeT -= dt) <= 0f)
            {
                tCodeT = 1f / 12f;
                double s = 3 * 3600 + 17 * 60 + (t - tShownAt);
                int fr = (int)((s - System.Math.Floor(s)) * 24);
                long whole = (long)s;
                Ui.Set(tCode, (whole / 3600).ToString("00") + ":" + (whole / 60 % 60).ToString("00") + ":" + (whole % 60).ToString("00") + ":" + fr.ToString("00"));
                tInfected += 1 + tDice.Next(0, 23);
                Ui.Set(tCount, ((long)tInfected).ToString("N0"));
            }
            // The threat breathes, red.
            float p = Ui.Calm ? 1f : 0.5f + 0.5f * Mathf.Sin(t * 2.4f);
            tThreatV.style.color = Color.Lerp(new Color(0.55f, 0.12f, 0.1f), Red, p);

            // The radio: a line typed out, held, cleared, the next.
            tRadioT -= dt;
            if (tLine < 0 || tRadioT <= 0f && tTyped >= Tx(RadioLines[tLine]).Length)
            {
                tLine = (tLine + 1) % RadioLines.Length;
                tTyped = 0;
                tRadioT = 0f;
            }
            string line = Tx(RadioLines[tLine]);
            if (tTyped < line.Length && tRadioT <= 0f)
            {
                tTyped = Ui.Calm ? line.Length : tTyped + 1;
                tRadioT = tTyped >= line.Length ? 4.5f : 0.035f;
            }
            bool caret = !Ui.Calm && (tTyped < line.Length || Mathf.Repeat(t, 0.9f) < 0.5f);
            Ui.Set(tRadio, line.Substring(0, tTyped) + (caret ? "_" : "<alpha=#00>_"));

            // Now and then the name misbehaves for a moment: offset copies in red and amber, a jolt, a flicker.
            if (tLogo == null) return;
            if (tGlitchLeft > 0f)
            {
                tGlitchLeft -= dt;
                if (tGlitchLeft <= 0f)
                {
                    Ui.Show(tGhostA, false);
                    Ui.Show(tGhostB, false);
                    tLogo.style.translate = new Translate(0, 0);
                    tLogo.style.opacity = 1f;
                    tGlitchIn = 3.5f + (float)tDice.NextDouble() * 5f;
                }
                else if ((tGlitchStep -= dt) <= 0f) Glitch();
            }
            // Its flicker runs at over 20 a second: never with Reduce motion and flashing.
            else if (!Ui.Calm && (tGlitchIn -= dt) <= 0f)
            {
                tGlitchLeft = 0.12f + (float)tDice.NextDouble() * 0.16f;
                Ui.Show(tGhostA, true);
                Ui.Show(tGhostB, true);
                Glitch();
            }
        }

        void Glitch()
        {
            tGlitchStep = 0.045f;
            float r() => (float)tDice.NextDouble() * 2f - 1f;
            float k = Ui.Compact ? 0.5f : 1f;
            tGhostA.style.translate = new Translate(-4f * k + r() * 3f * k, r() * 1.5f * k);
            tGhostB.style.translate = new Translate(4f * k + r() * 3f * k, r() * 1.5f * k);
            tLogo.style.translate = new Translate(r() * 2f * k, 0);
            tLogo.style.opacity = 0.75f + 0.25f * (float)tDice.NextDouble();
        }

        // ---- the feed's textures, made once ------------------------------------------------------------

        static Texture2D Vignette()
        {
            const int n = 64;
            var t = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float dx = (x + 0.5f) / n * 2f - 1f, dy = (y + 0.5f) / n * 2f - 1f;
                    float d = Mathf.Sqrt(dx * dx * 0.8f + dy * dy * 1.1f);
                    // Let the centre of the street stay bright while the menu sits in shade.
                    float edge = Mathf.SmoothStep(0f, 0.78f, Mathf.InverseLerp(0.55f, 1.35f, d));
                    float shade = Mathf.SmoothStep(0.76f, 0f, Mathf.InverseLerp(-0.92f, 0.08f, dx));
                    t.SetPixel(x, y, new Color(0.018f, 0.025f, 0.024f, 1f - (1f - edge) * (1f - shade)));
                }
            t.Apply();
            return t;
        }

        static Texture2D Lines()
        {
            var t = new Texture2D(1, 384, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Point };
            for (int y = 0; y < 384; y++) t.SetPixel(0, y, new Color(0, 0, 0, y % 3 == 0 ? 0.55f : 0f));
            t.Apply();
            return t;
        }

        static Texture2D Grain()
        {
            const int n = 128;
            var rnd = new System.Random(1999);
            var t = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Bilinear };
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float v = (float)rnd.NextDouble();
                    t.SetPixel(x, y, v > 0.5f ? new Color(1, 1, 1, (v - 0.5f) * 0.9f) : new Color(0, 0, 0, (0.5f - v) * 0.9f));
                }
            t.Apply();
            return t;
        }

        static Texture2D Sweep()
        {
            var t = new Texture2D(1, 32, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            for (int y = 0; y < 32; y++) t.SetPixel(0, y, new Color(0.9f, 0.85f, 0.7f, Mathf.Sin(y / 31f * Mathf.PI) * 0.05f));
            t.Apply();
            return t;
        }
    }
}
