using UnityEngine;

namespace Bloom
{
    public sealed class BloomStreetArt : MonoBehaviour
    {
        private const int PixelsPerUnit = 8;
        private BloomStreetLayout layout;
        private Texture2D texture;
        private Sprite sprite;

        internal static void Draw(BloomPaint paint, Transform root, BloomStreetLayout street)
        {
            if (street == null || street.MapTexture != null)
                return;

            Transform plane = paint.Group(root, "Crosswind pixel map");
            var artwork = plane.gameObject.AddComponent<BloomStreetArt>();
            artwork.Build(plane, street);
        }

        private void Build(Transform plane, BloomStreetLayout street)
        {
            layout = street;
            var raster = new StreetRaster(street);
            var pixels = raster.Render();
            texture = new Texture2D(raster.Width, raster.Height, TextureFormat.RGBA32, false)
            {
                name = "Crosswind pixel atlas",
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp,
                anisoLevel = 0,
                hideFlags = HideFlags.DontSave
            };
            texture.SetPixels32(pixels);
            texture.Apply(false, true);
            street.MapTexture = texture;

            sprite = Sprite.Create(texture, new Rect(0f, 0f, raster.Width, raster.Height),
                Vector2.zero, PixelsPerUnit, 0, SpriteMeshType.FullRect);
            sprite.name = "Crosswind procedural town";
            sprite.hideFlags = HideFlags.DontSave;
            plane.localPosition = new Vector3(street.Left, street.Floor, 0f);
            plane.localScale = new Vector3(
                (street.Right - street.Left) * PixelsPerUnit / raster.Width,
                (street.Ceiling - street.Floor) * PixelsPerUnit / raster.Height,
                1f);
            var renderer = plane.gameObject.AddComponent<SpriteRenderer>();
            renderer.sprite = sprite;
            renderer.sortingOrder = -82;
        }

        private void OnDestroy()
        {
            if (sprite != null)
                Destroy(sprite);
            if (layout != null && ReferenceEquals(layout.MapTexture, texture))
                layout.MapTexture = null;
            if (texture != null)
                Destroy(texture);
        }

        private sealed class StreetRaster
        {
            private const byte Yard = 0;
            private const byte Shoulder = 1;
            private const byte Sidewalk = 2;
            private const byte Curb = 3;
            private const byte SideStreet = 4;
            private const byte MainStreet = 5;
            private readonly BloomStreetLayout street;
            private readonly Color32[] pixels;
            private readonly byte[] roads;
            private readonly bool[] water;
            private readonly bool[] hill;
            private readonly bool[] occupied;
            private readonly int seed;

            private static readonly Color32[] Roofs =
            {
                Ink(0x9A6C5D), Ink(0x7F8870), Ink(0x596C80), Ink(0x867368)
            };

            internal int Width { get; }
            internal int Height { get; }

            internal StreetRaster(BloomStreetLayout street)
            {
                this.street = street;
                Width = Mathf.Max(1, Mathf.CeilToInt((street.Right - street.Left) * PixelsPerUnit));
                Height = Mathf.Max(1, Mathf.CeilToInt((street.Ceiling - street.Floor) * PixelsPerUnit));
                int count = Width * Height;
                pixels = new Color32[count];
                roads = new byte[count];
                water = new bool[count];
                hill = new bool[count];
                occupied = new bool[count];

                Vector2 source = street.Buildings.Length == 0 ? street.Spawn : street.Buildings[0].Outline[0];
                seed = Mathf.RoundToInt(source.x * 631f) ^ Mathf.RoundToInt(source.y * 983f) ^ 0x19AF5B1;
            }

            internal Color32[] Render()
            {
                Vector2[] hillside = Polygon(street.Hillside);
                Vector2[] lake = Polygon(street.Lake);
                MarkPolygon(hill, hillside);
                BuildRoadMask();
                PaintGround();
                PaintLake(lake);

                foreach (BloomStreetBuilding building in street.Buildings)
                    MarkPolygon(occupied, Polygon(building.Outline));

                PaintTrees();
                PaintStreetMarks();
                PaintStreetFurniture();
                foreach (BloomStreetBuilding building in street.Buildings)
                    PaintBuilding(building);

                return pixels;
            }

