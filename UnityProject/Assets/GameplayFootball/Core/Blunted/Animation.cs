// Port of blunted2/src/utils/animation.{hpp,cpp} - the .anim format and all derived quantities that
// animation selection depends on (incoming/outgoing velocity, angles, body directions, feet...).
// Original: written by bastiaan konings schuiling 2008 - 2014, public domain.
//
// Animation::Apply (pose evaluation on the skeleton) is ported with the skeleton (phase 3).
//
// File format (100 frames per second, one frame per 10 ms simulation step):
//   player,<frame>,<x>,<y>,<z>,...                 root position keys (line 0, positions only)
//   <node>,<frame>,<qx>,<qy>,<qz>,<qw>,...         joint rotation keys (other lines)
//   extension,football,<frame>,<x>,<y>,<z>,...     ball touch frames + ball position (see FootballAnimationExtension)
//   <tag>value</tag>...                            variables (type, balldirection, steps, ...)

using System;
using System.Collections.Generic;
using GameplayFootball.Utils;
using static GameplayFootball.Blunted.BluntMath;

namespace GameplayFootball.Blunted
{
    public struct KeyFrame
    {
        public Quaternion orientation;
        public Vector3 position;
    }

    struct WeighedKey
    {
        public KeyFrame keyFrame;
        public float influence; // [0..1]
        public int frame;
    }

    public sealed class NodeAnimation
    {
        public string nodeName;
        public SortedIntMap<KeyFrame> animation = new SortedIntMap<KeyFrame>(); // frame, angles

        public NodeAnimation Clone()
        {
            return new NodeAnimation { nodeName = nodeName, animation = animation.Clone() };
        }
    }

    public enum e_Foot
    {
        e_Foot_Left,
        e_Foot_Right
    }

    /// <summary>C++ BiasedOffset (a value type: Apply writes the modified entry back into the dictionary, as C++ does through the map iterator).</summary>
    public struct BiasedOffset
    {
        public float bias; // 0 .. 1
        public Quaternion orientation;
        public bool isRelative;

        public static BiasedOffset Default => new BiasedOffset { bias = 0.0f, orientation = Quaternion.Identity, isRelative = false };
    }

    public struct MovementHistoryEntry
    {
        public string nodeName;
        public Vector3 position;
        public Quaternion orientation;
        public int timeDiff_ms;
    }

    /// <summary>
    /// usage rules (original): the first node inserted (by using SetKeyFrame) should be the root node of
    /// the animated object.
    /// </summary>
    public sealed class Animation
    {
        List<NodeAnimation> nodeAnimations = new List<NodeAnimation>();
        int frameCount;
        string name = "";
        readonly SortedDictionary<string, AnimationExtension> extensions = new SortedDictionary<string, AnimationExtension>(System.StringComparer.Ordinal);
        XMLTree customData;
        readonly SortedDictionary<string, string> variableCache = new SortedDictionary<string, string>(System.StringComparer.Ordinal);

        // this hack only applies to humanoids
        // it's which foot is moving first in this anim
        e_Foot currentFoot;

        bool cache_translation_dirty;
        Vector3 cache_translation;
        bool cache_incomingMovement_dirty;
        Vector3 cache_incomingMovement;
        bool cache_incomingVelocity_dirty;
        float cache_incomingVelocity;
        bool cache_outgoingDirection_dirty;
        Vector3 cache_outgoingDirection;
        bool cache_outgoingMovement_dirty;
        Vector3 cache_outgoingMovement;
        bool cache_rangedOutgoingMovement_dirty;
        Vector3 cache_rangedOutgoingMovement;
        bool cache_outgoingVelocity_dirty;
        float cache_outgoingVelocity;
        bool cache_angle_dirty;
        float cache_angle;
        bool cache_incomingBodyAngle_dirty;
        float cache_incomingBodyAngle;
        bool cache_outgoingBodyAngle_dirty;
        float cache_outgoingBodyAngle;
        bool cache_incomingBodyDirection_dirty;
        Vector3 cache_incomingBodyDirection;
        bool cache_outgoingBodyDirection_dirty;
        Vector3 cache_outgoingBodyDirection;
        string cache_AnimType = "";

        static float FixAngle(float angle, bool modulateIntoRange = true)
        {
            float newAngle = angle;
            newAngle = (float)(newAngle + 0.5 * pi); // C++: radian += double
            if (modulateIntoRange) newAngle = ModulateIntoRange(-pi, pi, newAngle);
            return newAngle;
        }

        public Animation()
        {
            frameCount = 0;
            currentFoot = e_Foot.e_Foot_Right;
            DirtyCache();
        }

