using System.Collections.Generic;
using System.Text;
using UnityEngine;

namespace Horde
{
    // The score (Docs/RANKED.md 5.1): points for what the player does, not only for how long he lasts. Counted in the
    // tick, in whole numbers, and part of the state hash, so a replay counts every point again. Points are never taken
    // away; the multiplier is what losses cost.
    //
    // What cannot be farmed, and why:
    //   - Only the wave's own bodies score (kills, multikills, brutes, the meter). Sleepers, strays, the infested, the
    //     risen and a straggler once it has dozed off score nothing: the city refills sleepers in every break, so they
    //     would pay for time.
    //   - Everything else is once a wave (cleared, clean, sealed, untouched, fast, arsenal, early call), or finite on
    //     the map (buildings searched, survivors), or capped a wave (crates: scCrateWave).
    //   - Nothing pays for time passing. The meter drains while a wave runs, so holding a wave open costs; the wave
    //     clock (Game.Director) ends a stalled wave, and a wave the clock ends pays none of its once-a-wave points.
    //   - Stragglers kept alive on purpose: still the same fixed bodies, they doze (and stop counting) after 25 s with
    //     nobody to bite, and the wave ends without them 120 s after its last spawn.
    //   - Losing on purpose: every loss only drains the meter; nothing is reset to the player's gain.
    //   - Pause, the draft and the tech tree hold the simulation still: no tick, no points, no drain.
    public partial class Game
    {
        // ---- every number of the score, for the bench (-tune lines like Game.scBrute=30) ----------------------
        // A kill of the wave's, by kind, times the multiplier.
        public static int scPlain = 1, scRunner = 2, scArmoured = 3, scSpitter = 5, scGunner = 3, scBloater = 5, scScreamer = 8, scBrute = 25;
        // Once a wave, times the wave's number: cleared; no men lost; no wall, gun or building lost though they were
        // bitten; the post not touched; cleared fast (up to scFast); each kind of weapon past the first scArsenalFree
        // that made scArsenalKills kills in it, or scArsenalShare percent of the wave's bodies once that is more (so a
        // kind has to be used, not only owned, as the waves grow).
        public static int scWave = 300, scClean = 150, scSealed = 150, scUntouched = 100, scFast = 200, scArsenal = 100, scArsenalKills = 25, scArsenalShare = 2, scArsenalFree = 3;
        // A multikill: scMultiMin or more of the wave's bodies by one shell, blast, bomb run or charge, scMulti a body.
        public static int scMultiMin = 10, scMulti = 5;
        // A wave called early: scEarly for each second of the break skipped, times the wave called.
        public static int scEarly = 10;
        // Field work: a crate that came down and was fetched in the same wave (at most scCrateWave a wave), a man
        // brought in from the survivors, a building searched, a brute killed before it touched a wall, a door or a
        // soldier (so men with no wall in front of them earn it no easier than a line). scBruteFar: also only that many
        // metres or more out from the post or a forward base; 0 is off (on the bench a radius cut the skilled and the
        // passive policy alike, so it does not tell them apart).
        public static int scCrate = 150, scCrateWave = 2, scSurvivor = 100, scSearch = 100, scBruteStop = 75;
        public static float scBruteFar = 0f;
        // The fast clear's par: the full scFast at parFloor (the last push poured in, plus scParWalk seconds to walk to
        // the wall), nothing at par (the floor plus scParKill seconds for every thousand bodies).
        public static float scParWalk = 40f, scParKill = 30f;
        // The multiplier: x1 to x scMultMax, a step for every scStep of meter.
        // Tuned on the bench (BALANCE_HARD "Every run ends"): the drain alone takes a step off in 200 s of wave; a
        // building searched, a crate, survivors brought in or a sealed wave put one on.
        public static int scMultMax = 5, scStep = 6000;
        // What fills the meter: a kill of the wave's, a multikill, a brute stopped short, a second of break skipped,
        // field work, a clean wave, a sealed wave.
        public static int scFillKill = 2, scFillMulti = 3000, scFillBrute = 100, scFillEarly = 60, scFillField = 6000, scFillClean = 3000, scFillSealed = 6000;
        // What drains it: every tick of a wave, a man lost, a wall or gun lost, a building lost. A hit on the post drops
        // a whole step, at most once every scPostGap seconds.
        public static int scDrain = 1, scLossMan = 1350, scLossWall = 900, scLossSite = 3600;
        public static float scPostGap = 10f;

