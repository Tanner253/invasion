using System.Collections.Generic;
using UnityEngine;

namespace Horde
{
    // What each kind of defence is: one row of numbers per type, read by everything that needs them.
    public class StructSpec
    {
        public StructType type;
        public string name, plural, text, upName, upText;
        public int cost, upCost, icon;
        public float hp, upHp = 2f, range;
        public bool wall, solid = true;

        public static readonly StructSpec[] All =
        {
            new StructSpec { type = StructType.Sandbag, name = L.N("Sandbags"), plural = L.N("Sandbag wall"), cost = 16, upCost = 20, hp = 300, upHp = 2f, icon = 8, wall = true, text = L.N("A wall the machines must tear through. Your troops fire over it, and it takes laser fire meant for them. Drag to draw a line."), upName = L.N("Stack higher"), upText = L.N("Twice as strong") },
            new StructSpec { type = StructType.Barrier, name = L.N("Barrier"), plural = L.N("Concrete barrier"), cost = 45, upCost = 0, hp = 1100, icon = 22, wall = true, text = L.N("Concrete blocks. Nearly four times as strong as sandbags, and what holds a Whale mech. Needs an Armory. Drag to draw a line.") },
            new StructSpec { type = StructType.Wire, name = L.N("Razor wire"), plural = L.N("Razor wire"), cost = 18, upCost = 16, hp = 280, upHp = 2.2f, icon = 9, wall = true, solid = false, text = L.N("Slows and cuts whatever walks through it, and wears out under a crowd. Lay it in front of your guns."), upName = L.N("Double coil"), upText = L.N("Lasts twice as long, slows more") },
            new StructSpec { type = StructType.Barrel, name = L.N("Fuel barrel"), plural = L.N("Fuel barrels"), cost = 35, upCost = 0, hp = 60, icon = 21, text = L.N("A trap. Goes off under the first crowd to reach it and leaves the street burning. Keep your own men away.") },
            new StructSpec { type = StructType.Nest, name = L.N("MG nest"), plural = L.N("MG nest"), cost = 220, upCost = 180, hp = 700, upHp = 1.5f, range = 30f, icon = 10, text = L.N("A dug-in machine gun and its crew of two: takes 2 force. Fires on its own at anything it can see. Needs a Barracks."), upName = L.N("Twin guns"), upText = L.N("Fires twice as fast, and tougher") },
            new StructSpec { type = StructType.Mortar, name = L.N("Mortar pit"), plural = L.N("Mortar pit"), cost = 240, upCost = 160, hp = 500, upHp = 1.5f, range = 62f, icon = 5, text = L.N("Lobs shells over buildings into the thickest of the crowd, a long way off; the further, the wider they land. Cannot hit anything close. Its crew of two takes 2 force. Needs an Armory."), upName = L.N("Second tube"), upText = L.N("Fires half as fast again, and tougher") },
            new StructSpec { type = StructType.Fob, name = L.N("Forward base"), plural = L.N("Forward base"), cost = Game.CostFob, upCost = 300, hp = 2500, upHp = 1.8f, range = 30f, icon = 14, text = L.N("Needs open ground or rubble. Its own gun, heals and rearms everyone near, +6 force, +2 supply a second. Takes over if the command post falls."), upName = L.N("Fortify"), upText = L.N("Nearly twice as strong, second gun") },
            new StructSpec { type = StructType.HQ, name = L.N("Command post"), plural = L.N("Command post"), cost = 600, upCost = 500, hp = 4000, upHp = 1.6f, range = 30f, icon = 14, text = "", upName = L.N("Fortify"), upText = L.N("Much stronger, second gun") },
            new StructSpec { type = StructType.Depot, name = L.N("Depot"), plural = L.N("Depot"), cost = 100, upCost = 0, hp = 1200, icon = 13, text = "" },
            new StructSpec { type = StructType.Barracks, name = L.N("Barracks"), plural = L.N("Barracks"), cost = 150, upCost = 0, hp = 2000, icon = 14, text = "" },
            new StructSpec { type = StructType.Armory, name = L.N("Armory"), plural = L.N("Armory"), cost = 175, upCost = 0, hp = 2000, icon = 14, text = "" },
            new StructSpec { type = StructType.Comms, name = L.N("Comms Tower"), plural = L.N("Comms Tower"), cost = 150, upCost = 0, hp = 1200, icon = 14, text = "" },
            new StructSpec { type = StructType.Motor, name = L.N("Motor Pool"), plural = L.N("Motor Pool"), cost = 225, upCost = 0, hp = 2500, icon = 14, text = "" },
            new StructSpec { type = StructType.Helipad, name = L.N("Helipad"), plural = L.N("Helipad"), cost = 250, upCost = 0, hp = 2000, icon = 14, text = "" }
        };

        static readonly Dictionary<StructType, StructSpec> map = new Dictionary<StructType, StructSpec>();
        public static StructSpec Of(StructType t)
        {
            if (map.Count == 0) foreach (var s in All) map[s.type] = s;
            return map[t];
        }
    }

