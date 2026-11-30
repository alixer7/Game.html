// Port of blunted2/src/scene/object.{hpp,cpp}, scene/objects/geometry.{hpp,cpp} and
// scene/resources/geometrydata.{hpp,cpp} - without the renderer "interpreters" (Unity renders).
// Original: written by bastiaan konings schuiling 2008 - 2014, public domain.

using System.Collections.Generic;

namespace GameplayFootball.Blunted
{
    public enum e_ObjectType
    {
        e_ObjectType_Camera = 1,
        e_ObjectType_Image2D = 2,
        e_ObjectType_Geometry = 3,
        e_ObjectType_Skybox = 4,
        e_ObjectType_Light = 5,
        e_ObjectType_Joint = 6,
        e_ObjectType_AudioReceiver = 7,
        e_ObjectType_Sound = 8,
        e_ObjectType_Other = 9
    }

    /// <summary>C++ blunted::Object (renamed: "Object" clashes with System.Object).</summary>
    public abstract class SceneObject : Spatial
    {
        protected readonly e_ObjectType objectType;
        protected Properties properties = new Properties();
        bool enabled = true;

        protected SceneObject(string name, e_ObjectType objectType) : base(name)
        {
            this.objectType = objectType;
        }

        protected SceneObject(SceneObject src) : base(src)
        {
            objectType = src.objectType;
            properties = src.properties.Clone();
            enabled = src.enabled;
        }

        public e_ObjectType GetObjectType() { return objectType; }
        public bool IsEnabled() { return enabled; }
        public void Enable() { enabled = true; }
        public void Disable() { enabled = false; }

        public void SetProperties(Properties properties) { this.properties = properties; }
        public Properties GetProperties() { return properties; }

        public override void Exit() { }

        /// <summary>Base Object::RecursiveUpdateSpatialData is empty; subclasses override.</summary>
        public override void RecursiveUpdateSpatialData(e_SpatialDataType spatialDataType) { }

        /// <summary>
        /// ObjectFactory::CopyObject: the copy keeps the object's NAME (only node names get the postfix);
        /// the postfix only names copied resources (Geometry deep-copies its GeometryData).
        /// </summary>
        public abstract SceneObject Copy(string postfix);
    }

    public sealed class Material
    {
        public string diffuseTexture;     // texture file names as referenced by the .ase (null = none)
        public string normalTexture;
        public string specularTexture;
        public string illuminationTexture;
        public float shininess;
        public float specular_amount;
        public Vector3 self_illumination;
    }

    /// <summary>
    /// One sub mesh. vertices layout (as in the original): 5 element blocks, each triangles*9 floats:
    /// [positions][normals][texcoords][tangents][bitangents], 3 vertices per triangle, xyz per vertex.
    /// </summary>
    public sealed class MaterializedTriangleMesh
    {
        public Material material;
        public float[] vertices;
        public int verticesDataSize;
        public int[] indices = new int[0];

        public int TriangleCount => verticesDataSize / GeometryData.TriangleMeshElementCount / 9;
    }

    public sealed class GeometryData
    {
        public const int TriangleMeshElementCount = 5; // GetTriangleMeshElementCount()

        readonly List<MaterializedTriangleMesh> triangleMeshes = new List<MaterializedTriangleMesh>();
        AABB aabb;
        bool aabbDirty;
        bool isDynamic;

        public string IdentString;

        public GeometryData()
        {
            aabb.Reset();
            aabbDirty = false;
            isDynamic = false;
        }

        /// <summary>C++ GeometryData copy constructor (deep copy of the vertex arrays).</summary>
        public GeometryData Clone(string identString)
        {
            var copy = new GeometryData { IdentString = identString, isDynamic = isDynamic };
            for (int i = 0; i < triangleMeshes.Count; i++)
            {
                MaterializedTriangleMesh m = triangleMeshes[i];
                copy.triangleMeshes.Add(new MaterializedTriangleMesh
                {
                    material = m.material,
                    vertices = (float[])m.vertices.Clone(),
                    verticesDataSize = m.verticesDataSize,
                    indices = (int[])m.indices.Clone()
                });
            }
            copy.aabb = GetAABB();
            copy.aabbDirty = false;
            return copy;
        }

