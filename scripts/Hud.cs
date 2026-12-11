using Godot;

namespace AimTrainer;

public static class Ui
{
    public static Theme MakeTheme() => new() { DefaultFontSize = 17 };

    public static Label MakeLabel(Control parent, Vector4 anchors, Vector4 offsets,
        HorizontalAlignment align = HorizontalAlignment.Left, int size = 17)
    {
        var l = new Label { HorizontalAlignment = align, MouseFilter = Control.MouseFilterEnum.Ignore };
        l.AnchorLeft = anchors.X;
        l.AnchorTop = anchors.Y;
        l.AnchorRight = anchors.Z;
        l.AnchorBottom = anchors.W;
        l.OffsetLeft = offsets.X;
        l.OffsetTop = offsets.Y;
        l.OffsetRight = offsets.Z;
        l.OffsetBottom = offsets.W;
        l.AddThemeFontSizeOverride("font_size", size);
        l.AddThemeColorOverride("font_outline_color", Colors.Black);
        l.AddThemeConstantOverride("outline_size", 4);
        parent.AddChild(l);
        return l;
    }
}

/// <summary>Réticule + hitmarker, dessinés au centre de l'écran.</summary>
public partial class Crosshair : Control
{
    public Weapon Weapon;

    void DrawScope(Vector2 c)
    {
        float r = Mathf.Min(Size.X, Size.Y) * 0.46f;
        float w = Size.Length();
        var black = new Color(0, 0, 0);
        DrawArc(c, r + w / 2f, 0, Mathf.Tau, 128, black, w, true);
        DrawArc(c, r, 0, Mathf.Tau, 128, new Color(0, 0, 0, 0.8f), 4f, true);
        DrawLine(new Vector2(c.X - r, c.Y), new Vector2(c.X + r, c.Y), black, 1.5f);
        DrawLine(new Vector2(c.X, c.Y - r), new Vector2(c.X, c.Y + r), black, 1.5f);
        DrawRect(new Rect2(c.X - 1.5f, c.Y - 1.5f, 3, 3), new Color(1f, 0.2f, 0.2f));
    }

    public override void _Draw()
    {
        var s = Settings.I;
        Vector2 c = (Size / 2f).Floor();

        if (Weapon != null && Weapon.Scoped)
        {
            DrawScope(c);
            return;
        }
        Color col = s.GetCrosshairColor();
        col.A = s.CrossOpacity;
        var outline = new Color(0, 0, 0, s.CrossOpacity);

        float th = s.CrossThickness;
        float len = s.CrossLength;
        float gap = s.CrossGap;
        float half = Mathf.Floor(th / 2f);

        var rects = new System.Collections.Generic.List<Rect2>();
        if (len > 0)
        {
            rects.Add(new Rect2(c.X + gap, c.Y - half, len, th));          // droite
            rects.Add(new Rect2(c.X - gap - len, c.Y - half, len, th));    // gauche
            rects.Add(new Rect2(c.X - half, c.Y + gap, th, len));          // bas
            rects.Add(new Rect2(c.X - half, c.Y - gap - len, th, len));    // haut
        }
        if (s.CrossDot)
            rects.Add(new Rect2(c.X - half, c.Y - half, th, th));

        if (s.CrossOutline)
            foreach (var r in rects)
                DrawRect(r.Grow(1), outline);
        foreach (var r in rects)
            DrawRect(r, col);

        // Hitmarker
        double since = GameClock.T - Stats.LastHitT;
        if (since < 0.12)
        {
            var hc = Stats.LastHitKill ? new Color(1f, 0.3f, 0.3f) : Colors.White;
            hc.A = (float)(1.0 - since / 0.12);
            float a = 7, b = 14;
            DrawLine(c + new Vector2(-b, -b), c + new Vector2(-a, -a), hc, 2);
            DrawLine(c + new Vector2(b, -b), c + new Vector2(a, -a), hc, 2);
            DrawLine(c + new Vector2(-b, b), c + new Vector2(-a, a), hc, 2);
            DrawLine(c + new Vector2(b, b), c + new Vector2(a, a), hc, 2);
        }
    }
}