            private void BuildRoadMask()
            {
                foreach (BloomStreetRoad road in street.Roads)
                {
                    float radius = road.Width * PixelsPerUnit * .5f;
                    for (int i = 1; i < road.Points.Length; i++)
                    {
                        Vector2 from = Pixel(road.Points[i - 1]);
                        Vector2 to = Pixel(road.Points[i]);
                        float curb = road.Primary ? 4f : 2f;
                        float walk = road.Primary ? 8f : 5f;
                        PixelBounds box = Bounds(from, to, radius + walk + 3f);
                        for (int y = box.Bottom; y <= box.Top; y++)
                        for (int x = box.Left; x <= box.Right; x++)
                        {
                            float sq = DistanceToEdgeSquared(new Vector2(x + .5f, y + .5f), from, to);
                            byte surface = sq <= radius * radius ? (road.Primary ? MainStreet : SideStreet) :
                                sq <= (radius + curb) * (radius + curb) ? Curb :
                                sq <= (radius + walk) * (radius + walk) ? Sidewalk :
                                sq <= (radius + walk + 3f) * (radius + walk + 3f) ? Shoulder : Yard;
                            int index = y * Width + x;
                            if (surface > roads[index])
                                roads[index] = surface;
                        }
                    }
                }
            }

            private void PaintGround()
            {
                for (int y = 0; y < Height; y++)
                for (int x = 0; x < Width; x++)
                {
                    int index = y * Width + x;
                    int mottling = (int)(Noise(x / 5, y / 4, seed) % 8u) - 4;
                    int grain = (int)(Noise(x, y, seed + 11) % 5u) - 2;
                    int block = (int)(Noise(x / 31, y / 24, seed - 18) % 8u) - 4;
                    Color32 baseColor;
                    switch (roads[index])
                    {
                        case MainStreet:
                            baseColor = Shade(Ink(0x796E64), mottling + grain);
                            break;
                        case SideStreet:
                            int stones = ((x + ((y / 5) % 2) * 3) % 7 == 0 || y % 5 == 0) ? -5 : 1;
                            baseColor = Shade(Ink(0x827467), stones + grain + mottling);
                            break;
                        case Curb:
                            baseColor = Shade(Ink(0x8D7A67), grain + (x + y) % 3 - 1);
                            break;
                        case Sidewalk:
                            int joint = (x % 7 == 0 || y % 7 == 0) ? -10 : 0;
                            baseColor = Shade(Ink(0x9B8872), grain + joint + block);
                            break;
                        case Shoulder:
                            baseColor = Shade(Ink(0x554F44), grain + mottling + block);
                            break;
                        default:
                            Color32 land = hill[index] ? Ink(0x43584B) : Ink(0x4B554C);
                            baseColor = Shade(land, grain + mottling + block);
                            break;
                    }
                    pixels[index] = baseColor;
                }
            }

            private void PaintLake(Vector2[] polygon)
            {
                if (polygon.Length < 3)
                    return;

                MarkPolygon(water, polygon);
                for (int i = 0; i < polygon.Length; i++)
                {
                    Vector2 from = polygon[i];
                    Vector2 to = polygon[(i + 1) % polygon.Length];
                    Stroke(from, to, 7f, Ink(0x526B64));
                    Stroke(from, to, 4f, Ink(0x436067));
                }

                PixelBounds box = Bounds(polygon);
                for (int y = box.Bottom; y <= box.Top; y++)
                for (int x = box.Left; x <= box.Right; x++)
                {
                    int index = y * Width + x;
                    if (!water[index])
                        continue;

                    var point = new Vector2(x + .5f, y + .5f);
                    float bank = OutlineDistanceSquared(point, polygon);
                    Color32 color = bank < 4f ? Ink(0x456476) : bank < 24f ? Ink(0x36576C) : Ink(0x2D465E);
                    int variation = (int)(Noise(x / 10, y / 3, seed - 406) % 9u) - 4;
                    if (y % 6 == 0 && Noise(x / 8, y, seed + 141) % 5u == 0)
                        variation += bank < 44f ? 13 : 8;
                    pixels[index] = Shade(color, variation);
                }

                for (int y = box.Bottom + 5; y < box.Top - 3; y += 9)
                for (int x = box.Left + 4; x < box.Right - 9; x += 15)
                {
                    uint ripple = Noise(x, y, seed + 669);
                    int left = x + (int)(ripple % 7u);
                    int length = 2 + (int)(ripple % 7u);
                    int yy = y + (int)(ripple % 6u);
                    for (int step = 0; step < length; step++)
                    {
                        int sx = left + step;
                        if (InBounds(sx, yy) && water[yy * Width + sx])
                            Set(sx, yy, Mix(pixels[yy * Width + sx], Ink(0x789297), .27f));
                    }
                }
            }

