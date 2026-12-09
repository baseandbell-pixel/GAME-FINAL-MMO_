using System.Collections.Generic;
using Fusion;
using UnityEngine;

/// <summary>
/// ระบบคำนวณอัตราดรอปไอเทมตามสัดส่วนดาเมจที่ทำได้ (Damage-Contribution Weighted Personal Loot System)
/// ปรับสมดุล Progression ใหม่ให้ไอเทมหายากมีคุณค่าและกระเป๋าไม่ล้น:
///   1. มอนสเตอร์ทั่วไปมีโอกาสดรอปไอเทม ~26%–34% (เฉลี่ย 30%) แทนการดรอป 100% ทุกตัว (แต่ยังคงได้รับ EXP ทุกครั้ง)
///   2. เมื่อดรอปจากมอนสเตอร์ทั่วไปจะเน้นระดับ Normal (74/20/5/1%) ส่วนหีบสมบัติแคมป์ใช้ 62/25/10/3% และบอสใช้ 35/40/18/7%
///   3. ผู้ที่ทำดาเมจสูงสุด (Top DPS) ได้โบนัสตัวคูณโอกาสออกระดับ Epic และ Legendary สูงขึ้นตามสัดส่วนดาเมจ
/// </summary>
public static class LootDropSystem
{
    // โอกาสพื้นฐานที่มอนสเตอร์ทั่วไปจะดรอปไอเทม 1 ชิ้นเมื่อตาย (22% — สมดุลระหว่างหายากกับความสนุก)
    public const float NormalEnemyDropChance = 0.22f;

    // เกณฑ์ขั้นต่ำการมีส่วนร่วมทำดาเมจในโหมด Co-op (ป้องกันช่องโหว่ 1-Damage Tagging ตอด 1 ทีแล้วรอเปิดกล่องฟรี
    // แต่ยังเป็นธรรมต่อเพื่อนเลเวลน้อยที่ลงมาช่วยสู้จริงในปาร์ตี้)
    public const float NormalMinDamageShare = 0.05f;    // >= 5% ของดาเมจรวม (มอนทั่วไป)
    public const float NormalMinAbsoluteDamage = 10f;   // หรือ >= 10 ดาเมจจริง
    public const float BossMinDamageShare = 0.02f;      // >= 2% ของดาเมจรวม (บอส)
    public const float BossMinAbsoluteDamage = 15f;     // หรือ >= 15 ดาเมจจริง

    /// <summary>
    /// ตรวจสอบว่าผู้เล่นทำดาเมจถึงเกณฑ์มีส่วนร่วมจริงหรือไม่ (เล่นคนเดียวได้สิทธิ์ 100% เสมอ, Co-op >= 2 คนต้องผ่านเกณฑ์ % หรือดาเมจขั้นต่ำ)
    /// </summary>
    public static bool IsEligibleDamageContributor(float dealtDamage, float rawTotalDamage, int rawAttackerCount, bool isBoss)
    {
        if (dealtDamage <= 0f || rawTotalDamage <= 0f) return false;
        if (rawAttackerCount <= 1) return true;

        float share = dealtDamage / rawTotalDamage;
        float minShare = isBoss ? BossMinDamageShare : NormalMinDamageShare;
        float minFlat = isBoss ? BossMinAbsoluteDamage : NormalMinAbsoluteDamage;
        return share >= minShare || dealtDamage >= minFlat;
    }

    /// <summary>
    /// โครงสร้างเก็บค่าโอกาสออกไอเทมแต่ละระดับ (0..1 รวมกันได้ 1.0) สำหรับผู้เล่นแต่ละคน
    /// </summary>
    public struct WeightedTierOdds
    {
        public float normalChance;
        public float rareChance;
        public float epicChance;
        public float legendaryChance;
        public float damageShare;
        public bool isTopDps;
    }

    /// <summary>
    /// คำนวณโอกาสที่มอนสเตอร์ทั่วไปจะดรอปไอเทมให้ผู้เล่นคนนี้ (15% ถึง 22% ตามสัดส่วนดาเมจและ Top DPS)
    /// </summary>
    public static float GetNormalEnemyDropChance(float damageShare, bool isTopDps)
    {
        float clampedShare = Mathf.Clamp01(damageShare);
        float chance = Mathf.Lerp(0.18f, 0.24f, clampedShare);
        if (isTopDps) chance += 0.015f;
        return Mathf.Clamp(chance, 0.18f, 0.26f);
    }

