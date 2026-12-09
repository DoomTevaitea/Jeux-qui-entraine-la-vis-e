using Godot;
using System.Collections.Generic;

namespace AimTrainer;

/// <summary>
/// Gère l'arme équipée : arme principale (1) et secondaire (2), tir auto / semi-auto, plombs de pompe,
/// recul, imprécision, recharge (normale ou balle par balle), zoom, cadence progressive.
/// Le tir est un raycast instantané calculé mathématiquement : aucun coût physique.
/// </summary>
public partial class Weapon : Node3D
{
    public Player Player;
    public TargetManager Targets;
    public Main World;

    public WeaponDef Def { get; private set; }
    public int Slot { get; private set; }           // 0 = principale, 1 = secondaire
    public int Ammo => _ammo[Def.Type];
    public bool Reloading => _reloading;
    public int ZoomLevel { get; private set; }
    public bool Zoomed => ZoomLevel > 0;
    public bool Scoped => Zoomed && Def.ScopeOverlay;
    public float ZoomFactor => Zoomed ? Def.Zoom[ZoomLevel - 1] : 1f;

    public WeaponType ActiveType => Slot == 0 ? Settings.I.Primary : Settings.I.Secondary;

    public float ReloadProgress =>
        _reloading ? Mathf.Clamp((float)((GameClock.T - _reloadStart) / (_reloadEnd - _reloadStart)), 0, 1) : 0;
    public float EquipProgress =>
        Mathf.Clamp((float)((GameClock.T - _equipStart) / Mathf.Max(0.01, Def.EquipTime)), 0, 1);

    readonly Dictionary<WeaponType, int> _ammo = new();
    bool _reloading;
    double _reloadStart, _reloadEnd, _nextRoundT;
    double _equipStart;
    double _nextShot, _lastShot = -10;
    float _recoil;
    float _recoilAtStop = -1;
    float _zoomSmooth = 1f;
    bool _blockFire;

    WeaponModel _model;

    const int MaxImpacts = 300;
    readonly List<MeshInstance3D> _impacts = new();
    int _impactIdx;
    SphereMesh _impactMesh;
    StandardMaterial3D _impactMat, _impactRed;
    readonly RandomNumberGenerator _rng = new();

    // Traçantes : un trait fin du canon jusqu'au point d'impact, qui s'efface vite.
    class Tracer
    {
        public MeshInstance3D Mesh;
        public StandardMaterial3D Mat;
        public double Start;
    }
    const int MaxTracers = 64;
    readonly List<Tracer> _tracers = new();
    int _tracerIdx;
    BoxMesh _tracerMesh;

    public override void _Ready()
    {
        _rng.Randomize();
        _impactMesh = new SphereMesh { Radius = 0.025f, Height = 0.05f, RadialSegments = 8, Rings = 4 };
        _impactMat = new StandardMaterial3D
        {
            AlbedoColor = new Color(0.05f, 0.05f, 0.06f),
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
        };
        _impactRed = new StandardMaterial3D
        {
            AlbedoColor = new Color(1f, 0.1f, 0.12f),
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
        };
        _tracerMesh = new BoxMesh { Size = new Vector3(0.006f, 0.006f, 1f) };

        foreach (var d in WeaponDef.All)
            _ammo[d.Type] = d.MagSize;

        _model = new WeaponModel();
        Player.Camera.AddChild(_model);

        Equip(ActiveType, playSound: false);
    }

    void Equip(WeaponType type, bool playSound = true)
    {
        Def = WeaponDef.Get(type);
        _reloading = false;
        _recoil = 0;
        _recoilAtStop = -1;
        ZoomLevel = 0;
        _equipStart = GameClock.T;
        _model.Build(Def);
        if (playSound) Sfx.Play("equip", 0.8f);
    }

    public void BlockFireUntilRelease() => _blockFire = true;

    /// <summary>Choix depuis le menu B : un pistolet va en secondaire, le reste en principale.</summary>
    public void Select(WeaponType type)
    {
        var s = Settings.I;
        if (WeaponDef.Get(type).IsSecondary)
        {
            s.Secondary = type;
            Slot = 1;
        }
        else
        {
            s.Primary = type;
            Slot = 0;
        }
        Settings.Save();
    }

