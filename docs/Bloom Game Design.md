# Bloom game design and production plan

## Vision

Bloom is a 2D PC survival roguelite built in Unity 6000.6.9f1. The player is an investigator trying to escape an outbreak. Swing through a town, fight enemies for fuel, and choose equipment for the run. The rope rewards timing and steering. The backpack makes space, item placement, and the choice of what to carry matter.

Crosswind is the playable map. It is a top-down pixel-art town with fixed streets and seed-based variation. Keyboard, mouse, and controllers are supported. This document describes the current Unity project and tracks the work needed to package a game-jam build.

## Run structure

1. Start in Crosswind with a main-hand Hammer, three hearts, one stamina charge, and nine backpack slots.
2. Hunt enemies for dropped fuel and use the rope to reach drops and equipment cases. Decide how long to stay in one area as the threat rises.
3. Collect ten fuel, enter the Depot's extraction ring, and board the transport to win. The first successful extraction unlocks Heavy Strike.
4. At zero HP, the run ends. A retry starts a fresh Crosswind run.

### Map and extraction

Crosswind has a fixed street skeleton, central junction, lake, and landmarks. The seed varies building frontages, selects up to four active chest sites, and rolls some chest contents. House edges accept grapples, and the player can cross roofs while airborne. A distant chest contains the Shotgun, a navigation chest offers the next permanent map, and other finds usually contain repairs. Modules, bag patches, and weapon duplicates are rarer finds.

### Crosswind layout

```mermaid
flowchart LR
    Main["Main Street<br/>Spawn"] --- Foundry["Foundry Square<br/>Central streets"]
    Foundry --- Water["Waterworks<br/>Eastern blocks"]
    Water --- Depot["Depot<br/>Transport and extraction"]
    Foundry --- Shore["Lakeside<br/>Southern route around the water"]
```

The four neighborhoods run west to east. Treat them as landmarks for a free-roaming route. Sunset connects the main districts, and the lakeside streets give the player a southern route around the water. When editing the map, keep an early hook in range of spawn, a clear ground approach to nearby cases, and more than one path from the center to extraction. Test that a player can recover from a missed hook on each route.

### Controls

| Action | Keyboard and mouse | Xbox-style controller |
| --- | --- | --- |
| Move and steer | WASD or arrows | Left stick |
| Aim | Mouse | Right stick |
| Dash in the movement direction | Space | A |
| Fire the grappling hook and build momentum after latching | Hold left mouse button | Hold RT or RB |
| Release the rope and carry tangential speed | Release grapple | Release grapple |
| Aim and attack manually with the main-hand weapon | Tap F or right-click | Tap Y |
| Aim and fire the equipped ranged weapon manually | Tap Q, or hold Q for the AK | Tap LT, or hold LT for the AK |
| Open a case, take revealed gear, or board | E | X |
| Inventory | 5 or I | Right stick click |
| Lift or place a part in inventory | Space or mouse | A |
| Rotate a held part in inventory | R or right mouse button | Y |
| Switch between backpack and stash | Tab | X |
| Use a carried repair kit | 1 | D-pad down |
| Show or hide the unlocked Minimap | 2 | D-pad up |
| Open or close the unlocked Area Map | 3 or M | LB |
| Lift a collected bag patch for placement | 4 | D-pad right |
| Pause or back out | Esc | Start or B, depending on screen |
| Change melee style on the title screen after unlocking Heavy Strike | Tab | Y |

Fast contact from rope momentum defeats regular enemies and damages tougher ones. Equipped weapons automatically aim at the nearest exposed enemy in reach, including while the player holds the rope. The Hammer swings at melee distance. The Shotgun, Pistol, and AK Carbine reload when empty and resume firing when they have a clear target. The AK also repeats shots while the trigger is held outside a rope swing and its release carry. Dash follows movement input and uses the player's last travel direction when stopped. Dash can hit on contact, and a flying hook deals damage to the first enemy in its path. A hook can still attach after hitting an enemy. Houses provide cover. From above a roof, ranged weapons can fire out over the edge.

## Balance baseline

Use these numbers to reproduce the current default balance. Update the table when a tuning change is tested and accepted.

