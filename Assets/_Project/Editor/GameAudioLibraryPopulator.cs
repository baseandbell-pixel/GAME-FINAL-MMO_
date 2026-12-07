#if UNITY_EDITOR
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

/// <summary>
/// ผูกไฟล์เสียงจริงทั้งหมดจากโฟลเดอร์ Assets/Game Audio/เสียง/ และ BGM เข้าสู่
/// Assets/_Project/Resources/Audio/GameAudioLibrary.asset อัตโนมัติ (ครบ 30 ช่องหลัก + 6 ช่องเสริม + Multi-Clip Variations + 4 โซน BGM)
/// </summary>
[InitializeOnLoad]
public static class GameAudioLibraryPopulator
{
    private const string LibraryAssetPath = "Assets/_Project/Resources/Audio/GameAudioLibrary.asset";
    private const string RootSound = "Assets/Game Audio/เสียง/Sound Effects/Sound";
    private const string RootBeam = "Assets/Game Audio/เสียง/Vfx Sound(Beam)-20261206T143029Z-1-001/Vfx Sound(Beam)";
    private const string RootAurelia = "Assets/Game Audio/เสียง/Aurelia sound/Aurelia sound";
    private const string RootElara = "Assets/Game Audio/เสียง/Elrara Sound/Elrara";

    static GameAudioLibraryPopulator()
    {
        EditorApplication.delayCall += SyncIfMissingClips;
    }

    private static void SyncIfMissingClips()
    {
        var lib = AssetDatabase.LoadAssetAtPath<GameAudioLibrary>(LibraryAssetPath);
        if (lib == null || !lib.swordSwing.HasAnyClip() || !lib.lowHpHeartbeat.HasAnyClip())
        {
            PopulateAllAudioClips();
        }
    }