        /// <summary>
        /// Copy constructor. "attention! this does not deep copy extensions!" (original): the copy shares
        /// the extension OBJECTS with the source.
        /// </summary>
        public Animation(Animation src)
        {
            for (int i = 0; i < src.nodeAnimations.Count; i++)
            {
                nodeAnimations.Add(src.nodeAnimations[i].Clone());
            }
            frameCount = src.frameCount;
            name = src.name;
            foreach (var kv in src.extensions) extensions.Add(kv.Key, kv.Value);
            customData = src.customData != null ? src.customData.Clone() : null;
            foreach (var kv in src.variableCache) variableCache.Add(kv.Key, kv.Value);
            currentFoot = src.currentFoot;

            cache_translation_dirty = src.cache_translation_dirty;
            cache_translation = src.cache_translation;
            cache_incomingMovement_dirty = src.cache_incomingMovement_dirty;
            cache_incomingMovement = src.cache_incomingMovement;
            cache_incomingVelocity_dirty = src.cache_incomingVelocity_dirty;
            cache_incomingVelocity = src.cache_incomingVelocity;
            cache_outgoingDirection_dirty = src.cache_outgoingDirection_dirty;
            cache_outgoingDirection = src.cache_outgoingDirection;
            cache_outgoingMovement_dirty = src.cache_outgoingMovement_dirty;
            cache_outgoingMovement = src.cache_outgoingMovement;
            cache_rangedOutgoingMovement_dirty = src.cache_rangedOutgoingMovement_dirty;
            cache_rangedOutgoingMovement = src.cache_rangedOutgoingMovement;
            cache_outgoingVelocity_dirty = src.cache_outgoingVelocity_dirty;
            cache_outgoingVelocity = src.cache_outgoingVelocity;
            cache_angle_dirty = src.cache_angle_dirty;
            cache_angle = src.cache_angle;
            cache_incomingBodyAngle_dirty = src.cache_incomingBodyAngle_dirty;
            cache_incomingBodyAngle = src.cache_incomingBodyAngle;
            cache_outgoingBodyAngle_dirty = src.cache_outgoingBodyAngle_dirty;
            cache_outgoingBodyAngle = src.cache_outgoingBodyAngle;
            cache_incomingBodyDirection_dirty = src.cache_incomingBodyDirection_dirty;
            cache_incomingBodyDirection = src.cache_incomingBodyDirection;
            cache_outgoingBodyDirection_dirty = src.cache_outgoingBodyDirection_dirty;
            cache_outgoingBodyDirection = src.cache_outgoingBodyDirection;
            cache_AnimType = src.cache_AnimType;
        }

        /// <summary>hee hee</summary>
        public void DirtyCache()
        {
            cache_translation_dirty = true;
            cache_incomingMovement_dirty = true;
            cache_incomingVelocity_dirty = true;
            cache_outgoingDirection_dirty = true;
            cache_outgoingMovement_dirty = true;
            cache_rangedOutgoingMovement_dirty = true;
            cache_outgoingVelocity_dirty = true;
            cache_angle_dirty = true;
            cache_incomingBodyAngle_dirty = true;
            cache_outgoingBodyAngle_dirty = true;
            cache_incomingBodyDirection_dirty = true;
            cache_outgoingBodyDirection_dirty = true;
        }

        public int GetFrameCount() { return frameCount; }
        public int GetEffectiveFrameCount() { return GetFrameCount() - 1; }

        public bool GetKeyFrame(string nodeName, int frame, out Quaternion orientation, out Vector3 position, bool getOrientation = true, bool getPosition = true)
        {
            for (int i = 0; i < nodeAnimations.Count; i++)
            {
                if (nodeAnimations[i].nodeName == nodeName)
                {
                    GetInterpolatedValues(nodeAnimations[i].animation, frame, out orientation, out position, getOrientation, getPosition);
                    return nodeAnimations[i].animation.ContainsKey(frame);
                }
            }
            orientation = Quaternion.Identity; // (C++: untouched)
            position = new Vector3();
            return false;
        }

        public void SetKeyFrame(string nodeName, int frame, Quaternion orientation, Vector3 position)
        {
            if (frame >= frameCount) frameCount = frame + 1;

            NodeAnimation nodeAnimation = null;
            for (int i = 0; i < nodeAnimations.Count; i++)
            {
                if (nodeAnimations[i].nodeName == nodeName)
                {
                    nodeAnimation = nodeAnimations[i];
                    break;
                }
            }
            if (nodeAnimation == null)
            {
                nodeAnimation = new NodeAnimation();
                nodeAnimation.nodeName = nodeName;
                nodeAnimations.Add(nodeAnimation);
            }

            int idx = nodeAnimation.animation.IndexOf(frame);
            if (idx >= 0)
            {
                ref KeyFrame kf = ref nodeAnimation.animation.ValueAt(idx);
                kf.orientation = orientation;
                kf.position = position;
            }
            else
            {
                KeyFrame keyFrame;
                keyFrame.orientation = orientation;
                keyFrame.position = position;
                nodeAnimation.animation.Insert(frame, keyFrame);
            }
            DirtyCache();
        }

        public void SetKeyFrame(string nodeName, int frame, Quaternion orientation)
        {
            SetKeyFrame(nodeName, frame, orientation, new Vector3(0, 0, 0));
        }

        public void DeleteKeyFrame(string nodeName, int frame)
        {
            for (int i = 0; i < nodeAnimations.Count; i++)
            {
                NodeAnimation nodeAnimation = nodeAnimations[i];
                if (nodeAnimation.nodeName == nodeName)
                {
                    if (nodeAnimation.animation.Remove(frame)) break;
                    Log.Error("Animation", "DeleteKeyFrame", "ERROR! keyframe does not exist");
                }
            }
            DirtyCache();
        }

