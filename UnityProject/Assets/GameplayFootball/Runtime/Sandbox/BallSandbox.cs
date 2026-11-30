// Phase-1 development sandbox (NOT the final game): runs the ported ball physics at 100 Hz inside
// Unity so the behaviour can be checked visually. Add this component to an empty GameObject in an
// empty scene and press Play.
//
//   Space  : low driven shot towards the right goal      1 : curler      2 : lob with backspin
//   3      : shot at the post                            4 : crossbar    R : reset
//
// Rendering interpolates between the last two simulation steps (the original renders 20 ms in the
// past through TemporalSmoother; this is purely visual and never feeds back into the simulation).

using GameplayFootball.Utils;
using UnityEngine;
using UnityEngine.InputSystem;
using BVector3 = GameplayFootball.Blunted.Vector3;
using BQuaternion = GameplayFootball.Blunted.Quaternion;

namespace GameplayFootball.Runtime.Sandbox
{
    public sealed class BallSandbox : MonoBehaviour
    {
        sealed class SandboxMatch : IBallMatchContext
        {
            public bool ballIsInGoal;
            public bool IsBallInGoal() { return ballIsInGoal; }
            public void OnBallTouched() { }
        }

        readonly FixedStepClock clock = new FixedStepClock();
        SandboxMatch match;
        Ball ball;

        Transform ballView;
        BVector3 prevPos, curPos;
        BQuaternion prevRot = BQuaternion.Identity, curRot = BQuaternion.Identity;
        AudioSource touchAudio;

        void Awake()
        {
            match = new SandboxMatch();
            ball = new Ball(match);
            ball.GoalpostSound += gain => Debug.Log("woodwork! gain " + gain.ToString("F2"));

            GameObject sphere = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            sphere.name = "Ball (view)";
            sphere.transform.localScale = Vector3.one * 0.22f; // radius 0.11 m
            Destroy(sphere.GetComponent<Collider>()); // no PhysX: physics is the ported code
            ballView = sphere.transform;

            BuildPitchMarkers();
            ResetBall();
        }

        void ResetBall()
        {
            ball.ResetSituation(new BVector3(40, 0, 0));
            ball.SetPosition(new BVector3(40, 0, 0.11f));
            match.ballIsInGoal = false;
            curPos = prevPos = ball.GetPositionBuffer();
            curRot = prevRot = ball.GetOrientationBuffer();
            clock.Reset();
        }

        void Kick(BVector3 momentum, BVector3 spin, float spinBias)
        {
            ball.Touch(momentum);
            ball.SetRotation(spin.x, spin.y, spin.z, spinBias);
        }

        void Update()
        {
            Keyboard kb = Keyboard.current;
            if (kb != null)
            {
                if (kb.rKey.wasPressedThisFrame) ResetBall();
                if (kb.spaceKey.wasPressedThisFrame) Kick(new BVector3(28, 0.5f, 1.2f), new BVector3(0, 0, 0), 0.9f);
                if (kb.digit1Key.wasPressedThisFrame) Kick(new BVector3(24, -6, 4), new BVector3(5, 3, 60), 0.9f);
                if (kb.digit2Key.wasPressedThisFrame) Kick(new BVector3(14, 0, 11), new BVector3(-40, 0, 0), 0.9f);
                if (kb.digit3Key.wasPressedThisFrame) { ball.SetPosition(new BVector3(45, 3.6f, 0.4f)); Kick(new BVector3(28, 0.2f, 1), 0, 1); }
                if (kb.digit4Key.wasPressedThisFrame) { ball.SetPosition(new BVector3(46, 0.5f, 2.4f)); Kick(new BVector3(30, 0, 2.4f), new BVector3(0, 10, 0), 1); }
            }

            int steps = clock.Advance(Time.deltaTime);
            for (int i = 0; i < steps; i++)
            {
                BVector3 p = ball.Predict(0);
                match.ballIsInGoal = Mathf.Abs(p.x) > GameDefines.pitchHalfW + 0.11f &&
                                     Mathf.Abs(p.y) < GameDefines.goalHalfWidth && p.z < GameDefines.goalHeight;
                prevPos = curPos;
                prevRot = curRot;
                ball.Process();
                curPos = ball.GetPositionBuffer();
                curRot = ball.GetOrientationBuffer();
            }

            float a = clock.Alpha;
            ballView.position = Vector3.Lerp(prevPos.ToUnity(), curPos.ToUnity(), a);
            ballView.rotation = Quaternion.Slerp(prevRot.ToUnity(), curRot.ToUnity(), a);
        }

        void BuildPitchMarkers()
        {
            GameObject pitch = GameObject.CreatePrimitive(PrimitiveType.Plane);
            pitch.name = "Pitch (placeholder)";
            pitch.transform.localScale = new Vector3(GameDefines.pitchHalfW * 2 / 10f, 1, GameDefines.pitchHalfH * 2 / 10f);
            Destroy(pitch.GetComponent<Collider>());

            for (int side = -1; side <= 1; side += 2)
            {
                for (int post = -1; post <= 1; post += 2)
                {
                    GameObject p = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                    p.name = "Post";
                    p.transform.position = new BVector3(side * GameDefines.pitchHalfW, post * GameDefines.goalHalfWidth, GameDefines.goalHeight * 0.5f).ToUnity();
                    p.transform.localScale = new Vector3(0.14f, GameDefines.goalHeight * 0.5f, 0.14f);
                    Destroy(p.GetComponent<Collider>());
                }
                GameObject bar = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                bar.name = "Crossbar";
                bar.transform.position = new BVector3(side * GameDefines.pitchHalfW, 0, GameDefines.goalHeight).ToUnity();
                bar.transform.rotation = Quaternion.Euler(90, 0, 0);
                bar.transform.localScale = new Vector3(0.14f, GameDefines.goalHalfWidth, 0.14f);
                Destroy(bar.GetComponent<Collider>());
            }

            Camera cam = Camera.main;
            if (cam == null)
            {
                cam = new GameObject("Camera").AddComponent<Camera>();
                cam.tag = "MainCamera";
            }
            cam.transform.position = new BVector3(38, -22, 9).ToUnity();
            cam.transform.LookAt(new BVector3(50, 0, 1).ToUnity());
        }
    }
}
