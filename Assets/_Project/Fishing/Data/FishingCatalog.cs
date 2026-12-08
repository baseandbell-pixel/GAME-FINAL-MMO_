using System;
using System.Collections.Generic;
using UnityEngine;

public enum FishRarity
{
    Common = 0,
    Uncommon = 1,
    Rare = 2,
    Epic = 3,
    Legendary = 4,
    Mystic = 5
}

public enum FishingZoneKind
{
    Lake = 0,   // 2_Water_River_Moat_Lake (บ่อ/ทะเลสาบปราสาท)
    Swamp = 1,  // 2_Water_Swamp_Pools (บึงหนองน้ำพิษ)
    Coast = 2,  // แม่น้ำ/ชายฝั่งรอบนอก
    Deep = 3    // น้ำลึกกลางทะเลสาบ (>14m จากฝั่ง)
}

public enum FishingTimeOfDay
{
    Day = 0,
    Dusk = 1,
    Night = 2
}

public enum FishingWeatherKind
{
    Clear = 0,
    Rain = 1
}

public enum FishEnvironmentPreference
{
    Any = 0,
    NightOnly = 1,
    RainPreferred = 2,
    NightOrRain = 3
}

[Serializable]
public sealed class FishSpeciesDef
{
    public string fishId;
    public string nameEn;
    public string nameTh;
    public string descEn;
    public string descTh;
    public FishRarity rarity;
    public FishingZoneKind primaryZone;
    public bool appearsInAnyZone;
    public FishEnvironmentPreference envPreference;
    public float minWeightKg;
    public float maxWeightKg;
    public int basePriceGold;
    public float pricePerKgGold;
    [Range(0.25f, 2.2f)] public float wildness;     // ความพยศ: กำหนดความเร็ว/แรงกระชากในมินิเกม
    [Range(0.5f, 1.5f)] public float baseWeightOdds; // น้ำหนักพื้นฐานในตารางสุ่มปลา
    public string prefabAssetPath;
    public Color badgeColor;
}

[Serializable]
public sealed class FishingRodSpec
{
    public int tier;
    public string rodId;
    public string nameEn;
    public string nameTh;
    public string descEn;
    public string descTh;
    public int buyCostGold;
    public float maxCastDistance;
    public float rareLuckBonus;      // +0.00 .. +0.60 เพิ่มน้ำหนักสุ่มปลา Rare+
    public float fishCalmFactor;     // ลดความเร็วปลาในมินิเกม (1.0 -> 0.72)
    public float waitReductionRatio; // ลดเวลารอ (0.0 -> 0.25)
}

[Serializable]
public sealed class FishingReelSpec
{
    public int tier;
    public string reelId;
    public string nameEn;
    public string nameTh;
    public string descEn;
    public string descTh;
    public int buyCostGold;
    public float reelSpeedBonus;     // เพิ่มความเร็วหลอด Catch (1.0 -> 1.55)
    public float maxTensionCapacity; // ขีดจำกัดแรงตึงสาย (1.0 -> 1.55)
    public float trackerHeightScale; // ขยายขนาดแถบเลี้ยงปลา (1.0 -> 1.28)
}

[Serializable]
public sealed class FishingBaitSpec
{
    public string baitId;
    public string nameEn;
    public string nameTh;
    public string descEn;
    public string descTh;
    public int buyCostPer5;
    public float waitSpeedBonus;     // ลดเวลารอ (0.20 .. 0.42)
    public float rarityLuckBonus;    // เพิ่มโอกาสปลา Rare/Epic/Legendary
    public bool luresNightFish;
    public FishRarity? targetBiasRarity;
}

