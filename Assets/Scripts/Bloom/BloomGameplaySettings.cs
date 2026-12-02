using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Serialization;

namespace Bloom
{
    [CreateAssetMenu(fileName = "Bloom Gameplay Settings", menuName = "Bloom/Gameplay Settings")]
    public sealed class BloomGameplaySettings : ScriptableObject
    {
        [SerializeField] private StreetMovement street = new();
        [SerializeField] private SideMovement side = new();
        [SerializeField] private DashMovement dash = new();
        [SerializeField] private CombatTuning combat = new();
        [SerializeField] private FuelTuning fuel = new();
        [SerializeField] private SupplyTuning supply = new();
        [SerializeField] private BackpackTuning backpack = new();

        private static BloomGameplaySettings defaults;

        internal StreetMovement Street => street ??= new StreetMovement();
        internal SideMovement Side => side ??= new SideMovement();
        internal DashMovement Dash => dash ??= new DashMovement();
        internal CombatTuning Combat => combat ??= new CombatTuning();
        internal FuelTuning Fuel => fuel ??= new FuelTuning();
        internal SupplyTuning Supply => supply ??= new SupplyTuning();
        internal BackpackTuning Backpack => backpack ??= new BackpackTuning();

        internal static BloomGameplaySettings Resolve(BloomGameplaySettings supplied)
        {
            if (supplied != null)
                return supplied;
            if (defaults == null)
            {
                defaults = CreateInstance<BloomGameplaySettings>();
                defaults.hideFlags = HideFlags.HideAndDontSave;
            }
            return defaults;
        }

        private static float Bounded(float value, float min, float max)
        {
            return float.IsNaN(value) ? min : Mathf.Clamp(value, min, max);
        }

        [Serializable]
        internal sealed class StreetMovement
        {
            [SerializeField, Range(1f, 16f)] private float runSpeed = 7f;
            [SerializeField, Range(1f, 120f)] private float runAcceleration = 41f;
            [SerializeField, Range(1f, 120f)] private float braking = 34f;
            [SerializeField, Range(.1f, 3f)] private float roofClearanceTime = .70f;
            [SerializeField, Range(0f, 30f)] private float swingCoastDrag = 2.7f;
            [SerializeField] private GrappleTuning grapple = new(16f, 13.5f, 24f, .72f, 22f, 1.20f);

            internal float RunSpeed => Bounded(runSpeed, 1f, 16f);
            internal float RunAcceleration => Bounded(runAcceleration, 1f, 120f);
            internal float Braking => Bounded(braking, 1f, 120f);
            internal float RoofClearanceTime => Bounded(roofClearanceTime, .1f, 3f);
            internal float SwingCoastDrag => Bounded(swingCoastDrag, 0f, 30f);
            internal GrappleTuning Grapple => grapple ??= new GrappleTuning(16f, 13.5f, 24f, .72f, 22f, 1.20f);
        }

        [Serializable]
        internal sealed class SideMovement
        {
            [SerializeField, Range(1f, 16f)] private float runSpeed = 7f;
            [SerializeField, Range(1f, 120f)] private float runAcceleration = 43f;
            [SerializeField, Range(1f, 120f)] private float braking = 40f;
            [SerializeField, Range(1f, 50f)] private float gravity = 18.5f;
            [SerializeField, Range(2f, 20f)] private float hopSpeed = 10.4f;
            [SerializeField] private GrappleTuning grapple = new(10.5f, 8.5f, 18f, .65f, 20f, 1.05f);

            internal float RunSpeed => Bounded(runSpeed, 1f, 16f);
            internal float RunAcceleration => Bounded(runAcceleration, 1f, 120f);
            internal float Braking => Bounded(braking, 1f, 120f);
            internal float Gravity => Bounded(gravity, 1f, 50f);
            internal float HopSpeed => Bounded(hopSpeed, 2f, 20f);
            internal GrappleTuning Grapple => grapple ??= new GrappleTuning(10.5f, 8.5f, 18f, .65f, 20f, 1.05f);
        }

