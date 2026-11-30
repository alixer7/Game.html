// Renders one humanoid: the skinned fullbody mesh driven by the Core skeleton (never the other way round).
//
// Mirrors HumanoidBase::UpdateFullbodyNodes(): the body is placed at fullbodyOffset (the 2D player position) and
// every joint at (derivedPosition - fullbodyOffset) * zMultiplier with its derived rotation. The hairstyle follows
// joint 2 (neck) exactly like the original (position * z, rotation, no scaling of the hair mesh).

using System.Collections.Generic;
using GameplayFootball.Blunted;
using UnityEngine;
using BVector3 = GameplayFootball.Blunted.Vector3;

namespace GameplayFootball.Runtime
{
    public sealed class HumanoidView : MonoBehaviour
    {
        FullbodyModel model;
        Transform[] bones;
        SkinnedMeshRenderer skinnedRenderer;
        Transform hair;

        public SkinnedMeshRenderer Renderer => skinnedRenderer;

        /// <param name="diffuseOverride">per original material: the texture to use instead (kit, skin, hair colour)</param>
        public void Build(FullbodyModel model, GeometryData hairstyle, TextureLibrary textures,
                          System.Func<MaterializedTriangleMesh, Texture2D> diffuseOverride = null)
        {
            this.model = model;

            bones = new Transform[model.joints.Count];
            for (int j = 0; j < bones.Length; j++)
            {
                bones[j] = new GameObject(model.joints[j].node.GetName()).transform;
                bones[j].SetParent(transform, false);
            }

            var body = new GameObject("fullbody");
            body.transform.SetParent(transform, false);
            skinnedRenderer = body.AddComponent<SkinnedMeshRenderer>();
            skinnedRenderer.sharedMesh = FullbodyMeshBuilder.Build(model, "fullbody");
            skinnedRenderer.bones = bones;
            skinnedRenderer.rootBone = bones[0];
            skinnedRenderer.updateWhenOffscreen = true; // bounds follow the animated bones
            skinnedRenderer.sharedMaterials = GeometryMeshBuilder.BuildMaterials(model.GetGeometryData(), textures, "fullbody", diffuseOverride);

            if (hairstyle != null)
            {
                var hairObject = new GameObject("hairstyle");
                hair = hairObject.transform;
                hair.SetParent(transform, false);
                hairObject.AddComponent<MeshFilter>().sharedMesh = GeometryMeshBuilder.Build(hairstyle, "hairstyle");
                hairObject.AddComponent<MeshRenderer>().sharedMaterials = GeometryMeshBuilder.BuildMaterials(hairstyle, textures, "hairstyle", diffuseOverride);
            }
        }

        /// <summary>Copies the Core skeleton pose to the bones (call after every simulation step, or with interpolated poses).</summary>
        public void Sync(BVector3 fullbodyOffset)
        {
            transform.localPosition = fullbodyOffset.ToUnity();
            float z = model.zMultiplier;
            for (int j = 0; j < bones.Length; j++)
            {
                Node node = model.joints[j].node;
                bones[j].localPosition = ((node.GetDerivedPosition() - fullbodyOffset) * z).ToUnity();
                bones[j].localRotation = node.GetDerivedRotation().ToUnity();
            }
            if (hair != null && bones.Length > 2)
            {
                hair.localPosition = bones[2].localPosition;
                hair.localRotation = bones[2].localRotation;
            }
        }
    }
}