        // Who killed it: a unit's kind (SrcUnit + UnitType), a gun of the base, a call, a barrel, a charge. Kept on
        // each body as it is hurt (ZombieHorde.src, lastSrc), for the arsenal and the end screen.
        public const int SrcNone = 0, SrcUnit = 1, SrcNest = 11, SrcMortar = 12, SrcBase = 13, SrcStrike = 14, SrcGunship = 15, SrcSpectre = 16,
            SrcBarrel = 17, SrcCharge = 18, SrcWire = 19, SrcOther = 20, SrcCount = 21;
        // Kinds that count as weapons for the arsenal: the units, the guns, the calls, barrels and charges.
        static bool Weapon(int src) { return src >= SrcUnit && src <= SrcCharge; }
        public static readonly string[] SrcName = { "-", "rifle", "assault", "breacher", "gunner", "sniper", "grenadier", "flamer", "medic", "truck", "heli",
            "nest", "mortar", "post gun", "airstrike", "gunship", "ac-130", "barrel", "charge", "wire", "other" };

        public enum Part { Kills, Waves, Multi, Brutes, Clean, Sealed, Untouched, Fast, Arsenal, Early, Field, Count }
        public static readonly string[] PartName = { L.N("KILLS"), L.N("WAVES CLEARED"), L.N("MULTIKILLS"), L.N("BRUTES STOPPED"), L.N("CLEAN WAVES"), L.N("SEALED WAVES"), L.N("POST UNTOUCHED"), L.N("FAST CLEARS"), L.N("ARSENAL"), L.N("EARLY CALLS"), L.N("FIELD WORK") };
        static readonly string[] PartTag = { "kills", "waves", "multi", "brutes", "clean", "sealed", "untouched", "fast", "arsenal", "early", "field" };

        int score;
        public readonly int[] scoreBy = new int[(int)Part.Count];
        // x1 to x5, and the meter towards the next step (0 to scStep).
        public int mult = 1, meter;
        // The wave's bodies killed this run (multikills count these), and this wave by who did it.
        int waveKills;
        readonly int[] kindKills = new int[SrcCount];
        // This wave: works bitten, the post hit, the tick of the last step the post cost, crates that scored, walls,
        // guns and buildings lost (barrels going up are not lost).
        bool worksBitten, postHurt;
        int postDropTick = -100000, cratesWave, worksLostWave;
        // The tick this wave's horn sounded (the wave clock and the fast clear count from it), and its par.
        int hornTick;
        float par, parFloor;
        // The score at the start of the wave and each part's, for the bench's rows.
        int scoreAtWave;
        readonly int[] partAtWave = new int[(int)Part.Count];
        // One line a wave for the bench: wave, how it ended, the score, the multiplier and what each part gave.
        public readonly List<string> scoreRows = new List<string>();

        public int Score() { return score; }
        public float MeterFill { get { return mult >= scMultMax ? 1f : Mathf.Clamp01(meter / (float)Mathf.Max(1, scStep)); } }

        void ResetScore()
        {
            score = waveKills = meter = cratesWave = scoreAtWave = worksLostWave = overruns = doneWave = 0;
            mult = 1;
            System.Array.Clear(scoreBy, 0, scoreBy.Length);
            System.Array.Clear(partAtWave, 0, partAtWave.Length);
            System.Array.Clear(kindKills, 0, kindKills.Length);
            worksBitten = postHurt = false;
            postDropTick = -100000;
            hornTick = 0;
            par = parFloor = 0;
            scoreRows.Clear();
        }

        void HashScore(ref Fnv f)
        {
            f.Add(score); f.Add(mult); f.Add(meter); f.Add(waveKills); f.Add(worksBitten); f.Add(postHurt); f.Add(postDropTick); f.Add(cratesWave);
            f.Add(hornTick); f.Add(par); f.Add(parFloor); f.Add(overruns);
            for (int i = 0; i < scoreBy.Length; i++) f.Add(scoreBy[i]);
            for (int i = 0; i < kindKills.Length; i++) f.Add(kindKills[i]);
        }

        // Points, and where they came from. Shown where they were earned only for the big events (Pop).
        void Gain(Part p, int pts)
        {
            if (pts <= 0 || state == GameState.Ended) return;
            score += pts;
            scoreBy[(int)p] += pts;
        }

        // "+N" over the place, for the big events only. Only drawn: nothing in the fight reads it.
        void Pop(Vector3 at, int pts, string what)
        {
            if (Bench.Running || mode == Mode.Replay || pts <= 0) return;
            hud.Pop(at, "+" + pts, what);
        }

        void Fill(int n)
        {
            if (n <= 0 || state == GameState.Ended) return;
            int was = mult;
            meter += n;
            while (meter >= scStep && mult < scMultMax) { meter -= scStep; mult++; }
            if (mult >= scMultMax && meter > scStep) meter = scStep;
            if (mult != was) Stepped(true);
        }