        [Serializable]
        internal sealed class GrappleTuning
        {
            [SerializeField, Range(2f, 32f)] private float reach;
            [SerializeField, Range(0f, 60f)] private float initialThrust;
            [SerializeField, Range(0f, 75f)] private float fullHoldThrust;
            [SerializeField, Range(.05f, 3f)] private float thrustRampTime;
            [SerializeField, Range(4f, 24f)] private float speedLimit;
            [SerializeField, Range(.4f, 3f)] private float maximumCarryTime;
            [SerializeField, Range(0f, 30f)] private float directionalThrust = 9f;
            [SerializeField, Range(0f, 12f)] private float reelSpeed = 5.5f;
            [SerializeField, Range(10f, 90f)] private float shotSpeed = 48f;
            [SerializeField, Range(.12f, .75f)] private float latchRadius = .42f;

            internal GrappleTuning(float reach, float initialThrust, float fullHoldThrust, float thrustRampTime,
                float speedLimit, float maximumCarryTime)
            {
                this.reach = reach;
                this.initialThrust = initialThrust;
                this.fullHoldThrust = fullHoldThrust;
                this.thrustRampTime = thrustRampTime;
                this.speedLimit = speedLimit;
                this.maximumCarryTime = maximumCarryTime;
            }

            internal float Reach => Bounded(reach, 2f, 32f);
            internal float InitialThrust => Bounded(initialThrust, 0f, 60f);
            internal float FullHoldThrust => Bounded(fullHoldThrust, InitialThrust, 75f);
            internal float ThrustRampTime => Bounded(thrustRampTime, .05f, 3f);
            internal float SpeedLimit => Bounded(speedLimit, 4f, 24f);
            internal float MaximumCarryTime => Bounded(maximumCarryTime, .4f, 3f);
            internal float DirectionalThrust => Bounded(directionalThrust, 0f, 30f);
            internal float ReelSpeed => Bounded(reelSpeed, 0f, 12f);
            internal float ShotSpeed => Bounded(shotSpeed > 0f ? shotSpeed : 48f, 10f, 90f);
            internal float LatchRadius => Bounded(latchRadius > 0f ? latchRadius : .42f, .12f, .75f);
        }

        [Serializable]
        internal sealed class DashMovement
        {
            internal const int StaminaLimit = 3;
            [SerializeField, Range(3f, 24f)] private float launchSpeed = 16.5f;
            [SerializeField, Range(3f, 24f)] private float maximumSpeed = 22f;
            [SerializeField, Range(.04f, .55f)] private float duration = .145f;
            [SerializeField, Range(.12f, 4f)] private float cooldown = .72f;
            [SerializeField, Range(0f, .9f)] private float invulnerability = .21f;
            [FormerlySerializedAs("maximumStamina"), SerializeField, Range(1, StaminaLimit)]
            private int startingStamina = 1;
            [SerializeField, Range(0f, 3f)] private float staminaRechargeDelay = .9f;
            [SerializeField, Range(.2f, 5f)] private float staminaPerSecond = 1f;

            internal float LaunchSpeed => Bounded(launchSpeed, 3f, 24f);
            internal float MaximumSpeed => Bounded(maximumSpeed, LaunchSpeed, 24f);
            internal float Duration => Bounded(duration, .04f, .55f);
            internal float Cooldown => Bounded(cooldown, Mathf.Max(.12f, Duration), 4f);
            internal float Invulnerability => Bounded(invulnerability, 0f, .9f);
            internal int StartingStamina => Mathf.Clamp(startingStamina, 1, StaminaLimit);
            internal float StaminaRechargeDelay => Bounded(staminaRechargeDelay, 0f, 3f);
            internal float StaminaPerSecond => Bounded(staminaPerSecond, .2f, 5f);
        }

        [Serializable]
        internal sealed class CombatTuning
        {
            internal const int HeartLimit = 5;
            internal const float ShotgunRange = 6.2f;

            [Header("Enemies")]
            [SerializeField, Range(.25f, 4f)] private float spawnIntervalMultiplier = 1f;
            [SerializeField, Range(0f, 30f)] private float townOpeningDelay = 2.65f;
            [SerializeField, Range(0f, 30f)] private float wardenArrivalDelay = 1.82f;
            [SerializeField, Range(1, 24)] private int maximumEnemies = 14;
            [SerializeField, Range(1, 30)] private int regularHealth = 3;
            [SerializeField, Range(1, 60)] private int eliteHealth = 6;
            [SerializeField, Range(1, 200)] private int wardenHealth = 38;

