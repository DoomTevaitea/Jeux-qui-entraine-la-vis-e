using Godot;
using System;
using System.Collections.Generic;
using System.Linq;

namespace AimTrainer;

/// <summary>
/// Menu principal : les grands modes et leurs sous-modes.
/// Un clic sur un sous-mode ouvre sa page : paramètres, anciens scores, courbe de progression et bouton Jouer.
/// </summary>
public partial class MainMenu : CanvasLayer
{
    public event Action<ScenarioDef> ScenarioChosen;
    public event Action SettingsRequested;
    public event Action SensiRequested;
    public event Action QuitRequested;

    static readonly float[] Durations = { 30f, 60f, 90f, 120f };

    Control _root;
    VBoxContainer _columns;
    HBoxContainer _durationRow;
    ScenarioDef _detail;   // sous-mode dont la page est ouverte (null = liste des modes)

    public bool InDetail => _detail != null;

    /// <summary>Retour de la page d'un mode à la liste.</summary>
    public void Back()
    {
        _detail = null;
        Refresh();
    }

    /// <summary>Ouvre la page d'un sous-mode.</summary>
    public void Open(ScenarioDef sc)
    {
        _detail = sc;
        Refresh();
    }

    /// <summary>Lance le mode dont la page est ouverte.</summary>
    public void PlayDetail()
    {
        if (_detail != null) ScenarioChosen?.Invoke(_detail);
    }

    public override void _Ready()
    {
        Layer = 9;
        _root = new Control { Theme = Ui.MakeTheme() };
        _root.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        AddChild(_root);
        Refresh();
    }

    /// <summary>Reconstruit le menu (records et durée à jour).</summary>
    public void Refresh()
    {
        if (_root == null) return;
        foreach (Node c in _root.GetChildren())
        {
            _root.RemoveChild(c);
            c.QueueFree();
        }

        var bg = new ColorRect { Color = new Color(0.03f, 0.04f, 0.06f, 0.94f) };
        bg.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        _root.AddChild(bg);

        var center = new CenterContainer();
        center.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        _root.AddChild(center);

        var page = new VBoxContainer();
        page.AddThemeConstantOverride("separation", 18);
        center.AddChild(page);

        if (_detail != null)
        {
            BuildDetail(page, _detail);
            return;
        }

        var title = Label("AIM TRAINER", 52, HorizontalAlignment.Center);
        title.AddThemeColorOverride("font_color", new Color(0.92f, 0.94f, 0.97f));
        page.AddChild(title);
        var sub = Label("Choisis un mode", 18, HorizontalAlignment.Center);
        sub.Modulate = new Color(1, 1, 1, 0.55f);
        page.AddChild(sub);

        page.AddChild(BuildDurationRow());

        var cols = new HBoxContainer();
        cols.AddThemeConstantOverride("separation", 22);
        page.AddChild(cols);
        foreach (ScenarioGroup g in Enum.GetValues<ScenarioGroup>())
            cols.AddChild(BuildColumn(g));

        // Bas de page.
        var bottom = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
        bottom.AddThemeConstantOverride("separation", 12);
        page.AddChild(bottom);
        AddButton(bottom, "Trouver ma sensi", () => SensiRequested?.Invoke());
        AddButton(bottom, "Réglages (Échap)", () => SettingsRequested?.Invoke());
        AddButton(bottom, "Quitter", () => QuitRequested?.Invoke());

        var hint = Label("En partie : Échap = réglages / menu principal   •   B = armes   •   Retour arrière = relancer", 13, HorizontalAlignment.Center);
        hint.Modulate = new Color(1, 1, 1, 0.4f);
        page.AddChild(hint);
    }

    HBoxContainer BuildDurationRow()
    {
        _durationRow = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
        _durationRow.AddThemeConstantOverride("separation", 8);
        _durationRow.AddChild(Label("Durée :", 17, HorizontalAlignment.Left));
        foreach (float d in Durations)
        {
            bool on = Mathf.IsEqualApprox(Settings.I.RunDuration, d);
            var b = new Button
            {
                Text = $"{d:0} s",
                CustomMinimumSize = new Vector2(72, 34),
                FocusMode = Control.FocusModeEnum.None,
                ToggleMode = true,
                ButtonPressed = on,
            };
            float dur = d;
            b.Pressed += () =>
            {
                Settings.I.RunDuration = dur;
                Settings.Save();
                Refresh();
            };
            _durationRow.AddChild(b);
        }

        return _durationRow;
    }

