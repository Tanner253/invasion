using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.UIElements;
using Cursor = UnityEngine.Cursor;

namespace Horde
{
    // How the interface is drawn. Everything is laid out in units that stay the same size to the eye: the panel's
    // scale follows the window, so a desktop always has at least 1000 x 650 of them and a phone at least 640 x 360.
    // Type is drawn at the screen's full resolution whatever the 3D scene is being rendered at.
    public class Ui : MonoBehaviour
    {
        public static Ui I;
        public static VisualElement Root;
        public static float Scale = 1f;      // screen pixels to one unit
        public static bool Compact;          // a phone, or a window as small as one
        public static bool Touch;            // the last thing used was a finger
        public static Vector2 Size;          // of the screen, in units
        public static float Dpr = 1f;        // screen pixels to one CSS pixel
        public static event Action Changed;

        // For trying other screens in the Editor: how many pixels this one packs into a point, a finger for a
        // pointer, and a notch (left, right, top, bottom in CSS px), which the Editor otherwise never has.
        public static float TestDpr = 0;
        public static bool TestTouch;
        public static Vector4 TestInset;
        // The device's main pointer is a finger: a phone or a tablet, whatever was used last.
        public static bool Coarse { get { return HordeCoarse() != 0 || TestTouch; } }

#if UNITY_WEBGL && !UNITY_EDITOR
        [DllImport("__Internal")] static extern float HordeDpr();
        [DllImport("__Internal")] static extern float HordeInset(int side);
        [DllImport("__Internal")] static extern int HordeCoarse();
        [DllImport("__Internal")] static extern int HordeCanFull();
        [DllImport("__Internal")] static extern void HordeFull();
        [DllImport("__Internal")] static extern int HordeCalm();
        [DllImport("__Internal")] static extern void HordeHush(int on);
#else
        static float HordeDpr() { return 1f; }
        static float HordeInset(int side) { return 0f; }
        static int HordeCoarse() { return 0; }
        static int HordeCanFull() { return 1; }
        static void HordeFull() { Screen.fullScreen = !Screen.fullScreen; }
        static int HordeCalm() { return 0; }
        static void HordeHush(int on) { }
#endif

        // Reduce motion and flashing (SETTINGS): camera shake, screen flashes and the title's flicker toned down.
        // Until it is chosen it follows the system's own reduce-motion setting.
        public static bool Calm;
        // The tab is hidden: the page draws no frames then, so the game cannot turn down the sounds already
        // playing; the browser's audio is held instead, and let go on return (Game.Away).
        public static void Hush(bool on) { HordeHush(on ? 1 : 0); }

        public static bool CanFullscreen { get { return HordeCanFull() != 0; } }
        // When full screen was last asked for: a window that blinks out of focus while it changes is not the player leaving.
        public static float FullAt = -9f;
        public static void Fullscreen() { FullAt = Time.unscaledTime; HordeFull(); }

        PanelSettings settings;
        UIDocument doc;
        Vector2Int was;
        float checkT, dprWas;
        Vector4 insetWas;
        bool coarseWas;
        // How the 3D scene keeps up: on Auto it gives up some pixels, then some detail, when frames run long.
        float sum, steady;
        int step;            // 0 everything; each one up gives something away, resolution last of all
        int frames;
        // The game sets this each frame a wave is being fought (not on a menu, in the draft or in a break). Auto gives
        // detail back only on two seconds that were all fight, so quick frames on a still screen do not raise it.
        public static bool Fight;
        // Set while the title is up: Auto holds its step there (a change pops the picture behind the menu) and judges
        // again once a run begins.
        public static bool Hold;
        bool still;
        public static int Graphics { get; private set; }     // 0 auto, 1 high, 2 medium, 3 low
        public static int SizeChoice { get; private set; } = 1;
        static readonly float[] SizeBy = { 0.86f, 1f, 1.18f };