        public void GetInterpolatedValues(SortedIntMap<KeyFrame> animation, int frame, out Quaternion orientation, out Vector3 position, bool getOrientation = true, bool getPosition = true)
        {
            // at most 2 keys are ever collected
            WeighedKey k0 = default(WeighedKey), k1 = default(WeighedKey);
            int weighedKeysCount = 0;

            position = new Vector3(0);
            orientation = Quaternion.Identity;

            if (frame > 0 && frame < GetFrameCount())
            {
                for (int it = 0; it < animation.Count; it++)
                {
                    int keyFrameNum = animation.KeyAt(it);
                    if (keyFrameNum < frame && weighedKeysCount > 0) weighedKeysCount = 0; // clear
                    WeighedKey key;
                    key.keyFrame = animation.ValueAt(it);
                    key.frame = keyFrameNum;
                    key.influence = 0;
                    if (weighedKeysCount == 0) k0 = key; else k1 = key;
                    weighedKeysCount++;
                    if (keyFrameNum >= frame) break;
                }

                float bias = 0;
                if (weighedKeysCount == 1)
                {
                    k0.influence = 1;
                }
                else if (weighedKeysCount == 2)
                {
                    int distance = k1.frame - k0.frame;
                    int distance1 = frame - k0.frame;
                    int distance2 = k1.frame - frame;
                    float ratio1 = (float)(1 - (distance1 * 1.0) / (distance * 1.0));
                    float ratio2 = (float)(1 - (distance2 * 1.0) / (distance * 1.0));
                    k0.influence = ratio1;
                    k1.influence = ratio2;
                    int relPosition = frame - k0.frame;
                    bias = (float)((relPosition * 1.0) / (distance * 1.0));
                }

                if (getOrientation)
                {
                    if (weighedKeysCount > 1)
                    {
                        orientation = k0.keyFrame.orientation.GetSlerped(bias, k1.keyFrame.orientation);
                    }
                    else
                    {
                        if (weighedKeysCount == 0) throw new System.ArgumentOutOfRangeException(nameof(animation), "no keyframes"); // C++: vector::at throws
                        orientation = k0.keyFrame.orientation;
                    }
                }

                if (getPosition)
                {
                    if (weighedKeysCount > 0) position += k0.keyFrame.position * k0.influence;
                    if (weighedKeysCount > 1) position += k1.keyFrame.position * k1.influence;
                }
            }
            else if (frame >= GetFrameCount())
            {
                // collect the last two keys: k0 = last, k1 = one before
                for (int it = animation.Count - 1; it >= 0; it--)
                {
                    WeighedKey key;
                    key.keyFrame = animation.ValueAt(it);
                    key.frame = animation.KeyAt(it);
                    key.influence = 0;
                    if (weighedKeysCount == 0) k0 = key; else k1 = key;
                    weighedKeysCount++;
                    if (weighedKeysCount == 2) break;
                }

                if (weighedKeysCount == 0) return; // should not happen
                if (weighedKeysCount == 1)
                {
                    if (getOrientation) orientation = k0.keyFrame.orientation;
                    if (getPosition) position = k0.keyFrame.position;
                    return;
                }

                float dist1 = k0.frame - k1.frame;
                float dist2 = frame - k0.frame;
                float bias = 1 + ((1 / dist1) * dist2);
                if (getOrientation) orientation = k1.keyFrame.orientation.GetSlerped(bias, k0.keyFrame.orientation);
                if (getPosition) position = k1.keyFrame.position * (1 - bias) + k0.keyFrame.position * bias;
            }
            else if (frame <= 0)
            {
                if (animation.Count == 0) throw new System.ArgumentOutOfRangeException(nameof(animation), "no keyframes"); // C++: UB on begin() of an empty map
                if (getOrientation) orientation = animation.ValueAt(0).orientation;
                if (getPosition) position = animation.ValueAt(0).position;
            }
        }

        public void ConvertToStartFacingForwardIfIdle()
        {
            float incomingBodyAngle = GetIncomingBodyAngle();

            // only applies to anims starting out idle
            if (GetIncomingVelocity() >= 1.8) return;

            // rotate player pos
            SortedIntMap<KeyFrame> player = nodeAnimations[0].animation;
            for (int i = 0; i < player.Count; i++)
            {
                player.ValueAt(i).position.Rotate2D(-incomingBodyAngle);
            }

            // rotate body dir
            SortedIntMap<KeyFrame> body = nodeAnimations[1].animation;
            for (int i = 0; i < body.Count; i++)
            {
                Quaternion rotation = Quaternion.Identity;
                Quaternion zRot = Quaternion.Identity;
                zRot.SetAngleAxis(-incomingBodyAngle, new Vector3(0, 0, 1));
                rotation = zRot * rotation;
                ref KeyFrame kf = ref body.ValueAt(i);
                kf.orientation = rotation * kf.orientation;
            }

            foreach (var ext in extensions.Values)
            {
                ext.Rotate2D(-incomingBodyAngle);
            }

            // variables
            Vector3 newBallDirVec = GetVariable("balldirection") != "" ? StringUtils.GetVectorFromString(GetVariable("balldirection")).GetRotated2D(-incomingBodyAngle) : 0;
            Vector3 newIncomingBallDirVec = GetVariable("incomingballdirection") != "" ? StringUtils.GetVectorFromString(GetVariable("incomingballdirection")).GetRotated2D(-incomingBodyAngle) : 0;
            Vector3 newBumpDirVec = GetVariable("bumpdirection") != "" ? StringUtils.GetVectorFromString(GetVariable("bumpdirection")).GetRotated2D(-incomingBodyAngle) : 0;
            SetVariable("balldirection", StringUtils.GetStringFromVector(newBallDirVec));
            SetVariable("incomingballdirection", StringUtils.GetStringFromVector(newIncomingBallDirVec));
            SetVariable("bumpdirection", StringUtils.GetStringFromVector(newBumpDirVec));

            DirtyCache();
        }

        public void Invert()
        {
            // simple keyframe-to-keyframe version
            for (int i = 0; i < nodeAnimations.Count; i++)
            {
                NodeAnimation nodeAnimation = nodeAnimations[i];
                for (int k = 0; k < nodeAnimation.animation.Count; k++)
                {
                    ref KeyFrame kf = ref nodeAnimation.animation.ValueAt(k);
                    kf.orientation.GetAngles(out float x, out float y, out float z);
                    Quaternion rotX = Quaternion.Identity, rotY = Quaternion.Identity, rotZ = Quaternion.Identity;
                    rotX.SetAngleAxis(-x, new Vector3(1, 0, 0));
                    rotY.SetAngleAxis(-y, new Vector3(0, 1, 0));
                    rotZ.SetAngleAxis(-z, new Vector3(0, 0, 1));
                    kf.orientation = rotX * rotY * rotZ;
                }
            }
        }

