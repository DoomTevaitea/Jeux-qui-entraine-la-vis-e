using Godot;
using System.Collections.Generic;

namespace AimTrainer;

public enum ClearResult { InProgress, Win, Dead }

/// <summary>
/// Mode Combat : la map du plan dessiné (maps/taupe.png, site de gauche, voir CombatMap.cs)
/// et 20 bots cachés dans des coins tirés au hasard. Les bots te voient, t'entendent, réagissent et ripostent
/// (leur intelligence est dans BotBrain.cs).
/// En mode "Bots mobiles" : face à face ils font des allers-retours en tirant, certains te foncent dessus
/// en se décalant en travers de ton viseur, d'autres viennent te prendre de côté ou changent d'angle.
/// </summary>
public partial class ClearMode : Node3D
{
    public Player Player;
    public Main World;
    public Weapon Weapon;

    public const int BotCount = 20;
    const float Wh = 5f;                 // hauteur des murs

    // Silhouette (identique au mode Situations).
    const float BodyRadius = 0.22f, BodyY0 = 0.25f, BodyY1 = 1.33f;
    const float HeadRadius = 0.13f, HeadY = 1.62f;
    const int BodyShotsToKill = 4;

    // Bots mobiles.
    const float FaceCos = 0.94f;         // le joueur regarde le bot à moins de ~20° : vrai face à face
    const float RushRange = 10f;         // distance où un bot caché peut décider de rusher
    const float RushStop = 3f;           // à cette distance il arrête d'avancer et ne fait que se décaler
    const float BotRadius = 0.35f;
    const float CrouchDrop = 0.45f;      // de combien la tête descend accroupi
    const float CrouchTime = 0.12f;      // temps pour s'accroupir / se relever
    const float CrouchChance = 0.35f;    // chance de s'accroupir à un arrêt
    // Tir façon radiant : à l'arrêt il est précis et vise la tête, en courant il arrose.
    const float StopAccuracyMult = 2.4f, StopHeadMult = 4f, MaxStopHead = 0.75f;
    // En se déplaçant (plus vite que la vitesse de tir précis, comme toi) les balles partent n'importe où.
    const float MovingAccuracyMult = 0.1f;
    const float StepLength = 1.9f;       // distance entre deux bruits de pas (comme le joueur)

    /// <summary>Hold = tient un angle, Strafe = duel en A-D, Rush = fonce sur toi,
    /// Flank = va te prendre de côté, Investigate = va voir un bruit, Reposition = change d'angle.</summary>
    public enum BotMove { Hold, Strafe, Rush, Flank, Investigate, Reposition }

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
        public float CrouchShown = -1;   // dernière pose appliquée au modèle
        public MeshInstance3D Body, Head, Visor;
        public float Drop => Crouch * CrouchDrop;
        public float EyeY => HeadY - Drop;
        public double SeenAt = -1, NextShot, NextTurn, FlashUntil;
        public bool Los;
        public double NextLos;
        public Node3D Rig;                // arme, mains et bras
        public Vector3 PrevPos;
        public float Speed, StepDist;     // vitesse réelle (précision) et bruits de pas

