using System.IO;
using Attrition.Presentation;
using Attrition.Simulation;
using UnityEditor;
using UnityEngine;

namespace Attrition.EditorTools
{
    /// <summary>
    /// Builds the far-crowd assets from the art pipeline's VAT bake (Tools/ArtPipeline/crowd_vat.py):
    /// mesh (vertex index in UV2, generous bounds for lying poses), RGBAHalf position / normal textures (point
    /// sampled, no mips) and one Attrition/CrowdVAT material per team and per crowd tier, then assigns them to the
    /// SoldierVisualProfile used by SoldierPresentationManager / InstancedCrowdRenderer.
    /// </summary>
    public static class CrowdAssets
    {
        const string Src = ArtAssetBuilder.Art + "/Crowd";
        const string Out = ArtAssetBuilder.Gen + "/Crowd";

        [System.Serializable] class ClipRow { public int key; public string clip; public int row; public int frames; public bool loop; }
        [System.Serializable] class Table { public int rows; public ClipRow[] clips; }

        public static void Apply(SoldierVisualProfile profile)
        {
            var json = AssetDatabase.LoadAssetAtPath<TextAsset>(Src + "/crowd_vat.json");
            if (json == null) { Debug.LogWarning("CrowdAssets: no VAT bake found in " + Src); return; }
            Directory.CreateDirectory(Out);
            var table = JsonUtility.FromJson<Table>(json.text);
            var rows = new float[16]; var lens = new float[16];
            for (int i = 0; i < 16; i++) lens[i] = 1f;
            if (table?.clips != null)
                foreach (var c in table.clips) if (c.key >= 0 && c.key < 13) { rows[c.key] = c.row; lens[c.key] = c.frames; }
            // keys without a clip fall back to idle (0)
            for (int k = 0; k < 13; k++) if (lens[k] <= 1f && rows[k] == 0f && k != 0 && k != 10 && k != 12) { rows[k] = rows[0]; lens[k] = lens[0]; }

            Mesh high = null, low = null;
            Material[] highMats = new Material[2], lowMats = new Material[2];
            foreach (var name in new[] { "CrowdHigh", "CrowdLow" })
            {
                var bytes = AssetDatabase.LoadAssetAtPath<TextAsset>($"{Src}/{name}.bytes");
                if (bytes == null) continue;
                if (!Load(bytes.bytes, name, out var mesh, out var pos, out var nrm)) continue;
                for (int t = 0; t < 2; t++)
                {
                    var team = (TeamId)t;
                    var shader = Shader.Find("Attrition/CrowdVAT");
                    string path = $"{Out}/M_{name}_{team}.mat";
                    var m = AssetDatabase.LoadAssetAtPath<Material>(path);
                    if (m == null) { m = new Material(shader); AssetDatabase.CreateAsset(m, path); }
                    m.shader = shader;
                    m.enableInstancing = true;
                    m.SetTexture("_BaseMap", ArtAssetBuilder.TexAny($"{ArtAssetBuilder.Art}/Characters/Soldiers/Military_Male_01/Textures/T_Military_Male_01_BaseColor_{team}"));
                    m.SetTexture("_VATPos", pos); m.SetTexture("_VATNrm", nrm);
                    m.SetVector("_VATSize", new Vector4(pos.width, pos.height, 1f / pos.width, 1f / pos.height));
                    m.SetVector("_ClipRowA", new Vector4(rows[0], rows[1], rows[2], rows[3])); m.SetVector("_ClipRowB", new Vector4(rows[4], rows[5], rows[6], rows[7]));
                    m.SetVector("_ClipRowC", new Vector4(rows[8], rows[9], rows[10], rows[11])); m.SetVector("_ClipRowD", new Vector4(rows[12], 0, 0, 0));
                    m.SetVector("_ClipLenA", new Vector4(lens[0], lens[1], lens[2], lens[3])); m.SetVector("_ClipLenB", new Vector4(lens[4], lens[5], lens[6], lens[7]));
                    m.SetVector("_ClipLenC", new Vector4(lens[8], lens[9], lens[10], lens[11])); m.SetVector("_ClipLenD", new Vector4(lens[12], 1, 1, 1));
                    EditorUtility.SetDirty(m);
                    (name == "CrowdHigh" ? highMats : lowMats)[t] = m;
                }
                if (name == "CrowdHigh") high = mesh; else low = mesh;
            }
            profile.CrowdMesh = high;
            profile.CrowdMeshLow = low != null ? low : high;
            profile.CrowdMaterials = highMats;
            profile.CrowdMaterialsLow = lowMats[0] != null ? lowMats : highMats;
            profile.CrowdMaterial = highMats[0];
            EditorUtility.SetDirty(profile);
        }

        static bool Load(byte[] b, string name, out Mesh mesh, out Texture2D pos, out Texture2D nrm)
        {
            mesh = null; pos = nrm = null;
            using (var r = new BinaryReader(new MemoryStream(b)))
            {
                if (r.ReadInt32() != 0x56415431) { Debug.LogWarning(name + ": not a VAT1 file"); return false; }
                int v = r.ReadInt32(), ic = r.ReadInt32(), f = r.ReadInt32();
                var verts = new Vector3[v]; var uv = new Vector2[v]; var idx = new Vector2[v]; var tris = new int[ic];
                for (int i = 0; i < v; i++) verts[i] = new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
                for (int i = 0; i < v; i++) { uv[i] = new Vector2(r.ReadSingle(), r.ReadSingle()); idx[i] = new Vector2(i, 0f); }
                for (int i = 0; i < ic; i++) tris[i] = r.ReadInt32();
                int texBytes = v * f * 8;
                var pb = r.ReadBytes(texBytes); var nb = r.ReadBytes(texBytes);
                mesh = new Mesh { name = name };
                mesh.SetVertices(verts); mesh.SetUVs(0, uv); mesh.SetUVs(1, idx); mesh.SetTriangles(tris, 0);
                mesh.RecalculateNormals();
                mesh.bounds = new Bounds(new Vector3(0f, 0.8f, 0f), new Vector3(2.6f, 2.2f, 2.6f)); // covers prone / dead poses
                mesh.UploadMeshData(false);
                pos = MakeTex(name + "_VATPos", v, f, pb);
                nrm = MakeTex(name + "_VATNrm", v, f, nb);
            }
            SaveAsset(mesh, $"{Out}/{name}.asset");
            SaveAsset(pos, $"{Out}/{name}_VATPos.asset");
            SaveAsset(nrm, $"{Out}/{name}_VATNrm.asset");
            mesh = AssetDatabase.LoadAssetAtPath<Mesh>($"{Out}/{name}.asset");
            pos = AssetDatabase.LoadAssetAtPath<Texture2D>($"{Out}/{name}_VATPos.asset");
            nrm = AssetDatabase.LoadAssetAtPath<Texture2D>($"{Out}/{name}_VATNrm.asset");
            return mesh != null && pos != null && nrm != null;
        }

        static Texture2D MakeTex(string name, int w, int h, byte[] data)
        {
            var t = new Texture2D(w, h, TextureFormat.RGBAHalf, false, true) { name = name, filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
            t.LoadRawTextureData(data);
            t.Apply(false, false);
            return t;
        }

        static void SaveAsset(Object o, string path)
        {
            if (AssetDatabase.LoadAssetAtPath<Object>(path) != null) AssetDatabase.DeleteAsset(path);
            AssetDatabase.CreateAsset(o, path);
        }
    }
}
