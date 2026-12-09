using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Rope-swing collectathon. Tap Space near an anchor to grab it, hold Space to charge,
/// release to launch. The rope is rigid, so a swing never gains or loses energy by itself:
/// speed only changes through gravity, the gentle forward assist, and the charged launch.
/// </summary>
public sealed class TwinSwingGame : MonoBehaviour
{
    public enum Mode { Ready, Countdown, Flying, Crashed }

    public Mode State { get; private set; }
    public int Score { get; private set; }
    public int Best { get; private set; }
    public float DistanceTravelled { get; private set; }
    public bool Attached => swingJoint!=null;
    /// <summary>Consecutive perfect launches. Resets on a non-perfect launch or a crash.</summary>
    public int Streak { get; private set; }
    /// <summary>Points the next gem is worth: 1 plus the current streak, capped.</summary>
    public int GemValue => 1+Mathf.Min(Streak,maximumStreakBonus);
    /// <summary>Seconds left on the "perfect" popup, counting down from 1.</summary>
    public float PerfectPopup { get; private set; }
    public bool LastLaunchPerfect { get; private set; }
    public bool AnchorInReach { get; private set; }
    public bool Charging => Attached && spaceHolding && pumpCharge>0;
    public bool LaunchWouldBePerfect { get; private set; }
    /// <summary>The anchor whose center the launch arc runs into right now, or null. Letting go now would crash into it.</summary>
    public SwingAnchor LaunchHazard { get; private set; }
    /// <summary>True when the charge was held too long or across a swing, so it can't be perfect.</summary>
    public bool ChargeStale { get; private set; }
    /// <summary>How worn the current rope is, 0 when you grab to 1 when it slips.</summary>
    public float RopeWear { get; private set; }
    /// <summary>How fast the whole game is running: 1 is normal. Gems raise it and it falls back without them.</summary>
    public float SpeedMultiplier { get; private set; }=1f;
    /// <summary>Seconds left on the "speed up" text, counting down from Speed Popup Time.</summary>
    public float SpeedPopup { get; private set; }
    /// <summary>3, 2 or 1 in the last seconds before the rope slips; 0 the rest of the time.</summary>
    public int SlipCountdown { get; private set; }
    /// <summary>Seconds left on the "rope slipped" message, counting down from 1.</summary>
    public float SlipPopup { get; private set; }
    public event Action<Vector3> Slipped;
    /// <summary>The anchor the rope last slipped from; it can't be grabbed until you grab another.</summary>
    public SwingAnchor SlippedAnchor => slippedAnchor;
    public string LastCrashReason { get; private set; } = "";
    public bool LastCrashWasHigh { get; private set; }
    /// <summary>Session totals, kept across retries, so tutorial prompts fade once learned.</summary>
    public int TotalGrabs { get; private set; }
    public int TotalChargedLaunches { get; private set; }
    // Read-only hooks for presentation layers such as TwinlineAtmosphere.
    public IReadOnlyList<SwingAnchor> Anchors => anchors;
    public IReadOnlyList<SwingGemPickup> Gems => gems;
    public SwingAnchor ActiveAnchor => activeAnchor;
    public SwingAnchor HighlightedAnchor { get; private set; }
    public event Action<Vector3> GemCollected;
    public event Action<Vector3,Vector2,bool> Launched;
    public event Action<Vector3> Grabbed;
    public event Action<Vector3> Crashed;
    public event Action RunReset;
    public Rigidbody2D player;
    public Camera sharedCamera;
    public LineRenderer rope;
    [Header("Swing physics")]
    public float gravity=9.4f;
    public float attachRange=7f;
    [HideInInspector] public float scrollSpeed=2.1f; // Legacy serialized value; the course no longer scrolls.
    [Tooltip("Legacy generated-world half-height. In the saved scene, edit the camera Orthographic Size and boundary collider positions directly.")]
    public float corridorHalfHeight=6.1f;
    [HideInInspector] public float anchorSpacing=6.2f; // Legacy: only the opening anchors use it now. See Anchor Spacing Range.
    [HideInInspector] public float gemSpacing=4.6f; // Legacy: gems now follow each anchor's perfect arc.
    [Tooltip("Minimum resting rope length. The elastic spring may compress or stretch around it.")]
    public float minRopeLength=.75f;
    [Tooltip("Maximum resting rope length at attachment, not a rigid extension limit.")]
    public float maxRopeLength=6.8f;
    [HideInInspector] public float swingBoost=0.7f; // Legacy: catching never multiplies velocity.
    [Tooltip("Safety cap for extreme repeated launches. Normal swing momentum is preserved.")]
    [Min(1)] public float maximumPlayerSpeed=12f;
    public float chargeHoldDelay=.16f;
    public float pumpChargeTime=.75f;
    public float lowMomentumSpeed=3f;
    public float minimumPumpImpulse=.4f;
    public float maximumPumpImpulse=2.8f;
    // Legacy elastic-rope settings. The rope is now rigid; these stay serialized so older
    // scenes and validation tools keep loading, but they no longer affect play.
    [HideInInspector] public float ropeFrequency=2.2f;
    [HideInInspector] public float ropeDamping=.3f;
    [HideInInspector] public float holdStretchAcceleration=20f;
    [HideInInspector] public float maximumHoldStretch=.1f;
    [HideInInspector] public float releaseRecoilStrength=.25f;
    [HideInInspector] public float maximumReleaseRecoil=1.2f;
    [Header("Readable swing")]
    [Tooltip("Top speed while on the rope. A rigid rope plus this cap stops momentum from building up by accident.")]
    [Min(1)] public float maximumSwingSpeed=9f;
    [Tooltip("Gentle push along a forward swing whenever you are slower than Swing Assist Speed, so you can never get stuck hanging still.")]
    [Min(0)] public float swingAssist=3.5f;
    [Min(0)] public float swingAssistSpeed=4.5f;
    [Tooltip("Launch speed for a quick release with no charge.")]
    [Min(0)] public float minimumLaunchSpeed=5f;
    [Tooltip("Launch speed at full charge. Launches never stack above this, so repeated launches stay predictable.")]
    [Min(0)] public float maximumLaunchSpeed=10.5f;
    [Tooltip("Tilts every launch slightly upward so releasing at the bottom of a swing still carries you forward.")]
    [Range(0,1)] public float launchLift=.35f;
    [Tooltip("Each anchor's coin path leaves heading forward and up at an angle inside this range.")]
    public Vector2 perfectLaunchAngles=new Vector2(20,70);
    [Tooltip("A perfect needs at least this much charge, as well as an arc through the coins.")]
    [Range(0,1)] public float perfectMinimumCharge=.5f;
    [Tooltip("A launch is perfect only when its arc passes this close to every coin of the anchor, so a perfect always collects them all.")]
    [Min(0)] public float perfectCoinTolerance=.4f;
    [Tooltip("Room a perfect arc keeps from the floor, the ceiling and every anchor center, so a perfect can never crash. Coin paths are built with the same room.")]
    [Min(0)] public float perfectSafetyMargin=.15f;
    [Tooltip("Seconds you can keep holding at full charge and still get a perfect. Hold longer and the charge goes stale.")]
    [Min(0)] public float perfectHoldGrace=.4f;
    [Tooltip("A perfect needs the charge to start on the same swing you let go on. Holding through a change of swing direction goes stale.")]
    public bool perfectNeedsSameSwing=true;
    [Tooltip("Gems are worth 1 + streak, up to this extra amount.")]
    [Min(0)] public int maximumStreakBonus=4;
    [Header("Coins on perfect arcs")]
    [Tooltip("Each anchor gets this many gems, placed along the path a perfect launch from that anchor would fly.")]
    [Range(1,6)] public int gemsPerAnchor=3;
    [Tooltip("Rope lengths the gem arcs are designed for. Each anchor picks one at random.")]
    public Vector2 gemArcRopeLength=new Vector2(2.4f,3.8f);
    [Tooltip("Charge the gem arcs are designed for. Each anchor picks one at random, so some need a fuller charge.")]
    public Vector2 gemArcCharge=new Vector2(.6f,1f);
    [Tooltip("Seconds into the flight where the first gem sits.")]
    [Min(0)] public float gemArcStart=.2f;
    [Tooltip("Seconds of flight between gems on the same arc.")]
    [Min(.05f)] public float gemArcSpacing=.15f;
    [Tooltip("When you grab an anchor, its gems glide once onto its perfect path for your actual rope length. This is how long that glide takes.")]
    [Min(.05f)] public float gemGlideTime=.5f;
    [Tooltip("After a perfect launch, gems within this distance drift gently toward you, forgiving a near miss.")]
    [Min(0)] public float gemMagnetRadius=.75f;
    [Min(0)] public float gemMagnetSpeed=5f;
    [Min(0)] public float gemMagnetTime=.9f;
    [Tooltip("A gem is collected whenever it visibly touches the player, swinging or flying: the distance between their centers, in world units.")]
    [Min(0)] public float gemTouchRadius=.42f;
    [Header("Swing guides")]
    public bool showLaunchArc=true;
    [Min(.2f)] public float launchArcSeconds=1.1f;
    public bool showChargeRing=true;
    public bool showBoundaryLines=true;
    [Tooltip("Flashes an anchor's center red while the launch arc runs into it, warning that letting go now would crash.")]
    public bool showLaunchHazard=true;
    [Header("Speed")]
    [Tooltip("Every gem speeds the whole game up by this much (0.05 = 5%).")]
    [Min(0)] public float speedPerGem=.05f;
    [Tooltip("The fastest the game can get. 1.5 is one and a half times normal speed.")]
    [Min(1)] public float maximumSpeed=1.5f;
    [Tooltip("Seconds without a gem before the speed starts to fall back.")]
    [Min(0)] public float speedHoldTime=2.5f;
    [Tooltip("How much speed is lost each second once it starts falling.")]
    [Min(0)] public float speedLossPerSecond=.04f;
    [Tooltip("Seconds the \"1.05x Speed!\" text stays on screen after a gem.")]
    [Min(0)] public float speedPopupTime=.2f;
    [Header("No hanging around")]
    [Tooltip("Full back-and-forth swings allowed on one anchor before the rope slips and you drop. 0 turns this off.")]
    [Min(0)] public float swingsBeforeSlip=2f;
    [Tooltip("Seconds on one anchor before the rope slips, however you swing. 0 turns this off.")]
    [Min(0)] public float secondsBeforeSlip=7f;
    public enum SlipWarningStyle { AnchorRing, Numbers, Both }
    [Tooltip("How the run-up to a rope slip is shown. Anchor Ring: a thin ring hugging the held anchor, one segment per half swing, easing away as you swing. Numbers: the red 3, 2, 1 above the ball. Both: the two together, for comparing.")]
    public SlipWarningStyle slipWarning=SlipWarningStyle.AnchorRing;
    [Tooltip("Thickness of the anchor ring, in world units.")]
    [Min(.01f)] public float slipRingWidth=.11f;
    [Tooltip("Ring color by stage: with all segments left, then each stage after (with 4 segments: 4, 3, 2 and 1 left).")]
    public Color[] slipStageColors={new Color(1f,.97f,.88f),new Color(1f,.97f,.88f),new Color(1f,.62f,.18f),new Color(1f,.28f,.36f)};
    [Tooltip("How far outside the anchor's own ring the slip ring sits, in world units.")]
    public float slipRingGap=.12f;
    [Tooltip("Adds the on-screen how-to-play panel, prompts, gem counter and streak popups.")]
    public bool showGuide=true;
    [Tooltip("After a crash, shows the final distance, asks for a name when the run makes the top 10, and lists the top 10 with a Retry button.")]
    public bool showLeaderboard=true;
    [Tooltip("Adds the dusk sky, parallax hills, glows, player trail and particle bursts.")]
    public bool showAtmosphere=true;
    [Header("Rope appearance")]
    [Range(4,64)] public int ropeSegments=24;
    [Range(0f,.2f)] public float ropeVisualSlack=.005f;
    [Min(0)] public float ropeVisualGravity=4f;
    [HideInInspector] public float ropeVisualDamping=.97f; // Legacy strand setting.
    public float ChargeAmount => pumpCharge;
    public Vector2 AnchorWorldPosition => anchorWorldPosition;
    /// <summary>The color given to an anchor when it was last placed.</summary>
    public Color AnchorColor(int index)
    {
        if(anchorColors==null || anchorColors.Length==0 || index<0 || index>=anchorColorIndex.Length) return NodeYellow;
        return anchorColors[anchorColorIndex[index]%anchorColors.Length];
    }
    public Color ActiveAnchorColor => AnchorColor(anchors.IndexOf(activeAnchor));
    public const int Seed=4173;
    [Header("Course generation")]
    public int courseSeed=Seed;
    [Tooltip("Pick a new seed every run so the endless course past the opening is different each time.")]
    public bool randomizeCourseEachRun=true;
    public Vector2 anchorHeightRange=new Vector2(-1.6f,4.6f);
    [Tooltip("The gap to the next anchor is picked at random in this range.")]
    public Vector2 anchorSpacingRange=new Vector2(5f,7.6f);
    [Tooltip("The course is built in stretches of this many anchors. Each stretch is either a wander, a run along the bottom, or a run along the top.")]
    public Vector2Int anchorsPerStretch=new Vector2Int(3,5);
    [Tooltip("Wander: each anchor's height is the previous one's, moved up or down by up to this much.")]
    [Min(0)] public float anchorHeightStep=2.6f;
    [Tooltip("Chance that the stretch after a wander is a run hugging the bottom or the top. Dropping into a bottom run is what makes you fly over the anchors.")]
    [Range(0,1)] public float anchorRunChance=.55f;
    [Tooltip("How much the height and spacing still wobble inside a bottom or top run. 0 is a dead-straight line.")]
    [Range(0,1)] public float anchorRunRandomness=.25f;
    [Tooltip("With a hand-placed course, only this many opening anchors keep their saved positions. The rest are generated fresh every run.")]
    [Min(0)] public int authoredOpeningAnchors=3;
    [Tooltip("Each anchor takes one of these colors, never the same as the one before it.")]
    public Color[] anchorColors=
    {
        new Color(1f,.87f,.2f),   // yellow
        new Color(.25f,.88f,1f),  // cyan
        new Color(1f,.45f,.78f),  // pink
        new Color(.5f,.95f,.4f),  // lime
        new Color(.72f,.58f,1f),  // violet
    };
    [HideInInspector] public Vector2 gemHeightRange=new Vector2(-4f,4f); // Legacy.
    [HideInInspector] public float openingSlowDuration=5f;
    [HideInInspector] public float openingScrollMultiplier=.5f;
    [Header("Run timing")]
    [Min(0)] public float startCountdownDuration=1.5f;
    [Min(0)] public float retryDelay=.2f;
    [Header("Camera and visual effects")]
    [Min(0)] public float cameraFollowSpeed=6f;
    [Min(0)] public float cameraMaximumLead=2.8f;
    public float cameraLeadInset=2.2f;
    [Tooltip("How far ahead the camera looks per unit of horizontal speed.")]
    [Min(0)] public float cameraVelocityLead=.35f;
    [Tooltip("The player is never allowed closer than this to the left or right screen edge.")]
    [Min(0)] public float cameraEdgeMargin=2.5f;
    [Min(1)] public float anchorHighlightScale=1.35f;
    [Range(0,2)] public float chargeVisualGrowth=0f;
    [Header("Controls and editable interface")]
    public KeyCode actionKey=KeyCode.Space;
    public TwinlineHud hud;
    public float CountdownRemaining => countdown;
    public float FlashOpacity => flash*.35f;
    public void PressAction() { if(ResultsOpen) return; if(Paused) SetPaused(false); else HandleSpacePressed(); }
    /// <summary>True while the results screen owns the keyboard, so Space and Escape don't act on the game.</summary>
    public bool ResultsOpen { get; set; }
    /// <summary>True while the player is typing a name, so letter shortcuts such as M and H are ignored.</summary>
    public bool TextEntryOpen { get; set; }
    /// <summary>Starts a fresh run from the results screen.</summary>
    public void Retry()
    {
        ResultsOpen=TextEntryOpen=false;
        if(State==Mode.Crashed) { ResetRun();StartRun(); }
    }
    /// <summary>True while a run is frozen by the pause button or the pause key.</summary>
    public bool Paused { get; private set; }
    public KeyCode pauseKey=KeyCode.Escape;
    public void TogglePause() => SetPaused(!Paused);
    public void SetPaused(bool paused)
    {
        if(paused==Paused) return;
        if(paused && State!=Mode.Flying && State!=Mode.Countdown) return;
        Paused=paused;
        Time.timeScale=paused?0:1;
        // A key let go while paused never reached the game: finish that release now.
        if(!paused && spaceHolding && !Input.GetKey(actionKey)) HandleSpaceReleased();
    }
    /// <summary>Kicks the camera shake up to at least this strength (world units).</summary>
    public void AddShake(float amount) => shake=Mathf.Max(shake,amount);
    public static readonly Color PlayerRed=new Color(1f,.24f,.36f);
    public static readonly Color NodeYellow=new Color(1f,.87f,.2f);
    public static readonly Color GemGold=new Color(1f,.76f,.12f);
    public static readonly Color RopeTint=new Color(1f,.95f,.7f);
    private static readonly Color Dark=Color.black;
    private static readonly Color HudPaper=new Color(.95f,.95f,.95f);