    // Everything you build: laying it, dressing it, improving it, mending it and taking it back.
    public partial class Game
    {
        public struct Plan { public StructType type; public int x, y, level; public float yaw; }

        // Defences lost to the horde, so they can be put back with one press.
        public readonly List<Plan> lostWorks = new List<Plan>();
        readonly List<Structure> lastBuilt = new List<Structure>();
        public bool hasRally;
        public Vector3 rally;

        public static int PriceOf(StructType t)
        {
            switch (t)
            {
                case StructType.Nest: return CostNest;
                case StructType.Fob: return CostFob;
                case StructType.Sandbag: return CostSandbag;
                case StructType.Wire: return CostWire;
                default: return StructSpec.Of(t).cost;
            }
        }

        public bool CanPlace(StructType t, int cx, int cy)
        {
            if (!MapGrid.In(cx, cy) || cy > MapGrid.N - 8 || cx < 2 || cy < 2) return false;
            int c = cy * MapGrid.N + cx;
            return grid.solid[c] == MapGrid.Open && grid.slow[c] <= 0 && grid.structAt[c] == null;
        }

        public bool TryPlace(StructType t, int cx, int cy, float yaw = float.NaN)
        {
            if (state != GameState.Playing || !CanPlace(t, cx, cy)) return false;
            if (SiteNeeds(t, false) != null) { hud.Toast(SiteNeeds(t, false)); return false; }
            if (!Spend(PriceOf(t), Sink.Fortifications)) return false;
            didFortify = true;
            lastBuilt.Clear();
            lastBuilt.Add(Put(t, cx, cy, yaw, 1));
            return true;
        }

        // A whole run of pieces at once; stops where the money does. Returns how many went up.
        public int PlaceRun(StructType t, List<Vector2Int> cells, List<float> yaws)
        {
            if (state != GameState.Playing) return 0;
            int price = PriceOf(t), n = 0;
            lastBuilt.Clear();
            for (int i = 0; i < cells.Count; i++)
            {
                if (!CanPlace(t, cells[i].x, cells[i].y)) continue;
                if (supply < price) { hud.Toast(L.T("Not enough supply")); break; }
                string need = SiteNeeds(t, false);
                if (need != null) { hud.Toast(need); break; }
                Debit(price, Sink.Fortifications);
                lastBuilt.Add(Put(t, cells[i].x, cells[i].y, yaws[i], 1, n * 0.025f));
                n++;
            }
            if (n > 0) didFortify = true;
            else sfx.Ui(sfx.deny, 0.4f);
            return n;
        }

        public bool CanUndo { get { return lastBuilt.Count > 0; } }

        // Take back the last thing placed, at full price, as long as nothing has touched it. Returns how many pieces went.
        public int Undo()
        {
            int n = 0;
            foreach (var s in lastBuilt)
            {
                if (s.dead || s.hp < s.maxHp * 0.99f || s.level > 1) continue;
                Earn(PriceOf(s.type), Source.Refund);
                Clear(s);
                n++;
            }
            lastBuilt.Clear();
            if (n > 0) sfx.Ui(sfx.place, 0.6f, 0.7f);
            return n;
        }

        Structure Put(StructType t, int cx, int cy, float yaw, int level, float delay = 0)
        {
            var spec = StructSpec.Of(t);
            int c = cy * MapGrid.N + cx;
            if (float.IsNaN(yaw)) yaw = IsLike(cx, cy + 1, t) || IsLike(cx, cy - 1, t) ? 90f : 0f;
            var s = new Structure { id = ++structIds, type = t, pos = MapGrid.Center(cx, cy), yaw = yaw, level = level, x = cx, y = cy };
            s.cells.Add(c);
            s.maxHp = s.hp = spec.hp * (level > 1 ? spec.upHp : 1f);
            grid.structAt[c] = s;
            if (spec.solid) grid.solid[c] = MapGrid.Built;
            else grid.slow[c] = level > 1 ? 0.22f : 0.32f;
            structures.Add(s);
            WorksView.ClearAt(s.pos, 1.3f, 1.3f);
            Dress(s, delay);
            flowTimer = 0;
            for (int i = lostWorks.Count - 1; i >= 0; i--) if (lostWorks[i].x == cx && lostWorks[i].y == cy) lostWorks.RemoveAt(i);
            return s;
        }

        GameObject Prop(string model, Transform parent, Vector3 at, float turn, float size)
        {
            var pf = EnvLibrary.Model(model);
            if (pf == null) return null;
            var o = Instantiate(pf, parent);
            o.transform.localPosition = at;
            o.transform.localRotation = Quaternion.Euler(0, turn, 0);
            o.transform.localScale = Vector3.one * size;
            return o;
        }