| System | Current settings |
| --- | --- |
| Suit | Starts at three hearts. Regular hits remove one heart. Elite and Warden hits and explosive drone blasts remove two. Hit protection lasts 1 second. |
| Recovery | A level-up or repair kit restores one heart. Carry up to three kits. Each Heart Core adds one filled heart to the run’s maximum, up to five. |
| Dash stamina | Start with one charge. Each Stamina Core adds one filled charge, up to three. Dash spends one charge. Stamina refills at one charge per second after 0.9 seconds without dashing. |
| Enemy health | Regular zombie 3, drone 2, elite 6. Enemy health uses its own damage scale. |
| Hammer and hook | The starting Hammer’s light strike deals 1 damage with 0.38 seconds base recovery. Its Heavy Strike deals 2 with 0.56 seconds after unlock. A hook hit deals 1. Equipped melee strikes add 1 damage from level 4. |
| Crowbar | One hand, 3 damage, 2.92 units reach, 84° sweep, and 0.26 seconds base recovery. Rank II adds 1 damage. |
| Fire Axe | Two hands, 5 damage, 3.05 units reach, 200° sweep, and 0.70 seconds base recovery. Rank II adds 1 damage. |
| Shotgun | Two-handed 2×1 weapon. Five pellets across a 28° spread with a range of 6.2 world units. The center pellet deals 3 damage and each outer pellet deals 1. The default magazine holds two shells. Rank I fires every 0.75 seconds and reloads in 1.70 seconds. Rank II fires every 0.62 seconds, reloads in 1.40 seconds, and adds 1 damage per enemy hit. |
| Pistol | One-handed 1×1 weapon. One round deals 3 damage at up to 7.6 units. Holds six rounds, fires every 0.48 seconds, and reloads in 1.25 seconds. Rank II adds 1 damage. |
| AK Carbine | Two-handed 3×1 automatic weapon. Each round deals 3 damage at up to 10.2 units. Holds eight rounds, fires every 0.18 seconds, and reloads in 1.65 seconds. Rank II adds 1 damage. |
| Experience | Kills grant XP immediately and show yellow points. The HUD bar shows earned and required XP. Riser 1, skimmer 2, elite 3. Level thresholds start at 18 XP and grow by 60% per level, rounded up to whole points and capped at 1,200 XP per level. Each level after the first adds 5.5 percentage points of swing power. |
| Threat | Every 8 kills raises threat one tier throughout the run. Crosswind spawns outside the view with a wave multiplier of `1.20^(threat - 1)` on top of each tier's base pressure. Active limits start at 8, 12, 17, and 22 before gaining 5 slots per tier up to 96. The minimum spawn interval drops from 0.55 seconds at tier 8 to 0.25 seconds at tier 26. The late-wave slot gain, budget, and interval are editable under **Bloom → Edit Gameplay Settings → Combat**. Each tier adds 5% of base body size up to 1.7× and 10% of base attack recovery rate up to 3×. Windup and fuse durations stay fixed. Elites enter at tier 3. The chance of rolling extra elites starts rising at tier 9 and approaches 55%. |
| Drones | Ranged drones spot within 16 units and telegraph fire within 13. Their projectile hits for one heart. Explosive drones rush, warn for 0.62 seconds, and blast for two hearts within 2.6 units. Houses block attacks. Player kills can drop fuel. |
| Equipment chests | Up to four per run. The common chest has a 15% base chance for gear and the supply chest has a 45% base chance. The remaining outcomes are repair kits. |
| Supply drops | A level-up calls a parachute drop onto nearby walkable ground if no earlier drop is unclaimed. Eligible drops offer a Heart Core and then a Stamina Core while their respective capacities are still at the starting values. Other drops have a 25% base gear chance. Opening and collecting are separate interactions. |
| Fuel | Each enemy kill has a 5% chance to drop one unit. Pick it up on the ground. Extraction takes ten units, averaging about 200 kills if every drop is recovered. |

### Backpack and equipment

The starting 3×3 copper grid holds shaped parts. The player has two hands. The starter Hammer uses one hand and zero grid cells. Passive modules pack into the first fit or wait in the stash. Found weapons go straight to the stash. The stash shows owned, unpacked gear and any pending patch. Lift, rotate, and pack a weapon to equip it. A second copy upgrades an item to Rank II. Only packed gear grants its effect. A passive link applies when parts share an edge, including an edge with a packed weapon. The bottom toolbar starts empty and shows collected Repair Kits and Bag Patches. Inventory and unlocked maps use their own shortcuts. The HUD shows one heart per point of health capacity above the toolbar, with empty hearts for missing health.

| Item | Default footprint | Effect |
| --- | --- | --- |
| Reel | 2×2 | +12% swing power per rank, +6 percentage points when linked |
| Coil | Three-cell L | +15% melee rate per rank, +7 percentage points when linked |
| Capacitor | 3×1 | −12% dash cooldown per rank, a further −6 percentage points when linked |
| Shotgun | 2×1 | Occupies both hands while packed by default. Rare supply loot can contain its duplicate for Rank II. Changing the hand cost to one in Unity allows it to share the loadout with the Hammer. |
| Pistol | 1×1 | One-handed ranged weapon. Can be packed alongside the Hammer or Crowbar. |
| AK Carbine | 3×1 | Two-handed automatic weapon. Stows the starter Hammer while packed. |
| Crowbar | 2×1 | One-handed melee replacement with a fast, narrow sweep. |
| Fire Axe | Three-cell L | Two-handed melee replacement with a wide, heavy sweep. |
| Bag patch | L and straight strip (3 cells), square and T (4 cells) | Lift from the stash or press **4**, then rotate and attach to a free edge. Carry one unattached patch at a time and attach up to three within a 5×5 backpack area. |

