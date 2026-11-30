// Port of src/onthepitch/player/humanoid/animcollection.{hpp,cpp} (+ GetVelocityID from src/utils.cpp).
// Original: written by bastiaan konings schuiling 2008 - 2015, public domain.
//
// The complete animation library: loads every .anim (plain + mirrored), generates the "autogen" movement
// transitions from the templates, annotates every animation (touch body part, touch frame, quadrant,
// difficulty) and answers the crude selection queries the humanoid uses to pick its next animation.
//
// ORDER MATTERS: the index of an animation in the collection is its ID, and animation selection uses
// stable sorts, so ties are resolved by ID. Files are loaded in sorted path order (the original used the
// file system's unspecified directory order; google-research/football sorts as well).
//
// Not ported: Slowdown() and SmoothPositions() - defined in the original but never called.

using System;
using System.Collections.Generic;
using GameplayFootball.Blunted;
using static GameplayFootball.Blunted.BluntMath;
using static GameplayFootball.GameDefines;
using Vector3 = GameplayFootball.Blunted.Vector3;
using Quaternion = GameplayFootball.Blunted.Quaternion;

namespace GameplayFootball
{
    public enum e_DefString
    {
        e_DefString_Empty = 0,
        e_DefString_OutgoingSpecialState = 1,
        e_DefString_IncomingSpecialState = 2,
        e_DefString_SpecialVar1 = 3,
        e_DefString_SpecialVar2 = 4,
        e_DefString_Type = 5,
        e_DefString_Trap = 6,
        e_DefString_Deflect = 7,
        e_DefString_Interfere = 8,
        e_DefString_Trip = 9,
        e_DefString_ShortPass = 10,
        e_DefString_LongPass = 11,
        e_DefString_Shot = 12,
        e_DefString_Sliding = 13,
        e_DefString_Movement = 14,
        e_DefString_Special = 15,
        e_DefString_BallControl = 16,
        e_DefString_HighPass = 17,
        e_DefString_Catch = 18,
        e_DefString_OutgoingRetainState = 19,
        e_DefString_IncomingRetainState = 20,
        e_DefString_Size = 21
    }

    /// <summary>The velocity helpers defined in animcollection.hpp (+ GetVelocityID from src/utils.cpp).</summary>
    public static class AnimUtils
    {
        /// <summary>convert engine angle into football angle (different base orientation: 'down' on y instead of 'right' on x)</summary>
        public static float FixAngle(float angle)
        {
            float newAngle = angle;
            newAngle += 0.5f * pi;
            return ModulateIntoRange(-pi, pi, newAngle);
        }

        public static float RangeVelocity(float velocity)
        {
            float retVelocity = idleVelocity;
            if (velocity >= idleDribbleSwitch && velocity < dribbleWalkSwitch) retVelocity = dribbleVelocity;
            else if (velocity >= dribbleWalkSwitch && velocity < walkSprintSwitch) retVelocity = walkVelocity;
            else if (velocity >= walkSprintSwitch) retVelocity = sprintVelocity;
            return retVelocity;
        }

        public static float ClampVelocity(float velocity)
        {
            if (velocity < 0) return 0;
            if (velocity > sprintVelocity) return sprintVelocity;
            return velocity;
        }

        public static float FloorVelocity(float velocity)
        {
            float retVelocity = idleVelocity;
            if (velocity > 0 && velocity < dribbleVelocity) retVelocity = dribbleVelocity;
            else if (velocity <= walkVelocity) retVelocity = walkVelocity;
            else retVelocity = sprintVelocity;
            return retVelocity;
        }

        public static float EnumToFloatVelocity(e_Velocity velocity)
        {
            switch (velocity)
            {
                case e_Velocity.e_Velocity_Idle: return idleVelocity;
                case e_Velocity.e_Velocity_Dribble: return dribbleVelocity;
                case e_Velocity.e_Velocity_Walk: return walkVelocity;
                case e_Velocity.e_Velocity_Sprint: return sprintVelocity;
            }
            return 0;
        }

        public static e_Velocity FloatToEnumVelocity(float velocity)
        {
            float rangedVelocity = RangeVelocity(velocity);
            if (rangedVelocity == idleVelocity) return e_Velocity.e_Velocity_Idle;
            else if (rangedVelocity == dribbleVelocity) return e_Velocity.e_Velocity_Dribble;
            else if (rangedVelocity == walkVelocity) return e_Velocity.e_Velocity_Walk;
            else if (rangedVelocity == sprintVelocity) return e_Velocity.e_Velocity_Sprint;
            else return e_Velocity.e_Velocity_Idle;
        }

        public static int GetVelocityID(e_Velocity velo, bool treatDribbleAsWalk = false)
        {
            int id;
            switch (velo)
            {
                case e_Velocity.e_Velocity_Idle: id = 0; break;
                case e_Velocity.e_Velocity_Dribble: id = 1; break;
                case e_Velocity.e_Velocity_Walk: id = 2; break;
                case e_Velocity.e_Velocity_Sprint: id = 3; break;
                default: id = 0; break;
            }
            if (treatDribbleAsWalk && id > 1) id--;
            return id;
        }
    }

    public sealed class CrudeSelectionQuery
    {
        public bool byFunctionType = false;
        public e_FunctionType functionType;

        public bool byFoot = false;
        public e_Foot foot = e_Foot.e_Foot_Left;

        public bool heedForcedFoot = false;
        public e_Foot strongFoot = e_Foot.e_Foot_Right;

        public bool bySide = false;
        public Vector3 lookAtVecRel;

        public bool allowLastDitchAnims = false;

        public bool byIncomingVelocity = false;
        public bool incomingVelocity_Strict = false; // if true, allow no difference in velocity
        public bool incomingVelocity_NoDribbleToIdle = false;
        public bool incomingVelocity_NoDribbleToSprint = false;
        public bool incomingVelocity_ForceLinearity = false;
        public e_Velocity incomingVelocity;

