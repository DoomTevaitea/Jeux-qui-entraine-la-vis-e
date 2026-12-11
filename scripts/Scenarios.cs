using Godot;
using System;
using System.Linq;

namespace AimTrainer;

public enum ScenarioGroup { Flick, Click, Tracking, Situations, Combat }

public enum ScenarioId
{
    FlickPrecision, FlickVitesse,
    ClickTete, ClickMicro, ClickReflexes,
    TrackStrafe, TrackRapide, TrackMulti,
    Situation,
    CombatFixe, CombatMobile,
    FlickGrille,
}

/// <summary>Un sous-mode : un nom, une description et les réglages de cibles qu'il applique.</summary>
public class ScenarioDef
{
    public ScenarioId Id;
    public ScenarioGroup Group;
    public string Name;
    public string Description;
    public Action<Settings> Apply;
    public bool Untimed;      // pas de chrono ni de score (mode Situations)
}

/// <summary>
/// Les modes du menu principal. Chaque sous-mode règle les cibles (mode, taille, nombre, vitesse...).
/// Pour ajouter un sous-mode : ajoute une valeur dans ScenarioId puis une entrée dans All.
/// </summary>
public static class Scenarios
{
    /// <summary>Sous-mode en cours (null = réglages libres).</summary>
    public static ScenarioDef Current;

    static ScenarioDef[] BuildAll()
    {
        var list = new System.Collections.Generic.List<ScenarioDef>(Timed);
        // ---------------- COMBAT ----------------
        list.Add(new ScenarioDef
        {
            Id = ScenarioId.CombatFixe, Group = ScenarioGroup.Combat, Name = "Bots immobiles",
            Description = "20 bots cachés dans les coins, ils ripostent. Vérifie chaque angle.",
            Apply = s => { s.Mode = TargetMode.Combat; s.BotsMove = false; },
        });
        list.Add(new ScenarioDef
        {
            Id = ScenarioId.CombatMobile, Group = ScenarioGroup.Combat, Name = "Bots mobiles",
            Description = "Ils jouent comme des radiants : A-D, arrêt net (parfois accroupis) pour te mettre une tête, et certains te rushent.",
            Apply = s => { s.Mode = TargetMode.Combat; s.BotsMove = true; },
        });

        // ---------------- SITUATIONS (sans chrono) ----------------
        list.Add(new ScenarioDef
        {
            Id = ScenarioId.Situation, Group = ScenarioGroup.Situations, Name = "Aléatoire", Untimed = true,
            Description = "Change de situation toutes les 5 silhouettes.",
            Apply = s => { s.Mode = TargetMode.Passage; s.Situation = -1; },
        });
        for (int i = 0; i < Situations.All.Length; i++)
        {
            int idx = i;
            var sd = Situations.All[i];
            list.Add(new ScenarioDef
            {
                Id = ScenarioId.Situation, Group = ScenarioGroup.Situations, Name = sd.Name, Untimed = true,
                Description = sd.Description,
                Apply = s => { s.Mode = TargetMode.Passage; s.Situation = idx; },
            });
        }
        return list.ToArray();
    }

    static readonly ScenarioDef[] Timed =
    {
        // ---------------- FLICK ----------------
        new()
        {
            Id = ScenarioId.FlickPrecision, Group = ScenarioGroup.Flick, Name = "Précision",
            Description = "Petites boules, une à la fois, loin. Prends le temps d'être juste.",
            Apply = s => Reset(s, TargetMode.Flick, radius: 0.08f, count: 1, distMin: 15, distMax: 25, angle: 70, hMin: 1.0f, hMax: 2.4f),
        },
        new()
        {
            Id = ScenarioId.FlickVitesse, Group = ScenarioGroup.Flick, Name = "Vitesse",
            Description = "Trois boules moyennes, proches et grand angle. Enchaîne le plus vite possible.",
            Apply = s => Reset(s, TargetMode.Multi, radius: 0.18f, count: 3, distMin: 7, distMax: 13, angle: 90, hMin: 0.8f, hMax: 2.6f),
        },
        new()
        {
            Id = ScenarioId.FlickGrille, Group = ScenarioGroup.Flick, Name = "Grille",
            Description = "Grille de 9 emplacements fixes et serrés, toujours 3 boules allumées. Tues-en une, une autre s'allume.",
            Apply = s => Reset(s, TargetMode.Grille, radius: 0.2f, count: 3, distMin: 8, distMax: 8, angle: 0, hMin: 1.6f, hMax: 1.6f),
        },

        // ---------------- CLICK ----------------
        new()
        {
            Id = ScenarioId.ClickTete, Group = ScenarioGroup.Click, Name = "Ligne de tête",
            Description = "Immobile face à un mur, les boules bougent à hauteur de tête. Points rouges = ratés.",
            Apply = s =>
            {
                Reset(s, TargetMode.MurTete, radius: 0.14f, count: 3, distMin: 8, distMax: 25, angle: 60, hMin: 1.0f, hMax: 2.2f);
                s.TargetSpeed = 3f;
                s.WallDistance = 15f;
            },
        },
        new()
        {
            Id = ScenarioId.ClickMicro, Group = ScenarioGroup.Click, Name = "Micro-ajustements",
            Description = "Chaque boule apparaît tout près de ton viseur. Petits mouvements, tirs propres.",
            Apply = s => Reset(s, TargetMode.Micro, radius: 0.09f, count: 1, distMin: 10, distMax: 14, angle: 30, hMin: 1.2f, hMax: 2.0f),
        },
        new()
        {
            Id = ScenarioId.ClickReflexes, Group = ScenarioGroup.Click, Name = "Réflexes",
            Description = "Les boules disparaissent après 0,9 s. Une boule ratée casse ta série.",
            Apply = s =>
            {
                Reset(s, TargetMode.Flick, radius: 0.15f, count: 1, distMin: 8, distMax: 15, angle: 60, hMin: 1.0f, hMax: 2.2f);
                s.TargetLifetime = 0.9f;
            },
        },

        // ---------------- TRACKING ----------------
        new()
        {
            Id = ScenarioId.TrackStrafe, Group = ScenarioGroup.Tracking, Name = "Strafe",
            Description = "Une boule qui fait des allers-retours. Garde le laser dessus : 1 s de laser pour la détruire.",
            Apply = s =>
            {
                Reset(s, TargetMode.Mobile, radius: 0.25f, count: 1, distMin: 10, distMax: 15, angle: 50, hMin: 1.3f, hMax: 1.8f);
                s.TargetHp = 10;
                s.TargetSpeed = 3f;
            },
        },
        new()
        {
            Id = ScenarioId.TrackRapide, Group = ScenarioGroup.Tracking, Name = "Strafe rapide",
            Description = "Boule plus petite, plus rapide et plus proche. 1,5 s de laser pour la détruire.",
            Apply = s =>
            {
                Reset(s, TargetMode.Mobile, radius: 0.2f, count: 1, distMin: 8, distMax: 12, angle: 60, hMin: 1.3f, hMax: 1.8f);
                s.TargetHp = 15;
                s.TargetSpeed = 5.5f;
            },
        },
        new()
        {
            Id = ScenarioId.TrackMulti, Group = ScenarioGroup.Tracking, Name = "Multi-cibles",
            Description = "Trois boules mobiles, 0,6 s de laser chacune. Détruis-en une, passe vite à la suivante.",
            Apply = s =>
            {
                Reset(s, TargetMode.Mobile, radius: 0.22f, count: 3, distMin: 9, distMax: 16, angle: 70, hMin: 1.2f, hMax: 2.0f);
                s.TargetHp = 6;
                s.TargetSpeed = 3.5f;
            },
        },
    };