        public static void Boot()
        {
            if (I != null) { I.Make(); return; }
            var go = new GameObject("Ui");
            DontDestroyOnLoad(go);
            I = go.AddComponent<Ui>();
            Graphics = PlayerPrefs.GetInt("graphics", 0);
            SizeChoice = PlayerPrefs.GetInt("uisize", 1);
            Calm = PlayerPrefs.HasKey("calm") ? PlayerPrefs.GetInt("calm") == 1 : HordeCalm() != 0;
            // Here, before the Sfx and the HUD are made and before WebWarm borrows Master: the levels are never
            // read late, nor in the wrong order.
            Sfx.LoadPrefs();
            Touch = HordeCoarse() != 0;
            I.step = I.First();
            I.Make();
        }

        void Make()
        {
            if (doc == null)
            {
                settings = Instantiate(Resources.Load<PanelSettings>("UI/HudPanel"));
                settings.scaleMode = PanelScaleMode.ConstantPixelSize;
                settings.sortingOrder = 100;
                doc = gameObject.AddComponent<UIDocument>();
                doc.panelSettings = settings;
            }
            // Again after a change of language: its CJK face goes first.
            settings.textSettings = LangFonts.Panel();
            Root = doc.rootVisualElement;
            Root.Clear();
            Root.AddToClassList("root");
            Root.pickingMode = PickingMode.Ignore;
            was = Vector2Int.zero;
            Fit();
        }

        // Safari can update the notch and home indicator after the last resize event.
        static Vector4 Insets()
        {
            return TestInset + new Vector4(HordeInset(0), HordeInset(1), HordeInset(2), HordeInset(3));
        }

        void Fit()
        {
            float dpr = TestDpr > 0 ? TestDpr : Mathf.Max(0.5f, HordeDpr());
            was = new Vector2Int(Screen.width, Screen.height);
            dprWas = dpr;
            Dpr = dpr;
            insetWas = Insets();
            float w = Mathf.Max(1f, Screen.width / dpr - insetWas.x - insetWas.y);
            float h = Mathf.Max(1f, Screen.height / dpr - insetWas.z - insetWas.w);
            float wide = Mathf.Clamp(Mathf.Min(h / 780f, w / 1270f) * SizeBy[SizeChoice], 0.8f, 4f);
            if (h / wide < 640f || w / wide < 1080f) wide = Mathf.Clamp(Mathf.Min(h / 660f, w / 1100f), 0.8f, wide);
            // A window driven by a mouse keeps the old rule; a touch screen smaller than a laptop's is a phone, so a
            // 1024 x 600 tablet gets the phone layout too.
            bool coarse = Coarse;
            coarseWas = coarse;
            Compact = h / wide < 600f || w / wide < 1080f || coarse && (h < 640f || w < 1080f);
            // Keep normal phone controls at their original size. Only shrink below 1 when
            // the three cards or the menu would otherwise extend past the safe rectangle.
            float phone = Mathf.Min(Mathf.Max(1f, Mathf.Min(h / 375f, w / 800f)),
                Mathf.Min(w / 700f, h / 340f));
            float s = Compact ? Mathf.Clamp(phone, 0.75f, 1.3f) : wide;
            Scale = s * dpr;
            settings.scale = Scale;
            Size = new Vector2(Screen.width, Screen.height) / Scale;
            // Clear of a notch or a rounded corner.
            Safe = insetWas / s;
            Classes();
            Resolution();
            if (Changed != null) Changed();
        }

        public static Vector4 Safe;

        void Classes()
        {
            Root.EnableInClassList("compact", Compact);
            Root.EnableInClassList("wide", !Compact);
            Root.EnableInClassList("touch", Touch);
            Root.EnableInClassList("mouse", !Touch);
        }

        int set = -1;

