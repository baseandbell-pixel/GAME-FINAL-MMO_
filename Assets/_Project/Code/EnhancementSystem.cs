using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// ระบบตีบวกอุปกรณ์ (+0 ถึง +10) ของ NPC ช่างตีเหล็ก (FC Online 5-Bar Boost × Action MMO Safety Hybrid):
///   - หลอด Boost 5 ขีดสไตล์ FC Online: ใส่วัตถุดิบได้อิสระ 1–5 ชิ้น ยิ่งใส่เยอะ/ระดับสูง/มี +N เดิม หลอดยิ่งเติมเต็ม 5.0 ขีด
///   - อัตราสำเร็จคำนวณตามสัดส่วนหลอด Boost: FinalRate = Clamp(MaxRate(+N) × (FillBars / 5.0) + PityBonus, 5%, 100%)
///   - ปลอดภัยสไตล์ Action MMO (Option A): ตีพลาดไม่แตกและไม่ลดขั้น เสียเฉพาะ Gold + วัตถุดิบ
///   - ระบบ Pity (Failstack) สเกลตามสัดส่วนขีด Boost (+1% ถึง +6%/ครั้ง สูงสุด +60%) ป้องกันการปั๊ม Pity ฟรีด้วยของขาว 1 ชิ้น
///   - คงระบบ Flat Integer + Role Separation เดิม 100% เพื่อไม่ให้พลังเกินเส้นโค้ง Lv.1–30
/// </summary>
public static class EnhancementSystem
{
    // ระดับการตีบวกสูงสุด (+15 โดย +11..+15 คือขั้นปลุกพลัง Awakening Endgame)
    public const int MaxEnhancementLevel = 15;
    public const int AwakeningStartLevel = 10;
    public static bool IsAwakeningLevel(int level) => level > AwakeningStartLevel;

    // จำนวนช่องวัตถุดิบสไตล์ FC Online (ใส่ได้อิสระ 1 ถึง 5 ชิ้น) และขนาดหลอด Boost เต็ม 5.0 ขีด
    public const int MinFodderSlots = 1;
    public const int MaxFodderSlots = 5;
    public const float MaxBoostBars = 5.0f;

    // ตัวเลือกกติกาเมื่อตีพลาด: false = Option A (MMO Friendly ไม่ลดขั้น), true = Option B (+6..+10 ลด -1)
    public const bool EnableHighLevelDowngrade = false;

    /// <summary>
    /// ข้อมูลเงื่อนไขการตีบวกในขั้นถัดไป (ใช้ค่าเพิ่มแบบ Flat Integer ไม่มีตัวคูณ %)
    /// </summary>
    public struct EnhancementSpec
    {
        public int targetLevel;         // ระดับ + ถัดไปที่จะตีบวก (1..10)
        public int goldCost;            // จำนวน Gold ที่ต้องใช้
        public int requiredFodderCount; // จำนวนวัตถุดิบขั้นต่ำ (1 ชิ้น; ใส่เพิ่มได้สูงสุด 5 ชิ้นเพื่อเติมหลอด 5 ขีด)
        public ItemTier minFodderTier;  // ระดับวัตถุดิบขั้นต่ำ (ปลดล็อกเป็น Normal เสมอ)
        public float successRate;       // อัตราสำเร็จสูงสุดเมื่อเติมครบ 5.0 / 5.0 ขีด (0..1)
        public float statBonusPercent;  // ฟิลด์เดิมสำหรับความเข้ากันได้ (คงค่า 0 เพื่อเลิกใช้ระบบ %)
        public int flatPrimaryGain;     // โบนัสสเตตัสหลักแบบจำนวนเต็มที่เพิ่มขึ้นต่อ 1 ขั้น (+1 ถึง +2)
    }

    // แต้ม Pity สะสมในหน่วยเปอร์เซ็นต์ (1 แต้ม = +1%, สูงสุด +60%) และโบนัสสูงสุดต่อการตีพลาดเมื่อเติมครบ 5 ขีด = +6%
    public const int MaxFailstackPercentPoints = 60;
    public const int MaxPityGainPerFullFail = 6;
    public const float FailstackBonusPerFail = 0.06f;
    public const float MaxFailstackBonus = 0.60f;

