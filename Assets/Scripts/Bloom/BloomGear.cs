using System;
using System.Collections.Generic;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Bloom
{
    internal enum BloomItem { Repair, Reel, Coil, Capacitor, MiniMap, AreaMap, Pouch, Shotgun, Hammer }
    internal enum BloomCaseAction { None, Opened, Used, Unlocked }

    internal sealed class BloomGear
    {
        private const float RevealRange = 10.5f;
        private const float UseRange = 2.15f;
        private static readonly Vector2 CaseVisualSize = new Vector2(1.24f, .64f);
        private const float RevealedSpriteSize = 1.50f;
        private const float RevealedPlaceholderSize = 1.30f;
        private const float ItemCaseGap = .10f;
        private const int ModuleCount = 4;
        internal const int RepairCapacity = 3;
        internal const int HandCapacity = 2;
        private const string NavigationKey = "Bloom.NavigationTools";

        [Flags]
        private enum Maps { None = 0, MiniMap = 1, AreaMap = 2, Both = MiniMap | AreaMap }

        private readonly BloomPaint paint;
        private readonly BloomArena arena;
        private readonly BloomPlayer player;
        private readonly Func<bool> isPlaytest;
        private readonly BloomBackpack backpack;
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

        internal int Slots => ModuleCount;
        internal RectInt BackpackBounds => backpack.Bounds;
        internal int BackpackWidth => backpack.Bounds.width;
        internal int BackpackHeight => backpack.Bounds.height;
        internal int MaximumBackpackWidth => backpack.MaximumWidth;
        internal int MaximumBackpackHeight => backpack.MaximumHeight;
        internal int BackpackCellCount => backpack.CellCount;
        internal ulong ActiveBackpackCells => backpack.ActiveCells;
        internal ulong PatchedBackpackCells => backpack.PatchedCells;
        internal int Pouches => backpack.Pouches;
        internal int PouchReach => backpack.PouchReach;
        internal int Count => supplies.Length;
        internal int UsedCount { get; private set; }
        internal int OpenedCount { get; private set; }
        internal bool HasMiniMap => (UnlockedMaps & Maps.MiniMap) != 0;
        internal bool HasAreaMap => (UnlockedMaps & Maps.AreaMap) != 0;
        internal bool HasShotgun => ShotgunRank > 0;
        internal int ShotgunRank => IsEquipped(BloomItem.Shotgun) ? OwnedRank(BloomItem.Shotgun) : 0;
        internal bool HasHammer => !HasShotgun || HandCost(BloomItem.Shotgun) < HandCapacity;
        internal int EquipmentCount => backpack.Count;
        internal BloomItem MainHand => HasHammer ? BloomItem.Hammer : BloomItem.Shotgun;
        internal BloomItem? OffHand => HasShotgun ? BloomItem.Shotgun : null;
        internal int RepairKits { get; private set; }
        internal bool CanUseRepair => RepairKits > 0 && player.Health > 0 && player.Health < player.MaxHealth;
        internal float SwingBonus => ModuleBonus(BloomItem.Reel);
        internal float MeleeRateMultiplier => 1f + ModuleBonus(BloomItem.Coil);
        internal float DashMultiplier => 1f - ModuleBonus(BloomItem.Capacitor);
        private bool IsPlaytest => isPlaytest?.Invoke() == true;
        private Maps UnlockedMaps => IsPlaytest ? testMaps : PersistentMaps;
        private Maps PersistentMaps => storedMaps ??= (Maps)PlayerPrefs.GetInt(NavigationKey, 0);

        internal BloomGear(BloomPaint paint, BloomArena arena, BloomPlayer player, Func<bool> isPlaytest = null,
            BloomGameplaySettings settings = null)
        {
            this.paint = paint;
            this.arena = arena;
            this.player = player;
            this.isPlaytest = isPlaytest;
            backpack = new BloomBackpack(BloomGameplaySettings.Resolve(settings));
        }

        internal void ResetRun()
        {
            backpack.Reset();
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
            Maps mapsToPlace = (arena.IsStreetMap ? Maps.Both : deferredMaps) & ~UnlockedMaps;
            int mapsNeeded = mapsToPlace == Maps.Both ? 2 : mapsToPlace == Maps.None ? 0 : 1;
            int townSpecialCases = arena.IsStreetMap
                ? Mathf.Clamp(supplies.Length - BloomTownDefinition.ShotgunSupplyIndex, 0, 3)
                : 0;
            int ordinaryCaseCount = supplies.Length - townSpecialCases;
            bool offerRoadShotgun = !arena.IsStreetMap && OwnedRank(BloomItem.Shotgun) < 2;
            bool offerPouch = backpack.CanCollectPouch;
            bool reserveTownPatch = arena.IsStreetMap && offerPouch && ordinaryCaseCount >= mapsNeeded + 3;
            int repairStart = reserveTownPatch ? 2 : 1;
            int repairIndex = ordinaryCaseCount > repairStart ? random.Next(repairStart, ordinaryCaseCount) : -1;
            if (repairIndex >= BloomTownDefinition.ShotgunSupplyIndex) repairIndex += townSpecialCases;
            // A sparse authored town can defer tools. Use the later stop's repair slot only if needed.
            bool useRepairSlot = !arena.IsStreetMap && mapsNeeded > ordinaryCaseCount - 2;
            for (int i = 0; i < supplies.Length; i++)
            {
                BloomItem kind = i == repairIndex ? BloomItem.Repair : (BloomItem)random.Next(1, 4);
                if (arena.IsStreetMap && (i == BloomTownDefinition.ShotgunSupplyIndex ||
                    i == BloomTownDefinition.ShotgunUpgradeSupplyIndex))
                {
                    kind = BloomItem.Shotgun;
                }
                else if (arena.IsStreetMap && i == BloomTownDefinition.PatchUpgradeSupplyIndex)
                {
                    if (backpack.MaximumPouches > 1 && backpack.CanCollectPouch)
                        kind = BloomItem.Pouch;
                }
                else if (i > 0 && i != repairIndex && offerPouch && (reserveTownPatch || mapsToPlace == Maps.None))
                {
                    kind = BloomItem.Pouch;
                    offerPouch = false;
                }
                else if (i > 0 && (i != repairIndex || useRepairSlot) && mapsToPlace != Maps.None)
                {
                    kind = (mapsToPlace & Maps.MiniMap) != 0 ? BloomItem.MiniMap : BloomItem.AreaMap;
                    mapsToPlace &= ~MapFor(kind);
                }
                else if (i > 0 && i != repairIndex && offerRoadShotgun)
                {
                    kind = BloomItem.Shotgun;
                    offerRoadShotgun = false;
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
                if (item == BloomItem.Pouch)
                    return CanUse(item) ? "TAKE BAG PATCH" : "BAG PATCH  •  NO ROOM";
                string name = Name(item).ToUpperInvariant();
                if (!CanUse(item))
                    return name + "  •  MAX RANK";
                if (OwnedRank(item) > 0) return "UPGRADE " + name + "  II";
                if (item == BloomItem.Shotgun)
                    return "TAKE SHOTGUN  •  PACK TO EQUIP";
                string action = backpack.TryFindSpace(item, out _, out _) ? "PACK " : "STASH ";
                return action + name + "   •   " + Description(item).ToUpperInvariant();
            }
        }

        internal bool NearbyCanInteract => nearby != null && (!nearby.Opened || CanUse(nearby.Item));

        internal BloomItem? At(int slot) => backpack.ItemAt(slot);
        internal int RankAt(int slot) => At(slot) is BloomItem item ? OwnedRank(item) : 0;

        internal int OwnedRank(BloomItem item)
        {
            int index = ModuleIndex(item);
            return index >= 0 && index < ModuleCount ? ownedRanks[index] : 0;
        }

        internal bool IsEquipped(BloomItem item) => TryGetPlacement(item, out _, out _);

        internal int HandCost(BloomItem item) => item switch
        {
            BloomItem.Hammer => 1,
            BloomItem.Shotgun => backpack.ShotgunHands,
            _ => 0
        };

        internal bool TryGetPlacement(BloomItem item, out Vector2Int position, out int rotation) =>
            backpack.TryGetPlacement(item, out position, out rotation);

        internal bool IsBackpackCell(Vector2Int cell) => backpack.Contains(cell);

        internal bool TryFindPouchPlacement(out Vector2Int position, out int rotation) =>
            backpack.TryFindPouchPlacement(out position, out rotation);

        internal bool CanPlace(BloomItem item, Vector2Int position, int rotation) => item == BloomItem.Pouch
            ? backpack.CanAttachPouch(position, rotation)
            : OwnedRank(item) > 0 && backpack.CanPlace(item, position, rotation);

        internal bool Place(BloomItem item, Vector2Int position, int rotation) => item == BloomItem.Pouch
            ? backpack.AttachPouch(position, rotation)
            : OwnedRank(item) > 0 && backpack.Place(item, position, rotation);

        internal bool Stash(BloomItem item) => backpack.Stash(item);

        internal bool IsLinked(BloomItem item) => item != BloomItem.Shotgun && backpack.IsLinked(item);

        internal bool WouldLink(BloomItem item, Vector2Int position, int rotation) =>
            item is not (BloomItem.Pouch or BloomItem.Shotgun) && CanPlace(item, position, rotation) &&
            backpack.TouchesOther(item, position, rotation);

        internal IReadOnlyList<Vector2Int> Footprint(BloomItem item, int rotation) => backpack.Footprint(item, rotation);

        internal float RankBonus(BloomItem item) => backpack.RankBonus(item);
        internal float LinkBonus(BloomItem item) => backpack.LinkBonus(item);

        internal bool UseRepair()
        {
            if (!CanUseRepair) return false;
            player.Restore(player.RepairHealing);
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
            else if (item == BloomItem.Pouch)
                backpack.CollectPouch();
            else
            {
                int index = ModuleIndex(item);
                ownedRanks[index]++;
                if (ownedRanks[index] == 1 && item != BloomItem.Shotgun) TryPack(item);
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

        internal Color ColorFor(BloomItem kind) => paint.Theme.GetColor(BloomItemArt.VisualFor(kind));

        internal static string Name(BloomItem kind) => kind switch
        {
            BloomItem.Reel => "Reel",
            BloomItem.Coil => "Coil",
            BloomItem.Capacitor => "Capacitor",
            BloomItem.MiniMap => "Minimap",
            BloomItem.AreaMap => "Area Map",
            BloomItem.Pouch => "Bag patch",
            BloomItem.Shotgun => "Shotgun",
            BloomItem.Hammer => "Hammer",
            _ => "Repair Kit"
        };

        internal static string Description(BloomItem kind) => kind switch
        {
            BloomItem.Reel => "Swing power",
            BloomItem.Coil => "Melee speed",
            BloomItem.Capacitor => "Faster dash recharge",
            BloomItem.Repair => "Restores suit health",
            BloomItem.MiniMap => "Shows nearby discoveries",
            BloomItem.AreaMap => "Shows the whole stop",
            BloomItem.Pouch => "Attach to a backpack edge",
            BloomItem.Shotgun => "Short-range spread shot",
            BloomItem.Hammer => "Aimed melee",
            _ => string.Empty
        };

        private static int ModuleIndex(BloomItem item) => item switch
        {
            BloomItem.Reel => 0,
            BloomItem.Coil => 1,
            BloomItem.Capacitor => 2,
            BloomItem.Shotgun => 3,
            _ => -1
        };

        private float ModuleBonus(BloomItem item) => IsEquipped(item)
            ? OwnedRank(item) * RankBonus(item) + (IsLinked(item) ? LinkBonus(item) : 0f)
            : 0f;

        private bool CanUse(BloomItem item) => item switch
        {
            BloomItem.Repair => RepairKits < RepairCapacity,
            BloomItem.MiniMap => !HasMiniMap,
            BloomItem.AreaMap => !HasAreaMap,
            BloomItem.Pouch => backpack.CanCollectPouch,
            BloomItem.Reel or BloomItem.Coil or BloomItem.Capacitor or BloomItem.Shotgun => OwnedRank(item) < 2,
            _ => false
        };

        private static Maps MapFor(BloomItem item) => item switch
        {
            BloomItem.MiniMap => Maps.MiniMap,
            BloomItem.AreaMap => Maps.AreaMap,
            _ => Maps.None
        };

        private bool TryPack(BloomItem item) =>
            backpack.TryFindSpace(item, out Vector2Int position, out int rotation) && backpack.Place(item, position, rotation);

        private Pickup BuildCase(Transform root, Vector2 position, BloomItem kind)
        {
            Vector2 offset = position.y - arena.Floor < .55f
                ? Vector2.up * (arena.Floor + CaseVisualSize.y * .5f - position.y)
                : Vector2.zero;
            BloomVisualKind visual = BloomItemArt.VisualFor(kind);
            float itemSize = BloomItemArt.SpriteFor(kind, paint.Theme) == null ? RevealedPlaceholderSize : RevealedSpriteSize;
            BloomShape item = paint.Placeholder(root, Name(kind), visual, offset, Vector2.one * itemSize, 26);
            float itemBottom = -itemSize * .5f;
            if (item.transform.TryGetComponent(out SpriteRenderer renderer))
                itemBottom = renderer.sprite.bounds.min.y * item.transform.localScale.y;
            item.transform.localPosition += Vector3.up * (CaseVisualSize.y * .5f + ItemCaseGap - itemBottom);

            return new Pickup
            {
                Position = position,
                Root = root,
                Item = kind,
                ClosedCase = paint.Placeholder(root, "Closed Case", BloomVisualKind.ClosedCase, offset, CaseVisualSize, 25),
                OpenCase = paint.Placeholder(root, "Open Case", BloomVisualKind.OpenCase, offset, CaseVisualSize, 25),
                ItemVisual = item
            };
        }
    }
}