    [Header("Saved scene objects")]
    [Tooltip("Use the player, camera, rope and course placed in this scene.")]
    public bool useSceneObjects;
    [Tooltip("Restore the initial scene positions on retry. Spacing fields still control endless recycling.")]
    public bool useAuthoredCourse=true;
    public SwingAnchor[] sceneAnchors;
    public SwingGemPickup[] sceneGems;
    public Transform playerVisual;
    public AudioSource audioSource;
    [Header("Sound library")]
    public AudioClip attachSound,releaseSound,gemSound,crashSound;
    [Tooltip("Played when the ball is shot off the rope. Loudness is Pump Volume.")]
    public AudioClip launchSound;
    [Tooltip("Played on top of the shot when the launch is a perfect.")]
    public AudioClip perfectSound;
    [Tooltip("Played with the gem sound each time a gem raises the speed.")]
    public AudioClip speedSound;
    [Range(0,1)] public float speedVolume=.3f;
    [Range(0,1)] public float perfectVolume=.55f;
    [Range(0,1)] public float attachVolume=.22f;
    [Range(0,1)] public float releaseVolume=.18f;
    [Range(0,1)] public float gemVolume=.24f;
    [Range(0,1)] public float crashVolume=.35f;
    [Range(0,1)] public float pumpVolume=.24f;
    [Header("Optional background music")]
    [Tooltip("Optional. Give this AudioSource an imported track and it plays on loop instead of the generated soundtrack.")]
    public AudioSource musicSource;
    [Tooltip("Plays the built-in generated soundtrack when Music Source has no clip. Press M in play to mute.")]
    public bool playGeneratedSoundtrack=true;
    [Range(0,1)] public float soundtrackVolume=.55f;
    [Tooltip("Echo on the soundtrack's plucked notes. 0 is fully dry.")]
    [Range(0,1)] public float soundtrackEcho=.25f;

    private readonly List<SwingAnchor> anchors=new List<SwingAnchor>();
    private readonly List<SwingGemPickup> gems=new List<SwingGemPickup>();
    private Vector2[] initialAnchorPositions;
    private Vector2 initialPlayerPosition;
    private Vector3 playerVisualScale;
    private Vector3[] anchorRingScales;
    private readonly List<UnityEngine.Object> resources=new List<UnityEngine.Object>();
    private DistanceJoint2D swingJoint;
    private Vector2 anchorWorldPosition;
    private Vector3[] ropePositions;
    private readonly List<BoxCollider2D> boundaries=new List<BoxCollider2D>();
    private readonly List<Vector3> initialBoundaryPositions=new List<Vector3>();
    private SwingAnchor activeAnchor;
    // Anchors the player passes through, with each pair's earlier ignore setting: every anchor
    // while on a rope, and after letting go, any anchor still overlapping until the player is clear.
    private readonly Dictionary<Collider2D,bool> passThroughAnchors=new Dictionary<Collider2D,bool>();
    private readonly List<Collider2D> clearedAnchors=new List<Collider2D>();
    private Collider2D playerCollider;
    private Mesh disc;
    private Material ink;
    private System.Random rng;
    private Vector3 cameraCenter;
    private float countdown,crashAge,flash,shake,runTime,attachPulse,attachRopeLength,spaceHoldAge,pumpCharge;
    private int nextAnchor,nextGem;
    private bool built,spaceHolding,attachedThisPress;
    private GUIStyle labelStyle,hintStyle,countStyle;
    private Material guideInk;
    private LineRenderer launchArc,chargeRing;
    private readonly List<LineRenderer> boundaryLines=new List<LineRenderer>();
    private readonly Vector3[] arcPoints=new Vector3[48];
    private readonly Vector3[] ringPoints=new Vector3[41];
    private int runSeed;
    private int halfSwings,lastSwingSign,chargeStartHalfSwing;
    private float lastSwingTurnTime,halfSwingDuration,speedIdle;
    private enum Stretch { Wander,Low,High }
    private Stretch stretch;
    private int stretchLeft,lastAnchorColor;
    private int[] anchorColorIndex=new int[0];
    private float fullChargeTime;
    private float hangTime;
    private SwingAnchor slippedAnchor;
    // Per-anchor gem arc design: release angle (radians from straight down) and charge.
    private float[] gemArcTheta=new float[0],gemArcDesignCharge=new float[0];
    private Vector3[] gemGlideFrom=new Vector3[0],gemGlideTo=new Vector3[0];
    private float[] gemGlideAge=new float[0];
    private float magnetTimer;
    // Where each anchor's coins sit on its perfect path (collected or not), and that path's launch.
    private Vector3[] coinTargets=new Vector3[0];
    private Vector2[] coinPathStart=new Vector2[0],coinPathVelocity=new Vector2[0];
    private readonly Vector3[] traceScratch=new Vector3[48];
    private Vector2[] traceCenters=new Vector2[0];
    private float[] traceReach=new float[0];
    private LineRenderer hazardDot,hazardRing;
    private const int MaxSlipSegments=8;
    private readonly List<LineRenderer> slipSegments=new List<LineRenderer>();
    private readonly Vector3[] slipArcPoints=new Vector3[24];
    private int slipSegmentsLeft;
    private float slipShown,slipRingAppear,slipRingRadius=.35f;
    private Vector2 slipRingCenter;
    private Color slipRingColor=Color.white;
    private float slipSwell;
    private readonly Vector3[] hazardDotPoints=new Vector3[24],hazardRingPoints=new Vector3[32];

    private void Awake()
    {
        BuildWorld();
        BuildGuides();
        if(showGuide && Application.isPlaying && GetComponent<TwinlineGuide>()==null)
            gameObject.AddComponent<TwinlineGuide>().game=this;
        if(showLeaderboard && Application.isPlaying && GetComponent<TwinlineLeaderboard>()==null)
            gameObject.AddComponent<TwinlineLeaderboard>().game=this;
        if(showAtmosphere && Application.isPlaying && GetComponent<TwinlineAtmosphere>()==null)
            gameObject.AddComponent<TwinlineAtmosphere>().game=this;
        if(Application.isPlaying) StartMusic();
        ResetRun();
    }