public partial class Hud : CanvasLayer
{
    public Player Player;
    public Weapon Weapon;

    Control _root;
    Crosshair _cross;
    Label _fps, _stats, _speed, _timer, _hint, _weaponName, _weaponList, _countdown, _hp;
    ColorRect _hurt;
    double _textTimer;
    float _frameMs;

    public override void _Ready()
    {
        _root = new Control { MouseFilter = Control.MouseFilterEnum.Ignore, Theme = Ui.MakeTheme() };
        _root.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        AddChild(_root);

        // Flash rouge quand un bot te touche.
        _hurt = new ColorRect { Color = new Color(0.9f, 0.05f, 0.05f, 0f), MouseFilter = Control.MouseFilterEnum.Ignore };
        _hurt.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        _root.AddChild(_hurt);

        _cross = new Crosshair { MouseFilter = Control.MouseFilterEnum.Ignore, Weapon = Weapon };
        _cross.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        _root.AddChild(_cross);

        _fps = Ui.MakeLabel(_root, new Vector4(0, 0, 0, 0), new Vector4(16, 12, 700, 40));
        _stats = Ui.MakeLabel(_root, new Vector4(1, 0, 1, 0), new Vector4(-420, 12, -16, 200), HorizontalAlignment.Right);
        _weaponName = Ui.MakeLabel(_root, new Vector4(1, 1, 1, 1), new Vector4(-420, -112, -24, -80), HorizontalAlignment.Right, 20);
        _weaponList = Ui.MakeLabel(_root, new Vector4(1, 1, 1, 1), new Vector4(-900, -140, -24, -114), HorizontalAlignment.Right, 14);
        _weaponList.Modulate = new Color(1, 1, 1, 0.7f);
        _speed = Ui.MakeLabel(_root, new Vector4(0.5f, 1, 0.5f, 1), new Vector4(-300, -100, 300, -30), HorizontalAlignment.Center);
        _timer = Ui.MakeLabel(_root, new Vector4(0.5f, 0, 0.5f, 0), new Vector4(-450, 12, 450, 120), HorizontalAlignment.Center, 22);
        _countdown = Ui.MakeLabel(_root, new Vector4(0.5f, 0.5f, 0.5f, 0.5f), new Vector4(-200, -220, 200, -80), HorizontalAlignment.Center, 96);
        _countdown.AddThemeColorOverride("font_color", new Color(0.3f, 0.9f, 1f));
        _hp = Ui.MakeLabel(_root, new Vector4(0, 1, 0, 1), new Vector4(24, -100, 400, -44), HorizontalAlignment.Left, 40);
        _hint = Ui.MakeLabel(_root, new Vector4(0, 1, 0, 1), new Vector4(16, -36, 1000, -10), HorizontalAlignment.Left, 14);
        _hint.Text = "Échap : réglages   |   Retour arrière : rejouer   |   B : menu des armes   |   1 / 2 / molette : principale / secondaire   |   Clic droit : zoom";
        _hint.Modulate = new Color(1, 1, 1, 0.6f);
    }

    public void Refresh()
    {
        _cross?.QueueRedraw();
    }