            private void PaintTrees()
            {
                for (int y = 11; y < Height - 7; y += 13)
                for (int x = 7; x < Width - 7; x += 14)
                {
                    uint place = Noise(x, y, seed ^ 0x19BD);
                    int cx = x + (int)(place % 9u) - 4;
                    int cy = y + (int)((place >> 5) % 9u) - 4;
                    int index = cy * Width + cx;
                    if (roads[index] >= Shoulder || water[index] || occupied[index])
                        continue;
                    int threshold = hill[index] ? 91 : 29;
                    if ((place >> 10) % 100u >= threshold)
                        continue;
                    int radius = 3 + (int)((place >> 17) % 5u) + (hill[index] ? 2 : 0);
                    PaintTree(cx, cy, radius, place);
                }
            }

            private void PaintTree(int cx, int cy, int radius, uint variation)
            {
                for (int y = cy - radius - 3; y <= cy + radius + 1; y++)
                for (int x = cx - radius - 1; x <= cx + radius + 3; x++)
                {
                    if (!InBounds(x, y))
                        continue;
                    int index = y * Width + x;
                    if (roads[index] > Shoulder || occupied[index] || water[index])
                        continue;
                    int dx = x - cx;
                    int dy = y - cy;
                    int shadow = (dx - 2) * (dx - 2) + (dy + 2) * (dy + 2);
                    if (shadow < radius * radius)
                        pixels[index] = Mix(pixels[index], Ink(0x242E2A), .55f);

                    int squircle = dx * dx + dy * dy;
                    int irregular = (int)(Noise(x / 2, y / 2, (int)variation) % 8u) - 3;
                    if (squircle + irregular > radius * radius)
                        continue;
                    Color32 leaf = Ink(0x36483F);
                    if (dx + dy > radius / 3)
                        leaf = Ink(0x49604E);
                    if (dx + dy > radius - 1 && (dx - 2) * (dx - 2) + (dy - 2) * (dy - 2) < radius * radius / 2f)
                        leaf = Ink(0x536753);
                    pixels[index] = Shade(leaf, irregular);
                }
            }

            private void PaintStreetMarks()
            {
                foreach (BloomStreetRoad road in street.Roads)
                {
                    if (!road.Primary)
                        continue;
                    float dash = 0f;
                    for (int i = 1; i < road.Points.Length; i++)
                    {
                        Vector2 a = Pixel(road.Points[i - 1]);
                        Vector2 b = Pixel(road.Points[i]);
                        Vector2 direction = (b - a).normalized;
                        float distance = (b - a).magnitude;
                        for (float step = 0f; step < distance; step += .65f)
                        {
                            Vector2 point = a + direction * step;
                            int x = Mathf.FloorToInt(point.x);
                            int y = Mathf.FloorToInt(point.y);
                            if (((int)(dash + step)) % 24 >= 11 || !InBounds(x, y))
                                continue;
                            int index = y * Width + x;
                            if (roads[index] == MainStreet && !water[index])
                                pixels[index] = Mix(pixels[index], Ink(0xB4A78B), .62f);
                        }
                        dash += distance;
                    }
                }
            }

            private void PaintStreetFurniture()
            {
                for (int y = 8; y < Height - 5; y += 10)
                for (int x = 6; x < Width - 5; x += 17)
                {
                    uint choice = Noise(x, y, seed + 941);
                    int ix = x + (int)(choice % 7u) - 3;
                    int iy = y + (int)((choice >> 8) % 7u) - 3;
                    int index = iy * Width + ix;
                    if (roads[index] != Sidewalk || water[index] || occupied[index] || choice % 5u != 0)
                        continue;

                    if ((choice & 16u) == 0)
                    {
                        Stroke(new Vector2(ix - 2, iy), new Vector2(ix + 3, iy), 1f, Ink(0x6B5B50));
                        Set(ix - 2, iy - 1, Ink(0x554E43));
                        Set(ix + 3, iy - 1, Ink(0x554E43));
                    }
                    else
                    {
                        Stroke(new Vector2(ix, iy - 2), new Vector2(ix, iy + 2), 1f, Ink(0x514D43));
                        Set(ix, iy + 3, Ink(0xAA9774));
                    }
                }
            }

