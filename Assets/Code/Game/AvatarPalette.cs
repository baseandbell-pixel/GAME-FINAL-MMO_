using UnityEngine;

/// <summary>
/// The one place that maps an avatar id (0..AvatarCount-1) to a colour, so the
/// lobby card, the capsule in the map and the name label always agree.
/// </summary>
public static class AvatarPalette
{
    static readonly Color[] Colors =
    {
        new Color(0.48f, 0.64f, 0.82f),   // 0 - Iron Knight (steel blue)
        new Color(0.32f, 0.74f, 0.42f),   // 1 - Elven Ranger (forest emerald)
        new Color(0.30f, 0.56f, 0.96f),   // 2 - Archmage (arcane sapphire)
        new Color(0.56f, 0.60f, 0.54f),   // 3 - Shadow Rogue (ash olive)
        new Color(0.95f, 0.78f, 0.28f),   // 4 - Golden Paladin (radiant gold)
        new Color(0.68f, 0.80f, 0.96f),   // 5 - Frost Sorceress (ice silver)
        new Color(0.84f, 0.62f, 0.36f),   // 6 - Shieldmaiden (warm bronze)
        new Color(0.88f, 0.44f, 0.24f),   // 7 - Dwarven Berserker (forge copper)
        new Color(0.76f, 0.40f, 0.82f),   // 8 - Dark Empress (void amethyst)
        new Color(0.95f, 0.34f, 0.20f),   // 9 - Infernal Warlord (molten crimson)
    };

    static readonly string[] HeroNames =
    {
        "Iron Knight",
        "Elven Ranger",
        "Archmage",
        "Shadow Rogue",
        "Golden Paladin",
        "Frost Sorceress",
        "Shieldmaiden",
        "Dwarven Berserker",
        "Dark Empress",
        "Infernal Warlord",
    };

    public static int Count => Colors.Length;

    public static Color Get(int avatarIndex)
    {
        if (Colors.Length == 0) return Color.white;
        return Colors[Mathf.Clamp(avatarIndex, 0, Colors.Length - 1)];
    }

    public static string GetHeroName(int avatarIndex)
    {
        if (HeroNames.Length == 0) return $"Hero {avatarIndex + 1}";
        return HeroNames[Mathf.Clamp(avatarIndex, 0, HeroNames.Length - 1)];
    }
}
