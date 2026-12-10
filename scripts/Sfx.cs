using Godot;
using System;
using System.Collections.Generic;

namespace AimTrainer;

/// <summary>
/// Sons générés par synthèse au lancement (aucun fichier audio) : tirs, hits, pas, recharge...
/// </summary>
public partial class Sfx : Node
{
    public static Sfx I { get; private set; }

    const int Rate = 44100;
    readonly Dictionary<string, AudioStreamPlayer> _players = new();
    readonly List<AudioStreamPlayer3D> _steps3D = new();   // pas des bots, placés dans le monde
    int _nextStep3D;
    readonly RandomNumberGenerator _rng = new();

    public override void _Ready()
    {
        I = this;
        _rng.Randomize();

        foreach (var def in WeaponDef.All)
            Add("shot_" + def.Type, Shot(def.Sound, (int)def.Type + 7), 6);

        Add("hit", Tone(new[] { 2400f, 3600f }, 0.07f, 0.018f, 0.45f), 4);
        Add("kill", Kill(), 3);
        Add("hurt", Thud(0.2f, 0.05f, 140f, 0.25f, 0.9f, 31), 3);
        var step = ToWav(Thud(0.13f, 0.035f, 85f, 0.08f, 0.55f, 11));
        AddStream("step", step, 3);
        // Pas des bots : son en 3D, on entend de quel côté et à quelle distance ils courent.
        for (int k = 0; k < 8; k++)
        {
            var p = new AudioStreamPlayer3D
            {
                Stream = step,
                UnitSize = 5f,
                MaxDistance = 45f,
                AttenuationModel = AudioStreamPlayer3D.AttenuationModelEnum.InverseDistance,
            };
            AddChild(p);
            _steps3D.Add(p);
        }
        Add("land", Thud(0.22f, 0.06f, 65f, 0.06f, 0.8f, 12), 2);
        Add("equip", Clicks(new[] { 0f, 0.09f, 0.16f }, 0.25f, 0.35f, 24), 1);
        Add("zoom", Clicks(new[] { 0f }, 0.05f, 0.25f, 25), 2);

        // Série de kills : fichier perso sons/killN.(mp3|ogg|wav) sinon son généré.
        for (int level = 1; level <= Stats.MaxStreak; level++)
            AddStream("streak" + level, LoadUserSound("kill" + level) ?? ToWav(StreakTone(level)), 2);
    }

    void Add(string name, float[] samples, int polyphony) => AddStream(name, ToWav(samples), polyphony);

    void AddStream(string name, AudioStream stream, int polyphony)
    {
        var p = new AudioStreamPlayer { Stream = stream, MaxPolyphony = polyphony };
        AddChild(p);
        _players[name] = p;
    }

    public static void PlayStreak(int level, float volume) =>
        Play("streak" + Mathf.Clamp(level, 1, Stats.MaxStreak), volume);

    /// <summary>Charge un son déposé par l'utilisateur dans le dossier "sons" du projet.</summary>
    static AudioStream LoadUserSound(string baseName)
    {
        string dir = ProjectSettings.GlobalizePath("res://sons");
        foreach (string ext in new[] { "mp3", "ogg", "wav" })
        {
            string path = System.IO.Path.Combine(dir, baseName + "." + ext);
            if (!System.IO.File.Exists(path)) continue;
            try
            {
                byte[] bytes = System.IO.File.ReadAllBytes(path);
                AudioStream stream = ext switch
                {
                    "mp3" => new AudioStreamMP3 { Data = bytes },
                    "ogg" => AudioStreamOggVorbis.LoadFromBuffer(bytes),
                    _ => AudioStreamWav.LoadFromBuffer(bytes),
                };
                if (stream != null)
                {
                    GD.Print($"Son perso chargé : {baseName}.{ext}");
                    return stream;
                }
            }
            catch (Exception e)
            {
                GD.PushWarning($"Impossible de lire {path} : {e.Message}");
            }
        }
        return null;
    }

    /// <summary>Son de série généré : plus le niveau est haut, plus il y a de notes et plus c'est aigu.</summary>
    static float[] StreakTone(int level)
    {
        float[] scale = { 523.25f, 659.25f, 783.99f, 1046.5f, 1318.5f, 1568f };
        int notes = level + 1;
        const float step = 0.065f;
        float length = step * notes + 0.35f;
        int n = (int)(length * Rate);
        var o = new float[n];

        for (int i = 0; i < n; i++)
        {
            float t = (float)i / Rate;
            float s = 0;
            for (int k = 0; k < notes; k++)
            {
                float start = k * step;
                if (t < start) break;
                float lt = t - start;
                float f = scale[Math.Min(k + level - 1, scale.Length - 1)];
                bool last = k == notes - 1;
                float env = Mathf.Exp(-lt / (last ? 0.18f : 0.06f)) * Mathf.Min(1f, lt / 0.002f);
                s += (Mathf.Sin(Mathf.Tau * f * lt) + 0.35f * Mathf.Sin(Mathf.Tau * f * 2f * lt)) * env;
            }
            // Coup sourd qui grossit avec la série.
            float boom = Mathf.Sin(Mathf.Tau * 70f * t) * Mathf.Exp(-t / 0.08f) * 0.15f * level;
            o[i] = (float)Math.Tanh((s * 0.35f + boom) * 1.2f) * 0.8f;
        }
        FadeOut(o);
        return o;
    }

    public static void Play(string name, float volume = 1f, float pitchVariation = 0f)
    {
        if (I == null || !I._players.TryGetValue(name, out var p)) return;
        float v = Settings.I.VolumeMaster * volume;
        if (v <= 0.001f) return;
        p.VolumeDb = Mathf.LinearToDb(v);
        p.PitchScale = 1f + (pitchVariation > 0 ? I._rng.RandfRange(-pitchVariation, pitchVariation) : 0f);
        p.Play();
    }

