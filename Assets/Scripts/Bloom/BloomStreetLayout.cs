using System;
using System.Collections.Generic;
using UnityEngine;

namespace Bloom
{
    internal readonly struct BloomStreetRoad
    {
        public readonly string Name;
        public readonly Vector2[] Points;
        public readonly float Width;
        public readonly bool Primary;

        public BloomStreetRoad(string name, float width, bool primary, Vector2[] points)
        {
            Name = name;
            Points = points;
            Width = width;
            Primary = primary;
        }
    }

    internal readonly struct BloomStreetBuilding
    {
        public readonly Vector2[] Outline;
        public readonly int Style;

        public BloomStreetBuilding(Vector2[] outline, int style)
        {
            Outline = outline;
            Style = style;
        }
    }

    internal sealed class BloomStreetLayout
    {
        public float Left => -Right;
        public float Right { get; }
        public float Floor => 0f;
        public float Ceiling { get; }
        public Vector2 Spawn { get; }
        public Vector2 Exit { get; }
        public BloomStreetRoad[] Roads { get; }
        public BloomStreetBuilding[] Buildings { get; }
        public Vector2[] Lake { get; }
        public Vector2[] Hillside { get; }
        public Vector2[] Anchors { get; }
        public Vector2[] PointAnchors { get; }
        public Vector2[] SupplySites { get; }
        public Vector2[] Landmarks { get; }
        public float[] AreaEdges { get; }
        public Texture2D MapTexture { get; set; }
        public Texture2D NavigationTexture { get; set; }

        private const float StreetHookApproachRange = 8.6f;
        private readonly Footprint[] obstacles;
        private int WaterFootprintCount => Lake.Length == 0 ? 0 : 1;
        private readonly NavigationGrid[] navigation = new NavigationGrid[3];

        private readonly struct Footprint
        {
            public readonly Vector2[] Outline;
            public readonly Rect Bounds;

            public Footprint(Vector2[] outline)
            {
                Outline = outline;
                Vector2 min = outline[0];
                Vector2 max = min;
                foreach (Vector2 point in outline)
                {
                    min = Vector2.Min(min, point);
                    max = Vector2.Max(max, point);
                }
                Bounds = Rect.MinMaxRect(min.x, min.y, max.x, max.y);
            }
        }

        internal BloomStreetLayout(int seed, BloomTownDefinition definition = null)
        {
            bool hasDefinition = definition != null;
            Right = Dimension(hasDefinition ? definition.Width : BloomTownDefinition.DefaultWidth,
                BloomTownDefinition.DefaultWidth) * .5f;
            Ceiling = Dimension(hasDefinition ? definition.Height : BloomTownDefinition.DefaultHeight,
                BloomTownDefinition.DefaultHeight);
            Spawn = ClampInside(SafePoint(hasDefinition ? definition.Spawn : BloomTownDefinition.DefaultSpawn,
                BloomTownDefinition.DefaultSpawn), .42f);
            Exit = ClampInside(SafePoint(hasDefinition ? definition.Exit : BloomTownDefinition.DefaultExit,
                BloomTownDefinition.DefaultExit), .42f);

            Lake = CopyPolygon(hasDefinition ? definition.Lake : BloomTownDefinition.DefaultLake());
            Hillside = CopyPolygon(hasDefinition ? definition.Hillside : BloomTownDefinition.DefaultHillside());
            Roads = CopyRoads(hasDefinition ? definition.Roads : BloomTownDefinition.DefaultRoads());
            AreaEdges = CopyAreaEdges(hasDefinition ? definition.AreaEdges : BloomTownDefinition.DefaultAreaEdges());
            Landmarks = CopyPoints(hasDefinition ? definition.Landmarks : BloomTownDefinition.DefaultLandmarks());

            var random = new System.Random(seed);
            bool jitterLoot = !hasDefinition || definition.JitterLoot;
            SupplySites = CopyLoot(hasDefinition ? definition.SupplySites : BloomTownDefinition.DefaultSupplySites(), random, jitterLoot);

            var buildings = new List<BloomStreetBuilding>(88);
            var occupied = new List<Footprint>(89);
            // The lake precedes all roofs so air queries can stop after the terrain.
            if (Lake.Length > 0)
                occupied.Add(new Footprint(Lake));
            var fixedBuildings = hasDefinition ? definition.Buildings : BloomTownDefinition.DefaultBuildings();
            foreach (BloomTownDefinition.Building building in fixedBuildings ?? Array.Empty<BloomTownDefinition.Building>())
                AddFixedBuilding(buildings, occupied, building);

            if (!hasDefinition || definition.GenerateFrontages)
            {
                for (int i = 0; i < Roads.Length && buildings.Count < 83; i++)
                    AddFrontages(buildings, occupied, Roads[i], random);
                AddNeighborhoodLots(buildings, occupied, random);
            }

            Buildings = buildings.ToArray();
            obstacles = occupied.ToArray();
            bool generateMarkers = !hasDefinition || definition.GenerateAnchors;
            PointAnchors = generateMarkers ? Array.Empty<Vector2>() : CopyPoints(definition.CustomAnchors);
            Anchors = generateMarkers ? MakeAnchors() : PointAnchors;
        }

