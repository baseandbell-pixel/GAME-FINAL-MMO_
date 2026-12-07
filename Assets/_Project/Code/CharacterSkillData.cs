using System;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// รหัสตัวละคร / คลาสสำหรับระบบเลือกตัวละครและสกิลแบบ Data-Driven
/// (รองรับ Aurelia เป็นตัวละครแรก, Elara เป็นจอมเวทคนที่ 2 และขยายตัวต่อไปในอนาคตได้ทันที)
/// </summary>
public enum CharacterIdentityId : byte
{
    Aurelia = 0,
    Elara = 1
}

/// <summary>
/// ข้อมูลโปรไฟล์ตัวละครแต่ละตัวสำหรับแสดงบนหน้า Popup เลือกตัวละครก่อนเข้าเกม
/// </summary>
[Serializable]
public struct CharacterRosterEntry
{
    public CharacterIdentityId Id;
    public string DisplayName;
    public string Title;
    public string RoleEn;
    public string RoleTh;
    public string DescriptionEn;
    public string DescriptionTh;
    public bool HasActiveSkills;
    public Color AccentColor;
    public string BadgeTextEn;
    public string BadgeTextTh;
}

/// <summary>
/// คลังรายชื่อตัวละครที่เล่นได้ทั้งหมด (ใช้ร่วมกันทั้ง UI เลือกตัวละคร, ระบบ Profile และ GameSceneController)
/// </summary>
public static class CharacterRosterCatalog
{
    public static readonly CharacterRosterEntry Aurelia = new CharacterRosterEntry
    {
        Id = CharacterIdentityId.Aurelia,
        DisplayName = "Aurelia",
        Title = "The Crimson Vanguard",
        RoleEn = "Vanguard Bruiser • GreatSword",
        RoleTh = "นักรบดาบยักษ์แนวหน้า • GreatSword",
        DescriptionEn = "[Q] Crimson Cyclone (360° Spin) • [X] Sovereign Breaker (Auto Lock-On Dash Strike) • Passive: Aegis Valor (0-100)",
        DescriptionTh = "[Q] พายุคมดาบสีชาด (หมุน 360°) • [X] ทัณฑ์ผ่าปฐพี (พุ่งล็อคเป้าฟาดดาบ) • พาสซีฟ: เกจสุริยัน Aegis Valor",
        HasActiveSkills = true,
        AccentColor = new Color(0.92f, 0.28f, 0.24f, 1f),
        BadgeTextEn = "SKILLS READY",
        BadgeTextTh = "สกิลพร้อมใช้งาน"
    };

    public static readonly CharacterRosterEntry Elara = new CharacterRosterEntry
    {
        Id = CharacterIdentityId.Elara,
        DisplayName = "Elara",
        Title = "The Arcane Scholar",
        RoleEn = "Arcane Mage • Ranged Spellcaster",
        RoleTh = "จอมเวทเอลฟ์ • สายเวทมนตร์ระยะไกล",
        DescriptionEn = "[LMB] Arcane Bolt (14m) • [Q] Astral Nova (360° Knockback Pulse) • [X] Arcane Comet (Lock-On Ranged AoE) • Passive: Astral Resonance (0-100)",
        DescriptionTh = "[คลิกซ้าย] ศรเวทอาร์เคน (14m) • [Q] แอสทรัลโนวา (ระเบิดผลักศัตรู 360°) • [X] ดาวตกอาร์เคน (ล็อคเป้าระยะไกล AoE) • พาสซีฟ: Astral Resonance",
        HasActiveSkills = true,
        AccentColor = new Color(0.32f, 0.72f, 0.98f, 1f),
        BadgeTextEn = "SKILLS READY",
        BadgeTextTh = "สกิลพร้อมใช้งาน"
    };

    public static readonly CharacterRosterEntry[] All = { Aurelia, Elara };

    public static CharacterRosterEntry Get(CharacterIdentityId id)
    {
        return id == CharacterIdentityId.Elara ? Elara : Aurelia;
    }
}

/// <summary>
/// ช่องสกิลประจำตัวละคร (3 Active Skills: [Q], [X], [C])
/// </summary>
public enum SkillSlotIndex : byte
{
    Skill1 = 0,
    Skill2 = 1,
    Skill3 = 2
}

/// <summary>
/// ข้อมูลจำเพาะของสกิลแต่ละท่า เพื่อเชื่อมทั้งระบบต่อสู้, UI, และระบบเสียงจากจุดเดียว
/// </summary>
[Serializable]
public struct CharacterSkillSpec
{
    public SkillSlotIndex Slot;
    public string SkillName;
    public string ThaiSubtitle;
    public Key DefaultKey;
    public float CooldownSeconds;
    public float StaminaCost;
    public float CastLockDuration;
    public float BaseRadius;
    public float EmpoweredRadius;
    public float BaseDamageMultiplier;
    public float EmpoweredCritMultiplier;
    public int MaxTargets;
    public Color AccentColor;
}

