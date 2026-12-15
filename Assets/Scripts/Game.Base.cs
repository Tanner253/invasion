using System.Collections.Generic;
using UnityEngine;

namespace Horde
{
    // What each building that trains or holds your force is. Footprints are in 2 m cells, front (the door) at local +z,
    // and include the strip beside the body where an add-on will stand.
    public class SiteSpec
    {
        public StructType type;
        public string name, role, line;
        public int w, d, body, cost, force;
        public float hp, time, height;
        // How long a man takes here against his own training time (1 everywhere for now; the bench can sweep it).
        public float pace = 1f;
        public bool door;
        public UnitType[] trains = new UnitType[0];
        // The building that has to be standing, finished, before this one can be put down (HQ: nothing).
        public StructType needs = StructType.HQ;
        // Words for the tech tree: what it unlocks, and its research (later).
        public string gives;
        // The word on a padlocked card or button, which is 64 wide on a phone: COMMS, not COMMS TOWER.
        public string tag;
        public string Tag { get { return tag ?? name.ToUpperInvariant(); } }
        // The same word as the player reads it, in their language (Tag stays English: the bench log spells it).
        public string TagShown { get { return tag != null ? L.T(tag) : L.Up(L.T(name)); } }

        public static readonly SiteSpec[] All =
        {
            new SiteSpec { type = StructType.HQ, name = L.N("Command Post"), w = 5, d = 3, body = 5, force = 20, hp = 4000, height = 5f, door = true,
                trains = new[] { UnitType.Rifle }, line = L.N("Trains Riflemen. Force +20.") },
            new SiteSpec { type = StructType.Depot, name = L.N("Depot"), role = L.N("Force +8"), w = 4, d = 4, body = 4, cost = 100, time = 20, force = 8, hp = 1200, height = 5.4f,
                line = L.N("Force +8: room for eight more men. Low and solid, a good piece of wall.") },
            new SiteSpec { type = StructType.Barracks, name = L.N("Barracks"), role = L.N("Trains troops"), w = 10, d = 6, body = 7, cost = 150, time = 35, hp = 2000, height = 4.8f, door = true,
                // Basic men first; the rest need its Tech Annex (and the last two an Armory as well).
                trains = new[] { UnitType.Rifle, UnitType.Assault, UnitType.Medic, UnitType.Breacher, UnitType.Gunner, UnitType.Sniper, UnitType.Grenadier, UnitType.Flamer },
                line = L.N("Trains Riflemen, Assault troopers and Medics. Takes one add-on on the strip beside it.") },
            new SiteSpec { type = StructType.Armory, name = L.N("Armory"), role = L.N("Arms research"), w = 6, d = 6, body = 6, cost = 175, time = 40, hp = 2000, height = 5.6f, needs = StructType.Barracks,
                line = L.N("Unlocks Grenadiers and Flamers at a Barracks with a Tech Annex, and the Mortar pit."),
                gives = L.N("Unlocks Grenadier and Flamer (at a Barracks with a Tech Annex) and the Mortar pit. Researches weapons, armour and special rounds.") },
            new SiteSpec { type = StructType.Comms, name = L.N("Comms Tower"), tag = L.N("COMMS"), role = L.N("Air support"), w = 4, d = 4, body = 4, cost = 150, time = 30, hp = 1200, height = 9f, needs = StructType.Barracks,
                line = L.N("Unlocks the Airstrike call. Researches the Gunship call, then the AC-130 (with a Helipad)."),
                gives = L.N("Unlocks the Airstrike call on the SUPPORT tab. Research here unlocks the Gunship, then the AC-130 once a Helipad stands.") },
            new SiteSpec { type = StructType.Motor, name = L.N("Motor Pool"), role = L.N("Trains trucks"), w = 11, d = 7, body = 8, cost = 225, time = 45, hp = 2500, height = 7f, door = true, needs = StructType.Armory,
                trains = new[] { UnitType.Humvee },
                line = L.N("Trains Gun Trucks. Takes one add-on: a Tech Annex for truck research, or a Double Bay for two trucks an order.") },
            new SiteSpec { type = StructType.Helipad, name = L.N("Helipad"), role = L.N("Helicopters"), w = 7, d = 7, body = 7, cost = 250, time = 45, hp = 2000, height = 3f, needs = StructType.Motor,
                trains = new[] { UnitType.Heli },
                line = L.N("Trains Light Helicopters. With it, the Comms Tower can research the AC-130.") },
        };

        public static SiteSpec Of(StructType t)
        {
            for (int i = 0; i < All.Length; i++) if (All[i].type == t) return All[i];
            return null;
        }

        // The ones the player can put down.
        public static bool Placeable(StructType t) { return Of(t) != null && t != StructType.HQ; }

        public bool Pad { get { return w > body; } }

        public bool Trains(UnitType t) { for (int i = 0; i < trains.Length; i++) if (trains[i] == t) return true; return false; }
    }

    public enum AddOn { None, Annex, Bay }

    // The two things that can stand on a production building's pad, one at a time.
    public class AddOnSpec
    {
        public AddOn kind;
        public string name, tag, line, brief;
        public int cost;
        public float time;

        public static readonly AddOnSpec Annex = new AddOnSpec { kind = AddOn.Annex, name = L.N("Tech Annex"), tag = L.N("ANNEX"), cost = 100, time = 25,
            brief = L.N("Breacher, Gunner, Sniper"),
            line = L.N("Unlocks Breachers, Machine Gunners and Snipers here; Grenadiers and Flamers too once an Armory stands.") };
        public static readonly AddOnSpec Bay = new AddOnSpec { kind = AddOn.Bay, name = L.N("Double Bay"), tag = L.N("BAY"), cost = 75, time = 20,
            brief = L.N("two men per order"),
            line = L.N("Every order trains two men in the time of one, for two prices.") };

        public static AddOnSpec Of(AddOn a) { return a == AddOn.Annex ? Annex : a == AddOn.Bay ? Bay : null; }

        // On a Motor Pool the same two add-ons do the truck version of their job.
        public string Brief(StructType on)
        {
            if (on != StructType.Motor) return L.T(brief);
            return kind == AddOn.Annex ? L.T("truck research") : L.T("two trucks per order");
        }

        public string Line(StructType on)
        {
            if (on != StructType.Motor) return L.T(line);
            return kind == AddOn.Annex ? L.T("Unlocks Armour Plating and Twin Gun research for Gun Trucks here.") : L.T("Every order trains two trucks in the time of one, for two prices.");
        }
    }

