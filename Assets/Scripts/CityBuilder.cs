using System.Collections.Generic;
using UnityEngine;

namespace Horde
{
    public class Building
    {
        public int id, x0, y0, x1, y1;
        public float height;
        public GameObject go;
        public bool destroyed, secured, rubble;
        // What a search turns up, how far it has got, and what is waiting inside.
        public int loot, infested;
        public bool searched, cache;
        public float search, roofT;
        public const int MaxGarrison = 10;
        public const float DoorHp = 1400f;
        public readonly List<Unit> garrison = new List<Unit>();
        public float door = DoorHp;
        public int doorCell = -1;
        public Structure fob;
        // Charges set: seconds until it comes down, what was paid, and the red line round it while it burns.
        public float fuse;
        public int chargePaid;
        public bool chargeFree;
        public GameObject warn;
        public bool Charged { get { return fuse > 0 && !destroyed; } }
        public Vector3 center;
        public float width, depth;
        public float Radius { get { return Mathf.Sqrt(width * width + depth * depth) * 0.5f; } }
    }

    public enum StructType { Sandbag, Wire, HQ, Nest, Fob, Barrier, Barrel, Mortar, Depot, Barracks, Armory, Comms, Motor, Helipad }

    public class Structure
    {
        // Its number in the run, in the order things are built: see Unit.id.
        public int id;
        public StructType type;
        public float hp, maxHp, cooldown, yaw;
        public int level = 1, x, y;
        public readonly List<int> cells = new List<int>();
        public GameObject go;
        public bool dead;
        public Vector3 pos;
        // Set for a building that trains or holds your force (and the command post): its footprint, building work and queue.
        public Works works;
    }

    public class CityInfo
    {
        public readonly List<Building> buildings = new List<Building>();
        public readonly List<int> spawnNorth = new List<int>(), spawnEast = new List<int>(), spawnWest = new List<int>();
        public readonly List<Vector3> lamps = new List<Vector3>();
        // Trees, bins, lamps and other loose things that a building put down on top of them clears away.
        public readonly List<GameObject> loose = new List<GameObject>();
        public int hqX = 90, hqY = 30;
    }

    // Lays out the district: a road grid, blocks of buildings split by alleys, two open parks in
    // the south where the cordon is held, parked cars, street lamps, and one painted ground texture.
    public static partial class CityBuilder
    {
        static readonly int[][] Blocks = MakeBlocks();

        // Roads every 30 cells; full blocks between them and half-depth blocks along the map edge.
        static int[][] MakeBlocks()
        {
            var list = new List<int[]> { new[] { 0, 11 } };
            for (int s = 18; s + 23 < MapGrid.N - 12; s += 30) list.Add(new[] { s, s + 23 });
            list.Add(new[] { MapGrid.N - 12, MapGrid.N - 1 });
            return list.ToArray();
        }

        static Texture2D[] photoFacades;
        static readonly Color[] FacadeTints = { Color.white, new Color(0.84f, 0.84f, 0.86f), new Color(1f, 0.95f, 0.9f), new Color(0.9f, 0.93f, 0.97f) };

        public static int RoadLocal(int c) { return ((c - 12) % 30 + 30) % 30; }
        public static bool IsRoad(int c) { return RoadLocal(c) < 6; }

        static bool IsPark(int bx, int by) { return by == 1 && (bx == 3 || bx == 4); }

        public static CityInfo Build(MapGrid grid, Transform root, System.Random rnd)
        {
            var info = new CityInfo();
            looseSink = info.loose;
            // Districts and the dressing streams (CityDress.cs): their own seeds, never Rng.City.
            BeginDress();
            const int N = MapGrid.N;

            for (int y = 0; y < N; y++)
            for (int x = 0; x < N; x++)
                grid.ground[y * N + x] = (IsRoad(x) || IsRoad(y)) ? MapGrid.Road : MapGrid.Lot;

            Texture2D glowA, glowB;
            var facA = TexGen.Facade(11, true, out glowA);
            var facB = TexGen.Facade(23, false, out glowB);
            Texture roofTex = Resources.Load<Texture2D>("Tex/roof");
            var roofMat = roofTex ? Mats.Lit(new Color(0.8f, 0.8f, 0.82f), 0.05f, roofTex) : Mats.Lit(Palette.Roof, 0.05f, TexGen.Roof(5));
            var propMat = Mats.Lit(Palette.RoofProp, 0.2f);

            for (int by = 0; by < Blocks.Length; by++)
            for (int bx = 0; bx < Blocks.Length; bx++)
            {
                int x0 = Blocks[bx][0], x1 = Blocks[bx][1], y0 = Blocks[by][0], y1 = Blocks[by][1];
                if (IsPark(bx, by))
                {
                    for (int y = y0; y <= y1; y++)
                    for (int x = x0; x <= x1; x++)
                        grid.ground[y * N + x] = MapGrid.Park;
                    continue;
                }
                bool edgeX = x1 - x0 < 20, edgeY = y1 - y0 < 20;
                for (int y = y0; y <= y1; y++)
                for (int x = x0; x <= x1; x++)
                {
                    bool ring = (x == x0 && x0 > 0) || (x == x1 && x1 < N - 1) || (y == y0 && y0 > 0) || (y == y1 && y1 < N - 1);
                    if (ring) grid.ground[y * N + x] = MapGrid.Walk;
                }
                int ix0 = x0 > 0 ? x0 + 1 : x0, ix1 = x1 < N - 1 ? x1 - 1 : x1;
                int iy0 = y0 > 0 ? y0 + 1 : y0, iy1 = y1 < N - 1 ? y1 - 1 : y1;
                var sx = Split(ix0, ix1, rnd);
                var sy = Split(iy0, iy1, rnd);
                foreach (var a in sx)
                foreach (var b in sy)
                {
                    if (rnd.NextDouble() < 0.06 && !edgeX && !edgeY) continue;
                    float north = (b[0] + b[1]) * 0.5f / N;
                    float h = Mathf.Lerp(8f, 30f, north) * (0.6f + (float)rnd.NextDouble() * 0.9f);
                    if (edgeX || edgeY) h *= 0.75f;
                    if (by == 0 || (by == 1 && Mathf.Abs(bx - 3.5f) < 2)) h = Mathf.Min(h, 13f);
                    h = Mathf.Max(6.4f, Mathf.Round(h / 3.2f) * 3.2f);
                    AddBuilding(grid, info, root, a[0], b[0], a[1], b[1], h, rnd, facA, glowA, facB, glowB, roofMat, propMat);
                }
            }

            // Spawn gates: where roads meet the north, east and west edges.
            for (int c = 0; c < N; c++)
            {
                if (!IsRoad(c)) continue;
                info.spawnNorth.Add((N - 2) * N + c);
                if (c >= N / 3)
                {
                    info.spawnEast.Add(c * N + N - 2);
                    info.spawnWest.Add(c * N + 1);
                }
            }

            PlaceCars(grid, root, rnd);
            PlaceLamps(grid, info, root, rnd);
            PlaceTrees(grid, info, root, rnd);
            PlaceProps(grid, info, root, rnd);
            BuildGround(grid, info, root);
            DressCity(grid, info, root, facA, facB, roofMat);
            return info;
        }

