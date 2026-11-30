using System;
using System.Collections.Generic;
using UnityEngine;

namespace Bloom
{
    internal sealed class BloomBackpack
    {
        private readonly BloomGameplaySettings settings;
        private readonly List<Placement> packed = new List<Placement>(3);
        private ModuleLayout reel, coil, capacitor;

        private readonly struct ModuleLayout
        {
            internal readonly IReadOnlyList<Vector2Int>[] Footprints;
            internal readonly float RankBonus, LinkBonus;

            internal ModuleLayout((Vector2Int[] Cells, float RankBonus, float LinkBonus) rule)
            {
                Footprints = Rotations(rule.Cells);
                RankBonus = rule.RankBonus;
                LinkBonus = rule.LinkBonus;
            }
        }

        private readonly struct Placement
        {
            internal readonly BloomItem Item;
            internal readonly Vector2Int Position;
            internal readonly int Rotation;

            internal Placement(BloomItem item, Vector2Int position, int rotation)
            {
                Item = item;
                Position = position;
                Rotation = rotation;
            }
        }

        internal int Width { get; private set; }
        internal int Height { get; private set; }
        internal int MaximumWidth { get; private set; }
        internal int Count => packed.Count;
        internal bool CanExpand => Width < MaximumWidth;

        internal BloomBackpack(BloomGameplaySettings settings)
        {
            this.settings = settings;
            Reset();
        }

        internal void Reset()
        {
            packed.Clear();
            var tuning = settings.Backpack;
            Width = tuning.StartingColumns;
            Height = tuning.Rows;
            MaximumWidth = tuning.MaximumColumns;
            reel = new ModuleLayout(tuning.Module(BloomItem.Reel));
            coil = new ModuleLayout(tuning.Module(BloomItem.Coil));
            capacitor = new ModuleLayout(tuning.Module(BloomItem.Capacitor));
        }

        internal void Expand()
        {
            if (CanExpand) Width++;
        }

        internal BloomItem? ItemAt(int index) => index >= 0 && index < packed.Count ? packed[index].Item : null;

        internal bool TryGetPlacement(BloomItem item, out Vector2Int position, out int rotation)
        {
            int index = IndexOf(item);
            if (index < 0)
            {
                position = default;
                rotation = 0;
                return false;
            }

            position = packed[index].Position;
            rotation = packed[index].Rotation;
            return true;
        }

        internal bool CanPlace(BloomItem item, Vector2Int position, int rotation)
        {
            if (!Inside(position)) return false;
            var cells = Footprint(item, rotation);
            if (cells.Count == 0) return false;
            foreach (Vector2Int cell in cells)
                if (!Inside(position + cell)) return false;

            foreach (Placement other in packed)
            {
                if (other.Item == item) continue;
                foreach (Vector2Int otherCell in Footprint(other.Item, other.Rotation))
                foreach (Vector2Int cell in cells)
                    if (position + cell == other.Position + otherCell) return false;
            }
            return true;
        }

        internal bool Place(BloomItem item, Vector2Int position, int rotation)
        {
            if (!CanPlace(item, position, rotation)) return false;
            var placement = new Placement(item, position, rotation & 3);
            int index = IndexOf(item);
            if (index < 0)
                packed.Add(placement);
            else
                packed[index] = placement;
            return true;
        }

        internal bool Stash(BloomItem item)
        {
            int index = IndexOf(item);
            if (index < 0) return false;
            packed.RemoveAt(index);
            return true;
        }

        internal bool TryFindSpace(BloomItem item, out Vector2Int position, out int rotation)
        {
            for (int y = 0; y < Height; y++)
            for (int x = 0; x < Width; x++)
            {
                position = new Vector2Int(x, y);
                for (rotation = 0; rotation < 4; rotation++)
                    if (CanPlace(item, position, rotation)) return true;
            }
            position = default;
            rotation = 0;
            return false;
        }

        internal bool IsLinked(BloomItem item)
        {
            return TryGetPlacement(item, out Vector2Int position, out int rotation) && TouchesOther(item, position, rotation);
        }

        internal bool TouchesOther(BloomItem item, Vector2Int position, int rotation)
        {
            var cells = Footprint(item, rotation);
            foreach (Placement other in packed)
            {
                if (other.Item == item) continue;
                foreach (Vector2Int otherCell in Footprint(other.Item, other.Rotation))
                foreach (Vector2Int cell in cells)
                {
                    Vector2Int distance = position + cell - other.Position - otherCell;
                    if (Math.Abs(distance.x) + Math.Abs(distance.y) == 1) return true;
                }
            }
            return false;
        }

        internal IReadOnlyList<Vector2Int> Footprint(BloomItem item, int rotation) =>
            Module(item).Footprints?[rotation & 3] ?? Array.Empty<Vector2Int>();

        internal float RankBonus(BloomItem item) => Module(item).RankBonus;
        internal float LinkBonus(BloomItem item) => Module(item).LinkBonus;

        private ModuleLayout Module(BloomItem item) => item switch
        {
            BloomItem.Reel => reel,
            BloomItem.Coil => coil,
            BloomItem.Capacitor => capacitor,
            _ => default
        };

        private bool Inside(Vector2Int cell) => cell.x >= 0 && cell.x < Width && cell.y >= 0 && cell.y < Height;

        private int IndexOf(BloomItem item)
        {
            for (int i = 0; i < packed.Count; i++)
                if (packed[i].Item == item) return i;
            return -1;
        }

        private static IReadOnlyList<Vector2Int>[] Rotations(params Vector2Int[] origin)
        {
            var result = new IReadOnlyList<Vector2Int>[4];
            var current = origin;
            for (int rotation = 0; rotation < result.Length; rotation++)
            {
                result[rotation] = Array.AsReadOnly(current);
                var next = new Vector2Int[current.Length];
                Vector2Int minimum = Vector2Int.zero;
                for (int i = 0; i < current.Length; i++)
                {
                    next[i] = new Vector2Int(-current[i].y, current[i].x);
                    minimum = Vector2Int.Min(minimum, next[i]);
                }
                for (int i = 0; i < next.Length; i++)
                    next[i] -= minimum;
                current = next;
            }
            return result;
        }
    }
}
