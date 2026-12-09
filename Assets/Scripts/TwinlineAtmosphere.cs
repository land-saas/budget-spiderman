using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Presentation only: a soft pastel sky that moves from day through sunset to night and
/// dawn as you travel, a sun and moon, sparkle stars, cumulus clouds, layered hills over
/// water, coin faces on the anchors, soft glows on the player, anchors and gems, a motion
/// trail, and particle bursts for grabs,
/// launches, gems and crashes. Everything is built at runtime and never touches physics,
/// so turning "Show Atmosphere" off on the game restores the plain look.
/// </summary>
[DefaultExecutionOrder(120)]
public sealed class TwinlineAtmosphere : MonoBehaviour
{
    public TwinSwingGame game;

    [Header("Day and night")]
    [Tooltip("The sky moves from day to sunset, night and dawn as you travel. Off: a fixed dusk using the Sky colors below.")]
    public bool dayNightCycle = true;
    [Tooltip("Metres of travel for one full day.")]
    [Min(10)] public float cycleDistance = 320f;
    [Tooltip("Where in the day each run begins: 0 is midday, .38 sunset, .68 midnight, .93 dawn.")]
    [Range(0, 1)] public float startPhase = .03f;
    [Tooltip("How quickly the sky catches up with the time of day, including the rewind after a retry.")]
    [Min(.05f)] public float skyEasing = .8f;
    /// <summary>Time of day, 0..1 (0 = midday).</summary>
    public float Phase { get; private set; }
    /// <summary>0 in full daylight, 1 at night. Read by the soundtrack.</summary>
    public float Night { get; private set; }
    [Header("Sky (used when Day and Night is off)")]
    public Color skyTop = new Color(.21f, .39f, .79f);
    public Color skyMiddle = new Color(.42f, .60f, .92f);
    public Color skyHorizon = new Color(.86f, .80f, .94f);
    public Color sunColor = new Color(1f, .96f, .86f);
    public Color cloudColor = new Color(1f, .95f, .93f);
    [Header("Hills")]
    public Color farHills = new Color(.45f, .53f, .85f);
    public Color nearHills = new Color(.25f, .31f, .64f);
    [Range(0, 1)] public float farParallax = .85f;
    [Range(0, 1)] public float nearParallax = .6f;
    [Header("Clouds and water")]
    public bool showClouds = true;
    [Range(0, 1)] public float cloudParallax = .9f;
    [Tooltip("Water along the floor. Only drawn when the spikes are off.")]
    public bool showWater = true;
    [Header("Kill zones")]
    [Tooltip("Jagged, red-edged spikes along the ceiling and floor. Their tips stop exactly where a crash happens.")]
    public bool showSpikes = true;
    [Header("Glows")]
    [Range(0, 1)] public float glowStrength = 1f;
    public bool playerTrail = true;
    [Header("Crash juice")]
    [Tooltip("Seconds the game freezes on impact.")]
    [Range(0, .3f)] public float crashHitStop = .09f;
    [Tooltip("Seconds of slow motion easing back to full speed after the freeze.")]
    [Range(0, 1)] public float crashSlowMotion = .3f;
    [Range(0, 1.5f)] public float crashShake = .25f;
    [Tooltip("How far the camera punches in on impact, as a fraction of its size.")]
    [Range(0, .2f)] public float crashZoomPunch = .07f;
    [Range(0, 1)] public float crashFlash = .45f;
    [Range(0, 1)] public float crashVolume = .45f;

    private const float TileWidth = 48f;
    private Material ink;
    private Mesh disc, glow, coin, gemFace;
    private Transform sky, sun, moon;
    private Mesh skyMesh;
    private readonly Color[] skyColors = new Color[6];
    private MeshRenderer sunHalo, sunCore, moonHalo, moonCore;
    private Transform[] starLayer, farLayer, midLayer, nearLayer, bankLayer, driftLayer, glintLayer;
    private MeshRenderer water, waterLine, sunReflection;
    private int glintIndex = -1;
    private Transform[][] spikeBack = new Transform[2][], spikeBody = new Transform[2][], spikeRim = new Transform[2][];
    private readonly int[] spikeLayer = { -1, -1 };
    private float spikeHeight;
    private bool phaseStarted;

    /// <summary>One moment of the day: every color the scenery needs.</summary>
    private struct SkyKey
    {
        public float at; public Color top, middle, horizon, far, near, sun, cloud; public float sunHeight, stars, moon;
        public SkyKey(float at, Color top, Color middle, Color horizon, Color far, Color near, Color sun, Color cloud, float sunHeight, float stars, float moon)
        { this.at = at; this.top = top; this.middle = middle; this.horizon = horizon; this.far = far; this.near = near; this.sun = sun; this.cloud = cloud; this.sunHeight = sunHeight; this.stars = stars; this.moon = moon; }
    }

    // A pastel day: blue noon, peach sunset, an indigo (never black) night, and a pink dawn.
    private static readonly SkyKey[] Day =
    {
        new SkyKey(0f,   new Color(.21f,.39f,.79f), new Color(.42f,.60f,.92f), new Color(.86f,.80f,.94f), new Color(.45f,.53f,.85f), new Color(.25f,.31f,.64f), new Color(1f,.96f,.86f), new Color(1f,.95f,.93f), 3.0f, 0f, 0f),
        new SkyKey(.22f, new Color(.29f,.36f,.75f), new Color(.62f,.57f,.85f), new Color(1f,.79f,.68f),  new Color(.52f,.46f,.76f), new Color(.32f,.28f,.59f), new Color(1f,.87f,.64f), new Color(1f,.87f,.80f), 1.2f, 0f, 0f),
        new SkyKey(.38f, new Color(.24f,.22f,.57f), new Color(.60f,.41f,.69f), new Color(1f,.67f,.58f),  new Color(.43f,.31f,.61f), new Color(.26f,.19f,.46f), new Color(1f,.72f,.52f), new Color(.98f,.73f,.74f), -1.8f, .3f, 0f),
        new SkyKey(.50f, new Color(.12f,.12f,.38f), new Color(.26f,.22f,.52f), new Color(.56f,.36f,.62f), new Color(.27f,.23f,.51f), new Color(.16f,.14f,.38f), new Color(1f,.62f,.50f), new Color(.60f,.50f,.78f), -4.6f, .7f, .4f),
        new SkyKey(.68f, new Color(.07f,.08f,.28f), new Color(.12f,.14f,.40f), new Color(.26f,.26f,.58f), new Color(.17f,.19f,.45f), new Color(.10f,.11f,.32f), new Color(1f,.62f,.50f), new Color(.38f,.40f,.70f), -7f, 1f, 1f),
        new SkyKey(.84f, new Color(.10f,.11f,.34f), new Color(.20f,.20f,.50f), new Color(.46f,.36f,.66f), new Color(.21f,.21f,.49f), new Color(.12f,.12f,.34f), new Color(1f,.70f,.62f), new Color(.52f,.46f,.76f), -4.8f, .8f, .7f),
        new SkyKey(.93f, new Color(.24f,.32f,.70f), new Color(.56f,.54f,.86f), new Color(1f,.80f,.76f),  new Color(.45f,.45f,.77f), new Color(.28f,.28f,.60f), new Color(1f,.86f,.74f), new Color(1f,.88f,.86f), -1.0f, .25f, .15f),
        new SkyKey(1f,   new Color(.21f,.39f,.79f), new Color(.42f,.60f,.92f), new Color(.86f,.80f,.94f), new Color(.45f,.53f,.85f), new Color(.25f,.31f,.64f), new Color(1f,.96f,.86f), new Color(1f,.95f,.93f), 3.0f, 0f, 0f),
    };
    private readonly List<Transform[]> layers = new List<Transform[]>();
    private readonly List<float> layerParallax = new List<float>();
    private readonly List<float> layerHeight = new List<float>();
    private MeshRenderer ceilingBand, floorBand;
    private TrailRenderer trail;
    private Transform playerGlow;
    private MeshRenderer playerGlowRenderer;
    private readonly List<MeshRenderer> anchorHalos = new List<MeshRenderer>();
    private readonly List<MeshRenderer> gemHalos = new List<MeshRenderer>();
    private readonly List<MeshRenderer> anchorFaces = new List<MeshRenderer>();
    private readonly List<MeshFilter> anchorFaceFilters = new List<MeshFilter>();
    // One coin mesh per anchor color, so each keeps its own lit face, pale rim and darker star.
    private readonly Dictionary<Color, Mesh> coinsByColor = new Dictionary<Color, Mesh>();
    private readonly List<Vector3> gemVisualRest = new List<Vector3>();
    private sealed class Spark { public MeshRenderer renderer; public Vector3 velocity; public float age = 99, life, size; public Color color; }
    private readonly List<Spark> sparks = new List<Spark>();
    private int nextSpark;
    private sealed class Ring { public LineRenderer line; public Vector3 center; public float age = 99, life, radius; public Color color; }
    private readonly List<Ring> rings = new List<Ring>();
    private MaterialPropertyBlock block;
    private AudioClip crashClip;
    private MeshRenderer flashQuad;
    private float baseOrthographicSize, zoomPunch, redFlash;
    private Coroutine hitStop;

