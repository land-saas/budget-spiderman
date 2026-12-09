using System.Globalization;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Teaches the swing: a how-to-play panel before each run, short prompts until the
/// player has done each move a few times, a gem/streak counter, "perfect" popups and
/// a tip after each crash. Builds its own overlay Canvas so the saved HUD is untouched.
/// </summary>
[DefaultExecutionOrder(110)]
public sealed class TwinlineGuide : MonoBehaviour
{
    public TwinSwingGame game;
    [Tooltip("Prompts stop once the player has grabbed and launched this many times.")]
    [Min(0)] public int promptRepetitions = 3;
    [Tooltip("Shows the short tips at the bottom of the screen during a run (\"TAP SPACE to grab...\").")]
    public bool showPrompts = false;
    [Tooltip("Shows the how-to-play panel on the start screen. It can always be opened with H between runs.")]
    public bool showHowToPlayOnStart = false;
    [Tooltip("Shows a tip about what went wrong after a crash.")]
    public bool showCrashTips = false;
    [Tooltip("Shows \"ROPE SLIPPED\" when you hang on one anchor too long.")]
    public bool showSlipMessage = false;
    [Tooltip("Counts 3, 2, 1 above the ball in the last seconds before the rope slips and you drop.")]
    public bool showSlipCountdown = true;
    public KeyCode helpKey = KeyCode.H;

    private const string HowToPlay =
        "<color=#FFE45C>1  TAP SPACE</color>  to grab the glowing anchor.\n" +
        "     The rope keeps your speed and turns it into a swing.\n\n" +
        "<color=#FFE45C>2  HOLD SPACE</color>  to charge. The ring around you fills.\n\n" +
        "<color=#FFE45C>3  LET GO</color>  to launch. The arc shows where you will fly.\n" +
        "     More charge = farther.\n\n" +
        "<color=#FFD140>PERFECT</color>  Charge at least halfway and let go when the\n" +
        "     arc runs through the <color=#FFD140>coins</color>. The arc turns gold.\n" +
        "     A perfect collects every coin and is always safe.\n" +
        "     Charge on that swing: hold too long and the ring goes red.\n" +
        "     An anchor's center flashes <color=#FF6B8A>red</color> if your arc would hit it.\n" +
        "     On a rope, you can swing through other anchors safely.\n" +
        "     Perfect streaks raise coin value. Coins speed up the game.\n\n" +
        "Don't hang around: after <b>2 swings</b> the rope turns red and slips.\n" +
        "Stay between the <color=#FF6B8A>red lines</color>.   <color=#C6D2FF>M · music on/off</color>";

    private static readonly Color PanelColor = new Color(.12f, .19f, .5f, .94f);
    private static readonly Color PillColor = new Color(.15f, .26f, .62f, .86f);
    private static readonly Color Accent = new Color(1f, .82f, .25f);

    private Canvas canvas;
    private Text panelText, promptText, statsText, popupText, tipText, slipCountText, speedText;
    private int shownSlipCount;
    private float slipCountAge;
    private GameObject panel;
    private RectTransform promptPill, statsPill, tipPill;
    private Sprite rounded;
    private bool helpOpen;

    private void Start()
    {
        if (game == null) game = GetComponent<TwinSwingGame>();
        Build();
    }

    private void Build()
    {
        var font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        rounded = RoundedSprite();
        var root = new GameObject("Swing Guide (runtime)");
        root.transform.SetParent(transform, false);
        canvas = root.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 50;
        var scaler = root.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1600, 900);
        scaler.matchWidthOrHeight = 1f;

        // How-to-play card: rounded dark panel, gold title and rule, roomy body text.
        var card = Box(root.transform, "How to play", new Vector2(0, 40), new Vector2(780, 640), PanelColor);
        panel = card.gameObject;
        var stripe = Box(card, "Accent", Vector2.zero, new Vector2(780, 8), Accent);
        stripe.anchorMin = stripe.anchorMax = new Vector2(.5f, 1); stripe.anchoredPosition = new Vector2(0, -4);
        var title = Label(card, font, 44, TextAnchor.MiddleCenter, new Vector2(0, 268), new Vector2(700, 60));
        title.text = "HOW TO SWING"; title.color = Accent; title.fontStyle = FontStyle.Bold;
        Box(card, "Rule", new Vector2(0, 230), new Vector2(120, 3), new Color(Accent.r, Accent.g, Accent.b, .6f));
        panelText = Label(card, font, 23, TextAnchor.UpperLeft, new Vector2(0, -50), new Vector2(680, 520));
        panelText.lineSpacing = 1.12f;
        panelText.text = HowToPlay;

