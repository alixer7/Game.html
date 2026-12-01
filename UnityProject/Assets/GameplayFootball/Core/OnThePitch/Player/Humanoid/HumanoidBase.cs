// Port of src/onthepitch/player/humanoid/humanoidbase.{hpp,cpp}.
// Original: written by bastiaan konings schuiling 2008 - 2015, public domain.
//
// The animated body of a player: every 10 ms step it advances the current animation one frame, asks the
// controller for a new command when the animation ends (or is interrupted), selects the next animation from the
// AnimCollection and computes the 'physics' path (positions per frame) that bends the animation towards the
// desired movement. The skeleton pose is written to the nodes in Put().
//
// Differences to the original, all outside the simulation:
//  * Rendering (skin/kit/hair textures, Hide, SetKit) lives in Runtime/HumanoidView. The CPU skinning
//    (PrepareFullbodyModel...) is FullbodyModel and optional: pass fullbodySourceNode = null for a headless
//    humanoid. The skeleton still receives the same base/straight preparation poses.
//  * The original runs PreparePutBuffers / FetchPutBuffers / Put on the render thread at the display rate, so the
//    node pose (which ball retaining and collisions read) depended on the frame rate. The port's match calls them
//    once after every simulation step (see MIGRATION_PLAN.md §3.12): deterministic, and identical to the
//    original running at an ideal 100 fps.
//  * Configuration values (gameplay_agilityfactor / gameplay_accelerationfactor) come from HumanoidSettings.
//  * Debug printf's are left out.

using System;
using System.Collections.Generic;
using GameplayFootball.Blunted;
using GameplayFootball.Utils;
using static GameplayFootball.Blunted.BluntMath;
using static GameplayFootball.Blunted.FastApprox;
using static GameplayFootball.GameDefines;
using static GameplayFootball.AnimUtils;
using static GameplayFootball.HumanoidUtils;
using static GameplayFootball.e_Velocity;
using static GameplayFootball.e_FunctionType;
using static GameplayFootball.e_InterruptAnim;
using static GameplayFootball.Blunted.e_Foot;
using Vector3 = GameplayFootball.Blunted.Vector3;
using Quaternion = GameplayFootball.Blunted.Quaternion;

namespace GameplayFootball
{
    /// <summary>The configuration values the humanoid reads every step (GetConfiguration()->GetReal(...)).</summary>
    public sealed class HumanoidSettings
    {
        /// <summary>"gameplay_agilityfactor"</summary>
        public float AgilityFactor = _default_AgilityFactor;
        /// <summary>"gameplay_accelerationfactor"</summary>
        public float AccelerationFactor = _default_AccelerationFactor;
        /// <summary>"gameplay_profile" (not in the original: classic = the original behaviour)</summary>
        public GameplayProfile Profile = GameplayProfile.Classic;

        public static readonly HumanoidSettings Default = new HumanoidSettings();
    }

    public class HumanoidBase
    {
        const float bodyRotationSmoothingFactor = 1.0f;
        const float bodyRotationSmoothingMaxAngle = 0.25f * pi;
        const float initialReQueueDelayFrames = 32;

        /// <summary>
        /// The engine clock (EnvironmentManager::GetTime_ms) when the humanoid is created. The original creates the
        /// players before it resets the game clock to 0, so this is always later than the first snapshot times;
        /// the node smoothers therefore show the file pose for the first few Put()s. Any value larger than the first
        /// ~60 ms of snapshot time reproduces that.
        /// </summary>
        public const ulong DefaultCreationTime_ms = 1000000000UL;

        protected Node fullbodyNode;
        protected FullbodyModel fullbody; // null when headless
        protected Vector3 fullbodyOffset;
        protected Node humanoidNode;

        protected IHumanoidMatch match;
        protected IHumanoidPlayer player;
        protected AnimCollection anims;
        protected readonly HumanoidSettings settings;

        protected readonly Dictionary<string, Node> nodeMap = new Dictionary<string, Node>();

        protected readonly AnimApplyBuffer animApplyBuffer = new AnimApplyBuffer();

        protected readonly AnimApplyBuffer buf_animApplyBuffer = new AnimApplyBuffer();
        protected readonly List<TemporalHumanoidNode> buf_TemporalHumanoidNodes = new List<TemporalHumanoidNode>();
        protected bool buf_LowDetailMode;
        protected int buf_bodyUpdatePhase;
        protected int buf_bodyUpdatePhaseOffset;

        protected readonly AnimApplyBuffer fetchedbuf_animApplyBuffer = new AnimApplyBuffer();
        protected ulong fetchedbuf_previousSnapshotTime_ms;
        protected bool fetchedbuf_LowDetailMode;
        protected int fetchedbuf_bodyUpdatePhase;
        protected int fetchedbuf_bodyUpdatePhaseOffset;

        protected readonly Dictionary<string, BiasedOffset> offsets = new Dictionary<string, BiasedOffset>();

        protected Anim currentAnim;
        protected Anim previousAnim;

        // position/rotation offsets at the start of currentAnim
        protected Vector3 startPos;
        protected float startAngle;

        // position/rotation offsets at the end of currentAnim
        protected Vector3 nextStartPos;
        protected float nextStartAngle;

        // realtime info
        protected readonly SpatialState spatialState = new SpatialState();

        protected Vector3 previousPosition2D;

        protected e_InterruptAnim interruptAnim;
        protected int reQueueDelayFrames;
        protected int tripType;
        protected Vector3 tripDirection;

        protected Vector3 decayingPositionOffset;
        protected float decayingDifficultyFactor;

        // for comparing dataset entries (C++: mutable members read by the sort predicates)
        protected e_Foot predicate_DesiredFoot;
        protected e_Velocity predicate_IncomingVelocity;
        protected Vector3 predicate_RelDesiredDirection;
        protected Vector3 predicate_DesiredDirection;
        protected float predicate_CorneringBias;
        protected e_Velocity predicate_DesiredVelocity;
        protected Vector3 predicate_RelIncomingBodyDirection;
        protected Vector3 predicate_LookAt;
        protected Vector3 predicate_RelDesiredTripDirection;
        protected Vector3 predicate_RelDesiredBallDirection;
        protected string predicate_NumericVariableName;
        protected float predicate_NumericVariableValue;

        protected MentalImage currentMentalImage;

        protected float _cache_AgilityFactor;
        protected float _cache_AccelerationFactor;

        protected float zMultiplier;
        protected readonly List<Vector3> allowedBodyDirVecs = new List<Vector3>();
        protected readonly List<float> allowedBodyDirAngles = new List<float>();
        protected readonly List<Vector3> preferredDirectionVecs = new List<Vector3>();
        protected readonly List<float> preferredDirectionAngles = new List<float>();

        protected readonly List<MovementHistoryEntry> movementHistory = new List<MovementHistoryEntry>();

        // sorting (std::stable_sort with the Compare* predicates, see StableKeySort)
        protected readonly StableKeySort sorter = new StableKeySort();
        protected readonly Func<int, double> key_FootSimilarity, key_IncomingVelocitySimilarity, key_MovementSimilarity,
            key_DirectionSimilarity, key_OutgoingVelocitySimilarity, key_IncomingBodyDirectionSimilarity, key_BodyDirectionSimilarity,
            key_TripDirectionSimilarity, key_BallDirectionSimilarity, key_BaseanimSimilarity, key_CatchOrDeflect, key_NumericVariable;

        /// <param name="fullbodySourceNode">fullbody.object root, or null for a humanoid without CPU skinning data</param>
        /// <param name="fileSystem">game data (base.anim.util / straight.anim.util)</param>
        public HumanoidBase(IHumanoidPlayer player, IHumanoidMatch match, Node humanoidSourceNode, Node fullbodySourceNode,
                            SortedDictionary<Vector3, Vector3> colorCoords, AnimCollection animCollection, IGameFileSystem fileSystem,
                            HumanoidSettings settings = null, int bodyUpdatePhaseOffset = 0, ulong creationTime_ms = DefaultCreationTime_ms)
        {
            this.match = match;
            this.player = player;
            this.anims = animCollection;
            this.settings = settings ?? HumanoidSettings.Default;
            buf_bodyUpdatePhaseOffset = bodyUpdatePhaseOffset;

            key_FootSimilarity = KeyFootSimilarity;
            key_IncomingVelocitySimilarity = KeyIncomingVelocitySimilarity;
            key_MovementSimilarity = KeyMovementSimilarity;
            key_DirectionSimilarity = KeyDirectionSimilarity;
            key_OutgoingVelocitySimilarity = KeyOutgoingVelocitySimilarity;
            key_IncomingBodyDirectionSimilarity = KeyIncomingBodyDirectionSimilarity;
            key_BodyDirectionSimilarity = KeyBodyDirectionSimilarity;
            key_TripDirectionSimilarity = KeyTripDirectionSimilarity;
            key_BallDirectionSimilarity = KeyBallDirectionSimilarity;
            key_BaseanimSimilarity = KeyBaseanimSimilarity;
            key_CatchOrDeflect = KeyCatchOrDeflect;
            key_NumericVariable = KeyNumericVariable;

            interruptAnim = e_InterruptAnim_None;
            reQueueDelayFrames = 0;
            buf_LowDetailMode = false;
            fetchedbuf_previousSnapshotTime_ms = 0;

            currentAnim = new Anim();
            previousAnim = new Anim();

            decayingPositionOffset = new Vector3(0);
            decayingDifficultyFactor = 0.0f;

            _cache_AgilityFactor = this.settings.AgilityFactor;
            _cache_AccelerationFactor = this.settings.AccelerationFactor;

            allowedBodyDirVecs.Add(new Vector3(0, -1, 0));
            allowedBodyDirVecs.Add(new Vector3(0, -1, 0).GetRotated2D((float)(-0.25 * pi)));
            allowedBodyDirVecs.Add(new Vector3(0, -1, 0).GetRotated2D((float)(0.25 * pi)));
            allowedBodyDirVecs.Add(new Vector3(0, -1, 0).GetRotated2D((float)(-0.75 * pi)));
            allowedBodyDirVecs.Add(new Vector3(0, -1, 0).GetRotated2D((float)(0.75 * pi)));
            allowedBodyDirAngles.Add((float)(0 * pi));
            allowedBodyDirAngles.Add((float)(0.25 * pi));
            allowedBodyDirAngles.Add((float)(-0.25 * pi));
            allowedBodyDirAngles.Add((float)(0.75 * pi));
            allowedBodyDirAngles.Add((float)(-0.75 * pi));

            preferredDirectionVecs.Add(new Vector3(0, -1, 0));
            preferredDirectionVecs.Add(new Vector3(0, -1, 0).GetRotated2D((float)(0.111 * pi)));
            preferredDirectionVecs.Add(new Vector3(0, -1, 0).GetRotated2D((float)(-0.111 * pi)));
            preferredDirectionVecs.Add(new Vector3(0, -1, 0).GetRotated2D((float)(0.25 * pi)));
            preferredDirectionVecs.Add(new Vector3(0, -1, 0).GetRotated2D((float)(-0.25 * pi)));
            preferredDirectionVecs.Add(new Vector3(0, -1, 0).GetRotated2D((float)(0.5 * pi)));
            preferredDirectionVecs.Add(new Vector3(0, -1, 0).GetRotated2D((float)(-0.5 * pi)));
            preferredDirectionVecs.Add(new Vector3(0, -1, 0).GetRotated2D((float)(0.75 * pi)));
            preferredDirectionVecs.Add(new Vector3(0, -1, 0).GetRotated2D((float)(-0.75 * pi)));
            preferredDirectionVecs.Add(new Vector3(0, -1, 0).GetRotated2D((float)(0.999 * pi)));
            preferredDirectionVecs.Add(new Vector3(0, -1, 0).GetRotated2D((float)(-0.999 * pi)));
            preferredDirectionAngles.Add((float)(0 * pi));
            preferredDirectionAngles.Add((float)(0.111 * pi)); // 20
            preferredDirectionAngles.Add((float)(-0.111 * pi));
            preferredDirectionAngles.Add((float)(0.25 * pi)); // 45
            preferredDirectionAngles.Add((float)(-0.25 * pi));
            preferredDirectionAngles.Add((float)(0.5 * pi)); // 90
            preferredDirectionAngles.Add((float)(-0.5 * pi));
            preferredDirectionAngles.Add((float)(0.75 * pi)); // 135
            preferredDirectionAngles.Add((float)(-0.75 * pi));
            preferredDirectionAngles.Add((float)(0.999 * pi)); // 180
            preferredDirectionAngles.Add((float)(-0.999 * pi));

            float playerHeight = player.GetPlayerHeight();
            zMultiplier = (1.0f / defaultPlayerHeight) * playerHeight;

            humanoidNode = new Node(humanoidSourceNode, "");
            humanoidNode.SetLocalMode(e_LocalMode.e_LocalMode_Absolute);

            if (fullbodySourceNode != null)
            {
                fullbodyNode = new Node(fullbodySourceNode, StringUtils.int_to_str(player.GetID()));
                fullbodyNode.SetLocalMode(e_LocalMode.e_LocalMode_Absolute);
            }

            AnimCollection.FillNodeMap(humanoidNode, nodeMap);
            FillTemporalHumanoidNodes(humanoidNode, buf_TemporalHumanoidNodes, creationTime_ms);

            if (fullbodyNode != null)
            {
                fullbody = new FullbodyModel(humanoidNode, fullbodyNode, nodeMap, zMultiplier);
                fullbody.PrepareFullbodyModel(colorCoords, fileSystem);
            }
            else
            {
                // same side effects on the skeleton as PrepareFullbodyModel
                FullbodyModel.ApplyUtilityAnim(fileSystem, FullbodyModel.BaseAnimFile, nodeMap);
                FullbodyModel.ApplyUtilityAnim(fileSystem, FullbodyModel.StraightAnimFile, nodeMap);
            }

            buf_bodyUpdatePhase = 0;

            ResetPosition(new Vector3(0), new Vector3(0));

            currentMentalImage = null;
        }

