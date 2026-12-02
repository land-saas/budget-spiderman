using System;
using Bloom;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;

internal sealed class BloomTestTools : EditorWindow
{
    private const int DefaultSeed = 28417;
    private static readonly BloomItem[] Weapons =
    {
        BloomItem.Hammer, BloomItem.Crowbar, BloomItem.FireAxe, BloomItem.Pistol, BloomItem.Shotgun, BloomItem.Carbine
    };
    private static readonly BloomItem[] Items =
    {
        BloomItem.Repair, BloomItem.HeartCore, BloomItem.StaminaCore, BloomItem.Reel, BloomItem.Coil, BloomItem.Capacitor,
        BloomItem.Pouch, BloomItem.PouchSquare, BloomItem.PouchStrip, BloomItem.PouchTee
    };
    private static readonly string[] WeaponNames = Array.ConvertAll(Weapons, BloomGear.Name);
    private static readonly string[] ItemNames = Array.ConvertAll(Items, BloomGear.Name);

    [SerializeField] private int seed = DefaultSeed;
    [SerializeField] private int selectedWeapon;
    [SerializeField] private bool heavyStrike;
    [SerializeField] private BloomTestTarget target;
    [SerializeField] private int selectedItem;

    private Vector2 scroll;
    private string feedback;
    private MessageType feedbackType;

    [MenuItem("Bloom/Test Tools")]
    private static void Open() => GetWindow<BloomTestTools>("Bloom Test Tools").Show();

    private void OnEnable()
    {
        minSize = new Vector2(330f, 400f);
        selectedWeapon = Mathf.Clamp(selectedWeapon, 0, Weapons.Length - 1);
        selectedItem = Mathf.Clamp(selectedItem, 0, Items.Length - 1);
        EditorApplication.playModeStateChanged += PlayModeChanged;
    }

    private void OnDisable() => EditorApplication.playModeStateChanged -= PlayModeChanged;

    private void OnInspectorUpdate()
    {
        if (EditorApplication.isPlaying) Repaint();
    }

    private void PlayModeChanged(PlayModeStateChange _)
    {
        feedback = null;
        Repaint();
    }

    private void OnGUI()
    {
        using var panel = new EditorGUILayout.ScrollViewScope(scroll);
        scroll = panel.scrollPosition;
        EditorGUILayout.LabelField("Editor test run", EditorStyles.boldLabel);

        if (!EditorApplication.isPlaying)
        {
            DrawEditMode();
            return;
        }

        var game = UnityEngine.Object.FindAnyObjectByType<BloomGame>();
        if (game == null || !game.isActiveAndEnabled || game.Combat == null)
        {
            EditorGUILayout.HelpBox("Play the Bloom scene first.", MessageType.Info);
            return;
        }
        if (game.DriveTest)
        {
            EditorGUILayout.HelpBox("An automated playtest is running.", MessageType.Info);
            return;
        }

        seed = EditorGUILayout.IntField("Run seed", seed);
        if (GUILayout.Button(game.IsTestRun ? "Restart Test Run" : "Start Test Run"))
        {
            game.StartTestRun(seed);
            Report("Test run started.");
            return;
        }
        if (!game.IsTestRun)
        {
            EditorGUILayout.HelpBox("Start a test run to enable these controls. Test unlocks stay in this session.", MessageType.Info);
            return;
        }

        EditorGUILayout.LabelField($"Level {game.Combat.Level}  ·  {game.Combat.Kills} kills  ·  Seed {game.RunSeed}",
            EditorStyles.miniLabel);
        if (game.State is not (BloomGame.Phase.Playing or BloomGame.Phase.Paused or BloomGame.Phase.Inventory or BloomGame.Phase.Map))
        {
            EditorGUILayout.HelpBox("Restart the test run to continue.", MessageType.Info);
            return;
        }

        EditorGUILayout.Space(5f);
        DrawWeapons(game);
        DrawThreat(game);
        DrawSupplies(game);
        if (!string.IsNullOrEmpty(feedback)) EditorGUILayout.HelpBox(feedback, feedbackType);
    }

