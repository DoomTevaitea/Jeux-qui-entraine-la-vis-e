using Godot;
using System.Collections.Generic;

namespace AimTrainer;

/// <summary>
/// Musiques du dossier "musique" : chargement (compte à rebours), menu (en boucle), stats1 / stats2 (fin de partie).
/// Fondu à l'entrée et à la sortie, volume réglable dans le menu.
/// </summary>
public partial class Music : Node
{
    public static Music I { get; private set; }

    readonly Dictionary<string, AudioStream> _tracks = new();
    AudioStreamPlayer _player;
    string _current;
    float _fade = 1f, _fadeTarget = 1f, _fadeSpeed = 2f;

    public override void _Ready()
    {
        I = this;
        _player = new AudioStreamPlayer();
        AddChild(_player);

        Load("chargement", loop: false);
        Load("menu", loop: true);
        Load("stats1", loop: true);
        Load("stats2", loop: true);
    }

    void Load(string name, bool loop)
    {
        string path = System.IO.Path.Combine(ProjectSettings.GlobalizePath("res://musique"), name + ".mp3");
        if (!System.IO.File.Exists(path))
        {
            GD.PushWarning($"Musique introuvable : musique/{name}.mp3");
            return;
        }
        _tracks[name] = new AudioStreamMP3 { Data = System.IO.File.ReadAllBytes(path), Loop = loop };
    }

    /// <summary>Joue une musique (ne relance pas si elle joue déjà).</summary>
    public static void Play(string name, float fadeInSpeed = 3f)
    {
        if (I == null || !I._tracks.TryGetValue(name, out var stream)) return;
        if (I._current == name && I._player.Playing && I._fadeTarget > 0) return;

        I._current = name;
        I._player.Stream = stream;
        I._fade = fadeInSpeed > 0 ? 0f : 1f;
        I._fadeTarget = 1f;
        I._fadeSpeed = Mathf.Max(0.1f, fadeInSpeed);
        I.ApplyVolume();
        I._player.Play();
        I._player.StreamPaused = I._background;
    }

    bool _background;

    /// <summary>Jeu en arrière-plan : la musique se met en pause (et reprend au même endroit).</summary>
    public static void SetBackground(bool on)
    {
        if (I == null) return;
        I._background = on;
        I._player.StreamPaused = on;
    }

    /// <summary>Baisse le son progressivement puis arrête la musique.</summary>
    public static void FadeOut(float speed = 2f)
    {
        if (I == null) return;
        I._fadeTarget = 0f;
        I._fadeSpeed = speed;
    }

    public static bool IsPlaying(string name) => I != null && I._current == name && I._player.Playing && I._fadeTarget > 0;

    void ApplyVolume()
    {
        float v = Settings.I.VolumeMaster * Settings.I.VolumeMusic * _fade;
        _player.VolumeDb = Mathf.LinearToDb(Mathf.Max(v, 0.0001f));
    }

    public override void _Process(double delta)
    {
        _fade = Mathf.MoveToward(_fade, _fadeTarget, (float)delta * _fadeSpeed);
        ApplyVolume();
        if (_fade <= 0f && _fadeTarget <= 0f && _player.Playing)
        {
            _player.Stop();
            _current = null;
        }
    }
}
