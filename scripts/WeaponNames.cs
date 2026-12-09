using System.Collections.Generic;

namespace AimTrainer;

/// <summary>
/// Noms affichés des armes (menu B, HUD, réglages).
/// Change seulement le texte entre guillemets, puis relance le jeu.
/// </summary>
public static class WeaponNames
{
    static readonly Dictionary<WeaponType, string> Names = new()
    {
        // ---- PISTOLETS (arme secondaire, touche 2) ----
        [WeaponType.Pistolet]           = "Classic",   // semi-auto, 12 balles, recharge 1,75 s
        [WeaponType.MiniPompe]          = "Shorty",   // pompe de poche, 2 cartouches
        [WeaponType.PistoletAuto]       = "Frenzy",   // automatique, 15 balles
        [WeaponType.PistoletSilencieux] = "Ghost",   // semi-auto silencieux, 13 balles
        [WeaponType.PistoletTactique]   = "Bandit",   // semi-auto, 8 balles
        [WeaponType.Revolver]           = "Sheriff",   // revolver, 6 balles

        // ---- MITRAILLETTES ----
        [WeaponType.SmgCompact]         = "Stinger",   // 16 balles/s, 20 balles
        [WeaponType.Smg]                = "Spectre",   // 13,33 balles/s, 30 balles

        // ---- POMPES ----
        [WeaponType.Pompe]              = "Bucky",   // pompe, 5 cartouches, recharge 1 par 1
        [WeaponType.PompeAuto]          = "Judge",   // pompe automatique, 5 cartouches

        // ---- FUSILS ----
        [WeaponType.FusilRafale]        = "Bulldog",   // automatique, 24 balles
        [WeaponType.FusilSemiAuto]      = "Guardian",   // semi-auto, 12 balles, zoom x1,5
        [WeaponType.FusilCombat]        = "Warden",   // semi-auto, 18 balles
        [WeaponType.FusilRapide]        = "Phantom",   // automatique silencieux, 30 balles
        [WeaponType.FusilLourd]         = "Vandal",   // automatique, 25 balles

        // ---- SNIPERS ----
        [WeaponType.SniperLeger]        = "Marshal",   // 5 balles, recharge 1 par 1
        [WeaponType.SniperDouble]       = "Outlaw",   // 2 balles
        [WeaponType.Sniper]             = "Operator",   // 5 balles, zoom x2,5 / x5

        // ---- LOURDES ----
        [WeaponType.Mitrailleuse]       = "Ares",   // 50 balles
        [WeaponType.MitrailleuseLourde] = "Odin",   // 100 balles
    };

    public static string Get(WeaponType t) => Names.TryGetValue(t, out var n) ? n : t.ToString();
}