        // Where Auto begins: a phone two steps down (or where it settled last time), a very large window one step
        // down, anything else with everything. A phone that keeps its frame rate climbs from there to Best.
        int First()
        {
            if (Touch) return Mathf.Clamp(PlayerPrefs.GetInt("autostep", 2), 1, 5);
            return Screen.width * (float)Screen.height > 5.5e6f ? 1 : 0;
        }

        // The most Auto will ever give: on a phone the full picture at step 1's shadows.
        int Best() { return Touch ? 1 : First(); }

        // Full resolution and full detail unless the machine cannot keep up, or is a phone. On Auto what goes first
        // is what is hardest to see: shadow passes, the modelling of distant bodies, smoothing of edges.
        void Resolution()
        {
            if (Application.platform != RuntimePlatform.WebGLPlayer) return;
            var urp = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
            if (urp == null) return;
            int s = Graphics == 1 ? 0 : Graphics == 2 ? 2 : Graphics == 3 ? 5 : step;
            float px = Mathf.Max(1f, Screen.width * (float)Screen.height);
            float part = s <= 1 ? 1f : s == 2 ? 0.9f : s == 3 ? 0.8f : s == 4 ? 0.66f : 0.5f;
            float v = Mathf.Min(part, Mathf.Sqrt((Touch ? 2.4e6f : 9e6f) / px));
            v = Mathf.Clamp(Mathf.Round(v * 20f) / 20f, 0.3f, 1f);
            if (Mathf.Abs(urp.renderScale - v) > 0.01f) urp.renderScale = v;
            if (set == s) return;
            set = s;
            urp.msaaSampleCount = s == 0 ? 4 : s < 5 ? 2 : 1;
            urp.shadowCascadeCount = s == 0 ? 4 : s < 4 ? 2 : 1;
            urp.shadowDistance = s == 0 ? 300f : s < 4 ? 220f : 130f;
            urp.mainLightShadowmapResolution = s < 2 && !Touch ? 4096 : 2048;
            QualitySettings.anisotropicFiltering = s == 5 ? AnisotropicFiltering.Disable : AnisotropicFiltering.ForceEnable;
            QualitySettings.lodBias = s < 2 ? 2.5f : s < 4 ? 1.5f : 0.8f;
            // A phone has no hardware for these textures: it unpacks them, so it takes them at half the size.
            int skip = Touch && HordeCoarse() != 0 ? 1 : 0;
            if (QualitySettings.globalTextureMipmapLimit != skip) QualitySettings.globalTextureMipmapLimit = skip;
            ZombieHorde.Tier = s;
        }

        public static void SetGraphics(int v)
        {
            Graphics = v;
            PlayerPrefs.SetInt("graphics", v);
            PlayerPrefs.Save();
            I.step = v == 0 ? I.First() : 0;
            I.set = -1;
            I.Resolution();
        }

        public static void SetSize(int v)
        {
            SizeChoice = v;
            PlayerPrefs.SetInt("uisize", v);
            PlayerPrefs.Save();
            I.Fit();
        }

