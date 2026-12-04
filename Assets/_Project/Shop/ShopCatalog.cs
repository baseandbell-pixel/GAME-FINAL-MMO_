using System;
using System.Collections.Generic;
using UnityEngine;

public enum ShopCategory
{
    All = 0,
    Consumables = 1,
    NormalGear = 2,
    RareGear = 3
}

/// <summary>
/// รายการสินค้าที่วางจำหน่ายในร้านค้า NPC Merchant พร้อมราคาซื้อ เงื่อนไขเลเวล และคำอธิบายบทบาท
/// </summary>
[Serializable]
public sealed class ShopEntry
{
    public string itemId;
    public ShopCategory category;
    public int buyPrice;
    public int requiredLevel;
    public bool allowBulkBuy;
    public string shopNote;

    public ItemData ResolveItem() => string.IsNullOrEmpty(itemId) ? null : ItemRegistry.Get(itemId);
}

/// <summary>
/// ศูนย์กลางสมดุลราคาซื้อ–ขายคืนของระบบเศรษฐกิจ NPC Shop (Anti-Inflation &amp; Anti-Pay2Skip):
///   - วางขายเฉพาะ Consumables, Normal Gear (Lv.1+) และ Rare Gear (ปลดล็อก Lv.8+ ราคาสูงกว่าการฟาร์มเพื่อเป็นตัวกันดวงซวย)
///   - ห้ามวางขาย Epic และ Legendary เด็ดขาด (สงวนไว้สำหรับ Frontier Camps, Treasure Chests และ BossOgre เท่านั้น)
///   - ราคารับซื้อคืนอยู่ที่ ~30% ของมูลค่าฐาน (กัน Arbitrage 100%) + โบนัส +20% ของราคาฐานต่อระดับตีบวก (+N)
/// </summary>
public static class ShopCatalog
{
    // ส่วนต่างราคาขายคืนมาตรฐานเมื่อไอเทมยังไม่ได้ตีบวก (+0)
    public const float BaseSellRatio = 0.30f;
    // โบนัสมูลค่าขายคืนเพิ่มต่อ 1 ขั้นตีบวก (+20% ของราคาขายฐานต่อระดับ +1 เพื่อไม่ให้ขาดทุนหนักเวลาเปลี่ยนของเก่า)
    public const float SellBonusPerEnhancementLevel = 0.20f;

