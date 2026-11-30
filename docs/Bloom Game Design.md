# Bloom game design and production plan

## Vision

Bloom is a 2D PC road-trip roguelite built in Unity 6000.6.9f1. The player is an investigator trying to escape an outbreak. Swing through a town, scavenge fuel and equipment, then take a route through an airborne road stop and a boss encounter. The rope should reward good timing and steering. The backpack should make space, item placement, and the choice of what to carry matter.

The opening is a readable top-down pixel-art town. The route then shifts to side-on traversal and combat. Keyboard and mouse and controllers are supported. This document describes the current Unity project and tracks the work needed to package a game-jam build.

## Run structure

1. Start in Crosswind with a main-hand Hammer, 100 HP, and nine backpack slots.
2. Use the rope to reach fuel and cases. Decide when to stop scavenging as the threat rises.
3. Gather enough fuel to call the transport, enter the extraction ring, and board.
4. Pick one of two middle stops. Enter with the suit health, equipment, backpack, and level earned so far.
5. Defeat the Warden at the third stop and board the final transport. At zero HP, the trip ends and a new trip starts fresh.

### Maps and extraction

| Stop | Layout and role | Fuel | Departure reward |
| --- | --- | --- | --- |
| Crosswind | Fixed street skeleton, central junction, lake and landmarks. Seeded case and fuel offsets add variation. House edges are grappleable, and the player can cross rooftops while airborne. | 4 | Restore 20 HP |
| Relay | Seeded side-view rooms, aerial hooks, and divider openings. | 3 | Restore 20 HP |
| Spillway | Side-view route with more airborne enemies. | 4 | Add 15% swing power for the rest of the trip |
| Switchyard | Side-view route with shorter enemy spawn intervals and more elites. | 4 | Multiply melee rate by 1.15 for the rest of the trip |
| Reservoir | Side-view route with a higher fuel requirement and frequent airborne enemies. | 5 | Restore up to 40 HP |
| Warden | Final side-view arena. Read the boss telegraph before its aimed projectile spreads, use openings to deal damage, and extract after the fight. | Boss defeat | Unlock Heavy Strike for later trips |

The route seed chooses a pair of middle stops from Relay, Spillway, Switchyard, and Reservoir. Side-view seeds set hook locations, room openings, fuel and equipment. Crosswind stays the first stop so players can learn the layout and find nearby tools. The first module, first bag patch, and shotgun are separate cases near the spawn. The town also offers both navigation tools and a repair kit by default.

### Crosswind layout

```mermaid
flowchart LR
    Main["Main Street<br/>Spawn and early cases"] --- Foundry["Foundry Square<br/>Central streets"]
    Foundry --- Water["Waterworks<br/>Eastern blocks"]
    Water --- Depot["Depot<br/>Transport and extraction"]
    Foundry --- Shore["Lakeside<br/>Southern route around the water"]
```

The four neighborhoods run west to east. Treat them as landmarks for a free-roaming route. Sunset connects the main districts, and the lakeside streets give the player a southern route around the water. When editing the map, keep an early hook in range of spawn, a clear ground approach to nearby cases, and more than one path from the center to extraction. Test that a player can recover from a missed hook on each route.

### Controls

| Action | Keyboard and mouse | Xbox-style controller |
| --- | --- | --- |
| Move and steer | WASD or arrows in town, A/D or left/right at side-view stops | Left stick |
| Aim | Mouse | Right stick |
| Dash in town, jump or air dash at side-view stops | Space | A |
| Fire the grappling hook and build momentum after latching | Hold left mouse button | Hold RT or RB |
| Release the rope and carry tangential speed | Release grapple | Release grapple |
| Swing the main-hand Hammer | F or right mouse button | Y |
| Fire the equipped Shotgun | Q | LT |
| Open a case, take revealed gear, siphon fuel, or board | E | X |
| Inventory | I | Right stick click |
| Lift or place a part in inventory | Space or mouse | A |
| Rotate a held part | R or right mouse button | Y |
| Switch between backpack and stash | Tab | X |
| Area map after unlock | M | LB |
| Pause or back out | Esc | Start or B, depending on screen |

