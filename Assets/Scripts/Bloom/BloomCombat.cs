using System;
using System.Collections.Generic;
using UnityEngine;

namespace Bloom
{
#if UNITY_EDITOR || BLOOM_PLAYTEST
    internal enum BloomTestTarget { Riser, Skimmer, EliteRiser, EliteSkimmer, RangedDrone, ExplosiveDrone }
#endif

    internal sealed class BloomCombat
    {
        private const float HookTipRadius = .14f;
        private const float SpawnRetryTime = .35f;
        private const float SkimmerStandOff = 7.2f;
        private const float QuickMeleeAnimation = .22f;
        private const float HeavyMeleeAnimation = .29f;
        private const float RangedFlashDuration = .11f;
        private const float AutomaticFlashDuration = .07f;
        private const float RangedProjectileDuration = .17f;
        private const float ShotgunPelletSpacing = 7f;
        private const int ShotgunPellets = 5;
        private const float DroneWindup = .56f;
        private const float DroneAimLock = .22f;
        private const float DroneAttackPose = .19f;
        private const float ExplosiveDroneTrigger = 2.0f;
        private const float ZombieDeathDuration = .52f;
        private const int MaximumDeathVisuals = 28;
        private const int FullThreatTintTier = 8;
        private const int LateThreatStartsAfter = 8;
        private const float ThreatPulseDuration = 1.3f;
        internal const float ShotgunRange = BloomGameplaySettings.CombatTuning.ShotgunRange;
        private enum EnemyKind { Riser, Skimmer, EliteRiser, EliteSkimmer, Boss, RangedDrone, ExplosiveDrone }

        private readonly struct StopRules
        {
            public readonly float Interval;
            public readonly float SkimmerChance;
            public readonly float EliteChance;

            public StopRules(float interval, float skimmerChance, float eliteChance)
            {
                Interval = interval;
                SkimmerChance = skimmerChance;
                EliteChance = eliteChance;
            }
        }

        private sealed class Enemy
        {
            public EnemyKind Kind;
            public Vector2 Position;
            public Vector2 Velocity;
            public Vector2 ShotDirection = Vector2.down;
            public Vector2 Waypoint;
            public Vector2 DroneTarget;
            public Vector2 DroneFacing = Vector2.down;
            public float BaseRadius;
            public float Radius;
            public float SpawnTime;
            public float AttackTime;
            public float Telegraph;
            public float ContactDelay;
            public float ChargeTime;
            public float RouteTime;
            public float DroneTelegraphDuration;
            public float DroneAnimation;
            public float DeathAge;
            public int LastDashStrike = -1;
            public int LastCloseRangeHitStep = -1;
            public bool InSwingContact;
            public bool DroneSeesPlayer;
            public bool DroneDetonated;
            public float Flash;
            public float Phase;
            public int AttackCount;
            public int Health;
            public int MaxHealth;

            public bool IsBoss => Kind == EnemyKind.Boss;
            public bool IsElite => Kind == EnemyKind.EliteRiser || Kind == EnemyKind.EliteSkimmer;
            public bool IsRiser => Kind == EnemyKind.Riser || Kind == EnemyKind.EliteRiser;
            public bool IsDrone => Kind is EnemyKind.RangedDrone or EnemyKind.ExplosiveDrone;
            public bool IsZombie => Kind is EnemyKind.Riser or EnemyKind.Skimmer;
            public bool IsExplosiveDrone => Kind == EnemyKind.ExplosiveDrone;
            public int ImpactDamage => IsElite || IsBoss || IsExplosiveDrone ? 2 : 1;
            public float DeathDuration => IsDrone ? BloomDroneVisual.DeathDuration : ZombieDeathDuration;
        }

        private struct Bolt
        {
            public Vector2 Position;
            public Vector2 Velocity;
            public float Life;
            public float Radius;
            public int Damage;
        }

        private struct Spark
        {
            public Vector2 Position;
            public Vector2 Velocity;
            public float Life;
            public float OriginalLife;
            public float Size;
        }

        private sealed class Magazine
        {
            internal int Ammo;
            internal int Capacity { get; private set; }
            internal float Cooldown, ReloadTime, ReloadDuration;
            internal bool Ready => Ammo > 0 && !Reloading && Cooldown <= 0f;
            internal bool Reloading => ReloadTime > 0f;
            internal float ReloadProgress => Reloading ? 1f - Mathf.Clamp01(ReloadTime / ReloadDuration) : 1f;

            internal void Reset(int capacity)
            {
                Ammo = Capacity = capacity;
                Cooldown = ReloadTime = ReloadDuration = 0f;
            }

            internal void Step(float dt)
            {
                Cooldown = Mathf.Max(0f, Cooldown - dt);
                if (!Reloading) return;
                ReloadTime = Mathf.Max(0f, ReloadTime - dt);
                if (!Reloading) Ammo = Capacity;
            }
        }

        private readonly List<Enemy> enemies = new List<Enemy>(24);
        private readonly List<Enemy> deaths = new List<Enemy>(12);
        private readonly List<Bolt> bolts = new List<Bolt>(56);
        private readonly List<Spark> sparks = new List<Spark>(160);
        private readonly List<ExperiencePop> experiencePops = new List<ExperiencePop>(16);
        private readonly List<int> rangedDamage = new List<int>(24);
        private readonly Vector2[] rangedEnds = new Vector2[ShotgunPellets];
        private readonly Vector2[] rangedVisualEnds = new Vector2[ShotgunPellets];
        private readonly Magazine shotgunMagazine = new();
        private readonly Magazine pistolMagazine = new();
        private readonly Magazine carbineMagazine = new();
        private readonly BloomArena arena;
        private readonly BloomPlayer player;
        private readonly CombatArt art;
        private readonly BloomGameplaySettings settings;
        private System.Random random;
        private System.Random spawnRandom;
        private System.Random effectsRandom;
        private Rect visibleWorld;
        private bool heavyMelee;
        private BloomItem? meleeWeapon = BloomItem.Hammer;
        private int meleeRank;
        private float meleeCooldown;
        private float meleeBuffer;
        private float meleeTime;
        private float meleeAnimationDuration;
        private float meleeVisualReach;
        private Vector2 meleeDirection;
        private BloomItem? rangedWeapon;
        private Vector2 rangedOrigin, rangedDirection;
        private Vector2? rangedVisualMuzzle;
        private bool hasPresentedMuzzle;
        private int rangedRoof;
        private float rangedFlashTime, rangedProjectileTime;
        private float weaponBoost = 1f;
        private float time;
        private float spawnTime;
        private float bossDelay;
        private int spawned;
        private int simulationStep;
        private float threatPulseTime;
        private int reachedTownArea;
        private long nextEliteThreat;
        private Enemy boss;
        private BloomStopKind stop;
        private StopRules rules;
#if UNITY_EDITOR || BLOOM_PLAYTEST
        private bool testSession, pauseTestWaves;
        private int? testThreat;
#endif

        public int FuelRequired => BloomRoute.FuelFor(stop, settings);
        public int Kills { get; private set; }
        public int Level { get; private set; }
        public int Threat { get; private set; }
        public int Experience { get; private set; }
        public int ExperienceToNext => Tuning.ExperienceRequired(Level);
        internal float ThreatSeverity => Mathf.Clamp01((Threat - 1) / (float)(FullThreatTintTier - 1));
        internal float ThreatProgress => (Kills % Tuning.KillsPerThreat) / (float)Tuning.KillsPerThreat;
        internal float ThreatPulse => threatPulseTime / ThreatPulseDuration;
        internal IReadOnlyList<ExperiencePop> ExperiencePops => experiencePops;
        public int Fuel { get; private set; }
        public bool StopCleared => stop == BloomStopKind.Warden ? BossDefeated : Fuel >= FuelRequired;
        public bool BossIncoming => stop == BloomStopKind.Warden && boss == null && !BossDefeated;
        public bool BossActive => boss != null;
        public bool BossDefeated { get; private set; }
        public bool FuelCollected { get; private set; }
        public bool LeveledUp { get; private set; }
        public bool PlayerSwung { get; private set; }
        public bool PlayerMeleeHit { get; private set; }
        public bool MeleeReady => meleeCooldown <= 0f;
        public bool MeleeActive => meleeTime > 0f;
        public float MeleeReach => Tuning.MeleeStats(meleeWeapon, HeavyMelee).Reach;
        internal bool HeavyMelee => heavyMelee && meleeWeapon == BloomItem.Hammer;
        internal Vector2 MeleeDirection => meleeDirection;
        internal float MeleeAttackProgress => MeleeActive ? 1f - Mathf.Clamp01(meleeTime / meleeAnimationDuration) : 1f;
        internal int RangedAmmo => MagazineFor(rangedWeapon)?.Ammo ?? 0;
        internal int RangedCapacity => MagazineFor(rangedWeapon)?.Capacity ?? 0;
        internal bool RangedReady => MagazineFor(rangedWeapon)?.Ready == true;
        internal bool RangedActive => rangedFlashTime > 0f;
        internal Vector2 RangedDirection => rangedDirection;
        internal float RangedRecoil => Mathf.Clamp01(rangedFlashTime / CurrentFlashDuration);
        internal float RangedAimBlend => Mathf.Clamp01(rangedProjectileTime / (RangedProjectileDuration - CurrentFlashDuration));
        internal bool RangedReloading => MagazineFor(rangedWeapon)?.Reloading == true;
        internal float RangedReloadProgress => MagazineFor(rangedWeapon)?.ReloadProgress ?? 1f;
        internal int ShotgunAmmo => shotgunMagazine.Ammo;
        internal int ShotgunCapacity => Tuning.ShotgunCapacity;
        internal bool ShotgunReady => shotgunMagazine.Ready;
        internal bool ShotgunActive => rangedWeapon == BloomItem.Shotgun && RangedActive;
        internal Vector2 ShotgunDirection => RangedDirection;
        internal float ShotgunRecoil => ShotgunActive ? RangedRecoil : 0f;
        internal bool ShotgunReloading => shotgunMagazine.Reloading;
        internal float ShotgunReloadProgress => shotgunMagazine.ReloadProgress;
        private int RangedProjectileCount => rangedWeapon == BloomItem.Shotgun ? ShotgunPellets : 1;
        private float CurrentFlashDuration => rangedWeapon == BloomItem.Carbine ? AutomaticFlashDuration : RangedFlashDuration;
        private BloomGameplaySettings.CombatTuning Tuning => settings.Combat;
        private float EnemyAttackRate => Tuning.EnemyAttackRate(Threat);
        public int EnemyCount => enemies.Count;
        public int RisingEnemyCount => CountEnemies(enemy => enemy.IsRiser);
        public int SkimmerCount => CountEnemies(enemy => enemy.Kind is EnemyKind.Skimmer or EnemyKind.EliteSkimmer);
        internal int DroneCount => CountEnemies(enemy => enemy.Kind == EnemyKind.RangedDrone);
        internal int ExplosiveDroneCount => CountEnemies(enemy => enemy.IsExplosiveDrone);
        public int AirEnemyCount => EnemyCount;
        public int EliteCount => CountEnemies(enemy => enemy.IsElite);
        public int EnemyProjectileCount => bolts.Count;
        public Vector2? NearestEnemyPosition
        {
            get
            {
                Vector2? target = null;
                float closest = float.PositiveInfinity;
                foreach (Enemy enemy in enemies)
                {
                    float distance = (enemy.Position - player.Position).sqrMagnitude;
                    if (enemy.SpawnTime > 0f || distance >= closest)
                        continue;

                    target = enemy.Position;
                    closest = distance;
                }
                return target;
            }
        }

