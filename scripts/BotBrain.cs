using Godot;
using System.Collections.Generic;

namespace AimTrainer;

/// <summary>
/// Intelligence des bots du mode Combat :
/// - grille de navigation de la map et recherche de chemin (A*) pour se déplacer en contournant murs et caisses ;
/// - ouïe : tes pas quand tu cours, tes tirs ;
/// - mémoire : ils pré-visent l'endroit où ils t'ont vu ou entendu en dernier ;
/// - équipe : celui qui te voit prévient les autres, certains viennent te prendre de côté (crossfire),
///   d'autres changent d'angle après un duel ou font des fake peeks.
/// </summary>
public partial class ClearMode
{
    const float NavCell = 0.5f;
    const float MemoryTime = 8f;          // durée pendant laquelle ils se souviennent de ta position
    const float CalloutRange = 30f;
    const double FlankCooldown = 6.0;

    bool[] _walk;                         // cases où un bot peut se tenir
    int[] _zone;                          // numéro de zone reliée (deux cases de zones différentes : pas de chemin)
    int _nx, _nz;
    float _x0, _z0;
    double _nextHear, _nextFlankCall;

    // ---------------------------------------------------------------- Grille de navigation

    void BuildNav()
    {
        float minX = float.MaxValue, minZ = float.MaxValue, maxX = float.MinValue, maxZ = float.MinValue;
        foreach (var (mn, mx) in Blocks)
        {
            minX = Mathf.Min(minX, mn.X); minZ = Mathf.Min(minZ, mn.Z);
            maxX = Mathf.Max(maxX, mx.X); maxZ = Mathf.Max(maxZ, mx.Z);
        }
        _x0 = minX; _z0 = minZ;
        _nx = Mathf.CeilToInt((maxX - minX) / NavCell);
        _nz = Mathf.CeilToInt((maxZ - minZ) / NavCell);
        _walk = new bool[_nx * _nz];
        for (int i = 0; i < _nx; i++)
            for (int j = 0; j < _nz; j++)
                _walk[i * _nz + j] = Free(CellPos(i, j));

        // Zones reliées (remplissage) : on sait tout de suite si un endroit est atteignable.
        _zone = new int[_nx * _nz];
        int zones = 0;
        var stack = new Stack<int>();
        for (int c = 0; c < _walk.Length; c++)
        {
            if (!_walk[c] || _zone[c] != 0) continue;
            _zone[c] = ++zones;
            stack.Push(c);
            while (stack.Count > 0)
            {
                int cur = stack.Pop(), ci = cur / _nz, cj = cur % _nz;
                for (int di = -1; di <= 1; di++)
                    for (int dj = -1; dj <= 1; dj++)
                    {
                        if (Mathf.Abs(di) + Mathf.Abs(dj) != 1) continue;
                        int ni = ci + di, nj = cj + dj;
                        if (!Walkable(ni, nj) || _zone[ni * _nz + nj] != 0) continue;
                        _zone[ni * _nz + nj] = zones;
                        stack.Push(ni * _nz + nj);
                    }
            }
        }

        // Échauffement pendant le chargement : le premier appel compile le code,
        // sinon la première décision des bots ferait une petite saccade en jeu.
        if (Spots.Length > 0)
        {
            FindPath(PlayerSpawn, Spots[Spots.Length - 1].Pos);
            FindAngle(Spots[0].Pos, Spots[0].Pos, 14f, 5f, 12f, PlayerSpawn, out _);
        }
    }

    Vector3 CellPos(int i, int j) => new(_x0 + (i + 0.5f) * NavCell, 0, _z0 + (j + 0.5f) * NavCell);

    bool CellOf(Vector3 p, out int i, out int j)
    {
        i = Mathf.FloorToInt((p.X - _x0) / NavCell);
        j = Mathf.FloorToInt((p.Z - _z0) / NavCell);
        return i >= 0 && j >= 0 && i < _nx && j < _nz;
    }

    bool Walkable(int i, int j) => i >= 0 && j >= 0 && i < _nx && j < _nz && _walk[i * _nz + j];

    /// <summary>Case libre la plus proche (le joueur peut être collé à une caisse).</summary>
    bool NearestWalkable(Vector3 p, out int ci, out int cj)
    {
        CellOf(p, out ci, out cj);
        for (int r = 0; r <= 4; r++)
            for (int di = -r; di <= r; di++)
                for (int dj = -r; dj <= r; dj++)
                    if (Walkable(ci + di, cj + dj)) { ci += di; cj += dj; return true; }
        return false;
    }