    /// <summary>
    /// สุ่มตรวจสอบว่ามอนสเตอร์ทั่วไปตัวนี้จะดรอปไอเทมให้ผู้เล่นหรือไม่ (EXP จะยังได้รับเสมอแม้ไม่ดรอปไอเทม)
    /// </summary>
    public static bool RollNormalEnemyShouldDrop(float damageShare, bool isTopDps, float? fixedRoll01 = null)
    {
        float chance = GetNormalEnemyDropChance(damageShare, isTopDps);
        float roll = fixedRoll01.HasValue ? Mathf.Clamp01(fixedRoll01.Value) : Random.value;
        return roll < chance;
    }

    /// <summary>
    /// ตรวจสิทธิ์ระดับไอเทมที่อนุญาตให้ดรอป: แคมป์และมอนทั่วไปดรอปได้เฉพาะ Normal / Rare / Epic เท่านั้น (Legendary/Mythic เฉพาะบอส!)
    /// </summary>
    public static bool IsItemTierAllowedForDrop(bool isBoss, ItemTier tier)
    {
        return isBoss || tier < ItemTier.Legendary;
    }

    /// <summary>
    /// คำนวณโอกาสออกไอเทมแต่ละระดับ (Normal, Rare, Epic, Legendary) จากสัดส่วนดาเมจของผู้เล่น
    ///   - มอนทั่วไป: 72% / 21% / 7% / 0% (ไม่ดรอป Legendary)
    ///   - หีบแคมป์ทั่วไป: 60% / 27% / 13% / 0% (ไม่ดรอป Legendary)
    ///   - บอส / หีบบอส: 30% / 38% / 22% / 10% (Heroic Tier 1 = x1.5 Legendary, Mythic+ Tier 2 = x1.8 Legendary)
    /// </summary>
    public static WeightedTierOdds CalculatePlayerTierOdds(bool isBoss, float damageShare, bool isTopDps, bool isChest = false, int bossDifficultyTier = 0)
    {
        float clampedShare = Mathf.Clamp01(damageShare);

        // ตัวคูณโอกาสได้ของระดับสูง (Epic / Legendary) แบบปรับสมดุลใหม่:
        // - Top DPS: ได้โบนัสตัวคูณ 1.25x ถึง 1.50x สำหรับ Legendary และ 1.18x ถึง 1.35x สำหรับ Epic
        // - ผู้ทำดาเมจรอง: ได้ 0.55x ถึง 1.00x ตามสัดส่วนดาเมจ (ยังมีโอกาสได้ของแรร์จริงแต่ไม่เฟ้อ)
        float legendaryMult = isTopDps
            ? Mathf.Lerp(1.25f, 1.50f, clampedShare)
            : Mathf.Lerp(0.55f, 1.00f, clampedShare);

        float epicMult = isTopDps
            ? Mathf.Lerp(1.18f, 1.35f, clampedShare)
            : Mathf.Lerp(0.62f, 1.00f, clampedShare);

        if (isBoss)
        {
            // บอสและหีบบอส: ฐาน 36/36/18/10% + โบนัสระดับความยาก (Heroic x1.45 / Mythic+ x1.85)
            float diffLegMult = bossDifficultyTier >= 2 ? 1.85f : (bossDifficultyTier == 1 ? 1.45f : 1.0f);
            float leg = Mathf.Clamp(ItemRegistry.BossLegendaryChance * legendaryMult * diffLegMult, 0.05f, 0.28f);
            float epic = Mathf.Clamp(ItemRegistry.BossEpicChance * epicMult, 0.10f, 0.26f);
            float rare = Mathf.Clamp(ItemRegistry.BossRareChance * Mathf.Lerp(0.90f, 1.06f, clampedShare), 0.26f, 0.42f);
            float normal = Mathf.Max(0.20f, 1f - (leg + epic + rare));

            float sum = normal + rare + epic + leg;
            return new WeightedTierOdds
            {
                normalChance = normal / sum,
                rareChance = rare / sum,
                epicChance = epic / sum,
                legendaryChance = leg / sum,
                damageShare = clampedShare,
                isTopDps = isTopDps
            };
        }
        else if (isChest)
        {
            // หีบสมบัติแคมป์ทั่วไป: Normal 74%, Rare 20%, Epic 6%, Legendary 0%
            float epic = Mathf.Clamp(ItemRegistry.EpicChance * epicMult, 0.03f, 0.10f);
            float rare = Mathf.Clamp(ItemRegistry.RareChance * Mathf.Lerp(0.88f, 1.08f, clampedShare), 0.15f, 0.25f);
            float normal = Mathf.Max(0.65f, 1f - (epic + rare));

            float sum = normal + rare + epic;
            return new WeightedTierOdds
            {
                normalChance = normal / sum,
                rareChance = rare / sum,
                epicChance = epic / sum,
                legendaryChance = 0f,
                damageShare = clampedShare,
                isTopDps = isTopDps
            };
        }
        else
        {
            // มอนสเตอร์แคมป์ทั่วไป: Normal 82%, Rare 15%, Epic 3%, Legendary 0%
            float epic = Mathf.Clamp(ItemRegistry.EnemyEpicChance * epicMult, 0.015f, 0.05f);
            float rare = Mathf.Clamp(ItemRegistry.EnemyRareChance * Mathf.Lerp(0.88f, 1.10f, clampedShare), 0.11f, 0.19f);
            float normal = Mathf.Max(0.76f, 1f - (epic + rare));

            // ปรับผลรวมให้เท่ากับ 1.0 พอดี
            float sum = normal + rare + epic;
            return new WeightedTierOdds
            {
                normalChance = normal / sum,
                rareChance = rare / sum,
                epicChance = epic / sum,
                legendaryChance = 0f,
                damageShare = clampedShare,
                isTopDps = isTopDps
            };
        }
    }