            [Header("Player Level")]
            [SerializeField, Range(4, 60)] private int startingLevelExperience = 18;
            [SerializeField, Range(1.1f, 2f)] private float levelExperienceGrowth = 1.6f;
            [SerializeField, Range(60, 5000)] private int maximumLevelExperience = 1200;

            [Header("Threat and Crosswind Waves")]
            [SerializeField, Range(4, 40), Tooltip("Enemy kills required for each new threat tier.")]
            private int killsPerThreat = 8;
            [SerializeField, Range(.25f, 2f)] private float townSpawnIntervalMultiplier = .78f;
            [SerializeField, Range(0, 12), Tooltip("Extra slots above Maximum Enemies during the first four town threat tiers.")]
            private int townExtraEnemies = 8;
            [FormerlySerializedAs("townWaveGrowthPerLevel"), SerializeField, Range(1f, 1.65f)]
            private float townWaveGrowthPerThreat = 1.20f;
            [SerializeField, Range(1, 12), Tooltip("Additional enemy slots per threat tier after tier 4.")]
            private int townEnemiesPerLateTier = 5;
            [SerializeField, Range(24, 160), Tooltip("Maximum number of enemies Crosswind can simulate at once.")]
            private int townMaximumActiveEnemies = 96;
            [SerializeField, Range(.2f, .55f), Tooltip("Fastest interval between town spawns, reached at threat 26.")]
            private float townLateSpawnInterval = .25f;
            [SerializeField, Range(0f, .10f)] private float enemySizePerThreat = .05f;
            [SerializeField, Range(0f, .25f)] private float enemyAttackRatePerThreat = .10f;

            [Header("Drones")]
            [SerializeField, Range(1, 30)] private int droneHealth = 2;
            [SerializeField, Range(2f, 28f)] private float droneSightRange = 16f;
            [SerializeField, Range(1f, 24f)] private float droneAttackRange = 13f;
            [SerializeField, Range(.5f, 5f)] private float droneShotRecovery = 2.25f;
            [SerializeField, Range(.2f, 2f)] private float explosiveDroneFuse = .62f;
            [SerializeField, Range(.8f, 5f)] private float explosiveDroneBlastRadius = 2.6f;

            [Header("Grapple")]
            [SerializeField, Range(0, 30), Tooltip("Damage to the first enemy touched by a flying hook. Set to 0 to disable.")]
            private int hookDamage = 1;

            [Header("Suit")]
            [SerializeField, Range(1, HeartLimit)] private int startingHearts = 3;
            [SerializeField, Range(0, HeartLimit), Tooltip("Hearts restored on a level-up.")]
            private int levelUpHearts = 1;
            [SerializeField, Range(.1f, 4f)] private float hitProtectionTime = 1f;

            [Header("Swing Momentum")]
            [FormerlySerializedAs("swingMeleeSpeed"), SerializeField, Range(.5f, 20f)] private float swingTravelSpeed = 3.5f;
            [SerializeField, Range(1, 30), Tooltip("Swing impact damage against elites and the Warden.")]
            private int swingImpactDamage = 2;

            [Header("Melee")]
            [SerializeField, Range(.2f, 8f)] private float lightReach = 2.65f;
            [SerializeField, Range(.2f, 8f)] private float heavyReach = 2.25f;
            [SerializeField, Range(1, 30)] private int lightDamage = 1;
            [SerializeField, Range(1, 30)] private int heavyDamage = 2;
            [SerializeField, Range(.08f, 3f)] private float lightRecovery = .38f;
            [SerializeField, Range(.08f, 3f)] private float heavyRecovery = .56f;
            [SerializeField, Range(10f, 125f)] private float meleeHalfArcDegrees = 75f;

            [Header("Crowbar")]
            [SerializeField, Range(.2f, 8f)] private float crowbarReach = 2.92f;
            [SerializeField, Range(1, 30)] private int crowbarDamage = 3;
            [SerializeField, Range(.08f, 3f)] private float crowbarRecovery = .26f;
            [SerializeField, Range(10f, 125f)] private float crowbarHalfArc = 42f;