        void Update()
        {
            checkT -= Time.unscaledDeltaTime;
            if (was.x != Screen.width || was.y != Screen.height || checkT <= 0)
            {
                checkT = 1f;
                float dpr = TestDpr > 0 ? TestDpr : Mathf.Max(0.5f, HordeDpr());
                if (was.x != Screen.width || was.y != Screen.height || Mathf.Abs(dpr - dprWas) > 0.01f || Insets() != insetWas || Coarse != coarseWas) Fit();
            }
            // Whichever was used last is what the interface speaks to.
            bool touch = Touch;
            var ts = Touchscreen.current;
            if (ts != null && ts.primaryTouch.press.isPressed) touch = true;
            else if (Mouse.current != null && Mouse.current.delta.ReadValue().sqrMagnitude > 9f && (ts == null || Time.unscaledTime - lastTouch > 1f)) touch = false;
            if (ts != null && ts.primaryTouch.press.isPressed) lastTouch = Time.unscaledTime;
            if (TestTouch) touch = true;
            if (touch != Touch)
            {
                Touch = touch;
                Classes();
                Resolution();
                if (Changed != null) Changed();
            }
            // Judged on two seconds at a time, so one hitch changes nothing.
            float dt = Time.unscaledDeltaTime;
            // Read and put down, so a game that has gone (a restart) does not leave it standing.
            bool fight = Fight;
            Fight = false;
            if (Application.platform != RuntimePlatform.WebGLPlayer || Graphics != 0 || dt > 0.25f || WebWarm.Busy || Hold) { sum = frames = 0; still = false; return; }
            sum += dt;
            frames++;
            still |= !fight;
            if (sum < 2f) return;
            float mean = sum / frames;
            bool fought = !still;
            sum = 0;
            frames = 0;
            still = false;
            // Under 40 frames a second gives a step away, down to the third on a desktop and the fourth on a phone
            // (where a phone always used to start); the steps after that go only under 28.
            if (step < 5 && (mean > 1f / 40f && step < (Touch ? 4 : 3) || mean > 1f / 28f)) { step++; steady = 0; Settled(); }
            else if (fought && mean < 1f / 57f && step > Best() && ++steady >= 5) { step--; steady = 0; Settled(); }
        }

        // A phone starts its next visit where this one's fight settled, not from the top again.
        void Settled()
        {
            if (Touch) { PlayerPrefs.SetInt("autostep", step); PlayerPrefs.Save(); }
            Resolution();
        }

        float lastTouch;

        // ---- questions about the screen ----------------------------------------------------------

        // Input positions run up from the bottom left in pixels; the panel runs down from the top left in units.
        public static Vector2 ToPanel(Vector2 screen) { return new Vector2(screen.x, Screen.height - screen.y) / Scale; }

        public static VisualElement Under(Vector2 screen)
        {
            return Root == null || Root.panel == null ? null : Root.panel.Pick(ToPanel(screen));
        }

        public static bool Over(Vector2 screen)
        {
            var e = Under(screen);
            return e != null && e != Root;
        }

        // A distance on screen that feels the same on any device.
        public static float Px(float units) { return units * Scale; }

        // ---- making things -----------------------------------------------------------------------

        public static VisualElement Box(VisualElement parent, string classes)
        {
            var e = new VisualElement { pickingMode = PickingMode.Ignore };
            Put(e, parent, classes);
            return e;
        }

        public static Plate Plate(VisualElement parent, string classes)
        {
            var e = new Plate();
            Put(e, parent, classes);
            return e;
        }

        public static Label Text(VisualElement parent, string text, string classes)
        {
            var e = new Label(text) { pickingMode = PickingMode.Ignore, enableRichText = true };
            Put(e, parent, classes);
            if (Has(classes, "card-name") || Has(classes, "card-role") || Has(classes, "card-cost") || Has(classes, "hq-text") || Has(classes, "perk-text")) Fit(e, 7f);
            return e;
        }

        static bool Has(string classes, string c) { return (" " + classes + " ").Contains(" " + c + " "); }

