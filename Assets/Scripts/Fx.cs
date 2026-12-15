using System.Runtime.InteropServices;
using Unity.Collections;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UIElements;

namespace Horde
{
    // All transient visuals. Fire, smoke, dust, blood, sparks and flashes are cards in one sorted mesh (see
    // FxCard.shader), played in the layers and on the clocks the Zona project's blasts use. Blasts also throw
    // the ground up (FxBurst). Tracers, lights and scorch marks are pooled here too.
    public class Fx : MonoBehaviour
    {
        const int MaxCards = 5000, MaxScorch = 600, LightCount = 6, MaxBursts = 10;

        // Tiles of the puff sheet, four to a row from the top.
        const int Puffs = 6, Clod = 6, Streak = 9, Embers = 10, Rays = 12, Ring = 13, Dot = 14, Hoop = 15;
        // Photographs on the flame sheet: rolling ball, round ball, hot heart, net of flame, red rags, three tall flames.
        static readonly Vector4[] Stills =
        {
            Px(784, 123, 1009, 321), Px(787, 536, 1012, 800), Px(137, 158, 540, 525), Px(786, 330, 1010, 528), Px(550, 328, 775, 526),
            Px(320, 538, 544, 1013), Px(552, 537, 777, 1012), Px(787, 536, 1012, 1011)
        };

        static Vector4 Px(float l, float t, float r, float b) { return new Vector4(l / 1024f, 1f - b / 1024f, r / 1024f, 1f - t / 1024f); }
        static Vector4 Tile(int i) { float x = i % 4 * 0.25f, y = 0.75f - i / 4 * 0.25f; return new Vector4(x, y, x + 0.25f, y + 0.25f); }

        public struct Card
        {
            public Vector3 p, v, c0, c1;
            public Vector4 rect;
            public float age, life, wait, r0, r1, swell, tall, turn, spin, drag, fall, wind, a, fadeIn, fadeOut, heat0, heat1, glow, thick, heart, floor, soft, own, along;
            // 0 faces the eye, 1 a streak along its way, 2 laid on the ground, 3 stands upright and turns to the eye
            public int lies, kind;
            public bool live;
        }

        [StructLayout(LayoutKind.Sequential)]
        struct Vtx { public Vector3 pos; public Vector4 on, rect, tint, kind, more; }

        readonly Card[] cards = new Card[MaxCards];
        int cardHead;
        readonly float[] far = new float[MaxCards];
        readonly int[] order = new int[MaxCards];
        NativeArray<Vtx> verts;
        Mesh cardMesh;
        Material cardMat, burstMat;
        Mesh burstMesh;
        struct Burst { public Vector3 p; public float t, size, turn; public bool live; }
        readonly Burst[] bursts = new Burst[MaxBursts];
        int burstHead;
        MaterialPropertyBlock block;
        public int live;

        Game game;
        Mesh cube, splat;
        Material scorchMat;
        readonly Matrix4x4[] scorch = new Matrix4x4[MaxScorch];
        int scorchCount, scorchHead;

        readonly Light[] lights = new Light[LightCount];
        readonly float[] lightLife = new float[LightCount], lightDur = new float[LightCount], lightPeak = new float[LightCount];
        int lightHead;
        Transform ping;
        float pingT = 1f;
        Bounds world = new Bounds(Vector3.zero, new Vector3(900, 300, 900));
        static readonly Vector3 Wind = new Vector3(0.45f, 0, 0.28f);

        static float R(float a, float b) { return Random.Range(a, b); }
        static Vector3 Grey(float k) { return new Vector3(k, k * 0.97f, k * 0.93f); }
        static Vector3 Rgb(Color c, float k = 1f) { c = c.linear; return new Vector3(c.r * k, c.g * k, c.b * k); }

        public void Init(Game g)
        {
            game = g;
            cube = g.meshCube;
            block = new MaterialPropertyBlock();
            cardMat = new Material(Resources.Load<Material>("Fx/Card"));
            cardMat.SetTexture("_Ripple", MakeRipple());
            burstMat = Resources.Load<Material>("Fx/Burst");
            burstMesh = Resources.Load<Mesh>("Fx/burst");
            verts = new NativeArray<Vtx>(MaxCards * 4, Allocator.Persistent);
            cardMesh = new Mesh { name = "FxCards", bounds = world };
            cardMesh.MarkDynamic();
            cardMesh.SetVertexBufferParams(MaxCards * 4,
                new VertexAttributeDescriptor(VertexAttribute.Position, VertexAttributeFormat.Float32, 3),
                new VertexAttributeDescriptor(VertexAttribute.TexCoord0, VertexAttributeFormat.Float32, 4),
                new VertexAttributeDescriptor(VertexAttribute.TexCoord1, VertexAttributeFormat.Float32, 4),
                new VertexAttributeDescriptor(VertexAttribute.TexCoord2, VertexAttributeFormat.Float32, 4),
                new VertexAttributeDescriptor(VertexAttribute.TexCoord3, VertexAttributeFormat.Float32, 4),
                new VertexAttributeDescriptor(VertexAttribute.TexCoord4, VertexAttributeFormat.Float32, 4));
            cardMesh.SetIndexBufferParams(MaxCards * 6, IndexFormat.UInt16);
            var idx = new ushort[MaxCards * 6];
            for (int i = 0; i < MaxCards; i++)
            {
                int b = i * 4, o = i * 6;
                idx[o] = (ushort)b; idx[o + 1] = (ushort)(b + 1); idx[o + 2] = (ushort)(b + 2);
                idx[o + 3] = (ushort)b; idx[o + 4] = (ushort)(b + 2); idx[o + 5] = (ushort)(b + 3);
            }
            cardMesh.SetIndexBufferData(idx, 0, 0, idx.Length);

            jetMesh = JetMesh();
            jetMat = Mats.Lit(new Color(0.15f, 0.16f, 0.18f), 0.4f);
            jetShadowMat = Mats.Alpha(null, new Color(0f, 0f, 0f, 0.22f));
            scorchMat = Mats.Lit(Palette.Scorch, 0.3f);
            splat = MeshGen.Splat(9);
            if (Mats.HasDecal)
            {
                scorchMat = Mats.Decal(TexGen.Splatter(77), Palette.A(Palette.Scorch, 0.85f));
                splat = MeshGen.GroundQuad(2.6f);
            }
            for (int i = 0; i < LightCount; i++)
            {
                var go = new GameObject("FxLight");
                go.transform.SetParent(transform, false);
                var l = go.AddComponent<Light>();
                l.type = LightType.Point;
                l.shadows = LightShadows.None;
                l.enabled = false;
                lights[i] = l;
            }
            var pg = new GameObject("Ping");
            pg.transform.SetParent(transform, false);
            pg.AddComponent<MeshFilter>().sharedMesh = MeshGen.Ring(0.8f, 1f);
            var pr = pg.AddComponent<MeshRenderer>();
            pr.sharedMaterial = Mats.Unlit(Palette.Accent, 2f);
            pr.shadowCastingMode = ShadowCastingMode.Off;
            ping = pg.transform;
            pg.SetActive(false);
        }

        void OnDestroy()
        {
            if (verts.IsCreated) verts.Dispose();
            // The interface outlives the scene: the veil must not stay behind in it.
            if (veil != null) veil.RemoveFromHierarchy();
        }

        // Two numbers that vary smoothly over a square and meet themselves at its edges.
        static Texture2D MakeRipple()
        {
            const int n = 64;
            var t = new Texture2D(n, n, TextureFormat.RGBA32, true, true) { wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Bilinear };
            var rnd = new System.Random(0x5eed);
            var v = new float[2, n, n];
            for (int ch = 0; ch < 2; ch++)
                for (int o = 0; o < 2; o++)
                {
                    int g = o == 0 ? 8 : 16;
                    var l = new float[g, g];
                    for (int y = 0; y < g; y++) for (int x = 0; x < g; x++) l[x, y] = (float)rnd.NextDouble();
                    for (int y = 0; y < n; y++)
                    for (int x = 0; x < n; x++)
                    {
                        float fx = x * g / (float)n, fy = y * g / (float)n;
                        int x0 = (int)fx, y0 = (int)fy, x1 = (x0 + 1) % g, y1 = (y0 + 1) % g;
                        float ux = Mathf.SmoothStep(0, 1, fx - x0), uy = Mathf.SmoothStep(0, 1, fy - y0);
                        v[ch, x, y] += Mathf.Lerp(Mathf.Lerp(l[x0, y0], l[x1, y0], ux), Mathf.Lerp(l[x0, y1], l[x1, y1], ux), uy) * (o == 0 ? 0.667f : 0.333f);
                    }
                }
            for (int y = 0; y < n; y++) for (int x = 0; x < n; x++) t.SetPixel(x, y, new Color(v[0, x, y], v[1, x, y], 0, 1));
            t.Apply();
            return t;
        }

        static Card New(Vector3 p, float life, Vector4 rect)
        {
            return new Card
            {
                p = p, life = life, rect = rect, r0 = 1, r1 = 1, swell = 2, tall = 1, turn = R(0, 6.3f), a = 1, fadeIn = 0.03f, fadeOut = 0.3f,
                thick = 1.5f, heart = 1, floor = -1000f, soft = 0.4f, own = Random.value, c0 = Vector3.one, c1 = Vector3.one
            };
        }

