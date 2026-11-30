using System;
using UnityEngine;

namespace Bloom
{
    [CreateAssetMenu(menuName = "Bloom/Town Definition", fileName = "Crosswind")]
    public sealed class BloomTownDefinition : ScriptableObject
    {
        public const string AssetPath = "Assets/Crosswind.asset";

        [Serializable]
        public struct Road
        {
            public string Name;
            [Min(.1f)] public float Width;
            public bool Primary;
            public Vector2[] Points;

            public Road(string name, float width, bool primary, Vector2[] points)
            {
                Name = name;
                Width = width;
                Primary = primary;
                Points = points;
            }
        }

        [Serializable]
        public struct Building
        {
            public Vector2 Center;
            public Vector2 Size;
            public float Rotation;
            [Range(0, 3)] public int Style;

            public Building(Vector2 center, Vector2 size, float rotation, int style)
            {
                Center = center;
                Size = size;
                Rotation = rotation;
                Style = style;
            }
        }

        [Serializable]
        public struct LootSite
        {
            public Vector2 Position;
            [Min(0f)] public float Jitter;

            public LootSite(Vector2 position, float jitter = 0f)
            {
                Position = position;
                Jitter = jitter;
            }
        }

        [Header("Town bounds")]
        [Min(8f)] public float Width = DefaultWidth;
        [Min(8f)] public float Height = DefaultHeight;
        public Vector2 Spawn = DefaultSpawn;
        public Vector2 Exit = DefaultExit;

        [Header("Street layout")]
        public Road[] Roads = DefaultRoads();
        public Vector2[] Lake = DefaultLake();
        public Vector2[] Hillside = DefaultHillside();
        public float[] AreaEdges = DefaultAreaEdges();
        public Vector2[] Landmarks = DefaultLandmarks();

        [Header("Buildings and grapple guides")]
        public Building[] Buildings = DefaultBuildings();
        public bool GenerateFrontages = true;
        [Tooltip("Show suggested aim points on houses. House edges remain attachable either way.")]
        public bool GenerateAnchors = true;
        [Tooltip("Extra point anchors used when generated guides are off.")]
        public Vector2[] CustomAnchors = Array.Empty<Vector2>();

        [Header("Scavenging")]
        public LootSite[] FuelSites = DefaultFuelSites();
        public LootSite[] SupplySites = DefaultSupplySites();
        public bool JitterLoot = true;

        internal const float DefaultWidth = 80f;
        internal const float DefaultHeight = 68f;
        internal const int ShotgunSupplyIndex = 5;
        internal static readonly Vector2 DefaultSpawn = new Vector2(-8.1f, 37f);
        internal static readonly Vector2 DefaultExit = new Vector2(32.65f, 26f);