        // A one-line label whose words are wider than its box (a translation longer than the English) is drawn
        // smaller until they fit, down to min; English fits at the style sheet's size and is left alone. The box is
        // what the parent leaves it beside its other children. Checked a few times a second, measuring only when the
        // text or the room changed.
        public static void Fit(Label l, float min)
        {
            float nat = 0f, pw0 = -1f, lastS = -1f, lastAvail = -1f;
            bool inline = false;
            string lastText = null;
            l.schedule.Execute(() =>
            {
                var p = l.parent;
                if (p == null || l.panel == null) return;
                float pw = p.contentRect.width;
                if (float.IsNaN(pw) || pw <= 1f) return;
                if (Mathf.Abs(pw - pw0) > 0.5f)
                {
                    // New room (resize, compact layout): go back to the style sheet's size and look again next time.
                    pw0 = pw; lastText = null;
                    if (inline) { l.style.fontSize = StyleKeyword.Null; inline = false; return; }
                }
                var rs = l.resolvedStyle;
                if (rs.whiteSpace == WhiteSpace.Normal)
                {
                    // Wrapping text (a perk on a large screen) has room below: only one-line text is fitted.
                    if (inline) { l.style.fontSize = StyleKeyword.Null; inline = false; }
                    return;
                }
                if (!inline) nat = rs.fontSize;
                if (nat <= 0f || string.IsNullOrEmpty(l.text)) return;
                float avail = pw - rs.marginLeft - rs.marginRight - rs.paddingLeft - rs.paddingRight;
                if (rs.position != Position.Absolute && p.resolvedStyle.flexDirection == FlexDirection.Row)
                    foreach (var c in p.Children())
                        if (c != l && c.resolvedStyle.display != DisplayStyle.None && c.resolvedStyle.position != Position.Absolute)
                            avail -= c.layout.width + c.resolvedStyle.marginLeft + c.resolvedStyle.marginRight;
                float s = rs.fontSize;
                if (avail <= 1f || l.text == lastText && s == lastS && Mathf.Abs(avail - lastAvail) < 0.5f) return;
                lastText = l.text; lastS = s; lastAvail = avail;
                float w = l.MeasureTextSize(l.text, 0f, VisualElement.MeasureMode.Undefined, 0f, VisualElement.MeasureMode.Undefined).x;
                if (w <= 0f) return;
                float want = Mathf.Min(nat, Mathf.Max(min, Mathf.Floor(s * avail * 0.97f / w * 2f) / 2f));
                bool over = w > avail + 0.5f;
                if (over ? want < s - 0.01f : want > s + 0.75f)
                {
                    if (want >= nat - 0.01f) { l.style.fontSize = StyleKeyword.Null; inline = false; }
                    else { l.style.fontSize = want; inline = true; }
                }
            }).Every(200);
        }

        public static VisualElement Icon(VisualElement parent, Texture2D tex, string classes)
        {
            var e = Box(parent, "icon " + classes);
            e.style.backgroundImage = tex;
            return e;
        }

        public static Btn Button(VisualElement parent, string text, string classes, Action click)
        {
            var e = new Btn(text, click);
            Put(e, parent, "btn " + classes);
            if ((Has(classes, "tab") || Has(classes, "tool")) && !Has(classes, "depot-btn")) Fit(e.label, 7f);
            return e;
        }

        static void Put(VisualElement e, VisualElement parent, string classes)
        {
            foreach (var c in classes.Split(' ')) if (c.Length > 0) e.AddToClassList(c);
            if (parent != null) parent.Add(e);
        }

        public static void Show(VisualElement e, bool on)
        {
            var d = on ? DisplayStyle.Flex : DisplayStyle.None;
            if (e.style.display != d) e.style.display = d;
        }

        public static bool Shown(VisualElement e) { return e.style.display != DisplayStyle.None; }

        public static void Set(Label l, string s) { if (l.text != s) l.text = s; }
    }

    // A panel with two corners cut off, drawn as lines so that it is sharp at any size. Its colours come from the
    // style sheet: --fill, --edge, --cut.
    public class Plate : VisualElement
    {
        static readonly CustomStyleProperty<Color> Fill = new CustomStyleProperty<Color>("--fill"), Edge = new CustomStyleProperty<Color>("--edge");
        static readonly CustomStyleProperty<float> Cut = new CustomStyleProperty<float>("--cut"), Line = new CustomStyleProperty<float>("--line"), Inset = new CustomStyleProperty<float>("--inset");
        Color fill = new Color(0, 0, 0, 0.8f), edge = new Color(1, 1, 1, 0.2f);
        // Drawn this much smaller than it is, top and bottom: a button whose finger area is taller than its plate.
        float cut = 10f, line = 1.2f, inset;

