using System;
using System.Collections.Generic;
using Bloom;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

internal static class BloomAuthoringValidation
{
    [MenuItem("Bloom/Validate Town Layout")]
    private static void ValidateTown()
    {
        var game = Object.FindAnyObjectByType<BloomGame>();
        var scene = game != null ? new SerializedObject(game) : null;
        var town = Selection.activeObject as BloomTownDefinition ?? Read<BloomTownDefinition>(scene, "townDefinition")
            ?? AssetDatabase.LoadAssetAtPath<BloomTownDefinition>(BloomTownDefinition.AssetPath);
        if (town == null)
        {
            Debug.LogWarning("Select a Town Definition asset or open the Bloom scene to validate it.");
            return;
        }

        var settings = BloomGameplaySettings.Resolve(Read<BloomGameplaySettings>(scene, "gameplaySettings"));
        int runSeed = scene?.FindProperty("editorRunSeed").intValue ?? 28417;
        var issues = FindIssues(town, settings, runSeed);
        if (issues.Count > 0)
            Debug.LogWarning($"{town.name}\n" + string.Join("\n", issues), town);
        else
            Debug.Log($"{town.name} passed the layout checks for run seed {runSeed}.", town);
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

        int runSeed = authoring.FindProperty("editorRunSeed").intValue;
        var issues = FindIssues(town, settings, runSeed);
        if (issues.Count > 0)
            throw new InvalidOperationException(string.Join("\n", issues));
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
        var layout = new BloomStreetLayout(LayoutSeed(runSeed), town);
        if (layout.Roads.Length == 0) issues.Add("Add a road with at least two points.");
        if (layout.CacheSites.Length < settings.Fuel.TownQuota)
            issues.Add($"Add enough fuel locations to meet the quota of {settings.Fuel.TownQuota}.");
        if (town.GenerateAnchors && layout.Anchors.Length != layout.Buildings.Length)
            issues.Add("Some building footprints do not have a grapple hook.");

        CheckPoint(layout.Spawn, "Player spawn");
        CheckPoint(layout.Exit, "Transport exit");
        for (int i = 0; i < layout.CacheSites.Length; i++) CheckPoint(layout.CacheSites[i], $"Fuel location {i + 1}");
        for (int i = 0; i < layout.SupplySites.Length; i++) CheckPoint(layout.SupplySites[i], $"Equipment location {i + 1}");
        for (int i = 0; i < layout.Anchors.Length; i++)
            if (!CanReachHook(layout, layout.Anchors[i], settings.Street.Grapple.Reach))
                issues.Add($"Grapple hook {i + 1} at {layout.Anchors[i]} has no clear sampled approach.");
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

    private static int LayoutSeed(int runSeed)
    {
        var route = new BloomRoute();
        route.Generate(runSeed);
        return route.SeedAt(0, 0);
    }

    private static void VerifyAssetEdits(BloomTownDefinition town, BloomGameplaySettings settings, int runSeed)
    {
        var editedTown = Object.Instantiate(town);
        var editedSettings = Object.Instantiate(settings);
        try
        {
            int seed = LayoutSeed(runSeed);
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
            int changedQuota = originalQuota < 8 ? originalQuota + 1 : originalQuota - 1;
            serializedSettings.FindProperty("fuel").FindPropertyRelative("townQuota").intValue = changedQuota;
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