    public override void _Process(double delta)
    {
        var s = Settings.I;
        _frameMs = Mathf.Lerp(_frameMs, (float)delta * 1000f, 0.05f);

        _cross.QueueRedraw();

        _textTimer += delta;
        if (_textTimer < 0.05) return;
        _textTimer = 0;

        // Ping : le jeu tourne en local, sans serveur, donc 0 ms.
        string fps = s.ShowFps ? $"   {Engine.GetFramesPerSecond():0} FPS   {_frameMs:0.00} ms" : "";
        _fps.Text = $"Ping 0 ms   eDPI {s.EDpi}{fps}";

        _stats.Text =
            $"Précision : {Stats.Accuracy:0.0} %\n" +
            $"Tirs : {Stats.Shots}    Touches : {Stats.Hits}\n" +
            $"Boules détruites : {Stats.Kills}    Ratées : {Stats.Expired}\n" +
            $"Boules / min : {Stats.KillsPerMinute:0.0}\n" +
            $"Temps moyen par boule : {Stats.AvgKillMs:0} ms";

        var def = Weapon.Def;

        if (Weapon.LaserMode)
        {
            _weaponName.Text = "Fusil laser";
            _weaponName.AddThemeColorOverride("font_color", new Color(0.35f, 1f, 0.85f));
        }
        else
        {
            _weaponName.Text = Weapon.Zoomed ? $"{def.Name}  (zoom x{Weapon.ZoomFactor:0.##})" : def.Name;
            _weaponName.AddThemeColorOverride("font_color", def.Accent);
        }

        string p = WeaponDef.Get(s.Primary).Name, q = WeaponDef.Get(s.Secondary).Name;
        _weaponList.Text = Weapon.LaserMode ? "Tracking : pas de recul ni d'imprécision"
            : Weapon.Slot == 0 ? $"[1  {p}]     2  {q}" : $"1  {p}     [2  {q}]";

        float v = Player.HorizontalSpeed;
        bool precise = v <= s.AccurateSpeed && Player.Grounded;
        string line1 = $"Vitesse : {v:0.00} m/s   {(precise ? "PRÉCIS" : "EN MOUVEMENT")}";
        string line2 = "";
        if (Stats.HasLastShot)
            line2 = $"\nDernier tir à {Stats.LastShotSpeed:0.00} m/s : {(Stats.LastShotAccurate ? "propre" : "imprécis")}";
        _speed.Text = line1 + line2;
        _speed.AddThemeColorOverride("font_color", precise ? new Color(0.4f, 1f, 0.5f) : new Color(1f, 0.6f, 0.3f));

        // Mode Combat : vie, bots restants, flash rouge.
        bool combat = s.Mode == TargetMode.Combat;
        _hp.Visible = combat;
        float hurtAlpha = combat ? Mathf.Clamp(0.35f - (float)(GameClock.T - Player.LastHurtT) * 1.2f, 0f, 0.35f) : 0f;
        _hurt.Color = new Color(0.9f, 0.05f, 0.05f, hurtAlpha);
        if (combat)
        {
            _hp.Text = $"{Player.Health} PV";
            _hp.AddThemeColorOverride("font_color", Player.Health > 50 ? Colors.White : new Color(1f, 0.35f, 0.3f));
        }

        string mode = SensiFinder.Active ? SensiFinder.StepLabel : Scenarios.CurrentLabel();
        float duration = SensiFinder.Active ? SensiFinder.Duration : s.RunDuration;
        switch (Session.State)
        {
            case RunState.Free:
                var sit = Weapon.Targets.CurrentSituation;
                _timer.Text = s.Mode == TargetMode.Passage && sit != null
                    ? $"Situations : {sit.Name}{(s.Situation < 0 ? " (aléatoire)" : "")}   •   {Situations.SpeedLabel(s.PassageSpeed)}   •   sans chrono"
                    : $"Mode libre : {mode}   (F1 à F5 pour changer)";
                _countdown.Text = "";
                break;
            case RunState.Countdown:
                _timer.Text = $"{mode}   •   {duration:0} s";
                _countdown.Text = Mathf.CeilToInt((float)Session.CountdownLeft).ToString();
                break;
            case RunState.Running when combat:
                _timer.Text = $"{mode}   •   Bots restants : {Weapon.World.Clear.Alive} / {Weapon.World.Clear.Total}   •   {Stats.ActiveTime:0.0} s";
                _countdown.Text = Stats.ActiveTime < 0.6 ? "GO" : "";
                break;
            case RunState.Running:
                _timer.Text = $"{mode}   •   {duration - Stats.ActiveTime:0.0} s   •   Score {Session.ComputeScore():N0}";
                _countdown.Text = Stats.ActiveTime < 0.6 ? "GO" : "";
                break;
            default:
                _timer.Text = "";
                _countdown.Text = "";
                break;
        }
    }
}