        internal static Road[] DefaultRoads() => new[]
        {
            MakeRoad("Sunset", 4.85f, true, (-40,30.3f), (-32,29.3f), (-26,26.1f), (-20.7f,25.6f),
                (-14.2f,28.4f), (-9,31.9f), (-5,34), (3.3f,32.05f), (12.2f,29.4f), (24.25f,27.45f), (40,25.4f)),
            MakeRoad("Laurel", 4.36f, true, (-13,68), (-11.8f,60), (-8.15f,49.4f), (-5.75f,42.8f), (-5,34),
                (-7.65f,27.15f), (-10.85f,20.2f), (-12.6f,11.4f), (-13.4f,0)),
            MakeRoad("Bend", 3.68f, true, (-9,68), (-11.8f,60), (-14.93f,47.5f), (-18.6f,35), (-20.7f,25.6f),
                (-23.95f,10), (-25.95f,0)),
            MakeRoad("Olive", 2.55f, false, (-40,54.9f), (-31.8f,53.9f), (-23,52.05f), (-15.8f,51.6f),
                (-8.8f,50.6f), (2.35f,52.6f), (12,55.4f), (20.55f,58.7f)),
            MakeRoad("Fountain", 2.52f, false, (-40,44.25f), (-30.95f,43.85f), (-23,44.06f), (-15.8f,44.02f),
                (-5.75f,42.8f), (2,43.3f), (12.2f,46.3f), (20,49.05f), (29.15f,46.2f), (40,41.55f)),
            MakeRoad("Foothill", 2.30f, false, (-40,62.6f), (-32,61.9f), (-22.5f,60.05f), (-11.8f,60),
                (.7f,61.8f), (10.1f,64.65f), (19.4f,66.45f)),
            MakeRoad("Haven", 2.50f, false, (-33,68), (-31.94f,58), (-31.75f,53.9f), (-30.95f,43.85f),
                (-31.6f,35.3f), (-32,29.3f), (-30.15f,16.4f), (-30.4f,0)),
            MakeRoad("Pine", 2.30f, false, (-23.9f,68), (-22.55f,60.1f), (-23,52.05f), (-23,44.06f),
                (-22.85f,36.4f), (-24.5f,27), (-24.5f,21.4f), (-22.65f,17.1f)),
            MakeRoad("Paloma", 2.70f, false, (5,68), (4.1f,62.83f), (4.25f,53.1f), (5.1f,47.95f),
                (5.45f,39.25f), (5.1f,31.25f), (10.06f,24.35f), (13.5f,20.2f), (15.8f,12), (16.03f,0)),
            MakeRoad("Vista", 2.60f, false, (17,68), (16.5f,61.2f), (15.95f,56.8f), (15.8f,47.65f),
                (15.15f,39), (14.25f,29.05f), (17.4f,23.25f), (21.45f,19.2f), (26.6f,12.2f), (28.5f,0)),
            MakeRoad("Hill Terrace", 2.30f, false, (20.55f,58.7f), (27.3f,55.55f), (32.1f,50.2f),
                (35.25f,46.0f), (40,45.4f)),
            MakeRoad("Parkside", 2.59f, false, (-40,15.5f), (-30.15f,16.4f), (-22.65f,17.1f), (-13.9f,17.9f),
                (-10.45f,17.8f), (-4.55f,15.45f), (-2.0f,8.2f), (-1.75f,0)),
            MakeRoad("Shore", 2.72f, false, (-9.37f,23.4f), (.1f,24.85f), (5.6f,25.3f), (11.8f,23.14f),
                (17.2f,19.5f), (24.95f,15.65f), (34.05f,15), (40,12.2f)),
            MakeRoad("Cedar", 2.45f, false, (34.35f,44.0f), (32.55f,37.7f), (32.3f,32), (32.1f,26.45f),
                (32.7f,19), (34.05f,15), (32.7f,7), (31.6f,0))
        };

        internal static Vector2[] DefaultLake() => Points((2.7f, 0), (1.58f, 5.4f), (.78f, 11.6f), (1.38f, 16.85f), (3.03f, 21.2f),
                (6.18f, 22.35f), (9.65f, 20.42f), (11.68f, 16.1f), (12f, 10.8f), (10.65f, 5.4f), (8.6f, 0));

        internal static Vector2[] DefaultHillside() => Points((20.6f, 68), (40, 68), (40, 42.7f), (34.65f, 45.5f), (30.05f, 50.48f), (25.7f, 56.3f));

        internal static float[] DefaultAreaEdges() => new[] { -1.8f, 13.8f, 27.5f };

        internal static Vector2[] DefaultLandmarks() => Points((-8.7f, 35.45f), (6.75f, 31.25f), (19.4f, 44.65f), (32.55f, 25.95f));

        internal static Building[] DefaultBuildings() => new[]
        {
            new Building(new Vector2(-11.4f, 39f), new Vector2(3.5f, 2.75f), -.18f * Mathf.Rad2Deg, 0)
        };

        internal static LootSite[] DefaultFuelSites() => new[]
        {
            new LootSite(new Vector2(-4.22f, 35.2f), .28f),
            new LootSite(new Vector2(4.06f, 30.65f), .83f),
            new LootSite(new Vector2(17.35f, 27.1f), .83f),
            new LootSite(new Vector2(32.2f, 36.63f), .83f),
            new LootSite(new Vector2(-23.38f, 49.3f), .83f),
            new LootSite(new Vector2(8.6f, 55.55f), .83f),
            new LootSite(new Vector2(21.95f, 48.34f), .83f),
            new LootSite(new Vector2(33.28f, 14.96f), .83f)
        };

        internal static LootSite[] DefaultSupplySites() => new[]
        {
            new LootSite(new Vector2(-8.85f, 32.55f), .24f),
            new LootSite(new Vector2(-5.5f, 38.9f), .22f),
            new LootSite(new Vector2(7.95f, 41.0f), .72f),
            new LootSite(new Vector2(21.42f, 19.04f), .72f),
            new LootSite(new Vector2(36.47f, 25.84f), .72f),
            new LootSite(new Vector2(-6.1f, 35.45f), .18f)
        };

        private static Road MakeRoad(string name, float width, bool primary, params (float X, float Y)[] points)
        {
            return new Road(name, width, primary, Points(points));
        }

        private static Vector2[] Points(params (float X, float Y)[] points)
        {
            var positions = new Vector2[points.Length];
            for (int i = 0; i < positions.Length; i++)
                positions[i] = new Vector2(points[i].X, points[i].Y);
            return positions;
        }
    }
}
