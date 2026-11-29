using Unity.Mathematics;

namespace Attrition.Simulation
{
    /// <summary>Read-only copy of the fields other soldiers need, taken at the start of each tick.</summary>
    public struct SoldierSnapshot
    {
        public float3 Position;
        public float3 Velocity;
        public byte Alive;
        public byte Incapacitated;
        public Stance Stance;
        public byte Level;
        public TeamId Team;
        public float LastShotTime;
    }

    public struct TeamState
    {
        public int Alive;            // alive incl. incapacitated
        public int Able;             // alive and able to fight
        public int Incapacitated;
        public int Kills;
        public float AvgMorale;
        public float LastCommandTime;
        public byte Posture;         // 0 balanced, 1 offensive, 2 defensive, 3 sweep
        public float LastContactTime;
        public int DynamicFieldCursor;
    }

    public struct SquadState
    {
        public TeamId Team;
        public short Id;
        public SquadOrder Order;
        public short Objective;      // strategic point index (-1 = dynamic point)
        public short FlowField;      // field used to travel to the anchor
        public float3 Anchor;        // centre of the squad's slots
        public float2 Facing;        // direction the squad should watch (towards the enemy)
        public int Leader;
        public int Alive;
        public int Able;
        public float Morale;
        public float OrderTime;
        public float LastContactTime;
        public float3 Centroid;
        public byte UpperLevel;      // prefers upper level positions (towers/roofs) at the anchor
    }

    /// <summary>Contact shared over the squad radio (callout delay applied).</summary>
    public struct SquadContact
    {
        public int SoldierId;
        public float3 Position;
        public float LastSeen;
        public float FirstReport;
        public float Accuracy;
    }

    public struct StrategicPoint
    {
        public float3 Position;
        public float Radius;
        public float Value;
        public byte PreferUpper;
        public short FlowField;
        public int BlueNear, RedNear;
        public float BlueKnownEnemy, RedKnownEnemy;
    }

    public struct SupplyCrate
    {
        public float3 Position;
        public TeamId Team;
        public float Supply;
        public float MaxSupply;
        public short FlowField;
    }

    public struct DroppedWeapon
    {
        public byte Active;
        public byte WeaponId;
        public short Mag;
        public short Reserve;
        public float3 Position;
        public float DropTime;
        public float DespawnTime;
        public int ClaimedBy;
        public int Generation;       // increments on every reuse of the slot (presentation pooling key)
        public int PreviousOwner;
    }

    /// <summary>Strategic knowledge of a team about one 100 m sector (only from what its soldiers perceived).</summary>
    public struct SectorIntel
    {
        public float EnemyEstimate;
        public float LastSeen;
        public float3 LastPos;
    }

    /// <summary>Latest gunshot heard in a coarse noise cell, per team of the shooter.</summary>
    public struct NoiseCell
    {
        public float Time;
        public float3 Position;
        public float Radius;
        public int Source;
    }

    public struct SimEvent
    {
        public SimEventType Type;
        public int A;                // primary soldier
        public int B;                // secondary soldier / item
        public float3 Position;
        public float3 Direction;
        public float Value;
        public byte Param;           // zone / weapon / material
        public byte Param2;
    }

    public struct InteractionRequest
    {
        public byte Type;            // see InteractionType
        public int Target;
    }

    public static class InteractionType
    {
        public const byte None = 0, Pickup = 1, UseCrate = 2, BuddyAidStart = 3, BuddyAidComplete = 4, BuddyAidCancel = 5;
    }

    /// <summary>Everything presentation needs to draw one soldier (written once per simulation tick).</summary>
    public struct SoldierRenderState
    {
        public float3 Position;
        public float Yaw;
        public float AimYaw;
        public float AimPitch;
        public float3 Velocity;
        public Stance Stance;
        public float StanceBlend;
        public Stance TargetStance;
        public MoveMode Mode;
        public HealthState Health;
        public TeamId Team;
        public byte WeaponId;
        public ActionState Action;
        public float ActionProgress;
        public TraversalType Traversal;
        public float TraversalT;
        public byte Level;
        public byte RenderTier;
        public byte Ads;             // 0..255
        public byte Firing;          // shot fired this tick
        public float Stamina01;
        public float Breath;
        public float Mobility;
        public uint VisualSeed;
    }

    public struct MatchState
    {
        public float Time;
        public int Tick;
        public byte Ended;
        public TeamId Winner;
        public TeamId PlayerTeam;
        public int PlayerSoldier;     // -1 when the player team is wiped out
        public int TransferCount;
        public float LastTransferTime;
        public int TotalShots;
        public int TotalDeaths;
        public float FirstContactTime;
        public float FirstDeathTime;
        public int PendingFlowField;  // flow field currently being rebuilt incrementally (-1 none)
        public float EndTime;
    }

    /// <summary>Written by presentation every frame; drives LOD priorities (camera, scope, performance pressure).</summary>
    public struct ViewContext
    {
        public byte Valid;
        public float3 CameraPosition;
        public float3 CameraForward;
        public float HalfFovY;        // radians
        public float Aspect;
        public float Zoom;            // 1 = no optic
        public float ScreenHeight;    // pixels
        public float PerfPressure;    // 0 (relaxed) .. 1 (heavy)
    }

    /// <summary>Player soldier state for this tick (the human controls movement/aim; rules stay in the simulation).</summary>
    public struct PlayerInput
    {
        public byte Active;
        public float3 Position;
        public float3 Velocity;
        public float Yaw;
        public float AimYaw;
        public float AimPitch;
        public Stance Stance;
        public MoveMode Mode;
        public byte Level;
        public byte WantAds;
        public TraversalType Traversal;  // traversal performed by the character controller (stamina is charged once)
        public byte RequestReload;
        public byte RequestSelfAid;      // 1 bandage, 2 tourniquet, 3 morphine
        public byte RequestInteract;     // pick up / crate / buddy aid on the nearest valid target
        public byte RequestHandOver;     // give up an incapacitated soldier to the next one
        public byte RequestSwapWeaponFromCrate; // weapon id + 1 (0 = ammo only)
    }

    public struct BattleStatsBucket
    {
        public int BlueDeaths, RedDeaths, Shots, Hits;
    }
}
