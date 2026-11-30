using System.Collections.Generic;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Bloom
{
    internal sealed class BloomInterface
    {
        private Color Dim => game.Theme.Muted;
        private Color Guide => game.Theme.Guide;
        private Color Alarm => game.Theme.Warning;
        private readonly BloomGame game;
        private readonly BloomButtonArt buttonArt = new();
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
                Text("SUIT " + game.Player.Health + "/" + game.Player.MaxHealth, 42, 35, 164, 25, 14, Dim, FontStyle.Bold);
                InstalledGear(42, 68);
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
                        string detail = fuel > 0 ? fuel + " fuel  •  " + BloomRoute.Reward(kind) : "Defeat the Warden";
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
            bool street = game.Arena.IsStreetMap;
            Color streetPanel = game.Theme.Background;
            streetPanel.a = .84f;
            if (street)
            {
                Texture(Texture2D.whiteTexture, new Rect(left - 12, 25, 288, game.Gear.EquipmentCount > 0 ? 128 : 83), streetPanel);
                Texture(Texture2D.whiteTexture, new Rect(width - 352, 25, 208, 65), streetPanel);
            }
            Text("SUIT", left, 32, 52, 22, 14, Dim, FontStyle.Bold);
            float suitSpacing = Mathf.Min(21f, 100f / Mathf.Max(1, player.MaxHealth - 1));
            float suitPipSize = Mathf.Min(13f, suitSpacing * .75f);
            for (int i = 0; i < player.MaxHealth; i++)
            {
                bool full = i < player.Health;
                Circle(left + 68 + i * suitSpacing, 43, suitPipSize,
                    full ? (player.Health < 3 ? Alarm : game.Theme.Text) : Guide, !full);
            }

            float dashX = left + 207;
            Circle(dashX, 43, 18, player.DashReady ? game.Theme.Accent : Guide, true);
            Circle(dashX, 43, 11 * player.DashCharge, game.Theme.Accent);
            Text("DASH", dashX + 16, 33, 62, 21, 13, Dim, FontStyle.Bold);

            Rule(left, 68, 263, 1, Guide);
            Rule(left, 68, 263 * Mathf.Clamp01(combat.Experience / Mathf.Max(1f, combat.ExperienceToNext)), 2, game.Theme.Accent);
            Text("LV " + combat.Level, left, 76, 70, 24, 17, game.Theme.Accent, FontStyle.Bold);
            Text("THREAT " + combat.Threat, left + 95, 76, 168, 24, 15, combat.Threat >= 3 ? Alarm : Dim,
                FontStyle.Bold, TextAnchor.MiddleRight);
            InstalledGear(left, 118);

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
            HudTab(InventoryButtonBounds(width, height), player.ControllerActive ? "R3" : "I", "INVENTORY");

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
                const string attack = "Swing through enemies to strike";
                Text(final ? attack : attack + "     Gold circles  •  Fuel", left, height - 49, 430, 21, 14, Dim);
            }
        }

        private void InstalledGear(float x, float y)
        {
            for (int slot = 0; slot < game.Gear.Slots; slot++)
            {
                if (game.Gear.At(slot) is not BloomItem item) continue;
                var color = game.Gear.ColorFor(item);
                string suffix = game.Gear.RankAt(slot) == 2 ? " II" : "";
                Circle(x + slot * 122f + 5, y + 10f, 8.5f, color, true);
                Text(BloomGear.Name(item) + suffix, x + slot * 122f + 17, y, 105, 20, 14, color, FontStyle.Bold);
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

        private void Inventory()
        {
            Texture(Texture2D.whiteTexture, new Rect(0, 0, width, height), game.Theme.Overlay);
            float panelWidth = Mathf.Min(1000f, width - 110f);
            var panel = new Rect((width - panelWidth) * .5f, (height - 476f) * .5f, panelWidth, 476f);
            Texture(Texture2D.whiteTexture, panel, game.Theme.Background);
            Rule(panel.x, panel.y, panel.width, 1, Guide);
            Rule(panel.x, panel.y, 44, 3, game.Theme.Accent);

            float x = panel.x + 24;
            float y = panel.y + 16;
            float contentWidth = panel.width - 48;
            bool controller = game.Player.ControllerActive;
            Text("Inventory", x, y, 390, 49, 38, game.Theme.Text, FontStyle.Bold);
            if (Action("Close", controller ? "R3 / B" : "I / Esc", x + contentWidth - 206, y + 3, 206, false))
            {
                game.CloseInventory();
                return;
            }
            Rule(x, y + 62, contentWidth, 1, Guide);

            Text("Equipped", x, y + 79, 160, 24, 15, Dim, FontStyle.Bold);
            float slotWidth = (contentWidth - 11) * .5f;
            for (int slot = 0; slot < game.Gear.Slots; slot++)
                InventorySlot(new Rect(x + slot * (slotWidth + 11), y + 108, slotWidth, 46), slot);

            const float gap = 9f;
            int itemCount = BloomGame.InventoryItemCount;
            float cardWidth = (contentWidth - (itemCount - 1) * gap) / itemCount;
            for (int i = 0; i < itemCount; i++)
            {
                var card = new Rect(x + i * (cardWidth + gap), y + 180, cardWidth, 112);
                InventoryCard(card, BloomGame.InventoryItemAt(i), i);
            }

            BloomItem selected = BloomGame.InventoryItemAt(game.InventorySelection);
            var accent = game.Gear.ColorFor(selected);
            float detailY = y + 309;
            Rule(x, detailY, contentWidth, 1, Guide);
            const float actionWidth = 256f;
            float detailWidth = contentWidth - actionWidth - 20;
            Text(BloomGear.Name(selected), x, detailY + 13, detailWidth, 25, 22, accent, FontStyle.Bold);
            Text(BloomGear.Description(selected), x, detailY + 43, detailWidth, 29, 17, Dim);

            string activation = InventoryAction(selected);
            float actionX = x + contentWidth - actionWidth;
            if (activation != null)
            {
                if (Action(activation, controller ? "A" : "Space", actionX, detailY + 23, actionWidth, true))
                    game.ActivateInventoryItem();
            }
            else
            {
                string reason = selected switch
                {
                    BloomItem.Repair when game.Gear.RepairKits > 0 => "Suit full",
                    _ when IsModule(selected) && game.Gear.OwnedRank(selected) > 0 => "Unequip a module first",
                    _ => null
                };
                if (reason != null)
                    Text(reason, actionX, detailY + 23, actionWidth, 42, 16, Dim,
                        FontStyle.Bold, TextAnchor.MiddleRight);
            }

            Rule(x, y + 403, contentWidth, 1, Guide);
            Text(controller ? "Stick / D-pad to select" : "A / D or arrows to select",
                x, y + 416, contentWidth, 24, 14, Dim);
        }

        private void InventorySlot(Rect slot, int index)
        {
            BloomItem? item = game.Gear.At(index);
            string name = item is BloomItem equipped
                ? $"{BloomGear.Name(equipped)}  {RankLabel(game.Gear.RankAt(index))}" : "Empty";
            var color = item is BloomItem kind ? game.Gear.ColorFor(kind) : Dim;
            ButtonSurface(slot, color, false, false);
            Circle(slot.x + 20, slot.center.y, 10, item.HasValue ? color : Guide, !item.HasValue);
            Text(name, slot.x + 36, slot.y, slot.width - 48, slot.height, 17, color, FontStyle.Bold);
        }

        private void InventoryCard(Rect card, BloomItem item, int index)
        {
            var gear = game.Gear;
            int rank = IsModule(item) ? gear.OwnedRank(item) : 0;
            bool available = item switch
            {
                BloomItem.Repair => gear.RepairKits > 0,
                BloomItem.MiniMap => gear.HasMiniMap,
                BloomItem.AreaMap => gear.HasAreaMap,
                _ => rank > 0
            };
            string status = item switch
            {
                BloomItem.Repair => $"{gear.RepairKits} / {BloomGear.RepairCapacity}",
                BloomItem.MiniMap or BloomItem.AreaMap => available ? "Unlocked" : "Locked",
                _ when available => gear.IsEquipped(item) ? RankLabel(rank) + "  •  Equipped" : RankLabel(rank),
                _ => "Missing"
            };
            var accent = gear.ColorFor(item);
            bool selected = index == game.InventorySelection;
            bool hover = card.Contains(Event.current.mousePosition);
            ButtonSurface(card, accent, selected, hover);
            InventoryGlyph(item, new Vector2(card.center.x, card.y + 31), available || selected ? accent : Dim);
            Text(BloomGear.Name(item), card.x + 7, card.y + 57, card.width - 14, 26, 17,
                available || selected || hover ? game.Theme.Text : Dim, FontStyle.Bold, TextAnchor.MiddleCenter);
            Text(status, card.x + 7, card.y + 84, card.width - 14, 20, 12,
                available ? accent : Dim, FontStyle.Normal, TextAnchor.MiddleCenter);
            if (GUI.Button(card, GUIContent.none, invisibleButton))
                game.InspectInventory(index);
        }

        private string InventoryAction(BloomItem item)
        {
            if (item == BloomItem.Repair)
                return game.Gear.CanUseRepair ? "Use repair" : null;
            if (item == BloomItem.AreaMap)
                return game.Gear.HasAreaMap ? "Open map" : null;
            if (!IsModule(item) || game.Gear.OwnedRank(item) <= 0)
                return null;
            if (game.Gear.IsEquipped(item))
                return "Unequip";
            return game.Gear.EquipmentCount < game.Gear.Slots ? "Equip" : null;
        }

        private static bool IsModule(BloomItem item) =>
            item is BloomItem.Reel or BloomItem.Coil or BloomItem.Capacitor;

        private static string RankLabel(int rank) => rank > 1 ? "Rank II" : "Rank I";

        private void InventoryGlyph(BloomItem item, Vector2 center, Color color)
        {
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
            Object.Destroy(disc);
            Object.Destroy(ring);
        }
    }
}