    // Déclaré après Timed : les champs statiques s'initialisent dans l'ordre du fichier.
    public static readonly ScenarioDef[] All = BuildAll();

    public static void Reset(Settings s, TargetMode mode, float radius, int count, float distMin, float distMax,
        float angle, float hMin, float hMax)
    {
        s.Mode = mode;
        s.TargetRadius = radius;
        s.TargetCount = count;
        s.TargetHp = 1;
        s.TargetLifetime = 0f;
        s.DistMin = distMin;
        s.DistMax = distMax;
        s.SpawnAngle = angle;
        s.HeightMin = hMin;
        s.HeightMax = hMax;
        s.TargetSpeed = 3f;
    }

    public static ScenarioDef Get(ScenarioId id) => All.First(x => x.Id == id);

    public static string GroupTitle(ScenarioGroup g) => g switch
    {
        ScenarioGroup.Flick => "FLICK",
        ScenarioGroup.Click => "CLICK",
        ScenarioGroup.Tracking => "TRACKING",
        ScenarioGroup.Combat => "COMBAT",
        _ => "SITUATIONS",
    };

    public static string GroupDescription(ScenarioGroup g) => g switch
    {
        ScenarioGroup.Flick => "Aller vite et juste d'une cible à l'autre",
        ScenarioGroup.Click => "Tirs uniques, précis et au bon moment",
        ScenarioGroup.Tracking => "Garder le laser sur une cible qui bouge",
        ScenarioGroup.Combat => "Nettoie le site : 20 bots qui tirent",
        _ => "Sans chrono : des joueurs traversent une ouverture",
    };

    public static Color GroupColor(ScenarioGroup g) => g switch
    {
        ScenarioGroup.Flick => new Color(1f, 0.5f, 0.2f),
        ScenarioGroup.Click => new Color(0.3f, 0.9f, 1f),
        ScenarioGroup.Tracking => new Color(0.6f, 1f, 0.4f),
        ScenarioGroup.Combat => new Color(0.75f, 0.55f, 1f),
        _ => new Color(1f, 0.35f, 0.45f),
    };

    /// <summary>Clé des records : sous-mode (ou mode libre) + durée de la partie.</summary>
    public static string RecordKey()
    {
        if (Current != null) return RecordKeyFor(Current);
        var s = Settings.I;
        return s.Mode == TargetMode.Combat ? $"Libre_Combat_{s.BotsMove}{DiffSuffix()}" : $"Libre_{s.Mode}_{s.RunDuration:0}";
    }

    /// <summary>Le mode Combat n'a pas de durée : un seul record par sous-mode.</summary>
    public static string RecordKeyFor(ScenarioDef sc) =>
        sc.Group == ScenarioGroup.Combat ? sc.Id + DiffSuffix() : $"{sc.Id}_{Settings.I.RunDuration:0}";

    /// <summary>Records séparés par difficulté (Normal garde les anciens records).</summary>
    static string DiffSuffix() =>
        Settings.I.BotDifficulty == BotDifficulty.Normal ? "" : "_" + Settings.I.BotDifficulty;

    public static string CurrentLabel() =>
        Current != null ? $"{GroupTitle(Current.Group)} • {Current.Name}" : TargetModes.Label(Settings.I.Mode);
}
