using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Horde
{
    // What the city throws at you, and when. The streets are full of infected asleep on their feet until
    // something wakes them; a wave comes in several pushes from different sides, each announced; some waves have
    // a twist. Between waves there is the city to pick over: buildings to search and survivors to fetch.
    public partial class Game
    {
        public enum Twist { None, Runners, Brutes, Bloaters, Screamers, Encircle, Fog, Night, Rising, Tide }

        static readonly string[] TwistName = { "", L.N("RUNNERS"), L.N("WHALES"), L.N("RUGGERS"), L.N("UPLINKS"), L.N("ENCIRCLED"), L.N("FOG"), L.N("NIGHT"), L.N("REBOOT"), L.N("THE TIDE") };
        static readonly string[] TwistLine = { "", "runners", "incoming", "incoming", "incoming", "encircled", "fog", "night", "incoming", "tide" };
        static readonly string[] TwistNote =
        {
            "",
            L.N("Most of them sprint. Fewer, but they close fast."),
            L.N("A pack of Whale mechs leads them. Heavy weapons, or fall back."),
            L.N("Ruggers in the crowd: they blow up. Shoot them before they reach your line."),
            L.N("Uplinks overclock the machines round them. Kill them first."),
            L.N("They come from every side at once."),
            L.N("Fog: everyone sees less. Hold close."),
            L.N("Night: you see less. Their sensors do not."),
            L.N("Anyone who falls this wave is rebuilt as a machine."),
            L.N("One enormous slow mass. Do not let it reach you.")
        };

        public class Push
        {
            public Vector3 at;
            public readonly List<int> cells = new List<int>();
            public int count, left;
            public float start, rate, carry, pace;
            // Brutes still to come in this push: they lead it, in the first fifth of its pour (P4).
            public int brutes;
            public string side;
            public bool told;
        }

        public readonly List<Push> pushes = new List<Push>();
        public Twist twist, nextTwist;
        Twist lastTwist;
        public float waveClock;
        public string TwistLabel { get { return L.T(TwistName[(int)twist]); } }
        public string NextTwistLabel { get { return L.T(TwistName[(int)nextTwist]); } }
        // How far everyone can see: lowered by fog and night.
        public float sight = 1f;

        int WaveSizeOf(int w) { return WaveSizeAt(w, up.horde); }

        // Bodies in a wave: the live table, then 900 more a wave. For the bench, a first wave above 0 swaps the table
        // for a first wave, a step a wave, and a bend that steepens it up to wave 10, after which it goes on rising by
        // the step it had reached there (Game.waveFirst=400, Game.waveStep=300, Game.waveBend=50).
        static readonly int[] WaveSize = { 400, 750, 1250, 2000, 2900, 4000, 5300, 6800 };
        public static float waveFirst, waveStep = 300f, waveBend = 50f;
        // The health of an ordinary infected: a base, so much a wave, and so much a wave squared.
        public static float hpBase = 30f, hpStep = 5f, hpBend = 0.4f;
        public static int bonusBase = 60, bonusStep = 15;
        // Past bodyCap a wave gets meaner, not longer: what the table asks for beyond it is paid in health and in more
        // brutes, armoured and spitters, each by the square root of the weight (table over bodies). From the wave after
        // endlessFrom, health, bites and stones grow by `endless` a wave, compounding: the clock that ends every run.
        public static float bodyCap = 3600f, endless = 1.07f;
        public static int endlessFrom = 8;
        // Past endlessAccelFrom the step itself grows by endlessAccel a wave (x1.08 at 13, x1.09 at 14 ...), so the
        // growth beats any fixed rate a card or a level of research could add (RUNS_MUST_END 6.4, item 4).
        public static int endlessAccelFrom = 12;
        public static float endlessAccel = 0.01f;
        public static float Endless(int w)
        {
            if (w <= endlessFrom) return 1f;
            float e = Mathf.Pow(endless, w - endlessFrom);
            if (endlessAccel > 0) for (int k = Mathf.Max(endlessAccelFrom, endlessFrom) + 1; k <= w; k++) e *= 1f + endlessAccel * (k - endlessAccelFrom) / endless;
            return e;
        }
        // This wave's weight and the next one's (1 while the table is under the cap).
        public float waveWeight = 1f, nextWeight = 1f;
        // The health of an ordinary infected in this wave, as the banner gives it.
        public float WaveHealth { get { return PlainHealth(wave) * Mathf.Sqrt(waveWeight) * Endless(wave); } }

        public static int WaveSizeAt(int w, float hordeMul)
        {
            float n = w <= WaveSize.Length ? WaveSize[w - 1] : 6800 + (w - WaveSize.Length) * 900;
            if (waveFirst > 0)
            {
                float k = Mathf.Min(w - 1, 9);
                n = waveFirst + waveStep * (w - 1) + waveBend * k * k + (w > 10 ? 18f * waveBend * (w - 10) : 0f);
            }
            return Mathf.RoundToInt(n * hordeMul * waveScale);
        }

        // The health of an ordinary infected at a wave, before its class multiplier.
        public static float PlainHealth(int w) { return hpBase + w * hpStep + w * w * hpBend; }
        // Supply paid per kill at a wave: one supply for this many kills (the old rule, kept for the bench's -curve).
        public static float KillsPerSupply(int w) { return Mathf.Lerp(payEarly, payLate, Mathf.Clamp01((w - 1) / 7f)); }
        // What a whole wave pays in kills, before cards: a straight line, a quarter more for the Tide and Encircled.
        public static int Bounty(int w, Twist t) { return Mathf.RoundToInt((purseBase + purseStep * w) * (t == Twist.Tide || t == Twist.Encircle ? 1.25f : 1f)); }
        public int NextBounty { get { return Mathf.RoundToInt(Bounty(wave + 1, nextTwist) * up.killPay); } }
        public static int WaveBonusAt(int w) { return bonusBase + w * bonusStep; }
        // A bite on a wall or building grows with the wave (P6); a brute's blow is bruteBlow. Doors stay 9.
        public static float biteStep = 0.08f, bruteBlow = 75f;
        public float WorksBite { get { return 9f * (1f + biteStep * wave) * Endless(wave); } }
        // Pushes in a wave, the wave pushes start leaving in pairs, and the wave the south opens.
        public static int pairFrom = 5, southFrom = 6, pushes23 = 2, pushes45 = 2, pushesLate = 4;
        // When the brutes of a push come: 1 leads it (the first fifth of its pour), 0 anywhere in it.
        public static int bruteLead = 1;
        public static int PushesAt(int w) { return w <= 1 ? 1 : w <= 3 ? pushes23 : w <= 5 ? pushes45 : pushesLate; }
        // Spitters in a wave from the third: spitBase + spitStep a wave, at most 5% once the weight is on.
        public static float spitBase = 0.005f, spitStep = 0.002f;
        public static float SpitShare(int w) { return w >= 3 ? Mathf.Min(0.05f, spitBase + spitStep * w) : 0f; }
        // The spitters' share after the wave's weight is on: at most this (BALANCE_HARD P1 says 5%; it was not).
        public static float spitCap = 0.05f;
        // INVASION: Zappers (laser infantry) in every wave: gunBase at wave 1, gunStep more a wave, at most gunCap.
        public static float gunBase = 0.05f, gunStep = 0.025f, gunCap = 0.18f;
        public static float GunShare(int w) { return w >= 1 ? Mathf.Min(gunCap, gunBase + gunStep * (w - 1)) : 0f; }
        public static float gunHealth = 1.3f;
        public static float RunnerShare(int w) { return w >= 3 ? Mathf.Min(0.42f, 0.06f + w * 0.018f) : 0f; }
        public static float BruteShare(int w) { return w >= 4 ? Mathf.Min(0.07f, 0.008f + w * 0.0045f) : 0f; }
        public int SleeperGoal { get { return web ? SleepersWeb : SleepersDesktop; } }
        // The streets fill up again to the goal and 25 more a wave, up to wave sleeperWaves (RUNS_MUST_END hole 1).
        public static int sleeperWaves = 8;
        int SleepersNow { get { return cityGoal + Mathf.Min(wave, sleeperWaves) * 25; } }
        // sleepFree 1: past wave sleeperWaves, sleepers over that wave's goal do not count against the live cap, so the
        // city's sleepers (and stragglers dozing) never take a wave's room or hold its last bodies back for ever.
        // Earlier waves are left exactly as they were (dozed stragglers can pass the goal there too).
        public static int sleepFree = 1;
        int SpareSleepers { get { return sleepFree > 0 && wave > sleeperWaves ? Mathf.Max(0, horde.dormant - (cityGoal + sleeperWaves * 25)) : 0; } }
        // cullDozers 1: past wave sleeperWaves, with the sleepers at their goal, a straggler that would doze off out of
        // everyone's sight is taken off the map instead (ZombieHorde), so the bodies on the map stay bounded.
        public static int cullDozers = 1;
        public bool CullDozers { get { return cullDozers > 0 && wave > sleeperWaves && horde.dormant >= SleepersNow; } }

        // The wave clock: the next horn sounds at most waveClockMax seconds after the last one, cleared or not; what
        // has not come in yet joins the next wave. Shown as a countdown from clockWarn seconds. A wave won late gets a
        // break of at least clockBreakMin. 0: no clock. (RUNS_MUST_END 6.4, item 2: stalling gains nothing.)
        public static float waveClockMax = 360f, clockWarn = 60f, clockBreakMin = 10f;
        public float ClockLeft { get { return waveClockMax > 0 && waveActive ? waveClockMax - WaveAge : float.MaxValue; } }

        // Twists come from the wave's own dice; the bench can turn them off or use one fixed order for every seed.
        Twist PickTwist(int w, System.Random r)
        {
            if (w < 3 || Bench.On || Bench.TwistMode == "off") return Twist.None;
            if (Bench.TwistMode == "fixed") r = new System.Random(Rng.Mix(20261128, Rng.TwistStream, w));
            if (w == 3) return r.Value() < 0.5f ? Twist.Runners : Twist.None;
            if (r.Value() < 0.25f) return Twist.None;
            var deck = new List<Twist> { Twist.Runners, Twist.Bloaters, Twist.Screamers, Twist.Fog, Twist.Encircle };
            if (w >= 4) { deck.Add(Twist.Brutes); deck.Add(Twist.Night); }
            if (w >= 5) { deck.Add(Twist.Rising); deck.Add(Twist.Tide); }
            deck.Remove(lastTwist);
            return deck[r.Range(0, deck.Count)];
        }

        // ---- planning ---------------------------------------------------------------------------

        static string SideOf(Vector3 to)
        {
            if (to.z > Mathf.Abs(to.x) * 0.9f) return L.N("NORTH");
            if (to.z < -Mathf.Abs(to.x) * 0.9f) return L.N("SOUTH");
            return to.x > 0 ? L.N("EAST") : L.N("WEST");
        }

        void PlanWave()
        {
            int next = wave + 1;
            var r = Rng.For(Rng.DirectorStream, next);
            nextTwist = PickTwist(next, r);
            pushes.Clear();
            gates.Clear();
            // Roads just beyond sight, by the side they are on. More sides open as the waves go on.
            // The sides are kept in the order they are first met, in a list of their own: a dictionary's own order is
            // nobody's promise.
            var bySide = new Dictionary<string, List<int>>();
            var sides = new List<string>();
            for (int y = 2; y < MapGrid.N - 2; y++)
            for (int x = 2; x < MapGrid.N - 2; x++)
            {
                int c = y * MapGrid.N + x;
                if (grid.ground[c] != MapGrid.Road || grid.solid[c] != MapGrid.Open) continue;
                Vector3 to = MapGrid.Center(x, y) - hq.pos;
                float d = to.magnitude;
                if (d < 125f || d > 165f) continue;
                string s = SideOf(to);
                bool open = s == "NORTH" || (s == "EAST" && next >= 2) || (s == "WEST" && next >= 3) || (s == "SOUTH" && next >= southFrom) || nextTwist == Twist.Encircle;
                if (!open) continue;
                if (!bySide.TryGetValue(s, out var list)) { bySide[s] = list = new List<int>(); sides.Add(s); }
                list.Add(c);
            }
            if (bySide.Count == 0) { bySide["NORTH"] = new List<int>(city.spawnNorth); sides.Add("NORTH"); }
            int n = nextTwist == Twist.Encircle ? sides.Count : nextTwist == Twist.Tide ? Mathf.Min(2, sides.Count) : PushesAt(next);
            int total = WaveSizeOf(next);
            if (nextTwist == Twist.Runners) total = Mathf.RoundToInt(total * 0.8f);
            if (nextTwist == Twist.Tide) total = Mathf.RoundToInt(total * 1.5f);
            if (nextTwist == Twist.Encircle) total = Mathf.RoundToInt(total * 1.1f);
            int asked = total;
            total = Mathf.Min(total, Mathf.RoundToInt(bodyCap * waveScale));
            nextWeight = Mathf.Max(1f, asked / (float)Mathf.Max(1, total));
            float[] weight = new float[n];
            float sum = 0;
            for (int i = 0; i < n; i++) { weight[i] = (i == 0 && n > 1 ? 0.6f : 1f) * r.Range(0.75f, 1.25f) + (i == n - 1 ? 0.3f : 0f); sum += weight[i]; }
            float t = 0;
            for (int i = 0; i < n; i++)
            {
                string side = sides[i % sides.Count];
                if (i < sides.Count && nextTwist != Twist.Encircle) { int j = r.Range(i, sides.Count); (sides[i], sides[j]) = (sides[j], sides[i]); side = sides[i]; }
                var cand = bySide[side];
                int pick = cand[r.Range(0, cand.Count)];
                var p = new Push { side = side, at = MapGrid.Center(pick) };
                foreach (int c in cand)
                    if (Mathf.Abs(c % MapGrid.N - pick % MapGrid.N) + Mathf.Abs(c / MapGrid.N - pick / MapGrid.N) < 6) p.cells.Add(c);
                p.count = p.left = Mathf.Max(10, Mathf.RoundToInt(total * weight[i] / sum));
                p.start = t;
                p.pace = r.Range(2.1f, 2.4f);
                // A push pours in over a short window so it arrives as a block.
                p.rate = p.count / Mathf.Clamp(6f + p.count / 110f, 6f, 26f);
                if (nextTwist == Twist.Tide) p.rate *= 0.6f;
                // From pairFrom on, pushes leave two at a time: the second of a pair a few seconds after the first.
                t += nextTwist == Twist.Encircle || nextTwist == Twist.Tide ? r.Range(0f, 3f)
                    : next >= pairFrom ? (i % 2 == 0 ? r.Range(0f, 4f) : r.Range(20f, 28f)) : r.Range(14f, 22f);
                pushes.Add(p);
                gates.Add(p.at);
            }
            var plan = new System.Text.StringBuilder("plan w" + next + " twist=" + nextTwist + " pushes=");
            foreach (var p in pushes) plan.Append(p.side).Append(':').Append(p.count).Append('@').Append(Mathf.RoundToInt(p.start)).Append('(').Append(MapGrid.CX(p.at.x)).Append(',').Append(MapGrid.CY(p.at.z)).Append(") ");
            planLog.Add(plan.ToString().TrimEnd());
            nextNote = next == 3 ? L.N("Mooners next wave: heavy lasers from 26 m. Snipers pick them off.")
                : next == 4 ? L.N("Whale mechs next wave: they lead the pushes and break walls.")
                : next == pairFrom && next == southFrom ? L.N("Next wave: pushes two at a time, and the south opens.")
                : next == pairFrom ? L.N("Next wave: pushes come two at a time.")
                : next == southFrom ? L.N("Next wave: the south opens.")
                : "";
        }

        // What is new in the next wave, told when the last one ends; and the tip that names the answer to it.
        public string nextNote = "";
        void TellNext()
        {
            if (nextNote.Length == 0) return;
            hud.Toast(L.T(nextNote));
            int next = wave + 1;
            if (next == 3) hud.Tip("spitters", L.T("Mooners stand off at 26 m and fire heavy beams at men, MG nests and helicopters. Snipers pick them out first; walls and roofs take part of the fire."));
            else if (next == 4) hud.Tip("breakers", L.T("Whale mechs now lead each push and break sandbags in a few blows. Grenadiers and snipers kill them on the way in; barriers (Armory) hold them; a second wall buys time."));
            else if (next == pairFrom) hud.Tip("pairs", L.T("From now on pushes leave two at a time, from different sides. Split the army, or wall one side heavily and hold the other."));
        }

        void BeginWave()
        {
            wave++;
            if (pushes.Count == 0) { wave--; PlanWave(); wave++; }
            twist = nextTwist;
            waveWeight = nextWeight;
            lastTwist = twist;
            waveActive = true;
            waveClock = 0;
            waveLostAt = lost; waveWorksAt = botWorksLost; waveSitesAt = botSitesLost;
            if (ledger.current != null) ledger.current.waveStart = elapsed;
            toSpawn = 0;
            float bruteShare = twist == Twist.Brutes ? 0.09f : Mathf.Min(0.12f, BruteShare(wave) * Mathf.Sqrt(waveWeight));
            foreach (var p in pushes) { toSpawn += p.count; p.told = p.start < 1f; p.brutes = Mathf.RoundToInt(p.count * bruteShare); }
            sinceSpawn = 0;
            waveTotal = toSpawn;
            ScoreHorn();
            sfx.Ui(sfx.horn, 0.7f);
            sfx.Say(twist != Twist.None ? TwistLine[(int)twist] : "incoming", 0f);
            var first = new List<string>();
            foreach (var p in pushes) if (p.start < 1f && !first.Contains(p.side)) first.Add(p.side);
            bool more = pushes.Count > first.Count;
            string from;
            if (first.Count > 0)
            {
                var named = new List<string>();
                foreach (var s in first) named.Add(L.T(s));
                string sides = string.Join(L.T(" and "), named);
                from = more ? L.F("First from the {0}, more to follow.", sides) : L.F("First from the {0}.", sides);
            }
            else from = more ? L.T("Coming, more to follow.") : L.T("Coming.");
            string title = L.F("WAVE {0}", wave) + (twist != Twist.None ? "  ·  " + L.T(TwistName[(int)twist]) : "");
            hud.Banner(title, L.F("{0} hostiles, {1} health each.", toSpawn.ToString("N0", L.Fmt), Mathf.RoundToInt(WaveHealth)) + " " + from + (twist != Twist.None ? "  " + L.T(TwistNote[(int)twist]) : ""), Palette.Danger, 4.5f);
        }

        void EndWave(bool killed)
        {
            float age = WaveAge;
            ScoreWaveWon(killed);
            waveActive = false;
            waveDone = true;
            doneWave = wave;
            breakerUp = false;
            int bonus = WaveBonusAt(wave);
            Earn(bonus, Source.WaveBonus);
            CloseLedger();
            ledger.Open(wave + 1, supply, elapsed);
            OweOffer(true);
            waveTimer = waveClockMax > 0 ? Mathf.Min(BreakTime, Mathf.Max(clockBreakMin, waveClockMax - age)) : BreakTime;
            rush = 1f;
            twist = Twist.None;
            PlanWave();
            sfx.Say("cleared", 0f);
            string next = nextTwist != Twist.None ? "  " + L.F("Next: {0}.", L.T(TwistName[(int)nextTwist])) : "";
            // A wave is called off with some still on their feet: the line counts them, so REPELLED is not read as all clear.
            string left = horde.awake > 10 ? L.P(horde.awake, "{0} straggler still inside the cordon.", "{0} stragglers still inside the cordon.") : L.T("Choose an upgrade.");
            hud.Banner(L.F("WAVE {0} REPELLED", wave), L.F("+{0} supply.", bonus) + " " + left + next, Palette.Good, 3.2f);
            TellNext();
            if (wave >= 1 && rescue == null && Rng.Field.Value() < 0.8f) StartRescue();
        }

        // The wave's main body is gone (or no wave is on): whoever is still awake is a straggler or a stray. They charge
        // the nearest troops instead of the buildings, and doze off again after a while (ZombieHorde.HuntFor).
        public bool breakerUp;
        public Vector3 breakerAt;
        float breakerT;

        public bool Straggling { get { return !waveActive || toSpawn == 0 && horde.awake < waveTotal * 0.2f; } }

        void TickWaves(float dt)
        {
            TickMood(dt);
            TickRisen(dt);
            TickCity(dt);
            if (!waveActive)
            {
                waveTimer -= dt;
                if (waveTimer <= 0) BeginWave();
                return;
            }
            waveClock += dt;
            sinceSpawn += dt;
            if ((breakerT -= dt) <= 0) { breakerT = 0.5f; breakerUp = horde.NearestBrute(hq.pos, out breakerAt); }
            rush = Straggling ? 2.2f : 1f;
            foreach (var p in pushes)
            {
                if (!p.told && waveClock >= p.start - 10f)
                {
                    p.told = true;
                    hud.Toast(p.brutes > 0 ? L.F("Machines from the {0} in 10 seconds, Whales leading", L.T(p.side)) : L.F("Machines from the {0} in 10 seconds", L.T(p.side)));
                    sfx.Ui(sfx.alert, 0.5f);
                    sfx.Say(p.side.ToLowerInvariant(), 4f);
                }
                if (waveClock < p.start || p.left <= 0) continue;
                p.carry = Mathf.Min(p.carry + p.rate * dt, 40f);
                while (p.carry >= 1f && p.left > 0 && horde.count < HordeCap + SpareSleepers)
                {
                    p.carry -= 1f;
                    horde.tagWave = true;
                    bool spawned = SpawnZombie(p);
                    horde.tagWave = false;
                    if (spawned) { p.left--; toSpawn--; sinceSpawn = 0; }
                }
            }
            bool killed = horde.awake <= Mathf.Max(10, waveTotal / 14);
            if (toSpawn == 0 && (killed || sinceSpawn > 120f)) { EndWave(killed); return; }
            if (waveClockMax > 0 && WaveAge >= waveClockMax) Overrun();
        }

        // Waves the clock ended, this run.
        public int overruns;

        // The wave clock has run out with the wave not over: no bonus, no card, none of its once-a-wave points. The
        // bodies still to come join the next wave's pushes, shared by their size, and its horn sounds now.
        void Overrun()
        {
            int carry = 0;
            foreach (var p in pushes) carry += Mathf.Max(0, p.left);
            ScoreRow("clock", WaveAge);
            overruns++;
            runLog.Add("wave " + wave + " out of time t=" + (int)elapsed + "s carry=" + carry + " awake=" + horde.awake + " | score=" + score + " x" + mult);
            waveActive = false;
            waveDone = true;
            doneWave = wave;
            breakerUp = false;
            CloseLedger();
            ledger.Open(wave + 1, supply, elapsed);
            rush = 1f;
            twist = Twist.None;
            PlanWave();
            int total = 0, given = 0;
            foreach (var p in pushes) total += p.count;
            for (int i = 0; i < pushes.Count && carry > 0; i++)
            {
                var p = pushes[i];
                int add = i == pushes.Count - 1 ? carry - given : Mathf.RoundToInt(carry * (p.count / (float)Mathf.Max(1, total)));
                add = Mathf.Clamp(add, 0, carry - given);
                given += add;
                p.count += add;
                p.left += add;
                p.rate = p.count / Mathf.Clamp(6f + p.count / 110f, 6f, 26f);
                if (nextTwist == Twist.Tide) p.rate *= 0.6f;
            }
            hud.Toast(carry > 0 ? L.F("Out of time: {0} more come with the next wave", carry.ToString("N0", L.Fmt)) : L.T("Out of time: the next wave is here"));
            sfx.Say("incoming", 0f);
            BeginWave();
        }

        bool SpawnZombie(Push push)
        {
            Vector3 p = MapGrid.Center(push.cells[Rng.Sim.Range(0, push.cells.Count)]) + new Vector3(Rng.Sim.Range(-0.9f, 0.9f), 0, Rng.Sim.Range(-0.9f, 0.9f));
            float speed = push.pace > 0 ? push.pace + Rng.Sim.Range(-0.12f, 0.12f) : Rng.Sim.Range(2.0f, 2.5f);
            float runners = twist == Twist.Runners ? 0.65f : RunnerShare(wave);
            if (twist == Twist.Tide) runners = 0f;
            if (Rng.Sim.Value() < runners) speed = Rng.Sim.Range(3.6f, 4.6f);
            if (twist == Twist.Tide) speed = Rng.Sim.Range(1.6f, 2.0f);
            float sw = Mathf.Sqrt(waveWeight);
            float health = PlainHealth(wave) * sw * Endless(wave), body = 1f;
            // Brute: huge, soaks fire and tears through barricades. They lead the push at its pace, so the wall meets
            // them first: the pack is spread over the first fifth of the pour.
            float lead = bruteLead > 0 ? push.left - 0.8f * push.count : push.left;
            bool pack = push.brutes > 0 && Rng.Sim.Value() < push.brutes / Mathf.Max(1f, lead);
            if (pack)
            {
                push.brutes--;
                health *= 16f;
                speed = push.pace > 0 ? push.pace : 1.7f;
                body = 1.65f;
            }
            int what = ZombieHorde.Plain;
            float roll = Rng.Sim.Value();
            if (body < 1.3f)
            {
                float bloat = twist == Twist.Bloaters ? 0.12f : wave >= 2 ? 0.018f + wave * 0.002f : 0f;
                float scream = twist == Twist.Screamers ? 0.035f : wave >= 3 ? 0.006f + wave * 0.0006f : 0f;
                if (roll < bloat) { what = ZombieHorde.Bloater; health *= 3f; }
                else if (roll > 1f - scream) { what = ZombieHorde.Screamer; health *= 2.5f; }
                else if (wave >= 3 && roll > 0.7f && roll < 0.7f + Mathf.Min(spitCap, SpitShare(wave) * sw)) { what = ZombieHorde.Thrower; health *= 2f; }
                else if (roll > 0.75f && roll < 0.75f + GunShare(wave)) { what = ZombieHorde.Gunner; health *= gunHealth; }
                else if (wave >= 4 && roll > 0.3f && roll < 0.3f + Mathf.Min(0.35f, Mathf.Min(0.16f, 0.03f + wave * 0.01f) * sw)) { what = ZombieHorde.Armoured; health *= 1.6f; }
            }
            if (twist == Twist.Night) speed *= 1.1f;
            return horde.Spawn(p.x, p.z, health, speed, body, what, pack);
        }

        // ---- noise ------------------------------------------------------------------------------

        // Gunfire and blasts carry. Sleeping infected within earshot wake and come.
        public readonly List<Vector4> noise = new List<Vector4>();

        // A blast in the fight: the horde hears it (the simulation's), then it is drawn and sounded (not the
        // simulation's). How far it is heard can be given; a blast is heard further the bigger it is.
        public void Blast(Vector3 p, float radius, float heard = -1f, bool light = false)
        {
            Noise(p, heard >= 0 ? heard : 55f + radius * 9f);
            fx.Explosion(p, radius, light);
        }

        public void Noise(Vector3 p, float radius)
        {
            for (int i = 0; i < noise.Count; i++)
            {
                var n = noise[i];
                if ((n.x - p.x) * (n.x - p.x) + (n.y - p.z) * (n.y - p.z) < 64f) { if (radius > n.z) noise[i] = new Vector4(n.x, n.y, radius, 0); return; }
            }
            if (noise.Count < 32) noise.Add(new Vector4(p.x, p.z, radius, 0));
        }

        // One of your buildings within r: new sleepers are not put down beside your base.
        bool NearBase(Vector3 p, float r)
        {
            foreach (var s in structures)
                if (s.works != null && !s.dead && (s.pos - p).sqrMagnitude < r * r) return true;
            return false;
        }

        // Ground the player is taken to be watching: round the command post and the forward bases, and near his
        // men in the open. It stands in for "on the screen", which no two screens agree on: a body stuck here is
        // left to struggle where it can be seen, and one stuck anywhere else is moved on.
        public bool Watched(float x, float z)
        {
            float dx = x - hq.pos.x, dz = z - hq.pos.z;
            if (dx * dx + dz * dz < 50f * 50f) return true;
            for (int i = 0; i < structures.Count; i++)
            {
                var s = structures[i];
                if (s.type != StructType.Fob || s.dead) continue;
                dx = x - s.pos.x; dz = z - s.pos.z;
                if (dx * dx + dz * dz < 35f * 35f) return true;
            }
            return AnyUnitWithin(x, z, 30f);
        }

        public bool AnyUnitWithin(float x, float z, float r)
        {
            float r2 = r * r;
            for (int i = 0; i < units.Count; i++)
            {
                var u = units[i];
                if (u.dead || u.Sheltered) continue;
                Vector3 p = u.transform.position;
                if ((p.x - x) * (p.x - x) + (p.z - z) * (p.z - z) < r2) return true;
            }
            return false;
        }

        // ---- the city ---------------------------------------------------------------------------

        float cityT;
        int cityGoal;

        // At the start of a run: infected scattered through the streets, buildings with something worth taking,
        // and some with something waiting inside.
        void SeedCity()
        {
            // Drawn from the City stream, straight after the layout, so one seed gives one city to pick over.
            var r = Rng.City;
            cityGoal = SleeperGoal;
            for (int k = 0; k < 400 && horde.dormant < cityGoal; k++) Cluster(55f, 210f, r);
            var loot = new System.Text.StringBuilder("city seed=" + seed + " hash=" + CityHash() + " buildings=" + city.buildings.Count + " sleepers=" + horde.dormant + " loot=");
            foreach (var b in city.buildings)
            {
                if (b.destroyed) continue;
                float d = (b.center - hq.pos).magnitude;
                DoorOf(b, hq.pos, out _);
                b.searched = d < 40f;
                b.search = 0;
                b.loot = Mathf.RoundToInt(r.Range(50f, 130f) * (1f + d / 220f) / 10f) * 10;
                b.infested = d > 60f && r.Value() < 0.35f ? r.Range(5, 15) : 0;
                b.cache = d > 70f && r.Value() < 0.12f;
                loot.Append(b.id).Append(':').Append(b.loot).Append(b.infested > 0 ? "i" + b.infested : "").Append(b.cache ? "c" : "").Append(' ');
            }
            planLog.Add(loot.ToString().TrimEnd());
        }

        // A few sleepers somewhere in the streets, away from your men.
        // Where they stand comes from r when given (the opening scatter), else from the simulation's dice.
        bool Cluster(float near, float far, System.Random r = null)
        {
            var d6 = Rng.Sim;
            int c = r != null ? r.Range(0, MapGrid.N * MapGrid.N) : d6.Range(0, MapGrid.N * MapGrid.N);
            if (grid.solid[c] != MapGrid.Open || grid.ground[c] == MapGrid.Park && (r != null ? r.Value() : d6.Value()) < 0.6f) return false;
            Vector3 p = MapGrid.Center(c);
            float d = (p - hq.pos).magnitude;
            if (d < near || d > far || AnyUnitWithin(p.x, p.z, 45f) || NearBase(p, 45f)) return false;
            int n = r != null ? r.Range(3, 12) : d6.Range(3, 12);
            for (int i = 0; i < n; i++)
            {
                Vector3 q = p + (r != null ? new Vector3(r.Range(-4f, 4f), 0, r.Range(-4f, 4f)) : new Vector3(d6.Range(-4f, 4f), 0, d6.Range(-4f, 4f)));
                if (grid.solid[MapGrid.CY(q.z) * MapGrid.N + MapGrid.CX(q.x)] != MapGrid.Open) continue;
                horde.SpawnSleeper(q.x, q.z, 30f + wave * 5f + wave * wave * 0.4f);
            }
            return true;
        }

        void TickCity(float dt)
        {
            if ((cityT -= dt) > 0) return;
            cityT = 0.25f;
            // The streets fill up again between waves.
            if (!waveActive && horde.dormant < SleepersNow && horde.count < HordeCap - 200) Cluster(80f, 220f);
            foreach (var b in city.buildings)
            {
                if (b.destroyed) continue;
                // Whatever was inside comes out at the first man at the door.
                if (b.infested > 0 && b.doorCell >= 0)
                {
                    Vector3 door = MapGrid.Center(b.doorCell);
                    if (AnyUnitWithin(door.x, door.z, 9f))
                    {
                        for (int i = 0; i < b.infested; i++)
                            horde.Spawn(door.x + Rng.Sim.Range(-1.5f, 1.5f), door.z + Rng.Sim.Range(-1.5f, 1.5f), 30f + wave * 5f, Rng.Sim.Range(3.2f, 4.2f));
                        b.infested = 0;
                        hud.Toast(L.T("Machines inside! They are coming out"));
                        sfx.Say("inside", 6f);
                        Raise(door, L.T("MACHINES"));
                        sfx.Scream(door);
                    }
                }
                if (b.garrison.Count == 0 || b.searched) continue;
                int inside = 0;
                foreach (var u in b.garrison) if (u.Sheltered) inside++;
                if (inside == 0) continue;
                b.search += 0.25f * (0.5f + 0.15f * Mathf.Min(inside, 6)) / 16f;
                if (b.search < 1f) continue;
                b.searched = true;
                ScoreFieldWork(scSearch);
                Earn(b.loot, Source.Loot);
                sfx.Ui(sfx.buy, 0.7f, 1.1f);
                if (b.cache)
                {
                    OweOffer(false);
                    hud.Toast(L.F("Searched: +{0} supply and a weapons cache. Pick an upgrade", b.loot));
                    sfx.Say("cache", 3f);
                }
                else { hud.Toast(L.F("Searched: +{0} supply", b.loot)); sfx.Say("searched", 5f); }
            }
            TickRescue(0.25f);
        }

        // ---- survivors --------------------------------------------------------------------------

        public class Rescue { public Building house; public float life; public int people; public float flare; }
        public Rescue rescue;

        void StartRescue()
        {
            Building best = null;
            for (int k = 0; k < 40 && best == null; k++)
            {
                var b = city.buildings[Rng.Field.Range(0, city.buildings.Count)];
                float d = (b.center - hq.pos).magnitude;
                if (b.destroyed || b.Charged || b.garrison.Count > 0 || b.doorCell < 0 || d < 55f || d > 125f) continue;
                best = b;
            }
            if (best == null) return;
            rescue = new Rescue { house = best, life = 100f, people = Rng.Field.Range(3, 6) };
            best.infested = 0;
            Vector3 door = MapGrid.Center(best.doorCell);
            for (int k = 0; k < 6; k++) Cluster(0f, 1e4f);
            for (int i = 0; i < 18; i++)
            {
                Vector3 q = door + new Vector3(Rng.Sim.Range(-14f, 14f), 0, Rng.Sim.Range(-14f, 14f));
                if ((q - door).magnitude > 6f && grid.solid[MapGrid.CY(q.z) * MapGrid.N + MapGrid.CX(q.x)] == MapGrid.Open) horde.SpawnSleeper(q.x, q.z, 30f + wave * 5f);
            }
            hud.Toast(L.T("Survivors signalling from a building. Send men in to bring them back"));
            sfx.Ui(sfx.alert, 0.5f);
            sfx.Say("survivors", 0f);
        }

        void TickRescue(float dt)
        {
            if (rescue == null) return;
            var b = rescue.house;
            rescue.life -= dt;
            Vector3 roof = b.center + Vector3.up * (b.height + 0.5f);
            if ((rescue.flare -= dt) <= 0)
            {
                rescue.flare = 0.5f;
                fx.Smoke(roof + Vector3.up * 2f, Random.Range(2.5f, 3.5f), 4f);
                fx.Glow(roof + Vector3.up * 1.5f, new Color(1f, 0.25f, 0.15f), 60f, 26f, 0.6f);
            }
            int inside = 0;
            foreach (var u in b.garrison) if (u.Sheltered) inside++;
            if (inside > 0)
            {
                Vector3 door = MapGrid.Center(b.doorCell);
                int joined = 0;
                for (int i = 0; i < rescue.people; i++)
                {
                    if (Population + 1 > PopCap) break;
                    var u = SpawnUnit(UnitType.Rifle, door + new Vector3(Rng.Sim.Range(-1.5f, 1.5f), 0, Rng.Sim.Range(-1.5f, 1.5f)));
                    u.MoveTo(ArrivalPoint() + new Vector3(Rng.Sim.Range(-4f, 4f), 0, Rng.Sim.Range(2f, 6f)));
                    joined++;
                }
                int paid = (rescue.people - joined) * 60;
                ScoreFieldWork(scSurvivor * rescue.people);
                Earn(paid, Source.Survivors);
                hud.Toast(joined > 0 ? (paid > 0 ? L.P(joined, "{0} survivor joins your force, the rest bring +{1} supply", "{0} survivors join your force, the rest bring +{1} supply", paid) : L.P(joined, "{0} survivor joins your force", "{0} survivors join your force")) : L.F("Survivors rescued: +{0} supply", paid));
                sfx.Say("saved", 0f);
                rescue = null;
                return;
            }
            if (rescue.life <= 0 || b.destroyed)
            {
                hud.Toast(L.T("The survivors were overrun"));
                sfx.Say("lost", 0f);
                rescue = null;
            }
        }

        // ---- the fallen -------------------------------------------------------------------------

        readonly List<Vector4> risen = new List<Vector4>();

        void Fallen(Unit u)
        {
            if (!u.Infantry || u.Sheltered) return;
            if (twist != Twist.Rising && !(wave >= 6 && Rng.Sim.Value() < 0.2f)) return;
            Vector3 p = u.transform.position;
            risen.Add(new Vector4(p.x, p.z, 4f, 0));
        }

        void TickRisen(float dt)
        {
            for (int i = risen.Count - 1; i >= 0; i--)
            {
                var r = risen[i];
                r.z -= dt;
                if (r.z > 0) { risen[i] = r; continue; }
                risen.RemoveAt(i);
                horde.Spawn(r.x, r.y, (30f + wave * 5f) * 2f, Rng.Sim.Range(3.4f, 4.2f));
                hud.Toast(L.T("A fallen soldier was rebuilt as a machine"));
                Raise(new Vector3(r.x, 0, r.y), L.T("REBUILT"));
            }
        }

        // ---- fog and night ----------------------------------------------------------------------

        float dark, mist;
        bool moodSaved;
        // How much of the fog is drawn: 1 normally, less while the AC-130 looks down through it from high up.
        public float fogScale = 1f;
        float fogApplied = 1f;
        float fogWas, sunWas, skyExpWas;
        Color skyWas, equatorWas, groundWas, fogColWas;
        Light sunLight;

        // Right now, between steps too (the gunner leaving after the run has ended).
        public void ApplyMood() { TickMood(0f); }

        void TickMood(float dt)
        {
            // The clear-day values are taken before anything here has changed them.
            if (!moodSaved)
            {
                moodSaved = true;
                fogWas = RenderSettings.fogDensity;
                fogColWas = RenderSettings.fogColor;
                skyWas = RenderSettings.ambientSkyColor;
                equatorWas = RenderSettings.ambientEquatorColor;
                groundWas = RenderSettings.ambientGroundColor;
                sunLight = RenderSettings.sun;
                sunWas = sunLight != null ? sunLight.intensity : 1f;
                skyExpWas = RenderSettings.skybox != null && RenderSettings.skybox.HasProperty("_Exposure") ? RenderSettings.skybox.GetFloat("_Exposure") : 1f;
            }
            float wantDark = twist == Twist.Night ? 1f : 0f, wantMist = twist == Twist.Fog ? 1f : 0f;
            if (Mathf.Approximately(dark, wantDark) && Mathf.Approximately(mist, wantMist) && fogScale == fogApplied) return;
            fogApplied = fogScale;
            dark = Mathf.MoveTowards(dark, wantDark, dt / 5f);
            mist = Mathf.MoveTowards(mist, wantMist, dt / 5f);
            float light = Mathf.Lerp(1f, 0.32f, dark);
            RenderSettings.ambientSkyColor = skyWas * Mathf.Lerp(1f, 0.38f, dark);
            RenderSettings.ambientEquatorColor = equatorWas * Mathf.Lerp(1f, 0.32f, dark);
            RenderSettings.ambientGroundColor = groundWas * Mathf.Lerp(1f, 0.3f, dark);
            Shader.SetGlobalColor("_HordeSky", RenderSettings.ambientSkyColor);
            Shader.SetGlobalColor("_HordeEquator", RenderSettings.ambientEquatorColor);
            Shader.SetGlobalColor("_HordeGround", RenderSettings.ambientGroundColor);
            if (sunLight != null) { sunLight.intensity = sunWas * light; sunLight.color = Color.Lerp(new Color(1f, 0.94f, 0.87f), new Color(0.62f, 0.72f, 1f), dark); }
            if (RenderSettings.skybox != null && RenderSettings.skybox.HasProperty("_Exposure")) RenderSettings.skybox.SetFloat("_Exposure", skyExpWas * Mathf.Lerp(1f, 0.18f, dark));
            RenderSettings.fogColor = Color.Lerp(Color.Lerp(fogColWas, new Color(0.08f, 0.09f, 0.12f), dark), new Color(0.6f, 0.6f, 0.6f), mist * (1f - dark));
            RenderSettings.fogDensity = fogWas * (1f + 3.2f * mist + 1.2f * dark) * fogScale;
            cam.backgroundColor = RenderSettings.fogColor;
            sight = 1f - 0.25f * mist - 0.18f * dark;
        }
    }
}