/// <summary>
/// ฐานข้อมูลปลา 20 สายพันธุ์ (ตรงกับพรีแฟบจริงใน Assets/Fish/), คันเบ็ด 4 ระดับ, รอก 4 ระดับ, เหยื่อ 3 ชนิด
/// พร้อมระบบคำนวณตารางสุ่มปลาตามโซนน้ำ/เวลา/สภาพอากาศ/เบ็ด/เหยื่อ และสูตรคำนวณน้ำหนัก+ราคา
/// </summary>
public static class FishingCatalog
{
    public static readonly FishSpeciesDef[] AllFish =
    {
        // ---- COMMON (4) ----
        new FishSpeciesDef
        {
            fishId = "fish_clown", nameEn = "Coral Clownfish", nameTh = "ปลานีโม่ปะการัง",
            descEn = "Vibrant little reef swimmer common near castle shores.",
            descTh = "ปลาสีส้มสดใส พบได้ทั่วไปตามริมฝั่งทะเลสาบ",
            rarity = FishRarity.Common, primaryZone = FishingZoneKind.Lake, appearsInAnyZone = true,
            envPreference = FishEnvironmentPreference.Any, minWeightKg = 0.25f, maxWeightKg = 1.15f,
            basePriceGold = 7, pricePerKgGold = 5f, wildness = 0.45f, baseWeightOdds = 1.30f,
            prefabAssetPath = "Assets/Fish/Comon/Clown Fish/Clown Fish.prefab",
            badgeColor = new Color(0.86f, 0.88f, 0.90f, 1f)
        },
        new FishSpeciesDef
        {
            fishId = "fish_krensel", nameEn = "Krensel Darter", nameTh = "ปลาเครนเซลหลังลาย",
            descEn = "Agile freshwater darter that nibbles enthusiastically on worms.",
            descTh = "ปลาน้ำจืดปราดเปรียว ชอบงับเหยื่อไส้เดือนตามริมบึง",
            rarity = FishRarity.Common, primaryZone = FishingZoneKind.Coast, appearsInAnyZone = true,
            envPreference = FishEnvironmentPreference.Any, minWeightKg = 0.40f, maxWeightKg = 1.80f,
            basePriceGold = 8, pricePerKgGold = 5f, wildness = 0.50f, baseWeightOdds = 1.25f,
            prefabAssetPath = "Assets/Fish/Comon/Krensel Fish/Krensel Fish.prefab",
            badgeColor = new Color(0.86f, 0.88f, 0.90f, 1f)
        },
        new FishSpeciesDef
        {
            fishId = "fish_mandarin", nameEn = "Azure Mandarinfish", nameTh = "ปลาแมนดารินลายคราม",
            descEn = "Psychedelic blue-patterned fish prized by town merchants.",
            descTh = "ปลาลวดลายสีฟ้าครามสวยงาม นิยมนำไปทำเครื่องประดับ",
            rarity = FishRarity.Common, primaryZone = FishingZoneKind.Lake, appearsInAnyZone = true,
            envPreference = FishEnvironmentPreference.Any, minWeightKg = 0.20f, maxWeightKg = 0.95f,
            basePriceGold = 9, pricePerKgGold = 7f, wildness = 0.48f, baseWeightOdds = 1.20f,
            prefabAssetPath = "Assets/Fish/Comon/Mandarin Fish/fish.prefab",
            badgeColor = new Color(0.86f, 0.88f, 0.90f, 1f)
        },
        new FishSpeciesDef
        {
            fishId = "fish_puffer", nameEn = "Spiny Pufferfish", nameTh = "ปลาปักเป้าหนาม",
            descEn = "Puffs up when hooked, tugging gently but steadily.",
            descTh = "พองตัวกลมเวลาติดเบ็ด แรงดึงสม่ำเสมอไม่พยศมาก",
            rarity = FishRarity.Common, primaryZone = FishingZoneKind.Swamp, appearsInAnyZone = true,
            envPreference = FishEnvironmentPreference.Any, minWeightKg = 0.35f, maxWeightKg = 1.65f,
            basePriceGold = 10, pricePerKgGold = 6f, wildness = 0.55f, baseWeightOdds = 1.18f,
            prefabAssetPath = "Assets/Fish/Comon/SmallPuffer Fish/fish.prefab",
            badgeColor = new Color(0.86f, 0.88f, 0.90f, 1f)
        },

        // ---- UNCOMMON (4) ----
        new FishSpeciesDef
        {
            fishId = "fish_koi", nameEn = "Imperial Koi", nameTh = "ปลาคาร์ฟจักรพรรดิ",
            descEn = "Graceful golden-patterned carp thriving in calm moat waters.",
            descTh = "ปลาคาร์ฟมงคลสีทองขาว ชอบว่ายวนใกล้น้ำพุและบึงหลวง",
            rarity = FishRarity.Uncommon, primaryZone = FishingZoneKind.Lake, appearsInAnyZone = true,
            envPreference = FishEnvironmentPreference.Any, minWeightKg = 1.40f, maxWeightKg = 5.60f,
            basePriceGold = 16, pricePerKgGold = 5.5f, wildness = 0.72f, baseWeightOdds = 1.15f,
            prefabAssetPath = "Assets/Fish/Uncommon/Koi Fish/koi_fish.prefab",
            badgeColor = new Color(0.32f, 0.90f, 0.54f, 1f)
        },
        new FishSpeciesDef
        {
            fishId = "fish_silver", nameEn = "Silver Carp", nameTh = "ปลาตะเพียนเงิน",
            descEn = "Sleek silver swimmer that darts sideways during reeling.",
            descTh = "ปลาเกล็ดเงินวาว ชอบพุ่งสลับทิศเวลาเย่อสาย",
            rarity = FishRarity.Uncommon, primaryZone = FishingZoneKind.Coast, appearsInAnyZone = true,
            envPreference = FishEnvironmentPreference.Any, minWeightKg = 1.80f, maxWeightKg = 7.40f,
            basePriceGold = 15, pricePerKgGold = 5.0f, wildness = 0.78f, baseWeightOdds = 1.12f,
            prefabAssetPath = "Assets/Fish/Uncommon/Silver Fish/tolstolobik.prefab",
            badgeColor = new Color(0.32f, 0.90f, 0.54f, 1f)
        },
        new FishSpeciesDef
        {
            fishId = "fish_thanos", nameEn = "Amethyst Titanfin", nameTh = "ปลาธานอสครีบม่วง",
            descEn = "Heavy-jawed purple predator drawn to twilight waters and lake reeds.",
            descTh = "ปลากินเนื้อสีม่วงคางแกร่ง มักโผล่ชุกชุมยามโพล้เพล้และริมฝั่งทะเลสาบ",
            rarity = FishRarity.Uncommon, primaryZone = FishingZoneKind.Swamp, appearsInAnyZone = true,
            envPreference = FishEnvironmentPreference.RainPreferred, minWeightKg = 2.10f, maxWeightKg = 8.50f,
            basePriceGold = 18, pricePerKgGold = 5.5f, wildness = 0.85f, baseWeightOdds = 1.10f,
            prefabAssetPath = "Assets/Fish/Uncommon/Thanos Fish/ThanosFish.prefab",
            badgeColor = new Color(0.32f, 0.90f, 0.54f, 1f)
        },
        new FishSpeciesDef
        {
            fishId = "fish_tilapia", nameEn = "Banded Tilapia", nameTh = "ปลาหมอสีลายเสือ",
            descEn = "Striped marsh fish that hides among submerged roots.",
            descTh = "ปลาลายขวางประจำหนองน้ำ ชอบซุ่มตามโขดหินใต้น้ำ",
            rarity = FishRarity.Uncommon, primaryZone = FishingZoneKind.Swamp, appearsInAnyZone = true,
            envPreference = FishEnvironmentPreference.Any, minWeightKg = 1.10f, maxWeightKg = 4.20f,
            basePriceGold = 15, pricePerKgGold = 5.5f, wildness = 0.75f, baseWeightOdds = 1.12f,
            prefabAssetPath = "Assets/Fish/Uncommon/Tillapia Buttikoferi Fish/Tillapia_buttikoferi1.prefab",
            badgeColor = new Color(0.32f, 0.90f, 0.54f, 1f)
        },

        // ---- RARE (4) ----
        new FishSpeciesDef
        {
            fishId = "fish_angler", nameEn = "Lantern Anglerfish", nameTh = "ปลาแองเกลอร์โคมไฟ",
            descEn = "Bioluminescent stalker emerging only under dusk or night waters.",
            descTh = "ปลามีไฟล่อเหยื่อบนหัว มักออกมาล่าเฉพาะช่วงค่ำและกลางคืน",
            rarity = FishRarity.Rare, primaryZone = FishingZoneKind.Deep, appearsInAnyZone = false,
            envPreference = FishEnvironmentPreference.NightOnly, minWeightKg = 3.20f, maxWeightKg = 11.8f,
            basePriceGold = 34, pricePerKgGold = 7.0f, wildness = 1.08f, baseWeightOdds = 1.15f,
            prefabAssetPath = "Assets/Fish/Rare/AnglerFish/AnglerFish.prefab",
            badgeColor = new Color(0.26f, 0.72f, 1.00f, 1f)
        },
        new FishSpeciesDef
        {
            fishId = "fish_batuhan", nameEn = "Crimson Ridgefin", nameTh = "ปลากระโดงแดงโบราณ",
            descEn = "Thick-scaled river relic that thrashes violently near the surface.",
            descTh = "ปลาโบราณเกล็ดหนา แรงสะบัดรุนแรงเมื่อใกล้เข้าฝั่ง",
            rarity = FishRarity.Rare, primaryZone = FishingZoneKind.Lake, appearsInAnyZone = true,
            envPreference = FishEnvironmentPreference.Any, minWeightKg = 4.00f, maxWeightKg = 14.5f,
            basePriceGold = 32, pricePerKgGold = 6.5f, wildness = 1.04f, baseWeightOdds = 1.05f,
            prefabAssetPath = "Assets/Fish/Rare/BatuhanFish/FishSketchfab.prefab",
            badgeColor = new Color(0.26f, 0.72f, 1.00f, 1f)
        },
        new FishSpeciesDef
        {
            fishId = "fish_jelly", nameEn = "Moonveil Jellyfish", nameTh = "แมงกะพรุนแสงจันทร์",
            descEn = "Translucent drifting medusa pulsing softly in rainy or moonlit pools.",
            descTh = "แมงกะพรุนเรืองแสงโปร่งใส ชอบลอยขึ้นผิวน้ำตอนกลางคืนหรือฝนตก",
            rarity = FishRarity.Rare, primaryZone = FishingZoneKind.Swamp, appearsInAnyZone = true,
            envPreference = FishEnvironmentPreference.NightOrRain, minWeightKg = 0.80f, maxWeightKg = 3.90f,
            basePriceGold = 36, pricePerKgGold = 9.0f, wildness = 0.96f, baseWeightOdds = 1.08f,
            prefabAssetPath = "Assets/Fish/Rare/JellyFish/JellyFish.prefab",
            badgeColor = new Color(0.26f, 0.72f, 1.00f, 1f)
        },
        new FishSpeciesDef
        {
            fishId = "fish_tuna", nameEn = "Stormcrest Bluefin", nameTh = "ปลาทูน่าครีบน้ำเงิน",
            descEn = "High-speed coastal predator patrolling headlands and open water.",
            descTh = "นักล่าความเร็วสูงแห่งชายฝั่งและน่านน้ำเปิด ต้องเลี้ยงแรงตึงสายเอ็นให้ดี!",
            rarity = FishRarity.Rare, primaryZone = FishingZoneKind.Coast, appearsInAnyZone = true,
            envPreference = FishEnvironmentPreference.Any, minWeightKg = 12.0f, maxWeightKg = 48.0f,
            basePriceGold = 38, pricePerKgGold = 2.6f, wildness = 1.15f, baseWeightOdds = 1.12f,
            prefabAssetPath = "Assets/Fish/Rare/Tuna/TunaFish.prefab",
            badgeColor = new Color(0.26f, 0.72f, 1.00f, 1f)
        },

        // ---- EPIC (4) ----
        new FishSpeciesDef
        {
            fishId = "fish_alien", nameEn = "Void-Touched Tentafish", nameTh = "ปลาอาร์เคนหนวดเรืองแสง",
            descEn = "Otherworldly pelagic specimen infused with astral rift energy.",
            descTh = "สัตว์น้ำลึกลับจากรอยแยกมิติ ผิวเรืองแสงและดีดตัวเร็วมาก",
            rarity = FishRarity.Epic, primaryZone = FishingZoneKind.Deep, appearsInAnyZone = false,
            envPreference = FishEnvironmentPreference.NightOrRain, minWeightKg = 5.5f, maxWeightKg = 18.0f,
            basePriceGold = 72, pricePerKgGold = 8.0f, wildness = 1.42f, baseWeightOdds = 1.05f,
            prefabAssetPath = "Assets/Fish/Epic/AlienSmallFish/Alien fish.prefab",
            badgeColor = new Color(0.76f, 0.34f, 1.00f, 1f)
        },
        new FishSpeciesDef
        {
            fishId = "fish_anglermonster", nameEn = "Abyssal Fang Angler", nameTh = "ปีศาจแองเกลอร์ห้วงลึก",
            descEn = "Ferocious giant angler whose jaws snap violently during surges.",
            descTh = "แองเกลอร์ยักษ์เขี้ยวโง้ง กระชากสายรุนแรงในทุกจังหวะพุ่งหนี",
            rarity = FishRarity.Epic, primaryZone = FishingZoneKind.Swamp, appearsInAnyZone = true,
            envPreference = FishEnvironmentPreference.Any, minWeightKg = 16.0f, maxWeightKg = 52.0f,
            basePriceGold = 78, pricePerKgGold = 3.5f, wildness = 1.48f, baseWeightOdds = 1.00f,
            prefabAssetPath = "Assets/Fish/Epic/AnglerMonster/AnglerFishMonster.prefab",
            badgeColor = new Color(0.76f, 0.34f, 1.00f, 1f)
        },
        new FishSpeciesDef
        {
            fishId = "fish_octopus", nameEn = "Blue-Ringed Krakenling", nameTh = "หมึกยักษ์วงแหวนคราม",
            descEn = "Cunning eight-armed hunter that anchors to the lakebed.",
            descTh = "ปลาหมึกแสนรู้ที่ใช้หนวดยึดก้นบ่อ ต้องเย่อดึงจังหวะ QTE ให้แม่น",
            rarity = FishRarity.Epic, primaryZone = FishingZoneKind.Lake, appearsInAnyZone = true,
            envPreference = FishEnvironmentPreference.Any, minWeightKg = 6.0f, maxWeightKg = 24.0f,
            basePriceGold = 68, pricePerKgGold = 6.0f, wildness = 1.38f, baseWeightOdds = 1.02f,
            prefabAssetPath = "Assets/Fish/Epic/Octopus/Octopus.prefab",
            badgeColor = new Color(0.76f, 0.34f, 1.00f, 1f)
        },
        new FishSpeciesDef
        {
            fishId = "fish_starfish", nameEn = "Dread Starfish", nameTh = "ปลาดาวอสูรหนาม",
            descEn = "Armored coastal predator washed onto rocky shores during rainstorms.",
            descTh = "ปลาดาวอสูรเกราะหนามเฉพาะโซนชายฝั่ง มักโผล่ริมโขดหินช่วงฝนตก",
            rarity = FishRarity.Epic, primaryZone = FishingZoneKind.Coast, appearsInAnyZone = false,
            envPreference = FishEnvironmentPreference.RainPreferred, minWeightKg = 4.5f, maxWeightKg = 16.5f,
            basePriceGold = 78, pricePerKgGold = 8.0f, wildness = 1.35f, baseWeightOdds = 1.15f,
            prefabAssetPath = "Assets/Fish/Epic/StarFish/StarFishMonster.prefab",
            badgeColor = new Color(0.76f, 0.34f, 1.00f, 1f)
        },

        // ---- LEGENDARY (4) ----
        new FishSpeciesDef
        {
            fishId = "fish_bloop", nameEn = "Abyssal Bloop Spawn", nameTh = "อสุรกายบลู๊ปแห่งห้วงน้ำ",
            descEn = "Legendary deep-trench terror whose roar ripples across the entire pond.",
            descTh = "ตำนานสัตว์ประหลาดแห่งร่องน้ำลึก เสียงคำรามสะเทือนผิวน้ำทั้งบ่อ!",
            rarity = FishRarity.Legendary, primaryZone = FishingZoneKind.Deep, appearsInAnyZone = false,
            envPreference = FishEnvironmentPreference.NightOrRain, minWeightKg = 45.0f, maxWeightKg = 135.0f,
            basePriceGold = 175, pricePerKgGold = 2.2f, wildness = 1.78f, baseWeightOdds = 1.00f,
            prefabAssetPath = "Assets/Fish/Legendary/BloopKid/bloopKid.prefab",
            badgeColor = new Color(1.00f, 0.76f, 0.16f, 1f)
        },
        new FishSpeciesDef
        {
            fishId = "fish_leviathan", nameEn = "Emerald Leviathan", nameTh = "พญามังกรน้ำมรกต",
            descEn = "Ancient emerald sea serpent revered as the sovereign of the Citadel Moat.",
            descTh = "จ้าวสมุทรมรกตในตำนาน แรงเย่อมหาศาล ต้องใช้รอกระดับสูงถึงจะเอาอยู่!",
            rarity = FishRarity.Legendary, primaryZone = FishingZoneKind.Lake, appearsInAnyZone = true,
            envPreference = FishEnvironmentPreference.Any, minWeightKg = 55.0f, maxWeightKg = 165.0f,
            basePriceGold = 195, pricePerKgGold = 2.0f, wildness = 1.85f, baseWeightOdds = 1.05f,
            prefabAssetPath = "Assets/Fish/Legendary/EmeraldLeviathan/EmeraldLeviathan.prefab",
            badgeColor = new Color(1.00f, 0.76f, 0.16f, 1f)
        },
        new FishSpeciesDef
        {
            fishId = "fish_jj", nameEn = "Astral Void-Fin", nameTh = "มัจฉาเอกภพเรืองแสง",
            descEn = "Celestial cosmic fish that only surfaces beneath starry night skies.",
            descTh = "ปลาลึกลับจากฟากฟ้าจะปรากฏตัวเฉพาะค่ำคืนอันเงียบสงัดเท่านั้น",
            rarity = FishRarity.Legendary, primaryZone = FishingZoneKind.Deep, appearsInAnyZone = true,
            envPreference = FishEnvironmentPreference.NightOnly, minWeightKg = 28.0f, maxWeightKg = 88.0f,
            basePriceGold = 188, pricePerKgGold = 3.0f, wildness = 1.75f, baseWeightOdds = 1.00f,
            prefabAssetPath = "Assets/Fish/Legendary/JJFish/JJFish.prefab",
            badgeColor = new Color(1.00f, 0.76f, 0.16f, 1f)
        },
        new FishSpeciesDef
        {
            fishId = "fish_reaper", nameEn = "Abyssal Reaper Leviathan", nameTh = "ยมทูตทะเลคลั่ง",
            descEn = "The ultimate apex predator of the Swamp & Deep waters — unforgiving and priceless!",
            descTh = "ราชันย์นักล่าแห่งหนองน้ำและห้วงลึก ความพยศขั้นสุดยอดและราคาสูงที่สุดในเกม!",
            rarity = FishRarity.Legendary, primaryZone = FishingZoneKind.Swamp, appearsInAnyZone = true,
            envPreference = FishEnvironmentPreference.Any, minWeightKg = 68.0f, maxWeightKg = 210.0f,
            basePriceGold = 220, pricePerKgGold = 1.8f, wildness = 1.95f, baseWeightOdds = 0.92f,
            prefabAssetPath = "Assets/Fish/Legendary/Reaper/Reaper.prefab",
            badgeColor = new Color(1.00f, 0.76f, 0.16f, 1f)
        },

        // ---- MYSTIC EVENT EXCLUSIVE (1) ----
        new FishSpeciesDef
        {
            fishId = "fish_mystic_leviathan", nameEn = "Abyssal Mystic Sovereign", nameTh = "จ้าวมัจฉาลึกลับแห่งห้วงมิติ",
            descEn = "An ancient Mystic Leviathan that surfaces ONLY inside Uncle Kai's Event Ring (5 min active every 15 min). Cannot be auto-fished!",
            descTh = "พญามัจฉาระดับลึกลับ ปรากฏตัวเฉพาะในวงอีเว้นบ่อลุงไค (เปิด 5 นาที ทุก 15 นาที)! ตกยากและห้ามใช้ออโต้!",
            rarity = FishRarity.Mystic, primaryZone = FishingZoneKind.Lake, appearsInAnyZone = false,
            envPreference = FishEnvironmentPreference.Any, minWeightKg = 140.0f, maxWeightKg = 320.0f,
            basePriceGold = 450, pricePerKgGold = 1.5f, wildness = 1.95f, baseWeightOdds = 0.0f,
            prefabAssetPath = "Assets/Fish/Legendary/EmeraldLeviathan/EmeraldLeviathan.prefab",
            badgeColor = new Color(0.16f, 0.14f, 0.22f, 1f)
        }
    };