    Vector2 RecoilAt(float idx)
    {
        var p = Def.Pattern;
        if (idx <= 0) return Vector2.Zero;
        int last = p.Length - 1;
        if (idx >= last) return p[last];
        int i = (int)idx;
        return p[i].Lerp(p[i + 1], idx - i);
    }

    int _burstLeft;
    double _burstStart, _nextBurstShot;

    float CurrentFireRate()
    {
        if (Def.FireRateMax <= 0)
            return Zoomed && Def.ZoomFireRate > 0 ? Def.ZoomFireRate : Def.FireRate;
        float k = Mathf.Clamp(_recoil / Mathf.Max(1f, Def.SpinUpShots), 0, 1);
        return Mathf.Lerp(Def.FireRate, Def.FireRateMax, k);
    }

    public override void _Process(double delta)
    {
        var s = Settings.I;
        double t = GameClock.T;
        float dt = (float)delta;
        bool captured = Input.MouseMode == Input.MouseModeEnum.Captured;

        // Changement d'arme : 1 = principale, 2 = secondaire, molette = alterner.
        if (captured)
        {
            if (Input.IsActionJustPressed("weapon_1")) Slot = 0;
            if (Input.IsActionJustPressed("weapon_2")) Slot = 1;
            if (Input.IsActionJustPressed("next_weapon") || Input.IsActionJustPressed("prev_weapon")) Slot = 1 - Slot;
        }
        if (ActiveType != Def.Type)
            Equip(ActiveType);

        if (s.AmmoInfinite) { _ammo[Def.Type] = Def.MagSize; _reloading = false; }

        UpdateReload(t);
        ShotLog.RecordAim(t, Player.DirFromAngles(Player.Yaw, Player.Pitch));

        bool equipped = EquipProgress >= 1f;

        if (captured && Input.IsActionJustPressed("reload"))
            StartReload();

        if (captured && Input.IsActionJustPressed("zoom") && Def.Zoom.Length > 0 && !_reloading && equipped)
        {
            ZoomLevel = (ZoomLevel + 1) % (Def.Zoom.Length + 1);
            Sfx.Play("zoom", 0.7f);
        }

        if (_blockFire && !Input.IsActionPressed("fire"))
            _blockFire = false;

        // Pendant une recharge balle par balle, on peut tirer dès qu'il reste une balle.
        bool reloadBlocks = _reloading && !(Def.ReloadPerRound > 0 && _ammo[Def.Type] > 0);
        bool canFire = Session.CanPlay && captured && equipped && !reloadBlocks && !_blockFire;
        bool justPressed = captured && !_blockFire && Input.IsActionJustPressed("fire");

        if (justPressed && _ammo[Def.Type] == 0 && !_reloading && !s.AmmoInfinite)
        {
            Sfx.Play("empty", 0.8f);
            StartReload();
        }

        int burst = Zoomed ? Def.ZoomBurst : 0;
        if (burst <= 1) _burstLeft = 0;

        if (canFire)
        {
            if (burst > 1)
            {
                // Rafale en visée : N balles rapprochées, puis une pause (cadence moyenne = ZoomFireRate).
                if (_burstLeft == 0 && Input.IsActionPressed("fire") && t >= _nextShot)
                {
                    _burstLeft = burst;
                    _burstStart = t;
                    _nextBurstShot = t;
                }
                if (_burstLeft > 0 && t >= _nextBurstShot)
                {
                    if (Shoot(t))
                    {
                        _burstLeft--;
                        _nextBurstShot = t + 1.0 / Def.FireRate;
                        if (_burstLeft == 0) _nextShot = _burstStart + burst / Def.ZoomFireRate;
                    }
                    else _burstLeft = 0;
                }
            }
            else if (Def.Auto)
            {
                if (Input.IsActionPressed("fire"))
                {
                    double interval = 1.0 / CurrentFireRate();
                    if (t - _nextShot > interval) _nextShot = t;
                    int guard = 0;
                    while (t >= _nextShot && guard++ < 4)
                    {
                        if (!Shoot(t)) break;
                        _nextShot += 1.0 / CurrentFireRate();
                    }
                }
            }
            else if (justPressed && t >= _nextShot)
            {
                if (Shoot(t)) _nextShot = t + 1.0 / CurrentFireRate();
            }
        }

        // Récupération du recul.
        double baseInterval = 1.0 / Def.FireRate;
        if (t - _lastShot > Mathf.Min(baseInterval, 0.15) && _recoil > 0)
        {
            if (_recoilAtStop < 0) _recoilAtStop = _recoil;
            _recoil = Mathf.Max(0, _recoil - dt * _recoilAtStop / Mathf.Max(0.05f, Def.RecoilRecovery));
        }

        Vector2 punchTarget = RecoilAt(_recoil) * s.RecoilScale * s.ViewPunch;
        Player.Punch = Player.Punch.Lerp(punchTarget, 1f - Mathf.Exp(-40f * dt));

        // FOV, vitesse et sensibilité selon le zoom.
        _zoomSmooth = Mathf.Lerp(_zoomSmooth, ZoomFactor, 1f - Mathf.Exp(-30f * dt));
        float halfTan = Mathf.Tan(Mathf.DegToRad(s.Fov) / 2f) / _zoomSmooth;
        Player.Camera.Fov = Mathf.RadToDeg(2f * Mathf.Atan(halfTan));
        Player.SpeedMult = Def.SpeedMult * (Zoomed ? Def.ZoomSpeedMult : 1f);
        Player.SensMult = Zoomed ? s.ZoomSensMult / ZoomFactor : 1f;

        UpdateTracers(t);

        _model.Visible = s.ViewModelVisible && !Scoped;
        _model.UpdatePose(dt, EquipProgress, ReloadProgress, Zoomed && !Def.ScopeOverlay,
            Player.HorizontalSpeed, Player.Grounded);
    }

