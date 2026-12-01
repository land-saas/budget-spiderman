using System;
using System.Collections.Generic;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Bloom
{
    internal enum BloomItem
    {
        Repair, Reel, Coil, Capacitor, MiniMap, AreaMap, Pouch, Shotgun, Hammer, Crowbar, FireAxe, HeartCore, StaminaCore,
        PouchSquare, PouchStrip, PouchTee, Pistol, Carbine
    }
    internal enum BloomCaseAction { None, Opened, Used, Unlocked, Dismissed }

    internal sealed class BloomGear
    {
        private const float RevealRange = 10.5f;
        private const float UseRange = 2.15f;
        private const float TownChestSpacing = 3.2f;
        private const float ShotgunDistanceFromSpawn = 12f;
        private const float AirdropShotgunUpgradeChance = .10f;
        private static readonly Vector2 CaseVisualSize = new Vector2(1.80f, 1.42f);
        private const float RevealedSpriteSize = 1.50f;
        private const float RevealedPlaceholderSize = 1.30f;
        private const float ItemCaseGap = .13f;
        private const float RewardPopDuration = .30f;
        private const float RewardTakeDuration = .24f;
        private const float AirdropClearance = .68f;
        private const float AirdropSpacing = UseRange + .20f;
        private static readonly float[] AirdropSearchRadii = { 3.2f, 4.6f, 6.2f, 7.8f, 9.4f };
        private static readonly BloomItem[] PouchKinds =
        {
            BloomItem.Pouch, BloomItem.PouchSquare, BloomItem.PouchStrip, BloomItem.PouchTee
        };
        internal const int PackableItemCount = 8;
        internal const int RepairCapacity = 3;
        internal const int HandCapacity = 2;
        private const string NavigationKey = "Bloom.NavigationTools";

        [Flags]
        private enum Maps { None = 0, MiniMap = 1, AreaMap = 2 }

        private readonly BloomPaint paint;
        private readonly BloomArena arena;
        private readonly BloomPlayer player;
        private readonly Func<bool> isPlaytest;
        private readonly BloomGameplaySettings.SupplyTuning supplyTuning;
        private readonly int startingHearts;
        private readonly int startingStamina;
        private readonly BloomBackpack backpack;
        private readonly int[] ownedRanks = new int[PackableItemCount];
        private readonly List<Pickup> airdrops = new List<Pickup>();
        private Pickup[] supplies = Array.Empty<Pickup>();
        private Transform field, airdropField;
        private Pickup nearby;
        private Maps? storedMaps;
        private Maps testMaps;

        private sealed class Pickup
        {
            internal Vector2 Position;
            internal Transform Root;
            internal BloomShape ClosedCase;
            internal BloomShape OpenCase;
            internal BloomShape ItemVisual;
            internal SpriteRenderer ItemSprite;
            internal Color ItemTint;
            internal BloomItem Item;
            internal BloomAirdropView Airdrop;
            internal Vector3 ItemBaseScale, ItemStart, ItemRest, TakeStart;
            internal float DescentElapsed, OpenElapsed;
            internal float TakeElapsed = -1f;
            internal float TakeStartScale;
            internal bool Discovered;
            internal bool Opened;
            internal bool Used;
            internal bool Landed => Airdrop == null || DescentElapsed >= BloomAirdropView.DescentDuration;
        }

        internal int Slots => PackableItemCount;
        internal RectInt BackpackBounds => backpack.Bounds;
        internal int BackpackWidth => backpack.Bounds.width;
        internal int BackpackHeight => backpack.Bounds.height;
        internal int MaximumBackpackWidth => backpack.MaximumWidth;
        internal int MaximumBackpackHeight => backpack.MaximumHeight;
        internal int BackpackCellCount => backpack.CellCount;
        internal ulong ActiveBackpackCells => backpack.ActiveCells;
        internal ulong PatchedBackpackCells => backpack.PatchedCells;
        internal int Pouches => backpack.Pouches;
        internal BloomItem? PendingPouch => backpack.PendingPouch;
        internal int PouchReach(BloomItem item) => backpack.PouchReach(item);
        internal int Count => supplies.Length;
        internal int UsedCount { get; private set; }
        internal int OpenedCount { get; private set; }
        internal IEnumerable<Vector2> AirdropMarkers
        {
            get
            {
                foreach (var drop in airdrops)
                    if (!drop.Used) yield return drop.Position;
            }
        }
#if UNITY_EDITOR || BLOOM_PLAYTEST
        internal Func<bool> IsTestRun { get; set; }
        internal int AirdropCount => airdrops.Count;
        internal Vector2? LatestAirdropPosition => airdrops.Count == 0 ? null : airdrops[airdrops.Count - 1].Position;
        internal bool LatestAirdropLanded => airdrops.Count > 0 && airdrops[airdrops.Count - 1].Landed;

        internal void BuildTestCases(params BloomItem[] items) => BuildSupplies(arena.SupplySites, items);

        internal bool EquipTestWeapon(BloomItem weapon)
        {
            if (IsTestRun?.Invoke() != true || !IsWeapon(weapon)) return false;
            for (int slot = EquipmentCount - 1; slot >= 0; slot--)
                if (At(slot) is BloomItem packed && IsWeapon(packed)) backpack.Stash(packed);
            if (weapon == BloomItem.Hammer) return true;

            int index = ModuleIndex(weapon);
            ownedRanks[index] = Mathf.Max(1, ownedRanks[index]);
            if (TryPack(weapon)) return true;
            // A full test backpack must still let the selected weapon be exercised.
            for (int slot = EquipmentCount - 1; slot >= 0; slot--)
                if (At(slot) is BloomItem packed) backpack.Stash(packed);
            return TryPack(weapon);
        }

        internal bool GiveTestItem(BloomItem item) => IsTestRun?.Invoke() == true && CanUse(item) && GrantReward(item);
#endif
        internal bool HasMiniMap => (UnlockedMaps & Maps.MiniMap) != 0;
        internal bool HasAreaMap => (UnlockedMaps & Maps.AreaMap) != 0;
        internal bool HasShotgun => EquippedRanged == BloomItem.Shotgun;
        internal int ShotgunRank => HasShotgun ? OwnedRank(BloomItem.Shotgun) : 0;
        internal BloomItem? EquippedRanged => IsEquipped(BloomItem.Shotgun) ? BloomItem.Shotgun :
            IsEquipped(BloomItem.Pistol) ? BloomItem.Pistol : IsEquipped(BloomItem.Carbine) ? BloomItem.Carbine : null;
        internal int RangedRank => EquippedRanged is BloomItem gun ? OwnedRank(gun) : 0;
        internal bool HasHammer => EquippedMelee == BloomItem.Hammer;
        internal int EquipmentCount => backpack.Count;
        internal int PassiveCount => EquipmentCount - (EquippedRanged.HasValue ? 1 : 0) - (PackedMelee.HasValue ? 1 : 0);
        private BloomItem? PackedMelee => IsEquipped(BloomItem.Crowbar) ? BloomItem.Crowbar :
            IsEquipped(BloomItem.FireAxe) ? BloomItem.FireAxe : null;
        internal BloomItem? EquippedMelee => PackedMelee ??
            (EquippedRanged is not BloomItem gun || HandCost(gun) < HandCapacity ? BloomItem.Hammer : (BloomItem?)null);
        internal BloomItem MainHand => EquippedMelee ?? EquippedRanged ?? BloomItem.Hammer;
        internal BloomItem? OffHand => EquippedMelee == BloomItem.FireAxe ? BloomItem.FireAxe :
            EquippedRanged;
        internal int RepairKits { get; private set; }
        internal bool CanUseRepair => RepairKits > 0 && player.Health > 0 && player.Health < player.MaxHealth;
        internal float SwingBonus => ModuleBonus(BloomItem.Reel);
        internal float MeleeRateMultiplier => 1f + ModuleBonus(BloomItem.Coil);
        internal float DashMultiplier => 1f - ModuleBonus(BloomItem.Capacitor);
        private bool IsPlaytest => isPlaytest?.Invoke() == true;
        private Maps UnlockedMaps
        {
            get
            {
#if UNITY_EDITOR || BLOOM_PLAYTEST
                if (IsTestRun?.Invoke() == true) return Maps.MiniMap | Maps.AreaMap;
#endif
                return IsPlaytest ? testMaps : PersistentMaps;
            }
        }
        private Maps PersistentMaps => storedMaps ??= (Maps)PlayerPrefs.GetInt(NavigationKey, 0);

        internal BloomGear(BloomPaint paint, BloomArena arena, BloomPlayer player, Func<bool> isPlaytest = null,
            BloomGameplaySettings settings = null)
        {
            this.paint = paint;
            this.arena = arena;
            this.player = player;
            this.isPlaytest = isPlaytest;
            settings = BloomGameplaySettings.Resolve(settings);
            supplyTuning = settings.Supply;
            startingHearts = settings.Combat.StartingHearts;
            startingStamina = settings.Dash.StartingStamina;
            backpack = new BloomBackpack(settings);
        }

        internal void ResetRun()
        {
            backpack.Reset();
            Array.Clear(ownedRanks, 0, ownedRanks.Length);
            RepairKits = 0;
        }

        internal void BeginStop(int seed)
        {
            if (airdropField != null)
            {
                airdropField.gameObject.SetActive(false);
                Object.Destroy(airdropField.gameObject);
            }

            airdropField = paint.Group(paint.Root, "Airdrops");
            airdrops.Clear();
            var random = new System.Random(seed ^ 0x2C383795);
            IReadOnlyList<Vector2> sites = arena.IsStreetMap ? ChooseTownSupplySites(random) : arena.SupplySites;
            BloomItem[] loot = arena.IsStreetMap ? GenerateTownCaseLoot(sites.Count, random) : GenerateSideCaseLoot(sites.Count, random);
            BuildSupplies(sites, loot);
        }

        private void BuildSupplies(IReadOnlyList<Vector2> sites, IReadOnlyList<BloomItem> loot)
        {
            if (loot.Count > sites.Count) throw new ArgumentException("Every item needs a supply site.", nameof(loot));
            if (field != null)
            {
                field.gameObject.SetActive(false);
                Object.Destroy(field.gameObject);
            }

            field = paint.Group(paint.Root, "Equipment cases");
            UsedCount = OpenedCount = 0;
            supplies = new Pickup[loot.Count];
            for (int i = 0; i < loot.Count; i++)
            {
                Transform root = paint.Group(field, "Equipment case");
                root.localPosition = sites[i];
                supplies[i] = BuildCase(root, sites[i], loot[i]);
                root.gameObject.SetActive(false);
            }
            UpdateNearby();
        }

        internal bool CallAirdrop(int level)
        {
            if (!arena.IsStreetMap || airdropField == null ||
                (airdrops.Count > 0 && !airdrops[airdrops.Count - 1].Used)) return false;

            var random = new System.Random(unchecked(arena.Seed ^ (level * 16777619) ^ 0x51D04C57));
            Vector2 position = ChooseAirdropSite(random);
            Transform root = paint.Group(airdropField, "Airdrop");
            root.localPosition = position;
            BloomItem item = AirdropReward(random);
            var drop = BuildCase(root, position, item, new BloomAirdropView(paint, root));
            drop.ItemVisual.enabled = false;
            airdrops.Add(drop);
            return true;
        }

        private BloomItem AirdropReward(System.Random random)
        {
            if (player.MaxHealth == startingHearts && CanUse(BloomItem.HeartCore)) return BloomItem.HeartCore;
            if (player.MaxStamina == startingStamina && CanUse(BloomItem.StaminaCore)) return BloomItem.StaminaCore;
            return RollSupplyItem(random, supplyTuning.AirdropGearChance, allowShotgunUpgrade: true);
        }

        internal bool Step(float dt)
        {
            foreach (var pickup in supplies) AdvanceReward(pickup, dt);
            bool landedThisStep = false;
            foreach (var drop in airdrops)
            {
                bool wasLanded = drop.Landed;
                drop.DescentElapsed += dt;
                AdvanceReward(drop, dt);
                landedThisStep |= !wasLanded && drop.Landed;
            }
            UpdateNearby();
            return landedThisStep;
        }

        private static void AdvanceReward(Pickup pickup, float dt)
        {
            if (pickup.Opened && pickup.OpenElapsed < RewardPopDuration)
                pickup.OpenElapsed = Mathf.Min(RewardPopDuration, pickup.OpenElapsed + dt);
            if (pickup.TakeElapsed >= 0f && pickup.TakeElapsed < RewardTakeDuration)
                pickup.TakeElapsed = Mathf.Min(RewardTakeDuration, pickup.TakeElapsed + dt);
        }

        private Vector2 ChooseAirdropSite(System.Random random)
        {
            BloomStreetLayout street = arena.Street;
            float walkRadius = BloomPlayer.Radius;
            Vector2 origin = street.RoofExit(player.Position, walkRadius);
            if (!street.Walkable(origin, walkRadius))
                origin = street.RoofExit(arena.Spawn, walkRadius);

            Vector2 best = origin;
            float bestSpacing = LandingSpacing(origin);
            float startingAngle = (float)random.NextDouble() * Mathf.PI * 2f;
            foreach (float radius in AirdropSearchRadii)
            {
                for (int step = 0; step < 16; step++)
                {
                    float angle = startingAngle + step * Mathf.PI / 8f;
                    Vector2 offset = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * radius;
                    Vector2 candidate = origin + offset;
                    if (!street.Walkable(candidate, walkRadius) || !street.ClearPath(origin, candidate) ||
                        (street.Move(origin, offset, walkRadius) - candidate).sqrMagnitude > .0025f)
                        continue;

                    float spacing = LandingSpacing(candidate);
                    if (spacing >= 1f && street.Walkable(candidate, AirdropClearance)) return candidate;
                    if (spacing <= bestSpacing) continue;
                    best = candidate;
                    bestSpacing = spacing;
                }
            }
            return best;
        }

        private float LandingSpacing(Vector2 position)
        {
            const float transportSpacing = BloomGame.ExitRange + .8f;
            const float spacingSquared = AirdropSpacing * AirdropSpacing;
            float spacing = (position - arena.Exit).sqrMagnitude / (transportSpacing * transportSpacing);
            foreach (var pickup in supplies)
                spacing = Mathf.Min(spacing, (pickup.Position - position).sqrMagnitude / spacingSquared);
            foreach (var drop in airdrops)
                spacing = Mathf.Min(spacing, (drop.Position - position).sqrMagnitude / spacingSquared);
            return spacing;
        }

        private List<Vector2> ChooseTownSupplySites(System.Random random)
        {
            const float vanClearance = BloomGame.ExitRange + UseRange;
            const float farDistanceSquared = ShotgunDistanceFromSpawn * ShotgunDistanceFromSpawn;
            const float spacingSquared = TownChestSpacing * TownChestSpacing;
            BloomStreetLayout street = arena.Street;
            var candidates = new List<Vector2>(arena.SupplySites.Length);
            var distant = new List<int>();
            int farthest = 0;
            float farthestDistance = -1f;
            foreach (Vector2 site in arena.SupplySites)
            {
                if ((site - arena.Exit).sqrMagnitude <= vanClearance * vanClearance ||
                    !street.Walkable(site, BloomPlayer.Radius) ||
                    street.NextWaypoint(arena.Spawn, site, BloomPlayer.Radius) == arena.Spawn)
                    continue;

                float distance = (site - arena.Spawn).sqrMagnitude;
                if (distance >= farDistanceSquared) distant.Add(candidates.Count);
                if (distance > farthestDistance)
                {
                    farthest = candidates.Count;
                    farthestDistance = distance;
                }
                candidates.Add(site);
            }

            int count = supplyTuning.MaximumTownChests;
            var selected = new List<Vector2>(count);
            if (candidates.Count == 0) return selected;

            int shotgun = distant.Count > 0 ? distant[random.Next(distant.Count)] : farthest;
            selected.Add(candidates[shotgun]);
            candidates.RemoveAt(shotgun);
            while (selected.Count < count)
            {
                int best = -1;
                float bestScore = -1f;
                for (int i = 0; i < candidates.Count; i++)
                {
                    float nearest = float.PositiveInfinity;
                    foreach (Vector2 site in selected)
                        nearest = Mathf.Min(nearest, (candidates[i] - site).sqrMagnitude);
                    if (nearest < spacingSquared) continue;

                    float score = Mathf.Sqrt(nearest) * (.30f + 1.40f * (float)random.NextDouble());
                    if (score <= bestScore) continue;
                    best = i;
                    bestScore = score;
                }
                if (best < 0) break;
                selected.Add(candidates[best]);
                candidates.RemoveAt(best);
            }

            for (int i = selected.Count - 1; i > 1; i--)
            {
                int j = random.Next(1, i + 1);
                (selected[i], selected[j]) = (selected[j], selected[i]);
            }
            return selected;
        }

        private BloomItem[] GenerateTownCaseLoot(int count, System.Random random)
        {
            var loot = new BloomItem[count];
            bool pouchOffered = false;
            for (int i = 0; i < count; i++)
            {
                BloomItem item = i switch
                {
                    0 => BloomItem.Shotgun,
                    1 when !HasMiniMap => BloomItem.MiniMap,
                    1 when !HasAreaMap => BloomItem.AreaMap,
                    2 => RollSupplyItem(random, supplyTuning.CommonChestGearChance, allowPouch: !pouchOffered),
                    _ => RollSupplyItem(random, supplyTuning.SupplyChestGearChance, allowPouch: !pouchOffered)
                };
                pouchOffered |= IsPouch(item);
                loot[i] = item;
            }
            return loot;
        }

        private BloomItem[] GenerateSideCaseLoot(int count, System.Random random)
        {
            var loot = new BloomItem[count];
            int repairIndex = count > 1 ? random.Next(1, count) : -1;
            List<BloomItem> pouches = AvailablePouches();
            bool offerShotgun = CanUse(BloomItem.Shotgun);
            for (int i = 0; i < count; i++)
            {
                loot[i] = i == repairIndex ? BloomItem.Repair : (BloomItem)random.Next((int)BloomItem.Reel, (int)BloomItem.Capacitor + 1);
                if (i == 0 || i == repairIndex) continue;
                if (pouches.Count > 0)
                {
                    loot[i] = pouches[random.Next(pouches.Count)];
                    pouches.Clear();
                }
                else if (offerShotgun)
                {
                    loot[i] = BloomItem.Shotgun;
                    offerShotgun = false;
                }
            }
            return loot;
        }

        private BloomItem RollSupplyItem(System.Random random, float gearChance, bool allowPouch = true,
            bool allowShotgunUpgrade = false)
        {
            if (random.NextDouble() >= gearChance && CanUse(BloomItem.Repair)) return BloomItem.Repair;
            if (allowShotgunUpgrade && OwnedRank(BloomItem.Shotgun) == 1 &&
                random.NextDouble() < AirdropShotgunUpgradeChance)
                return BloomItem.Shotgun;

            var options = new List<BloomItem>(PackableItemCount + 2);
            for (int part = (int)BloomItem.Reel; part <= (int)BloomItem.Capacitor; part++)
                if (CanUse((BloomItem)part)) options.Add((BloomItem)part);
            List<BloomItem> pouches = allowPouch ? AvailablePouches() : null;
            // Roll the patch category once so extra shapes do not increase its loot weight.
            if (pouches is { Count: > 0 }) options.Add(BloomItem.Pouch);
            if (CanUse(BloomItem.Crowbar)) options.Add(BloomItem.Crowbar);
            if (CanUse(BloomItem.FireAxe)) options.Add(BloomItem.FireAxe);
            if (CanUse(BloomItem.Pistol)) options.Add(BloomItem.Pistol);
            if (CanUse(BloomItem.Carbine)) options.Add(BloomItem.Carbine);
            if (CanUse(BloomItem.HeartCore)) options.Add(BloomItem.HeartCore);
            if (CanUse(BloomItem.StaminaCore)) options.Add(BloomItem.StaminaCore);
            if (options.Count == 0) return BloomItem.Repair;
            BloomItem choice = options[random.Next(options.Count)];
            return choice == BloomItem.Pouch ? pouches[random.Next(pouches.Count)] : choice;
        }

        private List<BloomItem> AvailablePouches()
        {
            var pouches = new List<BloomItem>(PouchKinds.Length);
            foreach (BloomItem pouch in PouchKinds)
                if (backpack.CanCollectPouch(pouch)) pouches.Add(pouch);
            return pouches;
        }

        internal string NearbyAction
        {
            get
            {
                if (nearby == null) return null;
                if (!nearby.Opened) return nearby.Airdrop != null ? "OPEN AIRDROP" : "OPEN CASE";
                BloomItem item = nearby.Item;
                if (nearby.Airdrop != null && !CanUse(item)) return "DISMISS AIRDROP";
                if (MapFor(item) != Maps.None)
                    return (CanUse(item) ? "UNLOCK " : "UNLOCKED  •  ") + Name(item).ToUpperInvariant();
                if (item == BloomItem.Repair)
                    return CanUse(item) ? $"TAKE REPAIR KIT  •  {RepairKits}/{RepairCapacity}" : "REPAIR KIT  •  BAG FULL";
                if (item == BloomItem.HeartCore)
                    return CanUse(item) ? "TAKE HEART CORE  •  +1 MAX HEALTH" : "HEART CORE  •  MAX HEALTH";
                if (item == BloomItem.StaminaCore)
                    return CanUse(item) ? "TAKE STAMINA CORE  •  +1 MAX STAMINA" : "STAMINA CORE  •  MAX STAMINA";
                if (IsPouch(item))
                {
                    string patch = Name(item).ToUpperInvariant();
                    return CanUse(item) ? $"TAKE {patch}" : $"{patch}  •  NO ROOM";
                }
                string name = Name(item).ToUpperInvariant();
                if (!CanUse(item))
                    return name + "  •  MAX RANK";
                if (OwnedRank(item) > 0) return "UPGRADE " + name + "  II";
                if (IsWeapon(item))
                    return "TAKE " + name + "  •  PACK TO EQUIP";
                string action = backpack.TryFindSpace(item, out _, out _) ? "PACK " : "STASH ";
                return action + name + "   •   " + Description(item).ToUpperInvariant();
            }
        }

        internal bool NearbyCanInteract => nearby != null && (!nearby.Opened || nearby.Airdrop != null || CanUse(nearby.Item));

        internal BloomItem? At(int slot) => backpack.ItemAt(slot);
        internal int RankAt(int slot) => At(slot) is BloomItem item ? OwnedRank(item) : 0;

        internal int OwnedRank(BloomItem item)
        {
            int index = ModuleIndex(item);
            return index >= 0 ? ownedRanks[index] : 0;
        }

        internal bool IsEquipped(BloomItem item) => TryGetPlacement(item, out _, out _);

        internal bool IsStashed(BloomItem item) => IsPouch(item) ? PendingPouch == item :
            OwnedRank(item) > 0 && !IsEquipped(item);

        internal int HandCost(BloomItem item) => item switch
        {
            BloomItem.Hammer or BloomItem.Crowbar or BloomItem.Pistol => 1,
            BloomItem.FireAxe or BloomItem.Carbine => 2,
            BloomItem.Shotgun => backpack.ShotgunHands,
            _ => 0
        };

        internal bool HandsAvailableFor(BloomItem item) =>
            !IsWeapon(item) || item == BloomItem.Hammer || ConflictingWeaponSlots(item) == 0;

        private int ConflictingWeaponSlots(BloomItem item)
        {
            int conflicts = 0;
            bool ranged = IsRangedWeapon(item);
            int hands = HandCost(item);
            for (int slot = 0; slot < EquipmentCount; slot++)
            {
                if (At(slot) is not BloomItem other || other == item || !IsWeapon(other)) continue;
                if (IsRangedWeapon(other) == ranged || hands + HandCost(other) > HandCapacity)
                    conflicts |= 1 << slot;
            }
            return conflicts;
        }

        internal bool TryGetPlacement(BloomItem item, out Vector2Int position, out int rotation) =>
            backpack.TryGetPlacement(item, out position, out rotation);

        internal bool IsBackpackCell(Vector2Int cell) => backpack.Contains(cell);

        internal bool TryFindPouchPlacement(out Vector2Int position, out int rotation)
        {
            if (PendingPouch is BloomItem item) return TryFindPouchPlacement(item, out position, out rotation);
            position = default;
            rotation = 0;
            return false;
        }

        internal bool TryFindPouchPlacement(BloomItem item, out Vector2Int position, out int rotation) =>
            backpack.TryFindPouchPlacement(item, out position, out rotation);

        internal bool TryFindWeaponPlacement(BloomItem item, out Vector2Int position, out int rotation)
        {
            if (IsWeapon(item) && IsStashed(item))
                return backpack.TryFindSpace(item, out position, out rotation, ConflictingWeaponSlots(item));
            position = default;
            rotation = 0;
            return false;
        }

        internal bool WillSwapWeapon(BloomItem item, Vector2Int position, int rotation) =>
            IsWeapon(item) && IsStashed(item) &&
            backpack.WillStashWeapons(item, position, rotation, ConflictingWeaponSlots(item));

        internal bool CanPlace(BloomItem item, Vector2Int position, int rotation) => IsPouch(item)
            ? backpack.CanAttachPouch(item, position, rotation)
            : CanPack(item, out int? weaponSlotsToStash) && backpack.CanPlace(item, position, rotation, weaponSlotsToStash);

        internal bool Place(BloomItem item, Vector2Int position, int rotation) => IsPouch(item)
            ? backpack.AttachPouch(item, position, rotation)
            : CanPack(item, out int? weaponSlotsToStash) && backpack.Place(item, position, rotation, weaponSlotsToStash);

        private bool CanPack(BloomItem item, out int? weaponSlotsToStash)
        {
            weaponSlotsToStash = null;
            if (OwnedRank(item) == 0) return false;
            if (IsWeapon(item) && !IsEquipped(item))
            {
                weaponSlotsToStash = ConflictingWeaponSlots(item);
                return true;
            }
            return HandsAvailableFor(item);
        }

        internal bool Stash(BloomItem item) => backpack.Stash(item);

        internal bool IsLinked(BloomItem item) => !IsWeapon(item) && backpack.IsLinked(item);

        internal bool WouldLink(BloomItem item, Vector2Int position, int rotation) =>
            !IsPouch(item) && !IsWeapon(item) && CanPlace(item, position, rotation) &&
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

        internal Vector2 PositionAt(int index) => supplies[index].Position;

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
                ConsiderPickup(pickup, ref nearest);
            foreach (var drop in airdrops)
                ConsiderPickup(drop, ref nearest);
        }

        private void ConsiderPickup(Pickup pickup, ref float nearest)
        {
            if (pickup.Used || !pickup.Landed) return;
            float distance = (pickup.Position - player.Position).sqrMagnitude;
            if (distance > RevealRange * RevealRange || !arena.ClearPath(player.Position, pickup.Position)) return;
            pickup.Discovered = true;
            if (distance > nearest) return;
            nearest = distance;
            nearby = pickup;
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
            if (!CanUse(nearby.Item))
            {
                if (nearby.Airdrop == null) return BloomCaseAction.None;
                nearby.Used = true;
                nearby = null;
                return BloomCaseAction.Dismissed;
            }
            BloomItem item = nearby.Item;
            if (!GrantReward(item)) return BloomCaseAction.None;
            float reveal = RewardPop(nearby.OpenElapsed);
            nearby.TakeStart = Vector3.LerpUnclamped(nearby.ItemStart, nearby.ItemRest, reveal);
            nearby.TakeStartScale = RewardScale(reveal);
            nearby.TakeElapsed = 0f;
            nearby.Used = true;
            UsedCount++;
            nearby = null;
            return MapFor(item) == Maps.None ? BloomCaseAction.Used : BloomCaseAction.Unlocked;
        }

        private bool GrantReward(BloomItem item)
        {
            Maps map = MapFor(item);
            if (map != Maps.None)
                UnlockMap(map);
            else if (item == BloomItem.Repair)
                RepairKits++;
            else if (item == BloomItem.HeartCore)
                player.IncreaseHealthCapacity();
            else if (item == BloomItem.StaminaCore)
                player.IncreaseStaminaCapacity();
            else if (IsPouch(item))
                return backpack.CollectPouch(item);
            else
            {
                int index = ModuleIndex(item);
                ownedRanks[index]++;
                if (ownedRanks[index] == 1 && !IsWeapon(item)) TryPack(item);
            }
            return true;
        }

        private void UnlockMap(Maps map)
        {
#if UNITY_EDITOR || BLOOM_PLAYTEST
            if (IsTestRun?.Invoke() == true) return;
#endif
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
                PresentReward(pickup);
                if (!pickup.Root.gameObject.activeSelf) pickup.Root.gameObject.SetActive(true);
            }
            foreach (var drop in airdrops)
            {
                drop.Airdrop.Present(drop.DescentElapsed, drop.Opened, drop.OpenElapsed);
                PresentReward(drop);
            }
        }

        private void PresentReward(Pickup pickup)
        {
            bool taking = pickup.TakeElapsed >= 0f && pickup.TakeElapsed < RewardTakeDuration;
            bool visible = pickup.Landed && pickup.Opened && (!pickup.Used || taking);
            pickup.ItemVisual.enabled = visible;
            if (!visible) return;

            var view = pickup.ItemVisual.transform;
            if (!taking)
            {
                float reveal = RewardPop(pickup.OpenElapsed);
                view.localPosition = Vector3.LerpUnclamped(pickup.ItemStart, pickup.ItemRest, reveal);
                view.localScale = pickup.ItemBaseScale * RewardScale(reveal);
                return;
            }

            float time = pickup.TakeElapsed / RewardTakeDuration;
            float travel = Mathf.SmoothStep(0f, 1f, time);
            float arc = Mathf.Sin(time * Mathf.PI);
            Vector3 target = player.Position - pickup.Position;
            view.localPosition = Vector3.Lerp(pickup.TakeStart, target, travel) + Vector3.up * (.28f * arc);
            view.localScale = pickup.ItemBaseScale * (Mathf.Lerp(pickup.TakeStartScale, .18f, travel) + .12f * arc);
            if (pickup.ItemSprite != null)
            {
                Color tint = pickup.ItemTint;
                tint.a *= 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.42f, 1f, time));
                pickup.ItemSprite.color = tint;
            }
        }

        private static float RewardPop(float elapsed)
        {
            float remaining = 1f - Mathf.Clamp01(elapsed / RewardPopDuration);
            return 1f + remaining * remaining * (1.35f - 2.35f * remaining);
        }

        private static float RewardScale(float reveal) => Mathf.LerpUnclamped(.42f, 1f, reveal);

        internal Color ColorFor(BloomItem kind) => paint.Theme.GetColor(BloomItemArt.VisualFor(kind));

        internal static bool IsWeapon(BloomItem item) =>
            IsRangedWeapon(item) || item is BloomItem.Hammer or BloomItem.Crowbar or BloomItem.FireAxe;

        internal static bool IsRangedWeapon(BloomItem item) => item is BloomItem.Shotgun or BloomItem.Pistol or BloomItem.Carbine;

        internal static bool IsPouch(BloomItem item) =>
            item is BloomItem.Pouch or BloomItem.PouchSquare or BloomItem.PouchStrip or BloomItem.PouchTee;

        internal static bool IsPackableItem(BloomItem item) => ModuleIndex(item) >= 0;

        internal static string Name(BloomItem kind) => kind switch
        {
            BloomItem.Reel => "Reel",
            BloomItem.Coil => "Coil",
            BloomItem.Capacitor => "Capacitor",
            BloomItem.MiniMap => "Minimap",
            BloomItem.AreaMap => "Area Map",
            BloomItem.Pouch => "Bag patch",
            BloomItem.PouchSquare => "Square patch",
            BloomItem.PouchStrip => "Strip patch",
            BloomItem.PouchTee => "T patch",
            BloomItem.Shotgun => "Shotgun",
            BloomItem.Pistol => "Pistol",
            BloomItem.Carbine => "AK Carbine",
            BloomItem.Hammer => "Hammer",
            BloomItem.Crowbar => "Crowbar",
            BloomItem.FireAxe => "Fire Axe",
            BloomItem.HeartCore => "Heart Core",
            BloomItem.StaminaCore => "Stamina Core",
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
            BloomItem.Pouch or BloomItem.PouchSquare or BloomItem.PouchStrip or BloomItem.PouchTee => "Attach to a backpack edge",
            BloomItem.Shotgun => "Short-range spread shot",
            BloomItem.Pistol => "Quick single shots",
            BloomItem.Carbine => "Long-range automatic fire",
            BloomItem.Hammer => "Aimed melee",
            BloomItem.Crowbar => "Fast melee sweeps",
            BloomItem.FireAxe => "Heavy melee sweeps",
            BloomItem.HeartCore => "Adds one heart to your health limit",
            BloomItem.StaminaCore => "Adds one charge to your dash stamina",
            _ => string.Empty
        };

        private static int ModuleIndex(BloomItem item) => item switch
        {
            BloomItem.Reel => 0,
            BloomItem.Coil => 1,
            BloomItem.Capacitor => 2,
            BloomItem.Shotgun => 3,
            BloomItem.Crowbar => 4,
            BloomItem.FireAxe => 5,
            BloomItem.Pistol => 6,
            BloomItem.Carbine => 7,
            _ => -1
        };

        private float ModuleBonus(BloomItem item) => IsEquipped(item)
            ? OwnedRank(item) * RankBonus(item) + (IsLinked(item) ? LinkBonus(item) : 0f)
            : 0f;

        private bool CanUse(BloomItem item) => IsPouch(item) ? backpack.CanCollectPouch(item) : item switch
        {
            BloomItem.Repair => RepairKits < RepairCapacity,
            BloomItem.HeartCore => player.CanIncreaseHealthCapacity,
            BloomItem.StaminaCore => player.CanIncreaseStaminaCapacity,
            BloomItem.MiniMap => !HasMiniMap,
            BloomItem.AreaMap => !HasAreaMap,
            BloomItem.Reel or BloomItem.Coil or BloomItem.Capacitor or BloomItem.Shotgun or
                BloomItem.Crowbar or BloomItem.FireAxe or BloomItem.Pistol or BloomItem.Carbine => OwnedRank(item) < 2,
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

        private Pickup BuildCase(Transform root, Vector2 position, BloomItem kind, BloomAirdropView airdrop = null)
        {
            Vector2 offset = airdrop == null && position.y - arena.Floor < CaseVisualSize.y * .5f
                ? Vector2.up * (arena.Floor + CaseVisualSize.y * .5f - position.y)
                : Vector2.zero;
            BloomShape closed = airdrop == null
                ? paint.Placeholder(root, "Closed Case", BloomVisualKind.ClosedCase, offset, CaseVisualSize, 25) : null;
            BloomShape open = airdrop == null
                ? paint.Placeholder(root, "Open Case", BloomVisualKind.OpenCase, offset, CaseVisualSize, 25) : null;
            float containerTop = airdrop?.OpenedCrateTop ?? CaseVisualSize.y * .5f;
            if (open != null && open.transform.TryGetComponent(out SpriteRenderer chestRenderer))
                containerTop = BloomItemArt.ContentBounds(chestRenderer.sprite).max.y * open.transform.localScale.y;

            BloomVisualKind visual = BloomItemArt.VisualFor(kind);
            float itemSize = BloomItemArt.SpriteFor(kind, paint.Theme) == null ? RevealedPlaceholderSize : RevealedSpriteSize;
            BloomShape item = paint.Placeholder(root, Name(kind), visual, offset, Vector2.one * itemSize, 26);
            float itemBottom = -itemSize * .5f;
            item.transform.TryGetComponent(out SpriteRenderer renderer);
            if (renderer != null)
                itemBottom = BloomItemArt.ContentBounds(renderer.sprite).min.y * item.transform.localScale.y;
            item.transform.localPosition += Vector3.up * (containerTop + ItemCaseGap - itemBottom);

            return new Pickup
            {
                Position = position,
                Root = root,
                Item = kind,
                ClosedCase = closed,
                OpenCase = open,
                ItemVisual = item,
                ItemSprite = renderer,
                ItemTint = renderer != null ? renderer.color : Color.white,
                ItemBaseScale = item.transform.localScale,
                ItemStart = (Vector3)offset + Vector3.up * (containerTop * .12f),
                ItemRest = item.transform.localPosition,
                Airdrop = airdrop
            };
        }
    }
}
