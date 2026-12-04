using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// ฐานข้อมูลไอเทมกลาง (Item Registry) สำหรับค้นหา ItemData ตามรหัส itemId
/// และจัดการตารางดรอปไอเทม 4 ระดับความหายาก (Normal, Rare, Epic, Legendary)
/// โดยตัดไอเทมขยะที่ไม่ใช้งาน (Old Key, Wolf Pelt, Basic Iron Scraps) ออกจากระบบดรอปและฐานข้อมูลหลัก
/// </summary>
public static class ItemRegistry
{
    // พจนานุกรมเก็บข้อมูลไอเทมทั้งหมดที่เปิดใช้งานในเกม
    private static Dictionary<string, ItemData> _byId;

    // อัตราดรอปพื้นฐานของหีบสมบัติประจำแคมป์ (Camp Treasure Chest): 62% Normal, 25% Rare, 10% Epic, 3% Legendary
    public const float NormalChance = 0.62f;
    public const float CommonChance = 0.62f;
    public const float RareChance = 0.25f;
    public const float EpicChance = 0.10f;
    public const float LegendaryChance = 0.03f;

    // อัตราดรอปพื้นฐานของมอนสเตอร์ทั่วไป (เมื่อสุ่มติดโอกาสดรอป ~30%): 74% Normal, 20% Rare, 5% Epic, 1% Legendary
    public const float EnemyNormalChance = 0.74f;
    public const float EnemyRareChance = 0.20f;
    public const float EnemyEpicChance = 0.05f;
    public const float EnemyLegendaryChance = 0.01f;

    // อัตราดรอปพื้นฐานของบอสและหีบบอส (Boss / Boss Chest): 35% Normal, 40% Rare, 18% Epic, 7% Legendary
    public const float BossNormalChance = 0.35f;
    public const float BossRareChance = 0.40f;
    public const float BossEpicChance = 0.18f;
    public const float BossLegendaryChance = 0.07f;

    // ตารางดรอปตามระดับความหายากที่สร้างอัตโนมัติจากไอเทมทั้งหมดที่ลงทะเบียน (ครบทั้ง 18 เซ็ตเกราะ 108 ชิ้น + อาวุธ 14 แบบ + โล่/ตำรา + ยา!)
    private static readonly Dictionary<ItemTier, List<ItemData>> _poolsByTier = new Dictionary<ItemTier, List<ItemData>>();

