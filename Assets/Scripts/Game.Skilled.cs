using System.Collections.Generic;
using UnityEngine;

namespace Horde
{
    // The skilled autopilot (-policy skilled, BALANCE_HARD 2.6): the stand-in for a careful human, so balance is
    // measured against someone who walls in, keeps his buildings inside the wall, fetches crates, keeps his army in
    // blocks behind the wall on the sides the gate marks show, and takes cards by their worth.
    public partial class Game
    {
        // The wall box: how many cells out from the post each side's wall stands (north, east, south, west). It is
        // tight, so the men behind it are inside the post's quick-reload ring and under its gun. Buildings go behind
        // the south wall, in SkIn (cells from the post), the side the horde opens last.
        public static int[] SkD = { 9, 9, 7, 9 };
        static readonly RectInt SkIn = new RectInt(-13, -24, 27, 15);
        // North, east, south, west: walled (once a side is marked it stays wanted), and the army's share of each.
        readonly bool[] skWant = new bool[4];
        readonly float[] skShare = new float[4];
        readonly int[] skCount = new int[4], skAt = new int[4];
        readonly List<Structure> skRun = new List<Structure>();
        readonly List<Unit> skOrder = new List<Unit>();
        readonly Dictionary<Unit, Vector3> skGo = new Dictionary<Unit, Vector3>();
        // Each man's side (high bits) and place on it (low eight bits).
        readonly Dictionary<Unit, int> skSide = new Dictionary<Unit, int>();
        readonly HashSet<int> skTaken = new HashSet<int>();
        int skSig;
        float skPressT;
        bool skBack;
        readonly float[] skPress = new float[4];
        readonly List<Unit> skFree = new List<Unit>();

        // Awake infected in the 30 m outside a side's wall.
        float SkPressure(int side)
        {
            float c = MapGrid.Cell, x0 = hq.pos.x - SkD[3] * c, x1 = hq.pos.x + SkD[1] * c, z0 = hq.pos.z - SkD[2] * c, z1 = hq.pos.z + SkD[0] * c;
            switch (side)
            {
                case 0: return horde.AwakeIn(x0 - 10f, z1 - 4f, x1 + 10f, z1 + 30f);
                case 1: return horde.AwakeIn(x1 - 4f, z0 - 10f, x1 + 30f, z1 + 10f);
                case 2: return horde.AwakeIn(x0 - 10f, z0 - 30f, x1 + 10f, z0 + 4f);
                default: return horde.AwakeIn(x0 - 30f, z0 - 10f, x0 + 4f, z1 + 10f);
            }
        }
        int skCrate = -1;

        static readonly int[] SkDx = { 0, 1, 0, -1 }, SkDy = { 1, 0, -1, 0 };

        static int SideIndex(Vector3 to)
        {
            string s = SideOf(to);
            return s == "NORTH" ? 0 : s == "EAST" ? 1 : s == "SOUTH" ? 2 : 3;
        }

        // Cells in a side's wall, corner to corner.
        static int SkLen(int side) { return side == 0 || side == 2 ? SkD[1] + SkD[3] + 1 : SkD[0] + SkD[2] + 1; }

        // The k-th cell of a side's wall, counted from the middle outwards, so the part facing the road goes up first.
        void SkWallCell(int side, int k, out int x, out int y)
        {
            int n = SkLen(side), mid = n / 2;
            int i = mid + (k + 1) / 2 * ((k & 1) == 1 ? 1 : -1);
            i = Mathf.Clamp(i, 0, n - 1);
            int hx = city.hqX, hy = city.hqY;
            if (side == 0) { x = hx - SkD[3] + i; y = hy + SkD[0]; }
            else if (side == 2) { x = hx - SkD[3] + i; y = hy - SkD[2]; }
            else if (side == 1) { x = hx + SkD[1]; y = hy - SkD[2] + i; }
            else { x = hx - SkD[3]; y = hy - SkD[2] + i; }
        }

        // Puts up what is missing of one side, keeping `keep` in hand. True if the side is whole.
        // For the bench: skClose 0 walls only the marked sides; skTrim leaves that many cells open at each end of a
        // side (gaps at the corners, so the horde streams in through them instead of packing the whole wall).
        public static int skClose = 1, skTrim = 2, skFall;
        // skBlock 1: the whole army in one block on the side with the most coming (or the most at the wall), as run A
        // played it; skBackM: metres the army stands behind its wall.
        public static int skBlock;
        public static float skBackM = 4.5f;

