using System;
using System.IO;
using UnityEditor;
using UnityEditor.Events;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Applies the soft "sky" look to the saved assets: rounded navy HUD pills, a key-cap
/// prompt, a pause button, and the gameplay prefab tints. It edits GameHud.prefab in
/// place (existing objects keep their identity, so the scene's link survives) and is
/// safe to run again. The sky, clouds, hills and water themselves are drawn at runtime
/// by TwinlineAtmosphere.
/// </summary>
public static class TwinlineSkyStyle
{
    private const string FlightScene = "Assets/Scenes/Flight.unity";
    private const string HudPrefab = "Assets/Prefabs/UI/GameHud.prefab";
    private const string UiSprites = "Assets/Art/Sprites/UI/";
    private const string PillPath = UiSprites + "Pill.png";
    private const string KeyCapPath = UiSprites + "KeyCap.png";
    private const int PillSize = 128;

    public static readonly Color Navy = new Color(.15f, .26f, .62f, .88f);
    public static readonly Color Paper = new Color(.97f, .98f, 1f);
    public static readonly Color SoftShadow = new Color(.06f, .1f, .36f, .4f);
    public static readonly Color SkyBlue = new Color(.21f, .39f, .79f);
    private static readonly Color StarOrange = new Color(1f, .62f, .1f);