        public Vector2? BossPosition => boss?.Position;
        public event Action<BloomCue> Cue;
        internal event Action<Vector2> EnemyDefeated;

        public BloomCombat(BloomPaint paint, BloomArena arena, BloomPlayer player, BloomGameplaySettings settings = null)
        {
            this.arena = arena;
            this.player = player;
            this.settings = BloomGameplaySettings.Resolve(settings);
            art = new CombatArt(paint);
            Reset(239);
        }

        private int CountEnemies(Predicate<Enemy> matches)
        {
            int count = 0;
            foreach (Enemy enemy in enemies)
                if (matches(enemy))
                    count++;
            return count;
        }

        public void Reset(int seed)
        {
#if UNITY_EDITOR || BLOOM_PLAYTEST
            ResetTestSettings();
#endif
            nextEliteThreat = 3;
            Kills = 0;
            Level = 1;
            Experience = 0;
            meleeWeapon = BloomItem.Hammer;
            meleeRank = 0;
            weaponBoost = 1f;
            rangedWeapon = null;
            shotgunMagazine.Reset(ShotgunCapacity);
            pistolMagazine.Reset(Tuning.RangedStats(BloomItem.Pistol, 1).Capacity);
            carbineMagazine.Reset(Tuning.RangedStats(BloomItem.Carbine, 1).Capacity);
            BeginStop(seed, 0, BloomStopKind.Relay);
        }

        public void BeginStop(int seed, int depth, BloomStopKind kind)
        {
            stop = kind;
            rules = RulesFor(kind);
            int stopSeed = unchecked(seed + depth * 839 + (int)kind * 1327);
            random = new System.Random(stopSeed);
            spawnRandom = new System.Random(unchecked(stopSeed + 1439));
            effectsRandom = new System.Random(unchecked(stopSeed + 269));
            enemies.Clear();
            deaths.Clear();
            bolts.Clear();
            sparks.Clear();
            experiencePops.Clear();
            time = 0f;
            spawnTime = kind == BloomStopKind.Town ? Tuning.TownOpeningDelay : kind == BloomStopKind.Relay ? 1.0f : .82f;
            meleeCooldown = meleeBuffer = meleeTime = 0f;
            meleeDirection = Vector2.right;
            ResetRangedVisual();
            rangedDirection = Vector2.right;
            bossDelay = Tuning.WardenArrivalDelay;
            spawned = 0;
            simulationStep = 0;
            reachedTownArea = 0;
            Threat = DesiredThreat;
            threatPulseTime = 0f;
            Fuel = 0;
            boss = null;
            BossDefeated = false;
            ClearFrameEvents();
        }

        private static StopRules RulesFor(BloomStopKind kind)
        {
            switch (kind)
            {
                case BloomStopKind.Spillway: return new StopRules(3.00f, .62f, .16f);
                case BloomStopKind.Switchyard: return new StopRules(2.59f, .27f, .28f);
                case BloomStopKind.Reservoir: return new StopRules(2.83f, .71f, .20f);
                case BloomStopKind.Warden: return new StopRules(6.10f, 1f, .10f);
                case BloomStopKind.Town: return new StopRules(3.23f, .36f, .10f);
                default: return new StopRules(3.14f, .36f, .10f);
            }
        }

        private int DesiredThreat
        {
            get
            {
#if UNITY_EDITOR || BLOOM_PLAYTEST
                if (testThreat is int level) return level;
#endif
                return 1 + Kills / Tuning.KillsPerThreat;
            }
        }

        private void ClearFrameEvents()
        {
            FuelCollected = false;
            LeveledUp = false;
            PlayerSwung = false;
            PlayerMeleeHit = false;
        }

        public void Step(float dt, Rect cameraBounds, int shotgunRank = 0, BloomItem? melee = BloomItem.Hammer,
            int meleeRank = 0, BloomItem? rangedWeapon = null)
        {
            visibleWorld = cameraBounds;
            ClearFrameEvents();
            simulationStep++;
            time += dt;
            threatPulseTime = Mathf.Max(0f, threatPulseTime - dt);
            SetMeleeLoadout(melee, meleeRank);
            SetRangedLoadout(shotgunRank > 0 ? rangedWeapon ?? BloomItem.Shotgun : null);
            StepWeapons(dt, shotgunRank);
            if (!BossDefeated && player.Health > 0)
                TryHitWithHook();
            if (!BossDefeated && player.Health > 0)
            {
                if (stop == BloomStopKind.Town)
                    reachedTownArea = Mathf.Max(reachedTownArea, arena.AreaAt(player.Position.x));
                UpdateSpawning(dt);
                UpdateEnemies(dt);
                if (!BossDefeated && player.Health > 0)
                    UpdateBolts(dt);
            }
            UpdateSparks(dt);
            UpdateExperiencePops(dt);
            for (int i = deaths.Count - 1; i >= 0; i--)
            {
                Enemy enemy = deaths[i];
                enemy.DeathAge += dt;
                if (enemy.DeathAge >= enemy.DeathDuration) deaths.RemoveAt(i);
            }
        }

        private void StepWeapons(float dt, int rangedRank)
        {
            meleeCooldown = Mathf.Max(0f, meleeCooldown - dt);
            bool meleeEquipped = meleeWeapon.HasValue;
            meleeTime = meleeEquipped ? Mathf.Max(0f, meleeTime - dt) : 0f;
            rangedFlashTime = Mathf.Max(0f, rangedFlashTime - dt);
            rangedProjectileTime = Mathf.Max(0f, rangedProjectileTime - dt);
            shotgunMagazine.Step(dt);
            pistolMagazine.Step(dt);
            carbineMagazine.Step(dt);

            bool pressedAttack = player.ConsumeAttack();
            bool pressedRanged = player.ConsumeShotgun();
            bool manualAimAllowed = !player.Attached && !player.CarryingSwingMomentum;
            bool automaticWeapon = rangedWeapon == BloomItem.Carbine;
            bool primaryFire = !meleeEquipped && (pressedAttack || (automaticWeapon && player.AttackHeld));
            bool manualRanged = manualAimAllowed && (pressedRanged || primaryFire || (automaticWeapon && player.RangedTriggerHeld));
            meleeBuffer = manualAimAllowed && meleeEquipped
                ? (pressedAttack ? .11f : Mathf.Max(0f, meleeBuffer - dt))
                : 0f;
            if (BossDefeated || player.Health <= 0) return;

            if (manualRanged) TryFireRanged(rangedRank, player.Aim);
            if (!BossDefeated && meleeEquipped && MeleeReady)
            {
                if (meleeBuffer > 0f) StrikeMelee(player.Aim);
                else if (TryAimAtEnemy(MeleeReach, melee: true, out Vector2 direction)) StrikeMelee(direction);
            }
            if (!manualRanged && !BossDefeated && rangedWeapon is BloomItem weapon && RangedReady &&
                TryAimAtEnemy(Tuning.RangedStats(weapon, rangedRank).Range, melee: false, out Vector2 shot))
                TryFireRanged(rangedRank, shot);
        }

        private bool TryAimAtEnemy(float reach, bool melee, out Vector2 direction)
        {
            direction = player.Aim;
#if UNITY_EDITOR || BLOOM_PLAYTEST
            if (SuppressAutomaticAttacksForTest) return false;
#endif
            Vector2 origin = player.Position;
            int roof = melee ? -1 : RangedMuzzleRoof(origin);
            float closest = float.PositiveInfinity;
            foreach (Enemy enemy in enemies)
            {
                Vector2 offset = enemy.Position - origin;
                float distance = offset.sqrMagnitude;
                float range = melee ? reach + enemy.Radius : reach;
                if (enemy.SpawnTime > 0f || distance > range * range || distance >= closest) continue;

                bool clear = roof < 0 ? arena.ClearPath(origin, enemy.Position) :
                    arena.Street.RoofAt(enemy.Position) != roof && arena.Street.ClearPathAboveRoof(origin, enemy.Position, roof);
                if (!clear) continue;

                closest = distance;
                direction = distance > .000001f ? offset.normalized : player.Aim;
            }
            return !float.IsPositiveInfinity(closest);
        }

        public void Render(Vector2? rangedMuzzle = null)
        {
            art.Draw(enemies, deaths, bolts, sparks, time, arena, Tuning.ExplosiveDroneBlastRadius,
                player.Position, meleeDirection, meleeVisualReach, MeleeAttackProgress, meleeWeapon, HeavyMelee);
            if (rangedProjectileTime > 0f && (!rangedVisualMuzzle.HasValue ||
                rangedMuzzle.HasValue && !hasPresentedMuzzle))
            {
                PrepareRangedProjectiles(rangedMuzzle ?? rangedOrigin + rangedDirection * .58f);
                hasPresentedMuzzle = rangedMuzzle.HasValue;
            }
            art.DrawRanged(rangedWeapon, rangedVisualMuzzle.GetValueOrDefault(), rangedVisualEnds, rangedProjectileTime);
        }

        private void PrepareRangedProjectiles(Vector2 muzzle)
        {
            rangedVisualMuzzle = muzzle;
            bool exposed = muzzle.x >= arena.Left && muzzle.x <= arena.Right &&
                muzzle.y >= arena.Floor && muzzle.y <= arena.Ceiling &&
                ClearShotPath(arena, rangedOrigin, muzzle, rangedRoof);
            for (int i = 0; i < RangedProjectileCount; i++)
            {
                Vector2 end = rangedEnds[i];
                rangedVisualEnds[i] = exposed && Vector2.Dot(end - muzzle, rangedDirection) > .02f
                    ? ClipToDivider(arena, muzzle, end, rangedRoof) : muzzle;
            }
        }

        public void SetHeavyMelee(bool enabled) => heavyMelee = enabled;

        internal void SetMeleeLoadout(BloomItem? weapon, int rank)
        {
            if (meleeWeapon != weapon)
            {
                meleeWeapon = weapon;
                meleeBuffer = meleeTime = 0f;
            }
            meleeRank = rank;
        }

        internal void SetRangedLoadout(BloomItem? weapon)
        {
            if (MagazineFor(weapon) == null) weapon = null;
            if (rangedWeapon == weapon) return;
            rangedWeapon = weapon;
            ResetRangedVisual();
        }

        private Magazine MagazineFor(BloomItem? weapon) => weapon switch
        {
            BloomItem.Shotgun => shotgunMagazine,
            BloomItem.Pistol => pistolMagazine,
            BloomItem.Carbine => carbineMagazine,
            _ => null
        };

        private void ResetRangedVisual()
        {
            rangedFlashTime = rangedProjectileTime = 0f;
            rangedVisualMuzzle = null;
            hasPresentedMuzzle = false;
        }

        public void SetWeaponBoost(float multiplier) => weaponBoost = Mathf.Clamp(multiplier, .5f, 2f);

#if UNITY_EDITOR || BLOOM_PLAYTEST
        private static readonly float[] TestTargetDistances = { 5.2f, 3.6f, 7f, 2.25f };

        internal int? TestThreatOverride => testThreat;
        internal bool TestWavesEnabled => !pauseTestWaves;

        internal void StartTestSession()
        {
            if (testSession) return;
            testSession = true;
            pauseTestWaves = true;
        }

        internal void EndTestSession()
        {
            if (!testSession) return;
            ClearTestTargets();
            ResetTestSettings();
            ApplyThreat(DesiredThreat);
        }

