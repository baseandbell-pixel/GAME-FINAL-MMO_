using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// ระบบตีบวกอุปกรณ์ (+0 ถึง +10) ปรับสมดุลหลอด Boost 5 ขีดและเลือกวัตถุดิบ 1-5 ชิ้นสไตล์ FC Online
/// พร้อมคงระบบเพิ่มสเตตัสแบบ Flat Integer และแยก Role Cap ตามสมดุลหลักของเกม
/// </summary>
public static class EnhancementSystem
{
    public const int MaxEnhancementLevel = 10;
    public const int MaxFodderSlots = 5;
    public const float MaxBoostGauge = 5f;

    public struct EnhancementSpec
    {
        public int targetLevel;         // ระดับ + ถัดไปที่จะตีบวก (1..10)
        public int goldCost;            // จำนวน Gold ที่ต้องใช้
        public int requiredFodderCount; // ขั้นต่ำของวัตถุดิบ (1 ชิ้น)
        public int maxFodderCount;      // จำนวนวัตถุดิบสูงสุดที่ใส่ได้ (5 ชิ้น)
        public ItemTier minFodderTier;  // ระดับวัตถุดิบขั้นต่ำ (Normal ขึ้นไป)
        public float successRate;       // โอกาสสำเร็จสูงสุดเมื่อเติม Boost เต็ม 5/5 ขีด (0..1)
        public float statBonusPercent;  // คงค่า 0 (ใช้ Flat Integer)
        public int flatPrimaryGain;     // โบนัสสเตตัสหลักแบบจำนวนเต็มต่อขั้น
    }

    // ค่าใช้จ่าย Gold พื้นฐานแต่ละขั้น (+1 ถึง +10)
    private static readonly int[] GoldCostTable =
    {
        50,    // +0 -> +1
        95,    // +1 -> +2
        160,   // +2 -> +3
        260,   // +3 -> +4
        410,   // +4 -> +5
        620,   // +5 -> +6
        920,   // +6 -> +7
        1350,  // +7 -> +8
        1950,  // +8 -> +9
        2800   // +9 -> +10
    };

    // โอกาสสำเร็จสูงสุดสไตล์ FC Online เมื่อเติมหลอด Boost เต็ม 5/5 ขีด
    private static readonly float[] FullBoostSuccessRateTable =
    {
        1.00f, // +0 -> +1 (100%)
        0.85f, // +1 -> +2 (85%)
        0.70f, // +2 -> +3 (70%)
        0.55f, // +3 -> +4 (55%)
        0.40f, // +4 -> +5 (40%)
        0.28f, // +5 -> +6 (28%)
        0.20f, // +6 -> +7 (20%)
        0.14f, // +7 -> +8 (14%)
        0.09f, // +8 -> +9 (9%)
        0.05f  // +9 -> +10 (5%)
    };

    // ตัวคูณความยากในการเติมหลอด Boost ให้เต็ม 5 ขีดในแต่ละระดับ (+1 ถึง +10)
    private static readonly float[] GaugeDifficultyMultiplierTable =
    {
        1.0f, // +1
        1.4f, // +2
        1.8f, // +3
        2.2f, // +4
        2.6f, // +5
        3.0f, // +6
        3.4f, // +7
        3.8f, // +8
        4.2f, // +9
        4.6f  // +10
    };

    public static int GetDefensiveGearMaxAtkCap(ItemTier tier)
    {
        return tier switch
        {
            ItemTier.Epic => 1,
            ItemTier.Legendary => 2,
            _ => 0
        };
    }

    public static int GetWeaponAtkPerLevel(ItemTier tier)
    {
        return tier >= ItemTier.Epic ? 2 : 1;
    }

    /// <summary>
    /// คะแนนพลังอุปกรณ์ (เทียบเท่าค่า OVR) สำหรับแสดงในตารางและคำนวณหลอด Boost
    /// </summary>
    public static int GetGearPowerRating(ItemData item, int enhancementLevel)
    {
        if (item == null) return 0;
        int baseTierPower = ((int)item.tier + 1) * 10; // Normal=10, Rare=20, Epic=30, Legendary=40
        int enhBonus = Mathf.Max(0, enhancementLevel) * 4;
        return baseTierPower + enhBonus;
    }