/// <summary>
/// ข้อมูลตัวละครและสกิลทั้งหมดของ Aurelia ("The Crimson Vanguard" — Vanguard Bruiser / GreatSword Duelist)
/// ปรับแต่งตัวเลขสมดุลจากจุดเดียวเพื่อให้ตรงกันทั้งฝั่ง Client, StateAuthority, UI และคู่มือ [H]
/// </summary>
public static class AureliaSkillCatalog
{
    public const string CharacterName = "Aurelia";
    public const string CharacterTitle = "The Crimson Vanguard";
    public const string ClassArchetype = "Vanguard Bruiser / GreatSword Duelist";
    public const string ResourceName = "Aegis Valor";
    public const string PassiveName = "Oath of the Sunblade";

    // ค่าสมดุลเกจ Aegis Valor (0..100)
    public const float MaxValor = 100f;
    public const float ValorPoiseThreshold = 50f;
    public const float ValorBlockStaminaMultiplier = 0.80f; // ลด Stamina ตอนบล็อกลง 20% เมื่อ Valor >= 50
    public const float ValorGainNormalHit = 12f;
    public const float ValorGainComboFinisher = 26f;
    public const float ValorGainPerfectParry = 35f;
    public const float ValorDecayDelaySeconds = 10f;
    public const float ValorDecayPerSecond = 8f;

    // ค่าสมดุลพิเศษของ Skill 1 & Skill 2 (ซิงก์กับ Animation Events ของคลิปที่ตัดแต่งแล้ว @ 1.45x)
    public const float Skill1Hit1Time = 0.41f;
    public const float Skill1Hit2Time = 0.74f;
    public const float Skill1ForwardStepDistance = 0.60f;
    public const float Skill1NormalStaggerSeconds = 0.60f;
    public const float Skill1EmpoweredLifestealRatio = 0.06f; // ดูดเลือด 6% Max HP เฉพาะเมื่อฟันโดนศัตรู >= 1 ตัว

    // Skill 2 ([X]): Auto Lock-On Dash Strike + Blade Impact + Secondary Shockwave
    public const float Skill2AutoLockRange = 9.0f;
    public const float Skill2AutoLockConeAngle = 70f;
    public const float Skill2LeapStartTime = 0.16f;
    public const float Skill2LeapDuration = 0.55f;
    public const float Skill2MaxLeapDistance = 8.0f;
    public const float Skill2MinLeapDistance = 1.2f;
    public const float Skill2NoTargetDashDistance = 3.0f;
    public const float Skill2StopOffsetFromTargetEdge = 1.0f;
    public const float Skill2MaxVerticalClimbMeters = 1.25f;
    public const float Skill2ImpactTime = 0.83f;
    public const float Skill2ImpactAssistRadius = 1.65f;
    public const float Skill2SecondaryShockwaveRadius = 2.35f;
    public const float Skill2SecondaryShockwaveMultiplier = 0.65f;
    public const float Skill2EmpoweredPulseDelay = 0.22f;
    public const float Skill2EmpoweredPulseMultiplier = 0.45f;
    public const float Skill2SunderDurationSeconds = 5.0f;
    public const float Skill2SunderDamageBonus = 0.15f; // +15% Damage Taken (Refresh ไม่ Stack)
    public const float Skill2EmpoweredBossStaggerSeconds = 0.85f;
    public const float Skill2MobStaggerSeconds = 0.75f;

    public static readonly CharacterSkillSpec CrimsonCyclone = new CharacterSkillSpec
    {
        Slot = SkillSlotIndex.Skill1,
        SkillName = "Crimson Cyclone",
        ThaiSubtitle = "พายุคมดาบสีชาด",
        DefaultKey = Key.Q,
        CooldownSeconds = 7.0f,
        StaminaCost = 52f,
        CastLockDuration = 1.08f,
        BaseRadius = 3.1f,        // วัดจากผิว Collider ศัตรู (เท่าความยาวดาบ + 0.5m)
        EmpoweredRadius = 3.8f,
        BaseDamageMultiplier = 0.90f, // 2 ฮิต x 90% = 180% ATK
        EmpoweredCritMultiplier = 1.55f,
        MaxTargets = 6,
        AccentColor = new Color(0.92f, 0.24f, 0.28f, 1f)
    };

