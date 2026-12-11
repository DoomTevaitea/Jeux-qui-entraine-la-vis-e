using System.Linq;
﻿using Godot;

namespace AimTrainer;

/// <summary>
/// Point d'entrée : construit la salle, le joueur, les cibles, l'arme, le HUD et le menu.
/// </summary>
public partial class Main : Node3D
{
    public static readonly Vector3 RoomMin = new(-30, 0, -45);
    public static readonly Vector3 RoomMax = new(30, 12, 15);

    Player _player;
    TargetManager _targets;
    Weapon _weapon;
    Hud _hud;
    Menu _menu;
    BuyMenu _buy;
    EndScreen _end;
    SensiScreen _sensi;
    public ClearMode Clear { get; private set; }
    MainMenu _main;

    const string GridShader = @"
shader_type spatial;
render_mode specular_disabled;
uniform vec3 base_color : source_color = vec3(0.32, 0.34, 0.38);
uniform vec3 line_color : source_color = vec3(0.24, 0.26, 0.29);
uniform vec3 major_color : source_color = vec3(0.45, 0.70, 0.80);
varying vec3 wpos;
varying vec3 wnorm;

void vertex() {
    wpos = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
    wnorm = normalize((MODEL_MATRIX * vec4(NORMAL, 0.0)).xyz);
}

float grid(vec3 p, vec3 n, float size, float width) {
    vec3 q = p / size;
    vec3 g = abs(fract(q - 0.5) - 0.5) / fwidth(q);
    vec3 a = abs(n);
    float lx = a.x > 0.5 ? 1e5 : g.x;
    float ly = a.y > 0.5 ? 1e5 : g.y;
    float lz = a.z > 0.5 ? 1e5 : g.z;
    return 1.0 - clamp(min(min(lx, ly), lz) / width, 0.0, 1.0);
}

void fragment() {
    float minor = grid(wpos, wnorm, 1.0, 1.0);
    float major = grid(wpos, wnorm, 5.0, 1.5);
    vec3 c = mix(base_color, line_color, minor);
    c = mix(c, major_color, major * 0.6);
    ALBEDO = c;
}
";

    public override void _Ready()
    {
        ProcessMode = ProcessModeEnum.Always;
        Settings.Load();
        SetupInput();
        BuildWorld();

        AddChild(new Sfx { Name = "Sfx", ProcessMode = ProcessModeEnum.Always });
        AddChild(new Music { Name = "Music", ProcessMode = ProcessModeEnum.Always });

        _player = new Player { Name = "Player", ProcessMode = ProcessModeEnum.Pausable };
        AddChild(_player);

        _targets = new TargetManager { Name = "Targets", Player = _player, World = this, ProcessMode = ProcessModeEnum.Pausable };
        AddChild(_targets);

        _weapon = new Weapon { Name = "Weapon", Player = _player, Targets = _targets, World = this, ProcessMode = ProcessModeEnum.Pausable };
        AddChild(_weapon);

        Clear = new ClearMode { Name = "Combat", Player = _player, World = this, Weapon = _weapon, ProcessMode = ProcessModeEnum.Pausable };
        AddChild(Clear);

        _hud = new Hud { Name = "Hud", Player = _player, Weapon = _weapon, ProcessMode = ProcessModeEnum.Pausable };
        AddChild(_hud);

        _menu = new Menu { Name = "Menu", ProcessMode = ProcessModeEnum.Always };
        _menu.SettingsChanged += ApplySettings;
        _menu.ResumeRequested += CloseMenu;
        _menu.ResetStatsRequested += () =>
        {
            if (_main.Visible) { CloseMenu(); return; }
            _menu.Visible = false;
            StartRun();
        };
        _menu.MainMenuRequested += () => { _menu.Visible = false; ShowMainMenu(); };
        _menu.QuitRequested += () => GetTree().Quit();
        AddChild(_menu);
        _menu.Visible = false;

        _buy = new BuyMenu { Name = "BuyMenu", ProcessMode = ProcessModeEnum.Always };
        _buy.WeaponSelected += type =>
        {
            _weapon.Select(type);
            CloseBuy();
        };
        AddChild(_buy);
        _buy.Visible = false;

        _end = new EndScreen { Name = "EndScreen", ProcessMode = ProcessModeEnum.Always };
        _end.RestartRequested += StartRun;
        _end.SettingsRequested += OpenMenu;
        _end.MainMenuRequested += ShowMainMenu;
        AddChild(_end);
        _end.Visible = false;

        _main = new MainMenu { Name = "MainMenu", ProcessMode = ProcessModeEnum.Always };
        _main.ScenarioChosen += StartScenario;
        _main.SettingsRequested += OpenMenu;
        _main.SensiRequested += () => { _main.Visible = false; _sensi.ShowIntro(); };
        _main.QuitRequested += () => GetTree().Quit();
        AddChild(_main);

        _sensi = new SensiScreen { Name = "Sensi", ProcessMode = ProcessModeEnum.Always };
        _sensi.StartRequested += StartSensi;
        _sensi.BackRequested += ShowMainMenu;
        AddChild(_sensi);
        _sensi.Visible = false;

        Input.UseAccumulatedInput = false;
        ApplySettings();
        ShowMainMenu();
    }