    public static EnhancementSpec GetNextSpec(ItemData targetItem, int currentEnhancementLevel)
    {
        int nextLvl = Mathf.Clamp(currentEnhancementLevel + 1, 1, MaxEnhancementLevel);
        int idx = nextLvl - 1;

        int tierMultiplier = targetItem != null ? ((int)targetItem.tier + 1) : 1;
        int goldCost = Mathf.RoundToInt(GoldCostTable[idx] * (0.75f + 0.25f * tierMultiplier));

        int flatGain = 1;
        if (targetItem != null)
        {
            flatGain = targetItem.GetEquipmentSlot() == EquipmentSlotType.Sword
                ? GetWeaponAtkPerLevel(targetItem.tier)
                : 2;
        }

        return new EnhancementSpec
        {
            targetLevel = nextLvl,
            goldCost = goldCost,
            requiredFodderCount = 1,             // ใส่ขั้นต่ำ 1 ชิ้นก็กดตีได้เหมือน FC Online
            maxFodderCount = MaxFodderSlots,     // สูงสุด 5 ชิ้น
            minFodderTier = ItemTier.Normal,
            successRate = FullBoostSuccessRateTable[idx],
            statBonusPercent = 0f,
            flatPrimaryGain = flatGain
        };
    }

    /// <summary>
    /// คำนวณจำนวนขีด Boost (0.15 ถึง 5.0 ขีด) ที่วัตถุดิบ 1 ชิ้นจะเติมให้กับอุปกรณ์เป้าหมาย
    /// </summary>
    public static float CalculateSingleFodderBoost(ItemData targetItem, int targetCurrentLevel, ItemData fodderItem, int fodderEnhancementLevel)
    {
        if (targetItem == null || fodderItem == null) return 0f;

        int nextLvl = Mathf.Clamp(targetCurrentLevel + 1, 1, MaxEnhancementLevel);
        float diffMult = GaugeDifficultyMultiplierTable[nextLvl - 1];

        float targetDemand = (((int)targetItem.tier + 1) * 10f + Mathf.Max(0, targetCurrentLevel) * 3f) * diffMult;
        float fodderPower = ((int)fodderItem.tier + 1) * 10f + Mathf.Max(0, fodderEnhancementLevel) * 3.5f;

        float rawBars = MaxBoostGauge * (fodderPower / Mathf.Max(1f, targetDemand));
        return Mathf.Clamp(rawBars, 0.15f, MaxBoostGauge);
    }

    /// <summary>
    /// คำนวณหลอด Boost รวม (0..5 ขีด) และโอกาสตีบวกสำเร็จจริงจากวัตถุดิบที่เลือก (1-5 ชิ้น)
    /// </summary>
    public static float CalculateBoostAndRate(ItemData targetItem, int currentEnhancementLevel,
        IReadOnlyList<InventorySlot> selectedFodderSlots, out float totalBoostBars)
    {
        totalBoostBars = 0f;
        if (targetItem == null || selectedFodderSlots == null || selectedFodderSlots.Count == 0)
            return 0f;

        var spec = GetNextSpec(targetItem, currentEnhancementLevel);
        int count = Mathf.Min(selectedFodderSlots.Count, MaxFodderSlots);

        for (int i = 0; i < count; i++)
        {
            var slot = selectedFodderSlots[i];
            if (slot == null || slot.IsEmpty || slot.item == null) continue;
            totalBoostBars += CalculateSingleFodderBoost(targetItem, currentEnhancementLevel, slot.item, slot.enhancementLevel);
        }

        totalBoostBars = Mathf.Clamp(totalBoostBars, 0f, MaxBoostGauge);
        if (totalBoostBars <= 0f) return 0f;

        float fillRatio = totalBoostBars / MaxBoostGauge;
        return Mathf.Clamp(spec.successRate * fillRatio, 0.01f, 1.00f);
    }

