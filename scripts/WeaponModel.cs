using Godot;

namespace AimTrainer;

/// <summary>
/// Arme vue à la première personne, construite avec des formes simples (design original).
/// Animations : recul, rechargement, sortie de l'arme, balancement pendant la course, flash au canon.
/// </summary>
public partial class WeaponModel : Node3D
{
    Node3D _gun;
    MeshInstance3D _flash;
    double _flashUntil;

    Vector3 _hipPos, _adsPos;
    float _kick;
    float _bobT;
    float _ads;

    static StandardMaterial3D _dark, _mid, _flashMat;

    // Taille de l'arme à l'écran (1 = taille réelle, plus petit = moins encombrant).
    const float ModelScale = 0.7f;

    public override void _Ready()
    {
        _dark ??= new StandardMaterial3D { AlbedoColor = new Color(0.11f, 0.12f, 0.14f), Roughness = 0.5f, Metallic = 0.4f };
        _mid ??= new StandardMaterial3D { AlbedoColor = new Color(0.27f, 0.28f, 0.31f), Roughness = 0.6f, Metallic = 0.2f };
        _flashMat ??= new StandardMaterial3D
        {
            AlbedoColor = new Color(1f, 0.85f, 0.5f),
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
        };
    }

    public void Build(WeaponDef def)
    {
        if (_gun != null) { _gun.QueueFree(); _gun = null; }
        _gun = new Node3D { Scale = Vector3.One * ModelScale };
        AddChild(_gun);

        var accent = new StandardMaterial3D
        {
            AlbedoColor = def.Accent,
            EmissionEnabled = true,
            Emission = def.Accent,
            EmissionEnergyMultiplier = 0.5f,
        };

        Vector3 muzzle;
        switch (def.Model)
        {
            case ModelKind.Pistol:
            case ModelKind.AutoPistol:
            case ModelKind.SuppressedPistol:
                Box(new(0.032f, 0.045f, 0.18f), new(0, 0.02f, -0.05f), _dark);
                Box(new(0.03f, 0.03f, 0.15f), new(0, -0.015f, -0.04f), _mid);
                Box(new(0.032f, 0.1f, 0.05f), new(0, -0.07f, 0.03f), _dark, new(-15, 0, 0));
                Box(new(0.034f, 0.008f, 0.18f), new(0, 0.045f, -0.05f), accent);
                muzzle = new(0, 0.02f, -0.15f);
                if (def.Model == ModelKind.AutoPistol)
                    Box(new(0.026f, 0.09f, 0.04f), new(0, -0.15f, 0.045f), accent, new(-15, 0, 0)); // chargeur long
                if (def.Model == ModelKind.SuppressedPistol)
                {
                    Cyl(0.017f, 0.13f, new(0, 0.02f, -0.2f), _mid);
                    muzzle = new(0, 0.02f, -0.27f);
                }
                _hipPos = new(0.13f, -0.13f, -0.32f);
                break;

            case ModelKind.Revolver:
                Cyl(0.014f, 0.18f, new(0, 0.02f, -0.15f), _dark);
                Cyl(0.032f, 0.05f, new(0, 0.005f, -0.03f), _mid);
                Box(new(0.03f, 0.05f, 0.1f), new(0, 0.01f, 0f), _dark);
                Box(new(0.034f, 0.1f, 0.045f), new(0, -0.06f, 0.05f), accent, new(-20, 0, 0));
                Box(new(0.01f, 0.02f, 0.02f), new(0, 0.04f, -0.22f), _mid);
                muzzle = new(0, 0.02f, -0.25f);
                _hipPos = new(0.13f, -0.13f, -0.32f);
                break;

            case ModelKind.Smg:
                Box(new(0.06f, 0.1f, 0.28f), new(0, 0, -0.02f), _dark);
                Cyl(0.012f, 0.12f, new(0, 0.01f, -0.22f), _mid);
                Box(new(0.035f, 0.2f, 0.045f), new(0, -0.13f, -0.06f), _mid);
                Box(new(0.04f, 0.11f, 0.05f), new(0, -0.09f, 0.08f), _dark, new(-15, 0, 0));
                Box(new(0.015f, 0.015f, 0.18f), new(0, 0, 0.2f), _mid);
                Box(new(0.062f, 0.02f, 0.2f), new(0, 0.03f, -0.02f), accent);
                Box(new(0.022f, 0.03f, 0.05f), new(0, 0.065f, 0.02f), _mid);
                muzzle = new(0, 0.01f, -0.29f);
                _hipPos = new(0.16f, -0.16f, -0.36f);
                break;

            case ModelKind.Shotgun:
                Box(new(0.07f, 0.09f, 0.32f), new(0, 0, -0.02f), _dark);
                Cyl(0.02f, 0.4f, new(0, 0.02f, -0.38f), _dark);
                Cyl(0.016f, 0.32f, new(0, -0.015f, -0.34f), _mid);   // tube
                Box(new(0.065f, 0.055f, 0.14f), new(0, -0.02f, -0.36f), accent); // pompe
                Box(new(0.04f, 0.11f, 0.05f), new(0, -0.1f, 0.08f), _dark, new(-20, 0, 0));
                Box(new(0.055f, 0.1f, 0.22f), new(0, -0.025f, 0.25f), _mid);
                muzzle = new(0, 0.02f, -0.6f);
                _hipPos = new(0.17f, -0.17f, -0.36f);
                break;

            case ModelKind.Rifle:
                Box(new(0.07f, 0.10f, 0.42f), new(0, 0, -0.05f), _dark);
                Box(new(0.06f, 0.07f, 0.22f), new(0, -0.005f, -0.36f), _mid);
                Cyl(0.012f, 0.2f, new(0, 0.01f, -0.55f), _dark);
                Box(new(0.045f, 0.15f, 0.07f), new(0, -0.12f, -0.12f), _mid, new(15, 0, 0));
                Box(new(0.04f, 0.11f, 0.05f), new(0, -0.1f, 0.06f), _dark, new(-20, 0, 0));
                Box(new(0.055f, 0.09f, 0.2f), new(0, -0.015f, 0.26f), _mid);
                Box(new(0.025f, 0.035f, 0.08f), new(0, 0.065f, -0.02f), accent);
                Box(new(0.072f, 0.015f, 0.12f), new(0, 0.02f, -0.3f), accent);
                muzzle = new(0, 0.01f, -0.66f);
                _hipPos = new(0.17f, -0.17f, -0.38f);
                break;

            case ModelKind.RifleSuppressed:
                Box(new(0.065f, 0.09f, 0.4f), new(0, 0, -0.04f), _mid);
                Box(new(0.06f, 0.065f, 0.26f), new(0, 0, -0.35f), _dark);
                Cyl(0.022f, 0.24f, new(0, 0.005f, -0.6f), _dark);
                Box(new(0.04f, 0.15f, 0.06f), new(0, -0.115f, -0.1f), _dark, new(5, 0, 0));
                Box(new(0.04f, 0.11f, 0.05f), new(0, -0.1f, 0.06f), _dark, new(-20, 0, 0));
                Box(new(0.04f, 0.07f, 0.2f), new(0, -0.01f, 0.25f), _dark);
                Box(new(0.025f, 0.035f, 0.08f), new(0, 0.06f, -0.02f), accent);
                Box(new(0.067f, 0.012f, 0.3f), new(0, -0.03f, -0.1f), accent);
                muzzle = new(0, 0.005f, -0.73f);
                _hipPos = new(0.17f, -0.17f, -0.38f);
                break;

            case ModelKind.MachineGun:
                Box(new(0.09f, 0.12f, 0.5f), new(0, 0, -0.05f), _dark);
                Cyl(0.02f, 0.4f, new(0, 0.01f, -0.5f), _dark);
                Box(new(0.075f, 0.07f, 0.2f), new(0, 0, -0.4f), _mid);
                Box(new(0.1f, 0.12f, 0.13f), new(0, -0.12f, -0.08f), accent); // boîte de munitions
                Box(new(0.02f, 0.04f, 0.14f), new(0, 0.09f, -0.12f), _mid);    // poignée de transport
                Box(new(0.045f, 0.11f, 0.05f), new(0, -0.11f, 0.1f), _dark, new(-20, 0, 0));
                Box(new(0.065f, 0.11f, 0.22f), new(0, -0.01f, 0.32f), _mid);
                muzzle = new(0, 0.01f, -0.72f);
                _hipPos = new(0.19f, -0.19f, -0.4f);
                break;

            default: // Sniper
                Box(new(0.07f, 0.1f, 0.5f), new(0, 0, -0.05f), _dark);
                Cyl(0.016f, 0.45f, new(0, 0.01f, -0.5f), _dark);
                Cyl(0.03f, 0.3f, new(0, 0.09f, -0.08f), _mid);
                Box(new(0.02f, 0.04f, 0.02f), new(0, 0.06f, -0.18f), _dark);
                Box(new(0.02f, 0.04f, 0.02f), new(0, 0.06f, 0.02f), _dark);
                Box(new(0.05f, 0.08f, 0.09f), new(0, -0.09f, -0.08f), _mid);
                Box(new(0.04f, 0.11f, 0.05f), new(0, -0.1f, 0.08f), _dark, new(-20, 0, 0));
                Box(new(0.06f, 0.12f, 0.25f), new(0, -0.02f, 0.3f), accent);
                muzzle = new(0, 0.01f, -0.74f);
                _hipPos = new(0.18f, -0.17f, -0.36f);
                break;
        }

        // Position en visée : la mire arrive au centre de l'écran.
        _hipPos = new Vector3(_hipPos.X * 0.95f, _hipPos.Y * 0.9f, _hipPos.Z * 0.85f);
        _adsPos = new Vector3(0, -0.085f * ModelScale, _hipPos.Z + 0.05f);

        _flash = new MeshInstance3D
        {
            Mesh = new SphereMesh { Radius = 0.035f, Height = 0.07f, RadialSegments = 8, Rings = 4 },
            MaterialOverride = _flashMat,
            Position = muzzle,
            Visible = false,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        };
        _gun.AddChild(_flash);
        _kick = 0;
        Position = _hipPos + new Vector3(0, -0.3f, 0);
        RotationDegrees = new Vector3(-40f, 0, 0);
    }