            [Header("Fire Axe")]
            [SerializeField, Range(.2f, 8f)] private float fireAxeReach = 3.05f;
            [SerializeField, Range(1, 30)] private int fireAxeDamage = 5;
            [SerializeField, Range(.08f, 3f)] private float fireAxeRecovery = .70f;
            [SerializeField, Range(10f, 125f)] private float fireAxeHalfArc = 100f;

            [Header("Shotgun")]
            [SerializeField, Range(1, 12)] private int shotgunCapacity = 2;
            [SerializeField, Range(1, 30)] private int shotgunCenterPelletDamage = 3;
            [SerializeField, Range(.15f, 3f)] private float shotgunInterval = .75f;
            [SerializeField, Range(.15f, 3f)] private float shotgunRankTwoInterval = .62f;
            [SerializeField, Range(.25f, 6f)] private float shotgunReload = 1.7f;
            [SerializeField, Range(.25f, 6f)] private float shotgunRankTwoReload = 1.4f;

            [Header("Pistol")]
            [SerializeField, Range(1, 12)] private int pistolCapacity = 6;
            [SerializeField, Range(1, 30)] private int pistolDamage = 3;
            [SerializeField, Range(1f, 20f)] private float pistolRange = 7.6f;
            [SerializeField, Range(.15f, 3f)] private float pistolInterval = .48f;
            [SerializeField, Range(.25f, 6f)] private float pistolReload = 1.25f;

            [Header("AK")]
            [SerializeField, Range(1, 12)] private int carbineCapacity = 8;
            [SerializeField, Range(1, 30)] private int carbineDamage = 3;
            [SerializeField, Range(1f, 20f)] private float carbineRange = 10.2f;
            [SerializeField, Range(.15f, 3f)] private float carbineInterval = .18f;
            [SerializeField, Range(.25f, 6f)] private float carbineReload = 1.65f;

            internal float SpawnIntervalMultiplier => Bounded(spawnIntervalMultiplier, .25f, 4f);
            internal float TownOpeningDelay => Bounded(townOpeningDelay, 0f, 30f);
            internal float WardenArrivalDelay => Bounded(wardenArrivalDelay, 0f, 30f);
            internal int MaximumEnemies => Mathf.Clamp(maximumEnemies, 1, 24);
            internal int RegularHealth => Mathf.Clamp(regularHealth, 1, 30);
            internal int DroneHealth => Mathf.Clamp(droneHealth, 1, 30);
            internal int EliteHealth => Mathf.Clamp(eliteHealth, 1, 60);
            internal int WardenHealth => Mathf.Clamp(wardenHealth, 1, 200);
            internal int ExperienceRequired(int level)
            {
                int start = Mathf.Clamp(startingLevelExperience, 4, 60);
                float growth = Bounded(levelExperienceGrowth, 1.1f, 2f);
                int cap = Mathf.Clamp(maximumLevelExperience, 60, 5000);
                return Mathf.CeilToInt(Mathf.Min(cap, start * Mathf.Pow(growth, Mathf.Max(0, level - 1))));
            }
            internal int KillsPerThreat => Mathf.Clamp(killsPerThreat, 4, 40);
            internal float TownSpawnIntervalMultiplier => Bounded(townSpawnIntervalMultiplier, .25f, 2f);
            internal float TownEnemyBudget(int threat)
            {
                int openingSlots = Mathf.Min(24, MaximumEnemies + Mathf.Clamp(townExtraEnemies, 0, 12));
                float lateTiers = Mathf.Max(0, threat - 4);
                float slots = openingSlots + lateTiers * Mathf.Clamp(townEnemiesPerLateTier, 1, 12);
                return Mathf.Min(slots, Mathf.Clamp(townMaximumActiveEnemies, 24, 160));
            }

            internal float TownMinimumSpawnInterval(int threat) =>
                Mathf.Lerp(.55f, Bounded(townLateSpawnInterval, .2f, .55f), (threat - 8) / 18f);

