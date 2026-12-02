using System;
using System.Collections.Generic;
using Bloom;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

internal static class BloomAuthoringValidation
{
    [MenuItem("Bloom/Validate Town Layout")]
    private static void ValidateTown()
    {
        var game = Selection.activeGameObject?.GetComponentInParent<BloomGame>() ?? Object.FindAnyObjectByType<BloomGame>();
        var scene = game != null ? new SerializedObject(game) : null;
        var selectedAsset = Selection.activeObject as BloomTownDefinition;
        var town = selectedAsset ?? Read<BloomTownDefinition>(scene, "townDefinition")
            ?? AssetDatabase.LoadAssetAtPath<BloomTownDefinition>(BloomTownDefinition.AssetPath);
        var layout = selectedAsset == null && game != null ? game.SceneTown : null;
        var authored = layout != null && layout.isActiveAndEnabled ? layout.Capture(town, game.transform) : null;
        if (town == null && authored == null)
        {
            Debug.LogWarning("Select a Town Definition asset or open the Bloom scene to validate it.");
            return;
        }

        try
        {
            var settings = BloomGameplaySettings.Resolve(Read<BloomGameplaySettings>(scene, "gameplaySettings"));
            int runSeed = game != null ? game.EditorRunSeed : 28417;
            var effective = authored != null ? authored : town;
            Object context = authored != null ? layout : town;
            var issues = FindIssues(effective, settings, runSeed);
            if (issues.Count > 0)
                Debug.LogWarning($"{effective.name}\n" + string.Join("\n", issues), context);
            else
                Debug.Log($"{effective.name} passed the layout checks for run seed {runSeed}.", context);
        }
        finally
        {
            if (authored != null) Object.DestroyImmediate(authored);
        }
    }

    public static void VerifyProject()
    {
        var scene = EditorSceneManager.OpenScene(BloomRelease.ScenePath);
        var game = Object.FindAnyObjectByType<BloomGame>();
        if (game == null || game.gameObject.scene != scene)
            throw new InvalidOperationException("Bloom scene is missing its game component.");

        var authoring = new SerializedObject(game);
        var town = Read<BloomTownDefinition>(authoring, "townDefinition");
        var settings = Read<BloomGameplaySettings>(authoring, "gameplaySettings");
        var theme = Read<BloomTheme>(authoring, "theme");
        if (!AssetDatabase.Contains(town) || !AssetDatabase.Contains(settings) || !AssetDatabase.Contains(theme))
            throw new InvalidOperationException("The scene must reference saved town, gameplay, and theme assets.");

        int runSeed = game.EditorRunSeed;
        var layout = game.SceneTown;
        var captured = layout != null && layout.isActiveAndEnabled ? layout.Capture(town, game.transform) : null;
        try
        {
            var issues = FindIssues(captured != null ? captured : town, settings, runSeed);
            if (issues.Count > 0)
                throw new InvalidOperationException(string.Join("\n", issues));
            if (captured != null) VerifySceneEdits(layout, town, runSeed);
        }
        finally
        {
            if (captured != null) Object.DestroyImmediate(captured);
        }
        VerifyAssetEdits(town, settings, runSeed);
        Debug.Log("BLOOM_AUTHORING_OK Saved scene references, town layout, serialized edits and Undo.");
    }

    public static void PrepareAndVerify()
    {
        BloomRelease.PrepareScene();
        VerifyProject();
    }

    private static T Read<T>(SerializedObject source, string field) where T : Object =>
        source?.FindProperty(field)?.objectReferenceValue as T;

    private static List<string> FindIssues(BloomTownDefinition town, BloomGameplaySettings settings, int runSeed)
    {
        var issues = new List<string>();
        var layout = new BloomStreetLayout(BloomRoute.CrosswindSeed(runSeed), town);
        if (layout.Roads.Length == 0) issues.Add("Add a road with at least two points.");
        CheckPoint(layout.Spawn, "Player spawn");
        CheckPoint(layout.Exit, "Transport exit");
        for (int i = 0; i < layout.SupplySites.Length; i++) CheckPoint(layout.SupplySites[i], $"Equipment location {i + 1}");
        for (int i = 0; i < layout.PointAnchors.Length; i++)
            if (!CanReachHook(layout, layout.PointAnchors[i], settings.Street.Grapple.Reach))
                issues.Add($"Custom anchor {i + 1} at {layout.PointAnchors[i]} has no clear sampled approach.");
        return issues;

        void CheckPoint(Vector2 point, string label)
        {
            if (!layout.Walkable(point, BloomPlayer.Radius))
                issues.Add($"{label} at {point} needs clear ground for the player.");
        }
    }

    private static bool CanReachHook(BloomStreetLayout layout, Vector2 hook, float reach)
    {
        for (float distance = .65f; distance < reach; distance += .55f)
        for (int direction = 0; direction < 32; direction++)
        {
            float angle = direction * Mathf.PI / 16f;
            Vector2 origin = hook + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * distance;
            if (layout.Walkable(origin, BloomPlayer.Radius) && layout.ClearPath(origin, hook)) return true;
        }
        return false;
    }

