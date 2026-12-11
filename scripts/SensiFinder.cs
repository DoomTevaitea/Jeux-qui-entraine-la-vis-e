using Godot;
using System.Collections.Generic;
using System.Linq;

namespace AimTrainer;

/// <summary>
/// "Trouver ma sensi" : des manches à l'aveugle avec ta sensi multipliée. Chaque manche = 20 s de flicks
/// à toutes distances + 10 s de tracking au fusil laser (temps sur cible). La sensi testée n'est jamais affichée.
/// Recherche adaptative : gros écarts au début (÷1,35, ×1, ×1,35), puis
/// - si la meilleure est au bord (la plus basse ou la plus haute testée), on va plus loin dans ce sens ;
/// - sinon on resserre autour d'elle (écart divisé par deux à chaque fois) jusqu'à environ ±2 %.
/// À la fin, une courbe passe par toutes les notes pour lisser le hasard d'une manche,
/// et la tendance "trop loin / trop près" des flicks corrige un peu le résultat.
/// </summary>
public static class SensiFinder
{
    public const float FlickTime = 20f, TrackTime = 10f;
    const string FilePath = "user://sensi.cfg";
    const int MaxSaved = 20;

    public class Test
    {
        public float Mult;
        public float FlickScore;   // boules / min × (0,5 + 0,5 × précision)
        public float FlickAcc, TrackAcc;
        public int FlickKills;
        public float FlickMs;      // temps moyen pour atteindre et détruire une boule (acquisition)
        public float Far = -1;     // % des flicks qui vont trop loin (-1 = pas assez de flicks)
        public float Total;        // note finale sur 100 (relative aux autres sensis testées)
    }

    public record Saved(long Time, float Sens, int EDpi);

    public static bool Active { get; private set; }
    public static bool Tracking { get; private set; }
    /// <summary>Multiplicateur appliqué à la sensi pendant la manche (1 hors du mode).</summary>
    public static float Mult { get; private set; } = 1f;
    public static float BaseSens { get; private set; }
    public static readonly List<Test> Tests = new();
    public static float Recommended { get; private set; }   // multiplicateur conseillé
    public static float Correction { get; private set; }    // correction trop loin / trop près (1 = aucune)
    public static float Smoothed { get; private set; }      // sommet de la courbe des notes
    const float StartFactor = 1.35f;      // premier écart : ÷1,35 et ×1,35 (environ -26 % / +35 %)
    const float StopFactor = 1.03f;       // on s'arrête quand l'écart passe sous ±3 %
    const int MaxTests = 13;
    const float MinMult = 0.4f, MaxMult = 2.5f;
    /// <summary>Nombre de tests prévu (il peut augmenter si la bonne sensi est loin de la tienne).</summary>
    public static int PlannedTests { get; private set; }

    static readonly Queue<float> _queue = new();
    static Test _current;
    static float _factor;
    static readonly RandomNumberGenerator _rng = new();

    public static int TestNumber => Tests.Count + (_current != null ? 1 : 0);
    public static float Duration => Tracking ? TrackTime : FlickTime;
    public static string StepLabel => $"TROUVER MA SENSI • Test {TestNumber} / {PlannedTests} • {(Tracking ? "Tracking" : "Flick")}";

    public static void Begin(float baseSens)
    {
        _rng.Randomize();
        Active = true;
        BaseSens = baseSens;
        Tests.Clear();
        _queue.Clear();
        _factor = StartFactor;
        PlannedTests = 9;   // 3 + 2 + 2 + 2 si la bonne sensi est proche de la tienne
        Enqueue(1f / StartFactor, 1f, StartFactor);
        NextTest();
    }

    public static void Cancel()
    {
        Active = false;
        Tracking = false;
        _current = null;
        Mult = 1f;
    }

    static void Enqueue(params float[] mults)
    {
        var list = mults.ToList();
        for (int i = list.Count - 1; i > 0; i--)
        {
            int j = _rng.RandiRange(0, i);
            (list[i], list[j]) = (list[j], list[i]);
        }
        foreach (float m in list)
        {
            // Inutile de refaire une sensi déjà testée (à 1,5 % près).
            if (Tests.Any(t => Mathf.Abs(t.Mult / m - 1f) < 0.015f) || _queue.Any(q => Mathf.Abs(q / m - 1f) < 0.015f)) continue;
            _queue.Enqueue(m);
        }
    }

