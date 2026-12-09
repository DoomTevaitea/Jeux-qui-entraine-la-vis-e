namespace AimTrainer;

/// <summary>Horloge du jeu (s'arrête quand le menu est ouvert).</summary>
public static class GameClock
{
    public static double T;
}

public enum RunState { Free, Countdown, Running, Finished }

/// <summary>
/// Déroulé d'une partie chronométrée : compte à rebours → partie → écran de fin avec score.
/// Si la durée est à 0, on reste en mode libre (pas de chrono).
/// </summary>
public static class Session
{
    public const double CountdownTime = 3.0;
    const string RecordsPath = "user://records.cfg";

    public static RunState State = RunState.Free;
    public static double CountdownEnd;
    public static int Score;
    public static int Best;
    public static bool NewRecord;

    /// <summary>Peut-on tirer et faire apparaître des boules ?</summary>
    public static bool CanPlay => State == RunState.Free || State == RunState.Running;

    public static double CountdownLeft => System.Math.Max(0, CountdownEnd - GameClock.T);

    /// <summary>Score = boules détruites × 100, pondéré par la précision (moitié fixe, moitié précision).</summary>
    public static int ComputeScore() =>
        (int)System.Math.Round(Stats.Kills * 100 * (0.5 + 0.5 * Stats.Accuracy / 100.0));

    public static int GetBest(string key)
    {
        var cfg = new Godot.ConfigFile();
        if (cfg.Load(RecordsPath) != Godot.Error.Ok) return 0;
        return cfg.GetValue("records", key, 0).AsInt32();
    }

    /// <summary>Calcule le score final et enregistre le record si battu.</summary>
    public static void Finish(int bonus = 0)
    {
        State = RunState.Finished;
        Score = ComputeScore() + bonus;
        string key = Scenarios.RecordKey();
        int previous = GetBest(key);
        NewRecord = Score > previous && Score > 0;
        Best = System.Math.Max(previous, Score);
        if (Scenarios.Current == null || !Scenarios.Current.Untimed)
            History.Add(key, Score, Stats.Accuracy, Stats.Kills);
        if (NewRecord)
        {
            var cfg = new Godot.ConfigFile();
            cfg.Load(RecordsPath);
            cfg.SetValue("records", key, Score);
            cfg.Save(RecordsPath);
        }
    }
}

public static class Stats
{
    public static int Shots, Hits, Kills, Expired;
    public static double TotalKillTime;
    public static double LastKillT;
    public static double ActiveTime;
    public static bool Started, Ended;

    public static float LastShotSpeed;
    public static bool LastShotAccurate;
    public static bool HasLastShot;
    public static double LastHitT = -10;
    public static bool LastHitKill;

    // Série de kills sans rater : 0 à 4 (son 1 à 5). Revient à 0 au premier tir raté.
    public const int MaxStreak = 5;
    public static int Streak;

    /// <summary>Renvoie le niveau de son à jouer (1 à 5) puis avance la série.</summary>
    public static int NextStreakSound()
    {
        int level = Streak + 1;
        if (Streak < MaxStreak - 1) Streak++;
        return level;
    }

    public static float Accuracy => Shots == 0 ? 0 : 100f * Hits / Shots;
    public static float KillsPerMinute => ActiveTime < 1 ? 0 : (float)(Kills / (ActiveTime / 60.0));
    public static float AvgKillMs => Kills == 0 ? 0 : (float)(TotalKillTime / Kills * 1000.0);

    /// <summary>Appelé au premier tir : démarre le chrono de la session.</summary>
    public static void Begin()
    {
        if (Started) return;
        Started = true;
        LastKillT = GameClock.T;
    }

    public static void Reset()
    {
        Shots = Hits = Kills = Expired = 0;
        TotalKillTime = 0;
        ActiveTime = 0;
        Started = Ended = false;
        HasLastShot = false;
        LastHitT = -10;
        Streak = 0;
        ShotLog.Reset();
    }
}