    private static readonly Color Red = TwinSwingGame.PlayerRed;
    private static readonly Color Yellow = TwinSwingGame.NodeYellow;
    private static readonly Color Gold = TwinSwingGame.GemGold;
    private static readonly Color Cream = new Color(1f, .97f, .88f);
    private static readonly Color StarOrange = new Color(1f, .62f, .1f);

    private void Start()
    {
        if (game == null) game = GetComponent<TwinSwingGame>();
        var shader = Resources.Load<Shader>("FlatInk");
        if (game == null || shader == null) { enabled = false; return; }
        ink = new Material(shader) { name = "Atmosphere ink" };
        block = new MaterialPropertyBlock();
        disc = Disc(1f, Color.white, Color.white, 40);
        glow = GlowMesh();
        coin = CoinMesh(true);
        gemFace = CoinMesh(false);

        BuildSky();
        BuildDecorations();
        BuildEffects();
        BuildCrashJuice();

        game.GemCollected += OnGem;
        game.Grabbed += OnGrab;
        game.Slipped += OnSlip;
        game.Launched += OnLaunch;
        game.Crashed += OnCrash;
        game.RunReset += OnReset;
    }

    private void OnDisable() => Time.timeScale = 1;

    private void OnDestroy()
    {
        Time.timeScale = 1;
        if (crashClip != null) Destroy(crashClip);
        if (game != null)
        {
            game.GemCollected -= OnGem;
            game.Grabbed -= OnGrab;
            game.Slipped -= OnSlip;
            game.Launched -= OnLaunch;
            game.Crashed -= OnCrash;
            game.RunReset -= OnReset;
        }
        foreach (var o in new Object[] { ink, disc, glow, coin, gemFace, skyMesh })
            if (o != null) Destroy(o);
        foreach (var mesh in coinsByColor.Values) if (mesh != null) Destroy(mesh);
    }

    // ---------- Building ----------

    private void BuildSky()
    {
        var cam = game.sharedCamera;
        cam.clearFlags = CameraClearFlags.SolidColor;
        cam.backgroundColor = skyTop;

        skyMesh = new Mesh { name = "Sky gradient" };
        skyMesh.vertices = new[] {
            new Vector3(-.5f, -.5f), new Vector3(.5f, -.5f),
            new Vector3(-.5f, -.1f), new Vector3(.5f, -.1f),
            new Vector3(-.5f, .5f), new Vector3(.5f, .5f) };
        skyMesh.colors = new[] { skyHorizon, skyHorizon, skyMiddle, skyMiddle, skyTop, skyTop };
        skyMesh.triangles = new[] { 0, 2, 1, 1, 2, 3, 2, 4, 3, 3, 4, 5 };
        skyMesh.MarkDynamic();
        sky = Renderer("Sky", skyMesh, -100, cam.transform).transform;
        sky.localPosition = new Vector3(0, 0, 15);

        sun = new GameObject("Sun").transform;
        sun.SetParent(transform, false);
        sunHalo = Renderer("Sun glow", glow, -96, sun); sunHalo.transform.localScale = Vector3.one * 5.2f;
        sunCore = Renderer("Sun", disc, -95, sun); sunCore.transform.localScale = Vector3.one * 1.2f;

        moon = new GameObject("Moon").transform;
        moon.SetParent(transform, false);
        moonHalo = Renderer("Moon glow", glow, -96, moon); moonHalo.transform.localScale = Vector3.one * 3.2f;
        moonCore = Renderer("Moon", disc, -95, moon); moonCore.transform.localScale = Vector3.one * .7f;

        // Scenery is baked in white and light grey and tinted per frame, so it follows the time of day.
        starLayer = AddLayer("Stars", StarsMesh(), -97, .95f);
        if (showClouds)
        {
            bankLayer = AddLayer("Cloud banks", CloudsMesh(11, 4, new Vector2(-6.5f, -6.5f), new Vector2(8f, 11f), new Vector2(4.4f, 7.4f)), -93, cloudParallax);
            driftLayer = AddLayer("Drifting clouds", CloudsMesh(29, 5, new Vector2(-1.2f, 3.4f), new Vector2(2.6f, 4.2f), new Vector2(.7f, 1.15f)), -92, cloudParallax * .9f);
        }
        farLayer = AddLayer("Far hills", HillsMesh(-5.3f, new[] { 3.0f, 2.2f }, new[] { 5, 8 }, 1), -90, farParallax);
        midLayer = AddLayer("Middle hills", HillsMesh(-5.7f, new[] { 2.1f, 1.5f }, new[] { 6, 10 }, 5), -87, (farParallax + nearParallax) * .5f);
        nearLayer = AddLayer("Near hills", HillsMesh(-6.1f, new[] { 1.6f, 1.1f }, new[] { 7, 11 }, 2), -85, nearParallax);
        if (showSpikes) BuildSpikes();
        if (showWater && !showSpikes)
        {
            water = Renderer("Water", WaterMesh(), -80, transform);
            sunReflection = Renderer("Sun on water", glow, -79, transform);
            glintIndex = layers.Count;
            glintLayer = AddLayer("Water glints", GlintsMesh(), -78, .35f);
            waterLine = Renderer("Waterline", BandMesh(), -77, transform);
        }
        ApplySky(SampleDay(startPhase));

        ceilingBand = Renderer("Ceiling glow", BandMesh(), 1, transform);
        floorBand = Renderer("Floor glow", BandMesh(), 1, transform);
    }

