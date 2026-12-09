using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// The results screen after a crash: the final distance, a name prompt when the run makes
/// the board, then the player's rank and the top ten with trophies for the top three, and
/// a Retry button. Scores are saved on this device and each name keeps its best run.
/// </summary>
public sealed class TwinlineLeaderboard : MonoBehaviour
{
    [Serializable] private sealed class Entry { public string name; public int distance; }
    [Serializable] private sealed class Board { public List<Entry> entries = new List<Entry>(); }

    private enum Phase { Hidden, Waiting, Naming, Ranks }

    public TwinSwingGame game;
    [Tooltip("Seconds after the crash before the results appear, so the crash itself is seen.")]
    [Min(0)] public float showDelay = .7f;
    [Tooltip("Longest name a player can enter.")]
    [Range(3, 16)] public int nameLength = 12;

    private const int Rows = 10;
    private const string SaveKey = "TwinlineLeaderboard", NameKey = "TwinlineLeaderboardName";
    private static readonly Color PanelColor = new Color(.1f, .16f, .45f, .97f);
    private static readonly Color RowColor = new Color(1f, 1f, 1f, .06f);
    private static readonly Color Gold = new Color(1f, .82f, .25f);
    private static readonly Color Silver = new Color(.82f, .87f, .95f);
    private static readonly Color Bronze = new Color(.9f, .58f, .32f);
    private static readonly Color Soft = new Color(.78f, .83f, 1f);

    private Board board = new Board();
    private Phase phase;
    private float phaseAge;
    private int distance;
    private string playerName = "";

    private GameObject root, nameGroup, ranksGroup;
    private Text distanceText, statusText;
    private InputField nameField;
    private readonly Image[] rowBacks = new Image[Rows], rowTrophies = new Image[Rows];
    private readonly Text[] rowRanks = new Text[Rows], rowNames = new Text[Rows], rowDistances = new Text[Rows];
    private Sprite rounded, trophy;

    private void Start()
    {
        if (game == null) game = GetComponent<TwinSwingGame>();
        if (game == null) { enabled = false; return; }
        Load();
        Build();
        game.Crashed += OnCrash;
        game.RunReset += Hide;
    }

    private void OnDestroy()
    {
        if (game == null) return;
        game.Crashed -= OnCrash;
        game.RunReset -= Hide;
        game.ResultsOpen = game.TextEntryOpen = false;
    }

    [ContextMenu("Clear saved leaderboard")]
    private void Clear()
    {
        board = new Board();
        PlayerPrefs.DeleteKey(SaveKey); PlayerPrefs.DeleteKey(NameKey); PlayerPrefs.Save();
    }

    // ---------- Flow ----------

    private void OnCrash(Vector3 position)
    {
        distance = Mathf.FloorToInt(game.DistanceTravelled);
        // Claim the keyboard straight away so a held or mashed Space can't skip the results.
        game.ResultsOpen = true;
        SetPhase(Phase.Waiting);
    }

    private void Hide()
    {
        if (root == null) return;
        game.ResultsOpen = game.TextEntryOpen = false;
        SetPhase(Phase.Hidden);
    }

