// Phase-2 development sandbox (NOT the final game): loads the original animation collection and the skinned
// player through the ported Core, and plays any animation at the original 100 Hz frame rate.
//
// For animations that touch the ball, the ball is shown where the animation's football extension says the
// ball must be at the touch frame, and it is released EXACTLY at that frame (frameNum == touchFrame, as in
// Humanoid::Process). This is the visual check that "foot meets ball" survives the port.
// (The real kick vectors come with the Humanoid port in phase 3; here the ball simply leaves along the
// animation's "balldirection".)
//
// Usage: import the game data (menu: Gameplay Football > Import Game Data...), create an empty scene, add an
// empty GameObject with this component and press Play. Everything is driven by on-screen buttons (mouse/touch).

using System;
using System.Collections.Generic;
using GameplayFootball.Blunted;
using GameplayFootball.Utils;
using UnityEngine;
using BVector3 = GameplayFootball.Blunted.Vector3;
using BQuaternion = GameplayFootball.Blunted.Quaternion;
using BAnimation = GameplayFootball.Blunted.Animation;
using Vector3 = UnityEngine.Vector3;
using Quaternion = UnityEngine.Quaternion;

namespace GameplayFootball.Runtime.Sandbox
{
    public sealed class AnimationSandbox : MonoBehaviour
    {
        sealed class SandboxMatch : IBallMatchContext
        {
            public bool IsBallInGoal() { return false; }
            public void OnBallTouched() { }
        }

        static readonly string[] types = { "movement", "ballcontrol", "trap", "shortpass", "longpass", "highpass", "shot", "deflect", "interfere", "trip", "sliding", "special" };

        readonly FixedStepClock clock = new FixedStepClock();

        AnimCollection anims;
        Dictionary<string, Node> nodeMap;
        Node humanoidNode;
        HumanoidView view;

        Ball ball;
        Transform ballView;
        BVector3 ballPrev, ballCur;
        BQuaternion ballRotPrev = BQuaternion.Identity, ballRotCur = BQuaternion.Identity;

        readonly List<int> filtered = new List<int>();
        string typeFilter = "shot";
        string search = "";
        bool onlyTouchAnims = true;
        Vector2 scroll;

        int selected = -1;
        BAnimation anim;
        int frame;
        int touchFrame = -1;
        BVector3 touchPos;
        bool kicked;
        bool playing = true;
        bool loop = true;
        float speed = 1.0f;
        float cameraAngle = 220.0f;
        float cameraDistance = 4.5f;
        string status = "loading...";

        void Start()
        {
            try
            {
                Load();
                status = anims.GetAnimations().Count + " animations loaded";
            }
            catch (Exception e)
            {
                status = e.Message;
                Debug.LogException(e);
            }
        }

        void Load()
        {
            Log.Sink = (type, cls, method, message) =>
            {
                if (type == e_LogType.e_Error || type == e_LogType.e_FatalError) Debug.LogError(cls + "::" + method + ": " + message);
            };

            IGameFileSystem fs = GameDataLocator.Open();
            var resources = new ResourceCache(fs);
            TextureLibrary textures = TextureLibrary.Load();

            float t0 = Time.realtimeSinceStartup;
            anims = new AnimCollection();
            anims.Load(resources, "media/animations");
            Debug.Log("AnimCollection: " + anims.GetAnimations().Count + " animations in " + (Time.realtimeSinceStartup - t0).ToString("F2") + " s");

            // the player exactly like Team::InitPlayers + HumanoidBase::HumanoidBase
            var loader = new ObjectLoader(resources);
            Node template = loader.LoadObject("media/objects/players/player.object");
            template.SetName("player");
            template.SetLocalMode(e_LocalMode.e_LocalMode_Absolute);
            humanoidNode = new Node(template, "");
            humanoidNode.SetLocalMode(e_LocalMode.e_LocalMode_Absolute);
            nodeMap = new Dictionary<string, Node>(StringComparer.Ordinal);
            AnimCollection.FillNodeMap(humanoidNode, nodeMap);

            Node fullbodyNode = new Node(loader.LoadObject("media/objects/players/fullbody.object"), "1");
            fullbodyNode.SetLocalMode(e_LocalMode.e_LocalMode_Absolute);
            var model = new FullbodyModel(humanoidNode, fullbodyNode, nodeMap, 1.0f);
            model.PrepareFullbodyModel(VertexColors.GetVertexColors(fs), fs);

            const string hairFile = "media/objects/players/hairstyles/short01.ase";
            GeometryData hair = fs.Exists(hairFile) ? resources.FetchGeometry(hairFile) : null;
            view = new GameObject("Player (view)").AddComponent<HumanoidView>();
            view.Build(model, hair, textures);

            // ball
            ball = new Ball(new SandboxMatch());
            const string ballFile = "media/objects/balls/generic.ase";
            var ballObject = new GameObject("Ball (view)");
            if (fs.Exists(ballFile))
            {
                GeometryData ballGeometry = resources.FetchGeometry(ballFile);
                ballObject.AddComponent<MeshFilter>().sharedMesh = GeometryMeshBuilder.Build(ballGeometry, "ball");
                ballObject.AddComponent<MeshRenderer>().sharedMaterials = GeometryMeshBuilder.BuildMaterials(ballGeometry, textures, "ball");
            }
            ballView = ballObject.transform;

            BuildEnvironment();
            Filter();
            if (filtered.Count > 0) Select(filtered[0]);
        }