        private void ResetTestSettings()
        {
            testSession = false;
            pauseTestWaves = false;
            testThreat = null;
        }

        internal void SetTestThreat(int? level)
        {
            if (!testSession) return;
            testThreat = level.HasValue ? Mathf.Max(1, level.Value) : null;
            ApplyThreat(DesiredThreat);
        }

        internal void SetTestWaves(bool enabled)
        {
            if (testSession) pauseTestWaves = !enabled;
        }

        internal bool SpawnTestTarget(BloomTestTarget target)
        {
            if (!testSession || player.Health <= 0 || BossDefeated) return false;
            EnemyKind? kind = target switch
            {
                BloomTestTarget.Riser => EnemyKind.Riser,
                BloomTestTarget.Skimmer => EnemyKind.Skimmer,
                BloomTestTarget.EliteRiser => EnemyKind.EliteRiser,
                BloomTestTarget.EliteSkimmer => EnemyKind.EliteSkimmer,
                BloomTestTarget.RangedDrone => EnemyKind.RangedDrone,
                BloomTestTarget.ExplosiveDrone => EnemyKind.ExplosiveDrone,
                _ => null
            };
            if (kind is not EnemyKind enemyKind || !FindTestSpawn(enemyKind, out Vector2 location)) return false;
            enemies.Add(MakeEnemy(enemyKind, location));
            return true;
        }

        private bool FindTestSpawn(EnemyKind kind, out Vector2 location)
        {
            const int directions = 16;
            float radius = ThreatRadius(kind);
            Vector2 origin = player.Position;
            Vector2 aim = player.Aim.sqrMagnitude > .0001f ? player.Aim.normalized : Vector2.right;
            int roof = RangedMuzzleRoof(origin);
            bool grounded = !arena.IsStreetMap && kind is (EnemyKind.Riser or EnemyKind.EliteRiser);
            foreach (float distance in TestTargetDistances)
            for (int index = 0; index < directions; index++)
            {
                Vector2 candidate = origin + Turn(aim, index * (360f / directions)) * distance;
                if (grounded) candidate.y = arena.Floor + radius;
                if (!TestSpawnClear(candidate, radius, roof)) continue;
                location = candidate;
                return true;
            }
            location = default;
            return false;
        }

        private bool TestSpawnClear(Vector2 position, float radius, int roof)
        {
            const float gap = .15f;
            Vector2 origin = player.Position;
            float playerClearance = radius + BloomPlayer.Radius + gap;
            if ((position - origin).sqrMagnitude < playerClearance * playerClearance ||
                ClampAirPosition(position, radius) != position || !ClearShotPath(arena, origin, position, roof))
                return false;
            if (arena.IsStreetMap)
            {
                if (!arena.Street.Walkable(position, radius)) return false;
            }
            else
            {
                int area = DividerAreaAt(position.x);
                if (position.x < AreaLeft(area) + radius || position.x > AreaRight(area) - radius) return false;
            }
            foreach (Enemy enemy in enemies)
            {
                float enemyClearance = radius + enemy.Radius + gap;
                if ((position - enemy.Position).sqrMagnitude < enemyClearance * enemyClearance) return false;
            }
            return true;
        }

        internal void ClearTestTargets()
        {
            if (!testSession) return;
            ClearHazards();
            boss = null;
            deaths.Clear();
            sparks.Clear();
            experiencePops.Clear();
        }

        internal void RefillTestMagazines()
        {
            if (!testSession) return;
            shotgunMagazine.Reset(shotgunMagazine.Capacity);
            pistolMagazine.Reset(pistolMagazine.Capacity);
            carbineMagazine.Reset(carbineMagazine.Capacity);
        }

        internal void GrantTestLevel()
        {
            if (testSession) AwardExperience(ExperienceToNext - Experience);
        }

        internal bool SuppressAutomaticAttacksForTest { get; set; }
        internal Vector2? RangedProjectileOriginForTest => rangedProjectileTime > 0f ? rangedVisualMuzzle : null;
        internal Vector2? ShotgunPelletOriginForTest => rangedWeapon == BloomItem.Shotgun ? RangedProjectileOriginForTest : null;
        internal int ActiveEnemyLimitForTest => ActiveEnemyLimit;
        internal float NextSpawnIntervalForTest => NextSpawnInterval;

        internal void AddTestRiser(Vector2 position, bool elite = false)
        {
            var enemy = MakeEnemy(elite ? EnemyKind.EliteRiser : EnemyKind.Riser, position);
            enemy.SpawnTime = 0f;
            enemy.AttackTime = 5f;
            enemies.Add(enemy);
        }

        internal void AddTestDrone(Vector2 position, bool explosive = false)
        {
            Enemy enemy = MakeEnemy(explosive ? EnemyKind.ExplosiveDrone : EnemyKind.RangedDrone, position);
            enemy.SpawnTime = enemy.AttackTime = 0f;
            enemies.Add(enemy);
        }

        internal bool TestDroneWindingUp(int index) => enemies[index].Telegraph > 0f;
        internal bool TestDroneHasSight(int index) => enemies[index].DroneSeesPlayer;
        internal Vector2 TestDroneDirection(int index) => enemies[index].ShotDirection;
        internal Vector2 TestDronePosition(int index) => enemies[index].Position;
        internal int TestDroneDeathCount => deaths.FindAll(enemy => enemy.IsDrone).Count;
        internal int TestZombieDeathCount => deaths.FindAll(enemy => enemy.IsZombie).Count;

        internal int TestEnemyHealth(int index) => enemies[index].Health;
        internal float TestEnemyRadius(int index) => enemies[index].Radius;

        internal void DefeatTestEnemy(int index) => DamageEnemy(index, enemies[index].Health, closeRange: false);
#endif

        private int RangedMuzzleRoof(Vector2 origin) =>
            arena.IsStreetMap && player.StreetAirborne ? arena.Street.RoofAt(origin) : -1;

        private void TryFireRanged(int equippedRank, Vector2 aim)
        {
            if (equippedRank <= 0 || rangedWeapon is not BloomItem weapon ||
                MagazineFor(weapon) is not { Ready: true } magazine || player.Health <= 0 || BossDefeated)
                return;

            var stats = Tuning.RangedStats(weapon, equippedRank);
            magazine.Ammo--;
            magazine.Cooldown = stats.Interval;
            rangedFlashTime = CurrentFlashDuration;
            rangedProjectileTime = RangedProjectileDuration;
            rangedOrigin = player.Position;
            rangedDirection = aim;
            rangedVisualMuzzle = null;
            hasPresentedMuzzle = false;
            rangedRoof = RangedMuzzleRoof(rangedOrigin);
            rangedDamage.Clear();
            for (int i = 0; i < enemies.Count; i++) rangedDamage.Add(0);
            int projectileCount = RangedProjectileCount;
            for (int pellet = 0; pellet < projectileCount; pellet++)
            {
                Vector2 direction = Turn(rangedDirection, (pellet - (projectileCount - 1) * .5f) * ShotgunPelletSpacing);
                Vector2 limit = RangedRayLimit(rangedOrigin, direction, stats.Range);
                Vector2 end = ClipToDivider(arena, rangedOrigin, limit, rangedRoof);
                Vector2 pelletStart = rangedOrigin;
                rangedEnds[pellet] = end;
                if (rangedRoof >= 0 && !arena.Street.TryLeaveRoof(rangedOrigin, end, rangedRoof, out pelletStart))
                    continue;

                float nearest = float.PositiveInfinity;
                int target = -1;
                for (int i = 0; i < enemies.Count; i++)
                {
                    Enemy enemy = enemies[i];
                    if (enemy.SpawnTime > 0f || !CircleSweep(pelletStart, end, enemy.Position, enemy.Radius, out float hit) ||
                        hit >= nearest || !arena.ClearPath(pelletStart, enemy.Position))
                        continue;

                    nearest = hit;
                    target = i;
                }

                if (target >= 0)
                {
                    rangedDamage[target] += pellet == projectileCount / 2 ? stats.Damage : 1;
                    rangedEnds[pellet] = Vector2.Lerp(pelletStart, end, nearest);
                }
            }

            Cue?.Invoke(weapon == BloomItem.Carbine ? BloomCue.AutomaticShot : BloomCue.Shotgun);
            if (magazine.Ammo == 0)
            {
                magazine.ReloadTime = magazine.ReloadDuration = stats.Reload;
                Cue?.Invoke(BloomCue.Reload);
            }
            // Count every pellet first so removing one enemy cannot expose a target behind it in this shot.
            for (int i = enemies.Count - 1; i >= 0 && !BossDefeated; i--)
            {
                int damage = rangedDamage[i];
                if (damage == 0) continue;
                Burst(enemies[i].Position, 2, .21f);
                DamageEnemy(i, damage + (equippedRank > 1 ? 1 : 0), closeRange: false);
            }
        }

        private Vector2 RangedRayLimit(Vector2 origin, Vector2 direction, float distance)
        {
            if (Mathf.Abs(direction.x) > .0001f)
            {
                float edgeX = direction.x > 0f ? arena.Right : arena.Left;
                distance = Mathf.Min(distance, (edgeX - origin.x) / direction.x);
            }
            if (Mathf.Abs(direction.y) > .0001f)
            {
                float edgeY = direction.y > 0f ? arena.Ceiling : arena.Floor;
                distance = Mathf.Min(distance, (edgeY - origin.y) / direction.y);
            }
            return origin + direction * Mathf.Max(0f, distance);
        }

        public void CollectFuel(int amount)
        {
            if (amount <= 0 || StopCleared || player.Health <= 0 || stop == BloomStopKind.Warden)
                return;

            Fuel += Mathf.Min(amount, FuelRequired - Fuel);
            FuelCollected = true;
            Burst(player.Position, 4, .33f);
            Cue?.Invoke(BloomCue.Fuel);
        }

        private void ClearHazards()
        {
            enemies.Clear();
            bolts.Clear();
        }

        private void UpdateSpawning(float dt)
        {
#if UNITY_EDITOR || BLOOM_PLAYTEST
            if (pauseTestWaves) return;
#endif
            if (BossIncoming)
            {
                bossDelay -= dt;
                if (bossDelay > 0f) return;
                if (!TryFindHiddenSpawn(ranged: true, clearance: Mathf.Max(1.6f, ThreatRadius(EnemyKind.Boss)), out Vector2 position))
                {
                    bossDelay = SpawnRetryTime;
                    return;
                }

                boss = MakeEnemy(EnemyKind.Boss, position);
                enemies.Add(boss);
                Cue?.Invoke(BloomCue.Boss);
                spawnTime = rules.Interval * Tuning.SpawnIntervalMultiplier;
                return;
            }

            spawnTime -= dt;
            bool town = stop == BloomStopKind.Town;
            if (spawnTime > 0f || enemies.Count >= ActiveEnemyLimit)
                return;

            bool elite = Threat >= nextEliteThreat || (Threat >= 3 && Next(0f, 1f) < EliteChance);
            float skimmerChance = rules.SkimmerChance + reachedTownArea * .05f;
            bool ranged = boss != null || spawned >= 1 && (spawned == 2 || Next(0f, 1f) < skimmerChance);
            EnemyKind kind = ranged
                ? (elite ? EnemyKind.EliteSkimmer : EnemyKind.Skimmer)
                : (elite ? EnemyKind.EliteRiser : EnemyKind.Riser);
            if (town && !elite)
            {
                kind = PickTownEnemy(kind);
                ranged = kind is EnemyKind.Skimmer or EnemyKind.RangedDrone;
            }

            float radius = ThreatRadius(kind);
            if (!TryFindHiddenSpawn(ranged, Mathf.Max(.8f, radius), out Vector2 spawn, routeClearance: radius > .8f ? radius : .55f))
            {
                spawnTime = SpawnRetryTime;
                return;
            }
            spawnTime = NextSpawnInterval;
            if (Threat >= nextEliteThreat)
                nextEliteThreat = (long)Threat + (Threat % 2 == 0 ? 1 : 2);
            enemies.Add(MakeEnemy(kind, spawn));
            spawned++;
        }

