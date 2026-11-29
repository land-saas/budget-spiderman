using UnityEngine;
using Object = UnityEngine.Object;

namespace Bloom
{
    internal sealed class BloomFuel
    {
        private readonly BloomPaint paint;
        private readonly BloomArena arena;
        private readonly BloomPlayer player;
        private readonly BloomCombat combat;
        private readonly BloomGameplaySettings settings;
        private Cache[] caches = System.Array.Empty<Cache>();
        private Transform field;
        private Cache nearbyReserve;
        private Cache activeReserve;
        private float siphonElapsed;

        private sealed class Cache
        {
            internal Vector2 Position;
            internal BloomShape Visual;
            internal BloomShape Outline;
            internal bool Reserve;
            internal bool Discovered;
            internal bool Collected;
        }

        internal int Count => caches.Length;
        internal int CollectedCount { get; private set; }
        internal int Remaining => Count - CollectedCount;
        internal bool NearbyReserve => nearbyReserve != null;
        internal bool Siphoning => activeReserve != null;
        internal float SiphonProgress => Siphoning ? Mathf.Clamp01(siphonElapsed / SiphonDuration) : 0f;
        internal float SiphonDuration => settings.Fuel.SiphonDuration;
        internal float PickupRadius => settings.Fuel.PickupRadius;

        internal BloomFuel(BloomPaint paint, BloomArena arena, BloomPlayer player, BloomCombat combat,
            BloomGameplaySettings settings = null)
        {
            this.paint = paint;
            this.arena = arena;
            this.player = player;
            this.combat = combat;
            this.settings = BloomGameplaySettings.Resolve(settings);
        }

        internal void Reset()
        {
            if (field != null)
            {
                field.gameObject.SetActive(false);
                Object.Destroy(field.gameObject);
            }

            field = paint.Group(paint.Root, "Fuel caches");
            CollectedCount = 0;
            nearbyReserve = null;
            CancelSiphon();
            caches = new Cache[arena.CacheSites.Length];
            for (int i = 0; i < caches.Length; i++)
            {
                var position = arena.CacheSites[i];
                bool reserve = arena.IsStreetMap && i >= settings.Fuel.LooseTownCaches;
                var visual = paint.Placeholder(field, reserve ? "Reserve fuel" : "Loose fuel",
                    BloomVisualKind.Fuel, position, Vector2.one * (reserve ? .50f : .67f), 25);
                visual.enabled = false;
                BloomShape outline = null;
                if (reserve)
                {
                    outline = paint.Ring(field, "Reserve outline", position, Vector2.one,
                        paint.Theme.GetColor(BloomVisualKind.Fuel), 24);
                    outline.enabled = false;
                }
                caches[i] = new Cache { Position = position, Visual = visual, Outline = outline, Reserve = reserve };
            }

            DiscoverNearby();
        }

        internal Vector2? PositionAt(int index, bool discoveredOnly)
        {
            Cache cache = caches[index];
            return cache.Collected || (discoveredOnly && !cache.Discovered) ? null : cache.Position;
        }

        internal bool IsReserve(int index) => caches[index].Reserve;

        internal void Step(float dt)
        {
            nearbyReserve = null;
            if (combat.StopCleared || player.Health <= 0)
            {
                CancelSiphon();
                return;
            }

            DiscoverNearby();
            float reserveReach = settings.Fuel.ReserveReach;
            float pickup = PickupRadius;
            float nearest = reserveReach * reserveReach;
            foreach (var cache in caches)
            {
                if (cache.Collected || !cache.Discovered) continue;
                if (cache.Reserve)
                {
                    float distance = (player.Position - cache.Position).sqrMagnitude;
                    if (distance < nearest && WithinReach(cache))
                    {
                        nearest = distance;
                        nearbyReserve = cache;
                    }
                    continue;
                }

                Vector2 closest = ClosestOnFlight(cache.Position, player.PreviousPosition, player.Position);
                if ((closest - cache.Position).sqrMagnitude > pickup * pickup
                    || !arena.ClearPath(closest, cache.Position))
                    continue;
                Collect(cache);
                if (combat.StopCleared)
                {
                    nearbyReserve = null;
                    CancelSiphon();
                    return;
                }
            }

            if (activeReserve == null)
                return;
            if (!WithinReach(activeReserve))
            {
                CancelSiphon();
                return;
            }
            siphonElapsed += dt;
            if (siphonElapsed < SiphonDuration)
                return;

            Cache completed = activeReserve;
            CancelSiphon();
            Collect(completed);
            if (nearbyReserve == completed || combat.StopCleared)
                nearbyReserve = null;
        }

        internal bool TryStartSiphon()
        {
            if (combat.StopCleared || player.Health <= 0)
                return false;
            if (activeReserve != null)
                return true;
            if (nearbyReserve == null || !WithinReach(nearbyReserve))
                return false;

            activeReserve = nearbyReserve;
            siphonElapsed = 0f;
            return true;
        }

        internal void CancelSiphon()
        {
            activeReserve = null;
            siphonElapsed = 0f;
        }

        private bool WithinReach(Cache reserve)
        {
            float reach = settings.Fuel.ReserveReach;
            return !player.StreetAirborne && !reserve.Collected
                && (player.Position - reserve.Position).sqrMagnitude <= reach * reach
                && arena.ClearPath(player.Position, reserve.Position);
        }

        private void Collect(Cache cache)
        {
            cache.Collected = true;
            CollectedCount++;
            combat.CollectFuel(1);
        }

        internal void Present()
        {
            foreach (var cache in caches)
            {
                bool visible = cache.Discovered && !cache.Collected && !combat.StopCleared;
                cache.Visual.enabled = visible;
                if (cache.Outline == null)
                    continue;

                cache.Outline.enabled = visible;
                if (!visible)
                    continue;

                bool active = cache == activeReserve;
                Color color = paint.Theme.GetColor(BloomVisualKind.Fuel);
                color.a *= active ? 1f : .65f;
                float diameter = 1f + (active ? SiphonProgress * .36f : 0f);
                cache.Outline.color = color;
                cache.Outline.transform.localScale = new Vector3(diameter, diameter, 1f);
            }
        }

        private void DiscoverNearby()
        {
            bool surveying = arena.IsStreetMap && player.StreetAirborne;
            float radius = surveying ? settings.Fuel.AerialRevealRadius : settings.Fuel.GroundRevealRadius;
            foreach (var cache in caches)
            {
                if (cache.Discovered || (cache.Position - player.Position).sqrMagnitude > radius * radius)
                    continue;
                bool clear = surveying
                    ? arena.Street.ClearPath(player.Position, cache.Position, ignoreRoofs: true)
                    : arena.ClearPath(player.Position, cache.Position);
                if (clear) cache.Discovered = true;
            }
        }

        private static Vector2 ClosestOnFlight(Vector2 point, Vector2 from, Vector2 to)
        {
            Vector2 motion = to - from;
            float squared = motion.sqrMagnitude;
            if (squared < .000001f) return to;
            return from + motion * Mathf.Clamp01(Vector2.Dot(point - from, motion) / squared);
        }
    }
}
