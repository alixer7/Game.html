// Port of the data structures of src/onthepitch/player/humanoid/humanoidbase.hpp.
// Original: written by bastiaan konings schuiling 2008 - 2015, public domain.
//
// C++ copies Anim / AnimApplyBuffer by value (*previousAnim = *currentAnim, buf = animApplyBuffer); here those
// are explicit CopyFrom() calls that copy every member, including the containers.

using System.Collections.Generic;
using GameplayFootball.Blunted;
using GameplayFootball.Utils;

namespace GameplayFootball
{
    public enum e_InterruptAnim
    {
        e_InterruptAnim_None,
        e_InterruptAnim_Switch,
        e_InterruptAnim_Sliding,
        e_InterruptAnim_Bump,
        e_InterruptAnim_Trip,
        e_InterruptAnim_Cheat,
        e_InterruptAnim_Cancel,
        e_InterruptAnim_ReQueue
    }

    public struct RotationSmuggle
    {
        public float begin;
        public float end;

        /// <summary>C++ operator = (const float &amp;value)</summary>
        public void Set(float value)
        {
            begin = value;
            end = value;
        }
    }

    public sealed class Anim
    {
        public Animation anim;
        public int id = 0;
        public int frameNum = 0;
        public e_FunctionType functionType;
        public e_InterruptAnim originatingInterrupt;
        /// <summary>without cheatdiscarddistance</summary>
        public Vector3 fullActionSmuggle;
        public Vector3 actionSmuggle;
        public Vector3 actionSmuggleOffset;
        public Vector3 actionSmuggleSustain;
        public Vector3 actionSmuggleSustainOffset;
        public Vector3 movementSmuggle;
        public Vector3 movementSmuggleOffset;
        public RotationSmuggle rotationSmuggle;
        public float rotationSmuggleOffset = 0;
        public int touchFrame = -1;
        public float radiusOffset = 0.0f;
        public Vector3 touchPos;
        public Vector3 incomingMovement;
        public Vector3 outgoingMovement;
        public Vector3 positionOffset;
        public PlayerCommand originatingCommand = new PlayerCommand();
        public readonly List<Vector3> positions = new List<Vector3>();

        /// <summary>*this = src</summary>
        public void CopyFrom(Anim src)
        {
            anim = src.anim;
            id = src.id;
            frameNum = src.frameNum;
            functionType = src.functionType;
            originatingInterrupt = src.originatingInterrupt;
            fullActionSmuggle = src.fullActionSmuggle;
            actionSmuggle = src.actionSmuggle;
            actionSmuggleOffset = src.actionSmuggleOffset;
            actionSmuggleSustain = src.actionSmuggleSustain;
            actionSmuggleSustainOffset = src.actionSmuggleSustainOffset;
            movementSmuggle = src.movementSmuggle;
            movementSmuggleOffset = src.movementSmuggleOffset;
            rotationSmuggle = src.rotationSmuggle;
            rotationSmuggleOffset = src.rotationSmuggleOffset;
            touchFrame = src.touchFrame;
            radiusOffset = src.radiusOffset;
            touchPos = src.touchPos;
            incomingMovement = src.incomingMovement;
            outgoingMovement = src.outgoingMovement;
            positionOffset = src.positionOffset;
            originatingCommand = src.originatingCommand.Clone();
            positions.Clear();
            positions.AddRange(src.positions);
        }
    }

    public sealed class AnimApplyBuffer
    {
        public Animation anim;
        public int frameNum = 0;
        public ulong snapshotTime_ms = 0;
        public bool smooth = true;
        public float smoothFactor = 0.5f;
        public bool noPos = false;
        public Vector3 position;
        public float orientation = 0;
        public readonly Dictionary<string, BiasedOffset> offsets = new Dictionary<string, BiasedOffset>();

        public void CopyFrom(AnimApplyBuffer src)
        {
            anim = src.anim;
            frameNum = src.frameNum;
            snapshotTime_ms = src.snapshotTime_ms;
            smooth = src.smooth;
            smoothFactor = src.smoothFactor;
            noPos = src.noPos;
            position = src.position;
            orientation = src.orientation;
            SetOffsets(src.offsets);
        }

        public void SetOffsets(Dictionary<string, BiasedOffset> src)
        {
            offsets.Clear();
            foreach (KeyValuePair<string, BiasedOffset> pair in src) offsets.Add(pair.Key, pair.Value);
        }
    }

    public sealed class TemporalHumanoidNode
    {
        public Node actualNode;
        public Vector3 cachedPosition;
        public Quaternion cachedOrientation = Quaternion.Identity;
        public readonly TemporalSmoother<Vector3> position = TemporalSmoothers.CreateVector3();
        public readonly TemporalSmoother<Quaternion> orientation = TemporalSmoothers.CreateQuaternion();
    }

    public sealed class SpatialState
    {
        public Vector3 position;
        public float angle;
        /// <summary>for efficiency, vector version of angle</summary>
        public Vector3 directionVec;
        public e_Velocity enumVelocity;
        /// <summary>for efficiency, float version</summary>
        public float floatVelocity;

        public Vector3 actualMovement;
        /// <summary>ignores effects like positionoffset</summary>
        public Vector3 physicsMovement;
        public Vector3 animMovement;
        /// <summary>one of the above (default)</summary>
        public Vector3 movement;
        public Vector3 actionSmuggleMovement;
        public Vector3 movementSmuggleMovement;
        public Vector3 positionOffsetMovement;

        public float bodyAngle;
        /// <summary>for efficiency, vector version of bodyAngle</summary>
        public Vector3 bodyDirectionVec;
        public float relBodyAngleNonquantized;
        public float relBodyAngle;
        /// <summary>for efficiency, vector version of relBodyAngle</summary>
        public Vector3 relBodyDirectionVec;
        public Vector3 relBodyDirectionVecNonquantized;
        public e_Foot foot;
    }
}
