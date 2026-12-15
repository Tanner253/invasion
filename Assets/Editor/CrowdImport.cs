using System;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace Horde.EditorTools
{
    // Turns the baked crowd files (ArtSource/crowd, produced outside Unity from the rigged models and
    // animation clips) into meshes, matrix textures, materials and one CrowdLibrary asset.
    public static class CrowdImport
    {
        static string Gen, Tex, LibPath, Folder;

        [Serializable] class JLod { public int verts, tris; public float[] min, max; }
        [Serializable] class JBody { public string name, kind, texture; public JLod[] lods; public float height; }
        [Serializable] class JClip { public string name, kind; public int start, frames; public bool loop; public float pace; public float[] end; public float rowRate; }
        [Serializable] class JTable { public int joints, texWidth, texHeight; public float fps; public JClip[] clips; public JBody[] bodies; }

        static string Source => Path.Combine(Directory.GetParent(Application.dataPath).FullName, "ArtSource", Folder);

        [MenuItem("Horde/Import Crowd")]
        public static void Run()
        {
            Import("crowd", "Assets/Crowd/Gen", "Assets/Crowd/Tex", "Assets/Resources/Crowd/Library.asset");
            Import("soldiers", "Assets/Crowd/GenSoldiers", "Assets/Crowd/TexSoldiers", "Assets/Resources/Crowd/Soldiers.asset");
            // INVASION: the crowd's bodies become machines (RobotBodies.cs).
            RobotBodies.Build();
        }

        static void Import(string folder, string gen, string texDir, string libPath)
        {
            Folder = folder; Gen = gen; Tex = texDir; LibPath = libPath;
            string src = Source;
            string json = Path.Combine(src, "crowd.json");
            if (!File.Exists(json)) { Debug.LogError("Crowd import: no " + json); return; }
            var table = JsonUtility.FromJson<JTable>(File.ReadAllText(json));
            var shader = Shader.Find("Horde/Crowd");
            if (shader == null) { Debug.LogError("Crowd import: shader Horde/Crowd not found"); return; }

            if (AssetDatabase.IsValidFolder(Gen)) AssetDatabase.DeleteAsset(Gen);
            Directory.CreateDirectory(Gen);
            Directory.CreateDirectory(Tex);
            Directory.CreateDirectory(Path.GetDirectoryName(LibPath));

            // Albedo textures first, so they are imported before materials reference them.
            foreach (var b in table.bodies)
            {
                if (string.IsNullOrEmpty(b.texture)) continue;
                string dst = Tex + "/" + b.name + Path.GetExtension(b.texture);
                File.Copy(Path.Combine(src, b.texture), dst, true);
            }
            AssetDatabase.Refresh();
            foreach (var b in table.bodies)
            {
                if (string.IsNullOrEmpty(b.texture)) continue;
                string dst = Tex + "/" + b.name + Path.GetExtension(b.texture);
                var ti = AssetImporter.GetAtPath(dst) as TextureImporter;
                if (ti == null) continue;
                bool dirty = ti.maxTextureSize != 1024 || !ti.mipmapEnabled || ti.textureCompression != TextureImporterCompression.CompressedHQ || ti.anisoLevel != 4 || !ti.sRGBTexture;
                if (!dirty) continue;
                ti.maxTextureSize = 1024;
                ti.mipmapEnabled = true;
                ti.sRGBTexture = true;
                ti.anisoLevel = 4;
                ti.textureCompression = TextureImporterCompression.CompressedHQ;
                ti.SaveAndReimport();
            }

            var lib = ScriptableObject.CreateInstance<CrowdLibrary>();
            lib.fps = table.fps;
            lib.texWidth = table.texWidth;
            lib.texHeight = table.texHeight;
            lib.clips = new CrowdClip[table.clips.Length];
            for (int i = 0; i < table.clips.Length; i++)
            {
                var c = table.clips[i];
                lib.clips[i] = new CrowdClip { name = c.name, kind = c.kind, start = c.start, frames = c.frames, loop = c.loop, pace = c.pace, rowRate = c.rowRate > 0 ? c.rowRate : 1f, end = c.end != null && c.end.Length == 3 ? new Vector3(c.end[0], c.end[1], c.end[2]) : Vector3.zero };
            }

            lib.bodies = new CrowdBody[table.bodies.Length];
            for (int bi = 0; bi < table.bodies.Length; bi++)
            {
                var b = table.bodies[bi];
                var body = new CrowdBody { name = b.name, kind = string.IsNullOrEmpty(b.kind) ? "zombie" : b.kind, height = b.height };
                body.albedo = string.IsNullOrEmpty(b.texture) ? null : AssetDatabase.LoadAssetAtPath<Texture2D>(Tex + "/" + b.name + Path.GetExtension(b.texture));
                string hands = Path.Combine(src, b.name + ".hands");
                if (File.Exists(hands))
                {
                    byte[] hb = File.ReadAllBytes(hands);
                    body.hands = new Vector3[hb.Length / 12];
                    for (int i = 0; i < body.hands.Length; i++) body.hands[i] = new Vector3(BitConverter.ToSingle(hb, i * 12), BitConverter.ToSingle(hb, i * 12 + 4), BitConverter.ToSingle(hb, i * 12 + 8));
                }
                body.anim = ReadAnim(Path.Combine(src, b.name + ".anim"));
                body.anim.name = b.name + "_anim";
                AssetDatabase.CreateAsset(body.anim, Gen + "/" + b.name + "_anim.asset");
                int n = b.lods.Length;
                body.lods = new Mesh[n];
                body.mats = new Material[n];
                for (int k = 0; k < n; k++)
                {
                    var mesh = ReadMesh(Path.Combine(src, b.name + "_lod" + k + ".mesh"));
                    mesh.name = b.name + "_lod" + k;
                    AssetDatabase.CreateAsset(mesh, Gen + "/" + mesh.name + ".asset");
                    body.lods[k] = mesh;
                    var mat = new Material(shader) { name = b.name + "_lod" + k, enableInstancing = true };
                    mat.SetTexture("_BaseMap", body.albedo);
                    mat.SetTexture("_CrowdAnimTex", body.anim);
                    mat.SetVector("_CrowdAnimTexel", new Vector4(1f / table.texWidth, 1f / table.texHeight, table.texWidth, table.texHeight));
                    mat.SetFloat("_Smoothness", 0.16f);
                    mat.SetFloat("_CrowdDull", body.kind == "zombie" ? 1f : 0f);
                    // Detailed bodies blend between two clips; the cheapest uses one bone per vertex.
                    if (k == 0) mat.EnableKeyword("_CROWD_BLEND");
                    else if (k == 1) { mat.EnableKeyword("_CROWD_BLEND"); mat.EnableKeyword("_CROWD_BONES_2"); }
                    else mat.EnableKeyword("_CROWD_BONES_1");
                    AssetDatabase.CreateAsset(mat, Gen + "/" + mat.name + ".mat");
                    body.mats[k] = mat;
                }
                lib.bodies[bi] = body;
            }

            if (File.Exists(LibPath)) AssetDatabase.DeleteAsset(LibPath);
            AssetDatabase.CreateAsset(lib, LibPath);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log("Crowd import: " + lib.bodies.Length + " bodies, " + lib.clips.Length + " clips, texture " + table.texWidth + "x" + table.texHeight);
        }

        static Texture2D ReadAnim(string path)
        {
            byte[] data = File.ReadAllBytes(path);
            if (data[0] != 'C' || data[1] != 'A' || data[2] != 'N' || data[3] != 'M') throw new Exception("not an animation file: " + path);
            int w = BitConverter.ToInt32(data, 4), h = BitConverter.ToInt32(data, 8);
            var tex = new Texture2D(w, h, TextureFormat.RGBAHalf, false, true) { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp, anisoLevel = 0 };
            var pixels = new ushort[w * h * 4];
            Buffer.BlockCopy(data, 12, pixels, 0, pixels.Length * 2);
            tex.SetPixelData(pixels, 0);
            tex.Apply(false, false);
            return tex;
        }

        static Mesh ReadMesh(string path)
        {
            byte[] data = File.ReadAllBytes(path);
            if (data[0] != 'C' || data[1] != 'M' || data[2] != 'S' || data[3] != 'H') throw new Exception("not a mesh file: " + path);
            int vc = BitConverter.ToInt32(data, 4), ic = BitConverter.ToInt32(data, 8);
            int o = 12;
            var f = new float[vc * 16];
            Buffer.BlockCopy(data, o, f, 0, f.Length * 4);
            o += f.Length * 4;
            var idx = new int[ic];
            Buffer.BlockCopy(data, o, idx, 0, ic * 4);
            var pos = new Vector3[vc];
            var nrm = new Vector3[vc];
            var uv = new Vector2[vc];
            var bones = new Vector4[vc];
            var wts = new Vector4[vc];
            int pO = 0, nO = vc * 3, uO = vc * 6, bO = vc * 8, wO = vc * 12;
            for (int i = 0; i < vc; i++)
            {
                pos[i] = new Vector3(f[pO + i * 3], f[pO + i * 3 + 1], f[pO + i * 3 + 2]);
                nrm[i] = new Vector3(f[nO + i * 3], f[nO + i * 3 + 1], f[nO + i * 3 + 2]);
                uv[i] = new Vector2(f[uO + i * 2], f[uO + i * 2 + 1]);
                bones[i] = new Vector4(f[bO + i * 4], f[bO + i * 4 + 1], f[bO + i * 4 + 2], f[bO + i * 4 + 3]);
                wts[i] = new Vector4(f[wO + i * 4], f[wO + i * 4 + 1], f[wO + i * 4 + 2], f[wO + i * 4 + 3]);
            }
            var mesh = new Mesh { indexFormat = vc > 65000 ? UnityEngine.Rendering.IndexFormat.UInt32 : UnityEngine.Rendering.IndexFormat.UInt16 };
            mesh.SetVertices(pos);
            mesh.SetNormals(nrm);
            mesh.SetUVs(0, uv);
            mesh.SetUVs(1, bones);
            mesh.SetUVs(2, wts);
            mesh.SetTriangles(idx, 0);
            // Roomy bounds: animation moves the body well outside its rest pose (a blast throws it metres).
            mesh.bounds = new Bounds(new Vector3(0, 1f, 0), new Vector3(12f, 4f, 12f));
            return mesh;
        }
    }
}
