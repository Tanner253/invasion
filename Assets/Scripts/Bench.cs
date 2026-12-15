using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace Horde
{
    // Measures what each purchase is worth, outside the Editor:
    //   HORDE.exe -batchmode -nographics -bench out.csv     equal supply of each type against the same rising horde
    //   HORDE.exe -batchmode -nographics -auto out.txt [n]  the autopilot plays n runs
    // Flags for -auto:
    //   -seed S              every run builds the city from seed S (otherwise a fresh seed per run, logged)
    //   -web / -desktop      web limits (live cap 2600, web sleeper goal) are the default; -desktop lifts them
    //   -maxtime S           stop a run after S seconds of game time (default 14400); a run whose wave has not
    //                        changed for -stall seconds ends as a stall
    //   -stall S             the stall rule's seconds (default 2400: the wave clock moves a live run on every 360 s,
    //                        so only a broken run sits that long)
    //   -towave N            stop a run once wave N is cleared
    //   -fps N               frames of 1/N s of game time, from which the game counts out its own ticks as it does in
    //                        live play (a tick every other frame at 60, three a frame at 10); without it, one tick a frame
    //   -twists off|fixed|seeded   no twists, one fixed order for every seed, or from the seed (default)
    //   -plandump [file]     write what decided each run (city loot, twists, push sides, drafts); default out.txt.plan
    //   -hash file           write "tick hash" every 30 ticks and at the end of each run: the game's state hash
    //                        (Game.Hash), for checking that the same seed and policy give the same run twice
    //                        (with -bench: through every trial)
    //   -hashevery N         with -hash: a line every N ticks instead of every 30, to close in on a difference
    //   -hashparts           with -hash: also each subsystem's own hash on the line (clock, dice, horde, units,
    //                        works, waves, shots, city), to see where two runs first part
    //   -curve [file]        print the wave table (sizes, health, pay) with no simulation, then quit if nothing else runs
    //   -policy P            how the autopilot plays: build (default: the NEXT order, every building), post (riflemen
    //                        from the Command Post and depots only, no other production), skilled (a careful human's
    //                        wall game, BALANCE_HARD 2.6) or classic (the old squad rules)
    //   -record file         write the run's order log ("tick,op,arg,..." a line, Game.Do) to file (run 2 on: file.2 ...)
    //   -replay file         no autopilot: play that order log back instead (give the same -seed, -policy and limits)
    //   -lockstep file       no autopilot: feed that log through the co-op driver as turns of 3 ticks, each order two
    //                        turns after the turn it was given in, and write the log so shifted to file.shifted, whose
    //                        plain -replay must give the same hashes
    // Every -auto run also writes one ledger row per wave to out.txt.csv, and one score row per wave to out.txt.score
    // (Game.ScoreHeader: how the wave ended, the score, the multiplier, what each part of the score gave).
    // In the Editor, in Play mode: Bench.Launch("-auto C:/path/out.txt 1 -seed 7 -towave 2").
    // The game's tick is fixed (1/30 s), so the result does not depend on how fast the machine renders.
    public class Bench : MonoBehaviour
    {
        public static bool On, Blind, Running;
        // The length of a frame when -fps asks for one (0: every frame is exactly one tick of the game).
        public static float Frame;
        public static bool OneTick { get { return Running && Frame <= 0; } }
        public static string TwistMode = "seeded";

        struct Trial { public string name; public UnitType[] mix; public int budget, seed; public bool hard; public string call; }

        const int Budget = 900;
        int only;
        readonly List<Trial> trials = new List<Trial>();
        Game game;
        string file, planFile;
        int at = -1, runs, spawned, bought, killsAt, killsTrial;
        float t, carry, killTime;
        bool auto, called;
        // -auto options
        static int seedArg, toWave;
        static float maxTime = 14400f, stall = 2400f;
        static bool plandump, desktop, hashParts;
        static string hashFile, recordFile, replayFile, lockFile;
        // -lockstep: each turn's text for CoopTurn, and how many have been fed.
        readonly List<string> turns = new List<string>();
        int fed;
        static int hashEvery = 30;
        readonly System.Text.StringBuilder hashOut = new System.Text.StringBuilder();
        readonly ulong[] parts = new ulong[8];
        // What the hashing itself cost, for the run's last line.
        readonly System.Diagnostics.Stopwatch hashWatch = new System.Diagnostics.Stopwatch();
        int hashCalls;
        int runNo, lastWave;
        float realStart, lastWaveAt;

        static string[] cmd;

        // Settings the city and the limits are built from have to be in place before the first Awake.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Early()
        {
            cmd = System.Environment.GetCommandLineArgs();
            Options(cmd);
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (cmd == null) return;
            Begin(cmd);
        }

        // From the Editor, in Play mode: the same flags as the command line, then the scene is rebuilt with them.
        public static string Launch(string args)
        {
            var a = new List<string> { "editor" };
            a.AddRange(args.Split(new[] { ' ' }, System.StringSplitOptions.RemoveEmptyEntries));
            var arr = a.ToArray();
            foreach (var old in FindObjectsByType<Bench>(FindObjectsSortMode.None)) Destroy(old.gameObject);
            Options(arr);
            if (!Begin(arr)) return "nothing to run";
            UnityEngine.SceneManagement.SceneManager.LoadScene(0);
            return "launched";
        }

        static bool Has(string[] a, string flag) { return System.Array.IndexOf(a, flag) >= 0; }

        static string After(string[] a, string flag)
        {
            int i = System.Array.IndexOf(a, flag);
            return i >= 0 && i + 1 < a.Length && !a[i + 1].StartsWith("-") ? a[i + 1] : null;
        }

        static void Options(string[] a)
        {
            bool bench = Has(a, "-bench") || Has(a, "-auto");
            seedArg = int.TryParse(After(a, "-seed"), out int s) ? s : 0;
            toWave = int.TryParse(After(a, "-towave"), out int w) ? w : 0;
            maxTime = float.TryParse(After(a, "-maxtime"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float mt) ? mt : 14400f;
            stall = float.TryParse(After(a, "-stall"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float st) && st > 0 ? st : 2400f;
            Frame = float.TryParse(After(a, "-fps"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float fps) && fps > 0 ? 1f / fps : 0f;
            TwistMode = After(a, "-twists") ?? "seeded";
            if (TwistMode != "off" && TwistMode != "fixed") TwistMode = "seeded";
            plandump = Has(a, "-plandump");
            hashFile = After(a, "-hash");
            hashParts = Has(a, "-hashparts");
            hashEvery = int.TryParse(After(a, "-hashevery"), out int he) && he > 0 ? he : 30;
            desktop = Has(a, "-desktop");
            recordFile = After(a, "-record");
            replayFile = After(a, "-replay");
            lockFile = After(a, "-lockstep");
            string pol = After(a, "-policy");
            Game.botPlan = pol == "classic" ? BotPlan.Classic : pol == "post" ? BotPlan.Post : pol == "skilled" ? BotPlan.Skilled : BotPlan.Build;
            if (seedArg != 0) Game.nextSeed = seedArg;
            if (!bench) return;
            Running = true;
            Game.web = !desktop;
        }

        static bool Begin(string[] a)
        {
            if (Has(a, "-curve")) Curve(After(a, "-curve") ?? "curve.txt");
            for (int i = 0; i < a.Length - 1; i++)
            {
                if (a[i] != "-bench" && a[i] != "-auto") continue;
                var b = new GameObject("Bench").AddComponent<Bench>();
                DontDestroyOnLoad(b.gameObject);
                b.file = a[i + 1];
                b.auto = a[i] == "-auto";
                b.runs = 1;
                if (b.auto && i + 2 < a.Length && int.TryParse(a[i + 2], out int n)) b.runs = b.only = n;
                if (!b.auto && i + 2 < a.Length && int.TryParse(a[i + 2], out int sd)) b.only = sd;
                b.planFile = After(a, "-plandump") ?? b.file + ".plan";
                // Numbers to try without rebuilding: lines like  Sniper.damage=220  or  Nest.cost=160  or  Game.CostFob=350
                for (int j = 0; j < a.Length - 1; j++)
                {
                    if (a[j] == "-tune") b.Tune(File.ReadAllLines(a[j + 1]));
                    if (a[j] == "-trials") b.names = a[j + 1];
                }
                b.Plan();
                return true;
            }
            if (Has(a, "-curve") && Application.isBatchMode) Application.Quit();
            return false;
        }

        // The current wave table, worked out from the same numbers the game uses, with no simulation.
        static void Curve(string path)
        {
            var sb = new System.Text.StringBuilder("wave,bodies,plain_hp,pool,pool_growth,runner_share,brute_share,kills_per_supply,kill_pay,wave_bonus,rifle_hits_to_kill\n");
            float lastPool = 0;
            float rifle = UnitSpec.Of(UnitType.Rifle).damage;
            var ic = System.Globalization.CultureInfo.InvariantCulture;
            for (int w = 1; w <= 50; w++)
            {
                int asked = Game.WaveSizeAt(w, 1f), bodies = Mathf.Min(asked, Mathf.RoundToInt(Game.bodyCap));
                float hp = Game.PlainHealth(w) * Mathf.Sqrt(asked / (float)bodies) * Game.Endless(w), pool = bodies * hp;
                sb.Append(w).Append(',').Append(bodies).Append(',').Append(hp.ToString("F0", ic)).Append(',').Append(pool.ToString("F0", ic)).Append(',')
                  .Append(lastPool > 0 ? (pool / lastPool).ToString("F3", ic) : "").Append(',').Append(Game.RunnerShare(w).ToString("F3", ic)).Append(',').Append(Game.BruteShare(w).ToString("F3", ic)).Append(',')
                  .Append(Game.KillsPerSupply(w).ToString("F2", ic)).Append(',').Append(Mathf.FloorToInt(bodies / Game.KillsPerSupply(w))).Append(',').Append(Game.WaveBonusAt(w)).Append(',')
                  .Append(Mathf.CeilToInt(hp / rifle)).Append('\n');
                lastPool = pool;
            }
            File.WriteAllText(path, sb.ToString());
            Debug.Log("[Bench] curve written to " + path);
        }

        string names;

        void Tune(string[] lines)
        {
            foreach (var l in lines)
            {
                var p = l.Split('.', '=');
                if (p.Length < 3) continue;
                float v = float.Parse(l.Substring(l.IndexOf('=') + 1), System.Globalization.CultureInfo.InvariantCulture);
                if (p[0] == "Game")
                {
                    var gf = typeof(Game).GetField(p[1]);
                    gf.SetValue(null, gf.FieldType == typeof(int) ? (object)Mathf.RoundToInt(v) : v);
                    continue;
                }
                // Horde.sprintPace=1.09: runners' ground speed against their run cycle (ZombieHorde statics).
                if (p[0] == "Horde")
                {
                    var hf = typeof(ZombieHorde).GetField(p[1]);
                    hf.SetValue(null, v);
                    continue;
                }
                // Sk.N=9: how far out the skilled autopilot's wall stands on that side (N, E, S, W), in cells.
                if (p[0] == "Sk") { Game.SkD["NESW".IndexOf(p[1][0])] = (int)v; continue; }
                if (p[0] == "Nest") { if (p[1] == "cost") Game.CostNest = (int)v; else Game.nestDamage = v; continue; }
                // Mix.Flamer=4: how much of a kind the autopilot's full build wants (0: none).
                if (p[0] == "Mix") { Game.BotMix[(int)System.Enum.Parse(typeof(UnitType), p[1])] = v; continue; }
                // Site.Barracks.cost=175, Site.Depot.time=25, Site.HQ.pace=1.5: a building's price, build time or training pace.
                // Works.Sandbag.hp=340: a fortification's numbers (hp, upHp, upCost, cost).
                if (p[0] == "Works")
                {
                    var ws = StructSpec.Of((StructType)System.Enum.Parse(typeof(StructType), p[1]));
                    if (p[2] == "hp") ws.hp = v; else if (p[2] == "upHp") ws.upHp = v; else if (p[2] == "upCost") ws.upCost = (int)v; else ws.cost = (int)v;
                    continue;
                }
                if (p[0] == "Site")
                {
                    var site = SiteSpec.Of((StructType)System.Enum.Parse(typeof(StructType), p[1]));
                    if (p[2] == "cost") site.cost = (int)v; else if (p[2] == "time") site.time = v; else if (p[2] == "pace") site.pace = v;
                    continue;
                }
                var spec = UnitSpec.Of((UnitType)System.Enum.Parse(typeof(UnitType), p[0]));
                var f = typeof(UnitSpec).GetField(p[1]);
                f.SetValue(spec, f.FieldType == typeof(int) ? (object)(int)v : v);
            }
        }

        void Plan()
        {
            Running = true;
            AudioListener.volume = 0;
            QualitySettings.vSyncCount = 0;
            On = !auto;
            Blind = Application.isBatchMode;
            if (auto)
            {
                File.WriteAllText(file, "");
                File.WriteAllText(file + ".csv", Ledger.CsvHeader() + "\n");
                File.WriteAllText(file + ".score", Game.ScoreHeader() + "\n");
                if (hashFile != null) File.WriteAllText(hashFile, "");
                if (plandump) File.WriteAllText(planFile, "");
                return;
            }
            foreach (bool hard in new[] { false, true })
            for (int seed = 1; seed <= 3; seed++)
            {
                if (only > 0 && seed != only) continue;
                for (int u = 0; u < UnitSpec.Count; u++)
                    if ((UnitType)u != UnitType.Medic) trials.Add(new Trial { name = UnitSpec.All[u].name, mix = new[] { (UnitType)u }, budget = Budget, seed = seed, hard = hard });
                trials.Add(new Trial { name = "Rifles + medics", mix = new[] { UnitType.Rifle, UnitType.Rifle, UnitType.Rifle, UnitType.Rifle, UnitType.Medic }, budget = Budget, seed = seed, hard = hard });
                trials.Add(new Trial { name = "Nests", mix = new UnitType[0], budget = Budget, seed = seed, hard = hard, call = "nest" });
            }
            foreach (var c in new[] { "strike", "gunship", "ac130" })
            for (int seed = 1; seed <= 3; seed++) if (only == 0 || seed == only) trials.Add(new Trial { name = c, mix = new UnitType[0], seed = seed, call = c });
            if (names != null) trials.RemoveAll(x => System.Array.IndexOf(names.Split(','), x.name) < 0);
            File.WriteAllText(file, "trial,hard,seed,spent,units,kills,seconds,kills_per_100_supply,kills_per_unit\n");
            if (hashFile != null) File.WriteAllText(hashFile, "");
        }

        void Update()
        {
            Application.targetFrameRate = -1;
            Time.captureDeltaTime = Frame > 0 ? Frame : Game.TickDt;
            if (game == null) game = FindFirstObjectByType<Game>();
            if (game == null) return;
            if (auto) Auto(); else Run();
        }

        void Auto()
        {
            if (game.state == GameState.Title)
            {
                // For effects only: the simulation's dice start from the seed in StartRun.
                Random.InitState(1000 + runs);
                if (replayFile != null) game.Replay(File.ReadAllText(replayFile));
                else if (lockFile != null) { game.Lockstep(); Turns(File.ReadAllLines(lockFile)); }
                game.StartRun();
                game.autopilot = replayFile == null && lockFile == null;
                runNo++;
                if (hashFile != null)
                {
                    hashOut.Append("# run ").Append(runNo).Append(" seed ").Append(game.seed).Append(" policy ").Append(Game.botPlan.ToString().ToLowerInvariant()).Append('\n');
                    HashLine(game);
                    game.afterTick = g => { if (g.Tick % hashEvery == 0) HashLine(g); };
                }
                realStart = Time.realtimeSinceStartup;
                lastWave = game.wave;
                lastWaveAt = game.elapsed;
            }
            // Turns a little ahead of the game, as a relay with nobody lagging would send them.
            // Past the log's last order, empty turns.
            while (lockFile != null && fed * 3 < game.Tick + 9) { string t = fed < turns.Count ? turns[fed] : fed.ToString(); fed++; game.CoopTurn(t); }
            if (game.wave != lastWave) { lastWave = game.wave; lastWaveAt = game.elapsed; }
            string why = game.state == GameState.Ended ? "fell"
                : game.elapsed >= maxTime ? "time"
                : game.elapsed - lastWaveAt > stall ? "stall"
                : toWave > 0 && game.wave >= toWave && !game.waveActive ? "towave" : null;
            if (why == null) return;
            if (hashFile != null)
            {
                game.afterTick = null;
                hashOut.Append("end ");
                HashLine(game);
                File.AppendAllText(hashFile, hashOut.ToString());
                hashOut.Length = 0;
            }
            // Stopped at a wave's end, the next row has only just opened: leave it out.
            if (why != "towave") game.CloseLedger();
            float real = Mathf.Max(0.001f, Time.realtimeSinceStartup - realStart);
            var csv = new System.Text.StringBuilder();
            foreach (var r in game.ledger.rows) if (r.closed) csv.Append(Ledger.Csv(game.seed, r)).Append('\n');
            File.AppendAllText(file + ".csv", csv.ToString());
            game.ScoreClose();
            string pol = Game.botPlan.ToString().ToLowerInvariant();
            var sc = new System.Text.StringBuilder();
            foreach (var r in game.scoreRows) sc.Append(game.seed).Append(',').Append(pol).Append(',').Append(r).Append('\n');
            File.AppendAllText(file + ".score", sc.ToString());
            if (recordFile != null) File.WriteAllText(runNo > 1 ? recordFile + "." + runNo : recordFile, game.OrderLog);
            if (plandump) File.AppendAllText(planFile, "--- run " + runNo + " seed=" + game.seed + "\n" + string.Join("\n", game.planLog) + "\n");
            File.AppendAllText(file, string.Join("\n", game.runLog) + "\n--- end of run " + runNo + ": seed " + game.seed + ", wave " + game.wave + " at " + (int)game.elapsed + " s, " + why
                + ", real " + real.ToString("F0") + " s, sim/real " + (game.elapsed / real).ToString("F2")
                + ", policy " + Game.botPlan.ToString().ToLowerInvariant() + ", ledger rows " + game.ledger.rows.FindAll(r => r.closed).Count + " mismatches " + game.ledger.mismatches + ", supply " + game.supply + " = in " + game.ledger.TotalIn + " - out " + game.ledger.TotalOut
                + (hashCalls > 0 ? ", hash " + hashCalls + " x " + (hashWatch.Elapsed.TotalMilliseconds / hashCalls).ToString("F3", System.Globalization.CultureInfo.InvariantCulture) + " ms" : "")
                + ", " + game.ScoreLog() + ", clock " + game.overruns + ", culled " + game.horde.culled + "\n");
            hashCalls = 0;
            hashWatch.Reset();
            if (--runs <= 0) { Quit(); return; }
            game = null;
            if (seedArg != 0) Game.nextSeed = seedArg;
            UnityEngine.SceneManagement.SceneManager.LoadScene(0);
        }

        // A recorded log as co-op turns: an order given in tick t (turn (t-1)/3) comes back in the turn two later and
        // runs at its first tick. The same log with those ticks is written beside it for a plain replay to compare.
        void Turns(string[] lines)
        {
            turns.Clear();
            fed = 0;
            var shifted = new System.Text.StringBuilder();
            for (int i = 0; i < lines.Length; i++)
            {
                string l = lines[i].Trim();
                int c = l.IndexOf(',');
                if (c <= 0 || !int.TryParse(l.Substring(0, c), out int tick) || tick < 1) continue;
                int n = (tick - 1) / 3 + 2;
                while (turns.Count <= n) turns.Add(turns.Count.ToString());
                turns[n] += ";0:" + l.Substring(c + 1);
                shifted.Append(n * 3 + 1).Append(l.Substring(c)).Append('\n');
            }
            File.WriteAllText(lockFile + ".shifted", shifted.ToString());
        }

        // One line of the hash file: the tick, the state hash, and with -hashparts each subsystem's own.
        void HashLine(Game g)
        {
            hashWatch.Start();
            ulong h = g.Hash(parts);
            hashWatch.Stop();
            hashCalls++;
            hashOut.Append(g.Tick).Append(' ').Append(h.ToString("x16"));
            if (hashParts) for (int i = 0; i < parts.Length; i++) hashOut.Append(' ').Append(Game.HashNames[i]).Append('=').Append(parts[i].ToString("x16"));
            hashOut.Append('\n');
            if (hashOut.Length > 60000) { File.AppendAllText(hashFile, hashOut.ToString()); hashOut.Length = 0; }
        }

        void Quit()
        {
            enabled = false;
            Running = On = false;
            Time.captureDeltaTime = 0;
            Application.Quit();
        }

        void Run()
        {
            game.waveTimer = 1e6f;
            game.hq.hp = game.hq.maxHp;
            if (at < 0)
            {
                if (game.state == GameState.Title) game.StartRun();
                Next();
                return;
            }
            float dt = Time.deltaTime;
            t += dt;
            var tr = trials[at];
            Vector3 h = game.hq.pos;
            if (tr.budget == 0)
            {
                // A support call onto a crowd crossing the park, nobody else shooting.
                if (!called && t > 4f)
                {
                    called = true;
                    killsTrial = game.horde.kills;
                    game.Earn(100000 - game.supply, Source.Debug);
                    game.airstrikeReady = game.gunshipReady = game.spectreReady = 0;
                    Vector3 spot = h + new Vector3(0, 0, 45f);
                    game.Thickest(spot, 0, 25f, out spot);
                    if (tr.call == "strike") game.CallAirstrike(spot, false);
                    else if (tr.call == "gunship") game.CallGunship(spot);
                    else game.CallSpectre(spot);
                }
                Flow(dt, 30f, h, tr.hard);
                if (t > (tr.call == "strike" ? 24f : 52f))
                {
                    int cost = tr.call == "strike" ? Game.CostAirstrike : tr.call == "gunship" ? Game.CostGunship : Game.CostSpectre;
                    Log(tr, cost, 0);
                    Next();
                }
                return;
            }
            // Pressure rises until the line breaks.
            Flow(dt, 6f + t * 0.55f, h, tr.hard);
            if (t < 0.2f) return;
            int alive = 0;
            foreach (var u in game.units) if (!u.dead) alive++;
            if (tr.call == "nest") foreach (var s in game.structures) if (s.type == StructType.Nest && !s.dead) alive++;
            bool through = false;
            int inside = 0;
            for (int i = 0; i < game.horde.count && !through; i++)
                if (game.horde.pz[i] < h.z + 5f && Mathf.Abs(game.horde.px[i] - h.x) < 30f && ++inside > 40) through = true;
            if (alive > 0 && !through && t < 300f) return;
            Log(tr, bought, spawned);
            Next();
        }

        void Flow(float dt, float rate, Vector3 h, bool hard)
        {
            carry += rate * dt;
            while (carry >= 1f)
            {
                carry -= 1f;
                float roll = Rng.Sim.Value(), hp = 58f;
                int what = ZombieHorde.Plain;
                float size = 1f, sp = Rng.Sim.Range(2.2f, 4.6f);
                if (hard)
                {
                    if (roll < 0.14f) { what = ZombieHorde.Armoured; hp *= 1.6f; }
                    else if (roll < 0.17f) { what = ZombieHorde.Bloater; hp *= 3f; }
                    else if (roll < 0.185f) { what = ZombieHorde.Screamer; hp *= 2.5f; }
                    else if (roll < 0.215f) { what = ZombieHorde.Thrower; hp *= 2f; }
                    else if (roll < 0.225f) { size = 1.65f; hp *= 16f; sp = 1.7f; }
                }
                // INVASION: every trial faces return fire, the wave-3 share of Rifle Endos.
                if (what == ZombieHorde.Plain && size < 1.3f && roll > 0.6f && roll < 0.6f + Game.GunShare(3)) { what = ZombieHorde.Gunner; hp *= Game.gunHealth; }
                game.horde.Spawn(h.x + Rng.Sim.Range(-18f, 18f), h.z + Rng.Sim.Range(58f, 64f), hp, sp, size, what);
            }
        }

        void Log(Trial tr, int cost, int n)
        {
            int k = game.horde.kills - killsTrial;
            File.AppendAllText(file, tr.name + "," + (tr.hard ? 1 : 0) + "," + tr.seed + "," + cost + "," + n + "," + k + "," + t.ToString("F1") + "," + (k * 100f / Mathf.Max(1, cost)).ToString("F1") + "," + (n > 0 ? (k / (float)n).ToString("F1") : "") + "\n");
        }

        void Next()
        {
            at++;
            if (game.spectre != null) game.spectre.End();
            foreach (var g in FindObjectsByType<Gunship>(FindObjectsSortMode.None)) Destroy(g.gameObject);
            if (hashFile != null && hashOut.Length > 0) { File.AppendAllText(hashFile, hashOut.ToString()); hashOut.Length = 0; }
            if (at >= trials.Count) { Quit(); return; }
            var tr = trials[at];
            if (hashFile != null)
            {
                hashOut.Append("# trial ").Append(tr.name).Append(" hard ").Append(tr.hard ? 1 : 0).Append(" seed ").Append(tr.seed).Append('\n');
                game.afterTick = g => { if (g.Tick % hashEvery == 0) HashLine(g); };
            }
            Random.InitState(7919 * tr.seed);
            Rng.Start(7919 * tr.seed);
            foreach (var u in game.units.ToArray()) u.Discharge();
            game.units.Clear();
            game.horde.Wipe();
            foreach (var s in game.structures.ToArray()) if (s != game.hq) game.DamageStructure(s, 1e7f);
            t = 0; carry = 0; spawned = 0; bought = 0; called = false;
            Vector3 h = game.hq.pos;
            if (tr.call == "nest")
            {
                int n = tr.budget / Game.CostNest;
                game.Earn(100000 - game.supply, Source.Debug);
                for (int i = 0; i < n; i++)
                    if (game.TryPlace(StructType.Nest, MapGrid.CX(h.x) + (i - n / 2) * 2, MapGrid.CY(h.z) + 8)) { spawned++; bought += Game.CostNest; }
            }
            else if (tr.mix.Length > 0)
            {
                // Share the budget over the mix, whole squads only; what was really spent is what is divided by.
                var list = new List<UnitType>();
                float share = tr.budget / (float)tr.mix.Length;
                var want = new Dictionary<UnitType, float>();
                foreach (var m in tr.mix) want[m] = (want.TryGetValue(m, out float v) ? v : 0) + share;
                foreach (var kv in want)
                {
                    var sp = UnitSpec.Of(kv.Key);
                    int squads = Mathf.Max(1, Mathf.RoundToInt(kv.Value / sp.cost));
                    bought += squads * sp.cost;
                    for (int i = 0; i < squads * sp.squad; i++) list.Add(kv.Key);
                }
                for (int i = 0; i < list.Count; i++)
                {
                    bool big = list[i] >= UnitType.Humvee;
                    int row = big ? 4 : 14;
                    float gap = big ? 6f : 1.9f;
                    Vector3 p = h + new Vector3((i % row - (Mathf.Min(row, list.Count) - 1) * 0.5f) * gap, 0, 18f - i / row * (list[i] == UnitType.Medic ? 4f : 1.8f));
                    var u = game.SpawnUnit(list[i], p);
                    u.MoveTo(p, 0f);
                }
                spawned = list.Count;
            }
            killsTrial = game.horde.kills;
        }
    }
}
