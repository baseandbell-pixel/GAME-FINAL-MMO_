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
    PlayerDeath = 18,

    // Aurelia Skill SFX Channel (คุมระดับเสียงด้วย SFX Slider × Master Slider)
    Skill1Swing = 19,
    Skill2Slam = 20,
    SkillEmpoweredCast = 21,
    ValorFullReady = 22,
    SunderApply = 23,

    // Elara Mage, Skill 3 & Movement SFX Channel (คุมระดับเสียงด้วย SFX Volume × Master Slider)
    MageBoltCast = 24,
    MageBoltHit = 25,
    MageNovaCast = 26,
    MageCometCast = 27,
    Skill3Cast = 28,
    Footstep = 29
}

[Serializable]
public struct GameSfxEntry
{
    public AudioClip clip;
    public AudioClip[] variations;
    [Range(0f, 1.5f)] public float volume;
    [Range(0.5f, 1.5f)] public float pitchMin;
    [Range(0.5f, 1.5f)] public float pitchMax;

    public AudioClip PickRandomClip()
    {
        if (variations != null && variations.Length > 0)
        {
            int start = UnityEngine.Random.Range(0, variations.Length);
            for (int i = 0; i < variations.Length; i++)
            {
                AudioClip cand = variations[(start + i) % variations.Length];
                if (cand != null) return cand;
            }
        }
        return clip;
    }

    public bool HasAnyClip()
    {
        if (clip != null) return true;
        if (variations != null)
        {
            for (int i = 0; i < variations.Length; i++)
                if (variations[i] != null) return true;
        }
        return false;
    }

    public static GameSfxEntry Default => new GameSfxEntry
    {
        clip = null,
        variations = null,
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

    [Header("3B. Aurelia Skill SFX (Controlled by SFX Volume × Master)")]
    public GameSfxEntry skill1Swing = GameSfxEntry.Default;
    public GameSfxEntry skill2Slam = GameSfxEntry.Default;
    public GameSfxEntry skillEmpoweredCast = GameSfxEntry.Default;
    public GameSfxEntry valorFullReady = GameSfxEntry.Default;
    public GameSfxEntry sunderApply = GameSfxEntry.Default;

    [Header("3C. Elara Mage, Skill 3 & Movement SFX (Controlled by SFX Volume × Master)")]
    public GameSfxEntry mageBoltCast = GameSfxEntry.Default;
    public GameSfxEntry mageBoltHit = GameSfxEntry.Default;
    public GameSfxEntry mageNovaCast = GameSfxEntry.Default;
    public GameSfxEntry mageCometCast = GameSfxEntry.Default;
    public GameSfxEntry skill3Cast = GameSfxEntry.Default;
    public GameSfxEntry footstep = GameSfxEntry.Default;

    [Header("3D. Extra Specialized SFX (Hover, Class Skill3, Comet Impact, Heartbeat, Sprint)")]
    public GameSfxEntry uiHover = GameSfxEntry.Default;
    public GameSfxEntry skill3SolarBastion = GameSfxEntry.Default;
    public GameSfxEntry skill3AstralBlink = GameSfxEntry.Default;
    public GameSfxEntry cometImpact = GameSfxEntry.Default;
    public GameSfxEntry lowHpHeartbeat = GameSfxEntry.Default;
    public GameSfxEntry footstepSprint = GameSfxEntry.Default;
    public GameSfxEntry footstepGrass = GameSfxEntry.Default;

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
            GameSfxCue.Skill1Swing => skill1Swing,
            GameSfxCue.Skill2Slam => skill2Slam,
            GameSfxCue.SkillEmpoweredCast => skillEmpoweredCast,
            GameSfxCue.ValorFullReady => valorFullReady,
            GameSfxCue.SunderApply => sunderApply,
            GameSfxCue.MageBoltCast => mageBoltCast,
            GameSfxCue.MageBoltHit => mageBoltHit,
            GameSfxCue.MageNovaCast => mageNovaCast,
            GameSfxCue.MageCometCast => mageCometCast,
            GameSfxCue.Skill3Cast => skill3Cast,
            GameSfxCue.Footstep => footstep,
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