    /// <summary>Bruit de pas d'un bot à une position du monde.</summary>
    public static void PlayStepAt(Vector3 pos, float volume = 1f, float pitchVariation = 0.12f)
    {
        if (I == null || I._steps3D.Count == 0) return;
        float v = Settings.I.VolumeMaster * volume;
        if (v <= 0.001f) return;
        var p = I._steps3D[I._nextStep3D++ % I._steps3D.Count];
        p.GlobalPosition = pos;
        p.VolumeDb = Mathf.LinearToDb(v);
        p.PitchScale = 1f + I._rng.RandfRange(-pitchVariation, pitchVariation);
        p.Play();
    }

    // ---------- Synthèse ----------

    static AudioStreamWav ToWav(float[] s)
    {
        var bytes = new byte[s.Length * 2];
        for (int i = 0; i < s.Length; i++)
        {
            short v = (short)(Mathf.Clamp(s[i], -1f, 1f) * 32767f);
            bytes[2 * i] = (byte)(v & 0xff);
            bytes[2 * i + 1] = (byte)((v >> 8) & 0xff);
        }
        return new AudioStreamWav
        {
            Format = AudioStreamWav.FormatEnum.Format16Bits,
            MixRate = Rate,
            Stereo = false,
            Data = bytes,
        };
    }

    static void FadeOut(float[] o, float seconds = 0.005f)
    {
        int n = Math.Min(o.Length, (int)(seconds * Rate));
        for (int i = 0; i < n; i++)
            o[o.Length - 1 - i] *= (float)i / n;
    }

    static float[] Shot(ShotSound p, int seed)
    {
        int n = (int)(p.Length * Rate);
        var o = new float[n];
        var rng = new Random(seed);
        float crackLp = 0, tailLp = 0, tailLp2 = 0, phase = 0;

        for (int i = 0; i < n; i++)
        {
            float t = (float)i / Rate;
            float noise = (float)(rng.NextDouble() * 2 - 1);

            crackLp += p.CrackCutoff * (noise - crackLp);
            tailLp += 0.05f * (noise - tailLp);
            tailLp2 += 0.05f * (tailLp - tailLp2);

            float f = p.ThumpFreq * (1f + 2.5f * Mathf.Exp(-t / 0.008f));
            phase += Mathf.Tau * f / Rate;

            float crack = crackLp * Mathf.Exp(-t / p.CrackDecay) * p.CrackAmp;
            float thump = Mathf.Sin(phase) * Mathf.Exp(-t / p.ThumpDecay) * p.ThumpAmp;
            float tail = tailLp2 * 6f * Mathf.Exp(-t / p.TailDecay) * p.TailAmp;
            float attack = Mathf.Min(1f, t / 0.0006f);

            o[i] = (float)Math.Tanh((crack + thump + tail) * attack * p.Gain) * 0.9f;
        }
        FadeOut(o);
        return o;
    }

    static float[] Tone(float[] freqs, float length, float decay, float amp)
    {
        int n = (int)(length * Rate);
        var o = new float[n];
        for (int i = 0; i < n; i++)
        {
            float t = (float)i / Rate;
            float s = 0;
            foreach (float f in freqs) s += Mathf.Sin(Mathf.Tau * f * t);
            o[i] = s / freqs.Length * Mathf.Exp(-t / decay) * amp * Mathf.Min(1f, t / 0.001f);
        }
        FadeOut(o);
        return o;
    }

    static float[] Kill()
    {
        int n = (int)(0.22f * Rate);
        var o = new float[n];
        for (int i = 0; i < n; i++)
        {
            float t = (float)i / Rate;
            bool second = t >= 0.06f;
            float lt = second ? t - 0.06f : t;
            float f = second ? 1760f : 1320f;
            float env = Mathf.Exp(-lt / (second ? 0.06f : 0.03f)) * Mathf.Min(1f, lt / 0.001f);
            o[i] = (Mathf.Sin(Mathf.Tau * f * t) + 0.3f * Mathf.Sin(Mathf.Tau * f * 2f * t)) * env * 0.4f;
        }
        FadeOut(o);
        return o;
    }

    static float[] Thud(float length, float decay, float freq, float cutoff, float amp, int seed)
    {
        int n = (int)(length * Rate);
        var o = new float[n];
        var rng = new Random(seed);
        float lp = 0;
        for (int i = 0; i < n; i++)
        {
            float t = (float)i / Rate;
            float noise = (float)(rng.NextDouble() * 2 - 1);
            lp += cutoff * (noise - lp);
            float env = Mathf.Exp(-t / decay) * Mathf.Min(1f, t / 0.002f);
            o[i] = (lp * 4f + Mathf.Sin(Mathf.Tau * freq * t) * 0.6f) * env * amp;
        }
        FadeOut(o);
        return o;
    }

    static float[] Clicks(float[] times, float length, float amp, int seed)
    {
        int n = (int)(length * Rate);
        var o = new float[n];
        var rng = new Random(seed);
        float lp = 0;
        for (int i = 0; i < n; i++)
        {
            float t = (float)i / Rate;
            float noise = (float)(rng.NextDouble() * 2 - 1);
            lp += 0.5f * (noise - lp);
            float s = 0;
            foreach (float c in times)
            {
                if (t < c) continue;
                float lt = t - c;
                s += lp * Mathf.Exp(-lt / 0.004f) + Mathf.Sin(Mathf.Tau * 1900f * lt) * Mathf.Exp(-lt / 0.01f) * 0.4f;
            }
            o[i] = s * amp;
        }
        FadeOut(o);
        return o;
    }
}
