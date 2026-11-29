using Unity.Collections;

namespace Attrition.Simulation
{
    /// <summary>
    /// Blittable weapon definition used by the simulation (identical rules for player and AI).
    /// Authoring happens in WeaponDefinition ScriptableObjects (Unity) which bake into this struct;
    /// <see cref="WeaponCatalog.CreateDefault"/> provides the shipped v1 tuning.
    /// </summary>
    [System.Serializable]
    public struct WeaponStats
    {
        public byte Id;
        public WeaponClass Class;
        public FireMode FireMode;

        // Ammunition & handling
        public int MagazineSize;
        public int MaxReserve;
        public float RoundsPerMinute;
        public float ReloadTimeTactical;   // magazine still has a round chambered
        public float ReloadTimeEmpty;
        public byte ReloadPerShell;        // 1 = shells loaded one by one (shotgun / bolt stripper)
        public float CycleTime;            // bolt / pump cycle after a shot (0 for auto/semi)
        public float AdsTime;              // seconds to reach full aim-down-sights
        public float SprintToFireTime;
        public float Mass;                 // kg incl. loaded magazine; drives stamina + sway

        // Ballistics
        public float MuzzleVelocity;       // m/s
        public float DragFactor;           // simplified linear velocity loss per 100 m (0..1)
        public float Damage;               // normalised wound energy at the muzzle (rifle 5.56 = 1.0)
        public float Penetration;          // ability to defeat armour / soft cover
        public byte Pellets;               // > 1 for shotguns
        public float PelletSpreadMoa;

        // Accuracy (minutes of angle / degrees)
        public float BaseSpreadMoa;        // mechanical accuracy of weapon + ammo
        public float HipSpreadDeg;         // additional cone when not aiming
        public float MoveSpreadDeg;        // additional cone at full run while aiming
        public float SwayScale;            // multiplier for breathing / fatigue sway

        // Recoil (degrees per shot) and recovery
        public float RecoilVertical;
        public float RecoilHorizontal;
        public float RecoilRecovery;       // deg/s recovered automatically
        public float RecoilFirstShotMul;   // first shot kick multiplier

        // Gameplay envelope
        public float EffectiveRange;       // metres, used by AI suitability and damage falloff
        public float MaxRange;
        public float OpticZoom;            // 1 = iron sights
        public float SoundRadius;          // audible distance of a shot
        public float SuppressionPower;     // stress caused by near misses
        public float MoveSpeedMul;         // carried-weapon speed multiplier
        public float MuzzleSmoke;          // 0..1 smoke emitted on sustained fire (presentation)
    }

    /// <summary>The eight weapons of version 1. Index == WeaponStats.Id.</summary>
    public static class WeaponCatalog
    {
        public const int Count = 8;
        public const byte AR5 = 0, BR7 = 1, SMG9 = 2, CB4 = 3, DMR8 = 4, SR3 = 5, LMG6 = 6, SG12 = 7;

