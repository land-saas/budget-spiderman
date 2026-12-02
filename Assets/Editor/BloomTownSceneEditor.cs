using System;
using Bloom;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

[InitializeOnLoad]
[CustomEditor(typeof(BloomTownScene))]
internal sealed class BloomTownSceneEditor : Editor
{
    private static readonly Color RoadColor = new Color(.95f, .77f, .49f);
    private static readonly Color HouseColor = new Color(.99f, .66f, .57f);
    private static readonly Color WaterColor = new Color(.40f, .76f, 1f);
    private static readonly Color HillColor = new Color(.48f, .85f, .60f);
    private static readonly Color HookColor = new Color(.42f, .95f, .86f);
    private static readonly Color ChestColor = new Color(.87f, .64f, 1f);

    private static BloomGame previewGame;
    private static BloomTownScene previewTown;
    private static GameObject previewObject;
    private static Texture2D previewTexture;
    private static Sprite previewSprite;
    private static Bounds previewBounds;
    private static bool previewDirty = true;
    private static double nextRefresh;
    private static string previewError;

    static BloomTownSceneEditor()
    {
        if (Application.isBatchMode) return;
        EditorApplication.update += RefreshWhenDirty;
        EditorApplication.hierarchyChanged += Invalidate;
        EditorApplication.projectChanged += Invalidate;
        EditorApplication.playModeStateChanged += PlayModeChanged;
        EditorSceneManager.activeSceneChangedInEditMode += ActiveSceneChanged;
        PrefabStage.prefabStageOpened += PrefabStageChanged;
        PrefabStage.prefabStageClosing += PrefabStageChanged;
        Undo.undoRedoPerformed += Invalidate;
        Undo.postprocessModifications += SceneEdited;
        AssemblyReloadEvents.beforeAssemblyReload += ClearPreview;
        EditorApplication.quitting += ClearPreview;
        SceneView.duringSceneGui += DrawMarkers;
    }

    public override void OnInspectorGUI()
    {
        var town = (BloomTownScene)target;
        var game = town.GetComponentInParent<BloomGame>();
        using (new EditorGUI.DisabledScope(EditorApplication.isPlayingOrWillChangePlaymode))
        {
            using (new EditorGUI.DisabledScope(game == null))
                if (GUILayout.Button("Frame Town in Scene View")) FrameTown(game);
            EditorGUILayout.HelpBox("Select a marker or Hierarchy object. Use Move for points, and Move, Rotate, or Scale for houses.",
                MessageType.Info);
            if (town.GenerateFrontages)
                EditorGUILayout.HelpBox("Procedural houses follow the edited streets. Use Bloom → Bake Generated Houses to edit them individually.",
                    MessageType.None);
            if (previewTown == town && !string.IsNullOrEmpty(previewError))
                EditorGUILayout.HelpBox(previewError, MessageType.Warning);
            if (DrawDefaultInspector()) Invalidate();
        }
    }

    internal static void FrameTown(BloomGame game)
    {
        if (game == null || EditorApplication.isPlayingOrWillChangePlaymode) return;
        if (previewDirty || previewGame != game || previewObject == null) RebuildPreview();
        if (previewGame != game || previewObject == null) return;

        var view = SceneView.lastActiveSceneView ?? EditorWindow.GetWindow<SceneView>();
        view.in2DMode = true;
        view.Frame(previewBounds, true);
        view.Focus();
    }

    private static void Invalidate() => previewDirty = true;

    private static void ActiveSceneChanged(Scene from, Scene to)
    {
        ClearPreview();
        Invalidate();
    }

    private static void PrefabStageChanged(PrefabStage stage)
    {
        ClearPreview();
        Invalidate();
    }

    private static void PlayModeChanged(PlayModeStateChange change)
    {
        if (change == PlayModeStateChange.ExitingEditMode) ClearPreview();
        if (change == PlayModeStateChange.EnteredEditMode) Invalidate();
    }

    private static UndoPropertyModification[] SceneEdited(UndoPropertyModification[] changes)
    {
        foreach (var change in changes)
        {
            Object changed = change.currentValue?.target;
            if (changed is BloomGame or BloomTownScene or BloomTownElement or BloomTownDefinition ||
                changed is Transform point && point.GetComponentInParent<BloomGame>() != null)
            {
                Invalidate();
                break;
            }
        }
        return changes;
    }