        void Dress(Structure s, float delay)
        {
            WorksView.Ensure();
            if (s.go != null) Destroy(s.go);
            var go = new GameObject(s.type.ToString());
            go.transform.SetParent(world, false);
            go.transform.position = s.pos;
            go.transform.rotation = Quaternion.Euler(0, s.yaw, 0);
            s.go = go;
            // A piece laid corner to corner has further to reach.
            float stretch = Mathf.Abs(Mathf.Repeat(s.yaw, 90f) - 45f) < 10f ? 1.4f : 1f;
            var bags = Resources.Load<GameObject>("Prefabs/Sandbags");
            System.Func<Vector3, float, float, Transform> bag = (at, turn, len) =>
            {
                var o = bags != null ? Instantiate(bags, go.transform) : new GameObject("Bags");
                o.transform.SetParent(go.transform, false);
                if (bags == null) { o.AddComponent<MeshFilter>().sharedMesh = meshSandbag; o.AddComponent<MeshRenderer>().sharedMaterial = sandbagMat; }
                o.transform.localPosition = at;
                o.transform.localRotation = Quaternion.Euler(0, turn, 0);
                o.transform.localScale = new Vector3(len, 1, 1);
                return o.transform;
            };
            switch (s.type)
            {
                case StructType.Sandbag:
                    bag(Vector3.zero, 0, stretch);
                    if (s.level > 1) bag(new Vector3(0, 0.62f, 0), 0, stretch * 0.96f);
                    break;
                case StructType.Barrier:
                {
                    var size = EnvLibrary.ModelSize("concrete_road_barrier");
                    float len = Mathf.Max(0.1f, Mathf.Max(size.x, size.z));
                    Prop("concrete_road_barrier", go.transform, Vector3.zero, size.x >= size.z ? 0 : 90, 2f / len * 1.02f * stretch);
                    break;
                }
                case StructType.Wire:
                    for (int i = 0; i < s.level; i++)
                    {
                        var o = new GameObject("Coil");
                        o.transform.SetParent(go.transform, false);
                        o.transform.localPosition = new Vector3(0, i * 0.5f, 0);
                        o.transform.localScale = new Vector3(stretch, 1, 1);
                        o.AddComponent<MeshFilter>().sharedMesh = meshWire;
                        o.AddComponent<MeshRenderer>().sharedMaterial = wireMat;
                    }
                    break;
                case StructType.Barrel:
                    Prop("barrel_03", go.transform, new Vector3(-0.28f, 0, 0.1f), 20, 1.15f);
                    Prop("barrel_03", go.transform, new Vector3(0.4f, 0, 0.25f), 110, 1.15f);
                    Prop("propane_tank", go.transform, new Vector3(0.1f, 0, -0.5f), 0, 1.1f);
                    break;
                case StructType.Nest:
                {
                    // A horseshoe of bags open at the back, a second row on the front three, an MG on a tripod in the
                    // middle with a gunner on each gun, a loader kneeling at his side, a case of belts at the gunner's knee.
                    // The gun turns, kicks and flashes barrel by barrel in WorksView; the tick only says where it fired.
                    var rig = go.AddComponent<WorkRig>();
                    foreach (float a in new[] { -90f, -45f, 0f, 45f, 90f }) bag(Quaternion.Euler(0, a, 0) * new Vector3(0, 0, 1.15f), a, 0.5f);
                    foreach (float a in new[] { -45f, 0f, 45f }) bag(Quaternion.Euler(0, a, 0) * new Vector3(0, 0, 1.18f) + Vector3.up * 0.55f, a, 0.42f).localScale = new Vector3(0.42f, 0.6f, 0.9f);
                    Prop("weapons_case", go.transform, new Vector3(-0.62f, 0, -0.66f), 70, 0.35f);
                    var gun = GunKit.Mg(go.transform, s.level > 1 ? 2 : 1, true, rig.crew);
                    gun.front = gun.drawn = gun.aim = s.yaw;
                    rig.guns = new[] { gun };
                    // The twin's crew of two are its two gunners; a single gun has a loader at its side.
                    if (s.level < 2) GunKit.Man(go.transform, UnitType.Rifle, new Vector3(0.86f, 0, -0.5f), -55f, "kneel", true, rig.crew);
                    break;
                }
                case StructType.Mortar:
                {
                    // A ring of six bags; a round tube (two with the upgrade) on its baseplate and bipod that turns to
                    // where its round will fall, lifts for close shots and slides back as it fires; a gunner at the
                    // sight, a loader who drops each round in; rounds standing ready and a case.
                    var rig = go.AddComponent<WorkRig>();
                    for (int i = 0; i < 6; i++)
                    {
                        float a = i * 60f + 30f;
                        bag(Quaternion.Euler(0, a, 0) * new Vector3(0, 0, 1.32f), a, 0.62f).localScale = new Vector3(0.62f, 0.8f, 0.85f);
                    }
                    int tubes = s.level > 1 ? 2 : 1;
                    var m = GunKit.NewMortar(tubes, s.yaw);
                    for (int i = 0; i < tubes; i++)
                    {
                        GunKit.MortarTube(go.transform, new Vector3(tubes > 1 ? i * 0.84f - 0.42f : 0f, 0, 0.12f), m, i);
                        GunKit.PoseTube(m, i);
                    }
                    rig.mortar = m;
                    Prop("weapons_case", go.transform, new Vector3(0.62f, 0, -0.66f), 30, 0.6f);
                    GunKit.Ready(go.transform, new Vector3(-0.55f, 0, -0.62f));
                    m.gunner = GunKit.Man(m.pivots[0], UnitType.Rifle, new Vector3(-0.6f, 0, 0.25f), 70f, "kneel", false, rig.crew);
                    // Two tubes: the loader kneels between them and serves both, instead of crowding the first.
                    m.loader = tubes > 1 ? GunKit.Man(go.transform, UnitType.Rifle, new Vector3(0f, 0, -0.42f), 0f, "kneel", false, rig.crew)
                                         : GunKit.Man(m.pivots[0], UnitType.Rifle, new Vector3(0.55f, 0, 0.55f), -110f, "kneel", false, rig.crew);
                    break;
                }
            }
            StartCoroutine(Rise(go, s.pos, delay, s.type == StructType.Nest || s.type == StructType.Mortar ? s.type.ToString() + s.level : null));
        }

