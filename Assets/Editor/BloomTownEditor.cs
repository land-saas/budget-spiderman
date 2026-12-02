using System;
using Bloom;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

internal sealed class BloomTownEditor : EditorWindow
{
    private const int InitialRunSeed = 28417;

    private enum Group { Roads, Water, Hillside, Buildings, Hooks, Spawn, Exit, Cases = 8, Landmarks }

    private static readonly Color RoadColor = new Color(.91f, .73f, .46f);
    private static readonly Color WaterColor = new Color(.30f, .70f, .98f);
    private static readonly Color HillColor = new Color(.39f, .80f, .51f);
    private static readonly Color RoofColor = new Color(.88f, .59f, .52f);
    private static readonly Color HookColor = new Color(.39f, .94f, .85f);
    private static readonly Color ExitColor = new Color(1f, .82f, .37f);
    private static readonly Color CaseColor = new Color(.81f, .53f, 1f);

    [SerializeField] private BloomTownDefinition town;
    [SerializeField] private int runSeed = InitialRunSeed;
    [SerializeField] private Group group;
    [SerializeField] private int selectedItem;
    [SerializeField] private int selectedPoint;
    [SerializeField] private bool generationOpen;
    private Vector2 scroll;
    private BloomStreetLayout preview;
    private bool previewDirty = true;
    private string previewError;

    [MenuItem("Bloom/Edit Town Layout")]
    private static void Open()
    {
        var game = SceneGame();
        var layout = game == null ? null : game.SceneTown;
        if (layout != null && layout.isActiveAndEnabled)
        {
            Selection.activeGameObject = layout.gameObject;
            BloomTownSceneEditor.FrameTown(game);
            return;
        }
        OpenAssetEditor();
    }

    [MenuItem("Bloom/Edit Town Asset")]
    private static void OpenAssetEditor()
    {
        var window = GetWindow<BloomTownEditor>("Bloom Town");
        if (Selection.activeObject is BloomTownDefinition selected)
            window.SetTown(selected);
        else if (window.town == null)
            window.UseSceneTown();
        window.Show();
    }

    private void OnEnable()
    {
        minSize = new Vector2(345f, 390f);
        if (!Enum.IsDefined(typeof(Group), group)) group = Group.Cases;
        SceneView.duringSceneGui += DrawScene;
        Undo.undoRedoPerformed += InvalidatePreview;
        InvalidatePreview();
    }

    private void OnDisable()
    {
        SceneView.duringSceneGui -= DrawScene;
        Undo.undoRedoPerformed -= InvalidatePreview;
        SceneView.RepaintAll();
    }

    private void OnFocus() => InvalidatePreview();

    private void OnGUI()
    {
        using (new EditorGUI.DisabledScope(EditorApplication.isPlayingOrWillChangePlaymode))
        {
            DrawAssetControls();
            if (town == null)
            {
                EditorGUILayout.HelpBox("Choose or create a Town Definition asset, then frame it in the Scene view.", MessageType.Info);
                return;
            }

            scroll = EditorGUILayout.BeginScrollView(scroll);
            var data = new SerializedObject(town);
            RefreshPreview();
            DrawPreviewControls(data);
            EditorGUILayout.Space(6f);
            DrawSelection(data);
            if (data.ApplyModifiedProperties())
                InvalidatePreview();
            EditorGUILayout.EndScrollView();
        }
    }