        void BuildEnvironment()
        {
            GameObject ground = GameObject.CreatePrimitive(PrimitiveType.Plane);
            ground.name = "Ground";
            ground.transform.localScale = new Vector3(6, 1, 6);
            Destroy(ground.GetComponent<Collider>());
            ground.GetComponent<Renderer>().sharedMaterial = MaterialFactory.Create(null, null, "ground");
            ground.GetComponent<Renderer>().sharedMaterial.color = new Color(0.25f, 0.55f, 0.25f);

#if UNITY_2023_1_OR_NEWER
            bool hasLight = FindFirstObjectByType<Light>() != null;
#else
            bool hasLight = FindObjectOfType<Light>() != null;
#endif
            if (!hasLight)
            {
                Light sun = new GameObject("Sun").AddComponent<Light>();
                sun.type = LightType.Directional;
                sun.transform.rotation = Quaternion.Euler(50, -30, 0);
            }
            if (Camera.main == null)
            {
                var cam = new GameObject("Camera").AddComponent<Camera>();
                cam.tag = "MainCamera";
            }
        }

        void Filter()
        {
            filtered.Clear();
            List<BAnimation> all = anims.GetAnimations();
            for (int i = 0; i < all.Count; i++)
            {
                BAnimation a = all[i];
                if (typeFilter != "" && a.GetAnimType() != typeFilter) continue;
                if (onlyTouchAnims && a.GetVariable("touchframe") == "-1" && typeFilter != "movement" && typeFilter != "trip" && typeFilter != "special") continue;
                if (search.Length > 0 && a.GetName().IndexOf(search, StringComparison.OrdinalIgnoreCase) < 0) continue;
                filtered.Add(i);
            }
        }

        void Select(int index)
        {
            selected = index;
            anim = anims.GetAnim(index);
            frame = 0;
            kicked = false;
            var football = (FootballAnimationExtension)anim.GetExtension("football");
            if (!football.GetFirstTouch(out touchPos, out touchFrame)) touchFrame = -1;

            ball.ResetSituation(new BVector3(0, 0, 0));
            if (touchFrame >= 0) ball.SetPosition(touchPos);
            else ball.SetPosition(new BVector3(0, -40, 0.11f)); // out of sight
            ballPrev = ballCur = ball.GetPositionBuffer();
            ballRotPrev = ballRotCur = ball.GetOrientationBuffer();

            anim.Apply(nodeMap, frame, 0, false);
            clock.Reset();
        }

        void Kick()
        {
            kicked = true;
            BVector3 direction = StringUtils.GetVectorFromString(anim.GetVariable("balldirection")).Get2D().GetNormalized(new BVector3(0, -1, 0));
            string type = anim.GetAnimType();
            float velocity = 8.0f, lift = 0.5f;
            if (type == "shot") { velocity = 26.0f; lift = 2.0f; }
            else if (type == "longpass") { velocity = 20.0f; lift = 1.0f; }
            else if (type == "highpass") { velocity = 16.0f; lift = 9.0f; }
            else if (type == "shortpass") { velocity = 12.0f; lift = 0.2f; }
            ball.Touch(direction * velocity + new BVector3(0, 0, lift));
        }

        void Step()
        {
            if (anim == null) return;
            if (playing)
            {
                frame++;
                if (frame >= anim.GetFrameCount())
                {
                    if (loop) { Select(selected); return; }
                    frame = anim.GetFrameCount() - 1;
                    playing = false;
                }
            }
            Simulate();
        }

        /// <summary>Pose + ball for the current frame (one 10 ms simulation step).</summary>
        void Simulate()
        {
            anim.Apply(nodeMap, frame, 0, false);

            // the ball leaves the foot exactly at the animation's touch frame (Humanoid::Process: touchFrame == frameNum)
            if (!kicked && touchFrame >= 0 && frame == touchFrame) Kick();

            ballPrev = ballCur;
            ballRotPrev = ballRotCur;
            if (kicked) ball.Process();
            ballCur = ball.GetPositionBuffer();
            ballRotCur = ball.GetOrientationBuffer();
        }