        // Laid: each part drops into place from 0.6 m, one after another (0.05 s apart), each sandbag with its own puff
        // and thump. Drawing only, on the game's clock (it waits while the game is paused or held). A gun pit, once
        // down, is drawn as one mesh while it stands whole (WorksView.Settle; `merge` names its kind and level).
        System.Collections.IEnumerator Rise(GameObject go, Vector3 at, float delay, string merge)
        {
            WorksView.Landing.Add(go);
            var root = go.transform;
            int n = root.childCount;
            var kids = new Transform[n];
            var pos = new Vector3[n];
            var size = new Vector3[n];
            var sack = new bool[n];
            for (int i = 0; i < n; i++)
            {
                kids[i] = root.GetChild(i);
                pos[i] = kids[i].localPosition;
                size[i] = kids[i].localScale;
                sack[i] = kids[i].name.StartsWith("Sandbags") || kids[i].name.StartsWith("Bags");
                kids[i].localScale = Vector3.zero;
            }
            if (delay > 0) yield return new WaitForSeconds(delay);
            if (go == null) { WorksView.Landing.Remove(go); yield break; }
            fx.Dust(at + Vector3.up * 0.2f, 0.8f, 3, 1.1f, 0.6f);
            sfx.Play(sfx.place, at, 0.7f, Random.Range(0.9f, 1.1f), 0.03f);
            float now = 0f;
            var down = new bool[n];
            int landed = 0;
            while (landed < n)
            {
                if (go == null) { WorksView.Landing.Remove(go); yield break; }
                now += Time.deltaTime;
                for (int i = 0; i < n; i++)
                {
                    if (down[i]) continue;
                    if (kids[i] == null) { down[i] = true; landed++; continue; }
                    float k = (now - i * 0.05f) / 0.16f;
                    if (k < 0f) continue;
                    kids[i].localScale = size[i];
                    if (k < 1f) { kids[i].localPosition = pos[i] + Vector3.up * (0.6f * (1f - k * k)); continue; }
                    kids[i].localPosition = pos[i];
                    down[i] = true;
                    landed++;
                    if (sack[i]) WorksView.BagDown(this, kids[i].position);
                }
                yield return null;
            }
            WorksView.Landing.Remove(go);
            WorksView.Settle(go, merge);
        }

        bool IsLike(int cx, int cy, StructType t)
        {
            if (!MapGrid.In(cx, cy)) return false;
            var s = grid.structAt[cy * MapGrid.N + cx];
            return s != null && s.type == t;
        }

        // Out of the world, with no drama and nothing remembered.
        void Clear(Structure s)
        {
            s.dead = true;
            foreach (int c in s.cells)
            {
                grid.solid[c] = MapGrid.Open;
                grid.slow[c] = 0;
                grid.structAt[c] = null;
            }
            structures.Remove(s);
            if (s.go != null) Destroy(s.go);
            flowTimer = 0;
        }

        // A run of wall is one thing to the player: every piece of the same kind touching this one.
        public List<Structure> Run(Structure s)
        {
            var found = new List<Structure> { s };
            if (!StructSpec.Of(s.type).wall) return found;
            var seen = new HashSet<Structure> { s };
            for (int i = 0; i < found.Count && found.Count < 400; i++)
                for (int dy = -1; dy <= 1; dy++)
                for (int dx = -1; dx <= 1; dx++)
                {
                    int x = found[i].x + dx, y = found[i].y + dy;
                    if (!MapGrid.In(x, y)) continue;
                    var o = grid.structAt[y * MapGrid.N + x];
                    if (o != null && o.type == s.type && !o.dead && seen.Add(o)) found.Add(o);
                }
            return found;
        }

        public Structure StructureAt(Vector3 p)
        {
            return grid.structAt[MapGrid.CY(p.z) * MapGrid.N + MapGrid.CX(p.x)];
        }

        int Worth(StructType t, int level) { return PriceOf(t) + (level > 1 ? StructSpec.Of(t).upCost : 0); }

