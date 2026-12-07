using System;
using System.Collections.Generic;
using UnityEngine;

public enum RodVfxShapeKind
{
    SoftOrb = 0,
    FourPointStar = 1,
    BlossomPetal = 2,
    EmberDiamond = 3,
    HexagonRune = 4,
    SparkStreak = 5
}

public enum RodVfxMotionKind
{
    GentleFloat = 0,
    HelixOrbit = 1,
    StormCrackling = 2,
    ImperialDragon = 3,
    CelestialHalo = 4
}

[Serializable]
public sealed class FishingRodVfxSpec
{
    public string vfxId;
    public int recommendedTier;          // 0=Common(T1), 1=Rare(T2), 2=Epic(T3), 3=Mythic(T4)
    public string nameEn;
    public string nameTh;
    public string descEn;
    public string descTh;
    public Color primaryColor;
    public Color secondaryColor;
    public Color tipGlowColor;
    public RodVfxShapeKind shapeKind;
    public RodVfxMotionKind motionKind;
    public int trailCount;               // 0..4 Ribbon Trails
    public int crystalCount;             // 0..4 3D Orbiting Crystals
    public int haloRings;                // 0..2 Spinning 3D Sacred Rings around rod tip
    public bool hasPointLight;
    public float emitRate;
    public float tipScale;
    public int gachaWeight;              // Relative pull weight

    // Gameplay Utility & Combat Drop Bonuses (subtle fishing stats + stronger combat drop boost!)
    public float waitReductionBonus;     // e.g. 0.02 .. 0.09 (-2% .. -9% bite wait)
    public float fishCalmBonus;          // e.g. 0.01 .. 0.08 (-1% .. -8% fish speed)
    public float sellGoldBonusPct;       // e.g. 0.03 .. 0.15 (+3% .. +15% fish gold)
    public float rareFishLuckBonus;      // e.g. 0.02 .. 0.12 (+2% .. +12% rare fish weight)
    public float combatDropMultiplier;   // e.g. 1.20 .. 2.85 (multiplicative boost on Combat Item drops from fishing)
}

public sealed class VfxCollectionMilestoneSpec
{
    public int requiredUnlocked;
    public int rewardGold;
    public int rewardTickets;
}

public readonly struct RodVfxRollOutcome
{
    public readonly FishingRodVfxSpec Spec;
    public readonly bool IsDuplicate;
    public readonly int RefundGold;
    public readonly bool UsedTicket;
    public readonly bool TriggeredPity;

    public RodVfxRollOutcome(FishingRodVfxSpec spec, bool isDuplicate, int refundGold, bool usedTicket, bool triggeredPity)
    {
        Spec = spec;
        IsDuplicate = isDuplicate;
        RefundGold = refundGold;
        UsedTicket = usedTicket;
        TriggeredPity = triggeredPity;
    }
}

/// <summary>
/// คลังเอฟเฟคคันเบ็ดตกปลา 50 สไตล์ (4 ระดับ: 12 Common / 14 Rare / 14 Epic / 10 Mythic)
/// ยิ่งระดับสูง เอฟเฟค Unity 3D ยิ่งซับซ้อนอลังการ พร้อมสเตตัสช่วยตกปลาเล็กน้อย + บวกเรตดรอปของต่อสู้จากปลาเด่นชัด!
/// ราคาสุ่มตู้: 1 ครั้ง = 1,000 G | 10 ครั้ง = 9,000 G | ซ้ำ = คืนเงินเกลือเล็กน้อย (60/120/260/600 G)
/// </summary>
public static class FishingRodVfxCatalog
{
    public const int PullCostGoldSingle = 3000;
    public const int PullCostGoldTen = 28000;
    public const int EpicPlusPityThreshold = 20;
    public const int LegendaryPityThreshold = 50;

    // โอกาสออกแยกตามระดับ (รวม ~10,002 น้ำหนัก = 100.00% — เกลือออกบ่อยขึ้น แต่ยังมีโอกาสได้ระดับสูง + ระดับลึกลับ 5 ชิ้น!):
    // Tier 0 Common (12 แบบ x 567) = 6,804 (68.0%)
    // Tier 1 Rare   (14 แบบ x 150) = 2,100 (21.0%)
    // Tier 2 Epic   (14 แบบ x  57) =   798 ( 8.0%)
    // Tier 3 Mythic (10 แบบ x  22) =   220 ( 2.2%)
    // Tier 4 Mystic ( 5 แบบ x  16) =    80 ( 0.8%) -> 5 ชิ้นพิเศษระดับลึกลับ!
    public static readonly FishingRodVfxSpec[] AllEffects = BuildCatalog55();

    public static readonly VfxCollectionMilestoneSpec[] CollectionMilestones =
    {
        new VfxCollectionMilestoneSpec { requiredUnlocked = 10, rewardGold = 2500, rewardTickets = 0 },
        new VfxCollectionMilestoneSpec { requiredUnlocked = 25, rewardGold = 6500, rewardTickets = 0 },
        new VfxCollectionMilestoneSpec { requiredUnlocked = 40, rewardGold = 14000, rewardTickets = 0 },
        new VfxCollectionMilestoneSpec { requiredUnlocked = 55, rewardGold = 30000, rewardTickets = 0 }
    };

    private static FishingRodVfxSpec Make(
        string id, int tier, string en, string th, string dEn, string dTh,
        Color c1, Color c2, Color glow, RodVfxShapeKind shape, RodVfxMotionKind motion,
        int trails, int crystals, int rings, bool light, float rate, float scale, int weight,
        float waitRed, float calm, float goldPct, float rareLuck, float dropMult)
    {
        int tunedWeight = tier switch
        {
            4 => 16,   // 5 x 16   =    80 (0.8%)
            3 => 22,   // 10 x 22  =   220 (2.2%)
            2 => 57,   // 14 x 57  =   798 (8.0%)
            1 => 150,  // 14 x 150 = 2,100 (21.0%)
            _ => 567   // 12 x 567 = 6,804 (68.0%)
        };
        return new FishingRodVfxSpec
        {
            vfxId = id,
            recommendedTier = tier,
            nameEn = en,
            nameTh = th,
            descEn = dEn,
            descTh = dTh,
            primaryColor = c1,
            secondaryColor = c2,
            tipGlowColor = glow,
            shapeKind = shape,
            motionKind = motion,
            trailCount = trails,
            crystalCount = crystals,
            haloRings = rings,
            hasPointLight = light,
            emitRate = rate,
            tipScale = scale,
            gachaWeight = tunedWeight,
            waitReductionBonus = waitRed,
            fishCalmBonus = calm,
            sellGoldBonusPct = goldPct,
            rareFishLuckBonus = rareLuck,
            combatDropMultiplier = dropMult
        };
    }

