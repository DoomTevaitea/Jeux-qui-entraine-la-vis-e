using Godot;
using System;

namespace AimTrainer;

/// <summary>Écran de fin de partie : score, record, stats détaillées.</summary>
public partial class EndScreen : CanvasLayer
{
    public event Action RestartRequested;
    public event Action SettingsRequested;
    public event Action MainMenuRequested;

    Label _title, _subtitle, _score, _record;
    GridContainer _grid;
    VBoxContainer _mapBox;
    ShotMap _map;
    Button _alignBtn;
    RichTextLabel _misses, _all;

    void AddRow(string name, string value)
    {
        var n = new Label { Text = name };
        n.AddThemeFontSizeOverride("font_size", 18);
        n.AddThemeColorOverride("font_color", new Color(0.7f, 0.73f, 0.78f));
        var v = new Label { Text = value, HorizontalAlignment = HorizontalAlignment.Right };
        v.AddThemeFontSizeOverride("font_size", 18);
        _grid.AddChild(n);
        _grid.AddChild(v);
    }

    public override void _Ready()
    {
        Layer = 8;

        var root = new Control { Theme = Ui.MakeTheme() };
        root.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        AddChild(root);

        var bg = new ColorRect { Color = new Color(0.02f, 0.03f, 0.05f, 0.85f) };
        bg.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        root.AddChild(bg);

        var center = new CenterContainer();
        center.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        root.AddChild(center);

        var panel = new PanelContainer { CustomMinimumSize = new Vector2(800, 0) };
        var style = new StyleBoxFlat
        {
            BgColor = new Color(0.08f, 0.09f, 0.11f, 0.97f),
            BorderColor = new Color(0.2f, 0.85f, 1f, 0.6f),
        };
        style.SetCornerRadiusAll(6);
        style.SetBorderWidthAll(1);
        style.BorderWidthTop = 4;
        style.SetContentMarginAll(28);
        panel.AddThemeStyleboxOverride("panel", style);
        center.AddChild(panel);

        var box = new VBoxContainer();
        box.AddThemeConstantOverride("separation", 10);
        panel.AddChild(box);

        _title = Centered("PARTIE TERMINÉE", 30);
        box.AddChild(_title);

        _subtitle = Centered("", 16);
        _subtitle.Modulate = new Color(1, 1, 1, 0.65f);
        box.AddChild(_subtitle);

        box.AddChild(new HSeparator());

        var scoreTitle = Centered("SCORE", 16);
        scoreTitle.AddThemeColorOverride("font_color", new Color(0.6f, 0.65f, 0.7f));
        box.AddChild(scoreTitle);

        _score = Centered("0", 72);
        _score.AddThemeColorOverride("font_color", new Color(0.3f, 0.9f, 1f));
        box.AddChild(_score);

        _record = Centered("", 20);
        box.AddChild(_record);

        box.AddChild(new HSeparator());

        _grid = new GridContainer { Columns = 2 };
        _grid.AddThemeConstantOverride("h_separation", 40);
        _grid.AddThemeConstantOverride("v_separation", 6);
        var gridCenter = new CenterContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        gridCenter.AddChild(_grid);

        // Carte des tirs à droite des stats.
        _mapBox = new VBoxContainer();
        _mapBox.AddThemeConstantOverride("separation", 6);
        var mapTitle = Centered("TES TIRS", 14);
        mapTitle.AddThemeColorOverride("font_color", new Color(0.6f, 0.65f, 0.7f));
        _mapBox.AddChild(mapTitle);
        _map = new ShotMap { Name = "ShotMap" };
        _mapBox.AddChild(_map);
        var legend = new RichTextLabel { BbcodeEnabled = true, FitContent = true, ScrollActive = false,
            CustomMinimumSize = new Vector2(ShotMap.Side, 0) };
        legend.AddThemeFontSizeOverride("normal_font_size", 13);
        legend.Text = $"[center][color=#{ShotMap.FarColor.ToHtml(false)}]●[/color] trop loin   "
            + $"[color=#{ShotMap.NearColor.ToHtml(false)}]●[/color] trop près   ◯ touché\n"
            + "[color=#888888]la traîne montre d'où venait ton viseur[/color][/center]";
        _mapBox.AddChild(legend);
        _misses = MakeRich();
        _all = MakeRich();
        _mapBox.AddChild(_misses);
        _mapBox.AddChild(_all);
        _alignBtn = new Button { Text = "Aligner les flicks", FocusMode = Control.FocusModeEnum.None };
        _alignBtn.Pressed += () =>
        {
            _map.Aligned = !_map.Aligned;
            _alignBtn.Text = _map.Aligned ? "Vue réelle" : "Aligner les flicks";
            _map.QueueRedraw();
        };
        _mapBox.AddChild(_alignBtn);

        var statsRow = new HBoxContainer();
        statsRow.AddThemeConstantOverride("separation", 24);
        statsRow.AddChild(gridCenter);
        statsRow.AddChild(_mapBox);
        box.AddChild(statsRow);

        var formula = Centered("Score = boules détruites × 100, pondéré par la précision", 13);
        formula.Modulate = new Color(1, 1, 1, 0.45f);
        box.AddChild(formula);

        var buttons = new HBoxContainer();
        buttons.AddThemeConstantOverride("separation", 12);
        box.AddChild(buttons);
        AddButton(buttons, "Rejouer (Entrée)", () => RestartRequested?.Invoke());
        AddButton(buttons, "Réglages (Échap)", () => SettingsRequested?.Invoke());
        AddButton(buttons, "Menu principal", () => MainMenuRequested?.Invoke());

        var hint = Centered("F1 à F5 : changer de mode   |   B est désactivé sur cet écran", 13);
        hint.Modulate = new Color(1, 1, 1, 0.45f);
        box.AddChild(hint);
    }