        public bool byOutgoingVelocity = false;
        public e_Velocity outgoingVelocity;

        public bool byPickupBall = false;
        public bool pickupBall = true;

        public bool byIncomingBodyDirection = false;
        public Vector3 incomingBodyDirection;
        public bool incomingBodyDirection_Strict = false;
        public bool incomingBodyDirection_ForceLinearity = false;

        public bool byIncomingBallDirection = false;
        public Vector3 incomingBallDirection;

        public bool byOutgoingBallDirection = false;
        public Vector3 outgoingBallDirection;

        public bool byTripType = false;
        public int tripType;

        public Properties properties = new Properties();
    }

    public struct Quadrant
    {
        public int id;
        public Vector3 position;
        public e_Velocity velocity;
        public float angle;
    }

    public sealed class AnimCollection
    {
        readonly List<Animation> animations = new List<Animation>();
        readonly List<Quadrant> quadrants = new List<Quadrant>();
        readonly string[] defString = new string[(int)e_DefString.e_DefString_Size];
        readonly float maxIncomingBallDirectionDeviation;
        readonly float maxOutgoingBallDirectionDeviation;

        public static void FillNodeMap(Node targetNode, Dictionary<string, Node> nodeMap)
        {
            if (!nodeMap.ContainsKey(targetNode.GetName())) nodeMap.Add(targetNode.GetName(), targetNode); // std::map::insert
            var gatherNodes = new List<Node>();
            targetNode.GetNodes(gatherNodes);
            for (int i = 0; i < gatherNodes.Count; i++)
            {
                FillNodeMap(gatherNodes[i], nodeMap);
            }
        }

        public AnimCollection()
        {
            defString[0] = "";
            defString[1] = "outgoing_special_state";
            defString[2] = "incoming_special_state";
            defString[3] = "specialvar1";
            defString[4] = "specialvar2";
            defString[5] = "type";
            defString[6] = "trap";
            defString[7] = "deflect";
            defString[8] = "interfere";
            defString[9] = "trip";
            defString[10] = "shortpass";
            defString[11] = "longpass";
            defString[12] = "shot";
            defString[13] = "sliding";
            defString[14] = "movement";
            defString[15] = "special";
            defString[16] = "ballcontrol";
            defString[17] = "highpass";
            defString[18] = "catch";
            defString[19] = "outgoing_retain_state";
            defString[20] = "incoming_retain_state";

            maxIncomingBallDirectionDeviation = 0.25f * pi;
            maxOutgoingBallDirectionDeviation = 0.25f * pi;

            // quadrants denote the quantized outgoing movement - there are only certain possibilities:
            // idle - dribble - walk - run, in combination with angles: 0 - 20 - 45 - 90 - 135 - 180 (and their negatives, where applicable)
            // so every anim falls into one of these quadrants.

            // idle
            Quadrant quadrant;
            quadrant.id = 0;
            quadrant.velocity = e_Velocity.e_Velocity_Idle;
            quadrant.angle = 0;
            quadrant.position = new Vector3(0, 0, 0);
            quadrants.Add(quadrant);

            int id = 1;
            for (int velocityID = 1; velocityID < 4; velocityID++)
            {
                e_Velocity velocity = e_Velocity.e_Velocity_Idle;
                if (velocityID == 1) velocity = e_Velocity.e_Velocity_Dribble;
                else if (velocityID == 2) velocity = e_Velocity.e_Velocity_Walk;
                else if (velocityID == 3) velocity = e_Velocity.e_Velocity_Sprint;

                for (int angleID = 0; angleID < 11; angleID++)
                {
                    // FAITHFUL: angleID 10 is commented out in the original, so it reuses the previous
                    // iteration's (uninitialised in C++, in practice the last assigned) angle: -135 degrees.
                    float angle = pi / 180.0f * -135.0f;
                    if (angleID == 0) angle = pi / 180.0f * 0.0f;
                    else if (angleID == 1) angle = pi / 180.0f * 20.0f;
                    else if (angleID == 2) angle = pi / 180.0f * 45.0f;
                    else if (angleID == 3) angle = pi / 180.0f * 90.0f;
                    else if (angleID == 4) angle = pi / 180.0f * 135.0f;
                    else if (angleID == 5) angle = pi / 180.0f * 179.0f;
                    else if (angleID == 6) angle = pi / 180.0f * -20.0f;
                    else if (angleID == 7) angle = pi / 180.0f * -45.0f;
                    else if (angleID == 8) angle = pi / 180.0f * -90.0f;
                    else if (angleID == 9) angle = pi / 180.0f * -135.0f;

                    Quadrant q;
                    q.id = id;
                    q.velocity = velocity;
                    q.angle = angle;
                    q.position = new Vector3(0, -1, 0).GetRotated2D(angle) * AnimUtils.EnumToFloatVelocity(velocity);
                    quadrants.Add(q);
                    id++;
                }
            }
        }

        public void Clear()
        {
            animations.Clear();
        }

        static float GetAngle(int directionID)
        {
            float angle = 0.0f;
            switch (directionID)
            {
                case 0: angle = 0.0f; break;
                case 1: angle = 0.25f * pi; break;
                case 2: angle = -0.25f * pi; break;
                case 3: angle = 0.50f * pi; break;
                case 4: angle = -0.50f * pi; break;
                case 5: angle = 0.75f * pi; break;
                case 6: angle = -0.75f * pi; break;
                case 7: angle = 0.99f * pi; break;
                case 8: angle = -0.99f * pi; break;
            }
            return angle;
        }

