using Godot;

namespace AimTrainer;

public enum WeaponType
{
    // Pistolets (arme secondaire)
    Pistolet, MiniPompe, PistoletAuto, PistoletSilencieux, PistoletTactique, Revolver,
    // Mitraillettes et pompes
    SmgCompact, Smg, Pompe, PompeAuto,
    // Fusils
    FusilRafale, FusilSemiAuto, FusilCombat, FusilRapide, FusilLourd,
    // Snipers et armes lourdes
    SniperLeger, SniperDouble, Sniper, Mitrailleuse, MitrailleuseLourde,
}

public enum WeaponCategory { Pistolet, Smg, Pompe, Fusil, Sniper, Lourde }

public enum ModelKind { Pistol, AutoPistol, SuppressedPistol, Revolver, Smg, Shotgun, Rifle, RifleSuppressed, Sniper, MachineGun }

/// <summary>Paramètres de synthèse du son de tir.</summary>
public struct ShotSound
{
    public float Length;
    public float CrackAmp, CrackDecay, CrackCutoff;
    public float ThumpAmp, ThumpFreq, ThumpDecay;
    public float TailAmp, TailDecay;
    public float Gain;
}

/// <summary>
/// Caractéristiques d'une arme. Recharge, chargeur et temps de sortie viennent du tableau de référence ;
/// cadences, imprécisions et recul sont des approximations réglables ici.
/// </summary>
public class WeaponDef
{
    public WeaponType Type;
    public string Name;
    public WeaponCategory Category;
    public ModelKind Model;
    public bool Auto;
    public float FireRate;            // balles / s
    public float FireRateMax;         // > 0 : la cadence monte jusqu'à cette valeur (armes lourdes)
    public float SpinUpShots = 1;     // nombre de balles pour atteindre FireRateMax
    public int MagSize;
    public float ReloadTime;
    public float ReloadPerRound;      // > 0 : recharge balle par balle (s par balle)
    public float ReloadOneLeft;       // > 0 : recharge plus courte s'il ne manque qu'une balle
    public float EquipTime;
    public int Pellets = 1;           // > 1 : fusil à pompe
    public float PelletSpread;        // ° de dispersion des plombs
    public float FirstShotSpread;
    public float MoveSpreadMax;
    public float AirSpread = 5f;
    public float BloomPerShot = 0.1f;
    public float BloomMax = 1.8f;
    public float UnzoomedSpread;
    public float RecoilRecovery = 0.4f;
    public Vector2[] Pattern;
    public float[] Zoom = System.Array.Empty<float>();
    public float ZoomSpreadMult = 0.85f;
    public float ZoomSpeedMult = 0.76f;
    public float ZoomFireRate;            // cadence en visée (0 = même cadence)
    public float ZoomFirstShot = -1f;     // précision 1re balle en visée, en degrés (-1 = ZoomSpreadMult)
    public int ZoomBurst;                 // rafale en visée (Bulldog 3, Stinger 4), 0 = pas de rafale
    public bool ScopeOverlay;
    public float SpeedMult = 1f;
    public int Damage = 1;
    public bool Estimated;            // valeurs de cadence / précision devinées
    public Color Accent;
    public ShotSound Sound;

    public bool IsSecondary => Category == WeaponCategory.Pistolet;

    public static readonly WeaponDef[] All = Build();

    public static WeaponDef Get(WeaponType t) => All[(int)t];

    public static string CategoryTitle(WeaponCategory c) => c switch
    {
        WeaponCategory.Pistolet => "PISTOLETS",
        WeaponCategory.Smg => "MITRAILLETTES",
        WeaponCategory.Pompe => "POMPES",
        WeaponCategory.Fusil => "FUSILS",
        WeaponCategory.Sniper => "SNIPERS",
        _ => "LOURDES",
    };

    /// <summary>Pattern : montée verticale pendant climbShots balles, puis balancement gauche/droite.</summary>
    static Vector2[] Gen(int n, float climb, int climbShots, float plateauRise, float swayAmp, float swayPeriod)
    {
        var p = new Vector2[n];
        for (int i = 1; i < n; i++)
        {
            if (i <= climbShots)
            {
                p[i] = new Vector2(Mathf.Sin(i * 2.3f) * 0.05f, climb * i);
            }
            else
            {
                int k = i - climbShots;
                p[i] = new Vector2(swayAmp * Mathf.Sin(k * Mathf.Tau / swayPeriod), climb * climbShots + plateauRise * k);
            }
        }
        return p;
    }

