// Port of blunted2/src/loaders/aseloader.{hpp,cpp}, the .ase block parser (tree_load/tree_readblock in
// base/utils.cpp) and the parts of base/geometry/triangle.cpp the loader uses.
// Original: written by bastiaan konings schuiling 2008 - 2014, public domain.
//
// 3ds Max ASCII export. Vertices stay in file space (no node transform applied to positions; normals are
// rotated by NODE_TM), texture V is negated, data is laid out per triangle (no index buffer).

using System.Collections.Generic;
using static GameplayFootball.Blunted.StringUtils;

namespace GameplayFootball.Blunted
{
    public sealed class AseTreeEntry
    {
        public string name;
        public readonly List<string> values = new List<string>();
        public AseTree subtree;
    }

    public sealed class AseTree
    {
        public readonly List<AseTreeEntry> entries = new List<AseTreeEntry>();

        /// <summary>tree_load()</summary>
        public static AseTree Load(string contents)
        {
            int pos = 0;
            return ReadBlock(contents, ref pos);
        }

        /// <summary>tree_readblock()</summary>
        static AseTree ReadBlock(string contents, ref int pos)
        {
            var content = new AseTree();
            bool quit = false;
            while (pos < contents.Length && quit == false)
            {
                int end = contents.IndexOf('\n', pos);
                if (end < 0) end = contents.Length;
                string line = contents.Substring(pos, end - pos);
                pos = end + 1;

                // delete CR character, if it's there (original: only when the line is at least 2 chars long)
                if (line.Length > 1 && line[line.Length - 1] == '\r') line = line.Substring(0, line.Length - 1);

                line = stringchomp(line, '\t');
                line = stringchomp(line, ' ');
                List<string> tokens = tokenize(line, " \t");

                if (tokens.Count > 0)
                {
                    if (tokens[0] == "}")
                    {
                        quit = true;
                    }
                    else
                    {
                        var entry = new AseTreeEntry();
                        entry.name = tokens[0].StartsWith("*") ? tokens[0].Substring(1) : tokens[0];
                        for (int i = 1; i < tokens.Count; i++) entry.values.Add(tokens[i]);

                        if (tokens[tokens.Count - 1] == "{")
                        { // iterate
                            entry.values.RemoveAt(entry.values.Count - 1);
                            entry.subtree = ReadBlock(contents, ref pos);
                        }
                        content.entries.Add(entry);
                    }
                }
            }
            return content;
        }

        /// <summary>treeentry_find()</summary>
        public AseTreeEntry FindEntry(string needle)
        {
            for (int i = 0; i < entries.Count; i++)
            {
                if (entries[i].name == needle) return entries[i];
            }
            return null;
        }

        /// <summary>tree_find()</summary>
        public AseTree FindTree(string needle)
        {
            for (int i = 0; i < entries.Count; i++)
            {
                if (entries[i].name == needle) return entries[i].subtree;
            }
            return null;
        }

        static string stringchomp(string input, char chomp)
        {
            for (int i = 0; i < input.Length; i++)
            {
                if (input[i] != chomp) return input.Substring(i);
            }
            return "";
        }
    }

    struct AseMaterial
    {
        public string[] maps; // diffuse, bump, shine, selfillum
        public string shininess;
        public string specular_amount;
        public Vector3 self_illumination;
    }

    /// <summary>The subset of blunted::Triangle used by the loader.</summary>
    sealed class AseTriangle
    {
        public readonly Vector3[] vertices = new Vector3[3];
        public readonly Vector3[] normals = new Vector3[3];
        public readonly Vector3[] tangents = new Vector3[3];
        public readonly Vector3[] biTangents = new Vector3[3];
        public readonly Vector3[,] textureVertices = new Vector3[3, 8]; // [pos][texture unit]

        public Vector3 GetTextureVertex(int pos) { return textureVertices[pos, 0]; }

        public void CalculateTangents()
        {
            // http://www.3dkingdoms.com/weekly/weekly.php?a=37
            Vector3 edge1 = vertices[1] - vertices[0];
            Vector3 edge2 = vertices[2] - vertices[0];
            Vector3 edge1uv = GetTextureVertex(1) - GetTextureVertex(0);
            Vector3 edge2uv = GetTextureVertex(2) - GetTextureVertex(0);

            float cp = edge1uv.y * edge2uv.x - edge1uv.x * edge2uv.y;

            if (cp != 0.0f)
            {
                float mul = 1.0f / cp;
                for (int v = 0; v < 3; v++)
                {
                    tangents[v] = (edge1 * -edge2uv.y + edge2 * edge1uv.y) * mul;
                    biTangents[v] = (edge1 * -edge2uv.x + edge2 * edge1uv.x) * mul;
                    tangents[v].Normalize();
                    biTangents[v].Normalize();

                    // handedness check (we want a left handed TBN)
                    Vector3 crossProduct = normals[v].GetCrossProduct(tangents[v]);
                    float dotProduct = crossProduct.GetDotProduct(biTangents[v]);
                    if (dotProduct > 0.0f)
                    {
                        biTangents[v] = -biTangents[v];
                    }
                }
            }
            else
            {
                for (int v = 0; v < 3; v++)
                {
                    // no texture coords; make something up
                    tangents[v].Set(1, 0, 0);
                    biTangents[v].Set(0, 1, 0);
                }
            }
        }
    }