    public static readonly FishingRodSpec[] Rods =
    {
        new FishingRodSpec
        {
            tier = 0, rodId = "rod_bamboo",
            nameEn = "Apprentice Bamboo Rod", nameTh = "คันเบ็ดไม้ไผ่ฝึกหัด",
            descEn = "Light wooden rod for shoreline angling. Range 11m.",
            descTh = "คันเบ็ดไม้ไผ่สำหรับผู้เริ่มต้น เหวี่ยงไกล 11m",
            buyCostGold = 0, maxCastDistance = 11f, rareLuckBonus = 0.00f, fishCalmFactor = 1.00f, waitReductionRatio = 0.00f
        },
        new FishingRodSpec
        {
            tier = 1, rodId = "rod_carbon",
            nameEn = "Riverfront Oak & Steel Rod", nameTh = "คันเบ็ดไม้โอ๊คเสริมเหล็ก",
            descEn = "Range 13.5m • +12% Rare Luck • -7% Fish Speed • -8% Wait.",
            descTh = "เหวี่ยง 13.5m • โชคปลาหายาก +12% • ปลาช้าลง 7% • รอไวขึ้น 8%",
            buyCostGold = 1500, maxCastDistance = 13.5f, rareLuckBonus = 0.12f, fishCalmFactor = 0.93f, waitReductionRatio = 0.08f
        },
        new FishingRodSpec
        {
            tier = 2, rodId = "rod_abyssal",
            nameEn = "Abyssal Tide Rod", nameTh = "คันเบ็ดกระแสน้ำลึก",
            descEn = "Range 16.5m • +26% Rare+ Luck • -14% Fish Speed • -15% Wait.",
            descTh = "เหวี่ยง 16.5m (ถึงโซนน้ำลึก!) • โชคปลาหายาก +26% • ปลาช้าลง 14%",
            buyCostGold = 4500, maxCastDistance = 16.5f, rareLuckBonus = 0.26f, fishCalmFactor = 0.86f, waitReductionRatio = 0.15f
        },
        new FishingRodSpec
        {
            tier = 3, rodId = "rod_leviathan",
            nameEn = "Sovereign Leviathan Rod", nameTh = "คันเบ็ดจ้าวสมุทรจักรพรรดิ",
            descEn = "Range 19.5m • +42% Rare/Leg Luck • -21% Fish Speed • -22% Wait.",
            descTh = "เหวี่ยง 19.5m • โชคปลาตำนาน +42% • ปลาเชื่องลง 21% • รอไวขึ้น 22%",
            buyCostGold = 12000, maxCastDistance = 19.5f, rareLuckBonus = 0.42f, fishCalmFactor = 0.79f, waitReductionRatio = 0.22f
        },
        new FishingRodSpec
        {
            tier = 4, rodId = "rod_celestial",
            nameEn = "Celestial Starweaver Rod", nameTh = "คันเบ็ดทอแสงดาราจักร",
            descEn = "Range 22.5m • +58% Rare/Leg Luck • -28% Fish Speed • -28% Wait.",
            descTh = "เหวี่ยง 22.5m • โชคปลาหายาก +58% • ปลาเชื่องลง 28% • รอไวขึ้น 28%",
            buyCostGold = 28000, maxCastDistance = 22.5f, rareLuckBonus = 0.58f, fishCalmFactor = 0.72f, waitReductionRatio = 0.28f
        },
        new FishingRodSpec
        {
            tier = 5, rodId = "rod_mystic_sovereign",
            nameEn = "Mystic Abyssal Sovereign Rod", nameTh = "คันเบ็ดราชันย์ลึกลับนิรันดร์",
            descEn = "Range 26m • +78% Apex Luck • -35% Fish Speed • -34% Wait.",
            descTh = "เหวี่ยง 26m • โชคปลาสูงสุด +78% • ปลาเชื่องลง 35% • รอไวขึ้น 34%",
            buyCostGold = 55000, maxCastDistance = 26f, rareLuckBonus = 0.78f, fishCalmFactor = 0.65f, waitReductionRatio = 0.34f
        }
    };

