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
        private ulong boardCells;
        private ulong boardPatchCells;

        internal Texture2D Board(int columns, int rows, BloomBackpackPalette palette, ulong activeCells,
            ulong patchCells = 0)
        {
            int width = columns * CellPixels + 2 * FramePixels;
            int height = rows * CellPixels + 2 * FramePixels;
            patchCells &= activeCells;
            if (board != null && board.width == width && board.height == height && boardPalette == palette &&
                boardCells == activeCells && boardPatchCells == patchCells)
                return board;

            Dispose();
            boardPalette = palette;
            boardCells = activeCells;
            boardPatchCells = patchCells;
            board = new Texture2D(width, height, TextureFormat.RGBA32, false)
            {
                name = "Bloom Backpack Grid",
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp,
                hideFlags = HideFlags.HideAndDontSave
            };

            var (face, highlight) = Colors(palette);
            var main = new BevelColors(face, highlight);
            var patch = new BevelColors(Color.Lerp(face, highlight, .18f), Color.Lerp(highlight, Color.white, .09f));
            var pixels = new Color32[width * height];
            for (int y = 0; y < height; y++)
            for (int x = 0; x < width; x++)
            {
                int gridX = x - FramePixels;
                int gridY = height - 1 - y - FramePixels;
                int column = Mathf.Clamp(gridX / CellPixels, 0, columns - 1);
                int row = Mathf.Clamp(gridY / CellPixels, 0, rows - 1);
                ulong cell = 1UL << (row * columns + column);
                if ((activeCells & cell) != 0 && gridX >= 0 && gridY >= 0 &&
                    gridX < columns * CellPixels && gridY < rows * CellPixels)
                {
                    var colors = (patchCells & cell) != 0 ? patch : main;
                    pixels[y * width + x] = colors.Slot(gridX % CellPixels, gridY % CellPixels);
                }
                else if (TryGetFrame(gridX, gridY, column, row, columns, rows, activeCells,
                    out int depth, out bool lit, out ulong frameCell))
                {
                    var colors = (patchCells & frameCell) != 0 ? patch : main;
                    pixels[y * width + x] = colors.Frame(depth, lit);
                }
            }

            board.SetPixels32(pixels);
            board.Apply(false, true);
            return board;
        }

        private static bool TryGetFrame(int x, int y, int column, int row, int columns, int rows,
            ulong activeCells, out int depth, out bool lit, out ulong nearestCell)
        {
            depth = -1;
            lit = false;
            nearestCell = 0;
            int nearestDistance = int.MaxValue;
            for (int dy = Mathf.Max(0, row - 1); dy <= Mathf.Min(rows - 1, row + 1); dy++)
            for (int dx = Mathf.Max(0, column - 1); dx <= Mathf.Min(columns - 1, column + 1); dx++)
            {
                ulong cell = 1UL << (dy * columns + dx);
                if ((activeCells & cell) == 0) continue;

                int localX = x - dx * CellPixels;
                int localY = y - dy * CellPixels;
                int distanceX = Mathf.Max(0, Mathf.Max(-localX, localX - CellPixels + 1));
                int distanceY = Mathf.Max(0, Mathf.Max(-localY, localY - CellPixels + 1));
                int distance = Mathf.Max(distanceX, distanceY);
                int inset = FramePixels - distance;
                if (inset < 0 || 2 * FramePixels - distanceX - distanceY < 2) continue;

                int squareDistance = distanceX * distanceX + distanceY * distanceY;
                if (inset < depth || inset == depth && squareDistance > nearestDistance) continue;
                bool lightsFrame = (localX < 0 && distanceX == distance) || (localY < 0 && distanceY == distance);
                if (inset > depth || squareDistance < nearestDistance || !lit && lightsFrame)
                {
                    depth = inset;
                    lit = lightsFrame;
                    nearestCell = cell;
                    nearestDistance = squareDistance;
                }
            }
            return nearestCell != 0;
        }

        private readonly struct BevelColors
        {
            private readonly Color32 face, outline, shadow, rim, bright, innerLight, innerShadow;

            internal BevelColors(Color face, Color highlight)
            {
                this.face = face;
                outline = Color.Lerp(face, Color.black, .53f);
                shadow = Color.Lerp(face, Color.black, .28f);
                rim = Color.Lerp(face, highlight, .57f);
                bright = highlight;
                innerLight = Color.Lerp(face, highlight, .32f);
                innerShadow = Color.Lerp(face, Color.black, .12f);
            }

            internal Color32 Slot(int x, int y)
            {
                if (x == 0 || y == 0) return rim;
                if (x == 1 || y == 1) return innerLight;
                if (x == CellPixels - 1 || y == CellPixels - 1) return shadow;
                if (x == CellPixels - 2 || y == CellPixels - 2) return innerShadow;
                return face;
            }

            internal Color32 Frame(int depth, bool lit) => depth switch
            {
                0 => outline,
                1 => lit ? rim : shadow,
                2 => lit ? bright : rim,
                _ => lit ? rim : innerLight
            };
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