    void UpdateReload(double t)
    {
        if (!_reloading) return;

        if (Def.ReloadPerRound > 0)
        {
            while (_reloading && t >= _nextRoundT)
            {
                _ammo[Def.Type]++;
                Sfx.Play("magin", 0.5f, 0.05f);
                if (_ammo[Def.Type] >= Def.MagSize) _reloading = false;
                else _nextRoundT += Def.ReloadPerRound;
            }
        }
        else if (t >= _reloadEnd)
        {
            _reloading = false;
            _ammo[Def.Type] = Def.MagSize;
            Sfx.Play("magin", 0.8f);
        }
    }

    bool Shoot(double t)
    {
        var s = Settings.I;
        if (_reloading)
        {
            // Un tir interrompt une recharge balle par balle.
            if (Def.ReloadPerRound > 0 && _ammo[Def.Type] > 0) _reloading = false;
            else return false;
        }
        if (!s.AmmoInfinite)
        {
            if (_ammo[Def.Type] <= 0) { StartReload(); return false; }
            _ammo[Def.Type]--;
        }

        Stats.Begin();

        Vector2 rec = RecoilAt(_recoil) * s.RecoilScale;
        float spread = CurrentSpread();
        Vector3 origin = Player.Camera.GlobalPosition;
        int pellets = Mathf.Max(1, Def.Pellets);
        bool anyHit = false, killed = false;
        bool redDots = s.Mode == TargetMode.MurTete;
        Vector3 muzzle = _model.Visible
            ? _model.MuzzleGlobal
            : origin + Player.DirFromAngles(Player.Yaw, Player.Pitch - 6f) * 0.4f;

        Vector3 firstDir = Vector3.Zero;
        TargetManager.Target firstTarget = null;
        bool firstHit = false;
        for (int i = 0; i < pellets; i++)
        {
            Vector2 rnd = RandomInDisk() * spread;
            if (pellets > 1) rnd += RandomInDisk() * Def.PelletSpread * s.SpreadScale;

            Vector3 dir = Player.DirFromAngles(Player.Yaw - (rec.X + rnd.X), Player.Pitch + rec.Y + rnd.Y);
            float worldT = World.RaycastWorld(origin, dir, out Vector3 normal);
            var target = Targets.Raycast(origin, dir, out float targetT);
            var bot = World.Clear.Raycast(origin, dir, out float botT);
            if (i == 0)
            {
                // Boule visée par ce tir (touchée, sinon la plus proche) pour la carte des tirs.
                firstDir = dir;
                firstHit = target != null && targetT < worldT && !target.Human
                    && (bot == null || botT >= targetT);
                firstTarget = firstHit ? target : Targets.Closest(origin, dir);
            }

            if (bot != null && botT < worldT && (target == null || botT < targetT))
            {
                anyHit = true;
                killed |= World.Clear.Damage(bot, Def.Damage);
                if (s.Tracers) SpawnTracer(muzzle, origin + dir * botT, t);
            }
            else if (target != null && targetT < worldT)
            {
                anyHit = true;
                killed |= Targets.Damage(target, Def.Damage);
                if (s.Tracers) SpawnTracer(muzzle, origin + dir * targetT, t);
            }
            else if (worldT < float.MaxValue)
            {
                Vector3 hitPos = origin + dir * worldT;
                if (s.Tracers) SpawnTracer(muzzle, hitPos, t);
                // Mode Mur tête : point rouge là où la balle ratée a touché le mur.
                if (s.ShowImpacts || redDots)
                    AddImpact(hitPos + normal * 0.01f, redDots);
            }
        }

        Stats.Shots++;
        if (firstTarget != null && s.Mode != TargetMode.Combat)
            ShotLog.Add(origin, firstDir, firstTarget.Pos, s.TargetRadius, firstHit, t, _lastShot);
        float speed = Player.HorizontalSpeed;
        Stats.LastShotSpeed = speed;
        Stats.LastShotAccurate = speed <= s.AccurateSpeed && Player.Grounded;
        Stats.HasLastShot = true;

        Sfx.Play("shot_" + Def.Type, s.VolumeShots, 0.04f);
        _model.Kick(pellets > 1 ? 1.8f : Def.Auto ? 0.6f : 1.4f);

        if (anyHit)
        {
            Stats.Hits++;
            Stats.LastHitKill = killed;
            Stats.LastHitT = t;
            if (killed && s.StreakSounds)
                Sfx.PlayStreak(Stats.NextStreakSound(), s.VolumeHits);
            else if (killed)
                { if (s.HitSound) Sfx.Play("kill", s.VolumeHits); }
            else if (s.HitSound)
                Sfx.Play("hit", s.VolumeHits);
        }
        else
        {
            Stats.Streak = 0; // tir raté : la série repart au son 1
        }

        _recoil += 1f;
        _recoilAtStop = -1;
        _lastShot = t;

        if (!s.AmmoInfinite && _ammo[Def.Type] == 0)
            StartReload();
        return true;
    }