            internal float TownWaveGrowthPerThreat => Bounded(townWaveGrowthPerThreat, 1f, 1.65f);
            // Keep street collisions and attack timings usable in long runs.
            internal float EnemySizeFactor(int threat) => Mathf.Min(1.7f, 1f + (threat - 1) * Bounded(enemySizePerThreat, 0f, .10f));
            internal float EnemyAttackRate(int threat) => Mathf.Min(3f, 1f + (threat - 1) * Bounded(enemyAttackRatePerThreat, 0f, .25f));
            internal float DroneSightRange => Bounded(droneSightRange, 2f, 28f);
            internal float DroneAttackRange => Mathf.Min(DroneSightRange, Bounded(droneAttackRange, 1f, 24f));
            internal float DroneShotRecovery => Bounded(droneShotRecovery, .5f, 5f);
            internal float ExplosiveDroneFuse => Bounded(explosiveDroneFuse, .2f, 2f);
            internal float ExplosiveDroneBlastRadius => Bounded(explosiveDroneBlastRadius, .8f, 5f);
            internal int HookDamage => Mathf.Clamp(hookDamage, 0, 30);
            internal int StartingHearts => Mathf.Clamp(startingHearts, 1, HeartLimit);
            internal int StandardRecovery => Mathf.Clamp(levelUpHearts, 0, HeartLimit);
            internal float HitProtectionTime => Bounded(hitProtectionTime, .1f, 4f);
            internal float SwingTravelSpeed => Bounded(swingTravelSpeed, .5f, 20f);
            internal int SwingImpactDamage => Mathf.Clamp(swingImpactDamage, 1, 30);
            internal float LightReach => Bounded(lightReach, .2f, 8f);
            internal float HeavyReach => Bounded(heavyReach, .2f, 8f);
            internal int LightDamage => Mathf.Clamp(lightDamage, 1, 30);
            internal int HeavyDamage => Mathf.Clamp(heavyDamage, 1, 30);
            internal float LightRecovery => Bounded(lightRecovery, .08f, 3f);
            internal float HeavyRecovery => Bounded(heavyRecovery, .08f, 3f);
            internal (float Reach, int Damage, float Recovery, float HalfArc) MeleeStats(BloomItem? weapon, bool heavyHammer) =>
                weapon switch
                {
                    BloomItem.Crowbar => (Bounded(crowbarReach, .2f, 8f), Mathf.Clamp(crowbarDamage, 1, 30),
                        Bounded(crowbarRecovery, .08f, 3f), Bounded(crowbarHalfArc, 10f, 125f)),
                    BloomItem.FireAxe => (Bounded(fireAxeReach, .2f, 8f), Mathf.Clamp(fireAxeDamage, 1, 30),
                        Bounded(fireAxeRecovery, .08f, 3f), Bounded(fireAxeHalfArc, 10f, 125f)),
                    _ => (heavyHammer ? HeavyReach : LightReach, heavyHammer ? HeavyDamage : LightDamage,
                        heavyHammer ? HeavyRecovery : LightRecovery, Bounded(meleeHalfArcDegrees, 10f, 125f))
                };
            internal int ShotgunCapacity => Mathf.Clamp(shotgunCapacity, 1, 12);
            internal int ShotgunCenterPelletDamage => Mathf.Clamp(shotgunCenterPelletDamage, 1, 30);
            internal float ShotgunInterval(int rank) => Bounded(rank > 1 ? shotgunRankTwoInterval : shotgunInterval, .15f, 3f);
            internal float ShotgunReload(int rank) => Bounded(rank > 1 ? shotgunRankTwoReload : shotgunReload, .25f, 6f);

            internal (int Capacity, int Damage, float Range, float Interval, float Reload) RangedStats(BloomItem weapon, int rank) =>
                weapon switch
                {
                    BloomItem.Pistol => (Mathf.Clamp(pistolCapacity, 1, 12), Mathf.Clamp(pistolDamage, 1, 30),
                        Bounded(pistolRange, 1f, 20f), Bounded(pistolInterval, .15f, 3f), Bounded(pistolReload, .25f, 6f)),
                    BloomItem.Carbine => (Mathf.Clamp(carbineCapacity, 1, 12), Mathf.Clamp(carbineDamage, 1, 30),
                        Bounded(carbineRange, 1f, 20f), Bounded(carbineInterval, .15f, 3f), Bounded(carbineReload, .25f, 6f)),
                    _ => (ShotgunCapacity, ShotgunCenterPelletDamage, ShotgunRange, ShotgunInterval(rank), ShotgunReload(rank))
                };

        }