    /// <summary>
    /// Two rows of spikes per edge: a dim red row behind, and dark ones in front that take
    /// their color from the hills, outlined in red. They are world-fixed, so they scroll past
    /// at the same speed as the anchors.
    /// </summary>
    private void BuildSpikes()
    {
        var cam = game.sharedCamera;
        // Tall enough to fill the strip between the crash line and the edge of the screen.
        float visible = cam.orthographicSize - Mathf.Abs(game.FloorCeilingInnerEdge(true));
        spikeHeight = Mathf.Max(.5f, visible + .15f);
        for (int side = 0; side < 2; side++)
        {
            var back = SpikeLine(31 + side * 7, spikeHeight, .65f);
            var front = SpikeLine(53 + side * 11, spikeHeight, .4f);
            string name = side == 0 ? "Ceiling spikes" : "Floor spikes";
            spikeLayer[side] = layers.Count;
            spikeBack[side] = AddLayer(name + " (back)", SpikeFill(back, new Color(1, 1, 1, .9f), new Color(1, 1, 1, .35f)), -3, 0);
            spikeBody[side] = AddLayer(name, SpikeFill(front, Color.white, new Color(.72f, .72f, .78f)), -2, 0);
            spikeRim[side] = AddLayer(name + " (edge)", SpikeEdge(front), -1, 0);
            if (side == 0)
                foreach (var set in new[] { spikeBack[side], spikeBody[side], spikeRim[side] })
                    foreach (var copy in set) copy.localScale = new Vector3(1, -1, 1); // hang from the ceiling
        }
    }

    private Transform[] AddLayer(string name, Mesh mesh, int order, float parallax)
    {
        var copies = new Transform[3];
        for (int i = 0; i < copies.Length; i++)
            copies[i] = Renderer(name + " " + i, mesh, order, transform).transform;
        layers.Add(copies);
        layerParallax.Add(parallax);
        layerHeight.Add(0);
        return copies;
    }

    // ---------- Day and night ----------

    private SkyKey Fixed() => new SkyKey(0, skyTop, skyMiddle, skyHorizon, farHills, nearHills, sunColor, cloudColor, 3.0f, 0f, 0f);

    private SkyKey SampleDay(float phase)
    {
        if (!dayNightCycle) return Fixed();
        phase = Mathf.Repeat(phase, 1f);
        int i = 0;
        while (i < Day.Length - 2 && Day[i + 1].at <= phase) i++;
        SkyKey a = Day[i], b = Day[i + 1];
        float k = Mathf.InverseLerp(a.at, b.at, phase);
        k = k * k * (3 - 2 * k);
        return new SkyKey(phase,
            Color.Lerp(a.top, b.top, k), Color.Lerp(a.middle, b.middle, k), Color.Lerp(a.horizon, b.horizon, k),
            Color.Lerp(a.far, b.far, k), Color.Lerp(a.near, b.near, k), Color.Lerp(a.sun, b.sun, k), Color.Lerp(a.cloud, b.cloud, k),
            Mathf.Lerp(a.sunHeight, b.sunHeight, k), Mathf.Lerp(a.stars, b.stars, k), Mathf.Lerp(a.moon, b.moon, k));
    }

    private void UpdateDayNight(float dt)
    {
        float target = startPhase;
        if (game.State != TwinSwingGame.Mode.Ready)
            target += game.DistanceTravelled / Mathf.Max(10, cycleDistance);
        target = Mathf.Repeat(target, 1f);
        if (!phaseStarted) { Phase = target; phaseStarted = true; }
        // Ease along the shortest way round the clock, so a retry rewinds smoothly.
        float delta = Mathf.Repeat(target - Phase + .5f, 1f) - .5f;
        Phase = Mathf.Repeat(Phase + delta * (1 - Mathf.Exp(-skyEasing * 4 * dt)), 1f);
        var key = SampleDay(Phase);
        Night = Mathf.Clamp01(key.stars);
        ApplySky(key);
    }

    private void ApplySky(SkyKey key)
    {
        skyColors[0] = skyColors[1] = key.horizon;
        skyColors[2] = skyColors[3] = key.middle;
        skyColors[4] = skyColors[5] = key.top;
        skyMesh.colors = skyColors;
        game.sharedCamera.backgroundColor = key.top;

        Tint(sunHalo, new Color(key.sun.r, key.sun.g, key.sun.b, .5f));
        Tint(sunCore, key.sun);
        Tint(moonHalo, new Color(.8f, .85f, 1f, .3f * key.moon));
        Tint(moonCore, new Color(.95f, .96f, 1f, .95f * key.moon));
        // The sparkles never quite leave: faint by day, bright at night.
        TintLayer(starLayer, new Color(1, 1, 1, Mathf.Lerp(.7f, 1f, key.stars)));
        TintLayer(bankLayer, key.cloud);
        TintLayer(driftLayer, key.cloud);
        TintLayer(farLayer, key.far);
        TintLayer(midLayer, Color.Lerp(key.far, key.near, .5f));
        TintLayer(nearLayer, key.near);
        if (water != null)
        {
            Tint(water, Color.Lerp(key.near, key.horizon, .38f));
            Color shine = Color.Lerp(key.horizon, Color.white, .45f);
            Tint(waterLine, new Color(shine.r, shine.g, shine.b, .7f));
            TintLayer(glintLayer, new Color(shine.r, shine.g, shine.b, .5f));
            // The sun's streak on the water fades out as it sets.
            Tint(sunReflection, new Color(key.sun.r, key.sun.g, key.sun.b, .55f * Mathf.Clamp01((key.sunHeight + 2.5f) / 2.5f)));
        }
        spikeColor = Color.Lerp(key.near, new Color(.15f, .05f, .2f), .72f);
        sunHeight = key.sunHeight;
        moonVisible = key.moon > .01f;
    }

    private Color spikeColor;

    private void TintLayer(Transform[] layer, Color color)
    {
        if (layer == null) return;
        foreach (var copy in layer) Tint(copy.GetComponent<MeshRenderer>(), color);
    }

    private float sunHeight = 3f;
    private bool moonVisible;

    private void BuildDecorations()
    {
        var player = game.player.transform;
        if (playerTrail)
        {
            trail = game.player.gameObject.AddComponent<TrailRenderer>();
            trail.sharedMaterial = ink;
            trail.time = .32f;
            trail.minVertexDistance = .04f;
            trail.widthCurve = new AnimationCurve(new Keyframe(0, .36f), new Keyframe(1, 0));
            trail.colorGradient = Gradient2(new Color(Red.r, Red.g, Red.b, .55f), new Color(Gold.r, Gold.g, Gold.b, 0));
            trail.sortingOrder = 7;
            trail.numCapVertices = 4;
            trail.emitting = false;
        }
        playerGlowRenderer = Renderer("Player glow", glow, 11, player);
        playerGlow = playerGlowRenderer.transform;
        playerGlow.localScale = Vector3.one * .8f;

        foreach (var anchor in game.Anchors)
        {
            var halo = Renderer("Anchor glow", glow, 2, anchor.transform);
            halo.transform.localScale = Vector3.one * 1.5f;
            anchorHalos.Add(halo);
            // The anchor's own disc becomes a coin: a pale rim, a lit face and a star. The face
            // rides on the ring, so it grows with it when the anchor is in reach.
            anchorFaces.Add(Renderer("Anchor coin face", coin, 4, anchor.ring));
            anchorFaceFilters.Add(anchorFaces[anchorFaces.Count - 1].GetComponent<MeshFilter>());
            foreach (var sprite in anchor.GetComponentsInChildren<SpriteRenderer>())
                if (sprite.transform != anchor.ring) sprite.enabled = false; // the star replaces the centre dot
        }
        foreach (var gem in game.Gems)
        {
            var halo = Renderer("Gem glow", glow, 4, gem.transform);
            halo.transform.localScale = Vector3.one * .42f;
            gemHalos.Add(halo);
            Renderer("Gem face", gemFace, 6, gem.visual);
            gemVisualRest.Add(gem.visual.localPosition);
        }

        if (game.rope != null)
        {
            game.rope.colorGradient = Gradient2(Cream, Yellow);
            game.rope.widthMultiplier = 1f;
            game.rope.startWidth = .06f; game.rope.endWidth = .035f;
        }
    }