    // ตารางค่าใช้จ่าย Gold พื้นฐาน (+1 ถึง +10 และขั้นปลุกพลัง Awakening +11 ถึง +15 เป็น Gold Sink Endgame)
    private static readonly int[] GoldCostTable =
    {
        60,    // +0 -> +1
        110,   // +1 -> +2
        175,   // +2 -> +3
        270,   // +3 -> +4
        410,   // +4 -> +5
        590,   // +5 -> +6
        850,   // +6 -> +7
        1180,  // +7 -> +8
        1580,  // +8 -> +9
        2100,  // +9 -> +10
        3100,  // +10 -> +11 (Awakening I)
        4500,  // +11 -> +12 (Awakening II)
        6400,  // +12 -> +13 (Awakening III)
        9000,  // +13 -> +14 (Awakening IV)
        12500  // +14 -> +15 (Awakening V)
    };

    // ตารางโอกาสตีบวกสำเร็จพื้นฐาน (+1..+10 และ Awakening +11..+15 พร้อมระบบ Pity Failstack)
    private static readonly float[] SuccessRateTable =
    {
        1.00f, // +0 -> +1 (100%)
        0.95f, // +1 -> +2 (95%)
        0.88f, // +2 -> +3 (88%)
        0.78f, // +3 -> +4 (78%)
        0.68f, // +4 -> +5 (68%)
        0.58f, // +5 -> +6 (58%)
        0.48f, // +6 -> +7 (48%)
        0.38f, // +7 -> +8 (38%)
        0.28f, // +8 -> +9 (28%)
        0.22f, // +9 -> +10 (22%)
        0.18f, // +10 -> +11 (18% Awakening)
        0.15f, // +11 -> +12 (15% Awakening)
        0.12f, // +12 -> +13 (12% Awakening)
        0.10f, // +13 -> +14 (10% Awakening)
        0.08f  // +14 -> +15 (8% Awakening)
    };

    /// <summary>
    /// คืนค่าเพดาน ATK สูงสุดที่อนุญาตสำหรับอุปกรณ์ป้องกันตามระดับความหายาก (Role Separation Cap):
    /// Normal/Rare = 0, Epic = 1, Legendary = 2, Mythic = 3
    /// </summary>
    public static int GetDefensiveGearMaxAtkCap(ItemTier tier)
    {
        return tier switch
        {
            ItemTier.Epic => 1,
            ItemTier.Legendary => 2,
            ItemTier.Mythic => 3,
            ItemTier.Mystic => 16,
            _ => 0
        };
    }

    /// <summary>
    /// คืนค่าจำนวน ATK ที่เพิ่มต่อ 1 ขั้นตีบวกสำหรับอาวุธ (Normal/Rare = +1/ขั้น, Epic/Legendary = +2/ขั้น, Mythic = +3/ขั้น)
    /// </summary>
    public static int GetWeaponAtkPerLevel(ItemTier tier)
    {
        if (tier >= ItemTier.Mythic) return 3;
        return tier >= ItemTier.Epic ? 2 : 1;
    }

    /// <summary>
    /// ดึงข้อมูลเงื่อนไขการตีบวกขั้นถัดไป (ปลดล็อกให้ใช้วัตถุดิบได้ตั้งแต่ระดับ Normal ทุกขั้น)
    /// </summary>
    public static EnhancementSpec GetNextSpec(ItemData targetItem, int currentEnhancementLevel)
    {
        int nextLvl = Mathf.Clamp(currentEnhancementLevel + 1, 1, MaxEnhancementLevel);
        int idx = nextLvl - 1;

        int tierMultiplier = targetItem != null ? ((int)targetItem.tier + 1) : 1;
        // ตัวคูณราคาตาม Tier แบบสมดุล: Normal 1.00x, Rare 1.15x, Epic 1.30x, Legendary 1.45x
        int goldCost = Mathf.RoundToInt(GoldCostTable[idx] * (0.85f + 0.15f * tierMultiplier));

        // ขั้นต่ำ 1 ชิ้นเพื่อเริ่มตีบวก (ผู้เล่นใส่เพิ่มได้อิสระสูงสุด 5 ชิ้นเพื่อเติมหลอด Boost 5 ขีดแบบ FC Online)
        int fodderCount = MinFodderSlots;

        // คำนวณโบนัสจำนวนเต็มหลักที่เพิ่มขึ้นในขั้นนี้ (+1 ถึง +2)
        int flatGain = 1;
        if (targetItem != null)
        {
            flatGain = targetItem.GetEquipmentSlot() == EquipmentSlotType.Sword
                ? GetWeaponAtkPerLevel(targetItem.tier)
                : 2; // อุปกรณ์ป้องกันเพิ่ม MaxHP +2 ต่อขั้น และ DEF/STA +1 ทุก 2 ขั้น
        }

        return new EnhancementSpec
        {
            targetLevel = nextLvl,
            goldCost = goldCost,
            requiredFodderCount = fodderCount,
            minFodderTier = ItemTier.Normal, // อนุญาตให้ใช้อุปกรณ์ทุกระดับ (Normal ขึ้นไป) เป็นวัตถุดิบได้เสมอ
            successRate = SuccessRateTable[idx],
            statBonusPercent = 0f,           // ยกเลิกโบนัสแบบเปอร์เซ็นต์ทั้งหมด
            flatPrimaryGain = flatGain
        };
    }