        [Serializable]
        internal sealed class SupplyTuning
        {
            [SerializeField, Range(1, 4), Tooltip("Maximum number of active town chests selected from the authored sites per run.")]
            private int maximumTownChests = 4;
            [SerializeField, Range(0f, 1f), Tooltip("Chance for gear instead of a repair kit in the common town chest.")]
            private float commonChestGearChance = .15f;
            [SerializeField, Range(0f, 1f), Tooltip("Chance for gear instead of a repair kit in the supply chest.")]
            private float supplyChestGearChance = .45f;
            [SerializeField, Range(0f, 1f), Tooltip("Chance for gear instead of a repair kit in a level-up airdrop.")]
            private float airdropGearChance = .25f;

            internal int MaximumTownChests => Mathf.Clamp(maximumTownChests, 1, 4);
            internal float CommonChestGearChance => Bounded(commonChestGearChance, 0f, 1f);
            internal float SupplyChestGearChance => Bounded(supplyChestGearChance, 0f, 1f);
            internal float AirdropGearChance => Bounded(airdropGearChance, 0f, 1f);
        }

        [Serializable]
        internal sealed class BackpackTuning
        {
            private static readonly ModuleTuning DefaultReel = new(.12f, .06f,
                new Vector2Int(0, 0), new Vector2Int(1, 0), new Vector2Int(0, 1), new Vector2Int(1, 1));
            private static readonly ModuleTuning DefaultCoil = new(.15f, .07f,
                new Vector2Int(0, 0), new Vector2Int(0, 1), new Vector2Int(1, 1));
            private static readonly ModuleTuning DefaultCapacitor = new(.12f, .06f,
                new Vector2Int(0, 0), new Vector2Int(1, 0), new Vector2Int(2, 0));
            private static readonly Vector2Int[] DefaultShotgun = { Vector2Int.zero, Vector2Int.right };
            private static readonly Vector2Int[] DefaultCrowbar = { Vector2Int.zero, Vector2Int.right };
            private static readonly Vector2Int[] DefaultFireAxe =
            {
                Vector2Int.zero, Vector2Int.up, Vector2Int.one
            };
            private static readonly Vector2Int[] DefaultPistol = { Vector2Int.zero };
            private static readonly Vector2Int[] DefaultCarbine =
            {
                Vector2Int.zero, Vector2Int.right, new Vector2Int(2, 0)
            };
            private static readonly Vector2Int[] DefaultPouch =
            {
                new Vector2Int(0, 0), new Vector2Int(0, 1), new Vector2Int(1, 1)
            };
            private static readonly Vector2Int[] DefaultSquarePouch =
            {
                Vector2Int.zero, Vector2Int.right, Vector2Int.up, Vector2Int.one
            };
            private static readonly Vector2Int[] DefaultStripPouch =
            {
                Vector2Int.zero, Vector2Int.up, new Vector2Int(0, 2)
            };
            private static readonly Vector2Int[] DefaultTeePouch =
            {
                Vector2Int.zero, Vector2Int.right, new Vector2Int(2, 0), Vector2Int.one
            };

            [Header("Grid")]
            [SerializeField, Range(2, 8)] private int startingColumns = 3;
            [SerializeField, Range(2, 6)] private int rows = 3;

            [Header("Pouches")]
            [SerializeField, Range(3, 8)] private int maximumColumns = 5;
            [SerializeField, Range(2, 6)] private int maximumRows = 5;
            [SerializeField, Range(1, 4)] private int maximumPouches = 3;
            [SerializeField, Tooltip("Connected cells added by the corner patch. X goes right and Y goes down.")]
            private Vector2Int[] pouchCells = (Vector2Int[])DefaultPouch.Clone();
            [SerializeField, Tooltip("Connected cells added by the square patch. X goes right and Y goes down.")]
            private Vector2Int[] squarePatchCells = (Vector2Int[])DefaultSquarePouch.Clone();
            [SerializeField, Tooltip("Connected cells added by the strip patch. X goes right and Y goes down.")]
            private Vector2Int[] stripPatchCells = (Vector2Int[])DefaultStripPouch.Clone();
            [SerializeField, Tooltip("Connected cells added by the T patch. X goes right and Y goes down.")]
            private Vector2Int[] teePatchCells = (Vector2Int[])DefaultTeePouch.Clone();

