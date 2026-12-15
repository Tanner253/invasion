using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace Horde
{
    // What a city building leaves when it comes down: a pale slab with low debris on it, open ground to build on.
    public class ClearedLot
    {
        public struct Bit { public Vector3 c, size; public Quaternion rot; public int sub, cell; }
        public Building b;
        public RectInt cells;
        public Transform root;
        public MeshFilter slab, debris;
        public readonly List<Bit> bits = new List<Bit>();
    }

    // Clearing land: charges on a city building, a fuse, the collapse, and the cleared lot it leaves. The building's
    // cells open, so it is ground you can build on and a new way through for the horde and for your trucks.
    public partial class Game
    {
        public const float ChargeReach = 30f, ChargeClear = 15f, ChargeFuse = 10f, ChargeEdge = 4f;
        // Shaped charges: the collapse wakes the street round it, not the whole district.
        const float HeardFrom = 45f;

        // The first charge of a run costs nothing, so everyone sees a building come down and learns what it is for.
        public bool freeCharge = true;
        public int didDemolish;
        public readonly List<Building> charged = new List<Building>();
        public readonly List<ClearedLot> lots = new List<ClearedLot>();
        Material lotSlab, lotPale, lotDark, warnMat;

        // 60 and 6 for every 100 square metres it stands on: about 85, 110 and 175 for the three sizes.
        public int DemolishPrice(Building b)
        {
            if (freeCharge) return 0;
            float area = (b.x1 - b.x0 + 1) * (b.y1 - b.y0 + 1) * MapGrid.Cell * MapGrid.Cell;
            return Mathf.RoundToInt(60f + 0.06f * area);
        }

        // The ground the building stands on, in metres.
        public static Rect Footprint(Building b)
        {
            return new Rect(-MapGrid.Half + b.x0 * MapGrid.Cell, -MapGrid.Half + b.y0 * MapGrid.Cell, (b.x1 - b.x0 + 1) * MapGrid.Cell, (b.y1 - b.y0 + 1) * MapGrid.Cell);
        }

        // What the collapse kills: the footprint and 4 m round it.
        public static Rect BlastRect(Building b)
        {
            var r = Footprint(b);
            return Rect.MinMaxRect(r.xMin - ChargeEdge, r.yMin - ChargeEdge, r.xMax + ChargeEdge, r.yMax + ChargeEdge);
        }

        static float Gap(Rect r, Vector3 p)
        {
            float dx = Mathf.Max(0f, Mathf.Max(r.xMin - p.x, p.x - r.xMax)), dz = Mathf.Max(0f, Mathf.Max(r.yMin - p.z, p.z - r.yMax));
            return Mathf.Sqrt(dx * dx + dz * dz);
        }

        static bool Inside(Rect r, Vector3 p) { return p.x >= r.xMin && p.x <= r.xMax && p.z >= r.yMin && p.z <= r.yMax; }

        // Why charges cannot go on it now, or null. Brief is for the button, the rest for the toast.
        public string ChargeProblem(Building b, bool brief = false)
        {
            if (state != GameState.Playing || b == null || b.destroyed) return brief ? L.T("already down") : L.T("It is already down");
            if (b.Charged) return brief ? L.T("charges set") : L.T("Charges are already set");
            if (rescue != null && rescue.house == b) return brief ? L.T("survivors inside") : L.T("Survivors inside: get them out first");
            var foot = Footprint(b);
            bool near = false;
            for (int i = 0; i < units.Count && !near; i++)
                if (!units[i].dead && !units[i].Air && Gap(foot, units[i].transform.position) <= ChargeReach) near = true;
            if (!near) return brief ? L.T("needs a soldier within 30 m") : L.T("Send a soldier within 30 m to set the charges");
            if (horde.AwakeIn(foot.xMin - ChargeClear, foot.yMin - ChargeClear, foot.xMax + ChargeClear, foot.yMax + ChargeClear) > 0)
                return brief ? L.T("machines within 15 m") : L.T("Too many machines close by to set charges: clear 15 m round it");
            if (supply < DemolishPrice(b)) return brief ? L.T("not enough supply") : L.T("Not enough supply");
            return null;
        }

        // Your sandbags, wire and guns inside the red line, which the collapse takes with it. Your buildings are spared.
        public int ChargeLosses(Building b)
        {
            var r = BlastRect(b);
            int n = 0;
            foreach (var s in structures) if (s != hq && s.works == null && !s.dead && Inside(r, s.pos)) n++;
            return n;
        }

        public bool Demolish(Building b)
        {
            string why = ChargeProblem(b);
            if (why != null) { Refuse(why); return false; }
            int price = DemolishPrice(b);
            if (price > 0 && !Spend(price, Sink.Demolish)) return false;
            b.chargeFree = price == 0;
            if (b.chargeFree) freeCharge = false;
            b.chargePaid = price;
            b.fuse = ChargeFuse;
            charged.Add(b);
            didDemolish++;
            ClearOut(b);
            b.warn = Warning(b);
            sfx.Play(sfx.beep, b.center, 0.8f);
            sfx.Ui(sfx.place, 0.6f, 0.8f);
            hud.Toast(b.chargeFree ? L.T("Charges set, the first ones free: 10 s. Keep clear of the red line") : L.T("Charges set: 10 s. Keep clear of the red line"));
            return true;
        }

        // Take the charges off again, for everything paid.
        public void Disarm(Building b)
        {
            if (b == null || !b.Charged) return;
            Earn(b.chargePaid, Source.Refund);
            if (b.chargeFree) freeCharge = true;
            b.fuse = 0;
            charged.Remove(b);
            if (b.warn != null) Destroy(b.warn);
            b.warn = null;
            sfx.Ui(sfx.click, 0.6f, 0.8f);
            hud.Toast(b.chargeFree ? L.T("Charges off: the free charge is kept") : L.F("Charges off: {0} back", b.chargePaid));
        }

        // Everyone in it, or inside the red line, walks out past it. A rally on it moves out past the line too,
        // so men trained during the fuse do not walk into it.
        void ClearOut(Building b)
        {
            var r = BlastRect(b);
            foreach (var u in b.garrison.ToArray()) u.Evict(0f);
            foreach (var u in units)
            {
                if (u.dead || u.Air || u.Sheltered) continue;
                Vector3 p = u.transform.position;
                if (Inside(r, p)) u.MoveTo(PastLine(r, p));
            }
            foreach (var s in structures)
            {
                var w = s.works;
                if (w == null || !w.rallied || w.rallyHouse != b && !Inside(r, w.rally)) continue;
                w.rallyHouse = null;
                w.rally = PastLine(r, w.rally);
                if (s == hq) rally = w.rally;
            }
        }

        // Out over the nearest edge of the line, to open ground.
        Vector3 PastLine(Rect r, Vector3 p)
        {
            float l = p.x - r.xMin, rt = r.xMax - p.x, d = p.z - r.yMin, t = r.yMax - p.z, m = Mathf.Min(Mathf.Min(l, rt), Mathf.Min(d, t));
            Vector3 to = m == l ? new Vector3(r.xMin - 3f, 0, p.z) : m == rt ? new Vector3(r.xMax + 3f, 0, p.z) : m == d ? new Vector3(p.x, 0, r.yMin - 3f) : new Vector3(p.x, 0, r.yMax + 3f);
            int c = grid.NearestOpen(MapGrid.CX(to.x), MapGrid.CY(to.z), 6);
            return c >= 0 ? MapGrid.Center(c) : to;
        }

        // The red line on the ground and a charge with a light at each corner of the building.
        GameObject Warning(Building b)
        {
            if (warnMat == null) warnMat = Mats.Unlit(Palette.Danger, 1.5f);
            var go = new GameObject("Charges " + b.id);
            go.transform.SetParent(world, false);
            var mb = new MeshBuilder();
            DangerLine(mb, BlastRect(b), 0.13f);
            var f = Footprint(b);
            // Set against the outside of each corner, where they can be seen.
            foreach (float x in new[] { f.xMin - 0.1f, f.xMax + 0.1f })
            foreach (float z in new[] { f.yMin - 0.1f, f.yMax + 0.1f })
            {
                mb.Box(new Vector3(x, 0.45f, z), new Vector3(0.6f, 0.9f, 0.6f), 1);
                mb.Box(new Vector3(x, 1.0f, z), new Vector3(0.22f, 0.2f, 0.22f), 0);
            }
            go.AddComponent<MeshFilter>().sharedMesh = mb.Build("Charges");
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterials = new[] { warnMat, Mats.Lit(new Color(0.16f, 0.15f, 0.13f), 0.2f) };
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return go;
        }

        // A dashed line round a box on the ground.
        public static void DangerLine(MeshBuilder mb, Rect r, float y)
        {
            const float dash = 1.4f, gap = 0.6f, t = 0.28f;
            for (float x = r.xMin; x < r.xMax; x += dash + gap)
            {
                float e = Mathf.Min(x + dash, r.xMax), c = (x + e) * 0.5f;
                mb.Box(new Vector3(c, y, r.yMin), new Vector3(e - x, 0.05f, t));
                mb.Box(new Vector3(c, y, r.yMax), new Vector3(e - x, 0.05f, t));
            }
            for (float z = r.yMin; z < r.yMax; z += dash + gap)
            {
                float e = Mathf.Min(z + dash, r.yMax), c = (z + e) * 0.5f;
                mb.Box(new Vector3(r.xMin, y, c), new Vector3(t, 0.05f, e - z));
                mb.Box(new Vector3(r.xMax, y, c), new Vector3(t, 0.05f, e - z));
            }
        }

        // The fuses burn down: a beep each second, twice a second at the end, and the lights at the corners flash.
        void TickCharges(float dt)
        {
            for (int i = charged.Count - 1; i >= 0; i--)
            {
                var b = charged[i];
                float was = b.fuse;
                b.fuse -= dt;
                float step = b.fuse > 3f ? 1f : 0.5f;
                if (Mathf.Floor(was / step) != Mathf.Floor(Mathf.Max(0f, b.fuse) / step))
                {
                    sfx.Play(sfx.beep, b.center, 0.8f, 1f + (ChargeFuse - b.fuse) * 0.04f);
                    var f = Footprint(b);
                    fx.Glow(new Vector3(f.xMin - 0.1f, 1.1f, f.yMin - 0.1f), Palette.Danger, 30f, 10f, 0.15f);
                    fx.Glow(new Vector3(f.xMax + 0.1f, 1.1f, f.yMax + 0.1f), Palette.Danger, 30f, 10f, 0.15f);
                }
                if (b.fuse > 0) continue;
                charged.RemoveAt(i);
                b.fuse = 0;
                b.destroyed = true;
                Collapse(b);
            }
        }

        // A building coming down. The fall is three seconds of the game's clock: the strike on what is underneath
        // at 0.8 s and the lot opening at 3 s happen in the tick (TickFalls). The blocks and the dust are only drawn,
        // every frame, from that same clock (Tumble).
        class Fall { public Building b; public float t; public bool struck, done; public Material wall; }
        readonly List<Fall> falls = new List<Fall>();
        const float FallTime = 3f;

        void TickFalls(float dt)
        {
            for (int i = falls.Count - 1; i >= 0; i--)
            {
                var f = falls[i];
                f.t += dt;
                if (!f.struck && f.t > 0.8f)
                {
                    f.struck = true;
                    Strike(f.b);
                }
                if (f.t < FallTime) continue;
                falls.RemoveAt(i);
                f.done = true;
                Destroy(f.b.go);
                f.b.go = null;
                f.b.rubble = true;
                OpenLot(f.b, f.wall);
            }
        }

        void Collapse(Building b)
        {
            sfx.Play(sfx.collapse, b.center, 1f);
            if (sfx.stone != null) sfx.Play(sfx.stone, b.center, 1f, 0.8f);
            Vector3 c = b.center;
            for (int i = 0; i < 6; i++)
                Blast(c + new Vector3(Rng.Sim.Range(-0.5f, 0.5f) * b.width, 1f, Rng.Sim.Range(-0.5f, 0.5f) * b.depth), 4f, HeardFrom);
            // The shell breaks into floor-sized blocks: lower floors give way first and the rest
            // pancakes down on top of them, throwing dust as each block lands.
            var shell = b.go.GetComponent<MeshRenderer>();
            Material blockMat = shell != null ? shell.sharedMaterials[0] : Mats.Lit(Palette.Rubble, 0.05f);
            foreach (var u in b.garrison.ToArray()) u.Evict(9999f);
            if (b.warn != null) Destroy(b.warn);
            b.warn = null;
            b.go.SetActive(false);
            var f = new Fall { b = b, wall = blockMat };
            falls.Add(f);
            StartCoroutine(Tumble(f, blockMat));
        }

        IEnumerator Tumble(Fall f, Material blockMat)
        {
            var b = f.b;
            Vector3 c = b.center;
            int nx = Mathf.Clamp(Mathf.CeilToInt(b.width / 5f), 2, 6), ny = Mathf.Clamp(Mathf.CeilToInt(b.height / 3.6f), 2, 10), nz = Mathf.Clamp(Mathf.CeilToInt(b.depth / 5f), 2, 6);
            Vector3 size = new Vector3(b.width / nx, b.height / ny, b.depth / nz);
            int total = nx * ny * nz;
            var blocks = new Transform[total];
            var vel = new Vector3[total];
            var spin = new Vector3[total];
            var delay = new float[total];
            var rest = new float[total];
            var landed = new bool[total];
            int n = 0;
            for (int iy = 0; iy < ny; iy++)
            for (int ix = 0; ix < nx; ix++)
            for (int iz = 0; iz < nz; iz++)
            {
                var go = new GameObject("Block");
                go.transform.SetParent(world, false);
                Vector3 local = new Vector3((ix + 0.5f) * size.x - b.width * 0.5f, (iy + 0.5f) * size.y, (iz + 0.5f) * size.z - b.depth * 0.5f);
                go.transform.position = c + local;
                go.transform.localScale = size * 0.98f;
                go.AddComponent<MeshFilter>().sharedMesh = meshCube;
                go.AddComponent<MeshRenderer>().sharedMaterial = blockMat;
                blocks[n] = go.transform;
                Vector3 outward = new Vector3(local.x, 0, local.z).normalized;
                vel[n] = outward * Random.Range(0.3f, 2.2f) * (0.4f + iy / (float)ny);
                spin[n] = Random.insideUnitSphere * Random.Range(10f, 70f);
                delay[n] = iy * 0.07f + Random.Range(0f, 0.22f);
                // They settle low: what is left is a flat lot, not a heap.
                rest[n] = Random.Range(0.2f, 0.9f) * (1f - Mathf.Clamp01(new Vector2(local.x / b.width, local.z / b.depth).magnitude));
                n++;
            }
            float t = 0, dur = FallTime;
            while (!f.done)
            {
                // The fall's clock at this frame's moment: part of a tick behind where the last tick has it. It
                // stands still while the game is paused or held, and so do the blocks.
                float now = Mathf.Min(dur, f.t - (1f - Alpha) * TickDt), dt = now - t;
                if (dt > 0)
                {
                    t = now;
                    for (int k = 0; k < total; k++)
                    {
                        if (landed[k] || t < delay[k]) continue;
                        vel[k].y -= 16f * dt;
                        Transform tr = blocks[k];
                        Vector3 p = tr.position + vel[k] * dt;
                        tr.Rotate(spin[k] * dt, Space.World);
                        float floor = rest[k] + size.y * 0.25f;
                        if (p.y <= floor)
                        {
                            p.y = floor;
                            landed[k] = true;
                            if (Random.value < 0.5f) fx.Dust(p, 2.5f, 2, Random.Range(6f, 12f), Random.Range(2.5f, 4.5f));
                        }
                        tr.position = p;
                    }
                    for (int k = 0; k < 3; k++)
                    {
                        Vector3 edge = new Vector3(Random.Range(-0.6f, 0.6f) * b.width, Random.Range(0f, b.height * Mathf.Clamp01(1f - t / 1.6f)), Random.Range(-0.6f, 0.6f) * b.depth);
                        fx.Dust(c + edge, 2.5f, 1, Mathf.Lerp(5f, 12f, t / dur), Random.Range(2.5f, 4.5f));
                    }
                    if (t < 2.2f) rig.Shake(0.4f, c);
                }
                yield return null;
            }
            for (int k = 0; k < total; k++) Destroy(blocks[k].gameObject);
            for (int i = 0; i < 26; i++)
                fx.Dust(c + new Vector3(Random.Range(-0.7f, 0.7f) * b.width, Random.Range(0f, 4f), Random.Range(-0.7f, 0.7f) * b.depth), 4f, 1, Random.Range(9f, 16f), Random.Range(3f, 6f));
            rig.Shake(1.4f, c);
        }

        // The weight comes down: whatever is inside the red line dies or breaks, except your own buildings.
        void Strike(Building b)
        {
            var r = BlastRect(b);
            int was = horde.src, mark = KillMark;
            horde.src = SrcCharge;
            horde.DamageBox(r.xMin, r.yMin, r.xMax, r.yMax, 9999f);
            horde.src = was;
            Multi(mark, b.center);
            // Your own charges: what they break and whom they catch raises no alarm.
            ownHand = true;
            if (!up.safe)
                foreach (var u in units)
                    if (!u.dead && !u.Air && Inside(r, u.transform.position)) u.Damage(160f);
            foreach (var s in structures.ToArray())
                if (s != hq && s.works == null && !s.dead && Inside(r, s.pos)) DamageStructure(s, 9999f);
            ownHand = false;
            // Whatever was waiting inside is under it now.
            b.infested = 0;
            // Half of what nobody searched for is dug out of the rubble.
            if (!b.searched && b.loot > 0)
            {
                int got = b.loot / 2;
                b.searched = true;
                Earn(got, Source.Loot);
                hud.Toast(L.F("Salvage from the rubble: +{0} supply", got));
            }
        }

        // The cells open: no wall, no building, no door. The horde's routes are worked out again.
        void OpenLot(Building b, Material wall)
        {
            const int N = MapGrid.N;
            for (int y = b.y0; y <= b.y1; y++)
            for (int x = b.x0; x <= b.x1; x++)
            {
                int c = y * N + x;
                if (grid.buildingAt[c] != b.id) continue;
                grid.buildingAt[c] = -1;
                if (grid.solid[c] == MapGrid.Wall) grid.solid[c] = MapGrid.Open;
            }
            if (b.doorCell >= 0 && grid.doorOf[b.doorCell] == b.id) grid.doorOf[b.doorCell] = -1;
            b.doorCell = -1;
            flowTimer = 0;
            hud.MapChanged();
            lots.Add(LotOf(b, wall));
            if (ctrl.house == b) ctrl.Unpick();
        }

        // ---- the cleared lot --------------------------------------------------------------------

        ClearedLot LotOf(Building b, Material wall)
        {
            if (lotSlab == null)
            {
                lotSlab = EnvLibrary.Surface("dirty_concrete", new Color(0.86f, 0.86f, 0.83f), 4f, 0.3f);
                lotPale = EnvLibrary.Surface("concrete_floor_worn_001", new Color(0.86f, 0.84f, 0.8f), 2f, 0.3f);
                lotDark = Mats.Lit(new Color(0.2f, 0.17f, 0.14f), 0.15f);
            }
            var lot = new ClearedLot { b = b, cells = new RectInt(b.x0, b.y0, b.x1 - b.x0 + 1, b.y1 - b.y0 + 1) };
            var go = new GameObject("Cleared lot " + b.id);
            go.transform.SetParent(world, false);
            lot.root = go.transform;
            lot.slab = LotPart(go.transform, "Slab", new[] { lotSlab });
            lot.debris = LotPart(go.transform, "Debris", new[] { wall, lotPale, lotDark });
            lot.debris.GetComponent<MeshRenderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
            var f = Footprint(b);
            var r = Rng.Rubble;
            // The low line of the old foundation round the edge, a piece to a cell.
            for (int x = b.x0; x <= b.x1; x++)
            {
                AddBit(lot, MapGrid.Center(x, b.y0) + new Vector3(0, 0.06f, -0.82f), new Vector3(2f, 0.12f, 0.36f), Quaternion.identity, 1);
                AddBit(lot, MapGrid.Center(x, b.y1) + new Vector3(0, 0.06f, 0.82f), new Vector3(2f, 0.12f, 0.36f), Quaternion.identity, 1);
            }
            for (int y = b.y0; y <= b.y1; y++)
            {
                AddBit(lot, MapGrid.Center(b.x0, y) + new Vector3(-0.82f, 0.06f, 0), new Vector3(0.36f, 0.12f, 2f), Quaternion.identity, 1);
                AddBit(lot, MapGrid.Center(b.x1, y) + new Vector3(0.82f, 0.06f, 0), new Vector3(0.36f, 0.12f, 2f), Quaternion.identity, 1);
            }
            // Low broken pieces, thickest where the walls stood.
            int count = Mathf.Clamp((int)(f.width * f.height / 6f), 24, 300);
            for (int i = 0; i < count; i++)
            {
                float x = r.Range(f.xMin + 0.4f, f.xMax - 0.4f), z = r.Range(f.yMin + 0.4f, f.yMax - 0.4f);
                if (r.Value() < 0.6f)
                {
                    int side = r.Range(0, 4);
                    float into = r.Range(0.3f, 2.2f);
                    if (side == 0) x = f.xMin + into; else if (side == 1) x = f.xMax - into; else if (side == 2) z = f.yMin + into; else z = f.yMax - into;
                }
                int kind = r.Range(0, 100);
                Vector3 size;
                int sub;
                if (kind < 66) { float s = r.Range(0.3f, 1.1f); size = new Vector3(s, r.Range(0.1f, 0.32f), s * r.Range(0.45f, 1f)); sub = 0; }
                else if (kind < 86) { size = new Vector3(r.Range(1.2f, 2.6f), r.Range(0.1f, 0.16f), r.Range(0.8f, 1.8f)); sub = 1; }
                else { size = new Vector3(r.Range(1.2f, 2.8f), 0.12f, 0.18f); sub = 2; }
                var rot = Quaternion.Euler(r.Range(-7f, 7f), r.Range(0f, 360f), r.Range(-7f, 7f));
                AddBit(lot, new Vector3(x, size.y * 0.4f, z), size, rot, sub);
            }
            DrawLot(lot);
            return lot;
        }

        static MeshFilter LotPart(Transform root, string name, Material[] mats)
        {
            var go = new GameObject(name);
            go.transform.SetParent(root, false);
            var mf = go.AddComponent<MeshFilter>();
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterials = mats;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return mf;
        }

        static void AddBit(ClearedLot lot, Vector3 c, Vector3 size, Quaternion rot, int sub)
        {
            int cell = MapGrid.CY(c.z) * MapGrid.N + MapGrid.CX(c.x);
            lot.bits.Add(new ClearedLot.Bit { c = c, size = size, rot = rot, sub = sub, cell = cell });
        }

        // The slab shows wherever none of your buildings stands, so it comes back when one is taken down.
        void DrawLot(ClearedLot lot)
        {
            const int N = MapGrid.N;
            var g = new CityBuilder.GroundMesh(1f);
            for (int y = lot.cells.yMin; y < lot.cells.yMax; y++)
            for (int x = lot.cells.xMin; x < lot.cells.xMax; x++)
            {
                var st = grid.structAt[y * N + x];
                if (st != null && st.works != null) continue;
                float x0 = -MapGrid.Half + x * MapGrid.Cell, z0 = -MapGrid.Half + y * MapGrid.Cell;
                g.Quad(x0, z0, x0 + MapGrid.Cell, z0 + MapGrid.Cell, 0.022f);
            }
            if (lot.slab.sharedMesh != null) Destroy(lot.slab.sharedMesh);
            lot.slab.sharedMesh = g.ToMesh("Slab");
            var mb = new MeshBuilder { metric = true };
            mb.Reserve(3);
            foreach (var bit in lot.bits) mb.Box(bit.c, bit.size, bit.rot, bit.sub);
            if (lot.debris.sharedMesh != null) Destroy(lot.debris.sharedMesh);
            lot.debris.sharedMesh = mb.Build("Debris");
        }

        // A building of yours going up on a lot clears the debris under it for good; one coming down shows the slab again.
        void LotsUnder(Structure st, bool built)
        {
            var w = st.works;
            var box = new RectInt(w.x0, w.y0, w.w, w.h);
            foreach (var lot in lots)
            {
                if (!lot.cells.Overlaps(box)) continue;
                if (built) lot.bits.RemoveAll(bit => grid.structAt[bit.cell] == st);
                DrawLot(lot);
            }
        }
    }
}
