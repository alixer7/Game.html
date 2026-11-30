// Port of blunted2/src/scene/scene3d/node.{hpp,cpp} - the scene graph node (no rendering).
// Original: written by bastiaan konings schuiling 2008 - 2014, public domain.
//
// Child order is significant and kept: GetNodes() order defines the joint indices that the
// fullbody mesh's vertex colours refer to (HumanoidBase::PrepareFullbodyModel).

using System.Collections.Generic;

namespace GameplayFootball.Blunted
{
    public sealed class Node : Spatial
    {
        readonly List<Node> nodes = new List<Node>();
        readonly List<SceneObject> objects = new List<SceneObject>();

        public Node(string name) : base(name)
        {
            aabb.Reset();
            aabbDirty = false;
        }

        /// <summary>
        /// Deep copy (C++ Node(const Node &amp;source, const std::string &amp;postfix, scene3D)): child nodes
        /// and objects are copied, names get the postfix. Geometry objects share their GeometryData
        /// unless the copy is made dynamic (the original fetches a named copy of the resource).
        /// </summary>
        public Node(Node source, string postfix) : base(source)
        {
            SetName(source.GetName() + postfix);

            var gatherNodes = new List<Node>();
            source.GetNodes(gatherNodes);
            for (int i = 0; i < gatherNodes.Count; i++)
            {
                AddNode(new Node(gatherNodes[i], postfix));
            }

            var gatherObjects = new List<SceneObject>();
            source.GetObjects(gatherObjects, false);
            for (int i = 0; i < gatherObjects.Count; i++)
            {
                AddObject(gatherObjects[i].Copy(postfix));
            }
        }

        public override void Exit()
        {
            for (int i = 0; i < objects.Count; i++) objects[i].Exit();
            objects.Clear();
            for (int i = 0; i < nodes.Count; i++) nodes[i].Exit();
            nodes.Clear();
        }

        public void AddNode(Node node)
        {
            nodes.Add(node);
            node.SetParent(this);
            node.RecursiveUpdateSpatialData(e_SpatialDataType.e_SpatialDataType_Both);
            InvalidateBoundingVolume();
        }

        public void DeleteNode(Node node)
        {
            int i = nodes.IndexOf(node);
            if (i >= 0)
            {
                nodes[i].Exit();
                nodes.RemoveAt(i);
            }
            InvalidateBoundingVolume();
        }

        public void GetNodes(List<Node> gatherNodes, bool recurse = false)
        {
            for (int i = 0; i < nodes.Count; i++)
            {
                gatherNodes.Add(nodes[i]);
                if (recurse) nodes[i].GetNodes(gatherNodes, recurse);
            }
        }

        public Node GetNode(string name)
        {
            for (int i = 0; i < nodes.Count; i++)
            {
                if (nodes[i].GetName() == name) return nodes[i];
            }
            return null;
        }

        public void AddObject(SceneObject obj)
        {
            System.Diagnostics.Debug.Assert(obj != null);
            objects.Add(obj);
            obj.SetParent(this);
            obj.RecursiveUpdateSpatialData(e_SpatialDataType.e_SpatialDataType_Both);
            InvalidateBoundingVolume();
        }

        public SceneObject GetObject(string name)
        {
            for (int i = 0; i < objects.Count; i++)
            {
                if (objects[i].GetName() == name) return objects[i];
            }
            return null;
        }

        public void DeleteObject(string name, bool exitObject = true)
        {
            for (int i = 0; i < objects.Count; i++)
            {
                if (objects[i].GetName() == name)
                {
                    if (exitObject) objects[i].Exit();
                    objects[i].SetParent(null);
                    objects.RemoveAt(i);
                    break;
                }
            }
            InvalidateBoundingVolume();
        }

        public void DeleteObject(SceneObject obj, bool exitObject = true)
        {
            int i = objects.IndexOf(obj);
            if (i >= 0)
            {
                if (exitObject) objects[i].Exit();
                objects[i].SetParent(null);
                objects.RemoveAt(i);
            }
            else Log.Error("Node", "DeleteObject", "Object " + obj.GetName() + " not found among node " + GetName() + "'s children!");
            aabbDirty = true;
        }

        /// <summary>C++ GetObjects(list, recurse): this node's objects first, then each child subtree.</summary>
        public void GetObjects(List<SceneObject> gatherObjects, bool recurse = true)
        {
            for (int i = 0; i < objects.Count; i++) gatherObjects.Add(objects[i]);
            if (recurse)
            {
                for (int i = 0; i < nodes.Count; i++) nodes[i].GetObjects(gatherObjects, recurse);
            }
        }

        /// <summary>C++ GetObjects&lt;T&gt;(targetObjectType, list, recurse).</summary>
        public void GetObjects<T>(e_ObjectType targetObjectType, List<T> gatherObjects, bool recurse = true) where T : SceneObject
        {
            for (int i = 0; i < objects.Count; i++)
            {
                if (objects[i].GetObjectType() == targetObjectType) gatherObjects.Add((T)objects[i]);
            }
            if (recurse)
            {
                for (int i = 0; i < nodes.Count; i++) nodes[i].GetObjects(targetObjectType, gatherObjects, recurse);
            }
        }

        public override void RecursiveUpdateSpatialData(e_SpatialDataType spatialDataType)
        {
            InvalidateSpatialData();
            InvalidateBoundingVolume();
            for (int i = 0; i < nodes.Count; i++) nodes[i].RecursiveUpdateSpatialData(spatialDataType);
            for (int i = 0; i < objects.Count; i++) objects[i].RecursiveUpdateSpatialData(spatialDataType);
        }

        public override AABB GetAABB()
        {
            if (aabbDirty)
            {
                AABB tmp = AABB.Empty;
                for (int i = 0; i < nodes.Count; i++) tmp.Add(nodes[i].GetAABB());
                for (int i = 0; i < objects.Count; i++) tmp.Add(objects[i].GetAABB());
                aabbDirty = false;
                aabb = tmp;
            }
            return aabb;
        }

        public int NodeCount => nodes.Count;
        public int ObjectCount => objects.Count;
    }
}