    private static FishingRodVfxSpec[] BuildCatalog55()
    {
        return new[]
        {
            // ==================== TIER 0 : COMMON SERENE SERIES (12 Styles — 60.0%) ====================
            Make("vfx_t0_firefly", 0, "Fireflies Lantern", "หิ่งห้อยแสงตะเกียง",
                "Warm golden fireflies drifting peacefully along the bamboo shaft.", "ฝูงหิ่งห้อยสีทองส่องนวลตาลอยอ้อยอิ่งรอบคันเบ็ด",
                new Color(1.00f, 0.88f, 0.34f, 0.94f), new Color(0.76f, 0.96f, 0.38f, 0.84f), new Color(1.00f, 0.84f, 0.30f, 1f),
                RodVfxShapeKind.SoftOrb, RodVfxMotionKind.GentleFloat, 0, 0, 0, true, 16f, 0.095f, 500, 0.02f, 0.01f, 0.03f, 0.02f, 1.25f),

            Make("vfx_t0_sakura", 0, "Sakura Zephyr", "สายลมกลีบซากุระ",
                "Delicate pink sakura petals swirling softly on every cast.", "กลีบซากุระสีชมพูระเรื่อปลิวไสวตามแรงลมยามเหวี่ยงเบ็ด",
                new Color(1.00f, 0.66f, 0.80f, 0.94f), new Color(1.00f, 0.88f, 0.94f, 0.84f), new Color(1.00f, 0.72f, 0.86f, 1f),
                RodVfxShapeKind.BlossomPetal, RodVfxMotionKind.GentleFloat, 0, 0, 0, false, 18f, 0.090f, 500, 0.02f, 0.02f, 0.03f, 0.02f, 1.25f),

            Make("vfx_t0_dewdrop", 0, "Morning Dew Mist", "หยาดน้ำค้างรุ่งอรุณ",
                "Fresh cyan lake mist & morning dewdrops glistening at the tip.", "ละอองน้ำค้างสีฟ้าใสระยิบระยับดุจยามเช้าริมทะเลสาบ",
                new Color(0.46f, 0.90f, 1.00f, 0.92f), new Color(0.84f, 0.98f, 1.00f, 0.80f), new Color(0.50f, 0.92f, 1.00f, 1f),
                RodVfxShapeKind.SoftOrb, RodVfxMotionKind.GentleFloat, 0, 0, 0, false, 18f, 0.085f, 500, 0.03f, 0.01f, 0.02f, 0.02f, 1.25f),

            Make("vfx_t0_bamboo_leaf", 0, "Bamboo Whisper", "ใบไผ่ลู่ลมมรกต",
                "Spring emerald bamboo leaves gliding calmly down the pole.", "ใบไผ่สีเขียวมรกตพัดหมุนวนอย่างสงบรอบลำคันเบ็ด",
                new Color(0.36f, 0.86f, 0.44f, 0.94f), new Color(0.74f, 0.98f, 0.52f, 0.84f), new Color(0.48f, 0.92f, 0.48f, 1f),
                RodVfxShapeKind.BlossomPetal, RodVfxMotionKind.GentleFloat, 0, 0, 0, false, 17f, 0.090f, 500, 0.02f, 0.02f, 0.03f, 0.02f, 1.25f),

            Make("vfx_t0_amber_spark", 0, "Campfire Ember", "สะเก็ดไฟอำพัน",
                "Cozy amber sparks ascending steadily from grip to tip.", "ประกายไฟอุ่นสีอำพันลอยขึ้นเบาๆ จากด้ามสู่ปลายเบ็ด",
                new Color(1.00f, 0.62f, 0.24f, 0.94f), new Color(1.00f, 0.86f, 0.44f, 0.84f), new Color(1.00f, 0.68f, 0.26f, 1f),
                RodVfxShapeKind.EmberDiamond, RodVfxMotionKind.GentleFloat, 0, 0, 0, true, 17f, 0.090f, 500, 0.02f, 0.01f, 0.04f, 0.02f, 1.25f),

            Make("vfx_t0_dandelion", 0, "Dandelion Breeze", "ปุยฝ้ายลมทุ่ง",
                "Fluffy warm ivory seeds floating gracefully off the rod.", "ละอองปุยเมล็ดสีครีมนวลปลิวตามสายลมยามเช้า",
                new Color(0.98f, 0.96f, 0.82f, 0.92f), new Color(0.92f, 0.86f, 0.62f, 0.78f), new Color(1.00f, 0.96f, 0.80f, 1f),
                RodVfxShapeKind.SoftOrb, RodVfxMotionKind.GentleFloat, 0, 0, 0, false, 16f, 0.095f, 500, 0.03f, 0.02f, 0.02f, 0.02f, 1.25f),

            Make("vfx_t0_mint_stream", 0, "Mint Stream Bubble", "ฟองใสสายธารมินต์",
                "Light mint-turquoise river bubbles shimmering softly.", "ฟองน้ำสายธารสีมินต์ส่องประกายเบาสบายตา",
                new Color(0.38f, 0.96f, 0.82f, 0.92f), new Color(0.80f, 1.00f, 0.94f, 0.80f), new Color(0.45f, 0.98f, 0.86f, 1f),
                RodVfxShapeKind.SoftOrb, RodVfxMotionKind.GentleFloat, 0, 0, 0, false, 17f, 0.088f, 500, 0.02f, 0.02f, 0.03f, 0.02f, 1.25f),

            Make("vfx_t0_lavender", 0, "Lavender Twilight", "ละอองลาเวนเดอร์",
                "Soft lavender blossoms whispering across dusk waters.", "กลีบดอกลาเวนเดอร์สีม่วงพาสเทลลอยฟุ้งยามเย็น",
                new Color(0.78f, 0.62f, 1.00f, 0.92f), new Color(0.92f, 0.84f, 1.00f, 0.82f), new Color(0.82f, 0.68f, 1.00f, 1f),
                RodVfxShapeKind.BlossomPetal, RodVfxMotionKind.GentleFloat, 0, 0, 0, false, 17f, 0.090f, 500, 0.02f, 0.02f, 0.02f, 0.03f, 1.25f),

            Make("vfx_t0_golden_wheat", 0, "Sunlit Pollen", "เกสรทองต้องแสง",
                "Warm sunlit golden pollen sparkles drifting serenely.", "เกสรสีทองต้องแสงแดดระยิบระยับอ่อนโยน",
                new Color(1.00f, 0.90f, 0.42f, 0.92f), new Color(0.96f, 0.74f, 0.24f, 0.82f), new Color(1.00f, 0.88f, 0.36f, 1f),
                RodVfxShapeKind.FourPointStar, RodVfxMotionKind.GentleFloat, 0, 0, 0, false, 16f, 0.088f, 500, 0.02f, 0.01f, 0.04f, 0.02f, 1.25f),

            Make("vfx_t0_seafoam", 0, "Seafoam Drift", "ฟองคลื่นชายหาด",
                "Gentle salty seafoam mist rising around the rod tip.", "ละอองฟองคลื่นทะเลสีขาวฟ้าพวยพุ่งเบาๆ ริมฝั่ง",
                new Color(0.68f, 0.96f, 1.00f, 0.92f), new Color(0.94f, 0.99f, 1.00f, 0.84f), new Color(0.74f, 0.98f, 1.00f, 1f),
                RodVfxShapeKind.SoftOrb, RodVfxMotionKind.GentleFloat, 0, 0, 0, false, 18f, 0.090f, 500, 0.03f, 0.01f, 0.03f, 0.02f, 1.25f),

            Make("vfx_t0_autumn_maple", 0, "Autumn Maple", "ใบเมเปิลผลัดสี",
                "Crisp crimson-orange maple leaves spinning softly downward.", "ใบเมเปิลสีส้มแดงแห่งฤดูใบไม้ร่วงร่วงโรยอย่างงดงาม",
                new Color(0.96f, 0.46f, 0.22f, 0.94f), new Color(1.00f, 0.74f, 0.26f, 0.84f), new Color(0.98f, 0.56f, 0.24f, 1f),
                RodVfxShapeKind.BlossomPetal, RodVfxMotionKind.GentleFloat, 0, 0, 0, false, 17f, 0.092f, 500, 0.02f, 0.02f, 0.03f, 0.02f, 1.25f),

            Make("vfx_t0_silver_rain", 0, "Silver Raindrop", "พิรุณสีเงินพร่างพราว",
                "Cool silver-blue raindrops streaking lightly down the line.", "หยาดฝนสีเงินอมฟ้าพริ้วไหวเบาๆ รอบปลายเบ็ด",
                new Color(0.64f, 0.82f, 0.98f, 0.92f), new Color(0.92f, 0.96f, 1.00f, 0.84f), new Color(0.74f, 0.88f, 1.00f, 1f),
                RodVfxShapeKind.SparkStreak, RodVfxMotionKind.GentleFloat, 0, 0, 0, false, 18f, 0.088f, 500, 0.03f, 0.02f, 0.02f, 0.02f, 1.25f),

            // ==================== TIER 1 : RARE ELEMENTAL SERIES (14 Styles — 27.0%) ====================
            Make("vfx_t1_jade_wind", 1, "Jade Wind Spiral", "วายุหยกวนเกลียว",
                "Twin emerald ribbons & orbiting star motes twisting up the rod.", "เกลียวสายลมหยกหมุนรอบคันเบ็ดพร้อมประกายดาวมรกตและริบบิ้นแสง",
                new Color(0.24f, 0.96f, 0.66f, 0.96f), new Color(0.68f, 1.00f, 0.84f, 0.88f), new Color(0.32f, 1.00f, 0.72f, 1f),
                RodVfxShapeKind.FourPointStar, RodVfxMotionKind.HelixOrbit, 2, 1, 0, true, 28f, 0.120f, 195, 0.04f, 0.03f, 0.06f, 0.04f, 1.55f),

            Make("vfx_t1_azure_tide", 1, "Azure Tide Surge", "เกลียวคลื่นสมุทรคราม",
                "Sapphire tidal trails surging continuously around an aqua crystal.", "เกลียวคลื่นทะเลสีครามส่องประกายพร้อมผลึกวารีโคจรรอบปลายเบ็ด",
                new Color(0.22f, 0.68f, 1.00f, 0.96f), new Color(0.72f, 0.94f, 1.00f, 0.88f), new Color(0.28f, 0.76f, 1.00f, 1f),
                RodVfxShapeKind.SoftOrb, RodVfxMotionKind.HelixOrbit, 2, 1, 0, true, 30f, 0.122f, 195, 0.05f, 0.03f, 0.05f, 0.04f, 1.55f),

            Make("vfx_t1_frost_mist", 1, "Frost Crystal Mist", "หมอกผลึกเหมันต์",
                "Glacial diamond shards & orbiting ice crystal with cold mist.", "ผลึกน้ำแข็งเจียระไนและไอหมอกเยือกแข็งหมุนวนสว่างรอบคันเบ็ด",
                new Color(0.60f, 0.92f, 1.00f, 0.96f), new Color(0.88f, 0.98f, 1.00f, 0.90f), new Color(0.68f, 0.95f, 1.00f, 1f),
                RodVfxShapeKind.EmberDiamond, RodVfxMotionKind.HelixOrbit, 2, 1, 0, true, 28f, 0.125f, 195, 0.04f, 0.04f, 0.05f, 0.04f, 1.55f),

            Make("vfx_t1_silver_arc", 1, "Storm Silver Arc", "ประจุอัสนีสีเงิน",
                "Crackling electric silver-blue streaks snapping rapidly at the tip.", "กระแสสายฟ้าสีเงินอมฟ้าแล่นเปรี๊ยะตามความยาวคันเบ็ด",
                new Color(0.56f, 0.82f, 1.00f, 0.98f), new Color(0.95f, 0.98f, 1.00f, 0.92f), new Color(0.72f, 0.90f, 1.00f, 1f),
                RodVfxShapeKind.SparkStreak, RodVfxMotionKind.StormCrackling, 2, 1, 0, true, 32f, 0.122f, 195, 0.05f, 0.02f, 0.06f, 0.05f, 1.60f),

            Make("vfx_t1_sunbeam", 1, "Dawn Sunbeam Halo", "รัศมีอรุณส่องฟ้า",
                "Radiant golden sunlight motes with spinning solar star trails.", "ลำแสงตะวันยามรุ่งอรุณและละอองดาวสีทองหมุนสว่างที่ปลายเบ็ด",
                new Color(1.00f, 0.84f, 0.32f, 0.96f), new Color(1.00f, 0.96f, 0.72f, 0.88f), new Color(1.00f, 0.88f, 0.42f, 1f),
                RodVfxShapeKind.FourPointStar, RodVfxMotionKind.HelixOrbit, 2, 1, 0, true, 28f, 0.122f, 195, 0.04f, 0.03f, 0.07f, 0.04f, 1.55f),

            Make("vfx_t1_coral_reef", 1, "Coral Lagoon Glow", "แสงปะการังคริสตัล",
                "Vibrant coral-pink & aqua ribbons rippling like tropical reef light.", "ริ้วแสงปะการังสีส้มชมพูตัดฟ้าส่องประกายเหมือนแนวปะการังใต้น้ำ",
                new Color(1.00f, 0.52f, 0.58f, 0.96f), new Color(0.32f, 0.94f, 0.92f, 0.88f), new Color(1.00f, 0.64f, 0.62f, 1f),
                RodVfxShapeKind.SoftOrb, RodVfxMotionKind.HelixOrbit, 2, 1, 0, true, 28f, 0.120f, 193, 0.04f, 0.03f, 0.06f, 0.05f, 1.55f),

            Make("vfx_t1_crimson_spark", 1, "Ruby Ignis Trail", "ประกายอัคคีทับทิม",
                "Fiery ruby embers & glowing trail weaving along the oak rod.", "สะเก็ดไฟสีทับทิมร้อนแรงพร้อมหางแสงเพลิงพันรอบคันเบ็ด",
                new Color(1.00f, 0.28f, 0.32f, 0.96f), new Color(1.00f, 0.72f, 0.32f, 0.88f), new Color(1.00f, 0.36f, 0.30f, 1f),
                RodVfxShapeKind.EmberDiamond, RodVfxMotionKind.HelixOrbit, 2, 1, 0, true, 30f, 0.120f, 193, 0.04f, 0.03f, 0.06f, 0.04f, 1.60f),

            Make("vfx_t1_amethyst", 1, "Amethyst Rune", "ผลึกอเมทิสต์มนตรา",
                "Faceted purple crystal wisps circling arcane rune embers.", "ผลึกอเมทิสต์สีม่วงเรืองแสงโคจรรอบอักขระเวทที่ปลายเบ็ด",
                new Color(0.76f, 0.44f, 1.00f, 0.96f), new Color(0.94f, 0.76f, 1.00f, 0.88f), new Color(0.82f, 0.52f, 1.00f, 1f),
                RodVfxShapeKind.HexagonRune, RodVfxMotionKind.HelixOrbit, 2, 1, 0, true, 29f, 0.122f, 193, 0.04f, 0.03f, 0.05f, 0.05f, 1.60f),

            Make("vfx_t1_emerald_clover", 1, "Lucky Shamrock", "โคลเวอร์นำโชคสี่แฉก",
                "Lucky lime-emerald 4-point sparkles showering fortune around you.", "แสงดาวโคลเวอร์มรกตเสริมดวงโชคลาภเปล่งประกายตลอดสาย",
                new Color(0.28f, 0.94f, 0.42f, 0.96f), new Color(0.84f, 1.00f, 0.44f, 0.88f), new Color(0.40f, 1.00f, 0.48f, 1f),
                RodVfxShapeKind.FourPointStar, RodVfxMotionKind.HelixOrbit, 2, 1, 0, true, 29f, 0.120f, 192, 0.03f, 0.02f, 0.08f, 0.06f, 1.65f),

            Make("vfx_t1_copper_gear", 1, "Clockwork Brass", "ประกายเฟืองทองเหลือง",
                "Warm bronze-gold clockwork sparks & twin brass light bands.", "ประกายกลไกทองเหลืองโบราณส่องแสงสีทองแดงรอบปลายเบ็ด",
                new Color(0.96f, 0.68f, 0.28f, 0.96f), new Color(1.00f, 0.88f, 0.58f, 0.88f), new Color(1.00f, 0.76f, 0.34f, 1f),
                RodVfxShapeKind.HexagonRune, RodVfxMotionKind.HelixOrbit, 2, 1, 0, true, 27f, 0.118f, 192, 0.04f, 0.04f, 0.06f, 0.04f, 1.55f),

            Make("vfx_t1_peach_blossom", 1, "Peach Garden Gust", "สายลมสวนท้อสวรรค์",
                "Swirling peach & gold blossom ribbons dancing in spring air.", "ริ้วดอกท้อสีชมพูพีชตัดทองหมุนวนประดุจสายลมแห่งสวนสวรรค์",
                new Color(1.00f, 0.66f, 0.56f, 0.96f), new Color(1.00f, 0.90f, 0.68f, 0.88f), new Color(1.00f, 0.74f, 0.62f, 1f),
                RodVfxShapeKind.BlossomPetal, RodVfxMotionKind.HelixOrbit, 2, 1, 0, true, 29f, 0.120f, 192, 0.04f, 0.04f, 0.06f, 0.04f, 1.55f),

            Make("vfx_t1_glacial_stream", 1, "Glacier Stream", "สายธารธารน้ำแข็ง",
                "High-contrast Arctic cyan trails wrapping a bright frozen core.", "แถบแสงธารน้ำแข็งขั้วโลกเหนือหมุนพันรอบแกนผลึกสีฟ้าคราม",
                new Color(0.24f, 0.88f, 1.00f, 0.96f), new Color(0.92f, 0.98f, 1.00f, 0.90f), new Color(0.42f, 0.94f, 1.00f, 1f),
                RodVfxShapeKind.SparkStreak, RodVfxMotionKind.HelixOrbit, 2, 1, 0, true, 30f, 0.122f, 190, 0.05f, 0.03f, 0.05f, 0.04f, 1.55f),

            Make("vfx_t1_sunset_horizon", 1, "Sunset Horizon", "แสงสนธยาขอบฟ้า",
                "Warm tangerine-magenta dusk trails trailing behind every cast.", "แสงสีส้มทองอมม่วงยามอัสดงทอประกายสวยงามตามแรงเหวี่ยงเบ็ด",
                new Color(1.00f, 0.52f, 0.24f, 0.96f), new Color(0.92f, 0.36f, 0.72f, 0.88f), new Color(1.00f, 0.60f, 0.36f, 1f),
                RodVfxShapeKind.SoftOrb, RodVfxMotionKind.HelixOrbit, 2, 1, 0, true, 29f, 0.122f, 190, 0.04f, 0.03f, 0.06f, 0.05f, 1.58f),

            Make("vfx_t1_cobalt_bolt", 1, "Cobalt Pulse", "คลื่นพลังโคบอลต์",
                "Deep cobalt electrical ribbons pulsing around an azure spark crystal.", "คลื่นประจุสีน้ำเงินโคบอลต์เต้นเป็นจังหวะรอบผลึกแสงสีฟ้าเข้ม",
                new Color(0.24f, 0.46f, 1.00f, 0.96f), new Color(0.60f, 0.86f, 1.00f, 0.90f), new Color(0.34f, 0.62f, 1.00f, 1f),
                RodVfxShapeKind.SparkStreak, RodVfxMotionKind.StormCrackling, 2, 1, 0, true, 31f, 0.122f, 190, 0.04f, 0.03f, 0.06f, 0.04f, 1.58f),

            // ==================== TIER 2 : EPIC ARCANE SERIES (14 Styles — 10.5%) ====================
            Make("vfx_t2_abyssal_bio", 2, "Abyssal Biolume", "พรายแสงห้วงสมุทรลึก",
                "Triple bioluminescent teal-sapphire ribbons + glowing halo & 2 orbs.", "แถบแสงเรืองรองใต้ทะเลลึก 3 เกลียวพร้อมวงแหวนแสงและผลึกคู่โคจร",
                new Color(0.10f, 0.98f, 0.92f, 0.98f), new Color(0.32f, 0.64f, 1.00f, 0.92f), new Color(0.20f, 1.00f, 0.94f, 1f),
                RodVfxShapeKind.SoftOrb, RodVfxMotionKind.HelixOrbit, 3, 2, 1, true, 44f, 0.155f, 75, 0.06f, 0.05f, 0.10f, 0.07f, 2.00f),

            Make("vfx_t2_void_vortex", 2, "Void Rune Vortex", "วังวนอักขระมิติม่วง",
                "Spinning sacred void seal + triple violet helix trails & crystal shards.", "วงแหวนเวทมิติดาราหมุนวนพร้อม 3 เกลียวมิติม่วงและผลึกคู่เรืองแสง",
                new Color(0.74f, 0.30f, 1.00f, 0.98f), new Color(1.00f, 0.44f, 0.92f, 0.92f), new Color(0.82f, 0.40f, 1.00f, 1f),
                RodVfxShapeKind.HexagonRune, RodVfxMotionKind.HelixOrbit, 3, 2, 1, true, 46f, 0.160f, 75, 0.06f, 0.05f, 0.10f, 0.08f, 2.05f),

            Make("vfx_t2_crimson_koi", 2, "Crimson Koi Flame", "อัคคีปลาคาร์พเพลิง",
                "Scarlet molten flame trails dancing fiercely around a blazing core ring.", "เปลวเพลิงชาดผสมทอง 3 เกลียวพวยพุ่งร่ายรำรอบวงแหวนอัคคี",
                new Color(1.00f, 0.28f, 0.18f, 0.98f), new Color(1.00f, 0.78f, 0.22f, 0.92f), new Color(1.00f, 0.42f, 0.20f, 1f),
                RodVfxShapeKind.EmberDiamond, RodVfxMotionKind.HelixOrbit, 3, 2, 1, true, 48f, 0.160f, 75, 0.07f, 0.04f, 0.11f, 0.07f, 2.05f),

            Make("vfx_t2_moon_lotus", 2, "Moonlight Lotus", "กลีบบัวแสงจันทรา",
                "Radiant lunar halo & pearl-silver petals blooming around twin moon gems.", "วงแหวนแสงจันทร์บริสุทธิ์พร้อมกลีบบัวเงินโปรยปรายและมณีคู่จันทรา",
                new Color(0.84f, 0.90f, 1.00f, 0.98f), new Color(0.48f, 0.62f, 1.00f, 0.90f), new Color(0.86f, 0.92f, 1.00f, 1f),
                RodVfxShapeKind.BlossomPetal, RodVfxMotionKind.CelestialHalo, 3, 2, 1, true, 44f, 0.155f, 75, 0.06f, 0.06f, 0.09f, 0.08f, 2.00f),

            Make("vfx_t2_emerald_mire", 2, "Venom Mire Runes", "มนตราบึงมรกตลึกลับ",
                "Spectral jade mystic seal + phantom neon-green arcs crackling off tip.", "ผนึกอักขระสีเขียวมรกตพร้อมหมอกวิญญาณและสายฟ้าสีหยก 3 เกลียว",
                new Color(0.28f, 1.00f, 0.44f, 0.98f), new Color(0.70f, 1.00f, 0.24f, 0.90f), new Color(0.36f, 1.00f, 0.48f, 1f),
                RodVfxShapeKind.HexagonRune, RodVfxMotionKind.StormCrackling, 3, 2, 1, true, 46f, 0.158f, 75, 0.06f, 0.05f, 0.10f, 0.08f, 2.05f),

            Make("vfx_t2_tempest_gale", 2, "Tempest Gale Ring", "มหาพายุเกลียวฟ้า",
                "Razor wind spirals + electric cyan streaks whipping through an eye halo.", "พายุลมกรดสีฟ้าครามผสานสายฟ้า 3 เกลียวหมุนควงกลางวงแหวนตาพายุ",
                new Color(0.26f, 0.92f, 1.00f, 0.98f), new Color(0.92f, 0.98f, 1.00f, 0.92f), new Color(0.38f, 0.95f, 1.00f, 1f),
                RodVfxShapeKind.SparkStreak, RodVfxMotionKind.StormCrackling, 3, 2, 1, true, 48f, 0.160f, 75, 0.07f, 0.05f, 0.10f, 0.07f, 2.00f),

            Make("vfx_t2_bloodmoon", 2, "Bloodmoon Eclipse", "จันทรุปราคาสีเลือด",
                "Crimson eclipse ring veiled in dark violet aura & orbiting blood gems.", "วงแหวนสุริยคราสสีโลหิตตัดม่วงเข้มพร้อมอัญมณีจันทร์แดงโคจรคู่",
                new Color(0.96f, 0.16f, 0.28f, 0.98f), new Color(0.54f, 0.12f, 0.56f, 0.90f), new Color(1.00f, 0.24f, 0.34f, 1f),
                RodVfxShapeKind.HexagonRune, RodVfxMotionKind.CelestialHalo, 3, 2, 1, true, 45f, 0.162f, 75, 0.06f, 0.05f, 0.11f, 0.08f, 2.10f),

            Make("vfx_t2_golden_bamboo", 2, "Imperial Jade", "หยกจักรพรรดิทองคำ",
                "Noble emerald-gold ribbons & regal stars circling a luminous jade ring.", "ม่านแสงหยกแท้สลับทองคำ 3 เกลียวพร้อมวงแหวนหยกจักรพรรดิส่องสว่าง",
                new Color(0.18f, 0.94f, 0.58f, 0.98f), new Color(1.00f, 0.84f, 0.30f, 0.94f), new Color(0.56f, 1.00f, 0.72f, 1f),
                RodVfxShapeKind.FourPointStar, RodVfxMotionKind.HelixOrbit, 3, 2, 1, true, 46f, 0.158f, 75, 0.06f, 0.05f, 0.12f, 0.08f, 2.10f),

            Make("vfx_t2_astral_rose", 2, "Astral Rose Crown", "กุหลาบดาราจักร",
                "Enchanted rose-gold petals orbiting inside a rose-violet star halo.", "กลีบกุหลาบแสงดาราสีทองอมชมพูวนรอบมงกุฎดาว 4 แฉกอันหรูหรา",
                new Color(1.00f, 0.42f, 0.76f, 0.98f), new Color(1.00f, 0.84f, 0.48f, 0.92f), new Color(1.00f, 0.54f, 0.80f, 1f),
                RodVfxShapeKind.BlossomPetal, RodVfxMotionKind.CelestialHalo, 3, 2, 1, true, 45f, 0.156f, 75, 0.06f, 0.06f, 0.10f, 0.07f, 2.05f),

            Make("vfx_t2_magma_core", 2, "Obsidian Magma", "ลาวาออบซิเดียน",
                "Molten magma shards & glowing volcanic gold trails crackling fiercely.", "สะเก็ดแมกมาร้อนแรงและเปลวทองคำหลอมเหลวปะทุรอบปลายเบ็ด",
                new Color(1.00f, 0.46f, 0.12f, 0.98f), new Color(1.00f, 0.86f, 0.24f, 0.92f), new Color(1.00f, 0.56f, 0.14f, 1f),
                RodVfxShapeKind.EmberDiamond, RodVfxMotionKind.StormCrackling, 3, 2, 1, true, 48f, 0.160f, 75, 0.06f, 0.05f, 0.11f, 0.07f, 2.05f),

            Make("vfx_t2_ocean_leviathan", 2, "Tidal Leviathan Aura", "ปราณจ้าวสมุทรคราม",
                "Deep abyssal water dragon trails swirling fast around dual aqua orbs.", "เกลียวมังกรวารีน้ำลึก 3 สายหมุนวนรวดเร็วรอบลูกแก้วสมุทรคู่",
                new Color(0.14f, 0.74f, 1.00f, 0.98f), new Color(0.28f, 1.00f, 0.86f, 0.92f), new Color(0.22f, 0.86f, 1.00f, 1f),
                RodVfxShapeKind.SoftOrb, RodVfxMotionKind.HelixOrbit, 3, 2, 1, true, 46f, 0.160f, 75, 0.07f, 0.05f, 0.10f, 0.08f, 2.05f),

            Make("vfx_t2_cyber_neon", 2, "Neon Astral Circuit", "วงจรดารานีออน",
                "Sharp cyan-magenta energy arcs pulsing cleanly through rune hexagons.", "ลายวงจรแสงนีออนฟ้าตัดชมพูวูบวาบผ่านอักขระเวทหกเหลี่ยมสุดล้ำ",
                new Color(0.12f, 0.96f, 1.00f, 0.98f), new Color(1.00f, 0.26f, 0.82f, 0.94f), new Color(0.28f, 0.98f, 1.00f, 1f),
                RodVfxShapeKind.HexagonRune, RodVfxMotionKind.StormCrackling, 3, 2, 1, true, 48f, 0.158f, 75, 0.07f, 0.04f, 0.10f, 0.08f, 2.10f),

            Make("vfx_t2_frostfire", 2, "Twin Frostfire", "เหมันต์อัคคีคู่ขนาน",
                "Dual opposing ice-blue & blazing orange trails chasing around the shaft.", "พลังคู่ตรงข้ามน้ำแข็งครามและเปลวเพลิงส้มไล่ล่ากันรอบคันเบ็ด",
                new Color(0.32f, 0.92f, 1.00f, 0.98f), new Color(1.00f, 0.50f, 0.18f, 0.94f), new Color(0.72f, 0.88f, 1.00f, 1f),
                RodVfxShapeKind.EmberDiamond, RodVfxMotionKind.HelixOrbit, 3, 2, 1, true, 47f, 0.160f, 75, 0.06f, 0.05f, 0.10f, 0.08f, 2.05f),

            Make("vfx_t2_soul_lantern", 2, "Spirit Bluebell", "โคมวิญญาณสีคราม",
                "Ghostly azure spirit flames hovering in a mystic rotating ring.", "เปลวไฟวิญญาณสีฟ้าครามลอยร่ายรำภายในวงแหวนเวทมนตร์เรืองแสง",
                new Color(0.42f, 0.78f, 1.00f, 0.98f), new Color(0.74f, 0.98f, 0.96f, 0.90f), new Color(0.56f, 0.90f, 1.00f, 1f),
                RodVfxShapeKind.SoftOrb, RodVfxMotionKind.CelestialHalo, 3, 2, 1, true, 44f, 0.156f, 75, 0.06f, 0.06f, 0.10f, 0.08f, 2.05f),

            // ==================== TIER 3 : MYTHIC / LEGENDARY SOVEREIGN SERIES (10 Styles — 2.5%) ====================
            Make("vfx_t3_imperial_dragon", 3, "Imperial Gold Dragon", "มังกรทองจักรพรรดิ",
                "Quadruple golden dragon ribbons, dual spinning rune halos, 3 sun gems & supernova bursts!",
                "สุดยอดมังกรทอง 4 เกลียว + วงแหวนศักดิ์สิทธิ์ 2 ชั้น + อัญมณี 3 ดวง + ระเบิดแสงจักรพรรดิ!",
                new Color(1.00f, 0.84f, 0.20f, 1.00f), new Color(1.00f, 0.42f, 0.12f, 0.96f), new Color(1.00f, 0.88f, 0.34f, 1f),
                RodVfxShapeKind.HexagonRune, RodVfxMotionKind.ImperialDragon, 4, 3, 2, true, 68f, 0.215f, 25, 0.09f, 0.08f, 0.15f, 0.12f, 2.85f),

            Make("vfx_t3_starfall_celestial", 3, "Starfall Celestial", "ดาราจักรประทานพร",
                "Prismatic twin galaxy rings, 4 comet ribbons & sparkling cosmic stars!",
                "วงแหวนกาแล็กซีคู่หมุนสวนทาง พร้อม 4 หางดาวตกสีทองม่วงและแสงดาวประกายสวรรค์!",
                new Color(1.00f, 0.92f, 0.48f, 1.00f), new Color(0.68f, 0.56f, 1.00f, 0.98f), new Color(0.96f, 0.86f, 1.00f, 1f),
                RodVfxShapeKind.FourPointStar, RodVfxMotionKind.CelestialHalo, 4, 3, 2, true, 70f, 0.220f, 25, 0.09f, 0.08f, 0.15f, 0.12f, 2.80f),

            Make("vfx_t3_kraken_abyss", 3, "Kraken Sovereign", "ราชันย์สายฟ้าคราเคน",
                "4 storm-lightning tentacles, dual abyssal rings & crackling plasma crown!",
                "หนวดสายฟ้าห้วงลึก 4 เส้น + วงแหวนมกุฎราชันย์คราเคน 2 ชั้น ปะทุอสนีบาตต่อเนื่อง!",
                new Color(0.62f, 0.26f, 1.00f, 1.00f), new Color(0.14f, 0.96f, 1.00f, 0.98f), new Color(0.42f, 0.82f, 1.00f, 1f),
                RodVfxShapeKind.SparkStreak, RodVfxMotionKind.StormCrackling, 4, 3, 2, true, 72f, 0.220f, 25, 0.09f, 0.07f, 0.14f, 0.13f, 2.90f),

            Make("vfx_t3_phoenix_solar", 3, "Phoenix Solar Flare", "ปีกหงส์เพลิงสุริยันต์",
                "Blazing solar wings of scarlet-gold feathers, 4 flame ribbons & dual sun halos!",
                "ขนนกพญาหงส์เพลิงสุริยันต์พร้อม 4 เกลียวอัคคีและวงแหวนตะวันคู่สุดตระการตา!",
                new Color(1.00f, 0.34f, 0.14f, 1.00f), new Color(1.00f, 0.92f, 0.34f, 0.98f), new Color(1.00f, 0.62f, 0.18f, 1f),
                RodVfxShapeKind.BlossomPetal, RodVfxMotionKind.ImperialDragon, 4, 3, 2, true, 70f, 0.215f, 25, 0.09f, 0.08f, 0.15f, 0.12f, 2.80f),

            Make("vfx_t3_aurora_sovereign", 3, "Prism Aurora Crown", "แสงเหนือราชันย์สวรรค์",
                "Quad-woven aurora ribbons, 3 prism crystals & twin iridescent halos!",
                "ม่านแสงเหนือ 4 สีมรกต-คราม-ม่วง-ทอง พร้อมผลึกแก้ว 3 ดวงและวงแหวนรุ้ง 2 ชั้น!",
                new Color(0.24f, 1.00f, 0.78f, 1.00f), new Color(0.76f, 0.44f, 1.00f, 0.98f), new Color(0.46f, 1.00f, 0.90f, 1f),
                RodVfxShapeKind.FourPointStar, RodVfxMotionKind.CelestialHalo, 4, 3, 2, true, 68f, 0.215f, 25, 0.09f, 0.08f, 0.15f, 0.12f, 2.80f),

            Make("vfx_t3_void_emperor", 3, "Obsidian Void Emperor", "จักรพรรดิมิตินิรันดร์",
                "Abyssal black-violet singularity halos with 4 neon amethyst trails & rift arcs!",
                "หลุมดำมิติม่วงครามประสาน 4 เกลียวแสงนิรันดร์และอักขระจักรพรรดิ 2 ชั้น!",
                new Color(0.58f, 0.16f, 1.00f, 1.00f), new Color(1.00f, 0.32f, 0.86f, 0.98f), new Color(0.78f, 0.36f, 1.00f, 1f),
                RodVfxShapeKind.HexagonRune, RodVfxMotionKind.CelestialHalo, 4, 3, 2, true, 72f, 0.220f, 25, 0.09f, 0.08f, 0.14f, 0.13f, 2.85f),

            Make("vfx_t3_jade_dragon", 3, "Azure Jade Dragon", "มังกรมรกตเทพวารี",
                "Celestial sea dragon coiling 4 jade-gold ribbons through twin water halos!",
                "เทพมังกรวารีมรกตเลื้อยวน 4 เกลียวผสานมณีสมุทร 3 ดวงและวงแหวนน้ำวน 2 ชั้น!",
                new Color(0.14f, 1.00f, 0.68f, 1.00f), new Color(0.24f, 0.78f, 1.00f, 0.98f), new Color(0.46f, 1.00f, 0.84f, 1f),
                RodVfxShapeKind.HexagonRune, RodVfxMotionKind.ImperialDragon, 4, 3, 2, true, 70f, 0.218f, 25, 0.09f, 0.08f, 0.15f, 0.12f, 2.85f),

            Make("vfx_t3_thunder_raijin", 3, "Raijin Thunder God", "อัสนีบาตเทพสายฟ้า",
                "Twin Raijin drum halo rings firing 4 blinding golden-cyan lightning trails!",
                "วงกลองสายฟ้าเทพไรจิน 2 ชั้นปลดปล่อยสายฟ้าสีทองตัดฟ้า 4 สายสุดเกรียงไกร!",
                new Color(0.28f, 0.94f, 1.00f, 1.00f), new Color(1.00f, 0.92f, 0.36f, 0.98f), new Color(0.66f, 0.98f, 1.00f, 1f),
                RodVfxShapeKind.SparkStreak, RodVfxMotionKind.StormCrackling, 4, 3, 2, true, 74f, 0.220f, 25, 0.10f, 0.07f, 0.14f, 0.12f, 2.85f),

            Make("vfx_t3_sakura_goddess", 3, "Eternal Sakura Shrine", "ศาลเจ้าซากุระนิรันดร์",
                "Sacred shrine rings radiating 4 rose-gold blossom ribbons & cherry diamond storm!",
                "ศาลเจ้าซากุระเทพเจ้าพัดโหมพายุกลีบซากุระทองคำ 4 เกลียวและมณี 3 ดวง!",
                new Color(1.00f, 0.56f, 0.82f, 1.00f), new Color(1.00f, 0.90f, 0.52f, 0.98f), new Color(1.00f, 0.76f, 0.88f, 1f),
                RodVfxShapeKind.BlossomPetal, RodVfxMotionKind.CelestialHalo, 4, 3, 2, true, 70f, 0.218f, 25, 0.09f, 0.09f, 0.15f, 0.12f, 2.80f),

            Make("vfx_t3_leviathan_crown", 3, "Leviathan Monarch", "มงกุฎมหาราชาเลเวียธาน",
                "Abyssal sovereign dual crown rings, 4 diamond frostfire ribbons & relic aura!",
                "มกุฎจ้าวสมุทรเลเวียธาน 2 ชั้นโอบล้อมด้วย 4 เกลียวเหมันต์ทองและแสงพลังมหาศาล!",
                new Color(0.18f, 0.86f, 1.00f, 1.00f), new Color(1.00f, 0.82f, 0.24f, 0.98f), new Color(0.48f, 0.96f, 1.00f, 1f),
                RodVfxShapeKind.EmberDiamond, RodVfxMotionKind.ImperialDragon, 4, 3, 2, true, 72f, 0.225f, 25, 0.09f, 0.08f, 0.16f, 0.13f, 2.95f),

            // ==================== TIER 4 : MYSTIC SOVEREIGN SERIES (5 Ultra-Rare Styles — 0.8%) ====================
            Make("vfx_t4_void_sovereign", 4, "Mystic Void Sovereign", "จักรพรรดิสุญญากาศลึกลับ",
                "MYSTIC: Triple obsidian-gold celestial rings, 4 void prisms & starlight eclipse corona!",
                "ระดับลึกลับ: วงแหวนดาราจักรนิลกาฬ-ทอง 3 แกน พร้อมผลึกสุญญากาศ 4 ดวงและรัศมีสุริยุปราคา!",
                new Color(0.14f, 0.10f, 0.22f, 1.00f), new Color(1.00f, 0.86f, 0.34f, 1.00f), new Color(1.00f, 0.92f, 0.56f, 1f),
                RodVfxShapeKind.HexagonRune, RodVfxMotionKind.CelestialHalo, 4, 4, 3, true, 24f, 0.21f, 16, 0.11f, 0.11f, 0.20f, 0.17f, 3.45f),

            Make("vfx_t4_radiant_seraph", 4, "Mystic Radiant Seraphim", "เทวทูตแสงนิรันดร์ลึกลับ",
                "MYSTIC: Triple sacred golden-white halos, 4 seraphic prisms & ascending divine starlight!",
                "ระดับลึกลับ: วงแหวนแสงศักดิ์สิทธิ์ 3 ชั้น ขนนกแสงเทวทูตและประกายทองนิรันดร์สุดตระการตา!",
                new Color(1.00f, 0.94f, 0.62f, 1.00f), new Color(1.00f, 1.00f, 0.94f, 1.00f), new Color(1.00f, 0.90f, 0.42f, 1f),
                RodVfxShapeKind.FourPointStar, RodVfxMotionKind.CelestialHalo, 4, 4, 3, true, 24f, 0.21f, 16, 0.12f, 0.10f, 0.22f, 0.16f, 3.40f),

            Make("vfx_t4_abyssal_leviathan", 4, "Mystic Abyssal Maelstrom", "วังวนพญามังกรห้วงลึกลับ",
                "MYSTIC: Deep abyssal obsidian-cyan dragon vortex with triple tidal rings & lightning surge!",
                "ระดับลึกลับ: วังวนพญามังกรห้วงลึกดำ-ครามเรืองแสง วงแหวน 3 แกนและสายฟ้าสมุทร!",
                new Color(0.06f, 0.22f, 0.32f, 1.00f), new Color(0.14f, 0.98f, 0.96f, 1.00f), new Color(0.32f, 1.00f, 0.98f, 1f),
                RodVfxShapeKind.SparkStreak, RodVfxMotionKind.ImperialDragon, 4, 4, 3, true, 25f, 0.21f, 16, 0.11f, 0.12f, 0.19f, 0.18f, 3.55f),

            Make("vfx_t4_crimson_eclipse", 4, "Mystic Crimson Eclipse", "ราชันย์สุริยุปราคาโลหิต",
                "MYSTIC: Black-hole crimson corona, triple eclipse rings & 4 obsidian-ruby blades!",
                "ระดับลึกลับ: สุริยุปราคาหลุมดำขอบแดงเพลิง วงแหวน 3 ชั้นและคมผลึกนิลโลหิต 4 ดวง!",
                new Color(0.16f, 0.04f, 0.08f, 1.00f), new Color(1.00f, 0.18f, 0.24f, 1.00f), new Color(1.00f, 0.42f, 0.26f, 1f),
                RodVfxShapeKind.EmberDiamond, RodVfxMotionKind.StormCrackling, 4, 4, 3, true, 25f, 0.21f, 16, 0.12f, 0.10f, 0.20f, 0.17f, 3.50f),

            Make("vfx_t4_astral_chrono", 4, "Mystic Astral Chrono-Prism", "ปริซึมกาลอวกาศลึกลับ",
                "MYSTIC: Tri-axial chrono-prism rings in cosmic violet-obsidian & iridescent starlight!",
                "ระดับลึกลับ: ปริซึมกาลอวกาศหมุน 3 แกนสีม่วงนิลตัดฟ้าคราม ดาวตกและอักขระโบราณ!",
                new Color(0.20f, 0.08f, 0.36f, 1.00f), new Color(0.56f, 0.88f, 1.00f, 1.00f), new Color(0.84f, 0.54f, 1.00f, 1f),
                RodVfxShapeKind.HexagonRune, RodVfxMotionKind.CelestialHalo, 4, 4, 3, true, 24f, 0.21f, 16, 0.12f, 0.12f, 0.21f, 0.18f, 3.60f)
        };
    }