    // A building of yours: where it stands, how far its building has got, what it is training and where they go.
    public class Works
    {
        public SiteSpec spec;
        public int x0, y0, w, h, rot, door = -1;
        public float built = 1f, placed, train, hitT;
        // Seconds before another "under attack" call for this building.
        public float alarm;
        // The open strip kept for the add-on: walkable, but nothing else may be put there.
        public readonly List<int> pad = new List<int>();
        // The front three by three of that strip, where the add-on stands; the rest stays open ground.
        public readonly List<int> addonCells = new List<int>();
        public readonly List<UnitType> queue = new List<UnitType>();
        public readonly List<int> queuePaid = new List<int>();
        // How many men each order makes: two from a building with a Double Bay.
        public readonly List<int> queueN = new List<int>();
        // The add-on on the pad, how far it has gone up, when it was started and what was paid for it.
        public AddOn addon;
        public float addonBuilt, addonPlaced;
        public int addonPaid;
        public Transform addonBody, addonScaffold;
        public bool Has(AddOn a) { return addon == a && addonBuilt >= 1f; }
        public bool AddonRising { get { return addon != AddOn.None && addonBuilt < 1f; } }
        public bool rallied;
        // REPEAT: the last kind ordered here is ordered again whenever the queue runs dry and it can be paid for.
        public bool repeat, ordered;
        public UnitType last;
        public Vector3 rally;
        public Building rallyHouse;
        public Unit rallyUnit;
        public readonly int[] squadOf = new int[UnitSpec.Count];
        public Transform body, scaffold;
        // The research going on here (one at a time), how far it has got and what was paid for it.
        public Tech research = Tech.None;
        public float researchT;
        public int researchPaid, researchLevel;
        public bool Researching { get { return research != Tech.None; } }
        // A lamp that blinks once it is finished (the Comms Tower's mast light).
        public Transform lamp;
        public bool Done { get { return built >= 1f; } }
        public Vector3 Front { get { return Quaternion.Euler(0, rot * 90f, 0) * Vector3.forward; } }

        // Seconds until the queue is empty.
        public float Busy
        {
            get
            {
                float n = -train;
                for (int i = 0; i < queue.Count; i++) n += UnitSpec.Of(queue[i]).train * spec.pace;
                return Mathf.Max(0, n);
            }
        }
    }

    // Placing, raising and running the buildings that make your force, the way an RTS does it.
    public partial class Game
    {
        public const int MaxSites = 30, QueueMax = 5;
        public const float ReachPost = 40f, ReachMen = 25f, ReachFar = 110f, FreeCancel = 5f;

        // The old rules (whole squads bought at once, the old force limit, no buildings): the unit trials of the bench,
        // and the autopilot when it is told to play the classic way (-policy classic). Otherwise it builds like a player.
        public bool Classic { get { return Bench.On || (Bench.Running || autopilot) && botPlan == BotPlan.Classic; } }

        public int didTrain, didSite;
        // What has been done this run, for the NEXT line: rifleman orders, men out of a door by kind, Tech Annexes and
        // Double Bays put on a Barracks.
        public readonly int[] trainedKind = new int[UnitSpec.Count];
        public int rifleOrders, annexPlaced, bayPlaced;

        public int ForceUsed
        {
            get
            {
                int n = 0;
                for (int i = 0; i < units.Count; i++) if (!units[i].dead) n += units[i].spec.force;
                foreach (var s in structures)
                {
                    if (s.type == StructType.Nest && !s.dead) n += NestForce;
                    else if (s.type == StructType.Mortar && !s.dead) n += MortarForce;
                    var w = s.works;
                    if (w != null) for (int i = 0; i < w.queue.Count; i++) n += UnitSpec.Of(w.queue[i]).force * w.queueN[i];
                }
                return n;
            }
        }

        public int DepotsDone
        {
            get
            {
                int n = 0;
                foreach (var s in structures) if (s.type == StructType.Depot && !s.dead && s.works.Done) n++;
                return n;
            }
        }

        public int SiteCount
        {
            get
            {
                int n = 0;
                foreach (var s in structures) if (s.works != null && s != hq) n++;
                return n;
            }
        }

        // Force: 20 from the post, 8 a depot, at most 120 from buildings, plus the cards.
        public int ForceCap { get { return Mathf.Min(120, 20 + 8 * DepotsDone) + up.pop; } }

        public int ManPrice(UnitType t) { return Mathf.RoundToInt(UnitSpec.Of(t).price * up.cost); }

        // Seconds to train one of these here: his own time times the building's pace.
        public static float TrainTime(Works w, UnitType t) { return UnitSpec.Of(t).train * (w != null ? w.spec.pace : 1f); }

        // ---- the footprint ----------------------------------------------------------------------

        // The world rectangle a footprint covers when turned rot quarter-turns and centred on a cell.
        public static void SiteRect(SiteSpec s, int cx, int cy, int rot, out int x0, out int y0, out int w, out int h)
        {
            w = (rot & 1) == 0 ? s.w : s.d;
            h = (rot & 1) == 0 ? s.d : s.w;
            x0 = cx - w / 2;
            y0 = cy - h / 2;
        }

        // A local cell (i across, j from back to front) in the world.
        public static Vector2Int SiteCell(SiteSpec s, int x0, int y0, int rot, int i, int j)
        {
            switch (rot & 3)
            {
                case 0: return new Vector2Int(x0 + i, y0 + j);
                case 1: return new Vector2Int(x0 + j, y0 + s.w - 1 - i);
                case 2: return new Vector2Int(x0 + s.w - 1 - i, y0 + s.d - 1 - j);
                default: return new Vector2Int(x0 + s.d - 1 - j, y0 + i);
            }
        }

        // The box of cells the body itself stands on (the add-on strip left out).
        public static RectInt SiteBody(SiteSpec s, int x0, int y0, int rot)
        {
            var a = SiteCell(s, x0, y0, rot, 0, 0);
            var b = SiteCell(s, x0, y0, rot, s.body - 1, s.d - 1);
            return new RectInt(Mathf.Min(a.x, b.x), Mathf.Min(a.y, b.y), Mathf.Abs(a.x - b.x) + 1, Mathf.Abs(a.y - b.y) + 1);
        }

        public static int SiteDoor(SiteSpec s, int x0, int y0, int rot)
        {
            if (!s.door) return -1;
            var c = SiteCell(s, x0, y0, rot, s.body / 2, s.d);
            return MapGrid.In(c.x, c.y) ? c.y * MapGrid.N + c.x : -1;
        }

        public static Vector3 SiteCentre(int x0, int y0, int w, int h)
        {
            return (MapGrid.Center(x0, y0) + MapGrid.Center(x0 + w - 1, y0 + h - 1)) * 0.5f;
        }

        // ---- may it stand here ------------------------------------------------------------------

        string CellProblem(int x, int y, out int rank)
        {
            rank = 1;
            if (x < 3 || y < 3 || x > MapGrid.N - 4 || y > MapGrid.N - 9) return L.T("Too close to the edge of the map");
            int c = y * MapGrid.N + x;
            var st = grid.structAt[c];
            if (st != null) { rank = 4; return st.works != null ? L.F("Too close to your {0}", L.T(st.works.spec.name)) : L.T("Your defences are in the way"); }
            if (grid.solid[c] != MapGrid.Open)
            {
                int id = grid.buildingAt[c];
                if (id >= 0)
                {
                    rank = 5;
                    var cb = city.buildings[id];
                    return cb.Charged ? L.F("Charges set: open ground in {0} s", Mathf.CeilToInt(cb.fuse + 3f)) : cb.destroyed ? L.T("Still coming down") : L.T("Blocked by a building: demolish it to build here");
                }
                rank = 3;
                return L.T("A wreck is in the way: try another spot");
            }
            if (grid.crowd[c] > 0) { rank = 2; return L.T("Machines in the way"); }
            return null;
        }