        static void GenerateAutoAnims(List<Animation> templates, List<Animation> autoAnims)
        {
            const float leanAmount = 0.001f;
            const int frameCount = 25;
            const float margin = 0.01f;

            for (int t1 = 0; t1 < templates.Count; t1++)
            {
                for (int t2 = 0; t2 < templates.Count; t2++)
                {
                    Animation anim1 = templates[t1];
                    Animation anim2 = templates[t2];

                    for (int direction = 0; direction < 9; direction++)
                    {
                        float angle = GetAngle(direction);

                        float incomingVelocityT1 = anim1.GetIncomingVelocity();
                        float outgoingVelocityT2 = anim2.GetOutgoingVelocity();
                        float incomingBodyAngleT1 = anim1.GetIncomingBodyAngle();
                        float outgoingBodyAngleT2 = anim2.GetOutgoingBodyAngle();

                        bool legalAnim = true;

                        int incomingVeloID = AnimUtils.GetVelocityID(AnimUtils.FloatToEnumVelocity(incomingVelocityT1));
                        int outgoingVeloID = AnimUtils.GetVelocityID(AnimUtils.FloatToEnumVelocity(outgoingVelocityT2));
                        float averageVeloFactor = NormalizedClamp(incomingVeloID + outgoingVeloID, 0, 6);

                        // max acceleration
                        int veloIDDiff = outgoingVeloID - incomingVeloID;
                        if (veloIDDiff > 1) legalAnim = false;

                        // max deceleration
                        // use dot product to make sure "running 180 degrees" isn't considered "keeping the same velocity" and therefore legal.
                        float dot = new Vector3(0, -1, 0).GetDotProduct(new Vector3(0, -1, 0).GetRotated2D(angle));
                        int veloIDDiff_dotted = (int)MathF.Round(outgoingVeloID * dot - incomingVeloID, MidpointRounding.AwayFromZero);
                        if (veloIDDiff_dotted < -3) legalAnim = false;

                        if (incomingVeloID == 3 && outgoingVeloID == 1 && (Math.Abs(outgoingBodyAngleT2) > 0.25f * pi + margin || Math.Abs(angle) > 0.25f * pi + margin)) legalAnim = false; // no sprint to dribble with backwards body angle

                        // experimental block
                        if (incomingVeloID > 0 && outgoingVeloID > 0 && Math.Abs(angle) > 0.50f * pi + margin) legalAnim = false;

                        if (incomingVeloID + outgoingVeloID > 5 && Math.Abs(angle) > 0.25f * pi + margin) legalAnim = false; // sprint -> sprint
                        if (incomingVeloID + outgoingVeloID > 4 && Math.Abs(angle) > 0.25f * pi + margin) legalAnim = false; // walk -> sprint && sprint -> walk

                        float bodyAngleDelta = ModulateIntoRange(-pi, pi, outgoingBodyAngleT2 - incomingBodyAngleT1);
                        if (Math.Abs(angle + bodyAngleDelta) > 1.0f * pi + margin) legalAnim = false; // don't rotate over 180 degrees (we've got an anim for that the shorter away around anyway)

                        const float animSpeedFactor = 1.0f;

                        if (legalAnim == true)
                        {
                            Animation gen = new Animation(templates[t1]);
                            gen.SetName("autogen [v" + StringUtils.int_to_str(AnimUtils.GetVelocityID(AnimUtils.FloatToEnumVelocity(incomingVelocityT1))) +
                                        " b" + StringUtils.int_to_str((int)(incomingBodyAngleT1 / pi * 180)) +
                                        "] => [v" + StringUtils.int_to_str(AnimUtils.GetVelocityID(AnimUtils.FloatToEnumVelocity(outgoingVelocityT2))) +
                                        " b" + StringUtils.int_to_str((int)(outgoingBodyAngleT2 / pi * 180)) +
                                        " a" + StringUtils.int_to_str((int)(angle / pi * 180)) + "]");
                            gen.SetVariable("priority", "1");

                            List<NodeAnimation> nodeAnimsT1 = anim1.GetNodeAnimations();
                            List<NodeAnimation> nodeAnimsT2 = anim2.GetNodeAnimations();

                            for (int n = 0; n < nodeAnimsT1.Count; n++)
                            {
                                gen.GetNodeAnimations()[n].animation.Clear();

                                Utils.SortedIntMap<KeyFrame> animationT1 = nodeAnimsT1[n].animation;
                                Utils.SortedIntMap<KeyFrame> animationT2 = nodeAnimsT2[n].animation;

                                Vector3 cumulativePosition = new Vector3();
                                int prevFrame = 0;

                                Vector3 outgoingMovement = anim2.GetOutgoingMovement().GetRotated2D(angle);
                                Vector3 movementChangeMPS = (outgoingMovement - anim1.GetIncomingMovement()) * (100.0f / frameCount);

                                // COLLECT KEYFRAMES FOR THIS NODEANIM

                                var keyFrames = new List<int>(); // frames at which one of the two anims has a keyframe

                                // first, add all keyframes, even if duplicate
                                for (int k = 0; k < animationT1.Count; k++) keyFrames.Add(animationT1.KeyAt(k));
                                for (int k = 0; k < animationT2.Count; k++) keyFrames.Add(animationT2.KeyAt(k));

                                if (n == 0)
                                {
                                    // make sure there's 2 position keyframes close to each other at the start and at the end, so we will have the right ingoing and outgoing velocities
                                    keyFrames.Add(1);
                                    keyFrames.Add(23);
                                    for (int i = 2; i < frameCount - 2; i += 4) keyFrames.Add(i); // smoother
                                }

                                keyFrames.Sort();
                                // std::list::unique - delete (consecutive) duplicates
                                for (int k = keyFrames.Count - 1; k > 0; k--)
                                {
                                    if (keyFrames[k] == keyFrames[k - 1]) keyFrames.RemoveAt(k);
                                }

                                // ITERATE AND INTERPOLATE KEYFRAMES

                                foreach (int frame in keyFrames)
                                {
                                    float targetFrame = frame * (1.0f / animSpeedFactor);

                                    Quaternion orientationT1 = Quaternion.Identity;
                                    Quaternion orientationT2 = Quaternion.Identity;
                                    Vector3 positionT1 = new Vector3(), positionT2 = new Vector3();
                                    bool getOrientation = n != 0;
                                    bool getPosition = n == 0;
                                    templates[t1].GetInterpolatedValues(animationT1, frame, out orientationT1, out positionT1, getOrientation, getPosition);
                                    templates[t2].GetInterpolatedValues(animationT2, frame, out orientationT2, out positionT2, getOrientation, getPosition);

                                    float origBias = clamp(frame - 1.0f, 0.0f, frameCount - 3.0f) / ((float)frameCount - 3.0f); // version that ignores first and last 2 frames, so incoming/outgoing velo/angle will be correct
                                    float bias = origBias;
                                    bias = MathF.Pow(bias, 1.0f * (0.3f + 0.4f * averageVeloFactor + 0.3f * NormalizedClamp(movementChangeMPS.GetLength(), 0.0f, 20.0f)));
                                    bias = curve(bias, 0.7f); //0.3f// concentrate change in the middle of the anim

                                    Quaternion orientation = orientationT1.GetSlerped(bias, orientationT2);

                                    if (n == 1)
                                    { // body

                                        // body orientation
                                        Quaternion angleQuat = Quaternion.Identity;
                                        angleQuat.SetAngleAxis(angle * MathF.Pow((bias * 0.7f + origBias * 0.3f), 1.0f), new Vector3(0, 0, 1));
                                        orientation = angleQuat * orientation;

                                        // leaning
                                        movementChangeMPS = movementChangeMPS * (0.5f + 0.5f * ((anim1.GetIncomingMovement() * (1.0f - bias) + outgoingMovement * bias).GetLength() / sprintVelocity)); // high velo = more leaning into the wind and such :p
                                        Quaternion leanQuat = Quaternion.Identity;
                                        leanQuat.SetAngleAxis(movementChangeMPS.GetLength() * leanAmount * (0.5f + 0.5f * MathF.Sin(origBias * pi)),
                                                              new Vector3(0, 1, 0).GetRotated2D(movementChangeMPS.GetNormalized(0).GetAngle2D()));
                                        orientation = leanQuat * orientation;
                                    }

                                    float height = 0.0f;
                                    if (n == 0)
                                    { // player
                                        cumulativePosition += anim1.GetIncomingMovement() * ((frame - prevFrame) * 0.01f) * (1.0f - bias) +
                                                              outgoingMovement * ((frame - prevFrame) * 0.01f) * (bias);
                                        height = positionT1.z * (1.0f - bias) + positionT2.z * bias;
                                    }

                                    gen.SetKeyFrame(nodeAnimsT1[n].nodeName, (int)MathF.Floor(targetFrame), orientation, cumulativePosition * (1.0f / animSpeedFactor) + new Vector3(0, 0, height));

                                    prevFrame = frame;
                                }
                            }

                            gen.DirtyCache();
                            System.Diagnostics.Debug.Assert(gen.GetIncomingVelocity() == anim1.GetIncomingVelocity());
                            System.Diagnostics.Debug.Assert(gen.GetOutgoingVelocity() == anim2.GetOutgoingVelocity());

                            autoAnims.Add(gen);
                        } // == legalAnim
                    }
                }
            }

            Log.Notice("AnimCollection", "GenerateAutoAnims", StringUtils.int_to_str(autoAnims.Count) + " autogenerated anims! huzzah!");
        }