        private static float Dimension(float value, float fallback)
        {
            return Finite(value) ? Mathf.Max(8f, value) : fallback;
        }

        private static bool Finite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);
        private static bool Finite(Vector2 point) => Finite(point.x) && Finite(point.y);
        private static Vector2 SafePoint(Vector2 point, Vector2 fallback) => Finite(point) ? point : fallback;

        private static Vector2[] CopyPoints(Vector2[] source)
        {
            if (source == null || source.Length == 0)
                return Array.Empty<Vector2>();

            var result = new List<Vector2>(source.Length);
            foreach (Vector2 point in source)
                if (Finite(point) && (result.Count == 0 || (point - result[result.Count - 1]).sqrMagnitude > .000001f))
                    result.Add(point);
            return result.ToArray();
        }

        private static Vector2[] CopyPolygon(Vector2[] source)
        {
            Vector2[] vertices = CopyPoints(source);
            int count = vertices.Length;
            if (count > 1 && (vertices[0] - vertices[count - 1]).sqrMagnitude <= .000001f)
                Array.Resize(ref vertices, --count);
            if (count < 3)
                return Array.Empty<Vector2>();

            float signedArea = 0f;
            for (int i = 0; i < count; i++)
                signedArea += Cross(vertices[i], vertices[(i + 1) % count]);
            if (Mathf.Abs(signedArea) < .0001f)
                return Array.Empty<Vector2>();

            // Swept collision uses outward normals of clockwise outlines.
            if (signedArea > 0f)
                Array.Reverse(vertices);
            return vertices;
        }

        private static BloomStreetRoad[] CopyRoads(BloomTownDefinition.Road[] source)
        {
            if (source == null || source.Length == 0)
                return Array.Empty<BloomStreetRoad>();

            var roads = new List<BloomStreetRoad>(source.Length);
            foreach (BloomTownDefinition.Road road in source)
            {
                Vector2[] points = CopyPoints(road.Points);
                if (points.Length < 2)
                    continue;
                float width = Finite(road.Width) ? Mathf.Max(.1f, road.Width) : 2.5f;
                roads.Add(new BloomStreetRoad(road.Name ?? "", width, road.Primary, points));
            }
            return roads.ToArray();
        }

        private float[] CopyAreaEdges(float[] source)
        {
            if (source == null || source.Length == 0)
                return Array.Empty<float>();

            var edges = new List<float>(source.Length);
            foreach (float edge in source)
                if (Finite(edge) && edge > Left && edge < Right && !edges.Contains(edge))
                    edges.Add(edge);
            edges.Sort();
            return edges.ToArray();
        }

        private Vector2[] CopyLoot(BloomTownDefinition.LootSite[] source, System.Random random, bool jitterLoot)
        {
            if (source == null || source.Length == 0)
                return Array.Empty<Vector2>();

            var points = new List<Vector2>(source.Length);
            foreach (BloomTownDefinition.LootSite site in source)
            {
                if (!Finite(site.Position))
                    continue;
                float jitter = Finite(site.Jitter) ? Mathf.Max(0f, site.Jitter) : 0f;
                Vector2 offset = SeedOffset(random, jitter);
                points.Add(ClampInside(site.Position + (jitterLoot ? offset : Vector2.zero), .42f));
            }
            return points.ToArray();
        }

        public bool Walkable(Vector2 point, float radius, bool ignoreRoofs = false) =>
            Walkable(point, radius, ignoreRoofs, -1);

        private bool Walkable(Vector2 point, float radius, bool ignoreRoofs, int ignoredRoof)
        {
            if (point.x < Left + radius || point.x > Right - radius ||
                point.y < Floor + radius || point.y > Ceiling - radius)
                return false;

            int count = ignoreRoofs ? WaterFootprintCount : obstacles.Length;
            for (int i = 0; i < count; i++)
            {
                if (i != ignoredRoof && Overlaps(obstacles[i], point, radius))
                    return false;
            }
            return true;
        }

        public bool ClearPath(Vector2 start, Vector2 end, bool ignoreRoofs = false)
            => SegmentClear(start, end, 0f, ignoreRoofs);