        class Style
        {
            public string wall, trim, ground;
            public Color wallTint, trimTint, groundTint, frame;
            public float wallTile, winW, winH, sill;
            // Styles added for the districts fit their wall tint to a colour (CityDress.Fit) instead of naming one.
            public bool fit;
            public Color wallTarget;

            // The one draw from the city stream (the awning cloth) stays exactly where it was; the district only
            // changes colours.
            public Material[] Materials(float shade, System.Random rnd, Look look, string roofSurface, Color roofColour)
            {
                Color[] cloth = { new Color(0.40f, 0.17f, 0.14f), new Color(0.19f, 0.27f, 0.21f), new Color(0.21f, 0.25f, 0.32f), new Color(0.46f, 0.38f, 0.23f) };
                var m = new Material[FacadeBuilder.Subs];
                Color wt = fit ? Fit(wall, wallTarget) : wallTint;
                if (look != null) wt = new Color(wt.r * look.tint.r, wt.g * look.tint.g, wt.b * look.tint.b);
                m[FacadeBuilder.Wall] = Surf(wall, Quant(wt * shade), wallTile);
                // Suggest warm light on exposed trim and cool sky fill at street level.
                m[FacadeBuilder.Trim] = EnvLibrary.Surface(trim, trimTint * shade * new Color(1.05f, 1.025f, 0.99f), 2.5f);
                m[FacadeBuilder.Glass] = Mats.Lit(new Color(0.05f, 0.075f, 0.10f), 0.86f);
                m[FacadeBuilder.Frame] = Mats.Lit(frame, 0.3f);
                m[FacadeBuilder.Roof] = look != null
                    ? Surf(roofSurface, Fit(roofSurface, roofColour), 5f)
                    : EnvLibrary.Surface("hangar_concrete_floor", new Color(1.5f, 1.5f, 1.52f) * (0.4f + shade * 0.6f), 5f);
                m[FacadeBuilder.Base] = EnvLibrary.Surface(ground, groundTint * shade * new Color(0.86f, 0.9f, 0.96f), 3f);
                m[FacadeBuilder.Board] = EnvLibrary.Surface("weathered_planks", new Color(0.8f, 0.74f, 0.66f), 1.6f);
                // Striped canvas, faded: the colour and a dirty cream in quarter-metre bands across the bay.
                int ci = rnd.Next(cloth.Length);
                m[FacadeBuilder.Cloth] = Mats.Lit(Color.white, 0.08f, Canvas(ci, cloth[ci]));
                return m;
            }
        }

        static readonly Texture2D[] canvas = new Texture2D[4];

        // A strip of canvas stripes for an awning (UVs are in metres along the bay): four bands to the metre.
        static Texture2D Canvas(int i, Color c)
        {
            if (canvas[i] != null) return canvas[i];
            var t = new Texture2D(32, 4, TextureFormat.RGBA32, true) { wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Bilinear, name = "Canvas" + i };
            Color cream = new Color(0.62f, 0.58f, 0.50f);
            for (int x = 0; x < 32; x++)
            for (int y = 0; y < 4; y++)
                t.SetPixel(x, y, (x / 8) % 2 == 0 ? c : Color.Lerp(cream, c, 0.15f));
            t.Apply(true, true);
            return canvas[i] = t;
        }