    public void BuildWorld()
    {
        if(built) return;
        Time.fixedDeltaTime=.01f;
        Physics2D.gravity=new Vector2(0,-9.81f);
        if(useSceneObjects)
        {
            BindSceneWorld();
            built=true;
            return;
        }
        built=true;
        ink=new Material(Resources.Load<Shader>("FlatInk"));resources.Add(ink);
        disc=DiscMesh();resources.Add(disc);

        var playerObject=new GameObject("Swinger");playerObject.transform.SetParent(transform);
        player=playerObject.AddComponent<Rigidbody2D>();
        player.constraints=RigidbodyConstraints2D.FreezeRotation;
        player.mass=1;player.linearDamping=.02f;player.interpolation=RigidbodyInterpolation2D.Interpolate;
        player.collisionDetectionMode=CollisionDetectionMode2D.Continuous;
        playerObject.AddComponent<CircleCollider2D>().radius=.205f;
        var avatar=playerObject.AddComponent<SwingPlayer>();avatar.game=this;
        playerVisual=Draw("Player body",disc,Vector2.zero,new Vector2(.235f,.235f),PlayerRed,12,playerObject.transform);

        sharedCamera=new GameObject("Shared camera").AddComponent<Camera>();
        sharedCamera.transform.SetParent(transform);sharedCamera.tag="MainCamera";
        sharedCamera.orthographic=true;sharedCamera.orthographicSize=corridorHalfHeight+.5f;
        sharedCamera.clearFlags=CameraClearFlags.SolidColor;sharedCamera.backgroundColor=Dark;
        sharedCamera.rect=new Rect(0,0,1,1);sharedCamera.cullingMask=1<<0;
        playerObject.AddComponent<AudioListener>();

        rope=Stroke("Swing rope",new Vector3[17],.024f,RopeTint,8,transform);
        rope.enabled=false;

        for(int sign=-1;sign<=1;sign+=2)
        {
            var border=new GameObject("Boundary "+sign);border.transform.SetParent(transform);
            border.transform.position=new Vector2(0,sign*(corridorHalfHeight+.5f));
            var collider=border.AddComponent<BoxCollider2D>();collider.size=new Vector2(400,1);
            boundaries.Add(collider);initialBoundaryPositions.Add(border.transform.position);
        }

        for(int n=0;n<8;n++) anchors.Add(CreateAnchor(n));
        for(int n=0;n<anchors.Count*Mathf.Max(1,gemsPerAnchor);n++) gems.Add(CreateGem(n));

        audioSource=gameObject.AddComponent<AudioSource>();audioSource.playOnAwake=false;audioSource.spatialBlend=0;
        attachSound=Tone(420,520,.08f);releaseSound=Tone(680,420,.1f);gemSound=Tone(880,1180,.12f);crashSound=Tone(150,42,.25f);
        playerVisualScale=playerVisual.localScale;
        initialPlayerPosition=new Vector2(0,1.2f);
    }

    private void BindSceneWorld()
    {
        if(player==null || sharedCamera==null || rope==null || playerVisual==null ||
            sceneAnchors==null || sceneAnchors.Length==0 || sceneGems==null || sceneGems.Length==0)
            throw new InvalidOperationException("Twinline scene is missing references. Assign saved objects in the Game inspector.");
        initialAnchorPositions=new Vector2[sceneAnchors.Length];
        anchorRingScales=new Vector3[sceneAnchors.Length];
        for(int i=0;i<sceneAnchors.Length;i++)
        {
            var anchor=sceneAnchors[i];
            if(anchor==null || anchor.body==null || anchor.ring==null)
                throw new InvalidOperationException("A scene anchor needs a body and a visual.");
            anchors.Add(anchor);
            initialAnchorPositions[i]=anchor.transform.position;
            anchorRingScales[i]=anchor.ring.localScale;
        }
        for(int i=0;i<sceneGems.Length;i++)
        {
            var gem=sceneGems[i];
            if(gem==null || gem.visual==null || gem.pickupCollider==null)
                throw new InvalidOperationException("A scene gem needs a visual and a pickup collider.");
            gem.game=this;gems.Add(gem);
        }
        // Every anchor needs its own set of gems; copy the saved gem to fill the pool.
        while(gems.Count<anchors.Count*Mathf.Max(1,gemsPerAnchor))
        {
            var copy=Instantiate(sceneGems[0].gameObject,sceneGems[0].transform.parent);
            copy.name=sceneGems[0].name+" "+gems.Count;
            var gem=copy.GetComponent<SwingGemPickup>();gem.game=this;gems.Add(gem);
        }
        foreach(var root in gameObject.scene.GetRootGameObjects())
            foreach(var collider in root.GetComponentsInChildren<BoxCollider2D>(true))
                if(collider.name.Contains("Boundary") && collider.size.x>=100)
                {
                    boundaries.Add(collider);initialBoundaryPositions.Add(collider.transform.position);
                }
        player.GetComponent<SwingPlayer>().game=this;
        initialPlayerPosition=player.position;
        playerVisualScale=playerVisual.localScale;
        rope.enabled=false;
    }

    private void StartMusic()
    {
        if(musicSource!=null && musicSource.clip!=null)
        {
            musicSource.loop=true;
            if(!musicSource.isPlaying) musicSource.Play();
            return;
        }
        if(!playGeneratedSoundtrack || GetComponentInChildren<TwinlineSoundtrack>()!=null) return;
        var music=new GameObject("Soundtrack (generated)");
        music.transform.SetParent(transform,false);
        music.AddComponent<AudioSource>();
        var track=music.AddComponent<TwinlineSoundtrack>();
        track.game=this;track.atmosphere=GetComponent<TwinlineAtmosphere>();track.volume=soundtrackVolume;track.echo=soundtrackEcho;
    }

    public void ResetRun()
    {
        if(Paused) { Paused=false;Time.timeScale=1; }
        State=Mode.Ready;Score=0;DistanceTravelled=0;runTime=0;nextAnchor=0;nextGem=0;
        Best=PlayerPrefs.GetInt("TwinSwingBest",0);
        rng=new System.Random(runSeed!=0?runSeed:courseSeed);
        countdown=crashAge=flash=shake=attachPulse=spaceHoldAge=pumpCharge=0;
        Streak=0;PerfectPopup=0;LastLaunchPerfect=false;magnetTimer=0;
        SpeedMultiplier=1f;SpeedPopup=0;speedIdle=0;
        RopeWear=0;SlipPopup=0;slippedAnchor=null;halfSwings=0;hangTime=0;
        SlipCountdown=0;lastSwingTurnTime=halfSwingDuration=0;slipRingAppear=0;
        for(int i=0;i<gemGlideAge.Length;i++) gemGlideAge[i]=-1;
        spaceHolding=false;
        ReleaseSwing();
        player.simulated=true;
        player.transform.position=player.position=initialPlayerPosition;
        player.linearVelocity=Vector2.zero;player.angularVelocity=0;
        player.gravityScale=0;
        cameraCenter=CameraTarget();sharedCamera.transform.position=cameraCenter;
        LayoutCourse(0f);
        // Gems are always derived from the anchors, so they sit on each anchor's perfect arc.
        for(int i=0;i<anchors.Count;i++) PlaceGemsForAnchor(i);
        for(int i=0;i<boundaries.Count;i++) boundaries[i].transform.position=initialBoundaryPositions[i];
        Physics2D.SyncTransforms();
        RestoreAnchorCollisions(true);
        LaunchHazard=null;
        RunReset?.Invoke();
    }

    public void StartRun(bool skipCountdown=false)
    {
        runSeed=randomizeCourseEachRun?UnityEngine.Random.Range(1,int.MaxValue):courseSeed;
        ResetRun();
        player.gravityScale=gravity/9.81f;
        player.simulated=skipCountdown;
        if(skipCountdown) State=Mode.Flying;
        else { State=Mode.Countdown;countdown=startCountdownDuration; }
    }

    private void Update()
    {
        if(!ResultsOpen)
        {
            if(Input.GetKeyDown(pauseKey)) TogglePause();
            if(Paused)
            {
                if(Input.GetKeyDown(actionKey)) SetPaused(false);
                return;
            }
            if(Input.GetKeyDown(actionKey)) HandleSpacePressed();
            if(Input.GetKeyUp(actionKey)) HandleSpaceReleased();
        }
        UpdateSpeed(Time.unscaledDeltaTime);
        UpdateHoldCharge(Time.deltaTime);
        if(State==Mode.Crashed) crashAge+=Time.unscaledDeltaTime;
        flash=Mathf.MoveTowards(flash,0,Time.unscaledDeltaTime*2.8f);
        shake=Mathf.MoveTowards(shake,0,Time.unscaledDeltaTime*1.6f);
        attachPulse=Mathf.Max(0,attachPulse-Time.deltaTime);
        PerfectPopup=Mathf.Max(0,PerfectPopup-Time.unscaledDeltaTime);
        SlipPopup=Mathf.Max(0,SlipPopup-Time.unscaledDeltaTime);
    }

    private void FixedUpdate() => Step(Time.fixedDeltaTime);

    private void UpdateHoldCharge(float dt)
    {
        if(State!=Mode.Flying || !Attached || !spaceHolding) return;
        float previousAge=spaceHoldAge;
        spaceHoldAge+=Mathf.Max(0,dt);
        float chargingTime=Mathf.Max(0,spaceHoldAge-Mathf.Max(previousAge,chargeHoldDelay));
        bool starting=pumpCharge<=0 && chargingTime>0;
        pumpCharge=Mathf.MoveTowards(pumpCharge,1f,chargingTime/Mathf.Max(.1f,pumpChargeTime));
        if(starting) { chargeStartHalfSwing=halfSwings;fullChargeTime=0; }
        if(pumpCharge>=1) fullChargeTime+=Mathf.Max(0,dt);
        // Timing matters: sitting on a full charge, or carrying it into the next swing, goes stale.
        ChargeStale=pumpCharge>0 &&
            (fullChargeTime>perfectHoldGrace || (perfectNeedsSameSwing && halfSwings!=chargeStartHalfSwing));
    }

    private void CancelHeldAction()
    {
        spaceHolding=attachedThisPress=false;
        spaceHoldAge=pumpCharge=0;
        fullChargeTime=0;ChargeStale=false;
    }

    private void OnApplicationFocus(bool focused) { if(!focused) ReleaseSwing(); }
    private void OnApplicationPause(bool paused) { if(paused) ReleaseSwing(); }
    private void OnDisable() => ReleaseSwing();

    private void HandleSpacePressed()
    {
        if(State==Mode.Ready) StartRun();
        else if(State==Mode.Crashed && crashAge>retryDelay) { ResetRun();StartRun(); }
        else if(State==Mode.Flying)
        {
            spaceHolding=true;spaceHoldAge=pumpCharge=0;
            attachedThisPress=!Attached;
            if(!Attached) TryAttach();
        }
    }

    private void HandleSpaceReleased()
    {
        if(State==Mode.Flying && spaceHolding && Attached)
        {
            // Tap to grab; any later release (or a charged first hold) launches.
            if(pumpCharge>0 || !attachedThisPress) { Launch();ReleaseSwing(); }
        }
        CancelHeldAction();
    }

    public void ToggleSwing()
    {
        if(Attached) ReleaseSwing();
        else TryAttach();
    }

    public void TryAttach()
    {
        if(Attached || State!=Mode.Flying) return;
        SwingAnchor nearest=null;
        float nearestDistance=attachRange;
        foreach(var anchor in anchors)
        {
            if(anchor==slippedAnchor) continue;
            float distance=Vector2.Distance(player.position,anchor.body.position);
            if(distance<=nearestDistance) { nearest=anchor;nearestDistance=distance; }
        }
        if(nearest==null) return;
        activeAnchor=nearest;
        anchorWorldPosition=nearest.body.position;
        // Cancel any queued scrolling motion before pinning this pivot in world space.
        nearest.body.position=anchorWorldPosition;
        nearest.body.linearVelocity=Vector2.zero;
        nearest.body.angularVelocity=0;
        attachRopeLength=Mathf.Clamp(nearestDistance,minRopeLength,maxRopeLength);
        // Grabbing keeps your speed and turns it into swing: the part of your motion that
        // would pull against the rope is redirected along the swing instead of lost.
        Vector2 radial=player.position-anchorWorldPosition;
        if(radial.sqrMagnitude>.0001f)
        {
            Vector2 tangent=SwingTangent(radial.normalized,player.linearVelocity);
            player.linearVelocity=tangent*player.linearVelocity.magnitude;
        }
        player.linearVelocity=Vector2.ClampMagnitude(player.linearVelocity,Mathf.Max(1,maximumSwingSpeed));
        swingJoint=player.gameObject.AddComponent<DistanceJoint2D>();
        swingJoint.connectedBody=null;
        swingJoint.autoConfigureConnectedAnchor=false;
        swingJoint.autoConfigureDistance=false;
        swingJoint.anchor=Vector2.zero;
        swingJoint.connectedAnchor=anchorWorldPosition;
        swingJoint.distance=attachRopeLength;
        swingJoint.maxDistanceOnly=false;
        swingJoint.enableCollision=false;
        swingJoint.breakForce=Mathf.Infinity;
        // On a rope you can't crash into any anchor: a long swing may sweep through the next one.
        PassThroughAllAnchors();
        rope.enabled=true;
        ResetRopeVisual();
        attachPulse=.35f;
        TotalGrabs++;
        RetargetGemsOnGrab();
        halfSwings=0;lastSwingSign=0;hangTime=0;RopeWear=0;slippedAnchor=null;
        SlipCountdown=0;lastSwingTurnTime=halfSwingDuration=0;
        slipSegmentsLeft=SlipSegmentCount();slipShown=slipSegmentsLeft;slipRingAppear=0;slipSwell=0;
        slipRingColor=SlipStageColor(slipSegmentsLeft,slipSegmentsLeft);
        Grabbed?.Invoke(anchorWorldPosition);
        Play(attachSound,attachVolume);
    }

