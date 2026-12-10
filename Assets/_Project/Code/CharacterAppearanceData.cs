using System;
using UnityEngine;

/// <summary>
/// ข้อมูลปรับแต่งรูปลักษณ์ตัวละคร (เพศ ชาย/หญิง, ทรงผม 6 แบบ, หนวดเครา, สีผม 8 สี, สีผิว 6 เฉด, สีตา 7 สี)
/// บีบอัดลง int เดียว (Bit-Packed) เพื่อเซฟใน Profile Manifest และซิงก์ผ่าน Photon Fusion 2 ให้เพื่อน 8 คนเห็นตรงกันทุกหน้าจอ!
/// </summary>
[Serializable]
public struct CharacterAppearanceConfig : IEquatable<CharacterAppearanceConfig>
{
    public const int GenderFemale = 0;
    public const int GenderMale = 1;

    public const int HairStyleCount = 6; // 0:Long, 1:Buns, 2:SimpleParted, 3:Buzzed, 4:BuzzedFemale, 5:Bald
    public const int BeardStyleCount = 2; // 0:None, 1:FullBeard
    public const int HairColorCount = 8;
    public const int SkinToneCount = 6;
    public const int EyeColorCount = 7;

    private const int ValidBit = 1 << 30;

    public int gender;
    public int hairStyle;
    public int beardStyle;
    public int hairColorIndex;
    public int skinToneIndex;
    public int eyeColorIndex;

    public bool IsFemale => gender == GenderFemale;

    public static CharacterAppearanceConfig DefaultFemale => new CharacterAppearanceConfig
    {
        gender = GenderFemale,
        hairStyle = 0, // Long
        beardStyle = 0,
        hairColorIndex = 0, // Crimson Auburn
        skinToneIndex = 0, // Fair Ivory
        eyeColorIndex = 0  // Amber Brown
    };

    public static CharacterAppearanceConfig DefaultMale => new CharacterAppearanceConfig
    {
        gender = GenderMale,
        hairStyle = 2, // Simple Parted
        beardStyle = 0,
        hairColorIndex = 2, // Chestnut Brown
        skinToneIndex = 1, // Warm Peach
        eyeColorIndex = 0
    };

    public static readonly Color[] HairColorSwatches =
    {
        new Color(0.68f, 0.24f, 0.18f, 1f), // 0: Crimson Auburn
        new Color(0.14f, 0.13f, 0.16f, 1f), // 1: Obsidian Black
        new Color(0.38f, 0.23f, 0.14f, 1f), // 2: Chestnut Brown
        new Color(0.90f, 0.74f, 0.34f, 1f), // 3: Sunburst Blonde
        new Color(0.86f, 0.89f, 0.95f, 1f), // 4: Silver Platinum
        new Color(0.58f, 0.24f, 0.88f, 1f), // 5: Royal Violet
        new Color(0.24f, 0.62f, 0.96f, 1f), // 6: Azure Frost
        new Color(0.20f, 0.70f, 0.44f, 1f)  // 7: Emerald Jade
    };

    // สีแสดงบนปุ่มเลือกสีผิว (UI Swatch)
    public static readonly Color[] SkinUiSwatches =
    {
        new Color(0.96f, 0.82f, 0.72f, 1f), // 0: Fair Ivory
        new Color(0.92f, 0.74f, 0.60f, 1f), // 1: Warm Peach
        new Color(0.82f, 0.62f, 0.46f, 1f), // 2: Golden Tan
        new Color(0.66f, 0.46f, 0.32f, 1f), // 3: Sun Bronze
        new Color(0.46f, 0.31f, 0.22f, 1f), // 4: Rich Cocoa
        new Color(0.28f, 0.19f, 0.15f, 1f)  // 5: Deep Ebony
    };

    // คูณสี Material จริง (0..3 ใช้ Texture LightBase, 4..5 ใช้ Texture DarkBase)
    public static readonly Color[] SkinMaterialTints =
    {
        new Color(1.00f, 0.98f, 0.96f, 1f),
        new Color(0.98f, 0.88f, 0.78f, 1f),
        new Color(0.88f, 0.72f, 0.56f, 1f),
        new Color(0.74f, 0.54f, 0.39f, 1f),
        new Color(1.00f, 0.94f, 0.88f, 1f),
        new Color(0.76f, 0.68f, 0.62f, 1f)
    };

