// Phase-3 development sandbox (NOT the final game): the ported Humanoid playing with the ported ball.
//
// One player on an empty pitch, driven by a small scripted "controller" (joystick + action buttons) instead of the
// real AI/HumanController (those come with Player/Team/Match in phases 4-5). Everything else is the real port:
// animation selection, physics vector, ball 'cheating', the touch at the animation's touch frame, trap / ball control
// / pass / shot vectors, the retained pose smoothing - all running at the original 100 Hz.
//
// "Pause at touch" stops the simulation on the frame the ball is touched (frameNum == touchFrame), so the foot/ball
// alignment can be inspected; "Step" advances one 10 ms frame.
//
// Usage: import the game data (menu: Gameplay Football > Import Game Data...), create an empty scene, add an
// empty GameObject with this component and press Play. Mouse/touch: drag inside the joystick circle (bottom right)
// to move; buttons for actions. Keyboard: WASD/arrows to move, Shift sprint, Space pass, E high pass, F shot.

using System;
using System.Collections.Generic;
using GameplayFootball.Blunted;
using GameplayFootball.Utils;
using UnityEngine;
using static GameplayFootball.GameDefines;
using static GameplayFootball.e_FunctionType;
using BVector3 = GameplayFootball.Blunted.Vector3;
using BQuaternion = GameplayFootball.Blunted.Quaternion;
using BAnimation = GameplayFootball.Blunted.Animation;
using UMaterial = UnityEngine.Material;
using Vector3 = UnityEngine.Vector3;
using Quaternion = UnityEngine.Quaternion;

namespace GameplayFootball.Runtime.Sandbox
{
    public sealed class HumanoidSandbox : MonoBehaviour
    {
        readonly FixedStepClock clock = new FixedStepClock();

        SandboxWorld world;
        SandboxMatch match;
        SandboxPlayer player;
        Humanoid humanoid;
        HumanoidView view;
        Transform ballView;
        BVector3 ballPrev, ballCur;
        BQuaternion ballRotPrev = BQuaternion.Identity, ballRotCur = BQuaternion.Identity;

        float speed = 1.0f;
        bool paused;
        bool pauseAtTouch;
        bool stepOnce;
        float cameraAngle = 90.0f;
        float cameraDistance = 7.0f;
        string status = "loading...";
        string lastTouchInfo = "";
        float actionRequestTime;

        // input
        Vector2 joystick;          // -1..1
        bool joystickActive;
        Vector2 joystickCenter;
        float joystickRadius = 70;
        readonly HashSet<KeyCode> keys = new HashSet<KeyCode>();

        void Start()
        {
            try
            {
                Load();
                status = "ready";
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
                else if (type == e_LogType.e_Warning) Debug.LogWarning(cls + "::" + method + ": " + message);
            };

            IGameFileSystem fs = GameDataLocator.Open();
            var resources = new ResourceCache(fs);
            TextureLibrary textures = TextureLibrary.Load();

            float t0 = Time.realtimeSinceStartup;
            var anims = new AnimCollection();
            anims.Load(resources, "media/animations");
            var positionCache = new AnimPositionCache(anims);
            Debug.Log("AnimCollection: " + anims.GetAnimations().Count + " animations in " + (Time.realtimeSinceStartup - t0).ToString("F2") + " s");

            var loader = new ObjectLoader(resources);
            Node playerTemplate = loader.LoadObject("media/objects/players/player.object");
            playerTemplate.SetName("player");
            playerTemplate.SetLocalMode(e_LocalMode.e_LocalMode_Absolute);
            Node fullbodyTemplate = loader.LoadObject("media/objects/players/fullbody.object");

            BluntMath.randomseed();
            world = new SandboxWorld(anims, positionCache, playerTemplate, fullbodyTemplate, VertexColors.GetVertexColors(fs), fs);
            match = world.match;
            player = world.player;
            humanoid = world.humanoid;

            const string hairFile = "media/objects/players/hairstyles/short01.ase";
            GeometryData hair = fs.Exists(hairFile) ? resources.FetchGeometry(hairFile) : null;
            view = new GameObject("Player (view)").AddComponent<HumanoidView>();
            view.Build(humanoid.GetFullbodyModel(), hair, textures);

            const string ballFile = "media/objects/balls/generic.ase";
            var ballObject = new GameObject("Ball (view)");
            if (fs.Exists(ballFile))
            {
                GeometryData ballGeometry = resources.FetchGeometry(ballFile);
                ballObject.AddComponent<MeshFilter>().sharedMesh = GeometryMeshBuilder.Build(ballGeometry, "ball");
                ballObject.AddComponent<MeshRenderer>().sharedMaterials = GeometryMeshBuilder.BuildMaterials(ballGeometry, textures, "ball");
            }
            ballView = ballObject.transform;

            BuildPitch();
            BallToFeet();
        }