    public static readonly CharacterSkillSpec SovereignBreaker = new CharacterSkillSpec
    {
        Slot = SkillSlotIndex.Skill2,
        SkillName = "Sovereign Breaker",
        ThaiSubtitle = "ทัณฑ์ผ่าปฐพี",
        DefaultKey = Key.X,
        CooldownSeconds = 11.0f,
        StaminaCost = 72f,
        CastLockDuration = 1.12f,
        BaseRadius = 2.35f,       // รัศมีช็อกเวฟรองรอบปลายดาบ
        EmpoweredRadius = 3.10f,
        BaseDamageMultiplier = 2.20f,
        EmpoweredCritMultiplier = 1.65f,
        MaxTargets = 6,
        AccentColor = new Color(0.98f, 0.72f, 0.22f, 1f)
    };

    public static readonly CharacterSkillSpec SolarBastion = new CharacterSkillSpec
    {
        Slot = SkillSlotIndex.Skill3,
        SkillName = "Solar Bastion",
        ThaiSubtitle = "ปราการสุริยัน",
        DefaultKey = Key.Z,
        CooldownSeconds = 13.0f,
        StaminaCost = 46f,
        CastLockDuration = 0.45f,
        BaseRadius = 3.6f,
        EmpoweredRadius = 4.6f,
        BaseDamageMultiplier = 1.15f,
        EmpoweredCritMultiplier = 1.45f,
        MaxTargets = 6,
        AccentColor = new Color(1.00f, 0.80f, 0.24f, 1f)
    };

    public static CharacterSkillSpec GetSpec(SkillSlotIndex slot)
    {
        return slot switch
        {
            SkillSlotIndex.Skill1 => CrimsonCyclone,
            SkillSlotIndex.Skill2 => SovereignBreaker,
            _ => SolarBastion
        };
    }
}

/// <summary>
/// ข้อมูลตัวละครและสกิลทั้งหมดของ Elara ("The Arcane Scholar" — Ranged Arcane Spellcaster)
/// ปรับแต่งตัวเลขสมดุลจากจุดเดียวเพื่อให้ตรงกันทั้งฝั่ง Client, StateAuthority, HUD และคู่มือ
/// </summary>
public static class ElaraSkillCatalog
{
    public const string CharacterName = "Elara";
    public const string CharacterTitle = "The Arcane Scholar";
    public const string ClassArchetype = "Arcane Mage / Ranged Spellcaster";
    public const string ResourceName = "Astral Resonance";
    public const string PassiveName = "Leyline Attunement";

    // ค่าสมดุลเกจ Astral Resonance (0..100) — รางวัลสำหรับผู้เล่นที่กดจังหวะคอมโบ 1(ซ้าย)->2(ขวา)->3(2มือ) ติด!
    public const float MaxResonance = 100f;
    public const float ResonanceSurgeThreshold = 50f;
    public const float ResonanceGainBasicBolt = 14f;
    public const float ResonanceGainStep2Bolt = 16f;
    public const float ResonanceGainHeavyBolt = 22f;
    public const float ResonanceGainFinisherBolt = 35f;
    public const float ResonanceGainPerfectParry = 35f;
    public const float ResonanceDecayDelaySeconds = 11f;
    public const float ResonanceDecayPerSecond = 7f;

    // โจมตีปกติระยะไกล: คอมโบ 1 (มือซ้าย) -> คอมโบ 2 (มือขวา) -> คอมโบ 3 (2 มือ AoE Burst + เข้าเงื่อนไข Combo Overcharge!)
    public const float BasicBoltRange = 17.5f;
    public const float BasicBoltSpeed = 27.0f;
    public const float BasicBoltHitRadius = 0.85f;
    public const float HeavyBoltHitRadius = 1.15f;
    public const float BasicBoltAutoAimCone = 65f;
    public const float BasicBoltReleaseDelay = 0.18f;
    public const float HeavyBoltReleaseDelay = 0.28f;
    public const float BasicBoltDamageMultiplier = 0.90f;
    public const float BasicBoltStep2Multiplier = 1.05f;
    public const float BasicBoltFinisherMultiplier = 1.45f;
    public const float FinisherSplashRadius = 3.4f;
    public const float FinisherSplashDamageMultiplier = 0.72f;
    public const float HeavyBoltDamageMultiplier = 1.50f;
    public const float RunBoltDamageMultiplier = 1.00f;

    // เงื่อนไขคอมโบ -> เสริมพลังทำลายล้างหมู่สูงสุดให้ Skill [X] Arcane Comet!
    public const float ComboOverchargeDurationSeconds = 6.5f;
    public const float ComboOverchargeSkill2RadiusBonus = 1.30f; // รัศมีระเบิดกว้างขึ้น +30%
    public const float ComboOverchargeSkill2DamageBonus = 1.35f; // ดาเมจหมู่แรงขึ้น +35%