        bool SkWall(int side, int keep)
        {
            bool whole = true;
            int n = SkLen(side);
            for (int k = 0; k < n; k++)
            {
                int i = n / 2 + (k + 1) / 2 * ((k & 1) == 1 ? 1 : -1);
                if (i < skTrim || i >= n - skTrim) continue;
                SkWallCell(side, k, out int x, out int y);
                int c = y * MapGrid.N + x;
                if (grid.structAt[c] != null || grid.solid[c] != MapGrid.Open) continue;
                // In a wave a gap is only filled where nobody is chewing at it.
                Vector3 at = MapGrid.Center(x, y);
                if (waveActive && horde.AwakeIn(at.x - 5f, at.z - 5f, at.x + 5f, at.z + 5f) > 0) { whole = false; continue; }
                if (supply < PriceOf(StructType.Sandbag) + keep || !CanPlace(StructType.Sandbag, x, y)) { whole = false; continue; }
                OrderPlace(StructType.Sandbag, x, y);
            }
            return whole;
        }

        // -tune Game.skTrace=1: a line every 5 s of a wave with the men on each side, the wall left and who is inside.
        public static int skTrace;
        float skTraceT;

        void SkTraceLine()
        {
            if (skTrace == 0 || !waveActive || (skTraceT -= 1f) > 0) return;
            skTraceT = 5f;
            float c = MapGrid.Cell;
            int inside = horde.AwakeIn(hq.pos.x - SkD[3] * c + 1f, hq.pos.z - SkD[2] * c + 1f, hq.pos.x + SkD[1] * c - 1f, hq.pos.z + SkD[0] * c - 1f);
            var sb = new System.Text.StringBuilder("trace t=" + (int)waveClock + " lost=" + lost + " inside=" + inside + " awake=" + horde.awake + " men");
            int[] men = new int[5];
            foreach (var u in units)
            {
                if (u.dead) continue;
                Vector3 d = u.transform.position - hq.pos;
                bool out_ = d.x > SkD[1] * c + 2f || d.x < -SkD[3] * c - 2f || d.z > SkD[0] * c + 2f || d.z < -SkD[2] * c - 2f;
                men[out_ ? 4 : SideIndex(d)]++;
            }
            for (int i = 0; i < 5; i++) sb.Append(' ').Append("NESWo"[i]).Append(men[i]);
            sb.Append(" wall");
            for (int sd = 0; sd < 4; sd++)
            {
                int n = 0;
                for (int k = 0; k < SkLen(sd); k++) { SkWallCell(sd, k, out int x, out int y); var st = grid.structAt[y * MapGrid.N + x]; if (st != null && !st.dead) n++; }
                sb.Append(' ').Append("NESW"[sd]).Append(n);
            }
            runLog.Add(sb.ToString());
        }

        void BotSkilled()
        {
            SkHeadStart();
            SkTraceLine();
            int c = Cleared;
            botReserve = 0;
            // The sides the next (or this) wave comes from are walled first, before anything else is bought.
            System.Array.Clear(skCount, 0, 4);
            foreach (var p in pushes) { int s = SideIndex(p.at - hq.pos); skWant[s] = true; skCount[s] += p.count; }
            bool gates = true;
            for (int s = 0; s < 4; s++) if (skCount[s] > 0) gates &= SkWall(s, 0);
            int army = 0;
            foreach (var u in units) if (!u.dead && u.type != UnitType.Humvee) army++;
            // A floor of men before buildings: the post alone can keep up with it.
            int floor = Mathf.Min(PopCap - 2, 10 + 5 * Mathf.Max(1, wave));
            SkTrain(army < floor ? 0 : 1);
            SkRoof();
            SkSearch();
            if (!gates) return;
            if (army < floor && supply < 120) return;
            // Depots before the force fills; then the tree in the order a wall player wants it.
            // Guns behind the wall from the first break, and the gate walls stacked from the third: saved for ahead of
            // depots, the tree and more men.
            // A heli line is rushed ahead of the nests and the rest of the box.
            if (skHeli > 0 && BotCount(StructType.Barracks) > 0) botReserve = SkRush(c);
            if (botReserve == 0) botReserve = SkNests(c);
            // After the first wave the box is closed, the sides beside the marked ones first: a wall with an open end
            // only sends the horde round it.
            if (botReserve == 0 && c >= 1 && skClose > 0)
                for (int k = 0; k < 4 && botReserve == 0; k++)
                {
                    int sd = k == 0 ? 1 : k == 1 ? 3 : k == 2 ? 0 : 2;
                    if (skCount[sd] == 0 && !SkWall(sd, 0)) botReserve = 4 * PriceOf(StructType.Sandbag);
                }
            if (botReserve == 0 && Population >= PopCap - 4 && Rising(StructType.Depot) < 0 && 20 + 8 * DepotsDone < 120) botReserve = SkSite(StructType.Depot);
            if (botReserve == 0 && c >= 2) botReserve = SkStackGates();
            if (botReserve == 0) botReserve = SkSteps(c);
            SkTrain(1);
            BotRepair();
            if (supply < botReserve + 40) return;
            // The rest of the box, then the wall stacked higher.
            for (int s = 0; s < 4; s++) if (skWant[s] && skCount[s] == 0) SkWall(s, botReserve + 60);
            if (skClose > 0 && (wave >= 2 || c >= 1)) for (int s = 0; s < 4; s++) if (skCount[s] == 0) SkWall(s, botReserve + 150);
            if (Population >= PopCap - 2 && supply > botReserve + 250 || supply > botReserve + 500) SkStack();
            SkBarrels();
            if (skMortar > 0 && supply > botReserve + 200)
            {
                skRun.Clear();
                foreach (var st in structures) if (st.type == StructType.Mortar && !st.dead && st.level < 2) { skRun.Add(st); break; }
                if (skRun.Count > 0) OrderPieces(Op.Improve, skRun);
            }
            BotSpareResearch();
        }