        /// <summary>DirectoryParser::Parse, but sorted (see the note at the top of this file).</summary>
        static List<string> ParseSorted(IGameFileSystem fileSystem, string directory, string extension)
        {
            var files = new List<string>(fileSystem.ListFiles(directory, extension, true));
            files.Sort(StringComparer.Ordinal);
            return files;
        }

        Animation LoadAnimation(IGameFileSystem fileSystem, string file, bool withExtension)
        {
            Animation animation = new Animation();
            if (withExtension) animation.AddExtension("football", new FootballAnimationExtension(animation));
            animation.Load(file, fileSystem.ReadAllText(file));
            return animation;
        }

        /// <param name="directory">"media/animations"</param>
        public void Load(ResourceCache resources, string directory)
        {
            IGameFileSystem fileSystem = resources.FileSystem;

            // load utility player to get things like foot position in the frames around the balltouch etc.

            Log.Notice("AnimCollection", "Load", "Loading utility player");

            ObjectLoader loader = new ObjectLoader(resources);
            Node playerNode = loader.LoadObject("media/objects/players/player.object");
            playerNode.SetName("player");
            playerNode.SetLocalMode(e_LocalMode.e_LocalMode_Absolute);

            var bodyParts = new List<SceneObject>();
            playerNode.GetObjects(e_ObjectType.e_ObjectType_Geometry, bodyParts, true);

            var nodeMap = new Dictionary<string, Node>(StringComparer.Ordinal);
            FillNodeMap(playerNode, nodeMap);

            // auto generated anims

            Log.Notice("AnimCollection", "Load", "Loading autogenerated animation templates");

            List<string> files = ParseSorted(fileSystem, directory + "/templates", "anim");

            var templates = new List<Animation>();
            for (int i = 0; i < files.Count; i++)
            {
                templates.Add(LoadAnimation(fileSystem, files[i], false));
            }

            var autoAnims = new List<Animation>();
            GenerateAutoAnims(templates, autoAnims);
            templates.Clear();

            for (int i = 0; i < autoAnims.Count; i++)
            {
                Animation animation = new Animation(autoAnims[i]);
                animation.AddExtension("football", new FootballAnimationExtension(animation));
                animation.Mirror();
                _PrepareAnim(animation, playerNode, bodyParts, nodeMap, false);

                animation = autoAnims[i];
                animation.AddExtension("football", new FootballAnimationExtension(animation));
                _PrepareAnim(animation, playerNode, bodyParts, nodeMap, false);
            }

            // load all other animations

            Log.Notice("AnimCollection", "Load", "Loading animations");

            files = ParseSorted(fileSystem, directory, "anim");

            const bool omitLuxuryAnims = true;

            for (int i = 0; i < files.Count; i++)
            {
                if ((omitLuxuryAnims && files[i].Contains("luxury")) || files[i].Contains("templates"))
                {
                    // ignoring
                }
                else
                {
                    for (int mirror = 0; mirror < 2; mirror++)
                    {
                        Animation animation = LoadAnimation(fileSystem, files[i], true);
                        if (mirror == 1) animation.Mirror();
                        _PrepareAnim(animation, playerNode, bodyParts, nodeMap, false);
                    }
                }
            }

            playerNode.Exit();

            Log.Notice("AnimCollection", "Load", "Ready");
        }

