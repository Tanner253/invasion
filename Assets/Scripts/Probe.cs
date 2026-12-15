using System.Globalization;
using UnityEngine;

namespace Horde
{
    // Measures the web build from inside a real browser. Only there when the address ends in ?probe; the page
    // then drives it with unityInstance.SendMessage("Probe", ...) and reads the [probe] lines in the console.
    public class Probe : MonoBehaviour
    {
        Game game;
        float worst, sum, tick, draw, step, since;
        int frames, traced, tracedAt;

        // Set once any command here has changed the fight from outside the tick (money, men, infected, buildings,
        // damage, waves). The probe answers to any address with ?probe, release builds included, so a run it has
        // touched is not a fair one: a ranked or co-op submission must refuse a run while this is set.
        public static bool Changed { get; private set; }
        void Touch() { Changed = true; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (Application.platform != RuntimePlatform.WebGLPlayer || !Application.absoluteURL.Contains("?probe")) return;
            DontDestroyOnLoad(new GameObject("Probe", typeof(Probe)));
            Application.logMessageReceived += (m, s, t) => { if (t == LogType.Exception) Say("EXCEPTION " + m + " " + s.Replace("\n", " | ")); };
            Say("ready " + SystemInfo.graphicsDeviceName + " " + SystemInfo.graphicsDeviceVersion + " halfFloat " + SystemInfo.SupportsTextureFormat(TextureFormat.RGBAHalf) + " instancing " + SystemInfo.supportsInstancing);
        }

        static void Say(string s) { Debug.Log("[probe] " + s); }

        void Update()
        {
            if (game == null) game = FindFirstObjectByType<Game>();
            float dt = Time.unscaledDeltaTime;
            if (game == null) return;
            // Not in a ranked run or a replay: what it can do (supply, health, waves) is not for those.
            if (game.mode == Mode.Ranked || game.mode == Mode.Replay) { Say("off: " + game.mode); Destroy(gameObject); return; }
            frames++;
            sum += dt;
            worst = Mathf.Max(worst, dt);
            tick += game.horde.msTick;
            draw += game.horde.msDraw;
            step += game.msStep;
            traced = Fx.Traced;
        }

        public void Begin()
        { Touch();
            game.StartRun();
            game.waveTimer = 1e6f;
            game.Earn(20000 - game.supply, Source.Debug);
            foreach (var u in game.units) u.hp = u.maxHp = 1e6f;
            game.hq.hp = game.hq.maxHp = 1e7f;
            Say("began, units " + game.units.Count);
        }

        public void Cap(string n) { Touch(); Game.HordeCap = int.Parse(n, CultureInfo.InvariantCulture); }

        // A crowd with health enough to last while it is measured.
        public void Spawn(string n)
        { Touch();
            int want = int.Parse(n, CultureInfo.InvariantCulture), made = 0;
            Vector3 h = game.hq.pos;
            for (int k = 0; k < want * 6 && made < want; k++)
            {
                Vector3 p = h + new Vector3(Rng.Sim.Range(-60f, 60f), 0, Rng.Sim.Range(26f, 95f));
                if (game.grid.solid[MapGrid.CY(p.z) * MapGrid.N + MapGrid.CX(p.x)] != MapGrid.Open) continue;
                if (game.horde.Spawn(p.x, p.z, 1e5f, Rng.Sim.Range(2.2f, 4f))) made++;
            }
            Say("spawned " + made + ", horde " + game.horde.count);
        }

        public void Wipe() { Touch(); game.horde.Wipe(); }
        public void View(string d) { float f = float.Parse(d, CultureInfo.InvariantCulture); game.rig.Focus(game.hq.pos + new Vector3(0, 0, 24f), f); game.rig.distance = f; }
        public void Buy(string t) { Touch(); game.Buy((UnitType)System.Enum.Parse(typeof(UnitType), t)); Say("units " + game.units.Count); }
        public void Spectre() { Touch(); game.Earn(5000, Source.Debug); game.spectreReady = 0; Say("ac130 " + game.CallSpectre(game.hq.pos + new Vector3(0, 0, 34f), game.rig.yaw)); }
        public void Boom() { Touch(); game.Blast(game.hq.pos + new Vector3(0, 0.5f, 26f), 6f); }
        // Settings by name, so one build can be measured many ways:  cascades=1  distance=120  scale=0.75  msaa=1  post=0
        public void Set(string kv)
        {
            var p = kv.Split('=');
            float v = float.Parse(p[1], CultureInfo.InvariantCulture);
            var urp = (UnityEngine.Rendering.Universal.UniversalRenderPipelineAsset)UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline;
            if (p[0] == "cascades") urp.shadowCascadeCount = (int)v;
            else if (p[0] == "distance") urp.shadowDistance = v;
            else if (p[0] == "scale") urp.renderScale = v;
            else if (p[0] == "msaa") urp.msaaSampleCount = (int)v;
            else if (p[0] == "post") UnityEngine.Rendering.Universal.CameraExtensions.GetUniversalAdditionalCameraData(game.cam).renderPostProcessing = v > 0;
            else if (p[0] == "crowd") game.horde.hidden = v <= 0;
            else if (p[0] == "crowdshadows") game.horde.shadows = v > 0;
            else if (p[0] == "city") foreach (var b in game.city.buildings) { if (b.go != null) b.go.SetActive(v > 0); }
            Say("set " + kv);
        }