    /// <summary>
    /// อัตราออกไอเทมระดับแดง (Mythic) ในกล่องบอสระดับสูง (Heroic Tier 1 / Mythic+ Tier 2) = 5% คงที่
    /// </summary>
    public const float HighTierBossChestMythicChance = 0.05f;

    /// <summary>
    /// หีบบอสระดับสูง (Heroic Tier 1 / Mythic+ Tier 2) การันตีไอเทมระดับทอง (Legendary) อย่างน้อย 1 ชิ้นเสมอ
    /// </summary>
    public static bool ShouldGuaranteeGoldInBossChest(bool isBossChest, int bossDifficultyTier)
    {
        return isBossChest && bossDifficultyTier >= 1;
    }

    /// <summary>
    /// สุ่มโอกาสออกไอเทมระดับแดง (Mythic) 5% ในกล่องบอสระดับสูง (Heroic / Mythic+)
    /// </summary>
    public static bool TryRollHighTierBossChestMythic(bool isBossChest, int bossDifficultyTier, float? fixedRoll01 = null)
    {
        if (!isBossChest || bossDifficultyTier < 1) return false;
        float roll = fixedRoll01.HasValue ? Mathf.Clamp01(fixedRoll01.Value) : Random.value;
        return roll < HighTierBossChestMythicChance;
    }

    /// <summary>
    /// ตรวจเงื่อนไขโปรโมตดรอปตรงจากบอสระดับ Legendary เป็น Mythic (เฉพาะบอสโหมด MYTHIC+ Tier 2 และผู้เล่น Lv.30+ โอกาส 5%)
    /// </summary>
    public static bool ShouldPromoteBossDropToMythic(bool isBoss, int bossDifficultyTier, int playerLevel, float roll01)
    {
        return isBoss && bossDifficultyTier >= 2 && playerLevel >= 30 && roll01 < HighTierBossChestMythicChance;
    }

    /// <summary>
    /// โอกาสดรอปแร่แสง/แร่มืดระดับลึกลับ (5%) จากบอสระดับยากขึ้นไป (Heroic Tier 1 / Mythic+ Tier 2)
    /// </summary>
    public const float MysticOreBossDropChance = 0.05f;

    public static bool TryRollMysticOreFromBoss(bool isBoss, int bossDifficultyTier, out string oreItemId)
    {
        oreItemId = null;
        if (!isBoss || bossDifficultyTier < 1) return false;
        if (Random.value >= MysticOreBossDropChance) return false;
        oreItemId = Random.value < 0.5f ? "ore_radiant_light" : "ore_abyssal_dark";
        return true;
    }

    /// <summary>
    /// สุ่มไอเทม 1 ชิ้นโดยถ่วงน้ำหนักตามสัดส่วนดาเมจของผู้เล่น (Damage-Contribution Weighted Roll)
    /// </summary>
    public static ItemData RollDamageWeightedLoot(
        bool isBoss,
        float damageShare,
        bool isTopDps,
        out ItemTier rolledTier,
        out WeightedTierOdds appliedOdds,
        float? fixedRoll01 = null,
        bool isChest = false,
        int bossDifficultyTier = 0,
        int looterLevel = -1,
        bool allowMythicPromotion = true)
    {
        appliedOdds = CalculatePlayerTierOdds(isBoss, damageShare, isTopDps, isChest, bossDifficultyTier);
        float roll = fixedRoll01.HasValue ? Mathf.Clamp01(fixedRoll01.Value) : Random.value;

        // เรียงตรวจสอบจาก Normal -> Rare -> Epic -> Legendary เพื่อให้ค่า roll ที่สูงออกระดับสูงตามมาตรฐาน
        float normalAndRare = appliedOdds.normalChance + appliedOdds.rareChance;
        float normalRareEpic = normalAndRare + appliedOdds.epicChance;

        if (roll < appliedOdds.normalChance)
            rolledTier = ItemTier.Normal;
        else if (roll < normalAndRare)
            rolledTier = ItemTier.Rare;
        else if (!isBoss || roll < normalRareEpic)
            rolledTier = ItemTier.Epic;
        else
            rolledTier = ItemTier.Legendary;

        // ล็อกขั้นสุดท้าย: แคมป์และมอนทั่วไปห้ามออก Legendary / Mythic เด็ดขาดแม้ค่า roll = 1.0f
        if (!IsItemTierAllowedForDrop(isBoss, rolledTier))
            rolledTier = ItemTier.Epic;

        // โปรโมตดรอปตรงจากบอสระดับ Legendary เป็น Mythic (สำหรับกล่องระดับสูงใช้ TryRollHighTierBossChestMythic 5% แยกชัดเจนไม่ทับซ้อน)
        if (allowMythicPromotion && isBoss && !fixedRoll01.HasValue && rolledTier == ItemTier.Legendary)
        {
            int effectiveLevel = looterLevel;
            if (effectiveLevel < 0)
            {
                var local = PlayerCombat.Local;
                effectiveLevel = (local != null && local.IsSpawned) ? local.NetworkLevel : 0;
            }
            if (ShouldPromoteBossDropToMythic(isBoss, bossDifficultyTier, effectiveLevel, Random.value))
                rolledTier = ItemTier.Mythic;
        }

        return ItemRegistry.GetRandomItemOfTier(rolledTier);
    }