        static void FillTemporalHumanoidNodes(Node targetNode, List<TemporalHumanoidNode> temporalHumanoidNodes, ulong time_ms)
        {
            TemporalHumanoidNode temporalHumanoidNode = new TemporalHumanoidNode();
            temporalHumanoidNode.actualNode = targetNode;
            temporalHumanoidNode.cachedPosition = targetNode.GetPosition();
            temporalHumanoidNode.cachedOrientation = targetNode.GetRotation();
            temporalHumanoidNode.position.SetValue(targetNode.GetPosition(), time_ms);
            temporalHumanoidNode.orientation.SetValue(targetNode.GetRotation(), time_ms);
            temporalHumanoidNodes.Add(temporalHumanoidNode);

            List<Node> gatherNodes = new List<Node>();
            targetNode.GetNodes(gatherNodes);
            for (int i = 0; i < gatherNodes.Count; i++)
            {
                FillTemporalHumanoidNodes(gatherNodes[i], temporalHumanoidNodes, time_ms);
            }
        }

        // ------------------------------------------------------------------------------------------- accessors

        public int GetFrameNum() { return currentAnim.frameNum; }
        public int GetFrameCount() { return currentAnim.anim.GetFrameCount(); }

        public Vector3 GetPosition() { return spatialState.position; }
        public Vector3 GetDirectionVec() { return spatialState.directionVec; }
        public Vector3 GetBodyDirectionVec() { return spatialState.bodyDirectionVec; }
        public float GetAngle() { return spatialState.angle; }
        public float GetRelBodyAngle() { return spatialState.relBodyAngle; }
        public e_Velocity GetEnumVelocity() { return spatialState.enumVelocity; }
        public e_FunctionType GetCurrentFunctionType() { return currentAnim.functionType; }
        public e_FunctionType GetPreviousFunctionType() { return previousAnim.functionType; }
        public Vector3 GetMovement() { return spatialState.movement; }

        public Vector3 GetGeomPosition() { return humanoidNode.GetPosition(); }

        public Node GetHumanoidNode() { return humanoidNode; }
        public Node GetFullbodyNode() { return fullbodyNode; }
        /// <summary>null when the humanoid was created without fullbody (headless)</summary>
        public FullbodyModel GetFullbodyModel() { return fullbody; }
        public Vector3 GetFullbodyOffset() { return fullbodyOffset; }
        public float GetZMultiplier() { return zMultiplier; }

        public virtual float GetDecayingPositionOffsetLength() { return decayingPositionOffset.GetLength(); }
        public virtual float GetDecayingDifficultyFactor() { return decayingDifficultyFactor; }

        public Anim GetCurrentAnim() { return currentAnim; }
        public Anim GetPreviousAnim() { return previousAnim; }
        public Dictionary<string, Node> GetNodeMap() { return nodeMap; }
        public SpatialState GetSpatialState() { return spatialState; }

        // ------------------------------------------------------------------------------------------- fullbody

        public void UpdateFullbodyNodes()
        {
            fullbodyOffset = humanoidNode.GetPosition().Get2D();
            if (fullbody != null)
            {
                fullbodyNode.SetPosition(fullbodyOffset);
                fullbody.UpdateFullbodyNodes(fullbodyOffset);
            }
            // (hairstyle placement: Runtime/HumanoidView)
        }

        /// <summary>Low detail (far from the ball) bodies are re-skinned every other frame only.</summary>
        public bool NeedsModelUpdate()
        {
            if (buf_LowDetailMode && buf_bodyUpdatePhase != 1 - buf_bodyUpdatePhaseOffset) return false; else return true;
        }

        public void UpdateFullbodyModel(bool updateSrc = false)
        {
            if (fullbody != null) fullbody.UpdateFullbodyModel(updateSrc);
        }

        // ------------------------------------------------------------------------------------------- process

        public virtual void Process()
        {
            _cache_AgilityFactor = settings.AgilityFactor;
            _cache_AccelerationFactor = settings.AccelerationFactor;

            decayingPositionOffset *= 0.95f;
            if (decayingPositionOffset.GetLength() < 0.005) decayingPositionOffset.Set(0);
            decayingDifficultyFactor = clamp(decayingDifficultyFactor - 0.002f, 0.0f, 1.0f);

            if (currentMentalImage == null)
            {
                currentMentalImage = match.GetMentalImage(0);
            }

            CalculateSpatialState();
            spatialState.positionOffsetMovement = new Vector3(0);

            currentAnim.frameNum++;
            previousAnim.frameNum++;

            if (currentAnim.frameNum == currentAnim.anim.GetFrameCount() - 1 && interruptAnim == e_InterruptAnim_None)
            {
                interruptAnim = e_InterruptAnim_Switch;
            }

            // (original: 'mayReQueue' block, hard-wired to false)

            if (interruptAnim != e_InterruptAnim_None)
            {
                PlayerCommandQueue commandQueue = new PlayerCommandQueue();

                if (interruptAnim == e_InterruptAnim_Trip && tripType != 0)
                {
                    AddTripCommandToQueue(commandQueue, tripDirection, tripType);
                    tripType = 0;
                    commandQueue.Add(GetBasicMovementCommand(tripDirection, spatialState.floatVelocity)); // backup, if there's no applicable trip anim
                }
                else
                {
                    player.RequestCommand(commandQueue);
                }

                // iterate through the command queue and pick the first that is applicable
                bool found = false;
                for (int i = 0; i < commandQueue.Count; i++)
                {
                    PlayerCommand command = commandQueue[i];
                    found = SelectAnim(command, interruptAnim);
                    if (found) break;
                }

                if (interruptAnim != e_InterruptAnim_ReQueue && !found)
                {
                    Log.Error("HumanoidBase", "Process", "RED ALERT! NO APPLICABLE ANIM FOUND FOR HUMANOIDBASE! NOOOO! currentanimtype: " + currentAnim.anim.GetVariable("type"));
                }

                if (found)
                {
                    startPos = spatialState.position;
                    startAngle = spatialState.angle;

                    CalculatePredictedSituation(out nextStartPos, out nextStartAngle);

                    animApplyBuffer.anim = currentAnim.anim;
                    animApplyBuffer.smooth = true;
                    animApplyBuffer.smoothFactor = (interruptAnim == e_InterruptAnim_Switch) ? 0.6f : 1.0f;

                    // decaying difficulty
                    float animDiff = (float)StringUtils.atof(currentAnim.anim.GetVariable("animdifficultyfactor"));
                    if (animDiff > decayingDifficultyFactor) decayingDifficultyFactor = animDiff;

                    if (interruptAnim == e_InterruptAnim_ReQueue && previousAnim.functionType == currentAnim.functionType)
                    {
                        reQueueDelayFrames = (int)initialReQueueDelayFrames; // don't try requeueing (some types of anims, see selectanim()) too often
                    }
                }
            }
            reQueueDelayFrames = (int)clamp(reQueueDelayFrames - 1, 0, 10000);

            interruptAnim = e_InterruptAnim_None;

            if (startPos.z != 0.0f)
            {
                Log.Fatal("HumanoidBase", "Process", "BWAAAAAH FLYING PLAYERS!! height: " + StringUtils.real_to_str(startPos.z));
            }

            float frameBias = (currentAnim.frameNum + 1) / (float)(currentAnim.anim.GetEffectiveFrameCount() + 1);
            currentAnim.rotationSmuggleOffset = currentAnim.rotationSmuggle.begin * (1.0f - frameBias) +
                                                currentAnim.rotationSmuggle.end * frameBias;

            animApplyBuffer.frameNum = currentAnim.frameNum;

            if (currentAnim.positions.Count > currentAnim.frameNum)
            {
                animApplyBuffer.position = startPos + currentAnim.actionSmuggleOffset + currentAnim.actionSmuggleSustainOffset + currentAnim.movementSmuggleOffset + currentAnim.positions[currentAnim.frameNum];
                animApplyBuffer.orientation = startAngle + currentAnim.rotationSmuggleOffset;
                animApplyBuffer.noPos = true;
            }
            else
            {
                animApplyBuffer.position = startPos + currentAnim.actionSmuggleOffset + currentAnim.actionSmuggleSustainOffset + currentAnim.movementSmuggleOffset;
                animApplyBuffer.orientation = startAngle;
                animApplyBuffer.noPos = false;
            }

            animApplyBuffer.SetOffsets(offsets);
        }