Swinging into an enemy can trigger the equipped Hammer automatically. Aimed Hammer attacks and dash hits give the player other close-range options. Packing the Shotgun uses both hands and puts the Hammer away. The Shotgun gets its own fire input and recovery timer. Stash it to bring the Hammer back. The hook can hit the first enemy along its flight path and still attach afterward. Building, divider, and arena boundaries matter when aiming ranged attacks.

## Balance baseline

Use these numbers to reproduce the current default balance. Update the table when a tuning change is tested and accepted.

| System | Current settings |
| --- | --- |
| Suit | Starts at 100 HP, shown with a continuous bar. Enemy contact and hostile bolts deal 20 HP. Hit protection lasts 1 second. |
| Recovery | A level-up or standard recovery stop restores up to 20 HP. A repair kit or Reservoir reward restores up to 40 HP. Carry up to three kits. |
| Enemy health | Regular 2, elite 6, Warden 38. Enemy health uses its own damage scale. |
| Hammer and hook | The starting Hammer’s light strike deals 2 damage with 0.38 seconds base recovery. Its Heavy Strike deals 4 with 0.56 seconds after unlock. A hook hit deals 1. Hammer strikes add 1 damage from level 4. |
| Shotgun | Two-handed 2×1 rotatable weapon at default settings. Five pellets across a 28° spread, 6.2 world units of range, and 1 damage per pellet. Rank I recovery is 1.35 seconds. Rank II recovery is 1.10 seconds and it adds 1 damage per enemy hit. |
| Experience | Kills grant XP immediately and show yellow points. Riser 1, skimmer 2, elite 3, boss 8. The first level takes 3 XP, then the threshold rises by 2 per level. Each level after the first adds 5.5 percentage points of swing power. |
| Threat | Rises with level, stop depth, town progress, and every 45 seconds in a stop. Enemies spawn outside the current view. |

### Backpack and equipment

The starting 3×3 copper grid holds shaped parts. The player has two hands. The starter Hammer uses one hand and zero grid cells. Passive modules pack into the first fit or wait in the stash. The Shotgun goes straight to the stash so picking it up keeps the starter loadout. Lift, rotate, and pack it to switch weapons. A second copy upgrades an item to Rank II. Only packed gear grants its effect. A passive link applies when parts share an edge, including an edge with a packed weapon. Repair kits and navigation tools have separate utility slots.

| Item | Default footprint | Effect |
| --- | --- | --- |
| Reel | 2×2 | +12% swing power per rank, +6 percentage points when linked |
| Coil | Three-cell L | +15% melee rate per rank, +7 percentage points when linked |
| Capacitor | 3×1 | −12% dash cooldown per rank, a further −6 percentage points when linked |
| Shotgun | 2×1 | Occupies both hands while packed by default. A later road case can provide Rank II. Changing the hand cost to one in Unity allows it to share the loadout with the Hammer. |
| Bag patch | Three-cell L | Lift from the stash, rotate and attach to an empty edge. Each adds three usable slots. Attached patches stay in place for the trip. |

The default expansion limit is two patches. You can carry one pending patch at a time. Patches can attach above, below, or beside the current grid. The default bounds can reach 5×5 while the number of usable cells depends on the actual attached shapes. Empty corners of the grid are unavailable for packing.

## Economy and persistence