    private void BuildEffects()
    {
        // A small pool of disc "particles", simulated by hand (no particle module needed).
        var holder = new GameObject("Sparks").transform;
        holder.SetParent(transform, false);
        for (int i = 0; i < 160; i++)
        {
            var r = Renderer("Spark", disc, 14, holder);
            r.enabled = false;
            sparks.Add(new Spark { renderer = r });
        }

        for (int i = 0; i < 8; i++)
        {
            var line = new GameObject("Ring").AddComponent<LineRenderer>();
            line.transform.SetParent(transform, false);
            line.sharedMaterial = ink; line.useWorldSpace = true; line.loop = true;
            line.positionCount = 36; line.sortingOrder = 13; line.enabled = false;
            rings.Add(new Ring { line = line });
        }
    }

    // ---------- Per frame ----------

    private void LateUpdate()
    {
        if (game == null || ink == null) return;
        var cam = game.sharedCamera;
        float halfHeight = cam.orthographicSize, halfWidth = halfHeight * cam.aspect;
        Vector3 c = cam.transform.position;
        float t = Time.time;
        UpdateCrashJuice();

        sky.localScale = new Vector3(halfWidth * 2 + 2, halfHeight * 2 + 2, 1);
        UpdateDayNight(Time.deltaTime);
        sun.position = new Vector3(c.x + halfWidth * .44f, sunHeight, 0);
        moon.position = new Vector3(c.x - halfWidth * .38f, 3.9f, 0);
        moon.gameObject.SetActive(moonVisible);

        float floor = game.FloorCeilingInnerEdge(false);
        if (water != null)
        {
            // The water starts exactly where the floor does: touching it ends the run.
            water.transform.position = new Vector3(c.x, floor, 0);
            water.transform.localScale = new Vector3(halfWidth * 2 + 4, 3f, 1);
            waterLine.transform.position = new Vector3(c.x, floor, 0);
            waterLine.transform.localScale = new Vector3(halfWidth * 2 + 4, -.09f, 1);
            sunReflection.transform.position = new Vector3(sun.position.x, floor - .2f, 0);
            sunReflection.transform.localScale = new Vector3(halfWidth * .34f, .2f, 1);
            layerHeight[glintIndex] = floor;
        }

        for (int l = 0; l < layers.Count; l++)
        {
            float origin = c.x * layerParallax[l];
            float first = origin + Mathf.Floor((c.x - halfWidth - origin) / TileWidth) * TileWidth;
            for (int i = 0; i < layers[l].Length; i++)
                layers[l][i].position = new Vector3(first + i * TileWidth, layerHeight[l], 0);
        }

        for (int side = 0; side < 2 && showSpikes; side++)
        {
            float edge = game.FloorCeilingInnerEdge(side == 0);
            float danger = Danger(edge);
            // Spike tips sit on the crash line; their bases are just off screen.
            for (int k = 0; k < 3; k++) layerHeight[spikeLayer[side] + k] = edge + (side == 0 ? spikeHeight : -spikeHeight);
            TintLayer(spikeBack[side], new Color(.95f, .14f, .38f, Mathf.Lerp(.55f, 1f, danger)));
            TintLayer(spikeBody[side], Color.Lerp(spikeColor, new Color(.5f, .06f, .2f), danger * .6f));
            TintLayer(spikeRim[side], new Color(1f, .3f, .45f, Mathf.Lerp(.85f, 1f, danger)));
        }
        UpdateBand(ceilingBand, game.FloorCeilingInnerEdge(true), -1, c.x, halfWidth);
        UpdateBand(floorBand, game.FloorCeilingInnerEdge(false), 1, c.x, halfWidth);

        bool flying = game.State == TwinSwingGame.Mode.Flying;
        UpdateRopeWear(t);
        if (trail != null) trail.emitting = flying || game.State == TwinSwingGame.Mode.Countdown;

        // Player: a soft glow that warms to gold as the launch charges.
        float charge = game.ChargeAmount;
        playerGlow.localScale = Vector3.one * (.75f + .35f * charge + .04f * Mathf.Sin(t * 6));
        Tint(playerGlowRenderer, Color.Lerp(new Color(Red.r, Red.g, Red.b, .4f), new Color(Gold.r, Gold.g, Gold.b, .7f), charge));
        playerGlow.gameObject.SetActive(game.State != TwinSwingGame.Mode.Crashed);

        var anchors = game.Anchors;
        for (int i = 0; i < anchorHalos.Count && i < anchors.Count; i++)
        {
            var anchor = anchors[i];
            // Each anchor breathes at its own pace so a row of them never pulses in step.
            float pulse = 1 + .07f * Mathf.Sin(t * 2.6f + i * 1.7f);
            Color own = game.AnchorColor(i);
            anchorFaceFilters[i].sharedMesh = CoinFor(own);
            Color soft = Color.Lerp(own, Color.white, .3f);
            float scale = 1.6f; Color color = new Color(soft.r, soft.g, soft.b, .85f); Color face = Color.white;
            if (anchor == game.ActiveAnchor)
            {
                // The held anchor's glow shifts from its own color to red as the rope wears out.
                float wear = game.RopeWear;
                scale = 1.7f; color = Color.Lerp(new Color(soft.r, soft.g, soft.b, .75f), new Color(Red.r, Red.g, Red.b, .7f), wear);
                if (wear > .7f) pulse = 1 + .08f * Mathf.Sin(t * 18);
            }
            else if (anchor == game.SlippedAnchor) { scale = 1.25f; color = new Color(.8f, .82f, .95f, .2f); face = new Color(.74f, .76f, .88f, .9f); }
            else if (anchor == game.HighlightedAnchor) { scale = 1.8f; Color bright = Color.Lerp(own, Color.white, .55f); color = new Color(bright.r, bright.g, bright.b, .9f); pulse = 1 + .08f * Mathf.Sin(t * 7); }
            anchorHalos[i].transform.localScale = Vector3.one * (scale * pulse * anchor.ring.localScale.x);
            Tint(anchorHalos[i], color);
            Tint(anchorFaces[i], face);
        }

        var gems = game.Gems;
        for (int i = 0; i < gemHalos.Count && i < gems.Count; i++)
        {
            var gem = gems[i];
            bool visible = gem.visual.gameObject.activeSelf;
            gemHalos[i].enabled = visible;
            if (!visible) continue;
            float phase = t * 3f + i * .9f;
            gem.visual.localPosition = gemVisualRest[i] + Vector3.up * (Mathf.Sin(phase) * .06f);
            gemHalos[i].transform.localPosition = gem.visual.localPosition;
            gemHalos[i].transform.localScale = Vector3.one * (.4f + .05f * Mathf.Sin(phase * 1.3f));
            Tint(gemHalos[i], new Color(1f, .92f, .55f, .45f));
        }

        float dt = Time.deltaTime;
        foreach (var spark in sparks)
        {
            if (spark.age >= spark.life) { spark.renderer.enabled = false; continue; }
            spark.age += dt;
            spark.velocity += Vector3.down * (3.3f * dt);
            spark.velocity *= 1 - 1.5f * dt;
            var tr = spark.renderer.transform;
            tr.position += spark.velocity * dt;
            float k = Mathf.Clamp01(spark.age / spark.life);
            tr.localScale = Vector3.one * spark.size * (1 - k);
            Color col = spark.color; col.a *= 1 - k * k;
            Tint(spark.renderer, col);
            spark.renderer.enabled = true;
        }

        foreach (var ring in rings)
        {
            if (ring.age >= ring.life) { ring.line.enabled = false; continue; }
            ring.age += Time.deltaTime;
            float k = Mathf.Clamp01(ring.age / ring.life);
            float ease = 1 - (1 - k) * (1 - k);
            float radius = ring.radius * ease;
            for (int p = 0; p < ring.line.positionCount; p++)
            {
                float a = p / (float)ring.line.positionCount * Mathf.PI * 2;
                ring.line.SetPosition(p, ring.center + new Vector3(Mathf.Cos(a), Mathf.Sin(a)) * radius);
            }
            Color col = ring.color; col.a *= 1 - k;
            ring.line.startColor = ring.line.endColor = col;
            ring.line.startWidth = ring.line.endWidth = Mathf.Lerp(.09f, .02f, k);
            ring.line.enabled = true;
        }
    }