    Control BuildColumn(ScenarioGroup g)
    {
        Color accent = Scenarios.GroupColor(g);

        var col = new VBoxContainer { CustomMinimumSize = new Vector2(300, 0) };
        col.AddThemeConstantOverride("separation", 10);

        var header = new PanelContainer();
        var hs = new StyleBoxFlat { BgColor = new Color(accent, 0.16f), BorderColor = accent };
        hs.BorderWidthTop = 4;
        hs.SetCornerRadiusAll(4);
        hs.SetContentMarginAll(14);
        header.AddThemeStyleboxOverride("panel", hs);
        var hbox = new VBoxContainer();
        var name = Label(Scenarios.GroupTitle(g), 30, HorizontalAlignment.Left);
        name.AddThemeColorOverride("font_color", accent);
        hbox.AddChild(name);
        var desc = Label(Scenarios.GroupDescription(g), 14, HorizontalAlignment.Left);
        desc.Modulate = new Color(1, 1, 1, 0.65f);
        hbox.AddChild(desc);
        header.AddChild(hbox);
        col.AddChild(header);

        if (g == ScenarioGroup.Situations)
            col.AddChild(BuildSpeedRow(accent));

        foreach (var sc in Scenarios.All.Where(x => x.Group == g))
            col.AddChild(BuildCard(sc, accent));

        return col;
    }

    Control BuildCard(ScenarioDef sc, Color accent)
    {
        var btn = new Button
        {
            CustomMinimumSize = new Vector2(300, 114),
            FocusMode = Control.FocusModeEnum.None,
            MouseDefaultCursorShape = Control.CursorShape.PointingHand,
        };
        btn.AddThemeStyleboxOverride("normal", CardStyle(new Color(0.09f, 0.1f, 0.12f), new Color(1, 1, 1, 0.08f)));
        btn.AddThemeStyleboxOverride("hover", CardStyle(new Color(0.12f, 0.13f, 0.16f), accent));
        btn.AddThemeStyleboxOverride("pressed", CardStyle(new Color(accent, 0.25f), accent));
        btn.Pressed += () => Open(sc);

        var margin = new MarginContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        margin.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        margin.AddThemeConstantOverride("margin_left", 14);
        margin.AddThemeConstantOverride("margin_right", 14);
        margin.AddThemeConstantOverride("margin_top", 10);
        margin.AddThemeConstantOverride("margin_bottom", 10);
        btn.AddChild(margin);

        var v = new VBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        v.AddThemeConstantOverride("separation", 4);
        margin.AddChild(v);

        var top = new HBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        var n = Label(sc.Name, 21, HorizontalAlignment.Left);
        n.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        top.AddChild(n);

        string key = Scenarios.RecordKeyFor(sc);
        int best = sc.Untimed ? 0 : Session.GetBest(key);
        string recText = sc.Untimed ? "Sans chrono" : best > 0 ? $"Record {best:N0}" : "Pas de record";
        var rec = Label(recText, 14, HorizontalAlignment.Right);
        rec.AddThemeColorOverride("font_color", best > 0 ? new Color(1f, 0.82f, 0.25f) : new Color(1, 1, 1, 0.35f));
        top.AddChild(rec);
        v.AddChild(top);

        var d = Label(sc.Description, 14, HorizontalAlignment.Left);
        d.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        d.Modulate = new Color(1, 1, 1, 0.6f);
        v.AddChild(d);

        return btn;
    }

    /// <summary>Choix de la vitesse des silhouettes : marche, course ou mélange.</summary>
    Control BuildSpeedRow(Color accent)
    {
        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 6);
        row.AddChild(Label("Vitesse :", 15, HorizontalAlignment.Left));
        foreach (PassageSpeed p in Enum.GetValues<PassageSpeed>())
        {
            var b = new Button
            {
                Text = Situations.SpeedLabel(p),
                ToggleMode = true,
                ButtonPressed = Settings.I.PassageSpeed == p,
                FocusMode = Control.FocusModeEnum.None,
                SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
                CustomMinimumSize = new Vector2(0, 32),
            };
            var speed = p;
            b.Pressed += () =>
            {
                Settings.I.PassageSpeed = speed;
                Settings.Save();
                Refresh();
            };
            row.AddChild(b);
        }
        return row;
    }

    static StyleBoxFlat CardStyle(Color bg, Color border)
    {
        var s = new StyleBoxFlat { BgColor = bg, BorderColor = border };
        s.SetBorderWidthAll(1);
        s.BorderWidthLeft = 3;
        s.SetCornerRadiusAll(4);
        return s;
    }

    static Label Label(string text, int size, HorizontalAlignment align)
    {
        var l = new Label { Text = text, HorizontalAlignment = align, MouseFilter = Control.MouseFilterEnum.Ignore };
        l.AddThemeFontSizeOverride("font_size", size);
        return l;
    }

    static void AddButton(Container parent, string text, Action onPressed)
    {
        var b = new Button
        {
            Text = text,
            CustomMinimumSize = new Vector2(200, 42),
            FocusMode = Control.FocusModeEnum.None,
        };
        b.Pressed += onPressed;
        parent.AddChild(b);
    }
}
