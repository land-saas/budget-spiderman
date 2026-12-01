using System.Collections.Generic;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Bloom
{
    internal sealed class BloomFuel
    {
        private const float PickupDelay = .23f;
        private const float DropVisualSize = 1.10f;
        private readonly BloomPaint paint;
        private readonly BloomArena arena;
        private readonly BloomPlayer player;
        private readonly BloomCombat combat;
        private readonly BloomGameplaySettings settings;
        private readonly List<Drop> drops = new List<Drop>();
        private System.Random random;
        private Transform field;
        private float elapsed;

        private sealed class Drop
        {
            internal Vector2 Position;
            internal BloomShape Visual;
            internal float ReadyAt;
            internal bool Discovered;
        }

        internal int Count => drops.Count;
        internal int CollectedCount { get; private set; }
        internal float PickupRadius => settings.Fuel.PickupRadius;

        internal BloomFuel(BloomPaint paint, BloomArena arena, BloomPlayer player, BloomCombat combat,
            BloomGameplaySettings settings = null)
        {
            this.paint = paint;
            this.arena = arena;
            this.player = player;
            this.combat = combat;
            this.settings = BloomGameplaySettings.Resolve(settings);
            combat.EnemyDefeated += DropFromEnemy;
        }

        internal void Reset(int seed)
        {
            if (field != null)
            {
                field.gameObject.SetActive(false);
                Object.Destroy(field.gameObject);
            }

            field = paint.Group(paint.Root, "Fuel drops");
            drops.Clear();
            random = new System.Random(seed ^ 0x5B576BE5);
            CollectedCount = 0;
            elapsed = 0f;
        }

        internal Vector2? PositionAt(int index, bool discoveredOnly)
        {
            Drop drop = drops[index];
            return discoveredOnly && !drop.Discovered ? null : drop.Position;
        }

        internal void Step(float dt)
        {
            if (combat.StopCleared || player.Health <= 0 || drops.Count == 0) return;

            elapsed += dt;
            float pickup = PickupRadius;
            for (int i = drops.Count - 1; i >= 0; i--)
            {
                Drop drop = drops[i];
                Discover(drop);

                if (elapsed < drop.ReadyAt) continue;
                Vector2 closest = ClosestOnFlight(drop.Position, player.PreviousPosition, player.Position);
                if ((closest - drop.Position).sqrMagnitude > pickup * pickup || !arena.ClearPath(closest, drop.Position))
                    continue;

                RemoveDrop(i);
                CollectedCount++;
                combat.CollectFuel(1);
                if (!combat.StopCleared) continue;

                for (int remaining = drops.Count - 1; remaining >= 0; remaining--)
                    RemoveDrop(remaining);
                break;
            }
        }

        internal void Present()
        {
            foreach (Drop drop in drops)
                drop.Visual.enabled = drop.Discovered && !combat.StopCleared;
        }

        private void DropFromEnemy(Vector2 position)
        {
            if (field == null || !arena.IsStreetMap || combat.StopCleared || player.Health <= 0 ||
                random.NextDouble() >= settings.Fuel.EnemyFuelDropChance)
                return;

            position = PlaceOnStreet(position);
            BloomShape visual = paint.Placeholder(field, "Dropped fuel", BloomVisualKind.Fuel,
                position, Vector2.one * DropVisualSize, 25);
            visual.enabled = false;
            drops.Add(new Drop { Position = position, Visual = visual, ReadyAt = elapsed + PickupDelay });
        }

        private Vector2 PlaceOnStreet(Vector2 position)
        {
            var street = arena.Street;
            float radius = BloomPlayer.Radius;
            Vector2 landing = street.RoofExit(position, radius);
            if (street.Walkable(landing, radius)) return landing;

            landing = street.RoofExit(player.Position, radius);
            return street.Walkable(landing, radius) ? landing : arena.Spawn;
        }

        private void Discover(Drop drop)
        {
            if (drop.Discovered) return;

            bool airborne = player.StreetAirborne;
            float radius = airborne ? settings.Fuel.AerialRevealRadius : settings.Fuel.GroundRevealRadius;
            if ((drop.Position - player.Position).sqrMagnitude > radius * radius) return;

            drop.Discovered = arena.Street.ClearPath(player.Position, drop.Position, ignoreRoofs: airborne);
        }

        private void RemoveDrop(int index)
        {
            BloomShape visual = drops[index].Visual;
            visual.enabled = false;
            Object.Destroy(visual.transform.gameObject);
            drops.RemoveAt(index);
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