        public Plate()
        {
            generateVisualContent += Draw;
            RegisterCallback<CustomStyleResolvedEvent>(e =>
            {
                if (e.customStyle.TryGetValue(Fill, out Color f)) fill = f;
                if (e.customStyle.TryGetValue(Edge, out Color d)) edge = d;
                if (e.customStyle.TryGetValue(Cut, out float c)) cut = c;
                if (e.customStyle.TryGetValue(Line, out float l)) line = l;
                inset = e.customStyle.TryGetValue(Inset, out float i) ? i : 0f;
                MarkDirtyRepaint();
            });
        }

        void Draw(MeshGenerationContext ctx)
        {
            float w = layout.width, h = layout.height;
            if (w < 2 || h < 2 || float.IsNaN(w)) return;
            float y0 = Mathf.Clamp(inset, 0, h * 0.4f), y1 = h - y0;
            h = y1 - y0;
            float c = Mathf.Min(cut, Mathf.Min(w, h) * 0.4f), o = line * 0.5f;
            var p = ctx.painter2D;
            p.fillColor = fill;
            p.strokeColor = edge;
            p.lineWidth = line;
            p.BeginPath();
            p.MoveTo(new Vector2(o, y0 + o));
            p.LineTo(new Vector2(w - c, y0 + o));
            p.LineTo(new Vector2(w - o, y0 + c));
            p.LineTo(new Vector2(w - o, y1 - o));
            p.LineTo(new Vector2(c, y1 - o));
            p.LineTo(new Vector2(o, y1 - c));
            p.ClosePath();
            p.Fill();
            if (line > 0) p.Stroke();
        }
    }

    // A button. It acts when the press ends on it, for a mouse or any finger, and never takes the keyboard.
    // A finger held on it for a moment (hold) does not press it: it shows what it is, or adds to a selection.
    // A mouse cannot hold, so a mouse resting on it for a moment gets the same words, until it leaves or presses:
    // unless the button has a hover of its own, or its hold does something instead of saying something (holdActs).
    public class Btn : Plate
    {
        public readonly Label label;
        public Action click, dbl;
        // A right-click by a mouse (on a train button: keep training it).
        public Action alt;
        public Action<bool> hover;
        // A long press by a finger: true when it starts, false when the finger lifts or slides off.
        public Action<bool> hold;
        public const float HoldTime = 0.45f, RestTime = 0.4f;
        // The hold acts (adds a kind to the selection, stores a group): a resting mouse must not set it off.
        public bool holdActs;
        // The button whose words a resting mouse is being shown, while its hold is being called: whoever draws the
        // words can put them beside it.
        public static Btn Resting;
        int held = -1;
        float lastT;
        bool holding, resting;
        IVisualElementScheduledItem holdCheck, restCheck;