    /// <summary>
    /// คืนค่าโบนัสโอกาสตีบวกจากแต้ม Pity สะสม (หน่วย 1 แต้ม = +1% สูงสุด +60%)
    /// </summary>
    public static float GetFailstackBonus(int failStackPoints)
    {
        if (failStackPoints <= 0) return 0f;
        return Mathf.Clamp(failStackPoints * 0.01f, 0f, MaxFailstackBonus);
    }

    /// <summary>
    /// คำนวณแต้ม Pity ที่จะได้รับเพิ่มเมื่อตีบวกพลาด โดยแปรผันตามสัดส่วนหลอด Boost 5 ขีด:
    /// เติมเต็ม 5/5 ขีด = +6%, เติมครึ่งหลอด = +3%, ใส่น้อยมาก = ขั้นต่ำ +1% (ป้องกันการปั๊ม Pity ฟรีด้วยของขาว 1 ชิ้น)
    /// </summary>
    public static int CalculatePityPointsGainOnFail(float boostBars)
    {
        float ratio = Mathf.Clamp01(boostBars / MaxBoostBars);
        return Mathf.Clamp(Mathf.RoundToInt(MaxPityGainPerFullFail * ratio), 1, MaxPityGainPerFullFail);
    }

    /// <summary>
    /// คำนวณจำนวนขีด Boost (หน่วย Bars) ที่วัตถุดิบ 1 ชิ้นช่วยเติมให้หลอด 5 ขีดสไตล์ FC Online:
    ///   - อิงจากส่วนต่าง Tier ระหว่างวัตถุดิบกับเป้าหมาย (Gap = FodderTier - TargetTier)
    ///   - วัตถุดิบที่เคยตีบวกมาแล้ว (+N) จะได้โบนัสเพิ่ม +0.25 ขีดต่อระดับ +1 เพื่อไม่ให้ของเก่าที่อัปไว้สูญเปล่า
    /// </summary>
    public static float GetFodderBarContribution(ItemData targetItem, ItemData fodderItem, int fodderEnhancementLevel = 0)
    {
        if (targetItem == null || fodderItem == null) return 0f;

        // หินเสริมตีบวกที่หลอมจากวัตถุดิบมอนสเตอร์/บอส (Forge Catalyst / Sovereign Forge Catalyst)
        if (fodderItem.itemId == "sovereign_forge_catalyst") return 4.00f;
        if (fodderItem.itemId == "forge_catalyst") return 2.50f;

        if (!fodderItem.IsEquippable) return 0f;

        int tierGap = (int)fodderItem.tier - (int)targetItem.tier;
        float baseBars;
        if (tierGap >= 2) baseBars = 3.00f;
        else if (tierGap == 1) baseBars = 2.00f;
        else if (tierGap == 0) baseBars = 1.25f;
        else if (tierGap == -1) baseBars = 0.80f;
        else if (tierGap == -2) baseBars = 0.45f;
        else baseBars = 0.25f;

        int clampedEnh = Mathf.Clamp(fodderEnhancementLevel, 0, MaxEnhancementLevel);
        float enhBonus = clampedEnh * 0.25f;
        return baseBars + enhBonus;
    }

