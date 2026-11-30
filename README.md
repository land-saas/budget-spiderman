# Bloom

A 2D road-trip roguelite built in Unity 6000.6.9f1. Start in Crosswind, a top-down pixel-art town based on Echo Park’s angled streets, central junction, and lakeside park. Scavenge fuel, board the transport, and pick your next stop. The later stops and the Warden encounter use the side view.

Open **Assets/Scenes/Bloom.unity** and press **Play**, or choose **Bloom → Open Game Scene** in Unity.

[Game design and production plan](docs/Bloom%20Game%20Design.md)

| Action | Keyboard / mouse | Xbox-style controller |
| --- | --- | --- |
| Walk and steer in Crosswind | WASD or arrows | Left stick |
| Walk, steer, or pump the swing at later stops | A / D or left/right arrows | Left stick |
| Dash toward aim in Crosswind, jump or air dash at later stops | Space | A |
| Aim | Mouse | Right stick |
| Manual melee strike (press or hold) | F or right click | Y |
| Fire a packed shotgun in the aim direction | Q | LT |
| Fire the rope in the aimed direction and hold through the swing | Hold left mouse button | Hold RT or RB |
| Start siphoning a marked fuel reserve | E | X |
| Open a case, then take its contents | E | X |
| Board inside the extraction ring | E | X |
| Choose a route stop | A / D or arrows, then Space | Left stick, then A |
| Pause | Esc | Start |
| Open or close inventory | I | Right stick click |
| Move a held module or bag patch | WASD, arrows, or mouse | Left stick or D-pad |
| Rotate a held module or bag patch | R or right click | Y |
| Switch backpack and stash focus | Tab | X |
| Open or close the area map after unlocking it | M | LB |
| Change melee style after unlocking the heavy strike | Tab | Y |

Aim and press grapple to fire the hook in that direction. In Crosswind, the hook catches wherever it reaches a house edge. It deals 1 damage to the first enemy it hits and can still latch on the same throw. After a miss, release and press again. Keep holding after a catch to build speed and watch the rope turn gold. Steer along the arc to build speed faster, then let go to launch along the tangent.

Crosswind keeps its streets and landmarks between runs. Building frontages, fuel caches, and equipment vary with the seed. You can swing over houses and spot fuel beyond them. Look for two navigation tools in Crosswind’s cases. The **Minimap** adds a small HUD map. The **Area Map** opens a larger view of the current stop and its discovered fuel and cases. Both tools stay unlocked across runs.

Every trip starts with a hammer in the main hand. Swing through enemies to strike automatically, including just after letting go of the rope, or aim and strike manually at close range. A dash can also hit on contact. Enemy kills award XP immediately and show it as yellow dots. Dash or swing through the marked openings at later stops.

Pass through solid gold fuel markers to collect them. In town, a gold ring marks a reserve. Land nearby and press **E** or **X** to start siphoning, then stay within reach until it fills. Gather four fuel to unlock the transport. Enemies enter from off-screen and keep coming until you board, so weigh another equipment case against leaving with what you have.

Press **E** beside a closed case to reveal its item, then press **E** again to take it. New modules pack into the backpack if they fit, and overflow goes to the stash. Matching parts upgrade to rank II. The suit starts with 100 HP. Carry up to three repair kits and use one to restore up to 40 HP.

Open **Inventory** from the HUD or pause menu, or press **I**. Drag modules between the grid and stash, or use **Space / A** to lift and place them. Only packed modules grant bonuses. Modules that share an edge gain a link bonus for swing power, attack speed, or dash recharge. Repair kits and maps have their own utility slots. The backpack, ranks, and repair kits carry between stops and reset on a new trip. Map unlocks carry between trips. A completed trip unlocks the heavy strike.

The first bag patch is in a case near the Crosswind spawn. Bag patches wait in the stash one at a time. Lift one, rotate it, and attach it along an empty edge. The default backpack starts with nine slots, and each L-shaped patch adds three usable slots. Attached patches stay in place for the trip.

The Reel adds 12% swing power per rank, the Coil adds 15% melee speed, and the Capacitor cuts dash cooldown by 12%. Sharing an edge with another module adds 6, 7, or 6 percentage points respectively. See the current rank and link effects when inspecting a module.