    private void DrawAssetControls()
    {
        var next = (BloomTownDefinition)EditorGUILayout.ObjectField("Town Definition", town, typeof(BloomTownDefinition), false);
        if (next != town) SetTown(next);

        using (new EditorGUILayout.HorizontalScope())
        {
            if (GUILayout.Button("Use Game Asset")) UseSceneTown();
            if (GUILayout.Button("New Layout…")) CreateTown();
        }

        if (town == null) return;
        EditorGUILayout.SelectableLabel(AssetDatabase.GetAssetPath(town), EditorStyles.miniLabel, GUILayout.Height(15f));
        BloomGame sceneGame = SceneGame();
        if (sceneGame != null && sceneGame.SceneTown is { isActiveAndEnabled: true })
            EditorGUILayout.HelpBox("The scene is using the Crosswind hierarchy. Assign an asset to switch to asset authoring.",
                MessageType.Info);
        using (new EditorGUILayout.HorizontalScope())
        {
            if (GUILayout.Button("Frame Town")) FrameTown();
            if (GUILayout.Button("Select Asset"))
            {
                Selection.activeObject = town;
                EditorGUIUtility.PingObject(town);
            }
            if (GUILayout.Button("Save Layout")) AssetDatabase.SaveAssetIfDirty(town);
        }
        using (new EditorGUILayout.HorizontalScope())
        {
            if (GUILayout.Button("Open Bloom Scene"))
                BloomRelease.OpenScene();
            using (new EditorGUI.DisabledScope(sceneGame == null))
            {
                if (GUILayout.Button("Select Game Component"))
                    Selection.activeGameObject = sceneGame.gameObject;
                if (GUILayout.Button("Assign as Layout"))
                    AssignToGame(sceneGame);
            }
        }
    }

    private void DrawPreviewControls(SerializedObject data)
    {
        EditorGUILayout.Space(4f);
        int nextSeed = EditorGUILayout.DelayedIntField(new GUIContent("Preview Run Seed",
            "Uses the same seed as the Bloom Game component’s editor playtest."), runSeed);
        if (nextSeed != runSeed)
        {
            runSeed = nextSeed;
            InvalidatePreview();
        }

        if (!string.IsNullOrEmpty(previewError))
            EditorGUILayout.HelpBox(previewError, MessageType.Warning);
        else if (preview != null)
            EditorGUILayout.LabelField($"{preview.Buildings.Length} grappleable roofs · {preview.Anchors.Length} markers", EditorStyles.miniLabel);

        generationOpen = EditorGUILayout.Foldout(generationOpen, "Map bounds and generation", true);
        if (!generationOpen)
            return;
        DrawProperty(data, nameof(BloomTownDefinition.Width));
        DrawProperty(data, nameof(BloomTownDefinition.Height));
        DrawProperty(data, nameof(BloomTownDefinition.GenerateFrontages));
        DrawProperty(data, nameof(BloomTownDefinition.JitterLoot));
        EditorGUILayout.PropertyField(data.FindProperty(nameof(BloomTownDefinition.GenerateAnchors)), new GUIContent("Generate grapple guides"));
        EditorGUILayout.PropertyField(data.FindProperty(nameof(BloomTownDefinition.AreaEdges)), true);
        using (new EditorGUILayout.HorizontalScope())
        using (new EditorGUI.DisabledScope(preview == null))
        {
            if (GUILayout.Button("Bake Preview Roofs"))
            {
                data.ApplyModifiedProperties();
                RefreshPreview(force: true);
                BakeRoofs();
                data.Update();
            }
            if (GUILayout.Button("Bake Preview Hooks"))
            {
                data.ApplyModifiedProperties();
                RefreshPreview(force: true);
                BakeHooks();
                data.Update();
            }
        }
        EditorGUILayout.HelpBox("Bake houses to edit their footprints. Bake hooks to turn guide dots into extra point anchors. All house edges catch the hook.", MessageType.None);
    }

    private void DrawSelection(SerializedObject data)
    {
        Group next = (Group)EditorGUILayout.EnumPopup("Edit", group);
        if (next != group)
        {
            group = next;
            selectedItem = selectedPoint = 0;
            SceneView.RepaintAll();
        }

        switch (group)
        {
            case Group.Spawn:
                DrawProperty(data, nameof(BloomTownDefinition.Spawn));
                break;
            case Group.Exit:
                DrawProperty(data, nameof(BloomTownDefinition.Exit));
                break;
            case Group.Water:
            case Group.Hillside:
                DrawPoints(data.FindProperty(group == Group.Water ? nameof(BloomTownDefinition.Lake) : nameof(BloomTownDefinition.Hillside)), true);
                break;
            default:
                DrawEntries(data.FindProperty(GroupPropertyName()));
                break;
        }
    }