        public void Supply(string n) { Touch(); game.Earn(int.Parse(n), Source.Debug); }
        public void Draft() { Touch(); game.offersOwed++; game.offers = game.up.Draw(3, Rng.For(Rng.DraftStream, game.wave, 98 * 64 + game.offersOwed)); game.OpenDraft(true); }
        // For checking that two browsers (or a browser and the bench) are in the same state: the run seed, the tick
        // and the state hash. Seed starts the scene again on a given seed.
        public void Hash() { Say("hash seed " + game.seed + " tick " + game.Tick + " " + game.Hash().ToString("x16")); }
        public void Seed(string n) { Game.nextSeed = int.Parse(n, CultureInfo.InvariantCulture); game.Restart(); }
        public void Wave() { Touch(); game.waveTimer = 0.01f; }
        public void Lose() { Touch(); game.DamageStructure(game.hq, 1e7f); }
        public void Where(string type)
        {
            // Where the first of a kind is on the page, for a test to click.
            foreach (var u in game.units)
                if (u.type.ToString() == type) { Vector3 p = game.cam.WorldToScreenPoint(u.Drawn + Vector3.up); Say("at " + (int)p.x + "," + (int)(Screen.height - p.y) + " of " + Screen.width + "x" + Screen.height + " scale " + Ui.Scale); return; }
        }
        public void State() { Say("state " + game.state + " sel " + game.ctrl.selected.Count + " mode " + game.ctrl.mode + " structs " + game.structures.Count + " supply " + game.supply + " house " + (game.ctrl.house != null) + " picked " + game.ctrl.picked.Count + " touch " + Ui.Touch + " compact " + Ui.Compact + " size " + Ui.Size + " draft " + game.Drafting + " garrisoned " + game.units.FindAll(u => u.house != null).Count + " moving " + game.units.FindAll(u => u.Moving).Count + " rig " + game.rig.transform.position + " dist " + game.rig.distance + " street " + game.rig.street); }

        public void Auto() { Touch(); game.StartRun(); game.autopilot = true; Say("autopilot"); }

        // ---- test helpers for looking at the drawing; the page passes "a b c" (space separated) as one argument ----

        static string[] Args(string s) { return s.Split(new[] { ' ', ';' }, System.StringSplitOptions.RemoveEmptyEntries); }
        static float F(string s) { return float.Parse(s, CultureInfo.InvariantCulture); }
        Vector3 At(string dx, string dz) { return game.hq.pos + new Vector3(F(dx), 0, F(dz)); }

        // Place "Nest 6 20" or "Barracks -20 10 1": the type, an offset from the post, and a turn; the nearest free cell wins.
        public void Place(string a)
        { Touch();
            var p = Args(a);
            var t = (StructType)System.Enum.Parse(typeof(StructType), p[0]);
            Vector3 at = At(p[1], p[2]);
            int rot = p.Length > 3 ? int.Parse(p[3], CultureInfo.InvariantCulture) : 0;
            int cx = MapGrid.CX(at.x), cy = MapGrid.CY(at.z);
            var site = SiteSpec.Of(t);
            for (int r = 0; r < 12; r++)
                for (int dy = -r; dy <= r; dy++)
                    for (int dx = -r; dx <= r; dx++)
                    {
                        if (Mathf.Max(Mathf.Abs(dx), Mathf.Abs(dy)) != r) continue;
                        int x = cx + dx, y = cy + dy;
                        if (site != null && t != StructType.HQ)
                        {
                            if (game.SiteProblem(site, x, y, rot, null, null, out bool poor) != null) continue;
                            var s = game.PlaceSite(t, x, y, rot);
                            if (s != null) { Say("placed " + t + " at " + s.pos); return; }
                        }
                        else if (game.CanPlace(t, x, y) && game.TryPlace(t, x, y)) { Say("placed " + t + " at " + MapGrid.Center(x, y)); return; }
                    }
            Say("could not place " + a);
        }

