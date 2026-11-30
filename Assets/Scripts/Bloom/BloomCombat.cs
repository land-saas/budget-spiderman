using System;
using System.Collections.Generic;
using UnityEngine;

namespace Bloom
{
    internal sealed class BloomCombat
    {
        private const float HookTipRadius = .14f;
        private const float SpawnRetryTime = .35f;
        private const float SkimmerStandOff = 7.2f;
        private const float MeleeFlashDuration = .13f;
        private const float ShotgunFlashDuration = .11f;
        private const float ShotgunPelletSpacing = 7f;
        private const int ShotgunPellets = 5;
        internal const float ShotgunRange = 6.2f;
        private enum EnemyKind { Riser, Skimmer, EliteRiser, EliteSkimmer, Boss }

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
            public float Radius;
            public float SpawnTime;
            public float AttackTime;
            public float Telegraph;
            public float ContactDelay;
            public float ChargeTime;
            public float RouteTime;
            public int LastDashStrike = -1;
            public int LastCloseRangeHitStep = -1;
            public bool InSwingContact;
            public float NextSwingMelee;
            public float Flash;
            public float Phase;
            public int AttackCount;
            public int Health;
            public int MaxHealth;

            public bool IsBoss => Kind == EnemyKind.Boss;
            public bool IsElite => Kind == EnemyKind.EliteRiser || Kind == EnemyKind.EliteSkimmer;
            public bool IsRiser => Kind == EnemyKind.Riser || Kind == EnemyKind.EliteRiser;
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

        private readonly List<Enemy> enemies = new List<Enemy>(24);
        private readonly List<Bolt> bolts = new List<Bolt>(56);
        private readonly List<Spark> sparks = new List<Spark>(160);
        private readonly List<ExperiencePop> experiencePops = new List<ExperiencePop>(16);
        private readonly List<int> shotgunHits = new List<int>(24);
        private readonly Vector2[] shotgunEnds = new Vector2[ShotgunPellets];
        private readonly BloomArena arena;
        private readonly BloomPlayer player;
        private readonly CombatArt art;
        private readonly BloomGameplaySettings settings;
        private System.Random random;
        private System.Random spawnRandom;
        private System.Random effectsRandom;
        private Rect visibleWorld;
        private bool heavyMelee;
        private float meleeCooldown;
        private float meleeBuffer;
        private float meleeTime;
        private float meleeVisualReach;
        private Vector2 meleeDirection;
        private Vector2 shotgunOrigin;
        private float shotgunCooldown, shotgunReloadTime, shotgunTime;
        private float weaponBoost = 1f;
        private float time;
        private float spawnTime;
        private float bossDelay;
        private int spawned;
        private int simulationStep;
        private int depth;
        private int reachedTownArea;
        private int nextEliteLevel;
        private Enemy boss;
        private BloomStopKind stop;
        private StopRules rules;

        public int FuelRequired => BloomRoute.FuelFor(stop, settings);
        public int Kills { get; private set; }
        public int Level { get; private set; }
        public int Threat { get; private set; }
        public int Experience { get; private set; }
        public int ExperienceToNext => 3 + (Level - 1) * 2;
        internal IReadOnlyList<ExperiencePop> ExperiencePops => experiencePops;
        public int Fuel { get; private set; }
        public bool StopCleared => stop == BloomStopKind.Warden ? BossDefeated : Fuel >= FuelRequired;
        public bool BossIncoming => stop == BloomStopKind.Warden && boss == null && !BossDefeated;
        public bool BossActive => boss != null;
        public bool BossDefeated { get; private set; }
        public bool PlayerSwingHit { get; private set; }
        public bool FuelCollected { get; private set; }
        public bool LeveledUp { get; private set; }
        public bool PlayerSwung { get; private set; }
        public bool PlayerMeleeHit { get; private set; }
        public bool PlayerAutomaticMeleeHit { get; private set; }
        public bool MeleeReady => meleeCooldown <= 0f;
        public bool MeleeActive => meleeTime > 0f;
        public float MeleeReach => heavyMelee ? Tuning.HeavyReach : Tuning.LightReach;
        internal bool ShotgunReady => shotgunCooldown <= 0f;
        internal bool ShotgunActive => shotgunTime > 0f;
        internal float ShotgunCharge => ShotgunReady ? 1f : 1f - Mathf.Clamp01(shotgunCooldown / shotgunReloadTime);
        internal static float ShotgunRecovery(int rank) => rank > 1 ? 1.10f : 1.35f;
        private int MeleeDamage => (heavyMelee ? Tuning.HeavyDamage : Tuning.LightDamage) + (Level >= 4 ? 1 : 0);
        private BloomGameplaySettings.CombatTuning Tuning => settings.Combat;
        public int EnemyCount => enemies.Count;
        public int RisingEnemyCount => CountEnemies(enemy => enemy.IsRiser);
        public int SkimmerCount => CountEnemies(enemy => !enemy.IsRiser && !enemy.IsBoss);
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
            nextEliteLevel = 3;
            Kills = 0;
            Level = 1;
            Experience = 0;
            weaponBoost = 1f;
            BeginStop(seed, 0, BloomStopKind.Relay);
        }

