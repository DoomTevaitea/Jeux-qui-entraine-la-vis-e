using Godot;
using System.Collections.Generic;

namespace AimTrainer;

/// <summary>
/// Garde chaque tir de la partie par rapport à la boule visée, pour la carte des tirs de l'écran de fin.
/// Off : impact par rapport au centre de la boule (1 = un rayon, y vers le haut).
/// From : sens du flick (d'où venait le viseur vers la boule), vide si le viseur n'a presque pas bougé.
/// </summary>
public static class ShotLog
{
    public readonly record struct Shot(Vector2 Off, Vector2 From, bool Hit)
    {
        public bool HasFlick => From != Vector2.Zero;
        /// <summary>Position de l'impact le long du flick : &gt; 0 = trop loin, &lt; 0 = trop près.</summary>
        public float Along => Off.Dot(From);
    }

    public static readonly List<Shot> Shots = new();

    // Direction du viseur sur la dernière seconde, pour retrouver d'où partait le flick.
    static readonly List<(double T, Vector3 Dir)> _aim = new();
    const double AimMemory = 1.0;
    const double MaxFlickTime = 0.4;

    public static void Reset()
    {
        Shots.Clear();
        _aim.Clear();
    }

    public static void RecordAim(double t, Vector3 dir)
    {
        _aim.Add((t, dir));
        int old = 0;
        while (old < _aim.Count && _aim[old].T < t - AimMemory) old++;
        if (old > 0) _aim.RemoveRange(0, old);
    }

    static Vector3 AimAt(double t, Vector3 fallback)
    {
        foreach (var a in _aim)
            if (a.T >= t) return a.Dir;
        return fallback;
    }

    /// <summary>Enregistre un tir dirigé vers la boule de centre c et de rayon r.</summary>
    public static void Add(Vector3 origin, Vector3 dir, Vector3 c, float r, bool hit, double t, double lastShotT)
    {
        Vector3 n = (c - origin).Normalized();
        Vector3 right = n.Cross(Vector3.Up).Normalized();
        Vector3 up = right.Cross(n);

        // Point visé dans le plan de la boule, en rayons.
        Vector2 Project(Vector3 d)
        {
            float dn = d.Dot(n);
            if (dn < 0.05f) dn = 0.05f;
            Vector3 p = origin + d * ((c - origin).Dot(n) / dn) - c;
            return new Vector2(p.Dot(right), p.Dot(up)) / r;
        }

        Vector2 off = Project(dir);
        // Départ du flick : au tir précédent, ou 0,4 s plus tôt au plus.
        Vector2 start = Project(AimAt(System.Math.Max(lastShotT, t - MaxFlickTime), dir));
        Vector2 move = off - start;
        // En dessous d'un rayon de mouvement, ce n'est pas un flick.
        Vector2 from = move.Length() > 1f ? move.Normalized() : Vector2.Zero;
        Shots.Add(new Shot(off, from, hit));
    }

    /// <summary>Pourcentage trop loin / trop près parmi les tirs avec un flick (ratés seulement ou tous).</summary>
    public static (float Far, float Near, int Count) Tendency(bool missesOnly)
    {
        int far = 0, count = 0;
        foreach (var s in Shots)
        {
            if (!s.HasFlick || (missesOnly && s.Hit)) continue;
            count++;
            if (s.Along > 0) far++;
        }
        if (count == 0) return (0, 0, 0);
        float f = 100f * far / count;
        return (f, 100f - f, count);
    }
}
