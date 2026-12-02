using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Presentation only: a sky that moves from day through sunset to night and dawn as you
/// travel, a sun and moon, parallax stars and hills, soft glows
/// on the player, anchors and gems, a motion trail, and particle bursts for grabs,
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
    [Range(0, 1)] public float startPhase = .12f;
    [Tooltip("How quickly the sky catches up with the time of day, including the rewind after a retry.")]
    [Min(.05f)] public float skyEasing = .8f;
    /// <summary>Time of day, 0..1 (0 = midday).</summary>
    public float Phase { get; private set; }
    /// <summary>0 in full daylight, 1 at night. Read by the soundtrack.</summary>
    public float Night { get; private set; }
    [Header("Sky (used when Day and Night is off)")]
    public Color skyTop = new Color(.05f, .04f, .12f);
    public Color skyMiddle = new Color(.17f, .06f, .2f);
    public Color skyHorizon = new Color(.46f, .13f, .17f);
    public Color sunColor = new Color(1f, .6f, .27f);
    [Header("Hills")]
    public Color farHills = new Color(.22f, .07f, .18f);
    public Color nearHills = new Color(.1f, .035f, .1f);
    [Range(0, 1)] public float farParallax = .85f;
    [Range(0, 1)] public float nearParallax = .6f;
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
    private Mesh disc, glow, diamond;
    private Transform sky, sun, moon;
    private Mesh skyMesh;
    private readonly Color[] skyColors = new Color[6];
    private MeshRenderer sunHalo, sunCore, moonHalo, moonCore;
    private Transform[] starLayer, farLayer, nearLayer;
    private bool phaseStarted;

    /// <summary>One moment of the day: every color the scenery needs.</summary>
    private struct SkyKey
    {
        public float at; public Color top, middle, horizon, far, near, sun; public float sunHeight, stars, moon;
        public SkyKey(float at, Color top, Color middle, Color horizon, Color far, Color near, Color sun, float sunHeight, float stars, float moon)
        { this.at = at; this.top = top; this.middle = middle; this.horizon = horizon; this.far = far; this.near = near; this.sun = sun; this.sunHeight = sunHeight; this.stars = stars; this.moon = moon; }
    }

    private static readonly SkyKey[] Day =
    {
        new SkyKey(0f,   new Color(.16f,.38f,.70f), new Color(.40f,.62f,.86f), new Color(.93f,.80f,.62f), new Color(.30f,.42f,.58f), new Color(.15f,.22f,.35f), new Color(1f,.93f,.70f), 3.8f, 0f, 0f),
        new SkyKey(.22f, new Color(.18f,.32f,.62f), new Color(.55f,.55f,.72f), new Color(1f,.70f,.45f),  new Color(.36f,.32f,.48f), new Color(.18f,.15f,.28f), new Color(1f,.80f,.45f), 1.4f, 0f, 0f),
        new SkyKey(.38f, new Color(.18f,.11f,.32f), new Color(.62f,.24f,.33f), new Color(1f,.55f,.28f),  new Color(.38f,.13f,.25f), new Color(.17f,.06f,.14f), new Color(1f,.58f,.25f), -1.6f, .15f, 0f),
        new SkyKey(.50f, new Color(.05f,.04f,.12f), new Color(.17f,.06f,.20f), new Color(.46f,.13f,.17f), new Color(.22f,.07f,.18f), new Color(.10f,.035f,.10f), new Color(1f,.45f,.22f), -4.2f, .6f, .3f),
        new SkyKey(.68f, new Color(.01f,.01f,.04f), new Color(.03f,.03f,.10f), new Color(.09f,.07f,.18f), new Color(.07f,.06f,.14f), new Color(.025f,.02f,.06f), new Color(1f,.45f,.22f), -6f, 1f, 1f),
        new SkyKey(.84f, new Color(.03f,.03f,.10f), new Color(.10f,.08f,.22f), new Color(.30f,.16f,.30f), new Color(.12f,.08f,.20f), new Color(.05f,.03f,.09f), new Color(1f,.50f,.40f), -4.4f, .7f, .7f),
        new SkyKey(.93f, new Color(.12f,.16f,.36f), new Color(.48f,.38f,.58f), new Color(1f,.68f,.55f),  new Color(.32f,.28f,.45f), new Color(.15f,.12f,.24f), new Color(1f,.66f,.48f), -1.0f, .15f, .15f),
        new SkyKey(1f,   new Color(.16f,.38f,.70f), new Color(.40f,.62f,.86f), new Color(.93f,.80f,.62f), new Color(.30f,.42f,.58f), new Color(.15f,.22f,.35f), new Color(1f,.93f,.70f), 3.8f, 0f, 0f),
    };
    private readonly List<Transform[]> layers = new List<Transform[]>();
    private readonly List<float> layerParallax = new List<float>();
    private MeshRenderer ceilingBand, floorBand;
    private TrailRenderer trail;
    private Transform playerGlow;
    private MeshRenderer playerGlowRenderer;
    private readonly List<MeshRenderer> anchorHalos = new List<MeshRenderer>();
    private readonly List<MeshRenderer> gemHalos = new List<MeshRenderer>();
    private readonly List<Transform> gemSparkles = new List<Transform>();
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

    private void Start()
    {
        if (game == null) game = GetComponent<TwinSwingGame>();
        var shader = Resources.Load<Shader>("FlatInk");
        if (game == null || shader == null) { enabled = false; return; }
        ink = new Material(shader) { name = "Atmosphere ink" };
        block = new MaterialPropertyBlock();
        disc = Disc(1f, Color.white, Color.white, 40);
        glow = Disc(1f, Color.white, new Color(1, 1, 1, 0), 40);
        diamond = Diamond();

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
        foreach (var o in new Object[] { ink, disc, glow, diamond })
            if (o != null) Destroy(o);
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
        sunHalo = Renderer("Sun glow", glow, -96, sun); sunHalo.transform.localScale = Vector3.one * 5.5f;
        sunCore = Renderer("Sun", disc, -95, sun); sunCore.transform.localScale = Vector3.one * 1.25f;

        moon = new GameObject("Moon").transform;
        moon.SetParent(transform, false);
        moonHalo = Renderer("Moon glow", glow, -96, moon); moonHalo.transform.localScale = Vector3.one * 2.6f;
        moonCore = Renderer("Moon", disc, -95, moon); moonCore.transform.localScale = Vector3.one * .7f;

        // Hills are baked in light grey and tinted per frame, so they can follow the time of day.
        var hillShade = new Color(.85f, .85f, .85f);
        starLayer = AddLayer("Stars", StarsMesh(), -97, .95f);
        farLayer = AddLayer("Far hills", HillsMesh(-3.3f, new[] { 1.0f, .55f, .3f }, new[] { 2, 5, 9 }, hillShade, 1), -90, farParallax);
        nearLayer = AddLayer("Near hills", HillsMesh(-5.0f, new[] { .8f, .4f, .22f }, new[] { 3, 7, 13 }, hillShade, 2), -85, nearParallax);
        ApplySky(SampleDay(startPhase));

        ceilingBand = Renderer("Ceiling glow", BandMesh(), 1, transform);
        floorBand = Renderer("Floor glow", BandMesh(), 1, transform);
    }

    private Transform[] AddLayer(string name, Mesh mesh, int order, float parallax)
    {
        var copies = new Transform[3];
        for (int i = 0; i < copies.Length; i++)
            copies[i] = Renderer(name + " " + i, mesh, order, transform).transform;
        layers.Add(copies);
        layerParallax.Add(parallax);
        return copies;
    }

    // ---------- Day and night ----------

    private SkyKey Fixed() => new SkyKey(0, skyTop, skyMiddle, skyHorizon, farHills, nearHills, sunColor, -1.6f, .6f, 0f);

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
            Color.Lerp(a.far, b.far, k), Color.Lerp(a.near, b.near, k), Color.Lerp(a.sun, b.sun, k),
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

        Tint(sunHalo, new Color(key.sun.r, key.sun.g * .85f, key.sun.b, .45f));
        Tint(sunCore, key.sun);
        Tint(moonHalo, new Color(.75f, .8f, 1f, .22f * key.moon));
        Tint(moonCore, new Color(.93f, .94f, 1f, .95f * key.moon));
        foreach (var star in starLayer) Tint(star.GetComponent<MeshRenderer>(), new Color(1, 1, 1, key.stars));
        foreach (var hill in farLayer) Tint(hill.GetComponent<MeshRenderer>(), key.far);
        foreach (var hill in nearLayer) Tint(hill.GetComponent<MeshRenderer>(), key.near);
        sunHeight = key.sunHeight;
        moonVisible = key.moon > .01f;
    }

    private float sunHeight = -1.6f;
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
            halo.transform.localScale = Vector3.one * .6f;
            anchorHalos.Add(halo);
        }
        foreach (var gem in game.Gems)
        {
            var halo = Renderer("Gem glow", glow, 4, gem.transform);
            halo.transform.localScale = Vector3.one * .42f;
            gemHalos.Add(halo);
            var sparkle = Renderer("Gem sparkle", diamond, 6, gem.visual).transform;
            // The visual is scaled; undo that so the sparkle has a consistent world size.
            Vector3 s = gem.visual.lossyScale;
            sparkle.localScale = new Vector3(.08f / Mathf.Max(.001f, s.x), .11f / Mathf.Max(.001f, s.y), 1);
            gemSparkles.Add(sparkle);
            gemVisualRest.Add(gem.visual.localPosition);
        }

        if (game.rope != null)
        {
            game.rope.colorGradient = Gradient2(Red, Yellow);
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
        sun.position = new Vector3(c.x + halfWidth * .42f, sunHeight, 0);
        moon.position = new Vector3(c.x - halfWidth * .38f, 3.9f, 0);
        moon.gameObject.SetActive(moonVisible);

        for (int l = 0; l < layers.Count; l++)
        {
            float origin = c.x * layerParallax[l];
            float first = origin + Mathf.Floor((c.x - halfWidth - origin) / TileWidth) * TileWidth;
            for (int i = 0; i < layers[l].Length; i++)
                layers[l][i].position = new Vector3(first + i * TileWidth, 0, 0);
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
            float pulse = 1 + .07f * Mathf.Sin(t * 2.2f + i * 1.7f);
            float scale = .6f; Color color = new Color(Yellow.r, Yellow.g, Yellow.b, .22f);
            if (anchor == game.ActiveAnchor)
            {
                // The held anchor's glow shifts from gold to red as the rope wears out.
                float wear = game.RopeWear;
                scale = .8f; color = Color.Lerp(new Color(Gold.r, Gold.g, Gold.b, .4f), new Color(Red.r, Red.g, Red.b, .55f), wear);
                if (wear > .7f) pulse = 1 + .15f * Mathf.Sin(t * 18);
            }
            else if (anchor == game.SlippedAnchor) { scale = .45f; color = new Color(.6f, .6f, .7f, .12f); }
            else if (anchor == game.HighlightedAnchor) { scale = 1.05f; color = new Color(Yellow.r, Yellow.g, Yellow.b, .45f); pulse = 1 + .12f * Mathf.Sin(t * 7); }
            anchorHalos[i].transform.localScale = Vector3.one * scale * pulse;
            Tint(anchorHalos[i], color);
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
            Tint(gemHalos[i], new Color(Gold.r, Gold.g, Gold.b, .3f));
            float twinkle = .55f + .45f * Mathf.Max(0, Mathf.Sin(t * 4.5f + i * 2.3f));
            gemSparkles[i].localRotation = Quaternion.Euler(0, 0, Mathf.Sin(phase * .5f) * 15);
            Tint(gemSparkles[i].GetComponent<MeshRenderer>(), new Color(1, .97f, .85f, twinkle));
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
        band.transform.position = new Vector3(x, edge, 0);
        band.transform.localScale = new Vector3(halfWidth * 2 + 4, inward * 1.4f, 1);
        float distance = Mathf.Abs(game.player.position.y - edge);
        float danger = Mathf.Clamp01(1 - distance / 3f);
        Tint(band, new Color(Red.r, Red.g * .7f, Red.b, (.16f + .4f * danger) * glowStrength));
    }

    // ---------- Event effects ----------

    private void OnGem(Vector3 position)
    {
        Burst(position, Gold, 14, 3.2f, .1f);
        Burst(position, Color.white, 5, 2f, .06f);
        RingAt(position, Gold, .9f, .35f);
    }

    private void OnGrab(Vector3 anchor) => RingAt(anchor, Yellow, .7f, .3f);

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
        Color near = Red, far = Color.Lerp(Yellow, Red, wear);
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

    private static Mesh Diamond()
    {
        var m = new Mesh { name = "Diamond" };
        m.vertices = new[] { new Vector3(0, 1), new Vector3(.6f, 0), new Vector3(0, -1), new Vector3(-.6f, 0) };
        m.colors = new[] { Color.white, Color.white, Color.white, Color.white };
        m.triangles = new[] { 0, 1, 2, 0, 2, 3 };
        m.RecalculateBounds(); return m;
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

    /// <summary>A rolling silhouette spanning [0, TileWidth]; integer wave counts make it tile seamlessly.</summary>
    private static Mesh HillsMesh(float baseHeight, float[] amplitudes, int[] waves, Color color, int seed)
    {
        const int steps = 160;
        var rng = new System.Random(seed);
        var phases = new float[waves.Length];
        for (int i = 0; i < phases.Length; i++) phases[i] = (float)rng.NextDouble() * Mathf.PI * 2;
        var v = new Vector3[(steps + 1) * 2]; var c = new Color[v.Length]; var tri = new int[steps * 6];
        Color top = Color.Lerp(color, Color.white, .06f);
        for (int s = 0; s <= steps; s++)
        {
            float x = s / (float)steps * TileWidth;
            float y = baseHeight;
            for (int w = 0; w < waves.Length; w++)
                y += amplitudes[w] * Mathf.Sin(x / TileWidth * Mathf.PI * 2 * waves[w] + phases[w]);
            v[s * 2] = new Vector3(x, -30); v[s * 2 + 1] = new Vector3(x, y);
            c[s * 2] = color; c[s * 2 + 1] = top;
            if (s < steps)
            {
                int i = s * 6, b = s * 2;
                tri[i] = b; tri[i + 1] = b + 1; tri[i + 2] = b + 2;
                tri[i + 3] = b + 2; tri[i + 4] = b + 1; tri[i + 5] = b + 3;
            }
        }
        var m = new Mesh { name = "Hills", vertices = v, colors = c, triangles = tri };
        m.RecalculateBounds(); return m;
    }

    private static Mesh StarsMesh()
    {
        const int count = 90;
        var rng = new System.Random(7);
        var v = new List<Vector3>(); var c = new List<Color>(); var tri = new List<int>();
        for (int i = 0; i < count; i++)
        {
            var center = new Vector3((float)rng.NextDouble() * TileWidth, Mathf.Lerp(-.5f, 7f, (float)rng.NextDouble()));
            float r = Mathf.Lerp(.015f, .05f, (float)(rng.NextDouble() * rng.NextDouble()));
            var color = new Color(1, .93f, .85f, Mathf.Lerp(.25f, .85f, (float)rng.NextDouble()));
            int b = v.Count;
            v.Add(center + new Vector3(0, r)); v.Add(center + new Vector3(r, 0));
            v.Add(center + new Vector3(0, -r)); v.Add(center + new Vector3(-r, 0));
            for (int k = 0; k < 4; k++) c.Add(color);
            tri.AddRange(new[] { b, b + 1, b + 2, b, b + 2, b + 3 });
        }
        var m = new Mesh { name = "Stars" };
        m.SetVertices(v); m.SetColors(c); m.SetTriangles(tri, 0);
        m.RecalculateBounds(); return m;
    }
}