            private void PaintBuilding(BloomStreetBuilding building)
            {
                Vector2[] polygon = Polygon(building.Outline);
                if (polygon.Length < 3)
                    return;

                var shadow = new Vector2[polygon.Length];
                for (int i = 0; i < shadow.Length; i++)
                    shadow[i] = polygon[i] + new Vector2(4f, -6f);
                PixelBounds shade = Bounds(shadow);
                for (int y = shade.Bottom; y <= shade.Top; y++)
                for (int x = shade.Left; x <= shade.Right; x++)
                    if (Inside(x + .5f, y + .5f, shadow))
                        Set(x, y, Mix(pixels[y * Width + x], Ink(0x202524), .48f));

                PixelBounds box = Bounds(polygon);
                int style = Mathf.Clamp(building.Style, 0, Roofs.Length - 1);
                Color32 roof = Roofs[style];
                int baseY = box.Bottom + Mathf.Max(3, (box.Top - box.Bottom) / 5);
                float width = Mathf.Max(1, box.Right - box.Left);
                float height = Mathf.Max(1, box.Top - baseY);
                for (int y = box.Bottom; y <= box.Top; y++)
                for (int x = box.Left; x <= box.Right; x++)
                {
                    if (!Inside(x + .5f, y + .5f, polygon))
                        continue;

                    var point = new Vector2(x + .5f, y + .5f);
                    float edge = OutlineDistanceSquared(point, polygon);
                    int grain = (int)(Noise(x / 3, y / 2, seed + style) % 7u) - 3;
                    if (edge < 1.9f)
                    {
                        Set(x, y, Shade(roof, -32));
                        continue;
                    }
                    if (y < baseY)
                    {
                        int inRow = (x - box.Left + 2) % 10;
                        bool window = y > box.Bottom + 2 && y < baseY - 1 && inRow >= 3 && inRow <= 5;
                        Set(x, y, window ? Shade(Ink(0x9A896E), grain) : Shade(roof, -26 + grain));
                        continue;
                    }

                    float fx = (x - box.Left) / width;
                    float fy = (y - baseY) / height;
                    float hip = Mathf.Min(fx, 1f - fx);
                    bool shadowed = fy < .61f - hip * .14f || fx > .85f + (fy - .6f) * .14f;
                    int surface = shadowed ? -9 : 10;
                    if (style == 0 && (y - baseY) % 4 == 0)
                        surface -= 7;
                    if (style == 1 && ((x - box.Left) % 7 == 1 || (y - baseY) % 6 == 0))
                        surface -= 5;
                    if (style == 2 && (x - box.Left) % 8 == 0)
                        surface -= 7;
                    if (Mathf.Abs(fy - (.61f - hip * .14f)) < .037f)
                        surface += 16;
                    if (y == baseY)
                        surface -= 24;
                    Set(x, y, Shade(roof, surface + grain));
                }

                Vector2 roofDetail = new Vector2(box.Left + width * (.29f + .11f * style), baseY + height * .72f);
                if (Inside(roofDetail.x, roofDetail.y, polygon) && OutlineDistanceSquared(roofDetail, polygon) > 20f)
                {
                    int x = Mathf.RoundToInt(roofDetail.x);
                    int y = Mathf.RoundToInt(roofDetail.y);
                    for (int row = 0; row < 3; row++)
                    for (int col = 0; col < 4; col++)
                        Set(x + col, y + row, Shade(roof, row == 2 ? 25 : -28));
                }
            }

            private void MarkPolygon(bool[] target, Vector2[] points)
            {
                if (points.Length < 3)
                    return;
                PixelBounds box = Bounds(points);
                for (int y = box.Bottom; y <= box.Top; y++)
                for (int x = box.Left; x <= box.Right; x++)
                    if (Inside(x + .5f, y + .5f, points))
                        target[y * Width + x] = true;
            }

            private Vector2[] Polygon(Vector2[] world)
            {
                var points = new Vector2[world.Length];
                for (int i = 0; i < world.Length; i++)
                    points[i] = Pixel(world[i]);
                return points;
            }

            private Vector2 Pixel(Vector2 world) => new Vector2(
                (world.x - street.Left) * Width / (street.Right - street.Left),
                (world.y - street.Floor) * Height / (street.Ceiling - street.Floor));