    private static readonly List<ShopEntry> s_entries = new List<ShopEntry>
    {
        // ============================================================
        // 1. CONSUMABLES (ตัวดูดเงินเฟ้อธรรมชาติที่เข้าถึงง่ายตั้งแต่ต้นเกม)
        // ============================================================
        new ShopEntry
        {
            itemId = "health_potion",
            category = ShopCategory.Consumables,
            buyPrice = 35,
            requiredLevel = 1,
            allowBulkBuy = true,
            shopNote = "Restore +50 HP instantly. Essential survival stock."
        },
        new ShopEntry
        {
            itemId = "stamina_elixir",
            category = ShopCategory.Consumables,
            buyPrice = 55,
            requiredLevel = 1,
            allowBulkBuy = true,
            shopNote = "Restore +60 Stamina for combos, blocks, and dodges."
        },
        new ShopEntry
        {
            itemId = "reinforced_greatsword_oil",
            category = ShopCategory.Consumables,
            buyPrice = 140,
            requiredLevel = 5,
            allowBulkBuy = true,
            shopNote = "+10 ATK for 60s. Great preparation before Frontier or Boss fights."
        },

        // ============================================================
        // 2. NORMAL GEAR (Lv.1+ ครบทุกช่องเกราะ 6 ช่อง + อาวุธทั้ง 2 สาย เพื่อให้เริ่มแต่งตัวจากตัวเปล่าได้ทันที!)
        // ============================================================
        new ShopEntry { itemId = "iron_sword", category = ShopCategory.NormalGear, buyPrice = 220, requiredLevel = 1, allowBulkBuy = false, shopNote = "[GreatSword Only] Starter Iron GreatSword (+5 ATK)." },
        new ShopEntry { itemId = "bronze_warblade", category = ShopCategory.NormalGear, buyPrice = 260, requiredLevel = 2, allowBulkBuy = false, shopNote = "[GreatSword Only] Heavy Bronze Warblade (+6 ATK, +2 HP)." },
        new ShopEntry { itemId = "wooden_buckler", category = ShopCategory.NormalGear, buyPrice = 170, requiredLevel = 1, allowBulkBuy = false, shopNote = "[GreatSword Only] Starter Shield (+5 HP, +3 STA, +1 DEF)." },
        new ShopEntry { itemId = "novice_helm", category = ShopCategory.NormalGear, buyPrice = 150, requiredLevel = 1, allowBulkBuy = false, shopNote = "[GreatSword Only] 3D Helmet (+4 HP, +1 DEF)." },
        new ShopEntry { itemId = "hunter_vest", category = ShopCategory.NormalGear, buyPrice = 190, requiredLevel = 1, allowBulkBuy = false, shopNote = "[GreatSword Only] 3D Chestplate (+6 HP, +1 DEF)." },
        new ShopEntry { itemId = "leather_bracers", category = ShopCategory.NormalGear, buyPrice = 140, requiredLevel = 1, allowBulkBuy = false, shopNote = "[GreatSword Only] 3D Gloves (+3 HP, +2 STA, +1 DEF)." },
        new ShopEntry { itemId = "scout_belt", category = ShopCategory.NormalGear, buyPrice = 140, requiredLevel = 1, allowBulkBuy = false, shopNote = "[GreatSword Only] 3D Belt (+4 HP, +2 STA)." },
        new ShopEntry { itemId = "leather_greaves", category = ShopCategory.NormalGear, buyPrice = 160, requiredLevel = 1, allowBulkBuy = false, shopNote = "[GreatSword Only] 3D Legguards (+4 HP, +3 STA, +0.10 SPD)." },
        new ShopEntry { itemId = "traveler_boots", category = ShopCategory.NormalGear, buyPrice = 145, requiredLevel = 1, allowBulkBuy = false, shopNote = "[GreatSword Only] 3D Boots (+3 HP, +2 STA, +0.12 SPD)." },

        new ShopEntry { itemId = "apprentice_arcane_staff", category = ShopCategory.NormalGear, buyPrice = 220, requiredLevel = 1, allowBulkBuy = false, shopNote = "[Mage Only] Starter Oak Staff (+5 ATK, +2 STA)." },
        new ShopEntry { itemId = "emerald_wand_staff", category = ShopCategory.NormalGear, buyPrice = 260, requiredLevel = 2, allowBulkBuy = false, shopNote = "[Mage Only] Emerald Nature Staff (+6 ATK, +4 STA)." },
        new ShopEntry { itemId = "acolyte_helm", category = ShopCategory.NormalGear, buyPrice = 150, requiredLevel = 1, allowBulkBuy = false, shopNote = "[Mage Only] 3D Hood (+4 HP, +2 STA, +1 DEF)." },
        new ShopEntry { itemId = "acolyte_chest", category = ShopCategory.NormalGear, buyPrice = 190, requiredLevel = 1, allowBulkBuy = false, shopNote = "[Mage Only] 3D Tunic (+5 HP, +3 STA, +1 DEF)." },
        new ShopEntry { itemId = "acolyte_gloves", category = ShopCategory.NormalGear, buyPrice = 140, requiredLevel = 1, allowBulkBuy = false, shopNote = "[Mage Only] 3D Wraps (+3 HP, +3 STA, +1 DEF)." },
        new ShopEntry { itemId = "acolyte_belt", category = ShopCategory.NormalGear, buyPrice = 140, requiredLevel = 1, allowBulkBuy = false, shopNote = "[Mage Only] 3D Sash (+3 HP, +3 STA)." },
        new ShopEntry { itemId = "acolyte_legs", category = ShopCategory.NormalGear, buyPrice = 160, requiredLevel = 1, allowBulkBuy = false, shopNote = "[Mage Only] 3D Leggings (+4 HP, +3 STA, +0.12 SPD)." },
        new ShopEntry { itemId = "acolyte_boots", category = ShopCategory.NormalGear, buyPrice = 145, requiredLevel = 1, allowBulkBuy = false, shopNote = "[Mage Only] 3D Boots (+3 HP, +3 STA, +0.14 SPD)." },

        // ============================================================
        // 3. RARE GEAR (ปลดล็อก Lv.8+ ครบทั้ง 6 ช่องเกราะ + อาวุธทั้ง 2 สาย — Epic/Legendary ดรอปจากมอน/บอสเท่านั้น!)
        // ============================================================
        new ShopEntry { itemId = "steel_claymore", category = ShopCategory.RareGear, buyPrice = 720, requiredLevel = 8, allowBulkBuy = false, shopNote = "[GreatSword Only] Rare Claymore (+8 ATK, +2 STA)." },
        new ShopEntry { itemId = "obsidian_cleaver", category = ShopCategory.RareGear, buyPrice = 840, requiredLevel = 10, allowBulkBuy = false, shopNote = "[GreatSword Only] Minotaur Greataxe (+10 ATK, +5 HP)." },
        new ShopEntry { itemId = "guardian_kite_shield", category = ShopCategory.RareGear, buyPrice = 580, requiredLevel = 8, allowBulkBuy = false, shopNote = "[GreatSword Only] Rare Kite Shield (+10 HP, +5 STA, +2 DEF)." },
        new ShopEntry { itemId = "iron_helm", category = ShopCategory.RareGear, buyPrice = 520, requiredLevel = 8, allowBulkBuy = false, shopNote = "[GreatSword Only] Rare 3D Greathelm (+9 HP, +2 DEF)." },
        new ShopEntry { itemId = "chainmail_cuirass", category = ShopCategory.RareGear, buyPrice = 640, requiredLevel = 8, allowBulkBuy = false, shopNote = "[GreatSword Only] Rare 3D Chainmail (+13 HP, +3 STA, +2 DEF)." },
        new ShopEntry { itemId = "iron_gauntlets", category = ShopCategory.RareGear, buyPrice = 480, requiredLevel = 8, allowBulkBuy = false, shopNote = "[GreatSword Only] Rare 3D Gauntlets (+6 HP, +4 STA, +2 DEF)." },
        new ShopEntry { itemId = "guardian_belt", category = ShopCategory.RareGear, buyPrice = 480, requiredLevel = 8, allowBulkBuy = false, shopNote = "[GreatSword Only] Rare 3D Battle Belt (+8 HP, +4 STA, +1 DEF)." },
        new ShopEntry { itemId = "plated_greaves", category = ShopCategory.RareGear, buyPrice = 550, requiredLevel = 8, allowBulkBuy = false, shopNote = "[GreatSword Only] Rare 3D Legguards (+8 HP, +5 STA, +0.18 SPD)." },
        new ShopEntry { itemId = "iron_sabatons", category = ShopCategory.RareGear, buyPrice = 500, requiredLevel = 8, allowBulkBuy = false, shopNote = "[GreatSword Only] Rare 3D Sabatons (+7 HP, +4 STA, +0.20 SPD)." },

        new ShopEntry { itemId = "astral_crystal_staff", category = ShopCategory.RareGear, buyPrice = 720, requiredLevel = 8, allowBulkBuy = false, shopNote = "[Mage Only] Rare Astral Scepter (+8 ATK, +5 STA)." },
        new ShopEntry { itemId = "frostspire_rod", category = ShopCategory.RareGear, buyPrice = 840, requiredLevel = 10, allowBulkBuy = false, shopNote = "[Mage Only] Rare Frostspire Rod (+10 ATK, +6 STA)." },
        new ShopEntry { itemId = "arcane_hood", category = ShopCategory.RareGear, buyPrice = 520, requiredLevel = 8, allowBulkBuy = false, shopNote = "[Mage Only] Rare 3D Scholar Helm (+8 HP, +4 STA, +2 DEF)." },
        new ShopEntry { itemId = "arcane_raiment", category = ShopCategory.RareGear, buyPrice = 640, requiredLevel = 8, allowBulkBuy = false, shopNote = "[Mage Only] Rare 3D Battlemage Vest (+12 HP, +5 STA, +2 DEF)." },
        new ShopEntry { itemId = "arcane_bracers", category = ShopCategory.RareGear, buyPrice = 480, requiredLevel = 8, allowBulkBuy = false, shopNote = "[Mage Only] Rare 3D Spell Bracers (+5 HP, +5 STA, +1 DEF)." },
        new ShopEntry { itemId = "arcane_sash", category = ShopCategory.RareGear, buyPrice = 480, requiredLevel = 8, allowBulkBuy = false, shopNote = "[Mage Only] Rare 3D Leyline Belt (+7 HP, +5 STA, +1 DEF)." },
        new ShopEntry { itemId = "arcane_greaves", category = ShopCategory.RareGear, buyPrice = 550, requiredLevel = 8, allowBulkBuy = false, shopNote = "[Mage Only] Rare 3D Leyline Legguards (+7 HP, +6 STA, +0.20 SPD)." },
        new ShopEntry { itemId = "arcane_boots", category = ShopCategory.RareGear, buyPrice = 500, requiredLevel = 8, allowBulkBuy = false, shopNote = "[Mage Only] Rare 3D Astral Boots (+6 HP, +5 STA, +0.22 SPD)." }
    };

