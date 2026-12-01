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
        root.Add(new PropertyField(serializedObject.FindProperty("menuButtonSheet"), "Menu button sheet"));
        root.Add(new PropertyField(serializedObject.FindProperty("backpackPalette"), "Backpack palette"));
        root.Add(new PropertyField(serializedObject.FindProperty("useLocalRepairSprite"), "Prefer imported repair sprite"));
        var palette = new Foldout { text = "Interface colors", value = false };
        foreach (string name in new[] { "text", "muted", "guide", "accent", "warning", "reward", "overlay" })
            palette.Add(new PropertyField(serializedObject.FindProperty(name)));
        palette.Add(new PropertyField(serializedObject.FindProperty("toolbarFillOpacity"), "Toolbar fill opacity"));
        root.Add(palette);

        var vitals = new Foldout { text = "Stamina and XP artwork", value = false };
        foreach (string name in new[] { "meterFrame", "staminaFill", "experienceFill" })
            vitals.Add(new PropertyField(serializedObject.FindProperty(name)));
        root.Add(vitals);

        var weaponEffects = new Foldout { text = "Weapon effects", value = false };
        weaponEffects.Add(new PropertyField(serializedObject.FindProperty("shotgunMuzzleFrames"), "Shotgun muzzle frames"));
        weaponEffects.Add(new PropertyField(serializedObject.FindProperty("carbineMuzzleFrames"), "AK Carbine muzzle frames"));
        root.Add(weaponEffects);

        var drones = new Foldout { text = "Drone animation", value = false };
        drones.Add(new PropertyField(serializedObject.FindProperty("droneRotorFrames"), "Rotor frames"));
        drones.Add(new PropertyField(serializedObject.FindProperty("droneDeathFrames"), "Death frames"));
        drones.Add(new PropertyField(serializedObject.FindProperty("droneFireExplosionFrames"), "Fire explosion frames"));
        root.Add(drones);

        var zombies = new Foldout { text = "Zombie death animation", value = false };
        zombies.Add(new PropertyField(serializedObject.FindProperty("riserDeathFrames"), "Riser collapse"));
        zombies.Add(new PropertyField(serializedObject.FindProperty("skimmerDeathFrames"), "Skimmer collapse"));
        root.Add(zombies);

        var airdrop = new Foldout { text = "Airdrop animation", value = false };
        airdrop.Add(new PropertyField(serializedObject.FindProperty("airdropCanopyFrames"), "Canopy frames"));
        airdrop.Add(new PropertyField(serializedObject.FindProperty("airdropCollapseFrames"), "Collapse frames"));
        airdrop.Add(new PropertyField(serializedObject.FindProperty("airdropCrateFrames"), "Crate opening frames"));
        root.Add(airdrop);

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
