// Port of GetVertexColors() from src/gamedefines.cpp.
// Original: written by bastiaan konings schuiling 2008 - 2015, public domain.
//
// The fullbody mesh stores its skinning in the 3ds Max vertex colours: per vertex 3 channels, each
// (0..255) encodes jointID * 10 + weight * 9 (see HumanoidBase::PrepareFullbodyModel / FullbodyModel).
// The ASE loader ignores vertex colours, so they are read here with a separate line scanner, keyed by
// the raw vertex position (exact float match with the ASE loader's positions).

using System;
using System.Collections.Generic;
using GameplayFootball.Blunted;
using Vector3 = GameplayFootball.Blunted.Vector3;

namespace GameplayFootball
{
    public static class VertexColors
    {
        public const string FullbodyFile = "media/objects/players/models/fullbody.ase";

        struct index3 { public int i0, i1, i2; public int this[int v] => v == 0 ? i0 : v == 1 ? i1 : i2; }

        /// <summary>std::map&lt;Vector3, Vector3&gt; (ordered by Vector3::operator&lt;) of vertex position -> colour (0..255).</summary>
        public static SortedDictionary<Vector3, Vector3> GetVertexColors(IGameFileSystem fileSystem, string filename = FullbodyFile)
        {
            var colorCoords = new SortedDictionary<Vector3, Vector3>();

            var vertices = new List<Vector3>();
            var colors = new List<Vector3>();
            var faces = new List<index3>();
            var colorFaces = new List<index3>();

            if (!fileSystem.Exists(filename)) Log.Fatal("", "GetVertexColors", "file not found or empty: " + filename);

            foreach (string line_str in StringUtils.file_to_vector(fileSystem.ReadAllText(filename)))
            {
                List<string> tokens = StringUtils.tokenize(line_str, " \t");
                if (tokens.Count == 0) continue;

                if (tokens[0] == "*MESH_NORMALS")
                { // end of useful block

                    // complete previous object
                    for (int i = 0; i < colorFaces.Count; i++)
                    {
                        for (int v = 0; v < 3; v++)
                        {
                            Vector3 coord = vertices[faces[i][v]];
                            Vector3 color = colors[colorFaces[i][v]];
                            if (!colorCoords.ContainsKey(coord)) colorCoords.Add(coord, color);
                        }
                    }

                    // start recording a new object
                    vertices.Clear();
                    colors.Clear();
                    faces.Clear();
                    colorFaces.Clear();
                }

                if (tokens[0] == "*MESH_VERTEX")
                {
                    vertices.Add(new Vector3((float)StringUtils.atof(tokens[2]), (float)StringUtils.atof(tokens[3]), (float)StringUtils.atof(tokens[4])));
                }

                if (tokens[0] == "*MESH_FACE")
                {
                    faces.Add(new index3 { i0 = StringUtils.atoi(tokens[3]), i1 = StringUtils.atoi(tokens[5]), i2 = StringUtils.atoi(tokens[7]) });
                }

                if (tokens[0] == "*MESH_VERTCOL")
                {
                    Vector3 bla = new Vector3((float)StringUtils.atof(tokens[2]), (float)StringUtils.atof(tokens[3]), (float)StringUtils.atof(tokens[4]));
                    bla = bla * 255;
                    // C round(): half away from zero
                    bla.x = MathF.Round(bla.x, MidpointRounding.AwayFromZero);
                    bla.y = MathF.Round(bla.y, MidpointRounding.AwayFromZero);
                    bla.z = MathF.Round(bla.z, MidpointRounding.AwayFromZero);
                    colors.Add(bla);
                }

                if (tokens[0] == "*MESH_CFACE")
                {
                    colorFaces.Add(new index3 { i0 = StringUtils.atoi(tokens[2]), i1 = StringUtils.atoi(tokens[3]), i2 = StringUtils.atoi(tokens[4]) });
                }
            }

            return colorCoords;
        }
    }
}