        internal int RoofAt(Vector2 position)
        {
            for (int i = WaterFootprintCount; i < obstacles.Length; i++)
                if (Overlaps(obstacles[i], position, 0f)) return i;
            return -1;
        }

        internal bool ClearPathAboveRoof(Vector2 start, Vector2 end, int roof) =>
            SegmentClear(start, end, 0f, ignoredRoof: roof);

        internal bool TryLeaveRoof(Vector2 start, Vector2 end, int roof, out Vector2 exit)
        {
            exit = start;
            Footprint footprint = obstacles[roof];
            if (Overlaps(footprint, end, 0f)) return false;

            // A shot starting above a convex roof can begin hitting street-level targets after its first exit.
            float inside = 0f;
            float outside = 1f;
            for (int i = 0; i < 12; i++)
            {
                float middle = (inside + outside) * .5f;
                if (Overlaps(footprint, Vector2.Lerp(start, end, middle), 0f)) inside = middle;
                else outside = middle;
            }
            exit = Vector2.Lerp(start, end, outside);
            return true;
        }

        public bool TryFindHouseEdge(Vector2 start, Vector2 end, out float fraction,
            (Vector2 Center, float RadiusSquared)? ignoreWithin = null)
        {
            Vector2 motion = end - start;
            Vector2 min = Vector2.Min(start, end);
            Vector2 max = Vector2.Max(start, end);
            fraction = 1f;
            bool found = false;
            for (int index = WaterFootprintCount; index < obstacles.Length; index++)
            {
                Footprint roof = obstacles[index];
                if (max.x < roof.Bounds.xMin || min.x > roof.Bounds.xMax ||
                    max.y < roof.Bounds.yMin || min.y > roof.Bounds.yMax)
                    continue;

                Vector2[] outline = roof.Outline;
                for (int i = 0; i < outline.Length; i++)
                {
                    Vector2 first = outline[i];
                    Vector2 edge = outline[(i + 1) % outline.Length] - first;
                    float crossing = Cross(motion, edge);
                    if (Mathf.Abs(crossing) <= .0000001f) continue;

                    // A hook can approach either side of an edge when fired above a roof.
                    Vector2 offset = first - start;
                    float alongShot = Cross(offset, edge) / crossing;
                    float alongEdge = Cross(offset, motion) / crossing;
                    if (alongShot < 0f || alongShot > fraction || alongEdge < -.00001f || alongEdge > 1.00001f)
                        continue;
                    if (ignoreWithin is { } exclusion &&
                        (start + motion * alongShot - exclusion.Center).sqrMagnitude < exclusion.RadiusSquared)
                        continue;

                    fraction = alongShot;
                    found = true;
                }
            }
            return found;
        }

        public Vector2 Move(Vector2 from, Vector2 motion, float radius, bool ignoreRoofs = false)
        {
            Vector2 point = ClampInside(from, radius);
            for (int attempt = 0; attempt < 3 && motion.sqrMagnitude > 1e-9f; attempt++)
            {
                float time = 1f;
                Vector2 normal = Vector2.zero;
                Sweep(point, motion, radius, ignoreRoofs, ref time, ref normal);
                if (normal == Vector2.zero)
                    return ClampInside(point + motion, radius);

                point += motion * time + normal * .0015f;
                motion *= 1f - time;
                motion -= normal * Mathf.Min(0f, Vector2.Dot(motion, normal));
            }
            return ClampInside(point, radius);
        }

        public Vector2 RoofExit(Vector2 position, float radius)
        {
            if (Walkable(position, radius) || !Walkable(position, radius, ignoreRoofs: true))
                return position;

            Vector2 exit = position;
            float closest = float.PositiveInfinity;
            float clearance = radius + .025f;
            for (int i = WaterFootprintCount; i < obstacles.Length; i++)
            {
                Footprint roof = obstacles[i];
                if (!Overlaps(roof, position, radius))
                    continue;

                Vector2[] outline = roof.Outline;
                for (int edgeIndex = 0; edgeIndex < outline.Length; edgeIndex++)
                {
                    Vector2 vertex = outline[edgeIndex];
                    Vector2 edge = outline[(edgeIndex + 1) % outline.Length] - vertex;
                    Vector2 previousEdge = vertex - outline[(edgeIndex + outline.Length - 1) % outline.Length];
                    Vector2 normal = Outside(edge);
                    Vector2 previousNormal = Outside(previousEdge);

                    float along = Mathf.Clamp01(Vector2.Dot(position - vertex, edge) / edge.sqrMagnitude);
                    Vector2 faceExit = vertex + edge * along + normal * clearance;
                    ConsiderLanding(position, faceExit, radius, ref exit, ref closest);

                    Vector2 radial = (position - vertex).normalized;
                    if (Vector2.Dot(radial, normal) >= 0f && Vector2.Dot(radial, previousNormal) >= 0f)
                        ConsiderLanding(position, vertex + radial * clearance, radius, ref exit, ref closest);
                    Vector2 corner = vertex + (normal + previousNormal).normalized * clearance;
                    ConsiderLanding(position, corner, radius, ref exit, ref closest);
                }
            }

            // A wide actor in a tight alley can block every face projection; look for the nearest space around it.
            for (float reach = .5f; float.IsPositiveInfinity(closest) && reach <= 7f; reach += .5f)
            {
                for (int direction = 0; direction < 16; direction++)
                {
                    float angle = direction * (Mathf.PI / 8f);
                    Vector2 candidate = position + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * reach;
                    ConsiderLanding(position, candidate, radius, ref exit, ref closest);
                }
            }
            return exit;
        }

