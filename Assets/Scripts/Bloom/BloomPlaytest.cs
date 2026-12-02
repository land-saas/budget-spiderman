#if UNITY_EDITOR || BLOOM_PLAYTEST
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace Bloom
{
    // Drives the same input queues and simulation as the shipped player.
    internal sealed class BloomPlaytest : MonoBehaviour
    {
        private const float Tick = 1f / 120f;
        private BloomGame game;
        private string output;
        private int failures;
        private BloomStreetLayout navigationStreet;
        private Vector2 navigationTarget, navigationWaypoint;
        private int navigationTicks;

#if BLOOM_PLAYTEST
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void StartFromCommandLine()
        {
            string[] args = Environment.GetCommandLineArgs();
            int index = Array.IndexOf(args, "-bloom-playtest");
            if (index < 0 || index + 1 == args.Length) return;
            var game = FindAnyObjectByType<BloomGame>();
            if (game == null) return;
            var runner = game.gameObject.AddComponent<BloomPlaytest>();
            runner.StartChecks(game, args[index + 1]);
        }
#endif

        internal void StartChecks(BloomGame root, string folder)
        {
            game = root;
            output = folder;
            Directory.CreateDirectory(output);
            game.DriveTest = true;
            Application.runInBackground = true;
            AudioListener.pause = true;
            StartCoroutine(Checks());
        }

        private IEnumerator Checks()
        {
            yield return null;
            Check(game.State == BloomGame.Phase.Title, "Title loads");
            if (game.UseHeavy) game.SwitchLoadout();
            Check(game.GetComponentsInChildren<MeshFilter>().Length == 0, "The title opens on a plain background");
            Check(game.Theme.name == "Bloom Theme" && game.View.clearFlags == CameraClearFlags.SolidColor
                && game.View.backgroundColor == game.Theme.Background,
                "The playable scene references the editable theme and uses its solid camera color");
            CheckThemeFonts();
            CheckThemeReplacement();
            CheckMeshArt("The default scene limits sprites to the town map, regular enemies, equipment and weapons");
            CheckEnemySpriteAssignments();
            CheckUnifiedSpriteArt();
            yield return Capture("Bloom-title.png");

            var player = game.Player;
            var arena = game.Arena;
            var combat = game.Combat;
            const int swingSeed = 28417;
            game.StartRun(swingSeed);
            Check(game.State == BloomGame.Phase.Playing && game.RunSeed == swingSeed && game.Stop == BloomStopKind.Town
                && arena.IsStreetMap && arena.Street.MapTexture != null && arena.Street.MapTexture.filterMode == FilterMode.Point
                && arena.Dividers.Length == 0,
                "Start enters the top-down Crosswind map directly");
            Check(arena.CacheSites.Length == 0 && game.Fuel.Count == 0 && combat.Fuel == 0 && combat.FuelRequired == 10,
                "Crosswind starts with zero fuel and no authored caches, and requires ten drops");
            Check(player.Health == 3 && player.MaxHealth == 3, "The player starts a new run with three full hearts");
            CheckToolbarTargets("All eight toolbar cells are empty at the start of a run");
            CheckStreetMapReadability(arena.Street);
            yield return Capture("Bloom-town-street.png");
            yield return Capture("Bloom-town.png", overview: true);
            CheckBasicPlayer();
            Check(VisibleWeapon(BloomItem.Hammer) != null && VisibleWeapon(BloomItem.Shotgun) == null,
                "The player visibly carries the starting hammer in the world");
            Check(VisibleWeaponGrips() == 1, "The starter hammer visibly uses one gripping hand");
            yield return Capture("Bloom-player.png", playerZoom: 2.3f);

            combat.AddTestRiser(Vector2.Lerp(arena.Spawn, arena.SupplySites[0], .68f));
            combat.Render();
            var riserBody = game.transform.Find("Bloom World/Enemies/Riser/Body");
            bool hasRiserArt = game.Theme.GetStyle(BloomVisualKind.Riser).Prefab != null;
            var riserSprite = riserBody?.GetComponentInChildren<SpriteRenderer>();
            var riserMesh = riserBody?.GetComponentInChildren<MeshRenderer>();
            Check(arena.IsStreetMap && (hasRiserArt
                ? riserSprite != null && riserSprite.enabled && riserSprite.gameObject.activeInHierarchy && riserSprite.sprite != null
                : riserMesh != null && riserMesh.enabled && riserMesh.gameObject.activeInHierarchy && riserSprite == null),
                hasRiserArt ? "A regular enemy renders with its sprite in the top-down town"
                    : "A regular enemy renders with its primitive in a clean checkout");
            yield return Capture("Bloom-top-down-enemy.png", playerZoom: 5.4f);

            var firstHooks = (Vector2[])arena.Anchors.Clone();
            var firstSupplies = ReadCasePositions();
            var firstContents = ReadCaseContents();
            var mainRoad = arena.Street.Roads[0].Points;
            Vector2 firstExit = arena.Exit;
            game.StartRun(swingSeed + 1);
            Check(game.Stop == BloomStopKind.Town && SameLayout(mainRoad, arena.Street.Roads[0].Points)
                && !SameLayout(firstSupplies, ReadCasePositions()),
                "A fresh seed changes case positions while preserving the street layout");
            yield return null;
            game.StartRun(swingSeed);
            Check(SameLayout(firstSupplies, ReadCasePositions()) && SameLayout(firstHooks, arena.Anchors) && firstExit == arena.Exit,
                "The same seed recreates case positions, roof hooks and transport position");
            Check(SameLayout(firstContents, ReadCaseContents()), "Repeating a seed reproduces the chest contents in each location");
            Check(arena.Anchors.Length > 0 && arena.Anchors.Length == arena.Street.Buildings.Length &&
                arena.Street.Walkable(arena.Spawn, BloomPlayer.Radius),
                "The opening town has a walkable spawn and an editor guide for each house");
            Check(game.transform.Find("Bloom World/Town airspace/Grapple points") == null,
                "Crosswind house edges have no visible grapple dots during play");
            CheckChestScarcity(swingSeed);

            yield return CheckAutomaticHammer(swingSeed);
            yield return CheckSwingCombat(swingSeed);
            yield return CheckDashStamina(swingSeed);
            CheckDirectionalDash(swingSeed);
            yield return CheckRoofFlight(swingSeed);
            CheckStreetHooks(swingSeed);
            yield return CheckFreelyAimedRope(swingSeed);
            CheckHookDamage(swingSeed);
            CheckHiddenSpawns(swingSeed);
            yield return CheckDrones(swingSeed);
            yield return CheckZombieDeath(swingSeed);
            CheckStreetMomentum(swingSeed);
            CheckEditorTestTools(swingSeed);
            yield return CheckFuelDrops(swingSeed);
            yield return CheckLevelAirdrop(swingSeed);
            yield return CheckTownWaveScaling(swingSeed);
            yield return CheckThreatEnemyScaling(swingSeed);

            bool navigable = true;
            foreach (BloomStopKind kind in Enum.GetValues(typeof(BloomStopKind)))
            {
                foreach (int seed in new[] { 13137, 45381, 75171 })
                {
                    arena.Generate(seed, kind);
                    if (arena.IsStreetMap)
                        navigable &= arena.CacheSites.Length == 0 &&
                            Array.TrueForAll(arena.SupplySites, point => arena.Street.Walkable(point, BloomPlayer.Radius));
                    else
                        navigable &= IsConnected(arena) && CoversField(arena) && SitesInRooms(arena)
                            && Vector2.Distance(arena.Spawn, arena.Anchors[0]) < BloomPlayer.GrappleRange;
                }
                yield return null;
            }
            Check(navigable, "Each generated layout connects its grapple routes and spreads loot across its areas");

            CheckSideHoldOnly(swingSeed);
            game.StartSideTest(swingSeed);
            Check(player.Position == arena.Spawn && player.Health == player.MaxHealth && combat.Level == 1
                && combat.Fuel == 0 && combat.FuelRequired == BloomRoute.FuelFor(game.Stop),
                "The selected stop starts with the advertised fuel goal and a full suit");
            Vector2 grip = arena.Anchors[0];
            float floor = arena.Floor + BloomPlayer.Radius;
            player.EnterStop(arena.Spawn + Vector2.up * 2.7f, player.Health);
            float lowPoint = player.Position.y;
            for (int i = 0; i < 360; i++)
            {
                StepPlayer(0, grip);
                lowPoint = Mathf.Min(lowPoint, player.Position.y);
            }
            Check(player.Grounded && Mathf.Abs(player.Position.y - floor) < .002f
                && lowPoint >= floor - .001f && player.Velocity.sqrMagnitude < .0001f,
                "Falling lands on solid ground and the investigator stands still");
            float startX = player.Position.x;
            for (int i = 0; i < 60; i++) StepPlayer(1, grip);
            Check(player.Grounded && player.Position.x > startX + 1.8f,
                "Horizontal input walks on the ground without taking off");

            game.StartSideTest(swingSeed);
            game.View.orthographicSize = 100f;
            Vector2 launch = player.Position;
            Vector2 aim = launch + new Vector2(4, 7);
            Step(1, aim, dash: true);
            for (int i = 0; i < 13; i++) Step(1, aim);
            Check(!player.Grounded && player.Position.y > launch.y + .7f && player.DashReady,
                "Space takes off from the ground with the air dash still available");
            Vector2 beforeDash = player.Position;
            Vector2 againstMovement = beforeDash + new Vector2(-6f, 7f);
            Step(1, againstMovement, dash: true);
            bool followedMovement = player.Velocity.x > 0f && Mathf.Abs(player.Velocity.y) < 1f && player.Aim.x < -.2f;
            for (int i = 0; i < 17; i++)
            {
                Step(1, againstMovement);
                if (i == 9) yield return Capture("Bloom-player-dash.png", playerZoom: 2.3f);
            }
            Check(followedMovement && !player.DashReady && player.Position.x > beforeDash.x + .7f,
                "A side-view air dash follows movement even when the cursor points diagonally the other way");
            for (int i = 0; i < 240 && !player.DashReady; i++) Step(0, aim);
            Check(player.DashReady, "The air dash becomes available once its charge refills");

            game.StartSideTest(swingSeed);
            Step(1, grip);
            int openingFlight = CatchRope(grip, Vector2.right, advanceRun: true);
            Check(openingFlight > 1, "An aimed throw travels before latching onto the opening node");
            float fastest = 0f;
            for (int i = 0; i < 88 && player.Attached; i++)
            {
                Step(1, grip, rope: true);
                fastest = Mathf.Max(fastest, player.Velocity.magnitude);
                if (i == 59)
                {
                    yield return Capture("Bloom-swing.png");
                    yield return Capture("Bloom-player-swing.png", playerZoom: 3.7f);
                    CheckRopeAttachment();
                }
            }
            Vector2 releaseVelocity = player.Velocity;
            bool wasAttached = player.Attached;
            Step(1, grip);
            Check(wasAttached && !player.Attached && fastest > 8f
                && Vector2.Dot(releaseVelocity, player.Velocity) > releaseVelocity.sqrMagnitude * .83f,
                "Forward pumping builds speed and releasing preserves momentum");
            Check(RopeHookPresented(null), "Releasing a side-view grapple hides the hook and rope");
            Vector2 secondGrip = grip;
            float nearest = BloomPlayer.GrappleRange;
            foreach (var candidate in arena.Anchors)
            {
                float distance = Vector2.Distance(candidate, player.Position);
                if (distance < .65f || distance >= nearest || candidate == grip || !arena.ClearPath(player.Position, candidate)) continue;
                secondGrip = candidate;
                nearest = distance;
            }
            Check(secondGrip != grip && CatchRope(secondGrip, Vector2.right, advanceRun: true) > 0,
                "A fresh aimed throw can chain onto another node in flight");

            game.Pause();
            Vector2 pausePosition = player.Position;
            float pauseTime = game.Elapsed;
            Step(1, secondGrip);
            Check(game.State == BloomGame.Phase.Paused && player.Position == pausePosition && game.Elapsed == pauseTime,
                "Pause freezes the aerial simulation");
            yield return Capture("Bloom-town-overview.png");
            game.Resume();

            arena.Generate(37185, BloomStopKind.Reservoir);
            var wall = arena.Dividers[0];
            var blocked = new Vector2(wall.X - .65f, wall.GapLow - .8f);
            int hitPoints = player.Health;
            player.EnterStop(blocked, hitPoints);
            StepPlayer(1, blocked + Vector2.right * 7f, dash: true);
            for (int i = 0; i < 5; i++) StepPlayer(1, blocked + Vector2.right * 7f);
            Check(player.Position.x < wall.X - BloomPlayer.Radius && player.Velocity.x < 0f
                && player.Health == hitPoints, "A solid partition deflects the dash without damaging the suit");
            var opening = new Vector2(wall.X - 1.1f, (wall.GapLow + wall.GapHigh) * .5f);
            player.EnterStop(opening, hitPoints);
            StepPlayer(1, opening + Vector2.right * 6f, dash: true);
            for (int i = 0; i < 18; i++) StepPlayer(1, opening + Vector2.right * 6f);
            Check(player.Position.x > wall.X + .8f && arena.AreaAt(player.Position.x) == 1,
                "Dashing through a generated opening reaches the next area at a later stop");

            game.StartRun(37185);
            Check(game.Fuel.Count == 0 && combat.Fuel == 0, "A different seed also starts with no fuel on the ground");
            const BloomItem firstPart = BloomItem.Reel;
            game.Gear.BuildTestCases(firstPart);
            var loot = game.Gear.PositionAt(0);
            Vector2 observation = ChestObservationPoint(loot);
            Vector2 chestAim = observation + (observation - loot).normalized;
            player.EnterStop(observation, hitPoints, arena.Floor, streetMap: true);
            for (int i = 0; i < 52; i++) Step(0, chestAim);
            Check(game.Gear.NearbyAction == "OPEN CASE" && game.Gear.EquipmentCount == 0,
                "A sealed equipment case can be reached in town");
            game.UpdateCamera(0f);
            Transform caseRoot = EquipmentCaseAt(loot);
            var closedCase = caseRoot?.Find("Closed Case")?.GetComponent<SpriteRenderer>();
            var openCase = caseRoot?.Find("Open Case")?.GetComponent<SpriteRenderer>();
            Check(closedCase != null && openCase != null && closedCase.sprite != null && openCase.sprite != null &&
                closedCase.sprite != openCase.sprite && IsEquipmentCaseSprite(closedCase) && IsEquipmentCaseSprite(openCase) &&
                closedCase.sprite.texture.filterMode == FilterMode.Point && openCase.sprite.texture.filterMode == FilterMode.Point &&
                SpriteIsVisible(closedCase) && !SpriteIsVisible(openCase) && !VisibleItemSprite(firstPart),
                "The authored chest renders its closed pixel sprite and hides the open sprite and reward");
            if (closedCase != null && openCase != null)
            {
                Rect closedArt = VisibleSpriteBounds(closedCase);
                Rect openArt = VisibleSpriteBounds(openCase);
                Check(closedArt.width > 1.45f && Mathf.Abs(closedArt.width - openArt.width) < .02f &&
                    Mathf.Abs(closedArt.yMin - openArt.yMin) < .02f,
                    "The larger chest keeps the same visible width and baseline when it opens");
                Check(closedCase.sharedMaterial?.shader?.name == "Bloom/Chest Outline" &&
                    openCase.sharedMaterial?.shader?.name == "Bloom/Chest Outline",
                    "The point-filtered outlines render on both authored chest states");
                Check(closedCase.sharedMaterial == openCase.sharedMaterial &&
                    closedCase.sharedMaterial.shader.name == "Bloom/Chest Outline",
                    "Both chest states share the native-pixel outline material");
            }
            yield return Capture("Bloom-case-closed.png", playerZoom: 2.35f);
            Step(0, chestAim, interact: true);
            game.UpdateCamera(0f);
            var revealedGear = caseRoot?.Find(BloomGear.Name(firstPart))?.GetComponent<SpriteRenderer>();
            float popStartY = revealedGear != null ? revealedGear.transform.position.y : 0f;
            Check(SpriteIsVisible(revealedGear) && openCase != null &&
                VisibleSpriteBounds(revealedGear).yMin < VisibleSpriteBounds(openCase).yMax,
                "The item starts its pop inside the open chest");
            for (int i = 0; i < 12; i++) Step(0, chestAim);
            game.UpdateCamera(0f);
            Check(SpriteIsVisible(revealedGear) && revealedGear.transform.position.y > popStartY + .15f,
                "The item visibly rises during the chest pop animation");
            yield return Capture("Bloom-case-loot-pop.png", playerZoom: 2.35f);
            for (int i = 0; i < 32; i++) Step(0, chestAim);
            game.UpdateCamera(0f);
            Check(game.Gear.OpenedCount == 1 && game.Gear.UsedCount == 0 && game.Gear.EquipmentCount == 0
                && game.Gear.NearbyAction != "OPEN CASE", "One interaction opens the case and reveals the equipment");
            CheckItemSprites(firstPart);
            Check(SpriteIsVisible(openCase) && !SpriteIsVisible(closedCase),
                "Opening the authored chest swaps the closed sprite for the matching open sprite");
            Check(revealedGear != null && openCase != null &&
                VisibleSpriteBounds(revealedGear).yMin > VisibleSpriteBounds(openCase).yMax + .04f,
                "The loot clears the visible edge of the open chest");
            CheckMeshArt("Town equipment uses sprites while fuel and other placeholders retain their meshes");
            yield return Capture("Bloom-case-open.png", playerZoom: 2.35f);
            Vector2 restPosition = revealedGear != null ? (Vector2)revealedGear.transform.position : Vector2.zero;
            Step(0, chestAim, interact: true);
            Check(game.Gear.EquipmentCount == 1 && game.Gear.UsedCount == 1 &&
                (game.Gear.SwingBonus > 0 || game.Gear.MeleeRateMultiplier > 1 || game.Gear.DashMultiplier < 1),
                "A second interaction packs the item and applies its effect");
            game.UpdateCamera(0f);
            Check(SpriteIsVisible(revealedGear), "The newly packed item remains visible as pickup flight begins");
            for (int i = 0; i < 12; i++) Step(0, chestAim);
            game.UpdateCamera(0f);
            Check(SpriteIsVisible(revealedGear) &&
                Vector2.Distance(revealedGear.transform.position, player.Position) < Vector2.Distance(restPosition, player.Position) - .15f,
                "The collected item visibly flies toward the player");
            yield return Capture("Bloom-case-pickup.png", playerZoom: 2.35f);
            for (int i = 0; i < 25; i++) Step(0, chestAim);
            game.UpdateCamera(0f);
            Check(!VisibleItemSprite(firstPart) && SpriteIsVisible(openCase) && !SpriteIsVisible(closedCase),
                "Pickup flight finishes with the item hidden and the empty chest open");
            player.EnterStop(arena.Exit, player.Health, arena.Floor, streetMap: true);
            Step(0, arena.Exit, interact: true);
            Check(game.State == BloomGame.Phase.Playing && !combat.StopCleared, "The transport stays locked while fuel is missing");
            yield return CheckInventory(firstPart);

            int previousTripSeed = game.RunSeed;
            for (int i = 0; i < 7 && game.State == BloomGame.Phase.Playing; i++)
            {
                player.Hurt(1, player.Position + Vector2.right);
                for (int j = 0; j < 125 && game.State == BloomGame.Phase.Playing; j++)
                    Step(0, player.Position + Vector2.up);
            }
            Check(game.State == BloomGame.Phase.Lost, "A depleted suit triggers the loss screen");
            game.StartRun();
            Check(game.State == BloomGame.Phase.Playing && game.Stop == BloomStopKind.Town
                && player.Health == 3 && player.Health == player.MaxHealth && player.HealthFraction == 1f &&
                combat.Kills == 0 && game.Gear.EquipmentCount == 0
                && game.Gear.OpenedCount == 0 && game.RunSeed != previousTripSeed && game.Fuel.Count == 0,
                "Retry returns to Crosswind with a fresh seed and clears fuel, enemies and equipment");
            Check(game.Gear.BackpackWidth == 3 && game.Gear.BackpackHeight == 3 && game.Gear.BackpackCellCount == 9 &&
                game.Gear.PatchedBackpackCells == 0 && game.Gear.Pouches == 0 && game.Gear.RepairKits == 0 &&
                game.Gear.OwnedRank(BloomItem.Reel) == 0 &&
                game.Gear.OwnedRank(BloomItem.Coil) == 0 && game.Gear.OwnedRank(BloomItem.Capacitor) == 0,
                "Retry resets the backpack and clears installed patches, packed parts, stashed parts and repair kits");

            yield return CheckShotgun(swingSeed);
            yield return CheckAutomaticShotgun(swingSeed);
            yield return CheckOtherRangedWeapons(swingSeed);
            CheckWeaponSwapKeepsGear(swingSeed);
            yield return CheckHeavyHammer(swingSeed);
            yield return CheckScavengedMeleeWeapons(swingSeed);

            yield return CheckMapTools(swingSeed);
            yield return CheckUtilityToolbar(swingSeed);
            yield return CheckOwnedStash(swingSeed);
            yield return CheckPatchVariety(swingSeed);
            yield return CheckHeartCores(swingSeed);
            yield return CheckStaminaCores(swingSeed);

            Debug.Log(failures == 0 ? "BLOOM_PLAYTEST_OK" : $"BLOOM_PLAYTEST_FAILED ({failures} checks)");
            AudioListener.pause = false;
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit(failures == 0 ? 0 : 1);
#endif
        }

        private IEnumerator CheckAutomaticHammer(int seed)
        {
            game.StartRun(seed);
            var player = game.Player;
            var combat = game.Combat;
            Vector2 start = player.Position;
            const float targetDistance = 2.2f;
            bool openLane = FindEmptyShot(start, targetDistance, out Vector2 direction);
            Check(openLane, "Crosswind provides an unobstructed test lane for the hammer");
            if (!openLane) yield break;

            Vector2 target = start + direction * targetDistance;
            Vector2 aimAway = start - direction * targetDistance;
            bool swungWithoutTarget = false;
            for (int i = 0; i < 40; i++)
            {
                StepStreet(Vector2.zero, aimAway);
                swungWithoutTarget |= combat.PlayerSwung;
            }
            Check(combat.EnemyCount == 0 && combat.MeleeReady && !swungWithoutTarget,
                "The automatic hammer stays idle while no enemy is present");

            combat.AddTestRiser(target);
            int startingHealth = combat.TestEnemyHealth(0);
            StepStreet(Vector2.zero, aimAway);
            bool firstHit = combat.PlayerSwung && combat.PlayerMeleeHit;
            Check(firstHit && startingHealth == 3 && combat.Kills == 0 && combat.EnemyCount == 1 &&
                combat.TestEnemyHealth(0) == 2 &&
                Vector2.Dot(combat.MeleeDirection, direction) > .99f && Vector2.Dot(player.Aim, direction) < -.99f,
                "The starter hammer automatically aims and takes one health from a fresh zombie while the pilot aims away");
            yield return Capture("Bloom-melee.png");

            int hits = firstHit ? 1 : 0;
            bool survivedSecond = false;
            for (int i = 0; i < 120 && combat.EnemyCount == 1; i++)
            {
                StepStreet(Vector2.zero, aimAway);
                if (!combat.PlayerSwung || !combat.PlayerMeleeHit) continue;
                hits++;
                if (hits == 2)
                    survivedSecond = combat.EnemyCount == 1 && combat.TestEnemyHealth(0) == 1 && combat.Experience == 0;
            }
            Check(survivedSecond && hits == 3 && combat.EnemyCount == 0 && combat.Kills == 1 && combat.Experience == 1,
                "A fresh normal zombie survives two starter hammer strikes and dies on the third");

            game.StartRun(seed);
            combat.AddTestRiser(target);
            int health = combat.TestEnemyHealth(0);
            StepStreet(Vector2.zero, aimAway, melee: true);
            Check(combat.PlayerSwung && !combat.PlayerMeleeHit && combat.EnemyCount == 1 &&
                combat.TestEnemyHealth(0) == health && Vector2.Dot(combat.MeleeDirection, direction) < -.99f,
                "A manual hammer press keeps the player's aim instead of selecting an automatic target");
        }

        private IEnumerator CheckHeavyHammer(int seed)
        {
            if (!game.HeavyUnlocked) yield break;

            game.ShowTitle();
            game.SwitchLoadout();
            game.StartRun(seed);
            var player = game.Player;
            var combat = game.Combat;
            bool openLane = FindEmptyShot(player.Position, 2f, out Vector2 direction);
            Vector2 aim = player.Position + direction * 2f;
            if (openLane) combat.AddTestRiser(aim, elite: true);
            int healthBefore = openLane ? combat.TestEnemyHealth(0) : 0;
            StepStreet(Vector2.zero, aim, melee: true);
            Check(openLane && combat.PlayerMeleeHit && combat.EnemyCount == 1 && combat.TestEnemyHealth(0) == healthBefore - 2,
                "The unlocked Heavy Strike deals two damage per direct hit");
            game.UpdateCamera(0f);
            var hammer = VisibleWeapon(BloomItem.Hammer);
            Quaternion windup = hammer != null ? hammer.transform.localRotation : Quaternion.identity;
            for (int i = 0; i < 20; i++) StepStreet(Vector2.zero, aim);
            game.UpdateCamera(0f);
            Check(game.UseHeavy && combat.MeleeActive && hammer != null &&
                Quaternion.Angle(windup, hammer.transform.localRotation) > 90f && MeleeArcVisible(),
                "Heavy Strike follows through in a visibly wider swing with a rendered arc");
            yield return Capture("Bloom-hammer-heavy-strike.png", playerZoom: 3.7f);

            for (int i = 0; i < 8; i++) StepStreet(Vector2.zero, aim);
            game.UpdateCamera(0f);
            Check(combat.MeleeActive && MeleeArcVisible(), "Heavy Strike remains visible after Quick Strike would settle");
            for (int i = 0; i < 12; i++) StepStreet(Vector2.zero, aim);
            game.UpdateCamera(0f);
            Check(!combat.MeleeActive && !MeleeArcVisible() && hammer != null &&
                Vector2.Dot(hammer.transform.right, player.Aim) > .99f,
                "Heavy Strike ends with the hammer back in its idle pose and its arc hidden");

            game.ShowTitle();
            game.SwitchLoadout();
        }

        private IEnumerator CheckOtherRangedWeapons(int seed)
        {
            game.StartRun(seed);
            var arena = game.Arena;
            var combat = game.Combat;
            var player = game.Player;
            var gear = game.Gear;
            game.View.orthographicSize = 100f;
            gear.BuildTestCases(BloomItem.Pistol, BloomItem.Carbine);
            OpenGearCase(0);
            OpenGearCase(1);
            Check(gear.IsStashed(BloomItem.Pistol) && gear.IsStashed(BloomItem.Carbine) && gear.HasHammer,
                "Collected ranged weapons stay in the stash until packed");

            game.OpenInventory();
            bool packedPistol = game.BeginPacking(BloomItem.Pistol) && game.DropInventoryAt(Vector2Int.zero);
            bool refusedCarbine = game.BeginPacking(BloomItem.Carbine) && !game.DropInventoryAt(Vector2Int.right);
            game.CloseInventory();
            Check(packedPistol && refusedCarbine && gear.HandCost(BloomItem.Pistol) == 1 &&
                gear.MainHand == BloomItem.Hammer && gear.OffHand == BloomItem.Pistol && gear.IsStashed(BloomItem.Carbine),
                "A one-handed Pistol shares the hands with the Hammer and leaves a Carbine in the stash");
            if (!packedPistol) yield break;

            const float longRange = 8.65f;
            Vector2 start = arena.Spawn;
            bool lane = FindEmptyShot(start, longRange, out Vector2 direction, clearance: .45f);
            if (!lane)
            {
                foreach (Vector2 site in arena.SupplySites)
                {
                    if (!FindEmptyShot(site, longRange, out direction, clearance: .45f)) continue;
                    start = site;
                    lane = true;
                    break;
                }
            }
            Check(lane, "Crosswind has an unobstructed lane for comparing ranged weapons");
            if (!lane) yield break;

            Vector2 farTarget = start + direction * longRange;
            Vector2 pistolTarget = start + direction * 5f;
            Vector2 aimAway = start - direction * 3f;
            player.EnterStop(start, player.MaxHealth, arena.Floor, streetMap: true);
            combat.AddTestRiser(farTarget, elite: true);
            StepStreet(Vector2.zero, aimAway);
            Check(combat.RangedReady && combat.RangedCapacity == 6 && combat.RangedAmmo == 6 && !combat.RangedActive,
                "The Pistol has six rounds and holds fire beyond its range");
            combat.DefeatTestEnemy(0);

            combat.AddTestRiser(pistolTarget, elite: true);
            int health = combat.TestEnemyHealth(0);
            StepStreet(Vector2.zero, aimAway);
            game.UpdateCamera(0f);
            Check(combat.RangedActive && combat.RangedAmmo == 5 && combat.EnemyCount == 1 &&
                combat.TestEnemyHealth(0) == health - 3 && !combat.PlayerSwung &&
                VisibleWeapon(BloomItem.Pistol) != null && VisibleWeapon(BloomItem.Hammer) != null,
                "The visibly equipped Pistol automatically lands a three-damage shot beyond hammer reach");
            yield return Capture("Bloom-pistol-fire.png", playerZoom: 4.5f);
            if (combat.EnemyCount == 1) combat.DefeatTestEnemy(0);

            bool spentMagazine = true;
            for (int expectedAmmo = 4; expectedAmmo >= 0; expectedAmmo--)
            {
                for (int tick = 0; tick < 120 && !combat.RangedReady; tick++) StepStreet(Vector2.zero, pistolTarget);
                StepStreet(Vector2.zero, pistolTarget, shotgun: true, rangedHeld: true);
                spentMagazine &= combat.RangedAmmo == expectedAmmo && combat.RangedActive;
                if (expectedAmmo == 4)
                {
                    for (int tick = 0; tick < 75; tick++) StepStreet(Vector2.zero, pistolTarget, rangedHeld: true);
                    Check(combat.RangedReady && combat.RangedAmmo == 4,
                        "Holding the manual trigger on the Pistol fires only one round per press");
                }
            }
            Check(spentMagazine && combat.RangedAmmo == 0 && combat.RangedReloading,
                "Manual ranged input fires the remaining Pistol rounds and starts an automatic reload");
            float reloadStart = combat.RangedReloadProgress;
            for (int i = 0; i < 12; i++) StepStreet(Vector2.zero, pistolTarget);
            bool reloadAdvanced = combat.RangedReloadProgress > reloadStart;
            for (int i = 0; i < 360 && combat.RangedReloading; i++) StepStreet(Vector2.zero, pistolTarget);
            Check(reloadAdvanced && combat.RangedReady && combat.RangedAmmo == 6 && !combat.RangedReloading,
                "The Pistol reload progresses and refills all six rounds without another press");

            StepStreet(Vector2.zero, pistolTarget, shotgun: true);
            game.OpenInventory();
            bool liftedAk = game.BeginPacking(BloomItem.Carbine);
            Check(liftedAk && game.InventoryPlacementValid &&
                gear.WillSwapWeapon(BloomItem.Carbine, game.InventoryCell, game.InventoryRotation),
                "Lifting the AK from the stash previews a valid automatic swap");
            yield return Capture("Bloom-weapon-swap-preview.png");
            bool replaced = liftedAk && game.DropInventoryAt(Vector2Int.zero);
            game.CloseInventory();
            Check(replaced && gear.HandCost(BloomItem.Carbine) == 2 && gear.Footprint(BloomItem.Carbine, 0).Count == 3 &&
                gear.MainHand == BloomItem.Carbine && gear.OffHand == BloomItem.Carbine && gear.IsStashed(BloomItem.Pistol) &&
                !gear.HasHammer, "Dropping the two-handed AK on the Pistol automatically stashes it and frees both hands");
            if (!replaced) yield break;

            player.EnterStop(start, player.MaxHealth, arena.Floor, streetMap: true);
            combat.AddTestRiser(farTarget, elite: true);
            health = combat.TestEnemyHealth(0);
            StepStreet(Vector2.zero, aimAway);
            game.UpdateCamera(0f);
            Check(combat.RangedActive && combat.RangedCapacity == 8 && combat.RangedAmmo == 7 &&
                combat.EnemyCount == 1 && combat.TestEnemyHealth(0) == health - 3 &&
                VisibleWeapon(BloomItem.Carbine) != null && VisibleWeapon(BloomItem.Hammer) == null,
                "The visibly equipped AK hits an exposed target outside Pistol range and consumes one of eight rounds");
            var flash = game.transform.Find("Bloom World/Player/Carbine Muzzle Flash")?.GetComponent<SpriteRenderer>();
            var shotgunFlash = game.transform.Find("Bloom World/Player/Shotgun Muzzle Flash")?.GetComponent<SpriteRenderer>();
            Sprite firstFlash = flash != null ? flash.sprite : null;
            Check(flash != null && flash.enabled && firstFlash == game.Theme.CarbineMuzzleFrames[0] &&
                shotgunFlash != null && !shotgunFlash.enabled && player.RangedMuzzlePosition is Vector2 muzzle &&
                Vector2.Distance(flash.transform.position, muzzle) < .02f,
                "The AK uses its own muzzle animation anchored to the visible barrel");
            yield return Capture("Bloom-carbine-fire.png", playerZoom: 4.5f);
            if (combat.EnemyCount == 1) combat.DefeatTestEnemy(0);
            combat.SuppressAutomaticAttacksForTest = true;
            for (int i = 0; i < 4; i++) StepStreet(Vector2.zero, farTarget);
            game.UpdateCamera(0f);
            Check(flash != null && flash.enabled && flash.sprite != firstFlash,
                "The AK muzzle animation advances between automatic shots");

            int ammoAtHold = combat.RangedAmmo;
            for (int i = 0; i < 80; i++) StepStreet(Vector2.zero, farTarget, rangedHeld: true);
            int ammoAfterHold = combat.RangedAmmo;
            for (int i = 0; i < 42; i++) StepStreet(Vector2.zero, farTarget);
            Check(ammoAtHold - ammoAfterHold >= 3 && ammoAfterHold > 0 && combat.RangedAmmo == ammoAfterHold,
                "Holding fire repeats AK shots at its own cadence and releasing the trigger stops manual fire");

            bool reloading = false, resumedFire = false;
            for (int tick = 0; tick < 390 && !resumedFire; tick++)
            {
                StepStreet(Vector2.zero, farTarget, rangedHeld: true);
                reloading |= combat.RangedReloading;
                resumedFire = reloading && !combat.RangedReloading && combat.RangedAmmo == 7 && combat.RangedActive;
            }
            Check(resumedFire, "Holding the AK trigger through an empty magazine reloads and resumes fire");
            int resumedAmmo = combat.RangedAmmo;
            for (int i = 0; i < 56; i++) StepStreet(Vector2.zero, farTarget, attackHeld: true);
            Check(combat.RangedAmmo <= resumedAmmo - 2, "Holding primary attack also repeats fire with the AK equipped");
            combat.SuppressAutomaticAttacksForTest = false;

            game.OpenInventory();
            bool repackedPistol = game.BeginPacking(BloomItem.Pistol) && game.DropInventoryAt(Vector2Int.zero);
            game.CloseInventory();
            Check(repackedPistol && gear.IsStashed(BloomItem.Carbine) && combat.RangedAmmo == 5 &&
                combat.RangedCapacity == 6 && gear.HasHammer,
                "Swapping back restores the Pistol with its own spent round and the Hammer alongside it");
        }

        private void CheckWeaponSwapKeepsGear(int seed)
        {
            game.StartRun(seed);
            var gear = game.Gear;
            gear.BuildTestCases(BloomItem.Reel, BloomItem.Crowbar, BloomItem.Pistol, BloomItem.FireAxe);
            for (int i = 0; i < gear.Count; i++) OpenGearCase(i);
            game.OpenInventory();
            if (game.BeginPacking(BloomItem.Crowbar))
            {
                for (int turn = 0; turn < 4 && game.InventoryRotation != 0; turn++) game.RotateInventoryPlacement();
                game.DropInventoryAt(new Vector2Int(0, 2));
            }
            if (game.BeginPacking(BloomItem.Pistol))
                game.DropInventoryAt(new Vector2Int(2, 0));
            bool compatible = gear.EquippedMelee == BloomItem.Crowbar && gear.EquippedRanged == BloomItem.Pistol;
            bool lifted = game.BeginPacking(BloomItem.FireAxe);
            Vector2Int fit = game.InventoryCell;
            bool blocked = lifted && !game.DropInventoryAt(Vector2Int.zero) && gear.EquipmentCount == 3 &&
                gear.EquippedMelee == BloomItem.Crowbar && gear.EquippedRanged == BloomItem.Pistol;
            bool swapped = blocked && game.DropInventoryAt(fit);
            Check(compatible && swapped && gear.IsEquipped(BloomItem.Reel) && gear.EquippedMelee == BloomItem.FireAxe &&
                gear.IsStashed(BloomItem.Crowbar) && gear.IsStashed(BloomItem.Pistol),
                "Compatible weapons share the loadout and a valid two-handed swap stows both without moving a passive module");
            game.CloseInventory();
        }

        private IEnumerator CheckScavengedMeleeWeapons(int seed)
        {
            game.StartRun(seed);
            var arena = game.Arena;
            var combat = game.Combat;
            var gear = game.Gear;
            var player = game.Player;
            game.View.orthographicSize = 100f;
            gear.BuildTestCases(BloomItem.Crowbar, BloomItem.FireAxe, BloomItem.FireAxe, BloomItem.Shotgun);
            for (int i = 0; i < gear.Count; i++) OpenGearCase(i);
            Check(gear.OwnedRank(BloomItem.Crowbar) == 1 && gear.OwnedRank(BloomItem.FireAxe) == 2 &&
                gear.EquipmentCount == 0 && gear.MainHand == BloomItem.Hammer && gear.OffHand == null &&
                combat.Fuel == 0 && game.Fuel.Count == 0,
                "Chest loot stashes the Crowbar and Fire Axe and duplicate loot upgrades the axe without producing fuel");

            game.OpenInventory();
            bool packedCrowbar = game.BeginPacking(BloomItem.Crowbar) && game.DropInventoryAt(Vector2Int.zero);
            Check(packedCrowbar && gear.EquippedMelee == BloomItem.Crowbar && gear.HandCost(BloomItem.Crowbar) == 1 &&
                gear.MainHand == BloomItem.Crowbar && gear.OffHand == null && !gear.HasHammer,
                "Packing the one-handed Crowbar equips it in place of the Hammer");
            var spareRow = new Vector2Int(1, 1);
            var outside = new Vector2Int(2, 2);
            bool liftedAxe = game.BeginPacking(BloomItem.FireAxe);
            bool refusedAxe = liftedAxe && !game.DropInventoryAt(outside) && game.HeldInventoryItem == BloomItem.FireAxe;
            game.CancelPacking();
            bool liftedShotgun = game.BeginPacking(BloomItem.Shotgun);
            bool refusedShotgun = liftedShotgun && !game.DropInventoryAt(outside) && game.HeldInventoryItem == BloomItem.Shotgun;
            game.CloseInventory();
            Check(refusedAxe && refusedShotgun && gear.EquipmentCount == 1 && gear.OwnedRank(BloomItem.FireAxe) == 2 &&
                gear.OwnedRank(BloomItem.Shotgun) == 1,
                "An out-of-grid drop rejects a weapon swap and leaves the existing loadout intact");

            bool hasLane = FindMeleeComparisonLane(out Vector2 start, out Vector2 ahead, out Vector2 flank);
            Check(hasLane, "Crosswind has space to compare narrow and wide melee attacks");
            if (!hasLane || !packedCrowbar) yield break;

            player.EnterStop(start, player.MaxHealth, arena.Floor, streetMap: true);
            combat.AddTestRiser(start + ahead * 2.2f, elite: true);
            combat.AddTestRiser(start + flank * 2.2f, elite: true);
            int eliteHealth = combat.TestEnemyHealth(0);
            combat.SuppressAutomaticAttacksForTest = true;
            StepStreet(Vector2.zero, start + ahead, melee: true);
            game.UpdateCamera(0f);
            var crowbar = VisibleWeapon(BloomItem.Crowbar);
            Quaternion crowbarStart = crowbar != null ? crowbar.transform.localRotation : Quaternion.identity;
            Check(VisibleWeaponGrips() == 1, "The one-handed crowbar shows one grip during its attack");
            Check(combat.PlayerMeleeHit && combat.TestEnemyHealth(0) == eliteHealth - 3 &&
                combat.TestEnemyHealth(1) == eliteHealth,
                "The Crowbar deals three damage to the forward enemy and misses outside its narrow sweep");
            int crowbarRecovery = 0;
            while (!combat.MeleeReady && crowbarRecovery < 120)
            {
                StepStreet(Vector2.zero, start + ahead);
                crowbarRecovery++;
                if (crowbarRecovery != 11) continue;
                game.UpdateCamera(0f);
                Check(crowbar != null && VisibleWeapon(BloomItem.Hammer) == null && MeleeArcVisible() &&
                    Quaternion.Angle(crowbarStart, crowbar.transform.localRotation) > 15f,
                    "The visible Crowbar follows through with its own sweeping animation");
                yield return Capture("Bloom-crowbar-swing.png", playerZoom: 4.2f);
            }

            combat.DefeatTestEnemy(1);
            combat.DefeatTestEnemy(0);
            game.OpenInventory();
            bool packedAxe = game.BeginPacking(BloomItem.FireAxe) && game.DropInventoryAt(spareRow);
            game.CloseInventory();
            Check(gear.IsStashed(BloomItem.Crowbar) && packedAxe && gear.EquippedMelee == BloomItem.FireAxe &&
                gear.HandCost(BloomItem.FireAxe) == 2 && gear.MainHand == BloomItem.FireAxe && gear.OffHand == BloomItem.FireAxe,
                "Packing the Fire Axe automatically stashes the Crowbar and equips both hands");
            if (!packedAxe)
            {
                combat.SuppressAutomaticAttacksForTest = false;
                yield break;
            }

            player.EnterStop(start, player.MaxHealth, arena.Floor, streetMap: true);
            combat.AddTestRiser(start + ahead * 2.2f, elite: true);
            combat.AddTestRiser(start + flank * 2.2f, elite: true);
            int killsBeforeAxe = combat.Kills;
            StepStreet(Vector2.zero, start + ahead, melee: true);
            game.UpdateCamera(0f);
            var axe = VisibleWeapon(BloomItem.FireAxe);
            Quaternion axeStart = axe != null ? axe.transform.localRotation : Quaternion.identity;
            Check(VisibleWeaponGrips() == 2, "The two-handed axe shows both grips during its attack");
            Check(combat.PlayerMeleeHit && combat.EnemyCount == 0 && combat.Kills == killsBeforeAxe + 2,
                "The upgraded Fire Axe's broad swing takes down both fresh elites in reach");
            int axeRecovery = 0;
            while (!combat.MeleeReady && axeRecovery < 120)
            {
                StepStreet(Vector2.zero, start + ahead);
                axeRecovery++;
                if (axeRecovery != 26) continue;
                game.UpdateCamera(0f);
                Check(axe != null && VisibleWeapon(BloomItem.Crowbar) == null && MeleeArcVisible() &&
                    Quaternion.Angle(axeStart, axe.transform.localRotation) > 30f,
                    "The visible Fire Axe follows through with its own broad sweeping animation");
                yield return Capture("Bloom-fire-axe-swing.png", playerZoom: 4.2f);
            }
            Check(crowbarRecovery is >= 29 and <= 35 && axeRecovery is >= 81 and <= 87,
                "The Crowbar recovers sooner than the heavier Fire Axe");
            combat.SuppressAutomaticAttacksForTest = false;
        }

        private bool FindMeleeComparisonLane(out Vector2 start, out Vector2 ahead, out Vector2 flank)
        {
            var arena = game.Arena;
            var starts = new List<Vector2> { arena.Spawn };
            starts.AddRange(arena.SupplySites);
            foreach (Vector2 candidate in starts)
            {
                for (int ray = 0; ray < 24; ray++)
                {
                    float angle = ray * Mathf.PI / 12f;
                    var direction = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
                    var side = new Vector2(Mathf.Cos(angle + 70f * Mathf.Deg2Rad), Mathf.Sin(angle + 70f * Mathf.Deg2Rad));
                    Vector2 frontEnemy = candidate + direction * 2.2f;
                    Vector2 flankEnemy = candidate + side * 2.2f;
                    if (!arena.Street.Walkable(frontEnemy, .64f) || !arena.Street.Walkable(flankEnemy, .64f) ||
                        !arena.ClearPath(candidate, frontEnemy) || !arena.ClearPath(candidate, flankEnemy))
                        continue;
                    start = candidate;
                    ahead = direction;
                    flank = side;
                    return true;
                }
            }
            start = ahead = flank = default;
            return false;
        }

        private IEnumerator CheckLevelAirdrop(int seed)
        {
            game.StartRun(seed);
            game.View.orthographicSize = 100f;
            var arena = game.Arena;
            var player = game.Player;
            var combat = game.Combat;
            var gear = game.Gear;
            Vector2 origin = player.Position;
            int authoredCases = gear.Count;
            player.EnterStop(origin, 1, arena.Floor, streetMap: true);

            Check(combat.ExperienceToNext == 18, "A fresh run requires eighteen enemy XP for level two");
            DefeatRisersForExperience(17);
            Check(combat.Level == 1 && combat.Experience == 17 && gear.AirdropCount == 0 &&
                !gear.LatestAirdropPosition.HasValue && !gear.LatestAirdropLanded && player.Health == 1,
                "Enemy XP below the level threshold calls no airdrop");
            DefeatRisersForExperience(1);
            Vector2? landing = gear.LatestAirdropPosition;
            Check(combat.Level == 2 && combat.ExperienceToNext == 29 && gear.AirdropCount == 1 && landing.HasValue &&
                !gear.LatestAirdropLanded && gear.Count == authoredCases && player.Health == 2 && player.MaxHealth == 3,
                "Earned level two restores one heart and calls one crate without replacing any authored cases");
            if (landing is not Vector2 site) yield break;

            Vector2 waypoint = arena.Street.NextWaypoint(origin, site, BloomPlayer.Radius);
            Check(arena.Street.Walkable(site, BloomPlayer.Radius) && Vector2.Distance(origin, site) <= 12f &&
                (arena.ClearPath(origin, site) || (waypoint - origin).sqrMagnitude > .04f),
                "The supply crate targets walkable street within reach of the level-up position");

            player.EnterStop(site, player.MaxHealth, arena.Floor, streetMap: true);
            StepStreet(Vector2.zero, site, interact: true);
            Check(gear.NearbyAction != "OPEN AIRDROP" && gear.AirdropCount == 1 && !gear.LatestAirdropLanded,
                "An interact press at the marked spot cannot open a descending crate");
            for (int i = 0; i < 46; i++) StepStreet(Vector2.zero, site);
            game.UpdateCamera(0f);
            var crate = AirdropSprite("Airdrop Crate");
            var canopy = AirdropSprite("Airdrop Parachute");
            Vector3 fallingPose = crate != null ? crate.transform.localPosition : Vector3.zero;
            Check(crate != null && canopy != null && !gear.LatestAirdropLanded,
                "The falling crate and animated canopy render before landing");
            if (crate != null && canopy != null)
            {
                Rect crateArt = VisibleSpriteBounds(crate);
                Rect canopyArt = VisibleSpriteBounds(canopy);
                Check(canopyArt.width > crateArt.width * 1.2f && canopyArt.width < crateArt.width * 3.5f &&
                    canopyArt.yMax > crateArt.yMax && canopyArt.yMin < crateArt.yMax + 1.1f,
                    "The unified parachute art covers a proportionate width and hangs above its crate");
            }
            yield return Capture("Bloom-airdrop-descending.png", playerZoom: 5.2f);

            float beforePause = game.Elapsed;
            game.Pause();
            for (int i = 0; i < 270; i++) game.StepRun(Tick);
            game.UpdateCamera(0f);
            Check(game.State == BloomGame.Phase.Paused && game.Elapsed == beforePause &&
                !gear.LatestAirdropLanded && crate != null && crate.transform.localPosition == fallingPose,
                "Pausing freezes both airdrop descent and the crate's visual pose");
            game.Resume();

            for (int i = 0; i < 240 && !gear.LatestAirdropLanded; i++) StepStreet(Vector2.zero, site);
            game.UpdateCamera(0f);
            Check(gear.LatestAirdropLanded && gear.AirdropCount == 1 && gear.NearbyAction == "OPEN AIRDROP" &&
                crate != null && crate.transform.localPosition.y < fallingPose.y,
                "After resuming the descending crate lands and becomes available to open");
            yield return Capture("Bloom-airdrop-landed.png", playerZoom: 4.4f);

            int openedBefore = gear.OpenedCount;
            int usedBefore = gear.UsedCount;
            int itemsBefore = SupplyRewardCount();
            StepStreet(Vector2.zero, site, interact: true);
            Check(gear.OpenedCount == openedBefore + 1 && gear.UsedCount == usedBefore &&
                SupplyRewardCount() == itemsBefore,
                "The first interact opens the landed crate without equipping its contents");
            game.UpdateCamera(0f);
            var reward = crate == null ? null : Array.Find(crate.transform.parent.GetComponentsInChildren<SpriteRenderer>(),
                sprite => sprite.sortingOrder == 26);
            float popStart = reward != null ? reward.transform.position.y : 0f;
            Check(SpriteIsVisible(reward) && VisibleSpriteBounds(reward).yMin < VisibleSpriteBounds(crate).yMax,
                "Airdrop loot starts its pop inside the landed crate");
            for (int i = 0; i < 44; i++) StepStreet(Vector2.zero, site);
            game.UpdateCamera(0f);
            Check(crate != null && crate.sprite != null && crate.sprite.name.Contains("Open"),
                "The landed crate shows its open frame before the reward is claimed");
            Check(SpriteIsVisible(reward) && reward.transform.position.y > popStart + .15f &&
                VisibleSpriteBounds(reward).yMin > VisibleSpriteBounds(crate).yMax + .04f,
                "The reward pops out and settles visibly above the open airdrop crate");
            Check(reward != null && reward.sprite == BloomItemArt.SpriteFor(BloomItem.HeartCore, game.Theme) &&
                player.MaxHealth == 3, "The first eligible airdrop reveals a Heart Core before it is claimed");
            yield return Capture("Bloom-airdrop-open.png", playerZoom: 4.4f);
            DefeatRisersForExperience(combat.ExperienceToNext - combat.Experience);
            Check(combat.Level == 3 && combat.ExperienceToNext == 47 && gear.AirdropCount == 1 &&
                gear.LatestAirdropLanded && gear.LatestAirdropPosition == landing,
                "Leveling again keeps only the unclaimed crate and rounds the next XP threshold up");
            Vector2 airdropRest = reward != null ? (Vector2)reward.transform.position : Vector2.zero;
            StepStreet(Vector2.zero, site, interact: true);
            game.UpdateCamera(0f);
            Check(gear.UsedCount == usedBefore + 1 && SupplyRewardCount() == itemsBefore + 1 &&
                player.MaxHealth == 4 && player.Health == 4,
                "The second interact claims the core, adding and filling a fourth heart");
            for (int i = 0; i < 12; i++) StepStreet(Vector2.zero, site);
            game.UpdateCamera(0f);
            Check(SpriteIsVisible(reward) &&
                Vector2.Distance(reward.transform.position, player.Position) < Vector2.Distance(airdropRest, player.Position) - .15f,
                "The credited airdrop reward also flies toward the player");
            for (int i = 0; i < 25; i++) StepStreet(Vector2.zero, site);
            game.UpdateCamera(0f);
            Check(!SpriteIsVisible(reward) && SpriteIsVisible(crate),
                "Airdrop pickup flight hides the item and leaves the crate visible");

            DefeatRisersForExperience(combat.ExperienceToNext - combat.Experience);
            Check(combat.Level == 4 && gear.AirdropCount == 2 && !gear.LatestAirdropLanded,
                "A later level calls a new crate after the first is claimed");
            if (gear.LatestAirdropPosition is Vector2 staminaSite && !gear.LatestAirdropLanded)
            {
                player.EnterStop(staminaSite, player.MaxHealth, arena.Floor, streetMap: true);
                for (int i = 0; i < 240 && !gear.LatestAirdropLanded; i++) StepStreet(Vector2.zero, staminaSite);
                OpenAndUse(staminaSite);
                Check(gear.LatestAirdropLanded && gear.UsedCount == usedBefore + 2 &&
                    player.MaxStamina == 2 && Mathf.Approximately(player.Stamina, 2f),
                    "The next eligible airdrop grants a second full stamina charge");
            }
            for (int level = 4; level < 8; level++)
                DefeatRisersForExperience(combat.ExperienceToNext - combat.Experience);
            int previousXpThreshold = combat.ExperienceToNext;
            Check(combat.Level == 8 && previousXpThreshold == 484,
                "The exponential XP requirement grows past 240 by player level eight");
            DefeatRisersForExperience(previousXpThreshold / 2);
            Check(combat.Experience == 242 && combat.Level == 8,
                "Partial progress toward a late level remains proportional to its larger XP threshold");
            yield return Capture("Bloom-late-xp-bar.png");
            DefeatRisersForExperience(previousXpThreshold - combat.Experience);
            Check(combat.Level == 9 && combat.ExperienceToNext == 774,
                "The next XP threshold continues to compound after a late level-up");
            game.StartRun(seed);
            Check(gear.AirdropCount == 0 && !gear.LatestAirdropPosition.HasValue && !gear.LatestAirdropLanded &&
                AirdropSprite("Airdrop Crate") == null,
                "A fresh run removes both claimed and descending airdrops");
        }

        private IEnumerator CheckDashStamina(int seed)
        {
            game.StartRun(seed);
            var player = game.Player;
            game.View.orthographicSize = 100f;
            Check(player.MaxStamina == 1 && Mathf.Approximately(player.Stamina, 1f) &&
                Mathf.Approximately(player.StaminaFraction, 1f), "A new run begins with one full stamina charge");

            StepStreet(Vector2.zero, player.Position + Vector2.right * 4f, dash: true);
            Check(player.StrikeId == 1 && player.Stamina < .01f, "A dash spends the starter stamina charge");
            for (int i = 0; i < 90; i++) StepStreet(Vector2.zero, player.Position + Vector2.right);

            int beforeFailedDash = player.StrikeId;
            StepStreet(Vector2.zero, player.Position + Vector2.right * 4f, dash: true);
            Check(player.StrikeId == beforeFailedDash && player.Stamina < .01f,
                "A dash request at empty stamina cannot launch or spend energy");
            yield return Capture("Bloom-stamina-empty.png", playerZoom: 7f);

            game.Pause();
            float pausedAt = game.Elapsed;
            for (int i = 0; i < 180; i++) game.StepRun(Tick);
            Check(game.State == BloomGame.Phase.Paused && Mathf.Approximately(game.Elapsed, pausedAt) &&
                player.Stamina < .01f, "Stamina recovery pauses with the run");
            game.Resume();

            int recoveryTicks = 0;
            for (; recoveryTicks < 240 && player.Stamina < 1f; recoveryTicks++)
                StepStreet(Vector2.zero, player.Position + Vector2.right);
            float refilled = player.Stamina;
            Check(recoveryTicks * Tick > 1f && recoveryTicks * Tick < 1.3f &&
                refilled >= 1f && player.StrikeId == beforeFailedDash,
                "Stamina refills after its delay and a denied dash does not launch later by itself");
            StepStreet(Vector2.zero, player.Position + Vector2.right * 4f, dash: true);
            Check(player.StrikeId == beforeFailedDash + 1 && player.Stamina < .04f,
                "One restored segment allows the next dash");
        }

        private void CheckDirectionalDash(int seed)
        {
            game.StartRun(seed);
            var arena = game.Arena;
            var player = game.Player;
            Vector2 origin = arena.Spawn;
            Vector2 travel = Vector2.zero;
            for (int angle = 60; angle <= 300; angle += 30)
            {
                Vector2 direction = Quaternion.Euler(0f, 0f, angle) * Vector2.right;
                Vector2 end = origin + direction * 4f;
                if (!arena.Street.Walkable(end, .48f) || !arena.ClearPath(origin, end)) continue;
                travel = direction;
                break;
            }
            Check(travel != Vector2.zero, "Crosswind has room to test a dash away from its default facing");
            if (travel == Vector2.zero) return;

            Vector2 cursor = origin - travel * 5f;
            StepStreet(travel, cursor, dash: true);
            Check(player.Velocity.magnitude > 8f && Vector2.Dot(player.Velocity.normalized, travel) > .99f &&
                Vector2.Dot(player.Aim, travel) < -.95f,
                "A moving street dash follows input and keeps weapon aim pointed at the cursor");

            game.StartRun(seed);
            for (int i = 0; i < 27; i++) StepStreet(travel, cursor);
            for (int i = 0; i < 90 && player.Velocity.sqrMagnitude > .001f; i++) StepStreet(Vector2.zero, cursor);
            bool stopped = player.Velocity.sqrMagnitude <= .001f;
            StepStreet(Vector2.zero, cursor, dash: true);
            Check(stopped && player.Velocity.magnitude > 8f && Vector2.Dot(player.Velocity.normalized, travel) > .99f,
                "A dash from a standstill inherits the last walk direction despite a different cursor direction");
        }

        private void DefeatRisersForExperience(int count)
        {
            var combat = game.Combat;
            for (int i = 0; i < count; i++)
            {
                combat.AddTestRiser(game.Player.Position);
                combat.DefeatTestEnemy(combat.EnemyCount - 1);
            }
        }

        private int SupplyRewardCount()
        {
            var gear = game.Gear;
            return game.Player.MaxHealth + game.Player.MaxStamina + gear.RepairKits +
                gear.Pouches + gear.OwnedRank(BloomItem.Reel) + gear.OwnedRank(BloomItem.Coil) +
                gear.OwnedRank(BloomItem.Capacitor) + gear.OwnedRank(BloomItem.Shotgun) +
                gear.OwnedRank(BloomItem.Crowbar) + gear.OwnedRank(BloomItem.FireAxe);
        }

        private IEnumerator CheckTownWaveScaling(int seed)
        {
            game.StartRun(seed);
            var combat = game.Combat;
            int threatOneLimit = combat.ActiveEnemyLimit;
            float threatOneInterval = combat.NextSpawnIntervalForTest;
            DefeatRisersForExperience(7);
            Check(combat.Threat == 1, "Seven kills leave Crosswind at the starting threat");
            DefeatRisersForExperience(1);
            int threatTwoLimit = combat.ActiveEnemyLimit;
            float threatTwoInterval = combat.NextSpawnIntervalForTest;
            Check(combat.Kills == 8 && combat.Level == 1 && combat.Threat == 2,
                "Eight kills advance threat independently of XP level");
            yield return Capture("Bloom-threat-two.png");
            DefeatRisersForExperience(8);
            int threatThreeLimit = combat.ActiveEnemyLimit;
            float threatThreeInterval = combat.NextSpawnIntervalForTest;
            // Divide out the base threat interval to isolate the additional per-tier multiplier.
            float normalizedOne = threatOneInterval / (3.23f - .24f);
            float normalizedTwo = threatTwoInterval / (3.23f - .48f);
            float normalizedThree = threatThreeInterval / (3.23f - .72f);
            Check(combat.Kills == 16 && combat.Threat == 3 && threatOneLimit == 8 && threatTwoLimit == 12 && threatThreeLimit == 17 &&
                Mathf.Abs(normalizedOne / normalizedTwo - 1.2f) < .002f &&
                Mathf.Abs(normalizedTwo / normalizedThree - 1.2f) < .002f,
                "Crosswind waves compound the 20 percent per-threat growth in cadence and active count");
            DefeatRisersForExperience(2);
            Check(combat.Level == 2 && combat.Threat == 3,
                "An XP level-up between kill milestones leaves threat at its current tier");

            DefeatRisersForExperience(24 - combat.Kills);
            Check(combat.Threat == 4 && combat.ActiveEnemyLimit == 22,
                "Crosswind can field 22 enemies at threat four");
            DefeatRisersForExperience(56 - combat.Kills);
            Check(combat.Threat == 8 && combat.ActiveEnemyLimit == 42 && Mathf.Approximately(combat.NextSpawnIntervalForTest, .55f),
                "Threat eight can field 42 enemies with a .55 second spawn interval");
            DefeatRisersForExperience(7);
            Check(combat.Threat == 8 && Mathf.Approximately(combat.ThreatProgress, .875f),
                "The threat meter keeps filling past the former tier ceiling");
            DefeatRisersForExperience(17);
            Check(combat.Kills == 80 && combat.Threat == 11 && combat.ThreatProgress == 0f &&
                combat.ActiveEnemyLimit == 57 && combat.NextSpawnIntervalForTest < .55f,
                "Threat eleven resets the meter, fields 57 enemies and spawns faster than threat eight");

            game.StartRun(seed);
            var arena = game.Arena;
            var player = game.Player;
            int exitArea = arena.AreaAt(arena.Exit.x);
            game.View.orthographicSize = 100f;
            player.EnterStop(arena.Exit, player.MaxHealth, arena.Floor, streetMap: true);
            player.SetTestStreetInput(Vector2.zero, arena.Exit + Vector2.right, false);
            for (int second = 0; second < 48; second++) game.StepRun(1f);
            Check(game.Elapsed == 48f && exitArea != arena.AreaAt(arena.Spawn.x) && arena.AreaAt(player.Position.x) == exitArea &&
                combat.EnemyCount == 0 && combat.Kills == 0 && combat.Threat == 1,
                "Exploring another district and waiting 48 seconds without kills leaves threat unchanged");

            var first = MeasureFirstWaveInterval(seed, 0);
            var third = MeasureFirstWaveInterval(seed, 16);
            var late = MeasureFirstWaveInterval(seed, 512);
            Check(Mathf.Abs(first.Interval - threatOneInterval) < .05f && Mathf.Abs(third.Interval - threatThreeInterval) < .05f &&
                third.Interval < first.Interval,
                "Actual offscreen spawns arrive faster at higher threat, matching the scheduled intervals");
            Check(!first.EliteFirst && third.EliteFirst, "The first wave at threat three guarantees an elite");
            Check(combat.Threat == 65 && late.EliteFirst && Mathf.Abs(late.Interval - .25f) < .05f,
                "Threat 65 continues spawning enemies offscreen at a quarter-second interval");

            Vector2 center = game.View.transform.position;
            var halfView = new Vector2(game.View.orthographicSize * game.View.aspect, game.View.orthographicSize);
            var cameraBounds = new Rect(center - halfView, 2f * halfView);
            int peak = combat.EnemyCount;
            for (int i = 0; i < Mathf.CeilToInt(75f / Tick) && peak < combat.ActiveEnemyLimit; i++)
            {
                // Keep the player stationary and alive so the normal spawn loop can fill the budget.
                combat.Step(Tick, cameraBounds, melee: null);
                player.Restore(player.MaxHealth);
                peak = Mathf.Max(peak, combat.EnemyCount);
            }
            Check(peak == 96, $"Threat 65 fills the larger wave with {peak} simultaneous enemies");
            combat.Render();
            yield return Capture("Bloom-threat-65-crowd.png", playerZoom: 8f);
        }

        private (float Interval, bool EliteFirst) MeasureFirstWaveInterval(int seed, int kills)
        {
            game.StartRun(seed);
            var combat = game.Combat;
            var player = game.Player;
            DefeatRisersForExperience(kills);
            game.Fuel.Reset(game.Arena.Seed);
            float firstSpawn = -1f;
            bool eliteFirst = false;
            for (int i = 0; i < 1000; i++)
            {
                StepStreet(Vector2.zero, player.Position + Vector2.right);
                if (firstSpawn < 0f && combat.EnemyCount == 1)
                {
                    firstSpawn = game.Elapsed;
                    eliteFirst = combat.EliteCount == 1;
                }
                if (firstSpawn >= 0f && combat.EnemyCount >= 2) return (game.Elapsed - firstSpawn, eliteFirst);
            }
            return (float.PositiveInfinity, eliteFirst);
        }

        private IEnumerator CheckThreatEnemyScaling(int seed)
        {
            game.StartRun(seed);
            var arena = game.Arena;
            var combat = game.Combat;
            var player = game.Player;
            bool hasLane = FindDroneLane(6.5f, out Vector2 start, out Vector2 direction, clearance: .64f);
            Check(hasLane, "Crosswind has an open street for comparing threat-scaled enemies");
            if (!hasLane) yield break;

            var hidden = new Rect(-200f, -200f, 400f, 400f);
            Vector2 riserSite = start + direction * 2.2f;
            player.EnterStop(start, player.MaxHealth, arena.Floor, streetMap: true);
            combat.AddTestRiser(riserSite);
            combat.AddTestDrone(start + direction * 4.4f);
            combat.Render();
            Transform riserBody = game.transform.Find("Bloom World/Enemies/Riser/Body");
            SpriteRenderer drone = VisibleDroneSprite("Ranged Drone");
            float baseRiserSize = riserBody != null ? riserBody.lossyScale.x : 0f;
            float baseDroneSize = SpriteWorldSize(drone);
            float baseRadius = combat.TestEnemyRadius(0);
            int baseEnemyHealth = combat.TestEnemyHealth(0);
            yield return Capture("Bloom-enemies-threat-one.png", playerZoom: 6f);

            float contactDistance = BloomPlayer.Radius + baseRadius * 1.175f;
            Vector2 outsideBaseContact = riserSite - direction * contactDistance;
            player.EnterStop(outsideBaseContact, player.MaxHealth, arena.Floor, streetMap: true);
            combat.Step(Tick, hidden, melee: null);
            Check(player.Health == player.MaxHealth, "At threat one a zombie cannot hit across the size comparison gap");

            DefeatRisersForExperience(56);
            player.EnterStop(start, player.MaxHealth, arena.Floor, streetMap: true);
            combat.Step(Tick, hidden, melee: null);
            combat.Render();
            Check(combat.Threat == 8 && combat.EnemyCount == 2 &&
                Mathf.Abs(combat.TestEnemyRadius(0) / baseRadius - 1.35f) < .01f &&
                combat.TestEnemyHealth(0) == baseEnemyHealth && riserBody != null &&
                baseRiserSize > 0f && Mathf.Abs(riserBody.lossyScale.x / baseRiserSize - 1.35f) < .035f,
                "The same live zombie grows 35 percent in appearance and collision radius at threat eight");
            Check(baseDroneSize > 0f && SpriteWorldSize(drone) / baseDroneSize > 1.28f,
                "The same live tracking drone also visibly grows as threat rises");
            yield return Capture("Bloom-enemies-threat-eight.png", playerZoom: 6f);

            player.EnterStop(outsideBaseContact, player.MaxHealth, arena.Floor, streetMap: true);
            combat.Step(Tick, hidden, melee: null);
            Check(player.Health == player.MaxHealth - 1,
                "The wider threat-eight zombie hits across the comparison gap for one heart");

            game.StartRun(seed);
            player.EnterStop(riserSite - direction * .6f, player.MaxHealth, arena.Floor, streetMap: true);
            combat.AddTestRiser(riserSite);
            combat.Step(Tick, hidden, melee: null);
            Check(player.Health == player.MaxHealth - 1, "A starting zombie contact deals one heart");

            game.StartRun(seed);
            player.EnterStop(riserSite - direction * .6f, player.MaxHealth, arena.Floor, streetMap: true);
            combat.AddTestRiser(riserSite, elite: true);
            combat.Step(Tick, hidden, melee: null);
            Check(player.Health == player.MaxHealth - 2, "An elite contact deals two hearts");

            var startingShot = MeasureTrackingDrone(seed, 0, hidden);
            var lateShot = MeasureTrackingDrone(seed, 56, hidden);
            Check(startingShot.Damage == 1 && lateShot.Damage == 1,
                "Tracking shots deal one heart at both threat one and threat eight");
            Check(startingShot.Interval > 0f && lateShot.Interval > 0f &&
                Mathf.Abs(startingShot.Interval - lateShot.Interval - (2.25f - 2.25f / 1.7f)) < .07f,
                "Tracking drones repeat their attacks sooner as threat rises");

            var startingBlast = MeasureRushDrone(seed, 0, hidden);
            var lateBlast = MeasureRushDrone(seed, 56, hidden);
            Check(startingBlast.Damage == 2 && lateBlast.Damage == 2,
                "Rush drones deal two hearts at both threat one and threat eight");
            Check(startingBlast.Fuse > .5f && Mathf.Abs(startingBlast.Fuse - lateBlast.Fuse) < Tick * 1.5f,
                "The stronger rush drone keeps the same warning time for dodging");
        }

        private static float SpriteWorldSize(SpriteRenderer sprite)
        {
            if (sprite == null || sprite.sprite == null || !sprite.enabled) return 0f;
            Vector3 size = sprite.sprite.bounds.size;
            return Mathf.Max(size.x, size.y) * sprite.transform.lossyScale.x;
        }

        private (int Damage, float Interval) MeasureTrackingDrone(int seed, int kills, Rect hidden)
        {
            game.StartRun(seed);
            var arena = game.Arena;
            var combat = game.Combat;
            var player = game.Player;
            if (!FindDroneLane(12.25f, out Vector2 start, out Vector2 direction, clearance: .64f)) return default;
            DefeatRisersForExperience(kills);
            player.EnterStop(start, player.MaxHealth, arena.Floor, streetMap: true);
            combat.AddTestDrone(start + direction * 11.2f);
            int damage = 0, ticks = 0, firstShot = -1, secondShot = -1;
            void RecordShot(BloomCue cue)
            {
                if (cue != BloomCue.DroneFire) return;
                if (firstShot < 0) firstShot = ticks;
                else if (secondShot < 0) secondShot = ticks;
            }

            combat.Cue += RecordShot;
            for (; ticks < 660 && (damage == 0 || secondShot < 0); ticks++)
            {
                combat.Step(Tick, hidden, melee: null);
                if (damage == 0) damage = player.MaxHealth - player.Health;
            }
            combat.Cue -= RecordShot;
            return (damage, (secondShot - firstShot) * Tick);
        }

        private (int Damage, float Fuse) MeasureRushDrone(int seed, int kills, Rect hidden)
        {
            game.StartRun(seed);
            var arena = game.Arena;
            var combat = game.Combat;
            var player = game.Player;
            if (!FindDroneLane(6.5f, out Vector2 site, out Vector2 direction)) return default;
            DefeatRisersForExperience(kills);
            player.EnterStop(site + direction * 1.65f, player.MaxHealth, arena.Floor, streetMap: true);
            combat.AddTestDrone(site, explosive: true);
            int ticks = 0;
            while (ticks < 140 && combat.ExplosiveDroneCount > 0)
            {
                combat.Step(Tick, hidden, melee: null);
                ticks++;
            }
            return (player.MaxHealth - player.Health, (ticks - 1) * Tick);
        }

        private SpriteRenderer AirdropSprite(string name)
        {
            foreach (var sprite in game.GetComponentsInChildren<SpriteRenderer>())
                if (sprite.enabled && sprite.sprite != null && sprite.name == name) return sprite;
            return null;
        }

        private IEnumerator CheckSwingCombat(int seed)
        {
            game.StartRun(seed);
            var player = game.Player;
            var arena = game.Arena;
            var combat = game.Combat;
            Vector2 hook = Vector2.zero;
            Vector2 pivot = Vector2.zero;
            Vector2 steer = Vector2.zero;
            Vector2 target = Vector2.zero;
            int contactTick = -1;
            var trace = new Vector2[144];
            foreach (Vector2 candidate in arena.Anchors)
            {
                Vector2 radial = (arena.Spawn - candidate).normalized;
                if (Vector2.Distance(arena.Spawn, candidate) >= BloomPlayer.GrappleRange ||
                    !arena.ClearPath(arena.Spawn, candidate)) continue;
                Vector2 tangent = new Vector2(-radial.y, radial.x);
                foreach (Vector2 direction in new[] { tangent, -tangent })
                {
                    player.EnterStop(arena.Spawn, player.MaxHealth, arena.Floor, streetMap: true);
                    player.SetTestStreetInput(Vector2.zero, candidate, false);
                    int caughtAt = -1;
                    for (int i = 0; i < trace.Length; i++)
                    {
                        player.SetTestStreetInput(direction, candidate, true);
                        player.Step(Tick, arena);
                        trace[i] = player.Position;
                        if (!player.Attached)
                        {
                            if (caughtAt >= 0 || !player.RopeInFlight) break;
                            continue;
                        }
                        if (caughtAt < 0)
                        {
                            if (!AnchorMatches(candidate)) break;
                            pivot = player.CurrentAnchor.Value;
                            caughtAt = i;
                        }
                        if (player.CurrentAnchor != pivot) break;
                        if (i - caughtAt < 32 || !player.SwingMomentumActive ||
                            Vector2.Distance(trace[i - 24], player.Position) < 1.45f ||
                            !arena.Street.Walkable(player.Position, .44f)) continue;
                        hook = candidate;
                        steer = direction;
                        target = player.Position;
                        contactTick = i;
                        break;
                    }
                    if (contactTick >= 0) break;
                }
                if (contactTick >= 0) break;
            }
            Check(contactTick >= 0, "A roof-edge hook supports a moving swing on the opening street");
            if (contactTick < 0) yield break;

            bool roofBlocksTravel = false;
            bool groundDashBlocked = false;
            foreach (var building in arena.Street.Buildings)
            {
                Vector2 edge = building.Outline[1] - building.Outline[0];
                Vector2 normal = new Vector2(-edge.y, edge.x).normalized;
                Vector2 facade = building.Outline[0] + edge * .5f;
                Vector2 approach = facade + normal * .8f;
                Vector2 inside = facade - normal * .45f;
                if (!arena.Street.Walkable(approach, BloomPlayer.Radius) || arena.Street.Walkable(inside, 0f)) continue;
                Vector2 blocked = arena.Street.Move(approach, inside - approach, BloomPlayer.Radius);
                float clearance = Vector2.Dot(blocked - facade, normal);
                roofBlocksTravel = arena.Street.Walkable(blocked, BloomPlayer.Radius) && clearance >= BloomPlayer.Radius - .005f
                    && clearance < .55f;
                player.EnterStop(approach, player.MaxHealth, arena.Floor, streetMap: true);
                groundDashBlocked = true;
                for (int i = 0; i < 45; i++)
                {
                    player.SetTestStreetInput(-normal, inside, false, dashPressed: i == 0);
                    player.Step(Tick, arena);
                    groundDashBlocked &= !player.StreetAirborne &&
                        Vector2.Dot(player.Position - facade, normal) >= BloomPlayer.Radius - .005f;
                }
                break;
            }
            Check(roofBlocksTravel, "A solid roof stops the player at its facade");
            Check(groundDashBlocked, "A ground dash still stops at the house facade");

            game.StartRun(seed);
            combat.SuppressAutomaticAttacksForTest = true;
            combat.AddTestRiser(player.Position);
            int enemyHealth = combat.TestEnemyHealth(0);
            StepStreet(Vector2.zero, player.Position + Vector2.right);
            combat.SuppressAutomaticAttacksForTest = false;
            Check(!player.SwingMomentumActive && player.Health < player.MaxHealth && combat.Kills == 0 &&
                combat.EnemyCount == 1 && combat.TestEnemyHealth(0) == enemyHealth && !combat.PlayerSwung,
                "Ground contact alone hurts the player and leaves the enemy unharmed");

            game.StartRun(seed);
            bool attackedOnEmptySwing = false;
            bool pressedOnEmptySwing = false;
            for (int i = 0; i <= contactTick; i++)
            {
                bool attack = i == contactTick - 12;
                pressedOnEmptySwing |= attack && player.Attached;
                StepStreet(steer, hook, rope: true, melee: attack);
                attackedOnEmptySwing |= combat.PlayerSwung;
            }
            Check(pressedOnEmptySwing && !attackedOnEmptySwing && combat.MeleeReady,
                "A hammer press during an empty rope swing does not attack");
            combat.SuppressAutomaticAttacksForTest = true;
            bool movingOnRope = player.Attached && player.SwingMomentumActive;
            combat.AddTestRiser(player.Position);
            StepStreet(steer, hook, rope: true);
            Check(movingOnRope && player.Attached && player.Health == player.MaxHealth &&
                combat.Kills == 1 && combat.EnemyCount == 0 && combat.ExperiencePops.Count == 1,
                "Fast rope contact takes down a regular enemy and awards XP");
            Check(!combat.PlayerSwung && !combat.PlayerMeleeHit && !combat.MeleeActive && !combat.ShotgunActive,
                "A rope takedown leaves both weapons idle when automatic attacks are disabled for the contact fixture");
            yield return Capture("Bloom-swing-takedown.png");

            game.StartRun(seed);
            for (int i = 0; i <= contactTick; i++) StepStreet(steer, hook, rope: true);
            combat.AddTestRiser(player.Position, elite: true);
            int eliteHealth = combat.TestEnemyHealth(0);
            for (int i = 0; i < 5; i++) StepStreet(steer, hook, rope: true);
            Check(player.Attached && combat.EnemyCount == 1 && combat.Kills == 0 &&
                combat.TestEnemyHealth(0) == eliteHealth - 2,
                "One swing pass deals two impact damage to a surviving elite across several simulation steps");

            combat.SuppressAutomaticAttacksForTest = false;
            game.StartRun(seed);
            for (int i = 0; i <= contactTick - 24; i++) StepStreet(steer, hook, rope: true);
            bool attackedFromRope = false;
            for (int i = contactTick - 23; i <= contactTick + 8; i++)
            {
                float distance = Vector2.Distance(player.Position, target);
                if (player.Attached && distance > 1.15f && distance < combat.MeleeReach - .20f &&
                    arena.ClearPath(player.Position, target))
                {
                    combat.AddTestRiser(target);
                    StepStreet(steer, hook, rope: true);
                    attackedFromRope = combat.PlayerSwung && combat.PlayerMeleeHit;
                    break;
                }
                StepStreet(steer, hook, rope: true);
            }
            Check(attackedFromRope && player.Attached && combat.MeleeActive && combat.Kills == 0 &&
                combat.EnemyCount == 1 && combat.TestEnemyHealth(0) == 2,
                "The hammer automatically strikes an enemy beyond body contact while the player stays on the rope");
            // Clear the target so the follow-through fixture measures only the first swing.
            if (combat.EnemyCount == 1) combat.DefeatTestEnemy(0);
            game.UpdateCamera(0f);
            var hammerArt = VisibleWeapon(BloomItem.Hammer);
            Check(hammerArt != null && Vector2.Dot(hammerArt.transform.right, combat.MeleeDirection) < .94f,
                "The carried hammer draws back before the automatic aerial strike");
            Quaternion windup = hammerArt != null ? hammerArt.transform.localRotation : Quaternion.identity;
            var arc = game.transform.Find("Bloom World/Combat effects/Melee range");
            Quaternion arcWindup = arc != null ? arc.localRotation : Quaternion.identity;
            float arcWindupSize = arc != null ? arc.localScale.x : 0f;
            float windupSpan = MeleeWipeSpan(arc);
            for (int i = 0; i < 14; i++) StepStreet(steer, hook, rope: true);
            game.UpdateCamera(0f);
            Check(player.Attached && combat.MeleeActive && combat.MeleeAttackProgress > .46f &&
                combat.MeleeAttackProgress < .65f && hammerArt != null &&
                Quaternion.Angle(windup, hammerArt.transform.localRotation) > 30f && MeleeArcVisible() &&
                arc != null && Quaternion.Angle(arcWindup, arc.localRotation) > 9f && arc.localScale.x > arcWindupSize * 1.05f &&
                windupSpan > 0f && MeleeWipeSpan(arc) > windupSpan + 25f,
                "The quick hammer and its visible arc sweep forward while the player stays attached");
            yield return Capture("Bloom-street-swing.png");
            yield return Capture("Bloom-hammer-quick-strike.png", playerZoom: 3.7f);
            bool repeatedAttack = false;
            for (int i = 0; i < 84; i++)
            {
                StepStreet(steer, hook, rope: true);
                repeatedAttack |= combat.PlayerSwung;
            }
            game.UpdateCamera(0f);
            Check(combat.MeleeReady && !repeatedAttack && !MeleeArcVisible() && hammerArt != null &&
                Vector2.Dot(hammerArt.transform.right, player.Aim) > .99f,
                "The aerial hammer settles to its idle pose and hides the arc after recovery");

            game.StartRun(seed);
            bool packedShotgun = PackTestShotgun();
            player.EnterStop(arena.Spawn, player.MaxHealth, arena.Floor, streetMap: true);
            bool shotgunPressedOnEmptySwing = false;
            bool shotgunFiredOnEmptySwing = false;
            for (int i = 0; i <= contactTick; i++)
            {
                bool attack = i == contactTick - 12;
                bool dedicated = i == contactTick - 11;
                shotgunPressedOnEmptySwing |= (attack || dedicated) && player.Attached;
                StepStreet(steer, hook, rope: true, melee: attack, shotgun: dedicated);
                shotgunFiredOnEmptySwing |= combat.ShotgunActive;
            }
            Check(packedShotgun && shotgunPressedOnEmptySwing && !shotgunFiredOnEmptySwing &&
                combat.ShotgunReady && combat.ShotgunAmmo == combat.ShotgunCapacity,
                "Neither shotgun input fires or spends ammo during an empty rope swing");
            const float outsideRange = BloomCombat.ShotgunRange + 1f;
            bool clearFarLane = FindEmptyShot(player.Position, outsideRange, out Vector2 farDirection);
            if (clearFarLane)
            {
                Vector2 farEnemy = player.Position + farDirection * outsideRange;
                combat.AddTestRiser(farEnemy);
                StepStreet(steer, farEnemy, rope: true, shotgun: true);
            }
            Check(clearFarLane && player.Attached && !combat.ShotgunActive && combat.ShotgunAmmo == combat.ShotgunCapacity,
                "An exposed enemy beyond shotgun range cannot trigger a shot while swinging");
            Vector2 velocity = player.Velocity;
            Check(player.CurrentAnchor == pivot && RopeHookPresented(pivot),
                "An attached town grapple keeps its visible hook at the facade endpoint");
            combat.SuppressAutomaticAttacksForTest = true;
            combat.AddTestRiser(player.Position);
            StepStreet(steer, hook);
            combat.SuppressAutomaticAttacksForTest = false;
            Check(!player.Attached && player.SwingMomentumActive && Vector2.Dot(velocity, player.Velocity) > velocity.sqrMagnitude * .7f,
                "Releasing a town grapple carries swing momentum down the street");
            Check(packedShotgun && !game.Gear.HasHammer && combat.Kills == 1 && player.Health == player.MaxHealth &&
                !combat.PlayerSwung && !combat.PlayerMeleeHit && !combat.MeleeActive && !combat.ShotgunActive &&
                combat.ShotgunAmmo == combat.ShotgunCapacity,
                "Released rope momentum takes down an enemy without using either weapon in isolation");
            Check(RopeHookPresented(null), "Releasing a town grapple hides the hook and rope");
            game.Pause();
            yield return Capture("Bloom-street-overview.png");
            game.Resume();

            game.StartTestRun(seed);
            bool equippedAk = game.EquipTestWeapon(BloomItem.Carbine);
            bool heldOnRope = false, firedOnRope = false;
            for (int i = 0; i <= contactTick; i++)
            {
                bool held = player.Attached;
                heldOnRope |= held;
                StepStreet(steer, hook, rope: true, rangedHeld: held, attackHeld: held);
                firedOnRope |= combat.RangedActive;
            }
            Check(equippedAk && heldOnRope && !firedOnRope && combat.RangedAmmo == combat.RangedCapacity,
                "Holding automatic fire on an empty swing does not bypass the AK's target requirement");
            game.StartRun(seed);
        }

        private void StepPlayer(float move, Vector2 aim, bool dash = false)
        {
            game.Player.SetTestInput(move, aim, false, dash);
            game.Player.Step(Tick, game.Arena);
        }

        private IEnumerator CheckRoofFlight(int seed)
        {
            game.StartRun(seed);
            var player = game.Player;
            var arena = game.Arena;
            var street = arena.Street;
            Vector2 launch = default;
            Vector2 hook = default;
            float turn = 0f;
            int roofTick = -1;
            bool crossed = false;

            foreach (Vector2 anchor in arena.Anchors)
            {
                for (int ray = 0; ray < 12 && !crossed; ray++)
                {
                    float angle = ray * Mathf.PI / 6f;
                    Vector2 start = anchor + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * 3.4f;
                    if (!street.Walkable(start, BloomPlayer.Radius) || !street.ClearPath(start, anchor)) continue;
                    foreach (float direction in new[] { 1f, -1f })
                    {
                        player.EnterStop(start, player.MaxHealth, arena.Floor, streetMap: true);
                        player.SetTestStreetInput(Vector2.zero, anchor, false);
                        if (CatchRope(anchor, RoofTangent(start, anchor, direction)) == 0) continue;
                        Vector2 pivot = player.CurrentAnchor.Value;
                        int entry = -1;
                        Vector2 entered = default;
                        for (int i = 0; i < 210; i++)
                        {
                            FlyAroundRoof(pivot, direction);
                            if (player.CurrentAnchor != pivot || !player.StreetAirborne) break;
                            if (entry < 0 && !street.Walkable(player.Position, 0f))
                            {
                                entry = i;
                                entered = player.Position;
                            }
                            if (entry < 0 || !street.Walkable(player.Position, BloomPlayer.Radius) ||
                                (player.Position - entered).sqrMagnitude < 1f) continue;
                            launch = start;
                            hook = anchor;
                            turn = direction;
                            roofTick = entry;
                            crossed = true;
                            break;
                        }
                        if (crossed) break;
                    }
                }
                if (crossed) break;
            }

            Check(crossed, "A held swing crosses a house without cutting the rope");
            if (!crossed) yield break;

            player.EnterStop(launch, player.MaxHealth, arena.Floor, streetMap: true);
            player.SetTestStreetInput(Vector2.zero, hook, false);
            if (CatchRope(hook, RoofTangent(launch, hook, turn)) == 0)
            {
                Check(false, "The same rooftop approach repeats its aimed catch");
                yield break;
            }
            Vector2 replayPivot = player.CurrentAnchor.Value;
            for (int i = 0; i <= roofTick; i++) FlyAroundRoof(replayPivot, turn);
            yield return Capture("Bloom-rooftop-flight.png");
            player.SetTestStreetInput(Vector2.zero, hook, false);
            player.Step(Tick, arena);
            bool releasedInFlight = !player.Attached && player.StreetAirborne;
            bool remainedClear = player.StreetAirborne || street.Walkable(player.Position, BloomPlayer.Radius);
            for (int i = 0; i < 360 && player.StreetAirborne; i++)
            {
                player.SetTestStreetInput(Vector2.zero, hook, false);
                player.Step(Tick, arena);
                remainedClear &= player.StreetAirborne || street.Walkable(player.Position, BloomPlayer.Radius);
            }
            Check(releasedInFlight && remainedClear && !player.StreetAirborne && player.Grounded &&
                street.Walkable(player.Position, BloomPlayer.Radius),
                "Releasing over a house carries flight and lands safely without input");

            game.StartRun(seed);
            bool packedShotgun = PackTestShotgun();
            player.EnterStop(launch, player.MaxHealth, arena.Floor, streetMap: true);
            player.SetTestStreetInput(Vector2.zero, hook, false);
            bool caught = packedShotgun && CatchRope(hook, RoofTangent(launch, hook, turn)) > 0;
            bool hitFromRoof = false;
            if (caught)
            {
                Vector2 pivot = player.CurrentAnchor.Value;
                for (int i = 0; i <= roofTick + 24 && player.Attached; i++)
                {
                    FlyAroundRoof(pivot, turn);
                    Vector2 next = player.Position + player.Velocity * Tick;
                    if (!player.StreetAirborne || !TryFindShotFromRoof(next, out Vector2 target)) continue;

                    var combat = game.Combat;
                    combat.AddTestRiser(target);
                    StepStreet(RoofTangent(player.Position, pivot, turn), pivot, rope: true);
                    hitFromRoof = player.Attached && player.StreetAirborne && !street.Walkable(player.Position, 0f) &&
                        combat.ShotgunActive && combat.Kills == 1 && !combat.MeleeActive &&
                        combat.ShotgunAmmo == combat.ShotgunCapacity - 1;
                    break;
                }
            }
            Check(hitFromRoof, "The shotgun automatically shoots into the street while swinging above a roof");
            if (hitFromRoof) yield return Capture("Bloom-shotgun-rooftop-fire.png");
        }

        private bool TryFindShotFromRoof(Vector2 origin, out Vector2 target)
        {
            var street = game.Arena.Street;
            target = default;
            if (street.Walkable(origin, 0f) || !street.Walkable(origin, 0f, ignoreRoofs: true)) return false;

            const float shotDistance = 4.8f;
            for (int ray = 0; ray < 32; ray++)
            {
                float angle = ray * Mathf.PI / 16f;
                var direction = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
                Vector2 end = origin + direction * shotDistance;
                if (!street.Walkable(end, .4f) || !street.ClearPath(origin, end, ignoreRoofs: true) ||
                    !street.TryFindHouseEdge(origin, end, out float crossing)) continue;

                Vector2 outside = origin + direction * (shotDistance * crossing + .06f);
                if (!street.ClearPath(outside, end)) continue;
                target = end;
                return true;
            }
            return false;
        }

        private void FlyAroundRoof(Vector2 hook, float direction)
        {
            var player = game.Player;
            player.SetTestStreetInput(RoofTangent(player.Position, hook, direction), hook, true);
            player.Step(Tick, game.Arena);
        }

        private static Vector2 RoofTangent(Vector2 position, Vector2 hook, float turn)
        {
            Vector2 radial = (position - hook).normalized;
            return new Vector2(-radial.y, radial.x) * turn;
        }

        private void CheckStreetHooks(int seed)
        {
            game.StartRun(seed);
            var arena = game.Arena;
            var player = game.Player;
            var street = arena.Street;
            int reachable = 0;
            bool distinctOnRotatedFace = false;
            foreach (BloomStreetBuilding building in street.Buildings)
            {
                bool grabbed = false;
                Vector2[] outline = building.Outline;
                for (int i = 0; i < outline.Length; i++)
                {
                    Vector2 edge = outline[(i + 1) % outline.Length] - outline[i];
                    Vector2 normal = new Vector2(-edge.y, edge.x).normalized;
                    int hits = 0;
                    foreach (float t in new[] { .24f, .76f })
                    {
                        Vector2 target = outline[i] + edge * t;
                        Vector2 start = target + normal * .9f;
                        if (!street.Walkable(start, BloomPlayer.Radius) ||
                            !street.ClearPath(start, target + normal * .015f)) continue;
                        player.EnterStop(start, player.MaxHealth, arena.Floor, streetMap: true);
                        Vector2 aim = target - normal * .25f;
                        TickGrapple(Vector2.zero, aim, false);
                        if (CatchRope(target, Vector2.zero, aim: aim) <= 1 ||
                            Vector2.Distance(target, player.CurrentAnchor.Value) > .015f) continue;
                        Vector2 pivot = player.CurrentAnchor.Value;
                        for (int tick = 0; tick < 8; tick++) TickGrapple(Vector2.zero, aim, true);
                        if (player.CurrentAnchor != pivot || !RopeHookPresented(pivot)) continue;
                        grabbed = true;
                        hits++;
                    }
                    distinctOnRotatedFace |= hits == 2 && Mathf.Abs(normal.x * normal.y) > .05f;
                    if (grabbed) break;
                }
                if (grabbed) reachable++;
            }

            Check(reachable == street.Buildings.Length && reachable > 0,
                $"Every house has an edge that catches a hook exactly where it lands ({reachable}/{street.Buildings.Length})");
            Check(distinctOnRotatedFace, "Two throws at different points along one angled facade hold two distinct pivots");

            Vector2[] firstRoof = street.Buildings[0].Outline;
            Vector2 nearFace = Vector2.Lerp(firstRoof[0], firstRoof[1], .5f);
            Vector2 farFace = Vector2.Lerp(firstRoof[2], firstRoof[3], .5f);
            Vector2 across = (farFace - nearFace).normalized;
            Vector2 nearStart = nearFace - across * .025f;
            Vector2 farEnd = farFace + across * .30f;
            Check(street.TryFindHouseEdge(nearStart, farEnd, out float near) &&
                street.TryFindHouseEdge(nearStart, farEnd, out float far, (nearStart, .08f * .08f)) &&
                Vector2.Distance(Vector2.Lerp(nearStart, farEnd, near), nearFace) < .015f &&
                Vector2.Distance(Vector2.Lerp(nearStart, farEnd, far), farFace) < .015f,
                "An airborne throw can pass an edge too close to hold and catch the far face");
        }

        private IEnumerator CheckFreelyAimedRope(int seed)
        {
            game.StartRun(seed);
            var arena = game.Arena;
            var player = game.Player;
            var origin = arena.Spawn;
            if (!FindEmptyShot(origin, 4.6f, out Vector2 direction))
            {
                Check(false, "Town has an unobstructed off-hook shot from the opening street");
                yield break;
            }

            Vector2 aim = origin + direction * 8f;
            TickGrapple(Vector2.zero, aim, false);
            TickGrapple(Vector2.zero, aim, true);
            Vector2 firstTip = player.RopeTipPosition;
            bool airborneTip = player.RopeInFlight && !player.Attached &&
                Vector2.Dot(firstTip - origin, direction) > .12f;
            Vector2 turnedAim = origin + new Vector2(-direction.y, direction.x) * 8f;
            for (int i = 0; i < 5; i++) TickGrapple(Vector2.zero, turnedAim, true);

            Vector2 endpoint = player.RopeTipPosition;
            Vector2 ray = endpoint - origin;
            Check(airborneTip && player.RopeInFlight && !player.Attached &&
                Vector2.Dot(endpoint - firstTip, direction) > 1.2f &&
                Mathf.Abs(direction.x * ray.y - direction.y * ray.x) < .06f,
                "An off-hook throw follows its original mouse ray over several ticks");
            Check(RopeHookPresented(endpoint), "An in-flight grapple shows a separate hook at the visible rope end");
            yield return Capture("Bloom-rope-throw.png", playerZoom: 4.4f);

            TickGrapple(Vector2.zero, turnedAim, false);
            Check(!player.RopeInFlight && !player.Attached && RopeHookPresented(null),
                "Releasing during flight cancels the grapple and hides the hook and rope");

            bool rangeFixture = FindDistantShot(blockedByRoof: false, out Vector2 remote,
                out Vector2 distant, out Vector2 followUp);
            Check(rangeFixture, "Town has a clear line to a hook outside rope range");
            if (rangeFixture)
            {
                player.EnterStop(remote, player.MaxHealth, arena.Floor, streetMap: true);
                TickGrapple(Vector2.zero, distant, false);
                var tooFar = MeasureMiss(remote, distant);
                Check(tooFar.Flew && tooFar.Cleared &&
                    tooFar.Travel >= player.CurrentGrappleRange - 1.1f &&
                    tooFar.Travel <= player.CurrentGrappleRange + .62f && RopeHookPresented(null),
                    "A clear shot travels to maximum range without catching a distant hook");

                bool stayedIdle = true;
                for (int i = 0; i < 55 && stayedIdle; i++)
                {
                    TickGrapple(Vector2.zero, followUp, true);
                    stayedIdle = !player.RopeInFlight && !player.Attached;
                }
                TickGrapple(Vector2.zero, followUp, false);
                TickGrapple(Vector2.zero, followUp, true);
                Check(stayedIdle && (player.RopeInFlight || player.Attached),
                    "A missed shot stays idle while held and a new press throws again");
            }

            bool roofFixture = FindDistantShot(blockedByRoof: true, out Vector2 behindRoof,
                out Vector2 screened, out _);
            Check(roofFixture, "Town has an in-range hook screened by a house");
            if (roofFixture)
            {
                player.EnterStop(behindRoof, player.MaxHealth, arena.Floor, streetMap: true);
                TickGrapple(Vector2.zero, screened, false);
                bool foundFace = arena.Street.TryFindHouseEdge(behindRoof, screened, out float contact);
                Vector2 firstFace = Vector2.Lerp(behindRoof, screened, contact);
                bool caughtFirst = foundFace && CatchRope(firstFace, Vector2.zero, aim: screened) > 1;
                Check(caughtFirst && Vector2.Distance(player.CurrentAnchor.Value, firstFace) < .015f &&
                    Vector2.Distance(screened, firstFace) > .45f,
                    "A throw through a house catches its near edge ahead of the screened target");
                TickGrapple(Vector2.zero, screened, false);
            }
        }

        private void CheckHookDamage(int seed)
        {
            game.StartRun(seed);
            var combat = game.Combat;
            var player = game.Player;
            var arena = game.Arena;
            Vector2 start = arena.Spawn;
            int hits = 0;
            combat.SuppressAutomaticAttacksForTest = true;
            combat.Cue += CountHit;

            void CountHit(BloomCue cue)
            {
                if (cue == BloomCue.Hit) hits++;
            }

            if (FindEmptyShot(start, 4.6f, out Vector2 direction))
            {
                Vector2 aim = start + direction * 6f;
                combat.AddTestRiser(start + direction * 2.4f);
                combat.AddTestRiser(start + direction * 3.8f);

                TickGrapple(Vector2.zero, aim, true, advanceRun: true);
                TickGrapple(Vector2.zero, aim, false, advanceRun: true);
                for (int i = 0; i < 12; i++) TickGrapple(Vector2.zero, aim, false, advanceRun: true);
                Check(hits == 0 && combat.Kills == 0, "Releasing the hook early prevents a distant hit");

                for (int i = 0; i < 14; i++) TickGrapple(Vector2.zero, aim, true, advanceRun: true);
                Check(hits == 1 && combat.Kills == 0 && combat.EnemyCount == 2 && !combat.MeleeActive,
                    "One town throw chips only the first enemy and leaves melee idle");
                Check(combat.Experience == 0 && combat.ExperiencePops.Count == 0,
                    "A nonlethal hook strike does not award experience");

                TickGrapple(Vector2.zero, aim, false, advanceRun: true);
                for (int i = 0; i < 14; i++) TickGrapple(Vector2.zero, aim, true, advanceRun: true);
                Check(hits == 2 && combat.Kills == 0 && combat.EnemyCount == 2 && combat.TestEnemyHealth(0) == 1,
                    "A second hook throw leaves the first zombie with one health");
                Vector2 firstEnemyBeforeKill = combat.NearestEnemyPosition ?? start + direction * 2.4f;
                TickGrapple(Vector2.zero, aim, false, advanceRun: true);
                for (int i = 0; i < 14; i++) TickGrapple(Vector2.zero, aim, true, advanceRun: true);
                Check(hits == 2 && combat.Kills == 1 && combat.Experience == 1 && combat.EnemyCount == 1,
                    "A third throw finishes the same zombie and awards the usual experience");
                var pops = combat.ExperiencePops;
                Check(pops.Count == 1 && pops[0].Amount == 1 && pops[0].Life > 0f &&
                    Vector2.Distance(pops[0].Position, firstEnemyBeforeKill) < .7f,
                    "A hook kill shows its awarded experience at the enemy's position");
            }
            else
            {
                Check(false, "Town has an unobstructed line for the hook damage checks");
            }

            game.StartSideTest(seed);
            Vector2 anchor = arena.Anchors[0];
            player.EnterStop(anchor - Vector2.up * 3.2f, player.MaxHealth, arena.Floor);
            combat.AddTestRiser(anchor - Vector2.up * .10f);
            hits = 0;
            bool hitOnLatch = false;
            for (int i = 0; i < 12; i++)
            {
                int before = hits;
                TickGrapple(Vector2.zero, anchor, true, advanceRun: true);
                if (player.CurrentAnchor == anchor)
                {
                    hitOnLatch = hits == before + 1;
                    break;
                }
            }
            Check(hitOnLatch && hits == 1 && combat.Kills == 0 && !combat.MeleeActive,
                "The side-view hook can hit an enemy and catch an anchor on the same tick");
            for (int i = 0; i < 8; i++) TickGrapple(Vector2.zero, anchor, true, advanceRun: true);
            Check(hits == 1 && combat.Kills == 0 && player.CurrentAnchor == anchor,
                "An attached hook and the rope do not keep dealing damage");
            combat.Cue -= CountHit;
            combat.SuppressAutomaticAttacksForTest = false;
        }

        private void CheckHiddenSpawns(int seed)
        {
            var view = game.View;
            var player = game.Player;
            var combat = game.Combat;
            var arena = game.Arena;
            view.aspect = 21f / 9f;
            game.StartRun(seed);
            float townZoom = view.orthographicSize;
            view.orthographicSize = 100f;
            for (int i = 0; i < 400; i++) StepStreet(Vector2.zero, player.Position);
            Check(combat.EnemyCount == 0, "Spawning waits while the entire town is on camera");
            view.orthographicSize = townZoom;
            for (int i = 0; i < 240 && combat.EnemyCount == 0; i++) StepStreet(Vector2.zero, player.Position);
            Check(combat.EnemyCount > 0 && EnemyArtIsOffCamera(),
                "Town enemies spawn outside the ultrawide camera after a failed attempt");

            view.aspect = 16f / 9f;
            game.StartSideTest(seed);
            for (int i = 0; i < 240 && combat.EnemyCount == 0; i++) Step(0f, player.Position);
            Check(combat.EnemyCount == 1 && EnemyArtIsOffCamera(), "Side-view enemies spawn outside the camera");

            game.StartSideTest(seed, BloomStopKind.Warden);
            for (int i = 0; i < 360 && !combat.BossActive; i++) Step(0f, player.Position);
            Check(combat.BossActive && EnemyArtIsOffCamera(), "The Warden enters from outside the camera");
            if (combat.BossPosition is Vector2 original)
            {
                float farSide = original.x < 0f ? arena.Right - 1f : arena.Left + 1f;
                player.EnterStop(new Vector2(farSide, player.Position.y), player.MaxHealth, arena.Floor);
                game.UpdateCamera(1f);
                for (int i = 0; i < 230 && combat.BossPosition == original; i++) Step(0f, player.Position);
                Check(combat.BossPosition is Vector2 next && Mathf.Abs(next.x - original.x) > 12f && EnemyArtIsOffCamera(),
                    "The Warden returns outside the camera when it gets too far away");
            }
            view.ResetAspect();
        }

        private IEnumerator CheckDrones(int seed)
        {
            game.StartRun(seed);
            var player = game.Player;
            var combat = game.Combat;
            combat.SuppressAutomaticAttacksForTest = true;
            bool sawRanged = false, sawRush = false;
            bool rangedOffscreen = false, rushOffscreen = false;
            for (int i = 0; i < 3000 && !(sawRanged && sawRush) && game.State == BloomGame.Phase.Playing; i++)
            {
                StepStreet(Vector2.zero, player.Position + Vector2.right);
                player.Restore(player.MaxHealth);
                if (!sawRanged && combat.DroneCount > 0)
                {
                    game.UpdateCamera(0f);
                    var ranged = DroneVisual("Ranged Drone");
                    if (ranged != null)
                    {
                        sawRanged = true;
                        rangedOffscreen = ArtIsOffCamera(ranged);
                    }
                }
                if (!sawRush && combat.ExplosiveDroneCount > 0)
                {
                    game.UpdateCamera(0f);
                    var rush = DroneVisual("Explosive Drone");
                    if (rush != null)
                    {
                        sawRush = true;
                        rushOffscreen = ArtIsOffCamera(rush);
                    }
                }
            }
            combat.SuppressAutomaticAttacksForTest = false;
            Check(sawRanged && rangedOffscreen && sawRush && rushOffscreen,
                "Both drone variants enter Crosswind naturally from outside the camera");

            yield return CheckRangedDrone(seed);
            yield return CheckRushDrone(seed);
        }

        private IEnumerator CheckZombieDeath(int seed)
        {
            game.StartRun(seed);
            var player = game.Player;
            var combat = game.Combat;
            Vector2 position = game.Arena.Spawn + Vector2.right * 2f;
            combat.AddTestRiser(position);
            game.UpdateCamera(0f);
            combat.DefeatTestEnemy(0);
            game.UpdateCamera(0f);
            SpriteRenderer corpse = VisibleFrame(game.Theme.RiserDeathFrames);
            Sprite first = corpse == null ? null : corpse.sprite;
            Check(combat.EnemyCount == 0 && combat.Kills == 1 && combat.TestZombieDeathCount == 1 &&
                first != null && first == game.Theme.RiserDeathFrames[0],
                "A defeated zombie stops fighting and presents its first themed death pose");
            for (int i = 0; i < 24; i++) StepStreet(Vector2.zero, player.Position + Vector2.right);
            game.UpdateCamera(0f);
            bool advanced = SpriteIsVisible(corpse) && corpse.sprite != first &&
                Array.IndexOf(game.Theme.RiserDeathFrames, corpse.sprite) > 0;
            Check(advanced, "The visible zombie corpse progresses through its death frames");
            yield return Capture("Bloom-zombie-death.png", playerZoom: 4.5f);
            for (int i = 0; i < 49; i++) StepStreet(Vector2.zero, player.Position + Vector2.right);
            game.UpdateCamera(0f);
            Check(combat.TestZombieDeathCount == 0 && VisibleFrame(game.Theme.RiserDeathFrames) == null,
                "The zombie death clears its sprite after finishing");
        }

        private SpriteRenderer VisibleFrame(Sprite[] frames)
        {
            if (frames == null || frames.Length == 0) return null;
            foreach (var renderer in game.GetComponentsInChildren<SpriteRenderer>())
                if (renderer.enabled && renderer.sprite != null && Array.IndexOf(frames, renderer.sprite) >= 0)
                    return renderer;
            return null;
        }

        private IEnumerator CheckRangedDrone(int seed)
        {
            game.StartRun(seed);
            var player = game.Player;
            var arena = game.Arena;
            var combat = game.Combat;
            bool hasCover = FindDroneCover(out Vector2 cover, out Vector2 acrossRoof);
            Check(hasCover, "Crosswind provides opposing positions sheltered by a rooftop");
            if (hasCover)
            {
                player.EnterStop(cover, player.MaxHealth, arena.Floor, streetMap: true);
                combat.AddTestDrone(acrossRoof);
                game.UpdateCamera(0f);
                var idle = VisibleDroneSprite("Ranged Drone");
                Sprite firstFrame = idle != null ? idle.sprite : null;
                bool rotorMoved = false;
                bool stayedCovered = true;
                for (int i = 0; i < 18 && combat.DroneCount > 0; i++)
                {
                    StepStreet(Vector2.zero, acrossRoof);
                    game.UpdateCamera(0f);
                    stayedCovered &= !combat.TestDroneHasSight(0) && !combat.TestDroneWindingUp(0) &&
                        combat.EnemyProjectileCount == 0;
                    rotorMoved |= idle != null && idle.sprite != null && idle.sprite != firstFrame;
                }
                Check(stayedCovered && combat.DroneCount == 1 && player.Health == player.MaxHealth,
                    "The tracking drone cannot acquire or shoot through the house roof");
                Check(idle != null && firstFrame != null && rotorMoved, "The idle tracking drone visibly animates its rotors");
                yield return Capture("Bloom-ranged-drone-idle.png");
            }

            game.StartRun(seed);
            const float distance = 6.5f;
            bool hasLane = FindDroneLane(distance, out Vector2 start, out Vector2 direction);
            Check(hasLane, "Crosswind provides a clear lane for a tracking drone to attack from range");
            if (!hasLane) yield break;
            player.EnterStop(start, player.MaxHealth, arena.Floor, streetMap: true);
            combat.AddTestDrone(start + direction * distance);
            for (int i = 0; i < 24 && !combat.TestDroneWindingUp(0); i++)
                StepStreet(Vector2.zero, player.Position + Vector2.right);
            bool windingUp = combat.TestDroneWindingUp(0);
            Vector2 firstAim = combat.TestDroneDirection(0);
            Vector2 lateral = new Vector2(-direction.y, direction.x);
            if (!arena.Street.Walkable(player.Position + lateral, BloomPlayer.Radius)) lateral = -lateral;
            for (int i = 0; i < 20; i++) StepStreet(lateral, start - direction);
            Vector2 trackedAim = combat.TestDroneDirection(0);
            Vector2 toPlayer = player.Position - combat.TestDronePosition(0);
            Check(windingUp && combat.TestDroneWindingUp(0) && Vector2.Dot(firstAim, trackedAim) < .9998f &&
                Vector2.Dot(trackedAim, toPlayer.normalized) > .98f && toPlayer.magnitude > combat.MeleeReach + 1f,
                "The ranged drone tracks a moving player during windup while staying beyond hammer reach");
            yield return Capture("Bloom-ranged-drone-warning.png");

            for (int i = 0; i < 120 && combat.EnemyProjectileCount == 0; i++)
                StepStreet(Vector2.zero, start - direction);
            game.UpdateCamera(0f);
            Check(combat.EnemyProjectileCount > 0 && DroneEffectVisible("Ranged Drone", "Drone Attack"),
                "The tracking drone fires a ranged projectile and displays its attack animation");
            yield return Capture("Bloom-ranged-drone-attack.png");
        }

        private IEnumerator CheckRushDrone(int seed)
        {
            game.StartRun(seed);
            var player = game.Player;
            var arena = game.Arena;
            var combat = game.Combat;
            bool hasLane = FindDroneLane(6.5f, out Vector2 droneSite, out Vector2 direction);
            Check(hasLane, "Crosswind provides a street for testing the rush drone's blast and escape");
            if (!hasLane) yield break;

            Vector2 standingSite = droneSite + direction * 1.65f;
            Vector2 escape = droneSite + direction * 6.5f;
            player.EnterStop(standingSite, player.MaxHealth, arena.Floor, streetMap: true);
            combat.SuppressAutomaticAttacksForTest = true;
            combat.AddTestDrone(droneSite, explosive: true);
            for (int i = 0; i < 35 && !combat.TestDroneWindingUp(0); i++) StepStreet(Vector2.zero, droneSite);
            game.UpdateCamera(0f);
            Check(combat.TestDroneWindingUp(0) && player.Health == player.MaxHealth &&
                DroneEffectVisible("Explosive Drone", "Drone Warning"),
                "The rush drone visibly warns before detonating");
            yield return Capture("Bloom-explosive-drone-warning.png", playerZoom: 4.5f);

            float fuseStart = game.Elapsed;
            for (int i = 0; i < 130 && combat.ExplosiveDroneCount > 0; i++) StepStreet(Vector2.zero, droneSite);
            Check(combat.ExplosiveDroneCount == 0 && game.Elapsed - fuseStart > .45f && player.Health == player.MaxHealth - 2,
                "A completed rush fuse deals area damage to the player standing near the drone");
            Check(combat.Kills == 0 && combat.ExperiencePops.Count == 0 && game.Fuel.Count == 0,
                "A self-detonating drone awards neither kills, XP, nor fuel");
            game.UpdateCamera(0f);
            SpriteRenderer fire = VisibleFrame(game.Theme.DroneFireExplosionFrames);
            Sprite firstFire = fire == null ? null : fire.sprite;
            Check(firstFire != null && firstFire == game.Theme.DroneFireExplosionFrames[0],
                "A self-detonating drone starts the separate pixel fire animation");
            yield return Capture("Bloom-explosive-drone-blast.png", playerZoom: 4.5f);
            int fireFrameTicks = Mathf.CeilToInt(BloomDroneVisual.DeathDuration / (4f * Tick)) + 1;
            for (int i = 0; i < fireFrameTicks; i++) StepStreet(Vector2.zero, droneSite);
            game.UpdateCamera(0f);
            Check(SpriteIsVisible(fire) && fire.sprite != firstFire &&
                Array.IndexOf(game.Theme.DroneFireExplosionFrames, fire.sprite) > 0,
                "The visible drone fire advances to another explosion frame");

            game.StartRun(seed);
            player.EnterStop(standingSite, player.MaxHealth, arena.Floor, streetMap: true);
            combat.AddTestDrone(droneSite, explosive: true);
            for (int i = 0; i < 35 && !combat.TestDroneWindingUp(0); i++) StepStreet(Vector2.zero, droneSite);
            bool warnedBeforeEscape = combat.TestDroneWindingUp(0);
            Vector2 lastDronePosition = combat.TestDronePosition(0);
            StepStreet(direction, escape, dash: true);
            for (int i = 0; i < 130 && combat.ExplosiveDroneCount > 0; i++)
            {
                lastDronePosition = combat.TestDronePosition(0);
                StepStreet(direction, escape);
            }
            Check(warnedBeforeEscape && combat.ExplosiveDroneCount == 0 && player.Health == player.MaxHealth &&
                Vector2.Distance(player.Position, lastDronePosition) > 2.6f,
                "Dashing away during the warning clears the blast radius without damage");
            combat.SuppressAutomaticAttacksForTest = false;

            game.StartRun(seed);
            bool packed = PackTestShotgun();
            Check(packed, "The player can equip a shotgun to defeat a rush drone before detonation");
            if (!packed) yield break;
            player.EnterStop(standingSite, player.MaxHealth, arena.Floor, streetMap: true);
            combat.AddTestDrone(droneSite, explosive: true);
            StepStreet(Vector2.zero, droneSite, shotgun: true);
            game.UpdateCamera(0f);
            var wreck = VisibleDroneSprite("Explosive Drone");
            Sprite firstDeath = wreck != null ? wreck.sprite : null;
            Check(combat.Kills == 1 && combat.ExplosiveDroneCount == 0 && combat.ExperiencePops.Count == 1 &&
                combat.TestDroneDeathCount == 1 && firstDeath != null && firstDeath.name.Contains("Death"),
                "A player-defeated drone awards XP and presents its first death frame");
            yield return Capture("Bloom-explosive-drone-death.png", playerZoom: 4.5f);

            int wreckFrameTicks = Mathf.CeilToInt(BloomDroneVisual.DeathDuration / (2f * Tick)) + 1;
            for (int i = 0; i < wreckFrameTicks; i++) StepStreet(Vector2.zero, droneSite);
            game.UpdateCamera(0f);
            bool secondFrame = wreck != null && wreck.enabled && wreck.sprite != null &&
                wreck.sprite != firstDeath && wreck.sprite.name.Contains("Death");
            for (int i = 0; i < wreckFrameTicks; i++) StepStreet(Vector2.zero, droneSite);
            game.UpdateCamera(0f);
            Check(secondFrame && combat.TestDroneDeathCount == 0 && VisibleDroneSprite("Explosive Drone") == null,
                "The drone death animation advances and then clears its sprite");
        }

        private bool FindDroneLane(float distance, out Vector2 start, out Vector2 direction, float clearance = 0f)
        {
            var arena = game.Arena;
            var starts = new List<Vector2> { arena.Spawn };
            starts.AddRange(arena.SupplySites);
            foreach (var candidate in starts)
            {
                if (!FindEmptyShot(candidate, distance, out direction, clearance) ||
                    !arena.Street.Walkable(candidate + direction * 1.65f, BloomPlayer.Radius) ||
                    !arena.Street.Walkable(candidate + direction * distance, .5f)) continue;
                Vector2 side = new Vector2(-direction.y, direction.x);
                if (!arena.Street.Walkable(candidate + side, BloomPlayer.Radius) &&
                    !arena.Street.Walkable(candidate - side, BloomPlayer.Radius)) continue;

                start = candidate;
                return true;
            }
            start = direction = default;
            return false;
        }

        private bool FindDroneCover(out Vector2 player, out Vector2 drone)
        {
            var street = game.Arena.Street;
            foreach (var roof in street.Buildings)
            {
                Vector2 edge = roof.Outline[1] - roof.Outline[0];
                Vector2 outside = new Vector2(-edge.y, edge.x).normalized;
                Vector2 face = roof.Outline[0] + edge * .5f;
                Vector2 near = face + outside * 1.3f;
                if (!street.Walkable(near, BloomPlayer.Radius)) continue;
                for (float depth = 2f; depth <= 6f; depth += .25f)
                {
                    Vector2 far = face - outside * depth;
                    if (!street.Walkable(far, .85f) || street.ClearPath(near, far)) continue;
                    player = near;
                    drone = far;
                    return true;
                }
            }
            player = drone = default;
            return false;
        }

        private Transform DroneVisual(string kind) => VisibleDroneSprite(kind)?.transform.parent;

        private bool DroneEffectVisible(string kind, string effect)
        {
            var renderer = DroneVisual(kind)?.Find(effect)?.GetComponent<Renderer>();
            return renderer != null && renderer.enabled && renderer.gameObject.activeInHierarchy;
        }

        private SpriteRenderer VisibleDroneSprite(string kind)
        {
            foreach (var sprite in game.GetComponentsInChildren<SpriteRenderer>())
                if (sprite.enabled && sprite.sprite != null && sprite.name == "Drone Sprite" &&
                    sprite.transform.parent?.name == kind) return sprite;
            return null;
        }

        private IEnumerator CheckShotgun(int seed)
        {
            game.StartRun(seed);
            var arena = game.Arena;
            var player = game.Player;
            var gear = game.Gear;
            var combat = game.Combat;
            gear.BuildTestCases(BloomItem.Shotgun, BloomItem.Shotgun);
            int index = FindGearCase(BloomItem.Shotgun);
            Check(index >= 0 && gear.MainHand == BloomItem.Hammer && gear.OffHand == null,
                "Crosswind starts with a main-hand hammer and an empty off hand");
            if (index < 0) yield break;

            Vector2 site = gear.PositionAt(index);
            player.EnterStop(site, player.MaxHealth, arena.Floor, streetMap: true);
            OpenAndUse(site);
            Check(gear.OwnedRank(BloomItem.Shotgun) == 1 && gear.MainHand == BloomItem.Hammer && gear.OffHand == null,
                "Taking the shotgun stores it in the stash without switching the equipped weapon");
            StepStreet(Vector2.zero, site + Vector2.right, shotgun: true);
            Check(combat.ShotgunReady && !combat.ShotgunActive,
                "The dedicated trigger leaves a stashed shotgun idle");
            game.OpenInventory();
            bool lifted = game.BeginPacking(BloomItem.Shotgun);
            game.FocusInventoryCell(Vector2Int.zero);
            yield return Capture("Bloom-shotgun-horizontal-preview.png");
            game.FocusInventoryCell(new Vector2Int(2, 0));
            yield return Capture("Bloom-shotgun-edge-preview.png");
            game.RotateInventoryPlacement();
            var vertical = new Vector2Int(2, 1);
            Check(lifted && game.DropInventoryAt(vertical) && gear.MainHand == BloomItem.Shotgun &&
                gear.OffHand == BloomItem.Shotgun && !gear.HasHammer &&
                gear.HandCost(BloomItem.Hammer) == 1 && gear.HandCost(BloomItem.Shotgun) == 2 &&
                gear.ShotgunRank == 1 && gear.Footprint(BloomItem.Shotgun, 0).Count == 2,
                "Packing the shotgun takes both hands and puts away the one-handed hammer");
            Check(gear.TryGetPlacement(BloomItem.Shotgun, out Vector2Int at, out int rotation) &&
                at == vertical && rotation == 1,
                "The shotgun rotates and packs vertically into two slots");
            yield return Capture("Bloom-shotgun-inventory.png");
            game.CloseInventory();

            const float targetDistance = 4.8f;
            Vector2 start = arena.Spawn;
            bool openLane = FindEmptyShot(start, targetDistance, out Vector2 direction);
            Check(openLane, "Crosswind provides an unobstructed test lane for the shotgun");
            if (!openLane) yield break;
            player.EnterStop(start, player.MaxHealth, arena.Floor, streetMap: true);
            Vector2 target = start + direction * targetDistance;
            StepStreet(Vector2.zero, target);
            game.UpdateCamera(0f);
            SpriteRenderer shotgunArt = VisibleWeapon(BloomItem.Shotgun);
            Check(shotgunArt != null && VisibleWeapon(BloomItem.Hammer) == null,
                "Packing the two-handed shotgun shows it in the world and hides the hammer");
            Check(VisibleWeaponGrips() == 2, "The two-handed shotgun shows both gripping hands");
            bool alignedWithAim = shotgunArt != null && Vector2.Dot(shotgunArt.transform.right, player.Aim) > .99f;
            StepStreet(Vector2.zero, start - direction * targetDistance);
            game.UpdateCamera(0f);
            Check(alignedWithAim && shotgunArt != null && Vector2.Dot(shotgunArt.transform.right, player.Aim) > .99f,
                "The carried shotgun turns to follow opposite aim directions before firing");
            StepStreet(Vector2.zero, target);
            yield return Capture("Bloom-equipped-shotgun.png", playerZoom: 2.3f);

            combat.AddTestRiser(target);
            int kills = combat.Kills;
            StepStreet(Vector2.zero, target, melee: true);
            Check(combat.ShotgunActive && !combat.ShotgunReady && combat.Kills == kills + 1 &&
                combat.ExperiencePops.Count > 0 && !combat.MeleeActive && !combat.PlayerSwung,
                "The primary attack fires the equipped shotgun and kills beyond hammer range");
            yield return Capture("Bloom-shotgun-fire.png");

            combat.AddTestRiser(target);
            int victim = combat.EnemyCount - 1;
            int priorHealth = combat.TestEnemyHealth(victim);
            StepStreet(Vector2.zero, target, melee: true);
            Check(combat.TestEnemyHealth(victim) == priorHealth,
                "A second primary attack press cannot shoot during shotgun recovery");

            combat.DefeatTestEnemy(victim);
            int waitingAmmo = combat.ShotgunAmmo;
            for (int i = 0; i < 180 && !combat.ShotgunReady; i++) StepStreet(Vector2.zero, target);
            for (int i = 0; i < 8; i++) StepStreet(Vector2.zero, target);
            Check(combat.ShotgunReady && !combat.ShotgunActive && combat.ShotgunAmmo == waitingAmmo,
                "Shotgun recovery ends without a follow-up shot when there is no target");
            StepStreet(Vector2.zero, target, shotgun: true);
            Check(combat.ShotgunActive && !combat.ShotgunReady && !combat.MeleeActive && !combat.PlayerSwung,
                "The dedicated manual shotgun press can fire without a target after recovery");

            combat.BeginStop(arena.Seed, 0, arena.Kind);
            for (int i = 0; i < 240 && !combat.ShotgunReady; i++) StepStreet(Vector2.zero, target);
            int ammoBeforeCover = combat.ShotgunAmmo;
            bool checkedCover = false;
            foreach (var building in arena.Street.Buildings)
            {
                Vector2 edge = building.Outline[1] - building.Outline[0];
                Vector2 normal = new Vector2(-edge.y, edge.x).normalized;
                Vector2 face = building.Outline[0] + edge * .5f;
                Vector2 approach = face + normal * 1.05f;
                if (!arena.Street.Walkable(approach, BloomPlayer.Radius)) continue;
                float depth = .95f;
                Vector2 behind = face - normal * depth;
                while (depth < BloomCombat.ShotgunRange - 1.3f && !arena.Street.Walkable(behind, .4f))
                {
                    depth += .25f;
                    behind = face - normal * depth;
                }
                if (!arena.Street.Walkable(behind, .4f) || Vector2.Distance(approach, behind) >= BloomCombat.ShotgunRange ||
                    arena.ClearPath(approach, behind)) continue;
                player.EnterStop(approach, player.MaxHealth, arena.Floor, streetMap: true);
                combat.AddTestRiser(behind);
                int screened = combat.EnemyCount - 1;
                int screenedHealth = combat.TestEnemyHealth(screened);
                StepStreet(Vector2.zero, behind);
                Check(combat.ShotgunReady && !combat.ShotgunActive && combat.ShotgunAmmo == ammoBeforeCover &&
                    combat.TestEnemyHealth(screened) == screenedHealth,
                    "The automatic shotgun skips an enemy protected by a house");
                StepStreet(Vector2.zero, behind, shotgun: true);
                checkedCover = combat.ShotgunActive && combat.ShotgunAmmo == ammoBeforeCover - 1 &&
                    combat.TestEnemyHealth(screened) == screenedHealth;
                break;
            }
            Check(checkedCover, "Buildings block shotgun pellets and protect a target in cover");

            game.OpenInventory();
            bool stashed = game.BeginPacking(BloomItem.Shotgun) && game.StashHeldItem();
            game.CloseInventory();
            for (int i = 0; i < 180 && !combat.ShotgunReady; i++) StepStreet(Vector2.zero, target);
            StepStreet(Vector2.zero, target, shotgun: true);
            Check(stashed && gear.MainHand == BloomItem.Hammer && gear.OffHand == null &&
                combat.ShotgunReady && !combat.ShotgunActive, "Stashing the shotgun lowers it and returns the hammer");
            game.UpdateCamera(0f);
            Check(VisibleWeapon(BloomItem.Hammer) != null && VisibleWeapon(BloomItem.Shotgun) == null,
                "Stashing the shotgun restores the visible hammer on the player");
            StepStreet(Vector2.zero, target, melee: true);
            Check(combat.MeleeActive, "The hammer can attack again after the shotgun is stashed");
            int upgrade = FindGearCase(BloomItem.Shotgun, excluded: index);
            Check(upgrade >= 0, "Crosswind has a separate case for the shotgun upgrade");
            if (upgrade < 0) yield break;

            Vector2 upgradeSite = gear.PositionAt(upgrade);
            player.EnterStop(upgradeSite, player.Health, arena.Floor, streetMap: true);
            OpenAndUse(upgradeSite);
            Check(gear.OwnedRank(BloomItem.Shotgun) == 2 && gear.HasHammer,
                "Scavenging a second shotgun upgrades the stashed weapon to Rank II");
        }

        private IEnumerator CheckAutomaticShotgun(int seed)
        {
            game.StartRun(seed);
            var player = game.Player;
            var arena = game.Arena;
            var combat = game.Combat;
            const float targetDistance = 4.8f;
            bool packed = PackTestShotgun();
            bool openLane = FindEmptyShot(arena.Spawn, targetDistance, out Vector2 direction);
            Check(packed && openLane, "Crosswind provides an equipped shotgun and a clear test lane");
            if (!packed || !openLane) yield break;

            Vector2 start = arena.Spawn;
            Vector2 target = start + direction * targetDistance;
            Vector2 aimAway = start - direction * targetDistance;
            player.EnterStop(start, player.MaxHealth, arena.Floor, streetMap: true);
            float previousZoom = game.View.orthographicSize;
            game.View.orthographicSize = 100f; // Keep off-screen spawns out of the magazine fixture.
            for (int i = 0; i < 35; i++) StepStreet(Vector2.zero, aimAway);
            Check(combat.ShotgunCapacity == 2 && combat.ShotgunAmmo == 2 && combat.ShotgunReady &&
                !combat.ShotgunActive && !combat.ShotgunReloading,
                "The automatic shotgun starts full and saves every shell when there is no target");

            game.UpdateCamera(0f);
            SpriteRenderer shotgun = VisibleWeapon(BloomItem.Shotgun);
            SpriteRenderer muzzle = game.transform.Find("Bloom World/Player/Shotgun Muzzle Flash")?.GetComponent<SpriteRenderer>();
            Sprite[] flash = game.Theme.ShotgunMuzzleFrames;
            bool assignedFlash = flash is { Length: 3 } && Array.TrueForAll(flash,
                frame => frame != null && frame.texture.filterMode == FilterMode.Point);
            Check(assignedFlash && muzzle != null && !muzzle.enabled,
                "The themed muzzle flash starts hidden and uses three point-filtered sprites");
            float idleReach = shotgun != null ? shotgun.transform.localPosition.magnitude : 0f;
            bool countedRounds = true;
            bool respectedCooldown = true;
            float previousShot = 0f;
            for (int round = 0; round < combat.ShotgunCapacity; round++)
            {
                for (int i = 0; i < 110 && !combat.ShotgunReady; i++) StepStreet(Vector2.zero, aimAway);
                if (!combat.ShotgunReady)
                {
                    countedRounds = false;
                    break;
                }

                combat.AddTestRiser(target);
                StepStreet(Vector2.zero, aimAway);
                countedRounds &= combat.ShotgunActive && combat.ShotgunAmmo == combat.ShotgunCapacity - round - 1 &&
                    combat.Kills == round + 1 && Vector2.Dot(combat.ShotgunDirection, direction) > .99f;
                if (round > 0)
                    respectedCooldown &= game.Elapsed - previousShot >= .75f && game.Elapsed - previousShot < .80f;
                previousShot = game.Elapsed;
                if (round == 0)
                {
                    game.UpdateCamera(0f);
                    Check(Vector2.Dot(player.Aim, direction) < -.99f && !combat.MeleeActive && combat.ShotgunRecoil > .8f &&
                        shotgun != null && shotgun.transform.localPosition.magnitude < idleReach - .20f,
                        "The shotgun aims beyond hammer range and visually recoils without an attack press");
                    Check(assignedFlash && muzzle != null && shotgun != null && muzzle.enabled && muzzle.sprite == flash[0] &&
                        muzzle.sortingOrder > shotgun.sortingOrder,
                        "The themed muzzle flash appears over the carried shotgun when it fires");
                    Vector2? firingMuzzle = player.RangedMuzzlePosition;
                    Check(firingMuzzle.HasValue && combat.ShotgunPelletOriginForTest == firingMuzzle &&
                        muzzle != null && Vector2.Distance(muzzle.transform.position, firingMuzzle.Value) < .01f,
                        "Shotgun pellets and the flash originate at the visible barrel");
                    Check(shotgun != null && firingMuzzle.HasValue && MuzzleAlignedToBarrel(shotgun, firingMuzzle.Value),
                        "The firing point meets the front edge of the painted shotgun barrel");
                    yield return Capture("Bloom-shotgun-auto-fire.png", playerZoom: 2.3f);
                    for (int i = 0; i < 8; i++) StepStreet(Vector2.zero, aimAway);
                    game.UpdateCamera(0f);
                    Check(assignedFlash && muzzle != null && muzzle.enabled && muzzle.sprite != flash[0] &&
                        Array.IndexOf(flash, muzzle.sprite) > 0,
                        "The muzzle flash advances through its themed sprite frames during recoil");
                    Check(shotgun != null && muzzle != null && Vector2.Dot(shotgun.transform.right, combat.ShotgunDirection) > .96f &&
                        Vector2.Dot(muzzle.transform.right, shotgun.transform.right) > .99f,
                        "The shotgun and flash keep facing the shot throughout the flash animation");
                    Check(combat.ShotgunPelletOriginForTest == firingMuzzle && firingMuzzle.HasValue &&
                        HasVisibleShotgunSpread(firingMuzzle.Value, combat.ShotgunDirection),
                        "Short separate pellets spread away from the fixed firing point as the gun moves");
                    yield return Capture("Bloom-shotgun-pellet-spread.png", playerZoom: 4.5f);
                }
            }

            Check(countedRounds && respectedCooldown && combat.ShotgunAmmo == 0 && combat.ShotgunReloading,
                "Two automatic shots each spend one shell, respect the interval, and then start reload");

            float reloadStart = game.Elapsed;
            bool checkedReloadPose = false;
            for (int i = 0; i < 240 && combat.ShotgunReloading; i++)
            {
                StepStreet(Vector2.zero, aimAway);
                if (!checkedReloadPose && combat.ShotgunReloadProgress >= .5f && combat.ShotgunReloading)
                {
                    checkedReloadPose = true;
                    game.UpdateCamera(0f);
                    Check(combat.ShotgunAmmo == 0 && !combat.ShotgunReady && !combat.ShotgunActive &&
                        shotgun != null && shotgun.transform.localPosition.magnitude < idleReach - .12f,
                        "The empty shotgun lowers during reload and stays unable to fire");
                    Check(muzzle != null && !muzzle.enabled, "The muzzle flash stays hidden during reload");
                    yield return Capture("Bloom-shotgun-reload.png", playerZoom: 2.3f);
                }
            }

            game.UpdateCamera(0f);
            float reloadDuration = game.Elapsed - reloadStart;
            Check(checkedReloadPose && reloadDuration >= 1.69f && reloadDuration <= 1.73f &&
                combat.ShotgunAmmo == combat.ShotgunCapacity && combat.ShotgunReady && !combat.ShotgunReloading &&
                shotgun != null && Vector2.Dot(shotgun.transform.right, player.Aim) > .99f,
                "The shotgun automatically refills and returns to its idle aim after reloading");
            int kills = combat.Kills;
            combat.AddTestRiser(target);
            StepStreet(Vector2.zero, aimAway);
            Check(combat.Kills == kills + 1 && combat.ShotgunAmmo == combat.ShotgunCapacity - 1 && combat.ShotgunActive,
                "Another nearby enemy triggers a new automatic shot after refill");
            game.View.orthographicSize = previousZoom;
        }

        private bool HasVisibleShotgunSpread(Vector2 origin, Vector2 direction)
        {
            var effects = game.transform.Find("Bloom World/Combat effects");
            int visible = 0;
            float minAngle = float.PositiveInfinity, maxAngle = float.NegativeInfinity;
            for (int i = 1; i <= 5; i++)
            {
                var pellet = effects?.Find("Shotgun pellet " + i);
                var renderer = pellet?.GetComponent<MeshRenderer>();
                if (renderer == null || !renderer.enabled || !renderer.gameObject.activeInHierarchy) continue;
                if (pellet.localScale.x < .02f || pellet.localScale.x > .29f ||
                    Vector2.Dot((Vector2)pellet.position - origin, direction) <= .05f) return false;

                visible++;
                float angle = Vector2.SignedAngle(direction, pellet.right);
                minAngle = Mathf.Min(minAngle, angle);
                maxAngle = Mathf.Max(maxAngle, angle);
            }
            return visible >= 3 && maxAngle - minAngle >= 10f;
        }

        private bool EnemyArtIsOffCamera()
        {
            game.Combat.Render();
            return ArtIsOffCamera(game.transform.Find("Bloom World/Enemies"));
        }

        private bool ArtIsOffCamera(Transform root)
        {
            if (root == null) return false;
            var active = root.GetComponentsInChildren<Renderer>();
            bool found = false;
            foreach (var renderer in active)
            {
                if (!renderer.enabled) continue;
                found = true;
                Vector3 min = game.View.WorldToViewportPoint(renderer.bounds.min);
                Vector3 max = game.View.WorldToViewportPoint(renderer.bounds.max);
                if (max.x >= 0f && min.x <= 1f && max.y >= 0f && min.y <= 1f) return false;
            }
            return found;
        }

        private bool FindEmptyShot(Vector2 start, float length, out Vector2 direction, float clearance = 0f)
        {
            for (int ray = 0; ray < 48; ray++)
            {
                float angle = .27f + ray * (Mathf.PI / 24f);
                var candidate = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
                Vector2 end = start + candidate * length;
                if (Mathf.Abs(candidate.x) < .15f || Mathf.Abs(candidate.y) < .15f ||
                    !game.Arena.ClearPath(start, end) || ShotPassesAnotherHook(start, end, null))
                    continue;
                if (clearance > 0f && (!game.Arena.Street.Walkable(start, clearance) ||
                    (game.Arena.Street.Move(start, candidate * length, clearance) - end).sqrMagnitude > .0001f))
                    continue;
                direction = candidate;
                return true;
            }

            direction = Vector2.zero;
            return false;
        }

        private bool FindDistantShot(bool blockedByRoof, out Vector2 start, out Vector2 target, out Vector2 followUp)
        {
            var arena = game.Arena;
            var street = arena.Street;
            float range = game.Player.CurrentGrappleRange;
            float distance = blockedByRoof ? 6f : range + 1.7f;
            foreach (Vector2 hook in arena.Anchors)
            {
                for (int ray = 0; ray < 32; ray++)
                {
                    float angle = ray * (Mathf.PI / 16f);
                    var direction = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
                    Vector2 candidate = hook + direction * distance;
                    if (!street.Walkable(candidate, BloomPlayer.Radius) ||
                        !street.ClearPath(candidate, hook, ignoreRoofs: true) ||
                        arena.ClearPath(candidate, hook) == blockedByRoof ||
                        ShotPassesAnotherHook(candidate, hook, hook))
                        continue;

                    // Give the visible tip room to travel before reaching a nearby facade.
                    if (blockedByRoof)
                    {
                        if (!arena.ClearPath(candidate, candidate - direction * 1.25f)) continue;
                        start = candidate;
                        target = hook;
                        followUp = Vector2.zero;
                        return true;
                    }

                    foreach (Vector2 other in arena.Anchors)
                    {
                        float gap = Vector2.Distance(candidate, other);
                        if (other == hook || gap <= 1.8f || gap >= range - 1f ||
                            !arena.ClearPath(candidate, other) || ShotPassesAnotherHook(candidate, other, other)) continue;
                        start = candidate;
                        target = hook;
                        followUp = other;
                        return true;
                    }
                }
            }

            start = target = followUp = Vector2.zero;
            return false;
        }

        private bool ShotPassesAnotherHook(Vector2 start, Vector2 end, Vector2? target)
        {
            Vector2 ray = end - start;
            foreach (Vector2 hook in game.Arena.Anchors)
            {
                if (target.HasValue && hook == target.Value) continue;
                float t = Mathf.Clamp01(Vector2.Dot(hook - start, ray) / ray.sqrMagnitude);
                if ((hook - start - ray * t).sqrMagnitude < .65f * .65f) return true;
            }
            return false;
        }

        private (bool Flew, bool Cleared, float Travel) MeasureMiss(Vector2 start, Vector2 aim)
        {
            var player = game.Player;
            Vector2 direction = (aim - start).normalized;
            bool flew = false;
            float travel = 0f;
            for (int i = 0; i < 80 && !player.Attached; i++)
            {
                TickGrapple(Vector2.zero, aim, true);
                if (!player.RopeInFlight) break;
                flew = true;
                travel = Mathf.Max(travel, Vector2.Dot(player.RopeTipPosition - start, direction));
            }
            return (flew, !player.RopeInFlight && !player.Attached, travel);
        }

        private int CatchRope(Vector2 anchor, Vector2 movement, bool advanceRun = false, Vector2? aim = null)
        {
            var player = game.Player;
            for (int tick = 1; tick <= 60; tick++)
            {
                TickGrapple(movement, aim ?? anchor, true, advanceRun);
                if (player.Attached) return AnchorMatches(anchor) ? tick : 0;
                if (!player.RopeInFlight) break;
            }
            return 0;
        }

        private bool AnchorMatches(Vector2 expected) => game.Player.CurrentAnchor is Vector2 anchor &&
            (game.Arena.IsStreetMap ? Vector2.Distance(anchor, expected) < .65f : anchor == expected);

        private void TickGrapple(Vector2 movement, Vector2 aim, bool held, bool advanceRun = false)
        {
            var player = game.Player;
            var arena = game.Arena;
            if (arena.IsStreetMap)
                player.SetTestStreetInput(movement, aim, held);
            else
                player.SetTestInput(movement.x, aim, held);
            if (advanceRun)
                game.StepRun(Tick);
            else
                player.Step(Tick, arena);
        }

        private void CheckStreetMomentum(int seed)
        {
            game.StartRun(seed);
            var player = game.Player;
            var arena = game.Arena;
            Vector2 hook = arena.Anchors[0];

            var quick = MeasureStreetHold(hook, 30);
            var sustained = MeasureStreetHold(hook, 114);
            Debug.Log($"BLOOM_HOLD short={quick.Speed:0.00}/{quick.Distance:0.00} " +
                $"sustained={sustained.Speed:0.00}/{sustained.Distance:0.00} " +
                $"charge={quick.Charge:0.00}/{sustained.Charge:0.00}");
            Check(quick.Caught && sustained.Caught && sustained.Charge > quick.Charge + .18f
                && sustained.Speed > quick.Speed + 5f && sustained.Speed > 10f
                && sustained.Distance > quick.Distance + 1.3f,
                "A sustained hold builds more swing charge, speed and launch distance than a short hold");
            Check(quick.TangentRelease && sustained.TangentRelease && sustained.Decays,
                "Releasing follows the previewed tangent at the held speed, then coasts and slows");

            player.EnterStop(arena.Spawn, player.MaxHealth, arena.Floor, streetMap: true);
            player.SetTestStreetInput(Vector2.zero, hook, false);
            bool caughtForTurn = CatchRope(hook, Vector2.right) > 0;
            Vector2 pivot = player.CurrentAnchor ?? hook;
            Vector2 lastRadial = (player.Position - pivot).normalized;
            float turn = 0f;
            float furthestTurn = 0f;
            for (int i = 0; i < 128; i++)
            {
                player.SetTestStreetInput(Vector2.right, hook, true);
                player.Step(Tick, arena);
                if (player.CurrentAnchor != pivot) break;
                Vector2 radial = (player.Position - pivot).normalized;
                turn += Mathf.Atan2(lastRadial.x * radial.y - lastRadial.y * radial.x, Vector2.Dot(lastRadial, radial));
                furthestTurn = Mathf.Max(furthestTurn, Mathf.Abs(turn));
                lastRadial = radial;
            }

            Vector2 expected = player.SwingReleaseVelocity;
            bool continuedOrbit = caughtForTurn && player.CurrentAnchor == pivot && Mathf.Abs(turn) > Mathf.PI * .5f
                && Mathf.Abs(turn) >= furthestTurn - .08f && expected.magnitude > 9f;
            player.SetTestStreetInput(Vector2.right, hook, false);
            player.Step(Tick, arena);
            Check(continuedOrbit, "Holding one movement direction sustains the orbit beyond a quarter turn");
            Check(continuedOrbit && !player.Attached && player.CarryingSwingMomentum &&
                Vector2.Distance(player.Velocity, expected) < .18f && player.Velocity.magnitude <= expected.magnitude + .04f,
                "Holding movement during release preserves the tangent without a speed kick");
        }

        private (bool Caught, float Charge, float Speed, float Distance, bool TangentRelease, bool Decays)
            MeasureStreetHold(Vector2 hook, int holdTicks)
        {
            var arena = game.Arena;
            var player = game.Player;
            player.EnterStop(arena.Spawn, player.MaxHealth, arena.Floor, streetMap: true);
            player.SetTestStreetInput(Vector2.zero, hook, false);
            bool enteredHold = CatchRope(hook, Vector2.zero) > 0;
            Vector2 pivot = player.CurrentAnchor ?? hook;
            for (int i = 0; i < holdTicks; i++)
            {
                player.SetTestStreetInput(Vector2.zero, hook, true);
                player.Step(Tick, arena);
            }

            bool caught = enteredHold && player.CurrentAnchor == pivot;
            float charge = player.SwingCharge;
            Vector2 expected = player.SwingReleaseVelocity;
            float heldSpeed = player.Velocity.magnitude;
            Vector2 radial = (player.Position - pivot).normalized;
            Vector2 launch = player.Position;
            player.SetTestStreetInput(Vector2.zero, hook, false);
            player.Step(Tick, arena);
            float releaseSpeed = player.Velocity.magnitude;
            bool tangent = caught && !player.Attached && player.SwingCharge <= .001f && expected.sqrMagnitude > .1f
                && Mathf.Abs(Vector2.Dot(expected, radial)) < .12f
                && Vector2.Distance(player.Velocity, expected) < .10f
                && releaseSpeed <= Mathf.Min(heldSpeed, expected.magnitude) + .04f;
            for (int i = 1; i < 36; i++) player.Step(Tick, arena);

            float distance = Vector2.Dot(player.Position - launch, expected.normalized);
            float coastSpeed = player.Velocity.magnitude;
            bool decays = coastSpeed + .25f < releaseSpeed && coastSpeed > releaseSpeed * .75f;
            return (caught, charge, releaseSpeed, distance, tangent, decays);
        }

        private void CheckSideHoldOnly(int seed)
        {
            game.StartSideTest(seed);
            var arena = game.Arena;
            var player = game.Player;
            Vector2 hook = arena.Anchors[0];
            Vector2 start = hook - Vector2.up * 3.2f;
            player.EnterStop(start, player.MaxHealth, arena.Floor, streetMap: false);
            player.SetTestInput(0f, hook, false);
            bool beganSwing = CatchRope(hook, Vector2.zero) > 0;
            float earlyCharge = 0f;
            for (int i = 0; i < 96; i++)
            {
                player.SetTestInput(0f, hook, true);
                player.Step(Tick, arena);
                if (i == 20) earlyCharge = player.SwingCharge;
            }

            Check(beganSwing && player.CurrentAnchor == hook && player.SwingCharge > earlyCharge + .12f
                && player.SwingReleaseVelocity.magnitude > 4f,
                "Holding a side-view hook directly overhead builds momentum with neutral movement input");
        }

        private void CheckEditorTestTools(int seed)
        {
            game.StartRun(seed);
            var gear = game.Gear;
            var combat = game.Combat;
            var player = game.Player;
            bool priorMinimap = gear.HasMiniMap;
            bool priorAreaMap = gear.HasAreaMap;
            bool priorHeavy = game.HeavyUnlocked;
            game.FillTestFuel();
            Check(!game.IsTestRun && combat.Fuel == 0 && !game.EquipTestWeapon(BloomItem.Carbine) &&
                !game.SpawnTestTarget(BloomTestTarget.Riser), "Editor test actions are rejected in a regular run");

            game.StartTestRun(seed);
            Check(game.IsTestRun && game.State == BloomGame.Phase.Playing && gear.HasMiniMap && gear.HasAreaMap &&
                !combat.TestWavesEnabled, "The isolated editor test run opens Crosswind with maps and manual targets");
            bool equipped = true;
            foreach (BloomItem weapon in new[] { BloomItem.Hammer, BloomItem.Crowbar, BloomItem.FireAxe,
                BloomItem.Shotgun, BloomItem.Pistol, BloomItem.Carbine })
            {
                equipped &= game.EquipTestWeapon(weapon) &&
                    (BloomGear.IsRangedWeapon(weapon) ? gear.EquippedRanged : gear.EquippedMelee) == weapon;
            }
            equipped &= game.EquipTestWeapon(BloomItem.Hammer, heavy: true) && combat.HeavyMelee;
            Check(equipped, "The editor tools equip all six weapons and preview Heavy Strike through real loadouts");

            game.SetTestThreat(1);
            bool spawned = game.SpawnTestTarget(BloomTestTarget.Riser);
            float baseRadius = spawned ? combat.TestEnemyRadius(0) : 0f;
            game.SetTestThreat(8);
            Check(spawned && combat.Threat == 8 && combat.TestThreatOverride == 8 && combat.Kills == 0 &&
                combat.Level == 1 && combat.TestEnemyRadius(0) > baseRadius,
                "The editor threat override scales a live target without granting kills or levels");
            game.SetTestThreat(int.MaxValue);
            Check(spawned && combat.Threat == int.MaxValue && combat.TestThreatOverride == int.MaxValue &&
                Mathf.Approximately(combat.TestEnemyRadius(0), baseRadius * 1.7f) &&
                combat.ActiveEnemyLimit == 96 && Mathf.Approximately(combat.NextSpawnIntervalForTest, .25f),
                "An extreme editor threat leaves enemy size, crowd size and spawn interval usable");
            game.SetTestThreat(8);
            game.ClearTestTargets();
            bool allTargets = true;
            foreach (BloomTestTarget target in Enum.GetValues(typeof(BloomTestTarget)))
            {
                allTargets &= game.SpawnTestTarget(target) && combat.EnemyCount == 1;
                game.ClearTestTargets();
            }
            game.SetTestThreat(null);
            game.SetTestWaves(true);
            Check(allTargets && combat.EnemyCount == 0 && combat.Threat == 1 && combat.TestThreatOverride == null &&
                combat.TestWavesEnabled, "Editor tools spawn and clear each target and hand threat back to natural waves");
            game.SetTestWaves(false);

            game.EquipTestWeapon(BloomItem.Pistol);
            player.EnterStop(game.Arena.Spawn, 1, game.Arena.Floor, streetMap: true);
            StepStreet(Vector2.zero, player.Position + Vector2.right, shotgun: true);
            bool spentRound = combat.RangedAmmo == combat.RangedCapacity - 1;
            game.RefillTestPlayer();
            Check(spentRound && player.Health == player.MaxHealth && Mathf.Approximately(player.Stamina, player.MaxStamina) &&
                combat.RangedAmmo == combat.RangedCapacity, "The editor refill restores health, stamina, and the active magazine");
            bool gaveReward = game.GiveTestItem(BloomItem.Repair) && game.GiveTestItem(BloomItem.PouchSquare);
            bool calledDrop = game.CallTestAirdrop();
            game.GrantTestLevel();
            Check(gaveReward && gear.RepairKits == 1 && gear.IsStashed(BloomItem.PouchSquare) && calledDrop &&
                gear.AirdropCount == 1 && combat.Level == 2, "Editor rewards use the regular gear, airdrop, and level systems");

            game.FillTestFuel();
            player.EnterStop(game.Arena.Exit, player.Health, game.Arena.Floor, streetMap: true);
            StepStreet(Vector2.zero, game.Arena.Exit, interact: true);
            for (int i = 0; i < 320 && game.State == BloomGame.Phase.Departing; i++) game.StepDeparture(Tick);
            bool testWon = game.State == BloomGame.Phase.Won && game.IsTestRun;
            game.StartRun(seed);
            Check(testWon && !game.IsTestRun && combat.Fuel == 0 && game.HeavyUnlocked == priorHeavy &&
                gear.HasMiniMap == priorMinimap && gear.HasAreaMap == priorAreaMap && gear.Pouches == 0,
                "Completing and leaving an editor test run preserves regular unlocks and starts a fresh run");
        }

        private IEnumerator CheckFuelDrops(int seed)
        {
            game.StartRun(seed);
            var player = game.Player;
            var arena = game.Arena;
            var fuel = game.Fuel;
            var combat = game.Combat;
            bool clear = FindEmptyShot(arena.Spawn, 4.5f, out Vector2 direction);
            Check(clear, "There is an open street for verifying drop collection");
            if (!clear) yield break;

            Vector2 killSite = arena.Spawn + direction * 3.7f;
            var rolls = new System.Collections.Generic.List<bool>();
            bool dropsRequirePickup = true, pickupsCreditOnce = true, lockedAtNine = false;
            bool dropsAreReachable = true;
            for (int attempt = 0; attempt < 800 && !combat.StopCleared && game.State == BloomGame.Phase.Playing; attempt++)
            {
                int collected = combat.Fuel;
                if (collected == 9 && !lockedAtNine)
                {
                    player.EnterStop(arena.Exit, player.Health, arena.Floor, streetMap: true);
                    StepStreet(Vector2.zero, arena.Exit, interact: true);
                    lockedAtNine = !combat.StopCleared && game.State == BloomGame.Phase.Playing;
                }
                player.EnterStop(arena.Spawn, player.Health, arena.Floor, streetMap: true);
                int pending = fuel.Count;
                combat.AddTestRiser(killSite);
                combat.DefeatTestEnemy(combat.EnemyCount - 1);
                bool dropped = fuel.Count > pending;
                rolls.Add(dropped);
                dropsRequirePickup &= combat.Fuel == collected;
                if (!dropped) continue;

                Vector2 position = fuel.PositionAt(fuel.Count - 1, discoveredOnly: false).Value;
                dropsAreReachable &= arena.Street.Walkable(position, BloomPlayer.Radius);
                if (collected == 0)
                {
                    for (int i = 0; i < 34; i++) StepStreet(Vector2.zero, position);
                    var marker = game.transform.Find("Bloom World/Fuel drops/Dropped fuel");
                    Check(combat.Fuel == 0 && fuel.PositionAt(0, discoveredOnly: true) == position &&
                        marker != null && marker.GetComponent<MeshRenderer>() != null,
                        "A discovered drop stays on the street as a gold marker until reached");
                    yield return Capture("Bloom-enemy-fuel-drop.png");
                    for (int i = 0; i < 180 && combat.Fuel == 0; i++) NavigateTown(position);
                    Check(combat.Fuel == 1, "Walking to an enemy drop adds one fuel");
                }
                else
                {
                    player.EnterStop(position, player.Health, arena.Floor, streetMap: true);
                    for (int i = 0; i < 34; i++) StepStreet(Vector2.zero, position);
                }
                pickupsCreditOnce &= combat.Fuel == collected + 1 && fuel.CollectedCount == combat.Fuel;
            }

            Check(rolls.Exists(hit => !hit) && combat.Kills > combat.Fuel && dropsRequirePickup,
                "Fuel rolls on enemy deaths, can miss, and requires a pickup");
            Check(pickupsCreditOnce && dropsAreReachable && fuel.Count == 0 && fuel.CollectedCount == 10,
                "Ten walkable drops credit once each and clear the loose fuel at the quota");
            Check(lockedAtNine && combat.StopCleared && combat.Fuel == 10,
                "The transport stays locked at nine and becomes ready at ten");
            if (!combat.StopCleared || game.State != BloomGame.Phase.Playing) yield break;

            BloomStreetLayout town = arena.Street;
            player.EnterStop(arena.Exit, player.Health, arena.Floor, streetMap: true);
            StepStreet(Vector2.zero, arena.Exit, interact: true);
            Check(game.State == BloomGame.Phase.Departing, "Boarding the fueled transport begins extraction");
            for (int i = 0; i < 320 && game.State == BloomGame.Phase.Departing; i++) game.StepDeparture(Tick);
            Check(game.State == BloomGame.Phase.Won && arena.Street == town && game.HeavyUnlocked,
                "Extraction wins the run in Crosswind and unlocks Heavy Strike");
            yield return Capture("Bloom-extracted.png");

            game.StartRun(seed);
            Vector2 roof = Vector2.zero;
            Vector2[] outline = arena.Street.Buildings[0].Outline;
            foreach (Vector2 point in outline) roof += point;
            roof /= outline.Length;
            bool repeatable = true, roofDropReachedStreet = false;
            for (int i = 0; i < rolls.Count; i++)
            {
                int pending = fuel.Count;
                combat.AddTestRiser(roof);
                combat.DefeatTestEnemy(combat.EnemyCount - 1);
                bool dropped = fuel.Count > pending;
                repeatable &= dropped == rolls[i];
                if (dropped && fuel.PositionAt(fuel.Count - 1, discoveredOnly: false) is Vector2 position)
                    roofDropReachedStreet |= position != roof && arena.Street.Walkable(position, BloomPlayer.Radius);
            }
            Check(repeatable && combat.Fuel == 0, "Replaying a seed repeats the drop rolls independently of position");
            Check(!arena.Street.Walkable(roof, BloomPlayer.Radius) && roofDropReachedStreet,
                "Drops from kills over a roof move to walkable ground");
        }

        private IEnumerator CheckInventory(BloomItem firstPart)
        {
            var arena = game.Arena;
            var gear = game.Gear;
            var player = game.Player;
            var parts = new[] { BloomItem.Reel, BloomItem.Coil, BloomItem.Capacitor };
            Check(gear.BackpackWidth == 3 && gear.BackpackHeight == 3 &&
                gear.TryGetPlacement(firstPart, out _, out _), "A new backpack has a three-by-three gear grid");

            gear.BuildTestCases(firstPart);
            OpenGearCase(0);
            Check(gear.EquipmentCount == 1 && gear.OwnedRank(firstPart) == 2 &&
                gear.TryGetPlacement(firstPart, out _, out _), "A duplicate upgrades a packed part without occupying more cells");
            gear.BuildTestCases(firstPart);
            OpenGearCase(0);
            Check(gear.OwnedRank(firstPart) == 2 && gear.UsedCount == 0,
                "A rank II part leaves further duplicates in their cases");

            gear.TryGetPlacement(firstPart, out Vector2Int initialPosition, out int initialRotation);
            gear.BuildTestCases(parts);
            foreach (BloomItem part in parts)
                if (gear.OwnedRank(part) == 0) OpenGearCase(FindGearCase(part));
            int stashedIndex = Array.FindIndex(parts, item => gear.OwnedRank(item) > 0 && !gear.IsEquipped(item));
            Check(Array.TrueForAll(parts, item => gear.OwnedRank(item) > 0) && stashedIndex >= 0 &&
                gear.TryGetPlacement(firstPart, out Vector2Int packedPosition, out int packedRotation) &&
                packedPosition == initialPosition && packedRotation == initialRotation,
                "Parts that do not fit are stashed without moving existing gear");
            if (stashedIndex < 0) yield break;

            BloomItem stashedPart = parts[stashedIndex];
            gear.BuildTestCases(stashedPart);
            OpenGearCase(0);
            Check(gear.OwnedRank(stashedPart) == 2 && !gear.IsEquipped(stashedPart),
                "A duplicate merges into a stashed part and preserves its status");

            for (int i = 1; i <= 4; i++)
            {
                gear.BuildTestCases(BloomItem.Repair);
                OpenGearCase(0);
                if (i == 1)
                    Check(gear.RepairKits == 1 && player.Health == player.MaxHealth && !gear.CanUseRepair,
                        "A repair case adds a kit even when the suit is full");
            }
            Check(gear.RepairKits == 3 && gear.UsedCount == 0,
                "The inventory holds three repair kits and leaves further kits in their cases");

            game.OpenInventory();
            Check(game.State == BloomGame.Phase.Inventory, "The inventory opens during a run");
            if (game.State != BloomGame.Phase.Inventory) yield break;
            float elapsed = game.Elapsed;
            Vector2 inventoryPosition = player.Position;
            for (int i = 0; i < 30; i++) game.StepRun(Tick);
            Check(game.Elapsed == elapsed && player.Position == inventoryPosition,
                "The inventory pauses the run and player movement");

            foreach (BloomItem part in parts)
                if (gear.IsEquipped(part) && game.BeginPacking(part)) game.StashHeldItem();
            Check(gear.EquipmentCount == 0 && gear.SwingBonus == 0f && gear.MeleeRateMultiplier == 1f &&
                gear.DashMultiplier == 1f, "Stashing packed parts disables their effects without consuming them");

            bool reelPlaced = game.BeginPacking(BloomItem.Reel) && game.DropInventoryAt(Vector2Int.zero);
            Check(reelPlaced && gear.TryGetPlacement(BloomItem.Reel, out Vector2Int reelCell, out _) &&
                reelCell == Vector2Int.zero && Mathf.Approximately(gear.SwingBonus, gear.OwnedRank(BloomItem.Reel) * .12f) &&
                !gear.IsLinked(BloomItem.Reel), "Packing the Reel applies 12% swing power per rank");
            float unlinkedSwingBonus = gear.SwingBonus;

            var edgeCell = new Vector2Int(2, 0);
            bool startedPacking = game.BeginPacking(BloomItem.Capacitor);
            game.FocusInventoryCell(edgeCell);
            Check(!gear.CanPlace(BloomItem.Capacitor, edgeCell, 0), "A horizontal Capacitor cannot extend past the grid edge");
            game.RotateInventoryPlacement();
            bool rejectedOverlap = !game.DropInventoryAt(new Vector2Int(1, 0));
            Check(gear.WouldLink(BloomItem.Capacitor, edgeCell, 1) &&
                !gear.WouldLink(BloomItem.Capacitor, new Vector2Int(1, 0), 1),
                "The placement preview predicts a link only for a valid placement");
            yield return Capture("Bloom-backpack-placement.png");
            bool placedAfterRotation = game.DropInventoryAt(edgeCell);
            Check(startedPacking && rejectedOverlap && placedAfterRotation &&
                gear.TryGetPlacement(BloomItem.Capacitor, out Vector2Int capacitorCell, out int capacitorRotation) &&
                capacitorCell == edgeCell && capacitorRotation == 1,
                "Rotating the Capacitor lets it fit vertically while an overlapping drop is rejected");

            Check(gear.IsLinked(BloomItem.Reel) && gear.IsLinked(BloomItem.Capacitor) &&
                Mathf.Approximately(gear.SwingBonus, unlinkedSwingBonus + .06f) &&
                Mathf.Approximately(gear.DashMultiplier, 1f - gear.OwnedRank(BloomItem.Capacitor) * .12f - .06f),
                "Linked Reel and Capacitor apply their balanced rank and edge bonuses");
            int capacitorRank = gear.OwnedRank(BloomItem.Capacitor);
            bool stashed = game.BeginPacking(BloomItem.Capacitor) && game.StashHeldItem();
            Check(stashed && !gear.IsEquipped(BloomItem.Capacitor) && gear.OwnedRank(BloomItem.Capacitor) == capacitorRank &&
                !gear.IsLinked(BloomItem.Reel) && gear.SwingBonus == unlinkedSwingBonus && gear.DashMultiplier == 1f,
                "Removing a neighboring part breaks the link and keeps the part in the stash");
            if (game.BeginPacking(BloomItem.Capacitor))
            {
                game.RotateInventoryPlacement();
                game.DropInventoryAt(edgeCell);
            }

            game.InspectInventory(BloomGame.InventoryIndexOf(BloomItem.Repair));
            game.ActivateInventoryItem();
            Check(gear.RepairKits == 3 && player.Health == player.MaxHealth,
                "Activating a repair kit at full health keeps it in the inventory");
            game.CloseInventory();
            StepStreet(Vector2.zero, inventoryPosition);
            Check(game.State == BloomGame.Phase.Playing && game.Elapsed > elapsed,
                "Closing the inventory resumes the run");

            player.EnterStop(inventoryPosition, 1, arena.Floor, streetMap: true);
            Check(player.MaxHealth == 3 && Mathf.Approximately(player.HealthFraction, 1f / 3f),
                "The health HUD represents current and maximum hearts");
            yield return Capture("Bloom-hp-hud.png");
            game.OpenInventory();
            game.InspectInventory(BloomGame.InventoryIndexOf(BloomItem.Repair));
            Check(gear.CanUseRepair, "A damaged suit can use a stored repair kit");
            game.ActivateInventoryItem();
            Check(gear.RepairKits == 2 && player.Health == 2 && Mathf.Approximately(player.HealthFraction, 2f / 3f),
                "Using a repair kit from inventory restores one heart and consumes one kit");
            yield return Capture("Bloom-inventory.png");
            game.CloseInventory();

            gear.BuildTestCases(BloomItem.Pouch, BloomItem.Pouch);
            yield return CheckBackpackPouch();
        }

        private IEnumerator CheckBackpackPouch()
        {
            var arena = game.Arena;
            var player = game.Player;
            var gear = game.Gear;
            int pouch = FindGearCase(BloomItem.Pouch);
            Check(pouch >= 0 && arena.IsStreetMap, "A Crosswind chest offers the first L-shaped patch");
            if (pouch < 0 || !arena.IsStreetMap) yield break;

            Vector2 position = gear.PositionAt(pouch);
            player.EnterStop(position, player.Health, arena.Floor, streetMap: true);
            OpenAndUse(position);
            bool capacitorPacked = gear.TryGetPlacement(BloomItem.Capacitor, out Vector2Int capacitorCell,
                out int capacitorRotation);
            Check(gear.BackpackCellCount == 9 && gear.Pouches == 1 && capacitorPacked &&
                capacitorCell == new Vector2Int(2, 0) && capacitorRotation == 1,
                "Collecting a bag patch adds it to the stash and leaves existing gear in place");

            game.OpenInventory();
            game.InspectInventory(BloomGame.InventoryPouchIndex);
            game.ActivateInventoryItem();
            Check(game.HeldInventoryItem == BloomItem.Pouch && game.InventoryOnGrid && game.InventoryPlacementValid,
                "Lifting a patch suggests a valid edge placement");
            var overlap = new Vector2Int(1, 0);
            game.FocusInventoryCell(overlap);
            Check(!game.InventoryPlacementValid && !game.DropInventoryAt(overlap) && gear.Pouches == 1 &&
                !gear.CanPlace(BloomItem.Pouch, new Vector2Int(3, -2), 0),
                "A patch cannot overlap the bag or connect only at a corner");
            yield return Capture("Bloom-backpack-patch-blocked.png");
            Check(game.StashHeldItem() && game.HeldInventoryItem == null && gear.Pouches == 1 && gear.BackpackCellCount == 9,
                "Returning a patch to the stash leaves it available");

            var right = new Vector2Int(3, 1);
            bool pickedUpPatch = game.BeginPacking(BloomItem.Pouch);
            game.FocusInventoryCell(right);
            yield return Capture("Bloom-backpack-patch-preview.png");
            Check(pickedUpPatch && game.DropInventoryAt(right) && gear.Pouches == 0 && gear.BackpackCellCount == 12 &&
                gear.IsBackpackCell(new Vector2Int(3, 2)) && gear.IsBackpackCell(new Vector2Int(4, 2)) &&
                !gear.IsBackpackCell(new Vector2Int(4, 1)) &&
                gear.TryGetPlacement(BloomItem.Capacitor, out Vector2Int retained, out int retainedRotation) &&
                retained == capacitorCell && retainedRotation == capacitorRotation,
                "Attaching an L-shaped patch opens only its own slots and preserves packed positions");

            bool capacitorStashed = game.BeginPacking(BloomItem.Capacitor) && game.StashHeldItem();
            bool coilPickedUp = game.BeginPacking(BloomItem.Coil);
            for (int i = 0; i < 3; i++) game.RotateInventoryPlacement();
            bool coilPlaced = game.DropInventoryAt(new Vector2Int(2, 1));
            Check(capacitorStashed && coilPickedUp && coilPlaced && !gear.IsLinked(BloomItem.Coil) &&
                !gear.IsLinked(BloomItem.Reel), "Parts that touch only at a corner do not share a link");

            bool repackedCoil = game.BeginPacking(BloomItem.Coil) && game.StashHeldItem() &&
                game.BeginPacking(BloomItem.Coil) && game.DropInventoryAt(new Vector2Int(2, 0));
            bool placedInNewSlots = game.BeginPacking(BloomItem.Capacitor) &&
                game.DropInventoryAt(new Vector2Int(1, 2));
            Check(repackedCoil && placedInNewSlots && gear.EquipmentCount == 3 &&
                !gear.CanPlace(BloomItem.Capacitor, new Vector2Int(4, 0), 1),
                "Gear may use the new patch slots while the rest of the outline stays unavailable");
            Check(Mathf.Approximately(gear.MeleeRateMultiplier, 1f + gear.OwnedRank(BloomItem.Coil) * .15f + .07f),
                "A linked Coil applies 15% melee speed per rank and a 7% edge bonus");
            yield return Capture("Bloom-backpack-patch-attached.png");
            game.CloseInventory();

            game.OpenInventory();
            Check(game.State == BloomGame.Phase.Inventory && arena.IsStreetMap &&
                gear.BackpackCellCount == 12 && gear.EquipmentCount == 3 && gear.RepairKits == 2 &&
                gear.IsBackpackCell(new Vector2Int(4, 2)) && gear.IsLinked(BloomItem.Reel) &&
                gear.TryGetPlacement(BloomItem.Capacitor, out Vector2Int carried, out int carriedRotation) &&
                carried == new Vector2Int(1, 2) && carriedRotation == 0,
                "Reopening inventory preserves patch cells, gear positions, links and repair kits");
            game.CloseInventory();
            int second = FindGearCase(BloomItem.Pouch, excluded: pouch);
            Check(second >= 0, "Crosswind has a second bag patch case");
            if (second < 0) yield break;

            position = gear.PositionAt(second);
            player.EnterStop(position, player.Health, arena.Floor, streetMap: true);
            OpenAndUse(position);
            game.OpenInventory();
            bool holding = game.BeginPacking(BloomItem.Pouch);
            for (int i = 0; i < 4 && game.InventoryRotation != 2; i++) game.RotateInventoryPlacement();
            var above = new Vector2Int(0, -2);
            game.FocusInventoryCell(above);
            Check(holding && game.InventoryCell == above && game.InventoryPlacementValid &&
                game.DropInventoryAt(above) && gear.BackpackBounds.yMin == -2 &&
                gear.BackpackCellCount == 15 && gear.EquipmentCount == 3,
                "Rotating a second patch lets it attach above the starter grid without shifting gear");
            yield return Capture("Bloom-backpack-patches.png");
            game.CloseInventory();
        }

        private IEnumerator CheckPatchVariety(int seed)
        {
            game.StartRun(seed);
            var gear = game.Gear;
            var variants = new[] { BloomItem.PouchSquare, BloomItem.PouchStrip, BloomItem.PouchTee };
            var attachmentCells = new[] { new Vector2Int(3, 1), new Vector2Int(0, -1), new Vector2Int(2, -2) };
            var spans = new[] { new Vector2Int(2, 2), new Vector2Int(1, 3), new Vector2Int(3, 2) };
            var addedSlots = new[] { 4, 3, 4 };
            gear.BuildTestCases(variants[0], variants[1], variants[2], BloomItem.Pouch);

            for (int index = 0; index < variants.Length; index++)
            {
                BloomItem patch = variants[index];
                string name = BloomGear.Name(patch);
                IReadOnlyList<Vector2Int> footprint = gear.Footprint(patch, 0);
                Check(new HashSet<Vector2Int>(footprint).Count == addedSlots[index] && PatchSpan(footprint) == spans[index] &&
                    (patch != BloomItem.PouchTee || HasTeeJunction(footprint)), $"The {name} has its own connected footprint");

                OpenGearCase(index);
                Check(gear.PendingPouch == patch && gear.Pouches == 1 && gear.IsStashed(patch) && game.StashCount == 1 &&
                    BloomGame.InventoryItemAt(game.StashIndexAt(0)) == patch &&
                    game.InterfaceForTest.ToolbarBounds(BloomToolbarAction.Pouch).width > 0f,
                    $"Collecting the {name} keeps its identity in the stash and slot four");
                if (index == 0)
                {
                    OpenGearCase(1);
                    Check(gear.PendingPouch == patch && gear.UsedCount == 1 &&
                        gear.PositionAt(1, discoveredOnly: false).HasValue && !gear.IsStashed(BloomItem.PouchStrip),
                        "A second patch stays in its chest while another shape is carried");
                }

                bool lifted = game.ActivateToolbar(BloomToolbarAction.Pouch);
                Check(lifted && game.State == BloomGame.Phase.Inventory && game.HeldInventoryItem == patch &&
                    game.InventoryPlacementValid, $"Slot four lifts the actual {name} and suggests an edge");
                if (!lifted) yield break;

                Vector2Int beforeRotation = PatchSpan(gear.Footprint(patch, game.InventoryRotation));
                game.RotateInventoryPlacement();
                Vector2Int afterRotation = PatchSpan(gear.Footprint(patch, game.InventoryRotation));
                int beforeCount = gear.BackpackCellCount;
                ulong beforeMask = gear.ActiveBackpackCells;
                game.FocusInventoryCell(Vector2Int.zero);
                Check(afterRotation == new Vector2Int(beforeRotation.y, beforeRotation.x) &&
                    !game.InventoryPlacementValid && !game.DropInventoryAt(Vector2Int.zero) &&
                    game.HeldInventoryItem == patch && gear.PendingPouch == patch &&
                    gear.BackpackCellCount == beforeCount && gear.ActiveBackpackCells == beforeMask,
                    $"The {name} rotates and rejects an overlapping placement without changing the bag");

                Vector2Int target = attachmentCells[index];
                for (int turn = 0; turn < 4 && !gear.CanPlace(patch, target, game.InventoryRotation); turn++)
                    game.RotateInventoryPlacement();
                game.FocusInventoryCell(target);
                footprint = gear.Footprint(patch, game.InventoryRotation);
                string shape = patch == BloomItem.PouchSquare ? "square" : patch == BloomItem.PouchStrip ? "strip" : "tee";
                yield return Capture($"Bloom-backpack-{shape}-patch.png");
                bool attached = game.InventoryPlacementValid && game.DropInventoryAt(target);
                foreach (Vector2Int offset in footprint)
                    attached &= gear.IsBackpackCell(target + offset);
                Check(attached && gear.PendingPouch == null && !gear.IsStashed(patch) &&
                    gear.BackpackCellCount == beforeCount + addedSlots[index],
                    $"Attaching the {name} adds exactly its cells and clears the pending patch");
                game.CloseInventory();
            }

            OpenGearCase(3);
            Check(gear.BackpackCellCount == 20 && gear.BackpackWidth == 5 && gear.BackpackHeight == 5 &&
                gear.UsedCount == 3 && gear.Pouches == 0 && gear.PositionAt(3, discoveredOnly: false).HasValue,
                "Three different patches may be installed and a fourth stays in its chest");
        }

        private static Vector2Int PatchSpan(IReadOnlyList<Vector2Int> footprint)
        {
            Vector2Int span = default;
            foreach (Vector2Int offset in footprint)
                span = Vector2Int.Max(span, offset + Vector2Int.one);
            return span;
        }

        private static bool HasTeeJunction(IReadOnlyList<Vector2Int> footprint)
        {
            foreach (Vector2Int cell in footprint)
            {
                int neighbors = 0;
                foreach (Vector2Int other in footprint)
                    if (Mathf.Abs(cell.x - other.x) + Mathf.Abs(cell.y - other.y) == 1) neighbors++;
                if (neighbors == 3) return true;
            }
            return false;
        }

        private IEnumerator CheckMapTools(int seed)
        {
            game.StartRun(seed);
            var gear = game.Gear;
            var player = game.Player;
            var arena = game.Arena;
            game.OpenMap();
            Check(!gear.HasMiniMap && !gear.HasAreaMap && game.State == BloomGame.Phase.Playing,
                "A new pilot has neither map tool and cannot open the area map");
            bool usedLockedMinimap = game.ToggleMinimap();
            bool usedMissingRepair = game.ActivateToolbar(BloomToolbarAction.Repair);
            bool usedMissingPatch = game.ActivateToolbar(BloomToolbarAction.Pouch);
            Check(!usedLockedMinimap && !usedMissingRepair && !usedMissingPatch &&
                game.State == BloomGame.Phase.Playing && game.HeldInventoryItem == null,
                "Locked map controls and missing items leave the run unchanged");
            if (game.State != BloomGame.Phase.Playing) yield break;

            for (int i = 0; i < 2; i++)
            {
                bool isMiniMap = i == 0;
                if (!isMiniMap) game.StartRun(seed + 1);
                BloomItem expected = isMiniMap ? BloomItem.MiniMap : BloomItem.AreaMap;
                BloomItem other = isMiniMap ? BloomItem.AreaMap : BloomItem.MiniMap;
                string tool = isMiniMap ? "minimap" : "area map";
                int index = FindGearCase(expected);
                Check(index >= 0 && FindGearCase(other) < 0, $"A fresh Crosswind run offers only the next map tool, the {tool}");
                if (index < 0) yield break;

                Vector2 position = gear.PositionAt(index);
                player.EnterStop(position, player.Health, arena.Floor, streetMap: true);
                StepStreet(Vector2.zero, position, interact: true);
                Check(gear.OpenedCount == 1 && gear.UsedCount == 0 && !gear.HasAreaMap &&
                    gear.HasMiniMap == !isMiniMap, $"Opening the {tool} case reveals the tool without granting it");

                StepStreet(Vector2.zero, position);
                StepStreet(Vector2.zero, position, interact: true);
                Check(gear.HasMiniMap && gear.HasAreaMap == !isMiniMap && gear.UsedCount == 1 &&
                    !gear.PositionAt(index, discoveredOnly: false).HasValue && gear.EquipmentCount == 0,
                    $"A second interaction unlocks the {tool} without using an equipment slot");

                if (isMiniMap)
                {
                    game.OpenMap();
                    Check(game.State == BloomGame.Phase.Playing, "The minimap alone does not unlock the area map");
                    if (game.State == BloomGame.Phase.Map) game.CloseMap();
                    yield return Capture("Bloom-minimap.png");
                }
            }

            StepStreet(Vector2.right, player.Position + Vector2.right);
            game.OpenMap();
            Check(game.State == BloomGame.Phase.Map, "The acquired area map opens during a run");
            if (game.State == BloomGame.Phase.Map)
            {
                float elapsed = game.Elapsed;
                Vector2 position = player.Position;
                for (int i = 0; i < 30; i++) game.StepRun(Tick);
                Check(game.Elapsed == elapsed && player.Position == position,
                    "The area map pauses the run and player movement");
                yield return Capture("Bloom-area-map.png");
                game.CloseMap();
                StepStreet(Vector2.zero, position);
                Check(game.State == BloomGame.Phase.Playing && game.Elapsed > elapsed,
                    "Closing the area map resumes the run");

                game.Pause();
                game.OpenMap();
                bool openedFromPause = game.State == BloomGame.Phase.Map;
                game.CloseMap();
                Check(openedFromPause && game.State == BloomGame.Phase.Paused,
                    "Closing an area map opened from pause returns to pause");
                game.Resume();
            }

            game.StartRun(seed + 2);
            Check(gear.HasMiniMap && gear.HasAreaMap && gear.EquipmentCount == 0 &&
                FindGearCase(BloomItem.MiniMap) < 0 && FindGearCase(BloomItem.AreaMap) < 0,
                "Both map tools stay unlocked and do not consume a chest on the next trip");
            game.OpenMap();
            Check(game.State == BloomGame.Phase.Map, "A new trip can open the area map without finding it again");
            game.CloseMap();

            game.OpenInventory();
            int mapCard = BloomGame.InventoryIndexOf(BloomItem.AreaMap);
            game.InspectInventory(mapCard);
            game.ActivateInventoryItem();
            Check(game.State == BloomGame.Phase.Map, "The unlocked area map can open from its inventory card");
            game.CloseMap();
            Check(game.State == BloomGame.Phase.Inventory && game.InventorySelection == mapCard,
                "Closing the area map returns to the selected inventory card");
            game.CloseInventory();
        }

        private IEnumerator CheckUtilityToolbar(int seed)
        {
            game.StartRun(seed);
            var gear = game.Gear;
            var player = game.Player;
            CheckToolbarTargets("A new toolbar stays empty after both map tools have been unlocked");
            gear.BuildTestCases(BloomItem.Repair, BloomItem.Repair, BloomItem.Pouch);
            OpenGearCase(0);
            OpenGearCase(1);
            OpenGearCase(2);
            CheckToolbarTargets("Only the carried repair kits and bag patch occupy toolbar slots",
                BloomToolbarAction.Repair, BloomToolbarAction.Pouch);
            CheckToolbarLayout();

            bool repairAtFullHealth = game.ActivateToolbar(BloomToolbarAction.Repair);
            Check(!repairAtFullHealth && gear.RepairKits == 2 && player.Health == player.MaxHealth,
                "Using the repair shortcut at full health preserves both kits");

            player.EnterStop(player.Position, 1, game.Arena.Floor, streetMap: true);
            bool repaired = game.ActivateToolbar(BloomToolbarAction.Repair);
            Check(repaired && gear.RepairKits == 1 && player.Health == 2 && game.State == BloomGame.Phase.Playing,
                "A repair shortcut heals one heart and uses one kit during active play");
            yield return Capture("Bloom-utility-toolbar.png");

            int beforePatch = gear.BackpackCellCount;
            bool liftedPatch = game.ActivateToolbar(BloomToolbarAction.Pouch);
            Check(liftedPatch && game.State == BloomGame.Phase.Inventory && game.HeldInventoryItem == BloomItem.Pouch &&
                game.InventoryOnGrid && game.InventoryPlacementValid && gear.Pouches == 1 &&
                gear.BackpackCellCount == beforePatch,
                "The bag patch shortcut lifts the pending patch in inventory and suggests a valid fit");
            if (liftedPatch)
            {
                yield return Capture("Bloom-toolbar-bag-patch.png");
                game.CloseInventory();
            }
            Check(game.State == BloomGame.Phase.Playing && game.HeldInventoryItem == null &&
                gear.Pouches == 1 && gear.BackpackCellCount == beforePatch,
                "Closing a shortcut-opened inventory returns the unplaced patch to the stash");
            bool reopenedForPatch = game.ActivateToolbar(BloomToolbarAction.Pouch);
            bool attachedPatch = reopenedForPatch && game.DropInventoryAt(game.InventoryCell);
            Check(attachedPatch && gear.Pouches == 0 && gear.BackpackCellCount > beforePatch,
                "A patch lifted from the toolbar expands the backpack when placed");
            game.CloseInventory();
            bool reusedPatchShortcut = game.ActivateToolbar(BloomToolbarAction.Pouch);
            Check(!reusedPatchShortcut && game.State == BloomGame.Phase.Playing,
                "The spent bag patch shortcut leaves the run in progress");
            CheckToolbarTargets("Placing the bag patch clears its cell and leaves the repair kit available",
                BloomToolbarAction.Repair);
            game.OpenInventory();
            Check(game.State == BloomGame.Phase.Inventory && game.HeldInventoryItem == null,
                "The separate inventory shortcut opens the regular backpack view");
            game.CloseInventory();

            bool visibleBefore = game.MinimapVisible;
            bool toggledOffOrOn = game.ToggleMinimap();
            bool changed = game.MinimapVisible != visibleBefore;
            bool restored = game.ToggleMinimap();
            Check(toggledOffOrOn && changed && restored && game.MinimapVisible == visibleBefore &&
                gear.HasMiniMap && game.State == BloomGame.Phase.Playing,
                "The separate minimap control toggles visibility and retains its permanent unlock");

            game.OpenMap();
            Check(game.State == BloomGame.Phase.Map, "The separate area map control opens the unlocked map");
            game.CloseMap();
            player.EnterStop(player.Position, 2, game.Arena.Floor, streetMap: true);
            bool usedLastKit = game.ActivateToolbar(BloomToolbarAction.Repair);
            Check(usedLastKit && gear.RepairKits == 0 && player.Health == 3,
                "Using the last stored repair kit clears the toolbar slot");
            CheckToolbarTargets("The toolbar returns to eight empty slots after both items are used");
        }

        private void CheckToolbarTargets(string description, params BloomToolbarAction[] visible)
        {
            var hud = game.InterfaceForTest;
            float scale = Mathf.Min(Screen.width / 1280f, Screen.height / 780f);
            bool matches = hud.ToolbarActionAt(Vector2.zero) == BloomToolbarAction.None &&
                !hud.IsToolbarPointer(Vector2.zero);
            for (int index = 0; index < 8; index++)
            {
                BloomToolbarAction action = index switch
                {
                    0 => BloomToolbarAction.Repair,
                    3 => BloomToolbarAction.Pouch,
                    _ => BloomToolbarAction.None
                };
                Rect slot = hud.ToolbarCellBounds(index);
                Vector2 pointer = ToolbarPointer(slot.center, scale);
                bool available = action != BloomToolbarAction.None && Array.IndexOf(visible, action) >= 0;
                matches &= slot.width > 0f && hud.IsToolbarPointer(pointer) &&
                    hud.ToolbarActionAt(pointer) == (available ? action : BloomToolbarAction.None);
                if (action != BloomToolbarAction.None)
                    matches &= hud.ToolbarBounds(action) == (available ? slot : default);
            }
            Check(matches, description);
        }

        private void CheckToolbarLayout()
        {
            var hud = game.InterfaceForTest;
            float scale = Mathf.Min(Screen.width / 1280f, Screen.height / 780f);
            Rect first = hud.ToolbarCellBounds(0);
            Rect last = hud.ToolbarCellBounds(7);
            Rect vitals = hud.ToolbarVitalsBounds();
            float step = hud.ToolbarCellBounds(1).xMin - first.xMin;
            float center = (first.xMin + last.xMax) * .5f;
            bool layout = first.width > 0f && Mathf.Approximately(first.width, first.height) && step > first.width &&
                first.xMin >= 0f && last.xMax * scale <= Screen.width && last.yMax * scale <= Screen.height &&
                Mathf.Abs(center - Screen.width / (2f * scale)) <= 1f &&
                vitals.width > 0f && vitals.height > 0f && vitals.yMax < first.yMin &&
                Mathf.Abs(vitals.center.x - center) <= 1f &&
                hud.ToolbarCellBounds(-1) == default && hud.ToolbarCellBounds(8) == default;
            for (int index = 0; index < 8; index++)
            {
                Rect slot = hud.ToolbarCellBounds(index);
                layout &= Mathf.Approximately(slot.xMin, first.xMin + index * step) &&
                    Mathf.Approximately(slot.yMin, first.yMin) && slot.size == first.size;
            }
            Check(layout, "The toolbar has eight evenly spaced square cells centered below the meters");

            Vector2 rim = ToolbarPointer(new Vector2(first.center.x, first.yMin - 4f), scale);
            Check(hud.IsToolbarPointer(rim) && hud.ToolbarActionAt(rim) == BloomToolbarAction.None,
                "The toolbar frame captures clicks without activating a shortcut");
        }

        private static Vector2 ToolbarPointer(Vector2 guiPosition, float scale) =>
            new Vector2(guiPosition.x * scale, Screen.height - guiPosition.y * scale);

        private IEnumerator CheckOwnedStash(int seed)
        {
            game.StartRun(seed);
            var gear = game.Gear;
            game.OpenInventory();
            Check(game.State == BloomGame.Phase.Inventory && game.StashCount == 0 &&
                game.InventoryFocusedItem == null, "A new backpack opens with an empty stash and no missing item selected");
            yield return Capture("Bloom-empty-stash.png");
            game.CloseInventory();

            gear.BuildTestCases(BloomItem.Reel, BloomItem.Crowbar, BloomItem.Pouch);
            for (int i = 0; i < gear.Count; i++) OpenGearCase(i);
            Check(gear.IsEquipped(BloomItem.Reel) && !gear.IsStashed(BloomItem.Reel) &&
                !gear.IsStashed(BloomItem.FireAxe) && gear.IsStashed(BloomItem.Crowbar) &&
                gear.IsStashed(BloomItem.Pouch) && game.StashCount == 2 &&
                BloomGame.InventoryItemAt(game.StashIndexAt(0)) == BloomItem.Crowbar &&
                BloomGame.InventoryItemAt(game.StashIndexAt(1)) == BloomItem.Pouch,
                "The stash shows only the carried Crowbar and unused bag patch while the packed Reel stays on the grid");
            game.OpenInventory();
            game.InspectInventory(BloomGame.InventoryIndexOf(BloomItem.Crowbar));
            game.MoveInventorySelection(1);
            bool movesToPatch = game.InventoryFocusedItem == BloomItem.Pouch;
            game.MoveInventorySelection(-1);
            Check(movesToPatch && game.InventoryFocusedItem == BloomItem.Crowbar,
                "Keyboard and controller selection move directly between visible stash rows");
            yield return Capture("Bloom-owned-stash.png");

            bool packed = game.BeginPacking(BloomItem.Crowbar) && game.DropInventoryAt(game.InventoryCell);
            game.ToggleInventorySection();
            Check(packed && game.StashCount == 1 && game.InventoryFocusedItem == BloomItem.Pouch &&
                !gear.IsStashed(BloomItem.Crowbar),
                "Packing removes the weapon from the stash and pane focus skips its hidden row");

            bool stashedAgain = game.BeginPacking(BloomItem.Crowbar) && game.StashHeldItem();
            Check(stashedAgain && gear.IsStashed(BloomItem.Crowbar) && game.StashCount == 2 &&
                game.InventoryFocusedItem == BloomItem.Crowbar,
                "Putting a weapon back restores its visible stash row and focus");

            bool attached = game.BeginPacking(BloomItem.Pouch) &&
                gear.TryFindPouchPlacement(out Vector2Int patchCell, out _) && game.DropInventoryAt(patchCell);
            Check(attached && gear.Pouches == 0 && game.StashCount == 1 && !gear.IsStashed(BloomItem.Pouch),
                "Attaching a bag patch removes its row from the stash");
            game.CloseInventory();
        }

        private IEnumerator CheckHeartCores(int seed)
        {
            game.StartRun(seed);
            var gear = game.Gear;
            var player = game.Player;
            var arena = game.Arena;
            gear.BuildTestCases(BloomItem.HeartCore, BloomItem.HeartCore, BloomItem.HeartCore);
            OpenGearCase(0);
            Check(gear.UsedCount == 1 && player.MaxHealth == 4 && player.Health == 4 &&
                gear.EquipmentCount == 0 && game.StashCount == 0,
                "A heart core adds a filled fourth heart without taking a storage cell");

            Vector2 second = gear.PositionAt(1);
            player.EnterStop(second, 2, arena.Floor, streetMap: true);
            OpenAndUse(second);
            Check(gear.UsedCount == 2 && player.MaxHealth == 5 && player.Health == 3,
                "A second core reaches five hearts and fills only the new heart");
            yield return Capture("Bloom-heart-cores.png", playerZoom: 7f);

            OpenGearCase(2);
            Check(player.Health == 5 && player.MaxHealth == 5 && gear.UsedCount == 2 &&
                gear.PositionAt(2, discoveredOnly: false).HasValue,
                "A third heart core stays in its case at the five-heart cap");

            game.StartRun(seed);
            Check(player.MaxHealth == 3 && player.Health == 3,
                "Starting another run resets heart upgrades");
        }

        private IEnumerator CheckStaminaCores(int seed)
        {
            game.StartRun(seed);
            var gear = game.Gear;
            var player = game.Player;
            gear.BuildTestCases(BloomItem.StaminaCore, BloomItem.StaminaCore, BloomItem.StaminaCore);
            OpenGearCase(0);
            Check(gear.UsedCount == 1 && player.MaxStamina == 2 && Mathf.Approximately(player.Stamina, 2f) &&
                gear.EquipmentCount == 0 && game.StashCount == 0,
                "A stamina core fills a new charge without taking a storage cell");

            Vector2 second = gear.PositionAt(1);
            player.EnterStop(second, player.Health, game.Arena.Floor, streetMap: true);
            StepStreet(Vector2.zero, second + Vector2.right, dash: true);
            OpenAndUse(second);
            Check(gear.UsedCount == 2 && player.MaxStamina == 3 && Mathf.Approximately(player.Stamina, 2f),
                "A second stamina core fills its own charge and leaves a previously spent charge depleted");
            yield return Capture("Bloom-stamina-cores.png", playerZoom: 7f);

            OpenGearCase(2);
            Check(gear.UsedCount == 2 && player.MaxStamina == 3 &&
                gear.PositionAt(2, discoveredOnly: false).HasValue,
                "A third stamina core stays in its chest at the three-charge cap");

            game.StartRun(seed);
            Check(player.MaxStamina == 1 && Mathf.Approximately(player.Stamina, 1f),
                "Starting another run resets stamina upgrades");
        }

        private BloomItem[] ReadCaseContents()
        {
            var contents = new BloomItem[game.Gear.Count];
            for (int i = 0; i < contents.Length; i++) contents[i] = game.Gear.ItemAt(i);
            return contents;
        }

        private Vector2[] ReadCasePositions()
        {
            var positions = new Vector2[game.Gear.Count];
            for (int i = 0; i < positions.Length; i++) positions[i] = game.Gear.PositionAt(i);
            return positions;
        }

        private void CheckChestScarcity(int seed)
        {
            var layouts = new HashSet<string>();
            bool allWalkable = true;
            bool allSparse = true;
            bool someGear = false, someWithoutGear = false, foundNewWeapon = false;
            for (int run = 0; run < 16; run++)
            {
                game.StartRun(seed + run);
                var contents = ReadCaseContents();
                var positions = ReadCasePositions();
                layouts.Add(string.Join(",", contents));
                int commonGear = 0;
                int shotguns = 0;
                int navigation = 0;
                int patches = 0;
                foreach (BloomItem item in contents)
                {
                    if (item is BloomItem.Reel or BloomItem.Coil or BloomItem.Capacitor) commonGear++;
                    if (item == BloomItem.Shotgun) shotguns++;
                    if (item is BloomItem.Crowbar or BloomItem.FireAxe) foundNewWeapon = true;
                    if (item is BloomItem.MiniMap or BloomItem.AreaMap) navigation++;
                    if (BloomGear.IsPouch(item)) patches++;
                }
                allSparse &= contents.Length == 4 && shotguns == 1 && navigation == 1 && commonGear <= 2 && patches <= 1;
                someGear |= commonGear > 0;
                someWithoutGear |= commonGear == 0;
                allWalkable &= new HashSet<Vector2>(positions).Count == positions.Length &&
                    Array.TrueForAll(positions, site => game.Arena.Street.Walkable(site, BloomPlayer.Radius));
            }
            Check(allWalkable && allSparse, "Default Crosswind runs offer four walkable chests with one weapon, one map tool and at most one patch");
            Check(layouts.Count > 1 && someGear && someWithoutGear,
                "Seeded chest contents vary and passive modules are possible without being guaranteed");
            Check(foundNewWeapon, "The scarce seeded chest pool can offer melee weapons without adding supply sites");
        }

        private int FindGearCase(BloomItem item, int excluded = -1)
        {
            int nearest = -1;
            float bestDistance = float.PositiveInfinity;
            Vector2 spawn = game.Arena.Spawn;
            for (int i = 0; i < game.Gear.Count; i++)
            {
                if (i == excluded || game.Gear.ItemAt(i) != item) continue;
                float distance = (game.Gear.PositionAt(i) - spawn).sqrMagnitude;
                if (distance >= bestDistance) continue;

                nearest = i;
                bestDistance = distance;
            }
            return nearest;
        }

        private void OpenGearCase(int index)
        {
            if (index < 0) return;
            Vector2 site = game.Gear.PositionAt(index);
            game.Player.EnterStop(site, game.Player.MaxHealth, game.Arena.Floor, streetMap: true);
            OpenAndUse(site);
        }

        private bool PackTestShotgun()
        {
            int shotgunCase = FindGearCase(BloomItem.Shotgun);
            if (shotgunCase < 0) return false;

            Vector2 site = game.Gear.PositionAt(shotgunCase);
            game.Player.EnterStop(site, game.Player.MaxHealth, game.Arena.Floor, streetMap: true);
            OpenAndUse(site);
            game.OpenInventory();
            bool packed = game.BeginPacking(BloomItem.Shotgun) && game.DropInventoryAt(Vector2Int.zero);
            game.CloseInventory();
            return packed;
        }

        private void NavigateTown(Vector2 target)
        {
            var player = game.Player;
            var arena = game.Arena;
            if (navigationStreet != arena.Street || --navigationTicks <= 0 ||
                (target - navigationTarget).sqrMagnitude > .55f ||
                (navigationWaypoint - player.Position).sqrMagnitude < .20f)
            {
                navigationStreet = arena.Street;
                navigationTarget = target;
                navigationWaypoint = navigationStreet.NextWaypoint(player.Position, target, BloomPlayer.Radius);
                navigationTicks = 18;
            }
            Vector2 direction = Vector2.ClampMagnitude((navigationWaypoint - player.Position) * 1.45f, 1f);
            var enemy = game.Combat.NearestEnemyPosition;
            bool attack = enemy is Vector2 foe &&
                (foe - player.Position).sqrMagnitude < 3f * 3f && arena.ClearPath(player.Position, foe);
            StepStreet(direction, attack ? enemy.Value : target, melee: attack);
        }

        private void OpenAndUse(Vector2 site)
        {
            Step(0, site, interact: true);
            Step(0, site);
            Step(0, site, interact: true);
        }

        private void Step(float move, Vector2 aim, bool rope = false, bool dash = false,
            bool interact = false, bool melee = false)
        {
            if (game.Arena.IsStreetMap)
                game.Player.SetTestStreetInput(Vector2.right * move, aim, rope, dash, interact, melee);
            else
                game.Player.SetTestInput(move, aim, rope, dash, interact, melee);
            game.StepRun(Tick);
        }

        private void StepStreet(Vector2 move, Vector2 aim, bool rope = false, bool dash = false,
            bool interact = false, bool melee = false, bool shotgun = false,
            bool rangedHeld = false, bool attackHeld = false)
        {
            game.Player.SetTestStreetInput(move, aim, rope, dash, interact, melee, shotgun, rangedHeld, attackHeld);
            game.StepRun(Tick);
        }

        private void CheckMeshArt(string description)
        {
            var filters = game.GetComponentsInChildren<MeshFilter>(true);
            var capsule = Resources.GetBuiltinResource<Mesh>("Capsule.fbx");
            var player = game.transform.Find("Bloom World/Player");
            bool correct = filters.Length > 20;
            foreach (var sprite in game.GetComponentsInChildren<SpriteRenderer>(true))
            {
                if (sprite.name == "Crosswind pixel map" ||
                    IsEquipmentCaseSprite(sprite) ||
                    (sprite.transform.parent?.name == "Airdrop" && sprite.transform.parent.parent?.name == "Airdrops" &&
                        sprite.name is "Airdrop Crate" or "Airdrop Parachute" or "Reel" or "Coil" or "Capacitor" or
                            "Repair Kit" or "Bag patch" or "Square patch" or "Strip patch" or "T patch" or "Shotgun" or
                            "Crowbar" or "Fire Axe" or "Heart Core" or "Stamina Core" or "Pistol" or "AK Carbine") ||
                    ((sprite.name is "Drone Sprite" or "Drone Fire") &&
                        (sprite.transform.parent?.name is "Ranged Drone" or "Explosive Drone")) ||
                    (sprite.transform.parent == player && sprite.name is "Equipped Hammer" or "Equipped Crowbar" or
                        "Equipped Fire Axe" or "Equipped Shotgun" or "Equipped Pistol" or "Equipped AK Carbine" or
                        "Shotgun Muzzle Flash" or "Carbine Muzzle Flash" or "Weapon Grip Near" or "Weapon Grip Far")) continue;
                bool regularEnemy = false;
                for (Transform parent = sprite.transform; parent != null && parent != game.transform; parent = parent.parent)
                    if (parent.parent != null && parent.parent.name == "Enemies")
                    {
                        regularEnemy = parent.name == nameof(BloomVisualKind.Riser) || parent.name == nameof(BloomVisualKind.Skimmer);
                        break;
                    }
                correct &= regularEnemy;
            }
            foreach (var filter in filters)
            {
                string shape = filter.sharedMesh == null ? "" : filter.sharedMesh.name;
                correct &= shape == "Line" || shape == "Disc" || shape == "Ring" || shape == "Arc" || shape == "Melee wipe"
                    || (filter.name == "Capsule" && filter.sharedMesh == capsule);
            }
            Check(correct, description);
        }

        private void CheckItemSprites(BloomItem visibleItem)
        {
            var unique = new System.Collections.Generic.HashSet<Sprite>();
            bool filtered = true;
            foreach (BloomItem item in Enum.GetValues(typeof(BloomItem)))
            {
                Sprite sprite = BloomItemArt.SpriteFor(item, game.Theme);
                filtered &= sprite != null && sprite.texture.filterMode == FilterMode.Point && unique.Add(sprite);
            }
            game.UpdateCamera(0f);
            Check(filtered && VisibleItemSprite(visibleItem),
                "Editable item sprites are distinct and pixel-filtered, and case contents appear when opened");
            Check(game.Fuel.Count == 0 && game.Combat.Fuel == 0, "Opening an equipment case produces gear without fuel");
        }

        private void CheckUnifiedSpriteArt()
        {
            bool identifiable = true;
            bool restoredWeapons = true;
            var weaponSprites = new HashSet<Sprite>();
            foreach (BloomItem item in Enum.GetValues(typeof(BloomItem)))
            {
                Sprite sprite = BloomItemArt.SpriteFor(item, game.Theme);
                RectInt shape = OpaquePixelBounds(sprite);
                bool inFrame = Mathf.Max(shape.width, shape.height) >= 15 && Mathf.Min(shape.width, shape.height) >= 4;
                bool fitsInventory = inFrame && BloomItemArt.ContentRect(sprite) == new Rect(shape.position, shape.size);
                Vector2 weaponSize = item switch
                {
                    BloomItem.Hammer => new Vector2(32f, 22f),
                    BloomItem.Shotgun => new Vector2(48f, 10f),
                    BloomItem.Crowbar => new Vector2(41f, 9f),
                    BloomItem.FireAxe => new Vector2(36f, 19f),
                    BloomItem.Pistol => new Vector2(16f, 16f),
                    BloomItem.Carbine => new Vector2(32f, 16f),
                    _ => Vector2.zero
                };
                if (weaponSize == Vector2.zero)
                    identifiable &= UsesUnifiedSpriteGrid(sprite) && fitsInventory;
                else
                    restoredWeapons &= fitsInventory && sprite.rect.size == weaponSize && sprite.texture.filterMode == FilterMode.Point &&
                        sprite.texture.mipmapCount == 1 && weaponSprites.Add(sprite);
            }
            Check(identifiable, "Utility items and gear share the pixel grid and fit the inventory by visible proportions");
            Check(restoredWeapons && weaponSprites.Count == 6,
                "The six weapons retain distinctive, readable sprites at their native pixel dimensions");

            Sprite closed = game.Theme.GetStyle(BloomVisualKind.ClosedCase).Sprite;
            Sprite opened = game.Theme.GetStyle(BloomVisualKind.OpenCase).Sprite;
            RectInt closedShape = OpaquePixelBounds(closed);
            RectInt openShape = OpaquePixelBounds(opened);
            Check(UsesUnifiedSpriteGrid(closed) && UsesUnifiedSpriteGrid(opened) && closed != opened &&
                Mathf.Abs(openShape.yMin - closedShape.yMin) <= 1 && closedShape.width >= 17 && openShape.width >= 17 &&
                Mathf.Abs(openShape.width - closedShape.width) <= 3 && openShape.height > closedShape.height,
                "Matching chest sprites have a common width and ground baseline and a visibly raised lid");

            var theme = game.Theme;
            var chute = theme.AirdropCanopyFrames;
            var fold = theme.AirdropCollapseFrames;
            var flash = theme.ShotgunMuzzleFrames;
            var akFlash = theme.CarbineMuzzleFrames;
            var originalDroneSize = new Vector2(56f, 57f);
            Check(HasAnimationOnSpriteGrid(theme.DroneRotorFrames, 2, originalDroneSize, 64f) &&
                HasAnimationOnSpriteGrid(theme.DroneDeathFrames, 2, originalDroneSize, 64f),
                "The original drone rotor and collapse each use two distinct native-size pixel frames");
            Check(HasUnifiedAnimation(theme.AirdropCrateFrames, 3) && HasUnifiedAnimation(chute, 4) &&
                HasUnifiedAnimation(fold, 3) && HasUnifiedAnimation(flash, 3) && HasUnifiedAnimation(akFlash, 3),
                "Airdrop and muzzle animations share the same sprite import settings throughout");
            Check(HasUnifiedAnimation(theme.DroneFireExplosionFrames, 4) && HasUnifiedAnimation(theme.RiserDeathFrames, 4) &&
                HasUnifiedAnimation(theme.SkimmerDeathFrames, 4),
                "Drone fire and both zombie death sequences use the same four-frame pixel grid");
            Check(chute is { Length: > 0 } && chute[0] != null && fold != null &&
                Array.TrueForAll(chute, frame => frame != null && frame.pivot == chute[0].pivot) &&
                Array.TrueForAll(fold, frame => frame != null && frame.pivot == chute[0].pivot) &&
                flash != null && akFlash != null &&
                Array.TrueForAll(flash, frame => frame != null && Mathf.Abs(frame.pivot.x) < .01f &&
                    Mathf.Abs(frame.pivot.y - 16f) < .01f) &&
                Array.TrueForAll(akFlash, frame => frame != null && Mathf.Abs(frame.pivot.x) < .01f &&
                    Mathf.Abs(frame.pivot.y - 16f) < .01f),
                "The animated chute shares its suspension pivot and every flash is anchored left-center");

            Check(HasOriginalEnemyWalk(BloomVisualKind.Riser) && HasOriginalEnemyWalk(BloomVisualKind.Skimmer),
                "Both regular enemies animate all original 24-pixel directional frames and mirror their side pose");
        }

        private bool HasOriginalEnemyWalk(BloomVisualKind kind)
        {
            GameObject prefab = game.Theme.GetStyle(kind).Prefab;
            if (prefab == null) return false;
            var sample = Instantiate(prefab);
            sample.SetActive(false);
            var view = sample.GetComponentInChildren<BloomEnemySpriteView>(true);
            var renderer = sample.GetComponentInChildren<SpriteRenderer>(true);
            bool valid = view != null && renderer != null;
            if (valid)
            {
                var allFrames = new HashSet<Sprite>();
                foreach (Vector2 direction in new[] { Vector2.down, Vector2.left, Vector2.up })
                {
                    var frames = new HashSet<Sprite>();
                    for (int step = 0; step < 30; step++)
                    {
                        view.Present(direction, true, false, false, step * .05f, 0f);
                        frames.Add(renderer.sprite);
                    }
                    valid &= frames.Count == 3;
                    allFrames.UnionWith(frames);
                }
                view.Present(Vector2.left, false, false, false, 0f, 0f);
                Sprite side = renderer.sprite;
                bool leftMirrored = renderer.flipX;
                view.Present(Vector2.right, false, false, false, 0f, 0f);
                valid &= allFrames.Count == 9 && renderer.sprite == side && renderer.flipX != leftMirrored;
                foreach (Sprite frame in allFrames)
                    valid &= UsesSpriteGrid(frame, new Vector2(24f, 24f), 24f) && frame.pivot == new Vector2(12f, 12f);
            }
            Destroy(sample);
            return valid;
        }

        private static bool HasUnifiedAnimation(Sprite[] frames, int expectedCount) =>
            HasAnimationOnSpriteGrid(frames, expectedCount, new Vector2(32f, 32f), 32f);

        private static bool HasAnimationOnSpriteGrid(Sprite[] frames, int expectedCount, Vector2 frameSize, float pixelsPerUnit)
        {
            if (frames == null || frames.Length != expectedCount) return false;
            var unique = new HashSet<Sprite>();
            foreach (Sprite frame in frames)
                if (!UsesSpriteGrid(frame, frameSize, pixelsPerUnit) || !unique.Add(frame)) return false;
            return true;
        }

        private static bool UsesUnifiedSpriteGrid(Sprite sprite) => UsesSpriteGrid(sprite, new Vector2(32f, 32f), 32f);

        private static bool UsesSpriteGrid(Sprite sprite, Vector2 frameSize, float pixelsPerUnit) => sprite != null &&
            sprite.rect.size == frameSize && Mathf.Abs(sprite.pixelsPerUnit - pixelsPerUnit) < .001f &&
            sprite.texture != null && sprite.texture.filterMode == FilterMode.Point && sprite.texture.mipmapCount == 1;

        private static bool MuzzleAlignedToBarrel(SpriteRenderer shotgun, Vector2 muzzle)
        {
            Sprite sprite = shotgun.sprite;
            RectInt pixels = OpaquePixelBounds(sprite);
            if (pixels.width == 0) return false;
            Vector3 localMuzzle = shotgun.transform.InverseTransformPoint(muzzle);
            float barrelTip = (pixels.xMax - sprite.pivot.x) / sprite.pixelsPerUnit;
            return Mathf.Abs(barrelTip - localMuzzle.x) * Mathf.Abs(shotgun.transform.lossyScale.x) < .09f;
        }

        private static Rect VisibleSpriteBounds(SpriteRenderer renderer)
        {
            Sprite sprite = renderer.sprite;
            RectInt pixels = OpaquePixelBounds(sprite);
            if (pixels.width == 0) return default;
            Vector2 min = ((Vector2)pixels.min - sprite.pivot) / sprite.pixelsPerUnit;
            Vector2 max = ((Vector2)pixels.max - sprite.pivot) / sprite.pixelsPerUnit;
            Vector2 low = renderer.transform.TransformPoint(min);
            Vector2 high = low;
            foreach (Vector2 corner in new[] { new Vector2(min.x, max.y), new Vector2(max.x, min.y), max })
            {
                Vector2 position = renderer.transform.TransformPoint(corner);
                low = Vector2.Min(low, position);
                high = Vector2.Max(high, position);
            }
            return Rect.MinMaxRect(low.x, low.y, high.x, high.y);
        }

        private static RectInt OpaquePixelBounds(Sprite sprite)
        {
            if (sprite == null || sprite.packed || sprite.texture == null || !sprite.texture.isReadable)
                return default;

            Texture2D texture = sprite.texture;
            int width = texture.width, height = texture.height;
            if (sprite.rect.position != Vector2.zero || sprite.rect.size != new Vector2(width, height)) return default;

            Color32[] colors = texture.GetPixels32();
            int left = width, bottom = height, right = 0, top = 0;
            for (int i = 0; i < colors.Length; i++)
            {
                if (colors[i].a < 128) continue;
                int x = i % width, y = i / width;
                left = Mathf.Min(left, x);
                bottom = Mathf.Min(bottom, y);
                right = Mathf.Max(right, x + 1);
                top = Mathf.Max(top, y + 1);
            }
            return right > left && top > bottom ? new RectInt(left, bottom, right - left, top - bottom) : default;
        }

        private bool VisibleItemSprite(BloomItem item)
        {
            Sprite expected = BloomItemArt.SpriteFor(item, game.Theme);
            if (expected == null) return false;
            foreach (var sprite in game.GetComponentsInChildren<SpriteRenderer>())
                if (sprite.enabled && sprite.sprite == expected && sprite.transform.parent?.name == "Equipment case")
                    return true;
            return false;
        }

        private int VisibleWeaponGrips()
        {
            var player = game.transform.Find("Bloom World/Player");
            int count = 0;
            foreach (string name in new[] { "Weapon Grip Near", "Weapon Grip Far" })
            {
                var shape = player?.Find(name)?.GetComponentInChildren<Renderer>();
                if (shape != null && shape.enabled && shape.gameObject.activeInHierarchy) count++;
            }
            return count;
        }

        private Transform EquipmentCaseAt(Vector2 position)
        {
            var world = game.transform.Find("Bloom World");
            if (world == null) return null;
            foreach (Transform cases in world)
            {
                if (cases.name != "Equipment cases" || !cases.gameObject.activeInHierarchy) continue;
                foreach (Transform candidate in cases)
                    if (candidate.name == "Equipment case" && candidate.gameObject.activeInHierarchy &&
                        (Vector2)candidate.localPosition == position) return candidate;
            }
            return null;
        }

        private Vector2 ChestObservationPoint(Vector2 chest)
        {
            var street = game.Arena.Street;
            for (float distance = 1.3f; distance >= .8f; distance -= .15f)
            {
                Vector2 left = chest + Vector2.left * distance;
                if (street.Walkable(left, BloomPlayer.Radius) && street.ClearPath(left, chest)) return left;
                Vector2 right = chest + Vector2.right * distance;
                if (street.Walkable(right, BloomPlayer.Radius) && street.ClearPath(right, chest)) return right;
            }
            return chest;
        }

        private bool IsEquipmentCaseSprite(SpriteRenderer renderer)
        {
            var chest = renderer.transform.parent;
            if (chest?.name != "Equipment case" || chest.parent?.name != "Equipment cases" || renderer.sprite == null)
                return false;

            if (renderer.name == "Closed Case") return renderer.sprite == game.Theme.GetStyle(BloomVisualKind.ClosedCase).Sprite;
            if (renderer.name == "Open Case") return renderer.sprite == game.Theme.GetStyle(BloomVisualKind.OpenCase).Sprite;
            foreach (BloomItem item in Enum.GetValues(typeof(BloomItem)))
                if (renderer.name == BloomGear.Name(item) && renderer.sprite == BloomItemArt.SpriteFor(item, game.Theme)) return true;
            return false;
        }

        private static bool SpriteIsVisible(SpriteRenderer renderer) =>
            renderer != null && renderer.enabled && renderer.gameObject.activeInHierarchy;

        private void CheckEnemySpriteAssignments()
        {
            var riser = game.Theme.GetStyle(BloomVisualKind.Riser).Prefab;
            var skimmer = game.Theme.GetStyle(BloomVisualKind.Skimmer).Prefab;
            Check((riser == null || riser.GetComponentInChildren<SpriteRenderer>()?.sprite != null) &&
                (skimmer == null || skimmer.GetComponentInChildren<SpriteRenderer>()?.sprite != null) &&
                (riser == null || skimmer == null || riser != skimmer),
                "Regular enemy sprite imports are optional and use independent prefabs");
            Check(game.Theme.GetStyle(BloomVisualKind.EliteRiser).Prefab == null &&
                game.Theme.GetStyle(BloomVisualKind.EliteSkimmer).Prefab == null &&
                game.Theme.GetStyle(BloomVisualKind.Warden).Prefab == null,
                "Elite enemies and the Warden retain primitive visual settings");
        }

        private void CheckBasicPlayer()
        {
            var model = game.transform.Find("Bloom World/Player");
            var body = model?.Find("Player Body/Capsule");
            var filter = body?.GetComponent<MeshFilter>();
            var renderer = body?.GetComponent<MeshRenderer>();
            Check(model != null && filter != null && renderer != null
                && filter.sharedMesh == Resources.GetBuiltinResource<Mesh>("Capsule.fbx"),
                "The player's body is a built-in Unity capsule");
        }

        private SpriteRenderer VisibleWeapon(BloomItem item)
        {
            var node = game.transform.Find($"Bloom World/Player/Equipped {BloomGear.Name(item)}");
            var renderer = node?.GetComponent<SpriteRenderer>();
            return renderer != null && renderer.enabled && renderer.gameObject.activeInHierarchy && renderer.sprite != null &&
                renderer.sprite == BloomItemArt.SpriteFor(item, game.Theme) ? renderer : null;
        }

        private bool MeleeArcVisible()
        {
            var arc = game.transform.Find("Bloom World/Combat effects/Melee range");
            var renderer = arc?.GetComponentInChildren<Renderer>();
            return renderer != null && renderer.enabled && renderer.gameObject.activeInHierarchy;
        }

        private static float MeleeWipeSpan(Transform arc)
        {
            var mesh = arc?.GetComponent<MeshFilter>()?.sharedMesh;
            if (mesh == null || mesh.name != "Melee wipe" || mesh.vertexCount < 4) return 0f;
            Vector3[] vertices = mesh.vertices;
            return Vector2.Angle(vertices[0], vertices[vertices.Length - 2]);
        }

        private void CheckThemeFonts()
        {
            var menu = game.Theme.MenuFont;
            var hud = game.Theme.HudFont;
            Check(menu != null && menu.name == "MGS1 Codec", "The theme assigns MGS1 Codec to the menu");
            Check(hud != null && hud.name == "MGS1 HUD", "The theme assigns MGS1 HUD to the gameplay display");

            char[] sample = "AaZz04>•".ToCharArray();
            Check(menu != null && Array.TrueForAll(sample, menu.HasCharacter),
                "The menu font covers the sampled letters, digits, chevron and bullet");
            Check(hud != null && Array.TrueForAll(sample, hud.HasCharacter),
                "The HUD font covers the sampled letters, digits, chevron and bullet");
        }

        private void CheckThemeReplacement()
        {
            var temporaryTheme = ScriptableObject.CreateInstance<BloomTheme>();
            var temporaryRoot = new GameObject("Preview test");
            var template = new GameObject("Replacement visual");
            template.AddComponent<BoxCollider2D>();
            temporaryTheme.SetTestPrefab(BloomVisualKind.Riser, template);
            var preview = new BloomPaint(temporaryRoot.transform, temporaryTheme);
            var replacement = preview.Placeholder(preview.Root, "Riser", BloomVisualKind.Riser, Vector2.one,
                new Vector2(.75f, .9f), 31);
            var instance = replacement.transform.GetChild(0);
            replacement.enabled = false;
            Check(instance.name == "Replacement visual(Clone)" && !instance.GetComponent<BoxCollider2D>().enabled
                && !replacement.transform.gameObject.activeSelf && replacement.transform.localPosition.x == 1f,
                "A replacement prefab follows its placeholder and has no gameplay collider");
            preview.Dispose();
            Destroy(template);
            Destroy(temporaryRoot);
            Destroy(temporaryTheme);
        }

        private void CheckRopeAttachment()
        {
            var line = game.transform.Find("Bloom World/Tension line");
            Vector2 center = game.Player.Position;
            var anchor = game.Player.CurrentAnchor;
            Vector2 expected = center + (anchor.GetValueOrDefault() - center).normalized * BloomPlayer.Radius;
            Check(anchor.HasValue && line != null
                && Vector2.Distance(expected, line.TransformPoint(new Vector3(-.5f, 0f, 0f))) < .025f,
                "The visible rope starts at the player's collision boundary");
            Check(anchor.HasValue && RopeHookPresented(anchor),
                "An attached side-view grapple keeps its visible hook at the anchor");
        }

        private bool RopeHookPresented(Vector2? endpoint)
        {
            game.Player.Present(1f);
            var line = game.transform.Find("Bloom World/Tension line");
            var hook = game.transform.Find("Bloom World/Rope Tip");
            var lineRenderer = line?.GetComponentInChildren<Renderer>(true);
            if (hook == null || lineRenderer == null) return false;

            bool lineVisible = lineRenderer.enabled && lineRenderer.gameObject.activeInHierarchy;
            if (!endpoint.HasValue) return !lineVisible && !hook.gameObject.activeInHierarchy;

            Vector2 expected = endpoint.Value;
            if (!lineVisible || !hook.gameObject.activeInHierarchy || hook == line || hook.IsChildOf(line) ||
                Vector2.Distance(expected, line.TransformPoint(Vector3.right * .5f)) >= .06f ||
                Vector2.Distance(expected, hook.position) >= .06f ||
                Vector2.Dot(hook.right, (expected - game.Player.Position).normalized) <= .99f)
                return false;

            bool upperProng = false, lowerProng = false;
            foreach (var part in hook.GetComponentsInChildren<MeshRenderer>())
            {
                var mesh = part.GetComponent<MeshFilter>()?.sharedMesh;
                if (!part.enabled || part.sharedMaterial == null || mesh == null || mesh.vertexCount < 3 ||
                    part.sortingOrder <= lineRenderer.sortingOrder)
                    continue;
                float sideOffset = hook.InverseTransformPoint(part.bounds.center).y;
                upperProng |= sideOffset > .02f;
                lowerProng |= sideOffset < -.02f;
            }
            return upperProng && lowerProng;
        }

        private static bool SameLayout<T>(T[] first, T[] second)
        {
            if (first.Length != second.Length) return false;
            for (int i = 0; i < first.Length; i++)
                if (!EqualityComparer<T>.Default.Equals(first[i], second[i])) return false;
            return true;
        }

        private static bool IsConnected(BloomArena arena)
        {
            Vector2[] anchors = arena.Anchors;
            if (anchors.Length < 20) return false;
            var seen = new bool[anchors.Length];
            var pending = new System.Collections.Generic.Queue<int>();
            seen[0] = true;
            pending.Enqueue(0);
            int reached = 0;
            while (pending.Count > 0)
            {
                Vector2 pivot = anchors[pending.Dequeue()];
                reached++;
                for (int i = 0; i < anchors.Length; i++)
                {
                    if (seen[i] || Vector2.Distance(pivot, anchors[i]) > BloomPlayer.GrappleRange
                        || !arena.ClearPath(pivot, anchors[i])) continue;
                    seen[i] = true;
                    pending.Enqueue(i);
                }
            }
            return reached == anchors.Length;
        }

        private static bool CoversField(BloomArena arena)
        {
            for (float x = arena.Left; x <= arena.Right; x += 4f)
            for (float y = arena.Floor; y <= arena.Ceiling; y += 3f)
            {
                bool seen = false;
                foreach (Vector2 grip in arena.Anchors)
                    seen |= Vector2.Distance(new Vector2(x, y), grip) <= BloomPlayer.GrappleRange
                        && arena.ClearPath(new Vector2(x, y), grip);
                if (!seen) return false;
            }
            return true;
        }

        private static bool SitesInRooms(BloomArena arena)
        {
            if (arena.Kind == BloomStopKind.Warden)
                return arena.CacheSites.Length == 0 && arena.SupplySites.Length == 0 && arena.Dividers.Length == 0;
            var cacheCounts = new int[arena.AreaCount];
            foreach (Vector2 site in arena.CacheSites)
                cacheCounts[arena.AreaAt(site.x)]++;
            if (arena.SupplySites.Length != arena.AreaCount) return false;
            for (int i = 0; i < cacheCounts.Length; i++)
                if (cacheCounts[i] != 2 || arena.AreaAt(arena.SupplySites[i].x) != i) return false;
            return true;
        }

        private void CheckStreetMapReadability(BloomStreetLayout street)
        {
            Texture2D world = street?.MapTexture;
            Texture2D navigation = street?.NavigationTexture;
            bool aligned = world != null && navigation != null && navigation != world &&
                navigation.filterMode == FilterMode.Point && Mathf.Abs(world.width - 2 * navigation.width) <= 1 &&
                Mathf.Abs(world.height - 2 * navigation.height) <= 1;
            Check(aligned, "Crosswind uses a separate point-filtered navigation map at half the world raster resolution");
            if (!aligned) return;

            BloomStreetRoad sunset = Array.Find(street.Roads, road => road.Name == "Sunset");
            BloomStreetRoad fountain = Array.Find(street.Roads, road => road.Name == "Fountain");
            if (sunset.Points is not { Length: > 10 } || fountain.Points is not { Length: > 6 } ||
                street.Buildings.Length == 0)
                return;

            Texture2D worldPixels = ReadMapPixels(world);
            Texture2D mapPixels = ReadMapPixels(navigation);
            var sunsetSample = RoadSample(sunset, 9, .25f);
            var fountainSample = RoadSample(fountain, 5, .65f);
            float mainContrast = Luminance(MapPixel(worldPixels, street, sunsetSample.Walk)) -
                Luminance(MapPixel(worldPixels, street, sunsetSample.Lane));
            float sideContrast = Luminance(MapPixel(worldPixels, street, fountainSample.Walk)) -
                Luminance(MapPixel(worldPixels, street, fountainSample.Lane));
            Check(mainContrast > .14f && sideContrast > .14f,
                "Broad and narrow Crosswind streets have visibly distinct sidewalks");

            Vector2 roof = Vector2.zero;
            foreach (Vector2 corner in street.Buildings[0].Outline) roof += corner;
            roof /= street.Buildings[0].Outline.Length;
            Color path = MapPixel(mapPixels, street, sunsetSample.Lane);
            Color building = MapPixel(mapPixels, street, roof);
            Color water = MapPixel(mapPixels, street, new Vector2(7f, 10f));
            Check(street.Walkable(sunsetSample.Lane, BloomPlayer.Radius) && !street.Walkable(roof, 0f) &&
                Mathf.Abs(Luminance(path) - Luminance(building)) > .08f && water.b - water.r > .09f &&
                water.b - water.r > path.b - path.r + .04f,
                "The navigation map separates the street, the roof footprint, and the lake at their world positions");
            Destroy(mapPixels);
            Destroy(worldPixels);
        }

        private static (Vector2 Lane, Vector2 Walk) RoadSample(BloomStreetRoad road, int segment, float progress)
        {
            Vector2 first = road.Points[segment];
            Vector2 last = road.Points[segment + 1];
            Vector2 normal = Vector2.Perpendicular((last - first).normalized);
            Vector2 center = Vector2.Lerp(first, last, progress);
            float radius = road.Width * .5f;
            return (center + normal * (radius * .55f), center + normal * (radius + 3f / 8f));
        }

        private static float Luminance(Color color) => color.r * .2126f + color.g * .7152f + color.b * .0722f;

        private static Color MapPixel(Texture2D pixels, BloomStreetLayout street, Vector2 world)
        {
            int x = Mathf.FloorToInt(Mathf.InverseLerp(street.Left, street.Right, world.x) * pixels.width);
            int y = Mathf.FloorToInt(Mathf.InverseLerp(street.Floor, street.Ceiling, world.y) * pixels.height);
            return pixels.GetPixel(x, y);
        }

        private static Texture2D ReadMapPixels(Texture2D source)
        {
            var pixels = new Texture2D(source.width, source.height, TextureFormat.RGBA32, false);
            var previous = RenderTexture.active;
            var target = RenderTexture.GetTemporary(source.width, source.height, 0, RenderTextureFormat.ARGB32);
            try
            {
                Graphics.Blit(source, target);
                RenderTexture.active = target;
                pixels.ReadPixels(new Rect(0f, 0f, source.width, source.height), 0, 0);
                return pixels;
            }
            finally
            {
                RenderTexture.active = previous;
                RenderTexture.ReleaseTemporary(target);
            }
        }

        private IEnumerator Capture(string fileName, bool overview = false, float? playerZoom = null)
        {
            game.Player.Present(1f);
            game.UpdateCamera(.6f);
            var camera = game.View;
            float originalSize = camera.orthographicSize;
            Vector3 originalPosition = camera.transform.position;
            if (overview)
            {
                var arena = game.Arena;
                camera.orthographicSize = Mathf.Max((arena.Right - arena.Left + 7f) / (2f * camera.aspect),
                    (arena.Ceiling - arena.Floor + 4f) * .5f);
                camera.transform.position = new Vector3((arena.Left + arena.Right) * .5f, (arena.Ceiling + arena.Floor) * .5f, -10f);
            }
            else if (playerZoom is float zoom)
            {
                camera.orthographicSize = zoom;
                var center = game.Player.Position + Vector2.up * (zoom > 3f ? 1.25f : .35f);
                camera.transform.position = new Vector3(center.x, center.y, -10f);
            }
            yield return new WaitForEndOfFrame();
            var image = new Texture2D(Screen.width, Screen.height, TextureFormat.RGB24, false);
            image.ReadPixels(new Rect(0, 0, Screen.width, Screen.height), 0, 0);
            image.Apply();
            File.WriteAllBytes(Path.Combine(output, fileName), image.EncodeToPNG());
            Destroy(image);
            camera.orthographicSize = originalSize;
            camera.transform.position = originalPosition;
        }

        private void Check(bool passed, string description)
        {
            if (passed)
                Debug.Log("BLOOM_PASS " + description);
            else
            {
                failures++;
                Debug.LogError("BLOOM_FAIL " + description);
            }
        }
    }
}
#endif