    private static Dictionary<string, int> s_indexById;
    private static int s_totalWeight = -1;

    private static void EnsureLookup()
    {
        if (s_indexById != null) return;
        s_indexById = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        int sum = 0;
        for (int i = 0; i < AllEffects.Length; i++)
        {
            s_indexById[AllEffects[i].vfxId] = i;
            sum += Mathf.Max(1, AllEffects[i].gachaWeight);
        }
        s_totalWeight = Mathf.Max(1, sum);
    }

    public static int FindIndex(string vfxId)
    {
        if (string.IsNullOrEmpty(vfxId)) return -1;
        EnsureLookup();
        return s_indexById.TryGetValue(vfxId, out int idx) ? idx : -1;
    }

    public static FishingRodVfxSpec Get(string vfxId)
    {
        int idx = FindIndex(vfxId);
        return idx >= 0 ? AllEffects[idx] : null;
    }

    /// <summary>คำนวณเปอร์เซ็นต์โอกาสออกของแต่ละระดับ (สำหรับแสดงในหน้า [?] Tooltip และ Modal)</summary>
    public static float GetTierRatePercent(int tier)
    {
        EnsureLookup();
        int sum = 0;
        for (int i = 0; i < AllEffects.Length; i++)
        {
            if (AllEffects[i].recommendedTier == tier)
                sum += Mathf.Max(1, AllEffects[i].gachaWeight);
        }
        return (sum * 100f) / s_totalWeight;
    }

