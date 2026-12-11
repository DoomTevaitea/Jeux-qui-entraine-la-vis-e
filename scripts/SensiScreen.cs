using Godot;
using System;
using System.Linq;

namespace AimTrainer;

/// <summary>Écran "Trouver ma sensi" : explication avant de commencer, puis résultat et bouton Appliquer.</summary>
public partial class SensiScreen : CanvasLayer
{
    public event Action StartRequested;
    public event Action BackRequested;

    static readonly Color Accent = new(0.3f, 0.9f, 0.55f);
    VBoxContainer _box;

    public override void _Ready()
    {
        Layer = 9;
        var root = new Control { Theme = Ui.MakeTheme() };
        root.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        AddChild(root);

        var bg = new ColorRect { Color = new Color(0.02f, 0.03f, 0.05f, 0.92f) };
        bg.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        root.AddChild(bg);

        var center = new CenterContainer();
        center.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        root.AddChild(center);

        var panel = new PanelContainer { CustomMinimumSize = new Vector2(860, 0) };
        var st = new StyleBoxFlat { BgColor = new Color(0.08f, 0.09f, 0.11f, 0.97f), BorderColor = Accent };
        st.SetCornerRadiusAll(6);
        st.SetBorderWidthAll(1);
        st.BorderWidthTop = 4;
        st.SetContentMarginAll(28);
        panel.AddThemeStyleboxOverride("panel", st);
        center.AddChild(panel);

        _box = new VBoxContainer();
        _box.AddThemeConstantOverride("separation", 12);
        panel.AddChild(_box);
    }

    void Clear()
    {
        foreach (Node c in _box.GetChildren()) c.QueueFree();
    }

    /// <summary>Page d'accueil : comment ça marche, sensi actuelle, anciens résultats.</summary>
    public void ShowIntro()
    {
        Clear();
        Visible = true;
        var s = Settings.I;
        Title("TROUVER MA SENSI");
        Text($"Sensi actuelle : {s.Sensitivity:0.###} × {s.Dpi} DPI = {s.EDpi} eDPI ({s.CmPer360:0.0} cm / 360°)", 18, 1f);
        _box.AddChild(new HSeparator());
        Text("• Des tests d'environ 30 s : 20 s de flicks (petits et grands) puis 10 s de tracking au laser.\n" +
             "• Chaque test utilise une sensi différente. Elle n'est jamais affichée :\n" +
             "   joue normalement, sans chercher à deviner.\n" +
             "• Au début, gros écarts (environ -25 % et +35 %). Si la meilleure est au bord, on va plus loin ;\n" +
             "   sinon on resserre autour d'elle, jusqu'à environ ±2 %.\n" +
             "• À la fin : la note de chaque sensi et celle qui te va le mieux. Tu choisis de l'appliquer ou non.\n" +
             "• En général 9 tests (environ 5 min), 13 au plus si ta sensi est très loin de la bonne. Échap met en pause ; le menu principal abandonne le test.", 16, 0.8f);
        Text("Conseil : refais-le 2 ou 3 jours de suite et garde la valeur qui revient.", 15, 0.55f);
        AddHistory();
        var row = Buttons();
        Btn(row, "Commencer", () => StartRequested?.Invoke(), true);
        Btn(row, "Retour", () => BackRequested?.Invoke());
    }