        public int RepairPrice(Structure s)
        {
            // A building of yours: one supply for every 8 health, once it is finished.
            if (s.works != null && s != hq) return !s.works.Done || s.hp >= s.maxHp - 1f ? 0 : Mathf.CeilToInt((s.maxHp - s.hp) / 8f);
            float gone = 1f - Mathf.Clamp01(s.hp / s.maxHp);
            return gone < 0.02f ? 0 : Mathf.Max(1, Mathf.CeilToInt(gone * Worth(s.type, s.level) * 0.5f));
        }

        public int RepairPrice(List<Structure> run) { int n = 0; foreach (var s in run) if (!s.dead) n += RepairPrice(s); return n; }
        public int UpgradePrice(List<Structure> run) { int n = 0; foreach (var s in run) if (!s.dead && s.level < 2) n += StructSpec.Of(s.type).upCost; return n; }
        public int SalvageValue(List<Structure> run)
        {
            float n = 0;
            foreach (var s in run) if (!s.dead) n += Worth(s.type, s.level) * 0.6f * Mathf.Clamp01(s.hp / s.maxHp);
            return Mathf.FloorToInt(n);
        }

        // What a press of Repair or of the improvement on a run buys with the supply at hand: Repair and Upgrade below
        // go piece by piece and stop at the first they cannot pay for. The price, how many pieces, and out of how many.
        readonly List<Structure> nowRun = new List<Structure>();
        // The most damaged first; of two equally damaged, the older (so the order never hangs on how the sort breaks a tie).
        static readonly System.Comparison<Structure> WorstFirst = (a, b) => { int c = (a.hp / a.maxHp).CompareTo(b.hp / b.maxHp); return c != 0 ? c : a.id.CompareTo(b.id); };
        public int RepairNow(List<Structure> run, out int count, out int of)
        {
            nowRun.Clear();
            nowRun.AddRange(run);
            nowRun.Sort(WorstFirst);
            int cost = 0;
            bool stop = false;
            count = of = 0;
            foreach (var s in nowRun)
            {
                int p = s.dead ? 0 : RepairPrice(s);
                if (p == 0) continue;
                of++;
                if (stop || supply - cost < p) { stop = true; continue; }
                cost += p;
                count++;
            }
            return cost;
        }

        public int UpgradeNow(List<Structure> run, out int count, out int of)
        {
            int cost = 0;
            bool stop = false;
            count = of = 0;
            foreach (var s in run)
            {
                int c = StructSpec.Of(s.type).upCost;
                if (s.dead || s.level > 1 || c <= 0) continue;
                of++;
                if (stop || supply - cost < c) { stop = true; continue; }
                cost += c;
                count++;
            }
            return cost;
        }

        public bool Repair(List<Structure> run)
        {
            int done = 0;
            run.Sort(WorstFirst);
            foreach (var s in run)
            {
                int p = s.dead ? 0 : RepairPrice(s);
                if (p == 0) continue;
                if (supply < p) { if (done == 0) Spend(p, Sink.Repairs); break; }
                Debit(p, Sink.Repairs);
                s.hp = s.maxHp;
                fx.Dust(s.pos + Vector3.up * 0.2f, 0.6f, 2, 1f, 0.6f);
                done++;
            }
            if (done > 0) sfx.Ui(sfx.place, 0.8f);
            return done > 0;
        }

        public bool Upgrade(List<Structure> run)
        {
            int done = 0;
            foreach (var s in run)
            {
                var spec = StructSpec.Of(s.type);
                if (s.dead || s.level > 1 || spec.upCost <= 0) continue;
                if (supply < spec.upCost) { if (done == 0) Spend(spec.upCost, Sink.Fortifications); break; }
                Debit(spec.upCost, Sink.Fortifications);
                float share = s.hp / s.maxHp;
                s.level = 2;
                s.maxHp = (s == hq ? Mathf.Max(s.maxHp, 4000f) : spec.hp) * spec.upHp;
                s.hp = s.maxHp * Mathf.Max(share, 0.5f);
                if (s.type == StructType.Wire) grid.slow[s.cells[0]] = 0.22f;
                if (s.type != StructType.Fob && s.type != StructType.HQ) Dress(s, done * 0.02f);
                else fx.Dust(s.pos, 3f, 10, 2.4f, 1.4f);
                done++;
            }
            if (done > 0) sfx.Ui(sfx.buy, 0.8f, 0.85f);
            return done > 0;
        }

        public void Salvage(List<Structure> run)
        {
            Earn(SalvageValue(run), Source.Refund);
            foreach (var s in run.ToArray()) if (!s.dead && s.type != StructType.HQ && s.type != StructType.Fob && s.works == null) { Abandoned(s); Clear(s); }
            sfx.Ui(sfx.buy, 0.6f, 0.7f);
        }

        // ---- put everything back: mends what is hurt and rebuilds what was lost ----------------

        public int RestorePrice()
        {
            int n = 0;
            foreach (var s in structures) n += RepairPrice(s);
            foreach (var l in lostWorks) n += Worth(l.type, l.level);
            return n;
        }