    public void ReleaseSwing()
    {
        // Anchors become solid again, except one you are still inside: it stays passable until you are clear of it.
        RestoreAnchorCollisions(false);
        activeAnchor=null;
        CancelHeldAction();
        ropePositions=null;
        if(swingJoint!=null)
        {
            swingJoint.enabled=false;
            if(Application.isPlaying) Destroy(swingJoint);
            else DestroyImmediate(swingJoint);
            swingJoint=null;
            Play(releaseSound,releaseVolume);
        }
        if(rope!=null) rope.enabled=false;
    }

    private Collider2D PlayerCollider
    {
        get { if(playerCollider==null && player!=null) playerCollider=player.GetComponent<Collider2D>(); return playerCollider; }
    }

    /// <summary>Lets the player pass through every anchor, remembering each pair's earlier setting.</summary>
    private void PassThroughAllAnchors()
    {
        var own=PlayerCollider;
        if(own==null) return;
        foreach(var anchor in anchors)
        {
            var collider=anchor.GetComponent<Collider2D>();
            if(collider==null || passThroughAnchors.ContainsKey(collider)) continue;
            passThroughAnchors[collider]=Physics2D.GetIgnoreCollision(own,collider);
            Physics2D.IgnoreCollision(own,collider,true);
        }
    }

    /// <summary>
    /// Makes pass-through anchors solid again. Unless all is set, an anchor the player still
    /// overlaps stays passable, so letting go inside one never crashes on the spot.
    /// </summary>
    private void RestoreAnchorCollisions(bool all)
    {
        if(passThroughAnchors.Count==0) return;
        var own=PlayerCollider;
        clearedAnchors.Clear();
        foreach(var pair in passThroughAnchors)
        {
            var collider=pair.Key;
            if(all || collider==null || own==null ||
               ((Vector2)collider.transform.position-player.position).magnitude>ContactDistance(collider)+.05f)
                clearedAnchors.Add(collider);
        }
        foreach(var collider in clearedAnchors)
        {
            if(collider!=null && own!=null) Physics2D.IgnoreCollision(own,collider,passThroughAnchors[collider]);
            passThroughAnchors.Remove(collider);
        }
    }

    /// <summary>Distance between the player's and an anchor's centers at which they touch.</summary>
    private float ContactDistance(Collider2D anchorCollider) => ColliderRadius(anchorCollider)+ColliderRadius(PlayerCollider);

    private static float ColliderRadius(Collider2D collider)
    {
        if(collider==null) return 0;
        if(collider is CircleCollider2D circle)
        {
            Vector3 scale=circle.transform.lossyScale;
            return circle.radius*Mathf.Max(Mathf.Abs(scale.x),Mathf.Abs(scale.y));
        }
        return Mathf.Max(collider.bounds.extents.x,collider.bounds.extents.y);
    }

    public void CollectGem(SwingGemPickup gem)
    {
        if(gem.collected || State!=Mode.Flying) return;
        gem.collected=true;
        gem.visual.gameObject.SetActive(false);
        gem.pickupCollider.enabled=false;
        Score+=GemValue;
        flash=.08f;
        GemCollected?.Invoke(gem.transform.position);
        Play(gemSound,gemVolume);
        if(speedPerGem>0)
        {
            SpeedMultiplier=Mathf.Min(Mathf.Max(1f,maximumSpeed),SpeedMultiplier+speedPerGem);
            speedIdle=0;SpeedPopup=speedPopupTime;
            Play(speedSound,speedVolume);
        }
    }

    /// <summary>
    /// Runs the whole game faster as gems come in, by scaling time, so swings, launch arcs
    /// and gem paths keep their shape. Without gems the speed holds briefly, then eases back.
    /// </summary>
    private void UpdateSpeed(float realSeconds)
    {
        SpeedPopup=Mathf.Max(0,SpeedPopup-realSeconds);
        if(State!=Mode.Flying) return;
        speedIdle+=realSeconds;
        if(speedIdle>speedHoldTime) SpeedMultiplier=Mathf.MoveTowards(SpeedMultiplier,1f,speedLossPerSecond*realSeconds);
        Time.timeScale=SpeedMultiplier;
    }

    public void Crash(string reason)
    {
        if(State!=Mode.Flying) return;
        State=Mode.Crashed;crashAge=0;
        LastCrashReason=reason;LastCrashWasHigh=player.position.y>0;
        // Back to normal time before the crash effects take over the clock.
        SpeedMultiplier=1f;SpeedPopup=0;Time.timeScale=1f;
        Crashed?.Invoke(player.position);
        Streak=0;
        spaceHolding=false;spaceHoldAge=pumpCharge=0;
        ReleaseSwing();
        player.simulated=false;
        Best=Mathf.Max(Best,Score);
        PlayerPrefs.SetInt("TwinSwingBest",Best);PlayerPrefs.Save();
        flash=.22f;shake=Mathf.Max(shake,.14f);
        Play(crashSound,crashVolume);
    }

    private void Step(float dt)
    {
        if(State==Mode.Ready)
        {
            player.AddForce(Vector2.up*(-player.position.y*5-player.linearVelocity.y*2)*player.mass);
            return;
        }
        if(State==Mode.Countdown)
        {
            countdown-=dt;
            if(countdown<=0)
            {
                State=Mode.Flying;player.simulated=true;
                // A real key held through the countdown can catch the opening anchor immediately.
                if(Input.GetKey(actionKey)) { spaceHolding=true;attachedThisPress=true;TryAttach(); }
            }
            return;
        }
        if(State!=Mode.Flying) return;
        if(spaceHolding && !Attached) TryAttach();
        if(!Attached) RestoreAnchorCollisions(false);
        ApplySwingAssist(dt);
        UpdateRopeWear(dt);
        player.linearVelocity=Vector2.ClampMagnitude(player.linearVelocity,
            Mathf.Max(1,Attached?Mathf.Min(maximumSwingSpeed,maximumPlayerSpeed):maximumPlayerSpeed));
        runTime+=dt;

        // A fixed world: only the player and camera travel. Progress measures actual travel,
        // not a timer that drags anchor points and pickups past a stationary player.
        DistanceTravelled=Mathf.Max(DistanceTravelled,player.position.x-initialPlayerPosition.x);
        foreach(var anchor in anchors)
        {
            anchor.body.linearVelocity=Vector2.zero;
            anchor.body.angularVelocity=0;
        }
        if(activeAnchor!=null) activeAnchor.body.position=anchorWorldPosition;
        foreach(var boundary in boundaries)
        {
            Vector3 position=boundary.transform.position;position.x=player.position.x;
            boundary.transform.position=position;
        }
        UpdateGemMotion(dt);
        CollectTouchingGems();
        RecycleAnchors();

    }

    /// <summary>
    /// Hanging on one anchor wears the rope out: each change of swing direction is half a
    /// swing, and time on the rope counts too. When either limit runs out, the rope slips:
    /// you drop with the speed you have (no launch, streak lost) and can't regrab that
    /// anchor. Returns true on the step the rope slips.
    /// </summary>
    private bool UpdateRopeWear(float dt)
    {
        if(!Attached) { RopeWear=0;SlipCountdown=0;return false; }
        hangTime+=dt;
        Vector2 radial=player.position-anchorWorldPosition;
        if(radial.sqrMagnitude>.0001f)
        {
            Vector2 tangent=new Vector2(-radial.y,radial.x).normalized;
            float along=Vector2.Dot(player.linearVelocity,tangent);
            if(Mathf.Abs(along)>.3f)
            {
                int sign=along>0?1:-1;
                if(lastSwingSign!=0 && sign!=lastSwingSign)
                {
                    // The stretch before the first turn starts mid-swing, so only time full half-swings.
                    if(halfSwings>0) halfSwingDuration=hangTime-lastSwingTurnTime;
                    lastSwingTurnTime=hangTime;
                    halfSwings++;
                }
                lastSwingSign=sign;
            }
        }
        float bySwings=swingsBeforeSlip>0?halfSwings/(swingsBeforeSlip*2):0;
        float byTime=secondsBeforeSlip>0?hangTime/secondsBeforeSlip:0;
        RopeWear=Mathf.Clamp01(Mathf.Max(bySwings,byTime));
        UpdateSlipCountdown();
        if(RopeWear<1) return false;

        var anchor=activeAnchor;
        Streak=0;
        SlipPopup=1f;shake=Mathf.Max(shake,.05f);
        ReleaseSwing();
        slippedAnchor=anchor;
        Slipped?.Invoke(player.position);
        return true;
    }

    /// <summary>
    /// Estimates the seconds left before the rope slips, from the time limit and from the
    /// swings left at the pace of the last swing, and turns the final three into 3, 2, 1.
    /// </summary>
    private void UpdateSlipCountdown()
    {
        float left=float.PositiveInfinity;
        if(secondsBeforeSlip>0) left=secondsBeforeSlip-hangTime;
        if(swingsBeforeSlip>0)
        {
            float half=halfSwingDuration>0?halfSwingDuration:Mathf.PI*Mathf.Sqrt(attachRopeLength/Mathf.Max(.01f,gravity));
            left=Mathf.Min(left,(swingsBeforeSlip*2-halfSwings)*half-(hangTime-lastSwingTurnTime));
        }
        if(left>3f) return;
        int count=Mathf.Clamp(Mathf.CeilToInt(left),1,3);
        // Only ever count down: a swing that runs long must not make the number climb back.
        SlipCountdown=SlipCountdown>0?Mathf.Min(SlipCountdown,count):count;
    }

    /// <summary>The swing direction: the way you are already moving, or forward when nearly still.</summary>
    private static Vector2 SwingTangent(Vector2 radial,Vector2 velocity)
    {
        Vector2 tangent=new Vector2(-radial.y,radial.x);
        float along=Vector2.Dot(velocity,tangent);
        if(Mathf.Abs(along)>.25f) return tangent*Mathf.Sign(along);
        return tangent.x<0?-tangent:tangent;
    }

    /// <summary>
    /// A small, capped push along forward swings. It only acts below Swing Assist Speed,
    /// so it rescues a stalled swing without ever building runaway momentum.
    /// </summary>
    private void ApplySwingAssist(float dt)
    {
        if(!Attached || swingAssist<=0) return;
        Vector2 radial=player.position-anchorWorldPosition;
        if(radial.sqrMagnitude<.0001f) return;
        Vector2 tangent=SwingTangent(radial.normalized,player.linearVelocity);
        if(tangent.x<0) return; // Only forward swings are helped.
        float speed=Mathf.Abs(Vector2.Dot(player.linearVelocity,tangent));
        if(speed>=swingAssistSpeed) return;
        float strength=1-speed/Mathf.Max(.1f,swingAssistSpeed);
        player.linearVelocity+=tangent*(swingAssist*strength*dt);
    }

    /// <summary>
    /// The velocity a release would give right now. The launch arc preview and the real
    /// launch both use this, so what you see is exactly what you get.
    /// </summary>
    public Vector2 PredictLaunchVelocity()
    {
        if(!Attached) return player.linearVelocity;
        Vector2 radial=player.position-anchorWorldPosition;
        if(radial.sqrMagnitude<.0001f) return player.linearVelocity;
        Vector2 tangent=SwingTangent(radial.normalized,player.linearVelocity);
        Vector2 direction=(tangent+Vector2.up*launchLift).normalized;
        float charged=Mathf.Lerp(minimumLaunchSpeed,maximumLaunchSpeed,pumpCharge);
        float speed=Mathf.Max(player.linearVelocity.magnitude,charged);
        return direction*Mathf.Min(speed,Mathf.Max(maximumLaunchSpeed,1),maximumPlayerSpeed);
    }

