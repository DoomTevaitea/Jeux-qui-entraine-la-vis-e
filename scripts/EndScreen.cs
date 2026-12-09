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

        var panel = new PanelContainer { CustomMinimumSize = new Vector2(620, 0) };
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
        var gridCenter = new CenterContainer();
        gridCenter.AddChild(_grid);
        box.AddChild(gridCenter);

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
    public void Show(string weaponName, ClearResult combat = ClearResult.InProgress, int botsLeft = 0)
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
        if (isCombat)
        {
            AddRow("Bots éliminés", $"{Stats.Kills} / {ClearMode.BotCount}");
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