        public void Restore()
        {
            // All or nothing: a press that could not pay for everything used to spend the whole bank on part of it.
            int price = RestorePrice();
            if (supply < price) { hud.Toast(L.F("Needs {0} supply to put everything back. Lay or repair pieces one by one meanwhile", price)); sfx.Ui(sfx.deny, 0.5f); return; }
            int before = supply;
            var all = new List<Structure>(structures);
            foreach (var l in lostWorks.ToArray())
            {
                int p = Worth(l.type, l.level);
                if (supply < p) break;
                if (!CanPlace(l.type, l.x, l.y) || grid.crowd[l.y * MapGrid.N + l.x] > 0) continue;
                // A Mortar pit is not put back while there is no Armory.
                if (SiteNeeds(l.type, false) != null) continue;
                Debit(p, Sink.Fortifications);
                Put(l.type, l.x, l.y, l.yaw, l.level);
            }
            all.Sort(WorstFirst);
            foreach (var s in all)
            {
                int p = RepairPrice(s);
                if (p == 0 || supply < p) continue;
                Debit(p, Sink.Repairs);
                s.hp = s.maxHp;
            }
            if (supply < before) { hud.Toast(L.F("Defences restored for {0} supply", before - supply)); sfx.Ui(sfx.place, 0.8f); }
            else { hud.Toast(L.T("Not enough supply")); sfx.Ui(sfx.deny, 0.5f); }
        }

        void Remember(Structure s)
        {
            if (s.cells.Count != 1 || lostWorks.Count > 240) return;
            lostWorks.Add(new Plan { type = s.type, x = s.x, y = s.y, yaw = s.yaw, level = s.level });
        }

        // ---- the ones that act -----------------------------------------------------------------

        // A barrel going up. Public for the horde, which holds back the ones set off inside its own step.
        public void Explode(Vector3 p)
        {
            Blast(p + Vector3.up * 0.6f, 5f);
            int was = horde.src, mark = KillMark;
            horde.src = SrcBarrel;
            horde.DamageRadius(p.x, p.z, 7.5f, 520f, 4f);
            horde.src = was;
            Multi(mark, p);
            HurtUnits(p, 5.5f, 60f);
            fireZones.Add(new FireZone { pos = p, radius = 4.5f, life = Rng.Sim.Range(5f, 7f), src = SrcBarrel });
            foreach (var o in structures.ToArray())
                if (o.type == StructType.Barrel && !o.dead && (o.pos - p).sqrMagnitude < 36f) DamageStructure(o, 1000f);
        }

        float trapT;

        void TickWorks(float dt)
        {
            trapT -= dt;
            bool traps = trapT <= 0;
            if (traps) trapT = 0.15f;
            for (int i = structures.Count - 1; i >= 0; i--)
            {
                if (i >= structures.Count) continue;
                var s = structures[i];
                if (s.dead) continue;
                if (s.type == StructType.Barrel && traps)
                {
                    int n = 0;
                    for (int dy = -1; dy <= 1; dy++)
                    for (int dx = -1; dx <= 1; dx++)
                        if (MapGrid.In(s.x + dx, s.y + dy)) n += grid.crowd[(s.y + dy) * MapGrid.N + s.x + dx];
                    if (n >= 6) DamageStructure(s, 1000f);
                }
                else if (s.type == StructType.Mortar)
                {
                    s.cooldown -= dt;
                    if (s.cooldown > 0) continue;
                    if (!Thickest(s.pos, 15f, StructSpec.Of(s.type).range, out Vector3 at)) { s.cooldown = 0.4f; continue; }
                    s.cooldown = (s.level > 1 ? 1.5f : 2.4f) * Rng.Sim.Range(0.9f, 1.1f);
                    Vector3 from = s.pos + Vector3.up * 1.6f;
                    float d = (at - from).magnitude, dur = 1.1f + d * 0.02f;
                    // The further out, the wider the shells fall: a pit is a gun for the crowd at the wall, not a way to empty the street.
                    Vector2 off = Rng.Sim.InCircle() * d * mortarSpread;
                    Vector3 to = Lead(at, dur) + new Vector3(off.x, 0, off.y);
                    // Drawing only from here: the tube is told where this round falls (WorksView turns it and kicks it),
                    // and the round is drawn leaving its mouth. `from`, which the shell keeps, is not touched. No model
                    // is named "mortar_round": the shell flies as an empty object and the view dresses it.
                    Vector3 mouth = WorksView.MortarFired(s, to, from, out Vector3 axis);
                    Lob("mortar_round", from, to, dur, 14f + d * 0.16f, mortarBlast, 230f * up.guns, 3f, true, 1.8f, 2);
                    WorksView.Round(nades[nades.Count - 1].t, mouth - from, axis);
                    fx.Muzzle(mouth, 1.2f, axis);
                    fx.Dust(s.pos + Vector3.up * 0.4f, 0.7f, 3, 1.2f, 0.7f);
                    sfx.Play(sfx.heavy ?? sfx.shot, s.pos, 0.45f, Random.Range(0.6f, 0.7f), 0.08f);
                }
            }
        }

