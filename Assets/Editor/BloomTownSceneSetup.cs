using System;
using Bloom;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

public static class BloomTownSceneSetup
{
    private const string CreateAction = "Create Crosswind Scene Layout";
    private const string BakeAction = "Bake Generated Houses";

    [MenuItem("Bloom/Set Up Scene Layout")]
    private static void SetUpSceneLayout()
    {
        var game = FindGame(SceneManager.GetActiveScene());
        if (game == null)
        {
            Debug.LogWarning("Open the Bloom game scene to set up the Crosswind layout.");
            return;
        }

        SelectOrCreateSceneLayout(game);
    }

    [MenuItem("Bloom/Set Up Scene Layout", true)]
    private static bool CanSetUpSceneLayout() => !EditorApplication.isPlayingOrWillChangePlaymode;

    internal static BloomTownScene SelectOrCreateSceneLayout(BloomGame game)
    {
        var layout = game.SceneTown;
        if (layout == null)
        {
            layout = CreateLayout(game);
            Undo.RegisterCreatedObjectUndo(layout.gameObject, CreateAction);
            EditorSceneManager.MarkSceneDirty(game.gameObject.scene);
        }
        Selection.activeGameObject = layout.gameObject;
        return layout;
    }

    public static void PrepareDefaultScene()
    {
        var scene = EditorSceneManager.OpenScene(BloomRelease.ScenePath);
        var game = FindGame(scene);
        if (game == null)
            throw new InvalidOperationException("The Bloom scene needs a Bloom Game component.");

        var layouts = game.GetComponentsInChildren<BloomTownScene>(true);
        if (layouts.Length > 1)
            throw new InvalidOperationException("The Bloom Game should have only one Crosswind scene layout.");
        var layout = layouts.Length == 0 ? CreateLayout(game) : layouts[0];
        if (layouts.Length == 0 && !EditorSceneManager.SaveScene(scene))
            throw new InvalidOperationException("Could not save the Crosswind scene layout.");

        Debug.Log($"BLOOM_SCENE_LAYOUT_OK {layout.name} in {scene.path}.", layout);
    }

    [MenuItem("Bloom/Bake Generated Houses")]
    private static void BakeGeneratedHouses()
    {
        var game = FindGame(SceneManager.GetActiveScene());
        if (game == null || !CanBake(game.SceneTown)) return;
        BakeGeneratedHouses(game, game.SceneTown);
    }

