using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Horde
{
    // Every zombie lives in flat arrays: no GameObjects. Bodies are drawn with GPU instancing and skinned
    // on the GPU from a matrix texture (see CrowdSkin.hlsl), so each one plays its own gait, at its own
    // speed, with smooth interpolation, and thousands still cost a few dozen draw calls.
    public class ZombieHorde : MonoBehaviour
    {
        public const int Max = 20000;
        const int N = MapGrid.N;
        const int MaxCorpses = 6000, MaxBlood = 1800, ChunkSize = 1023;
        // How long the dead lie before they sink into the ground and are gone: those of a wave stay the whole wave and
        // sink CorpseAfter seconds after it ends (CorpseKeep on the LOW tier, and for strays killed between waves).
        // Past the tier's cap (CorpseCap) the oldest go first, CorpseBand of them sinking at a time.
        const float CorpseKeep = 18f, CorpseSink = 3.5f, CorpseAfter = 10f, CorpseStagger = 4f;
        const int CorpseBand = 300, CorpseTouch = 1200;
        static readonly int[] CorpseCap = { 6000, 6000, 5000, 4000, 3000, 1500 };
        const int CauseShot = 0, CauseBlast = 1, CauseFire = 2;

        public int count;
        public int kills;
        // Set by the opening film: what its air strikes kill is not the player's doing, so it is not counted and pays nothing.
        public bool uncounted;
        public float[] px = new float[Max], pz = new float[Max], hp = new float[Max], spd = new float[Max];
        readonly float[] maxHp = new float[Max], phase = new float[Max], atk = new float[Max], burn = new float[Max], face = new float[Max], size = new float[Max];
        readonly bool[] attacking = new bool[Max], lame = new bool[Max], runner = new bool[Max], fromWave = new bool[Max];
        // Where each stood, faced and how high it had climbed when the last tick began. Only the drawing reads
        // these: a frame between two ticks shows each body part-way from there to where the tick left it.
        readonly float[] wasX = new float[Max], wasZ = new float[Max], wasFace = new float[Max], wasLift = new float[Max];
        // Set by the director around a wave spawn, so kills pay as Kills rather than Strays.
        public bool tagWave;
        // Who is doing the hurting now (Game.Src*), set by whatever is about to call Damage; each body keeps the last
        // one that hurt it, so a kill (by fire too) is put down to a weapon. A brute that has bitten a wall or a door
        // is marked: one killed before that is a brute stopped short (the score).
        public int src;
        readonly byte[] lastSrc = new byte[Max];
        readonly bool[] touched = new bool[Max];

        // Animation state per zombie: the clip it is in, the one it is fading out of, and how fast it plays.
        readonly byte[] body = new byte[Max], seed = new byte[Max];
        readonly short[] clipA = new short[Max], clipB = new short[Max], walkClip = new short[Max], runClip = new short[Max], atkClip = new short[Max];
        readonly float[] timeA = new float[Max], timeB = new float[Max], fade = new float[Max], rate = new float[Max], flinch = new float[Max];
        // When each was last hit (Time.time), for a short white flash on the body. Drawn only: set by Damage, read by
        // the drawing, never by a tick and not in the hash.
        readonly float[] hitAt = new float[Max];
        const float HitFlash = 0.1f;

        // The dead: each plays its death once and stays where it fell.
        readonly float[] cX = new float[MaxCorpses], cZ = new float[MaxCorpses], cFace = new float[MaxCorpses], cBirth = new float[MaxCorpses], cScale = new float[MaxCorpses], cFrom = new float[MaxCorpses], cGore = new float[MaxCorpses];
        readonly byte[] cBody = new byte[MaxCorpses], cSeed = new byte[MaxCorpses];
        readonly short[] cClip = new short[MaxCorpses];
        readonly bool[] cChar = new bool[MaxCorpses];
        // Drawn only, like the rest of the dead: when it starts to sink (+infinity: when its wave ends), how far a blast
        // throws it (it flies there on an arc in its first ThrowTime seconds) and how far into its fall it starts.
        readonly float[] cSinkAt = new float[MaxCorpses], cTX = new float[MaxCorpses], cTZ = new float[MaxCorpses], cLead = new float[MaxCorpses];
        // How far through its fall each body comes to rest (a share of the clip): the falls that end arms flung wide
        // stop a little short of it, so a field of them is not one spread-eagled pose stamped over and over.
        readonly float[] cEnd = new float[MaxCorpses];
        int corpseCount, corpseHead;
        const float ThrowTime = 0.45f;
        bool sawWave;
        float corpseCapNow = -1f;

        readonly int[] head = new int[N * N];
        readonly int[] next = new int[Max];

        Game game;
        MapGrid grid;
        CrowdLibrary lib;
        CrowdClip[] clips;
        int[] zombieBodies, runSet, sprintSet, humanRunSet, humanSprintSet, shambleSet, lameSet, attackSet, shotDeaths;
        public string[] humanRuns = { "run_sprint", "run_charge_m", "run_charge_f" };
        public float humanRunShare = 0.05f;
        // Ground speed of runners against their own run cycle: x1 is the gait bake's pace (all about 5 m/s). The
        // human run set the hard round was tuned on was faster: plain runners about 3% and wave sprinters about 9%.
        public static float runPace = 1f, sprintPace = 1f;
        // Some sorts read by their gait: the armoured come on upright and heavy, screamers in a frenzy, throwers
        // lurching. The heavy charge is theirs alone.
        public string heavyRun = "run_heavy", screamRun = "run_frenzy", throwRun = "run_lurch";
        int clipHeavy = -1, clipScreamRun = -1, clipThrowRun = -1;
        // A runner's own smoothed direction of travel (degrees; NaN until it has one), so it does not swing from
        // side to side as the route steps from cell to cell.
        readonly float[] steer = new float[Max];
        // Each body's own stride: the same gait at a slightly different cadence, so neighbours never step together.
        readonly float[] cadence = new float[Max];
        int bruteBody, bruteWalk, clipHit, deathBlown, deathBurn, deathForward;
        float fps = 30f;
        float[] stride;

        // Instances are gathered per body and detail level, 1023 at a time (the instancing limit per draw).
        class Chunk
        {
            public readonly Matrix4x4[] m = new Matrix4x4[ChunkSize];
            public readonly Vector4[] anim = new Vector4[ChunkSize], tint = new Vector4[ChunkSize];
            public readonly MaterialPropertyBlock block = new MaterialPropertyBlock();
        }
        class Bucket
        {
            public readonly List<Chunk> chunks = new List<Chunk>();
            public int n;
        }
        Bucket[] buckets = new Bucket[0];
        static readonly int AnimId = Shader.PropertyToID("_CrowdAnim"), TintId = Shader.PropertyToID("_CrowdTint");
        public int drawn0, drawn1, drawn2;

        Mesh[] splats;
        Material bloodMat;
        Material[] bloodMats;
        Mesh decalQuad;
        // Three splatter shapes on hard ground, and the same three on grass (BloodPark on): darker and redder there,
        // so a fight in a park still shows on the green.
        const int BloodPark = 3;
        readonly Matrix4x4[][] blood = new Matrix4x4[6][];
        readonly int[] bloodCount = new int[6], bloodHead = new int[6];
        Material bloodParkMat;
        float groanTimer;
        Bounds world = new Bounds(Vector3.zero, new Vector3(700, 120, 700));
        public float lod0Range = 26f, lod1Range = 42f;
        int max0 = 160, max1 = 420;
        // How much of the crowd is drawn with its full modelling, from 0, as much as there is, to 5.
        static readonly float[] near0 = { 60f, 40f, 26f, 26f, 16f, 10f }, near1 = { 150f, 150f, 130f, 80f, 42f, 28f };
        static readonly int[] most0 = { 220, 140, 90, 90, 60, 30 }, most1 = { 1100, 450, 220, 220, 200, 120 };
        public static int Tier
        {
            set
            {
                tier = value;
                if (one == null) return;
                one.lod0Range = near0[value];
                one.lod1Range = near1[value];
                one.max0 = most0[value];
                one.max1 = most1[value];
            }
        }
        static int tier;
        static ZombieHorde one;

        public void Init(Game g)
        {
            game = g;
            grid = g.grid;
            one = this;
            if (Application.platform == RuntimePlatform.WebGLPlayer) Tier = tier;
            splats = new[] { MeshGen.Splat(1), MeshGen.Splat(2), MeshGen.Splat(3) };
            for (int i = 0; i < 6; i++) blood[i] = new Matrix4x4[MaxBlood / 3];
            // INVASION: what a machine leaves on the ground is oil and scorch, not blood.
            bloodMat = Mats.Lit(new Color(0.045f, 0.045f, 0.05f), 0.75f);
            var parkBlood = new Color(0.04f, 0.04f, 0.042f);
            bloodParkMat = Mats.Lit(parkBlood, 0.8f);
            if (Mats.HasDecal)
            {
                // Dark and soaked in, not paint: in the browser these were never drawn until round 3 (the shader's
                // instancing was stripped, see Mats.Flat), and at full strength they laid a bright red carpet.
                decalQuad = MeshGen.GroundQuad(1.8f);
                bloodMats = new Material[6];
                for (int i = 0; i < 3; i++) bloodMats[i] = Mats.Decal(TexGen.Splatter(40 + i), Palette.A(new Color(0.03f, 0.03f, 0.034f), 0.7f));
                for (int i = 0; i < 3; i++) bloodMats[BloodPark + i] = Mats.Decal(TexGen.Splatter(40 + i), Palette.A(new Color(0.025f, 0.025f, 0.028f), 0.72f));
            }
            for (int i = 0; i < head.Length; i++) head[i] = -1;

            lib = Resources.Load<CrowdLibrary>("Crowd/Library");
            if (lib == null || lib.bodies == null || lib.bodies.Length == 0)
            {
                Debug.LogError("ZombieHorde: no crowd library. Run Horde > Import Crowd.");
                lib = null;
                return;
            }
            clips = lib.clips;
            fps = lib.fps;
            stride = new float[lib.bodies.Length];
            for (int b = 0; b < stride.Length; b++) stride[b] = lib.bodies[b].height / 1.78f;
            zombieBodies = lib.BodiesOfKind("zombie");
            bruteBody = lib.FindBody("big");
            if (bruteBody < 0) bruteBody = zombieBodies[0];
            int[] walks = lib.OfKind("walk"), runs = lib.OfKind("run");
            // Most runners use the infected gaits made at bake time (feral, broken, lurching, reaching, frenzied);
            // the human runs they were made from are kept for a few.
            int[] infected = Pick(runs, c => System.Array.IndexOf(humanRuns, c.name) < 0 && c.name != heavyRun, runs);
            int[] human = Pick(runs, c => System.Array.IndexOf(humanRuns, c.name) >= 0, infected);
            runSet = Pick(infected, c => c.pace < 6.5f, infected);
            sprintSet = infected;
            humanRunSet = Pick(human, c => c.pace < 6.5f, human);
            humanSprintSet = human;
            shambleSet = Pick(walks, c => c.pace > 0.6f, walks);
            lameSet = Pick(walks, c => c.name.Contains("limp") || c.name.Contains("stumble") || c.name.Contains("unsteady"), shambleSet);
            attackSet = lib.OfKind("attack");
            if (attackSet.Length == 0) attackSet = shambleSet;
            clipHeavy = lib.Find(heavyRun);
            clipScreamRun = lib.Find(screamRun);
            clipThrowRun = lib.Find(throwRun);
            bruteWalk = lib.Find("walk_monster");
            if (bruteWalk < 0) bruteWalk = shambleSet[0];
            clipHit = lib.Find("hit");
            clipSlump = lib.Find(slumpName);
            clipScream = lib.Find("scream");
            bodyPolice = Mathf.Max(0, lib.FindBody("police"));
            bodyPatient = Mathf.Max(0, lib.FindBody("patient"));
            deathBlown = lib.Find("death_blown");
            deathBurn = lib.Find("death_burn");
            deathForward = lib.Find("death_forward");
            int[] deaths = lib.OfKind("death");
            shotDeaths = Pick(deaths, c => c.name != "death_blown" && c.name != "death_burn", deaths);
            if (deathBlown < 0) deathBlown = shotDeaths[0];
            if (deathBurn < 0) deathBurn = shotDeaths[0];
            if (deathForward < 0) deathForward = shotDeaths[0];

            // The firing pose: in each attack clip, the row where the right hand is furthest forward between chest and
            // shoulder height on a plain body (CrowdBody.hands: right hand, left hand, right elbow for every row).
            aimRow = new float[clips.Length];
            var hb = lib.bodies[zombieBodies[0]];
            foreach (int c in attackSet)
            {
                float best = float.MinValue;
                aimRow[c] = clips[c].frames * 0.3f;
                if (hb.hands == null) continue;
                for (int r = 0; r <= clips[c].frames; r++)
                {
                    int row = (clips[c].start + r) * 3;
                    if (row >= hb.hands.Length) break;
                    Vector3 h = hb.hands[row];
                    float score = h.z - Mathf.Abs(h.y - 1.35f * hb.height / 1.78f) * 1.5f;
                    if (score > best) { best = score; aimRow[c] = r; }
                }
            }
            bodyRifle = lib.FindBody("rifle");
            bodyRugger = lib.FindBody("rugger");

            buckets = new Bucket[lib.bodies.Length * 4];
            for (int b = 0; b < buckets.Length; b++) buckets[b] = new Bucket();
        }

        int[] Pick(int[] from, System.Predicate<CrowdClip> keep, int[] fallback)
        {
            var list = new List<int>();
            foreach (int c in from) if (keep(clips[c])) list.Add(c);
            return list.Count > 0 ? list.ToArray() : fallback;
        }

        // What sort of infected: most are plain. Brutes are huge; bloaters burst; screamers drive the rest on;
        // the armoured shrug off small arms.
        // INVASION: Plain = Drone, Brute = Whale mech, Bloater = Rugger, Screamer = Uplink, Armoured = Ironclad,
        // Thrower = Mooner (heavy laser), Gunner = Zapper (laser infantry). See Docs/INVASION.md.
        public const int Plain = 0, Brute = 1, Bloater = 2, Screamer = 3, Armoured = 4, Thrower = 5, Gunner = 6;
        // The firing pose of each attack clip: the row where the right hand is furthest forward at chest height.
        float[] aimRow;
        readonly byte[] sort = new byte[Max];
        readonly float[] rage = new float[Max], scream = new float[Max];
        // Asleep on their feet until something wakes them; how long left climbing over a wall, and how high.
        readonly bool[] sleep = new bool[Max];
        readonly float[] wander = new float[Max], heading = new float[Max], climb = new float[Max], lift = new float[Max];
        // How long a stray or straggler has hunted without reaching a man, and how long it has been unable to move.
        readonly float[] lone = new float[Max], stuck = new float[Max];
        public int awake, dormant, hunters;
        // Stragglers and strays still awake after this long, with nobody to bite, doze off where they stand,
        // so a wave never waits on the last few.
        public const float HuntFor = 25f;
        // A sleeper standing still is slumped over (the end of the slam, bent at the waist, arms hanging), breathing
        // a little, so it is not mistaken for one stuck walking into a wall.
        public string slumpName = "attack_slam";
        public float slumpAt = 0.95f;
        int clipSlump = -1;
        public int unstuck, dozed;
        int tickNo;
        readonly List<Vector3> pops = new List<Vector3>();
        // Barrels set off while Tick is walking the bodies (a bite, a burst): a blast there would move bodies about
        // under the loop, so it waits for the end of the step, beside the bloaters.
        readonly List<Vector3> blasts = new List<Vector3>();
        bool stepping;
        public bool Defer(Vector3 blast) { if (stepping) blasts.Add(blast); return stepping; }
        int bodyPolice, bodyPatient, clipScream, bodyRifle = -1, bodyRugger = -1;

        public float Facing(int i) { return face[i]; }
        public float Pace(int i) { return attacking[i] || flinch[i] > 0 ? 0f : spd[i]; }

        public bool hidden, shadows = true;   // for measuring
        // The title screen's crowd (Hud.Title): bodies put down before a run walk in on the post on the picture's own
        // clock, as after the end, and stop in a wide ring short of it. Drawn only; the run's start clears them.
        public bool parade;

        public bool LaserUnit(int i) => sort[i] == Gunner || sort[i] == Thrower;

        public bool Asleep(int i) { return sleep[i]; }

        // Where body i was last drawn, if it was (the title's tracers aim at it). Drawn only.
        public bool ShownAt(int i, out Vector3 p)
        {
            p = Vector3.zero;
            if (i < 0 || i >= count || i >= seen.Length || !seen[i]) return false;
            float ex = i < endX.Length ? endX[i] : 0f, ez = i < endZ.Length ? endZ[i] : 0f;
            p = new Vector3(drX[i] + offX[i] + ex, 0f, drZ[i] + offZ[i] + ez);
            return true;
        }

        // Back to wandering: after the opening, nothing is coming for you until something wakes it.
        public void SleepAll() { for (int i = 0; i < count; i++) sleep[i] = true; }

        // One of the city's: wanders slowly until it hears or sees something.
        public bool SpawnSleeper(float x, float z, float health)
        {
            if (!Spawn(x, z, health, Rng.Sim.Range(2.0f, 3.4f))) return false;
            int i = count - 1;
            sleep[i] = true;
            wander[i] = Rng.Sim.Range(0f, 4f);
            heading[i] = Rng.Sim.Range(0f, 360f);
            face[i] = wasFace[i] = heading[i];
            if (lib != null) { walkClip[i] = (short)shambleSet[Rng.Sim.Range(0, shambleSet.Length)]; clipA[i] = walkClip[i]; }
            dormant++;
            return true;
        }

        // Woken: it comes, and wakes those standing with it.
        void Wake(int i, bool spread)
        {
            if (!sleep[i]) return;
            sleep[i] = false;
            if (!spread) return;
            int cx = MapGrid.CX(px[i]), cy = MapGrid.CY(pz[i]);
            for (int oy = -2; oy <= 2; oy++)
            for (int ox = -2; ox <= 2; ox++)
            {
                int xx = cx + ox, yy = cy + oy;
                if (xx < 0 || yy < 0 || xx >= N || yy >= N) continue;
                for (int j = head[yy * N + xx]; j >= 0; j = next[j]) { if (j >= count) break; sleep[j] = false; }
            }
        }

        // Dozers past the city's sleeper goal from the wave the game says (Game.CullDozers): one out of everyone's
        // sight is taken off the map instead, so sleepers stay near their goal and wave bodies keep their room.
        public int culled;

        // Back to sleep where it stands, slumped: a straggler or stray that found nobody to bite.
        void Doze(int i)
        {
            sleep[i] = true;
            fromWave[i] = false;
            wander[i] = Rng.Sim.Range(6f, 14f);
            heading[i] = float.NaN;
            rage[i] = 0;
            lone[i] = stuck[i] = 0;
            attacking[i] = false;
            dozed++;
        }

        // Away from the post and the troops (see Game.Watched), a body that has not moved for a while is put a few metres on, on the cell nearest to
        // where it is going. False if there was nowhere better.
        bool Unstick(int i, int cx, int cy, int[] field)
        {
            int self = field[cy * N + cx], best = self, bestI = -1;
            for (int oy = -3; oy <= 3; oy++)
            for (int ox = -3; ox <= 3; ox++)
            {
                int xx = cx + ox, yy = cy + oy;
                if (xx < 0 || yy < 0 || xx >= N || yy >= N) continue;
                int c = yy * N + xx;
                if (grid.solid[c] != MapGrid.Open || field[c] >= best) continue;
                best = field[c];
                bestI = c;
            }
            if (bestI < 0) return false;
            Vector3 p = MapGrid.Center(bestI);
            px[i] = p.x + (phase[i] % 1f - 0.5f) * 1.2f;
            pz[i] = p.z + ((phase[i] * 7.31f) % 1f - 0.5f) * 1.2f;
            stuck[i] = 0;
            unstuck++;
            return true;
        }

        public void Wipe() { count = 0; }

        // As it was before anything came.
        public void Reset()
        {
            count = kills = corpseCount = corpseHead = 0;
            parade = false;   // drawn only: the title's crowd is gone with the rest
            for (int k = 0; k < bloodCount.Length; k++) bloodCount[k] = 0;
            // And its counters and lists, so a run starts from the same horde whatever was shown before it.
            tickNo = awake = dormant = hunters = unstuck = dozed = culled = src = 0;
            tagWave = uncounted = stepping = false;
            pops.Clear();
            blasts.Clear();
            for (int i = 0; i < head.Length; i++) head[i] = -1;
        }

        // The horde's part of the state hash (Game.Hash): every number the next tick is decided from, body by body
        // in the order they are held. What is only drawn (clip times, tints, corpses, blood) is left out.
        public void Hash(ref Fnv f)
        {
            f.Add(count); f.Add(kills); f.Add(tickNo); f.Add(tagWave); f.Add(uncounted);
            for (int i = 0; i < count; i++)
            {
                f.Add(px[i]); f.Add(pz[i]); f.Add(hp[i]); f.Add(maxHp[i]); f.Add(spd[i]); f.Add(size[i]);
                f.Add(phase[i]); f.Add(atk[i]); f.Add(burn[i]); f.Add(face[i]); f.Add(rage[i]); f.Add(scream[i]);
                f.Add(wander[i]); f.Add(heading[i]); f.Add(climb[i]); f.Add(lift[i]); f.Add(lone[i]); f.Add(stuck[i]);
                f.Add(steer[i]); f.Add(flinch[i]);
                f.Add(sort[i] | (sleep[i] ? 256 : 0) | (attacking[i] ? 512 : 0) | (lame[i] ? 1024 : 0) | (runner[i] ? 2048 : 0) | (fromWave[i] ? 4096 : 0) | lastSrc[i] << 13 | (touched[i] ? 1 << 19 : 0));
                f.Add(body[i] | walkClip[i] << 8 | runClip[i] << 20);
            }
        }

        // exact: walk at the speed asked for, not the one the walk cycle suggests (a brute pack keeps its push's pace).
        public bool Spawn(float x, float z, float health, float speed, float bodySize = 1f, int what = Plain, bool exact = false)
        {
            if (count >= Max) return false;
            int i = count++;
            if (bodySize > 1.3f) what = Brute;
            sort[i] = (byte)what;
            fromWave[i] = tagWave;
            lastSrc[i] = 0;
            touched[i] = false;
            rage[i] = 0;
            sleep[i] = false;
            climb[i] = lift[i] = 0;
            lone[i] = stuck[i] = 0;
            scream[i] = Rng.Sim.Range(3f, 8f);
            px[i] = wasX[i] = x;
            pz[i] = wasZ[i] = z;
            wasLift[i] = 0;
            if (i >= offX.Length) GrowView(i + 1);
            offX[i] = offZ[i] = poseW[i] = 0; poseT[i] = -1f;   // drawn only (see LateUpdate)
            hitAt[i] = -9f;   // drawn only
            hp[i] = health;
            maxHp[i] = health;
            phase[i] = Rng.Sim.Value() * 10f;
            atk[i] = Rng.Sim.Value() * 0.5f;
            burn[i] = 0;
            face[i] = wasFace[i] = Rng.Sim.Value() * 360f;
            seed[i] = (byte)Random.Range(0, 256);
            cadence[i] = Random.Range(0.96f, 1.04f);
            steer[i] = float.NaN;
            attacking[i] = false;
            lame[i] = false;
            flinch[i] = 0;
            fade[i] = 0;
            rate[i] = 1f;
            spd[i] = speed;
            size[i] = bodySize;
            if (lib == null) return true;

            bool brute = bodySize > 1.3f;
            size[i] = bodySize * Rng.Sim.Range(0.94f, 1.06f);
            atkClip[i] = (short)attackSet[Random.Range(0, attackSet.Length)];
            if (brute)
            {
                body[i] = (byte)bruteBody;
                walkClip[i] = runClip[i] = (short)bruteWalk;
                runner[i] = false;
                spd[i] = exact ? speed : clips[bruteWalk].pace * size[i] * Rng.Sim.Range(1.25f, 1.45f);
            }
            else
            {
                body[i] = (byte)zombieBodies[Rng.Sim.Range(0, zombieBodies.Length)];
                // A few are shamblers from the start; the rest run. How hard a runner pushes comes from the
                // speed asked for, mapped onto its own run cycle so its feet match the ground.
                runner[i] = speed >= 1.9f && Rng.Sim.Value() > 0.1f;
                bool sprint = speed > 3.5f;
                bool human = Rng.Sim.Value() < humanRunShare;
                int[] set = sprint ? (human ? humanSprintSet : sprintSet) : (human ? humanRunSet : runSet);
                runClip[i] = (short)set[Rng.Sim.Range(0, set.Length)];
                if (runner[i])
                {
                    walkClip[i] = (short)lameSet[Rng.Sim.Range(0, lameSet.Length)];
                    float effort = Mathf.Lerp(0.68f, 1.0f, Mathf.InverseLerp(2f, 5f, speed)) * Rng.Sim.Range(0.95f, 1.05f);
                    effort *= sprint ? sprintPace : runPace;
                    spd[i] = clips[runClip[i]].pace * size[i] * stride[body[i]] * effort;
                }
                else
                {
                    walkClip[i] = (short)shambleSet[Rng.Sim.Range(0, shambleSet.Length)];
                    spd[i] = clips[walkClip[i]].pace * size[i] * Rng.Sim.Range(1.3f, 1.65f);
                }
            }
            if (what == Bloater)
            {
                // A Rugger: its own squat body where the library has one (Horde > Build Robots), else the mech's.
                body[i] = (byte)(bodyRugger >= 0 ? bodyRugger : bruteBody);
                size[i] = Rng.Sim.Range(1.12f, 1.2f);
                runner[i] = false;
                walkClip[i] = (short)lameSet[Rng.Sim.Range(0, lameSet.Length)];
                spd[i] = clips[walkClip[i]].pace * size[i] * stride[bruteBody] * 1.8f;
            }
            else if (what == Gunner && bodyRifle >= 0) body[i] = (byte)bodyRifle;
            else if (what == Armoured) { body[i] = (byte)bodyPolice; RunWith(i, clipHeavy); }
            else if (what == Thrower) { body[i] = (byte)Mathf.Max(0, lib.FindBody("worker")); size[i] = Rng.Sim.Range(1.15f, 1.22f); RunWith(i, clipThrowRun); }
            else if (what == Screamer) { body[i] = (byte)bodyPatient; RunWith(i, clipScreamRun); }
            int start = runner[i] ? runClip[i] : walkClip[i];
            clipA[i] = clipB[i] = (short)start;
            timeA[i] = timeB[i] = Random.value * clips[start].frames;
            return true;
        }

        // Gives a runner this run, keeping the effort it was given on the run it had.
        void RunWith(int i, int clip)
        {
            if (clip < 0 || runClip[i] == clip) return;
            if (runner[i]) spd[i] *= clips[clip].pace / Mathf.Max(0.05f, clips[runClip[i]].pace);
            runClip[i] = (short)clip;
        }

        void Remove(int i)
        {
            int last = --count;
            if (i == last) return;
            px[i] = px[last]; pz[i] = pz[last]; hp[i] = hp[last]; spd[i] = spd[last]; maxHp[i] = maxHp[last];
            sleep[i] = sleep[last]; wander[i] = wander[last]; heading[i] = heading[last]; climb[i] = climb[last]; lift[i] = lift[last];
            lone[i] = lone[last]; stuck[i] = stuck[last]; cadence[i] = cadence[last]; steer[i] = steer[last];
            phase[i] = phase[last]; atk[i] = atk[last]; burn[i] = burn[last]; face[i] = face[last]; size[i] = size[last];
            attacking[i] = attacking[last]; lame[i] = lame[last]; runner[i] = runner[last]; fromWave[i] = fromWave[last];
            lastSrc[i] = lastSrc[last]; touched[i] = touched[last];
            body[i] = body[last]; seed[i] = seed[last]; sort[i] = sort[last]; rage[i] = rage[last]; scream[i] = scream[last];
            clipA[i] = clipA[last]; clipB[i] = clipB[last]; walkClip[i] = walkClip[last]; runClip[i] = runClip[last]; atkClip[i] = atkClip[last];
            timeA[i] = timeA[last]; timeB[i] = timeB[last]; fade[i] = fade[last]; rate[i] = rate[last]; flinch[i] = flinch[last];
            wasX[i] = wasX[last]; wasZ[i] = wasZ[last]; wasFace[i] = wasFace[last]; wasLift[i] = wasLift[last];
            offX[i] = offX[last]; offZ[i] = offZ[last]; poseW[i] = poseW[last]; poseT[i] = poseT[last];   // drawn only
            hitAt[i] = hitAt[last];   // drawn only
        }

        void SetClip(int i, int clip, bool keepPhase)
        {
            if (clipA[i] == clip) return;
            var from = clips[clipA[i]];
            var to = clips[clip];
            clipB[i] = clipA[i];
            timeB[i] = timeA[i];
            fade[i] = 1f;
            clipA[i] = (short)clip;
            if (!to.loop) timeA[i] = 0;
            else if (keepPhase && from.loop && from.frames > 0) timeA[i] = timeA[i] / from.frames * to.frames;
            else timeA[i] = Random.value * to.frames;
        }

        void Kill(int i, bool gore, int cause = CauseShot, float fromX = 0, float fromZ = 0)
        {
            float x = px[i], z = pz[i];
            if (sort[i] == Bloater) { pops.Add(new Vector3(x, 0, z)); cause = CauseBlast; gore = true; fromX = x; fromZ = z; }
            if (lib != null)
            {
                int k = corpseHead;
                int clip;
                float facing = face[i];
                cTX[k] = cTZ[k] = cLead[k] = 0f;
                cEnd[k] = 1f;
                if (cause == CauseBlast)
                {
                    clip = deathBlown;
                    // Thrown backwards, away from the blast: the nearer, the further (1 to 4 m), on a short arc, and
                    // never into a wall or a building (it lands short of the first closed cell).
                    float dx = fromX - x, dz = fromZ - z, d2 = dx * dx + dz * dz;
                    if (d2 > 0.04f)
                    {
                        facing = Mathf.Atan2(dx, dz) * Mathf.Rad2Deg + Random.Range(-25f, 25f);
                        float d = Mathf.Sqrt(d2), fly = Mathf.Lerp(4f, 1f, Mathf.Clamp01(d / 8f)) * Random.Range(0.75f, 1.15f);
                        float ux = -dx / d, uz = -dz / d, a = Random.Range(-0.3f, 0.3f), ca = Mathf.Cos(a), sa = Mathf.Sin(a);
                        float wx = ux * ca - uz * sa, wz = ux * sa + uz * ca, sx = x + offX[i], sz = z + offZ[i], ok = 0f;
                        for (float s = 0.5f; s <= fly + 0.01f; s += 0.5f)
                        {
                            if (grid.solid[MapGrid.CY(sz + wz * s) * N + MapGrid.CX(sx + wx * s)] != MapGrid.Open) break;
                            ok = s;
                        }
                        cTX[k] = wx * ok;
                        cTZ[k] = wz * ok;
                        cLead[k] = Random.Range(0f, 0.15f);
                    }
                }
                else if (cause == CauseFire) clip = deathBurn;
                // Face down more often than not: the backward falls all end flat on the back with the arms flung out,
                // and a field of those reads as one pose stamped over and over.
                else if (Random.value < (clips[clipA[i]].kind == "run" ? 0.7f : 0.45f)) clip = deathForward;
                else clip = shotDeaths[Random.Range(0, shotDeaths.Length)];
                cEnd[k] = clip == deathForward || clip == deathBurn ? 1f : Random.Range(0.8f, 1f);
                // Falls where it was drawn (its rank in the crowd), not where the simulation holds it: no jump on death.
                cX[k] = x + offX[i];
                cZ[k] = z + offZ[i];
                cFace[k] = facing;
                cBirth[k] = game.elapsed;
                cBody[k] = body[i];
                cSeed[k] = seed[i];
                cScale[k] = size[i];
                cClip[k] = (short)clip;
                cFrom[k] = clips[clipA[i]].start + timeA[i];
                cGore[k] = gore ? Mathf.Clamp01(0.3f + Random.value * 0.45f) : Mathf.Clamp01(1f - hp[i] / Mathf.Max(1f, maxHp[i])) * 0.5f;
                cChar[k] = cause == CauseFire || burn[i] > 0;
                cSinkAt[k] = game.waveActive ? float.PositiveInfinity : game.elapsed + CorpseKeep;
                corpseHead = (corpseHead + 1) % MaxCorpses;
                if (corpseCount < MaxCorpses) corpseCount++;
            }
            if (gore) AddBlood(x + Random.Range(-0.5f, 0.5f), z + Random.Range(-0.5f, 0.5f), Random.Range(0.6f, 1.7f));
            // Most of the dead leave a dark pool where they lie (drawn with the rest of the blood, instanced).
            else if (Random.value < 0.3f) AddBlood(x + offX[i] + Random.Range(-0.3f, 0.3f), z + offZ[i] + Random.Range(-0.3f, 0.3f), Random.Range(0.45f, 0.8f));
            if (gore) game.fx.Wreck(new Vector3(x, 1.1f, z));
            game.sfx.ZombieDie(new Vector3(x, 0, z));
            if (!uncounted)
            {
                kills++;
                game.OnZombieKilled(x, z, fromWave[i], sort[i], runner[i], lastSrc[i], touched[i]);
            }
            Remove(i);
        }

        public void AddBlood(float x, float z, float size)
        {
            int k = Random.Range(0, 3);
            if (grid != null && grid.ground[MapGrid.CY(z) * N + MapGrid.CX(x)] == MapGrid.Park) { k += BloodPark; size *= 1.15f; }
            int cap = blood[k].Length;
            int slot = bloodHead[k];
            blood[k][slot] = Matrix4x4.TRS(new Vector3(x, 0.02f + (slot % 20) * 0.0015f, z), Quaternion.Euler(0, Random.value * 360f, 0), new Vector3(size, 1, size * Random.Range(0.6f, 1.2f)));
            bloodHead[k] = (slot + 1) % cap;
            if (bloodCount[k] < cap) bloodCount[k]++;
        }

        // For the HUD's pins on the last of a wave: up to at.Length groups of the bodies awake now (each joins the first
        // group whose middle is within radius, else starts one, else joins the nearest), their middles and sizes.
        // Reads the state only; nothing in the fight calls it.
        public int Groups(Vector3[] at, int[] n, float radius)
        {
            int g = 0, max = Mathf.Min(at.Length, n.Length);
            float r2 = radius * radius;
            for (int i = 0; i < count; i++)
            {
                if (sleep[i]) continue;
                float x = px[i], z = pz[i], best = float.MaxValue;
                int near = -1;
                for (int k = 0; k < g; k++)
                {
                    float dx = at[k].x / n[k] - x, dz = at[k].z / n[k] - z, d = dx * dx + dz * dz;
                    if (d < best) { best = d; near = k; }
                }
                if (near < 0 || best > r2 && g < max) { at[g] = new Vector3(x, 0, z); n[g] = 1; g++; }
                else { at[near] += new Vector3(x, 0, z); n[near]++; }
            }
            for (int k = 0; k < g; k++) at[k] /= n[k];
            return g;
        }

        // heavy: goes through armour. burnFor: sets it burning (incendiary rounds). brute: more against brutes (armour-piercing).
        public void Damage(int i, float dmg, bool gore = true, bool heavy = false, float burnFor = 0f, float brute = 1f)
        {
            if (i < 0 || i >= count) return;
            if (src > 0) lastSrc[i] = (byte)src;
            if (sort[i] == Armoured && !heavy) dmg *= 0.35f;
            if (sort[i] == Brute) dmg *= brute;
            if (burnFor > 0) burn[i] = Mathf.Max(burn[i], burnFor);
            if (sleep[i]) Wake(i, true);
            hp[i] -= dmg;
            if (hp[i] <= 0) { Kill(i, gore); return; }
            hitAt[i] = Time.time;
            if (lib == null || size[i] > 1.3f) return;
            // A hit that does not kill still shows: the body jerks, and a badly hurt runner goes lame.
            if (flinch[i] <= 0 && clipHit >= 0 && Rng.Sim.Value() < 0.45f) flinch[i] = Rng.Sim.Range(0.3f, 0.5f);
            if (!lame[i] && runner[i] && hp[i] < maxHp[i] * 0.55f && Rng.Sim.Value() < 0.6f)
            {
                lame[i] = true;
                spd[i] = clips[walkClip[i]].pace * size[i] * Rng.Sim.Range(1.2f, 1.6f);
            }
        }

        // Nearest zombie within range that the shooter can actually see. Returns -1 if none.
        public int FindNearest(float x, float z, float range, bool needSight)
        {
            int r = Mathf.CeilToInt(range / MapGrid.Cell);
            int cx = MapGrid.CX(x), cy = MapGrid.CY(z);
            float best = range * range;
            int bestI = -1;
            for (int y = Mathf.Max(0, cy - r); y <= Mathf.Min(N - 1, cy + r); y++)
            for (int xx = Mathf.Max(0, cx - r); xx <= Mathf.Min(N - 1, cx + r); xx++)
            {
                for (int j = head[y * N + xx]; j >= 0; j = next[j])
                {
                    if (j >= count) break;
                    float dx = px[j] - x, dz = pz[j] - z;
                    float d = dx * dx + dz * dz;
                    if (d >= best) continue;
                    if (needSight && !grid.LineOfSight(x, z, px[j], pz[j])) continue;
                    best = d;
                    bestI = j;
                }
            }
            return bestI;
        }

        // The wave's brute nearest a point, for the BREAKERS pin: a plain scan of the horde, twice a second.
        public bool NearestBrute(Vector3 to, out Vector3 at)
        {
            float bd = float.MaxValue;
            int bi = -1;
            for (int i = 0; i < count; i++)
            {
                if (sort[i] != Brute || sleep[i] || !fromWave[i]) continue;
                float d = (px[i] - to.x) * (px[i] - to.x) + (pz[i] - to.z) * (pz[i] - to.z);
                if (d < bd) { bd = d; bi = i; }
            }
            at = bi >= 0 ? new Vector3(px[bi], 0, pz[bi]) : Vector3.zero;
            return bi >= 0;
        }

        // The nearest awake body of the kinds in mask (bit per sort), walking the same grid buckets as FindNearest.
        public const int SniperPrey = 1 << Brute | 1 << Screamer | 1 << Thrower, GunnerPrey = 1 << Thrower;
        public int FindSpecial(float x, float z, float range, bool needSight, int mask)
        {
            int r = Mathf.CeilToInt(range / MapGrid.Cell);
            int cx = MapGrid.CX(x), cy = MapGrid.CY(z);
            float best = range * range;
            int bestI = -1;
            for (int y = Mathf.Max(0, cy - r); y <= Mathf.Min(N - 1, cy + r); y++)
            for (int xx = Mathf.Max(0, cx - r); xx <= Mathf.Min(N - 1, cx + r); xx++)
            {
                for (int j = head[y * N + xx]; j >= 0; j = next[j])
                {
                    if (j >= count) break;
                    if ((mask >> sort[j] & 1) == 0 || sleep[j]) continue;
                    float dx = px[j] - x, dz = pz[j] - z;
                    float d = dx * dx + dz * dz;
                    if (d >= best) continue;
                    if (needSight && !grid.LineOfSight(x, z, px[j], pz[j])) continue;
                    best = d;
                    bestI = j;
                }
            }
            return bestI;
        }

        // most: hurt no more than that many, the nearest first (0: everyone inside). A shell's splash is bounded so
        // a denser crowd does not make one shell worth more and more (Game.shellMost).
        public int DamageRadius(float x, float z, float radius, float dmg, float burnTime = 0, int most = 0)
        {
            int hit = 0;
            float r2 = radius * radius;
            if (most > 0 && most < capHit.Length && Inside(x, z, r2) > most) return DamageNearest(x, z, r2, dmg, burnTime, most);
            for (int i = count - 1; i >= 0; i--)
            {
                float dx = px[i] - x, dz = pz[i] - z;
                float d = dx * dx + dz * dz;
                if (d > r2) continue;
                hit++;
                Blasted(i, d, r2, dmg, burnTime, x, z);
            }
            return hit;
        }

        void Blasted(int i, float d, float r2, float dmg, float burnTime, float x, float z)
        {
            if (src > 0) lastSrc[i] = (byte)src;
            if (burnTime > 0) burn[i] = Mathf.Max(burn[i], burnTime);
            hp[i] -= dmg * (1f - 0.5f * d / r2);
            if (hp[i] <= 0) Kill(i, dmg < 500, CauseBlast, x, z);
            else if (flinch[i] <= 0) flinch[i] = 0.5f;
        }

        static readonly int[] capHit = new int[256];
        static readonly float[] capAt = new float[256];

        int Inside(float x, float z, float r2)
        {
            int n = 0;
            for (int i = 0; i < count; i++)
            {
                float dx = px[i] - x, dz = pz[i] - z;
                if (dx * dx + dz * dz <= r2) n++;
            }
            return n;
        }

        // The `most` nearest inside the circle, kept nearest first as they are found (of two at one distance the lower
        // place in the horde), then hurt from the highest place down, as a kill moves the last body into its hole.
        int DamageNearest(float x, float z, float r2, float dmg, float burnTime, int most)
        {
            int n = 0;
            for (int i = 0; i < count; i++)
            {
                float dx = px[i] - x, dz = pz[i] - z;
                float d = dx * dx + dz * dz;
                if (d > r2 || n == most && d >= capAt[n - 1]) continue;
                int b = n < most ? n++ : n - 1;
                while (b > 0 && capAt[b - 1] > d) { capAt[b] = capAt[b - 1]; capHit[b] = capHit[b - 1]; b--; }
                capAt[b] = d;
                capHit[b] = i;
            }
            System.Array.Sort(capHit, 0, n);
            for (int k = n - 1; k >= 0; k--)
            {
                int i = capHit[k];
                float dx = px[i] - x, dz = pz[i] - z;
                Blasted(i, dx * dx + dz * dz, r2, dmg, burnTime, x, z);
            }
            return n;
        }

        // Everything inside a box on the ground, for a building coming down on top of them.
        public int DamageBox(float x0, float z0, float x1, float z1, float dmg)
        {
            int hit = 0;
            float cx = (x0 + x1) * 0.5f, cz = (z0 + z1) * 0.5f;
            for (int i = count - 1; i >= 0; i--)
            {
                if (px[i] < x0 || px[i] > x1 || pz[i] < z0 || pz[i] > z1) continue;
                hit++;
                if (src > 0) lastSrc[i] = (byte)src;
                hp[i] -= dmg;
                if (hp[i] <= 0) Kill(i, dmg < 500, CauseBlast, cx, cz);
                else if (flinch[i] <= 0) flinch[i] = 0.5f;
            }
            return hit;
        }

        // How many awake ones stand inside a box, looked up by the cells it covers.
        public int AwakeIn(float x0, float z0, float x1, float z1)
        {
            int n = 0;
            int ax = MapGrid.CX(x0), az = MapGrid.CY(z0), bx = MapGrid.CX(x1), bz = MapGrid.CY(z1);
            for (int y = az; y <= bz; y++)
            for (int x = ax; x <= bx; x++)
                for (int j = head[y * N + x]; j >= 0; j = next[j])
                {
                    if (j >= count) break;
                    if (!sleep[j] && px[j] >= x0 && px[j] <= x1 && pz[j] >= z0 && pz[j] <= z1) n++;
                }
            return n;
        }

        static readonly int[] lineHit = new int[64];
        static readonly float[] lineAt = new float[64];

        // The first n picked bodies put nearest first; two at the same distance keep the lower place in the horde
        // first, so the order never depends on how a library sort happens to break a tie. No more than 60, so a
        // plain insertion is quick and makes no garbage.
        static void NearestFirst(int n)
        {
            for (int a = 1; a < n; a++)
            {
                float d = lineAt[a];
                int j = lineHit[a], b = a - 1;
                while (b >= 0 && (lineAt[b] > d || lineAt[b] == d && lineHit[b] > j)) { lineAt[b + 1] = lineAt[b]; lineHit[b + 1] = lineHit[b]; b--; }
                lineAt[b + 1] = d;
                lineHit[b + 1] = j;
            }
        }

        // A round that goes through the first few bodies along its path. `first` is always among them.
        public void DamageLine(float x, float z, float dx, float dz, float length, float width, float dmg, int bodies, int first, bool heavy = false, float burnFor = 0f, float brute = 1f)
        {
            float m = Mathf.Sqrt(dx * dx + dz * dz);
            if (m < 1e-4f) return;
            dx /= m; dz /= m;
            int n = 0;
            int steps = Mathf.CeilToInt(length / MapGrid.Cell);
            int last = -1;
            for (int s = 0; s <= steps && n < 60; s++)
            {
                int c = MapGrid.CY(z + dz * s * MapGrid.Cell) * N + MapGrid.CX(x + dx * s * MapGrid.Cell);
                if (c == last) continue;
                last = c;
                for (int j = head[c]; j >= 0 && n < 60; j = next[j])
                {
                    if (j >= count) break;
                    float ox = px[j] - x, oz = pz[j] - z, along = ox * dx + oz * dz, side = Mathf.Abs(ox * dz - oz * dx);
                    if (j != first && (along < 0.4f || along > length || side > width * size[j])) continue;
                    lineHit[n] = j;
                    lineAt[n++] = along;
                }
            }
            NearestFirst(n);
            n = Mathf.Min(n, bodies);
            // Highest index first: a kill moves the last body into the hole it leaves.
            System.Array.Sort(lineHit, 0, n);
            for (int k = n - 1; k >= 0; k--) Damage(lineHit[k], dmg, true, heavy, burnFor, brute);
        }

        // A shotgun: the nearest few in a cone, hurt less with distance.
        public void DamageBlast(float x, float z, float dirX, float dirZ, float range, float cosHalf, float dmg, int most, float burnFor = 0)
        {
            int n = 0, r = Mathf.CeilToInt(range / MapGrid.Cell), cx = MapGrid.CX(x), cy = MapGrid.CY(z);
            float m = Mathf.Max(1e-4f, Mathf.Sqrt(dirX * dirX + dirZ * dirZ));
            dirX /= m; dirZ /= m;
            for (int y = Mathf.Max(0, cy - r); y <= Mathf.Min(N - 1, cy + r); y++)
            for (int xx = Mathf.Max(0, cx - r); xx <= Mathf.Min(N - 1, cx + r); xx++)
                for (int j = head[y * N + xx]; j >= 0 && n < 60; j = next[j])
                {
                    if (j >= count) break;
                    float ox = px[j] - x, oz = pz[j] - z, d = Mathf.Sqrt(ox * ox + oz * oz);
                    if (d > range || (ox * dirX + oz * dirZ) < cosHalf * d) continue;
                    lineHit[n] = j;
                    lineAt[n++] = d;
                }
            NearestFirst(n);
            n = Mathf.Min(n, most);
            System.Array.Sort(lineHit, 0, n);
            for (int k = n - 1; k >= 0; k--)
            {
                int j = lineHit[k];
                float ox = px[j] - x, oz = pz[j] - z, d = Mathf.Max(0.1f, Mathf.Sqrt(ox * ox + oz * oz));
                // Knocked back by the blast.
                float nx = px[j] + ox / d * 0.5f, nz = pz[j] + oz / d * 0.5f;
                if (grid.solid[MapGrid.CY(nz) * N + MapGrid.CX(nx)] == MapGrid.Open) { px[j] = nx; pz[j] = nz; }
                if (burnFor > 0) burn[j] = Mathf.Max(burn[j], burnFor);
                Damage(j, dmg * Mathf.Lerp(1.4f, 0.6f, d / range), true, d < 4f);
            }
        }

        // Flame: the nearest few in the cone take it and shield those behind them.
        public void DamageCone(float x, float z, float dirX, float dirZ, float range, float cosHalf, float dmg, float burnTime, int most)
        {
            float r2 = range * range;
            most = Mathf.Min(most, lineHit.Length);
            // The nearest `most` are kept as they are found, nearest first (of two at the same distance, the one
            // found first stays): no list of everything in the cone, and no sort.
            int n = 0;
            for (int i = count - 1; i >= 0; i--)
            {
                float dx = px[i] - x, dz = pz[i] - z;
                float d = dx * dx + dz * dz;
                if (d > r2 || d < 0.01f) continue;
                float inv = 1f / Mathf.Sqrt(d);
                if ((dx * dirX + dz * dirZ) * inv < cosHalf) continue;
                if (n == most && d >= lineAt[n - 1]) continue;
                int b = n < most ? n++ : n - 1;
                while (b > 0 && lineAt[b - 1] > d) { lineAt[b] = lineAt[b - 1]; lineHit[b] = lineHit[b - 1]; b--; }
                lineAt[b] = d;
                lineHit[b] = i;
            }
            // Highest first: killing one moves the last of the horde into its place.
            System.Array.Sort(lineHit, 0, n);
            for (int k = n - 1; k >= 0; k--)
            {
                int i = lineHit[k];
                if (src > 0) lastSrc[i] = (byte)src;
                burn[i] = Mathf.Max(burn[i], burnTime);
                hp[i] -= dmg;
                if (hp[i] <= 0) Kill(i, false, CauseFire);
            }
        }

        bool Passable(int c, bool over) { var k = grid.solid[c]; return k == MapGrid.Open || over && k == MapGrid.Built; }

        // Cost of the last frame in milliseconds, for tuning.
        public float msTick, msDraw;
        readonly System.Diagnostics.Stopwatch watch = new System.Diagnostics.Stopwatch();

        public void Tick(float dt)
        {
            watch.Restart();
            System.Array.Copy(px, wasX, count);
            System.Array.Copy(pz, wasZ, count);
            System.Array.Copy(face, wasFace, count);
            System.Array.Copy(lift, wasLift, count);
            for (int i = 0; i < head.Length; i++) head[i] = -1;
            System.Array.Clear(grid.crowd, 0, grid.crowd.Length);
            for (int i = 0; i < count; i++)
            {
                int c = MapGrid.CY(pz[i]) * N + MapGrid.CX(px[i]);
                if (grid.crowd[c] < 30) grid.crowd[c]++;
                next[i] = head[c];
                head[c] = i;
            }

            tickNo++;
            game.LaserTickStart();
            var heard = game.noise;
            if (heard.Count > 0)
            {
                for (int i = 0; i < count; i++)
                {
                    if (!sleep[i]) continue;
                    for (int k = 0; k < heard.Count; k++)
                    {
                        var n = heard[k];
                        float dx = px[i] - n.x, dz = pz[i] - n.y;
                        if (dx * dx + dz * dz < n.z * n.z) { sleep[i] = false; break; }
                    }
                }
                heard.Clear();
            }

            var zones = game.fireZones;
            float lim = MapGrid.Half - 0.6f;
            bool anim = lib != null;
            float blendStep = dt / 0.22f, rateEase = 1f - Mathf.Exp(-dt * 9f);
            bool straggle = game.Straggling, cull = game.CullDozers;
            hunters = 0;
            stepping = true;
            for (int i = count - 1; i >= 0; i--)
            {
                float x = px[i], z = pz[i];
                int cx = MapGrid.CX(x), cy = MapGrid.CY(z);
                int ci = cy * N + cx;
                // Shut inside something solid (a building put down over a sleeper): out onto the nearest open ground.
                if (climb[i] <= 0 && grid.solid[ci] != MapGrid.Open)
                {
                    int o = grid.NearestOpen(cx, cy, 8);
                    if (o >= 0)
                    {
                        Vector3 q = MapGrid.Center(o);
                        x = px[i] = q.x; z = pz[i] = q.z;
                        cx = o % N; cy = o / N; ci = o;
                        unstuck++;
                    }
                }

                if (burn[i] > 0)
                {
                    burn[i] -= dt;
                    hp[i] -= 16f * dt;
                    if (Random.value < dt * 2.5f) game.fx.Flame(new Vector3(x, 0.7f, z), 1.0f);
                    if (hp[i] <= 0) { Kill(i, false, CauseFire); continue; }
                }
                for (int k = 0; k < zones.Count; k++)
                {
                    var fz = zones[k];
                    float fdx = x - fz.pos.x, fdz = z - fz.pos.z;
                    if (fdx * fdx + fdz * fdz < fz.radius * fz.radius) { burn[i] = 2.5f; if (fz.src > 0) lastSrc[i] = (byte)fz.src; break; }
                }

                if (rage[i] > 0) rage[i] -= dt;
                if (sort[i] == Screamer && anim && flinch[i] <= 0)
                {
                    scream[i] -= dt;
                    if (scream[i] <= 0 && grid.dist[ci] < 500)
                    {
                        // Stops, throws its head back, and everything round it comes on faster.
                        scream[i] = Rng.Sim.Range(7f, 10f);
                        flinch[i] = 1.5f;
                        SetClip(i, clipScream, false);
                        timeA[i] = 12f;
                        game.sfx.Scream(new Vector3(x, 0, z));
                        game.fx.ShockRing(new Vector3(x, 0.2f, z), 13f);
                        for (int oy = -6; oy <= 6; oy++)
                        for (int ox = -6; ox <= 6; ox++)
                        {
                            int xx = cx + ox, yy = cy + oy;
                            if (xx < 0 || yy < 0 || xx >= N || yy >= N) continue;
                            for (int j = head[yy * N + xx]; j >= 0; j = next[j]) { if (j >= count) break; rage[j] = 6f; }
                        }
                    }
                }
                if (sort[i] == Thrower && anim)
                {
                    // It throws at what it cannot reach (helicopters, men on roofs), and from SpitReach at men in the
                    // open and MG nests, over any wall: it stands and throws until they are gone. Above 50 it is winding up.
                    // INVASION: a Mooner. The wind-up is the same; what it lets go is a heavy beam (Game.FireLaser).
                    scream[i] -= dt;
                    if (scream[i] > 50f)
                    {
                        if (scream[i] < 100f)
                        {
                            float bearing = game.FireLaser(x, z, 1.9f * size[i], true);
                            if (!float.IsNaN(bearing)) face[i] = bearing;
                            scream[i] = Rng.Sim.Range(4f, 6.5f);
                            // Stands its ground till the next shot.
                            if (game.LaserMarkNear(x, z, true, out _)) flinch[i] = scream[i];
                        }
                    }
                    else if (scream[i] <= 0)
                    {
                        scream[i] = 0.8f;
                        Vector3 hp2;
                        if (game.CanLook && game.LaserMarkNear(x, z, true, out hp2))
                        {
                            face[i] = Mathf.Atan2(hp2.x - x, hp2.z - z) * Mathf.Rad2Deg;
                            flinch[i] = 0.9f;
                            scream[i] = 100.4f;
                            SetClip(i, atkClip[i], false);
                        }
                    }
                }
                else if (sort[i] == Gunner)
                {
                    // A Zapper: near the defence (the route map says so) it looks for a mark every 0.8 s, and with one
                    // in reach and in sight it stands and fires a bolt every gunEvery to gunEvery + gunEveryMore seconds.
                    scream[i] -= dt;
                    if (scream[i] <= 0)
                    {
                        scream[i] = 0.8f;
                        if (!sleep[i] && grid.dist[ci] < Game.gunLook && game.CanLook)
                        {
                            float bearing = game.FireLaser(x, z, 1.4f * size[i], false);
                            if (!float.IsNaN(bearing))
                            {
                                face[i] = bearing;
                                scream[i] = Game.gunEvery + Rng.Sim.Value() * Game.gunEveryMore;
                                flinch[i] = scream[i];
                                if (anim) SetClip(i, atkClip[i], false);
                            }
                        }
                    }
                }
                float slowF = 1f;
                if (grid.slow[ci] > 0)
                {
                    slowF = grid.slow[ci];
                    var ws = grid.structAt[ci];
                    hp[i] -= 5f * dt;
                    if (ws != null) game.DamageStructure(ws, 7f * dt);
                    if (hp[i] <= 0) { lastSrc[i] = Game.SrcWire; Kill(i, true); continue; }
                }

                float mx = 0, mz = 0;
                bool biting = false, dozing = sleep[i], steered = false;
                if (dozing && (i + tickNo) % 12 == 0 && game.AnyUnitWithin(x, z, 16f * game.sight)) { Wake(i, true); dozing = false; }
                // Strays, and a wave's stragglers once its main body is gone, hunt the men, not the buildings; after a
                // while with nobody to bite they doze off where they stand.
                bool hunt = !dozing && (straggle || !fromWave[i]);
                if (!hunt) lone[i] = 0;
                else if (lone[i] > HuntFor && climb[i] <= 0)
                {
                    if (cull && !game.Watched(x, z)) { culled++; Remove(i); continue; }
                    Doze(i); dozing = true; hunt = false;
                }
                if (hunt) hunters++;
                Unit prey = dozing ? null : game.UnitNear(x, z, 1.25f);
                if (hunt) lone[i] = prey != null ? 0f : lone[i] + dt;
                int[] field = hunt && grid.hunt[ci] != int.MaxValue ? grid.hunt : grid.dist;
                if (dozing)
                {
                    // Drifting about, or standing swaying.
                    wander[i] -= dt;
                    if (wander[i] <= 0)
                    {
                        wander[i] = Rng.Sim.Range(3f, 9f);
                        heading[i] = Rng.Sim.Value() < 0.35f ? float.NaN : Rng.Sim.Range(0f, 360f);
                    }
                    if (!float.IsNaN(heading[i]))
                    {
                        float a = heading[i] * Mathf.Deg2Rad;
                        mx = Mathf.Sin(a);
                        mz = Mathf.Cos(a);
                        int ahead = MapGrid.CY(z + mz * 1.5f) * N + MapGrid.CX(x + mx * 1.5f);
                        if (grid.solid[ahead] != MapGrid.Open) { heading[i] = Rng.Sim.Range(0f, 360f); mx = mz = 0; }
                    }
                }
                else if (prey != null)
                {
                    biting = true;
                    mx = prey.transform.position.x - x;
                    mz = prey.transform.position.z - z;
                    atk[i] -= dt;
                    if (atk[i] <= 0)
                    {
                        atk[i] = 0.75f + Rng.Sim.Value() * 0.35f;
                        prey.Damage((size[i] > 1.3f ? 34f : 12f) * (1f + game.wave * 0.04f) * Game.Endless(game.wave));
                        // A brute that got its teeth into a soldier was not stopped short (Game.ScoreKill).
                        if (sort[i] == Brute) touched[i] = true;
                        game.sfx.ZombieAttack(new Vector3(x, 0, z));
                    }
                }
                else if (grid.doorOf[ci] >= 0 && game.DoorBeaten(grid.doorOf[ci], 0f))
                {
                    // At the door of a building with people in it: beat it down.
                    var house = game.city.buildings[grid.doorOf[ci]];
                    biting = true;
                    mx = Mathf.Clamp(x, house.center.x - house.width * 0.5f, house.center.x + house.width * 0.5f) - x;
                    mz = Mathf.Clamp(z, house.center.z - house.depth * 0.5f, house.center.z + house.depth * 0.5f) - z;
                    atk[i] -= dt;
                    if (atk[i] <= 0)
                    {
                        atk[i] = 0.75f + Rng.Sim.Value() * 0.35f;
                        game.DoorBeaten(grid.doorOf[ci], size[i] > 1.3f ? 60f : 9f);
                        if (sort[i] == Brute) touched[i] = true;
                    }
                }
                else
                {
                    int ni = grid.FlowNextSpread(cx, cy, (int)(phase[i] * 977f) + cx * 31 + cy * 17, field);
                    if (ni >= 0)
                    {
                        Vector3 t = MapGrid.Center(ni);
                        mx = t.x - x;
                        mz = t.z - z;
                        if (grid.solid[ni] == MapGrid.Open)
                        {
                            // Each zombie aims for its own spot in the cell, not the dead centre.
                            mx += (phase[i] % 1f - 0.5f) * 1.6f;
                            mz += ((phase[i] * 7.31f) % 1f - 0.5f) * 1.6f;
                            if (runner[i] && !lame[i])
                            {
                                // A runner holds its line through the steps of the route (a quarter-second lag)
                                // instead of swinging from side to side over its feet from cell to cell.
                                float aim = Mathf.Atan2(mx, mz) * Mathf.Rad2Deg;
                                float st = float.IsNaN(steer[i]) ? face[i] : steer[i];
                                st += Mathf.DeltaAngle(st, aim) * (1f - Mathf.Exp(-dt * 4f));
                                steer[i] = st;
                                float l0 = Mathf.Sqrt(mx * mx + mz * mz);
                                mx = Mathf.Sin(st * Mathf.Deg2Rad) * l0;
                                mz = Mathf.Cos(st * Mathf.Deg2Rad) * l0;
                                steered = true;
                            }
                        }
                        if (grid.solid[ni] == MapGrid.Built && climb[i] <= 0)
                        {
                            float d2 = mx * mx + mz * mz;
                            // Packed in behind a wall, the ones at the back climb over the ones at the front.
                            // Walls and sandbags can be climbed; your buildings cannot.
                            // The Command Post cannot be climbed either (Game.postClimb 1: the old rule, it could).
                            var wall = grid.structAt[ni];
                            bool tall = wall != null && wall.works != null && (wall.type != StructType.HQ || Game.postClimb == 0);
                            if (!tall && d2 < 3.4f && sort[i] != Brute && size[i] < 1.3f && grid.crowd[ci] >= 4 && Rng.Sim.Value() < dt * 0.7f) climb[i] = 1.8f;
                            else if (d2 < 3.4f)
                            {
                                biting = true;
                                atk[i] -= dt;
                                if (atk[i] <= 0)
                                {
                                    atk[i] = 0.75f + Rng.Sim.Value() * 0.35f;
                                    var s = grid.structAt[ni];
                                    if (s != null) game.DamageStructure(s, size[i] > 1.3f ? Game.bruteBlow : game.WorksBite);
                                    if (sort[i] == Brute) touched[i] = true;
                                }
                            }
                        }
                    }
                }

                if (!steered) steer[i] = float.NaN;

                // The gait decides how fast this body can really go: a cycle only stretches so far before
                // the feet stop matching the ground.
                bool running = runner[i] && !lame[i];
                float natural = 1f, maxRate = 1f;
                int gait = 0;
                if (anim)
                {
                    gait = running ? runClip[i] : walkClip[i];
                    // Cadence is only how the cycle is played (below), not how fast the body may go.
                    natural = Mathf.Max(0.05f, clips[gait].pace * size[i] * stride[body[i]]);
                    maxRate = running ? 1.3f : 1.9f;
                }
                float len = Mathf.Sqrt(mx * mx + mz * mz);
                float vx = 0, vz = 0, want = 0;
                if (len > 0.001f)
                {
                    mx /= len;
                    mz /= len;
                    float heading = Mathf.Atan2(mx, mz) * Mathf.Rad2Deg;
                    // A spitter winding up or standing to throw keeps facing what it aims at.
                    if (sort[i] != Thrower && sort[i] != Gunner || flinch[i] <= 0) face[i] = Mathf.MoveTowardsAngle(face[i], heading, (running ? 300f : 200f) * dt);
                    if (dozing)
                    {
                        // A machine on patrol: it really walks its slow beat (SWARMED's sleepers only swayed on the spot,
                        // which on a robot read as running in place).
                        want = spd[i] * 0.22f;
                        if (anim) want = Mathf.Min(want, natural);
                        vx = mx * want;
                        vz = mz * want;
                    }
                    else if (!biting)
                    {
                        // Far from any defender the horde pushes harder, as far as its gait allows.
                        int far = grid.dist[ci];
                        float hurry = far > 320 && far != int.MaxValue ? Mathf.Lerp(1f, 1.45f, Mathf.Clamp01((far - 320) / 350f)) : 1f;
                        want = spd[i] * slowF * hurry * game.rush;
                        if (anim) want = Mathf.Min(want, natural * maxRate);
                        if (rage[i] > 0) want = Mathf.Min(want * 1.45f, natural * maxRate * 1.2f);
                        if (flinch[i] > 0) want *= sort[i] == Screamer || sort[i] == Thrower || sort[i] == Gunner ? 0f : 0.3f;
                        vx = mx * want;
                        vz = mz * want;
                    }
                }

                // Shoulder past the neighbours.
                int checks = 0;
                for (int oy = -1; oy <= 1 && checks < 14; oy++)
                {
                    int yy = cy + oy;
                    if (yy < 0 || yy >= N) continue;
                    for (int ox = -1; ox <= 1 && checks < 14; ox++)
                    {
                        int xx = cx + ox;
                        if (xx < 0 || xx >= N) continue;
                        for (int j = head[yy * N + xx]; j >= 0 && checks < 14; j = next[j])
                        {
                            if (j == i || j >= count) continue;
                            checks++;
                            float dx = x - px[j], dz = z - pz[j];
                            float d2 = dx * dx + dz * dz;
                            if (d2 > 0.2f || d2 < 0.0001f) continue;
                            float d = Mathf.Sqrt(d2);
                            float push = (0.447f - d) * 4f / d;
                            vx += dx * push;
                            vz += dz * push;
                        }
                    }
                }

                float nx = Mathf.Clamp(x + vx * dt, -lim, lim), nz = Mathf.Clamp(z + vz * dt, -lim, lim);
                float ox0 = x, oz0 = z;
                bool over = climb[i] > 0;
                if (over)
                {
                    // On top of the wall until clear of it.
                    climb[i] -= dt;
                    if (grid.solid[ci] == MapGrid.Built) climb[i] = Mathf.Max(climb[i], 0.15f);
                }
                // A step that changes both row and column needs one of the two cells beside it open: no squeezing
                // through the corner where two pieces of a slanted wall meet.
                int ncx = MapGrid.CX(nx), ncy = MapGrid.CY(nz);
                if (Passable(ncy * N + ncx, over) && (ncx == cx || ncy == cy || Passable(cy * N + ncx, over) || Passable(ncy * N + cx, over))) { x = nx; z = nz; }
                else if (Passable(cy * N + ncx, over)) x = nx;
                else if (Passable(ncy * N + cx, over)) z = nz;
                // Trying to go somewhere and getting nowhere: after a few seconds, and only out of sight, it is moved on.
                if (!dozing && !biting && !over && flinch[i] <= 0 && want > 0.4f)
                {
                    float got = dt > 0 ? Mathf.Sqrt((x - ox0) * (x - ox0) + (z - oz0) * (z - oz0)) / dt : want;
                    stuck[i] = got < want * 0.15f ? stuck[i] + dt : Mathf.Max(0f, stuck[i] - dt * 2f);
                    if (stuck[i] > 4f)
                    {
                        if (game.Watched(x, z)) stuck[i] = 2f;
                        else if (Unstick(i, cx, cy, field)) { x = px[i]; z = pz[i]; }
                        else stuck[i] = 0f;
                    }
                }
                else if (!dozing) stuck[i] = Mathf.Max(0f, stuck[i] - dt);
                lift[i] = Mathf.MoveTowards(lift[i], over && grid.solid[MapGrid.CY(z) * N + MapGrid.CX(x)] == MapGrid.Built ? 1.05f : 0f, dt * 2.2f);
                px[i] = x;
                pz[i] = z;
                attacking[i] = biting;

                if (!anim) continue;
                // Animation: pick the clip for what the body is doing and play it at the speed it is
                // actually covering ground, so feet do not skate when the crowd jams.
                float targetRate;
                if (flinch[i] > 0)
                {
                    flinch[i] -= dt;
                    // A spitter keeps its throw through a hit; shot while running, it reels like the rest.
                    if (clipA[i] != clipHit && clipA[i] != clipScream && (sort[i] != Thrower && sort[i] != Gunner || clipA[i] != atkClip[i])) { SetClip(i, clipHit, false); timeA[i] = 3f; }
                    targetRate = 1.5f;
                    // A shooter holds its firing pose (drawn only: the clip's time is the picture's).
                    if ((sort[i] == Gunner || sort[i] == Thrower) && clipA[i] == atkClip[i] && aimRow != null)
                    {
                        timeA[i] = Mathf.MoveTowards(timeA[i], aimRow[clipA[i]], dt * fps * 2.5f);
                        targetRate = 0f;
                    }
                }
                else if (biting)
                {
                    SetClip(i, atkClip[i], false);
                    targetRate = 1.15f;
                }
                else if (dozing && clipSlump >= 0 && (float.IsNaN(heading[i]) || (dt > 0 && (x - ox0) * (x - ox0) + (z - oz0) * (z - oz0) < 0.0225f * dt * dt)))
                {
                    // Slumped where it stands: one bent frame, held, with a slow breath through it.
                    SetClip(i, clipSlump, false);
                    timeA[i] = Mathf.Clamp(clips[clipSlump].frames * slumpAt + Mathf.Sin(game.elapsed * 0.9f + phase[i]) * 0.7f, 0f, clips[clipSlump].frames - 1f);
                    rate[i] = targetRate = 0f;
                }
                else
                {
                    SetClip(i, gait, true);
                    float moved = dt > 0 ? Mathf.Sqrt((x - ox0) * (x - ox0) + (z - oz0) * (z - oz0)) / dt : 0f;
                    targetRate = Mathf.Clamp(moved / (natural * cadence[i]), running ? 0.45f : 0.35f, maxRate / cadence[i]);
                }
                rate[i] += (targetRate - rate[i]) * rateEase;
                var ca = clips[clipA[i]];
                float ta = timeA[i] + dt * fps * rate[i] * ca.rowRate;
                if (ca.loop) { if (ta >= ca.frames) ta -= ca.frames * Mathf.Floor(ta / ca.frames); }
                else if (ta > ca.frames) ta = ca.frames;
                timeA[i] = ta;
                if (fade[i] > 0)
                {
                    fade[i] -= blendStep;
                    var cb = clips[clipB[i]];
                    float tb = timeB[i] + dt * fps * rate[i] * cb.rowRate;
                    if (cb.loop) { if (tb >= cb.frames) tb -= cb.frames * Mathf.Floor(tb / cb.frames); }
                    else if (tb > cb.frames) tb = cb.frames;
                    timeB[i] = tb;
                }
            }

            stepping = false;
            // Bloaters that died this step burst now, and barrels bitten open go up, when nothing is walking the arrays.
            for (int guard = 0; (pops.Count > 0 || blasts.Count > 0) && guard < 60; guard++)
            {
                if (blasts.Count > 0)
                {
                    Vector3 b = blasts[blasts.Count - 1];
                    blasts.RemoveAt(blasts.Count - 1);
                    game.Explode(b);
                    continue;
                }
                Vector3 q = pops[pops.Count - 1];
                pops.RemoveAt(pops.Count - 1);
                game.Burst(q);
                DamageRadius(q.x, q.z, 3.6f, 70f);
            }
            awake = dormant = 0;
            for (int i = 0; i < count; i++) { if (sleep[i]) dormant++; else awake++; }
            // Added up over the frame's ticks (the game clears it each frame).
            msTick += (float)watch.Elapsed.TotalMilliseconds;
            groanTimer -= dt;
            if (groanTimer <= 0 && count > 0)
            {
                groanTimer = Mathf.Lerp(2.2f, 0.25f, Mathf.Clamp01(count / 900f)) * Random.Range(0.7f, 1.3f);
                int g = Random.Range(0, count);
                game.sfx.Groan(new Vector3(px[g], 0, pz[g]));
            }
        }

        // ---- drawn only ------------------------------------------------------------------------------------
        // The picture's own state beside the simulation's. Tick never reads it and Hash leaves it out; the simulated
        // positions stay where they are. offX/offZ: how far a body is drawn from where it really stands, so a crowd round
        // a man or a wall forms ranks instead of standing inside him and in each other (a tracer may end up to half a
        // metre from the body it hit). poseW/poseT: a pose played over the body's clip (a back rank reaching over the
        // front one), its weight and frame; poseT is below zero while unused.
        float[] offX = new float[ViewStart], offZ = new float[ViewStart], poseW = new float[ViewStart], poseT = new float[ViewStart];
        // This frame's scratch: where each body is drawn before its offset, the offset its rank asks for, and whether
        // it is in or beside the view.
        float[] drX = new float[ViewStart], drZ = new float[ViewStart], aimX = new float[ViewStart], aimZ = new float[ViewStart];
        // A biter's target and the front rank's radius, which no push may bring it inside (rimR 0: not biting).
        float[] rimX = new float[ViewStart], rimZ = new float[ViewStart], rimR = new float[ViewStart];
        bool[] seen = new bool[ViewStart], backRank = new bool[ViewStart];
        // Once the post has fallen and the ticks have stopped: how far each body has walked in the picture since (an
        // offset from where the last tick left it), the way it faces, and when it reached the post (0: still walking).
        float[] endX = new float[ViewStart], endZ = new float[ViewStart], endYaw = new float[ViewStart], endHold = new float[ViewStart];
        // After the end, the bodies the post's last blast throws down (EndBlast): when (on the end clock) and how far.
        float[] knockAt = new float[ViewStart], knockX = new float[ViewStart], knockZ = new float[ViewStart];
        // These are sized to the crowd there has been (doubling as it grows), not to Max: a few hundred kilobytes
        // fewer on a phone's web heap.
        const int ViewStart = 2048;

        void GrowView(int n)
        {
            int size = offX.Length;
            while (size < n) size *= 2;
            size = Mathf.Min(size, Max);
            if (size <= offX.Length) return;
            System.Array.Resize(ref offX, size); System.Array.Resize(ref offZ, size); System.Array.Resize(ref poseW, size); System.Array.Resize(ref poseT, size);
            System.Array.Resize(ref drX, size); System.Array.Resize(ref drZ, size); System.Array.Resize(ref aimX, size); System.Array.Resize(ref aimZ, size);
            System.Array.Resize(ref rimX, size); System.Array.Resize(ref rimZ, size); System.Array.Resize(ref rimR, size);
            System.Array.Resize(ref seen, size); System.Array.Resize(ref backRank, size);
            System.Array.Resize(ref endX, size); System.Array.Resize(ref endZ, size); System.Array.Resize(ref endYaw, size); System.Array.Resize(ref endHold, size);
            System.Array.Resize(ref knockAt, size); System.Array.Resize(ref knockX, size); System.Array.Resize(ref knockZ, size);
        }

        // Drawn only, once the run is over and the ticks have stopped: every body within r of p where the post went up
        // is knocked down and thrown back from it, the nearest first and furthest, and lies there with the dead.
        public void EndBlast(Vector3 p, float r)
        {
            if (lib == null || game == null || game.state != GameState.Ended) return;
            int n = Mathf.Min(count, knockAt.Length);
            float at = Mathf.Max(endClock, 0.001f);
            for (int i = 0; i < n; i++)
            {
                if (knockAt[i] > 0f) continue;
                float x = drX[i] + offX[i] + endX[i], z = drZ[i] + offZ[i] + endZ[i];
                float dx = x - p.x, dz = z - p.z, d = Mathf.Sqrt(dx * dx + dz * dz);
                if (d > r) continue;
                float fly = Mathf.Lerp(3.5f, 0.6f, d / r) * Random.Range(0.75f, 1.15f), ok = 0f;
                float ux = d > 0.05f ? dx / d : Random.Range(-1f, 1f), uz = d > 0.05f ? dz / d : Random.Range(-1f, 1f);
                for (float s = 0.5f; s <= fly + 0.01f; s += 0.5f)
                {
                    if (grid.solid[MapGrid.CY(z + uz * s) * N + MapGrid.CX(x + ux * s)] != MapGrid.Open) break;
                    ok = s;
                }
                knockAt[i] = at + d * 0.02f + Random.Range(0f, 0.08f);
                knockX[i] = ux * ok;
                knockZ[i] = uz * ok;
                endHold[i] = -1f;
            }
        }
        const int MaxBiters = 4096, MaxFoes = 256;
        readonly int[] biter = new int[MaxBiters], biterOrd = new int[MaxBiters];
        readonly long[] biterKey = new long[MaxBiters];
        readonly float[] biterCX = new float[MaxBiters], biterCZ = new float[MaxBiters], biterR0 = new float[MaxBiters], biterA = new float[MaxBiters];
        readonly float[] foeX = new float[MaxFoes], foeZ = new float[MaxFoes], foeR = new float[MaxFoes];
        // Men standing close together (within 2.5 m) are one thing to crowd round: the circle round all of them, so a
        // squad gets one ring two or three deep instead of one ring per man, each overlapping the next. foeG: a man's
        // group; grpX/grpZ/grpR: its circle. foeOrd: the men by x, for the keep-out pass.
        readonly int[] foeG = new int[MaxFoes], foeOrd = new int[MaxFoes];
        readonly float[] grpX = new float[MaxFoes], grpZ = new float[MaxFoes], grpR = new float[MaxFoes], grpN = new float[MaxFoes], foeSX = new float[MaxFoes];
        int foes;
        float drawnAt;
        // Hauling itself over a wall or sandbags, and reaching over the front rank: both fists forward. From climbFrom of
        // the way into the clip, at 0.8x over a wall and 0.7x in a back rank, leaning forward climbLean degrees at the top.
        public string climbName = "attack_slam";
        public float climbFrom = 0.1f, climbLean = 25f, reachLean = 8f;
        int clipClimb = -2;
        // Where a lean pivots: about the hips of a 1.78 m body.
        const float HipHeight = 0.95f;

        static bool OpenAt(MapGrid g, float x, float z) { return g.solid[MapGrid.CY(z) * N + MapGrid.CX(x)] == MapGrid.Open; }

        // Every frame, before drawing: where each body is drawn between ticks, and how the bodies at each target stand.
        // Biters are ranked by distance round what they bite (one of our men, or the wall cell beside them): the nth
        // stands no nearer than the ring that holds n bodies of `area` square metres each, so they form a ring two or
        // three deep; then neighbours that still overlap are pushed apart by up to 0.3 m. Only ever pushed out, never
        // into a wall or a building, and eased over about 0.3 s so a body slides to its place.
        void Arrange(float a, bool between, float x0, float x1, float z0, float z1, float dtv)
        {
            const float Margin = 3f;
            if (count > offX.Length) GrowView(count);
            float ease = 1f - Mathf.Exp(-dtv * 10f), poseRate = dtv * 3f;
            // Our men on the ground in or near the view: what the infected crowd round.
            foes = 0;
            var us = game.units;
            for (int k = 0; k < us.Count && foes < MaxFoes; k++)
            {
                var u = us[k];
                if (u == null || u.dead || u.Sheltered) continue;
                Vector3 p = u.Drawn;
                if (p.x < x0 - Margin || p.x > x1 + Margin || p.z < z0 - Margin || p.z > z1 + Margin) continue;
                foeX[foes] = p.x; foeZ[foes] = p.z; foeR[foes] = u.radius;
                foes++;
            }
            Group();

            int nb = 0;
            for (int i = 0; i < count; i++)
            {
                float x = px[i], z = pz[i];
                // Further than 3 m in a tick is a body put somewhere else (pulled out of a wall), not a step: no streak.
                float mx = x - wasX[i], mz = z - wasZ[i];
                if (between && mx * mx + mz * mz < 9f) { x = wasX[i] + mx * a; z = wasZ[i] + mz * a; }
                drX[i] = x; drZ[i] = z;
                aimX[i] = aimZ[i] = rimR[i] = 0f;
                backRank[i] = false;
                bool on = x >= x0 - Margin && x <= x1 + Margin && z >= z0 - Margin && z <= z1 + Margin;
                seen[i] = on;
                if (!on) { offX[i] = offZ[i] = poseW[i] = 0f; poseT[i] = -1f; continue; }
                if (!attacking[i] || lift[i] > 0.02f || nb >= MaxBiters) continue;
                // What it bites: the nearest of our men within reach, else the nearest wall, sandbag or door cell beside it.
                float cx = 0f, cz = 0f, r0 = 0f, area = 0f, best = float.MaxValue;
                int key = -1;
                for (int f = 0; f < foes; f++)
                {
                    float dx = x - foeX[f], dz = z - foeZ[f], d2 = dx * dx + dz * dz, reach = foeR[f] + 1.6f;
                    if (d2 >= reach * reach || d2 >= best) continue;
                    int g = foeG[f];
                    best = d2; key = N * N + g; cx = grpX[g]; cz = grpZ[g];
                    // A man's front rank stands at arm's length (round his squad's circle); a truck's (a long box in a
                    // circle) close in.
                    r0 = grpR[g] + (foeR[f] > 1f ? 0.2f : 0.5f); area = 0.42f;
                }
                if (key < 0)
                {
                    int gx = MapGrid.CX(x), gy = MapGrid.CY(z);
                    for (int oy = -1; oy <= 1; oy++)
                    for (int ox = -1; ox <= 1; ox++)
                    {
                        int xx = gx + ox, yy = gy + oy;
                        if ((ox | oy) == 0 || xx < 0 || yy < 0 || xx >= N || yy >= N) continue;
                        int c = yy * N + xx;
                        if (grid.solid[c] == MapGrid.Open) continue;
                        Vector3 cc = MapGrid.Center(xx, yy);
                        float dx = x - cc.x, dz = z - cc.z, d2 = dx * dx + dz * dz;
                        if (d2 >= 2.3f * 2.3f || d2 >= best) continue;
                        // Against a wall only the side it stands on is free: twice the ring for the same bodies.
                        best = d2; key = c; cx = cc.x; cz = cc.z;
                        r0 = MapGrid.Cell * 0.5f + 0.32f; area = 0.84f;
                    }
                    if (key < 0) continue;
                }
                biter[nb] = i;
                biterCX[nb] = cx; biterCZ[nb] = cz; biterR0[nb] = r0; biterA[nb] = area;
                biterKey[nb] = (long)key << 20 | (long)Mathf.Min(1048575, (int)(Mathf.Sqrt(best) * 10000f));
                biterOrd[nb] = nb;
                nb++;
            }

            // Nearest first at each target.
            if (nb > 1) System.Array.Sort(biterKey, biterOrd, 0, nb);
            long group = -1;
            int rank = 0;
            for (int k = 0; k < nb; k++)
            {
                long g = biterKey[k] >> 20;
                rank = g == group ? rank + 1 : 0;
                group = g;
                int e = biterOrd[k], i = biter[e];
                float r0 = biterR0[e], ring = Mathf.Sqrt(r0 * r0 + rank * biterA[e] / Mathf.PI);
                // Round our men the front rank is ragged, not a ruled circle: each body stands off by its own amount.
                if (g >= N * N) ring += ((seed[i] * 0.6180339f + i * 0.137f) % 1f) * 0.5f;
                float dx = drX[i] - biterCX[e], dz = drZ[i] - biterCZ[e], d = Mathf.Sqrt(dx * dx + dz * dz), ux, uz;
                if (d < 0.05f) { float ang = seed[i] * (Mathf.PI * 2f / 256f); ux = Mathf.Sin(ang); uz = Mathf.Cos(ang); }
                else { ux = dx / d; uz = dz / d; }
                float out1 = Mathf.Min(Mathf.Max(0f, ring - d), 2.2f);
                aimX[i] = ux * out1;
                aimZ[i] = uz * out1;
                backRank[i] = ring - r0 > 0.5f;
                rimX[i] = biterCX[e]; rimZ[i] = biterCZ[e]; rimR[i] = Mathf.Min(r0, d + out1);
            }

            // Push apart what still overlaps, against the bodies listed in its own cell (as the tick listed them) and the
            // three cells beside it nearest to it.
            for (int i = 0; i < count; i++)
            {
                if (!seen[i]) continue;
                float tx = 0f, tz = 0f;
                if (lift[i] <= 0.02f)
                {
                    float x = drX[i] + aimX[i], z = drZ[i] + aimZ[i];
                    float fx = (wasX[i] + MapGrid.Half) / MapGrid.Cell, fz = (wasZ[i] + MapGrid.Half) / MapGrid.Cell;
                    int gx = MapGrid.CX(wasX[i]), gy = MapGrid.CY(wasZ[i]);
                    int sx = fx - gx < 0.5f ? -1 : 1, sz = fz - gy < 0.5f ? -1 : 1;
                    float px0 = 0f, pz0 = 0f;
                    int checks = 0;
                    for (int q = 0; q < 4 && checks < 16; q++)
                    {
                        int xx = gx + ((q & 1) != 0 ? sx : 0), yy = gy + ((q & 2) != 0 ? sz : 0);
                        if (xx < 0 || yy < 0 || xx >= N || yy >= N) continue;
                        for (int j = head[yy * N + xx]; j >= 0 && checks < 16; j = next[j])
                        {
                            if (j >= count || j == i || !seen[j] || lift[j] > 0.02f) continue;
                            checks++;
                            float dx = x - (drX[j] + aimX[j]), dz = z - (drZ[j] + aimZ[j]);
                            float want = 0.29f * (size[i] + size[j]), d2 = dx * dx + dz * dz;
                            if (d2 >= want * want) continue;
                            float d = Mathf.Sqrt(d2), gap;
                            if (d < 0.01f)
                            {
                                // Standing on the same spot: the pair parts along a line of their own, opposite ways.
                                float ang = Mathf.Min(i, j) * 2.39996f + (i < j ? 0f : Mathf.PI);
                                dx = Mathf.Sin(ang); dz = Mathf.Cos(ang); gap = want;
                            }
                            else { dx /= d; dz /= d; gap = want - d; }
                            // Each of the pair moves half the overlap.
                            px0 += dx * gap * 0.5f;
                            pz0 += dz * gap * 0.5f;
                        }
                    }
                    float pl = px0 * px0 + pz0 * pz0;
                    if (pl > 0.09f) { float s = 0.3f / Mathf.Sqrt(pl); px0 *= s; pz0 *= s; }
                    tx = aimX[i] + px0; tz = aimZ[i] + pz0;
                    if (rimR[i] > 0f)
                    {
                        // Not pushed back inside the man or against the wall it bites.
                        float rx = drX[i] + tx - rimX[i], rz = drZ[i] + tz - rimZ[i], rd = Mathf.Sqrt(rx * rx + rz * rz);
                        if (rd < rimR[i] && rd > 0.01f) { float s = rimR[i] / rd - 1f; tx += rx * s; tz += rz * s; }
                    }
                    // Never drawn inside one of our men: out to arm's length of each (biting or not).
                    KeepOut(i, ref tx, ref tz);
                    // Never drawn inside a wall or a building.
                    if ((tx != 0f || tz != 0f) && !OpenAt(grid, drX[i] + tx, drZ[i] + tz))
                    {
                        tx *= 0.5f; tz *= 0.5f;
                        if (!OpenAt(grid, drX[i] + tx, drZ[i] + tz)) tx = tz = 0f;
                    }
                }
                offX[i] += (tx - offX[i]) * ease;
                offZ[i] += (tz - offZ[i]) * ease;
                poseW[i] = Mathf.MoveTowards(poseW[i], backRank[i] ? 1f : 0f, poseRate);
            }
        }

        // Groups the men in view: any two within 2.5 m of each other are in one group (trucks stay alone), and each
        // group's circle is its men's middle and the distance to its farthest man's edge. Also sorts the men by x.
        void Group()
        {
            for (int f = 0; f < foes; f++) foeG[f] = f;
            for (int a = 0; a < foes; a++)
            {
                if (foeR[a] > 1f) continue;
                for (int b = a + 1; b < foes; b++)
                {
                    if (foeR[b] > 1f) continue;
                    float dx = foeX[a] - foeX[b], dz = foeZ[a] - foeZ[b];
                    if (dx * dx + dz * dz > 2.5f * 2.5f) continue;
                    int ra = Root(a), rb = Root(b);
                    if (ra != rb) foeG[Mathf.Max(ra, rb)] = Mathf.Min(ra, rb);
                }
            }
            for (int f = 0; f < foes; f++) { foeG[f] = Root(f); grpX[f] = grpZ[f] = grpR[f] = grpN[f] = 0f; }
            for (int f = 0; f < foes; f++) { int g = foeG[f]; grpX[g] += foeX[f]; grpZ[g] += foeZ[f]; grpN[g] += 1f; }
            for (int f = 0; f < foes; f++) if (grpN[f] > 0f) { grpX[f] /= grpN[f]; grpZ[f] /= grpN[f]; }
            for (int f = 0; f < foes; f++)
            {
                int g = foeG[f];
                float dx = foeX[f] - grpX[g], dz = foeZ[f] - grpZ[g];
                grpR[g] = Mathf.Max(grpR[g], Mathf.Sqrt(dx * dx + dz * dz) + foeR[f]);
            }
            // By x, for KeepOut's search (a handful of men: insertion sort).
            for (int f = 0; f < foes; f++)
            {
                int k = f;
                while (k > 0 && foeSX[k - 1] > foeX[f]) { foeSX[k] = foeSX[k - 1]; foeOrd[k] = foeOrd[k - 1]; k--; }
                foeSX[k] = foeX[f]; foeOrd[k] = f;
            }
        }

        int Root(int f) { while (foeG[f] != f) f = foeG[f] = foeG[foeG[f]]; return f; }

        // Moves a body's drawn offset so it stands no nearer than arm's length (his radius + 0.45 m) to any man on
        // foot: straight out from him, along a line of its own if it stands on his very spot.
        void KeepOut(int i, ref float tx, ref float tz)
        {
            if (foes == 0) return;
            float x = drX[i] + tx, z = drZ[i] + tz;
            const float Reach = 1.0f;
            int lo = 0, hi = foes;
            while (lo < hi) { int mid = (lo + hi) >> 1; if (foeSX[mid] < x - Reach) lo = mid + 1; else hi = mid; }
            for (int k = lo; k < foes && foeSX[k] <= x + Reach; k++)
            {
                int f = foeOrd[k];
                if (foeR[f] > 1f) continue;
                float keep = foeR[f] + 0.45f, dx = x - foeX[f], dz = z - foeZ[f], d2 = dx * dx + dz * dz;
                if (d2 >= keep * keep) continue;
                float d = Mathf.Sqrt(d2);
                if (d < 0.01f) { float ang = seed[i] * (Mathf.PI * 2f / 256f); tx += Mathf.Sin(ang) * keep; tz += Mathf.Cos(ang) * keep; }
                else { float push = (keep - d) / d; tx += dx * push; tz += dz * push; }
                x = drX[i] + tx; z = drZ[i] + tz;
            }
        }

        // As Add, leaning forward pitchDeg about the hips: a body hauling itself over a wall, or reaching over another.
        void AddLean(int bodyIndex, int lod, float x, float y, float z, float yawDeg, float pitchDeg, float scale, Vector4 anim, Vector4 tint)
        {
            var b = buckets[bodyIndex * 4 + lod];
            int ci = b.n / ChunkSize, k = b.n % ChunkSize;
            if (ci == b.chunks.Count) b.chunks.Add(new Chunk());
            var ch = b.chunks[ci];
            float r = yawDeg * Mathf.Deg2Rad, s = Mathf.Sin(r), c = Mathf.Cos(r);
            float p = pitchDeg * Mathf.Deg2Rad, sp = Mathf.Sin(p), cp = Mathf.Cos(p), h = HipHeight * scale;
            Matrix4x4 m = default;
            m.m00 = c * scale; m.m01 = s * sp * scale; m.m02 = s * cp * scale; m.m03 = x - h * s * sp;
            m.m11 = cp * scale; m.m12 = -sp * scale; m.m13 = y + h * (1f - cp);
            m.m20 = -s * scale; m.m21 = c * sp * scale; m.m22 = c * cp * scale; m.m23 = z - h * c * sp;
            m.m33 = 1f;
            ch.m[k] = m;
            ch.anim[k] = anim;
            ch.tint[k] = tint;
            b.n++;
        }

        void Add(int bodyIndex, int lod, float x, float z, float yawDeg, float scale, Vector4 anim, Vector4 tint, float y = 0f)
        {
            var b = buckets[bodyIndex * 4 + lod];
            int ci = b.n / ChunkSize, k = b.n % ChunkSize;
            if (ci == b.chunks.Count) b.chunks.Add(new Chunk());
            var ch = b.chunks[ci];
            float r = yawDeg * Mathf.Deg2Rad, s = Mathf.Sin(r) * scale, c = Mathf.Cos(r) * scale;
            Matrix4x4 m = default;
            m.m00 = c; m.m02 = s; m.m03 = x;
            m.m11 = scale;
            m.m13 = y;
            m.m20 = -s; m.m22 = c; m.m23 = z;
            m.m33 = 1f;
            ch.m[k] = m;
            ch.anim[k] = anim;
            ch.tint[k] = tint;
            b.n++;
        }

        Vector4 Coat(int i, Vector4 t)
        {
            switch (sort[i])
            {
                case Bloater: return new Vector4(t.x * 0.75f, t.y * 1.25f, t.z * 0.5f, t.w);
                case Armoured: return new Vector4(t.x * 0.55f, t.y * 0.62f, t.z * 0.8f, t.w);
                case Thrower: return new Vector4(t.x * 1.15f, t.y * 0.8f, t.z * 0.6f, t.w);
                case Gunner: return new Vector4(t.x * 0.9f, t.y * 0.95f, t.z * 1.05f, t.w);
                case Screamer: return new Vector4(t.x * 2.0f, t.y * 1.75f, t.z * 1.7f, t.w);
            }
            return rage[i] > 0 ? new Vector4(t.x * 1.35f, t.y * 0.85f, t.z * 0.8f, t.w) : t;
        }

        // What each body was turned in: one of a few grimy dyes, and how dark it has got. The shader (CrowdDress in
        // CrowdSkin.hlsl) lays the dye's colour in full on the pale parts of a body (white shirts, grey coats) and
        // mostly only its brightness on skin and on clothes that already have a colour, so the one baked white shirt
        // is khaki on one body and slate or rust on the next, and a crowd seen from the play camera is mottled instead
        // of one pale mass. From the body's own view-only seed, so its corpse keeps the same clothes.
        static readonly Vector3[] dyes =
        {
            // INVASION: the same seed picks a finish of the metal instead of a grimy dye: bright chrome, cool steel,
            // warm brass-tinted steel, gunmetal, blued steel, dusty, scorched and pale titanium.
            new Vector3(1.00f, 1.00f, 1.00f),
            new Vector3(0.86f, 0.92f, 1.02f),
            new Vector3(1.04f, 0.95f, 0.82f),
            new Vector3(0.70f, 0.72f, 0.76f),
            new Vector3(0.78f, 0.86f, 1.06f),
            new Vector3(0.95f, 0.90f, 0.82f),
            new Vector3(0.62f, 0.60f, 0.58f),
            new Vector3(1.06f, 1.05f, 1.00f),
        };

        // plain: false for the specials, whose coats (Coat) are their colour: only the brightness varies on them.
        static Vector4 TintFor(byte s, float burning, bool plain = true)
        {
            float v = 0.72f + (s & 15) * (0.32f / 15f);
            if (!plain) { v = 0.86f + (s & 15) * (0.18f / 15f); return new Vector4(v, v, v, burning); }
            Vector3 d = dyes[(s >> 4) & 7];
            return new Vector4(d.x * v, d.y * v, d.z * v, burning);
        }

        // Where a clip stood `rows` of playing ago: a loop wraps, a one-shot that has reached its end stays there.
        static float Earlier(float t, float rows, CrowdClip c)
        {
            if (c.loop) { t -= rows * c.rowRate; return t < 0 ? t + c.frames : t; }
            return t >= c.frames ? t : Mathf.Max(0f, t - rows * c.rowRate);
        }

        // As Earlier, the other way: where a clip will stand `rows` of playing on.
        static float Later(float t, float rows, CrowdClip c)
        {
            t += rows * c.rowRate;
            if (c.loop) return t >= c.frames ? t - c.frames * Mathf.Floor(t / c.frames) : t;
            return Mathf.Min(t, c.frames);
        }

        // The dead of a wave lie until it is over, then sink CorpseAfter seconds later, a few at a time rather than all
        // on one frame. Read from the game's wave flag; nothing simulated is written.
        void WaveSweep()
        {
            bool on = game.waveActive;
            if (sawWave && !on)
            {
                float at = game.elapsed + CorpseAfter;
                for (int k = 0; k < corpseCount; k++)
                    if (float.IsPositiveInfinity(cSinkAt[k])) cSinkAt[k] = at + Random.value * CorpseStagger;
            }
            sawWave = on;
        }

        // ---- a brute's health bar ----------------------------------------------------------------------

        // Over a hurt brute, a bar facing the camera like a soldier's: what a burst did to it shows. Drawn only, from
        // the tick's health: two instanced draws (the dark back, the red that is left), gathered as the crowd is.
        const int MaxBars = 256;
        const float BarW = 1.7f, BarH = 0.2f;
        static readonly Matrix4x4[] barBack = new Matrix4x4[MaxBars], barFill = new Matrix4x4[MaxBars];
        static Material barBackMat, barFillMat;
        int bars;
        Quaternion barFace;
        Vector3 barRight, barToward;

        void BruteBar(float x, float y, float z, float s, float k)
        {
            if (bars >= MaxBars) return;
            if (bars == 0)
            {
                var ct = game.cam.transform;
                barFace = ct.rotation;
                barRight = ct.right;
                barToward = -ct.forward;
            }
            // Above the head: a brute stands about two metres tall at size 1.
            var at = new Vector3(x, y + 2.15f * s + 0.45f, z);
            float w = BarW * Mathf.Clamp01(k);
            barBack[bars] = Matrix4x4.TRS(at - barToward * 0.02f, barFace, new Vector3(BarW + 0.1f, BarH + 0.08f, 0.02f));
            barFill[bars] = Matrix4x4.TRS(at - barRight * ((BarW - w) * 0.5f), barFace, new Vector3(Mathf.Max(0.001f, w), BarH, 0.02f));
            bars++;
        }

        void DrawBruteBars()
        {
            int n = bars;
            bars = 0;
            if (n == 0 || game.meshCube == null) return;
            if (barBackMat == null) { barBackMat = Mats.Unlit(Palette.Shadow); barFillMat = Mats.Unlit(new Color(0.92f, 0.22f, 0.14f), 1.1f); }
            var rp = new RenderParams(barBackMat) { worldBounds = world, shadowCastingMode = ShadowCastingMode.Off, receiveShadows = false };
            Graphics.RenderMeshInstanced(rp, game.meshCube, 0, barBack, n);
            rp.material = barFillMat;
            Graphics.RenderMeshInstanced(rp, game.meshCube, 0, barFill, n);
        }

        // Clips a body travels in (walks and runs), for the walk on after the end.
        bool[] clipMoves;
        // The picture's own clock once the post has fallen (scaled time, so the slow motion slows it too); 0 before.
        float endClock;

        void LateUpdate()
        {
            if (game == null || Bench.Blind) return;
            WaveSweep();
            if (hidden) return;
            watch.Restart();
            // This frame's moment: a of the way through the last tick, so `back` seconds before where the tick left things.
            float a = game.Alpha, back = (1f - a) * Game.TickDt;
            // The run is over and the ticks have stopped, but the crowd does not freeze: it plays on, on its own clock.
            bool over = game.state == GameState.Ended || parade && game.state == GameState.Title;
            float endDt = over ? Time.deltaTime : 0f;
            bool endFirst = over && endClock == 0f;
            if (endFirst)
            {
                int n = Mathf.Min(count, endX.Length);
                System.Array.Clear(endX, 0, n); System.Array.Clear(endZ, 0, n); System.Array.Clear(endHold, 0, n); System.Array.Clear(knockAt, 0, n);
            }
            // Where the crowd closes in once the post is down: a loose ring round it, wider the more there are.
            float postX = game.hq != null ? game.hq.pos.x : 0f, postZ = game.hq != null ? game.hq.pos.z : 0f;
            float ringSpread = 4f + Mathf.Sqrt(count) * 0.14f;
            endClock = over ? endClock + endDt : 0f;
            bool between = a < 1f;
            float x0 = game.viewMin.x - 4, x1 = game.viewMax.x + 4, z0 = game.viewMin.y - 4, z1 = game.viewMax.y + 4;
            if (lib != null)
            {
                for (int b = 0; b < buckets.Length; b++) buckets[b].n = 0;
                Vector3 cp = game.cam.transform.position;
                float r0 = lod0Range * lod0Range, r1 = lod1Range * lod1Range, cy2 = cp.y * cp.y;
                int n0 = 0, n1 = 0, n2 = 0;
                // The picture's clock: stands still while the game is paused, as the ticks do.
                float shownAt = game.elapsed - back, dtv = Mathf.Clamp(shownAt - drawnAt, 0f, 0.1f);
                drawnAt = shownAt;
                if (clipClimb == -2) clipClimb = lib.Find(climbName);
                if (clipMoves == null)
                {
                    clipMoves = new bool[clips.Length];
                    for (int c = 0; c < clips.Length; c++) clipMoves[c] = clips[c].kind == "walk" || clips[c].kind == "run";
                }
                CrowdClip cl = clipClimb >= 0 ? clips[clipClimb] : null;
                Arrange(a, between, x0, x1, z0, z1, dtv);
                for (int i = 0; i < count; i++)
                {
                    if (!seen[i]) continue;
                    // Where Arrange put it: part-way between ticks, then moved to its place in the crowd.
                    float x = drX[i] + offX[i], z = drZ[i] + offZ[i];
                    float mx = px[i] - wasX[i], mz = pz[i] - wasZ[i];
                    bool blend = between && mx * mx + mz * mz < 9f;
                    if (x < x0 || x > x1 || z < z0 || z > z1) continue;
                    float dx = x - cp.x, dz = z - cp.z;
                    float d2 = dx * dx + dz * dz + cy2;
                    int lod;
                    if (d2 < r0 && n0 < max0) { lod = 0; n0++; }
                    else if (d2 < r1 && n1 < max1) { lod = 1; n1++; }
                    else { lod = 2; n2++; }
                    float f = fade[i] > 0 ? fade[i] * fade[i] * (3f - 2f * fade[i]) : 0f;
                    var ca = clips[clipA[i]];
                    var cb = clips[clipB[i]];
                    float ta = timeA[i], tb = timeB[i], yaw = face[i], y = lift[i];
                    if (blend)
                    {
                        // The walk as it was at this moment, so legs move every frame and not thirty times a second.
                        float rows = back * fps * rate[i];
                        ta = Earlier(ta, rows, ca);
                        if (f > 0) tb = Earlier(tb, rows, cb);
                        yaw = wasFace[i] + Mathf.DeltaAngle(wasFace[i], yaw) * a;
                        y = wasLift[i] + (y - wasLift[i]) * a;
                    }
                    int endAtk = -1;
                    float endBlend = 0f;
                    if (endClock > 0f)
                    {
                        // After the end: the clips play on, and a body that was walking turns in on the fallen post at its
                        // own pace and closes on it, to a place in a loose ring round it. There (or at the first wall or
                        // building in its way) it stops and claws at what is in front of it.
                        float rows = endClock * fps * rate[i];
                        ta = Later(ta, rows, ca);
                        if (f > 0) tb = Later(tb, rows, cb);
                        if (endFirst) endYaw[i] = yaw;
                        if (endHold[i] == 0f && clipMoves[clipA[i]] && !attacking[i])
                        {
                            // The title's crowd comes straight in from where it stands, to its own side of the ring.
                            float u = seed[i] * (1f / 255f), ang = parade ? Mathf.Atan2(pz[i] - postZ, px[i] - postX) + (u - 0.5f) * 0.6f : (seed[i] * 2.39996f + i * 0.7f);
                            float rr = (parade ? 26f : 4f) + ((u * 7.13f + i * 0.0137f) % 1f) * (parade ? 12f : ringSpread);
                            float cx = x + endX[i], cz = z + endZ[i];
                            float tx = postX + Mathf.Cos(ang) * rr - cx, tz = postZ + Mathf.Sin(ang) * rr - cz;
                            if (tx * tx + tz * tz < 0.5f) endHold[i] = endClock;
                            else if (endDt > 0f)
                            {
                                endYaw[i] = Mathf.MoveTowardsAngle(endYaw[i], Mathf.Atan2(tx, tz) * Mathf.Rad2Deg, 150f * endDt);
                                float r = endYaw[i] * Mathf.Deg2Rad, step = ca.pace * size[i] * rate[i] * endDt;
                                float nx = cx + Mathf.Sin(r) * step, nz = cz + Mathf.Cos(r) * step;
                                if (grid.solid[MapGrid.CY(nz) * N + MapGrid.CX(nx)] == MapGrid.Open) { endX[i] += nx - cx; endZ[i] += nz - cz; }
                                else endHold[i] = endClock;
                            }
                        }
                        // On the title a body that has clawed at the ring a while, and came from out of sight, sets off
                        // again from there (out of sight, so far out), and the street keeps filling.
                        if (parade && endHold[i] > 0f && endClock - endHold[i] > 14f)
                        {
                            float fx = px[i] - postX, fz = pz[i] - postZ;
                            if (fx * fx + fz * fz > 95f * 95f) { endX[i] = endZ[i] = endHold[i] = 0f; endYaw[i] = Mathf.Atan2(-fx, -fz) * Mathf.Rad2Deg; }
                        }
                        if (clipMoves[clipA[i]] && !attacking[i]) yaw = endYaw[i];
                        x += endX[i];
                        z += endZ[i];
                        if (endHold[i] > 0f && attackSet != null && attackSet.Length > 0)
                        {
                            endAtk = attackSet[seed[i] % attackSet.Length];
                            endBlend = Mathf.Clamp01((endClock - endHold[i]) / 0.35f);
                        }
                    }
                    var anim = new Vector4(ca.start + ta, cb.start + tb, f, Mathf.Clamp01(1f - hp[i] / maxHp[i]) * 0.9f);
                    if (endAtk >= 0)
                    {
                        // From its walk into a clawing loop over a third of a second (the cheapest level plays the first clip).
                        var ck = clips[endAtk];
                        float tk = Mathf.Repeat((seed[i] * 0.618034f % 1f) * ck.frames + (endClock - endHold[i]) * fps * rate[i] * ck.rowRate, ck.frames);
                        anim = endBlend >= 0.5f ? new Vector4(ck.start + tk, anim.x, 1f - endBlend, anim.w) : new Vector4(anim.x, ck.start + tk, endBlend, anim.w);
                    }
                    float lean = 0f;
                    if (cl != null)
                    {
                        // Lifted onto a wall and not biting: hauling itself over, both arms forward, leaning into it,
                        // instead of floating up with its walk. In a back rank: reaching over the front one.
                        bool hauling = !attacking[i] && y > 0.04f;
                        float w = hauling ? Mathf.Clamp01((y - 0.04f) / 0.36f) : poseW[i];
                        w = w * w * (3f - 2f * w);
                        if (w > 0.001f)
                        {
                            if (poseT[i] < 0f) poseT[i] = hauling ? cl.frames * climbFrom : (seed[i] * 0.618034f % 1f) * cl.frames;
                            float pt = poseT[i] + dtv * fps * (hauling ? 0.8f : 0.7f) * cl.rowRate;
                            if (pt >= cl.frames) pt -= cl.frames * Mathf.Floor(pt / cl.frames);
                            poseT[i] = pt;
                            // The larger part goes first: the cheapest detail level, and every body's shadow, play only
                            // the first clip, and take the pose once it outweighs the walk.
                            if (lod == 2) { if (w >= 0.5f) anim = new Vector4(cl.start + pt, cl.start + pt, 0f, anim.w); }
                            else if (w >= 0.5f) anim = new Vector4(cl.start + pt, anim.x, 1f - w, anim.w);
                            else anim = new Vector4(anim.x, cl.start + pt, w, anim.w);
                            lean = hauling ? climbLean * Mathf.Clamp01(y / 1.05f) : reachLean * w;
                        }
                        else poseT[i] = -1f;
                    }
                    var tint = Coat(i, TintFor(seed[i], burn[i] > 0 ? Mathf.Clamp01(burn[i]) : 0f, sort[i] == Plain || sort[i] == Brute));
                    // Just hit: a white flash for a tenth of a second (Crowd.shader reads an alpha over 2 as the flash).
                    float since = Time.time - hitAt[i];
                    if (since >= 0f && since < HitFlash) tint.w = 2f + (1f - since / HitFlash);
                    if (endClock > 0f && knockAt[i] > 0f && endClock >= knockAt[i])
                    {
                        // Caught by the post going up (EndBlast): thrown back from it on a short arc and left lying.
                        float kAge = endClock - knockAt[i], kp = Mathf.Clamp01(kAge / ThrowTime);
                        float kl = Mathf.Sqrt(knockX[i] * knockX[i] + knockZ[i] * knockZ[i]);
                        x += knockX[i] * kp;
                        z += knockZ[i] * kp;
                        y = Mathf.Min(1.4f, 0.4f * kl) * 4f * kp * (1f - kp);
                        yaw = kl > 0.01f ? Mathf.Atan2(-knockX[i], -knockZ[i]) * Mathf.Rad2Deg : yaw;
                        var cb2 = clips[deathBlown];
                        anim = new Vector4(cb2.start + Mathf.Min(cb2.frames, kAge * fps * 1.15f), anim.x, Mathf.Clamp01(1f - kAge / 0.16f), Mathf.Max(anim.w, 0.4f));
                        float st = Mathf.Clamp01((kAge - 1.2f) / 2.5f), keep = 1f - 0.45f * st;
                        tint.x *= keep * 0.8f; tint.y *= keep * 0.75f; tint.z *= keep * 0.72f;
                        lean = 0f;
                    }
                    if (lean > 0.5f) AddLean(body[i], lod, x, y, z, yaw, lean, size[i], anim, tint);
                    else Add(body[i], lod, x, z, yaw, size[i], anim, tint, y);
                    if (sort[i] == Brute && hp[i] < maxHp[i] && endClock <= 0f && game.spectre == null) BruteBar(x, y, z, size[i], hp[i] / maxHp[i]);
                }
                DrawBruteBars();

                // The dead fall and sink on the game's clock, so they hold still with it (and play on after the end).
                float now = game.elapsed - back + endClock;
                int t5 = Mathf.Clamp(tier, 0, 5);
                bool wholeWave = t5 < 5;
                // Past the tier's cap the oldest sink first: the CorpseBand oldest of those kept are on their way down.
                // A phone keeps fewer whatever its tier. The cap moves a few hundred a second, so a change of tier (or a
                // finger after the mouse) sinks the extra bodies rather than taking them off the screen at once.
                int capWant = Ui.Touch ? Mathf.Min(CorpseCap[t5], CorpseTouch) : CorpseCap[t5];
                corpseCapNow = Mathf.MoveTowards(corpseCapNow < 0f ? capWant : corpseCapNow, capWant, 400f * Time.unscaledDeltaTime);
                int excess = corpseCount - (int)corpseCapNow, oldest = corpseCount < MaxCorpses ? 0 : corpseHead;
                for (int k = 0; k < corpseCount; k++)
                {
                    float x = cX[k], z = cZ[k];
                    if (x < x0 - 5 || x > x1 + 5 || z < z0 - 5 || z > z1 + 5) continue;
                    float age = Mathf.Max(0f, now - cBirth[k]);
                    float sinkAt = wholeWave ? cSinkAt[k] : Mathf.Min(cSinkAt[k], cBirth[k] + CorpseKeep);
                    float sink = now > sinkAt ? (now - sinkAt) / CorpseSink : 0f;
                    if (excess > -CorpseBand)
                    {
                        int rank = k - oldest;
                        if (rank < 0) rank += MaxCorpses;
                        sink = Mathf.Max(sink, 1f - (rank - excess) / (float)CorpseBand);
                    }
                    if (sink >= 1f) continue;
                    float y = -0.9f * sink * sink;
                    if (cTX[k] != 0f || cTZ[k] != 0f)
                    {
                        // Thrown by a blast: out along the ground at an even pace, up and down on a parabola.
                        float p = Mathf.Clamp01(age / ThrowTime), len = Mathf.Sqrt(cTX[k] * cTX[k] + cTZ[k] * cTZ[k]);
                        x += cTX[k] * p;
                        z += cTZ[k] * p;
                        y += Mathf.Min(1.5f, 0.4f * len) * 4f * p * (1f - p);
                    }
                    float dx = x - cp.x, dz = z - cp.z;
                    float d2 = dx * dx + dz * dz + cy2;
                    int lod;
                    var c = clips[cClip[k]];
                    float played = (age + cLead[k]) * fps * 1.15f;
                    if (d2 < r0 && n0 < max0) { lod = 0; n0++; }
                    else if (d2 < r1 * 0.5f && n1 < max1) { lod = 1; n1++; }
                    else { lod = played > c.frames ? 3 : 2; n2++; }
                    float frame = Mathf.Min(c.frames * cEnd[k], played);
                    float f = Mathf.Clamp01(1f - age / 0.16f);
                    // Below zero: how cold the body has gone, for the thermal sight.
                    Vector4 tint = TintFor(cSeed[k], -Mathf.Clamp01(0.25f + age / 14f));
                    {
                        // Once it has come to rest a body goes dark and grey, so the dead sink into the ground the fight
                        // is on and the living (ours above all) stand out against them, at every height.
                        float st = Mathf.Clamp01((age - 1.2f) / 2.5f), lum = (tint.x + tint.y + tint.z) * (1f / 3f);
                        float keep = 1f - 0.45f * st, grey = 0.5f * st;
                        tint.x = (tint.x + (lum - tint.x) * grey) * keep;
                        tint.y = (tint.y + (lum - tint.y) * grey) * keep;
                        tint.z = (tint.z + (lum - tint.z) * grey) * keep;
                    }
                    if (cChar[k])
                    {
                        // Burnt bodies stay black; the embers die down over a few seconds.
                        tint.x *= 0.3f; tint.y *= 0.27f; tint.z *= 0.25f;
                        if (age < 5f) tint.w = Mathf.Clamp01(1f - age / 5f) * 0.35f;
                    }
                    Add(cBody[k], lod, x, z, cFace[k], cScale[k], new Vector4(c.start + frame, cFrom[k], f, cGore[k]), tint, y);
                }
                drawn0 = n0; drawn1 = n1; drawn2 = n2;

                // Past several thousand bodies on screen the far ones' shadows cost more than they add.
                bool farShadows = n2 < 9000 && shadows;
                for (int b = 0; b < buckets.Length; b++)
                {
                    var bk = buckets[b];
                    if (bk.n == 0) continue;
                    var bodyDef = lib.bodies[b / 4];
                    bool settled = b % 4 == 3;
                    int lod = Mathf.Min(b % 4, 2);
                    var rp = new RenderParams(bodyDef.mats[lod]) { worldBounds = world, receiveShadows = true, shadowCastingMode = lod == 2 && farShadows && !settled ? ShadowCastingMode.On : ShadowCastingMode.Off };
                    // Nearer bodies throw the shadow of the cheap mesh: nobody can tell, and it costs a tenth.
                    var sp = new RenderParams(bodyDef.mats[2]) { worldBounds = world, shadowCastingMode = ShadowCastingMode.ShadowsOnly };
                    for (int ci = 0, left = bk.n; left > 0; ci++, left -= ChunkSize)
                    {
                        var ch = bk.chunks[ci];
                        ch.block.SetVectorArray(AnimId, ch.anim);
                        ch.block.SetVectorArray(TintId, ch.tint);
                        rp.matProps = ch.block;
                        Graphics.RenderMeshInstanced(rp, bodyDef.lods[lod], 0, ch.m, Mathf.Min(ChunkSize, left));
                        if (lod == 2 || !shadows) continue;
                        sp.matProps = ch.block;
                        Graphics.RenderMeshInstanced(sp, bodyDef.lods[2], 0, ch.m, Mathf.Min(ChunkSize, left));
                    }
                }
            }

            msDraw = (float)watch.Elapsed.TotalMilliseconds;
            var flat = new RenderParams(bloodMat) { worldBounds = world, shadowCastingMode = ShadowCastingMode.Off, receiveShadows = true };
            for (int k = 0; k < blood.Length; k++)
            {
                if (bloodCount[k] == 0) continue;
                flat.material = bloodMats != null ? bloodMats[k] : k >= BloodPark ? bloodParkMat : bloodMat;
                Graphics.RenderMeshInstanced(flat, bloodMats != null ? decalQuad : splats[k % 3], 0, blood[k], bloodCount[k], 0);
            }
        }
    }
}
