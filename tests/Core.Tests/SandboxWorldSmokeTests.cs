// Smoke test of the Unity humanoid sandbox's world (Runtime/Sandbox/SandboxWorld.cs) without Unity: the real
// Humanoid + Ball with the full skinned body, driven like a user would (move, dribble, pass, shoot, receive).
// Not a golden test (the sandbox controller is not part of the original game): it checks that the sandbox runs
// for a long time without exceptions and that the ball interactions actually happen.

using GameplayFootball.Blunted;
using GameplayFootball.Runtime.Sandbox;
using NUnit.Framework;
using static GameplayFootball.e_FunctionType;
using Vector3 = GameplayFootball.Blunted.Vector3;

namespace GameplayFootball.Tests
{
    public class SandboxWorldSmokeTests
    {
        [Test]
        public void SandboxSessionRunsAndTouchesTheBall()
        {
            var fs = new DirectoryFileSystem(GoldenData.FixtureDirectory("data"));
            var resources = new ResourceCache(fs);
            var anims = new AnimCollection();
            anims.Load(resources, "media/animations");
            var loader = new ObjectLoader(resources);
            Node playerTemplate = loader.LoadObject("media/objects/players/player.object");
            playerTemplate.SetName("player");
            playerTemplate.SetLocalMode(e_LocalMode.e_LocalMode_Absolute);
            Node fullbodyTemplate = loader.LoadObject("media/objects/players/fullbody.object");

            BluntMath.randomseed(7);
            var world = new SandboxWorld(anims, new AnimPositionCache(anims), playerTemplate, fullbodyTemplate, VertexColors.GetVertexColors(fs), fs);
            Assert.NotNull(world.humanoid.GetFullbodyModel());
            world.BallToFeet();

            int touches = 0, step = 0;
            void Run(int steps)
            {
                for (int i = 0; i < steps; i++, step++)
                {
                    world.Step();
                    if (world.TouchedThisStep) touches++;
                    Vector3 p = world.humanoid.GetPosition();
                    Assert.IsFalse(float.IsNaN(p.x) || float.IsNaN(p.y), "NaN position at step " + step);
                    Assert.AreEqual(0.0f, p.z, "player left the ground at step " + step);
                }
            }

            SandboxPlayer pl = world.player;
            pl.inputMagnitude = 0.6f; pl.inputDirection = new Vector3(1, 0, 0);            // dribble forward
            Run(300);
            pl.inputDirection = new Vector3(0, 1, 0).GetNormalized();                     // turn
            Run(200);
            int touchesDribble = touches;
            pl.inputMagnitude = 0; pl.requestedAction = e_FunctionType_ShortPass;          // pass
            Run(300);
            world.FeedBall(false);                                                          // receive a rolling ball
            Run(400);
            world.BallToFeet(); pl.requestedAction = e_FunctionType_Shot;                   // shoot at the goal we face
            Run(300);
            world.FeedBall(true);                                                           // a cross
            Run(500);
            world.BallToFeet(); pl.requestedAction = e_FunctionType_HighPass;
            pl.inputMagnitude = 1; pl.sprint = true; pl.inputDirection = new Vector3(-1, 0.5f, 0).GetNormalized();
            Run(400);

            TestContext.WriteLine("steps " + step + ", touches " + touches + " (dribble " + touchesDribble + "), shots " + world.match.shots);
            Assert.Greater(touchesDribble, 3, "dribbling touches");
            Assert.Greater(touches, touchesDribble + 3, "pass/receive/shot touches");
            Assert.AreEqual(1, world.match.shots, "one shot");
        }
    }
}