        // The hard review's strong lines (BALANCE_HARD 4), for the bench to measure; all off by default.
        // skMortar: this many mortar pits round the post, the Armory straight after the Barracks.
        // skBarrels: fuel barrels kept on the roads outside each gate wall, far enough apart not to set each other off.
        // skGren: one grenadier for this many men from the second wave, the Annex and Armory early.
        // skHeli: this many helicopters, the Armory, Motor Pool and Helipad straight after the Barracks.
        // skRoof: the nearest building to the post kept full (ten), snipers first.
        public static int skMortar, skBarrels, skGren, skHeli, skRoof;
        // skHead=6: the run starts in the break before that wave, with skHeadBudget to spend (what a careful player has
        // earned by then, everything bought kept), the cards of the waves skipped and a break of skHeadBreak seconds to
        // spend it in, so the strong lines are compared at equal money against the same waves.
        public static int skHead, skHeadBudget;
        public static float skHeadBreak = 300f;
        bool skHeaded;

        void SkHeadStart()
        {
            if (skHeaded || skHead <= 1 || waveActive || wave > 0) return;
            skHeaded = true;
            wave = skHead - 1;
            Earn(Mathf.Max(0, skHeadBudget - supply), Source.Debug);
            for (int i = 1; i < skHead; i++) OweOffer(true);
            waveTimer = skHeadBreak;
            PlanWave();
            BotLog("head start: wave " + skHead + " next");
        }

        // skSearch=6: a squad of that many riflemen picks over the city for its loot: the nearest unsearched building
        // that has some, in a wave only on a side nothing is coming from this wave.
        public static int skSearch;
        public static float skSearchFar = 130f;
        readonly List<Unit> skSquad = new List<Unit>();
        Building skTarget;

        void SkSearch()
        {
            if (skSearch <= 0) return;
            for (int i = skSquad.Count - 1; i >= 0; i--) if (skSquad[i] == null || skSquad[i].dead) skSquad.RemoveAt(i);
            if (skSquad.Count < skSearch && units.Count > skSearch * 3)
                foreach (var u in units)
                {
                    if (skSquad.Count >= skSearch) break;
                    if (u.dead || u.type != UnitType.Rifle || u.house != null || skSquad.Contains(u)) continue;
                    skSquad.Add(u);
                    skSide.Remove(u);
                }
            if (skSquad.Count == 0) return;
            if (skTarget != null && !skTarget.searched && !skTarget.destroyed) return;
            Vector3 at = skSquad[0].transform.position;
            Building best = null;
            float bd = float.MaxValue;
            foreach (var b in city.buildings)
            {
                if (b.destroyed || b.searched || b.loot <= 0 || b.doorCell < 0 || b.Charged || b.garrison.Count > 0) continue;
                Vector3 to = b.center - hq.pos;
                if (to.magnitude > skSearchFar) continue;
                if (waveActive && skCount[SideIndex(to)] > 0) continue;
                float d = (b.center - at).sqrMagnitude;
                if (d < bd) { bd = d; best = b; }
            }
            skTarget = best;
            if (best != null) SendIn(best, skSquad);
            else foreach (var u in skSquad) if (u.house != null && u.Sheltered) OrderMove(u, hq.pos + new Vector3(0, 0, -6f));
        }

