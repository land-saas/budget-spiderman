using Bloom;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine.UIElements;

[CustomEditor(typeof(BloomTheme))]
internal sealed class BloomThemeInspector : Editor
{
    public override VisualElement CreateInspectorGUI()
    {
        var root = new VisualElement();
        root.Add(new PropertyField(serializedObject.FindProperty("background"), "Solid background"));
        root.Add(new PropertyField(serializedObject.FindProperty("menuFont"), "Menu font"));
        root.Add(new PropertyField(serializedObject.FindProperty("hudFont"), "HUD font"));
        root.Add(new PropertyField(serializedObject.FindProperty("backpackPalette"), "Backpack palette"));
        root.Add(new PropertyField(serializedObject.FindProperty("useLocalRepairSprite"), "Prefer imported repair sprite"));
        var palette = new Foldout { text = "Interface colors", value = false };
        foreach (string name in new[] { "text", "muted", "guide", "accent", "warning", "reward", "overlay" })
            palette.Add(new PropertyField(serializedObject.FindProperty(name)));
        root.Add(palette);

        root.Add(new HelpBox("Choose a primitive and tint, or assign a sprite or visual prefab. Enter Play mode to preview.",
            HelpBoxMessageType.Info));

        var styles = serializedObject.FindProperty("visuals");
        for (int i = 0; i < styles.arraySize; i++)
        {
            var style = styles.GetArrayElementAtIndex(i);
            var kind = style.FindPropertyRelative("kind");
            var slot = new Foldout { text = kind.enumDisplayNames[kind.enumValueIndex], value = false };
            slot.Add(new PropertyField(style.FindPropertyRelative("shape"), "Placeholder shape"));
            slot.Add(new PropertyField(style.FindPropertyRelative("color"), "Placeholder color"));
            slot.Add(new PropertyField(style.FindPropertyRelative("sprite"), "Sprite"));
            slot.Add(new PropertyField(style.FindPropertyRelative("prefab"), "Replacement prefab"));
            slot.Add(new PropertyField(style.FindPropertyRelative("prefabScale"), "Prefab scale"));
            root.Add(slot);
        }
        return root;
    }
}