    // Skill 1 ([Q]): Astral Nova — ระเบิดวงเวทย์น้ำแข็ง-อาร์เคนรอบตัว 360° พร้อมผลักมอนสเตอร์ถอยหลัง
    public const float Skill1TriggerFallbackDelay = 0.24f;
    public const float Skill1KnockbackDistance = 3.8f;
    public const float Skill1NormalStaggerSeconds = 0.80f;
    public const float Skill1EmpoweredStaggerSeconds = 1.15f;
    public const float Skill1EmpoweredHealRatio = 0.06f;

    // Skill 2 ([X]): Arcane Comet — เรียกฝนอุกกาบาตตกลงมาเป็นสายฝน 4 ก้อน (ปกติ) / 6 ก้อน (Empowered / Combo Cataclysm!)
    public const float Skill2AutoLockRange = 15.5f;
    public const float Skill2AutoLockConeAngle = 72f;
    public const float Skill2NoTargetDistance = 9.0f;
    public const int Skill2NormalMeteorCount = 4;
    public const int Skill2EmpoweredMeteorCount = 6;
    public const float Skill2MeteorStaggerSeconds = 0.14f;
    public const float Skill2EmpoweredMeteorStaggerSeconds = 0.11f;
    public const float Skill2CometFallDuration = 0.36f;
    public const float Skill2EmpoweredAftershockDelay = 0.22f;
    public const float Skill2EmpoweredAftershockMultiplier = 0.48f;
    public const float Skill2SunderDurationSeconds = 5.0f;
    public const float Skill2MobStaggerSeconds = 0.85f;
    public const float Skill2EmpoweredBossStaggerSeconds = 0.90f;

    public static readonly CharacterSkillSpec AstralNova = new CharacterSkillSpec
    {
        Slot = SkillSlotIndex.Skill1,
        SkillName = "Astral Nova",
        ThaiSubtitle = "แอสทรัลโนวา",
        DefaultKey = Key.Q,
        CooldownSeconds = 6.5f,
        StaminaCost = 48f,
        CastLockDuration = 0.70f,
        BaseRadius = 4.6f,
        EmpoweredRadius = 5.6f,
        BaseDamageMultiplier = 1.45f,
        EmpoweredCritMultiplier = 1.55f,
        MaxTargets = 8,
        AccentColor = new Color(0.28f, 0.78f, 1.00f, 1f)
    };

    public static readonly CharacterSkillSpec ArcaneComet = new CharacterSkillSpec
    {
        Slot = SkillSlotIndex.Skill2,
        SkillName = "Arcane Comet",
        ThaiSubtitle = "ดาวตกอาร์เคน",
        DefaultKey = Key.X,
        CooldownSeconds = 10.0f,
        StaminaCost = 68f,
        CastLockDuration = 0.86f,
        BaseRadius = 3.10f,
        EmpoweredRadius = 4.00f,
        BaseDamageMultiplier = 2.15f,
        EmpoweredCritMultiplier = 1.60f,
        MaxTargets = 8,
        AccentColor = new Color(0.68f, 0.44f, 1.00f, 1f)
    };

    public static readonly CharacterSkillSpec AstralBlink = new CharacterSkillSpec
    {
        Slot = SkillSlotIndex.Skill3,
        SkillName = "Astral Blink",
        ThaiSubtitle = "พริบตาแอสทรัล",
        DefaultKey = Key.Z,
        CooldownSeconds = 11.0f,
        StaminaCost = 42f,
        CastLockDuration = 0.36f,
        BaseRadius = 3.6f,
        EmpoweredRadius = 4.6f,
        BaseDamageMultiplier = 1.10f,
        EmpoweredCritMultiplier = 1.45f,
        MaxTargets = 6,
        AccentColor = new Color(0.45f, 0.90f, 1.00f, 1f)
    };

    public static CharacterSkillSpec GetSpec(SkillSlotIndex slot)
    {
        return slot switch
        {
            SkillSlotIndex.Skill1 => AstralNova,
            SkillSlotIndex.Skill2 => ArcaneComet,
            _ => AstralBlink
        };
    }
}

/// <summary>
/// ตัวช่วยดึงข้อมูลสกิลและชื่อทรัพยากรตามตัวละคร (รองรับทั้ง Aurelia และ Elara แบบ Data-Driven)
/// </summary>
public static class CharacterSkillCatalog
{
    public static CharacterSkillSpec GetSpec(CharacterIdentityId id, SkillSlotIndex slot)
    {
        return id == CharacterIdentityId.Elara
            ? ElaraSkillCatalog.GetSpec(slot)
            : AureliaSkillCatalog.GetSpec(slot);
    }

    public static string GetResourceName(CharacterIdentityId id)
    {
        return id == CharacterIdentityId.Elara
            ? ElaraSkillCatalog.ResourceName
            : AureliaSkillCatalog.ResourceName;
    }

    public static string GetResourceShortTag(CharacterIdentityId id)
    {
        return id == CharacterIdentityId.Elara ? "RESONANCE" : "VALOR";
    }
}