    static void AddKey(string action, Key key)
    {
        if (!InputMap.HasAction(action)) InputMap.AddAction(action);
        // Touches physiques : sur un clavier AZERTY, "W A S D" devient automatiquement "Z Q S D".
        InputMap.ActionAddEvent(action, new InputEventKey { PhysicalKeycode = key });
    }

    static void SetupInput()
    {
        AddKey("forward", Key.W);
        AddKey("left", Key.A);
        AddKey("back", Key.S);
        AddKey("right", Key.D);
        AddKey("jump", Key.Space);
        AddKey("walk", Key.Shift);
        AddKey("crouch", Key.Ctrl);

        AddKey("weapon_1", Key.Key1);
        AddKey("weapon_2", Key.Key2);

        AddMouse("fire", MouseButton.Left);
        AddMouse("zoom", MouseButton.Right);
        AddMouse("next_weapon", MouseButton.WheelDown);
        AddMouse("prev_weapon", MouseButton.WheelUp);
    }

    static void AddMouse(string action, MouseButton button)
    {
        if (!InputMap.HasAction(action)) InputMap.AddAction(action);
        InputMap.ActionAddEvent(action, new InputEventMouseButton { ButtonIndex = button });
    }

    void BuildWorld()
    {
        var env = new Godot.Environment
        {
            BackgroundMode = Godot.Environment.BGMode.Color,
            BackgroundColor = new Color(0.08f, 0.09f, 0.11f),
            AmbientLightSource = Godot.Environment.AmbientSource.Color,
            AmbientLightColor = new Color(0.85f, 0.87f, 0.9f),
            AmbientLightEnergy = 0.55f,
            TonemapMode = Godot.Environment.ToneMapper.Linear,
        };
        AddChild(new WorldEnvironment { Environment = env });

        var sun = new DirectionalLight3D { ShadowEnabled = false, LightEnergy = 0.8f };
        sun.RotationDegrees = new Vector3(-55, 30, 0);
        AddChild(sun);

        var shader = new Shader { Code = GridShader };
        var floorMat = new ShaderMaterial { Shader = shader };
        floorMat.SetShaderParameter("base_color", new Color(0.26f, 0.27f, 0.30f));
        var wallMat = new ShaderMaterial { Shader = shader };

        Vector3 size = RoomMax - RoomMin;
        Vector3 c = (RoomMin + RoomMax) / 2f;
        const float th = 1f;

        AddBlock(new Vector3(c.X, RoomMin.Y - th / 2, c.Z), new Vector3(size.X + 2 * th, th, size.Z + 2 * th), floorMat);
        AddBlock(new Vector3(c.X, RoomMax.Y + th / 2, c.Z), new Vector3(size.X + 2 * th, th, size.Z + 2 * th), wallMat);
        AddBlock(new Vector3(RoomMin.X - th / 2, c.Y, c.Z), new Vector3(th, size.Y, size.Z), wallMat);
        AddBlock(new Vector3(RoomMax.X + th / 2, c.Y, c.Z), new Vector3(th, size.Y, size.Z), wallMat);
        AddBlock(new Vector3(c.X, c.Y, RoomMin.Z - th / 2), new Vector3(size.X + 2 * th, size.Y, th), wallMat);
        AddBlock(new Vector3(c.X, c.Y, RoomMax.Z + th / 2), new Vector3(size.X + 2 * th, size.Y, th), wallMat);
    }