        // Line "Sandbag x0 z0 x1 z1": a run of pieces between two offsets from the post.
        public void Line(string a)
        { Touch();
            var p = Args(a);
            var t = (StructType)System.Enum.Parse(typeof(StructType), p[0]);
            Vector3 f = At(p[1], p[2]), to = At(p[3], p[4]);
            var cells = new System.Collections.Generic.List<Vector2Int>();
            var yaws = new System.Collections.Generic.List<float>();
            int n = Mathf.Max(1, Mathf.CeilToInt(Vector3.Distance(f, to) / MapGrid.Cell));
            float yaw = Mathf.Atan2(to.x - f.x, to.z - f.z) * Mathf.Rad2Deg + 90f;
            for (int i = 0; i <= n; i++)
            {
                Vector3 q = Vector3.Lerp(f, to, i / (float)n);
                var c = new Vector2Int(MapGrid.CX(q.x), MapGrid.CY(q.z));
                if (!cells.Contains(c)) { cells.Add(c); yaws.Add(yaw); }
            }
            Say("line " + game.PlaceRun(t, cells, yaws) + " of " + cells.Count);
        }

        // Finish every building now (the next tick completes them).
        public void Rush() { Touch(); foreach (var s in game.structures) if (s.works != null && !s.works.Done) s.works.built = 0.995f; Say("rushed"); }

        // Upgrade every piece of a type to level 2.
        public void Up(string t)
        { Touch();
            var ty = (StructType)System.Enum.Parse(typeof(StructType), t);
            var run = game.structures.FindAll(s => s.type == ty && !s.dead);
            Say("upgraded " + game.Upgrade(run) + " " + run.Count);
        }

        // SpawnAt "dx dz n radius": a crowd in a disc at an offset from the post.
        public void SpawnAt(string a)
        { Touch();
            var p = Args(a);
            Vector3 c = At(p[0], p[1]);
            int want = int.Parse(p[2], CultureInfo.InvariantCulture), made = 0;
            float r = p.Length > 3 ? F(p[3]) : 6f;
            for (int k = 0; k < want * 6 && made < want; k++)
            {
                Vector2 o = Random.insideUnitCircle * r;
                Vector3 q = c + new Vector3(o.x, 0, o.y);
                if (game.grid.solid[MapGrid.CY(q.z) * MapGrid.N + MapGrid.CX(q.x)] != MapGrid.Open) continue;
                // Optional kind and speed support a repeatable close-up or a return-fire test.
                int kind = p.Length > 5 ? int.Parse(p[5], CultureInfo.InvariantCulture) : ZombieHorde.Plain;
                float pace = p.Length > 6 ? F(p[6]) : Random.Range(2.2f, 4f);
                if (kind >= 0 && kind <= ZombieHorde.Gunner && game.horde.Spawn(q.x, q.z, p.Length > 4 ? F(p[4]) : 1e5f, pace, 1f, kind)) made++;
            }
            Say("spawned " + made + ", horde " + game.horde.count);
        }

        // Brutes "dx dz n hp": n brutes in a small disc at an offset from the post, with that much health each.
        public void Brutes(string a)
        { Touch();
            var p = Args(a);
            Vector3 c = At(p[0], p[1]);
            int want = int.Parse(p[2], CultureInfo.InvariantCulture), made = 0;
            for (int k = 0; k < want * 6 && made < want; k++)
            {
                Vector2 o = Random.insideUnitCircle * 4f;
                Vector3 q = c + new Vector3(o.x, 0, o.y);
                if (game.grid.solid[MapGrid.CY(q.z) * MapGrid.N + MapGrid.CX(q.x)] != MapGrid.Open) continue;
                if (game.horde.Spawn(q.x, q.z, F(p[3]), 1.4f, 1.55f)) made++;
            }
            Say("brutes " + made + ", horde " + game.horde.count);
        }