        /// <summary>Deterministic replay from frame 0 up to the previous frame (the ball state depends on the history).</summary>
        void StepBack()
        {
            int target = Mathf.Max(0, frame - 1);
            Select(selected);
            playing = false;
            while (frame < target) { frame++; Simulate(); }
        }

        void Update()
        {
            if (anim == null) return;
            int steps = clock.Advance(Time.deltaTime * speed);
            for (int i = 0; i < steps; i++) Step();

            view.Sync(humanoidNode.GetPosition().Get2D());
            float a = clock.Alpha;
            ballView.position = Vector3.Lerp(ballPrev.ToUnity(), ballCur.ToUnity(), a);
            ballView.rotation = Quaternion.Slerp(ballRotPrev.ToUnity(), ballRotCur.ToUnity(), a);

            Camera cam = Camera.main;
            if (cam != null)
            {
                Vector3 target = humanoidNode.GetPosition().ToUnity() + new Vector3(0, 0.9f, 0);
                Vector3 offset = Quaternion.Euler(18, cameraAngle, 0) * new Vector3(0, 0, -cameraDistance);
                cam.transform.position = target + offset;
                cam.transform.LookAt(target);
            }
        }

        void OnGUI()
        {
            float scale = Mathf.Max(1.0f, Screen.dpi / 160.0f);
            GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1));
            float width = 330;
            float height = Screen.height / scale - 20;

            GUILayout.BeginArea(new Rect(10, 10, width, height), GUI.skin.box);
            GUILayout.Label(status);
            if (anims == null) { GUILayout.EndArea(); return; }

            int perRow = 3;
            for (int i = 0; i < types.Length; i += perRow)
            {
                GUILayout.BeginHorizontal();
                for (int j = i; j < Mathf.Min(i + perRow, types.Length); j++)
                {
                    bool active = typeFilter == types[j];
                    if (GUILayout.Toggle(active, types[j], GUI.skin.button) && !active) { typeFilter = types[j]; Filter(); }
                }
                GUILayout.EndHorizontal();
            }
            GUILayout.BeginHorizontal();
            string newSearch = GUILayout.TextField(search);
            if (newSearch != search) { search = newSearch; Filter(); }
            bool newOnlyTouch = GUILayout.Toggle(onlyTouchAnims, "touch only");
            if (newOnlyTouch != onlyTouchAnims) { onlyTouchAnims = newOnlyTouch; Filter(); }
            GUILayout.EndHorizontal();

            scroll = GUILayout.BeginScrollView(scroll, GUILayout.Height(height * 0.42f));
            foreach (int i in filtered)
            {
                string name = anims.GetAnim(i).GetName().Replace("media/animations/", "");
                if (GUILayout.Toggle(i == selected, name, GUI.skin.button)) { if (i != selected) Select(i); }
            }
            GUILayout.EndScrollView();

            if (anim != null)
            {
                GUILayout.Label("frame " + frame + " / " + (anim.GetFrameCount() - 1) + "   (10 ms per frame)");
                GUILayout.Label("touch frame: " + anim.GetVariable("touchframe") + "   body part: " + anim.GetVariable("touch_bodypart"));
                GUILayout.Label("velocity in/out: " + anim.GetIncomingVelocity() + " / " + anim.GetOutgoingVelocity() + "   quadrant: " + anim.GetVariable("quadrant_id"));
                GUILayout.Label(kicked ? "ball released at frame " + touchFrame : (touchFrame >= 0 ? "ball waits at the touch position" : "no ball touch"));

                GUILayout.BeginHorizontal();
                if (GUILayout.Button(playing ? "Pause" : "Play")) playing = !playing;
                if (GUILayout.Button("<")) StepBack();
                if (GUILayout.Button(">")) { playing = false; if (frame < anim.GetFrameCount() - 1) { frame++; Simulate(); } }
                if (GUILayout.Button("Restart")) Select(selected);
                GUILayout.EndHorizontal();

                GUILayout.BeginHorizontal();
                loop = GUILayout.Toggle(loop, "loop");
                if (GUILayout.Toggle(speed == 1.0f, "1x", GUI.skin.button)) speed = 1.0f;
                if (GUILayout.Toggle(speed == 0.25f, "1/4x", GUI.skin.button)) speed = 0.25f;
                if (GUILayout.Toggle(speed == 0.05f, "1/20x", GUI.skin.button)) speed = 0.05f;
                GUILayout.EndHorizontal();

                GUILayout.Label("camera");
                cameraAngle = GUILayout.HorizontalSlider(cameraAngle, 0, 360);
                cameraDistance = GUILayout.HorizontalSlider(cameraDistance, 2, 12);
            }
            GUILayout.EndArea();
        }
    }
}