Find the shotgun in a separate case near the Crosswind spawn. It goes to your stash. Packing it into two adjacent slots uses both hands and stows the hammer. Stash the shotgun to bring the hammer back. Walls block the shotgun’s spread, and it uses its own recovery timer. Edit its hand cost under **Bloom → Edit Gameplay Settings → Backpack**.

## Edit the Unity project

Open the folder containing `Assets`, `Packages`, and `ProjectSettings` in Unity Hub with **6000.6.9f1**. In Unity, choose **Bloom → Open Game Scene**.

- **Bloom → Edit Town Layout** opens Crosswind’s layout asset and Scene view tools. Choose what to edit, then drag its handles in the Scene view. The asset stores roads, the lake, authored houses, the player spawn, transport, fuel, and equipment locations. Press **Cmd/Ctrl+Z** to undo scene handle edits.
- **Bloom → Edit Gameplay Settings** opens the balance asset. The **Backpack** section lets you edit the starting grid, bag patch footprint and limits, module footprints, and rank and link bonuses. Other sections cover walking, grappling, dash, enemies, melee, and fuel.
- **Bloom → Edit Theme** opens the visual asset. Set the menu and HUD fonts, camera color, interface colors, and **Backpack Palette**. Expand a named slot such as **Player**, **Riser**, **Grip**, or **Closed Case** to edit its primitive or assign a visual prefab. Use **Prefab Scale** to fit the art.

The full outline of every house in Crosswind is grappleable. Suggested aim points are visible in the town editor. For hand-placed houses, disable **Generate Frontages**, or bake the currently previewed houses before adjusting them. The layout window can also bake guides as extra point anchors. Use **Assign to Game** for a new layout, then save the layout asset and the scene before entering Play mode.

To iterate on a repeatable layout, select the **Bloom** object in the scene and enable **Start At Town In Editor**. Use the same run seed in the town editor. Later maps still generate procedurally. Run **Bloom → Validate Town Layout** after moving boundaries, pickups, or hooks.

Author visual prefabs around their origin, with a roughly one-unit footprint in the XY plane. For strokes such as ground and rope, the X axis follows the line. To keep a separate version of a map, balance pass, or theme, duplicate its asset and assign the copy to the matching field on the **Bloom** scene object.

Build from **Bloom → Build → Windows x64** or **Bloom → Build → macOS**.

Regular Risers and Skimmers use Bloom’s overhead zombie sprites. To try optional local art, choose **Bloom → Import Local Enemy Sprites…** in Unity and select the original [Zombie Apocalypse Tileset ZIP by Ittai Manero](https://ittaimanero.itch.io/zombie-apocalypse-tileset). Use a local theme copy with the Riser and Skimmer prefab fields cleared to preview the imported sprites. The importer saves the art in Git-ignored folders.

Choose **Bloom → Import Local UI Buttons…** and select `Freebuttons.zip` to use ToffeeCraft’s retro button skin. The importer saves the sheet in a Git-ignored folder, and the repository ships with Bloom’s built-in button style. [ToffeeCraft UI pack and license](https://toffeecraft.itch.io/ui)

Gear and utility sprites are from Supernova Files’ Modern Items Asset Pack, with shotgun art by PixelShack. Change them under **Bloom → Edit Theme** in each item’s visual slot. **Bloom → Import Local Repair Sprite…** assigns the red kit from `items_7.png` in your local project. [Modern Items](https://supernovafiles.itch.io/modern-items-asset-pack) · [Shotguns](https://opengameart.org/content/shotguns) · [Included credits](Assets/StreamingAssets/Bloom%20Item%20Sprite%20Credits.txt)

The UI uses Andrew Gleeson’s unmodified MGS1 Codec and MGS1 HUD fonts under CC BY-SA 4.0. [Font pack](https://gleeson.itch.io/mgs1-fonts) · [License](https://creativecommons.org/licenses/by-sa/4.0/) · [Included credits](Assets/StreamingAssets/Bloom%20Font%20Credits.txt)