    [MenuItem("Twinline/Apply Sky Style")]
    private static void ApplyFromMenu()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
        {
            Debug.LogWarning("Stop Play mode before applying the sky style.");
            return;
        }
        Apply();
    }

    /// <summary>Batch entry point: -executeMethod TwinlineSkyStyle.Apply.</summary>
    public static void Apply()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
            throw new InvalidOperationException("Cannot restyle saved assets while Unity is in Play mode.");
        if (AssetDatabase.LoadAssetAtPath<GameObject>(HudPrefab) == null)
            throw new InvalidOperationException("GameHud.prefab is missing. Run Twinline > Upgrade Saved Interface first.");

        TintPrefab("Player", "Player body", TwinSwingGame.PlayerRed);
        TintPrefab("Anchor", "Anchor ring", TwinSwingGame.NodeYellow);
        TintPrefab("Anchor", "Anchor core", StarOrange);
        TintPrefab("Gem", "Gem ink", TwinSwingGame.GemGold);

        var contents = PrefabUtility.LoadPrefabContents(HudPrefab);
        try
        {
            StyleHud(contents);
            PrefabUtility.SaveAsPrefabAsset(contents, HudPrefab);
        }
        finally { PrefabUtility.UnloadPrefabContents(contents); }

        // Give the edit-mode view the same sky color the game clears to.
        var scene = EditorSceneManager.GetActiveScene();
        var game = scene.path == FlightScene ? UnityEngine.Object.FindAnyObjectByType<TwinSwingGame>() : null;
        if (game != null && game.sharedCamera != null && game.sharedCamera.backgroundColor != SkyBlue)
        {
            bool wasClean = !scene.isDirty;
            Undo.RecordObject(game.sharedCamera, "Apply sky style");
            game.sharedCamera.backgroundColor = SkyBlue;
            EditorUtility.SetDirty(game.sharedCamera);
            EditorSceneManager.MarkSceneDirty(scene);
            // Never save someone's unrelated unsaved edits for them.
            if (wasClean) EditorSceneManager.SaveScene(scene);
        }
        AssetDatabase.SaveAssets();
        Debug.Log("TWINLINE_SKY_STYLE_APPLIED: restyled GameHud.prefab (pills, key cap, pause button, paused overlay) and gameplay prefab tints.");
    }

    private static void TintPrefab(string prefab, string child, Color color)
    {
        string path = "Assets/Prefabs/Gameplay/" + prefab + ".prefab";
        if (AssetDatabase.LoadAssetAtPath<GameObject>(path) == null) return;
        var contents = PrefabUtility.LoadPrefabContents(path);
        try
        {
            var target = contents.transform.Find(child);
            var renderer = target != null ? target.GetComponent<SpriteRenderer>() : null;
            if (renderer == null || renderer.color == color) return;
            renderer.color = color;
            PrefabUtility.SaveAsPrefabAsset(contents, path);
        }
        finally { PrefabUtility.UnloadPrefabContents(contents); }
    }

    /// <summary>Restyles a HUD hierarchy (prefab contents or a new HUD being built).</summary>
    public static void StyleHud(GameObject root)
    {
        var hud = root.GetComponent<TwinlineHud>();
        if (hud == null) throw new InvalidOperationException("The HUD root has no TwinlineHud.");
        var pill = PillSprite();
        var keyCap = KeyCapSprite();
        var font = hud.distanceText != null && hud.distanceText.font != null
            ? hud.distanceText.font : Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");

        hud.beginText = "PRESS SPACE TO BEGIN";
        hud.retryText = "PRESS SPACE TO RETRY";
        hud.hookText = "PRESS SPACE TO HOOK";
        hud.resumeText = "PRESS SPACE TO RESUME";

        // Distance: a pill in the top-left corner.
        if (hud.distanceText != null)
        {
            var panel = hud.distanceText.transform.parent;
            if (panel != null && panel != root.transform && panel.GetComponent<Image>() != null)
            {
                Place(panel, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(20f, -16f), new Vector2(250f, 70f));
                Pill(panel.GetComponent<Image>(), pill, Navy, false);
                Stretch(hud.distanceText.transform, Vector2.zero, Vector2.zero);
            }
            Type(hud.distanceText, 34, TextAnchor.MiddleCenter);
        }

        // Prompt: a pill at the bottom holding a key cap and the instruction.
        if (hud.actionButton != null)
        {
            var button = hud.actionButton.transform;
            Place(button, new Vector2(.5f, 0f), new Vector2(.5f, 0f), new Vector2(0f, 18f), new Vector2(460f, 62f));
            var image = hud.actionButton.GetComponent<Image>();
            if (image != null) Pill(image, pill, Navy, true);

            var cap = Child(button, "Key cap");
            Place(cap, new Vector2(0f, .5f), new Vector2(0f, .5f), new Vector2(20f, 0f), new Vector2(86f, 40f));
            var capImage = Graphic<Image>(cap);
            capImage.sprite = keyCap; capImage.type = Image.Type.Sliced; capImage.pixelsPerUnitMultiplier = 2f;
            capImage.color = Paper; capImage.raycastTarget = false;
            var capLabel = Graphic<Text>(Child(cap, "Key label"));
            // The cap's lower edge is its "side", so the letters sit on the top face.
            Stretch(capLabel.transform, new Vector2(0f, 5f), Vector2.zero);
            capLabel.font = font; capLabel.text = "SPACE";
            Type(capLabel, 15, TextAnchor.MiddleCenter);
            RemoveShadow(capLabel);

            if (hud.actionLabel != null)
            {
                hud.actionLabel.text = hud.beginText;
                Stretch(hud.actionLabel.transform, new Vector2(118f, 0f), new Vector2(-22f, 0f));
                Type(hud.actionLabel, 22, TextAnchor.MiddleCenter);
                RemoveShadow(hud.actionLabel);
            }
        }

        if (hud.countdownText != null) Type(hud.countdownText, hud.countdownText.fontSize, TextAnchor.MiddleCenter);

        // Paused overlay: drawn first, so it dims the game but sits behind the panels.
        var overlay = Child(root.transform, "Paused overlay (non-blocking)");
        overlay.SetSiblingIndex(0);
        Stretch(overlay, Vector2.zero, Vector2.zero);
        var dim = Graphic<Image>(overlay);
        dim.sprite = null; dim.color = new Color(.08f, .12f, .38f, .3f); dim.raycastTarget = false;
        hud.pausedGroup = Component<CanvasGroup>(overlay);
        hud.pausedGroup.alpha = 0f; hud.pausedGroup.interactable = false; hud.pausedGroup.blocksRaycasts = false;
        var pausedLabel = Graphic<Text>(Child(overlay, "Paused label"));
        Place(pausedLabel.transform, new Vector2(.5f, .5f), new Vector2(.5f, .5f), new Vector2(0f, 40f), new Vector2(700f, 130f));
        pausedLabel.font = font; pausedLabel.text = "PAUSED";
        Type(pausedLabel, 84, TextAnchor.MiddleCenter);

        // Pause: a round button in the top-right corner.
        var pause = Child(root.transform, "Pause button");
        Place(pause, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-20f, -16f), new Vector2(70f, 70f));
        var pauseImage = Graphic<Image>(pause);
        Pill(pauseImage, pill, Navy, true);
        var pauseButton = Component<Button>(pause);
        pauseButton.targetGraphic = pauseImage;
        pauseButton.transition = Selectable.Transition.None;
        var navigation = pauseButton.navigation;
        navigation.mode = Navigation.Mode.None;
        pauseButton.navigation = navigation;
        if (pauseButton.onClick.GetPersistentEventCount() == 0)
            UnityEventTools.AddPersistentListener(pauseButton.onClick, hud.PressPause);
        hud.pauseGroup = Component<CanvasGroup>(pause);
        for (int side = -1; side <= 1; side += 2)
        {
            var bar = Child(pause, side < 0 ? "Bar left" : "Bar right");
            Place(bar, new Vector2(.5f, .5f), new Vector2(.5f, .5f), new Vector2(side * 8.5f, 0f), new Vector2(9f, 28f));
            Pill(Graphic<Image>(bar), pill, Paper, false);
        }
        // Keep the full-screen flash last so it still covers everything.
        if (hud.flashImage != null) hud.flashImage.transform.SetAsLastSibling();
        EditorUtility.SetDirty(hud);
    }

    // ---------- Styling helpers ----------

    private static void Pill(Image image, Sprite pill, Color color, bool raycast)
    {
        var size = ((RectTransform)image.transform).sizeDelta;
        image.sprite = pill; image.type = Image.Type.Sliced; image.color = color; image.raycastTarget = raycast;
        // Sliced corners keep their radius in pixels; scale it to half the shorter side for a true pill.
        image.pixelsPerUnitMultiplier = (PillSize - 1f) / Mathf.Max(1f, Mathf.Min(size.x, size.y));
    }

    private static void Type(Text text, int size, TextAnchor alignment)
    {
        text.fontSize = size; text.fontStyle = FontStyle.Bold; text.alignment = alignment; text.color = Paper;
        text.raycastTarget = false;
        text.horizontalOverflow = HorizontalWrapMode.Overflow; text.verticalOverflow = VerticalWrapMode.Overflow;
        var shadow = text.GetComponent<Shadow>();
        if (shadow != null) { shadow.effectColor = SoftShadow; shadow.effectDistance = new Vector2(0f, -2f); }
    }

    private static void RemoveShadow(Text text)
    {
        var shadow = text.GetComponent<Shadow>();
        if (shadow != null) UnityEngine.Object.DestroyImmediate(shadow, true);
    }

    private static Transform Child(Transform parent, string name)
    {
        var found = parent.Find(name);
        if (found != null) return found;
        var created = new GameObject(name, typeof(RectTransform));
        created.layer = parent.gameObject.layer;
        created.transform.SetParent(parent, false);
        return created.transform;
    }

    private static T Component<T>(Transform target) where T : Component
    {
        var existing = target.GetComponent<T>();
        return existing != null ? existing : target.gameObject.AddComponent<T>();
    }

    private static T Graphic<T>(Transform target) where T : Graphic => Component<T>(target);

    private static void Place(Transform target, Vector2 anchor, Vector2 pivot, Vector2 position, Vector2 size)
    {
        var rect = (RectTransform)target;
        rect.anchorMin = rect.anchorMax = anchor;
        rect.pivot = pivot;
        rect.anchoredPosition = position;
        rect.sizeDelta = size;
    }

    private static void Stretch(Transform target, Vector2 offsetMin, Vector2 offsetMax)
    {
        var rect = (RectTransform)target;
        rect.anchorMin = Vector2.zero; rect.anchorMax = Vector2.one; rect.pivot = new Vector2(.5f, .5f);
        rect.offsetMin = offsetMin; rect.offsetMax = offsetMax;
    }

    // ---------- Sprites ----------

    private static Sprite PillSprite()
    {
        var existing = AssetDatabase.LoadAssetAtPath<Sprite>(PillPath);
        if (existing != null) return existing;
        float half = PillSize * .5f;
        return SaveSprite(PillPath, PillSize, Vector4.one * (half - 1f),
            p => Mathf.Clamp01(half - Vector2.Distance(p, new Vector2(half, half))));
    }

    /// <summary>A keyboard key seen from the front: a rounded outline with a second line for its lower edge.</summary>
    private static Sprite KeyCapSprite()
    {
        var existing = AssetDatabase.LoadAssetAtPath<Sprite>(KeyCapPath);
        if (existing != null) return existing;
        const int size = 96;
        const float stroke = 5f, radius = 20f, lip = 12f;
        return SaveSprite(KeyCapPath, size, new Vector4(30f, 30f + lip, 30f, 30f), p =>
        {
            float body = Outline(RoundedBox(p, new Vector2(48f, 48f), new Vector2(46f, 46f), radius), stroke);
            float face = Outline(RoundedBox(p, new Vector2(48f, 48f + lip * .5f), new Vector2(46f, 46f - lip * .5f), radius), stroke);
            return Mathf.Max(body, face);
        });
    }

    /// <summary>Signed distance to a rounded rectangle: negative inside.</summary>
    private static float RoundedBox(Vector2 point, Vector2 center, Vector2 half, float radius)
    {
        var q = new Vector2(Mathf.Abs(point.x - center.x), Mathf.Abs(point.y - center.y)) - half + Vector2.one * radius;
        return Vector2.Max(q, Vector2.zero).magnitude + Mathf.Min(Mathf.Max(q.x, q.y), 0f) - radius;
    }

    /// <summary>Coverage of a line of the given width running just inside a shape's edge.</summary>
    private static float Outline(float distance, float width) =>
        Mathf.Clamp01(width * .5f - Mathf.Abs(distance + width * .5f) + .5f);

    /// <summary>Writes a white, alpha-shaped, nine-sliced UI sprite. Border is left, bottom, right, top.</summary>
    private static Sprite SaveSprite(string path, int size, Vector4 border, Func<Vector2, float> coverage)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        var texture = new Texture2D(size, size, TextureFormat.RGBA32, false);
        var pixels = new Color32[size * size];
        for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
                pixels[y * size + x] = new Color(1f, 1f, 1f, coverage(new Vector2(x + .5f, y + .5f)));
        texture.SetPixels32(pixels);
        texture.Apply();
        File.WriteAllBytes(path, texture.EncodeToPNG());
        UnityEngine.Object.DestroyImmediate(texture);
        AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
        var importer = (TextureImporter)AssetImporter.GetAtPath(path);
        importer.textureType = TextureImporterType.Sprite;
        importer.spriteImportMode = SpriteImportMode.Single;
        importer.spritePixelsPerUnit = 100f;
        importer.spriteBorder = border;
        importer.alphaIsTransparency = true;
        importer.mipmapEnabled = false;
        importer.textureCompression = TextureImporterCompression.Uncompressed;
        importer.filterMode = FilterMode.Bilinear;
        importer.wrapMode = TextureWrapMode.Clamp;
        importer.npotScale = TextureImporterNPOTScale.None;
        var settings = new TextureImporterSettings();
        importer.ReadTextureSettings(settings);
        settings.spriteMeshType = SpriteMeshType.FullRect;
        importer.SetTextureSettings(settings);
        importer.SaveAndReimport();
        var sprite = AssetDatabase.LoadAssetAtPath<Sprite>(path);
        if (sprite == null) throw new InvalidOperationException("Sprite import failed: " + path);
        return sprite;
    }
}