    private void DrawEntries(SerializedProperty items)
    {
        if (group == Group.Hooks && town.GenerateAnchors)
            EditorGUILayout.HelpBox("Guide dots show where to aim. Bake Preview Hooks to make editable point anchors.", MessageType.Info);
        if (group == Group.Buildings && town.GenerateFrontages)
            EditorGUILayout.HelpBox("Edit authored roofs here. Bake Preview Roofs to turn generated roofs into editable entries.", MessageType.Info);

        if (items.arraySize > 0)
        {
            selectedItem = Mathf.Clamp(selectedItem, 0, items.arraySize - 1);
            var names = new string[items.arraySize];
            for (int i = 0; i < names.Length; i++)
            {
                var item = items.GetArrayElementAtIndex(i);
                string roadName = group == Group.Roads ? item.FindPropertyRelative(nameof(BloomTownDefinition.Road.Name)).stringValue : "";
                names[i] = $"{i + 1}  {(!string.IsNullOrEmpty(roadName) ? roadName : GroupItemName())}";
            }
            int next = EditorGUILayout.Popup("Selection", selectedItem, names);
            if (next != selectedItem)
            {
                selectedItem = next;
                selectedPoint = 0;
                SceneView.RepaintAll();
            }
            DrawEntry(items.GetArrayElementAtIndex(selectedItem));
        }
        else
            EditorGUILayout.LabelField("No authored entries", EditorStyles.miniLabel);

        using (new EditorGUILayout.HorizontalScope())
        {
            if (GUILayout.Button($"Add {GroupItemName()}")) AddEntry(items);
            using (new EditorGUI.DisabledScope(items.arraySize == 0))
            {
                if (GUILayout.Button("Remove Selected"))
                {
                    items.DeleteArrayElementAtIndex(selectedItem);
                    selectedItem = Mathf.Max(0, selectedItem - 1);
                    selectedPoint = 0;
                }
            }
        }
    }

    private void DrawEntry(SerializedProperty entry)
    {
        switch (group)
        {
            case Group.Roads:
                DrawRelative(entry, nameof(BloomTownDefinition.Road.Name));
                DrawRelative(entry, nameof(BloomTownDefinition.Road.Width));
                DrawRelative(entry, nameof(BloomTownDefinition.Road.Primary));
                DrawPoints(entry.FindPropertyRelative(nameof(BloomTownDefinition.Road.Points)), false);
                break;
            case Group.Buildings:
                DrawRelative(entry, nameof(BloomTownDefinition.Building.Center));
                DrawRelative(entry, nameof(BloomTownDefinition.Building.Size));
                DrawRelative(entry, nameof(BloomTownDefinition.Building.Rotation));
                DrawRelative(entry, nameof(BloomTownDefinition.Building.Style));
                EditorGUILayout.LabelField("Use Scene Move, Rotate, or Scale to edit the selected roof.", EditorStyles.wordWrappedMiniLabel);
                break;
            case Group.Cases:
                DrawRelative(entry, nameof(BloomTownDefinition.LootSite.Position));
                DrawRelative(entry, nameof(BloomTownDefinition.LootSite.Jitter));
                break;
            default:
                EditorGUILayout.PropertyField(entry, new GUIContent("Position"));
                break;
        }
    }

