using Godot;
using System;
using System.Linq;
using System.Reflection;

namespace AimTrainer;

[AttributeUsage(AttributeTargets.Field)]
public sealed class SettingAttribute : Attribute
{
    public string Section { get; }
    public string Label { get; }
    public double Min { get; }
    public double Max { get; }
    public double Step { get; }

    public SettingAttribute(string section, string label, double min = 0, double max = 1, double step = 1)
    {
        Section = section;
        Label = label;
        Min = min;
        Max = max;
        Step = step;
    }
}

public enum TargetMode { Flick, Multi, Mobile, MurDeSpray, MurTete, Micro, Passage, Combat, Grille }

public static class TargetModes
{
    public static string Label(TargetMode m) => m switch
    {
        TargetMode.Flick => "Flick",
        TargetMode.Multi => "Multi",
        TargetMode.Mobile => "Mobile",
        TargetMode.MurDeSpray => "Mur de spray",
        TargetMode.MurTete => "Mur tête (immobile)",
        TargetMode.Micro => "Micro-ajustements",
        TargetMode.Passage => "Situations",
        TargetMode.Combat => "Combat (10 bots)",
        TargetMode.Grille => "Grille 3×3",
        _ => m.ToString(),
    };
}

public enum CrosshairColor { Vert, Cyan, Jaune, Blanc, Rouge, Magenta }

/// <summary>
/// Tous les réglages du jeu. Le menu est généré automatiquement à partir des attributs [Setting].
/// </summary>
/// <summary>Difficulté du mode Combat.</summary>
public enum BotDifficulty { Facile, Normal, Difficile }

public class Settings
{
    public static Settings I = new();

    // Même valeur que dans le jeu : 1 count de souris = sensi * 0.07 degré.
    public const float DegPerCount = 0.07f;

    const string FilePath = "user://settings.cfg";
    const string CfgSection = "settings";

    // ---------- Souris ----------
    [Setting("Souris", "Sensibilité (même valeur qu'en jeu)", 0.01, 10, 0.001)]
    public float Sensitivity = 0.4f;

    [Setting("Souris", "DPI de la souris", 100, 32000, 50)]
    public int Dpi = 800;

    // ---------- Affichage ----------
    [Setting("Affichage", "FOV horizontal (103 = valeur du jeu)", 60, 130, 1)]
    public float Fov = 103f;

    [Setting("Affichage", "FPS max (0 = illimité)", 0, 1000, 1)]
    public int MaxFps = 0;

    [Setting("Affichage", "V-Sync")]
    public bool VSync = false;

    [Setting("Affichage", "Plein écran")]
    public bool FullScreen = true;

    [Setting("Affichage", "Afficher FPS / frametime")]
    public bool ShowFps = true;

    // ---------- Réticule ----------
    [Setting("Réticule", "Couleur")]
    public CrosshairColor CrossColor = CrosshairColor.Cyan;

    [Setting("Réticule", "Longueur des branches", 0, 20, 1)]
    public int CrossLength = 4;

    [Setting("Réticule", "Épaisseur", 1, 10, 1)]
    public int CrossThickness = 2;

    [Setting("Réticule", "Écart au centre", 0, 20, 1)]
    public int CrossGap = 3;

    [Setting("Réticule", "Point central")]
    public bool CrossDot = false;

    [Setting("Réticule", "Contour noir")]
    public bool CrossOutline = true;

    [Setting("Réticule", "Opacité", 0.1, 1, 0.05)]
    public float CrossOpacity = 1f;

    // ---------- Déplacement ----------
    [Setting("Déplacement", "Vitesse de course (m/s)", 1, 10, 0.05)]
    public float RunSpeed = 5.4f;

    [Setting("Déplacement", "Vitesse en marche (Shift)", 0.5, 10, 0.05)]
    public float WalkSpeed = 2.97f;

