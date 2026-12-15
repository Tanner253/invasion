using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace Horde
{
    // The interface during play: what you have along the top, the army and the deck of things to buy along the
    // bottom, and words on the field. The same parts are arranged differently on a desktop and on a phone; the
    // sizes are all in Resources/UI/Hud.uss. Menus, marks in the world and the gunner's screen are in the other parts.
    public partial class Hud : MonoBehaviour
    {
        static readonly Color Bone = new Color(0.933f, 0.898f, 0.898f), Dim = new Color(0.55f, 0.486f, 0.478f), Amber = new Color(0.94f, 0.14f, 0.19f),
            Red = new Color(1f, 0.3f, 0.27f), Green = new Color(0.57f, 0.745f, 0.415f);

        Game game;
        RtsController ctrl;
        readonly Texture2D[] icons = new Texture2D[21];
        VisualElement root, play, markLayer, top, bottom, mid, shadeTop, shadeBottom, baseRow, tabs, deck, deckBody, flash, fade, boxSel, armySlot;
        VisualElement stack, centre, waveBlock, callRow, topGap, topLeft, alerts;
        Slide cardSlide, armySlide;
        float refresh, shownSupply, shownHq = 1f;

        static int[] Drawn = { 0, 0, 0, 0, 0, 0, 1, 2, 3, 4, 7, 5, 6, 8, 10, 11, 0, 9, 5, 5, 5 };

        public void Init(Game g)
        {
            game = g;
            ctrl = g.ctrl;
            root = Ui.Root;
            for (int i = 0; i < icons.Length; i++)
            {
                // old sheet: 0 men, 1 flame, 2 truck, 3 bags, 4 wire, 5 strike, 6 charge, 7 gun, 8 building, 9 scope, 10 tent, 11 supply
                if (i < 6) icons[i] = Resources.Load<Texture2D>("UI/weapon_" + i);
                else if (i >= 17) icons[i] = Resources.Load<Texture2D>("UI/weapon_" + (i - 11));
                if (icons[i] == null) icons[i] = Resources.Load<Texture2D>("UI/icon_" + Drawn[i]);
            }
            root.Clear();
            // The shades run to the screen's edges, under the notch and the home bar too; everything else keeps clear.
            shadeTop = Ui.Box(root, "shade-top");
            shadeTop.style.backgroundImage = Fade(true);
            shadeBottom = Ui.Box(root, "shade-bottom");
            shadeBottom.style.backgroundImage = Fade(false);
            markLayer = Ui.Box(root, "fill");
            play = Ui.Box(root, "fill");
            BuildPlay();
            BuildMarks();
            BuildJuice();
            BuildDraft();
            BuildTech();
            BuildSight();
            BuildTitle();
            BuildPause();
            BuildEnd();
            flash = Ui.Box(root, "fill");
            fade = Ui.Box(root, "fill");
            boxSel = Ui.Box(root, "box-sel");
            Ui.Show(boxSel, false);
            shownSupply = game.supply;
            Ui.Changed -= Relayout;
            Ui.Changed += Relayout;
            Relayout();
            OnStateChanged(false);
        }

        void OnDestroy() { Ui.Changed -= Relayout; }

        // ---- play ------------------------------------------------------------------------------

        Label supplyText, incomeText, forceText, waveText, waveSub, scoreText, multText, downText, hqText, bannerTitle, bannerSub, tipLabel, modeText;
        VisualElement waveFill, hqFill, banner, toasts, coach, modeBar, meterFill;
        // The multiplier flashes as it steps (green up, red down); the meter under it eases to where it is.
        float multFlash, shownMeter;
        bool multUp;
        int clockTold;
        Btn callBtn, draftBtn, speedBtn, fullBtn, modeOk, modeTurn, modeUndo, modeEnd, depotBtn;
        Glyph muteGlyph;
        Plate modeBox;
        readonly List<Label> toast = new List<Label>();
        readonly List<float> toastLife = new List<float>();
        Coroutine bannerCo;

        static Texture2D Fade(bool up)
        {
            var t = new Texture2D(1, 32, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            for (int y = 0; y < 32; y++) t.SetPixel(0, y, new Color(0.02f, 0.02f, 0.02f, Mathf.Pow((up ? y : 31 - y) / 31f, 1.5f) * 0.66f));
            t.Apply();
            return t;
        }

        // A camera jump only. Scan the same awake contacts as the minimap, only on demand.
        public void FocusWave()
        {
            if (game.state != GameState.Playing || game.techOpen || game.spectre != null || Intro.Running) return;
            var h = game.horde;
            Vector3 post = game.hq.pos, target = post;
            float best = float.PositiveInfinity;
            if (game.waveActive)
            {
                for (int i=0; i<h.count; i++)
                {
                    if (h.Asleep(i)) continue;
                    Vector3 p = new Vector3(h.px[i], 0, h.pz[i]);
                    float d = (p-post).sqrMagnitude;
                    if (d < best) { target = p; best = d; }
                }
            }
            if (float.IsPositiveInfinity(best))
                foreach (var push in game.pushes)
                    if (push.left > 0 && push.start < best) { target = push.at; best = push.start; }

            if (game.rig.street) game.rig.ToggleStreet();
            game.rig.Focus(target, Ui.Compact ? 48f : 64f);
        }

        void BuildPlay()
        {
            top = Ui.Box(play, "top");
            var left = topLeft = Ui.Box(top, "top-side");
            Ui.Icon(left, icons[15], "supply-icon amber");
            supplyText = Ui.Text(left, "0", "supply num sh");
            incomeText = Ui.Text(left, "", "income green sh");
            Ui.Icon(left, icons[16], "force-icon dim");
            forceText = Ui.Text(left, "", "force num sh");
            // Close to the force limit: one press starts placing a Depot.
            depotBtn = Ui.Button(left, L.T("BUILD DEPOT"), "tool depot-btn", () => { if (game.state == GameState.Playing && !game.Held) ctrl.Place(StructType.Depot); });
            depotBtn.hold = on => { if (on) ShowInfo(L.T("BUILD DEPOT"), L.F("{0} supply", SiteSpec.Of(StructType.Depot).cost), L.T("Your force is at or near its limit, so nobody more can be trained. Each Depot adds to the limit. Press to place one."), null); else HideInfo(); };
            Ui.Show(depotBtn, false);

            topGap = Ui.Box(top, "top-mid top-gap");
            stack = Ui.Box(play, "stack");
            centre = Ui.Box(stack, "top-mid");
            // On a phone the wave, CALL NOW and UPGRADE sit in the top bar itself, one row.
            var jump = new Btn("", FocusWave);
            jump.AddToClassList("wave-block");
            centre.Add(jump);
            jump.hold = on =>
            {
                if (!on) { HideInfo(); return; }
                ShowInfo(waveText.text, Ui.Touch ? null : "J", L.T("Jump to the machine closest to the post during a wave, or the next attack between waves. Pink dots on the map fire lasers. Cyan marks selected troops."), null);
            };
            waveBlock = jump;
            waveText = Ui.Text(waveBlock, "", "wave display sh");
            waveFill = Ui.Box(Ui.Box(waveBlock, "wave-bar"), "wave-fill");
            waveSub = Ui.Text(waveBlock, "", "wave-sub sh");
            callRow = Ui.Box(centre, "row call-row");
            callBtn = Ui.Button(callRow, L.T("CALL WAVE"), "call go", () => { game.didCall = true; game.Do(Op.Wave); });
            callBtn.hold = on =>
            {
                if (!on) { HideInfo(); return; }
                int n = Mathf.RoundToInt(Mathf.Min(game.waveTimer, 60f));
                ShowInfo(Ui.Compact ? L.T("CALL NOW") : L.T("CALL WAVE"), L.F("+{0} supply", n), L.F("Starts the next wave now. +{0} supply for the seconds skipped: one for each, 60 at most.", n) + (Ui.Touch ? "" : L.T(" Key: Space.")), null);
            };
            draftBtn = Ui.Button(callRow, L.T("UPGRADE"), "call draft-btn", () => game.OpenDraft(true));

            var right = Ui.Box(top, "top-side top-right");
            // The score, its multiplier and the meter to the next step (Game.Score).
            var sc = Ui.Box(right, "score");
            var scRow = Ui.Box(sc, "score-row");
            Ui.Text(scRow, L.T("SCORE"), "score-l dim sh");
            scoreText = Ui.Text(scRow, "0", "score-n num sh");
            multText = Ui.Text(scRow, "x1", "score-x num amber sh");
            meterFill = Ui.Box(Ui.Box(sc, "score-bar"), "score-fill");
            // How many are down this run (the end screen's HOSTILES DOWN), small under the score; not on a phone.
            downText = Ui.Text(sc, "", "score-down dim sh");
            var hq = Ui.Box(right, "hq");
            hq.pickingMode = PickingMode.Position;
            hq.RegisterCallback<PointerDownEvent>(e => { game.rig.Home(); ctrl.Pick(game.hq); e.StopPropagation(); });
            var hqRow = Ui.Box(hq, "hq-row");
            hqText = Ui.Text(hqRow, "", "hq-text dim sh");
            var track = Ui.Box(Ui.Box(hq, "hq-bar"), "hq-track");
            hqTrail = Ui.Box(track, "hq-trail");
            hqFill = Ui.Box(track, "hq-fill");
            postWarning = Ui.Box(null, "post-warning");
            play.Insert(0, postWarning);
            Ui.Show(postWarning, false);
            speedBtn = Ui.Button(right, "1x", "tool", () => game.CycleSpeed());
            speedBtn.hold = on => { if (on) ShowInfo(L.T("GAME SPEED"), game.speed.ToString("0.#") + "x", (game.SlowAllowed ? L.T("How fast the fight runs: 0.5x, 1x, 2x or 3x. Each press goes to the next.") : L.T("How fast the fight runs: 1x, 2x or 3x. Each press goes to the next.")) + (Ui.Touch ? "" : L.T(" Key: L.")), null); else HideInfo(); };
            fullBtn = Ui.Button(right, "", "tool desk-only", Ui.Fullscreen);
            fullBtn.Add(new Glyph("full", 18));
            fullBtn.hold = on => { if (on) ShowInfo(L.T("FULL SCREEN"), null, L.T("Fills the screen with the game, or goes back to a window."), null); else HideInfo(); };
            Ui.Show(fullBtn, Ui.CanFullscreen);
            var stats = Ui.Button(right, L.T("STATS"), "tool desk-only", ToggleStats);
            stats.hold = on => { if (on) ShowInfo(L.T("RUN STATS"), null, L.T("Shows or hides what this run's upgrades have changed: every number that differs from the start. Key: I."), null); else HideInfo(); };
            // Sound off and on, the levels kept. Not on a phone, whose bar has no room: there it is in SETTINGS.
            var mute = Ui.Button(right, "", "tool desk-only", () => game.sfx.SetMuted(!Sfx.Muted));
            muteGlyph = new Glyph("sound", 18);
            mute.Add(muteGlyph);
            mute.hold = on => { if (on) ShowInfo(L.T("SOUND"), null, L.T("Turns all sound off or back on. Each kind has its own level in SETTINGS.") + (Ui.Touch ? "" : L.T(" Key: N.")), null); else HideInfo(); };
            var pause = Ui.Button(right, "", "tool", () => game.AskPause());
            pause.Add(new Glyph("pause", 16));
            pause.hold = on => { if (on) ShowInfo(L.T("PAUSE"), null, L.T("Stops the fight and opens the menu: this run so far, how to play, settings.") + (Ui.Touch ? "" : L.T(" Keys: P or Esc.")), null); else HideInfo(); };

            toasts = Ui.Box(play, "toasts");
            for (int i = 0; i < 4; i++)
            {
                var t = Ui.Text(toasts, "", "toast sh");
                // One line each: a long one (or a long translation) is drawn smaller, then cut short.
                Ui.Fit(t, 12f);
                toast.Add(t);
                toastLife.Add(0);
            }
            banner = Ui.Box(stack, "banner");
            bannerTitle = Ui.Text(banner, "", "banner-title display sh");
            bannerSub = Ui.Text(banner, "", "banner-sub sh");
            Ui.Show(banner, false);

            // The NEXT line, and the one-time tips in its place (Hud.Next).
            coach = Ui.Box(stack, "coach");
            BuildNext();

            // On a phone: Repair all and Build Depot, as pills down the right side under the bar.
            alerts = Ui.Box(play, "alerts");

            bottom = Ui.Box(play, "bottom");
            map = Ui.Plate(bottom, "map");
            minimap = new Minimap(game);
            map.Add(minimap);
            mid = Ui.Plate(bottom, "mid");
            idle = Ui.Box(mid, "idle");
            Ui.Text(idle, L.T("NOTHING PICKED"), "info-name name");
            idleText = Ui.Text(idle, "", "idle-text dim");
            BuildInfo();
            BuildOrders();
            armySlot = Ui.Box(mid, "");
            deck = Ui.Box(bottom, "deck");
            BuildDeck();
            baseRow = Ui.Box(bottom, "base-row");

            modeBar = Ui.Box(play, "modebar");
            var mb = modeBox = Ui.Plate(modeBar, "mode-box");
            modeText = Ui.Text(mb, "", "mode-text");
            modeTurn = Ui.Button(mb, L.T("TURN"), "mode-btn", () => ctrl.Turn());
            modeUndo = Ui.Button(mb, L.T("UNDO"), "mode-btn", () => ctrl.UndoLast());
            modeOk = Ui.Button(mb, L.T("CONFIRM"), "mode-btn go", () => ctrl.Confirm());
            modeEnd = Ui.Button(mb, L.T("DONE"), "mode-btn", () => ctrl.Cancel());
            Ui.Show(modeBar, false);

            statPanel = Ui.Plate(play, "stat-panel");
            statText = Ui.Text(statPanel, "", "stat-text");
            statText.enableRichText = true;
            statPanel.pickingMode = PickingMode.Ignore;
            statsOn = PlayerPrefs.GetInt("stats", 0) != 0;
            Ui.Show(statPanel, statsOn);

            tipLabel = Ui.Text(play, "", "tip");
            Ui.Show(tipLabel, false);
            BuildPhone();
            BuildGuide();
        }

        Plate map, statPanel;
        Label statText;
        bool statsOn;
        float statT;

        // What this run has done to the numbers, always on screen while wanted. I toggles it.
        void ToggleStats()
        {
            statsOn = !statsOn;
            PlayerPrefs.SetInt("stats", statsOn ? 1 : 0);
            PlayerPrefs.Save();
            Ui.Show(statPanel, statsOn);
            statT = 0;
            game.sfx.Ui(game.sfx.click, 0.5f);
        }
        VisualElement idle;
        float Margin;
        Label idleText;

        // ---- the deck: recruit, build, support ---------------------------------------------------

        class Card
        {
            public Btn el;
            public Label cost, key, name;
            public VisualElement cool;
            public Func<int> price;
            public Func<float> wait;
            public Func<bool> active, busy;
            public Action act;
            // A kind of soldier not yet trainable: what is missing, in a word and in full.
            public Func<string> needs, needsLong, countText, facts;
            public Label count, role;
            public Glyph padlock;
            // What it is for, and a bar along its foot filling toward its price while the bank is short of it.
            public string roleText;
            public VisualElement save, saveFill;
            // The whole cooldown, so the ring empties exactly as the timer runs out.
            public Func<float> full;
            public string title, text;
            // A name too wide for a phone's 64-wide card, and the shorter one it shows there (COMMS).
            public string label, shortLabel;
            // Where it sits in the tech tree, lit when a locked card is pressed.
            public string tech;
        }

        readonly List<Card>[] decks = { new List<Card>(), new List<Card>(), new List<Card>() };
        readonly Btn[] tab = new Btn[3];
        readonly VisualElement[] cardRow = new VisualElement[3];
        int open = 0;
        Card hoverCard;
        Plate deckTip;
        Label tipName, tipCost, tipText;
        Btn restoreBtn;

        static readonly string[] Short = { L.N("RIFLEMAN"), L.N("ASSAULT"), L.N("BREACHER"), L.N("GUNNER"), L.N("SNIPER"), L.N("GRENADIER"), L.N("FLAMER"), L.N("MEDIC"), L.N("GUN TRUCK"), L.N("HELICOPTER") };
        static readonly string[] Role = { L.N("All-round"), L.N("Fast, close in"), L.N("Close, tough"), L.N("Holds a line"), L.N("Long range"), L.N("Blasts crowds"), L.N("Burns crowds"), L.N("Heals"), L.N("Armoured, fast"), L.N("Flies anywhere") };
        static string RoleOf(StructType t)
        {
            switch (t)
            {
                case StructType.Sandbag: return L.T("Cheap wall");
                case StructType.Barrier: return L.T("Strong wall");
                case StructType.Wire: return L.T("Slows them");
                case StructType.Barrel: return L.T("Fire trap");
                case StructType.Nest: return L.T("Fires by itself");
                case StructType.Mortar: return L.T("Long range");
            }
            return L.T("A second post");
        }
        static readonly int[] UnitIcon = { 0, 1, 2, 3, 4, 5, 6, 17, 7, 18 };

        void BuildDeck()
        {
            deckTip = Ui.Plate(deck, "deck-tip");
            var head = Ui.Box(deckTip, "deck-tip-head");
            tipName = Ui.Text(head, "", "deck-tip-name name");
            tipCost = Ui.Text(head, "", "deck-tip-cost name amber");
            tipText = Ui.Text(deckTip, "", "deck-tip-text dim");
            Ui.Show(deckTip, false);
            restoreBtn = Ui.Button(deck, " ", "restore go", () => game.Do(Op.Restore));
            restoreBtn.hold = on => { if (on) ShowInfo(restoreBtn.label.text, null, L.T("Puts back every wall and gun the machines knocked down, where it stood, and repairs every damaged one, for the price shown."), null); else HideInfo(); };
            Ui.Show(restoreBtn, false);

            tabs = Ui.Box(deck, "tabs");
            string[] names = { L.T("RECRUIT"), L.T("BUILD"), L.T("SUPPORT") }, keys = { "R", "B", "V" };
            int[] pics = { 16, 8, 12 };
            for (int i = 0; i < 3; i++)
            {
                int k = i;
                tab[i] = Ui.Button(tabs, names[i], "tab", () => OpenDeck(k, false));
                tab[i].Insert(0, Ui.Icon(null, icons[pics[i]], "tab-icon"));
                Ui.Text(tab[i], keys[i], "key name dim");
            }
            // The tech tree sits by the deck: what each building unlocks.
            techTab = Ui.Button(tabs, L.T("TECH"),"tab tab-tech", () => OpenTech(!game.techOpen));
            var tg = new Glyph("tree", 0);
            tg.AddToClassList("tab-glyph");
            techTab.Insert(0, tg);
            Ui.Text(techTab, "Y", "key name dim");
            deckBody = Ui.Plate(deck, "deck-body");
            cardSlide = new Slide(true);
            deckBody.Add(cardSlide);
            for (int i = 0; i < 3; i++)
            {
                cardRow[i] = Ui.Box(cardSlide.inner, "cards");
            }
            for (int i = 0; i < UnitSpec.Count; i++)
            {
                var t = (UnitType)i;
                var s = UnitSpec.All[i];
                // Trained one man at a time at whichever building that makes them is least busy.
                var c = AddCard(0, L.T(Short[i]), L.T(Role[i]), icons[UnitIcon[i]], null, L.T(s.name), L.T(s.text), () => game.Classic ? game.CostOf(t) : game.ManPrice(t) * game.DeckOrder(t), () => game.OrderTrainAny(t));
                c.needs = () => game.Classic ? null : game.Needs(t, true);
                c.facts = () => L.F("{0} supply", game.ManPrice(t) * game.DeckOrder(t)) + "   ·   " + L.F("{0} s to train", Mathf.RoundToInt(Game.TrainTime(game.BestTrainer(t)?.works, t))) + "   ·   " + L.F("force {0}", s.force * game.DeckOrder(t));
                c.needsLong = () => game.Classic ? null : game.Needs(t, false);
                c.tech = TechFor(t);
                c.count = Ui.Text(c.el, "", "card-count name amber");
                c.padlock = new Glyph("lock", 0);
                c.padlock.AddToClassList("card-lock");
                c.el.Add(c.padlock);
                Ui.Show(c.padlock, false);
                int squad = s.squad;
                // Queued men first; else "x2" when a Double Bay would train this order as a pair.
                c.countText = () => game.Classic ? (squad > 1 ? "x" + squad : "") : game.Queued(t) > 0 ? "+" + game.Queued(t) : game.DeckOrder(t) > 1 ? "x2" : "";
            }
            // Buildings first, then the defences.
            foreach (var t in new[] { StructType.Depot, StructType.Barracks, StructType.Armory, StructType.Comms, StructType.Motor, StructType.Helipad })
            {
                var sp = SiteSpec.Of(t);
                var type = t;
                var c = AddCard(1, L.Up(L.T(sp.name)), L.T(sp.role), null, SiteGlyph(t), L.T(sp.name),
                    L.T(sp.line) + L.F(" Takes {0} s to build.", sp.time), () => sp.cost, () => ctrl.Place(type));
                if (sp.tag != null) { c.label = L.Up(L.T(sp.name)); c.shortLabel = L.T(sp.tag); }
                c.active = () => ctrl.mode == OrderMode.Build && ctrl.placing == type;
                c.facts = () => L.F("{0} supply", sp.cost) + "   ·   " + L.F("{0} s to build", sp.time) + (sp.force > 0 ? "   ·   " + L.F("force +{0}", sp.force) : "");
                if (sp.needs != StructType.HQ) Lock(c, () => game.SiteNeeds(type, true), () => game.SiteNeeds(type, false), TechFor(type));
            }
            foreach (var t in new[] { StructType.Sandbag, StructType.Barrier, StructType.Wire, StructType.Barrel, StructType.Nest, StructType.Mortar })
            {
                var s = StructSpec.Of(t);
                var type = t;
                string glyph = t == StructType.Barrier ? "barrier" : t == StructType.Mortar ? "mortar" : t == StructType.Barrel ? "barrel" : null;
                var c = AddCard(1, L.Up(L.T(s.name)), RoleOf(t), glyph == null ? icons[s.icon] : null, glyph, L.T(s.name), L.T(s.text), () => Game.PriceOf(type), () => ctrl.Place(type));
                if (t == StructType.Sandbag) sandbagCard = c;
                c.active = () => ctrl.mode == OrderMode.Build && ctrl.placing == type;
                if (t == StructType.Mortar || t == StructType.Barrier || t == StructType.Nest)
                    Lock(c, () => game.SiteNeeds(type, true), () => game.SiteNeeds(type, false), t == StructType.Nest ? "barracks" : "armory");
            }
            var a = AddCard(2, L.T("AIRSTRIKE"), L.T("Bombs a line"), icons[12], null, L.T("Airstrike"), L.T("A line of bombs that leaves the ground burning. Drag to turn the line. Keep your own troops clear."), () => game.AirstrikePrice, () => ctrl.SetMode(OrderMode.Airstrike));
            a.facts = () => L.F("{0} supply", game.AirstrikePrice) + "   ·   " + L.F("ready again {0} s after", Mathf.RoundToInt(Game.AirstrikeCooldown * game.up.strikeCd));
            a.wait = () => game.airstrikeReady; a.full = () => Game.AirstrikeCooldown * game.up.strikeCd; a.busy = () => game.airstrikeBusy; a.active = () => ctrl.mode == OrderMode.Airstrike;
            // Calls come with the Comms Tower and its research: locked until then, saying what is missing.
            Lock(a, () => game.CallNeeds(OrderMode.Airstrike, true), () => game.CallNeeds(OrderMode.Airstrike, false), "comms");
            a = AddCard(2, L.T("GUNSHIP"), L.T("Hunts an area"), icons[19], null, L.T("Gunship"), L.T("A helicopter hunts the whole area for half a minute with cannon and rockets."), () => game.GunshipPrice, () => ctrl.SetMode(OrderMode.Gunship));
            a.facts = () => L.F("{0} supply", game.GunshipPrice) + "   ·   " + L.F("ready again {0} s after", Mathf.RoundToInt(Game.GunshipCooldown * game.up.strikeCd));
            a.wait = () => game.gunshipReady; a.full = () => Game.GunshipCooldown * game.up.strikeCd; a.busy = () => game.gunship != null; a.active = () => ctrl.mode == OrderMode.Gunship;
            Lock(a, () => game.CallNeeds(OrderMode.Gunship, true), () => game.CallNeeds(OrderMode.Gunship, false), "comms");
            a = AddCard(2, "AC-130", L.T("You take the guns"), icons[20], null, "AC-130", L.T("Take the gunner's seat for forty seconds: thermal sight, 25 mm, 40 mm and 105 mm. Sight moves anywhere."), () => game.SpectrePrice, () => ctrl.SetMode(OrderMode.Spectre));
            a.facts = () => L.F("{0} supply", game.SpectrePrice) + "   ·   " + L.F("ready again {0} s after", Mathf.RoundToInt(Game.SpectreCooldown * game.up.strikeCd));
            a.wait = () => game.spectreReady; a.full = () => Game.SpectreCooldown * game.up.strikeCd; a.busy = () => game.spectre != null; a.active = () => ctrl.mode == OrderMode.Spectre;
            Lock(a, () => game.CallNeeds(OrderMode.Spectre, true), () => game.CallNeeds(OrderMode.Spectre, false), "comms helipad");
            foreach (var c in decks[2]) c.el.AddToClassList("wide3");
            ShowDeck();
        }

        // A card that stays locked until something stands: a padlock and the missing building on it.
        void Lock(Card c, Func<string> brief, Func<string> full, string tech)
        {
            c.needs = brief;
            c.needsLong = full;
            c.tech = tech;
            c.padlock = new Glyph("lock", 0);
            c.padlock.AddToClassList("card-lock");
            c.el.Add(c.padlock);
            Ui.Show(c.padlock, false);
        }

        Card AddCard(int where, string label, string role, Texture2D pic, string glyph, string title, string text, Func<int> price, Action act)
        {
            var c = new Card { title = title, text = text, price = price, act = act };
            c.el = Ui.Button(cardRow[where], "", "card", () => Press(c));
            if (glyph == null) Ui.Icon(c.el, pic, "card-icon");
            else
            {
                var g = new Glyph(glyph, 0);
                g.AddToClassList("card-icon");
                c.el.Add(g);
            }
            c.name = Ui.Text(c.el, label, "card-name name dim");
            c.roleText = role;
            c.role = Ui.Text(c.el, role, "card-role dim");
            c.cost = Ui.Text(c.el, "", "card-cost name amber");
            c.save = Ui.Box(c.el, "card-save");
            c.saveFill = Ui.Box(c.save, "card-save-fill");
            Ui.Show(c.save, false);
            c.cool = Ui.Box(c.el, "card-cool");
            // Keys 1 to 9 and 0 press the first ten, - and = the next two.
            int at = decks[where].Count;
            c.key = Ui.Text(c.el, at < 10 ? ((at + 1) % 10).ToString() : at == 10 ? "-" : at == 11 ? "=" : "", "card-key name dim");
            c.el.hover = on => { if (on) hoverCard = c; else if (hoverCard == c) hoverCard = null; };
            // A finger held on a card says what it is, in full, without buying it.
            c.el.hold = on => { if (on) CardInfo(c); else HideInfo(); };
            decks[where].Add(c);
            return c;
        }

        void Press(Card c)
        {
            if (game.state != GameState.Playing || game.Held) return;
            // A locked card says what it needs and opens the tech tree with the way there lit.
            string locked = c.needsLong != null ? c.needsLong() : null;
            if (locked != null)
            {
                game.sfx.Ui(game.sfx.deny, 0.5f);
                Toast(locked);
                Tip("locked", L.T("A padlock means something has to be built first, and it says what. TECH (Y) shows the whole tree and the way there."));
                if (c.tech != null) OpenTech(true, c.tech);
                return;
            }
            game.sfx.Ui(game.sfx.click, 0.5f);
            c.act();
            // A phone needs the room: the drawer folds away while something is being placed.
            if (Ui.Compact && ctrl.mode != OrderMode.None) { open = -1; ShowDeck(); }
        }

        // A tab pressed. On a phone pressing the open one folds it away.
        public void OpenDeck(int i, bool fromKey)
        {
            game.sfx.Ui(game.sfx.click, 0.4f);
            open = open == i && Ui.Compact ? -1 : i;
            if (Ui.Compact) { ctrl.Unpick(); if (ctrl.mode != OrderMode.None) ctrl.Cancel(); }
            ShowDeck();
        }

        public bool DeckKey(int i)
        {
            if (WorksKey(i)) return true;
            if (open < 0 || i >= decks[open].Count) return false;
            Press(decks[open][i]);
            return true;
        }

        void ShowDeck()
        {
            for (int i = 0; i < 3; i++)
            {
                Ui.Show(cardRow[i], i == open);
                tab[i].EnableInClassList("on", i == open);
            }
            Ui.Show(deckBody, open >= 0);
            refresh = 0;
        }

        // ---- the army: one chip for each kind you have -------------------------------------------

        class Act { public Btn el; public Label name, sub; }

        Act NewAct(VisualElement parent, string name, string sub, Action click)
        {
            var a = new Act();
            a.el = Ui.Button(parent, "", "act", click);
            a.name = Ui.Text(a.el, name, "act-name name");
            a.sub = Ui.Text(a.el, sub, "act-sub dim");
            return a;
        }

        class Chip { public Btn el; public Label n; public VisualElement hp; }
        readonly Chip[] chips = new Chip[UnitSpec.Count];
        VisualElement army, orders, selBox, selFill;
        Label selText;
        Act oLine, oOccupy, oOut, oBack, oStop, oClear;

        void BuildOrders()
        {
            orders = Ui.Box(mid, "orders");
            selBox = Ui.Box(orders, "sel-box");
            selText = Ui.Text(selBox, "", "info-name name sel-text");
            selFill = Ui.Box(Ui.Box(selBox, "sel-bar"), "sel-fill");
            var row = Ui.Box(orders, "acts");
            // Fingers have no right button: LINE UP arms the next drag to draw a line of men, DESELECT lets go.
            oLine = NewAct(row, L.T("Line up"), L.T("then drag a line"), () => { ctrl.SetTool(TouchTool.Line); refresh = 0; });
            oLine.el.AddToClassList("touch-only");
            oOccupy = NewAct(row, L.T("Take a building"), L.T("the nearest roof"), () => ctrl.OccupyNearest());
            oOut = NewAct(row, L.T("Come out"), L.T("back to the street"), () => ctrl.ComeOut());
            oBack = NewAct(row, L.T("Fall back"), L.T("to your base"), () => ctrl.FallBack());
            oStop = NewAct(row, L.T("Stop"), L.T("stay where they are"), () => ctrl.StopAll());
            BuildUpgradeAct(row);
            oClear = NewAct(row, L.T("Deselect"), L.T("pick nobody"), () => { ctrl.ClearAll(); refresh = 0; });
            oClear.el.AddToClassList("touch-only");
            OrderInfo(oLine, L.T("LINE UP"), L.T("Then drag on the ground: the picked troops form a line along it, facing away from your base. Press again to put it away."));
            OrderInfo(oOccupy, L.T("TAKE ROOF"), L.T("The picked foot soldiers go into the nearest building with room and fight from its roof."));
            OrderInfo(oOut, L.T("COME OUT"), L.T("Everyone picked who is inside a building or on its roof comes back down to the street."));
            OrderInfo(oBack, L.T("FALL BACK"), L.T("The picked troops run back to the nearest post."));
            OrderInfo(oStop, L.T("STOP"), L.T("The picked troops stop where they are. They keep firing at what comes into reach."));
            OrderInfo(oClear, L.T("DESELECT"), L.T("Lets go of the picked troops, so a tap on the ground sends nobody."));
            army = Ui.Box(null, "army");
            BuildArmyFront();
            for (int i = 0; i < chips.Length; i++)
            {
                var t = (UnitType)i;
                var c = new Chip();
                c.el = Ui.Button(army, "", "chip", () => KindChip(t));
                c.el.dbl = () => { ctrl.SelectType(t); ctrl.JumpTo(t); };
                c.el.hold = on => { if (on) ctrl.ToggleType(t); };
                c.el.holdActs = true;
                Ui.Icon(c.el, icons[UnitIcon[i]], "chip-icon");
                c.n = Ui.Text(c.el, "", "chip-n name");
                c.hp = Ui.Box(c.el, "chip-hp");
                Ui.Show(c.el, false);
                chips[i] = c;
            }
            BuildArmyBack();
            armySlide = new Slide(true);
            armySlide.AddToClassList("army-slide");
        }

        // ---- what is picked: a wall, a gun, a base or a building ---------------------------------

        Plate info;
        Label infoName, infoSub;
        VisualElement infoFill;
        readonly Act[] infoBtn = new Act[6];
        readonly Action[] infoAct = new Action[6];

        VisualElement infoTop, infoLeft, infoHead;
        Btn repeatBtn, closeBtn;

        void BuildInfo()
        {
            info = Ui.Plate(mid, "info");
            // On a phone the card is a sheet on the bottom edge: name, state and health on the left of its top row,
            // then the queue, REPEAT and CLOSE.
            infoTop = Ui.Box(info, "info-top");
            infoLeft = Ui.Box(infoTop, "info-left");
            var head = infoHead = Ui.Box(infoLeft, "info-head");
            infoName = Ui.Text(head, "", "info-name name");
            infoSub = Ui.Text(head, "", "info-sub dim");
            infoFill = Ui.Box(Ui.Box(infoLeft, "info-bar"), "info-fill");
            repeatBtn = Ui.Button(infoTop, " ", "card-repeat", ToggleRepeat);
            string repeatWords = L.T("While it is on, this building trains the last troop ordered here again whenever its queue is empty, if there is supply and room in the force. On a mouse, right-click a troop's button to repeat that one.");
            repeatBtn.hold = on => { if (on) ShowInfo(L.T("REPEAT"), "", repeatWords, null); else HideInfo(); };
            repeatBtn.hover = on => { if (Ui.Touch) return; if (on) ShowInfo(L.T("REPEAT"), "", repeatWords, null); else HideInfo(); };
            closeBtn = Ui.Button(infoTop, L.T("CLOSE"),"card-close phone-only", () => { ctrl.Unpick(); refresh = 0; });
            BuildWorksCard();
            var row = Ui.Box(info, "acts");
            for (int i = 0; i < infoBtn.Length; i++)
            {
                int k = i;
                infoBtn[i] = NewAct(row, "", "", () => { if (infoAct[k] != null) infoAct[k](); refresh = 0; });
            }
            Ui.Show(info, false);
        }

        Minimap minimap;

        // A building came down: the map's backdrop is drawn again.
        public void MapChanged() { if (minimap != null) minimap.Repaint(); }

        int infoN;
        // A button on the card. One that cannot be used says why when pressed: deny, or else that supply is short.
        void Offer(string text, string sub, bool able, Action act, bool bad = false, string deny = null, bool upgrade = false)
        {
            if (infoN >= infoBtn.Length) return;
            var b = infoBtn[infoN];
            Ui.Set(b.name, text);
            Ui.Set(b.sub, sub);
            b.el.EnableInClassList("off", !able);
            b.el.EnableInClassList("bad", bad);
            infoAct[infoN] = able ? act : () => { game.sfx.Ui(game.sfx.deny, 0.5f); Toast(deny ?? L.T("Not enough supply")); };
            b.el.EnableInClassList("confirm", false);
            b.el.EnableInClassList("fixed", false);
            // One that makes the thing better reads as an upgrade, affordable or not.
            b.el.EnableInClassList("up", upgrade);
            Ui.Show(b.el, true);
            infoN++;
        }

        void UpdateInfo()
        {
            var run = ctrl.picked;
            var b = ctrl.house;
            bool on = (run.Count > 0 || b != null) && ctrl.mode == OrderMode.None;
            Ui.Show(info, on);
            if (!on) { cardFor = null; return; }
            Reveal(run.Count > 0 ? (object)run[0] : b, run.Count > 0 ? run[0].pos : b.center);
            if (Ui.Compact && open >= 0) { open = -1; ShowDeck(); }
            infoN = 0;
            float f = 1f;
            bool works = run.Count > 0 && run[0].works != null;
            Ui.Show(worksRow, works);
            // On a phone the queue sits in the card's top line, outside the works row, so it goes by itself.
            if (!works) { worksShown = null; Ui.Show(queueBox, false); }
            if (works) f = UpdateWorks(run[0]);
            else if (run.Count > 0)
            {
                var s = run[0];
                var spec = StructSpec.Of(s.type);
                bool post = s.type == StructType.HQ || s.type == StructType.Fob;
                float hp = 0, max = 0;
                foreach (var r in run) { hp += r.hp; max += r.maxHp; }
                f = Mathf.Clamp01(hp / Mathf.Max(1, max));
                Ui.Set(infoName, (Ui.Compact ? L.Up(L.T(spec.plural)) : L.T(spec.plural)) + (run.Count > 1 ? "  x" + run.Count : "") + (s.level > 1 ? "  II" : ""));
                Ui.Set(infoSub, Ui.Compact ? L.F("HEALTH {0}%", Mathf.CeilToInt(f * 100)) : Mathf.CeilToInt(f * 100) + "%");
                if (post && game.Classic)
                {
                    bool here = game.arrival == s || (game.arrival == null && s == game.hq);
                    if (!here) Offer(L.T("Reinforce here"), L.T("recruits arrive here"), true, () => game.Do(Op.Arrive, s == game.hq ? 0 : s.id));
                    Offer(game.hasRally ? L.T("Move rally point") : L.T("Set rally point"), L.T("where recruits walk to"), true, () => ctrl.SetMode(OrderMode.Rally));
                }
                int up = game.UpgradePrice(run), fix = game.RepairPrice(run);
                // A run is mended (worst first) or improved as far as the supply goes: when that is not all of it,
                // the button gives the price of what a press will buy and how many pieces, not the price of the lot.
                int fixNow = game.RepairNow(run, out int fixN, out int fixOf), upNow = game.UpgradeNow(run, out int upN, out int upOf);
                bool fixPart = fixN > 0 && fixN < fixOf, upPart = upN > 0 && upN < upOf;
                if (fix > 0) Offer(L.T("Repair"), fixPart ? L.F("{0} supply: {1} of {2}", fixNow, fixN, fixOf) : L.F("{0} supply", fix), game.supply > 0, () => game.OrderPieces(Op.Repair, run));
                if (up > 0) Offer(L.T(spec.upName) + "   " + (upPart ? upNow : up), upPart ? L.F("{0} of {1}: all you can pay for", upN, upOf) : L.Lead(L.T(spec.upText)), game.supply >= spec.upCost, () => game.OrderPieces(Op.Improve, run), upgrade: true,
                    deny: L.F("Not enough supply: {0} more for {1}", spec.upCost - game.supply, L.T(spec.upName)));
                if (!post)
                {
                    // A whole run asks twice, as Demolish does; the button keeps its width so the second press lands on it.
                    bool sure = ctrl.RemoveArmed;
                    Offer(sure ? (Ui.Touch ? L.F("TAP AGAIN: REMOVE {0}", run.Count) : L.F("Press again: remove {0}", run.Count)) : L.T("Remove"), L.F("get {0} back", game.SalvageValue(run)), true, () => ctrl.RemovePicked(), sure);
                    if (run.Count > 1) Fixed();
                }
            }
            else if (b.rubble)
            {
                Ui.Set(infoName, Ui.Compact ? L.T("RUBBLE") : L.T("Rubble"));
                Ui.Set(infoSub, L.T("Flat enough to build on"));
                if (game.Classic) Offer(L.T("Forward base") + "   " + Game.CostFob, L.T("a second post here"), game.supply >= Game.CostFob, () => { game.Do(Op.Fob, b.id); ctrl.Unpick(); });
            }
            else if (b.Charged)
            {
                f = b.fuse / Game.ChargeFuse;
                Ui.Set(infoName, Ui.Compact ? L.T("BUILDING") : L.T("Building"));
                // Short, so it stays on one line beside the name; the red line and the toast say keep clear.
                Ui.Set(infoSub, L.F("CHARGES SET   {0} s", Mathf.CeilToInt(b.fuse)));
                Offer(L.T("Disarm"), b.chargeFree ? L.T("keep the free charge") : L.F("all {0} back", b.chargePaid), true, () => game.Do(Op.Disarm, b.id));
            }
            else
            {
                f = Mathf.Clamp01(b.door / Building.DoorHp);
                Ui.Set(infoName, Ui.Compact ? L.T("BUILDING") : L.T("Building"));
                Ui.Set(infoSub, L.F("{0} / {1} on the roof", b.garrison.Count, Building.MaxGarrison) + (b.secured ? "   " + L.T("Depot +1.5 / s") : "") + (Ui.Compact && f < 0.98f ? "   " + L.F("DOOR {0}%", Mathf.CeilToInt(f * 100)) : ""));
                int foot = ctrl.Foot;
                if (b.garrison.Count < Building.MaxGarrison)
                    Offer(foot > 0 ? L.F("Send {0} in", foot) : L.T("Send a squad in"), foot > 0 ? L.T("fight from the roof") : L.T("the nearest one"), true, () => game.SendIn(b, foot > 0 ? ctrl.selected : game.NearestSquad(b.center, true)));
                if (b.garrison.Count > 0)
                {
                    Offer(L.T("Pick them"), L.T("everyone inside"), true, () => ctrl.SelectOnly(new List<Unit>(b.garrison)));
                    Offer(L.T("Everyone out"), L.T("back to the street"), true, () => game.Do(Op.Empty, b.id));
                }
                if (!b.secured && game.Classic) Offer(L.T("Make depot") + "   " + Game.CostSecure, L.T("+1.5 supply a second"),game.supply >= Game.CostSecure, () => game.Do(Op.Secure, b.id));
                DemolishOffer(b);
            }
            infoFill.style.width = Length.Percent(f * 100f);
            infoFill.style.backgroundColor = works && !run[0].works.Done ? Amber : run.Count == 0 && b.Charged ? Red : Color.Lerp(Red, Green, f);
            // On a phone the red buttons (cancel, demolish) keep together at the right end: only the first pushes.
            // One that asks twice (fixed) is there before it turns red, or it would jump from under the second tap.
            bool pushed = false;
            for (int i = 0; i < infoN; i++)
            {
                bool bad = infoBtn[i].el.ClassListContains("bad") || infoBtn[i].el.ClassListContains("fixed");
                infoBtn[i].el.EnableInClassList("push", bad && !pushed);
                pushed |= bad;
            }
            for (int i = infoN; i < infoBtn.Length; i++) Ui.Show(infoBtn[i].el, false);
        }

        // ---- the first few minutes ---------------------------------------------------------------

        bool coached;

        void UpdateCoach()
        {
            // A player who has seen wave 2 has been taught: the title opens on the menu, not How to play.
            if (!coached && game.wave >= 2 && !game.autopilot) { PlayerPrefs.SetInt("coached", 1); PlayerPrefs.Save(); coached = true; }
            UpdateNext();
            UpdateIdleSite();
        }

        // ---- arrangement -------------------------------------------------------------------------

        // The parts that sit in different places on a phone.
        void Relayout()
        {
            var s = Ui.Safe;
            root.EnableInClassList("narrow", Ui.Size.x < 1200f);
            Margin = Mathf.Max(0f, (Ui.Size.x - s.x - s.y - 1560f) * 0.5f);
            // On a phone the sides keep 8 units clear unless a notch already does, and the bottom 6 unless the home bar does.
            float side = Ui.Compact ? (s.x > 4f || s.y > 4f ? 2f : 8f) : 16f;
            top.style.paddingLeft = top.style.paddingRight = Margin + side;
            bottom.style.left = bottom.style.right = Margin + (Ui.Compact ? side : 14);
            bottom.style.bottom = Ui.Compact ? (s.w > 4f ? 0f : 6f) : 14f;
            toasts.style.left = Margin + (Ui.Compact ? side : 18);
            alerts.style.right = Margin + side;
            play.style.left = markLayer.style.left = s.x;
            play.style.right = markLayer.style.right = s.y;
            play.style.top = markLayer.style.top = s.z;
            play.style.bottom = markLayer.style.bottom = s.w;
            for (int i = 0; i < toast.Count; i++) Ui.Show(toast[i], !Ui.Compact || i < 2);
            // On a phone the middle panel is see-through and as wide as the screen: only its buttons take a finger,
            // or the ground beside the order row could not be tapped.
            mid.pickingMode = Ui.Compact ? PickingMode.Ignore : PickingMode.Position;
            // On a desktop the placing prompt floats over the middle of the field, above the base: only its buttons
            // take the mouse, so a thing can be placed on the ground under its words. On a phone it is the bottom
            // row, under the thumbs, and stays solid: a press that misses a button there must not place anything.
            // The same for a finger on a wide screen (a tablet): its CONFIRM, UNDO and DONE are on this strip.
            modeBox.pickingMode = Ui.Compact || Ui.Touch ? PickingMode.Position : PickingMode.Ignore;
            if (Ui.Compact)
            {
                // The map sits apart, up under the bar.
                if (map.parent == bottom) { map.RemoveFromHierarchy(); play.Insert(play.IndexOf(bottom), map); }
                map.style.left = side;
                // Wave, UPGRADE and CALL NOW in the top bar, between what you have and the post.
                top.Insert(top.IndexOf(topGap) + 1, centre);
                centre.Insert(0, draftBtn);
                centre.Insert(centre.IndexOf(waveBlock) + 1, callBtn);
                alerts.Add(restoreBtn);
                alerts.Add(depotBtn);
                // Along the bottom: the army on the left, the tabs on the right; a placing prompt takes their place.
                baseRow.Add(armySlide);
                baseRow.Add(tabs);
                armySlide.inner.Add(army);
                Before(modeBar, baseRow);
                modeBar.style.bottom = StyleKeyword.Null;
                // The card's top row carries the queue and REPEAT.
                if (repeatBtn.parent != infoTop) { repeatBtn.RemoveFromHierarchy(); infoTop.Insert(infoTop.IndexOf(closeBtn), repeatBtn); }
                Before(queueBox, repeatBtn);
                infoLeft.Add(infoSub);
                cardSlide.inner.style.flexShrink = 0;
                cardSlide.inner.style.width = StyleKeyword.Auto;
                cardSlide.inner.style.alignSelf = Align.FlexStart;
            }
            else
            {
                if (map.parent != bottom) { map.RemoveFromHierarchy(); bottom.Insert(0, map); }
                map.style.left = StyleKeyword.Null;
                stack.Insert(0, centre);
                callRow.Add(callBtn);
                callRow.Add(draftBtn);
                topLeft.Add(depotBtn);
                deck.Insert(deck.IndexOf(deckTip) + 1, restoreBtn);
                tabs.RemoveFromHierarchy();
                deck.Insert(deck.IndexOf(deckBody), tabs);
                armySlot.Add(army);
                armySlide.RemoveFromHierarchy();
                if (modeBar.parent != play) { modeBar.RemoveFromHierarchy(); play.Insert(play.IndexOf(statPanel), modeBar); }
                worksRow.Add(queueBox);
                queueBox.Add(repeatBtn);
                infoHead.Add(infoSub);
                cardSlide.inner.style.width = Length.Percent(100);
                cardSlide.inner.style.alignSelf = Align.Stretch;
                if (open < 0) open = 0;
            }
            PhoneWords();
            // A phone's full screen switch is in SETTINGS; the bar has no room for it.
            Ui.Show(fullBtn, Ui.CanFullscreen && !Ui.Compact);
            RelayoutSight();
            RelayoutMenus();
            RelayoutTop();
            ShowDeck();
        }

        // Puts one element just before another. Taken out first: inserting an element already in place, before the
        // one after it, would land it after that one, and every relayout (a turn, the browser's bar) swapped them.
        static void Before(VisualElement e, VisualElement next)
        {
            e.RemoveFromHierarchy();
            next.parent.Insert(next.parent.IndexOf(next), e);
        }

        bool PhoneDeckStart;

        public void OnStateChanged(bool animate = true)
        {
            var s = game.state;
            Ui.Show(titleRoot, s == GameState.Title);
            Ui.Show(pauseRoot, s == GameState.Paused);
            Ui.Show(endRoot, s == GameState.Ended);
            bool on = s == GameState.Playing && game.spectre == null;
            stateOn = on;
            Ui.Show(play, on);
            Ui.Show(markLayer, on);
            Ui.Show(shadeTop, on);
            Ui.Show(shadeBottom, on);
            Ui.Show(sight, s == GameState.Playing && game.spectre != null);
            if (s == GameState.Paused || s == GameState.Title) Refill();
            if (s == GameState.Playing && !PhoneDeckStart) { PhoneDeckStart = true; if (Ui.Compact) { open = -1; ShowDeck(); } }
            if (animate) StartCoroutine(Pulse(fade, new Color(0.03f, 0.04f, 0.05f), 0.35f, 0.3f));
        }

        // Off outside a fight and under the AC-130's sight.
        bool stateOn;

        public void ShowHud(bool on)
        {
            Ui.Show(play, on);
            Ui.Show(markLayer, on);
            Ui.Show(shadeTop, on);
            Ui.Show(shadeBottom, on);
            Ui.Show(sight, !on && game.spectre != null);
        }

        public bool PointerOverUi()
        {
            var m = UnityEngine.InputSystem.Mouse.current;
            return m != null && Ui.Over(m.position.ReadValue());
        }

        IEnumerator Pulse(VisualElement e, Color c, float peak, float dur)
        {
            // A colour over the whole screen is the flash Reduce motion and flashing tones down (not the fade to dark).
            if (Ui.Calm && e == flash) peak *= 0.25f;
            yield return Ease.Tween(dur, k => { c.a = Mathf.Lerp(peak, 0, k); e.style.backgroundColor = c; }, Ease.OutCubic);
        }

        IEnumerator FadeThen(Action then)
        {
            fade.pickingMode = PickingMode.Position;
            Color c = new Color(0.03f, 0.04f, 0.05f, 0);
            yield return Ease.Tween(0.3f, k => { c.a = k; fade.style.backgroundColor = c; }, Ease.OutCubic);
            then();
        }

        // A banner up for less than this long holds back a draft that comes due (Game.Update), so "WAVE 3 REPELLED"
        // is read before the cards cover it, at any game speed.
        float bannerAt = -99f;
        public bool BannerFresh { get { return Ui.Shown(banner) && Time.unscaledTime - bannerAt < 1.7f; } }

        public void Banner(string title, string sub, Color c, float hold)
        {
            if (bannerCo != null) StopCoroutine(bannerCo);
            bannerCo = StartCoroutine(BannerRoutine(title, sub, c, hold));
        }

        IEnumerator BannerRoutine(string title, string sub, Color c, float hold)
        {
            bannerAt = Time.unscaledTime;
            bannerTitle.text = title;
            bannerTitle.style.color = c;
            bannerSub.text = sub;
            Ui.Show(banner, true);
            StartCoroutine(Pulse(flash, c, 0.22f, 0.14f));
            yield return Ease.Tween(0.3f, k => banner.style.scale = new Scale(new Vector2(1, k)), Ease.OutBack);
            yield return new WaitForSecondsRealtime(hold);
            yield return Ease.Tween(0.2f, k => banner.style.scale = new Scale(new Vector2(1, 1f - k)), Ease.OutCubic);
            Ui.Show(banner, false);
        }

        // The toasts take one line each, as wide as the room left of the middle column and of the NEXT box under it
        // (a phone keeps its own narrow wrapping column, Hud.uss).
        void FitToasts()
        {
            if (Ui.Compact) { toasts.style.width = StyleKeyword.Null; return; }
            Rect pl = play.worldBound, mid = centre.worldBound;
            if (float.IsNaN(pl.x) || float.IsNaN(mid.x) || mid.width <= 1f) return;
            float right = mid.xMin;
            if (Ui.Shown(coach))
            {
                Rect cb = coach.worldBound;
                if (!float.IsNaN(cb.x) && cb.width > 1f) right = Mathf.Min(right, cb.xMin);
            }
            float w = Mathf.Clamp(right - pl.xMin - 16f - toasts.layout.x, 300f, 640f);
            if (float.IsNaN(w) || Mathf.Abs(toasts.resolvedStyle.width - w) < 1f) return;
            toasts.style.width = w;
        }

        // Newest first, fading after a few seconds. The same thing said twice is said once.
        public void Toast(string text)
        {
            if (toast.Count == 0) return;
            // The same line again moves up to the top instead of printing twice.
            int from = toast.Count - 1;
            for (int i = 0; i < toast.Count; i++) if (toast[i].text == text && toastLife[i] > 0) { from = i; break; }
            for (int i = from; i > 0; i--)
            {
                toast[i].text = toast[i - 1].text;
                toastLife[i] = toastLife[i - 1];
            }
            toast[0].text = text;
            toastLife[0] = 5f;
        }

        public void SetSelectionBox(bool on, Vector2 a, Vector2 b)
        {
            Ui.Show(boxSel, on);
            if (!on) return;
            Vector2 p = Ui.ToPanel(a), q = Ui.ToPanel(b);
            boxSel.style.left = Mathf.Min(p.x, q.x);
            boxSel.style.top = Mathf.Min(p.y, q.y);
            boxSel.style.width = Mathf.Abs(p.x - q.x);
            boxSel.style.height = Mathf.Abs(p.y - q.y);
        }

        // ---- every frame -------------------------------------------------------------------------

        void Update()
        {
            if (Bench.Blind || game == null || root == null) return;
            float dt = Time.unscaledDeltaTime;
            UpdateMenus();
            UpdateTitle(dt);
            UpdateTech();
            // Shown when it opens, and drawn again when the three on offer change under it (a card taken by its key).
            if (game.Drafting != Ui.Shown(draftRoot) || game.Drafting && game.offers != draftFor) ShowDraft(game.Drafting);
            if (game.mode == Mode.Coop && Ui.Shown(draftRoot))
            {
                Ui.Set(draftSub, game.DraftNote());
                RefreshForecast();
            }
            if (Ui.Shown(draftRoot)) draftRoot.EnableInClassList("wait", !DraftReady);
            if (game.state != GameState.Playing) return;

            shownSupply = Mathf.MoveTowards(shownSupply, game.supply, Mathf.Max(60f, Mathf.Abs(game.supply - shownSupply) * 6f) * dt);
            Ui.Set(supplyText, Mathf.RoundToInt(shownSupply).ToString());
            float hq = Mathf.Clamp01(game.hq.hp / game.hq.maxHp);
            UpdatePost(hq, dt);
            shownMeter = Mathf.MoveTowards(shownMeter, game.MeterFill, 2f * dt);
            meterFill.style.width = Length.Percent(100f * shownMeter);
            if (multFlash > 0)
            {
                multFlash = Mathf.Max(0, multFlash - dt);
                float k = multFlash / 0.7f;
                multText.style.scale = new Scale(Vector2.one * (1f + 0.6f * k));
                multText.style.color = Color.Lerp(Amber, multUp ? Green : Red, k);
            }
            UpdatePops(dt);
            UpdateCallout(dt);
            UpdateStreak();
            UpdateSupplyPops(dt);
            for (int i = 0; i < toast.Count; i++)
            {
                if (toastLife[i] <= -1f) continue;
                toastLife[i] -= dt;
                toast[i].style.opacity = Mathf.Clamp01(toastLife[i]);
            }
            if (game.spectre != null) return;
            var kb = UnityEngine.InputSystem.Keyboard.current;
            if (kb != null && kb.iKey.wasPressedThisFrame && !game.Held && !Intro.Running && !kb.ctrlKey.isPressed && !Game.Covered) ToggleStats();
            if (statsOn && (statT -= dt) <= 0) { statT = 0.5f; Ui.Set(statText, RunText(false)); }
            // A phone has no room for the run stats: they are on the pause screen, under THIS RUN.
            Ui.Show(statPanel, statsOn && !Ui.Compact);
            // On a phone the HUD is not drawn under the tech tree or a draft, and nothing of the top is drawn over a card.
            bool want = stateOn && !Intro.Running && game.spectre == null && !(Ui.Compact && game.Held);
            if (Ui.Shown(play) != want) { Ui.Show(play, want); Ui.Show(shadeTop, want); Ui.Show(shadeBottom, want); }
            stack.visible = !(Ui.Compact && Ui.Shown(info));
            UpdateMarks();
            FitTop();

            // What a click here would do, beside the pointer; for a finger, what letting go will do, above it.
            string tip = game.Held ? null : !Ui.Touch ? ctrl.tip : ctrl.touchTip;
            Ui.Show(tipLabel, !string.IsNullOrEmpty(tip));
            if (!string.IsNullOrEmpty(tip))
            {
                Ui.Set(tipLabel, tip);
                float w = tipLabel.layout.width;
                Vector2 p = Ui.ToPanel(ctrl.pointer) + (Ui.Touch ? new Vector2(-(float.IsNaN(w) ? 60f : w * 0.5f), -74) : new Vector2(18, 14));
                if (!float.IsNaN(w) && p.x + w > Ui.Size.x - 8) p.x = Ui.Touch ? Ui.Size.x - 8 - w : p.x - (w + 34);
                if (p.x < 8) p.x = 8;
                tipLabel.style.translate = new Translate(p.x - Ui.Safe.x, Mathf.Max(40f, p.y - Ui.Safe.z));
                tipLabel.style.color = ctrl.tipBad ? Red : Bone;
            }

            refresh -= dt;
            if (refresh > 0) return;
            refresh = ctrl.mode != OrderMode.None ? 0.04f : 0.1f;
            Refresh(hq);
        }

        bool wasTight;
        readonly int[] have = new int[UnitSpec.Count], chosen = new int[UnitSpec.Count], idles = new int[UnitSpec.Count];
        readonly float[] health = new float[UnitSpec.Count];

        void Refresh(float hq)
        {
            int pop = game.Population, cap = game.PopCap;
            Ui.Set(forceText, pop + " / " + cap);
            // Two from the limit the readout turns amber and offers a Depot; the announcer says it once.
            bool tight = !game.Classic && pop >= cap - 2;
            forceText.style.color = pop >= cap ? Red : tight ? Amber : Bone;
            Ui.Show(depotBtn, tight && ctrl.mode == OrderMode.None && !(Ui.Compact && Ui.Shown(info)));
            if (tight && !wasTight) { game.sfx.Say("force", 45f); Tip("force", L.T("Your force is nearly at its limit: nobody more can be trained past it. Each Depot adds 8. Press BUILD DEPOT.")); }
            wasTight = tight;
            Ui.Set(scoreText, game.Score().ToString("N0", L.Fmt));
            Ui.Set(multText, "x" + game.mult);
            if (!Ui.Compact) Ui.Set(downText, L.P(game.horde.kills, "{0:N0} down", "{0:N0} down"));
            FitToasts();
            Ui.Set(incomeText, game.incomeRate > 0 ? L.F("+{0}/s", game.incomeRate.ToString("0.#")) : "");
            Ui.Set(hqText, Ui.Compact || Ui.Size.x < 1200f ? L.F("POST  {0}%", Mathf.RoundToInt(hq * 100)) : L.F("COMMAND POST  {0}%", Mathf.RoundToInt(hq * 100)));
            if (game.waveActive)
            {
                int left = game.horde.awake + game.toSpawn;
                Ui.Set(waveText, L.F("WAVE {0}", game.wave) + (game.twist != Game.Twist.None ? "  ·  " + game.TwistLabel : ""));
                // The wave clock: under a minute left, the next wave's countdown, and a word once.
                float cl = game.ClockLeft;
                bool late = cl < Game.clockWarn;
                if (late && clockTold != game.wave)
                {
                    clockTold = game.wave;
                    Toast(L.F("Next wave in {0} s, ready or not", Mathf.CeilToInt(cl)));
                    game.sfx.Ui(game.sfx.alert, 0.5f);
                }
                Ui.Set(waveSub, late ? (Ui.Compact ? L.F("{0} left  ·  next in {1} s", left.ToString("N0", L.Fmt), Mathf.CeilToInt(Mathf.Max(0, cl)))
                        : L.P(left, "{0:N0} hostile  ·  next wave in {1} s", "{0:N0} hostiles  ·  next wave in {1} s", Mathf.CeilToInt(Mathf.Max(0, cl))))
                    : L.P(left, "{0:N0} hostile", "{0:N0} hostiles"));
                waveSub.style.color = late ? Amber : Red;
                waveFill.style.backgroundColor = Red;
                waveFill.style.width = Length.Percent(100f * Mathf.Clamp01(left / Mathf.Max(1f, game.WaveTotal)));
            }
            else
            {
                float tl = Mathf.Max(0, game.waveTimer);
                Ui.Set(waveText, game.wave == 0 ? L.T("PREPARE") : L.F("WAVE {0} CLEARED", game.wave));
                // The twist coming says more than the bounty, and the two together do not fit the middle: one or the other.
                string nt = game.nextTwist != Game.Twist.None ? game.NextTwistLabel : L.F("bounty {0}", game.NextBounty);
                Ui.Set(waveSub, tl > 600 ? "" : L.F("Wave {0} in {1} s", game.wave + 1, Mathf.CeilToInt(tl)) + "  ·  " + nt);
                waveSub.style.color = tl <= 5f ? Amber : Dim;
                waveFill.style.backgroundColor = Amber;
                waveFill.style.width = Length.Percent(100f * Mathf.Clamp01(tl / Mathf.Max(0.01f, game.wave == 0 ? Game.FirstWave : Game.BreakTime)));
            }
            Ui.Show(callBtn, !game.waveActive && game.waveTimer > 1.5f);
            Ui.Set(callBtn.label, Ui.Compact ? L.F("CALL NOW  +{0}", Mathf.RoundToInt(Mathf.Min(game.waveTimer, 60f))) : L.F("CALL WAVE  +{0}", Mathf.RoundToInt(Mathf.Min(game.waveTimer, 60f))));
            Ui.Show(draftBtn, game.offers.Count > 0 && !game.draftOpen && !game.autopilot);
            Ui.Set(speedBtn.label, game.speed.ToString("0.#") + "x");
            muteGlyph.SetKind(Sfx.Muted ? "mute" : "sound");
            // Amber while time runs fast in a break, red when a wave is being fought at that speed.
            speedBtn.EnableInClassList("on", game.speed > 1f && !game.waveActive);
            speedBtn.EnableInClassList("bad", game.speed > 1f && game.waveActive);

            // The army.
            Array.Clear(have, 0, have.Length);
            Array.Clear(chosen, 0, chosen.Length);
            Array.Clear(health, 0, health.Length);
            Array.Clear(idles, 0, idles.Length);
            foreach (var u in game.units)
            {
                if (u.dead) continue;
                have[(int)u.type]++;
                health[(int)u.type] += Mathf.Clamp01(u.hp / u.maxHp);
                if (u.selected) chosen[(int)u.type]++;
                if (u.Idle) idles[(int)u.type]++;
            }
            int idleN = 0;
            for (int i = 0; i < have.Length; i++) idleN += idles[i];
            for (int i = 0; i < chips.Length; i++)
            {
                var c = chips[i];
                Ui.Show(c.el, have[i] > 0);
                if (have[i] == 0) continue;
                // Picked is said in the number as well as by the lit edge: 3/8, or 8/8 for all of them.
                Ui.Set(c.n, chosen[i] > 0 && Ui.Touch ? chosen[i] + "/" + have[i] : have[i].ToString());
                c.el.EnableInClassList("on", chosen[i] > 0);
                float f = health[i] / have[i];
                c.hp.style.width = Length.Percent(80f * f);
                c.hp.style.backgroundColor = Color.Lerp(Red, Green, f);
            }
            var sel = ctrl.selected;
            int foot = 0, inside = 0, moving = 0, n = 0;
            float selHp = 0;
            UnitType kind = UnitType.Rifle;
            bool mixed = false;
            foreach (var u in sel)
            {
                if (u == null || u.dead) continue;
                if (n > 0 && u.type != kind) mixed = true;
                kind = u.type;
                n++;
                selHp += Mathf.Clamp01(u.hp / u.maxHp);
                if (u.house != null && u.Sheltered) inside++;
                else if (u.Infantry) foot++;
                if (u.Moving) moving++;
            }
            UpdateArmyFront(n, idleN);
            UpdateUpgradeAct(n);
            // The old coach taught moving and roofs; the NEXT line is about the base, so the first pick gets it as a tip.
            if (n > 0) Tip("orders", Ui.Touch ? L.T("Tap the ground to send them there, or a building to put them on its roof. Tap a soldier or ALL to pick others.")
                : L.T("Right-click the ground to send them; hold and drag to form a line. Right-click a building to put them on its roof."));
            bool act = n > 0 && ctrl.mode == OrderMode.None;
            bool thing = ctrl.picked.Count > 0 || ctrl.house != null;
            Ui.Show(orders, act && !thing && !(Ui.Compact && open >= 0));
            Ui.Show(idle, !Ui.Compact && n == 0 && !thing && ctrl.mode == OrderMode.None);
            Ui.Set(idleText, IdleWords(idleN));
            Ui.Set(selText, Ui.Compact ? (mixed ? L.P(n, "{0} TROOP", "{0} TROOPS") : n + " " + (n == 1 ? L.T(Short[(int)kind]) : L.T(Plural[(int)kind]))) : L.P(n, "{0} soldier picked", "{0} troops picked"));
            float sf = n > 0 ? selHp / n : 0;
            selFill.style.width = Length.Percent(100f * sf);
            selFill.style.backgroundColor = Color.Lerp(Red, Green, sf);
            Ui.Show(oOccupy.el, foot > 0);
            Ui.Show(oOut.el, inside > 0);
            // On a phone STOP keeps its place, dimmed while nobody is moving, so the row does not shift under a thumb
            // the moment a move order starts.
            Ui.Show(oStop.el, moving > 0 || Ui.Compact);
            oStop.el.SetEnabled(moving > 0 || !Ui.Compact);
            oLine.el.EnableInClassList("on", ctrl.tool == TouchTool.Line);

            UpdateInfo();
            UpdateCoach();

            // The deck.
            for (int d = 0; d < 3; d++)
                foreach (var c in decks[d])
                {
                    int price = c.price();
                    float wait = c.wait != null ? c.wait() : 0;
                    bool poor = game.supply < price, busy = c.busy != null && c.busy();
                    string locked = c.needs != null ? c.needs() : null;
                    c.el.EnableInClassList("poor", poor || wait > 0 || busy || locked != null);
                    c.el.EnableInClassList("locked", locked != null);
                    c.el.EnableInClassList("on", c.active != null && c.active());
                    if (c.padlock != null) Ui.Show(c.padlock, locked != null);
                    if (c.shortLabel != null) Ui.Set(c.name, Ui.Compact ? c.shortLabel : c.label);
                    if (c.count != null) Ui.Set(c.count, c.countText());
                    // A call still in the air shows UP and a full ring; it starts to rearm when it is over.
                    Ui.Set(c.cost, locked ?? (busy ? L.T("UP") : wait > 0 ? L.F("{0} s", Mathf.CeilToInt(wait)) : price.ToString()));
                    c.cost.EnableInClassList("locked-cost", locked != null);
                    c.cost.style.color = locked != null ? Dim : poor && wait <= 0 && !busy ? Red : Amber;
                    c.cool.style.height = Length.Percent(busy ? 100f : wait > 0 ? 100f * Mathf.Clamp01(wait / c.full()) : 0);
                    // Short of it: how much more, in words where there is room, and a bar filling toward it.
                    bool shortOf = poor && wait <= 0 && !busy && locked == null && price > 0;
                    Ui.Show(c.save, shortOf);
                    if (shortOf) c.saveFill.style.width = Length.Percent(100f * Mathf.Clamp01((float)game.supply / price));
                    Ui.Set(c.role, shortOf ? L.F("need {0} more", price - game.supply) : c.roleText);
                    c.role.EnableInClassList("red", shortOf);
                    c.role.EnableInClassList("dim", !shortOf);
                }
            int fix = game.RestorePrice();
            bool restore = fix > 0 && (game.lostWorks.Count > 0 || fix >= 12) && (open == 1 || !game.waveActive) && !(Ui.Compact && (Ui.Shown(info) || ctrl.mode != OrderMode.None));
            Ui.Show(restoreBtn, restore);
            if (restore) Ui.Set(restoreBtn.label, (game.lostWorks.Count > 0 ? (Ui.Compact ? L.T("REBUILD ALL") : L.T("REBUILD AND REPAIR ALL")) : L.T("REPAIR ALL")) + "   " + fix);
            // Greyed while the bank cannot pay for all of it: it never spends on part.
            restoreBtn.EnableInClassList("off", restore && game.supply < fix);
            Ui.Set(depotBtn.label, Ui.Compact ? L.T("FORCE FULL: BUILD DEPOT") : L.T("BUILD DEPOT"));
            // Gone the moment a card is picked: while placing or aiming, the prompt bar is the guide and the tip
            // used to sit over it until the pointer left the card.
            bool tip = hoverCard != null && !Ui.Touch && ctrl.mode == OrderMode.None;
            Ui.Show(deckTip, tip);
            if (tip)
            {
                string why = hoverCard.needsLong != null ? hoverCard.needsLong() : null;
                Ui.Set(tipName, hoverCard.title);
                Ui.Set(tipCost, why != null ? L.T("LOCKED") : L.F("{0} supply", hoverCard.price()));
                Ui.Set(tipText, why != null ? why + ".  " + hoverCard.text : hoverCard.text);
            }

            // What is being placed, and how to finish.
            bool mode = ctrl.mode != OrderMode.None;
            Ui.Show(modeBar, mode && !game.Held);
            if (mode)
            {
                // On a phone the bar sits right under the ghost, so it carries the reason a spot is refused, in red.
                bool refused = Ui.Compact && ctrl.Siting && ctrl.siteShown && ctrl.siteBad;
                if (ctrl.Siting && ctrl.siteShown && ctrl.siteBad && ctrl.siteNote != null
                    && (ctrl.siteNote.StartsWith("Blocked by a building") || ctrl.siteNote == L.T("Blocked by a building") || ctrl.siteNote == L.T("Blocked by a building: demolish it to build here")))
                    Tip("demolish", L.T("City buildings can be knocked down for room. Pick one and press Demolish: the first charge is free, and it leaves open ground."));
                Ui.Set(modeText, refused ? ctrl.siteNote : ctrl.Prompt);
                modeText.style.color = refused ? Red : Bone;
                Ui.Show(modeTurn, ctrl.CanTurn);
                Ui.Show(modeUndo, ctrl.mode == OrderMode.Build && game.CanUndo);
                // For a call on a touch screen CONFIRM is in the row from the start, dimmed until a spot is touched: it
                // used to appear where TURN had been the moment one was, under a thumb going for TURN. It carries the price.
                bool call = ctrl.IsCall;
                Ui.Show(modeOk, ctrl.NeedsConfirm || call && Ui.Touch);
                Ui.Set(modeOk.label, ctrl.Siting ? L.T("BUILD") : call ? L.T("CONFIRM") + "   " + ctrl.CallPrice : L.T("CONFIRM"));
                // Dimmed while the spot is refused or cannot be paid for; pressing it still says why.
                modeOk.EnableInClassList("off", ctrl.Siting ? ctrl.siteShown && ctrl.siteBad : call && !(ctrl.Aimed && ctrl.CallReady));
                Ui.Set(modeTurn.label, ctrl.Siting ? L.T("ROTATE") : L.T("TURN"));
                Ui.Set(modeEnd.label, ctrl.Siting ? (Ui.Touch && ctrl.placing == StructType.Depot ? L.T("DONE") : L.T("CANCEL")) : ctrl.mode == OrderMode.Build ? L.T("DONE") : L.T("CANCEL"));
                if (!Ui.Compact) modeBar.style.bottom = 266;
            }
            // On a phone the bottom edge holds one thing at a time: the army and the tabs, a placing prompt, or a card.
            Ui.Show(baseRow, !(Ui.Compact && (Ui.Shown(info) || mode && !game.Held)));
            RefreshPhone();
            UpdateAfford();
            ApplyNudges();
        }
    }

    // A small drawing, sharp at any size.
    public class Glyph : VisualElement
    {
        string kind;
        public Color ink = new Color(0.933f, 0.898f, 0.898f);

        public Glyph(string kind, float size)
        {
            this.kind = kind;
            pickingMode = PickingMode.Ignore;
            if (size > 0)
            {
                style.width = size;
                style.height = size;
            }
            style.flexShrink = 0;
            generateVisualContent += Draw;
        }

        public void Ink(Color c) { if (ink != c) { ink = c; MarkDirtyRepaint(); } }
        public void SetKind(string k) { if (kind != k) { kind = k; MarkDirtyRepaint(); } }

        void Draw(MeshGenerationContext ctx)
        {
            float w = layout.width, h = layout.height, s = Mathf.Min(w, h);
            if (s < 2 || float.IsNaN(s)) return;
            Vector2 o = new Vector2((w - s) * 0.5f, (h - s) * 0.5f);
            var p = ctx.painter2D;
            p.fillColor = p.strokeColor = ink;
            p.lineWidth = Mathf.Max(1.4f, s * 0.09f);
            Action<float[]> poly = q =>
            {
                p.BeginPath();
                p.MoveTo(o + new Vector2(q[0], q[1]) * s);
                for (int i = 2; i < q.Length; i += 2) p.LineTo(o + new Vector2(q[i], q[i + 1]) * s);
                p.ClosePath();
                p.Fill();
            };
            Action<float[]> line = q =>
            {
                p.BeginPath();
                p.MoveTo(o + new Vector2(q[0], q[1]) * s);
                for (int i = 2; i < q.Length; i += 2) p.LineTo(o + new Vector2(q[i], q[i + 1]) * s);
                p.Stroke();
            };
            switch (kind)
            {
                case "pause":
                    poly(new[] { 0.16f, 0.05f, 0.4f, 0.05f, 0.4f, 0.95f, 0.16f, 0.95f });
                    poly(new[] { 0.6f, 0.05f, 0.84f, 0.05f, 0.84f, 0.95f, 0.6f, 0.95f });
                    break;
                // A speaker with its sound coming out, or crossed out when the sound is off.
                case "sound":
                case "mute":
                    poly(new[] { 0.04f, 0.36f, 0.24f, 0.36f, 0.5f, 0.1f, 0.5f, 0.9f, 0.24f, 0.64f, 0.04f, 0.64f });
                    if (kind == "sound")
                    {
                        line(new[] { 0.64f, 0.34f, 0.72f, 0.5f, 0.64f, 0.66f });
                        line(new[] { 0.78f, 0.18f, 0.94f, 0.5f, 0.78f, 0.82f });
                    }
                    else
                    {
                        line(new[] { 0.62f, 0.34f, 0.94f, 0.66f });
                        line(new[] { 0.62f, 0.66f, 0.94f, 0.34f });
                    }
                    break;
                case "full":
                    line(new[] { 0.06f, 0.36f, 0.06f, 0.06f, 0.36f, 0.06f });
                    line(new[] { 0.64f, 0.06f, 0.94f, 0.06f, 0.94f, 0.36f });
                    line(new[] { 0.94f, 0.64f, 0.94f, 0.94f, 0.64f, 0.94f });
                    line(new[] { 0.36f, 0.94f, 0.06f, 0.94f, 0.06f, 0.64f });
                    break;
                case "arrow":
                    poly(new[] { 0.5f, 0.0f, 1.0f, 0.9f, 0.5f, 0.66f, 0.0f, 0.9f });
                    break;
                case "barrier":
                    for (int i = 0; i < 2; i++)
                    {
                        float x = i * 0.64f - 0.14f;
                        poly(new[] { x + 0.16f, 0.18f, x + 0.44f, 0.18f, x + 0.5f, 0.55f, x + 0.62f, 0.72f, x + 0.62f, 0.88f, x, 0.88f, x, 0.72f, x + 0.1f, 0.55f });
                    }
                    break;
                case "mortar":
                    poly(new[] { 0.62f, 0.02f, 0.8f, 0.12f, 0.42f, 0.76f, 0.24f, 0.66f });
                    line(new[] { 0.6f, 0.42f, 0.86f, 0.88f });
                    poly(new[] { 0.1f, 0.78f, 0.56f, 0.78f, 0.62f, 0.94f, 0.04f, 0.94f });
                    break;
                case "depot":
                    // Two containers below, one on top, drawn as ribbed slats.
                    for (int i = 0; i < 6; i++) poly(new[] { 0.04f + i * 0.155f, 0.56f, 0.16f + i * 0.155f, 0.56f, 0.16f + i * 0.155f, 0.94f, 0.04f + i * 0.155f, 0.94f });
                    for (int i = 0; i < 4; i++) poly(new[] { 0.04f + i * 0.155f, 0.14f, 0.16f + i * 0.155f, 0.14f, 0.16f + i * 0.155f, 0.5f, 0.04f + i * 0.155f, 0.5f });
                    break;
                case "barracks":
                case "post":
                    // A long tent with a dark doorway, and a flag beside it.
                    poly(new[] { 0.1f, 0.94f, 0.1f, 0.62f, 0.32f, 0.38f, 0.42f, 0.38f, 0.42f, 0.94f });
                    poly(new[] { 0.58f, 0.94f, 0.58f, 0.38f, 0.78f, 0.38f, 1.0f, 0.62f, 1.0f, 0.94f });
                    poly(new[] { 0.42f, 0.38f, 0.58f, 0.38f, 0.58f, 0.58f, 0.42f, 0.58f });
                    line(new[] { 0.05f, 0.96f, 0.05f, 0.04f });
                    poly(new[] { 0.05f, 0.04f, 0.32f, 0.12f, 0.05f, 0.2f });
                    if (kind == "post") line(new[] { 0.9f, 0.38f, 0.9f, 0.08f });
                    break;
                case "armory":
                    // A pitched roof over a rack of rifles.
                    poly(new[] { 0.02f, 0.44f, 0.5f, 0.1f, 0.98f, 0.44f, 0.86f, 0.44f, 0.5f, 0.2f, 0.14f, 0.44f });
                    poly(new[] { 0.1f, 0.44f, 0.22f, 0.44f, 0.22f, 0.94f, 0.1f, 0.94f });
                    poly(new[] { 0.78f, 0.44f, 0.9f, 0.44f, 0.9f, 0.94f, 0.78f, 0.94f });
                    for (int i = 0; i < 3; i++) line(new[] { 0.36f + i * 0.14f, 0.5f, 0.32f + i * 0.14f, 0.92f });
                    line(new[] { 0.28f, 0.78f, 0.72f, 0.78f });
                    break;
                case "annex":
                    // A cabin with a mast and a dish.
                    poly(new[] { 0.04f, 0.52f, 0.66f, 0.52f, 0.66f, 0.94f, 0.04f, 0.94f });
                    line(new[] { 0.82f, 0.94f, 0.82f, 0.06f });
                    line(new[] { 0.72f, 0.3f, 0.92f, 0.3f });
                    poly(new[] { 0.52f, 0.1f, 0.7f, 0.2f, 0.62f, 0.38f, 0.44f, 0.28f });
                    break;
                case "bay":
                    // Two gates side by side under one roof.
                    line(new[] { 0.02f, 0.24f, 0.98f, 0.24f });
                    line(new[] { 0.1f, 0.94f, 0.1f, 0.4f, 0.44f, 0.4f, 0.44f, 0.94f });
                    line(new[] { 0.56f, 0.94f, 0.56f, 0.4f, 0.9f, 0.4f, 0.9f, 0.94f });
                    break;
                case "comms":
                    line(new[] { 0.3f, 0.96f, 0.5f, 0.06f, 0.7f, 0.96f });
                    line(new[] { 0.38f, 0.6f, 0.62f, 0.6f });
                    line(new[] { 0.34f, 0.8f, 0.66f, 0.8f });
                    poly(new[] { 0.62f, 0.14f, 0.92f, 0.08f, 0.86f, 0.38f });
                    break;
                case "motor":
                    poly(new[] { 0.02f, 0.5f, 0.6f, 0.5f, 0.6f, 0.3f, 0.82f, 0.3f, 0.98f, 0.52f, 0.98f, 0.76f, 0.02f, 0.76f });
                    poly(new[] { 0.14f, 0.72f, 0.32f, 0.72f, 0.32f, 0.92f, 0.14f, 0.92f });
                    poly(new[] { 0.68f, 0.72f, 0.86f, 0.72f, 0.86f, 0.92f, 0.68f, 0.92f });
                    break;
                case "helipad":
                    line(new[] { 0.08f, 0.08f, 0.92f, 0.08f, 0.92f, 0.92f, 0.08f, 0.92f, 0.08f, 0.08f });
                    line(new[] { 0.32f, 0.26f, 0.32f, 0.74f });
                    line(new[] { 0.68f, 0.26f, 0.68f, 0.74f });
                    line(new[] { 0.32f, 0.5f, 0.68f, 0.5f });
                    break;
                case "tree":
                    // Three boxes joined: what needs what.
                    poly(new[] { 0.02f, 0.38f, 0.28f, 0.38f, 0.28f, 0.62f, 0.02f, 0.62f });
                    poly(new[] { 0.7f, 0.06f, 0.98f, 0.06f, 0.98f, 0.3f, 0.7f, 0.3f });
                    poly(new[] { 0.7f, 0.7f, 0.98f, 0.7f, 0.98f, 0.94f, 0.7f, 0.94f });
                    line(new[] { 0.28f, 0.5f, 0.48f, 0.5f, 0.48f, 0.18f, 0.7f, 0.18f });
                    line(new[] { 0.48f, 0.5f, 0.48f, 0.82f, 0.7f, 0.82f });
                    break;
                case "more":
                    poly(new[] { 0.3f, 0.1f, 0.48f, 0.1f, 0.86f, 0.5f, 0.48f, 0.9f, 0.3f, 0.9f, 0.68f, 0.5f });
                    break;
                case "lock":
                    poly(new[] { 0.18f, 0.46f, 0.82f, 0.46f, 0.82f, 0.96f, 0.18f, 0.96f });
                    line(new[] { 0.32f, 0.46f, 0.32f, 0.26f, 0.42f, 0.12f, 0.58f, 0.12f, 0.68f, 0.26f, 0.68f, 0.46f });
                    break;
                case "barrel":
                    poly(new[] { 0.24f, 0.06f, 0.76f, 0.06f, 0.76f, 0.28f, 0.24f, 0.28f });
                    poly(new[] { 0.2f, 0.33f, 0.8f, 0.33f, 0.8f, 0.62f, 0.2f, 0.62f });
                    poly(new[] { 0.24f, 0.67f, 0.76f, 0.67f, 0.76f, 0.95f, 0.24f, 0.95f });
                    break;
            }
        }
    }
}