        /// <summary>
        /// Applies the pose of <paramref name="frame"/> to the skeleton nodes (C++ Animation::Apply).
        /// Joint rotations and the root ("player") position are set WITHOUT spatial updates; a single
        /// RecursiveUpdateSpatialData from the root follows when updateSpatial is true.
        /// Only the original's active smoothing path (simpleMethod == true) is ported; the other branch is dead code.
        /// </summary>
        public void Apply(Dictionary<string, Node> nodeMap, int frame, int timeOffset_ms = 0, bool smooth = true, float smoothFactor = 1.0f,
                          Vector3 basePos = default(Vector3), float baseRot = 0, Dictionary<string, BiasedOffset> offsets = null,
                          List<MovementHistoryEntry> movementHistory = null, int timeDiff_ms = 10, bool noPos = false, bool updateSpatial = true)
        {
            // simple keyframe-to-keyframe version
            int animSize = nodeAnimations.Count;
            for (int i = 0; i < animSize; i++)
            {
                NodeAnimation nodeAnimation = nodeAnimations[i];

                float bias = 0.5f;
                if (timeOffset_ms != -1) bias = clamp(timeOffset_ms / 10.0f, 0.0f, 1.0f);
                const int smoothFrames = 0; // (original: "if (smooth && 1 == 2)" - disabled)

                GetInterpolatedValues(nodeAnimation.animation, frame - smoothFrames, out Quaternion orientation_pre, out Vector3 position_pre);
                GetInterpolatedValues(nodeAnimation.animation, frame + 1 + smoothFrames, out Quaternion orientation_post, out Vector3 position_post);
                orientation_pre.MakeSameNeighborhood(orientation_post);
                Quaternion orientation = orientation_pre.GetLerped(bias, orientation_post).GetNormalized();
                Vector3 position = position_pre * (1.0f - bias) + position_post * bias;

                if (!nodeMap.TryGetValue(nodeAnimation.nodeName, out Node node))
                {
                    throw new KeyNotFoundException("Animation::Apply: node not found: " + nodeAnimation.nodeName); // C++: assert
                }

                if (nodeAnimation.nodeName == "player")
                {
                    if (noPos)
                    {
                        position.x = 0;
                        position.y = 0;
                    }
                    else
                    {
                        position.Rotate2D(baseRot);
                    }
                }

                if (nodeAnimation.nodeName == "body")
                {
                    Quaternion rotZ = Quaternion.Identity;
                    rotZ.SetAngleAxis(baseRot, new Vector3(0, 0, 1));
                    orientation = rotZ * orientation;
                    orientation.Normalize();
                }

                // offset
                if (offsets != null && offsets.TryGetValue(nodeAnimation.nodeName, out BiasedOffset offset))
                {
                    offset.orientation.MakeSameNeighborhood(orientation);
                    offsets[nodeAnimation.nodeName] = offset; // (C++ modifies the map entry through the iterator)
                    if (offset.isRelative)
                    {
                        orientation = orientation.GetLerped(offset.bias, offset.orientation * orientation).GetNormalized();
                    }
                    else
                    {
                        orientation = orientation.GetLerped(offset.bias, offset.orientation).GetNormalized();
                    }
                }

                // SMOOTHING
                if (smooth)
                {
                    // keep track of old limb positions/movements so we can extrapolate those and use that for rotation change limit calculations
                    if (movementHistory == null) throw new System.ArgumentNullException(nameof(movementHistory)); // C++: assert
                    int entryIndex = -1;
                    for (int n = 0; n < movementHistory.Count; n++)
                    {
                        if (movementHistory[n].nodeName == nodeAnimation.nodeName) entryIndex = n; // (no break: last match, as in C++)
                    }
                    if (entryIndex == -1)
                    { // not in movementhistory yet; add
                        movementHistory.Add(new MovementHistoryEntry
                        {
                            nodeName = nodeAnimation.nodeName,
                            position = position,
                            orientation = orientation,
                            timeDiff_ms = 10
                        });
                        entryIndex = movementHistory.Count - 1;
                    }
                    MovementHistoryEntry movementHistoryEntry = movementHistory[entryIndex];

                    float beginBias = MathF.Pow(curve(1.0f - NormalizedClamp(frame, 0, 8), 1.0f), 0.5f);
                    float currentBias = 0.0f + beginBias * smoothFactor * 0.5f;

                    if (nodeAnimation.nodeName != "player")
                    {
                        Quaternion previousOrientation = movementHistoryEntry.orientation;
                        Quaternion currentOrientation = node.GetRotation();
                        currentOrientation.MakeSameNeighborhood(previousOrientation);

                        if (timeDiff_ms > 0)
                        {
                            // simpleMethod == true (the only active path in the original)
                            orientation = orientation.GetSlerped(currentBias, currentOrientation).GetNormalized();

                            // maximum rotational velocity
                            float dot = orientation.MakeSameNeighborhood(currentOrientation);
                            float angle_per_second = 2.0f * MathF.Acos(clamp(dot, -1.0f, 1.0f)) / ((float)timeDiff_ms * 0.001f);
                            float maxAngle_per_second = 7.5f * pi; //5.5f * pi;
                            if (nodeAnimation.nodeName == "left_elbow") maxAngle_per_second *= 1.2f;
                            else if (nodeAnimation.nodeName == "right_elbow") maxAngle_per_second *= 1.2f;
                            else if (nodeAnimation.nodeName == "left_knee") maxAngle_per_second *= 1.2f;
                            else if (nodeAnimation.nodeName == "right_knee") maxAngle_per_second *= 1.2f;
                            else if (nodeAnimation.nodeName == "left_ankle") maxAngle_per_second *= 1.6f;
                            else if (nodeAnimation.nodeName == "right_ankle") maxAngle_per_second *= 1.6f;
                            maxAngle_per_second = (0.3f + 0.7f * (1.0f - beginBias)) * maxAngle_per_second;
                            if (angle_per_second > maxAngle_per_second)
                            {
                                float allowFraction = maxAngle_per_second / angle_per_second;
                                Quaternion desiredRotation = currentOrientation.GetRotationTo(orientation).GetNormalized();
                                orientation = (desiredRotation.GetRotationMultipliedBy(allowFraction) * currentOrientation).GetNormalized();
                            }
                        }

                        movementHistoryEntry.orientation = currentOrientation;
                        movementHistoryEntry.timeDiff_ms = timeDiff_ms;
                    }
                    else
                    {
                        Vector3 currentPosition = node.GetPosition();
                        if (timeDiff_ms > 0 && beginBias > 0.01f)
                        {
                            // (the original also computes an unused currentMovement here)

                            // smooth
                            position.z = position.z * (1.0f - currentBias) + currentPosition.z * currentBias;

                            // old version, use for now, until new version above is finished
                            float maxMetersPerSec = 2.8f; //1.8f
                            if (GetVariable("outgoing_special_state") != "") maxMetersPerSec = 6.0f;
                            float allowedDistance = maxMetersPerSec * ((float)timeDiff_ms * 0.001f);
                            float newZ = position.z + basePos.z;
                            float desiredDistance = Math.Abs(newZ - currentPosition.z);
                            float zBias = 1.0f;
                            if (desiredDistance > allowedDistance) zBias = allowedDistance / desiredDistance;
                            newZ = (newZ * zBias + currentPosition.z * (1.0f - zBias)) * beginBias +
                                   newZ * (1.0f - beginBias); // dual biasses ^_^ works like this: currentPosition influence only effective when beginbias > 0

                            // only height
                            position = position.Get2D() + new Vector3(0, 0, newZ);
                        }

                        movementHistoryEntry.position = currentPosition;
                        movementHistoryEntry.timeDiff_ms = timeDiff_ms;
                    }

                    movementHistory[entryIndex] = movementHistoryEntry;
                } // smoothing

                if (nodeAnimation.nodeName != "player")
                {
                    Quaternion currentOrientation = node.GetRotation();
                    orientation.MakeSameNeighborhood(currentOrientation);
                    node.SetRotation(orientation, false);
                }
                else
                {
                    node.SetPosition(position + basePos, false);
                }
            }

            if (updateSpatial) nodeMap[nodeAnimations[0].nodeName].RecursiveUpdateSpatialData(e_SpatialDataType.e_SpatialDataType_Both);
        }