    /// <summary>Le segment au sol est-il praticable d'un bout à l'autre ? (lu sur la grille, très rapide)</summary>
    bool SegmentFree(Vector3 a, Vector3 b)
    {
        float len = a.DistanceTo(b);
        int n = Mathf.Max(1, Mathf.CeilToInt(len / (NavCell * 0.5f)));
        for (int k = 1; k <= n; k++)
        {
            Vector3 p = a.Lerp(b, (float)k / n);
            if (!CellOf(p, out int i, out int j) || !_walk[i * _nz + j]) return false;
        }
        return true;
    }

    // Tableaux réutilisés par A* (pas d'allocation à chaque recherche).
    float[] _gCost;
    int[] _came, _stamp;
    int _search;
    readonly PriorityQueue<int, float> _open = new();

    /// <summary>Chemin A* sur la grille, puis lissé (on garde seulement les virages utiles).</summary>
    List<Vector3> FindPath(Vector3 from, Vector3 to)
    {
        if (_walk == null || !NearestWalkable(from, out int si, out int sj) || !NearestWalkable(to, out int ti, out int tj))
            return null;
        int size = _nx * _nz;
        if (_gCost == null || _gCost.Length != size)
        {
            _gCost = new float[size]; _came = new int[size]; _stamp = new int[size]; _search = 0;
        }
        int stamp = ++_search;
        int start = si * _nz + sj, goal = ti * _nz + tj;
        if (_zone[start] != _zone[goal]) return null;   // pas relié : inutile de chercher
        _open.Clear();
        _stamp[start] = stamp; _gCost[start] = 0; _came[start] = -1;
        _open.Enqueue(start, 0);
        bool found = start == goal;
        int guard = 0;
        while (!found && _open.Count > 0 && guard++ < 20000)
        {
            int cur = _open.Dequeue();
            if (cur == goal) { found = true; break; }
            int ci = cur / _nz, cj = cur % _nz;
            float g = _gCost[cur];
            for (int di = -1; di <= 1; di++)
                for (int dj = -1; dj <= 1; dj++)
                {
                    if (di == 0 && dj == 0) continue;
                    int ni = ci + di, nj = cj + dj;
                    if (!Walkable(ni, nj)) continue;
                    // Pas de diagonale qui coupe un coin de mur.
                    if (di != 0 && dj != 0 && (!Walkable(ci + di, cj) || !Walkable(ci, cj + dj))) continue;
                    int nb = ni * _nz + nj;
                    float c = g + (di != 0 && dj != 0 ? 1.414f : 1f);
                    if (_stamp[nb] == stamp && _gCost[nb] <= c) continue;
                    _stamp[nb] = stamp; _gCost[nb] = c; _came[nb] = cur;
                    int ai = Mathf.Abs(ni - ti), aj = Mathf.Abs(nj - tj);
                    float h = Mathf.Max(ai, aj) + 0.414f * Mathf.Min(ai, aj);   // distance en 8 directions
                    _open.Enqueue(nb, c + h);
                }
        }
        if (!found) return null;

        var cells = new List<Vector3>();
        for (int c = goal; c != start && c >= 0; c = _came[c]) cells.Add(CellPos(c / _nz, c % _nz));
        cells.Reverse();

        // Lissage : depuis chaque point, on va le plus loin possible en ligne droite.
        var path = new List<Vector3>();
        Vector3 anchor = from;
        int idx = 0;
        while (idx < cells.Count)
        {
            int far = idx;
            while (far + 1 < cells.Count && SegmentFree(anchor, cells[far + 1])) far++;
            path.Add(cells[far]);
            anchor = cells[far];
            idx = far + 1;
        }
        return path;
    }

    /// <summary>Suit le chemin du bot. Renvoie true une fois arrivé.</summary>
    bool FollowPath(Bot b, float speed, float dt)
    {
        if (b.Path == null || b.PathIdx >= b.Path.Count) return true;
        Vector3 target = b.Path[b.PathIdx];
        Vector3 d = new(target.X - b.Pos.X, 0, target.Z - b.Pos.Z);
        float len = d.Length();
        float step = speed * dt;
        if (len <= step + 0.05f)
        {
            if (Free(target)) b.Pos = new Vector3(target.X, b.Pos.Y, target.Z);
            b.PathIdx++;
            return b.PathIdx >= b.Path.Count;
        }
        b.MoveDir = d / len;
        if (!TryMove(b, b.MoveDir * step)) b.PathIdx++;   // coincé : on passe au point suivant
        return false;
    }

    void GoTo(Bot b, BotMove move, Vector3 target)
    {
        b.Path = FindPath(b.Pos, target);
        b.PathIdx = 0;
        if (b.Path == null) return;
        b.Move = move;
        b.Stopped = b.WantCrouch = false;
        b.PeekPhase = 0;
    }