    private void DrawPoints(SerializedProperty points, bool polygon)
    {
        if (points.arraySize > 0)
        {
            selectedPoint = Mathf.Clamp(selectedPoint, 0, points.arraySize - 1);
            int next = EditorGUILayout.IntSlider("Point", selectedPoint + 1, 1, points.arraySize) - 1;
            if (selectedPoint != next)
            {
                selectedPoint = next;
                SceneView.RepaintAll();
            }
            EditorGUILayout.PropertyField(points.GetArrayElementAtIndex(selectedPoint), new GUIContent("Position"));
        }
        else
            EditorGUILayout.LabelField("No points", EditorStyles.miniLabel);

        using (new EditorGUILayout.HorizontalScope())
        {
            if (GUILayout.Button("Add Point"))
            {
                if (points.arraySize == 0)
                {
                    points.arraySize = polygon ? 3 : 2;
                    Vector2 origin = DraftPosition();
                    points.GetArrayElementAtIndex(0).vector2Value = origin + new Vector2(-1.5f, -1f);
                    points.GetArrayElementAtIndex(1).vector2Value = origin + new Vector2(1.5f, -1f);
                    if (polygon) points.GetArrayElementAtIndex(2).vector2Value = origin + Vector2.up * 1.5f;
                    selectedPoint = 0;
                }
                else
                {
                    int index = Mathf.Clamp(selectedPoint, 0, points.arraySize - 1);
                    Vector2 from = points.GetArrayElementAtIndex(index).vector2Value;
                    Vector2 to = index + 1 < points.arraySize ? points.GetArrayElementAtIndex(index + 1).vector2Value
                        : polygon ? points.GetArrayElementAtIndex(0).vector2Value : from + Vector2.right * 3f;
                    selectedPoint = index + 1;
                    points.InsertArrayElementAtIndex(selectedPoint);
                    points.GetArrayElementAtIndex(selectedPoint).vector2Value = (from + to) * .5f;
                }
            }
            using (new EditorGUI.DisabledScope(points.arraySize <= (polygon ? 3 : 2)))
            {
                if (GUILayout.Button("Remove Point"))
                {
                    points.DeleteArrayElementAtIndex(selectedPoint);
                    selectedPoint = Mathf.Max(0, selectedPoint - 1);
                }
            }
            if (polygon && points.arraySize > 0 && GUILayout.Button("Clear Shape"))
            {
                points.arraySize = 0;
                selectedPoint = 0;
            }
        }
    }

    private void AddEntry(SerializedProperty items)
    {
        selectedItem = items.arraySize;
        selectedPoint = 0;
        items.arraySize++;
        var entry = items.GetArrayElementAtIndex(selectedItem);
        Vector2 position = DraftPosition();
        switch (group)
        {
            case Group.Roads:
                entry.FindPropertyRelative(nameof(BloomTownDefinition.Road.Name)).stringValue = $"Road {selectedItem + 1}";
                entry.FindPropertyRelative(nameof(BloomTownDefinition.Road.Width)).floatValue = 2.7f;
                entry.FindPropertyRelative(nameof(BloomTownDefinition.Road.Primary)).boolValue = false;
                var points = entry.FindPropertyRelative(nameof(BloomTownDefinition.Road.Points));
                points.arraySize = 2;
                points.GetArrayElementAtIndex(0).vector2Value = position - Vector2.right * 2f;
                points.GetArrayElementAtIndex(1).vector2Value = position + Vector2.right * 2f;
                break;
            case Group.Buildings:
                entry.FindPropertyRelative(nameof(BloomTownDefinition.Building.Center)).vector2Value = position;
                entry.FindPropertyRelative(nameof(BloomTownDefinition.Building.Size)).vector2Value = new Vector2(3f, 2.6f);
                entry.FindPropertyRelative(nameof(BloomTownDefinition.Building.Rotation)).floatValue = 0f;
                entry.FindPropertyRelative(nameof(BloomTownDefinition.Building.Style)).intValue = 0;
                break;
            case Group.Cases:
                entry.FindPropertyRelative(nameof(BloomTownDefinition.LootSite.Position)).vector2Value = position;
                entry.FindPropertyRelative(nameof(BloomTownDefinition.LootSite.Jitter)).floatValue = 0f;
                break;
            default:
                entry.vector2Value = position;
                break;
        }
    }

