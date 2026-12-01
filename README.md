# Bloom

A 2D survival roguelite built in Unity 6000.6.9f1. Swing through Crosswind, a top-down pixel-art town based on Echo Park’s angled streets, central junction, and lakeside park. Hunt enemies for fuel and escape in the transport.

Open **Assets/Scenes/Bloom.unity** and press **Play**, or choose **Bloom → Open Game Scene** in Unity.

[Game design and production plan](docs/Bloom%20Game%20Design.md)

| Action | Keyboard / mouse | Xbox-style controller |
| --- | --- | --- |
| Walk and steer in Crosswind | WASD or arrows | Left stick |
| Dash toward aim | Space | A |
| Aim | Mouse | Right stick |
| Aim and attack manually with the main-hand weapon | Tap F or right-click | Tap Y |
| Aim and fire the equipped Shotgun manually | Tap Q | Tap LT |
| Fire the rope in the aimed direction and hold through the swing | Hold left mouse button | Hold RT or RB |
| Open a case, then take its contents | E | X |
| Board inside the extraction ring | E | X |
| Pause | Esc | Start |
| Open or close inventory | I | Right stick click |
| Move a held module or bag patch | WASD, arrows, or mouse | Left stick or D-pad |
| Rotate a held module or bag patch in inventory | R or right click | Y |
| Switch backpack and stash focus | Tab | X |
| Use a carried repair kit | 1 | D-pad down |
| Show or hide the unlocked Minimap | 2 | D-pad up |
| Open or close the unlocked Area Map | 3 or M | LB |
| Change melee style on the title screen after unlocking Heavy Strike | Tab | Y |

Aim and press grapple to fire the hook in that direction. In Crosswind, the hook catches wherever it reaches a house edge. It deals 1 damage to the first enemy it hits and can still latch on the same throw. After a miss, release and press again. Keep holding after a catch to build speed and watch the rope turn gold. Steer along the arc to build speed faster, then let go to launch along the tangent.

Crosswind keeps its streets and landmarks between runs. Building frontages, active chest positions and contents, and enemy fuel drops vary with the seed. The **Minimap** adds a small HUD map. The **Area Map** opens a larger view of Crosswind with discovered drops and cases. A navigation chest unlocks the Minimap first and the Area Map on a later run. Both unlocks persist.

Build speed on the rope and swing through enemies. A fast impact defeats regular enemies and damages tougher ones. The starting Hammer swings automatically when an enemy comes within reach. An equipped Shotgun aims at nearby enemies with a clear shot and reloads automatically after two shots by default. While holding the rope or carrying its momentum, attacks require a clear target in range. An aimed dash can also hit on contact. Enemy kills award XP immediately and show it as yellow dots.

Ranged drones spot the player from a distance, hang back, and telegraph their shots. Explosive drones rush in and flash before detonating. Every 8 kills raises threat. Waves grow from 8 active enemies at threat 1 to 22 at threat 4. Higher tiers also bring larger bodies, harder hits, and shorter recovery between attacks. Regular hits start at 8 HP, tracking drone shots at 6 HP, and explosive blasts at 16 HP. The yellow XP bar tracks a separate player level. It starts at 18 XP and grows by 60% per level up to 1,200 XP per level. A level-up can call a parachute drop nearby when the previous one has been collected. Once it lands, press **E** to open it and **E** again to collect the loot.

Each enemy kill has a **5%** chance to drop **one fuel**. Move through the gold marker to collect it. Collect **10 fuel**, reach the Depot, and press **E** or **X** inside the extraction ring to win. Enemies enter from off-screen and keep coming until you board.

Crosswind contains up to four seeded chests. Press **E** beside a chest to reveal its item, then press **E** again to take it. New modules pack into the backpack if they fit, and overflow goes to the stash. Matching parts upgrade to rank II.

Carry up to three Repair Kits. Click **Repair** on the bottom toolbar or press **1** to restore up to 40 HP while playing. Each level-up restores up to 20 HP. At full health, the kit stays in your inventory.

Open **Inventory** from the toolbar or pause menu, or press **I**. The stash shows collected, unpacked gear and pending bag patches. Drag modules between the grid and stash, or use **Space / A** to lift and place them. Only packed modules grant bonuses. Modules that share an edge gain a link bonus for swing power, melee speed, or dash recharge. Repair kits and maps have their own utility slots. The backpack, ranks, and repair kits reset on a new run. The first successful extraction unlocks Heavy Strike for future runs.

Bag patches are rare gear drops. They wait in the stash one at a time. Lift one, rotate it, and attach it along an empty edge. The default backpack starts with nine slots, and each L-shaped patch adds three usable slots for the run.