    private void UpdateBand(MeshRenderer band, float edge, float inward, float x, float halfWidth)
    {
        // With spikes, the haze starts behind them at the screen edge, so there is no seam at their tips.
        float behind = showSpikes ? spikeHeight : 0;
        band.transform.position = new Vector3(x, edge - inward * behind, 0);
        band.transform.localScale = new Vector3(halfWidth * 2 + 4, inward * (1.4f + behind), 1);
        float danger = Danger(edge);
        // A faint red haze marks the edge at all times (when the spikes are on), and it
        // flares as the player gets close.
        float idle = showSpikes ? .2f : 0f;
        Tint(band, new Color(Red.r, Red.g, Red.b, (idle + .5f * danger * danger) * glowStrength));
    }

    /// <summary>0 while the player is well clear of a floor or ceiling edge, 1 when touching it.</summary>
    private float Danger(float edge) => Mathf.Clamp01(1 - Mathf.Abs(game.player.position.y - edge) / 3f);

    // ---------- Event effects ----------

    private void OnGem(Vector3 position)
    {
        Burst(position, Gold, 14, 3.2f, .1f);
        Burst(position, Color.white, 5, 2f, .06f);
        RingAt(position, Gold, .9f, .35f);
    }

    private void OnGrab(Vector3 anchor)
    {
        Color own = game.ActiveAnchorColor;
        RingAt(anchor, own, .9f, .35f);
        Burst(anchor, own, 8, 2.4f, .07f);
    }

    private void OnSlip(Vector3 position)
    {
        Burst(position, Red, 10, 2.2f, .08f);
        RingAt(position, Red, .9f, .35f);
    }

    /// <summary>The rope fades from yellow to red, thins, and flickers as it wears out.</summary>
    private void UpdateRopeWear(float t)
    {
        if (game.rope == null || !game.Attached) return;
        float wear = game.RopeWear;
        Color near = Color.Lerp(Cream, Red, wear), far = Color.Lerp(Yellow, Red, wear);
        float flicker = wear > .7f ? .55f + .45f * Mathf.Abs(Mathf.Sin(t * 16)) : 1f;
        near.a = far.a = flicker;
        game.rope.colorGradient = Gradient2(near, far);
        game.rope.startWidth = .06f * (1 - .45f * wear);
        game.rope.endWidth = .035f * (1 - .45f * wear);
    }

    private void OnLaunch(Vector3 position, Vector2 velocity, bool perfect)
    {
        Vector2 back = -velocity.normalized;
        for (int i = 0; i < (perfect ? 16 : 7); i++)
        {
            Vector2 dir = Quaternion.Euler(0, 0, Random.Range(-40f, 40f)) * back;
            Emit(position, dir * Random.Range(1.5f, 3.5f), perfect ? Gold : Yellow, Random.Range(.05f, .1f), .4f);
        }
        if (perfect) { RingAt(position, Gold, 1.6f, .5f); RingAt(position, Color.white, 1.0f, .35f); }
    }

    private void OnCrash(Vector3 position)
    {
        Burst(position, Red, 44, 7f, .16f);
        Burst(position, Gold, 16, 4.5f, .1f);
        Burst(position, Color.white, 10, 3f, .07f);
        RingAt(position, Color.white, 1.2f, .25f);
        RingAt(position, Red, 2.8f, .6f);
        game.AddShake(crashShake);
        zoomPunch = 1;
        redFlash = 1;
        if (hitStop != null) StopCoroutine(hitStop);
        hitStop = StartCoroutine(HitStop());
    }

    /// <summary>A short freeze on impact, then slow motion easing back to full speed.</summary>
    private IEnumerator HitStop()
    {
        Time.timeScale = .02f;
        yield return new WaitForSecondsRealtime(crashHitStop);
        for (float k = 0; k < 1; k += Time.unscaledDeltaTime / Mathf.Max(.01f, crashSlowMotion))
        {
            Time.timeScale = Mathf.Lerp(.2f, 1f, k * k);
            yield return null;
        }
        Time.timeScale = 1;
        hitStop = null;
    }

    private void BuildCrashJuice()
    {
        baseOrthographicSize = game.sharedCamera.orthographicSize;
        // Swap in a crash sound from the same family as the gem and rope sounds, tuned to
        // the soundtrack's key. The game plays it through its own sound effect source.
        crashClip = CrashClip();
        game.crashSound = crashClip;
        game.crashVolume = crashVolume;

        var quad = new Mesh { name = "Flash quad" };
        quad.vertices = new[] { new Vector3(-.5f, -.5f), new Vector3(.5f, -.5f), new Vector3(-.5f, .5f), new Vector3(.5f, .5f) };
        quad.colors = new[] { Color.white, Color.white, Color.white, Color.white };
        quad.triangles = new[] { 0, 2, 1, 1, 2, 3 };
        flashQuad = Renderer("Crash flash", quad, 200, game.sharedCamera.transform);
        flashQuad.transform.localPosition = new Vector3(0, 0, 1);
        flashQuad.enabled = false;
    }

    private void UpdateCrashJuice()
    {
        float dt = Time.unscaledDeltaTime;
        zoomPunch = Mathf.MoveTowards(zoomPunch, 0, dt * 2.5f);
        float ease = zoomPunch * zoomPunch * (3 - 2 * zoomPunch);
        game.sharedCamera.orthographicSize = baseOrthographicSize * (1 - crashZoomPunch * ease);

        redFlash = Mathf.MoveTowards(redFlash, 0, dt * 2.8f);
        flashQuad.enabled = redFlash > 0;
        if (flashQuad.enabled)
        {
            var cam = game.sharedCamera;
            flashQuad.transform.localScale = new Vector3(cam.orthographicSize * cam.aspect * 2 + 2, cam.orthographicSize * 2 + 2, 1);
            Tint(flashQuad, new Color(Red.r, Red.g * .6f, Red.b * .6f, crashFlash * redFlash * redFlash));
        }
    }