    private void DrawScene(SceneView view)
    {
        if (town == null || EditorApplication.isPlayingOrWillChangePlaymode)
            return;
        var game = SceneGame();
        if (game != null && game.SceneTown is { isActiveAndEnabled: true }) return;

        RefreshPreview();
        using (new Handles.DrawingScope(SceneMatrix()))
        {
            if (Event.current.type == EventType.Repaint)
                DrawMap();
            DrawSceneSelection(new SerializedObject(town));
        }
    }

    private void DrawMap()
    {
        var boundary = new Vector2[]
        {
            new Vector2(-town.Width * .5f, 0f), new Vector2(town.Width * .5f, 0f),
            new Vector2(town.Width * .5f, town.Height), new Vector2(-town.Width * .5f, town.Height)
        };
        Polyline(boundary, true, new Color(.66f, .71f, .77f, .55f));
        Polyline(town.Lake, true, Tint(WaterColor, group == Group.Water ? 1f : .48f));
        Polyline(town.Hillside, true, Tint(HillColor, group == Group.Hillside ? 1f : .38f));

        if (town.Roads != null)
        {
            for (int i = 0; i < town.Roads.Length; i++)
            {
                var road = town.Roads[i];
                if (road.Points == null) continue;
                bool highlighted = group == Group.Roads && i == selectedItem;
                Polyline(road.Points, false, Tint(RoadColor, highlighted ? 1f : .57f), highlighted ? 3f : 1.3f);
                for (int j = 1; j < road.Points.Length; j++)
                {
                    Vector2 from = road.Points[j - 1];
                    Vector2 to = road.Points[j];
                    Vector2 axis = (to - from).normalized;
                    Vector2 offset = new Vector2(-axis.y, axis.x) * (road.Width * .5f);
                    Handles.color = Tint(RoadColor, highlighted ? .65f : .19f);
                    Handles.DrawLine(from + offset, to + offset);
                    Handles.DrawLine(from - offset, to - offset);
                }
            }
        }

        if (preview != null)
        {
            foreach (BloomStreetBuilding building in preview.Buildings)
                Polyline(building.Outline, true, Tint(RoofColor, .34f));
            foreach (Vector2 hook in preview.Anchors)
                Marker(hook, Tint(HookColor, .59f), .04f);
            foreach (Vector2 supply in preview.SupplySites)
                Marker(supply, Tint(CaseColor, .38f), .03f);
        }

        if (town.Buildings != null)
        {
            for (int i = 0; i < town.Buildings.Length; i++)
                Polyline(RoofOutline(town.Buildings[i]), true,
                    Tint(RoofColor, group == Group.Buildings && selectedItem == i ? 1f : .63f));
        }
        Marker(town.Spawn, HookColor, .085f);
        Marker(town.Exit, ExitColor, .085f);
    }

    private void DrawSceneSelection(SerializedObject data)
    {
        switch (group)
        {
            case Group.Spawn:
            case Group.Exit:
                MovePoint(data.FindProperty(group == Group.Spawn ? nameof(BloomTownDefinition.Spawn) : nameof(BloomTownDefinition.Exit)),
                    group == Group.Spawn ? HookColor : ExitColor, group.ToString());
                return;
            case Group.Water:
            case Group.Hillside:
                SelectPoints(data.FindProperty(group == Group.Water ? nameof(BloomTownDefinition.Lake)
                    : nameof(BloomTownDefinition.Hillside)), group == Group.Water ? WaterColor : HillColor);
                return;
        }

        var items = data.FindProperty(GroupPropertyName());
        if (items.arraySize == 0) return;
        selectedItem = Mathf.Clamp(selectedItem, 0, items.arraySize - 1);
        Color color = GroupColor();
        if (group == Group.Roads)
        {
            for (int i = 0; i < items.arraySize; i++)
            {
                var points = items.GetArrayElementAtIndex(i).FindPropertyRelative(nameof(BloomTownDefinition.Road.Points));
                if (i != selectedItem && points.arraySize > 0
                    && SelectButton(points.GetArrayElementAtIndex(points.arraySize / 2).vector2Value, color))
                {
                    selectedItem = i;
                    selectedPoint = 0;
                    Repaint();
                }
            }
            SelectPoints(items.GetArrayElementAtIndex(selectedItem).FindPropertyRelative(nameof(BloomTownDefinition.Road.Points)), color);
            return;
        }

        for (int i = 0; i < items.arraySize; i++)
        {
            if (i == selectedItem) continue;
            if (!SelectButton(EntryPosition(items.GetArrayElementAtIndex(i)).vector2Value, color)) continue;
            selectedItem = i;
            Repaint();
        }

        var entry = items.GetArrayElementAtIndex(selectedItem);
        if (group == Group.Buildings)
            EditRoof(entry);
        else
            MovePoint(EntryPosition(entry), color, $"{GroupItemName()} {selectedItem + 1}");
    }