        static readonly Style[] Styles =
        {
            new Style { wall = "red_brick_03", wallTint = new Color(0.86f, 0.84f, 0.84f), wallTile = 2f, trim = "concrete_floor_worn_001", trimTint = new Color(1.09f, 1.06f, 0.99f), ground = "dirty_concrete", groundTint = new Color(0.62f, 0.58f, 0.54f), frame = new Color(0.07f, 0.07f, 0.07f), winW = 1.35f, winH = 1.75f, sill = 0.85f },
            new Style { wall = "beige_wall_001", wallTint = new Color(0.72f, 0.72f, 0.72f), wallTile = 3f, trim = "concrete_floor_worn_001", trimTint = new Color(0.92f, 0.89f, 0.83f), ground = "red_brick_03", groundTint = new Color(0.7f, 0.62f, 0.58f), frame = new Color(0.36f, 0.34f, 0.3f), winW = 1.2f, winH = 1.6f, sill = 0.9f },
            new Style { wall = "concrete_panels", wallTint = new Color(0.70f, 0.73f, 0.76f), wallTile = 4f, trim = "concrete_floor_worn_001", trimTint = new Color(0.83f, 0.80f, 0.77f), ground = "dirty_concrete", groundTint = new Color(0.6f, 0.58f, 0.56f), frame = new Color(0.1f, 0.1f, 0.11f), winW = 2.2f, winH = 1.5f, sill = 0.95f },
            new Style { wall = "grey_plaster_02", wallTint = new Color(0.70f, 0.71f, 0.73f), wallTile = 3f, trim = "concrete_floor_worn_001", trimTint = new Color(1.13f, 1.09f, 1.03f), ground = "concrete_panels", groundTint = new Color(0.62f, 0.58f, 0.55f), frame = new Color(0.12f, 0.1f, 0.09f), winW = 1.3f, winH = 1.8f, sill = 0.8f },
            new Style { wall = "white_bricks", wallTint = new Color(0.70f, 0.72f, 0.74f), wallTile = 2.2f, trim = "concrete_floor_worn_001", trimTint = new Color(1.03f, 1.00f, 0.94f), ground = "dirty_concrete", groundTint = new Color(0.55f, 0.52f, 0.5f), frame = new Color(0.08f, 0.1f, 0.09f), winW = 1.4f, winH = 1.7f, sill = 0.85f },
            new Style { wall = "damaged_plaster", wallTint = new Color(0.66f, 0.68f, 0.70f), wallTile = 3f, trim = "concrete_floor_worn_001", trimTint = new Color(0.80f, 0.78f, 0.74f), ground = "damaged_plaster", groundTint = new Color(0.55f, 0.52f, 0.48f), frame = new Color(0.2f, 0.18f, 0.15f), winW = 1.25f, winH = 1.6f, sill = 0.9f }
        };

        static MeshRenderer AddShell(GameObject go, Mesh mesh, Material[] mats)
        {
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterials = mats;
            return r;
        }

        static List<GameObject> looseSink;

        static GameObject Put(string model, Transform root, Vector3 pos, float yaw, float scale = 1f)
        {
            var pf = EnvLibrary.Model(model);
            if (pf == null) return null;
            var go = Object.Instantiate(pf, root);
            go.transform.position = pos;
            go.transform.rotation = Quaternion.Euler(0, yaw, 0);
            go.transform.localScale = Vector3.one * scale;
            if (looseSink != null) looseSink.Add(go);
            return go;
        }

        // Rubbish, bins, boxes and barriers along the pavements and in the alleys.
        static void PlaceProps(MapGrid grid, CityInfo info, Transform root, System.Random rnd)
        {
            const int N = MapGrid.N;
            System.Func<float, float, float> R = (lo, hi) => lo + (float)rnd.NextDouble() * (hi - lo);
            for (int y = 2; y < N - 2; y++)
            for (int x = 2; x < N - 2; x++)
            {
                int c = y * N + x;
                if (grid.solid[c] != MapGrid.Open) continue;
                bool walk = grid.ground[c] == MapGrid.Walk, lot = grid.ground[c] == MapGrid.Lot;
                if (!walk && !lot) continue;
                int wx = grid.buildingAt[c + 1] >= 0 ? 1 : grid.buildingAt[c - 1] >= 0 ? -1 : 0;
                int wy = grid.buildingAt[c + N] >= 0 ? 1 : grid.buildingAt[c - N] >= 0 ? -1 : 0;
                if (wx == 0 && wy == 0) continue;
                if (rnd.NextDouble() > (lot ? 0.16 : 0.075)) continue;
                // Against the wall, facing out.
                Vector3 p = MapGrid.Center(x, y) + new Vector3(wx, 0, wx != 0 ? 0 : wy) * 0.62f;
                Vector3 along = wx != 0 ? Vector3.forward : Vector3.right;
                float yaw = wx != 0 ? (wx > 0 ? 270 : 90) : (wy > 0 ? 180 : 0);
                int k = rnd.Next(100);
                if (k < 30)
                {
                    int bags = 1 + rnd.Next(4);
                    for (int i = 0; i < bags; i++) Put("trashbag", root, p + along * R(-0.9f, 0.9f) + new Vector3(R(-0.2f, 0.2f), 0, R(-0.2f, 0.2f)), R(0, 360), R(0.9f, 1.3f));
                }
                else if (k < 46) Put("metal_trash_can", root, p, R(0, 360), 1f);
                else if (k < 62)
                {
                    for (int i = 0, m = 1 + rnd.Next(3); i < m; i++) Put("cardboard_box_01", root, p + along * R(-0.8f, 0.8f), R(0, 360), R(1.1f, 1.6f));
                }
                else if (k < 74) Put("utility_box_01", root, p, yaw, 1.15f);
                else if (k < 84) Put(rnd.Next(2) == 0 ? "barrel_01" : "barrel_03", root, p, R(0, 360));
                else if (k < 90) Put("old_tyre", root, p, R(0, 360));
                else if (k < 94) Put("breaker_box", root, p, yaw);
                else if (lot) Put("junk_heap", root, p, R(0, 360), 0.7f);
                else Put("dry_branches_medium_01", root, p, R(0, 360));
            }
            // Old roadblocks: staggered concrete barriers the crowd has to flow around.
            for (int i = 0; i < 26; i++)
            {
                bool vertical = rnd.Next(2) == 0;
                int road = 12 + rnd.Next(7) * 30, along = 20 + rnd.Next(N - 40);
                if (IsRoad(along)) continue;
                if (!vertical ? (road < 46 && along > 74 && along < 136) : (along < 60 && road > 60 && road < 140)) continue;
                for (int k = 0; k < 2; k++)
                {
                    int lane = road + 1 + rnd.Next(4), at = along + k * 2;
                    int x = vertical ? lane : at, y = vertical ? at : lane;
                    if (x < 1 || y < 1 || x >= N - 1 || y >= N - 1 || grid.solid[y * N + x] != MapGrid.Open) continue;
                    grid.solid[y * N + x] = MapGrid.Wall;
                    Put("concrete_road_barrier", root, MapGrid.Center(x, y), (vertical ? 0 : 90) + R(-14f, 14f), 1.25f);
                }
            }
        }