    public sealed class ASELoader
    {
        int triangleCount;

        public int TriangleCount => triangleCount;

        public void Load(string contents, GeometryData resource)
        {
            triangleCount = 0;
            AseTree data = AseTree.Load(contents);
            Build(data, resource);
        }

        void Build(AseTree data, GeometryData resource)
        {
            System.Diagnostics.Debug.Assert(data.FindTree("SCENE") != null);

            var materialList = new List<AseMaterial>();
            AseTree material_list = data.FindTree("MATERIAL_LIST");
            int material_count = atoi(material_list.entries[0].values[0]);
            for (int m = 0; m < material_count; m++)
            {
                AseTree material_tree = material_list.entries[m + 1].subtree;

                AseTreeEntry shine = material_tree.FindEntry("MATERIAL_SHINE");
                AseTreeEntry shinestrength = material_tree.FindEntry("MATERIAL_SHINESTRENGTH");
                AseTreeEntry self_illumination = material_tree.FindEntry("MATERIAL_SELFILLUM");

                AseTree[] maps =
                {
                    material_tree.FindTree("MAP_DIFFUSE"),
                    material_tree.FindTree("MAP_BUMP"),
                    material_tree.FindTree("MAP_SHINE"),
                    material_tree.FindTree("MAP_SELFILLUM")
                };

                var mat = new AseMaterial { maps = new string[4] };
                for (int i = 0; i < 4; i++)
                {
                    if (maps[i] != null)
                    {
                        AseTreeEntry bitmap = maps[i].FindEntry("BITMAP");
                        string s = bitmap.values[0];
                        mat.maps[i] = s.Substring(1, s.Length - 2);
                    }
                    else
                    {
                        mat.maps[i] = i == 0 ? "orange.jpg" : "";
                    }
                }
                mat.shininess = shine.values[0];
                mat.specular_amount = shinestrength.values[0];
                mat.self_illumination.Set((float)atof(self_illumination.values[0]));
                materialList.Add(mat);
            }

            for (int i = 0; i < data.entries.Count; i++)
            {
                if (data.entries[i].name == "GEOMOBJECT")
                {
                    if (data.entries[i].subtree != null && data.entries[i].subtree.entries.Count > 0)
                    {
                        BuildTriangleMesh(data.entries[i].subtree, resource, materialList);
                    }
                }
            }
        }

        static void Fatal(string message) { Log.Fatal("ASELoader", "BuildTriangleMesh", message); }

