using Unity.Mathematics;

namespace Attrition.Simulation
{
    // =====================================================================================
    // Soldier record. Every soldier owns exactly one row (index == Id) in each component table
    // of BattleWorld. Rows are never removed: dead soldiers keep their record (State = Dead).
    // The visual representation never owns any of this state.
    // =====================================================================================

    /// <summary>Per-soldier innate abilities. Generated in mirrored pairs so both teams get the same distribution.</summary>
    public struct SkillProfile
    {
        public float Marksmanship;   // 0..1  aim error scale
        public float RecoilControl;  // 0..1  recoil compensation
        public float ReactionTime;   // seconds (0.22 - 0.75)
        public float Awareness;      // 0.6..1.4 detection rate multiplier
        public float Decision;       // 0..1  utility noise reduction
        public float Courage;        // 0..1  trait
        public float Discipline;     // 0..1  trait (fire discipline, holding orders)
        public float Fitness;        // 0.85..1.15 stamina efficiency
        public float Aggression;     // 0..1  preference for advancing / flanking
    }

    public struct SoldierIdentity
    {
        public int Id;
        public TeamId Team;
        public short Squad;
        public byte SquadSlot;
        public SquadRole Role;
        public SkillProfile Skill;
        public byte IsPlayer;        // 1 while controlled by the human player
        public uint VisualSeed;      // deterministic appearance variation (face, gear, camo wear)
    }

    public struct SoldierKinematics
    {
        public float3 Position;      // feet position
        public float3 Velocity;
        public float Yaw;            // body heading
        public float AimYaw;         // weapon/head yaw
        public float AimPitch;
        public Stance Stance;
        public Stance TargetStance;
        public float StanceBlend;    // 0..1 transition progress towards TargetStance
        public MoveMode Mode;
        public byte Level;           // navigation level: 0 ground, 1 upper (roof / floor / container top)
        public float Speed;          // horizontal speed (m/s)
        public float LeanSign;       // -1 / 0 / 1 (peeking)
        // traversal (vault / climb / ladder / stairs)
        public TraversalType Traversal;
        public float TraversalT;
        public float TraversalDuration;
        public float3 TraversalFrom;
        public float3 TraversalTo;
        public byte TraversalToLevel;
        public float NoiseRadius;    // current footstep / movement audible radius
        public float LastMoveTime;
    }

    public struct Wound
    {
        public float Severity;       // 0..1
        public float Bleed;          // ml/s
        public byte Arterial;        // needs tourniquet (limbs) or buddy aid (torso)
        public byte Treatment;       // 0 none, 1 bandaged, 2 tourniquet
    }

    public struct SoldierHealth
    {
        public HealthState State;
        public byte Alive;           // 1 alive (incl. incapacitated), 0 dead
        public float BloodLoss;      // ml
        public float BleedRate;      // ml/s total (derived)
        public float Pain;           // 0..2
        public float Shock;          // 0..1 trauma accumulation while incapacitated
        public float Mobility;       // 0..1 leg / pelvis function
        public float ArmFunction;    // 0..1
        public float AimImpairment;  // >= 0 added aim error factor
        public float DownTime;       // time incapacitated
        public float DeathTime;
        public float LastHitTime;
        public int LastAttackerId;
        public BodyZone LastHitZone;
        public byte Bandages, Tourniquets, Morphine;
        public float MorphineLevel;  // 0..1 active painkiller
        public float ArmorFront, ArmorBack; // plate integrity 0..1
        public int TreatedBy;        // soldier currently treating this one (-1 none)
        public float StabiliseTimer; // > 0 while recovering from buddy aid
        public byte Stabilised;
        public float Severity;       // derived 0..1+ overall injury severity
        public byte DeathProcessed;  // set once death side effects (drop weapon, events) have run
        public byte IncapNotified;
    }

    public struct SoldierStamina
    {
        public float Current;
        public float Fatigue;        // 0..1 long term
        public float TimeSinceEffort;
        public float Breath;         // 0..1 short-term breathlessness (sway / audio)
        public float LoadKg;
        public float LastExertion;   // drain rate of the last tick (presentation / audio)
    }

