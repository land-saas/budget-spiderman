using UnityEngine;

/// <summary>
/// A generated, looping background soundtrack: a warm pad over an Am–F–C–G progression,
/// a soft bass, a plucked arpeggio with an echo, and light drums. It reacts to play:
/// quiet on the start screen, fuller while flying, drums join as your perfect streak
/// grows, a filter opens while you charge, a chime plays on each perfect launch, and
/// it mellows at night. No audio files are needed.
/// </summary>
[RequireComponent(typeof(AudioSource))]
public sealed class TwinlineSoundtrack : MonoBehaviour
{
    public TwinSwingGame game;
    public TwinlineAtmosphere atmosphere;
    [Range(0, 1)] public float volume = .55f;
    [Range(60, 140)] public float tempo = 88f;
    [Tooltip("How much echo follows the plucked notes and chime. 0 is fully dry, 1 is the original long echo.")]
    [Range(0, 1)] public float echo = .25f;
    public KeyCode muteKey = KeyCode.M;

    // Chords as MIDI notes (pad voicing), and their bass roots.
    private static readonly int[][] Chords =
    {
        new[] { 57, 60, 64, 69 }, // A minor
        new[] { 53, 57, 60, 65 }, // F major
        new[] { 55, 60, 64, 67 }, // C major
        new[] { 55, 59, 62, 67 }, // G major
    };
    private static readonly int[] Roots = { 45, 41, 48, 43 };
    private static readonly int[] ArpPattern = { 0, 1, 2, 3, 2, 1, 3, 2 };
    private static readonly float[] Detune = { .9975f, 1.0025f };

    // Written by the main thread, read by the audio thread.
    private volatile float targetPad = 1, targetArp, targetBass, targetKick, targetHat, targetBright = .5f, targetMaster;
    private volatile bool chimeQueued;

    // Audio-thread state.
    private double sampleRate = 48000;
    private long sampleIndex;
    private readonly double[,] padPhase = new double[4, 8];
    private double arpPhase, bassPhase, kickPhase, chimePhase;
    private float pad = 1, arp, bass, kick, hat, bright = .5f, master;
    private float lowLeft, lowRight, hatLow;
    private float[] delayLeft, delayRight;
    private int delayIndex;
    private double chimeStart = -1;
    private int chimeChord;
    private uint noise = 22222;
    private bool muted;
    private float duck;

    private void Start()
    {
        sampleRate = AudioSettings.outputSampleRate;
        int delaySamples = Mathf.Max(1, (int)(sampleRate * 60.0 / tempo * 1.5)); // dotted quarter
        delayLeft = new float[delaySamples];
        delayRight = new float[delaySamples];
        var source = GetComponent<AudioSource>();
        source.playOnAwake = false; source.loop = true; source.spatialBlend = 0; source.volume = 1;
        source.Play();
        if (game != null) { game.Launched += OnLaunch; game.Crashed += OnCrash; }
    }

    private void OnCrash(Vector3 position) => duck = 1;

    private void OnDestroy()
    {
        if (game != null) { game.Launched -= OnLaunch; game.Crashed -= OnCrash; }
    }

    private void OnLaunch(Vector3 position, Vector2 velocity, bool perfect)
    {
        if (perfect) chimeQueued = true;
    }