        void BuildTriangleMesh(AseTree data, GeometryData resource, List<AseMaterial> materialList)
        {
            AseTree tree_node_tm = data.FindTree("NODE_TM");
            if (tree_node_tm == null) Fatal("subtree NODE_TM not found");
            AseTree tree_mesh = data.FindTree("MESH");
            if (tree_mesh == null) Fatal("subtree MESH not found");

            AseTreeEntry entry_mesh_numvertex = tree_mesh.FindEntry("MESH_NUMVERTEX");
            if (entry_mesh_numvertex == null) Fatal("tree entry MESH_NUMVERTEX not found");
            int numvertex = atoi(entry_mesh_numvertex.values[0]);

            AseTreeEntry entry_mesh_numtvertex = tree_mesh.FindEntry("MESH_NUMTVERTEX");
            if (entry_mesh_numtvertex == null) Fatal("tree entry MESH_NUMTVERTEX not found");
            int numtvertex = atoi(entry_mesh_numtvertex.values[0]);

            AseTreeEntry entry_mesh_numfaces = tree_mesh.FindEntry("MESH_NUMFACES");
            if (entry_mesh_numfaces == null) Fatal("tree entry MESH_NUMFACES not found");
            int numfaces = atoi(entry_mesh_numfaces.values[0]);

            int numtfaces = 0;
            if (numtvertex > 0)
            {
                AseTreeEntry entry_mesh_numtfaces = tree_mesh.FindEntry("MESH_NUMTVFACES"); // notice the 3ds .ase export typo ('v')
                if (entry_mesh_numtfaces == null) Fatal("tree entry MESH_NUMTFACES not found");
                numtfaces = atoi(entry_mesh_numtfaces.values[0]);
            }

            AseTree tree_mesh_vertex_list = tree_mesh.FindTree("MESH_VERTEX_LIST");
            if (tree_mesh_vertex_list == null) Fatal("subtree MESH_VERTEX_LIST not found");
            AseTree tree_mesh_face_list = tree_mesh.FindTree("MESH_FACE_LIST");
            if (tree_mesh_face_list == null) Fatal("subtree MESH_FACE_LIST not found");
            AseTree tree_mesh_tvertex_list = null;
            if (numtvertex > 0)
            {
                tree_mesh_tvertex_list = tree_mesh.FindTree("MESH_TVERTLIST");
                if (tree_mesh_tvertex_list == null) Fatal("subtree MESH_TVERTLIST not found");
            }
            AseTree tree_mesh_tface_list = null;
            if (numtfaces > 0)
            {
                tree_mesh_tface_list = tree_mesh.FindTree("MESH_TFACELIST");
                if (tree_mesh_tface_list == null) Fatal("subtree MESH_TFACELIST not found");
            }
            AseTree tree_mesh_normals = tree_mesh.FindTree("MESH_NORMALS");
            if (tree_mesh_normals == null) Fatal("subtree MESH_NORMALS not found");

            // vertices
            var vertex_cache = new Vector3[numvertex];
            if (tree_mesh_vertex_list.entries.Count != numvertex) Fatal("numvertex and tree_mesh_vertex_list->entries.size() differ! Loader corrupt?");
            for (int i = 0; i < tree_mesh_vertex_list.entries.Count; i++)
            {
                AseTreeEntry entry = tree_mesh_vertex_list.entries[i];
                int index = atoi(entry.values[0]);
                if (index >= numvertex) Fatal("vertex index larger than numvertex! Loader corrupt?");
                vertex_cache[index].x = (float)atof(entry.values[1]);
                vertex_cache[index].y = (float)atof(entry.values[2]);
                vertex_cache[index].z = (float)atof(entry.values[3]);
            }

            // faces
            if (tree_mesh_face_list.entries.Count != numfaces) Fatal("numfaces and tree_mesh_face_list->entries.size() differ! Loader corrupt?");
            var triangles = new List<AseTriangle>(numfaces);
            for (int i = 0; i < tree_mesh_face_list.entries.Count; i++)
            {
                var triangle = new AseTriangle();
                AseTreeEntry entry = tree_mesh_face_list.entries[i];
                if (atoi(entry.values[0]) >= numfaces) Fatal("Face index larger than numfaces! Loader corrupt?");
                triangle.vertices[0] = vertex_cache[atoi(entry.values[2])];
                triangle.vertices[1] = vertex_cache[atoi(entry.values[4])];
                triangle.vertices[2] = vertex_cache[atoi(entry.values[6])];
                triangles.Add(triangle);
            }

            // normals (rotated by the node transform's rotation rows)
            Matrix3 rotation_matrix = new Matrix3();
            rotation_matrix.m0 = (float)atof(tree_node_tm.entries[4].values[0]);
            rotation_matrix.m1 = (float)atof(tree_node_tm.entries[4].values[1]);
            rotation_matrix.m2 = (float)atof(tree_node_tm.entries[4].values[2]);
            rotation_matrix.m3 = (float)atof(tree_node_tm.entries[5].values[0]);
            rotation_matrix.m4 = (float)atof(tree_node_tm.entries[5].values[1]);
            rotation_matrix.m5 = (float)atof(tree_node_tm.entries[5].values[2]);
            rotation_matrix.m6 = (float)atof(tree_node_tm.entries[6].values[0]);
            rotation_matrix.m7 = (float)atof(tree_node_tm.entries[6].values[1]);
            rotation_matrix.m8 = (float)atof(tree_node_tm.entries[6].values[2]);
            NormalizeRow(ref rotation_matrix.m0, ref rotation_matrix.m1, ref rotation_matrix.m2);
            NormalizeRow(ref rotation_matrix.m3, ref rotation_matrix.m4, ref rotation_matrix.m5);
            NormalizeRow(ref rotation_matrix.m6, ref rotation_matrix.m7, ref rotation_matrix.m8);

            if (tree_mesh_normals.entries.Count / 4 != numfaces) Fatal("numfaces and tree_mesh_normals->entries.size() * 4 differ! Loader corrupt?");
            for (int i = 0; i < tree_mesh_normals.entries.Count; i += 4)
            {
                AseTreeEntry entry_normal = tree_mesh_normals.entries[i];
                for (int v = 0; v < 3; v++)
                {
                    AseTreeEntry entry_vertexnormal = tree_mesh_normals.entries[i + v + 1];
                    Vector3 normal3 = new Vector3((float)atof(entry_vertexnormal.values[1]), (float)atof(entry_vertexnormal.values[2]), (float)atof(entry_vertexnormal.values[3]));
                    normal3 = normal3 * rotation_matrix;
                    normal3.Normalize();
                    triangles[atoi(entry_normal.values[0])].normals[v] = normal3;
                }
            }

            // texture vertices
            if (numtvertex > 0)
            {
                var tvertex_cache = new Vector3[numtvertex];
                if (tree_mesh_tvertex_list.entries.Count != numtvertex) Fatal("numtvertex and tree_mesh_tvertex_list->entries.size() differ! Loader corrupt?");
                for (int i = 0; i < tree_mesh_tvertex_list.entries.Count; i++)
                {
                    AseTreeEntry entry = tree_mesh_tvertex_list.entries[i];
                    int index = atoi(entry.values[0]);
                    if (index >= numtvertex) Fatal("tvertex index larger than numtvertex! Loader corrupt?");
                    tvertex_cache[index].x = (float)atof(entry.values[1]);
                    tvertex_cache[index].y = (float)-atof(entry.values[2]);
                    tvertex_cache[index].z = (float)atof(entry.values[3]);
                }

                // texture faces
                if (tree_mesh_tface_list.entries.Count != numtfaces) Fatal("numtfaces and tree_mesh_tface_list->entries.size() differ! Loader corrupt?");
                for (int i = 0; i < tree_mesh_tface_list.entries.Count; i++)
                {
                    AseTreeEntry entry = tree_mesh_tface_list.entries[i];
                    int face = atoi(entry.values[0]);
                    if (face >= numtfaces) Fatal("tface index larger than numtfaces! Loader corrupt?");
                    for (int x = 0; x < 3; x++)
                    {
                        int texunit = x;
                        if (texunit > 0) texunit++;
                        triangles[face].textureVertices[0, texunit] = tvertex_cache[atoi(entry.values[1])];
                        triangles[face].textureVertices[1, texunit] = tvertex_cache[atoi(entry.values[2])];
                        triangles[face].textureVertices[2, texunit] = tvertex_cache[atoi(entry.values[3])];
                    }
                }
            }

            int tmeshsize = triangles.Count * 3 * 3 * GeometryData.TriangleMeshElementCount;
            float[] rawTriangleMesh = new float[tmeshsize];
            int block = triangles.Count * 9;
            for (int t = 0; t < triangles.Count; t++)
            {
                triangles[t].CalculateTangents();
                for (int v = 0; v < 3; v++)
                {
                    Put(rawTriangleMesh, 0 * block + t * 9 + v * 3, triangles[t].vertices[v]);
                    Put(rawTriangleMesh, 1 * block + t * 9 + v * 3, triangles[t].normals[v]);
                    Put(rawTriangleMesh, 2 * block + t * 9 + v * 3, triangles[t].GetTextureVertex(v));
                    Put(rawTriangleMesh, 3 * block + t * 9 + v * 3, triangles[t].tangents[v]);
                    Put(rawTriangleMesh, 4 * block + t * 9 + v * 3, triangles[t].biTangents[v]);
                }
            }

            triangleCount += triangles.Count;

            Material material = new Material();
            int material_reference = -1;
            AseTreeEntry entry_material_ref = data.FindEntry("MATERIAL_REF");
            if (entry_material_ref != null) material_reference = atoi(entry_material_ref.values[0]);
            if (material_reference != -1)
            {
                AseMaterial m = materialList[material_reference];
                material.diffuseTexture = m.maps[0];
                if (m.maps[1].Length > 0) material.normalTexture = m.maps[1];
                if (m.maps[2].Length > 0) material.specularTexture = m.maps[2];
                if (m.maps[3].Length > 0) material.illuminationTexture = m.maps[3];
                material.shininess = (float)atof(m.shininess);
                material.specular_amount = (float)atof(m.specular_amount);
                material.self_illumination = m.self_illumination;
            }

            resource.AddTriangleMesh(material, rawTriangleMesh, tmeshsize, new int[0]);
        }

        static void Put(float[] array, int offset, Vector3 v)
        {
            array[offset] = v.x;
            array[offset + 1] = v.y;
            array[offset + 2] = v.z;
        }

        /// <summary>bluntmath normalize(real v[3]): f = 1.0f / sqrt(dot) (float overloads, libc++).</summary>
        static void NormalizeRow(ref float a, ref float b, ref float c)
        {
            float dot = a * a + b * b + c * c;
            float f = 1.0f / System.MathF.Sqrt(dot);
            a *= f;
            b *= f;
            c *= f;
        }
    }
}
