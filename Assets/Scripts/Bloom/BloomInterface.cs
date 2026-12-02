using System.Collections.Generic;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Bloom
{
    internal sealed class BloomInterface
    {
        private const int BackpackModules = BloomGame.InventoryModuleCount;
        private const int ToolbarCellCount = 8;
        private const int ToolbarCellPixels = 18;
        private const int ToolbarGapPixels = 2;
        private const int ToolbarPaddingPixels = 8;
        private const int ToolbarFramePixelsWide = 2 * ToolbarPaddingPixels +
            ToolbarCellCount * ToolbarCellPixels + (ToolbarCellCount - 1) * ToolbarGapPixels;
        private const int ToolbarFramePixelsHigh = 35;
        private const float ToolbarPixelScale = 3.5f;
        private const int ToolbarLabelSize = 17;
        private const float WeaponHudRowHeight = 25f;
        private static readonly (BloomToolbarAction Action, int Cell, string Key, string ControllerKey)[] ToolbarItems =
        {
            (BloomToolbarAction.Repair, 0, "1", "DN"),
            (BloomToolbarAction.Pouch, 3, "4", "RT")
        };
        private Color Dim => game.Theme.Muted;
        private Color Guide => game.Theme.Guide;
        private Color Alarm => game.Theme.Warning;
        private Color ExperienceColor => Color.Lerp(game.Theme.Reward, new Color(1f, .95f, .25f), .72f);
        private readonly BloomGame game;
        private readonly BloomButtonArt buttonArt;
        private readonly BloomBackpackArt backpackArt = new();
        private readonly Texture2D disc;
        private readonly Texture2D ring;
        private readonly Texture2D toolbarTray;
        private readonly Texture2D filledHeart;
        private readonly Texture2D emptyHeart;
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
            buttonArt = new BloomButtonArt(game.Theme);
            fallbackFont = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            menuFont = game.Theme.MenuFont ? game.Theme.MenuFont : fallbackFont;
            hudFont = game.Theme.HudFont ? game.Theme.HudFont : menuFont;
            disc = MakeCircle(false);
            ring = MakeCircle(true);
            toolbarTray = MakeToolbarTray(game.Theme.ToolbarFillOpacity);
            filledHeart = MakeHealthHeart(true, Alarm);
            emptyHeart = MakeHealthHeart(false, Dim);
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
                    Status("EXTRACTING", game.Theme.Accent);
                    break;
                case BloomGame.Phase.Won:
                    Overlay("Extracted", "New run", game.StartRun);
                    break;
            }
            GUI.matrix = previous;
        }

        internal bool MousePressOnPause() =>
            PointerPress(out Vector2 pointer, out Vector2 view) && PauseBounds(view.x).Contains(pointer);

        internal BloomToolbarAction ToolbarActionAt(Vector2 inputPointer)
        {
            if (!TryToolbarPointer(inputPointer, out Vector2 pointer, out Rect bar)) return BloomToolbarAction.None;
            foreach (var item in ToolbarItems)
                if (ToolbarCellBounds(item.Cell, bar).Contains(pointer) && ToolbarAvailable(item.Action))
                    return item.Action;
            return BloomToolbarAction.None;
        }

        internal bool IsToolbarPointer(Vector2 inputPointer) => TryToolbarPointer(inputPointer, out _, out _);

        private bool TryToolbarPointer(Vector2 inputPointer, out Vector2 pointer, out Rect bar)
        {
            pointer = Vector2.zero;
            bar = default;
            if (game.State != BloomGame.Phase.Playing) return false;
            float scale = InterfaceScale();
            if (scale <= 0f) return false;
            pointer = new Vector2(inputPointer.x, Screen.height - inputPointer.y) / scale;
            bar = ToolbarFrame(Screen.width / scale, Screen.height / scale);
            return bar.Contains(pointer);
        }

        internal Rect ToolbarBounds(BloomToolbarAction action)
        {
            if (!ToolbarAvailable(action)) return default;
            foreach (var item in ToolbarItems)
                if (item.Action == action) return ToolbarCellBounds(item.Cell);
            return default;
        }

        internal Rect ToolbarCellBounds(int index) => ToolbarCellBounds(index, ScreenToolbarFrame());

        internal Rect ToolbarVitalsBounds() => VitalsBounds(ScreenToolbarFrame());

        private static Rect ScreenToolbarFrame()
        {
            float scale = InterfaceScale();
            return scale > 0f ? ToolbarFrame(Screen.width / scale, Screen.height / scale) : default;
        }

        private static Rect ToolbarCellBounds(int index, Rect bar)
        {
            if (index < 0 || index >= ToolbarCellCount || bar.width <= 0f) return default;
            float cellSize = ToolbarCellPixels * ToolbarPixelScale;
            return new Rect(bar.x + ToolbarCellPixelX(index) * ToolbarPixelScale,
                bar.y + ToolbarPaddingPixels * ToolbarPixelScale, cellSize, cellSize);
        }

        private static int ToolbarCellPixelX(int index) =>
            ToolbarPaddingPixels + index * (ToolbarCellPixels + ToolbarGapPixels);

        private static Rect ToolbarFrame(float screenWidth, float screenHeight)
        {
            const float frameWidth = ToolbarFramePixelsWide * ToolbarPixelScale;
            const float frameHeight = ToolbarFramePixelsHigh * ToolbarPixelScale;
            return new Rect((screenWidth - frameWidth) * .5f, screenHeight - 19f - frameHeight, frameWidth, frameHeight);
        }

        private static Rect VitalsBounds(Rect bar)
        {
            const float height = 46f;
            const float gap = 7f;
            return new Rect(bar.x, bar.y - height - gap, bar.width, height);
        }

        private bool ToolbarAvailable(BloomToolbarAction action) => action switch
        {
            BloomToolbarAction.Repair => game.Gear.RepairKits > 0,
            BloomToolbarAction.Pouch => game.Gear.TryFindPouchPlacement(out _, out _),
            _ => false
        };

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

        private void Title()
        {
            const float menuWidth = 560f;
            float x = (width - menuWidth) * .5f;
            float y = height * .5f - 208f;
            Rule(x, y + 3, menuWidth, 1, Guide);
            Rule(x, y + 2, 44, 3, game.Theme.Accent);
            Text("BLOOM", x, y + 30, menuWidth, 114, 104, game.Theme.Text, FontStyle.Bold);
            Text("Hunt for fuel. Escape Crosswind.", x, y + 148, menuWidth, 33, 22, Dim);
            string start = game.Player.ControllerActive ? "A" : "Space";
            if (Action("Start run", start, x, y + 206, 352, true))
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
            Hint("AUTO", "Weapons", x + 424, foot + 21, 136);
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
            var player = game.Player;
            var combat = game.Combat;
            DrawExperiencePops();
            bool street = game.Arena.IsStreetMap;
            Color streetPanel = game.Theme.Background;
            streetPanel.a = .84f;
            if (street)
            {
                var loot = new Rect(width - 352, 25, 208, 96);
                Color lootPanel = game.Theme.Background;
                lootPanel.a = .46f;
                Texture(Texture2D.whiteTexture, loot, lootPanel);
            }

            Rect pause = PauseBounds(width);
            bool pauseHover = pause.Contains(Event.current.mousePosition) && game.State == BloomGame.Phase.Playing;
            var pauseArtBounds = new Rect(pause.center - Vector2.one * 17f, Vector2.one * 34f);
            if (!buttonArt.DrawPause(pauseArtBounds, pauseHover))
            {
                var pauseColor = pauseHover ? game.Theme.Text : Dim;
                if (street) Circle(pause.center.x, pause.center.y, 35, streetPanel);
                Circle(pause.center.x, pause.center.y, 35, pauseColor, true);
                Rule(pause.center.x - 4.5f, pause.center.y - 5, 2, 10, pauseColor);
                Rule(pause.center.x + 2.5f, pause.center.y - 5, 2, 10, pauseColor);
            }
            if (GUI.Button(pause, GUIContent.none, invisibleButton))
                game.Pause();

            float right = width - 340f;
            Text(combat.StopCleared ? "Board transport" : "Loot enemy fuel", right, 30, 184, 28, 20,
                game.Theme.Text, FontStyle.Bold);
            int pips = Mathf.Min(10, combat.FuelRequired);
            float filled = pips * combat.Fuel / (float)Mathf.Max(1, combat.FuelRequired);
            Color pipOutline = Color.Lerp(Guide, Dim, .55f);
            pipOutline.a = 1f;
            for (int i = 0; i < pips; i++)
            {
                float x = right + 5f + i * 12f;
                Circle(x, 71, 9f, pipOutline, true);
                if (i < filled) Circle(x, 71, 9f * Mathf.Sqrt(Mathf.Clamp01(filled - i)), game.Theme.Reward);
            }
            Text($"{combat.Fuel}/{combat.FuelRequired}", right + 125, 58, 61, 24, 17,
                game.Theme.Reward, FontStyle.Bold, TextAnchor.MiddleRight);
            DrawThreatProgress(right + 77f, 84f, combat);

            if (game.HasAnnouncement && game.State == BloomGame.Phase.Playing)
            {
                string announcement = game.Announcement switch
                {
                    BloomCue.Boss => "WARDEN INBOUND",
                    BloomCue.MiniMapUnlocked => "MINIMAP UNLOCKED",
                    BloomCue.AreaMapUnlocked => "AREA MAP UNLOCKED",
                    _ => game.AirdropAnnounced ? "LEVEL UP  ·  AIRDROP INBOUND" : "LEVEL UP"
                };
                var color = game.Announcement == BloomCue.Boss ? Alarm : game.Theme.Accent;
                color.a = game.AnnouncementOpacity;
                Text(announcement, width * .5f - 134, 105, 268, 29, 14,
                    color, FontStyle.Bold, TextAnchor.MiddleCenter);
            }

            if (street && game.Gear.HasMiniMap && game.MinimapVisible)
                MiniMap();
            DrawEquipmentHud(ToolbarFrame(width, height), streetPanel);
            DrawToolbar(player.ControllerActive);

            if (game.State != BloomGame.Phase.Playing) return;
            if (game.NearExit && combat.StopCleared)
                Status(player.ControllerActive ? "X   BOARD" : "E   BOARD", game.Theme.Accent);
            else if (game.Gear.NearbyAction is string action)
                Status((game.Gear.NearbyCanInteract ? (player.ControllerActive ? "X   " : "E   ") : "") + action,
                    game.Theme.GetColor(BloomVisualKind.ClosedCase));
            else if (game.NearExit)
                Status($"NEED {combat.FuelRequired - combat.Fuel} MORE FUEL", Dim);
        }

        private void DrawEquipmentHud(Rect toolbar, Color background)
        {
            const float panelWidth = 258f;
            const float padding = 9f;
            var gear = game.Gear;
            BloomItem? melee = gear.EquippedMelee;
            BloomItem? ranged = gear.EquippedRanged;
            bool hasPassives = gear.PassiveCount > 0;
            float weaponsHeight = (melee.HasValue && ranged.HasValue ? 2f : 1f) * WeaponHudRowHeight;
            if (ranged.HasValue) weaponsHeight += 3f;
            float panelHeight = 13f + weaponsHeight + (hasPassives ? 23f : 0f);
            var panel = new Rect(toolbar.x - panelWidth - 12f, toolbar.yMax - panelHeight, panelWidth, panelHeight);
            Texture(Texture2D.whiteTexture, panel, background);
            DrawWeaponHud(new Rect(panel.x + padding, panel.y + 5f, panel.width - 2f * padding, 23f), melee, ranged);
            if (hasPassives)
                InstalledGear(panel.x + padding, panel.y + 7f + weaponsHeight, panelWidth - 2f * padding);
        }

        private void DrawWeaponHud(Rect row, BloomItem? melee, BloomItem? ranged)
        {
            var gear = game.Gear;
            const float labelInset = 25f;
            if (melee is BloomItem item)
            {
                var icon = new Vector2(row.x + 10f, row.center.y);
                if (!DrawItemSprite(item, icon, 20f, 1f)) Circle(icon.x, icon.y, 8.5f, Dim, true);
                string name = BloomGear.Name(item) + (gear.OwnedRank(item) > 1 ? " II" : "");
                ToolbarLabel(name, new Rect(row.x + labelInset, row.y, row.width - labelInset, row.height));
                row.y += WeaponHudRowHeight;
            }
            if (ranged is not BloomItem gun) return;

            var combat = game.Combat;
            float labelX = row.x + labelInset;
            const float ammoWidth = 58f;
            float ammoX = row.xMax - ammoWidth;
            var rangedIcon = new Vector2(row.x + 10f, row.center.y);
            if (!DrawItemSprite(gun, rangedIcon, 20f, 1f)) Circle(rangedIcon.x, rangedIcon.y, 8.5f, Dim, true);
            string rangedName = BloomGear.Name(gun) + (gear.OwnedRank(gun) > 1 ? " II" : "");
            ToolbarLabel(rangedName, new Rect(labelX, row.y, ammoX - labelX - 6f, row.height));
            ToolbarLabel($"{combat.RangedAmmo}/{combat.RangedCapacity}", new Rect(ammoX, row.y, ammoWidth, row.height),
                TextAnchor.MiddleRight);
            if (combat.RangedReloading)
            {
                float reloadWidth = row.xMax - labelX;
                Rule(labelX, row.yMax + 2f, reloadWidth, 2f, Guide);
                Rule(labelX, row.yMax + 2f, reloadWidth * combat.RangedReloadProgress, 2f, game.Theme.Reward);
            }
        }

        private void InstalledGear(float x, float y, float rowWidth)
        {
            int passives = game.Gear.PassiveCount;
            float spacing = Mathf.Min(122f, rowWidth / passives);
            int shown = 0;
            for (int slot = 0; slot < game.Gear.Slots; slot++)
            {
                if (game.Gear.At(slot) is not BloomItem item || BloomGear.IsWeapon(item)) continue;
                var color = game.Gear.ColorFor(item);
                string suffix = game.Gear.RankAt(slot) == 2 ? " II" : "";
                float itemX = x + shown++ * spacing;
                var icon = new Vector2(itemX + 6, y + 10f);
                if (!DrawItemSprite(item, icon, 14f, 1f)) Circle(icon.x, icon.y, 8.5f, color, true);
                Text(BloomGear.Name(item) + suffix, itemX + 16, y, spacing - 16f, 20,
                    12, game.Theme.Text, FontStyle.Bold);
            }
        }

        private void MiniMap() => DrawStreetMap(new Rect(width - 151, height - 148, 107, 91), false);

        private void DrawToolbar(bool controller)
        {
            Rect bar = ToolbarFrame(width, height);
            DrawToolbarVitals(VitalsBounds(bar));
            Texture(toolbarTray, bar, Color.white);
            var gear = game.Gear;
            foreach (var slot in ToolbarItems)
            {
                bool repair = slot.Action == BloomToolbarAction.Repair;
                BloomItem? iconItem = repair ? BloomItem.Repair : gear.PendingPouch;
                int count = repair ? gear.RepairKits : gear.Pouches;
                if (count == 0 || iconItem is not BloomItem item) continue;

                Rect button = ToolbarCellBounds(slot.Cell, bar);
                bool enabled = repair ? gear.CanUseRepair : ToolbarAvailable(slot.Action);
                if (enabled && button.Contains(Event.current.mousePosition))
                    Rule(button.x + ToolbarPixelScale, button.y + ToolbarPixelScale,
                        button.width - 2f * ToolbarPixelScale, button.height - 2f * ToolbarPixelScale,
                        new Color32(255, 229, 185, 42));

                string key = controller ? slot.ControllerKey : slot.Key;
                const float labelInset = 4f;
                const float labelHeight = 19f;
                var labels = new Rect(button.x + labelInset, button.y + labelInset,
                    button.width - 2f * labelInset, labelHeight);
                Rule(labels.x, labels.y, labels.width, labels.height, ToolbarColor(0x211A17, 196));
                bool showCount = repair || count > 1;
                float countWidth = showCount ? 24f : 0f;
                ToolbarLabel(key, new Rect(labels.x + 3f, labels.y, labels.width - countWidth - 6f, labels.height));
                if (showCount)
                    ToolbarLabel($"×{count}", new Rect(labels.xMax - countWidth - 3f, labels.y, countWidth, labels.height),
                        TextAnchor.MiddleRight);

                var icon = new Vector2(button.center.x, (labels.yMax + button.yMax - labelInset) * .5f);
                InventoryGlyph(item, icon, game.Theme.Text, enabled ? 1f : .62f, 29f);
            }
        }

        private void ToolbarLabel(string value, Rect rect, TextAnchor alignment = TextAnchor.MiddleLeft) =>
            Text(value, rect.x, rect.y, rect.width, rect.height, ToolbarLabelSize, game.Theme.Text, FontStyle.Bold, alignment);

        private static Texture2D MakeToolbarTray(float fillOpacity)
        {
            var pixels = new Color32[ToolbarFramePixelsWide * ToolbarFramePixelsHigh];
            PaintToolbarBand(pixels, 0, 5, ToolbarColor(0x542B0B, 196));
            PaintToolbarBand(pixels, 1, 4, ToolbarColor(0x964D0D, 176));
            PaintToolbarBand(pixels, 2, 3, ToolbarColor(0xB66B1C, 170));
            PaintToolbarBand(pixels, 3, 2, ToolbarColor(0xD78C2F, 186));
            PaintToolbarBand(pixels, 4, 2, ToolbarColor(0xB86E1B, 160));
            PaintToolbarBand(pixels, 5, 1, ToolbarColor(0x9F5A12, 150));
            PaintToolbarBand(pixels, 6, 1, ToolbarColor(0xAF7E4A, 116));
            PaintToolbarBand(pixels, 7, 1, ToolbarColor(0xCEA16C, (byte)Mathf.RoundToInt(fillOpacity * 255f)));

            Color32 light = ToolbarColor(0xF6C996, 156);
            Color32 shade = ToolbarColor(0xAB7C46, 144);
            for (int cell = 0; cell < ToolbarCellCount; cell++)
            {
                int left = ToolbarCellPixelX(cell);
                int top = ToolbarPaddingPixels;
                int right = left + ToolbarCellPixels - 1;
                int bottom = top + ToolbarCellPixels - 1;
                for (int offset = 1; offset < ToolbarCellPixels - 1; offset++)
                {
                    SetToolbarPixel(pixels, left + offset, top, shade);
                    SetToolbarPixel(pixels, right, top + offset, shade);
                    SetToolbarPixel(pixels, left + offset, bottom, light);
                    SetToolbarPixel(pixels, left, top + offset, light);
                }
                SetToolbarPixel(pixels, left, bottom, light);
            }

            var texture = new Texture2D(ToolbarFramePixelsWide, ToolbarFramePixelsHigh, TextureFormat.RGBA32, false)
            {
                name = "Bloom Wooden Toolbar",
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp,
                hideFlags = HideFlags.HideAndDontSave
            };
            texture.SetPixels32(pixels);
            texture.Apply(false, true);
            return texture;
        }

        private static void PaintToolbarBand(Color32[] pixels, int inset, int corner, Color32 color)
        {
            for (int y = inset; y < ToolbarFramePixelsHigh - inset; y++)
            {
                int distance = Mathf.Min(y - inset, ToolbarFramePixelsHigh - 1 - inset - y);
                int left = inset + Mathf.Max(0, corner - distance);
                for (int x = left; x < ToolbarFramePixelsWide - left; x++)
                    SetToolbarPixel(pixels, x, y, color);
            }
        }

        private static void SetToolbarPixel(Color32[] pixels, int x, int y, Color32 color) =>
            pixels[(ToolbarFramePixelsHigh - 1 - y) * ToolbarFramePixelsWide + x] = color;

        private static Color32 ToolbarColor(int hex, byte alpha = 255) =>
            new Color32((byte)(hex >> 16), (byte)(hex >> 8), (byte)hex, alpha);

        private void DrawToolbarVitals(Rect panel)
        {
            Color background = Color.Lerp(game.Theme.Background, ToolbarColor(0x211A17), .55f);
            background.a = .85f;
            Texture(Texture2D.whiteTexture, panel, background);
            Rule(panel.x, panel.y, panel.width, 2f, ToolbarColor(0xB58757, 145));

            const float padding = 11f;
            const float gap = 18f;
            float barWidth = (panel.width - 2f * padding - 2f * gap) / 3f;
            float labelY = panel.y + 4f;
            const float labelHeight = 19f;
            float healthX = panel.x + padding;
            float staminaX = healthX + barWidth + gap;
            float xpX = staminaX + barWidth + gap;
            const float meterHeight = 14f;
            float meterY = panel.y + 26f;
            Color divider = ToolbarColor(0xB58757, 85);
            Rule(staminaX - gap * .5f, panel.y + 7f, 1f, panel.height - 14f, divider);
            Rule(xpX - gap * .5f, panel.y + 7f, 1f, panel.height - 14f, divider);

            var player = game.Player;
            ToolbarLabel("HP", new Rect(healthX, labelY, barWidth, labelHeight));
            DrawHealthHearts(healthX, meterY + meterHeight * .5f, player.Health, player.MaxHealth);
            ToolbarLabel("STAMINA", new Rect(staminaX, labelY, barWidth, labelHeight));
            DrawMeter(new Rect(staminaX, meterY, barWidth, meterHeight), player.StaminaFraction,
                game.Theme.StaminaFill, game.Theme.Muted, player.MaxStamina);

            var combat = game.Combat;
            float fraction = Mathf.Clamp01(combat.Experience / (float)Mathf.Max(combat.ExperienceToNext, 1));
            const float xpLabelWidth = 36f;
            ToolbarLabel("XP", new Rect(xpX, labelY, xpLabelWidth, labelHeight));
            ToolbarLabel($"LV {combat.Level}", new Rect(xpX + xpLabelWidth, labelY, barWidth - xpLabelWidth, labelHeight),
                TextAnchor.MiddleRight);
            DrawMeter(new Rect(xpX, meterY, barWidth, meterHeight), fraction, game.Theme.ExperienceFill, ExperienceColor);
        }

        private void DrawHealthHearts(float x, float centerY, int health, int capacity)
        {
            const float pixelScale = 1.7f;
            float heartWidth = filledHeart.width * pixelScale;
            float heartHeight = filledHeart.height * pixelScale;
            float y = centerY - heartHeight * .5f;
            const float gap = 4f;
            for (int i = 0; i < capacity; i++)
                Texture(i < health ? filledHeart : emptyHeart,
                    new Rect(x + i * (heartWidth + gap), y, heartWidth, heartHeight), Color.white);
        }

        private static Texture2D MakeHealthHeart(bool filled, Color tint)
        {
            string[] rows =
            {
                ".###...###.",
                "#FHL#.#LLL#",
                "#FHF###FFF#",
                "#FFFFFFFFF#",
                "#FFFFFFDDF#",
                ".#FFFDDDF#.",
                "..#FFDDD#..",
                "...#FDD#...",
                "....#D#....",
                ".....#....."
            };
            int width = rows[0].Length;
            int height = rows.Length;
            Color32 edge = Color.Lerp(tint, Color.black, filled ? .58f : .27f);
            Color face = Color.Lerp(tint, Color.black, filled ? .16f : .78f);
            Color32 shade = filled ? Color.Lerp(face, Color.black, .3f) : face;
            Color32 shine = filled ? Color.Lerp(tint, Color.white, .55f) : face;
            Color32 rim = filled ? tint : face;
            Color32 fill = face;
            var pixels = new Color32[width * height];
            for (int y = 0; y < height; y++)
            for (int x = 0; x < width; x++)
                pixels[(height - 1 - y) * width + x] = rows[y][x] switch
                {
                    '#' => edge,
                    'F' => fill,
                    'D' => shade,
                    'H' => shine,
                    'L' => rim,
                    _ => default
                };

            var texture = new Texture2D(width, height, TextureFormat.RGBA32, false)
            {
                name = filled ? "Bloom Filled Health Heart" : "Bloom Empty Health Heart",
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp,
                hideFlags = HideFlags.HideAndDontSave
            };
            texture.SetPixels32(pixels);
            texture.Apply(false, true);
            return texture;
        }

        private void DrawMeter(Rect rect, float fraction, Sprite fill, Color fallback, int segments = 1)
        {
            fraction = Mathf.Clamp01(fraction);
            const float nativeBorder = 2f;
            Sprite frame = game.Theme.MeterFrame;
            bool useArt = frame != null && fill != null &&
                frame.rect.width > 2f * nativeBorder && frame.rect.height > 2f * nativeBorder;
            float inset = rect.height * nativeBorder / (useArt ? frame.rect.height : 9f);
            var inside = new Rect(rect.x + inset, rect.y + inset, rect.width - 2f * inset, rect.height - 2f * inset);
            if (useArt)
            {
                DrawMeterFrame(rect, frame, inset, nativeBorder);
                DrawMeterSprite(inside, fill, fraction);
            }
            else
            {
                Rule(rect.x, rect.y, rect.width, rect.height, Color.Lerp(game.Theme.Background, fallback, .25f));
                Rule(inside.x, inside.y, inside.width * fraction, inside.height, fallback);
            }

            Color seam = Color.Lerp(game.Theme.Background, Color.black, .62f);
            for (int i = 1; i < segments; i++)
            {
                float x = inside.x + inside.width * i / segments;
                Rule(x - .75f, inside.y, 1.5f, inside.height, seam);
            }
        }

        private static void DrawMeterFrame(Rect rect, Sprite frame, float inset, float nativeBorder)
        {
            Rect source = frame.rect;
            Texture2D texture = frame.texture;
            DrawMeterSlice(new Rect(rect.x, rect.y, inset, rect.height),
                texture, new Rect(source.x, source.y, nativeBorder, source.height));
            DrawMeterSlice(new Rect(rect.x + inset, rect.y, rect.width - 2f * inset, rect.height),
                texture, new Rect(source.x + nativeBorder, source.y, source.width - 2f * nativeBorder, source.height));
            DrawMeterSlice(new Rect(rect.xMax - inset, rect.y, inset, rect.height),
                texture, new Rect(source.xMax - nativeBorder, source.y, nativeBorder, source.height));
        }

        private static void DrawMeterSprite(Rect rect, Sprite sprite, float fraction)
        {
            if (fraction <= 0f) return;
            Rect source = sprite.rect;
            source.width *= fraction;
            rect.width *= fraction;
            DrawMeterSlice(rect, sprite.texture, source);
        }

        private static void DrawMeterSlice(Rect rect, Texture2D texture, Rect source)
        {
            var uv = new Rect(source.x / texture.width, source.y / texture.height,
                source.width / texture.width, source.height / texture.height);
            GUI.DrawTextureWithTexCoords(rect, texture, uv);
        }

        private void DrawThreatProgress(float left, float y, BloomCombat combat)
        {
            const float gaugeWidth = 109f;
            float pulse = Mathf.Clamp01(combat.ThreatPulse * 1.5f);
            Color tint = Color.Lerp(Color.Lerp(Dim, Alarm, combat.ThreatSeverity), Alarm, pulse);
            Color fill = Color.Lerp(tint, game.Theme.Text, pulse * .55f);
            Rule(left, y + 25f, gaugeWidth, 4f, Color.Lerp(game.Theme.Background, Guide, .42f));
            if (combat.ThreatProgress > 0f)
                Rule(left, y + 25f, gaugeWidth * combat.ThreatProgress, 4f, fill);
            const float labelInset = 77f;
            Text("THREAT " + combat.Threat, left - labelInset, y, gaugeWidth + labelInset, 22f, 15, fill,
                FontStyle.Bold, TextAnchor.MiddleRight);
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
                    int count = game.StashCount;
                    for (int row = 0; row < count; row++)
                    {
                        if (!StashRow(stash, row, count).Contains(position)) continue;
                        int index = game.StashIndexAt(row);
                        game.InspectInventory(index);
                        item = BloomGame.InventoryItemAt(index);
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
            bool placingPatch = game.HeldInventoryItem is BloomItem heldPatch && BloomGear.IsPouch(heldPatch);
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
            bool isPatch = BloomGear.IsPouch(item);
            if (isPatch) fill.a = .72f;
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

            if (isPatch || head is not Rect label || DrawBackpackSprite(grid, cell, item, origin, rotation))
                return;
            bool showName = cell >= 58f;
            InventoryGlyph(item, label.center + (showName ? Vector2.down * 10f : Vector2.zero), accent);
            if (showName)
                Text(BloomGear.Name(item), label.x + 3, label.center.y + 8, label.width - 6, 22,
                    14, game.Theme.Text, FontStyle.Bold, TextAnchor.MiddleCenter);
        }

        private bool DrawBackpackSprite(Rect grid, float cell, BloomItem item, Vector2Int origin, int rotation)
        {
            if (!TryGetItemSprite(item, out Texture2D texture, out Rect source)) return false;

            var footprint = game.Gear.Footprint(item, 0);
            Vector2Int footprintSize = Vector2Int.one;
            foreach (Vector2Int offset in footprint)
                footprintSize = Vector2Int.Max(footprintSize, offset + Vector2Int.one);

            bool alignToLongSide = footprintSize.x != footprintSize.y && source.width != source.height &&
                (footprintSize.x > footprintSize.y) != (source.width > source.height);
            Vector2 artSize = alignToLongSide ? new Vector2(source.height, source.width) : source.size;
            const float padding = .12f;
            RectInt artRegion = FitBackpackSprite(footprint, footprintSize, artSize, padding);
            Vector2 pivot = artRegion.center;
            Vector2 rotatedPivot = (rotation & 3) switch
            {
                1 => new Vector2(footprintSize.y - pivot.y, pivot.x),
                2 => (Vector2)footprintSize - pivot,
                3 => new Vector2(pivot.y, footprintSize.x - pivot.x),
                _ => pivot
            };
            float scale = cell * Mathf.Min((artRegion.width - 2 * padding) / artSize.x,
                (artRegion.height - 2 * padding) / artSize.y);

            DrawItemSprite(texture, source, grid.position + (origin + rotatedPivot) * cell, scale, 1f,
                (rotation + (alignToLongSide ? 1 : 0)) & 3, grid);
            return true;
        }

        private static RectInt FitBackpackSprite(IReadOnlyList<Vector2Int> footprint, Vector2Int size,
            Vector2 artSize, float padding)
        {
            if (footprint.Count == size.x * size.y) return new RectInt(Vector2Int.zero, size);

            // Resize within occupied cells so a complete icon fits even in a concave module.
            RectInt region = default;
            float bestScale = 0f;
            foreach (Vector2Int corner in footprint)
            {
                int width = size.x - corner.x;
                for (int y = corner.y; y < size.y && width > 0; y++)
                {
                    int occupied = 0;
                    while (occupied < width && HasCell(footprint, new Vector2Int(corner.x + occupied, y))) occupied++;
                    width = occupied;
                    if (width == 0) break;

                    int height = y - corner.y + 1;
                    float scale = Mathf.Min((width - 2 * padding) / artSize.x, (height - 2 * padding) / artSize.y);
                    if (scale <= bestScale) continue;
                    region = new RectInt(corner.x, corner.y, width, height);
                    bestScale = scale;
                }
            }
            return region;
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

        private static Rect StashRow(Rect stash, int index, int count)
        {
            float step = Mathf.Min(41f, (stash.height - 16f) / count);
            return new Rect(stash.x + 9f, stash.y + 8f + index * step, stash.width - 18f, step - 3f);
        }

        private void DrawStash(Rect stash)
        {
            var gear = game.Gear;
            bool holding = game.HeldInventoryItem.HasValue;
            bool target = holding && stash.Contains(Event.current.mousePosition);
            Text(holding ? "Stash / drop here" : "Stash", stash.x, stash.y - 33, stash.width, 24,
                15, target ? game.Theme.Accent : Dim, FontStyle.Bold);
            ButtonSurface(stash, game.Theme.Accent, target, false);

            int count = game.StashCount;
            if (count == 0 && !holding)
                Text("Stash empty", stash.x + 12f, stash.y + 8f, stash.width - 24f, 36f, 15, Dim);

            for (int i = 0; i < count; i++)
            {
                int index = game.StashIndexAt(i);
                BloomItem item = BloomGame.InventoryItemAt(index);
                Rect row = StashRow(stash, i, count);
                string status = BloomGear.IsPouch(item)
                    ? $"+{gear.Footprint(item, 0).Count} slots" : RankLabel(gear.OwnedRank(item));
                if (game.HeldInventoryItem == item) status += "  •  Held";
                Color color = gear.ColorFor(item);
                bool selected = !game.InventoryOnGrid && game.InventorySelection == index;
                ButtonSurface(row, color, selected, row.Contains(Event.current.mousePosition));
                InventoryGlyph(item, new Vector2(row.x + 23, row.center.y), color, 1f, 23f);
                Text(BloomGear.Name(item), row.x + 47, row.y, row.width - 188, row.height,
                    16, color, FontStyle.Bold);
                Text(status, row.xMax - 136, row.y, 126, row.height, 13, color,
                    FontStyle.Normal, TextAnchor.MiddleRight);
            }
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
            BloomItem? focused = game.InventoryOnGrid ? PackedItemAt(game.InventoryCell) : game.InventoryFocusedItem;
            BloomItem? held = game.HeldInventoryItem;
            if ((held ?? focused) is not BloomItem item)
            {
                if (game.InventoryOnGrid && game.Gear.IsBackpackCell(game.InventoryCell))
                    Text("Empty slot", x, y + 5, contentWidth, 58, 17, Dim);
                return;
            }

            const float actionWidth = 248f;
            float infoWidth = contentWidth - actionWidth - 20f;
            float actionX = x + contentWidth - actionWidth;
            var gear = game.Gear;
            bool isPatch = BloomGear.IsPouch(item);
            Color accent = gear.ColorFor(item);
            Text(BloomGear.Name(item), x, y, infoWidth, 26, 22, accent, FontStyle.Bold);
            string detail = InventoryDescription(item, held.HasValue);
            Text(detail, x, y + 31f, infoWidth, 27, 16, Dim);

            string action = null;
            string unavailable = null;
            if (held.HasValue)
            {
                if (!game.InventoryOnGrid) action = "Stash";
                else if (game.InventoryPlacementValid)
                {
                    if (isPatch) action = "Attach";
                    else action = gear.WillSwapWeapon(item, game.InventoryCell, game.InventoryRotation) ? "Swap" : "Place";
                }
                else unavailable = isPatch ? "Needs a free edge" : "Does not fit";
            }
            else if (item == BloomItem.Repair)
            {
                if (gear.CanUseRepair) action = "Use repair";
                else if (gear.RepairKits > 0) unavailable = "Suit full";
            }
            else if (item == BloomItem.AreaMap && gear.HasAreaMap)
                action = "Open map";
            else if (item == BloomItem.MiniMap && gear.HasMiniMap && game.Arena.IsStreetMap)
                action = game.MinimapVisible ? "Hide minimap" : "Show minimap";
            else if (isPatch && gear.IsStashed(item))
            {
                if (gear.TryFindPouchPlacement(item, out _, out _)) action = "Lift patch";
                else unavailable = "No free edge";
            }
            else if (BloomGear.IsPackableItem(item) && gear.OwnedRank(item) > 0)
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
            if (BloomGear.IsPouch(item))
                return $"Adds {gear.Footprint(item, 0).Count} slots along a backpack edge";
            if (item == BloomItem.Repair)
                return $"Restores up to {game.Player.RepairHealing} HP";
            if (BloomGear.IsRangedWeapon(item))
            {
                int weaponRank = gear.OwnedRank(item);
                int hands = gear.HandCost(item);
                string grip = hands == 1 ? "1 hand" : $"{hands} hands";
                string use = item == BloomItem.Carbine ? "Full-auto" : gear.EquippedRanged == item ? "Auto-fire" : "Pack to equip";
                string info = item == BloomItem.Shotgun
                    ? $"{game.Combat.ShotgunCapacity} shells"
                    : $"{gear.Footprint(item, 0).Count} slots";
                string upgrade = weaponRank == 2 ? "  •  +1 damage on hit" : "";
                return $"{grip}  •  {use}  •  {info}{upgrade}";
            }
            if (item is BloomItem.Crowbar or BloomItem.FireAxe)
            {
                string grip = gear.HandCost(item) == 1 ? "1 hand" : "2 hands";
                int slots = gear.Footprint(item, 0).Count;
                return $"{grip}  •  {slots} slots  •  {BloomGear.Description(item)}";
            }
            if (!BloomGear.IsPackableItem(item)) return BloomGear.Description(item);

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

        private static string RankLabel(int rank) => rank > 1 ? "Rank II" : "Rank I";

        private bool DrawItemSprite(BloomItem item, Vector2 center, float size, float opacity)
        {
            if (!TryGetItemSprite(item, out Texture2D texture, out Rect source)) return false;
            DrawItemSprite(texture, source, center, size / Mathf.Max(source.width, source.height), opacity);
            return true;
        }

        private bool TryGetItemSprite(BloomItem item, out Texture2D texture, out Rect source)
        {
            texture = null;
            source = default;
            Sprite sprite = BloomItemArt.SpriteFor(item, game.Theme);
            if (sprite == null) return false;
            if (sprite.packed && (sprite.packingMode != SpritePackingMode.Rectangle ||
                sprite.packingRotation != SpritePackingRotation.None)) return false;

            texture = sprite.texture;
            source = BloomItemArt.ContentRect(sprite);
            return true;
        }

        private static void DrawItemSprite(Texture2D texture, Rect source, Vector2 center, float scale, float opacity,
            int rotation = 0, Rect? clip = null)
        {
            Vector2 dimensions = source.size * scale;
            var target = new Rect(center - dimensions * .5f, dimensions);
            if (clip is Rect bounds && !ClipItemSprite(ref target, ref source, center, rotation, bounds)) return;
            var uv = new Rect(source.x / texture.width, source.y / texture.height,
                source.width / texture.width, source.height / texture.height);
            var matrix = GUI.matrix;
            if (rotation != 0)
            {
                var heading = Quaternion.Euler(0f, 0f, rotation * 90f);
                GUI.matrix = matrix * Matrix4x4.TRS(center, heading, Vector3.one) * Matrix4x4.Translate(-center);
            }
            Color color = GUI.color;
            GUI.color = new Color(1f, 1f, 1f, opacity);
            GUI.DrawTextureWithTexCoords(target, texture, uv);
            GUI.color = color;
            if (rotation != 0) GUI.matrix = matrix;
        }

        private static bool ClipItemSprite(ref Rect target, ref Rect source, Vector2 center, int rotation, Rect board)
        {
            // Bring the board into the sprite's local orientation before cropping. The UV origin is at the bottom.
            Vector2 first = Unrotate(board.min - center, rotation) + center;
            Vector2 last = Unrotate(board.max - center, rotation) + center;
            Vector2 min = Vector2.Max(target.min, Vector2.Min(first, last));
            Vector2 max = Vector2.Min(target.max, Vector2.Max(first, last));
            if (min.x >= max.x || min.y >= max.y) return false;

            Vector2 offset = new Vector2(min.x - target.xMin, target.yMax - max.y);
            Vector2 pixelsPerUnit = new Vector2(source.width / target.width, source.height / target.height);
            source = new Rect(source.position + Vector2.Scale(offset, pixelsPerUnit),
                Vector2.Scale(max - min, pixelsPerUnit));
            target = new Rect(min, max - min);
            return true;
        }

        private static Vector2 Unrotate(Vector2 offset, int rotation) => rotation switch
        {
            1 => new Vector2(offset.y, -offset.x),
            2 => -offset,
            3 => new Vector2(-offset.y, offset.x),
            _ => offset
        };

        private void InventoryGlyph(BloomItem item, Vector2 center, Color color, float opacity = 1f, float size = 31f)
        {
            if (DrawItemSprite(item, center, size, opacity)) return;
            if (BloomGear.IsPouch(item))
            {
                var cells = game.Gear.Footprint(item, 0);
                Vector2Int bounds = Vector2Int.one;
                foreach (Vector2Int cell in cells) bounds = Vector2Int.Max(cell + Vector2Int.one, bounds);
                float step = size / Mathf.Max(bounds.x, bounds.y);
                Vector2 corner = center - (Vector2)bounds * (.5f * step);
                color.a *= opacity;
                foreach (Vector2Int cell in cells)
                    Rule(corner.x + cell.x * step, corner.y + cell.y * step, step - 1f, step - 1f, color);
                return;
            }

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
                case BloomItem.Pistol:
                    Rule(x - 8, y - 7, 17, 5, color);
                    Rule(x - 7, y - 3, 7, 11, color);
                    break;
                case BloomItem.Carbine:
                case BloomItem.Shotgun:
                    Rule(x - 13, y - 5, 26, 4, color);
                    Rule(x - 13, y - 1, 13, 4, color);
                    Rule(x - 13, y + 3, 6, 4, color);
                    break;
                case BloomItem.Hammer:
                    Rule(x - 12, y - 2, 20, 4, color);
                    Rule(x + 5, y - 10, 7, 20, color);
                    break;
                case BloomItem.Crowbar:
                    Stroke(new Vector2(x - 11, y + 7), new Vector2(x + 8, y - 7), 3, color);
                    Stroke(new Vector2(x + 8, y - 7), new Vector2(x + 12, y - 3), 3, color);
                    Stroke(new Vector2(x + 12, y - 3), new Vector2(x + 8, y + 1), 3, color);
                    break;
                case BloomItem.FireAxe:
                    Stroke(new Vector2(x - 12, y + 9), new Vector2(x + 8, y - 7), 4, color);
                    Rule(x + 4, y - 11, 9, 12, color);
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

            Text("Crosswind", x, y, panelWidth, 48, 35, game.Theme.Text, FontStyle.Bold);
            int area = arena.AreaAt(game.Player.Position.x);
            if (arena.AreaCount > 1)
                Text(arena.AreaName(area), x + panelWidth - 220, y + 11, 220, 27, 16, Dim,
                    FontStyle.Bold, TextAnchor.MiddleRight);
            Rule(x, y + 48, panelWidth, 1, Guide);
            if (arena.IsStreetMap) DrawStreetMap(map, true);

            float legend = map.yMax + 34f;
            MapKey("You", x + 8, legend, game.Theme.Accent);
            MapKey("Fuel drop", x + 73, legend, game.Theme.Reward);
            MapKey("Case", x + 187, legend, game.Theme.GetColor(BloomVisualKind.ClosedCase), true);
            MapKey("Transport", x + 266, legend, game.Combat.StopCleared ? game.Theme.Accent : game.Theme.Text, true);

            string close = game.Player.ControllerActive ? "LB / B" : "3 / Esc";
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
            Texture2D mapArt = arena.Street.NavigationTexture != null ? arena.Street.NavigationTexture : arena.Street.MapTexture;
            if (mapArt != null)
                Texture(mapArt, map, Color.white);
            DrawMapMarkers(map, detailed);
        }

        private void DrawMapMarkers(Rect map, bool detailed)
        {
            var arena = game.Arena;
            Vector2 exit = MapPoint(arena.Exit, map);
            DrawMapDot(exit, detailed ? 14 : 8, game.Combat.StopCleared ? game.Theme.Accent : game.Theme.Text, hollow: true);
            if (!game.Combat.StopCleared)
                for (int i = 0; i < game.Fuel.Count; i++)
                    if (game.Fuel.PositionAt(i, discoveredOnly: true) is Vector2 position)
                        DrawMapDot(MapPoint(position, map), detailed ? 9 : 5, game.Theme.Reward);
            for (int i = 0; i < game.Gear.Count; i++)
                if (game.Gear.PositionAt(i, discoveredOnly: true) is Vector2 position)
                    DrawMapDot(MapPoint(position, map), detailed ? 11 : 6, game.Gear.MarkerAt(i), hollow: true);
            foreach (Vector2 position in game.Gear.AirdropMarkers)
            {
                Vector2 point = MapPoint(position, map);
                float half = detailed ? 6f : 3.5f;
                Rule(point.x - half - 1.5f, point.y - half - 1.5f, half * 2f + 3f, half * 2f + 3f, game.Theme.Background);
                Rule(point.x - half, point.y - half, half * 2f, half * 2f, game.Theme.Text);
                Rule(point.x - half + 1f, point.y - half + 1f, half * 2f - 2f, half * 2f - 2f, game.Theme.Background);
            }
            DrawMapDot(MapPoint(game.Player.Position, map), detailed ? 11 : 7, game.Theme.Accent);
        }

        private void DrawMapDot(Vector2 center, float diameter, Color color, bool hollow = false)
        {
            Circle(center.x, center.y, diameter + 3f, game.Theme.Background);
            Circle(center.x, center.y, diameter, color, hollow);
        }

        private Vector2 MapPoint(Vector2 world, Rect map)
        {
            var arena = game.Arena;
            return new Vector2(map.xMin + map.width * Mathf.InverseLerp(arena.Left, arena.Right, world.x),
                map.yMax - map.height * Mathf.InverseLerp(arena.Floor, arena.Ceiling, world.y));
        }

        private void Status(string value, Color color)
        {
            float x = width * .5f - 175;
            float y = game.State == BloomGame.Phase.Playing
                ? VitalsBounds(ToolbarFrame(width, height)).yMin - 35f
                : height - 145f;
            Rule(x + 84, y + 28, 182, 1, color);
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
                Text(Clock(game.Elapsed) + "    •    " + game.Combat.Kills + " kills    •    Seed " + game.RunSeed,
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
            bool red = buttonArt.UsesRedArt;
            Color color = red || hover ? game.Theme.Text : primary ? game.Theme.Accent : Dim;
            if (!buttonArt.Draw(bounds, primary, hover))
                ButtonSurface(bounds, game.Theme.Accent, primary, hover);
            float textY = red && hover && Input.GetMouseButton(0) ? y + 2f : y;
            if (primary)
            {
                Stroke(new Vector2(x + 15, textY + 14), new Vector2(x + 22, textY + 21), 2, color);
                Stroke(new Vector2(x + 22, textY + 21), new Vector2(x + 15, textY + 28), 2, color);
            }
            float inset = primary ? 35f : 13f;
            float bindingWidth = string.IsNullOrEmpty(binding) ? 0f : Mathf.Min(105f, w * .36f);
            Text(label, x + inset, textY + 2, w - inset - 12 - bindingWidth, 38,
                primary ? 23 : 16, color, FontStyle.Bold);
            if (bindingWidth > 0f)
                Text(binding, x + w - bindingWidth - 10, textY + 4, bindingWidth, 34, 15, color, FontStyle.Normal, TextAnchor.MiddleRight);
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
            Object.Destroy(toolbarTray);
            Object.Destroy(filledHeart);
            Object.Destroy(emptyHeart);
        }
    }
}
