using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

namespace Horde
{
    public enum GameState { Title, Playing, Paused, Ended }

    public class FireZone
    {
        public Vector3 pos;
        public float radius, life;
        // Who set it (Game.Src*): a body it sets burning is put down to them.
        public int src;
    }

    // Owns the run: builds the district, drives every system in a fixed order each tick, and
    // holds the rules (waves, supply, purchases, airstrikes, demolition, win and lose).
    public partial class Game : MonoBehaviour
    {
        public const int TotalWaves = 8, BasePop = 60;
        public int PopCap { get { return Classic ? BasePop + up.pop + 6 * Bases : ForceCap; } }
        public int Bases { get { int n = 0; foreach (var b in structures) if (b.type == StructType.Fob) n++; return n; } }
        public Structure arrival;          // the base reinforcements come in at
        public Spectre spectre;
        // The opening film while it runs: its events are part of the tick.
        public Intro film;
        public float spectreReady;
        // Each support call rearms only once it is over: the bombs have fallen, the gunship has gone, the gunner is out.
        public Gunship gunship;
        public bool airstrikeBusy;
        float speedWas = 1f;
        public static float payEarly = 1f, payLate = 3.5f, waveScale = 1f;
        // What a wave pays in kills, whatever its size: purseBase + purseStep a wave, shared over its bodies
        // (BALANCE_HARD E2). Strays and sleepers pay one supply for this many kills.
        public static float purseBase = 450f, purseStep = 130f, strayPer = 5f;
        // For the bench: 1 pays kills by the old rule (KillsPerSupply), to compare against the live game.
        public static int payOld;
        public static float nestDamage = 22f;
        // An MG nest is crewed: it takes this many places in the force while it stands. So is a mortar pit (BALANCE_HARD 4).
        public static int NestForce = 2, MortarForce = 2;
        // A mortar shell lands up to this share of its range off the aim: close in it is exact, at 60 m it scatters.
        // And the blast it makes: 5.5 m killed eleven a shell in the crowd at a wall, so two pits did the work of the army.
        public static float mortarSpread = 0.08f, mortarBlast = 3.5f;
        // A shell (hand grenade, launcher, mortar, rocket) hurts at most shellMost bodies, the nearest, from wave
        // shellCapFrom: one shell no longer grows in worth with the crowd's density and the research (RUNS_MUST_END
        // 6.4, item 5). 0: no cap.
        public static int shellMost = 40, shellCapFrom = 9;
        // 1: the old rule, the infected could climb onto the Command Post (and then stood on it doing nothing).
        public static int postClimb = 0;
        // Prices are static so the bench can sweep them (-tune lines like Game.CostFob=350).
        public static int CostNest = 220, CostSpectre = 500;
        public const float SpectreCooldown = 150f;
        public bool didSelect, didLine, didOccupy, didFortify, didCall;
        public readonly Upgrades up = new Upgrades();
        public List<Upgrades.Offer> offers = new List<Upgrades.Offer>();
        public int offersOwed;
        // Counts every new set of cards (drawn, drawn again, rerolled): a co-op Take or Reroll names the set it was for.
        public int offersDrawn;
        public float speed = 1f, gunshipReady;
        public static int CostGunship = 350;
        public const float GunshipCooldown = 75f;
        public static int HordeCap = 2600;
        public static int CostSandbag = 16, CostWire = 18, CostAirstrike = 150, CostSecure = 200, CostFob = 400, StartSupply = 400;
        // The sleeper goal the city fills back up to, by platform.
        public const int SleepersWeb = 260, SleepersDesktop = 420, LiveCapWeb = 2600, LiveCapDesktop = 15000;
        // Web limits (live cap, sleeper goal) everywhere when set: always in the browser, and in the bench unless -desktop.
        public static bool web;
        // The seed the next scene load builds its city from; 0 means a fresh one.
        public static int nextSeed;
        public int seed;
        public const float AirstrikeCooldown = 60f;
        // The wave curve, prices and clock are static so the bench can sweep them (-tune lines like Game.waveFirst=300).
        // Seconds to the first wave and between waves.
        public static float FirstWave = 45f, BreakTime = 30f;

        public MapGrid grid;
        public CityInfo city;
        public ZombieHorde horde;
        public Fx fx;
        public Sfx sfx;
        public CameraRig rig;
        public Hud hud;
        public RtsController ctrl;
        public Camera cam;
        public readonly List<Unit> units = new List<Unit>();
        public readonly List<Structure> structures = new List<Structure>();
        public readonly List<FireZone> fireZones = new List<FireZone>();
        public Structure hq;
        public Mesh meshRifle, meshFlamer, meshHumvee, meshTurret, meshCube, meshSandbag, meshWire;

        public GameState state = GameState.Title;
        // Only Earn and Spend change it, so the ledger always adds up.
        public int supply { get; private set; }
        public int wave, toSpawn, lost;
        public readonly Ledger ledger = new Ledger();
        public float waveTimer = 45f, elapsed, airstrikeReady;
        public bool waveActive, cutawayAll;
        public Vector2 viewMin, viewMax;

        readonly Unit[] unitCell = new Unit[MapGrid.N * MapGrid.N];
        readonly List<int> touched = new List<int>();
        readonly List<int> flowCells = new List<int>(), flowCosts = new List<int>();
        Transform world;
        float cardCarry, holdCarry;
        public float incomeRate;
        // Stragglers pick up the pace once a wave has stopped arriving, so waves end cleanly.
        public float rush = 1f;
        float flowTimer, sinceSpawn, hqAlarm;
        // The Command Post was hit in the last few seconds: the gunner's screen, where the field's alarms do not show, says so.
        public bool PostHit { get { return hqAlarm > 0; } }
        Material sandbagMat, wireMat;

        // Heads for the bench and the autopilot; otherwise the force everyone takes, men still in a queue included.
        public int Population { get { return Classic ? units.Count : ForceUsed; } }

        // The Last Stand card doubles damage with ten force or fewer in the field: men by the force each takes, and
        // crewed nests and pits; worked out once a tick. lastStandForce 0: the old count of units, whatever they were.
        public static int lastStandForce = 1;
        public bool LastStand { get; private set; }

        int FieldForce()
        {
            int n = 0;
            for (int i = 0; i < units.Count; i++) if (!units[i].dead) n += units[i].spec.force;
            for (int i = 0; i < structures.Count; i++)
            {
                var s = structures[i];
                if (s.dead) continue;
                if (s.type == StructType.Nest) n += NestForce;
                else if (s.type == StructType.Mortar) n += MortarForce;
            }
            return n;
        }

        void Awake()
        {
            // A browser paces its own frames; asking for sixty there makes them uneven.
            Application.targetFrameRate = Application.platform == RuntimePlatform.WebGLPlayer ? -1 : 60;
            var names = QualitySettings.names;
            for (int i = 0; i < names.Length; i++)
                if (names[i].ToLowerInvariant().Contains(Application.platform == RuntimePlatform.WebGLPlayer ? "mobile" : "pc")) QualitySettings.SetQualityLevel(i, true);
            var urp = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
            if (urp != null && Application.platform != RuntimePlatform.WebGLPlayer)
            {
                urp.shadowDistance = 280f;
                urp.shadowCascadeCount = 4;
                urp.mainLightShadowmapResolution = 4096;
                urp.msaaSampleCount = 4;
                urp.renderScale = 1f;
            }

            // The run's mode was set before this load (ranked, co-op or a replay from the page); one load only.
            mode = nextMode;
            nextMode = Mode.Solo;
            if (!Bench.Running) web = Application.platform == RuntimePlatform.WebGLPlayer || mode != Mode.Solo;
            HordeCap = web ? LiveCapWeb : LiveCapDesktop;
            Mats.Load();
            // A new city on every load unless a seed was asked for (the bench, and later ranked).
            seed = nextSeed != 0 ? nextSeed : Rng.Fresh();
            nextSeed = 0;
            Rng.Init(seed);
            supply = StartSupply;
            // For what is only looked at (scenery, effects): nothing in the simulation draws from UnityEngine.Random.
            Random.InitState(1337);
            meshCube = MeshGen.Cube();
            meshRifle = MeshGen.Soldier(false);
            meshFlamer = MeshGen.Soldier(true);
            meshHumvee = MeshGen.Vehicle(2.2f, 4.7f, 1.95f, true);
            meshTurret = MeshGen.Turret();
            meshSandbag = MeshGen.Sandbags();
            meshWire = MeshGen.Wire();
            sandbagMat = Mats.Lit(Palette.Sandbag, 0.03f);
            wireMat = Mats.Lit(Palette.Metal, 0.5f);

            SetupLighting();
            world = new GameObject("World").transform;
            grid = new MapGrid();
            city = CityBuilder.Build(grid, world, Rng.City);
            Ui.Boot();

            cam = Camera.main;
            sfx = Child<Sfx>("Sfx");
            rig = Child<CameraRig>("CameraFocus");
            fx = Child<Fx>("Fx");
            horde = Child<ZombieHorde>("Horde");
            hud = Child<Hud>("Hud");
            ctrl = Child<RtsController>("Controller");
            sfx.Init(this);
            rig.Init(this, cam);
            fx.Init(this);
            horde.Init(this);

            BuildHq();
            Vector3 hqPos = hq.pos;
            squads = 2;
            for (int i = 0; i < 8; i++) SpawnUnit(UnitType.Rifle, hqPos + new Vector3(-9f + (i / 4) * 9f + (i % 2) * 1.9f, 0, 9f + (i % 4 / 2) * 1.9f), 1 + i / 4);
            SpawnUnit(UnitType.Humvee, hqPos + new Vector3(9f, 0, 8f));
            rig.Focus(hqPos + new Vector3(0, 0, 8f), 95f);
            rig.drift = true;

            hud.Init(this);
            ctrl.Init(this);
            RebuildFlow();
            ComputeView();
            WebWarm.Begin(this);
            Listen();
            // A replay draws nothing: the camera is off. In software WebGL (SwiftShader, the verifier's fallback on a
            // machine without a GPU) one drawn frame took longer than the ticks run in it, and a replay crawled at a few
            // ticks a second, far under the server's budget. Nothing in the fight reads what the camera drew.
            if (mode == Mode.Replay) { LoadReplay(); ctrl.enabled = false; AudioListener.volume = 0; horde.hidden = true; if (cam != null) cam.enabled = false; }
            if (mode == Mode.Coop) hud.Roster(RosterText());
            if (Again && !Bench.Running) { Again = false; StartRun(); }
            Again = false;
        }

        T Child<T>(string n) where T : Component
        {
            var go = new GameObject(n);
            go.transform.SetParent(transform, false);
            return go.AddComponent<T>();
        }

        void SetupLighting()
        {
            // A low, warm sun with long shadows and a cool sky filling the shade: dark streets, bright figures.
            var env = EnvLibrary.Get();
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.66f, 0.68f, 0.74f) * 1.35f;
            RenderSettings.ambientEquatorColor = new Color(0.60f, 0.57f, 0.54f) * 1.1f;
            RenderSettings.ambientGroundColor = new Color(0.40f, 0.34f, 0.28f) * 0.7f;
            Shader.SetGlobalColor("_HordeSky", RenderSettings.ambientSkyColor);
            Shader.SetGlobalColor("_HordeEquator", RenderSettings.ambientEquatorColor);
            Shader.SetGlobalColor("_HordeGround", RenderSettings.ambientGroundColor);
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogColor = new Color(0.66f, 0.62f, 0.56f);
            RenderSettings.fogDensity = 0.0017f;
            var c = Camera.main;
            float sunYaw = -52f, sunPitch = 36f;
            if (env != null && env.skyMaterial != null)
            {
                var sky = new Material(env.skyMaterial);
                // Turn the sky so its sun sits where the light comes from.
                sky.SetFloat("_Rotation", Mathf.Repeat(env.skySunAzimuth - 90f - (sunYaw + 180f), 360f));
                sky.SetFloat("_Exposure", 0.85f);
                sky.SetColor("_Tint", new Color(0.56f, 0.52f, 0.48f, 1f));
                RenderSettings.skybox = sky;
                RenderSettings.defaultReflectionMode = DefaultReflectionMode.Custom;
                RenderSettings.customReflectionTexture = env.sky;
                RenderSettings.reflectionIntensity = 0.55f;
                c.clearFlags = CameraClearFlags.Skybox;
            }
            else
            {
                RenderSettings.skybox = null;
                c.clearFlags = CameraClearFlags.SolidColor;
            }
            c.backgroundColor = RenderSettings.fogColor;
            var data = c.GetUniversalAdditionalCameraData();
            data.renderPostProcessing = true;
            Light sun = null;
            foreach (var l in FindObjectsByType<Light>(FindObjectsSortMode.None))
                if (l.type == LightType.Directional) sun = l;
            if (sun == null)
            {
                sun = new GameObject("Sun").AddComponent<Light>();
                sun.type = LightType.Directional;
            }
            sun.color = new Color(1f, 0.94f, 0.87f);
            sun.intensity = 2.3f;
            sun.shadows = LightShadows.Soft;
            sun.shadowStrength = 0.9f;
            sun.transform.rotation = Quaternion.Euler(sunPitch, sunYaw, 0);
            RenderSettings.sun = sun;

            // Grade: filmic contrast, a little warmth, grain kept light.
            var vol = FindFirstObjectByType<Volume>();
            if (vol != null)
            {
                var prof = vol.profile;
                if (prof.TryGet<ColorAdjustments>(out var ca))
                {
                    ca.postExposure.Override(0.82f);
                    ca.contrast.Override(12f);
                    ca.saturation.Override(2f);
                }
                if (prof.TryGet<WhiteBalance>(out var wb)) wb.temperature.Override(3f);
                if (prof.TryGet<Bloom>(out var bloom))
                {
                    // Limit the bloom input before downsampling. Stacked sparks should stay local.
                    bloom.clamp.Override(3.5f);
                    bloom.scatter.Override(.39f);
                    bloom.intensity.Override(.16f);
                    bloom.threshold.Override(1.15f);
                }
                if (prof.TryGet<Vignette>(out var vig)) vig.intensity.Override(0.14f);
                if (prof.TryGet<FilmGrain>(out var grain)) grain.intensity.Override(0.03f);
                if (prof.TryGet<ChromaticAberration>(out var chroma)) chroma.intensity.Override(0f);
            }
        }

        void BuildHq()
        {
            hq = new Structure { id = ++structIds, type = StructType.HQ, maxHp = 4000, hp = 4000, pos = MapGrid.Center(city.hqX, city.hqY) };
            for (int dy = -1; dy <= 1; dy++)
            for (int dx = -2; dx <= 2; dx++)
            {
                int c = (city.hqY + dy) * MapGrid.N + city.hqX + dx;
                hq.cells.Add(c);
                grid.solid[c] = MapGrid.Built;
                grid.structAt[c] = hq;
            }
            var go = new GameObject("HQ");
            go.transform.SetParent(world, false);
            go.transform.position = hq.pos;
            hq.go = go;
            var tentPrefab = EnvLibrary.Model("tent_military");
            if (tentPrefab != null)
            {
                var tentGo = Instantiate(tentPrefab, go.transform);
                tentGo.transform.localRotation = Quaternion.Euler(0, 90, 0);
                tentGo.transform.localScale = Vector3.one * 1.12f;
            }
            else
            {
                var tent = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                Destroy(tent.GetComponent<Collider>());
                tent.transform.SetParent(go.transform, false);
                tent.transform.localRotation = Quaternion.Euler(0, 0, 90);
                tent.transform.localScale = new Vector3(5.6f, 4.6f, 5.6f);
                tent.GetComponent<MeshRenderer>().sharedMaterial = Mats.Lit(Palette.Tent, 0.1f);
            }
            var mb = new MeshBuilder();
            mb.Box(new Vector3(4.2f, 4.5f, 2.4f), new Vector3(0.12f, 9f, 0.12f), 1);
            mb.Box(new Vector3(4.2f, 8.4f, 2.4f), new Vector3(1.4f, 0.08f, 0.08f), 1);
            var props = new GameObject("Props");
            props.transform.SetParent(go.transform, false);
            props.AddComponent<MeshFilter>().sharedMesh = mb.Build("HqProps");
            props.AddComponent<MeshRenderer>().sharedMaterials = new[] { Mats.Lit(Palette.Metal, 0.4f), Mats.Lit(Palette.Metal, 0.4f) };
            System.Action<string, float, float, float, float> put = (m, x, z, yaw, y) =>
            {
                var pf = EnvLibrary.Model(m);
                if (pf == null) return;
                var o = Instantiate(pf, go.transform);
                o.transform.localPosition = new Vector3(x, y, z);
                o.transform.localRotation = Quaternion.Euler(0, yaw, 0);
                o.transform.localScale = Vector3.one * 1.1f;
            };
            put("wooden_military_crate", -6.0f, 2.0f, 12, 0); put("wooden_military_crate", -6.1f, 2.1f, 20, 0.5f); put("weapons_case", -6.2f, 0.9f, -8, 0);
            put("old_military_crate", -6.4f, -0.6f, 80, 0); put("portable_generator", 6.0f, -1.6f, 20, 0); put("barrel_03", 6.3f, 0.2f, 0, 0);
            put("barrel_03", 6.9f, 0.5f, 60, 0); put("propane_tank", 5.8f, 0.9f, 0, 0); put("weapons_case", 5.6f, 2.3f, 70, 0);
            var beacon = new GameObject("Beacon");
            beacon.transform.SetParent(go.transform, false);
            beacon.transform.localPosition = new Vector3(4.2f, 9.1f, 2.4f);
            beacon.transform.localScale = Vector3.one * 0.35f;
            beacon.AddComponent<MeshFilter>().sharedMesh = meshCube;
            var br = beacon.AddComponent<MeshRenderer>();
            br.sharedMaterial = Mats.Unlit(Palette.Danger, 1.6f);
            br.shadowCastingMode = ShadowCastingMode.Off;
            var lamp = new GameObject("Flood").AddComponent<Light>();
            lamp.transform.SetParent(go.transform, false);
            lamp.transform.localPosition = new Vector3(0, 6f, 5f);
            lamp.type = LightType.Point;
            lamp.color = Palette.WindowLit;
            lamp.range = 30f;
            lamp.intensity = 6f;
            lamp.shadows = LightShadows.None;
            // It trains riflemen one at a time, out of the north side.
            hq.works = new Works { spec = SiteSpec.Of(StructType.HQ), x0 = city.hqX - 2, y0 = city.hqY - 1, w = 5, h = 3, door = (city.hqY + 2) * MapGrid.N + city.hqX };
            structures.Add(hq);
        }