        private float EliteChance
        {
            get
            {
                // Continue changing the wave mix after spawn cadence and crowd size saturate.
                float lateTiers = Mathf.Max(0, Threat - LateThreatStartsAfter);
                return Mathf.Lerp(rules.EliteChance, .55f, lateTiers / (lateTiers + 16f));
            }
        }

        private float TownWaveGrowth => Mathf.Pow(Tuning.TownWaveGrowthPerThreat, Threat - 1);

        private int ActiveEnemyLimit => stop == BloomStopKind.Town
            ? Mathf.FloorToInt(Mathf.Min(Tuning.TownMaximumEnemies, (6f + Threat * 2f) * TownWaveGrowth))
            : Mathf.FloorToInt(Mathf.Min(Tuning.MaximumEnemies, boss != null ? 4f : 4f + Threat * 2f));

        private float NextSpawnInterval
        {
            get
            {
                float interval = (boss != null ? rules.Interval : Mathf.Max(1.12f, rules.Interval - Threat * .24f))
                    * Tuning.SpawnIntervalMultiplier;
                if (stop == BloomStopKind.Town)
                    interval = Mathf.Max(.55f, interval * Tuning.TownSpawnIntervalMultiplier / TownWaveGrowth);
                return StopCleared ? interval * 1.28f : interval;
            }
        }

        private EnemyKind PickTownEnemy(EnemyKind original)
        {
            if (spawned == 2) return EnemyKind.RangedDrone;
            if (spawned == 4) return EnemyKind.ExplosiveDrone;
            if (spawned < 3) return original;

            float droneMix = Next(0f, 1f);
            float rangedShare = .20f + reachedTownArea * .035f;
            if (droneMix < rangedShare) return EnemyKind.RangedDrone;
            if (spawned > 4 && droneMix < rangedShare + .15f + reachedTownArea * .03f)
                return EnemyKind.ExplosiveDrone;
            return original;
        }

        private bool TryFindHiddenSpawn(bool ranged, float clearance, out Vector2 spawn, float routeClearance = .55f) =>
            TryFindHiddenSpawn(ranged, clearance, buffer: 1.1f, routeClearance, out spawn) ||
            TryFindHiddenSpawn(ranged, clearance, buffer: .2f, routeClearance, out spawn);

        private bool TryFindHiddenSpawn(bool ranged, float clearance, float buffer, float routeClearance, out Vector2 spawn)
        {
            float padding = clearance + buffer;
            var hiddenEdge = Rect.MinMaxRect(visibleWorld.xMin - padding, visibleWorld.yMin - padding,
                visibleWorld.xMax + padding, visibleWorld.yMax + padding);
            Vector2 origin = player.Position;
            bool street = arena.IsStreetMap;
            int playerArea = DividerAreaAt(origin.x);
            float preferredY = ranged ? origin.y + 5f : arena.Floor + 2.25f;
            float rotation = (float)spawnRandom.NextDouble() * 2f * Mathf.PI;
            float best = float.PositiveInfinity;
            spawn = default;

            for (int i = 0; i < 40; i++)
            {
                float heading = rotation + i * 2.399963f;
                var direction = new Vector2(Mathf.Cos(heading), Mathf.Sin(heading));
                float xEdge = direction.x > 0f ? hiddenEdge.xMax : hiddenEdge.xMin;
                float yEdge = direction.y > 0f ? hiddenEdge.yMax : hiddenEdge.yMin;
                float xTravel = Mathf.Abs(direction.x) < .0001f ? float.PositiveInfinity : (xEdge - origin.x) / direction.x;
                float yTravel = Mathf.Abs(direction.y) < .0001f ? float.PositiveInfinity : (yEdge - origin.y) / direction.y;
                float extra = .25f + 2f * (float)spawnRandom.NextDouble();
                float distance = Mathf.Max(8.5f, Mathf.Min(xTravel, yTravel)) + extra;
                Vector2 position = ClampAirPosition(origin + direction * distance, clearance);
                if (hiddenEdge.Contains(position)) continue;

                Vector2 offset = position - origin;
                if (offset.sqrMagnitude < 8f * 8f) continue;
                float score = offset.magnitude + extra;
                if (street)
                {
                    if (offset.sqrMagnitude >= 31f * 31f || !arena.Street.Walkable(position, clearance)) continue;
                    if (!arena.ClearPath(position, origin))
                    {
                        score += 4f;
                        if (score >= best || arena.Street.NextWaypoint(position, origin, routeClearance) == position) continue;
                    }
                }
                else
                {
                    int area = DividerAreaAt(position.x);
                    int areaGap = Mathf.Abs(area - playerArea);
                    if (Mathf.Abs(offset.x) >= 26f || areaGap > 1 || position.x < AreaLeft(area) + clearance ||
                        position.x > AreaRight(area) - clearance) continue;
                    score += areaGap * 2f + Mathf.Abs(position.y - preferredY) * .45f;
                }

                if (score >= best) continue;
                best = score;
                spawn = position;
            }
            return best < float.PositiveInfinity;
        }

        private float AreaLeft(int area) => area == 0 ? arena.Left : arena.Dividers[area - 1].X;

        private float AreaRight(int area) => area == arena.Dividers.Length ? arena.Right : arena.Dividers[area].X;

        private int DividerAreaAt(float x)
        {
            int area = 0;
            while (area < arena.Dividers.Length && x >= arena.Dividers[area].X)
                area++;
            return area;
        }

        private static float BaseEnemyRadius(EnemyKind kind) => kind switch
        {
            EnemyKind.Skimmer or EnemyKind.ExplosiveDrone => .46f,
            EnemyKind.RangedDrone => .44f,
            EnemyKind.EliteRiser or EnemyKind.EliteSkimmer => .64f,
            EnemyKind.Boss => 1.14f,
            _ => .4f
        };

        private float ThreatRadius(EnemyKind kind) => BaseEnemyRadius(kind) * Tuning.EnemySizeFactor(Threat);

        private Enemy MakeEnemy(EnemyKind kind, Vector2 position)
        {
            int health = Tuning.RegularHealth;
            float spawnTime = .65f;
            switch (kind)
            {
                case EnemyKind.RangedDrone:
                case EnemyKind.ExplosiveDrone:
                    health = Tuning.DroneHealth;
                    spawnTime = .49f;
                    break;
                case EnemyKind.EliteRiser:
                case EnemyKind.EliteSkimmer:
                    health = Tuning.EliteHealth;
                    spawnTime = .9f;
                    break;
                case EnemyKind.Boss:
                    health = Tuning.WardenHealth;
                    spawnTime = 1.45f;
                    break;
            }

            float openingAttack = kind switch
            {
                EnemyKind.Boss => 1.3f,
                EnemyKind.Skimmer or EnemyKind.EliteSkimmer => Next(.50f, .86f),
                EnemyKind.RangedDrone or EnemyKind.ExplosiveDrone => Next(.36f, .72f),
                _ => Next(1.15f, 2.5f)
            };
            float baseRadius = BaseEnemyRadius(kind);
            var enemy = new Enemy
            {
                Kind = kind,
                Position = position,
                BaseRadius = baseRadius,
                Radius = baseRadius,
                DroneTarget = player.Position,
                Health = health,
                MaxHealth = health,
                SpawnTime = spawnTime,
                AttackTime = openingAttack,
                Phase = Next(0f, 2f * Mathf.PI)
            };
            FitEnemyRadius(enemy);
            return enemy;
        }

        private void FitEnemyRadius(Enemy enemy)
        {
            float target = enemy.BaseRadius * Tuning.EnemySizeFactor(Threat);
            if (enemy.Radius == target) return;
            if (target > enemy.Radius)
            {
                if (arena.IsStreetMap && !arena.Street.Walkable(enemy.Position, target)) return;
                if (!arena.IsStreetMap)
                {
                    if (ClampAirPosition(enemy.Position, target) != enemy.Position) return;
                    float clearance = target + .025f;
                    foreach (BloomDivider divider in arena.Dividers)
                        if (Mathf.Abs(enemy.Position.x - divider.X) < clearance &&
                            (enemy.Position.y < divider.GapLow + clearance || enemy.Position.y > divider.GapHigh - clearance))
                            return;
                }
            }
            enemy.Radius = target;
            enemy.RouteTime = 0f;
        }
        private void UpdateEnemies(float dt)
        {
            int playerArea = DividerAreaAt(player.Position.x);
            for (int i = enemies.Count - 1; i >= 0 && !BossDefeated && player.Health > 0; i--)
            {
                Enemy enemy = enemies[i];
                FitEnemyRadius(enemy);
                int enemyArea = DividerAreaAt(enemy.Position.x);
                enemy.Flash = Mathf.Max(0f, enemy.Flash - dt);
                enemy.ContactDelay = Mathf.Max(0f, enemy.ContactDelay - dt);
                bool tooFar = arena.IsStreetMap ? (enemy.Position - player.Position).sqrMagnitude > 32f * 32f
                    : Mathf.Abs(enemyArea - playerArea) > 1 || Mathf.Abs(enemy.Position.x - player.Position.x) > 28f;
                if (!enemy.IsBoss && tooFar)
                {
                    enemies.RemoveAt(i);
                    continue;
                }
                if (enemy.SpawnTime > 0f)
                {
                    enemy.SpawnTime -= dt;
                    if (enemy.IsRiser && !arena.IsStreetMap)
                        enemy.Position = ClampAirPosition(enemy.Position + Vector2.up * dt * 1.45f, enemy.Radius);
                    continue;
                }

                Vector2 previousEnemy = enemy.Position;
                if (enemy.IsDrone)
                {
                    if (MoveDrone(enemy, dt))
                    {
                        DetonateDrone(i, enemy);
                        continue;
                    }
                }
                else
                {
                    Vector2? nextGate = arena.IsStreetMap ? StreetWaypoint(enemy, dt, player.Position) : NextGate(enemyArea, playerArea);
                    if (enemy.IsRiser)
                        MoveRiser(enemy, dt, nextGate);
                    else
                        MoveFlier(enemy, dt, enemyArea, nextGate);
                }
                if (enemy.SpawnTime > 0f)
                    continue;

                float touchRadius = enemy.Radius + BloomPlayer.Radius;
                // Compare the two moving bodies at their closest point in this step.
                Vector2 startOffset = player.PreviousPosition - previousEnemy;
                Vector2 endOffset = player.Position - enemy.Position;
                float closestFraction = ClosestApproachFraction(startOffset, endOffset);
                float separation = Vector2.LerpUnclamped(startOffset, endOffset, closestFraction).sqrMagnitude;
                float strikeRadius = touchRadius + .22f;
                float strikeRadiusSquared = strikeRadius * strikeRadius;
                if (startOffset.sqrMagnitude >= strikeRadiusSquared)
                    enemy.InSwingContact = false;

                if (!enemy.InSwingContact && player.SwingMomentumActive && separation <= touchRadius * touchRadius &&
                    arena.ClearPath(Vector2.LerpUnclamped(player.PreviousPosition, player.Position, closestFraction),
                        Vector2.LerpUnclamped(previousEnemy, enemy.Position, closestFraction)))
                {
                    enemy.InSwingContact = true;
                    enemy.ContactDelay = Mathf.Max(enemy.ContactDelay, .3f);
                    int impactDamage = enemy.IsElite || enemy.IsBoss ? Tuning.SwingImpactDamage : enemy.MaxHealth;
                    DamageEnemy(i, impactDamage);
                    continue;
                }

                if (separation >= strikeRadiusSquared || !arena.ClearPath(player.Position, enemy.Position))
                    continue;

                if (player.DashStriking && enemy.LastDashStrike != player.StrikeId)
                {
                    enemy.LastDashStrike = player.StrikeId;
                    enemy.ContactDelay = Mathf.Max(enemy.ContactDelay, .3f);
                    if (enemy.LastCloseRangeHitStep != simulationStep)
                        DamageEnemy(i, 3 + Mathf.Min(Level / 4, 2));
                }
                else if (!enemy.IsExplosiveDrone && separation < touchRadius * touchRadius && enemy.ContactDelay <= 0f)
                {
                    enemy.ContactDelay = .75f / EnemyAttackRate;
                    if (player.Hurt(enemy.ImpactDamage, enemy.Position))
                        Cue?.Invoke(BloomCue.Hurt);
                }
            }
        }

