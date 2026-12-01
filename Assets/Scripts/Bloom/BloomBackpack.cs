using System;
using System.Collections.Generic;
using UnityEngine;

namespace Bloom
{
    internal sealed class BloomBackpack
    {
        private readonly BloomGameplaySettings settings;
        private readonly List<Placement> packed = new List<Placement>(4);
        private readonly HashSet<Vector2Int> cells = new();
        private RectInt starterBounds;
        private IReadOnlyList<Vector2Int>[] pouch;
        private int installedPouches, maximumPouches;
        private ModuleLayout reel, coil, capacitor, shotgun, crowbar, fireAxe;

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

        internal RectInt Bounds { get; private set; }
        internal int MaximumWidth { get; private set; }
        internal int MaximumHeight { get; private set; }
        internal int CellCount => cells.Count;
        internal ulong ActiveCells { get; private set; }
        internal ulong PatchedCells { get; private set; }
        internal int Pouches { get; private set; }
        internal int MaximumPouches => maximumPouches;
        internal int PouchReach { get; private set; }
        internal int ShotgunHands { get; private set; }
        internal int Count => packed.Count;
        internal bool CanCollectPouch => Pouches == 0 && installedPouches < maximumPouches &&
            FindPouchPlacement(out _, out _);

        internal BloomBackpack(BloomGameplaySettings settings)
        {
            this.settings = settings;
            Reset();
        }

        internal void Reset()
        {
            packed.Clear();
            cells.Clear();
            var tuning = settings.Backpack;
            starterBounds = new RectInt(0, 0, tuning.StartingColumns, tuning.Rows);
            Bounds = starterBounds;
            foreach (Vector2Int cell in starterBounds.allPositionsWithin)
                cells.Add(cell);
            MaximumWidth = tuning.MaximumColumns;
            MaximumHeight = tuning.MaximumRows;
            ShotgunHands = tuning.ShotgunHands;
            maximumPouches = tuning.MaximumPouches;
            Pouches = installedPouches = 0;
            pouch = Rotations(tuning.PouchCells());
            PouchReach = 1;
            foreach (Vector2Int cell in pouch[0])
                PouchReach = Mathf.Max(PouchReach, Mathf.Max(cell.x, cell.y) + 1);
            reel = new ModuleLayout(tuning.Module(BloomItem.Reel));
            coil = new ModuleLayout(tuning.Module(BloomItem.Coil));
            capacitor = new ModuleLayout(tuning.Module(BloomItem.Capacitor));
            shotgun = new ModuleLayout(tuning.Module(BloomItem.Shotgun));
            crowbar = new ModuleLayout(tuning.Module(BloomItem.Crowbar));
            fireAxe = new ModuleLayout(tuning.Module(BloomItem.FireAxe));
            UpdateMasks();
        }

        internal bool Contains(Vector2Int cell) => cells.Contains(cell);

        internal void CollectPouch() => Pouches++;

        internal bool CanAttachPouch(Vector2Int position, int rotation) =>
            Pouches > 0 && PouchFits(position, rotation, out _);

        internal bool AttachPouch(Vector2Int position, int rotation)
        {
            if (Pouches == 0 || !PouchFits(position, rotation, out RectInt expanded)) return false;
            foreach (Vector2Int offset in Footprint(BloomItem.Pouch, rotation))
                cells.Add(position + offset);
            Bounds = expanded;
            Pouches--;
            installedPouches++;
            UpdateMasks();
            return true;
        }

        internal bool TryFindPouchPlacement(out Vector2Int position, out int rotation)
        {
            if (Pouches > 0) return FindPouchPlacement(out position, out rotation);
            position = default;
            rotation = 0;
            return false;
        }

        private bool FindPouchPlacement(out Vector2Int position, out int rotation)
        {
            position = new Vector2Int(Bounds.xMax, Bounds.yMin + (Bounds.height - 1) / 2);
            for (rotation = 0; rotation < 4; rotation++)
                if (PouchFits(position, rotation, out _)) return true;

            // These are the furthest origins that can fit alongside the current bounds.
            for (int y = Bounds.yMax - MaximumHeight; y < Bounds.yMin + MaximumHeight; y++)
            for (int x = Bounds.xMax - MaximumWidth; x < Bounds.xMin + MaximumWidth; x++)
            {
                position = new Vector2Int(x, y);
                for (rotation = 0; rotation < 4; rotation++)
                    if (PouchFits(position, rotation, out _)) return true;
            }
            position = default;
            rotation = 0;
            return false;
        }

        private bool PouchFits(Vector2Int position, int rotation, out RectInt expanded)
        {
            expanded = Bounds;
            if (position.x < Bounds.xMax - MaximumWidth || position.x >= Bounds.xMin + MaximumWidth ||
                position.y < Bounds.yMax - MaximumHeight || position.y >= Bounds.yMin + MaximumHeight)
                return false;

            bool touching = false;
            foreach (Vector2Int offset in Footprint(BloomItem.Pouch, rotation))
            {
                Vector2Int cell = position + offset;
                if (Contains(cell)) return false;
                expanded.xMin = Mathf.Min(expanded.xMin, cell.x);
                expanded.xMax = Mathf.Max(expanded.xMax, cell.x + 1);
                expanded.yMin = Mathf.Min(expanded.yMin, cell.y);
                expanded.yMax = Mathf.Max(expanded.yMax, cell.y + 1);
                touching |= Contains(cell + Vector2Int.left) || Contains(cell + Vector2Int.right) ||
                    Contains(cell + Vector2Int.up) || Contains(cell + Vector2Int.down);
            }
            return touching && expanded.width <= MaximumWidth && expanded.height <= MaximumHeight;
        }

        private void UpdateMasks()
        {
            ActiveCells = PatchedCells = 0;
            foreach (Vector2Int cell in cells)
            {
                int index = (cell.y - Bounds.yMin) * Bounds.width + cell.x - Bounds.xMin;
                ulong bit = 1UL << index;
                ActiveCells |= bit;
                if (!starterBounds.Contains(cell)) PatchedCells |= bit;
            }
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
            var cells = Footprint(item, rotation);
            if (cells.Count == 0) return false;
            foreach (Vector2Int cell in cells)
                if (!Contains(position + cell)) return false;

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
            foreach (Vector2Int cell in Bounds.allPositionsWithin)
            {
                position = cell;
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
            item == BloomItem.Pouch ? pouch[rotation & 3] :
            Module(item).Footprints?[rotation & 3] ?? Array.Empty<Vector2Int>();

        internal float RankBonus(BloomItem item) => Module(item).RankBonus;
        internal float LinkBonus(BloomItem item) => Module(item).LinkBonus;

        private ModuleLayout Module(BloomItem item) => item switch
        {
            BloomItem.Reel => reel,
            BloomItem.Coil => coil,
            BloomItem.Capacitor => capacitor,
            BloomItem.Shotgun => shotgun,
            BloomItem.Crowbar => crowbar,
            BloomItem.FireAxe => fireAxe,
            _ => default
        };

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