    // รีเซ็ตแคชเมื่อเริ่ม Subsystem ใหม่ใน Unity Editor
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        _byId = null;
        _poolsByTier.Clear();
    }

    /// <summary>
    /// ตรวจสอบว่าเป็นไอเทมขยะที่ถูกตัดออกจากระบบหรือไม่ (Old Key, Wolf Pelt, Basic Iron Scraps)
    /// </summary>
    public static bool IsRemovedJunkItem(string itemId)
    {
        if (string.IsNullOrEmpty(itemId)) return true;
        return itemId == "old_key" || itemId == "wolf_pelt" || itemId == "basic_iron_scraps";
    }

    /// <summary>
    /// ดึงข้อมูล ItemData จากรหัส itemId (หากเป็นไอเทมขยะที่ถูกตัดออก จะคืนค่า null)
    /// </summary>
    public static ItemData Get(string itemId)
    {
        if (string.IsNullOrEmpty(itemId) || IsRemovedJunkItem(itemId)) return null;
        EnsureLoaded();
        if (_byId.TryGetValue(itemId, out var item)) return item;

        Debug.LogWarning($"[ItemRegistry] Unknown item id '{itemId}'. Is the asset in Resources/Items?");
        return null;
    }

    /// <summary>
    /// คืนค่ารายการไอเทมทั้งหมดที่เปิดใช้งานในระบบ
    /// </summary>
    public static IReadOnlyDictionary<string, ItemData> All
    {
        get
        {
            EnsureLoaded();
            return _byId;
        }
    }

    /// <summary>
    /// ดึงรายการไอเทมทั้งหมดเรียงตามหมวดหมู่และระดับความหายาก สำหรับแสดงในหน้า Item Compendium / Tutorial Guide
    /// </summary>
    public static List<ItemData> GetCompendiumItems(ItemType? filterCategory = null)
    {
        EnsureLoaded();
        var list = new List<ItemData>();
        foreach (var kv in _byId)
        {
            if (kv.Value == null || IsRemovedJunkItem(kv.Key)) continue;
            if (filterCategory.HasValue && kv.Value.type != filterCategory.Value) continue;
            list.Add(kv.Value);
        }

        // เรียงตามประเภทไอเทม และเรียงจากระดับ Normal -> Legendary
        list.Sort((a, b) =>
        {
            int catCmp = a.GetEquipmentSlot().CompareTo(b.GetEquipmentSlot());
            if (catCmp != 0) return catCmp;
            int tierCmp = a.tier.CompareTo(b.tier);
            if (tierCmp != 0) return tierCmp;
            return string.CompareOrdinal(a.displayName, b.displayName);
        });
        return list;
    }

    /// <summary>
    /// สุ่มเลือกไอเทม 1 ชิ้นจากระดับความหายาก (ItemTier) ที่ระบุ (รวมครบทุกเซ็ตเกราะ Modular 6 ช่อง + อาวุธ 14 แบบ + โล่/ตำรา!)
    /// </summary>
    public static ItemData GetRandomItemOfTier(ItemTier tier)
    {
        EnsureLoaded();
        if (_poolsByTier.TryGetValue(tier, out var pool) && pool != null && pool.Count > 0)
            return pool[Random.Range(0, pool.Count)];
        return Get("health_potion");
    }

    /// <summary>
    /// สุ่มดรอปไอเทมตามตารางมาตรฐานของแคมป์/หีบสมบัติ (62% Normal, 25% Rare, 10% Epic, 3% Legendary)
    /// </summary>
    public static ItemData RollTieredLoot(out ItemTier rolledTier, float? fixedRoll01 = null)
    {
        EnsureLoaded();
        float roll = fixedRoll01.HasValue ? Mathf.Clamp01(fixedRoll01.Value) : Random.value;

        if (roll < NormalChance)
            rolledTier = ItemTier.Normal;
        else if (roll < NormalChance + RareChance)
            rolledTier = ItemTier.Rare;
        else if (roll < NormalChance + RareChance + EpicChance)
            rolledTier = ItemTier.Epic;
        else
            rolledTier = ItemTier.Legendary;

        return GetRandomItemOfTier(rolledTier);
    }

    /// <summary>
    /// สุ่มดรอปไอเทมตามตารางบอสที่ปรับสมดุลใหม่ (35% Normal, 40% Rare, 18% Epic, 7% Legendary)
    /// </summary>
    public static ItemData RollBossLoot(out ItemTier rolledTier, float? fixedRoll01 = null)
    {
        EnsureLoaded();
        float roll = fixedRoll01.HasValue ? Mathf.Clamp01(fixedRoll01.Value) : Random.value;

        if (roll < BossNormalChance)
            rolledTier = ItemTier.Normal;
        else if (roll < BossNormalChance + BossRareChance)
            rolledTier = ItemTier.Rare;
        else if (roll < BossNormalChance + BossRareChance + BossEpicChance)
            rolledTier = ItemTier.Epic;
        else
            rolledTier = ItemTier.Legendary;

        return GetRandomItemOfTier(rolledTier);
    }

    /// <summary>
    /// โหลดไอเทมจาก Resources/Items และสร้าง/อัปเดตสเตตัสมาตรฐานของไอเทมทุกชิ้น
    /// </summary>
    private static void EnsureLoaded()
    {
        if (_byId != null) return;

        _byId = new Dictionary<string, ItemData>();
        var all = Resources.LoadAll<ItemData>("Items");
        foreach (var item in all)
        {
            if (item == null || string.IsNullOrEmpty(item.itemId)) continue;
            // ข้ามไอเทมขยะที่ตัดออก (Old Key, Wolf Pelt, Basic Iron Scraps)
            if (IsRemovedJunkItem(item.itemId)) continue;
            if (_byId.ContainsKey(item.itemId)) continue;
            _byId.Add(item.itemId, item);
        }

        EnsureTieredItemsRegistered();
        RebuildTierLootPools();
        Debug.Log($"[ItemRegistry] Loaded {_byId.Count} active item definitions across 4 Rarity Tiers (All 18 GanzSe Modular Sets + 14 Weapons).");
    }

    private static void RebuildTierLootPools()
    {
        _poolsByTier.Clear();
        _poolsByTier[ItemTier.Normal] = new List<ItemData>();
        _poolsByTier[ItemTier.Rare] = new List<ItemData>();
        _poolsByTier[ItemTier.Epic] = new List<ItemData>();
        _poolsByTier[ItemTier.Legendary] = new List<ItemData>();

        foreach (var kv in _byId)
        {
            ItemData item = kv.Value;
            if (item == null || IsRemovedJunkItem(kv.Key)) continue;
            if (!_poolsByTier.TryGetValue(item.tier, out var list)) continue;
            list.Add(item);
        }
    }

    /// <summary>
    /// ลงทะเบียนและกำหนดค่าสเตตัสแบบจำนวนเต็มคงที่ (Flat Integer Rebalance - ลดลง 50% ทุก Tier + แยกบทบาทอุปกรณ์ + ตัด % CRIT ออกทั้งหมด)
    /// พร้อมคำแนะนำการใช้งานสำหรับหน้าคู่มือไอเทม (Item Compendium Guide) ให้ตรงกับค่าจริง 100%
    /// </summary>
    private static void EnsureTieredItemsRegistered()
    {
        // ============================================================
        // 1. NORMAL TIER (สีเทาเงิน - ลดค่าพลังอุปกรณ์ลง 50%, อาวุธเน้น ATK, ชุดป้องกัน ATK = +0)
        // ============================================================
        RegisterOrUpdate("health_potion", "Healing Potion",
            "Restores 28% of Max HP (minimum +50 HP) immediately when consumed.",
            "Buy from Safe Zone Merchant [G] (35G) or drop from Enemies & Chests. Use via Inventory or Hotbar [2-7].",
            ItemType.Consumable, ItemTier.Normal, new Color(0.25f, 0.92f, 0.38f),
            stackable: true, maxStack: 10, healAmount: 50);

        RegisterOrUpdate("iron_sword", "Iron GreatSword",
            "Standard-issue iron greatsword for vanguard warriors. +5 Attack Damage.",
            "Drops from Starter Camps or buy from Safe Zone Merchant [G]. Enhance (+1 ATK/lvl) at Safe Zone Blacksmith NPC [G].",
            ItemType.Weapon, ItemTier.Normal, new Color(0.82f, 0.85f, 0.88f),
            stackable: false, maxStack: 1, damageBonus: 5);

        RegisterOrUpdate("wooden_buckler", "Ironclad Buckler",
            "Sturdy iron-rimmed buckler shield. +5 Max HP, +3 Max Stamina, +1 Defense.",
            "Drops from Starter Camps or buy from Safe Zone Merchant [G]. Enhance at Safe Zone Blacksmith NPC [G] (+0 ATK).",
            ItemType.Shield, ItemTier.Normal, new Color(0.78f, 0.82f, 0.86f),
            stackable: false, maxStack: 1, damageBonus: 0, maxHpBonus: 5, maxStaBonus: 3, defBonus: 1);

        RegisterOrUpdate("novice_helm", "Traveler's Leather Cap",
            "Light adventurer's headgear crafted for early hunts. +4 Max HP, +1 Defense.",
            "Drops from Early Monsters & Starter Camps. Equip in [HELMET] slot to upgrade stats & appearance.",
            ItemType.Helmet, ItemTier.Normal, new Color(0.80f, 0.82f, 0.86f),
            stackable: false, maxStack: 1, maxHpBonus: 4, defBonus: 1, modularType: 1, modularColor: 1);

        RegisterOrUpdate("hunter_vest", "Hunter Chestplate",
            "Light reinforced chest armor for martial mobility. +6 Max HP, +1 Defense.",
            "Drops from Starter Camps or buy from Safe Zone Merchant [G]. Equip in [CHEST] slot.",
            ItemType.Armor, ItemTier.Normal, new Color(0.80f, 0.83f, 0.86f),
            stackable: false, maxStack: 1, damageBonus: 0, maxHpBonus: 6, defBonus: 1, modularType: 1, modularColor: 1);

        RegisterOrUpdate("acolyte_chest", "Acolyte Apprentice Tunic",
            "Woven blue-trimmed tunic favored by wandering casters. +5 Max HP, +3 Max Stamina, +1 Defense.",
            "Drops from Early Monsters & Starter Camps. Equip in [CHEST] slot.",
            ItemType.Armor, ItemTier.Normal, new Color(0.75f, 0.84f, 0.92f),
            stackable: false, maxStack: 1, maxHpBonus: 5, maxStaBonus: 3, defBonus: 1, modularType: 1, modularColor: 3);

        RegisterOrUpdate("leather_bracers", "Leather Bracers",
            "Stitched leather arm guards. +3 Max HP, +2 Max Stamina, +1 Defense.",
            "Drops from Early Monsters & Starter Camps. Equip in [GLOVES] slot.",
            ItemType.Gloves, ItemTier.Normal, new Color(0.78f, 0.80f, 0.84f),
            stackable: false, maxStack: 1, maxHpBonus: 3, maxStaBonus: 2, defBonus: 1, modularType: 1, modularColor: 1);

        RegisterOrUpdate("scout_belt", "Scout's Utility Belt",
            "Reinforced leather belt with supply pouches. +4 Max HP, +2 Max Stamina.",
            "Drops from Early Monsters & Starter Camps. Equip in [BELT] slot.",
            ItemType.Belt, ItemTier.Normal, new Color(0.78f, 0.80f, 0.84f),
            stackable: false, maxStack: 1, maxHpBonus: 4, maxStaBonus: 2, modularType: 1, modularColor: 1);

        RegisterOrUpdate("leather_greaves", "Leather Legguards",
            "Flexible combat leg guards. +4 Max HP, +3 Max Stamina, +0.10 Move Speed.",
            "Drops from Starter Camps or buy from Safe Zone Merchant [G]. Equip in [LEGS] slot.",
            ItemType.Pants, ItemTier.Normal, new Color(0.76f, 0.80f, 0.84f),
            stackable: false, maxStack: 1, damageBonus: 0, maxHpBonus: 4, maxStaBonus: 3, speedBonus: 0.10f, modularType: 1, modularColor: 1);

        RegisterOrUpdate("traveler_boots", "Traveler's Boots",
            "Sturdy hiking boots for long frontier expeditions. +3 Max HP, +2 Max Stamina, +0.12 Move Speed.",
            "Drops from Early Monsters & Starter Camps. Equip in [BOOTS] slot.",
            ItemType.Boots, ItemTier.Normal, new Color(0.76f, 0.80f, 0.84f),
            stackable: false, maxStack: 1, maxHpBonus: 3, maxStaBonus: 2, speedBonus: 0.12f, modularType: 1, modularColor: 1);

        RegisterOrUpdate("acolyte_boots", "Acolyte Stride Boots",
            "Light cloth-wrapped boots for nimble footwork. +3 Max HP, +3 Max Stamina, +0.14 Move Speed.",
            "Drops from Early Monsters & Starter Camps. Equip in [BOOTS] slot.",
            ItemType.Boots, ItemTier.Normal, new Color(0.74f, 0.82f, 0.90f),
            stackable: false, maxStack: 1, maxHpBonus: 3, maxStaBonus: 3, speedBonus: 0.14f, modularType: 1, modularColor: 3);

        // ============================================================
        // 2. RARE TIER (สีฟ้า - ชุดเกราะ Ironclad Type 2 + Arcane Battlemage Type 3 ครบ 6 ช่อง!)
        // ============================================================
        RegisterOrUpdate("stamina_elixir", "Stamina Elixir",
            "Instantly restores 60 Stamina for sustained combos, sprinting, and dodging.",
            "Buy from Safe Zone Merchant [G] (55G) or drop from Enemies & Chests. Use via Inventory or Hotbar [2-7].",
            ItemType.Consumable, ItemTier.Rare, new Color(0.20f, 0.72f, 1.00f),
            stackable: true, maxStack: 10, staminaRestore: 60);

        RegisterOrUpdate("reinforced_greatsword_oil", "Reinforced GreatSword Oil",
            "Alchemical blade oil granting +10 Attack Damage for 60 seconds.",
            "Buy from Safe Zone Merchant [G] (Lv.5+, 140G) or drop from Chests. Use before Frontier or Boss fights for 60s +10 ATK.",
            ItemType.Consumable, ItemTier.Rare, new Color(0.18f, 0.85f, 0.95f),
            stackable: true, maxStack: 10, atkBuffBonus: 10, atkBuffDuration: 60f);

        RegisterOrUpdate("steel_claymore", "Knight's Steel Claymore",
            "Fine tempered knight's claymore. +8 Attack Damage, +2 Max Stamina.",
            "Drops from Camps & Boss or buy from Safe Zone Merchant [G] (Lv.8+). Enhance (+1 ATK/lvl) at Safe Zone Blacksmith NPC [G].",
            ItemType.Weapon, ItemTier.Rare, new Color(0.22f, 0.68f, 1.00f),
            stackable: false, maxStack: 1, damageBonus: 8, maxStaBonus: 2, critBonus: 0f);

        RegisterOrUpdate("guardian_kite_shield", "Guardian Kite Shield",
            "Tempered steel kite shield. +10 Max HP, +5 Max Stamina, +2 Defense.",
            "Drops from Camps & Boss. Equip in [SHIELD] slot for reliable guard endurance and mitigation (+0 ATK).",
            ItemType.Shield, ItemTier.Rare, new Color(0.20f, 0.65f, 0.98f),
            stackable: false, maxStack: 1, damageBonus: 0, maxHpBonus: 10, maxStaBonus: 5, defBonus: 2);

        RegisterOrUpdate("iron_helm", "Ironclad Greathelm",
            "Riveted iron vanguard helm. +9 Max HP, +2 Defense.",
            "Rare drop from Frontier Monsters & Camps. Equip in [HELMET] slot.",
            ItemType.Helmet, ItemTier.Rare, new Color(0.24f, 0.70f, 1.00f),
            stackable: false, maxStack: 1, maxHpBonus: 9, defBonus: 2, modularType: 2, modularColor: 1);

        RegisterOrUpdate("chainmail_cuirass", "Reinforced Chainmail Armor",
            "Heavy chainmail chestplate. +13 Max HP, +3 Max Stamina, +2 Defense.",
            "Drops from Camps & Boss. Equip in [CHEST] slot for sturdy Max HP and physical mitigation.",
            ItemType.Armor, ItemTier.Rare, new Color(0.24f, 0.70f, 1.00f),
            stackable: false, maxStack: 1, damageBonus: 0, maxHpBonus: 13, maxStaBonus: 3, defBonus: 2, modularType: 2, modularColor: 1);

        RegisterOrUpdate("iron_gauntlets", "Iron Vanguard Gloves",
            "Steel-plated combat gauntlets. +6 Max HP, +4 Max Stamina, +2 Defense.",
            "Rare drop from Frontier Monsters & Camps. Equip in [GLOVES] slot.",
            ItemType.Gloves, ItemTier.Rare, new Color(0.22f, 0.68f, 0.98f),
            stackable: false, maxStack: 1, maxHpBonus: 6, maxStaBonus: 4, defBonus: 2, modularType: 2, modularColor: 1);

        RegisterOrUpdate("guardian_belt", "Guardian Battle Belt",
            "Heavy steel-buckled war belt. +8 Max HP, +4 Max Stamina, +1 Defense.",
            "Rare drop from Frontier Monsters & Camps. Equip in [BELT] slot.",
            ItemType.Belt, ItemTier.Rare, new Color(0.22f, 0.68f, 0.98f),
            stackable: false, maxStack: 1, maxHpBonus: 8, maxStaBonus: 4, defBonus: 1, modularType: 2, modularColor: 1);

        RegisterOrUpdate("plated_greaves", "Plated Legguards",
            "Steel-plated greaves. +8 Max HP, +5 Max Stamina, +0.18 Move Speed.",
            "Drops from Camps & Boss. Equip in [LEGS] slot for faster footwork and dodge endurance.",
            ItemType.Pants, ItemTier.Rare, new Color(0.22f, 0.66f, 0.96f),
            stackable: false, maxStack: 1, damageBonus: 0, maxHpBonus: 8, maxStaBonus: 5, speedBonus: 0.18f, modularType: 2, modularColor: 1);

        RegisterOrUpdate("iron_sabatons", "Ironclad Warboots",
            "Reinforced iron sabatons. +7 Max HP, +4 Max Stamina, +0.20 Move Speed.",
            "Rare drop from Frontier Monsters & Camps. Equip in [BOOTS] slot.",
            ItemType.Boots, ItemTier.Rare, new Color(0.22f, 0.66f, 0.96f),
            stackable: false, maxStack: 1, maxHpBonus: 7, maxStaBonus: 4, speedBonus: 0.20f, modularType: 2, modularColor: 1);

        RegisterOrUpdate("arcane_hood", "Arcane Scholar Helm",
            "Enchanted azure headgear woven with mana threads. +8 Max HP, +4 Max Stamina, +2 Defense.",
            "Rare drop from Frontier Monsters & Bosses. Equip in [HELMET] slot.",
            ItemType.Helmet, ItemTier.Rare, new Color(0.26f, 0.74f, 1.00f),
            stackable: false, maxStack: 1, maxHpBonus: 8, maxStaBonus: 4, defBonus: 2, modularType: 3, modularColor: 3);

        RegisterOrUpdate("arcane_raiment", "Arcane Battlemage Vest",
            "Azure-plated spellweaver cuirass. +12 Max HP, +5 Max Stamina, +2 Defense.",
            "Rare drop from Frontier Monsters & Bosses. Equip in [CHEST] slot.",
            ItemType.Armor, ItemTier.Rare, new Color(0.26f, 0.74f, 1.00f),
            stackable: false, maxStack: 1, maxHpBonus: 12, maxStaBonus: 5, defBonus: 2, modularType: 3, modularColor: 3);

        RegisterOrUpdate("arcane_bracers", "Arcane Spell Bracers",
            "Runed forearm wraps. +5 Max HP, +5 Max Stamina, +1 Defense.",
            "Rare drop from Frontier Monsters & Bosses. Equip in [GLOVES] slot.",
            ItemType.Gloves, ItemTier.Rare, new Color(0.26f, 0.74f, 1.00f),
            stackable: false, maxStack: 1, maxHpBonus: 5, maxStaBonus: 5, defBonus: 1, modularType: 3, modularColor: 3);

        RegisterOrUpdate("arcane_sash", "Arcane Leyline Belt",
            "Enchanted cerulean battle sash. +7 Max HP, +5 Max Stamina, +1 Defense.",
            "Rare drop from Frontier Monsters & Bosses. Equip in [BELT] slot.",
            ItemType.Belt, ItemTier.Rare, new Color(0.26f, 0.74f, 1.00f),
            stackable: false, maxStack: 1, maxHpBonus: 7, maxStaBonus: 5, defBonus: 1, modularType: 3, modularColor: 3);

        RegisterOrUpdate("arcane_greaves", "Arcane Leyline Legguards",
            "Lightweight warded leg armor. +7 Max HP, +6 Max Stamina, +0.20 Move Speed.",
            "Rare drop from Frontier Monsters & Bosses. Equip in [LEGS] slot.",
            ItemType.Pants, ItemTier.Rare, new Color(0.26f, 0.74f, 1.00f),
            stackable: false, maxStack: 1, maxHpBonus: 7, maxStaBonus: 6, speedBonus: 0.20f, modularType: 3, modularColor: 3);

        RegisterOrUpdate("arcane_boots", "Arcane Astral Boots",
            "Whisper-quiet caster boots. +6 Max HP, +5 Max Stamina, +0.22 Move Speed.",
            "Rare drop from Frontier Monsters & Bosses. Equip in [BOOTS] slot.",
            ItemType.Boots, ItemTier.Rare, new Color(0.26f, 0.74f, 1.00f),
            stackable: false, maxStack: 1, maxHpBonus: 6, maxStaBonus: 5, speedBonus: 0.22f, modularType: 3, modularColor: 3);

        // ============================================================
        // 3. EPIC TIER (สีม่วง - เซ็ต Royal Valkyrie Type 4 + Shadowblade Type 5 ครบ 6 ช่อง!)
        // ============================================================
        RegisterOrUpdate("runed_whetstone", "Runed GreatSword",
            "Arcane-etched greatsword humming with flat force. +12 Attack Damage, +4 Max Stamina.",
            "Epic drop from Frontier Camps & Boss. Equip in [WEAPON] slot (+2 ATK/level when enhanced).",
            ItemType.Weapon, ItemTier.Epic, new Color(0.78f, 0.28f, 0.96f),
            stackable: false, maxStack: 1, damageBonus: 12, maxStaBonus: 4, critBonus: 0f);

        RegisterOrUpdate("aegis_tower_shield", "Runed Aegis Shield",
            "Enchanted tower shield. +18 Max HP, +8 Max Stamina, +3 Defense, +1 Attack.",
            "Epic drop from Frontier Camps & Boss. Equip in [SHIELD] slot for elite defense (Role Cap: +1 ATK max).",
            ItemType.Shield, ItemTier.Epic, new Color(0.72f, 0.26f, 0.94f),
            stackable: false, maxStack: 1, damageBonus: 1, maxHpBonus: 18, maxStaBonus: 8, defBonus: 3);

        RegisterOrUpdate("valkyrie_helm", "Valkyrie Horned Helm",
            "Winged royal vanguard helmet. +15 Max HP, +4 Max Stamina, +3 Defense.",
            "Epic drop from Elite Frontier Camps & Bosses. Equip in [HELMET] slot.",
            ItemType.Helmet, ItemTier.Epic, new Color(0.75f, 0.32f, 0.98f),
            stackable: false, maxStack: 1, maxHpBonus: 15, maxStaBonus: 4, defBonus: 3, modularType: 4, modularColor: 2);

        RegisterOrUpdate("knights_crest", "Royal Knight's Plate",
            "Epic plate armor of the Royal Guard. +22 Max HP, +6 Max Stamina, +3 Defense, +1 Attack.",
            "Epic drop from Frontier Camps & Boss. Equip in [CHEST] slot for heavy defense.",
            ItemType.Armor, ItemTier.Epic, new Color(0.75f, 0.32f, 0.98f),
            stackable: false, maxStack: 1, damageBonus: 1, maxHpBonus: 22, maxStaBonus: 6, defBonus: 3, modularType: 4, modularColor: 2);

        RegisterOrUpdate("valkyrie_gauntlets", "Royal Plate Gloves",
            "Articulated epic plate gauntlets. +11 Max HP, +6 Max Stamina, +3 Defense.",
            "Epic drop from Elite Frontier Camps & Bosses. Equip in [GLOVES] slot.",
            ItemType.Gloves, ItemTier.Epic, new Color(0.75f, 0.32f, 0.98f),
            stackable: false, maxStack: 1, maxHpBonus: 11, maxStaBonus: 6, defBonus: 3, modularType: 4, modularColor: 2);

        RegisterOrUpdate("royal_warbelt", "Royal Champion Belt",
            "Gilded champion girdle forged for frontline leaders. +14 Max HP, +6 Max Stamina, +2 Defense.",
            "Epic drop from Elite Frontier Camps & Bosses. Equip in [BELT] slot.",
            ItemType.Belt, ItemTier.Epic, new Color(0.75f, 0.32f, 0.98f),
            stackable: false, maxStack: 1, maxHpBonus: 14, maxStaBonus: 6, defBonus: 2, modularType: 4, modularColor: 2);

        RegisterOrUpdate("valkyrie_greaves", "Valkyrie Legguards",
            "Winged battle greaves. +14 Max HP, +8 Max Stamina, +0.28 Move Speed.",
            "Epic drop from Frontier Camps & Boss. Equip in [LEGS] slot for superior martial agility.",
            ItemType.Pants, ItemTier.Epic, new Color(0.76f, 0.30f, 0.96f),
            stackable: false, maxStack: 1, damageBonus: 0, maxHpBonus: 14, maxStaBonus: 8, speedBonus: 0.28f, modularType: 4, modularColor: 2);

        RegisterOrUpdate("valkyrie_boots", "Valkyrie Warboots",
            "Gilded wing-plated warboots. +12 Max HP, +7 Max Stamina, +0.30 Move Speed.",
            "Epic drop from Elite Frontier Camps & Bosses. Equip in [BOOTS] slot.",
            ItemType.Boots, ItemTier.Epic, new Color(0.76f, 0.30f, 0.96f),
            stackable: false, maxStack: 1, maxHpBonus: 12, maxStaBonus: 7, speedBonus: 0.30f, modularType: 4, modularColor: 2);

        RegisterOrUpdate("shadow_helm", "Shadowblade Crest Helm",
            "Obsidian-violet hooded battle helm. +14 Max HP, +6 Max Stamina, +3 Defense.",
            "Epic drop from Elite Camps & Mid-Bosses. Equip in [HELMET] slot.",
            ItemType.Helmet, ItemTier.Epic, new Color(0.66f, 0.24f, 0.92f),
            stackable: false, maxStack: 1, maxHpBonus: 14, maxStaBonus: 6, defBonus: 3, modularType: 5, modularColor: 2);

        RegisterOrUpdate("shadow_chest", "Shadowblade Brigandine",
            "Dark-forged agile epic chestpiece. +20 Max HP, +8 Max Stamina, +3 Defense, +1 Attack.",
            "Epic drop from Elite Camps & Mid-Bosses. Equip in [CHEST] slot.",
            ItemType.Armor, ItemTier.Epic, new Color(0.66f, 0.24f, 0.92f),
            stackable: false, maxStack: 1, damageBonus: 1, maxHpBonus: 20, maxStaBonus: 8, defBonus: 3, modularType: 5, modularColor: 2);

        RegisterOrUpdate("shadow_gloves", "Shadowblade Gauntlets",
            "Razor-rimmed dark gauntlets. +10 Max HP, +7 Max Stamina, +2 Defense.",
            "Epic drop from Elite Camps & Mid-Bosses. Equip in [GLOVES] slot.",
            ItemType.Gloves, ItemTier.Epic, new Color(0.66f, 0.24f, 0.92f),
            stackable: false, maxStack: 1, maxHpBonus: 10, maxStaBonus: 7, defBonus: 2, modularType: 5, modularColor: 2);

        RegisterOrUpdate("shadow_belt", "Shadowblade Sash",
            "Gilded obsidian battle sash. +13 Max HP, +7 Max Stamina, +2 Defense.",
            "Epic drop from Elite Camps & Mid-Bosses. Equip in [BELT] slot.",
            ItemType.Belt, ItemTier.Epic, new Color(0.66f, 0.24f, 0.92f),
            stackable: false, maxStack: 1, maxHpBonus: 13, maxStaBonus: 7, defBonus: 2, modularType: 5, modularColor: 2);

        RegisterOrUpdate("shadow_legs", "Shadowblade Legguards",
            "Dark agile battle greaves. +13 Max HP, +9 Max Stamina, +0.32 Move Speed.",
            "Epic drop from Elite Camps & Mid-Bosses. Equip in [LEGS] slot.",
            ItemType.Pants, ItemTier.Epic, new Color(0.66f, 0.24f, 0.92f),
            stackable: false, maxStack: 1, maxHpBonus: 13, maxStaBonus: 9, speedBonus: 0.32f, modularType: 5, modularColor: 2);

        RegisterOrUpdate("shadow_boots", "Shadowblade Striders",
            "Silent sprint warboots. +11 Max HP, +8 Max Stamina, +0.34 Move Speed.",
            "Epic drop from Elite Camps & Mid-Bosses. Equip in [BOOTS] slot.",
            ItemType.Boots, ItemTier.Epic, new Color(0.66f, 0.24f, 0.92f),
            stackable: false, maxStack: 1, maxHpBonus: 11, maxStaBonus: 8, speedBonus: 0.34f, modularType: 5, modularColor: 2);

        // ============================================================
        // 4. LEGENDARY TIER (สีทอง - เซ็ต Sovereign Boss Drop Type 6 ครบ 6 ช่อง 2 โทนสี!)
        // ============================================================
        RegisterOrUpdate("sovereign_greatsword_shard", "Sovereign GreatSword",
            "Mythic blade of the Sovereign King. +19 Attack Damage, +6 Max Stamina.",
            "Legendary drop from World Bosses. Equip in [WEAPON] slot (+2 ATK/level when enhanced).",
            ItemType.Weapon, ItemTier.Legendary, new Color(1.00f, 0.65f, 0.10f),
            stackable: false, maxStack: 1, damageBonus: 19, maxStaBonus: 6, critBonus: 0f);

        RegisterOrUpdate("dragonscale_bulwark", "Dragonscale Bulwark Shield",
            "Forged from ancient dragon scales. +29 Max HP, +11 Max Stamina, +5 Defense, +2 Attack.",
            "Legendary drop from World Bosses. Equip in [SHIELD] slot for top fortification.",
            ItemType.Shield, ItemTier.Legendary, new Color(1.00f, 0.74f, 0.14f),
            stackable: false, maxStack: 1, damageBonus: 2, maxHpBonus: 29, maxStaBonus: 11, defBonus: 5);

        RegisterOrUpdate("sovereign_helm", "Sovereign Crown Helm",
            "Legendary horned warhelm of the Titan Kings. +24 Max HP, +6 Max Stamina, +5 Defense, +1 Attack.",
            "Legendary Boss Drop. Equip in [HELMET] slot for ultimate vanguard stats.",
            ItemType.Helmet, ItemTier.Legendary, new Color(1.00f, 0.76f, 0.14f),
            stackable: false, maxStack: 1, damageBonus: 1, maxHpBonus: 24, maxStaBonus: 6, defBonus: 5, modularType: 6, modularColor: 3);

        RegisterOrUpdate("dragon_slayer_relic", "Dragon-Slayer Chestplate",
            "Legendary dragonfire plate armor. +36 Max HP, +9 Max Stamina, +5 Defense, +2 Attack.",
            "Legendary Boss Drop. Equip in [CHEST] slot for peak survivability.",
            ItemType.Armor, ItemTier.Legendary, new Color(1.00f, 0.78f, 0.12f),
            stackable: false, maxStack: 1, damageBonus: 2, maxHpBonus: 36, maxStaBonus: 9, defBonus: 5, modularType: 6, modularColor: 3);

        RegisterOrUpdate("sovereign_gauntlets", "Sovereign Titan Gloves",
            "Mythic plated gauntlets forged in dragonfire. +18 Max HP, +8 Max Stamina, +4 Defense, +1 Attack.",
            "Legendary Boss Drop. Equip in [GLOVES] slot.",
            ItemType.Gloves, ItemTier.Legendary, new Color(1.00f, 0.76f, 0.14f),
            stackable: false, maxStack: 1, damageBonus: 1, maxHpBonus: 18, maxStaBonus: 8, defBonus: 4, modularType: 6, modularColor: 3);

        RegisterOrUpdate("sovereign_belt", "Sovereign War Belt",
            "Legendary golden titan girdle. +22 Max HP, +9 Max Stamina, +4 Defense, +1 Attack.",
            "Legendary Boss Drop. Equip in [BELT] slot.",
            ItemType.Belt, ItemTier.Legendary, new Color(1.00f, 0.76f, 0.14f),
            stackable: false, maxStack: 1, damageBonus: 1, maxHpBonus: 22, maxStaBonus: 9, defBonus: 4, modularType: 6, modularColor: 3);

        RegisterOrUpdate("sovereign_war_greaves", "Sovereign War Legguards",
            "Legendary greaves of the Sovereign. +24 Max HP, +12 Max Stamina, +0.40 Move Speed.",
            "Legendary Boss Drop. Equip in [LEGS] slot for top speed and endurance.",
            ItemType.Pants, ItemTier.Legendary, new Color(1.00f, 0.70f, 0.12f),
            stackable: false, maxStack: 1, damageBonus: 0, maxHpBonus: 24, maxStaBonus: 12, speedBonus: 0.40f, modularType: 6, modularColor: 3);

        RegisterOrUpdate("sovereign_boots", "Sovereign Sabatons",
            "Legendary titan warboots. +20 Max HP, +10 Max Stamina, +0.42 Move Speed.",
            "Legendary Boss Drop. Equip in [BOOTS] slot.",
            ItemType.Boots, ItemTier.Legendary, new Color(1.00f, 0.72f, 0.12f),
            stackable: false, maxStack: 1, maxHpBonus: 20, maxStaBonus: 10, speedBonus: 0.42f, modularType: 6, modularColor: 3);

        // Legendary Astral Sovereign (Color 2 - Purple/Gold Royal Variant)
        RegisterOrUpdate("astral_sovereign_helm", "Astral Sovereign Crown",
            "Royal amethyst-and-gold sovereign helm. +22 Max HP, +9 Max Stamina, +4 Defense, +1 Attack.",
            "Legendary Boss Drop. Equip in [HELMET] slot.",
            ItemType.Helmet, ItemTier.Legendary, new Color(0.96f, 0.62f, 0.24f),
            stackable: false, maxStack: 1, damageBonus: 1, maxHpBonus: 22, maxStaBonus: 9, defBonus: 4, modularType: 6, modularColor: 2);

        RegisterOrUpdate("astral_sovereign_plate", "Astral Sovereign Plate",
            "Royal amethyst-and-gold mystic plate. +34 Max HP, +12 Max Stamina, +5 Defense, +2 Attack.",
            "Legendary Boss Drop. Equip in [CHEST] slot.",
            ItemType.Armor, ItemTier.Legendary, new Color(0.96f, 0.62f, 0.24f),
            stackable: false, maxStack: 1, damageBonus: 2, maxHpBonus: 34, maxStaBonus: 12, defBonus: 5, modularType: 6, modularColor: 2);

        RegisterOrUpdate("astral_sovereign_gloves", "Astral Sovereign Gloves",
            "Royal amethyst-and-gold spell-forged gauntlets. +16 Max HP, +10 Max Stamina, +4 Defense, +1 Attack.",
            "Legendary Boss Drop. Equip in [GLOVES] slot.",
            ItemType.Gloves, ItemTier.Legendary, new Color(0.96f, 0.62f, 0.24f),
            stackable: false, maxStack: 1, damageBonus: 1, maxHpBonus: 16, maxStaBonus: 10, defBonus: 4, modularType: 6, modularColor: 2);

        RegisterOrUpdate("astral_sovereign_belt", "Astral Sovereign Belt",
            "Royal amethyst-and-gold sovereign belt. +20 Max HP, +11 Max Stamina, +4 Defense, +1 Attack.",
            "Legendary Boss Drop. Equip in [BELT] slot.",
            ItemType.Belt, ItemTier.Legendary, new Color(0.96f, 0.62f, 0.24f),
            stackable: false, maxStack: 1, damageBonus: 1, maxHpBonus: 20, maxStaBonus: 11, defBonus: 4, modularType: 6, modularColor: 2);

        RegisterOrUpdate("astral_sovereign_legs", "Astral Sovereign Legguards",
            "Royal amethyst-and-gold sovereign greaves. +22 Max HP, +13 Max Stamina, +0.42 Move Speed.",
            "Legendary Boss Drop. Equip in [LEGS] slot.",
            ItemType.Pants, ItemTier.Legendary, new Color(0.96f, 0.62f, 0.24f),
            stackable: false, maxStack: 1, maxHpBonus: 22, maxStaBonus: 13, speedBonus: 0.42f, modularType: 6, modularColor: 2);

        RegisterOrUpdate("astral_sovereign_boots", "Astral Sovereign Boots",
            "Royal amethyst-and-gold sovereign boots. +18 Max HP, +12 Max Stamina, +0.44 Move Speed.",
            "Legendary Boss Drop. Equip in [BOOTS] slot.",
            ItemType.Boots, ItemTier.Legendary, new Color(0.96f, 0.62f, 0.24f),
            stackable: false, maxStack: 1, maxHpBonus: 18, maxStaBonus: 12, speedBonus: 0.44f, modularType: 6, modularColor: 2);

        // เติมข้อมูล Modular 3D + คลาส ให้ไอเทมที่โหลดมาจาก Resources/Items + ลงทะเบียนเซ็ตที่เหลือครบทั้ง 18 เซ็ต (6 Type x 3 Color) และอาวุธ 14 แบบ!
        RegisterAdditionalWeaponsAndRemainingArmorSets();
        AssignModularVisualFallbackToLoadedAssets();
    }

    private static void RegisterAdditionalWeaponsAndRemainingArmorSets()
    {
        // ==================== อาวุธเพิ่มเติมสำหรับสายดาบใหญ่ (7 แบบ) & สายเวทย์ (7 แบบ) ====================
        RegisterOrUpdate("iron_sword", "Iron GreatSword",
            "Standard iron greatsword for vanguard warriors. +5 ATK.",
            "Drops from Early Monsters or buy in Shop [G]. [GreatSword Only]",
            ItemType.Weapon, ItemTier.Normal, new Color(0.82f, 0.85f, 0.88f),
            false, 1, damageBonus: 5, reqClass: CombatClassType.GreatSword, wepArch: WeaponArchetype.GreatSword, wepVisId: ModularArmorVisualController.WeaponIronSword);

        RegisterOrUpdate("bronze_warblade", "Bronze Heavy Warblade",
            "Wide cleaving bronze greatsword with rugged balance. +6 ATK, +2 Max HP.",
            "Drops from Early Monsters & Starter Camps or buy in Shop [G]. [GreatSword Only]",
            ItemType.Weapon, ItemTier.Normal, new Color(0.84f, 0.66f, 0.42f),
            false, 1, damageBonus: 6, maxHpBonus: 2, reqClass: CombatClassType.GreatSword, wepArch: WeaponArchetype.GreatSword, wepVisId: ModularArmorVisualController.WeaponBronzeWarblade);

        RegisterOrUpdate("steel_claymore", "Knight's Steel Claymore",
            "Fine tempered silver-blue claymore with sapphire pommel. +8 ATK, +2 STA.",
            "Rare drop from Frontier Monsters & Shop [G] (Lv.8+). [GreatSword Only]",
            ItemType.Weapon, ItemTier.Rare, new Color(0.22f, 0.68f, 1.00f),
            false, 1, damageBonus: 8, maxStaBonus: 2, reqClass: CombatClassType.GreatSword, wepArch: WeaponArchetype.GreatSword, wepVisId: ModularArmorVisualController.WeaponSteelClaymore);

        RegisterOrUpdate("obsidian_cleaver", "Minotaur Twin-Edge Greataxe",
            "Brutal double-bladed magma-forged battleaxe. +10 ATK, +5 Max HP.",
            "Rare drop from Frontier Monsters & Mini-Bosses or Shop [G] (Lv.8+). [GreatSword Only]",
            ItemType.Weapon, ItemTier.Rare, new Color(0.28f, 0.66f, 1.00f),
            false, 1, damageBonus: 10, maxHpBonus: 5, reqClass: CombatClassType.GreatSword, wepArch: WeaponArchetype.GreatSword, wepVisId: ModularArmorVisualController.WeaponMinotaurWaraxe);

        RegisterOrUpdate("runed_whetstone", "Runed Crystal GreatSword",
            "Split runic greatsword with pulsing arcane amethyst core. +13 ATK, +4 STA.",
            "Epic drop from Elite Frontier Camps & Bosses. [GreatSword Only]",
            ItemType.Weapon, ItemTier.Epic, new Color(0.78f, 0.28f, 0.96f),
            false, 1, damageBonus: 13, maxStaBonus: 4, reqClass: CombatClassType.GreatSword, wepArch: WeaponArchetype.GreatSword, wepVisId: ModularArmorVisualController.WeaponRunedGreatsword);

        RegisterOrUpdate("sovereign_greatsword_shard", "Sovereign Flame GreatSword",
            "Colossal dragonwing blade burning with magma embers. +19 ATK, +8 Max HP, +6 STA.",
            "Legendary Boss Drop. [GreatSword Only]",
            ItemType.Weapon, ItemTier.Legendary, new Color(1.00f, 0.65f, 0.10f),
            false, 1, damageBonus: 19, maxHpBonus: 8, maxStaBonus: 6, reqClass: CombatClassType.GreatSword, wepArch: WeaponArchetype.GreatSword, wepVisId: ModularArmorVisualController.WeaponInfernoSkyfang);

        RegisterOrUpdate("boss_death_scythe", "Death Sovereign Scythe",
            "Mythic amethyst crescent reaper scythe harvesting souls. +21 ATK, +8 STA.",
            "Legendary World Boss Drop. [GreatSword Only]",
            ItemType.Weapon, ItemTier.Legendary, new Color(1.00f, 0.56f, 0.18f),
            false, 1, damageBonus: 21, maxStaBonus: 8, reqClass: CombatClassType.GreatSword, wepArch: WeaponArchetype.GreatSword, wepVisId: ModularArmorVisualController.WeaponDeathScythe);

        // --- อาวุธสายเวทย์ (7 แบบ — Mage Only) ---
        RegisterOrUpdate("apprentice_arcane_staff", "Apprentice Oak Staff",
            "Carved oak arcane staff topped with an azure mana crystal. +5 ATK, +2 STA.",
            "Starter Mage weapon. Drops from Early Monsters or Shop [G]. [Mage Only]",
            ItemType.Weapon, ItemTier.Normal, new Color(0.68f, 0.84f, 0.96f),
            false, 1, damageBonus: 5, maxStaBonus: 2, reqClass: CombatClassType.Magic, wepArch: WeaponArchetype.MagicStaff, wepVisId: ModularArmorVisualController.WeaponApprenticeStaff);

        RegisterOrUpdate("emerald_wand_staff", "Emerald Nature Staff",
            "Verdant woodland staff channeling brisk emerald mana. +6 ATK, +4 STA.",
            "Drops from Early Monsters & Camps or Shop [G]. [Mage Only]",
            ItemType.Weapon, ItemTier.Normal, new Color(0.56f, 0.90f, 0.66f),
            false, 1, damageBonus: 6, maxStaBonus: 4, reqClass: CombatClassType.Magic, wepArch: WeaponArchetype.MagicStaff, wepVisId: ModularArmorVisualController.WeaponDruidStaff);

        RegisterOrUpdate("astral_crystal_staff", "Astral Crystal Scepter",
            "Silver-gold scepter crowned by an orbiting sapphire crystal. +8 ATK, +5 STA.",
            "Rare drop from Frontier Monsters or Shop [G] (Lv.8+). [Mage Only]",
            ItemType.Weapon, ItemTier.Rare, new Color(0.24f, 0.72f, 1.00f),
            false, 1, damageBonus: 8, maxStaBonus: 5, reqClass: CombatClassType.Magic, wepArch: WeaponArchetype.MagicStaff, wepVisId: ModularArmorVisualController.WeaponAstralStaff);

        RegisterOrUpdate("frostspire_rod", "Frostspire Ice Rod",
            "Twin-pronged glacier spire humming with freezing arcane power. +10 ATK, +6 STA.",
            "Rare drop from Frontier Monsters & Mini-Bosses or Shop [G] (Lv.8+). [Mage Only]",
            ItemType.Weapon, ItemTier.Rare, new Color(0.36f, 0.84f, 1.00f),
            false, 1, damageBonus: 10, maxStaBonus: 6, reqClass: CombatClassType.Magic, wepArch: WeaponArchetype.MagicStaff, wepVisId: ModularArmorVisualController.WeaponFrostspireRod);

        RegisterOrUpdate("voidweaver_staff", "Voidweaver Eclipse Staff",
            "Obsidian crescent staff cradling a pulsing purple void sphere. +14 ATK, +8 STA.",
            "Epic drop from Elite Frontier Camps & Bosses. [Mage Only]",
            ItemType.Weapon, ItemTier.Epic, new Color(0.76f, 0.30f, 0.98f),
            false, 1, damageBonus: 14, maxStaBonus: 8, reqClass: CombatClassType.Magic, wepArch: WeaponArchetype.MagicStaff, wepVisId: ModularArmorVisualController.WeaponVoidweaverStaff);

        RegisterOrUpdate("skyfire_meteor_staff", "Skyfire Solar Staff",
            "Legendary solar phoenix staff ringed by twin blazing meteor halos. +19 ATK, +10 STA.",
            "Legendary World Boss Drop. [Mage Only]",
            ItemType.Weapon, ItemTier.Legendary, new Color(1.00f, 0.62f, 0.14f),
            false, 1, damageBonus: 19, maxStaBonus: 10, reqClass: CombatClassType.Magic, wepArch: WeaponArchetype.MagicStaff, wepVisId: ModularArmorVisualController.WeaponSkyfireStaff);

        RegisterOrUpdate("astral_sovereign_scepter", "Astral Sovereign Scepter",
            "Celestial diamond-wing scepter with counter-rotating starlight rings. +21 ATK, +12 STA.",
            "Legendary World Boss Drop. [Mage Only]",
            ItemType.Weapon, ItemTier.Legendary, new Color(0.98f, 0.78f, 0.24f),
            false, 1, damageBonus: 21, maxStaBonus: 12, reqClass: CombatClassType.Magic, wepArch: WeaponArchetype.MagicStaff, wepVisId: ModularArmorVisualController.WeaponStarlightScepter);

        // ==================== คลาสสำหรับโล่ (Warrior) vs ตำรา/ลูกแก้วเวทย์ (Mage) ====================
        SetItemClass("wooden_buckler", CombatClassType.GreatSword);
        SetItemClass("guardian_kite_shield", CombatClassType.GreatSword);
        SetItemClass("aegis_tower_shield", CombatClassType.GreatSword);
        SetItemClass("dragonscale_bulwark", CombatClassType.GreatSword);
        SetItemClass("boss_soul_eater_bulwark", CombatClassType.GreatSword);

        SetItemClass("frostvoid_spirit_orb", CombatClassType.Magic);
        SetItemClass("sovereign_arcane_grimoire", CombatClassType.Magic);
        SetItemClass("souleater_arcane_codex", CombatClassType.Magic);
        SetItemClass("boneyard_astral_tome", CombatClassType.Magic);

        // กำหนดคลาสให้เซ็ตเกราะที่ลงทะเบียนไว้แล้วด้านบน
        SetClassOnIds(CombatClassType.GreatSword,
            "novice_helm", "hunter_vest", "leather_bracers", "scout_belt", "leather_greaves", "traveler_boots",
            "iron_helm", "chainmail_cuirass", "iron_gauntlets", "guardian_belt", "plated_greaves", "iron_sabatons",
            "valkyrie_helm", "knights_crest", "valkyrie_gauntlets", "royal_warbelt", "valkyrie_greaves", "valkyrie_boots",
            "sovereign_helm", "dragon_slayer_relic", "sovereign_gauntlets", "sovereign_belt", "sovereign_war_greaves", "sovereign_boots");

        SetClassOnIds(CombatClassType.Magic,
            "acolyte_chest", "acolyte_boots",
            "arcane_hood", "arcane_raiment", "arcane_bracers", "arcane_sash", "arcane_greaves", "arcane_boots",
            "shadow_helm", "shadow_chest", "shadow_gloves", "shadow_belt", "shadow_legs", "shadow_boots",
            "astral_sovereign_helm", "astral_sovereign_plate", "astral_sovereign_gloves", "astral_sovereign_belt", "astral_sovereign_legs", "astral_sovereign_boots");

        // เติมชิ้นที่ขาดของ Acolyte (Type 1 Color 3 - Mage Normal)
        RegisterOrUpdate("acolyte_helm", "Acolyte Apprentice Hood", "Light mage cap. +4 HP, +2 STA, +1 DEF.", "Normal drop & Shop [G]. [Mage Only]",
            ItemType.Helmet, ItemTier.Normal, new Color(0.74f, 0.84f, 0.92f), false, 1, maxHpBonus: 4, maxStaBonus: 2, defBonus: 1, modularType: 1, modularColor: 3, reqClass: CombatClassType.Magic);
        RegisterOrUpdate("acolyte_gloves", "Acolyte Silk Wraps", "Light woven bracers. +3 HP, +3 STA, +1 DEF.", "Normal drop & Shop [G]. [Mage Only]",
            ItemType.Gloves, ItemTier.Normal, new Color(0.74f, 0.84f, 0.92f), false, 1, maxHpBonus: 3, maxStaBonus: 3, defBonus: 1, modularType: 1, modularColor: 3, reqClass: CombatClassType.Magic);
        RegisterOrUpdate("acolyte_belt", "Acolyte Cloth Sash", "Simple mana cord belt. +3 HP, +3 STA.", "Normal drop & Shop [G]. [Mage Only]",
            ItemType.Belt, ItemTier.Normal, new Color(0.74f, 0.84f, 0.92f), false, 1, maxHpBonus: 3, maxStaBonus: 3, modularType: 1, modularColor: 3, reqClass: CombatClassType.Magic);
        RegisterOrUpdate("acolyte_legs", "Acolyte Cloth Leggings", "Flexible caster leggings. +4 HP, +3 STA, +0.12 SPD.", "Normal drop & Shop [G]. [Mage Only]",
            ItemType.Pants, ItemTier.Normal, new Color(0.74f, 0.84f, 0.92f), false, 1, maxHpBonus: 4, maxStaBonus: 3, speedBonus: 0.12f, modularType: 1, modularColor: 3, reqClass: CombatClassType.Magic);

        // ==================== ลงทะเบียนอีก 10 เซ็ตที่เหลือให้ครบ 18/18 เซ็ตของแพ็ค GanzSe! ====================
        // Normal: Type 1 Color 2 (Warrior) & Type 2 Color 3 (Mage)
        RegisterFullArmorSet6("militia", "Militia Scout", ItemTier.Normal, CombatClassType.GreatSword, 1, 2, hpBase: 5, staBase: 2, defBase: 1, spdBase: 0.10f);
        RegisterFullArmorSet6("initiate", "Initiate Mystic", ItemTier.Normal, CombatClassType.Magic, 2, 3, hpBase: 4, staBase: 3, defBase: 1, spdBase: 0.12f);

        // Rare: Type 2 Color 2 (Warrior), Type 3 Color 1 (Warrior), Type 3 Color 2 (Mage)
        RegisterFullArmorSet6("sentinel", "Bronze Sentinel", ItemTier.Rare, CombatClassType.GreatSword, 2, 2, hpBase: 10, staBase: 4, defBase: 2, spdBase: 0.18f);
        RegisterFullArmorSet6("templar", "Templar Steel", ItemTier.Rare, CombatClassType.GreatSword, 3, 1, hpBase: 12, staBase: 4, defBase: 2, spdBase: 0.18f);
        RegisterFullArmorSet6("runekeeper", "Runekeeper", ItemTier.Rare, CombatClassType.Magic, 3, 2, hpBase: 9, staBase: 6, defBase: 2, spdBase: 0.20f);

        // Epic: Type 4 Color 1 (Warrior), Type 5 Color 1 (Warrior), Type 4 Color 3 (Mage), Type 5 Color 3 (Mage)
        RegisterFullArmorSet6("crusader", "Crusader Plate", ItemTier.Epic, CombatClassType.GreatSword, 4, 1, hpBase: 18, staBase: 6, defBase: 3, spdBase: 0.26f);
        RegisterFullArmorSet6("berserker", "Berserker Warlord", ItemTier.Epic, CombatClassType.GreatSword, 5, 1, hpBase: 17, staBase: 8, defBase: 3, spdBase: 0.30f);
        RegisterFullArmorSet6("battlemage", "Astral Battlemage", ItemTier.Epic, CombatClassType.Magic, 4, 3, hpBase: 15, staBase: 9, defBase: 3, spdBase: 0.28f);
        RegisterFullArmorSet6("frostvoid", "Frostvoid Mystic", ItemTier.Epic, CombatClassType.Magic, 5, 3, hpBase: 14, staBase: 10, defBase: 3, spdBase: 0.32f);

        // Legendary Boss Drop: Type 6 Color 1 (Warrior)
        RegisterFullArmorSet6("titan", "Titan Conqueror", ItemTier.Legendary, CombatClassType.GreatSword, 6, 1, hpBase: 28, staBase: 10, defBase: 5, spdBase: 0.38f);
    }

    private static void RegisterFullArmorSet6(
        string idPrefix, string setTitle, ItemTier tier, CombatClassType cls,
        byte modType, byte modColor, int hpBase, int staBase, int defBase, float spdBase)
    {
        Color col = ItemData.GetTierColor(tier);
        string clsTag = cls == CombatClassType.Magic ? "[Mage Only]" : "[GreatSword Only]";
        string dropSrc = tier switch
        {
            ItemTier.Legendary => "Legendary World Boss Drop.",
            ItemTier.Epic => "Epic drop from Elite Frontier Camps & Bosses.",
            ItemTier.Rare => "Rare drop from Frontier Monsters & Mini-Bosses.",
            _ => "Normal drop from Early Monsters & Starter Camps."
        };
        int chestAtk = tier == ItemTier.Legendary ? 2 : (tier == ItemTier.Epic ? 1 : 0);

        RegisterOrUpdate($"{idPrefix}_helm", $"{setTitle} Helm", $"{setTitle} modular headgear. +{hpBase} HP, +{defBase} DEF.", $"{dropSrc} {clsTag}",
            ItemType.Helmet, tier, col, false, 1, maxHpBonus: hpBase, maxStaBonus: staBase / 2, defBonus: defBase, modularType: modType, modularColor: modColor, reqClass: cls);

        RegisterOrUpdate($"{idPrefix}_chest", $"{setTitle} Chestplate", $"{setTitle} modular chest armor. +{hpBase + 6} HP, +{defBase + 1} DEF.", $"{dropSrc} {clsTag}",
            ItemType.Armor, tier, col, false, 1, damageBonus: chestAtk, maxHpBonus: hpBase + 6, maxStaBonus: staBase, defBonus: defBase + 1, modularType: modType, modularColor: modColor, reqClass: cls);

        RegisterOrUpdate($"{idPrefix}_gloves", $"{setTitle} Gloves", $"{setTitle} modular gauntlets. +{hpBase - 2} HP, +{staBase} STA, +{defBase} DEF.", $"{dropSrc} {clsTag}",
            ItemType.Gloves, tier, col, false, 1, maxHpBonus: Mathf.Max(2, hpBase - 2), maxStaBonus: staBase, defBonus: defBase, modularType: modType, modularColor: modColor, reqClass: cls);

        RegisterOrUpdate($"{idPrefix}_belt", $"{setTitle} Belt", $"{setTitle} modular battle belt. +{hpBase} HP, +{staBase} STA.", $"{dropSrc} {clsTag}",
            ItemType.Belt, tier, col, false, 1, maxHpBonus: hpBase, maxStaBonus: staBase, defBonus: Mathf.Max(1, defBase - 1), modularType: modType, modularColor: modColor, reqClass: cls);

        RegisterOrUpdate($"{idPrefix}_legs", $"{setTitle} Legguards", $"{setTitle} modular leg armor. +{hpBase} HP, +{staBase + 2} STA, +{spdBase:0.00} SPD.", $"{dropSrc} {clsTag}",
            ItemType.Pants, tier, col, false, 1, maxHpBonus: hpBase, maxStaBonus: staBase + 2, speedBonus: spdBase, modularType: modType, modularColor: modColor, reqClass: cls);

        RegisterOrUpdate($"{idPrefix}_boots", $"{setTitle} Boots", $"{setTitle} modular boots. +{Mathf.Max(3, hpBase - 1)} HP, +{staBase + 1} STA, +{spdBase + 0.02f:0.00} SPD.", $"{dropSrc} {clsTag}",
            ItemType.Boots, tier, col, false, 1, maxHpBonus: Mathf.Max(3, hpBase - 1), maxStaBonus: staBase + 1, speedBonus: spdBase + 0.02f, modularType: modType, modularColor: modColor, reqClass: cls);
    }

    private static void SetItemClass(string id, CombatClassType cls)
    {
        if (_byId != null && _byId.TryGetValue(id, out var item) && item != null)
        {
            item.requiredClass = cls;
            item.isClassRestricted = true;
        }
    }

    private static void SetClassOnIds(CombatClassType cls, params string[] ids)
    {
        for (int i = 0; i < ids.Length; i++) SetItemClass(ids[i], cls);
    }

    private static void AssignModularVisualFallbackToLoadedAssets()
    {
        foreach (var kv in _byId)
        {
            ItemData item = kv.Value;
            if (item == null || item.modularArmorType > 0) continue;
            if (!item.IsArmorCategorySlot()) continue;

            item.modularArmorType = item.tier switch
            {
                ItemTier.Legendary => (byte)6,
                ItemTier.Epic => (byte)4,
                ItemTier.Rare => (byte)2,
                _ => (byte)1
            };
            item.modularArmorColor = item.itemId.IndexOf("death", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                                     item.itemId.IndexOf("unknown", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                                     item.itemId.IndexOf("frost", System.StringComparison.OrdinalIgnoreCase) >= 0
                ? (byte)2
                : (byte)1;
        }
    }

    private static void RegisterOrUpdate(
        string id,
        string displayName,
        string description,
        string obtainGuide,
        ItemType type,
        ItemTier tier,
        Color worldColor,
        bool stackable,
        int maxStack,
        int healAmount = 0,
        int staminaRestore = 0,
        int atkBuffBonus = 0,
        float atkBuffDuration = 0f,
        int damageBonus = 0,
        int maxHpBonus = 0,
        int maxStaBonus = 0,
        int defBonus = 0,
        float speedBonus = 0f,
        float critBonus = 0f,
        byte modularType = 0,
        byte modularColor = 1,
        CombatClassType? reqClass = null,
        WeaponArchetype? wepArch = null,
        byte wepVisId = 0)
    {
        if (!_byId.TryGetValue(id, out ItemData item) || item == null)
        {
            item = ScriptableObject.CreateInstance<ItemData>();
            item.name = displayName.Replace(" ", "").Replace("'", "");
            item.itemId = id;
            _byId[id] = item;
        }

        item.displayName = displayName;
        item.description = description;
        item.obtainAndUseGuide = obtainGuide;
        item.type = type;
        item.tier = tier;
        item.worldColor = worldColor;
        item.stackable = stackable;
        item.maxStack = maxStack;
        item.healAmount = healAmount;
        item.staminaRestoreAmount = staminaRestore;
        item.attackBuffBonus = atkBuffBonus;
        item.attackBuffDuration = atkBuffDuration;
        item.damageBonus = damageBonus;
        item.maxHealthBonus = maxHpBonus;
        item.maxStaminaBonus = maxStaBonus;
        item.defenseBonus = defBonus;
        item.moveSpeedBonus = speedBonus;
        item.critChanceBonus = critBonus;
        item.modularArmorType = modularType;
        item.modularArmorColor = modularColor;
        if (wepVisId > 0) item.modularWeaponVisualId = wepVisId;
        if (reqClass.HasValue)
        {
            item.requiredClass = reqClass.Value;
            item.isClassRestricted = true;
        }
        if (wepArch.HasValue) item.weaponArchetype = wepArch.Value;
        item.droppable = true;
    }
}