    void Box(Vector3 size, Vector3 pos, Material mat, Vector3? rotDeg = null)
    {
        _gun.AddChild(new MeshInstance3D
        {
            Mesh = new BoxMesh { Size = size },
            Position = pos,
            RotationDegrees = rotDeg ?? Vector3.Zero,
            MaterialOverride = mat,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        });
    }

    void Cyl(float radius, float length, Vector3 pos, Material mat)
    {
        _gun.AddChild(new MeshInstance3D
        {
            Mesh = new CylinderMesh { TopRadius = radius, BottomRadius = radius, Height = length, RadialSegments = 12 },
            Position = pos,
            RotationDegrees = new Vector3(90, 0, 0),
            MaterialOverride = mat,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        });
    }

    /// <summary>Position du bout du canon dans le monde (départ des traçantes).</summary>
    public Vector3 MuzzleGlobal => _flash != null && _flash.IsInsideTree() ? _flash.GlobalPosition : GlobalPosition;

    public void Kick(float strength)
    {
        _kick = Mathf.Min(_kick + strength, 2.5f);
        if (_flash != null)
        {
            _flash.Visible = true;
            _flash.RotationDegrees = new Vector3(0, 0, GD.Randf() * 360f);
            _flashUntil = GameClock.T + 0.035;
        }
    }