        public static NativeArray<WeaponStats> CreateDefault(Allocator allocator)
        {
            var a = new NativeArray<WeaponStats>(Count, allocator);
            a[AR5] = new WeaponStats
            {
                Id = AR5, Class = WeaponClass.AssaultRifle, FireMode = FireMode.Auto,
                MagazineSize = 30, MaxReserve = 180, RoundsPerMinute = 750, ReloadTimeTactical = 2.4f, ReloadTimeEmpty = 3.1f,
                AdsTime = 0.28f, SprintToFireTime = 0.32f, Mass = 3.6f,
                MuzzleVelocity = 900, DragFactor = 0.11f, Damage = 1.0f, Penetration = 0.55f, Pellets = 1,
                BaseSpreadMoa = 2.0f, HipSpreadDeg = 3.2f, MoveSpreadDeg = 1.6f, SwayScale = 1.0f,
                RecoilVertical = 0.55f, RecoilHorizontal = 0.28f, RecoilRecovery = 7f, RecoilFirstShotMul = 1.5f,
                EffectiveRange = 300, MaxRange = 600, OpticZoom = 1.5f, SoundRadius = 450, SuppressionPower = 0.55f,
                MoveSpeedMul = 0.97f, MuzzleSmoke = 0.3f
            };
            a[BR7] = new WeaponStats
            {
                Id = BR7, Class = WeaponClass.BattleRifle, FireMode = FireMode.Auto,
                MagazineSize = 20, MaxReserve = 120, RoundsPerMinute = 600, ReloadTimeTactical = 2.7f, ReloadTimeEmpty = 3.5f,
                AdsTime = 0.36f, SprintToFireTime = 0.4f, Mass = 4.5f,
                MuzzleVelocity = 830, DragFactor = 0.09f, Damage = 1.45f, Penetration = 0.85f, Pellets = 1,
                BaseSpreadMoa = 1.8f, HipSpreadDeg = 4.0f, MoveSpreadDeg = 2.2f, SwayScale = 1.2f,
                RecoilVertical = 1.05f, RecoilHorizontal = 0.5f, RecoilRecovery = 6f, RecoilFirstShotMul = 1.3f,
                EffectiveRange = 450, MaxRange = 800, OpticZoom = 2f, SoundRadius = 550, SuppressionPower = 0.8f,
                MoveSpeedMul = 0.94f, MuzzleSmoke = 0.45f
            };
            a[SMG9] = new WeaponStats
            {
                Id = SMG9, Class = WeaponClass.Smg, FireMode = FireMode.Auto,
                MagazineSize = 32, MaxReserve = 192, RoundsPerMinute = 850, ReloadTimeTactical = 2.0f, ReloadTimeEmpty = 2.6f,
                AdsTime = 0.2f, SprintToFireTime = 0.22f, Mass = 2.7f,
                MuzzleVelocity = 400, DragFactor = 0.3f, Damage = 0.62f, Penetration = 0.2f, Pellets = 1,
                BaseSpreadMoa = 5.0f, HipSpreadDeg = 2.4f, MoveSpreadDeg = 1.0f, SwayScale = 0.8f,
                RecoilVertical = 0.32f, RecoilHorizontal = 0.24f, RecoilRecovery = 9f, RecoilFirstShotMul = 1.2f,
                EffectiveRange = 70, MaxRange = 200, OpticZoom = 1.25f, SoundRadius = 300, SuppressionPower = 0.3f,
                MoveSpeedMul = 1.0f, MuzzleSmoke = 0.15f
            };
            a[CB4] = new WeaponStats
            {
                Id = CB4, Class = WeaponClass.Carbine, FireMode = FireMode.Auto,
                MagazineSize = 30, MaxReserve = 180, RoundsPerMinute = 800, ReloadTimeTactical = 2.2f, ReloadTimeEmpty = 2.9f,
                AdsTime = 0.23f, SprintToFireTime = 0.27f, Mass = 3.1f,
                MuzzleVelocity = 820, DragFactor = 0.13f, Damage = 0.9f, Penetration = 0.48f, Pellets = 1,
                BaseSpreadMoa = 2.6f, HipSpreadDeg = 2.9f, MoveSpreadDeg = 1.3f, SwayScale = 0.9f,
                RecoilVertical = 0.5f, RecoilHorizontal = 0.3f, RecoilRecovery = 8f, RecoilFirstShotMul = 1.4f,
                EffectiveRange = 200, MaxRange = 450, OpticZoom = 1.5f, SoundRadius = 420, SuppressionPower = 0.5f,
                MoveSpeedMul = 0.99f, MuzzleSmoke = 0.25f
            };
            a[DMR8] = new WeaponStats
            {
                Id = DMR8, Class = WeaponClass.Dmr, FireMode = FireMode.Semi,
                MagazineSize = 10, MaxReserve = 70, RoundsPerMinute = 240, ReloadTimeTactical = 2.8f, ReloadTimeEmpty = 3.4f,
                AdsTime = 0.42f, SprintToFireTime = 0.45f, Mass = 5.0f,
                MuzzleVelocity = 850, DragFactor = 0.08f, Damage = 1.5f, Penetration = 0.85f, Pellets = 1,
                BaseSpreadMoa = 1.0f, HipSpreadDeg = 5.0f, MoveSpreadDeg = 2.8f, SwayScale = 1.25f,
                RecoilVertical = 1.6f, RecoilHorizontal = 0.45f, RecoilRecovery = 5f, RecoilFirstShotMul = 1.0f,
                EffectiveRange = 600, MaxRange = 900, OpticZoom = 4f, SoundRadius = 560, SuppressionPower = 0.75f,
                MoveSpeedMul = 0.93f, MuzzleSmoke = 0.35f
            };
            a[SR3] = new WeaponStats
            {
                Id = SR3, Class = WeaponClass.Sniper, FireMode = FireMode.Bolt,
                MagazineSize = 5, MaxReserve = 35, RoundsPerMinute = 50, ReloadTimeTactical = 3.6f, ReloadTimeEmpty = 4.2f, CycleTime = 1.15f,
                AdsTime = 0.6f, SprintToFireTime = 0.6f, Mass = 6.8f,
                MuzzleVelocity = 900, DragFactor = 0.05f, Damage = 2.6f, Penetration = 1.0f, Pellets = 1,
                BaseSpreadMoa = 0.6f, HipSpreadDeg = 7.0f, MoveSpreadDeg = 4.0f, SwayScale = 1.4f,
                RecoilVertical = 3.2f, RecoilHorizontal = 0.6f, RecoilRecovery = 4f, RecoilFirstShotMul = 1.0f,
                EffectiveRange = 900, MaxRange = 1300, OpticZoom = 8f, SoundRadius = 700, SuppressionPower = 1.0f,
                MoveSpeedMul = 0.9f, MuzzleSmoke = 0.5f
            };
            a[LMG6] = new WeaponStats
            {
                Id = LMG6, Class = WeaponClass.Lmg, FireMode = FireMode.Auto,
                MagazineSize = 100, MaxReserve = 200, RoundsPerMinute = 700, ReloadTimeTactical = 6.5f, ReloadTimeEmpty = 7.5f,
                AdsTime = 0.55f, SprintToFireTime = 0.6f, Mass = 8.2f,
                MuzzleVelocity = 910, DragFactor = 0.11f, Damage = 1.0f, Penetration = 0.6f, Pellets = 1,
                BaseSpreadMoa = 3.5f, HipSpreadDeg = 5.5f, MoveSpreadDeg = 3.5f, SwayScale = 1.5f,
                RecoilVertical = 0.62f, RecoilHorizontal = 0.42f, RecoilRecovery = 6f, RecoilFirstShotMul = 1.6f,
                EffectiveRange = 400, MaxRange = 800, OpticZoom = 1.75f, SoundRadius = 500, SuppressionPower = 0.9f,
                MoveSpeedMul = 0.86f, MuzzleSmoke = 0.6f
            };
            a[SG12] = new WeaponStats
            {
                Id = SG12, Class = WeaponClass.Shotgun, FireMode = FireMode.Pump,
                MagazineSize = 7, MaxReserve = 35, RoundsPerMinute = 70, ReloadTimeTactical = 0.55f, ReloadTimeEmpty = 0.55f, ReloadPerShell = 1, CycleTime = 0.75f,
                AdsTime = 0.3f, SprintToFireTime = 0.35f, Mass = 3.7f,
                MuzzleVelocity = 400, DragFactor = 0.45f, Damage = 0.42f, Penetration = 0.15f, Pellets = 9, PelletSpreadMoa = 180f,
                BaseSpreadMoa = 6f, HipSpreadDeg = 2.0f, MoveSpreadDeg = 1.0f, SwayScale = 1.0f,
                RecoilVertical = 2.4f, RecoilHorizontal = 0.8f, RecoilRecovery = 6f, RecoilFirstShotMul = 1.0f,
                EffectiveRange = 30, MaxRange = 80, OpticZoom = 1.1f, SoundRadius = 380, SuppressionPower = 0.6f,
                MoveSpeedMul = 0.97f, MuzzleSmoke = 0.55f
            };
            return a;
        }

        /// <summary>Damage multiplier vs distance (velocity loss): 1 at muzzle, decreases with drag.</summary>
        public static float EnergyAt(in WeaponStats w, float distance)
        {
            float v = 1f - w.DragFactor * (distance / 100f);
            v = v < 0.15f ? 0.15f : v;
            return v * v;
        }
    }
}
