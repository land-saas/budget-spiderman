using UnityEngine;

namespace Bloom
{
    public sealed class BloomStreetArt : MonoBehaviour
    {
        private const int PixelsPerUnit = 8;
        private BloomStreetLayout layout;
        private Texture2D texture, navigationTexture;
        private Sprite sprite;

        internal static void Draw(BloomPaint paint, Transform root, BloomStreetLayout street)
        {
            if (street == null || street.MapTexture != null)
                return;

            Transform plane = paint.Group(root, "Crosswind pixel map");
            var artwork = plane.gameObject.AddComponent<BloomStreetArt>();
            artwork.Build(plane, street);
        }

#if UNITY_EDITOR
        internal static Texture2D MakePreviewTexture(BloomStreetLayout street)
        {
            var raster = new StreetRaster(street);
            return MakeTexture("Crosswind scene preview", raster.Width, raster.Height, raster.Render());
        }
#endif

        private void Build(Transform plane, BloomStreetLayout street)
        {
            layout = street;
            var raster = new StreetRaster(street);
            texture = MakeTexture("Crosswind pixel atlas", raster.Width, raster.Height, raster.Render());
            street.MapTexture = texture;
            Color32[] navigation = raster.RenderNavigation(out int mapWidth, out int mapHeight);
            navigationTexture = MakeTexture("Crosswind navigation atlas", mapWidth, mapHeight, navigation);
            street.NavigationTexture = navigationTexture;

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

        private static Texture2D MakeTexture(string name, int width, int height, Color32[] pixels)
        {
            var result = new Texture2D(width, height, TextureFormat.RGBA32, false)
            {
                name = name,
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp,
                anisoLevel = 0,
                hideFlags = HideFlags.DontSave
            };
            result.SetPixels32(pixels);
            result.Apply(false, true);
            return result;
        }

        private void OnDestroy()
        {
            if (sprite != null)
                Destroy(sprite);
            if (layout != null && ReferenceEquals(layout.MapTexture, texture))
                layout.MapTexture = null;
            if (layout != null && ReferenceEquals(layout.NavigationTexture, navigationTexture))
                layout.NavigationTexture = null;
            if (texture != null)
                Destroy(texture);
            if (navigationTexture != null)
                Destroy(navigationTexture);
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
            private readonly bool[] junctions;
            private readonly int seed;

            private static readonly Color32[] Roofs =
            {
                Ink(0x896052), Ink(0x727C66), Ink(0x546678), Ink(0x806A58)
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
                junctions = new bool[count];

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
                foreach (BloomStreetBuilding building in street.Buildings)
                    PaintBuilding(building);

                return pixels;
            }

            internal Color32[] RenderNavigation(out int mapWidth, out int mapHeight)
            {
                mapWidth = (Width + 1) / 2;
                mapHeight = (Height + 1) / 2;
                var map = new Color32[mapWidth * mapHeight];
                for (int y = 0; y < mapHeight; y++)
                for (int x = 0; x < mapWidth; x++)
                {
                    int sourceX = Mathf.FloorToInt((x + .5f) * Width / mapWidth);
                    int sourceY = Mathf.FloorToInt((y + .5f) * Height / mapHeight);
                    int source = sourceY * Width + sourceX;
                    map[y * mapWidth + x] = water[source] ? Ink(0x2C5B6F) :
                        occupied[source] ? Ink(0x272E35) : roads[source] switch
                        {
                            MainStreet => Ink(0x7D8588),
                            SideStreet => Ink(0x66747D),
                            Curb or Sidewalk => Ink(0x4C575D),
                            _ => hill[source] ? Ink(0x32463E) : Ink(0x3B463F)
                        };
                }
                return map;
            }

            private void BuildRoadMask()
            {
                var roadOwner = new int[roads.Length];
                for (int roadIndex = 0; roadIndex < street.Roads.Length; roadIndex++)
                {
                    BloomStreetRoad road = street.Roads[roadIndex];
                    int owner = roadIndex + 1;
                    float radius = road.Width * PixelsPerUnit * .5f;
                    const float curb = 1.5f;
                    float walk = road.Primary ? 5.5f : 4.5f;
                    float shoulder = walk + 1.5f;
                    float asphaltSq = radius * radius;
                    float curbSq = (radius + curb) * (radius + curb);
                    float walkSq = (radius + walk) * (radius + walk);
                    float shoulderSq = (radius + shoulder) * (radius + shoulder);
                    for (int i = 1; i < road.Points.Length; i++)
                    {
                        Vector2 from = Pixel(road.Points[i - 1]);
                        Vector2 to = Pixel(road.Points[i]);
                        PixelBounds box = Bounds(from, to, radius + shoulder);
                        for (int y = box.Bottom; y <= box.Top; y++)
                        for (int x = box.Left; x <= box.Right; x++)
                        {
                            float sq = DistanceToEdgeSquared(new Vector2(x + .5f, y + .5f), from, to);
                            byte surface = sq <= asphaltSq ? (road.Primary ? MainStreet : SideStreet) :
                                sq <= curbSq ? Curb : sq <= walkSq ? Sidewalk : sq <= shoulderSq ? Shoulder : Yard;
                            int index = y * Width + x;
                            if (surface > roads[index])
                                roads[index] = surface;
                            if (surface < SideStreet) continue;
                            if (roadOwner[index] == 0)
                                roadOwner[index] = owner;
                            else if (roadOwner[index] != owner)
                                junctions[index] = true;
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
                    // Keep the road faces quiet at gameplay zoom and reserve variation for the ground.
                    int patch = (int)(Noise(x / 18, y / 15, seed) % 5u) - 2;
                    pixels[index] = roads[index] switch
                    {
                        MainStreet => Shade(Ink(0x615A51), patch / 2),
                        SideStreet => Shade(Ink(0x645C53), patch / 2),
                        Curb => Ink(0xA08F75),
                        Sidewalk => Shade(Ink(0x92836F), patch),
                        Shoulder => Shade(Ink(0x5C5C4E), patch),
                        _ => Shade(hill[index] ? Ink(0x42564A) : Ink(0x4A554B), patch * 2)
                    };
                }
            }

            private void PaintLake(Vector2[] polygon)
            {
                if (polygon.Length < 3)
                    return;

                MarkPolygon(water, polygon);
                PixelBounds box = Bounds(polygon);
                Color32 deepWater = Ink(0x2D5062);
                for (int y = box.Bottom; y <= box.Top; y++)
                for (int x = box.Left; x <= box.Right; x++)
                {
                    int index = y * Width + x;
                    if (!water[index])
                        continue;

                    var point = new Vector2(x + .5f, y + .5f);
                    float bank = OutlineDistanceSquared(point, polygon);
                    pixels[index] = bank < 3f ? Ink(0x537271) : bank < 22f ? Ink(0x3D6470) : deepWater;
                }

                for (int y = box.Bottom + 7; y < box.Top - 4; y += 13)
                for (int x = box.Left + 7; x < box.Right - 10; x += 20)
                {
                    uint ripple = Noise(x, y, seed + 669);
                    int left = x + (int)(ripple % 7u);
                    int length = 3 + (int)(ripple % 7u);
                    int yy = y + (int)((ripple >> 5) % 6u);
                    for (int step = 0; step < length; step++)
                    {
                        int sx = left + step;
                        if (InBounds(sx, yy) && pixels[yy * Width + sx].Equals(deepWater))
                            pixels[yy * Width + sx] = Ink(0x3A6072);
                    }
                }
            }

            private void PaintTrees()
            {
                for (int y = 11; y < Height - 7; y += 16)
                for (int x = 7; x < Width - 7; x += 17)
                {
                    uint place = Noise(x, y, seed ^ 0x19BD);
                    int cx = x + (int)(place % 9u) - 4;
                    int cy = y + (int)((place >> 5) % 9u) - 4;
                    int index = cy * Width + cx;
                    if (roads[index] >= Shoulder || water[index] || occupied[index])
                        continue;
                    int threshold = hill[index] ? 72 : 23;
                    if ((place >> 10) % 100u >= threshold)
                        continue;
                    int radius = 4 + (int)((place >> 17) % 4u) + (hill[index] ? 1 : 0);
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
                    if (roads[index] != Yard || occupied[index] || water[index])
                        continue;
                    int dx = x - cx;
                    int dy = y - cy;
                    int shadow = (dx - 2) * (dx - 2) + (dy + 2) * (dy + 2);
                    if (shadow < radius * radius)
                        pixels[index] = Mix(pixels[index], Ink(0x2B3932), .56f);

                    int canopy = dx * dx + dy * dy;
                    if (canopy > radius * radius)
                        continue;
                    int lit = (dx + 2) * (dx + 2) + (dy - 2) * (dy - 2);
                    Color32 leaf = canopy > (radius - 1) * (radius - 1) ? Ink(0x304038) :
                        lit < radius * radius / 2 ? Ink(0x5A6D58) : Ink(0x425747);
                    pixels[index] = Shade(leaf, (int)((variation >> 20) % 7u) - 3);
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
                        for (float step = 0f; step < distance; step += .7f)
                        {
                            Vector2 point = a + direction * step;
                            int x = Mathf.FloorToInt(point.x);
                            int y = Mathf.FloorToInt(point.y);
                            if (((int)(dash + step)) % 28 >= 11 || !InBounds(x, y))
                                continue;
                            int index = y * Width + x;
                            if (roads[index] == MainStreet && !water[index] && !occupied[index] && !NearJunction(x, y))
                                pixels[index] = Ink(0x9C8D70);
                        }
                        dash += distance;
                    }
                }
            }

            private bool NearJunction(int x, int y)
            {
                const int padding = 4;
                for (int row = Mathf.Max(0, y - padding); row <= Mathf.Min(Height - 1, y + padding); row++)
                for (int column = Mathf.Max(0, x - padding); column <= Mathf.Min(Width - 1, x + padding); column++)
                    if (junctions[row * Width + column]) return true;
                return false;
            }

            private void PaintBuilding(BloomStreetBuilding building)
            {
                Vector2[] polygon = Polygon(building.Outline);
                PixelBounds box = Bounds(polygon);
                const int shadowX = 2, shadowY = -3;
                for (int y = Mathf.Max(0, box.Bottom + shadowY); y <= Mathf.Min(Height - 1, box.Top + shadowY); y++)
                for (int x = Mathf.Max(0, box.Left + shadowX); x <= Mathf.Min(Width - 1, box.Right + shadowX); x++)
                {
                    int index = y * Width + x;
                    if (roads[index] < Curb && !occupied[index] && !water[index] &&
                        Inside(x + .5f - shadowX, y + .5f - shadowY, polygon))
                        pixels[index] = Mix(pixels[index], Ink(0x26312F), .42f);
                }

                int style = Mathf.Clamp(building.Style, 0, Roofs.Length - 1);
                Color32 roof = Roofs[style];
                Vector2 center = (polygon[0] + polygon[2]) * .5f;
                Vector2 across = polygon[1] - polygon[0];
                Vector2 along = polygon[3] - polygon[0];
                if (across.sqrMagnitude > along.sqrMagnitude) (along, across) = (across, along);
                float length = along.magnitude;
                float breadth = across.magnitude;
                along /= length;
                across /= breadth;
                float ridgeHalf = Mathf.Max(length * .17f, (length - breadth * .9f) * .5f);
                Vector2 light = new Vector2(-.46f, .89f);
                bool vent = style >= 2 && breadth >= 16f;
                for (int y = box.Bottom; y <= box.Top; y++)
                for (int x = box.Left; x <= box.Right; x++)
                {
                    var point = new Vector2(x + .5f, y + .5f);
                    if (!Inside(point.x, point.y, polygon)) continue;

                    Vector2 offset = point - center;
                    float localX = Vector2.Dot(offset, along);
                    float localY = Vector2.Dot(offset, across);
                    float end = Mathf.Abs(localX) - ridgeHalf;
                    bool onHip = end > Mathf.Abs(localY) * .83f;
                    Vector2 normal = onHip ? along * Mathf.Sign(localX) : across * Mathf.Sign(localY);
                    bool lit = Vector2.Dot(normal, light) > 0f;
                    float edge = OutlineDistanceSquared(point, polygon);
                    int shade = lit ? 12 : -12;
                    if (edge < 1.35f) shade = -39;
                    else if (edge < 4.6f) shade = lit ? 19 : -20;
                    else if (end <= 0f && Mathf.Abs(localY) < .7f) shade = 20;
                    else if (vent && Mathf.Abs(localX + length * .18f) < 1.85f &&
                        Mathf.Abs(localY - breadth * .23f) < 1.55f)
                        shade = localY > breadth * .23f ? 19 : -29;
                    pixels[y * Width + x] = Shade(roof, shade);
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