        // Why a building cannot go here, or null. The cells that are fine and the ones that are not go into the lists.
        public string SiteProblem(SiteSpec s, int cx, int cy, int rot, List<int> good, List<int> bad, out bool poor)
        {
            poor = supply < s.cost;
            SiteRect(s, cx, cy, rot, out int x0, out int y0, out int w, out int h);
            string why = null;
            int worst = 0;
            for (int j = 0; j < s.d; j++)
            for (int i = 0; i < s.w; i++)
            {
                var p = SiteCell(s, x0, y0, rot, i, j);
                string r = CellProblem(p.x, p.y, out int rank);
                int c = MapGrid.In(p.x, p.y) ? p.y * MapGrid.N + p.x : -1;
                if (r == null) { if (good != null && c >= 0) good.Add(c); continue; }
                if (bad != null && c >= 0) bad.Add(c);
                if (rank > worst) { worst = rank; why = r; }
            }
            if (why != null) return why;
            string need = SiteNeeds(s.type, false);
            if (need != null) return need;
            if (SiteCount >= MaxSites) return L.F("At most {0} buildings: demolish one first", MaxSites);
            if (!InReach(SiteCentre(x0, y0, w, h))) return L.T("Too far from your base: build inside the outline");
            // A truck is four metres wide: the two cells in front of a Motor Pool's door stay open.
            if (s.type == StructType.Motor)
                for (int i = s.body / 2 - 1; i <= s.body / 2; i++)
                {
                    var p = SiteCell(s, x0, y0, rot, i, s.d);
                    if (!grid.Walkable(p.x, p.y) || grid.structAt[p.y * MapGrid.N + p.x] != null) return L.T("Leave the way out of its door open: trucks need two cells");
                }
            if (!Reachable(SiteBody(s, x0, y0, rot), SiteDoor(s, x0, y0, rot), s.door)) return L.T("Would wall in your post or a door: leave a way through");
            return null;
        }

        // Within 40 m of the post or a finished building, or 25 m of your men on the ground, and never more than 110 m out.
        public bool InReach(Vector3 p)
        {
            p.y = 0;
            float far = (p - hq.pos).sqrMagnitude;
            if (far > ReachFar * ReachFar) return false;
            if (far <= ReachPost * ReachPost) return true;
            foreach (var s in structures)
                if (s.works != null && !s.dead && s.works.Done && (s.pos - p).sqrMagnitude <= ReachPost * ReachPost) return true;
            for (int i = 0; i < units.Count; i++)
            {
                var u = units[i];
                if (u.dead || u.Air) continue;
                Vector3 q = u.transform.position;
                if ((q.x - p.x) * (q.x - p.x) + (q.z - p.z) * (q.z - p.z) <= ReachMen * ReachMen) return true;
            }
            return false;
        }

        // Where a building may go, cell by cell, for the outline drawn while one is being placed.
        public RectInt ReachCells(bool[] mask)
        {
            int r = Mathf.CeilToInt(ReachFar / MapGrid.Cell), hx = MapGrid.CX(hq.pos.x), hy = MapGrid.CY(hq.pos.z);
            var area = new RectInt(Mathf.Max(1, hx - r), Mathf.Max(1, hy - r), 0, 0);
            area.xMax = Mathf.Min(MapGrid.N - 2, hx + r);
            area.yMax = Mathf.Min(MapGrid.N - 2, hy + r);
            for (int y = area.yMin - 1; y <= area.yMax + 1; y++)
            for (int x = area.xMin - 1; x <= area.xMax + 1; x++)
                if (MapGrid.In(x, y)) mask[y * MapGrid.N + x] = false;
            Stamp(mask, area, hq.pos, ReachPost);
            foreach (var s in structures) if (s.works != null && !s.dead && s.works.Done) Stamp(mask, area, s.pos, ReachPost);
            for (int i = 0; i < units.Count; i++) if (!units[i].dead && !units[i].Air) Stamp(mask, area, units[i].transform.position, ReachMen);
            return area;
        }

        void Stamp(bool[] mask, RectInt area, Vector3 p, float radius)
        {
            int cx = MapGrid.CX(p.x), cy = MapGrid.CY(p.z), r = Mathf.CeilToInt(radius / MapGrid.Cell);
            float far = ReachFar * ReachFar, near = radius * radius;
            for (int y = Mathf.Max(area.yMin, cy - r); y <= Mathf.Min(area.yMax, cy + r); y++)
            for (int x = Mathf.Max(area.xMin, cx - r); x <= Mathf.Min(area.xMax, cx + r); x++)
            {
                Vector3 c = MapGrid.Center(x, y);
                float dx = c.x - p.x, dz = c.z - p.z, hx = c.x - hq.pos.x, hz = c.z - hq.pos.z;
                if (dx * dx + dz * dz <= near && hx * hx + hz * hz <= far) mask[y * MapGrid.N + x] = true;
            }
        }

        readonly List<int> doorGoals = new List<int>();

        // With this body standing, can a man still walk from the post out into the city, to the new door, and to the
        // door of every other building of yours? A Depot has no door, but it can still shut the post in or block a Barracks.
        bool Reachable(RectInt body, int door, bool hasDoor)
        {
            int from = OpenBeside(hq.works, body);
            if (from < 0) return false;
            doorGoals.Clear();
            if (hasDoor) doorGoals.Add(DoorGoal(body, door, body));
            foreach (var s in structures)
            {
                var w = s.works;
                if (w == null || s.dead || s == hq || w.door < 0) continue;
                doorGoals.Add(DoorGoal(new RectInt(w.x0, w.y0, w.w, w.h), w.door, body));
            }
            // Past the furthest any building can stand, nothing of yours can be closing it in.
            int far = Mathf.CeilToInt(ReachFar / MapGrid.Cell) + 8;
            if (grid.Reaches(from, doorGoals, body, far)) return true;
            // Shut in already, before this one (a closed ring of sandbags, say): then it is not this building's fault,
            // and all it needs is a way from the post to its own door.
            var none = new RectInt(0, 0, 0, 0);
            if (hasDoor) doorGoals.RemoveAt(0);
            if (grid.Reaches(OpenBeside(hq.works, none), doorGoals, none, far)) return false;
            if (!hasDoor) return true;
            doorGoals.Clear();
            doorGoals.Add(DoorGoal(body, door, body));
            return grid.Reaches(from, doorGoals, body, 0);
        }

        // The door cell if it is open, or the open cell beside the building nearest to it.
        int DoorGoal(RectInt box, int door, RectInt avoid)
        {
            if (door >= 0 && grid.solid[door] == MapGrid.Open && !avoid.Contains(new Vector2Int(door % MapGrid.N, door / MapGrid.N))) return door;
            return OpenBeside(box, door, avoid);
        }

        int OpenBeside(Works w, RectInt avoid)
        {
            if (w.door >= 0 && grid.solid[w.door] == MapGrid.Open && !avoid.Contains(new Vector2Int(w.door % MapGrid.N, w.door / MapGrid.N))) return w.door;
            return OpenBeside(new RectInt(w.x0, w.y0, w.w, w.h), w.door, avoid);
        }

        // The open cell on the ring round a box nearest to a cell, outside another box.
        int OpenBeside(RectInt box, int near, RectInt avoid)
        {
            int best = -1;
            float bd = float.MaxValue;
            Vector3 to = near >= 0 ? MapGrid.Center(near) : MapGrid.Center(box.x, box.y);
            for (int y = box.yMin - 1; y <= box.yMax; y++)
            for (int x = box.xMin - 1; x <= box.xMax; x++)
            {
                if (x >= box.xMin && x < box.xMax && y >= box.yMin && y < box.yMax) continue;
                if (!grid.Walkable(x, y) || avoid.Contains(new Vector2Int(x, y))) continue;
                float d = (MapGrid.Center(x, y) - to).sqrMagnitude;
                if (d < bd) { bd = d; best = y * MapGrid.N + x; }
            }
            return best;
        }