        // ------------------------------------------------------------------------------------------- pitch

        void BuildPitch()
        {
            GameObject ground = GameObject.CreatePrimitive(PrimitiveType.Plane);
            ground.name = "Pitch";
            ground.transform.localScale = new Vector3(2 * pitchFullHalfW / 10.0f, 1, 2 * pitchFullHalfH / 10.0f);
            Destroy(ground.GetComponent<Collider>());
            UMaterial grass = MaterialFactory.Create(null, null, "grass");
            grass.color = new Color(0.22f, 0.5f, 0.22f);
            ground.GetComponent<Renderer>().sharedMaterial = grass;

            UMaterial white = MaterialFactory.Create(null, null, "lines");
            white.color = Color.white;
            var lines = new GameObject("Lines").transform;
            // touch lines, goal lines, halfway line, penalty boxes (pitch coordinates, Z up)
            DrawLine(lines, white, -pitchHalfW, -pitchHalfH, pitchHalfW, -pitchHalfH);
            DrawLine(lines, white, -pitchHalfW, pitchHalfH, pitchHalfW, pitchHalfH);
            DrawLine(lines, white, -pitchHalfW, -pitchHalfH, -pitchHalfW, pitchHalfH);
            DrawLine(lines, white, pitchHalfW, -pitchHalfH, pitchHalfW, pitchHalfH);
            DrawLine(lines, white, 0, -pitchHalfH, 0, pitchHalfH);
            foreach (int side in new[] { -1, 1 })
            {
                float x0 = side * pitchHalfW, x1 = side * (pitchHalfW - 16.4f);
                DrawLine(lines, white, x0, -20.15f, x1, -20.15f);
                DrawLine(lines, white, x0, 20.15f, x1, 20.15f);
                DrawLine(lines, white, x1, -20.15f, x1, 20.15f);

                // goal frame (Ball physics collides with posts at x = +-pitchHalfW, y = +-goalHalfWidth, crossbar at goalHeight)
                Post(lines, white, side * pitchHalfW, -goalHalfWidth, goalHeight);
                Post(lines, white, side * pitchHalfW, goalHalfWidth, goalHeight);
                GameObject bar = GameObject.CreatePrimitive(PrimitiveType.Cube);
                Destroy(bar.GetComponent<Collider>());
                bar.transform.SetParent(lines, false);
                bar.transform.position = new BVector3(side * pitchHalfW, 0, goalHeight).ToUnity();
                bar.transform.localScale = new Vector3(0.12f, 0.12f, 2 * goalHalfWidth + 0.12f);
                bar.GetComponent<Renderer>().sharedMaterial = white;
            }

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

        static void DrawLine(Transform parent, UMaterial material, float x1, float y1, float x2, float y2)
        {
            GameObject line = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Destroy(line.GetComponent<Collider>());
            line.transform.SetParent(parent, false);
            Vector3 a = new BVector3(x1, y1, 0.005f).ToUnity(), b = new BVector3(x2, y2, 0.005f).ToUnity();
            line.transform.position = (a + b) * 0.5f;
            line.transform.rotation = Quaternion.LookRotation(b - a);
            line.transform.localScale = new Vector3(lineHalfW * 2, 0.01f, (b - a).magnitude + lineHalfW * 2);
            line.GetComponent<Renderer>().sharedMaterial = material;
        }

        static void Post(Transform parent, UMaterial material, float x, float y, float height)
        {
            GameObject post = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            Destroy(post.GetComponent<Collider>());
            post.transform.SetParent(parent, false);
            post.transform.position = new BVector3(x, y, height * 0.5f).ToUnity();
            post.transform.localScale = new Vector3(0.12f, height * 0.5f, 0.12f);
            post.GetComponent<Renderer>().sharedMaterial = material;
        }

        // ------------------------------------------------------------------------------------------- ball setups

        void BallToFeet()
        {
            world.BallToFeet();
            SyncBallView();
        }

        void FeedBall(bool high)
        {
            world.FeedBall(high);
            SyncBallView();
        }

        void SyncBallView()
        {
            ballPrev = ballCur = match.ball.GetPositionBuffer();
            ballRotPrev = ballRotCur = match.ball.GetOrientationBuffer();
        }

        void RequestAction(e_FunctionType type)
        {
            player.requestedAction = type;
            actionRequestTime = Time.time;
        }

        // ------------------------------------------------------------------------------------------- simulation

        void Step()
        {
            world.Step();

            ballPrev = ballCur;
            ballRotPrev = ballRotCur;
            ballCur = match.ball.GetPositionBuffer();
            ballRotCur = match.ball.GetOrientationBuffer();

            if (world.TouchedThisStep)
            {
                Anim anim = humanoid.GetCurrentAnim();
                lastTouchInfo = anim.anim.GetName().Replace("media/animations/", "") + "  frame " + anim.frameNum + " (touch frame " + anim.touchFrame + ")";
                if (pauseAtTouch && anim.touchFrame == anim.frameNum) paused = true;
            }
        }

        void Update()
        {
            if (humanoid == null) return;

            UpdateInput();
            if (player.requestedAction != e_FunctionType_None && Time.time - actionRequestTime > 3.0f) player.requestedAction = e_FunctionType_None;

            int steps = clock.Advance(paused ? 0 : Time.deltaTime * speed);
            if (stepOnce) { steps = 1; stepOnce = false; }
            for (int i = 0; i < steps; i++) Step();

            view.Sync(humanoid.GetFullbodyOffset());
            float a = paused ? 1.0f : clock.Alpha;
            ballView.position = Vector3.Lerp(ballPrev.ToUnity(), ballCur.ToUnity(), a);
            ballView.rotation = Quaternion.Slerp(ballRotPrev.ToUnity(), ballRotCur.ToUnity(), a);

            Camera cam = Camera.main;
            if (cam != null)
            {
                Vector3 target = humanoid.GetPosition().ToUnity() + new Vector3(0, 1.0f, 0);
                Vector3 offset = Quaternion.Euler(22, cameraAngle, 0) * new Vector3(0, 0, -cameraDistance);
                cam.transform.position = target + offset;
                cam.transform.LookAt(target);
            }
        }

        /// <summary>Joystick (screen space, relative to the camera) and keyboard -> pitch direction.</summary>
        void UpdateInput()
        {
            Vector2 stick = joystickActive ? joystick : Vector2.zero;
            Vector2 keyStick = Vector2.zero;
            if (keys.Contains(KeyCode.W) || keys.Contains(KeyCode.UpArrow)) keyStick.y += 1;
            if (keys.Contains(KeyCode.S) || keys.Contains(KeyCode.DownArrow)) keyStick.y -= 1;
            if (keys.Contains(KeyCode.D) || keys.Contains(KeyCode.RightArrow)) keyStick.x += 1;
            if (keys.Contains(KeyCode.A) || keys.Contains(KeyCode.LeftArrow)) keyStick.x -= 1;
            if (keyStick != Vector2.zero) stick = keyStick.normalized;
            bool keySprint = keys.Contains(KeyCode.LeftShift) || keys.Contains(KeyCode.RightShift);

            player.inputMagnitude = Mathf.Clamp01(stick.magnitude);
            if (keySprint) player.sprint = true;
            if (player.inputMagnitude > 0.2f && Camera.main != null)
            {
                Transform ct = Camera.main.transform;
                Vector3 forward = Vector3.ProjectOnPlane(ct.forward, Vector3.up).normalized;
                Vector3 right = Vector3.ProjectOnPlane(ct.right, Vector3.up).normalized;
                Vector3 world = right * stick.x + forward * stick.y;
                player.inputDirection = world.ToGame().Get2D().GetNormalized(new BVector3(1, 0, 0));
            }
        }

        // ------------------------------------------------------------------------------------------- UI

        void OnGUI()
        {
            float scale = Mathf.Max(1.0f, Screen.dpi / 160.0f);
            GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1));
            float screenW = Screen.width / scale, screenH = Screen.height / scale;

