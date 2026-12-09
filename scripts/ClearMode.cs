using Godot;
using System.Collections.Generic;

namespace AimTrainer;

public enum ClearResult { InProgress, Win, Dead }

/// <summary>
/// Mode Combat : une map originale (site de plant, couloir, cour, plateforme surélevée avec passage dessous)
/// et 20 bots cachés dans des coins tirés au hasard. Les bots te voient, réagissent et ripostent.
/// En mode "Bots mobiles" : face à face ils font des allers-retours en tirant, et certains
/// te foncent dessus quand tu approches, en se décalant en travers de ton viseur.
/// </summary>
public partial class ClearMode : Node3D
{
    public Player Player;
    public Main World;
    public Weapon Weapon;

    public const int BotCount = 20;
    const float Wh = 5f;                 // hauteur des murs
    const float PlatY = 2.6f;            // hauteur de la plateforme
    const float SlabY0 = 2.4f;           // dessous de la dalle (passage)

    // Silhouette (identique au mode Situations).
    const float BodyRadius = 0.22f, BodyY0 = 0.25f, BodyY1 = 1.33f;
    const float HeadRadius = 0.13f, HeadY = 1.62f;
    const int BodyShotsToKill = 4;

    // Bots mobiles.
    const float FaceCos = 0.94f;         // le joueur regarde le bot à moins de ~20° : vrai face à face
    const float RushRange = 10f;         // distance où un bot caché peut décider de rusher
    const float RushChance = 0.35f;
    const float RushStop = 3f;           // à cette distance il arrête d'avancer et ne fait que se décaler
    const float BotRadius = 0.35f;
    const float CrouchDrop = 0.45f;      // de combien la tête descend accroupi
    const float CrouchTime = 0.12f;      // temps pour s'accroupir / se relever
    const float CrouchChance = 0.35f;    // chance de s'accroupir à un arrêt
    // Tir façon radiant : à l'arrêt il est précis et vise la tête, en courant il arrose.
    const float StopAccuracyMult = 2.4f, StopHeadMult = 4f, MaxStopHead = 0.75f;
    const float MovingAccuracyMult = 0.3f;

    public enum BotMove { Hold, Strafe, Rush }

    public class Bot
    {
        public Node3D Node;
        public MeshInstance3D Flash;
        public Vector3 Pos, Home, Side;  // Side = axe de déplacement (perpendiculaire au regard)
        public float Yaw, MinOff, MaxOff, Off, Vel;
        public int Hp = BodyShotsToKill;
        public bool Aware;
        public BotMove Move;
        public bool RushRolled;          // a déjà tiré au sort s'il rushe
        public float StrafeDir = 1f;
        public double NextStrafe, LostAt = -1;
        public bool Stopped;             // arrêt net (counter-strafe) pour tirer
        public bool WantCrouch;
        public float Crouch;             // 0 = debout, 1 = accroupi
        public MeshInstance3D Body, Head, Visor;
        public float Drop => Crouch * CrouchDrop;
        public float EyeY => HeadY - Drop;
        public double SeenAt = -1, NextShot, NextTurn, FlashUntil;
    }

    record struct Spot(Vector3 Pos, Vector3 Look);

    public bool Active { get; private set; }
    public ClearResult Result { get; private set; }
    public readonly List<(Vector3 Min, Vector3 Max)> Blocks = new();
    public readonly List<Bot> Bots = new();
    public int Alive => Bots.Count;
    public int Total { get; private set; }
    public bool LastHitHead { get; private set; }

    Node3D _mapRoot;
    readonly RandomNumberGenerator _rng = new();
    StandardMaterial3D _wallMat, _boxMat, _platMat, _plantMat, _botMat, _botHurt, _visorMat, _flashMat;
    CapsuleMesh _bodyMesh;
    SphereMesh _headMesh;

    // Cachettes possibles (pieds du bot). 10 tirées au hasard à chaque partie.
    // Les bots se tournent toujours vers le joueur ; Look sert seulement à l'axe de leurs décalages.
    static Spot S(float x, float z, float y = 0) => new(new Vector3(x, y, z), new Vector3(x, 0, z + 5));

    // Les cachettes (Spots) et la map sont dans CombatMap.cs, généré depuis le plan.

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

    /// <summary>Mur le long de z, de x0 à x1, avec des ouvertures (x début, x fin).</summary>
    void LineX(float z, float x0, float x1, params (float A, float B)[] gaps)
    {
        float x = x0;
        foreach (var (a, b) in gaps)
        {
            if (a > x) WallX(x, a, z);
            x = b;
        }
        if (x1 > x) WallX(x, x1, z);
    }

