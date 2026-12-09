using Godot;
using System.Collections.Generic;

namespace AimTrainer;

public enum ClearResult { InProgress, Win, Dead }

/// <summary>
/// Mode Combat : une map originale (site de plant, couloir, cour, plateforme surélevée avec passage dessous)
/// et 10 bots cachés dans des coins tirés au hasard. Les bots te voient, réagissent et ripostent.
/// </summary>
public partial class ClearMode : Node3D
{
    public Player Player;
    public Main World;
    public Weapon Weapon;

    public const int BotCount = 10;
    const float Wh = 5f;                 // hauteur des murs
    const float PlatY = 2.6f;            // hauteur de la plateforme
    const float SlabY0 = 2.4f;           // dessous de la dalle (passage)

    // Silhouette (identique au mode Situations).
    const float BodyRadius = 0.22f, BodyY0 = 0.25f, BodyY1 = 1.33f;
    const float HeadRadius = 0.13f, HeadY = 1.62f;
    const int BodyShotsToKill = 4;

    public class Bot
    {
        public Node3D Node;
        public MeshInstance3D Flash;
        public Vector3 Pos, Home, Side;  // Side = axe de déplacement (perpendiculaire au regard)
        public float Yaw, MinOff, MaxOff, Off, Vel;
        public int Hp = BodyShotsToKill;
        public bool Aware;
        public double SeenAt = -1, NextShot, NextTurn, FlashUntil;
    }

    record struct Spot(Vector3 Pos, Vector3 Look);

    public bool Active { get; private set; }
    public ClearResult Result { get; private set; }
    public readonly List<(Vector3 Min, Vector3 Max)> Blocks = new();
    public readonly List<Bot> Bots = new();
    public int Alive => Bots.Count;
    public bool LastHitHead { get; private set; }

    Node3D _mapRoot;
    readonly RandomNumberGenerator _rng = new();
    StandardMaterial3D _wallMat, _boxMat, _platMat, _plantMat, _botMat, _botHurt, _visorMat, _flashMat;
    CapsuleMesh _bodyMesh;
    SphereMesh _headMesh;

    // Cachettes possibles (pieds du bot, point regardé). 10 tirées au hasard à chaque partie.
    static readonly Spot[] Spots =
    {
        // Site
        new(new(-10, 0, -43), new(-2, 0, -14)),
        new(new(10, 0, -43), new(0, 0, -14)),
        new(new(-8, 0, -32.6f), new(5, 0, -14)),
        new(new(0, 0, -37.7f), new(6, 0, -14)),
        new(new(-16, 0, -23), new(-24, 0, -24)),
        new(new(-16.5f, 0, -16), new(6, 0, -18)),
        new(new(11, 0, -15.5f), new(-15, 0, -25)),
        new(new(11, 0, -22), new(25, 0, -20)),
        new(new(4.6f, 0, -28.6f), new(-17, 0, -24)),
        new(new(-14, 0, -38), new(-17, 0, -24)),
        // Plateforme (en hauteur)
        new(new(16, PlatY, -42), new(0, 0, -20)),
        new(new(26, PlatY, -30), new(27, 0, -4)),
        new(new(13.5f, PlatY, -28), new(-5, 0, -30)),
        // Sous la dalle
        new(new(28, 0, -24.5f), new(16, 0, -16)),
        // Zone droite
        new(new(14, 0, -15), new(20, 0, 2)),
        new(new(20, 0, -10.2f), new(12, 0, -6)),
        // Cour
        new(new(-8.5f, 0, -12.5f), new(0, 0, 4)),
        new(new(8.5f, 0, -12.5f), new(-2, 0, 4)),
        new(new(-5, 0, -7.6f), new(0, 0, 4)),
        // Couloir gauche
        new(new(-28.5f, 0, -43.5f), new(-24, 0, -20)),
        new(new(-20, 0, -31), new(-24, 0, 0)),
        new(new(-24, 0, -8.2f), new(-24, 0, 10)),
        new(new(-19, 0, -17), new(-26, 0, 4)),
    };