        public Vector2 NextWaypoint(Vector2 from, Vector2 destination, float radius)
        {
            destination = ClampInside(destination, radius);
            if (SegmentClear(from, destination, radius))
                return destination;

            int profile = radius <= .45f ? 0 : radius <= .92f ? 1 : 2;
            var grid = navigation[profile] ??= new NavigationGrid(this, profile == 0 ? .45f : profile == 1 ? .92f : 1.7f);
            int goal = grid.NearestNode(destination, radius, Walkable(destination, radius));
            int start = grid.NearestNode(from, radius, true);
            if (goal < 0 || start < 0)
                return from;

            grid.RouteTo(goal);
            int next = grid.Next(start);
            if (next < 0)
                return from;
            Vector2 step = grid.Position(next);
            return SegmentClear(from, step, radius) ? step : grid.Position(start);
        }

        private Vector2 ClampInside(Vector2 point, float radius)
        {
            return new Vector2(Mathf.Clamp(point.x, Left + radius, Right - radius),
                Mathf.Clamp(point.y, Floor + radius, Ceiling - radius));
        }

        private void ConsiderLanding(Vector2 from, Vector2 candidate, float radius, ref Vector2 exit, ref float closest)
        {
            float distance = (candidate - from).sqrMagnitude;
            if (distance >= closest || !Walkable(candidate, radius) || !SegmentClear(from, candidate, radius, ignoreRoofs: true))
                return;
            exit = candidate;
            closest = distance;
        }

        private static bool Overlaps(Footprint obstacle, Vector2 point, float radius)
        {
            return point.x >= obstacle.Bounds.xMin - radius && point.x <= obstacle.Bounds.xMax + radius &&
                point.y >= obstacle.Bounds.yMin - radius && point.y <= obstacle.Bounds.yMax + radius &&
                NearPoint(obstacle.Outline, point, radius);
        }

        private bool SegmentClear(Vector2 start, Vector2 end, float radius, bool ignoreRoofs = false, int ignoredRoof = -1)
        {
            if (!Walkable(start, radius, ignoreRoofs, ignoredRoof) || !Walkable(end, radius, ignoreRoofs, ignoredRoof))
                return false;

            float time = 1f;
            Vector2 normal = Vector2.zero;
            Sweep(start, end - start, radius, ignoreRoofs, ref time, ref normal, ignoredRoof);
            return normal == Vector2.zero;
        }

        private void Sweep(Vector2 point, Vector2 motion, float radius, bool ignoreRoofs, ref float time,
            ref Vector2 normal, int ignoredRoof = -1)
        {
            if (motion.x < -.00001f) CheckSweep((Left + radius - point.x) / motion.x, Vector2.right, ref time, ref normal);
            if (motion.x > .00001f) CheckSweep((Right - radius - point.x) / motion.x, Vector2.left, ref time, ref normal);
            if (motion.y < -.00001f) CheckSweep((Floor + radius - point.y) / motion.y, Vector2.up, ref time, ref normal);
            if (motion.y > .00001f) CheckSweep((Ceiling - radius - point.y) / motion.y, Vector2.down, ref time, ref normal);

            Vector2 min = Vector2.Min(point, point + motion) - Vector2.one * radius;
            Vector2 max = Vector2.Max(point, point + motion) + Vector2.one * radius;
            int count = ignoreRoofs ? WaterFootprintCount : obstacles.Length;
            for (int obstacleIndex = 0; obstacleIndex < count; obstacleIndex++)
            {
                if (obstacleIndex == ignoredRoof) continue;
                Footprint obstacle = obstacles[obstacleIndex];
                if (max.x < obstacle.Bounds.xMin || min.x > obstacle.Bounds.xMax ||
                    max.y < obstacle.Bounds.yMin || min.y > obstacle.Bounds.yMax)
                    continue;

                Vector2[] outline = obstacle.Outline;
                for (int i = 0; i < outline.Length; i++)
                {
                    Vector2 a = outline[i];
                    Vector2 edge = outline[(i + 1) % outline.Length] - a;
                    Vector2 outward = Outside(edge);
                    float speed = Vector2.Dot(motion, outward);
                    float side = Vector2.Dot(point - a, outward);
                    if (speed < -.00001f && side >= radius - .0001f)
                    {
                        float crossing = (radius - side) / speed;
                        if (crossing >= -.0001f && crossing <= time)
                        {
                            float along = Vector2.Dot(point + motion * crossing - a, edge);
                            if (along >= 0f && along <= edge.sqrMagnitude)
                                CheckSweep(crossing, outward, ref time, ref normal);
                        }
                    }

                    if (radius > 0f)
                        SweepCorner(point - a, motion, radius, ref time, ref normal);
                }
            }
        }

