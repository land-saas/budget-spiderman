using UnityEngine;

namespace Bloom
{
    internal enum BloomBackpackPalette
    {
        Copper, Slate, Charcoal, Umber, Silver, Red, Blue, Violet, Pink, Green
    }

    internal sealed class BloomBackpackArt
    {
        private const int CellPixels = 20;
        private const int FramePixels = 4;
        internal const float FrameWidth = (float)FramePixels / CellPixels;

        private Texture2D board;
        private BloomBackpackPalette boardPalette;

        internal Texture2D Board(int columns, int rows, BloomBackpackPalette palette)
        {
            int width = columns * CellPixels + 2 * FramePixels;
            int height = rows * CellPixels + 2 * FramePixels;
            if (board != null && board.width == width && board.height == height && boardPalette == palette)
                return board;

            Dispose();
            boardPalette = palette;
            board = new Texture2D(width, height, TextureFormat.RGBA32, false)
            {
                name = "Bloom Backpack Grid",
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp,
                hideFlags = HideFlags.HideAndDontSave
            };

            var (face, highlight) = Colors(palette);
            Color32 outline = Color.Lerp(face, Color.black, .53f);
            Color32 shadow = Color.Lerp(face, Color.black, .28f);
            Color32 rim = Color.Lerp(face, highlight, .57f);
            Color32 bright = highlight;
            Color32 innerLight = Color.Lerp(face, highlight, .32f);
            Color32 innerShadow = Color.Lerp(face, Color.black, .12f);
            var pixels = new Color32[width * height];
            for (int y = 0; y < height; y++)
            for (int x = 0; x < width; x++)
            {
                int top = height - 1 - y;
                int dx = Mathf.Min(x, width - 1 - x);
                int dy = Mathf.Min(top, y);
                int edge = Mathf.Min(dx, dy);
                if (dx + dy < 2) continue;

                Color32 color;
                if (edge < FramePixels)
                {
                    bool lit = x == edge || top == edge;
                    color = edge switch
                    {
                        0 => outline,
                        1 => lit ? rim : shadow,
                        2 => lit ? bright : rim,
                        _ => lit ? rim : innerLight
                    };
                }
                else
                {
                    int columnPixel = (x - FramePixels) % CellPixels;
                    int rowPixel = (top - FramePixels) % CellPixels;
                    if (columnPixel == 0 || rowPixel == 0) color = rim;
                    else if (columnPixel == 1 || rowPixel == 1) color = innerLight;
                    else if (columnPixel == CellPixels - 1 || rowPixel == CellPixels - 1) color = shadow;
                    else if (columnPixel == CellPixels - 2 || rowPixel == CellPixels - 2) color = innerShadow;
                    else color = face;
                }

                pixels[y * width + x] = color;
            }

            board.SetPixels32(pixels);
            board.Apply(false, true);
            return board;
        }

        internal void Dispose()
        {
            if (board != null) Object.Destroy(board);
            board = null;
        }

        private static (Color, Color) Colors(BloomBackpackPalette palette)
        {
            var (face, highlight) = palette switch
            {
                BloomBackpackPalette.Slate => (0x354C58, 0xA1B7B6),
                BloomBackpackPalette.Charcoal => (0x303237, 0x72767C),
                BloomBackpackPalette.Umber => (0x492A22, 0x9A5839),
                BloomBackpackPalette.Silver => (0x62666B, 0xC4C6CC),
                BloomBackpackPalette.Red => (0x963B30, 0xE38C5D),
                BloomBackpackPalette.Blue => (0x305590, 0x80AEE1),
                BloomBackpackPalette.Violet => (0x514982, 0xA69ADB),
                BloomBackpackPalette.Pink => (0x853F7A, 0xD88CC6),
                BloomBackpackPalette.Green => (0x2F531D, 0x86AB4C),
                _ => (0x77472E, 0xD39A61)
            };
            return (Rgb(face), Rgb(highlight));
        }

        private static Color32 Rgb(int hex) => new Color32((byte)(hex >> 16), (byte)(hex >> 8), (byte)hex, 255);
    }
}