        private Vector2? StreetWaypoint(Enemy enemy, float dt, Vector2 destination)
        {
            enemy.RouteTime -= dt;
            if (enemy.RouteTime <= 0f || (enemy.Waypoint - enemy.Position).sqrMagnitude < .18f)
            {
                enemy.RouteTime = .38f;
                enemy.Waypoint = arena.Street.NextWaypoint(enemy.Position, destination, enemy.Radius);
            }
            return (enemy.Waypoint - destination).sqrMagnitude < 1.25f ? null : enemy.Waypoint;
        }

        private bool MoveDrone(Enemy enemy, float dt)
        {
            Vector2 toPlayer = player.Position - enemy.Position;
            float distance = toPlayer.magnitude;
            enemy.DroneSeesPlayer = distance <= Tuning.DroneSightRange && arena.ClearPath(enemy.Position, player.Position);
            enemy.DroneAnimation = Mathf.Max(0f, enemy.DroneAnimation - dt);
            if (enemy.DroneSeesPlayer) enemy.DroneTarget = player.Position;

            if (enemy.Telegraph > 0f)
            {
                enemy.Velocity = Vector2.MoveTowards(enemy.Velocity, Vector2.zero, dt * 40f);
                MoveWithinArea(enemy, dt);
                bool explosive = enemy.IsExplosiveDrone;
                if (!explosive && !enemy.DroneSeesPlayer)
                {
                    enemy.Telegraph = 0f;
                    enemy.AttackTime = .4f;
                    return false;
                }

                if (!explosive && enemy.Telegraph > DroneAimLock)
                    enemy.ShotDirection = AimDrone(enemy, player.Position - enemy.Position);

                enemy.Telegraph = Mathf.Max(0f, enemy.Telegraph - dt);
                if (enemy.Telegraph > 0f) return false;
                if (explosive) return true;

                enemy.AttackTime = Tuning.DroneShotRecovery;
                if (arena.ClearPath(enemy.Position, player.Position))
                {
                    enemy.DroneAnimation = DroneAttackPose;
                    AddEnemyBolt(enemy, enemy.ShotDirection, 9.8f);
                    Cue?.Invoke(BloomCue.DroneFire);
                }
                return false;
            }

            enemy.AttackTime = Mathf.Max(0f, enemy.AttackTime - dt * EnemyAttackRate);
            float attackRange = enemy.IsExplosiveDrone ? ExplosiveDroneTrigger : Tuning.DroneAttackRange;
            if (enemy.DroneSeesPlayer && distance <= attackRange && enemy.AttackTime <= 0f)
            {
                enemy.ShotDirection = AimDrone(enemy, toPlayer);
                enemy.DroneFacing = enemy.ShotDirection;
                enemy.Telegraph = enemy.DroneTelegraphDuration = enemy.IsExplosiveDrone ? Tuning.ExplosiveDroneFuse : DroneWindup;
                enemy.Velocity = Vector2.zero;
                return false;
            }

            Vector2 desired = DroneMotion(enemy, dt, toPlayer, distance);
            if (enemy.DroneSeesPlayer && distance > .05f)
                enemy.DroneFacing = toPlayer / distance;
            else if (desired.sqrMagnitude > .01f)
                enemy.DroneFacing = desired.normalized;
            enemy.Velocity = Vector2.MoveTowards(enemy.Velocity, desired, dt * 14f);
            MoveWithinArea(enemy, dt);
            return false;
        }

        private Vector2 AimDrone(Enemy enemy, Vector2 toPlayer)
        {
            Vector2 lead = enemy.IsExplosiveDrone ? toPlayer : toPlayer + Vector2.ClampMagnitude(player.Velocity, 8f) * .12f;
            return lead.sqrMagnitude > .001f ? lead.normalized : enemy.DroneFacing;
        }

        private Vector2 DroneMotion(Enemy enemy, float dt, Vector2 toPlayer, float distance)
        {
            float speed = (enemy.IsExplosiveDrone ? 5.5f : 3.8f) + Mathf.Min(.7f, (Threat - 1) * .1f);
            if (!enemy.DroneSeesPlayer)
            {
                Vector2 target = enemy.DroneTarget;
                if (arena.IsStreetMap) target = StreetWaypoint(enemy, dt, target) ?? target;
                return Vector2.ClampMagnitude((target - enemy.Position) * 1.7f, speed);
            }
            if (enemy.IsExplosiveDrone) return Vector2.ClampMagnitude(toPlayer * 2.2f, speed);
            if (distance <= .05f) return Vector2.zero;

            Vector2 facing = toPlayer / distance;
            float preferredRange = Mathf.Max(.75f, Tuning.DroneAttackRange - 1.25f);
            Vector2 radial = facing * Mathf.Clamp((distance - preferredRange) * 1.45f, -2.2f, speed);
            Vector2 tangent = new Vector2(-facing.y, facing.x);
            float strafe = Mathf.Sin(time * 1.1f + enemy.Phase) * 1.35f;
            return Vector2.ClampMagnitude(radial + tangent * strafe, speed);
        }

        private void DetonateDrone(int index, Enemy enemy)
        {
            enemies.RemoveAt(index);
            enemy.DroneDetonated = true;
            TrackDeath(enemy);
            Burst(enemy.Position, 12, .35f);
            Cue?.Invoke(BloomCue.DroneBlast);
            float radius = Tuning.ExplosiveDroneBlastRadius;
            if ((player.Position - enemy.Position).sqrMagnitude <= radius * radius &&
                arena.ClearPath(enemy.Position, player.Position) && player.Hurt(enemy.ImpactDamage, enemy.Position))
                Cue?.Invoke(BloomCue.Hurt);
        }

        private Vector2? NextGate(int enemyArea, int playerArea)
        {
            if (enemyArea == playerArea)
                return null;

            bool goingRight = playerArea > enemyArea;
            BloomDivider divider = arena.Dividers[goingRight ? enemyArea : enemyArea - 1];
            return new Vector2(divider.X + (goingRight ? 1.4f : -1.4f), (divider.GapLow + divider.GapHigh) * .5f);
        }

        private void MoveRiser(Enemy enemy, float dt, Vector2? nextGate)
        {
            Vector2 delta = player.Position - enemy.Position;
            float threatSpeed = Mathf.Min(.85f, (Threat - 1) * .14f);
            float speed = (enemy.IsElite ? 5.2f : 3.8f) + threatSpeed;
            if (enemy.ChargeTime > 0f)
            {
                enemy.ChargeTime -= dt;
                enemy.Velocity = enemy.ShotDirection * (enemy.IsElite ? 10.2f : 7.9f);
            }
            else if (enemy.Telegraph > 0f)
            {
                enemy.Telegraph -= dt;
                enemy.Velocity = Vector2.MoveTowards(enemy.Velocity, Vector2.zero, dt * 22f);
                if (enemy.Telegraph <= 0f)
                    enemy.ChargeTime = enemy.IsElite ? .57f : .48f;
            }
            else
            {
                float weave = Mathf.Sin(time * 2.55f + enemy.Phase) * .85f;
                Vector2 chase = (nextGate ?? player.Position) - enemy.Position;
                Vector2 sway = nextGate.HasValue ? Vector2.zero : new Vector2(-chase.y, chase.x).normalized * weave;
                Vector2 desired = chase.normalized * Mathf.Min(speed, chase.magnitude * 2.2f) + sway;
                enemy.Velocity = Vector2.MoveTowards(enemy.Velocity, desired, dt * 12f);
                enemy.AttackTime -= dt * EnemyAttackRate;
                if (enemy.AttackTime <= 0f && delta.sqrMagnitude < 4.35f * 4.35f && arena.ClearPath(enemy.Position, player.Position))
                {
                    Vector2 lead = delta + Vector2.ClampMagnitude(player.Velocity, 10f) * .14f;
                    enemy.ShotDirection = lead.sqrMagnitude < .01f ? Vector2.up : lead.normalized;
                    enemy.Telegraph = enemy.IsElite ? .28f : .41f;
                    enemy.AttackTime = enemy.IsElite ? 1.55f : 2.65f;
                }
            }
            MoveWithinArea(enemy, dt);
        }

        private void MoveFlier(Enemy enemy, float dt, int enemyArea, Vector2? nextGate)
        {
            if (enemy.IsBoss && Mathf.Abs(player.Position.x - enemy.Position.x) > 27f &&
                TryFindHiddenSpawn(ranged: true, clearance: Mathf.Max(1.6f, ThreatRadius(enemy.Kind)), out Vector2 returnPosition))
            {
                Burst(enemy.Position, 4, .32f);
                enemy.Position = returnPosition;
                enemy.Velocity = Vector2.zero;
                enemy.SpawnTime = .95f;
                enemy.Telegraph = 0f;
                enemy.AttackTime = .85f;
                return;
            }

            float wobble = time * (enemy.IsBoss ? .95f : 1.52f) + enemy.Phase;
            float orbit = enemy.IsBoss ? 3.8f : 2.55f;
            float hover = enemy.IsBoss
                ? (enemy.Telegraph > 0f ? 3.15f : enemy.AttackCount > 0 ? 2.05f : 2.65f)
                : 1.55f;
            Vector2 aim = player.Position + new Vector2(Mathf.Sin(wobble) * orbit, hover + Mathf.Cos(wobble * 1.2f) * .75f);
            Vector2 away = enemy.Position - player.Position;
            if (!enemy.IsBoss && enemy.AttackCount == 0 && away.sqrMagnitude > SkimmerStandOff * SkimmerStandOff &&
                arena.ClearPath(enemy.Position, player.Position))
            {
                // Approach after the opening shot. The pilot can close or swing in first.
                aim.x = player.Position.x + Mathf.Sign(away.x) * SkimmerStandOff;
                aim.y = player.Position.y + 2.25f;
            }
            if (arena.IsStreetMap)
            {
                aim = nextGate ?? (arena.Street.Walkable(aim, enemy.Radius) && arena.ClearPath(enemy.Position, aim)
                    ? aim : player.Position);
            }
            else
            {
                aim.x = Mathf.Clamp(aim.x, AreaLeft(enemyArea) + enemy.Radius, AreaRight(enemyArea) - enemy.Radius);
                aim = ClampAirPosition(nextGate ?? aim, enemy.Radius + .2f);
            }
            float speed = enemy.IsBoss ? 4.65f : (enemy.IsElite ? 5.3f : 4.1f);
            Vector2 motion = Vector2.ClampMagnitude((aim - enemy.Position) * 1.8f, speed);
            bool windingUp = enemy.Telegraph > 0f;
            if (windingUp)
                motion *= .12f;
            enemy.Velocity = Vector2.MoveTowards(enemy.Velocity, motion, dt * (windingUp ? 28f : 12f));
            MoveWithinArea(enemy, dt);
            if (windingUp)
            {
                enemy.Telegraph = Mathf.Max(0f, enemy.Telegraph - dt);
                if (enemy.Telegraph <= 0f)
                    FireEnemyAttack(enemy);
                return;
            }

            enemy.AttackTime -= dt * EnemyAttackRate;
            Vector2 delta = player.Position - enemy.Position;
            if (enemy.AttackTime > 0f || delta.sqrMagnitude > 15f * 15f || !arena.ClearPath(enemy.Position, player.Position))
                return;

            float lead = Mathf.Min(.23f, delta.magnitude * .034f);
            enemy.ShotDirection = (delta + Vector2.ClampMagnitude(player.Velocity, 12f) * lead).normalized;
            if (enemy.ShotDirection.sqrMagnitude < .01f)
                enemy.ShotDirection = Vector2.down;
            enemy.Telegraph = enemy.IsBoss ? .82f : .48f;
            enemy.AttackTime = enemy.IsBoss ? (enemy.Health * 2 < enemy.MaxHealth ? 1.62f : 2.04f) : (enemy.IsElite ? 2.1f : 3.05f);
        }

