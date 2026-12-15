using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace Horde
{
    // The screens that stop play: title and service record, the draft, pause, and the end of a run. And the
    // instruments of the AC-130's gunner, which take the place of everything else while it is on station.
    public partial class Hud
    {
        static readonly string[] Ranks = { L.N("STANDARD"), L.N("RARE"), L.N("ELITE"), L.N("BARGAIN") };
        static readonly Color[] RankInk = { new Color(0.66f, 0.66f, 0.62f), new Color(0.48f, 0.71f, 0.97f), new Color(1f, 0.74f, 0.32f), new Color(0.95f, 0.40f, 0.32f) };
        // Every key RtsController.Keys handles is here (but the two test keys, F9 and F10), and I, which the HUD reads,
        // and N, which the sound reads (Sfx.Update).
        static readonly string[][] MouseKeys =
        {
            new[] { L.N("TROOPS"), L.N("Click"), L.N("pick a squad"), L.N("Drag"), L.N("pick everyone in the box"), L.N("Right-click"), L.N("send them there"), L.N("Right-click building"), L.N("put them on its roof"), L.N("Right-drag"), L.N("form a line"), "F", L.N("pick everyone"), "C", L.N("pick idle troops and go to them"), "X   G", L.N("stop   fall back"), L.N("Shift+1 to 9"), L.N("keep those picked as a group"), L.N("Alt+1 to 9"), L.N("pick that group (twice: go to it)") },
            new[] { L.N("BUY AND BUILD"), "R   B   V", L.N("recruit, build, support"), L.N("1 to 0   -   ="), L.N("take a card (1 2 3 in a draft)"), L.N("Right-click   Esc"), L.N("put it away"), "Z", L.N("undo what you built"), L.N("Click a wall or gun"), L.N("repair, improve, remove"), "Delete", L.N("remove the picked wall or gun"), L.N("Click your building"), L.N("its card: train, research, add-on"), L.N("Right-click a troop's button"), L.N("keep training that troop"), L.N("`  (left of 1)"), L.N("next building with nothing to train"), "Y", L.N("tech tree: what each building unlocks") },
            new[] { L.N("VIEW AND TIME"), "W A S D", L.N("move the view"), L.N("Middle-drag"), L.N("pull the ground along"), L.N("Wheel"), L.N("zoom"), "Q   E", L.N("turn"), "H", L.N("back to the post"), "J", L.N("show the attack"), "Space", L.N("call the next wave"), "L", L.N("game speed"), "P", L.N("pause (Esc too, with nothing open)"), "Tab   T", L.N("street view   see through"), "I", L.N("this run's stats"), "M", L.N("mark the ground for the others"), "N", L.N("sound off or on") }
        };
        static readonly string[][] TouchKeys =
        {
            new[] { L.N("TROOPS"), L.N("Tap a soldier"), L.N("pick his squad (again: only him)"), L.N("Tap twice"), L.N("every one of his kind"), L.N("ALL   IDLE"), L.N("everyone, or those doing nothing"), L.N("Tap the ground"), L.N("send them there"), L.N("Drag from a soldier"), L.N("send them with an arrow"), L.N("Tap a building"), L.N("put them on its roof"), L.N("Hold a soldier"), L.N("add or take away his squad"), L.N("Hold the ground, drag"), L.N("pick everyone in the box"), L.N("LINE UP, then drag"), L.N("form a line"), L.N("+ GROUP"), L.N("keep those picked as a group") },
            new[] { L.N("BUY AND BUILD"), L.N("RECRUIT   BUILD   SUPPORT"), L.N("the cards"), L.N("Drag"), L.N("draw a wall"), L.N("Tap a wall or gun"), L.N("repair, improve, remove"), L.N("Tap your building"), L.N("its card: train, research, add-on"), L.N("REPEAT"), L.N("keeps training the last troop"), L.N("Hold any button"), L.N("what it is and does"), L.N("TECH"), L.N("what each building unlocks") },
            new[] { L.N("VIEW"), L.N("Drag"), L.N("move"), L.N("Two fingers"), L.N("zoom and turn"), L.N("The arrow on the map"), L.N("face north again"), L.N("Tap the map"), L.N("jump there"), L.N("Tap the wave"), L.N("show the attack"), L.N("CALL NOW"), L.N("the next wave, for supply") }
        };

        // HOW TO PLAY's basics, in teaching order: a film, what to do and why, and the way to do it with a mouse or a finger.
        struct Lesson
        {
            public HowDemo.Kind kind;
            public string title, text, mouse, touch;
            public Lesson(HowDemo.Kind k, string title, string text, string mouse, string touch) { kind = k; this.title = title; this.text = text; this.mouse = mouse; this.touch = touch; }
        }

        static readonly Lesson[] Lessons =
        {
            new Lesson(HowDemo.Kind.Goal, L.N("HOLD THE POST"), L.N("Keep the Command Post standing: the run ends when it falls, unless a Forward base takes over. Every wave is bigger and tougher."), L.N("H: back to the post"), L.N("Tap the small map to jump there")),
            new Lesson(HowDemo.Kind.Move, L.N("PICK AND MOVE"), L.N("Pick a soldier's squad, or drag a box round many, then point where they should go. They shoot by themselves at anything in reach."), L.N("Click or drag a box, right-click the ground"), L.N("Tap a soldier (or ALL), then tap the ground")),
            new Lesson(HowDemo.Kind.Train, L.N("RECRUIT TROOPS"), L.N("Your post trains Riflemen: 35 supply and 9 s each. A Barracks (150) trains more kinds, and each Depot (100) makes room for 8 more men."), L.N("R, then RIFLEMAN (key 1)"), L.N("RECRUIT, then RIFLEMAN")),
            new Lesson(HowDemo.Kind.Roof, L.N("TAKE A ROOF"), L.N("Send foot soldiers into a building, up to 10 a roof. Up there they reach 30% further, shoot over rooftops and are hard to hit. If the machines beat the door in, they are thrown out."), L.N("Pick troops, right-click a building"), L.N("Pick troops, tap a building")),
            new Lesson(HowDemo.Kind.Wall, L.N("WALLS AND GUNS"), L.N("Sandbags cost 16 a piece: drag to draw a line. Your troops fire over them while the machines tear through, and the bags stop lasers. An MG nest (220) behind the wall fires by itself."), L.N("B, SANDBAGS, then drag a line"), L.N("BUILD, SANDBAGS, then drag a line")),
            new Lesson(HowDemo.Kind.Wave, L.N("CALL IT EARLY"), L.N("Red pins show where the next wave comes from and how long until it does. Call it early to skip the wait: +1 supply for each second skipped, plus score."), L.N("Space, or CALL WAVE"), L.N("CALL NOW")),
            new Lesson(HowDemo.Kind.Cards, L.N("PICK A CARD"), L.N("Clear a wave and you get three upgrade cards: take one. The fight waits while you choose. Rare and elite cards hit harder; bargains give and take."), L.N("Click a card, or 1 2 3"), L.N("Tap a card")),
            new Lesson(HowDemo.Kind.Field, L.N("FIELD WORK"), L.N("Supply crates (+200) land in the streets: send anyone to touch one. Men inside a building search it for supply. One man reaching survivors brings them home."), L.N("Click the SUPPLY pin; right-click a building marked SEARCH"), L.N("Tap the SUPPLY pin; tap a building marked SEARCH")),
        };

        static readonly string[] Tips =
        {
            L.N("Killing a whole wave pays 450 + 130 x the wave in supply, and clearing it adds 60 + 15 x the wave."),
            L.N("Call a wave with the full 30 s left: +30 supply and 300 x its number in score, as much as clearing a wave."),
            L.N("Kills score points times your multiplier, up to x5. Losses drain it, and a hit on the post drops a whole step."),
            L.N("Lose no men in a wave: +150 x the wave and half a multiplier step. Walls hit but none lost: a full step."),
            L.N("On a roof troops reach 30% further, see over rooftops and are hit by lasers less than half as often."),
            L.N("A held building's door has 1,400 health. If it breaks, everyone inside lands in the street with 30 damage."),
            L.N("Whale mechs come from wave 4 and break a sandbag in 4 blows. Kill one before it touches anything for +75 score."),
            L.N("The red BREAKERS pin marks the nearest Whale mech in a wave. Snipers and grenadiers there save your wall."),
            L.N("Stack higher doubles a sandbag to 600 health for 20. A barrier (45, needs an Armory) has 1,100."),
            L.N("Ironclads take only 35% from most guns. Sniper and Gun Truck rounds go straight through armour."),
            L.N("The north opens at wave 1, the east at 2, the west at 3 and the south at 6. From wave 5 pushes come in pairs."),
            L.N("Search far out: loot grows with distance, and 1 in 8 buildings past 70 m hides a cache with a free card."),
            L.N("About 1 in 3 buildings past 60 m hide 5 to 14 dormant machines, which burst out when a man gets near the door."),
            L.N("After most waves survivors signal from a house. One man inside within 100 s brings 3 to 5 riflemen home."),
            L.N("Dormant machines in the streets pay only 1 supply per 5 kills and score nothing. Waking them is rarely worth it."),
            L.N("Lasers: a wall takes most bolts aimed at men behind it, roofs cut the hits by more than half, and men inside a building cannot be shot."),
            L.N("Ranked: a fresh map each run, no perks or film, 10 minutes of pause in all."),
        };

        // A screen of choices down the left and one page at a time on the right. The arrow keys and Enter work it.
        class Menu
        {
            public VisualElement root, list;
            public Plate body;
            public readonly List<Btn> items = new List<Btn>();
            public readonly List<VisualElement> pages = new List<VisualElement>();
            public readonly List<Action> acts = new List<Action>();
            public int at = -1, open = -1;
            // Each two-press item's way to take its question back (Risky).
            public readonly List<Action> risky = new List<Action>();
        }

        Menu titleMenu, pauseMenu, endMenu;
        Btn endAgain;
        VisualElement titleRoot, pauseRoot, endRoot, draftRoot;
        Label bestText;
        readonly List<Action> shown = new List<Action>();
        readonly List<VisualElement> keyLists = new List<VisualElement>();

        Menu NewMenu(string classes)
        {
            var m = new Menu();
            m.root = Ui.Box(root, "fill menu " + classes);
            m.root.pickingMode = PickingMode.Position;
            var frame = Ui.Box(m.root, "menu-frame");
            m.list = Ui.Box(frame, "menu-list");
            m.body = Ui.Plate(frame, "menu-body");
            return m;
        }

        Btn Item(Menu m, string label, string classes, Action act, VisualElement page = null)
        {
            int k = m.items.Count;
            Btn b = null;
            Action go = () =>
            {
                game.sfx.Ui(game.sfx.click, 0.6f);
                m.at = k;
                foreach (var r in m.risky) r();
                if (page != null) OpenPage(m, m.open == k && m == titleMenu ? -1 : k);
                else act();
                Light(m);
            };
            b = Ui.Button(m.list, label, "menu-item " + classes, go);
            m.items.Add(b);
            m.pages.Add(page);
            m.acts.Add(go);
            if (page != null) { m.body.Add(page); Ui.Show(page, false); }
            return b;
        }

        // The ones that throw something away ask once more (in their own words, when there is more to say than SURE?).
        // The question stands for a while, so the second press counts whether it comes at once or after a pause, a
        // look at the page or the pointer gone and back; pressing another item takes it back.
        const float RiskyFor = 8f;
        Btn Risky(Menu m, string label, Action act, Func<string> ask = null)
        {
            float asked = -99f;
            Btn b = null;
            int k = m.items.Count;
            b = Item(m, label, "", () =>
            {
                if (Time.unscaledTime - asked < RiskyFor) { asked = -99f; b.label.text = label; act(); return; }
                float at = asked = Time.unscaledTime;
                b.label.text = ask != null ? ask() : L.T("SURE?");
                b.schedule.Execute(() => { if (asked == at) { asked = -99f; b.label.text = label; } }).StartingIn((long)(RiskyFor * 1000f));
            });
            // Another item pressed: the question is taken back.
            m.risky.Add(() => { if (asked > -99f && m.at != k) { asked = -99f; b.label.text = label; } });
            return b;
        }

        void OpenPage(Menu m, int k)
        {
            for (int i = 0; i < m.pages.Count; i++) if (m.pages[i] != null) Ui.Show(m.pages[i], i == k);
            m.open = k;
            Ui.Show(m.body, k >= 0 && m.pages[k] != null);
            Refill();
            Light(m);
        }

        void Light(Menu m)
        {
            for (int i = 0; i < m.items.Count; i++)
            {
                m.items[i].EnableInClassList("open", i == m.open && m.pages[i] != null);
                m.items[i].EnableInClassList("at", i == m.at && !Ui.Touch);
            }
        }

        // ---- pages -----------------------------------------------------------------------------

        VisualElement Page(string title, out Label side)
        {
            var p = Ui.Box(null, "page");
            var head = Ui.Box(p, "page-head");
            Ui.Text(head, title, "page-title name");
            side = Ui.Text(head, "", "page-side name amber");
            return p;
        }

        VisualElement RunPage()
        {
            var p = Page(L.T("THIS RUN"), out Label side);
            var sl = new Slide(false, true);
            sl.AddToClassList("page-slide");
            p.Add(sl);
            var body = Ui.Text(sl.inner, "", "run-stats");
            body.enableRichText = true;
            shown.Add(() =>
            {
                Ui.Set(side, L.F("WAVE {0}", game.wave));
                Ui.Set(body, RunText(true));
            });
            return p;
        }

        // Every stat that differs from the start, then every card taken.
        string RunText(bool cards)
        {
            var sb = new System.Text.StringBuilder();
            if (cards)
                sb.Append("<color=#A8A496>").Append(L.T("Wave")).Append("</color>  ").Append(game.wave).Append("     <color=#A8A496>").Append(L.T("Score")).Append("</color>  ").Append(game.Score().ToString("N0", L.Fmt)).Append(" x").Append(game.mult)
                  .Append("     <color=#A8A496>").Append(L.T("Hostiles down")).Append("</color>  ").Append(game.horde.kills.ToString("N0", L.Fmt))
                  .Append("     <color=#A8A496>").Append(L.T("Force")).Append("</color>  ").Append(game.Population).Append(" / ").Append(game.PopCap).Append("\n\n");
            else sb.Append("<color=#F0AC42>").Append(L.T("RUN STATS")).Append("</color>   <color=#A8A496>").Append(L.T("I hides")).Append("</color>\n");
            int n = 0;
            foreach (var st in game.up.Stats())
            {
                if (!st.changed) continue;
                n++;
                sb.Append(L.T(st.name)).Append("   <color=").Append(st.good ? "#92BE6A" : "#E85842").Append(">").Append(L.T(st.value)).Append("</color>\n");
            }
            if (n == 0) sb.Append("<color=#A8A496>").Append(L.T("No changes yet. Upgrades come after each wave.")).Append("</color>\n");
            if (cards && game.up.list.Count > 0)
            {
                sb.Append("\n<color=#F0AC42>").Append(L.T("CARDS TAKEN")).Append("</color>\n");
                var seen = new Dictionary<string, int>();
                foreach (var c in game.up.list) seen[c] = seen.TryGetValue(c, out int k) ? k + 1 : 1;
                foreach (var kv in seen) sb.Append(L.T(kv.Key)).Append(kv.Value > 1 ? "  x" + kv.Value : "").Append("\n");
            }
            return sb.ToString();
        }

        VisualElement HowTo()
        {
            var p = Page(L.T("HOW TO PLAY"), out _);
            var s = new Slide(false, true);
            s.AddToClassList("page-slide");
            p.Add(s);
            // The goal is the first lesson: what ends the run and where the threat comes from.
            // The basics, each with a little film (HowDemo), and the way to do it for the mouse or the finger in use.
            Ui.Text(s.inner, L.T("THE BASICS"), "how-head name amber");
            var grid = Ui.Box(s.inner, "how-grid");
            foreach (var l in Lessons)
            {
                var card = Ui.Plate(grid, "how-card");
                card.Add(new HowDemo(l.kind));
                var tx = Ui.Box(card, "how-text");
                Ui.Text(tx, L.T(l.title), "how-title name");
                Ui.Text(tx, L.T(l.text), "how-body");
                var ctl = Ui.Text(tx, "", "how-ctl dim");
                var lesson = l;
                shown.Add(() => Ui.Set(ctl, L.T(Ui.Touch ? lesson.touch : lesson.mouse)));
            }
            Ui.Text(s.inner, L.T("TIPS AND TRICKS"), "how-head name amber");
            foreach (var tip in Tips)
            {
                var row = Ui.Box(s.inner, "how-tip");
                Ui.Text(row, "-", "how-dash amber");
                Ui.Text(row, L.T(tip), "how-tip-text");
            }
            Ui.Text(s.inner, L.T("CONTROLS"), "how-head name amber");
            var box = Ui.Box(s.inner, "keys");
            keyLists.Add(box);
            // Filled at the next Refill: the title's page and the pause menu's each have a list (the second one was
            // made after the first fill and stayed empty).
            keysDone = false;
            return p;
        }

        VisualElement Upgrades()
        {
            var p = Page(L.T("UPGRADES"), out Label purse);
            Ui.Text(p, L.T("Bought with commendations, which every run earns. Kept for good."), "page-note dim");
            var s = new Slide(false, true);
            s.AddToClassList("page-slide");
            p.Add(s);
            var grid = Ui.Box(s.inner, "perk-grid");
            foreach (var perk in Meta.Perks)
            {
                var k = perk;
                var card = Ui.Plate(grid, "perk-card");
                Ui.Text(card, L.T(k.name), "perk-name name");
                Ui.Text(card, L.T(k.text), "perk-text dim");
                var pips = Ui.Box(card, "perk-pips");
                var dots = new VisualElement[k.max];
                for (int i = 0; i < k.max; i++) dots[i] = Ui.Box(pips, "pip");
                var buy = Ui.Button(card, " ", "perk-buy", () =>
                {
                    game.sfx.Ui(Meta.Buy(k) ? game.sfx.buy : game.sfx.deny, 0.7f);
                    Refill();
                });
                shown.Add(() =>
                {
                    bool can = !k.Full && Meta.Purse >= k.Cost;
                    for (int i = 0; i < k.max; i++) dots[i].EnableInClassList("on", i < k.Rank);
                    Ui.Set(buy.label, k.Full ? L.T("COMPLETE") : can ? L.F("BUY   {0}", k.Cost) : L.F("COSTS   {0}", k.Cost));
                    buy.EnableInClassList("go", can);
                    buy.EnableInClassList("off", !can);
                });
            }
            shown.Add(() => Ui.Set(purse, L.P(Meta.Purse, "{0} commendation", "{0} commendations")));
            return p;
        }

        VisualElement Choice(VisualElement p, string name, string[] options, Func<int> now, Action<int> set)
        {
            var row = Ui.Box(p, "set-row");
            Ui.Text(row, L.T(name), "set-name");
            var box = Ui.Box(row, "set-options");
            var b = new Btn[options.Length];
            for (int i = 0; i < options.Length; i++)
            {
                int k = i;
                // Written out at once: a browser tab closed or reloaded straight after would otherwise lose the choice.
                b[i] = Ui.Button(box, L.T(options[i]), "set-option", () => { game.sfx.Ui(game.sfx.click, 0.6f); set(k); PlayerPrefs.Save(); Refill(); });
            }
            shown.Add(() => { int n = now(); for (int i = 0; i < b.Length; i++) b[i].EnableInClassList("on", i == n); });
            return row;
        }

        static readonly string[] OffOn = { L.N("OFF"), L.N("ON") };
        // A volume: OFF, then 20 to 100 in steps of 20, few enough for one row on a phone on its side. The four are
        // saved together (Sfx.SavePrefs); Choice writes them out at once.
        static readonly string[] Steps = { L.N("OFF"), "20", "40", "60", "80", "100" };

        void Level(VisualElement p, string name, Func<float> get, Action<float> set)
        {
            var row = Choice(p, name, Steps, () => Mathf.RoundToInt(get() * 5f), k => { set(k / 5f); Sfx.SavePrefs(); });
            row.AddToClassList("set-level");
        }

        // Set before the scene is loaded again for a new language: the title opens on SETTINGS.
        static bool reopenSettings;

        VisualElement SettingsPage(bool title)
        {
            var page = Page(L.T("SETTINGS"), out _);
            // The rows scroll: on a phone on its side the title's list (with the languages) is taller than the screen.
            var sl = new Slide(false, true);
            sl.AddToClassList("page-slide");
            page.Add(sl);
            var p = sl.inner;
            // Each language in its own name. Picked on the title only: the scene is loaded again so every word is
            // built in it, which a run in progress would not survive.
            if (title)
            {
                var lang = Choice(p, L.N("Language"), L.Names, () => L.Index, k =>
                {
                    if (L.Codes[k] == L.Lang) return;
                    L.Choose(L.Codes[k]);
                    reopenSettings = true;
                    StartCoroutine(FadeThen(() => game.Restart()));
                });
                lang.AddToClassList("set-lang");
            }
            // Sound off keeps the levels (the same as N, or the speaker on the HUD); the levels are each kind of sound.
            Choice(p, L.N("Sound"), OffOn, () => Sfx.Muted ? 0 : 1, k => game.sfx.SetMuted(k == 0));
            Level(p, L.N("Master"), () => Sfx.Master, v => Sfx.Master = v);
            Level(p, L.N("Effects"), () => Sfx.Effects, v => Sfx.Effects = v);
            Level(p, L.N("Music"), () => Music.Volume, v => Music.Volume = v);
            Level(p, L.N("Voice"), () => Sfx.Voice, v => Sfx.Voice = v);
            Choice(p, L.N("Captions"), OffOn, () => Sfx.Captions ? 1 : 0, k => { Sfx.Captions = k == 1; PlayerPrefs.SetInt("captions", k); });
            Choice(p, L.N("Reduce motion and flashing"), OffOn, () => Ui.Calm ? 1 : 0, k => { Ui.Calm = k == 1; PlayerPrefs.SetInt("calm", k); });
            Choice(p, L.N("Half speed (solo)"), OffOn, () => PlayerPrefs.GetInt("slow", 0), k => { PlayerPrefs.SetInt("slow", k); if (k == 0 && game.speed < 1f) game.SetSpeed(1f); });
            Choice(p, L.N("Graphics"), new[] { L.N("AUTO"), L.N("HIGH"), L.N("MEDIUM"), L.N("LOW") }, () => Ui.Graphics, Ui.SetGraphics);
            Choice(p, L.N("Goals and tips"), new[] { L.N("OFF"), L.N("ON") }, () => PlayerPrefs.GetInt("nextline", 1), k => PlayerPrefs.SetInt("nextline", k));
            Choice(p, L.N("Opening film"), new[] { L.N("FIRST RUN ONLY"), L.N("EVERY RUN") }, () => PlayerPrefs.GetInt("intro", 0), k => { PlayerPrefs.SetInt("intro", k); if (k == 1) PlayerPrefs.SetInt("introSeen", 0); });
            // On a phone the interface is sized to the screen, so this does nothing there and is not shown.
            var size = Choice(p, L.N("Interface size"), new[] { L.N("SMALL"), L.N("NORMAL"), L.N("LARGE") }, () => Ui.SizeChoice, Ui.SetSize);
            // A phone has no T or Tab: seeing inside buildings and the street view are switched here.
            // Both kept for the next run (Game.StartRun). Street view is only saved on the title and in the opening
            // film, whose cameras are not the run's, and put on when the run's own view begins.
            var cut = Choice(p, L.N("Cut roofs away"), new[] { L.N("OFF"), L.N("ON") }, () => game.cutawayAll ? 1 : 0, k => { game.cutawayAll = k == 1; PlayerPrefs.SetInt("cutaway", k); });
            bool later() => game.state == GameState.Title || Intro.Running;
            var street = Choice(p, L.N("Street view"), new[] { L.N("OFF"), L.N("ON") }, () => later() ? PlayerPrefs.GetInt("street", 0) : game.rig.street ? 1 : 0, k =>
            {
                PlayerPrefs.SetInt("street", k);
                if (!later() && game.rig.street != (k == 1)) game.rig.ToggleStreet();
            });
            shown.Add(() => { Ui.Show(size, !Ui.Compact); Ui.Show(cut, Ui.Touch); Ui.Show(street, Ui.Touch); });
            if (Ui.CanFullscreen) Choice(p, L.N("Full screen"), new[] { L.N("TURN ON OR OFF") }, () => -1, k => Ui.Fullscreen());
            return page;
        }

        bool keysTouch, keysDone;

        void Refill()
        {
            foreach (var s in shown) s();
            if (bestText != null) Ui.Set(bestText, Meta.BestWave > 0 ? L.F("Best so far: wave {0}", Meta.BestWave) : "");
            if (keysDone && keysTouch == Ui.Touch) return;
            keysDone = true;
            keysTouch = Ui.Touch;
            foreach (var box in keyLists)
            {
                box.Clear();
                foreach (var group in Ui.Touch ? TouchKeys : MouseKeys)
                {
                    var col = Ui.Box(box, "key-col");
                    Ui.Text(col, L.T(group[0]), "key-head name amber");
                    for (int i = 1; i + 1 < group.Length; i += 2)
                    {
                        var row = Ui.Box(col, "key-row");
                        Ui.Text(row, L.T(group[i]), "key-k");
                        Ui.Text(row, L.T(group[i + 1]), "key-t dim");
                    }
                }
            }
        }

        void BuildTitle()
        {
            titleMenu = NewMenu("title");
            titleRoot = titleMenu.root;
            var side = new Texture2D(64, 1, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            for (int x = 0; x < 64; x++) side.SetPixel(x, 0, new Color(0.012f, 0.012f, 0.012f, Mathf.SmoothStep(0.92f, 0.25f, x / 63f)));
            side.Apply();
            titleRoot.style.backgroundImage = side;
            Ui.Text(titleMenu.list, "INVASION", "logo display");
            Ui.Text(titleMenu.list, L.T("GRIDMIND's machines do not stop coming. Hold the cordon."), "tag dim");
            Item(titleMenu, L.T("PLAY"), "go", Deploy);
            // The page's own screens, where there is a page to show them (the browser build with its scripts).
            if (Game.HasPage)
            {
                // Seven items: on a phone held sideways the column is pressed together to fit (Hud.uss .long).
                titleMenu.list.AddToClassList("long");
                rankedItem = titleMenu.items.Count;
                Item(titleMenu, L.T("RANKED"), "", () => Game.Menu("ranked"));
                Item(titleMenu, L.T("CO-OP"), "", () => Game.Menu("coop"));
                boardItem = titleMenu.items.Count;
                Item(titleMenu, L.T("LEADERBOARD"), "", () => Game.Menu("board"));
            }
            int upgrades = titleMenu.items.Count;
            Item(titleMenu, L.T("UPGRADES"), "", null, Upgrades());
            Item(titleMenu, L.T("HOW TO PLAY"), "", null, HowTo());
            Item(titleMenu, L.T("SETTINGS"), "", null, SettingsPage(true));
            bestText = Ui.Text(titleMenu.list, "", "best dim");
            // The title opens on the city and PLAY, no page over it (a first visit too: the run teaches as it goes, and
            // HOW TO PLAY is one press away). Back from SETTINGS (a language change reloads) it opens there again.
            OpenPage(titleMenu, reopenSettings ? upgrades + 2 : -1);
            reopenSettings = false;
            titleMenu.at = 0;
            Light(titleMenu);
            DressTitle();
        }

        void Deploy()
        {
            // A phone gives the game its whole screen, if it will.
            if (Ui.Touch && Ui.CanFullscreen && !Screen.fullScreen && Application.platform == RuntimePlatform.WebGLPlayer) Ui.Fullscreen();
            game.StartRun();
        }

        // ---- the draft -----------------------------------------------------------------------

        class OfferCard { public Btn el; public VisualElement edge, icon; public Label change, rank, name, text; }
        readonly OfferCard[] offerCards = new OfferCard[3];
        Btn rerollBtn;
        Label draftSub, draftForecast;
        int forecastWave = -1;

        // Show the actual pushes in arrival order. A postponed draft can reopen mid-wave.
        void RefreshForecast()
        {
            int next = game.waveActive ? -1 : game.wave + 1;
            if (next == forecastWave) return;
            forecastWave = next;
            Ui.Show(draftForecast, next > 0);
            if (next < 0) return;
            string line = L.F("WAVE {0}", next);
            if (game.nextTwist != Game.Twist.None) line += "  ·  " + game.NextTwistLabel;
            foreach (var p in game.pushes)
                line += "   /   " + L.T(p.side) + " " + p.count.ToString("N0", L.Fmt);
            draftForecast.text = line;
        }
        // The draft opens by itself after a wave, often under a finger about to tap the ground or a digit on its way
        // down to train a man: its cards and keys wait a moment, from when these three cards went up.
        float draftAt = -10f;
        const float DraftGuard = 0.8f;
        List<Upgrades.Offer> draftFor;

        // The cards on screen are the ones on offer, and have been up long enough to have been read.
        public bool DraftReady { get { return Ui.Shown(draftRoot) && draftFor == game.offers && (takenFor != game.offers || game.Tick > takenTick + (game.mode == Mode.Coop ? 60 : 0)) && Time.unscaledTime - draftAt >= DraftGuard; } }

        // A digit that was down before the cards were ready puts the moment off: keys pressed to train do not pick.
        public void DraftHold(float s) { draftAt = Mathf.Max(draftAt, Time.unscaledTime + s - DraftGuard); }

        void BuildDraft()
        {
            draftRoot = Ui.Box(root, "fill draft");
            draftRoot.pickingMode = PickingMode.Position;
            Ui.Text(draftRoot, L.T("CHOOSE AN UPGRADE"), "draft-title display");
            draftSub = Ui.Text(draftRoot, "", "draft-sub dim");
            draftForecast = Ui.Text(draftRoot, "", "draft-forecast");
            Ui.Show(draftForecast, false);
            forecastWave = -1;
            var row = Ui.Box(draftRoot, "offers");
            for (int i = 0; i < 3; i++)
            {
                int k = i;
                var c = new OfferCard();
                // A card is taken only by a press that began on it after the wait and stayed put: not by a finger that
                // was already coming down when the draft opened, nor by a drag that happens to end where it began.
                float pressT = -10f;
                Vector2 pressAt = Vector2.zero;
                bool slid = false;
                c.el = Ui.Button(row, "", "offer", () =>
                {
                    if (!DraftReady || pressT < draftAt + DraftGuard || slid) return;
                    Take(k);
                });
                c.el.RegisterCallback<PointerDownEvent>(e => { pressT = Time.unscaledTime; pressAt = e.position; slid = false; }, TrickleDown.TrickleDown);
                c.el.RegisterCallback<PointerMoveEvent>(e => { if (((Vector2)e.position - pressAt).sqrMagnitude > 12f * 12f) slid = true; }, TrickleDown.TrickleDown);
                c.edge = Ui.Box(c.el, "offer-edge");
                Ui.Text(c.el, (i + 1).ToString(), "offer-key name dim");
                c.icon = Ui.Icon(c.el, null, "offer-icon");
                c.rank = Ui.Text(c.el, "", "offer-rank");
                c.name = Ui.Text(c.el, "", "offer-name name");
                c.text = Ui.Text(c.el, "", "offer-text dim");
                c.change = Ui.Text(c.el, "", "offer-change");
                offerCards[i] = c;
            }
            var foot = Ui.Box(draftRoot, "draft-foot");
            rerollBtn = Ui.Button(foot, " ", "", () =>
            {
                if (!DraftReady || !Mine()) return;
                if (game.supply < game.RerollPrice) { game.sfx.Ui(game.sfx.deny, 0.5f); Toast(L.T("Not enough supply")); return; }
                game.Do(game.mode == Mode.Coop ? new Order(Op.Reroll, game.offersDrawn) : new Order(Op.Reroll));
                Sent();
            });
            Ui.Button(foot, L.T("DECIDE LATER"), "", () => { game.Do(Op.Later); game.OpenDraft(false); AfterDraft(); });
            Ui.Show(draftRoot, false);
        }

        // A card is taken by an order, which runs at the next tick: until the cards change, no second press counts
        // (one would take a card from the next draft owed). An order that ran and changed nothing (new cards the
        // supply no longer covered) lets go once its tick has passed: in co-op, where it comes back through the relay,
        // two seconds of ticks later.
        List<Upgrades.Offer> takenFor;
        int takenTick;

        void Sent() { takenFor = game.offers; takenTick = game.Tick; }

        public void Take(int k)
        {
            if (!DraftReady || !Mine() || k >= game.offers.Count) return;
            // In co-op the press names the cards it saw (Game.Apply): another player's take or reroll may land first.
            game.Do(game.mode == Mode.Coop ? new Order(Op.Take, k, game.offersDrawn) : new Order(Op.Take, k));
            Sent();
        }

        // In co-op the cards go round the players: someone else's are shown, not taken.
        bool Mine()
        {
            if (game.MayTake) return true;
            game.sfx.Ui(game.sfx.deny, 0.5f);
            Toast(game.DraftNote());
            return false;
        }

        void AfterDraft()
        {
            ShowDraft(game.Drafting);
            refresh = 0;
        }

        void ShowDraft(bool on)
        {
            // The wait starts again for every new set of three: the next draft owed, or new cards bought.
            if (on && (!Ui.Shown(draftRoot) || draftFor != game.offers)) draftAt = Time.unscaledTime;
            draftFor = on ? game.offers : null;
            Ui.Show(draftRoot, on);
            // In co-op the fight goes on behind the cards: a lighter shade.
            draftRoot.EnableInClassList("coop", game.mode == Mode.Coop);
            if (!on) return;
            RefreshForecast();
            draftSub.text = (game.DraftNote() ?? L.T("The fight waits while you choose.")) + (game.offersOwed > 1 ? "  " + L.P(game.offersOwed, "{0} to take.", "{0} to take.") : "");
            for (int i = 0; i < 3; i++)
            {
                var c = offerCards[i];
                bool has = i < game.offers.Count;
                Ui.Show(c.el, has);
                if (!has) continue;
                var o = game.offers[i];
                c.name.text = L.T(o.name);
                c.text.text = L.T(o.text);
                var ch = game.up.Preview(o);
                c.change.text = string.Join("\n", ch);
                Ui.Show(c.change, ch.Count > 0);
                int had = game.up.Count(o.name);
                if (had > 0) c.name.text = L.T(o.name) + "  " + new string('I', had + 1);
                c.rank.text = L.T(Ranks[o.rare]);
                c.rank.style.color = RankInk[o.rare];
                c.edge.style.backgroundColor = RankInk[o.rare];
                c.name.style.color = o.rare == 0 ? Bone : RankInk[o.rare];
                c.icon.style.backgroundImage = icons[Mathf.Clamp(o.icon, 0, icons.Length - 1)];
            }
            rerollBtn.label.text = game.RerollPrice == 0 ? L.T("NEW CARDS   FREE") : L.F("NEW CARDS   {0}", game.RerollPrice);
            rerollBtn.EnableInClassList("off", game.supply < game.RerollPrice);
        }

        // ---- pause and end -------------------------------------------------------------------

        void BuildPause()
        {
            pauseMenu = NewMenu("pause");
            pauseRoot = pauseMenu.root;
            pausedTitle = Ui.Text(pauseMenu.list, L.T("PAUSED"), "menu-title display");
            pausedNote = Ui.Text(pauseMenu.list, "", "tag dim");
            Item(pauseMenu, L.T("RESUME"), "go", () => game.AskPause());
            Item(pauseMenu, L.T("THIS RUN"), "", null, RunPage());
            Item(pauseMenu, L.T("HOW TO PLAY"), "", null, HowTo());
            Item(pauseMenu, L.T("SETTINGS"), "", null, SettingsPage(false));
            // Leaving a run keeps what it has earned so far: the second press says how much, and banks it on the way out.
            Func<string> keeps = () => { int n = Meta.Worth(game); return n > 0 ? L.F("SURE? +{0} EARNED", n) : L.T("SURE?"); };
            // Restart: the run is left as QUIT leaves it, and a new one starts. A ranked run is ended and reported as a
            // quit, marked again so the page asks for a new ticket itself.
            againBtn = Risky(pauseMenu, Tx("RESTART RUN"), () =>
            {
                if (game.mode == Mode.Ranked) { game.again = true; game.LeaveRun(); return; }
                game.Bank();
                Game.Again = true;
                StartCoroutine(FadeThen(() => game.Restart()));
            }, () => game.mode == Mode.Ranked ? L.T("SURE?") : keeps());
            // A ranked run ends where it stands (its result goes to the server); co-op leaves the match.
            Risky(pauseMenu, L.T("QUIT TO TITLE"), () => { if (game.LeaveRun()) return; game.Bank(); StartCoroutine(FadeThen(() => game.Restart())); }, keeps);
            OpenPage(pauseMenu, 1);
            pauseMenu.at = 0;
            Light(pauseMenu);
        }

        Label pausedTitle, pausedNote;
        Btn againBtn;

        // Ranked: the real time the run has stood still, against what the server allows. Co-op and ranked cannot start again.
        void UpdatePause()
        {
            bool ranked = game.mode == Mode.Ranked;
            Ui.Show(againBtn, game.mode == Mode.Solo || game.mode == Mode.Ranked);
            // Ranked has its note as well as every item: on a phone the column is pressed together to fit.
            pauseMenu.list.EnableInClassList("long", ranked);
            Ui.Show(pausedNote, ranked || game.mode == Mode.Coop);
            if (ranked)
            {
                int t = Mathf.FloorToInt(game.pausedFor);
                Ui.Set(pausedNote, L.T("RANKED") + "   ·   " + L.F("stood still {0}:{1} of {2}:00", t / 60, (t % 60).ToString("00"), (int)(Game.PauseAllowed / 60)) + "   ·   " + L.T("QUIT ends the run here"));
            }
            else if (game.mode == Mode.Coop) Ui.Set(pausedNote, L.T("CO-OP") + "   ·   " + L.T("paused for everyone") + "   ·   " + L.T("QUIT leaves the match"));
        }

        // ---- co-op: who is in the match, and a mark while the others' orders are awaited -----------------
        Label rosterText, waitText;

        public void Roster(string text)
        {
            if (root == null) return;
            if (rosterText == null)
            {
                rosterText = Ui.Text(root, "", "name sh");
                rosterText.pickingMode = PickingMode.Ignore;
                rosterText.style.position = Position.Absolute;
                rosterText.style.left = 14;
                rosterText.style.top = 96;
                rosterText.style.fontSize = 13;
                rosterText.style.color = Bone;
            }
            Ui.Set(rosterText, text);
            Ui.Show(rosterText, !string.IsNullOrEmpty(text));
        }

        public void Waiting(bool on)
        {
            if (root == null || waitText == null && !on) return;
            if (waitText == null)
            {
                waitText = Ui.Text(root, L.T("WAITING FOR THE OTHER PLAYER"), "name sh");
                waitText.pickingMode = PickingMode.Ignore;
                waitText.style.position = Position.Absolute;
                waitText.style.right = 14;
                waitText.style.bottom = 150;
                waitText.style.fontSize = 14;
                waitText.style.color = Amber;
            }
            Ui.Show(waitText, on);
        }

        Label endTitle, endCause, endReach, endBest, taken, ledger, scoreParts;
        readonly Label[] stat = new Label[5];
        // The end screen takes no press and no Enter for its first moment: the click that was meant for the fight as the
        // post fell must not start the next run.
        const float EndWait = 0.8f;
        float endShown = -9f;
        bool endWaiting;

        void BuildEnd()
        {
            endRoot = Ui.Box(root, "fill menu end");
            endRoot.pickingMode = PickingMode.Position;
            // Everything to read sits on one dark plate, so it is legible whatever the scene behind is doing.
            var plate = Ui.Plate(endRoot, "end-plate");
            endTitle = Ui.Text(plate, "", "menu-title display");
            // Why it ended, then how far it got against the best: the same wave number the title screen keeps.
            endCause = Ui.Text(plate, "", "end-cause");
            var reach = Ui.Box(plate, "end-reach-row");
            endReach = Ui.Text(reach, "", "end-reach name amber");
            endBest = Ui.Text(reach, "", "end-best name");
            var row = Ui.Box(plate, "stats");
            string[] names = { L.T("SCORE"), L.T("HOSTILES DOWN"), L.T("TROOPS LOST"), L.T("TIME"), L.T("COMMENDATIONS") };
            for (int i = 0; i < stat.Length; i++)
            {
                var s = Ui.Box(row, "stat");
                stat[i] = Ui.Text(s, "", "stat-n name amber");
                Ui.Text(s, names[i], "stat-l dim");
            }
            // The cards taken and the ledger slide when they are long, so the buttons stay on the screen.
            var list = new Slide(false, true);
            list.AddToClassList("end-slide");
            plate.Add(list);
            list.inner.style.alignItems = Align.Center;
            // Where the score came from, part by part.
            scoreParts = Ui.Text(list.inner, "", "taken");
            taken = Ui.Text(list.inner, "", "taken dim");
            ledger = Ui.Text(list.inner, "", "ledger dim");
            endMenu = new Menu { root = endRoot, list = Ui.Box(endRoot, "end-btns"), body = new Plate() };
            // After a ranked run, again means a new ticket from the page; after co-op, back to the match's room. Only a
            // solo run starts the next one here.
            endAgain = Item(endMenu, L.T("PLAY AGAIN"), "go", () =>
            {
                if (game.mode == Mode.Ranked) Game.Menu("ranked");
                else if (game.mode == Mode.Coop) Game.Menu("coop");
                else { Game.Again = true; StartCoroutine(FadeThen(() => game.Restart())); }
            });
            Item(endMenu, L.T("UPGRADES AND TITLE"), "", () => StartCoroutine(FadeThen(() => game.Restart())));
            endMenu.at = 0;
        }

        // The post has fallen and the field is watched a moment before the panel (Game.DrawFinale): the fight's own
        // controls and marks go now, and the end menu's keys wait until ShowEnd.
        public void EndComing()
        {
            stateOn = false;
            ShowHud(false);
            endShown = float.MaxValue;
        }

        public void ShowEnd(bool won)
        {
            endTitle.text = won ? L.T("CORDON HELD") : L.T("CORDON LOST");
            endAgain.label.text = game.mode == Mode.Ranked ? L.T("RANKED AGAIN") : game.mode == Mode.Coop ? L.T("CO-OP ROOM") : L.T("PLAY AGAIN");
            endTitle.style.color = won ? Amber : Red;
            Ui.Set(endCause, L.T(game.endCause));
            Ui.Show(endCause, game.endCause.Length > 0);
            endReach.text = game.wave > 0 ? L.F("REACHED WAVE {0}", game.wave) : L.T("FELL BEFORE WAVE 1");
            bool best = Meta.BestWave > game.bestBefore;
            endBest.text = best ? L.T("NEW BEST") : game.bestBefore > 0 ? L.F("best: wave {0}", game.bestBefore) : "";
            endBest.style.color = best ? Green : Dim;
            stat[0].text = game.Score().ToString("N0", L.Fmt);
            stat[1].text = game.horde.kills.ToString("N0", L.Fmt);
            stat[2].text = game.lost.ToString();
            stat[3].text = (int)(game.elapsed / 60) + ":" + ((int)(game.elapsed % 60)).ToString("00");
            stat[4].text = "+" + game.earned;
            scoreParts.text = game.ScoreBreakdown();
            taken.text = game.up.list.Count > 0 ? L.T("UPGRADES TAKEN:") + "   " + string.Join("   ", game.up.list.ConvertAll(L.T)) : "";
            // Where the supply came from and went: in minus out is what is left on the counter.
            ledger.text = game.ledger.Summary() + "\n" + L.F("UNSPENT {0}", game.supply.ToString("N0", L.Fmt)) + "      " + L.F("CITY SEED {0}", game.seed);
            endShown = Time.unscaledTime;
            endMenu.at = 0;
            Light(endMenu);
            OnStateChanged();
            StartCoroutine(Pulse(flash, won ? Amber : Red, 0.55f, 0.3f));
            StartCoroutine(Ease.Tween(0.4f, k => endTitle.style.scale = new Scale(Vector2.one * Mathf.Max(0.01f, k)), Ease.OutBack));
            // Faded in over the fallen post rather than cut to.
            endRoot.style.opacity = 0f;
            StartCoroutine(Ease.Tween(0.6f, k => endRoot.style.opacity = k, Ease.OutCubic));
        }

        void UpdateMenus()
        {
            var s = game.state;
            var m = s == GameState.Title ? titleMenu : s == GameState.Paused ? pauseMenu : s == GameState.Ended ? endMenu : null;
            if (s == GameState.Paused) UpdatePause();
            if (m == null || WebWarm.Busy || Game.Covered) return;
            if (s == GameState.Ended)
            {
                // Its buttons are dead, and look it, until the screen has been up a moment; Enter waits with them.
                bool wait = Time.unscaledTime - endShown < EndWait;
                if (wait != endWaiting) { endWaiting = wait; foreach (var b in endMenu.items) b.SetEnabled(!wait); }
                if (wait) return;
            }
            if (keysTouch != Ui.Touch) { Refill(); Light(m); }
            var k = UnityEngine.InputSystem.Keyboard.current;
            if (k == null) return;
            int step = (k.downArrowKey.wasPressedThisFrame || k.sKey.wasPressedThisFrame || k.rightArrowKey.wasPressedThisFrame ? 1 : 0) - (k.upArrowKey.wasPressedThisFrame || k.wKey.wasPressedThisFrame || k.leftArrowKey.wasPressedThisFrame ? 1 : 0);
            if (step != 0)
            {
                m.at = (m.at + step + m.items.Count) % m.items.Count;
                // Pages open as they are passed over, so nothing is hidden behind a choice.
                if (m.pages[m.at] != null) OpenPage(m, m.at);
                Light(m);
                game.sfx.Ui(game.sfx.click, 0.3f, 1.2f);
            }
            else if ((k.enterKey.wasPressedThisFrame || k.numpadEnterKey.wasPressedThisFrame) && m.at >= 0) m.acts[m.at]();
            // Esc puts away the page open on the title, as it closes everything else.
            else if (k.escapeKey.wasPressedThisFrame && m == titleMenu && m.open >= 0) { OpenPage(m, -1); game.sfx.Ui(game.sfx.click, 0.3f); }
        }

        // ---- the gunner's screen -------------------------------------------------------------

        VisualElement sight, spTape, spFire, spZoomNow, spZoomLens;
        Label spMode, spTime, spKills, spData, spVoice, spDanger, spHelp, spPost;
        Btn spLeave;
        readonly Label[] spTapeT = new Label[9];
        readonly Btn[] spGun = new Btn[3];
        readonly Label[] spGunName = new Label[3], spGunLeft = new Label[3];
        readonly VisualElement[] spGunBar = new VisualElement[3];
        public Action<int> onGun;
        public Action onSwap, onLeave;

        void BuildSight()
        {
            sight = Ui.Box(root, "fill sp");
            for (int i = 0; i < 4; i++)
            {
                var f = Ui.Box(sight, "sp-frame");
                bool r = i % 2 == 1, b = i > 1;
                if (r) { f.style.right = 24; f.style.borderRightWidth = 2; } else { f.style.left = 24; f.style.borderLeftWidth = 2; }
                if (b) { f.style.bottom = 20; f.style.borderBottomWidth = 2; } else { f.style.top = 20; f.style.borderTopWidth = 2; }
            }
            spTape = Ui.Box(sight, "sp-tape");
            for (int i = 0; i < 9; i++) spTapeT[i] = Ui.Text(spTape, "", "sp-tape-t sh");
            Ui.Box(spTape, "sp-notch");
            spMode = Ui.Text(sight, "", "sp-mode sh");
            var right = Ui.Box(sight, "sp-right");
            spTime = Ui.Text(right, "", "sp-time sh");
            spKills = Ui.Text(right, "", "sp-kills sh");
            var tools = Ui.Box(sight, "sp-tools");
            Ui.Button(tools, L.T("HOT / COLD"), "", () => { if (onSwap != null) onSwap(); });
            // LEAVE asks once (the gunner's own code: the label reads SURE? while it waits for the second press).
            spLeave = Ui.Button(tools, L.T("LEAVE"), "", () => { if (onLeave != null) onLeave(); });
            var spPause = Ui.Button(tools, "", "sp-pause", () => game.AskPause());
            spPause.Add(new Glyph("pause", 16) { ink = Color.white });
            spData = Ui.Text(sight, "", "sp-data sh");
            // The zoom bar: narrow at the top, wide at the bottom; the mark is the gun in hand's narrowest useful lens.
            var zoom = Ui.Box(sight, "sp-zoom");
            Ui.Text(zoom, L.T("ZOOM"), "sp-zoom-t sh");
            var track = Ui.Box(zoom, "sp-zoom-track");
            spZoomLens = Ui.Box(track, "sp-zoom-lens");
            spZoomNow = Ui.Box(track, "sp-zoom-now");
            var guns = Ui.Box(sight, "sp-guns");
            for (int i = 0; i < 3; i++)
            {
                int k = i;
                spGun[i] = Ui.Button(guns, "", "sp-gun", () => { if (onGun != null) onGun(k); });
                var row = Ui.Box(spGun[i], "sp-gun-row");
                spGunName[i] = Ui.Text(row, "", "sp-gun-t sh");
                spGunLeft[i] = Ui.Text(row, "", "sp-gun-t sh");
                spGunBar[i] = Ui.Box(Ui.Box(spGun[i], "sp-gun-back"), "sp-gun-bar");
            }
            spVoice = Ui.Text(sight, "", "sp-voice sh");
            spHelp = Ui.Text(sight, L.T("Hold left mouse: fire     1 2 3: gun     Wheel: zoom     W A S D or screen edge: move     T: hot / cold     P: pause     Esc: leave"), "sp-help sh");
            spDanger = Ui.Text(sight, L.T("DANGER CLOSE"), "sp-danger sh");
            // The field's alarms are not drawn up here: the one that ends the run is.
            spPost = Ui.Text(sight, L.T("COMMAND POST UNDER ATTACK"), "sp-post sh");
            spFire = Ui.Box(sight, "sp-fire");
            spFire.pickingMode = PickingMode.Position;
            spFire.name = "sp-fire";
            Ui.Text(spFire, L.T("FIRE"), "sp-fire-t");
            Ui.Show(sight, false);
        }

        // Every menu keeps clear of a notch and the home bar; its backdrop still runs to the screen's edge.
        void RelayoutMenus()
        {
            var s = Ui.Safe;
            foreach (var r in new[] { titleRoot, pauseRoot, endRoot, draftRoot })
            {
                if (r == null) continue;
                r.style.paddingLeft = s.x;
                r.style.paddingRight = s.y;
                r.style.paddingTop = s.z;
                r.style.paddingBottom = s.w;
            }
            // On a phone a page slides inside the safe canvas less 24, its title and the plate's edges.
            float tall = Ui.Size.y - s.z - s.w - 84f;
            root.Query<Slide>(className: "page-slide").ForEach(sl =>
            {
                if (Ui.Compact) sl.style.maxHeight = Mathf.Max(120f, tall);
                else sl.style.maxHeight = StyleKeyword.Null;
            });
        }

        void RelayoutSight()
        {
            var s = Ui.Safe;
            sight.style.left = s.x;
            sight.style.right = s.y;
            sight.style.top = s.z;
            sight.style.bottom = s.w;
        }

        public bool IsFire(VisualElement e) { return e == spFire; }

        public class SightState
        {
            public string[] name = new string[3], left = new string[3];
            public float[] fill = new float[3];
            public int pick, kills;
            public float time, head, voiceA, dangerA, zoom, lens;
            public string mode, data, voice;
            public bool firing, leaving, post;
        }

        public void ShowSight(SightState s)
        {
            Ui.Set(spMode, s.mode);
            Ui.Set(spTime, L.F("STATION  {0} s", Mathf.CeilToInt(s.time)));
            spTime.style.opacity = s.time < 8f && Mathf.Repeat(Time.unscaledTime, 0.5f) < 0.2f ? 0.3f : 1f;
            Ui.Set(spKills, L.F("KILLS  {0}", s.kills));
            Ui.Set(spData, s.data);
            Ui.Set(spVoice, s.voice);
            spVoice.style.opacity = s.voiceA;
            spDanger.style.opacity = s.dangerA;
            spPost.style.opacity = !s.post ? 0f : Mathf.Repeat(Time.unscaledTime, 0.8f) < 0.55f ? 1f : 0.3f;
            Ui.Set(spLeave.label, s.leaving ? L.T("SURE?") : L.T("LEAVE"));
            spFire.EnableInClassList("down", s.firing);
            spZoomNow.style.top = Length.Percent(100f * s.zoom);
            spZoomLens.style.top = Length.Percent(100f * s.lens);
            for (int i = 0; i < 3; i++)
            {
                spGun[i].EnableInClassList("on", i == s.pick);
                Ui.Set(spGunName[i], s.name[i]);
                Ui.Set(spGunLeft[i], s.left[i]);
                spGunBar[i].style.width = Length.Percent(100f * s.fill[i]);
            }
            for (int i = 0; i < spTapeT.Length; i++)
            {
                float d = Mathf.Round(s.head / 10f) * 10f + (i - 4) * 10f;
                spTapeT[i].style.translate = new Translate((d - s.head) * (Ui.Compact ? 4f : 6f), 0);
                Ui.Set(spTapeT[i], Mathf.RoundToInt(Mathf.Repeat(d, 360f)).ToString("000"));
                spTapeT[i].style.opacity = Mathf.Clamp01(0.95f - Mathf.Abs(d - s.head) * 0.02f);
            }
        }
    }
}