The Crowbar and Fire Axe are rare gear finds. Pack the one-handed Crowbar in two cells for quick, narrow swings. Pack the two-handed Fire Axe in three L-shaped cells for a wider, heavier sweep. Stash an equipped weapon to free its hands before packing a conflicting one. A duplicate upgrades its damage to Rank II. [Weapon sprite pack](https://majorhn.itch.io/32x32-pixel-weapons-for-rpg-free)

The Reel adds 12% swing power per rank, the Coil adds 15% melee speed, and the Capacitor cuts dash cooldown by 12%. Sharing an edge with another module adds 6, 7, or 6 percentage points respectively. See the current rank and link effects when inspecting a module.

Find the Shotgun in a chest farther into town. A rare duplicate can upgrade it to Rank II. Open the backpack, lift the Shotgun from the stash, and pack it into two adjacent slots. The Shotgun uses both hands by default. Stash it to bring the Hammer back. Edit capacity and reload timing under **Bloom → Edit Gameplay Settings → Combat → Shotgun**, and hand cost under **Backpack**. Edit the muzzle sprites under **Bloom → Edit Theme → Weapon effects**.

## Edit the Unity project

Open the folder containing `Assets`, `Packages`, and `ProjectSettings` in Unity Hub with **6000.6.9f1**. In Unity, choose **Bloom → Open Game Scene**.

- **Bloom → Edit Town Layout** opens Crosswind’s layout asset and Scene view tools. Drag its handles to edit roads, the lake, authored houses, spawn, transport, and candidate chest sites. Press **Cmd/Ctrl+Z** to undo scene handle edits.
- **Bloom → Edit Gameplay Settings** opens the balance asset. **Combat** contains XP, threat, wave, and drone settings. **Supply** contains the chest cap and gear odds. **Fuel** contains the extraction quota and enemy drop chance. **Backpack** contains the starting grid, bag patch footprint and limits, module footprints, and rank and link bonuses.
- **Bloom → Edit Theme** opens the visual asset. Set the menu and HUD fonts, camera color, interface colors, and **Backpack Palette**. Expand a named slot such as **Player**, **Riser**, **Grip**, or **Closed Case** to edit its primitive or assign a visual prefab. Use **Prefab Scale** to fit the art.

The full outline of every house in Crosswind is grappleable. Suggested aim points are visible in the town editor. For hand-placed houses, disable **Generate Frontages**, or bake the currently previewed houses before adjusting them. The layout window can also bake guides as extra point anchors. Use **Assign to Game** for a new layout, then save the layout asset and the scene before entering Play mode.

To iterate on a repeatable layout, select the **Bloom** object in the scene and enable **Start At Town In Editor**. Use the same run seed in the town editor. Run **Bloom → Validate Town Layout** after moving boundaries, cases, or hooks.

Author visual prefabs around their origin, with a roughly one-unit footprint in the XY plane. For strokes such as ground and rope, the X axis follows the line. To keep a separate version of a map, balance pass, or theme, duplicate its asset and assign the copy to the matching field on the **Bloom** scene object.

Build from **Bloom → Build → Windows x64** or **Bloom → Build → macOS**.

Regular Risers and Skimmers use Bloom’s overhead zombie sprites. To try optional local art, choose **Bloom → Import Local Enemy Sprites…** in Unity and select the original [Zombie Apocalypse Tileset ZIP by Ittai Manero](https://ittaimanero.itch.io/zombie-apocalypse-tileset). Use a local theme copy with the Riser and Skimmer prefab fields cleared to preview the imported sprites. The importer saves the art in Git-ignored folders.

Drone rotor and death sprites are from RUOK’s CC0 pack. Supply drops use a parachute by knik1985 and crate art by Kutejnikov. Wooden loot chests use Blarumyrran’s matching open and closed sprites. [Pixel Art Drone](https://opengameart.org/content/pixel-art-drone) · [Pixel Parachute Anim](https://opengameart.org/content/pixel-parachute-anim) · [16×16 Boxes, Crates, Chests](https://opengameart.org/content/16x16-boxes-crates-chests) · [Treasure Chests](https://opengameart.org/content/treasure-chests-32x32-and-16x16)

Choose **Bloom → Import Local UI Buttons…** and select `Freebuttons.zip` to use ToffeeCraft’s retro button skin. The importer saves the sheet in a Git-ignored folder, and the repository ships with Bloom’s built-in button style. [ToffeeCraft UI pack and license](https://toffeecraft.itch.io/ui)

Gear and utility sprites are from Supernova Files’ Modern Items Asset Pack, with shotgun art by PixelShack. Change them under **Bloom → Edit Theme** in each item’s visual slot. **Bloom → Import Local Repair Sprite…** assigns the red kit from `items_7.png` in your local project. [Modern Items](https://supernovafiles.itch.io/modern-items-asset-pack) · [Shotguns](https://opengameart.org/content/shotguns) · [Included credits](Assets/StreamingAssets/Bloom%20Item%20Sprite%20Credits.txt)

The UI uses Andrew Gleeson’s unmodified MGS1 Codec and MGS1 HUD fonts under CC BY-SA 4.0. [Font pack](https://gleeson.itch.io/mgs1-fonts) · [License](https://creativecommons.org/licenses/by-sa/4.0/) · [Included credits](Assets/StreamingAssets/Bloom%20Font%20Credits.txt)