            HandleKeyboard(Event.current);

            GUILayout.BeginArea(new Rect(10, 10, 330, screenH - 20), GUI.skin.box);
            GUILayout.Label(status);
            if (humanoid == null) { GUILayout.EndArea(); return; }

            Anim anim = humanoid.GetCurrentAnim();
            GUILayout.Label("anim: " + anim.anim.GetName().Replace("media/animations/", ""));
            GUILayout.Label("type: " + anim.functionType.ToString().Replace("e_FunctionType_", "") + "   frame " + anim.frameNum + " / " + (anim.anim.GetFrameCount() - 1) +
                            (anim.touchFrame >= 0 ? "   touch frame " + anim.touchFrame : ""));
            GUILayout.Label("velocity: " + humanoid.GetMovement().GetLength().ToString("F2") + " m/s   ball: " + match.ball.GetMovement().GetLength().ToString("F1") + " m/s");
            GUILayout.Label("last touch: " + lastTouchInfo);
            if (player.requestedAction != e_FunctionType_None) GUILayout.Label("waiting for: " + player.requestedAction.ToString().Replace("e_FunctionType_", ""));

            GUILayout.Space(6);
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Pass")) RequestAction(e_FunctionType_ShortPass);
            if (GUILayout.Button("High pass")) RequestAction(e_FunctionType_HighPass);
            if (GUILayout.Button("Shot")) RequestAction(e_FunctionType_Shot);
            GUILayout.EndHorizontal();
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Ball to feet")) BallToFeet();
            if (GUILayout.Button("Roll ball in")) FeedBall(false);
            if (GUILayout.Button("Cross")) FeedBall(true);
            GUILayout.EndHorizontal();
            GUILayout.BeginHorizontal();
            player.sprint = GUILayout.Toggle(player.sprint, "sprint", GUI.skin.button);
            player.autoChase = GUILayout.Toggle(player.autoChase, "chase ball", GUI.skin.button);
            GUILayout.EndHorizontal();