    /// <summary>
    /// A soft, musical crash in the same style as the other sound effects (smooth sine
    /// sweeps with a rounded envelope): three notes falling through A minor, E to C to A,
    /// over the game's original low "thud" sweep, with a short echo like the soundtrack's.
    /// </summary>
    private static AudioClip CrashClip()
    {
        const int rate = 44100;
        const float length = 1.05f;
        var samples = new float[(int)(rate * length)];
        // start, duration, from Hz, to Hz, gain
        var tones = new[]
        {
            new[] { 0f,   .30f, 150f, 42f,  1.0f },  // the original crash thud
            new[] { 0f,   .16f, 659f, 523f, .55f },  // E5 sliding to C5
            new[] { .09f, .18f, 523f, 440f, .55f },  // C5 to A4
            new[] { .19f, .40f, 330f, 220f, .7f },   // E4 settling on A3
        };
        foreach (var tone in tones)
        {
            int first = (int)(tone[0] * rate), count = (int)(tone[1] * rate);
            double phase = 0;
            for (int n = 0; n < count && first + n < samples.Length; n++)
            {
                float u = n / (float)count;
                phase += Mathf.Lerp(tone[2], tone[3], u) * 2 * Mathf.PI / rate;
                samples[first + n] += Mathf.Sin((float)phase) * Mathf.Sin(u * Mathf.PI) * Mathf.Exp(-u * 3) * tone[4];
            }
        }
        // A short, quiet echo so it sits in the same space as the music.
        int delay = (int)(.17f * rate);
        for (int n = samples.Length - 1; n >= delay; n--) samples[n] += samples[n - delay] * .28f;
        float peak = 0;
        foreach (float v in samples) peak = Mathf.Max(peak, Mathf.Abs(v));
        if (peak > 0) for (int n = 0; n < samples.Length; n++) samples[n] *= .5f / peak;
        var clip = AudioClip.Create("Crash (musical)", samples.Length, 1, rate, false);
        clip.SetData(samples, 0);
        return clip;
    }

    private void OnReset()
    {
        if (hitStop != null) { StopCoroutine(hitStop); hitStop = null; }
        Time.timeScale = 1;
        zoomPunch = redFlash = 0;
        if (trail != null) trail.Clear();
        foreach (var spark in sparks) { spark.age = 99; spark.renderer.enabled = false; }
        foreach (var ring in rings) { ring.age = 99; ring.line.enabled = false; }
    }

    private void Burst(Vector3 position, Color color, int count, float speed, float size)
    {
        for (int i = 0; i < count; i++)
        {
            Vector2 dir = Random.insideUnitCircle.normalized;
            Emit(position, dir * speed * Random.Range(.4f, 1f), color, size * Random.Range(.6f, 1.2f), Random.Range(.35f, .6f));
        }
    }

    private void Emit(Vector3 position, Vector2 velocity, Color color, float size, float life)
    {
        var spark = sparks[nextSpark];
        nextSpark = (nextSpark + 1) % sparks.Count;
        spark.renderer.transform.position = position;
        spark.velocity = velocity; spark.color = color; spark.size = size * .7f;
        spark.life = life; spark.age = 0;
    }

    private void RingAt(Vector3 center, Color color, float radius, float life)
    {
        Ring pick = rings[0];
        foreach (var ring in rings) if (ring.age >= ring.life) { pick = ring; break; }
        pick.center = center; pick.color = color; pick.radius = radius; pick.life = life; pick.age = 0;
    }

    // ---------- Mesh helpers ----------

    private MeshRenderer Renderer(string name, Mesh mesh, int order, Transform parent)
    {
        var obj = new GameObject(name);
        obj.transform.SetParent(parent, false);
        obj.AddComponent<MeshFilter>().sharedMesh = mesh;
        var r = obj.AddComponent<MeshRenderer>();
        r.sharedMaterial = ink; r.sortingOrder = order;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        r.receiveShadows = false;
        return r;
    }

    private void Tint(MeshRenderer renderer, Color color)
    {
        renderer.GetPropertyBlock(block);
        block.SetColor("_Color", color);
        renderer.SetPropertyBlock(block);
    }

    private static Gradient Gradient2(Color a, Color b)
    {
        var g = new Gradient();
        g.SetKeys(new[] { new GradientColorKey(a, 0), new GradientColorKey(b, 1) },
                  new[] { new GradientAlphaKey(a.a, 0), new GradientAlphaKey(b.a, 1) });
        return g;
    }

    private static Mesh Disc(float radius, Color center, Color edge, int count)
    {
        var v = new Vector3[count + 1]; var c = new Color[count + 1]; var tri = new int[count * 3];
        c[0] = center;
        for (int i = 0; i < count; i++)
        {
            float a = i / (float)count * Mathf.PI * 2;
            v[i + 1] = new Vector3(Mathf.Cos(a), Mathf.Sin(a)) * radius;
            c[i + 1] = edge;
            tri[i * 3] = 0; tri[i * 3 + 1] = (i + 1) % count + 1; tri[i * 3 + 2] = i + 1;
        }
        var m = new Mesh { name = "Disc", vertices = v, colors = c, triangles = tri };
        m.RecalculateBounds(); return m;
    }

    /// <summary>A disc that fades smoothly to nothing at its edge.</summary>
    private static Mesh GlowMesh()
    {
        const int count = 40, rings = 6;
        var v = new List<Vector3> { Vector3.zero }; var c = new List<Color> { Color.white }; var tri = new List<int>();
        for (int r = 1; r <= rings; r++)
        {
            float radius = r / (float)rings, fade = (1 - radius) * (1 - radius);
            for (int i = 0; i < count; i++)
            {
                float a = i / (float)count * Mathf.PI * 2;
                v.Add(new Vector3(Mathf.Cos(a), Mathf.Sin(a)) * radius); c.Add(new Color(1, 1, 1, fade));
            }
        }
        for (int i = 0; i < count; i++) { tri.Add(0); tri.Add((i + 1) % count + 1); tri.Add(i + 1); }
        for (int r = 1; r < rings; r++)
            for (int i = 0; i < count; i++)
            {
                int a = 1 + (r - 1) * count + i, b = 1 + (r - 1) * count + (i + 1) % count, d = a + count, e = b + count;
                tri.Add(a); tri.Add(b); tri.Add(d); tri.Add(b); tri.Add(e); tri.Add(d);
            }
        var m = new Mesh { name = "Glow" };
        m.SetVertices(v); m.SetColors(c); m.SetTriangles(tri, 0);
        m.RecalculateBounds(); return m;
    }

    /// <summary>
    /// Radius 1 coin art laid over a plain disc: a face lit from its centre, a pale rim,
    /// and (for anchors) a four-point star.
    /// </summary>
    private Mesh CoinFor(Color color)
    {
        if (!coinsByColor.TryGetValue(color, out var mesh))
        {
            mesh = CoinMesh(true, color, Color.Lerp(color, new Color(.25f, .1f, .35f), .45f));
            coinsByColor[color] = mesh;
        }
        return mesh;
    }

    private static Mesh CoinMesh(bool star) => CoinMesh(star, star ? Yellow : Gold, StarOrange);

    private static Mesh CoinMesh(bool star, Color face, Color starColor)
    {
        const int count = 48;
        const float inner = .86f;
        var v = new List<Vector3>(); var c = new List<Color>(); var tri = new List<int>();
        Color lit = Color.Lerp(face, new Color(1f, 1f, .75f), .45f), rim = Color.Lerp(face, new Color(1f, 1f, .85f), .62f);
        if (!star) { lit = Color.Lerp(face, Yellow, .7f); }
        v.Add(Vector3.zero); c.Add(lit);
        for (int i = 0; i < count; i++)
        {
            float a = i / (float)count * Mathf.PI * 2;
            v.Add(new Vector3(Mathf.Cos(a), Mathf.Sin(a)) * inner); c.Add(face);
            tri.Add(0); tri.Add((i + 1) % count + 1); tri.Add(i + 1);
        }
        int ring = v.Count;
        float rimInner = star ? inner : .7f;
        for (int i = 0; i < count; i++)
        {
            float a = i / (float)count * Mathf.PI * 2;
            var dir = new Vector3(Mathf.Cos(a), Mathf.Sin(a));
            v.Add(dir * rimInner); c.Add(rim); v.Add(dir); c.Add(rim);
            int p = ring + i * 2, q = ring + (i + 1) % count * 2;
            tri.Add(p); tri.Add(q); tri.Add(p + 1); tri.Add(q); tri.Add(q + 1); tri.Add(p + 1);
        }
        if (star) AddSparkle(v, c, tri, Vector3.zero, .4f, .3f, starColor);
        var m = new Mesh { name = star ? "Coin face" : "Gem face" };
        m.SetVertices(v); m.SetColors(c); m.SetTriangles(tri, 0);
        m.RecalculateBounds(); return m;
    }

