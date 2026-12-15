using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace Horde.EditorTools
{
    // INVASION: the machines' bodies, built here from boxes, prisms and balls, each part bound rigidly to one bone of
    // the crowd's 24-bone skeleton in the bind pose of a baked body. Each robot keeps that body's matrix texture, so
    // every walk, run, attack, hit and death clip baked for the crowd drives it unchanged, at no cost.
    //
    // Where the joints are is read from the source mesh itself: the pivot between a bone and its parent is the
    // centre of the vertices weighted to both. Ends (head top, finger tips, toe tips) are the furthest vertices.
    //
    // Horde > Build Robots (and the end of Horde > Import Crowd) rewrites Assets/Crowd/Robot and the crowd library:
    // the nine baked bodies become machines and two more bodies are added on their skeletons (rifle, rugger).
    // Horde > Robot Preview renders them all to Builds/robots.png (batch mode without -nographics).
    public static class RobotBodies
    {
        const string Out = "Assets/Crowd/Robot", LibPath = "Assets/Resources/Crowd/Library.asset", GenDir = "Assets/Crowd/Gen";

        // Joints (Tools/crowd/rig.py JOINTS).
        const int Hips = 0, Spine02 = 1, Spine01 = 2, Spine = 3, Neck = 4, Head = 5,
            LShoulder = 8, LArm = 9, LFore = 10, LHand = 11, RShoulder = 12, RArm = 13, RFore = 14, RHand = 15,
            LUpLeg = 16, LLeg = 17, LFoot = 18, LToe = 19, RUpLeg = 20, RLeg = 21, RFoot = 22, RToe = 23;
        static readonly int[] Parent = { -1, 0, 1, 2, 3, 4, 5, 5, 3, 8, 9, 10, 3, 12, 13, 14, 0, 16, 17, 18, 0, 20, 21, 22 };

        // The swatches of the atlas (8 x 8 cells of 8 px). Alpha 0 marks a part that glows (Crowd.shader _CrowdGlow).
        const int Chrome = 0, Gun = 1, Dark = 2, Red = 3, Orange = 4, Armor = 5, Hazard = 6, Blue = 7, Rust = 8, White = 9, Steel = 10;
        static readonly Color[] Swatch =
        {
            new Color(0.84f, 0.89f, 0.95f, 0.75f), new Color(0.25f, 0.26f, 0.29f, 1), new Color(0.085f, 0.085f, 0.095f, 1),
            new Color(1f, 0.09f, 0.05f, 0), new Color(1f, 0.55f, 0.12f, 0), new Color(0.43f, 0.49f, 0.57f, 0.75f),
            new Color(0.82f, 0.62f, 0.10f, 1), new Color(0.25f, 0.6f, 1f, 0), new Color(0.40f, 0.25f, 0.16f, 1),
            new Color(0.84f, 0.84f, 0.82f, 1), new Color(0.62f, 0.68f, 0.75f, 0.75f),
        };

        enum Design { Drone, Rifle, Plated, Uplink, Mooner, Rugger, Whale }

        struct Plan { public string name, src, kind; public Design design; public float limbs, torso; }

        static readonly Plan[] Plans =
        {
            new Plan { name = "office", src = "office", kind = "zombie", design = Design.Drone, limbs = 1f, torso = 1f },
            new Plan { name = "woman", src = "woman", kind = "zombie", design = Design.Drone, limbs = 0.85f, torso = 0.9f },
            new Plan { name = "nurse", src = "nurse", kind = "zombie", design = Design.Drone, limbs = 0.9f, torso = 0.95f },
            new Plan { name = "teen", src = "teen", kind = "zombie", design = Design.Drone, limbs = 0.85f, torso = 0.92f },
            new Plan { name = "hoodie", src = "hoodie", kind = "zombie", design = Design.Drone, limbs = 1.1f, torso = 1.05f },
            new Plan { name = "police", src = "police", kind = "special", design = Design.Plated, limbs = 1.15f, torso = 1.1f },
            new Plan { name = "patient", src = "patient", kind = "special", design = Design.Uplink, limbs = 0.8f, torso = 0.85f },
            new Plan { name = "worker", src = "worker", kind = "special", design = Design.Mooner, limbs = 1.35f, torso = 1.2f },
            new Plan { name = "big", src = "big", kind = "special", design = Design.Whale, limbs = 1.6f, torso = 1.5f },
            new Plan { name = "rifle", src = "office", kind = "gunner", design = Design.Rifle, limbs = 1f, torso = 1f },
            new Plan { name = "rugger", src = "big", kind = "special", design = Design.Rugger, limbs = 1.1f, torso = 1.2f },
        };

        [MenuItem("Horde/Build Robots")]
        public static void Build()
        {
            var lib = AssetDatabase.LoadAssetAtPath<CrowdLibrary>(LibPath);
            if (lib == null) { Debug.LogError("Robots: no crowd library at " + LibPath + ". Run Horde > Import Crowd."); return; }
            if (!AssetDatabase.IsValidFolder(Out)) { Directory.CreateDirectory(Out); AssetDatabase.Refresh(); }
            var atlas = Atlas();

            // The library as imported: bodies by name (robot bodies added before are dropped and made again).
            var byName = new Dictionary<string, CrowdBody>();
            var keep = new List<CrowdBody>();
            foreach (var b in lib.bodies)
            {
                bool added = System.Array.Exists(Plans, p => p.name == b.name && p.name != p.src);
                if (added) continue;
                byName[b.name] = b;
                keep.Add(b);
            }

            foreach (var plan in Plans)
            {
                if (!byName.TryGetValue(plan.src, out var src)) { Debug.LogWarning("Robots: no body " + plan.src); continue; }
                var source = AssetDatabase.LoadAssetAtPath<Mesh>(GenDir + "/" + plan.src + "_lod0.asset");
                if (source == null) { Debug.LogWarning("Robots: no mesh for " + plan.src); continue; }
                var rig = Rig.From(source, src.height);
                CrowdBody body;
                if (plan.name == plan.src) body = src;
                else
                {
                    body = new CrowdBody { name = plan.name, height = src.height, anim = src.anim, hands = src.hands };
                    keep.Add(body);
                }
                body.kind = plan.kind;
                body.albedo = atlas;
                int n = 3;
                var lods = new Mesh[n];
                var mats = new Material[n];
                for (int k = 0; k < n; k++)
                {
                    var g = new Geo(2 - k);
                    Make(plan, rig, g);
                    var mesh = g.ToMesh(plan.name + "_robot" + k);
                    string mp = Out + "/" + mesh.name + ".asset";
                    if (File.Exists(mp)) AssetDatabase.DeleteAsset(mp);
                    AssetDatabase.CreateAsset(mesh, mp);
                    lods[k] = mesh;
                    var orig = src.mats != null && src.mats.Length > k ? src.mats[k] : src.mats[src.mats.Length - 1];
                    var mat = new Material(orig) { name = plan.name + "_robot" + k, enableInstancing = true };
                    mat.SetTexture("_BaseMap", atlas);
                    mat.SetTexture("_CrowdAnimTex", src.anim);
                    mat.SetFloat("_CrowdDull", 0f);
                    mat.SetFloat("_CrowdGlow", 1f);
                    mat.SetFloat("_Smoothness", 0.45f);
                    string matp = Out + "/" + mat.name + ".mat";
                    if (File.Exists(matp)) AssetDatabase.DeleteAsset(matp);
                    AssetDatabase.CreateAsset(mat, matp);
                    mats[k] = mat;
                }
                body.lods = lods;
                body.mats = mats;
            }
            lib.bodies = keep.ToArray();
            EditorUtility.SetDirty(lib);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log("Robots: " + lib.bodies.Length + " bodies built into " + Out);
        }

        // ---- the atlas ---------------------------------------------------------------------------------------

        static Texture2D Atlas()
        {
            string path = Out + "/robot_atlas.asset";
            var tex = new Texture2D(64, 64, TextureFormat.RGBA32, false, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp, name = "robot_atlas" };
            var px = new Color[64 * 64];
            for (int i = 0; i < px.Length; i++) px[i] = Swatch[Dark];
            for (int s = 0; s < Swatch.Length; s++)
            {
                int cx = s % 8 * 8, cy = s / 8 * 8;
                for (int y = 0; y < 8; y++) for (int x = 0; x < 8; x++) px[(cy + y) * 64 + cx + x] = Swatch[s];
            }
            tex.SetPixels(px);
            tex.Apply(false, false);
            var old = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
            if (old != null) { EditorUtility.CopySerialized(tex, old); EditorUtility.SetDirty(old); return old; }
            AssetDatabase.CreateAsset(tex, path);
            return tex;
        }

        static Vector2 UvOf(int s) { return new Vector2((s % 8 * 8 + 4) / 64f, (s / 8 * 8 + 4) / 64f); }

        // ---- where the joints are -----------------------------------------------------------------------------

        class Rig
        {
            public Vector3[] J = new Vector3[24];
            public Vector3 headTop, handL, handR, toeL, toeR, F, S, U = Vector3.up;
            public float k;

            public static Rig From(Mesh m, float height)
            {
                var r = new Rig { k = height / 1.78f };
                var v = m.vertices;
                var bones = new List<Vector4>(); var wts = new List<Vector4>();
                m.GetUVs(1, bones); m.GetUVs(2, wts);
                var acc = new Vector3[24]; var sum = new float[24];
                var cen = new Vector3[24]; var cn = new int[24];
                for (int i = 0; i < v.Length; i++)
                {
                    Vector4 b = bones[i], w = wts[i];
                    int top = (int)b.x;
                    cen[top] += v[i]; cn[top]++;
                    for (int a = 0; a < 4; a++)
                        for (int c = 0; c < 4; c++)
                        {
                            if (a == c) continue;
                            int ja = (int)b[a], jc = (int)b[c];
                            if (ja < 0 || ja >= 24 || jc < 0 || jc >= 24 || Parent[jc] != ja) continue;
                            float s = Mathf.Min(w[a], w[c]);
                            if (s <= 0.02f) continue;
                            acc[jc] += v[i] * s; sum[jc] += s;
                        }
                }
                for (int j = 0; j < 24; j++) if (cn[j] > 0) cen[j] /= cn[j];
                for (int j = 1; j < 24; j++)
                {
                    if (sum[j] > 1e-3f) r.J[j] = acc[j] / sum[j];
                    else if (cn[j] > 0 && Parent[j] >= 0 && cn[Parent[j]] > 0) r.J[j] = (cen[j] + cen[Parent[j]]) * 0.5f;
                    else if (Parent[j] >= 0) r.J[j] = r.J[Parent[j]];
                }
                r.J[0] = (r.J[LUpLeg] + r.J[RUpLeg]) * 0.5f * 0.5f + r.J[Spine02] * 0.5f;
                // Forward: the way the feet point.
                Vector3 f = (r.J[LToe] - r.J[LFoot]) + (r.J[RToe] - r.J[RFoot]);
                f.y = 0;
                r.F = f.sqrMagnitude > 1e-4f ? f.normalized : Vector3.forward;
                r.S = Vector3.Cross(Vector3.up, r.F);
                r.headTop = Furthest(v, bones, Head, r.J[Head], Vector3.up, r.J[Head] + Vector3.up * 0.22f * r.k);
                r.handL = Furthest(v, bones, LHand, r.J[LHand], (r.J[LHand] - r.J[LFore]).normalized, r.J[LHand] + (r.J[LHand] - r.J[LFore]).normalized * 0.16f * r.k);
                r.handR = Furthest(v, bones, RHand, r.J[RHand], (r.J[RHand] - r.J[RFore]).normalized, r.J[RHand] + (r.J[RHand] - r.J[RFore]).normalized * 0.16f * r.k);
                r.toeL = Furthest(v, bones, LToe, r.J[LToe], r.F, r.J[LToe] + r.F * 0.07f * r.k);
                r.toeR = Furthest(v, bones, RToe, r.J[RToe], r.F, r.J[RToe] + r.F * 0.07f * r.k);
                return r;
            }

            // The vertex of bone j furthest from `from` along dir (or the fallback if the bone has none).
            static Vector3 Furthest(Vector3[] v, List<Vector4> bones, int j, Vector3 from, Vector3 dir, Vector3 fallback)
            {
                float best = 0.01f; Vector3 at = fallback; bool any = false;
                for (int i = 0; i < v.Length; i++)
                {
                    if ((int)bones[i].x != j) continue;
                    float d = Vector3.Dot(v[i] - from, dir);
                    if (d > best) { best = d; any = true; }
                }
                return any ? from + dir * best : fallback;
            }
        }

        // ---- geometry ---------------------------------------------------------------------------------------

        class Geo
        {
            readonly List<Vector3> v = new List<Vector3>(), n = new List<Vector3>();
            readonly List<Vector2> uv = new List<Vector2>();
            readonly List<Vector4> bw = new List<Vector4>(), ww = new List<Vector4>();
            readonly List<int> t = new List<int>();
            public readonly int detail;   // 2: every part, 1: no fine detail, 0: the main parts only
            public Rig rig;
            public Geo(int detail) { this.detail = detail; }

            void Face(Vector3 a, Vector3 b, Vector3 c, Vector3 d, int bone, int sw)
            {
                Vector3 nn = Vector3.Cross(b - a, c - a).normalized;
                int o = v.Count;
                v.Add(a); v.Add(b); v.Add(c); v.Add(d);
                for (int i = 0; i < 4; i++) { n.Add(nn); uv.Add(UvOf(sw)); bw.Add(new Vector4(bone, bone, bone, bone)); ww.Add(new Vector4(1, 0, 0, 0)); }
                t.Add(o); t.Add(o + 1); t.Add(o + 2); t.Add(o); t.Add(o + 2); t.Add(o + 3);
            }

            void Tri(Vector3 a, Vector3 b, Vector3 c, int bone, int sw)
            {
                Vector3 nn = Vector3.Cross(b - a, c - a).normalized;
                int o = v.Count;
                v.Add(a); v.Add(b); v.Add(c);
                for (int i = 0; i < 3; i++) { n.Add(nn); uv.Add(UvOf(sw)); bw.Add(new Vector4(bone, bone, bone, bone)); ww.Add(new Vector4(1, 0, 0, 0)); }
                t.Add(o); t.Add(o + 1); t.Add(o + 2);
            }

            // Revolved parts share normals around each ring but keep crisp edges at the collars.
            public void Turn(int bone, Vector3 a, Vector3 b, float ra, float rb, int sw, int sides = 14)
            {
                Vector3 axis = b-a;
                if (axis.sqrMagnitude < 1e-9f) return;
                Vector3 dir = axis.normalized;
                Vector3 x = Vector3.Cross(dir, Mathf.Abs(dir.y) > .9f ? Vector3.forward : Vector3.up).normalized;
                Vector3 y = Vector3.Cross(dir, x);
                Vector3 slope = dir * ((ra-rb)/axis.magnitude);
                int start = v.Count;
                for (int i = 0; i < sides; i++)
                {
                    float angle = i * (2f*Mathf.PI/sides);
                    Vector3 ray = x*Mathf.Cos(angle) + y*Mathf.Sin(angle);
                    for (int j = 0; j < 2; j++)
                    {
                        v.Add(j == 0 ? a+ray*ra : b+ray*rb);
                        n.Add((ray+slope).normalized);
                        uv.Add(UvOf(sw));
                        bw.Add(new Vector4(bone,bone,bone,bone));
                        ww.Add(new Vector4(1,0,0,0));
                    }
                    int l = start+i*2, r = start+((i+1)%sides)*2;
                    t.Add(l); t.Add(r); t.Add(r+1);
                    t.Add(l); t.Add(r+1); t.Add(l+1);
                }
            }

            // Elliptical cross sections. The bevels catch the horizon as the head turns.
            public void Shell(int bone, Vector3 a, Vector3 b, float w0, float d0, float w1, float d1, int sw)
            {
                int count = detail == 2 ? 24 : detail == 1 ? 8 : 6;
                Vector3 Rim(int i, float w, float depth)
                {
                    float angle = (i + .5f) * (2f * Mathf.PI / count);
                    return rig.F * (Mathf.Cos(angle) * depth) + rig.S * (Mathf.Sin(angle) * w);
                }
                for (int i = 0; i < count; i++)
                {
                    Vector3 l = a + Rim(i, w0, d0), r = a + Rim(i + 1, w0, d0);
                    Vector3 u = b + Rim(i, w1, d1), v = b + Rim(i + 1, w1, d1);
                    Face(l, r, v, u, bone, sw);
                    if (detail == 2)
                    {
                        Vector3 slope = Vector3.up * ((w0-w1)/Mathf.Max(.001f,b.y-a.y));
                        int first = n.Count-4;
                        n[first] = n[first+3] = ((l-a).normalized+slope).normalized;
                        n[first+1] = n[first+2] = ((r-a).normalized+slope).normalized;
                    }
                    if (w1 < w0) Tri(b, u, v, bone, sw);
                    else Tri(a, r, l, bone, sw);
                }
            }

            // A box with axes x, y, z (full lengths) about c.
            public void Box(int bone, Vector3 c, Vector3 x, Vector3 y, Vector3 z, int sw, int det = 0)
            {
                if (det > detail) return;
                x *= 0.5f; y *= 0.5f; z *= 0.5f;
                Vector3 p000 = c - x - y - z, p100 = c + x - y - z, p010 = c - x + y - z, p110 = c + x + y - z;
                Vector3 p001 = c - x - y + z, p101 = c + x - y + z, p011 = c - x + y + z, p111 = c + x + y + z;
                bool flip = Vector3.Dot(Vector3.Cross(x, y), z) < 0;
                if (flip) { x = -x; p000 = c - x - y - z; p100 = c + x - y - z; p010 = c - x + y - z; p110 = c + x + y - z; p001 = c - x - y + z; p101 = c + x - y + z; p011 = c - x + y + z; p111 = c + x + y + z; }
                Face(p001, p101, p111, p011, bone, sw);   // +z
                Face(p100, p000, p010, p110, bone, sw);   // -z
                Face(p101, p100, p110, p111, bone, sw);   // +x
                Face(p000, p001, p011, p010, bone, sw);   // -x
                Face(p011, p111, p110, p010, bone, sw);   // +y
                Face(p000, p100, p101, p001, bone, sw);   // -y
            }

            // A prism of `sides` sides from a to b, radius r.
            public void Prism(int bone, Vector3 a, Vector3 b, float r, int sides, int sw, int det = 0, bool caps = true)
            {
                if (det > detail) return;
                if (detail == 0) sides = Mathf.Min(sides, 4);
                if (detail == 2)
                {
                    sides = Mathf.Max(10, sides);
                    Turn(bone, a, b, r, r, sw, sides);
                    if (!caps) return;
                    Vector3 lip = (b-a).normalized * Mathf.Min(r*.09f, (b-a).magnitude*.16f);
                    Turn(bone, a-lip, a, r*.86f, r, sw, sides);
                    Turn(bone, b, b+lip, r, r*.86f, sw, sides);
                    a -= lip; b += lip; r *= .86f;
                }
                Vector3 ax = b - a;
                if (ax.sqrMagnitude < 1e-8f) return;
                Vector3 dir = ax.normalized;
                Vector3 p = Vector3.Cross(dir, Mathf.Abs(dir.y) < 0.9f ? Vector3.up : Vector3.forward).normalized, q = Vector3.Cross(dir, p);
                var ra = new Vector3[sides]; var rb = new Vector3[sides];
                for (int i = 0; i < sides; i++)
                {
                    float an = (i + 0.5f) / sides * Mathf.PI * 2f;
                    Vector3 o = (p * Mathf.Cos(an) + q * Mathf.Sin(an)) * r;
                    ra[i] = a + o; rb[i] = b + o;
                }
                for (int i = 0; i < sides; i++)
                {
                    int j = (i + 1) % sides;
                    if (detail < 2) Face(ra[i], ra[j], rb[j], rb[i], bone, sw);
                }
                if (!caps) return;
                for (int i = 1; i < sides - 1; i++) { Tri(rb[0], rb[i], rb[i + 1], bone, sw); Tri(ra[0], ra[i + 1], ra[i], bone, sw); }
            }

            // A ball (octahedron) of radius r.
            public void Ball(int bone, Vector3 c, float r, int sw, int det = 0)
            {
                if (det > detail) return;
                Vector3 X = Vector3.right * r, Y = Vector3.up * r, Z = Vector3.forward * r;
                Vector3[] e = { X, Z, -X, -Z };
                for (int i = 0; i < 4; i++)
                {
                    Vector3 a = e[i], b = e[(i + 1) % 4];
                    Tri(c + Y, c + b, c + a, bone, sw);
                    Tri(c - Y, c + a, c + b, bone, sw);
                }
            }

            // A box along the segment a-b: w across (side), d deep (forward), extended past each end.
            public void Seg(int bone, Vector3 a, Vector3 b, float w, float d, int sw, int det = 0, float ext0 = 0f, float ext1 = 0f, Vector3 shift = default)
            {
                if (det > detail) return;
                Vector3 ax = b - a;
                float len = ax.magnitude;
                if (len < 1e-4f) return;
                Vector3 dir = ax / len;
                Vector3 fwd = rig.F - dir * Vector3.Dot(rig.F, dir);
                if (fwd.sqrMagnitude < 0.04f) fwd = Vector3.up - dir * Vector3.Dot(Vector3.up, dir);
                fwd.Normalize();
                Vector3 side = Vector3.Cross(dir, fwd);
                a -= dir * ext0; b += dir * ext1;
                Box(bone, (a + b) * 0.5f + shift, side * w, dir * (len + ext0 + ext1), fwd * d, sw, det);
            }

            // The frame of a segment: its direction, its forward and its side.
            public void Frame(Vector3 a, Vector3 b, out Vector3 dir, out Vector3 fwd, out Vector3 side)
            {
                dir = (b - a).normalized;
                fwd = rig.F - dir * Vector3.Dot(rig.F, dir);
                if (fwd.sqrMagnitude < 0.04f) fwd = Vector3.up - dir * Vector3.Dot(Vector3.up, dir);
                fwd.Normalize();
                side = Vector3.Cross(dir, fwd);
            }

            public Mesh ToMesh(string name)
            {
                var m = new Mesh { name = name };
                if (v.Count > 65000) m.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
                m.SetVertices(v); m.SetNormals(n); m.SetUVs(0, uv); m.SetUVs(1, bw); m.SetUVs(2, ww);
                m.SetTriangles(t, 0);
                m.RecalculateBounds();
                var bb = m.bounds;
                bb.Expand(new Vector3(1.5f, 0.6f, 1.5f));
                m.bounds = bb;
                return m;
            }
        }

        // ---- the designs ---------------------------------------------------------------------------------------

        static void Make(Plan plan, Rig r, Geo g)
        {
            g.rig = r;
            float k = r.k, th = plan.limbs * k, tw = plan.torso * k;
            Vector3[] J = r.J;
            Vector3 F = r.F, S = r.S, U = Vector3.up;
            var d = plan.design;
            bool heavy = d == Design.Whale || d == Design.Mooner;
            int skin = d == Design.Plated || d == Design.Rifle ? Steel : Chrome;

            // Pelvis.
            g.Shell(Hips, J[Hips]-U*.06f*k, J[Hips]+U*.077f*k, .113f*tw, .078f*tw, .158f*tw, .095f*tw, Gun);
            g.Box(Hips, J[Hips] + F * 0.085f * tw - U * 0.03f * k, S * 0.15f * tw, U * 0.10f * k, F * 0.04f * k, skin, 1);

            if (g.detail == 2)
            {
                Vector3 low = J[Spine02], high = J[Spine01];
                for (int i = 0; i < 5; i++)
                {
                    Vector3 a = Vector3.Lerp(low, high, i*.2f);
                    g.Prism(Spine02, a, a+(high-low)*.11f, .06f*tw, 12, i%2 == 0 ? Chrome : Gun);
                }
                for (int sign = -1; sign <= 1; sign += 2)
                {
                    Vector3 hip = J[Hips]+S*sign*.117f*tw;
                    g.Prism(Hips, hip, hip+F*.098f*tw, .061f*tw, 14, Steel);
                    g.Prism(Hips, hip+F*.098f*tw, hip+F*.106f*tw, .043f*tw, 12, Gun);
                    g.Prism(Hips, hip+F*.106f*tw, hip+F*.115f*tw, .023f*tw, 8, Chrome);
                    Vector3 anchor = low+S*sign*.108f*tw;
                    g.Prism(Spine02, anchor, high+S*sign*.07f*tw, .014f*k, 8, Steel);
                }
            }
            // Spine and chest.
            if (d == Design.Rugger)
            {
                // A reactor drum: hazard yellow, a hot window in front, a cage of bars.
                Vector3 lo = J[Spine02] - U * 0.02f * k, hi = J[Neck] - U * 0.04f * k;
                g.Prism(Spine01, lo, hi, 0.24f * tw, 8, Hazard);
                g.Box(Spine01, (lo + hi) * 0.5f + F * 0.23f * tw, S * 0.16f * tw, (hi - lo) * 0.6f, F * 0.04f * k, Orange);
                for (int i = 0; i < 4; i++) g.Box(Spine01, (lo + hi) * 0.5f + F * 0.255f * tw + S * (-0.06f + 0.04f * i) * tw, S * 0.012f * k, (hi - lo) * 0.65f, F * 0.02f * k, Dark, 1);
                g.Prism(Spine, hi, hi + U * 0.05f * k, 0.18f * tw, 8, Dark, 1);
                g.Prism(Spine02, lo - U * 0.03f * k, lo, 0.2f * tw, 8, Dark, 1);
                for (int i = 0; i < 3; i++) g.Prism(Spine, hi + S * (-0.08f + 0.08f * i) * tw, hi + S * (-0.08f + 0.08f * i) * tw + U * 0.12f * k, 0.025f * k, 6, Steel, 2);
            }
            else
            {
                g.Prism(Spine02, J[Spine02], J[Spine01], 0.05f * tw, 6, skin);
                g.Prism(Spine02, J[Spine02] + S * 0.07f * tw - F * 0.02f * k, J[Spine01] + S * 0.07f * tw, 0.016f * k, 6, Dark, 2);
                g.Prism(Spine02, J[Spine02] - S * 0.07f * tw - F * 0.02f * k, J[Spine01] - S * 0.07f * tw, 0.016f * k, 6, Dark, 2);
                g.Shell(Spine01, J[Spine01], J[Spine], .092f*tw, .077f*tw, .15f*tw, .103f*tw, Gun);
                g.Shell(Spine, J[Spine], J[Neck], .162f*tw, .115f*tw, .128f*tw, .079f*tw, skin);
                Vector3 chest = Vector3.Lerp(J[Spine], J[Neck], .45f);
                foreach (int sign in new[] {-1, 1})
                {
                    Vector3 outer = S * sign;
                    Vector3 socket = chest + outer * .19f*tw;
                    g.Seg(Spine, chest - U*.05f*k, socket + U*.044f*k, .088f*tw, .14f*tw, Steel);
                    g.Prism(Spine, socket-F*.068f*tw, socket+F*.072f*tw, .064f*tw, 10, Chrome, 1);
                    g.Prism(Spine, socket+F*.071f*tw, socket+F*.079f*tw, .041f*tw, 8, Dark, 1);
                    g.Prism(Spine, socket+F*.078f*tw, socket+F*.082f*tw, .021f*tw, 8, Steel, 2);
                    Vector3 anchor = chest + F*.104f*tw + outer*.038f*tw;
                    g.Prism(Spine, anchor-U*.041f*k, socket+F*.079f*tw, .014f*k, 6, Chrome, 1);
                    g.Prism(Spine, anchor+U*.02f*k, socket+F*.05f*tw+U*.06f*k, .009f*k, 6, Gun, 2);
                    g.Prism(Spine01, J[Spine01]+outer*.075f*tw+F*.05f*tw, J[Spine]+outer*.14f*tw+F*.066f*tw, .018f*k, 6, Chrome, 1);
                }
                g.Box(Spine, chest+F*.103f*tw, S*.094f*tw, U*.147f*k, F*.037f*tw, Chrome);
                g.Box(Spine, chest+F*.126f*tw, S*.013f*k, U*.09f*k, F*.006f*k, Dark, 1);
                for (int i = 0; i < 3; i++)
                {
                    Vector3 at = Vector3.Lerp(J[Spine01], J[Spine], .15f + i*.31f);
                    g.Prism(Spine01, at, at+U*.018f*k, (.107f+i*.018f)*tw, 10, Steel, 2);
                }
            }
            if (heavy)
            {
                // Bulk: a hull over the chest and a power pack.
                g.Seg(Spine, J[Spine01], J[Neck], 0.56f * tw, 0.36f * tw, d == Design.Whale ? Gun : Steel, 0, 0.04f * k, 0.03f * k, F * 0.03f * k);
                g.Box(Spine, (J[Spine] + J[Neck]) * 0.5f + F * 0.22f * tw, S * 0.34f * tw, U * 0.16f * k, F * 0.03f * k, d == Design.Whale ? Hazard : Armor, 1);
                g.Box(Spine, (J[Spine01] + J[Neck]) * 0.5f - F * 0.25f * tw, S * 0.36f * tw, U * 0.30f * k, F * 0.14f * tw, Dark, 0);
                g.Box(Spine, (J[Spine01] + J[Neck]) * 0.5f - F * 0.33f * tw, S * 0.22f * tw, U * 0.05f * k, F * 0.02f * k, Orange, 1);
            }
            if (d == Design.Plated)
            {
                g.Seg(Spine, J[Spine01], J[Neck], 0.40f * tw, 0.27f * tw, Armor, 0, 0.0f, -0.02f * k, F * 0.015f * k);
                g.Box(Spine, J[Spine] + F * 0.14f * tw, S * 0.06f * k, U * 0.06f * k, F * 0.02f * k, Hazard, 2);
            }

            // Twin optical sensors in recessed sockets. Keep both lenses in every LOD.
            g.Prism(Neck, J[Neck], J[Head], .043f*th, 8, Gun);
            float w = k * (d == Design.Whale ? .135f : .095f);
            float h = Mathf.Clamp(r.headTop.y-J[Head].y, .205f*k, .26f*k);
            Vector3 brow = J[Head]+U*h*.57f+F*.014f*k;
            Vector3 chin = brow-U*h*.55f+F*.023f*k;
            g.Shell(Head, chin, brow, w*.58f, w*.62f, w, w*1.04f, Steel);
            g.Shell(Head, brow, brow+U*h*.31f, w, w*1.04f, w*.89f, w*.97f, Chrome);
            g.Shell(Head, brow+U*h*.31f, brow+U*h*.43f, w*.89f, w*.97f, w*.52f, w*.58f, Chrome);
            Vector3 face = brow + F*w;
            foreach (int sign in new[] {-1,1})
            {
                Vector3 outwards = S*sign;
                Vector3 lens = face + outwards*w*.435f - U*.013f*k;
                g.Prism(Head, lens-F*.035f*k, lens+F*.01f*k, .039f*k, 10, Dark, 1);
                g.Prism(Head, lens, lens+F*.018f*k, (g.detail == 0 ? .032f : .024f)*k, 10, Red);
                if (g.detail == 2)
                {
                    Vector3 optical = lens+F*.017f*k;
                    g.Turn(Head, optical-F*.007f*k, optical, .036f*k, .029f*k, Chrome, 20);
                    g.Turn(Head, optical, optical+F*.005f*k, .029f*k, .022f*k, Gun, 20);
                    g.Turn(Head, optical, optical+F*.01f*k, .023f*k, .013f*k, Red, 20);
                    g.Prism(Head, optical+F*.009f*k, optical+F*.012f*k, .013f*k, 16, Red);
                    g.Prism(Head, optical+F*.012f*k, optical+F*.014f*k, .005f*k, 12, White);
                    for (int j=0; j<3; j++)
                    {
                        Vector3 node = brow+outwards*w*.99f+U*(.016f+j*.014f)*k;
                        g.Prism(Head, node-F*.026f*k, node+F*.026f*k, .005f*k, 6, Gun);
                    }
                    Vector3 temple = brow+outwards*w*1.08f;
                    g.Prism(Head, temple, temple+outwards*.006f*k, .029f*k, 12, Chrome);
                    g.Prism(Head, temple+outwards*.006f*k, temple+outwards*.009f*k, .017f*k, 10, Dark);
                }
                g.Box(Head, lens+U*.028f*k+F*.009f*k, outwards*w*.91f+U*.028f*k, U*.023f*k, F*.048f*k, Chrome, 1);
                g.Seg(Head, lens+outwards*w*.31f-U*.032f*k, chin+F*w*.61f+outwards*w*.34f, .025f*k, .024f*k, Chrome, 1);
                g.Prism(Head, brow+outwards*w*.8f, brow+outwards*w*1.08f, .036f*k, 8, Gun, 2);
                g.Prism(Neck, J[Neck]+outwards*.058f*k, J[Head]+outwards*.036f*k, .012f*k, 6, Chrome, 1);
            }
            if (g.detail == 2)
            {
                Vector3 ridge = brow+U*.084f*k+F*.063f*k;
                for (int sign = -1; sign <= 1; sign+=2)
                {
                    Vector3 o = S*sign;
                    g.Seg(Head, face+o*.019f*k+U*.019f*k, ridge+o*.038f*k, .012f*k, .012f*k, Steel);
                    Vector3 hinge = brow+o*w*.91f-U*.037f*k;
                    g.Prism(Head, hinge, chin+o*w*.45f+F*.046f*k, .013f*k, 8, Gun);
                    g.Prism(Head, hinge, hinge+o*.012f*k, .019f*k, 10, Chrome);
                    g.Prism(Head, hinge+o*.012f*k, hinge+o*.015f*k, .01f*k, 8, Dark);
                    Vector3 cheek = face+o*.059f*k-U*.044f*k;
                    g.Seg(Head, cheek, face+o*.031f*k-U*.061f*k, .024f*k, .026f*k, Steel);
                    g.Seg(Head, face+o*.04f*k-U*.102f*k, chin+F*.051f*k, .018f*k, .017f*k, Chrome);
                    Vector3 socket = J[Neck]+o*.128f*tw;
                    Vector3 elbow = socket+F*.083f*tw+U*.008f*k;
                    Vector3 end = J[Spine]+o*.037f*tw+F*.124f*tw;
                    g.Prism(Spine, socket, elbow, .009f*k, 8, Gun);
                    g.Prism(Spine, elbow, end, .008f*k, 8, Dark);
                    g.Prism(Spine, end, Vector3.Lerp(end,elbow,.21f), .011f*k, 8, Steel);
                }
                for (int j = 1; j <= 4; j++)
                {
                    Vector3 at = Vector3.Lerp(J[Neck],J[Head], j*.19f);
                    g.Prism(Neck, at, at+U*.009f*k, .046f*th, 14, Steel);
                }
            }
            g.Box(Head, face-U*.032f*k, S*.021f*k, U*.069f*k, F*.029f*k, Chrome, 1);
            g.Box(Head, face-U*.083f*k, S*.084f*k, U*.033f*k, F*.034f*k, Gun, 1);
            for (int i = -2; i <= 2; i++)
                g.Box(Head, face-U*.083f*k+F*.018f*k+S*i*.015f*k, S*.009f*k, U*.021f*k, F*.006f*k, Chrome, 2);

            // Arms.
            Arm(g, r, LShoulder, LArm, LFore, LHand, r.handL, th, skin, d);
            Arm(g, r, RShoulder, RArm, RFore, RHand, r.handR, th, skin, d);

            // Legs.
            Leg(g, r, LUpLeg, LLeg, LFoot, LToe, r.toeL, th, skin, d);
            Leg(g, r, RUpLeg, RLeg, RFoot, RToe, r.toeR, th, skin, d);

            // The kinds' own kit.
            if (d == Design.Rifle)
            {
                // A plasma rifle under the right forearm, out past the hand, and its power cell on the back.
                Vector3 a = J[RFore], b = r.handR;
                g.Frame(a, b, out var dir, out var fwd, out var side);
                Vector3 under = -Vector3.Cross(dir, side).normalized * 0.065f * k;
                Vector3 g0 = Vector3.Lerp(a, b, 0.25f) + under, g1 = b + dir * 0.12f * k + under;
                g.Box(RFore, (g0 + g1) * 0.5f, side * 0.07f * k, g1 - g0, fwd * 0.09f * k, Gun);
                g.Prism(RFore, g1, g1 + dir * 0.32f * k, 0.022f * k, 6, Dark);
                g.Prism(RFore, g1 + dir * 0.30f * k, g1 + dir * 0.36f * k, 0.028f * k, 6, Red);
                g.Box(RFore, (g0 + g1) * 0.5f + fwd * 0.05f * k, side * 0.035f * k, (g1 - g0) * 0.6f, fwd * 0.02f * k, Orange, 1);
                Vector3 back = (J[Spine] + J[Neck]) * 0.5f - F * 0.17f * k;
                g.Box(Spine, back, S * 0.22f * k, U * 0.26f * k, F * 0.10f * k, Gun);
                g.Box(Spine, back - F * 0.052f * k, S * 0.04f * k, U * 0.2f * k, F * 0.01f * k, Orange, 1);
            }
            if (d == Design.Uplink)
            {
                // A dish on a mast over the back, two antennae with blue tips, a blue node in the chest.
                Vector3 mast0 = J[Spine] - F * 0.12f * k, mast1 = J[Neck] + U * 0.20f * k - F * 0.18f * k;
                g.Prism(Spine, mast0, mast1, 0.022f * k, 6, Dark);
                Vector3 dishAt = mast1 + U * 0.03f * k - F * 0.03f * k;
                Vector3 dishAxis = (U * 0.6f - F).normalized;
                g.Prism(Spine, dishAt - dishAxis * 0.02f * k, dishAt + dishAxis * 0.02f * k, 0.24f * k, 10, Chrome);
                g.Prism(Spine, dishAt + dishAxis * 0.02f * k, dishAt + dishAxis * 0.12f * k, 0.018f * k, 6, Dark, 1);
                g.Ball(Spine, dishAt + dishAxis * 0.13f * k, 0.03f * k, Blue);
                for (int s = -1; s <= 1; s += 2)
                {
                    Vector3 a0 = J[Neck] + S * s * 0.13f * k - F * 0.05f * k;
                    g.Prism(Spine, a0, a0 + U * 0.32f * k + S * s * 0.04f * k, 0.01f * k, 4, Dark, 1);
                    g.Ball(Spine, a0 + U * 0.33f * k + S * s * 0.04f * k, 0.022f * k, Blue, 1);
                }
                g.Box(Spine01, (J[Spine01] + J[Spine]) * 0.5f + F * 0.11f * k, S * 0.07f * k, U * 0.07f * k, F * 0.02f * k, Blue);
            }
            if (d == Design.Mooner)
            {
                // A cannon on the right shoulder, pointing ahead, fed from a drum on the back.
                Vector3 c0 = J[Neck] + S * .29f * k + U * 0.16f * k - F * 0.12f * k, c1 = c0 + F * 0.62f * k;
                g.Box(Spine, J[Neck] + S * .29f * k + U * 0.08f * k, S * 0.14f * k, U * 0.08f * k, F * 0.18f * k, Dark);
                g.Prism(Spine, c0, c1, 0.075f * k, 8, Gun);
                g.Prism(Spine, c1, c1 + F * 0.08f * k, 0.09f * k, 8, Dark, 1);
                g.Prism(Spine, c1 + F * 0.07f * k, c1 + F * 0.09f * k, 0.05f * k, 8, Orange);
                for (int i = 0; i < 3; i++) g.Prism(Spine, c0 + F * (0.12f + 0.12f * i) * k, c0 + F * (0.16f + 0.12f * i) * k, 0.079f * k, 8, Hazard, 2, false);
                Vector3 drum = (J[Spine] + J[Neck]) * 0.5f - F * 0.36f * k;
                g.Prism(Spine, drum - S * 0.16f * k, drum + S * 0.16f * k, 0.12f * k, 8, Hazard);
            }
            if (d == Design.Whale)
            {
                // Missile pods on the shoulders, a cockpit slab, exhausts.
                for (int s = -1; s <= 1; s += 2)
                {

                    Vector3 pod = J[Neck] + U * 0.18f * k + S * s * 0.32f * k;
                    g.Box(Spine, pod, S * 0.22f * k, U * 0.18f * k, F * 0.3f * k, Hazard);
                    for (int a = 0; a < 2; a++)
                        for (int b = 0; b < 2; b++)
                            g.Box(Spine, pod + F * 0.151f * k + S * (-0.05f + 0.1f * a) * k + U * (-0.04f + 0.08f * b) * k, S * 0.05f * k, U * 0.05f * k, F * 0.01f * k, Dark, 2);
                }
                Vector3 ex = (J[Spine01] + J[Spine]) * 0.5f - F * 0.36f * k;
                g.Prism(Spine, ex + S * 0.1f * k, ex + S * 0.1f * k + U * 0.3f * k, 0.05f * k, 6, Dark, 1);
                g.Prism(Spine, ex - S * 0.1f * k, ex - S * 0.1f * k + U * 0.3f * k, 0.05f * k, 6, Dark, 1);
            }
        }

        static void Arm(Geo g, Rig r, int sh, int up, int fore, int hand, Vector3 tip, float th, int skin, Design d)
        {
            Vector3[] J = r.J;
            float k = r.k;
            bool heavy = d == Design.Whale || d == Design.Mooner;
            g.Seg(sh, J[sh], J[up], 0.06f * th, 0.06f * th, Gun, 1);
            g.Ball(up, J[up], 0.075f * th, Dark);
            float w = heavy ? 0.11f : 0.075f;
            g.Prism(up, J[up], J[fore], w*.57f*th, 8, skin);
            Vector3 rod = r.F * .052f*th;
            Vector3 mid = Vector3.Lerp(J[up], J[fore], .51f);
            g.Prism(up, J[up]+rod, mid+rod, .022f*th, 6, Gun, 1);
            g.Prism(up, mid+rod, J[fore]+rod, .013f*th, 6, Chrome, 1);
            g.Seg(up, J[up], J[fore], 0.022f * th, 0.022f * th, Dark, 2, -0.04f * k, -0.04f * k, Vector3.Cross(J[fore] - J[up], r.F).normalized * 0.05f * th);
            g.Ball(fore, J[fore], 0.06f * th, Dark, 1);
            if (g.detail < 2) g.Seg(fore, J[fore], J[hand], (w-.005f)*th, (w-.005f)*th, skin);
            else
            {
                Vector3 a = J[fore], v = J[hand]-a;
                g.Prism(fore, a, J[hand], .033f*th, 10, Gun);
                g.Turn(fore, a+v*.11f, a+v*.25f, .048f*th, .059f*th, Chrome);
                g.Turn(fore, a+v*.25f, a+v*.68f, .059f*th, .04f*th, skin);
                g.Prism(fore, a+v*.68f, a+v*.75f, .043f*th, 12, Dark);
                g.Prism(fore, a+v*.83f, a+v*.93f, .039f*th, 12, Chrome);
                g.Prism(fore, a-r.F*.059f*th, a+r.F*.059f*th, .055f*th, 14, Steel);
                g.Prism(fore, a+r.F*.059f*th, a+r.F*.066f*th, .038f*th, 12, Dark);
                g.Prism(fore, a+r.F*.066f*th, a+r.F*.07f*th, .018f*th, 8, Chrome);
                for (int j=-1; j<=1; j+=2)
                {
                    Vector3 rail = r.F*j*th;
                    g.Prism(fore, a+v*.22f+rail*.057f, a+v*.81f+rail*.037f, .009f*th, 6, Chrome);
                }
            }
            if (d == Design.Whale)
            {
                // Gun arms: a barrel in place of a hand.
                g.Frame(J[fore], J[hand], out var dir, out var fwd, out var side);
                g.Prism(fore, J[hand], J[hand] + dir * 0.3f * k, 0.06f * k, 8, Gun);
                g.Prism(fore, J[hand] + dir * 0.28f * k, J[hand] + dir * 0.32f * k, 0.04f * k, 8, Orange);
                return;
            }
            Vector3 palm = Vector3.Lerp(J[hand], tip, .52f);
            g.Seg(hand, J[hand], palm, .081f*th, .051f*th, Gun);
            if (g.detail < 2) g.Seg(hand, palm, tip, .069f*th, .036f*th, Steel);
            else
            {
                Vector3 across = Vector3.Cross(tip-J[hand], r.F).normalized;
                for (int finger = 0; finger < 4; finger++)
                {
                    Vector3 offset = across*(finger-1.5f)*.021f*th;
                    g.Seg(hand, palm+offset, tip+offset*.85f, .015f*th, .022f*th, Chrome);
                }
            }
            if (d == Design.Plated) g.Seg(up, J[up], Vector3.Lerp(J[up], J[fore], 0.4f), 0.16f * th, 0.16f * th, Armor, 0, 0.05f * k, 0f);
        }

        static void Leg(Geo g, Rig r, int hip, int knee, int foot, int toe, Vector3 tip, float th, int skin, Design d)
        {
            Vector3[] J = r.J;
            float k = r.k;
            bool heavy = d == Design.Whale || d == Design.Mooner || d == Design.Rugger;
            float w = heavy ? 0.13f : 0.09f;
            g.Ball(hip, J[hip], 0.085f * th, Dark, 1);
            g.Prism(hip, J[hip], J[knee], w*.55f*th, 8, skin);
            Vector3 joint = J[knee]+r.F*.047f*th;
            g.Prism(knee, joint, joint+r.F*.026f*th, .054f*th, 8, Steel, 1);
            g.Prism(knee, joint+r.F*.026f*th, joint+r.F*.03f*th, .028f*th, 8, Dark, 2);
            g.Seg(hip, J[hip], J[knee], 0.024f * th, 0.024f * th, Dark, 2, -0.06f * k, -0.05f * k, r.F * 0.06f * th);
            if (d == Design.Plated || d == Design.Whale) g.Seg(hip, J[hip], J[knee], (w + 0.04f) * th, (w + 0.03f) * th, Armor, 0, -0.05f * k, -0.08f * k, r.F * 0.01f * k);
            g.Ball(knee, J[knee], 0.07f * th, Dark, 1);
            g.Prism(knee, J[knee], J[foot], w*.42f*th, 8, Gun);
            for (int side = -1; side <= 1; side += 2)
            {
                Vector3 rail = r.S*side*w*.48f*th;
                g.Prism(knee, J[knee]+rail, J[foot]+rail*.68f, .014f*th, 6, Chrome, 1);
            }
            g.Seg(knee, J[knee], J[foot], (w + 0.02f) * th, 0.03f * th, d == Design.Plated ? Armor : skin, 1, -0.03f * k, -0.12f * k, r.F * (w * 0.55f) * th);
            g.Seg(foot, J[foot], J[toe], (heavy ? 0.14f : 0.1f) * th, 0.065f * th, Gun, 0, 0.04f * k, 0f);
            g.Seg(toe, J[toe], tip, (heavy ? 0.14f : 0.1f) * th, 0.045f * th, Dark, 1);
        }

        // ---- preview ---------------------------------------------------------------------------------------------

        // Every robot body, posed at a row of a walk, a run and an attack (skinned here from its matrix texture), lit,
        // rendered to Builds/robots.png. Needs a graphics device: batch mode without -nographics.
        [MenuItem("Horde/Robot Preview")]
        public static void Preview()
        {
            var lib = AssetDatabase.LoadAssetAtPath<CrowdLibrary>(LibPath);
            if (lib == null) return;
            var root = new GameObject("RobotPreview");
            var lit = Shader.Find("Horde/Crowd");
            var atlasMat = new Material(lit);
            atlasMat.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(Out + "/robot_atlas.asset"));
            // CPU-posed previews use the runtime material with identity bone transforms.
            var identity = new Texture2D(72, 1, TextureFormat.RGBAHalf, false, true);
            for (int i = 0; i < 72; i++)
                identity.SetPixel(i,0,new Color(i%3==0 ? 1 : 0, i%3==1 ? 1 : 0, i%3==2 ? 1 : 0, 0));
            identity.Apply();
            atlasMat.SetTexture("_CrowdAnimTex",identity);
            atlasMat.SetVector("_CrowdAnimTexel",new Vector4(1f/72,1,72,1));
            atlasMat.SetFloat("_CrowdGlow",1);
            atlasMat.SetFloat("_Smoothness", 0.5f);
            atlasMat.SetFloat("_Metallic", 0.4f);
            string[] poses = { "", "walk_unsteady", "run_feral", "attack_combo" };
            float x = 0;
            for (int pi = 0; pi < poses.Length; pi++)
            {
                int clip = poses[pi] == "" ? -1 : lib.Find(poses[pi]);
                x = 0;
                foreach (var b in lib.bodies)
                {
                    if (b.lods == null || b.lods.Length == 0) continue;
                    var m = Object.Instantiate(b.lods[0]);
                    if (clip >= 0) Skin(m, b.anim, lib.clips[clip].start + lib.clips[clip].frames / 3);
                    var go = new GameObject(b.name);
                    go.transform.SetParent(root.transform);
                    float s = b.name == "big" ? 1.12f : b.name == "rugger" ? 1.15f : b.name == "worker" ? 1.2f : 1f;
                    go.transform.localScale = Vector3.one * s;
                    go.transform.position = new Vector3(x, -pi * 2.6f, 0);
                    go.transform.rotation = Quaternion.Euler(0, 15f, 0);
                    go.AddComponent<MeshFilter>().sharedMesh = m;
                    go.AddComponent<MeshRenderer>().sharedMaterial = atlasMat;
                    x += 1.4f * Mathf.Max(1f, s);
                }
            }
            var camGo = new GameObject("Cam");
            var cam = camGo.AddComponent<Camera>();
            cam.orthographic = true;
            cam.orthographicSize = 5.9f;
            cam.transform.position = new Vector3(x * 0.5f - 0.7f, -.5f, 20f);
            cam.transform.rotation = Quaternion.Euler(8, 180, 0);
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.065f, 0.085f, 0.12f);
            var lightGo = new GameObject("Sun");
            var light = lightGo.AddComponent<Light>();
            light.type = LightType.Directional;
            light.intensity = 1.6f;
            lightGo.transform.rotation = Quaternion.Euler(40, 150, 0);
            RenderSettings.ambientLight = new Color(0.45f, 0.45f, 0.5f);
            var rt = new RenderTexture(2400, 1500, 24) { antiAliasing = 4 };
            cam.targetTexture = rt;
            cam.Render();
            RenderTexture.active = rt;
            var shot = new Texture2D(rt.width, rt.height, TextureFormat.RGB24, false);
            shot.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
            shot.Apply();
            string path = Path.Combine(Directory.GetParent(Application.dataPath).FullName, "Builds", "robots.png");
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllBytes(path, shot.EncodeToPNG());
            // Detail view of the first Drone in the bind pose.
            var drone = root.transform.Find("office");
            if (drone != null)
            {
                cam.orthographicSize = .486f;
                cam.transform.position = drone.position + Vector3.up*1.415f - cam.transform.forward*10f;
                cam.Render();
                RenderTexture.active = rt;
                shot.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
                shot.Apply();
                File.WriteAllBytes(Path.Combine(Path.GetDirectoryName(path), "drone.png"), shot.EncodeToPNG());
            }
            RenderTexture.active = null;
            Object.DestroyImmediate(root); Object.DestroyImmediate(camGo); Object.DestroyImmediate(lightGo);
            Object.DestroyImmediate(identity); Object.DestroyImmediate(atlasMat); Object.DestroyImmediate(rt); Object.DestroyImmediate(shot);
            Debug.Log("Robots: preview written to " + path);
        }

        // Poses the mesh at one row of its matrix texture, on the CPU (rigid parts: one bone each).
        static void Skin(Mesh m, Texture2D anim, int row)
        {
            var v = m.vertices; var n = m.normals;
            var bones = new List<Vector4>();
            m.GetUVs(1, bones);
            var mats = new Matrix4x4[24];
            for (int b = 0; b < 24; b++)
            {
                Color r0 = anim.GetPixel(b * 3, row), r1 = anim.GetPixel(b * 3 + 1, row), r2 = anim.GetPixel(b * 3 + 2, row);
                var M = Matrix4x4.identity;
                M.SetRow(0, new Vector4(r0.r, r0.g, r0.b, r0.a));
                M.SetRow(1, new Vector4(r1.r, r1.g, r1.b, r1.a));
                M.SetRow(2, new Vector4(r2.r, r2.g, r2.b, r2.a));
                mats[b] = M;
            }
            for (int i = 0; i < v.Length; i++)
            {
                var M = mats[(int)bones[i].x];
                v[i] = M.MultiplyPoint3x4(v[i]);
                n[i] = M.MultiplyVector(n[i]).normalized;
            }
            m.vertices = v; m.normals = n;
            m.RecalculateBounds();
        }

        // For batch mode: build, then the preview.
        public static void BuildAndPreview()
        {
            Build();
            Preview();
        }
    }
}
