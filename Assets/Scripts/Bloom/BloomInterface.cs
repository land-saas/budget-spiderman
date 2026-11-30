using System.Collections.Generic;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Bloom
{
    internal sealed class BloomInterface
    {
        private const int BackpackModules = BloomGame.InventoryModuleCount;
        private const int PouchRow = BackpackModules;
        private Color Dim => game.Theme.Muted;
        private Color Guide => game.Theme.Guide;
        private Color Alarm => game.Theme.Warning;
        private Color ExperienceColor => Color.Lerp(game.Theme.Reward, new Color(1f, .95f, .25f), .72f);
        private readonly BloomGame game;
        private readonly BloomButtonArt buttonArt = new();
        private readonly BloomBackpackArt backpackArt = new();
        private readonly Texture2D disc;
        private readonly Texture2D ring;
        private readonly Font fallbackFont;
        private readonly Font menuFont;
        private readonly Font hudFont;
        private readonly GUIContent labelContent = new();
        private readonly Dictionary<(Font, int, FontStyle, TextAnchor), GUIStyle> styles = new();
        private GUIStyle invisibleButton;
        private float width;
        private float height;
        private Vector2? backpackPickupPointer;
        private Vector2Int backpackGrabOffset;
        private int backpackPickupRotation;
        private bool backpackDragged;
        private Vector2 lastBackpackPointer;

        internal BloomInterface(BloomGame game)
        {
            this.game = game;
            fallbackFont = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            menuFont = game.Theme.MenuFont ? game.Theme.MenuFont : fallbackFont;
            hudFont = game.Theme.HudFont ? game.Theme.HudFont : menuFont;
            disc = MakeCircle(false);
            ring = MakeCircle(true);
        }

        internal void Draw()
        {
            float scale = InterfaceScale();
            if (scale <= 0f) return;
            invisibleButton ??= new GUIStyle(GUIStyle.none);
            width = Screen.width / scale;
            height = Screen.height / scale;
            var previous = GUI.matrix;
            GUI.matrix = previous * Matrix4x4.Scale(new Vector3(scale, scale, 1f));

            switch (game.State)
            {
                case BloomGame.Phase.Title:
                    Title();
                    break;
                case BloomGame.Phase.Route:
                    Road();
                    break;
                case BloomGame.Phase.Playing:
                    Hud();
                    break;
                case BloomGame.Phase.Paused:
                    Overlay("Paused", "Resume", game.Resume);
                    break;
                case BloomGame.Phase.Map:
                    AreaMap();
                    break;
                case BloomGame.Phase.Inventory:
                    Inventory();
                    break;
                case BloomGame.Phase.Lost:
                    Overlay("Signal lost", "New run", game.StartRun);
                    break;
                case BloomGame.Phase.Departing:
                    Status(game.LegIndex == BloomRoute.FinalLeg ? "EXTRACTING" : "ON THE ROAD", game.Theme.Accent);
                    break;
                case BloomGame.Phase.Won:
                    Overlay("Extracted", "New run", game.StartRun);
                    break;
            }
            GUI.matrix = previous;
        }

        internal bool MousePressOnPause() =>
            PointerPress(out Vector2 pointer, out Vector2 view) && PauseBounds(view.x).Contains(pointer);

        internal bool MousePressOnMap() =>
            game.Gear.HasAreaMap && PointerPress(out Vector2 pointer, out Vector2 view) &&
            MapButtonBounds(view.x, view.y).Contains(pointer);

        internal bool MousePressOnInventory() =>
            PointerPress(out Vector2 pointer, out Vector2 view) &&
            InventoryButtonBounds(view.x, view.y).Contains(pointer);

        private static bool PointerPress(out Vector2 pointer, out Vector2 view)
        {
            pointer = view = Vector2.zero;
            if (!Input.GetMouseButtonDown(0)) return false;
            float scale = InterfaceScale();
            if (scale <= 0) return false;
            Vector2 mouse = Input.mousePosition;
            pointer = new Vector2(mouse.x, Screen.height - mouse.y) / scale;
            view = new Vector2(Screen.width, Screen.height) / scale;
            return true;
        }

        private static float InterfaceScale() => Mathf.Min(Screen.width / 1280f, Screen.height / 780f);
        private static Rect PauseBounds(float screenWidth) => new Rect(screenWidth - 82f, 26f, 42f, 42f);
        private static Rect MapButtonBounds(float screenWidth, float screenHeight) =>
            new Rect(screenWidth - 326f, screenHeight - 48f, 111f, 29f);
        private static Rect InventoryButtonBounds(float screenWidth, float screenHeight) =>
            new Rect(screenWidth - 205f, screenHeight - 48f, 161f, 29f);

        private void Title()
        {
            const float menuWidth = 560f;
            float x = (width - menuWidth) * .5f;
            float y = height * .5f - 208f;
            Rule(x, y + 3, menuWidth, 1, Guide);
            Rule(x, y + 2, 44, 3, game.Theme.Accent);
            Text("BLOOM", x, y + 30, menuWidth, 114, 104, game.Theme.Text, FontStyle.Bold);
            Text("Scavenge Crosswind. Then take the road.", x, y + 148, menuWidth, 33, 22, Dim);
            string start = game.Player.ControllerActive ? "A" : "Space";
            if (Action("Start trip", start, x, y + 206, 352, true))
                game.StartRun();

            if (game.HeavyUnlocked
                && Action(game.UseHeavy ? "Heavy strike" : "Quick strike", game.Player.ControllerActive ? "Y" : "Tab",
                    x, y + 258, 352, false))
                game.SwitchLoadout();

            Sound(width - 204, 33);
            float foot = height - 91;
            Rule(x, foot, menuWidth, 1, Guide);
            bool controller = game.Player.ControllerActive;
            Hint(controller ? "STICKS" : "WASD", controller ? "Move / Aim" : "Move", x, foot + 21, 145);
            Hint(controller ? "HOLD RT" : "HOLD LMB", "Grapple", x + 151, foot + 21, 160);
            Hint(controller ? "A" : "SPACE", "Dash", x + 319, foot + 21, 100);
            Hint(controller ? "Y" : "F / RMB", "Melee", x + 424, foot + 21, 136);
        }

        private void Road()
        {
            var route = game.Route;
            float x = width * .5f - 407f;
            float y = height * .48f;
            bool final = game.LegIndex == BloomRoute.FinalLeg;
            Text(final ? "Final stop" : "Choose a stop", x, y - 265, 815, 62, 50,
                game.Theme.Text, FontStyle.Bold, TextAnchor.MiddleCenter);
            Text("LEG " + (game.LegIndex + 1) + "/" + BloomRoute.LegCount, x, y - 193, 815, 26, 15,
                Dim, FontStyle.Bold, TextAnchor.MiddleCenter);
            if (game.LegIndex > 0)
            {
                SuitHealth(42, 31, 164);
                InstalledGear(42, 73);
            }

            var origin = new Vector2(x, y);
            for (int leg = 0; leg < BloomRoute.LegCount; leg++)
            {
                for (int option = 0; option < route.Options(leg); option++)
                {
                    Vector2 node = RoadNode(x, y, leg, option);
                    bool chosen = route.ChosenAt(leg) == option;
                    if (leg == 0)
                        Stroke(origin, node, chosen ? 3f : 1.5f, chosen ? game.Theme.Accent : Guide);
                    else
                    {
                        for (int fork = 0; fork < route.Options(leg - 1); fork++)
                        {
                            bool previous = route.ChosenAt(leg - 1) == fork;
                            bool travelled = previous && chosen;
                            var color = travelled ? game.Theme.Accent : previous && leg == game.LegIndex ? Dim : Guide;
                            Stroke(RoadNode(x, y, leg - 1, fork), node, travelled ? 3f : 1.3f, color);
                        }
                    }
                }
            }
            Circle(origin.x, origin.y, 26, game.Theme.Accent);
            Text("START", x - 60, y + 30, 120, 24, 13, Dim, FontStyle.Bold, TextAnchor.MiddleCenter);

            for (int leg = 0; leg < BloomRoute.LegCount; leg++)
            {
                for (int option = 0; option < route.Options(leg); option++)
                {
                    var point = RoadNode(x, y, leg, option);
                    BloomStopKind kind = route.StopAt(leg, option);
                    bool available = leg == game.LegIndex;
                    bool selected = available && option == game.RouteSelection;
                    bool chosen = route.ChosenAt(leg) == option;
                    bool upper = option == 0 && route.Options(leg) > 1;
                    var hit = new Rect(point.x - 83, point.y - (upper ? 92 : 29), 166, 123);
                    bool hover = available && hit.Contains(Event.current.mousePosition);
                    Color color = chosen || selected || hover ? game.Theme.Accent : available ? game.Theme.Text : Dim;
                    Circle(point.x, point.y, 55, game.Theme.Background);
                    Circle(point.x, point.y, selected || hover ? 49 : 36, color, true);
                    Circle(point.x, point.y, chosen ? 14 : 7, color);
                    if (selected || hover) Circle(point.x, point.y, 59, color, true);
                    float labelY = point.y + (upper ? -64 : 34);
                    Text(BloomRoute.Name(kind), point.x - 83, labelY, 166, 24, available ? 19 : 16, color,
                        FontStyle.Bold, TextAnchor.MiddleCenter);
                    if (available)
                    {
                        int fuel = game.FuelRequiredFor(kind);
                        string detail = fuel > 0 ? fuel + " fuel  •  " +
                            BloomRoute.Reward(kind, game.Player.StandardRecovery, game.Player.RepairHealing) : "Defeat the Warden";
                        float detailY = labelY + (upper ? -23 : 24);
                        Text(detail, point.x - 110, detailY, 220, 20, 14, Dim, FontStyle.Normal, TextAnchor.MiddleCenter);
                        if (GUI.Button(hit, GUIContent.none, invisibleButton))
                            game.ChooseStop(option);
                    }
                }
            }

            float actions = width * .5f - 184f;
            if (Action(final ? "Enter final stop" : "Travel", "Space / A", actions, y + 176, 368, true))
                game.ChooseStop(game.RouteSelection);
            if (!final)
                Text("A / D or stick to choose", actions, y + 228, 368, 22, 14, Dim, FontStyle.Normal, TextAnchor.MiddleCenter);
        }

        private static Vector2 RoadNode(float x, float y, int leg, int option)
        {
            return new Vector2(x + 241f * (leg + 1), y + (leg != 1 ? 0f : option == 0 ? -70f : 70f));
        }

        private static void Stroke(Vector2 from, Vector2 to, float stroke, Color color)
        {
            Vector2 line = to - from;
            var matrix = GUI.matrix;
            var heading = Quaternion.Euler(0f, 0f, Mathf.Atan2(line.y, line.x) * Mathf.Rad2Deg);
            GUI.matrix = matrix * Matrix4x4.TRS(from, heading, Vector3.one);
            Rule(0f, -stroke * .5f, line.magnitude, stroke, color);
            GUI.matrix = matrix;
        }

        private void Hud()
        {
            const float left = 41f;
            var player = game.Player;
            var combat = game.Combat;
            DrawExperiencePops();
            bool street = game.Arena.IsStreetMap;
            bool hasPassives = game.Gear.EquipmentCount > (game.Gear.HasShotgun ? 1 : 0);
            float handY = hasPassives ? 141f : 109f;
            Color streetPanel = game.Theme.Background;
            streetPanel.a = .84f;
            if (street)
            {
                Texture(Texture2D.whiteTexture, new Rect(left - 12, 25, 288, handY + 13f), streetPanel);
                Texture(Texture2D.whiteTexture, new Rect(width - 352, 25, 208, 65), streetPanel);
            }
            SuitHealth(left, 29, 166);

            float dashX = left + 207;
            Circle(dashX, 43, 18, player.DashReady ? game.Theme.Accent : Guide, true);
            Circle(dashX, 43, 11 * player.DashCharge, game.Theme.Accent);
            Text("DASH", dashX + 16, 33, 62, 21, 13, Dim, FontStyle.Bold);

            DrawExperienceProgress(left, combat.Experience, combat.ExperienceToNext);
            Text("LV " + combat.Level, left, 76, 70, 24, 17, game.Theme.Accent, FontStyle.Bold);
            Text("THREAT " + combat.Threat, left + 95, 76, 168, 24, 15, combat.Threat >= 3 ? Alarm : Dim,
                FontStyle.Bold, TextAnchor.MiddleRight);
            if (hasPassives) InstalledGear(left, 111f);
            DrawWeaponHud(left, handY, player.ControllerActive);

            Rect pause = PauseBounds(width);
            bool pauseHover = pause.Contains(Event.current.mousePosition) && game.State == BloomGame.Phase.Playing;
            var pauseColor = pauseHover ? game.Theme.Text : Dim;
            if (street) Circle(pause.center.x, pause.center.y, 35, streetPanel);
            Circle(pause.center.x, pause.center.y, 35, pauseColor, true);
            Rule(pause.center.x - 4.5f, pause.center.y - 5, 2, 10, pauseColor);
            Rule(pause.center.x + 2.5f, pause.center.y - 5, 2, 10, pauseColor);
            if (GUI.Button(pause, GUIContent.none, invisibleButton))
                game.Pause();

            float right = width - 340f;
            bool final = game.LegIndex == BloomRoute.FinalLeg;
            string goal = combat.StopCleared ? (final ? "Reach extraction" : "Board the transport")
                : final ? "Defeat the Warden" : "Find fuel";
            Text(goal, right, 30, 240, 28, 21, game.Theme.Text, FontStyle.Bold);
            if (!final)
            {
                for (int i = 0; i < combat.FuelRequired; i++)
                    Circle(right + 7 + i * 19, 72, 12, i < combat.Fuel ? game.Theme.Reward : Guide, i >= combat.Fuel);
                Text(combat.Fuel + "/" + combat.FuelRequired, right + 22 + combat.FuelRequired * 19, 60, 68, 24, 16,
                    game.Theme.Reward, FontStyle.Bold);
            }

            if (combat.BossActive && !combat.BossDefeated)
            {
                float bossX = width * .5f - 122f;
                Text("WARDEN", bossX, 28, 244, 26, 16, Alarm, FontStyle.Bold, TextAnchor.MiddleCenter);
                Rule(bossX, 63, 244, 2, Guide);
                Rule(bossX, 63, 244 * combat.BossHealthFraction, 4, Alarm);
                Circle(bossX, 64, 6, Alarm);
            }

            if (game.HasAnnouncement && game.State == BloomGame.Phase.Playing)
            {
                string announcement = game.Announcement switch
                {
                    BloomCue.Boss => "WARDEN INBOUND",
                    BloomCue.MiniMapUnlocked => "MINIMAP UNLOCKED",
                    BloomCue.AreaMapUnlocked => "AREA MAP UNLOCKED",
                    _ => "WEAPON UPGRADED"
                };
                var color = game.Announcement == BloomCue.Boss ? Alarm : game.Theme.Accent;
                color.a = game.AnnouncementOpacity;
                Text(announcement, width * .5f - 134, 105, 268, 29, 14,
                    color, FontStyle.Bold, TextAnchor.MiddleCenter);
            }

            if (game.Gear.HasMiniMap)
                MiniMap();
            if (game.Gear.HasAreaMap)
                HudTab(MapButtonBounds(width, height), player.ControllerActive ? "LB" : "M", "MAP");
            string backpackTab = game.Gear.Pouches > 0 ? $"BAG PATCH ×{game.Gear.Pouches}" : "INVENTORY";
            HudTab(InventoryButtonBounds(width, height), player.ControllerActive ? "R3" : "I", backpackTab);

            if (game.State != BloomGame.Phase.Playing) return;
            if (game.NearExit && combat.StopCleared)
                Status(player.ControllerActive ? "X   BOARD" : "E   BOARD", game.Theme.Accent);
            else if (game.Fuel.Siphoning)
                Status("SIPHONING", game.Theme.Reward, game.Fuel.SiphonProgress);
            else if (game.Fuel.NearbyReserve)
                Status(player.ControllerActive ? "X   SIPHON FUEL" : "E   SIPHON FUEL", game.Theme.Reward);
            else if (game.Gear.NearbyAction is string action)
                Status((game.Gear.NearbyCanInteract ? (player.ControllerActive ? "X   " : "E   ") : "") + action,
                    game.Theme.GetColor(BloomVisualKind.ClosedCase));
            else if (game.NearExit)
                Status("TRANSPORT LOCKED", Dim);

            if (!street && game.Elapsed < 19f)
            {
                string hint = player.Attached ? "Release to carry speed" : player.RopeInFlight ? "Rope in flight"
                    : player.ControllerActive ? "Aim and fire   •   Hold RT / RB" : "Aim and fire   •   Hold left click";
                Text(hint, left, height - 76, 345, 23, 16, game.Theme.Accent, FontStyle.Bold);
                string attack = game.Gear.HasHammer ? "Swing through enemies to strike"
                    : player.ControllerActive ? "Fire the shotgun with LT" : "Fire the shotgun with Q";
                Text(final ? attack : attack + "     Gold circles  •  Fuel", left, height - 49, 430, 21, 14, Dim);
            }
        }

        private void DrawWeaponHud(float x, float y, bool controller)
        {
            bool hasHammer = game.Gear.HasHammer;
            if (hasHammer)
            {
                var icon = new Vector2(x + 9f, y + 10f);
                if (!DrawItemSprite(BloomItem.Hammer, icon, 18f, 1f)) Circle(icon.x, icon.y, 8.5f, Dim, true);
                Text(controller ? "Y  Hammer" : "F  Hammer", x + 23f, y, 103, 20, 13, Dim, FontStyle.Bold);
            }
            if (game.Gear.OffHand is not BloomItem item) return;

            var combat = game.Combat;
            Color ready = combat.ShotgunReady ? game.Theme.Accent : Dim;
            float shotgunX = hasHammer ? x + 133f : x;
            DrawItemSprite(item, new Vector2(shotgunX + 9f, y + 10f), 19f, 1f);
            Text(controller ? "LT  Shotgun" : "Q  Shotgun", shotgunX + 24f, y, 103, 20, 13, ready, FontStyle.Bold);
            Rule(shotgunX + 24f, y + 22f, 103, 4, Guide);
            Rule(shotgunX + 24f, y + 22f, 103 * combat.ShotgunCharge, 4, ready);
        }

        private void SuitHealth(float x, float y, float barWidth)
        {
            var player = game.Player;
            float fraction = player.HealthFraction;
            Color tint = fraction <= .25f ? Alarm : fraction <= .50f ? game.Theme.Reward : game.Theme.Accent;
            Text("HP", x, y, 34, 20, 14, Dim, FontStyle.Bold);
            Text($"{player.Health}/{player.MaxHealth}", x + 34, y, barWidth - 34, 20, 15,
                game.Theme.Text, FontStyle.Bold, TextAnchor.MiddleRight);
            Rule(x, y + 23, barWidth, 8, Color.Lerp(game.Theme.Background, Guide, .42f));
            Rule(x + 1, y + 24, (barWidth - 2) * fraction, 6, tint);
        }

        private void InstalledGear(float x, float y)
        {
            int passives = game.Gear.EquipmentCount - (game.Gear.HasShotgun ? 1 : 0);
            float spacing = Mathf.Min(122f, 264f / Mathf.Max(1, passives));
            int shown = 0;
            for (int slot = 0; slot < game.Gear.Slots; slot++)
            {
                if (game.Gear.At(slot) is not BloomItem item || item == BloomItem.Shotgun) continue;
                var color = game.Gear.ColorFor(item);
                string suffix = game.Gear.RankAt(slot) == 2 ? " II" : "";
                float itemX = x + shown++ * spacing;
                var icon = new Vector2(itemX + 6, y + 10f);
                if (!DrawItemSprite(item, icon, 14f, 1f)) Circle(icon.x, icon.y, 8.5f, color, true);
                Text(BloomGear.Name(item) + suffix, itemX + 17, y, spacing - 17f, 20,
                    14, color, FontStyle.Bold);
            }
        }

        private void MiniMap()
        {
            var arena = game.Arena;
            if (arena.IsStreetMap)
            {
                DrawStreetMap(new Rect(width - 154, height - 148, 107, 91), false);
                return;
            }
            float y = height - 74f;
            const float mapWidth = 270f;
            const float mapHeight = 35f;
            float x = width * .5f - mapWidth * .5f;
            string label = BloomRoute.Name(game.Stop).ToUpperInvariant();
            if (arena.AreaCount > 1)
                label += "   •   AREA " + (arena.AreaAt(game.Player.Position.x) + 1) + "/" + arena.AreaCount;
            Text(label, x, y - 25, mapWidth, 20, 13, Dim,
                FontStyle.Bold, TextAnchor.MiddleCenter);

            DrawSideMap(new Rect(x, y, mapWidth, mapHeight), false);
        }

        private void HudTab(Rect button, string key, string label)
        {
            bool hover = button.Contains(Event.current.mousePosition);
            var color = ButtonSurface(button, game.Theme.Accent, false, hover);
            Text(key + "   " + label, button.x + 6, button.y, button.width - 12, button.height, 13,
                color, FontStyle.Bold, TextAnchor.MiddleCenter);
        }

        private void DrawExperienceProgress(float left, int experience, int nextLevel)
        {
            int count = Mathf.Clamp(nextLevel, 1, 15);
            float filled = count * Mathf.Clamp01(experience / (float)Mathf.Max(nextLevel, 1));
            float spacing = Mathf.Min(19f, 256f / count);
            Color empty = ExperienceColor;
            empty.a *= .24f;
            for (int i = 0; i < count; i++)
            {
                float x = left + 4f + i * spacing;
                Circle(x, 67f, 6f, empty, true);
                if (filled > i)
                    Circle(x, 67f, 6f * Mathf.Sqrt(Mathf.Clamp01(filled - i)), ExperienceColor);
            }
        }

        private void DrawExperiencePops()
        {
            float scale = Screen.height / height;
            foreach (var pop in game.Combat.ExperiencePops)
            {
                Vector3 screen = game.View.WorldToScreenPoint(pop.Position);
                if (screen.z <= 0f || screen.x < 0f || screen.x > Screen.width ||
                    screen.y < 0f || screen.y > Screen.height) continue;

                float age = 1f - pop.Life;
                Vector2 center = new Vector2(screen.x, Screen.height - screen.y) / scale + Vector2.down * (age * 18f);
                float spread = pop.Amount == 1 ? 0f : Mathf.Lerp(5f, 19f, Mathf.Clamp01(age * 2.4f));
                Color color = ExperienceColor;
                color.a *= Mathf.Clamp01(pop.Life * 2.7f);
                for (int i = 0; i < pop.Amount; i++)
                {
                    float angle = i * (2f * Mathf.PI / pop.Amount) - Mathf.PI * .5f;
                    Vector2 point = center + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * spread;
                    Circle(point.x, point.y, Mathf.Lerp(4f, 8f, pop.Life), color);
                }
            }
        }

        private void Inventory()
        {
            Texture(Texture2D.whiteTexture, new Rect(0, 0, width, height), game.Theme.Overlay);
            float panelWidth = Mathf.Min(1030f, width - 100f);
            var panel = new Rect((width - panelWidth) * .5f, (height - 636f) * .5f, panelWidth, 636f);
            Texture(Texture2D.whiteTexture, panel, game.Theme.Background);
            Rule(panel.x, panel.y, panel.width, 1, Guide);
            Rule(panel.x, panel.y, 44, 3, game.Theme.Accent);

            float x = panel.x + 24f;
            float y = panel.y + 16f;
            float contentWidth = panel.width - 48f;
            bool controller = game.Player.ControllerActive;
            Text("Backpack", x, y, 500, 49, 38, game.Theme.Text, FontStyle.Bold);
            DrawWeaponHand(new Rect(x + 323, y + 1, 173, 49), "Main hand", game.Gear.MainHand);
            DrawWeaponHand(new Rect(x + 507, y + 1, 173, 49), "Off hand", game.Gear.OffHand);
            if (Action("Close", controller ? "R3 / B" : "I / Esc", x + contentWidth - 206, y + 3, 206, false))
            {
                game.CloseInventory();
                return;
            }
            Rule(x, y + 61, contentWidth, 1, Guide);

            var gear = game.Gear;
            RectInt canvas = game.InventoryGridBounds;
            float boardSection = contentWidth * .51f;
            float boardHeight = 342f;
            const float frame = 2 * BloomBackpackArt.FrameWidth;
            float cell = Mathf.Min(102f,
                Mathf.Min((boardSection - 20f) / (canvas.width + frame), boardHeight / (canvas.height + frame)));
            var grid = new Rect(x + (boardSection - cell * canvas.width) * .5f,
                y + 106f + (boardHeight - cell * canvas.height) * .5f, cell * canvas.width, cell * canvas.height);
            float sideX = x + boardSection + 28f;
            var stash = new Rect(sideX, y + 106, x + contentWidth - sideX, 222);
            HandleBackpackPointer(grid, cell, stash, canvas.min);

            Text("Grid", x, y + 73, 104, 24, 15, Dim, FontStyle.Bold);
            Text($"{gear.BackpackCellCount} slots", x + boardSection - 112, y + 73, 108, 24, 15, Dim,
                FontStyle.Bold, TextAnchor.MiddleRight);
            Rule(sideX - 14f, y + 78, 1, 384, Guide);
            DrawBackpack(grid, cell, canvas);
            DrawStash(stash);
            DrawUtilities(new Rect(sideX, y + 358, stash.width, 104));

            float detailY = y + 478f;
            Rule(x, detailY, contentWidth, 1, Guide);
            InventoryDetail(x, detailY + 7, contentWidth, controller);
            Rule(x, y + 573f, contentWidth, 1, Guide);
            Text(controller ? "Stick Move    A Lift / Place    Y Rotate    X Grid / Stash    B Cancel / Close"
                : "Arrows Move    Space Lift / Place    R / RMB Rotate    Tab Grid / Stash    Esc Cancel / Close",
                x, y + 582f, contentWidth, 23, 14, Dim);
        }

        private void DrawWeaponHand(Rect bounds, string label, BloomItem? weapon)
        {
            Color color = weapon.HasValue ? game.Gear.ColorFor(weapon.Value) : Dim;
            ButtonSurface(bounds, color, false, false);
            var icon = new Vector2(bounds.x + 23f, bounds.center.y);
            if (weapon is BloomItem item) InventoryGlyph(item, icon, color);
            else Circle(icon.x, icon.y, 13f, Guide, true);
            Text(label, bounds.x + 46, bounds.y + 2, bounds.width - 51, 19, 12, Dim);
            Text(weapon is BloomItem equipped ? BloomGear.Name(equipped) : "Empty",
                bounds.x + 46, bounds.y + 19, bounds.width - 51, 27, 15, color, FontStyle.Bold);
        }

        private void HandleBackpackPointer(Rect grid, float cell, Rect stash, Vector2Int canvasOrigin)
        {
            Event pointer = Event.current;
            if (game.HeldInventoryItem == null)
            {
                backpackPickupPointer = null;
                backpackDragged = false;
            }

            Vector2 position = pointer.mousePosition;
            bool moved = (lastBackpackPointer - position).sqrMagnitude > .5f;
            if (backpackPickupPointer.HasValue && backpackPickupRotation != game.InventoryRotation)
            {
                backpackGrabOffset = Vector2Int.zero;
                backpackPickupRotation = game.InventoryRotation;
                moved = true;
            }
            if (pointer.type is EventType.Repaint or EventType.MouseMove or EventType.MouseDrag or
                EventType.MouseDown or EventType.MouseUp)
                lastBackpackPointer = position;
            bool onGrid = grid.Contains(position);
            var target = canvasOrigin + new Vector2Int(Mathf.FloorToInt((position.x - grid.x) / cell),
                Mathf.FloorToInt((position.y - grid.y) / cell));
            if (!game.HeldInventoryItem.HasValue && !game.Gear.IsBackpackCell(target)) onGrid = false;
            Vector2Int placement = backpackPickupPointer.HasValue
                ? Vector2Int.Max(canvasOrigin, target - backpackGrabOffset) : target;
            if (onGrid && (moved && pointer.type is EventType.Repaint or EventType.MouseMove or EventType.MouseDrag ||
                pointer.type == EventType.MouseDown && pointer.button == 0))
                game.FocusInventoryCell(placement);

            if (pointer.type == EventType.MouseDown && pointer.button == 0 && game.HeldInventoryItem == null)
            {
                BloomItem? item = onGrid ? PackedItemAt(target) : null;
                if (item == null && stash.Contains(position))
                {
                    for (int row = 0; row <= PouchRow; row++)
                    {
                        if (!StashRow(stash, row).Contains(position)) continue;
                        int index = row == PouchRow ? BloomGame.InventoryPouchIndex : row;
                        game.InspectInventory(index);
                        BloomItem stashed = BloomGame.InventoryItemAt(index);
                        if (stashed == BloomItem.Pouch || !game.Gear.TryGetPlacement(stashed, out _, out _))
                            item = stashed;
                        break;
                    }
                }

                if (item is BloomItem picked && game.BeginPacking(picked))
                {
                    backpackPickupPointer = position;
                    backpackGrabOffset = onGrid && game.Gear.TryGetPlacement(picked, out Vector2Int origin, out _)
                        ? target - origin : Vector2Int.zero;
                    backpackPickupRotation = game.InventoryRotation;
                    pointer.Use();
                }
            }
            else if (pointer.type == EventType.MouseDrag && pointer.button == 0 &&
                backpackPickupPointer is Vector2 start && (position - start).sqrMagnitude > 30f)
            {
                backpackDragged = true;
                pointer.Use();
            }
            else if (pointer.type == EventType.MouseUp && pointer.button == 0 && game.HeldInventoryItem.HasValue)
            {
                bool firstClick = backpackPickupPointer is Vector2 pickup && !backpackDragged &&
                    (position - pickup).sqrMagnitude <= 30f;
                backpackPickupPointer = null;
                backpackDragged = false;
                if (firstClick)
                    pointer.Use();
                else if (onGrid)
                {
                    game.FocusInventoryCell(placement);
                    game.DropInventoryAt(placement);
                    pointer.Use();
                }
                else if (stash.Contains(position))
                {
                    game.StashHeldItem();
                    pointer.Use();
                }
            }
        }

        private BloomItem? PackedItemAt(Vector2Int cell)
        {
            for (int i = 0; i < BackpackModules; i++)
            {
                BloomItem item = BloomGame.InventoryItemAt(i);
                if (!game.Gear.TryGetPlacement(item, out Vector2Int origin, out int rotation))
                    continue;
                foreach (Vector2Int offset in game.Gear.Footprint(item, rotation))
                    if (origin + offset == cell) return item;
            }
            return null;
        }

        private void DrawBackpack(Rect grid, float cell, RectInt canvas)
        {
            var gear = game.Gear;
            RectInt bounds = gear.BackpackBounds;
            bool placingPatch = game.HeldInventoryItem == BloomItem.Pouch;
            if (placingPatch)
                DrawPatchGuides(grid, cell, canvas);
            float frame = cell * BloomBackpackArt.FrameWidth;
            Vector2Int start = bounds.min - canvas.min;
            var board = new Rect(grid.x + start.x * cell - frame, grid.y + start.y * cell - frame,
                bounds.width * cell + 2 * frame, bounds.height * cell + 2 * frame);
            Texture(backpackArt.Board(bounds.width, bounds.height, game.Theme.BackpackPalette,
                gear.ActiveBackpackCells, gear.PatchedBackpackCells), board, Color.white);

            for (int i = 0; i < BackpackModules; i++)
            {
                BloomItem item = BloomGame.InventoryItemAt(i);
                if (game.HeldInventoryItem == item ||
                    !game.Gear.TryGetPlacement(item, out Vector2Int origin, out int rotation))
                    continue;
                Color accent = game.Gear.ColorFor(item);
                Color edge = game.Gear.IsLinked(item) ? game.Theme.Reward : accent;
                DrawBackpackPiece(grid, cell, item, origin - canvas.min, rotation, accent, edge);
            }

            if (!game.InventoryOnGrid)
                return;
            Rect focus = BackpackTile(grid, cell, game.InventoryCell - canvas.min);
            if (game.HeldInventoryItem is BloomItem held)
            {
                bool valid = game.InventoryPlacementValid;
                Color color = valid ? game.Theme.Accent : Alarm;
                Color edge = !placingPatch && valid && gear.WouldLink(held, game.InventoryCell, game.InventoryRotation)
                    ? game.Theme.Reward : color;
                DrawBackpackPiece(grid, cell, held, game.InventoryCell - canvas.min, game.InventoryRotation, color, edge);
            }
            float marker = Mathf.Min(13f, cell * .18f);
            Rule(focus.x, focus.y, marker, 3, game.Theme.Text);
            Rule(focus.x, focus.y, 3, marker, game.Theme.Text);
            Rule(focus.xMax - marker, focus.yMax - 3, marker, 3, game.Theme.Text);
            Rule(focus.xMax - 3, focus.yMax - marker, 3, marker, game.Theme.Text);
        }

        private void DrawPatchGuides(Rect grid, float cell, RectInt canvas)
        {
            Color guide = Guide;
            guide.a *= .22f;
            for (int y = 0; y < canvas.height; y++)
            for (int x = 0; x < canvas.width; x++)
            {
                var offset = new Vector2Int(x, y);
                if (game.Gear.IsBackpackCell(canvas.min + offset)) continue;
                Rect tile = BackpackTile(grid, cell, offset);
                Rule(tile.x, tile.y, tile.width, 1f, guide);
                Rule(tile.x, tile.y, 1f, tile.height, guide);
                Rule(tile.x, tile.yMax - 1f, tile.width, 1f, guide);
                Rule(tile.xMax - 1f, tile.y, 1f, tile.height, guide);
            }
        }

        private void DrawBackpackPiece(Rect grid, float cell, BloomItem item, Vector2Int origin,
            int rotation, Color accent, Color edge)
        {
            Color fill = Color.Lerp(game.Theme.Background, accent, .36f);
            if (item == BloomItem.Pouch) fill.a = .72f;
            Color shadow = Color.Lerp(game.Theme.Background, edge, .34f);
            Color seam = Color.Lerp(fill, edge, .25f);
            float bevel = Mathf.Max(2f, Mathf.Round(cell * .04f));
            var offsets = game.Gear.Footprint(item, rotation);
            Rect? head = null;
            foreach (Vector2Int offset in offsets)
            {
                Vector2Int location = origin + offset;
                Rect tile = BackpackTile(grid, cell, location);
                if (!grid.Contains(tile.center)) continue;
                if (head == null || offset == Vector2Int.zero)
                    head = tile;

                bool left = location.x > 0 && HasCell(offsets, offset + Vector2Int.left);
                bool top = location.y > 0 && HasCell(offsets, offset + Vector2Int.down);
                bool right = tile.center.x + cell < grid.xMax && HasCell(offsets, offset + Vector2Int.right);
                bool bottom = tile.center.y + cell < grid.yMax && HasCell(offsets, offset + Vector2Int.up);
                float inset = cell * .06f;
                if (left) tile.xMin -= inset;
                if (top) tile.yMin -= inset;
                if (right) tile.xMax += inset;
                if (bottom) tile.yMax += inset;
                Texture(Texture2D.whiteTexture, tile, fill);
                Rule(tile.x, tile.y, tile.width, top ? 1 : bevel, top ? seam : edge);
                Rule(tile.x, tile.y, left ? 1 : bevel, tile.height, left ? seam : edge);
                float topRim = top ? 1 : bevel;
                float leftRim = left ? 1 : bevel;
                if (!right) Rule(tile.xMax - bevel, tile.y + topRim, bevel, tile.height - topRim, shadow);
                if (!bottom) Rule(tile.x + leftRim, tile.yMax - bevel, tile.width - leftRim, bevel, shadow);
            }

            if (item == BloomItem.Pouch || head is not Rect label) return;
            bool showName = cell >= 58f;
            InventoryGlyph(item, label.center + (showName ? Vector2.down * 10f : Vector2.zero), accent);
            if (showName)
                Text(BloomGear.Name(item), label.x + 3, label.center.y + 8, label.width - 6, 22,
                    14, game.Theme.Text, FontStyle.Bold, TextAnchor.MiddleCenter);
        }

        private static bool HasCell(IReadOnlyList<Vector2Int> offsets, Vector2Int cell)
        {
            for (int i = 0; i < offsets.Count; i++)
                if (offsets[i] == cell) return true;
            return false;
        }

        private static Rect BackpackTile(Rect grid, float cell, Vector2Int location)
        {
            float inset = cell * .06f;
            return new Rect(grid.x + location.x * cell + inset, grid.y + location.y * cell + inset,
                cell - 2 * inset, cell - 2 * inset);
        }

        private static Rect StashRow(Rect stash, int index) =>
            new Rect(stash.x + 9f, stash.y + 8f + index * 42f, stash.width - 18f, 37f);

        private void DrawStash(Rect stash)
        {
            var gear = game.Gear;
            bool holding = game.HeldInventoryItem.HasValue;
            bool target = holding && stash.Contains(Event.current.mousePosition);
            Text(holding ? "Stash / drop here" : "Stash", stash.x, stash.y - 33, stash.width, 24,
                15, target ? game.Theme.Accent : Dim, FontStyle.Bold);
            ButtonSurface(stash, game.Theme.Accent, target, false);

            for (int i = 0; i < BackpackModules; i++)
            {
                BloomItem item = BloomGame.InventoryItemAt(i);
                Rect row = StashRow(stash, i);
                int rank = gear.OwnedRank(item);
                bool packed = gear.TryGetPlacement(item, out _, out _);
                string status = rank == 0 ? "Missing" : RankLabel(rank) +
                    (game.HeldInventoryItem == item ? "  •  Held" : packed ? "  •  Packed" : "");
                Color color = rank > 0 ? gear.ColorFor(item) : Dim;
                bool selected = !game.InventoryOnGrid && game.InventorySelection == i;
                ButtonSurface(row, color, selected, row.Contains(Event.current.mousePosition));
                InventoryGlyph(item, new Vector2(row.x + 23, row.center.y), color, rank > 0 ? 1f : .36f);
                Text(BloomGear.Name(item), row.x + 47, row.y, row.width - 188, row.height,
                    16, color, FontStyle.Bold);
                Text(status, row.xMax - 136, row.y, 126, row.height, 13, color,
                    FontStyle.Normal, TextAnchor.MiddleRight);
            }

            Rect patch = StashRow(stash, PouchRow);
            bool patchHeld = game.HeldInventoryItem == BloomItem.Pouch;
            bool patchSelected = !game.InventoryOnGrid && game.InventorySelection == BloomGame.InventoryPouchIndex;
            Color patchColor = gear.Pouches > 0 ? gear.ColorFor(BloomItem.Pouch) : Dim;
            ButtonSurface(patch, patchColor, patchSelected || patchHeld, patch.Contains(Event.current.mousePosition));
            InventoryGlyph(BloomItem.Pouch, new Vector2(patch.x + 23, patch.center.y), patchColor,
                gear.Pouches > 0 ? 1f : .36f);
            Text(BloomGear.Name(BloomItem.Pouch), patch.x + 47, patch.y, patch.width - 188, patch.height,
                16, patchColor, FontStyle.Bold);
            Text(patchHeld ? "Held" : $"×{gear.Pouches}", patch.xMax - 136, patch.y, 126, patch.height, 13,
                patchColor, FontStyle.Normal, TextAnchor.MiddleRight);
        }

        private void DrawUtilities(Rect bounds)
        {
            Text("Utilities", bounds.x, bounds.y - 24f, bounds.width, 24, 15, Dim, FontStyle.Bold);
            int count = BloomGame.InventoryPouchIndex - BackpackModules;
            float cardWidth = (bounds.width - (count - 1) * 8f) / count;
            for (int i = 0; i < count; i++)
            {
                int index = BackpackModules + i;
                BloomItem item = BloomGame.InventoryItemAt(index);
                var gear = game.Gear;
                var card = new Rect(bounds.x + i * (cardWidth + 8f), bounds.y + 7f, cardWidth, bounds.height - 7f);
                bool available = item switch
                {
                    BloomItem.Repair => gear.RepairKits > 0,
                    BloomItem.MiniMap => gear.HasMiniMap,
                    _ => gear.HasAreaMap
                };
                string status = item == BloomItem.Repair ? $"{gear.RepairKits} / {BloomGear.RepairCapacity}"
                    : available ? "Unlocked" : "Locked";
                Color accent = gear.ColorFor(item);
                bool selected = !game.InventoryOnGrid && game.InventorySelection == index;
                ButtonSurface(card, accent, selected, card.Contains(Event.current.mousePosition));
                InventoryGlyph(item, new Vector2(card.center.x, card.y + 25), available || selected ? accent : Dim,
                    available ? 1f : .36f);
                Text(BloomGear.Name(item), card.x + 6, card.y + 46, card.width - 12, 24, 15,
                    game.Theme.Text, FontStyle.Bold, TextAnchor.MiddleCenter);
                Text(status, card.x + 6, card.y + 71, card.width - 12, 19, 12,
                    available ? accent : Dim, FontStyle.Normal, TextAnchor.MiddleCenter);
                if (GUI.Button(card, GUIContent.none, invisibleButton) && game.HeldInventoryItem == null)
                    game.InspectInventory(index);
            }
        }

        private void InventoryDetail(float x, float y, float contentWidth, bool controller)
        {
            BloomItem? focused = game.InventoryOnGrid ? PackedItemAt(game.InventoryCell)
                : BloomGame.InventoryItemAt(game.InventorySelection);
            BloomItem? held = game.HeldInventoryItem;
            if ((held ?? focused) is not BloomItem item)
            {
                if (game.Gear.IsBackpackCell(game.InventoryCell))
                    Text("Empty slot", x, y + 5, contentWidth, 58, 17, Dim);
                return;
            }

            const float actionWidth = 248f;
            float infoWidth = contentWidth - actionWidth - 20f;
            float actionX = x + contentWidth - actionWidth;
            var gear = game.Gear;
            Color accent = gear.ColorFor(item);
            Text(BloomGear.Name(item), x, y, infoWidth, 26, 22, accent, FontStyle.Bold);
            string detail = InventoryDescription(item, held.HasValue);
            Text(detail, x, y + 31f, infoWidth, 27, 16, Dim);

            string action = null;
            string unavailable = null;
            if (held.HasValue)
            {
                if (!game.InventoryOnGrid) action = "Stash";
                else if (game.InventoryPlacementValid) action = item == BloomItem.Pouch ? "Attach" : "Place";
                else unavailable = item == BloomItem.Pouch ? "Needs a free edge" : "Does not fit";
            }
            else if (item == BloomItem.Repair)
            {
                if (gear.CanUseRepair) action = "Use repair";
                else if (gear.RepairKits > 0) unavailable = "Suit full";
            }
            else if (item == BloomItem.AreaMap && gear.HasAreaMap)
                action = "Open map";
            else if (item == BloomItem.Pouch && gear.Pouches > 0)
            {
                if (gear.TryFindPouchPlacement(out _, out _)) action = "Lift patch";
                else unavailable = "No free edge";
            }
            else if (IsModule(item) && gear.OwnedRank(item) > 0)
                action = "Lift";

            if (action != null && Action(action, controller ? "A" : "Space", actionX, y + 7f, actionWidth, true))
                game.ActivateInventoryItem();
            if (unavailable != null)
                Text(unavailable, actionX, y + 7f, actionWidth, 42, 16, held.HasValue ? Alarm : Dim,
                    FontStyle.Bold, TextAnchor.MiddleRight);
        }

        private string InventoryDescription(BloomItem item, bool held)
        {
            var gear = game.Gear;
            if (item == BloomItem.Pouch)
                return $"Adds {gear.Footprint(item, 0).Count} slots along a backpack edge";
            if (item == BloomItem.Repair)
                return $"Restores up to {game.Player.RepairHealing} HP";
            if (item == BloomItem.Shotgun)
            {
                string trigger = game.Player.ControllerActive ? "LT" : "Q";
                int shotgunRank = gear.OwnedRank(item);
                string upgrade = shotgunRank == 2 ? "  •  +1 damage on hit" : "";
                int hands = gear.HandCost(item);
                string grip = hands == 1 ? "1 hand" : $"{hands} hands";
                return $"{grip}  •  {trigger} fire  •  {BloomCombat.ShotgunRecovery(shotgunRank):0.00}s recovery{upgrade}";
            }
            if (!IsModule(item)) return BloomGear.Description(item);

            int rank = gear.OwnedRank(item);
            string effect = ModuleEffect(item, gear.RankBonus(item) * Mathf.Max(1, rank));
            if (rank == 0) return effect + " per rank";
            if (held && game.InventoryOnGrid && gear.WouldLink(item, game.InventoryCell, game.InventoryRotation))
                return effect + "  •  Link preview " + ModuleEffect(item, gear.LinkBonus(item));
            if (!held && gear.IsLinked(item))
                return effect + "  •  Link " + ModuleEffect(item, gear.LinkBonus(item));
            return held || gear.IsEquipped(item) ? effect : effect + " when packed";
        }

        private static string ModuleEffect(BloomItem item, float bonus)
        {
            float percent = bonus * 100f;
            return item switch
            {
                BloomItem.Reel => $"+{percent:0.#}% swing",
                BloomItem.Coil => $"+{percent:0.#}% melee speed",
                BloomItem.Capacitor => $"-{percent:0.#}% dash cooldown",
                _ => string.Empty
            };
        }

        private static bool IsModule(BloomItem item) =>
            item is BloomItem.Reel or BloomItem.Coil or BloomItem.Capacitor or BloomItem.Shotgun;

        private static string RankLabel(int rank) => rank > 1 ? "Rank II" : "Rank I";

        private bool DrawItemSprite(BloomItem item, Vector2 center, float size, float opacity)
        {
            Sprite sprite = BloomItemArt.SpriteFor(item, game.Theme);
            if (sprite == null) return false;
            if (sprite.packed && (sprite.packingMode != SpritePackingMode.Rectangle ||
                sprite.packingRotation != SpritePackingRotation.None)) return false;

            Texture2D texture = sprite.texture;
            Rect source = sprite.packed ? sprite.textureRect : sprite.rect;
            Vector2 dimensions = source.size * (size / Mathf.Max(source.width, source.height));
            var target = new Rect(center - dimensions * .5f, dimensions);
            var uv = new Rect(source.x / texture.width, source.y / texture.height,
                source.width / texture.width, source.height / texture.height);
            Color previous = GUI.color;
            GUI.color = new Color(1f, 1f, 1f, opacity);
            GUI.DrawTextureWithTexCoords(target, texture, uv);
            GUI.color = previous;
            return true;
        }

        private void InventoryGlyph(BloomItem item, Vector2 center, Color color, float opacity = 1f)
        {
            if (DrawItemSprite(item, center, 31f, opacity)) return;
            float x = center.x;
            float y = center.y;
            switch (item)
            {
                case BloomItem.Reel:
                    Circle(x, y, 28, color, true);
                    Circle(x, y, 7, color);
                    break;
                case BloomItem.Coil:
                    Stroke(new Vector2(x - 12, y + 8), new Vector2(x - 2, y - 9), 3, color);
                    Stroke(new Vector2(x - 2, y - 9), new Vector2(x + 2, y + 9), 3, color);
                    Stroke(new Vector2(x + 2, y + 9), new Vector2(x + 12, y - 8), 3, color);
                    break;
                case BloomItem.Capacitor:
                    Rule(x - 3, y - 13, 6, 3, color);
                    Rule(x - 9, y - 9, 18, 21, color);
                    Rule(x - 5, y - 6, 10, 7, game.Theme.Background);
                    break;
                case BloomItem.Shotgun:
                    Rule(x - 13, y - 5, 26, 4, color);
                    Rule(x - 13, y - 1, 13, 4, color);
                    Rule(x - 13, y + 3, 6, 4, color);
                    break;
                case BloomItem.Hammer:
                    Rule(x - 12, y - 2, 20, 4, color);
                    Rule(x + 5, y - 10, 7, 20, color);
                    break;
                case BloomItem.Repair:
                    Rule(x - 3, y - 13, 6, 26, color);
                    Rule(x - 13, y - 3, 26, 6, color);
                    break;
                case BloomItem.MiniMap:
                    Circle(x, y, 28, color, true);
                    Rule(x - 9, y - 1, 18, 2, color);
                    Rule(x - 1, y - 9, 2, 18, color);
                    break;
                case BloomItem.AreaMap:
                    Rule(x - 13, y - 10, 26, 2, color);
                    Rule(x - 13, y + 8, 26, 2, color);
                    Rule(x - 13, y - 10, 2, 20, color);
                    Rule(x + 11, y - 10, 2, 20, color);
                    Stroke(new Vector2(x - 7, y + 5), new Vector2(x + 7, y - 5), 2, color);
                    break;
                case BloomItem.Pouch:
                    var shape = game.Gear.Footprint(item, 0);
                    Vector2Int last = Vector2Int.zero;
                    foreach (Vector2Int offset in shape) last = Vector2Int.Max(offset, last);
                    float step = Mathf.Min(12f, 26f / game.Gear.PouchReach);
                    foreach (Vector2Int offset in shape)
                        Rule(x + (offset.x - (last.x + 1) * .5f) * step,
                            y + (offset.y - (last.y + 1) * .5f) * step, step - 1, step - 1, color);
                    break;
            }
        }

        private void AreaMap()
        {
            Texture(Texture2D.whiteTexture, new Rect(0, 0, width, height), game.Theme.Overlay);
            var arena = game.Arena;
            float aspect = (arena.Right - arena.Left) / Mathf.Max(1f, arena.Ceiling - arena.Floor);
            float maxMapWidth = Mathf.Min(960f, width - 136f);
            float mapHeight = Mathf.Min(maxMapWidth / aspect, Mathf.Min(510f, height - 186f));
            float mapWidth = mapHeight * aspect;
            float panelWidth = Mathf.Max(650f, mapWidth);
            float x = (width - panelWidth) * .5f;
            float y = (height - mapHeight - 130f) * .5f;
            var map = new Rect((width - mapWidth) * .5f, y + 58f, mapWidth, mapHeight);

            Text(BloomRoute.Name(game.Stop), x, y, panelWidth, 48, 35, game.Theme.Text, FontStyle.Bold);
            int area = arena.AreaAt(game.Player.Position.x);
            if (arena.AreaCount > 1)
                Text(arena.AreaName(area), x + panelWidth - 220, y + 11, 220, 27, 16, Dim,
                    FontStyle.Bold, TextAnchor.MiddleRight);
            Rule(x, y + 48, panelWidth, 1, Guide);
            if (arena.IsStreetMap)
                DrawStreetMap(map, true);
            else
                DrawSideMap(map, true);

            float legend = map.yMax + 34f;
            MapKey("You", x + 8, legend, game.Theme.Accent);
            MapKey("Fuel", x + 73, legend, game.Theme.Reward);
            MapKey("Case", x + 143, legend, game.Theme.GetColor(BloomVisualKind.ClosedCase), true);
            MapKey("Transport", x + 222, legend, game.Combat.StopCleared ? game.Theme.Accent : game.Theme.Text, true);
            if (game.Combat.BossPosition.HasValue)
                MapKey("Warden", x + 348, legend, Alarm);

            string close = game.Player.ControllerActive ? "LB / B" : "M / Esc";
            if (Action("Close", close, x + panelWidth - 192, map.yMax + 13, 192, false))
                game.CloseMap();
        }

        private void MapKey(string label, float x, float y, Color color, bool hollow = false)
        {
            Circle(x, y, 8, color, hollow);
            Text(label, x + 10, y - 10, 100, 20, 13, Dim);
        }

        private void DrawStreetMap(Rect map, bool detailed)
        {
            var arena = game.Arena;
            Texture(Texture2D.whiteTexture, new Rect(map.xMin - 2, map.yMin - 2, map.width + 4, map.height + 4), game.Theme.Background);
            if (arena.Street.MapTexture != null)
                Texture(arena.Street.MapTexture, map, new Color(.72f, .75f, .79f, 1f));
            DrawMapMarkers(map, detailed);
        }

        private void DrawSideMap(Rect map, bool detailed)
        {
            var arena = game.Arena;
            int area = arena.AreaAt(game.Player.Position.x);
            if (detailed)
            {
                Texture(Texture2D.whiteTexture, map, game.Theme.Background);
                Rule(map.xMin, map.yMin, map.width, 1, Guide);
                Rule(map.xMin, map.yMin, 1, map.height, Guide);
                Rule(map.xMax - 1, map.yMin, 1, map.height, Guide);
            }
            for (int i = 0; i < arena.AreaCount; i++)
            {
                float left = i == 0 ? arena.Left : arena.AreaEdges[i - 1];
                float right = i == arena.AreaEdges.Length ? arena.Right : arena.AreaEdges[i];
                float from = MapPoint(new Vector2(left, 0), map).x;
                float to = MapPoint(new Vector2(right, 0), map).x;
                bool visited = game.VisitedArea(i);
                Color border = i == area ? game.Theme.Accent : visited ? Dim : Guide;
                if (detailed && visited)
                {
                    var fill = border;
                    fill.a = i == area ? .1f : .055f;
                    Texture(Texture2D.whiteTexture, new Rect(from, map.yMin, to - from, map.height), fill);
                }
                Rule(from + 2f, map.yMax, to - from - 4f, 1f, border);
            }
            foreach (var divider in arena.Dividers)
            {
                Vector2 topGap = MapPoint(new Vector2(divider.X, divider.GapHigh), map);
                Vector2 bottomGap = MapPoint(new Vector2(divider.X, divider.GapLow), map);
                Rule(topGap.x, map.yMin, 1, topGap.y - map.yMin, Guide);
                Rule(bottomGap.x, bottomGap.y, 1, map.yMax - bottomGap.y, Guide);
            }

            if (detailed)
                foreach (Vector2 anchor in arena.Anchors)
                    if (game.VisitedArea(arena.AreaAt(anchor.x)))
                    {
                        Vector2 point = MapPoint(anchor, map);
                        Circle(point.x, point.y, 4, Dim, true);
                    }
            DrawMapMarkers(map, detailed);
        }

        private void DrawMapMarkers(Rect map, bool detailed)
        {
            var arena = game.Arena;
            Vector2 exit = MapPoint(arena.Exit, map);
            Circle(exit.x, exit.y, detailed ? 14 : 8, game.Combat.StopCleared ? game.Theme.Accent : game.Theme.Text, true);
            if (!game.Combat.StopCleared)
                for (int i = 0; i < game.Fuel.Count; i++)
                    if (game.Fuel.PositionAt(i, discoveredOnly: true) is Vector2 position)
                    {
                        Vector2 cell = MapPoint(position, map);
                        Circle(cell.x, cell.y, detailed ? 9 : 5, game.Theme.Reward, game.Fuel.IsReserve(i));
                    }
            for (int i = 0; i < game.Gear.Count; i++)
                if (game.Gear.PositionAt(i, discoveredOnly: true) is Vector2 position)
                {
                    Vector2 pod = MapPoint(position, map);
                    Circle(pod.x, pod.y, detailed ? 10 : 5, game.Gear.MarkerAt(i), true);
                }
            if (game.Combat.BossPosition is Vector2 boss)
            {
                Vector2 marker = MapPoint(boss, map);
                Circle(marker.x, marker.y, detailed ? 11 : 7, Alarm);
            }
            Vector2 player = MapPoint(game.Player.Position, map);
            if (detailed) Circle(player.x, player.y, 16, game.Theme.Background);
            Circle(player.x, player.y, detailed ? 11 : 7, game.Theme.Accent);
        }

        private Vector2 MapPoint(Vector2 world, Rect map)
        {
            var arena = game.Arena;
            return new Vector2(map.xMin + map.width * Mathf.InverseLerp(arena.Left, arena.Right, world.x),
                map.yMax - map.height * Mathf.InverseLerp(arena.Floor, arena.Ceiling, world.y));
        }

        private void Status(string value, Color color, float? progress = null)
        {
            float x = width * .5f - 175;
            float y = height - 148;
            Rule(x + 84, y + 28, 182, 1, progress.HasValue ? Guide : color);
            if (progress.HasValue)
                Rule(x + 84, y + 27, 182 * Mathf.Clamp01(progress.Value), 3, color);
            Text(value, x, y, 350, 24, 15, color, FontStyle.Bold, TextAnchor.MiddleCenter);
        }

        private void Overlay(string heading, string primary, System.Action action)
        {
            Texture(Texture2D.whiteTexture, new Rect(0, 0, width, height), game.Theme.Overlay);
            float x = width * .5f - 177;
            float y = height * .5f - 144;
            var accent = game.State == BloomGame.Phase.Lost ? Alarm : game.Theme.Accent;
            Circle(x + 13, y + 12, 22, accent, true);
            Rule(x + 32, y + 11, 322, 1, Guide);
            Text(heading, x, y + 28, 415, 74, 57, game.Theme.Text, FontStyle.Bold);
            bool result = game.State != BloomGame.Phase.Paused;
            if (result)
            {
                Text(Clock(game.Elapsed) + "    •    " + game.Combat.Kills + " kills    •    Seed " + game.Route.Seed,
                    x + 2, y + 106, 415, 24, 17, Dim);
                if (game.UnlockedThisRun)
                    Text("Heavy strike unlocked", x + 2, y + 138, 360, 25, 16, game.Theme.Reward, FontStyle.Bold);
            }

            float buttons = y + (game.UnlockedThisRun ? 188 : result ? 154 : 125);
            if (Action(primary, "Space / A", x, buttons, 354, true))
                action();
            if (Action("Main menu", "", x, buttons + 49, 354, false))
                game.ShowTitle();
            if (game.State == BloomGame.Phase.Paused)
            {
                bool controller = game.Player.ControllerActive;
                if (Action("Inventory", controller ? "R3" : "I", x, buttons + 98, 354, false))
                    game.OpenInventory();
                if (game.Gear.HasAreaMap && Action("Area map", controller ? "LB" : "M",
                    x, buttons + 147, 354, false))
                    game.OpenMap();
                Sound(width - 204, 33);
            }
        }

        private void Sound(float x, float y)
        {
            if (Action(game.Muted ? "Sound off" : "Sound on", "", x, y, 158, false))
                game.ToggleSound();
        }

        private bool Action(string label, string binding, float x, float y, float w, bool primary)
        {
            var bounds = new Rect(x, y, w, 42);
            bool hover = bounds.Contains(Event.current.mousePosition);
            Color color = hover ? game.Theme.Text : primary ? game.Theme.Accent : Dim;
            if (!buttonArt.Draw(bounds, primary, hover))
                ButtonSurface(bounds, game.Theme.Accent, primary, hover);
            if (primary)
            {
                Stroke(new Vector2(x + 15, y + 14), new Vector2(x + 22, y + 21), 2, color);
                Stroke(new Vector2(x + 22, y + 21), new Vector2(x + 15, y + 28), 2, color);
            }
            float inset = primary ? 35f : 13f;
            float bindingWidth = string.IsNullOrEmpty(binding) ? 0f : Mathf.Min(105f, w * .36f);
            Text(label, x + inset, y + 2, w - inset - 12 - bindingWidth, 38,
                primary ? 23 : 16, color, FontStyle.Bold);
            if (bindingWidth > 0f)
                Text(binding, x + w - bindingWidth - 10, y + 4, bindingWidth, 34, 15, color, FontStyle.Normal, TextAnchor.MiddleRight);
            return GUI.Button(bounds, GUIContent.none, invisibleButton);
        }

        private Color ButtonSurface(Rect bounds, Color accent, bool emphasized, bool hover)
        {
            Color color = hover ? game.Theme.Text : emphasized ? accent : Dim;
            var fill = Color.Lerp(game.Theme.Background, accent, emphasized ? .15f : hover ? .12f : .045f);
            fill.a = .94f;
            Texture(Texture2D.whiteTexture, bounds, fill);
            Rule(bounds.xMin, bounds.yMax - 1, bounds.width, 1, emphasized || hover ? color : Guide);
            if (emphasized || hover)
                Rule(bounds.xMin, bounds.yMin, 2, bounds.height, color);
            return color;
        }

        private void Hint(string binding, string label, float x, float y, float columnWidth)
        {
            Circle(x + 4, y + 8, 5, game.Theme.Accent);
            Text(binding + "  " + label, x + 14, y - 3, columnWidth - 14, 22, 14, game.Theme.Text);
        }

        private void Text(string value, float x, float y, float w, float h, int size, Color color,
            FontStyle style = FontStyle.Normal, TextAnchor alignment = TextAnchor.MiddleLeft)
        {
            bool heading = size >= 30;
            Font face = heading ? menuFont : hudFont;
            int renderedSize = size;
            if (face != fallbackFont)
            {
                // Both pixel faces have small ink for their em size. Keep their native weight.
                float scale = heading ? 1.72f : 1.85f;
                renderedSize = Mathf.Max(16, 8 * Mathf.RoundToInt(size * scale / 8f));
                style = FontStyle.Normal;
            }

            labelContent.text = value;
            var label = Style(face, renderedSize, style, alignment);
            float measured = label.CalcSize(labelContent).x;
            if (measured > w)
                label = Style(face, Mathf.Max(1, Mathf.FloorToInt(renderedSize * w / measured)), style, alignment);
            label.normal.textColor = color;
            GUI.Label(new Rect(x, y, w, h), labelContent, label);
        }

        private GUIStyle Style(Font face, int size, FontStyle weight, TextAnchor alignment)
        {
            var key = (face, size, weight, alignment);
            if (!styles.TryGetValue(key, out var style))
            {
                style = new GUIStyle(GUIStyle.none)
                {
                    font = face,
                    fontSize = size,
                    fontStyle = weight,
                    alignment = alignment,
                    clipping = TextClipping.Clip,
                    richText = false
                };
                styles.Add(key, style);
            }
            return style;
        }

        private void Circle(float x, float y, float diameter, Color color, bool hollow = false)
        {
            if (diameter <= 0f) return;
            Texture(hollow ? ring : disc, new Rect(x - diameter * .5f, y - diameter * .5f, diameter, diameter), color);
        }

        private static void Rule(float x, float y, float w, float h, Color color)
        {
            if (w > 0f) Texture(Texture2D.whiteTexture, new Rect(x, y, w, h), color);
        }

        private static string Clock(float time)
        {
            int seconds = Mathf.FloorToInt(time);
            return $"{seconds / 60:00}:{seconds % 60:00}";
        }

        private static void Texture(Texture texture, Rect rect, Color color)
        {
            var previous = GUI.color;
            GUI.color = color;
            GUI.DrawTexture(rect, texture);
            GUI.color = previous;
        }

        private static Texture2D MakeCircle(bool hollow)
        {
            const int size = 64;
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                hideFlags = HideFlags.HideAndDontSave,
                wrapMode = TextureWrapMode.Clamp
            };
            var pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float u = x + .5f - size * .5f;
                float v = y + .5f - size * .5f;
                float distance = Mathf.Sqrt(u * u + v * v);
                float edge = Mathf.Clamp01(size * .5f - distance);
                if (hollow) edge *= Mathf.Clamp01(distance - size * .416f);
                pixels[y * size + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(edge * 255f));
            }
            texture.SetPixels32(pixels);
            texture.Apply(false, true);
            return texture;
        }

        internal void Dispose()
        {
            backpackArt.Dispose();
            Object.Destroy(disc);
            Object.Destroy(ring);
        }
    }
}