    /// <summary>โบนัสอัตราตีบวกสำเร็จแบบตรง (+10% ต่อ Forge Catalyst, +15% ต่อ Sovereign Catalyst สูงสุด +30%)</summary>
    public static float GetCatalystFlatRateBonus(IReadOnlyList<InventorySlot> selectedFodderSlots)
    {
        if (selectedFodderSlots == null || selectedFodderSlots.Count == 0) return 0f;
        float bonus = 0f;
        int limit = Mathf.Min(selectedFodderSlots.Count, MaxFodderSlots);
        for (int i = 0; i < limit; i++)
        {
            var s = selectedFodderSlots[i];
            if (s == null || s.IsEmpty || s.item == null) continue;
            if (s.item.itemId == "sovereign_forge_catalyst") bonus += 0.15f;
            else if (s.item.itemId == "forge_catalyst") bonus += 0.10f;
        }
        return Mathf.Clamp(bonus, 0f, 0.30f);
    }

    public static float GetFodderBarContribution(ItemData targetItem, InventorySlot fodderSlot)
    {
        if (fodderSlot == null || fodderSlot.IsEmpty || fodderSlot.item == null) return 0f;
        return GetFodderBarContribution(targetItem, fodderSlot.item, fodderSlot.enhancementLevel);
    }

    /// <summary>
    /// รวมจำนวนขีด Boost จากวัตถุดิบที่เลือก (1–5 ชิ้น) โดยจำกัดสูงสุดที่ 5.0 ขีดเต็ม
    /// </summary>
    public static float CalculateBoostBars(ItemData targetItem, IReadOnlyList<InventorySlot> selectedFodderSlots)
    {
        if (targetItem == null || selectedFodderSlots == null || selectedFodderSlots.Count == 0)
            return 0f;

        float total = 0f;
        int limit = Mathf.Min(selectedFodderSlots.Count, MaxFodderSlots);
        for (int i = 0; i < limit; i++)
        {
            total += GetFodderBarContribution(targetItem, selectedFodderSlots[i]);
        }
        return Mathf.Clamp(total, 0f, MaxBoostBars);
    }

    /// <summary>
    /// คำนวณอัตราความสำเร็จ (%) แบบ FC Online 5-Bar Boost + Pity:
    /// FinalRate = Clamp(MaxRate(+N) × (FillBars / 5.0) + PityBonus, 5%, 100%)
    /// </summary>
    public static float CalculateFiveBarSuccessRate(
        ItemData targetItem,
        int currentEnhancementLevel,
        IReadOnlyList<InventorySlot> selectedFodderSlots,
        int failStackPoints,
        out float boostBars,
        out float baseScaledRate,
        out float pityBonus)
    {
        var spec = GetNextSpec(targetItem, currentEnhancementLevel);
        pityBonus = GetFailstackBonus(failStackPoints);
        boostBars = CalculateBoostBars(targetItem, selectedFodderSlots);

        if (boostBars <= 0.001f)
        {
            baseScaledRate = 0f;
            return 0f;
        }

        float fillRatio = Mathf.Clamp01(boostBars / MaxBoostBars);
        baseScaledRate = spec.successRate * fillRatio;
        float catalystBonus = GetCatalystFlatRateBonus(selectedFodderSlots);
        return Mathf.Clamp(baseScaledRate + pityBonus + catalystBonus, 0.05f, 1.00f);
    }

    /// <summary>
    /// เมธอดเข้ากันได้สำหรับโค้ดเดิมที่ส่งรายการ ItemData แทน InventorySlot (คำนวณผ่านระบบ 5-Bar Boost เช่นเดียวกัน)
    /// </summary>
    public static float CalculateDynamicSuccessRate(
        ItemData targetItem,
        int currentEnhancementLevel,
        IReadOnlyList<ItemData> selectedFodderItems,
        int failStackPoints = 0)
    {
        var spec = GetNextSpec(targetItem, currentEnhancementLevel);
        float pityBonus = GetFailstackBonus(failStackPoints);
        if (targetItem == null || selectedFodderItems == null || selectedFodderItems.Count == 0)
            return 0f;

        float bars = 0f;
        int limit = Mathf.Min(selectedFodderItems.Count, MaxFodderSlots);
        for (int i = 0; i < limit; i++)
        {
            bars += GetFodderBarContribution(targetItem, selectedFodderItems[i], 0);
        }
        bars = Mathf.Clamp(bars, 0f, MaxBoostBars);
        float scaled = spec.successRate * (bars / MaxBoostBars);
        return Mathf.Clamp(scaled + pityBonus, 0.05f, 1.00f);
    }

