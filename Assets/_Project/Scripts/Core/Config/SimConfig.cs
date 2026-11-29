namespace Attrition.Simulation
{
    /// <summary>
    /// Every gameplay tunable of the simulation, blittable so jobs can read it by value.
    /// Unity authoring: BattleConfigAsset (ScriptableObject) serialises the same fields and bakes into this struct.
    /// </summary>
    [System.Serializable]
    public struct SimConfig
    {
        public BattleRules Battle;
        public StaminaConfig Stamina;
        public MedicalConfig Medical;
        public MoraleConfig Morale;
        public PerceptionConfig Perception;
        public AiConfig Ai;
        public LodConfig Lod;
        public MovementConfig Movement;

        public static SimConfig CreateDefault()
        {
            return new SimConfig
            {
                Battle = BattleRules.Default(),
                Stamina = StaminaConfig.Default(),
                Medical = MedicalConfig.Default(),
                Morale = MoraleConfig.Default(),
                Perception = PerceptionConfig.Default(),
                Ai = AiConfig.Default(),
                Lod = LodConfig.Default(),
                Movement = MovementConfig.Default(),
            };
        }
    }

    [System.Serializable]
    public struct BattleRules
    {
        public int SoldiersPerTeam;          // 250
        public int SquadSize;                // 10
        public float TickRate;               // fixed simulation rate (Hz)
        public float DroppedWeaponLifetime;  // 60 s after the owner fell
        public int MaxDroppedWeapons;
        public int MaxProjectiles;
        public float CommanderInterval;      // s between strategic re-evaluations
        public bool AllowHandOverWhenIncapacitated;
        public uint Seed;

        public static BattleRules Default() => new BattleRules
        {
            SoldiersPerTeam = 250,
            SquadSize = 10,
            TickRate = 30f,
            DroppedWeaponLifetime = 60f,
            MaxDroppedWeapons = 512,
            MaxProjectiles = 4096,
            CommanderInterval = 3f,
            AllowHandOverWhenIncapacitated = true,
            Seed = 12345u,
        };
    }

    [System.Serializable]
    public struct MovementConfig
    {
        public float WalkSpeed, RunSpeed, SprintSpeed, CrouchSpeed, CrawlSpeed;
        public float Acceleration;           // m/s^2 (inertia)
        public float Deceleration;
        public float TurnRateDeg;            // body turn rate
        public float WaterSpeedMul, RoughSpeedMul;
        public float VaultDuration, ClimbDuration, LadderDuration, StairsDuration, DropDuration;
        public float SeparationRadius;
        public float StanceChangeTime;

        public static MovementConfig Default() => new MovementConfig
        {
            WalkSpeed = 1.55f, RunSpeed = 3.6f, SprintSpeed = 5.9f, CrouchSpeed = 1.25f, CrawlSpeed = 0.45f,
            Acceleration = 7.5f, Deceleration = 10f, TurnRateDeg = 360f,
            WaterSpeedMul = 0.45f, RoughSpeedMul = 0.8f,
            VaultDuration = 0.9f, ClimbDuration = 2.4f, LadderDuration = 3.6f, StairsDuration = 2.2f, DropDuration = 0.8f,
            SeparationRadius = 0.9f, StanceChangeTime = 0.45f,
        };
    }

    [System.Serializable]
    public struct StaminaConfig
    {
        public float Max;
        // drain per second by activity
        public float DrainWalk, DrainRun, DrainSprint, DrainCrouchWalk, DrainCrawl, DrainClimb;
        // one-off costs
        public float CostJump, CostVault, CostClimb, CostLadder;
        // recovery per second (scaled by sqrt(1 - s/max) so it tapers near full)
        public float RecoverRest, RecoverWalk, RecoverCrouchIdle, RecoverProne;
        public float RecoveryDelay;           // s without heavy effort before recovery starts
        public float BaseLoad;                // kg of gear every soldier carries (excluding weapon)
        public float LoadDrainPerKg;          // drain multiplier increase per kg above reference
        public float ReferenceLoad;
        public float FatigueGain;             // long-term fatigue gained per stamina point spent
        public float FatigueRecovery;         // per second while resting
        public float ExhaustedThreshold;      // below: no sprint, heavy breathing
        public float SprintMinimum;           // needed to start sprinting

        public static StaminaConfig Default() => new StaminaConfig
        {
            Max = 100f,
            DrainWalk = 0.35f, DrainRun = 1.05f, DrainSprint = 6.5f, DrainCrouchWalk = 0.7f, DrainCrawl = 2.2f, DrainClimb = 5f,
            CostJump = 7f, CostVault = 9f, CostClimb = 16f, CostLadder = 12f,
            RecoverRest = 7f, RecoverWalk = 1.25f, RecoverCrouchIdle = 6.2f, RecoverProne = 7.5f,
            RecoveryDelay = 1.2f,
            BaseLoad = 14f, LoadDrainPerKg = 0.025f, ReferenceLoad = 17.5f,
            FatigueGain = 0.0009f, FatigueRecovery = 0.0015f,
            ExhaustedThreshold = 22f, SprintMinimum = 15f,
        };
    }

    [System.Serializable]
    public struct MedicalConfig
    {
        public float BloodVolume;            // ml
        public float IncapacitationBloodLoss;
        public float LethalBloodLoss;
        public float ShockPainThreshold;
        public float IncapacitatedDeteriorationPerSec; // shock accumulation while down and untreated
        public float IncapacitatedMaxTime;   // s before an untreated incapacitated soldier dies of shock/trauma
        public float BandageTime, TourniquetTime, MorphineTime, BuddyAidTime, StabiliseRecoverTime;
        public float MedicSpeedMul;
        public float NaturalClotRate;        // fraction of bleed rate lost per second for light wounds
        public float PainDecayPerSec;
        public float MorphineStrength;
        public int DefaultBandages, MedicBandages, DefaultTourniquets, DefaultMorphine;
        public float StabiliseMaxBloodLoss;  // a downed soldier can be stabilised if below this

        public static MedicalConfig Default() => new MedicalConfig
        {
            BloodVolume = 5000f,
            IncapacitationBloodLoss = 1700f,
            LethalBloodLoss = 2600f,
            ShockPainThreshold = 1.15f,
            IncapacitatedDeteriorationPerSec = 1f / 70f,
            IncapacitatedMaxTime = 70f,
            BandageTime = 5.5f, TourniquetTime = 3.8f, MorphineTime = 2.5f, BuddyAidTime = 11f, StabiliseRecoverTime = 6f,
            MedicSpeedMul = 1.6f,
            NaturalClotRate = 0.012f,
            PainDecayPerSec = 0.004f,
            MorphineStrength = 0.55f,
            DefaultBandages = 2, MedicBandages = 7, DefaultTourniquets = 1, DefaultMorphine = 1,
            StabiliseMaxBloodLoss = 2250f,
        };
    }

    [System.Serializable]
    public struct MoraleConfig
    {
        public float StressDecay, StressDecayInCover;
        public float SuppressionStress;      // stress per near miss (scaled by weapon suppression power)
        public float DamageStress;
        public float AllyDeathStress, AllyDeathRadius;
        public float KillConfidence;
        public float FearFromStress, FearDecay;
        public float PanicFearThreshold, PinnedStressThreshold;
        public float MoraleRecovery;

        public static MoraleConfig Default() => new MoraleConfig
        {
            StressDecay = 0.06f, StressDecayInCover = 0.12f,
            SuppressionStress = 0.11f,
            DamageStress = 0.45f,
            AllyDeathStress = 0.12f, AllyDeathRadius = 40f,
            KillConfidence = 0.1f,
            FearFromStress = 0.5f, FearDecay = 0.025f,
            PanicFearThreshold = 0.92f, PinnedStressThreshold = 0.85f,
            MoraleRecovery = 0.01f,
        };
    }

    [System.Serializable]
    public struct PerceptionConfig
    {
        public float MaxVisualRange;         // naked eye / iron sights
        public float OpticRangeBonusPerZoom;
        public float CentralFovDeg, PeripheralFovDeg;
        public float PeripheralFactor;
        public float BaseDetectionRate;      // awareness/s for a standing, still target at 50 m in central vision
        public float DetectionRangeRef;
        public float AwarenessDecay;
        public float FiringVisibilityMul;
        public float MovingVisibilityMul;
        public float VegetationOpacityPerMeter;
        public float ContactForgetTime;      // s until an unseen contact is dropped
        public float HearingRangeFootsteps;
        public float AudioPositionErrorFrac; // position error as a fraction of distance
        public float SquadCalloutDelay;
        public int MaxLosChecksPerUpdate;
        public float NoiseCellSize;

        public static PerceptionConfig Default() => new PerceptionConfig
        {
            MaxVisualRange = 420f,
            OpticRangeBonusPerZoom = 70f,
            CentralFovDeg = 100f, PeripheralFovDeg = 190f,
            PeripheralFactor = 0.3f,
            BaseDetectionRate = 2.2f,
            DetectionRangeRef = 50f,
            AwarenessDecay = 0.35f,
            FiringVisibilityMul = 3.5f,
            MovingVisibilityMul = 1.6f,
            VegetationOpacityPerMeter = 0.12f,
            ContactForgetTime = 40f,
            HearingRangeFootsteps = 22f,
            AudioPositionErrorFrac = 0.12f,
            SquadCalloutDelay = 1.5f,
            MaxLosChecksPerUpdate = 10,
            NoiseCellSize = 50f,
        };
    }

    [System.Serializable]
    public struct AiConfig
    {
        public float CommitmentBonus;
        public float MinIntentTime;
        public float CoverSearchRadius;
        public float BuddyAidSearchRadius;
        public float ScavengeSearchRadius;
        public float ResupplyMaxDistance;
        public float AimTurnRateDeg;         // max aim slew for an average soldier
        public float ReactionTimeMin, ReactionTimeMax;
        public float AimErrorBaseDeg;        // average soldier aim error (sd) at rest
        public float BurstPauseMin, BurstPauseMax;
        public float SquadSlotSpacing;
        public int PathRequestsPerTick;
        public int PathNodeBudget;
        public float StuckReplanTime;
        public float EngageMemoryTime;       // keep "engage" on a lost contact for this long (suppressive fire)

        public static AiConfig Default() => new AiConfig
        {
            CommitmentBonus = 0.12f,
            MinIntentTime = 0.8f,
            CoverSearchRadius = 18f,
            BuddyAidSearchRadius = 28f,
            ScavengeSearchRadius = 30f,
            ResupplyMaxDistance = 260f,
            AimTurnRateDeg = 140f,
            ReactionTimeMin = 0.22f, ReactionTimeMax = 0.75f,
            AimErrorBaseDeg = 0.57f,
            BurstPauseMin = 0.35f, BurstPauseMax = 1.1f,
            SquadSlotSpacing = 9f,
            PathRequestsPerTick = 10,
            PathNodeBudget = 6000,
            StuckReplanTime = 2.5f,
            EngageMemoryTime = 3.5f,
        };
    }

    [System.Serializable]
    public struct LodConfig
    {
        // Distance bands (metres) – initial values, all tunable.
        public float Tier0Distance, Tier1Distance, Tier2Distance;
        public float Hysteresis;             // metres of overlap before demotion
        public float MinTierDwell;           // seconds a tier must be kept
        // AI think intervals per tier (seconds)
        public float Tier0Interval, Tier1Interval, Tier2Interval, Tier3Interval;
        public float PerceptionIntervalMul;  // perception relative to decision interval
        public float OffscreenDistanceMul;   // distance scale when outside the camera frustum
        public float ScopeDistanceMul;       // zoom divides the distance used for render/sim tiers
        public float EngagementCouplingRadius;

        public static LodConfig Default() => new LodConfig
        {
            Tier0Distance = 50f, Tier1Distance = 150f, Tier2Distance = 300f,
            Hysteresis = 12f,
            MinTierDwell = 1.0f,
            Tier0Interval = 1f / 25f, Tier1Interval = 1f / 12f, Tier2Interval = 1f / 4f, Tier3Interval = 1f / 1.5f,
            PerceptionIntervalMul = 1f,
            OffscreenDistanceMul = 1.8f,
            ScopeDistanceMul = 1f,
            EngagementCouplingRadius = 600f,
        };
    }
}