    // ---------- Sons ----------
    static ShotSound Snd(float len, float crack, float crackDecay, float cutoff, float thump, float freq,
        float thumpDecay, float tail, float tailDecay, float gain) => new()
    {
        Length = len, CrackAmp = crack, CrackDecay = crackDecay, CrackCutoff = cutoff,
        ThumpAmp = thump, ThumpFreq = freq, ThumpDecay = thumpDecay, TailAmp = tail, TailDecay = tailDecay, Gain = gain,
    };

    static readonly ShotSound PistolSnd = Snd(0.3f, 1f, 0.018f, 0.55f, 0.5f, 130f, 0.025f, 0.35f, 0.08f, 1.2f);
    static readonly ShotSound SuppressedSnd = Snd(0.25f, 0.6f, 0.015f, 0.15f, 0.6f, 120f, 0.03f, 0.2f, 0.06f, 1.2f);
    static readonly ShotSound RevolverSnd = Snd(0.7f, 1.3f, 0.03f, 0.5f, 1f, 70f, 0.07f, 1f, 0.25f, 1.5f);
    static readonly ShotSound SmgSnd = Snd(0.3f, 1f, 0.02f, 0.45f, 0.6f, 110f, 0.03f, 0.45f, 0.09f, 1.3f);
    static readonly ShotSound ShotgunSnd = Snd(0.8f, 1.4f, 0.05f, 0.3f, 1.2f, 60f, 0.09f, 1.2f, 0.3f, 1.6f);
    static readonly ShotSound RifleSnd = Snd(0.5f, 1f, 0.03f, 0.38f, 0.8f, 85f, 0.05f, 0.8f, 0.16f, 1.4f);
    static readonly ShotSound HeavyRifleSnd = Snd(0.55f, 1.1f, 0.035f, 0.35f, 0.9f, 75f, 0.06f, 0.9f, 0.18f, 1.4f);
    static readonly ShotSound RifleSuppressedSnd = Snd(0.35f, 0.7f, 0.025f, 0.18f, 0.8f, 95f, 0.04f, 0.4f, 0.1f, 1.3f);
    static readonly ShotSound SniperSnd = Snd(1.2f, 1.4f, 0.04f, 0.4f, 1.2f, 55f, 0.1f, 1.3f, 0.45f, 1.6f);
    static readonly ShotSound LightSniperSnd = Snd(0.8f, 1.2f, 0.035f, 0.45f, 0.9f, 70f, 0.07f, 1f, 0.3f, 1.5f);
    static readonly ShotSound MgSnd = Snd(0.45f, 1.1f, 0.03f, 0.35f, 0.9f, 80f, 0.05f, 0.7f, 0.14f, 1.4f);