        public Btn(string text, Action onClick)
        {
            click = onClick;
            focusable = false;
            label = new Label(text) { pickingMode = PickingMode.Ignore };
            label.AddToClassList("btn-text");
            if (!string.IsNullOrEmpty(text)) Add(label);
            RegisterCallback<PointerDownEvent>(e =>
            {
                if (e.pointerType == UnityEngine.UIElements.PointerType.mouse && e.button == 1 && alt != null) { alt(); e.StopPropagation(); return; }
                if (e.pointerType == UnityEngine.UIElements.PointerType.mouse && e.button != 0) return;
                Unrest();
                held = e.pointerId;
                holding = false;
                this.CapturePointer(e.pointerId);
                AddToClassList("down");
                e.StopPropagation();
                if (hold != null && e.pointerType != UnityEngine.UIElements.PointerType.mouse)
                {
                    heldId = e.pointerId;
                    if (holdCheck != null) holdCheck.Pause();
                    holdCheck = schedule.Execute(HoldNow).StartingIn((long)(HoldTime * 1000f));
                }
            });
            RegisterCallback<PointerUpEvent>(e =>
            {
                if (held != e.pointerId) return;
                bool on = ContainsPoint(this.WorldToLocal(e.position)), was = holding;
                Drop();
                this.ReleasePointer(e.pointerId);
                e.StopPropagation();
                if (!on || !enabledSelf || was) return;
                if (dbl != null && Time.unscaledTime - lastT < (Ui.Touch ? 0.35f : 0.32f)) { lastT = 0; dbl(); return; }
                lastT = Time.unscaledTime;
                if (click != null) click();
            });
            RegisterCallback<PointerCancelEvent>(e => Drop());
            RegisterCallback<PointerCaptureOutEvent>(e => Drop());
            RegisterCallback<PointerEnterEvent>(e =>
            {
                if (hover != null) { hover(true); return; }
                if (hold == null || holdActs || Ui.Touch || e.pointerType != UnityEngine.UIElements.PointerType.mouse) return;
                Unrest();
                restCheck = schedule.Execute(RestNow).StartingIn((long)(RestTime * 1000f));
            });
            RegisterCallback<PointerLeaveEvent>(e => { if (hover != null) hover(false); Unrest(); });
            RegisterCallback<DetachFromPanelEvent>(e => Unrest());
        }

        // The mouse has stayed on it: its words go up, and a look every quarter second takes them down again if the
        // button has gone from under the pointer without a leave (hidden, or moved by a new layout).
        void RestNow()
        {
            if (resting)
            {
                var m = Mouse.current;
                var e = m == null ? null : Ui.Under(m.position.ReadValue());
                while (e != null && e != this) e = e.parent;
                if (e == null) Unrest();
                return;
            }
            if (hold == null || held >= 0 || Ui.Touch) { Unrest(); return; }
            resting = true;
            Resting = this;
            hold(true);
            Resting = null;
            restCheck = schedule.Execute(RestNow).Every(250);
        }

        void Unrest()
        {
            if (restCheck != null) { restCheck.Pause(); restCheck = null; }
            if (!resting) return;
            resting = false;
            if (hold != null) hold(false);
        }

        int heldId = -1;

        void HoldNow()
        {
            if (held < 0 || held != heldId || holding || hold == null) return;
            holding = true;
            hold(true);
        }

        // For tests and for other code: what a long press does.
        public void Hold(bool on) { if (hold != null) hold(on); }

        void Drop()
        {
            held = -1;
            heldId = -1;
            if (holding && hold != null) hold(false);
            holding = false;
            RemoveFromClassList("down");
        }
    }

    // A row or column that can be pushed along with a finger, the wheel or a drag, for when there is more than fits.
    // Presses go through to what is inside it unless they turn into a drag. A solid one also takes presses on its own
    // text and gaps, so a page of plain words can be dragged and wheeled; that is for pages on a screen that already
    // stops every press (a menu, the tech tree). The others let a press on a gap through to the ground behind.
    public class Slide : VisualElement
    {
        public readonly VisualElement inner;
        readonly VisualElement fadeA, fadeB;
        static Texture2D fadeAcross, fadeDown;
        readonly bool across;
        float at, from, start;
        int id = -1;
        bool moved;

