using Godot;

namespace AimTrainer;

/// <summary>
/// Joueur : visée à la souris (formule sensi * 0.07°/count) et déplacements avec contre-strafe.
/// La physique tourne à 128 Hz, la caméra est interpolée à chaque image pour rester fluide.
/// </summary>
public partial class Player : CharacterBody3D
{
    public Camera3D Camera { get; private set; }

    // Angle de visée "réel" en degrés (sans le recul visuel).
    public float Yaw;
    public float Pitch;

    // Recul appliqué uniquement à la caméra (x = droite, y = haut), en degrés.
    public Vector2 Punch;

    public bool Crouching { get; private set; }
    public bool Walking { get; private set; }
    public bool Grounded { get; private set; } = true;
    public float HorizontalSpeed => new Vector2(Velocity.X, Velocity.Z).Length();

    public Vector3 SpawnPoint = new(0, 0, 10);

    // Points de vie (mode Combat).
    public const int MaxHealth = 100;
    public int Health = MaxHealth;
    public double LastHurtT = -10;

    public void TakeDamage(int amount)
    {
        Health = Mathf.Max(0, Health - amount);
        LastHurtT = GameClock.T;
        Sfx.Play("hurt", Settings.I.VolumeHits, 0.05f);
    }

    // Fixés par l'arme : vitesse (arme lourde, zoom) et sensi en zoom.
    public float SpeedMult = 1f;
    public float SensMult = 1f;

    float _stepDist;

    // Mode "Mur tête" : le joueur ne peut pas bouger, il reste au point de départ.
    public bool Locked { get; private set; }

    const float StandEye = 1.6f;
    const float CrouchEye = 1.15f;
    const float Gravity = 15f;

    float _eye = StandEye;
    Vector3 _prevPos;
    Vector3 _currPos;

    public override void _Ready()
    {
        AddChild(new CollisionShape3D
        {
            Shape = new CapsuleShape3D { Radius = 0.35f, Height = 1.8f },
            Position = new Vector3(0, 0.9f, 0),
        });

        Camera = new Camera3D
        {
            TopLevel = true,
            KeepAspect = Camera3D.KeepAspectEnum.Width,
            Near = 0.03f,
            Far = 300f,
        };
        AddChild(Camera);
        Camera.MakeCurrent();

        Respawn();
    }

    public void Respawn()
    {
        GlobalPosition = SpawnPoint;
        Velocity = Vector3.Zero;
        Health = MaxHealth;
        Yaw = 0;
        Pitch = 0;
        _prevPos = _currPos = SpawnPoint;
    }

    public override void _Input(InputEvent e)
    {
        if (e is InputEventMouseMotion m && Input.MouseMode == Input.MouseModeEnum.Captured)
        {
            float k = Settings.I.Sensitivity * Settings.DegPerCount * SensMult;
            Vector2 d = m.ScreenRelative;
            Yaw -= d.X * k;
            Pitch = Mathf.Clamp(Pitch - d.Y * k, -89f, 89f);
            if (Yaw > 360f || Yaw < -360f)
                Yaw %= 360f;
        }
    }