    static RichTextLabel MakeRich()
    {
        var r = new RichTextLabel { BbcodeEnabled = true, FitContent = true, ScrollActive = false,
            CustomMinimumSize = new Vector2(ShotMap.Side, 0) };
        r.AddThemeFontSizeOverride("normal_font_size", 15);
        return r;
    }

    static string TendencyText(string who, bool missesOnly)
    {
        var (far, near, n) = ShotLog.Tendency(missesOnly);
        if (n == 0) return $"[center]{who} : [color=#888888]pas assez de flicks[/color][/center]";
        return $"[center]{who} : [color=#{ShotMap.FarColor.ToHtml(false)}]trop loin {far:0} %[/color]   "
            + $"[color=#{ShotMap.NearColor.ToHtml(false)}]trop près {near:0} %[/color][/center]";
    }

    static Label Centered(string text, int size)
    {
        var l = new Label { Text = text, HorizontalAlignment = HorizontalAlignment.Center };
        l.AddThemeFontSizeOverride("font_size", size);
        return l;
    }

    static void AddButton(Container parent, string text, Action onPressed)
    {
        var b = new Button
        {
            Text = text,
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            CustomMinimumSize = new Vector2(0, 42),
            FocusMode = Control.FocusModeEnum.None,
        };
        b.Pressed += onPressed;
        parent.AddChild(b);
    }

    /// <summary>Remplit l'écran avec les résultats de la partie qui vient de finir.</summary>
    public void Show(string weaponName, ClearResult combat = ClearResult.InProgress, int botsLeft = 0, int botsTotal = 0)
    {
        var s = Settings.I;
        bool isCombat = combat != ClearResult.InProgress;
        _title.Text = combat switch
        {
            ClearResult.Win => "SITE NETTOYÉ",
            ClearResult.Dead => "TU ES MORT",
            _ => "PARTIE TERMINÉE",
        };
        _title.AddThemeColorOverride("font_color", combat == ClearResult.Dead ? new Color(1f, 0.35f, 0.35f)
            : combat == ClearResult.Win ? new Color(0.5f, 1f, 0.5f) : Colors.White);
        _subtitle.Text = isCombat
            ? $"{Scenarios.CurrentLabel()}   •   {Stats.ActiveTime:0.0} s   •   {weaponName}"
            : $"{Scenarios.CurrentLabel()}   •   {s.RunDuration:0} s   •   {weaponName}";
        _score.Text = Session.Score.ToString("N0");

        if (Session.NewRecord)
        {
            _record.Text = "NOUVEAU RECORD !";
            _record.AddThemeColorOverride("font_color", new Color(1f, 0.82f, 0.25f));
        }
        else
        {
            _record.Text = $"Record : {Session.Best:N0}";
            _record.AddThemeColorOverride("font_color", new Color(0.75f, 0.78f, 0.82f));
        }

        foreach (Node c in _grid.GetChildren())
        {
            _grid.RemoveChild(c);
            c.QueueFree();
        }
        _mapBox.Visible = !isCombat;
        if (!isCombat)
        {
            _misses.Text = TendencyText("Ratés", true);
            _all.Text = TendencyText("Tous", false);
            _map.QueueRedraw();
        }
        if (isCombat)
        {
            AddRow("Bots éliminés", $"{Stats.Kills} / {botsTotal}");
            AddRow("Temps", $"{Stats.ActiveTime:0.0} s");
            AddRow("Précision", $"{Stats.Accuracy:0.0} %  ({Stats.Hits} / {Stats.Shots})");
            AddRow("Bots restants", botsLeft.ToString());
            return;
        }
        AddRow("Boules détruites", Stats.Kills.ToString());
        AddRow("Précision", $"{Stats.Accuracy:0.0} %  ({Stats.Hits} / {Stats.Shots})");
        AddRow("Boules par minute", $"{Stats.KillsPerMinute:0.0}");
        AddRow("Temps moyen par boule", $"{Stats.AvgKillMs:0} ms");
        AddRow("Boules ratées", Stats.Expired.ToString());
    }
}