        public void PreparePutBuffers(ulong snapshotTime_ms)
        {
            CalculateGeomOffsets();

            buf_animApplyBuffer.CopyFrom(animApplyBuffer);
            buf_animApplyBuffer.snapshotTime_ms = snapshotTime_ms;

            buf_LowDetailMode = false;
            if (player.GetExternalController() == null && !match.GetPause())
            {
                Vector3 focusPos = match.GetBall().Predict(100).Get2D();
                if (match.GetDesignatedPossessionPlayer() != null)
                {
                    focusPos = focusPos * 0.5f + match.GetDesignatedPossessionPlayer().GetPosition() * 0.5f;
                }
                if ((spatialState.position - focusPos).GetLength() > 14.0f) buf_LowDetailMode = true;
            }
        }

        public void FetchPutBuffers(ulong putTime_ms)
        {
            fetchedbuf_animApplyBuffer.CopyFrom(buf_animApplyBuffer);
            fetchedbuf_LowDetailMode = buf_LowDetailMode;
            buf_bodyUpdatePhase++;
            if (buf_bodyUpdatePhase == 2) buf_bodyUpdatePhase = 0;
            fetchedbuf_bodyUpdatePhase = buf_bodyUpdatePhase;
            fetchedbuf_bodyUpdatePhaseOffset = buf_bodyUpdatePhaseOffset;
        }

        /// <summary>Applies the fetched animation frame to the skeleton (with smoothing), then the 20 ms temporal smoothing
        /// at match.GetPreviousPutTime_ms().</summary>
        public void Put()
        {
            ulong timeDiff_ms = unchecked(fetchedbuf_animApplyBuffer.snapshotTime_ms - fetchedbuf_previousSnapshotTime_ms);
            timeDiff_ms = (ulong)clamp(timeDiff_ms, 10, 50);
            fetchedbuf_previousSnapshotTime_ms = fetchedbuf_animApplyBuffer.snapshotTime_ms;

            // start from the unsmoothed result of the previous Put
            for (int i = 0; i < buf_TemporalHumanoidNodes.Count; i++)
            {
                buf_TemporalHumanoidNodes[i].actualNode.SetPosition(buf_TemporalHumanoidNodes[i].cachedPosition, false);
                buf_TemporalHumanoidNodes[i].actualNode.SetRotation(buf_TemporalHumanoidNodes[i].cachedOrientation, false);
            }
            humanoidNode.RecursiveUpdateSpatialData(e_SpatialDataType.e_SpatialDataType_Both);

            fetchedbuf_animApplyBuffer.anim.Apply(nodeMap, fetchedbuf_animApplyBuffer.frameNum, -1, fetchedbuf_animApplyBuffer.smooth, fetchedbuf_animApplyBuffer.smoothFactor,
                                                  fetchedbuf_animApplyBuffer.position, fetchedbuf_animApplyBuffer.orientation, fetchedbuf_animApplyBuffer.offsets,
                                                  movementHistory, (int)timeDiff_ms, fetchedbuf_animApplyBuffer.noPos, false);

            humanoidNode.RecursiveUpdateSpatialData(e_SpatialDataType.e_SpatialDataType_Both);

            // temporal smoother
            ulong previousPutTime_ms = match.GetPreviousPutTime_ms();
            for (int i = 0; i < buf_TemporalHumanoidNodes.Count; i++)
            {
                TemporalHumanoidNode node = buf_TemporalHumanoidNodes[i];
                node.cachedPosition = node.actualNode.GetPosition();
                node.cachedOrientation = node.actualNode.GetRotation();
                node.position.SetValue(node.actualNode.GetPosition(), fetchedbuf_animApplyBuffer.snapshotTime_ms);
                node.orientation.SetValue(node.actualNode.GetRotation(), fetchedbuf_animApplyBuffer.snapshotTime_ms);
                node.actualNode.SetPosition(node.position.GetValue(previousPutTime_ms), false);
                node.actualNode.SetRotation(node.orientation.GetValue(previousPutTime_ms), false);
            }
            humanoidNode.RecursiveUpdateSpatialData(e_SpatialDataType.e_SpatialDataType_Both);

            UpdateFullbodyNodes();
        }

        /// <summary>Procedural offsets (head looking at the ball etc.). Empty in HumanoidBase (original: all 'todo').</summary>
        public virtual void CalculateGeomOffsets()
        {
        }

        public void SetOffset(string nodeName, float bias, Quaternion orientation, bool isRelative = false)
        {
            if (!offsets.ContainsKey(nodeName))
            {
                if (bias != 0)
                {
                    BiasedOffset biasedOffset = new BiasedOffset();
                    biasedOffset.bias = bias;
                    biasedOffset.orientation = orientation;
                    biasedOffset.isRelative = isRelative;
                    offsets.Add(nodeName, biasedOffset);
                }
            }
            else
            {
                if (bias != 0)
                {
                    BiasedOffset biasedOffset = new BiasedOffset();
                    biasedOffset.bias = bias;
                    biasedOffset.orientation = orientation;
                    biasedOffset.isRelative = isRelative;
                    offsets[nodeName] = biasedOffset;
                }
                else
                {
                    offsets.Remove(nodeName);
                }
            }
        }

        public int GetIdleMovementAnimID()
        {
            CrudeSelectionQuery query = new CrudeSelectionQuery();
            query.byFunctionType = true;
            query.functionType = e_FunctionType_Movement;
            query.byIncomingVelocity = true;
            query.incomingVelocity = e_Velocity_Idle;
            query.byOutgoingVelocity = true;
            query.outgoingVelocity = e_Velocity_Idle;

            List<int> dataSet = new List<int>();
            anims.CrudeSelection(dataSet, query);

            int desiredIdleLevel = 1;
            SetNumericVariableSimilarityPredicate("idlelevel", desiredIdleLevel);
            sorter.Sort(dataSet, key_NumericVariable);

            SetIncomingBodyDirectionSimilarityPredicate(new Vector3(0, -1, 0));
            sorter.Sort(dataSet, key_IncomingBodyDirectionSimilarity);

            SetIncomingVelocitySimilarityPredicate(e_Velocity_Idle);
            sorter.Sort(dataSet, key_IncomingVelocitySimilarity);

            SetMovementSimilarityPredicate(new Vector3(0, -1, 0), e_Velocity_Idle);
            SetBodyDirectionSimilarityPredicate(spatialState.position + new Vector3(0, -10, 0).GetRotated2D(spatialState.angle)); // lookat
            sorter.Sort(dataSet, key_BodyDirectionSimilarity);
            sorter.Sort(dataSet, key_MovementSimilarity);

            return dataSet[0];
        }

        public void ResetPosition(Vector3 newPos, Vector3 focusPos)
        {
            startPos = newPos;
            startAngle = FixAngle((focusPos - newPos).GetNormalized(new Vector3(0, -1, 0)).GetAngle2D());
            nextStartPos = startPos;
            nextStartAngle = startAngle;
            previousPosition2D = startPos;
            spatialState.position = startPos;
            spatialState.angle = startAngle;
            spatialState.directionVec = new Vector3(0, -1, 0).GetRotated2D(startAngle);
            spatialState.floatVelocity = 0;
            spatialState.enumVelocity = e_Velocity_Idle;
            spatialState.movement = new Vector3(0);
            spatialState.relBodyDirectionVec = new Vector3(0, -1, 0);
            spatialState.relBodyAngle = 0;
            spatialState.bodyDirectionVec = new Vector3(0, -1, 0);
            spatialState.bodyAngle = 0;
            spatialState.foot = e_Foot_Right;

            int idleAnimID = GetIdleMovementAnimID();
            currentAnim.id = idleAnimID;
            currentAnim.anim = anims.GetAnim(currentAnim.id);
            currentAnim.positions.Clear();
            currentAnim.positions.AddRange(match.GetAnimPositionCache(currentAnim.anim));
            currentAnim.frameNum = (int)random(0, currentAnim.anim.GetEffectiveFrameCount() - 1);
            currentAnim.radiusOffset = 0.0f;
            currentAnim.touchFrame = -1;
            currentAnim.originatingInterrupt = e_InterruptAnim_None;
            currentAnim.fullActionSmuggle = new Vector3(0);
            currentAnim.actionSmuggle = new Vector3(0);
            currentAnim.actionSmuggleOffset = new Vector3(0);
            currentAnim.actionSmuggleSustain = new Vector3(0);
            currentAnim.actionSmuggleSustainOffset = new Vector3(0);
            currentAnim.movementSmuggle = new Vector3(0);
            currentAnim.movementSmuggleOffset = new Vector3(0);
            currentAnim.rotationSmuggle.begin = 0;
            currentAnim.rotationSmuggle.end = 0;
            currentAnim.rotationSmuggleOffset = 0;
            currentAnim.functionType = e_FunctionType_Movement;
            currentAnim.incomingMovement = new Vector3(0);
            currentAnim.outgoingMovement = new Vector3(0);
            currentAnim.positionOffset = new Vector3(0);
            previousAnim.id = idleAnimID;
            previousAnim.anim = currentAnim.anim;
            previousAnim.positions.Clear();
            previousAnim.positions.AddRange(match.GetAnimPositionCache(previousAnim.anim));
            previousAnim.frameNum = 0;
            previousAnim.radiusOffset = 0.0f;
            previousAnim.touchFrame = -1;
            previousAnim.originatingInterrupt = e_InterruptAnim_None;
            previousAnim.fullActionSmuggle = new Vector3(0);
            previousAnim.actionSmuggle = new Vector3(0);
            previousAnim.actionSmuggleOffset = new Vector3(0);
            previousAnim.actionSmuggleSustain = new Vector3(0);
            previousAnim.actionSmuggleSustainOffset = new Vector3(0);
            previousAnim.movementSmuggle = new Vector3(0);
            previousAnim.movementSmuggleOffset = new Vector3(0);
            previousAnim.rotationSmuggle.begin = 0;
            previousAnim.rotationSmuggle.end = 0;
            previousAnim.rotationSmuggleOffset = 0;
            previousAnim.functionType = e_FunctionType_Movement;
            previousAnim.incomingMovement = new Vector3(0);
            previousAnim.outgoingMovement = new Vector3(0);
            previousAnim.positionOffset = new Vector3(0);

            humanoidNode.SetPosition(startPos, false);

            animApplyBuffer.anim = currentAnim.anim;
            animApplyBuffer.smooth = false;
            animApplyBuffer.smoothFactor = 0.0f;
            animApplyBuffer.position = startPos;
            animApplyBuffer.orientation = startAngle;
            animApplyBuffer.offsets.Clear();

            buf_animApplyBuffer.CopyFrom(animApplyBuffer);

            interruptAnim = e_InterruptAnim_None;
            tripType = 0;

            decayingPositionOffset = new Vector3(0);
            decayingDifficultyFactor = 0.0f;

            movementHistory.Clear();
        }

        public void OffsetPosition(Vector3 offset)
        {
            float cheat = 1.0f;
            nextStartPos += offset * cheat;
            startPos += offset * cheat;
            spatialState.position += offset * cheat;
            spatialState.positionOffsetMovement += offset * 100.0f * cheat;
            decayingPositionOffset += offset * cheat;
            if (decayingPositionOffset.GetLength() > 0.1f) decayingPositionOffset = decayingPositionOffset.GetNormalized() * 0.1f;
            currentAnim.positionOffset += offset * cheat;
        }