    public static readonly FishingReelSpec[] Reels =
    {
        new FishingReelSpec
        {
            tier = 0, reelId = "reel_hemp",
            nameEn = "Hemp Braided Line", nameTh = "สายเอ็นป่านพื้นฐาน",
            descEn = "Standard reel speed & baseline line tension tolerance.",
            descTh = "รอกหมุนพื้นฐานและสายเอ็นรับแรงตึงมาตรฐาน",
            buyCostGold = 0, reelSpeedBonus = 1.00f, maxTensionCapacity = 1.00f, trackerHeightScale = 1.00f
        },
        new FishingReelSpec
        {
            tier = 1, reelId = "reel_mono",
            nameEn = "Tempered Mono Reel", nameTh = "รอกสปินนิ่งสายเอ็นชุบแข็ง",
            descEn = "+15% Reel Speed • +18% Tension Limit • +8% Tracker Bar Size.",
            descTh = "ดึงไว +15% • รับแรงตึง +18% • แถบเลี้ยงปลากว้างขึ้น +8%",
            buyCostGold = 1200, reelSpeedBonus = 1.15f, maxTensionCapacity = 1.18f, trackerHeightScale = 1.08f
        },
        new FishingReelSpec
        {
            tier = 2, reelId = "reel_titanium",
            nameEn = "Titanium Tidewinch", nameTh = "รอกไทเทเนียมทลายคลื่น",
            descEn = "+32% Reel Speed • +36% Tension Limit • +16% Tracker Bar Size.",
            descTh = "ดึงไว +32% • รับแรงตึง +36% • แถบเลี้ยงปลากว้างขึ้น +16%",
            buyCostGold = 4200, reelSpeedBonus = 1.32f, maxTensionCapacity = 1.36f, trackerHeightScale = 1.16f
        },
        new FishingReelSpec
        {
            tier = 3, reelId = "reel_mythril",
            nameEn = "Mythril Dragonwire Reel", nameTh = "รอกมิธริลเอ็นเกล็ดมังกร",
            descEn = "+52% Reel Speed • +58% Tension Limit • +26% Tracker Bar Size.",
            descTh = "ดึงไว +52% • รับแรงตึง +58% • แถบเลี้ยงปลากว้างขึ้น +26%",
            buyCostGold = 11500, reelSpeedBonus = 1.52f, maxTensionCapacity = 1.58f, trackerHeightScale = 1.26f
        }
    };