The default expansion limit is two patches. You can carry one pending patch at a time. Patches can attach above, below, or beside the current grid. The default bounds can reach 5×5 while the number of usable cells depends on the actual attached shapes. Empty corners of the grid are unavailable for packing.

## Economy and persistence

| Resource | Source | Use and lifetime |
| --- | --- | --- |
| Fuel | Enemy kills are the source. Move through the gold drop to collect it. | Gates the transport at ten and resets each run. |
| Equipment | Open a discovered case and interact again to claim its contents. | Consumes space while packed. Modules, ranks, bag patches, and repair kits reset on a new run. |
| XP, level, threat | Enemy kills award XP for player levels and count toward kill-based threat tiers. | Reset on a new run. |
| Suit HP | Full at run start. Level-ups and repair kits restore health. | Spending a kit consumes one from the utility slot. |
| Navigation unlocks | The navigation chest offers the Minimap first and the Area Map on a later run. | Persist between runs. The maps show Crosswind and discovered resources. |
| Heavy Strike | Collect ten fuel and extract successfully. | Persists between runs and can be selected from the title screen. |

The current build uses cases for item progression and enemy drops for extraction. Permanent unlocks and sound preference are stored locally. Shops, currency, crafting, saved mid-run progress, and multiple save slots are outside the current build scope.

## Unity authoring

| What to edit | Entry point | What to verify after editing |
| --- | --- | --- |
| Playable scene | **Bloom → Open Game Scene**, then **Play** | Start screen, spawn, case prompts, navigation, and end screen |
| Crosswind | **Bloom → Edit Town Layout** | Move candidate chest sites in Scene view. Verify their spacing and routes. Run **Bloom → Validate Town Layout** after edits. |
| Movement and combat balance | **Bloom → Edit Gameplay Settings** | Grapple reach, swing release, dash stamina, enemy HP, starting hearts, and recovery |
| Progression and loot | **Bloom → Edit Gameplay Settings → Combat / Supply** | XP thresholds, kills per threat tier, wave pacing, chest cap, and gear odds |
| Fuel economy | **Bloom → Edit Gameplay Settings → Fuel** | Enemy drop chance and extraction quota |
| Backpack | **Bloom → Edit Gameplay Settings → Backpack** | Starter grid, module dimensions, Shotgun hand cost, patch limits, rotated placement, overlap, and edge links |
| Art and UI | **Bloom → Edit Theme** | Backpack palette, weapon sprites, Shotgun muzzle frames, item sprites, fuel markers, fonts, and enemy sprites |
| Desktop builds | **Bloom → Build → macOS** or **Windows x64** | Run the exported build from a clean start. Record the Unity version, revision, platform, and any remaining issues. |

For repeatable map changes, select the **Bloom** scene object, enable **Start At Town In Editor**, and reuse the same seed in the town editor. Duplicate the Town, Gameplay, or Theme asset before a larger experiment and assign the copy on the scene’s Bloom object. See the project README for scene setup and the asset credits for third-party art. [Project README](../README.md)

## Production checklist

Use this table at each balance pass. Keep the acceptance checks visible, then record an issue and a reproduction seed when one fails.

| Milestone | State | Acceptance checks |
| --- | --- | --- |
| Core run | Implemented | Start in Crosswind, kill enemies, collect their drops, verify the transport stays locked at nine, then extract at ten and retry from a loss. |
| Rope impacts | Implemented | Swing through a regular enemy at speed, then verify a tougher enemy takes damage. Check that slow contact does not trigger a rope impact. |
| Weapon attacks | Implemented | Verify close Hammer hits, clear Shotgun hits at range, cover, and an automatic reload followed by resumed fire. Check the Hammer wipe, muzzle flash, individual pellets, and the ammo display. |
| Drones and supply drops | Implemented | Verify off-screen spawns, ranged aim, explosive warnings, cover, and both death sequences. Check a parachute descent and loot collection after leveling up. |
| Gear and progression | Implemented | Earn and rotate a bag patch, pack gear across test layouts, verify rank and links, and verify that Heart Cores raise capacity to five. |
| Readability and feel pass | Next | Check the first minute with a new player. Record where they miss the rope latch, fuel prompt, case interaction, stash, or extraction. Test mouse and controller separately. |
| Balance pass | Planned | Test different seeds and loadouts. Record time to ten fuel, kills, drops collected, repairs spent, and cause of death. Change one tuning group per pass and play the same seeds again. |
| Game-jam candidate | Planned | Build a clean checkout on the target platforms. Complete an extraction with released settings, include controls and credits, and verify the archive launches outside Unity. |

Start regression checks with the authored town validation and the existing `BloomPlaytest` runner. Review the fuel drop, bag patch, combat, and extraction frames produced by the runner. Follow with manual testing for feel and physical controller inputs. Until the game-jam candidate passes, keep new content behind the core readability and balance work.

## Deferred scope

Keep production focused on the Crosswind run, enemy readability, and equipment balance.
