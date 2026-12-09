using Godot;
using System;
using System.Linq;

namespace AimTrainer;

/// <summary>
/// Menu de choix d'arme (touche B) : une colonne par catégorie, une carte par arme.
/// Un pistolet va dans l'emplacement secondaire, tout le reste dans le principal.
/// </summary>
public partial class BuyMenu : CanvasLayer
{
    public event Action<WeaponType> WeaponSelected;

    HBoxContainer _columns;

    public override void _Ready()
    {
        Layer = 9;

        var root = new Control { Theme = Ui.MakeTheme() };
        root.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        AddChild(root);

        var bg = new ColorRect { Color = new Color(0.02f, 0.03f, 0.05f, 0.82f) };
        bg.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        root.AddChild(bg);

        var center = new CenterContainer();
        center.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        root.AddChild(center);

        var vbox = new VBoxContainer();
        vbox.AddThemeConstantOverride("separation", 14);
        center.AddChild(vbox);

        var title = new Label { Text = "ARSENAL", HorizontalAlignment = HorizontalAlignment.Center };
        title.AddThemeFontSizeOverride("font_size", 32);
        vbox.AddChild(title);

        vbox.AddChild(new Label
        {
            Text = "Pistolets = arme secondaire (2)   |   le reste = arme principale (1)   |   B ou Échap pour fermer",
            HorizontalAlignment = HorizontalAlignment.Center,
            Modulate = new Color(1, 1, 1, 0.6f),
        });

        _columns = new HBoxContainer();
        _columns.AddThemeConstantOverride("separation", 12);
        vbox.AddChild(_columns);
    }

    /// <summary>Reconstruit les cartes (pour surligner les armes équipées).</summary>
    public void Refresh()
    {
        foreach (Node c in _columns.GetChildren())
            c.QueueFree();

        foreach (WeaponCategory cat in Enum.GetValues<WeaponCategory>())
        {
            var col = new VBoxContainer();
            col.AddThemeConstantOverride("separation", 8);
            _columns.AddChild(col);

            var header = new Label { Text = WeaponDef.CategoryTitle(cat) };
            header.AddThemeFontSizeOverride("font_size", 16);
            header.AddThemeColorOverride("font_color", new Color(0.6f, 0.65f, 0.7f));
            col.AddChild(header);

            foreach (var def in WeaponDef.All.Where(d => d.Category == cat))
                col.AddChild(MakeCard(def));
        }
    }

    Button MakeCard(WeaponDef def)
    {
        var s = Settings.I;
        bool primary = s.Primary == def.Type;
        bool secondary = s.Secondary == def.Type;
        bool owned = primary || secondary;

        var card = new Button { CustomMinimumSize = new Vector2(232, 104), FocusMode = Control.FocusModeEnum.None };
        card.AddThemeStyleboxOverride("normal", CardStyle(def, owned, 0.10f));
        card.AddThemeStyleboxOverride("hover", CardStyle(def, owned, 0.17f));
        card.AddThemeStyleboxOverride("pressed", CardStyle(def, owned, 0.24f));
        card.Pressed += () => WeaponSelected?.Invoke(def.Type);

        var box = new VBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        box.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        box.OffsetLeft = 14;
        box.OffsetTop = 8;
        box.OffsetRight = -10;
        box.OffsetBottom = -6;
        box.AddThemeConstantOverride("separation", 2);
        card.AddChild(box);

        var top = new HBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        box.AddChild(top);

        var name = new Label
        {
            Text = def.Name.ToUpper(),
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            MouseFilter = Control.MouseFilterEnum.Ignore,
            ClipText = true,
        };
        name.AddThemeFontSizeOverride("font_size", 16);
        name.AddThemeColorOverride("font_color", def.Accent);
        top.AddChild(name);

        if (owned)
        {
            var tag = new Label { Text = primary ? "1" : "2", MouseFilter = Control.MouseFilterEnum.Ignore };
            tag.AddThemeFontSizeOverride("font_size", 16);
            tag.AddThemeColorOverride("font_color", def.Accent);
            top.AddChild(tag);
        }

        string mode = def.Pellets > 1 ? $"{(def.Auto ? "Auto" : "Semi")}, {def.Pellets} plombs"
                    : def.Auto ? "Automatique" : "Semi-auto";
        string rate = def.FireRateMax > 0 ? $"{def.FireRate:0.#}-{def.FireRateMax:0.#}/s" : $"{def.FireRate:0.##}/s";
        string reload = def.ReloadPerRound > 0 ? $"{def.ReloadPerRound:0.##} s/balle"
                      : def.ReloadOneLeft > 0 ? $"{def.ReloadOneLeft:0.##}/{def.ReloadTime:0.##} s"
                      : $"{def.ReloadTime:0.##} s";

        var stats = new Label
        {
            Text = $"{mode}   {rate}\n" +
                   $"Chargeur {def.MagSize}   Recharge {reload}\n" +
                   $"Sortie {def.EquipTime:0.##} s" + (def.Estimated ? "   (valeurs estimées)" : ""),
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        stats.AddThemeFontSizeOverride("font_size", 12);
        stats.AddThemeColorOverride("font_color", new Color(0.8f, 0.82f, 0.86f));
        box.AddChild(stats);

        return card;
    }

    static StyleBoxFlat CardStyle(WeaponDef def, bool owned, float brightness)
    {
        var s = new StyleBoxFlat
        {
            BgColor = new Color(brightness, brightness + 0.01f, brightness + 0.03f, 0.95f),
            BorderColor = owned ? def.Accent : new Color(def.Accent, 0.35f),
        };
        s.SetCornerRadiusAll(4);
        s.SetBorderWidthAll(owned ? 2 : 1);
        s.BorderWidthLeft = 5;
        return s;
    }
}
