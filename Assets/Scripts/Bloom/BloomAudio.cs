using System;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Bloom
{
    internal enum BloomCue
    {
        Melee, Hit, Hurt, Kill, Fuel, Level, Boss, Dock, Win, Start, Grab, Release, Dash, Case, MiniMapUnlocked, AreaMapUnlocked,
        Shotgun, Reload, DroneFire, DroneBlast, AirdropLand, Threat, AutomaticShot
    }

    internal sealed class BloomAudio
    {
        private const int SampleRate = 22050;
        private readonly AudioSource effects;
        private readonly AudioSource ambient;
        private readonly AudioClip[] clips;
        private readonly AudioClip ambience;
        private float swingTime;
        private float hitTime;
        private bool muted;

        internal BloomAudio(GameObject host)
        {
            effects = host.AddComponent<AudioSource>();
            effects.playOnAwake = false;
            ambient = host.AddComponent<AudioSource>();
            ambient.playOnAwake = false;
            ambient.loop = true;
            ambient.volume = 0.18f;
            ambience = Atmosphere();
            ambient.clip = ambience;
            clips = new AudioClip[Enum.GetValues(typeof(BloomCue)).Length];
            Set(BloomCue.Melee, .12f, 210, 370, .70f, .24f);
            Set(BloomCue.Hit, .12f, 194, 115, .35f, .20f);
            Set(BloomCue.Hurt, .31f, 108, 62, .38f, .45f);
            Set(BloomCue.Kill, .19f, 245, 82, .33f, .27f);
            Set(BloomCue.Fuel, .40f, 420, 810, .02f, .32f, 3);
            Set(BloomCue.Level, .57f, 390, 840, .02f, .32f, 4);
            Set(BloomCue.Boss, .74f, 90, 54, .16f, .49f, 2);
            Set(BloomCue.Dock, .40f, 165, 275, .03f, .27f, 2);
            Set(BloomCue.Win, 1.1f, 310, 760, .01f, .40f, 5);
            Set(BloomCue.Start, .34f, 300, 540, .02f, .32f, 2);
            Set(BloomCue.Grab, .13f, 600, 238, .23f, .57f);
            Set(BloomCue.Release, .14f, 162, 370, .41f, .26f);
            Set(BloomCue.Dash, .22f, 125, 390, .60f, .40f);
            Set(BloomCue.Case, .17f, 635, 235, .38f, .32f, 2);
            Set(BloomCue.MiniMapUnlocked, .42f, 420, 780, .02f, .32f, 3);
            Set(BloomCue.AreaMapUnlocked, .52f, 440, 880, .02f, .32f, 4);
            Set(BloomCue.Shotgun, .21f, 142, 54, .78f, .60f);
            Set(BloomCue.Reload, .27f, 360, 235, .58f, .27f, 3);
            Set(BloomCue.DroneFire, .18f, 530, 260, .24f, .30f);
            Set(BloomCue.DroneBlast, .34f, 122, 43, .77f, .54f);
            Set(BloomCue.AirdropLand, .33f, 172, 72, .43f, .33f);
            Set(BloomCue.Threat, .48f, 125, 242, .18f, .39f, 3);
            Set(BloomCue.AutomaticShot, .095f, 248, 91, .82f, .50f);
            ambient.Play();
        }

        internal void Play(BloomCue cue, float volume = 1f)
        {
            if (muted) return;
            float time = Time.unscaledTime;
            if (cue == BloomCue.Melee)
            {
                if (time < swingTime) return;
                swingTime = time + .10f;
            }
            if (cue == BloomCue.Hit)
            {
                if (time < hitTime) return;
                hitTime = time + .10f;
            }
            effects.PlayOneShot(clips[(int)cue], volume);
        }

        internal void SetMuted(bool value)
        {
            muted = value;
            effects.mute = value;
            ambient.mute = value;
        }

        internal void Dispose()
        {
            foreach (var clip in clips)
                Object.Destroy(clip);
            Object.Destroy(ambience);
        }

        private void Set(BloomCue cue, float length, float from, float to, float noise,
            float strength, int steps = 0)
        {
            var data = new float[Mathf.CeilToInt(length * SampleRate)];
            var random = new System.Random((int)cue + 305);
            float phase = 0f;
            for (int i = 0; i < data.Length; i++)
            {
                float t = (float)i / data.Length;
                float pitch = steps > 1 ? Mathf.Floor(t * steps) / (steps - 1) : t;
                phase += Mathf.Lerp(from, to, pitch) * (2f * Mathf.PI / SampleRate);
                float envelope = Mathf.Min(t * 75, 1) * Mathf.Pow(1 - t, 1.35f);
                float wave = .78f * Mathf.Sin(phase) + .19f * Mathf.Sin(phase * 2) + .06f * Mathf.Sin(phase * 3);
                float grit = ((float)random.NextDouble() * 2f - 1f) * noise;
                data[i] = (wave * (1 - noise * .6f) + grit) * envelope * strength;
            }
            clips[(int)cue] = Clip(cue.ToString(), data);
        }

        private static AudioClip Atmosphere()
        {
            const int duration = 12;
            var data = new float[duration * SampleRate];
            for (int i = 0; i < data.Length; i++)
            {
                float t = i * (2f * Mathf.PI / data.Length);
                float pulse = .65f + .22f * Mathf.Cos(t) + .13f * Mathf.Cos(5 * t);
                data[i] = pulse * (.12f * Mathf.Sin(660 * t) + .06f * Mathf.Sin(991 * t)
                    + .043f * Mathf.Sin(1327 * t) + .024f * Mathf.Sin(1882 * t));
            }
            return Clip("Quay ambience", data);
        }

        private static AudioClip Clip(string name, float[] data)
        {
            var clip = AudioClip.Create(name, data.Length, 1, SampleRate, false);
            clip.SetData(data, 0);
            return clip;
        }
    }
}