        int squads;
        // The last numbers given to a unit and to a structure (Unit.id, Structure.id).
        int unitIds, structIds;

        public Unit SpawnUnit(UnitType t, Vector3 pos, int squad = 0)
        {
            int c = grid.NearestOpen(MapGrid.CX(pos.x), MapGrid.CY(pos.z));
            if (c >= 0 && !grid.WalkableWorld(pos.x, pos.z)) pos = MapGrid.Center(c);
            var go = new GameObject(t.ToString());
            go.transform.SetParent(world, false);
            go.transform.position = new Vector3(pos.x, 0, pos.z);
            var u = go.AddComponent<Unit>();
            u.id = ++unitIds;
            u.Init(this, t);
            u.squad = squad > 0 ? squad : ++squads;
            units.Add(u);
            return u;
        }

        public bool GroundPoint(Vector2 screen, out Vector3 p)
        {
            Ray r = cam.ScreenPointToRay(screen);
            p = Vector3.zero;
            if (r.direction.y > -0.001f) return false;
            p = r.origin + r.direction * (-r.origin.y / r.direction.y);
            return true;
        }

        // Whether a ground point is on the map, not on the apron or the skyline past its edge. The pointer's test
        // only: the simulation never calls it.
        public static bool OnMap(Vector3 p) { return Mathf.Abs(p.x) < MapGrid.Half - 1f && Mathf.Abs(p.z) < MapGrid.Half - 1f; }

        void ComputeView()
        {
            Vector2 min = new Vector2(float.MaxValue, float.MaxValue), max = new Vector2(float.MinValue, float.MinValue);
            for (int i = 0; i < 4; i++)
            {
                Vector2 s = new Vector2(i % 2 == 0 ? 0 : Screen.width, i < 2 ? 0 : Screen.height);
                if (!GroundPoint(s, out Vector3 p)) { viewMin = new Vector2(-999, -999); viewMax = new Vector2(999, 999); return; }
                min = Vector2.Min(min, new Vector2(p.x, p.z));
                max = Vector2.Max(max, new Vector2(p.x, p.z));
            }
            viewMin = min;
            viewMax = max;
        }

        // ---- rules -------------------------------------------------------------------------

        public void StartRun()
        {
            if (state != GameState.Title || WebWarm.Busy) return;
            state = GameState.Playing;
            Back();
            Canon();
            waveTimer = FirstWave;
            System.Array.Clear(shellsBy, 0, shellsBy.Length);
            System.Array.Clear(shellKills, 0, shellKills.Length);
            OpenLedger();
            // Besides the seed, a run begins from the perks bought between runs and from whether the opening film
            // plays (it spawns and moves men and infected). Both are read once here and written on the run line.
            // Ranked, co-op and replays: none of the player's own perks, no film, no free rerolls (and no PlayerPrefs read).
            if (!Plain) Meta.Apply(this);
            freeRerolls = Plain ? 0 : Meta.FreeRerolls;
            bool film = !Plain && Intro.Wanted && !Bench.Running && !autopilot && Application.isPlaying;
            pending.Clear();
            runLog.Add("run seed=" + seed + " city=" + CityHash() + " web=" + (web ? 1 : 0) + " livecap=" + HordeCap + " bodycap=" + bodyCap + " sleepergoal=" + SleeperGoal + " twists=" + Bench.TwistMode + " perks=" + (Plain ? "-" : Meta.Ranks()) + " film=" + (film ? 1 : 0) + " mode=" + mode.ToString().ToLowerInvariant());
            rig.drift = false;
            rig.inputEnabled = true;
            // A phone starts closer in, so a soldier is more than a speck, with the post in the clear middle of the screen.
            rig.Home();
            // The view as the settings page left it (a phone has no T or Tab). Drawing only, nothing the fight reads.
            cutawayAll = PlayerPrefs.GetInt("cutaway", 0) == 1;
            if (!film) StreetPref();
            PlanWave();
            if (!Bench.On) SeedCity();
            hud.OnStateChanged();
            if (film) { Intro.Play(this); return; }
            sfx.Say("start");
            hud.Banner(L.T("HOLD THE CORDON"), L.T("Red marks show where they will come from. Dig in."), Palette.Accent, 3.5f);
        }

        // Street view, if the settings page has it on, once the run's own view is set (after the opening film).
        public void StreetPref()
        {
            if (!Bench.On && PlayerPrefs.GetInt("street", 0) == 1 && !rig.street) rig.ToggleStreet();
        }

        // The canonical start: everything the fight is decided from begins from the seed (and the perks and film
        // flag that StartRun records beside it), whatever the title screen, the browser's warm-up or an earlier run
        // in the same session did first. The dice start again, the clock is at zero, the horde is empty, and the men
        // and buildings already on the field are numbered afresh in the order they stand.
        void Canon()
        {
            Rng.Start(seed);
            Tick = 0;
            owed = 0;
            elapsed = 0;
            horde.Reset();
            boltsFired = boltsHit = boltsCovered = boltsTick = looksTick = 0;
            noise.Clear();
            bursts.Clear();
            killPay = strayPay = cardCarry = holdCarry = 0;
            flowTimer = sinceSpawn = hqAlarm = 0;
            ResetScore();
            kindTick = -1;
            unitIds = squads = 0;
            for (int i = 0; i < units.Count; i++)
            {
                units[i].id = ++unitIds;
                if (units[i].squad > squads) squads = units[i].squad;
                units[i].Fresh();
            }
            structIds = 0;
            for (int i = 0; i < structures.Count; i++) structures[i].id = ++structIds;
        }

        public void TogglePause()
        {
            // A replay has nobody to pause it: the server waits on its answer.
            if (mode == Mode.Replay) return;
            if (state == GameState.Playing) state = GameState.Paused;
            else if (state == GameState.Paused) state = GameState.Playing;
            else return;
            // Resumed by hand: whoever did that is at the window, whatever the browser last said.
            if (state == GameState.Playing) Back();
            Pace();
            sfx.Ui(sfx.click);
            // The opening film keeps the camera until it is over, also when it was paused and resumed part-way.
            rig.inputEnabled = state == GameState.Playing && !Held && spectre == null && !Intro.Running;
            if (spectre != null) Cursor.visible = state != GameState.Playing;
            hud.OnStateChanged();
        }

        // ---- the player has gone --------------------------------------------------------------------
        // The tab is hidden, the window has lost focus, or the phone is on its end behind the page's "turn your phone"
        // card: the run stops in the game's own pause and waits there for the player to resume it, and the sound goes
        // quiet until they are back. Runs with nobody at the window are never stopped: the bench, the autopilot, and a
        // browser driven by a script (?probe or ?nopause in the address). Not in the Editor either, where the Game
        // view loses focus every time another panel is clicked.
        bool awayTab, awayFocus, awaySleep;

        bool Unattended
        {
            get
            {
                if (Bench.On || Bench.Running || autopilot || mode == Mode.Coop || mode == Mode.Replay) return true;
                // A ranked run is paused like any other, whatever the address says: the pause is counted.
                if (Application.platform != RuntimePlatform.WebGLPlayer || mode == Mode.Ranked) return false;
                string url = Application.absoluteURL ?? "";
                return url.Contains("probe") || url.Contains("nopause");
            }
        }

        public void PauseIfPlaying()
        {
            if (Unattended) return;
            // A draft or the tech tree already holds the fight still; the AC-130 has its own pause.
            if (state == GameState.Playing && !Held) TogglePause();
        }

        void Gone()
        {
            Listen();
            if (Unattended) return;
            if (awayTab || awayFocus || awaySleep) PauseIfPlaying();
        }

        void Back()
        {
            awayTab = awayFocus = awaySleep = false;
            Listen();
        }

        // Heard or not, in one place: quiet while the player is away (but in the runs nobody watches) or has turned
        // the sound off (Sfx.Muted). A replay and the bench are never heard.
        public void Listen()
        {
            if (mode == Mode.Replay || Bench.On || Bench.Running) return;
            bool away = !Unattended && (awayTab || awayFocus || awaySleep);
            AudioListener.volume = away || Sfx.Muted ? 0f : 1f;
        }

        // From the page (Tools/web/page/index.html): "1" when the tab is hidden or the phone is turned on its end, "0" when back.
        // Hushed whoever plays, co-op too: a hidden tab draws no frames, so the volume above would not reach what is playing.
        public void Away(string on) { awayTab = on == "1"; Ui.Hush(awayTab); Gone(); }

        void OnApplicationFocus(bool has)
        {
            if (Application.isEditor || !has && Time.unscaledTime - Ui.FullAt < 1.5f) return;
            awayFocus = !has;
            Gone();
        }

        void OnApplicationPause(bool paused)
        {
            if (Application.isEditor) return;
            awaySleep = paused;
            Gone();
        }

        // Straight back into another run once the city is rebuilt.
        public static bool Again;