        // ---- where trouble is, for the marks at the edge of the screen --------------------------

        // A pin at the edge of the screen; one about a building of yours opens its card when pressed.
        // A minor one (a wall, a gun or men lost) gives up its place when the four are taken and something else calls.
        public class Alarm { public Vector3 pos; public float life; public string text; public Structure site; public bool minor; }
        public readonly List<Alarm> alarms = new List<Alarm>();

        public void Raise(Vector3 p, string text, Structure site = null) { Raise(p, text, site, false); }

        void Raise(Vector3 p, string text, Structure site, bool minor)
        {
            foreach (var a in alarms)
                if ((a.pos - p).sqrMagnitude < 400f) { a.life = 6f; a.text = text; a.site = site; a.minor = minor; return; }
            if (alarms.Count >= 4)
            {
                // Four at most. The post, a building or a door is never left without its pin for a broken sandbag:
                // the minor pin with least time left goes.
                int old = -1;
                for (int i = 0; i < alarms.Count && !minor; i++)
                    if (alarms[i].minor && (old < 0 || alarms[i].life < alarms[old].life)) old = i;
                if (old < 0) return;
                alarms.RemoveAt(old);
            }
            alarms.Add(new Alarm { pos = p, life = 6f, text = text, site = site, minor = minor });
        }

        // A wall or a gun broken, or men dying, where the player may not be looking: a red pin there each time (it shows
        // on the minimap too), and a line and the alert sound at most once in ten seconds for each kind. A pin already
        // standing there keeps its own words. Nothing when the player's own charges did it, and nothing in the bench.
        float wallAlarmAt = -99f, gunAlarmAt = -99f, troopAlarmAt = -99f;
        bool ownHand;
        bool AlarmsOff { get { return Bench.Running || autopilot || ownHand || state != GameState.Playing; } }

        void RaiseBeside(Vector3 p, string text)
        {
            foreach (var a in alarms)
                if ((a.pos - p).sqrMagnitude < 400f) { if (a.text == text) a.life = 6f; return; }
            Raise(p, text, null, true);
        }

        // Where a nest's or a post's shot is drawn from (tracer and flash only; the shot itself is the tick's): the
        // muzzle of the gun drawn there, which is also told to turn and kick. See WorksView.
        Vector3 NestShot(Structure s, float aim) { return WorksView.NestShot(s, aim); }
        Vector3 BaseShot(Structure s, Vector3 at) { return WorksView.BaseShot(s, at); }

        void WorksLost(Structure s)
        {
            // Drawn coming down and left as a wreck a while, instead of vanishing (a barrel has gone up already).
            if (s.type != StructType.Barrel) WorksView.Fall(this, s, true);
            if (AlarmsOff) return;
            bool gun = s.type == StructType.Nest || s.type == StructType.Mortar;
            // Wire wears out and barrels are there to go up: neither is news.
            if (!gun && s.type != StructType.Sandbag && s.type != StructType.Barrier) return;
            RaiseBeside(s.pos, gun ? L.T("GUN LOST") : L.T("WALL BREACHED"));
            if (elapsed < (gun ? gunAlarmAt : wallAlarmAt)) return;
            if (gun) gunAlarmAt = elapsed + 10f; else wallAlarmAt = elapsed + 10f;
            hud.Toast(gun ? L.F("{0} lost: the red pin shows where", L.T(StructSpec.Of(s.type).name)) : L.T("Wall breached: the red pin shows where"));
            sfx.Ui(sfx.alert, 0.6f, 0.8f);
        }

        void TroopsLost(Unit u)
        {
            if (AlarmsOff) return;
            string set = ctrl.LastOf(u);
            // A helicopter going down raises its own pin and says so itself.
            if (!u.Air) RaiseBeside(u.transform.position, L.T("TROOPS UNDER ATTACK"));
            else if (set == null) return;
            if (set == null && elapsed < troopAlarmAt) return;
            troopAlarmAt = elapsed + 10f;
            hud.Toast(set ?? L.T("Troops under attack: the red pin shows where"));
            sfx.Ui(sfx.alert, 0.6f, set != null ? 0.7f : 0.8f);
        }

        // One of your buildings bitten: a red pin over it for as long as it is being hit (pressing it goes there and
        // opens its card, where Repair is), and a call and a sound at most once in ten seconds for each building.
        void BaseHit(Structure s)
        {
            var w = s.works;
            Raise(s.pos, L.F("{0} UNDER ATTACK", w.spec.TagShown), s);
            if (w.alarm > 0 || Bench.Running) return;
            w.alarm = 10f;
            hud.Toast(w.Done ? L.F("{0} under attack: press the red pin to go there", L.T(w.spec.name)) : L.F("{0} under attack", L.T(w.spec.name)));
            sfx.Say("base", 12f, false);
            sfx.Ui(sfx.alert, 0.6f, 0.8f);
            hud.Tip("attack", L.T("A red pin at the screen's edge points to a building under attack. Press it to go there; REPAIR on its card mends it, 1 supply for 8 health."));
        }

