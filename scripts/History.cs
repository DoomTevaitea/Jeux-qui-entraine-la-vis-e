using Godot;
using System.Collections.Generic;

namespace AimTrainer;

/// <summary>
/// Historique des parties : chaque partie terminée est gardée par mode (même clé que les records),
/// pour la liste des anciens scores et la courbe de progression du menu.
/// </summary>
public static class History
{
    public static string FilePath = "user://history.cfg";
    const int MaxPerMode = 300;

    public readonly record struct Entry(long Time, int Score, float Accuracy, int Kills)
    {
        public string Date => System.DateTimeOffset.FromUnixTimeSeconds(Time).LocalDateTime.ToString("dd/MM HH:mm");
    }

    public static List<Entry> Get(string key)
    {
        var list = new List<Entry>();
        var cfg = new ConfigFile();
        if (cfg.Load(FilePath) != Error.Ok) return list;
        foreach (string line in cfg.GetValue("history", key, new string[0]).AsStringArray())
        {
            var p = line.Split(';');
            if (p.Length < 4) continue;
            list.Add(new Entry(long.Parse(p[0]), int.Parse(p[1]),
                float.Parse(p[2], System.Globalization.CultureInfo.InvariantCulture), int.Parse(p[3])));
        }
        return list;
    }

    public static void Add(string key, int score, float accuracy, int kills)
    {
        var cfg = new ConfigFile();
        cfg.Load(FilePath);
        var lines = new List<string>(cfg.GetValue("history", key, new string[0]).AsStringArray());
        long now = System.DateTimeOffset.Now.ToUnixTimeSeconds();
        lines.Add(string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{now};{score};{accuracy:0.0};{kills}"));
        if (lines.Count > MaxPerMode) lines.RemoveRange(0, lines.Count - MaxPerMode);
        cfg.SetValue("history", key, lines.ToArray());
        cfg.Save(FilePath);
    }
}