    /// <summary>
    /// คำนวณผู้เล่นที่ทำดาเมจสูงสุด (Top DPS) และดาเมจรวมทั้งหมดจากตารางบันทึกดาเมจ (ใช้เกณฑ์มอนสเตอร์ทั่วไป)
    /// </summary>
    public static void AnalyzeDamageContribution(
        IReadOnlyDictionary<PlayerRef, float> damageMap,
        PlayerRef fallbackKiller,
        out float totalDamage,
        out PlayerRef topDpsPlayer,
        out List<PlayerRef> participants)
    {
        AnalyzeDamageContribution(damageMap, fallbackKiller, isBoss: false, out totalDamage, out topDpsPlayer, out participants);
    }

    /// <summary>
    /// คำนวณผู้เล่นที่มีสิทธิ์รับรางวัลจริง (กรองพวกตอด 1 ดาเมจทิ้งด้วยเกณฑ์ขั้นต่ำของมอนทั่วไป/บอส)
    /// </summary>
    public static void AnalyzeDamageContribution(
        IReadOnlyDictionary<PlayerRef, float> damageMap,
        PlayerRef fallbackKiller,
        bool isBoss,
        out float totalDamage,
        out PlayerRef topDpsPlayer,
        out List<PlayerRef> participants)
    {
        totalDamage = 0f;
        topDpsPlayer = PlayerRef.None;
        float highest = -1f;
        participants = new List<PlayerRef>();

        float rawTotal = 0f;
        int rawCount = 0;
        if (damageMap != null)
        {
            foreach (var kv in damageMap)
            {
                if (kv.Key == PlayerRef.None || kv.Value <= 0f) continue;
                rawTotal += kv.Value;
                rawCount++;
            }

            foreach (var kv in damageMap)
            {
                if (kv.Key == PlayerRef.None || kv.Value <= 0f) continue;
                if (!IsEligibleDamageContributor(kv.Value, rawTotal, rawCount, isBoss)) continue;

                totalDamage += kv.Value;
                participants.Add(kv.Key);
                if (kv.Value > highest)
                {
                    highest = kv.Value;
                    topDpsPlayer = kv.Key;
                }
            }
        }

        // กรณีผู้เล่นทุกคนทำดาเมจต่ำกว่าเกณฑ์ทั้งหมด (เช่น ตีกันหลายคนใส่มอนเลือดน้อยมาก) ให้คืนผู้ทำดาเมจสูงสุดไม่ให้รางวัลหาย
        if (participants.Count == 0 && damageMap != null && rawTotal > 0f)
        {
            PlayerRef best = PlayerRef.None;
            float bestDmg = -1f;
            foreach (var kv in damageMap)
            {
                if (kv.Key != PlayerRef.None && kv.Value > bestDmg)
                {
                    bestDmg = kv.Value;
                    best = kv.Key;
                }
            }
            if (best != PlayerRef.None)
            {
                participants.Add(best);
                totalDamage = bestDmg;
                topDpsPlayer = best;
            }
        }

        // กรณีไม่มีข้อมูลในตาราง (เช่น สั่งฆ่าผ่านการทดสอบ) ให้ผู้สังหารได้รับสิทธิ์ 100%
        if (participants.Count == 0 && fallbackKiller != PlayerRef.None)
        {
            participants.Add(fallbackKiller);
            totalDamage = 100f;
            topDpsPlayer = fallbackKiller;
        }
    }
}
