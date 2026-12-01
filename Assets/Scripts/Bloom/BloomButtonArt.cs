using UnityEngine;

namespace Bloom
{
    internal sealed class BloomButtonArt
    {
        internal const string ResourcePath = "BloomLocalUI/LongButtons2";
        internal const int SheetWidth = 64;
        internal const int SheetHeight = 48;
        private const int RedSheetSize = 192;
        private const int TileSize = 16;
        private const int RedTileY = RedSheetSize - 4 * TileSize;
        private const int PauseTileX = 5 * TileSize;

        private readonly Texture2D localSheet = Resources.Load<Texture2D>(ResourcePath);
        private readonly BloomTheme theme;

        internal BloomButtonArt(BloomTheme theme) => this.theme = theme;

        internal bool UsesRedArt => theme.MenuButtonSheet != null &&
            theme.MenuButtonSheet.width == RedSheetSize && theme.MenuButtonSheet.height == RedSheetSize;

        internal bool Draw(Rect bounds, bool primary, bool hovered)
        {
            if (UsesRedArt)
            {
                if (Event.current.type == EventType.Repaint) DrawRedButton(bounds, primary, hovered);
                return true;
            }
            return DrawLocalButton(bounds, primary, hovered);
        }

        internal bool DrawPause(Rect bounds, bool hovered)
        {
            if (!UsesRedArt) return false;
            if (Event.current.type != EventType.Repaint) return true;

            Color previous = GUI.color;
            GUI.color = RedTint(primary: false, hovered);
            DrawRedSlice(bounds, PauseTileX, TileSize);
            GUI.color = previous;
            return true;
        }

        private void DrawRedButton(Rect bounds, bool primary, bool hovered)
        {
            const int capPixels = 7;
            float cap = Mathf.Min(bounds.width / 3f, bounds.height * capPixels / TileSize);
            Color previous = GUI.color;
            GUI.color = RedTint(primary, hovered);
            DrawRedSlice(new Rect(bounds.x, bounds.y, cap, bounds.height), 0, capPixels);
            DrawRedSlice(new Rect(bounds.x + cap, bounds.y, bounds.width - 2f * cap, bounds.height), capPixels,
                TileSize - 2 * capPixels);
            DrawRedSlice(new Rect(bounds.xMax - cap, bounds.y, cap, bounds.height), TileSize - capPixels, capPixels);
            GUI.color = previous;
        }

        private void DrawRedSlice(Rect bounds, int sourceX, int sourceWidth) =>
            GUI.DrawTextureWithTexCoords(bounds, theme.MenuButtonSheet,
                new Rect(sourceX / (float)RedSheetSize, RedTileY / (float)RedSheetSize,
                    sourceWidth / (float)RedSheetSize, TileSize / (float)RedSheetSize));

        private static Color RedTint(bool primary, bool hovered)
        {
            if (hovered) return Input.GetMouseButton(0) ? new Color(.59f, .48f, .49f, 1f)
                : new Color(.90f, .71f, .73f, 1f);
            return primary ? new Color(.79f, .61f, .64f, 1f) : new Color(.69f, .54f, .56f, 1f);
        }

        private bool DrawLocalButton(Rect bounds, bool primary, bool hovered)
        {
            if (localSheet == null || localSheet.width != SheetWidth || localSheet.height != SheetHeight)
                return false;
            if (Event.current.type != EventType.Repaint)
                return true;

            int column = hovered ? 2 : 0;
            if (hovered && Input.GetMouseButton(0)) column++;
            int row = primary ? 0 : 1;
            float sourceX = column * 16 + 1;
            float sourceY = 1f - (row * 16 + 13f) / SheetHeight;
            float cap = Mathf.Min(bounds.width / 3f, bounds.height * .30f);
            float body = bounds.width - 2f * cap;

            Color previous = GUI.color;
            GUI.color = new Color(.76f, .79f, .81f, 1f);
            GUI.DrawTextureWithTexCoords(new Rect(bounds.x, bounds.y, cap, bounds.height), localSheet,
                new Rect(sourceX / SheetWidth, sourceY, 3f / SheetWidth, 10f / SheetHeight));
            GUI.DrawTextureWithTexCoords(new Rect(bounds.x + cap, bounds.y, body, bounds.height), localSheet,
                new Rect((sourceX + 3f) / SheetWidth, sourceY, 8f / SheetWidth, 10f / SheetHeight));
            GUI.DrawTextureWithTexCoords(new Rect(bounds.xMax - cap, bounds.y, cap, bounds.height), localSheet,
                new Rect((sourceX + 11f) / SheetWidth, sourceY, 3f / SheetWidth, 10f / SheetHeight));
            GUI.color = previous;
            return true;
        }
    }
}