    /// <summary>แปลงรหัสเอฟเฟคเป็น byte สำหรับซิงก์ผ่าน Photon Fusion (0 = ใช้ค่าเริ่มต้น, 1..50 = index+1)</summary>
    public static byte ToNetworkIndex(string vfxId)
    {
        int idx = FindIndex(vfxId);
        return idx >= 0 && idx < 254 ? (byte)(idx + 1) : (byte)0;
    }

    public static FishingRodVfxSpec FromNetworkIndex(byte netIdx)
    {
        if (netIdx == 0) return null;
        int idx = netIdx - 1;
        return idx >= 0 && idx < AllEffects.Length ? AllEffects[idx] : null;
    }

    /// <summary>เงินคืนเมื่อสุ่มได้เอฟเฟคซ้ำ ("เกลือ" — คืนเงินน้อยกว่าค่าสุ่ม 3,000 G ตามความตั้งใจกาชา)</summary>
    public static int GetDuplicateRefundGold(int tier)
    {
        return tier switch
        {
            4 => 3500,
            3 => 1400,
            2 => 650,
            1 => 300,
            _ => 150
        };
    }

    public static FishRarity ToDisplayRarity(int tier)
    {
        return tier switch
        {
            4 => FishRarity.Mystic,
            3 => FishRarity.Legendary,
            2 => FishRarity.Epic,
            1 => FishRarity.Rare,
            _ => FishRarity.Common
        };
    }