        void SkRoof()
        {
            if (skRoof <= 0 || waveActive) return;
            Building best = null;
            float bd = 45f * 45f;
            foreach (var b in city.buildings)
            {
                if (b.destroyed || b.rubble || b.doorCell < 0) continue;
                float d = (b.center - hq.pos).sqrMagnitude;
                if (d < bd) { bd = d; best = b; }
            }
            if (best == null || best.garrison.Count >= Building.MaxGarrison) return;
            skFree.Clear();
            for (int pass = 0; pass < 2 && skFree.Count + best.garrison.Count < Building.MaxGarrison; pass++)
                foreach (var u in units)
                {
                    if (u.dead || u.house != null || !u.Infantry || (pass == 0) != (u.type == UnitType.Sniper)) continue;
                    if (skFree.Count + best.garrison.Count >= Building.MaxGarrison) break;
                    skFree.Add(u);
                }
            foreach (var u in skFree) skSide.Remove(u);
            if (skFree.Count > 0) SendIn(best, skFree);
        }

        int SkRush(int c)
        {
            var bar = BotFirst(StructType.Barracks);
            if (bar == null) return 0;
            if ((skGren > 0 || skMortar > 0 || skHeli > 0) && BotCount(StructType.Armory) == 0) return SkSite(StructType.Armory);
            if (skGren > 0 && !BotHasAddon(StructType.Barracks, AddOn.Annex)) return BotAddon(BotFirst(StructType.Barracks, true) ?? bar, AddOn.Annex);
            if (skHeli > 0 && BotFirst(StructType.Armory) != null && BotCount(StructType.Motor) == 0) return SkSite(StructType.Motor);
            if (skHeli > 0 && BotFirst(StructType.Motor) != null && BotCount(StructType.Helipad) == 0) return SkSite(StructType.Helipad);
            if (skMortar > 0 && BotFirst(StructType.Armory) != null)
            {
                int n = 0;
                foreach (var st in structures) if (st.type == StructType.Mortar && !st.dead) n++;
                if (n < skMortar)
                {
                    if (supply < PriceOf(StructType.Mortar)) return PriceOf(StructType.Mortar);
                    // A ring three to five cells round the post: far enough from the wall that the crowd there is in reach.
                    for (int k = 0; k < 40; k++)
                    {
                        float a = k * 137.5f * Mathf.Deg2Rad, r = 3.5f + (k % 3);
                        int x = city.hqX + Mathf.RoundToInt(Mathf.Sin(a) * r), y = city.hqY + Mathf.RoundToInt(Mathf.Cos(a) * r);
                        if (CanPlace(StructType.Mortar, x, y) && OrderPlace(StructType.Mortar, x, y)) { BotLog("placed Mortar pit"); return 0; }
                    }
                }
            }
            return 0;
        }

        // Barrels on the gate roads, 3 and 7 cells beyond the wall, four cells apart, only between waves.
        void SkBarrels()
        {
            if (skBarrels <= 0 || waveActive) return;
            for (int sd = 0; sd < 4; sd++)
            {
                if (skCount[sd] == 0) continue;
                int have = 0;
                for (int k = 0; k < skBarrels * 3 && have < skBarrels; k++)
                {
                    int out_ = SkD[sd] + (k % 2 == 0 ? 3 : 7), along = ((k / 2) % 2 == 0 ? 1 : -1) * ((k / 2 + 1) / 2) * 4 + (k % 2 == 0 ? 0 : 2);
                    int x = city.hqX + SkDx[sd] * out_ + (SkDx[sd] == 0 ? along : 0), y = city.hqY + SkDy[sd] * out_ + (SkDy[sd] == 0 ? along : 0);
                    if (!MapGrid.In(x, y)) continue;
                    var st = grid.structAt[y * MapGrid.N + x];
                    if (st != null && st.type == StructType.Barrel && !st.dead) { have++; continue; }
                    if (supply < PriceOf(StructType.Barrel) + botReserve + 40 || !CanPlace(StructType.Barrel, x, y)) continue;
                    if (OrderPlace(StructType.Barrel, x, y)) have++;
                }
            }
        }

