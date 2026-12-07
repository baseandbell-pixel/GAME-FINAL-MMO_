#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Fusion;
using Unity.AI.Navigation;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.SceneManagement;

/// <summary>
/// Production Builder &amp; World Integrator for all 5 New World Bosses (7 Boss Prefabs total, including The Unknown's 3 sizes),
/// their unique animation overrides, URP-safe materials, custom Boss HUD themes, Boss Zones, and Teleport Waystones in Dev_Kulpat.unity!
///
/// Arenas wired from FinalTestv1:
///   1. A_Boss_Altar_Arena           -> Purple Eater (SoulEater Dragon) + Waystone (BossOgre safely relocated to A_Corrupted_Stone_Ruins if overlapping)
///   2. Snow_Boss_Arena              -> The Unknown Trio (Small + Medium + Large) + Waystone
///   3. B_1_SE_Ancient_Temple_Arena  -> Minotaur (Colosseum Warbull) + Waystone
///   4. Red_Boss_Arena               -> DragonFly (Inferno Sky Dragon) + Waystone
///   5. B_2_West_Swamp_Landmarks     -> Lord of the Death (Sovereign of the Boneyard) + Waystone
/// </summary>
public static class FiveBossesWorldBuilder
{
    private const string SystemRoot = MonsterAnimatorBuilder.SystemRoot;
    private const string AnimRoot = MonsterAnimatorBuilder.AnimRoot;
    private const string BaseControllerPath = MonsterAnimatorBuilder.BaseControllerPath;
    private const string MonsterPrefabsRoot = MonsterAnimatorBuilder.MonsterPrefabsRoot;
    private const string ZonePrefabsRoot = MonsterAnimatorBuilder.ZonePrefabsRoot;
    private const string FriendEnemyTemplatePath = MonsterAnimatorBuilder.FriendEnemyTemplatePath;
    private const string WaystonePrefabPath = "Assets/_Project/Prefabs/World/TeleportWaystone.prefab";
    private const string WorldItemPrefabPath = "Assets/_Project/Prefabs/WorldItem.prefab";
    private const string ResourcesItemsRoot = "Assets/_Project/Resources/Items";
    private const string DevKulpatScenePath = "Assets/Scenes/MMORPG_WorldMap.unity";
    private const string LegacyDevKulpatScenePath = "Assets/Scenes/Dev_Kulpat.unity";
    public const string BossAuditReportPath = SystemRoot + "/BossVerificationReport.txt";
    private const string AuditStamp = "5-New-Bosses-Complete-1234-v10";

    // Canonical placeholder clip keys inside AC_Monster_Base.controller
    private const string KeySpawn = "Placeholder_Spawn";
    private const string KeyIdle = "Placeholder_Idle";
    private const string KeyWalk = "Placeholder_Walk";
    private const string KeyRun = "Placeholder_Run";
    private const string KeyCombatIdle = "Placeholder_Combat_Idle";
    private const string KeyGuard = "Placeholder_Guard";
    private const string KeyAttack01 = "Placeholder_Attack_01";
    private const string KeyAttack02 = "Placeholder_Attack_02";
    private const string KeyAttack03 = "Placeholder_Attack_03";
    private const string KeySkillCast = "Placeholder_Skill_Cast";
    private const string KeySkillRelease = "Placeholder_Skill_Release";
    private const string KeyHitReact = "Placeholder_Hit_React";
    private const string KeyStun = "Placeholder_Stun";
    private const string KeyDeath = "Placeholder_Death";

    private struct BossSpec
    {
        public string Id;
        public string SourcePrefabPath;
        public string AnimFolderOrControllerPath;
        public bool ExtractClipsFromController;
        public BossSkillKit SkillKit;
        public string TitleEn;
        public string TitleTh;
        public Color HudAccent;
        public Color SkillVfxColor;
        public float TargetHeight;
        public float RunSpeed;
        public float HealthMult;
        public float DamageMult;
        public int DefenseBonus;
        public float AttackRange;
        public float ImpactDelay;
        public int HitsBeforeGuard;
        public float GuardCooldown;
        public float ReactiveGuardChance;
        public string ClipIdle;
        public string ClipCombatIdle;
        public string ClipWalk;
        public string ClipRun;
        public string ClipGuard;
        public string ClipAttack1;
        public string ClipAttack2;
        public string ClipAttack3;
        public string ClipSkillCast;
        public string ClipSkillRelease;
        public string ClipHit;
        public string ClipDeath;
    }

    private static readonly BossSpec[] AllNewBossSpecs =
    {
        new BossSpec
        {
            Id = "PurpleEater",
            SourcePrefabPath = "Assets/Organ/Models/Prefab/Enemy/Boss/SoulEater/Purple Eater.prefab",
            AnimFolderOrControllerPath = "Assets/Organ/EnemyOG/FourEvilDragonsPBR/Animations/DragonSoulEater",
            ExtractClipsFromController = false,
            SkillKit = BossSkillKit.SoulEaterDragon,
            TitleEn = "Soul-Devouring Dragon",
            TitleTh = "มังกรกินวิญญาณ",
            HudAccent = new Color(0.74f, 0.24f, 1.00f, 1f),
            SkillVfxColor = new Color(0.72f, 0.20f, 1.00f, 1f),
            TargetHeight = 4.20f,
            RunSpeed = 7.2f,
            HealthMult = 1.45f,
            DamageMult = 1.25f,
            DefenseBonus = 4,
            AttackRange = 3.15f,
            ImpactDelay = 0.46f,
            HitsBeforeGuard = 2,
            GuardCooldown = 3.2f,
            ReactiveGuardChance = 0.36f,
            ClipIdle = "Idle",
            ClipCombatIdle = "Idle",
            ClipWalk = "Walk",
            ClipRun = "Run",
            ClipGuard = "Defend",
            ClipAttack1 = "Basic Attack",
            ClipAttack2 = "Tail Attack",
            ClipAttack3 = "Fireball Shoot",
            ClipSkillCast = "Scream",
            ClipSkillRelease = "Fireball Shoot",
            ClipHit = "Get Hit",
            ClipDeath = "Die"
        },
        new BossSpec
        {
            Id = "TheUnknownSmall",
            SourcePrefabPath = "Assets/Organ/Models/Prefab/Enemy/Boss/The Unknown/TheUnknownType1.prefab",
            AnimFolderOrControllerPath = "Assets/Organ/EnemyOG/DemonBoss4/Animations",
            ExtractClipsFromController = false,
            SkillKit = BossSkillKit.UnknownFrostVoid,
            TitleEn = "Frost Void Stalker (Small)",
            TitleTh = "บอสปริศนา ร่างเล็ก",
            HudAccent = new Color(0.28f, 0.88f, 1.00f, 1f),
            SkillVfxColor = new Color(0.22f, 0.88f, 1.00f, 1f),
            TargetHeight = 2.45f,
            RunSpeed = 6.8f,
            HealthMult = 0.36f,
            DamageMult = 0.65f,
            DefenseBonus = 1,
            AttackRange = 2.45f,
            ImpactDelay = 0.44f,
            HitsBeforeGuard = 3,
            GuardCooldown = 5.2f,
            ReactiveGuardChance = 0.18f,
            ClipIdle = "Idle1",
            ClipCombatIdle = "Idle2",
            ClipWalk = "walk1",
            ClipRun = "Run",
            ClipGuard = "Idle3",
            ClipAttack1 = "attack1",
            ClipAttack2 = "attack2",
            ClipAttack3 = "attack3",
            ClipSkillCast = "Rage",
            ClipSkillRelease = "attack4",
            ClipHit = "gethit1",
            ClipDeath = "Death1"
        },
        new BossSpec
        {
            Id = "TheUnknownMedium",
            SourcePrefabPath = "Assets/Organ/Models/Prefab/Enemy/Boss/The Unknown/TheUnknownType2.prefab",
            AnimFolderOrControllerPath = "Assets/Organ/EnemyOG/DemonBoss4/Animations",
            ExtractClipsFromController = false,
            SkillKit = BossSkillKit.UnknownFrostVoid,
            TitleEn = "Frost Void Sentinel (Medium)",
            TitleTh = "บอสปริศนา ร่างกลาง",
            HudAccent = new Color(0.26f, 0.78f, 1.00f, 1f),
            SkillVfxColor = new Color(0.22f, 0.84f, 1.00f, 1f),
            TargetHeight = 3.30f,
            RunSpeed = 6.5f,
            HealthMult = 0.48f,
            DamageMult = 0.78f,
            DefenseBonus = 2,
            AttackRange = 2.70f,
            ImpactDelay = 0.46f,
            HitsBeforeGuard = 3,
            GuardCooldown = 4.8f,
            ReactiveGuardChance = 0.20f,
            ClipIdle = "Idle1",
            ClipCombatIdle = "Idle2",
            ClipWalk = "walk1",
            ClipRun = "Run",
            ClipGuard = "Idle3",
            ClipAttack1 = "attack2",
            ClipAttack2 = "attack3",
            ClipAttack3 = "attack4",
            ClipSkillCast = "Rage",
            ClipSkillRelease = "attack4",
            ClipHit = "gethit2",
            ClipDeath = "Death2"
        },
        new BossSpec
        {
            Id = "TheUnknownLarge",
            SourcePrefabPath = "Assets/Organ/Models/Prefab/Enemy/Boss/The Unknown/TheUnknownType3.prefab",
            AnimFolderOrControllerPath = "Assets/Organ/EnemyOG/DemonBoss4/Animations",
            ExtractClipsFromController = false,
            SkillKit = BossSkillKit.UnknownFrostVoid,
            TitleEn = "Frost Void Overlord (Large)",
            TitleTh = "บอสปริศนา ร่างใหญ่",
            HudAccent = new Color(0.32f, 0.66f, 1.00f, 1f),
            SkillVfxColor = new Color(0.26f, 0.76f, 1.00f, 1f),
            TargetHeight = 4.35f,
            RunSpeed = 6.2f,
            HealthMult = 0.66f,
            DamageMult = 0.90f,
            DefenseBonus = 2,
            AttackRange = 2.85f,
            ImpactDelay = 0.48f,
            HitsBeforeGuard = 3,
            GuardCooldown = 4.5f,
            ReactiveGuardChance = 0.22f,
            ClipIdle = "Idle1",
            ClipCombatIdle = "Idle2",
            ClipWalk = "walk1",
            ClipRun = "Run",
            ClipGuard = "Idle3",
            ClipAttack1 = "attack1",
            ClipAttack2 = "attack3",
            ClipAttack3 = "attack4",
            ClipSkillCast = "Rage",
            ClipSkillRelease = "attack4",
            ClipHit = "gethit3",
            ClipDeath = "Death3"
        },
        new BossSpec
        {
            Id = "Minotaur",
            SourcePrefabPath = "Assets/Organ/Models/Prefab/Enemy/Boss/Minotaur/minotaur1.prefab",
            AnimFolderOrControllerPath = "Assets/Organ/EnemyOG/minotaur1/Animations",
            ExtractClipsFromController = false,
            SkillKit = BossSkillKit.MinotaurWarbull,
            TitleEn = "Colosseum Warbull",
            TitleTh = "กระทิงยักษ์โคลอสเซียม",
            HudAccent = new Color(0.96f, 0.48f, 0.16f, 1f),
            SkillVfxColor = new Color(1.00f, 0.42f, 0.12f, 1f),
            TargetHeight = 5.20f,
            RunSpeed = 7.8f,
            HealthMult = 1.48f,
            DamageMult = 1.26f,
            DefenseBonus = 4,
            AttackRange = 3.30f,
            ImpactDelay = 0.46f,
            HitsBeforeGuard = 3,
            GuardCooldown = 3.4f,
            ReactiveGuardChance = 0.32f,
            ClipIdle = "idle",
            ClipCombatIdle = "idle",
            ClipWalk = "walk_forward",
            ClipRun = "run",
            ClipGuard = "idle",
            ClipAttack1 = "attack1",
            ClipAttack2 = "attack2",
            ClipAttack3 = "attack3",
            ClipSkillCast = "attack4_kick",
            ClipSkillRelease = "attack5_kick",
            ClipHit = "hit_1",
            ClipDeath = "death"
        },
        new BossSpec
        {
            Id = "DragonFly",
            SourcePrefabPath = "Assets/Organ/Models/Prefab/Enemy/Boss/DragonFly/Red.prefab",
            AnimFolderOrControllerPath = "Assets/Organ/EnemyOG/FourEvilDragonsPBR/Animations/DragonUsurper",
            ExtractClipsFromController = false,
            SkillKit = BossSkillKit.DragonFlyInferno,
            TitleEn = "Inferno Sky Dragon",
            TitleTh = "มังกรเพลิงเวหา",
            HudAccent = new Color(1.00f, 0.28f, 0.10f, 1f),
            SkillVfxColor = new Color(1.00f, 0.34f, 0.08f, 1f),
            TargetHeight = 4.45f,
            RunSpeed = 7.4f,
            HealthMult = 1.50f,
            DamageMult = 1.28f,
            DefenseBonus = 4,
            AttackRange = 3.15f,
            ImpactDelay = 0.46f,
            HitsBeforeGuard = 2,
            GuardCooldown = 3.2f,
            ReactiveGuardChance = 0.36f,
            ClipIdle = "FlyIdle",
            ClipCombatIdle = "FlyIdle",
            ClipWalk = "FlyGlide",
            ClipRun = "FlyForward",
            ClipGuard = "FlyIdle",
            ClipAttack1 = "attackHand",
            ClipAttack2 = "attackMouth",
            ClipAttack3 = "FlyFlame",
            ClipSkillCast = "Scream",
            ClipSkillRelease = "FlyFlame",
            ClipHit = "getHit",
            ClipDeath = "Die"
        },
        new BossSpec
        {
            Id = "LordOfDeath",
            SourcePrefabPath = "Assets/Organ/Models/Prefab/Enemy/Boss/Lord Of Death/Lord of the Death.prefab",
            AnimFolderOrControllerPath = "Assets/Organ/Models/Prefab/Enemy/Boss/Lord Of Death/Lord.controller",
            ExtractClipsFromController = true,
            SkillKit = BossSkillKit.LordOfDeathNecro,
            TitleEn = "Sovereign of the Boneyard",
            TitleTh = "จ้าวแห่งความตาย",
            HudAccent = new Color(0.26f, 0.96f, 0.56f, 1f),
            SkillVfxColor = new Color(0.22f, 0.95f, 0.52f, 1f),
            TargetHeight = 3.85f,
            RunSpeed = 7.0f,
            HealthMult = 1.60f,
            DamageMult = 1.32f,
            DefenseBonus = 5,
            AttackRange = 3.05f,
            ImpactDelay = 0.46f,
            HitsBeforeGuard = 2,
            GuardCooldown = 3.0f,
            ReactiveGuardChance = 0.40f,
            ClipIdle = "Idle",
            ClipCombatIdle = "Idle",
            ClipWalk = "Walk",
            ClipRun = "Run",
            ClipGuard = "Charge",
            ClipAttack1 = "Attack1",
            ClipAttack2 = "Attack Melee",
            ClipAttack3 = "Charge Attack",
            ClipSkillCast = "Charge",
            ClipSkillRelease = "Casting Attack",
            ClipHit = "Hit",
            ClipDeath = "Dead"
        }
    };

    private static bool _autoScheduled;