        void Add(Card c)
        {
            c.live = true;
            cards[cardHead] = c;
            cardHead = (cardHead + 1) % MaxCards;
        }

        void Puff(Vector3 p, Vector3 v, float r0, float r1, float life, Vector3 c0, Vector3 c1, float a, float drag, float fall, float lit = 0, float litFor = 0, float wait = 0)
        {
            var c = New(p, life, Tile(Random.Range(0, Puffs)));
            c.v = v; c.r0 = r0; c.r1 = r1; c.c0 = c0; c.c1 = c1; c.a = a; c.drag = drag; c.fall = fall; c.wait = wait;
            c.spin = R(-0.4f, 0.4f); c.wind = 0.4f; c.fadeIn = Mathf.Min(0.12f, life * 0.15f); c.thick = 1.7f; c.heart = 0.5f; c.heat0 = lit; c.heat1 = litFor;
            c.floor = 0; c.soft = 0.5f;
            Add(c);
        }

        // ---- shots -----------------------------------------------------------------------------

        // Rounds traced since the start (the probe reports how many a second).
        public static int Traced;

        // A round in flight: a glowing streak with a hotter head, running from the muzzle to where it ends. Drawn as
        // two cards of the sorted card mesh (no draw of its own), facing the eye, added light, never thinner on the
        // screen than about 2.5 pixels however far out the camera is, so a firing line reads from the play camera.
        public void Tracer(Vector3 a, Vector3 b)
        {
            Traced++;
            Impact(a, b);
            if (Bench.Blind || game == null || game.cam == null) return;
            Vector3 d = b - a;
            float len = d.magnitude;
            if (len < 0.05f) return;
            Vector3 way = d / len;
            var cam = game.cam;
            float far = game.rig != null ? game.rig.distance : 75f;
            float seg = Mathf.Max(0.15f, Mathf.Min(len, 3.2f + 0.03f * far));
            const float life = 0.14f;
            float dist = Vector3.Distance(cam.transform.position, a + d * 0.5f);
            // A metre at that distance in pixels of this screen; the dot's bright core is about half the card's width.
            float m = 2f * Mathf.Tan(cam.fieldOfView * 0.5f * Mathf.Deg2Rad) * dist / Mathf.Max(240, Screen.height);
            float r = Mathf.Max(0.03f, 2.3f * m);
            Vector3 v = way * (Mathf.Max(0.05f, len - seg) / life);
            var c = New(a + way * (seg * 0.5f), life, Tile(Dot));
            c.kind = 3; c.lies = 1; c.glow = 1; c.v = v; c.along = seg; c.r0 = c.r1 = r; c.thick = 3f; c.fadeIn = 0; c.fadeOut = 0.55f;
            c.c0 = Rgb(Palette.Tracer, 4.5f); c.c1 = Rgb(Palette.Tracer, 3f);
            Add(c);
            var h = New(a + way * (seg * 0.82f), life, Tile(Dot));
            h.kind = 3; h.lies = 1; h.glow = 1; h.v = v; h.along = Mathf.Max(0.12f, seg * 0.32f); h.r0 = h.r1 = r * 1.35f; h.thick = 3f; h.fadeIn = 0; h.fadeOut = 0.55f;
            h.c0 = new Vector3(7f, 6.2f, 4.4f); h.c1 = new Vector3(4.5f, 3.6f, 2f);
            Add(h);
        }

        // INVASION: a machine's laser bolt, start to end at once: a hot core and a wide soft glow along the whole line,
        // a flash at the muzzle, and red sparks where it lands (scorch and a puff on a miss). Red for a Zapper, a
        // thicker orange-white for a Mooner. Drawn only.
        public void Beam(Vector3 a, Vector3 b, bool heavy, bool hit)
        {
            if (Bench.Blind || game == null || game.cam == null) return;
            Vector3 d = b - a;
            float len = d.magnitude;
            if (len < 0.1f) return;
            Vector3 way = d / len;
            var cam = game.cam;
            float dist = Vector3.Distance(cam.transform.position, a + d * 0.5f);
            float m = 2f * Mathf.Tan(cam.fieldOfView * 0.5f * Mathf.Deg2Rad) * dist / Mathf.Max(240, Screen.height);
            float r = Mathf.Max(heavy ? 0.08f : 0.045f, (heavy ? 3.6f : 2.4f) * m);
            float life = heavy ? 0.24f : 0.16f;
            Vector3 hot = heavy ? new Vector3(9f, 3.2f, 1.4f) : new Vector3(8f, 0.55f, 0.45f);
            Vector3 soft = heavy ? new Vector3(2.6f, 0.7f, 0.2f) : new Vector3(2.4f, 0.12f, 0.1f);
            var c = New(a + d * 0.5f, life, Tile(Dot));
            c.kind = 3; c.lies = 1; c.glow = 1; c.v = way * 0.001f; c.along = len; c.r0 = r; c.r1 = r * 0.6f; c.thick = 3f; c.fadeIn = 0; c.fadeOut = 0.45f;
            c.c0 = hot; c.c1 = hot * 0.6f;
            Add(c);
            var g = New(a + d * 0.5f, life * 1.3f, Tile(Dot));
            g.kind = 3; g.lies = 1; g.glow = 1; g.v = way * 0.001f; g.along = len; g.r0 = r * 3.2f; g.r1 = r * 2f; g.thick = 1.5f; g.fadeIn = 0; g.fadeOut = 0.3f; g.a = 0.55f;
            g.c0 = soft; g.c1 = soft * 0.4f;
            Add(g);
            var f = New(a, 0.09f, Tile(Dot));
            f.kind = 3; f.glow = 1; f.r0 = r * 4f; f.r1 = r * 6f; f.c0 = hot; f.c1 = soft; f.fadeIn = 0; f.fadeOut = 0.2f;
            Add(f);
            if (hit) MetalSparks(b, heavy ? 6 : 3, heavy ? new Vector3(8f, 3.5f, 1.2f) : new Vector3(8f, 1.2f, 0.6f));
            else { var s = New(b, 0.18f, Tile(Dot)); s.kind = 3; s.glow = 1; s.r0 = r * 3f; s.r1 = r * 5f; s.c0 = hot * 0.7f; s.c1 = soft; s.fadeIn = 0; Add(s); }
        }

        // Sparks off metal: a few short bright streaks thrown out and falling. Drawn only.
        public void MetalSparks(Vector3 p, int n, Vector3 hot)
        {
            if (Bench.Blind) return;
            for (int i = 0; i < n; i++)
            {
                var c = New(p, R(0.12f, 0.32f), Tile(Streak));
                c.kind = 3; c.lies = 1; c.v = new Vector3(R(-6f, 6f), R(2f, 7f), R(-6f, 6f)); c.along = 0.02f; c.fall = 9.8f; c.r0 = 0.045f; c.r1 = 0.02f; c.glow = 1; c.c0 = hot; c.c1 = new Vector3(3f, 1f, 0.2f); c.thick = 2.5f; c.fadeIn = 0;
                Add(c);
            }
        }

        // Exhaust from an engine: a small, thin, grey-blue puff that drifts off (no glow in it, so it is not taken for fire).
        public void Exhaust(Vector3 p, float size, float life)
        {
            var g = new Vector3(0.34f, 0.36f, 0.4f);
            Puff(p, new Vector3(R(-0.3f, 0.3f), R(0.6f, 1.2f), R(-0.3f, 0.3f)), size * 0.25f, size * 0.6f, life, g, g * 1.15f, 0.28f, 1.2f, -0.3f);
        }

        // How much bigger a flash, a tracer or a hit is drawn so it still reads from the play camera (1 in street
        // view, about 1.5 at the default 75, 2 at the 118 that H frames).
        float Far { get { float d = game != null && game.rig != null ? game.rig.distance : 75f; return 1f + Mathf.Clamp((d - 35f) * 0.0115f, 0f, 1.6f); } }

        // Where a round ends says what it did, so the callers need not say: a rifleman's hit is traced to the chest
        // (1.15 m up) and the post's to 1 m; a miss is thrown down to 0.15 m; a gun in the air ends on the street.
        // What it shows is drawn from UnityEngine.Random only and capped per frame, so a firing line cannot flood it.
        // The AC-130 traces its rounds frame by frame from 270 m up and has its own strikes: it is left alone.
        int hitsShown, missesShown;
        const int MaxHits = 5, MaxMisses = 6;

        void Impact(Vector3 a, Vector3 b)
        {
            if (Bench.Blind || game == null || a.y > 60f) return;
            Vector3 d = b - a;
            float len = d.magnitude;
            if (len < 0.5f) return;
            d /= len;
            float k = Far;
            if (Mathf.Abs(b.y - 1.15f) < 0.01f || Mathf.Abs(b.y - 1f) < 0.01f)
            {
                if (hitsShown >= MaxHits || Random.value > 0.34f) return;
                hitsShown++;
                Hit(b, d, k);
                game.sfx.Hit(b);
            }
            else if (b.y < 0.35f || a.y > 6f && b.y < 0.9f)
            {
                if (missesShown >= MaxMisses || Random.value > 0.6f) return;
                missesShown++;
                Miss(new Vector3(b.x, 0.08f, b.z), d, k);
            }
        }