    private static void RefreshWhenDirty()
    {
        if (!previewDirty || EditorApplication.timeSinceStartup < nextRefresh || EditorApplication.isPlayingOrWillChangePlaymode)
            return;
        RebuildPreview();
    }

    private static void RebuildPreview()
    {
        previewDirty = false;
        nextRefresh = EditorApplication.timeSinceStartup + .10;
        if (EditorApplication.isPlayingOrWillChangePlaymode || PrefabStageUtility.GetCurrentPrefabStage() != null)
        {
            ClearPreview();
            return;
        }

        Scene activeScene = SceneManager.GetActiveScene();
        foreach (var game in Object.FindObjectsByType<BloomGame>(FindObjectsSortMode.None))
        {
            if (game.gameObject.scene != activeScene || !game.isActiveAndEnabled ||
                game.SceneTown is not BloomTownScene town || !town.isActiveAndEnabled) continue;

            if (previewGame != game || previewTown != town) ClearPreview();
            previewGame = game;
            previewTown = town;
            BuildPreview(game, town);
            SceneView.RepaintAll();
            return;
        }
        ClearPreview();
        SceneView.RepaintAll();
    }

    private static void BuildPreview(BloomGame game, BloomTownScene town)
    {
        BloomTownDefinition definition = null;
        try
        {
            definition = town.Capture(game.TownAsset, game.transform);
            var layout = new BloomStreetLayout(BloomRoute.CrosswindSeed(game.EditorRunSeed), definition);
            ClearArtwork();
            previewError = null;
            previewTexture = BloomStreetArt.MakePreviewTexture(layout);
            previewSprite = Sprite.Create(previewTexture, new Rect(0f, 0f, previewTexture.width, previewTexture.height),
                Vector2.zero, 1f, 0, SpriteMeshType.FullRect);
            previewSprite.hideFlags = HideFlags.HideAndDontSave;

            if (previewObject == null)
            {
                previewObject = EditorUtility.CreateGameObjectWithHideFlags("Crosswind Scene Preview", HideFlags.HideAndDontSave,
                    typeof(SpriteRenderer));
                SceneVisibilityManager.instance.DisablePicking(previewObject, false);
            }
            var renderer = previewObject.GetComponent<SpriteRenderer>();
            renderer.sprite = previewSprite;
            renderer.sortingOrder = -82;

            var coordinates = game.transform;
            float width = layout.Right - layout.Left;
            float height = layout.Ceiling - layout.Floor;
            previewObject.transform.SetPositionAndRotation(
                coordinates.TransformPoint(new Vector3(layout.Left, layout.Floor, .01f)), coordinates.rotation);
            previewObject.transform.localScale = Vector3.Scale(coordinates.lossyScale,
                new Vector3(width / previewTexture.width, height / previewTexture.height, 1f));
            previewBounds = renderer.bounds;
            previewBounds.Expand(new Vector3(2f, 2f, 1f));
        }
        catch (Exception error)
        {
            ClearPreview();
            previewGame = game;
            previewTown = town;
            previewError = "Crosswind preview unavailable. " + error.Message;
        }
        finally
        {
            if (definition != null) Object.DestroyImmediate(definition);
        }
    }

    private static void ClearPreview()
    {
        if (previewObject != null) Object.DestroyImmediate(previewObject);
        ClearArtwork();
        previewObject = null;
        previewGame = null;
        previewTown = null;
        previewError = null;
    }

    private static void ClearArtwork()
    {
        if (previewSprite != null) Object.DestroyImmediate(previewSprite);
        if (previewTexture != null) Object.DestroyImmediate(previewTexture);
        previewSprite = null;
        previewTexture = null;
    }

