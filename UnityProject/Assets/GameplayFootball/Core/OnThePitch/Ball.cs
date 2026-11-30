// Port of src/onthepitch/ball.{hpp,cpp}
// Original: written by bastiaan konings schuiling 2008 - 2015, public domain.
//
// Line-by-line port of the ball physics. Everything that was rendering / audio in the original
// (scene nodes, Sound objects) is replaced by events and state that the Unity layer reads.
//
// Units: meters, seconds; Z is up (original coordinate system).
// The simulation advances in fixed 10 ms steps (Process()).

using System;
using GameplayFootball.Blunted;
using GameplayFootball.Utils;
using static GameplayFootball.Blunted.BluntMath;
using static GameplayFootball.GameDefines;
using Vector3 = GameplayFootball.Blunted.Vector3;
using Quaternion = GameplayFootball.Blunted.Quaternion;

namespace GameplayFootball
{
    public struct BallSpatialInfo
    {
        public BallSpatialInfo(Vector3 momentum, Quaternion rotation_ms)
        {
            this.momentum = momentum;
            this.rotation_ms = rotation_ms;
        }

        public Vector3 momentum;
        public Quaternion rotation_ms;
    }

    /// <summary>The parts of Match that the ball talks to.</summary>
    public interface IBallMatchContext
    {
        bool IsBallInGoal();

        /// <summary>
        /// Called at the end of Ball::Touch. In the original:
        /// match->UpdateLatestMentalImageBallPredictions(); team0/team1->UpdatePossessionStats();
        /// </summary>
        void OnBallTouched();
    }

    public class Ball
    {
        const int predictionCount = (int)(ballPredictionSize_ms / 10);

        IBallMatchContext match;

        Vector3 momentum;
        Quaternion rotation_ms = Quaternion.Identity;

        readonly Vector3[] predictions = new Vector3[predictionCount];
        Quaternion orientPrediction = Quaternion.Identity;

        readonly RingBuffer<Vector3> ballPosHistory = new RingBuffer<Vector3>((int)ballHistorySize_ms + 1);
        Vector3 previousMomentum;
        Vector3 previousPosition;

        Vector3 positionBuffer;
        Quaternion orientationBuffer = Quaternion.Identity;

        float bounce;
        float linearBounce;
        float drag;
        float friction;
        float linearFriction;
        float gravity;
        float grassHeight;

        bool ballTouchesNet;

        // ------------------------------------------------------------ presentation hooks

        /// <summary>The configuration value "audio_volume" (default 0.5). Used for sound thresholds exactly like the original.</summary>
        public float AudioVolume = 0.5f;

        /// <summary>goalpostsound->SetGain(gain); Poke(). Gain already includes AudioVolume.</summary>
        public event Action<float> GoalpostSound;

        /// <summary>sound->SetPitch(pitch); SetGain(gain); Poke(). Gain already includes AudioVolume.</summary>
        public event Action<float, float> BallTouchSound;

        public Ball(IBallMatchContext match)
        {
            this.match = match;

            bounce = 0.62f; // 1 = full bounce, 0 = no bounce
            linearBounce = 0.06f; // bigger = more brake force
            drag = 0.015f; //previously 0.025f; // bigger = more
            friction = 0.04f; // bigger = more
            linearFriction = 1.6f; // bigger = more, arbitrary scale
            gravity = -9.81f;
            grassHeight = 0.025f;

            ballTouchesNet = false;

            // (original: load media/objects/balls/generic.object + sounds -> Unity layer)

            CalculatePrediction();
        }

        // ------------------------------------------------------------ accessors

        public Vector3 Predict(int predictTime_ms)
        {
            // FAITHFUL: unsigned conversion; a negative time wraps around and clamps to the last entry.
            uint index = unchecked((uint)predictTime_ms);
            if (index >= ballPredictionSize_ms) index = ballPredictionSize_ms - 10;
            index = index / 10;
            return predictions[index];
        }

        public void GetPredictionArray(Vector3[] target)
        {
            Array.Copy(predictions, target, predictionCount);
        }

        /// <summary>meters / sec</summary>
        public Vector3 GetMovement()
        {
            return momentum;
        }

        public Quaternion GetRotation_ms() { return rotation_ms; }