    /// <summary>
    /// Overload เดิมสำหรับความเข้ากันได้กับโค้ดส่วนอื่น (คำนวณแบบหลอด Boost โดยถือว่าวัตถุดิบเป็น +0)
    /// </summary>
    public static float CalculateDynamicSuccessRate(ItemData targetItem, int currentEnhancementLevel, IReadOnlyList<ItemData> selectedFodderItems)
    {
        if (targetItem == null || selectedFodderItems == null || selectedFodderItems.Count == 0)
            return 0f;

        var spec = GetNextSpec(targetItem, currentEnhancementLevel);
        float totalBars = 0f;
        int count = Mathf.Min(selectedFodderItems.Count, MaxFodderSlots);

        for (int i = 0; i < count; i++)
        {
            var fodder = selectedFodderItems[i];
            if (fodder == null) continue;
            totalBars += CalculateSingleFodderBoost(targetItem, currentEnhancementLevel, fodder, 0);
        }

        totalBars = Mathf.Clamp(totalBars, 0f, MaxBoostGauge);
        if (totalBars <= 0f) return 0f;

        return Mathf.Clamp(spec.successRate * (totalBars / MaxBoostGauge), 0.01f, 1.00f);
    }

    public static float GetStatMultiplier(int enhancementLevel) => 1f;

    public static int ScaleAttackStat(int baseValue, int enhancementLevel, EquipmentSlotType slot, ItemTier tier)
    {
        int clamped = Mathf.Clamp(enhancementLevel, 0, MaxEnhancementLevel);
        if (slot != EquipmentSlotType.Sword)
        {
            int cap = GetDefensiveGearMaxAtkCap(tier);
            return Mathf.Clamp(baseValue, 0, cap);
        }

        if (baseValue <= 0 || clamped <= 0) return Mathf.Max(0, baseValue);
        return baseValue + clamped * GetWeaponAtkPerLevel(tier);
    }

    public static int ScaleHealthStat(int baseValue, int enhancementLevel)
    {
        int clamped = Mathf.Clamp(enhancementLevel, 0, MaxEnhancementLevel);
        if (baseValue <= 0 || clamped <= 0) return Mathf.Max(0, baseValue);
        return baseValue + clamped * 2;
    }

    public static int ScaleStaminaStat(int baseValue, int enhancementLevel)
    {
        int clamped = Mathf.Clamp(enhancementLevel, 0, MaxEnhancementLevel);
        if (baseValue <= 0 || clamped <= 0) return Mathf.Max(0, baseValue);
        return baseValue + (clamped / 2);
    }

    public static int ScaleDefenseStat(int baseValue, int enhancementLevel)
    {
        int clamped = Mathf.Clamp(enhancementLevel, 0, MaxEnhancementLevel);
        if (baseValue <= 0 || clamped <= 0) return Mathf.Max(0, baseValue);
        return baseValue + ((clamped + 1) / 2);
    }

    public static float ScaleMoveSpeedStat(float baseValue, int enhancementLevel)
    {
        int clamped = Mathf.Clamp(enhancementLevel, 0, MaxEnhancementLevel);
        if (baseValue <= 0f || clamped <= 0) return Mathf.Max(0f, baseValue);
        return Mathf.Round((baseValue + clamped * 0.02f) * 100f) * 0.01f;
    }

    public static int ScaleIntStat(int baseValue, int enhancementLevel)
    {
        int clamped = Mathf.Clamp(enhancementLevel, 0, MaxEnhancementLevel);
        if (baseValue <= 0 || clamped <= 0) return Mathf.Max(0, baseValue);
        return baseValue + clamped;
    }

    public static float ScaleFloatStat(float baseValue, int enhancementLevel)
    {
        return ScaleMoveSpeedStat(baseValue, enhancementLevel);
    }

    public static bool IsEligibleFodder(ItemData targetItem, string targetInstanceId, InventorySlot candidate, ItemTier minTier = ItemTier.Normal)
    {
        if (targetItem == null || candidate == null || candidate.IsEmpty || candidate.item == null) return false;
        if (!candidate.item.IsEquippable) return false;
        if (!string.IsNullOrEmpty(targetInstanceId) && candidate.instanceId == targetInstanceId) return false;
        return true;
    }
}