    // ราคารับซื้อคืนฐาน (+0) ที่จูนสมดุลแบบชัดเจนสำหรับไอเทมทุกชิ้นในเกม (รวมถึง Epic/Legendary ที่ไม่วางขาย)
    private static readonly Dictionary<string, int> s_baseSellPrices = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase)
    {
        // Consumables (~28–30% ของราคาซื้อ)
        { "health_potion", 10 },
        { "stamina_elixir", 16 },
        { "reinforced_greatsword_oil", 40 },

        // Normal Gear (~29–30% ของราคาซื้อ)
        { "iron_sword", 65 },
        { "apprentice_arcane_staff", 65 },
        { "astral_crystal_staff", 215 },
        { "sovereign_arcane_grimoire", 480 },
        { "wooden_buckler", 50 },
        { "hunter_vest", 55 },
        { "leather_greaves", 48 },

        // Rare Gear (~30% ของราคาซื้อ)
        { "steel_claymore", 215 },
        { "guardian_kite_shield", 175 },
        { "chainmail_cuirass", 190 },
        { "plated_greaves", 165 },

        // Epic Gear (ไม่วางขายในร้าน — ดรอปจาก Frontier Camps & Boss เท่านั้น)
        { "runed_whetstone", 500 },
        { "boss_minotaur_greataxe", 560 },
        { "frostvoid_spirit_orb", 560 },
        { "aegis_tower_shield", 440 },
        { "knights_crest", 460 },
        { "valkyrie_greaves", 420 },

        // Legendary Gear (ไม่วางขายในร้าน — ดรอปจาก World Bosses / หีบระดับสูงเท่านั้น)
        { "sovereign_greatsword_shard", 1150 },
        { "souleater_arcane_codex", 1150 },
        { "boss_inferno_fang_blade", 1320 },
        { "skyfire_meteor_staff", 1320 },
        { "boss_death_scythe", 1480 },
        { "boneyard_astral_tome", 1480 },
        { "dragonscale_bulwark", 1000 },
        { "boss_soul_eater_bulwark", 1120 },
        { "dragon_slayer_relic", 1050 },
        { "sovereign_war_greaves", 950 }
    };

    private static Dictionary<string, ShopEntry> s_entryById;

    public static IReadOnlyList<ShopEntry> Entries => s_entries;

    private static void EnsureIndex()
    {
        if (s_entryById != null) return;
        s_entryById = new Dictionary<string, ShopEntry>(StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < s_entries.Count; i++)
        {
            var e = s_entries[i];
            if (e != null && !string.IsNullOrEmpty(e.itemId))
                s_entryById[e.itemId] = e;
        }
    }

    public static bool TryGetEntry(string itemId, out ShopEntry entry)
    {
        EnsureIndex();
        if (string.IsNullOrEmpty(itemId))
        {
            entry = null;
            return false;
        }
        return s_entryById.TryGetValue(itemId, out entry);
    }

    public static bool IsSoldInShop(string itemId)
    {
        return TryGetEntry(itemId, out _);
    }

    /// <summary>
    /// คำนวณราคารับซื้อคืนต่อ 1 ชิ้น (Unit Sell Price):
    ///   - อิงจากตารางรับซื้อคืนที่ต่ำกว่าราคาขาย ~70% เพื่อกัน Arbitrage และคุมเงินเฟ้อ
    ///   - หากเป็นอุปกรณ์ที่ผ่านการตีบวก (+N) จะเพิ่มมูลค่าขายคืน +20% ของราคาฐานต่อขั้นบวก
    /// </summary>
    public static int GetUnitSellPrice(ItemData item, int enhancementLevel = 0)
    {
        if (item == null) return 0;

        int baseSell;
        if (!string.IsNullOrEmpty(item.itemId) && s_baseSellPrices.TryGetValue(item.itemId, out int explicitPrice))
        {
            baseSell = explicitPrice;
        }
        else if (TryGetEntry(item.itemId, out var entry))
        {
            baseSell = Mathf.Max(5, Mathf.RoundToInt(entry.buyPrice * BaseSellRatio));
        }
        else
        {
            // กรณีไอเทมใหม่ในอนาคตที่ยังไม่ได้ลงตาราง
            baseSell = item.IsUsable
                ? item.tier switch
                {
                    ItemTier.Rare => 18,
                    ItemTier.Epic => 45,
                    ItemTier.Legendary => 100,
                    _ => 10
                }
                : item.tier switch
                {
                    ItemTier.Rare => 180,
                    ItemTier.Epic => 450,
                    ItemTier.Legendary => 1000,
                    _ => 50
                };
        }

        int clampedEnh = item.IsEquippable ? Mathf.Clamp(enhancementLevel, 0, EnhancementSystem.MaxEnhancementLevel) : 0;
        if (clampedEnh > 0)
        {
            float mult = 1f + clampedEnh * SellBonusPerEnhancementLevel;
            baseSell = Mathf.RoundToInt(baseSell * mult);
        }

        return Mathf.Max(1, baseSell);
    }

    /// <summary>
    /// คืนค่า true หากไอเทมชิ้นนี้ควรถามยืนยันก่อนขาย (ระดับ Rare ขึ้นไป หรือตีบวกตั้งแต่ +1 ขึ้นไป)
    /// </summary>
    public static bool RequiresSellConfirmation(ItemData item, int enhancementLevel)
    {
        if (item == null) return false;
        if (enhancementLevel > 0) return true;
        return item.IsEquippable && item.tier >= ItemTier.Rare;
    }

    /// <summary>
    /// ตรวจสอบว่าเป็นอุปกรณ์ Normal (+0) ที่เหมาะกับการขายรวมแบบ Bulk "Sell All Normal (+0)" หรือไม่
    /// </summary>
    public static bool IsBulkSellableNormalGear(InventorySlot slot)
    {
        if (slot == null || slot.IsEmpty || slot.item == null) return false;
        return slot.item.IsEquippable && slot.item.tier == ItemTier.Normal && slot.enhancementLevel == 0;
    }
}