    private static void DrawMarkers(SceneView view)
    {
        if (previewTown == null || !previewTown.isActiveAndEnabled || EditorApplication.isPlayingOrWillChangePlaymode ||
            PrefabStageUtility.GetCurrentPrefabStage() != null) return;

        using (new Handles.DrawingScope(Color.white, Matrix4x4.identity))
        {
            Marker(view, previewTown.PlayerSpawn, HookColor);
            Marker(view, previewTown.Transport, RoadColor);
            GroupMarkers(view, previewTown.ChestSites, ChestColor);
            GroupMarkers(view, previewTown.Houses, HouseColor);
            GroupMarkers(view, previewTown.Hooks, HookColor);
            GroupMarkers(view, previewTown.Landmarks, WaterColor);
            PolygonMarkers(view, previewTown.Lake, WaterColor);
            PolygonMarkers(view, previewTown.Hillside, HillColor);
            if (previewTown.Roads != null)
            {
                foreach (Transform road in previewTown.Roads)
                {
                    if (!road.gameObject.activeSelf) continue;
                    if (ContainsSelection(road)) GroupMarkers(view, road, RoadColor);
                    else Marker(view, road, RoadColor, road.childCount > 0 ? road.GetChild(road.childCount / 2).position : road.position);
                }
            }
        }
    }

    private static void PolygonMarkers(SceneView view, Transform polygon, Color color)
    {
        if (polygon == null || polygon.childCount == 0) return;
        if (ContainsSelection(polygon)) GroupMarkers(view, polygon, color);
        else
        {
            Vector3 center = Vector3.zero;
            foreach (Transform point in polygon) center += point.position;
            Marker(view, polygon, color, center / polygon.childCount);
        }
    }

    private static bool ContainsSelection(Transform group) => Selection.activeTransform != null &&
        (Selection.activeTransform == group || Selection.activeTransform.IsChildOf(group));

    private static void GroupMarkers(SceneView view, Transform group, Color color)
    {
        if (group == null || !group.gameObject.activeInHierarchy) return;
        foreach (Transform item in group) Marker(view, item, color);
    }

    private static void Marker(SceneView view, Transform item, Color color, Vector3? center = null)
    {
        if (item == null || !item.gameObject.activeInHierarchy) return;
        Vector3 position = center ?? item.position;
        float size = Mathf.Min(.75f, HandleUtility.GetHandleSize(position) * .055f);
        Handles.color = color;
        if (Selection.activeTransform == item)
        {
            if (Event.current.type == EventType.Repaint)
                Handles.Label(position + Vector3.up * size * 1.1f, item.name);
        }
        else if (Handles.Button(position, view.rotation, size, size * 1.25f, Handles.DotHandleCap))
            Selection.activeGameObject = item.gameObject;
    }
}

[CustomEditor(typeof(BloomTownElement))]
internal sealed class BloomTownElementEditor : Editor
{
    public override void OnInspectorGUI()
    {
        var element = (BloomTownElement)target;
        var town = element.GetComponentInParent<BloomTownScene>();
        if (town == null)
        {
            DrawDefaultInspector();
            return;
        }

        var parent = element.transform.parent;
        serializedObject.Update();
        if (parent == town.Roads)
        {
            EditorGUILayout.PropertyField(serializedObject.FindProperty("roadWidth"));
            EditorGUILayout.PropertyField(serializedObject.FindProperty("primaryRoad"));
        }
        else if (parent == town.Houses)
            EditorGUILayout.PropertyField(serializedObject.FindProperty("roofStyle"));
        else if (parent == town.ChestSites)
            EditorGUILayout.PropertyField(serializedObject.FindProperty("lootJitter"));
        else
            EditorGUILayout.HelpBox("Place this object in the Roads, Houses, or Chest Sites group to use its town settings.", MessageType.Info);
        serializedObject.ApplyModifiedProperties();
    }

    private void OnSceneGUI()
    {
        var element = (BloomTownElement)target;
        var town = element.GetComponentInParent<BloomTownScene>();
        if (town == null || element.transform.parent != town.Houses || Event.current.type != EventType.Repaint ||
            EditorApplication.isPlayingOrWillChangePlaymode) return;

        using (new Handles.DrawingScope(new Color(.99f, .66f, .57f), element.transform.localToWorldMatrix))
            Handles.DrawWireCube(Vector3.zero, new Vector3(1f, 1f, 0f));
    }
}