    public override void _Ready()
    {
        _rng.Randomize();
        _wallMat = Mat(new Color(0.55f, 0.57f, 0.6f));
        _boxMat = Mat(new Color(0.62f, 0.5f, 0.36f));
        _platMat = Mat(new Color(0.78f, 0.79f, 0.81f));
        _plantMat = new StandardMaterial3D
        {
            AlbedoColor = new Color(0.95f, 0.85f, 0.2f, 0.35f),
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
        };
        _botMat = Glow(new Color(0.95f, 0.3f, 0.28f));
        _botHurt = Glow(new Color(1f, 0.6f, 0.15f));
        _visorMat = new StandardMaterial3D { AlbedoColor = new Color(0.08f, 0.08f, 0.1f) };
        _flashMat = new StandardMaterial3D
        {
            AlbedoColor = new Color(1f, 0.85f, 0.4f),
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
        };
        _bodyMesh = new CapsuleMesh { Radius = BodyRadius, Height = (BodyY1 - BodyY0) + BodyRadius * 2f };
        _headMesh = new SphereMesh { Radius = HeadRadius, Height = HeadRadius * 2f };
    }

    static StandardMaterial3D Mat(Color c) => new() { AlbedoColor = c, Roughness = 0.9f };

    static StandardMaterial3D Glow(Color c) => new()
    {
        AlbedoColor = c, EmissionEnabled = true, Emission = c, EmissionEnergyMultiplier = 0.3f, Roughness = 0.5f,
    };

    // ---------------------------------------------------------------- Map

    /// <summary>Active ou désactive le mode (construit / détruit la map).</summary>
    public void SetActive(bool on)
    {
        if (on == Active) return;
        Active = on;
        if (on) BuildMap();
        else
        {
            ClearBots();
            _mapRoot?.QueueFree();
            _mapRoot = null;
            Blocks.Clear();
        }
    }