            private void Stroke(Vector2 a, Vector2 b, float radius, Color32 color)
            {
                PixelBounds box = Bounds(a, b, radius);
                for (int y = box.Bottom; y <= box.Top; y++)
                for (int x = box.Left; x <= box.Right; x++)
                    if (DistanceToEdgeSquared(new Vector2(x + .5f, y + .5f), a, b) <= radius * radius)
                        Set(x, y, color);
            }

            private PixelBounds Bounds(Vector2[] points)
            {
                Vector2 min = points[0];
                Vector2 max = points[0];
                foreach (Vector2 point in points)
                {
                    min = Vector2.Min(min, point);
                    max = Vector2.Max(max, point);
                }
                return Bounds(min, max, 0f);
            }

            private PixelBounds Bounds(Vector2 a, Vector2 b, float expand)
            {
                return new PixelBounds(
                    Mathf.Max(0, Mathf.FloorToInt(Mathf.Min(a.x, b.x) - expand)),
                    Mathf.Min(Width - 1, Mathf.CeilToInt(Mathf.Max(a.x, b.x) + expand)),
                    Mathf.Max(0, Mathf.FloorToInt(Mathf.Min(a.y, b.y) - expand)),
                    Mathf.Min(Height - 1, Mathf.CeilToInt(Mathf.Max(a.y, b.y) + expand)));
            }

            private void Set(int x, int y, Color32 color)
            {
                if (InBounds(x, y))
                    pixels[y * Width + x] = color;
            }

            private bool InBounds(int x, int y) => (uint)x < (uint)Width && (uint)y < (uint)Height;

            private static bool Inside(float x, float y, Vector2[] polygon)
            {
                bool inside = false;
                int tail = polygon.Length - 1;
                for (int i = 0; i < polygon.Length; i++)
                {
                    Vector2 a = polygon[i];
                    Vector2 b = polygon[tail];
                    if ((a.y > y) != (b.y > y) && x < a.x + (b.x - a.x) * (y - a.y) / (b.y - a.y))
                        inside = !inside;
                    tail = i;
                }
                return inside;
            }

            private static float OutlineDistanceSquared(Vector2 point, Vector2[] polygon)
            {
                float nearest = float.PositiveInfinity;
                Vector2 last = polygon[polygon.Length - 1];
                foreach (Vector2 vertex in polygon)
                {
                    nearest = Mathf.Min(nearest, DistanceToEdgeSquared(point, last, vertex));
                    last = vertex;
                }
                return nearest;
            }

            private static float DistanceToEdgeSquared(Vector2 point, Vector2 a, Vector2 b)
            {
                Vector2 line = b - a;
                float length = line.sqrMagnitude;
                if (length < .00001f)
                    return (point - a).sqrMagnitude;
                float t = Mathf.Clamp01(Vector2.Dot(point - a, line) / length);
                return (point - a - line * t).sqrMagnitude;
            }

            private static uint Noise(int x, int y, int seed)
            {
                unchecked
                {
                    uint hash = (uint)(x * 92837111 ^ y * 689287499 ^ seed);
                    hash ^= hash >> 13;
                    hash *= 1274126177u;
                    return hash ^ (hash >> 16);
                }
            }

            private static Color32 Ink(int hex) => new Color32((byte)(hex >> 16), (byte)(hex >> 8), (byte)hex, 255);

            private static Color32 Shade(Color32 color, int level)
            {
                return new Color32(Channel(color.r + level), Channel(color.g + level), Channel(color.b + level), 255);
            }

            private static Color32 Mix(Color32 a, Color32 b, float amount)
            {
                return new Color32(
                    Channel(Mathf.RoundToInt(Mathf.Lerp(a.r, b.r, amount))),
                    Channel(Mathf.RoundToInt(Mathf.Lerp(a.g, b.g, amount))),
                    Channel(Mathf.RoundToInt(Mathf.Lerp(a.b, b.b, amount))), 255);
            }

            private static byte Channel(int value) => (byte)Mathf.Clamp(value, 0, 255);

            private readonly struct PixelBounds
            {
                public readonly int Left;
                public readonly int Right;
                public readonly int Bottom;
                public readonly int Top;

                public PixelBounds(int left, int right, int bottom, int top)
                {
                    Left = left;
                    Right = right;
                    Bottom = bottom;
                    Top = top;
                }
            }
        }
    }
}