    private static void DrawEditMode()
    {
        if (SceneManager.GetActiveScene().path != BloomRelease.ScenePath)
        {
            EditorGUILayout.HelpBox("Open the Bloom scene, then enter Play Mode.", MessageType.Info);
            if (GUILayout.Button("Open Bloom Scene")) BloomRelease.OpenScene();
            return;
        }

        EditorGUILayout.HelpBox("Enter Play Mode to start an isolated test run.", MessageType.Info);
        using (new EditorGUI.DisabledScope(EditorApplication.isPlayingOrWillChangePlaymode))
            if (GUILayout.Button("Enter Play Mode")) EditorApplication.EnterPlaymode();
    }

    private void DrawWeapons(BloomGame game)
    {
        using var section = new EditorGUILayout.VerticalScope(EditorStyles.helpBox);
        EditorGUILayout.LabelField("Weapons", EditorStyles.boldLabel);
        selectedWeapon = EditorGUILayout.Popup("Weapon", selectedWeapon, WeaponNames);
        BloomItem weapon = Weapons[selectedWeapon];
        bool hammer = weapon == BloomItem.Hammer;
        using (new EditorGUI.DisabledScope(!hammer))
            heavyStrike = EditorGUILayout.Toggle("Heavy Strike", heavyStrike);
        if (GUILayout.Button("Equip Weapon"))
            Report(game.EquipTestWeapon(weapon, hammer && heavyStrike), $"Equipped {WeaponNames[selectedWeapon]}.",
                "That weapon could not be equipped.");
    }

    private void DrawThreat(BloomGame game)
    {
        using var section = new EditorGUILayout.VerticalScope(EditorStyles.helpBox);
        EditorGUILayout.LabelField("Threat and enemies", EditorStyles.boldLabel);
        var combat = game.Combat;
        EditorGUI.BeginChangeCheck();
        bool followKills = EditorGUILayout.Toggle("Follow kills", !combat.TestThreatOverride.HasValue);
        int tier;
        using (new EditorGUI.DisabledScope(followKills))
            tier = EditorGUILayout.DelayedIntField("Threat tier", combat.Threat);
        if (EditorGUI.EndChangeCheck()) game.SetTestThreat(followKills ? null : tier);

        bool waves = EditorGUILayout.Toggle("Normal enemy waves", combat.TestWavesEnabled);
        if (waves != combat.TestWavesEnabled) game.SetTestWaves(waves);
        EditorGUILayout.LabelField("Active enemies", $"{combat.EnemyCount} / {combat.ActiveEnemyLimit}");
        target = (BloomTestTarget)EditorGUILayout.EnumPopup("Enemy", target);
        using (new EditorGUILayout.HorizontalScope())
        {
            if (GUILayout.Button("Spawn Enemy"))
                Report(game.SpawnTestTarget(target), "Enemy spawned.", "No open nearby spawn point.");
            if (GUILayout.Button("Clear Enemies"))
            {
                game.ClearTestTargets();
                Report("Enemies cleared.");
            }
        }
    }

    private void DrawSupplies(BloomGame game)
    {
        using var section = new EditorGUILayout.VerticalScope(EditorStyles.helpBox);
        EditorGUILayout.LabelField("Player and supplies", EditorStyles.boldLabel);
        using (new EditorGUILayout.HorizontalScope())
        {
            if (GUILayout.Button("Refill Health, Stamina and Ammo"))
            {
                game.RefillTestPlayer();
                Report("Player refilled.");
            }
            if (GUILayout.Button("Level Up"))
            {
                game.GrantTestLevel();
                Report("Player leveled up.");
            }
        }
        using (new EditorGUILayout.HorizontalScope())
        {
            if (GUILayout.Button("Call Airdrop"))
                Report(game.CallTestAirdrop(), "Airdrop called.", "Collect the current airdrop first.");
            if (GUILayout.Button("Fill Fuel"))
            {
                game.FillTestFuel();
                Report("Fuel requirement filled.");
            }
        }

        selectedItem = EditorGUILayout.Popup("Item", selectedItem, ItemNames);
        if (GUILayout.Button("Give Item"))
            Report(game.GiveTestItem(Items[selectedItem]), $"Added {ItemNames[selectedItem]}.",
                "The item is at its limit or does not fit.");
    }

    private void Report(bool succeeded, string success, string failure) =>
        Report(succeeded ? success : failure, succeeded ? MessageType.Info : MessageType.Warning);

    private void Report(string message, MessageType type = MessageType.Info)
    {
        feedback = message;
        feedbackType = type;
        Repaint();
    }
}