        void Drain(int n)
        {
            if (n <= 0 || state == GameState.Ended) return;
            int was = mult;
            meter -= n;
            while (meter < 0 && mult > 1) { meter += scStep; mult--; }
            if (meter < 0) meter = 0;
            if (mult != was) Stepped(false);
        }

        // A short cue as the multiplier moves; the top bar flashes it (Hud).
        void Stepped(bool up)
        {
            if (Bench.Running || mode == Mode.Replay) return;
            if (up) sfx.Ui(sfx.beep, 0.55f, 0.9f + 0.12f * mult);
            else sfx.Ui(sfx.deny, 0.45f, 0.75f);
            hud.MultChanged(up);
        }

        static int KillWorth(int sort, bool runner)
        {
            switch (sort)
            {
                case ZombieHorde.Brute: return scBrute;
                case ZombieHorde.Bloater: return scBloater;
                case ZombieHorde.Screamer: return scScreamer;
                case ZombieHorde.Armoured: return scArmoured;
                case ZombieHorde.Thrower: return scSpitter;
                case ZombieHorde.Gunner: return scGunner;
                default: return runner ? scRunner : scPlain;
            }
        }

        // A counted kill (ZombieHorde.Kill). Only the wave's own bodies score.
        void ScoreKill(float x, float z, int sort, bool runner, int src, bool touched)
        {
            waveKills++;
            if (src >= 0 && src < SrcCount) kindKills[src]++;
            Gain(Part.Kills, KillWorth(sort, runner) * mult);
            Fill(scFillKill);
            if (sort != ZombieHorde.Brute || touched || scBruteFar > 0 && (NearestBase(new Vector3(x, 0, z)) - new Vector3(x, 0, z)).sqrMagnitude < scBruteFar * scBruteFar) return;
            Gain(Part.Brutes, scBruteStop);
            Fill(scFillBrute);
            Pop(new Vector3(x, 2.5f, z), scBruteStop, L.T("BRUTE DOWN"));
        }

        // For an area blast: the wave's kills before it, then after it, Multi with the first.
        public int KillMark { get { return waveKills; } }

        public void Multi(int mark, Vector3 at) { MultiN(waveKills - mark, at); }

        void MultiN(int n, Vector3 at)
        {
            if (n < scMultiMin) return;
            int pts = scMulti * n;
            Gain(Part.Multi, pts);
            Fill(scFillMulti);
            Pop(at + Vector3.up * 3f, pts, L.F("{0} IN ONE", n));
            // A big one (an airstrike through a column, a mortar into a crowd) is called out and felt.
            if (n >= 20 && !Bench.Running && mode != Mode.Replay) hud.Callout(L.F("{0} IN ONE", n), "+" + pts.ToString("N0", L.Fmt), Palette.Accent, 20, Mathf.Min(0.9f, 0.3f + n * 0.01f));
        }

        // The post took a hit: no "untouched" this wave, and a whole step off the multiplier (once in scPostGap).
        void ScorePostHit()
        {
            if (state != GameState.Playing) return;
            postHurt = true;
            if (Tick - postDropTick < Mathf.RoundToInt(scPostGap / TickDt)) return;
            postDropTick = Tick;
            if (mult > 1) { mult--; Stepped(false); }
            else meter = 0;
        }

        // A wall, gun or building its own side takes away while a wave has it hurt counts as lost, as if the horde had
        // taken it: removing or selling a piece about to fall saves neither the sealed wave nor the meter. A building
        // still going up counts as hurt while it is being bitten.
        void Abandoned(Structure s)
        {
            if (!waveActive || s == hq || s.type == StructType.Barrel) return;
            bool hurt = s.works != null && !s.works.Done ? s.works.hitT > 0 : s.hp < s.maxHp;
            if (!hurt) return;
            worksLostWave++;
            Drain(s.works != null ? scLossSite : scLossWall);
        }

        // The meter fills from field work only while a wave is on, as it drains only then: a search or a rescue in a
        // break scores its points but does not buy a step for nothing.
        void ScoreFieldWork(int pts)
        {
            Gain(Part.Field, pts);
            if (waveActive) Fill(scFillField);
        }

        void ScoreEarly(int seconds, int calledWave)
        {
            Gain(Part.Early, scEarly * seconds * calledWave);
            Fill(scFillEarly * seconds);
        }

        // The horn: the clock and the counts of the wave start; its par from its pushes.
        void ScoreHorn()
        {
            hornTick = Tick;
            worksBitten = postHurt = false;
            cratesWave = worksLostWave = 0;
            System.Array.Clear(kindKills, 0, kindKills.Length);
            float last = 0, pace = 2.25f;
            foreach (var p in pushes)
            {
                float end = p.start + p.count / Mathf.Max(0.01f, p.rate);
                if (end > last) { last = end; pace = p.pace; }
            }
            parFloor = last + scParWalk * 2.25f / Mathf.Max(1f, pace);
            par = parFloor + scParKill * waveTotal / 1000f;
        }