    /// <summary>
    /// คืนค่าตัวคูณ 1.0 คงที่ (ยกเลิกระบบคูณเปอร์เซ็นต์แล้ว เปลี่ยนไปใช้โบนัสจำนวนเต็ม Flat Scaling แทน)
    /// </summary>
    public static float GetStatMultiplier(int enhancementLevel)
    {
        return 1f;
    }

    /// <summary>
    /// คำนวณ ATK หลังตีบวกแบบจำนวนเต็มคงที่ (Flat Integer):
    ///   - อาวุธ (Sword): +1 ATK/ขั้น (Normal/Rare) หรือ +2 ATK/ขั้น (Epic/Legendary)
    ///   - อุปกรณ์ป้องกัน (Shield/Armor/Pants): ไม่เพิ่ม ATK และบังคับเพดานสูงสุดตาม Role Cap (Normal/Rare=0, Epic<=1, Legendary<=2)
    /// </summary>
    public static int ScaleAttackStat(int baseValue, int enhancementLevel, EquipmentSlotType slot, ItemTier tier)
    {
        int clamped = Mathf.Clamp(enhancementLevel, 0, MaxEnhancementLevel);
        if (slot != EquipmentSlotType.Sword)
        {
            // อุปกรณ์ป้องกันห้ามเพิ่ม ATK จากการตีบวก และถูกจำกัดเพดานตาม Tier เสมอ
            int cap = GetDefensiveGearMaxAtkCap(tier);
            return Mathf.Clamp(baseValue, 0, cap);
        }

        if (baseValue <= 0 || clamped <= 0) return Mathf.Max(0, baseValue);
        int awakeningExtra = clamped > AwakeningStartLevel ? (clamped - AwakeningStartLevel) : 0;
        return baseValue + clamped * GetWeaponAtkPerLevel(tier) + awakeningExtra;
    }

    /// <summary>
    /// คำนวณ MaxHP หลังตีบวกแบบจำนวนเต็มคงที่: เพิ่ม +2 MaxHP ต่อขั้น (+1..+10) และ +5 MaxHP ต่อขั้นช่วง Awakening (+11..+15)
    /// </summary>
    public static int ScaleHealthStat(int baseValue, int enhancementLevel)
    {
        int clamped = Mathf.Clamp(enhancementLevel, 0, MaxEnhancementLevel);
        if (baseValue <= 0 || clamped <= 0) return Mathf.Max(0, baseValue);
        int baseLevels = Mathf.Min(clamped, AwakeningStartLevel);
        int awakeLevels = Mathf.Max(0, clamped - AwakeningStartLevel);
        return baseValue + baseLevels * 2 + awakeLevels * 5;
    }

    /// <summary>
    /// คำนวณ MaxStamina หลังตีบวกแบบจำนวนเต็มคงที่: เพิ่ม +1 MaxSTA ทุก 2 ขั้นตีบวก (+1 ที่ +2, +4, +6, +8, +10)
    /// </summary>
    public static int ScaleStaminaStat(int baseValue, int enhancementLevel)
    {
        int clamped = Mathf.Clamp(enhancementLevel, 0, MaxEnhancementLevel);
        if (baseValue <= 0 || clamped <= 0) return Mathf.Max(0, baseValue);
        return baseValue + (clamped / 2);
    }

    /// <summary>
    /// คำนวณ Defense หลังตีบวกแบบจำนวนเต็มคงที่: เพิ่ม +1 DEF ทุก 2 ขั้นตีบวก (เริ่มได้ +1 ตั้งแต่ +1 -> +5 ที่ +9/+10)
    /// </summary>
    public static int ScaleDefenseStat(int baseValue, int enhancementLevel)
    {
        int clamped = Mathf.Clamp(enhancementLevel, 0, MaxEnhancementLevel);
        if (baseValue <= 0 || clamped <= 0) return Mathf.Max(0, baseValue);
        return baseValue + ((clamped + 1) / 2);
    }

