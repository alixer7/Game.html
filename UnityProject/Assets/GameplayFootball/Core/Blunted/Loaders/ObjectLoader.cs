// Port of blunted2/src/utils/objectloader.{hpp,cpp} - loads ".object" scene descriptions into Nodes.
// Original: written by bastiaan konings schuiling 2008 - 2014, public domain.
//
// Note on ORDER: <object> children are a std::multimap, so they are processed alphabetically by tag:
// geometry, light, name, node(s), position, rotation - not in file order. Child nodes keep file order
// among themselves. That order defines GetNodes() order and therefore the fullbody joint indices.

using System.Collections.Generic;
using static GameplayFootball.Blunted.StringUtils;

namespace GameplayFootball.Blunted
{
    public enum e_LightType
    {
        e_LightType_Directional,
        e_LightType_Point
    }

    /// <summary>Light object as described by .object files (rendering is done by Unity).</summary>
    public sealed class LightObject : SceneObject
    {
        public Vector3 color;
        public float radius;
        public e_LightType type = e_LightType.e_LightType_Point;
        public bool shadow;

        public LightObject(string name) : base(name, e_ObjectType.e_ObjectType_Light) { }

        LightObject(LightObject src) : base(src)
        {
            color = src.color;
            radius = src.radius;
            type = src.type;
            shadow = src.shadow;
        }

        public override SceneObject Copy(string postfix)
        {
            var copy = new LightObject(this);
            copy.SetName(GetName() + postfix);
            return copy;
        }

        public override void RecursiveUpdateSpatialData(e_SpatialDataType spatialDataType)
        {
            InvalidateSpatialData();
            InvalidateBoundingVolume();
        }
    }

    public sealed class ObjectLoader
    {
        readonly ResourceCache resources;

        public ObjectLoader(ResourceCache resources)
        {
            this.resources = resources;
        }

        public Node LoadObject(string filename)
        {
            return LoadObject(filename, new Vector3(0));
        }

        public Node LoadObject(string filename, Vector3 offset)
        {
            XMLLoader loader = new XMLLoader();
            XMLTree objectTree = loader.LoadFileContents(resources.FileSystem.ReadAllText(filename));
            return LoadObjectImpl(filename, objectTree.children[0].Value, offset);
        }

        Node LoadObjectImpl(string nodename, XMLTree objectTree, Vector3 offset)
        {
            Node objNode = new Node("objectnode: " + nodename);

            string dirpart = nodename.Substring(0, nodename.LastIndexOf('/') + 1);

            foreach (var objectIter in objectTree.children)
            {
                string objectName = "";
                Properties properties = new Properties();
                e_LocalMode localMode = e_LocalMode.e_LocalMode_Relative;

                if (objectIter.Key == "node")
                {
                    objNode.AddNode(LoadObjectImpl(dirpart, objectIter.Value, offset));
                }
                else if (objectIter.Key == "name")
                {
                    objectName = objectIter.Value.value;
                    objNode.SetName(objectName);
                }
                else if (objectIter.Key == "position")
                {
                    Vector3 position = GetVectorFromString(objectIter.Value.value) + offset;
                    objNode.SetPosition(position);
                }
                else if (objectIter.Key == "rotation")
                {
                    Quaternion rotation = GetQuaternionFromString(objectIter.Value.value);
                    objNode.SetRotation(rotation);
                }
                else if (objectIter.Key == "geometry")
                {
                    string aseFilename = "";
                    Vector3 position = new Vector3();
                    Quaternion rotation = Quaternion.Identity;

                    foreach (var iter in objectIter.Value.children)
                    {
                        if (iter.Key == "filename") aseFilename = iter.Value.value;
                        if (iter.Key == "name") objectName = iter.Value.value;
                        if (iter.Key == "position") position = GetVectorFromString(iter.Value.value) + offset;
                        if (iter.Key == "rotation") rotation = GetQuaternionFromString(iter.Value.value);
                        if (iter.Key == "properties") InterpretProperties(iter.Value.children, properties);
                        if (iter.Key == "localmode") localMode = InterpretLocalMode(iter.Value.value);
                    }

                    GeometryData geometry = resources.FetchGeometry(dirpart + aseFilename);
                    Geometry obj = new Geometry(objectName);
                    if (properties.GetBool("dynamic")) geometry.SetDynamic(true);
                    obj.SetProperties(properties);
                    obj.SetLocalMode(localMode);
                    obj.SetPosition(position);
                    obj.SetRotation(rotation);
                    obj.SetGeometryData(geometry);
                    objNode.AddObject(obj);
                }
                else if (objectIter.Key == "light")
                {
                    Vector3 position = new Vector3();
                    foreach (var iter in objectIter.Value.children)
                    {
                        if (iter.Key == "name") objectName = iter.Value.value;
                        if (iter.Key == "position") position = GetVectorFromString(iter.Value.value);
                        if (iter.Key == "properties") InterpretProperties(iter.Value.children, properties);
                        if (iter.Key == "localmode") localMode = InterpretLocalMode(iter.Value.value);
                    }
                    LightObject obj = new LightObject(objectName);
                    obj.SetLocalMode(localMode);
                    obj.color = GetVectorFromString(properties.Get("color"));
                    obj.radius = properties.GetReal("radius");
                    obj.type = properties.Get("type") == "directional" ? e_LightType.e_LightType_Directional : e_LightType.e_LightType_Point;
                    obj.shadow = properties.GetBool("shadow");
                    obj.SetPosition(position);
                    objNode.AddObject(obj);
                }
                else if (objectIter.Key == "joint")
                {
                    // physics joints (ODE) are not used by the football game
                    Log.Warning("ObjectLoader", "LoadObjectImpl", "<joint> ignored in " + nodename);
                }
            }

            return objNode;
        }

        static void InterpretProperties(List<KeyValuePair<string, XMLTree>> tree, Properties properties)
        {
            foreach (var prop in tree) properties.Set(prop.Key, prop.Value.value);
        }

        static e_LocalMode InterpretLocalMode(string value)
        {
            return value == "absolute" ? e_LocalMode.e_LocalMode_Absolute : e_LocalMode.e_LocalMode_Relative;
        }
    }
}