    public static readonly FishingBaitSpec[] Baits =
    {
        new FishingBaitSpec
        {
            baitId = "bait_worm",
            nameEn = "Plump Earthworm", nameTh = "เหยื่อไส้เดือนอ้วน",
            descEn = "-22% Wait Time • +8% Rare chance (x5 per pack).",
            descTh = "ลดเวลารอปลากิน 22% • เพิ่มโอกาสปลาหายากเล็กน้อย (5 ชิ้น/ชุด)",
            buyCostPer5 = 35, waitSpeedBonus = 0.22f, rarityLuckBonus = 0.08f, luresNightFish = false, targetBiasRarity = null
        },
        new FishingBaitSpec
        {
            baitId = "bait_glowfly",
            nameEn = "Glowfly Twilight Lure", nameTh = "เหยื่อหิ่งห้อยเรืองแสง",
            descEn = "-30% Wait • +22% Rare/Epic • Lures Night fish even at Dusk!",
            descTh = "ลดเวลารอ 30% • โชค Rare/Epic +22% • ล่อปลากลางคืนได้ตั้งแต่ช่วงโพล้เพล้!",
            buyCostPer5 = 95, waitSpeedBonus = 0.30f, rarityLuckBonus = 0.22f, luresNightFish = true, targetBiasRarity = FishRarity.Rare
        },
        new FishingBaitSpec
        {
            baitId = "bait_kraken",
            nameEn = "Royal Kraken Chum", nameTh = "เหยื่อหมักคราเคน",
            descEn = "-40% Wait • +42% Epic/Legendary Luck & lures Night fish at Dusk!",
            descTh = "ลดเวลารอ 40% • เพิ่มโอกาสปลาระดับ Epic/Legendary +42% • ล่อปลากลางคืนช่วงโพล้เพล้!",
            buyCostPer5 = 220, waitSpeedBonus = 0.40f, rarityLuckBonus = 0.42f, luresNightFish = true, targetBiasRarity = FishRarity.Legendary
        }
    };

    private static Dictionary<string, FishSpeciesDef> s_fishById;
    private static Dictionary<string, FishingBaitSpec> s_baitById;