        static List<int[]> Split(int a, int b, System.Random rnd)
        {
            var list = new List<int[]>();
            int len = b - a + 1;
            if (len >= 20 && rnd.NextDouble() < 0.78)
            {
                int first = (len - 2) / 2;
                list.Add(new[] { a, a + first - 1 });
                list.Add(new[] { a + first + 2, b });
            }
            else list.Add(new[] { a, b });
            return list;
        }

        static void AddBuilding(MapGrid grid, CityInfo info, Transform root, int x0, int y0, int x1, int y1, float h, System.Random rnd,
            Texture2D facA, Texture2D glowA, Texture2D facB, Texture2D glowB, Material roofMat, Material propMat)
        {
            const int N = MapGrid.N;
            var b = new Building { id = info.buildings.Count, x0 = x0, y0 = y0, x1 = x1, y1 = y1, height = h };
            b.width = (x1 - x0 + 1) * MapGrid.Cell - 0.5f;
            b.depth = (y1 - y0 + 1) * MapGrid.Cell - 0.5f;
            b.center = (MapGrid.Center(x0, y0) + MapGrid.Center(x1, y1)) * 0.5f;
            for (int y = y0; y <= y1; y++)
            for (int x = x0; x <= x1; x++)
            {
                grid.solid[y * N + x] = MapGrid.Wall;
                grid.buildingAt[y * N + x] = b.id;
            }
            b.go = new GameObject("Building " + b.id);
            b.go.transform.SetParent(root, false);
            b.go.transform.position = b.center;
            var st = Styles[rnd.Next(Styles.Length)];
            // The district may repaint it and change its windows, from its own stream.
            var look = LookAt((x0 + x1) / 2, (y0 + y1) / 2);
            st = Restyle(st, look, out float winW, out float winH, out float sill);
            RoofPick(look, out string roofSurface, out Color roofColour);
            var spec = new FacadeBuilder.Spec
            {
                width = b.width, depth = b.depth, height = h, storey = 3.2f,
                winW = winW, winH = winH, sill = sill, seed = b.id + 17,
                shops = new[] { rnd.NextDouble() < 0.55, rnd.NextDouble() < 0.45, rnd.NextDouble() < 0.55, rnd.NextDouble() < 0.45 }
            };
            float shade = 0.86f + (float)rnd.NextDouble() * 0.2f;
            var mats = st.Materials(Mathf.Round(shade * 20f) / 20f, rnd, look, roofSurface, roofColour);
            var mr = AddShell(b.go, FacadeBuilder.Build(spec, false)[0], mats);
            var farGo = new GameObject("Far");
            farGo.transform.SetParent(b.go.transform, false);
            var fr = AddShell(farGo, FacadeBuilder.Build(spec, true)[0], mats);
            // The plain version throws the shadow whichever one is on screen.
            mr.shadowCastingMode = fr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            var shGo = new GameObject("Shadow");
            shGo.transform.SetParent(b.go.transform, false);
            AddShell(shGo, farGo.GetComponent<MeshFilter>().sharedMesh, mats).shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.ShadowsOnly;
            MeshRenderer roof = null;
            try { roof = RoofDress(b, look, b.go.transform); }
            catch (System.Exception e) { Debug.LogException(e); }
            var group = b.go.AddComponent<LODGroup>();
            group.SetLODs(roof != null
                ? new[] { new LOD(0.2f, new Renderer[] { mr, roof }), new LOD(0.004f, new Renderer[] { fr, roof }) }
                : new[] { new LOD(0.2f, new Renderer[] { mr }), new LOD(0.004f, new Renderer[] { fr }) });
            group.RecalculateBounds();
            info.buildings.Add(b);
        }

