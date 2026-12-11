using Godot;

namespace AimTrainer;

/// <summary>
/// Fusil laser des modes de tracking (et du tracking de "Trouver ma sensi") : un rayon continu qui part
/// exactement du centre de l'écran, sans recul, sans imprécision et sans cadence de tir.
/// Seule compte la qualité du suivi : la précision = part du temps de tir passée sur la cible.
/// Une "balle" de vie d'une boule = 0,1 s de laser dessus.
/// </summary>
public partial class Weapon
{
    const double LaserTick = 1.0 / 64.0;      // mesure 64 fois par seconde, quelle que soit la fréquence d'image
    const float LaserTicksPerHp = 6.4f;       // 0,1 s de laser = 1 point de vie
    static readonly Color LaserColor = new(0.35f, 1f, 0.85f);

    double _laserAcc;
    float _laserDmg;
    TargetManager.Target _laserTarget;
    MeshInstance3D _beam, _beamDot;
    StandardMaterial3D _beamMat;

    /// <summary>Le laser remplace l'arme dans les modes de tracking.</summary>
    public static bool LaserMode => Settings.I.Mode == TargetMode.Mobile;

    void BuildLaser()
    {
        _beamMat = new StandardMaterial3D
        {
            AlbedoColor = new Color(LaserColor, 0.85f),
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
        };
        _beam = new MeshInstance3D
        {
            // Fin près de l'écran, un peu plus large au bout : un trait fin, pas une grosse barre devant les yeux.
            Mesh = new CylinderMesh { TopRadius = 0.006f, BottomRadius = 0.0012f, Height = 1f, RadialSegments = 6, Rings = 1 },
            MaterialOverride = _beamMat,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            TopLevel = true,
            Visible = false,
        };
        AddChild(_beam);
        _beamDot = new MeshInstance3D
        {
            Mesh = new SphereMesh { Radius = 0.03f, Height = 0.06f, RadialSegments = 8, Rings = 4 },
            MaterialOverride = _beamMat,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            TopLevel = true,
            Visible = false,
        };
        AddChild(_beamDot);
    }

    /// <summary>Laser tenu : mesures à 64 Hz, dégâts au temps passé sur la cible.</summary>
    void UpdateLaser(double t, float dt, bool firing)
    {
        if (_beam == null) BuildLaser();
        if (!firing)
        {
            _beam.Visible = _beamDot.Visible = false;
            _laserAcc = 0;
            return;
        }

        var s = Settings.I;
        Vector3 origin = Player.Camera.GlobalPosition;
        Vector3 dir = Player.DirFromAngles(Player.Yaw, Player.Pitch);
        _laserAcc += dt;
        int guard = 0;
        while (_laserAcc >= LaserTick && guard++ < 16)
        {
            _laserAcc -= LaserTick;
            Stats.Begin();
            Stats.Shots++;
            float worldT = World.RaycastWorld(origin, dir, out _);
            var target = Targets.Raycast(origin, dir, out float targetT);
            if (target == null || targetT >= worldT)
            {
                _laserTarget = null;
                _laserDmg = 0;
                continue;
            }

            Stats.Hits++;
            Stats.LastHitT = t;
            if (target != _laserTarget) { _laserTarget = target; _laserDmg = 0; }
            _laserDmg += 1f / LaserTicksPerHp;
            if (_laserDmg < 1f) continue;
            _laserDmg -= 1f;
            if (!Targets.Damage(target, 1)) continue;

            // Boule détruite.
            _laserTarget = null;
            _laserDmg = 0;
            Stats.LastHitKill = true;
            if (s.StreakSounds) Sfx.PlayStreak(Stats.NextStreakSound(), s.VolumeHits);
            else if (s.HitSound) Sfx.Play("kill", s.VolumeHits);
        }

        // Rayon visible : d'un peu en bas à droite de l'écran jusqu'au point visé.
        float hitT = Mathf.Min(World.RaycastWorld(origin, dir, out _), 200f);
        var tg = Targets.Raycast(origin, dir, out float tgT);
        if (tg != null && tgT < hitT) hitT = tgT;
        Vector3 end = origin + dir * hitT;
        Basis cam = Player.Camera.GlobalBasis;
        Vector3 start = origin + cam.X * 0.12f - cam.Y * 0.1f - cam.Z * 0.6f;
        Vector3 d = end - start, up = d.Normalized();
        Vector3 x = up.Cross(Vector3.Up);
        if (x.LengthSquared() < 1e-4f) x = up.Cross(Vector3.Right);
        x = x.Normalized();
        _beam.GlobalTransform = new Transform3D(new Basis(x, up * d.Length(), x.Cross(up)), (start + end) / 2f);
        _beamDot.GlobalPosition = end - dir * 0.02f;
        _beamMat.AlbedoColor = new Color(tg != null && tgT <= hitT ? new Color(1f, 0.95f, 0.4f) : LaserColor, 0.85f);
        _beam.Visible = _beamDot.Visible = true;
    }
}