    private void SelectPoints(SerializedProperty points, Color color)
    {
        if (points.arraySize == 0) return;
        selectedPoint = Mathf.Clamp(selectedPoint, 0, points.arraySize - 1);
        for (int i = 0; i < points.arraySize; i++)
        {
            if (i == selectedPoint || !SelectButton(points.GetArrayElementAtIndex(i).vector2Value, color)) continue;
            selectedPoint = i;
            Repaint();
        }
        MovePoint(points.GetArrayElementAtIndex(selectedPoint), color, $"Point {selectedPoint + 1}");
    }

    private void MovePoint(SerializedProperty point, Color color, string label)
    {
        Vector2 position = point.vector2Value;
        Handles.color = color;
        EditorGUI.BeginChangeCheck();
        Vector3 next = Handles.PositionHandle(position, Quaternion.identity);
        if (EditorGUI.EndChangeCheck())
        {
            point.vector2Value = new Vector2(next.x, next.y);
            ApplyHandle(point.serializedObject);
        }
        Handles.Label((Vector3)position + Vector3.up * (HandleSize(position) * .2f), label);
    }

    private void EditRoof(SerializedProperty entry)
    {
        var center = entry.FindPropertyRelative(nameof(BloomTownDefinition.Building.Center));
        var angle = entry.FindPropertyRelative(nameof(BloomTownDefinition.Building.Rotation));
        var size = entry.FindPropertyRelative(nameof(BloomTownDefinition.Building.Size));
        Vector2 point = center.vector2Value;
        Quaternion rotation = Quaternion.Euler(0f, 0f, angle.floatValue);
        if (Tools.current == Tool.Rotate)
        {
            Handles.color = RoofColor;
            EditorGUI.BeginChangeCheck();
            Quaternion next = Handles.Disc(rotation, point, Vector3.forward, HandleSize(point) * .7f, false, 0f);
            if (EditorGUI.EndChangeCheck())
            {
                angle.floatValue = Mathf.DeltaAngle(0f, next.eulerAngles.z);
                ApplyHandle(entry.serializedObject);
            }
        }
        else if (Tools.current == Tool.Scale)
        {
            Handles.color = RoofColor;
            EditorGUI.BeginChangeCheck();
            Vector2 old = size.vector2Value;
            Vector3 next = Handles.ScaleHandle(new Vector3(old.x, old.y, 1f), point, rotation, HandleSize(point) * .72f);
            if (EditorGUI.EndChangeCheck())
            {
                size.vector2Value = new Vector2(Mathf.Max(.4f, next.x), Mathf.Max(.4f, next.y));
                ApplyHandle(entry.serializedObject);
            }
        }
        else
            MovePoint(center, RoofColor, $"Roof {selectedItem + 1}");
    }

    private void ApplyHandle(SerializedObject data)
    {
        if (data.ApplyModifiedProperties())
            InvalidatePreview();
    }

    private void BakeRoofs()
    {
        if (preview == null) return;
        var roofs = new BloomTownDefinition.Building[preview.Buildings.Length];
        for (int i = 0; i < roofs.Length; i++)
            roofs[i] = BloomTownSceneSetup.ReadHouse(preview.Buildings[i]);
        Undo.RecordObject(town, "Bake Town Roofs");
        town.Buildings = roofs;
        town.GenerateFrontages = false;
        EditorUtility.SetDirty(town);
        group = Group.Buildings;
        selectedItem = 0;
        InvalidatePreview();
    }