        public static GameObject BuildRubble(Building b, Transform root, System.Random rnd)
        {
            var mb = new MeshBuilder();
            int count = Mathf.Clamp((int)(b.width * b.depth / 3.5f), 30, 160);
            for (int i = 0; i < count; i++)
            {
                float s = 0.7f + (float)rnd.NextDouble() * 2.1f;
                float px = ((float)rnd.NextDouble() - 0.5f) * (b.width + 3f), pz = ((float)rnd.NextDouble() - 0.5f) * (b.depth + 3f);
                float edge = Mathf.Max(Mathf.Abs(px) / (b.width * 0.5f + 1.5f), Mathf.Abs(pz) / (b.depth * 0.5f + 1.5f));
                float y = (1f - edge) * 2.4f * (float)rnd.NextDouble();
                mb.Box(new Vector3(px, y, pz), new Vector3(s, s * (0.3f + (float)rnd.NextDouble() * 0.5f), s * (0.5f + (float)rnd.NextDouble() * 0.7f)),
                    Quaternion.Euler((float)rnd.NextDouble() * 40 - 20, (float)rnd.NextDouble() * 360, (float)rnd.NextDouble() * 40 - 20));
            }
            var go = new GameObject("Rubble " + b.id);
            go.transform.SetParent(root, false);
            go.transform.position = b.center;
            go.AddComponent<MeshFilter>().sharedMesh = mb.Build("Rubble");
            go.AddComponent<MeshRenderer>().sharedMaterial = Mats.Lit(Palette.Rubble, 0.05f);
            return go;
        }

        static void PlaceCars(MapGrid grid, Transform root, System.Random rnd)
        {
            const int N = MapGrid.N;
            var carMesh = MeshGen.Vehicle(1.8f, 4.3f, 1.45f, false);
            var dark = Mats.Lit(Palette.CarDark, 0.5f);
            var paints = new[] { Mats.Lit(Palette.CarDark, 0.55f), Mats.Lit(Palette.CarPale, 0.5f), Mats.Lit(Palette.Metal, 0.5f), Mats.Lit(Palette.Facade[3], 0.5f) };
            var carPrefabs = new List<GameObject>();
            foreach (string n in new[] { "Prefabs/Sedan", "Prefabs/Van" })
            {
                var pf = Resources.Load<GameObject>(n);
                if (pf != null) carPrefabs.Add(pf);
            }
            // Paints for the parked cars (CityDress.cs), made once a session; no dice.
            try { CarPaints(carPrefabs); }
            catch (System.Exception e) { Debug.LogException(e); }
            var placed = new List<GameObject>();
            for (int i = 0; i < 420; i++)
            {
                bool vertical = rnd.NextDouble() < 0.5;
                int lane = 12 + rnd.Next(7) * 30 + (rnd.NextDouble() < 0.5 ? 0 : 5);
                int along = 2 + rnd.Next(N - 5);
                int x = vertical ? lane : along, y = vertical ? along : lane;
                int x2 = vertical ? x : x + 1, y2 = vertical ? y + 1 : y;
                if (IsRoad(vertical ? y : x) || IsRoad(vertical ? y2 : x2)) continue;
                if (IsRoad(vertical ? y - 2 : x - 2) || IsRoad(vertical ? y2 + 2 : x2 + 2)) continue;
                if (grid.solid[y * N + x] != 0 || grid.solid[y2 * N + x2] != 0) continue;
                // Keep the approaches to the cordon clear.
                if (y < 46 && x > 74 && x < 136) continue;
                grid.solid[y * N + x] = MapGrid.Wall;
                grid.solid[y2 * N + x2] = MapGrid.Wall;
                int pick = rnd.Next(100);
                string model = pick < 14 ? "covered_car" : pick < 24 ? "uaz_469" : pick < 32 ? "police_car" : pick < 37 ? "zil_wreck" : null;
                // The dice are rolled the same way whichever models this build carries (two rolls for a wreck, three
                // for a parked car), so the streets placed after this one, and the sleepers and loot drawn after the
                // streets, never depend on which art is there.
                int which = 0;
                float carYaw;
                if (model != null)
                {
                    carYaw = (vertical ? 0 : 90) + (float)rnd.NextDouble() * 10 - 5 + (rnd.Next(2) * 180);
                    if (EnvLibrary.Model(model) != null)
                    {
                        placed.Add(Put(model, root, (MapGrid.Center(x, y) + MapGrid.Center(x2, y2)) * 0.5f, carYaw + (model == "zil_wreck" ? 90 : 0), model == "police_car" ? 0.9f : 1f));
                        continue;
                    }
                }
                else
                {
                    which = rnd.Next(2);
                    carYaw = (vertical ? 0 : 90) + (float)rnd.NextDouble() * 10 - 5 + (rnd.NextDouble() < 0.5 ? 180 : 0);
                }
                var carPrefab = carPrefabs.Count > 0 ? carPrefabs[which % carPrefabs.Count] : null;
                var go = carPrefab != null ? Object.Instantiate(carPrefab, root) : new GameObject("Car");
                go.transform.SetParent(root, false);
                go.transform.position = (MapGrid.Center(x, y) + MapGrid.Center(x2, y2)) * 0.5f;
                go.transform.rotation = Quaternion.Euler(0, carYaw, 0);
                if (carPrefab == null)
                {
                    go.AddComponent<MeshFilter>().sharedMesh = carMesh;
                    go.AddComponent<MeshRenderer>().sharedMaterials = new[] { paints[(x * 7 + y * 13) % paints.Length], dark };
                }
                else DressCar(go, which % carPrefabs.Count, carYaw);
                placed.Add(go);
            }
            Unoverlap(placed);
        }