        // Twist "Runners": the next wave's twist, with its countdown on (for the line under the wave).
        public void Twist(string t) { Touch(); game.nextTwist = (Game.Twist)System.Enum.Parse(typeof(Game.Twist), t); game.waveTimer = 29.5f; }

        // Toasts: four of the game's own lines at once, for the column they stack in.
        public void Toasts()
        {
            game.hud.Toast(L.T("Not enough supply"));
            game.hud.Toast(L.F("Group {0} set", 2));
            game.hud.Toast(L.F("{0} under attack: press the red pin to go there", L.T("Barracks")));
            game.hud.Toast(L.T("Goals and tips off: SETTINGS turns them back on"));
        }

        // Move "Humvee dx dz": every unit of a type walks or drives to an offset from the post.
        public void Move(string a)
        { Touch();
            var p = Args(a);
            Vector3 to = At(p[1], p[2]);
            int n = 0;
            foreach (var u in game.units) if (u.type.ToString() == p[0] && u.house == null) { u.MoveTo(to + new Vector3((n % 4) * 1.6f, 0, (n / 4) * 1.6f)); n++; }
            Say("moving " + n);
        }

        public void Street() { game.rig.ToggleStreet(); }

        // Look "dx dz dist [yaw pitch]": the camera on an offset from the post.
        public void Look(string a)
        {
            var p = Args(a);
            float d = F(p[2]);
            if (p.Length > 3) game.rig.yaw = F(p[3]);
            if (p.Length > 4) game.rig.pitch = F(p[4]);
            game.rig.Focus(At(p[0], p[1]), d);
            game.rig.distance = d;
        }

        // Hurt "Barracks 0.3": every piece of a type set to that share of its health; 0 destroys them.
        public void Hurt(string a)
        { Touch();
            var p = Args(a);
            var ty = (StructType)System.Enum.Parse(typeof(StructType), p[0]);
            float f = F(p[1]);
            foreach (var s in game.structures.ToArray())
            {
                if (s.type != ty || s.dead) continue;
                if (f <= 0) game.DamageStructure(s, 1e8f);
                else { s.hp = s.maxHp * f; game.DamageStructure(s, 0.01f); }
            }
            Say("hurt " + a);
        }

        // Strike "dx dz": an airstrike along x at an offset, with the tower check and rearm skipped.
        public void Strike(string a)
        { Touch();
            var p = Args(a);
            game.airstrikeReady = 0;
            game.Earn(2000, Source.Debug);
            Say("strike " + game.CallAirstrike(At(p[0], p[1]), Vector3.right));
        }

        public void Pause() { game.TogglePause(); }

        // Train "Rifle": one squad through the training queue, so it walks out of its building's door.
        public void Train(string t) { Touch(); Say("train " + game.Train((UnitType)System.Enum.Parse(typeof(UnitType), t))); }

        // Hud "0" hides the interface for clean pictures, "1" brings it back.
        public void Hud(string on) { if (Ui.Root != null) Ui.Root.style.display = on == "1" ? UnityEngine.UIElements.DisplayStyle.Flex : UnityEngine.UIElements.DisplayStyle.None; }

        // Long "1": the top bar's numbers at their longest (supply 12,345, force 120 / 120, score 1,234,567 x5, wave 25)
        // and every word on screen two fifths longer, as a translation might make them. For pictures of the layout.
        public void Long(string on) { stretch = on == "1"; }
        bool stretch;
        readonly System.Collections.Generic.Dictionary<UnityEngine.UIElements.Label, string> stretched = new System.Collections.Generic.Dictionary<UnityEngine.UIElements.Label, string>();

        // Seen: the opening film counts as seen, so the next run starts on the field.
        public void Seen() { PlayerPrefs.SetInt("introSeen", 1); PlayerPrefs.Save(); }

        // Cam "n": the camera over the next n frames: how far it moved each frame against the frame's length, the worst
        // jump, the longest frame, and how often the picture's settings or a building's height changed.
        public void Cam(string n) { camLeft = int.Parse(n, CultureInfo.InvariantCulture); camN = 0; camMax = camSum = camDtMax = camJerk = 0f; camCuts = camSteps = 0; camHas = false; }
        int camLeft, camN, camCuts, camSteps;
        float camMax, camSum, camDtMax, camJerk, camSpeedWas, camScaleWas, camHeightWas;
        Vector3 camWas;
        bool camHas;