    /// <summary>
    /// A launch is perfect when its arc runs through every coin of the anchor you hold and
    /// crashes into nothing on the way: a perfect always collects them all and is always safe.
    /// It also needs a fresh charge of at least Perfect Minimum Charge.
    /// </summary>
    private bool IsPerfect(Vector2 start,Vector2 velocity,float charge)
    {
        if(velocity.x<=0 || charge<perfectMinimumCharge || ChargeStale) return false;
        int anchorIndex=anchors.IndexOf(activeAnchor);
        int per=Mathf.Max(1,gemsPerAnchor);
        if(anchorIndex<0 || (anchorIndex+1)*per>coinTargets.Length) return false;
        int used=TraceLaunch(start,velocity,launchArcSeconds,traceScratch,perfectSafetyMargin,out var hazard,out bool hitsEdge);
        if(hazard!=null || hitsEdge) return false;
        for(int j=0;j<per;j++)
            if(DistanceToPath(traceScratch,used,coinTargets[anchorIndex*per+j])>perfectCoinTolerance) return false;
        return true;
    }

    /// <summary>
    /// Follows a launch the way the arc preview draws it, writing the path into points. Stops
    /// where it would crash: the floor or ceiling, or an anchor center the player isn't already
    /// inside. Margin adds room around both. Returns how many points were written.
    /// </summary>
    private int TraceLaunch(Vector2 start,Vector2 velocity,float seconds,Vector3[] points,float margin,out SwingAnchor hazard,out bool hitsEdge)
    {
        hazard=null;hitsEdge=false;
        float radius=ColliderRadius(PlayerCollider);
        float ceiling=FloorCeilingInnerEdge(true)-radius-margin,floor=FloorCeilingInnerEdge(false)+radius+margin;
        Vector2 g=new Vector2(0,-gravity);
        float step=seconds/(points.Length-1);
        // Each anchor's center and reach, once per trace. An anchor the player is already inside
        // stays passable after letting go (see RestoreAnchorCollisions), so it is left out.
        if(traceCenters.Length<anchors.Count) { traceCenters=new Vector2[anchors.Count];traceReach=new float[anchors.Count]; }
        for(int a=0;a<anchors.Count;a++)
        {
            var collider=anchors[a].GetComponent<Collider2D>();
            traceCenters[a]=anchors[a].body.position;
            float contact=ContactDistance(collider);
            bool inside=collider==null || (start-traceCenters[a]).magnitude<=contact+.05f;
            traceReach[a]=inside?-1:contact+margin;
        }
        Vector2 p=start;
        points[0]=p;
        for(int i=1;i<points.Length;i++)
        {
            Vector2 next=p+velocity*step+.5f*g*step*step;velocity+=g*step;
            // The first anchor center this stretch of the path touches, nearest first.
            float firstT=float.MaxValue;
            for(int a=0;a<anchors.Count;a++)
            {
                if(traceReach[a]<0) continue;
                float t=SegmentHitTime(p,next,traceCenters[a],traceReach[a]);
                if(t<firstT) { firstT=t;hazard=anchors[a]; }
            }
            if(hazard!=null) { points[i]=Vector2.Lerp(p,next,firstT);return i+1; }
            points[i]=next;
            if(next.y>=ceiling || next.y<=floor) { hitsEdge=true;return i+1; }
            p=next;
        }
        return points.Length;
    }

    /// <summary>How far along a→b (0 to 1) the segment first comes within reach of center, or MaxValue.</summary>
    private static float SegmentHitTime(Vector2 a,Vector2 b,Vector2 center,float reach)
    {
        Vector2 d=b-a,f=a-center;
        float A=Vector2.Dot(d,d),B=2*Vector2.Dot(f,d),C=Vector2.Dot(f,f)-reach*reach;
        if(C<=0) return 0;
        if(A<1e-8f) return float.MaxValue;
        float disc=B*B-4*A*C;
        if(disc<0) return float.MaxValue;
        float t=(-B-Mathf.Sqrt(disc))/(2*A);
        return t>=0 && t<=1?t:float.MaxValue;
    }

    /// <summary>The closest the first count points of a path come to a point.</summary>
    private static float DistanceToPath(Vector3[] points,int count,Vector2 target)
    {
        float best=float.MaxValue;
        for(int i=0;i<count;i++)
        {
            Vector2 a=points[i],b=i+1<count?(Vector2)points[i+1]:a;
            Vector2 ab=b-a;
            float t=ab.sqrMagnitude>1e-8f?Mathf.Clamp01(Vector2.Dot(target-a,ab)/ab.sqrMagnitude):0;
            best=Mathf.Min(best,(a+ab*t-target).magnitude);
        }
        return best;
    }

    private void Launch()
    {
        if(!Attached || activeAnchor==null) return;
        float charge=pumpCharge;
        Vector2 velocity=PredictLaunchVelocity();
        LastLaunchPerfect=IsPerfect(player.position,velocity,charge);
        player.linearVelocity=velocity;
        if(LastLaunchPerfect) { Streak++;PerfectPopup=1f;flash=Mathf.Max(flash,.12f);magnetTimer=gemMagnetTime;SettleCoins(); }
        else Streak=0;
        if(charge>0) TotalChargedLaunches++;
        Launched?.Invoke(player.position,velocity,LastLaunchPerfect);
        flash=Mathf.Max(flash,.045f+charge*.055f);
        shake=Mathf.Max(shake,.02f+charge*.025f);
        attachPulse=.25f;
        // The attach clip is the hook catching an anchor, so the shot has its own sound.
        if(launchSound==null) launchSound=Tone(420,520,.08f);
        Play(launchSound,pumpVolume);
        if(LastLaunchPerfect) Play(perfectSound,perfectVolume);
        pumpCharge=0;
    }

    /// <summary>
    /// A perfect is judged against where the held anchor's coins belong, so any coin still
    /// gliding there finishes at once: a quick perfect release still collects them all.
    /// </summary>
    private void SettleCoins()
    {
        int anchorIndex=anchors.IndexOf(activeAnchor),per=Mathf.Max(1,gemsPerAnchor);
        if(anchorIndex<0) return;
        for(int j=0;j<per;j++)
        {
            int k=anchorIndex*per+j;
            if(k>=gems.Count || k>=coinTargets.Length || gems[k].collected) continue;
            gems[k].transform.position=coinTargets[k];
            if(k<gemGlideAge.Length) gemGlideAge[k]=-1;
        }
    }

    private float RecycleBehindX()
    {
        float halfWidth=sharedCamera.orthographicSize*sharedCamera.aspect;
        // Recycle only after an object is both offscreen and out of reach behind the player.
        return Mathf.Min(sharedCamera.transform.position.x-halfWidth-2,player.position.x-attachRange-2);
    }

    private void RecycleAnchors()
    {
        for(int i=0;i<anchors.Count;i++)
        {
            var anchor=anchors[i];
            if(anchor==activeAnchor) continue;
            if(anchor.body.position.x<RecycleBehindX() && GemsBehind(i))
            {
                // Continue from the anchor furthest ahead, and never place one inside the view.
                Vector2 last=anchor.body.position;
                foreach(var other in anchors) if(other.body.position.x>last.x) last=other.body.position;
                last.x=Mathf.Max(last.x,player.position.x+sharedCamera.orthographicSize*sharedCamera.aspect);
                PlaceAnchor(i,last.x,last.y);
                MoveOffCoinPaths(i);
                PlaceGemsForAnchor(i);
            }
        }
    }

    /// <summary>
    /// A newly placed anchor must not sit on another anchor's coin path, or following those
    /// coins would crash into it. Tries nearby heights until it is clear; keeps its place if none is.
    /// </summary>
    private void MoveOffCoinPaths(int anchorIndex)
    {
        if(!BlocksCoinPath(anchorIndex)) return;
        var anchor=anchors[anchorIndex];
        Vector2 original=anchor.body.position;
        float low=Mathf.Min(anchorHeightRange.x,anchorHeightRange.y),high=Mathf.Max(anchorHeightRange.x,anchorHeightRange.y);
        foreach(float offset in new[]{1.2f,-1.2f,2.4f,-2.4f,3.6f,-3.6f})
        {
            SetAnchorPosition(anchor,new Vector2(original.x,Mathf.Clamp(original.y+offset,low,high)));
            if(!BlocksCoinPath(anchorIndex)) return;
        }
        SetAnchorPosition(anchor,original);
    }

    private bool BlocksCoinPath(int anchorIndex)
    {
        var anchor=anchors[anchorIndex];
        float reach=ContactDistance(anchor.GetComponent<Collider2D>())+perfectSafetyMargin;
        Vector2 center=anchor.body.position;
        for(int k=0;k<coinPathStart.Length && k<anchors.Count;k++)
        {
            if(k==anchorIndex) continue;
            Vector2 p=coinPathStart[k],v=coinPathVelocity[k];
            float step=launchArcSeconds/(traceScratch.Length-1);
            for(int i=0;i<traceScratch.Length;i++)
            {
                traceScratch[i]=p;
                p+=v*step+.5f*new Vector2(0,-gravity)*step*step;v+=new Vector2(0,-gravity)*step;
            }
            if(DistanceToPath(traceScratch,traceScratch.Length,center)<reach) return true;
        }
        return false;
    }

    private static void SetAnchorPosition(SwingAnchor anchor,Vector2 position)
    {
        anchor.body.position=position;
        anchor.body.transform.position=new Vector3(position.x,position.y,0);
    }

    /// <summary>An anchor only moves ahead once its gems are collected or offscreen behind.</summary>
    private bool GemsBehind(int anchorIndex)
    {
        int per=Mathf.Max(1,gemsPerAnchor);
        for(int j=0;j<per;j++)
        {
            int k=anchorIndex*per+j;
            if(k>=gems.Count) break;
            if(!gems[k].collected && gems[k].transform.position.x>=RecycleBehindX()) return false;
        }
        return true;
    }

    /// <summary>
    /// Puts an anchor's gems on the path a perfect launch from that anchor flies: swing
    /// forward on a rope of a typical length, let go moving up and forward with a solid
    /// charge. The rope length, charge and angle vary per anchor, so lining the gold
    /// launch arc up with the gems is the skill, and perfects are how you collect them.
    /// A path that would crash (into an anchor center, the floor or the ceiling) is
    /// rerolled, so following the coins is always safe.
    /// </summary>
    private void PlaceGemsForAnchor(int anchorIndex)
    {
        if(gemArcTheta.Length!=anchors.Count)
        {
            gemArcTheta=new float[anchors.Count];
            gemArcDesignCharge=new float[anchors.Count];
        }
        float Pick(Vector2 range)=>Mathf.Lerp(range.x,range.y,(float)rng.NextDouble());
        LaunchAngleRange(out float lowAngle,out float highAngle);
        float ropeLength=0;
        for(int attempt=0;attempt<12;attempt++)
        {
            ropeLength=Mathf.Clamp(Pick(gemArcRopeLength),minRopeLength,maxRopeLength);
            gemArcDesignCharge[anchorIndex]=Mathf.Clamp(Pick(gemArcCharge),perfectMinimumCharge,1f);
            gemArcTheta[anchorIndex]=ThetaForLaunchAngle(Mathf.Lerp(lowAngle,highAngle,(float)rng.NextDouble()));
            if(CoinPathIsSafe(anchorIndex,ropeLength,0)) break;
        }
        SetCoinPath(anchorIndex,ropeLength,0);

        int per=Mathf.Max(1,gemsPerAnchor);
        for(int j=0;j<per;j++)
        {
            int k=anchorIndex*per+j;
            if(k>=gems.Count) break;
            var gem=gems[k];
            gem.collected=false;
            gem.pickupCollider.enabled=true;
            gem.visual.gameObject.SetActive(true);
            gem.transform.position=coinTargets[k];
            if(k<gemGlideAge.Length) gemGlideAge[k]=-1;
            gem.index=nextGem++;
        }
    }

    /// <summary>The launch angles coin paths use: inside Perfect Launch Angles, 10 degrees in from each end.</summary>
    private void LaunchAngleRange(out float low,out float high)
    {
        low=Mathf.Min(perfectLaunchAngles.x+10,perfectLaunchAngles.y);
        high=Mathf.Max(perfectLaunchAngles.y-10,low);
    }