        public void TripMe(Vector3 tripVector, int tripType)
        {
            if (match.GetBallRetainer() == player) return;

            if (currentAnim.anim.GetVariable("incoming_special_state") == "" && currentAnim.anim.GetVariable("outgoing_special_state") == "")
            {
                if (this.interruptAnim == e_InterruptAnim_None && (currentAnim.functionType != e_FunctionType_Trip || (currentAnim.anim.GetVariable("triptype") == "1" && tripType > 1))
                                                                && currentAnim.functionType != e_FunctionType_Sliding)
                {
                    this.interruptAnim = e_InterruptAnim_Trip;
                    this.tripDirection = tripVector;
                    this.tripType = tripType;
                }
            }
        }

        public virtual void ResetSituation(Vector3 focusPos)
        {
            currentMentalImage = null;
            ResetPosition(spatialState.position, focusPos);
        }

        // ------------------------------------------------------------------------------------------- selection helpers

        protected bool _HighOrBouncyBall()
        {
            float ballHeight1 = match.GetBall().Predict(10).z;
            float ballHeight2 = match.GetBall().Predict((int)defaultTouchOffset_ms).z;
            float ballBounce = Math.Abs(match.GetBall().GetMovement().z);
            bool highBall = false;
            if (ballHeight1 > 0.3f || ballHeight2 > 0.3f)
            {
                highBall = true;
            }
            else if (ballBounce > 1.0f)
            { // low balls are also treated as 'high ball' when there's a lot of bounce going on (hard to control)
                highBall = true;
            }
            return highBall;
        }

        /// <summary>ALERT: set sorting predicates before calling this function. strict kinda overrules the allowedstuff (original)</summary>
        protected void _KeepBestDirectionAnims(List<int> dataSet, PlayerCommand command, bool strict = true, float allowedAngle = 0, int allowedVelocitySteps = 0, int forcedQuadrantID = -1)
        {
            int bestQuadrantID = forcedQuadrantID;

            if (bestQuadrantID == -1)
            {
                // sort by best quadrant
                sorter.Sort(dataSet, key_MovementSimilarity);
                if (strict)
                {
                    if (command.desiredFunctionType != e_FunctionType_Movement)
                    {
                        sorter.Sort(dataSet, key_BaseanimSimilarity);
                    }
                }
                Animation bestAnim = anims.GetAnim(dataSet[0]);
                bestQuadrantID = StringUtils.atoi(bestAnim.GetVariable("quadrant_id"));
            }

            // delete all anims that are not in the best quadrant (the first one is always kept)
            int write = 1;
            for (int read = 1; read < dataSet.Count; read++)
            {
                Animation anim = anims.GetAnim(dataSet[read]);
                bool keep;
                if (strict)
                {
                    keep = StringUtils.atoi(anim.GetVariable("quadrant_id")) == bestQuadrantID;
                }
                else
                {
                    int quadrantID = StringUtils.atoi(anim.GetVariable("quadrant_id"));
                    Quadrant bestQuadrant = anims.GetQuadrant(bestQuadrantID);
                    Quadrant quadrant = anims.GetQuadrant(quadrantID);
                    bool predicate = true;
                    if (anim.GetVariable("lastditch") != "true")
                    { // last ditch anims may always change velo
                        if (Math.Abs(GetVelocityID(quadrant.velocity, true) - GetVelocityID(bestQuadrant.velocity, true)) > allowedVelocitySteps) predicate = false;
                    }
                    if (Math.Abs(quadrant.angle - bestQuadrant.angle) > allowedAngle) predicate = false;
                    keep = predicate;
                }
                if (keep) dataSet[write++] = dataSet[read];
            }
            dataSet.RemoveRange(write, dataSet.Count - write);
        }

        /// <summary>ALERT: set sorting predicates before calling this function. strict kinda overrules the allowedstuff (original)</summary>
        protected void _KeepBestBodyDirectionAnims(List<int> dataSet, PlayerCommand command, bool strict = true, float allowedAngle = 0)
        {
            // delete all anims that are not in the best body direction
            sorter.Sort(dataSet, key_BodyDirectionSimilarity);
            if (strict)
            {
                if (command.desiredFunctionType != e_FunctionType_Movement)
                {
                    sorter.Sort(dataSet, key_BaseanimSimilarity);
                }
            }

            Animation bestAnim = anims.GetAnim(dataSet[0]);
            float bestOutgoingBodyAngle = ForceIntoAllowedBodyDirectionAngle(bestAnim.GetOutgoingBodyAngle());
            float bestOutgoingAngle = ForceIntoPreferredDirectionAngle(bestAnim.GetOutgoingAngle());
            float bestLookAngle = bestOutgoingBodyAngle + bestOutgoingAngle;

            int write = 1;
            for (int read = 1; read < dataSet.Count; read++)
            {
                Animation anim = anims.GetAnim(dataSet[read]);
                float animOutgoingBodyAngle = ForceIntoAllowedBodyDirectionAngle(anim.GetOutgoingBodyAngle());
                float animOutgoingAngle = ForceIntoPreferredDirectionAngle(anim.GetOutgoingAngle());
                float animLookAngle = animOutgoingBodyAngle + animOutgoingAngle;

                float adaptedAllowedAngle = 0.06f * pi; // between 0 and 20 deg
                if (!strict)
                {
                    adaptedAllowedAngle = allowedAngle;
                }
                if (Math.Abs(animLookAngle - bestLookAngle) <= adaptedAllowedAngle) dataSet[write++] = dataSet[read];
            }
            dataSet.RemoveRange(write, dataSet.Count - write);
        }

        /// <summary>returns false on no applicable anim found</summary>
        protected virtual bool SelectAnim(PlayerCommand command, e_InterruptAnim localInterruptAnim, bool preferPassAndShot = false)
        {
            if (localInterruptAnim != e_InterruptAnim_ReQueue || currentAnim.frameNum > 12) CalculateFactualSpatialState();

            CrudeSelectionQuery query = new CrudeSelectionQuery();
            query.byFunctionType = true;
            query.functionType = command.desiredFunctionType;
            query.byFoot = false;
            query.foot = (spatialState.foot == e_Foot_Left) ? e_Foot_Right : e_Foot_Left;
            query.byIncomingVelocity = true;
            query.incomingVelocity = spatialState.enumVelocity;
            query.incomingVelocity_Strict = true;
            query.byIncomingBodyDirection = true;
            query.incomingBodyDirection_Strict = true;
            query.incomingBodyDirection = spatialState.relBodyDirectionVec;
            query.incomingVelocity_ForceLinearity = true;
            query.incomingBodyDirection_ForceLinearity = true;
            if (command.desiredFunctionType == e_FunctionType_Trip)
            {
                query.byTripType = true;
                query.tripType = command.tripType;
            }

            query.properties.Set("incoming_special_state", currentAnim.anim.GetVariable("outgoing_special_state"));
            if (match.GetBallRetainer() == player) query.properties.Set("incoming_retain_state", currentAnim.anim.GetVariable("outgoing_retain_state"));
            if (command.useSpecialVar1) query.properties.Set("specialvar1", command.specialVar1);
            if (command.useSpecialVar2) query.properties.Set("specialvar2", command.specialVar2);

            if (currentAnim.anim.GetVariable("outgoing_special_state") != "") query.incomingVelocity = e_Velocity_Idle; // standing up anims always start out idle

            List<int> dataSet = new List<int>();
            anims.CrudeSelection(dataSet, query);

            if (dataSet.Count == 0)
            {
                if (command.desiredFunctionType == e_FunctionType_Movement)
                {
                    dataSet.Add(GetIdleMovementAnimID()); // do with idle anim (should not happen too often)
                }
                else return false;
            }

            float adaptedDesiredVelocityFloat = command.desiredVelocityFloat;

            if (command.useDesiredMovement)
            {
                Vector3 relDesiredDirection = command.desiredDirection.GetRotated2D(-spatialState.angle);
                SetMovementSimilarityPredicate(relDesiredDirection, FloatToEnumVelocity(adaptedDesiredVelocityFloat));
                SetBodyDirectionSimilarityPredicate(command.desiredLookAt);

                if (command.desiredFunctionType == e_FunctionType_Movement)
                {
                    _KeepBestDirectionAnims(dataSet, command);
                    if (command.useDesiredLookAt) _KeepBestBodyDirectionAnims(dataSet, command);
                }
                else
                { // undefined animtype
                    sorter.Sort(dataSet, key_MovementSimilarity);
                }
            }

            int desiredIdleLevel = 1;
            SetNumericVariableSimilarityPredicate("idlelevel", desiredIdleLevel);
            sorter.Sort(dataSet, key_NumericVariable);

            SetFootSimilarityPredicate(spatialState.foot);
            sorter.Sort(dataSet, key_FootSimilarity);

            SetIncomingBodyDirectionSimilarityPredicate(spatialState.relBodyDirectionVec);
            sorter.Sort(dataSet, key_IncomingBodyDirectionSimilarity);

            SetIncomingVelocitySimilarityPredicate(spatialState.enumVelocity);
            sorter.Sort(dataSet, key_IncomingVelocitySimilarity);

            if (command.useDesiredTripDirection)
            {
                Vector3 relDesiredTripDirection = command.desiredTripDirection.GetRotated2D(-spatialState.angle);
                SetTripDirectionSimilarityPredicate(relDesiredTripDirection);
                sorter.Sort(dataSet, key_TripDirectionSimilarity);
            }

            if (command.desiredFunctionType != e_FunctionType_Movement)
            {
                sorter.Sort(dataSet, key_BaseanimSimilarity);
            }

            int selectedAnimID = -1;
            List<Vector3> positions_tmp = new List<Vector3>();
            int touchFrame_tmp = -1;
            float radiusOffset_tmp = 0.0f;
            Vector3 touchPos_tmp = new Vector3(0);
            Vector3 fullActionSmuggle_tmp = new Vector3(0);
            Vector3 actionSmuggle_tmp = new Vector3(0);
            float rotationSmuggle_tmp = 0;

            if (dataSet.Count == 0)
            {
                return false;
            }

            if (command.desiredFunctionType == e_FunctionType_Movement ||
                command.desiredFunctionType == e_FunctionType_Trip ||
                command.desiredFunctionType == e_FunctionType_Special)
            {
                selectedAnimID = dataSet[0];
                Animation nextAnim = anims.GetAnim(selectedAnimID);
                Vector3 desiredMovement = command.desiredDirection * command.desiredVelocityFloat;
                Vector3 desiredBodyDirectionRel = new Vector3(0, -1, 0);
                if (command.useDesiredLookAt) desiredBodyDirectionRel = ((command.desiredLookAt - spatialState.position).Get2D().GetRotated2D(-spatialState.angle) - nextAnim.GetTranslation()).GetNormalized(new Vector3(0, -1, 0));
                CalculatePhysicsVector(nextAnim, command.useDesiredMovement, desiredMovement, command.useDesiredLookAt, desiredBodyDirectionRel, positions_tmp, out rotationSmuggle_tmp);
            }

            if (localInterruptAnim == e_InterruptAnim_ReQueue && selectedAnimID != -1 && currentAnim.positions.Count > 1 && positions_tmp.Count > 1)
            {
                // don't requeue to same quadrant
                if (currentAnim.functionType == command.desiredFunctionType &&
                    ((FloatToEnumVelocity(currentAnim.anim.GetOutgoingVelocity()) != e_Velocity_Idle &&
                      currentAnim.anim.GetVariable("quadrant_id") == anims.GetAnim(selectedAnimID).GetVariable("quadrant_id"))
                      ||
                     (FloatToEnumVelocity(currentAnim.anim.GetOutgoingVelocity()) == e_Velocity_Idle &&
                      Math.Abs((ForceIntoPreferredDirectionAngle(currentAnim.anim.GetOutgoingAngle()) - ForceIntoPreferredDirectionAngle(anims.GetAnim(selectedAnimID).GetOutgoingAngle()))) < 0.20f * pi))
                   )
                {
                    selectedAnimID = -1;
                }
            }

            if (selectedAnimID != -1)
            {
                previousAnim.CopyFrom(currentAnim);

                currentAnim.anim = anims.GetAnim(selectedAnimID);
                currentAnim.id = selectedAnimID;
                currentAnim.functionType = command.desiredFunctionType;
                currentAnim.frameNum = 0;
                currentAnim.touchFrame = touchFrame_tmp;
                currentAnim.originatingInterrupt = localInterruptAnim;
                currentAnim.radiusOffset = radiusOffset_tmp;
                currentAnim.touchPos = touchPos_tmp;
                currentAnim.rotationSmuggle.begin = clamp(ModulateIntoRange(-pi, pi, spatialState.relBodyAngleNonquantized - currentAnim.anim.GetIncomingBodyAngle()) * bodyRotationSmoothingFactor, -bodyRotationSmoothingMaxAngle, bodyRotationSmoothingMaxAngle);
                currentAnim.rotationSmuggle.end = rotationSmuggle_tmp;
                currentAnim.rotationSmuggleOffset = 0;
                currentAnim.fullActionSmuggle = fullActionSmuggle_tmp;
                currentAnim.actionSmuggle = actionSmuggle_tmp;
                currentAnim.actionSmuggleOffset = new Vector3(0);
                currentAnim.actionSmuggleSustain = new Vector3(0);
                currentAnim.actionSmuggleSustainOffset = new Vector3(0);
                currentAnim.movementSmuggle = new Vector3(0);
                currentAnim.movementSmuggleOffset = new Vector3(0);
                currentAnim.incomingMovement = spatialState.movement;
                currentAnim.outgoingMovement = CalculateOutgoingMovement(positions_tmp);
                currentAnim.positions.Clear();
                currentAnim.positions.AddRange(positions_tmp);
                currentAnim.positionOffset = new Vector3(0.0f);
                currentAnim.originatingCommand = command.Clone();

                return true;
            }

            return false;
        }