        // ---- putting one down -------------------------------------------------------------------

        public Structure PlaceSite(StructType t, int cx, int cy, int rot)
        {
            var s = SiteSpec.Of(t);
            if (state != GameState.Playing || s == null || !SiteSpec.Placeable(t)) return null;
            string why = SiteProblem(s, cx, cy, rot, null, null, out bool poor);
            if (why != null)
            {
                sfx.Ui(sfx.deny, 0.5f);
                hud.Toast(why);
                return null;
            }
            if (!Spend(s.cost, Sink.Buildings)) return null;
            SiteRect(s, cx, cy, rot, out int x0, out int y0, out int w, out int h);
            var st = new Structure { id = ++structIds, type = t, pos = SiteCentre(x0, y0, w, h), yaw = rot * 90f, x = cx, y = cy, maxHp = s.hp, hp = s.hp * 0.25f };
            var wk = new Works { spec = s, x0 = x0, y0 = y0, w = w, h = h, rot = rot, built = 0, placed = elapsed, door = SiteDoor(s, x0, y0, rot) };
            st.works = wk;
            for (int j = 0; j < s.d; j++)
            for (int i = 0; i < s.w; i++)
            {
                var p = SiteCell(s, x0, y0, rot, i, j);
                int c = p.y * MapGrid.N + p.x;
                grid.structAt[c] = st;
                if (i < s.body) { st.cells.Add(c); grid.solid[c] = MapGrid.Built; }
                else
                {
                    wk.pad.Add(c);
                    if (j >= s.d - 3) wk.addonCells.Add(c);
                }
            }
            structures.Add(st);
            flowTimer = 0;
            ClearLoose(x0, y0, w, h);
            LotsUnder(st, true);
            StepAside(st);
            WorksView.ClearAt(st.pos, w * MapGrid.Cell * 0.5f, h * MapGrid.Cell * 0.5f);
            SiteModels.Dress(this, st, world);
            fx.Dust(st.pos + Vector3.up * 0.3f, Mathf.Max(w, h) * 0.6f, 10, 3f, 1.6f);
            sfx.Play(sfx.place, st.pos, 0.9f, 0.8f);
            didSite++;
            return st;
        }

        // Trees, bins and lamps under a new building are cleared away.
        void ClearLoose(int x0, int y0, int w, int h)
        {
            float ax = -MapGrid.Half + x0 * MapGrid.Cell - 0.4f, az = -MapGrid.Half + y0 * MapGrid.Cell - 0.4f;
            float bx = ax + w * MapGrid.Cell + 0.8f, bz = az + h * MapGrid.Cell + 0.8f;
            foreach (var go in city.loose)
            {
                if (go == null || !go.activeSelf) continue;
                Vector3 p = go.transform.position;
                if (p.x > ax && p.x < bx && p.z > az && p.z < bz) go.SetActive(false);
            }
        }

        // Your own men standing where the walls go up walk out of the way.
        void StepAside(Structure st)
        {
            foreach (var u in units)
            {
                if (u.dead || u.Air || u.Sheltered) continue;
                Vector3 p = u.transform.position;
                int c = MapGrid.CY(p.z) * MapGrid.N + MapGrid.CX(p.x);
                if (grid.structAt[c] != st || grid.solid[c] == MapGrid.Open) continue;
                int to = grid.NearestOpen(c % MapGrid.N, c / MapGrid.N, 12);
                if (to >= 0) u.MoveTo(MapGrid.Center(to));
            }
        }

        // ---- every step: building work and training ----------------------------------------------

        float siteDustT;

        void TickSites(float dt)
        {
            siteDustT -= dt;
            bool dust = siteDustT <= 0;
            if (dust) siteDustT = 0.45f;
            for (int i = structures.Count - 1; i >= 0; i--)
            {
                if (i >= structures.Count) continue;
                var s = structures[i];
                var w = s.works;
                if (w == null || s.dead) continue;
                if (w.hitT > 0) w.hitT -= dt;
                if (w.alarm > 0) w.alarm -= dt;
                if (!w.Done)
                {
                    float step = dt / Mathf.Max(0.1f, w.spec.time);
                    w.built = Mathf.Min(1f, w.built + step);
                    s.hp = Mathf.Min(s.maxHp, s.hp + s.maxHp * 0.75f * step);
                    // How it looks going up (rising out of the ground, the men at work, hammering) is drawn by
                    // WorksView every frame from `built`, not stepped here.
                    if (dust)
                    {
                        Vector3 edge = s.pos + new Vector3(Random.Range(-0.5f, 0.5f) * w.w * MapGrid.Cell, 0.3f, Random.Range(-0.5f, 0.5f) * w.h * MapGrid.Cell);
                        fx.Dust(edge, 1.2f, 2, 2f, 1.2f);
                    }
                    if (w.Done) SiteDone(s);
                    continue;
                }
                // The add-on goes up beside it while it keeps training.
                if (w.AddonRising)
                {
                    var a = AddOnSpec.Of(w.addon);
                    w.addonBuilt = Mathf.Min(1f, w.addonBuilt + dt / a.time);
                    if (dust && Random.value < 0.5f) fx.Dust(PadCentre(w) + Vector3.up * 0.3f, 1.4f, 2, 2f, 1.2f);
                    if (w.addonBuilt >= 1f) AddonDone(s);
                }
                if (w.Researching) TickResearch(s, dt);
                if (w.lamp != null && w.lamp.gameObject.activeSelf != elapsed % 1.6f < 0.25f) w.lamp.gameObject.SetActive(!w.lamp.gameObject.activeSelf);
                if (w.queue.Count == 0) { w.train = 0; if (w.repeat && w.ordered) KeepTraining(s); continue; }
                w.train += dt;
                if (w.train < TrainTime(w, w.queue[0])) continue;
                var t = w.queue[0];
                int n = w.queueN[0];
                w.queue.RemoveAt(0);
                w.queuePaid.RemoveAt(0);
                w.queueN.RemoveAt(0);
                w.train = 0;
                for (int k = 0; k < n; k++) TrainOut(s, t, k);
                trainedKind[(int)t] += n;
                // Said when a queue runs dry, not for every man, and not while REPEAT is about to fill it again.
                if (w.queue.Count == 0 && !(w.repeat && w.ordered)) sfx.Say("trained", 20f);
            }
        }

        void SiteDone(Structure s)
        {
            KindsChanged();
            var w = s.works;
            SiteModels.Finish(w);
            fx.Dust(s.pos + Vector3.up * 0.4f, Mathf.Max(w.w, w.h) * 0.8f, 14, 3.5f, 2f);
            sfx.Play(sfx.place, s.pos, 1f, 0.75f);
            sfx.Ui(sfx.buy, 0.5f, 1.2f);
            sfx.Say("built", 4f, false);
            lostKind.Remove(s.type);
            if (s.type == StructType.Depot) hud.Toast(L.F("Depot ready: force limit {0}", PopCap));
            else if (s.type == StructType.Armory) hud.Toast(Done(AddOn.Annex) ? L.T("Armory ready: Grenadiers and Flamers unlocked at your Tech Annex. Research is on its card") : L.T("Armory ready: Mortar pits unlocked, research on its card. Grenadiers and Flamers need a Tech Annex"));
            else if (s.type == StructType.Comms) hud.Toast(L.T("Comms Tower ready: Airstrike unlocked on the SUPPORT tab. Research the Gunship on its card"));
            else if (s.type == StructType.Helipad) hud.Toast(Done(StructType.Comms) ? L.T("Helipad ready: it trains helicopters, and the Comms Tower can research the AC-130") : L.T("Helipad ready: it trains helicopters. A Comms Tower can research the AC-130"));
            else hud.Toast(L.F("{0} ready: it can train now", L.T(w.spec.name)));
        }