        private static Vector2 Outside(Vector2 edge) => new Vector2(-edge.y, edge.x).normalized;

        private static void SweepCorner(Vector2 offset, Vector2 motion, float radius, ref float time, ref Vector2 normal)
        {
            float approach = Vector2.Dot(offset, motion);
            if (approach >= 0f)
                return;
            float speedSquared = motion.sqrMagnitude;
            float discriminant = approach * approach - speedSquared * (offset.sqrMagnitude - radius * radius);
            if (discriminant <= 0f || speedSquared < 1e-9f)
                return;
            float crossing = (-approach - Mathf.Sqrt(discriminant)) / speedSquared;
            if (crossing >= -.0001f && crossing <= time)
                CheckSweep(crossing, (offset + motion * crossing).normalized, ref time, ref normal);
        }

        private static void CheckSweep(float crossing, Vector2 candidate, ref float time, ref Vector2 normal)
        {
            if (crossing < -.0001f || crossing > time)
                return;
            time = Mathf.Max(0f, crossing);
            normal = candidate;
        }

        private void AddFrontages(List<BloomStreetBuilding> buildings, List<Footprint> occupied,
            BloomStreetRoad road, System.Random random)
        {
            float distance = 0f;
            for (int i = 1; i < road.Points.Length; i++)
                distance += Vector2.Distance(road.Points[i - 1], road.Points[i]);

            float spacing = road.Primary ? 6.15f : 6.30f;
            for (int side = -1; side <= 1; side += 2)
            {
                for (float along = Range(random, 3.15f, 5.05f); along < distance - 1.5f && buildings.Count < 83;
                     along += spacing + Range(random, -.86f, .86f))
                {
                    Vector2 position = PointAlong(road.Points, along, out Vector2 tangent);
                    var normal = new Vector2(-tangent.y, tangent.x);
                    float depth = Range(random, 2.55f, 4.05f);
                    float breadth = Range(random, 2.85f, road.Name == "Sunset" ? 5.15f : 4.4f);
                    float setback = road.Width * .5f + depth * .5f + Range(random, 1.05f, 2.05f);
                    position += normal * (side * setback);
                    float angle = Mathf.Atan2(tangent.y, tangent.x) + Range(random, -.065f, .065f);
                    int style = road.Name == "Sunset" ? random.Next(2) : random.Next(2, 4);
                    AddBuilding(buildings, occupied, position, new Vector2(breadth, depth), angle, style);
                }
            }
        }

        private void AddNeighborhoodLots(List<BloomStreetBuilding> buildings, List<Footprint> occupied,
            System.Random random)
        {
            for (float y = 3.2f; y < Ceiling - 1.7f; y += 3.35f)
            {
                float columnOffset = Range(random, -.85f, .85f);
                for (float x = Left + 2.5f + columnOffset; x < Right - 1.6f; x += 3.60f)
                {
                    Vector2 position = new Vector2(x, y) + SeedOffset(random, .62f);
                    float blockAngle = y > 42f ? (x < -13f ? -.10f : .15f) : (x < -8f ? -.19f : .08f);
                    int style = Mathf.Abs(y - 28.5f) < 5f ? random.Next(2) : random.Next(2, 4);
                    AddBuilding(buildings, occupied, position,
                        new Vector2(Range(random, 1.42f, 2.72f), Range(random, 1.52f, 2.76f)),
                        blockAngle + Range(random, -.1f, .1f), style, .94f, .44f);
                }
            }
        }