    private void BakeHooks()
    {
        if (preview == null) return;
        Undo.RecordObject(town, "Bake Town Hooks");
        town.CustomAnchors = (Vector2[])preview.Anchors.Clone();
        town.GenerateAnchors = false;
        EditorUtility.SetDirty(town);
        group = Group.Hooks;
        selectedItem = 0;
        InvalidatePreview();
    }

    private void RefreshPreview(bool force = false)
    {
        if (!previewDirty && !force) return;
        previewDirty = false;
        preview = null;
        previewError = null;
        if (town == null) return;

        try
        {
            preview = new BloomStreetLayout(BloomRoute.CrosswindSeed(runSeed), town);
        }
        catch (Exception error)
        {
            previewError = "Town preview unavailable. " + error.Message;
        }
    }

    private void InvalidatePreview()
    {
        previewDirty = true;
        Repaint();
        SceneView.RepaintAll();
    }

    private void UseSceneTown()
    {
        BloomGame game = SceneGame();
        var data = game == null ? null : new SerializedObject(game);
        var assigned = data?.FindProperty("townDefinition")?.objectReferenceValue as BloomTownDefinition;
        var seed = data?.FindProperty("editorRunSeed");
        if (seed != null) runSeed = seed.intValue;
        SetTown(assigned == null ? AssetDatabase.LoadAssetAtPath<BloomTownDefinition>(BloomTownDefinition.AssetPath) : assigned);
    }

    private void CreateTown()
    {
        string path = EditorUtility.SaveFilePanelInProject("Create Town Definition", "Crosswind Layout", "asset",
            "Save an editable town layout inside this Unity project.");
        if (string.IsNullOrEmpty(path)) return;
        var asset = CreateInstance<BloomTownDefinition>();
        AssetDatabase.CreateAsset(asset, path);
        AssetDatabase.SaveAssetIfDirty(asset);
        SetTown(asset);
        Selection.activeObject = asset;
    }

    private void AssignToGame(BloomGame game)
    {
        var data = new SerializedObject(game);
        var property = data.FindProperty("townDefinition");
        if (property == null) return;

        Undo.SetCurrentGroupName("Assign Bloom Town Layout");
        property.objectReferenceValue = town;
        bool changed = data.ApplyModifiedProperties();
        var sceneLayout = game.SceneTown;
        if (sceneLayout != null && sceneLayout.enabled)
        {
            Undo.RecordObject(sceneLayout, "Switch to Bloom Town Asset");
            sceneLayout.enabled = false;
            PrefabUtility.RecordPrefabInstancePropertyModifications(sceneLayout);
            changed = true;
        }
        if (!changed) return;

        EditorSceneManager.MarkSceneDirty(game.gameObject.scene);
        InvalidatePreview();
        ShowNotification(new GUIContent("Layout assigned. Save the Bloom scene to keep it."));
    }

    private void SetTown(BloomTownDefinition next)
    {
        town = next;
        selectedItem = selectedPoint = 0;
        InvalidatePreview();
    }

    private void FrameTown()
    {
        var view = SceneView.lastActiveSceneView;
        if (view == null) view = GetWindow<SceneView>();
        view.in2DMode = true;
        Matrix4x4 matrix = SceneMatrix();
        Vector3 center = matrix.MultiplyPoint3x4(new Vector3(0f, town.Height * .5f, 0f));
        var horizontal = matrix.MultiplyVector(Vector3.right * town.Width);
        var vertical = matrix.MultiplyVector(Vector3.up * town.Height);
        var bounds = new Bounds(center, new Vector3(Mathf.Abs(horizontal.x) + Mathf.Abs(vertical.x),
            Mathf.Abs(horizontal.y) + Mathf.Abs(vertical.y), 1f));
        view.Frame(bounds, true);
        view.Focus();
    }

