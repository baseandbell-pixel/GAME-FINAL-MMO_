using System;
using System.Collections.Generic;
using UnityEngine;

public enum MonsterArchetype
{
    /// <summary>นักรบ (เช่น Orc): เดินคุมเชิง + ยกการ์ดกันสแปม + ฟันสวน + การ์ดแตก</summary>
    Warrior = 0,
    /// <summary>นักล่าคล่องตัว (เช่น Goblin/Wolf): ไม่ยกการ์ด, วิ่งวนไว + พุ่งกระโจนปิดระยะกันผู้เล่นวิ่งหนี</summary>
    Skirmisher = 1,
    /// <summary>จอมพลัง (เช่น Troll/Ogre): Super Armor ตีไม่สะดุ้ง + ฟาดหนักมีวงแดงเตือนพื้น</summary>
    Brute = 2
}

public enum MonsterCombatRole
{
    /// <summary>นักรบประชิดมาตรฐาน (เดินเข้าตี/ยกการ์ด/พุ่งกระโจน)</summary>
    Melee = 0,
    /// <summary>สายยิงไกล (รักษาระยะ 6-11m แล้วยิงลูกพลัง Projectile ให้ผู้เล่นกลิ้งหลบ)</summary>
    RangedCaster = 1,
    /// <summary>สายซัพพอร์ต/หมอผีแคมป์ (ร่ายลำแสงสีเขียวฮีลเพื่อนที่บาดเจ็บในแคมป์ — ขัดจังหวะได้ด้วยการตี!)</summary>
    SupportShaman = 2
}

/// <summary>
/// ชุดสกิลเฉพาะตัวสำหรับบอสแต่ละสายพันธุ์ (ทำงานเมื่อ <see cref="MonsterAnimationConfig.isBoss"/> = true)
/// </summary>
public enum BossSkillKit
{
    /// <summary>BossOgre เดิม: Ground Slam + 360° Cleave</summary>
    DefaultOgre = 0,
    /// <summary>Purple Eater (มังกรกินวิญญาณ): Soul Fireball Volley (ยิงลูกแก้ววิญญาณ 3 ลูกดูดเลือด) + Tail Sweep Vortex</summary>
    SoulEaterDragon = 1,
    /// <summary>The Unknown (บอสปริศนา 3 ขนาด): Void Rift Nova (ระเบิดรอยแยกน้ำแข็งใต้เท้า) + Phantom Blink Strike (พุ่งวาปฟัน)</summary>
    UnknownFrostVoid = 2,
    /// <summary>Minotaur (บอสกระทิง): Bulldozer Charge (พุ่งชนเป็นเส้นตรงยาว) + Earthshaker Stomp (กระทืบคลื่นช็อกเวฟ)</summary>
    MinotaurWarbull = 3,
    /// <summary>DragonFly (มังกรบินพ่นไฟ): Inferno Flame Breath (พ่นไฟกรวย 90°) + Skyfire Meteor Barrage (ฝนอุกกาบาต 4 ลูก)</summary>
    DragonFlyInferno = 4,
    /// <summary>Lord of the Death (บอสกระโหลก): Soul Reaper Curse (เสามรณะดูดเลือดใต้เท้าทุกคน) + Death Scythe Cleave</summary>
    LordOfDeathNecro = 5,
    /// <summary>3Demon Trio (ปีศาจสามธาตุ Blue/Brown/Red): ยิงบอลธาตุ + ระเบิดวงไฟ/น้ำแข็ง</summary>
    ThreeDemonsElite = 6,
    /// <summary>Ancient Golem Elite (โกเลมโบราณ): ทุบพื้นสั่นสะเทือน + คลื่นหินกระเด็น</summary>
    AncientGolemElite = 7
}

public enum MonsterLootRollMode
{
    /// <summary>Each entry rolls independently against its Drop Rate (%). If all miss, nothing drops.</summary>
    IndependentPerItem = 0,
    /// <summary>Rolls 0..100 once across the table. Any remaining percentage up to 100% drops nothing.</summary>
    SinglePickTable = 1
}

[Serializable]
public class MonsterLootDropEntry
{
    [Tooltip("Drag any ItemData asset from the project here.")]
    public ItemData item;
    [Tooltip("Chance to drop in percent (0% = never, 100% = guaranteed).")]
    [Range(0f, 100f)] public float dropRatePercent = 25f;
    [Min(1)] public int minAmount = 1;
    [Min(1)] public int maxAmount = 1;
}