    public static readonly Color[] EyeColorSwatches =
    {
        new Color(0.86f, 0.62f, 0.38f, 1f), // 0: Amber Brown
        new Color(0.32f, 0.74f, 1.00f, 1f), // 1: Sky Azure
        new Color(0.28f, 0.86f, 0.46f, 1f), // 2: Emerald Green
        new Color(1.00f, 0.82f, 0.24f, 1f), // 3: Sun Gold
        new Color(0.96f, 0.24f, 0.28f, 1f), // 4: Crimson Ruby
        new Color(0.72f, 0.36f, 1.00f, 1f), // 5: Arcane Violet
        new Color(0.86f, 0.92f, 1.00f, 1f)  // 6: Ice Silver
    };

    public bool UsesDarkSkinBase => Mathf.Clamp(skinToneIndex, 0, SkinToneCount - 1) >= 4;

    public Color GetHairColor() => HairColorSwatches[Mathf.Clamp(hairColorIndex, 0, HairColorSwatches.Length - 1)];
    public Color GetSkinTint() => SkinMaterialTints[Mathf.Clamp(skinToneIndex, 0, SkinMaterialTints.Length - 1)];
    public Color GetEyeColor() => EyeColorSwatches[Mathf.Clamp(eyeColorIndex, 0, EyeColorSwatches.Length - 1)];

    public CharacterAppearanceConfig Sanitized()
    {
        return new CharacterAppearanceConfig
        {
            gender = GenderFemale,
            hairStyle = Mathf.Clamp(hairStyle, 0, HairStyleCount - 1),
            beardStyle = 0,
            hairColorIndex = Mathf.Clamp(hairColorIndex, 0, HairColorCount - 1),
            skinToneIndex = Mathf.Clamp(skinToneIndex, 0, SkinToneCount - 1),
            eyeColorIndex = Mathf.Clamp(eyeColorIndex, 0, EyeColorCount - 1)
        };
    }

    public int PackToInt()
    {
        var c = Sanitized();
        int packed = ValidBit
            | ((c.gender & 0x1) << 0)
            | ((c.hairStyle & 0xF) << 1)
            | ((c.beardStyle & 0x3) << 5)
            | ((c.hairColorIndex & 0xF) << 7)
            | ((c.skinToneIndex & 0xF) << 11)
            | ((c.eyeColorIndex & 0xF) << 15);
        return packed;
    }

    public static CharacterAppearanceConfig UnpackFromInt(int code)
    {
        if ((code & ValidBit) == 0)
            return DefaultFemale;

        var c = new CharacterAppearanceConfig
        {
            gender = (code >> 0) & 0x1,
            hairStyle = (code >> 1) & 0xF,
            beardStyle = (code >> 5) & 0x3,
            hairColorIndex = (code >> 7) & 0xF,
            skinToneIndex = (code >> 11) & 0xF,
            eyeColorIndex = (code >> 15) & 0xF
        };
        return c.Sanitized();
    }

    public static CharacterAppearanceConfig CreateRandom(int? fixedGender = null)
    {
        return new CharacterAppearanceConfig
        {
            gender = GenderFemale,
            hairStyle = UnityEngine.Random.Range(0, HairStyleCount),
            beardStyle = 0,
            hairColorIndex = UnityEngine.Random.Range(0, HairColorCount),
            skinToneIndex = UnityEngine.Random.Range(0, SkinToneCount),
            eyeColorIndex = UnityEngine.Random.Range(0, EyeColorCount)
        }.Sanitized();
    }

    public static string GetHairStyleName(int idx)
    {
        return Mathf.Clamp(idx, 0, HairStyleCount - 1) switch
        {
            0 => GameLocalization.T("Long Flowing", "ผมยาวสลวย"),
            1 => GameLocalization.T("Double Buns", "มัดจุกคู่"),
            2 => GameLocalization.T("Simple Parted", "แสกข้างเรียบเท่"),
            3 => GameLocalization.T("Buzz Cut", "สกินเฮด"),
            4 => GameLocalization.T("Short Crop", "ซอยสั้น"),
            _ => GameLocalization.T("Bald", "ศีรษะโล้น")
        };
    }

    public bool Equals(CharacterAppearanceConfig other)
    {
        return gender == other.gender
            && hairStyle == other.hairStyle
            && beardStyle == other.beardStyle
            && hairColorIndex == other.hairColorIndex
            && skinToneIndex == other.skinToneIndex
            && eyeColorIndex == other.eyeColorIndex;
    }

    public override bool Equals(object obj) => obj is CharacterAppearanceConfig other && Equals(other);
    public override int GetHashCode() => PackToInt();
}