    private void Update()
    {
        phaseAge += Time.unscaledDeltaTime;
        if (phase == Phase.Waiting && phaseAge >= showDelay)
        {
            if (Qualifies(distance)) BeginNaming();
            else ShowRanks(-1, false);
        }
        else if (phase == Phase.Naming)
        {
            if (Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter)) SubmitName();
            else if (!nameField.isFocused) nameField.ActivateInputField();
        }
        else if (phase == Phase.Ranks && phaseAge > .5f &&
                 (Input.GetKeyDown(game.actionKey) || Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter)))
            Retry();
    }

    /// <summary>A run makes the board when there is a free place or it beats tenth place.</summary>
    private bool Qualifies(int run) => run > 0 && (board.entries.Count < Rows || run > board.entries[Rows - 1].distance);

    private void BeginNaming()
    {
        SetPhase(Phase.Naming);
        bool first = board.entries.Count == 0, record = !first && distance > board.entries[0].distance;
        statusText.text = record ? "NEW RECORD!" : first ? "FIRST SCORE ON THE BOARD!" : "YOU MADE THE TOP 10!";
        statusText.color = Gold;
        nameField.text = PlayerPrefs.GetString(NameKey, "");
        nameField.ActivateInputField();
        nameField.MoveTextEnd(false);
    }

    private void SubmitName()
    {
        playerName = nameField.text.Trim();
        if (playerName.Length == 0) playerName = "PLAYER";
        PlayerPrefs.SetString(NameKey, playerName);

        var mine = board.entries.Find(e => string.Equals(e.name, playerName, StringComparison.OrdinalIgnoreCase));
        bool improved = mine == null || distance > mine.distance;
        if (mine == null) board.entries.Add(new Entry { name = playerName, distance = distance });
        else if (improved) { mine.name = playerName; mine.distance = distance; }
        // List.Sort is not stable, so ties keep their earlier order by hand: older scores stay ahead.
        var order = new List<Entry>(board.entries);
        board.entries.Sort((a, b) => a.distance != b.distance ? b.distance.CompareTo(a.distance) : order.IndexOf(a).CompareTo(order.IndexOf(b)));
        if (board.entries.Count > Rows) board.entries.RemoveRange(Rows, board.entries.Count - Rows);
        Save();

        int rank = board.entries.FindIndex(e => string.Equals(e.name, playerName, StringComparison.OrdinalIgnoreCase));
        ShowRanks(rank, improved);
    }

    private void ShowRanks(int playerRow, bool improved)
    {
        SetPhase(Phase.Ranks);
        if (playerRow >= 0)
        {
            statusText.text = improved ? $"YOUR RANK  #{playerRow + 1}"
                : $"YOUR RANK  #{playerRow + 1}   ·   BEST {board.entries[playerRow].distance} m";
            statusText.color = playerRow == 0 ? Gold : playerRow == 1 ? Silver : playerRow == 2 ? Bronze : Color.white;
        }
        else
        {
            statusText.text = board.entries.Count >= Rows
                ? $"Reach {board.entries[Rows - 1].distance + 1} m to make the top 10" : "Swing further to get on the board";
            statusText.color = Soft;
        }

        for (int i = 0; i < Rows; i++)
        {
            bool filled = i < board.entries.Count, mine = i == playerRow;
            Color medal = i == 0 ? Gold : i == 1 ? Silver : Bronze;
            rowTrophies[i].enabled = filled && i < 3;
            rowTrophies[i].color = medal;
            rowRanks[i].text = filled && i < 3 ? "" : (i + 1).ToString(CultureInfo.InvariantCulture);
            rowNames[i].text = filled ? board.entries[i].name : "—";
            rowDistances[i].text = filled ? board.entries[i].distance.ToString(CultureInfo.InvariantCulture) + " m" : "";
            // The player's own row is white on its gold highlight; a medal color would wash out there.
            Color ink = !filled ? new Color(Soft.r, Soft.g, Soft.b, .35f) : mine ? Color.white : i < 3 ? medal : Color.white;
            rowRanks[i].color = filled ? Soft : ink;
            rowNames[i].color = rowDistances[i].color = ink;
            rowNames[i].fontStyle = rowDistances[i].fontStyle = mine || (filled && i < 3) ? FontStyle.Bold : FontStyle.Normal;
            rowBacks[i].color = mine ? new Color(Gold.r, Gold.g, Gold.b, .26f) : i % 2 == 0 ? RowColor : Color.clear;
        }
    }

    private void Retry()
    {
        Hide();
        game.Retry();
    }

    private void SetPhase(Phase next)
    {
        phase = next; phaseAge = 0;
        bool shown = next == Phase.Naming || next == Phase.Ranks;
        root.SetActive(shown);
        nameGroup.SetActive(next == Phase.Naming);
        ranksGroup.SetActive(next == Phase.Ranks);
        game.TextEntryOpen = next == Phase.Naming;
        if (shown) distanceText.text = distance.ToString(CultureInfo.InvariantCulture) + " m";
    }

    // ---------- Saving ----------

    private void Load()
    {
        string json = PlayerPrefs.GetString(SaveKey, "");
        if (json.Length > 0)
        {
            try { board = JsonUtility.FromJson<Board>(json) ?? new Board(); }
            catch (ArgumentException) { board = new Board(); }
        }
        if (board.entries == null) board.entries = new List<Entry>();
        board.entries.RemoveAll(e => e == null || string.IsNullOrEmpty(e.name));
    }

    private void Save()
    {
        PlayerPrefs.SetString(SaveKey, JsonUtility.ToJson(board));
        PlayerPrefs.Save();
    }

    // ---------- Building ----------

    private void Build()
    {
        var font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        rounded = TwinlineGuide.RoundedSprite();
        trophy = TrophySprite();

        root = new GameObject("Leaderboard (runtime)");
        root.transform.SetParent(transform, false);
        var canvas = root.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 60; // above the HUD and the guide
        var scaler = root.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1600, 900);
        scaler.matchWidthOrHeight = 1f;
        root.AddComponent<GraphicRaycaster>();

        // A dim layer that also stops clicks reaching the HUD underneath.
        var dim = Box(root.transform, "Dim", Vector2.zero, Vector2.zero, new Color(.03f, .05f, .2f, .6f), false);
        dim.rectTransform.anchorMin = Vector2.zero; dim.rectTransform.anchorMax = Vector2.one;
        dim.raycastTarget = true;

        var card = Box(root.transform, "Card", Vector2.zero, new Vector2(760, 820), PanelColor, true).transform;
        var stripe = Box(card, "Accent", Vector2.zero, new Vector2(760, 8), Gold, true).rectTransform;
        stripe.anchorMin = stripe.anchorMax = new Vector2(.5f, 1); stripe.anchoredPosition = new Vector2(0, -4);

        Label(card, font, "FINAL DISTANCE", 24, TextAnchor.MiddleCenter, new Vector2(0, 362), new Vector2(600, 34), Soft);
        distanceText = Label(card, font, "", 76, TextAnchor.MiddleCenter, new Vector2(0, 302), new Vector2(700, 90), Gold);
        distanceText.fontStyle = FontStyle.Bold;
        statusText = Label(card, font, "", 30, TextAnchor.MiddleCenter, new Vector2(0, 232), new Vector2(720, 44), Color.white);
        statusText.fontStyle = FontStyle.Bold;

        // Name entry.
        nameGroup = Group(card, "Name entry");
        Label(nameGroup.transform, font, "ENTER YOUR NAME", 26, TextAnchor.MiddleCenter, new Vector2(0, 110), new Vector2(600, 36), Soft);
        var fieldBack = Box(nameGroup.transform, "Name field", new Vector2(0, 40), new Vector2(440, 72), new Color(1f, 1f, 1f, .96f), true);
        fieldBack.raycastTarget = true;
        var typed = Label(fieldBack.transform, font, "", 36, TextAnchor.MiddleCenter, Vector2.zero, new Vector2(400, 60), new Color(.08f, .12f, .36f), false);
        typed.supportRichText = false; typed.fontStyle = FontStyle.Bold;
        var hint = Label(fieldBack.transform, font, "Your name", 32, TextAnchor.MiddleCenter, Vector2.zero, new Vector2(400, 60), new Color(.08f, .12f, .36f, .35f), false);
        hint.fontStyle = FontStyle.Italic;
        nameField = fieldBack.gameObject.AddComponent<InputField>();
        nameField.textComponent = typed; nameField.placeholder = hint; nameField.targetGraphic = fieldBack;
        nameField.lineType = InputField.LineType.SingleLine; nameField.characterLimit = nameLength;
        nameField.caretColor = nameField.selectionColor = new Color(.2f, .35f, .9f, .6f);
        nameField.customCaretColor = true; nameField.caretWidth = 3;
        Button(nameGroup.transform, font, "SAVE", new Vector2(0, -56), new Vector2(240, 64), SubmitName);
        Label(nameGroup.transform, font, "ENTER to save", 22, TextAnchor.MiddleCenter, new Vector2(0, -112), new Vector2(400, 30), new Color(Soft.r, Soft.g, Soft.b, .7f));

        // Top ten.
        ranksGroup = Group(card, "Top ten");
        for (int i = 0; i < Rows; i++)
        {
            float y = 174 - i * 45;
            rowBacks[i] = Box(ranksGroup.transform, "Row " + (i + 1), new Vector2(0, y), new Vector2(680, 41), RowColor, true);
            var row = rowBacks[i].transform;
            rowTrophies[i] = Box(row, "Trophy", new Vector2(-296, 0), new Vector2(36, 36), Gold, false);
            rowTrophies[i].sprite = trophy; rowTrophies[i].type = Image.Type.Simple;
            rowRanks[i] = Label(row, font, "", 26, TextAnchor.MiddleCenter, new Vector2(-296, 0), new Vector2(60, 40), Soft);
            rowNames[i] = Label(row, font, "", 28, TextAnchor.MiddleLeft, new Vector2(-50, 0), new Vector2(400, 40), Color.white);
            rowNames[i].supportRichText = false; rowNames[i].horizontalOverflow = HorizontalWrapMode.Overflow;
            rowDistances[i] = Label(row, font, "", 28, TextAnchor.MiddleRight, new Vector2(232, 0), new Vector2(180, 40), Color.white);
        }
        Button(ranksGroup.transform, font, "RETRY", new Vector2(0, -302), new Vector2(300, 66), Retry);
        Label(ranksGroup.transform, font, "or press SPACE", 22, TextAnchor.MiddleCenter, new Vector2(0, -358), new Vector2(400, 30), new Color(Soft.r, Soft.g, Soft.b, .7f));

        SetPhase(Phase.Hidden);
    }

    private static GameObject Group(Transform parent, string name)
    {
        var obj = new GameObject(name, typeof(RectTransform));
        obj.transform.SetParent(parent, false);
        return obj;
    }

    private Image Box(Transform parent, string name, Vector2 position, Vector2 size, Color color, bool round)
    {
        var obj = new GameObject(name, typeof(RectTransform), typeof(Image));
        obj.transform.SetParent(parent, false);
        var rect = (RectTransform)obj.transform;
        rect.anchorMin = rect.anchorMax = new Vector2(.5f, .5f);
        rect.sizeDelta = size; rect.anchoredPosition = position;
        var image = obj.GetComponent<Image>();
        if (round) { image.sprite = rounded; image.type = Image.Type.Sliced; }
        image.color = color; image.raycastTarget = false;
        return image;
    }

    private static Text Label(Transform parent, Font font, string words, int size, TextAnchor align, Vector2 position, Vector2 box, Color color, bool outline = true)
    {
        var obj = new GameObject("Text", typeof(RectTransform), typeof(Text));
        obj.transform.SetParent(parent, false);
        var rect = (RectTransform)obj.transform;
        rect.anchorMin = rect.anchorMax = new Vector2(.5f, .5f);
        rect.sizeDelta = box; rect.anchoredPosition = position;
        var text = obj.GetComponent<Text>();
        text.font = font; text.fontSize = size; text.alignment = align; text.text = words; text.color = color;
        text.horizontalOverflow = HorizontalWrapMode.Overflow; text.verticalOverflow = VerticalWrapMode.Overflow;
        text.raycastTarget = false;
        if (outline) obj.AddComponent<Outline>().effectColor = new Color(.04f, .07f, .28f, .5f);
        return text;
    }

    private void Button(Transform parent, Font font, string words, Vector2 position, Vector2 size, UnityEngine.Events.UnityAction pressed)
    {
        var back = Box(parent, words + " button", position, size, Gold, true);
        back.raycastTarget = true;
        var button = back.gameObject.AddComponent<Button>();
        button.targetGraphic = back;
        var colors = button.colors;
        colors.highlightedColor = new Color(1f, .95f, .75f); colors.pressedColor = new Color(.85f, .7f, .2f);
        button.colors = colors;
        // The keyboard already drives this screen; without this, Space would also "click" a selected button.
        button.navigation = new Navigation { mode = Navigation.Mode.None };
        button.onClick.AddListener(pressed);
        var label = Label(back.transform, font, words, 32, TextAnchor.MiddleCenter, Vector2.zero, size, new Color(.1f, .14f, .4f), false);
        label.fontStyle = FontStyle.Bold;
    }

    /// <summary>A white trophy drawn into a small texture, tinted gold, silver or bronze per row.</summary>
    private static Sprite TrophySprite()
    {
        const int size = 64, samples = 3;
        var texture = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, name = "Trophy" };
        var pixels = new Color32[size * size];
        for (int py = 0; py < size; py++)
            for (int px = 0; px < size; px++)
            {
                int hits = 0;
                for (int sy = 0; sy < samples; sy++)
                    for (int sx = 0; sx < samples; sx++)
                    {
                        float x = ((px + (sx + .5f) / samples) / size) * 2 - 1, y = ((py + (sy + .5f) / samples) / size) * 2 - 1;
                        if (InTrophy(Mathf.Abs(x), y)) hits++;
                    }
                pixels[py * size + px] = new Color32(255, 255, 255, (byte)(255 * hits / (samples * samples)));
            }
        texture.SetPixels32(pixels); texture.Apply();
        return Sprite.Create(texture, new Rect(0, 0, size, size), new Vector2(.5f, .5f), 100);
    }

    /// <summary>The trophy outline in a -1..1 square, mirrored left to right (x is already absolute).</summary>
    private static bool InTrophy(float x, float y)
    {
        if (y >= .3f && y <= .88f && x <= .46f) return true;                                   // cup
        if (y >= .02f && y < .3f && x <= .46f * Mathf.Sqrt(Mathf.Clamp01((y - .02f) / .28f))) return true; // rounded cup bottom
        float handle = Vector2.Distance(new Vector2(x, y), new Vector2(.5f, .56f));
        if (x > .46f && handle >= .16f && handle <= .29f) return true;                         // handles
        if (y >= -.4f && y < .04f && x <= .09f) return true;                                   // stem
        if (y >= -.62f && y < -.4f && x <= .32f) return true;                                  // base
        return y >= -.82f && y < -.62f && x <= .46f;                                           // foot
    }
}