        // A man out of the door, into his squad, and off to the rally point. The second of a pair comes out beside the first.
        void TrainOut(Structure s, UnitType t, int pair)
        {
            var w = s.works;
            var spec = UnitSpec.Of(t);
            int sq = w.squadOf[(int)t], n = 0;
            if (sq > 0) foreach (var o in units) if (!o.dead && o.squad == sq) n++;
            if (sq == 0 || n >= spec.squad) { sq = ++squads; n = 0; w.squadOf[(int)t] = sq; }
            Vector3 at = DoorPoint(w);
            Vector3 side = new Vector3(w.Front.z, 0, -w.Front.x) * (pair * 1.2f);
            var u = SpawnUnit(t, at + side + new Vector3(Rng.Sim.Range(-0.4f, 0.4f), 0, Rng.Sim.Range(-0.4f, 0.4f)), sq);
            // A helicopter lifts off from the middle of its pad.
            if (u.Air) u.transform.position = s.pos + side;
            u.transform.rotation = Quaternion.LookRotation(w.Front);
            u.Placed();
            if (pair == 0) sfx.Play(sfx.click, at, 0.4f, 0.8f, 0.1f);
            var house = RallyFrom(s).rallyHouse;
            if (house != null && !house.destroyed && u.Infantry && u.Garrison(house)) return;
            Vector3 dest = RallyPoint(s);
            Vector3 f = w.Front, r = new Vector3(f.z, 0, -f.x);
            u.MoveTo(dest + r * ((n % 2) * 1.8f - 0.9f) - f * ((n / 2) * 1.8f));
        }

        public Vector3 DoorPoint(Works w)
        {
            if (w.door >= 0 && grid.solid[w.door] == MapGrid.Open) return MapGrid.Center(w.door);
            int c = OpenBeside(new RectInt(w.x0, w.y0, w.w, w.h), w.door, new RectInt(0, 0, 0, 0));
            return c >= 0 ? MapGrid.Center(c) : MapGrid.Center(w.x0 + w.w / 2, w.y0 + w.h / 2);
        }

        // Whose rally a building follows: its own, or else the post's, which is the base rally for every building.
        Works RallyFrom(Structure s)
        {
            var w = s.works;
            return w.rallied || hq.works == null || !hq.works.rallied ? w : hq.works;
        }

        // Its own rally point, or the one set at the post, or the ground in front of its door.
        public Vector3 RallyPoint(Structure s)
        {
            var w = s.works;
            var r = RallyFrom(s);
            if (r.rallyUnit != null && !r.rallyUnit.dead) return r.rallyUnit.transform.position;
            if (r.rallied) return r.rally;
            if (hasRally) return rally;
            // With no rally point set anywhere, a new man joins the line by the post, on the side the pushes come from,
            // instead of waiting at a door that may face out of the base, alone.
            Vector3 d = TowardPushes();
            if (s != hq && hq != null && !hq.dead && d != Vector3.zero) return hq.pos + d * 8f;
            return DoorPoint(w) + w.Front * 6f;
        }

        // From the post towards the gates of the pushes marked now (this wave's, or the next one's in a break), or zero.
        public Vector3 TowardPushes()
        {
            if (hq == null) return Vector3.zero;
            Vector3 d = Vector3.zero;
            foreach (var p in pushes)
            {
                Vector3 v = p.at - hq.pos;
                v.y = 0;
                if (v.sqrMagnitude > 1f) d += v.normalized;
            }
            return d.sqrMagnitude < 0.01f ? Vector3.zero : d.normalized;
        }

        public void SetRally(Structure s, Vector3 p, Building house, Unit unit)
        {
            var w = s.works;
            if (w == null) return;
            w.rallied = true;
            w.rally = house != null ? house.center : unit != null ? unit.transform.position : p;
            w.rallyHouse = house;
            w.rallyUnit = unit;
            if (s == hq) { rally = w.rally; hasRally = true; }
            hud.Toast(house != null ? L.T("New men will go into that building") : unit != null ? L.T("New men will join that soldier") : s == hq ? L.T("Rally point set for every building without its own") : L.T("Rally point set"));
            sfx.Ui(sfx.click, 0.6f);
            fx.Ping(w.rally);
        }

        // ---- the tech tree: what needs what ------------------------------------------------------

        // Kinds of building that once stood and were lost, so a lock can say "yours was destroyed".
        readonly HashSet<StructType> lostKind = new HashSet<StructType>();
        bool lostAnnex;
        public bool Lost(StructType t) { return lostKind.Contains(t); }

        // Which kinds of building and add-on stand finished, worked out again once a tick or when one comes or goes,
        // since the deck and the cards ask many times a second.
        readonly bool[] kindDone = new bool[16];
        bool annexDone, bayDone;
        int kindTick = -1;

        void Kinds()
        {
            if (kindTick == Tick) return;
            kindTick = Tick;
            System.Array.Clear(kindDone, 0, kindDone.Length);
            annexDone = bayDone = false;
            foreach (var s in structures)
            {
                var w = s.works;
                if (w == null || s.dead || !w.Done) continue;
                kindDone[(int)s.type] = true;
                // The Annex and Bay a soldier waits on are a Barracks's; a Motor Pool's do the truck version.
                if (s.type != StructType.Barracks) continue;
                if (w.Has(AddOn.Annex)) annexDone = true;
                if (w.Has(AddOn.Bay)) bayDone = true;
            }
        }

        // Something was built, lost or swapped: ask again.
        void KindsChanged() { kindTick = -1; }

        // A finished building of this kind stands.
        public bool Done(StructType t) { Kinds(); return kindDone[(int)t]; }

        // A finished add-on of this kind stands on one of your buildings.
        public bool Done(AddOn a) { Kinds(); return a == AddOn.Annex ? annexDone : a == AddOn.Bay && bayDone; }

        // One of this kind is going up: seconds left, or -1.
        public float Rising(StructType t)
        {
            float best = -1f;
            foreach (var s in structures)
                if (s.type == t && !s.dead && s.works != null && !s.works.Done)
                {
                    float left = (1f - s.works.built) * s.works.spec.time;
                    if (best < 0 || left < best) best = left;
                }
            return best;
        }

        public float Rising(AddOn a, StructType on = StructType.Barracks)
        {
            float best = -1f;
            foreach (var s in structures)
            {
                var w = s.works;
                if (w == null || s.dead || s.type != on || w.addon != a || !w.AddonRising) continue;
                float left = (1f - w.addonBuilt) * AddOnSpec.Of(a).time;
                if (best < 0 || left < best) best = left;
            }
            return best;
        }