    /// <summary>Where on the forward upswing (radians from straight down) a release heads off at this angle.</summary>
    private float ThetaForLaunchAngle(float targetAngle)
    {
        float bestTheta=0,bestError=float.MaxValue;
        for(float theta=0;theta<=85f;theta+=.5f)
        {
            float r=theta*Mathf.Deg2Rad;
            float angle=Mathf.Atan2(Mathf.Sin(r)+launchLift,Mathf.Cos(r))*Mathf.Rad2Deg;
            float error=Mathf.Abs(angle-targetAngle);
            if(error<bestError) { bestError=error;bestTheta=r; }
        }
        return bestTheta;
    }

    /// <summary>The release point and launch velocity of an anchor's designed perfect.</summary>
    private void DesignedLaunch(int anchorIndex,float ropeLength,float swingSpeed,out Vector2 release,out Vector2 velocity)
    {
        float theta=gemArcTheta[anchorIndex];
        Vector2 anchor=anchors[anchorIndex].body.position;
        release=anchor+new Vector2(Mathf.Sin(theta),-Mathf.Cos(theta))*ropeLength;
        Vector2 direction=new Vector2(Mathf.Cos(theta),Mathf.Sin(theta)+launchLift).normalized;
        float speed=Mathf.Max(swingSpeed,Mathf.Lerp(minimumLaunchSpeed,maximumLaunchSpeed,gemArcDesignCharge[anchorIndex]));
        speed=Mathf.Min(speed,maximumLaunchSpeed,maximumPlayerSpeed);
        velocity=direction*speed;
    }

    /// <summary>
    /// Where gem j of an anchor sits on that anchor's designed perfect arc, for a given
    /// rope length and the swing speed you would have at the release point.
    /// </summary>
    private Vector3 DesignedGemPosition(int anchorIndex,int j,float ropeLength,float swingSpeed)
    {
        DesignedLaunch(anchorIndex,ropeLength,swingSpeed,out var release,out var velocity);
        return ArcPoint(release,velocity,gemArcStart+j*gemArcSpacing);
    }

    /// <summary>
    /// True when an anchor's designed perfect path keeps clear of every anchor center, the
    /// floor and the ceiling for the length of the launch arc, and no coin on it has to be
    /// pushed off the path to stay on screen.
    /// </summary>
    private bool CoinPathIsSafe(int anchorIndex,float ropeLength,float swingSpeed)
    {
        DesignedLaunch(anchorIndex,ropeLength,swingSpeed,out var release,out var velocity);
        float low=FloorCeilingInnerEdge(false)+.5f,high=FloorCeilingInnerEdge(true)-.5f;
        int per=Mathf.Max(1,gemsPerAnchor);
        for(int j=0;j<per;j++)
        {
            float t=gemArcStart+j*gemArcSpacing;
            float y=release.y+velocity.y*t-.5f*gravity*t*t;
            if(y<low || y>high) return false;
        }
        TraceLaunch(release,velocity,launchArcSeconds,traceScratch,perfectSafetyMargin,out var hazard,out bool hitsEdge);
        return hazard==null && !hitsEdge;
    }

    /// <summary>Records an anchor's coin path and where each of its coins belongs on it.</summary>
    private void SetCoinPath(int anchorIndex,float ropeLength,float swingSpeed)
    {
        int per=Mathf.Max(1,gemsPerAnchor);
        if(coinTargets.Length!=anchors.Count*per) coinTargets=new Vector3[anchors.Count*per];
        if(coinPathStart.Length!=anchors.Count) { coinPathStart=new Vector2[anchors.Count];coinPathVelocity=new Vector2[anchors.Count]; }
        DesignedLaunch(anchorIndex,ropeLength,swingSpeed,out coinPathStart[anchorIndex],out coinPathVelocity[anchorIndex]);
        for(int j=0;j<per;j++) coinTargets[anchorIndex*per+j]=DesignedGemPosition(anchorIndex,j,ropeLength,swingSpeed);
    }

    private Vector3 ArcPoint(Vector2 start,Vector2 velocity,float t)
    {
        Vector2 p=start+velocity*t+.5f*new Vector2(0,-gravity)*t*t;
        p.y=Mathf.Clamp(p.y,FloorCeilingInnerEdge(false)+.5f,FloorCeilingInnerEdge(true)-.5f);
        return new Vector3(p.x,p.y,0);
    }

    /// <summary>Swing speed at an anchor's designed release point, from your speed and height on grabbing.</summary>
    private float SwingSpeedAtRelease(int anchorIndex,float ropeLength)
    {
        float releaseHeight=anchorWorldPosition.y-Mathf.Cos(gemArcTheta[anchorIndex])*ropeLength;
        float speedSquared=player.linearVelocity.sqrMagnitude+2*gravity*(player.position.y-releaseHeight);
        return Mathf.Min(Mathf.Sqrt(Mathf.Max(0,speedSquared)),maximumSwingSpeed);
    }

    /// <summary>
    /// When the anchor's coin path is unsafe for the rope you actually grabbed, tries other
    /// launch angles and charges until one is safe. Keeps the original if none is.
    /// </summary>
    private void FindSafeCoinPath(int anchorIndex,float ropeLength)
    {
        float theta=gemArcTheta[anchorIndex],charge=gemArcDesignCharge[anchorIndex];
        LaunchAngleRange(out float lowAngle,out float highAngle);
        for(int a=0;a<5;a++)
            for(int c=0;c<3;c++)
            {
                gemArcTheta[anchorIndex]=ThetaForLaunchAngle(Mathf.Lerp(lowAngle,highAngle,a/4f));
                gemArcDesignCharge[anchorIndex]=Mathf.Clamp(Mathf.Lerp(gemArcCharge.x,gemArcCharge.y,c/2f),perfectMinimumCharge,1f);
                if(CoinPathIsSafe(anchorIndex,ropeLength,SwingSpeedAtRelease(anchorIndex,ropeLength))) return;
            }
        gemArcTheta[anchorIndex]=theta;gemArcDesignCharge[anchorIndex]=charge;
    }

    /// <summary>
    /// On grab, the rope length is finally known, so the anchor's gems glide once (eased,
    /// about half a second) onto its designed perfect path for that rope. After that they
    /// stay put: hitting them is about matching the timing and charge, not chasing them.
    /// </summary>
    private void RetargetGemsOnGrab()
    {
        if(gemGlideAge.Length!=gems.Count)
        {
            gemGlideFrom=new Vector3[gems.Count];gemGlideTo=new Vector3[gems.Count];
            gemGlideAge=new float[gems.Count];
            for(int i=0;i<gemGlideAge.Length;i++) gemGlideAge[i]=-1;
        }
        int anchorIndex=anchors.IndexOf(activeAnchor);
        if(anchorIndex<0 || anchorIndex>=gemArcTheta.Length) return;
        float ropeLength=swingJoint.distance;
        if(!CoinPathIsSafe(anchorIndex,ropeLength,SwingSpeedAtRelease(anchorIndex,ropeLength)))
            FindSafeCoinPath(anchorIndex,ropeLength);
        SetCoinPath(anchorIndex,ropeLength,SwingSpeedAtRelease(anchorIndex,ropeLength));
        int per=Mathf.Max(1,gemsPerAnchor);
        for(int j=0;j<per;j++)
        {
            int k=anchorIndex*per+j;
            if(k>=gems.Count || gems[k].collected) continue;
            gemGlideFrom[k]=gems[k].transform.position;
            gemGlideTo[k]=coinTargets[k];
            gemGlideAge[k]=0;
        }
    }

    /// <summary>
    /// Collects any gem whose art overlaps the player's, including while on the rope.
    /// The small trigger colliders alone could let a gem slide past a visible overlap.
    /// </summary>
    private void CollectTouchingGems()
    {
        Vector2 p=player.position;
        float r2=gemTouchRadius*gemTouchRadius;
        foreach(var gem in gems)
        {
            if(gem.collected) continue;
            if(((Vector2)gem.transform.position-p).sqrMagnitude<=r2 ||
               ((Vector2)gem.visual.position-p).sqrMagnitude<=r2)
                CollectGem(gem);
        }
    }

    private void UpdateGemMotion(float dt)
    {
        for(int k=0;k<gemGlideAge.Length && k<gems.Count;k++)
        {
            if(gemGlideAge[k]<0) continue;
            gemGlideAge[k]+=dt;
            float x=Mathf.Clamp01(gemGlideAge[k]/gemGlideTime);
            float ease=x*x*x*(x*(6*x-15)+10); // Smootherstep: no jolt at either end.
            gems[k].transform.position=Vector3.LerpUnclamped(gemGlideFrom[k],gemGlideTo[k],ease);
            if(x>=1) gemGlideAge[k]=-1;
        }
        if(magnetTimer<=0) return;
        magnetTimer-=dt;
        Vector3 p=player.position;
        foreach(var gem in gems)
        {
            if(gem.collected) continue;
            Vector3 toPlayer=p-gem.transform.position;toPlayer.z=0;
            float d=toPlayer.magnitude;
            if(d>gemMagnetRadius || d<.001f) continue;
            float pull=gemMagnetSpeed*(1-d/gemMagnetRadius)*dt;
            gem.transform.position+=toPlayer/d*Mathf.Min(d,pull);
        }
    }

    private void LayoutCourse(float startX)
    {
        stretch=Stretch.Wander;stretchLeft=0;lastAnchorColor=-1;
        if(anchorColorIndex.Length!=anchors.Count) anchorColorIndex=new int[anchors.Count];
        bool authored=useSceneObjects && useAuthoredCourse;
        for(int i=0;i<anchors.Count;i++)
        {
            if(authored && i<authoredOpeningAnchors && i<initialAnchorPositions.Length)
            {
                MoveAnchor(i,initialAnchorPositions[i]);
                nextAnchor++;
            }
            else if(i==0) PlaceAnchor(i,startX+2.4f-anchorSpacing,0);
            else PlaceAnchor(i,anchors[i-1].body.position.x,anchors[i-1].body.position.y);
        }
    }

    /// <summary>
    /// Puts an anchor ahead of the previous one. The first few are a fixed, gentle
    /// opening. After that the course comes in stretches: a wander, where each height is
    /// a random step from the last, or a run that hugs the bottom or the top with very
    /// little randomness. A bottom run after high anchors makes you fly over the top.
    /// </summary>
    private void PlaceAnchor(int index,float previousX,float previousY)
    {
        float low=Mathf.Min(anchorHeightRange.x,anchorHeightRange.y),high=Mathf.Max(anchorHeightRange.x,anchorHeightRange.y);
        float near=Mathf.Min(anchorSpacingRange.x,anchorSpacingRange.y),far=Mathf.Max(anchorSpacingRange.x,anchorSpacingRange.y);
        float x,y;
        if(nextAnchor<4)
        {
            y=nextAnchor switch { 0=>2.4f,1=>1.1f,2=>2.8f,_=>0.4f };
            x=previousX+anchorSpacing;
        }
        else
        {
            if(stretchLeft<=0)
            {
                // A run always follows a wander, and a wander always follows a run.
                bool run=stretch==Stretch.Wander && rng.NextDouble()<anchorRunChance;
                stretch=!run?Stretch.Wander:rng.NextDouble()<.5?Stretch.Low:Stretch.High;
                int shortest=Mathf.Max(1,Mathf.Min(anchorsPerStretch.x,anchorsPerStretch.y));
                stretchLeft=rng.Next(shortest,Mathf.Max(shortest,Mathf.Max(anchorsPerStretch.x,anchorsPerStretch.y))+1);
            }
            stretchLeft--;
            float roll=(float)rng.NextDouble(),gap=(float)rng.NextDouble();
            if(stretch==Stretch.Wander)
            {
                // Always a visible step, and it turns back when it would leave the range.
                float step=anchorHeightStep*Mathf.Lerp(.35f,1f,roll);
                bool up=rng.NextDouble()<.5;
                if(previousY+step>high) up=false;
                else if(previousY-step<low) up=true;
                y=previousY+(up?step:-step);
            }
            else
            {
                float wobble=(high-low)*.5f*anchorRunRandomness*roll;
                y=stretch==Stretch.Low?low+wobble:high-wobble;
                gap=Mathf.Lerp(.5f,gap,anchorRunRandomness);
            }
            y=Mathf.Clamp(y,low,high);
            x=previousX+Mathf.Lerp(near,far,gap);
            // A big change of height is hard enough without also being a long reach.
            if(Mathf.Abs(y-previousY)>3.5f) x=Mathf.Min(x,previousX+(near+far)*.5f);
        }
        MoveAnchor(index,new Vector3(x,y,0));
        nextAnchor++;
    }