    public override void _PhysicsProcess(double delta)
    {
        var s = Settings.I;
        float dt = (float)delta;

        bool lockNow = s.PlayerLocked;
        if (lockNow)
        {
            if (!Locked || GlobalPosition.DistanceSquaredTo(SpawnPoint) > 0.0001f)
                GlobalPosition = SpawnPoint;
            Locked = true;
            Velocity = Vector3.Zero;
            Walking = Crouching = false;
            Grounded = true;
            _prevPos = _currPos = SpawnPoint;
            return;
        }
        Locked = false;

        _prevPos = GlobalPosition;

        Vector2 input = Input.GetVector("left", "right", "forward", "back");
        float yaw = Mathf.DegToRad(Yaw);
        var forward = new Vector3(-Mathf.Sin(yaw), 0, -Mathf.Cos(yaw));
        var right = new Vector3(Mathf.Cos(yaw), 0, -Mathf.Sin(yaw));
        Vector3 wish = right * input.X - forward * input.Y;
        if (wish.LengthSquared() > 1f)
            wish = wish.Normalized();

        Walking = Input.IsActionPressed("walk");
        Crouching = Input.IsActionPressed("crouch");
        float maxSpeed = (Crouching ? s.CrouchSpeed : Walking ? s.WalkSpeed : s.RunSpeed) * SpeedMult;

        Vector3 vel = Velocity;
        var horiz = new Vector3(vel.X, 0, vel.Z);
        Vector3 target = wish * maxSpeed;
        bool onFloor = IsOnFloor();

        if (!onFloor)
        {
            horiz = horiz.MoveToward(target, s.AirAccel * dt);
        }
        else if (wish == Vector3.Zero || horiz.Dot(wish) < 0f)
        {
            // Freinage : constante + frottement (plus on va vite, plus on freine fort).
            bool counter = wish != Vector3.Zero;
            float a = counter ? s.CounterDecel : s.BrakeDecel;
            float b = counter ? s.CounterFriction : s.BrakeFriction;
            float sp = horiz.Length();
            float ns = Mathf.Max(0f, sp - (a + b * sp) * dt);
            horiz = sp > 1e-4f ? horiz * (ns / sp) : Vector3.Zero;
            // Contre-strafe terminé : on repart dans l'autre sens.
            if (counter && ns <= 0f)
                horiz = horiz.MoveToward(target, s.GroundAccel * dt);
        }
        else if (horiz.Length() > maxSpeed + 0.01f)
        {
            // Plus rapide que la vitesse permise (on vient de marcher / s'accroupir) : on ralentit.
            horiz = horiz.MoveToward(target, (s.BrakeDecel + s.BrakeFriction * horiz.Length()) * dt);
        }
        else
        {
            horiz = horiz.MoveToward(target, s.GroundAccel * dt);
        }

        if (onFloor)
        {
            vel.Y = 0;
            if (Input.IsActionJustPressed("jump"))
                vel.Y = s.JumpVelocity;
        }
        else
        {
            vel.Y -= Gravity * dt;
        }

        float fallSpeed = vel.Y;
        Velocity = new Vector3(horiz.X, vel.Y, horiz.Z);
        MoveAndSlide();
        bool wasGrounded = Grounded;
        Grounded = IsOnFloor();
        _currPos = GlobalPosition;

        // Sons : atterrissage et pas (la marche et l'accroupi restent silencieux).
        if (!wasGrounded && Grounded && fallSpeed < -2f)
            Sfx.Play("land", 0.7f, 0.05f);

        float hs = HorizontalSpeed;
        if (Grounded && !Walking && !Crouching && hs > s.WalkSpeed + 0.2f)
        {
            _stepDist += hs * dt;
            if (_stepDist >= 1.9f)
            {
                _stepDist = 0;
                if (s.Footsteps) Sfx.Play("step", 0.6f, 0.1f);
            }
        }
        else if (hs < 0.5f)
        {
            _stepDist = 1.2f; // le premier pas arrive vite quand on repart
        }
    }

    public override void _Process(double delta)
    {
        float targetEye = Crouching ? CrouchEye : StandEye;
        _eye = Mathf.MoveToward(_eye, targetEye, 6f * (float)delta);

        float f = (float)Engine.GetPhysicsInterpolationFraction();
        Vector3 pos = _prevPos.Lerp(_currPos, f);
        Camera.GlobalPosition = pos + Vector3.Up * _eye;
        Camera.GlobalRotation = new Vector3(
            Mathf.DegToRad(Pitch + Punch.Y),
            Mathf.DegToRad(Yaw - Punch.X),
            0);
    }

    /// <summary>Direction (vecteur unitaire) à partir d'angles en degrés.</summary>
    public static Vector3 DirFromAngles(float yawDeg, float pitchDeg)
    {
        float y = Mathf.DegToRad(yawDeg);
        float p = Mathf.DegToRad(pitchDeg);
        return new Vector3(
            -Mathf.Sin(y) * Mathf.Cos(p),
            Mathf.Sin(p),
            -Mathf.Cos(y) * Mathf.Cos(p));
    }
}