        private void AddBuilding(List<BloomStreetBuilding> buildings, List<Footprint> occupied,
            Vector2 center, Vector2 size, float angle, int style, float buildingClearance = 1.3f, float roadClearance = .54f)
        {
            Vector2[] outline = BuildingOutline(center, size, angle);
            var building = new Footprint(outline);
            if (building.Bounds.xMin < Left + .8f || building.Bounds.xMax > Right - .8f ||
                building.Bounds.yMin < Floor + .76f || building.Bounds.yMax > Ceiling - .8f ||
                Contains(Hillside, center) || NearPoint(outline, Spawn, 1.85f) || NearPoint(outline, Exit, 2.1f))
                return;

            foreach (Vector2 supply in SupplySites)
                if (NearPoint(outline, supply, 1.62f)) return;

            foreach (Footprint other in occupied)
            {
                if (building.Bounds.xMax + buildingClearance < other.Bounds.xMin ||
                    building.Bounds.xMin - buildingClearance > other.Bounds.xMax ||
                    building.Bounds.yMax + buildingClearance < other.Bounds.yMin ||
                    building.Bounds.yMin - buildingClearance > other.Bounds.yMax)
                    continue;
                if (OutlinesNear(outline, other.Outline, buildingClearance))
                    return;
            }

            foreach (BloomStreetRoad road in Roads)
            {
                float padding = road.Width * .5f + roadClearance;
                for (int i = 1; i < road.Points.Length; i++)
                {
                    Vector2 a = road.Points[i - 1];
                    Vector2 b = road.Points[i];
                    if (Mathf.Max(a.x, b.x) + padding < building.Bounds.xMin ||
                        Mathf.Min(a.x, b.x) - padding > building.Bounds.xMax ||
                        Mathf.Max(a.y, b.y) + padding < building.Bounds.yMin ||
                        Mathf.Min(a.y, b.y) - padding > building.Bounds.yMax)
                        continue;
                    for (int j = 0; j < outline.Length; j++)
                        if (SegmentDistance(a, b, outline[j], outline[(j + 1) % outline.Length]) < padding * padding)
                            return;
                }
            }

            buildings.Add(new BloomStreetBuilding(outline, style));
            occupied.Add(building);
        }

        private void AddFixedBuilding(List<BloomStreetBuilding> buildings, List<Footprint> occupied,
            BloomTownDefinition.Building input)
        {
            if (!Finite(input.Center) || !Finite(input.Size) || !Finite(input.Rotation)
                || input.Size.x <= .05f || input.Size.y <= .05f)
                return;

            Vector2[] outline = BuildingOutline(input.Center, input.Size, input.Rotation * Mathf.Deg2Rad);
            var footprint = new Footprint(outline);
            if (footprint.Bounds.xMax <= Left || footprint.Bounds.xMin >= Right
                || footprint.Bounds.yMax <= Floor || footprint.Bounds.yMin >= Ceiling)
                return;

            buildings.Add(new BloomStreetBuilding(outline, Mathf.Clamp(input.Style, 0, 3)));
            occupied.Add(footprint);
        }

        private static Vector2[] BuildingOutline(Vector2 center, Vector2 size, float angle)
        {
            var along = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * (size.x * .5f);
            var across = new Vector2(-Mathf.Sin(angle), Mathf.Cos(angle)) * (size.y * .5f);
            return new[] { center - along - across, center - along + across,
                center + along + across, center + along - across };
        }

        private Vector2[] MakeAnchors()
        {
            var anchors = new Vector2[Buildings.Length];
            int openingBuilding = -1;
            Vector2 openingHook = Vector2.zero;
            float openingDistance = 9.75f * 9.75f;

            for (int buildingIndex = 0; buildingIndex < Buildings.Length; buildingIndex++)
            {
                Vector2[] outline = Buildings[buildingIndex].Outline;
                Vector2 center = (outline[0] + outline[2]) * .5f;
                Vector2 preferred = center;
                Vector2 adjacent = center;
                for (int edgeIndex = 0; edgeIndex < outline.Length; edgeIndex++)
                {
                    Vector2 vertex = outline[edgeIndex];
                    Vector2 edge = outline[(edgeIndex + 1) % outline.Length] - vertex;
                    Vector2 outward = Outside(edge);
                    for (int sample = 0; sample < 3; sample++)
                    {
                        float fraction = sample == 0 ? .5f : sample == 1 ? .3f : .7f;
                        Vector2 facade = vertex + edge * fraction;
                        Vector2 hook = facade + outward * .135f;
                        bool wideApproach = Walkable(facade + outward * .95f, .42f)
                            && ClearPath(facade + outward * .95f, hook);
                        bool streetApproach = wideApproach && HasStreetApproach(hook);
                        if (streetApproach && preferred == center)
                            preferred = hook;
                        if (adjacent == center && (wideApproach ||
                            Walkable(facade + outward * .50f, .42f) && ClearPath(facade + outward * .50f, hook)))
                            adjacent = hook;

                        float distance = (hook - Spawn).sqrMagnitude;
                        if (sample == 0 && streetApproach && distance < openingDistance && ClearPath(Spawn, hook))
                        {
                            openingDistance = distance;
                            openingBuilding = buildingIndex;
                            openingHook = hook;
                        }
                    }
                }

                if (preferred != center)
                    anchors[buildingIndex] = preferred;
                else if (adjacent != center)
                    anchors[buildingIndex] = adjacent;
                else
                    anchors[buildingIndex] = RoofExit(center, .42f);
            }

            if (openingBuilding > 0)
                anchors[openingBuilding] = anchors[0];
            if (openingBuilding >= 0)
                anchors[0] = openingHook;
            return anchors;
        }