    private void MoveAnchor(int index,Vector3 position)
    {
        var anchor=anchors[index];
        anchor.body.position=position;
        anchor.body.transform.position=new Vector3(position.x,position.y,0);
        if(anchorColors!=null && anchorColors.Length>0)
        {
            int color=rng.Next(anchorColors.Length);
            if(color==lastAnchorColor && anchorColors.Length>1) color=(color+1+rng.Next(anchorColors.Length-1))%anchorColors.Length;
            anchorColorIndex[index]=lastAnchorColor=color;
            var sprite=anchor.ring!=null?anchor.ring.GetComponent<SpriteRenderer>():null;
            if(sprite!=null) sprite.color=anchorColors[color];
        }
    }

    private SwingAnchor CreateAnchor(int index)
    {
        var root=new GameObject("Anchor "+index);root.transform.SetParent(transform);
        var body=root.AddComponent<Rigidbody2D>();
        body.bodyType=RigidbodyType2D.Kinematic;
        root.AddComponent<CircleCollider2D>().radius=.16f;
        var ring=Draw("Anchor ring",disc,Vector2.zero,new Vector2(.19f,.19f),NodeYellow,3,root.transform);
        Draw("Anchor core",disc,Vector2.zero,new Vector2(.08f,.08f),PlayerRed,4,root.transform);
        var anchor=root.AddComponent<SwingAnchor>();anchor.body=body;anchor.ring=ring;return anchor;
    }

    private SwingGemPickup CreateGem(int index)
    {
        var root=new GameObject("Gem "+index);root.transform.SetParent(transform);
        var collider=root.AddComponent<CircleCollider2D>();
        collider.radius=.14f;collider.isTrigger=true;
        var visual=Draw("Gem ink",disc,Vector2.zero,new Vector2(.16f,.16f),GemGold,5,root.transform);
        var gem=root.AddComponent<SwingGemPickup>();
        gem.game=this;gem.visual=visual;gem.pickupCollider=collider;
        return gem;
    }

    private void LateUpdate()
    {
        if(!built) return;
        if(Attached && activeAnchor!=null) UpdateRopeVisual(Time.deltaTime);
        float distance=attachRange;
        SwingAnchor highlight=Attached?activeAnchor:FindNearestAnchor(out distance);
        if(Attached && activeAnchor!=null)
            distance=Vector2.Distance(player.position,activeAnchor.body.position);
        for(int i=0;i<anchors.Count;i++)
        {
            var anchor=anchors[i];
            bool inRange=!Attached && anchor==highlight && distance<=attachRange;
            var baseScale=useSceneObjects?anchorRingScales[i]:Vector3.one;
            anchor.ring.localScale=baseScale*(inRange?anchorHighlightScale:1f);
        }
        Vector3 playerTarget=playerVisualScale*(1+pumpCharge*chargeVisualGrowth);
        playerTarget.z=playerVisualScale.z;
        playerVisual.localScale=Vector3.Lerp(playerVisual.localScale,playerTarget,1-Mathf.Exp(-12*Time.unscaledDeltaTime));
        cameraCenter=Vector3.Lerp(cameraCenter,CameraTarget(),1-Mathf.Exp(-cameraFollowSpeed*Time.unscaledDeltaTime));
        cameraCenter=KeepPlayerOnScreen(cameraCenter);
        AnchorInReach=!Attached && highlight!=null && distance<=attachRange;
        HighlightedAnchor=AnchorInReach?highlight:null;
        UpdateGuides();
        sharedCamera.transform.position=cameraCenter+
            new Vector3(Mathf.Sin(Time.unscaledTime*67),Mathf.Cos(Time.unscaledTime*73),0)*shake;
    }

    private void ResetRopeVisual()
    {
        int count=Mathf.Clamp(ropeSegments,4,64)+1;
        ropePositions=new Vector3[count];
        rope.useWorldSpace=true;rope.positionCount=count;
        for(int i=0;i<count;i++)
            ropePositions[i]=Vector3.Lerp(player.transform.position,anchorWorldPosition,i/(float)(count-1));
        rope.SetPositions(ropePositions);
    }

    private void UpdateRopeVisual(float dt)
    {
        if(ropePositions==null || ropePositions.Length!=Mathf.Clamp(ropeSegments,4,64)+1) ResetRopeVisual();
        Vector3 start=player.transform.position,end=anchorWorldPosition;
        int last=ropePositions.Length-1;
        if(dt<=0)
        {
            ropePositions[0]=start;ropePositions[last]=end;rope.SetPositions(ropePositions);return;
        }
        float distance=Vector3.Distance(start,end);
        float rest=swingJoint.distance;
        float slack=Mathf.Max(0,rest-distance)+Mathf.Clamp(ropeVisualSlack,0,.2f)*rest;
        float sag=Mathf.Min(Mathf.Min(.25f,distance*.12f),slack*.35f*Mathf.Clamp(ropeVisualGravity*.25f,0,2));
        // A bounded curve, never an independently simulated rope. It cannot whip away,
        // accumulate energy, or lag behind the two real spring endpoints.
        for(int i=1;i<last;i++)
        {
            float t=i/(float)last;
            float envelope=Mathf.Sin(Mathf.PI*t);
            ropePositions[i]=Vector3.Lerp(start,end,t)+Vector3.down*(sag*envelope);
        }
        ropePositions[0]=start;ropePositions[last]=end;rope.SetPositions(ropePositions);
    }

    private SwingAnchor FindNearestAnchor(out float distance)
    {
        SwingAnchor best=null;
        distance=attachRange;
        foreach(var anchor in anchors)
        {
            if(anchor==slippedAnchor) continue;
            float d=Vector2.Distance(player.position,anchor.body.position);
            if(d<=distance) { best=anchor;distance=d; }
        }
        return best;
    }

    private Vector3 CameraTarget()
    {
        // Look ahead in the direction of travel, so fast launches stay on screen.
        float lead=Mathf.Clamp(player.linearVelocity.x*cameraVelocityLead,-1f,cameraMaximumLead);
        if(State==Mode.Ready || State==Mode.Countdown)
        {
            float halfWidth=sharedCamera.orthographicSize*sharedCamera.aspect;
            lead=Mathf.Clamp(halfWidth-cameraLeadInset,0,cameraMaximumLead);
        }
        return new Vector3(player.position.x+lead,0,-10);
    }

    /// <summary>Hard limit that keeps the player inside the visible area horizontally.</summary>
    private Vector3 KeepPlayerOnScreen(Vector3 center)
    {
        float halfWidth=sharedCamera.orthographicSize*sharedCamera.aspect;
        float margin=Mathf.Min(cameraEdgeMargin,halfWidth*.45f);
        center.x=Mathf.Clamp(center.x,player.position.x-halfWidth+margin,player.position.x+halfWidth-margin);
        return center;
    }

    private void BuildGuides()
    {
        if(!Application.isPlaying || launchArc!=null) return;
        var shader=Resources.Load<Shader>("FlatInk");
        if(shader==null) return;
        guideInk=new Material(shader);resources.Add(guideInk);
        launchArc=GuideLine("Launch arc",arcPoints.Length,.05f,10);
        chargeRing=GuideLine("Charge ring",ringPoints.Length,.06f,13);
        for(int i=0;i<2;i++) boundaryLines.Add(GuideLine(i==0?"Ceiling line":"Floor line",2,.045f,2));
        // Drawn on top of the anchor's star: a filled red dot the size of its deadly center, and a pulsing ring.
        hazardDot=GuideLine("Hazard center",hazardDotPoints.Length,.1f,11);hazardDot.loop=true;
        hazardRing=GuideLine("Hazard ring",hazardRingPoints.Length,.05f,11);hazardRing.loop=true;
        for(int i=0;i<MaxSlipSegments;i++)
        {
            var segment=GuideLine("Slip ring segment "+i,slipArcPoints.Length,slipRingWidth,9);
            segment.numCapVertices=5;
            slipSegments.Add(segment);
        }
    }

    /// <summary>The ring's color with this many segments left (of count), from Slip Stage Colors.</summary>
    private Color SlipStageColor(int count,int left)
    {
        if(slipStageColors==null || slipStageColors.Length==0) return Color.white;
        if(count<=1) { count=4; }
        int stage=Mathf.Clamp(Mathf.RoundToInt((count-left)/(float)count*slipStageColors.Length),0,slipStageColors.Length-1);
        return slipStageColors[stage];
    }

    /// <summary>One ring segment per half swing allowed; a single smooth ring when only the time limit applies.</summary>
    private int SlipSegmentCount()
    {
        int halves=Mathf.RoundToInt(swingsBeforeSlip*2);
        return halves>=1 && halves<=MaxSlipSegments?halves:1;
    }

    /// <summary>
    /// A thin ring hugging the held anchor, in the anchor's own soft color, shows how long the
    /// grip lasts: one rounded segment per half swing. When you change swing direction the last
    /// segment eases away along its arc. The final segment warms to red and breathes slowly
    /// until the rope slips. The ring fades in on grabbing and out on letting go.
    /// </summary>
    private void UpdateSlipRing()
    {
        if(slipSegments.Count==0) return;
        float dt=Time.unscaledDeltaTime,t=Time.unscaledTime;
        bool show=slipWarning!=SlipWarningStyle.Numbers && (swingsBeforeSlip>0 || secondsBeforeSlip>0) &&
            State==Mode.Flying && Attached && activeAnchor!=null;
        int count=SlipSegmentCount();
        float left=1-RopeWear;
        if(show)
        {
            int whole=Mathf.CeilToInt(left*count-.001f);
            // Each segment that goes makes the ring swell briefly, so the change is felt.
            if(whole<slipSegmentsLeft) slipSwell=1;
            slipSegmentsLeft=whole;
            // Segments ease away instead of vanishing; a smooth time-limit drain is followed closely.
            slipShown=Mathf.MoveTowards(slipShown,left*count,dt*3.5f);
            slipRingCenter=anchorWorldPosition;
            var ringRenderer=activeAnchor.ring!=null?activeAnchor.ring.GetComponent<Renderer>():null;
            slipRingRadius=(ringRenderer!=null?ringRenderer.bounds.extents.x:.25f)+slipRingGap;
            Color stage=SlipStageColor(count,count>1?whole:Mathf.CeilToInt(left*4-.001f));
            slipRingColor=Color.Lerp(slipRingColor,stage,1-Mathf.Exp(-dt*12));
            slipRingColor.a=1;
        }
        slipSwell=Mathf.MoveTowards(slipSwell,0,dt/.35f);
        slipRingAppear=Mathf.MoveTowards(slipRingAppear,show?1:0,dt*(show?6f:8f));
        float span=360f/count,gap=count>1?16f:0f;
        Color color=slipRingColor;color.a*=slipRingAppear;
        bool lastOne=count>1?slipShown<=1.001f:RopeWear>.75f;
        // The final segment breathes until the rope slips.
        if(lastOne) color.a*=.55f+.45f*(.5f+.5f*Mathf.Sin(t*7f));
        float width=slipRingWidth*(1+.6f*Mathf.SmoothStep(0,1,slipSwell));
        for(int k=0;k<slipSegments.Count;k++)
        {
            var line=slipSegments[k];
            // The last segment clockwise goes first, so what is left always starts at the top.
            float fill=slipRingAppear>0 && k<count?Mathf.Clamp01(slipShown-k):0;
            line.enabled=fill>.02f;
            if(!line.enabled) continue;
            float from=k*span+gap*.5f,to=from+(span-gap)*fill;
            int points=Mathf.Clamp(Mathf.CeilToInt(slipArcPoints.Length*fill),2,slipArcPoints.Length);
            for(int i=0;i<points;i++)
            {
                float angle=(90f-Mathf.Lerp(from,to,i/(float)(points-1)))*Mathf.Deg2Rad;
                slipArcPoints[i]=(Vector3)slipRingCenter+new Vector3(Mathf.Cos(angle),Mathf.Sin(angle),0)*slipRingRadius;
            }
            line.positionCount=points;
            line.SetPositions(slipArcPoints);
            line.startWidth=line.endWidth=width;
            line.startColor=line.endColor=color;
        }
    }