    /// <summary>Met à jour la pose de l'arme à chaque image.</summary>
    public void UpdatePose(float dt, float equip, float reload, bool ads, float speed, bool grounded)
    {
        if (_gun == null) return;
        if (_flash.Visible && GameClock.T >= _flashUntil) _flash.Visible = false;

        _kick = Mathf.Lerp(_kick, 0f, 1f - Mathf.Exp(-14f * dt));
        _ads = Mathf.MoveToward(_ads, ads ? 1f : 0f, dt * 7f);

        float run = grounded ? Mathf.Clamp(speed / 5.4f, 0, 1) : 0;
        _bobT += dt * (4f + speed * 1.6f);
        float bobAmp = run * (1f - _ads * 0.8f);

        float eq = 1f - Mathf.Ease(Mathf.Clamp(equip, 0, 1), 0.4f);
        float rl = Mathf.Sin(Mathf.Pi * Mathf.Clamp(reload, 0, 1));

        Vector3 pos = _hipPos.Lerp(_adsPos, _ads);
        pos += new Vector3(Mathf.Sin(_bobT) * 0.008f, -Mathf.Abs(Mathf.Cos(_bobT)) * 0.008f, 0) * bobAmp;
        pos += new Vector3(0, -0.3f * eq - 0.06f * rl, 0.04f * _kick);
        Position = pos;

        RotationDegrees = new Vector3(4f * _kick - 40f * eq - 25f * rl, 0, 20f * rl);
    }
}