    [MenuItem("Tools/Audio/Sync GameAudioLibrary (All Real Game Audio Clips)")]
    public static void PopulateAllAudioClips()
    {
        string dir = Path.GetDirectoryName(LibraryAssetPath);
        if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
            Directory.CreateDirectory(dir);

        var lib = AssetDatabase.LoadAssetAtPath<GameAudioLibrary>(LibraryAssetPath);
        if (lib == null)
        {
            lib = ScriptableObject.CreateInstance<GameAudioLibrary>();
            AssetDatabase.CreateAsset(lib, LibraryAssetPath);
        }

        // 1. UI Channel (คงช่อง uiClick/uiHover/uiOpen/uiClose เป็น null เพื่อให้ GameAudioManager ใช้เสียง UI โทนอุ่นดั้งเดิมแทนคลิปเสียงสูง)
        lib.uiClick = new GameSfxEntry { clip = null, variations = null, volume = 0.85f, pitchMin = 0.97f, pitchMax = 1.03f };
        lib.uiHover = new GameSfxEntry { clip = null, variations = null, volume = 0.60f, pitchMin = 0.98f, pitchMax = 1.03f };
        lib.uiOpen = new GameSfxEntry { clip = null, variations = null, volume = 0.80f, pitchMin = 0.98f, pitchMax = 1.02f };
        lib.uiClose = new GameSfxEntry { clip = null, variations = null, volume = 0.80f, pitchMin = 0.98f, pitchMax = 1.02f };
        lib.itemLock = BuildEntry(0.85f, 0.96f, 1.04f, $"{RootSound}/ItemLock.mp3");
        lib.warning = BuildEntry(0.90f, 0.97f, 1.03f, $"{RootSound}/Werning.mp3");

        // 2. Town, Shop & Blacksmith
        lib.shopBuy = BuildEntry(0.90f, 0.97f, 1.03f, $"{RootBeam}/01-Shop Buy/ShopBuy.mp3");
        lib.shopSell = BuildEntry(0.90f, 0.96f, 1.04f, $"{RootBeam}/02-Shop Sell/ShopSell1.mp3", $"{RootBeam}/02-Shop Sell/ShopSell2.mp3");
        lib.shopBuyback = BuildEntry(0.90f, 0.97f, 1.03f, $"{RootBeam}/03-Shop Buy Back/Shop Buy Back.mp3");
        lib.forgeAttempt = BuildEntry(0.95f, 0.96f, 1.04f, $"{RootBeam}/04-ForgeAttempt/ForgeAttempt.mp3");
        lib.forgeSuccess = BuildEntry(1.00f, 0.97f, 1.03f, $"{RootBeam}/05-ForgeSuccess/ForgeSuccess1.mp3", $"{RootBeam}/05-ForgeSuccess/ForgeSuccess2.mp3", $"{RootBeam}/05-ForgeSuccess/ForgeSuccess3.mp3");
        lib.forgeFail = BuildEntry(0.95f, 0.96f, 1.04f, $"{RootBeam}/06-ForgeFail/ForgeFail1.mp3", $"{RootBeam}/06-ForgeFail/ForgeFail2.mp3");
        lib.safeZoneWarp = BuildEntry(0.92f, 0.97f, 1.03f, $"{RootBeam}/07-SafeZoneWarp/SafeZoneWarp1.mp3", $"{RootBeam}/07-SafeZoneWarp/SafezoneWarp2.mp3", $"{RootSound}/เทเลพอร์ต.wav");

        // 3. Player Action & Combat
        lib.swordSwing = BuildEntry(0.88f, 0.94f, 1.06f,
            $"{RootBeam}/08-SwordSwing/SwordSwing1.mp3",
            $"{RootBeam}/08-SwordSwing/SwordSwing2 LowP1.mp3",
            $"{RootBeam}/08-SwordSwing/SwordSwing3 LowP2.mp3",
            $"{RootBeam}/08-SwordSwing/SwordSwing4 HighP1.mp3",
            $"{RootBeam}/08-SwordSwing/SwordSwing5 HighP2.mp3");
        lib.swordHit = BuildEntry(0.95f, 0.94f, 1.06f,
            $"{RootBeam}/09-SwordHit/SwordHit1.mp3",
            $"{RootBeam}/09-SwordHit/SwordHit2.mp3",
            $"{RootBeam}/09-SwordHit/SwordHit3.mp3");
        lib.blockHit = BuildEntry(0.92f, 0.95f, 1.05f, $"{RootBeam}/10-BlockHit/BlockHit.mp3", $"{RootSound}/บล็อกโล่.wav");
        lib.perfectParry = BuildEntry(1.00f, 0.97f, 1.04f, $"{RootBeam}/11-Perfect Parry/Perfect Parry.mp3", $"{RootBeam}/11-Perfect Parry/Perfect Parry HighP1.mp3");
        lib.dodgeRoll = BuildEntry(0.85f, 0.95f, 1.05f, $"{RootBeam}/12-Dodge Roll/DodgeRoll.wav");
        lib.levelUp = BuildEntry(1.00f, 0.99f, 1.02f, $"{RootBeam}/13-LevelUp!/LevelUp1.wav", $"{RootBeam}/13-LevelUp!/LevelUp2.mp3");
        lib.playerDeath = BuildEntry(1.00f, 0.98f, 1.02f, $"{RootBeam}/14.1-Player Death/Player Death.wav");

        // 3B. Aurelia Skills
        lib.skill1Swing = BuildEntry(0.95f, 0.96f, 1.04f, $"{RootAurelia}/Swing.MP3");
        lib.skill2Slam = BuildEntry(1.00f, 0.96f, 1.04f, $"{RootAurelia}/Ground Slam.mp3");
        lib.skillEmpoweredCast = BuildEntry(1.00f, 0.97f, 1.03f, $"{RootAurelia}/Empowered.MP3");
        lib.valorFullReady = BuildEntry(0.95f, 0.98f, 1.02f, $"{RootAurelia}/Valor Ready.MP3");
        lib.sunderApply = BuildEntry(0.92f, 0.96f, 1.04f, $"{RootAurelia}/Sunder.mp3");

        // 3C. Elara Mage, Skill 3 & Movement
        lib.mageBoltCast = BuildEntry(0.85f, 0.95f, 1.06f, $"{RootElara}/BoltCast.MP3", $"{RootSound}/เสียงยิง/1.mp3", $"{RootSound}/เสียงยิง/2.mp3", $"{RootSound}/เสียงยิง/3.mp3");
        lib.mageBoltHit = BuildEntry(0.90f, 0.95f, 1.05f, $"{RootElara}/BoltHit.MP3", $"{RootSound}/เสียงโดนมอน/1.mp3", $"{RootSound}/เสียงโดนมอน/2.mp3");
        lib.mageNovaCast = BuildEntry(0.95f, 0.96f, 1.04f, $"{RootElara}/NovaCast.MP3", $"{RootSound}/Icemagic/Ice1.mp3", $"{RootSound}/Icemagic/Ice2.mp3", $"{RootSound}/Icemagic/Ice3.mp3");
        lib.mageCometCast = BuildEntry(1.00f, 0.96f, 1.04f, $"{RootElara}/CometCast.MP3", $"{RootSound}/อุกกาบาต/ตอนยิง.wav");
        lib.skill3Cast = BuildEntry(0.95f, 0.97f, 1.03f, $"{RootElara}/Skill3Cast/Solar Bastion.mp3");
        lib.footstep = BuildEntry(0.46f, 0.96f, 1.03f, $"{RootElara}/Footstep/Ground/GroundWalk.MP3");

        // 3D. Specialized Extra Channels
        lib.skill3SolarBastion = BuildEntry(0.95f, 0.97f, 1.03f, $"{RootElara}/Skill3Cast/Solar Bastion.mp3");
        lib.skill3AstralBlink = BuildEntry(0.95f, 0.97f, 1.03f, $"{RootElara}/Skill3Cast/Astral Blink.MP3");
        lib.cometImpact = BuildEntry(1.00f, 0.93f, 1.07f,
            $"{RootSound}/อุกกาบาต/ตกระเบิด/ตกระเบิด1.mp3",
            $"{RootSound}/อุกกาบาต/ตกระเบิด/ตกระเบิด2.mp3",
            $"{RootSound}/อุกกาบาต/ตกระเบิด/ตกระเบิด3.mp3",
            $"{RootSound}/อุกกาบาต/ตกระเบิด/ตกระเบิด4.mp3",
            $"{RootSound}/อุกกาบาต/ตกระเบิด/ตกระเบิด5.mp3");
        lib.lowHpHeartbeat = BuildEntry(0.75f, 0.97f, 1.03f,
            $"{RootBeam}/14.2-Heart Beat/Heart Beat1.mp3",
            $"{RootBeam}/14.2-Heart Beat/Heart Beat2.mp3",
            $"{RootBeam}/14.2-Heart Beat/Heart Beat3.mp3");
        lib.footstepSprint = BuildEntry(0.52f, 1.04f, 1.10f, $"{RootElara}/Footstep/Ground/GroundWalk.MP3");
        lib.footstepGrass = BuildEntry(0.46f, 0.96f, 1.04f, $"{RootElara}/Footstep/Grass/GrassWalk.MP3");

        // 4. Zone BGM (แยกเพลง Town/Lobby กับ Open Field/Boss ออกจากกันชัดเจน)
        AudioClip medievalBgm = AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/UI game Most/UI_Assets/Free UI Click Sound Effects Pack/AUDIO/kaazoom-the-piper-full-version-medieval-rpg-g-638392.mp3");
        AudioClip adventureBgm = AssetDatabase.LoadAssetAtPath<AudioClip>($"{RootSound}/เสียงเพลงประกอบเพิ่ม.mp3");
        if (medievalBgm != null)
        {
            lib.bgmLobby = medievalBgm;
            lib.bgmTown = medievalBgm;
        }
        if (adventureBgm != null)
        {
            lib.bgmField = adventureBgm;
            lib.bgmBoss = adventureBgm;
        }
        else if (medievalBgm != null)
        {
            lib.bgmField = medievalBgm;
            lib.bgmBoss = medievalBgm;
        }

        EditorUtility.SetDirty(lib);
        AssetDatabase.SaveAssets();
        Debug.Log("[GameAudioLibraryPopulator] Synced all real Game Audio clips (30 cues + 6 specialized channels + 4 Zone BGMs) into GameAudioLibrary.asset!");
    }

    private static GameSfxEntry BuildEntry(float volume, float pitchMin, float pitchMax, params string[] assetPaths)
    {
        var list = new List<AudioClip>(assetPaths.Length);
        for (int i = 0; i < assetPaths.Length; i++)
        {
            AudioClip c = AssetDatabase.LoadAssetAtPath<AudioClip>(assetPaths[i]);
            if (c != null) list.Add(c);
        }

        return new GameSfxEntry
        {
            clip = list.Count > 0 ? list[0] : null,
            variations = list.Count > 1 ? list.ToArray() : null,
            volume = volume,
            pitchMin = pitchMin,
            pitchMax = pitchMax
        };
    }
}
#endif