        // A round in a machine (INVASION): sparks off the metal and a wisp of grey smoke, never blood.
        void Hit(Vector3 p, Vector3 dir, float k)
        {
            var grey = new Vector3(0.2f, 0.2f, 0.21f);
            // Give the puff a stronger silhouette on its first visible frame (SWARMED a74415a).
            float start = Ui.Calm ? 0.08f : 0.14f;
            Puff(p + dir * 0.15f, dir * R(1.0f, 2.0f) + Vector3.up * R(0.3f, 0.9f), start * k, R(0.25f, 0.4f) * k, R(0.3f, 0.45f), grey, grey * 0.8f, 0.5f, 4f, 0.2f);
            for (int i = 0; i < 3; i++)
            {
                var c = New(p, R(0.08f, 0.2f), Tile(Streak));
                Vector3 v = (-dir * R(1.5f, 4f) + new Vector3(R(-3f, 3f), R(1f, 4f), R(-3f, 3f)));
                c.kind = 3; c.lies = 1; c.v = v; c.along = 0.02f; c.fall = 9.8f; c.r0 = 0.04f * k; c.r1 = 0.018f * k; c.glow = 1; c.c0 = new Vector3(8f, 5f, 2f); c.c1 = new Vector3(3f, 1.2f, 0.3f); c.thick = 2.5f; c.fadeIn = 0;
                Add(c);
            }
        }

        // A round into the street: a flick of dust, now and then a spark off the stone.
        void Miss(Vector3 p, Vector3 dir, float k)
        {
            Vector3 back = new Vector3(-dir.x, 0, -dir.z) * R(0.6f, 1.6f);
            float start = Ui.Calm ? 0.06f : 0.12f;
            Puff(p, back + Vector3.up * R(1.2f, 2.6f), start * k, R(0.35f, 0.55f) * k, R(0.45f, 0.75f), Rgb(Palette.Dust, Ui.Calm ? 0.7f : 1.15f), Rgb(Palette.Dust, 0.9f), 0.6f, 3f, 0.3f);
            if (Random.value > 0.3f) return;
            var c = New(p, R(0.1f, 0.2f), Tile(Streak));
            c.kind = 3; c.lies = 1; c.v = back * 4f + Vector3.up * R(3f, 6f); c.along = 0.02f; c.fall = 9.8f; c.r0 = 0.035f * k; c.r1 = 0.015f * k; c.glow = 1;
            c.c0 = new Vector3(7f, 4f, 1.4f); c.c1 = new Vector3(3f, 1f, 0.2f); c.thick = 2.5f; c.fadeIn = 0;
            Add(c);
        }

        public void Muzzle(Vector3 p, float size, Vector3 dir = default)
        {
            size *= Far;
            if (dir != Vector3.zero)
            {
                // Burning gas along the barrel, then the glow of it.
                int t = Random.Range(0, 5);
                var c = New(p + dir * size * 0.75f, 0.06f, new Vector4(t / 5f, 0, (t + 1) / 5f, 1));
                c.kind = 2; c.lies = 1; c.v = dir * 0.01f; c.along = size * 1.4f; c.r0 = size * 0.8f; c.r1 = size; c.c0 = new Vector3(9f, 5.2f, 1.8f); c.c1 = new Vector3(5f, 2f, 0.4f); c.fadeIn = 0; c.fadeOut = 0.5f;
                Add(c);
            }
            var g = New(p, 0.06f, Tile(Dot));
            g.kind = 3; g.r0 = size * 0.35f; g.r1 = size * 0.7f; g.c0 = new Vector3(5f, 3.2f, 1.3f); g.c1 = new Vector3(2.5f, 1f, 0.2f); g.glow = 1; g.fadeIn = 0; g.a = 0.8f;
            Add(g);
            if (Random.value < 0.3f) Glow(p, Palette.Tracer, 14f, 9f, 0.06f);
            if (Random.value < 0.2f) Puff(p, Vector3.up * 0.5f + dir * 1.5f, 0.12f, 0.55f, 0.9f, Grey(0.4f), Grey(0.45f), 0.22f, 2f, -0.2f);
        }

        public void Glow(Vector3 p, Color c, float intensity, float range, float dur)
        {
            int i = lightHead;
            lightHead = (lightHead + 1) % LightCount;
            var l = lights[i];
            l.transform.position = p + Vector3.up * 1.5f;
            l.color = c;
            l.range = range;
            l.intensity = intensity;
            l.enabled = true;
            lightLife[i] = lightDur[i] = dur;
            lightPeak[i] = intensity;
        }

        // ---- gore ------------------------------------------------------------------------------

        public void Blood(Vector3 p)
        {
            var red = new Vector3(0.11f, 0.006f, 0.005f);
            var c = New(p, R(0.45f, 0.7f), Tile(Clod + Random.Range(0, 3)));
            c.v = new Vector3(R(-1.6f, 1.6f), R(1.6f, 3.2f), R(-1.6f, 1.6f)); c.fall = 9.8f; c.drag = 0.8f; c.r0 = 0.12f; c.r1 = R(0.55f, 0.95f); c.c0 = c.c1 = red; c.thick = 3f; c.floor = 0; c.soft = 0.15f; c.fadeOut = 0.5f; c.fadeIn = 0.02f;
            Add(c);
            Puff(p, new Vector3(R(-0.8f, 0.8f), R(0.3f, 1f), R(-0.8f, 0.8f)), 0.15f, R(0.6f, 1.1f), R(0.5f, 1.1f), red * 1.2f, red * 0.9f, 0.45f, 3f, 0.4f);
        }

        // ---- fire ------------------------------------------------------------------------------

        // One flame standing on something: a photograph of a tall flame, boiling, gone in under a second.
        public void Flame(Vector3 p, float size)
        {
            bool tall = Random.value < 0.75f;
            var c = New(p + new Vector3(R(-0.25f, 0.25f), -0.1f, R(-0.25f, 0.25f)) * size, R(0.55f, 1.0f), Stills[tall ? Random.Range(5, 8) : Random.Range(3, 5)]);
            c.kind = 1; c.lies = tall ? 3 : 0; c.tall = tall ? 2.0f : 1f;
            c.r0 = size * R(0.28f, 0.4f); c.r1 = size * R(0.42f, 0.6f); c.swell = 1.5f;
            c.v = new Vector3(R(-0.2f, 0.2f), R(0.5f, 1.2f), R(-0.2f, 0.2f)); c.fall = -0.8f; c.wind = 0.5f;
            c.heat0 = R(1.0f, 1.25f); c.heat1 = 0.25f; c.fadeIn = 0.14f; c.fadeOut = 0.45f; c.turn = tall ? 0 : c.turn; c.spin = tall ? 0 : R(-0.4f, 0.4f);
            Add(c);
            if (size > 1.5f && Random.value < 0.35f)
                Puff(p + Vector3.up * size * 1.1f, new Vector3(R(-0.4f, 0.4f), R(1.6f, 2.8f), R(-0.4f, 0.4f)), size * 0.35f, size * R(0.9f, 1.3f), R(2.6f, 4.2f), Grey(0.02f), Grey(0.09f), 0.6f, 0.5f, -0.5f, 0.35f, 0.5f);
        }

        float jetCarry;

        // A stream of burning fuel: a thin white-hot rope that opens into rolling fire.
        public void FlameJet(Vector3 muzzle, Vector3 dir, float dt)
        {
            jetCarry += dt * 75f;
            while (jetCarry >= 1f)
            {
                jetCarry -= 1f;
                float life = R(0.42f, 0.62f);
                var c = New(muzzle + dir * R(0f, 0.4f), life, Stills[Random.Range(0, 4)]);
                c.kind = 1; c.v = (dir + Random.insideUnitSphere * 0.05f) * R(20f, 25f); c.drag = 0.9f; c.fall = -1.5f;
                c.r0 = 0.12f; c.r1 = R(1.1f, 1.8f); c.swell = 0.75f; c.heat0 = 1.9f; c.heat1 = 0.15f; c.fadeIn = 0.02f; c.fadeOut = 0.6f; c.spin = R(-2f, 2f);
                Add(c);
                if (Random.value < 0.6f)
                {
                    var s = New(muzzle + dir * R(0.2f, 1.5f), 0.22f, Tile(Streak));
                    s.kind = 3; s.lies = 1; s.v = dir * 26f; s.along = 1.3f; s.r0 = 0.14f; s.r1 = 0.3f; s.glow = 1; s.c0 = new Vector3(9f, 5.6f, 2f); s.c1 = new Vector3(6f, 2.2f, 0.4f); s.thick = 2.5f; s.fadeIn = 0;
                    Add(s);
                }
            }
            if (Random.value < dt * 10f) Puff(muzzle + dir * R(6f, 11f) + Vector3.up, Vector3.up * 2.2f, 0.6f, R(1.8f, 2.8f), R(2f, 3.4f), Grey(0.02f), Grey(0.08f), 0.55f, 0.6f, -0.5f, 0.4f, 0.4f);
        }

        public void Dust(Vector3 p, float spread, int count, float size, float life)
        {
            Vector3 d0 = Rgb(Palette.Dust, 0.75f), d1 = Rgb(Palette.Dust, 0.95f);
            for (int i = 0; i < count; i++)
            {
                Vector3 o = new Vector3(R(-spread, spread), R(0f, spread * 0.4f), R(-spread, spread));
                Vector3 v = new Vector3(o.x, 0, o.z).normalized * R(1f, 5f) + Vector3.up * R(0.3f, 2f);
                Puff(p + o, v, size * 0.25f, size * R(0.5f, 0.85f), life * R(0.8f, 1.4f), d0 * R(0.7f, 1f), d1, 0.5f, 1.6f, -0.1f);
            }
        }