    /// <summary>Mur le long de x, de z0 à z1, avec des ouvertures (z début, z fin).</summary>
    void LineZ(float x, float z0, float z1, params (float A, float B)[] gaps)
    {
        float z = z0;
        foreach (var (a, b) in gaps)
        {
            if (a > z) WallZ(z, a, x);
            z = b;
        }
        if (z1 > z) WallZ(z, z1, x);
    }

    /// <summary>
    /// Map construite depuis le plan dessiné (maps/taupe.png, site de gauche) :
    /// murs, caisses et sol du site viennent de CombatMap.cs (tools/gen_map.py).
    /// </summary>
    void BuildMap()
    {
        _mapRoot = new Node3D { Name = "CombatMap" };
        AddChild(_mapRoot);
        Blocks.Clear();

        for (int i = 0; i < MapWalls.Length; i += 4)
            Block(new Vector3(MapWalls[i], 0, MapWalls[i + 1]), new Vector3(MapWalls[i + 2], Wh, MapWalls[i + 3]), _wallMat);

        for (int i = 0; i < MapBoxes.Length; i += 5)
            Block(new Vector3(MapBoxes[i], 0, MapBoxes[i + 1]), new Vector3(MapBoxes[i + 2], MapBoxes[i + 4], MapBoxes[i + 3]), _boxMat);

        // Sol du site : simple peinture au sol, sans collision.
        for (int i = 0; i < MapSite.Length; i += 4)
        {
            float x0 = MapSite[i], z0 = MapSite[i + 1], x1 = MapSite[i + 2], z1 = MapSite[i + 3];
            _mapRoot.AddChild(new MeshInstance3D
            {
                Mesh = new PlaneMesh { Size = new Vector2(x1 - x0, z1 - z0) },
                MaterialOverride = _plantMat,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
                Position = new Vector3((x0 + x1) / 2f, 0.01f, (z0 + z1) / 2f),
            });
        }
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

        // Les tirs sont calculés avec des boîtes alignées : on découpe la pente en fines marches
        // (sous la surface visible), qui arrêtent les balles et la vue des bots.
        const int steps = 16;
        float hw = width / 2f;
        for (int i = 0; i < steps; i++)
        {
            float k0 = (float)i / steps, k1 = (float)(i + 1) / steps;
            Vector3 a = low.Lerp(high, k0), c = low.Lerp(high, k1);
            float top = Mathf.Min(a.Y, c.Y);
            if (top <= 0.02f) continue;
            float z0 = Mathf.Min(a.Z, c.Z), z1 = Mathf.Max(a.Z, c.Z);
            Blocks.Add((new Vector3(low.X - hw, 0, z0), new Vector3(low.X + hw, top, z1)));
        }
    }






    // ---------------------------------------------------------------- Bots

    void ClearBots()
    {
        foreach (var b in Bots) b.Node.QueueFree();
        Bots.Clear();
    }

    /// <summary>Nouvelle manche : 20 bots dans 20 cachettes différentes, tirées au hasard.</summary>
    public void Reset()
    {
        ClearBots();
        Result = ClearResult.InProgress;
        if (!Active) return;

        // On écarte les cachettes qui voient l'apparition du joueur.
        Vector3 spawnEye = PlayerSpawn + Vector3.Up * 1.6f;
        var order = new List<int>();
        for (int i = 0; i < Spots.Length; i++)
        {
            Vector3 e = Spots[i].Pos + Vector3.Up * HeadY;
            Vector3 d = spawnEye - e;
            if (World.RaycastWorld(e, d.Normalized(), out _) < d.Length() - 0.3f) order.Add(i);
        }
        for (int i = order.Count - 1; i > 0; i--)
        {
            int j = _rng.RandiRange(0, i);
            (order[i], order[j]) = (order[j], order[i]);
        }

        for (int k = 0; k < BotCount && k < order.Count; k++)
            SpawnBot(Spots[order[k]]);
        Total = Bots.Count;
    }

