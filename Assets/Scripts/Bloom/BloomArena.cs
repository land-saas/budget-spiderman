using System.Collections.Generic;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Bloom
{
    internal readonly struct BloomDivider
    {
        public readonly float X;
        public readonly float GapLow;
        public readonly float GapHigh;

        public BloomDivider(float x, float gapLow, float gapHigh)
        {
            X = x;
            GapLow = gapLow;
            GapHigh = gapHigh;
        }
    }

    internal sealed class BloomArena
    {
        public const int DefaultSeed = 16713;

        public float Left => Street?.Left ?? -Right;
        public float Right { get; private set; }
        public float Floor => Street?.Floor ?? 0f;
        public float Ceiling => Street?.Ceiling ?? 24f;
        public Vector2 Spawn => Street?.Spawn ?? new Vector2(Left + 5f, Floor + BloomPlayer.Radius);
        public bool IsStreetMap => Street != null;
        public BloomStreetLayout Street { get; private set; }
        public Vector2 Exit { get; private set; }
        public int Seed { get; private set; }
        public BloomStopKind Kind { get; private set; } = BloomStopKind.Relay;
        public Vector2[] Anchors { get; private set; }
        public BloomDivider[] Dividers { get; private set; } = System.Array.Empty<BloomDivider>();
        public float[] AreaEdges { get; private set; } = System.Array.Empty<float>();
        public Vector2[] CacheSites { get; private set; } = System.Array.Empty<Vector2>();
        public Vector2[] SupplySites { get; private set; } = System.Array.Empty<Vector2>();
        public Vector2[] TownLandmarks { get; private set; } = System.Array.Empty<Vector2>();
        public int AreaCount => AreaEdges.Length + 1;

        public Vector2 AircraftPosition
        {
            get
            {
                float flight = exitDeparture * exitDeparture;
                return Exit + new Vector2(flight * flight * 12f, exitDeparture * 1.8f + flight * 32f);
            }
        }

        private readonly BloomPaint paint;
        private readonly BloomTownDefinition townDefinition;
        private Transform layout;
        private Transform aircraft;
        private BloomShape approach;
        private bool exitArmed;
        private float exitDeparture;

        internal BloomArena(BloomPaint paint, BloomTownDefinition townDefinition = null)
        {
            this.paint = paint;
            this.townDefinition = townDefinition;
            Generate(DefaultSeed, BloomStopKind.Relay);
        }

        public void Generate(int seed, BloomStopKind kind)
        {
            if (layout != null && seed == Seed && kind == Kind)
                return;
            if (layout != null)
            {
                layout.gameObject.SetActive(false);
                Object.Destroy(layout.gameObject);
            }
            Street = null;

            Seed = seed;
            Kind = kind;
            Right = kind switch
            {
                BloomStopKind.Spillway => 38f,
                BloomStopKind.Switchyard => 40f,
                BloomStopKind.Reservoir => 39f,
                BloomStopKind.Warden => 26f,
                _ => 35f
            };
            if (kind == BloomStopKind.Town)
            {
                Street = new BloomStreetLayout(seed, townDefinition);
                Right = Street.Right;
                Dividers = System.Array.Empty<BloomDivider>();
                AreaEdges = Street.AreaEdges;
                Anchors = Street.Anchors;
                CacheSites = System.Array.Empty<Vector2>();
                SupplySites = Street.SupplySites;
                TownLandmarks = Street.Landmarks;
                Exit = Street.Exit;
            }
            else
            {
                var random = new System.Random(seed);
                Dividers = GenerateDividers(random);
                AreaEdges = DividerEdges();
                TownLandmarks = System.Array.Empty<Vector2>();
                GenerateRooms(random);
                Exit = new Vector2(Right - Range(random, 5.25f, 6f), Range(random, 5.5f, 6.3f));
                SeparateSuppliesFromGrips(new System.Random(seed ^ 0x16737C8B));
            }
            exitArmed = false;
            exitDeparture = 0f;

            layout = paint.Group(paint.Root, kind + " airspace");
            if (IsStreetMap)
                BloomStreetArt.Draw(paint, layout, Street);
            else
            {
                BuildLimits();
                BuildDividers();
            }
            BuildGrips();
            BuildExit();
            UpdateView();
        }

        public void SetExitState(bool armed, float departure)
        {
            exitArmed = armed;
            exitDeparture = Mathf.Clamp01(departure);
        }

        public int AreaAt(float x)
        {
            int area = 0;
            while (area < AreaEdges.Length && x >= AreaEdges[area])
                area++;
            return area;
        }

        public string AreaName(int area)
        {
            if (Kind != BloomStopKind.Town)
                return "Area " + (area + 1);

            return area switch
            {
                0 => "Main Street",
                1 => "Foundry Square",
                2 => "Waterworks",
                _ => "Depot"
            };
        }

        public bool ClearPath(Vector2 start, Vector2 end)
        {
            if (IsStreetMap)
                return Street.ClearPath(start, end);

            float horizontal = end.x - start.x;
            foreach (BloomDivider divider in Dividers)
            {
                if (Mathf.Abs(horizontal) < .00001f)
                {
                    if (Mathf.Abs(start.x - divider.X) < .00001f &&
                        (Mathf.Min(start.y, end.y) <= divider.GapLow || Mathf.Max(start.y, end.y) >= divider.GapHigh))
                        return false;
                    continue;
                }

                float crossing = (divider.X - start.x) / horizontal;
                if (crossing < 0f || crossing > 1f)
                    continue;
                float height = Mathf.Lerp(start.y, end.y, crossing);
                if (height <= divider.GapLow || height >= divider.GapHigh)
                    return false;
            }

            return true;
        }

        public void UpdateView()
        {
            Color boardingColor = paint.Theme.GetColor(BloomVisualKind.BoardingZone);
            boardingColor.a *= exitArmed ? .74f + .24f * Mathf.Sin(Time.unscaledTime * 6.2f) : .28f;
            approach.color = boardingColor;
            approach.enabled = exitDeparture <= 0f;
            aircraft.localPosition = AircraftPosition;
            aircraft.localRotation = Quaternion.Euler(0f, 0f, Mathf.Sin(exitDeparture * 2.2f) * 53f);
        }

        private BloomDivider[] GenerateDividers(System.Random random)
        {
            float[] passageHeights = Kind switch
            {
                BloomStopKind.Spillway => new[] { 10.3f, 7.25f },
                BloomStopKind.Switchyard => new[] { 8.15f, 13.7f, 10.3f },
                BloomStopKind.Reservoir => new[] { 10.6f, 13.4f },
                BloomStopKind.Warden => System.Array.Empty<float>(),
                _ => new[] { 7.2f, 10.85f }
            };
            var dividers = new BloomDivider[passageHeights.Length];
            for (int i = 0; i < dividers.Length; i++)
            {
                float fraction = (i + 1f) / (dividers.Length + 1f);
                float x = Mathf.Lerp(Left, Right, fraction) + Range(random, -1.45f, 1.45f);
                float y = passageHeights[i] + Range(random, -.58f, .58f);
                float halfSize = Range(random, 4.18f, 4.48f);
                dividers[i] = new BloomDivider(x, y - halfSize, y + halfSize);
            }
            return dividers;
        }

        private float[] DividerEdges()
        {
            var edges = new float[Dividers.Length];
            for (int i = 0; i < edges.Length; i++)
                edges[i] = Dividers[i].X;
            return edges;
        }

        private (float Left, float Right) AreaBounds(int area)
        {
            float left = area == 0 ? Left : AreaEdges[area - 1];
            float right = area == AreaEdges.Length ? Right : AreaEdges[area];
            return (left, right);
        }

        private void GenerateRooms(System.Random random)
        {
            var anchors = new List<Vector2>(48);
            CacheSites = Kind == BloomStopKind.Warden ? System.Array.Empty<Vector2>() : new Vector2[AreaCount * 2];
            SupplySites = Kind == BloomStopKind.Warden ? System.Array.Empty<Vector2>() : new Vector2[AreaCount];
            for (int area = 0; area < AreaCount; area++)
            {
                var (left, right) = AreaBounds(area);
                Vector2[,] routes = GenerateRoutes(random, left, right, area);
                int columns = routes.GetLength(1);
                if (area == 0)
                    anchors.Add(routes[0, 1]);

                for (int row = 0; row < routes.GetLength(0); row++)
                for (int column = 0; column < columns; column++)
                {
                    if (area != 0 || row != 0 || column != 1)
                        anchors.Add(routes[row, column]);
                }

                int forkColumn = random.Next(columns - 1);
                int lowerRoute = (area + (int)Kind) % 2;
                Vector2 fork = Vector2.Lerp(routes[lowerRoute, forkColumn], routes[lowerRoute + 1, forkColumn + 1],
                    Range(random, .39f, .61f));
                anchors.Add(fork);

                if (CacheSites.Length > 0)
                {
                    float lowerX = Mathf.Lerp(left, right, Range(random, .29f, .43f));
                    float upperX = Mathf.Lerp(left, right, Range(random, .58f, .72f));
                    float lowerY = routes[0, 1].y - Range(random, 1.38f, 2.16f);
                    float upperY = routes[2, columns - 2].y - Range(random, 2.3f, 3.55f);
                    CacheSites[area] = new Vector2(lowerX, lowerY);
                    CacheSites[AreaCount + area] = new Vector2(upperX, upperY);
                    SupplySites[area] = new Vector2(Mathf.Lerp(left, right, Range(random, .20f, .23f)),
                        (lowerY + upperY) * .5f);
                }
            }

            foreach (BloomDivider divider in Dividers)
            {
                float passageY = (divider.GapLow + divider.GapHigh) * .5f + .68f;
                float offset = Range(random, 2.85f, 3.36f);
                AddGateAnchor(anchors, new Vector2(divider.X - offset, passageY));
                AddGateAnchor(anchors, new Vector2(divider.X + offset, passageY));
            }

            Anchors = anchors.ToArray();
        }

        private void SeparateSuppliesFromGrips(System.Random random)
        {
            const float clearance = 3.2f * 3.2f;
            for (int area = 0; area < SupplySites.Length; area++)
            {
                var (left, right) = AreaBounds(area);
                Vector2 lowerCache = CacheSites[area];
                Vector2 upperCache = CacheSites[AreaCount + area];
                float bestGap = NearestRoomGrip(SupplySites[area], left, right);

                for (int attempt = 0; attempt < 32; attempt++)
                {
                    var candidate = new Vector2(Range(random, left + 3.3f, right - 3.3f), Range(random, 5.5f, 16.5f));
                    if ((candidate - lowerCache).sqrMagnitude < clearance ||
                        (candidate - upperCache).sqrMagnitude < clearance ||
                        (candidate - Spawn).sqrMagnitude < clearance ||
                        (candidate - Exit).sqrMagnitude < clearance)
                        continue;

                    float gap = NearestRoomGrip(candidate, left, right);
                    if (gap <= bestGap || gap > 7f * 7f)
                        continue;
                    SupplySites[area] = candidate;
                    bestGap = gap;
                }
            }
        }

        private float NearestRoomGrip(Vector2 point, float left, float right)
        {
            float nearest = float.PositiveInfinity;
            foreach (Vector2 anchor in Anchors)
            {
                if (anchor.x > left && anchor.x < right)
                    nearest = Mathf.Min(nearest, (anchor - point).sqrMagnitude);
            }
            return nearest;
        }

        private Vector2[,] GenerateRoutes(System.Random random, float left, float right, int area)
        {
            int columns = Mathf.Max(3, Mathf.RoundToInt((right - left - 6.2f) / 6.85f) + 1);
            var routes = new Vector2[3, columns];
            float variationPhase = Range(random, 0f, Mathf.PI * 2f);
            float cadencePhase = Range(random, 0f, Mathf.PI * 2f);
            for (int column = 0; column < columns; column++)
            {
                float roomProgress = column / (float)(columns - 1);
                float progress = Mathf.InverseLerp(Left, Right, Mathf.Lerp(left, right, roomProgress));
                float localProfile = ((area + 1) % 2 == 0 ? 1f : -1f) * Mathf.Cos(roomProgress * Mathf.PI);
                float profile = RouteHeight(progress, column + area) * .69f + localProfile * .31f;
                float cadence = Mathf.Sin(column * .84f + cadencePhase) * .74f + Range(random, -.27f, .27f);
                float x = Mathf.Lerp(left + 3.1f, right - 3.1f, roomProgress) + cadence;
                float variation = Mathf.Sin(roomProgress * 2f * Mathf.PI + variationPhase);
                float lean = Kind == BloomStopKind.Switchyard
                    ? profile * .72f
                    : Mathf.Sin(roomProgress * Mathf.PI + cadencePhase) * .45f;
                float low = Mathf.Clamp(6.35f + profile * 1.35f + variation * .42f + Range(random, -.28f, .28f), 4.65f, 8.05f);
                float middle = Mathf.Clamp(12.45f + profile * 2.25f + variation * .62f + Range(random, -.36f, .36f),
                    low + 3.35f, low + 7.45f);
                float high = Mathf.Clamp(18.75f + profile * 2.65f + variation * .57f + Range(random, -.35f, .35f),
                    Mathf.Max(16.25f, middle + 3.35f), Mathf.Min(21.8f, middle + 7.45f));
                routes[0, column] = RoomAnchor(x + Range(random, -.36f, .36f), low, left, right);
                routes[1, column] = RoomAnchor(x + lean + Range(random, -.53f, .53f), middle, left, right);
                routes[2, column] = RoomAnchor(x + lean * 1.65f + Range(random, -.53f, .53f), high, left, right);
            }

            // Every stop opens with the same comfortable right-and-up aim cone.
            if (area == 0)
            {
                routes[0, 0].y = Mathf.Clamp(routes[0, 0].y, 5.7f, 7.15f);
                routes[0, 1] = new Vector2(Spawn.x + Range(random, 4.32f, 4.97f), Range(random, 7.17f, 7.68f));
            }
            if (area == AreaCount - 1)
                routes[0, columns - 1] = new Vector2(Right - Range(random, 2.65f, 3.1f), Range(random, 7.5f, 7.95f));
            return routes;
        }

        private static Vector2 RoomAnchor(float x, float y, float left, float right)
        {
            return new Vector2(Mathf.Clamp(x, left + 2.35f, right - 2.35f), y);
        }

        private float RouteHeight(float progress, int column)
        {
            return Kind switch
            {
                BloomStopKind.Spillway => Mathf.Abs(2f * progress - 1f) * 2f - 1f,
                BloomStopKind.Switchyard => column % 2 == 0 ? .83f : -.83f,
                BloomStopKind.Reservoir => 2f * Mathf.Sin(progress * Mathf.PI) - 1f,
                BloomStopKind.Warden => Mathf.Cos(progress * 4f * Mathf.PI) * .64f,
                _ => 2f * progress - 1f
            };
        }

        private static void AddGateAnchor(List<Vector2> anchors, Vector2 point)
        {
            foreach (Vector2 anchor in anchors)
                if ((point - anchor).sqrMagnitude < .85f * .85f)
                    return;
            anchors.Add(point);
        }

        private void BuildLimits()
        {
            Transform limits = paint.Group(layout, "Airspace limits");
            var lowerLeft = new Vector2(Left, Floor);
            var lowerRight = new Vector2(Right, Floor);
            var upperLeft = new Vector2(Left, Ceiling);
            var upperRight = new Vector2(Right, Ceiling);
            paint.Stroke(limits, "Ground", BloomVisualKind.Ground, lowerLeft, lowerRight, .12f, 3);
            paint.Stroke(limits, "Ceiling", BloomVisualKind.Boundary, upperLeft, upperRight, .047f, -12);
            paint.Stroke(limits, "West boundary", BloomVisualKind.Boundary, lowerLeft, upperLeft, .047f, -12);
            paint.Stroke(limits, "East boundary", BloomVisualKind.Boundary, lowerRight, upperRight, .047f, -12);
        }

        private void BuildGrips()
        {
            if (IsStreetMap) return;
            Transform grips = paint.Group(layout, "Grapple points");
            foreach (Vector2 anchor in Anchors)
                paint.Placeholder(grips, "Grip", BloomVisualKind.Grip, anchor, Vector2.one * .48f, 18);
        }

        private void BuildDividers()
        {
            if (Dividers.Length == 0)
                return;

            Transform barriers = paint.Group(layout, "Dividers");
            foreach (BloomDivider divider in Dividers)
            {
                var lower = new Vector2(divider.X, divider.GapLow);
                var upper = new Vector2(divider.X, divider.GapHigh);
                paint.Stroke(barriers, "Lower wall", BloomVisualKind.Divider, new Vector2(divider.X, Floor), lower, .075f, 6);
                paint.Stroke(barriers, "Upper wall", BloomVisualKind.Divider, upper, new Vector2(divider.X, Ceiling), .075f, 6);
            }
        }

        private void BuildExit()
        {
            Transform station = paint.Group(layout, "Extraction point");
            station.localPosition = Exit;
            approach = paint.Placeholder(station, "Boarding range", BloomVisualKind.BoardingZone,
                Vector2.zero, Vector2.one * (BloomGame.ExitRange * 2f), 3);
            aircraft = paint.Placeholder(layout, "Transport", BloomVisualKind.Transport, Exit, new Vector2(1.65f, .9f), 7).transform;
        }

        private static float Range(System.Random random, float min, float max)
        {
            return Mathf.Lerp(min, max, (float)random.NextDouble());
        }
    }
}