    void Block(Vector3 min, Vector3 max, Material mat, bool bullets = true)
    {
        Vector3 size = max - min;
        var body = new StaticBody3D { Position = (min + max) / 2f };
        body.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = size } });
        body.AddChild(new MeshInstance3D
        {
            Mesh = new BoxMesh { Size = size },
            MaterialOverride = mat,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        });
        _mapRoot.AddChild(body);
        if (bullets) Blocks.Add((min, max));
    }

    /// <summary>Mur fin le long d'une ligne (axe X ou Z), de y0 à y1.</summary>
    void WallX(float x0, float x1, float z, float y0 = 0, float y1 = Wh) =>
        Block(new Vector3(x0, y0, z - 0.3f), new Vector3(x1, y1, z + 0.3f), _wallMat);

    void WallZ(float z0, float z1, float x, float y0 = 0, float y1 = Wh) =>
        Block(new Vector3(x - 0.3f, y0, z0), new Vector3(x + 0.3f, y1, z1), _wallMat);

    void Box(float x, float z, float size, float h, float y = 0) =>
        Block(new Vector3(x - size / 2, y, z - size / 2), new Vector3(x + size / 2, y + h, z + size / 2), _boxMat);

    void BuildMap()
    {
        _mapRoot = new Node3D { Name = "CombatMap" };
        AddChild(_mapRoot);
        Blocks.Clear();

        // Spawn (sud) ↔ cour : passage étroit au centre.
        WallX(-10, -2, 4);
        WallX(2, 10, 4);
        // Muret devant le spawn : personne ne te voit au départ, il faut sortir par un côté.
        WallX(-3.5f, 3.5f, 7);
        // Spawn : sorties ouest (vers le couloir) et est (vers la zone droite).
        WallZ(4, 7, -10);
        WallZ(11, 15, -10);
        WallZ(4, 6, 10);
        WallZ(10, 15, 10);

        // Bloc plein entre la cour et le couloir gauche.
        Block(new Vector3(-18, 0, -14), new Vector3(-10, Wh, 4), _wallMat);

        // Cour ↔ site : mur avec une fenêtre (on tire au travers, on ne passe pas) et une porte.
        WallX(-18, -6, -14);
        WallX(-6, -3, -14, 0, 1.1f);      // bas de la fenêtre
        WallX(-6, -3, -14, 2.3f, Wh);     // haut de la fenêtre
        WallX(-3, 4, -14);
        WallX(8, 12, -14);                // porte entre x 4 et 8

        // Cour : mur est avec un passage vers la zone droite.
        WallZ(-14, -9, 10);
        WallZ(-4, 4, 10);

        // Site : mur ouest avec l'entrée depuis le couloir.
        WallZ(-45, -28, -18);
        WallZ(-21, -14, -18);

        // Plateforme surélevée à l'est du site, avec une dalle au sud (passage dessous).
        Block(new Vector3(12, 0, -45), new Vector3(30, PlatY, -26), _platMat);
        Block(new Vector3(12, SlabY0, -26), new Vector3(30, PlatY + 0.1f, -16), _platMat);
        Block(new Vector3(20.7f, 0, -21.3f), new Vector3(21.3f, SlabY0, -20.7f), _wallMat); // pilier

        // Rampe vers la dalle (collision inclinée, n'arrête pas les balles).
        BuildRamp(new Vector3(27, 0, -4), new Vector3(27, PlatY + 0.1f, -16), 6f);

        // Zone de plant (sol jaune).
        _mapRoot.AddChild(new MeshInstance3D
        {
            Mesh = new BoxMesh { Size = new Vector3(18, 0.02f, 16) },
            Position = new Vector3(-3, 0.011f, -32),
            MaterialOverride = _plantMat,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        });

        // Box du site.
        Box(-8, -30.5f, 2f, 2f);           // double box
        Box(0, -36, 1.4f, 1.4f);
        Box(3, -27, 1.2f, 1.2f);
        Box(-14, -40, 1.8f, 2.2f);
        Box(8, -38, 1.4f, 1.4f);
        Box(-4, -21, 1.2f, 1.2f);
        // Cour, zone droite, couloir.
        Box(-5, -6, 1.2f, 1.2f);
        Box(4, -2, 1.5f, 1.5f);
        Box(20, -8, 1.6f, 1.6f);
        Box(-24, -6, 1.5f, 1.5f);
        Box(-26, -36, 1.4f, 1.4f);
    }

    void BuildRamp(Vector3 low, Vector3 high, float width)
    {
        Vector3 d = high - low;
        float len = d.Length();
        float angle = Mathf.Atan2(d.Y, -d.Z); // monte vers -Z
        var body = new StaticBody3D { Position = (low + high) / 2f + Vector3.Down * 0.15f };
        body.Rotation = new Vector3(angle, 0, 0);
        var size = new Vector3(width, 0.3f, len);
        body.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = size } });
        body.AddChild(new MeshInstance3D
        {
            Mesh = new BoxMesh { Size = size },
            MaterialOverride = _platMat,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        });
        _mapRoot.AddChild(body);
    }

    // ---------------------------------------------------------------- Bots

    void ClearBots()
    {
        foreach (var b in Bots) b.Node.QueueFree();
        Bots.Clear();
    }

    /// <summary>Nouvelle manche : 10 bots dans 10 cachettes différentes, tirées au hasard.</summary>
    public void Reset()
    {
        ClearBots();
        Result = ClearResult.InProgress;
        if (!Active) return;

        var order = new List<int>();
        for (int i = 0; i < Spots.Length; i++) order.Add(i);
        for (int i = order.Count - 1; i > 0; i--)
        {
            int j = _rng.RandiRange(0, i);
            (order[i], order[j]) = (order[j], order[i]);
        }

        for (int k = 0; k < BotCount && k < order.Count; k++)
            SpawnBot(Spots[order[k]]);
    }

    void SpawnBot(Spot sp)
    {
        var b = new Bot { Pos = sp.Pos, Home = sp.Pos };
        Vector3 look = sp.Look - sp.Pos;
        b.Yaw = Mathf.Atan2(-look.X, -look.Z);
        b.Side = new Vector3(Mathf.Cos(b.Yaw), 0, -Mathf.Sin(b.Yaw));

        // Place libre de chaque côté pour les bots mobiles.
        Vector3 waist = sp.Pos + Vector3.Up * 1f;
        b.MaxOff = Mathf.Clamp(World.RaycastWorld(waist, b.Side, out _) - 0.5f, 0f, 2.5f);
        b.MinOff = -Mathf.Clamp(World.RaycastWorld(waist, -b.Side, out _) - 0.5f, 0f, 2.5f);

        b.Node = new Node3D { Position = sp.Pos, Rotation = new Vector3(0, b.Yaw, 0) };
        b.Node.AddChild(new MeshInstance3D { Mesh = _bodyMesh, MaterialOverride = _botMat, Position = new Vector3(0, (BodyY0 + BodyY1) / 2f, 0) });
        b.Node.AddChild(new MeshInstance3D { Mesh = _headMesh, MaterialOverride = _botMat, Position = new Vector3(0, HeadY, 0) });
        // Visière : montre où le bot regarde.
        b.Node.AddChild(new MeshInstance3D
        {
            Mesh = new BoxMesh { Size = new Vector3(0.2f, 0.06f, 0.06f) },
            MaterialOverride = _visorMat,
            Position = new Vector3(0, HeadY + 0.02f, -HeadRadius + 0.01f),
        });
        b.Flash = new MeshInstance3D
        {
            Mesh = new SphereMesh { Radius = 0.07f, Height = 0.14f },
            MaterialOverride = _flashMat,
            Position = new Vector3(0.18f, 1.35f, -0.45f),
            Visible = false,
        };
        b.Node.AddChild(b.Flash);
        AddChild(b.Node);
        Bots.Add(b);
    }

    public override void _Process(double delta)
    {
        if (!Active || Result != ClearResult.InProgress) return;
        bool live = Session.State == RunState.Running;
        double t = GameClock.T;
        float dt = (float)delta;
        var s = Settings.I;
        Vector3 eye = Player.Camera.GlobalPosition;

        foreach (var b in Bots)
        {
            Vector3 botEye = b.Pos + Vector3.Up * HeadY;
            Vector3 toPlayer = eye - botEye;
            float dist = toPlayer.Length();
            Vector3 dir = toPlayer / Mathf.Max(dist, 0.001f);

            // Vision : ligne de vue libre, et dans le champ de vision (ou très proche, ou déjà repéré).
            bool los = live && World.RaycastWorld(botEye, dir, out _) > dist - 0.3f;
            Vector3 facing = new(-Mathf.Sin(b.Yaw), 0, -Mathf.Cos(b.Yaw));
            float cosA = new Vector3(dir.X, 0, dir.Z).Normalized().Dot(facing);
            bool sees = los && (b.Aware || cosA > 0.5f || dist < 6f);

            if (sees)
            {
                if (b.SeenAt < 0) b.SeenAt = t;
                b.Aware = true;
                b.Yaw = Mathf.LerpAngle(b.Yaw, Mathf.Atan2(-toPlayer.X, -toPlayer.Z), 1f - Mathf.Exp(-12f * dt));

                if (t - b.SeenAt >= s.BotReaction && t >= b.NextShot)
                {
                    BotShoot(b, botEye, dir, dist);
                    b.NextShot = t + 1.0 / Mathf.Max(0.5f, s.BotFireRate);
                }
            }
            else
            {
                b.SeenAt = -1;
                if (b.Aware && !los) b.NextShot = t + s.BotReaction; // repeek : il doit re-réagir
            }

            // Bots mobiles : petits allers-retours sur le côté quand ils ne tirent pas.
            if (s.BotsMove && !sees && live)
            {
                if (t >= b.NextTurn)
                {
                    float speed = _rng.Randf() < 0.5f ? s.WalkSpeed : s.RunSpeed;
                    b.Vel = (_rng.Randf() < 0.5f ? -1f : 1f) * speed;
                    b.NextTurn = t + _rng.RandfRange(0.3f, 1.2f);
                }
                b.Off += b.Vel * dt;
                if (b.Off < b.MinOff) { b.Off = b.MinOff; b.Vel = Mathf.Abs(b.Vel); }
                if (b.Off > b.MaxOff) { b.Off = b.MaxOff; b.Vel = -Mathf.Abs(b.Vel); }
                b.Pos = b.Home + b.Side * b.Off;
            }

            b.Node.Position = b.Pos;
            b.Node.Rotation = new Vector3(0, b.Yaw, 0);
            b.Flash.Visible = t < b.FlashUntil;
        }
    }

    void BotShoot(Bot b, Vector3 from, Vector3 dir, float dist)
    {
        var s = Settings.I;
        double t = GameClock.T;
        b.FlashUntil = t + 0.05;
        Sfx.Play("shot_FusilLourd", s.VolumeShots * Mathf.Clamp(1.2f - dist / 40f, 0.25f, 1f), 0.05f);

        // Précision du bot : baisse si tu bouges vite et avec la distance.
        float p = s.BotAccuracy;
        if (Player.HorizontalSpeed > s.AccurateSpeed) p *= 0.6f;
        if (!Player.Grounded) p *= 0.6f;
        p *= Mathf.Clamp(1.15f - dist / 45f, 0.4f, 1f);

        Vector3 muzzle = b.Node.ToGlobal(new Vector3(0.18f, 1.35f, -0.45f));
        if (_rng.Randf() < p)
        {
            bool head = _rng.Randf() < s.BotHeadshotChance;
            Player.TakeDamage(head ? 160 : 40);
            Weapon.SpawnTracer(muzzle, Player.Camera.GlobalPosition + Vector3.Down * 0.3f, t);
            if (Player.Health <= 0) Result = ClearResult.Dead;
        }
        else
        {
            // Raté : la balle passe à côté.
            Vector3 miss = (dir + new Vector3(_rng.RandfRange(-1, 1), _rng.RandfRange(-0.5f, 1), _rng.RandfRange(-1, 1)) * 0.06f).Normalized();
            float stop = Mathf.Min(World.RaycastWorld(from, miss, out _), dist + 30f);
            Weapon.SpawnTracer(muzzle, from + miss * stop, t);
        }
    }

    // ---------------------------------------------------------------- Tirs du joueur

    /// <summary>Bot touché par le rayon (le plus proche), avec tête ou corps.</summary>
    public Bot Raycast(Vector3 o, Vector3 d, out float tHit)
    {
        tHit = float.MaxValue;
        LastHitHead = false;
        Bot best = null;
        if (!Active) return null;
        foreach (var b in Bots)
        {
            float tHead = RaySphere(o, d, b.Pos + new Vector3(0, HeadY, 0), HeadRadius);
            float tBody = RayCapsuleY(o, d, b.Pos, BodyY0, BodyY1, BodyRadius);
            float th = Mathf.Min(tHead, tBody);
            if (th < tHit) { tHit = th; best = b; LastHitHead = tHead <= tBody; }
        }
        return best;
    }

    /// <summary>1 balle dans la tête, 4 dans le corps (les snipers tuent au corps). Renvoie true si le bot meurt.</summary>
    public bool Damage(Bot b, int damage)
    {
        b.Hp -= LastHitHead || damage >= 99 ? b.Hp : 1;
        b.Aware = true;
        if (b.SeenAt < 0) b.SeenAt = GameClock.T; // touché : il se retourne et réagit
        if (b.Hp > 0)
        {
            foreach (Node c in b.Node.GetChildren())
                if (c is MeshInstance3D m && m != b.Flash && m.Mesh != null && m.Mesh is not BoxMesh)
                    m.MaterialOverride = _botHurt;
            return false;
        }

        double t = GameClock.T;
        Stats.Kills++;
        Stats.TotalKillTime += t - Mathf.Max(0, Stats.LastKillT);
        Stats.LastKillT = t;
        b.Node.QueueFree();
        Bots.Remove(b);
        if (Bots.Count == 0) Result = ClearResult.Win;
        return true;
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

    static float RayCapsuleY(Vector3 o, Vector3 d, Vector3 basePos, float y0, float y1, float r)
    {
        float best = Mathf.Min(
            RaySphere(o, d, basePos + new Vector3(0, y0, 0), r),
            RaySphere(o, d, basePos + new Vector3(0, y1, 0), r));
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
}