            GUILayout.Space(6);
            GUILayout.BeginHorizontal();
            if (GUILayout.Button(paused ? "Play" : "Pause")) paused = !paused;
            if (GUILayout.Button("Step 10 ms")) { paused = true; stepOnce = true; }
            pauseAtTouch = GUILayout.Toggle(pauseAtTouch, "pause at touch", GUI.skin.button);
            GUILayout.EndHorizontal();
            GUILayout.BeginHorizontal();
            if (GUILayout.Toggle(speed == 1.0f, "1x", GUI.skin.button)) speed = 1.0f;
            if (GUILayout.Toggle(speed == 0.25f, "1/4x", GUI.skin.button)) speed = 0.25f;
            if (GUILayout.Toggle(speed == 0.05f, "1/20x", GUI.skin.button)) speed = 0.05f;
            GUILayout.EndHorizontal();

            GUILayout.Label("camera");
            cameraAngle = GUILayout.HorizontalSlider(cameraAngle, 0, 360);
            cameraDistance = GUILayout.HorizontalSlider(cameraDistance, 3, 25);
            GUILayout.Label("shots: " + match.shots);
            GUILayout.EndArea();

            DrawJoystick(new Vector2(screenW - joystickRadius - 30, screenH - joystickRadius - 30));
        }

        void DrawJoystick(Vector2 center)
        {
            joystickCenter = center;
            Rect area = new Rect(center.x - joystickRadius, center.y - joystickRadius, joystickRadius * 2, joystickRadius * 2);
            GUI.Box(area, "move");
            Vector2 knob = center + new Vector2(joystick.x, -joystick.y) * joystickRadius;
            GUI.Box(new Rect(knob.x - 18, knob.y - 18, 36, 36), "");

            Event e = Event.current;
            if (e.type == EventType.MouseDown && area.Contains(e.mousePosition)) { joystickActive = true; SetJoystick(e.mousePosition); e.Use(); }
            else if (e.type == EventType.MouseDrag && joystickActive) { SetJoystick(e.mousePosition); e.Use(); }
            else if (e.type == EventType.MouseUp && joystickActive) { joystickActive = false; joystick = Vector2.zero; e.Use(); }
        }

        void SetJoystick(Vector2 mouse)
        {
            Vector2 d = (mouse - joystickCenter) / joystickRadius;
            d.y = -d.y; // GUI y points down
            joystick = Vector2.ClampMagnitude(d, 1.0f);
        }

        void HandleKeyboard(Event e)
        {
            if (e.type == EventType.KeyDown && e.keyCode != KeyCode.None)
            {
                if (keys.Add(e.keyCode))
                {
                    if (e.keyCode == KeyCode.Space) RequestAction(e_FunctionType_ShortPass);
                    if (e.keyCode == KeyCode.E) RequestAction(e_FunctionType_HighPass);
                    if (e.keyCode == KeyCode.F) RequestAction(e_FunctionType_Shot);
                    if (e.keyCode == KeyCode.R) BallToFeet();
                }
            }
            else if (e.type == EventType.KeyUp)
            {
                keys.Remove(e.keyCode);
                if (e.keyCode == KeyCode.LeftShift || e.keyCode == KeyCode.RightShift) player.sprint = false;
            }
        }
    }
}