        // ------------------------------------------------------------------------------------------- spatial state

        protected void CalculatePredictedSituation(out Vector3 predictedPos, out float predictedAngle)
        {
            if (currentAnim.positions.Count > currentAnim.frameNum)
            {
                predictedPos = spatialState.position + currentAnim.positions[currentAnim.anim.GetEffectiveFrameCount()] + currentAnim.actionSmuggle + currentAnim.actionSmuggleSustain + currentAnim.movementSmuggle;
            }
            else
            {
                predictedPos = spatialState.position + currentAnim.anim.GetTranslation().Get2D().GetRotated2D(spatialState.angle) + currentAnim.actionSmuggle + currentAnim.actionSmuggleSustain + currentAnim.movementSmuggle;
            }

            predictedAngle = spatialState.angle + currentAnim.anim.GetOutgoingAngle() + currentAnim.rotationSmuggle.end;
            predictedAngle = ModulateIntoRange(-pi, pi, predictedAngle);
        }

        protected Vector3 CalculateOutgoingMovement(List<Vector3> positions)
        {
            if (positions.Count < 2) return new Vector3(0);
            return (positions[positions.Count - 1] - positions[positions.Count - 2]) * 100.0f;
        }

        /// <summary>realtime properties, based on 'physics'</summary>
        protected void CalculateSpatialState()
        {
            Vector3 position;
            if (currentAnim.positions.Count > currentAnim.frameNum)
            {
                position = startPos + currentAnim.positions[currentAnim.frameNum] + currentAnim.actionSmuggleOffset + currentAnim.actionSmuggleSustainOffset + currentAnim.movementSmuggleOffset;
            }
            else
            {
                currentAnim.anim.GetKeyFrame("player", currentAnim.frameNum, out Quaternion orientation, out position);
                position.z = 0.0f;
                position = startPos + position.GetRotated2D(startAngle) + currentAnim.actionSmuggleOffset + currentAnim.actionSmuggleSustainOffset + currentAnim.movementSmuggleOffset;
            }

            if (currentAnim.frameNum > 12)
            {
                spatialState.foot = currentAnim.anim.GetOutgoingFoot();
            }

            spatialState.actualMovement = (position - previousPosition2D) * 100.0f;

            float positionOffsetMovementIgnoreFactor = 0.5f;
            spatialState.physicsMovement = spatialState.actualMovement - (spatialState.actionSmuggleMovement) - (spatialState.movementSmuggleMovement) - (spatialState.positionOffsetMovement * positionOffsetMovementIgnoreFactor);

            spatialState.animMovement = spatialState.physicsMovement;
            if (currentAnim.positions.Count > 0)
            {
                List<Vector3> origPositionCache = match.GetAnimPositionCache(currentAnim.anim);
                spatialState.animMovement = CalculateMovementAtFrame(origPositionCache, (uint)currentAnim.frameNum, 1).GetRotated2D(startAngle);
            }

            spatialState.movement = spatialState.physicsMovement; // PICK DEFAULT

            currentAnim.anim.GetKeyFrame("body", currentAnim.frameNum, out Quaternion bodyOrientation, out Vector3 bodyPosition);
            bodyOrientation.GetAngles(out float x, out float y, out float z);
            Vector3 bodyDirectionVec = new Vector3(0, -1, 0).GetRotated2D(z + startAngle + currentAnim.rotationSmuggleOffset);

            spatialState.floatVelocity = spatialState.movement.GetLength();
            spatialState.enumVelocity = FloatToEnumVelocity(spatialState.floatVelocity);

            if (spatialState.enumVelocity != e_Velocity_Idle)
            {
                spatialState.directionVec = spatialState.movement.GetNormalized();
            }
            else
            {
                spatialState.directionVec = bodyDirectionVec;
            }

            spatialState.position = position;
            spatialState.angle = ModulateIntoRange(-pi, pi, FixAngle(spatialState.directionVec.GetAngle2D()));

            if (spatialState.enumVelocity != e_Velocity_Idle)
            {
                Vector3 adaptedBodyDirectionVec = bodyDirectionVec.GetRotated2D(-spatialState.angle);
                bool preferCorrectVeloOverCorrectAngle = true; // todo: for false, should also alter .movement, right? (original)
                float bodyAngleRel = adaptedBodyDirectionVec.GetAngle2D(new Vector3(0, -1, 0));
                if (spatialState.enumVelocity == e_Velocity_Sprint && Math.Abs(bodyAngleRel) >= 0.125f * pi)
                {
                    if (preferCorrectVeloOverCorrectAngle)
                    {
                        adaptedBodyDirectionVec = new Vector3(0, -1, 0).GetRotated2D(0.12f * pi * signSide(bodyAngleRel));
                    }
                    else
                    {
                        spatialState.floatVelocity = walkSprintSwitch - 0.1f;
                        spatialState.enumVelocity = FloatToEnumVelocity(spatialState.floatVelocity);
                    }
                }
                else if (spatialState.enumVelocity == e_Velocity_Walk && Math.Abs(bodyAngleRel) >= 0.5f * pi)
                {
                    if (preferCorrectVeloOverCorrectAngle)
                    {
                        adaptedBodyDirectionVec = new Vector3(0, -1, 0).GetRotated2D(0.495f * pi * signSide(bodyAngleRel));
                    }
                    else
                    {
                        spatialState.floatVelocity = dribbleWalkSwitch - 0.1f;
                        spatialState.enumVelocity = FloatToEnumVelocity(spatialState.floatVelocity);
                    }
                }
                spatialState.relBodyDirectionVecNonquantized = adaptedBodyDirectionVec;
                spatialState.relBodyDirectionVec = ForceIntoAllowedBodyDirectionVec(adaptedBodyDirectionVec);
            }
            else
            {
                spatialState.relBodyDirectionVecNonquantized = new Vector3(0, -1, 0);
                spatialState.relBodyDirectionVec = new Vector3(0, -1, 0);
            }

            spatialState.relBodyAngle = spatialState.relBodyDirectionVec.GetAngle2D(new Vector3(0, -1, 0));
            spatialState.relBodyAngleNonquantized = spatialState.relBodyDirectionVecNonquantized.GetAngle2D(new Vector3(0, -1, 0));
            spatialState.bodyDirectionVec = spatialState.relBodyDirectionVec.GetRotated2D(spatialState.angle); // rotate back, we now have it forced into allowed angle
            spatialState.bodyAngle = spatialState.bodyDirectionVec.GetAngle2D(new Vector3(0, -1, 0));

            previousPosition2D = position;
        }

        /// <summary>realtime properties, based on anim. usable at last frame of anim. more riggid than CalculateSpatialState (original)</summary>
        protected void CalculateFactualSpatialState()
        {
            spatialState.foot = currentAnim.anim.GetOutgoingFoot();

            if (currentAnim.anim.GetVariable("outgoing_special_state") != "")
            {
                spatialState.floatVelocity = 0;
                spatialState.enumVelocity = e_Velocity_Idle;
                spatialState.movement = new Vector3(0);
            }
        }

        // ------------------------------------------------------------------------------------------- commands

        protected void AddTripCommandToQueue(PlayerCommandQueue commandQueue, Vector3 tripVector, int tripType)
        {
            // (original: uses the member tripDirection, not the tripVector argument)
            if (tripType == 1)
            {
                commandQueue.Add(GetTripCommand(tripDirection, tripType));
            }
            else
            {
                int otherTripType = 3;
                if (tripType == 3) otherTripType = 2;
                commandQueue.Add(GetTripCommand(tripDirection, tripType));
                commandQueue.Add(GetTripCommand(tripDirection, otherTripType));
                commandQueue.Add(GetTripCommand(tripDirection, 1));
            }
        }

        protected PlayerCommand GetTripCommand(Vector3 tripVector, int tripType)
        {
            PlayerCommand command = new PlayerCommand();
            command.desiredFunctionType = e_FunctionType_Trip;
            command.useDesiredMovement = false;
            command.useDesiredTripDirection = true;
            command.desiredTripDirection = tripVector;
            command.desiredVelocityFloat = spatialState.floatVelocity;
            command.useTripType = true;
            command.tripType = tripType;
            return command;
        }

        protected PlayerCommand GetBasicMovementCommand(Vector3 desiredDirection, float velocityFloat)
        {
            // (original: ignores the desiredDirection argument)
            PlayerCommand command = new PlayerCommand();
            command.desiredFunctionType = e_FunctionType_Movement;
            command.useDesiredMovement = true;
            command.useDesiredLookAt = true;
            command.desiredDirection = spatialState.directionVec;
            command.desiredVelocityFloat = velocityFloat;
            command.desiredLookAt = spatialState.position + command.desiredDirection * 10.0f;
            return command;
        }

        // ------------------------------------------------------------------------------------------- sort predicates
        // C++: bool CompareX(a, b) { return rating(a) < rating(b); }  ->  here: double KeyX(a) = rating(a)

        protected void SetFootSimilarityPredicate(e_Foot desiredFoot)
        {
            predicate_DesiredFoot = desiredFoot;
        }

