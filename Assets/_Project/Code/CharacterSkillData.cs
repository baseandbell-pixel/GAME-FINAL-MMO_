using System;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// รหัสตัวละคร / คลาสสำหรับระบบสกิลแบบ Data-Driven
/// (รองรับ Aurelia เป็นตัวละครแรก และขยายต่อตัวละครสายเวท/สายอื่นในอนาคตได้ทันที)
/// </summary>
public enum CharacterIdentityId : byte
{
    Aurelia = 0,
    FutureMage = 1
}

/// <summary>
/// ช่องสกิลประจำตัวละคร (2 Active Skills)
/// </summary>
public enum SkillSlotIndex : byte
{
    Skill1 = 0,
    Skill2 = 1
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
    public const float ValorGainNormalHit = 8f;
    public const float ValorGainComboFinisher = 20f;
    public const float ValorGainPerfectParry = 35f;
    public const float ValorDecayDelaySeconds = 10f;
    public const float ValorDecayPerSecond = 8f;

    // ค่าสมดุลพิเศษของ Skill 1 & Skill 2
    public const float Skill1Hit1Time = 0.20f;
    public const float Skill1Hit2Time = 0.48f;
    public const float Skill1NormalStaggerSeconds = 0.60f;
    public const float Skill1EmpoweredLifestealRatio = 0.06f; // ดูดเลือด 6% Max HP เฉพาะเมื่อฟันโดนศัตรู >= 1 ตัว

    public const float Skill2LeapStartTime = 0.06f;
    public const float Skill2LeapDuration = 0.26f;
    public const float Skill2MaxLeapDistance = 4.5f;
    public const float Skill2ImpactTime = 0.34f;
    public const float Skill2EmpoweredPulseDelay = 0.22f;
    public const float Skill2EmpoweredPulseMultiplier = 0.45f;
    public const float Skill2SunderDurationSeconds = 5.0f;
    public const float Skill2SunderDamageBonus = 0.15f; // +15% Damage Taken (Refresh ไม่ Stack)
    public const float Skill2EmpoweredBossStaggerSeconds = 0.85f;
    public const float Skill2MobStaggerSeconds = 0.70f;

    public static readonly CharacterSkillSpec CrimsonCyclone = new CharacterSkillSpec
    {
        Slot = SkillSlotIndex.Skill1,
        SkillName = "Crimson Cyclone",
        ThaiSubtitle = "พายุคมดาบสีชาด",
        DefaultKey = Key.Q,
        CooldownSeconds = 7.0f,
        StaminaCost = 28f,
        CastLockDuration = 0.74f,
        BaseRadius = 3.8f,
        EmpoweredRadius = 4.6f,
        BaseDamageMultiplier = 0.85f, // 2 ฮิต x 85% = 170% ATK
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
        StaminaCost = 35f,
        CastLockDuration = 0.78f,
        BaseRadius = 3.2f,
        EmpoweredRadius = 3.7f,
        BaseDamageMultiplier = 2.15f,
        EmpoweredCritMultiplier = 1.65f,
        MaxTargets = 6,
        AccentColor = new Color(0.98f, 0.72f, 0.22f, 1f)
    };

    public static CharacterSkillSpec GetSpec(SkillSlotIndex slot)
    {
        return slot == SkillSlotIndex.Skill1 ? CrimsonCyclone : SovereignBreaker;
    }
}