    public float CurrentSpread()
    {
        var s = Settings.I;
        float v = Player.HorizontalSpeed;
        float baseSpread = Def.FirstShotSpread;
        float spread = 0f;

        if (v > s.AccurateSpeed)
        {
            float range = Mathf.Max(0.01f, s.RunSpeed - s.AccurateSpeed);
            spread += Def.MoveSpreadMax * Mathf.Clamp((v - s.AccurateSpeed) / range, 0, 1);
        }
        if (!Player.Grounded)
            spread += Def.AirSpread;
        if (!Zoomed)
            spread += Def.UnzoomedSpread;

        // Les 3 premières balles restent propres, ensuite le spray s'ouvre.
        spread += Mathf.Min(Mathf.Max(0, _recoil - 2f) * Def.BloomPerShot, Def.BloomMax);

        // En visée : précision 1re balle de l'arme si connue, le reste réduit par ZoomSpreadMult.
        if (Zoomed)
        {
            spread *= Def.ZoomSpreadMult;
            baseSpread = Def.ZoomFirstShot >= 0 ? Def.ZoomFirstShot : baseSpread * Def.ZoomSpreadMult;
        }
        spread += baseSpread;
        if (Player.Crouching && Player.Grounded) spread *= s.CrouchSpreadMult;
        return spread * s.SpreadScale;
    }

