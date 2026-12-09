using Godot;
using System;
using System.Reflection;
using System.Text.RegularExpressions;

namespace AimTrainer;

/// <summary>
/// Menu de réglages, généré automatiquement depuis les champs [Setting] de la classe Settings.
/// Chaque modification est appliquée et sauvegardée immédiatement.
/// </summary>
public partial class Menu : CanvasLayer
{
    public event Action SettingsChanged;
    public event Action ResumeRequested;
    public event Action ResetStatsRequested;
    public event Action QuitRequested;
    public event Action MainMenuRequested;

    VBoxContainer _rows;
    Label _info;

    public override void _Ready()
    {
        Layer = 10;

        var root = new Control { Theme = Ui.MakeTheme() };
        root.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        AddChild(root);

        var bg = new ColorRect { Color = new Color(0, 0, 0, 0.55f) };
        bg.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        root.AddChild(bg);

        var panel = new PanelContainer
        {
            AnchorLeft = 0.22f, AnchorRight = 0.78f, AnchorTop = 0.04f, AnchorBottom = 0.96f,
        };
        var style = new StyleBoxFlat { BgColor = new Color(0.09f, 0.10f, 0.12f, 0.97f) };
        style.SetCornerRadiusAll(6);
        style.SetContentMarginAll(20);
        panel.AddThemeStyleboxOverride("panel", style);
        root.AddChild(panel);

        var vbox = new VBoxContainer();
        vbox.AddThemeConstantOverride("separation", 10);
        panel.AddChild(vbox);

        var title = new Label { Text = "RÉGLAGES" };
        title.AddThemeFontSizeOverride("font_size", 26);
        vbox.AddChild(title);

        _info = new Label();
        _info.AddThemeColorOverride("font_color", new Color(0.5f, 0.9f, 1f));
        vbox.AddChild(_info);
        vbox.AddChild(new HSeparator());

        var scroll = new ScrollContainer
        {
            SizeFlagsVertical = Control.SizeFlags.ExpandFill,
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
        };
        vbox.AddChild(scroll);

        _rows = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        _rows.AddThemeConstantOverride("separation", 6);
        scroll.AddChild(_rows);

        var buttons = new HBoxContainer();
        buttons.AddThemeConstantOverride("separation", 10);
        vbox.AddChild(buttons);
        AddButton(buttons, "Reprendre (Échap)", () => ResumeRequested?.Invoke());
        AddButton(buttons, "Reset stats", () => ResetStatsRequested?.Invoke());
        AddButton(buttons, "Valeurs par défaut", ResetDefaults);
        AddButton(buttons, "Menu principal", () => MainMenuRequested?.Invoke());
        AddButton(buttons, "Quitter", () => QuitRequested?.Invoke());

        BuildRows();
        RefreshInfo();
    }

    static void AddButton(Container parent, string text, Action onPressed)
    {
        var b = new Button { Text = text, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        b.Pressed += onPressed;
        parent.AddChild(b);
    }

    public void RefreshInfo()
    {
        var s = Settings.I;
        _info.Text = $"eDPI : {s.EDpi}     |     {s.CmPer360:0.0} cm pour un 360°     |     {s.Sensitivity * Settings.DegPerCount:0.0000}° par count";
    }

    /// <summary>Reconstruit les lignes (ex. l'arme a changé avec les touches 1 à 6).</summary>
    public void Rebuild()
    {
        BuildRows();
        RefreshInfo();
    }

    void ResetDefaults()
    {
        Settings.I = new Settings();
        BuildRows();
        OnChanged();
    }

    void OnChanged()
    {
        Settings.Save();
        RefreshInfo();
        SettingsChanged?.Invoke();
    }

    static string Pretty(string name) => Regex.Replace(name, "(?<=[a-z])([A-Z])", m => " " + m.Value.ToLower());

    void BuildRows()
    {
        foreach (Node child in _rows.GetChildren())
            child.QueueFree();

        var s = Settings.I;
        string section = null;

        foreach (FieldInfo f in Settings.Fields())
        {
            var a = f.GetCustomAttribute<SettingAttribute>();
            if (a.Section != section)
            {
                section = a.Section;
                if (_rows.GetChildCount() > 0)
                    _rows.AddChild(new Control { CustomMinimumSize = new Vector2(0, 8) });
                var header = new Label { Text = section.ToUpper() };
                header.AddThemeFontSizeOverride("font_size", 20);
                header.AddThemeColorOverride("font_color", new Color(0.4f, 0.85f, 1f));
                _rows.AddChild(header);
            }

            var row = new HBoxContainer();
            row.AddChild(new Label { Text = a.Label, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill });

            Control input;
            Type t = f.FieldType;
            if (t == typeof(bool))
            {
                var cb = new CheckBox { ButtonPressed = (bool)f.GetValue(s) };
                cb.Toggled += v => { f.SetValue(Settings.I, v); OnChanged(); };
                input = cb;
            }
            else if (t.IsEnum)
            {
                var ob = new OptionButton();
                foreach (string n in Enum.GetNames(t))
                    ob.AddItem(t == typeof(WeaponType) ? WeaponDef.Get(Enum.Parse<WeaponType>(n)).Name
                             : t == typeof(TargetMode) ? TargetModes.Label(Enum.Parse<TargetMode>(n))
                             : Pretty(n));
                ob.Selected = Convert.ToInt32(f.GetValue(s));
                ob.ItemSelected += i => { f.SetValue(Settings.I, Enum.ToObject(t, (int)i)); OnChanged(); };
                input = ob;
            }
            else
            {
                var sb = new SpinBox { MinValue = a.Min, MaxValue = a.Max, Step = a.Step };
                sb.Value = Convert.ToDouble(f.GetValue(s));
                sb.ValueChanged += v =>
                {
                    object val = t == typeof(int) ? (int)Math.Round(v) : (float)v;
                    f.SetValue(Settings.I, val);
                    OnChanged();
                };
                input = sb;
            }

            input.CustomMinimumSize = new Vector2(200, 0);
            row.AddChild(input);
            _rows.AddChild(row);
        }
    }
}
