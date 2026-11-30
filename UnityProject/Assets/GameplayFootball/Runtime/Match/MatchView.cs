// Draws a Match: stadium + goals (with the match's random adboards and the generated pitch), every player and official
// (skinned body with kit / skin / hair as the original's HumanoidBase picks them), the ball, the in-game camera
// (Match::GetCamera) and the random sun (Match::SetRandomSunParams). Reads the Core state only.

using System.Collections.Generic;
using GameplayFootball.Blunted;
using UnityEngine;
using BVector3 = GameplayFootball.Blunted.Vector3;
using BQuaternion = GameplayFootball.Blunted.Quaternion;
using UMaterial = UnityEngine.Material;
using Quaternion = UnityEngine.Quaternion;

namespace GameplayFootball.Runtime
{
    public sealed class MatchView
    {
        readonly Match match;
        readonly TextureLibrary textures;
        readonly ResourceCache resources;
        readonly IGameFileSystem fs;

        Transform root;
        Camera camera;
        Light sun;
        Transform ballView;
        readonly List<(PlayerBase player, HumanoidView view)> bodies = new List<(PlayerBase, HumanoidView)>();
        readonly List<UMaterial> pitchMaterials = new List<UMaterial>();
        readonly List<int> pitchChunk = new List<int>();

        // camera of the previous / current step, interpolated at render rate
        BVector3 camPosPrev, camPosCur;
        BQuaternion camRotPrev = BQuaternion.Identity, camRotCur = BQuaternion.Identity;
        BVector3 ballPrev, ballCur;
        BQuaternion ballRotPrev = BQuaternion.Identity, ballRotCur = BQuaternion.Identity;
        float fov = 30, nearCap = 1, farCap = 300;

        public Camera Camera => camera;

        public MatchView(Match match, IGameFileSystem fs, ResourceCache resources, TextureLibrary textures)
        {
            this.match = match;
            this.fs = fs;
            this.resources = resources;
            this.textures = textures;
        }

        Texture2D Tex(string path) { return DefaultGameData.FindTexture(textures, path); }

        // ------------------------------------------------------------------------------------------- build

        public void Build(Node stadiumNode, Node goalsNode, Node ballNode)
        {
            root = new GameObject("Match (view)").transform;

            if (stadiumNode != null) BuildStatic(stadiumNode, "Stadium");
            if (goalsNode != null) BuildStatic(goalsNode, "Goals");

            var players = new List<Player>();
            match.GetActiveTeamPlayers(0, players);
            match.GetActiveTeamPlayers(1, players);
            foreach (Player p in players) AddBody(p, p.GetKit());
            var officials = new List<PlayerBase>();
            match.GetOfficialPlayers(officials);
            foreach (PlayerBase o in officials) AddBody(o, "media/objects/players/textures/referee_kit.png");

            var ball = new GameObject("Ball");
            ball.transform.SetParent(root, false);
            if (ballNode != null) BuildStatic(ballNode, "Ball mesh", ball.transform);
            ballView = ball.transform;

            camera = Camera.main;
            if (camera == null)
            {
                camera = new GameObject("Main Camera").AddComponent<Camera>();
                camera.tag = "MainCamera";
            }
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(0.04f, 0.06f, 0.1f);

            sun = new GameObject("Sun").AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.shadows = LightShadows.Soft;
            sun.transform.SetParent(root, false);
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.55f, 0.6f, 0.68f);
            RenderSettings.ambientEquatorColor = new Color(0.42f, 0.45f, 0.42f);
            RenderSettings.ambientGroundColor = new Color(0.2f, 0.25f, 0.15f);
            UpdateSun();

            Snapshot();
            Snapshot();
        }