        // ---- on guard ------------------------------------------------------------------------------

        // A building of ours being bitten (Works.hitT, set by every bite) draws the men on foot standing idle within
        // GuardReach of its walls towards it: each closes from where he stands on the body biting it, only until it is
        // well inside his own gun's reach, so he comes up behind his fire and never walks through the crowd (a rifle
        // does not fire on the move). Part of the fight, so part of the tick: three times a second, from the tick's own
        // state, the buildings and the men in their lists' order, no dice.
        public const float GuardReach = 25f;

        void TickGuard()
        {
            if (Tick % 10 != 0 || film != null) return;
            for (int i = 0; i < structures.Count; i++)
            {
                var s = structures[i];
                var w = s.works;
                if (w == null || s.dead || s == hq || w.hitT <= 0f || s.cells.Count == 0) continue;
                // The footprint from its cells, whichever way it is turned.
                int x0 = MapGrid.N, x1 = -1, y0 = MapGrid.N, y1 = -1;
                for (int k = 0; k < s.cells.Count; k++)
                {
                    int c = s.cells[k], cx = c % MapGrid.N, cy = c / MapGrid.N;
                    if (cx < x0) x0 = cx;
                    if (cx > x1) x1 = cx;
                    if (cy < y0) y0 = cy;
                    if (cy > y1) y1 = cy;
                }
                Vector3 lo = MapGrid.Center(x0, y0), hi = MapGrid.Center(x1, y1);
                float mx = (lo.x + hi.x) * 0.5f, mz = (lo.z + hi.z) * 0.5f;
                float hx = (hi.x - lo.x + MapGrid.Cell) * 0.5f, hz = (hi.z - lo.z + MapGrid.Cell) * 0.5f;
                // What is biting it: the body nearest its middle (found once, and only if anyone answers).
                int z = -2;
                for (int j = 0; j < units.Count; j++)
                {
                    var u = units[j];
                    if (u.dead || !u.Infantry || !u.Idle) continue;
                    Vector3 p = u.transform.position;
                    float ox = Mathf.Max(0f, Mathf.Abs(p.x - mx) - hx), oz = Mathf.Max(0f, Mathf.Abs(p.z - mz) - hz);
                    if (ox * ox + oz * oz > GuardReach * GuardReach) continue;
                    if (z == -2) z = horde.FindNearest(mx, mz, Mathf.Max(hx, hz) + 4f, false);
                    if (z < 0) break;
                    float bx = horde.px[z], bz = horde.pz[z];
                    float dx = p.x - bx, dz = p.z - bz, d = Mathf.Sqrt(dx * dx + dz * dz);
                    // Well inside his reach already: he has it, or the building is between them and going closer
                    // on this line would not help.
                    float stand = Mathf.Clamp(u.range * 0.6f, 6f, 15f);
                    if (d < stand + 4f) continue;
                    float nx = dx / d, nz = dz / d;
                    // His own place along the line's side, by his number, so a squad stands as a line and not a heap.
                    float along = (u.id % 5 - 2) * 1.4f;
                    float gx = bx + nx * stand - nz * along, gz = bz + nz * stand + nx * along;
                    // A place inside the walls is moved out through the nearest wall, a few metres clear of it.
                    float qx = gx - mx, qz = gz - mz;
                    if (Mathf.Abs(qx) < hx + 2f && Mathf.Abs(qz) < hz + 2f)
                    {
                        if (hx + 2f - Mathf.Abs(qx) < hz + 2f - Mathf.Abs(qz)) gx = mx + (qx < 0f ? -1f : 1f) * (hx + 3f);
                        else gz = mz + (qz < 0f ? -1f : 1f) * (hz + 3f);
                    }
                    u.MoveTo(new Vector3(gx, 0f, gz));
                }
            }
        }

        // The nearest squad not already indoors.
        public List<Unit> NearestSquad(Vector3 p, bool footOnly)
        {
            Unit best = null;
            float bd = float.MaxValue;
            foreach (var u in units)
            {
                if (u.dead || u.house != null || footOnly && !u.Infantry) continue;
                float d = (u.transform.position - p).sqrMagnitude;
                if (d < bd) { bd = d; best = u; }
            }
            var squad = new List<Unit>();
            if (best != null) foreach (var u in units) if (!u.dead && u.squad == best.squad) squad.Add(u);
            return squad;
        }

        public Building NearestBuilding(Vector3 p, int room)
        {
            Building best = null;
            float bd = 90f * 90f;
            foreach (var b in city.buildings)
            {
                if (b.destroyed || Building.MaxGarrison - b.garrison.Count < room) continue;
                float d = (b.center - p).sqrMagnitude;
                if (d < bd) { bd = d; best = b; }
            }
            return best;
        }

        // Back to whichever base is closest.
        public Vector3 NearestBase(Vector3 p)
        {
            var best = hq;
            foreach (var s in structures)
                if (s.type == StructType.Fob && !s.dead && (s.pos - p).sqrMagnitude < (best.pos - p).sqrMagnitude) best = s;
            return best.pos;
        }
    }
}