        public List<Animation> GetAnimations() { return animations; }

        public Animation GetAnim(int index) { return animations[index]; }

        public Quadrant GetQuadrant(int id) { return quadrants[id]; }

        public int QuadrantCount => quadrants.Count;

        public void CrudeSelection(List<int> dataSet, CrudeSelectionQuery query)
        {
            int animSize = animations.Count;
            for (int i = 0; i < animSize; i++)
            {
                Animation anim = animations[i];
                string animType = anim.GetAnimType();
                bool selectAnim = true;

                if (selectAnim)
                {
                    if (query.byFunctionType == true)
                    {
                        if (_CheckFunctionType(animType, query.functionType) == false) selectAnim = false;
                    }
                }

                if (selectAnim)
                {
                    if (query.byIncomingVelocity == true)
                    {
                        e_Velocity animIncomingVelocity = AnimUtils.FloatToEnumVelocity(anim.GetIncomingVelocity());
                        if (query.incomingVelocity_Strict == false)
                        {
                            selectAnim = true;
                            if (query.incomingVelocity_NoDribbleToIdle)
                            {
                                if (animIncomingVelocity == e_Velocity.e_Velocity_Idle && query.incomingVelocity == e_Velocity.e_Velocity_Dribble) selectAnim = false;
                            }
                            if (animIncomingVelocity == e_Velocity.e_Velocity_Idle && query.incomingVelocity == e_Velocity.e_Velocity_Walk) selectAnim = false;
                            if (animIncomingVelocity == e_Velocity.e_Velocity_Idle && query.incomingVelocity == e_Velocity.e_Velocity_Sprint) selectAnim = false;
                            if (animIncomingVelocity == e_Velocity.e_Velocity_Dribble && query.incomingVelocity == e_Velocity.e_Velocity_Idle) selectAnim = false;
                            if (animIncomingVelocity == e_Velocity.e_Velocity_Walk && query.incomingVelocity == e_Velocity.e_Velocity_Idle) selectAnim = false;
                            if (animIncomingVelocity == e_Velocity.e_Velocity_Sprint && query.incomingVelocity == e_Velocity.e_Velocity_Idle) selectAnim = false;
                            if (query.incomingVelocity_NoDribbleToSprint)
                            {
                                if (animIncomingVelocity == e_Velocity.e_Velocity_Sprint && query.incomingVelocity == e_Velocity.e_Velocity_Dribble) selectAnim = false;
                            }
                            if (query.incomingVelocity_ForceLinearity)
                            {
                                float animIncomingVelocityFloat = AnimUtils.RangeVelocity(anim.GetIncomingVelocity());
                                float animOutgoingVelocityFloat = AnimUtils.RangeVelocity(anim.GetOutgoingVelocity());
                                float queryVelocityFloat = AnimUtils.EnumToFloatVelocity(query.incomingVelocity);
                                if (AnimUtils.FloatToEnumVelocity(animIncomingVelocityFloat) == e_Velocity.e_Velocity_Dribble) animIncomingVelocityFloat = walkVelocity;
                                if (AnimUtils.FloatToEnumVelocity(animOutgoingVelocityFloat) == e_Velocity.e_Velocity_Dribble) animOutgoingVelocityFloat = walkVelocity;
                                if (AnimUtils.FloatToEnumVelocity(queryVelocityFloat) == e_Velocity.e_Velocity_Dribble) queryVelocityFloat = walkVelocity;
                                if (animIncomingVelocityFloat > Math.Max(queryVelocityFloat, animOutgoingVelocityFloat)) selectAnim = false;
                                if (animIncomingVelocityFloat < Math.Min(queryVelocityFloat, animOutgoingVelocityFloat)) selectAnim = false;
                            }
                        }
                        else
                        {
                            if (animIncomingVelocity != query.incomingVelocity) selectAnim = false;
                        }
                    }
                }

                if (selectAnim)
                {
                    if (query.byOutgoingVelocity == true)
                    {
                        if (AnimUtils.FloatToEnumVelocity(anim.GetOutgoingVelocity()) != query.outgoingVelocity) selectAnim = false;
                    }
                }

                if (selectAnim)
                {
                    if (query.bySide == true)
                    {
                        Vector3 animIncomingDirection = anim.GetIncomingBodyDirection();
                        Vector3 animOutgoingDirection = anim.GetOutgoingDirection().GetRotated2D(anim.GetOutgoingBodyAngle());
                        float animTurnAngle = animOutgoingDirection.GetAngle2D(animIncomingDirection);
                        Vector3 fencedDirection = query.lookAtVecRel.GetRotated2D(pi);
                        if (Math.Abs(animTurnAngle) > 0.06f * pi)
                        { // threshold
                            e_Side animSide = (animTurnAngle > 0) ? e_Side.e_Side_Left : e_Side.e_Side_Right;
                            float animIncomingToFenceAngle = fencedDirection.GetAngle2D(animIncomingDirection);
                            float queryIncomingToFenceAngle = fencedDirection.GetAngle2D(query.incomingBodyDirection);
                            float fenceToOutgoingAngle = animOutgoingDirection.GetAngle2D(fencedDirection);
                            e_Side animIncomingToFenceSide = (animIncomingToFenceAngle > 0) ? e_Side.e_Side_Left : e_Side.e_Side_Right;
                            e_Side queryIncomingToFenceSide = (queryIncomingToFenceAngle > 0) ? e_Side.e_Side_Left : e_Side.e_Side_Right;
                            e_Side fenceToAnimOutgoingSide = (fenceToOutgoingAngle > 0) ? e_Side.e_Side_Left : e_Side.e_Side_Right;
                            if (animIncomingToFenceSide == animSide && fenceToAnimOutgoingSide == animSide && Math.Abs(animIncomingToFenceAngle + fenceToOutgoingAngle) < pi) selectAnim = false;
                            // FAITHFUL: the original adds the side ENUM (0/1) to the angle here
                            if (queryIncomingToFenceSide == animSide && fenceToAnimOutgoingSide == animSide && Math.Abs((int)queryIncomingToFenceSide + fenceToOutgoingAngle) < pi) selectAnim = false;
                        }
                    }
                }

                if (selectAnim)
                {
                    if (query.byPickupBall == true)
                    {
                        if ((anim.GetVariable("outgoing_retain_state") == "" && query.pickupBall == true) ||
                            (anim.GetVariable("outgoing_retain_state") != "" && query.pickupBall == false))
                        {
                            selectAnim = false;
                        }
                    }
                }

                if (selectAnim)
                {
                    if (query.allowLastDitchAnims == false)
                    {
                        if (anim.GetVariable("lastditch") == "true")
                        {
                            selectAnim = false;
                        }
                    }
                }

                if (selectAnim)
                {
                    if (query.byIncomingBodyDirection == true && !(query.byIncomingVelocity == true && query.incomingVelocity == e_Velocity.e_Velocity_Idle))
                    {
                        float marginRadians = 0.06f * pi; // anims can deviate a few degrees from the desired (quantized) directions

                        if (AnimUtils.FloatToEnumVelocity(anim.GetIncomingVelocity()) != e_Velocity.e_Velocity_Idle)
                        {
                            Vector3 incomingBodyDir = anim.GetIncomingBodyDirection();

                            if (selectAnim)
                            {
                                if (Math.Abs(AnimUtils.FixAngle(anim.GetIncomingBodyDirection().GetAngle2D())) > Math.Abs(AnimUtils.FixAngle(query.incomingBodyDirection.GetAngle2D())) + marginRadians) selectAnim = false;
                            }

                            if (selectAnim)
                            {
                                Vector3 outgoingBodyDir = new Vector3(0, -1, 0).GetRotated2D(anim.GetOutgoingBodyAngle() + anim.GetOutgoingAngle());

                                if (query.incomingBodyDirection_Strict == true)
                                {
                                    if (Math.Abs(incomingBodyDir.GetAngle2D(query.incomingBodyDirection)) > marginRadians) selectAnim = false;
                                }
                                else
                                {
                                    if (Math.Abs(incomingBodyDir.GetAngle2D(query.incomingBodyDirection)) > 0.5f * pi + marginRadians) selectAnim = false;
                                }

                                if (query.incomingBodyDirection_ForceLinearity)
                                {
                                    float shortestAngle1 = incomingBodyDir.GetAngle2D(outgoingBodyDir);
                                    float shortestAngle2 = incomingBodyDir.GetAngle2D(query.incomingBodyDirection);
                                    if ((shortestAngle1 > marginRadians && shortestAngle2 > marginRadians) ||
                                        (shortestAngle1 < -marginRadians && shortestAngle2 < -marginRadians))
                                    {
                                        selectAnim = false;
                                    }
                                    if (Math.Abs(shortestAngle1) + Math.Abs(shortestAngle2) > pi + marginRadians) selectAnim = false;
                                }
                            }
                        }
                        else if (AnimUtils.FloatToEnumVelocity(anim.GetIncomingVelocity()) == e_Velocity.e_Velocity_Idle)
                        {
                            if (query.incomingBodyDirection_Strict == true)
                            {
                                if (Math.Abs(new Vector3(0, -1, 0).GetAngle2D(query.incomingBodyDirection)) > marginRadians) selectAnim = false;
                            }
                            else
                            {
                                if (Math.Abs(new Vector3(0, -1, 0).GetAngle2D(query.incomingBodyDirection)) > 0.25f * pi + marginRadians) selectAnim = false;
                            }
                        }
                    }
                }

                if (selectAnim)
                {
                    if (query.byIncomingBallDirection == true)
                    {
                        Vector3 animBallDirection = StringUtils.GetVectorFromString(anim.GetVariable("incomingballdirection"));
                        if (animBallDirection.GetLength() < 0.1f)
                        {
                            Log.Fatal("AnimCollection", "Crudeselection", "Anim " + anim.GetName() + " missing incoming ball direction");
                        }
                        if (animBallDirection.GetLength() != 0.0f && query.incomingBallDirection.GetLength() != 0.0f)
                        {
                            animBallDirection.z *= 0.4f;
                            animBallDirection.Normalize();
                            Vector3 adaptedIncomingBallDirection = query.incomingBallDirection;
                            adaptedIncomingBallDirection.z *= 0.4f;
                            adaptedIncomingBallDirection.Normalize();
                            float ballDirectionAngle = Math.Abs(adaptedIncomingBallDirection.GetAngle2D(animBallDirection));
                            float maxDeviation = (float)Math.Abs(StringUtils.atof(anim.GetVariable("incomingballdirection_maxdeviation")) * pi);
                            if (maxDeviation == 0.0f)
                            {
                                maxDeviation = maxIncomingBallDirectionDeviation; //0.45f;
                                if (animType == defString[(int)e_DefString.e_DefString_Deflect]) maxDeviation = 0.4f * pi;
                            }
                            if (ballDirectionAngle > maxDeviation) selectAnim = false;
                        }
                    }
                }

                if (selectAnim)
                {
                    if (query.byOutgoingBallDirection == true)
                    {
                        Vector3 animBallDirection = StringUtils.GetVectorFromString(anim.GetVariable("balldirection"));
                        animBallDirection.Normalize(new Vector3(0));
                        float ballDirectionAngle = Math.Abs(query.outgoingBallDirection.Get2D().GetNormalized(animBallDirection).GetAngle2D(animBallDirection));
                        float maxDeviation = (float)Math.Abs(StringUtils.atof(anim.GetVariable("outgoingballdirection_maxdeviation")) * pi);
                        if (maxDeviation == 0.0)
                        {
                            maxDeviation = maxOutgoingBallDirectionDeviation;
                        }
                        if (ballDirectionAngle > maxDeviation) selectAnim = false;
                    }
                }

                if (selectAnim)
                {
                    if (query.properties.Get("incoming_special_state") != anim.GetVariable("incoming_special_state")) selectAnim = false;
                    if ((query.functionType == e_FunctionType.e_FunctionType_Deflect || ((query.properties.Get("incoming_retain_state") != "") != (anim.GetVariable("incoming_retain_state") != ""))) &&
                        query.properties.Get("incoming_retain_state") != anim.GetVariable("incoming_retain_state")) selectAnim = false;
                    if (StringUtils.atof(query.properties.Get("specialvar1")) != StringUtils.atof(anim.GetVariable("specialvar1"))) selectAnim = false;
                    if (StringUtils.atof(query.properties.Get("specialvar2")) != StringUtils.atof(anim.GetVariable("specialvar2"))) selectAnim = false;
                }

                if (selectAnim)
                {
                    if (query.byTripType == true)
                    {
                        if ((int)Math.Round(StringUtils.atof(anim.GetVariable("triptype")), MidpointRounding.AwayFromZero) != query.tripType) selectAnim = false;
                    }
                }

                if (selectAnim)
                {
                    if (query.heedForcedFoot == true)
                    {
                        string forcedFoot = anim.GetVariable("forcedfoot");
                        int which = 0;
                        if (forcedFoot == "strong") which = 1;
                        else if (forcedFoot == "weak") which = 2;
                        if (which != 0)
                        {
                            string touchFoot = anim.GetVariable("touchfoot");
                            e_Foot animFoot = e_Foot.e_Foot_Right;
                            if (touchFoot == "left") animFoot = e_Foot.e_Foot_Left;
                            if (anim.GetCurrentFoot() == e_Foot.e_Foot_Left)
                            {
                                animFoot = animFoot == e_Foot.e_Foot_Left ? e_Foot.e_Foot_Right : e_Foot.e_Foot_Left;
                            }
                            if (which == 1 && query.strongFoot != animFoot) selectAnim = false;
                            if (which == 2 && query.strongFoot == animFoot) selectAnim = false;
                        }
                    }
                }

                if (selectAnim) dataSet.Add(i);
            }
        }