        void BuildStatic(Node node, string name, Transform parent = null)
        {
            IReadOnlyDictionary<MaterializedTriangleMesh, string> adboards = match.GetAdboardAssignments();
            var geoms = new List<Geometry>();
            node.GetObjects(e_ObjectType.e_ObjectType_Geometry, geoms, true);
            foreach (Geometry g in geoms)
            {
                GeometryData data = g.GetGeometryData();
                if (data == null) continue;

                // merge triangle meshes by (effective) texture: adboards keep their match-chosen texture
                string Key(MaterializedTriangleMesh m)
                {
                    if (adboards.TryGetValue(m, out string ad)) return "ad:" + ad;
                    return (m.material?.diffuseTexture ?? "") + "|" + (m.material?.normalTexture ?? "");
                }
                Mesh mesh = GeometryMeshBuilder.BuildMerged(data, g.GetName(), Key, out List<string> keys, out List<MaterializedTriangleMesh> reps);

                var materials = new UMaterial[keys.Count];
                for (int i = 0; i < keys.Count; i++)
                {
                    MaterializedTriangleMesh m = reps[i];
                    Texture2D over = keys[i].StartsWith("ad:") ? Tex(keys[i].Substring(3)) : null;
                    materials[i] = MaterialFactory.Create(m.material, textures, name + "#" + i, over);
                    string file = m.material?.diffuseTexture != null ? StringUtils.get_file_name(m.material.diffuseTexture) : "";
                    if (file.StartsWith("pitch_0") && file.Length > 8)
                    {
                        pitchMaterials.Add(materials[i]);
                        pitchChunk.Add(file[7] - '1');
                    }
                    if (file == "goalnetting.png" || file.StartsWith("crowd") || file == "hekje.png") MakeCutout(materials[i]);
                }

                var go = new GameObject(name + ": " + g.GetName());
                go.transform.SetParent(parent != null ? parent : root, false);
                if (parent == null)
                {
                    go.transform.position = g.GetDerivedPosition().ToUnity();
                    go.transform.rotation = g.GetDerivedRotation().ToUnity();
                }
                else
                {
                    go.transform.localPosition = g.GetDerivedPosition().ToUnity();
                    go.transform.localRotation = g.GetDerivedRotation().ToUnity();
                }
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                var r = go.AddComponent<MeshRenderer>();
                r.sharedMaterials = materials;
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
                r.receiveShadows = true;
            }
        }

        static void MakeCutout(UMaterial m)
        {
            if (m.HasProperty("_AlphaClip")) { m.SetFloat("_AlphaClip", 1); m.EnableKeyword("_ALPHATEST_ON"); }
            if (m.HasProperty("_Cutoff")) m.SetFloat("_Cutoff", 0.35f);
            if (m.HasProperty("_Mode")) { m.SetFloat("_Mode", 1); m.EnableKeyword("_ALPHATEST_ON"); }
            m.renderQueue = (int)UnityEngine.Rendering.RenderQueue.AlphaTest;
        }

        void AddBody(PlayerBase p, string kitPath)
        {
            HumanoidBase humanoid = p.GetHumanoid();
            FullbodyModel model = humanoid.GetFullbodyModel();
            if (model == null) return;

            PlayerData data = p.GetPlayerData();
            string hairFile = "media/objects/players/hairstyles/" + data.GetHairStyle() + ".ase";
            GeometryData hair = fs.Exists(hairFile) ? resources.FetchGeometry(hairFile) : null;

            Texture2D skin = Tex("media/objects/players/textures/skin0" + data.GetSkinColor() + ".png");
            Texture2D kit = Tex(kitPath);
            Texture2D hairTex = Tex("media/objects/players/textures/hair/" + data.GetHairColor() + ".png");

            // HumanoidBase: "skin.jpg" -> skin0<n>, "kit_template.png" -> the kit; the hairstyle gets the hair colour
            Texture2D Override(MaterializedTriangleMesh m)
            {
                string path = m.material?.diffuseTexture;
                if (path == null) return null;
                string file = StringUtils.get_file_name(path);
                if (file == "skin.jpg") return skin;
                if (file == "kit_template.png") return kit;
                if (path.Replace('\\', '/').Contains("/hair/")) return hairTex;
                return null;
            }

            var view = new GameObject((p is Player pl ? pl.GetTeam().GetTeamData().GetShortName() + " " : "Official ") + data.GetLastName()).AddComponent<HumanoidView>();
            view.transform.SetParent(root, false);
            view.Build(model, hair, textures, Override);
            foreach (Renderer r in view.GetComponentsInChildren<Renderer>()) { r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On; r.receiveShadows = true; }
            bodies.Add((p, view));
        }