        private void MoveWithinArea(Enemy enemy, float dt)
        {
            Vector2 start = enemy.Position;
            if (arena.IsStreetMap)
            {
                enemy.Position = arena.Street.Move(start, enemy.Velocity * dt, enemy.Radius);
                enemy.Velocity = (enemy.Position - start) / dt;
                return;
            }
            Vector2 proposed = start + enemy.Velocity * dt;
            Vector2 next = ClampAirPosition(proposed, enemy.Radius);
            if (next.y != proposed.y)
                enemy.Velocity.y = 0f;
            float clearance = enemy.Radius + .025f;
            foreach (BloomDivider divider in arena.Dividers)
            {
                float from = start.x - divider.X;
                float to = next.x - divider.X;
                float lower = divider.GapLow + clearance;
                float upper = divider.GapHigh - clearance;
                bool crossed = from * to < 0f;
                if (crossed)
                {
                    float height = Mathf.Lerp(start.y, next.y, -from / (to - from));
                    if (height < lower || height > upper)
                    {
                        next.x = divider.X + Mathf.Sign(from) * clearance;
                        enemy.Velocity.x = 0f;
                        continue;
                    }
                }

                if (Mathf.Abs(to) >= clearance || next.y >= lower && next.y <= upper)
                    continue;
                if (Mathf.Abs(from) < clearance && start.y >= lower && start.y <= upper)
                {
                    // A body already in the opening slides along its edge until it leaves.
                    next.y = Mathf.Clamp(next.y, lower, upper);
                    enemy.Velocity.y = 0f;
                }
                else
                {
                    next.x = divider.X + Mathf.Sign(from) * clearance;
                    enemy.Velocity.x = 0f;
                }
            }

            enemy.Position = next;
        }

        private void FireEnemyAttack(Enemy enemy)
        {
            enemy.AttackCount++;
            if (enemy.IsBoss)
            {
                bool wide = enemy.AttackCount % 2 == 0;
                int halfCount = wide ? 3 : 2;
                for (int i = -halfCount; i <= halfCount; i++)
                    AddEnemyBolt(enemy, Turn(enemy.ShotDirection, i * (wide ? 19f : 9f)), wide ? 6.4f : 8.35f);
                return;
            }

            if (enemy.IsElite)
            {
                AddEnemyBolt(enemy, Turn(enemy.ShotDirection, -11f), 7.4f);
                AddEnemyBolt(enemy, Turn(enemy.ShotDirection, 11f), 7.4f);
                return;
            }

            AddEnemyBolt(enemy, enemy.ShotDirection, 7.1f);
        }

        private void AddEnemyBolt(Enemy enemy, Vector2 direction, float speed)
        {
            bolts.Add(new Bolt
            {
                Position = enemy.Position + direction * enemy.Radius * .68f,
                Velocity = direction * speed,
                Life = 3.1f,
                Radius = enemy.IsBoss ? .18f : .13f,
                Damage = enemy.ImpactDamage
            });
        }

        private void StrikeMelee(Vector2 direction)
        {
            const float closeGrace = .29f;
            var stats = Tuning.MeleeStats(meleeWeapon, HeavyMelee);
            meleeBuffer = 0f;
            meleeTime = meleeAnimationDuration = meleeWeapon switch
            {
                BloomItem.Crowbar => .16f,
                BloomItem.FireAxe => .36f,
                _ => HeavyMelee ? HeavyMeleeAnimation : QuickMeleeAnimation
            };
            meleeVisualReach = stats.Reach;
            meleeDirection = direction;
            PlayerSwung = true;
            Cue?.Invoke(BloomCue.Melee);
            meleeCooldown = MeleeRecovery(stats.Recovery);
            int damage = stats.Damage + (Level >= 4 ? 1 : 0) + (meleeRank > 1 ? 1 : 0);
            float arcCosine = Mathf.Cos(stats.HalfArc * Mathf.Deg2Rad);

            for (int i = enemies.Count - 1; i >= 0 && !BossDefeated; i--)
            {
                Enemy enemy = enemies[i];
                if (enemy.SpawnTime > 0f)
                    continue;

                Vector2 offset = enemy.Position - player.Position;
                float distance = offset.sqrMagnitude;
                float reach = stats.Reach + enemy.Radius;
                float overlap = enemy.Radius + BloomPlayer.Radius + closeGrace;
                if (distance > reach * reach || (distance > overlap * overlap &&
                    Vector2.Dot(meleeDirection, offset.normalized) < arcCosine) ||
                    !arena.ClearPath(player.Position, enemy.Position))
                    continue;

                HitMelee(i, damage);
            }
        }

        private float MeleeRecovery(float baseDelay)
        {
            float minimum = meleeWeapon switch
            {
                BloomItem.Crowbar => .22f,
                BloomItem.FireAxe => .58f,
                _ => HeavyMelee ? .44f : .29f
            };
            float fastest = Mathf.Min(baseDelay, minimum);
            return Mathf.Max(fastest, baseDelay - (Level - 1) * .011f) / weaponBoost;
        }

        private void TryHitWithHook()
        {
            int damage = Tuning.HookDamage;
            if (damage == 0 || player.HookTravel is not { } travel)
                return;

            int target = -1;
            float closest = float.PositiveInfinity;
            for (int i = 0; i < enemies.Count; i++)
            {
                Enemy enemy = enemies[i];
                if (enemy.SpawnTime > 0f || !CircleSweep(travel.Start, travel.End, enemy.Position,
                    enemy.Radius + HookTipRadius, out float fraction) || fraction >= closest)
                    continue;

                Vector2 contact = Vector2.LerpUnclamped(travel.Start, travel.End, fraction);
                if (!arena.ClearPath(contact, enemy.Position)) continue;

                target = i;
                closest = fraction;
            }
            if (target < 0) return;
            player.RegisterHookHit();
            Burst(Vector2.LerpUnclamped(travel.Start, travel.End, closest), 2, .19f);
            DamageEnemy(target, damage, closeRange: false);
        }

        private void HitMelee(int index, int damage)
        {
            PlayerMeleeHit = true;
            Burst(enemies[index].Position, 2, .19f);
            DamageEnemy(index, damage);
        }

        private void UpdateBolts(float dt)
        {
            for (int i = bolts.Count - 1; i >= 0 && !BossDefeated && player.Health > 0; i--)
            {
                Bolt bolt = bolts[i];
                Vector2 next = bolt.Position + bolt.Velocity * dt;
                bolt.Life -= dt;
                if (bolt.Life <= 0f || next.y < arena.Floor - bolt.Radius || next.y > arena.Ceiling + .45f ||
                    next.x < arena.Left - .45f || next.x > arena.Right + .45f)
                {
                    bolts.RemoveAt(i);
                    continue;
                }

                if (!arena.ClearPath(bolt.Position, next))
                {
                    Burst(ClipToDivider(arena, bolt.Position, next), 2, .15f);
                    bolts.RemoveAt(i);
                    continue;
                }

                if (BoltHitsPlayer(bolt, next))
                {
                    bolts.RemoveAt(i);
                    continue;
                }

                bolt.Position = next;
                bolts[i] = bolt;
            }
        }

        private bool BoltHitsPlayer(Bolt bolt, Vector2 next)
        {
            // Test both trajectories together so fast swings cannot cross a shot between fixed steps.
            if (!CircleSweep(bolt.Position - player.PreviousPosition, next - player.Position, Vector2.zero, BloomPlayer.Radius + bolt.Radius, out _))
                return false;

            if (player.Hurt(bolt.Damage, bolt.Position))
                Cue?.Invoke(BloomCue.Hurt);
            Burst(next, 2, .19f);
            return true;
        }

        private void DamageEnemy(int index, int damage, bool closeRange = true)
        {
            Enemy enemy = enemies[index];
            if (closeRange) enemy.LastCloseRangeHitStep = simulationStep;
            enemy.Health -= damage;
            enemy.Flash = .11f;
            if (enemy.Health > 0)
            {
                Cue?.Invoke(BloomCue.Hit);
                return;
            }

            Kills++;
            UpdateThreatAfterKill();
            Cue?.Invoke(BloomCue.Kill);
            Burst(enemy.Position, enemy.IsBoss ? 9 : 4, enemy.IsBoss ? .50f : .26f);
            enemies.RemoveAt(index);
            if (enemy.IsDrone || enemy.IsZombie) TrackDeath(enemy);
            int amount = enemy.IsBoss ? 8 : enemy.IsElite ? 3 : enemy.IsRiser ? 1 : 2;
            if (experiencePops.Count == 16) experiencePops.RemoveAt(0);
            experiencePops.Add(new ExperiencePop { Position = enemy.Position, Amount = amount, Life = 1f });
            AwardExperience(amount);
            EnemyDefeated?.Invoke(enemy.Position);
            if (enemy.IsBoss)
            {
                boss = null;
                BossDefeated = true;
                ClearHazards();
            }
        }

        private void TrackDeath(Enemy enemy)
        {
            if (deaths.Count >= MaximumDeathVisuals) deaths.RemoveAt(0);
            deaths.Add(enemy);
        }

        private void UpdateThreatAfterKill()
        {
            int increasedThreat = DesiredThreat;
            if (increasedThreat > Threat) ApplyThreat(increasedThreat);
        }

        private void ApplyThreat(int level)
        {
            if (Threat == level) return;
            Threat = level;
            foreach (Enemy enemy in enemies) FitEnemyRadius(enemy);
            threatPulseTime = ThreatPulseDuration;
            spawnTime = Mathf.Min(spawnTime, NextSpawnInterval);
            Cue?.Invoke(BloomCue.Threat);
        }