    /// <summary>
    /// คำนวณ MoveSpeed หลังตีบวกแบบคงที่ (+0.02 m/s ต่อ 1 ขั้นตีบวก เฉพาะอุปกรณ์ที่เพิ่มความเร็วอยู่แล้ว)
    /// </summary>
    public static float ScaleMoveSpeedStat(float baseValue, int enhancementLevel)
    {
        int clamped = Mathf.Clamp(enhancementLevel, 0, MaxEnhancementLevel);
        if (baseValue <= 0f || clamped <= 0) return Mathf.Max(0f, baseValue);
        return Mathf.Round((baseValue + clamped * 0.02f) * 100f) * 0.01f;
    }

    /// <summary>
    /// เมธอดจำนวนเต็มมาตรฐานสำหรับโค้ดทั่วไป (เพิ่ม +1 คงที่ต่อขั้นตีบวก ไม่มีตัวคูณ %)
    /// </summary>
    public static int ScaleIntStat(int baseValue, int enhancementLevel)
    {
        int clamped = Mathf.Clamp(enhancementLevel, 0, MaxEnhancementLevel);
        if (baseValue <= 0 || clamped <= 0) return Mathf.Max(0, baseValue);
        return baseValue + clamped;
    }

    /// <summary>
    /// เมธอดทศนิยมมาตรฐาน (เรียกใช้ระบบเพิ่มคงที่ +0.02 ต่อขั้น แทนการคูณ %)
    /// </summary>
    public static float ScaleFloatStat(float baseValue, int enhancementLevel)
    {
        return ScaleMoveSpeedStat(baseValue, enhancementLevel);
    }

    /// <summary>
    /// ตรวจสอบว่าช่องกระเป๋านี้สามารถใช้เป็นวัตถุดิบตีบวกได้หรือไม่ (อนุญาตอุปกรณ์สวมใส่ทุกระดับ Normal, Rare, Epic, Legendary)
    /// </summary>
    public static bool IsEligibleFodder(ItemData targetItem, string targetInstanceId, InventorySlot candidate, ItemTier minTier = ItemTier.Normal)
    {
        if (targetItem == null || candidate == null || candidate.IsEmpty || candidate.item == null) return false;
        if (candidate.isLocked) return false;
        bool isCatalyst = CraftingCatalog.IsForgeCatalyst(candidate.item);
        if (!candidate.item.IsEquippable && !isCatalyst) return false;
        if (!isCatalyst && candidate.item.tier >= ItemTier.Mythic) return false;
        // ห้ามใช้ไอเทมชิ้นเดียวกับตัวเป้าหมายมาเป็นวัตถุดิบให้ตัวเอง
        if (!string.IsNullOrEmpty(targetInstanceId) && candidate.instanceId == targetInstanceId) return false;
        return true;
    }

    /// <summary>
    /// คำนวณผลลัพธ์การย่อยอุปกรณ์ (Salvage / Dismantle): เปลี่ยนของที่ล็อกคลาสหรือของเหลือใช้เป็น Gold + Forge Catalyst
    /// (คุมมูลค่ารวมให้ต่ำกว่าราคาซื้อในร้าน เพื่อป้องกันช่องโหว่ปั๊มเงิน Arbitrage)
    /// </summary>
    public static void ComputeSalvageYield(ItemData item, int enhancementLevel, out int goldYield, out string catalystId, out int catalystQty)
    {
        goldYield = 0;
        catalystId = string.Empty;
        catalystQty = 0;
        if (item == null || !item.IsEquippable) return;

        int enh = Mathf.Clamp(enhancementLevel, 0, MaxEnhancementLevel);
        int baseGold = item.tier switch
        {
            ItemTier.Mythic => 220,
            ItemTier.Legendary => 140,
            ItemTier.Epic => 85,
            ItemTier.Rare => 45,
            _ => 22
        };
        goldYield = baseGold + enh * 18;

        if (item.tier >= ItemTier.Epic)
        {
            catalystId = "sovereign_forge_catalyst";
            catalystQty = item.tier >= ItemTier.Mythic ? 3 : (item.tier == ItemTier.Legendary ? 2 : 1);
        }
        else if (item.tier == ItemTier.Rare || enh >= 2)
        {
            catalystId = "forge_catalyst";
            catalystQty = 1;
        }
    }
}