    /// <summary>Résultat : tableau des sensis testées et recommandation.</summary>
    public void ShowResult()
    {
        Clear();
        Visible = true;
        var s = Settings.I;
        Title("TA SENSI");

        float rec = SensiFinder.RecommendedSens;
        int recEdpi = Mathf.RoundToInt(rec * s.Dpi);
        var big = Text($"{rec:0.###}   ({recEdpi} eDPI)", 54, 1f);
        big.AddThemeColorOverride("font_color", Accent);
        int baseEdpi = Mathf.RoundToInt(SensiFinder.BaseSens * s.Dpi);
        float change = (rec / Mathf.Max(0.0001f, SensiFinder.BaseSens) - 1f) * 100f;
        Text(Math.Abs(change) < 2.5f
            ? $"Ta sensi actuelle ({baseEdpi} eDPI) est déjà la bonne, à {Math.Abs(change):0} % près."
            : $"{(change > 0 ? "Plus haute" : "Plus basse")} que ta sensi actuelle ({baseEdpi} eDPI) de {Math.Abs(change):0} %.", 17, 0.75f);

        var best = SensiFinder.Best();
        if (Math.Abs(SensiFinder.Smoothed / best.Mult - 1f) > 0.002f)
            Text("La courbe qui passe par toutes tes notes affine un peu la meilleure sensi mesurée.", 15, 0.6f);
        if (best.Far >= 0 && Math.Abs(SensiFinder.Correction - 1f) > 0.001f)
            Text(best.Far > 50
                ? $"Avec la meilleure sensi, {best.Far:0} % de tes flicks allaient trop loin : on la baisse un peu."
                : $"Avec la meilleure sensi, {100 - best.Far:0} % de tes flicks s'arrêtaient trop tôt : on la monte un peu.", 15, 0.6f);

        _box.AddChild(new HSeparator());
        var grid = new GridContainer { Columns = 7 };
        grid.AddThemeConstantOverride("h_separation", 30);
        grid.AddThemeConstantOverride("v_separation", 6);
        _box.AddChild(grid);
        foreach (string h in new[] { "eDPI", "Note", "Flick : boules", "Temps / boule", "Flick : précision", "Trop loin", "Temps sur cible" })
            Cell(grid, h, 0.55f);
        foreach (var t in SensiFinder.Tests.OrderBy(t => t.Mult))
        {
            bool isBest = t == best;
            Color? c = isBest ? Accent : null;
            Cell(grid, Mathf.RoundToInt(SensiFinder.BaseSens * t.Mult * s.Dpi).ToString(), 1f, c);
            Cell(grid, $"{t.Total:0}/100", 1f, c);
            Cell(grid, t.FlickKills.ToString(), 0.85f, c);
            Cell(grid, t.FlickKills > 0 ? $"{t.FlickMs:0} ms" : "—", 0.85f, c);
            Cell(grid, $"{t.FlickAcc:0} %", 0.85f, c);
            Cell(grid, t.Far < 0 ? "—" : $"{t.Far:0} %", 0.85f, c);
            Cell(grid, $"{t.TrackAcc:0} %", 0.85f, c);
        }

        AddHistory();
        var row = Buttons();
        Btn(row, $"Appliquer {recEdpi} eDPI", () =>
        {
            Settings.I.Sensitivity = rec;
            Settings.Save();
            BackRequested?.Invoke();
        }, true);
        Btn(row, "Garder ma sensi", () => BackRequested?.Invoke());
        Btn(row, "Refaire le test", () => StartRequested?.Invoke());
    }

    void AddHistory()
    {
        var list = SensiFinder.Load();
        if (list.Count == 0) return;
        _box.AddChild(new HSeparator());
        var last = list.TakeLast(5).ToList();
        string items = string.Join("   •   ", last.Select(x =>
            $"{DateTimeOffset.FromUnixTimeSeconds(x.Time).ToLocalTime():dd/MM} : {x.EDpi}"));
        Text("Derniers résultats (eDPI) :   " + items, 15, 0.7f);
        if (list.Count >= 3)
        {
            var sorted = list.TakeLast(5).Select(x => x.EDpi).OrderBy(x => x).ToList();
            Text($"Valeur qui revient (médiane) : {sorted[sorted.Count / 2]} eDPI", 15, 0.7f);
        }
    }

    void Title(string text)
    {
        var l = Text(text, 30, 1f);
        l.AddThemeColorOverride("font_color", Accent);
    }

    Label Text(string text, int size, float alpha)
    {
        var l = new Label { Text = text, HorizontalAlignment = HorizontalAlignment.Center, Modulate = new Color(1, 1, 1, alpha) };
        l.AddThemeFontSizeOverride("font_size", size);
        _box.AddChild(l);
        return l;
    }

    static void Cell(GridContainer g, string text, float alpha, Color? color = null)
    {
        var l = new Label { Text = text, HorizontalAlignment = HorizontalAlignment.Center, Modulate = new Color(1, 1, 1, alpha) };
        l.AddThemeFontSizeOverride("font_size", 17);
        if (color.HasValue) l.AddThemeColorOverride("font_color", color.Value);
        l.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        g.AddChild(l);
    }

    HBoxContainer Buttons()
    {
        var row = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
        row.AddThemeConstantOverride("separation", 12);
        _box.AddChild(new Control { CustomMinimumSize = new Vector2(0, 8) });
        _box.AddChild(row);
        return row;
    }

    static void Btn(HBoxContainer row, string text, Action onPressed, bool main = false)
    {
        var b = new Button { Text = text, CustomMinimumSize = new Vector2(main ? 240 : 190, 44), FocusMode = Control.FocusModeEnum.None };
        if (main) b.AddThemeColorOverride("font_color", Accent);
        b.Pressed += onPressed;
        row.AddChild(b);
    }
}