            [Header("Modules")]
            [SerializeField] private ModuleTuning reel = DefaultReel.Copy();
            [SerializeField] private ModuleTuning coil = DefaultCoil.Copy();
            [SerializeField] private ModuleTuning capacitor = DefaultCapacitor.Copy();
            [Header("Weapons")]
            [SerializeField, Tooltip("Cells occupied by the packed shotgun. X goes right and Y goes down.")]
            private Vector2Int[] shotgunCells = (Vector2Int[])DefaultShotgun.Clone();
            [SerializeField, Range(1, 2), Tooltip("Hands occupied while the shotgun is packed.")]
            private int shotgunHands = 2;
            [SerializeField, Tooltip("Cells occupied by the packed crowbar. X goes right and Y goes down.")]
            private Vector2Int[] crowbarCells = (Vector2Int[])DefaultCrowbar.Clone();
            [SerializeField, Tooltip("Cells occupied by the packed fire axe. X goes right and Y goes down.")]
            private Vector2Int[] fireAxeCells = (Vector2Int[])DefaultFireAxe.Clone();
            [SerializeField, Tooltip("Cells occupied by the packed pistol. X goes right and Y goes down.")]
            private Vector2Int[] pistolCells = (Vector2Int[])DefaultPistol.Clone();
            [SerializeField, Tooltip("Cells occupied by the packed carbine. X goes right and Y goes down.")]
            private Vector2Int[] carbineCells = (Vector2Int[])DefaultCarbine.Clone();

            internal int StartingColumns => Mathf.Clamp(startingColumns > 0 ? startingColumns : 3, 2, 8);
            internal int MaximumColumns => Mathf.Clamp(maximumColumns > 0 ? maximumColumns : 5,
                Mathf.Max(3, StartingColumns), 8);
            internal int Rows => Mathf.Clamp(rows > 0 ? rows : 3, 2, 6);
            internal int MaximumRows => Mathf.Clamp(maximumRows > 0 ? maximumRows : 5, Rows, 6);
            internal int MaximumPouches => Mathf.Clamp(maximumPouches > 0 ? maximumPouches : 3, 1, 4);
            internal int ShotgunHands => Mathf.Clamp(shotgunHands > 0 ? shotgunHands : 2, 1, 2);

            internal Vector2Int[] PouchCells(BloomItem item)
            {
                (Vector2Int[] authored, Vector2Int[] fallback) = item switch
                {
                    BloomItem.PouchSquare => (squarePatchCells, DefaultSquarePouch),
                    BloomItem.PouchStrip => (stripPatchCells, DefaultStripPouch),
                    BloomItem.PouchTee => (teePatchCells, DefaultTeePouch),
                    _ => (pouchCells, DefaultPouch)
                };
                Vector2Int[] cells = NormalizeFootprint(authored);
                if (cells == null) return fallback;

                var connected = new HashSet<Vector2Int> { cells[0] };
                int previousCount;
                do
                {
                    previousCount = connected.Count;
                    foreach (Vector2Int cell in cells)
                        if (connected.Contains(cell + Vector2Int.left) || connected.Contains(cell + Vector2Int.right) ||
                            connected.Contains(cell + Vector2Int.up) || connected.Contains(cell + Vector2Int.down))
                            connected.Add(cell);
                } while (connected.Count < cells.Length && connected.Count > previousCount);
                return connected.Count == cells.Length ? cells : fallback;
            }

            internal (Vector2Int[] Cells, float RankBonus, float LinkBonus) Module(BloomItem item)
            {
                if (BloomGear.IsRangedWeapon(item) || item is BloomItem.Crowbar or BloomItem.FireAxe)
                {
                    (Vector2Int[] weaponCells, Vector2Int[] defaultCells) = item switch
                    {
                        BloomItem.Crowbar => (crowbarCells, DefaultCrowbar),
                        BloomItem.FireAxe => (fireAxeCells, DefaultFireAxe),
                        BloomItem.Pistol => (pistolCells, DefaultPistol),
                        BloomItem.Carbine => (carbineCells, DefaultCarbine),
                        _ => (shotgunCells, DefaultShotgun)
                    };
                    return (NormalizeFootprint(weaponCells) ?? defaultCells, 0f, 0f);
                }
                (ModuleTuning source, ModuleTuning fallback) = item switch
                {
                    BloomItem.Reel => (reel, DefaultReel),
                    BloomItem.Coil => (coil, DefaultCoil),
                    BloomItem.Capacitor => (capacitor, DefaultCapacitor),
                    _ => ((ModuleTuning)null, (ModuleTuning)null)
                };
                if (fallback == null) return (Array.Empty<Vector2Int>(), 0f, 0f);
                if (source == null) return (fallback.Cells, fallback.RankBonus, fallback.LinkBonus);
                return (NormalizeFootprint(source.Cells) ?? fallback.Cells,
                    Bonus(source.RankBonus, fallback.RankBonus), Bonus(source.LinkBonus, fallback.LinkBonus));
            }

