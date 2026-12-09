using Godot;
using System.Collections.Generic;

namespace AimTrainer;

/// <summary>
/// Gère les boules : apparition, déplacement (mode Mobile), durée de vie, collision rayon/sphère.
/// Gère aussi le mur de spray.
/// </summary>
public partial class TargetManager : Node3D
{
    public class Target
    {
        public MeshInstance3D Mesh;
        public Vector3 Pos;
        public float VelX;
        public float MinX, MaxX;
        public int Hp;
        public double SpawnT;
        public double NextTurnT;
        public bool Human;   // silhouette de joueur (mode Passage)
        public int Cell = -1; // case de la grille (mode Grille)
    }

    // Silhouette : pieds à Pos, corps en capsule, tête en sphère.
    const float BodyRadius = 0.22f, BodyY0 = 0.25f, BodyY1 = 1.33f;
    const float HeadRadius = 0.13f, HeadY = 1.62f;
    const int BodyShotsToKill = 4;

    /// <summary>Le dernier Raycast a touché la tête d'une silhouette.</summary>
    public bool LastHitHead { get; private set; }

    public Player Player;
    public Main World;

    public bool BoardActive { get; private set; }
    public static readonly Vector3 BoardMin = new(-3f, 0f, -0.1f);
    public static readonly Vector3 BoardMax = new(3f, 5f, 0.1f);

    // Mur du mode "Mur tête" : placé devant le joueur, à la distance réglée.
    public bool WallActive { get; private set; }
    public Vector3 WallMin { get; private set; }
    public Vector3 WallMax { get; private set; }
    const float WallHalfWidth = 20f;
    const float WallHeight = 6f;

    /// <summary>Murs qui arrêtent les balles (mur tête, ou les 2 murs du mode Passage).</summary>
    public readonly List<(Vector3 Min, Vector3 Max)> Walls = new();

    // Mode Situations : 2 murs avec une ouverture, les silhouettes passent derrière.
    const float PassBehind = 2.5f, PassHiddenMax = 3f, PlatformSize = 8f;
    Node3D _sitRoot;
    StandardMaterial3D _sitMat;
    readonly List<(Vector3 Min, Vector3 Max)> _sitWalls = new();
    int _builtSit = -2, _randomSit, _passCount;
    public static readonly Vector3 DefaultSpawn = new(0, 0, 10);
    public SituationDef CurrentSituation { get; private set; }
    CapsuleMesh _bodyMesh;
    SphereMesh _headMesh;
    StandardMaterial3D _humanMat;
    double _nextPassT;
    int _lastFreedCell = -1;   // mode Grille : case qui vient de se libérer

    readonly List<Target> _list = new();
    readonly RandomNumberGenerator _rng = new();
    SphereMesh _mesh;
    StandardMaterial3D _mat, _matHurt;
    MeshInstance3D _board, _marker, _wall, _headLine;
    TargetMode _lastMode;