    [Setting("Déplacement", "Vitesse accroupi (Ctrl)", 0.5, 10, 0.05)]
    public float CrouchSpeed = 1.8f;

    // Réglés sur les temps d'arrêt mesurés par Riot (Phantom, course pleine) :
    // touche relâchée : 25 % de la vitesse en 110 ms, arrêt en 170 ms ;
    // contre-strafe : 25 % en 104 ms, arrêt en 160 ms ; départ : 95 % en ~172 ms (estimation).
    // Freinage = constante + frottement proportionnel à la vitesse (comme dans Unreal).
    [Setting("Déplacement", "Accélération au sol (m/s²)", 1, 200, 0.5)]
    public float GroundAccel = 29.8f;

    [Setting("Déplacement", "Freinage sans touche : constante (m/s²)", 0, 200, 0.5)]
    public float BrakeDecel = 18.9f;

    [Setting("Déplacement", "Freinage sans touche : frottement (1/s)", 0, 50, 0.1)]
    public float BrakeFriction = 5.66f;

    [Setting("Déplacement", "Contre-strafe : constante (m/s²)", 0, 300, 0.5)]
    public float CounterDecel = 20.4f;

    [Setting("Déplacement", "Contre-strafe : frottement (1/s)", 0, 50, 0.1)]
    public float CounterFriction = 5.86f;

    [Setting("Déplacement", "Contrôle en l'air (m/s²)", 0, 50, 0.5)]
    public float AirAccel = 6f;

    [Setting("Déplacement", "Force du saut (m/s)", 0, 10, 0.1)]
    public float JumpVelocity = 4.5f;

    // ---------- Arme ----------
    [Setting("Arme", "Arme principale (touche 1)")]
    public WeaponType Primary = WeaponType.FusilLourd;

    [Setting("Arme", "Arme secondaire (touche 2)")]
    public WeaponType Secondary = WeaponType.Pistolet;


    [Setting("Arme", "Vitesse max pour rester précis (m/s)", 0, 10, 0.05)]
    public float AccurateSpeed = 1.4f;

    [Setting("Arme", "Multiplicateur accroupi", 0, 2, 0.05)]
    public float CrouchSpreadMult = 0.85f;

    [Setting("Arme", "Imprécision (x)", 0, 3, 0.05)]
    public float SpreadScale = 1f;

    [Setting("Arme", "Force du recul (x)", 0, 3, 0.05)]
    public float RecoilScale = 1f;

    [Setting("Arme", "Part du recul qui bouge la caméra", 0, 1, 0.05)]
    public float ViewPunch = 0.25f;

    [Setting("Arme", "Multiplicateur de sensi en zoom", 0.1, 3, 0.01)]
    public float ZoomSensMult = 1f;

    [Setting("Arme", "Afficher l'arme")]
    public bool ShowViewModel = true;

    [Setting("Arme", "Afficher les impacts")]
    public bool ShowImpacts = true;

    [Setting("Arme", "Traçantes des balles")]
    public bool Tracers = true;

    [Setting("Arme", "Durée des traçantes (s)", 0.02, 1, 0.01)]
    public float TracerTime = 0.12f;

    // ---------- Son ----------
    [Setting("Son", "Volume général", 0, 1, 0.05)]
    public float VolumeMaster = 0.8f;

    [Setting("Son", "Volume de la musique", 0, 1, 0.05)]
    public float VolumeMusic = 0.5f;

    [Setting("Son", "Volume des tirs", 0, 1, 0.05)]
    public float VolumeShots = 0.7f;

    [Setting("Son", "Volume des hits", 0, 1, 0.05)]
    public float VolumeHits = 0.8f;

    [Setting("Son", "Son quand on touche")]
    public bool HitSound = true;

    [Setting("Son", "Sons de série de kills (1 à 5)")]
    public bool StreakSounds = true;

    [Setting("Son", "Bruits de pas")]
    public bool Footsteps = true;

    // ---------- Cibles ----------
    [Setting("Cibles", "Mode")]
    public TargetMode Mode = TargetMode.Flick;