    static void NextTest()
    {
        _current = new Test { Mult = _queue.Dequeue() };
        Mult = _current.Mult;
        Tracking = false;
    }

    /// <summary>Règle les cibles de l'étape en cours (flicks ou tracking).</summary>
    public static void ApplyStep(Settings s)
    {
        if (!Tracking)
        {
            // Une boule à la fois, de tout près à loin, sur un grand angle : petits et grands flicks.
            Scenarios.Reset(s, TargetMode.Flick, radius: 0.14f, count: 1, distMin: 8, distMax: 18, angle: 110, hMin: 1.0f, hMax: 2.3f);
        }
        else
        {
            Scenarios.Reset(s, TargetMode.Mobile, radius: 0.22f, count: 1, distMin: 9, distMax: 14, angle: 60, hMin: 1.3f, hMax: 1.9f);
            s.TargetHp = 8;
            s.TargetSpeed = 3.5f;
        }
    }

    /// <summary>Fin d'une étape. Renvoie false quand tout est fini (résultat prêt).</summary>
    public static bool StepDone()
    {
        if (!Tracking)
        {
            _current.FlickKills = Stats.Kills;
            _current.FlickAcc = Stats.Accuracy;
            _current.FlickMs = Stats.AvgKillMs;
            _current.FlickScore = Stats.Kills * 60f / FlickTime * (0.5f + 0.5f * Stats.Accuracy / 100f);
            var (far, _, count) = ShotLog.Tendency(false);
            _current.Far = count >= 6 ? far : -1;
            Tracking = true;
            return true;
        }

        _current.TrackAcc = Stats.Accuracy;   // laser : part du temps de tir passée sur la cible
        Tests.Add(_current);
        _current = null;

        if (_queue.Count == 0 && !PlanNext()) { Finish(); return false; }
        NextTest();
        return true;
    }

    /// <summary>Choisit les prochaines sensis à tester. Renvoie false quand c'est fini.</summary>
    static bool PlanNext()
    {
        while (Tests.Count < MaxTests)
        {
            float best = Best().Mult;
            float lo = Tests.Min(t => t.Mult), hi = Tests.Max(t => t.Mult);
            bool atLow = Mathf.IsEqualApprox(best, lo), atHigh = Mathf.IsEqualApprox(best, hi);

            // La meilleure est au bord : la bonne sensi est peut-être plus loin, on continue dans ce sens.
            if (atHigh && best * _factor <= MaxMult) { Enqueue(best * _factor); PlannedTests++; }
            else if (atLow && best / _factor >= MinMult) { Enqueue(best / _factor); PlannedTests++; }
            else
            {
                // Sinon on resserre autour d'elle.
                _factor = Mathf.Sqrt(_factor);
                if (_factor < StopFactor) return false;
                Enqueue(best / _factor, best * _factor);
            }
            if (_queue.Count > 0) return true;
        }
        return false;
    }

    /// <summary>Note chaque sensi : 70 % flick, 30 % tracking, par rapport à la meilleure testée.</summary>
    static void Rate()
    {
        float maxFlick = Mathf.Max(0.001f, Tests.Max(t => t.FlickScore));
        float maxTrack = Mathf.Max(0.001f, Tests.Max(t => t.TrackAcc));
        foreach (var t in Tests)
            t.Total = 100f * (0.7f * t.FlickScore / maxFlick + 0.3f * t.TrackAcc / maxTrack);
    }

    public static Test Best()
    {
        Rate();
        return Tests.OrderByDescending(t => t.Total).First();
    }