        private bool HasStreetApproach(Vector2 hook)
        {
            foreach (BloomStreetRoad road in Roads)
            {
                for (int i = 1; i < road.Points.Length; i++)
                {
                    Vector2 start = road.Points[i - 1];
                    Vector2 segment = road.Points[i] - start;
                    float fraction = Mathf.Clamp01(Vector2.Dot(hook - start, segment) / segment.sqrMagnitude);
                    Vector2 approach = start + segment * fraction;
                    float distance = (hook - approach).sqrMagnitude;
                    if (distance < 1.25f * 1.25f || !CanSeeStreetHook(approach, hook))
                        continue;

                    // Two clear points leave room to aim while moving along the street.
                    float step = .7f / segment.magnitude;
                    Vector2 offset = segment * step;
                    if (fraction + step <= 1f && CanSeeStreetHook(approach + offset, hook)
                        || fraction >= step && CanSeeStreetHook(approach - offset, hook))
                        return true;
                }
            }
            return false;
        }

        private bool CanSeeStreetHook(Vector2 from, Vector2 hook)
        {
            return (hook - from).sqrMagnitude <= StreetHookApproachRange * StreetHookApproachRange
                && Walkable(from, .42f) && ClearPath(from, hook);
        }

        private static Vector2 PointAlong(Vector2[] line, float distance, out Vector2 tangent)
        {
            for (int i = 1; i < line.Length; i++)
            {
                Vector2 delta = line[i] - line[i - 1];
                float length = delta.magnitude;
                if (distance <= length)
                {
                    tangent = delta / length;
                    return line[i - 1] + tangent * distance;
                }
                distance -= length;
            }
            tangent = (line[line.Length - 1] - line[line.Length - 2]).normalized;
            return line[line.Length - 1];
        }

        private static bool OutlinesNear(Vector2[] first, Vector2[] second, float clearance)
        {
            if (Contains(first, second[0]) || Contains(second, first[0]))
                return true;
            for (int i = 0; i < first.Length; i++)
            for (int j = 0; j < second.Length; j++)
                if (SegmentDistance(first[i], first[(i + 1) % first.Length], second[j],
                    second[(j + 1) % second.Length]) < clearance * clearance)
                    return true;
            return false;
        }

        private static bool NearPoint(Vector2[] outline, Vector2 point, float radius)
            => Contains(outline, point) || EdgeDistance(outline, point) < radius * radius;

        private static bool Contains(Vector2[] outline, Vector2 point)
        {
            bool inside = false;
            for (int i = 0, j = outline.Length - 1; i < outline.Length; j = i++)
            {
                Vector2 a = outline[i];
                Vector2 b = outline[j];
                if ((a.y > point.y) != (b.y > point.y) &&
                    point.x < (b.x - a.x) * (point.y - a.y) / (b.y - a.y) + a.x)
                    inside = !inside;
            }
            return inside;
        }

        private static float EdgeDistance(Vector2[] outline, Vector2 point)
        {
            float distance = float.PositiveInfinity;
            for (int i = 0; i < outline.Length; i++)
                distance = Mathf.Min(distance, PointDistance(point, outline[i], outline[(i + 1) % outline.Length]));
            return distance;
        }

        private static float PointDistance(Vector2 point, Vector2 a, Vector2 b)
        {
            Vector2 segment = b - a;
            float projection = Mathf.Clamp01(Vector2.Dot(point - a, segment) / segment.sqrMagnitude);
            return (point - a - segment * projection).sqrMagnitude;
        }

        private static float SegmentDistance(Vector2 a, Vector2 b, Vector2 c, Vector2 d)
        {
            Vector2 first = b - a;
            Vector2 second = d - c;
            float cross = Cross(first, second);
            if (Mathf.Abs(cross) > .00001f)
            {
                Vector2 between = c - a;
                float along = Cross(between, second) / cross;
                float other = Cross(between, first) / cross;
                if (along >= 0f && along <= 1f && other >= 0f && other <= 1f) return 0f;
            }
            return Mathf.Min(Mathf.Min(PointDistance(a, c, d), PointDistance(b, c, d)),
                Mathf.Min(PointDistance(c, a, b), PointDistance(d, a, b)));
        }

