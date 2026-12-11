using Godot;
using System.Collections.Generic;
using System.Linq;

namespace AimTrainer;

/// <summary>Page d'un sous-mode : paramètres, anciens scores, courbe de progression et bouton Jouer.</summary>
public partial class MainMenu
{
    const int LastShown = 10;

    void BuildDetail(VBoxContainer page, ScenarioDef sc)
    {
        Color accent = Scenarios.GroupColor(sc.Group);

        var panel = new PanelContainer { CustomMinimumSize = new Vector2(1000, 0) };
        var ps = new StyleBoxFlat { BgColor = new Color(0.08f, 0.09f, 0.11f, 0.97f), BorderColor = accent };
        ps.SetBorderWidthAll(1);
        ps.BorderWidthTop = 4;
        ps.SetCornerRadiusAll(6);
        ps.SetContentMarginAll(26);
        panel.AddThemeStyleboxOverride("panel", ps);
        page.AddChild(panel);

        var box = new VBoxContainer();
        box.AddThemeConstantOverride("separation", 14);
        panel.AddChild(box);

        // En-tête : groupe, nom, description.
        var group = Label(Scenarios.GroupTitle(sc.Group), 16, HorizontalAlignment.Left);
        group.AddThemeColorOverride("font_color", accent);
        box.AddChild(group);
        box.AddChild(Label(sc.Name, 40, HorizontalAlignment.Left));
        var desc = Label(sc.Description, 16, HorizontalAlignment.Left);
        desc.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        desc.Modulate = new Color(1, 1, 1, 0.65f);
        box.AddChild(desc);
        box.AddChild(new HSeparator());

        bool timed = !sc.Untimed;
        bool combat = sc.Group == ScenarioGroup.Combat;

        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 34);
        box.AddChild(row);

        // Colonne de gauche : paramètres.
        var left = new VBoxContainer { CustomMinimumSize = new Vector2(330, 0) };
        left.AddThemeConstantOverride("separation", 8);
        row.AddChild(left);
        left.AddChild(SectionTitle("PARAMÈTRES"));
        var grid = new GridContainer { Columns = 2 };
        grid.AddThemeConstantOverride("h_separation", 24);
        grid.AddThemeConstantOverride("v_separation", 6);
        foreach (var (name, value) in Parameters(sc))
        {
            var n = Label(name, 16, HorizontalAlignment.Left);
            n.Modulate = new Color(1, 1, 1, 0.6f);
            grid.AddChild(n);
            grid.AddChild(Label(value, 16, HorizontalAlignment.Right));
        }
        left.AddChild(grid);
        if (combat)
        {
            // Difficulté : chaque niveau a ses propres records et sa courbe.
            var diffRow = new HBoxContainer();
            diffRow.AddThemeConstantOverride("separation", 6);
            diffRow.AddChild(Label("Difficulté :", 16, HorizontalAlignment.Left));
            foreach (BotDifficulty d in System.Enum.GetValues<BotDifficulty>())
            {
                var b = new Button
                {
                    Text = d.ToString(),
                    ToggleMode = true,
                    ButtonPressed = Settings.I.BotDifficulty == d,
                    FocusMode = Control.FocusModeEnum.None,
                    SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
                    CustomMinimumSize = new Vector2(0, 34),
                };
                var level = d;
                b.Pressed += () =>
                {
                    Settings.I.BotDifficulty = level;
                    Settings.Save();
                    Refresh();
                };
                diffRow.AddChild(b);
            }
            left.AddChild(new Control { CustomMinimumSize = new Vector2(0, 4) });
            left.AddChild(diffRow);

            // Option du combat : les bots mobiles peuvent s'accroupir ou non.
            var crouch = new CheckButton
            {
                Text = "Bots accroupis",
                ButtonPressed = Settings.I.BotsCrouch,
                FocusMode = Control.FocusModeEnum.None,
            };
            crouch.AddThemeFontSizeOverride("font_size", 16);
            crouch.Toggled += on =>
            {
                Settings.I.BotsCrouch = on;
                Settings.Save();
            };
            left.AddChild(crouch);
        }
        if (timed && !combat)
        {
            left.AddChild(new Control { CustomMinimumSize = new Vector2(0, 6) });
            left.AddChild(BuildDurationRow());
            var note = Label("Les scores sont séparés par durée.", 13, HorizontalAlignment.Center);
            note.Modulate = new Color(1, 1, 1, 0.4f);
            left.AddChild(note);
        }