    /// <summary>
    /// Courbe (parabole en échelle log) qui passe au mieux par les notes proches de la meilleure : son sommet donne la sensi
    /// la plus probable, moins sensible à une manche ratée par hasard. Si la courbe n'a pas de sommet
    /// dans la zone testée, on garde la meilleure mesurée.
    /// </summary>
    static float SmoothedBest(Test best)
    {
        // Seulement les tests proches de la meilleure (±20 %) : les très loin déformeraient la courbe.
        var near = Tests.Where(t => Mathf.Abs(Mathf.Log(t.Mult / best.Mult)) <= Mathf.Log(1.2f)).ToList();
        if (near.Count < 4) return best.Mult;
        double s0 = 0, s1 = 0, s2 = 0, s3 = 0, s4 = 0, y0 = 0, y1 = 0, y2 = 0;
        foreach (var t in near)
        {
            double x = System.Math.Log(t.Mult), y = t.Total;
            s0 += 1; s1 += x; s2 += x * x; s3 += x * x * x; s4 += x * x * x * x;
            y0 += y; y1 += x * y; y2 += x * x * y;
        }
        // Équations normales de y = a + b·x + c·x², résolues par Cramer.
        double Det(double a1, double b1, double c1, double a2, double b2, double c2, double a3, double b3, double c3) =>
            a1 * (b2 * c3 - c2 * b3) - b1 * (a2 * c3 - c2 * a3) + c1 * (a2 * b3 - b2 * a3);
        double d = Det(s0, s1, s2, s1, s2, s3, s2, s3, s4);
        if (System.Math.Abs(d) < 1e-12) return best.Mult;
        double b = Det(s0, y0, s2, s1, y1, s3, s2, y2, s4) / d;
        double c = Det(s0, s1, y0, s1, s2, y1, s2, s3, y2) / d;
        if (c >= 0) return best.Mult;                      // pas de sommet
        double peak = System.Math.Exp(-b / (2 * c));
        float lo = near.Min(t => t.Mult), hi = near.Max(t => t.Mult);
        if (peak < lo || peak > hi) return best.Mult;
        // On ne s'éloigne pas de plus d'un demi-pas final de la meilleure mesurée.
        return Mathf.Clamp((float)peak, best.Mult / 1.03f, best.Mult * 1.03f);
    }

    static void Finish()
    {
        var best = Best();
        Smoothed = SmoothedBest(best);
        // Trop loin souvent : sensi un peu trop haute ; trop près : un peu trop basse (5 % au plus).
        Correction = best.Far < 0 ? 1f : 1f - Mathf.Clamp((best.Far - 50f) / 50f, -1f, 1f) * 0.05f;
        Recommended = Smoothed * Correction;
        Active = false;
        Tracking = false;
        Mult = 1f;
        Save(RecommendedSens);
    }

    public static float RecommendedSens => Mathf.Snapped(BaseSens * Recommended, 0.001f);

    // ---------------------------------------------------------------- Résultats gardés

    static void Save(float sens)
    {
        var cfg = new ConfigFile();
        cfg.Load(FilePath);
        var list = Load();
        list.Add(new Saved(System.DateTimeOffset.Now.ToUnixTimeSeconds(), sens, Mathf.RoundToInt(sens * Settings.I.Dpi)));
        if (list.Count > MaxSaved) list.RemoveRange(0, list.Count - MaxSaved);
        if (cfg.HasSection("results")) cfg.EraseSection("results");
        for (int i = 0; i < list.Count; i++)
            cfg.SetValue("results", i.ToString(), $"{list[i].Time};{list[i].Sens.ToString(System.Globalization.CultureInfo.InvariantCulture)};{list[i].EDpi}");
        cfg.Save(FilePath);
    }

    public static List<Saved> Load()
    {
        var list = new List<Saved>();
        var cfg = new ConfigFile();
        if (cfg.Load(FilePath) != Error.Ok || !cfg.HasSection("results")) return list;
        foreach (string key in cfg.GetSectionKeys("results"))
        {
            var p = cfg.GetValue("results", key).AsString().Split(';');
            if (p.Length == 3 && long.TryParse(p[0], out long t)
                && float.TryParse(p[1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float s)
                && int.TryParse(p[2], out int e))
                list.Add(new Saved(t, s, e));
        }
        return list.OrderBy(x => x.Time).ToList();
    }
}