        public int GetQuadrantID(Animation animation, Vector3 movement, float angle)
        {
            Vector3 adaptedMovement = movement.GetNormalized(0) * AnimUtils.RangeVelocity(movement.GetLength());
            int quadrantID = 0;
            float shortestDistance = 100000.0f;
            for (int i = 0; i < quadrants.Count; i++)
            {
                float distance = adaptedMovement.GetDistance(quadrants[i].position);
                if (distance < shortestDistance)
                {
                    shortestDistance = distance;
                    quadrantID = quadrants[i].id;
                }
            }
            return quadrantID;
        }

        /// <summary>
        /// Finds the body part closest to the ball at the touch frame ("touch_bodypart"). The rest of the
        /// original function (extra touch keyframes around the touch) is dead code after an early
        /// "return animTouchFrame; // XDEBUG disable this" and is not ported.
        /// </summary>
        static int AddExtraTouches(Animation animation, Node playerNode, List<SceneObject> bodyParts, Dictionary<string, Node> nodeMap)
        {
            var football = (FootballAnimationExtension)animation.GetExtension("football");
            bool isTouch = football.GetFirstTouch(out Vector3 animBallPos, out int animTouchFrame);
            if (isTouch)
            {
                animation.Apply(nodeMap, animTouchFrame, 0, false);

                SceneObject closestBodyPart = bodyParts[0];
                float closestDistance = 100;
                for (int i = 0; i < bodyParts.Count; i++)
                {
                    float distance = (animBallPos - bodyParts[i].GetDerivedPosition()).GetLength();
                    if (distance < closestDistance)
                    {
                        closestDistance = distance;
                        closestBodyPart = bodyParts[i];
                    }
                }

                animation.SetVariable("touch_bodypart", closestBodyPart.GetName());

                return animTouchFrame; // XDEBUG disable this (original)
            }
            return -1; // default (C++: animTouchFrame stays -1)
        }

