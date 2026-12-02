using System.Collections.Generic;
using UnityEngine;

namespace Bloom
{
    [AddComponentMenu("Bloom/Town Scene")]
    [DisallowMultipleComponent]
    public sealed class BloomTownScene : MonoBehaviour
    {
        [Header("Town bounds")]
        [SerializeField, Min(8f)] private float width = BloomTownDefinition.DefaultWidth;
        [SerializeField, Min(8f)] private float height = BloomTownDefinition.DefaultHeight;
        [SerializeField] private float[] areaEdges = BloomTownDefinition.DefaultAreaEdges();

        [Header("Scene layout")]
        [SerializeField] private Transform roads;
        [SerializeField] private Transform houses;
        [SerializeField] private Transform lake;
        [SerializeField] private Transform hillside;
        [SerializeField] private Transform hooks;
        [SerializeField] private Transform landmarks;
        [SerializeField] private Transform chestSites;
        [SerializeField] private Transform playerSpawn;
        [SerializeField] private Transform transport;

        [Header("Generation")]
        [SerializeField, Tooltip("Fill open frontages with seeded houses in addition to the houses placed in this scene.")]
        private bool generateFrontages = true;
        [SerializeField, Tooltip("Generate suggested aim points from the houses. Every house edge still catches the hook.")]
        private bool generateAnchors = true;
        [SerializeField, Tooltip("Vary equipment case locations by run seed.")]
        private bool jitterLoot = true;

        internal float Width => width;
        internal float Height => height;
        internal Transform Roads => roads;
        internal Transform Houses => houses;
        internal Transform Lake => lake;
        internal Transform Hillside => hillside;
        internal Transform Hooks => hooks;
        internal Transform Landmarks => landmarks;
        internal Transform ChestSites => chestSites;
        internal Transform PlayerSpawn => playerSpawn;
        internal Transform Transport => transport;
        internal bool GenerateFrontages => generateFrontages;
        internal bool GenerateAnchors => generateAnchors;
        internal bool JitterLoot => jitterLoot;

        internal BloomTownDefinition Capture(BloomTownDefinition source, Transform gameSpace)
        {
            var town = source != null ? Instantiate(source) : ScriptableObject.CreateInstance<BloomTownDefinition>();
            town.name = "Crosswind scene layout";
            town.hideFlags = HideFlags.HideAndDontSave;
            Matrix4x4 worldToGame = gameSpace != null ? gameSpace.worldToLocalMatrix : Matrix4x4.identity;

            town.Width = width;
            town.Height = height;
            town.AreaEdges = areaEdges != null ? (float[])areaEdges.Clone() : BloomTownDefinition.DefaultAreaEdges();
            town.GenerateFrontages = generateFrontages;
            town.GenerateAnchors = generateAnchors;
            town.JitterLoot = jitterLoot;
            if (roads != null) town.Roads = CaptureRoads(worldToGame);
            if (houses != null) town.Buildings = CaptureHouses(worldToGame);
            if (lake != null) town.Lake = CapturePoints(lake, worldToGame);
            if (hillside != null) town.Hillside = CapturePoints(hillside, worldToGame);
            if (hooks != null) town.CustomAnchors = CapturePoints(hooks, worldToGame);
            if (landmarks != null) town.Landmarks = CapturePoints(landmarks, worldToGame);
            if (chestSites != null) town.SupplySites = CaptureChestSites(worldToGame);
            if (playerSpawn != null) town.Spawn = worldToGame.MultiplyPoint3x4(playerSpawn.position);
            if (transport != null) town.Exit = worldToGame.MultiplyPoint3x4(transport.position);
            return town;
        }

        private BloomTownDefinition.Road[] CaptureRoads(Matrix4x4 worldToGame)
        {
            var entries = new List<BloomTownDefinition.Road>(roads.childCount);
            foreach (Transform road in roads)
            {
                if (!road.gameObject.activeInHierarchy) continue;
                var element = road.GetComponent<BloomTownElement>();
                entries.Add(new BloomTownDefinition.Road(road.name, element != null ? element.RoadWidth : 2.6f,
                    element != null && element.PrimaryRoad, CapturePoints(road, worldToGame)));
            }
            return entries.ToArray();
        }

        private BloomTownDefinition.Building[] CaptureHouses(Matrix4x4 worldToGame)
        {
            var entries = new List<BloomTownDefinition.Building>(houses.childCount);
            foreach (Transform house in houses)
            {
                if (!house.gameObject.activeInHierarchy) continue;
                Matrix4x4 houseToGame = worldToGame * house.localToWorldMatrix;
                Vector2 right = houseToGame.MultiplyVector(Vector3.right);
                Vector2 up = houseToGame.MultiplyVector(Vector3.up);
                var size = new Vector2(right.magnitude, up.magnitude);
                float angle = Mathf.Atan2(right.y, right.x) * Mathf.Rad2Deg;
                var element = house.GetComponent<BloomTownElement>();
                entries.Add(new BloomTownDefinition.Building(houseToGame.MultiplyPoint3x4(Vector3.zero), size, angle,
                    element != null ? element.RoofStyle : 0));
            }
            return entries.ToArray();
        }

        private BloomTownDefinition.LootSite[] CaptureChestSites(Matrix4x4 worldToGame)
        {
            var entries = new List<BloomTownDefinition.LootSite>(chestSites.childCount);
            foreach (Transform chest in chestSites)
            {
                if (!chest.gameObject.activeInHierarchy) continue;
                var element = chest.GetComponent<BloomTownElement>();
                entries.Add(new BloomTownDefinition.LootSite(worldToGame.MultiplyPoint3x4(chest.position),
                    element != null ? element.LootJitter : 0f));
            }
            return entries.ToArray();
        }

        private static Vector2[] CapturePoints(Transform group, Matrix4x4 worldToGame)
        {
            var entries = new List<Vector2>(group.childCount);
            foreach (Transform point in group)
                if (point.gameObject.activeInHierarchy) entries.Add(worldToGame.MultiplyPoint3x4(point.position));
            return entries.ToArray();
        }
    }
}