    public struct SoldierMorale
    {
        public float Morale;         // 0..1
        public float Confidence;     // 0..1
        public float Fear;           // 0..1
        public float Focus;          // 0..1
        public float Stress;         // 0..1
        public float Suppression;    // 0..1 instantaneous (decays fast)
        public float LastSuppressedTime;
        public float3 SuppressionSource;
        public int SuppressorId;
        public byte Pinned;
        public float PinnedUntil;
        public float Panic;          // > 0 while panicking
    }

    /// <summary>Weapon in hands plus the current physical action (shared rules for AI and player).</summary>
    public struct SoldierCombat
    {
        public byte WeaponId;
        public short Mag;
        public short Reserve;
        public float NextShotTime;
        public float Ads;            // 0..1 aim-down-sights blend
        public float RecoilPitch;    // deg accumulated, decays with RecoilRecovery
        public float RecoilYaw;
        public float LastShotTime;
        public int ShotsInBurst;
        public float Heat;           // 0..1 barrel heat (muzzle smoke)
        public byte TriggerHeld;
        public byte PendingShots;    // shot requests written this tick (see BattleWorld.ShotRequests)
        // physical action
        public ActionState Action;
        public float ActionTimer;
        public float ActionDuration;
        public int ActionTarget;
        public float ReadyTime;      // weapon can fire after sprint / traversal / stance change
        public int Kills;
        public int ShotsFired;
        public int Hits;
    }

    public struct Contact
    {
        public int SoldierId;        // -1 empty slot
        public float3 Position;      // last known position
        public float3 Velocity;
        public float LastSeen;
        public float Awareness;      // 0..1 detection progress
        public float Accuracy;       // 0..1 confidence in the position
        public float Threat;
        public ContactSource Source;
        public byte Visible;

        public static Contact Empty => new Contact { SoldierId = -1 };
    }

    public struct SoldierBrain
    {
        public Intent Intent;
        public float IntentScore;
        public float IntentStart;
        public float NextThink;
        public float NextPerceive;
        public float LastThink;
        public float LastPerceive;
        public byte WakeRequested;

        // targeting
        public int TargetId;
        public float3 TargetPos;
        public float TargetAcquiredTime;
        public float ReactionReadyTime;
        public float AimErrYaw, AimErrPitch;   // wandering aim error state (radians)
        public float RangeEstimateError;       // fraction
        public int BurstRemaining;
        public float NextBurstTime;

        // movement intent
        public float3 MoveGoal;
        public byte MoveGoalLevel;
        public byte HasMoveGoal;
        public MoveMode DesiredMode;
        public Stance DesiredStance;
        public float3 LookDir;                 // preferred watch direction when no target
        public int CoverId;                    // cover point claimed/used (-1 none)
        public int DesiredCoverId;
        public int InteractId;                 // dropped weapon / crate / buddy id
        public float StuckTimer;
        public float3 ProgressPos;
        public float ProgressTime;

        public Random Rng;
    }

    public struct SoldierNav
    {
        public byte Mode;            // 0 none, 1 flow field, 2 explicit path
        public short FlowField;
        public int PathLength;
        public int PathIndex;
        public byte PathRequested;
        public byte PathFailed;
        public float3 PathGoal;
        public byte PathGoalLevel;
        public float LastRequestTime;
        public float3 FinalGoal;     // where the flow / path should end up
    }

    public struct PathPoint
    {
        public float3 Position;
        public byte Level;
        public TraversalType Link;   // traversal needed to reach this point from the previous one
    }

    public struct SoldierLod
    {
        public byte SimTier;         // 0..3 (AI/perception update rate)
        public byte RenderTier;      // 0..3, 4 = not rendered
        public float Priority;
        public float TierSince;
        public byte InFrustum;
        public float ScreenSize;     // approx projected height in pixels
        public float CameraDistance;
    }

    public struct ShotRequest
    {
        public float3 Origin;
        public float3 Direction;
        public byte WeaponId;
    }
}