        /// <summary>Simulation-side position (C++ positionBuffer). The view interpolates between steps.</summary>
        public Vector3 GetPositionBuffer() { return positionBuffer; }

        /// <summary>Simulation-side orientation (C++ orientationBuffer).</summary>
        public Quaternion GetOrientationBuffer() { return orientationBuffer; }

        public bool BallTouchesNet() { return ballTouchesNet; }

        // ------------------------------------------------------------ physics

        public void Touch(Vector3 target)
        {
            if (positionBuffer.z < 0.11f) positionBuffer.z = 0.11f;

            SetMomentum(target);

            // recalculate prediction
            CalculatePrediction();
            match.OnBallTouched();
        }

        public void SetPosition(Vector3 target)
        {
            positionBuffer.Set(target);
            momentum.Set(0);
            SetRotation(0, 0, 0, 1.0f);
            ballPosHistory.Clear();
            previousMomentum = momentum;
            previousPosition = positionBuffer;
        }

        public void SetMomentum(Vector3 target)
        {
            momentum.Set(target);
            CalculatePrediction();
        }

        /// <summary>radians per second for each axis</summary>
        public void SetRotation(float x, float y, float z, float bias = 1.0f)
        {
            Quaternion rotX = Quaternion.Identity;
            rotX.SetAngleAxis(clamp(x * 0.001f, -pi * 0.49f, pi * 0.49f), new Vector3(-1, 0, 0));
            Quaternion rotY = Quaternion.Identity;
            rotY.SetAngleAxis(clamp(y * 0.001f, -pi * 0.49f, pi * 0.49f), new Vector3(0, 1, 0));
            Quaternion rotZ = Quaternion.Identity;
            rotZ.SetAngleAxis(clamp(z * 0.001f, -pi * 0.49f, pi * 0.49f), new Vector3(0, 0, 1));

            Quaternion tmpRotation_ms = rotX * rotY * rotZ;
            rotation_ms = rotation_ms.GetSlerped(bias, tmpRotation_ms);

            CalculatePrediction();
        }

        /// <summary>radians per second for each axis</summary>
        public void SetRotation(Vector3 rot, float bias = 1.0f)
        {
            SetRotation(rot.x, rot.y, rot.z, bias);
        }