    public static string GetTierDisplayName(int tier) => tier switch
    {
        4 => GameLocalization.T("Tier 5 • MYSTIC", "ระดับ 5 • ลึกลับ"),
        3 => GameLocalization.T("Tier 4 • MYTHIC", "ระดับ 4 • มหาตำนาน"),
        2 => GameLocalization.T("Tier 3 • EPIC", "ระดับ 3 • มหากาพย์"),
        1 => GameLocalization.T("Tier 2 • RARE", "ระดับ 2 • หายาก"),
        _ => GameLocalization.T("Tier 1 • COMMON", "ระดับ 1 • ทั่วไป")
    };

    /// <summary>
    /// สุ่มกาชาเอฟเฟค 1 ครั้ง (รองรับ Pity 20 Epic+ และ 50 Mythic/Mystic; เกลือออกบ่อยขึ้นแต่ยังมีโอกาสออกระดับสูง & ลึกลับจริง!)
    /// </summary>
    public static FishingRodVfxSpec RollSingle(
        System.Random rng,
        int currentEpicPity,
        int currentLegendPity,
        Func<string, bool> isOwnedFn,
        out bool triggeredPity)
    {
        EnsureLookup();
        rng ??= new System.Random();
        triggeredPity = false;

        int forcedMinTier = -1;
        if (currentLegendPity + 1 >= LegendaryPityThreshold)
        {
            forcedMinTier = 3;
            triggeredPity = true;
        }
        else if (currentEpicPity + 1 >= EpicPlusPityThreshold)
        {
            forcedMinTier = 2;
            triggeredPity = true;
        }

        int rolledTier;
        if (forcedMinTier == 3)
        {
            // การันตีครบ 50 ครั้ง: 82% Mythic (T4) / 18% Mystic (T5 ลึกลับ!)
            rolledTier = rng.NextDouble() < 0.18 ? 4 : 3;
        }
        else if (forcedMinTier == 2)
        {
            // การันตีครบ 20 ครั้ง: 84% Epic / 13% Mythic / 3% Mystic
            double p = rng.NextDouble();
            rolledTier = p < 0.03 ? 4 : (p < 0.16 ? 3 : 2);
        }
        else
        {
            double r = rng.NextDouble() * s_totalWeight;
            double acc = 0.0;
            FishingRodVfxSpec picked = AllEffects[0];
            for (int i = 0; i < AllEffects.Length; i++)
            {
                acc += AllEffects[i].gachaWeight;
                if (r <= acc)
                {
                    picked = AllEffects[i];
                    break;
                }
            }
            rolledTier = picked.recommendedTier;
        }

        // สุ่มแบบตรงไปตรงมาภายในระดับที่สุ่มได้ (ลดซ้ำเพียงเล็กน้อย 15% เพื่อยังมีความเกลือและลุ้นได้ซ้ำตามกาชาจริง!)
        var tierAll = new List<FishingRodVfxSpec>(16);
        var tierUnowned = new List<FishingRodVfxSpec>(16);
        for (int i = 0; i < AllEffects.Length; i++)
        {
            var e = AllEffects[i];
            if (e.recommendedTier != rolledTier) continue;
            tierAll.Add(e);
            if (isOwnedFn == null || !isOwnedFn(e.vfxId))
                tierUnowned.Add(e);
        }

        if (tierUnowned.Count > 0 && (tierAll.Count == tierUnowned.Count || rng.NextDouble() < 0.15))
            return tierUnowned[rng.Next(tierUnowned.Count)];

        return tierAll.Count > 0 ? tierAll[rng.Next(tierAll.Count)] : AllEffects[0];
    }
}