    [MenuItem("Bloom/Bake Generated Houses", true)]
    private static bool CanBakeGeneratedHouses()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) return false;
        var game = FindGame(SceneManager.GetActiveScene());
        return game != null && CanBake(game.SceneTown);
    }

    private static bool CanBake(BloomTownScene layout) =>
        layout != null && layout.isActiveAndEnabled && layout.GenerateFrontages && layout.Houses != null;

    internal static int BakeGeneratedHouses(BloomGame game, BloomTownScene layout)
    {
        if (!CanBake(layout)) return 0;
        int seed = BloomRoute.CrosswindSeed(game.EditorRunSeed);
        var definition = layout.Capture(game.TownAsset, game.transform);
        try
        {
            definition.GenerateFrontages = false;
            int authoredCount = new BloomStreetLayout(seed, definition).Buildings.Length;
            definition.GenerateFrontages = true;
            var preview = new BloomStreetLayout(seed, definition);

            Undo.IncrementCurrentGroup();
            int undoGroup = Undo.GetCurrentGroup();
            Undo.SetCurrentGroupName(BakeAction);
            for (int i = authoredCount; i < preview.Buildings.Length; i++)
            {
                var house = CreateHouse(layout.Houses, game.transform, ReadHouse(preview.Buildings[i]));
                Undo.RegisterCreatedObjectUndo(house.gameObject, BakeAction);
            }

            var settings = new SerializedObject(layout);
            settings.FindProperty("generateFrontages").boolValue = false;
            settings.ApplyModifiedProperties();
            Undo.CollapseUndoOperations(undoGroup);
            EditorSceneManager.MarkSceneDirty(game.gameObject.scene);
            Selection.activeGameObject = layout.Houses.gameObject;
            SceneView.RepaintAll();
            int bakedCount = preview.Buildings.Length - authoredCount;
            Debug.Log($"Baked {bakedCount} generated houses. Save the scene to keep the layout.", layout);
            return bakedCount;
        }
        finally
        {
            Object.DestroyImmediate(definition);
        }
    }

    private static BloomTownScene CreateLayout(BloomGame game)
    {
        var source = game.TownAsset ?? AssetDatabase.LoadAssetAtPath<BloomTownDefinition>(BloomTownDefinition.AssetPath);
        if (source == null)
            throw new InvalidOperationException("Assign a Town Definition to the Bloom Game before creating a scene layout.");

        var root = CreateChild(game.transform, "Crosswind");
        var layout = root.gameObject.AddComponent<BloomTownScene>();
        var data = new SerializedObject(layout);
        data.FindProperty("width").floatValue = source.Width;
        data.FindProperty("height").floatValue = source.Height;
        data.FindProperty("generateFrontages").boolValue = source.GenerateFrontages;
        data.FindProperty("generateAnchors").boolValue = source.GenerateAnchors;
        data.FindProperty("jitterLoot").boolValue = source.JitterLoot;
        var edges = data.FindProperty("areaEdges");
        var sourceEdges = source.AreaEdges ?? Array.Empty<float>();
        edges.arraySize = sourceEdges.Length;
        for (int i = 0; i < sourceEdges.Length; i++)
            edges.GetArrayElementAtIndex(i).floatValue = sourceEdges[i];

        var roads = CreateChild(root, "Roads");
        foreach (var road in source.Roads ?? Array.Empty<BloomTownDefinition.Road>())
        {
            string roadName = string.IsNullOrWhiteSpace(road.Name) ? $"Road {roads.childCount + 1:00}" : road.Name;
            var roadNode = CreateChild(roads, roadName);
            var roadData = new SerializedObject(roadNode.gameObject.AddComponent<BloomTownElement>());
            roadData.FindProperty("roadWidth").floatValue = road.Width;
            roadData.FindProperty("primaryRoad").boolValue = road.Primary;
            roadData.ApplyModifiedPropertiesWithoutUndo();
            AddPoints(roadNode, "Point", road.Points);
        }
        data.FindProperty("roads").objectReferenceValue = roads;

        var houses = CreateChild(root, "Houses");
        foreach (var house in source.Buildings ?? Array.Empty<BloomTownDefinition.Building>())
            CreateHouse(houses, game.transform, house);
        data.FindProperty("houses").objectReferenceValue = houses;

        data.FindProperty("lake").objectReferenceValue = CreatePointGroup(root, "Lake", "Point", source.Lake);
        data.FindProperty("hillside").objectReferenceValue = CreatePointGroup(root, "Hillside", "Point", source.Hillside);
        data.FindProperty("hooks").objectReferenceValue = CreatePointGroup(root, "Custom Hooks", "Hook", source.CustomAnchors);
        data.FindProperty("landmarks").objectReferenceValue = CreatePointGroup(root, "Landmarks", "Landmark", source.Landmarks);

        var chests = CreateChild(root, "Chest Sites");
        foreach (var site in source.SupplySites ?? Array.Empty<BloomTownDefinition.LootSite>())
        {
            var node = CreateChild(chests, $"Chest Site {chests.childCount + 1:00}", site.Position);
            var siteData = new SerializedObject(node.gameObject.AddComponent<BloomTownElement>());
            siteData.FindProperty("lootJitter").floatValue = site.Jitter;
            siteData.ApplyModifiedPropertiesWithoutUndo();
        }
        data.FindProperty("chestSites").objectReferenceValue = chests;
        data.FindProperty("playerSpawn").objectReferenceValue = CreateChild(root, "Player Spawn", source.Spawn);
        data.FindProperty("transport").objectReferenceValue = CreateChild(root, "Transport", source.Exit);
        data.ApplyModifiedPropertiesWithoutUndo();
        return layout;
    }

    internal static BloomTownDefinition.Building ReadHouse(BloomStreetBuilding house)
    {
        Vector2 horizontal = house.Outline[3] - house.Outline[0];
        Vector2 vertical = house.Outline[1] - house.Outline[0];
        return new BloomTownDefinition.Building((house.Outline[0] + house.Outline[2]) * .5f,
            new Vector2(horizontal.magnitude, vertical.magnitude),
            Mathf.Atan2(horizontal.y, horizontal.x) * Mathf.Rad2Deg, house.Style);
    }

    private static Transform CreateHouse(Transform parent, Transform gameSpace, BloomTownDefinition.Building house)
    {
        var node = CreateChild(parent, $"House {parent.childCount + 1:00}");
        Quaternion angle = Quaternion.Euler(0f, 0f, house.Rotation);
        if (parent.localToWorldMatrix == gameSpace.localToWorldMatrix)
        {
            node.localPosition = house.Center;
            node.localRotation = angle;
            node.localScale = new Vector3(house.Size.x, house.Size.y, 1f);
        }
        else
        {
            Matrix4x4 gameToParent = parent.worldToLocalMatrix * gameSpace.localToWorldMatrix;
            Vector3 localRight = gameToParent.MultiplyVector(angle * Vector3.right);
            Vector3 localUp = gameToParent.MultiplyVector(angle * Vector3.up);
            node.localPosition = gameToParent.MultiplyPoint3x4(house.Center);
            node.localRotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(localRight.y, localRight.x) * Mathf.Rad2Deg);
            node.localScale = new Vector3(house.Size.x * localRight.magnitude, house.Size.y * localUp.magnitude, 1f);
        }
        var data = new SerializedObject(node.gameObject.AddComponent<BloomTownElement>());
        data.FindProperty("roofStyle").intValue = house.Style;
        data.ApplyModifiedPropertiesWithoutUndo();
        return node;
    }

    private static Transform CreatePointGroup(Transform root, string name, string pointName, Vector2[] points)
    {
        var group = CreateChild(root, name);
        AddPoints(group, pointName, points);
        return group;
    }

    private static void AddPoints(Transform parent, string name, Vector2[] points)
    {
        if (points == null) return;
        for (int i = 0; i < points.Length; i++)
            CreateChild(parent, $"{name} {i + 1:00}", points[i]);
    }

    private static Transform CreateChild(Transform parent, string name, Vector2 position = default)
    {
        var child = new GameObject(name);
        if (child.scene != parent.gameObject.scene)
            SceneManager.MoveGameObjectToScene(child, parent.gameObject.scene);
        child.transform.SetParent(parent, false);
        child.transform.localPosition = position;
        return child.transform;
    }

    private static BloomGame FindGame(Scene scene)
    {
        if (!scene.IsValid() || !scene.isLoaded) return null;
        foreach (var root in scene.GetRootGameObjects())
            if (root.GetComponentInChildren<BloomGame>(true) is BloomGame game) return game;
        return null;
    }
}