        public void Smoke(Vector3 p, float size, float life)
        {
            Puff(p, new Vector3(R(-0.4f, 0.4f), R(1.5f, 3f), R(-0.4f, 0.4f)), size * 0.3f, size * 0.7f, life, Grey(0.025f), Grey(0.10f), 0.7f, 0.4f, -0.5f, 0.2f, 0.5f);
        }

        // Coloured signal smoke (a supply drop's marker): thick orange-red, rising and leaning off.
        public void Signal(Vector3 p)
        {
            var c0 = Rgb(new Color(0.95f, 0.32f, 0.12f), 0.85f);
            var c1 = Rgb(new Color(0.8f, 0.42f, 0.3f), 0.7f);
            Puff(p, new Vector3(R(-0.3f, 0.3f), R(1.6f, 2.6f), R(-0.3f, 0.3f)), 0.35f, R(1.6f, 2.4f), R(3f, 4.2f), c0, c1, 0.85f, 0.5f, -0.6f);
        }

        public void Scorch(Vector3 p, float size)
        {
            scorch[scorchHead] = Matrix4x4.TRS(new Vector3(p.x, 0.012f + (scorchHead % 10) * 0.0008f, p.z), Quaternion.Euler(0, Random.value * 360f, 0), new Vector3(size, 1, size));
            scorchHead = (scorchHead + 1) % MaxScorch;
            if (scorchCount < MaxScorch) scorchCount++;
        }

        // The layers of a car going up, scaled to the blast: flash, fireball, the smoke it turns into, a black
        // column, dust rolled out along the ground with a ring ahead of it, sparks, embers and thrown ground.
        // Only what is seen and heard by the player: what the horde hears of a blast is Game.Blast's.
        public void Explosion(Vector3 p, float radius) { Explosion(p, radius, false); }

        // light: a mortar round or a grenade, which land every second or two in a fight: a smaller, cooler fireball
        // whose flash cannot burn the picture white, about half the smoke for half as long and thinner, fewer clods,
        // so the fight stays in sight. The big smoke is kept for airstrikes, rockets and buildings.
        public void Explosion(Vector3 p, float radius, bool light)
        {
            float k = radius / 3.0f;
            // Reduce motion and flashing takes the flash and its light down to a light round's, whatever the blast.
            float hot = light || Ui.Calm ? 0.55f : 1f, sm = light ? 0.5f : 1f, sa = light ? 0.5f : 1f;
            Vector3 foot = new Vector3(p.x, 0.05f, p.z);
            System.Func<Vector3> any = () => Random.onUnitSphere;

            var f = New(p, 0.09f, Tile(Dot));
            f.kind = 3; f.r0 = 2.4f * k * (light ? 0.7f : 1f); f.r1 = 4f * k * (light ? 0.7f : 1f); f.c0 = new Vector3(7f, 5f, 2.6f) * hot; f.c1 = new Vector3(4f, 2f, 0.6f); f.glow = 1; f.fadeIn = 0; f.fadeOut = 0.15f; f.thick = 1.3f;
            Add(f);
            f = New(p, 0.07f, Tile(Rays));
            f.kind = 3; f.r0 = 2.2f * k * (light ? 0.7f : 1f); f.r1 = 5f * k * (light ? 0.7f : 1f); f.c0 = new Vector3(8f, 5.4f, 2.4f) * hot; f.c1 = new Vector3(4f, 2f, 0.6f); f.glow = 1; f.fadeIn = 0; f.fadeOut = 0.1f; f.thick = 1.6f;
            Add(f);

            int balls = light ? 12 : 18;
            for (int i = 0; i < balls; i++)
            {
                Vector3 way = any();
                way.y = Mathf.Abs(way.y) * 0.8f + 0.15f;
                bool last = i / (float)balls > 0.72f;
                int still = last ? Random.Range(3, 5) : new[] { 0, 0, 0, 1, 1, 2 }[Random.Range(0, 6)];
                var c = New(p + way * R(0.05f, 0.45f) * 1.4f * k, R(0.85f, 1.45f), Stills[still]);
                c.kind = 1; c.v = way * R(0.45f, 1f) * 4f * k * (last ? 0.5f : 1f); c.v.y = (way.y * 1.6f + R(0.5f, 1f) * 4f) * k;
                c.wait = i < 2 ? 0 : R(0, 0.28f); c.drag = 2.6f; c.fall = -2.4f * k;
                // Each ball its own size, stretch and turn, so a big fireball made of many of them shows no repeated stamp.
                c.r0 = 0.7f * k * R(0.75f, 1.25f); c.r1 = 2.7f * k * R(0.6f, 1.3f) * (last ? 0.8f : 1f) * (light ? 0.72f : 1f); c.swell = 2.4f * R(0.85f, 1.15f); c.tall = still == 0 ? R(0.75f, 1.1f) : R(0.85f, 1.15f);
                c.turn = still == 0 ? R(-1.3f, 1.3f) : R(0, 6.3f); c.spin = R(-0.5f, 0.5f); c.fadeOut = 0.45f; c.heat0 = (light ? 1.15f : 1.6f) * R(0.9f, 1.1f); c.heat1 = 0; c.floor = 0; c.soft = 0.4f;
                Add(c);
            }
            for (int i = 0; i < (light ? 7 : 12); i++)
            {
                Vector3 way = any();
                way.y = Mathf.Abs(way.y);
                Puff(p + way * R(0.1f, 0.6f) * k, new Vector3(way.x * 3.2f * R(0.4f, 1f), R(3.4f, 6.6f) * (0.35f + 0.65f * way.y), way.z * 3.2f * R(0.4f, 1f)) * k * (light ? 0.7f : 1f),
                    0.9f * k * R(0.8f, 1.2f) * sm, 3.4f * k * R(0.8f, 1.2f) * sm, R(3.2f, 5f) * sm, Grey(0.03f * R(0.8f, 1.5f)), Grey(0.16f), 0.95f * sa, 2.0f, -1.6f, 0.9f, 0.6f, R(0.05f, 0.5f));
            }
            for (int i = 0; i < (light ? 3 : 8); i++)
                Puff(p + new Vector3(R(-0.5f, 0.5f), 2f * R(0.6f, 1.1f), R(-0.5f, 0.5f)) * k, new Vector3(R(-0.4f, 0.4f), 2.5f * R(0.85f, 1.2f), R(-0.4f, 0.4f)) * k,
                    1.0f * k * sm, 3.4f * k * R(0.85f, 1.2f) * sm, R(5f, 8f) * sm, Grey(0.035f), Grey(0.17f), 0.92f * sa, 0.42f, -0.55f, 0.5f, 0.8f, 0.4f + i * 0.3f);

            Vector3 d0 = Rgb(Palette.Dust, 0.55f), d1 = Rgb(Palette.Dust, 0.75f);
            for (int i = 0; i < (light ? 8 : 12); i++)
            {
                float a = (i + Random.value) / 12f * 6.283f;
                Vector3 o = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a));
                Puff(foot + o * 0.4f + Vector3.up * 0.3f, o * 7.5f * k * 2.6f * R(0.5f, 0.8f) + Vector3.up * R(0.3f, 1.1f), 0.5f * k, 1.7f * k * R(0.8f, 1.25f), R(1.7f, 3f), d0, d1, 0.5f, 2.8f, -0.15f, 0.25f, 0.2f);
            }
            var ring = New(foot + Vector3.up * 0.1f, 0.9f, Tile(Ring));
            ring.kind = 3; ring.lies = 2; ring.r0 = 0.5f * k; ring.r1 = 6f * k; ring.swell = 2.2f; ring.spin = 0.25f; ring.c0 = d0; ring.c1 = d1; ring.a = 0.5f; ring.fadeOut = 0.2f;
            Add(ring);
            ring = New(foot + Vector3.up * 0.12f, 0.24f, Tile(Hoop));
            ring.kind = 3; ring.lies = 2; ring.r0 = 0.4f * k; ring.r1 = 7f * k; ring.swell = 1.2f; ring.c0 = ring.c1 = Vector3.one * 0.85f; ring.a = 0.15f; ring.fadeOut = 0.35f; ring.glow = 1;
            Add(ring);
            for (int i = 0; i < 24; i++)
            {
                Vector3 way = any();
                way.y = Mathf.Abs(way.y) * 0.9f + 0.05f;
                var c = New(p, R(0.35f, 1f), Tile(Streak));
                c.kind = 3; c.lies = 1; c.v = way * R(10f, 28f) * Mathf.Sqrt(k); c.along = 0.022f; c.drag = 1.5f; c.fall = 9.8f; c.r0 = R(0.05f, 0.09f); c.r1 = 0.03f; c.glow = 1; c.c0 = new Vector3(8f, 4.2f, 1.3f); c.c1 = new Vector3(3f, 1f, 0.15f); c.thick = 2.5f; c.fadeIn = 0; c.fadeOut = 0.5f;
                Add(c);
            }
            for (int i = 0; i < 4; i++)
            {
                var c = New(p + any() * 0.3f, R(0.25f, 0.4f), Tile(Embers));
                c.kind = 3; c.v = any() * 2f + Vector3.up * 2f; c.drag = 2; c.r0 = 0.4f * k; c.r1 = 2.7f * k * R(0.9f, 1.3f); c.glow = 1; c.c0 = new Vector3(4f, 1.9f, 0.45f); c.c1 = new Vector3(2f, 0.6f, 0.06f); c.a = 0.6f; c.thick = 2.2f; c.fadeIn = 0.015f;
                Add(c);
            }
            bursts[burstHead] = new Burst { p = foot, t = 0, size = Mathf.Clamp(k * 0.75f, 0.8f, 1.9f) * (light ? 0.7f : 1f), turn = R(0, 6.28f), live = true };
            burstHead = (burstHead + 1) % MaxBursts;