    [Setting("Cibles", "Rayon des boules (m)", 0.02, 1, 0.01)]
    public float TargetRadius = 0.15f;

    [Setting("Cibles", "Nombre de boules (Multi / Mobile)", 1, 10, 1)]
    public int TargetCount = 3;

    [Setting("Cibles", "Balles pour détruire une boule", 1, 50, 1)]
    public int TargetHp = 1;

    [Setting("Cibles", "Durée de vie (s, 0 = infinie)", 0, 10, 0.1)]
    public float TargetLifetime = 0f;

    [Setting("Cibles", "Distance min (m)", 2, 50, 0.5)]
    public float DistMin = 8f;

    [Setting("Cibles", "Distance max (m)", 2, 50, 0.5)]
    public float DistMax = 25f;

    [Setting("Cibles", "Angle d'apparition horizontal (°)", 5, 160, 1)]
    public float SpawnAngle = 70f;

    [Setting("Cibles", "Hauteur min (m)", 0.2, 10, 0.1)]
    public float HeightMin = 1.0f;

    [Setting("Cibles", "Hauteur max (m)", 0.2, 10, 0.1)]
    public float HeightMax = 2.2f;

    [Setting("Cibles", "Vitesse des boules mobiles (m/s)", 0.5, 10, 0.1)]
    public float TargetSpeed = 3f;

    [Setting("Cibles", "Mur tête : hauteur de la tête (m)", 0.5, 3, 0.05)]
    public float HeadHeight = 1.6f;

    [Setting("Cibles", "Mur tête : distance du mur (m)", 3, 40, 0.5)]
    public float WallDistance = 15f;

    [Setting("Cibles", "Situations : situation (-1 = aléatoire)", -1, 6, 1)]
    public int Situation = -1;

    [Setting("Cibles", "Situations : vitesse des silhouettes")]
    public PassageSpeed PassageSpeed = PassageSpeed.Mélange;

    [Setting("Cibles", "Situations : pause entre 2 passages max (s)", 0.2, 4, 0.1)]
    public float PassageDelay = 0.7f;

    public bool ViewModelVisible => ShowViewModel;

    /// <summary>Modes où le joueur est bloqué face au mur.</summary>
    public bool PlayerLocked => Mode == TargetMode.MurTete;

    /// <summary>Mode sans chrono : Situations.</summary>
    public bool Untimed => Mode == TargetMode.Passage;

    [Setting("Bots", "Les bots bougent")]
    public bool BotsMove = false;

    [Setting("Bots", "Les bots mobiles peuvent s'accroupir")]
    public bool BotsCrouch = true;

    [Setting("Bots", "Difficulté (multiplie les réglages ci-dessous)")]
    public BotDifficulty BotDifficulty = BotDifficulty.Normal;

    [Setting("Bots", "Temps de réaction (s)", 0.1, 1.5, 0.05)]
    public float BotReaction = 0.35f;

    [Setting("Bots", "Précision (chance de toucher)", 0, 1, 0.05)]
    public float BotAccuracy = 0.35f;

    [Setting("Bots", "Chance de headshot quand ils touchent", 0, 1, 0.05)]
    public float BotHeadshotChance = 0.15f;

    [Setting("Bots", "Cadence de tir (balles/s)", 0.5, 10, 0.5)]
    public float BotFireRate = 4f;

    [Setting("Cibles", "Durée d'une partie (s, 0 = libre)", 0, 600, 5)]
    public float RunDuration = 60f;