    /// <summary>A four-point star with curved-in sides, like a twinkle.</summary>
    private static void AddSparkle(List<Vector3> v, List<Color> c, List<int> tri, Vector3 center, float radius, float pinch, Color color)
    {
        int b = v.Count;
        v.Add(center); c.Add(color);
        for (int i = 0; i < 8; i++)
        {
            float a = i * Mathf.PI / 4 + Mathf.PI / 2;
            v.Add(center + new Vector3(Mathf.Cos(a), Mathf.Sin(a)) * (i % 2 == 0 ? radius : radius * pinch)); c.Add(color);
        }
        for (int i = 0; i < 8; i++) { tri.Add(b); tri.Add(b + 1 + (i + 1) % 8); tri.Add(b + 1 + i); }
    }

    /// <summary>A vertical band: full color at y=0, transparent at y=1 (scaled and flipped per edge).</summary>
    private static Mesh BandMesh()
    {
        var m = new Mesh { name = "Band" };
        m.vertices = new[] { new Vector3(-.5f, 0), new Vector3(.5f, 0), new Vector3(-.5f, 1), new Vector3(.5f, 1) };
        m.colors = new[] { Color.white, Color.white, new Color(1, 1, 1, 0), new Color(1, 1, 1, 0) };
        m.triangles = new[] { 0, 2, 1, 1, 2, 3, 0, 1, 2, 1, 3, 2 };
        m.RecalculateBounds(); return m;
    }

    /// <summary>
    /// A range of rounded peaks spanning [0, TileWidth]: the higher of several mound trains,
    /// which meet in sharp valleys. Whole wave counts make it tile seamlessly.
    /// </summary>
    private static Mesh HillsMesh(float baseHeight, float[] amplitudes, int[] waves, int seed)
    {
        const int steps = 320;
        var rng = new System.Random(seed);
        var phases = new float[waves.Length];
        for (int i = 0; i < phases.Length; i++) phases[i] = (float)rng.NextDouble() * Mathf.PI;
        var v = new Vector3[(steps + 1) * 3]; var c = new Color[v.Length]; var tri = new int[steps * 12];
        // Lit along the ridge, settling to the layer's own color a little way down.
        Color crest = Color.white, body = new Color(.84f, .85f, .9f);
        for (int s = 0; s <= steps; s++)
        {
            float x = s / (float)steps * TileWidth;
            float y = 0;
            for (int w = 0; w < waves.Length; w++)
                y = Mathf.Max(y, amplitudes[w] * Mathf.Pow(Mathf.Abs(Mathf.Sin(x / TileWidth * Mathf.PI * waves[w] + phases[w])), 1.35f));
            y += baseHeight;
            v[s * 3] = new Vector3(x, -30); v[s * 3 + 1] = new Vector3(x, y - 2.4f); v[s * 3 + 2] = new Vector3(x, y);
            c[s * 3] = body; c[s * 3 + 1] = body; c[s * 3 + 2] = crest;
            if (s < steps)
            {
                int i = s * 12, b = s * 3;
                tri[i] = b; tri[i + 1] = b + 1; tri[i + 2] = b + 3;
                tri[i + 3] = b + 3; tri[i + 4] = b + 1; tri[i + 5] = b + 4;
                tri[i + 6] = b + 1; tri[i + 7] = b + 2; tri[i + 8] = b + 4;
                tri[i + 9] = b + 4; tri[i + 10] = b + 2; tri[i + 11] = b + 5;
            }
        }
        var m = new Mesh { name = "Hills", vertices = v, colors = c, triangles = tri };
        m.RecalculateBounds(); return m;
    }

    /// <summary>
    /// Cumulus clouds spanning [0, TileWidth], one per slot so nothing crosses the seam.
    /// Each is the outline of a heap of circles on a flat base, with a second, lower heap
    /// drawn over it in a cooler tone as its shaded side.
    /// </summary>
    private static Mesh CloudsMesh(int seed, int count, Vector2 baseRange, Vector2 widthRange, Vector2 heightRange)
    {
        var rng = new System.Random(seed);
        float Next(float a, float b) => Mathf.Lerp(a, b, (float)rng.NextDouble());
        var v = new List<Vector3>(); var c = new List<Color>(); var tri = new List<int>();
        float slot = TileWidth / count;
        for (int n = 0; n < count; n++)
        {
            float width = Mathf.Min(Next(widthRange.x, widthRange.y), slot * .9f);
            float height = Next(heightRange.x, heightRange.y);
            float baseY = Next(baseRange.x, baseRange.y);
            float x0 = (n + .5f) * slot + Next(-.5f, .5f) * (slot - width);
            // A heap of small puffs under a dome: big clouds get more puffs, not bigger ones.
            float puffSize = Mathf.Min(height * .5f, Mathf.Lerp(.5f, 1.15f, Mathf.InverseLerp(1f, 7f, height)));
            int puffCount = Mathf.Clamp(Mathf.RoundToInt(width * height / (puffSize * puffSize) * .55f) + 3, 5, 26);
            var puffs = new Vector3[puffCount]; var shade = new Vector3[puffCount];
            for (int i = 0; i < puffCount; i++)
            {
                float u = (i + Next(.15f, .85f)) / puffCount;
                float dome = Mathf.Pow(Mathf.Sin(u * Mathf.PI), .75f) * height;
                float r = puffSize * Next(.7f, 1.15f);
                float x = x0 + (u - .5f) * Mathf.Max(0, width - 2 * r);
                // Alternate puffs ride the top of the dome so the outline stays bumpy all the way along.
                float y = baseY + Mathf.Max(r * .2f, dome * (i % 2 == 0 ? Next(.8f, 1f) : Next(.35f, .8f)) - r);
                puffs[i] = new Vector3(x, y, r);
                shade[i] = new Vector3(x + Next(-.1f, .45f) * r, y - r * Next(.55f, .9f), r * Next(.7f, .95f));
            }
            AddCloud(v, c, tri, puffs, baseY, height, Color.white, new Color(.95f, .89f, .96f));
            AddCloud(v, c, tri, shade, baseY, height, new Color(.9f, .85f, .97f, .85f), new Color(.86f, .81f, .97f, .85f));
        }
        var m = new Mesh { name = "Clouds" };
        m.SetVertices(v); m.SetColors(c); m.SetTriangles(tri, 0);
        m.RecalculateBounds(); return m;
    }

