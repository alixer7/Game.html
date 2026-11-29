namespace Attrition.Simulation
{
    public enum TeamId : byte { Blue = 0, Red = 1 }

    public enum Stance : byte { Standing = 0, Crouched = 1, Prone = 2 }

    public enum MoveMode : byte { Idle = 0, Walk = 1, Run = 2, Sprint = 3, CrouchWalk = 4, Crawl = 5, Traversal = 6 }

    /// <summary>Discrete health states exposed to gameplay, UI and AI (derived from the physiological model).</summary>
    public enum HealthState : byte
    {
        Healthy = 0,
        LightInjury = 1,
        ModerateInjury = 2,
        SevereInjury = 3,
        Incapacitated = 4,
        UnderTreatment = 5,
        Dead = 6
    }

    public enum BodyZone : byte
    {
        Head = 0, Neck = 1, Thorax = 2, Abdomen = 3, Pelvis = 4,
        LeftArm = 5, RightArm = 6, LeftLeg = 7, RightLeg = 8,
        Count = 9
    }

    public enum WeaponClass : byte { AssaultRifle = 0, BattleRifle = 1, Smg = 2, Carbine = 3, Dmr = 4, Sniper = 5, Lmg = 6, Shotgun = 7 }

    public enum FireMode : byte { Auto = 0, Semi = 1, Bolt = 2, Pump = 3 }

    public enum SurfaceMaterial : byte { None = 0, Earth = 1, Concrete = 2, Brick = 3, Wood = 4, Metal = 5, Sandbag = 6, Rock = 7, Foliage = 8, Water = 9, Flesh = 10 }

    /// <summary>Tactical map cell flags (ushort).</summary>
    public static class CellFlags
    {
        public const ushort Water = 1 << 0;
        public const ushort DeepWater = 1 << 1;
        public const ushort Interior = 1 << 2;      // under a roof: affects audio reverb, rain, visibility from air
        public const ushort Road = 1 << 3;
        public const ushort Rough = 1 << 4;         // rubble / rocks: slower movement, noisy
        public const ushort Platform = 1 << 5;      // the top of span0 is a walkable upper level (roof, upper floor, container top)
        public const ushort Climbable = 1 << 6;     // span0 can be climbed onto / over from adjacent ground
        public const ushort Ladder = 1 << 7;        // explicit ladder between ground and platform
        public const ushort Stairs = 1 << 8;        // explicit stairs between ground and upper floor
        public const ushort Walk0 = 1 << 9;         // derived: ground level walkable
        public const ushort Walk1 = 1 << 10;        // derived: upper level walkable
        public const ushort Vaultable = 1 << 11;    // derived: low obstacle that can be vaulted
        public const ushort Window = 1 << 12;       // authored: wall cell with an opening
        public const ushort Door = 1 << 13;         // authored: wall cell with a doorway
        public const ushort Base = 1 << 14;         // team deployment zone (no gameplay restriction, used by AI/analytics)
    }

    public enum TraversalType : byte { None = 0, Walk = 1, Vault = 2, Climb = 3, Ladder = 4, Stairs = 5, Drop = 6 }

    /// <summary>High level AI intent selected by the utility layer.</summary>
    public enum Intent : byte
    {
        None = 0,
        HoldPosition,
        Advance,
        TakeCover,
        Engage,
        Suppress,
        Reload,
        SelfAid,
        BuddyAid,
        Flank,
        Investigate,
        Retreat,
        Resupply,
        Scavenge,
        Pinned,
        Count
    }

    /// <summary>Low level action currently executed by the soldier (shared by AI and the player).</summary>
    public enum ActionState : byte
    {
        None = 0,
        Reloading = 1,
        Bandaging = 2,
        Tourniquet = 3,
        Morphine = 4,
        TreatingOther = 5,
        UsingCrate = 6,
        PickingUp = 7,
        Traversing = 8,
        SwitchingWeapon = 9
    }

    public enum SquadOrder : byte { Deploy = 0, Advance = 1, Hold = 2, Assault = 3, Defend = 4, FallBack = 5, Sweep = 6, Regroup = 7 }

    public enum SquadRole : byte { Leader = 0, Rifleman = 1, Medic = 2, Marksman = 3, Gunner = 4, Breacher = 5, Sniper = 6 }

    public enum ContactSource : byte { None = 0, Visual = 1, Audio = 2, Squad = 3, Suppression = 4, Damage = 5 }

    public enum SimEventType : byte
    {
        ShotFired = 0,
        BulletImpact = 1,
        SoldierHit = 2,
        SoldierDied = 3,
        SoldierIncapacitated = 4,
        WeaponDropped = 5,
        WeaponDespawned = 6,
        WeaponPickedUp = 7,
        ReloadStarted = 8,
        TreatmentStarted = 9,
        TreatmentFinished = 10,
        CrateUsed = 11,
        ControlTransferred = 12,
        MatchEnded = 13,
        NearMiss = 14,
        Traversal = 15
    }
}