        static float CalculateAnimDifficulty(Animation animation, out float absoluteDifficulty)
        {
            bool isTouch = ((FootballAnimationExtension)animation.GetExtension("football")).GetFirstTouch(out Vector3 animBallPos, out int animTouchFrame);

            float bodyDirDifficulty = clamp(Math.Abs(animation.GetIncomingBodyDirection().GetAngle2D(animation.GetOutgoingBodyDirection()) / pi), 0.0f, 1.0f);
            float directionDifficulty = clamp(Math.Abs(new Vector3(0, -1, 0).GetAngle2D(animation.GetOutgoingDirection()) / pi), 0.0f, 1.0f);
            float veloChangeDifficulty = clamp(Math.Abs(animation.GetIncomingVelocity() - animation.GetOutgoingVelocity()) / sprintVelocity, 0.0f, 1.0f);
            float accelDifficulty = clamp((animation.GetOutgoingVelocity() - animation.GetIncomingVelocity()) / sprintVelocity, 0.0f, 1.0f);
            float veloDifficulty = (float)(veloChangeDifficulty * 0.5 + accelDifficulty * 0.5); // decelerating is easier than accelerating
            float averageVelocity = clamp((float)((animation.GetIncomingVelocity() + animation.GetOutgoingVelocity()) / (sprintVelocity * 2.0)), 0.0f, 1.0f);
            float movementDifficulty = clamp((animation.GetIncomingMovement() - animation.GetOutgoingMovement()).GetLength() / sprintVelocity, 0.0f, 1.0f) *
                                       MathF.Pow(averageVelocity, 2.0f);

            float bodyDirDifficultyWeight = 0.5f;
            float directionDifficultyWeight = 1.0f;
            float veloDifficultyWeight = 1.0f;
            float movementDifficultyWeight = 4.0f;

            float result = bodyDirDifficulty * bodyDirDifficultyWeight +
                           directionDifficulty * directionDifficultyWeight +
                           veloDifficulty * veloDifficultyWeight +
                           movementDifficulty * movementDifficultyWeight;
            result /= bodyDirDifficultyWeight + directionDifficultyWeight + veloDifficultyWeight + movementDifficultyWeight;

            float expectedFrameCount = 20 + result * 80;

            float absoluteDifficultyFactor = result; // towards 0.0 == easy .. towards 1.0 == hard
            absoluteDifficulty = clamp(absoluteDifficultyFactor, 0.0f, 1.0f);

            if (isTouch)
            {
                expectedFrameCount *= 1.1f;
                expectedFrameCount += 4;
            }

            absoluteDifficulty *= 0.88f;
            if (isTouch) absoluteDifficulty += 0.12f;

            expectedFrameCount = clamp(expectedFrameCount * 1.0f, 1, animation.GetEffectiveFrameCount() + 16);
            return expectedFrameCount;
        }