        // How a missing building is put in a lock: still going up, lost, or never built.
        // name is the English name (its article is chosen from it); word is the tag as shown.
        string Missing(string name, float rising, bool lost, bool brief, string word)
        {
            // Going up, the word is cut to its first part so the seconds fit: MOTOR 41s.
            if (rising >= 0) return brief ? L.F("{0} {1}s", word.Split(' ')[0], Mathf.CeilToInt(rising)) : L.F("{0} still being built: {1} s", L.T(name), Mathf.CeilToInt(rising));
            if (brief) return word;
            if (name.StartsWith("A")) return lost ? L.F("Needs an {0}: yours was destroyed", L.T(name)) : L.F("Needs an {0}", L.T(name));
            return lost ? L.F("Needs a {0}: yours was destroyed", L.T(name)) : L.F("Needs a {0}", L.T(name));
        }

        string MissingSite(StructType t, bool brief)
        {
            var sp = SiteSpec.Of(t);
            return Missing(sp.name, Rising(t), lostKind.Contains(t), brief, sp.TagShown);
        }

        // "Needs a Helipad: build an Armory, then a Motor Pool, then a Helipad": the whole way when more than one is missing.
        public string Way(StructType t)
        {
            var way = new List<StructType>();
            for (var at = t; at != StructType.HQ && !Done(at); at = SiteSpec.Of(at).needs) way.Insert(0, at);
            if (way.Count <= 1) return way.Count == 0 ? null : MissingSite(t, false);
            var words = new List<string>();
            foreach (var k in way)
            {
                string n = SiteSpec.Of(k).name;
                bool an = n.StartsWith("A");
                words.Add(Rising(k) >= 0 ? (an ? L.F("an {0} (going up)", L.T(n)) : L.F("a {0} (going up)", L.T(n)))
                    : lostKind.Contains(k) ? (an ? L.F("an {0} (yours was destroyed)", L.T(n)) : L.F("a {0} (yours was destroyed)", L.T(n)))
                    : an ? L.F("an {0}", L.T(n)) : L.F("a {0}", L.T(n)));
            }
            return L.F("Needs {0}: build {1}", words[words.Count - 1], string.Join(L.T(", then "), words));
        }

        // What has to stand before a building (or a Mortar pit) can be put down, or null.
        public string SiteNeeds(StructType t, bool brief)
        {
            if (Classic) return null;
            var need = t == StructType.Mortar || t == StructType.Barrier ? StructType.Armory : t == StructType.Nest ? StructType.Barracks
                : SiteSpec.Of(t) != null ? SiteSpec.Of(t).needs : StructType.HQ;
            if (need != StructType.HQ && !Done(need)) return MissingSite(need, brief);
            // A nest's or a mortar's crew is two men's places in the force.
            if (t == StructType.Nest && Population + NestForce > PopCap) return brief ? L.T("FORCE FULL") : L.F("Force full: a nest's crew takes {0}. Build a Depot", NestForce);
            if (t == StructType.Mortar && Population + MortarForce > PopCap) return brief ? L.T("FORCE FULL") : L.F("Force full: a mortar's crew takes {0}. Build a Depot", MortarForce);
            return null;
        }

        // Whether this building may train this kind of man now: the Annex men need its Tech Annex, and the
        // Grenadier and Flamer an Armory standing as well.
        public bool Allowed(Works w, UnitType t)
        {
            if (!w.spec.Trains(t)) return false;
            if (Classic) return true;
            switch (t)
            {
                case UnitType.Breacher: case UnitType.Gunner: case UnitType.Sniper: return w.Has(AddOn.Annex);
                case UnitType.Grenadier: case UnitType.Flamer: return w.Has(AddOn.Annex) && Done(StructType.Armory);
            }
            return true;
        }

        static bool AnnexMan(UnitType t) { return t == UnitType.Breacher || t == UnitType.Gunner || t == UnitType.Sniper || t == UnitType.Grenadier || t == UnitType.Flamer; }
        static bool ArmoryMan(UnitType t) { return t == UnitType.Grenadier || t == UnitType.Flamer; }

        string MissingAnnex(Works w, bool brief, bool here)
        {
            float rising = w != null && w.addon == AddOn.Annex && w.AddonRising ? (1f - w.addonBuilt) * AddOnSpec.Annex.time : w == null ? Rising(AddOn.Annex) : -1f;
            if (rising >= 0) return Missing("Tech Annex", rising, false, brief, L.T("ANNEX"));
            if (brief) return L.T("ANNEX");
            if (here) return w.addon == AddOn.Bay ? L.T("Needs a Tech Annex: this one has a Double Bay (swap it on this card)") : L.T("Needs a Tech Annex: add one on this card");
            return lostAnnex ? L.T("Needs a Barracks with a Tech Annex: yours was destroyed") : L.T("Needs a Barracks with a Tech Annex");
        }

        // Why this building cannot train this kind now, or null.
        public string WhyNot(Structure s, UnitType t, bool brief)
        {
            var w = s.works;
            if (!w.spec.Trains(t)) return brief ? L.T("NO") : L.T("Not trained here");
            if (Classic) return null;
            if (AnnexMan(t) && !w.Has(AddOn.Annex)) return MissingAnnex(w, brief, true);
            if (ArmoryMan(t) && !Done(StructType.Armory)) return MissingSite(StructType.Armory, brief);
            return null;
        }

        // What is missing before this kind of soldier can be trained anywhere, or null. The first thing missing
        // on the way is named: the Barracks, then its Tech Annex, then the Armory.
        public string Needs(UnitType t, bool brief)
        {
            if (BestTrainer(t) != null) return null;
            switch (t)
            {
                case UnitType.Rifle: return brief ? L.T("POST") : L.T("Needs the Command Post");
                case UnitType.Humvee: return brief ? MissingSite(StructType.Motor, true) : Way(StructType.Motor);
                case UnitType.Heli: return brief ? MissingSite(StructType.Helipad, true) : Way(StructType.Helipad);
            }
            if (!Done(StructType.Barracks))
            {
                if (!AnnexMan(t)) return MissingSite(StructType.Barracks, brief);
                if (brief) return Rising(StructType.Barracks) >= 0 ? MissingSite(StructType.Barracks, true) : L.T("BARRACKS");
                if (Rising(StructType.Barracks) >= 0) return ArmoryMan(t) ? L.T("Needs a Barracks (still being built) with a Tech Annex, and an Armory") : L.T("Needs a Barracks (still being built) with a Tech Annex");
                return ArmoryMan(t) ? L.T("Needs a Barracks with a Tech Annex, and an Armory") : L.T("Needs a Barracks with a Tech Annex");
            }
            if (AnnexMan(t) && !Done(AddOn.Annex))
            {
                string why = MissingAnnex(null, brief, false);
                return ArmoryMan(t) && !brief && !Done(StructType.Armory) ? L.F("{0}, and an Armory", why) : why;
            }
            if (ArmoryMan(t) && !Done(StructType.Armory)) return MissingSite(StructType.Armory, brief);
            return brief ? L.T("LOCKED") : L.T("Not available");
        }

        // ---- training ----------------------------------------------------------------------------

        // The least busy finished building that may train this kind. On a tie, the one with a Double Bay.
        public Structure BestTrainer(UnitType t)
        {
            Structure best = null;
            float bd = float.MaxValue;
            foreach (var s in structures)
            {
                var w = s.works;
                if (w == null || s.dead || !w.Done || !Allowed(w, t)) continue;
                float d = (w.queue.Count >= QueueMax ? 1e6f + w.Busy : w.Busy) - (w.Has(AddOn.Bay) ? 0.5f : 0f);
                if (d < bd) { bd = d; best = s; }
            }
            return best;
        }