    public static FishSpeciesDef GetFish(string fishId)
    {
        if (string.IsNullOrEmpty(fishId)) return null;
        if (s_fishById == null)
        {
            s_fishById = new Dictionary<string, FishSpeciesDef>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < AllFish.Length; i++)
                s_fishById[AllFish[i].fishId] = AllFish[i];
        }
        s_fishById.TryGetValue(fishId, out var def);
        return def;
    }

    public static FishingBaitSpec GetBait(string baitId)
    {
        if (string.IsNullOrEmpty(baitId)) return null;
        if (s_baitById == null)
        {
            s_baitById = new Dictionary<string, FishingBaitSpec>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < Baits.Length; i++)
                s_baitById[Baits[i].baitId] = Baits[i];
        }
        s_baitById.TryGetValue(baitId, out var spec);
        return spec;
    }

    public static int FindSpeciesIndex(string fishId)
    {
        if (string.IsNullOrEmpty(fishId)) return -1;
        for (int i = 0; i < AllFish.Length; i++)
        {
            if (string.Equals(AllFish[i].fishId, fishId, StringComparison.OrdinalIgnoreCase))
                return i;
        }
        return -1;
    }

    public static FishingRodSpec GetRod(int tier) => Rods[Mathf.Clamp(tier, 0, Rods.Length - 1)];
    public static FishingReelSpec GetReel(int tier) => Reels[Mathf.Clamp(tier, 0, Reels.Length - 1)];

    // ---- Angler Bounties, Fishpedia Milestones & Culinary Combat Buffs ----
    [Serializable]
    public sealed class FishingBountyDef
    {
        public string bountyId;
        public string titleEn;
        public string titleTh;
        public string requiredFishId = string.Empty; // เจาะจงสายพันธุ์ (ว่าง = ไม่จำกัดพันธุ์)
        public int requiredZoneKind = -1;            // -1 = ทุกโซน, 0..3 = ตรงกับ FishingZoneKind
        public FishRarity minRarity;
        public float minWeightKg;
        public int requiredCount;
        public int rewardGold;
        public int rewardExp;
        public string rewardBaitId;
        public int rewardBaitQty;
    }

    public sealed class FishpediaMilestoneSpec
    {
        public int requiredSpecies;
        public int rewardGold;
        public int rewardExp;
        public string rewardBaitId;
        public int rewardBaitQty;
    }

    public static readonly FishpediaMilestoneSpec[] Milestones =
    {
        new FishpediaMilestoneSpec { requiredSpecies = 5, rewardGold = 120, rewardExp = 120, rewardBaitId = "bait_worm", rewardBaitQty = 5 },
        new FishpediaMilestoneSpec { requiredSpecies = 10, rewardGold = 320, rewardExp = 280, rewardBaitId = "bait_glowfly", rewardBaitQty = 5 },
        new FishpediaMilestoneSpec { requiredSpecies = 15, rewardGold = 680, rewardExp = 550, rewardBaitId = "bait_kraken", rewardBaitQty = 5 },
        new FishpediaMilestoneSpec { requiredSpecies = 20, rewardGold = 1500, rewardExp = 1200, rewardBaitId = "bait_kraken", rewardBaitQty = 10 }
    };

    public static readonly FishingBountyDef[] AnglerBounties =
    {
        new FishingBountyDef { bountyId = "b_harvest", titleEn = "Wharf Supply: Deliver 3 Fish", titleTh = "เสบียงท่าเรือ: ส่งปลา 3 ตัว", minRarity = FishRarity.Common, minWeightKg = 0f, requiredCount = 3, rewardGold = 110, rewardExp = 75, rewardBaitId = "bait_worm", rewardBaitQty = 3 },
        new FishingBountyDef { bountyId = "b_swamp_marsh", titleEn = "Swamp Survey: 2x Swamp Zone Fish", titleTh = "สำรวจบึงกก: ปลาจากโซนหนองน้ำ 2 ตัว", requiredZoneKind = (int)FishingZoneKind.Swamp, minRarity = FishRarity.Common, minWeightKg = 0f, requiredCount = 2, rewardGold = 160, rewardExp = 110, rewardBaitId = "bait_worm", rewardBaitQty = 4 },
        new FishingBountyDef { bountyId = "b_uncommon", titleEn = "Fresh Catch: 2x Uncommon+ Fish", titleTh = "ปลาคัดเกรด: ปลาไม่ธรรมดาขึ้นไป 2 ตัว", minRarity = FishRarity.Uncommon, minWeightKg = 0f, requiredCount = 2, rewardGold = 180, rewardExp = 120, rewardBaitId = "bait_glowfly", rewardBaitQty = 3 },
        new FishingBountyDef { bountyId = "b_heavy", titleEn = "Big Catch: 1x Fish >= 8.0 kg", titleTh = "ปลาน้ำหนักใหญ่: หนัก >= 8.0 กก. 1 ตัว", minRarity = FishRarity.Common, minWeightKg = 8.0f, requiredCount = 1, rewardGold = 240, rewardExp = 160, rewardBaitId = "bait_glowfly", rewardBaitQty = 4 },
        new FishingBountyDef { bountyId = "b_deep_hunt", titleEn = "Abyssal Cast: 1x Deep Zone Fish", titleTh = "เย่อห้วงลึก: ปลาจากน้ำลึกกลางบ่อ 1 ตัว", requiredZoneKind = (int)FishingZoneKind.Deep, minRarity = FishRarity.Common, minWeightKg = 0f, requiredCount = 1, rewardGold = 290, rewardExp = 200, rewardBaitId = "bait_glowfly", rewardBaitQty = 5 },
        new FishingBountyDef { bountyId = "b_rare", titleEn = "Scholar's Study: 1x Rare+ Fish", titleTh = "งานวิจัยลุงไค: ปลาหายาก (Rare+) 1 ตัว", minRarity = FishRarity.Rare, minWeightKg = 0f, requiredCount = 1, rewardGold = 320, rewardExp = 220, rewardBaitId = "bait_kraken", rewardBaitQty = 2 },
        new FishingBountyDef { bountyId = "b_puffer_order", titleEn = "Alchemist Order: 1x Spiny Pufferfish", titleTh = "คำสั่งปรุงยา: ปลาปักเป้าหนาม 1 ตัว", requiredFishId = "fish_puffer", minRarity = FishRarity.Common, minWeightKg = 0f, requiredCount = 1, rewardGold = 210, rewardExp = 150, rewardBaitId = "bait_glowfly", rewardBaitQty = 4 },
        new FishingBountyDef { bountyId = "b_feast", titleEn = "Tavern Feast: 4x Lake Fish", titleTh = "งานเลี้ยงโรงเตี๊ยม: ปลาทะเลสาบ 4 ตัว", requiredZoneKind = (int)FishingZoneKind.Lake, minRarity = FishRarity.Common, minWeightKg = 0f, requiredCount = 4, rewardGold = 220, rewardExp = 140, rewardBaitId = "bait_glowfly", rewardBaitQty = 3 },
        new FishingBountyDef { bountyId = "b_apex", titleEn = "Apex Trophy: 1x Epic+ Beast", titleTh = "ล่าจ้าวบึง: ปลา Epic/Legendary 1 ตัว", minRarity = FishRarity.Epic, minWeightKg = 0f, requiredCount = 1, rewardGold = 650, rewardExp = 420, rewardBaitId = "bait_kraken", rewardBaitQty = 4 }
    };

    public static FishingBountyDef GetBountyForIndex(int completedCount)
    {
        int idx = ((completedCount % AnglerBounties.Length) + AnglerBounties.Length) % AnglerBounties.Length;
        return AnglerBounties[idx];
    }

    public static void GetFishMealStats(FishSpeciesDef def, float weightKg, out int healHp, out float restoreSta, out int attackBuffBonus, out float buffDurationSec)
    {
        int tier = def != null ? (int)def.rarity : 0;
        // สดจากกระเป๋า (Eat): แปรผันเล็กน้อยตามน้ำหนักปลา (kg) และสอดคล้องกับ Bento เสมอ
        int weightBonus = Mathf.RoundToInt(Mathf.Min(32f, weightKg * 1.1f));
        healHp = tier switch
        {
            (int)FishRarity.Mystic => 225 + weightBonus,
            (int)FishRarity.Legendary => 165 + weightBonus,
            (int)FishRarity.Epic => 120 + weightBonus,
            (int)FishRarity.Rare => 85 + weightBonus,
            (int)FishRarity.Uncommon => 55 + Mathf.RoundToInt(Mathf.Min(16f, weightKg * 0.9f)),
            _ => 38 + Mathf.RoundToInt(Mathf.Min(12f, weightKg * 0.8f))
        };
        restoreSta = tier switch
        {
            (int)FishRarity.Mystic => 135f,
            (int)FishRarity.Legendary => 105f,
            (int)FishRarity.Epic => 82f,
            (int)FishRarity.Rare => 62f,
            (int)FishRarity.Uncommon => 42f,
            _ => 32f
        };
        if (tier >= (int)FishRarity.Uncommon)
        {
            attackBuffBonus = tier switch
            {
                (int)FishRarity.Mystic => 22,
                (int)FishRarity.Legendary => 16,
                (int)FishRarity.Epic => 12,
                (int)FishRarity.Rare => 8,
                _ => 4
            };
            buffDurationSec = tier switch
            {
                (int)FishRarity.Mystic => 240f,
                (int)FishRarity.Legendary => 180f,
                (int)FishRarity.Epic => 150f,
                (int)FishRarity.Rare => 120f,
                _ => 60f
            };
        }
        else
        {
            attackBuffBonus = 0;
            buffDurationSec = 0f;
        }
    }

    /// <summary>ค่าพลังมาตรฐานของข้าวกล่องปลา (Bento) ที่ตรงกับ ItemRegistry fish_meal_* 100%</summary>
    public static void GetPackedBentoStats(FishRarity rarity, out int healHp, out float restoreSta, out int attackBuffBonus, out float buffDurationSec)
    {
        switch (rarity)
        {
            case FishRarity.Mystic:
                healHp = 240; restoreSta = 135f; attackBuffBonus = 22; buffDurationSec = 240f;
                break;
            case FishRarity.Legendary:
                healHp = 190; restoreSta = 110f; attackBuffBonus = 16; buffDurationSec = 180f;
                break;
            case FishRarity.Epic:
                healHp = 135; restoreSta = 85f; attackBuffBonus = 12; buffDurationSec = 150f;
                break;
            case FishRarity.Rare:
                healHp = 95; restoreSta = 65f; attackBuffBonus = 8; buffDurationSec = 120f;
                break;
            case FishRarity.Uncommon:
                healHp = 65; restoreSta = 45f; attackBuffBonus = 4; buffDurationSec = 60f;
                break;
            default:
                healHp = 45; restoreSta = 35f; attackBuffBonus = 0; buffDurationSec = 0f;
                break;
        }
    }

    public static bool TryGetRodTierByItemId(string itemId, out int tier)
    {
        if (!string.IsNullOrEmpty(itemId))
        {
            for (int i = 0; i < Rods.Length; i++)
            {
                if (string.Equals(Rods[i].rodId, itemId, StringComparison.OrdinalIgnoreCase))
                {
                    tier = Rods[i].tier;
                    return true;
                }
            }
        }
        tier = -1;
        return false;
    }

    public static Color GetRarityColor(FishRarity r) => r switch
    {
        FishRarity.Uncommon => new Color(0.32f, 0.90f, 0.54f, 1f),
        FishRarity.Rare => new Color(0.28f, 0.74f, 1.00f, 1f),
        FishRarity.Epic => new Color(0.76f, 0.34f, 1.00f, 1f),
        FishRarity.Legendary => new Color(1.00f, 0.78f, 0.16f, 1f),
        FishRarity.Mystic => new Color(0.14f, 0.14f, 0.20f, 1f),
        _ => new Color(0.86f, 0.88f, 0.90f, 1f)
    };

    public static string GetRarityLabel(FishRarity r) => r switch
    {
        FishRarity.Uncommon => GameLocalization.T("Uncommon", "ไม่ธรรมดา"),
        FishRarity.Rare => GameLocalization.T("Rare", "หายาก"),
        FishRarity.Epic => GameLocalization.T("Epic", "มหากาพย์"),
        FishRarity.Legendary => GameLocalization.T("Legendary", "ตำนาน"),
        FishRarity.Mystic => GameLocalization.T("Mystic", "ลึกลับ"),
        _ => GameLocalization.T("Common", "ทั่วไป")
    };

    public static string GetBentoItemIdForRarity(FishRarity r) => r switch
    {
        FishRarity.Uncommon => "fish_meal_uncommon",
        FishRarity.Rare => "fish_meal_rare",
        FishRarity.Epic => "fish_meal_epic",
        FishRarity.Legendary => "fish_meal_legendary",
        FishRarity.Mystic => "fish_meal_legendary",
        _ => "fish_meal_common"
    };

    public static string RollGoldenHotspotLootItemId(System.Random rng = null)
    {
        double u = rng != null ? rng.NextDouble() : NextUnityRandom01();
        if (u < 0.16) return "forge_catalyst";
        if (u < 0.34) return "reinforced_greatsword_oil";
        if (u < 0.65) return "stamina_elixir";
        return "health_potion";
    }

    public static string GetZoneLabel(FishingZoneKind z) => z switch
    {
        FishingZoneKind.Swamp => GameLocalization.T("Swamp Reeds", "บึงกก & ริมหนองน้ำ"),
        FishingZoneKind.Coast => GameLocalization.T("Lake Shoreline", "ขอบหาดทะเลสาบ"),
        FishingZoneKind.Deep => GameLocalization.T("Deep Lake Abyss", "น้ำลึกกลางทะเลสาบ"),
        _ => GameLocalization.T("Crescent Lake", "ทะเลสาบจันทร์เสี้ยว")
    };

    /// <summary>
    /// สุ่มปลาตามตารางโอกาสของโซนน้ำ, ช่วงเวลา, สภาพอากาศ, ระดับเบ็ด และเหยื่อ (Deterministic testable with System.Random)
    /// </summary>
    public static FishSpeciesDef RollFishForCast(
        FishingZoneKind zone,
        FishingTimeOfDay timeOfDay,
        FishingWeatherKind weather,
        int rodTier,
        string baitId,
        System.Random rng = null,
        float hotspotLuckBonus = 0f,
        FishingHotspotKind hotspotKind = FishingHotspotKind.School)
    {
        var rod = GetRod(rodTier);
        var bait = GetBait(baitId);
        float luck = rod.rareLuckBonus + (bait != null ? bait.rarityLuckBonus : 0f) + Mathf.Max(0f, hotspotLuckBonus);
        bool nightAttractor = (bait != null && bait.luresNightFish);
        bool allowNightNow = timeOfDay == FishingTimeOfDay.Night ||
                             hotspotKind == FishingHotspotKind.StormVortex ||
                             (nightAttractor && timeOfDay == FishingTimeOfDay.Dusk);

        float totalWeight = 0f;
        float[] weights = new float[AllFish.Length];

        for (int i = 0; i < AllFish.Length; i++)
        {
            var f = AllFish[i];
            if (f.rarity == FishRarity.Mystic || f.baseWeightOdds <= 0f)
            {
                weights[i] = 0f;
                continue;
            }
            // ปลาเฉพาะถิ่น (appearsInAnyZone == false เช่น ปลาห้วงลึก Deep) จะเกิดเฉพาะในโซนหลักของตัวเองเท่านั้น เพื่อให้เบ็ดระดับสูงมีคุณค่า!
            if (f.primaryZone != zone && !f.appearsInAnyZone)
            {
                weights[i] = 0f;
                continue;
            }

            // เงื่อนไขเวลา: ปลากลางคืนออกช่วงกลางคืน, วงพายุ หรือช่วงโพล้เพล้ถ้าใช้เหยื่อเรืองแสง (ไม่ออกกลางวัน)
            if (f.envPreference == FishEnvironmentPreference.NightOnly && !allowNightNow)
            {
                weights[i] = 0f;
                continue;
            }

            bool isKrakenBait = bait != null && string.Equals(bait.baitId, "bait_kraken", StringComparison.OrdinalIgnoreCase);
            float rarityBase = f.rarity switch
            {
                FishRarity.Common => isKrakenBait ? Mathf.Max(6f, 36f - luck * 28f) : Mathf.Max(22f, 54f - luck * 22f),
                FishRarity.Uncommon => isKrakenBait ? (24f + luck * 6f) : (27f + luck * 8f),
                FishRarity.Rare => 12.5f * (1f + luck * (isKrakenBait ? 1.55f : 1.15f)),
                FishRarity.Epic => 4.2f * (1f + luck * (isKrakenBait ? 1.95f : 1.55f)),
                FishRarity.Legendary => 1.15f * (1f + luck * (isKrakenBait ? 2.65f : 2.0f)) + (zone == FishingZoneKind.Deep ? 0.65f : 0f),
                _ => 20f
            };

            float zoneMult = f.primaryZone == zone ? 1.68f : (f.appearsInAnyZone ? 0.78f : 1.0f);
            float envMult = 1.0f;
            if (f.envPreference == FishEnvironmentPreference.NightOnly)
            {
                envMult = timeOfDay == FishingTimeOfDay.Night ? 1.75f : (hotspotKind == FishingHotspotKind.StormVortex ? 1.35f : 0.90f);
            }
            else if (f.envPreference == FishEnvironmentPreference.RainPreferred)
            {
                envMult = weather == FishingWeatherKind.Rain
                    ? (timeOfDay == FishingTimeOfDay.Dusk ? 1.80f : 1.55f)
                    : (timeOfDay == FishingTimeOfDay.Dusk ? 1.30f : 0.92f);
            }
            else if (f.envPreference == FishEnvironmentPreference.NightOrRain)
            {
                envMult = timeOfDay == FishingTimeOfDay.Night
                    ? 1.55f
                    : (weather == FishingWeatherKind.Rain ? 1.45f : (timeOfDay == FishingTimeOfDay.Dusk ? 1.20f : 0.72f));
            }

            if (bait != null && bait.targetBiasRarity.HasValue && f.rarity == bait.targetBiasRarity.Value)
                envMult *= 1.30f;

            float w = Mathf.Max(0.05f, rarityBase * zoneMult * envMult * f.baseWeightOdds);
            weights[i] = w;
            totalWeight += w;
        }

        if (totalWeight <= 0.001f) return AllFish[0];

        float roll = (rng != null ? (float)rng.NextDouble() : NextUnityRandom01()) * totalWeight;
        float acc = 0f;
        for (int i = 0; i < AllFish.Length; i++)
        {
            acc += weights[i];
            if (roll <= acc) return AllFish[i];
        }
        return AllFish[0];
    }

    public static void RollWeightAndValue(FishSpeciesDef fish, int rodTier, out float weightKg, out int sellGold, System.Random rng = null)
    {
        RollWeightAndValue(fish, rodTier, out weightKg, out sellGold, rng, null);
    }

    public static void RollWeightAndValue(FishSpeciesDef fish, int rodTier, out float weightKg, out int sellGold, System.Random rng, string baitId)
    {
        if (fish == null)
        {
            weightKg = 1f;
            sellGold = 15;
            return;
        }
        float u = rng != null ? (float)rng.NextDouble() : NextUnityRandom01();
        // เบ้เล็กน้อยให้โอกาสติดปลาใหญ่เพิ่มตามระดับเบ็ด + เหยื่อคราเคน/หิ่งห้อย
        float baitWeightBonus = string.Equals(baitId, "bait_kraken", StringComparison.OrdinalIgnoreCase)
            ? 0.30f
            : (string.Equals(baitId, "bait_glowfly", StringComparison.OrdinalIgnoreCase) ? 0.12f : 0f);
        float luckShift = Mathf.Clamp01(0.15f * rodTier + baitWeightBonus);
        float curved = Mathf.Lerp(u * u * 0.65f + u * 0.35f, Mathf.Pow(u, 0.70f), luckShift);
        weightKg = Mathf.Round(Mathf.Lerp(fish.minWeightKg, fish.maxWeightKg, Mathf.Clamp01(curved)) * 100f) / 100f;
        sellGold = Mathf.Max(5, Mathf.RoundToInt(fish.basePriceGold + weightKg * fish.pricePerKgGold));
    }

    /// <summary>
    /// คำนวณโอกาสดรอปอุปกรณ์/ไอเทมต่อสู้จากการตกปลา (ตั้งใจให้ต่ำและยากกว่าการตีมอน/เปิดหีบมาก เพราะเกมเพลย์หลักคือการตกปลา):
    ///  - ปลา Common กลางวันแบบเหวี่ยง/วัดปกติ ไม่มีสิทธิ์ดรอปไอเทมต่อสู้ (0%)
    ///  - หากผ่านเงื่อนไขยาก (Rare+ หรือ Golden Cast หรือ Perfect Hook หรืออยู่ใน Hotspot) มีโอกาสเพียง ~1.2%..5.5% เท่านั้น!
    /// </summary>
    public static float CalculateFishingCombatDropChance(
        FishSpeciesDef fish,
        int rodTier,
        bool wasGoldenCast,
        bool wasPerfectHook,
        bool wasInHotspot,
        FishingHotspotKind hotspotKind,
        float vfxDropMultiplier = 1f)
    {
        if (fish == null) return 0f;
        bool qualified = fish.rarity >= FishRarity.Uncommon || wasGoldenCast || wasPerfectHook || wasInHotspot;
        if (!qualified) return 0f;

        float chance = 0.012f; // ฐานต่ำกว่าการตีมอน (~30%) ถึง 25 เท่า!
        chance += fish.rarity switch
        {
            FishRarity.Legendary => 0.028f,
            FishRarity.Epic => 0.018f,
            FishRarity.Rare => 0.010f,
            FishRarity.Uncommon => 0.004f,
            _ => 0f
        };
        if (wasPerfectHook) chance += 0.006f;
        if (wasGoldenCast) chance += 0.005f;
        if (rodTier >= 2) chance += 0.003f * (rodTier - 1);
        if (wasInHotspot && hotspotKind == FishingHotspotKind.StormVortex) chance += 0.005f;

        float mult = Mathf.Clamp(vfxDropMultiplier, 1f, 3.5f);
        return Mathf.Clamp(chance * mult, 0.008f, 0.18f);
    }

    /// <summary>
    /// สุ่มดรอปอุปกรณ์/อาวุธ/ชุด/น้ำยาต่อสู้จริงจากคลัง ItemRegistry (น้อยและยากกว่าการฟาร์มมอนมาก; เอฟเฟคเบ็ดระดับสูงช่วยเพิ่มโอกาสเด่นชัด!)
    /// </summary>
    public static bool TryRollFishingCombatDropTier(
        FishSpeciesDef fish,
        FishingZoneKind zone,
        int rodTier,
        bool wasGoldenCast,
        bool wasPerfectHook,
        bool wasInHotspot,
        FishingHotspotKind hotspotKind,
        out ItemTier droppedTier,
        System.Random rng = null,
        float vfxDropMultiplier = 1f)
    {
        droppedTier = ItemTier.Normal;
        float dropChance = CalculateFishingCombatDropChance(fish, rodTier, wasGoldenCast, wasPerfectHook, wasInHotspot, hotspotKind, vfxDropMultiplier);
        if (dropChance <= 0f) return false;

        double rollTrigger = rng != null ? rng.NextDouble() : NextUnityRandom01();
        if (rollTrigger >= dropChance) return false;

        double tierRoll = rng != null ? rng.NextDouble() : NextUnityRandom01();
        bool peakCondition = fish != null && fish.rarity >= FishRarity.Epic && zone == FishingZoneKind.Deep && wasPerfectHook;
        float tierLuckShift = Mathf.Clamp((vfxDropMultiplier - 1f) * 0.45f, 0f, 1.0f);

        double legProb = (fish != null && fish.rarity == FishRarity.Legendary && wasPerfectHook && (zone == FishingZoneKind.Deep || (wasInHotspot && hotspotKind == FishingHotspotKind.StormVortex)))
            ? (0.015 + 0.012 * tierLuckShift)
            : (0.002 + 0.005 * tierLuckShift);
        double epicProb = (peakCondition ? 0.055 : (fish != null && fish.rarity >= FishRarity.Rare ? 0.025 : 0.012)) + 0.020 * tierLuckShift;
        double rareProb = ((fish != null && fish.rarity >= FishRarity.Rare) ? 0.20 : 0.13) + 0.06 * tierLuckShift;

        if (tierRoll < legProb)
            droppedTier = ItemTier.Legendary;
        else if (tierRoll < legProb + epicProb)
            droppedTier = ItemTier.Epic;
        else if (tierRoll < legProb + epicProb + rareProb)
            droppedTier = ItemTier.Rare;
        else
            droppedTier = ItemTier.Normal;

        return true;
    }

    public static ItemData RollFishingCombatDrop(
        FishSpeciesDef fish,
        FishingZoneKind zone,
        int rodTier,
        bool wasGoldenCast,
        bool wasPerfectHook,
        bool wasInHotspot,
        FishingHotspotKind hotspotKind,
        out ItemTier droppedTier,
        System.Random rng = null,
        float vfxDropMultiplier = 1f)
    {
        if (!TryRollFishingCombatDropTier(fish, zone, rodTier, wasGoldenCast, wasPerfectHook, wasInHotspot, hotspotKind, out droppedTier, rng, vfxDropMultiplier))
            return null;

        ItemData rolled = ItemRegistry.GetRandomItemOfTier(droppedTier, rng);
        if (rolled == null) return null;
        return ItemRegistry.ResolveClassMatchedReward(rolled);
    }

    /// <summary>ยกเลิกระบบดรอปตั๋วสุ่มจากปลา — ตู้กาชาเอฟเฟคใช้เงิน Gold เท่านั้น (3,000 G / 28,000 G)</summary>
    public static bool TryRollGachaTicketOnCatch(FishRarity rarity, System.Random rng = null)
    {
        return false;
    }

    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    private static float NextUnityRandom01() => UnityEngine.Random.value;
}