            private Vector2Int[] NormalizeFootprint(Vector2Int[] cells)
            {
                int width = MaximumColumns;
                int height = MaximumRows;
                if (cells == null || cells.Length == 0 || cells.Length > width * height) return null;

                Vector2Int min = cells[0];
                Vector2Int max = cells[0];
                foreach (Vector2Int cell in cells)
                {
                    min = Vector2Int.Min(min, cell);
                    max = Vector2Int.Max(max, cell);
                }
                long occupiedWidth = (long)max.x - min.x + 1;
                long occupiedHeight = (long)max.y - min.y + 1;
                bool fits = occupiedWidth <= width && occupiedHeight <= height;
                bool rotatedFits = occupiedHeight <= width && occupiedWidth <= height;
                if (!fits && !rotatedFits) return null;

                var unique = new HashSet<Vector2Int>();
                var normalized = new List<Vector2Int>(cells.Length);
                foreach (Vector2Int cell in cells)
                {
                    Vector2Int offset = cell - min;
                    if (unique.Add(offset)) normalized.Add(offset);
                }
                return normalized.ToArray();
            }

            private static float Bonus(float value, float fallback) =>
                float.IsNaN(value) || float.IsInfinity(value) ? fallback : Mathf.Clamp(value, 0f, .5f);

            [Serializable]
            private sealed class ModuleTuning
            {
                [SerializeField, Tooltip("Occupied cells. X goes right and Y goes down. Offsets are shifted to the top-left.")]
                private Vector2Int[] cells;
                [SerializeField, Range(0f, .5f), Tooltip("Effect per rank as a fraction. Capacitor reduces dash cooldown.")]
                private float rankBonus;
                [SerializeField, Range(0f, .5f), Tooltip("One extra effect when an edge touches another packed module.")]
                private float linkBonus;

                internal Vector2Int[] Cells => cells;
                internal float RankBonus => rankBonus;
                internal float LinkBonus => linkBonus;

                internal ModuleTuning(float rankBonus, float linkBonus, params Vector2Int[] cells)
                {
                    this.cells = cells;
                    this.rankBonus = rankBonus;
                    this.linkBonus = linkBonus;
                }

                internal ModuleTuning Copy() => new ModuleTuning(rankBonus, linkBonus, (Vector2Int[])cells.Clone());
            }
        }

        [Serializable]
        internal sealed class FuelTuning
        {
            [Header("Crosswind extraction")]
            [SerializeField, Range(1, 30)] private int extractionQuota = 10;
            [SerializeField, Range(.01f, 1f), Tooltip("Chance for each defeated enemy to drop one unit of fuel.")]
            private float enemyFuelDropChance = .05f;

            [Header("Discovery and collection")]
            [SerializeField, Range(1f, 40f)] private float groundRevealRadius = 11.75f;
            [SerializeField, Range(1f, 50f)] private float aerialRevealRadius = 21f;
            [SerializeField, Range(.2f, 6f)] private float pickupRadius = 1.65f;

            internal int TownQuota => Mathf.Clamp(extractionQuota, 1, 30);
            internal float EnemyFuelDropChance => Bounded(enemyFuelDropChance, .01f, 1f);
            internal float GroundRevealRadius => Bounded(groundRevealRadius, 1f, 40f);
            internal float AerialRevealRadius => Bounded(aerialRevealRadius, GroundRevealRadius, 50f);
            internal float PickupRadius => Bounded(pickupRadius, .2f, 6f);

            internal int Quota(BloomStopKind kind) => kind == BloomStopKind.Warden ? 0 : TownQuota;
        }
    }
}