    private void Update()
    {
        if (Input.GetKeyDown(muteKey)) muted = !muted;
        if (game == null) return;
        var state = game.State;
        bool playing = state == TwinSwingGame.Mode.Flying || state == TwinSwingGame.Mode.Countdown;
        float night = atmosphere != null ? atmosphere.Night : .5f;

        // Dip the music under the crash sound, then let it come back.
        duck = Mathf.MoveTowards(duck, 0, Time.unscaledDeltaTime / .9f);
        targetMaster = muted ? 0 : volume * (1 - .75f * duck);
        targetPad = 1;
        targetBass = playing ? 1 : state == TwinSwingGame.Mode.Ready ? .45f : .2f;
        targetArp = playing ? 1 - .35f * night : state == TwinSwingGame.Mode.Ready ? .4f : .15f;
        targetKick = state == TwinSwingGame.Mode.Flying && game.Streak >= 1 ? 1 : 0;
        targetHat = state == TwinSwingGame.Mode.Flying && game.Streak >= 2 ? 1 - .4f * night : 0;
        float brightness = Mathf.Lerp(.75f, .35f, night) + .3f * game.ChargeAmount;
        if (state == TwinSwingGame.Mode.Crashed) brightness = .12f;
        targetBright = Mathf.Clamp01(brightness);
    }

    private static double Midi(int note) => 440.0 * System.Math.Pow(2, (note - 69) / 12.0);

    private float Noise()
    {
        noise ^= noise << 13; noise ^= noise >> 17; noise ^= noise << 5;
        return (noise & 0xFFFF) / 32768f - 1f;
    }