            Glow(p, new Color(1f, 0.62f, 0.3f), 520f * k * hot, radius * 7f, 0.9f);
            Scorch(p, radius * 0.9f);
            game.rig.Shake(Mathf.Clamp(radius * 0.12f, 0.2f, 1.2f), p);
            game.sfx.Blast(p, radius);
        }

        public void HealSpark(Vector3 p)
        {
            for (int i = 0; i < 3; i++)
            {
                var c = New(p + Random.insideUnitSphere * 0.4f, R(0.5f, 0.8f), Tile(Dot));
                c.kind = 3; c.v = Vector3.up * R(0.6f, 1.1f); c.r0 = 0.07f; c.r1 = 0.03f; c.glow = 1; c.c0 = new Vector3(0.5f, 2.6f, 0.9f); c.c1 = new Vector3(0.2f, 1.2f, 0.4f); c.drag = 0.5f;
                Add(c);
            }
        }

        // A scream seen: a ring thrown out along the ground.
        public void ShockRing(Vector3 p, float radius)
        {
            var c = New(p, 0.7f, Tile(Hoop));
            c.kind = 3; c.lies = 2; c.r0 = 0.5f; c.r1 = radius; c.swell = 2f; c.c0 = new Vector3(1.4f, 0.2f, 0.12f); c.c1 = new Vector3(0.6f, 0.05f, 0.03f); c.glow = 1; c.a = 0.16f; c.fadeOut = 0.3f;
            Add(c);
        }

        // A bloater going: a burst of filth and a bank of gas that hangs.
        // INVASION: a machine coming apart where it falls: a shower of sparks, a few dark plates and bolts thrown
        // out, and a puff of black smoke. Drawn only.
        public void Wreck(Vector3 p)
        {
            if (Bench.Blind) return;
            MetalSparks(p, 5, new Vector3(8f, 4.5f, 1.6f));
            var metal = new Vector3(0.16f, 0.165f, 0.18f);
            for (int i = 0; i < 3; i++)
            {
                var c = New(p, R(0.45f, 0.8f), Tile(Clod + Random.Range(0, 3)));
                c.v = new Vector3(R(-2.2f, 2.2f), R(2f, 4f), R(-2.2f, 2.2f)); c.fall = 9.8f; c.drag = 0.6f; c.r0 = 0.07f; c.r1 = R(0.16f, 0.26f); c.c0 = c.c1 = metal; c.thick = 3f; c.floor = 0; c.soft = 0.05f; c.fadeOut = 0.6f; c.fadeIn = 0.02f; c.spin = R(-8f, 8f);
                Add(c);
            }
            Puff(p, new Vector3(R(-0.5f, 0.5f), R(0.6f, 1.2f), R(-0.5f, 0.5f)), 0.15f, R(0.6f, 1.0f), R(0.6f, 1.1f), new Vector3(0.05f, 0.05f, 0.055f), new Vector3(0.09f, 0.09f, 0.1f), 0.5f, 2f, -0.2f);
        }

        // INVASION: a Rugger's reactor going up: sparks, hot plates and black smoke (was a bloater's filth).
        public void Filth(Vector3 p)
        {
            MetalSparks(p + Vector3.up, 14, new Vector3(9f, 5f, 1.8f));
            var dark = new Vector3(0.07f, 0.07f, 0.075f);
            for (int i = 0; i < 7; i++)
            {
                var c = New(p + Vector3.up, R(0.6f, 1f), Tile(Clod + Random.Range(0, 3)));
                c.v = new Vector3(R(-4f, 4f), R(3f, 6f), R(-4f, 4f)); c.fall = 9.8f; c.r0 = 0.3f; c.r1 = R(0.9f, 1.6f); c.c0 = c.c1 = i % 2 == 0 ? dark : new Vector3(0.9f, 0.35f, 0.06f); c.thick = 3f; c.floor = 0; c.soft = 0.15f;
                Add(c);
            }
            for (int i = 0; i < 9; i++)
                Puff(p + Random.insideUnitSphere + Vector3.up * 0.8f, new Vector3(R(-2f, 2f), R(0.3f, 1.4f), R(-2f, 2f)), 0.6f, R(1.8f, 2.8f), R(2.4f, 4f), new Vector3(0.07f, 0.07f, 0.075f), new Vector3(0.14f, 0.14f, 0.15f), 0.5f, 1.8f, 0.02f);
        }

        // Smoke left behind by something flying.
        public void Trail(Vector3 p) { Trail(p, 0.5f, 1.1f, 0.4f); }

        public void Trail(Vector3 p, float size, float life, float a)
        {
            Puff(p, Random.insideUnitSphere * 0.15f, size * 0.25f, size, life, Grey(0.45f), Grey(0.5f), a, 1f, -0.1f);
        }

        // Smoke going up from something burning: one puff of a steady column, which leans with the wind and reads
        // from the play camera; callers lay one every half second or so at the same point.
        public void Column(Vector3 p, float size, float life)
        {
            Puff(p + new Vector3(R(-0.2f, 0.2f), 0, R(-0.2f, 0.2f)), new Vector3(R(-0.25f, 0.25f), R(2.2f, 2.8f), R(-0.25f, 0.25f)), size * 0.25f, size * R(0.85f, 1.1f), life,
                Grey(0.03f), Grey(0.13f), 0.62f, 0.3f, -0.35f, 0.15f, 0.4f);
            var w = cards[(cardHead + MaxCards - 1) % MaxCards];
            w.wind = 0.9f;
            cards[(cardHead + MaxCards - 1) % MaxCards] = w;
        }

        readonly Vector4[] flashAt = new Vector4[4], flashRgb = new Vector4[4];

        // The same lights as plain numbers, for shaders that do not go through the pipeline's lighting.
        void Flashes()
        {
            int n = 0;
            for (int i = 0; i < LightCount && n < 4; i++)
            {
                var l = lights[i];
                if (!l.enabled) continue;
                Vector3 p = l.transform.position;
                Color c = l.color.linear * l.intensity;
                flashAt[n] = new Vector4(p.x, p.y, p.z, 1f / (l.range * l.range));
                flashRgb[n++] = new Vector4(c.r, c.g, c.b, 0);
            }
            for (; n < 4; n++) flashRgb[n] = Vector4.zero;
            Shader.SetGlobalVectorArray("_HordeFlashAt", flashAt);
            Shader.SetGlobalVectorArray("_HordeFlash", flashRgb);
        }

        public void Clear()
        {
            for (int i = 0; i < cards.Length; i++) cards[i].live = false;
            for (int i = 0; i < bursts.Length; i++) bursts[i].live = false;
            for (int i = 0; i < LightCount; i++) { lights[i].enabled = false; lightLife[i] = 0; }
            scorchCount = 0;
            for (int i = 0; i < strikes.Length; i++) EndStrike(i);
            darkT = 99f;
            for (int i = 0; i < sides.Length; i++) sides[i].live = false;
        }

        public void Heat(Vector3 p, float radius, float life)
        {
            var c = New(new Vector3(p.x, p.y + 0.05f, p.z), life, Tile(Dot));
            c.kind = 3; c.lies = 2; c.r0 = radius * 0.8f; c.r1 = radius; c.glow = 1; c.c0 = Vector3.one * 1.1f; c.c1 = Vector3.one * 0.25f; c.a = 0.6f; c.thick = 1.2f; c.fadeIn = 0; c.fadeOut = 0.85f;
            Add(c);
        }

        // Dust driven out along the ground under a rotor.
        public void Wash(Vector3 p, Vector3 way)
        {
            Puff(p, way * R(7f, 12f) + Vector3.up * R(0.1f, 0.5f), 0.4f, R(1.2f, 2f), R(0.7f, 1.2f), Rgb(Palette.Dust, 0.6f), Rgb(Palette.Dust, 0.7f), 0.22f, 2.2f, 0f);
        }

        // A heavy round striking the street.
        public void Spark(Vector3 p)
        {
            for (int i = 0; i < 4; i++)
            {
                var c = New(p, R(0.12f, 0.3f), Tile(Streak));
                c.kind = 3; c.lies = 1; c.v = new Vector3(R(-7f, 7f), R(3f, 9f), R(-7f, 7f)); c.along = 0.02f; c.fall = 9.8f; c.r0 = 0.05f; c.r1 = 0.02f; c.glow = 1; c.c0 = new Vector3(7f, 4f, 1.4f); c.c1 = new Vector3(3f, 1f, 0.2f); c.thick = 2.5f; c.fadeIn = 0;
                Add(c);
            }
            Puff(p, Vector3.up * R(1f, 2.5f), 0.15f, R(0.6f, 1f), R(0.5f, 0.9f), Rgb(Palette.Dust, 0.6f), Rgb(Palette.Dust, 0.8f), 0.55f, 2f, 0.1f);
        }

        public void Ping(Vector3 p)
        {
            ping.position = new Vector3(p.x, 0.08f, p.z);
            ping.gameObject.SetActive(true);
            pingT = 0;
        }

        // ---- an airstrike seen coming (drawn only) ---------------------------------------------

        // A strike as the player sees it: a red flare and its smoke where the bombs are meant, two jets low over the
        // street with their shadows and contrails, and each bomb a pale streak for the last 0.3 s before it lands.
        // The game hands each of its bomb runs over every frame (its line, how many bombs, and when on the game's
        // clock the first falls) and the clock drawn part-way between ticks, so this stops when the game does.
        // Bombs land 1.5 m either way of where they are drawn falling: that jitter is the fight's dice, not read here.
        struct StrikeView
        {
            public object key;
            public Vector3 at, axis;
            public int bombs, dropped, voice;
            public float first, called, last, mark, trail;
            public bool live, flare;
        }

        readonly StrikeView[] strikes = new StrikeView[4];
        Mesh jetMesh;
        Material jetMat, jetShadowMat;
        // The jets are over the first bomb JetOver s before it lands; bombs land BombGap s and BombStep m apart.
        const float JetSpeed = 110f, JetHigh = 34f, JetOver = -0.45f, BombGap = 0.08f, BombStep = 6.2f, Fall = 0.3f, Wing = 11f, Behind = 14f;

        public void StrikeRun(object key, Vector3 at, Vector3 axis, int bombs, float first, float clock)
        {
            if (Bench.Blind || game == null) return;
            int free = -1;
            for (int i = 0; i < strikes.Length; i++)
            {
                if (strikes[i].live && strikes[i].key == key) { strikes[i].first = first; return; }
                if (!strikes[i].live && free < 0) free = i;
            }
            if (free < 0) return;
            axis.y = 0;
            axis = axis.sqrMagnitude > 1e-4f ? axis.normalized : Vector3.right;
            strikes[free] = new StrikeView { key = key, at = new Vector3(at.x, 0, at.z), axis = axis, bombs = Mathf.Max(1, bombs), first = first, called = clock, last = clock, voice = -1, live = true };
        }

        void EndStrike(int i)
        {
            if (!strikes[i].live) return;
            if (strikes[i].voice >= 0 && game != null && game.sfx != null) game.sfx.JetStop(strikes[i].voice);
            strikes[i] = default;
        }

        Vector3 JetAt(in StrikeView s, float t, float side, float behind)
        {
            float s0 = -(s.bombs - 1) * 0.5f * BombStep;
            return s.at + s.axis * (s0 + JetSpeed * (t - JetOver) - behind) + new Vector3(s.axis.z, 0, -s.axis.x) * side + Vector3.up * JetHigh;
        }

        public void DrawStrikes(float clock)
        {
            if (Bench.Blind || game == null) return;
            for (int i = 0; i < strikes.Length; i++)
            {
                if (!strikes[i].live) continue;
                ref StrikeView s = ref strikes[i];
                // The clock went back: a new run in the same scene. Whatever was in the air is gone.
                if (clock < s.called - 0.5f) { EndStrike(i); continue; }
                float t = clock - s.first, was = s.last - s.first, end = (s.bombs - 1) * BombGap;
                bool moving = clock > s.last + 1e-5f;
                s.last = clock;
                if (t > end + 3f) { EndStrike(i); continue; }
                float k = Far;

                // The marker, until the bombs fall.
                if (!s.flare) { s.flare = true; Flare(s.at, Mathf.Clamp(0.4f - t, 0.5f, 3f), k); }
                if (moving && t < 0.2f)
                {
                    s.mark = Mathf.Min(s.mark + (t - was) * 9f, 4f);
                    while (s.mark >= 1f) { s.mark -= 1f; MarkerSmoke(s.at, k); }
                }

                // The bombs, each in its last 0.3 s.
                float s0 = -(s.bombs - 1) * 0.5f * BombStep;
                while (s.dropped < s.bombs && t >= s.dropped * BombGap - Fall)
                {
                    float late = t - (s.dropped * BombGap - Fall);
                    Vector3 hit = s.at + s.axis * (s0 + s.dropped * BombStep);
                    s.dropped++;
                    if (late < Fall * 0.8f) BombStreak(hit, s.axis, late, k);
                }

                // The jets: heard coming before they are over, then seen with their shadows and their contrails.
                if (s.voice < 0 && t >= JetOver - 1.2f && t < JetOver + 0.6f) s.voice = game.sfx.JetStart();
                if (s.voice >= 0) game.sfx.JetMove(s.voice, JetAt(s, t, 0, 0), s.axis, moving);
                if (t < JetOver - 2.8f) continue;
                Quaternion turn = Quaternion.LookRotation(s.axis, Vector3.up);
                Vector3 sun = RenderSettings.sun != null ? -RenderSettings.sun.transform.forward : Vector3.up;
                Vector3 lean = sun.y > 0.05f ? new Vector3(sun.x, 0, sun.z) / sun.y * JetHigh : Vector3.zero;
                if (lean.sqrMagnitude > 64f) lean = lean.normalized * 8f;
                for (int j = 0; j < 2; j++)
                {
                    Vector3 p = JetAt(s, t, j * Wing, j * Behind);
                    Graphics.RenderMesh(new RenderParams(jetMat) { worldBounds = new Bounds(p, Vector3.one * 24f), shadowCastingMode = ShadowCastingMode.Off, receiveShadows = false }, jetMesh, 0, Matrix4x4.TRS(p, turn, Vector3.one));
                    Vector3 g = new Vector3(p.x - lean.x, 0.12f, p.z - lean.z);
                    Graphics.RenderMesh(new RenderParams(jetShadowMat) { worldBounds = new Bounds(g, Vector3.one * 24f), shadowCastingMode = ShadowCastingMode.Off, receiveShadows = false }, jetMesh, 0, Matrix4x4.TRS(g, turn, new Vector3(1.1f, 0.01f, 1.8f)));
                }
                if (!moving) continue;
                // A puff of contrail every 3 m behind each jet, laid where the jet was when it passed that point.
                s.trail = Mathf.Min(s.trail + (t - Mathf.Max(was, JetOver - 2.8f)) * JetSpeed / 3f, 40f);
                while (s.trail >= 1f)
                {
                    s.trail -= 1f;
                    float ago = s.trail * 3f / JetSpeed;
                    for (int j = 0; j < 2; j++) Contrail(JetAt(s, t - ago, j * Wing, j * Behind + 7.5f));
                }
            }
        }

        void Flare(Vector3 at, float life, float k)
        {
            var c = New(new Vector3(at.x, 0.3f, at.z), life, Tile(Dot));
            c.kind = 3; c.glow = 1; c.r0 = 0.55f * k; c.r1 = 0.75f * k; c.c0 = new Vector3(7f, 0.9f, 0.4f); c.c1 = new Vector3(5f, 0.5f, 0.2f); c.a = 0.9f; c.fadeIn = 0.05f; c.fadeOut = 0.85f;
            Add(c);
        }

        void MarkerSmoke(Vector3 at, float k)
        {
            Puff(new Vector3(at.x + R(-0.3f, 0.3f), 0.4f, at.z + R(-0.3f, 0.3f)), new Vector3(R(-0.3f, 0.3f), R(1.6f, 2.6f), R(-0.3f, 0.3f)), 0.3f, R(2f, 3f) * Mathf.Sqrt(k), R(2.2f, 3.2f),
                new Vector3(0.55f, 0.05f, 0.035f), new Vector3(0.42f, 0.16f, 0.14f), 0.75f, 0.9f, -0.3f);
        }

        // A bomb's last 0.3 s: a pale streak, carried on along the run, whose head lands where the bomb does.
        void BombStreak(Vector3 hit, Vector3 axis, float late, float k)
        {
            const float along = 7f;
            Vector3 from = hit + Vector3.up * 30f - axis * 18f, v = (hit - from) / Fall;
            var c = New(from + v * late - v.normalized * along * 0.5f, Fall - late, Tile(Streak));
            c.kind = 3; c.lies = 1; c.v = v; c.along = along; c.r0 = c.r1 = 0.22f * k; c.c0 = c.c1 = new Vector3(0.9f, 0.88f, 0.84f); c.a = 0.8f; c.fadeIn = 0.03f; c.fadeOut = 0.85f; c.thick = 1.5f;
            Add(c);
        }

        void Contrail(Vector3 p)
        {
            Puff(p, new Vector3(R(-0.2f, 0.2f), R(-0.1f, 0.2f), R(-0.2f, 0.2f)), 0.4f, R(1.6f, 2.2f), R(1.4f, 1.9f), Grey(0.9f), Grey(0.8f), 0.4f, 0.6f, 0f);
        }

        // A delta-winged jet seen from above, nose along +z, about 15 m long: one mesh, two-sided, lit from above.
        static Mesh JetMesh()
        {
            var v = new System.Collections.Generic.List<Vector3>();
            var tri = new System.Collections.Generic.List<int>();
            void Poly(float y, params Vector2[] p)
            {
                int b = v.Count;
                foreach (var q in p) v.Add(new Vector3(q.x, y, q.y));
                for (int i = 1; i + 1 < p.Length; i++) { tri.Add(b); tri.Add(b + i); tri.Add(b + i + 1); tri.Add(b); tri.Add(b + i + 1); tri.Add(b + i); }
            }
            for (int m = -1; m <= 1; m += 2)
            {
                Poly(0.15f, new Vector2(0.75f * m, 2.8f), new Vector2(5f * m, -3.4f), new Vector2(5f * m, -4.4f), new Vector2(0.85f * m, -4.6f));
                Poly(0.3f, new Vector2(0.85f * m, -5.2f), new Vector2(2.9f * m, -7.1f), new Vector2(2.9f * m, -7.7f), new Vector2(0.85f * m, -7f));
            }
            Poly(0.5f, new Vector2(0, 7.5f), new Vector2(0.75f, 4.5f), new Vector2(0.85f, -7f), new Vector2(-0.85f, -7f), new Vector2(-0.75f, 4.5f));
            int f = v.Count;
            v.Add(new Vector3(0, 0.5f, -4.4f)); v.Add(new Vector3(0, 3f, -7.3f)); v.Add(new Vector3(0, 0.5f, -7.3f));
            tri.Add(f); tri.Add(f + 1); tri.Add(f + 2); tri.Add(f); tri.Add(f + 2); tri.Add(f + 1);
            var n = new Vector3[v.Count];
            for (int i = 0; i < n.Length; i++) n[i] = Vector3.up;
            var mesh = new Mesh { name = "Jet" };
            mesh.SetVertices(v);
            mesh.normals = n;
            mesh.SetTriangles(tri, 0);
            mesh.RecalculateBounds();
            return mesh;
        }

        // ---- a wave coming (drawn only) --------------------------------------------------------

        // When a wave begins the screen's edges darken for a moment, and as each push sets off the edge on its side
        // breathes red for 3 s. Laid under the interface (first in its root, never picked), so nothing is covered.
        VisualElement veil, shade;
        readonly VisualElement[] edges = new VisualElement[4];   // left, right, top, bottom
        struct Side { public Vector3 at; public float t; public bool live; }
        readonly Side[] sides = new Side[6];
        float darkT = 99f;
        bool veilShown;
        const float SideFor = 3f, DarkFor = 2.6f;

        public void Dread() { if (!Bench.Blind) darkT = 0f; }

        public void DreadFrom(Vector3 at)
        {
            if (Bench.Blind) return;
            for (int i = 0; i < sides.Length; i++)
                if (!sides[i].live) { sides[i] = new Side { at = at, t = 0, live = true }; return; }
        }

        // Where on the screen's edge a point in the world lies: x from -1 (left) to 1, y from -1 (bottom) to 1,
        // the longer of the two 1; zero for a point near the middle of the view.
        public Vector2 EdgeOf(Vector3 at)
        {
            if (game == null || game.cam == null) return Vector2.zero;
            Vector3 vp = game.cam.WorldToViewportPoint(at);
            float dx = vp.x - 0.5f, dy = vp.y - 0.5f;
            if (vp.z < 0) { dx = -dx; dy = -dy; }
            float m = Mathf.Max(Mathf.Abs(dx), Mathf.Abs(dy));
            return m < 0.08f ? Vector2.zero : new Vector2(dx, dy) / m;
        }

        void DrawDread()
        {
            bool any = darkT < DarkFor;
            for (int i = 0; i < sides.Length; i++) any |= sides[i].live;
            if (!any || Ui.Root == null)
            {
                if (veilShown) { veil.style.display = DisplayStyle.None; veilShown = false; }
                return;
            }
            if (veil == null) MakeVeil();
            if (veil.parent != Ui.Root) Ui.Root.Insert(0, veil);
            if (!veilShown) { veil.style.display = DisplayStyle.Flex; veilShown = true; }
            float dt = Time.unscaledDeltaTime, l = 0, r = 0, up = 0, down = 0;
            for (int i = 0; i < sides.Length; i++)
            {
                if (!sides[i].live) continue;
                float t = sides[i].t += dt;
                if (t >= SideFor) { sides[i].live = false; continue; }
                float w = Smooth(0f, 0.35f, t) * (1f - Smooth(SideFor - 0.8f, SideFor, t)) * (0.6f + 0.4f * Mathf.Sin(t * 6.2832f * 1.1f));
                Vector2 e = EdgeOf(sides[i].at);
                if (e == Vector2.zero) { l = Mathf.Max(l, w * 0.4f); r = Mathf.Max(r, w * 0.4f); up = Mathf.Max(up, w * 0.4f); down = Mathf.Max(down, w * 0.4f); continue; }
                l = Mathf.Max(l, w * Mathf.Clamp01(-e.x)); r = Mathf.Max(r, w * Mathf.Clamp01(e.x));
                up = Mathf.Max(up, w * Mathf.Clamp01(e.y)); down = Mathf.Max(down, w * Mathf.Clamp01(-e.y));
            }
            if (darkT < DarkFor) darkT += dt;
            float dark = darkT < DarkFor ? Smooth(0f, 0.4f, darkT) * (1f - Smooth(DarkFor - 1.2f, DarkFor, darkT)) : 0f;
            shade.style.opacity = dark * 0.6f;
            edges[0].style.opacity = l * 0.9f;
            edges[1].style.opacity = r * 0.9f;
            edges[2].style.opacity = up * 0.9f;
            edges[3].style.opacity = down * 0.9f;
        }

        void MakeVeil()
        {
            veil = new VisualElement { name = "dread", pickingMode = PickingMode.Ignore };
            Pin(veil.style, 0, 0, 0, 0);
            shade = Layer(Vignette(), Color.black);
            Pin(shade.style, 0, 0, 0, 0);
            var red = new Color(0.72f, 0.02f, 0.015f);
            for (int i = 0; i < 4; i++)
            {
                edges[i] = Layer(Ramp(i), red);
                var s = edges[i].style;
                if (i < 2)
                {
                    Pin(s, i == 0 ? 0 : -1, i == 1 ? 0 : -1, 0, 0);
                    s.width = new Length(30, LengthUnit.Percent);
                }
                else
                {
                    Pin(s, 0, 0, i == 2 ? 0 : -1, i == 3 ? 0 : -1);
                    s.height = new Length(34, LengthUnit.Percent);
                }
            }
            veil.style.display = DisplayStyle.None;
        }

        VisualElement Layer(Texture2D tex, Color tint)
        {
            var e = new VisualElement { pickingMode = PickingMode.Ignore };
            e.style.backgroundImage = new StyleBackground(tex);
            e.style.unityBackgroundImageTintColor = tint;
            e.style.opacity = 0;
            veil.Add(e);
            return e;
        }

        // Absolute, with each edge at 0 or (for -1) left free.
        static void Pin(IStyle s, float left, float right, float top, float bottom)
        {
            s.position = Position.Absolute;
            s.left = left < 0 ? new StyleLength(StyleKeyword.Auto) : new StyleLength(left);
            s.right = right < 0 ? new StyleLength(StyleKeyword.Auto) : new StyleLength(right);
            s.top = top < 0 ? new StyleLength(StyleKeyword.Auto) : new StyleLength(top);
            s.bottom = bottom < 0 ? new StyleLength(StyleKeyword.Auto) : new StyleLength(bottom);
        }

        // Opaque at one edge (0 left, 1 right, 2 top, 3 bottom), falling away to nothing across the strip.
        static Texture2D Ramp(int edge)
        {
            const int n = 64;
            bool across = edge < 2;
            var t = new Texture2D(across ? n : 1, across ? 1 : n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            for (int i = 0; i < n; i++)
            {
                // Texture rows run bottom up; the strip's own edge is where the ramp is 1.
                float u = i / (n - 1f), from = edge == 0 || edge == 3 ? u : 1f - u;
                float a = Mathf.Pow(1f - from, 2.2f);
                if (across) t.SetPixel(i, 0, new Color(1, 1, 1, a)); else t.SetPixel(0, i, new Color(1, 1, 1, a));
            }
            t.Apply();
            return t;
        }

        static Texture2D Vignette()
        {
            const int n = 64;
            var t = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float dx = (x - 31.5f) / 31.5f, dy = (y - 31.5f) / 31.5f;
                    float d = Mathf.Sqrt(dx * dx + dy * dy) / 1.4142f;
                    t.SetPixel(x, y, new Color(1, 1, 1, Smooth(0.35f, 1f, d)));
                }
            t.Apply();
            return t;
        }

        // ---- every frame -----------------------------------------------------------------------

        static float Smooth(float a, float b, float x)
        {
            x = Mathf.Clamp01((x - a) / Mathf.Max(1e-5f, b - a));
            return x * x * (3f - 2f * x);
        }

        void DrawCards(float dt)
        {
            Vector3 eye = game.cam.transform.position;
            Vector3 sun = RenderSettings.sun != null ? -RenderSettings.sun.transform.forward : Vector3.up;
            int n = 0;
            for (int i = 0; i < MaxCards; i++)
            {
                if (!cards[i].live) continue;
                ref Card c = ref cards[i];
                if (c.wait > 0) { c.wait -= dt; continue; }
                c.age += dt;
                if (c.age >= c.life) { c.live = false; continue; }
                c.v.y -= c.fall * dt;
                if (c.drag > 0 || c.wind > 0)
                {
                    float slow = Mathf.Exp(-c.drag * dt);
                    Vector3 w = Wind * c.wind;
                    c.v.x = w.x + (c.v.x - w.x) * slow;
                    c.v.z = w.z + (c.v.z - w.z) * slow;
                    c.v.y *= slow;
                }
                c.p += c.v * dt;
                c.turn += c.spin * dt;
                if (c.lies == 1 && c.p.y < -0.2f) { c.live = false; continue; }
                far[n] = -(c.p - eye).sqrMagnitude;
                order[n++] = i;
            }
            live = n;
            if (n == 0) return;
            System.Array.Sort(far, order, 0, n);
            int q = 0;
            for (int k = 0; k < n; k++)
            {
                ref Card c = ref cards[order[k]];
                float u = c.age / c.life;
                float shows = c.a * (c.fadeIn > 0 ? Smooth(0, c.fadeIn, c.age) : 1f) * (1f - Smooth(c.fadeOut, 1f, u));
                if (shows <= 0.003f) continue;
                float r = c.r0 + (c.r1 - c.r0) * (1f - Mathf.Pow(1f - u, c.swell));
                Vector3 toEye = eye - c.p;
                float dist = toEye.magnitude;
                Vector3 e = toEye / Mathf.Max(dist, 1e-4f), right, up, mid = c.p;
                if (c.lies == 1)
                {
                    float len = c.along > 0.1f ? c.along * 0.5f : Mathf.Max(c.along * c.v.magnitude, r * 2f) * 0.5f;
                    up = c.v.normalized * len;
                    right = Vector3.Cross(up, e).normalized * r;
                }
                else if (c.lies == 2)
                {
                    float cs = Mathf.Cos(c.turn), sn = Mathf.Sin(c.turn);
                    right = new Vector3(cs, 0, sn) * r;
                    up = new Vector3(-sn, 0, cs) * r;
                }
                else if (c.lies == 3)
                {
                    // Stands on its foot; looked at from above it leans back just far enough not to thin to a line.
                    Vector3 stand = Vector3.up;
                    float along = e.y;
                    const float steep = 0.62f;
                    if (along > steep)
                    {
                        Vector3 across = Vector3.up - e * along + new Vector3(Mathf.Cos(c.own * 31.4f), 0, Mathf.Sin(c.own * 31.4f)) * 0.22f;
                        across = (across - e * Vector3.Dot(across, e)).normalized;
                        stand = e * steep + across * Mathf.Sqrt(1f - steep * steep);
                    }
                    right = Vector3.Cross(stand, e).normalized * r;
                    up = stand * (r * c.tall);
                    mid += up * 0.85f;
                }
                else
                {
                    Vector3 rf = Mathf.Abs(e.y) > 0.98f ? Vector3.right : Vector3.up;
                    Vector3 r0 = Vector3.Cross(rf, e).normalized, u0 = Vector3.Cross(e, r0);
                    float cs = Mathf.Cos(c.turn), sn = Mathf.Sin(c.turn);
                    right = (r0 * cs + u0 * sn) * r;
                    up = (u0 * cs - r0 * sn) * (r * c.tall);
                }
                if (c.lies != 2) shows *= Smooth(0.3f * r, 0.3f * r + Mathf.Max(0.7f, 0.6f * r), dist);
                Vector3 col = Vector3.Lerp(c.c0, c.c1, u);
                var tint = new Vector4(col.x, col.y, col.z, shows);
                float heat = c.kind == 1 ? c.heat1 + (c.heat0 - c.heat1) * Mathf.Pow(1f - u, 1.6f) : c.heat1 > 0 ? c.heat0 * Mathf.Exp(-c.age / c.heat1) : 0f;
                var kind = new Vector4(c.kind, c.glow, heat, c.own);
                float hw = right.magnitude, hh = up.magnitude;
                for (int j = 0; j < 4; j++)
                {
                    float x = j == 0 || j == 1 ? -1 : 1, y = j == 0 || j == 3 ? -1 : 1;
                    Vector3 off = right * x + up * y, w = mid + off;
                    float m = off.magnitude;
                    Vector3 way = m > 1e-4f ? off / m : Vector3.up;
                    float lit = c.lies == 2 ? 1f : 0.8f + 0.22f * way.y + 0.3f * Mathf.Max(0, Vector3.Dot(way, sun));
                    verts[q * 4 + j] = new Vtx
                    {
                        pos = w, on = new Vector4(x, y, hw, hh), rect = c.rect, tint = tint, kind = kind,
                        more = new Vector4(c.thick, c.heart, lit, c.floor < -999f ? 1f : (w.y - c.floor) / c.soft)
                    };
                }
                q++;
            }
            if (q == 0) return;
            cardMesh.SetVertexBufferData(verts, 0, 0, q * 4, 0, MeshUpdateFlags.DontRecalculateBounds | MeshUpdateFlags.DontValidateIndices | MeshUpdateFlags.DontNotifyMeshUsers);
            cardMesh.SetSubMesh(0, new SubMeshDescriptor(0, q * 6) { bounds = world, vertexCount = q * 4 }, MeshUpdateFlags.DontRecalculateBounds | MeshUpdateFlags.DontValidateIndices);
            Graphics.RenderMesh(new RenderParams(cardMat) { worldBounds = world, shadowCastingMode = ShadowCastingMode.Off, receiveShadows = false }, cardMesh, 0, Matrix4x4.identity);
        }

        void LateUpdate()
        {
            if (Bench.Blind) return;
            if (game == null) return;
            float dt = Time.deltaTime;
            DrawCards(dt);
            for (int i = 0; i < MaxBursts; i++)
            {
                if (!bursts[i].live) continue;
                bursts[i].t += dt;
                float t = bursts[i].t;
                // It lies a few seconds, then sinks into the ground. Earth-brown and lit, not black: black clods read as
                // holes in the picture round the men.
                float sink = Mathf.Max(0, t - 4f) * 0.09f;
                if (t > 7.5f) { bursts[i].live = false; continue; }
                block.SetVector("_Clock", new Vector4(t, bursts[i].size, bursts[i].turn, sink));
                block.SetColor("_Top", new Color(0.46f, 0.39f, 0.31f));
                Graphics.RenderMesh(new RenderParams(burstMat) { worldBounds = new Bounds(bursts[i].p, Vector3.one * 40f), matProps = block, shadowCastingMode = ShadowCastingMode.Off, receiveShadows = true }, burstMesh, 0, Matrix4x4.Translate(bursts[i].p));
            }

            hitsShown = missesShown = 0;
            DrawDread();

            if (scorchCount > 0)
                Graphics.RenderMeshInstanced(new RenderParams(scorchMat) { worldBounds = world, shadowCastingMode = ShadowCastingMode.Off, receiveShadows = true }, splat, 0, scorch, scorchCount, 0);

            Flashes();
            for (int i = 0; i < LightCount; i++)
            {
                if (!lights[i].enabled) continue;
                lightLife[i] -= dt;
                if (lightLife[i] <= 0) { lights[i].enabled = false; continue; }
                lights[i].intensity = lightPeak[i] * (lightLife[i] / lightDur[i]);
            }
            if (pingT < 1f)
            {
                pingT += dt / 0.45f;
                float k = Ease.OutCubic(Mathf.Clamp01(pingT));
                float s = Mathf.Lerp(2.4f, 0.5f, k);
                ping.localScale = new Vector3(s, 1, s);
                if (pingT >= 1f) ping.gameObject.SetActive(false);
            }
        }
    }

    public static class Ease
    {
        public static float OutCubic(float t) { t = 1f - t; return 1f - t * t * t; }

        public static float OutBack(float t)
        {
            const float c1 = 1.70158f, c3 = c1 + 1f;
            float u = t - 1f;
            return 1f + c3 * u * u * u + c1 * u * u;
        }

        public static System.Collections.IEnumerator Tween(float duration, System.Action<float> apply, System.Func<float, float> ease, bool unscaled = true)
        {
            for (float t = 0f; t < 1f; t += (unscaled ? Time.unscaledDeltaTime : Time.deltaTime) / duration)
            {
                apply(ease(t));
                yield return null;
            }
            apply(1f);
        }
    }

    // Draws a thing that moves in the tick (30 a second) smoothly on a faster screen. The root transform is where
    // the simulation has it, and everything that reads a position for the fight reads the root. What is drawn hangs
    // under `view`, a child that each frame is put part-way from where the root stood when the last tick began to
    // where that tick left it. During a tick the view sits on the root, so parts placed in world space land right.
    public class Smooth
    {
        // Further than this in one tick is a placement (onto a roof, out of a door), not a movement: no streak.
        const float Jump = 4f;
        readonly Transform root, view;
        Vector3 from;
        Quaternion turn;
        bool off;

        public Smooth(Transform root, Transform view)
        {
            this.root = root;
            this.view = view;
            from = root.position;
            turn = root.rotation;
        }

        // The start of a tick, before anything moves.
        public void Keep()
        {
            Rest();
            from = root.position;
            turn = root.rotation;
        }

        // Back on the root.
        public void Rest()
        {
            if (!off) return;
            off = false;
            view.localPosition = Vector3.zero;
            view.localRotation = Quaternion.identity;
        }

        // A frame: a of the way (0 to 1) from the last tick's start to its end.
        public void Draw(float a)
        {
            Vector3 p = root.position;
            Quaternion r = root.rotation;
            if (a >= 1f || p == from && r == turn || (p - from).sqrMagnitude > Jump * Jump) { Rest(); return; }
            off = true;
            view.SetPositionAndRotation(Vector3.Lerp(from, p, a), Quaternion.Slerp(turn, r, a));
        }
    }
}