        int SkSteps(int c)
        {
            if (BotCount(StructType.Barracks) == 0) return SkSite(StructType.Barracks);
            int rush = SkRush(c);
            if (rush != 0) return rush;
            var bar = BotFirst(StructType.Barracks);
            if (c >= 2 && bar != null && !BotHasAddon(StructType.Barracks, AddOn.Annex)) return BotAddon(BotFirst(StructType.Barracks, true) ?? bar, AddOn.Annex);
            if (c >= 2 && BotCount(StructType.Comms) == 0) return SkSite(StructType.Comms);
            if (c >= 3 && BotCount(StructType.Armory) == 0) return SkSite(StructType.Armory);
            var arm = BotFirst(StructType.Armory);
            if (arm != null && startedTech[(int)Tech.Weapons] == 0) return BotResearch(arm, Tech.Weapons);
            if (c >= 4 && arm != null && startedTech[(int)Tech.Armour] == 0) return BotResearch(arm, Tech.Armour);
            if (c >= 5 && BotCount(StructType.Barracks) < 2) return SkSite(StructType.Barracks);
            if (c >= 5 && arm != null && startedTech[(int)Tech.Weapons] < 2) return BotResearch(arm, Tech.Weapons);
            if (c >= 6 && !BotHasAddon(StructType.Barracks, AddOn.Bay)) { var bare = BotFirst(StructType.Barracks, true); if (bare != null) return BotAddon(bare, AddOn.Bay); }
            if (c >= 7 && arm != null && startedTech[(int)Tech.Weapons] < 3) return BotResearch(arm, Tech.Weapons);
            if (c >= 8 && arm != null && startedTech[(int)Tech.Armour] < 2) return BotResearch(arm, Tech.Armour);
            return 0;
        }

        // A building inside the wall, closest to the post first; outside to the south only if nothing fits.
        int SkSite(StructType t)
        {
            var s = SiteSpec.Of(t);
            if (SiteNeeds(t, true) != null) return 0;
            if (supply < s.cost || botSiteWait > 0) return s.cost;
            if ((SkSpot(s, out int cx, out int cy, out int rot) || BotSpot(s, out cx, out cy, out rot)) && OrderSite(t, cx, cy, rot))
            {
                BotLog("placed " + s.name);
                return 0;
            }
            botSiteWait = 5f;
            return s.cost;
        }

        bool SkSpot(SiteSpec s, out int bx, out int by, out int brot)
        {
            bx = by = brot = 0;
            int hx = city.hqX, hy = city.hqY;
            var inner = new RectInt(hx + SkIn.x, hy + SkIn.y, SkIn.width, SkIn.height);
            for (int d = 2; d <= 24; d++)
            for (int dy = -d; dy <= d; dy++)
            for (int dx = -d; dx <= d; dx++)
            {
                if (Mathf.Max(Mathf.Abs(dx), Mathf.Abs(dy)) != d) continue;
                for (int rot = 0; rot < 2; rot++)
                {
                    SiteRect(s, hx + dx, hy + dy, rot, out int x0, out int y0, out int w, out int h);
                    if (x0 < inner.xMin || y0 < inner.yMin || x0 + w > inner.xMax || y0 + h > inner.yMax) continue;
                    if (SiteProblem(s, hx + dx, hy + dy, rot, null, null, out bool poor) != null) continue;
                    bx = hx + dx; by = hy + dy; brot = rot;
                    return true;
                }
            }
            return false;
        }

        // How many of each kind the army wants, by what the waves bring: snipers for spitters, grenadiers for brutes.
        float SkWant(UnitType t, int army)
        {
            int w = wave + (waveActive ? 0 : 1);
            switch (t)
            {
                case UnitType.Rifle: return 1e6f;
                case UnitType.Sniper: return w >= 3 ? army / 12f : 0f;
                case UnitType.Grenadier: return skGren > 0 ? (w >= 2 ? army / (float)skGren : 0f) : w >= 4 ? army / 8f : 0f;
                case UnitType.Heli: return skHeli;
                case UnitType.Medic: return w >= 3 ? army / 10f : 0f;
                case UnitType.Gunner: return w >= 3 ? army / 6f : 0f;
            }
            return 0f;
        }

        // Every queue kept two deep: the post makes riflemen, a Barracks the specialist furthest below what is wanted.
        // keep 0: only riflemen and only from the post, for the floor of men before anything else is bought.
        void SkTrain(int mode)
        {
            var have = botHave;
            System.Array.Clear(have, 0, have.Length);
            int army = 0;
            foreach (var u in units) if (!u.dead) { have[(int)u.type]++; if (u.type != UnitType.Humvee) army++; }
            for (int t = 0; t < have.Length; t++) have[t] += Queued((UnitType)t);
            foreach (var s in structures)
            {
                var w = s.works;
                if (w == null || s.dead || !w.Done || w.spec.trains.Length == 0 || w.queue.Count >= 2) continue;
                UnitType pick = UnitType.Rifle;
                float lack = 1f;
                foreach (var t in w.spec.trains)
                {
                    if (t == UnitType.Rifle || !Allowed(w, t) || mode == 0) continue;
                    float want = SkWant(t, army);
                    if (want <= 0) continue;
                    float r = have[(int)t] / want;
                    if (r < lack) { lack = r; pick = t; }
                }
                if (!w.spec.Trains(pick)) continue;
                if (Population + UnitSpec.Of(pick).force > PopCap) continue;
                int price = ManPrice(pick) * OrderSize(s, pick);
                if (supply - price < (mode == 0 ? 0 : botReserve)) continue;
                if (OrderTrain(s, pick)) have[(int)pick] += OrderSize(s, pick);
            }
        }

