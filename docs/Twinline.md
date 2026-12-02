# Twinline

Swing on a rope, collect gems, and let go at the right moment.

This is the existing one-button Twinline prototype, organized as an editable Unity project. Its player, anchors, gems, rope, camera, and boundaries are saved in the scene. Reusable prefabs, imported sprites, materials, and sound files live in `Assets`.

The game keeps its red, yellow, and orange geometric style, with a rigid rope and fixed-world anchors.

![Twinline shared-camera gameplay](images/ready.png)

## Open and play

1. In Unity Hub, choose **Add project from disk** and select this folder, which contains `Assets`, `Packages`, and `ProjectSettings`.
2. Open with **Unity 6000.6.9f1**.
3. Open `Assets/Scenes/Flight.unity`.
4. Press **Play**, then **Space** to begin.

| Input | Action |
| --- | --- |
| **Space** on the start or crash screen | Begin or retry |
| Tap **Space** near the glowing anchor | Grab it. The rope keeps your speed and turns it into a swing |
| Hold **Space** while swinging | Charge. A ring fills around the player |
| Release **Space** | Launch along the arc shown on screen. More charge flies farther |
| **H** on the crash screen | Show how to play again |
| **M** | Music on or off |

A how-to-play panel appears before every run, and short prompts appear until you have grabbed and launched a few times.

### Swinging

The rope is rigid, so a swing never gains speed by itself. Speed changes only through gravity, a gentle forward assist that stops you stalling at the bottom, and your charged launch. A full-charge launch always gives the same speed, so launches can't stack up into runaway momentum. While you are on the rope, a faint arc shows exactly where you'd fly if you let go now. The camera is zoomed out and looks ahead in the direction you're flying, so you can't leave the screen sideways. Stay between the red floor and ceiling lines.

Don't hang around. Each anchor allows **2 full swings** (or **7 seconds**) before the rope wears out. As it wears, the rope fades from yellow to red, thins and flickers, and the anchor's glow turns red. Then the rope slips: you drop with whatever speed you have, with no launch, you lose your streak, and that anchor stays greyed out until you grab a different one. Tune **Swings Before Slip** and **Seconds Before Slip** under **No hanging around** (0 turns either off).

### Perfects and gems

Let go while moving **up and forward** with at least half charge and the arc turns gold: that's a **perfect** launch. Timing matters: the charge must start on the same swing you let go on, and you can only sit at full charge for about 0.4 s. Hold longer, or carry the charge through a change of swing direction, and the charge ring turns a dull, flickering red. That charge can't be perfect, though it still launches you (tune **Perfect Hold Grace** and **Perfect Needs Same Swing**). Perfects in a row raise your streak, and each gem is worth 1 + streak. A normal launch or a crash resets the streak.

Every anchor's gems are placed before you play, along the path a perfect launch from that anchor would fly. When you grab an anchor, its gems glide once, smoothly, onto that path for your actual rope length, then stay put. Collecting them means matching the timing and charge the path needs; the gold arc shows when you're on it. After a perfect launch, gems within a short distance drift toward you, so a near miss still counts. Past the hand-placed opening, the course uses a new random seed every run, and each anchor's path uses a slightly different launch angle and charge.

### Look

As you travel, the sky moves from afternoon through sunset and night to dawn, one full day every 320 m, with a sun, a moon and stars at night. After a retry the sky rewinds smoothly to the afternoon. Parallax hills, soft glows on the player, anchors and gems, a motion trail, and spark bursts for grabs, perfect launches, gems and crashes complete the look. It's all built at runtime by `TwinlineAtmosphere`. Set **Cycle Distance** and **Start Phase** there, untick **Day Night Cycle** for a fixed dusk, or untick **Show Atmosphere** on the game to get the plain black look back.

### Soundtrack

