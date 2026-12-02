# Bloom

A 2D survival roguelite built in Unity 6000.6.9f1. Swing through Crosswind, a top-down pixel-art town based on Echo Park’s angled streets, central junction, and lakeside park. Hunt enemies for fuel and escape in the transport.

Open **Assets/Scenes/Bloom.unity** and press **Play**, or choose **Bloom → Open Game Scene** in Unity.

[Game design and production plan](docs/Bloom%20Game%20Design.md)

| Action | Keyboard / mouse | Xbox-style controller |
| --- | --- | --- |
| Walk and steer in Crosswind | WASD or arrows | Left stick |
| Dash in the movement direction | Space | A |
| Aim | Mouse | Right stick |
| Aim and attack manually with the main-hand weapon | Tap F or right-click | Tap Y |
| Aim and fire the equipped ranged weapon manually | Tap Q, or hold Q for the AK | Tap LT, or hold LT for the AK |
| Fire the rope in the aimed direction and hold through the swing | Hold left mouse button | Hold RT or RB |
| Open a case, then take its contents | E | X |
| Board inside the extraction ring | E | X |
| Pause | Esc | Start |
| Open or close inventory | 5 or I | Right stick click |
| Move a held module or bag patch | WASD, arrows, or mouse | Left stick or D-pad |
| Rotate a held module or bag patch in inventory | R or right click | Y |
| Switch backpack and stash focus | Tab | X |
| Use a carried repair kit | 1 | D-pad down |
| Show or hide the unlocked Minimap | 2 | D-pad up |
| Open or close the unlocked Area Map | 3 or M | LB |
| Lift a collected bag patch for placement | 4 | D-pad right |
| Change melee style on the title screen after unlocking Heavy Strike | Tab | Y |

Aim and press grapple to fire the hook in that direction. In Crosswind, the hook catches wherever it reaches a house edge. It deals 1 damage to the first enemy it hits and can still latch on the same throw. After a miss, release and press again. Keep holding after a catch to build speed and watch the rope turn gold. Steer along the arc to build speed faster, then let go to launch along the tangent.

Crosswind keeps its streets and landmarks between runs. Building frontages, active chest positions and contents, and enemy fuel drops vary with the seed. The **Minimap** adds a small HUD map. The **Area Map** opens a larger view of Crosswind with discovered drops and cases. A navigation chest unlocks the Minimap first and the Area Map on a later run. Both unlocks persist.

Build speed on the rope and swing through enemies. A fast impact defeats regular enemies and damages tougher ones. The starting Hammer swings automatically when an enemy comes within reach and takes three hits to defeat a full-health regular zombie. Equipped ranged weapons aim at exposed enemies in range and reload automatically. While holding the rope or carrying its momentum, attacks require a clear target in range. Dash follows your movement input and uses your last travel direction when stopped. A dash can hit on contact. Enemy kills award XP immediately and show it as yellow dots.

Ranged drones spot the player from a distance, hang back, and telegraph their shots. Explosive drones rush in and flash before detonating. Every 8 kills raises threat one tier for the whole run. Waves grow from 8 active enemies at threat 1 to 22 at threat 4, then gain 5 more slots per tier up to the default budget of 96. Above threat 8, spawns speed up toward one every quarter second. Higher tiers bring larger bodies and shorter recovery between attacks, then steadily increase the elite share from threat 9 onward. The XP bar above the toolbar tracks a separate player level. It starts at 18 XP and grows by 60% per level up to 1,200 XP per level. A level-up can call a parachute drop nearby when the previous one has been collected. Once it lands, press **E** to open it and **E** again to collect the loot.

Each enemy kill has a **5%** chance to drop **one fuel**. Move through the gold marker to collect it. Collect **10 fuel**, reach the Depot, and press **E** or **X** inside the extraction ring to win. Enemies enter from off-screen and keep coming until you board.

Crosswind contains up to four seeded chests. Press **E** beside a chest to reveal its item, then press **E** again to take it. New modules pack into the backpack if they fit, and overflow goes to the stash. Matching parts upgrade to rank II.

Start with three hearts above the toolbar. Damage empties hearts and healing refills them. A regular hit costs one heart. Elite hits, Warden attacks, and explosive drone blasts cost two. Heart Cores add one filled heart to your capacity, up to five for the run. The first eligible level-up airdrop supplies a Core if you still have your starting capacity.

Carry up to three Repair Kits. Click **Repair** on the bottom toolbar or press **1** to regain one heart. Level-ups also restore one heart. Start with one dash stamina charge. Each Stamina Core adds one filled charge, up to three for the run. Stamina begins refilling 0.9 seconds after the last dash at one charge per second.

The toolbar starts empty. Collected Repair Kits appear in slot **1** and collected Bag Patches in slot **4**. Open **Inventory** from the pause menu or press **5** or **I**. Map and inventory controls work independently of the toolbar. The stash shows collected, unpacked gear and pending bag patches. Drag modules between the grid and stash, or use **Space / A** to lift and place them. Only packed modules grant bonuses. Modules that share an edge gain a link bonus for swing power, melee speed, or dash recharge. The backpack, ranks, and repair kits reset on a new run. The first successful extraction unlocks Heavy Strike for future runs.

Bag patches are rare finds in chests and airdrops. The L and straight strip add three cells each. The 2×2 square and T add four each. Carry one unattached patch at a time in the stash or lift it with **4**. Rotate it and attach it to a free backpack edge. The default backpack starts with nine cells and can take up to three patches within a 5×5 area.