    Vector2 RandomInDisk()
    {
        float r = Mathf.Sqrt(_rng.Randf());
        float a = _rng.Randf() * Mathf.Tau;
        return new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * r;
    }

    void StartReload()
    {
        int ammo = _ammo[Def.Type];
        if (_reloading || Settings.I.AmmoInfinite || ammo >= Def.MagSize) return;

        double t = GameClock.T;
        _reloading = true;
        ZoomLevel = 0;
        _reloadStart = t;

        if (Def.ReloadPerRound > 0)
        {
            _nextRoundT = t + Def.ReloadPerRound;
            _reloadEnd = t + Def.ReloadPerRound * (Def.MagSize - ammo);
        }
        else
        {
            bool oneMissing = Def.ReloadOneLeft > 0 && ammo == Def.MagSize - 1;
            _reloadEnd = t + (oneMissing ? Def.ReloadOneLeft : Def.ReloadTime);
        }
        Sfx.Play("magout", 0.8f);
    }

    public void SpawnTracer(Vector3 from, Vector3 to, double t)
    {
        // La traçante démarre un peu devant le canon pour ne pas faire un gros trait à l'écran.
        Vector3 toward = to - from;
        if (toward.Length() > 1f) from += toward.Normalized() * 0.6f;

        Vector3 d = to - from;
        float len = d.Length();
        if (len < 0.05f) return;

        Tracer tr;
        if (_tracers.Count < MaxTracers)
        {
            var mat = new StandardMaterial3D
            {
                AlbedoColor = new Color(1f, 0.9f, 0.55f, 0.9f),
                Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
                ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            };
            tr = new Tracer
            {
                Mat = mat,
                Mesh = new MeshInstance3D
                {
                    Mesh = _tracerMesh,
                    MaterialOverride = mat,
                    CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
                },
            };
            AddChild(tr.Mesh);
            _tracers.Add(tr);
        }
        else
        {
            tr = _tracers[_tracerIdx];
            _tracerIdx = (_tracerIdx + 1) % MaxTracers;
        }

        Vector3 dir = d / len;
        Vector3 up = Mathf.Abs(dir.Y) > 0.99f ? Vector3.Right : Vector3.Up;
        tr.Mesh.Position = (from + to) / 2f;
        tr.Mesh.Basis = Basis.LookingAt(dir, up);
        tr.Mesh.Scale = new Vector3(1f, 1f, len);
        tr.Mesh.Visible = true;
        tr.Start = t;
        tr.Mat.AlbedoColor = new Color(1f, 0.9f, 0.55f, 0.9f);
    }

    void UpdateTracers(double t)
    {
        float dur = Mathf.Max(0.01f, Settings.I.TracerTime);
        foreach (var tr in _tracers)
        {
            if (!tr.Mesh.Visible) continue;
            float k = (float)((t - tr.Start) / dur);
            if (k >= 1f) { tr.Mesh.Visible = false; continue; }
            tr.Mat.AlbedoColor = new Color(1f, 0.9f, 0.55f, 0.9f * (1f - k));
        }
    }

    void AddImpact(Vector3 pos, bool red = false)
    {
        MeshInstance3D m;
        if (_impacts.Count < MaxImpacts)
        {
            m = new MeshInstance3D
            {
                Mesh = _impactMesh,
                MaterialOverride = _impactMat,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            };
            AddChild(m);
            _impacts.Add(m);
        }
        else
        {
            m = _impacts[_impactIdx];
            _impactIdx = (_impactIdx + 1) % MaxImpacts;
        }
        m.Position = pos;
        m.MaterialOverride = red ? _impactRed : _impactMat;
        m.Scale = Vector3.One * (red ? 1.6f : 1f);
    }

    public void ResetState()
    {
        foreach (var d in WeaponDef.All)
            _ammo[d.Type] = d.MagSize;
        _reloading = false;
        _recoil = 0;
        _recoilAtStop = -1;
        ZoomLevel = 0;
        foreach (var m in _impacts) m.QueueFree();
        _impacts.Clear();
        _impactIdx = 0;
    }
}