        /// <summary>todo (original): offset does not yet work</summary>
        public void Shift(int fromFrame, int offset)
        {
            if (offset == 1)
            {
                bool somethingShifted = false;
                for (int i = 0; i < nodeAnimations.Count; i++)
                {
                    NodeAnimation nodeAnimation = nodeAnimations[i];
                    var newAnimation = new SortedIntMap<KeyFrame>();
                    for (int k = 0; k < nodeAnimation.animation.Count; k++)
                    {
                        KeyFrame keyFrame = nodeAnimation.animation.ValueAt(k);
                        int frameNum = nodeAnimation.animation.KeyAt(k);
                        if (frameNum >= fromFrame)
                        {
                            frameNum++; // shift
                            somethingShifted = true;
                        }
                        newAnimation.Insert(frameNum, keyFrame);
                    }
                    nodeAnimation.animation = newAnimation;
                }
                if (somethingShifted)
                {
                    frameCount++;
                    DirtyCache();
                }
            }

            if (offset == -1)
            {
                bool somethingShifted = false;
                for (int i = 0; i < nodeAnimations.Count; i++)
                {
                    NodeAnimation nodeAnimation = nodeAnimations[i];
                    var newAnimation = new SortedIntMap<KeyFrame>();
                    for (int k = 0; k < nodeAnimation.animation.Count; k++)
                    {
                        KeyFrame keyFrame = nodeAnimation.animation.ValueAt(k);
                        int frameNum = nodeAnimation.animation.KeyAt(k);
                        if (nodeAnimation.animation.KeyAt(k) != fromFrame)
                        {
                            if (nodeAnimation.animation.KeyAt(k) > fromFrame)
                            {
                                frameNum--; // shift
                                somethingShifted = true;
                            }
                            newAnimation.Insert(frameNum, keyFrame);
                        }
                    }
                    nodeAnimation.animation = newAnimation;
                }
                if (somethingShifted)
                {
                    frameCount--;
                    DirtyCache();
                }
            }

            foreach (var ext in extensions.Values)
            {
                ext.Shift(fromFrame, offset);
            }
        }

        static KeyFrame First(SortedIntMap<KeyFrame> m) { return m.ValueAt(0); }
        static KeyFrame Last(SortedIntMap<KeyFrame> m) { return m.ValueAt(m.Count - 1); }

        /// <summary>returns end position - start position</summary>
        public Vector3 GetTranslation()
        {
            if (cache_translation_dirty)
            {
                SortedIntMap<KeyFrame> p = nodeAnimations[0].animation;
                cache_translation = Last(p).position - First(p).position;
                cache_translation.z = 0;
                cache_translation_dirty = false;
            }
            return cache_translation;
        }