The game generates its own looping soundtrack, so there are no music files: a warm pad over an A minor, F, C, G progression, a soft bass and a plucked arpeggio with a light echo. It's quiet on the start screen and fills out while you fly. A kick joins at a perfect streak of 1 and hats at 2. The sound brightens while you charge, a rising chime plays on each perfect launch, and it mellows at night and after a crash. Set **Soundtrack Volume** and **Soundtrack Echo** (0 for no echo), or turn off **Play Generated Soundtrack** on the game, or give **Music Source** your own clip to play that on loop instead.

## Edit the starting scene directly

Open **Assets/Scenes/Flight.unity**, not a `.cs` script. The Hierarchy exposes **Player**, **Main Camera**, **Course**, **Interface (Canvas)**, **Audio**, and **Game Controller** as ordinary scene objects. Use **Twinline → Show Starting Scene For Editing** to frame the starting area in 2D.

See [Start editing the scene](EditableProject.md) for changing visuals, native UI, audio, and gameplay settings through the Inspector.

## Edit the game

Open `Flight.unity` before pressing Play to inspect the saved scene objects. Select the object with `TwinSwingGame` to tune gravity, attachment range, rope limits, anchor spacing, gem spacing, and pump strength in the Inspector.

With **Use Authored Course** enabled, moving the initial anchor instances changes the opening layout, and gems follow their anchors. Retry restores those authored positions. The later endless course uses the controller's spacing settings and seeded placement.

Under **Readable swing**, tune **Maximum Swing Speed**, **Swing Assist**, **Minimum/Maximum Launch Speed**, **Launch Lift**, the **Perfect Launch Angles** and the streak bonus. Under **Gems on perfect arcs**, tune gems per anchor, the arc rope-length and charge ranges, the glide on grab and the near-miss magnet. Under **Swing guides**, turn the launch arc, charge ring, floor and ceiling lines, how-to-play guide or atmosphere on and off. **Randomize Course Each Run** controls whether the endless course changes between runs. Charge timing uses **Charge Hold Delay** and **Pump Charge Time**.

Open `Assets/Scenes/AssetLibrary.unity` to browse the asset gallery. See [the asset library guide](AssetLibrary.md) for prefab editing, sprite replacement, and sound customization.

Normal project opening does not rebuild the authored scene. **Twinline → Build Editable Project** recreates the supplied scene and assets; save a copy of any custom layout before using it.

## Project contents

| Location | Contents |
| --- | --- |
| `Assets/Scenes` | Playable scene and asset gallery |
| `Assets/Prefabs/Gameplay` | Reusable player, anchor, gem, rope, and boundary objects |
| `Assets/Prefabs/UI` | Editable native Canvas interface |
| `Assets/Art/Sprites` | Imported PNG sprites for game objects and optional visual variants |
| `Assets/Art/Materials` | Saved rendering materials |
| `Assets/Audio/SFX` | Imported attachment, release, pickup, and crash cues |
| `Assets/Scripts` | Runtime movement, collision, collection, and course logic |
| `Assets/Editor` | Explicit authoring tools and validation commands |

## Prototype history

The active game is **single-player rope swinging and gem collection**. The earlier cooperative flight scripts remain in the project for reference. The **Twinline → Validate Flight Mechanics** command checks that older mode; it is separate from swing-game verification.

- [Original co-op flight mechanics](Mechanics.md)
- [Design research and playtest questions](../Design-notes.md)
- [Previously published prototype](https://github.com/land-saas/twinline/releases)

## Rope verification

Run **Twinline → Validation → Run All Rope Checks** for the complete saved-project, physics and Play Mode suite. Use **Validate Elastic Rope** for real 2D spring-solver checks of bounce, a fixed pivot, first-press charging, detach/launch distance, focus loss, retry and repeated-catch stability. **Run Swing Play Mode Checks** tests the saved scene in actual Play mode, including rendered rope endpoints, input, collection, collision and retry. Reports and captured frames are written to `Verification/`. These checks do not rebuild or save the authored scene.