        public void Restart()
        {
            Time.timeScale = 1f;
            SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex);
        }

        void End(bool won)
        {
            if (!won) sfx.Say("fallen", 0f);
            if (state == GameState.Ended) return;
            state = GameState.Ended;
            Time.timeScale = 1f;
            rig.inputEnabled = false;
            ctrl.Cancel();
            if (won) sfx.Ui(sfx.win, 0.9f);
            CloseLedger();
            runLog.Add("ENDED wave=" + wave + " t=" + (int)elapsed + "s kills=" + horde.kills + " lost=" + lost + " units=" + units.Count + " | wl=" + (lost - botLostAt) + " works=" + (botWorksLost - botWorksAt) + " bldg=" + (botSitesLost - botSitesAt) + " near=" + (int)botNear);
            endCause = won ? "" : stopWhy ?? (gaveUp ? L.F("Left the run at wave {0}.", wave) : Cause());
            Bank();
            Finale(won);
        }

        // ---- the post falling (drawn only) ------------------------------------------------------------
        // The run is already over when this starts: the state, the bank and the run log are written. What is left is
        // the picture: a moment of slow motion, the camera pulled to the post, the post going down in fire and dust,
        // the siren, and only then the end panel, faded in. A key, a click or a tap goes straight to the panel. On the
        // unscaled clock (and Time.timeScale only, which nothing simulated reads once the ticks have stopped).
        const float FinaleSlow = 0.3f, FinaleSlowFor = 0.9f, FinaleRamp = 0.5f, FinalePanel = 2.6f;
        float finaleAt = -1f, finaleFall, finalePuff;
        bool finaleWon, finaleSet, finaleBoom, finaleSiren;
        GameObject finalePost;
        Vector3 finaleHome, finaleAxis, finaleScale;
        // Once it has gone up the post burns on behind the end panel: embers and a column of smoke until this time.
        float finaleBurnUntil = -1f, finaleBurnT;
        Quaternion finaleTurn;
        Light finaleLamp;
        float finaleLampWas;
        AudioClip finaleSirenClip;

        void Finale(bool won)
        {
            // The bench and a win (and a post with nothing drawn) go straight to the panel, as before.
            if (won || Bench.Running || Bench.Blind || hq == null || hq.go == null)
            {
                if (!won) sfx.Ui(sfx.lose, 0.9f);
                hud.ShowEnd(won);
                return;
            }
            finaleWon = won;
            finaleAt = Time.unscaledTime;
            finaleSet = finaleBoom = finaleSiren = false;
            finaleFall = finalePuff = 0f;
            finalePost = hq.go;
            finaleHome = finalePost.transform.position;
            finaleTurn = finalePost.transform.rotation;
            finaleScale = finalePost.transform.localScale;
            // It goes over away from the side the infected came in from (the nearest one), else any way.
            int z = horde.FindNearest(hq.pos.x, hq.pos.z, 30f, false);
            Vector3 away = z >= 0 ? new Vector3(hq.pos.x - horde.px[z], 0, hq.pos.z - horde.pz[z]) : Vector3.zero;
            if (away.sqrMagnitude < 0.01f) { Vector2 r = Random.insideUnitCircle.normalized; away = new Vector3(r.x, 0, r.y); }
            finaleAxis = Vector3.Cross(Vector3.up, away.normalized);
            finaleLamp = finalePost.GetComponentInChildren<Light>();
            finaleLampWas = finaleLamp != null ? finaleLamp.intensity : 0f;
            if (finaleSirenClip == null) finaleSirenClip = Resources.Load<AudioClip>("Audio/siren");
            Time.timeScale = FinaleSlow;
        }

        // Every frame from LateUpdate while the post is falling.
        void DrawFinale()
        {
            if (finaleAt < 0f) return;
            float u = Time.unscaledTime - finaleAt;
            // Under the AC-130's sight the gunner's screen closes first (Spectre ends itself on the next frame).
            if (!finaleSet)
            {
                if (spectre != null) return;
                finaleSet = true;
                hud.EndComing();
                if (rig.street) rig.ToggleStreet();
                rig.Focus(rig.transform.position, Ui.Compact ? 46f : 56f);
                rig.GlideBy(hq.pos + new Vector3(0, 0, 3f) - rig.transform.position, 1.1f);
                rig.Shake(1.1f, hq.pos);
                // The men at the post go down with it, and are left lying where they stood.
                var crew = finalePost != null ? finalePost.GetComponent<WorkRig>() : null;
                if (crew != null)
                {
                    foreach (var man in crew.crew)
                    {
                        if (man == null) continue;
                        man.transform.SetParent(world, true);
                        man.Die();
                    }
                    crew.crew.Clear();
                }
                if (sfx.collapse != null) sfx.Play(sfx.collapse, hq.pos, 1f, 0.8f);
            }
            // Slow, then back up to speed.
            Time.timeScale = u < FinaleSlowFor ? FinaleSlow : Mathf.Lerp(FinaleSlow, 1f, Mathf.Clamp01((u - FinaleSlowFor) / FinaleRamp));
            float dt = Time.deltaTime;
            finaleFall += dt;
            if (!finaleBoom && finaleFall > 0.5f)
            {
                // What was stored there goes up once the first fireball has thinned enough to see the post going over:
                // a second fireball, and the lamp and beacon go out.
                finaleBoom = true;
                fx.Explosion(hq.pos + Vector3.up * 1.5f, 6f);
                fx.Dust(hq.pos, 6f, 24, 6f, 3.5f);
                if (sfx.explosion != null) sfx.Play(sfx.explosion, hq.pos, 1f, 0.7f);
                var beacon = finalePost != null ? finalePost.transform.Find("Beacon") : null;
                if (beacon != null) beacon.gameObject.SetActive(false);
                // A burnt patch ten metres across, the tent charred, the infected beside it thrown down, and a fire
                // that keeps going behind the end panel.
                fx.Scorch(hq.pos, 11f);
                fx.Scorch(hq.pos + new Vector3(Random.Range(-2f, 2f), 0, Random.Range(-2f, 2f)), 7f);
                if (finalePost != null) WorksView.Char(finalePost);
                horde.EndBlast(hq.pos, 8.5f);
                finaleBurnUntil = Time.unscaledTime + 120f;
            }
            if (!finaleSiren && u > 1.0f)
            {
                finaleSiren = true;
                if (finaleSirenClip != null) sfx.Ui(finaleSirenClip, 0.45f, 0.8f);
            }
            if (finalePost != null)
            {
                // Caves in to about a third of its height and goes over a few degrees, slowly at first, then all at once,
                // with a little settle at the end.
                float k = Mathf.Clamp01((finaleFall - 0.05f) / 1.1f), e = k * k * (2.2f - 1.2f * k);
                finalePost.transform.SetPositionAndRotation(finaleHome + Vector3.down * 0.15f * e, Quaternion.AngleAxis(5f * e, finaleAxis) * finaleTurn);
                finalePost.transform.localScale = new Vector3(finaleScale.x * (1f + 0.06f * e), finaleScale.y * (1f - 0.65f * e), finaleScale.z * (1f + 0.06f * e));
                if (finaleLamp != null) finaleLamp.intensity = finaleLampWas * (1f - k) * (Random.value < 0.25f ? 0.3f : 1f);
                if ((finalePuff -= dt) <= 0f && k < 1f)
                {
                    finalePuff = 0.1f;
                    fx.Dust(hq.pos + new Vector3(Random.Range(-5f, 5f), Random.Range(0.3f, 3f), Random.Range(-3f, 3f)), 1.4f, 1, Random.Range(3.5f, 6f), Random.Range(2f, 3.2f));
                }
            }
            if (u > FinalePanel || u > 0.3f && SkipPressed()) FinaleDone();
        }

        static bool SkipPressed()
        {
            var k = UnityEngine.InputSystem.Keyboard.current;
            var m = UnityEngine.InputSystem.Mouse.current;
            var t = UnityEngine.InputSystem.Touchscreen.current;
            return k != null && k.anyKey.wasPressedThisFrame || m != null && (m.leftButton.wasPressedThisFrame || m.rightButton.wasPressedThisFrame)
                || t != null && t.primaryTouch.press.wasPressedThisFrame;
        }

        void FinaleDone()
        {
            finaleAt = -1f;
            Time.timeScale = 1f;
            if (finalePost != null)
            {
                finalePost.transform.SetPositionAndRotation(finaleHome + Vector3.down * 0.15f, Quaternion.AngleAxis(5f, finaleAxis) * finaleTurn);
                finalePost.transform.localScale = new Vector3(finaleScale.x * 1.06f, finaleScale.y * 0.35f, finaleScale.z * 1.06f);
            }
            if (finaleLamp != null) finaleLamp.intensity = 0f;
            sfx.Ui(sfx.lose, 0.9f);
            hud.ShowEnd(finaleWon);
        }

        // The run's commendations and its best wave, banked once: when the post falls, or when the run is left from
        // the pause menu. bestBefore is the best wave as it stood before this run counted.
        bool banked;
        public int bestBefore;
        public string endCause = "";

        public void Bank()
        {
            if (banked) return;
            banked = true;
            bestBefore = Meta.BestWave;
            earned = Meta.Award(this);
        }

        // Where the counts stood when the wave began (BeginWave), for what it has cost.
        int waveLostAt, waveWorksAt, waveSitesAt;

        // Why the post fell, in a line or two, from what is known at that moment: the side most of the infected round
        // the post are on, what the wave has cost, and supply that was never spent.
        string Cause()
        {
            string[] side = { L.N("NORTH"), L.N("EAST"), L.N("SOUTH"), L.N("WEST") };
            int[] by = new int[4];
            int near = 0;
            for (int i = 0; i < horde.count; i++)
            {
                if (horde.Asleep(i)) continue;
                var to = new Vector3(horde.px[i] - hq.pos.x, 0, horde.pz[i] - hq.pos.z);
                if (to.sqrMagnitude > 900f) continue;
                near++;
                by[System.Array.IndexOf(side, SideOf(to))]++;
            }
            int a = 0, b = -1;
            for (int i = 1; i < 4; i++) if (by[i] > by[a]) a = i;
            for (int i = 0; i < 4; i++) if (i != a && (b < 0 || by[i] > by[b])) b = i;
            var sb = new System.Text.StringBuilder();
            if (near == 0) sb.Append(L.T("The command post fell."));
            else if (by[a] >= near * 0.55f)
                sb.Append(L.P(near, "Overrun from the {1}: {0} machine at the post.", "Overrun from the {1}: {0} machines at the post.", L.T(side[a])));
            else if (by[a] + by[b] >= near * 0.8f)
                sb.Append(L.P(near, "Overrun from the {1} and {2}: {0} machine at the post.", "Overrun from the {1} and {2}: {0} machines at the post.", L.T(side[a]), L.T(side[b])));
            else sb.Append(L.P(near, "Overrun from every side: {0} machine at the post.", "Overrun from every side: {0} machines at the post."));
            if (wave > 0)
            {
                // The post itself has just been counted with the buildings (or, a forward base standing in for it, with the works).
                int men = lost - waveLostAt, works = botWorksLost - waveWorksAt - (hq.works == null ? 1 : 0), sites = botSitesLost - waveSitesAt - (hq.works != null ? 1 : 0);
                var parts = new List<string>();
                if (men > 0) parts.Add(L.P(men, "{0} soldier", "{0} troops"));
                if (works > 0) parts.Add(L.P(works, "{0} wall or gun", "{0} walls and guns"));
                if (sites > 0) parts.Add(L.P(sites, "{0} building", "{0} buildings"));
                if (parts.Count == 0) sb.Append("  ").Append(L.F("Nothing else was lost in wave {0}.", wave));
                else
                {
                    // "a, b and c": the last two joined by the language's "and".
                    string list = parts[parts.Count - 1];
                    if (parts.Count > 1) list = L.F("{0} and {1}", string.Join(", ", parts.GetRange(0, parts.Count - 1)), list);
                    sb.Append("  ").Append(waveActive ? L.F("Wave {0} cost you {1}.", wave, list) : L.F("Since wave {0} began you lost {1}.", wave, list));
                }
            }
            if (supply >= StartSupply / 2) sb.Append("  ").Append(L.F("{0} supply was never spent.", supply.ToString("N0", L.Fmt)));
            return sb.ToString();
        }

        // ---- the ledger: every supply in and out, by source and by sink ----------------------

        public void Earn(int n, Source from)
        {
            // Once the run is over the purse is closed: a gunship still circling must not move what was banked.
            if (n <= 0 || state == GameState.Ended) return;
            supply += n;
            ledger.In(from, n);
        }

        public bool Spend(int cost, Sink on)
        {
            if (supply < cost)
            {
                sfx.Ui(sfx.deny, 0.5f);
                sfx.Say("supply", 6f);
                hud.Toast(L.T("Not enough supply"));
                return false;
            }
            Debit(cost, on);
            return true;
        }

        // Paid without the refusal: the caller has already checked there is enough.
        void Debit(int cost, Sink on)
        {
            if (cost <= 0) return;
            supply -= cost;
            ledger.Out(on, cost);
        }

        // Back to the starting purse with nothing recorded (the title screen, and the start of a run).
        public void ResetSupply()
        {
            ledger.Clear();
            supply = 0;
            Earn(StartSupply, Source.Start);
        }

        void OpenLedger()
        {
            ledger.Clear();
            supply = 0;
            ledger.Open(wave + 1, supply, elapsed);
            Earn(StartSupply, Source.Start);
        }

        // The row for this wave: how it went, then checked against the supply counter.
        public void CloseLedger()
        {
            var r = ledger.current;
            if (r == null || r.closed) return;
            int holdings = 0, garrisoned = 0;
            foreach (var b in city.buildings) if (b.secured && !b.destroyed) holdings++;
            foreach (var s in structures) if (s.type == StructType.Fob) holdings++;
            foreach (var u in units) if (!u.dead && u.Sheltered) garrisoned++;
            r.holdings = holdings;
            r.garrisoned = garrisoned;
            r.clearTime = r.waveStart > 0 ? elapsed - r.waveStart : 0;
            r.hitsToKill = Mathf.CeilToInt(PlainHealth(Mathf.Max(1, r.wave)) / (UnitSpec.Of(UnitType.Rifle).damage * up.damage[(int)UnitType.Rifle]));
            ledger.Close(supply);
            runLog.Add(Ledger.Line(r));
        }

        public int CityHash()
        {
            unchecked
            {
                int h = 17;
                foreach (var b in city.buildings) h = h * 31 + ((b.x0 * 977 + b.y0) * 1009 + b.x1 * 37 + b.y1) * 7 + Mathf.RoundToInt(b.height * 10f);
                return h & 0x7fffffff;
            }
        }

        public int CostOf(UnitType t) { return Mathf.RoundToInt(UnitSpec.Of(t).cost * up.cost); }

        // Game speed: 1, 2 or 3 times, and half in a solo run with Half speed on. Back to 1 whenever the run stops.
        public bool SlowAllowed { get { return mode == Mode.Solo && PlayerPrefs.GetInt("slow", 0) == 1; } }
        public void SetSpeed(float s)
        {
            speed = s;
            Pace();
        }

        // The draft holds the fight still while it is open. One that is owed comes due after draftWait seconds of
        // game time, counted in the tick; it then opens from the frame, once the hand is free (draftHold, real seconds).
        public bool draftOpen;
        float draftWait, draftHold;
        bool draftDue;
        public bool Drafting { get { return draftOpen && offers.Count > 0 && state == GameState.Playing && spectre == null && !autopilot && !Bench.Running && mode != Mode.Replay; } }

        // The tech tree screen holds the fight still too: on a phone it covers the whole field.
        public bool techOpen;
        // Never in co-op (the relay keeps the clock) or a replay.
        public bool Held { get { return mode != Mode.Coop && mode != Mode.Replay && (Drafting || techOpen && state == GameState.Playing && spectre == null); } }

        public void ShowTech(bool on)
        {
            techOpen = on;
            rig.inputEnabled = state == GameState.Playing && !Held && spectre == null;
            if (Held) ctrl.Cancel();
            Pace();
        }

        void Pace() { Time.timeScale = state != GameState.Playing ? 1f : Held ? 0f : speed; }

        public void OpenDraft(bool on)
        {
            draftOpen = on && offers.Count > 0;
            draftWait = draftHold = 0;
            draftDue = false;
            rig.inputEnabled = state == GameState.Playing && !Held && spectre == null;
            if (Drafting) ctrl.Cancel();
            Pace();
        }

        public void CycleSpeed()
        {
            // In co-op the relay keeps the time.
            if (state != GameState.Playing || mode == Mode.Coop) return;
            // Half speed comes after 3x in a solo run when SETTINGS allows it: more time to think, and the same fight,
            // as every tick is the same at any speed. Not in ranked, whose server counts a clock slower than 1x as pause.
            SetSpeed(speed >= 3f ? (SlowAllowed ? 0.5f : 1f) : speed < 1f ? 1f : speed + 1f);
            sfx.Ui(sfx.click, 0.5f, 0.8f + speed * 0.2f);
        }

        public void TakeOffer(int i)
        {
            if (i < 0 || i >= offers.Count) return;
            var o = offers[i];
            up.Take(o);
            hud.Toast(L.T(o.name) + ": " + L.T(o.text));
            sfx.Ui(sfx.buy, 0.8f, 1.1f);
            planLog.Add("pick " + KeyName(owedKeys.Count > 0 ? owedKeys.Peek() : Vector2Int.zero) + ": " + o.name);
            offers.Clear();
            rerolls = 0;
            if (owedKeys.Count > 0) owedKeys.Dequeue();
            if (--offersOwed > 0) { offers = DrawOffers(0); offersTick = Tick; offersDrawn++; }
            OpenDraft(offersOwed > 0 && (mode != Mode.Coop || MayTake));
        }

        // Each draft has its own dice, keyed by the wave it was earned in and what earned it, so a cache found
        // in one run and not another does not change the cards every later wave offers.
        readonly Queue<Vector2Int> owedKeys = new Queue<Vector2Int>();
        int extraDrafts;

        void OweOffer(bool waveEnd)
        {
            offersOwed++;
            owedKeys.Enqueue(new Vector2Int(wave, waveEnd ? 0 : 100 + ++extraDrafts));
            if (offers.Count == 0) { offers = DrawOffers(0); offersTick = Tick; offersDrawn++; }
            draftWait = 1.8f;
            draftDue = false;
        }

        static string KeyName(Vector2Int k) { return "w" + k.x + "/" + k.y; }

        List<Upgrades.Offer> DrawOffers(int reroll)
        {
            var k = owedKeys.Count > 0 ? owedKeys.Peek() : new Vector2Int(wave, 99);
            // Flat damage and health come from the Armory's research now, not the draft (the bench keeps the old pool).
            up.research = !Classic;
            var list = up.Draw(3, Rng.For(Rng.DraftStream, k.x, k.y * 64 + reroll), Classic ? null : this);
            // A costly clear opens a recovery option. Keep the other rolls and let a reroll pass on it.
            if (!Classic && k.y == 0 && k.x == wave && !waveActive && reroll == 0 &&
                lost - waveLostAt >= 4 && up.Count(Regroup.name) == 0)
            {
                if (list.Count == 3) list.RemoveAt(2);
                list.Add(Regroup);
            }
            var names = new List<string>();
            foreach (var o in list) names.Add(o.name);
            planLog.Add("draft " + KeyName(k) + (reroll > 0 ? " reroll " + reroll : "") + ": " + string.Join(" | ", names));
            return list;
        }

        static readonly Upgrades.Offer Regroup = new Upgrades.Offer
        {
            name = L.N("Regroup"), icon = 16, rare = 1,
            text = L.N("After heavy losses: recruits cost 15% less. Troops move 10% faster."),
            take = u => { u.cost *= 0.85f; u.speed *= 1.1f; }
        };

        // Whether the player has this kind of man, or can train one now: a draft card for it is of use.
        public bool Fields(UnitType t)
        {
            foreach (var u in units) if (u.type == t && !u.dead) return true;
            return Needs(t, true) == null;
        }

        // The bot's choice, from the same keyed dice, so two runs on one seed pick the same cards.
        public int BotPick()
        {
            if (offers.Count == 0) return 0;
            if (botPlan == BotPlan.Skilled) return SkPick();
            var k = owedKeys.Count > 0 ? owedKeys.Peek() : new Vector2Int(wave, 99);
            return Rng.For(Rng.DraftStream, k.x, k.y * 64 + 63 - rerolls).Next(offers.Count);
        }

        // What decides each wave and each draft, written as it is drawn, for comparing two runs on one seed.
        public readonly List<string> planLog = new List<string>();

        public int SpectrePrice { get { return Mathf.RoundToInt(CostSpectre * up.spectreCost * up.strikeCost); } }
        public int GunshipPrice { get { return Mathf.RoundToInt(CostGunship * up.strikeCost); } }
        public int AirstrikePrice { get { return Mathf.RoundToInt(CostAirstrike * up.strikeCost); } }

        // Draw three different cards. Dearer each time within one draft.
        public int rerolls, earned;
        // Free rerolls as the run started with them, so a perk bought later cannot change this run.
        int freeRerolls;
        public int RerollPrice { get { return rerolls < freeRerolls ? 0 : 60 + (rerolls - freeRerolls) * 60; } }
        public void Reroll()
        {
            if (offers.Count == 0 || !Spend(RerollPrice, Sink.Rerolls)) return;
            rerolls++;
            offers = DrawOffers(rerolls);
            offersDrawn++;
            sfx.Ui(sfx.click, 0.8f, 0.8f);
        }

        // Bodies that burst when they die, a few a frame at most.
        readonly Queue<Vector3> bursts = new Queue<Vector3>();
        void TickBursts()
        {
            horde.src = SrcOther;
            for (int n = 0; n < 2 && bursts.Count > 0; n++)
            {
                Vector3 p = bursts.Dequeue();
                Blast(p + Vector3.up * 0.6f, 1.5f);
                int mark = KillMark;
                horde.DamageRadius(p.x, p.z, 3.2f, 60f + wave * 6f);
                Multi(mark, p);
            }
        }

        // yaw: the caller's view, in degrees, that the orbit starts square to; part of the order.
        public bool CallSpectre(Vector3 at, float yaw = CameraRig.NorthYaw)
        {
            if (state != GameState.Playing || spectre != null) return false;
            // Rearming: it says when, not only a beep (the caller makes the beep). Not for the bots.
            if (spectreReady > 0) { if (!autopilot && !Bench.Running) hud.Toast(L.F("AC-130 ready in {0} s", Mathf.CeilToInt(spectreReady))); return false; }
            string why = CallNeeds(OrderMode.Spectre, false);
            if (why != null) { Refuse(why); return false; }
            if (!Spend(SpectrePrice, Sink.Calls)) return false;
            speedWas = speed;
            SetSpeed(1f);
            spectre = Spectre.Call(this, at, yaw);
            sfx.Say("spectre", 2f);
            return true;
        }

        // The gunner is out: the cooldown starts now, the game goes back to the speed it had, the fog comes back.
        public void SpectreOver()
        {
            spectre = null;
            spectreReady = SpectreCooldown * up.strikeCd;
            SetSpeed(speedWas);
            fogScale = 1f;
            ApplyMood();
            // The banner already says it is off station, so no toast if the line is not recorded.
            if (state == GameState.Playing) sfx.Say("offstation", 10f, false);
        }

        public void HurtAt(Vector3 p, float radius, float dmg) { HurtUnits(p, radius, dmg); }

        // Somebody up high within a stone's throw: a helicopter first, then men on roofs.
        public Unit HighTarget(float x, float z, float reach)
        {
            Unit best = null;
            float bd = reach * reach;
            foreach (var u in units)
            {
                if (u.dead || !(u.Air || u.OnRoof)) continue;
                Vector3 p = u.transform.position;
                float d = (p.x - x) * (p.x - x) + (p.z - z) * (p.z - z);
                if (u.Air) d *= 0.4f;
                if (d < bd) { bd = d; best = u; }
            }
            return best;
        }

        public const float RoofStone = 16f * 0.4f;
        // A spitter's stone: 16 to a man in the open, 40 to an MG nest; it throws from this far.
        public const float GroundStone = 16f, NestStone = 40f, SpitReach = 22f;
        class Rock { public Transform t; public Vector3 from, to; public Unit at; public Structure st; public float k, dur; }

        // The nearest man in the open or MG nest within reach of a spitter. Loops the army (a hundred or so), not the
        // horde, and only when a spitter looks for a target (every 0.8 s each).
        public bool SpitTarget(float x, float z, float reach, out Vector3 at)
        {
            Unit u; Structure s;
            bool any = SpitTarget(x, z, reach, out u, out s);
            at = u != null ? u.transform.position : s != null ? s.pos : Vector3.zero;
            return any;
        }

        bool SpitTarget(float x, float z, float reach, out Unit best, out Structure nest)
        {
            best = null; nest = null;
            float bd = reach * reach;
            for (int i = 0; i < units.Count; i++)
            {
                var u = units[i];
                if (u.dead || u.Sheltered) continue;
                Vector3 p = u.transform.position;
                float d = (p.x - x) * (p.x - x) + (p.z - z) * (p.z - z);
                if (d < bd) { bd = d; best = u; }
            }
            for (int i = 0; i < structures.Count; i++)
            {
                var s = structures[i];
                if (s.type != StructType.Nest || s.dead) continue;
                float d = (s.pos.x - x) * (s.pos.x - x) + (s.pos.z - z) * (s.pos.z - z);
                if (d < bd) { bd = d; best = null; nest = s; }
            }
            return best != null || nest != null;
        }
        readonly List<Rock> rocks = new List<Rock>();

        public void ThrowRock(Vector3 from)
        {
            Unit u = HighTarget(from.x, from.z, 38f);
            Structure st = null;
            if (u == null && !SpitTarget(from.x, from.z, SpitReach + 4f, out u, out st)) return;
            var pf = EnvLibrary.Model("boulder_01");
            var go = pf != null ? Instantiate(pf, world) : new GameObject("Rock");
            go.transform.localScale = Vector3.one * 0.32f;
            go.transform.position = from;
            Vector3 to = u != null ? u.transform.position : st.pos;
            rocks.Add(new Rock { t = go.transform, from = from, to = to, at = u, st = st, dur = 0.7f + (to - from).magnitude * 0.018f });
        }

        // How far along each stone is (k) is the simulation's; where it is drawn comes from k, each frame (DrawShells).
        void TickRocks(float dt)
        {
            for (int i = rocks.Count - 1; i >= 0; i--)
            {
                var r = rocks[i];
                r.k += dt / r.dur;
                if (r.k < 1f) continue;
                // A moving helicopter is hard to hit, and a man who moves dodges it: the stone goes where he was.
                // Men on a roof are behind its parapet: a stone that finds one does 0.4 of what it would in the open.
                if (r.at != null && !r.at.dead && (r.at.transform.position - r.to).magnitude < (r.at.Air ? 4.5f : 2.2f))
                    r.at.Damage((r.at.Air ? 24f : r.at.OnRoof ? RoofStone : GroundStone) * Endless(wave));
                if (r.st != null && !r.st.dead) DamageStructure(r.st, NestStone * Endless(wave));
                fx.Dust(r.to, 0.4f, 2, 1.2f, 0.7f);
                sfx.Play(sfx.stone ?? sfx.shot, r.to, 0.4f, Random.Range(1.3f, 1.6f), 0.05f);
                Destroy(r.t.gameObject);
                rocks.RemoveAt(i);
            }
        }

        public bool CallGunship(Vector3 at)
        {
            if (state != GameState.Playing) return false;
            if (gunshipReady > 0) { if (!autopilot && !Bench.Running) hud.Toast(L.F("Gunship ready in {0} s", Mathf.CeilToInt(gunshipReady))); return false; }
            if (gunship != null)
            {
                hud.Toast(L.T("The gunship is still on station"));
                return false;
            }
            string why = CallNeeds(OrderMode.Gunship, false);
            if (why != null) { Refuse(why); return false; }
            if (!Spend(GunshipPrice, Sink.Calls)) return false;
            gunship = Gunship.Call(this, at);
            flying.Add(gunship);
            hud.Toast(L.T("Gunship inbound"));
            sfx.Say("gunship", 2f);
            return true;
        }

        // The gunship has turned for home (or is gone): only now does it start to rearm.
        public void GunshipOver(Gunship g)
        {
            if (gunship != g) return;
            gunship = null;
            gunshipReady = GunshipCooldown * up.strikeCd;
            if (state == GameState.Playing) sfx.Say("offstation", 10f);
        }

        // A bloater bursting: bad for anyone near it, and for whatever it was leaning on.
        public void Burst(Vector3 p)
        {
            fx.Filth(p);
            sfx.Play(sfx.explosion, p, 0.4f, Random.Range(1.5f, 1.8f), 0.05f);
            HurtUnits(p, 4.2f, 45f, false);
            foreach (var st in structures.ToArray())
                if ((st.pos - p).sqrMagnitude < 16f) DamageStructure(st, 140f);
        }

        public void Buy(UnitType t)
        {
            if (state != GameState.Playing) return;
            var spec = UnitSpec.Of(t);
            int n = spec.squad;
            if (units.Count + n > PopCap)
            {
                sfx.Ui(sfx.deny, 0.5f);
                hud.Toast(L.T("Force limit reached"));
                sfx.Say("force", 6f);
                return;
            }
            if (!Spend(CostOf(t), Sink.Units)) return;
            sfx.Ui(sfx.buy, 0.6f);
            Vector3 arrive = ArrivalPoint();
            Vector3 dest = arrive + new Vector3(Rng.Sim.Range(-7f, 7f), 0, 6f + Rng.Sim.Range(0f, 6f));
            if (hasRally) dest = rally + new Vector3(Rng.Sim.Range(-3f, 3f), 0, Rng.Sim.Range(-3f, 3f));
            int squad = ++squads;
            for (int i = 0; i < n; i++)
            {
                var u = SpawnUnit(t, arrive + new Vector3(-2f + i * 1.3f, 0, 0), squad);
                u.MoveTo(dest + new Vector3((i % 2) * 1.8f, 0, (i / 2) * 1.8f));
            }
        }

        // ---- buildings held by troops ----------------------------------------------------------

        // The street cell outside a building nearest to a point.
        public bool DoorOf(Building b, Vector3 from, out Vector3 door)
        {
            door = Vector3.zero;
            if (b.doorCell >= 0 && grid.solid[b.doorCell] == MapGrid.Open && b.garrison.Count > 0)
            {
                door = MapGrid.Center(b.doorCell % MapGrid.N, b.doorCell / MapGrid.N);
                return true;
            }
            float best = float.MaxValue;
            int cell = -1;
            for (int y = b.y0 - 1; y <= b.y1 + 1; y++)
            for (int x = b.x0 - 1; x <= b.x1 + 1; x++)
            {
                bool edge = x < b.x0 || x > b.x1 || y < b.y0 || y > b.y1, corner = (x < b.x0 || x > b.x1) && (y < b.y0 || y > b.y1);
                if (!edge || corner || !MapGrid.In(x, y)) continue;
                int c = y * MapGrid.N + x;
                if (grid.solid[c] != MapGrid.Open) continue;
                float d = (MapGrid.Center(x, y) - from).sqrMagnitude;
                if (d < best) { best = d; cell = c; }
            }
            if (cell < 0) return false;
            if (b.doorCell >= 0) grid.doorOf[b.doorCell] = -1;
            b.doorCell = cell;
            grid.doorOf[cell] = b.id;
            door = MapGrid.Center(cell % MapGrid.N, cell / MapGrid.N);
            return true;
        }

        // Hit the door of a held building. Returns whether there is anyone in there worth the trouble.
        public bool DoorBeaten(int id, float dmg)
        {
            var b = city.buildings[id];
            bool held = false;
            for (int i = 0; i < b.garrison.Count; i++) if (b.garrison[i].Sheltered) { held = true; break; }
            if (!held || b.destroyed) return false;
            if (dmg <= 0) return true;
            if (b.door > Building.DoorHp * 0.5f && b.door - dmg <= Building.DoorHp * 0.5f) { hud.Toast(L.T("They are breaking down a door")); Raise(b.center, L.T("DOOR")); }
            b.door -= dmg * up.door;
            if (b.door > 0) return true;
            hud.Toast(L.T("Building overrun"));
            if (b.secured && ledger.current != null) ledger.current.holdingsLost++;
            sfx.Say("overrun", 6f);
            Raise(b.center, L.T("OVERRUN"));
            sfx.Ui(sfx.deny, 0.8f, 0.7f);
            fx.Dust(MapGrid.Center(b.doorCell % MapGrid.N, b.doorCell / MapGrid.N) + Vector3.up, 1f, 8, 2f, 1.5f);
            foreach (var u in b.garrison.ToArray()) u.Evict(30f);
            b.door = Building.DoorHp * 0.4f;
            return false;
        }

        // The first building a ray meets. The pointer and the eye see buildings as drawn, shrunk by the cutaway;
        // the simulation (full set) sees them at their real height, whatever the camera did.
        public Building BuildingUnder(Ray ray, bool full = false)
        {
            Building best = null;
            float bd = float.MaxValue;
            foreach (var b in city.buildings)
            {
                if (b.destroyed || b.go == null) continue;
                float h = full ? b.height : b.height * b.go.transform.localScale.y;
                var bounds = new Bounds(b.center + Vector3.up * h * 0.5f, new Vector3(b.width, h, b.depth));
                if (bounds.IntersectRay(ray, out float d) && d < bd) { bd = d; best = b; }
            }
            return best;
        }

        public int OrderGarrison(Building b, List<Unit> who)
        {
            int n = 0;
            foreach (var u in who) if (u != null && u.Garrison(b)) n++;
            if (n > 0)
            {
                didOccupy = true;
                sfx.Ack();
                hud.Toast(n == 1 ? L.T("One soldier moving in") : L.P(n, "{0} soldier moving in", "{0} soldiers moving in"));
            }
            else
            {
                sfx.Ui(sfx.deny, 0.5f);
                hud.Toast(b.Charged ? L.T("Charges are set on that building") : b.garrison.Count >= Building.MaxGarrison ? L.T("That building is full") : L.T("They cannot get in there"));
            }
            return n;
        }

        // ---- grenades ----------------------------------------------------------------------------

        // k: how far along its flight, 0 to 1, moved on in the tick. drawn: the k it was last drawn at. who: what
        // fired it (Game.Src*), for the kills it makes.
        class Nade { public Transform t; public Vector3 from, to; public float k, dur, arc, radius, damage, show, drawn, laid; public bool trail; public int src, who; }
        // For the bench: shells landed and infected they killed, by who threw them (hand grenade, launcher, mortar, rocket).
        public static readonly int[] shellsBy = new int[4], shellKills = new int[4];
        readonly List<Nade> nades = new List<Nade>();

        // The thickest part of the crowd within reach.
        public bool Thickest(Vector3 p, float min, float max, out Vector3 at)
        {
            at = Vector3.zero;
            int best = 2, cx = MapGrid.CX(p.x), cy = MapGrid.CY(p.z), r = Mathf.CeilToInt(max / MapGrid.Cell);
            for (int y = Mathf.Max(1, cy - r); y <= Mathf.Min(MapGrid.N - 2, cy + r); y++)
            for (int x = Mathf.Max(1, cx - r); x <= Mathf.Min(MapGrid.N - 2, cx + r); x++)
            {
                int c = y * MapGrid.N + x, n = grid.crowd[c] + grid.crowd[c + 1] + grid.crowd[c - 1] + grid.crowd[c + MapGrid.N] + grid.crowd[c - MapGrid.N];
                if (n <= best) continue;
                Vector3 q = MapGrid.Center(x, y);
                float d = (new Vector3(q.x - p.x, 0, q.z - p.z)).magnitude;
                if (d < min || d > max) continue;
                best = n;
                at = q;
            }
            return best > 2;
        }

        void Lob(string model, Vector3 from, Vector3 to, float dur, float arc, float radius, float damage, float show, bool trail, float scale, int src = 0)
        {
            var pf = EnvLibrary.Model(model);
            var go = pf != null ? Instantiate(pf, world) : new GameObject("Shell");
            go.transform.localScale = Vector3.one * scale;
            go.transform.position = from;
            nades.Add(new Nade { t = go.transform, from = from, to = to + Vector3.up * 0.2f, dur = dur, arc = arc, radius = radius * up.blast, damage = damage, show = show * Mathf.Sqrt(up.blast), trail = trail, src = src, who = horde.src });
        }

        public void ThrowGrenade(Vector3 from, Vector3 to)
        {
            float d = (to - from).magnitude;
            Lob("w_frag", from, to, 0.55f + d * 0.035f, 3f + d * 0.08f, 4.6f, 170f, 2.6f, false, 1.6f);
        }

        // Where a crowd will be by the time something thrown at it lands.
        public Vector3 Lead(Vector3 at, float time)
        {
            int i = horde.FindNearest(at.x, at.z, 3f, false);
            if (i < 0) return at;
            float a = horde.Facing(i) * Mathf.Deg2Rad, v = horde.Pace(i);
            return at + new Vector3(Mathf.Sin(a), 0, Mathf.Cos(a)) * v * time;
        }

        public void LaunchShell(Vector3 from, Vector3 to, float damage, float radius)
        {
            to += new Vector3(Rng.Sim.Range(-1f, 1f), 0, Rng.Sim.Range(-1f, 1f));
            float d = (to - from).magnitude;
            Lob("w_frag", from, to, 0.35f + d * 0.026f, 1.5f + d * 0.12f, radius, damage, 2.2f, true, 1.2f, 1);
        }

        public void LaunchRocket(Vector3 from, Vector3 to)
        {
            Lob("w_frag", from, to, 0.55f, 0f, 5f, 320f, 3.6f, true, 2.4f, 3);
        }

        void TickGrenades(float dt)
        {
            for (int i = nades.Count - 1; i >= 0; i--)
            {
                var n = nades[i];
                n.k += dt / n.dur;
                if (n.k < 1f) continue;
                // Drawn lighter for what lands every second or two (hand grenades, launcher shells, mortar rounds);
                // what the horde hears is the same either way.
                Blast(n.to + Vector3.up * 0.4f, n.show, -1f, n.src <= 2);
                int before = horde.kills, mark = KillMark;
                horde.src = n.who;
                horde.DamageRadius(n.to.x, n.to.z, n.radius, n.damage, 0f, wave >= shellCapFrom ? shellMost : 0);
                Multi(mark, n.to);
                shellsBy[n.src]++;
                shellKills[n.src] += horde.kills - before;
                Destroy(n.t.gameObject);
                nades.RemoveAt(i);
            }
        }

        // Stones, grenades, shells and rockets in the air, drawn every frame from how far along the tick has them,
        // taken back by the part of a tick the frame is short of it, so they fly smoothly between ticks. A shell's
        // smoke trail is laid from here too, only when it has moved (nothing is laid while the game is held).
        void DrawShells(float a)
        {
            float back = (1f - a) * TickDt;
            for (int i = 0; i < rocks.Count; i++)
            {
                var r = rocks[i];
                float k = Mathf.Clamp01(r.k - back / r.dur), age = k * r.dur;
                r.t.SetPositionAndRotation(Vector3.Lerp(r.from, r.to, k) + Vector3.up * (Mathf.Sin(k * Mathf.PI) * 4f), Quaternion.Euler(400f * age, 250f * age, 0));
            }
            for (int i = 0; i < nades.Count; i++)
            {
                var n = nades[i];
                float k = Mathf.Clamp01(n.k - back / n.dur), age = k * n.dur;
                Vector3 p = Vector3.Lerp(n.from, n.to, k) + Vector3.up * (Mathf.Sin(k * Mathf.PI) * n.arc);
                n.t.SetPositionAndRotation(p, Quaternion.Euler(700f * age, 300f * age, 0));
                // A mortar round leaves no smoke (a real one does not; the round itself is drawn). A launcher shell or a
                // rocket leaves a thin line: small puffs every half metre of its path, so it is a line and not beads
                // spaced by the frame rate.
                if (n.trail && n.src != 2 && k > n.drawn)
                {
                    Vector3 was = Vector3.Lerp(n.from, n.to, n.drawn) + Vector3.up * (Mathf.Sin(n.drawn * Mathf.PI) * n.arc);
                    float gone = Vector3.Distance(was, p), step = 0.5f;
                    bool rocket = n.src == 3;
                    for (float s = step - n.laid; s <= gone && n.drawn > 0f; s += step)
                        fx.Trail(Vector3.Lerp(was, p, s / gone), rocket ? 0.5f : 0.26f, rocket ? 0.9f : 0.5f, rocket ? 0.4f : 0.32f);
                    n.laid = gone > 0f && n.drawn > 0f ? (n.laid + gone) % step : 0f;
                }
                n.drawn = k;
            }
        }

        public void DamageStructure(Structure s, float d)
        {
            if (s == null || s.dead) return;
            if (s == hq) ScorePostHit();
            else if (waveActive && s.type != StructType.Barrel) worksBitten = true;
            if (s.works != null && s != hq)
            {
                // Bites do half damage to buildings, so there is time to answer when one is hit.
                d *= 0.5f;
                s.works.hitT = 1.5f;
                BaseHit(s);
            }
            else if (s.type != StructType.HQ) d *= up.bags;
            // The command post is hardened: a swarm takes long enough to chew through it that you can respond.
            if (s == hq) d *= 0.3f;
            s.hp -= d;
            if (s == hq && hqAlarm <= 0)
            {
                hqAlarm = 6f;
                hud.Toast(L.T("Command post under attack"));
                sfx.Say("post", 20f);
                Raise(hq.pos, L.T("COMMAND POST"));
                sfx.Ui(sfx.deny, 0.6f, 0.7f);
            }
            if (s.hp > 0) return;
            s.dead = true;
            foreach (int c in s.cells)
            {
                grid.solid[c] = MapGrid.Open;
                grid.slow[c] = 0;
                grid.structAt[c] = null;
            }
            structures.Remove(s);
            flowTimer = 0;
            if (s.works != null) botSitesLost++; else botWorksLost++;
            // A barrel going up is what it is for, not a loss.
            if (s != hq && s.type != StructType.Barrel) { worksLostWave++; Drain(s.works != null ? scLossSite : scLossWall); }
            if (s.works != null && s != hq) SiteLost(s);
            Remember(s);
            if (s.works == null && s != hq) WorksLost(s);
            if (s.type == StructType.Barrel && !horde.Defer(s.pos)) Explode(s.pos);
            if (s.type == StructType.Fob)
            {
                foreach (var b in city.buildings) if (b.fob == s) b.fob = null;
                Blast(s.pos + Vector3.up * 2f, 7f);
                hud.Toast(L.T("Forward base overrun"));
            }
            if (s == hq)
            {
                Blast(s.pos + Vector3.up * 2f, 9f);
                fx.Dust(s.pos, 5f, 20, 5f, 3f);
                Structure next = null;
                foreach (var o in structures) if (o.type == StructType.Fob && o.hp > 0 && o != s) { next = o; break; }
                if (next != null)
                {
                    hq = next;
                    hq.maxHp = 4000;
                    hq.hp = Mathf.Max(hq.hp, 2500);
                    arrival = next;
                    flowTimer = 0;
                    hud.Banner(L.T("COMMAND POST LOST"), L.T("Falling back to the forward base. Hold it."), Palette.Danger, 5f);
                    return;
                }
                End(false);
                return;
            }
            fx.Dust(s.pos + Vector3.up * 0.4f, 1f, 5, 1.4f, 0.9f);
            if (s.go != null) Destroy(s.go);
        }

        public Unit UnitNear(float x, float z, float reach)
        {
            int cx = MapGrid.CX(x), cy = MapGrid.CY(z);
            for (int dy = -2; dy <= 2; dy++)
            {
                int yy = cy + dy;
                if (yy < 0 || yy >= MapGrid.N) continue;
                for (int dx = -2; dx <= 2; dx++)
                {
                    int xx = cx + dx;
                    if (xx < 0 || xx >= MapGrid.N) continue;
                    for (Unit u = unitCell[yy * MapGrid.N + xx]; u != null; u = u.nextInCell)
                    {
                        if (u.dead || u.Sheltered) continue;
                        Vector3 p = u.transform.position;
                        float ddx = p.x - x, ddz = p.z - z, r = reach + u.radius - 0.45f;
                        if (ddx * ddx + ddz * ddz < r * r) return u;
                    }
                }
            }
            return null;
        }

        float killPay, strayPay;
        int waveTotal;
        public int WaveTotal { get { return waveTotal; } }
        public void OnZombieKilled(float x, float z, bool fromWave, int sort, bool runner, int src, bool touched)
        {
            if (fromWave) ScoreKill(x, z, sort, runner, src, touched);
            // The wave's bounty, shared evenly over its bodies, so a bigger wave does not pay more; strays pay little.
            if (up.chain && bursts.Count < 12 && Rng.Sim.Value() < 0.033f) bursts.Enqueue(new Vector3(x, 0, z));
            if (payOld > 0)
            {
                killPay += up.killPay;
                while (killPay >= KillsPerSupply(wave)) { killPay -= KillsPerSupply(wave); Earn(1, fromWave ? Source.Kills : Source.Strays); }
                return;
            }
            if (fromWave)
            {
                float per = Mathf.Max(1, waveTotal) / Mathf.Max(1f, Bounty(wave, twist));
                killPay += up.killPay;
                while (killPay >= per) { killPay -= per; Earn(1, Source.Kills); }
                return;
            }
            strayPay += up.killPay;
            while (strayPay >= strayPer) { strayPay -= strayPer; Earn(1, Source.Strays); }
        }

        public void OnUnitDied(Unit u)
        {
            lost++;
            Drain(scLossMan);
            Fallen(u);
            TroopsLost(u);
        }

        public bool CallAirstrike(Vector3 at, bool alongZ) { return CallAirstrike(at, alongZ ? Vector3.forward : Vector3.right); }

        public bool CallAirstrike(Vector3 at, Vector3 axis)
        {
            if (state != GameState.Playing) return false;
            if (airstrikeReady > 0 || airstrikeBusy)
            {
                sfx.Ui(sfx.deny, 0.5f);
                hud.Toast(airstrikeBusy ? L.T("Airstrike already inbound") : L.T("Airstrike rearming"));
                return false;
            }
            string why = CallNeeds(OrderMode.Airstrike, false);
            if (why != null) { Refuse(why); return false; }
            if (!Spend(AirstrikePrice, Sink.Calls)) return false;
            airstrikeBusy = true;
            bombRuns.Add(new BombRun { at = at, axis = axis, wait = 1.9f });
            hud.Toast(L.T("Airstrike inbound"));
            sfx.Say("strike", 2f);
            return true;
        }

        // An airstrike on its way: wait is the game time to its next bomb, k how many have fallen.
        class BombRun { public Vector3 at, axis; public float wait; public int k, kills; }
        readonly List<BombRun> bombRuns = new List<BombRun>();

        // The bombs fall along the line 1.9 s after the call and 0.08 s apart, counted in the tick; the call
        // rearms once the last has fallen.
        void TickStrikes(float dt)
        {
            for (int i = bombRuns.Count - 1; i >= 0; i--)
            {
                var s = bombRuns[i];
                s.wait -= dt;
                // High Explosive widens every bomb, as it does grenades and shells.
                float b = up.blast;
                for (; s.wait <= 0 && s.k < up.strikes; s.k++, s.wait += 0.08f)
                {
                    Vector3 p = s.at + s.axis * (s.k - (up.strikes - 1) * 0.5f) * 6.2f + new Vector3(Rng.Sim.Range(-1.5f, 1.5f), 0, Rng.Sim.Range(-1.5f, 1.5f));
                    Blast(p + Vector3.up, 7f * Mathf.Sqrt(b));
                    int mark = KillMark;
                    horde.src = SrcStrike;
                    horde.DamageRadius(p.x, p.z, 9.5f * b, 420f, 4f);
                    s.kills += KillMark - mark;
                    HurtUnits(p, 7f * b, 70f);
                    fireZones.Add(new FireZone { pos = p, radius = 6f * b, life = Rng.Sim.Range(6f, 9f), src = SrcStrike });
                }
                if (s.k < up.strikes || s.wait > 0) continue;
                // The whole run is one strike, for the multikill.
                MultiN(s.kills, s.at);
                bombRuns.RemoveAt(i);
                airstrikeBusy = false;
                airstrikeReady = AirstrikeCooldown * up.strikeCd;
            }
        }

        // What is in the air with its own part of the tick, in a fixed order: the called gunship (also on its way
        // out, when the game no longer counts it as on station), the AC-130, and helicopters shot down and falling.
        readonly List<Gunship> flying = new List<Gunship>();
        public readonly List<HeliBody> falling = new List<HeliBody>();

        void TickAir(float dt)
        {
            for (int i = flying.Count - 1; i >= 0; i--)
            {
                if (flying[i] == null || flying[i].gone) flying.RemoveAt(i);
                else { horde.src = SrcGunship; flying[i].Tick(dt); }
            }
            horde.src = SrcSpectre;
            if (spectre != null) spectre.Tick(dt);
            horde.src = SrcOther;
            for (int i = falling.Count - 1; i >= 0; i--)
            {
                if (falling[i] == null) falling.RemoveAt(i);
                else falling[i].Fall(dt);
            }
        }

        void HurtUnits(Vector3 p, float radius, float dmg, bool ours = true)
        {
            if (ours && up.safe) return;
            for (int i = 0; i < units.Count; i++)
            {
                var u = units[i];
                if (u.dead) continue;
                if ((u.transform.position - p).sqrMagnitude < radius * radius) u.Damage(dmg);
            }
        }

        // ---- autopilot: a plain, sensible player used for balance runs (F10) ------------------
        public bool autopilot;
        public readonly List<string> runLog = new List<string>();
        float botTimer;
        bool botWasActive, botDeployed;
        int botLogged;
        // For the bench's wave lines: what this wave cost and how near the horde came to the post.
        int botSitesLost, botWorksLost, botLostAt, botWorksAt, botSitesAt;
        float botNear = 999f;

        void Autopilot(float dt)
        {
            // Cards owed are taken at the start of the next tick, as a player's would be.
            if (offers.Count > 0) Do(new Order(Op.Take, BotPick()));
            if (waveActive != botWasActive)
            {
                botWasActive = waveActive;
                if (!waveActive && wave > botLogged)
                {
                    botLogged = wave;
                    runLog.Add("wave " + wave + " cleared t=" + (int)elapsed + "s kills=" + horde.kills + " units=" + units.Count + " lost=" + lost + " hq=" + (int)hq.hp + " supply=" + supply + " income=" + incomeRate
                        + (Classic ? "" : " force=" + Population + "/" + PopCap + " sites=" + BotSites())
                        + " | wl=" + (lost - botLostAt) + " works=" + (botWorksLost - botWorksAt) + " bldg=" + (botSitesLost - botSitesAt) + " near=" + (int)botNear
                        + " shells g" + shellsBy[0] + "/" + shellKills[0] + " l" + shellsBy[1] + "/" + shellKills[1] + " m" + shellsBy[2] + "/" + shellKills[2] + " r" + shellsBy[3] + "/" + shellKills[3]
                        + " | score=" + score + " x" + mult);
                }
                if (waveActive) { botLostAt = lost; botWorksAt = botWorksLost; botSitesAt = botSitesLost; botNear = 999f; }
            }
            if (waveActive)
            {
                int near = horde.FindNearest(hq.pos.x, hq.pos.z, Mathf.Min(botNear, 60f), false);
                if (near >= 0 && !horde.Asleep(near)) botNear = Mathf.Min(botNear, new Vector2(horde.px[near] - hq.pos.x, horde.pz[near] - hq.pos.z).magnitude);
            }
            botTimer -= dt;
            if (botTimer > 0) return;
            botTimer = 1f;
            int lineY = city.hqY + 13, x0 = city.hqX - 13, x1 = city.hqX + 13;
            if (botPlan == BotPlan.Skilled && !Classic) { BotSkilled(); SkTactics(); return; }
            if (Classic) BotClassic(lineY, x0, x1);
            else BotBase(lineY, x0, x1);
            BotTactics(lineY, x0, x1);
        }

        // The old rules: whole squads bought at once, no buildings.
        void BotClassic(int lineY, int x0, int x1)
        {
            // Sandbag line across the north of the park, patched whenever it is chewed through.
            // Men first: walls only once there is an army to stand behind them.
            bool manned = units.Count >= Mathf.Min(PopCap - 4, 14 + wave * 7);
            for (int x = x0; x <= x1 && manned && supply >= CostSandbag + 150; x++) TryPlaceQuiet(StructType.Sandbag, x, lineY);
            int nests = 0;
            var have = new int[UnitSpec.Count];
            foreach (var st in structures) if (st.type == StructType.Nest) nests++;
            foreach (var u in units) have[(int)u.type]++;
            if (manned && nests < Mathf.Min(7, 2 + wave / 2) && supply >= CostNest)
            {
                int slot = x0 + 3 + (nests * 5) % (x1 - x0 - 4);
                TryPlaceQuiet(StructType.Nest, slot, lineY - 1);
            }
            else if (units.Count + 4 <= PopCap)
            {
                // A mixed force: the type furthest below its share of the plan.
                int[] plan = { 18, 6, 5, 6, 4, 4, 4, 3, 3 };
                int pick = 0;
                float lack = -1f;
                for (int t = 0; t < plan.Length; t++)
                {
                    float l = 1f - have[t] / (float)plan[t];
                    if (l > lack) { lack = l; pick = t; }
                }
                if (supply >= UnitSpec.All[pick].cost) Do(Op.Buy, pick);
            }
        }

        // Where everyone stands, snipers into houses, and the air calls: the same under both rules.
        // The old movement: a line north of the post, and whoever has nothing to shoot goes to the side they come from.
        void BotChase(int lineY, int x0, int x1)
        {
            if (!botDeployed || ((int)elapsed % 20 == 0))
            {
                botDeployed = true;
                int k = 0;
                foreach (var u in units)
                {
                    if (u.Moving || u.house != null) { k++; continue; }
                    Vector3 slot = MapGrid.Center(x0 + 2 + (k * 3) % (x1 - x0 - 3), lineY - 2 - (k / 8) % 3);
                    if ((u.transform.position - slot).sqrMagnitude > 16f) OrderMove(u, slot);
                    k++;
                }
            }
            int closest = horde.FindNearest(hq.pos.x, hq.pos.z, 55f, false);
            if (closest < 0) return;
            Vector3 from = new Vector3(horde.px[closest] - hq.pos.x, 0, horde.pz[closest] - hq.pos.z).normalized, across = new Vector3(from.z, 0, -from.x);
            int n = 0;
            foreach (var u in units)
            {
                n++;
                if (u.house != null || u.Moving) continue;
                Vector3 p = u.transform.position;
                if (horde.FindNearest(p.x, p.z, 24f, true) >= 0) continue;
                OrderMove(u, hq.pos + from * (9f + n % 3 * 2f) + across * ((n * 7 % 23) - 11f));
            }
        }

        // Under the building rules: a ring round the base, out in front of the buildings because the horde goes for
        // buildings, with the men shared over eight sides by how many the wave sends from each side (the pushes are
        // known from the end of the wave before, as the red gate marks show a player). The shares only change when
        // the plan does, each man keeps his own place on his side, and nobody walks while something is near him, so
        // the ring is set up in the break and stands and shoots in the wave instead of crossing the base mid-fight.
        readonly float[] botShare = new float[8];

        void BotHold()
        {
            Vector3 mid = hq.pos;
            int n = 1;
            foreach (var s in structures) if (s.works != null && s != hq && !s.dead) { mid += s.pos; n++; }
            mid /= n;
            float reach = 9f;
            foreach (var s in structures)
                if (s.works != null && !s.dead) reach = Mathf.Max(reach, (s.pos - mid).magnitude + Mathf.Max(s.works.w, s.works.h) * MapGrid.Cell * 0.5f + 3f);
            reach = Mathf.Min(reach, 34f);
            System.Array.Clear(botShare, 0, 8);
            float total = 0;
            foreach (var push in pushes)
            {
                int side = Sector(push.at.x - mid.x, push.at.z - mid.z);
                float c = Mathf.Max(1, push.count);
                // Most on the side it comes from, some either side of it, since a crowd spreads as it closes.
                botShare[side] += c * 0.6f;
                botShare[(side + 1) % 8] += c * 0.2f;
                botShare[(side + 7) % 8] += c * 0.2f;
                total += c;
            }
            if (total <= 0) { botShare[2] = 1f; total = 1f; }
            for (int i = 0; i < 8; i++) botShare[i] /= total;
            foreach (var u in units)
            {
                if (u.dead || u.house != null || u.Moving) continue;
                int k = u.id * 37 % 97;
                // Where this man falls in the shares, and where on his side's arc.
                float f = (k + 0.5f) / 97f, acc = 0;
                int side = 0;
                for (; side < 7; side++) { if (f < acc + botShare[side]) break; acc += botShare[side]; }
                float within = botShare[side] > 0 ? Mathf.Clamp01((f - acc) / botShare[side]) : 0.5f;
                float ang = (side + within) * 45f * Mathf.Deg2Rad;
                Vector3 dir = new Vector3(Mathf.Cos(ang), 0, Mathf.Sin(ang));
                Vector3 slot = mid + dir * (reach + k % 3 * 2.5f);
                Vector3 p = u.transform.position;
                // Anything within reach of his gun, or nearly: he stays and shoots, since most cannot fire on the move.
                if ((p - slot).sqrMagnitude < 36f || horde.FindNearest(p.x, p.z, u.spec.range + 8f, false) >= 0) continue;
                OrderMove(u, slot);
            }
        }

        // Which of eight sides a direction falls on, counted from east anticlockwise.
        static int Sector(float dx, float dz)
        {
            float a = Mathf.Atan2(dz, dx) * Mathf.Rad2Deg;
            if (a < 0) a += 360f;
            return Mathf.Min(7, (int)(a / 45f));
        }

        void BotTactics(int lineY, int x0, int x1)
        {
            if (Classic) BotChase(lineY, x0, x1);
            else BotHold();
            // Snipers go into the nearest standing building.
            foreach (var u in units)
            {
                if (u.type != UnitType.Sniper || u.house != null) continue;
                Building near = null;
                float bd = 80f * 80f;
                foreach (var b in city.buildings)
                {
                    if (b.destroyed || b.garrison.Count >= 4) continue;
                    float d = (b.center - hq.pos).sqrMagnitude;
                    if (d < bd) { bd = d; near = b; }
                }
                if (near != null) OrderEnter(u, near);
            }
            // Calls need their Comms Tower (and research) under the building rules; money saved for the next building is left alone.
            if (airstrikeReady <= 0 && !airstrikeBusy && supply >= AirstrikePrice + botReserve && horde.count > 60 && CallNeeds(OrderMode.Airstrike, true) == null
                && BotCrowd(out Vector3 at)) OrderStrike(at, Rng.Bot.Value() < 0.5f ? Vector3.forward : Vector3.right);
            if (!Classic && gunship == null && gunshipReady <= 0 && supply >= GunshipPrice + botReserve && horde.count > 200 && CallNeeds(OrderMode.Gunship, true) == null
                && BotCrowd(out Vector3 gat)) OrderAt(Op.Gunship, gat);
        }

        // The thickest crowd that is not on top of our own line.
        bool BotCrowd(out Vector3 at)
        {
            float bestScore = 0;
            at = Vector3.zero;
            for (int n = 0; n < 24 && horde.count > 0; n++)
            {
                int i = Rng.Bot.Range(0, horde.count);
                Vector3 p = new Vector3(horde.px[i], 0, horde.pz[i]);
                float d = (p - hq.pos).magnitude;
                if (d < 34f || d > 120f) continue;
                float score = grid.crowd[MapGrid.CY(p.z) * MapGrid.N + MapGrid.CX(p.x)] + 40f / d;
                if (score > bestScore) { bestScore = score; at = p; }
            }
            return bestScore > 0;
        }

        void TryPlaceQuiet(StructType t, int cx, int cy)
        {
            if (!CanPlace(t, cx, cy)) return;
            OrderPlace(t, cx, cy);
        }

        public Building BuildingAny(Vector3 p)
        {
            int id = grid.buildingAt[MapGrid.CY(p.z) * MapGrid.N + MapGrid.CX(p.x)];
            return id < 0 ? null : city.buildings[id];
        }

        bool UnitWithin(Vector3 p, float range)
        {
            for (int i = 0; i < units.Count; i++)
                if (!units[i].dead && (units[i].transform.position - p).sqrMagnitude < range * range) return true;
            return false;
        }

        // Every flag is the same pole and card, so they share one mesh (made once, never freed).
        static Mesh flagMesh;

        GameObject Flag(Transform parent, Vector3 local, Color c, bool lit = false)
        {
            if (flagMesh == null)
            {
                var mb = new MeshBuilder();
                mb.Box(new Vector3(0, 2f, 0), new Vector3(0.12f, 4f, 0.12f), 0);
                mb.Box(new Vector3(0.9f, 3.4f, 0), new Vector3(1.7f, 1.0f, 0.06f), 1);
                flagMesh = mb.Build("Flag");
            }
            var go = new GameObject("Flag");
            go.transform.SetParent(parent, false);
            go.transform.localPosition = local;
            go.AddComponent<MeshFilter>().sharedMesh = flagMesh;
            go.AddComponent<MeshRenderer>().sharedMaterials = new[] { Mats.Lit(Palette.Metal, 0.3f), lit ? Mats.Lit(c, 0.15f) : Mats.Unlit(c, 1.3f) };
            WorksView.Cloth(go);
            return go;
        }

        // Hold a standing building as a supply depot: steady income for as long as it stands.
        public bool Secure(Building b)
        {
            if (state != GameState.Playing || b == null || b.destroyed || b.secured) return false;
            if (!UnitWithin(b.center, b.Radius + 22f))
            {
                sfx.Ui(sfx.deny, 0.5f);
                hud.Toast(L.T("Move troops next to the building first"));
                return false;
            }
            if (!Spend(CostSecure, Sink.Holdings)) return false;
            b.secured = true;
            Flag(b.go.transform, new Vector3(0, b.height, 0), Palette.Accent);
            sfx.Ui(sfx.buy, 0.7f);
            hud.Toast(L.T("Building secured: +1.5 supply per second"));
            return true;
        }

        // Turn the rubble of a demolished building into a forward operating base.
        // Room for a base: rubble, or clear ground six cells by five.
        public bool CanFob(Vector3 p, out Building rubble, out int x0, out int y0)
        {
            rubble = BuildingAny(p);
            x0 = MapGrid.CX(p.x) - 2;
            y0 = MapGrid.CY(p.z) - 2;
            if (rubble != null) return rubble.rubble && rubble.fob == null;
            foreach (var st in structures) if ((st.type == StructType.Fob || st == hq) && (st.pos - p).sqrMagnitude < 40f * 40f) return false;
            for (int y = y0; y < y0 + 5; y++)
            for (int x = x0; x < x0 + 6; x++)
                if (!MapGrid.In(x, y) || grid.solid[y * MapGrid.N + x] != MapGrid.Open || grid.structAt[y * MapGrid.N + x] != null || unitCell[y * MapGrid.N + x] != null) return false;
            return true;
        }

        public bool BuildFobAt(Vector3 p)
        {
            if (!CanFob(p, out Building r, out int x0, out int y0)) return false;
            if (r != null) return BuildFob(r);
            var plot = new Building { id = -1, x0 = x0, y0 = y0, x1 = x0 + 5, y1 = y0 + 4, rubble = true, width = 11.6f, depth = 9.6f };
            plot.center = (MapGrid.Center(x0, y0) + MapGrid.Center(x0 + 5, y0 + 4)) * 0.5f;
            return BuildFob(plot);
        }

        public bool BuildFob(Building b)
        {
            if (state != GameState.Playing || b == null || !b.rubble || b.fob != null) return false;
            if (!Spend(CostFob, Sink.Fortifications)) return false;
            if (b.go != null) Destroy(b.go);
            var s = new Structure { id = ++structIds, type = StructType.Fob, maxHp = 2500, hp = 2500, pos = b.center };
            arrival = s;
            for (int y = b.y0; y <= b.y1; y++)
            for (int x = b.x0; x <= b.x1; x++)
            {
                int c = y * MapGrid.N + x;
                s.cells.Add(c);
                grid.solid[c] = MapGrid.Built;
                grid.structAt[c] = s;
            }
            var go = new GameObject("FOB");
            go.transform.SetParent(world, false);
            go.transform.position = b.center;
            var pad = new MeshBuilder();
            pad.Box(new Vector3(0, 0.06f, 0), new Vector3(b.width, 0.12f, b.depth));
            go.AddComponent<MeshFilter>().sharedMesh = pad.Build("FobPad");
            go.AddComponent<MeshRenderer>().sharedMaterial = EnvLibrary.Surface("concrete_floor_worn_001", new Color(0.62f, 0.56f, 0.46f), 3f);
            var tent = EnvLibrary.Model("tent_military");
            if (tent != null)
            {
                var t = Instantiate(tent, go.transform);
                float k = Mathf.Min(1f, Mathf.Min(b.width, b.depth) / 12f);
                t.transform.localScale = Vector3.one * k;
                if (b.width > b.depth) t.transform.localRotation = Quaternion.Euler(0, 90, 0);
            }
            var bags = Resources.Load<GameObject>("Prefabs/Sandbags");
            if (bags != null)
            {
                for (float x = -b.width * 0.5f + 1f; x <= b.width * 0.5f - 1f; x += 2.05f)
                {
                    Instantiate(bags, go.transform).transform.localPosition = new Vector3(x, 0, -b.depth * 0.5f + 0.4f);
                    Instantiate(bags, go.transform).transform.localPosition = new Vector3(x, 0, b.depth * 0.5f - 0.4f);
                }
            }
            Flag(go.transform, new Vector3(-b.width * 0.35f, 0, -b.depth * 0.35f), Palette.Accent);
            s.go = go;
            b.fob = s;
            b.rubble = false;
            b.go = null;
            structures.Add(s);
            flowTimer = 0;
            fx.Dust(b.center, b.Radius * 0.6f, 14, 4f, 2f);
            sfx.Ui(sfx.buy, 0.8f, 0.7f);
            hud.Banner(L.T("FORWARD BASE ESTABLISHED"), L.T("+2 supply per second. Troops heal here and reinforcements can arrive here."), Palette.Good, 3f);
            return true;
        }

        // Where reinforcements arrive: the base whose marker was clicked, else the newest, else the command post.
        Vector3 ArrivalPoint()
        {
            if (arrival != null && (arrival.dead || arrival.hp <= 0)) arrival = null;
            var at = arrival ?? hq;
            int c = grid.NearestOpen(MapGrid.CX(at.pos.x), MapGrid.CY(at.pos.z) + 3, 20);
            return c >= 0 ? MapGrid.Center(c) : at.pos;
        }

        public bool NearBase(Vector3 p)
        {
            if ((p - hq.pos).sqrMagnitude < 18f * 18f) return true;
            for (int i = 0; i < structures.Count; i++)
                if (structures[i].type == StructType.Fob && (p - structures[i].pos).sqrMagnitude < 24f * 24f) return true;
            return false;
        }

        // Bases: a gun of their own, quick healing for anyone near, and a place to fall back to.
        void TickBases(float dt)
        {
            foreach (var s in structures)
            {
                bool post = s == hq;
                if (s.type != StructType.Fob && !post) continue;
                foreach (var u in units)
                    if (!Bench.On && !u.dead && u.hp < u.maxHp && (u.transform.position - s.pos).sqrMagnitude < 18f * 18f) u.Heal(7f * dt);
                s.cooldown -= dt;
                if (s.cooldown > 0 || Bench.On) continue;
                int t = horde.FindNearest(s.pos.x, s.pos.z, 30f, false);
                if (t < 0) { s.cooldown = 0.3f; continue; }
                s.cooldown = s.level > 1 ? 0.055f : 0.11f;
                Vector3 at = new Vector3(horde.px[t], 1f, horde.pz[t]), from = BaseShot(s, at);
                horde.src = SrcBase;
                horde.Damage(t, 17f * up.guns);
                fx.Tracer(from, at);
                fx.Muzzle(from, 0.9f, (at - from).normalized);
                if (Random.value < 0.5f) sfx.Play(sfx.mg, s.pos, 0.25f, Random.Range(0.95f, 1.1f), 0.06f);
            }
        }

        void TickEconomy(float dt)
        {
            // Held ground (depots and forward bases) pays as Outposts; the income card pays as Cards.
            float held = 0;
            var list = city.buildings;
            for (int i = 0; i < list.Count; i++)
            {
                var b = list[i];
                if (b.destroyed) continue;
                if (b.secured) held += 1.5f;
                if (b.door < Building.DoorHp) b.door = Mathf.Min(Building.DoorHp, b.door + 18f * dt);
            }
            for (int i = 0; i < structures.Count; i++)
                if (structures[i].type == StructType.Fob) held += 2f;
            TickBases(dt);
            incomeRate = held + up.income;
            // A wave held open past idlePay pays no more by the second (holdings, cards) and drops no more crates.
            if (Idle) return;
            Accrue(ref holdCarry, held * dt, Source.Outposts);
            Accrue(ref cardCarry, up.income * dt, Source.Cards);
        }

        // Time income stops idlePay seconds into a wave (0: never). With the wave clock it is bounded a wave anyway;
        // this keeps a wave that is held open from paying by the second (RUNS_MUST_END 6.4, item 6).
        public static float idlePay = 240f;
        bool Idle { get { return idlePay > 0 && waveActive && WaveAge > idlePay; } }

        void Accrue(ref float carry, float add, Source from)
        {
            carry += add;
            if (carry < 1f) return;
            int whole = (int)carry;
            carry -= whole;
            Earn(whole, from);
        }

        public Building BuildingAt(Vector3 p)
        {
            int id = grid.buildingAt[MapGrid.CY(p.z) * MapGrid.N + MapGrid.CX(p.x)];
            if (id < 0) return null;
            var b = city.buildings[id];
            return b.destroyed ? null : b;
        }

        // ---- frame -------------------------------------------------------------------------

        void RebuildFlow()
        {
            flowCells.Clear();
            flowCosts.Clear();
            for (int i = 0; i < units.Count; i++)
            {
                if (units[i].dead) continue;
                if (units[i].Sheltered)
                {
                    var h = units[i].house;
                    if (h != null && h.doorCell >= 0) { flowCells.Add(h.doorCell); flowCosts.Add(20); }
                    continue;
                }
                Vector3 p = units[i].transform.position;
                flowCells.Add(MapGrid.CY(p.z) * MapGrid.N + MapGrid.CX(p.x));
                flowCosts.Add(0);
            }
            // Strays and stragglers want the men alone: a field from the troops only, while there are any to follow it
            // (not between waves with nobody awake: a second pass over the whole map for nothing).
            if (horde.hunters > 0 || Straggling && horde.awake > 0) grid.ComputeFlow(flowCells, flowCosts, flowCells.Count, grid.hunt);
            for (int i = 0; i < structures.Count; i++)
            {
                var s = structures[i];
                if (s.type == StructType.Wire) continue;
                foreach (int c in s.cells)
                {
                    flowCells.Add(c);
                    flowCosts.Add(s.type == StructType.HQ ? 0 : 30);
                }
            }
            grid.ComputeFlow(flowCells, flowCosts);
        }

        // Buildings standing between the camera and what it is looking at sink to a low stub so
        // the street behind them stays readable. T cuts away everything nearby. Never during the opening film
        // or a filmed shot (NoCutaway): there the city must stand at full height.
        public static bool NoCutaway;

        void UpdateCutaway()
        {
            Vector3 f = rig.transform.position;
            Vector3 toCam = cam.transform.position - f;
            toCam.y = 0;
            float camDist = toCam.magnitude;
            if (camDist < 0.01f) return;
            toCam /= camDist;
            float tan = Mathf.Tan(Mathf.Max(8f, rig.pitch) * Mathf.Deg2Rad);
            var list = city.buildings;
            for (int i = 0; i < list.Count; i++)
            {
                var b = list[i];
                if (b.destroyed || b.go == null) continue;
                Vector3 v = b.center - f;
                v.y = 0;
                bool hide;
                // Not behind the title: its camera keeps moving, and roofs sinking and rising in its view looked like cuts.
                if (b.garrison.Count > 0 || spectre != null || Intro.Running || NoCutaway || rig.drift) hide = false;
                else if (cutawayAll) hide = v.magnitude < 75f + b.Radius;
                else if (rig.street) hide = false;
                else
                {
                    float along = Vector3.Dot(v, toCam);
                    float perp = Mathf.Abs(v.x * toCam.z - v.z * toCam.x);
                    hide = along > b.Radius * 0.4f && along - b.Radius < b.height / tan && perp < b.Radius * 0.75f + 3f && along < camDist;
                }
                float target = hide ? Mathf.Min(1f, 1.4f / b.height) : 1f;
                Vector3 s = b.go.transform.localScale;
                if (Mathf.Abs(s.y - target) < 0.0005f) continue;
                s.y = Mathf.MoveTowards(s.y, target, Time.unscaledDeltaTime * 3.5f);
                b.go.transform.localScale = s;
            }
        }

        // ---- the clock ------------------------------------------------------------------------
        // The simulation moves in ticks of one length, the same for everyone: 30 a second. Everything that changes
        // the fight happens inside a tick (StepInner); frames only draw. Tick counts them since the run began and is
        // the simulation's only clock: nothing in it reads Unity's time.
        public const float TickDt = 1f / 30f;
        // The most ticks one frame may run. A machine that cannot keep up plays slower; it never falls further behind.
        public const int MaxTicks = 6;
        public int Tick { get; private set; }
        // How far this frame is from the last tick to the next, 0 to 1, for drawing what moves in the tick smoothly:
        // a thing is drawn Alpha of the way from where it was a tick ago to where the last tick put it.
        public float Alpha { get; private set; } = 1f;
        // Game time owed to the simulation and not yet run as ticks.
        float owed;

        // ---- the state hash ---------------------------------------------------------------------
        // One number for everything the next tick is decided from. Two machines given the same seed and the same
        // orders have the same one after every tick; if they ever differ, the simulations have parted. Co-op
        // compares it once a second and a replay is checked against it. It reads the state and changes nothing,
        // makes no garbage, and costs about as much as a tenth of a tick with a full horde.
        // Left out on purpose: anything only drawn or heard, the camera, the interface (an open draft, alarms),
        // the autopilot's own notes and dice (its orders are input), and the bench's counters.
        public static readonly string[] HashNames = { "clock", "dice", "horde", "units", "works", "waves", "shots", "city" };
        readonly ulong[] hashParts = new ulong[8];

        public ulong Hash() { return Hash(hashParts); }

        // The same, leaving each part's own hash in parts (eight, named by HashNames): where two runs first differ.
        public ulong Hash(ulong[] parts)
        {
            // The clock, the purse, the counters and timers of the game as a whole, and what the cards have changed.
            var f = Fnv.New();
            f.Add(Tick); f.Add(wave); f.Add(waveActive); f.Add(supply); f.Add(toSpawn); f.Add(lost); f.Add(waveTimer); f.Add(waveTotal);
            f.Add(killPay); f.Add(strayPay); f.Add(cardCarry); f.Add(holdCarry); f.Add(flowTimer); f.Add(sinceSpawn); f.Add(hqAlarm);
            f.Add(airstrikeReady); f.Add(gunshipReady); f.Add(spectreReady); f.Add(airstrikeBusy);
            f.Add(offersOwed); f.Add(rerolls); f.Add(extraDrafts); f.Add(squads); f.Add(unitIds); f.Add(structIds); f.Add(rush); f.Add(trapT);
            f.Add(LastStand); f.Add(worksLostWave); f.Add(horde.culled);
            for (int i = 0; i < techLevel.Length; i++) f.Add(techLevel[i]);
            HashScore(ref f);
            up.Hash(ref f);
            parts[0] = f.h;

            // The dice rolled inside the tick.
            f = Fnv.New();
            f.Add(Rng.Seed); f.Add(Rng.Sim.State); f.Add(Rng.Field.State);
            parts[1] = f.h;

            f = Fnv.New();
            horde.Hash(ref f);
            parts[2] = f.h;

            f = Fnv.New();
            f.Add(units.Count);
            for (int i = 0; i < units.Count; i++) units[i].Hash(ref f);
            parts[3] = f.h;

            // Everything built: walls, guns and buildings, with what the buildings are making.
            f = Fnv.New();
            f.Add(structures.Count);
            for (int i = 0; i < structures.Count; i++)
            {
                var s = structures[i];
                f.Add(s.id); f.Add((int)s.type); f.Add(s.x); f.Add(s.y); f.Add(s.cells.Count > 0 ? s.cells[0] : -1); f.Add(s.cells.Count);
                f.Add(s.hp); f.Add(s.maxHp); f.Add(s.level); f.Add(s.cooldown); f.Add(s.yaw); f.Add(s.dead);
                var w = s.works;
                if (w == null) continue;
                f.Add(w.built); f.Add(w.train); f.Add(w.hitT); f.Add((int)w.addon); f.Add(w.addonBuilt); f.Add((int)w.research); f.Add(w.researchT); f.Add(w.researchLevel);
                f.Add(w.repeat); f.Add((int)w.last); f.Add(w.rallied); f.Add(w.rally); f.Add(w.queue.Count);
                for (int k = 0; k < w.queue.Count; k++) { f.Add((int)w.queue[k]); f.Add(w.queuePaid[k]); f.Add(w.queueN[k]); }
            }
            f.Add(arrival != null ? arrival.id : 0);
            parts[4] = f.h;

            // The waves: what is still to pour in and where, the weather, survivors, the risen, and what was heard.
            f = Fnv.New();
            f.Add((int)twist); f.Add((int)nextTwist); f.Add((int)lastTwist); f.Add(waveClock); f.Add(waveWeight); f.Add(nextWeight); f.Add(sight);
            f.Add(pushes.Count);
            for (int i = 0; i < pushes.Count; i++)
            {
                var p = pushes[i];
                f.Add(p.at); f.Add(p.cells.Count); f.Add(p.count); f.Add(p.left); f.Add(p.start); f.Add(p.rate); f.Add(p.carry); f.Add(p.pace); f.Add(p.brutes); f.Add(p.told);
            }
            f.Add(cityT); f.Add(cityGoal); f.Add(breakerUp); f.Add(breakerT); f.Add(dark); f.Add(mist);
            f.Add(rescue != null);
            if (rescue != null) { f.Add(rescue.house.id); f.Add(rescue.life); f.Add(rescue.people); }
            f.Add(risen.Count);
            for (int i = 0; i < risen.Count; i++) { f.Add(risen[i].x); f.Add(risen[i].y); f.Add(risen[i].z); f.Add(risen[i].w); }
            f.Add(noise.Count);
            for (int i = 0; i < noise.Count; i++) { f.Add(noise[i].x); f.Add(noise[i].y); f.Add(noise[i].z); }
            f.Add(dropTimer); f.Add(dropPoints.Count);
            for (int i = 0; i < dropPoints.Count; i++) { f.Add(dropPoints[i]); f.Add(dropLife[i]); f.Add(dropWave[i]); }
            parts[5] = f.h;

            // Everything in the air: shells, stones, bombs still to fall, bursts owed, fire on the ground, the
            // gunship, the AC-130, and helicopters on their way down.
            f = Fnv.New();
            f.Add(nades.Count);
            for (int i = 0; i < nades.Count; i++) { var n = nades[i]; f.Add(n.from); f.Add(n.to); f.Add(n.k); f.Add(n.dur); f.Add(n.radius); f.Add(n.damage); f.Add(n.src); }
            f.Add(rocks.Count);
            for (int i = 0; i < rocks.Count; i++) { var r = rocks[i]; f.Add(r.from); f.Add(r.to); f.Add(r.k); f.Add(r.dur); f.Add(!ReferenceEquals(r.at, null) ? r.at.id : 0); f.Add(r.st != null ? r.st.id : 0); }
            HashLasers(ref f);
            f.Add(bombRuns.Count);
            for (int i = 0; i < bombRuns.Count; i++) { var b = bombRuns[i]; f.Add(b.at); f.Add(b.axis); f.Add(b.wait); f.Add(b.k); }
            f.Add(bursts.Count);
            foreach (var q in bursts) f.Add(q);
            f.Add(fireZones.Count);
            for (int i = 0; i < fireZones.Count; i++) { f.Add(fireZones[i].pos); f.Add(fireZones[i].radius); f.Add(fireZones[i].life); }
            // A gunship gone and a wreck on the ground change nothing more, and how long they linger is the frame's.
            for (int i = 0; i < flying.Count; i++) if (!ReferenceEquals(flying[i], null) && !flying[i].gone) flying[i].Hash(ref f);
            for (int i = 0; i < falling.Count; i++) if (!ReferenceEquals(falling[i], null) && !falling[i].Down) falling[i].Hash(ref f);
            f.Add(!ReferenceEquals(spectre, null));
            if (!ReferenceEquals(spectre, null)) spectre.Hash(ref f);
            parts[6] = f.h;

            // The city: what stands, what is held, what is inside, what is about to come down, and the ground itself.
            f = Fnv.New();
            var bs = city.buildings;
            for (int i = 0; i < bs.Count; i++)
            {
                var b = bs[i];
                f.Add((b.destroyed ? 1 : 0) | (b.secured ? 2 : 0) | (b.rubble ? 4 : 0) | (b.searched ? 8 : 0) | (b.cache ? 16 : 0) | (b.fob != null ? 32 : 0));
                f.Add(b.loot); f.Add(b.infested); f.Add(b.search); f.Add(b.roofT); f.Add(b.door); f.Add(b.fuse); f.Add(b.garrison.Count);
            }
            f.Add(falls.Count);
            for (int i = 0; i < falls.Count; i++) { f.Add(falls[i].b.id); f.Add(falls[i].t); f.Add(falls[i].struck); }
            f.Add(grid.solid);
            parts[7] = f.h;

            f = Fnv.New();
            for (int i = 0; i < 8; i++) f.Add(parts[i]);
            return f.h;
        }

        // For the bench (-hash): called at the end of every tick, so a line is written at the same point of the
        // same tick whatever the frames did.
        public System.Action<Game> afterTick;

        void Update()
        {
            ComputeView();
            UpdateCutaway();
            Ui.Fight = state == GameState.Playing && !Held && waveActive;
            msStep = horde.msTick = 0;
            inTick = false;
            // A ranked run counts every real second it stands still.
            if (mode == Mode.Ranked && (state == GameState.Paused || state == GameState.Playing && Held)) pausedFor += Time.unscaledDeltaTime;
            if (mode == Mode.Replay) { ReplayFrame(); return; }
            // Paused, over, or held by a draft or the tech screen: no ticks, and the picture stays where it was.
            if (state != GameState.Playing) return;
            if (mode == Mode.Coop) SendOutbox();
            if (draftDue && spectre == null)
            {
                // The draft does not open under a hand that is busy (placing, aiming, drawing an order, a finger or a
                // button down): it waits for it to be free. Until then UPGRADE in the header opens it.
                if (!autopilot && !Bench.Running && ctrl.Busy) draftHold = 0.25f;
                // Nor over a banner just up ("WAVE 3 REPELLED", its bounty): that is read first, at any game speed.
                else if (!autopilot && !Bench.Running && hud.BannerFresh) draftHold = Mathf.Max(draftHold, 0.05f);
                else if ((draftHold -= Time.unscaledDeltaTime) <= 0)
                {
                    // In co-op the cards come up by themselves only for whoever picks this time; the others are told
                    // who does and keep fighting (UPGRADE in the header shows them the cards).
                    if (mode == Mode.Coop && !MayTake) { draftDue = false; hud.Toast(DraftNote()); }
                    else OpenDraft(true);
                }
            }
            // An order given while held (a card taken, new cards) runs on one tick of its own.
            if (Held) { if (pending.Count > 0) Step(); return; }
            // The bench runs exactly one tick a frame, however long the frame took (unless it was asked for frames
            // of another length, to try the counting below without a screen).
            int ticks = 1;
            if (!Bench.OneTick)
            {
                // Time.deltaTime already carries the game speed (Time.timeScale is 1, 2 or 3): faster is more ticks.
                owed += Time.deltaTime;
                ticks = (int)(owed / TickDt);
                if (mode != Mode.Coop)
                {
                    owed -= ticks * TickDt;
                    // Whole ticks past the most a frame may run are dropped.
                    if (ticks > MaxTicks) ticks = MaxTicks;
                }
            }
            if (mode == Mode.Coop)
            {
                // In co-op a tick runs only once its turn has come: the clock's time is paid out only for the ticks
                // that ran, and at most a turn of it is kept while waiting, so the picture holds on the last tick
                // (Alpha 1) instead of jumping back, and nothing is owed in a lump afterwards.
                ticks = CoopTicks(ticks);
                if (!Bench.OneTick) owed = Mathf.Clamp(owed - ticks * TickDt, 0f, coopTpt * TickDt);
            }
            for (int i = 0; i < ticks && state == GameState.Playing && !Held; i++)
            {
                // A co-op client catching up stops when the frame's time for it is spent (Game.CoopTicks).
                if (i >= MaxTicks && mode == Mode.Coop && Time.realtimeSinceStartup > catchUpUntil) break;
                // The AC-130's trigger is read between the ticks of a frame too (Spectre.Ask).
                if (i > 0 && spectre != null) spectre.Ask();
                Step();
            }
            Alpha = Bench.OneTick ? 1f : Mathf.Clamp01(owed / TickDt);
        }

        // After every tick of the frame: what moved in them is drawn part-way to where they put it.
        void LateUpdate()
        {
            if (Bench.Blind || mode == Mode.Replay) return;
            for (int i = 0; i < units.Count; i++) units[i].Draw(Alpha);
            for (int i = 0; i < falling.Count; i++) if (falling[i] != null) falling[i].unit.Draw(Alpha);
            DrawShells(Alpha);
            DrawStrikes(Alpha);
            DrawDread();
            DrawDrops(Alpha);
            DrawFinale();
            DrawBurn();
            DrawRings();
        }

        // The post after it has gone up: embers on the wreck and a column of smoke leaning off with the wind, for a
        // couple of minutes behind the end panel. Drawn only, on the unscaled clock.
        void DrawBurn()
        {
            if (finaleBurnUntil < 0f) return;
            if (state != GameState.Ended || hq == null || Time.unscaledTime > finaleBurnUntil) { finaleBurnUntil = -1f; return; }
            finaleBurnT -= Time.unscaledDeltaTime;
            if (finaleBurnT > 0f) return;
            finaleBurnT = 0.16f;
            Vector3 p = hq.pos;
            fx.Flame(p + new Vector3(Random.Range(-3.5f, 3.5f), 0.2f, Random.Range(-2.5f, 2.5f)), Random.Range(0.7f, 1.6f));
            if (Random.value < 0.45f) fx.Smoke(p + new Vector3(Random.Range(-1.5f, 1.5f), Random.Range(2f, 4f), Random.Range(-1.5f, 1.5f)), Random.Range(4f, 6.5f), Random.Range(6f, 9f));
        }

        // A soft ring in the team's colour on the ground under every man and vehicle of ours that is out in the open,
        // drawn over the dead (lifted clear of them) so our own can be found in a fight at any height. One instanced
        // draw. Not under men on roofs, inside or in the air, and gone with the run.
        static readonly Matrix4x4[] ringM = new Matrix4x4[512];
        static Mesh ringQuad;
        static Material ringMat;
        static readonly Color RingColour = new Color(0.32f, 0.8f, 1f, 0.8f);

        void DrawRings()
        {
            // Not behind the title either: there the field is scenery.
            if (state == GameState.Ended || state == GameState.Title || units.Count == 0) return;
            if (ringMat == null)
            {
                const int S = 64;
                var tex = new Texture2D(S, S, TextureFormat.RGBA32, true) { name = "TeamRing", wrapMode = TextureWrapMode.Clamp };
                var px = new Color32[S * S];
                for (int y = 0; y < S; y++)
                for (int x = 0; x < S; x++)
                {
                    float dx = (x + 0.5f) / S * 2f - 1f, dy = (y + 0.5f) / S * 2f - 1f, r = Mathf.Sqrt(dx * dx + dy * dy);
                    float band = Mathf.Clamp01(1f - Mathf.Abs(r - 0.8f) / 0.13f), fill = r < 0.8f ? 0.22f : 0f;
                    float a = Mathf.Max(band * band * (3f - 2f * band), fill) * Mathf.Clamp01((1f - r) / 0.06f);
                    px[y * S + x] = new Color32(255, 255, 255, (byte)(a * 255f));
                }
                tex.SetPixels32(px);
                tex.Apply(true, true);
                ringMat = Mats.Decal(tex, RingColour);
                ringQuad = MeshGen.GroundQuad(1f);
            }
            int n = 0;
            for (int i = 0; i < units.Count && n < ringM.Length; i++)
            {
                var u = units[i];
                if (u == null || u.dead || u.Sheltered) continue;
                Vector3 p = u.Drawn;
                float d = (u.radius + (u.Infantry ? 0.45f : 0.7f)) * 2f;
                ringM[n++] = Matrix4x4.TRS(new Vector3(p.x, 0.34f, p.z), Quaternion.identity, new Vector3(d, 1f, d));
            }
            if (n == 0) return;
            var rp = new RenderParams(ringMat) { shadowCastingMode = ShadowCastingMode.Off, receiveShadows = false, worldBounds = new Bounds(Vector3.zero, Vector3.one * 2000f) };
            Graphics.RenderMeshInstanced(rp, ringQuad, 0, ringM, n);
        }

        // An airstrike as it is seen and heard (Fx.DrawStrikes, which also starts the jets' sound): each bomb run's
        // line, its bombs and when its first falls, on the game's clock drawn part-way between ticks. Read only.
        void DrawStrikes(float a)
        {
            float clock = elapsed - (1f - a) * TickDt;
            for (int i = 0; i < bombRuns.Count; i++)
            {
                var r = bombRuns[i];
                fx.StrikeRun(r, r.at, r.axis, up.strikes, elapsed + r.wait - r.k * 0.08f, clock);
            }
            fx.DrawStrikes(clock);
        }

        // A wave coming, as it is seen and heard: when it begins the edges darken and a drone (and on a twist wave
        // the siren) sounds under the horn; as each push sets off, its side of the screen breathes red and a throng
        // is heard from there. Read only: what has been shown is kept here, out of the hash and the tick.
        bool dreadOn;
        int dreadWave;
        readonly List<Push> dreaded = new List<Push>();

        void DrawDread()
        {
            if (!waveActive) { dreadOn = false; return; }
            if (!dreadOn || wave != dreadWave)
            {
                dreadOn = true;
                dreadWave = wave;
                dreaded.Clear();
                fx.Dread();
                sfx.Dread(twist != Twist.None);
            }
            for (int i = 0; i < pushes.Count; i++)
            {
                var p = pushes[i];
                if (waveClock < p.start || dreaded.Contains(p)) continue;
                fx.DreadFrom(p.at);
                sfx.Throng(fx.EdgeOf(p.at).x, dreaded.Count == 0);
                dreaded.Add(p);
            }
        }

        // Milliseconds the frame's ticks took.
        public float msStep;

        void Step()
        {
            float started = Time.realtimeSinceStartup;
            StepInner(TickDt);
            msStep += (Time.realtimeSinceStartup - started) * 1000f;
        }

        void StepInner(float dt)
        {
            Tick++;
            elapsed = Tick * TickDt;
            // The opening film's own events (its air strikes, the landing, the men getting out) first.
            if (film != null) film.Tick(dt);
            // Then the orders due now (the player's, the relay's or the log's), then the autopilot's, which run as given.
            inTick = true;
            horde.src = SrcNone;
            RunOrders();
            if (autopilot) Autopilot(dt);
            hqAlarm -= dt;
            if (draftWait > 0 && spectre == null && (draftWait -= dt) <= 0) draftDue = true;
            // A call coming ready is announced the moment it does.
            if (airstrikeReady > 0 && (airstrikeReady -= dt) <= 0) { airstrikeReady = 0; sfx.Say("strike_ready", 5f); }
            if (gunshipReady > 0 && (gunshipReady -= dt) <= 0) { gunshipReady = 0; sfx.Say("gunship_ready", 5f); }
            if (spectreReady > 0 && (spectreReady -= dt) <= 0) { spectreReady = 0; sfx.Say("spectre_ready", 5f); }

            foreach (int c in touched) unitCell[c] = null;
            touched.Clear();
            for (int i = 0; i < units.Count; i++)
            {
                var u = units[i];
                // Where it stands before this tick moves it, for the frames drawn between ticks.
                u.Keep();
                Vector3 p = u.transform.position;
                int c = MapGrid.CY(p.z) * MapGrid.N + MapGrid.CX(p.x);
                u.nextInCell = unitCell[c];
                unitCell[c] = u;
                touched.Add(c);
            }

            flowTimer -= dt;
            if (flowTimer <= 0)
            {
                flowTimer = 0.35f;
                RebuildFlow();
            }

            // Who does the hurting is set before each part that can (ZombieHorde.src); the score puts kills down to it.
            horde.src = SrcNone;
            TickWaves(dt);
            TickStrikes(dt);
            TickGrenades(dt);
            TickRocks(dt);
            TickBursts();
            horde.src = SrcNone;
            horde.Tick(dt);
            if (ledger.current != null && horde.count > ledger.current.livePeak) ledger.current.livePeak = horde.count;
            if (up.lastMan) LastStand = FieldForce() <= 10;
            // Idle men near a building being bitten go to it (after the bites, before the men's own steps).
            TickGuard();
            for (int i = 0; i < units.Count; i++)
            {
                var u = units[i];
                if (u.dead) continue;
                horde.src = SrcUnit + (int)u.type;
                u.Tick(dt);
            }
            TickAir(dt);
            TickNests(dt);
            horde.src = SrcMortar;
            TickWorks(dt);
            horde.src = SrcNone;
            TickSites(dt);
            // Buildings already coming down, then the fuses that bring down more (a new fall starts counting next tick).
            horde.src = SrcCharge;
            TickFalls(dt);
            TickCharges(dt);
            horde.src = SrcNone;
            if (waveActive && state == GameState.Playing) Drain(scDrain);
            for (int i = alarms.Count - 1; i >= 0; i--) if ((alarms[i].life -= dt) <= 0) alarms.RemoveAt(i);
            TickEconomy(dt);
            TickDrops(dt);
            for (int i = units.Count - 1; i >= 0; i--)
            {
                if (!units[i].dead) continue;
                ctrl.selected.Remove(units[i]);
                units.RemoveAt(i);
            }

            for (int i = fireZones.Count - 1; i >= 0; i--)
            {
                var z = fireZones[i];
                z.life -= dt;
                if (z.life <= 0) { fireZones.RemoveAt(i); continue; }
                float heat = Mathf.Clamp01(z.life / 3f);
                if (Random.value < dt * 48f * heat)
                {
                    Vector2 o = Random.insideUnitCircle * z.radius;
                    fx.Flame(z.pos + new Vector3(o.x, 0.1f, o.y), 2.6f);
                }
                if (Random.value < dt * 3f) fx.Smoke(z.pos + new Vector3(Random.Range(-3f, 3f), 2.5f, Random.Range(-3f, 3f)), Random.Range(4f, 7f), Random.Range(3.5f, 5.5f));
                if (Random.value < dt * 4f) sfx.Crackle(z.pos);
                if (Random.value < dt * 5f) fx.Glow(z.pos, Palette.Fire, 30f * heat, 20f, 0.3f);
            }
            inTick = false;
            if (waveDone) { waveDone = false; WaveDone(); }
            if (state == GameState.Ended) RunDone();
            // Not for ticks far behind the turns in hand (a reload catching up): the relay keeps only the last 20 rows
            // and has long compared or forgotten those, and a fast catch-up would send more than its 100 frames a second.
            if (mode == Mode.Coop && Tick % 30 == 0 && turnsIn * coopTpt - Tick <= 600) HordeCoopHash(Tick, Hash().ToString("x16"));
            if (afterTick != null) afterTick(this);
        }

        // Machine-gun nests fire on their own at anything in sight.
        void TickNests(float dt)
        {
            for (int i = 0; i < structures.Count; i++)
            {
                var s = structures[i];
                if (s.type != StructType.Nest || s.dead) continue;
                s.cooldown -= dt;
                if (s.cooldown > 0) continue;
                int t = horde.FindNearest(s.pos.x, s.pos.z, 30f, true);
                if (t < 0) { s.cooldown = 0.25f; continue; }
                s.cooldown = s.level > 1 ? 0.05f : 0.1f;
                horde.src = SrcNest;
                Vector3 target = new Vector3(horde.px[t], 1.1f, horde.pz[t]);
                float aim = Mathf.Atan2(target.x - s.pos.x, target.z - s.pos.z) * Mathf.Rad2Deg;
                Vector3 muzzle = NestShot(s, aim);
                horde.Damage(t, nestDamage * up.guns);
                fx.Tracer(muzzle, target);
                fx.Muzzle(muzzle, 0.95f, (target - muzzle).normalized);
                sfx.Play(sfx.mg, s.pos, 0.3f, Random.Range(0.95f, 1.1f), 0.07f);
            }
        }

        // Supply drops land out in the streets. Send someone to grab them, or lose them.
        public readonly List<Vector3> dropPoints = new List<Vector3>();
        readonly List<GameObject> dropObjects = new List<GameObject>();
        readonly List<float> dropLife = new List<float>();
        // The wave each crate came down in (0: in a break). Only a crate of the wave on now scores as field work.
        readonly List<int> dropWave = new List<int>();
        float dropTimer = 55f;
        // A supply drop's worth and how long between drops.
        public static int CratePay = 200;
        public static float crateMin = 70f, crateMax = 100f;
        public float DropLife(int i) { return dropLife[i]; }

        void TickDrops(float dt)
        {
            dropTimer -= dt;
            if (dropTimer <= 0 && wave >= 1 && !Idle)
            {
                dropTimer = Rng.Field.Range(crateMin, crateMax);
                for (int tries = 0; tries < 60; tries++)
                {
                    int x = Rng.Field.Range(4, MapGrid.N - 4), y = Rng.Field.Range(4, MapGrid.N - 4);
                    int c = y * MapGrid.N + x;
                    if (grid.solid[c] != MapGrid.Open || grid.ground[c] != MapGrid.Road) continue;
                    Vector3 p = MapGrid.Center(x, y);
                    float d = (p - hq.pos).magnitude;
                    if (d < 55f || d > 140f) continue;
                    // Drawn coming down under a parachute (DropView, DrawDrops); where and when it can be taken is as before.
                    var go = DropView(p);
                    dropPoints.Add(p);
                    dropObjects.Add(go);
                    dropLife.Add(80f);
                    dropWave.Add(waveActive ? wave : 0);
                    sfx.Ui(sfx.buy, 0.7f, 1.3f);
                    hud.Toast(L.F("Supply drop on the streets. Reach it for +{0}", CratePay));
                    break;
                }
            }
            for (int i = dropPoints.Count - 1; i >= 0; i--)
            {
                dropLife[i] -= dt;
                bool taken = UnitWithin(dropPoints[i], 4.5f);
                // (Its signal smoke is drawn with it: DrawDrops.)
                if (!taken && dropLife[i] > 0) continue;
                if (taken)
                {
                    if (waveActive && dropWave[i] == wave && cratesWave < scCrateWave) { cratesWave++; ScoreFieldWork(scCrate); }
                    Earn(CratePay, Source.Crates);
                    sfx.Ui(sfx.buy, 0.8f);
                    hud.Toast(L.F("Supply drop recovered: +{0}", CratePay));
                }
                else hud.Toast(L.T("Supply drop lost"));
                Destroy(dropObjects[i]);
                dropPoints.RemoveAt(i);
                dropObjects.RemoveAt(i);
                dropLife.RemoveAt(i);
                dropWave.RemoveAt(i);
            }
        }

        // ---- a supply drop as it is seen (drawn only) --------------------------------------------------
        // Two crates lashed crosswise under a parachute, floating down for DropFall seconds from DropHigh and swaying on
        // the lines; on landing the canopy collapses beside them and lies there, with the marker flag, until the drop is
        // taken or lost (TickDrops destroys the object then). On the game's clock, so a pause holds it in the air.
        const float DropFall = 4f, DropHigh = 30f, ChuteSize = 0.5f, ChuteHang = 5.6f, CrateSize = 1.5f;
        class DropLook { public GameObject go; public Transform swing, chute, flag, lines, heap; public float born, spin, yaw, smokeT; public Vector3 lay, hang, at, rim; public bool down, flat; }
        // An olive canopy (the model's own green was a lime lily pad), and the drop's marker flag in signal orange.
        static readonly Color ChuteColour = new Color(0.36f, 0.38f, 0.26f), DropFlagColour = new Color(0.95f, 0.36f, 0.08f);
        static Material chuteMat, lineMat;
        static Mesh lobeMesh;

        // A low dome, for the spent canopy lying in a few lumps where the air went out of it.
        static Mesh Lobe()
        {
            if (lobeMesh != null) return lobeMesh;
            const int seg = 12, rings = 4;
            var v = new List<Vector3>();
            var t = new List<int>();
            for (int r = 0; r <= rings; r++)
            {
                float a = r / (float)rings * Mathf.PI * 0.5f, y = Mathf.Sin(a), w = Mathf.Cos(a);
                for (int i = 0; i < seg; i++)
                {
                    float b = i / (float)seg * Mathf.PI * 2f;
                    // A little ragged at the rim, so it reads as cloth and not as a lid.
                    float rag = r == 0 ? 1f + 0.08f * Mathf.Sin(i * 2.7f) : 1f;
                    v.Add(new Vector3(Mathf.Cos(b) * w * rag, y, Mathf.Sin(b) * w * rag));
                }
            }
            for (int r = 0; r < rings; r++)
            for (int i = 0; i < seg; i++)
            {
                int a0 = r * seg + i, a1 = r * seg + (i + 1) % seg, b0 = a0 + seg, b1 = a1 + seg;
                t.Add(a0); t.Add(b0); t.Add(a1); t.Add(a1); t.Add(b0); t.Add(b1);
            }
            lobeMesh = new Mesh { name = "Lobe" };
            lobeMesh.SetVertices(v);
            lobeMesh.SetTriangles(t, 0);
            lobeMesh.RecalculateNormals();
            lobeMesh.RecalculateBounds();
            return lobeMesh;
        }
        readonly List<DropLook> dropLooks = new List<DropLook>();

        GameObject DropView(Vector3 p)
        {
            var go = new GameObject("SupplyDrop");
            go.transform.SetParent(world, false);
            go.transform.position = p;
            if (Bench.Blind) return go;
            var d = new DropLook { go = go, at = p, born = elapsed, spin = Random.Range(-14f, 14f), yaw = Random.Range(0f, 360f) };
            // Someone already standing there takes it on the next tick: it is drawn landing at once, not vanishing in the air.
            if (UnitWithin(p, 12f)) d.born -= DropFall - 0.7f;
            d.swing = new GameObject("Swing").transform;
            d.swing.SetParent(go.transform, false);
            d.swing.localPosition = new Vector3(0, DropHigh + ChuteHang, 0);
            d.swing.localRotation = Quaternion.Euler(0, d.yaw, 0);
            var load = new GameObject("Load").transform;
            load.SetParent(d.swing, false);
            load.localPosition = new Vector3(0, -ChuteHang, 0);
            var crate = EnvLibrary.Model("wooden_military_crate");
            float top = 0f;
            if (crate != null)
            {
                float h = EnvLibrary.ModelSize("wooden_military_crate").y * CrateSize;
                for (int i = 0; i < 2; i++)
                {
                    var c = Instantiate(crate, load).transform;
                    c.localPosition = new Vector3(0, i * h, 0);
                    c.localRotation = Quaternion.Euler(0, i * 90f + Random.Range(-4f, 4f), 0);
                    c.localScale = Vector3.one * CrateSize;
                }
                top = 2f * h;
            }
            else
            {
                var mb = new MeshBuilder();
                mb.Box(new Vector3(0, 0.6f, 0), new Vector3(1.6f, 1.2f, 1.6f), Quaternion.identity, 0);
                var box = new GameObject("Crate");
                box.transform.SetParent(load, false);
                box.AddComponent<MeshFilter>().sharedMesh = mb.Build("Crate");
                box.AddComponent<MeshRenderer>().sharedMaterial = Mats.Lit(Palette.Uniform, 0.05f);
                top = 1.2f;
            }
            var chute = EnvLibrary.Model("parachute");
            if (chute != null)
            {
                d.chute = Instantiate(chute, load).transform;
                d.hang = new Vector3(0, top, 0);
                d.chute.localPosition = d.hang;
                d.chute.localScale = Vector3.one * ChuteSize;
                if (chuteMat == null) chuteMat = Mats.Lit(ChuteColour, 0.05f);
                if (lineMat == null) lineMat = Mats.Lit(new Color(0.16f, 0.15f, 0.13f), 0.1f);
                var bounds = new Bounds(d.chute.position, Vector3.zero);
                bool any = false;
                foreach (var r in d.chute.GetComponentsInChildren<MeshRenderer>())
                {
                    var ms = r.sharedMaterials;
                    for (int m = 0; m < ms.Length; m++) ms[m] = chuteMat;
                    r.sharedMaterials = ms;
                    if (any) bounds.Encapsulate(r.bounds); else { bounds = r.bounds; any = true; }
                }
                // The rigging: four lines from the top of the load to the canopy's rim.
                Vector3 lo = load.InverseTransformPoint(new Vector3(bounds.center.x, bounds.min.y, bounds.center.z));
                float rim = Mathf.Max(0.8f, Mathf.Min(bounds.extents.x, bounds.extents.z) * 0.85f);
                d.rim = new Vector3(rim, Mathf.Max(lo.y + bounds.size.y * 0.25f, top + 1.5f), rim);
                var lines = new GameObject("Lines").transform;
                lines.SetParent(load, false);
                for (int i = 0; i < 4; i++)
                {
                    float ang = (45f + i * 90f) * Mathf.Deg2Rad;
                    Vector3 from = new Vector3(Mathf.Cos(ang) * 0.35f, top, Mathf.Sin(ang) * 0.35f), to = new Vector3(Mathf.Cos(ang) * rim, d.rim.y, Mathf.Sin(ang) * rim);
                    var ln = new GameObject("Line");
                    ln.AddComponent<MeshFilter>().sharedMesh = meshCube;
                    ln.AddComponent<MeshRenderer>();
                    ln.transform.SetParent(lines, false);
                    ln.transform.localPosition = (from + to) * 0.5f;
                    ln.transform.localRotation = Quaternion.LookRotation(to - from);
                    ln.transform.localScale = new Vector3(0.035f, 0.035f, (to - from).magnitude);
                    var lr = ln.GetComponent<MeshRenderer>();
                    lr.sharedMaterial = lineMat;
                    lr.shadowCastingMode = ShadowCastingMode.Off;
                }
                d.lines = lines;
            }
            // Where the canopy will lie once it has come down: off to one side of the crates, as the wind takes it.
            float a = Random.Range(0f, Mathf.PI * 2f);
            d.lay = new Vector3(Mathf.Cos(a) * 3.4f, 0.04f, Mathf.Sin(a) * 3.4f);
            d.flag = Flag(go.transform, new Vector3(1.4f, 0, 1.1f), DropFlagColour, true).transform;
            d.flag.gameObject.SetActive(false);
            dropLooks.Add(d);
            return go;
        }

        void DrawDrops(float a)
        {
            float now = elapsed - (1f - a) * TickDt;
            for (int i = dropLooks.Count - 1; i >= 0; i--)
            {
                var d = dropLooks[i];
                if (d.go == null)
                {
                    // Taken (or lost) before it was drawn down: a puff where it would have landed.
                    if (!d.down && state != GameState.Ended) fx.Dust(d.at, 1.5f, 6, 2.2f, 1.2f);
                    dropLooks.RemoveAt(i);
                    continue;
                }
                float t = Mathf.Max(0f, now - d.born);
                // The flag stirs in the wind.
                if (d.flag != null) d.flag.localRotation = Quaternion.Euler(0, Mathf.Sin(Time.time * 2.3f + d.yaw) * 12f + Mathf.Sin(Time.time * 5.1f) * 4f, 0);
                if (t >= DropFall && Time.deltaTime > 0f && (d.smokeT -= Time.deltaTime) <= 0f)
                {
                    // Orange signal smoke from beside the crates, so the drop can be found from anywhere on the map.
                    d.smokeT = Random.Range(0.25f, 0.45f);
                    fx.Signal(d.at + new Vector3(0.6f, 0.4f, -0.5f));
                }
                if (t < DropFall)
                {
                    // Coming down at a steady rate, swinging on its lines about the canopy and turning slowly.
                    float h = DropHigh * (1f - t / DropFall);
                    d.swing.localPosition = new Vector3(0, h + ChuteHang, 0);
                    d.swing.localRotation = Quaternion.Euler(8f * Mathf.Sin(t * 2.9f), d.yaw + d.spin * t, 5f * Mathf.Sin(t * 2.1f + 1f));
                    continue;
                }
                if (!d.down)
                {
                    d.down = true;
                    d.yaw += d.spin * DropFall;
                    d.swing.localPosition = new Vector3(0, ChuteHang, 0);
                    d.swing.localRotation = Quaternion.Euler(0, d.yaw, 0);
                    // The lay was picked in the world's frame: into the load's turning.
                    d.lay = Quaternion.Inverse(d.swing.localRotation) * d.lay;
                    d.flag.gameObject.SetActive(true);
                    Vector3 p = d.go.transform.position;
                    fx.Dust(p, 2f, 8, 2.5f, 1.5f);
                    if (sfx.place != null) sfx.Play(sfx.place, p, 0.7f, 0.8f, 0.05f);
                }
                // The canopy spills its air and comes down beside the crates over a second and a half, then lies there in
                // three or four lumps on its lines; the flag goes up.
                float k = Mathf.Clamp01((t - DropFall) / 1.5f), e = k * k * (3f - 2f * k);
                if (d.flat) continue;
                d.flat = k >= 1f;
                if (d.chute != null)
                {
                    d.chute.localScale = new Vector3(ChuteSize * (1f - 0.3f * e), ChuteSize * Mathf.Lerp(1f, 0.15f, e), ChuteSize * (1f - 0.1f * e));
                    d.chute.localPosition = Vector3.Lerp(d.hang, d.lay, e);
                    if (d.lines != null) d.lines.localScale = new Vector3(1f, Mathf.Lerp(1f, 0.05f, e), 1f);
                    if (d.flat) Heap(d);
                }
                float f = Mathf.Clamp01((t - DropFall) / 0.3f);
                d.flag.localScale = new Vector3(1f, Mathf.Max(0.01f, Ease.OutBack(f)), 1f);
            }
        }

        // The spent canopy on the ground: three or four low lumps of cloth in a row away from the crates, with its lines
        // running back to the load. Replaces the canopy model once it is down.
        void Heap(DropLook d)
        {
            if (d.chute == null) return;
            var load = d.chute.parent;
            d.chute.gameObject.SetActive(false);
            if (d.lines != null) d.lines.gameObject.SetActive(false);
            var heap = new GameObject("Canopy").transform;
            heap.SetParent(load, false);
            Vector3 dir = new Vector3(d.lay.x, 0, d.lay.z);
            if (dir.sqrMagnitude < 0.01f) dir = Vector3.forward;
            dir.Normalize();
            heap.localRotation = Quaternion.LookRotation(dir);
            int lumps = Random.Range(3, 5);
            float z = 1.6f;
            for (int i = 0; i < lumps; i++)
            {
                var g = new GameObject("Lobe");
                g.transform.SetParent(heap, false);
                float w = Random.Range(0.9f, 1.5f) * (i == 0 ? 0.8f : 1f), len = Random.Range(0.9f, 1.4f);
                g.transform.localPosition = new Vector3(Random.Range(-0.6f, 0.6f), 0.02f, z + len * 0.5f);
                g.transform.localRotation = Quaternion.Euler(0, Random.Range(-35f, 35f), 0);
                g.transform.localScale = new Vector3(w, Random.Range(0.22f, 0.42f), len);
                z += len * Random.Range(0.9f, 1.3f);
                g.AddComponent<MeshFilter>().sharedMesh = Lobe();
                var r = g.AddComponent<MeshRenderer>();
                r.sharedMaterial = chuteMat;
                r.shadowCastingMode = ShadowCastingMode.Off;
            }
            // The lines from the load out to the first lump, lying on the ground.
            for (int i = -1; i <= 1; i += 2)
            {
                var ln = new GameObject("Line");
                ln.AddComponent<MeshFilter>().sharedMesh = meshCube;
                ln.AddComponent<MeshRenderer>();
                ln.transform.SetParent(heap, false);
                ln.transform.localPosition = new Vector3(i * 0.3f, 0.03f, 0.95f);
                ln.transform.localRotation = Quaternion.Euler(0, i * -8f, 0);
                ln.transform.localScale = new Vector3(0.035f, 0.035f, 1.5f);
                var lr = ln.GetComponent<MeshRenderer>();
                lr.sharedMaterial = lineMat;
                lr.shadowCastingMode = ShadowCastingMode.Off;
            }
            d.heap = heap;
        }

        // Debug: jump straight to a late wave with the streets already packed. F9 in play.
        public void DebugWave(int target, int prefill)
        {
            if (state == GameState.Title) StartRun();
            wave = target - 1;
            waveActive = false;
            waveTimer = 0.2f;
            Earn(5000, Source.Debug);
            int placed = 0, tries = 0;
            float health = 30f + target * 5f;
            // Pack the streets around the cordon shoulder to shoulder.
            while (placed < prefill && tries++ < prefill * 20 && horde.count < HordeCap)
            {
                int x = Rng.Sim.Range(2, MapGrid.N - 2), y = Rng.Sim.Range(2, MapGrid.N - 2);
                int ci = y * MapGrid.N + x;
                if (grid.solid[ci] != MapGrid.Open || grid.ground[ci] == MapGrid.Lot) continue;
                Vector3 p = MapGrid.Center(x, y);
                float d = (p - hq.pos).magnitude;
                if (d < 50f || d > 210f) continue;
                for (int k = 0; k < 14 && placed < prefill; k++)
                {
                    bool brute = Rng.Sim.Value() < 0.012f;
                    if (horde.Spawn(p.x + Rng.Sim.Range(-0.95f, 0.95f), p.z + Rng.Sim.Range(-0.95f, 0.95f), brute ? health * 16f : health, brute ? 1.7f : Rng.Sim.Range(2.0f, 2.5f), brute ? 1.65f : 1f)) placed++;
                }
            }
            hud.Toast(L.P(horde.count, "Wave {1}: {0} hostile on the map", "Wave {1}: {0} hostiles on the map", target));
        }

        public void CallNextWave()
        {
            didCall = true;
            if (state == GameState.Playing && !waveActive && waveTimer > 1.5f)
            {
                // What the button says: a supply for every second saved, at most 60 (the film's seconds do not count).
                Earn(Mathf.RoundToInt(Mathf.Min(waveTimer, 60f)), Source.EarlyCall);
                // Points for the seconds of the break given up (no more than a break has), times the wave called.
                ScoreEarly(Mathf.RoundToInt(Mathf.Min(waveTimer, wave == 0 ? FirstWave : BreakTime)), wave + 1);
                waveTimer = 0.01f;
            }
        }

        // Where the next wave will break through, known from the end of the last one so it can be planned for.
        public readonly List<Vector3> gates = new List<Vector3>();
    }
}