    private static void VerifySceneEdits(BloomTownScene layout, BloomTownDefinition source, int runSeed)
    {
        var preview = EditorSceneManager.NewPreviewScene();
        BloomTownDefinition original = null;
        BloomTownDefinition edited = null;
        BloomTownDefinition baked = null;
        Texture2D raster = null;
        var selection = Selection.activeObject;
        try
        {
            var root = new GameObject("Bloom authoring verification");
            SceneManager.MoveGameObjectToScene(root, preview);
            root.transform.SetPositionAndRotation(new Vector3(7f, -3f, 0f), Quaternion.Euler(0f, 0f, 18f));
            var clone = Object.Instantiate(layout, root.transform, false);
            if (clone.PlayerSpawn == null || clone.Transport == null || clone.Roads == null || clone.Roads.childCount == 0 ||
                clone.ChestSites == null || clone.ChestSites.childCount == 0)
                throw new InvalidOperationException("The scene layout must contain editable roads, a spawn, transport, and chest sites.");

            original = clone.Capture(source, root.transform);
            var road = clone.Roads.GetChild(0);
            var chest = clone.ChestSites.GetChild(0);
            Vector2 delta = new Vector2(.25f, .12f);
            Vector3 step = root.transform.TransformVector(delta);
            clone.PlayerSpawn.position += step;
            clone.Transport.position -= step;
            if (road.childCount > 0) road.GetChild(0).position += step;
            chest.position += step;
            Transform house = clone.Houses != null && clone.Houses.childCount > 0 ? clone.Houses.GetChild(0) : null;
            if (house != null) house.localScale *= 1.1f;
            edited = clone.Capture(source, root.transform);

            int seed = BloomRoute.CrosswindSeed(runSeed);
            var runtime = new BloomStreetLayout(seed, edited);
            if (runtime.Spawn != edited.Spawn || (edited.Spawn - original.Spawn - delta).sqrMagnitude > .0001f ||
                (edited.Exit - original.Exit + delta).sqrMagnitude > .0001f ||
                (edited.SupplySites[0].Position - original.SupplySites[0].Position - delta).sqrMagnitude > .0001f ||
                (road.childCount > 0 && (edited.Roads[0].Points[0] - original.Roads[0].Points[0] - delta).sqrMagnitude > .0001f) ||
                (house != null && (edited.Buildings[0].Size - original.Buildings[0].Size * 1.1f).sqrMagnitude > .0001f))
                throw new InvalidOperationException("Scene transform edits did not reach the runtime town geometry.");

            raster = BloomStreetArt.MakePreviewTexture(runtime);
            if (raster.width < 2 || raster.height < 2 || raster.filterMode != FilterMode.Point)
                throw new InvalidOperationException("The edit-mode map preview must use the pixel raster.");

            if (clone.GenerateFrontages && clone.Houses != null)
            {
                var testGame = root.AddComponent<BloomGame>();
                var config = new SerializedObject(testGame);
                config.FindProperty("townDefinition").objectReferenceValue = source;
                config.FindProperty("editorRunSeed").intValue = runSeed;
                config.ApplyModifiedPropertiesWithoutUndo();
                int priorHouses = clone.Houses.childCount;
                int added = BloomTownSceneSetup.BakeGeneratedHouses(testGame, clone);
                baked = clone.Capture(source, root.transform);
                var afterBake = new BloomStreetLayout(seed, baked);
                if (baked.GenerateFrontages || clone.Houses.childCount != priorHouses + added ||
                    afterBake.Buildings.Length != runtime.Buildings.Length)
                    throw new InvalidOperationException("Baking did not preserve the generated and authored houses.");
                for (int i = 0; i < runtime.Buildings.Length; i++)
                for (int point = 0; point < runtime.Buildings[i].Outline.Length; point++)
                    if ((runtime.Buildings[i].Outline[point] - afterBake.Buildings[i].Outline[point]).sqrMagnitude > .0001f)
                        throw new InvalidOperationException("Baking moved a house footprint.");
            }
            Debug.Log("BLOOM_SCENE_EDITS_OK Scene transforms, point-filtered preview raster, and baked house footprints.");
        }
        finally
        {
            Selection.activeObject = selection;
            if (raster != null) Object.DestroyImmediate(raster);
            if (baked != null) Object.DestroyImmediate(baked);
            if (original != null) Object.DestroyImmediate(original);
            if (edited != null) Object.DestroyImmediate(edited);
            EditorSceneManager.ClosePreviewScene(preview);
        }
    }

    private static void VerifyAssetEdits(BloomTownDefinition town, BloomGameplaySettings settings, int runSeed)
    {
        var editedTown = Object.Instantiate(town);
        var editedSettings = Object.Instantiate(settings);
        try
        {
            int seed = BloomRoute.CrosswindSeed(runSeed);
            Vector2 original = new BloomStreetLayout(seed, town).Spawn;
            Vector2 changed = original + Vector2.right * .4f;
            var serializedTown = new SerializedObject(editedTown);
            Undo.IncrementCurrentGroup();
            serializedTown.FindProperty("Spawn").vector2Value = changed;
            serializedTown.ApplyModifiedProperties();
            Undo.FlushUndoRecordObjects();
            if (new BloomStreetLayout(seed, editedTown).Spawn != changed || town.Spawn != original)
                throw new InvalidOperationException("Changing the town asset did not update only its own runtime layout.");
            Undo.PerformUndo();
            if (new BloomStreetLayout(seed, editedTown).Spawn != original)
                throw new InvalidOperationException("Undo did not restore the town spawn.");

            var serializedSettings = new SerializedObject(editedSettings);
            int originalQuota = settings.Fuel.TownQuota;
            int changedQuota = originalQuota > 1 ? originalQuota - 1 : 2;
            serializedSettings.FindProperty("fuel").FindPropertyRelative("extractionQuota").intValue = changedQuota;
            serializedSettings.ApplyModifiedPropertiesWithoutUndo();
            if (editedSettings.Fuel.Quota(BloomStopKind.Town) != changedQuota || settings.Fuel.TownQuota != originalQuota)
                throw new InvalidOperationException("Changing the gameplay asset did not update only its own fuel quota.");
        }
        finally
        {
            Object.DestroyImmediate(editedTown);
            Object.DestroyImmediate(editedSettings);
        }
    }
}