        public float WaveAge { get { return waveActive ? (Tick - hornTick) * TickDt : 0f; } }

        // A wave won: its once-a-wave points. killed: it ended because its bodies were killed, not on the 120 s timeout.
        void ScoreWaveWon(bool killed)
        {
            int w = Mathf.Max(1, wave);
            Gain(Part.Waves, scWave * w);
            if (lost == waveLostAt) { Gain(Part.Clean, scClean * w); Fill(scFillClean); Pop(hq.pos + Vector3.up * 8f, scClean * w, L.T("CLEAN WAVE")); }
            if (worksBitten && worksLostWave == 0) { Gain(Part.Sealed, scSealed * w); Fill(scFillSealed); }
            if (!postHurt) Gain(Part.Untouched, scUntouched * w);
            float took = WaveAge;
            if (killed && took < par && par > parFloor)
                Gain(Part.Fast, Mathf.RoundToInt(scFast * w * Mathf.Clamp01((par - took) / (par - parFloor))));
            int kinds = ArsenalKinds();
            if (kinds > scArsenalFree) Gain(Part.Arsenal, scArsenal * w * (kinds - scArsenalFree));
            ScoreRow(killed ? "won" : "timeout", took);
        }

        // The kinds of weapon that did enough of this wave's killing to count for the arsenal.
        int ArsenalKinds()
        {
            int need = Mathf.Max(scArsenalKills, waveTotal * scArsenalShare / 100), kinds = 0;
            for (int k = 0; k < SrcCount; k++) if (Weapon(k) && kindKills[k] >= need) kinds++;
            return kinds;
        }

        // The bench's line for the wave just over (or the one the run ended in).
        void ScoreRow(string how, float took)
        {
            var sb = new StringBuilder();
            sb.Append(wave).Append(',').Append(how).Append(',').Append(score).Append(',').Append(score - scoreAtWave).Append(',').Append(mult).Append(',').Append(meter)
              .Append(',').Append(Mathf.RoundToInt(took)).Append(',').Append(Mathf.RoundToInt(parFloor)).Append(',').Append(Mathf.RoundToInt(par));
            for (int i = 0; i < scoreBy.Length; i++) { sb.Append(',').Append(scoreBy[i] - partAtWave[i]); partAtWave[i] = scoreBy[i]; }
            sb.Append(',').Append(ArsenalKinds()).Append(',');
            for (int k = 1; k < SrcCount; k++) if (kindKills[k] > 0) sb.Append(SrcName[k]).Append(':').Append(kindKills[k]).Append(' ');
            scoreRows.Add(sb.ToString().TrimEnd());
            scoreAtWave = score;
        }

        public static string ScoreHeader()
        {
            var sb = new StringBuilder("seed,policy,wave,end,score,wave_score,mult,meter,seconds,par_floor,par");
            foreach (var t in PartTag) sb.Append(',').Append(t);
            return sb.Append(",kinds_25,kills_by_kind").ToString();
        }

        // The run's last row (the wave it fell in), once.
        public void ScoreClose() { if (state == GameState.Ended || waveActive) ScoreRow(state == GameState.Ended ? "fell" : "stopped", WaveAge); }

        // For the end screen: each part that gave anything, in a fixed order, and the total.
        public string ScoreBreakdown()
        {
            var sb = new StringBuilder();
            for (int i = 0; i < scoreBy.Length; i++)
            {
                if (scoreBy[i] <= 0) continue;
                if (sb.Length > 0) sb.Append("     ");
                // Points, said as points: "KILLS 736" read as a count beside HOSTILES DOWN 372.
                sb.Append("<color=#A8A496>").Append(L.T(PartName[i])).Append("</color>  ").Append(L.F("{0} pts", scoreBy[i].ToString("N0", L.Fmt)));
            }
            if (sb.Length > 0) sb.Append("     <color=#A8A496>").Append(L.T("TOTAL")).Append("</color>  <color=#F0AC42>").Append(score.ToString("N0", L.Fmt)).Append("</color>");
            return sb.ToString();
        }

        public string ScoreLog()
        {
            var sb = new StringBuilder("score ").Append(score).Append(" x").Append(mult);
            for (int i = 0; i < scoreBy.Length; i++) sb.Append(' ').Append(PartTag[i]).Append('=').Append(scoreBy[i]);
            return sb.ToString();
        }
    }
}
