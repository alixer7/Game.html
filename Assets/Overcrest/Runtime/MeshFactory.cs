using Overcrest.Core;
using UnityEngine;
using UnityEngine.Rendering;

namespace Overcrest
{
    /// <summary>Copies the finished vertex and index buffers of the core into Unity meshes without converting anything.</summary>
    internal static class MeshFactory
    {
        public const MeshUpdateFlags Quiet = MeshUpdateFlags.DontValidateIndices | MeshUpdateFlags.DontRecalculateBounds | MeshUpdateFlags.DontResetBoneBounds | MeshUpdateFlags.DontNotifyMeshUsers;

        /// <summary>Matches the fields of <see cref="PackedVertex"/>.</summary>
        private static readonly VertexAttributeDescriptor[] SurfaceLayout =
        {
            new VertexAttributeDescriptor(VertexAttribute.Position, VertexAttributeFormat.Float32, 3),
            new VertexAttributeDescriptor(VertexAttribute.Normal, VertexAttributeFormat.SNorm16, 4),
            new VertexAttributeDescriptor(VertexAttribute.Tangent, VertexAttributeFormat.SNorm8, 4),
            new VertexAttributeDescriptor(VertexAttribute.Color, VertexAttributeFormat.UNorm8, 4),
            new VertexAttributeDescriptor(VertexAttribute.TexCoord0, VertexAttributeFormat.Float32, 2),
            new VertexAttributeDescriptor(VertexAttribute.TexCoord1, VertexAttributeFormat.Float16, 4),
            new VertexAttributeDescriptor(VertexAttribute.TexCoord2, VertexAttributeFormat.UNorm8, 4),
        };

        /// <summary>Matches the fields of <see cref="FxVertex"/>.</summary>
        private static readonly VertexAttributeDescriptor[] EffectLayout =
        {
            new VertexAttributeDescriptor(VertexAttribute.Position, VertexAttributeFormat.Float32, 3),
            new VertexAttributeDescriptor(VertexAttribute.TexCoord0, VertexAttributeFormat.Float32, 2),
            new VertexAttributeDescriptor(VertexAttribute.TexCoord1, VertexAttributeFormat.Float32, 4),
        };

        public static Mesh Surface(PackedMesh source, string name)
        {
            var mesh = new Mesh { name = name };
            int vertices = source.Vertices.Length, indices = source.Indices.Length;

            mesh.SetVertexBufferParams(vertices, SurfaceLayout);
            mesh.SetVertexBufferData(source.Vertices, 0, 0, vertices, 0, Quiet);
            mesh.SetIndexBufferParams(indices, IndexFormat.UInt16);
            mesh.SetIndexBufferData(source.Indices, 0, 0, indices, Quiet);

            var bounds = new Bounds();
            bounds.SetMinMax(source.Min.ToUnity(), source.Max.ToUnity());
            mesh.subMeshCount = 1;
            mesh.SetSubMesh(0, new SubMeshDescriptor(0, indices) { bounds = bounds, vertexCount = vertices }, Quiet);
            mesh.bounds = bounds;
            mesh.UploadMeshData(true);
            return mesh;
        }

        /// <summary>A mesh of quads that is written again and again. It starts out empty.</summary>
        public static Mesh Quads(int quads, string name)
        {
            var mesh = new Mesh { name = name };
            mesh.MarkDynamic();
            mesh.SetVertexBufferParams(quads * 4, EffectLayout);
            mesh.SetIndexBufferParams(quads * 6, IndexFormat.UInt32);
            mesh.SetIndexBufferData(FxMesh.Indices(quads), 0, 0, quads * 6, Quiet);
            mesh.subMeshCount = 1;
            ShowQuads(mesh, 0);
            mesh.bounds = Everywhere;
            return mesh;
        }

        /// <summary>Chooses how many quads of a dynamic mesh are drawn.</summary>
        public static void ShowQuads(Mesh mesh, int quads)
        {
            mesh.SetSubMesh(0, new SubMeshDescriptor(0, quads * 6) { bounds = Everywhere, vertexCount = quads * 4 }, Quiet);
        }

        /// <summary>For things that must never be culled.</summary>
        public static readonly Bounds Everywhere = new Bounds(Vector3.zero, new Vector3(40000, 40000, 40000));
    }
}
