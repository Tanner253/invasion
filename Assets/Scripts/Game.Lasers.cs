using UnityEngine;

namespace Horde
{
    // INVASION: the machines that shoot back (Docs/INVASION.md section 2). Two kinds fire: Zappers
    // (ZombieHorde.Gunner) from GunReach, and Mooners (ZombieHorde.Thrower, SWARMED's spitter) from
    // HeavyReach. A bolt is instant: the target is picked, the line to it is walked across the map grid for cover,
    // and the hit is rolled on the simulation's dice, so a replay sees the same bolts. The beam is drawn only.
    public partial class Game
    {
        // Every number is static so the bench can tune it (-tune lines like Game.gunHit=0.4).
        public static float GunReach = 18f, HeavyReach = 26f, HeavyAir = 38f;
        // Zapper: chance in the open, damage to a man, to a wall in the way or the post, to a nest; seconds between bolts.
        public static float gunHit = 0.45f, gunMan = 3f, gunWall = 6f, gunNest = 10f, gunEvery = 2.4f, gunEveryMore = 1.0f;
        // Mooner: the SWARMED stone's numbers, as a beam.
        public static float heavyHit = 0.75f, heavyMan = 16f, heavyAir = 24f, heavyNest = 40f, heavyWall = 30f;
        // Cover: men on a roof are behind its parapet; a wall in the last coverNear metres before the mark takes the
        // bolt coverBlock of the time; men behind that wall are hit at coverHit of the open rate.
        public static float roofCover = 0.4f, coverBlock = 0.6f, coverHit = 0.4f, coverNear = 6f;
        // How many bolts a tick and how many target searches a tick at most, so 20,000 machines cost the same as 2,000.
        public static int maxBolts = 48, maxLooks = 160;
        // Route-map distance (Game.grid.dist, about 5 a metre) inside which a Zapper bothers to look for a mark.
        public static int gunLook = 200;
        public int boltsTick, looksTick;
        public int boltsFired, boltsHit, boltsCovered;

        // Called by the horde at the start of each of its ticks.
        public void LaserTickStart() { boltsTick = looksTick = 0; }

        public bool CanLook { get { return looksTick < maxLooks && boltsTick < maxBolts; } }

        // The mark for a shooter at (x, z): a man in the open (nearest; men inside a building are out of sight, men on a
        // roof can be shot), else an MG nest, else the Command Post or a forward base. heavy: helicopters too, first.
        bool LaserMark(float x, float z, float reach, bool heavy, out Unit best, out Structure st)
        {
            looksTick++;
            best = null; st = null;
            float bd = reach * reach;
            for (int i = 0; i < units.Count; i++)
            {
                var u = units[i];
                if (u.dead) continue;
                if (u.Air) { if (!heavy) continue; }
                else if (u.Sheltered && !u.OnRoof) continue;
                Vector3 p = u.transform.position;
                float d = (p.x - x) * (p.x - x) + (p.z - z) * (p.z - z);
                if (u.Air) { if (d > HeavyAir * HeavyAir) continue; d *= 0.4f; }
                if (d < bd) { bd = d; best = u; }
            }
            if (best != null) return true;
            bd = float.MaxValue;
            for (int i = 0; i < structures.Count; i++)
            {
                var s = structures[i];
                if (s.dead) continue;
                bool nest = s.type == StructType.Nest, post = s.type == StructType.HQ || s.type == StructType.Fob;
                if (!nest && !post) continue;
                // The post is big: measure to its near side, not its middle.
                float r = post ? reach + 5f : reach;
                float d = (s.pos.x - x) * (s.pos.x - x) + (s.pos.z - z) * (s.pos.z - z);
                if (d > r * r) continue;
                if (nest) d *= 0.5f;
                if (d < bd) { bd = d; st = s; }
            }
            return st != null;
        }

        // Walks the line from the shooter to its mark across the grid. False if a city building, or one of your own
        // buildings, is in the way (no line of sight). cover: the wall (sandbags, barrier) nearest the mark in the last
        // coverNear metres, if any. roof: the mark is on a roof.
        bool LaserLine(Vector3 a, Vector3 b, Structure mark, bool roof, out Structure cover, out Vector3 coverAt)
        {
            cover = null; coverAt = b;
            float dx = b.x - a.x, dz = b.z - a.z, len = Mathf.Sqrt(dx * dx + dz * dz);
            if (len < 0.5f) return true;
            int steps = Mathf.CeilToInt(len / 0.75f);
            int from = MapGrid.CY(a.z) * MapGrid.N + MapGrid.CX(a.x), last = -1, at = MapGrid.CY(b.z) * MapGrid.N + MapGrid.CX(b.x);
            for (int k = 1; k < steps; k++)
            {
                float t = k / (float)steps;
                float x = a.x + dx * t, z = a.z + dz * t;
                int c = MapGrid.CY(z) * MapGrid.N + MapGrid.CX(x);
                if (c == from || c == last) continue;
                if (c == at) return true;
                last = c;
                byte solid = grid.solid[c];
                if (solid == MapGrid.Open) continue;
                var s = grid.structAt[c];
                if (s != null && s == mark) return true;
                // Men on a roof are shot from below, over the edge of their own building: its parapet is roofCover.
                if (solid == MapGrid.Wall) { if (roof && (1f - t) * len < 12f) continue; return false; }
                if (s == null) return false;
                var spec = StructSpec.Of(s.type);
                if (spec.wall && spec.solid)
                {
                    if ((1f - t) * len <= coverNear) { cover = s; coverAt = new Vector3(x, 0.8f, z); }
                    continue;
                }
                // A nest, a mortar pit or a barrel is low: fire passes over it. Your buildings are tall.
                if (s.works != null || s.type == StructType.HQ || s.type == StructType.Fob) return false;
            }
            return true;
        }