        public Vector3 GetIncomingMovement()
        {
            if (cache_incomingMovement_dirty)
            {
                SortedIntMap<KeyFrame> p = nodeAnimations[0].animation;
                if (p.Count > 1)
                {
                    cache_incomingMovement = (p.ValueAt(1).position - p.ValueAt(0).position) /
                                             (float)(p.KeyAt(1) - p.KeyAt(0) * 1.0) * 100;
                    cache_incomingMovement.z = 0;
                }
                else
                {
                    cache_incomingMovement = new Vector3(0);
                }
                cache_incomingMovement_dirty = false;
            }
            return cache_incomingMovement;
        }

        static float QuantizeVelocity(float v)
        {
            if (v < 1.8) v = 0;
            else if (v >= 1.8 && v < 4.2) v = 3.5f;
            else if (v >= 4.2 && v < 6.0) v = 5.0f;
            else if (v >= 6.0) v = 7.0f;
            return v;
        }

        public float GetIncomingVelocity()
        {
            if (cache_incomingVelocity_dirty)
            {
                SortedIntMap<KeyFrame> p = nodeAnimations[0].animation;
                if (p.Count > 1)
                {
                    Vector3 result = (p.ValueAt(1).position - p.ValueAt(0).position) /
                                     (float)(p.KeyAt(1) - p.KeyAt(0) * 1.0) * 100;
                    result.z = 0;
                    cache_incomingVelocity = QuantizeVelocity(result.GetLength());
                }
                else
                {
                    cache_incomingVelocity = 0;
                }
                cache_incomingVelocity_dirty = false;
            }
            return cache_incomingVelocity;
        }

        public Vector3 GetOutgoingMovement()
        {
            if (cache_outgoingMovement_dirty)
            {
                SortedIntMap<KeyFrame> p = nodeAnimations[0].animation;
                if (p.Count > 1)
                {
                    int n = p.Count;
                    cache_outgoingMovement = (p.ValueAt(n - 1).position - p.ValueAt(n - 2).position) /
                                             (float)(p.KeyAt(n - 1) - p.KeyAt(n - 2) * 1.0) * 100;
                    cache_outgoingMovement.z = 0;
                }
                else
                {
                    cache_outgoingMovement = new Vector3(0);
                }
                cache_outgoingMovement_dirty = false;
            }
            return cache_outgoingMovement;
        }

        public Vector3 GetRangedOutgoingMovement()
        {
            if (cache_rangedOutgoingMovement_dirty || cache_outgoingVelocity_dirty || cache_angle_dirty)
            {
                if (nodeAnimations[0].animation.Count > 1)
                {
                    cache_rangedOutgoingMovement = new Vector3(0, -GetOutgoingVelocity(), 0).GetRotated2D(GetOutgoingAngle());
                }
                else
                {
                    cache_rangedOutgoingMovement = new Vector3(0);
                }
                cache_rangedOutgoingMovement_dirty = false;
            }
            return cache_rangedOutgoingMovement;
        }

        public Vector3 GetOutgoingDirection()
        {
            if (cache_outgoingDirection_dirty || cache_angle_dirty)
            {
                cache_outgoingDirection = new Vector3(0, -1, 0).GetRotated2D(GetOutgoingAngle());
                cache_outgoingDirection_dirty = false;
            }
            return cache_outgoingDirection;
        }

        public Vector3 GetIncomingBodyDirection()
        {
            if (cache_incomingBodyDirection_dirty || cache_incomingBodyAngle_dirty)
            {
                cache_incomingBodyDirection = new Vector3(0, -1, 0).GetRotated2D(GetIncomingBodyAngle());
                cache_incomingBodyDirection_dirty = false;
            }
            return cache_incomingBodyDirection;
        }

        public Vector3 GetOutgoingBodyDirection()
        {
            if (cache_outgoingBodyDirection_dirty || cache_outgoingBodyAngle_dirty)
            {
                cache_outgoingBodyDirection = new Vector3(0, -1, 0).GetRotated2D(GetOutgoingBodyAngle());
                cache_outgoingBodyDirection_dirty = false;
            }
            return cache_outgoingBodyDirection;
        }

        public float GetOutgoingVelocity()
        {
            if (cache_outgoingVelocity_dirty)
            {
                SortedIntMap<KeyFrame> p = nodeAnimations[0].animation;
                if (p.Count > 1)
                {
                    int n = p.Count;
                    Vector3 result = (p.ValueAt(n - 1).position - p.ValueAt(n - 2).position) /
                                     (float)(p.KeyAt(n - 1) - p.KeyAt(n - 2) * 1.0) * 100;
                    result.z = 0;
                    cache_outgoingVelocity = QuantizeVelocity(result.GetLength());
                }
                else
                {
                    cache_outgoingVelocity = 0;
                }
                cache_outgoingVelocity_dirty = false;
            }
            return cache_outgoingVelocity;
        }

