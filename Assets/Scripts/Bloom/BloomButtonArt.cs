using UnityEngine;

namespace Bloom
{
    internal sealed class BloomButtonArt
    {
        internal const string ResourcePath = "BloomLocalUI/LongButtons2";
        internal const int SheetWidth = 64;
        internal const int SheetHeight = 48;

        private readonly Texture2D sheet = Resources.Load<Texture2D>(ResourcePath);

        internal bool Draw(Rect bounds, bool primary, bool hovered)
        {
            if (sheet == null || sheet.width != SheetWidth || sheet.height != SheetHeight)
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
            GUI.DrawTextureWithTexCoords(new Rect(bounds.x, bounds.y, cap, bounds.height), sheet,
                new Rect(sourceX / SheetWidth, sourceY, 3f / SheetWidth, 10f / SheetHeight));
            GUI.DrawTextureWithTexCoords(new Rect(bounds.x + cap, bounds.y, body, bounds.height), sheet,
                new Rect((sourceX + 3f) / SheetWidth, sourceY, 8f / SheetWidth, 10f / SheetHeight));
            GUI.DrawTextureWithTexCoords(new Rect(bounds.xMax - cap, bounds.y, cap, bounds.height), sheet,
                new Rect((sourceX + 11f) / SheetWidth, sourceY, 3f / SheetWidth, 10f / SheetHeight));
            GUI.color = previous;
            return true;
        }
    }
}