        // A Zapper at (x, z), or a Mooner (heavy) whose wind-up is over, fires if it has a mark in reach and a
        // line to it. Returns the bearing it fired on (degrees), or NaN if it did not fire. Uses the simulation's dice.
        public float FireLaser(float x, float z, float y, bool heavy)
        {
            if (boltsTick >= maxBolts) return float.NaN;
            Unit u; Structure st;
            float reach = heavy ? HeavyReach : GunReach;
            if (heavy)
            {
                u = HighTarget(x, z, HeavyAir);
                st = null;
                if (u == null && !LaserMark(x, z, reach, true, out u, out st)) return float.NaN;
            }
            else if (!LaserMark(x, z, reach, false, out u, out st)) return float.NaN;
            Vector3 from = new Vector3(x, y, z);
            Vector3 to = u != null ? u.transform.position + Vector3.up * (u.Air ? 0f : 1.1f) : st.pos + Vector3.up * 1.2f;
            Structure cover = null; Vector3 coverAt = to;
            // Aircraft are above every wall and roof.
            if ((u == null || !u.Air) && !LaserLine(from, to, st, u != null && u.OnRoof, out cover, out coverAt)) return float.NaN;
            boltsTick++;
            boltsFired++;
            float end = Endless(wave);
            Vector3 hitAt = to;
            bool landed = false;
            if (cover != null && Rng.Sim.Value() < coverBlock)
            {
                // The wall takes it.
                DamageStructure(cover, (heavy ? heavyWall : gunWall) * end);
                hitAt = coverAt;
                boltsCovered++;
            }
            else if (u != null)
            {
                float chance = (heavy ? heavyHit : gunHit) * (u.OnRoof ? roofCover : 1f) * (cover != null ? coverHit / (1f - coverBlock) : 1f);
                if (Rng.Sim.Value() < chance)
                {
                    u.Damage((heavy ? (u.Air ? heavyAir : heavyMan) : gunMan) * end);
                    landed = true;
                    boltsHit++;
                    if (!heavy) hud.Tip("lasers", L.T("Zappers stop at 18 m and fire lasers. Men behind sandbags or on a roof are hit far less, and men inside a building cannot be hit."));
                }
            }
            else
            {
                float chance = heavy ? heavyHit : gunHit + 0.35f;
                if (Rng.Sim.Value() < chance)
                {
                    bool nest = st.type == StructType.Nest;
                    DamageStructure(st, (heavy ? (nest ? heavyNest : heavyWall) : nest ? gunNest : gunWall) * end);
                    landed = true;
                    boltsHit++;
                }
            }
            // Drawn and sounded only (Unity's own dice): a miss goes a little past or beside the mark.
            if (!landed && hitAt == to)
            {
                Vector3 side = Vector3.Cross(Vector3.up, (to - from).normalized);
                hitAt = to + side * Random.Range(-1.6f, 1.6f) + (to - from).normalized * Random.Range(0.5f, 3f);
                hitAt.y = Random.Range(0.05f, 0.6f);
            }
            fx.Beam(from, hitAt, heavy, landed);
            sfx.Laser(from, heavy);
            return Mathf.Atan2(to.x - x, to.z - z) * Mathf.Rad2Deg;
        }

        // Is there a mark for a shooter here (and where)? For the Mooner's wind-up, and whether a shooter that just
        // fired stands and fires again rather than walking on.
        public bool LaserMarkNear(float x, float z, bool heavy, out Vector3 at)
        {
            at = Vector3.zero;
            Unit u; Structure st;
            if (heavy)
            {
                u = HighTarget(x, z, HeavyAir);
                if (u != null) { at = u.transform.position; return true; }
            }
            if (!LaserMark(x, z, (heavy ? HeavyReach : GunReach) + 2f, heavy, out u, out st)) return false;
            at = u != null ? u.transform.position : st.pos;
            return true;
        }

        void HashLasers(ref Fnv f)
        {
            f.Add(boltsFired); f.Add(boltsHit); f.Add(boltsCovered);
        }
    }
}