        public float GetOutgoingAngle()
        {
            if (cache_angle_dirty || cache_outgoingVelocity_dirty)
            {
                if (GetOutgoingVelocity() >= 1.8)
                {
                    SortedIntMap<KeyFrame> p = nodeAnimations[0].animation;
                    int n = p.Count;
                    Vector3 lastMoveVector = p.ValueAt(n - 1).position - p.ValueAt(n - 2).position;
                    cache_angle = FixAngle(lastMoveVector.GetAngle2D(), true);
                    if (cache_angle < -0.95f * pi || cache_angle > 0.95f * pi)
                    {
                        Last(nodeAnimations[1].animation).orientation.GetAngles(out float x, out float y, out float z);
                        if (signSide(cache_angle) != signSide(z))
                        {
                            cache_angle = pi * 0.99f * signSide(z);
                        }
                        else
                        {
                            // also do this if the side is already correct: we want to be a little away from pi,
                            // else vectors based on this don't have a clear sidedness
                            cache_angle = clamp(cache_angle, -0.99f * pi, 0.99f * pi);
                        }
                    }
                }
                else
                {
                    if (nodeAnimations[1].animation.Count > 0)
                    {
                        Last(nodeAnimations[1].animation).orientation.GetAngles(out float x, out float y, out float z);
                        cache_angle = z;
                        cache_angle = ModulateIntoRange(-pi, pi, cache_angle);
                    }
                    else
                    {
                        cache_angle = 0;
                    }
                }
                cache_angle_dirty = false;
            }
            return cache_angle;
        }

        public float GetIncomingBodyAngle()
        {
            if (cache_incomingBodyAngle_dirty)
            {
                if (nodeAnimations[1].animation.Count > 0)
                {
                    First(nodeAnimations[1].animation).orientation.GetAngles(out float x, out float y, out float z);
                    cache_incomingBodyAngle = z;
                    cache_incomingBodyAngle = ModulateIntoRange(-pi, pi, cache_incomingBodyAngle);
                }
                else
                {
                    cache_incomingBodyAngle = 0;
                }
                cache_incomingBodyAngle_dirty = false;
            }
            return cache_incomingBodyAngle;
        }

        public float GetOutgoingBodyAngle()
        {
            if (cache_outgoingBodyAngle_dirty || cache_angle_dirty || cache_outgoingVelocity_dirty)
            {
                if (GetOutgoingVelocity() >= 1.8)
                {
                    if (nodeAnimations[1].animation.Count > 0)
                    {
                        Last(nodeAnimations[1].animation).orientation.GetAngles(out float x, out float y, out float z);
                        cache_outgoingBodyAngle = z;
                        cache_outgoingBodyAngle -= GetOutgoingAngle();
                        cache_outgoingBodyAngle = ModulateIntoRange(-pi, pi, cache_outgoingBodyAngle);
                    }
                    else
                    {
                        cache_outgoingBodyAngle = 0;
                    }
                }
                else
                {
                    cache_outgoingBodyAngle = 0;
                }
                cache_outgoingBodyAngle_dirty = false;
            }
            return cache_outgoingBodyAngle;
        }

        public e_Foot GetCurrentFoot() { return currentFoot; }

        public e_Foot GetOutgoingFoot()
        {
            string foot = GetVariable("steps");
            e_Foot curFoot = GetCurrentFoot();
            int steps = 1;
            if (foot != "")
            {
                steps = StringUtils.atoi(foot);
            }
            if (is_odd(steps))
            {
                return curFoot == e_Foot.e_Foot_Left ? e_Foot.e_Foot_Right : e_Foot.e_Foot_Left;
            }
            else
            {
                return curFoot == e_Foot.e_Foot_Right ? e_Foot.e_Foot_Right : e_Foot.e_Foot_Left;
            }
        }

        public void Reset()
        {
            nodeAnimations.Clear();
            customData = null;
            variableCache.Clear();
            extensions.Clear();
            frameCount = 0;
            DirtyCache();
        }

        public void LoadData(List<List<string>> file)
        {
            for (int line = 0; line < file.Count; line++)
            {
                List<string> tokens = file[line];
                int key = 1;
                while (key < tokens.Count)
                {
                    int frame = StringUtils.atoi(tokens[key]);
                    Quaternion orientation = Quaternion.Identity;
                    if (line != 0)
                    { // limbs, only rotations
                        orientation.x = (float)StringUtils.atof(tokens[key + 1]);
                        orientation.y = (float)StringUtils.atof(tokens[key + 2]);
                        orientation.z = (float)StringUtils.atof(tokens[key + 3]);
                        orientation.w = (float)StringUtils.atof(tokens[key + 4]);
                        key += 5;
                    }
                    Vector3 position = new Vector3(0);
                    if (line == 0)
                    { // player, only position
                        position.x = (float)StringUtils.atof(tokens[key + 1]);
                        position.y = (float)StringUtils.atof(tokens[key + 2]);
                        position.z = (float)StringUtils.atof(tokens[key + 3]);
                        key += 4;
                    }
                    SetKeyFrame(tokens[0], frame, orientation, position);
                }
            }
        }

        /// <summary>C++ Load(filename). The caller supplies the file contents (TextAsset, StreamingAssets...).</summary>
        public void Load(string filename, string contents)
        {
            name = filename;

            List<string> file = StringUtils.file_to_vector(contents);

            var tokenizedFile = new List<List<string>>();
            int lastLine = 0;
            for (int i = 0; i < file.Count; i++)
            {
                List<string> tokenizedLine = StringUtils.tokenize(file[i], ",");
                if (tokenizedLine[0] == "extension" || tokenizedLine[0].Substring(0, 1) == "<") break;
                tokenizedFile.Add(tokenizedLine);
                lastLine = i + 1;
            }

            LoadData(tokenizedFile);

            // cache extension data
            var tokenizedLines = new List<List<string>>();
            for (int i = lastLine; i < file.Count; i++)
            {
                List<string> tokenizedLine = StringUtils.tokenize(file[i], ",");
                if (tokenizedLine[0] == "extension")
                {
                    tokenizedLines.Add(tokenizedLine);
                }
                else
                {
                    break;
                }
                lastLine = i + 1;
            }

            // additional xml data
            var xmlData = new System.Text.StringBuilder();
            for (int i = lastLine; i < file.Count; i++)
            {
                xmlData.Append(file[i]);
            }
            XMLLoader xmlLoader = new XMLLoader();
            customData = xmlLoader.Load(xmlData.ToString());

            // load extension data
            for (int i = 0; i < tokenizedLines.Count; i++)
            {
                if (extensions.TryGetValue(tokenizedLines[i][1], out AnimationExtension extension)) extension.Load(tokenizedLines[i]);
            }

            NormalizeDirectionVariable("bumpdirection");
            NormalizeDirectionVariable("balldirection");
            NormalizeDirectionVariable("incomingballdirection");

            // create variable cache (std::map insert: the first child with a given tag wins)
            foreach (var child in customData.children)
            {
                if (!variableCache.ContainsKey(child.Key)) variableCache.Add(child.Key, child.Value.value);
            }

            if (!variableCache.TryGetValue("type", out cache_AnimType))
            {
                // C++: variableCache.find("type")->second on end() -> undefined behaviour
                Log.Fatal("Animation", "Load", "animation has no <type>: " + filename);
            }

            ConvertToStartFacingForwardIfIdle();
        }