    private void OnAudioFilterRead(float[] data, int channels)
    {
        if (delayLeft == null) return;
        double twoPi = System.Math.PI * 2, dt = 1.0 / sampleRate;
        double beatsPerSecond = tempo / 60.0;
        float smooth = (float)(1 - System.Math.Exp(-dt / .4)); // ~0.4 s parameter glide
        bool startChime = chimeQueued;
        if (startChime) chimeQueued = false;

        for (int i = 0; i < data.Length; i += channels)
        {
            pad += (targetPad - pad) * smooth; arp += (targetArp - arp) * smooth;
            bass += (targetBass - bass) * smooth; kick += (targetKick - kick) * smooth;
            hat += (targetHat - hat) * smooth; bright += (targetBright - bright) * smooth;
            master += (targetMaster - master) * smooth;

            double time = sampleIndex * dt;
            double beats = time * beatsPerSecond;
            int bar = (int)(beats / 4);
            int chord = bar % 4, previous = (chord + 3) % 4;
            double barBeat = beats - bar * 4;
            if (startChime && i == 0) { chimeStart = time; chimeChord = chord; }

            // Pad: crossfade from the previous chord over the first beat and a bit.
            float fade = Mathf.Clamp01((float)(barBeat / 1.3));
            fade = fade * fade * (3 - 2 * fade);
            float padSample = 0;
            for (int slot = 0; slot < 2; slot++)
            {
                int c = slot == 0 ? chord : previous;
                float weight = slot == 0 ? fade : 1 - fade;
                if (weight < .001f) continue;
                for (int n = 0; n < 4; n++)
                    for (int d = 0; d < 2; d++)
                    {
                        int k = n * 2 + d;
                        double phase = padPhase[c, k] + twoPi * Midi(Chords[c][n]) * Detune[d] * dt;
                        if (phase > twoPi) phase -= twoPi;
                        padPhase[c, k] = phase;
                        padSample += weight * (float)(System.Math.Sin(phase) + .22 * System.Math.Sin(2 * phase) + .08 * System.Math.Sin(3 * phase));
                    }
            }
            padSample *= .125f * (.85f + .15f * (float)System.Math.Sin(twoPi * .13 * time)); // slow swell

            // Arpeggio: one plucked note per eighth.
            double eighths = beats * 2;
            long eighth = (long)eighths;
            double sinceEighth = (eighths - eighth) / (beatsPerSecond * 2);
            int arpNote = Chords[chord][ArpPattern[eighth % 8]] + 12;
            arpPhase += twoPi * Midi(arpNote) * dt; if (arpPhase > twoPi) arpPhase -= twoPi;
            float arpEnv = (float)(System.Math.Exp(-sinceEighth * 7) * System.Math.Min(1, sinceEighth * 250));
            float arpSample = arpEnv * (float)(System.Math.Sin(arpPhase) + .4 * arpEnv * System.Math.Sin(2 * arpPhase));
            if ((eighth & 1) == 1) arpSample *= .7f;

            // Bass: on beats 1 and 3, plus a pickup on the "and" of 4.
            double sinceBass = barBeat >= 3.5 ? barBeat - 3.5 : barBeat >= 2 ? barBeat - 2 : barBeat;
            sinceBass /= beatsPerSecond;
            int root = barBeat >= 3.5 ? Roots[(chord + 1) % 4] : Roots[chord];
            bassPhase += twoPi * Midi(root) * dt; if (bassPhase > twoPi) bassPhase -= twoPi;
            float bassEnv = (float)(System.Math.Exp(-sinceBass * 2.5) * System.Math.Min(1, sinceBass * 300));
            float bassSample = bassEnv * (float)(System.Math.Sin(bassPhase) + .25 * System.Math.Sin(2 * bassPhase));

            // Kick on beats 1 and 3; soft hats on the off-beats.
            double sinceKick = (beats % 2) / beatsPerSecond;
            double kickFreq = 45 + 75 * System.Math.Exp(-sinceKick * 30);
            kickPhase += twoPi * kickFreq * dt; if (kickPhase > twoPi) kickPhase -= twoPi;
            float kickSample = (float)(System.Math.Sin(kickPhase) * System.Math.Exp(-sinceKick * 13));
            float white = Noise();
            hatLow += .3f * (white - hatLow);
            float hatSample = (eighth & 1) == 1 ? (white - hatLow) * (float)System.Math.Exp(-sinceEighth * 45) : 0;

            // Chime: three rising notes when a perfect launch happens.
            float chimeSample = 0;
            if (chimeStart >= 0)
            {
                double since = time - chimeStart;
                if (since > 1.6) chimeStart = -1;
                else
                {
                    int step = System.Math.Min(2, (int)(since / .085));
                    double stepSince = since - step * .085;
                    int note = Chords[chimeChord][1 + step] + 24;
                    chimePhase += twoPi * Midi(note) * dt; if (chimePhase > twoPi) chimePhase -= twoPi;
                    chimeSample = (float)((System.Math.Sin(chimePhase) + .3 * System.Math.Sin(3 * chimePhase)) * System.Math.Exp(-stepSince * 5) * System.Math.Min(1, stepSince * 400));
                }
            }

            // Ping-pong echo on the arpeggio and chime.
            float echoAmount = echo, feedback = .45f * echoAmount;
            float send = arpSample * arp * .5f + chimeSample * .4f;
            float echoL = delayLeft[delayIndex], echoR = delayRight[delayIndex];
            delayLeft[delayIndex] = send + echoR * feedback;
            delayRight[delayIndex] = echoL * feedback;
            delayIndex = (delayIndex + 1) % delayLeft.Length;

            float dry = padSample * pad * .9f + arpSample * arp * .55f + bassSample * bass * .55f
                      + kickSample * kick * .6f + hatSample * hat * .08f + chimeSample * .45f;
            float left = dry + echoL * .5f * echoAmount, right = dry + echoR * .5f * echoAmount;

            // Gentle low-pass: darker at night and after a crash, opens while charging.
            float cutoff = Mathf.Lerp(500f, 7000f, bright * bright);
            float a = 1 - Mathf.Exp(-2 * Mathf.PI * cutoff / (float)sampleRate);
            lowLeft += a * (left - lowLeft); lowRight += a * (right - lowRight);
            float outL = lowLeft * master * .5f, outR = lowRight * master * .5f;
            outL /= 1 + Mathf.Abs(outL); outR /= 1 + Mathf.Abs(outR); // soft clip

            if (channels == 1) data[i] += (outL + outR) * .5f;
            else
            {
                data[i] += outL; data[i + 1] += outR;
                for (int ch = 2; ch < channels; ch++) data[i + ch] += (outL + outR) * .5f;
            }
            sampleIndex++;
        }
    }
}