    /// <summary>
    /// While the launch arc runs into an anchor's center, that center flashes red: letting go
    /// now would crash into it. It goes away as soon as the arc moves off it.
    /// </summary>
    private void UpdateHazardMarker()
    {
        if(hazardDot==null) return;
        var anchor=showLaunchHazard?LaunchHazard:null;
        hazardDot.enabled=hazardRing.enabled=anchor!=null;
        if(anchor==null) return;
        var collider=anchor.GetComponent<Collider2D>();
        float deadly=Mathf.Max(.05f,ColliderRadius(collider));
        Vector3 center=anchor.body.position;
        // A loop of half the radius drawn at the full radius in width fills the whole disc.
        hazardDot.startWidth=hazardDot.endWidth=deadly;
        Circle(hazardDotPoints,center,deadly*.5f);
        hazardDot.SetPositions(hazardDotPoints);
        float flash=Mathf.Abs(Mathf.Sin(Time.unscaledTime*14));
        float ringRadius=deadly+.1f+.06f*flash;
        Circle(hazardRingPoints,center,ringRadius);
        hazardRing.SetPositions(hazardRingPoints);
        Color red=new Color(1f,.16f,.26f);
        hazardDot.startColor=hazardDot.endColor=new Color(red.r,red.g,red.b,.75f+.25f*flash);
        hazardRing.startColor=hazardRing.endColor=new Color(red.r,red.g,red.b,.35f+.55f*flash);
    }

    private static void Circle(Vector3[] points,Vector3 center,float radius)
    {
        for(int i=0;i<points.Length;i++)
        {
            float a=i/(float)points.Length*Mathf.PI*2;
            points[i]=center+new Vector3(Mathf.Cos(a),Mathf.Sin(a),0)*radius;
        }
    }

    private LineRenderer GuideLine(string name,int count,float width,int order)
    {
        var obj=new GameObject(name);obj.transform.SetParent(transform,false);
        var line=obj.AddComponent<LineRenderer>();
        line.sharedMaterial=guideInk;line.useWorldSpace=true;line.positionCount=count;
        line.startWidth=line.endWidth=width;line.sortingOrder=order;line.numCapVertices=2;
        line.enabled=false;
        return line;
    }

    private void UpdateGuides()
    {
        if(launchArc==null) return;
        bool flying=State==Mode.Flying;

        // Launch arc: where you would fly if you let go right now.
        LaunchWouldBePerfect=false;
        LaunchHazard=null;
        bool aiming=flying && Attached;
        launchArc.enabled=showLaunchArc && aiming;
        if(aiming)
        {
            // The arc ends where letting go now would crash: the floor, the ceiling or an anchor center.
            Vector2 velocity=PredictLaunchVelocity();
            int used=TraceLaunch(player.position,velocity,launchArcSeconds,arcPoints,0,out var hazard,out _);
            LaunchHazard=hazard;
            LaunchWouldBePerfect=hazard==null && IsPerfect(player.position,velocity,pumpCharge);
            if(launchArc.enabled)
            {
                launchArc.positionCount=used;
                launchArc.SetPositions(arcPoints);
                Color tint=LaunchWouldBePerfect?GemGold:Color.white;
                float alpha=Mathf.Lerp(.25f,.7f,pumpCharge);
                launchArc.colorGradient=Fade(tint,alpha);
            }
        }
        UpdateHazardMarker();
        UpdateSlipRing();

        // Charge ring: fills clockwise as you hold Space.
        chargeRing.enabled=showChargeRing && flying && Charging;
        if(chargeRing.enabled)
        {
            int count=Mathf.Max(2,Mathf.CeilToInt(pumpCharge*(ringPoints.Length-1))+1);
            Vector3 center=player.transform.position;
            for(int i=0;i<count;i++)
            {
                float a=Mathf.PI*.5f-(i/(float)(ringPoints.Length-1))*Mathf.PI*2;
                ringPoints[i]=center+new Vector3(Mathf.Cos(a),Mathf.Sin(a),0)*.42f;
            }
            chargeRing.positionCount=count;
            chargeRing.SetPositions(ringPoints);
            Color ring=pumpCharge>=.999f?GemGold:Color.Lerp(Color.white,NodeYellow,pumpCharge);
            // A stale charge dims to a flickering dull red: let go and try the next swing.
            if(ChargeStale) ring=new Color(PlayerRed.r*.7f,PlayerRed.g*.7f,PlayerRed.b*.7f,.45f+.35f*Mathf.Abs(Mathf.Sin(Time.time*14)));
            chargeRing.startColor=chargeRing.endColor=ring;
        }

        // Floor and ceiling: visible so crashes are never a surprise off-screen.
        for(int i=0;i<boundaryLines.Count;i++)
        {
            var line=boundaryLines[i];
            line.enabled=showBoundaryLines && boundaries.Count>=2;
            if(!line.enabled) continue;
            float y=FloorCeilingInnerEdge(i==0);
            float halfWidth=sharedCamera.orthographicSize*sharedCamera.aspect+2;
            float x=sharedCamera.transform.position.x;
            line.SetPosition(0,new Vector3(x-halfWidth,y,0));
            line.SetPosition(1,new Vector3(x+halfWidth,y,0));
            float danger=Mathf.Clamp01(1-Mathf.Abs(player.position.y-y)/2.5f);
            // Hidden while safe (the spikes mark the edge), turning red as the player drifts toward it.
            Color c=PlayerRed;c.a=danger;
            line.startColor=line.endColor=c;
        }
    }

    /// <summary>World height where the ceiling (or floor) collider starts.</summary>
    public float FloorCeilingInnerEdge(bool ceiling)
    {
        float edge=ceiling?float.PositiveInfinity:float.NegativeInfinity;
        foreach(var b in boundaries)
        {
            float y=b.transform.position.y+b.offset.y*b.transform.lossyScale.y;
            float half=b.size.y*.5f*Mathf.Abs(b.transform.lossyScale.y);
            if(ceiling && y>0) edge=Mathf.Min(edge,y-half);
            if(!ceiling && y<0) edge=Mathf.Max(edge,y+half);
        }
        if(float.IsInfinity(edge)) edge=ceiling?corridorHalfHeight:-corridorHalfHeight;
        return edge;
    }

    private static Gradient Fade(Color color,float alpha)
    {
        var gradient=new Gradient();
        gradient.SetKeys(new[]{new GradientColorKey(color,0),new GradientColorKey(color,1)},
            new[]{new GradientAlphaKey(alpha,0),new GradientAlphaKey(alpha*.6f,.6f),new GradientAlphaKey(0,1)});
        return gradient;
    }

    private void OnGUI()
    {
        // Authored scenes use editable Canvas objects. Keep the legacy fallback
        // for the older runtime-only prototype mode.
        if(hud!=null) return;
        float scale=Screen.height/900f;
        float guiWidth=Screen.width/scale;
        GUI.matrix=Matrix4x4.TRS(Vector3.zero,Quaternion.identity,new Vector3(scale,scale,1));
        if(labelStyle==null) labelStyle=new GUIStyle(GUI.skin.label){fontSize=34,alignment=TextAnchor.MiddleLeft};
        if(hintStyle==null) hintStyle=new GUIStyle(GUI.skin.label){fontSize=21,alignment=TextAnchor.MiddleCenter};
        if(countStyle==null) countStyle=new GUIStyle(GUI.skin.label){fontSize=112,fontStyle=FontStyle.Bold,alignment=TextAnchor.MiddleCenter};
        float center=guiWidth*.5f;
        Box(12,10,245,68,new Color(0,0,0,.78f));
        FloatingText(new Rect(24,18,225,52),$"DIST {Mathf.FloorToInt(DistanceTravelled):000}m",labelStyle,new Color(.85f,.85f,.85f));

        if(State==Mode.Ready || State==Mode.Crashed)
        {
            string action=State==Mode.Ready?"SPACE · BEGIN":"SPACE · RETRY";
            hintStyle.normal.textColor=HudPaper;
            if(GUI.Button(new Rect(center-160,830,320,48),action,hintStyle)) HandleSpacePressed();
        }

        if(State==Mode.Countdown)
        {
            FloatingText(new Rect(center-125,122,250,157),Mathf.CeilToInt(countdown).ToString(),countStyle,HudPaper);
        }

        if(flash>0) Box(0,0,guiWidth,900,new Color(1,1,1,flash*.35f));
    }

    private void OnDestroy() => DisposeWorld();
    public void DisposeWorld()
    {
        foreach(var resource in resources)
            if(resource!=null)
            {
                if(Application.isPlaying) Destroy(resource);
                else DestroyImmediate(resource);
            }
        resources.Clear();
    }

    private static void Box(float x,float y,float w,float h,Color c)
    {
        GUI.color=c;GUI.DrawTexture(new Rect(x,y,w,h),Texture2D.whiteTexture);GUI.color=Color.white;
    }

    private static void FloatingText(Rect rect,string text,GUIStyle style,Color color)
    {
        style.normal.textColor=new Color(0,0,0,color.a);
        GUI.Label(new Rect(rect.x+2,rect.y+2,rect.width,rect.height),text,style);
        style.normal.textColor=color;GUI.Label(rect,text,style);
    }

    private void SmallHint(float x,float y,float width,string text,float alpha)
    {
        FloatingText(new Rect(x,y,width,32),text,hintStyle,new Color(.7f,.7f,.7f,alpha));
    }

    private Transform Draw(string name,Mesh mesh,Vector2 position,Vector2 scale,Color color,int order,Transform parent)
    {
        var obj=new GameObject(name);obj.transform.SetParent(parent,false);
        obj.transform.localPosition=position;obj.transform.localScale=new Vector3(scale.x,scale.y,1);
        obj.AddComponent<MeshFilter>().sharedMesh=mesh;
        var renderer=obj.AddComponent<MeshRenderer>();renderer.sharedMaterial=ink;renderer.sortingOrder=order;
        var props=new MaterialPropertyBlock();props.SetColor("_Color",color);renderer.SetPropertyBlock(props);
        return obj.transform;
    }

    private LineRenderer Stroke(string name,Vector3[] positions,float width,Color color,int order,Transform parent)
    {
        var obj=new GameObject(name);obj.transform.SetParent(parent,false);
        var line=obj.AddComponent<LineRenderer>();line.sharedMaterial=ink;line.useWorldSpace=true;
        line.positionCount=positions.Length;line.SetPositions(positions);
        line.startWidth=line.endWidth=width;line.startColor=line.endColor=color;line.sortingOrder=order;
        line.numCapVertices=3;return line;
    }

    private static Mesh DiscMesh()
    {
        const int count=32;
        var vertices=new Vector3[count+1];var triangles=new int[count*3];var colors=new Color[count+1];
        colors[0]=Color.white;
        for(int n=0;n<count;n++)
        {
            float a=n/(float)count*Mathf.PI*2;
            vertices[n+1]=new Vector3(Mathf.Cos(a),Mathf.Sin(a),0);
            colors[n+1]=Color.white;
            triangles[n*3]=0;triangles[n*3+1]=n+1;triangles[n*3+2]=(n+1)%count+1;
        }
        var mesh=new Mesh{name="Unit disc",vertices=vertices,triangles=triangles,colors=colors};
        mesh.RecalculateBounds();return mesh;
    }

    private AudioClip Tone(float from,float to,float duration)
    {
        const int rate=22050;
        var samples=new float[(int)(rate*duration)];float phase=0;
        for(int n=0;n<samples.Length;n++)
        {
            float t=n/(float)samples.Length;
            phase+=Mathf.Lerp(from,to,t)*2*Mathf.PI/rate;
            samples[n]=Mathf.Sin(phase)*Mathf.Sin(t*Mathf.PI)*Mathf.Exp(-t*3)*.2f;
        }
        var clip=AudioClip.Create("Swing cue",samples.Length,1,rate,false);
        clip.SetData(samples,0);resources.Add(clip);return clip;
    }

    private void Play(AudioClip clip,float volume)
    {
        if(Application.isPlaying && audioSource!=null && clip!=null) audioSource.PlayOneShot(clip,volume);
    }

}