        // Drawn only: two cars parked nose to tail (their cells side by side) can be longer together than their four
        // cells, and the models ran into each other. Each such pair is shortened a little along its length (to 0.8 at
        // most), about its own place, so there is a gap; nothing moves off its cells and no dice are read.
        static void Unoverlap(List<GameObject> cars)
        {
            var list = new List<(Transform t, bool vert, float lane, float along, float half)>();
            foreach (var go in cars)
            {
                if (go == null) continue;
                var rs = go.GetComponentsInChildren<Renderer>();
                if (rs.Length == 0) continue;
                Bounds b = rs[0].bounds;
                for (int i = 1; i < rs.Length; i++) b.Encapsulate(rs[i].bounds);
                bool vert = b.size.z > b.size.x;
                list.Add((go.transform, vert, vert ? b.center.x : b.center.z, vert ? b.center.z : b.center.x, (vert ? b.size.z : b.size.x) * 0.5f));
            }
            // (Lanes are ten metres apart: a lane's key is its centre to the nearest five.)
            list.Sort((p, q) =>
            {
                if (p.vert != q.vert) return p.vert.CompareTo(q.vert);
                int lp = Mathf.RoundToInt(p.lane / 5f), lq = Mathf.RoundToInt(q.lane / 5f);
                return lp != lq ? lp.CompareTo(lq) : p.along.CompareTo(q.along);
            });
            var k = new float[list.Count];
            for (int i = 0; i < k.Length; i++) k[i] = 1f;
            for (int i = 0; i + 1 < list.Count; i++)
            {
                var a = list[i];
                var c = list[i + 1];
                if (a.vert != c.vert || Mathf.RoundToInt(a.lane / 5f) != Mathf.RoundToInt(c.lane / 5f)) continue;
                float ha = a.half * k[i], hc = c.half * k[i + 1];
                float gap = (c.along - hc) - (a.along + ha);
                if (gap >= 0.25f) continue;
                float need = 0.25f - gap;
                k[i] = Mathf.Max(0.8f, (ha - need * 0.5f) / a.half);
                k[i + 1] = Mathf.Max(0.8f, (hc - need * 0.5f) / c.half);
            }
            for (int i = 0; i < list.Count; i++)
            {
                if (k[i] >= 0.999f) continue;
                // Along its length, whichever way it is turned (its own z for a car; a wreck model is turned a quarter).
                var t = list[i].t;
                Vector3 len = t.InverseTransformDirection(list[i].vert ? Vector3.forward : Vector3.right);
                Vector3 s = t.localScale;
                float ax = Mathf.Abs(len.x), ay = Mathf.Abs(len.y), az = Mathf.Abs(len.z);
                if (az >= ax && az >= ay) s.z *= k[i]; else if (ax >= ay) s.x *= k[i]; else s.y *= k[i];
                t.localScale = s;
            }
        }

        static void PlaceLamps(MapGrid grid, CityInfo info, Transform root, System.Random rnd)
        {
            var mb = new MeshBuilder();
            mb.Box(new Vector3(0, 3.2f, 0), new Vector3(0.16f, 6.4f, 0.16f));
            mb.Box(new Vector3(0.7f, 6.35f, 0), new Vector3(1.5f, 0.1f, 0.1f));
            var pole = mb.Build("Lamp");
            var head = MeshGen.Cube();
            var poleMat = Mats.Lit(Palette.Metal, 0.3f);
            var on = Mats.Emissive(Palette.WindowLit, Palette.WindowLit, 5f);
            var off = Mats.Lit(Palette.WindowDark, 0.4f);
            // One lamp on each corner of every block, facing its intersection.
            for (int by = 1; by < Blocks.Length - 1; by++)
            for (int bx = 1; bx < Blocks.Length - 1; bx++)
            {
                for (int corner = 0; corner < 4; corner++)
                {
                    if (rnd.NextDouble() < 0.35) continue;
                    int cx = corner % 2 == 0 ? Blocks[bx][0] : Blocks[bx][1];
                    int cy = corner < 2 ? Blocks[by][0] : Blocks[by][1];
                    Vector3 p = MapGrid.Center(cx, cy);
                    bool lit = false; // daylight: lamps are off
                    if (Put("street_lamp_01", root, p, corner * 90f, 1.45f) != null) continue;
                    var go = new GameObject("Lamp");
                    go.transform.SetParent(root, false);
                    go.transform.position = p;
                    float yaw = corner == 0 ? 225 : corner == 1 ? 315 : corner == 2 ? 135 : 45;
                    go.transform.rotation = Quaternion.Euler(0, -yaw, 0);
                    go.AddComponent<MeshFilter>().sharedMesh = pole;
                    go.AddComponent<MeshRenderer>().sharedMaterial = poleMat;
                    var h = new GameObject("Head");
                    h.transform.SetParent(go.transform, false);
                    h.transform.localPosition = new Vector3(1.35f, 6.25f, 0);
                    h.transform.localScale = new Vector3(0.55f, 0.14f, 0.3f);
                    h.AddComponent<MeshFilter>().sharedMesh = head;
                    var hr = h.AddComponent<MeshRenderer>();
                    hr.sharedMaterial = lit ? on : off;
                    hr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                    if (lit) info.lamps.Add(h.transform.position);
                }
            }
        }