        // Guns just behind the wall on the side with the most coming at it: two after the first wave, then one more
        // every other wave.
        int SkNests(int c)
        {
            int nests = 0;
            foreach (var st in structures) if (st.type == StructType.Nest && !st.dead) nests++;
            if (c < 1 || nests >= Mathf.Min(8, 1 + (c + 1) / 2) || SiteNeeds(StructType.Nest, true) != null) return 0;
            if (supply < PriceOf(StructType.Nest)) return PriceOf(StructType.Nest);
            // The side with the most coming at it, the slot along it the nests have not used yet.
            int best = 0;
            for (int s = 1; s < 4; s++) if (skCount[s] > skCount[best]) best = s;
            for (int k = 0; k < 9; k++)
            {
                int along = (k % 3 - 1) * 6 + (k / 3) * 2;
                int x = city.hqX + SkDx[best] * (SkD[best] - 1) + (SkDx[best] == 0 ? along : 0);
                int y = city.hqY + SkDy[best] * (SkD[best] - 1) + (SkDy[best] == 0 ? along : 0);
                if (!CanPlace(StructType.Nest, x, y)) continue;
                OrderPlace(StructType.Nest, x, y);
                return 0;
            }
            return 0;
        }

        // The walls of the sides this wave comes from, stacked higher a few pieces at a time. Returns what is saved for.
        int SkStackGates()
        {
            for (int sd = 0; sd < 4; sd++)
            {
                if (skCount[sd] == 0) continue;
                skRun.Clear();
                for (int k = 0; k < SkLen(sd) && skRun.Count < 5; k++)
                {
                    SkWallCell(sd, k, out int x, out int y);
                    var st = grid.structAt[y * MapGrid.N + x];
                    if (st != null && st.type == StructType.Sandbag && !st.dead && st.level < 2) skRun.Add(st);
                }
                if (skRun.Count == 0) continue;
                int price = UpgradePrice(skRun);
                if (supply < price) return price;
                OrderPieces(Op.Improve, skRun);
                return 0;
            }
            return 0;
        }

        // The wall stacked higher, the most-attacked side first.
        void SkStack()
        {
            skRun.Clear();
            int best = 0;
            for (int s = 1; s < 4; s++) if (skCount[s] > skCount[best]) best = s;
            for (int k = 0; k < SkLen(best) && skRun.Count < 6; k++)
            {
                SkWallCell(best, k, out int x, out int y);
                var st = grid.structAt[y * MapGrid.N + x];
                if (st != null && st.type == StructType.Sandbag && !st.dead && st.level < 2) skRun.Add(st);
            }
            if (skRun.Count > 0 && supply >= UpgradePrice(skRun) + botReserve + 200) OrderPieces(Op.Improve, skRun);
        }