        public int Queued(UnitType t)
        {
            int n = 0;
            foreach (var s in structures)
            {
                var w = s.works;
                if (w != null) for (int i = 0; i < w.queue.Count; i++) if (w.queue[i] == t) n += w.queueN[i];
            }
            return n;
        }

        // How many men one order here makes now: two with a Double Bay, unless only one can be paid for or fits.
        public int OrderSize(Structure s, UnitType t)
        {
            if (Classic || !s.works.Has(AddOn.Bay)) return 1;
            var us = UnitSpec.Of(t);
            return supply >= ManPrice(t) * 2 && Population + us.force * 2 <= PopCap ? 2 : 1;
        }

        // How many men a press of the troops deck makes, at the building it would train at: the deck's price must
        // be what is paid, and a Double Bay there makes it two.
        public int DeckOrder(UnitType t)
        {
            if (Classic) return 1;
            var at = BestTrainer(t);
            return at == null ? 1 : OrderSize(at, t);
        }

        void Refuse(string why)
        {
            sfx.Ui(sfx.deny, 0.5f);
            hud.Toast(why);
        }

        // From the troops deck: trains at whichever building that makes them is least busy.
        public bool Train(UnitType t)
        {
            if (state != GameState.Playing) return false;
            if (Classic) { Buy(t); return true; }
            var at = BestTrainer(t);
            if (at == null) { Refuse(Needs(t, false)); return false; }
            return TrainAt(at, t);
        }

        public bool TrainAt(Structure s, UnitType t)
        {
            var w = s.works;
            if (state != GameState.Playing || w == null || s.dead) return false;
            if (!w.Done) { Refuse(L.F("{0} is still being built", L.T(w.spec.name))); return false; }
            string why = WhyNot(s, t, false);
            if (why != null) { Refuse(why); return false; }
            if (w.queue.Count >= QueueMax) { Refuse(L.T("Queue full: five at a time")); return false; }
            if (Population + UnitSpec.Of(t).force > PopCap)
            {
                Refuse(L.T("Force limit reached: build a Depot"));
                sfx.Say("force", 6f);
                return false;
            }
            int n = OrderSize(s, t), price = ManPrice(t) * n;
            if (!Spend(price, Sink.Units)) return false;
            w.queue.Add(t);
            w.queuePaid.Add(price);
            w.queueN.Add(n);
            w.last = t;
            w.ordered = true;
            didTrain++;
            if (t == UnitType.Rifle) rifleOrders++;
            sfx.Ui(sfx.buy, 0.5f, 1.1f);
            return true;
        }

        // REPEAT on: the same again, quietly, only when it can be paid for and fits the force.
        void KeepTraining(Structure s)
        {
            var w = s.works;
            var t = w.last;
            if (WhyNot(s, t, true) != null || Population + UnitSpec.Of(t).force > PopCap || supply < ManPrice(t)) return;
            TrainAt(s, t);
        }

        // A man still in the queue, back out for everything paid.
        public void CancelQueue(Structure s, int i)
        {
            var w = s.works;
            if (w == null || i < 0 || i >= w.queue.Count) return;
            Earn(w.queuePaid[i], Source.Refund);
            w.queue.RemoveAt(i);
            w.queuePaid.RemoveAt(i);
            w.queueN.RemoveAt(i);
            if (i == 0) w.train = 0;
            sfx.Ui(sfx.click, 0.5f, 0.8f);
        }

        void RefundQueue(Works w)
        {
            for (int i = 0; i < w.queuePaid.Count; i++) Earn(w.queuePaid[i], Source.Refund);
            w.queue.Clear();
            w.queuePaid.Clear();
            w.queueN.Clear();
        }

        // Men waiting for something that is no longer there (an Armory lost, an Annex swapped) are refunded.
        void PurgeQueues()
        {
            foreach (var s in structures)
            {
                var w = s.works;
                if (w == null || s.dead) continue;
                for (int i = w.queue.Count - 1; i >= 0; i--)
                {
                    if (Allowed(w, w.queue[i])) continue;
                    hud.Toast(L.F("{0} order refunded: {1}", L.T(Short(w.queue[i])), WhyNot(s, w.queue[i], false)));
                    CancelQueue(s, i);
                }
            }
        }

        static string Short(UnitType t) { return UnitSpec.Of(t).name; }

        // ---- taking one away ---------------------------------------------------------------------

        public int CancelRefund(Structure s)
        {
            var w = s.works;
            return elapsed - w.placed <= FreeCancel ? w.spec.cost : Mathf.FloorToInt(w.spec.cost * 0.75f);
        }

        // Half of what it and a finished add-on cost.
        public int SellRefund(Structure s)
        {
            var w = s.works;
            return Mathf.FloorToInt((w.spec.cost + (w.addon != AddOn.None && !w.AddonRising ? w.addonPaid : 0)) * 0.5f);
        }

        // Stop building: everything back in the first five seconds (a slip of the finger costs nothing), three quarters after.
        public void CancelSite(Structure s)
        {
            if (s == null || s.dead || s.works == null || s.works.Done || s == hq) return;
            Abandoned(s);
            Earn(CancelRefund(s), Source.Refund);
            RemoveSite(s);
            hud.Toast(L.F("{0} cancelled", L.T(s.works.spec.name)));
        }

        // Demolish one of your own: half back, and the ground is free at once.
        public void SellSite(Structure s)
        {
            if (s == null || s.dead || s.works == null || !s.works.Done || s == hq) return;
            Abandoned(s);
            int back = SellRefund(s);
            if (s.works.AddonRising) back += AddonRefund(s.works);
            if (s.works.Researching) { back += s.works.researchPaid; s.works.research = Tech.None; }
            Earn(back, Source.Refund);
            RefundQueue(s.works);
            RemoveSite(s);
            PurgeQueues();
            // Taken down by its own crew: a thump heard close by, not a blast that wakes the blocks round the base.
            Blast(s.pos + Vector3.up, 2.5f, 15f);
            hud.Toast(L.F("{0} demolished: +{1}", L.T(s.works.spec.name), back));
        }

        void RemoveSite(Structure s)
        {
            s.dead = true;
            KindsChanged();
            foreach (int c in s.cells) { grid.solid[c] = MapGrid.Open; grid.structAt[c] = null; }
            foreach (int c in s.works.pad) { grid.structAt[c] = null; grid.solid[c] = MapGrid.Open; }
            structures.Remove(s);
            flowTimer = 0;
            LotsUnder(s, false);
            fx.Dust(s.pos + Vector3.up * 0.5f, Mathf.Max(s.works.w, s.works.h) * 0.7f, 14, 3f, 2f);
            sfx.Play(sfx.collapse ?? sfx.place, s.pos, 0.6f, 1.3f);
            // Drawn going down into its own dust rather than vanishing.
            if (!WorksView.Fall(this, s, false) && s.go != null) Destroy(s.go);
        }