/// <summary>
/// Per-monster animation, species stat scaling, combat timing, loose-coupled loot drop table,
/// hit-flash, and optional 3D audio configuration asset.
/// 100% self-contained inside Assets/MonsterSystem — rebuilding prefabs NEVER wipes your tuned values or loot!
/// </summary>
[CreateAssetMenu(fileName = "Config_Monster", menuName = "Monster System/Monster Animation Config")]
public class MonsterAnimationConfig : ScriptableObject
{
    [Header("1. ชื่อ ระดับ & นิสัย AI ของมอนสเตอร์")]
    public string monsterName = "Monster";
    [Tooltip("นิสัยการต่อสู้: Warrior (ยกการ์ด/สวน) | Skirmisher (ไว/พุ่งกระโจน) | Brute (Super Armor/ฟาดหนักมีวงแดง)")]
    public MonsterArchetype archetype = MonsterArchetype.Warrior;
    [Tooltip("ติ๊กถ้ามอนตัวนี้เป็นบอส (เปิด Super Armor ตีไม่สะดุ้งอัตโนมัติ)")]
    public bool isBoss = false;
    [Tooltip("บทบาทการต่อสู้สำหรับมอนสเตอร์ทั่วไป: Melee / RangedCaster / SupportShaman")]
    public MonsterCombatRole combatRole = MonsterCombatRole.Melee;
    [Tooltip("สีลูกพลังของมอนสายยิงไกล (RangedCaster)")]
    public Color rangedProjectileColor = new Color(0.45f, 1.0f, 0.30f, 1f);
    [Tooltip("ระยะโจมตีของมอนสายยิงไกล (เมตร)")]
    [Min(4.0f)] public float rangedAttackRange = 11.5f;

    [Header("1.5 ชุดสกิลเฉพาะตัว & ธีม UI ของบอส (ใช้เมื่อ isBoss = true)")]
    [Tooltip("เลือกชุดสกิลเฉพาะตัวที่ตรงกับลักษณะและแอนิเมชันของบอสตัวนี้")]
    public BossSkillKit bossSkillKit = BossSkillKit.DefaultOgre;
    [Tooltip("ฉายาบอสภาษาอังกฤษที่แสดงบน BossHudUI (เว้นว่าง = World Boss)")]
    public string bossTitleEn = "";
    [Tooltip("ฉายาบอสภาษาไทยที่แสดงบน BossHudUI (เว้นว่าง = บอสโลก)")]
    public string bossTitleTh = "";
    [Tooltip("สีประจำตัวบอสบน BossHudUI (วงไอคอน + ขอบแถบเลือด + Cast Bar)")]
    public Color bossHudAccentColor = new Color(0.86f, 0.24f, 0.18f, 1f);
    [Tooltip("สีหลักของเอฟเฟกต์วงเตือนสกิล/ลูกพลังของบอสตัวนี้")]
    public Color bossSkillVfxColor = new Color(1.0f, 0.22f, 0.12f, 1f);

    [Header("2. ตัวคูณสเตตัสเฉพาะสายพันธุ์ (คูณเพิ่มจากเลเวลโซน)")]
    [Tooltip("ตัวคูณเลือด (เช่น 1.35 จะได้เลือด ~162 ที่ Lv.1 สมดุลโซนเริ่มต้น และยังโตตามเลเวลโซน)")]
    [Min(0.2f)] public float healthMultiplier = 1.35f;
    [Tooltip("ตัวคูณพลังโจมตี (เช่น 1.38 จะได้โจมตี 11 ที่ Lv.1 บนฐาน ATK 8)")]
    [Min(0.2f)] public float damageMultiplier = 1.38f;
    [Tooltip("พลังป้องกันเสริมประจำสายพันธุ์")]
    [Min(0)] public int defenseBonus = 1;

    [Header("3. ระยะตี & จังหวะดาเมจลง")]
    [Tooltip("ระยะโจมตีประชิด (เมตร)")]
    [Min(1.0f)] public float attackRange = 2.5f;
    [Tooltip("วินาทีตั้งแต่เริ่มง้างจนแขนฟันโดน (ช่วงนี้ผู้เล่นกลิ้งหลบได้)")]
    [Min(0.05f)] public float attackImpactDelay = 0.40f;
    [Min(0.05f)] public float counterImpactDelay = 0.36f;

    [Header("4. ตารางของดรอป (ลาก ItemData ของเพื่อนมาใส่ + ปรับเรท %)")]
    [Tooltip("IndependentPerItem = ทอยแยกทีละชิ้น (ไม่ติดเลย = ไม่ออก) | SinglePickTable = ทอยเลือก 1 ชิ้นจาก 100%")]
    public MonsterLootRollMode lootRollMode = MonsterLootRollMode.IndependentPerItem;
    [Tooltip("จำกัดจำนวนชิ้นสูงสุดที่ดรอปได้ต่อการฆ่า 1 ตัวในโหมด Independent (0 = ไม่จำกัด)")]
    [Min(0)] public int maxDropsPerKill = 0;
    public List<MonsterLootDropEntry> lootDrops = new List<MonsterLootDropEntry>();