        public Slide(bool horizontal, bool solid = false)
        {
            across = horizontal;
            AddToClassList("slide");
            inner = new VisualElement { pickingMode = PickingMode.Ignore };
            inner.AddToClassList("slide-inner");
            inner.style.flexDirection = across ? FlexDirection.Row : FlexDirection.Column;
            Add(inner);
            // A shade at a cut edge says there is more that way.
            fadeA = Fade(false);
            fadeB = Fade(true);
            pickingMode = solid ? PickingMode.Position : PickingMode.Ignore;
            RegisterCallback<PointerDownEvent>(e =>
            {
                id = e.pointerId; moved = false; start = across ? e.position.x : e.position.y; from = at;
                // A press on the slide itself (a solid one's text or gap) has nothing inside to keep the pointer, so
                // the slide keeps it: the drag is followed off its edge and its end is always seen.
                if (e.target == this) this.CapturePointer(e.pointerId);
            }, TrickleDown.TrickleDown);
            RegisterCallback<PointerMoveEvent>(e =>
            {
                if (id != e.pointerId) return;
                float d = (across ? e.position.x : e.position.y) - start;
                if (!moved && Mathf.Abs(d) > 9f && Room > 1f)
                {
                    moved = true;
                    this.CapturePointer(e.pointerId);
                }
                if (moved) Move(from + d);
            }, TrickleDown.TrickleDown);
            RegisterCallback<PointerUpEvent>(e => { if (id == e.pointerId) { id = -1; if (this.HasPointerCapture(e.pointerId)) this.ReleasePointer(e.pointerId); } }, TrickleDown.TrickleDown);
            RegisterCallback<PointerCancelEvent>(e => { id = -1; if (this.HasPointerCapture(e.pointerId)) this.ReleasePointer(e.pointerId); });
            RegisterCallback<WheelEvent>(e => { Move(at - e.delta.y * 14f); e.StopPropagation(); });
            RegisterCallback<GeometryChangedEvent>(e => Move(at));
            inner.RegisterCallback<GeometryChangedEvent>(e => Move(at));
        }

        VisualElement Fade(bool end)
        {
            if (fadeAcross == null)
            {
                fadeAcross = new Texture2D(16, 1, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
                fadeDown = new Texture2D(1, 16, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
                for (int i = 0; i < 16; i++)
                {
                    var c = new Color(0.03f, 0.035f, 0.03f, Mathf.Pow(1f - i / 15f, 1.4f) * 0.9f);
                    fadeAcross.SetPixel(i, 0, c);
                    fadeDown.SetPixel(0, 15 - i, c);
                }
                fadeAcross.Apply();
                fadeDown.Apply();
            }
            var f = new VisualElement { pickingMode = PickingMode.Ignore };
            f.AddToClassList("slide-fade");
            f.style.position = Position.Absolute;
            f.style.backgroundImage = across ? fadeAcross : fadeDown;
            if (across)
            {
                f.style.top = 0; f.style.bottom = 0; f.style.width = 22;
                if (end) { f.style.right = 0; f.style.rotate = new Rotate(180); } else f.style.left = 0;
            }
            else
            {
                f.style.left = 0; f.style.right = 0; f.style.height = 22;
                if (end) { f.style.bottom = 0; f.style.rotate = new Rotate(180); } else f.style.top = 0;
                // A dark shade on a dark page hardly shows, so a column also gets an amber chevron pointing the way.
                var g = new Glyph("more", 0) { ink = new Color(0.94f, 0.14f, 0.19f) };
                g.style.position = Position.Absolute;
                g.style.width = 18; g.style.height = 18;
                g.style.left = Length.Percent(50); g.style.marginLeft = -9; g.style.top = 2;
                g.style.rotate = new Rotate(-90);
                f.Add(g);
            }
            f.style.display = DisplayStyle.None;
            Add(f);
            return f;
        }

        float Room { get { return across ? inner.layout.width - layout.width : inner.layout.height - layout.height; } }

        // Whether there is more to see further along, or back towards the start.
        public bool MoreAfter { get { float r = Room; return !float.IsNaN(r) && r > 1f && at > -r + 2f; } }
        public bool MoreBefore { get { return at < -2f; } }
        public void Nudge(float by) { Move(at + by); }

        void Move(float to)
        {
            float room = Room;
            if (float.IsNaN(room)) return;
            at = Mathf.Clamp(to, -Mathf.Max(0, room), 0);
            inner.style.translate = across ? new Translate(at, 0) : new Translate(0, at);
            Ui.Show(fadeA, MoreBefore);
            Ui.Show(fadeB, MoreAfter);
        }
    }
}