    /// <summary>
    /// Cherche une place qui voit "aim" à une distance donnée, pas trop loin du bot,
    /// et si besoin sous un autre angle que "avoidFrom" (pour croiser les tirs).
    /// </summary>
    bool FindAngle(Vector3 aim, Vector3 near, float nearMax, float minD, float maxD, Vector3? avoidFrom, out Vector3 spot)
    {
        spot = default;
        if (_walk == null) return false;
        Vector3 aimEye = aim + Vector3.Up * 1.4f;
        Vector3 avoidDir = avoidFrom.HasValue ? (avoidFrom.Value - aim) with { Y = 0 } : Vector3.Zero;
        if (avoidDir != Vector3.Zero) avoidDir = avoidDir.Normalized();
        if (!NearestWalkable(near, out int ni0, out int nj0)) return false;
        int nearZone = _zone[ni0 * _nz + nj0];
        float best = float.MaxValue;
        for (int k = 0; k < 40; k++)
        {
            float a = _rng.Randf() * Mathf.Tau, r = _rng.RandfRange(minD, maxD);
            Vector3 p = aim + new Vector3(Mathf.Cos(a) * r, 0, Mathf.Sin(a) * r);
            if (!CellOf(p, out int i, out int j) || !Walkable(i, j) || _zone[i * _nz + j] != nearZone) continue;
            p = CellPos(i, j);
            float dNear = p.DistanceTo(near);
            if (dNear > nearMax || dNear >= best) continue;
            if (avoidDir != Vector3.Zero && ((p - aim) with { Y = 0 }).Normalized().Dot(avoidDir) > 0.64f) continue; // < 50°
            Vector3 e = p + Vector3.Up * HeadY;
            Vector3 to = aimEye - e;
            if (World.RaycastWorld(e, to.Normalized(), out _) < to.Length() - 0.3f) continue;  // il ne verrait rien
            best = dNear;
            spot = p;
        }
        return best < float.MaxValue;
    }

    // ---------------------------------------------------------------- Ouïe, mémoire, équipe

    /// <summary>Le bot apprend où tu es (vu, entendu ou prévenu par un coéquipier).</summary>
    void Learn(Bot b, Vector3 pos, double t, float error)
    {
        if (error > 0) pos += new Vector3(_rng.RandfRange(-error, error), 0, _rng.RandfRange(-error, error));
        b.LastKnown = new Vector3(pos.X, 0, pos.Z);
        b.LastKnownT = t;
        b.Aware = true;
    }

    bool HasIntel(Bot b, double t) => t - b.LastKnownT < MemoryTime;

    /// <summary>Tes pas quand tu cours (marcher ou s'accroupir reste silencieux).</summary>
    void HearSteps(double t)
    {
        if (t < _nextHear) return;
        _nextHear = t + 0.25;
        var s = Settings.I;
        bool loud = Player.Grounded && !Player.Walking && !Player.Crouching && Player.HorizontalSpeed > s.WalkSpeed + 0.3f;
        if (!loud) return;
        Vector3 me = Player.GlobalPosition;
        foreach (var b in Bots)
            if (b.Pos.DistanceTo(me) < s.BotHearSteps && !b.Los)
                Learn(b, me, t, 1.5f);
    }

    /// <summary>Appelé à chaque tir du joueur : les bots assez proches l'entendent.</summary>
    public void OnPlayerShot()
    {
        if (!Active || Result != ClearResult.InProgress) return;
        double t = GameClock.T;
        Vector3 me = Player.GlobalPosition;
        float range = Settings.I.BotHearShots;
        foreach (var b in Bots)
            if (b.Pos.DistanceTo(me) < range)
                Learn(b, me, t, 1f);
    }

    /// <summary>Un bot te voit : il prévient les autres, et certains partent te prendre de côté.</summary>
    void Callout(Bot spotter, Vector3 me, double t)
    {
        var s = Settings.I;
        if (!s.BotCallouts || t < spotter.NextCallout) return;
        spotter.NextCallout = t + 1.0;
        foreach (var b in Bots)
            if (b != spotter && !b.Los && b.Pos.DistanceTo(spotter.Pos) < CalloutRange)
                Learn(b, me, t, 1f);

        if (!s.BotsMove || s.BotFlankers <= 0 || t < _nextFlankCall) return;

        // Les plus proches qui ne sont pas déjà en duel viennent croiser les tirs.
        var candidates = new List<Bot>();
        foreach (var b in Bots)
            if (b != spotter && b.Move == BotMove.Hold && !b.Los && b.Pos.DistanceTo(me) < 25f)
                candidates.Add(b);
        candidates.Sort((x, y) => x.Pos.DistanceSquaredTo(me).CompareTo(y.Pos.DistanceSquaredTo(me)));
        int sent = 0, tries = 0;
        foreach (var b in candidates)
        {
            if (sent >= s.BotFlankers || tries++ >= s.BotFlankers + 2) break;   // limite le coût
            if (FindAngle(me, b.Pos, 14f, 5f, 12f, spotter.Pos, out Vector3 spot))
            {
                GoTo(b, BotMove.Flank, spot);
                if (b.Move == BotMove.Flank) sent++;
            }
        }
        if (sent > 0) _nextFlankCall = t + FlankCooldown;
    }