    public override void _Ready()
    {
        _rng.Randomize();
        _mesh = new SphereMesh { Radius = 1f, Height = 2f, RadialSegments = 32, Rings = 16 };
        _mat = MakeMat(new Color(0.15f, 0.95f, 1f));
        _matHurt = MakeMat(new Color(1f, 0.55f, 0.15f));

        _board = new MeshInstance3D
        {
            Mesh = new BoxMesh { Size = BoardMax - BoardMin },
            Position = (BoardMin + BoardMax) / 2f,
            MaterialOverride = new StandardMaterial3D { AlbedoColor = new Color(0.9f, 0.9f, 0.88f) },
        };
        AddChild(_board);

        _marker = new MeshInstance3D
        {
            Mesh = new SphereMesh { Radius = 0.04f, Height = 0.08f },
            Position = new Vector3(0, 1.6f, BoardMax.Z + 0.01f),
            MaterialOverride = new StandardMaterial3D
            {
                AlbedoColor = new Color(1f, 0.15f, 0.2f),
                ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            },
        };
        AddChild(_marker);

        _wall = new MeshInstance3D
        {
            Mesh = new BoxMesh { Size = new Vector3(WallHalfWidth * 2f, WallHeight, 0.2f) },
            MaterialOverride = new StandardMaterial3D { AlbedoColor = new Color(0.78f, 0.79f, 0.8f), Roughness = 0.9f },
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        };
        AddChild(_wall);

        // Repère discret de la hauteur de tête sur le mur.
        _headLine = new MeshInstance3D
        {
            Mesh = new BoxMesh { Size = new Vector3(WallHalfWidth * 2f, 0.015f, 0.01f) },
            MaterialOverride = new StandardMaterial3D
            {
                AlbedoColor = new Color(0.3f, 0.6f, 0.7f, 0.5f),
                Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
                ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            },
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        };
        AddChild(_headLine);

        _sitMat = new StandardMaterial3D { AlbedoColor = new Color(0.62f, 0.64f, 0.67f), Roughness = 0.9f };
        _sitRoot = new Node3D { Name = "Situation" };
        AddChild(_sitRoot);

        _bodyMesh = new CapsuleMesh { Radius = BodyRadius, Height = (BodyY1 - BodyY0) + BodyRadius * 2f };
        _headMesh = new SphereMesh { Radius = HeadRadius, Height = HeadRadius * 2f };
        _humanMat = MakeMat(new Color(0.95f, 0.35f, 0.3f));

        _lastMode = Settings.I.Mode;
        UpdateBoard();
    }

    static StandardMaterial3D MakeMat(Color c) => new()
    {
        AlbedoColor = c,
        EmissionEnabled = true,
        Emission = c,
        EmissionEnergyMultiplier = 0.35f,
        Roughness = 0.4f,
    };

    void UpdateBoard()
    {
        BoardActive = Settings.I.Mode == TargetMode.MurDeSpray;
        _board.Visible = BoardActive;
        _marker.Visible = BoardActive;

        WallActive = Settings.I.Mode == TargetMode.MurTete;
        _wall.Visible = WallActive;
        _headLine.Visible = WallActive;
        UpdateWallPosition();
    }

    /// <summary>Recalcule les boîtes qui arrêtent les balles.</summary>
    void UpdateWalls()
    {
        Walls.Clear();
        if (WallActive) Walls.Add((WallMin, WallMax));
        Walls.AddRange(_sitWalls);
    }

    // ---------- Mode Situations ----------

    int WantedSituation()
    {
        var s = Settings.I;
        if (s.Mode != TargetMode.Passage) return -2;
        if (s.Situation >= 0) return Mathf.Min(s.Situation, Situations.All.Length - 1);
        return _randomSit;
    }

