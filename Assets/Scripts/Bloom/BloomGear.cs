using System;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Bloom
{
    internal enum BloomItem { Repair, Reel, Coil, Capacitor, MiniMap, AreaMap }
    internal enum BloomCaseAction { None, Opened, Used, Unlocked }

    internal sealed class BloomGear
    {
        private const float RevealRange = 10.5f;
        private const float UseRange = 2.15f;
        private const int SlotCount = 2;
        private const int ModuleCount = (int)BloomItem.Capacitor - (int)BloomItem.Reel + 1;
        internal const int RepairCapacity = 3;
        private const string NavigationKey = "Bloom.NavigationTools";

        [Flags]
        private enum Maps { None = 0, MiniMap = 1, AreaMap = 2, Both = MiniMap | AreaMap }

        private readonly BloomPaint paint;
        private readonly BloomArena arena;
        private readonly BloomPlayer player;
        private readonly Func<bool> isPlaytest;
        private readonly BloomItem?[] installed = new BloomItem?[SlotCount];
        private readonly int[] ownedRanks = new int[ModuleCount];
        private Pickup[] supplies = Array.Empty<Pickup>();
        private Transform field;
        private Pickup nearby;
        private Maps? storedMaps;
        private Maps testMaps, deferredMaps;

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
        internal bool HasMiniMap => (UnlockedMaps & Maps.MiniMap) != 0;
        internal bool HasAreaMap => (UnlockedMaps & Maps.AreaMap) != 0;
        internal int EquipmentCount => (installed[0].HasValue ? 1 : 0) + (installed[1].HasValue ? 1 : 0);
        internal int RepairKits { get; private set; }
        internal bool CanUseRepair => RepairKits > 0 && player.Health > 0 && player.Health < player.MaxHealth;
        internal float SwingBonus => EquippedRank(BloomItem.Reel) * .13f;
        internal float FireMultiplier => 1f + EquippedRank(BloomItem.Coil) * .17f;
        internal float DashMultiplier => 1f - EquippedRank(BloomItem.Capacitor) * .18f;
        private bool IsPlaytest => isPlaytest?.Invoke() == true;
        private Maps UnlockedMaps => IsPlaytest ? testMaps : PersistentMaps;
        private Maps PersistentMaps => storedMaps ??= (Maps)PlayerPrefs.GetInt(NavigationKey, 0);

        internal BloomGear(BloomPaint paint, BloomArena arena, BloomPlayer player, Func<bool> isPlaytest = null)
        {
            this.paint = paint;
            this.arena = arena;
            this.player = player;
            this.isPlaytest = isPlaytest;
        }

        internal void ResetRun()
        {
            Array.Clear(installed, 0, SlotCount);
            Array.Clear(ownedRanks, 0, ModuleCount);
            RepairKits = 0;
            deferredMaps = Maps.None;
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
            Maps mapsToPlace = (arena.IsStreetMap ? Maps.Both : deferredMaps) & ~UnlockedMaps;
            int mapsNeeded = mapsToPlace == Maps.Both ? 2 : mapsToPlace == Maps.None ? 0 : 1;
            // A sparse authored town can defer tools. Use the later stop's repair slot only if needed.
            bool useRepairSlot = !arena.IsStreetMap && mapsNeeded > supplies.Length - 2;
            for (int i = 0; i < supplies.Length; i++)
            {
                BloomItem kind = i == repairIndex ? BloomItem.Repair : (BloomItem)random.Next(1, 4);
                if (i > 0 && (i != repairIndex || useRepairSlot) && mapsToPlace != Maps.None)
                {
                    kind = (mapsToPlace & Maps.MiniMap) != 0 ? BloomItem.MiniMap : BloomItem.AreaMap;
                    mapsToPlace &= ~MapFor(kind);
                }
                Vector2 position = arena.SupplySites[i];
                Transform root = paint.Group(field, "Equipment case");
                root.localPosition = position;
                supplies[i] = BuildCase(root, position, kind);
                root.gameObject.SetActive(false);
            }
            if (arena.IsStreetMap)
                deferredMaps = mapsToPlace;
            UpdateNearby();
        }

        internal string NearbyAction
        {
            get
            {
                if (nearby == null) return null;
                if (!nearby.Opened) return "OPEN CASE";
                BloomItem item = nearby.Item;
                if (MapFor(item) != Maps.None)
                    return (CanUse(item) ? "UNLOCK " : "UNLOCKED  •  ") + Name(item).ToUpperInvariant();
                if (item == BloomItem.Repair)
                    return CanUse(item) ? $"TAKE REPAIR KIT  •  {RepairKits}/{RepairCapacity}" : "REPAIR KIT  •  BAG FULL";
                string name = Name(item).ToUpperInvariant();
                if (!CanUse(item))
                    return name + "  •  MAX RANK";
                if (OwnedRank(item) > 0) return "UPGRADE " + name + "  II";
                string action = EquipmentCount < SlotCount ? "EQUIP " : "CARRY ";
                return action + name + "   •   " + Description(item).ToUpperInvariant();
            }
        }

        internal bool NearbyCanInteract => nearby != null && (!nearby.Opened || CanUse(nearby.Item));

        internal BloomItem? At(int slot) => installed[slot];
        internal int RankAt(int slot) => installed[slot] is BloomItem item ? OwnedRank(item) : 0;

        internal int OwnedRank(BloomItem item)
        {
            int index = ModuleIndex(item);
            return index >= 0 && index < ModuleCount ? ownedRanks[index] : 0;
        }

        internal bool IsEquipped(BloomItem item) => Array.IndexOf(installed, (BloomItem?)item) >= 0;

        internal bool ToggleEquipped(BloomItem item)
        {
            if (OwnedRank(item) == 0) return false;
            int slot = Array.IndexOf(installed, (BloomItem?)item);
            if (slot >= 0)
            {
                installed[slot] = null;
                return true;
            }
            return TryEquip(item);
        }

        internal bool UseRepair()
        {
            if (!CanUseRepair) return false;
            player.Restore(2);
            RepairKits--;
            return true;
        }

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
            Maps map = MapFor(item);
            if (map != Maps.None)
                UnlockMap(map);
            else if (item == BloomItem.Repair)
                RepairKits++;
            else
            {
                int index = ModuleIndex(item);
                ownedRanks[index]++;
                if (ownedRanks[index] == 1) TryEquip(item);
            }
            nearby.Used = true;
            UsedCount++;
            nearby = null;
            return map == Maps.None ? BloomCaseAction.Used : BloomCaseAction.Unlocked;
        }

        private void UnlockMap(Maps map)
        {
            if (IsPlaytest)
            {
                testMaps |= map;
                return;
            }

            Maps unlocked = PersistentMaps | map;
            storedMaps = unlocked;
            PlayerPrefs.SetInt(NavigationKey, (int)unlocked);
            PlayerPrefs.Save();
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
            BloomItem.MiniMap => "Minimap",
            BloomItem.AreaMap => "Area Map",
            _ => "Repair Kit"
        };

        internal static string Description(BloomItem kind) => kind switch
        {
            BloomItem.Reel => "Swing power",
            BloomItem.Coil => "Attack speed",
            BloomItem.Capacitor => "Faster dash recharge",
            BloomItem.Repair => "Restores 2 suit health",
            BloomItem.MiniMap => "Shows nearby discoveries",
            BloomItem.AreaMap => "Shows the whole stop",
            _ => string.Empty
        };

        private static int ModuleIndex(BloomItem item) => (int)item - (int)BloomItem.Reel;

        private int EquippedRank(BloomItem item) => IsEquipped(item) ? OwnedRank(item) : 0;

        private bool CanUse(BloomItem item) => item switch
        {
            BloomItem.Repair => RepairKits < RepairCapacity,
            BloomItem.MiniMap => !HasMiniMap,
            BloomItem.AreaMap => !HasAreaMap,
            BloomItem.Reel or BloomItem.Coil or BloomItem.Capacitor => OwnedRank(item) < 2,
            _ => false
        };

        private static Maps MapFor(BloomItem item) => item switch
        {
            BloomItem.MiniMap => Maps.MiniMap,
            BloomItem.AreaMap => Maps.AreaMap,
            _ => Maps.None
        };

        private bool TryEquip(BloomItem item)
        {
            int slot = Array.IndexOf(installed, null);
            if (slot < 0) return false;
            installed[slot] = item;
            return true;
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
            BloomItem.MiniMap => BloomVisualKind.MiniMap,
            BloomItem.AreaMap => BloomVisualKind.AreaMap,
            _ => BloomVisualKind.Repair
        };
    }
}