        void TrackCam()
        {
            if (camLeft <= 0 || Camera.main == null) return;
            float dt = Time.unscaledDeltaTime;
            Vector3 p = Camera.main.transform.position;
            var urp = UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline as UnityEngine.Rendering.Universal.UniversalRenderPipelineAsset;
            float scale = urp != null ? urp.renderScale * 10 + urp.msaaSampleCount + urp.shadowDistance : 0f;
            float heights = 0f;
            foreach (var b in game.city.buildings) if (b.go != null) heights += b.go.transform.localScale.y;
            if (camHas)
            {
                float d = (p - camWas).magnitude, v = d / Mathf.Max(1e-4f, dt);
                camN++;
                camSum += d;
                camMax = Mathf.Max(camMax, d);
                camDtMax = Mathf.Max(camDtMax, dt);
                if (camN > 1) camJerk = Mathf.Max(camJerk, Mathf.Abs(v - camSpeedWas));
                camSpeedWas = v;
                if (Mathf.Abs(scale - camScaleWas) > 1e-3f) camSteps++;
                if (Mathf.Abs(heights - camHeightWas) > 1e-3f) camCuts++;
            }
            camHas = true;
            camWas = p;
            camScaleWas = scale;
            camHeightWas = heights;
            if (--camLeft == 0)
                Say("cam frames " + camN + " meanStep " + (camSum / Mathf.Max(1, camN)).ToString("F3") + "m maxStep " + camMax.ToString("F3") + "m maxDt " + (camDtMax * 1000f).ToString("F0")
                    + "ms speedJump " + camJerk.ToString("F2") + "m/s qualityChanges " + camSteps + " roofFrames " + camCuts + " state " + game.state);
        }

        void LateUpdate()
        {
            if (game == null) return;
            TrackCam();
            if (!stretch || Ui.Root == null) return;
            UnityEngine.UIElements.UQueryExtensions.Query<UnityEngine.UIElements.Label>(Ui.Root).ForEach(l =>
            {
                string t = l.text;
                if (string.IsNullOrEmpty(t)) return;
                if (stretched.TryGetValue(l, out string done) && done == t) return;
                if (l.ClassListContains("supply")) t = "12,345";
                else if (l.ClassListContains("force")) t = "120 / 120";
                else if (l.ClassListContains("score-n")) t = "1,234,567";
                else if (l.ClassListContains("score-x")) t = "x5";
                else if (l.ClassListContains("income")) t = "+12.5/s";
                t = System.Text.RegularExpressions.Regex.Replace(t, "WAVE \\d+", "WAVE 25");
                t = Longer(t);
                l.text = t;
                stretched[l] = t;
            });
        }

        // Each word of two letters or more, two fifths longer (its own first letters again); tags left alone.
        static string Longer(string s)
        {
            var sb = new System.Text.StringBuilder();
            int i = 0;
            while (i < s.Length)
            {
                if (s[i] == '<') { int e = s.IndexOf('>', i); if (e < 0) e = s.Length - 1; sb.Append(s, i, e - i + 1); i = e + 1; continue; }
                if (!char.IsLetter(s[i])) { sb.Append(s[i]); i++; continue; }
                int j = i;
                while (j < s.Length && char.IsLetter(s[j])) j++;
                string w = s.Substring(i, j - i);
                sb.Append(w);
                if (w.Length >= 2) sb.Append(w, 0, Mathf.CeilToInt(w.Length * 0.4f));
                i = j;
            }
            return sb.ToString();
        }

        public void Report()
        {
            int n = Mathf.Max(1, frames);
            Say("fps " + (n / Mathf.Max(0.001f, sum)).ToString("F1") + " worst " + (worst * 1000f).ToString("F0") + "ms | step " + (step / n).ToString("F1") + "ms tick " + (tick / n).ToString("F1") + " draw " + (draw / n).ToString("F1")
                + " | horde " + game.horde.count + " units " + game.units.Count + " kills " + game.horde.kills + " wave " + game.wave + " " + game.state + " | lods " + game.horde.drawn0 + "/" + game.horde.drawn1 + "/" + game.horde.drawn2
                + " | " + Screen.width + "x" + Screen.height + " mem " + (System.GC.GetTotalMemory(false) >> 20) + "MB"
                + " | bolts " + game.boltsFired + " hits " + game.boltsHit + " covered " + game.boltsCovered + " | tracers " + ((traced - tracedAt) / Mathf.Max(0.001f, sum)).ToString("F0") + "/s");
            frames = 0; sum = worst = tick = draw = step = 0;
            tracedAt = traced;
        }
    }
}