        private void AwardExperience(int amount)
        {
            Experience += amount;
            while (Experience >= ExperienceToNext)
            {
                Experience -= ExperienceToNext;
                Level++;
                LeveledUp = true;
                player.Restore(player.StandardRecovery);
                Cue?.Invoke(BloomCue.Level);
            }
        }

        internal struct ExperiencePop
        {
            internal Vector2 Position;
            internal int Amount;
            internal float Life;
        }

        private void UpdateExperiencePops(float dt)
        {
            for (int i = experiencePops.Count - 1; i >= 0; i--)
            {
                ExperiencePop pop = experiencePops[i];
                pop.Life -= dt / .85f;
                if (pop.Life <= 0f) experiencePops.RemoveAt(i);
                else experiencePops[i] = pop;
            }
        }

        private void Burst(Vector2 position, int count, float life)
        {
            for (int i = 0; i < count && sparks.Count < 160; i++)
            {
                float angle = EffectRange(0f, 2f * Mathf.PI);
                float duration = life * EffectRange(.48f, 1f);
                sparks.Add(new Spark
                {
                    Position = position,
                    Velocity = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * EffectRange(1.4f, 6.2f),
                    Life = duration,
                    OriginalLife = duration,
                    Size = EffectRange(.075f, .16f)
                });
            }
        }

        private void UpdateSparks(float dt)
        {
            for (int i = sparks.Count - 1; i >= 0; i--)
            {
                Spark spark = sparks[i];
                spark.Life -= dt;
                if (spark.Life <= 0f)
                {
                    sparks.RemoveAt(i);
                    continue;
                }

                spark.Position += spark.Velocity * dt;
                spark.Velocity.y -= 4.5f * dt;
                sparks[i] = spark;
            }
        }

        private static bool CircleSweep(Vector2 start, Vector2 finish, Vector2 center, float radius, out float fraction)
        {
            Vector2 offset = start - center;
            float outside = offset.sqrMagnitude - radius * radius;
            fraction = 0f;
            if (outside <= 0f)
                return true;

            Vector2 motion = finish - start;
            float speedSquared = motion.sqrMagnitude;
            float projected = Vector2.Dot(offset, motion);
            if (speedSquared < .0000001f || projected >= 0f)
                return false;

            float discriminant = projected * projected - speedSquared * outside;
            if (discriminant < 0f)
                return false;

            fraction = (-projected - Mathf.Sqrt(discriminant)) / speedSquared;
            return fraction >= 0f && fraction <= 1f;
        }

        private static float ClosestApproachFraction(Vector2 start, Vector2 finish)
        {
            Vector2 segment = finish - start;
            float lengthSquared = segment.sqrMagnitude;
            if (lengthSquared < .0000001f)
                return 0f;
            return Mathf.Clamp01(-Vector2.Dot(start, segment) / lengthSquared);
        }

        private static bool ClearShotPath(BloomArena arena, Vector2 start, Vector2 end, int muzzleRoof) =>
            muzzleRoof >= 0 ? arena.Street.ClearPathAboveRoof(start, end, muzzleRoof) : arena.ClearPath(start, end);

        private static Vector2 ClipToDivider(BloomArena arena, Vector2 start, Vector2 end, int muzzleRoof = -1)
        {
            if (ClearShotPath(arena, start, end, muzzleRoof))
                return end;

            float first = 0f;
            float last = 1f;
            for (int i = 0; i < 8; i++)
            {
                float half = (first + last) * .5f;
                if (ClearShotPath(arena, start, Vector2.Lerp(start, end, half), muzzleRoof))
                    first = half;
                else
                    last = half;
            }
            return Vector2.Lerp(start, end, first);
        }

        private static Vector2 Turn(Vector2 direction, float degrees)
        {
            float angle = degrees * Mathf.Deg2Rad;
            float cosine = Mathf.Cos(angle);
            float sine = Mathf.Sin(angle);
            return new Vector2(direction.x * cosine - direction.y * sine, direction.x * sine + direction.y * cosine);
        }

        private Vector2 ClampAirPosition(Vector2 point, float margin)
        {
            return new Vector2(Mathf.Clamp(point.x, arena.Left + margin, arena.Right - margin),
                Mathf.Clamp(point.y, arena.Floor + margin, arena.Ceiling - margin));
        }

        private float EffectRange(float min, float max) => Mathf.Lerp(min, max, (float)effectsRandom.NextDouble());

        private float Next(float min, float max) => Mathf.Lerp(min, max, (float)random.NextDouble());

        private sealed class CombatArt
        {
            private sealed class EnemyArt
            {
                public Enemy Owner;
                public Transform Root;
                public BloomShape Body;
                public BloomEnemySpriteView SpriteView;
                public BloomDroneVisual DroneView;
                public BloomShape HealthTrack;
                public BloomShape Health;
                public BloomShape Warning;
            }

            private sealed class EnemyPool
            {
                public readonly List<EnemyArt> Art = new List<EnemyArt>();
                public int Used;
            }

            private readonly BloomPaint paint;
            private readonly Transform enemyLayer;
            private readonly Transform projectileLayer;
            private readonly Transform effectsLayer;
            private readonly Sprite[] riserDeathFrames, skimmerDeathFrames;
            private readonly Dictionary<EnemyKind, EnemyPool> enemyPools = new Dictionary<EnemyKind, EnemyPool>();
            private readonly List<BloomShape> shots = new List<BloomShape>();
            private readonly List<BloomShape> impacts = new List<BloomShape>();
            private readonly BloomShape[] shotgun = new BloomShape[ShotgunPellets];
            private BloomShape melee, rangedRound;
            private bool useMeleeWipe;

            public CombatArt(BloomPaint paint)
            {
                this.paint = paint;
                enemyLayer = paint.Group(paint.Root, "Enemies");
                projectileLayer = paint.Group(paint.Root, "Enemy shots");
                effectsLayer = paint.Group(paint.Root, "Combat effects");
                riserDeathFrames = UsableDeathFrames(paint.Theme.RiserDeathFrames);
                skimmerDeathFrames = UsableDeathFrames(paint.Theme.SkimmerDeathFrames);
            }

            private static Sprite[] UsableDeathFrames(Sprite[] frames) =>
                frames == null ? Array.Empty<Sprite>() : Array.FindAll(frames, frame => frame != null);

            public void Draw(
                List<Enemy> enemies, List<Enemy> deaths, List<Bolt> bolts, List<Spark> sparks,
                float time, BloomArena arena, float blastRadius,
                Vector2 meleeOrigin, Vector2 meleeDirection, float meleeReach, float meleeProgress, BloomItem? meleeWeapon, bool heavyMelee)
            {
                DrawEnemies(enemies, deaths, time, arena, blastRadius);
                DrawShots(bolts);
                DrawImpacts(sparks);
                DrawMelee(meleeOrigin, meleeDirection, meleeReach, meleeProgress, meleeWeapon, heavyMelee);
            }

            private void DrawEnemies(List<Enemy> enemies, List<Enemy> deaths, float time, BloomArena arena, float blastRadius)
            {
                foreach (EnemyPool pool in enemyPools.Values)
                    pool.Used = 0;

                foreach (Enemy enemy in enemies)
                {
                    BloomVisualKind kind = VisualKindFor(enemy.Kind);
                    DrawEnemy(AcquireEnemyArt(enemy, kind), enemy, kind, time, arena, blastRadius);
                }
                foreach (Enemy enemy in deaths)
                {
                    BloomVisualKind kind = VisualKindFor(enemy.Kind);
                    EnemyArt art = AcquireEnemyArt(enemy, kind);
                    if (enemy.IsDrone) DrawDroneDeath(art, enemy, blastRadius);
                    else DrawZombieDeath(art, enemy, kind);
                }

                foreach (EnemyPool pool in enemyPools.Values)
                    for (int i = pool.Used; i < pool.Art.Count; i++)
                    {
                        pool.Art[i].Owner = null;
                        SetVisible(pool.Art[i].Root, false);
                    }
            }

            private EnemyArt AcquireEnemyArt(Enemy enemy, BloomVisualKind kind)
            {
                if (!enemyPools.TryGetValue(enemy.Kind, out EnemyPool pool))
                {
                    pool = new EnemyPool();
                    enemyPools.Add(enemy.Kind, pool);
                }
                if (pool.Used == pool.Art.Count)
                    pool.Art.Add(MakeEnemyArt(kind));

                EnemyArt art = pool.Art[pool.Used++];
                if (art.Owner != enemy)
                {
                    art.Owner = enemy;
                    art.SpriteView?.ResetPose();
                }
                if (!enemy.IsDrone) SetVisible(art.Root, true);
                return art;
            }

            private EnemyArt MakeEnemyArt(BloomVisualKind kind)
            {
                bool explosive = kind == BloomVisualKind.ExplosiveDrone;
                var drone = explosive || kind == BloomVisualKind.RangedDrone ? new BloomDroneVisual(paint, enemyLayer, explosive, 33) : null;
                Transform root = drone?.Root ?? paint.Group(enemyLayer, kind.ToString());
                BloomShape body = drone == null ? Placeholder(root, "Body", kind, 33) : null;
                return new EnemyArt
                {
                    Root = root,
                    Body = body,
                    DroneView = drone,
                    SpriteView = kind is BloomVisualKind.Riser or BloomVisualKind.Skimmer
                        ? body.transform.GetComponentInChildren<BloomEnemySpriteView>(true) : null,
                    HealthTrack = paint.Segment(root, "Health track", Vector2.zero, Vector2.right, .09f, Color.black, 34),
                    Health = paint.Segment(root, "Health", Vector2.zero, Vector2.right, .06f, Color.white, 35),
                    Warning = explosive
                        ? paint.Ring(root, "Blast radius", Vector2.zero, Vector2.one, paint.Theme.Warning, 31)
                        : Placeholder(root, "Attack direction", BloomVisualKind.Telegraph, 31)
                };
            }

