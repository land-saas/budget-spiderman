using System.Globalization;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Connects the saved Canvas to the swing game. Typography, positions, colors
/// and artwork are authored in the scene/prefab rather than built by this script.
/// </summary>
[DefaultExecutionOrder(100)]
public sealed class TwinlineHud : MonoBehaviour
{
    public TwinSwingGame game;
    public Text distanceText;
    public Text countdownText;
    public Button actionButton;
    public Text actionLabel;
    public Image flashImage;
    public CanvasGroup readyGroup;
    public CanvasGroup flashGroup;
    [Tooltip("The pause button, shown only during a run.")]
    public CanvasGroup pauseGroup;
    [Tooltip("The dimmed \"PAUSED\" overlay.")]
    public CanvasGroup pausedGroup;

    [Header("Editable interface text")]
    public string beginText = "PRESS SPACE TO BEGIN";
    public string retryText = "PRESS SPACE TO RETRY";
    [Tooltip("Shown during a run until the first anchor has been grabbed.")]
    public string hookText = "PRESS SPACE TO HOOK";
    public string resumeText = "PRESS SPACE TO RESUME";
    public string distanceFormat = "DIST {0:000}m";

    private void OnEnable() => Refresh();
    private void LateUpdate() => Refresh();

    public void Refresh()
    {
        if (game == null) return;

        if (distanceText != null)
            distanceText.text = string.Format(CultureInfo.InvariantCulture, distanceFormat,
                Mathf.FloorToInt(game.DistanceTravelled));

        bool running = game.State == TwinSwingGame.Mode.Flying || game.State == TwinSwingGame.Mode.Countdown;
        bool paused = game.Paused;
        // The prompt doubles as a button between runs and while paused. During a run it is
        // only a hint, and it goes away for good after the first grab.
        // The results screen has its own Retry button, so the prompt steps aside for it.
        bool actionVisible = (!running || paused) && !game.ResultsOpen;
        bool hintVisible = running && !paused && game.TotalGrabs == 0 && !string.IsNullOrEmpty(hookText);
        if (readyGroup != null)
        {
            readyGroup.alpha = actionVisible || hintVisible ? 1f : 0f;
            readyGroup.interactable = actionVisible;
            readyGroup.blocksRaycasts = actionVisible;
        }
        else if (actionButton != null) actionButton.gameObject.SetActive(actionVisible);
        if (actionButton != null) actionButton.interactable = actionVisible;
        if (actionLabel != null)
            actionLabel.text = paused ? resumeText : running ? hookText :
                game.State == TwinSwingGame.Mode.Crashed ? retryText : beginText;

        if (pauseGroup != null)
        {
            pauseGroup.alpha = running ? 1f : .5f; // dimmed between runs, when there is nothing to pause
            pauseGroup.interactable = pauseGroup.blocksRaycasts = running;
        }
        if (pausedGroup != null) pausedGroup.alpha = paused ? 1f : 0f;

        if (countdownText != null)
        {
            bool countdownVisible = game.State == TwinSwingGame.Mode.Countdown;
            countdownText.gameObject.SetActive(countdownVisible);
            if (countdownVisible)
                countdownText.text = Mathf.CeilToInt(game.CountdownRemaining).ToString(CultureInfo.InvariantCulture);
        }

        // A separate CanvasGroup changes only effect opacity. The Image color,
        // sprite, RectTransform and authored alpha remain the user's settings.
        if (flashGroup != null) flashGroup.alpha = Mathf.Clamp01(game.FlashOpacity);
    }

    /// <summary>The Button stores this callback as an ordinary persistent UnityEvent.</summary>
    public void PressAction()
    {
        if (game != null) game.PressAction();
    }

    /// <summary>Called by the pause button.</summary>
    public void PressPause()
    {
        if (game != null) game.TogglePause();
    }
}