        public void SetPitchTextures(PitchTextures pitch)
        {
            for (int i = 0; i < pitchMaterials.Count; i++)
            {
                int c = pitchChunk[i];
                if (c < 0 || c > 3 || pitch.diffuse[c] == null) continue;
                UMaterial m = pitchMaterials[i];
                m.mainTexture = pitch.diffuse[c];
                if (m.HasProperty("_BaseMap")) m.SetTexture("_BaseMap", pitch.diffuse[c]);
                if (pitch.normal[c] != null && m.HasProperty("_BumpMap"))
                {
                    m.SetTexture("_BumpMap", pitch.normal[c]);
                    m.EnableKeyword("_NORMALMAP");
                }
                if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", 0.15f);
                if (m.HasProperty("_Glossiness")) m.SetFloat("_Glossiness", 0.15f);
            }
        }

        public void UpdateSun()
        {
            BVector3 sunPos = match.GetSunPosition();
            BVector3 color = match.GetSunColor();
            UnityEngine.Vector3 toSun = sunPos.ToUnity().normalized;
            sun.transform.rotation = Quaternion.LookRotation(-toSun);
            float m = Mathf.Max(1.0f, Mathf.Max(color.x, Mathf.Max(color.y, color.z)));
            sun.color = new Color(color.x / m, color.y / m, color.z / m);
            sun.intensity = 1.25f * m;
        }

        // ------------------------------------------------------------------------------------------- per step / frame

        /// <summary>Call after every simulation step.</summary>
        public void Snapshot()
        {
            camPosPrev = camPosCur;
            camRotPrev = camRotCur;
            ballPrev = ballCur;
            ballRotPrev = ballRotCur;
            match.GetCamera(out BQuaternion orientation, out BQuaternion nodeOrientation, out camPosCur, out fov, out nearCap, out farCap);
            camRotCur = nodeOrientation * orientation;
            ballCur = match.GetBall().GetPositionBuffer();
            ballRotCur = match.GetBall().GetOrientationBuffer();
        }

        /// <summary>Call every rendered frame; alpha = position between the last two steps.</summary>
        public void Sync(float alpha)
        {
            foreach (var (p, view) in bodies)
            {
                bool active = p.IsActive();
                if (view.gameObject.activeSelf != active) view.gameObject.SetActive(active);
                if (active) view.Sync(p.GetHumanoid().GetFullbodyOffset());
            }

            ballView.position = UnityEngine.Vector3.Lerp(ballPrev.ToUnity(), ballCur.ToUnity(), alpha);
            ballView.rotation = Quaternion.Slerp(ballRotPrev.ToUnity(), ballRotCur.ToUnity(), alpha);

            // the original camera looks down its local -z with +y up
            BQuaternion rot = camRotPrev.GetSlerped(alpha, camRotCur);
            BVector3 forward = rot * new BVector3(0, 0, -1);
            BVector3 up = rot * new BVector3(0, 1, 0);
            camera.transform.position = UnityEngine.Vector3.Lerp(camPosPrev.ToUnity(), camPosCur.ToUnity(), alpha);
            camera.transform.rotation = Quaternion.LookRotation(forward.ToUnity(), up.ToUnity());
            camera.fieldOfView = fov; // vertical, degrees (Matrix4::ConstructProjection)
            camera.nearClipPlane = Mathf.Max(0.3f, nearCap * 0.5f);
            camera.farClipPlane = Mathf.Max(farCap, 300);
        }

        public void Destroy()
        {
            if (root != null) Object.Destroy(root.gameObject);
        }
    }
}