            private void DrawEnemy(EnemyArt art, Enemy enemy, BloomVisualKind kind, float time, BloomArena arena, float blastRadius)
            {
                art.Root.localPosition = enemy.Position;
                float radius = enemy.Radius;
                bool arriving = enemy.SpawnTime > 0f;
                bool aiming = enemy.Telegraph > 0f && !arriving;
                bool showHealth = !enemy.IsBoss && !arriving && (enemy.IsElite || enemy.Health < enemy.MaxHealth);
                Color body = paint.Theme.GetColor(kind);
                Color warning = paint.Theme.GetColor(BloomVisualKind.Telegraph);
                if (enemy.Flash > 0f)
                    body = Color.Lerp(body, Color.white, .6f);
                else if (aiming)
                    body = Color.Lerp(body, warning, .3f);

                float scale = arriving ? .72f + Mathf.Sin(time * 16f + enemy.Phase) * .1f : 1f;
                if (arriving)
                    body = Opacity(body, .48f);
                float charge = enemy.IsDrone && aiming ? Mathf.Max(.001f, 1f - enemy.Telegraph / enemy.DroneTelegraphDuration) : 0f;
                if (enemy.IsDrone)
                {
                    Vector2 direction = aiming || enemy.DroneAnimation > 0f ? enemy.ShotDirection : enemy.DroneFacing;
                    float attack = enemy.DroneAnimation / DroneAttackPose;
                    art.DroneView.Present(enemy.Position, direction, time + enemy.Phase, charge, attack, !arriving, radius / enemy.BaseRadius);
                }
                else
                {
                    PlaceGlyph(art.Body, Vector2.zero, radius * 2f * scale, body);
                    if (art.SpriteView != null)
                    {
                        Vector2 direction = aiming || enemy.ChargeTime > 0f ? enemy.ShotDirection : enemy.Velocity;
                        bool moving = !arriving && enemy.Velocity.sqrMagnitude > .12f;
                        art.SpriteView.Present(direction, moving, arriving, enemy.Flash > 0f, time, enemy.Phase);
                    }
                }

                art.HealthTrack.enabled = showHealth;
                art.Health.enabled = showHealth;
                if (showHealth)
                {
                    Vector2 left = new Vector2(-radius * .9f, radius + .24f);
                    Vector2 right = new Vector2(radius * .9f, left.y);
                    BloomPaint.PlaceSegment(art.HealthTrack, left, right, .105f);
                    BloomPaint.PlaceSegment(art.Health, left, Vector2.Lerp(left, right, (float)enemy.Health / enemy.MaxHealth), .059f);
                    art.Health.color = body;
                }

                art.Warning.enabled = aiming;
                if (!aiming)
                    return;

                if (enemy.IsExplosiveDrone)
                {
                    float pulse = .7f + .3f * Mathf.Sin(time * 34f);
                    PlaceGlyph(art.Warning, Vector2.zero, blastRadius * 2f, Opacity(warning, pulse * (.38f + .52f * charge)));
                    return;
                }
                float range = enemy.IsBoss || enemy.IsDrone ? 4.75f : enemy.IsRiser ? 3.4f : 2.9f;
                Vector2 start = enemy.ShotDirection * radius;
                Vector2 end = ClipToDivider(arena, enemy.Position + start, enemy.Position + start + enemy.ShotDirection * range) - enemy.Position;
                BloomPaint.PlaceSegment(art.Warning, start, end, enemy.IsBoss ? .087f : .055f);
                art.Warning.color = Opacity(warning, .63f + .22f * Mathf.Sin(time * 29f));
            }

            private void DrawDroneDeath(EnemyArt art, Enemy enemy, float blastRadius)
            {
                art.HealthTrack.enabled = art.Health.enabled = false;
                art.DroneView.ShowDeath(enemy.Position, enemy.DroneFacing, enemy.DeathAge, visible: true, enemy.Radius / enemy.BaseRadius);
                art.Warning.enabled = enemy.DroneDetonated;
                if (enemy.DroneDetonated)
                {
                    float progress = Mathf.Clamp01(enemy.DeathAge / BloomDroneVisual.DeathDuration);
                    Color tint = Color.Lerp(paint.Theme.Warning, paint.Theme.Reward, progress);
                    PlaceGlyph(art.Warning, Vector2.zero, blastRadius * 2f * Mathf.Lerp(.30f, 1f, progress),
                        Opacity(tint, 1f - progress));
                }
            }

            private void DrawZombieDeath(EnemyArt art, Enemy enemy, BloomVisualKind kind)
            {
                Sprite[] frames = kind == BloomVisualKind.Riser ? riserDeathFrames : skimmerDeathFrames;
                if (art.SpriteView == null || frames.Length == 0)
                {
                    SetVisible(art.Root, false);
                    return;
                }
                art.Root.localPosition = enemy.Position;
                art.HealthTrack.enabled = art.Health.enabled = art.Warning.enabled = false;
                PlaceGlyph(art.Body, Vector2.zero, enemy.Radius * 2f, paint.Theme.GetColor(kind));
                float progress = Mathf.Clamp01(enemy.DeathAge / ZombieDeathDuration);
                int frame = Mathf.Min(frames.Length - 1, Mathf.FloorToInt(progress * frames.Length));
                float opacity = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.82f, 1f, progress));
                art.SpriteView.PresentDeath(frames[frame], enemy.Velocity.x > .05f, opacity);
            }

            private void DrawShots(List<Bolt> bolts)
            {
                while (shots.Count < bolts.Count)
                    shots.Add(Placeholder(projectileLayer, "Bolt", BloomVisualKind.HostileShot, 37));

                Color color = paint.Theme.GetColor(BloomVisualKind.HostileShot);
                for (int i = 0; i < shots.Count; i++)
                {
                    bool active = i < bolts.Count;
                    shots[i].enabled = active;
                    if (!active)
                        continue;

                    Bolt bolt = bolts[i];
                    PlaceGlyph(shots[i], bolt.Position, bolt.Radius * 2.25f, color, Angle(bolt.Velocity));
                }
            }

            private void DrawImpacts(List<Spark> sparks)
            {
                while (impacts.Count < sparks.Count)
                    impacts.Add(Placeholder(effectsLayer, "Impact", BloomVisualKind.Impact, 39));

                Color color = paint.Theme.GetColor(BloomVisualKind.Impact);
                for (int i = 0; i < impacts.Count; i++)
                {
                    bool active = i < sparks.Count;
                    impacts[i].enabled = active;
                    if (!active)
                        continue;

                    Spark spark = sparks[i];
                    float ratio = Mathf.Clamp01(spark.Life / spark.OriginalLife);
                    PlaceGlyph(impacts[i], spark.Position, spark.Size * (.6f + ratio), Opacity(color, ratio));
                }
            }

            private void DrawMelee(Vector2 origin, Vector2 direction, float reach, float progress, BloomItem? weapon, bool heavy)
            {
                if (progress >= 1f)
                {
                    if (melee != null)
                        melee.enabled = false;
                    return;
                }

                var style = paint.Theme.GetStyle(BloomVisualKind.Melee);
                if (melee == null)
                {
                    useMeleeWipe = style.Shape == BloomPrimitive.Arc && style.Prefab == null && style.Sprite == null;
                    melee = useMeleeWipe ? paint.MeleeWipe(effectsLayer, "Melee range", style.Color, 44)
                        : Placeholder(effectsLayer, "Melee range", BloomVisualKind.Melee, 44);
                }
                melee.enabled = true;
                (Color color, float arc, float maximumSpan) = weapon switch
                {
                    BloomItem.Crowbar => (Color.Lerp(style.Color, paint.Theme.Accent, .52f), 43f, 60f),
                    BloomItem.FireAxe => (Color.Lerp(style.Color, paint.Theme.GetColor(BloomVisualKind.FireAxe), .52f), 108f, 143f),
                    _ => (heavy ? Color.Lerp(style.Color, paint.Theme.Reward, .36f) : style.Color,
                        heavy ? 97f : 64f, heavy ? 116f : 92f)
                };
                float sweep = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.12f, .66f, progress));
                float fade = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.55f, 1f, progress));
                float opacity = Mathf.Lerp(.25f, 1f, Mathf.InverseLerp(0f, .22f, progress)) * fade;
                float facing = direction.x < 0f ? -1f : 1f;
                if (useMeleeWipe)
                {
                    float span = Mathf.Lerp(8f, maximumSpan, Mathf.InverseLerp(.12f, .58f, progress));
                    paint.UpdateMeleeWipe(span * Mathf.Lerp(.66f, 1f, fade), facing);
                }
                float size = reach * 2f * Mathf.Lerp(.82f, 1.04f, sweep);
                PlaceGlyph(melee, origin, size, Opacity(color, opacity), Angle(direction) + Mathf.Lerp(-arc, arc, sweep) * facing);
            }

            public void DrawRanged(BloomItem? weapon, Vector2 origin, Vector2[] ends, float remaining)
            {
                bool spread = weapon == BloomItem.Shotgun;
                DrawShotgun(origin, ends, spread ? remaining : 0f);
                DrawRangedRound(weapon, origin, ends[0], spread ? 0f : remaining);
            }

            private void DrawRangedRound(BloomItem? weapon, Vector2 origin, Vector2 end, float remaining)
            {
                if (remaining <= 0f || (end - origin).sqrMagnitude < .0004f)
                {
                    if (rangedRound != null) rangedRound.enabled = false;
                    return;
                }

                bool carbine = weapon == BloomItem.Carbine;
                float progress = 1f - Mathf.Clamp01(remaining / RangedProjectileDuration);
                float opacity = Mathf.Clamp01(remaining / .048f);
                float diameter = carbine ? .19f : .15f;
                Color tint = carbine ? paint.Theme.Accent : paint.Theme.Reward;
                Color color = Opacity(Color.Lerp(tint, Color.white, .36f), opacity);
                Vector2 position = Vector2.Lerp(origin, end, progress);
                var bullet = rangedRound ??= paint.Disc(effectsLayer, "Ranged round", position, Vector2.one * diameter, color, 44);
                bullet.enabled = true;
                PlaceGlyph(bullet, position, diameter, color);
            }

            private void DrawShotgun(Vector2 origin, Vector2[] ends, float remaining)
            {
                const float pelletLength = .28f;
                const float initialTipLength = .075f;
                float progress = 1f - Mathf.Clamp01(remaining / RangedProjectileDuration);
                float opacity = Mathf.Clamp01(remaining / .048f);
                Color color = Color.Lerp(paint.Theme.Reward, Color.white, .38f);
                for (int i = 0; i < shotgun.Length; i++)
                {
                    Vector2 path = ends[i] - origin;
                    if (remaining <= 0f || path.sqrMagnitude < .0004f)
                    {
                        if (shotgun[i] != null) shotgun[i].enabled = false;
                        continue;
                    }

                    float distance = path.magnitude;
                    float tipDistance = Mathf.Lerp(Mathf.Min(initialTipLength, distance), distance, progress);
                    Vector2 direction = path / distance;
                    Vector2 tip = origin + direction * tipDistance;
                    Vector2 tail = origin + direction * Mathf.Max(0f, tipDistance - pelletLength);
                    var pellet = shotgun[i] ??= paint.Segment(effectsLayer, "Shotgun pellet " + (i + 1), tail, tip, .07f, color, 44);
                    pellet.enabled = true;
                    pellet.color = Opacity(color, opacity);
                    BloomPaint.PlaceSegment(pellet, tail, tip, .052f + .02f * opacity);
                }
            }

            private BloomShape Placeholder(Transform parent, string name, BloomVisualKind kind, int order)
                => paint.Placeholder(parent, name, kind, Vector2.zero, Vector2.one, order);

            private static BloomVisualKind VisualKindFor(EnemyKind kind) => kind switch
            {
                EnemyKind.Riser => BloomVisualKind.Riser,
                EnemyKind.Skimmer => BloomVisualKind.Skimmer,
                EnemyKind.EliteRiser => BloomVisualKind.EliteRiser,
                EnemyKind.EliteSkimmer => BloomVisualKind.EliteSkimmer,
                EnemyKind.RangedDrone => BloomVisualKind.RangedDrone,
                EnemyKind.ExplosiveDrone => BloomVisualKind.ExplosiveDrone,
                _ => BloomVisualKind.Warden
            };

            private static void SetVisible(Transform root, bool visible)
            {
                if (root.gameObject.activeSelf != visible)
                    root.gameObject.SetActive(visible);
            }

            private static Color Opacity(Color color, float opacity)
            {
                color.a *= opacity;
                return color;
            }

            private static float Angle(Vector2 direction) => Mathf.Atan2(direction.y, direction.x) * Mathf.Rad2Deg;

            private static void PlaceGlyph(BloomShape shape, Vector2 position, float diameter, Color color, float angle = 0f)
            {
                Transform glyph = shape.transform;
                glyph.localPosition = position;
                glyph.localScale = new Vector3(diameter, diameter, 1f);
                glyph.localRotation = Quaternion.Euler(0f, 0f, angle);
                shape.color = color;
            }
        }
    }
}