    void SpawnBot(Spot sp)
    {
        var b = new Bot { Pos = sp.Pos };
        Vector3 look = sp.Look - sp.Pos;
        b.Yaw = Mathf.Atan2(-look.X, -look.Z);
        b.Side = new Vector3(Mathf.Cos(b.Yaw), 0, -Mathf.Sin(b.Yaw));
        SetHome(b);

        b.Node = new Node3D { Position = sp.Pos, Rotation = new Vector3(0, b.Yaw, 0) };
        b.Body = new MeshInstance3D { Mesh = _bodyMesh, MaterialOverride = _botMat, Position = new Vector3(0, (BodyY0 + BodyY1) / 2f, 0) };
        b.Node.AddChild(b.Body);
        b.Head = new MeshInstance3D { Mesh = _headMesh, MaterialOverride = _botMat, Position = new Vector3(0, HeadY, 0) };
        b.Node.AddChild(b.Head);
        // Visière : montre où le bot regarde.
        b.Node.AddChild(b.Visor = new MeshInstance3D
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

    /// <summary>Nouveau point d'attache : place libre de chaque côté pour les petits décalages.</summary>
    void SetHome(Bot b)
    {
        b.Home = b.Pos;
        b.Off = 0;
        Vector3 waist = b.Pos + Vector3.Up * 1f;
        b.MaxOff = Mathf.Clamp(World.RaycastWorld(waist, b.Side, out _) - 0.5f, 0f, 2.5f);
        b.MinOff = -Mathf.Clamp(World.RaycastWorld(waist, -b.Side, out _) - 0.5f, 0f, 2.5f);
    }

    /// <summary>Le bot peut-il se tenir là (pas dans un mur ou une caisse) ?</summary>
    bool Free(Vector3 p)
    {
        foreach (var (mn, mx) in Blocks)
        {
            if (mn.Y > 1.2f) continue;   // au-dessus de la tête
            float cx = Mathf.Clamp(p.X, mn.X, mx.X), cz = Mathf.Clamp(p.Z, mn.Z, mx.Z);
            float dx = p.X - cx, dz = p.Z - cz;
            if (dx * dx + dz * dz < BotRadius * BotRadius) return false;
        }
        return true;
    }

    /// <summary>Déplace le bot en glissant le long des murs. Renvoie false si complètement bloqué.</summary>
    bool TryMove(Bot b, Vector3 step)
    {
        if (Free(b.Pos + step)) { b.Pos += step; return true; }
        var sx = new Vector3(step.X, 0, 0);
        var sz = new Vector3(0, 0, step.Z);
        if (Mathf.Abs(step.X) >= Mathf.Abs(step.Z))
        {
            if (Free(b.Pos + sx)) { b.Pos += sx; return true; }
            if (Free(b.Pos + sz)) { b.Pos += sz; return true; }
        }
        else
        {
            if (Free(b.Pos + sz)) { b.Pos += sz; return true; }
            if (Free(b.Pos + sx)) { b.Pos += sx; return true; }
        }
        return false;
    }

    /// <summary>
    /// Bots mobiles : face à face ils font des A-D en courant, et en rush ils avancent vers toi
    /// en se décalant en travers de ton viseur (perpendiculaire à là où tu regardes).
    /// </summary>
    void MoveBot(Bot b, bool sees, bool los, float flatDist, Vector3 toMe, Vector3 eye, double t, float dt)
    {
        var s = Settings.I;
        Vector3 look = Player.DirFromAngles(Player.Yaw, Player.Pitch);
        Vector3 right = new Vector3(-look.Z, 0, look.X).Normalized();
        if (right == Vector3.Zero) right = Vector3.Right;

        // Le joueur le regarde vraiment en face ?
        Vector3 toBot = (b.Pos + Vector3.Up * b.EyeY - eye).Normalized();
        bool faced = sees && look.Dot(toBot) > FaceCos;

        // Un bot caché tire une fois au sort quand tu t'approches : rush ou pas.
        if (!b.RushRolled && !los && flatDist < RushRange)
        {
            b.RushRolled = true;
            if (_rng.Randf() < RushChance) { b.Move = BotMove.Rush; b.Aware = true; }
        }
        if (b.Move == BotMove.Hold && faced) b.Move = BotMove.Strafe;
        if (b.Move == BotMove.Rush && flatDist < RushStop) b.Move = BotMove.Strafe;

        // Perdu de vue depuis 1,5 s : il se pose là où il est.
        if (b.Move == BotMove.Strafe)
        {
            if (sees) b.LostAt = -1;
            else if (b.LostAt < 0) b.LostAt = t;
            else if (t - b.LostAt > 1.5) { b.Move = BotMove.Hold; b.Stopped = b.WantCrouch = false; SetHome(b); return; }
        }
        if (b.Move == BotMove.Hold) return;

        // A-D avec des arrêts nets : il court, s'arrête (parfois accroupi) pour tirer, repart.
        if (t >= b.NextStrafe)
        {
            if (b.Stopped || b.NextStrafe == 0)
            {
                b.Stopped = false;
                b.WantCrouch = false;
                if (_rng.Randf() < 0.75f) b.StrafeDir = -b.StrafeDir;
                b.NextStrafe = t + _rng.RandfRange(0.1f, 0.28f);
            }
            else
            {
                b.Stopped = true;
                b.WantCrouch = Settings.I.BotsCrouch && _rng.Randf() < CrouchChance;
                b.NextStrafe = t + _rng.RandfRange(0.12f, 0.28f);
                // Arrêt = tir tout de suite (s'il a déjà réagi).
                if (sees) b.NextShot = Mathf.Min(b.NextShot, t + 0.03);
            }
        }
        if (b.Stopped) return;

        Vector3 lateral = right * b.StrafeDir;
        Vector3 vel = b.Move == BotMove.Rush
            ? toMe * (s.RunSpeed * 0.6f) + lateral * (s.RunSpeed * 0.8f)
            : lateral * s.RunSpeed;
        if (!TryMove(b, vel * dt))
        {
            b.StrafeDir = -b.StrafeDir;
        }
    }

    /// <summary>Accroupi : la tête et le haut du corps descendent (visuel et hitbox).</summary>
    void UpdateCrouch(Bot b, float dt)
    {
        b.Crouch = Mathf.MoveToward(b.Crouch, b.WantCrouch ? 1f : 0f, dt / CrouchTime);
        float drop = b.Drop;
        float full = (BodyY1 - BodyY0) + BodyRadius * 2f;
        float k = (full - drop) / full;
        b.Body.Scale = new Vector3(1, k, 1);
        b.Body.Position = new Vector3(0, (BodyY0 + BodyY1 - drop) / 2f, 0);
        b.Head.Position = new Vector3(0, HeadY - drop, 0);
        b.Visor.Position = new Vector3(0, HeadY + 0.02f - drop, -HeadRadius + 0.01f);
        b.Flash.Position = new Vector3(0.18f, 1.35f - drop, -0.45f);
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
            Vector3 botEye = b.Pos + Vector3.Up * b.EyeY;
            Vector3 toPlayer = eye - botEye;
            float dist = toPlayer.Length();
            Vector3 dir = toPlayer / Mathf.Max(dist, 0.001f);

            // Vision : ligne de vue libre, et dans le champ de vision (ou très proche, ou déjà repéré).
            bool los = live && World.RaycastWorld(botEye, dir, out _) > dist - 0.3f;
            Vector3 facing = new(-Mathf.Sin(b.Yaw), 0, -Mathf.Cos(b.Yaw));
            float cosA = new Vector3(dir.X, 0, dir.Z).Normalized().Dot(facing);
            bool sees = los && (b.Aware || cosA > 0.5f || dist < 6f);

            // Toujours tourné vers le joueur.
            b.Yaw = Mathf.Atan2(-toPlayer.X, -toPlayer.Z);

            if (sees)
            {
                if (b.SeenAt < 0) b.SeenAt = t;
                b.Aware = true;

                if (t - b.SeenAt >= s.BotReaction && t >= b.NextShot)
                {
                    BotShoot(b, botEye, dir, dist);
                    // En courant il tire moins souvent qu'à l'arrêt.
                    bool running = b.Move != BotMove.Hold && !b.Stopped;
                    b.NextShot = t + (running ? 2.0 : 1.0) / Mathf.Max(0.5f, s.BotFireRate);
                }
            }
            else
            {
                b.SeenAt = -1;
                if (b.Aware && !los) b.NextShot = t + s.BotReaction; // repeek : il doit re-réagir
            }

            if (s.BotsMove && live)
            {
                Vector3 flat = new(eye.X - b.Pos.X, 0, eye.Z - b.Pos.Z);
                float flatDist = flat.Length();
                MoveBot(b, sees, los, flatDist, flat / Mathf.Max(flatDist, 0.001f), eye, t, dt);
            }

            // Bots mobiles au repos : petits allers-retours sur le côté quand ils ne tirent pas.
            if (s.BotsMove && !sees && live && b.Move == BotMove.Hold)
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

            UpdateCrouch(b, dt);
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
        float headChance = s.BotHeadshotChance;
        if (b.Move != BotMove.Hold)
        {
            if (b.Stopped)
            {
                // Arrêt net : il vise la tête.
                p = Mathf.Min(0.95f, p * StopAccuracyMult);
                headChance = Mathf.Min(MaxStopHead, headChance * StopHeadMult);
            }
            else
            {
                p *= MovingAccuracyMult;   // tir en courant : imprécis
                headChance = 0f;
            }
        }
        p *= Mathf.Clamp(1.15f - dist / 45f, 0.4f, 1f);

        Vector3 muzzle = b.Flash.GlobalPosition;
        if (_rng.Randf() < p)
        {
            bool head = _rng.Randf() < headChance;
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
            float tHead = RaySphere(o, d, b.Pos + new Vector3(0, b.EyeY, 0), HeadRadius);
            float tBody = RayCapsuleY(o, d, b.Pos, BodyY0, BodyY1 - b.Drop, BodyRadius);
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
