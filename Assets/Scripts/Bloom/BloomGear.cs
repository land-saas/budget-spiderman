using System;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Bloom
{
    internal enum BloomItem { Repair, Reel, Coil, Capacitor }
    internal enum BloomCaseAction { None, Opened, Used }

    internal sealed class BloomGear
    {
        private const float RevealRange = 10.5f;
        private const float UseRange = 2.15f;
        private const int SlotCount = 2;
        private readonly BloomPaint paint;
        private readonly BloomArena arena;
        private readonly BloomPlayer player;
        private readonly BloomItem?[] installed = new BloomItem?[SlotCount];
        private readonly int[] ranks = new int[SlotCount];
        private Pickup[] supplies = Array.Empty<Pickup>();
        private Transform field;
        private int nextReplacement;
        private Pickup nearby;

        private sealed class Pickup
        {
            internal Vector2 Position;
            internal Transform Root;
            internal BloomShape ClosedCase;
            internal BloomShape OpenCase;
            internal BloomShape ItemVisual;
            internal BloomItem Item;
            internal bool Discovered;
            internal bool Opened;
            internal bool Used;
        }

        internal int Slots => SlotCount;
        internal int Count => supplies.Length;
        internal int UsedCount { get; private set; }
        internal int OpenedCount { get; private set; }
        internal int EquipmentCount => (installed[0].HasValue ? 1 : 0) + (installed[1].HasValue ? 1 : 0);
        internal float SwingBonus => Rank(BloomItem.Reel) * .13f;
        internal float FireMultiplier => 1f + Rank(BloomItem.Coil) * .17f;
        internal float DashMultiplier => 1f - Rank(BloomItem.Capacitor) * .18f;

        internal BloomGear(BloomPaint paint, BloomArena arena, BloomPlayer player)
        {
            this.paint = paint;
            this.arena = arena;
            this.player = player;
        }

        internal void ResetRun()
        {
            Array.Clear(installed, 0, SlotCount);
            Array.Clear(ranks, 0, SlotCount);
            nextReplacement = 0;
        }

        internal void BeginStop(int seed)
        {
            if (field != null)
            {
                field.gameObject.SetActive(false);
                Object.Destroy(field.gameObject);
            }

            field = paint.Group(paint.Root, "Equipment cases");
            nearby = null;
            UsedCount = OpenedCount = 0;
            var random = new System.Random(seed ^ 0x2C383795);
            supplies = new Pickup[arena.SupplySites.Length];
            int repairIndex = supplies.Length > 1 ? random.Next(1, supplies.Length) : -1;
            for (int i = 0; i < supplies.Length; i++)
            {
                BloomItem kind = i == repairIndex ? BloomItem.Repair : (BloomItem)random.Next(1, 4);
                Vector2 position = arena.SupplySites[i];
                Transform root = paint.Group(field, "Equipment case");
                root.localPosition = position;
                supplies[i] = BuildCase(root, position, kind);
                root.gameObject.SetActive(false);
            }
            UpdateNearby();
        }

        internal string NearbyAction
        {
            get
            {
                if (nearby == null) return null;
                if (!nearby.Opened) return "OPEN CASE";
                BloomItem item = nearby.Item;
                if (!CanUse(item))
                    return item == BloomItem.Repair ? "REPAIR  ·  SUIT FULL" : Name(item).ToUpperInvariant() + "  ·  MAX RANK";
                if (item == BloomItem.Repair) return "REPAIR +2";
                int rank = Rank(item);
                if (rank > 0) return Name(item).ToUpperInvariant() + "  II";
                int slot = InstallSlot();
                return installed[slot] is BloomItem replaced
                    ? "SWAP " + Name(replaced).ToUpperInvariant() + " FOR " + Name(item).ToUpperInvariant()
                    : "EQUIP " + Name(item).ToUpperInvariant() + "   ·   " + Effect(item);
            }
        }

        internal bool NearbyCanInteract => nearby != null && (!nearby.Opened || CanUse(nearby.Item));

        internal BloomItem? At(int slot) => installed[slot];
        internal int RankAt(int slot) => ranks[slot];

        internal Vector2? PositionAt(int index, bool discoveredOnly)
        {
            var pickup = supplies[index];
            return pickup.Used || (discoveredOnly && !pickup.Discovered) ? null : pickup.Position;
        }

        internal BloomItem ItemAt(int index) => supplies[index].Item;
        internal Color MarkerAt(int index) => supplies[index].Opened
            ? ColorFor(supplies[index].Item)
            : paint.Theme.GetColor(BloomVisualKind.ClosedCase);

        internal void UpdateNearby()
        {
            nearby = null;
            float nearest = UseRange * UseRange;
            foreach (var pickup in supplies)
            {
                if (pickup.Used) continue;
                float distance = (pickup.Position - player.Position).sqrMagnitude;
                if (distance > RevealRange * RevealRange || !arena.ClearPath(player.Position, pickup.Position)) continue;
                pickup.Discovered = true;
                if (distance > nearest) continue;
                nearest = distance;
                nearby = pickup;
            }
        }

        internal BloomCaseAction TryUse()
        {
            if (nearby == null) return BloomCaseAction.None;
            if (!nearby.Opened)
            {
                nearby.Opened = true;
                OpenedCount++;
                return BloomCaseAction.Opened;
            }
            if (!CanUse(nearby.Item)) return BloomCaseAction.None;
            BloomItem item = nearby.Item;
            if (item == BloomItem.Repair)
                player.Restore(2);
            else
            {
                int slot = Array.IndexOf(installed, (BloomItem?)item);
                if (slot >= 0)
                    ranks[slot]++;
                else
                {
                    slot = InstallSlot();
                    installed[slot] = item;
                    ranks[slot] = 1;
                    nextReplacement = (slot + 1) % SlotCount;
                }
            }
            nearby.Used = true;
            UsedCount++;
            nearby = null;
            return BloomCaseAction.Used;
        }

        internal void Present()
        {
            foreach (var pickup in supplies)
            {
                if (!pickup.Discovered) continue;
                pickup.ClosedCase.enabled = !pickup.Opened;
                pickup.OpenCase.enabled = pickup.Opened;
                pickup.ItemVisual.enabled = pickup.Opened && !pickup.Used;
                if (!pickup.Root.gameObject.activeSelf) pickup.Root.gameObject.SetActive(true);
            }
        }

        internal Color ColorFor(BloomItem kind) => paint.Theme.GetColor(VisualFor(kind));

        internal static string Name(BloomItem kind) => kind switch
        {
            BloomItem.Reel => "Reel",
            BloomItem.Coil => "Coil",
            BloomItem.Capacitor => "Capacitor",
            _ => "Repair"
        };

        private static string Effect(BloomItem kind) => kind switch
        {
            BloomItem.Reel => "SWING POWER",
            BloomItem.Coil => "ATTACK SPEED",
            _ => "DASH RECHARGE"
        };

        private int Rank(BloomItem item)
        {
            int slot = Array.IndexOf(installed, (BloomItem?)item);
            return slot >= 0 ? ranks[slot] : 0;
        }

        private bool CanUse(BloomItem item) => item == BloomItem.Repair
            ? player.Health > 0 && player.Health < player.MaxHealth : Rank(item) < 2;

        private int InstallSlot()
        {
            int empty = Array.IndexOf(installed, null);
            return empty < 0 ? nextReplacement : empty;
        }

        private Pickup BuildCase(Transform root, Vector2 position, BloomItem kind)
        {
            var size = new Vector2(.98f, .50f);
            Vector2 offset = position.y - arena.Floor < .55f
                ? Vector2.up * (arena.Floor + size.y * .5f - position.y)
                : Vector2.zero;
            return new Pickup
            {
                Position = position,
                Root = root,
                Item = kind,
                ClosedCase = paint.Placeholder(root, "Closed Case", BloomVisualKind.ClosedCase, offset, size, 25),
                OpenCase = paint.Placeholder(root, "Open Case", BloomVisualKind.OpenCase, offset, size, 25),
                ItemVisual = paint.Placeholder(root, Name(kind), VisualFor(kind), offset + Vector2.up * .55f,
                    Vector2.one * .40f, 26)
            };
        }

        private static BloomVisualKind VisualFor(BloomItem kind) => kind switch
        {
            BloomItem.Reel => BloomVisualKind.Reel,
            BloomItem.Coil => BloomVisualKind.Coil,
            BloomItem.Capacitor => BloomVisualKind.Capacitor,
            _ => BloomVisualKind.Repair
        };
    }
}
