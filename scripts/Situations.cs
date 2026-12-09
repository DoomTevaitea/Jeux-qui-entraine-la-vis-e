using Godot;

namespace AimTrainer;

public enum PassageSpeed { Marche, Course, Mélange }

/// <summary>
/// Une mise en place du mode Situations : où tu te tiens, où est l'ouverture entre les 2 murs, la hauteur des murs.
/// Les murs sont toujours parallèles (axe X), ce qui donne les angles en décalant l'ouverture.
/// </summary>
public class SituationDef
{
    public string Name;
    public string Description;
    public Vector3 PlayerPos;        // Y > 0 = sur une plateforme
    public float GapX, GapZ;         // centre de l'ouverture
    public float GapWidth = 1.4f;
    public float WallHeight = 3.5f;
}

/// <summary>Les situations du mode. Ajoute une entrée ici pour en créer une nouvelle.</summary>
public static class Situations
{
    public static readonly SituationDef[] All =
    {
        new()
        {
            Name = "Face", Description = "L'ouverture droit devant, à 10 m.",
            PlayerPos = new Vector3(0, 0, 10), GapX = 0, GapZ = 0,
        },
        new()
        {
            Name = "Angle gauche", Description = "L'ouverture sur ta gauche, en biais.",
            PlayerPos = new Vector3(0, 0, 10), GapX = -7, GapZ = 0,
        },
        new()
        {
            Name = "Angle droit", Description = "L'ouverture sur ta droite, en biais.",
            PlayerPos = new Vector3(0, 0, 10), GapX = 7, GapZ = 0,
        },
        new()
        {
            Name = "En hauteur", Description = "Tu es sur une plateforme de 3,5 m, l'ouverture est en contrebas.",
            PlayerPos = new Vector3(0, 3.5f, 10), GapX = 0, GapZ = -2, WallHeight = 7f,
        },
        new()
        {
            Name = "Hauteur en biais", Description = "Plateforme sur le côté, l'ouverture en bas à l'opposé.",
            PlayerPos = new Vector3(-9, 3.5f, 10), GapX = 6, GapZ = -4, WallHeight = 7f,
        },
        new()
        {
            Name = "Longue distance", Description = "Ouverture à 28 m : la cible est petite.",
            PlayerPos = new Vector3(0, 0, 10), GapX = 0, GapZ = -18, GapWidth = 2f,
        },
        new()
        {
            Name = "Proche", Description = "Ouverture à 5 m : tout va très vite.",
            PlayerPos = new Vector3(0, 0, 10), GapX = 0, GapZ = 5, GapWidth = 2.2f,
        },
    };

    public static string SpeedLabel(PassageSpeed p) => p switch
    {
        PassageSpeed.Marche => "Marche",
        PassageSpeed.Course => "Course",
        _ => "Mélange",
    };
}