        private static float Cross(Vector2 a, Vector2 b) => a.x * b.y - a.y * b.x;

        private static Vector2 SeedOffset(System.Random random, float reach)
            => new Vector2(Range(random, -reach, reach), Range(random, -reach, reach));

        private static float Range(System.Random random, float from, float to)
            => Mathf.Lerp(from, to, (float)random.NextDouble());

        private sealed class NavigationGrid
        {
            private const float Step = 1.65f;
            private static readonly int[] Across = { 1, -1, 0, 0, 1, -1, 1, -1 };
            private static readonly int[] Along = { 0, 0, 1, -1, 1, 1, -1, -1 };
            private readonly BloomStreetLayout street;
            private readonly int columns;
            private readonly int rows;
            private readonly bool[] walkable;
            private readonly byte[] links;
            private readonly int[] distance;
            private readonly int[] queue;
            private int target = -1;
            private readonly Vector2 origin;

            public NavigationGrid(BloomStreetLayout street, float radius)
            {
                this.street = street;
                origin = new Vector2(street.Left + radius + .08f, street.Floor + radius + .08f);
                columns = 1 + (int)((street.Right - radius - origin.x) / Step);
                rows = 1 + (int)((street.Ceiling - radius - origin.y) / Step);

                int count = columns * rows;
                walkable = new bool[count];
                links = new byte[count];
                distance = new int[count];
                queue = new int[count];
                for (int i = 0; i < count; i++)
                    walkable[i] = street.Walkable(Position(i), radius);
                for (int i = 0; i < count; i++)
                {
                    if (!walkable[i]) continue;
                    for (int d = 0; d < Across.Length; d++)
                    {
                        int next = Neighbor(i, d);
                        if (next >= 0 && walkable[next] && street.SegmentClear(Position(i), Position(next), radius))
                            links[i] |= (byte)(1 << d);
                    }
                }
            }

            public Vector2 Position(int index) => origin + new Vector2(index % columns, index / columns) * Step;

            public int NearestNode(Vector2 point, float radius, bool requirePath)
            {
                int x = Mathf.Clamp(Mathf.RoundToInt((point.x - origin.x) / Step), 0, columns - 1);
                int y = Mathf.Clamp(Mathf.RoundToInt((point.y - origin.y) / Step), 0, rows - 1);
                int result = -1;
                float best = float.PositiveInfinity;
                for (int ring = 1; result < 0 && ring <= 7; ring += 2)
                {
                    for (int cy = Mathf.Max(0, y - ring); cy <= Mathf.Min(rows - 1, y + ring); cy++)
                    for (int cx = Mathf.Max(0, x - ring); cx <= Mathf.Min(columns - 1, x + ring); cx++)
                    {
                        int index = cy * columns + cx;
                        if (!walkable[index]) continue;
                        Vector2 candidate = Position(index);
                        float gap = (point - candidate).sqrMagnitude;
                        if (gap >= best || (requirePath && !street.SegmentClear(point, candidate, radius))) continue;
                        result = index;
                        best = gap;
                    }
                }
                return result;
            }

            public void RouteTo(int destination)
            {
                if (target == destination)
                    return;
                target = destination;
                for (int i = 0; i < distance.Length; i++) distance[i] = int.MaxValue;
                queue[0] = destination;
                distance[destination] = 0;
                int length = 1;
                for (int i = 0; i < length; i++)
                {
                    int current = queue[i];
                    for (int d = 0; d < Across.Length; d++)
                    {
                        if ((links[current] & 1 << d) == 0) continue;
                        int adj = Neighbor(current, d);
                        if (distance[adj] != int.MaxValue) continue;
                        distance[adj] = distance[current] + 1;
                        queue[length++] = adj;
                    }
                }
            }

            public int Next(int start)
            {
                int nearest = distance[start];
                if (nearest == int.MaxValue)
                    return -1;

                int best = start;
                for (int d = 0; d < Across.Length; d++)
                {
                    if ((links[start] & 1 << d) == 0) continue;
                    int next = Neighbor(start, d);
                    if (distance[next] >= nearest) continue;
                    nearest = distance[next];
                    best = next;
                }
                return best;
            }

            private int Neighbor(int index, int direction)
            {
                int x = index % columns + Across[direction];
                int y = index / columns + Along[direction];
                return x < 0 || x >= columns || y < 0 || y >= rows ? -1 : y * columns + x;
            }
        }
    }
}