    // ---------- Calculs ----------
    // Réglages des bots après la difficulté : Normal = les valeurs telles quelles.
    float Diff(float easy, float hard) =>
        BotDifficulty == BotDifficulty.Facile ? easy : BotDifficulty == BotDifficulty.Difficile ? hard : 1f;
    public float EffBotReaction => BotReaction * Diff(1.6f, 0.6f);
    public float EffBotAccuracy => Mathf.Min(1f, BotAccuracy * Diff(0.6f, 1.4f));
    public float EffBotHeadshot => Mathf.Min(1f, BotHeadshotChance * Diff(0.4f, 1.8f));
    public float EffBotFireRate => BotFireRate * Diff(0.7f, 1.25f);
    public float BotRushChance => ByDiff(0.2f, 0.35f, 0.5f);

    // Intelligence des bots selon la difficulté (Facile, Normal, Difficile).
    T ByDiff<T>(T easy, T normal, T hard) =>
        BotDifficulty == BotDifficulty.Facile ? easy : BotDifficulty == BotDifficulty.Difficile ? hard : normal;
    public float BotHearSteps => ByDiff(12f, 20f, 28f);          // portée où ils entendent tes pas (m)
    public float BotHearShots => ByDiff(25f, 40f, 60f);          // portée où ils entendent tes tirs (m)
    public float BotTurnSpeed => ByDiff(300f, 500f, 800f);       // vitesse pour se tourner (°/s)
    public bool BotCallouts => BotDifficulty != BotDifficulty.Facile;   // ils se préviennent entre eux
    public int BotFlankers => ByDiff(0, 1, 2);                   // bots envoyés te prendre de côté
    public float BotRepositionChance => ByDiff(0.2f, 0.5f, 0.7f); // changer d'angle après un duel
    public float BotPeekChance => ByDiff(0.1f, 0.25f, 0.45f);    // fake peek (toutes les 2 s environ)
    public float BotInvestigateChance => ByDiff(0f, 0.12f, 0.25f); // aller voir un bruit
    public int EDpi => Mathf.RoundToInt(Sensitivity * Dpi);

    public float CmPer360 =>
        Sensitivity <= 0 || Dpi <= 0 ? 0 : 360f / (Sensitivity * DegPerCount) / Dpi * 2.54f;

    public Color GetCrosshairColor() => CrossColor switch
    {
        CrosshairColor.Vert => new Color(0.2f, 1f, 0.3f),
        CrosshairColor.Cyan => new Color(0f, 1f, 1f),
        CrosshairColor.Jaune => new Color(1f, 1f, 0.2f),
        CrosshairColor.Rouge => new Color(1f, 0.25f, 0.25f),
        CrosshairColor.Magenta => new Color(1f, 0.3f, 1f),
        _ => Colors.White,
    };

    public static FieldInfo[] Fields() =>
        typeof(Settings)
            .GetFields(BindingFlags.Public | BindingFlags.Instance)
            .Where(f => f.GetCustomAttribute<SettingAttribute>() != null)
            .OrderBy(f => f.MetadataToken)
            .ToArray();

    public static void Save()
    {
        var cfg = new ConfigFile();
        foreach (var f in Fields())
        {
            object v = f.GetValue(I);
            Variant variant = v switch
            {
                bool b => Variant.From(b),
                int n => Variant.From(n),
                float x => Variant.From(x),
                Enum e => Variant.From(Convert.ToInt32(e)),
                _ => default,
            };
            cfg.SetValue(CfgSection, f.Name, variant);
        }
        cfg.Save(FilePath);
    }

    public static void Load()
    {
        I = new Settings();
        var cfg = new ConfigFile();
        if (cfg.Load(FilePath) != Error.Ok)
            return;

        foreach (var f in Fields())
        {
            if (!cfg.HasSectionKey(CfgSection, f.Name))
                continue;
            Variant v = cfg.GetValue(CfgSection, f.Name);
            Type t = f.FieldType;
            if (t == typeof(bool)) f.SetValue(I, v.AsBool());
            else if (t == typeof(int)) f.SetValue(I, v.AsInt32());
            else if (t == typeof(float)) f.SetValue(I, v.AsSingle());
            else if (t.IsEnum) f.SetValue(I, Enum.ToObject(t, v.AsInt32()));
        }
    }
}