        // Colonne de droite : progression et anciens scores.
        var right = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        right.AddThemeConstantOverride("separation", 8);
        row.AddChild(right);

        if (!timed)
        {
            right.AddChild(SectionTitle("SCORES"));
            var none = Label("Mode sans chrono : pas de score enregistré.", 16, HorizontalAlignment.Left);
            none.Modulate = new Color(1, 1, 1, 0.5f);
            right.AddChild(none);
        }
        else
        {
            string key = Scenarios.RecordKeyFor(sc);
            var hist = History.Get(key);
            int best = Mathf.Max(Session.GetBest(key), hist.Count > 0 ? hist.Max(h => h.Score) : 0);

            right.AddChild(SectionTitle(combat ? $"PROGRESSION  ({Settings.I.BotDifficulty})" : $"PROGRESSION  ({Settings.I.RunDuration:0} s)"));
            var summary = new HBoxContainer();
            summary.AddThemeConstantOverride("separation", 30);
            summary.AddChild(StatBlock("Record", best > 0 ? best.ToString("N0") : "—", new Color(1f, 0.82f, 0.25f)));
            summary.AddChild(StatBlock("Parties", hist.Count.ToString(), Colors.White));
            var last = hist.TakeLast(LastShown).ToList();
            summary.AddChild(StatBlock(last.Count > 0 ? $"Moyenne ({last.Count} dern.)" : "Moyenne",
                last.Count > 0 ? last.Average(h => h.Score).ToString("N0") : "—", accent));
            summary.AddChild(StatBlock("Précision moy.",
                last.Count > 0 ? $"{last.Average(h => h.Accuracy):0.0} %" : "—", Colors.White));
            right.AddChild(summary);

            right.AddChild(new ScoreChart(hist.Select(h => h.Score).ToList(), best, accent));
            var legend = new RichTextLabel { BbcodeEnabled = true, FitContent = true, ScrollActive = false };
            legend.AddThemeFontSizeOverride("normal_font_size", 13);
            legend.Text = $"[color=#{accent.ToHtml(false)}]●[/color] score de la partie     "
                + "[color=#bbbbbb]━[/color] moyenne sur 5 parties     [color=#ffd140]╌╌[/color] record";
            right.AddChild(legend);

            right.AddChild(SectionTitle("DERNIÈRES PARTIES"));
            if (hist.Count == 0)
            {
                var none = Label("Aucune partie pour l'instant : lance-toi !", 15, HorizontalAlignment.Left);
                none.Modulate = new Color(1, 1, 1, 0.5f);
                right.AddChild(none);
            }
            else
            {
                var list = new GridContainer { Columns = 4 };
                list.AddThemeConstantOverride("h_separation", 36);
                list.AddThemeConstantOverride("v_separation", 3);
                foreach (var h in Enumerable.Reverse(last))
                {
                    var d = Label(h.Date, 15, HorizontalAlignment.Left);
                    d.Modulate = new Color(1, 1, 1, 0.55f);
                    list.AddChild(d);
                    var sco = Label(h.Score.ToString("N0"), 15, HorizontalAlignment.Right);
                    if (h.Score >= best && best > 0) sco.AddThemeColorOverride("font_color", new Color(1f, 0.82f, 0.25f));
                    list.AddChild(sco);
                    list.AddChild(Label($"{h.Accuracy:0.0} %", 15, HorizontalAlignment.Right));
                    list.AddChild(Label(combat ? $"{h.Kills} bots" : $"{h.Kills} boules", 15, HorizontalAlignment.Right));
                }
                right.AddChild(list);
            }
        }

        box.AddChild(new HSeparator());