    static WeaponDef[] Build()
    {
        var list = new[]
        {
            // ---------------- PISTOLETS ----------------
            new WeaponDef
            {
                Type = WeaponType.Pistolet, Category = WeaponCategory.Pistolet, Model = ModelKind.Pistol,
                Auto = false, FireRate = 6.75f, MagSize = 12, ReloadTime = 1.75f, EquipTime = 0.75f,
                FirstShotSpread = 0.4f, MoveSpreadMax = 1.8f, AirSpread = 3f, BloomPerShot = 0.25f, BloomMax = 2.5f,
                RecoilRecovery = 0.3f, Pattern = Gen(12, 0.35f, 12, 0, 0, 1),
                Accent = new Color(1f, 0.85f, 0.2f), Sound = PistolSnd,
            },
            new WeaponDef
            {
                Type = WeaponType.MiniPompe, Category = WeaponCategory.Pistolet, Model = ModelKind.Shotgun,
                Auto = false, FireRate = 3f, MagSize = 2, ReloadTime = 1.75f, EquipTime = 0.75f,
                Pellets = 15, PelletSpread = 4f, FirstShotSpread = 0f, MoveSpreadMax = 1f, AirSpread = 2f,
                BloomPerShot = 0, BloomMax = 0, RecoilRecovery = 0.35f, Pattern = Gen(2, 1f, 2, 0, 0, 1),
                Accent = new Color(1f, 0.6f, 0.3f), Sound = ShotgunSnd,
            },
            new WeaponDef
            {
                Type = WeaponType.PistoletAuto, Category = WeaponCategory.Pistolet, Model = ModelKind.AutoPistol,
                Auto = true, FireRate = 10f, MagSize = 15, ReloadTime = 1.5f, EquipTime = 1f,
                FirstShotSpread = 0.45f, MoveSpreadMax = 1.5f, AirSpread = 3f, BloomPerShot = 0.15f, BloomMax = 2.5f,
                RecoilRecovery = 0.3f, Pattern = Gen(15, 0.3f, 6, 0.08f, 0.9f, 6),
                Accent = new Color(1f, 0.4f, 0.7f), Sound = SmgSnd,
            },
            new WeaponDef
            {
                Type = WeaponType.PistoletSilencieux, Category = WeaponCategory.Pistolet, Model = ModelKind.SuppressedPistol,
                Auto = false, FireRate = 6.75f, MagSize = 13, ReloadTime = 1.5f, EquipTime = 0.75f,
                FirstShotSpread = 0.3f, MoveSpreadMax = 1.8f, AirSpread = 3f, BloomPerShot = 0.2f, BloomMax = 2f,
                RecoilRecovery = 0.3f, Pattern = Gen(13, 0.3f, 13, 0, 0, 1),
                Accent = new Color(0.3f, 0.9f, 0.85f), Sound = SuppressedSnd,
            },
            new WeaponDef
            {
                Type = WeaponType.PistoletTactique, Category = WeaponCategory.Pistolet, Model = ModelKind.Pistol,
                Auto = false, FireRate = 5.1f, MagSize = 8, ReloadTime = 1.5f, EquipTime = 0.75f,
                FirstShotSpread = 0.3f, MoveSpreadMax = 1.8f, AirSpread = 3f, BloomPerShot = 0.15f, BloomMax = 2f,
                RecoilRecovery = 0.3f, Pattern = Gen(8, 0.5f, 8, 0, 0, 1),
                Accent = new Color(0.6f, 0.8f, 1f), Sound = PistolSnd,
            },
            new WeaponDef
            {
                Type = WeaponType.Revolver, Category = WeaponCategory.Pistolet, Model = ModelKind.Revolver,
                Auto = false, FireRate = 4f, MagSize = 6, ReloadTime = 2.25f, EquipTime = 1f,
                FirstShotSpread = 0.25f, MoveSpreadMax = 2.5f, AirSpread = 4f, BloomPerShot = 0, BloomMax = 0,
                RecoilRecovery = 0.35f, Pattern = Gen(6, 1.4f, 6, 0, 0, 1), Damage = 2,
                Accent = new Color(1f, 0.25f, 0.3f), Sound = RevolverSnd,
            },

            // ---------------- MITRAILLETTES ----------------
            new WeaponDef
            {
                Type = WeaponType.SmgCompact, Category = WeaponCategory.Smg, Model = ModelKind.Smg,
                Auto = true, FireRate = 16f, MagSize = 20, ReloadTime = 2.25f, EquipTime = 0.75f,
                FirstShotSpread = 0.65f, MoveSpreadMax = 1.5f, AirSpread = 4f, BloomPerShot = 0.12f, BloomMax = 2.5f,
                RecoilRecovery = 0.3f, Pattern = Gen(20, 0.25f, 6, 0.1f, 1.2f, 6), Zoom = new[] { 1.15f }, ZoomSpreadMult = 0.8f,
                Accent = new Color(0.75f, 1f, 0.3f), Sound = SmgSnd,
            },
            new WeaponDef
            {
                Type = WeaponType.Smg, Category = WeaponCategory.Smg, Model = ModelKind.Smg,
                Auto = true, FireRate = 13.33f, MagSize = 30, ReloadTime = 2.25f, EquipTime = 0.75f,
                FirstShotSpread = 0.4f, MoveSpreadMax = 1.5f, AirSpread = 4f, BloomPerShot = 0.08f, BloomMax = 1.5f,
                RecoilRecovery = 0.35f, Pattern = Gen(30, 0.22f, 8, 0.04f, 0.8f, 9), Zoom = new[] { 1.15f }, ZoomSpreadMult = 0.8f,
                Accent = new Color(0.35f, 1f, 0.4f), Sound = SmgSnd,
            },

            // ---------------- POMPES ----------------
            new WeaponDef
            {
                Type = WeaponType.Pompe, Category = WeaponCategory.Pompe, Model = ModelKind.Shotgun,
                Auto = false, FireRate = 1.1f, MagSize = 5, ReloadTime = 2.5f, ReloadPerRound = 0.5f, EquipTime = 1f,
                Pellets = 15, PelletSpread = 2.6f, FirstShotSpread = 0f, MoveSpreadMax = 1f, AirSpread = 2f,
                BloomPerShot = 0, BloomMax = 0, RecoilRecovery = 0.5f, Pattern = Gen(5, 1.2f, 5, 0, 0, 1),
                Accent = new Color(0.85f, 0.55f, 0.3f), Sound = ShotgunSnd,
            },
            new WeaponDef
            {
                Type = WeaponType.PompeAuto, Category = WeaponCategory.Pompe, Model = ModelKind.Shotgun,
                Auto = true, FireRate = 3.5f, MagSize = 5, ReloadTime = 2.2f, EquipTime = 1f,
                Pellets = 12, PelletSpread = 2.25f, FirstShotSpread = 0f, MoveSpreadMax = 1f, AirSpread = 2f,
                BloomPerShot = 0, BloomMax = 0, RecoilRecovery = 0.4f, Pattern = Gen(5, 0.9f, 5, 0, 0, 1),
                Accent = new Color(1f, 0.8f, 0.35f), Sound = ShotgunSnd,
            },

            // ---------------- FUSILS ----------------
            new WeaponDef
            {
                Type = WeaponType.FusilRafale, Category = WeaponCategory.Fusil, Model = ModelKind.Rifle,
                Auto = true, FireRate = 10f, MagSize = 24, ReloadTime = 2.5f, EquipTime = 1f,
                FirstShotSpread = 0.3f, MoveSpreadMax = 3.5f, AirSpread = 6f, BloomPerShot = 0.1f, BloomMax = 2f,
                RecoilRecovery = 0.45f, Pattern = Gen(24, 0.35f, 8, 0.05f, 1f, 10), Zoom = new[] { 1.25f },
                Accent = new Color(0.9f, 0.75f, 0.4f), Sound = RifleSnd,
            },
            new WeaponDef
            {
                Type = WeaponType.FusilSemiAuto, Category = WeaponCategory.Fusil, Model = ModelKind.Rifle,
                Auto = false, FireRate = 5.25f, MagSize = 12, ReloadTime = 2.5f, EquipTime = 1f,
                FirstShotSpread = 0.1f, MoveSpreadMax = 3.5f, AirSpread = 6f, BloomPerShot = 0.15f, BloomMax = 2f,
                RecoilRecovery = 0.35f, Pattern = Gen(12, 0.6f, 12, 0, 0, 1), Zoom = new[] { 1.5f },
                Accent = new Color(0.4f, 0.6f, 1f), Sound = HeavyRifleSnd,
            },
            new WeaponDef
            {
                Type = WeaponType.FusilCombat, Category = WeaponCategory.Fusil, Model = ModelKind.Rifle,
                Auto = false, FireRate = 7f, MagSize = 18, ReloadTime = 2.5f, EquipTime = 1f,
                FirstShotSpread = 0.2f, MoveSpreadMax = 3.5f, AirSpread = 6f, BloomPerShot = 0.12f, BloomMax = 2f,
                RecoilRecovery = 0.35f, Pattern = Gen(18, 0.45f, 18, 0, 0, 1), Zoom = new[] { 2f },
                Accent = new Color(0.5f, 0.9f, 0.7f), Sound = RifleSnd,
            },
            new WeaponDef
            {
                Type = WeaponType.FusilRapide, Category = WeaponCategory.Fusil, Model = ModelKind.RifleSuppressed,
                Auto = true, FireRate = 11f, MagSize = 30, ReloadTime = 2.5f, EquipTime = 1f,
                FirstShotSpread = 0.2f, MoveSpreadMax = 3.3f, AirSpread = 6f, BloomPerShot = 0.12f, BloomMax = 2f,
                RecoilRecovery = 0.4f, Pattern = Gen(30, 0.32f, 9, 0.06f, 1.1f, 12), Zoom = new[] { 1.25f },
                Accent = new Color(0.2f, 0.85f, 1f), Sound = RifleSuppressedSnd,
            },
            new WeaponDef
            {
                Type = WeaponType.FusilLourd, Category = WeaponCategory.Fusil, Model = ModelKind.Rifle,
                Auto = true, FireRate = 9.75f, MagSize = 25, ReloadTime = 2.5f, EquipTime = 1f,
                FirstShotSpread = 0.25f, MoveSpreadMax = 3.5f, AirSpread = 6f, BloomPerShot = 0.1f, BloomMax = 1.8f,
                RecoilRecovery = 0.45f, Zoom = new[] { 1.25f },
                Pattern = new Vector2[]
                {
                    new(0.00f, 0.00f), new(0.00f, 0.30f), new(0.05f, 0.65f), new(-0.05f, 1.05f),
                    new(0.05f, 1.45f), new(0.10f, 1.85f), new(0.00f, 2.25f), new(-0.10f, 2.60f),
                    new(-0.05f, 2.90f), new(0.20f, 3.10f), new(0.60f, 3.20f), new(1.00f, 3.30f),
                    new(1.30f, 3.35f), new(1.20f, 3.45f), new(0.70f, 3.50f), new(0.10f, 3.55f),
                    new(-0.50f, 3.60f), new(-1.00f, 3.65f), new(-1.40f, 3.70f), new(-1.50f, 3.75f),
                    new(-1.10f, 3.80f), new(-0.50f, 3.85f), new(0.20f, 3.90f), new(0.90f, 3.95f),
                    new(1.40f, 4.00f),
                },
                Accent = new Color(1f, 0.5f, 0.15f), Sound = HeavyRifleSnd,
            },

            // ---------------- SNIPERS ----------------
            new WeaponDef
            {
                Type = WeaponType.SniperLeger, Category = WeaponCategory.Sniper, Model = ModelKind.Sniper,
                Auto = false, FireRate = 1.5f, MagSize = 5, ReloadTime = 2.5f, ReloadPerRound = 0.5f, EquipTime = 1.25f,
                FirstShotSpread = 0f, UnzoomedSpread = 1.5f, MoveSpreadMax = 4f, AirSpread = 8f, BloomPerShot = 0, BloomMax = 0,
                RecoilRecovery = 0.5f, Pattern = Gen(5, 1.5f, 5, 0, 0, 1),
                Zoom = new[] { 3.5f }, ZoomSpreadMult = 1f, ZoomSpeedMult = 0.7f, ScopeOverlay = true, Damage = 99,
                Accent = new Color(0.55f, 0.75f, 0.45f), Sound = LightSniperSnd,
            },
            new WeaponDef
            {
                Type = WeaponType.SniperDouble, Category = WeaponCategory.Sniper, Model = ModelKind.Sniper,
                Auto = false, FireRate = 2.75f, MagSize = 2, ReloadTime = 3.8f, ReloadOneLeft = 2.3f, EquipTime = 1.25f,
                FirstShotSpread = 0f, UnzoomedSpread = 3f, MoveSpreadMax = 5f, AirSpread = 9f, BloomPerShot = 0, BloomMax = 0,
                RecoilRecovery = 0.4f, Pattern = Gen(2, 1.8f, 2, 0, 0, 1),
                Zoom = new[] { 3.5f }, ZoomSpreadMult = 1f, ZoomSpeedMult = 0.65f, ScopeOverlay = true, Damage = 99,
                Accent = new Color(0.95f, 0.45f, 0.45f), Sound = SniperSnd,
            },
            new WeaponDef
            {
                Type = WeaponType.Sniper, Category = WeaponCategory.Sniper, Model = ModelKind.Sniper,
                Auto = false, FireRate = 0.6f, MagSize = 5, ReloadTime = 3.7f, EquipTime = 1.5f,
                FirstShotSpread = 0f, UnzoomedSpread = 5f, MoveSpreadMax = 6f, AirSpread = 10f, BloomPerShot = 0, BloomMax = 0,
                RecoilRecovery = 0.8f, Pattern = Gen(5, 2f, 5, 0, 0, 1),
                Zoom = new[] { 2.5f, 5f }, ZoomSpreadMult = 1f, ZoomSpeedMult = 0.6f, ScopeOverlay = true,
                SpeedMult = 0.9f, Damage = 99,
                Accent = new Color(0.7f, 0.4f, 1f), Sound = SniperSnd,
            },

            // ---------------- LOURDES ----------------
            new WeaponDef
            {
                Type = WeaponType.Mitrailleuse, Category = WeaponCategory.Lourde, Model = ModelKind.MachineGun,
                Auto = true, FireRate = 10f, FireRateMax = 13f, SpinUpShots = 10, MagSize = 50, ReloadTime = 3.25f, EquipTime = 1.25f,
                FirstShotSpread = 0.8f, MoveSpreadMax = 3f, AirSpread = 6f, BloomPerShot = 0.05f, BloomMax = 1.5f,
                RecoilRecovery = 0.5f, Pattern = Gen(50, 0.25f, 8, 0.02f, 0.9f, 14), Zoom = new[] { 1.25f },
                SpeedMult = 0.9f, Accent = new Color(0.9f, 0.9f, 0.5f), Sound = MgSnd,
            },
            new WeaponDef
            {
                Type = WeaponType.MitrailleuseLourde, Category = WeaponCategory.Lourde, Model = ModelKind.MachineGun,
                Auto = true, FireRate = 12f, FireRateMax = 15.6f, SpinUpShots = 15, MagSize = 100, ReloadTime = 5f, EquipTime = 1.25f,
                FirstShotSpread = 0.8f, MoveSpreadMax = 3f, AirSpread = 6f, BloomPerShot = 0.04f, BloomMax = 1.5f,
                RecoilRecovery = 0.55f, Pattern = Gen(60, 0.22f, 8, 0.02f, 1f, 16), Zoom = new[] { 1.25f },
                SpeedMult = 0.9f, Accent = new Color(0.8f, 0.6f, 1f), Sound = MgSnd,
            },
        };

        var all = new WeaponDef[list.Length];
        foreach (var d in list)
        {
            d.Name = WeaponNames.Get(d.Type); // noms modifiables dans WeaponNames.cs
            all[(int)d.Type] = d;
        }

        // Stats en visée (clic droit) : zoom, cadence, précision 1re balle, vitesse, rafale.
        void Ads(WeaponType t, float zoom, float rate = 0, float first = -1, float speed = 0.76f, int burst = 0)
        {
            var d = all[(int)t];
            if (d.Zoom.Length > 0) d.Zoom[0] = zoom;
            d.ZoomFireRate = rate;
            d.ZoomFirstShot = first;
            d.ZoomSpeedMult = speed;
            d.ZoomBurst = burst;
        }
        Ads(WeaponType.SmgCompact, 1.15f, rate: 8.47f, first: 0.35f, burst: 4);
        Ads(WeaponType.Smg, 1.15f, rate: 12f, first: 0.25f);
        Ads(WeaponType.FusilRafale, 1.25f, rate: 6.32f, first: 0.3f, burst: 3);
        Ads(WeaponType.FusilSemiAuto, 1.5f);
        Ads(WeaponType.FusilCombat, 2f, first: 0.04f);
        Ads(WeaponType.FusilRapide, 1.25f, rate: 9.9f, first: 0.11f);
        Ads(WeaponType.FusilLourd, 1.25f, rate: 8.775f, first: 0.1575f);
        Ads(WeaponType.SniperLeger, 3.5f, rate: 1.2f, speed: 0.9f);
        Ads(WeaponType.SniperDouble, 3.5f, speed: 0.8f);
        Ads(WeaponType.Sniper, 2.5f, speed: 0.72f);
        Ads(WeaponType.Mitrailleuse, 1.15f, first: 0.9f);
        Ads(WeaponType.MitrailleuseLourde, 1.15f, first: 0.79f);
        return all;
    }
}