    [InitializeOnLoadMethod]
    private static void AutoBuildFiveBossesOnce()
    {
        if (_autoScheduled) return;
        _autoScheduled = true;

        EditorApplication.delayCall += () =>
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) return;
            bool alreadyBuilt = File.Exists(BossAuditReportPath) &&
                                File.ReadAllText(BossAuditReportPath).Contains(AuditStamp);
            if (!alreadyBuilt)
            {
                BuildAndPlaceAllFiveBosses(openAndSaveDevScene: true);
            }
        };
    }

    [MenuItem("Tools/ระบบมอนสเตอร์ (Monster System)/7. ★ บิลด์บอสใหม่ 5 ตัว + วาง 5 ลาน & เสาวาร์ปลงฉาก Dev_Kulpat")]
    public static void BuildAndPlaceAllFiveBossesMenu()
    {
        BuildAndPlaceAllFiveBosses(openAndSaveDevScene: true);
    }

    public static void BuildAndPlaceAllFiveBosses(bool openAndSaveDevScene)
    {
        try
        {
            AnimatorController baseCtrl = AssetDatabase.LoadAssetAtPath<AnimatorController>(BaseControllerPath);
            if (baseCtrl == null)
            {
                Debug.LogError($"[FiveBosses] Missing base controller at '{BaseControllerPath}'.");
                return;
            }

            // 0. Remove deprecated bonus Elite Bosses (ThreeDemons & AncientGolem) from MonsterSystem & Resources/Items
            RemoveDeprecatedElitesFromAssets();

            // 1. Ensure all Boss Signature Drop ItemData assets exist inside Resources/Items/ (auto-loaded by ItemRegistry!)
            Dictionary<string, ItemData> bossItems = EnsureAllBossSignatureItems();

            // 2. Build all 7 Boss Prefabs, Configs & AOCs (5 World Bosses, including The Unknown's 3 sizes)
            for (int i = 0; i < AllNewBossSpecs.Length; i++)
            {
                BuildSingleBossFromSpec(AllNewBossSpecs[i], baseCtrl, bossItems);
            }
            EnsureLegacyBossOgreDrops(bossItems);
            EnsureNormalMonsterDrops(bossItems);

            // 3. Build all 5 Boss Zone Prefabs (in the same folder as normal monster zones!)
            BuildBossZonePrefab("PurpleEater", "Enemy_PurpleEater", null, spawnCount: 1, slotSpacing: 10f, territoryRadius: 24f, minLvl: 24, maxLvl: 27, displayName: "Purple Eater");
            BuildBossZonePrefab("TheUnknown", "Enemy_TheUnknownLarge",
                new[] { "Enemy_TheUnknownLarge", "Enemy_TheUnknownMedium", "Enemy_TheUnknownSmall" },
                spawnCount: 3, slotSpacing: 11f, territoryRadius: 24f, minLvl: 22, maxLvl: 26, displayName: "The Unknown");
            BuildBossZonePrefab("Minotaur", "Enemy_Minotaur", null, spawnCount: 1, slotSpacing: 10f, territoryRadius: 26f, minLvl: 21, maxLvl: 24, displayName: "Minotaur");
            BuildBossZonePrefab("DragonFly", "Enemy_DragonFly", null, spawnCount: 1, slotSpacing: 10f, territoryRadius: 24f, minLvl: 25, maxLvl: 28, displayName: "Dragon Fly");
            BuildBossZonePrefab("LordOfDeath", "Enemy_LordOfDeath", null, spawnCount: 1, slotSpacing: 10f, territoryRadius: 26f, minLvl: 26, maxLvl: 30, displayName: "Lord of the Death");

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            // 3. Place all Boss/Elite Zones, Outside-Entrance Waystones & 5 Boss Quests into Assets/Scenes/Dev_Kulpat.unity
            string sceneSummary = string.Empty;
            if (openAndSaveDevScene)
            {
                sceneSummary = PlaceAllFiveArenasInDevKulpatScene(bossItems);
            }

            // 4. Rebuild Photon Fusion Prefab Table so all 7 new Boss NetworkObjects register cleanly!
            try { EditorApplication.ExecuteMenuItem("Tools/Fusion/Rebuild Prefab Table"); }
            catch (Exception ex) { Debug.LogWarning($"[FiveBosses] Rebuild Fusion Prefab Table warning: {ex.Message}"); }

            // 5. Run thorough verification & write BossVerificationReport.txt
            VerifyAllFiveBosses(sceneSummary);
        }
        catch (Exception ex)
        {
            Debug.LogError($"[FiveBosses] Build failed: {ex}");
        }
    }

    private static void BuildSingleBossFromSpec(BossSpec spec, AnimatorController baseCtrl, Dictionary<string, ItemData> bossItems)
    {
        GameObject srcPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(spec.SourcePrefabPath);
        if (srcPrefab == null)
        {
            Debug.LogError($"[FiveBosses] Source prefab not found: '{spec.SourcePrefabPath}'");
            return;
        }

        string animDir = $"{AnimRoot}/{spec.Id}";
        EnsureFolder(animDir);
        EnsureFolder(MonsterPrefabsRoot);

        // 1. Ensure Idle/Walk/Run/Guard FBX clips have loopTime = true (fixes Minotaur & TheUnknown stride-freeze!)
        if (!spec.ExtractClipsFromController)
            EnsureLocomotionClipsLooped(spec.AnimFolderOrControllerPath);

        // 2. Collect real AnimationClips from either the FBX folder or the existing AnimatorController (for Lord.controller)
        var clipLookup = spec.ExtractClipsFromController
            ? ExtractClipsFromController(spec.AnimFolderOrControllerPath)
            : ExtractClipsFromFolder(spec.AnimFolderOrControllerPath);

        AnimationClip fallbackIdle = FindClip(clipLookup, spec.ClipIdle) ?? FirstAnyClip(clipLookup);
        if (fallbackIdle == null)
        {
            Debug.LogError($"[FiveBosses] No animation clips found for '{spec.Id}' at '{spec.AnimFolderOrControllerPath}'.");
            return;
        }

        AnimationClip cIdle = FindClip(clipLookup, spec.ClipIdle) ?? fallbackIdle;
        AnimationClip cCombatIdle = FindClip(clipLookup, spec.ClipCombatIdle) ?? cIdle;
        AnimationClip cWalk = FindClip(clipLookup, spec.ClipWalk) ?? cIdle;
        AnimationClip cRun = FindClip(clipLookup, spec.ClipRun) ?? cWalk;
        AnimationClip cGuard = FindClip(clipLookup, spec.ClipGuard) ?? cCombatIdle;
        AnimationClip cAtk1 = FindClip(clipLookup, spec.ClipAttack1) ?? cIdle;
        AnimationClip cAtk2 = FindClip(clipLookup, spec.ClipAttack2) ?? cAtk1;
        AnimationClip cAtk3 = FindClip(clipLookup, spec.ClipAttack3) ?? cAtk2;
        AnimationClip cSkillCast = FindClip(clipLookup, spec.ClipSkillCast) ?? cCombatIdle;
        AnimationClip cSkillRel = FindClip(clipLookup, spec.ClipSkillRelease) ?? cAtk3;
        AnimationClip cHit = FindClip(clipLookup, spec.ClipHit) ?? cCombatIdle;
        AnimationClip cDeath = FindClip(clipLookup, spec.ClipDeath) ?? cHit;

        // 2. Build/Update AOC_<Id>.overrideController
        string aocPath = $"{animDir}/AOC_{spec.Id}.overrideController";
        AnimatorOverrideController aoc = AssetDatabase.LoadAssetAtPath<AnimatorOverrideController>(aocPath);
        if (aoc == null)
        {
            aoc = new AnimatorOverrideController(baseCtrl);
            AssetDatabase.CreateAsset(aoc, aocPath);
        }
        else
        {
            aoc.runtimeAnimatorController = baseCtrl;
        }

        var overrides = new List<KeyValuePair<AnimationClip, AnimationClip>>();
        aoc.GetOverrides(overrides);
        for (int i = 0; i < overrides.Count; i++)
        {
            AnimationClip key = overrides[i].Key;
            if (key == null) continue;
            AnimationClip mapped = key.name switch
            {
                KeySpawn => cIdle,
                KeyIdle => cIdle,
                KeyWalk => cWalk,
                KeyRun => cRun,
                KeyCombatIdle => cCombatIdle,
                KeyGuard => cGuard,
                KeyAttack01 => cAtk1,
                KeyAttack02 => cAtk2,
                KeyAttack03 => cAtk3,
                KeySkillCast => cSkillCast,
                KeySkillRelease => cSkillRel,
                KeyHitReact => cHit,
                KeyStun => cHit,
                KeyDeath => cDeath,
                _ => cIdle
            };
            overrides[i] = new KeyValuePair<AnimationClip, AnimationClip>(key, mapped);
        }
        aoc.ApplyOverrides(overrides);
        EditorUtility.SetDirty(aoc);

        // 3. Build/Update Config_<Id>.asset
        string cfgPath = $"{animDir}/Config_{spec.Id}.asset";
        MonsterAnimationConfig cfg = AssetDatabase.LoadAssetAtPath<MonsterAnimationConfig>(cfgPath);
        if (cfg == null)
        {
            cfg = ScriptableObject.CreateInstance<MonsterAnimationConfig>();
            AssetDatabase.CreateAsset(cfg, cfgPath);
        }
        cfg.monsterName = spec.Id;
        cfg.archetype = MonsterArchetype.Brute;
        cfg.isBoss = true;
        cfg.bossSkillKit = spec.SkillKit;
        cfg.bossTitleEn = spec.TitleEn;
        cfg.bossTitleTh = spec.TitleTh;
        cfg.bossHudAccentColor = spec.HudAccent;
        cfg.bossSkillVfxColor = spec.SkillVfxColor;
        cfg.targetWorldHeight = spec.TargetHeight;
        cfg.healthMultiplier = spec.HealthMult;
        cfg.damageMultiplier = spec.DamageMult;
        cfg.defenseBonus = spec.DefenseBonus;
        cfg.attackRange = spec.AttackRange;
        cfg.attackImpactDelay = spec.ImpactDelay;
        cfg.counterImpactDelay = Mathf.Max(0.38f, spec.ImpactDelay - 0.04f);
        cfg.canFlinch = false;
        cfg.attackVariantCount = 3;
        cfg.skillVariantCount = 2;
        cfg.lockHipsXZInPlace = true;
        cfg.enableHitFlash = true;
        cfg.goldDropChancePercent = 100f;
        switch (spec.Id)
        {
            case "Minotaur": cfg.minGold = 420; cfg.maxGold = 620; break;
            case "TheUnknownSmall": cfg.minGold = 160; cfg.maxGold = 240; break;
            case "TheUnknownMedium": cfg.minGold = 200; cfg.maxGold = 290; break;
            case "TheUnknownLarge": cfg.minGold = 260; cfg.maxGold = 360; break;
            case "PurpleEater": cfg.minGold = 550; cfg.maxGold = 800; break;
            case "DragonFly": cfg.minGold = 620; cfg.maxGold = 900; break;
            case "LordOfDeath": cfg.minGold = 750; cfg.maxGold = 1150; break;
            case "DemonBlue":
            case "DemonBrown":
            case "DemonRed": cfg.minGold = 140; cfg.maxGold = 210; break;
            case "AncientGolem": cfg.minGold = 380; cfg.maxGold = 540; break;
            default: cfg.minGold = 450; cfg.maxGold = 700; break;
        }
        AssignBossSignatureLootTable(cfg, spec.Id, bossItems);
        EditorUtility.SetDirty(cfg);

        // 4. Build/Update Enemy_<Id>.prefab In-Place (preserving GUID & MonsterEnemyNPC FileID!)
        string outPrefabPath = $"{MonsterPrefabsRoot}/Enemy_{spec.Id}.prefab";
        bool existed = File.Exists(outPrefabPath);
        if (!existed)
        {
            if (!AssetDatabase.CopyAsset(FriendEnemyTemplatePath, outPrefabPath))
            {
                Debug.LogError($"[FiveBosses] Failed to copy Enemy template to '{outPrefabPath}'.");
                return;
            }
            AssetDatabase.ImportAsset(outPrefabPath, ImportAssetOptions.ForceUpdate);
        }

        GameObject root = PrefabUtility.LoadPrefabContents(outPrefabPath);
        try
        {
            root.name = $"Enemy_{spec.Id}";

            // Replace base EnemyNPC with MonsterEnemyNPC if needed
            EnemyNPC baseNpc = root.GetComponent<EnemyNPC>();
            MonsterEnemyNPC monsterNpc = root.GetComponent<MonsterEnemyNPC>();
            if (monsterNpc == null)
            {
                if (baseNpc != null) UnityEngine.Object.DestroyImmediate(baseNpc, true);
                monsterNpc = root.AddComponent<MonsterEnemyNPC>();
            }

            // Disable template capsule mesh
            MeshRenderer rootMr = root.GetComponent<MeshRenderer>();
            if (rootMr != null) rootMr.enabled = false;
            var rootNav = root.GetComponent<UnityEngine.AI.NavMeshAgent>();
            if (rootNav != null) rootNav.enabled = false;

            // Remove any prior VisualRoot before attaching fresh boss visual
            for (int c = root.transform.childCount - 1; c >= 0; c--)
            {
                Transform ch = root.transform.GetChild(c);
                if (ch.name == "VisualRoot" || ch.name.StartsWith("Visual_"))
                    UnityEngine.Object.DestroyImmediate(ch.gameObject);
            }

            // Instantiate teammate's exact Boss Prefab as VisualRoot (preserving Avatar, Materials, Weapons, Staff!)
            GameObject visual = (GameObject)PrefabUtility.InstantiatePrefab(srcPrefab);
            PrefabUtility.UnpackPrefabInstance(visual, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
            visual.name = "VisualRoot";
            visual.transform.SetParent(root.transform, false);
            visual.transform.localPosition = Vector3.zero;
            visual.transform.localRotation = Quaternion.identity;

            // Remove any stray physics colliders/rigidbodies on the visual child so root CapsuleCollider owns physics cleanly
            foreach (Collider vc in visual.GetComponentsInChildren<Collider>(true))
                UnityEngine.Object.DestroyImmediate(vc);
            foreach (Rigidbody vrb in visual.GetComponentsInChildren<Rigidbody>(true))
                UnityEngine.Object.DestroyImmediate(vrb);

            // Ensure Animator exists, keeps its Avatar (critical for Humanoid LordOfDeath/AncientGolem & Generic Dragons/Minotaur!), and uses AOC
            Animator visAnim = visual.GetComponentInChildren<Animator>(true);
            if (visAnim == null) visAnim = visual.AddComponent<Animator>();

            // CRITICAL FIX for 3Demon (Imp Blue/Brown/Red): Imp.fbx rig root is named 'metarig.004' while Imp/Animations/*.anim curves target 'metarig.002'!
            // Renaming metarig.004 -> metarig.002 and clearing Generic Avatar binds 100% of animation curves directly to the bones (zero frozen T-pose!).
            if (spec.SkillKit == BossSkillKit.ThreeDemonsElite)
            {
                Transform rig004 = FindChildRecursive(visual.transform, "metarig.004");
                if (rig004 != null) rig004.name = "metarig.002";
                visAnim.avatar = null;
            }

            visAnim.runtimeAnimatorController = aoc;
            visAnim.applyRootMotion = false;
            visAnim.cullingMode = AnimatorCullingMode.AlwaysAnimate;

            // Ensure all renderers use URP-safe Lit materials with _EMISSION enabled (prevents pink materials in URP/Build!)
            // Also enable updateWhenOffscreen on SkinnedMeshRenderers so giant 3.5-4.2m dragons/bosses never pop invisible up close!
            Renderer[] renderers = visual.GetComponentsInChildren<Renderer>(true);
            for (int r = 0; r < renderers.Length; r++)
            {
                if (renderers[r] is SkinnedMeshRenderer smr)
                    smr.updateWhenOffscreen = true;
            }
            EnsureUrpMaterialsOnRenderers(renderers, spec.Id);

            // Sample Idle clip once so SkinnedMeshRenderer bounds reflect real standing posture (not T-Pose/zero bounds!)
            if (cIdle != null && visAnim != null)
                cIdle.SampleAnimation(visAnim.gameObject, 0f);

            // Compute exact visual bounds & scale to TargetHeight, seated flush at root bottom (CapsuleCollider bottom)
            Bounds b = ComputeCombinedRendererBounds(renderers);
            float rawHeight = Mathf.Max(0.25f, b.size.y);
            float scaleMult = spec.TargetHeight / rawHeight;
            visual.transform.localScale = visual.transform.localScale * scaleMult;
            if (cIdle != null && visAnim != null)
                cIdle.SampleAnimation(visAnim.gameObject, 0f);

            // Recompute exact feet Y using REAL Foot/Toe Bones first (prevents wings/axe/tail from making bosses float or sink!)
            float feetWorldY = ComputeExactFeetWorldY(visual.transform, visAnim, renderers);
            CapsuleCollider cap = root.GetComponent<CapsuleCollider>();
            if (cap == null) cap = root.AddComponent<CapsuleCollider>();
            float rootScaleY = Mathf.Max(0.01f, root.transform.localScale.y);
            float capWorldHeight = Mathf.Clamp(spec.TargetHeight * 0.90f, 2.0f, 4.8f);
            cap.height = capWorldHeight / rootScaleY;
            cap.radius = Mathf.Clamp(spec.TargetHeight * 0.23f, 0.55f, 1.35f) / Mathf.Max(0.01f, root.transform.localScale.x);
            cap.center = Vector3.zero;

            float capsuleBottomWorldY = root.transform.position.y - (cap.height * 0.5f * rootScaleY);
            float deltaY = capsuleBottomWorldY - feetWorldY;
            visual.transform.position += new Vector3(0f, deltaY, 0f);

            // Wire MonsterAnimatorBridge
            MonsterAnimatorBridge bridge = root.GetComponent<MonsterAnimatorBridge>();
            if (bridge == null) bridge = root.AddComponent<MonsterAnimatorBridge>();
            var bridgeSo = new SerializedObject(bridge);
            SetObjProp(bridgeSo, "animator", visAnim);
            SetObjProp(bridgeSo, "config", cfg);
            SetObjProp(bridgeSo, "visualRoot", visual.transform);
            SerializedProperty rendArr = bridgeSo.FindProperty("visualRenderers");
            if (rendArr != null && rendArr.isArray)
            {
                rendArr.arraySize = renderers.Length;
                for (int r = 0; r < renderers.Length; r++)
                    rendArr.GetArrayElementAtIndex(r).objectReferenceValue = renderers[r];
            }
            bridgeSo.ApplyModifiedPropertiesWithoutUndo();

            // Wire MonsterEnemyNPC fields
            var npcSo = new SerializedObject(monsterNpc);
            SetObjProp(npcSo, "animatorBridge", bridge);
            SetObjProp(npcSo, "animator", null);
            SetObjProp(npcSo, "bodyRenderer", null);
            SetBoolProp(npcSo, "hasRiggedModel", true);
            SetFloatProp(npcSo, "riggedLockPointHeight", Mathf.Clamp(spec.TargetHeight * 0.28f, 0.45f, 1.25f));
            SetFloatProp(npcSo, "riggedOverheadBarHeight", Mathf.Clamp(spec.TargetHeight + 0.65f, 2.6f, 4.9f));
            SetBoolProp(npcSo, "useNavMeshWhenAvailable", false);
            SetFloatProp(npcSo, "AttackRange", spec.AttackRange);
            SetFloatProp(npcSo, "AttackCooldown", 1.75f);
            SetFloatProp(npcSo, "attackImpactDelay", spec.ImpactDelay);
            SetFloatProp(npcSo, "counterImpactDelay", Mathf.Max(0.38f, spec.ImpactDelay - 0.04f));
            SetIntProp(npcSo, "hitsBeforeGuard", spec.HitsBeforeGuard);
            SetFloatProp(npcSo, "guardDuration", 1.70f);
            SetFloatProp(npcSo, "guardCooldown", spec.GuardCooldown);
            SetFloatProp(npcSo, "reactiveGuardChanceOnCooldown", spec.ReactiveGuardChance);
            SetBoolProp(npcSo, "allowLowHpEmergencyGuard", true);
            SetIntProp(npcSo, "guardBonusDefense", 999);
            SetFloatProp(npcSo, "personalAggroRadius", 20.0f);
            SetFloatProp(npcSo, "personalLeashRadius", 40.0f);
            SetFloatProp(npcSo, "walkMoveSpeed", 3.2f);
            SetFloatProp(npcSo, "runMoveSpeed", Mathf.Max(6.6f, spec.RunSpeed));
            SetFloatProp(npcSo, "returnMoveSpeed", 8.8f);
            SetFloatProp(npcSo, "rotationSpeed", 11.5f);
            SetFloatProp(npcSo, "combatStrafeSpeedFactor", 0.88f);
            bool isTrio = spec.SkillKit == BossSkillKit.UnknownFrostVoid || spec.SkillKit == BossSkillKit.ThreeDemonsElite;
            SetFloatProp(npcSo, "bossSlamCooldown", isTrio ? 10.5f : 5.8f);
            SetFloatProp(npcSo, "bossCleaveCooldown", isTrio ? 11.5f : 6.2f);
            SetFloatProp(npcSo, "worldHealthBarLocalY", Mathf.Clamp(spec.TargetHeight * 0.55f + 0.55f, 1.8f, 4.2f));
            SetFloatProp(npcSo, "lockPointLocalY", Mathf.Clamp(spec.TargetHeight * 0.12f, 0.15f, 0.95f));
            npcSo.ApplyModifiedPropertiesWithoutUndo();

            PrefabUtility.SaveAsPrefabAsset(root, outPrefabPath);
            Debug.Log($"[FiveBosses] Built '{outPrefabPath}' (Kit={spec.SkillKit}, Height={spec.TargetHeight:0.00}m, Renderers={renderers.Length}, Avatar={(visAnim.avatar != null ? visAnim.avatar.name : "Generic")}).");
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(root);
        }

        AssetDatabase.ImportAsset(outPrefabPath, ImportAssetOptions.ForceUpdate);
    }

    private static void BuildBossZonePrefab(
        string zoneKey, string mainEnemyName, string[] variantEnemyNames,
        int spawnCount, float slotSpacing, float territoryRadius, int minLvl, int maxLvl, string displayName)
    {
        EnsureFolder(ZonePrefabsRoot);
        string mainPath = $"{MonsterPrefabsRoot}/{mainEnemyName}.prefab";
        EnemyNPC mainNpc = AssetDatabase.LoadAssetAtPath<EnemyNPC>(mainPath);
        if (mainNpc == null)
        {
            Debug.LogError($"[FiveBosses] Cannot build Zone_{zoneKey}: missing '{mainPath}'.");
            return;
        }

        string outPath = $"{ZonePrefabsRoot}/Zone_{zoneKey}.prefab";
        var go = new GameObject($"Zone_{zoneKey}");
        try
        {
            var zone = go.AddComponent<MonsterSpawnZone>();
            var so = new SerializedObject(zone);
            SetObjProp(so, "monsterPrefab", mainNpc);
            if (variantEnemyNames != null && variantEnemyNames.Length > 0)
            {
                SerializedProperty vProp = so.FindProperty("slotVariantPrefabs");
                if (vProp != null && vProp.isArray)
                {
                    vProp.arraySize = variantEnemyNames.Length;
                    for (int i = 0; i < variantEnemyNames.Length; i++)
                    {
                        EnemyNPC vNpc = AssetDatabase.LoadAssetAtPath<EnemyNPC>($"{MonsterPrefabsRoot}/{variantEnemyNames[i]}.prefab");
                        vProp.GetArrayElementAtIndex(i).objectReferenceValue = vNpc;
                    }
                }
            }
            SetIntProp(so, "spawnCount", spawnCount);
            SetFloatProp(so, "slotSpacing", slotSpacing);
            SetFloatProp(so, "territoryRadius", territoryRadius);
            SetBoolProp(so, "useFixedZoneLevel", true);
            SetIntProp(so, "zoneMinLevel", minLvl);
            SetIntProp(so, "zoneMaxLevel", maxLvl);
            SetIntProp(so, "respawnMode", (int)MonsterZoneRespawnMode.CampClearWave);
            SetFloatProp(so, "respawnMinSeconds", 150f);
            SetFloatProp(so, "respawnMaxSeconds", 180f);
            SetFloatProp(so, "antiPopInPlayerRadius", 6.5f);
            SetIntProp(so, "campNumber", 0);
            SetStrProp(so, "campDisplayName", displayName);
            SetBoolProp(so, "showOnWorldMap", true);
            SetBoolProp(so, "spawnRewardChestOnZoneClear", true);
            SetBoolProp(so, "awardClearGold", true);
            SetBoolProp(so, "allowNonMasterFallbackSpawn", false);
            so.ApplyModifiedPropertiesWithoutUndo();

            PrefabUtility.SaveAsPrefabAsset(go, outPath);
            Debug.Log($"[FiveBosses] Saved '{outPath}' (Count={spawnCount}, Lv.{minLvl}-{maxLvl}, Display='{displayName}').");
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(go);
        }
    }

    private static string PlaceAllFiveArenasInDevKulpatScene(Dictionary<string, ItemData> bossItems)
    {
        Scene prevScene = SceneManager.GetActiveScene();
        string prevPath = prevScene.IsValid() ? prevScene.path : string.Empty;
        bool openedTemp = false;

        string targetScenePath = File.Exists(DevKulpatScenePath) ? DevKulpatScenePath : LegacyDevKulpatScenePath;
        if (!prevPath.Equals(targetScenePath, StringComparison.OrdinalIgnoreCase))
        {
            if (!File.Exists(targetScenePath))
            {
                Debug.LogWarning($"[FiveBosses] Scene '{targetScenePath}' not found.");
                return "Scene not found";
            }
            if (!string.IsNullOrEmpty(prevPath) && prevScene.isDirty)
                EditorSceneManager.SaveScene(prevScene);
            EditorSceneManager.OpenScene(targetScenePath, OpenSceneMode.Single);
            openedTemp = true;
        }

        var log = new StringBuilder();
        try
        {
            GameObject worldRoot = GameObject.Find("MMORPG_Map_V4_Final") ?? GameObject.Find("FinalTestv1");
            if (worldRoot == null)
            {
                Debug.LogError($"[FiveBosses] Could not find 'MMORPG_Map_V4_Final' or 'FinalTestv1' inside {targetScenePath}!");
                return "World map root missing";
            }

            // Ensure MonsterSystem_Manager and TeleportWaystones parents exist
            MonsterSystemManager mgr = UnityEngine.Object.FindAnyObjectByType<MonsterSystemManager>(FindObjectsInactive.Include);
            Transform mgrParent = mgr != null ? mgr.transform : null;

            GameObject wsRootGo = GameObject.Find("TeleportWaystones");
            if (wsRootGo == null) wsRootGo = new GameObject("TeleportWaystones");
            Transform wsParent = wsRootGo.transform;

            GameObject wsPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(WaystonePrefabPath);

            // Ensure Physics transforms are synced for accurate raycast grounding onto FinalTestv1 MeshColliders!
            Physics.SyncTransforms();

            // 1. รูป 1 — Purple Eater on 3A_Boss_Altar_Arena (Purple Crystal Altar)
            if (TryResolveLandmarkBounds(worldRoot.transform, "3A_Boss_Altar_Arena", out Bounds b1))
            {
                Vector3 center = SampleArenaFloor(b1);
                RemoveOverlappingOldZones(center, "Zone_PurpleEater", clearRadius: 65f);
                PlaceOrUpdateBossZoneInScene("PurpleEater", center, 26f, 1, 10f, 24, 27, "Purple Eater", mgrParent);
                EnsureBossArenaNavMeshSurface("PurpleEater", center, 34f, mgrParent);
                Vector3 wsPos = ComputeArenaEntranceWaystonePos(b1, center, minOutsideDist: 44f, maxOutsideDist: 68f);
                PlaceOrUpdateWaystoneInScene(wsPrefab, wsParent, "waystone_boss_citadel", "Waystone_boss_citadel",
                    "Crystal Altar Waystone", "Lv.24-27 Purple Eater", wsPos, center);
                PlaceOrUpdateBossSummonPedestal("PurpleEater", "Purple Eater", new Color(0.74f, 0.24f, 1.0f, 1f), wsPos, center, mgrParent);
                float wsDist = Vector2.Distance(new Vector2(wsPos.x, wsPos.z), new Vector2(center.x, center.z));
                log.AppendLine($"Arena 1 PurpleEater -> {center} | Waystone -> {wsPos} (outsideDist={wsDist:0.0}m) | NavMesh + Pedestal");
            }

            // 2. รูป 2 — The Unknown Trio (Small/Medium/Large) on Snow_Boss_Arena
            if (TryResolveLandmarkBounds(worldRoot.transform, "Snow_Boss_Arena", out Bounds b2))
            {
                Vector3 center = SampleArenaFloor(b2);
                RemoveOverlappingOldZones(center, "Zone_TheUnknown", clearRadius: 65f);
                PlaceOrUpdateBossZoneInScene("TheUnknown", center, 26f, 3, 11f, 22, 26, "The Unknown", mgrParent);
                EnsureBossArenaNavMeshSurface("TheUnknown", center, 34f, mgrParent);
                Vector3 wsPos = ComputeArenaEntranceWaystonePos(b2, center, minOutsideDist: 40f, maxOutsideDist: 64f);
                PlaceOrUpdateWaystoneInScene(wsPrefab, wsParent, "waystone_snow_arena", "Waystone_snow_arena",
                    "Frost Sanctum Waystone", "Lv.22-26 The Unknown Trio", wsPos, center);
                PlaceOrUpdateBossSummonPedestal("TheUnknown", "The Unknown Trio", new Color(0.28f, 0.86f, 1.0f, 1f), wsPos, center, mgrParent);
                float wsDist = Vector2.Distance(new Vector2(wsPos.x, wsPos.z), new Vector2(center.x, center.z));
                log.AppendLine($"Arena 2 TheUnknown (3 sizes) -> {center} | Waystone -> {wsPos} (outsideDist={wsDist:0.0}m) | NavMesh + Pedestal");
            }

            // 3. รูป 3 — Minotaur on 3B_1_SE_Ancient_Temple_Arena (River Colosseum)
            if (TryResolveLandmarkBounds(worldRoot.transform, "3B_1_SE_Ancient_Temple_Arena", out Bounds b3))
            {
                Vector3 center = SampleArenaFloor(b3);
                RemoveOverlappingOldZones(center, "Zone_Minotaur", clearRadius: 65f);
                PlaceOrUpdateBossZoneInScene("Minotaur", center, 28f, 1, 10f, 21, 24, "Minotaur", mgrParent);
                EnsureBossArenaNavMeshSurface("Minotaur", center, 38f, mgrParent);
                Vector3 wsPos = ComputeArenaEntranceWaystonePos(b3, center, minOutsideDist: 52f, maxOutsideDist: 78f);
                PlaceOrUpdateWaystoneInScene(wsPrefab, wsParent, "waystone_minotaur_colosseum", "Waystone_minotaur_colosseum",
                    "Ancient Colosseum Waystone", "Lv.21-24 Minotaur", wsPos, center);
                PlaceOrUpdateBossSummonPedestal("Minotaur", "Minotaur", new Color(0.96f, 0.48f, 0.16f, 1f), wsPos, center, mgrParent);
                float wsDist = Vector2.Distance(new Vector2(wsPos.x, wsPos.z), new Vector2(center.x, center.z));
                log.AppendLine($"Arena 3 Minotaur -> {center} | Waystone -> {wsPos} (outsideDist={wsDist:0.0}m) | NavMesh + Pedestal");
            }

            // 4. รูป 4 — DragonFly on Red_Boss_Arena (Dark Fiery-Red Rune Arena)
            if (TryResolveLandmarkBounds(worldRoot.transform, "Red_Boss_Arena", out Bounds b4))
            {
                Vector3 center = SampleArenaFloor(b4);
                RemoveOverlappingOldZones(center, "Zone_DragonFly", clearRadius: 65f);
                PlaceOrUpdateBossZoneInScene("DragonFly", center, 26f, 1, 10f, 25, 28, "Dragon Fly", mgrParent);
                EnsureBossArenaNavMeshSurface("DragonFly", center, 34f, mgrParent);
                Vector3 wsPos = ComputeArenaEntranceWaystonePos(b4, center, minOutsideDist: 40f, maxOutsideDist: 64f);
                PlaceOrUpdateWaystoneInScene(wsPrefab, wsParent, "waystone_red_dragon_arena", "Waystone_red_dragon_arena",
                    "Ember Peak Waystone", "Lv.25-28 Dragon Fly", wsPos, center);
                PlaceOrUpdateBossSummonPedestal("DragonFly", "Dragon Fly", new Color(1.0f, 0.32f, 0.10f, 1f), wsPos, center, mgrParent);
                float wsDist = Vector2.Distance(new Vector2(wsPos.x, wsPos.z), new Vector2(center.x, center.z));
                log.AppendLine($"Arena 4 DragonFly -> {center} | Waystone -> {wsPos} (outsideDist={wsDist:0.0}m) | NavMesh + Pedestal");
            }

            // 5. รูป 5 — Lord of the Death on 3B_2_West_Swamp_Landmarks (Ribcage Swamp)
            if (TryResolveLandmarkBounds(worldRoot.transform, "3B_2_West_Swamp_Landmarks", out Bounds b5))
            {
                Vector3 center = SampleArenaFloor(b5);
                RemoveOverlappingOldZones(center, "Zone_LordOfDeath", clearRadius: 65f);
                PlaceOrUpdateBossZoneInScene("LordOfDeath", center, 26f, 1, 10f, 26, 30, "Lord of the Death", mgrParent);
                EnsureBossArenaNavMeshSurface("LordOfDeath", center, 38f, mgrParent);
                Vector3 wsPos = ComputeArenaEntranceWaystonePos(b5, center, minOutsideDist: 44f, maxOutsideDist: 68f);
                PlaceOrUpdateWaystoneInScene(wsPrefab, wsParent, "waystone_death_swamp", "Waystone_death_swamp",
                    "Boneyard Marsh Waystone", "Lv.26-30 Lord of the Death", wsPos, center);
                PlaceOrUpdateBossSummonPedestal("LordOfDeath", "Lord of the Death", new Color(0.24f, 0.96f, 0.56f, 1f), wsPos, center, mgrParent);
                float wsDist = Vector2.Distance(new Vector2(wsPos.x, wsPos.z), new Vector2(center.x, center.z));
                log.AppendLine($"Arena 5 LordOfDeath -> {center} | Waystone -> {wsPos} (outsideDist={wsDist:0.0}m) | NavMesh + Pedestal");
            }

            // 6. Cleanly remove deprecated ThreeDemons & AncientGolem zones, waystones & navmeshes from Dev_Kulpat.unity
            RemoveDeprecatedElitesFromScene(log);

            // 6.5 Populate Open World with 6 Additional Normal Monster Camps along travel routes (doubles open-world density!)
            PlaceAdditionalOpenWorldNormalCamps(worldRoot.transform, mgrParent, log);

            // 7. Organize ALL Boss Zones, Normal Monster Zones, NavMeshes & Waystones cleanly together in the Hierarchy!
            OrganizeHierarchyWithNormalMonsters(mgrParent, wsParent, log);

            // 7. Wire WorldItem prefab on MonsterSystemManager so Boss Signature Drops ALWAYS spawn cleanly!
            if (mgr != null)
            {
                WorldItem wiPrefab = AssetDatabase.LoadAssetAtPath<WorldItem>(WorldItemPrefabPath);
                if (wiPrefab != null && mgr.sharedWorldItemPrefab == null)
                    mgr.sharedWorldItemPrefab = wiPrefab;
                mgr.RefreshChildZones();
                EditorUtility.SetDirty(mgr);
            }

            // 8. Append 5 Progressive World Boss Quests (mq_07..mq_11) onto the Town QuestNPC chain!
            int questsWired = EnsureFiveBossQuestsOnTownNpc(bossItems);
            log.AppendLine($"Boss Quests Wired on Town QuestNPC -> {questsWired}/5 (mq_07_minotaur .. mq_11_lord_of_death)");

            // Ensure MapManager covers all boss/elite arenas & Waystones cleanly!
            EnsureMapManagerCoversAllZones();

            Scene active = SceneManager.GetActiveScene();
            EditorSceneManager.MarkSceneDirty(active);
            EditorSceneManager.SaveScene(active);
            Debug.Log($"[FiveBosses] Placed all 5 Boss Arenas & Waystones in Dev_Kulpat.unity:\n{log}");
        }
        finally
        {
            if (openedTemp && !string.IsNullOrEmpty(prevPath) && File.Exists(prevPath))
                EditorSceneManager.OpenScene(prevPath, OpenSceneMode.Single);
        }

        return log.ToString();
    }

    /// <summary>
    /// Removes ANY old/duplicate MonsterSpawnZone overlapping the same arena (within clearRadius) so strictly ONE Boss owns each arena!
    /// </summary>
    private static void RemoveOverlappingOldZones(Vector3 arenaCenter, string keepZoneName, float clearRadius)
    {
        MonsterSpawnZone[] all = UnityEngine.Object.FindObjectsByType<MonsterSpawnZone>(FindObjectsInactive.Include);
        for (int i = 0; i < all.Length; i++)
        {
            MonsterSpawnZone z = all[i];
            if (z == null) continue;
            if (z.gameObject.name.Equals(keepZoneName, StringComparison.OrdinalIgnoreCase)) continue;

            float dist = Vector2.Distance(
                new Vector2(z.transform.position.x, z.transform.position.z),
                new Vector2(arenaCenter.x, arenaCenter.z));
            if (dist <= clearRadius)
            {
                Debug.Log($"[FiveBosses] Removed overlapping old zone '{z.gameObject.name}' (dist={dist:0.0}m from '{keepZoneName}').");
                UnityEngine.Object.DestroyImmediate(z.gameObject);
            }
        }
    }

    private static void PlaceOrUpdateBossZoneInScene(
        string zoneKey, Vector3 worldPos, float radius, int spawnCount, float slotSpacing,
        int minLvl, int maxLvl, string displayName, Transform parent)
    {
        string zonePrefabPath = $"{ZonePrefabsRoot}/Zone_{zoneKey}.prefab";
        GameObject zonePrefab = AssetDatabase.LoadAssetAtPath<GameObject>(zonePrefabPath);
        if (zonePrefab == null) return;

        string targetName = $"Zone_{zoneKey}";
        MonsterSpawnZone found = null;
        foreach (MonsterSpawnZone existing in UnityEngine.Object.FindObjectsByType<MonsterSpawnZone>(FindObjectsInactive.Include))
        {
            if (existing != null && existing.gameObject.name.Equals(targetName, StringComparison.OrdinalIgnoreCase))
            {
                found = existing;
                break;
            }
        }

        if (found == null)
        {
            GameObject inst = (GameObject)PrefabUtility.InstantiatePrefab(zonePrefab, parent);
            inst.name = targetName;
            found = inst.GetComponent<MonsterSpawnZone>();
        }
        else if (parent != null && found.transform.parent != parent)
        {
            found.transform.SetParent(parent, worldPositionStays: true);
        }

        if (found != null)
        {
            found.transform.position = worldPos;
            var so = new SerializedObject(found);
            SetIntProp(so, "spawnCount", spawnCount);
            SetFloatProp(so, "slotSpacing", slotSpacing);
            SetFloatProp(so, "territoryRadius", radius);
            SetBoolProp(so, "useFixedZoneLevel", true);
            SetIntProp(so, "zoneMinLevel", minLvl);
            SetIntProp(so, "zoneMaxLevel", maxLvl);
            SetIntProp(so, "respawnMode", (int)MonsterZoneRespawnMode.CampClearWave);
            SetStrProp(so, "campDisplayName", displayName);
            SetBoolProp(so, "showOnWorldMap", true);
            SetBoolProp(so, "spawnRewardChestOnZoneClear", true);
            SetBoolProp(so, "awardClearGold", true);
            SetBoolProp(so, "allowNonMasterFallbackSpawn", false);
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(found);
        }
    }

    private static void PlaceOrUpdateWaystoneInScene(
        GameObject wsPrefab, Transform wsParent, string waystoneId, string objName,
        string displayName, string subtitle, Vector3 pos, Vector3 lookAtTarget)
    {
        TeleportWaystone found = null;
        foreach (TeleportWaystone ws in UnityEngine.Object.FindObjectsByType<TeleportWaystone>(FindObjectsInactive.Include))
        {
            if (ws == null) continue;
            if (ws.WaystoneId.Equals(waystoneId, StringComparison.OrdinalIgnoreCase) ||
                ws.gameObject.name.Equals(objName, StringComparison.OrdinalIgnoreCase))
            {
                found = ws;
                break;
            }
        }

        if (found == null)
        {
            if (wsPrefab == null)
            {
                Debug.LogWarning($"[FiveBosses] Waystone prefab missing at '{WaystonePrefabPath}'.");
                return;
            }
            GameObject inst = (GameObject)PrefabUtility.InstantiatePrefab(wsPrefab, wsParent);
            inst.name = objName;
            found = inst.GetComponent<TeleportWaystone>();
            found.transform.position = pos;
        }
        else
        {
            // Always relocate ALL 5 Boss Waystones cleanly OUTSIDE their arena entrances (never on the inner arena floor!)
            found.transform.position = pos;
        }

        if (found != null)
        {
            // Remove any duplicate stray Waystone sitting within 55m of this arena's canonical Waystone!
            foreach (TeleportWaystone other in UnityEngine.Object.FindObjectsByType<TeleportWaystone>(FindObjectsInactive.Include))
            {
                if (other == null || other == found) continue;
                float d = Vector2.Distance(
                    new Vector2(other.transform.position.x, other.transform.position.z),
                    new Vector2(found.transform.position.x, found.transform.position.z));
                if (d <= 55f)
                {
                    Debug.Log($"[FiveBosses] Removed duplicate Waystone '{other.name}' (dist={d:0.0}m from '{found.name}').");
                    UnityEngine.Object.DestroyImmediate(other.gameObject);
                }
            }

            Vector3 flatLook = lookAtTarget - found.transform.position;
            flatLook.y = 0f;
            if (flatLook.sqrMagnitude > 0.01f)
                found.transform.rotation = Quaternion.LookRotation(flatLook.normalized, Vector3.up);

            var so = new SerializedObject(found);
            SetStrProp(so, "waystoneId", waystoneId);
            SetStrProp(so, "displayName", displayName);
            SetStrProp(so, "regionSubtitle", subtitle);
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(found);
        }
    }

    private static void EnsureMapManagerCoversAllZones()
    {
        MapManager mapMgr = UnityEngine.Object.FindAnyObjectByType<MapManager>(FindObjectsInactive.Include);
        if (mapMgr == null) return;

        var so = new SerializedObject(mapMgr);
        SerializedProperty centerProp = so.FindProperty("worldMapCenter");
        SerializedProperty radProp = so.FindProperty("worldMapRadius");
        if (centerProp == null || radProp == null) return;

        Vector3 center = centerProp.vector3Value;
        float maxNeeded = radProp.floatValue;
        foreach (MonsterSpawnZone z in UnityEngine.Object.FindObjectsByType<MonsterSpawnZone>(FindObjectsInactive.Include))
        {
            if (z == null) continue;
            float dx = Mathf.Abs(z.transform.position.x - center.x) + z.TerritoryRadius + 40f;
            float dz = Mathf.Abs(z.transform.position.z - center.z) + z.TerritoryRadius + 40f;
            maxNeeded = Mathf.Max(maxNeeded, Mathf.Max(dx, dz));
        }
        if (maxNeeded > radProp.floatValue)
        {
            radProp.floatValue = maxNeeded;
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(mapMgr);
        }
    }

    private static bool TryResolveLandmarkBounds(Transform worldRoot, string landmarkName, out Bounds bounds)
    {
        Transform target = FindChildRecursive(worldRoot, landmarkName);
        if (target == null)
        {
            // Support V4 split landmarks (e.g. 3B_2_West_Swamp_Landmarks_01..05)
            var matchedRends = new List<Renderer>();
            Transform[] all = worldRoot.GetComponentsInChildren<Transform>(true);
            for (int i = 0; i < all.Length; i++)
            {
                if (all[i] != null && all[i].name.StartsWith(landmarkName + "_", StringComparison.OrdinalIgnoreCase))
                {
                    Renderer[] childRends = all[i].GetComponentsInChildren<Renderer>(true);
                    if (childRends.Length > 0) matchedRends.AddRange(childRends);
                }
            }
            if (matchedRends.Count > 0)
            {
                bounds = ComputeCombinedRendererBounds(matchedRends.ToArray());
                return true;
            }
            Debug.LogWarning($"[FiveBosses] Landmark '{landmarkName}' not found under {worldRoot.name}.");
            bounds = default;
            return false;
        }

        Renderer[] rends = target.GetComponentsInChildren<Renderer>(true);
        if (rends.Length > 0)
        {
            bounds = ComputeCombinedRendererBounds(rends);
            return true;
        }

        bounds = new Bounds(target.position, Vector3.one * 20f);
        return true;
    }

    private static Vector3 SampleArenaFloor(Bounds arenaBounds)
    {
        Vector3 topProbe = new Vector3(arenaBounds.center.x, arenaBounds.max.y + 12f, arenaBounds.center.z);
        if (Physics.Raycast(topProbe, Vector3.down, out RaycastHit hit, arenaBounds.size.y + 45f, ~0, QueryTriggerInteraction.Ignore))
            return hit.point;
        return new Vector3(arenaBounds.center.x, arenaBounds.min.y, arenaBounds.center.z);
    }

    /// <summary>
    /// Places each Teleport Waystone strictly OUTSIDE in front of the arena entrance (along the approach road/ramp facing the hub),
    /// NEVER inside the boss fighting floor — verifying wide solid ground around the base and rejecting pillars, water, and cliffs!
    /// </summary>
    private static Vector3 ComputeArenaEntranceWaystonePos(
        Bounds arenaBounds, Vector3 arenaCenter, float minOutsideDist, float maxOutsideDist)
    {
        Vector3 toCity = new Vector3(-arenaCenter.x, 0f, -arenaCenter.z);
        if (toCity.sqrMagnitude < 1f) toCity = Vector3.back;
        toCity.Normalize();

        float span = Mathf.Max(arenaBounds.extents.x, arenaBounds.extents.z);
        float startR = Mathf.Max(minOutsideDist, Mathf.Min(span + 6f, maxOutsideDist - 8f));
        float[] radii = { startR, startR + 5f, startR + 10f, startR + 16f, startR + 22f };
        // Scan entrance arc facing city first, then widen if entrance road curves off-axis
        float[] angleOffsets = { 0f, 10f, -10f, 22f, -22f, 36f, -36f, 52f, -52f, 70f, -70f, 95f, -95f, 125f, -125f, 160f, -160f };

        RaycastHit[] hitBuf = new RaycastHit[16];
        Collider[] overlapBuf = new Collider[12];
        Vector3[] footOffsets = { new Vector3(1.15f, 0f, 0f), new Vector3(-1.15f, 0f, 0f), new Vector3(0f, 0f, 1.15f), new Vector3(0f, 0f, -1.15f) };

        bool hasBest = false;
        Vector3 bestPos = Vector3.zero;
        float bestScore = float.MinValue;

        for (int r = 0; r < radii.Length; r++)
        {
            float dist = Mathf.Clamp(radii[r], minOutsideDist, maxOutsideDist + 10f);
            for (int a = 0; a < angleOffsets.Length; a++)
            {
                Vector3 dir = Quaternion.Euler(0f, angleOffsets[a], 0f) * toCity;
                Vector3 probe = new Vector3(arenaCenter.x + dir.x * dist, arenaCenter.y + 10f, arenaCenter.z + dir.z * dist);
                int hits = Physics.RaycastNonAlloc(probe, Vector3.down, hitBuf, 34f, ~0, QueryTriggerInteraction.Ignore);

                float highestFloorY = float.MinValue;
                bool foundFloor = false;
                bool isRoadOrRamp = false;

                for (int h = 0; h < hits; h++)
                {
                    RaycastHit rh = hitBuf[h];
                    if (rh.collider == null || rh.normal.y < 0.78f) continue;
                    string cname = rh.collider.name;
                    if (cname.IndexOf("Water", StringComparison.OrdinalIgnoreCase) >= 0) continue;
                    if (cname.IndexOf("Tree", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        cname.IndexOf("Pillar", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        cname.IndexOf("Crystal", StringComparison.OrdinalIgnoreCase) >= 0) continue;

                    // Allow gentle approach ramps/stairs down to -14m below elevated snow/red arenas, while strictly rejecting pillar tops (+0.65m)!
                    if (rh.point.y > arenaCenter.y + 0.65f || rh.point.y < arenaCenter.y - 14.0f) continue;

                    if (!foundFloor || rh.point.y > highestFloorY)
                    {
                        highestFloorY = rh.point.y;
                        foundFloor = true;
                        isRoadOrRamp = cname.IndexOf("Road", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                       cname.IndexOf("Path", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                       cname.IndexOf("Ramp", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                       cname.IndexOf("Bridge", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                       cname.IndexOf("Stair", StringComparison.OrdinalIgnoreCase) >= 0;
                    }
                }
                if (!foundFloor) continue;

                Vector3 cand = new Vector3(probe.x, highestFloorY, probe.z);

                // Verify solid flat footprint at 4 compass points around the Waystone base so it NEVER overhangs a cliff/ramp/water!
                bool footprintSolid = true;
                for (int f = 0; f < footOffsets.Length; f++)
                {
                    Vector3 fp = new Vector3(cand.x + footOffsets[f].x, cand.y + 2.5f, cand.z + footOffsets[f].z);
                    if (!Physics.Raycast(fp, Vector3.down, out RaycastHit fh, 5.0f, ~0, QueryTriggerInteraction.Ignore) ||
                        fh.collider == null ||
                        fh.normal.y < 0.72f ||
                        fh.collider.name.IndexOf("Water", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        Mathf.Abs(fh.point.y - cand.y) > 0.85f)
                    {
                        footprintSolid = false;
                        break;
                    }
                }
                if (!footprintSolid) continue;

                // Verify open air around the Waystone body (+1.45m above ground) so it NEVER clips a pillar, wall, crystal, or tree!
                int overlaps = Physics.OverlapSphereNonAlloc(cand + Vector3.up * 1.45f, 1.35f, overlapBuf, ~0, QueryTriggerInteraction.Ignore);
                bool blocked = false;
                for (int o = 0; o < overlaps; o++)
                {
                    Collider oc = overlapBuf[o];
                    if (oc == null || oc is TerrainCollider) continue;
                    if (oc.GetComponentInParent<TeleportWaystone>() != null) continue;
                    blocked = true;
                    break;
                }
                if (blocked) continue;

                // Score: strongly prefer directly in front toward city/road, close to entrance, and near arena elevation
                float cityAlign = Vector3.Dot(dir, toCity);
                float elevPenalty = Mathf.Abs(cand.y - arenaCenter.y) * 1.4f;
                float distPenalty = (dist - minOutsideDist) * 0.45f;
                float score = (cityAlign * 35f) + (isRoadOrRamp ? 28f : 0f) - elevPenalty - distPenalty;

                if (!hasBest || score > bestScore)
                {
                    bestScore = score;
                    bestPos = cand;
                    hasBest = true;
                }
            }
        }

        if (hasBest)
            return bestPos;

        // Guaranteed outside-entrance fallback raycast facing the hub
        Vector3 fb = new Vector3(arenaCenter.x + toCity.x * minOutsideDist, arenaCenter.y + 12f, arenaCenter.z + toCity.z * minOutsideDist);
        if (Physics.Raycast(fb, Vector3.down, out RaycastHit fbh, 40f, ~0, QueryTriggerInteraction.Ignore))
            return fbh.point;
        return new Vector3(fb.x, arenaCenter.y, fb.z);
    }

    private static void EnsureLocomotionClipsLooped(string folder)
    {
        if (!Directory.Exists(folder)) return;
        string[] fbxGuids = AssetDatabase.FindAssets("t:Model", new[] { folder });
        for (int i = 0; i < fbxGuids.Length; i++)
        {
            string path = AssetDatabase.GUIDToAssetPath(fbxGuids[i]);
            if (string.IsNullOrEmpty(path) || !path.EndsWith(".fbx", StringComparison.OrdinalIgnoreCase)) continue;

            string stem = Path.GetFileNameWithoutExtension(path).ToLowerInvariant();
            bool isFlyLoop = stem.Contains("fly") && !stem.Contains("flame") && !stem.Contains("attack") &&
                             !stem.Contains("takeoff") && !stem.Contains("land");
            bool shouldLoop = stem.Contains("idle") || stem.Contains("walk") || stem.Contains("run") ||
                              stem.Contains("defend") || stem.Contains("guard") || stem.Contains("strafe") ||
                              isFlyLoop;
            if (!shouldLoop) continue;

            ModelImporter importer = AssetImporter.GetAtPath(path) as ModelImporter;
            if (importer == null) continue;

            ModelImporterClipAnimation[] clips = importer.clipAnimations;
            if (clips == null || clips.Length == 0)
                clips = importer.defaultClipAnimations;
            if (clips == null || clips.Length == 0) continue;

            bool dirty = false;
            for (int c = 0; c < clips.Length; c++)
            {
                if (!clips[c].loopTime)
                {
                    clips[c].loopTime = true;
                    clips[c].keepOriginalPositionXZ = true;
                    clips[c].lockRootPositionXZ = true;
                    dirty = true;
                }
            }

            if (dirty)
            {
                importer.clipAnimations = clips;
                importer.SaveAndReimport();
                Debug.Log($"[FiveBosses] Enabled LoopTime=true on locomotion FBX '{path}'.");
            }
        }
        // Also loop standalone .anim locomotion clips (e.g. Imp Idle.anim / Move.anim)
        string[] animGuids = AssetDatabase.FindAssets("t:AnimationClip", new[] { folder });
        for (int i = 0; i < animGuids.Length; i++)
        {
            string path = AssetDatabase.GUIDToAssetPath(animGuids[i]);
            if (string.IsNullOrEmpty(path) || !path.EndsWith(".anim", StringComparison.OrdinalIgnoreCase)) continue;
            string stem = Path.GetFileNameWithoutExtension(path).ToLowerInvariant();
            if (!(stem.Contains("idle") || stem.Contains("walk") || stem.Contains("run") || stem.Contains("move"))) continue;
            AnimationClip clip = AssetDatabase.LoadAssetAtPath<AnimationClip>(path);
            if (clip == null) continue;
            AnimationClipSettings settings = AnimationUtility.GetAnimationClipSettings(clip);
            if (!settings.loopTime)
            {
                settings.loopTime = true;
                AnimationUtility.SetAnimationClipSettings(clip, settings);
                EditorUtility.SetDirty(clip);
            }
        }
    }

    private static float ComputeExactFeetWorldY(Transform visualRoot, Animator anim, Renderer[] renderers)
    {
        // 1. Humanoid Avatar feet (e.g. Lord of the Death)
        if (anim != null && anim.isHuman)
        {
            Transform lt = anim.GetBoneTransform(HumanBodyBones.LeftToes) ?? anim.GetBoneTransform(HumanBodyBones.LeftFoot);
            Transform rt = anim.GetBoneTransform(HumanBodyBones.RightToes) ?? anim.GetBoneTransform(HumanBodyBones.RightFoot);
            if (lt != null && rt != null)
                return Mathf.Min(lt.position.y, rt.position.y) - 0.04f;
        }

        // 2. Generic rig exact Foot/Toe bones (Purple Eater, DragonFly, Minotaur, The Unknown)
        float lowestFootY = float.MaxValue;
        bool foundFootBone = false;
        Transform[] allBones = visualRoot.GetComponentsInChildren<Transform>(true);
        for (int i = 0; i < allBones.Length; i++)
        {
            string n = allBones[i].name;
            if (n.Equals("Toe_Left", StringComparison.OrdinalIgnoreCase) ||
                n.Equals("Toe_Right", StringComparison.OrdinalIgnoreCase) ||
                n.Equals("MiddleToe02_L", StringComparison.OrdinalIgnoreCase) ||
                n.Equals("MiddleToe02_R", StringComparison.OrdinalIgnoreCase) ||
                n.Equals("ball_l", StringComparison.OrdinalIgnoreCase) ||
                n.Equals("ball_r", StringComparison.OrdinalIgnoreCase) ||
                n.Equals("foot_l", StringComparison.OrdinalIgnoreCase) ||
                n.Equals("foot_r", StringComparison.OrdinalIgnoreCase))
            {
                if (allBones[i].position.y < lowestFootY)
                {
                    lowestFootY = allBones[i].position.y;
                    foundFootBone = true;
                }
            }
        }

        if (foundFootBone)
            return lowestFootY - 0.04f;

        // 3. Fallback to combined renderer bounds
        Bounds b = ComputeCombinedRendererBounds(renderers);
        return b.min.y;
    }

    private static void VerifyAllFiveBosses(string sceneSummary)
    {
        var sb = new StringBuilder();
        sb.AppendLine($"=== FIVE NEW BOSSES VERIFICATION ({AuditStamp}) ===");
        sb.AppendLine($"Timestamp: {DateTime.Now:yyyy-MM-dd HH:mm:ss}");
        int pass = 0, fail = 0;

        void Check(string label, bool ok, string detail)
        {
            if (ok) pass++; else fail++;
            sb.AppendLine($"[{(ok ? "PASS" : "FAIL")}] {label} -> {detail}");
        }

        for (int i = 0; i < AllNewBossSpecs.Length; i++)
        {
            BossSpec sp = AllNewBossSpecs[i];
            string pPath = $"{MonsterPrefabsRoot}/Enemy_{sp.Id}.prefab";
            string aPath = $"{AnimRoot}/{sp.Id}/AOC_{sp.Id}.overrideController";
            string cPath = $"{AnimRoot}/{sp.Id}/Config_{sp.Id}.asset";

            GameObject pGo = AssetDatabase.LoadAssetAtPath<GameObject>(pPath);
            AnimatorOverrideController aoc = AssetDatabase.LoadAssetAtPath<AnimatorOverrideController>(aPath);
            MonsterAnimationConfig cfg = AssetDatabase.LoadAssetAtPath<MonsterAnimationConfig>(cPath);

            int mapped = 0;
            if (aoc != null)
            {
                var ov = new List<KeyValuePair<AnimationClip, AnimationClip>>();
                aoc.GetOverrides(ov);
                for (int k = 0; k < ov.Count; k++)
                    if (ov[k].Value != null) mapped++;
            }

            bool compOk = false;
            int rendCount = 0;
            bool hasAvatar = false;
            if (pGo != null)
            {
                var npc = pGo.GetComponent<MonsterEnemyNPC>();
                var br = pGo.GetComponent<MonsterAnimatorBridge>();
                var net = pGo.GetComponent<NetworkObject>();
                rendCount = br != null && br.VisualRenderers != null ? br.VisualRenderers.Length : 0;
                hasAvatar = br != null && br.Animator != null && br.Animator.avatar != null;
                compOk = npc != null && br != null && br.Animator != null && !br.Animator.applyRootMotion && net != null && rendCount > 0;
            }

            Check($"Boss {sp.Id} Prefab + AOC(14/14) + UniqueKit({sp.SkillKit})",
                compOk && mapped == 14 && cfg != null && cfg.isBoss && cfg.bossSkillKit == sp.SkillKit,
                $"Comp={compOk}, Clips={mapped}/14, Renderers={rendCount}, Avatar={hasAvatar}, Title='{sp.TitleEn}'");
        }

        string[] zoneKeys = { "PurpleEater", "TheUnknown", "Minotaur", "DragonFly", "LordOfDeath" };
        for (int i = 0; i < zoneKeys.Length; i++)
        {
            string zPath = $"{ZonePrefabsRoot}/Zone_{zoneKeys[i]}.prefab";
            GameObject zGo = AssetDatabase.LoadAssetAtPath<GameObject>(zPath);
            MonsterSpawnZone zComp = zGo != null ? zGo.GetComponent<MonsterSpawnZone>() : null;
            Check($"Zone_{zoneKeys[i]}.prefab Ready (IsBossZone)", zComp != null && zComp.IsBossZone,
                $"SpawnCount={zComp?.SpawnCount ?? 0}, Lv.{zComp?.ZoneMinLevel ?? 0}-{zComp?.ZoneMaxLevel ?? 0}");
        }

        if (!string.IsNullOrEmpty(sceneSummary))
            sb.AppendLine("--- Scene Placements (Dev_Kulpat.unity) ---\n" + sceneSummary.Trim());

        sb.AppendLine($"TOTAL: {pass + fail} | PASSED: {pass} | FAILED: {fail}");
        File.WriteAllText(BossAuditReportPath, sb.ToString(), new UTF8Encoding(false));
        AssetDatabase.ImportAsset(BossAuditReportPath, ImportAssetOptions.ForceUpdate);
        Debug.Log($"[FiveBosses] Verification finished: {pass}/{pass + fail} PASSED. Report: '{BossAuditReportPath}'.");
    }

    // ---- Boss Signature Items (Resources/Items/*.asset), Legacy BossOgre Drops, Elite Zones & 5 Boss Quests ----

    private static Dictionary<string, ItemData> EnsureAllBossSignatureItems()
    {
        EnsureFolder(ResourcesItemsRoot);
        var map = new Dictionary<string, ItemData>(StringComparer.OrdinalIgnoreCase);

        void Reg(string assetName, string id, string display, string desc, string guide, ItemType type, ItemTier tier, Color col,
            bool stackable, int maxStack, int heal = 0, int sta = 0, int atkBuff = 0, float buffDur = 0f,
            int dmg = 0, int hp = 0, int maxSta = 0, int def = 0, float spd = 0f)
        {
            string path = $"{ResourcesItemsRoot}/{assetName}.asset";
            ItemData item = AssetDatabase.LoadAssetAtPath<ItemData>(path);
            if (item == null)
            {
                item = ScriptableObject.CreateInstance<ItemData>();
                AssetDatabase.CreateAsset(item, path);
            }
            item.itemId = id;
            item.displayName = display;
            item.description = desc;
            item.obtainAndUseGuide = guide;
            item.type = type;
            item.tier = tier;
            item.worldColor = col;
            item.stackable = stackable;
            item.maxStack = maxStack;
            item.healAmount = heal;
            item.staminaRestoreAmount = sta;
            item.attackBuffBonus = atkBuff;
            item.attackBuffDuration = buffDur;
            item.damageBonus = dmg;
            item.maxHealthBonus = hp;
            item.maxStaminaBonus = maxSta;
            item.defenseBonus = def;
            item.moveSpeedBonus = spd;
            item.droppable = true;
            EditorUtility.SetDirty(item);
            map[id] = item;
        }

        // Minotaur (Lv.21-24)
        Reg("Boss_MinotaurWarbullAxe", "boss_minotaur_greataxe", "Colosseum Warbull Greataxe",
            "Forged from the Minotaur's brutal colosseum war-axe. +15 Attack Damage, +6 Max Stamina.",
            "Signature Epic drop from Boss Minotaur (Ancient Colosseum). Equip in [WEAPON] slot.",
            ItemType.Weapon, ItemTier.Epic, new Color(0.96f, 0.48f, 0.16f), false, 1, dmg: 15, maxSta: 6);
        Reg("Boss_MinotaurWarhorn", "boss_minotaur_horn", "Minotaur Berserk Warhorn",
            "Echoes with warbull fury: +14 Attack Damage for 90s and restores +45 Stamina.",
            "Guaranteed drop from Boss Minotaur. Use via Hotbar [2-7] before tough World Boss fights.",
            ItemType.Consumable, ItemTier.Epic, new Color(1.00f, 0.56f, 0.18f), true, 10, sta: 45, atkBuff: 14, buffDur: 90f);

        // The Unknown Trio (Lv.22-26)
        Reg("Boss_FrostVoidGreaves", "boss_unknown_frost_greaves", "Frost Void Strider Greaves",
            "Phantom frost-forged leg guards of The Unknown Trio. +18 Max HP, +10 Max Stamina, +0.34 Move Speed.",
            "Signature Epic drop from The Unknown Trio (Snow Boss Arena). Equip in [PANTS] slot.",
            ItemType.Pants, ItemTier.Epic, new Color(0.28f, 0.86f, 1.00f), false, 1, hp: 18, maxSta: 10, spd: 0.34f);
        Reg("Boss_VoidFrostCore", "boss_void_core", "Frost Void Resonance Core",
            "Restores +85 Stamina and grants +12 Attack Damage for 75s.",
            "Drops from The Unknown Trio (Snow Boss Arena). Use via Hotbar [2-7].",
            ItemType.Consumable, ItemTier.Epic, new Color(0.24f, 0.88f, 1.00f), true, 10, sta: 85, atkBuff: 12, buffDur: 75f);

        // Purple Eater (Lv.24-27)
        Reg("Boss_SoulEaterAegis", "boss_soul_eater_bulwark", "Soul-Devourer Aegis",
            "Crystalline purple dragonscale shield humming with soul power. +32 Max HP, +12 Max Stamina, +5 Defense, +2 Attack.",
            "Signature Legendary drop from Boss Purple Eater (Crystal Altar). Equip in [SHIELD] slot.",
            ItemType.Shield, ItemTier.Legendary, new Color(0.76f, 0.24f, 1.00f), false, 1, dmg: 2, hp: 32, maxSta: 12, def: 5);
        Reg("Boss_SoulDragonEssence", "boss_soul_essence", "Soul Dragon Elixir",
            "Restores +120 HP immediately and grants +15 Attack Damage for 90s.",
            "Guaranteed drop from Boss Purple Eater (Crystal Altar). Use via Hotbar [2-7].",
            ItemType.Consumable, ItemTier.Legendary, new Color(0.80f, 0.28f, 1.00f), true, 10, heal: 120, atkBuff: 15, buffDur: 90f);

        // Dragon Fly (Lv.25-28)
        Reg("Boss_InfernoSkyfangBlade", "boss_inferno_fang_blade", "Inferno Skyfang GreatSword",
            "Blazing dragonfang blade tempered in skyfire. +22 Attack Damage, +8 Max Stamina.",
            "Signature Legendary drop from Boss Dragon Fly (Ember Peak Arena). Equip in [WEAPON] slot.",
            ItemType.Weapon, ItemTier.Legendary, new Color(1.00f, 0.34f, 0.10f), false, 1, dmg: 22, maxSta: 8);
        Reg("Boss_EmberDragonScale", "boss_ember_scale", "Ember Skyfire Tonic",
            "Grants blazing dragon strength: +16 Attack Damage for 120s.",
            "Guaranteed drop from Boss Dragon Fly (Ember Peak Arena). Use via Hotbar [2-7].",
            ItemType.Consumable, ItemTier.Legendary, new Color(1.00f, 0.44f, 0.12f), true, 10, atkBuff: 16, buffDur: 120f);

        // Lord of the Death (Lv.26-30)
        Reg("Boss_BoneyardSovereignPlate", "boss_death_sovereign_plate", "Sovereign Boneyard Cuirass",
            "Endgame armor of the Lord of the Death. +42 Max HP, +12 Max Stamina, +6 Defense, +2 Attack.",
            "Signature Legendary drop from Boss Lord of the Death (Boneyard Marsh). Equip in [ARMOR] slot.",
            ItemType.Armor, ItemTier.Legendary, new Color(0.24f, 0.96f, 0.56f), false, 1, dmg: 2, hp: 42, maxSta: 12, def: 6);
        Reg("Boss_DeathSovereignScythe", "boss_death_scythe", "Sovereign Reaper Scythe",
            "Mythic reaper weapon of the Boneyard Sovereign. +24 Attack Damage, +10 Max Stamina.",
            "Signature Legendary drop from Boss Lord of the Death (Boneyard Marsh). Equip in [WEAPON] slot.",
            ItemType.Weapon, ItemTier.Legendary, new Color(0.22f, 1.00f, 0.52f), false, 1, dmg: 24, maxSta: 10);

        // Purify Elixir (Active Counter-Play Consumable — cleanses Burn, Chill, Curse, Soul Drain!)
        Reg("PurifyElixir", "purify_elixir", "Purify Elixir",
            "Instantly cleanses all elemental debuffs (Burn, Chill, Necro Curse, Soul Drain) and restores +45 HP.",
            "Drops from Trolls, Golems & World Bosses. Keep on Hotbar [2-7] to remove Curse/Burn instantly!",
            ItemType.Consumable, ItemTier.Epic, new Color(0.35f, 1.00f, 0.78f), true, 10, heal: 45);

        // 6 Normal Monster Species Drops (eliminates lootEntries=0 across ALL 7 normal monsters!)
        Reg("Drop_SlimeGel", "slime_gel", "Slime Acid Tonic",
            "Refined Slime gel restoring +35 HP and +25 Stamina.",
            "Drops from Slimes in Starter Meadow. Quick early-game recovery tonic.",
            ItemType.Consumable, ItemTier.Normal, new Color(0.35f, 0.92f, 0.45f), true, 15, heal: 35, sta: 25);
        Reg("Drop_GoblinCharm", "goblin_charm", "Goblin Adrenaline Brew",
            "Restores +40 Stamina and grants +5 Attack Damage for 45s.",
            "Drops from Goblins in North Woods. Use via Hotbar [2-7].",
            ItemType.Consumable, ItemTier.Normal, new Color(0.65f, 0.88f, 0.32f), true, 15, sta: 40, atkBuff: 5, buffDur: 45f);
        Reg("Drop_TurtleCarapace", "turtle_carapace", "Turtle Shell Balm",
            "Hardened coastal carapace tonic restoring +65 HP.",
            "Drops from Turtle Shells on East Coast.",
            ItemType.Consumable, ItemTier.Rare, new Color(0.28f, 0.82f, 0.74f), true, 15, heal: 65);
        Reg("Drop_OrcWarTusk", "orc_war_tusk", "Orc War-Tusk Draught",
            "Fierce frontier brew granting +9 Attack Damage for 60s.",
            "Drops from Orc Warriors in West Frontier.",
            ItemType.Consumable, ItemTier.Rare, new Color(0.86f, 0.54f, 0.24f), true, 15, atkBuff: 9, buffDur: 60f);
        Reg("Drop_TrollBloodVial", "troll_blood_vial", "Troll Regeneration Vial",
            "Potent troll blood elixir restoring +95 HP and +45 Stamina.",
            "Drops from Cave Trolls on Troll Ridge.",
            ItemType.Consumable, ItemTier.Rare, new Color(0.72f, 0.42f, 0.30f), true, 15, heal: 95, sta: 45);
        Reg("Drop_GolemStoneCore", "golem_stone_core", "Golem Core Surge",
            "Stone-infused essence granting +11 Attack Damage for 75s and +60 Stamina.",
            "Drops from Stone Golems in Highland Ruins.",
            ItemType.Consumable, ItemTier.Epic, new Color(0.78f, 0.76f, 0.62f), true, 15, sta: 60, atkBuff: 11, buffDur: 75f);

        // Assign matching RPG Sprites from _Project if available so every item has a crisp icon!
        AssignBestIconsToItems(map);

        return map;
    }

    private static void AssignBestIconsToItems(Dictionary<string, ItemData> items)
    {
        string[] guids = AssetDatabase.FindAssets("t:Sprite", new[] { "Assets/_Project" });
        Sprite FindSprite(params string[] keys)
        {
            for (int k = 0; k < keys.Length; k++)
            {
                for (int i = 0; i < guids.Length; i++)
                {
                    string p = AssetDatabase.GUIDToAssetPath(guids[i]);
                    if (p.IndexOf(keys[k], StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        Sprite sp = AssetDatabase.LoadAssetAtPath<Sprite>(p);
                        if (sp != null) return sp;
                    }
                }
            }
            return null;
        }

        Sprite spWeapon = FindSprite("Icon_Sword", "Sword", "Weapon", "Axe");
        Sprite spShield = FindSprite("Icon_Shield", "Shield", "BuffDef");
        Sprite spArmor = FindSprite("Icon_Armor", "Armor", "Chest");
        Sprite spPants = FindSprite("Icon_Boot", "Icon_Pants", "Speed", "Armor");
        Sprite spPotion = FindSprite("Icon_Potion", "Potion", "Heal", "BuffAtk");

        foreach (var kv in items)
        {
            ItemData it = kv.Value;
            if (it == null || it.icon != null) continue;
            it.icon = it.type switch
            {
                ItemType.Weapon => spWeapon,
                ItemType.Shield => spShield,
                ItemType.Armor or ItemType.Equipment => spArmor,
                ItemType.Pants => spPants,
                _ => spPotion
            };
            if (it.icon != null) EditorUtility.SetDirty(it);
        }
    }

    private static void EnsureNormalMonsterDrops(Dictionary<string, ItemData> items)
    {
        if (items == null) return;
        ItemData hpPot = AssetDatabase.LoadAssetAtPath<ItemData>($"{ResourcesItemsRoot}/HealthPotion.asset");
        ItemData staPot = AssetDatabase.LoadAssetAtPath<ItemData>($"{ResourcesItemsRoot}/StaminaElixir.asset");
        items.TryGetValue("purify_elixir", out ItemData purify);

        void WireNormal(string monsterId, string sigItemId, float sigPct, ItemData secondary, float secPct)
        {
            string cfgPath = $"{AnimRoot}/{monsterId}/Config_{monsterId}.asset";
            MonsterAnimationConfig cfg = AssetDatabase.LoadAssetAtPath<MonsterAnimationConfig>(cfgPath);
            if (cfg == null) return;
            if (cfg.lootDrops == null) cfg.lootDrops = new List<MonsterLootDropEntry>();
            cfg.lootDrops.Clear();
            cfg.lootRollMode = MonsterLootRollMode.IndependentPerItem;
            cfg.maxDropsPerKill = 1;
            if (items.TryGetValue(sigItemId, out ItemData sig) && sig != null)
                cfg.lootDrops.Add(new MonsterLootDropEntry { item = sig, dropRatePercent = sigPct, minAmount = 1, maxAmount = 1 });
            if (secondary != null)
                cfg.lootDrops.Add(new MonsterLootDropEntry { item = secondary, dropRatePercent = secPct, minAmount = 1, maxAmount = 1 });
            EditorUtility.SetDirty(cfg);
        }

        WireNormal("Slime", "slime_gel", 28f, hpPot, 16f);
        WireNormal("Goblin", "goblin_charm", 28f, hpPot, 18f);
        WireNormal("TurtleShell", "turtle_carapace", 30f, staPot, 18f);
        WireNormal("Orc", "orc_war_tusk", 32f, staPot, 20f);
        WireNormal("Troll", "troll_blood_vial", 35f, purify, 18f);
        WireNormal("Golem", "golem_stone_core", 38f, purify, 22f);
    }

    private static void AssignBossSignatureLootTable(MonsterAnimationConfig cfg, string bossId, Dictionary<string, ItemData> items)
    {
        if (cfg == null || items == null) return;
        cfg.lootRollMode = MonsterLootRollMode.IndependentPerItem;
        cfg.maxDropsPerKill = 2;
        if (cfg.lootDrops == null) cfg.lootDrops = new List<MonsterLootDropEntry>();
        cfg.lootDrops.Clear();

        void AddDrop(string id, float pct)
        {
            if (items.TryGetValue(id, out ItemData it) && it != null)
                cfg.lootDrops.Add(new MonsterLootDropEntry { item = it, dropRatePercent = pct, minAmount = 1, maxAmount = 1 });
        }

        switch (bossId)
        {
            case "Minotaur":
                AddDrop("boss_minotaur_horn", 100f);
                AddDrop("boss_minotaur_greataxe", 45f);
                break;
            case "TheUnknownSmall":
            case "TheUnknownMedium":
            case "TheUnknownLarge":
                AddDrop("boss_void_core", 60f);
                AddDrop("boss_unknown_frost_greaves", 30f);
                break;
            case "PurpleEater":
                AddDrop("boss_soul_essence", 100f);
                AddDrop("boss_soul_eater_bulwark", 40f);
                break;
            case "DragonFly":
                AddDrop("boss_ember_scale", 100f);
                AddDrop("boss_inferno_fang_blade", 40f);
                break;
            case "LordOfDeath":
                AddDrop("boss_death_sovereign_plate", 45f);
                AddDrop("boss_death_scythe", 35f);
                break;
        }
    }

    private static void EnsureLegacyBossOgreDrops(Dictionary<string, ItemData> bossItems)
    {
        string cfgPath = $"{AnimRoot}/BossOgre/Config_BossOgre.asset";
        MonsterAnimationConfig cfg = AssetDatabase.LoadAssetAtPath<MonsterAnimationConfig>(cfgPath);
        if (cfg == null) return;
        if (cfg.lootDrops != null && cfg.lootDrops.Count > 0) return;

        ItemData sovSword = AssetDatabase.LoadAssetAtPath<ItemData>($"{ResourcesItemsRoot}/SovereignGreatSwordShard.asset");
        ItemData dragonPlate = AssetDatabase.LoadAssetAtPath<ItemData>($"{ResourcesItemsRoot}/DragonSlayerRelic.asset");
        if (cfg.lootDrops == null) cfg.lootDrops = new List<MonsterLootDropEntry>();
        if (sovSword != null) cfg.lootDrops.Add(new MonsterLootDropEntry { item = sovSword, dropRatePercent = 30f, minAmount = 1, maxAmount = 1 });
        if (dragonPlate != null) cfg.lootDrops.Add(new MonsterLootDropEntry { item = dragonPlate, dropRatePercent = 30f, minAmount = 1, maxAmount = 1 });
        cfg.lootRollMode = MonsterLootRollMode.IndependentPerItem;
        cfg.maxDropsPerKill = 1;
        EditorUtility.SetDirty(cfg);
    }

    /// <summary>
    /// Creates or updates a dedicated local volume NavMeshSurface centered on a Boss Arena and bakes real A* NavMesh data
    /// (especially around complex swamp ponds/ribcages in Arena 5 and pillars in Arena 3) for zero-sink NavMesh.CalculatePath steering!
    /// </summary>
    private static void EnsureBossArenaNavMeshSurface(string zoneKey, Vector3 arenaCenter, float arenaRadius, Transform parent)
    {
        string surfaceName = $"NavMesh_Boss_{zoneKey}";
        GameObject surfaceGo = GameObject.Find(surfaceName);
        if (surfaceGo == null)
        {
            surfaceGo = new GameObject(surfaceName);
            if (parent != null) surfaceGo.transform.SetParent(parent, worldPositionStays: true);
        }
        surfaceGo.transform.position = arenaCenter;
        surfaceGo.transform.rotation = Quaternion.identity;

        NavMeshSurface surface = surfaceGo.GetComponent<NavMeshSurface>();
        if (surface == null) surface = surfaceGo.AddComponent<NavMeshSurface>();
        NavMeshZoneSizer sizer = surfaceGo.GetComponent<NavMeshZoneSizer>();
        if (sizer == null)
        {
            sizer = surfaceGo.AddComponent<NavMeshZoneSizer>();
            sizer.lockCustomSize = false;
        }

        surface.collectObjects = CollectObjects.Volume;
        if (!sizer.lockCustomSize || surface.size.x < 10f)
        {
            surface.center = new Vector3(0f, 2f, 0f);
            surface.size = new Vector3(arenaRadius * 2.6f, 28f, arenaRadius * 2.6f);
            sizer.savedVolumeSize = surface.size;
        }
        surface.useGeometry = NavMeshCollectGeometry.PhysicsColliders;
        surface.layerMask = ~0;
        surface.overrideVoxelSize = true;
        surface.voxelSize = 0.28f;

        try
        {
            surface.BuildNavMesh();
            EditorUtility.SetDirty(surface);
        }
        catch (Exception ex)
        {
            Debug.LogWarning($"[FiveBosses] NavMesh bake warning for '{surfaceName}': {ex.Message}");
        }
    }

    /// <summary>
    /// Cleanly deletes all generated MonsterSystem &amp; ItemData assets for deprecated bonus elites
    /// (ThreeDemons &amp; AncientGolem) while keeping raw source models in Assets/Organ/Models untouched.
    /// </summary>
    private static void RemoveDeprecatedElitesFromAssets()
    {
        string[] pathsToDelete =
        {
            $"{MonsterPrefabsRoot}/Enemy_DemonBlue.prefab",
            $"{MonsterPrefabsRoot}/Enemy_DemonBrown.prefab",
            $"{MonsterPrefabsRoot}/Enemy_DemonRed.prefab",
            $"{MonsterPrefabsRoot}/Enemy_AncientGolem.prefab",
            $"{ZonePrefabsRoot}/Zone_ThreeDemons.prefab",
            $"{ZonePrefabsRoot}/Zone_AncientGolem.prefab",
            $"{AnimRoot}/DemonBlue",
            $"{AnimRoot}/DemonBrown",
            $"{AnimRoot}/DemonRed",
            $"{AnimRoot}/AncientGolem",
            $"{MonsterAnimatorBuilder.MaterialsRoot}/DemonBlue",
            $"{MonsterAnimatorBuilder.MaterialsRoot}/DemonBrown",
            $"{MonsterAnimatorBuilder.MaterialsRoot}/DemonRed",
            $"{MonsterAnimatorBuilder.MaterialsRoot}/AncientGolem",
            $"{ResourcesItemsRoot}/Boss_InfernalFiendGreaves.asset",
            $"{ResourcesItemsRoot}/Boss_AncientMonolithShield.asset"
        };

        int deleted = 0;
        for (int i = 0; i < pathsToDelete.Length; i++)
        {
            string p = pathsToDelete[i];
            if (AssetDatabase.AssetPathExists(p) || AssetDatabase.IsValidFolder(p))
            {
                if (AssetDatabase.DeleteAsset(p))
                    deleted++;
            }
        }

        if (deleted > 0)
            Debug.Log($"[FiveBosses] Deleted {deleted} deprecated ThreeDemons/AncientGolem asset(s) from MonsterSystem & Items.");
    }

    /// <summary>
    /// Removes deprecated ThreeDemons &amp; AncientGolem zones, waystones, and NavMesh surfaces from Dev_Kulpat.unity.
    /// </summary>
    private static void RemoveDeprecatedElitesFromScene(StringBuilder log)
    {
        string[] deprecatedObjNames =
        {
            "Zone_ThreeDemons",
            "Zone_AncientGolem",
            "NavMesh_Boss_ThreeDemons",
            "NavMesh_Boss_AncientGolem",
            "Waystone_ThreeDemons",
            "Waystone_AncientGolem"
        };

        int removed = 0;
        for (int i = 0; i < deprecatedObjNames.Length; i++)
        {
            GameObject go = GameObject.Find(deprecatedObjNames[i]);
            while (go != null)
            {
                UnityEngine.Object.DestroyImmediate(go);
                removed++;
                go = GameObject.Find(deprecatedObjNames[i]);
            }
        }

        // Also sweep inactive/nested zones & waystones matching deprecated IDs
        foreach (MonsterSpawnZone z in UnityEngine.Object.FindObjectsByType<MonsterSpawnZone>(FindObjectsInactive.Include))
        {
            if (z == null) continue;
            if (z.gameObject.name.Equals("Zone_ThreeDemons", StringComparison.OrdinalIgnoreCase) ||
                z.gameObject.name.Equals("Zone_AncientGolem", StringComparison.OrdinalIgnoreCase))
            {
                UnityEngine.Object.DestroyImmediate(z.gameObject);
                removed++;
            }
        }

        foreach (TeleportWaystone ws in UnityEngine.Object.FindObjectsByType<TeleportWaystone>(FindObjectsInactive.Include))
        {
            if (ws == null) continue;
            if (ws.WaystoneId.Equals("waystone_three_demons", StringComparison.OrdinalIgnoreCase) ||
                ws.WaystoneId.Equals("waystone_ancient_golem", StringComparison.OrdinalIgnoreCase) ||
                ws.gameObject.name.Equals("Waystone_ThreeDemons", StringComparison.OrdinalIgnoreCase) ||
                ws.gameObject.name.Equals("Waystone_AncientGolem", StringComparison.OrdinalIgnoreCase))
            {
                UnityEngine.Object.DestroyImmediate(ws.gameObject);
                removed++;
            }
        }

        log.AppendLine($"Removed deprecated ThreeDemons & AncientGolem objects from scene -> {removed}");
    }

    /// <summary>
    /// Organizes ALL World Boss Zones, Normal Monster Zones, NavMeshes &amp; Waystones cleanly together under the
    /// exact same Hierarchy groups (MonsterSystem_Manager + NavMesh_Zones + TeleportWaystones) so every monster
    /// and boss is effortless to find in one place!
    /// </summary>
    private static void OrganizeHierarchyWithNormalMonsters(Transform mgrParent, Transform wsParent, StringBuilder log)
    {
        if (mgrParent == null)
        {
            GameObject existingMgr = GameObject.Find("MonsterSystem_Manager");
            if (existingMgr != null) mgrParent = existingMgr.transform;
        }

        // 1. Place all 5 World Boss Zones directly inside MonsterSystem_Manager alongside Normal Monster Zones (sorted by Lv.21 -> Lv.30)
        string[] orderedBossZones =
        {
            "Zone_Minotaur",
            "Zone_TheUnknown",
            "Zone_PurpleEater",
            "Zone_DragonFly",
            "Zone_LordOfDeath"
        };

        int organizedZones = 0;
        if (mgrParent != null)
        {
            for (int i = 0; i < orderedBossZones.Length; i++)
            {
                MonsterSpawnZone found = null;
                foreach (MonsterSpawnZone z in UnityEngine.Object.FindObjectsByType<MonsterSpawnZone>(FindObjectsInactive.Include))
                {
                    if (z != null && z.gameObject.name.Equals(orderedBossZones[i], StringComparison.OrdinalIgnoreCase))
                    {
                        found = z;
                        break;
                    }
                }
                if (found == null) continue;

                if (found.transform.parent != mgrParent &&
                    (!PrefabUtility.IsPartOfPrefabInstance(found.gameObject) || PrefabUtility.IsAnyPrefabInstanceRoot(found.gameObject)))
                {
                    found.transform.SetParent(mgrParent, worldPositionStays: true);
                }
                found.transform.SetAsLastSibling();
                organizedZones++;
            }
        }

        // 2. Group ALL NavMesh_Zone_* and NavMesh_Boss_* neatly together in one 'NavMesh_Zones' folder inside MonsterSystem_Manager
        Transform navParent = null;
        GameObject sampleNormalNav = GameObject.Find("NavMesh_Zone_Slime") ?? GameObject.Find("NavMesh_Zone_Goblin");
        if (sampleNormalNav != null && sampleNormalNav.transform.parent != null && sampleNormalNav.transform.parent != mgrParent)
        {
            navParent = sampleNormalNav.transform.parent;
        }
        else if (mgrParent != null)
        {
            Transform existingNavFolder = mgrParent.Find("NavMesh_Zones");
            if (existingNavFolder == null)
            {
                var navGo = new GameObject("NavMesh_Zones");
                navGo.transform.SetParent(mgrParent, worldPositionStays: false);
                existingNavFolder = navGo.transform;
            }
            existingNavFolder.SetAsLastSibling();
            navParent = existingNavFolder;
        }

        int organizedNavs = 0;
        if (navParent != null)
        {
            NavMeshSurface[] surfaces = UnityEngine.Object.FindObjectsByType<NavMeshSurface>(FindObjectsInactive.Include);
            for (int i = 0; i < surfaces.Length; i++)
            {
                NavMeshSurface s = surfaces[i];
                if (s == null) continue;
                string n = s.gameObject.name;
                if (!n.StartsWith("NavMesh_Boss_", StringComparison.OrdinalIgnoreCase) &&
                    !n.StartsWith("NavMesh_Zone_", StringComparison.OrdinalIgnoreCase))
                    continue;

                if (s.transform.parent != navParent &&
                    (!PrefabUtility.IsPartOfPrefabInstance(s.gameObject) || PrefabUtility.IsAnyPrefabInstanceRoot(s.gameObject)))
                {
                    s.transform.SetParent(navParent, worldPositionStays: true);
                    organizedNavs++;
                }
            }
        }

        // 3. Ensure ALL Waystones (Normal + Boss) sit cleanly together inside TeleportWaystones
        if (wsParent != null)
        {
            TeleportWaystone[] allWs = UnityEngine.Object.FindObjectsByType<TeleportWaystone>(FindObjectsInactive.Include);
            for (int i = 0; i < allWs.Length; i++)
            {
                TeleportWaystone ws = allWs[i];
                if (ws == null) continue;
                if (ws.transform.parent != wsParent &&
                    (!PrefabUtility.IsPartOfPrefabInstance(ws.gameObject) || PrefabUtility.IsAnyPrefabInstanceRoot(ws.gameObject)))
                {
                    ws.transform.SetParent(wsParent, worldPositionStays: true);
                }
            }
        }

        log.AppendLine($"Hierarchy Organized -> {organizedZones}/5 Boss Zones inside MonsterSystem_Manager (with normal monsters), {organizedNavs} NavMesh surfaces grouped under '{navParent?.name ?? "root"}'");
    }

    /// <summary>
    /// Places an interactive Boss Summon &amp; Respawn Pedestal ~5.2m beside each Boss Arena Waystone (outside the entrance)
    /// so players can check live Respawn Timers, Instant Summon (150G), or toggle Heroic Mode (+50% Loot)!
    /// </summary>
    private static void PlaceOrUpdateBossSummonPedestal(
        string zoneKey, string displayName, Color accent, Vector3 waystonePos, Vector3 arenaCenter, Transform mgrParent)
    {
        Transform pedParent = mgrParent;
        if (mgrParent != null)
        {
            Transform folder = mgrParent.Find("Boss_Summon_Pedestals");
            if (folder == null)
            {
                var fg = new GameObject("Boss_Summon_Pedestals");
                fg.transform.SetParent(mgrParent, worldPositionStays: false);
                folder = fg.transform;
            }
            pedParent = folder;
        }

        string pedName = $"Pedestal_{zoneKey}";
        GameObject pedGo = GameObject.Find(pedName);
        if (pedGo == null)
        {
            pedGo = new GameObject(pedName);
            if (pedParent != null) pedGo.transform.SetParent(pedParent, worldPositionStays: true);
        }
        else if (pedParent != null && pedGo.transform.parent != pedParent)
        {
            pedGo.transform.SetParent(pedParent, worldPositionStays: true);
        }

        // Offset ~5.2m perpendicular to the arena-to-waystone line so it never collides with the Waystone
        Vector3 toArena = arenaCenter - waystonePos;
        toArena.y = 0f;
        if (toArena.sqrMagnitude < 0.01f) toArena = Vector3.forward;
        toArena.Normalize();
        Vector3 side = Vector3.Cross(Vector3.up, toArena).normalized;
        Vector3 cand = waystonePos + side * 5.2f;
        if (Physics.Raycast(new Vector3(cand.x, waystonePos.y + 12f, cand.z), Vector3.down, out RaycastHit hit, 30f, ~0, QueryTriggerInteraction.Ignore))
            cand = hit.point;
        else
            cand.y = waystonePos.y;

        pedGo.transform.position = cand;
        pedGo.transform.rotation = Quaternion.LookRotation(toArena, Vector3.up);

        BossSummonPedestal ped = pedGo.GetComponent<BossSummonPedestal>();
        if (ped == null) ped = pedGo.AddComponent<BossSummonPedestal>();
        ped.Configure($"Zone_{zoneKey}", displayName, accent);
        EditorUtility.SetDirty(ped);
    }

    /// <summary>
    /// Populates the Open World with 6 additional normal monster camps (Slime, Goblin, TurtleShell, Orc, Troll, Golem)
    /// placed cleanly on flat ground along travel routes between the Town Hub and the 5 World Boss Arenas (all inside MonsterSystem_Manager!).
    /// </summary>
    private static void PlaceAdditionalOpenWorldNormalCamps(Transform worldRoot, Transform mgrParent, StringBuilder log)
    {
        var specs = new[]
        {
            (PrefabKey: "Slime",       ObjName: "Zone_Slime_WestMeadow",      PrefXZ: new Vector3(-420f, 30f,   40f), Count: 4, MinLvl: 2,  MaxLvl: 4,  Label: "West Meadow Slimes"),
            (PrefabKey: "Goblin",      ObjName: "Zone_Goblin_RoadPatrol",     PrefXZ: new Vector3(-480f, 30f, -440f), Count: 4, MinLvl: 5,  MaxLvl: 7,  Label: "South Road Goblins"),
            (PrefabKey: "TurtleShell", ObjName: "Zone_TurtleShell_Riverbank", PrefXZ: new Vector3(-360f, 30f,  460f), Count: 4, MinLvl: 7,  MaxLvl: 10, Label: "Colosseum River Turtles"),
            (PrefabKey: "Orc",         ObjName: "Zone_Orc_FrontierOutpost",   PrefXZ: new Vector3( 360f, 30f,  480f), Count: 4, MinLvl: 11, MaxLvl: 14, Label: "Ember Road Orcs"),
            (PrefabKey: "Troll",       ObjName: "Zone_Troll_SwampApproach",   PrefXZ: new Vector3( 520f, 30f,   60f), Count: 3, MinLvl: 14, MaxLvl: 17, Label: "Marsh Road Trolls"),
            (PrefabKey: "Golem",       ObjName: "Zone_Golem_HighlandWatch",   PrefXZ: new Vector3( 380f, 30f, -420f), Count: 3, MinLvl: 17, MaxLvl: 20, Label: "Highland Watch Golems")
        };

        int placed = 0;
        for (int s = 0; s < specs.Length; s++)
        {
            var sp = specs[s];
            string zonePrefabPath = $"{ZonePrefabsRoot}/Zone_{sp.PrefabKey}.prefab";
            GameObject zonePrefab = AssetDatabase.LoadAssetAtPath<GameObject>(zonePrefabPath);
            if (zonePrefab == null) continue;

            MonsterSpawnZone existingSame = null;
            MonsterSpawnZone[] allZones = UnityEngine.Object.FindObjectsByType<MonsterSpawnZone>(FindObjectsInactive.Include);
            for (int i = 0; i < allZones.Length; i++)
            {
                if (allZones[i] != null && allZones[i].gameObject.name.Equals(sp.ObjName, StringComparison.OrdinalIgnoreCase))
                {
                    existingSame = allZones[i];
                    break;
                }
            }

            // Find clean flat ground >= 78m from all other zones and >= 110m from town center (0,0,-60)
            Vector3 bestPos = sp.PrefXZ;
            bool foundSpot = false;
            float[] radii = { 0f, 45f, 95f, 150f, 210f };
            for (int r = 0; r < radii.Length && !foundSpot; r++)
            {
                int steps = r == 0 ? 1 : 8;
                for (int k = 0; k < steps; k++)
                {
                    float ang = (k / (float)steps) * Mathf.PI * 2f;
                    Vector3 probe = new Vector3(sp.PrefXZ.x + Mathf.Cos(ang) * radii[r], 95f, sp.PrefXZ.z + Mathf.Sin(ang) * radii[r]);
                    if (!Physics.Raycast(probe, Vector3.down, out RaycastHit hit, 180f, ~0, QueryTriggerInteraction.Ignore)) continue;
                    if (hit.collider == null || hit.normal.y < 0.80f) continue;
                    string colName = hit.collider.name;
                    if (colName.IndexOf("Water", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        colName.IndexOf("River", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        colName.IndexOf("Tree", StringComparison.OrdinalIgnoreCase) >= 0) continue;
                    if (Vector2.Distance(new Vector2(hit.point.x, hit.point.z), new Vector2(0f, -60f)) < 110f) continue;

                    bool tooClose = false;
                    for (int i = 0; i < allZones.Length; i++)
                    {
                        if (allZones[i] == null || allZones[i] == existingSame) continue;
                        if (Vector2.Distance(new Vector2(hit.point.x, hit.point.z), new Vector2(allZones[i].transform.position.x, allZones[i].transform.position.z)) < 78f)
                        {
                            tooClose = true;
                            break;
                        }
                    }
                    if (tooClose) continue;
                    bestPos = hit.point;
                    foundSpot = true;
                    break;
                }
            }

            if (!foundSpot) continue;

            if (existingSame == null)
            {
                GameObject inst = (GameObject)PrefabUtility.InstantiatePrefab(zonePrefab, mgrParent);
                inst.name = sp.ObjName;
                existingSame = inst.GetComponent<MonsterSpawnZone>();
            }
            else if (mgrParent != null && existingSame.transform.parent != mgrParent)
            {
                existingSame.transform.SetParent(mgrParent, worldPositionStays: true);
            }

            if (existingSame != null)
            {
                existingSame.transform.position = bestPos;
                var so = new SerializedObject(existingSame);
                SetIntProp(so, "spawnCount", sp.Count);
                SetFloatProp(so, "slotSpacing", 11f);
                SetFloatProp(so, "territoryRadius", 18f);
                SetBoolProp(so, "useFixedZoneLevel", true);
                SetIntProp(so, "zoneMinLevel", sp.MinLvl);
                SetIntProp(so, "zoneMaxLevel", sp.MaxLvl);
                SetStrProp(so, "campDisplayName", sp.Label);
                SetBoolProp(so, "showOnWorldMap", true);
                so.ApplyModifiedPropertiesWithoutUndo();
                EditorUtility.SetDirty(existingSame);
                placed++;
            }
        }

        log.AppendLine($"Open-World Density Boost -> Placed {placed}/6 extra normal monster camps inside MonsterSystem_Manager");
    }

    private static int EnsureFiveBossQuestsOnTownNpc(Dictionary<string, ItemData> bossItems)
    {
        QuestNPC[] npcs = UnityEngine.Object.FindObjectsByType<QuestNPC>(FindObjectsInactive.Include);
        QuestNPC targetNpc = null;

        // เลือก NPC เจ้าของเควส mq_06_boss_ogre (Frontier Warden) เพื่อให้เควสบอส 7-11 ต่อท้ายเควส 1-6 อย่างถูกต้อง!
        for (int i = 0; i < npcs.Length; i++)
        {
            if (npcs[i] == null || npcs[i].questChain == null) continue;
            for (int q = 0; q < npcs[i].questChain.Count; q++)
            {
                if (npcs[i].questChain[q] != null && npcs[i].questChain[q].questId == "mq_06_boss_ogre")
                {
                    targetNpc = npcs[i];
                    break;
                }
            }
            if (targetNpc != null) break;
        }
        if (targetNpc == null)
        {
            for (int i = 0; i < npcs.Length; i++)
            {
                if (npcs[i] != null && npcs[i].questChain != null && npcs[i].questChain.Count > 0)
                {
                    targetNpc = npcs[i];
                    break;
                }
            }
        }
        if (targetNpc == null && npcs.Length > 0) targetNpc = npcs[0];
        if (targetNpc == null) return 0;

        // ล้างเควส mq_07..mq_11 ที่อาจตกค้างอยู่บน NPC ตัวอื่น (เช่น Village Elder) เพื่อไม่ให้เควสซ้ำซ้อน
        for (int i = 0; i < npcs.Length; i++)
        {
            if (npcs[i] == null || npcs[i] == targetNpc || npcs[i].questChain == null) continue;
            int removed = npcs[i].questChain.RemoveAll(q => q != null && !string.IsNullOrEmpty(q.questId) &&
                (q.questId.StartsWith("mq_07") || q.questId.StartsWith("mq_08") || q.questId.StartsWith("mq_09") ||
                 q.questId.StartsWith("mq_10") || q.questId.StartsWith("mq_11")));
            if (removed > 0) EditorUtility.SetDirty(npcs[i]);
        }

        if (targetNpc.questChain == null) targetNpc.questChain = new List<NpcQuestConfig>();

        // Determine prerequisite from the last pre-existing quest (mq_06_boss_ogre on Frontier Warden)
        string lastPreId = "mq_06_boss_ogre";
        for (int i = 0; i < targetNpc.questChain.Count; i++)
        {
            var q = targetNpc.questChain[i];
            if (q != null && !string.IsNullOrEmpty(q.questId) && !q.questId.StartsWith("mq_07") &&
                !q.questId.StartsWith("mq_08") && !q.questId.StartsWith("mq_09") &&
                !q.questId.StartsWith("mq_10") && !q.questId.StartsWith("mq_11"))
            {
                lastPreId = q.questId;
            }
        }

        ItemData GetItem(string id) => bossItems != null && bossItems.TryGetValue(id, out ItemData it) ? it : null;
        EnemyNPC LoadNpc(string n) => AssetDatabase.LoadAssetAtPath<EnemyNPC>($"{MonsterPrefabsRoot}/{n}.prefab");

        var newQuests = new List<NpcQuestConfig>
        {
            new NpcQuestConfig
            {
                questId = "mq_07_minotaur",
                questTitle = "Colosseum Warbull (Lv.21–24)",
                prerequisiteQuestId = lastPreId,
                recommendedLevel = 21,
                targetZoneHint = "Ancient Colosseum (SE River Arena)",
                targetMonsterPrefab = LoadNpc("Enemy_Minotaur"),
                targetMonsterNameContains = "Minotaur",
                requiredKillCount = 1,
                rewardItem = GetItem("boss_minotaur_horn"),
                rewardItemAmount = 1,
                rewardExp = 1200,
                rewardGold = 600,
                offerDialogLines = new[]
                {
                    "ยอดเยี่ยมมากนักรบ! แต่ภัยคุกคามระดับ World Boss เพิ่งเริ่มต้นเท่านั้น",
                    "กระทิงยักษ์ Minotaur ยึดโคลอสเซียมโบราณไว้ ช่วยไปโค่นมันแล้วกลับมาเอาแตรศึก Minotaur Warhorn ได้เลย!"
                },
                inProgressDialogLines = new[] { "ระวังท่าพุ่งชน Bulldozer Charge และคลื่นสั่นสะเทือนเฟส 2 ของ Minotaur ให้ดีนะ!" },
                readyToTurnInDialogLines = new[] { "สุดยอดมาก! โคลอสเซียมสงบลงแล้ว รับรางวัลและเตรียมรับศึกต่อไปได้เลย!" },
                completedDialogLines = new[] { "พลังของเจ้าพร้อมท้าทายลานหิมะแล้ว!" }
            },
            new NpcQuestConfig
            {
                questId = "mq_08_the_unknown",
                questTitle = "The Unknown Trio (Lv.22–26)",
                prerequisiteQuestId = "mq_07_minotaur",
                recommendedLevel = 22,
                targetZoneHint = "Frost Sanctum (Snow Boss Arena)",
                targetMonsterPrefab = null,
                targetMonsterNameContains = "TheUnknownSmall,TheUnknownMedium,TheUnknownLarge",
                requiredKillCount = 3,
                rewardItem = GetItem("boss_void_core"),
                rewardItemAmount = 1,
                rewardExp = 1600,
                rewardGold = 800,
                offerDialogLines = new[]
                {
                    "บนลานน้ำแข็งทางตะวันตกเฉียงใต้ มีเงาปริศนา The Unknown ปรากฏตัวพร้อมกันถึง 3 ร่าง!",
                    "จงกำจัดพวกมันทั้ง 3 ร่าง (เล็ก/กลาง/ใหญ่) แล้วนำข่าวดีกลับมาให้ข้า!"
                },
                inProgressDialogLines = new[] { "พยายามแยกจังหวะสู้ทีละตัว และระวังสถานะหนาวสั่น (Chill) ด้วยนะ!" },
                readyToTurnInDialogLines = new[] { "เหลือเชื่อ! เจ้าพิชิตร่างปริศนาทั้ง 3 ได้ครบหมดแล้ว นี่คือ Frost Void Core รางวัลของเจ้า!" },
                completedDialogLines = new[] { "ลานน้ำแข็งปลอดภัยแล้ว แต่แท่นคริสตัลสีม่วงกำลังปะทุ!" }
            },
            new NpcQuestConfig
            {
                questId = "mq_09_purple_eater",
                questTitle = "Soul-Devouring Dragon (Lv.24–27)",
                prerequisiteQuestId = "mq_08_the_unknown",
                recommendedLevel = 24,
                targetZoneHint = "Crystal Altar (West Purple Altar)",
                targetMonsterPrefab = LoadNpc("Enemy_PurpleEater"),
                targetMonsterNameContains = "PurpleEater",
                requiredKillCount = 1,
                rewardItem = GetItem("boss_soul_essence"),
                rewardItemAmount = 1,
                rewardExp = 2000,
                rewardGold = 1000,
                offerDialogLines = new[]
                {
                    "มังกรกินวิญญาณ Purple Eater กำลังสูบพลังชีวิตผู้คนอยู่ที่แท่นคริสตัลสีม่วง!",
                    "รีบไปปราบมันก่อนที่มันจะกลืนกินวิญญาณทั้งอาณาจักร!"
                },
                inProgressDialogLines = new[] { "อย่าปล่อยให้มันสูบเลือดตอนร่าย Soul Singularity ในเฟส 2 เด็ดขาด!" },
                readyToTurnInDialogLines = new[] { "แท่นคริสตัลสงบลงแล้ว! นี่คือน้ำอมฤต Soul Dragon Elixir สำหรับศึกมังกรเพลิง!" },
                completedDialogLines = new[] { "อีกเพียง 2 มหาบอสเท่านั้น โลกนี้ก็จะสงบสุข!" }
            },
            new NpcQuestConfig
            {
                questId = "mq_10_dragon_fly",
                questTitle = "Inferno Sky Dragon (Lv.25–28)",
                prerequisiteQuestId = "mq_09_purple_eater",
                recommendedLevel = 25,
                targetZoneHint = "Ember Peak (Red Boss Arena)",
                targetMonsterPrefab = LoadNpc("Enemy_DragonFly"),
                targetMonsterNameContains = "DragonFly",
                requiredKillCount = 1,
                rewardItem = GetItem("boss_ember_scale"),
                rewardItemAmount = 1,
                rewardExp = 2500,
                rewardGold = 1250,
                offerDialogLines = new[]
                {
                    "ราชันย์มังกรเพลิงเวหา Dragon Fly กำลังเผาผลาญยอดเขาสีชาด!",
                    "ขึ้นไปที่ Red Boss Arena แล้วโค่นมันลงให้จงได้!"
                },
                inProgressDialogLines = new[] { "ระวังเปลวไฟกรวย Inferno Breath และท่าทะยานทิ้งดิ่ง Skyfire Dive Bomb ในเฟส 2!" },
                readyToTurnInDialogLines = new[] { "เจ้าสยบมังกรเพลิงเวหาได้แล้ว! เตรียมตัวให้พร้อมสำหรับบอสสูงสุดในบึงกระดูก!" },
                completedDialogLines = new[] { "เหลือเพียงจ้าวแห่งความตาย Lord of the Death เท่านั้น!" }
            },
            new NpcQuestConfig
            {
                questId = "mq_11_lord_of_death",
                questTitle = "Sovereign of the Boneyard (Lv.26–30)",
                prerequisiteQuestId = "mq_10_dragon_fly",
                recommendedLevel = 26,
                targetZoneHint = "Boneyard Marsh (East Swamp Arena)",
                targetMonsterPrefab = LoadNpc("Enemy_LordOfDeath"),
                targetMonsterNameContains = "LordOfDeath",
                requiredKillCount = 1,
                rewardItem = GetItem("boss_death_sovereign_plate"),
                rewardItemAmount = 1,
                rewardExp = 3500,
                rewardGold = 2000,
                offerDialogLines = new[]
                {
                    "นี่คือภารกิจสูงสุด... จ้าวแห่งความตาย Lord of the Death ตื่นขึ้นแล้วกลางบึงกระดูก!",
                    "จงโค่นมันลงเพื่อนำความสงบสุขกลับคืนสู่อาณาจักร และรับเกราะตำนาน Sovereign Boneyard Cuirass!"
                },
                inProgressDialogLines = new[] { "ระวังคำสาปมรณะและฝูงสมุนที่มันปลุกขึ้นในเฟส 2!" },
                readyToTurnInDialogLines = new[] { "ตำนานบทใหม่ถือกำเนิดแล้ว! เจ้าคือผู้พิชิตจ้าวแห่งความตายอย่างแท้จริง!" },
                completedDialogLines = new[] { "อาณาจักรแห่งนี้จะจารึกชื่อของเจ้าไว้ตลอดกาล!" }
            }
        };

        for (int i = 0; i < newQuests.Count; i++)
        {
            NpcQuestConfig nq = newQuests[i];
            int idx = targetNpc.questChain.FindIndex(q => q != null && q.questId == nq.questId);
            if (idx >= 0) targetNpc.questChain[idx] = nq;
            else targetNpc.questChain.Add(nq);
        }

        EditorUtility.SetDirty(targetNpc);
        return newQuests.Count;
    }

    // ---- Helpers ----

    private static Dictionary<string, AnimationClip> ExtractClipsFromFolder(string folder)
    {
        var dict = new Dictionary<string, AnimationClip>(StringComparer.OrdinalIgnoreCase);
        if (!Directory.Exists(folder)) return dict;
        string[] guids = AssetDatabase.FindAssets("t:AnimationClip", new[] { folder });
        for (int i = 0; i < guids.Length; i++)
        {
            string path = AssetDatabase.GUIDToAssetPath(guids[i]);
            UnityEngine.Object[] assets = AssetDatabase.LoadAllAssetsAtPath(path);
            string fileStem = Path.GetFileNameWithoutExtension(path);
            for (int j = 0; j < assets.Length; j++)
            {
                if (assets[j] is AnimationClip clip && !clip.name.StartsWith("__preview__"))
                {
                    if (!dict.ContainsKey(fileStem)) dict[fileStem] = clip;
                    if (!dict.ContainsKey(clip.name)) dict[clip.name] = clip;
                }
            }
        }
        return dict;
    }

    private static Dictionary<string, AnimationClip> ExtractClipsFromController(string controllerPath)
    {
        var dict = new Dictionary<string, AnimationClip>(StringComparer.OrdinalIgnoreCase);
        AnimatorController ctrl = AssetDatabase.LoadAssetAtPath<AnimatorController>(controllerPath);
        if (ctrl == null) return dict;
        for (int l = 0; l < ctrl.layers.Length; l++)
        {
            ChildAnimatorState[] states = ctrl.layers[l].stateMachine.states;
            for (int s = 0; s < states.Length; s++)
            {
                if (states[s].state.motion is AnimationClip clip)
                {
                    dict[states[s].state.name] = clip;
                    if (!dict.ContainsKey(clip.name)) dict[clip.name] = clip;
                }
            }
        }
        return dict;
    }

    private static AnimationClip FindClip(Dictionary<string, AnimationClip> dict, string key)
    {
        if (string.IsNullOrEmpty(key)) return null;
        if (dict.TryGetValue(key, out AnimationClip exact)) return exact;
        foreach (var kv in dict)
        {
            if (kv.Key.IndexOf(key, StringComparison.OrdinalIgnoreCase) >= 0)
                return kv.Value;
        }
        return null;
    }

    private static AnimationClip FirstAnyClip(Dictionary<string, AnimationClip> dict)
    {
        foreach (var kv in dict)
            if (kv.Value != null) return kv.Value;
        return null;
    }

    private static void EnsureUrpMaterialsOnRenderers(Renderer[] renderers, string bossId)
    {
        Shader urpLit = Shader.Find("Universal Render Pipeline/Lit");
        if (urpLit == null) return;

        string matDir = $"{MonsterAnimatorBuilder.MaterialsRoot}/{bossId}";
        EnsureFolder(matDir);

        var clonedCache = new Dictionary<Material, Material>();
        for (int i = 0; i < renderers.Length; i++)
        {
            Renderer r = renderers[i];
            if (r == null) continue;
            Material[] mats = r.sharedMaterials;
            bool changed = false;
            for (int m = 0; m < mats.Length; m++)
            {
                Material src = mats[m];
                if (src == null) continue;
                bool isUrp = src.shader != null && src.shader.name.Contains("Universal Render Pipeline");
                if (isUrp)
                {
                    if (!src.IsKeywordEnabled("_EMISSION"))
                    {
                        src.EnableKeyword("_EMISSION");
                        EditorUtility.SetDirty(src);
                    }
                    continue;
                }

                if (!clonedCache.TryGetValue(src, out Material urpMat))
                {
                    string safeName = src.name.Replace("/", "_").Replace("\\", "_").Replace(" ", "_");
                    string dstPath = $"{matDir}/Mat_{bossId}_{safeName}.mat";
                    urpMat = AssetDatabase.LoadAssetAtPath<Material>(dstPath);
                    if (urpMat == null)
                    {
                        urpMat = new Material(urpLit);
                        AssetDatabase.CreateAsset(urpMat, dstPath);
                    }
                    else
                    {
                        urpMat.shader = urpLit;
                    }

                    Texture mainTex = src.HasProperty("_BaseMap") ? src.GetTexture("_BaseMap") : null;
                    if (mainTex == null && src.HasProperty("_MainTex")) mainTex = src.GetTexture("_MainTex");
                    Color col = src.HasProperty("_BaseColor") ? src.GetColor("_BaseColor")
                              : (src.HasProperty("_Color") ? src.GetColor("_Color") : Color.white);
                    Texture bump = src.HasProperty("_BumpMap") ? src.GetTexture("_BumpMap") : null;

                    if (mainTex != null) urpMat.SetTexture("_BaseMap", mainTex);
                    urpMat.SetColor("_BaseColor", col);
                    if (bump != null)
                    {
                        urpMat.SetTexture("_BumpMap", bump);
                        urpMat.EnableKeyword("_NORMALMAP");
                    }
                    urpMat.SetColor("_EmissionColor", Color.black);
                    urpMat.EnableKeyword("_EMISSION");
                    EditorUtility.SetDirty(urpMat);
                    clonedCache[src] = urpMat;
                }

                mats[m] = urpMat;
                changed = true;
            }
            if (changed) r.sharedMaterials = mats;
        }
    }

    private static Bounds ComputeCombinedRendererBounds(Renderer[] renderers)
    {
        bool init = false;
        Bounds b = new Bounds(Vector3.zero, Vector3.one);
        for (int i = 0; i < renderers.Length; i++)
        {
            if (renderers[i] == null) continue;
            if (!init) { b = renderers[i].bounds; init = true; }
            else b.Encapsulate(renderers[i].bounds);
        }
        return b;
    }

    private static Transform FindChildRecursive(Transform root, string targetName)
    {
        if (root == null) return null;
        if (root.name.Equals(targetName, StringComparison.OrdinalIgnoreCase)) return root;
        for (int i = 0; i < root.childCount; i++)
        {
            Transform hit = FindChildRecursive(root.GetChild(i), targetName);
            if (hit != null) return hit;
        }
        return null;
    }

    private static void EnsureFolder(string assetFolderPath)
    {
        string[] parts = assetFolderPath.Split('/');
        string cur = parts[0];
        for (int i = 1; i < parts.Length; i++)
        {
            string next = cur + "/" + parts[i];
            if (!AssetDatabase.IsValidFolder(next))
                AssetDatabase.CreateFolder(cur, parts[i]);
            cur = next;
        }
    }

    private static void SetObjProp(SerializedObject so, string name, UnityEngine.Object val)
    {
        var p = so.FindProperty(name);
        if (p != null) p.objectReferenceValue = val;
    }
    private static void SetIntProp(SerializedObject so, string name, int val)
    {
        var p = so.FindProperty(name);
        if (p != null) p.intValue = val;
    }
    private static void SetFloatProp(SerializedObject so, string name, float val)
    {
        var p = so.FindProperty(name);
        if (p != null) p.floatValue = val;
    }
    private static void SetBoolProp(SerializedObject so, string name, bool val)
    {
        var p = so.FindProperty(name);
        if (p != null) p.boolValue = val;
    }
    private static void SetStrProp(SerializedObject so, string name, string val)
    {
        var p = so.FindProperty(name);
        if (p != null) p.stringValue = val;
    }
}
#endif