        // Boutons.
        var buttons = new HBoxContainer();
        buttons.AddThemeConstantOverride("separation", 12);
        box.AddChild(buttons);
        var back = new Button { Text = "← Retour (Échap)", CustomMinimumSize = new Vector2(220, 52), FocusMode = Control.FocusModeEnum.None };
        back.Pressed += Back;
        buttons.AddChild(back);
        var play = new Button
        {
            Text = "JOUER (Entrée)",
            CustomMinimumSize = new Vector2(0, 52),
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            FocusMode = Control.FocusModeEnum.None,
        };
        play.AddThemeFontSizeOverride("font_size", 22);
        play.AddThemeStyleboxOverride("normal", PlayStyle(new Color(accent, 0.3f), accent));
        play.AddThemeStyleboxOverride("hover", PlayStyle(new Color(accent, 0.5f), accent));
        play.AddThemeStyleboxOverride("pressed", PlayStyle(new Color(accent, 0.7f), accent));
        play.Pressed += PlayDetail;
        buttons.AddChild(play);
    }

    /// <summary>Paramètres du sous-mode, lus en l'appliquant sur des réglages de test.</summary>
    static List<(string, string)> Parameters(ScenarioDef sc)
    {
        var cur = Settings.I;
        var t = new Settings
        {
            RunDuration = cur.RunDuration, PassageSpeed = cur.PassageSpeed,
            BotReaction = cur.BotReaction, BotAccuracy = cur.BotAccuracy,
            BotHeadshotChance = cur.BotHeadshotChance, BotFireRate = cur.BotFireRate, BotDifficulty = cur.BotDifficulty,
        };
        sc.Apply(t);
        var p = new List<(string, string)>();

        if (sc.Group == ScenarioGroup.Combat)
        {
            p.Add(("Bots", ClearMode.BotCount.ToString()));
            p.Add(("Mouvement", t.BotsMove ? "Mobiles (A-D, arrêts, rush)" : "Immobiles"));
            p.Add(("Difficulté", t.BotDifficulty.ToString()));
            p.Add(("Réaction des bots", $"{t.EffBotReaction * 1000:0} ms"));
            p.Add(("Précision des bots", $"{t.EffBotAccuracy * 100:0} %"));
            p.Add(("Chance de headshot", $"{t.EffBotHeadshot * 100:0} %"));
            p.Add(("Cadence des bots", $"{t.EffBotFireRate:0.#} tirs/s"));
            if (t.BotsMove) p.Add(("Chance de rush", $"{t.BotRushChance * 100:0} %"));
            p.Add(("Tes PV", Player.MaxHealth.ToString()));
            return p;
        }
        if (sc.Group == ScenarioGroup.Situations)
        {
            p.Add(("Chrono", "Aucun"));
            p.Add(("Vitesse", Situations.SpeedLabel(t.PassageSpeed)));
            return p;
        }

        p.Add(("Durée", $"{t.RunDuration:0} s"));
        p.Add(("Cibles", TargetModes.Label(t.Mode)));
        p.Add(("Diamètre", $"{t.TargetRadius * 200:0} cm"));
        p.Add(("En même temps", t.TargetCount.ToString()));
        p.Add(("Distance", Mathf.IsEqualApprox(t.DistMin, t.DistMax) ? $"{t.DistMin:0} m" : $"{t.DistMin:0} à {t.DistMax:0} m"));
        if (t.SpawnAngle > 0) p.Add(("Angle d'apparition", $"{t.SpawnAngle:0}°"));
        if (t.TargetHp > 1)
            p.Add(t.Mode == TargetMode.Mobile
                ? ("Laser pour détruire", $"{t.TargetHp * 0.1f:0.0} s")
                : ("Balles pour tuer", t.TargetHp.ToString()));
        if (t.TargetLifetime > 0) p.Add(("Durée de vie", $"{t.TargetLifetime * 1000:0} ms"));
        if (sc.Group == ScenarioGroup.Tracking) p.Add(("Vitesse des cibles", $"{t.TargetSpeed:0.#} m/s"));
        return p;
    }

    static Label SectionTitle(string text)
    {
        var l = Label(text, 14, HorizontalAlignment.Left);
        l.AddThemeColorOverride("font_color", new Color(0.6f, 0.65f, 0.7f));
        return l;
    }

    static Control StatBlock(string title, string value, Color color)
    {
        var v = new VBoxContainer();
        v.AddThemeConstantOverride("separation", 0);
        var t = Label(title, 13, HorizontalAlignment.Left);
        t.Modulate = new Color(1, 1, 1, 0.5f);
        v.AddChild(t);
        var n = Label(value, 26, HorizontalAlignment.Left);
        n.AddThemeColorOverride("font_color", color);
        v.AddChild(n);
        return v;
    }

    static StyleBoxFlat PlayStyle(Color bg, Color border)
    {
        var s = new StyleBoxFlat { BgColor = bg, BorderColor = border };
        s.SetBorderWidthAll(2);
        s.SetCornerRadiusAll(4);
        return s;
    }
}