        public void BeginStop(int seed, int depth, BloomStopKind kind)
        {
            this.depth = Mathf.Max(0, depth);
            stop = kind;
            rules = RulesFor(kind);
            int stopSeed = unchecked(seed + depth * 839 + (int)kind * 1327);
            random = new System.Random(stopSeed);
            spawnRandom = new System.Random(unchecked(stopSeed + 1439));
            effectsRandom = new System.Random(unchecked(stopSeed + 269));
            enemies.Clear();
            bolts.Clear();
            sparks.Clear();
            experiencePops.Clear();
            time = 0f;
            spawnTime = kind == BloomStopKind.Town ? Tuning.TownOpeningDelay : kind == BloomStopKind.Relay ? 1.0f : .82f;
            meleeCooldown = meleeBuffer = meleeTime = 0f;
            meleeDirection = Vector2.right;
            shotgunCooldown = shotgunReloadTime = shotgunTime = 0f;
            bossDelay = Tuning.WardenArrivalDelay;
            spawned = 0;
            simulationStep = 0;
            reachedTownArea = 0;
            Threat = RisingThreat();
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

        private int RisingThreat() => Mathf.Clamp(Level + depth + reachedTownArea + Mathf.FloorToInt(time / 45f), 1, 8);

        private void ClearFrameEvents()
        {
            PlayerSwingHit = false;
            FuelCollected = false;
            LeveledUp = false;
            PlayerSwung = false;
            PlayerMeleeHit = false;
            PlayerAutomaticMeleeHit = false;
        }

        public void Step(float dt, Rect cameraBounds, int shotgunRank = 0, bool hammerEquipped = true)
        {
            visibleWorld = cameraBounds;
            ClearFrameEvents();
            simulationStep++;
            time += dt;
            meleeCooldown = Mathf.Max(0f, meleeCooldown - dt);
            meleeTime = hammerEquipped ? Mathf.Max(0f, meleeTime - dt) : 0f;
            shotgunCooldown = Mathf.Max(0f, shotgunCooldown - dt);
            shotgunTime = Mathf.Max(0f, shotgunTime - dt);
            if (player.ConsumeShotgun()) TryFireShotgun(shotgunRank);
            bool pressedMelee = player.ConsumeMelee();
            meleeBuffer = hammerEquipped ? (pressedMelee ? .11f : Mathf.Max(0f, meleeBuffer - dt)) : 0f;
            if (player.Health > 0 && MeleeReady && meleeBuffer > 0f)
                StrikeMelee();
            if (!BossDefeated && player.Health > 0)
                TryHitWithHook();
            if (!BossDefeated && player.Health > 0)
            {
                if (stop == BloomStopKind.Town)
                    reachedTownArea = Mathf.Max(reachedTownArea, arena.AreaAt(player.Position.x));
                Threat = RisingThreat();
                UpdateSpawning(dt);
                UpdateEnemies(dt, hammerEquipped);
                if (!BossDefeated && player.Health > 0)
                    UpdateBolts(dt);
            }
            UpdateSparks(dt);
            UpdateExperiencePops(dt);
        }

        public void Render()
        {
            art.Draw(enemies, bolts, sparks, time, arena, player.Position, meleeDirection, meleeVisualReach, meleeTime);
            art.DrawShotgun(shotgunOrigin, shotgunEnds, shotgunTime);
        }

        public void SetHeavyMelee(bool enabled) => heavyMelee = enabled;

        public void SetWeaponBoost(float multiplier) => weaponBoost = Mathf.Clamp(multiplier, .5f, 2f);

#if UNITY_EDITOR || BLOOM_PLAYTEST
        internal void AddTestRiser(Vector2 position)
        {
            var enemy = MakeEnemy(EnemyKind.Riser, position);
            enemy.SpawnTime = 0f;
            enemy.AttackTime = 5f;
            enemies.Add(enemy);
        }

        internal int TestEnemyHealth(int index) => enemies[index].Health;

        internal void DefeatTestEnemy(int index) => DamageEnemy(index, enemies[index].Health, closeRange: false);
#endif

        internal bool TryFireShotgun(int equippedRank)
        {
            if (equippedRank <= 0 || !ShotgunReady || player.Health <= 0 || BossDefeated)
                return false;

            shotgunCooldown = shotgunReloadTime = ShotgunRecovery(equippedRank);
            shotgunTime = ShotgunFlashDuration;
            shotgunOrigin = player.Position;
            shotgunHits.Clear();
            for (int i = 0; i < enemies.Count; i++) shotgunHits.Add(0);
            for (int pellet = 0; pellet < shotgunEnds.Length; pellet++)
            {
                Vector2 direction = Turn(player.Aim, (pellet - (ShotgunPellets - 1) * .5f) * ShotgunPelletSpacing);
                Vector2 limit = ShotgunRayLimit(shotgunOrigin, direction);
                Vector2 end = ClipToDivider(arena, shotgunOrigin, limit);
                float nearest = float.PositiveInfinity;
                int target = -1;
                for (int i = 0; i < enemies.Count; i++)
                {
                    Enemy enemy = enemies[i];
                    if (enemy.SpawnTime > 0f || !CircleSweep(shotgunOrigin, end, enemy.Position, enemy.Radius, out float hit) ||
                        hit >= nearest || !arena.ClearPath(shotgunOrigin, enemy.Position))
                        continue;

                    nearest = hit;
                    target = i;
                }

                if (target >= 0)
                {
                    shotgunHits[target]++;
                    end = Vector2.Lerp(shotgunOrigin, end, nearest);
                }
                shotgunEnds[pellet] = end;
            }

            Cue?.Invoke(BloomCue.Shotgun);
            Burst(shotgunOrigin + player.Aim * .28f, 3, .18f);
            // Count every pellet first so removing one enemy cannot expose a target behind it in this shot.
            for (int i = enemies.Count - 1; i >= 0 && !BossDefeated; i--)
            {
                int hits = shotgunHits[i];
                if (hits == 0) continue;
                Burst(enemies[i].Position, 2, .21f);
                DamageEnemy(i, hits + (equippedRank > 1 ? 1 : 0), closeRange: false);
            }
            return true;
        }

        private Vector2 ShotgunRayLimit(Vector2 origin, Vector2 direction)
        {
            float distance = ShotgunRange;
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
            if (BossIncoming)
            {
                bossDelay -= dt;
                if (bossDelay > 0f) return;
                if (!TryFindHiddenSpawn(ranged: true, clearance: 1.6f, out Vector2 position))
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
            int limit = Mathf.Min(Tuning.MaximumEnemies, boss != null ? 4 : 4 + Threat * 2);
            if (spawnTime > 0f || enemies.Count >= limit)
                return;

            bool elite = Level >= nextEliteLevel || (Threat >= 3 && Next(0f, 1f) < rules.EliteChance);
            float skimmerChance = rules.SkimmerChance + reachedTownArea * .05f;
            bool ranged = boss != null || spawned >= 1 && (spawned == 2 || Next(0f, 1f) < skimmerChance);
            EnemyKind kind = ranged
                ? (elite ? EnemyKind.EliteSkimmer : EnemyKind.Skimmer)
                : (elite ? EnemyKind.EliteRiser : EnemyKind.Riser);

            if (!TryFindHiddenSpawn(ranged, .8f, out Vector2 spawn))
            {
                spawnTime = SpawnRetryTime;
                return;
            }
            spawnTime = (boss != null ? rules.Interval : Mathf.Max(1.12f, rules.Interval - Threat * .24f))
                * Tuning.SpawnIntervalMultiplier;
            if (StopCleared)
                spawnTime *= 1.28f;
            if (Level >= nextEliteLevel)
                nextEliteLevel = Level + 2;
            enemies.Add(MakeEnemy(kind, spawn));
            spawned++;
        }

        private bool TryFindHiddenSpawn(bool ranged, float clearance, out Vector2 spawn) =>
            TryFindHiddenSpawn(ranged, clearance, buffer: 1.1f, out spawn) ||
            TryFindHiddenSpawn(ranged, clearance, buffer: .2f, out spawn);

        private bool TryFindHiddenSpawn(bool ranged, float clearance, float buffer, out Vector2 spawn)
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
                        if (score >= best || arena.Street.NextWaypoint(position, origin, .55f) == position) continue;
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

        private Enemy MakeEnemy(EnemyKind kind, Vector2 position)
        {
            int health = Tuning.RegularHealth;
            float radius = .4f;
            float spawnTime = .65f;
            switch (kind)
            {
                case EnemyKind.Skimmer:
                    radius = .46f;
                    break;
                case EnemyKind.EliteRiser:
                case EnemyKind.EliteSkimmer:
                    health = Tuning.EliteHealth;
                    radius = .64f;
                    spawnTime = .9f;
                    break;
                case EnemyKind.Boss:
                    health = Tuning.WardenHealth;
                    radius = 1.14f;
                    spawnTime = 1.45f;
                    break;
            }

            float openingAttack = kind switch
            {
                EnemyKind.Boss => 1.3f,
                EnemyKind.Skimmer or EnemyKind.EliteSkimmer => Next(.50f, .86f),
                _ => Next(1.15f, 2.5f)
            };
            return new Enemy
            {
                Kind = kind,
                Position = position,
                Radius = radius,
                Health = health,
                MaxHealth = health,
                SpawnTime = spawnTime,
                AttackTime = openingAttack,
                Phase = Next(0f, 2f * Mathf.PI)
            };
        }

        private void UpdateEnemies(float dt, bool hammerEquipped)
        {
            int playerArea = DividerAreaAt(player.Position.x);
            for (int i = enemies.Count - 1; i >= 0 && !BossDefeated && player.Health > 0; i--)
            {
                Enemy enemy = enemies[i];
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
                Vector2? nextGate = arena.IsStreetMap ? StreetWaypoint(enemy, dt) : NextGate(enemyArea, playerArea);
                if (enemy.IsRiser)
                    MoveRiser(enemy, dt, nextGate);
                else
                    MoveFlier(enemy, dt, enemyArea, nextGate);
                if (enemy.SpawnTime > 0f)
                    continue;

                float touchRadius = enemy.Radius + BloomPlayer.Radius;
                Vector2 closest = ClosestPoint(player.PreviousPosition - previousEnemy, player.Position - enemy.Position, Vector2.zero);
                float separation = closest.sqrMagnitude;
                float strikeRadius = touchRadius + .22f;
                float releaseRadius = strikeRadius + .15f;
                if (!player.SwingingForMelee || (player.Position - enemy.Position).sqrMagnitude > releaseRadius * releaseRadius)
                    enemy.InSwingContact = false;
                if (separation >= strikeRadius * strikeRadius || !arena.ClearPath(player.Position, enemy.Position))
                    continue;

                if (player.DashStriking && enemy.LastDashStrike != player.StrikeId)
                {
                    enemy.LastDashStrike = player.StrikeId;
                    enemy.ContactDelay = Mathf.Max(enemy.ContactDelay, .3f);
                    if (enemy.LastCloseRangeHitStep != simulationStep)
                    {
                        PlayerSwingHit = true;
                        DamageEnemy(i, 3 + Mathf.Min(Level / 4, 2));
                    }
                }
                else if (hammerEquipped && player.SwingingForMelee && TrySwingMelee(i, enemy))
                    continue;
                else if (separation < touchRadius * touchRadius && enemy.ContactDelay <= 0f)
                {
                    enemy.ContactDelay = .75f;
                    if (player.Hurt(Tuning.ContactDamage, enemy.Position))
                        Cue?.Invoke(BloomCue.Hurt);
                }
            }
        }

        private Vector2? StreetWaypoint(Enemy enemy, float dt)
        {
            enemy.RouteTime -= dt;
            if (enemy.RouteTime <= 0f || (enemy.Waypoint - enemy.Position).sqrMagnitude < .18f)
            {
                enemy.RouteTime = .38f;
                enemy.Waypoint = arena.Street.NextWaypoint(enemy.Position, player.Position, enemy.Radius);
            }
            return (enemy.Waypoint - player.Position).sqrMagnitude < 1.25f ? null : enemy.Waypoint;
        }

        private bool TrySwingMelee(int index, Enemy enemy)
        {
            if (enemy.InSwingContact)
                return false;

            enemy.InSwingContact = true;
            if (time < enemy.NextSwingMelee)
                return false;

            float recovery = MeleeRecovery();
            enemy.NextSwingMelee = time + recovery;
            enemy.ContactDelay = Mathf.Max(enemy.ContactDelay, .3f);
            if (enemy.LastCloseRangeHitStep == simulationStep)
                return true;

            // Passing several targets in one step is a single visible strike.
            if (!PlayerMeleeHit)
                StartMelee(player.Position - player.PreviousPosition, heavyMelee ? 1.1f : 1.25f);
            meleeCooldown = Mathf.Max(meleeCooldown, recovery);
            PlayerSwingHit = true;
            PlayerAutomaticMeleeHit = true;
            HitMelee(index, MeleeDamage);
            return true;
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
                enemy.AttackTime -= dt;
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
                TryFindHiddenSpawn(ranged: true, clearance: 1.6f, out Vector2 returnPosition))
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

            enemy.AttackTime -= dt;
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
                Damage = Tuning.ProjectileDamage
            });
        }

        private void StrikeMelee()
        {
            const float closeGrace = .29f;
            StartMelee(player.Aim, MeleeReach);
            meleeCooldown = MeleeRecovery();
            int damage = MeleeDamage;
            float arcCosine = Tuning.MeleeArcCosine;

            for (int i = enemies.Count - 1; i >= 0 && !BossDefeated; i--)
            {
                Enemy enemy = enemies[i];
                if (enemy.SpawnTime > 0f)
                    continue;

                Vector2 offset = enemy.Position - player.Position;
                float distance = offset.sqrMagnitude;
                float reach = MeleeReach + enemy.Radius;
                float overlap = enemy.Radius + BloomPlayer.Radius + closeGrace;
                if (distance > reach * reach || (distance > overlap * overlap &&
                    Vector2.Dot(meleeDirection, offset.normalized) < arcCosine) ||
                    !arena.ClearPath(player.Position, enemy.Position))
                    continue;

                HitMelee(i, damage);
            }
        }

        private float MeleeRecovery()
        {
            float baseDelay = heavyMelee ? Tuning.HeavyRecovery : Tuning.LightRecovery;
            float fastest = Mathf.Min(baseDelay, heavyMelee ? .44f : .29f);
            return Mathf.Max(fastest, baseDelay - (Level - 1) * .011f) / weaponBoost;
        }

        private void StartMelee(Vector2 direction, float visualReach)
        {
            meleeBuffer = 0f;
            meleeTime = MeleeFlashDuration;
            meleeVisualReach = visualReach;
            meleeDirection = direction.sqrMagnitude > .00001f ? direction.normalized : Vector2.right;
            bool alreadySwung = PlayerSwung;
            PlayerSwung = true;
            if (!alreadySwung)
                Cue?.Invoke(BloomCue.Melee);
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
            Cue?.Invoke(BloomCue.Kill);
            Burst(enemy.Position, enemy.IsBoss ? 9 : 4, enemy.IsBoss ? .50f : .26f);
            enemies.RemoveAt(index);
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

        private void AwardExperience(int amount)
        {
            Experience += amount;
            while (Experience >= ExperienceToNext)
            {
                Experience -= ExperienceToNext;
                Level++;
                Threat = RisingThreat();
                LeveledUp = true;
                player.Restore(player.StandardRecovery);
                Cue?.Invoke(BloomCue.Level);
                spawnTime = Mathf.Min(spawnTime, 1.2f);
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

        private static Vector2 ClosestPoint(Vector2 start, Vector2 finish, Vector2 point)
        {
            Vector2 segment = finish - start;
            float lengthSquared = segment.sqrMagnitude;
            if (lengthSquared < .0000001f)
                return start;
            return start + segment * Mathf.Clamp01(Vector2.Dot(point - start, segment) / lengthSquared);
        }

        private static Vector2 ClipToDivider(BloomArena arena, Vector2 start, Vector2 end)
        {
            if (arena.ClearPath(start, end))
                return end;

            float first = 0f;
            float last = 1f;
            for (int i = 0; i < 8; i++)
            {
                float half = (first + last) * .5f;
                if (arena.ClearPath(start, Vector2.Lerp(start, end, half)))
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
            private readonly Dictionary<EnemyKind, EnemyPool> enemyPools = new Dictionary<EnemyKind, EnemyPool>();
            private readonly List<BloomShape> shots = new List<BloomShape>();
            private readonly List<BloomShape> impacts = new List<BloomShape>();
            private readonly BloomShape[] shotgun = new BloomShape[ShotgunPellets];
            private BloomShape melee;
            private Transform hammerSwing;

            public CombatArt(BloomPaint paint)
            {
                this.paint = paint;
                enemyLayer = paint.Group(paint.Root, "Enemies");
                projectileLayer = paint.Group(paint.Root, "Enemy shots");
                effectsLayer = paint.Group(paint.Root, "Combat effects");
            }

            public void Draw(
                List<Enemy> enemies, List<Bolt> bolts, List<Spark> sparks, float time, BloomArena arena,
                Vector2 meleeOrigin, Vector2 meleeDirection, float meleeReach, float meleeTime)
            {
                DrawEnemies(enemies, time, arena);
                DrawShots(bolts);
                DrawImpacts(sparks);
                DrawMelee(meleeOrigin, meleeDirection, meleeReach, meleeTime);
            }

            private void DrawEnemies(List<Enemy> enemies, float time, BloomArena arena)
            {
                foreach (EnemyPool pool in enemyPools.Values)
                    pool.Used = 0;

                foreach (Enemy enemy in enemies)
                {
                    if (!enemyPools.TryGetValue(enemy.Kind, out EnemyPool pool))
                    {
                        pool = new EnemyPool();
                        enemyPools.Add(enemy.Kind, pool);
                    }

                    BloomVisualKind kind = VisualKindFor(enemy.Kind);
                    if (pool.Used == pool.Art.Count)
                        pool.Art.Add(MakeEnemyArt(kind));

                    EnemyArt art = pool.Art[pool.Used++];
                    if (art.Owner != enemy)
                    {
                        art.Owner = enemy;
                        art.SpriteView?.ResetPose();
                    }
                    SetVisible(art.Root, true);
                    DrawEnemy(art, enemy, kind, time, arena);
                }

                foreach (EnemyPool pool in enemyPools.Values)
                    for (int i = pool.Used; i < pool.Art.Count; i++)
                    {
                        pool.Art[i].Owner = null;
                        SetVisible(pool.Art[i].Root, false);
                    }
            }

            private EnemyArt MakeEnemyArt(BloomVisualKind kind)
            {
                Transform root = paint.Group(enemyLayer, kind.ToString());
                BloomShape body = Placeholder(root, "Body", kind, 33);
                return new EnemyArt
                {
                    Root = root,
                    Body = body,
                    SpriteView = kind is BloomVisualKind.Riser or BloomVisualKind.Skimmer
                        ? body.transform.GetComponentInChildren<BloomEnemySpriteView>(true) : null,
                    HealthTrack = paint.Segment(root, "Health track", Vector2.zero, Vector2.right, .09f, Color.black, 34),
                    Health = paint.Segment(root, "Health", Vector2.zero, Vector2.right, .06f, Color.white, 35),
                    Warning = Placeholder(root, "Attack direction", BloomVisualKind.Telegraph, 31)
                };
            }

            private void DrawEnemy(EnemyArt art, Enemy enemy, BloomVisualKind kind, float time, BloomArena arena)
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
                PlaceGlyph(art.Body, Vector2.zero, radius * 2f * scale, body);
                if (art.SpriteView != null)
                {
                    Vector2 direction = aiming || enemy.ChargeTime > 0f ? enemy.ShotDirection : enemy.Velocity;
                    bool moving = !arriving && enemy.Velocity.sqrMagnitude > .12f;
                    art.SpriteView.Present(direction, moving, arriving, enemy.Flash > 0f, time, enemy.Phase);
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

                float range = enemy.IsBoss ? 4.75f : enemy.IsRiser ? 3.4f : 2.9f;
                Vector2 start = enemy.ShotDirection * radius;
                Vector2 end = ClipToDivider(arena, enemy.Position + start, enemy.Position + start + enemy.ShotDirection * range) - enemy.Position;
                BloomPaint.PlaceSegment(art.Warning, start, end, enemy.IsBoss ? .087f : .055f);
                art.Warning.color = Opacity(warning, .63f + .22f * Mathf.Sin(time * 29f));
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

            private void DrawMelee(Vector2 origin, Vector2 direction, float reach, float remaining)
            {
                if (remaining <= 0f)
                {
                    if (melee != null)
                        melee.enabled = false;
                    if (hammerSwing != null)
                        SetVisible(hammerSwing, false);
                    return;
                }

                melee ??= Placeholder(effectsLayer, "Melee range", BloomVisualKind.Melee, 44);
                melee.enabled = true;
                Color color = paint.Theme.GetColor(BloomVisualKind.Melee);
                PlaceGlyph(melee, origin, reach * 2f, Opacity(color, Mathf.Clamp01(.25f + remaining / MeleeFlashDuration)), Angle(direction));

                hammerSwing ??= CreateHammerSwing();
                SetVisible(hammerSwing, true);
                float timeLeft = Mathf.Clamp01(remaining / MeleeFlashDuration);
                float sweep = Mathf.Lerp(-48f, 64f, 1f - timeLeft * timeLeft);
                float scale = Mathf.Clamp(reach * .8f, .92f, 1.65f);
                hammerSwing.localPosition = origin;
                hammerSwing.localRotation = Quaternion.Euler(0f, 0f, Angle(direction) + sweep);
                hammerSwing.localScale = new Vector3(scale, scale, 1f);
            }

            private Transform CreateHammerSwing()
            {
                Transform swing = paint.Group(effectsLayer, "Hammer swing");
                BloomVisualKind kind = BloomVisualKind.Hammer;
                if (paint.Theme.GetStyle(kind).Prefab != null || BloomItemArt.SpriteFor(kind, paint.Theme) != null)
                {
                    paint.Placeholder(swing, "Hammer", kind, new Vector2(.68f, 0f), Vector2.one * 1.22f, 46);
                    return swing;
                }

                var hilt = new Vector2(.19f, 0f);
                var tip = new Vector2(1.06f, 0f);
                var headBottom = new Vector2(.99f, -.33f);
                var headTop = new Vector2(.99f, .33f);
                paint.Segment(swing, "Handle outline", hilt, tip, .245f, BloomPaint.Ink, 45);
                paint.Segment(swing, "Hammer handle", hilt, tip, .145f, paint.Theme.Reward, 46);
                paint.Segment(swing, "Head outline", headBottom, headTop, .41f, BloomPaint.Ink, 46);
                paint.Segment(swing, "Hammer head", headBottom + Vector2.up * .045f, headTop + Vector2.down * .045f,
                    .30f, paint.Theme.GetColor(kind), 47);
                return swing;
            }

            public void DrawShotgun(Vector2 origin, Vector2[] ends, float remaining)
            {
                float opacity = remaining / ShotgunFlashDuration;
                Color color = Color.Lerp(paint.Theme.Reward, Color.white, .38f);
                for (int i = 0; i < shotgun.Length; i++)
                {
                    if (remaining <= 0f || (ends[i] - origin).sqrMagnitude < .01f)
                    {
                        if (shotgun[i] != null) shotgun[i].enabled = false;
                        continue;
                    }

                    var streak = shotgun[i] ??= paint.Segment(effectsLayer, "Shotgun pellet", origin, ends[i], .065f, color, 44);
                    streak.enabled = true;
                    streak.color = Opacity(color, opacity);
                    Vector2 start = Vector2.MoveTowards(origin, ends[i], .23f);
                    BloomPaint.PlaceSegment(streak, start, ends[i], .04f + .036f * opacity);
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