        promptPill = Box(root.transform, "Prompt", new Vector2(0, -360), new Vector2(600, 58), PillColor);
        promptText = Label(promptPill, font, 28, TextAnchor.MiddleCenter, Vector2.zero, new Vector2(1200, 58));
        statsPill = Box(root.transform, "Stats", Vector2.zero, new Vector2(360, 58), PillColor);
        statsPill.anchorMin = statsPill.anchorMax = statsPill.pivot = new Vector2(1, 1);
        statsPill.anchoredPosition = new Vector2(-104, -22); // left of the HUD's pause button
        statsText = Label(statsPill, font, 26, TextAnchor.MiddleCenter, Vector2.zero, new Vector2(600, 58));
        statsText.fontStyle = FontStyle.Bold;
        tipPill = Box(root.transform, "Crash tip", new Vector2(0, 120), new Vector2(900, 110), PanelColor);
        tipText = Label(tipPill, font, 27, TextAnchor.MiddleCenter, Vector2.zero, new Vector2(1100, 110));
        popupText = Label(root.transform, font, 60, TextAnchor.MiddleCenter, new Vector2(0, 230), new Vector2(900, 100));
        popupText.fontStyle = FontStyle.Bold;
        speedText = Label(root.transform, font, 52, TextAnchor.MiddleCenter, new Vector2(0, 150), new Vector2(900, 80));
        speedText.fontStyle = FontStyle.Bold;
        slipCountText = Label(root.transform, font, 84, TextAnchor.MiddleCenter, Vector2.zero, new Vector2(200, 120));
        slipCountText.fontStyle = FontStyle.Bold;
        var slipOutline = slipCountText.GetComponent<Outline>();
        slipOutline.effectColor = new Color(.25f, 0f, .05f, .9f);
        slipOutline.effectDistance = new Vector2(3, -3);
    }

    private RectTransform Box(Transform parent, string name, Vector2 position, Vector2 size, Color color)
    {
        var obj = new GameObject(name, typeof(RectTransform), typeof(Image));
        obj.transform.SetParent(parent, false);
        var rect = (RectTransform)obj.transform;
        rect.anchorMin = rect.anchorMax = new Vector2(.5f, .5f);
        rect.sizeDelta = size; rect.anchoredPosition = position;
        var image = obj.GetComponent<Image>();
        image.sprite = rounded; image.type = Image.Type.Sliced; image.color = color;
        image.raycastTarget = false;
        return rect;
    }

    /// <summary>A small rounded-rectangle texture, nine-sliced so any box keeps crisp corners.</summary>
    internal static Sprite RoundedSprite()
    {
        const int size = 64, radius = 29;
        var texture = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, name = "Rounded" };
        var pixels = new Color32[size * size];
        for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float cx = Mathf.Clamp(x + .5f, radius, size - radius), cy = Mathf.Clamp(y + .5f, radius, size - radius);
                float d = Vector2.Distance(new Vector2(x + .5f, y + .5f), new Vector2(cx, cy));
                byte a = (byte)(Mathf.Clamp01(radius - d + .5f) * 255);
                pixels[y * size + x] = new Color32(255, 255, 255, a);
            }
        texture.SetPixels32(pixels); texture.Apply();
        return Sprite.Create(texture, new Rect(0, 0, size, size), new Vector2(.5f, .5f), 100, 0,
            SpriteMeshType.FullRect, new Vector4(radius + 2, radius + 2, radius + 2, radius + 2));
    }

    private static Text Label(Transform parent, Font font, int size, TextAnchor align, Vector2 position, Vector2 box)
    {
        var obj = new GameObject("Text", typeof(RectTransform), typeof(Text), typeof(Outline));
        obj.transform.SetParent(parent, false);
        var rect = (RectTransform)obj.transform;
        rect.anchorMin = rect.anchorMax = new Vector2(.5f, .5f);
        rect.sizeDelta = box;
        rect.anchoredPosition = position;
        var text = obj.GetComponent<Text>();
        text.font = font; text.fontSize = size; text.alignment = align;
        text.supportRichText = true; text.color = new Color(.97f, .98f, 1f);
        text.horizontalOverflow = HorizontalWrapMode.Wrap; text.verticalOverflow = VerticalWrapMode.Overflow;
        text.raycastTarget = false;
        obj.GetComponent<Outline>().effectColor = new Color(.06f, .1f, .36f, .45f);
        return text;
    }

    private void Update()
    {
        if (game == null || canvas == null) return;
        var state = game.State;
        bool betweenRuns = state == TwinSwingGame.Mode.Ready || state == TwinSwingGame.Mode.Crashed;
        if (Input.GetKeyDown(helpKey) && betweenRuns && !game.TextEntryOpen) helpOpen = !helpOpen;
        if (!betweenRuns) helpOpen = false;

        panel.SetActive((showHowToPlayOnStart && state == TwinSwingGame.Mode.Ready) || helpOpen);

        statsText.text = state == TwinSwingGame.Mode.Ready ? "" :
            string.Format(CultureInfo.InvariantCulture, "COINS <color=#FFD140>{0}</color>    SPEED <color=#FFD140>x{1:0.##}</color>", game.Score, game.SpeedMultiplier);
        FitPill(statsPill, statsText);

        promptText.text = showPrompts ? Prompt(state) : "";
        FitPill(promptPill, promptText);

        float popup = game.PerfectPopup;
        popupText.text = popup > 0 ? (game.Streak > 1 ? $"PERFECT ×{game.Streak}" : "PERFECT!") : "";
        popupText.color = new Color(1f, .86f, .3f, Mathf.Clamp01(popup * 1.5f));
        popupText.rectTransform.localScale = Vector3.one * (1f + .25f * popup * popup);
        if (showSlipMessage && game.SlipPopup > 0)
        {
            float slip = game.SlipPopup;
            popupText.text = "ROPE SLIPPED";
            popupText.color = new Color(1f, .42f, .52f, Mathf.Clamp01(slip * 1.5f));
            popupText.rectTransform.localScale = Vector3.one * (1f + .15f * slip * slip);
        }

        // A quick gold flash of the new speed each time a gem raises it.
        bool speedUp = state == TwinSwingGame.Mode.Flying && game.SpeedPopup > 0;
        speedText.text = speedUp ? string.Format(CultureInfo.InvariantCulture, "{0:0.##}x Speed!", game.SpeedMultiplier) : "";
        if (speedUp)
        {
            float fresh = game.speedPopupTime > 0 ? Mathf.Clamp01(game.SpeedPopup / game.speedPopupTime) : 0;
            speedText.color = new Color(1f, .82f, .25f);
            speedText.rectTransform.localScale = Vector3.one * (1f + .2f * fresh);
        }

        UpdateSlipCountdown(state);

        tipText.text = showCrashTips && state == TwinSwingGame.Mode.Crashed && !helpOpen ? CrashTip() + "\n<size=21><color=#C6D2FF>H · how to play</color></size>" : "";
        tipPill.gameObject.SetActive(tipText.text.Length > 0);
        if (tipPill.gameObject.activeSelf)
            tipPill.sizeDelta = new Vector2(Mathf.Min(1100, tipText.preferredWidth + 70), tipText.preferredHeight + 40);
    }

    /// <summary>A red 3, 2, 1 that follows the ball and pops on each new number as the rope is about to slip.</summary>
    private void UpdateSlipCountdown(TwinSwingGame.Mode state)
    {
        bool numbers = showSlipCountdown && game.slipWarning != TwinSwingGame.SlipWarningStyle.AnchorRing;
        int count = numbers && state == TwinSwingGame.Mode.Flying && game.Attached ? game.SlipCountdown : 0;
        var view = game.sharedCamera != null ? game.sharedCamera : Camera.main;
        if (count <= 0 || view == null || game.player == null)
        {
            slipCountText.text = ""; shownSlipCount = 0;
            return;
        }
        if (count != shownSlipCount) { shownSlipCount = count; slipCountAge = 0; }
        slipCountAge += Time.unscaledDeltaTime;

        Vector3 screen = view.WorldToScreenPoint((Vector3)game.player.position + Vector3.up * 1.05f);
        RectTransformUtility.ScreenPointToLocalPointInRectangle((RectTransform)canvas.transform, screen, null, out Vector2 local);
        slipCountText.rectTransform.anchoredPosition = local;

        float pop = Mathf.Clamp01(1 - slipCountAge / .22f);
        slipCountText.text = count.ToString(CultureInfo.InvariantCulture);
        // Each number lands big and settles; the last one stays hotter and keeps pulsing.
        float pulse = count == 1 ? .08f * Mathf.Abs(Mathf.Sin(Time.unscaledTime * 16)) : 0;
        slipCountText.rectTransform.localScale = Vector3.one * (1 + .7f * pop * pop + pulse);
        slipCountText.color = Color.Lerp(new Color(1f, .22f, .3f), Color.white, pop * .8f);
    }

    /// <summary>Sizes a pill to its text and hides it when there is nothing to say.</summary>
    private static void FitPill(RectTransform pill, Text text)
    {
        bool show = text.text.Length > 0;
        pill.gameObject.SetActive(show);
        if (show) pill.sizeDelta = new Vector2(text.preferredWidth + 56, pill.sizeDelta.y);
    }

    private string Prompt(TwinSwingGame.Mode state)
    {
        if (state == TwinSwingGame.Mode.Countdown) return "Hold SPACE to grab the first anchor as soon as it starts";
        if (state != TwinSwingGame.Mode.Flying) return "";
        if (game.Attached)
        {
            if (game.TotalChargedLaunches >= promptRepetitions && !game.Charging) return "";
            if (game.Charging)
                return game.LaunchWouldBePerfect ? "<color=#FFD140>Gold arc: let go now for every coin</color>"
                     : game.LaunchHazard != null ? "<color=#FF6B8A>Red: letting go now hits that anchor</color>"
                     : "Let go when the arc runs through the coins";
            return "HOLD SPACE to charge your launch";
        }
        if (game.TotalGrabs < promptRepetitions)
            return game.AnchorInReach ? "TAP SPACE to grab the glowing anchor" : "Fly toward an anchor until it glows";
        return "";
    }

    private string CrashTip()
    {
        if (game.LastCrashReason.Contains("boundary"))
            return game.LastCrashWasHigh
                ? "Too high. Use less charge, or let go a little earlier in the upswing."
                : "Fell too low. Grab the next glowing anchor sooner, or charge longer for more distance.";
        return "Hit an anchor's center. Let go when the arc is gold, never when an anchor flashes red.";
    }
}