    /// <summary>Après un duel perdu de vue : il change d'angle ou reste là.</summary>
    void AfterDuel(Bot b)
    {
        b.Stopped = b.WantCrouch = false;
        if (_rng.Randf() < Settings.I.BotRepositionChance
            && FindAngle(b.LastKnown, b.Pos, 8f, 4f, 11f, b.Pos, out Vector3 spot))
        {
            GoTo(b, BotMove.Reposition, spot);
            if (b.Move == BotMove.Reposition) return;
        }
        b.Move = BotMove.Hold;
        SetHome(b);
    }

    /// <summary>Arrivé à sa nouvelle place : il tient l'angle vers ta dernière position.</summary>
    void Arrive(Bot b)
    {
        b.Move = BotMove.Hold;
        b.Path = null;
        Vector3 d = (b.LastKnown - b.Pos) with { Y = 0 };
        if (d.LengthSquared() > 0.01f)
        {
            float yaw = Mathf.Atan2(-d.X, -d.Z);
            b.Side = new Vector3(Mathf.Cos(yaw), 0, -Mathf.Sin(yaw));
        }
        SetHome(b);
    }

    /// <summary>Décisions des bots qui ne sont pas en duel : aller voir un bruit, fake peek.</summary>
    void Think(Bot b, bool sees, double t)
    {
        var s = Settings.I;
        if (t < b.NextThink) return;
        b.NextThink = t + _rng.RandfRange(1.6f, 2.4f);
        if (sees || b.Move != BotMove.Hold || !HasIntel(b, t)) return;

        // Aller voir un bruit (en marchant : il ne fait pas de bruit non plus).
        if (t - b.LastKnownT > 2.5 && _rng.Randf() < s.BotInvestigateChance)
        {
            Vector3 dir = (b.LastKnown - b.Pos) with { Y = 0 };
            float d = dir.Length();
            if (d > 5f)
            {
                GoTo(b, BotMove.Investigate, b.Pos + dir / d * (d - 4f));
                if (b.Move == BotMove.Investigate) return;
            }
        }

        // Fake peek : il sort l'épaule une fraction de seconde puis se remet à l'abri.
        if (b.PeekPhase == 0 && _rng.Randf() < s.BotPeekChance)
        {
            Vector3 aimEye = b.LastKnown + Vector3.Up * 1.4f;
            foreach (float sign in _rng.Randf() < 0.5f ? new[] { 1f, -1f } : new[] { -1f, 1f })
            {
                Vector3 p = b.Pos + b.Side * sign * 0.8f;
                if (!Free(p)) continue;
                Vector3 e = p + Vector3.Up * HeadY, to = aimEye - e;
                if (World.RaycastWorld(e, to.Normalized(), out _) < to.Length() - 0.3f) continue;
                b.PeekPhase = 1;
                b.PeekFrom = b.Pos;
                b.PeekDir = b.Side * sign;
                b.PeekUntil = t + 0.14;
                break;
            }
        }
    }

    /// <summary>Fake peek en cours : sortie rapide puis retour à l'abri.</summary>
    bool UpdatePeek(Bot b, double t, float dt)
    {
        if (b.PeekPhase == 0) return false;
        float speed = Settings.I.RunSpeed;
        if (b.PeekPhase == 1)
        {
            TryMove(b, b.PeekDir * speed * dt);
            if (t >= b.PeekUntil) b.PeekPhase = 2;
        }
        else
        {
            Vector3 back = (b.PeekFrom - b.Pos) with { Y = 0 };
            float len = back.Length();
            if (len <= speed * dt + 0.02f) { b.Pos = b.PeekFrom; b.PeekPhase = 0; }
            else TryMove(b, back / len * speed * dt);
        }
        return true;
    }

    /// <summary>Tourne le bot vers un angle, à sa vitesse de rotation.</summary>
    static float TurnToward(float yaw, float target, float maxDeg)
    {
        float diff = Mathf.Wrap(target - yaw, -Mathf.Pi, Mathf.Pi);
        float max = Mathf.DegToRad(maxDeg);
        return yaw + Mathf.Clamp(diff, -max, max);
    }
}