| Resource | Source | Use and lifetime |
| --- | --- | --- |
| Fuel | Loose pickups and timed reserves. Reserve siphoning requires the player to land and stay in reach. | Gates the current transport. Resets at each stop. |
| Equipment | Open a discovered case and interact again to claim its contents. | Consumes space while packed. Modules, stashed equipment, ranks, bag patches, and repair kits carry between stops and reset on a new trip. |
| XP, level, threat | Enemy kills and progress through a trip. | Level and XP carry between stops. A new trip resets progression. |
| Suit HP | Full at trip start. Level-ups, recovery stops, and repair kits restore health. | Damage persists across stops. Spending a kit consumes one from the utility slot. |
| Navigation unlocks | Find the Minimap and Area Map in cases. | Persist between trips. The maps show the current stop and discovered resources. |
| Heavy Strike | Complete a trip by defeating the Warden and extracting. | Persists between trips and can be selected from the title screen. |

The current build uses cases and route rewards for item progression. Permanent unlocks and sound preference are stored locally. Shops, currency, crafting, saved mid-trip progress, and multiple save slots are outside the current build scope.

## Unity authoring

| What to edit | Entry point | What to verify after editing |
| --- | --- | --- |
| Playable scene | **Bloom → Open Game Scene**, then **Play** | Start screen, spawn, case prompts, navigation, and end screen |
| Crosswind | **Bloom → Edit Town Layout** | Move case and fuel positions in Scene view. Run **Bloom → Validate Town Layout** after edits. The sixth case is reserved for the shotgun on this map. |
| Movement and combat balance | **Bloom → Edit Gameplay Settings** | Grapple reach, swing release, dash cooldown, enemy HP, incoming damage, recovery, and fuel quotas |
| Backpack | **Bloom → Edit Gameplay Settings → Backpack** | Starter grid, module dimensions, Shotgun hand cost, patch limits, rotated placement, overlap, and edge links |
| Art and UI | **Bloom → Edit Theme** | Backpack palette, Hammer and Shotgun visuals, item sprites, existing fuel markers, fonts, enemy sprites, and legible feedback at the game’s window sizes |
| Desktop builds | **Bloom → Build → macOS** or **Windows x64** | Run the exported build from a clean start. Record the Unity version, revision, platform, and any remaining issues. |

For repeatable map changes, select the **Bloom** scene object, enable **Start At Town In Editor**, and reuse the same seed in the town editor. Duplicate the Town, Gameplay, or Theme asset before a larger experiment and assign the copy on the scene’s Bloom object. See the project README for scene setup and the asset credits for third-party art. [Project README](../README.md)

## Production checklist

Use this table at each balance pass. Keep the acceptance checks visible, then record an issue and a reproduction seed when one fails.

| Milestone | State | Acceptance checks |
| --- | --- | --- |
| Core trip | Implemented | Start, scavenge, depart Crosswind, choose a road stop, defeat the Warden, extract, and retry from a loss. |
| Gear and progression | Implemented | Earn and rotate a bag patch, pack all four gear types across test layouts, verify rank and links, verify the Shotgun takes both hands, stash it to restore Hammer attacks, and verify that healing clamps at 100 HP. |
| Readability and feel pass | Next | Check the first minute with a new player. Record where they miss the rope latch, fuel prompt, case interaction, stash, or extraction. Test mouse and controller separately. |
| Balance pass | Planned | Test different route seeds and loadouts. Record time to first departure, fuel left behind, repairs spent, cause of death, and boss attempts. Change one tuning group per pass and play the same seeds again. |
| Game-jam candidate | Planned | Build a clean checkout on the target platforms. Complete a full trip with released settings, include controls and credits, and verify the archive launches outside Unity. |

Start regression checks with the authored town validation and the existing `BloomPlaytest` runner. Review the example route, bag patch, combat, and extraction frames produced by the runner. Follow with manual testing for feel and physical controller inputs. Until the game-jam candidate passes, keep new content behind the core readability and balance work.

## Deferred scope

Additional town layouts, more equipped items and enemies, alternate bosses, and 2.5D chapters are possible follow-ups after the first trip holds up in playtesting. Each addition should solve a recorded playtest need or add a distinct route or inventory decision.