The Crowbar and Fire Axe are rare gear finds. Pack the one-handed Crowbar in two cells for quick, narrow swings. Pack the two-handed Fire Axe in three L-shaped cells for a wider, heavier sweep. Dropping a stashed weapon in a valid grid position automatically returns conflicting weapons to the stash. A duplicate upgrades its damage to Rank II.

The Reel adds 12% swing power per rank, the Coil adds 15% melee speed, and the Capacitor cuts dash cooldown by 12%. Sharing an edge with another module adds 6, 7, or 6 percentage points respectively. See the current rank and link effects when inspecting a module.

Find the Shotgun in a chest farther into town. It uses two hands and two backpack cells, and fires a two-shell spread. The Pistol and AK Carbine are rarer finds in chests and airdrops. The one-cell, one-handed Pistol holds six rounds. The longer-range AK uses two hands and three cells, and fires continuously from its eight-round magazine while you hold the trigger. A duplicate upgrades the matching weapon to Rank II. Pack one ranged weapon at a time. Edit damage, magazine sizes, and reload timing under **Bloom → Edit Gameplay Settings → Combat** and muzzle art under **Bloom → Edit Theme → Weapon effects**.

## Edit the Unity project

Open the folder containing `Assets`, `Packages`, and `ProjectSettings` in Unity Hub with **6000.6.9f1**. In Unity, choose **Bloom → Open Game Scene**, then expand **Bloom → Crosswind** in the Hierarchy. The pixel map appears in Scene view before Play Mode.

- Select a road point, house, chest site, **Player Spawn**, or **Transport** in the Hierarchy or Scene view. Use Unity’s **Move**, **Rotate**, and **Scale** tools. For houses, change X and Y scale for the footprint and Z rotation for the angle. Use **Cmd/Ctrl+S** to save the scene and **Cmd/Ctrl+Z** to undo an edit.
- **Bloom → Edit Town Layout** selects and frames Crosswind. **Bloom → Bake Generated Houses** turns the current preview’s procedural houses into editable scene objects. This freezes the house layout while chest placement and loot still use the run’s seed.
- **Bloom → Edit Gameplay Settings** opens XP, threat, supply, fuel, and backpack tuning. **Bloom → Edit Theme** opens the fonts, colors, sprites, and visual prefabs. **Bloom → Edit Town Asset** opens the reusable town asset editor.

The full outline of every house in Crosswind is grappleable. Scene edits are loaded when Play Mode starts. To test the same layout as the preview, select **Bloom** and enable **Start At Town In Editor**. The **Editor Run Seed** matches the preview. Run **Bloom → Validate Town Layout** after moving boundaries, cases, or hooks.

For a scene based on another town asset, assign that asset to the **Bloom Game** component before using **Bloom → Set Up Scene Layout**.

In the Project window, **Scenes** contains the playable scene, **Settings** contains the gameplay, theme, and world assets, and **Prefabs/Enemies** contains reusable enemy objects. **Art** groups character, world, item, and UI assets. Item art separates weapons, gear, containers, and effects. Runtime shaders live in **Resources/Shaders** and shipped credits are in **StreamingAssets**.

For gameplay testing, open **Bloom → Test Tools** in Unity, enter Play Mode, and click **Start Test Run**. The editor window equips any weapon, sets threat, controls natural waves, spawns targets, and supplies health, gear, fuel, XP, and airdrops. Test runs use Crosswind and leave regular unlocks untouched. The window and its controls are excluded from player builds.

Author visual prefabs around their origin, with a roughly one-unit footprint in the XY plane. For strokes such as ground and rope, the X axis follows the line. To keep a separate version of a map, balance pass, or theme, duplicate its asset and assign the copy to the matching field on the **Bloom** scene object.

Build from **Bloom → Build → Windows x64** or **Bloom → Build → macOS**.

Regular Risers and Skimmers use Bloom’s overhead zombie sprites. To try optional local art, choose **Bloom → Import Local Enemy Sprites…** in Unity and select the original [Zombie Apocalypse Tileset ZIP by Ittai Manero](https://ittaimanero.itch.io/zombie-apocalypse-tileset). Use a local theme copy with the Riser and Skimmer prefab fields cleared to preview the imported sprites. The importer saves the art in Git-ignored folders.

Utility items, chests, and combat effects use point-filtered 32×32 artwork. The zombies, drones, Hammer, Crowbar, Fire Axe, and Shotgun use their original point-filtered sprites. The stamina and XP meters use the supplied Health & Stamina 1.2 artwork. Edit the sprites and animation frames under **Bloom → Edit Theme**. [Sprite credits](Assets/StreamingAssets/Bloom%20Item%20Sprite%20Credits.txt)

Bloom ships with red buttons for menus and shared actions. To use an imported ToffeeCraft skin instead, clear **Menu button sheet** in **Bloom → Edit Theme**, then choose **Bloom → Import Local UI Buttons…** and select `Freebuttons.zip`. The alternate sheet stays local. [ToffeeCraft UI pack and license](https://toffeecraft.itch.io/ui)

**Bloom → Import Local Repair Sprite…** can still import the red kit from `items_7.png` into your local project. Enable **Prefer imported repair sprite** in the theme to use that override.

The UI uses Andrew Gleeson’s unmodified MGS1 Codec and MGS1 HUD fonts under CC BY-SA 4.0. [Font pack](https://gleeson.itch.io/mgs1-fonts) · [License](https://creativecommons.org/licenses/by-sa/4.0/) · [Included credits](Assets/StreamingAssets/Bloom%20Font%20Credits.txt)