        /// <summary>returns momentum in 10ms</summary>
        public BallSpatialInfo CalculatePrediction()
        {
            Vector3 newMomentum = new Vector3();
            Quaternion newRotation_ms = Quaternion.Identity;

            // fill predictions

            Vector3 nextPos = positionBuffer;
            Quaternion nextOrientation = orientationBuffer;
            Vector3 momentumPredict = momentum;
            Quaternion rotationPredict_ms = rotation_ms;

            predictions[0] = nextPos;

            const bool drag_enabled = true;
            const bool groundFriction_enabled = true;
            const bool woodwork_enabled = true;
            const bool netting_enabled = true;
            const bool groundRotationEffects_enabled = true;
            const bool swerve_enabled = true;

            float timeStep = 0.01f; //0.001f; // seconds
            // C++: int(timeStep * 1000.0f) == 10
            const uint timeStep_ms = 10;

            bool firstTime = true;

            ballTouchesNet = false;

            for (uint predictTime_ms = timeStep_ms; predictTime_ms < ballPredictionSize_ms; predictTime_ms += timeStep_ms)
            {
                float frictionFactor = 0.0f;

                // gravity

                // vz = vz0 + g * t
                momentumPredict.z = momentumPredict.z + gravity * timeStep;

                // air resistance

                float momentumVelo = momentumPredict.GetLength();
                float momentumVeloDragged = momentumVelo - drag * MathF.Pow(momentumVelo, 2.0f) * timeStep;
                if (drag_enabled) momentumPredict = momentumPredict.GetNormalized(0) * momentumVeloDragged;

                float ballBottom = nextPos.z - 0.11f;
                float grassInfluenceBias = clamp(1.0f - (ballBottom / grassHeight), 0.0f, 1.0f); // 0 == no friction, 1 == all friction
                // todo: seems to cause 'feedback' on multibump (1st bump: ball gets lots of rotation. second bump: rotation makes ball accelerate too much)
                grassInfluenceBias = MathF.Pow(grassInfluenceBias, 0.7f); // at half grass height, there's already a bigger amount of friction than 50%

                // bounce

                if (nextPos.z < 0.11f)
                {
                    if (momentumPredict.z < 0.0f)
                    {
                        frictionFactor = NormalizedClamp(-momentumPredict.z - 0.5f, 0.0f, 12.0f); // when the ball is slammed into the ground, there's gonna be more friction. only set it here so it is only done once (on impact)
                        momentumPredict.z = -momentumPredict.z * bounce;
                        momentumPredict.z = Math.Max(momentumPredict.z - linearBounce, 0.0f); // linear bounce
                    }

                    nextPos.z = 0.11f;
                }

                // ground friction

                if (nextPos.z < 0.11f + grassHeight && groundFriction_enabled)
                {
                    float adaptedFriction = (friction * grassInfluenceBias);

                    // v(t) = v(0) * (k ^ t)

                    Vector3 xy = momentumPredict.Get2D();
                    float velo = xy.GetLength();

                    float newVelo = velo - adaptedFriction * MathF.Pow(velo, 2.0f) * timeStep;

                    // linear friction
                    newVelo = clamp(newVelo - (linearFriction * grassInfluenceBias * timeStep), 0.0f, 100000.0f);

                    xy.Normalize(new Vector3(0));
                    xy = xy * newVelo;
                    momentumPredict.x = xy.x;
                    momentumPredict.y = xy.y;
                }

                float netAbsorbInv = 0.95f;
                float powFactor = 2.6f;
                float powerFac = 1.8f; // lol varnames
                float postAbsorbInv = 0.8f;
                float ballRadius = 0.11f;
                float postRadius = 0.07f;

                netAbsorbInv = MathF.Pow(netAbsorbInv, timeStep * 100.0f);

                // woodwork

                if (firstTime && woodwork_enabled)
                {
                    bool woodwork = false;

                    // posts

                    if (nextPos.z < goalHeight + ballRadius + postRadius && (nextPos.Get2D().GetAbsolute() - new Vector3(pitchHalfW, goalHalfWidth, 0)).GetLength() < ballRadius + postRadius)
                    {
                        Vector3 normal;

                        if (nextPos.x < 0)
                        {
                            // left side of pitch
                            if (nextPos.y < 0)
                            {
                                // 'lower' side of pitch
                                normal = (nextPos.Get2D() - new Vector3(-pitchHalfW, -goalHalfWidth, 0)).GetNormalized(new Vector3(1, 0, 0));
                                float nextPosZ = nextPos.z;
                                nextPos = new Vector3(-pitchHalfW, -goalHalfWidth, 0) + normal * (postRadius + ballRadius);
                                nextPos.z = nextPosZ;
                                woodwork = true;
                            }
                            else
                            {
                                // 'upper' side of pitch
                                normal = (nextPos.Get2D() - new Vector3(-pitchHalfW, goalHalfWidth, 0)).GetNormalized(new Vector3(1, 0, 0));
                                float nextPosZ = nextPos.z;
                                nextPos = new Vector3(-pitchHalfW, goalHalfWidth, 0) + normal * (postRadius + ballRadius);
                                nextPos.z = nextPosZ;
                                woodwork = true;
                            }
                        }
                        else
                        {
                            // right side of pitch
                            if (nextPos.y < 0)
                            {
                                // 'lower' side of pitch
                                normal = (nextPos.Get2D() - new Vector3(pitchHalfW, -goalHalfWidth, 0)).GetNormalized(new Vector3(-1, 0, 0));
                                float nextPosZ = nextPos.z;
                                nextPos = new Vector3(pitchHalfW, -goalHalfWidth, 0) + normal * (postRadius + ballRadius);
                                nextPos.z = nextPosZ;
                                woodwork = true;
                            }
                            else
                            {
                                // 'upper' side of pitch
                                normal = (nextPos.Get2D() - new Vector3(pitchHalfW, goalHalfWidth, 0)).GetNormalized(new Vector3(-1, 0, 0));
                                float nextPosZ = nextPos.z;
                                nextPos = new Vector3(pitchHalfW, goalHalfWidth, 0) + normal * (postRadius + ballRadius);
                                nextPos.z = nextPosZ;
                                woodwork = true;
                            }
                        }

                        momentumPredict = (momentumPredict.Get2D().GetNormalized(normal) + (normal * 1.1f)).GetNormalized() * momentumPredict.Get2D().GetLength() * postAbsorbInv + (new Vector3(0, 0, 1) * momentumPredict.z);
                    }

                    // crossbar

                    Vector3 nextPosXZ = nextPos * new Vector3(1, 0, 1);
                    if ((nextPosXZ.GetAbsolute() - new Vector3(pitchHalfW, 0, goalHeight)).GetLength() < ballRadius + postRadius &&
                        Math.Abs(nextPos.y) < goalHalfWidth + ballRadius + postRadius)
                    {
                        Vector3 normal;

                        if (nextPos.x < 0)
                        {
                            // left side of pitch
                            normal = (nextPosXZ - new Vector3(-pitchHalfW, 0, goalHeight)).GetNormalized(new Vector3(0, 0, 1));
                            float nextPosY = nextPos.y;
                            nextPos = new Vector3(-pitchHalfW, 0, goalHeight) + normal * (postRadius + ballRadius);
                            nextPos.y = nextPosY;
                            woodwork = true;
                        }
                        else
                        {
                            // right side of pitch
                            normal = (nextPosXZ - new Vector3(pitchHalfW, 0, goalHeight)).GetNormalized(new Vector3(0, 0, -1));
                            float nextPosY = nextPos.y;
                            nextPos = new Vector3(pitchHalfW, 0, goalHeight) + normal * (postRadius + ballRadius);
                            nextPos.y = nextPosY;
                            woodwork = true;
                        }

                        Vector3 momentumPredictXZ = momentumPredict * new Vector3(1, 0, 1);
                        momentumPredict = (momentumPredictXZ.GetNormalized(normal) + (normal * 1.1f)).GetNormalized() * momentumPredictXZ.GetLength() * postAbsorbInv + (new Vector3(0, 1, 0) * momentumPredict.y);
                    }

                    if (woodwork)
                    {
                        GoalpostSound?.Invoke(clamp(momentumPredict.GetLength() * 0.05f, 0.01f, 1.0f) * 0.5f * AudioVolume);
                    }
                }

                // netting

                if (predictTime_ms <= 10 && netting_enabled)
                {
                    bool ballIsInGoal = match.IsBallInGoal();
                    int inGoal = ballIsInGoal ? 1 : -1;

                    bool behindBackline = Math.Abs(nextPos.x) > pitchHalfW + 0.11f;
                    //bool behindGoalBack = Math.Abs(nextPos.x) > pitchHalfW + goalDepth + 0.11f;
                    bool beforeGoalBack = Math.Abs(nextPos.x) < pitchHalfW + goalDepth - 0.11f;
                    bool belowGoalHeight = nextPos.z < goalHeight + 0.11f;
                    //bool aboveGoalHeight = nextPos.z > goalHeight - 0.11f;
                    bool betweenGoalWidth = Math.Abs(nextPos.y) < goalHalfWidth - 0.11f;
                    //bool asideGoalWidth = Math.Abs(nextPos.y) > goalHalfWidth + 0.11f;

                    // side netting

                    if ((ballIsInGoal && !betweenGoalWidth && behindBackline))
                    {
                        float netDist;
                        netDist = Math.Abs(Math.Abs(nextPos.y) - goalHalfWidth);
                        netDist = clamp(netDist, 0, 1);
                        float power = MathF.Pow(netDist, powFactor) * -signSide(nextPos.y) * inGoal;

                        // net is stuck to woodwork so lay off there
                        // FAITHFUL: uses momentum (not position) - original behaviour
                        float woodworkTensionBiasInv = clamp((Math.Abs(momentumPredict.x) - pitchHalfW) * 2.0f, 0.0f, 1.0f);
                        float adaptedPowerFac = powerFac + (1.0f - woodworkTensionBiasInv) * 3.0f;

                        momentumPredict.y = momentumPredict.y * netAbsorbInv + power * adaptedPowerFac * (100 * timeStep);

                        if (predictTime_ms == 10) ballTouchesNet = true;
                    }

                    // rear netting

                    if ((ballIsInGoal && !beforeGoalBack && behindBackline))
                    {
                        float netDist;
                        netDist = Math.Abs(Math.Abs(nextPos.x) - (pitchHalfW + goalDepth));
                        netDist = clamp(netDist, 0, 1);
                        float power = MathF.Pow(netDist, powFactor) * -signSide(nextPos.x) * inGoal;
                        momentumPredict.x = momentumPredict.x * netAbsorbInv + power * powerFac * (100 * timeStep);

                        if (predictTime_ms == 10) ballTouchesNet = true;
                    }

                    // top netting

                    if ((ballIsInGoal && !belowGoalHeight && behindBackline))
                    { // todo: from above. so hard to code. wow.
                        float netDist;
                        netDist = Math.Abs(Math.Abs(nextPos.z) - goalHeight);
                        netDist = clamp(netDist, 0, 1);
                        float power = MathF.Pow(netDist, powFactor) * -inGoal;

                        // net is stuck to woodwork so lay off there
                        float woodworkTensionBiasInv = clamp((Math.Abs(momentumPredict.x) - pitchHalfW) * 2.0f, 0.0f, 1.0f);
                        float adaptedPowerFac = powerFac + (1.0f - woodworkTensionBiasInv) * 3.0f;

                        momentumPredict.z = momentumPredict.z * netAbsorbInv + power * adaptedPowerFac * (100 * timeStep);

                        if (predictTime_ms == 10) ballTouchesNet = true;
                    }
                } // </goal collisions>

                // calculate rotation

                if (nextPos.z < 0.11f + grassHeight && groundRotationEffects_enabled)
                {
                    // ground friction induced rotation
                    float xR, yR;

                    // x movement causes roll over y axis.. so this is correct ;)
                    float radius = 0.11f;
                    xR = momentumPredict.y / radius;
                    yR = momentumPredict.x / radius;

                    // clamp, because we can not rotate faster than this or the maths don't know what direction to rotate into anymore
                    Quaternion rotX = Quaternion.Identity;
                    rotX.SetAngleAxis(clamp(xR * 0.001f, -pi * 0.49f, pi * 0.49f), new Vector3(-1, 0, 0));
                    Quaternion rotY = Quaternion.Identity;
                    rotY.SetAngleAxis(clamp(yR * 0.001f, -pi * 0.49f, pi * 0.49f), new Vector3(0, 1, 0));

                    Quaternion groundRot = rotX * rotY;

                    Quaternion oldToNewRotation = rotationPredict_ms.GetRotationTo(groundRot).GetNormalized();
                    float rotationChangePerSecond = Math.Abs(oldToNewRotation.GetRotationAngle(Quaternion.Identity)) * 1000.0f;

                    float maxRotationChangePerSecond = 1.0f * pi * grassInfluenceBias;
                    // ball slams into ground; see origin of frictionFactor variable for more clarity. this happens only once per bounce
                    if (frictionFactor > 0.0f)
                    {
                        maxRotationChangePerSecond += 4.0f * pi;
                    }
                    float factor = 1.0f;
                    if (rotationChangePerSecond > maxRotationChangePerSecond) factor = maxRotationChangePerSecond / rotationChangePerSecond;
                    if (factor < 1.0f)
                    {
                        oldToNewRotation = oldToNewRotation.GetRotationMultipliedBy(factor);
                    }

                    Quaternion newRotationPredict_ms = oldToNewRotation * rotationPredict_ms;

                    // rotation induced ground friction

                    rotationPredict_ms.GetAngles(out float x, out float y, out float z);
                    x = -x;

                    // how fast the ball would move if we took 100% of its rotational velo
                    Vector3 ballRotationMomentum = new Vector3();
                    ballRotationMomentum.x = y * radius * 1000.0f; // * bias;
                    ballRotationMomentum.y = x * radius * 1000.0f; // * bias;

                    // mix (not sure if mathematically correct, i think so, but maybe check out on a rainy sunday once)
                    float rotBias = 0.01f; // lower == ball is lighter. higher == pitch/ball contact seems more 'rubbery'
                    rotBias *= grassInfluenceBias;

                    // ball slams into ground; see origin of frictionFactor variable for more clarity. this happens only once per bounce
                    if (frictionFactor > 0.0f)
                    {
                        rotBias += 0.5f * frictionFactor;
                    }
                    rotBias = clamp(rotBias, 0.0f, 1.0f);
                    momentumPredict.x = momentumPredict.x * (1.0f - rotBias) + ballRotationMomentum.x * rotBias;
                    momentumPredict.y = momentumPredict.y * (1.0f - rotBias) + ballRotationMomentum.y * rotBias;

                    // finally, add the previously calculated ground friction induced rotation
                    rotationPredict_ms = newRotationPredict_ms;
                }

                // magnus effect (swerve)

                if (swerve_enabled)
                {
                    Vector3 rotVec = new Vector3();
                    rotationPredict_ms.GetAngles(out rotVec.x, out rotVec.y, out rotVec.z);
                    rotVec = rotVec * 10.0f;

                    // magnus effect has a strength curve that goes down after a certain velocity
                    float swerveAmount = NormalizedClamp(momentumPredict.GetLength(), 0.0f, 70.0f);
                    // http://www.wolframalpha.com/input/?i=sin%28x+*+pi+*+0.7%29+^+2.2+from+x+%3D+0+to+1
                    // <bazkie_drunk> ^ tnx, past myself, that's very convenient!
                    swerveAmount = FastApprox.fastpow(MathF.Sin(swerveAmount * pi * 0.94f), 2.6f);
                    Vector3 adaptedMomentumPredict = momentumPredict.GetNormalized(0) * swerveAmount * 30.0f;

                    Vector3 swerve = adaptedMomentumPredict.GetCrossProduct(-rotVec) * 1.0f;

                    momentumPredict += swerve * timeStep;
                }

                // predict next ms

                nextPos += momentumPredict * timeStep;

                Vector3 rotationVector = new Vector3();
                rotationPredict_ms.GetAngles(out rotationVector.x, out rotationVector.y, out rotationVector.z);
                rotationVector = rotationVector * (timeStep / 0.001f);
                Quaternion rotationPredictTimeStepped = Quaternion.Identity;
                rotationPredictTimeStepped.SetAngles(rotationVector.x, rotationVector.y, rotationVector.z);

                nextOrientation = rotationPredictTimeStepped * nextOrientation;

                if (predictTime_ms % 10 == 0)
                {
                    predictions[predictTime_ms / 10] = nextPos;
                }

                if (predictTime_ms == 10)
                {
                    newMomentum = momentumPredict;
                    newRotation_ms = rotationPredict_ms;
                    orientPrediction = nextOrientation;
                }

                firstTime = false;
            }

            return new BallSpatialInfo(newMomentum, newRotation_ms);
        }