        void NormalizeDirectionVariable(string variable)
        {
            XMLTree tree = customData.FindChild(variable);
            if (tree != null)
            {
                Vector3 direction = StringUtils.GetVectorFromString(tree.value);
                if (direction.GetLength() > 0) direction.Normalize();
                tree.value = StringUtils.real_to_str(direction.x) + "," + StringUtils.real_to_str(direction.y) + "," + StringUtils.real_to_str(direction.z);
            }
        }

        public void Mirror()
        {
            name += "_mirror";
            currentFoot = currentFoot == e_Foot.e_Foot_Right ? e_Foot.e_Foot_Left : e_Foot.e_Foot_Right;

            for (int i = 0; i < nodeAnimations.Count; i++)
            {
                if (nodeAnimations[i].nodeName.StartsWith("left", System.StringComparison.Ordinal))
                {
                    // find counterpart
                    string needle = "right" + nodeAnimations[i].nodeName.Substring(4);
                    for (int j = 0; j < nodeAnimations.Count; j++)
                    {
                        if (nodeAnimations[j].nodeName == needle)
                        {
                            // swap
                            SortedIntMap<KeyFrame> tmp = nodeAnimations[i].animation;
                            nodeAnimations[i].animation = nodeAnimations[j].animation;
                            nodeAnimations[j].animation = tmp;
                            break;
                        }
                    }
                }
            }

            for (int i = 0; i < nodeAnimations.Count; i++)
            {
                SortedIntMap<KeyFrame> anim = nodeAnimations[i].animation;
                for (int k = 0; k < anim.Count; k++)
                {
                    ref KeyFrame kf = ref anim.ValueAt(k);
                    if (i == 0)
                    {
                        kf.position.x = -kf.position.x;
                    }
                    else
                    {
                        kf.orientation.y = -kf.orientation.y;
                        kf.orientation.z = -kf.orientation.z;
                    }
                }
            }

            // extensions!
            foreach (var ext in extensions.Values)
            {
                ext.Mirror();
            }

            // variables
            var keys = new List<string>(variableCache.Keys);
            foreach (string varName in keys)
            {
                string varData = variableCache[varName];
                if (varData.StartsWith("left", System.StringComparison.Ordinal))
                {
                    varData = "right" + varData.Substring(4);
                }
                else if (varData.StartsWith("right", System.StringComparison.Ordinal))
                {
                    varData = "left" + varData.Substring(5);
                }
                variableCache[varName] = varData;
            }

            Vector3 newBallDirVec = GetVariable("balldirection") != "" ? StringUtils.GetVectorFromString(GetVariable("balldirection")) * new Vector3(-1, 1, 1) : 0;
            Vector3 newIncomingBallDirVec = GetVariable("incomingballdirection") != "" ? StringUtils.GetVectorFromString(GetVariable("incomingballdirection")) * new Vector3(-1, 1, 1) : 0;
            Vector3 newBumpDirVec = GetVariable("bumpdirection") != "" ? StringUtils.GetVectorFromString(GetVariable("bumpdirection")) * new Vector3(-1, 1, 1) : 0;
            SetVariable("balldirection", StringUtils.GetStringFromVector(newBallDirVec));
            SetVariable("incomingballdirection", StringUtils.GetStringFromVector(newIncomingBallDirVec));
            SetVariable("bumpdirection", StringUtils.GetStringFromVector(newBumpDirVec));

            DirtyCache();
        }

        public string GetName() { return name; }
        public void SetName(string name) { this.name = name; }

        /// <summary>std::map::insert semantics: an existing extension with the same name is kept.</summary>
        public void AddExtension(string name, AnimationExtension extension)
        {
            if (!extensions.ContainsKey(name)) extensions.Add(name, extension);
        }

        public AnimationExtension GetExtension(string name)
        {
            return extensions[name];
        }

        public string GetVariable(string name)
        {
            return variableCache.TryGetValue(name, out string value) ? value : "";
        }

        public void SetVariable(string name, string value)
        {
            XMLTree tree = customData?.FindChild(name);
            if (tree != null)
            {
                tree.value = value;
            }

            // flat list for speed, i guess, i should start documenting stuff earlier
            variableCache[name] = value;
        }

        public string GetAnimType() { return cache_AnimType; }

        public XMLTree GetCustomData() { return customData; }

        public List<NodeAnimation> GetNodeAnimations() { return nodeAnimations; }

        public SortedDictionary<string, AnimationExtension> GetExtensions() { return extensions; }

        /// <summary>For golden tests / tooling: the variable cache in std::map order.</summary>
        public IEnumerable<KeyValuePair<string, string>> GetVariables() { return variableCache; }
    }
}