    private static void AddCloud(List<Vector3> v, List<Color> c, List<int> tri, Vector3[] puffs, float baseY, float height, Color top, Color bottom)
    {
        float min = float.MaxValue, max = float.MinValue;
        foreach (var p in puffs) { min = Mathf.Min(min, p.x - p.z); max = Mathf.Max(max, p.x + p.z); }
        int steps = Mathf.Max(8, Mathf.CeilToInt((max - min) / .06f));
        bool open = false;
        for (int s = 0; s <= steps; s++)
        {
            float x = Mathf.Lerp(min, max, s / (float)steps), y = baseY;
            foreach (var p in puffs)
            {
                float d = x - p.x;
                if (Mathf.Abs(d) < p.z) y = Mathf.Max(y, p.y + Mathf.Sqrt(p.z * p.z - d * d));
            }
            int b = v.Count;
            v.Add(new Vector3(x, baseY)); v.Add(new Vector3(x, y));
            c.Add(bottom); c.Add(Color.Lerp(bottom, top, Mathf.Clamp01((y - baseY) / height)));
            if (open) { tri.Add(b - 2); tri.Add(b - 1); tri.Add(b); tri.Add(b); tri.Add(b - 1); tri.Add(b + 1); }
            open = true;
        }
    }

    /// <summary>
    /// The outline of a row of spikes spanning [0, TileWidth]: valleys near y=0 and tips up
    /// to exactly `height`. It starts and ends at the same point, so it tiles seamlessly.
    /// </summary>
    private static List<Vector2> SpikeLine(int seed, float height, float valley)
    {
        var rng = new System.Random(seed);
        float Next(float a, float b) => Mathf.Lerp(a, b, (float)rng.NextDouble());
        float rest = height * valley * .5f;
        var line = new List<Vector2> { new Vector2(0, rest) };
        float x = 0;
        for (int n = 0; x < TileWidth; n++)
        {
            float width = Next(.4f, 1.05f) * Mathf.Max(1f, height * 1.4f);
            bool last = x + width > TileWidth - .5f;
            if (last) width = TileWidth - x;
            // Every third spike is full height, so the crash line is always clearly marked.
            float tip = height * (n % 3 == 0 ? 1f : Next(.5f, .95f));
            line.Add(new Vector2(x + width * Next(.3f, .7f), tip));
            x = last ? TileWidth : x + width;
            line.Add(new Vector2(x, last ? rest : height * valley * Next(.15f, 1f)));
        }
        return line;
    }

    /// <summary>Everything under a spike outline, filled well past the edge of the screen.</summary>
    private static Mesh SpikeFill(List<Vector2> line, Color tip, Color root)
    {
        var v = new List<Vector3>(); var c = new List<Color>(); var tri = new List<int>();
        float top = 0;
        foreach (var p in line) top = Mathf.Max(top, p.y);
        for (int i = 0; i < line.Count; i++)
        {
            v.Add(new Vector3(line[i].x, -8)); v.Add(new Vector3(line[i].x, 0)); v.Add(line[i]);
            c.Add(root); c.Add(root); c.Add(Color.Lerp(root, tip, line[i].y / top));
            if (i == 0) continue;
            int b = i * 3;
            tri.AddRange(new[] { b - 3, b - 2, b, b, b - 2, b + 1, b - 2, b - 1, b + 1, b + 1, b - 1, b + 2 });
        }
        var m = new Mesh { name = "Spikes" };
        m.SetVertices(v); m.SetColors(c); m.SetTriangles(tri, 0);
        m.RecalculateBounds(); return m;
    }

    /// <summary>A bright line along a spike outline that fades out to both sides, like a glowing edge.</summary>
    private static Mesh SpikeEdge(List<Vector2> line)
    {
        const float inside = .16f, outside = .07f;
        var v = new List<Vector3>(); var c = new List<Color>(); var tri = new List<int>();
        var clear = new Color(1, 1, 1, 0);
        for (int i = 0; i < line.Count; i++)
        {
            v.Add(line[i] + Vector2.down * inside); v.Add(line[i]); v.Add(line[i] + Vector2.up * outside);
            c.Add(clear); c.Add(Color.white); c.Add(clear);
            if (i == 0) continue;
            int b = i * 3;
            tri.AddRange(new[] { b - 3, b - 2, b, b, b - 2, b + 1, b - 2, b - 1, b + 1, b + 1, b - 1, b + 2 });
        }
        var m = new Mesh { name = "Spike edges" };
        m.SetVertices(v); m.SetColors(c); m.SetTriangles(tri, 0);
        m.RecalculateBounds(); return m;
    }

    /// <summary>Water below y=0, one unit deep before scaling: bright at the surface, deeper below.</summary>
    private static Mesh WaterMesh()
    {
        var m = new Mesh { name = "Water" };
        m.vertices = new[] {
            new Vector3(-.5f, 0), new Vector3(.5f, 0), new Vector3(-.5f, -.12f), new Vector3(.5f, -.12f),
            new Vector3(-.5f, -1), new Vector3(.5f, -1) };
        Color surface = Color.white, shallow = new Color(.86f, .88f, .97f), deep = new Color(.66f, .7f, .9f);
        m.colors = new[] { surface, surface, shallow, shallow, deep, deep };
        m.triangles = new[] { 0, 1, 2, 2, 1, 3, 2, 3, 4, 4, 3, 5 };
        m.RecalculateBounds(); return m;
    }

    /// <summary>Thin streaks of light just under the waterline (y=0), spanning [0, TileWidth].</summary>
    private static Mesh GlintsMesh()
    {
        const int count = 46;
        var rng = new System.Random(19);
        var v = new List<Vector3>(); var c = new List<Color>(); var tri = new List<int>();
        for (int i = 0; i < count; i++)
        {
            float half = Mathf.Lerp(.25f, 1.1f, (float)rng.NextDouble()), thick = Mathf.Lerp(.012f, .028f, (float)rng.NextDouble());
            float x = Mathf.Lerp(half, TileWidth - half, (float)rng.NextDouble());
            float y = -Mathf.Lerp(.1f, .5f, (float)rng.NextDouble());
            var color = new Color(1, 1, 1, Mathf.Lerp(.35f, 1f, (float)rng.NextDouble()));
            int b = v.Count;
            v.Add(new Vector3(x - half, y)); v.Add(new Vector3(x, y + thick)); v.Add(new Vector3(x + half, y)); v.Add(new Vector3(x, y - thick));
            c.Add(new Color(1, 1, 1, 0)); c.Add(color); c.Add(new Color(1, 1, 1, 0)); c.Add(color);
            tri.AddRange(new[] { b, b + 1, b + 3, b + 1, b + 2, b + 3 });
        }
        var m = new Mesh { name = "Glints" };
        m.SetVertices(v); m.SetColors(c); m.SetTriangles(tri, 0);
        m.RecalculateBounds(); return m;
    }

    /// <summary>Four-point sparkles scattered across the upper sky, spanning [0, TileWidth].</summary>
    private static Mesh StarsMesh()
    {
        const int count = 54;
        var rng = new System.Random(7);
        var v = new List<Vector3>(); var c = new List<Color>(); var tri = new List<int>();
        for (int i = 0; i < count; i++)
        {
            var center = new Vector3((float)rng.NextDouble() * TileWidth, Mathf.Lerp(.2f, 6.3f, (float)rng.NextDouble()));
            float r = Mathf.Lerp(.09f, .3f, (float)(rng.NextDouble() * rng.NextDouble()));
            AddSparkle(v, c, tri, center, r, .26f, new Color(.93f, .96f, 1f, Mathf.Lerp(.45f, .95f, (float)rng.NextDouble())));
        }
        var m = new Mesh { name = "Stars" };
        m.SetVertices(v); m.SetColors(c); m.SetTriangles(tri, 0);
        m.RecalculateBounds(); return m;
    }
}