        // The army in blocks 3 to 6 m behind the wall, shared over the sides by what comes at each; the truck fetches
        // crates when the street round them is clear; air calls on the thickest crowd away from the wall.
        void SkTactics()
        {
            float total = 0;
            for (int s = 0; s < 4; s++) total += skCount[s];
            int walled = 0;
            for (int s = 0; s < 4; s++) if (skWant[s]) walled++;
            for (int s = 0; s < 4; s++)
                skShare[s] = (total > 0 ? 0.8f * skCount[s] / total : 0f) + (skWant[s] ? (total > 0 ? 0.2f : 1f) / Mathf.Max(1, walled) : 0f);
            if (skBlock > 0) SkBlockShare();
            // A new plan in a break: everyone is shared out again. Otherwise each man keeps his side and his place, and
            // a new man goes where the share is shortest, to the first free place (the long guns two rows back).
            int sig = 0;
            foreach (var p in pushes) sig = sig * 31 + p.count + SideIndex(p.at - hq.pos);
            if (sig != skSig && !waveActive) { skSig = sig; skSide.Clear(); }
            // In a wave, every few seconds: the sides with the horde at their wall take the men of the quiet sides.
            if (waveActive && (skPressT -= 1f) <= 0)
            {
                skPressT = 3f;
                float press = 0;
                for (int sd = 0; sd < 4; sd++) { skPress[sd] = SkPressure(sd); press += skPress[sd]; }
                if (press > 20f && skBlock > 0) { if (SkBlockShare()) skSide.Clear(); }
                else if (press > 20f)
                {
                    // Freed men go where the horde is now, or where a push of this wave is still to come.
                    for (int sd = 0; sd < 4; sd++) skShare[sd] = 0.5f * skPress[sd] / press + (skCount[sd] > 0 ? 0.5f * skShare[sd] : 0f);
                    skFree.Clear();
                    foreach (var u in units)
                    {
                        if (!skSide.TryGetValue(u, out int had)) continue;
                        int sd = had >> 8;
                        if (u.dead || skCount[sd] > 0 || skPress[sd] > 0.15f * press) continue;
                        Vector3 p = u.transform.position;
                        if (horde.FindNearest(p.x, p.z, Mathf.Min(u.spec.range, 25f) + 4f, false) < 0) skFree.Add(u);
                    }
                    foreach (var u in skFree) skSide.Remove(u);
                }
            }
            skOrder.Clear();
            foreach (var u in units) if (!u.dead && u.type != UnitType.Humvee && u.type != UnitType.Heli && u.house == null && !skSquad.Contains(u)) skOrder.Add(u);
            System.Array.Clear(skAt, 0, 4);
            skTaken.Clear();
            foreach (var u in skOrder) if (skSide.TryGetValue(u, out int had)) { skAt[had >> 8]++; skTaken.Add(had); }
            foreach (var u in skOrder)
            {
                if (skSide.ContainsKey(u)) continue;
                int side = 0;
                float lack = float.MinValue;
                for (int sd = 0; sd < 4; sd++) { float l = skShare[sd] * skOrder.Count - skAt[sd]; if (skShare[sd] > 0 && l > lack) { lack = l; side = sd; } }
                int j = Rank(u.type) >= 3 ? 30 : 0;
                while (skTaken.Contains(side << 8 | j)) j++;
                skSide[u] = side << 8 | j;
                skTaken.Add(side << 8 | j);
                skAt[side]++;
            }
            // The wall is breached and the horde is inside: everyone falls back round the post, under its gun and in
            // its quick-reload ring, and goes back out once the box is clear.
            float cl = MapGrid.Cell;
            int inside = horde.AwakeIn(hq.pos.x - SkD[3] * cl + 1f, hq.pos.z - SkD[2] * cl + 1f, hq.pos.x + SkD[1] * cl - 1f, hq.pos.z + SkD[0] * cl - 1f);
            if (!skBack && skFall > 0 && waveActive && inside > Mathf.Max(20, skOrder.Count / 2)) { skBack = true; BotLog("fall back, " + inside + " inside"); }
            else if (skBack && (inside < 4 || !waveActive)) skBack = false;
            if (skBack)
            {
                for (int i = 0; i < skOrder.Count; i++)
                {
                    var u = skOrder[i];
                    float a = i * 137.5f * Mathf.Deg2Rad, r = 8f + (i % 3) * 1.8f;
                    Vector3 slot = hq.pos + new Vector3(Mathf.Sin(a), 0, Mathf.Cos(a)) * r;
                    if ((u.transform.position - slot).sqrMagnitude < 16f || u.Moving && skGo.TryGetValue(u, out Vector3 was) && (was - slot).sqrMagnitude < 4f) continue;
                    skGo[u] = slot;
                    OrderMove(u, slot, a * Mathf.Rad2Deg);
                }
                skOrder.Clear();
            }
            foreach (var u in skOrder)
            {
                int place = skSide[u], side = place >> 8, j = place & 255;
                int row = j / 15, col = j % 15 - 7;
                float depth = SkD[side] * MapGrid.Cell - skBackM - row * 2f;
                Vector3 fwd = new Vector3(SkDx[side], 0, SkDy[side]), across = new Vector3(fwd.z, 0, -fwd.x);
                Vector3 slot = hq.pos + fwd * Mathf.Max(6f, depth) + across * (col * 1.9f + (row & 1) * 0.9f);
                Vector3 p = u.transform.position;
                if ((p - slot).sqrMagnitude < 9f || u.Moving && skGo.TryGetValue(u, out Vector3 was) && (was - slot).sqrMagnitude < 4f) continue;
                if (horde.FindNearest(p.x, p.z, Mathf.Min(u.spec.range, 25f) + 4f, false) >= 0) continue;
                skGo[u] = slot;
                OrderMove(u, slot, Mathf.Atan2(fwd.x, fwd.z) * Mathf.Rad2Deg);
            }
            SkTruck();
            SkHelis();
            if (airstrikeReady <= 0 && !airstrikeBusy && supply >= AirstrikePrice + botReserve && horde.count > 80 && CallNeeds(OrderMode.Airstrike, true) == null
                && BotCrowd(out Vector3 at)) OrderStrike(at, Rng.Bot.Value() < 0.5f ? Vector3.forward : Vector3.right);
            if (gunship == null && gunshipReady <= 0 && supply >= GunshipPrice + botReserve && horde.count > 250 && CallNeeds(OrderMode.Gunship, true) == null
                && BotCrowd(out Vector3 gat)) OrderAt(Op.Gunship, gat);
        }