    void AddBlock(Vector3 center, Vector3 size, Material mat)
    {
        var body = new StaticBody3D { Position = center };
        body.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = size } });
        body.AddChild(new MeshInstance3D
        {
            Mesh = new BoxMesh { Size = size },
            MaterialOverride = mat,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        });
        AddChild(body);
    }

    public void ApplySettings()
    {
        var s = Settings.I;
        Engine.MaxFps = s.MaxFps;
        DisplayServer.WindowSetVsyncMode(s.VSync ? DisplayServer.VSyncMode.Enabled : DisplayServer.VSyncMode.Disabled);

        var wanted = s.FullScreen ? DisplayServer.WindowMode.ExclusiveFullscreen : DisplayServer.WindowMode.Maximized;
        if (DisplayServer.WindowGetMode() != wanted)
            DisplayServer.WindowSetMode(wanted);

        _hud.Refresh();
    }

    public override void _Input(InputEvent e)
    {
        if (e is InputEventKey k && k.Pressed && !k.Echo)
        {
            // Écran "Trouver ma sensi" : Échap = retour au menu principal.
            if (_sensi.Visible)
            {
                if (k.Keycode == Key.Escape) ShowMainMenu();
                GetViewport().SetInputAsHandled();
                return;
            }
            // Touche B (position physique, identique en AZERTY) : menu des armes.
            if (k.PhysicalKeycode == Key.B && !_menu.Visible && !_main.Visible && Session.State != RunState.Finished)
            {
                if (_buy.Visible) CloseBuy();
                else OpenBuy();
                GetViewport().SetInputAsHandled();
                return;
            }
            // Page d'un mode dans le menu principal : Échap = retour, Entrée = jouer.
            if (_main.Visible && _main.InDetail && !_menu.Visible)
            {
                if (k.Keycode == Key.Escape) { _main.Back(); GetViewport().SetInputAsHandled(); return; }
                if (k.Keycode == Key.Enter || k.Keycode == Key.KpEnter) { _main.PlayDetail(); GetViewport().SetInputAsHandled(); return; }
            }
            if (k.Keycode == Key.Escape)
            {
                if (_buy.Visible) CloseBuy();
                else if (_menu.Visible) CloseMenu();
                else OpenMenu();
                GetViewport().SetInputAsHandled();
                return;
            }
            // F1 à F5 : changer de mode et relancer une partie.
            if (!_menu.Visible && !_buy.Visible && k.Keycode >= Key.F1 && k.Keycode <= Key.F5)
            {
                _main.Visible = false;
                Scenarios.Current = null;
                SensiFinder.Cancel();
                Settings.I.Mode = (TargetMode)(k.Keycode - Key.F1);
                Settings.Save();
                StartRun();
                GetViewport().SetInputAsHandled();
                return;
            }
            // Retour arrière (ou Entrée sur l'écran de fin) : rejouer.
            bool enterOnEnd = Session.State == RunState.Finished
                              && (k.Keycode == Key.Enter || k.Keycode == Key.KpEnter);
            if (!_menu.Visible && !_buy.Visible && !_main.Visible && (k.Keycode == Key.Backspace || enterOnEnd))
            {
                StartRun();
                GetViewport().SetInputAsHandled();
                return;
            }
        }

        // Clic dans la fenêtre après un alt-tab : on recapture la souris sans tirer.
        if (e is InputEventMouseButton mb && mb.Pressed && !_menu.Visible && !_buy.Visible
            && !_main.Visible && !_sensi.Visible && Session.State != RunState.Finished
            && Input.MouseMode != Input.MouseModeEnum.Captured)
        {
            Input.MouseMode = Input.MouseModeEnum.Captured;
            GetViewport().SetInputAsHandled();
        }
    }

    public override void _Notification(int what)
    {
        if (what == NotificationApplicationFocusOut && _menu != null)
        {
            // En partie : on ouvre le menu (le jeu se met en pause).
            if (!_menu.Visible && !_main.Visible && !_sensi.Visible && Session.State != RunState.Finished)
            {
                if (_buy.Visible) CloseBuy();
                OpenMenu();
            }
            // Partout : plus aucun son tant que la fenêtre n'est pas au premier plan.
            Music.SetBackground(true);
            AudioServer.SetBusMute(0, true);
        }
        else if (what == NotificationApplicationFocusIn && _menu != null)
        {
            Music.SetBackground(false);
            AudioServer.SetBusMute(0, false);
        }
    }

    void OpenBuy()
    {
        _buy.Refresh();
        _buy.Visible = true;
        GetTree().Paused = true;
        Input.MouseMode = Input.MouseModeEnum.Visible;
        if (Session.State != RunState.Countdown) Music.Play("menu");
    }

    void CloseBuy()
    {
        _buy.Visible = false;
        _weapon.BlockFireUntilRelease();
        GetTree().Paused = false;
        Input.MouseMode = Input.MouseModeEnum.Captured;
        if (Music.IsPlaying("menu")) Music.FadeOut();
    }

    public override void _Process(double delta)
    {
        if (GetTree().Paused) return;

        GameClock.T += delta;
        var s = Settings.I;

        switch (Session.State)
        {
            case RunState.Free:
                if (Stats.Started) Stats.ActiveTime += delta;
                break;

            case RunState.Countdown:
                if (GameClock.T >= Session.CountdownEnd)
                {
                    Session.State = RunState.Running;
                    Stats.Started = true;
                    Stats.LastKillT = GameClock.T;
                    Music.FadeOut(1.5f);
                }
                break;

            case RunState.Running when s.Mode == TargetMode.Combat:
                Stats.ActiveTime += delta;
                if (Clear.Result != ClearResult.InProgress)
                {
                    // Bonus de victoire : plus tu nettoies vite, plus il est gros.
                    int bonus = Clear.Result == ClearResult.Win ? Mathf.Max(0, (int)((240 - Stats.ActiveTime) * 25)) : 0;
                    Session.Finish(bonus);
                    ShowEndScreen();
                }
                break;

            case RunState.Running:
                Stats.ActiveTime += delta;
                float duration = SensiFinder.Active ? SensiFinder.Duration : s.RunDuration;
                if (Stats.ActiveTime >= duration)
                {
                    Stats.ActiveTime = duration;
                    if (SensiFinder.Active)
                    {
                        SensiStepDone();
                        break;
                    }
                    Session.Finish();
                    ShowEndScreen();
                }
                break;
        }
    }

    // ---------- Déroulé d'une partie ----------

    /// <summary>Remet tout à zéro et lance le compte à rebours (ou le mode libre si durée = 0).</summary>
    void StartRun()
    {
        _end.Visible = false;
        ResetSession();

        bool combat = Settings.I.Mode == TargetMode.Combat;
        if (SensiFinder.Active || combat || (Settings.I.RunDuration > 0 && !Settings.I.Untimed))
        {
            Session.State = RunState.Countdown;
            Session.CountdownEnd = GameClock.T + Session.CountdownTime;
            // "Trouver ma sensi" : musique seulement avant le premier test, pas entre chaque manche.
            if (!SensiFinder.Active || (SensiFinder.TestNumber == 1 && !SensiFinder.Tracking))
                Music.Play("chargement", 0f);
        }
        else
        {
            Session.State = RunState.Free;
            Music.FadeOut();
        }

        if (!_menu.Visible && !_buy.Visible)
        {
            GetTree().Paused = false;
            Input.MouseMode = Input.MouseModeEnum.Captured;
            _weapon.BlockFireUntilRelease();
        }
    }

    /// <summary>Retour au menu principal : partie arrêtée, jeu en pause, musique du menu.</summary>
    void ShowMainMenu()
    {
        SensiFinder.Cancel();
        _sensi.Visible = false;
        _end.Visible = false;
        _buy.Visible = false;
        _menu.Visible = false;
        ResetSession();
        Session.State = RunState.Free;
        _main.Refresh();
        _main.Visible = true;
        GetTree().Paused = true;
        Input.MouseMode = Input.MouseModeEnum.Visible;
        Music.Play("menu");
    }

    /// <summary>Lance un sous-mode choisi dans le menu principal.</summary>
    void StartScenario(ScenarioDef sc)
    {
        Scenarios.Current = sc;
        sc.Apply(Settings.I);
        if (!sc.Untimed && Settings.I.RunDuration <= 0) Settings.I.RunDuration = 60f;
        _main.Visible = false;
        Music.FadeOut(4f);
        StartRun();
    }

    // ---------- Trouver ma sensi ----------

    void StartSensi()
    {
        _sensi.Visible = false;
        _main.Visible = false;
        _end.Visible = false;
        Scenarios.Current = null;
        SensiFinder.Begin(Settings.I.Sensitivity);
        SensiFinder.ApplyStep(Settings.I);
        Music.FadeOut(2f);
        StartRun();
    }

    /// <summary>Fin d'une étape du test : étape suivante, ou écran de résultat.</summary>
    void SensiStepDone()
    {
        if (SensiFinder.StepDone())
        {
            SensiFinder.ApplyStep(Settings.I);
            StartRun();
            return;
        }
        Session.State = RunState.Finished;
        _targets.ClearAll();
        _sensi.ShowResult();
        GetTree().Paused = true;
        Input.MouseMode = Input.MouseModeEnum.Visible;
        Music.Play("stats1", 2f);
    }

    void ShowEndScreen()
    {
        if (Settings.I.Mode == TargetMode.Combat)
            _end.Show(_weapon.Def.Name, Clear.Result, Clear.Alive, Clear.Total);
        else
            _end.Show(_weapon.Def.Name);
        _end.Visible = true;
        GetTree().Paused = true;
        Input.MouseMode = Input.MouseModeEnum.Visible;
        Music.Play(Session.NewRecord ? "stats2" : "stats1", 2f);
    }

    TargetMode _modeAtMenuOpen;
    float _durationAtMenuOpen;

    void OpenMenu()
    {
        _modeAtMenuOpen = Settings.I.Mode;
        _durationAtMenuOpen = Settings.I.RunDuration;
        _menu.Visible = true;
        _menu.Rebuild();
        GetTree().Paused = true;
        Input.MouseMode = Input.MouseModeEnum.Visible;
        Music.Play("menu");
    }

    void CloseMenu()
    {
        GetViewport().GuiReleaseFocus();
        _menu.Visible = false;
        var s = Settings.I;

        if (_main.Visible)
        {
            // Réglages ouverts depuis le menu principal : on y retourne.
            _main.Refresh();
            return;
        }

        // Mode changé à la main : on n'est plus dans un sous-mode du menu.
        if (s.Mode != _modeAtMenuOpen) Scenarios.Current = null;

        // Mode ou durée changés, ou compte à rebours interrompu : on relance une partie propre.
        bool changed = s.Mode != _modeAtMenuOpen || !Mathf.IsEqualApprox(s.RunDuration, _durationAtMenuOpen);

        // "Trouver ma sensi" : changer le mode, la durée ou la sensi en plein test l'abandonne.
        if (SensiFinder.Active && (changed || !Mathf.IsEqualApprox(s.Sensitivity, SensiFinder.BaseSens)))
        {
            ShowMainMenu();
            return;
        }
        if (changed || Session.State == RunState.Countdown)
        {
            StartRun();
            return;
        }

        if (Session.State == RunState.Finished)
        {
            // Retour à l'écran de fin.
            Music.Play(Session.NewRecord ? "stats2" : "stats1");
            return;
        }

        Music.FadeOut();
        _weapon.BlockFireUntilRelease();
        GetTree().Paused = false;
        Input.MouseMode = Input.MouseModeEnum.Captured;
    }

    void ResetSession()
    {
        bool combat = Settings.I.Mode == TargetMode.Combat;
        Clear.SetActive(combat);
        if (combat)
        {
            _player.SpawnPoint = ClearMode.PlayerSpawn;
            _player.Respawn();
        }
        Clear.Reset();
        _targets.ResetSituation();
        Stats.Reset();
        _targets.ClearAll();
        _weapon.ResetState();
    }

    // ---------- Collisions des tirs (calcul pur, sans moteur physique) ----------

    public float RaycastWorld(Vector3 o, Vector3 d, out Vector3 normal)
    {
        float best = float.MaxValue;
        normal = Vector3.Zero;

        // Sortie de la salle (on est toujours à l'intérieur).
        for (int i = 0; i < 3; i++)
        {
            float dv = d[i];
            if (Mathf.Abs(dv) < 1e-8f) continue;
            float bound = dv > 0 ? RoomMax[i] : RoomMin[i];
            float t = (bound - o[i]) / dv;
            if (t > 0 && t < best)
            {
                best = t;
                normal = Vector3.Zero;
                normal[i] = dv > 0 ? -1 : 1;
            }
        }

        if (_targets.BoardActive
            && RayAabb(o, d, TargetManager.BoardMin, TargetManager.BoardMax, out float tb, out Vector3 nb)
            && tb < best)
        {
            best = tb;
            normal = nb;
        }

        foreach (var (wMin, wMax) in Clear.Blocks)
        {
            if (RayAabb(o, d, wMin, wMax, out float tc, out Vector3 nc) && tc < best)
            {
                best = tc;
                normal = nc;
            }
        }

        foreach (var (wMin, wMax) in _targets.Walls)
        {
            if (RayAabb(o, d, wMin, wMax, out float tw, out Vector3 nw) && tw < best)
            {
                best = tw;
                normal = nw;
            }
        }
        return best;
    }

    static bool RayAabb(Vector3 o, Vector3 d, Vector3 min, Vector3 max, out float tEnter, out Vector3 normal)
    {
        tEnter = float.MinValue;
        float tExit = float.MaxValue;
        normal = Vector3.Zero;
        for (int i = 0; i < 3; i++)
        {
            if (Mathf.Abs(d[i]) < 1e-8f)
            {
                if (o[i] < min[i] || o[i] > max[i]) return false;
                continue;
            }
            float t1 = (min[i] - o[i]) / d[i];
            float t2 = (max[i] - o[i]) / d[i];
            float sign = -1f;
            if (t1 > t2) { (t1, t2) = (t2, t1); sign = 1f; }
            if (t1 > tEnter)
            {
                tEnter = t1;
                normal = Vector3.Zero;
                normal[i] = sign;
            }
            tExit = Mathf.Min(tExit, t2);
            if (tEnter > tExit) return false;
        }
        return tEnter > 0;
    }

    public Vector3 ClampInside(Vector3 p, float margin) => new(
        Mathf.Clamp(p.X, RoomMin.X + margin, RoomMax.X - margin),
        Mathf.Clamp(p.Y, RoomMin.Y + margin, RoomMax.Y - margin),
        Mathf.Clamp(p.Z, RoomMin.Z + margin, RoomMax.Z - margin));
}