        static void PlaceTrees(MapGrid grid, CityInfo info, Transform root, System.Random rnd)
        {
            Vector3 hq = MapGrid.Center(info.hqX, info.hqY);
            string[] kinds = { "ash_a", "birch_a", "birch_b", "oak_a" };
            for (int i = 0; i < 90; i++)
            {
                int x = 78 + rnd.Next(54), y = 18 + rnd.Next(24);
                if (grid.ground[y * MapGrid.N + x] != MapGrid.Park) continue;
                Vector3 p = MapGrid.Center(x, y) + new Vector3((float)rnd.NextDouble() - 0.5f, 0, (float)rnd.NextDouble() - 0.5f);
                if ((p - hq).magnitude < 24f) continue;
                // Trees stand round the rim of the parks so they frame the fight instead of covering it.
                bool edge = x < 81 || x > 128 || y < 20 || (x > 100 && x < 109);
                if (!edge && rnd.NextDouble() < 0.9) continue;
                float yaw = (float)rnd.NextDouble() * 360f, s = 0.5f + (float)rnd.NextDouble() * 0.25f;
                Put(kinds[rnd.Next(kinds.Length)], root, p, yaw, s);
                for (int k = 0, m = rnd.Next(3); k < m; k++)
                    Put(rnd.Next(2) == 0 ? "bush_a" : "bush_b", root, p + Quaternion.Euler(0, yaw + k * 130f, 0) * new Vector3(0, 0, 1.4f + (float)rnd.NextDouble() * 1.4f), yaw + k * 70f, 0.45f + (float)rnd.NextDouble() * 0.3f);
            }
            // Street trees in a line along some pavements.
            for (int y = 4; y < MapGrid.N - 4; y++)
            for (int x = 4; x < MapGrid.N - 4; x++)
            {
                int c = y * MapGrid.N + x;
                if (grid.ground[c] != MapGrid.Walk || grid.solid[c] != MapGrid.Open || (x * 3 + y * 5) % 13 != 0) continue;
                if (((x / 30) * 7 + (y / 30) * 3) % 5 > 1 || rnd.NextDouble() < 0.3) continue;
                Put(rnd.Next(3) == 0 ? "birch_b" : "ash_a", root, MapGrid.Center(x, y), (float)rnd.NextDouble() * 360f, 0.36f + (float)rnd.NextDouble() * 0.12f);
            }
        }

        // The ground is four flat meshes (road, pavement, grass, back lots), each with a tiled photo
        // texture in world-space UVs so it stays sharp at any zoom, plus painted road markings.
        static void BuildGround(MapGrid grid, CityInfo info, Transform root)
        {
            const int N = MapGrid.N;
            var builders = new GroundMesh[4];
            float[] tile = { 6f, 3f, 5f, 4f };
            for (int i = 0; i < 4; i++) builders[i] = new GroundMesh(tile[i]);
            for (int y = 0; y < N; y++)
            {
                int start = 0;
                for (int x = 1; x <= N; x++)
                {
                    if (x < N && grid.ground[y * N + x] == grid.ground[y * N + start]) continue;
                    byte g = grid.ground[y * N + start];
                    float x0 = -MapGrid.Half + start * MapGrid.Cell, x1 = -MapGrid.Half + x * MapGrid.Cell;
                    float z0 = -MapGrid.Half + y * MapGrid.Cell, z1 = z0 + MapGrid.Cell;
                    builders[g].Quad(x0, z0, x1, z1, 0f);
                    start = x;
                }
            }
            // Tints set the value structure: dark road, pale pavement, olive grass, worn back lots.
            Material[] mats =
            {
                EnvLibrary.Surface("asphalt_02", new Color(0.47f, 0.49f, 0.53f), 1f),
                EnvLibrary.Surface("concrete_tiles_02", new Color(1.0f, 1.0f, 1.0f), 1f),
                EnvLibrary.Surface("grass_ground", new Color(0.60f, 0.64f, 0.56f), 1f),
                EnvLibrary.Surface("concrete_floor_worn_001", new Color(0.66f, 0.64f, 0.62f), 1f)
            };
            string[] names = { "Roads", "Pavement", "Grass", "Lots" };
            for (int i = 0; i < 4; i++) builders[i].Create(names[i], root, mats[i]);

            // Road markings: dashed centre lines, skipped inside intersections; at each leg of a crossing either a zebra
            // (about one leg in three, so they are not on every corner) or a plain stop line, the paint worn in places.
            // Which is which comes from a dressing stream of its own (PassMarks), not the city's dice.
            var marks = new GroundMesh(1f);
            var mr = DressRandom(PassMarks);
            var legZebra = new bool[7 * N * 2];
            for (int i = 0; i < legZebra.Length; i++) legZebra[i] = mr.NextDouble() < 0.34;
            for (int r = 0; r < 7; r++)
            {
                float centre = -MapGrid.Half + (12 + r * 30 + 3) * MapGrid.Cell;
                for (int c = 0; c < N; c++)
                {
                    if (IsRoad(c)) continue;
                    float a0 = -MapGrid.Half + c * MapGrid.Cell;
                    if (c % 4 < 2)
                    {
                        marks.Quad(centre - 0.08f, a0, centre + 0.08f, a0 + MapGrid.Cell, 0.012f);
                        marks.Quad(a0, centre - 0.08f, a0 + MapGrid.Cell, centre + 0.08f, 0.012f);
                    }
                    bool nearCrossing = IsRoad(c + 1) || IsRoad(c - 1);
                    if (!nearCrossing) continue;
                    for (int dir = 0; dir < 2; dir++)
                    {
                        if (legZebra[(r * N + c) * 2 + dir])
                        {
                            for (int k = 0; k < 10; k++)
                            {
                                // Some bars worn short or gone.
                                double wear = mr.NextDouble();
                                if (wear < 0.08) continue;
                                float o = centre - 5.4f + k * 1.2f, b0 = a0 + 0.3f + (wear < 0.2 ? 0.5f : 0f), b1 = a0 + 1.7f;
                                if (dir == 0) marks.Quad(o, b0, o + 0.55f, b1, 0.012f); else marks.Quad(b0, o, b1, o + 0.55f, 0.012f);
                            }
                        }
                        else
                        {
                            // A stop line across the half of the road coming up to the crossing, broken where it has worn.
                            bool before = IsRoad(c + 1);
                            float s0 = before ? a0 + MapGrid.Cell - 0.5f : a0 + 0.2f, s1 = s0 + 0.3f;
                            float h0 = before ? centre - 5.6f : centre + 0.3f, h1 = before ? centre - 0.3f : centre + 5.6f;
                            for (float t = h0; t < h1; t += 1.1f)
                            {
                                if (mr.NextDouble() < 0.15) continue;
                                float t1 = Mathf.Min(h1, t + 1.1f);
                                if (dir == 0) marks.Quad(t, s0, t1, s1, 0.012f); else marks.Quad(s0, t, s1, t1, 0.012f);
                            }
                        }
                    }
                }
            }
            marks.Create("Markings", root, Mats.Lit(new Color(0.36f, 0.345f, 0.31f), 0.15f));

            // Scattered paper and rubbish on the roads: a dressing stream of the seed's own, so it is not the same every run.
            var litter = new GroundMesh(1f);
            var lr = DressRandom(PassLitter);
            for (int i = 0; i < 5200; i++)
            {
                int lx = lr.Next(N), ly = lr.Next(N);
                if (grid.ground[ly * N + lx] == MapGrid.Park || grid.solid[ly * N + lx] == MapGrid.Wall) continue;
                Vector3 c = MapGrid.Center(lx, ly) + new Vector3((float)lr.NextDouble() * 2f - 1f, 0, (float)lr.NextDouble() * 2f - 1f);
                float w = 0.06f + (float)lr.NextDouble() * 0.1f, h = 0.05f + (float)lr.NextDouble() * 0.08f;
                litter.Quad(c.x - w, c.z - h, c.x + w, c.z + h, 0.014f);
            }
            litter.Create("Litter", root, Mats.Lit(new Color(0.42f, 0.40f, 0.36f), 0.05f));

            // Apron so the map edge falls into haze instead of the void.
            var apron = new GameObject("Apron");
            apron.transform.SetParent(root, false);
            apron.transform.position = new Vector3(0, -0.05f, 0);
            apron.AddComponent<MeshFilter>().sharedMesh = MeshGen.GroundQuad(1400f);
            var apronR = apron.AddComponent<MeshRenderer>();
            // Past the ring of city beyond the edge (CityDress.Skyline) the ground goes the colour of the haze.
            apronR.sharedMaterial = Mats.Lit(Color.Lerp(Palette.Grass * 0.8f, RenderSettings.fogColor * 0.9f, 0.75f), 0f);
            apronR.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }

        public class GroundMesh
        {
            readonly List<Vector3> v = new List<Vector3>();
            readonly List<Vector3> n = new List<Vector3>();
            readonly List<Vector2> uv = new List<Vector2>();
            readonly List<Vector4> tan = new List<Vector4>();
            readonly List<int> t = new List<int>();
            readonly float tile;

            public GroundMesh(float tileMetres) { tile = tileMetres; }

            public void Quad(float x0, float z0, float x1, float z1, float y)
            {
                int b = v.Count;
                v.Add(new Vector3(x0, y, z0)); v.Add(new Vector3(x0, y, z1)); v.Add(new Vector3(x1, y, z1)); v.Add(new Vector3(x1, y, z0));
                for (int i = 0; i < 4; i++) { n.Add(Vector3.up); tan.Add(new Vector4(1f, 0f, 0f, -1f)); }
                uv.Add(new Vector2(x0 / tile, z0 / tile)); uv.Add(new Vector2(x0 / tile, z1 / tile));
                uv.Add(new Vector2(x1 / tile, z1 / tile)); uv.Add(new Vector2(x1 / tile, z0 / tile));
                t.Add(b); t.Add(b + 1); t.Add(b + 2); t.Add(b); t.Add(b + 2); t.Add(b + 3);
            }

            public Mesh ToMesh(string name)
            {
                var m = new Mesh { name = name };
                if (v.Count > 65000) m.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
                m.SetVertices(v);
                m.SetNormals(n);
                m.SetUVs(0, uv);
                m.SetTangents(tan);
                m.SetTriangles(t, 0);
                m.RecalculateBounds();
                return m;
            }

            public void Create(string name, Transform root, Material mat)
            {
                if (v.Count == 0) return;
                var m = new Mesh { name = name };
                if (v.Count > 65000) m.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
                m.SetVertices(v);
                m.SetNormals(n);
                m.SetUVs(0, uv);
                m.SetTangents(tan);
                m.SetTriangles(t, 0);
                m.RecalculateBounds();
                var go = new GameObject(name);
                go.transform.SetParent(root, false);
                go.AddComponent<MeshFilter>().sharedMesh = m;
                var r = go.AddComponent<MeshRenderer>();
                r.sharedMaterial = mat;
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
        }
    }
}