    private Vector2 DraftPosition()
    {
        var view = SceneView.lastActiveSceneView;
        Vector3 point = view == null ? (Vector3)town.Spawn : SceneMatrix().inverse.MultiplyPoint3x4(view.pivot);
        return new Vector2(Mathf.Clamp(point.x, -town.Width * .5f + 1f, town.Width * .5f - 1f),
            Mathf.Clamp(point.y, 1f, town.Height - 1f));
    }

    private static BloomGame SceneGame()
    {
        Scene active = SceneManager.GetActiveScene();
        foreach (var game in Object.FindObjectsByType<BloomGame>(FindObjectsInactive.Include))
            if (game.gameObject.scene == active)
                return game;
        return null;
    }

    private static Matrix4x4 SceneMatrix()
    {
        BloomGame game = SceneGame();
        return game == null ? Matrix4x4.identity : game.transform.localToWorldMatrix;
    }

    private SerializedProperty EntryPosition(SerializedProperty item) => group switch
    {
        Group.Buildings => item.FindPropertyRelative(nameof(BloomTownDefinition.Building.Center)),
        Group.Cases => item.FindPropertyRelative(nameof(BloomTownDefinition.LootSite.Position)),
        _ => item
    };

    private string GroupPropertyName() => group switch
    {
        Group.Roads => nameof(BloomTownDefinition.Roads),
        Group.Buildings => nameof(BloomTownDefinition.Buildings),
        Group.Hooks => nameof(BloomTownDefinition.CustomAnchors),
        Group.Cases => nameof(BloomTownDefinition.SupplySites),
        _ => nameof(BloomTownDefinition.Landmarks)
    };

    private string GroupItemName() => group switch
    {
        Group.Roads => "Road",
        Group.Buildings => "Roof",
        Group.Hooks => "Hook",
        Group.Cases => "Chest Candidate",
        _ => "Landmark"
    };

    private Color GroupColor() => group switch
    {
        Group.Roads => RoadColor,
        Group.Buildings => RoofColor,
        Group.Hooks => HookColor,
        Group.Cases => CaseColor,
        _ => HillColor
    };

    private static void DrawProperty(SerializedObject data, string property) =>
        EditorGUILayout.PropertyField(data.FindProperty(property));

    private static void DrawRelative(SerializedProperty entry, string property) =>
        EditorGUILayout.PropertyField(entry.FindPropertyRelative(property));

    private static Vector2[] RoofOutline(BloomTownDefinition.Building roof)
    {
        float angle = roof.Rotation * Mathf.Deg2Rad;
        var along = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * (roof.Size.x * .5f);
        var across = new Vector2(-Mathf.Sin(angle), Mathf.Cos(angle)) * (roof.Size.y * .5f);
        return new[]
        {
            roof.Center - along - across, roof.Center - along + across,
            roof.Center + along + across, roof.Center + along - across
        };
    }

    private static void Polyline(Vector2[] line, bool closed, Color tint, float width = 1.6f)
    {
        if (line == null || line.Length < 2) return;
        var points = new Vector3[line.Length + (closed ? 1 : 0)];
        for (int i = 0; i < line.Length; i++) points[i] = line[i];
        if (closed) points[points.Length - 1] = points[0];
        Handles.color = tint;
        Handles.DrawAAPolyLine(width, points);
    }

    private static Color Tint(Color color, float alpha)
    {
        color.a = alpha;
        return color;
    }

    private static float HandleSize(Vector2 point) =>
        HandleUtility.GetHandleSize(Handles.matrix.MultiplyPoint3x4(point));

    private static void Marker(Vector2 point, Color color, float fraction)
    {
        Handles.color = color;
        Handles.DrawSolidDisc(point, Vector3.forward, HandleSize(point) * fraction);
    }

    private static bool SelectButton(Vector2 point, Color color)
    {
        float size = HandleSize(point) * .07f;
        Handles.color = color;
        return Handles.Button(point, Quaternion.identity, size, size * 1.35f, Handles.DotHandleCap);
    }
}