        public Vector3 GetAveragePosition(uint duration_ms)
        {
            uint total = 0;
            Vector3 averageVec = new Vector3();
            for (int i = ballPosHistory.Count - 1; i >= 0; i--)
            {
                averageVec += ballPosHistory[i];
                total++;
                if (total * 10 > duration_ms) break;
            }
            if (total > 0) averageVec = averageVec / (float)total; else averageVec = Predict(0);
            return averageVec;
        }

        public void TriggerBallTouchSound(float gain)
        {
            float finalGain = gain * 0.6f * AudioVolume;
            if (finalGain > 0.01f)
            {
                float pitch = 0.9f + random(0.0f, 0.2f);
                BallTouchSound?.Invoke(finalGain, pitch);
            }
        }

        public void Process()
        {
            // (original: debug-only BACKSPACE ball reset in non-release builds - not ported)

            BallSpatialInfo spatialInfo = CalculatePrediction();
            momentum = spatialInfo.momentum;
            rotation_ms = spatialInfo.rotation_ms;

            positionBuffer = Predict(10);
            orientationBuffer = orientPrediction;

            ballPosHistory.PushBack(positionBuffer);
            if (ballPosHistory.Count > ballHistorySize_ms) ballPosHistory.PopFront();

            //Vector3 changedMomentum = momentum - previousMomentum; (unused in the original)

            previousMomentum = momentum;
            previousPosition = positionBuffer;
        }

        public void ResetSituation(Vector3 focusPos)
        {
            momentum = new Vector3(0);
            rotation_ms = Quaternion.Identity;
            for (int i = 0; i < predictionCount; i++)
            {
                predictions[i] = focusPos + new Vector3(0, 0, 0.11f);
            }
            orientPrediction = Quaternion.Identity;
            ballPosHistory.Clear();
            previousMomentum = new Vector3(0);
            previousPosition = focusPos + new Vector3(0, 0, 0.11f);
            positionBuffer = focusPos + new Vector3(0, 0, 0.11f);
            orientationBuffer = Quaternion.Identity;
            ballTouchesNet = false;
        }
    }
}