/// <summary>Courbe de progression : un point par partie, ligne du record en pointillés.</summary>
public partial class ScoreChart : Control
{
    readonly List<int> _scores;
    readonly int _best;
    readonly Color _color;

    public ScoreChart() : this(new List<int>(), 0, Colors.White) { }

    public ScoreChart(List<int> scores, int best, Color color)
    {
        _scores = scores;
        _best = best;
        _color = color;
        CustomMinimumSize = new Vector2(600, 220);
        SizeFlagsHorizontal = SizeFlags.ExpandFill;
        MouseFilter = MouseFilterEnum.Ignore;
    }

    public override void _Draw()
    {
        var font = ThemeDB.FallbackFont;
        Vector2 size = Size;
        const float padL = 56, padR = 12, padT = 12, padB = 26;
        var area = new Rect2(padL, padT, size.X - padL - padR, size.Y - padT - padB);
        DrawRect(new Rect2(Vector2.Zero, size), new Color(0.04f, 0.05f, 0.07f));

        if (_scores.Count == 0)
        {
            DrawString(font, new Vector2(padL, size.Y / 2), "Joue une partie pour voir ta courbe.",
                HorizontalAlignment.Left, -1, 15, new Color(1, 1, 1, 0.4f));
            return;
        }

        int max = Mathf.Max(_scores.Max(), _best);
        int min = _scores.Min();
        // Échelle : on part un peu sous le plus petit score pour bien voir la progression.
        float lo = Mathf.Max(0, min - (max - min) * 0.15f);
        float hi = max + Mathf.Max(1, (max - lo) * 0.1f);

        float Y(float v) => area.End.Y - (v - lo) / (hi - lo) * area.Size.Y;
        float X(int i) => _scores.Count == 1 ? area.Position.X + area.Size.X / 2
            : area.Position.X + i * area.Size.X / (_scores.Count - 1);

        // Graduations.
        for (int g = 0; g <= 4; g++)
        {
            float v = lo + (hi - lo) * g / 4f;
            float y = Y(v);
            DrawLine(new Vector2(area.Position.X, y), new Vector2(area.End.X, y), new Color(1, 1, 1, 0.06f));
            DrawString(font, new Vector2(4, y + 5), v.ToString("N0"), HorizontalAlignment.Left, padL - 8, 12,
                new Color(1, 1, 1, 0.4f));
        }
        DrawString(font, new Vector2(area.Position.X, size.Y - 6), "1re partie", HorizontalAlignment.Left, -1, 12,
            new Color(1, 1, 1, 0.4f));
        DrawString(font, new Vector2(area.End.X - 120, size.Y - 6), $"{_scores.Count}e partie", HorizontalAlignment.Right, 120, 12,
            new Color(1, 1, 1, 0.4f));

        // Record.
        if (_best > 0)
        {
            float yb = Y(_best);
            DrawDashedLine(new Vector2(area.Position.X, yb), new Vector2(area.End.X, yb), new Color(1f, 0.82f, 0.25f, 0.6f), 1.5f, 6f);
        }

        // Moyenne glissante sur 5 parties : la tendance.
        if (_scores.Count >= 3)
        {
            var avg = new Vector2[_scores.Count];
            for (int i = 0; i < _scores.Count; i++)
            {
                int from = Mathf.Max(0, i - 4);
                float sum = 0;
                for (int j = from; j <= i; j++) sum += _scores[j];
                avg[i] = new Vector2(X(i), Y(sum / (i - from + 1)));
            }
            DrawPolyline(avg, new Color(1, 1, 1, 0.5f), 2f, true);
        }

        // Scores.
        var pts = new Vector2[_scores.Count];
        for (int i = 0; i < _scores.Count; i++) pts[i] = new Vector2(X(i), Y(_scores[i]));
        if (pts.Length > 1) DrawPolyline(pts, new Color(_color, 0.55f), 1.5f, true);
        float r = _scores.Count > 60 ? 2f : 3.5f;
        foreach (var p in pts) DrawCircle(p, r, _color);
    }
}