        // Broken by the horde: men waiting to be trained are refunded, and what it gave is gone until it is rebuilt.
        void SiteLost(Structure s)
        {
            // Drawn: it leans, sinks into its dust and leaves a burnt wreck a while (WorksView), instead of vanishing.
            WorksView.Fall(this, s, true);
            foreach (int c in s.works.pad) { grid.structAt[c] = null; grid.solid[c] = MapGrid.Open; }
            LotsUnder(s, false);
            RefundQueue(s.works);
            RefundResearch(s, false);
            KindsChanged();
            if (s.works.Done && !Done(s.type)) lostKind.Add(s.type);
            if (s.type == StructType.Barracks && s.works.Has(AddOn.Annex) && !Done(AddOn.Annex)) lostAnnex = true;
            PurgeQueues();
            // Heard as far as a collapse, not across the district (a lost Barracks used to wake everything within 100 m).
            Blast(s.pos + Vector3.up * 2f, 5f, HeardFrom);
            fx.Dust(s.pos, 4f, 16, 4f, 2.5f);
            hud.Toast(L.F("{0} destroyed", L.T(s.works.spec.name)));
            Raise(s.pos, L.F("{0} LOST", L.Up(L.T(s.works.spec.name))));
            if (!Bench.Running && mode != Mode.Replay) hud.SiteLost(L.T(s.works.spec.name));
            sfx.Ui(sfx.deny, 0.7f, 0.7f);
        }

        // ---- add-ons: a Tech Annex or a Double Bay on the pad -------------------------------------

        public static RectInt PadRect(Works w)
        {
            if (w.addonCells.Count == 0) return new RectInt(0, 0, 0, 0);
            int x0 = int.MaxValue, y0 = int.MaxValue, x1 = int.MinValue, y1 = int.MinValue;
            foreach (int c in w.addonCells)
            {
                int x = c % MapGrid.N, y = c / MapGrid.N;
                x0 = Mathf.Min(x0, x); y0 = Mathf.Min(y0, y); x1 = Mathf.Max(x1, x); y1 = Mathf.Max(y1, y);
            }
            return new RectInt(x0, y0, x1 - x0 + 1, y1 - y0 + 1);
        }

        public static Vector3 PadCentre(Works w)
        {
            var r = PadRect(w);
            return SiteCentre(r.x, r.y, r.width, r.height);
        }

        // Why this add-on cannot go on this building now, or null. Supply is left to the button.
        public string AddonProblem(Structure s, AddOn a)
        {
            var w = s.works;
            if (w == null || s.dead || !w.spec.Pad) return L.T("This building takes no add-on");
            if (!w.Done) return L.F("{0} is still being built", L.T(w.spec.name));
            if (w.AddonRising) return L.T("An add-on is already going up");
            if (w.Has(a)) return L.T("It has one already");
            if (w.addon == AddOn.None)
            {
                foreach (int c in w.addonCells)
                {
                    if (grid.crowd[c] > 0) return L.T("Machines on the pad");
                    if (grid.solid[c] != MapGrid.Open) return L.T("Something is in the way on the pad");
                }
                if (!Reachable(PadRect(w), -1, false)) return L.T("It would wall in your post or a door");
            }
            return null;
        }

        // Puts an add-on on the pad, or swaps the one there for the other kind (the old one goes, nothing back for it).
        public bool BuildAddon(Structure s, AddOn a)
        {
            if (state != GameState.Playing) return false;
            string why = AddonProblem(s, a);
            if (why != null) { Refuse(why); return false; }
            var spec = AddOnSpec.Of(a);
            if (!Spend(spec.cost, Sink.Buildings)) return false;
            var w = s.works;
            bool swap = w.addon != AddOn.None;
            SiteModels.ClearAddon(w);
            KindsChanged();
            w.addon = a;
            w.addonBuilt = 0f;
            w.addonPlaced = elapsed;
            w.addonPaid = spec.cost;
            foreach (int c in w.addonCells)
            {
                if (!s.cells.Contains(c)) s.cells.Add(c);
                grid.solid[c] = MapGrid.Built;
            }
            flowTimer = 0;
            StepAside(s);
            SiteModels.DressAddon(s);
            fx.Dust(PadCentre(w) + Vector3.up * 0.3f, 2.5f, 8, 2.5f, 1.4f);
            sfx.Play(sfx.place, PadCentre(w), 0.8f, 0.9f);
            if (swap) { PurgeQueues(); if (w.Researching && TechSpec.Of(w.research).annex) RefundResearch(s, true); }
            hud.Toast(swap ? L.F("{0} going up in place of the old add-on: {1} s", L.T(spec.name), spec.time) : L.F("{0} going up: {1} s", L.T(spec.name), spec.time));
            didAddon++;
            if (s.type == StructType.Barracks) { if (a == AddOn.Annex) annexPlaced++; else bayPlaced++; }
            return true;
        }

        public int didAddon;

        public int AddonRefund(Works w)
        {
            return elapsed - w.addonPlaced <= FreeCancel ? w.addonPaid : Mathf.FloorToInt(w.addonPaid * 0.75f);
        }

        // Stop an add-on going up: everything back in the first five seconds, three quarters after. The pad is open again.
        public void CancelAddon(Structure s)
        {
            var w = s.works;
            if (w == null || !w.AddonRising) return;
            var spec = AddOnSpec.Of(w.addon);
            Earn(AddonRefund(w), Source.Refund);
            SiteModels.ClearAddon(w);
            w.addon = AddOn.None;
            w.addonPaid = 0;
            foreach (int c in w.addonCells) { s.cells.Remove(c); grid.solid[c] = MapGrid.Open; }
            flowTimer = 0;
            sfx.Ui(sfx.click, 0.5f, 0.8f);
            hud.Toast(L.F("{0} cancelled", L.T(spec.name)));
        }

        void AddonDone(Structure s)
        {
            KindsChanged();
            var w = s.works;
            var spec = AddOnSpec.Of(w.addon);
            SiteModels.FinishAddon(w);
            fx.Dust(PadCentre(w) + Vector3.up * 0.4f, 3f, 10, 3f, 1.6f);
            sfx.Play(sfx.place, s.pos, 1f, 0.85f);
            sfx.Ui(sfx.buy, 0.5f, 1.3f);
            sfx.Say("built", 4f, false);
            if (w.addon == AddOn.Annex && s.type == StructType.Motor) hud.Toast(L.T("Tech Annex ready: Armour Plating and Twin Gun research on this Motor Pool's card"));
            else if (w.addon == AddOn.Annex)
            {
                lostAnnex = false;
                hud.Toast(Done(StructType.Armory) ? L.T("Tech Annex ready: Breachers, Gunners, Snipers, Grenadiers and Flamers") : L.T("Tech Annex ready: Breachers, Gunners and Snipers. An Armory adds Grenadiers and Flamers"));
            }
            else hud.Toast(s.type == StructType.Motor ? L.T("Double Bay ready: every order here trains two trucks") : L.T("Double Bay ready: every order here trains two men"));
            hud.Unlocked(s);
        }

        // The building of yours the pointer is over, judged on its whole height, not only where the ground is.
        public Structure SiteUnder(Ray ray)
        {
            Structure best = null;
            float bd = float.MaxValue;
            foreach (var s in structures)
            {
                var w = s.works;
                if (w == null || s.dead) continue;
                float h = Mathf.Max(1.5f, w.spec.height * Mathf.Max(0.15f, w.built));
                var b = new Bounds(s.pos + Vector3.up * h * 0.5f, new Vector3(w.w * MapGrid.Cell, h, w.h * MapGrid.Cell));
                if (b.IntersectRay(ray, out float d) && d < bd) { bd = d; best = s; }
            }
            return best;
        }
    }
}