        double KeyFootSimilarity(int animIndex)
        {
            int one = 1;
            if (anims.GetAnim(animIndex).GetCurrentFoot() == predicate_DesiredFoot) one = 0;
            if (FloatToEnumVelocity(anims.GetAnim(animIndex).GetIncomingVelocity()) == e_Velocity_Idle) one = 0;
            return one;
        }

        protected void SetIncomingVelocitySimilarityPredicate(e_Velocity velocity)
        {
            predicate_IncomingVelocity = velocity;
        }

        double KeyIncomingVelocitySimilarity(int animIndex)
        {
            int currentVelocityID = GetVelocityID(predicate_IncomingVelocity);
            int anim_incomingVelocityID = GetVelocityID(FloatToEnumVelocity(anims.GetAnim(animIndex).GetIncomingVelocity()));
            float rating = Math.Abs(clamp(anim_incomingVelocityID - currentVelocityID, -3, 3));

            // penalties for going up and down in velocity
            int anim_outgoingVelocityID = GetVelocityID(FloatToEnumVelocity(anims.GetAnim(animIndex).GetOutgoingVelocity()));
            if (anim_incomingVelocityID > Math.Max(currentVelocityID, anim_outgoingVelocityID)) rating += 0.5f;
            if (anim_incomingVelocityID < Math.Min(currentVelocityID, anim_outgoingVelocityID)) rating += 0.5f;
            return rating;
        }

        protected void SetMovementSimilarityPredicate(Vector3 relDesiredDirection, e_Velocity desiredVelocity)
        {
            predicate_RelDesiredDirection = relDesiredDirection;
            predicate_DesiredVelocity = desiredVelocity;
            predicate_CorneringBias = CalculateBiasForFastCornering(new Vector3(0, -1.0f * spatialState.floatVelocity, 0), relDesiredDirection * EnumToFloatVelocity(desiredVelocity), 1.0f, 0.9f); // anim space values!
        }

        protected float GetMovementSimilarity(int animIndex, Vector3 relDesiredDirection, e_Velocity desiredVelocity, float corneringBias)
        {
            Vector3 desiredMovement = relDesiredDirection * EnumToFloatVelocity(desiredVelocity);
            Vector3 outgoingDirection = ForceIntoPreferredDirectionVec(anims.GetAnim(animIndex).GetOutgoingDirection());
            float outgoingVelocity = RangeVelocity(anims.GetAnim(animIndex).GetOutgoingVelocity());
            Vector3 outgoingMovement = outgoingDirection * outgoingVelocity;

            desiredMovement = desiredMovement * (1.0f - corneringBias);

            float value = (desiredMovement - outgoingMovement).GetLength();
            value -= Math.Abs(relDesiredDirection.GetDotProduct(outgoingDirection)) * 4.0f; // prefer straight lines (towards/away from desired outgoing)
            return value;
        }

        double KeyMovementSimilarity(int animIndex)
        {
            return GetMovementSimilarity(animIndex, predicate_RelDesiredDirection, predicate_DesiredVelocity, predicate_CorneringBias);
        }

        double KeyDirectionSimilarity(int animIndex)
        {
            return Math.Abs(predicate_RelDesiredDirection.GetAngle2D(anims.GetAnim(animIndex).GetOutgoingDirection()));
        }

        double KeyOutgoingVelocitySimilarity(int animIndex)
        {
            return Math.Abs(clamp(RangeVelocity(anims.GetAnim(animIndex).GetOutgoingVelocity()) - EnumToFloatVelocity(predicate_DesiredVelocity), -sprintVelocity, sprintVelocity));
        }

        protected void SetIncomingBodyDirectionSimilarityPredicate(Vector3 relIncomingBodyDirection)
        {
            predicate_RelIncomingBodyDirection = relIncomingBodyDirection;
        }

        double KeyIncomingBodyDirectionSimilarity(int animIndex)
        {
            float rating = Math.Abs(ForceIntoAllowedBodyDirectionVec(anims.GetAnim(animIndex).GetIncomingBodyDirection()).GetAngle2D(ForceIntoAllowedBodyDirectionVec(predicate_RelIncomingBodyDirection))) / pi;
            if (FloatToEnumVelocity(anims.GetAnim(animIndex).GetIncomingVelocity()) == e_Velocity_Idle) rating = 0;
            return rating;
        }

        protected void SetBodyDirectionSimilarityPredicate(Vector3 lookAt)
        {
            predicate_LookAt = lookAt;
        }

        double KeyBodyDirectionSimilarity(int animIndex)
        {
            Animation a = anims.GetAnim(animIndex);
            float translationFactor = 1.0f;
            Vector3 relDesiredBodyDirection = ((predicate_LookAt - spatialState.position).GetRotated2D(-spatialState.angle) - a.GetTranslation() * translationFactor).GetNormalized(new Vector3(0, -1, 0));

            float maxAngleSmuggle = 0.1f * pi; // mind you, for anims ending idle, this shouldn't be >= 0.125f * pi (original)
            float outgoingAngle = a.GetOutgoingDirection().GetRotated2D(clamp(predicate_RelDesiredDirection.GetAngle2D(a.GetOutgoingDirection()), -maxAngleSmuggle, maxAngleSmuggle)).GetAngle2D(new Vector3(0, -1, 0));

            Vector3 predictedOutgoingBodyDirection = a.GetOutgoingBodyDirection().GetRotated2D(outgoingAngle);

            float rating = Math.Abs(predictedOutgoingBodyDirection.GetAngle2D(relDesiredBodyDirection));

            // penalty for body directions (as opposed to 'facing forward' anims)
            rating += Math.Abs(a.GetOutgoingBodyAngle()) * 0.05f;
            return rating;
        }

        protected void SetTripDirectionSimilarityPredicate(Vector3 relDesiredTripDirection)
        {
            predicate_RelDesiredTripDirection = relDesiredTripDirection;
        }

        double KeyTripDirectionSimilarity(int animIndex)
        {
            return -StringUtils.GetVectorFromString(anims.GetAnim(animIndex).GetVariable("bumpdirection")).GetDotProduct(predicate_RelDesiredTripDirection);
        }

        protected void SetBallDirectionSimilarityPredicate(Vector3 relDesiredBallDirection)
        {
            predicate_RelDesiredBallDirection = relDesiredBallDirection;
        }

        double KeyBallDirectionSimilarity(int animIndex)
        {
            return -StringUtils.GetVectorFromString(anims.GetAnim(animIndex).GetVariable("balldirection")).Get2D().GetDotProduct(predicate_RelDesiredBallDirection);
        }

        /// <summary>C++: true iff a is a base anim and b is not</summary>
        double KeyBaseanimSimilarity(int animIndex)
        {
            return anims.GetAnim(animIndex).GetVariable("baseanim") == "true" ? 0 : 1;
        }

        /// <summary>C++: true iff a has an outgoing retain state and b has not</summary>
        double KeyCatchOrDeflect(int animIndex)
        {
            return anims.GetAnim(animIndex).GetVariable("outgoing_retain_state") != "" ? 0 : 1;
        }

        protected void SetNumericVariableSimilarityPredicate(string varName, float desiredValue)
        {
            predicate_NumericVariableName = varName;
            predicate_NumericVariableValue = desiredValue;
        }

        double KeyNumericVariable(int animIndex)
        {
            // fabs(atof(...) - float) is evaluated in double in C++
            return Math.Abs(StringUtils.atof(anims.GetAnim(animIndex).GetVariable(predicate_NumericVariableName)) - predicate_NumericVariableValue);
        }

        // ------------------------------------------------------------------------------------------- physics