        // Intelligence (BotBrain.cs).
        public float DefaultYaw;          // angle tenu quand il ne sait pas où tu es
        public Vector3 LastKnown;         // dernière position connue du joueur
        public double LastKnownT = -100;
        public double ReactAt;            // moment où il peut tirer après t'avoir vu
        public List<Vector3> Path;
        public int PathIdx;
        public Vector3 MoveDir;
        public double NextCallout, NextThink;
        public int PeekPhase;             // fake peek : 0 = non, 1 = sortie, 2 = retour
        public Vector3 PeekFrom, PeekDir;
        public double PeekUntil, NextRepath;
    }

    record struct Spot(Vector3 Pos);

    public bool Active { get; private set; }
    public ClearResult Result { get; private set; }
    public readonly List<(Vector3 Min, Vector3 Max)> Blocks = new();
    public readonly List<Bot> Bots = new();
    public int Alive => Bots.Count;
    public int Total { get; private set; }
    public bool LastHitHead { get; private set; }

    Node3D _mapRoot;
    readonly RandomNumberGenerator _rng = new();
    StandardMaterial3D _wallMat, _boxMat, _plantMat, _botMat, _botHurt, _visorMat, _flashMat, _gunMat, _gloveMat;
    CapsuleMesh _bodyMesh;
    SphereMesh _headMesh, _handMesh;
    BoxMesh _gunMesh, _magMesh;
    CylinderMesh _barrelMesh, _armMesh;

    // Cachettes possibles (pieds du bot), tirées au hasard à chaque partie.
    static Spot S(float x, float z, float y = 0) => new(new Vector3(x, y, z));

    // Les cachettes (Spots) et la map sont dans CombatMap.cs, généré depuis le plan.

    public override void _Ready()
    {
        _rng.Randomize();
        _wallMat = Mat(new Color(0.55f, 0.57f, 0.6f));
        _boxMat = Mat(new Color(0.62f, 0.5f, 0.36f));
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

        // Arme et mains, volontairement simples.
        _gunMat = Mat(new Color(0.11f, 0.11f, 0.12f));
        _gloveMat = Mat(new Color(0.3f, 0.26f, 0.24f));
        _gunMesh = new BoxMesh { Size = new Vector3(0.06f, 0.1f, 0.34f) };
        _magMesh = new BoxMesh { Size = new Vector3(0.04f, 0.12f, 0.06f) };
        _barrelMesh = new CylinderMesh { TopRadius = 0.014f, BottomRadius = 0.014f, Height = 0.09f, RadialSegments = 6, Rings = 1 };
        _handMesh = new SphereMesh { Radius = 0.045f, Height = 0.09f, RadialSegments = 8, Rings = 4 };
        _armMesh = new CylinderMesh { TopRadius = 0.04f, BottomRadius = 0.045f, Height = 1f, RadialSegments = 8, Rings = 1 };
    }

    MeshInstance3D Part(Node3D parent, Mesh mesh, Material mat, Vector3 pos)
    {
        var m = new MeshInstance3D { Mesh = mesh, MaterialOverride = mat, Position = pos };
        parent.AddChild(m);
        return m;
    }

    /// <summary>Bras : cylindre tendu de l'épaule a à la main b.</summary>
    void Limb(Node3D parent, Vector3 a, Vector3 b)
    {
        Vector3 d = b - a, up = d.Normalized();
        Vector3 x = up.Cross(Vector3.Forward);
        if (x.LengthSquared() < 1e-4f) x = up.Cross(Vector3.Right);
        x = x.Normalized();
        Vector3 z = x.Cross(up);
        parent.AddChild(new MeshInstance3D
        {
            Mesh = _armMesh,
            MaterialOverride = _gloveMat,
            Transform = new Transform3D(new Basis(x, up * d.Length(), z), (a + b) / 2f),
        });
    }

    /// <summary>Arme tenue à deux mains devant le torse (le bot regarde vers -Z).</summary>
    Node3D BuildRig()
    {
        var rig = new Node3D();
        Part(rig, _gunMesh, _gunMat, new Vector3(0.12f, 1.33f, -0.42f));
        Part(rig, _magMesh, _gunMat, new Vector3(0.12f, 1.23f, -0.46f));
        Part(rig, _barrelMesh, _gunMat, new Vector3(0.12f, 1.35f, -0.63f)).Rotation = new Vector3(Mathf.Pi / 2f, 0, 0);
        Vector3 rightHand = new(0.13f, 1.27f, -0.3f), leftHand = new(0.1f, 1.3f, -0.54f);
        Part(rig, _handMesh, _gloveMat, rightHand);
        Part(rig, _handMesh, _gloveMat, leftHand);
        Limb(rig, new Vector3(0.2f, 1.42f, -0.06f), rightHand);
        Limb(rig, new Vector3(-0.19f, 1.42f, -0.06f), leftHand);
        return rig;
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

    void Block(Vector3 min, Vector3 max, Material mat)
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
        Blocks.Add((min, max));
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

        BuildNav();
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
        // Au départ il tient l'angle vers l'entrée (le côté d'où tu arrives).
        Vector3 look = (PlayerSpawn - sp.Pos) with { Y = 0 };
        b.Yaw = Mathf.Atan2(-look.X, -look.Z);
        b.DefaultYaw = b.Yaw;
        b.NextThink = _rng.RandfRange(0f, 2f);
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
        b.Node.AddChild(b.Rig = BuildRig());
        b.PrevPos = b.Pos;
        b.Flash = new MeshInstance3D
        {
            Mesh = new SphereMesh { Radius = 0.07f, Height = 0.14f },
            MaterialOverride = _flashMat,
            Position = new Vector3(0.12f, 1.35f, -0.7f),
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
        if (!b.RushRolled && !los && flatDist < RushRange && b.Move == BotMove.Hold)
        {
            b.RushRolled = true;
            if (_rng.Randf() < Settings.I.BotRushChance) { b.Move = BotMove.Rush; b.Aware = true; }
        }
        if (b.Move == BotMove.Hold && faced) { b.Move = BotMove.Strafe; b.PeekPhase = 0; }
        if (b.Move == BotMove.Rush && flatDist < RushStop) b.Move = BotMove.Strafe;

        // En chemin (flanc, bruit, changement d'angle) : s'il te voit, il s'arrête net pour tirer,
        // ou se met en A-D si tu le regardes en face.
        bool travelling = b.Move is BotMove.Flank or BotMove.Investigate or BotMove.Reposition;
        if (travelling && sees)
        {
            b.Path = null;
            if (faced) b.Move = BotMove.Strafe;
            else { b.Move = BotMove.Hold; SetHome(b); return; }
        }
        else if (travelling)
        {
            float speed = b.Move == BotMove.Investigate ? s.WalkSpeed : s.RunSpeed;
            if (FollowPath(b, speed, dt)) Arrive(b);
            return;
        }

        // Perdu de vue depuis 1,5 s : il change d'angle ou se pose là où il est.
        if (b.Move == BotMove.Strafe)
        {
            if (sees) b.LostAt = -1;
            else if (b.LostAt < 0) b.LostAt = t;
            else if (t - b.LostAt > 1.5) { b.LostAt = -1; AfterDuel(b); return; }
        }
        if (b.Move != BotMove.Strafe && b.Move != BotMove.Rush) return;

        // Rush : il suit le chemin jusqu'à toi (il contourne murs et caisses).
        // Sans te voir il court droit sur le chemin ; en te voyant il se décale en plus en travers de ton viseur.
        Vector3 rushDir = toMe;
        if (b.Move == BotMove.Rush)
        {
            if (b.Path == null || t >= b.NextRepath)
            {
                b.Path = FindPath(b.Pos, Player.GlobalPosition);
                b.PathIdx = 0;
                b.NextRepath = t + 0.5;
            }
            if (!los) { FollowPath(b, s.RunSpeed, dt); return; }
            if (b.Path != null && b.PathIdx < b.Path.Count)
            {
                Vector3 wp = (b.Path[b.PathIdx] - b.Pos) with { Y = 0 };
                if (wp.Length() < 0.3f) b.PathIdx++;
                else rushDir = wp.Normalized();
            }
        }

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
            ? rushDir * (s.RunSpeed * 0.6f) + lateral * (s.RunSpeed * 0.8f)
            : lateral * s.RunSpeed;
        if (!TryMove(b, vel * dt))
        {
            b.StrafeDir = -b.StrafeDir;
        }
    }

    /// <summary>Accroupi : la tête et le haut du corps descendent (visuel et hitbox).</summary>
    void UpdateCrouch(Bot b, float dt)
    {
        float target = b.WantCrouch ? 1f : 0f;
        if (b.Crouch == target && b.CrouchShown == target) return;   // rien ne bouge : rien à recalculer
        b.Crouch = Mathf.MoveToward(b.Crouch, target, dt / CrouchTime);
        b.CrouchShown = b.Crouch;
        float drop = b.Drop;
        float full = (BodyY1 - BodyY0) + BodyRadius * 2f;
        float k = (full - drop) / full;
        b.Body.Scale = new Vector3(1, k, 1);
        b.Body.Position = new Vector3(0, (BodyY0 + BodyY1 - drop) / 2f, 0);
        b.Head.Position = new Vector3(0, HeadY - drop, 0);
        b.Visor.Position = new Vector3(0, HeadY + 0.02f - drop, -HeadRadius + 0.01f);
        b.Flash.Position = new Vector3(0.12f, 1.35f - drop, -0.7f);
        b.Rig.Position = new Vector3(0, -drop, 0);
    }

    public override void _Process(double delta)
    {
        if (!Active || Result != ClearResult.InProgress) return;
        bool live = Session.State == RunState.Running;
        double t = GameClock.T;
        float dt = (float)delta;
        var s = Settings.I;
        Vector3 eye = Player.Camera.GlobalPosition;
        if (live) HearSteps(t);

        foreach (var b in Bots)
        {
            Vector3 botEye = b.Pos + Vector3.Up * b.EyeY;
            Vector3 toPlayer = eye - botEye;
            float dist = toPlayer.Length();
            Vector3 dir = toPlayer / Mathf.Max(dist, 0.001f);

            // Vision : ligne de vue libre, et dans le champ de vision (ou très proche, ou déjà repéré).
            // Ligne de vue recalculée 120 fois par seconde au plus (au lieu de chaque image).
            if (!live) b.Los = false;
            else if (t >= b.NextLos)
            {
                b.Los = World.RaycastWorld(botEye, dir, out _) > dist - 0.3f;
                b.NextLos = t + 1.0 / 120.0;
            }
            bool los = b.Los;
            // Champ de vision d'environ 145° (ou tout près) : un bot qui regarde ailleurs peut se faire surprendre.
            Vector3 facing = new(-Mathf.Sin(b.Yaw), 0, -Mathf.Cos(b.Yaw));
            float cosA = new Vector3(dir.X, 0, dir.Z).Normalized().Dot(facing);
            bool sees = los && (cosA > 0.3f || dist < 5f);

            if (sees)
            {
                if (b.SeenAt < 0)
                {
                    // Pré-visé là où tu arrives : il réagit plus vite. Pris de côté : il lui faut le temps de se tourner.
                    b.SeenAt = t;
                    float reaction = s.EffBotReaction;
                    if (cosA > 0.97f) reaction *= 0.7f;
                    else if (cosA < 0.5f) reaction += 0.12f;
                    b.ReactAt = t + reaction;
                }
                Learn(b, Player.GlobalPosition, t, 0f);
                Callout(b, Player.GlobalPosition, t);
                b.Yaw = Mathf.Atan2(-toPlayer.X, -toPlayer.Z);

                if (t >= b.ReactAt && t >= b.NextShot)
                {
                    BotShoot(b, botEye, dir, dist);
                    // En courant il tire moins souvent qu'à l'arrêt.
                    bool running = b.Move != BotMove.Hold && !b.Stopped;
                    b.NextShot = t + (running ? 2.0 : 1.0) / Mathf.Max(0.5f, s.EffBotFireRate);
                }
            }
            else
            {
                b.SeenAt = -1;
                // Il vise là où il t'a vu ou entendu en dernier, sinon là où il va, sinon son angle de départ.
                float target = b.DefaultYaw;
                if (HasIntel(b, t))
                {
                    Vector3 d = (b.LastKnown - b.Pos) with { Y = 0 };
                    if (d.LengthSquared() > 0.01f) target = Mathf.Atan2(-d.X, -d.Z);
                }
                else if (b.Path != null && b.MoveDir != Vector3.Zero)
                    target = Mathf.Atan2(-b.MoveDir.X, -b.MoveDir.Z);
                b.Yaw = TurnToward(b.Yaw, target, s.BotTurnSpeed * dt);
            }

            if (s.BotsMove && live)
            {
                Think(b, sees, t);
                Vector3 flat = new(eye.X - b.Pos.X, 0, eye.Z - b.Pos.Z);
                float flatDist = flat.Length();
                MoveBot(b, sees, los, flatDist, flat / Mathf.Max(flatDist, 0.001f), eye, t, dt);
            }

            // Bots mobiles au repos : petits allers-retours sur le côté quand ils ne tirent pas.
            if (s.BotsMove && !sees && live && b.Move == BotMove.Hold && !UpdatePeek(b, t, dt))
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

            // Vitesse réelle : sert à la précision, et aux bruits de pas quand il court (marcher reste silencieux).
            float moved = ((b.Pos - b.PrevPos) with { Y = 0 }).Length();
            b.PrevPos = b.Pos;
            b.Speed = dt > 0 ? moved / dt : 0f;
            if (live && b.Speed > s.WalkSpeed + 0.2f && moved < 1f)
            {
                b.StepDist += moved;
                if (b.StepDist >= StepLength)
                {
                    b.StepDist = 0;
                    Sfx.PlayStepAt(b.Pos + Vector3.Up * 0.1f, 1f);
                }
            }
            else if (b.Speed < 0.5f) b.StepDist = 1.2f;   // le premier pas arrive vite quand il repart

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
        float p = s.EffBotAccuracy;
        if (Player.HorizontalSpeed > s.AccurateSpeed) p *= 0.6f;
        if (!Player.Grounded) p *= 0.6f;
        float headChance = s.EffBotHeadshot;
        if (b.Speed > s.AccurateSpeed)
        {
            // Il se déplace : comme toi, ses balles partent à côté et jamais à la tête.
            p *= MovingAccuracyMult;
            headChance = 0f;
        }
        else if (b.Move != BotMove.Hold && b.Stopped)
        {
            // Arrêt net (counter-strafe) : il vise la tête.
            p = Mathf.Min(0.95f, p * StopAccuracyMult);
            headChance = Mathf.Min(MaxStopHead, headChance * StopHeadMult);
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
