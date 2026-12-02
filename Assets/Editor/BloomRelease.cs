using System;
using System.IO;
using System.Linq;
using Bloom;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

public static class BloomRelease
{
    internal const string ScenePath = "Assets/Scenes/Bloom.unity";
    private const string ThemePath = "Assets/Settings/Bloom Theme.asset";
    private const string GameplayPath = "Assets/Settings/Bloom Gameplay.asset";

    [InitializeOnLoadMethod]
    private static void ScheduleDefaultScene()
    {
        if (!Application.isBatchMode)
            EditorApplication.delayCall += OpenDefaultScene;
    }

    private static void OpenDefaultScene()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode || SceneManager.sceneCount != 1)
            return;

        var scene = SceneManager.GetActiveScene();
        if (!scene.isDirty && string.IsNullOrEmpty(scene.path) &&
            AssetDatabase.LoadAssetAtPath<SceneAsset>(ScenePath) != null)
            OpenAndFrameBloomScene();
    }

    [MenuItem("Bloom/Open Game Scene")]
    public static void OpenScene()
    {
        if (!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
            return;
        EnsureScene();
        EditorSceneManager.playModeStartScene = null;
        OpenAndFrameBloomScene();
    }

    private static void OpenAndFrameBloomScene()
    {
        EditorSceneManager.OpenScene(ScenePath);
        if (Application.isBatchMode) return;
        var game = UnityEngine.Object.FindAnyObjectByType<BloomGame>();
        var layout = game == null ? null : game.SceneTown;
        if (layout == null || !layout.isActiveAndEnabled) return;
        Selection.activeGameObject = layout.gameObject;
        BloomTownSceneEditor.FrameTown(game);
    }

    [MenuItem("Bloom/Edit Theme")]
    public static void EditTheme()
    {
        Selection.activeObject = AssignedAsset("theme") ?? EnsureAsset<BloomTheme>(ThemePath);
    }

    [MenuItem("Bloom/Edit Gameplay Settings")]
    public static void EditGameplay()
    {
        Selection.activeObject = AssignedAsset("gameplaySettings") ?? EnsureAsset<BloomGameplaySettings>(GameplayPath);
    }

    private static UnityEngine.Object AssignedAsset(string propertyName)
    {
        var game = UnityEngine.Object.FindAnyObjectByType<BloomGame>();
        return game == null ? null : new SerializedObject(game).FindProperty(propertyName).objectReferenceValue;
    }

    [MenuItem("Bloom/Build/Windows x64")]
    public static void BuildWindows()
    {
        Build(BuildTarget.StandaloneWindows64, "Builds/Bloom-Windows/Bloom.exe");
    }

    [MenuItem("Bloom/Build/macOS")]
    public static void BuildMac()
    {
        Build(BuildTarget.StandaloneOSX, "Builds/Bloom-macOS/Bloom.app");
    }

    public static void BuildMacPlaytest()
    {
        Build(BuildTarget.StandaloneOSX, "Builds/QA/Bloom-QA.app", playtest: true);
    }

    public static void PrepareScene()
    {
        EnsureScene();
        var scene = EditorSceneManager.OpenScene(ScenePath);
        var game = UnityEngine.Object.FindAnyObjectByType<BloomGame>();
        if (game == null)
            throw new InvalidOperationException("The Bloom scene must contain a Bloom Game component.");
        if (AssignMissingAssets(game))
            EditorSceneManager.SaveScene(scene);
        AssetDatabase.SaveAssets();
    }

    private static void EnsureScene()
    {
        if (AssetDatabase.LoadAssetAtPath<SceneAsset>(ScenePath) == null)
        {
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var game = new GameObject("Bloom");
            AssignMissingAssets(game.AddComponent<BloomGame>());
            if (!EditorSceneManager.SaveScene(scene, ScenePath))
                throw new IOException("Could not save the Bloom scene.");
        }

        var buildScenes = EditorBuildSettings.scenes;
        if (buildScenes.Length == 0 || buildScenes[0].path != ScenePath || !buildScenes[0].enabled)
        {
            EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ScenePath, true) }
                .Concat(buildScenes.Where(scene => scene.path != ScenePath)
                    .Select(scene => new EditorBuildSettingsScene(scene.path, false)))
                .ToArray();
        }
    }

    private static bool AssignMissingAssets(BloomGame game)
    {
        var serializedGame = new SerializedObject(game);
        AssignAsset<BloomTheme>(serializedGame, "theme", ThemePath);
        AssignAsset<BloomTownDefinition>(serializedGame, "townDefinition", BloomTownDefinition.AssetPath);
        AssignAsset<BloomGameplaySettings>(serializedGame, "gameplaySettings", GameplayPath);
        return serializedGame.ApplyModifiedPropertiesWithoutUndo();
    }

    private static void AssignAsset<T>(SerializedObject target, string propertyName, string path) where T : ScriptableObject
    {
        var property = target.FindProperty(propertyName);
        if (property.objectReferenceValue == null) property.objectReferenceValue = EnsureAsset<T>(path);
    }

    private static T EnsureAsset<T>(string path) where T : ScriptableObject
    {
        var asset = AssetDatabase.LoadAssetAtPath<T>(path);
        if (asset != null) return asset;
        asset = ScriptableObject.CreateInstance<T>();
        AssetDatabase.CreateAsset(asset, path);
        return asset;
    }

    private static void Build(BuildTarget platform, string output, bool playtest = false)
    {
        if (!BuildPipeline.IsBuildTargetSupported(BuildTargetGroup.Standalone, platform))
            throw new InvalidOperationException("Install the Unity build support module for " + platform);
        EnsureScene();
        Directory.CreateDirectory(Path.GetDirectoryName(output));
        var options = new BuildPlayerOptions
        {
            scenes = new[] { ScenePath },
            locationPathName = output,
            target = platform,
            options = BuildOptions.None,
            extraScriptingDefines = playtest ? new[] { "BLOOM_PLAYTEST" } : Array.Empty<string>()
        };

        var report = BuildPipeline.BuildPlayer(options);
        if (report.summary.result != BuildResult.Succeeded)
            throw new InvalidOperationException("Bloom build failed: " + report.summary.result);
        Debug.Log("BLOOM_BUILD_OK " + platform + " " + report.summary.totalSize + " bytes " + output);
    }
}