        public void SetDynamic(bool dynamic) { isDynamic = dynamic; }
        public bool IsDynamic() { return isDynamic; }

        public void AddTriangleMesh(Material material, float[] vertices, int verticesDataSize, int[] indices)
        {
            System.Diagnostics.Debug.Assert(indices.Length % 3 == 0);
            triangleMeshes.Add(new MaterializedTriangleMesh
            {
                material = material,
                vertices = vertices,
                verticesDataSize = verticesDataSize,
                indices = indices
            });
            aabb.Reset();
            aabbDirty = true;
        }

        public List<MaterializedTriangleMesh> GetTriangleMeshesRef() { return triangleMeshes; }

        public AABB GetAABB()
        {
            if (aabbDirty)
            {
                aabb.Reset();
                for (int i = 0; i < triangleMeshes.Count; i++)
                {
                    aabb.Add(GetTriangleMeshAABB(triangleMeshes[i].vertices, triangleMeshes[i].verticesDataSize, triangleMeshes[i].indices));
                }
                aabbDirty = false;
            }
            return aabb;
        }

        /// <summary>base/geometry/trianglemeshutils.cpp GetTriangleMeshAABB (non-indexed path; the game never uses indices).</summary>
        public static AABB GetTriangleMeshAABB(float[] vertices, int verticesDataSize, int[] indices)
        {
            AABB result = AABB.Empty;
            if (indices.Length == 0)
            {
                int triangles = verticesDataSize / TriangleMeshElementCount / 3 / 3;
                for (int t = 0; t < triangles; t++)
                {
                    for (int v = 0; v < 3; v++)
                    {
                        for (int i = 0; i < 3; i++)
                        {
                            float value = vertices[t * 9 + v * 3 + i];
                            if (value < result.minxyz[i]) result.minxyz[i] = value;
                            if (value > result.maxxyz[i]) result.maxxyz[i] = value;
                        }
                    }
                }
            }
            else
            {
                // FAITHFUL: the original indexes the float array with (index + component), not index * 3
                for (int t = 0; t < indices.Length / 3; t++)
                {
                    for (int v = 0; v < 3; v++)
                    {
                        for (int i = 0; i < 3; i++)
                        {
                            float value = vertices[indices[t * 3 + v] + i];
                            if (value < result.minxyz[i]) result.minxyz[i] = value;
                            if (value > result.maxxyz[i]) result.maxxyz[i] = value;
                        }
                    }
                }
            }
            result.MakeDirty();
            return result;
        }
    }

    public sealed class Geometry : SceneObject
    {
        GeometryData geometryData;

        public Geometry(string name) : base(name, e_ObjectType.e_ObjectType_Geometry) { }

        /// <summary>C++ Geometry(const Geometry &amp;src, postfix): the geometry data is copied (ResourceManager::FetchCopy).</summary>
        Geometry(Geometry src, string postfix) : base(src)
        {
            if (src.geometryData != null)
            {
                geometryData = src.geometryData.Clone(src.geometryData.IdentString + postfix);
            }
            InvalidateBoundingVolume();
        }

        public override SceneObject Copy(string postfix)
        {
            return new Geometry(this, postfix);
        }

        public override void Exit()
        {
            base.Exit();
            geometryData = null;
            InvalidateBoundingVolume();
        }

        public void SetGeometryData(GeometryData geometryData)
        {
            this.geometryData = geometryData;
            InvalidateBoundingVolume();
        }

        public GeometryData GetGeometryData() { return geometryData; }

        public override void RecursiveUpdateSpatialData(e_SpatialDataType spatialDataType)
        {
            InvalidateSpatialData();
            InvalidateBoundingVolume();
        }

        public override AABB GetAABB()
        {
            if (aabbDirty)
            {
                System.Diagnostics.Debug.Assert(geometryData != null);
                aabb = geometryData.GetAABB() * GetDerivedRotation() + GetDerivedPosition();
                aabbDirty = false;
            }
            return aabb;
        }
    }
}