        void _PrepareAnim(Animation animation, Node playerNode, List<SceneObject> bodyParts, Dictionary<string, Node> nodeMap, bool convertAngledDribbleToWalk)
        {
            bool isTouch = ((FootballAnimationExtension)animation.GetExtension("football")).GetFirstTouch(out Vector3 animBallPos, out int animTouchFrame);
            string type = animation.GetAnimType();
            if (isTouch && (type == "movement" || type == "trip" || type == "special")) Log.Warning("AnimCollection", "_PrepareAnim", "invalid ball touch for animtype: " + animation.GetName());
            if (!isTouch && (type != "movement" && type != "trip" && type != "special")) Log.Warning("AnimCollection", "_PrepareAnim", "invalid ball touch for animtype: " + animation.GetName());

            CalculateAnimDifficulty(animation, out float absDiff);
            animation.SetVariable("animdifficultyfactor", StringUtils.real_to_str(absDiff));

            int touchFrame = AddExtraTouches(animation, playerNode, bodyParts, nodeMap);
            animation.SetVariable("touchframe", StringUtils.int_to_str(touchFrame));

            Vector3 movement = animation.GetOutgoingMovement();
            float angle = animation.GetOutgoingAngle();
            int quadrantID = GetQuadrantID(animation, movement, angle);
            animation.SetVariable("quadrant_id", StringUtils.int_to_str(quadrantID));

            animations.Add(animation);
        }

        bool _CheckFunctionType(string functionType, e_FunctionType queryFunctionType)
        {
            switch (queryFunctionType)
            {
                case e_FunctionType.e_FunctionType_Movement: return functionType == defString[(int)e_DefString.e_DefString_Movement];
                case e_FunctionType.e_FunctionType_BallControl: return functionType == defString[(int)e_DefString.e_DefString_BallControl];
                case e_FunctionType.e_FunctionType_Trap: return functionType == defString[(int)e_DefString.e_DefString_Trap];
                case e_FunctionType.e_FunctionType_ShortPass: return functionType == defString[(int)e_DefString.e_DefString_ShortPass];
                case e_FunctionType.e_FunctionType_LongPass: return functionType == defString[(int)e_DefString.e_DefString_LongPass];
                case e_FunctionType.e_FunctionType_HighPass: return functionType == defString[(int)e_DefString.e_DefString_HighPass];
                case e_FunctionType.e_FunctionType_Shot: return functionType == defString[(int)e_DefString.e_DefString_Shot];
                case e_FunctionType.e_FunctionType_Deflect: return functionType == defString[(int)e_DefString.e_DefString_Deflect];
                case e_FunctionType.e_FunctionType_Catch: return functionType == defString[(int)e_DefString.e_DefString_Catch];
                case e_FunctionType.e_FunctionType_Interfere: return functionType == defString[(int)e_DefString.e_DefString_Interfere];
                case e_FunctionType.e_FunctionType_Trip: return functionType == defString[(int)e_DefString.e_DefString_Trip];
                case e_FunctionType.e_FunctionType_Sliding: return functionType == defString[(int)e_DefString.e_DefString_Sliding];
                case e_FunctionType.e_FunctionType_Special: return functionType == defString[(int)e_DefString.e_DefString_Special];
                default: return false;
            }
        }
    }
}