        // One block: the side with the most at its wall in a wave, else the side with the most still to come. True if the
        // block's side changed.
        int skBlockSide = -1;
        bool SkBlockShare()
        {
            int best = -1;
            float bp = 20f;
            if (waveActive) for (int sd = 0; sd < 4; sd++) if (skPress[sd] > bp) { bp = skPress[sd]; best = sd; }
            if (best < 0)
            {
                int most = 0;
                foreach (var p in pushes)
                {
                    int left = waveActive ? p.left : p.count;
                    if (left > most) { most = left; best = SideIndex(p.at - hq.pos); }
                }
            }
            if (best < 0) best = skBlockSide >= 0 ? skBlockSide : 0;
            for (int s = 0; s < 4; s++) skShare[s] = s == best ? 1f : 0f;
            bool moved = best != skBlockSide;
            skBlockSide = best;
            return moved;
        }

        static int Rank(UnitType t)
        {
            switch (t)
            {
                case UnitType.Gunner: return 0;
                case UnitType.Rifle: return 1;
                case UnitType.Assault: case UnitType.Breacher: case UnitType.Flamer: return 2;
                case UnitType.Grenadier: return 3;
                case UnitType.Sniper: return 4;
                default: return 5;
            }
        }

        // Helicopters hover over the thickest crowd within 55 m of the post, out of reach of everything but stones.
        void SkHelis()
        {
            foreach (var u in units)
            {
                if (u.dead || u.type != UnitType.Heli) continue;
                Vector3 to = Thickest(hq.pos, 0f, 55f, out Vector3 at) ? at : hq.pos + new Vector3(0, 0, 8f);
                if (u.Goal(out Vector3 g) && (g - to).sqrMagnitude < 36f) continue;
                if ((u.transform.position - to).sqrMagnitude > 36f) OrderMove(u, to);
            }
        }

        void SkTruck()
        {
            Unit truck = null;
            foreach (var u in units) if (!u.dead && u.type == UnitType.Humvee) { truck = u; break; }
            if (truck == null) return;
            if (skCrate >= dropPoints.Count) skCrate = -1;
            if (skCrate < 0)
            {
                float bd = 1e9f;
                for (int i = 0; i < dropPoints.Count; i++)
                {
                    Vector3 d = dropPoints[i];
                    if (horde.AwakeIn(d.x - 20f, d.z - 20f, d.x + 20f, d.z + 20f) > 3) continue;
                    float dd = (d - truck.transform.position).sqrMagnitude;
                    if (dd < bd) { bd = dd; skCrate = i; }
                }
                if (skCrate >= 0) OrderMove(truck, dropPoints[skCrate]);
                else if ((truck.transform.position - hq.pos).sqrMagnitude > 100f && !truck.Moving) OrderMove(truck, hq.pos + new Vector3(6f, 0, -6f));
                return;
            }
            // The street filled up on the way: come back.
            Vector3 c = dropPoints[skCrate];
            if (horde.AwakeIn(c.x - 14f, c.z - 14f, c.x + 14f, c.z + 14f) > 12) { skCrate = -1; OrderMove(truck, hq.pos + new Vector3(6f, 0, -6f)); }
            else if (!truck.Moving) OrderMove(truck, c);
        }

        // Cards by what they are worth to a wall player; Blood Money never.
        static readonly string[] SkCards =
        {
            "Match Ammunition", "Extended Magazines", "Penetrators", "Heavy Barrels", "Conscription", "Deep Reserves", "Elite Training",
            "Reinforced Sandbags", "Belt Feed", "Supply Line", "Bounty", "Salvage Crews", "Forward Air Controller", "Glass Cannons",
            "Field Dressings", "Ceramic Plates", "High Explosive", "Spotters", "Raufoss Rounds", "Carpet", "Danger Close", "Chain Reaction"
        };

        int SkPick()
        {
            int nests = 0;
            foreach (var st in structures) if (st.type == StructType.Nest && !st.dead) nests++;
            int best = 0, bestRank = int.MaxValue;
            for (int i = 0; i < offers.Count; i++)
            {
                string n = offers[i].name;
                int r = System.Array.IndexOf(SkCards, n);
                if (n == Regroup.name) r = -2;
                else if (r < 0) r = n == "Scrap Money" ? 1000 : 100;
                if (n == "Heavy Barrels" && nests < 2) r = 50;
                if (r < bestRank) { bestRank = r; best = i; }
            }
            return best;
        }
    }
}