        /// <summary>
        /// Simulates the animation frame by frame, bending its movement towards the desired movement within the limits
        /// of the player's agility/acceleration (cornering, maximum change, air resistance). Returns the outgoing movement;
        /// positions_ret receives one position (relative to the start) per frame.
        /// </summary>
        protected Vector3 CalculatePhysicsVector(Animation anim, bool useDesiredMovement, Vector3 desiredMovement, bool useDesiredBodyDirection, Vector3 desiredBodyDirectionRel, List<Vector3> positions_ret, out float rotationOffset_ret)
        {
            positions_ret.Clear();

            int animTouchFrame = StringUtils.atoi(anim.GetVariable("touchframe"));
            bool touch = (animTouchFrame > 0);

            float stat_agility = player.GetStat("physical_agility");
            float stat_acceleration = player.GetStat("physical_acceleration");
            float stat_velocity = player.GetStat("physical_velocity");
            float stat_dribble = player.GetStat("technical_dribble");

            float incomingSwitchBias = 0.0f; // anything other than 0.0 may result in unpuristic behavior (original)
            float outgoingSwitchBias = 0.0f;
            string animType = anim.GetAnimType();
            if (animType == "ballcontrol")
            {
                outgoingSwitchBias = 0.0f;
            }
            else if (animType == "trap")
            {
                outgoingSwitchBias = 0.0f;
            }
            else if (animType == "interfere")
            {
                outgoingSwitchBias = 0.0f;
            }
            else if (animType == "deflect")
            {
                outgoingSwitchBias = 1.0f;
            }
            else if (animType == "sliding")
            {
                outgoingSwitchBias = 0.0f;
            }
            else if (animType == "special")
            {
                outgoingSwitchBias = 1.0f;
            }
            else if (animType == "trip")
            {
                outgoingSwitchBias = 0.5f; // direction partly predecided by collision function in match class
            }
            else if (touch)
            {
                outgoingSwitchBias = 1.0f;
            }

            if (anim.GetVariable("incoming_special_state") != "" ||
                anim.GetVariable("outgoing_special_state") != "") outgoingSwitchBias = 1.0f;

            Vector3 animIncomingMovement = new Vector3(0, -1, 0).GetRotated2D(spatialState.angle) * RangeVelocity(anim.GetIncomingVelocity());
            Vector3 adaptedCurrentMovement = animIncomingMovement * incomingSwitchBias + spatialState.movement * (1.0f - incomingSwitchBias);

            Vector3 predictedOutgoingMovement = anim.GetOutgoingMovement().GetRotated2D(spatialState.angle);
            Vector3 velocifiedDesiredMovement = (useDesiredMovement) ? desiredMovement : predictedOutgoingMovement;
            Vector3 adaptedDesiredMovement = predictedOutgoingMovement * outgoingSwitchBias + velocifiedDesiredMovement * (1.0f - outgoingSwitchBias);

            float maxVelocity = player.GetMaxVelocity();
            if (touch) maxVelocity *= 0.92f;

            Vector3 resultingMovement;
            const int timeStep_ms = 10;

            float difficultyFactor = (float)StringUtils.atof(anim.GetVariable("animdifficultyfactor"));
            float difficultyPenaltyFactor = MathF.Pow(clamp((difficultyFactor - 0.0f) * (1.0f - (stat_agility * 0.2f + stat_acceleration * 0.2f)) * 2.0f, 0.0f, 1.0f), 0.7f);

            float powerFactor = 1.0f - clamp(fastpow(player.GetLastTouchBias(1000), 0.8f) * (0.8f - stat_dribble * 0.3f), 0.0f, 0.4f);
            powerFactor *= 1.0f - clamp(decayingPositionOffset.GetLength() * (10.0f - player.GetStat("physical_balance") * 5.0f) - 0.1f, 0.0f, 0.3f);

            Vector3 temporalMovement = adaptedCurrentMovement;

            List<Vector3> origPositionCache = match.GetAnimPositionCache(anim);
            Vector3 currentPosition = new Vector3(0);

            float physicsBias = 1.0f;

            // not in the original: the modern profile gives the human controlled player a freer bend
            GameplayProfile profile = settings.Profile;
            bool modernControl = profile.IsModern && player.GetExternalController() != null;

            float maxAngleMod_underAnimAngle = 0.125f * pi;
            float maxAngleMod_overAnimAngle = 0.125f * pi;
            float maxAngleMod_straightAnimAngle = 0.125f * pi;
            if (modernControl)
            {
                maxAngleMod_underAnimAngle = profile.BendAngle;
                maxAngleMod_overAnimAngle = profile.BendAngle;
                maxAngleMod_straightAnimAngle = profile.BendAngle;
            }
            if (touch)
            {
                float bonus = 1.0f - MathF.Pow(NormalizedClamp((adaptedCurrentMovement + predictedOutgoingMovement).GetLength() * 0.5f, 0, sprintVelocity), 0.8f) * 0.8f;
                bonus *= 0.6f + 0.4f * player.GetStat("technical_ballcontrol"); // todo: shouldn't this be agility? (original)
                if (modernControl)
                {
                    maxAngleMod_underAnimAngle = profile.BendAngleTouchUnder * bonus;
                    maxAngleMod_overAnimAngle = profile.BendAngleTouchOver * bonus;
                    maxAngleMod_straightAnimAngle = profile.BendAngleTouchStraight * bonus;
                }
                else
                {
                    maxAngleMod_underAnimAngle = 0.2f * pi * bonus;
                    maxAngleMod_overAnimAngle = 0;
                    maxAngleMod_straightAnimAngle = 0.1f * pi * bonus;
                }
            }
            if (animType == "sliding")
            {
                maxAngleMod_underAnimAngle = 0.5f * pi;
                maxAngleMod_overAnimAngle = 0.5f * pi;
                maxAngleMod_straightAnimAngle = 0.5f * pi;
            }

            if (animType == "movement") { physicsBias *= 1.0f; }
            if (animType == "ballcontrol") { physicsBias *= 1.0f; }
            if (animType == "trap") { physicsBias *= 1.0f; }
            if (animType == "shortpass") { physicsBias *= 0.0f; }
            if (animType == "highpass") { physicsBias *= 0.0f; }
            if (animType == "shot") { physicsBias *= 0.0f; }
            if (animType == "interfere") { physicsBias *= 0.5f; }
            if (animType == "deflect") { physicsBias *= 0.0f; }
            if (animType == "sliding") { physicsBias *= 1.0f; }
            if (animType == "trip") { if (anim.GetVariable("triptype") == "1") physicsBias *= 0.5f; else physicsBias *= 0.0f; }
            if (animType == "special") { physicsBias *= 0.0f; }
            if (anim.GetVariable("incoming_special_state") != "") { physicsBias *= 0.0f; }

            // the original's compile-time switches
            bool mod_AllowRotation = true;
            bool mod_CorneringBraking = false;
            bool mod_PointinessCurve = true;
            bool mod_MaximumAccelDecel = false;
            bool mod_BrakeOnTouch = false; // may be too pointy for anims near 90 degree (original)
            bool mod_MaxCornering = true;
            bool mod_MaxChange = true;
            bool mod_AirResistance = true;
            bool mod_CheatBodyDirection = false;

            float accelerationMultiplier = 0.5f + _cache_AccelerationFactor;

            float toDesiredAngle_capped = 0;
            if (mod_AllowRotation && physicsBias > 0.0f)
            {
                Vector3 animOutgoingVector = predictedOutgoingMovement.GetNormalized(0);
                if (FloatToEnumVelocity(predictedOutgoingMovement.GetLength()) == e_Velocity_Idle) animOutgoingVector = anim.GetOutgoingDirection().GetRotated2D(spatialState.angle);
                Vector3 desiredVector = adaptedDesiredMovement.GetNormalized(0);
                if (FloatToEnumVelocity(adaptedDesiredMovement.GetLength()) == e_Velocity_Idle) desiredVector = desiredBodyDirectionRel.GetRotated2D(spatialState.angle);
                float toDesiredAngle = desiredVector.GetAngle2D(animOutgoingVector);

                float maxDesiredAngle = modernControl ? profile.BendMaxDesiredAngle : 0.5f * pi;
                if (Math.Abs(toDesiredAngle) <= maxDesiredAngle || animType == "sliding")
                { // if we want > x degrees, just skip it to next anim, it'll only look weird otherwise (original)
                    float animChange = animOutgoingVector.GetAngle2D(spatialState.directionVec);
                    if (Math.Abs(animChange) > 0.06f * pi)
                    {
                        int sign = signSide(animChange);
                        if (signSide(toDesiredAngle) == sign)
                        {
                            toDesiredAngle_capped = clamp(toDesiredAngle, -maxAngleMod_overAnimAngle, maxAngleMod_overAnimAngle);
                        }
                        else
                        {
                            toDesiredAngle_capped = clamp(toDesiredAngle, -maxAngleMod_underAnimAngle, maxAngleMod_underAnimAngle);
                        }
                    }
                    else
                    {
                        toDesiredAngle_capped = clamp(toDesiredAngle, -maxAngleMod_straightAnimAngle, maxAngleMod_straightAnimAngle);
                    }
                }
            }

            float maximumOutgoingVelocity = sprintVelocity;
            if (mod_CorneringBraking)
            {
                float brakeBias = 0.8f;
                brakeBias *= (touch) ? 1.0f : 0.8f;
                brakeBias *= (1.0f - stat_agility * 0.2f);
                Vector3 animOutgoingMovement = anim.GetOutgoingMovement();
                animOutgoingMovement.Rotate2D(toDesiredAngle_capped);
                brakeBias *= MathF.Pow(NormalizedClamp(spatialState.floatVelocity, idleVelocity, sprintVelocity - 0.5f), 0.8f);
                float maxVelo = sprintVelocity * ((1.0f - brakeBias) + ((1.0f - MathF.Pow(Math.Abs(animOutgoingMovement.GetNormalized(0).GetAngle2D(new Vector3(0, -1, 0)) / pi), 0.5f)) * brakeBias));
                maximumOutgoingVelocity = maxVelo;
            }

            for (int time_ms = 0; time_ms < anim.GetFrameCount() * 10; time_ms += timeStep_ms)
            {
                float frameBias = (time_ms + 10) / (float)((anim.GetEffectiveFrameCount() + 1) * 10);

                // ANIM MOVEMENT
                float lagExp = 1.0f;
                if (mod_PointinessCurve && physicsBias > 0.0f && (animType == "ballcontrol" || animType == "movement"))
                {
                    lagExp = 1.4f - _cache_AgilityFactor * 0.8f;
                    lagExp *= 1.2f - stat_agility * 0.4f;
                    if (touch)
                    {
                        lagExp += -0.1f + clamp(difficultyFactor * 0.4f, 0.0f, 0.5f);
                    }
                    else
                    {
                        lagExp += -0.2f + clamp(difficultyFactor * 0.2f, 0.0f, 0.2f);
                    }
                    lagExp = clamp(lagExp, 0.25f, 4.0f);
                    if (touch && time_ms < animTouchFrame * 10) lagExp = Math.Max(lagExp, 0.7f); // else, we could 'miss' the ball because we're already turned around too much
                    lagExp = lagExp * physicsBias + 1.0f * (1.0f - physicsBias);
                }
                float adaptedFrameBias = MathF.Pow(frameBias, lagExp);
                Vector3 animMovement = CalculateMovementAtFrame(origPositionCache, (uint)(anim.GetEffectiveFrameCount() * adaptedFrameBias), 1).GetRotated2D(spatialState.angle);
                float animVelo = animMovement.GetLength();

                // DESIRED MOVEMENT
                Vector3 adaptedAnimMovement = animMovement;
                float adaptedAnimVelo = animVelo;

                if (animVelo > walkSprintSwitch && (animType == "movement" || animType == "ballcontrol" || animType == "trap"))
                {
                    if (maxVelocity > animVelo)
                    { // only speed up, don't slow down. may be faster parts (jumps and such) within anim, allow this
                        adaptedAnimVelo = StretchSprintTo(animVelo, animSprintVelocity, maxVelocity);
                        adaptedAnimMovement = adaptedAnimMovement.GetNormalized(0) * adaptedAnimVelo;
                    }
                }

                float maxSlower = 1.6f; // rationale: don't want to end up below dribbleVelocity - idleDribbleSwitch (= change velocity)
                if (touch) maxSlower = 1.2f;
                float maxFaster = 0.0f;
                if (touch) maxFaster = 0.0f;
                if (temporalMovement.GetLength() > adaptedAnimVelo) maxFaster = Math.Min(0.0f + 1.0f * (1.0f - frameBias), Math.Max(maxFaster, temporalMovement.GetLength() - adaptedAnimVelo)); // ..already going faster.. well okay, allow this
                if (maxFaster > 0) maxFaster *= Math.Max(0.0f, adaptedAnimMovement.GetNormalizedMax(1.0f).GetDotProduct(adaptedDesiredMovement.GetNormalized(0))); // only go faster if it's in the right direction
                if (animType == "sliding") maxFaster = 100;
                float desiredVelocity = adaptedDesiredMovement.GetLength();
                adaptedAnimVelo = clamp(desiredVelocity, adaptedAnimVelo - maxSlower, adaptedAnimVelo + maxFaster);
                adaptedAnimMovement = adaptedAnimMovement.GetNormalized(0) * adaptedAnimVelo;

                if (mod_CorneringBraking)
                {
                    float frameBiasedMaximumOutgoingVelocity = sprintVelocity * (1.0f - frameBias) + maximumOutgoingVelocity * frameBias;
                    if (adaptedAnimVelo > frameBiasedMaximumOutgoingVelocity)
                    {
                        adaptedAnimVelo = frameBiasedMaximumOutgoingVelocity;
                        adaptedAnimMovement = adaptedAnimMovement.GetNormalized(0) * adaptedAnimVelo;
                    }
                }

                if (mod_MaximumAccelDecel)
                {
                    float maxAccelMPS = 20.0f;
                    float maxDecelMPS = 20.0f;
                    float currentVelo = temporalMovement.GetLength();
                    float veloChangeMPS = (adaptedAnimVelo - currentVelo) / ((float)timeStep_ms * 0.001f);
                    if (veloChangeMPS < -maxDecelMPS || veloChangeMPS > maxAccelMPS)
                    {
                        adaptedAnimVelo = currentVelo + clamp(veloChangeMPS, -maxDecelMPS, maxAccelMPS) * ((float)timeStep_ms * 0.001f);
                        adaptedAnimMovement = adaptedAnimMovement.GetNormalized(0) * adaptedAnimVelo;
                    }
                }

                Vector3 resultingPhysicsMovement = adaptedAnimMovement;
                float bendBias = modernControl ? MathF.Pow(frameBias, profile.BendRampExponent) : frameBias;
                resultingPhysicsMovement = resultingPhysicsMovement.GetRotated2D(toDesiredAngle_capped * bendBias);
                resultingPhysicsMovement = resultingPhysicsMovement * physicsBias + animMovement * (1.0f - physicsBias);

                // PHYSICS
                Vector3 toDesired = (resultingPhysicsMovement - temporalMovement);

                float penaltyBreakFactor = 0.0f;
                if (mod_BrakeOnTouch)
                {
                    int numBrakeFrames = 15;
                    if (touch && time_ms >= animTouchFrame * 10 && time_ms < (animTouchFrame + numBrakeFrames) * 10)
                    {
                        int brakeFramesInto = (time_ms - (animTouchFrame * 10)) / 10;
                        float brakeFrameFactor = MathF.Pow(1.0f - (brakeFramesInto / (float)numBrakeFrames), 0.5f);
                        float touchBrakeFactor = 0.3f;
                        float touchDifficultyFactor = clamp((difficultyFactor + 0.7f) * (1.0f - stat_dribble * 0.4f), 0.0f, 1.0f);
                        touchDifficultyFactor *= 1.0f - MathF.Pow(Math.Abs(anim.GetOutgoingAngle()) / pi, 0.75f); // don't help with braking (when going nearer 180 deg)
                        float veloFactor = NormalizedClamp(temporalMovement.GetLength(), walkVelocity, sprintVelocity);
                        penaltyBreakFactor = touchDifficultyFactor * veloFactor * brakeFrameFactor * touchBrakeFactor;
                    }
                }

                if (mod_MaxCornering)
                {
                    Vector3 predictedMovement = temporalMovement + toDesired;
                    float startVelo = idleDribbleSwitch;
                    if (temporalMovement.GetLength() > startVelo && predictedMovement.GetLength() > startVelo)
                    {
                        float angle = predictedMovement.GetNormalized().GetAngle2D(temporalMovement.GetNormalized());
                        float maxAngleFactor = 1.0f * (timeStep_ms / 1000.0f);
                        maxAngleFactor *= (0.7f + 0.3f * stat_agility);
                        if (!touch) maxAngleFactor *= 1.5f;
                        float maxAngle = maxAngleFactor * pi;
                        float veloFactor = MathF.Pow(NormalizedClamp(temporalMovement.GetLength(), 0, sprintVelocity), 1.0f);
                        maxAngle /= (veloFactor + 0.01f);
                        if (Math.Abs(angle) > maxAngle)
                        {
                            int mode = 1; // 0: restrict max angle, 1: restrict velocity
                            if (mode == 0)
                            {
                                Vector3 restrictedPredictedMovement = predictedMovement.GetRotated2D((Math.Abs(angle) - maxAngle) * -signSide(angle));
                                Vector3 newToDesired = restrictedPredictedMovement - temporalMovement;
                                toDesired = newToDesired;
                            }
                            else if (mode == 1)
                            {
                                float overAngle = Math.Abs(angle) - maxAngle; // > 0
                                toDesired += -temporalMovement * clamp(overAngle / pi * 3.0f, 0.0f, 1.0f);
                            }
                        }
                    }
                }

                if (mod_MaxChange)
                {
                    float maxChange = 0.03f;
                    if (animType == "trip") maxChange *= 0.7f;
                    if (animType == "sliding") maxChange = 0.1f;
                    float veloFactor = MathF.Pow(NormalizedClamp(temporalMovement.GetLength(), 0, sprintVelocity), 1.5f);
                    float firstStepFactor = veloFactor;
                    if (animType == "movement") firstStepFactor *= 0.4f;
                    maxChange *= (1.0f - firstStepFactor) + firstStepFactor * curve(NormalizedClamp(time_ms, 0.0f, 160.0f), 1.0f);
                    maxChange *= 1.2f - veloFactor * 0.4f;
                    maxChange *= 0.75f + _cache_AgilityFactor * 0.5f;
                    maxChange *= powerFactor;
                    float desiredLength = toDesired.GetLength();
                    float maxAddition = maxChange * timeStep_ms;
                    toDesired.NormalizeMax(Math.Min(desiredLength, maxAddition));
                }

                if (mod_AirResistance && animType != "sliding" && animType != "deflect")
                {
                    float veloExp = 1.8f;
                    float accelPower = 11.0f * accelerationMultiplier;
                    if (profile.UseBodyMass) accelPower *= GameplayProfile.AccelerationMassFactor(GameplayProfile.MassFromHeight(player.GetPlayerHeight()));
                    float falloffStartVelo = idleDribbleSwitch;
                    if ((temporalMovement + toDesired).GetLength() > falloffStartVelo)
                    {
                        accelPower *= 1.0f - difficultyPenaltyFactor * 0.4f;
                        float veloAirResistanceFactor = clamp(MathF.Pow(clamp((temporalMovement.GetLength() - falloffStartVelo) / (player.GetMaxVelocity() - falloffStartVelo), 0.0f, 1.0f), veloExp), 0.0f, 1.0f);
                        Vector3 forwardVector = new Vector3(0);
                        if ((temporalMovement + toDesired).GetLength() > temporalMovement.GetLength())
                        { // outside the 'velocity circle'
                            Vector3 destination = temporalMovement + toDesired;
                            float velo = temporalMovement.GetLength();
                            float accel = destination.GetLength() - velo;
                            forwardVector = destination.GetNormalized(0) * accel;
                        }
                        float accelerationAddition = forwardVector.GetLength();
                        float maxAccelerationMPS = accelPower * (1.0f - veloAirResistanceFactor) * (stat_acceleration * 0.3f + 0.7f);
                        float maxAccelerationAddition = maxAccelerationMPS * (timeStep_ms / 1000.0f);
                        if (accelerationAddition > maxAccelerationAddition)
                        {
                            float remainingFactor = maxAccelerationAddition / accelerationAddition;
                            toDesired = toDesired - forwardVector * (1.0f - remainingFactor);
                        }
                    }
                }

                Vector3 tmpTemporalMovement = temporalMovement + toDesired;

                // hard quantize the last frames, so the next anim selection sees the anim's outgoing velocity class
                if (time_ms >= (anim.GetFrameCount() - 2) * 10)
                {
                    bool hardQuantize = true;
                    if (!hardQuantize && anim.GetVariable("outgoing_special_state") != "") hardQuantize = true;
                    if (!hardQuantize)
                    {
                        if (FloatToEnumVelocity(anim.GetOutgoingVelocity()) == e_Velocity_Idle && FloatToEnumVelocity(tmpTemporalMovement.GetLength()) != e_Velocity_Idle) tmpTemporalMovement.NormalizeTo(idleDribbleSwitch - 0.01f);
                        else if (FloatToEnumVelocity(anim.GetOutgoingVelocity()) != e_Velocity_Idle && FloatToEnumVelocity(tmpTemporalMovement.GetLength()) == e_Velocity_Idle) tmpTemporalMovement = anim.GetOutgoingMovement().GetRotated2D(spatialState.angle).GetNormalizedTo(idleDribbleSwitch + 0.01f);
                    }
                    else
                    {
                        if (FloatToEnumVelocity(anim.GetOutgoingVelocity()) == e_Velocity_Idle && FloatToEnumVelocity(tmpTemporalMovement.GetLength()) != e_Velocity_Idle) tmpTemporalMovement = new Vector3(0);
                        else if (FloatToEnumVelocity(anim.GetOutgoingVelocity()) != e_Velocity_Idle && FloatToEnumVelocity(tmpTemporalMovement.GetLength()) == e_Velocity_Idle) tmpTemporalMovement = anim.GetOutgoingMovement().GetRotated2D(spatialState.angle).GetNormalizedTo(dribbleVelocity);
                    }
                }

                temporalMovement = tmpTemporalMovement;

                if (time_ms >= (anim.GetFrameCount() - 2) * 10) penaltyBreakFactor = 0.0f;
                currentPosition += temporalMovement * (1.0f - penaltyBreakFactor) * (timeStep_ms / 1000.0f);

                if (time_ms % 10 == 0)
                {
                    positions_ret.Add(currentPosition);
                }
            }

            resultingMovement = temporalMovement;

            if (FloatToEnumVelocity(anim.GetOutgoingVelocity()) != e_Velocity_Idle && FloatToEnumVelocity(resultingMovement.GetLength()) != e_Velocity_Idle)
            {
                rotationOffset_ret = resultingMovement.GetRotated2D(-spatialState.angle).GetAngle2D(anim.GetOutgoingMovement());
            }
            else
            {
                rotationOffset_ret = toDesiredAngle_capped * physicsBias;
            }

            if (mod_CheatBodyDirection && useDesiredBodyDirection && animType == "movement")
            {
                float angleFactor = 0.5f;
                float maxAngle = 0.25f * pi;
                float predictedAngleRel = anim.GetOutgoingAngle() + anim.GetOutgoingBodyAngle() + rotationOffset_ret;
                float desiredRotationOffset = desiredBodyDirectionRel.GetRotated2D(-predictedAngleRel).GetAngle2D(new Vector3(0, -1, 0));
                if (Math.Abs(desiredRotationOffset) < 0.5f * pi)
                { // else: too much
                    float outgoingVelocityFactorInv = 1.0f - NormalizedClamp(resultingMovement.GetLength(), idleDribbleSwitch, sprintVelocity - 1.0f) * 1.0f;
                    float animLengthFactor = NormalizedClamp(anim.GetFrameCount(), 0, 25);
                    float maximizedRotationOffset = clamp(desiredRotationOffset, outgoingVelocityFactorInv * animLengthFactor * angleFactor * -maxAngle,
                                                                                outgoingVelocityFactorInv * animLengthFactor * angleFactor * maxAngle);
                    rotationOffset_ret += maximizedRotationOffset;
                }
            }

            return resultingMovement;
        }