/// <summary>
/// Carré de l'écran de fin : la boule au centre et tous les tirs autour.
/// Chaque impact a une petite traîne qui montre d'où venait le viseur.
/// Orange = trop loin (dépassé la boule), bleu = trop près (pas assez), gris = pas de flick.
/// En vue alignée, tous les flicks sont tournés pour venir de la gauche.
/// </summary>
public partial class ShotMap : Control
{
    public const float Side = 340f;
    const float RadiiShown = 3.5f;         // demi-côté du carré, en rayons de boule
    public static readonly Color FarColor = new(1f, 0.5f, 0.2f);
    public static readonly Color NearColor = new(0.3f, 0.65f, 1f);
    static readonly Color NoFlickColor = new(0.65f, 0.68f, 0.72f);

    public bool Aligned;

    public ShotMap()
    {
        CustomMinimumSize = new Vector2(Side, Side);
        MouseFilter = MouseFilterEnum.Ignore;
    }

    public override void _Draw()
    {
        var c = new Vector2(Side, Side) / 2f;
        float k = Side / 2f / RadiiShown;   // pixels par rayon

        DrawRect(new Rect2(Vector2.Zero, new Vector2(Side, Side)), new Color(0.04f, 0.05f, 0.07f));
        for (int i = -3; i <= 3; i++)
        {
            var line = new Color(1, 1, 1, i == 0 ? 0.12f : 0.04f);
            DrawLine(new Vector2(c.X + i * k, 0), new Vector2(c.X + i * k, Side), line);
            DrawLine(new Vector2(0, c.Y + i * k), new Vector2(Side, c.Y + i * k), line);
        }
        DrawCircle(c, k, new Color(0.15f, 0.95f, 1f, 0.18f));
        DrawArc(c, k, 0, Mathf.Tau, 48, new Color(0.15f, 0.95f, 1f, 0.9f), 2f, true);

        if (Aligned)
        {
            // Flèche : tous les flicks arrivent de la gauche.
            var a = new Color(1, 1, 1, 0.35f);
            DrawLine(new Vector2(12, 16), new Vector2(60, 16), a, 2f);
            DrawLine(new Vector2(60, 16), new Vector2(52, 10), a, 2f);
            DrawLine(new Vector2(60, 16), new Vector2(52, 22), a, 2f);
        }

        float edge = Side / 2f - 6f;
        foreach (var s in ShotLog.Shots)
        {
            Vector2 off = s.Off, from = s.From;
            if (Aligned)
            {
                if (!s.HasFlick) continue;
                // Rotation qui envoie le sens du flick vers la droite.
                float ang = -from.Angle();
                off = off.Rotated(ang);
                from = Vector2.Right;
            }
            // Écran : y vers le bas.
            var p = new Vector2(off.X, -off.Y) * k;
            bool outside = Mathf.Abs(p.X) > edge || Mathf.Abs(p.Y) > edge;
            if (outside) p *= edge / Mathf.Max(Mathf.Abs(p.X), Mathf.Abs(p.Y));
            p += c;

            Color col = !s.HasFlick ? NoFlickColor : s.Along > 0 ? FarColor : NearColor;
            if (s.HasFlick)
            {
                var back = new Vector2(-from.X, from.Y) * 20f;
                DrawLine(p + back, p, new Color(col, 0.45f), 2f, true);
            }
            if (outside)
                DrawArc(p, 4f, 0, Mathf.Tau, 12, col, 1.5f, true);   // hors du carré : rond vide au bord
            else
                DrawCircle(p, 4.5f, col);
            if (s.Hit) DrawArc(p, 6.5f, 0, Mathf.Tau, 14, new Color(1, 1, 1, 0.75f), 1.5f, true);
        }
    }
}