    /// <summary>Bloc avec collision (le joueur ne passe pas), visible ou non, et qui arrête les balles si demandé.</summary>
    void AddSitBlock(Vector3 min, Vector3 max, bool visible, bool stopsBullets)
    {
        Vector3 size = max - min, center = (min + max) / 2f;
        var body = new StaticBody3D { Position = center };
        body.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = size } });
        if (visible)
            body.AddChild(new MeshInstance3D
            {
                Mesh = new BoxMesh { Size = size },
                MaterialOverride = _sitMat,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            });
        _sitRoot.AddChild(body);
        if (stopsBullets) _sitWalls.Add((min, max));
    }

    /// <summary>Construit la situation : murs, ouverture, plateforme, et place le joueur face à l'ouverture.</summary>
    void BuildSituation(int idx)
    {
        foreach (Node c in _sitRoot.GetChildren())
        {
            _sitRoot.RemoveChild(c);
            c.QueueFree();
        }
        _sitWalls.Clear();
        ClearAll();
        _builtSit = idx;

        if (idx < 0)
        {
            CurrentSituation = null;
            if (Player.SpawnPoint != DefaultSpawn)
            {
                Player.SpawnPoint = DefaultSpawn;
                Player.Respawn();
            }
            UpdateWalls();
            return;
        }

        var sd = Situations.All[idx];
        CurrentSituation = sd;
        float x0 = Main.RoomMin.X, x1 = Main.RoomMax.X, h = sd.WallHeight, g = sd.GapWidth / 2f;
        float z0 = sd.GapZ - 0.15f, z1 = sd.GapZ + 0.15f;

        // Les 2 murs (toute la largeur de la salle, on ne peut pas les contourner).
        AddSitBlock(new Vector3(x0, 0, z0), new Vector3(sd.GapX - g, h, z1), true, true);
        AddSitBlock(new Vector3(sd.GapX + g, 0, z0), new Vector3(x1, h, z1), true, true);
        // Barrière invisible dans l'ouverture : on ne peut pas passer de l'autre côté (les balles passent).
        AddSitBlock(new Vector3(sd.GapX - g, 0, z0), new Vector3(sd.GapX + g, h, z1), false, false);

        // Plateforme, avec des rebords invisibles pour ne pas tomber.
        Vector3 p = sd.PlayerPos;
        if (p.Y > 0.01f)
        {
            float hs = PlatformSize / 2f, rail = 1.2f, t = 0.1f;
            Vector3 pMin = new(p.X - hs, 0, p.Z - hs), pMax = new(p.X + hs, p.Y, p.Z + hs);
            pMax.Z = Mathf.Min(pMax.Z, Main.RoomMax.Z);
            AddSitBlock(pMin, pMax, true, true);
            float top = p.Y, y1 = p.Y + rail;
            AddSitBlock(new Vector3(pMin.X, top, pMin.Z - t), new Vector3(pMax.X, y1, pMin.Z), false, false);
            AddSitBlock(new Vector3(pMin.X, top, pMax.Z), new Vector3(pMax.X, y1, pMax.Z + t), false, false);
            AddSitBlock(new Vector3(pMin.X - t, top, pMin.Z), new Vector3(pMin.X, y1, pMax.Z), false, false);
            AddSitBlock(new Vector3(pMax.X, top, pMin.Z), new Vector3(pMax.X + t, y1, pMax.Z), false, false);
        }

        Player.SpawnPoint = p;
        Player.Respawn();
        // Regard tourné vers l'ouverture, à hauteur de tête des silhouettes.
        Vector3 eye = p + Vector3.Up * 1.6f;
        Vector3 look = new Vector3(sd.GapX, HeadY, sd.GapZ - PassBehind) - eye;
        Player.Yaw = Mathf.RadToDeg(Mathf.Atan2(-look.X, -look.Z));
        Player.Pitch = Mathf.RadToDeg(Mathf.Asin(look.Y / look.Length()));

        _nextPassT = GameClock.T + 0.8;
        UpdateWalls();
    }

    /// <summary>Relance la situation (remet le joueur en place).</summary>
    public void ResetSituation()
    {
        if (Settings.I.Mode == TargetMode.Passage && Settings.I.Situation < 0)
            _randomSit = _rng.RandiRange(0, Situations.All.Length - 1);
        _passCount = 0;
        _builtSit = -3; // force la reconstruction
    }

    void UpdateWallPosition()
    {
        var s = Settings.I;
        float z = Player.SpawnPoint.Z - s.WallDistance;
        float x = Player.SpawnPoint.X;
        WallMin = new Vector3(x - WallHalfWidth, 0, z - 0.1f);
        WallMax = new Vector3(x + WallHalfWidth, WallHeight, z + 0.1f);
        _wall.Position = new Vector3(x, WallHeight / 2f, z);
        _headLine.Position = new Vector3(x, s.HeadHeight, WallMax.Z + 0.006f);
        UpdateWalls();
    }

    public override void _Process(double delta)
    {
        var s = Settings.I;
        double t = GameClock.T;
        float dt = (float)delta;

        if (s.Mode != _lastMode)
        {
            _lastMode = s.Mode;
            ClearAll();
            UpdateBoard();
        }
        int wantSit = WantedSituation();
        if (wantSit != _builtSit)
            BuildSituation(wantSit);

        if (WallActive)
        {
            UpdateWallPosition();
        }

        for (int i = _list.Count - 1; i >= 0; i--)
        {
            var tg = _list[i];
            if (s.TargetLifetime > 0 && t - tg.SpawnT > s.TargetLifetime)
            {
                Remove(i);
                Stats.Expired++;
                Stats.Streak = 0; // boule ratée : la série repart au son 1
                continue;
            }

            if (s.Mode == TargetMode.MurTete)
            {
                // Si la distance ou la hauteur change dans le menu, les boules suivent.
                tg.Pos.Y = s.HeadHeight;
                tg.Pos.Z = WallMax.Z + 0.5f + s.TargetRadius;
            }

            if (tg.Human)
            {
                // Passage : la silhouette court d'un mur à l'autre, puis disparaît (ratée).
                tg.Pos.X += tg.VelX * dt;
                tg.Mesh.Position = tg.Pos;
                // Sortie : un peu après l'autre bord de l'ouverture (on ne voit plus la silhouette).
                if (CurrentSituation == null
                    || (tg.Pos.X - CurrentSituation.GapX) * Mathf.Sign(tg.VelX) > CurrentSituation.GapWidth / 2f + PassHiddenMax)
                {
                    Remove(i);
                    Stats.Expired++;
                    Stats.Streak = 0;
                }
                continue;
            }

            if (s.Mode == TargetMode.Mobile || s.Mode == TargetMode.MurTete)
            {
                if (t >= tg.NextTurnT)
                {
                    tg.VelX = (_rng.Randf() < 0.5f ? -1f : 1f) * s.TargetSpeed;
                    tg.NextTurnT = t + _rng.RandfRange(0.25f, 1.0f);
                }
                tg.Pos.X += tg.VelX * dt;
                if (tg.Pos.X < tg.MinX) { tg.Pos.X = tg.MinX; tg.VelX = Mathf.Abs(tg.VelX); }
                else if (tg.Pos.X > tg.MaxX) { tg.Pos.X = tg.MaxX; tg.VelX = -Mathf.Abs(tg.VelX); }
            }

            tg.Mesh.Position = tg.Pos;
            tg.Mesh.Scale = Vector3.One * s.TargetRadius;
        }

        if (s.Mode == TargetMode.Passage)
        {
            if (!Session.CanPlay) ClearAll();
            else if (_list.Count == 0 && t >= _nextPassT && CurrentSituation != null) SpawnRunner(t);
            return;
        }

        int want = !Session.CanPlay ? 0 : s.Mode switch
        {
            TargetMode.Flick or TargetMode.Micro => 1,
            TargetMode.Multi or TargetMode.Mobile or TargetMode.MurTete or TargetMode.Grille => s.TargetCount,
            _ => 0,
        };

        while (_list.Count > want)
            Remove(_list.Count - 1);
        int guard = 0;
        while (_list.Count < want && guard++ < 20)
            Spawn(t);
    }

    void Spawn(double t)
    {
        var s = Settings.I;
        Vector3 basePos = Player.GlobalPosition;
        float dMin = Mathf.Min(s.DistMin, s.DistMax), dMax = Mathf.Max(s.DistMin, s.DistMax);
        float hMin = Mathf.Min(s.HeightMin, s.HeightMax), hMax = Mathf.Max(s.HeightMin, s.HeightMax);
        float r = s.TargetRadius;

        if (s.Mode == TargetMode.MurTete)
        {
            SpawnOnWall(t);
            return;
        }
        if (s.Mode == TargetMode.Grille)
        {
            SpawnInGrid(t);
            return;
        }

        for (int attempt = 0; attempt < 15; attempt++)
        {
            float a = Mathf.DegToRad(_rng.RandfRange(-s.SpawnAngle / 2f, s.SpawnAngle / 2f));
            float d = _rng.RandfRange(dMin, dMax);
            var p = new Vector3(
                basePos.X - Mathf.Sin(a) * d,
                _rng.RandfRange(hMin, hMax),
                basePos.Z - Mathf.Cos(a) * d);

            if (s.Mode == TargetMode.Micro)
            {
                // Tout près du viseur : décalage de 2° à 8° dans une direction au hasard.
                float off = _rng.RandfRange(2f, 8f);
                float dirA = _rng.RandfRange(0f, Mathf.Tau);
                float yaw = Player.Yaw + Mathf.Cos(dirA) * off;
                float pitch = Mathf.Clamp(Player.Pitch + Mathf.Sin(dirA) * off, -25f, 25f);
                p = Player.Camera.GlobalPosition + Player.DirFromAngles(yaw, pitch) * d;
            }
            p = World.ClampInside(p, r + 0.3f);

            bool overlap = false;
            foreach (var o in _list)
                if (o.Pos.DistanceTo(p) < r * 2f + 0.3f) { overlap = true; break; }
            if (overlap && attempt < 14) continue;

            float half = d * Mathf.Tan(Mathf.DegToRad(Mathf.Min(s.SpawnAngle, 150f) / 2f));
            var tg = new Target
            {
                Pos = p,
                Hp = s.TargetHp,
                SpawnT = t,
                NextTurnT = t,
                MinX = Mathf.Max(basePos.X - half, Main.RoomMin.X + r + 0.3f),
                MaxX = Mathf.Min(basePos.X + half, Main.RoomMax.X - r - 0.3f),
                Mesh = new MeshInstance3D
                {
                    Mesh = _mesh,
                    MaterialOverride = _mat,
                    CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
                    Position = p,
                    Scale = Vector3.One * r,
                },
            };
            AddChild(tg.Mesh);
            _list.Add(tg);
            return;
        }
    }

    /// <summary>Boule à hauteur de tête, juste devant le mur, qui fait des allers-retours.</summary>
    void SpawnOnWall(double t)
    {
        var s = Settings.I;
        float r = s.TargetRadius;
        float d = s.WallDistance;
        float half = d * Mathf.Tan(Mathf.DegToRad(Mathf.Min(s.SpawnAngle, 150f) / 2f));
        half = Mathf.Min(half, WallHalfWidth - r - 0.5f);
        float cx = Player.SpawnPoint.X;

        float x = cx;
        for (int attempt = 0; attempt < 15; attempt++)
        {
            x = cx + _rng.RandfRange(-half, half);
            bool overlap = false;
            foreach (var o in _list)
                if (Mathf.Abs(o.Pos.X - x) < r * 2f + 0.5f) { overlap = true; break; }
            if (!overlap) break;
        }

        var p = new Vector3(x, s.HeadHeight, WallMax.Z + 0.5f + r);
        var tg = new Target
        {
            Pos = p,
            Hp = s.TargetHp,
            SpawnT = t,
            NextTurnT = t,
            MinX = cx - half,
            MaxX = cx + half,
            Mesh = new MeshInstance3D
            {
                Mesh = _mesh,
                MaterialOverride = _mat,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
                Position = p,
                Scale = Vector3.One * r,
            },
        };
        AddChild(tg.Mesh);
        _list.Add(tg);
    }

    /// <summary>Silhouette qui part de derrière un mur et traverse l'ouverture.</summary>
    void SpawnRunner(double t)
    {
        var s = Settings.I;
        var sd = CurrentSituation;
        float side = _rng.Randf() < 0.5f ? -1f : 1f;
        bool walk = s.PassageSpeed == PassageSpeed.Marche
                    || (s.PassageSpeed == PassageSpeed.Mélange && _rng.Randf() < 0.5f);
        float speed = (walk ? s.WalkSpeed : s.RunSpeed) * _rng.RandfRange(0.9f, 1.1f);
        // Départ caché derrière le mur, 1 à 3 m avant l'ouverture : l'arrivée reste imprévisible.
        float start = sd.GapWidth / 2f + _rng.RandfRange(1f, PassHiddenMax);
        var p = new Vector3(sd.GapX + side * start, 0f, sd.GapZ - PassBehind);

        var body = new MeshInstance3D
        {
            Mesh = _bodyMesh,
            MaterialOverride = _humanMat,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            Position = p,
        };
        // Le maillage de la capsule est centré : on le décale pour avoir les pieds à Pos.
        var bodyShape = new MeshInstance3D { Mesh = _bodyMesh, MaterialOverride = _humanMat, Position = new Vector3(0, (BodyY0 + BodyY1) / 2f, 0) };
        body.Mesh = null;
        body.AddChild(bodyShape);
        body.AddChild(new MeshInstance3D { Mesh = _headMesh, MaterialOverride = _humanMat, Position = new Vector3(0, HeadY, 0) });
        AddChild(body);

        _list.Add(new Target
        {
            Pos = p,
            Hp = BodyShotsToKill,
            SpawnT = t,
            VelX = -side * speed,
            Human = true,
            Mesh = body,
        });
    }

    /// <summary>
    /// Grille 3×3 fixe face au spawn : une case libre au hasard, jamais celle qui vient d'être vidée
    /// (sinon la boule réapparaîtrait sous le viseur).
    /// </summary>
    void SpawnInGrid(double t)
    {
        var s = Settings.I;
        const float spacing = 0.9f;   // écart entre deux cases (m)
        float r = s.TargetRadius;
        var center = new Vector3(DefaultSpawn.X, s.HeightMin, DefaultSpawn.Z - s.DistMin);

        var free = new List<int>();
        for (int c = 0; c < 9; c++)
        {
            if (c == _lastFreedCell) continue;
            bool used = false;
            foreach (var o in _list) if (o.Cell == c) { used = true; break; }
            if (!used) free.Add(c);
        }
        if (free.Count == 0) return;
        int cell = free[_rng.RandiRange(0, free.Count - 1)];

        var p = center + new Vector3((cell % 3 - 1) * spacing, (1 - cell / 3) * spacing, 0);
        var tg = new Target
        {
            Pos = p, Hp = s.TargetHp, SpawnT = t, NextTurnT = t, Cell = cell,
            MinX = p.X, MaxX = p.X,
            Mesh = new MeshInstance3D
            {
                Mesh = _mesh,
                MaterialOverride = _mat,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
                Position = p,
                Scale = Vector3.One * r,
            },
        };
        AddChild(tg.Mesh);
        _list.Add(tg);
    }

    void Remove(int i)
    {
        if (_list[i].Cell >= 0) _lastFreedCell = _list[i].Cell;
        if (_list[i].Human)
        {
            _nextPassT = GameClock.T + _rng.RandfRange(0.15f, Mathf.Max(0.2f, Settings.I.PassageDelay));
            // Aléatoire : nouvelle situation toutes les 5 silhouettes.
            if (Settings.I.Situation < 0 && ++_passCount >= 5)
            {
                _passCount = 0;
                int n = Situations.All.Length;
                _randomSit = (_randomSit + _rng.RandiRange(1, n - 1)) % n;
            }
        }
        _list[i].Mesh.QueueFree();
        _list.RemoveAt(i);
    }

    public void ClearAll()
    {
        for (int i = _list.Count - 1; i >= 0; i--)
            Remove(i);
    }

    /// <summary>Boule (pas silhouette) la plus proche de la direction du tir, en angle.</summary>
    public Target Closest(Vector3 o, Vector3 d)
    {
        Target best = null;
        float bestDot = -2f;
        foreach (var tg in _list)
        {
            if (tg.Human) continue;
            float dot = (tg.Pos - o).Normalized().Dot(d);
            if (dot > bestDot) { bestDot = dot; best = tg; }
        }
        return best;
    }

    /// <summary>Intersection rayon / sphère, renvoie la boule la plus proche touchée.</summary>
    public Target Raycast(Vector3 o, Vector3 d, out float tHit)
    {
        tHit = float.MaxValue;
        Target best = null;
        LastHitHead = false;
        float r = Settings.I.TargetRadius;
        foreach (var tg in _list)
        {
            if (tg.Human)
            {
                float tHead = RaySphere(o, d, tg.Pos + new Vector3(0, HeadY, 0), HeadRadius);
                float tBody = RayCapsuleY(o, d, tg.Pos, BodyY0, BodyY1, BodyRadius);
                float th = Mathf.Min(tHead, tBody);
                if (th < tHit) { tHit = th; best = tg; LastHitHead = tHead <= tBody; }
                continue;
            }
            Vector3 oc = o - tg.Pos;
            float b = oc.Dot(d);
            float c = oc.LengthSquared() - r * r;
            float h = b * b - c;
            if (h < 0) continue;
            h = Mathf.Sqrt(h);
            float t = -b - h;
            if (t < 0) t = -b + h;
            if (t < 0 || t >= tHit) continue;
            tHit = t;
            best = tg;
        }
        return best;
    }

    static float RaySphere(Vector3 o, Vector3 d, Vector3 c, float r)
    {
        Vector3 oc = o - c;
        float b = oc.Dot(d);
        float h = b * b - (oc.LengthSquared() - r * r);
        if (h < 0) return float.MaxValue;
        h = Mathf.Sqrt(h);
        float t = -b - h;
        if (t < 0) t = -b + h;
        return t < 0 ? float.MaxValue : t;
    }

    /// <summary>Capsule verticale : cylindre de y0 à y1 (au-dessus de base) + 2 demi-sphères.</summary>
    static float RayCapsuleY(Vector3 o, Vector3 d, Vector3 basePos, float y0, float y1, float r)
    {
        float best = Mathf.Min(
            RaySphere(o, d, basePos + new Vector3(0, y0, 0), r),
            RaySphere(o, d, basePos + new Vector3(0, y1, 0), r));

        // Cylindre : on résout dans le plan XZ.
        float ox = o.X - basePos.X, oz = o.Z - basePos.Z;
        float a = d.X * d.X + d.Z * d.Z;
        if (a > 1e-8f)
        {
            float b = ox * d.X + oz * d.Z;
            float c = ox * ox + oz * oz - r * r;
            float h = b * b - a * c;
            if (h >= 0)
            {
                float t = (-b - Mathf.Sqrt(h)) / a;
                float y = o.Y + d.Y * t - basePos.Y;
                if (t > 0 && y >= y0 && y <= y1 && t < best) best = t;
            }
        }
        return best;
    }

    /// <summary>Retire un PV, renvoie true si la boule est détruite.</summary>
    public bool Damage(Target tg, int damage = 1)
    {
        if (tg.Human)
        {
            // Silhouette : 1 balle dans la tête, 4 dans le corps (les snipers tuent au corps).
            tg.Hp -= LastHitHead || damage >= 99 ? tg.Hp : 1;
            if (tg.Hp > 0)
            {
                foreach (Node c in tg.Mesh.GetChildren())
                    if (c is MeshInstance3D m) m.MaterialOverride = _matHurt;
                return false;
            }
        }
        else
        {
            tg.Hp -= damage;
            if (tg.Hp > 0)
            {
                tg.Mesh.MaterialOverride = _matHurt;
                return false;
            }
        }

        double t = GameClock.T;
        Stats.Kills++;
        Stats.TotalKillTime += t - Mathf.Max(tg.SpawnT, Stats.LastKillT);
        Stats.LastKillT = t;
        int i = _list.IndexOf(tg);
        if (i >= 0) Remove(i);
        return true;
    }
}
