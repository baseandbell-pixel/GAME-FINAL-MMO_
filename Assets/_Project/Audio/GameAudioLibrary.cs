using System;
using UnityEngine;

/// <summary>
/// รายการคิวเสียงประกอบระบบ UI, ร้านค้า, ช่างตีเหล็ก และแอคชันหลักของตัวละคร
/// (แยกเฉพาะระบบที่เกี่ยวข้องจริง — ใส่ไฟล์ AudioClip ลงใน GameAudioLibrary.asset ได้ทันทีโดยไม่ต้องแก้โค้ด)
/// </summary>
public enum GameSfxCue
{
    // UI Channel (คุมระดับเสียงด้วย UI Slider × Master Slider)
    UiClick = 0,
    UiOpen = 1,
    UiClose = 2,
    ItemLock = 3,
    Warning = 4,

    // Town & Economy SFX Channel (คุมระดับเสียงด้วย SFX Slider × Master Slider)
    ShopBuy = 5,
    ShopSell = 6,
    ShopBuyback = 7,
    ForgeAttempt = 8,
    ForgeSuccess = 9,
    ForgeFail = 10,
    SafeZoneWarp = 11,

    // Player Action / Combat SFX Channel (คุมระดับเสียงด้วย SFX Slider × Master Slider)
    SwordSwing = 12,
    SwordHit = 13,
    BlockHit = 14,
    PerfectParry = 15,
    DodgeRoll = 16,
    LevelUp = 17,
    PlayerDeath = 18
}

[Serializable]
public struct GameSfxEntry
{
    public AudioClip clip;
    [Range(0f, 1.5f)] public float volume;
    [Range(0.5f, 1.5f)] public float pitchMin;
    [Range(0.5f, 1.5f)] public float pitchMax;

    public static GameSfxEntry Default => new GameSfxEntry
    {
        clip = null,
        volume = 1f,
        pitchMin = 0.96f,
        pitchMax = 1.04f
    };
}

/// <summary>
/// คลังไฟล์เสียงกลางของเกม (Assets/_Project/Resources/Audio/GameAudioLibrary.asset):
///   - สำหรับตำแหน่ง Sound Designer: ลากไฟล์ .wav / .ogg มาใส่ในช่องแต่ละหมวดได้เลย เสียงจะเชื่อมกับเกมและแถบ Setting อัตโนมัติ
///   - ช่องที่ยังปล่อยว่าง (None) ระบบจะทำงานแบบ Safe No-Op เงียบสะอาด ไม่แจ้ง Warning/Error ใดๆ
/// </summary>
[CreateAssetMenu(fileName = "GameAudioLibrary", menuName = "Hunter/Audio Library")]
public sealed class GameAudioLibrary : ScriptableObject
{
    [Header("1. UI Channel (Controlled by UI Volume × Master)")]
    public GameSfxEntry uiClick = GameSfxEntry.Default;
    public GameSfxEntry uiOpen = GameSfxEntry.Default;
    public GameSfxEntry uiClose = GameSfxEntry.Default;
    public GameSfxEntry itemLock = GameSfxEntry.Default;
    public GameSfxEntry warning = GameSfxEntry.Default;

    [Header("2. Town & NPC Shop / Blacksmith SFX (Controlled by SFX Volume × Master)")]
    public GameSfxEntry shopBuy = GameSfxEntry.Default;
    public GameSfxEntry shopSell = GameSfxEntry.Default;
    public GameSfxEntry shopBuyback = GameSfxEntry.Default;
    public GameSfxEntry forgeAttempt = GameSfxEntry.Default;
    public GameSfxEntry forgeSuccess = GameSfxEntry.Default;
    public GameSfxEntry forgeFail = GameSfxEntry.Default;
    public GameSfxEntry safeZoneWarp = GameSfxEntry.Default;

    [Header("3. Player Action & Combat SFX (Controlled by SFX Volume × Master)")]
    public GameSfxEntry swordSwing = GameSfxEntry.Default;
    public GameSfxEntry swordHit = GameSfxEntry.Default;
    public GameSfxEntry blockHit = GameSfxEntry.Default;
    public GameSfxEntry perfectParry = GameSfxEntry.Default;
    public GameSfxEntry dodgeRoll = GameSfxEntry.Default;
    public GameSfxEntry levelUp = GameSfxEntry.Default;
    public GameSfxEntry playerDeath = GameSfxEntry.Default;

    [Header("4. Zone Background Music — BGM (Controlled by BGM Volume × Master)")]
    public AudioClip bgmLobby;
    public AudioClip bgmTown;
    public AudioClip bgmField;
    public AudioClip bgmBoss;
    [Range(0f, 1f)] public float bgmDefaultVolume = 0.45f;

    public GameSfxEntry GetEntry(GameSfxCue cue)
    {
        return cue switch
        {
            GameSfxCue.UiClick => uiClick,
            GameSfxCue.UiOpen => uiOpen,
            GameSfxCue.UiClose => uiClose,
            GameSfxCue.ItemLock => itemLock,
            GameSfxCue.Warning => warning,
            GameSfxCue.ShopBuy => shopBuy,
            GameSfxCue.ShopSell => shopSell,
            GameSfxCue.ShopBuyback => shopBuyback,
            GameSfxCue.ForgeAttempt => forgeAttempt,
            GameSfxCue.ForgeSuccess => forgeSuccess,
            GameSfxCue.ForgeFail => forgeFail,
            GameSfxCue.SafeZoneWarp => safeZoneWarp,
            GameSfxCue.SwordSwing => swordSwing,
            GameSfxCue.SwordHit => swordHit,
            GameSfxCue.BlockHit => blockHit,
            GameSfxCue.PerfectParry => perfectParry,
            GameSfxCue.DodgeRoll => dodgeRoll,
            GameSfxCue.LevelUp => levelUp,
            GameSfxCue.PlayerDeath => playerDeath,
            _ => GameSfxEntry.Default
        };
    }

    public static bool IsUiChannel(GameSfxCue cue)
    {
        return cue == GameSfxCue.UiClick ||
               cue == GameSfxCue.UiOpen ||
               cue == GameSfxCue.UiClose ||
               cue == GameSfxCue.ItemLock ||
               cue == GameSfxCue.Warning;
    }
}