        protected Vector3 ForceIntoAllowedBodyDirectionVec(Vector3 src)
        {
            float bestDot = -1.0f;
            int bestIndex = 0;
            for (int i = 0; i < allowedBodyDirVecs.Count; i++)
            {
                float nDotL = allowedBodyDirVecs[i].GetDotProduct(src);
                if (nDotL > bestDot)
                {
                    bestDot = nDotL;
                    bestIndex = i;
                }
            }
            return allowedBodyDirVecs[bestIndex];
        }

        /// <summary>for making small differences irrelevant while sorting</summary>
        protected float ForceIntoAllowedBodyDirectionAngle(float angle)
        {
            float bestAngleDiff = 10000.0f;
            int bestIndex = 0;
            for (int i = 0; i < allowedBodyDirAngles.Count; i++)
            {
                float diff = Math.Abs(allowedBodyDirAngles[i] - angle);
                if (diff < bestAngleDiff)
                {
                    bestAngleDiff = diff;
                    bestIndex = i;
                }
            }
            return allowedBodyDirAngles[bestIndex];
        }

        protected Vector3 ForceIntoPreferredDirectionVec(Vector3 src)
        {
            float bestDot = -1.0f;
            int bestIndex = 0;
            for (int i = 0; i < preferredDirectionVecs.Count; i++)
            {
                float nDotL = preferredDirectionVecs[i].GetDotProduct(src);
                if (nDotL > bestDot)
                {
                    bestDot = nDotL;
                    bestIndex = i;
                }
            }
            return preferredDirectionVecs[bestIndex];
        }

        protected float ForceIntoPreferredDirectionAngle(float angle)
        {
            float bestAngleDiff = 10000.0f;
            int bestIndex = 0;
            for (int i = 0; i < preferredDirectionAngles.Count; i++)
            {
                float diff = Math.Abs(preferredDirectionAngles[i] - angle);
                if (diff < bestAngleDiff)
                {
                    bestAngleDiff = diff;
                    bestIndex = i;
                }
            }
            return preferredDirectionAngles[bestIndex];
        }
    }
}