    [Header("5. ดรอปเงิน Gold เสริม (ตั้ง 0% = ปิดไว้)")]
    [Range(0f, 100f)] public float goldDropChancePercent = 0f;
    [Min(0)] public int minGold = 5;
    [Min(0)] public int maxGold = 15;

    [Header("6. การสะดุ้ง / Super Armor")]
    [Tooltip("มอนทั่วไปจะสะดุ้งตอนโดนตี ถ้าเป็นบอสจะไม่สะดุ้ง")]
    public bool canFlinch = true;
    [Min(0f)] public float hitReactCooldown = 0.25f;

    [Header("7. จำนวนท่าโจมตี / สกิล")]
    [Range(1, 3)] public int attackVariantCount = 2;
    [Range(1, 3)] public int skillVariantCount = 1;

    [Header("8. การเดิน & ล็อกสะโพกกันสไลด์")]
    [Min(0.01f)] public float speedDampTime = 0.14f;
    [Min(0.1f)] public float walkSpeedThreshold = 1.6f;
    [Min(0.5f)] public float runSpeedThreshold = 4.2f;
    [Min(0.01f)] public float moveStopEpsilon = 0.05f;
    [Tooltip("ล็อกแกน XZ ของสะโพกตอนยังมีชีวิต กันอนิเมชันสไลด์หลุดตัว")]
    public bool lockHipsXZInPlace = true;

    [Header("9. แสงกระพริบตอนโดนตี / บล็อก")]
    public bool enableHitFlash = true;
    [Min(0.02f)] public float hitFlashDuration = 0.11f;
    public Color hitFlashEmissionColor = new Color(0.85f, 0.25f, 0.20f, 1f);
    public Color blockFlashEmissionColor = new Color(1.0f, 0.72f, 0.18f, 1f);

    [Header("10. ความสูงโมเดลในโลกจริง (เมตร)")]
    [Min(0.5f)] public float targetWorldHeight = 2.15f;

    [Header("11. เสียง 3D (ไม่บังคับ — เว้นว่างได้ไม่ Error)")]
    [Range(0f, 1f)] public float audioVolume = 0.85f;
    public AudioClip[] attackSwingClips;
    public AudioClip[] hitReactClips;
    public AudioClip guardRaiseClip;
    public AudioClip guardBlockClip;
    public AudioClip guardBreakClip;
    public AudioClip deathClip;

    /// <summary>Effective flinch flag: Bosses and Brute archetype never flinch (Super Armor).</summary>
    public bool EffectiveCanFlinch => !isBoss && archetype != MonsterArchetype.Brute && canFlinch;

    /// <summary>Computes exact probability (0..100%) that killing this monster drops NO items.</summary>
    public float CalculateNoDropProbabilityPercent(float dropRateMultiplier = 1f)
    {
        if (lootDrops == null || lootDrops.Count == 0 || dropRateMultiplier <= 0f)
            return 100f;

        if (lootRollMode == MonsterLootRollMode.SinglePickTable)
        {
            float sum = 0f;
            for (int i = 0; i < lootDrops.Count; i++)
            {
                var e = lootDrops[i];
                if (e == null || e.item == null || e.dropRatePercent <= 0f) continue;
                sum += Mathf.Max(0f, e.dropRatePercent * dropRateMultiplier);
            }
            return Mathf.Clamp(100f - sum, 0f, 100f);
        }

        double missProb = 1.0;
        bool hasAnyValid = false;
        for (int i = 0; i < lootDrops.Count; i++)
        {
            var e = lootDrops[i];
            if (e == null || e.item == null || e.dropRatePercent <= 0f) continue;
            hasAnyValid = true;
            double p = Mathf.Clamp01((e.dropRatePercent * dropRateMultiplier) / 100f);
            missProb *= (1.0 - p);
        }
        return hasAnyValid ? (float)(missProb * 100.0) : 100f;
    }

    /// <summary>Returns the sum of valid item drop rates (useful to warn if SinglePickTable exceeds 100%).</summary>
    public float CalculateTotalConfiguredPercent()
    {
        if (lootDrops == null) return 0f;
        float sum = 0f;
        for (int i = 0; i < lootDrops.Count; i++)
        {
            var e = lootDrops[i];
            if (e == null || e.item == null || e.dropRatePercent <= 0f) continue;
            sum += e.dropRatePercent;
        }
        return sum;
    }
}
