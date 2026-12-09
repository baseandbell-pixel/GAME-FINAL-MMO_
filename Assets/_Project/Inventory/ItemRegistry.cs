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
    private static bool _rodLanguageHooked;

    // อัตราดรอปพื้นฐานของหีบสมบัติประจำแคมป์: 70% / 22% / 8% / 0%
    public const float NormalChance = 0.70f;
    public const float CommonChance = 0.70f;
    public const float RareChance = 0.22f;
    public const float EpicChance = 0.08f;
    public const float LegendaryChance = 0.00f;

    // อัตราดรอปพื้นฐานของมอนสเตอร์ทั่วไป: 79% / 17% / 4% / 0%
    public const float EnemyNormalChance = 0.79f;
    public const float EnemyRareChance = 0.17f;
    public const float EnemyEpicChance = 0.04f;
    public const float EnemyLegendaryChance = 0.00f;

    // อัตราดรอปพื้นฐานของบอสและหีบบอส: 36% Normal, 36% Rare, 18% Epic, 10% Legendary (Heroic/Mythic+ กล่องการันตีทอง 1 ชิ้น + ของแดง 5%)
    public const float BossNormalChance = 0.36f;
    public const float BossRareChance = 0.36f;
    public const float BossEpicChance = 0.18f;
    public const float BossLegendaryChance = 0.10f;

    // รายชื่อไอเทมระดับ Normal (ตัด basic_iron_scraps, old_key, wolf_pelt ออกตามข้อกำหนด — ครบทั้ง GreatSword + Mage)
    private static readonly string[] NormalIds =
    {
        "health_potion",
        "iron_sword",
        "apprentice_arcane_staff",
        "wooden_buckler",
        "hunter_vest",
        "leather_greaves"
    };

    // รายชื่อไอเทมระดับ Rare (ครบทั้ง GreatSword + Mage)
    private static readonly string[] RareIds =
    {
        "stamina_elixir",
        "reinforced_greatsword_oil",
        "steel_claymore",
        "astral_crystal_staff",
        "guardian_kite_shield",
        "chainmail_cuirass",
        "plated_greaves"
    };

    // รายชื่อไอเทมระดับ Epic (ครบทั้ง GreatSword + Mage)
    private static readonly string[] EpicIds =
    {
        "runed_whetstone",
        "sovereign_arcane_grimoire",
        "frostvoid_spirit_orb",
        "aegis_tower_shield",
        "knights_crest",
        "valkyrie_greaves"
    };

    // รายชื่อไอเทมระดับ Legendary (ครบทั้ง GreatSword + Mage)
    private static readonly string[] LegendaryIds =
    {
        "sovereign_greatsword_shard",
        "souleater_arcane_codex",
        "skyfire_meteor_staff",
        "boneyard_astral_tome",
        "dragonscale_bulwark",
        "dragon_slayer_relic",
        "sovereign_war_greaves"
    };

    // รายชื่อไอเทมระดับ Mythic Endgame Lv.30-80 (เซ็ตอัศวินสุริยัน + เซ็ตจอมเวทดารา)
    private static readonly string[] MythicIds =
    {
        "mythic_solar_greatsword",
        "mythic_solar_aegis",
        "mythic_solar_plate",
        "mythic_solar_greaves",
        "mythic_astral_scepter",
        "mythic_astral_codex",
        "mythic_astral_vestments",
        "mythic_astral_boots"
    };

    // รีเซ็ตแคชเมื่อเริ่ม Subsystem ใหม่ใน Unity Editor
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        _byId = null;
        _rodLanguageHooked = false;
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
        if (_byId.TryGetValue(itemId, out var item))
        {
            // ป้องกันกรณีเปลี่ยนฉากแล้ว runtime ScriptableObject ถูก Destroy (Self-Healing!)
            if (item == null)
            {
                _byId = null;
                EnsureLoaded();
                _byId.TryGetValue(itemId, out item);
            }
            if (item != null) return item;
        }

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
    /// คืนค่าไอเทมรางวัลที่ตรงกับคลาสของผู้เล่นปัจจุบัน (#5):
    /// เช่น หากเควสต์ตั้งรางวัลเป็นดาบใหญ่แต่ผู้เล่นเล่น Elara (สายเวทย์) จะแปลงเป็นไม้คทา/ตำราเวทย์ระดับเดียวกันให้ทันที
    /// </summary>
    public static ItemData ResolveClassMatchedReward(ItemData baseReward)
    {
        if (baseReward == null) return null;
        if (baseReward.GetEquipmentSlot() != EquipmentSlotType.Sword) return baseReward;

        var local = PlayerCombat.Local;
        bool isMage = local != null && local.IsSpawned
            ? local.IsMageCaster
            : (CharacterProfileManager.ActiveCharacterId == CharacterIdentityId.Elara);

        bool itemIsMage = baseReward.requiredClass == CombatClassType.Magic ||
                          baseReward.weaponArchetype == WeaponArchetype.MagicStaff;
        if (isMage == itemIsMage) return baseReward;

        EnsureLoaded();
        if (isMage)
        {
            string mageId = baseReward.tier switch
            {
                ItemTier.Mythic => "mythic_astral_scepter",
                ItemTier.Legendary => "skyfire_meteor_staff",
                ItemTier.Epic => "sovereign_arcane_grimoire",
                ItemTier.Rare => "astral_crystal_staff",
                _ => "apprentice_arcane_staff"
            };
            var mapped = Get(mageId);
            if (mapped != null) return mapped;
        }
        else
        {
            string swordId = baseReward.tier switch
            {
                ItemTier.Mythic => "mythic_solar_greatsword",
                ItemTier.Legendary => "sovereign_greatsword_shard",
                ItemTier.Epic => "runed_whetstone",
                ItemTier.Rare => "steel_claymore",
                _ => "iron_sword"
            };
            var mapped = Get(swordId);
            if (mapped != null) return mapped;
        }

        // ค้นหาอาวุธในคลังที่ตรงคลาสและระดับใกล้เคียงที่สุดเป็นตัวสำรอง
        ItemData fallback = null;
        foreach (var kv in _byId)
        {
            var candidate = kv.Value;
            if (candidate == null || candidate.GetEquipmentSlot() != EquipmentSlotType.Sword) continue;
            bool candMage = candidate.requiredClass == CombatClassType.Magic ||
                            candidate.weaponArchetype == WeaponArchetype.MagicStaff;
            if (candMage != isMage) continue;
            if (candidate.tier == baseReward.tier) return candidate;
            if (fallback == null) fallback = candidate;
        }
        return fallback != null ? fallback : baseReward;
    }

    /// <summary>
    /// สุ่มเลือกไอเทม 1 ชิ้นจากระดับความหายาก (ItemTier) ที่ระบุ
    /// </summary>
    public static ItemData GetRandomItemOfTier(ItemTier tier) => GetRandomItemOfTier(tier, null);

    public static ItemData GetRandomItemOfTier(ItemTier tier, System.Random rng)
    {
        EnsureLoaded();
        string[] pool = tier switch
        {
            ItemTier.Normal => NormalIds,
            ItemTier.Rare => RareIds,
            ItemTier.Epic => EpicIds,
            ItemTier.Legendary => LegendaryIds,
            ItemTier.Mythic => MythicIds,
            _ => NormalIds
        };
        int idx = rng != null ? rng.Next(0, pool.Length) : Random.Range(0, pool.Length);
        string chosenId = pool[idx];
        return Get(chosenId);
    }

    /// <summary>
    /// สุ่มดรอปไอเทมตามตารางมาตรฐานของแคมป์/หีบสมบัติทั่วไป (60% Normal, 27% Rare, 13% Epic — ไม่ดรอป Legendary!)
    /// </summary>
    public static ItemData RollTieredLoot(out ItemTier rolledTier, float? fixedRoll01 = null)
    {
        EnsureLoaded();
        float roll = fixedRoll01.HasValue ? Mathf.Clamp01(fixedRoll01.Value) : Random.value;

        if (roll < NormalChance)
            rolledTier = ItemTier.Normal;
        else if (roll < NormalChance + RareChance)
            rolledTier = ItemTier.Rare;
        else
            rolledTier = ItemTier.Epic;

        return GetRandomItemOfTier(rolledTier);
    }

    /// <summary>
    /// สุ่มดรอปไอเทมตามตารางบอสที่ปรับสมดุลใหม่ (30% Normal, 38% Rare, 22% Epic, 10% Legendary)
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
        EnsureFishingRodItemsRegistered();
        EnsureFishingConsumablesRegistered();
        Debug.Log($"[ItemRegistry] Loaded {_byId.Count} active item definitions across 4 Rarity Tiers (Junk items excluded).");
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

        RegisterOrUpdate("hunter_vest", "Hunter Chestplate",
            "Light reinforced chest armor for martial mobility. +6 Max HP, +1 Defense.",
            "Drops from Starter Camps or buy from Safe Zone Merchant [G]. Enhance at Safe Zone Blacksmith NPC [G] (+0 ATK).",
            ItemType.Armor, ItemTier.Normal, new Color(0.80f, 0.83f, 0.86f),
            stackable: false, maxStack: 1, damageBonus: 0, maxHpBonus: 6, defBonus: 1);

        RegisterOrUpdate("leather_greaves", "Leather Greaves",
            "Flexible combat leg guards. +4 Max HP, +3 Max Stamina, +0.10 Move Speed.",
            "Drops from Starter Camps or buy from Safe Zone Merchant [G]. Enhance at Safe Zone Blacksmith NPC [G] (+0 ATK).",
            ItemType.Pants, ItemTier.Normal, new Color(0.76f, 0.80f, 0.84f),
            stackable: false, maxStack: 1, damageBonus: 0, maxHpBonus: 4, maxStaBonus: 3, speedBonus: 0.10f);

        // ============================================================
        // 2. RARE TIER (สีฟ้า - ลดค่าพลังลง 50%, ตัด % CRIT ออก, ชุดป้องกัน ATK = +0)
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

        RegisterOrUpdate("chainmail_cuirass", "Reinforced Chainmail Armor",
            "Heavy chainmail chestplate. +13 Max HP, +3 Max Stamina, +2 Defense.",
            "Drops from Camps & Boss. Equip in [ARMOR] slot for sturdy Max HP and physical mitigation (+0 ATK).",
            ItemType.Armor, ItemTier.Rare, new Color(0.24f, 0.70f, 1.00f),
            stackable: false, maxStack: 1, damageBonus: 0, maxHpBonus: 13, maxStaBonus: 3, defBonus: 2);

        RegisterOrUpdate("plated_greaves", "Plated Greaves",
            "Steel-plated greaves. +8 Max HP, +5 Max Stamina, +0.18 Move Speed.",
            "Drops from Camps & Boss. Equip in [PANTS] slot for faster footwork and dodge endurance (+0 ATK).",
            ItemType.Pants, ItemTier.Rare, new Color(0.22f, 0.66f, 0.96f),
            stackable: false, maxStack: 1, damageBonus: 0, maxHpBonus: 8, maxStaBonus: 5, speedBonus: 0.18f);

        // ============================================================
        // 3. EPIC TIER (สีม่วง - ลดค่าพลังลง 50%, ตัด % CRIT ออก, ชุดป้องกันเพดาน ATK <= +1)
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

        RegisterOrUpdate("knights_crest", "Royal Knight's Armor",
            "Epic plate armor of the Royal Guard. +22 Max HP, +6 Max Stamina, +3 Defense, +1 Attack.",
            "Epic drop from Frontier Camps & Boss. Equip in [ARMOR] slot for heavy defense (Role Cap: +1 ATK max).",
            ItemType.Armor, ItemTier.Epic, new Color(0.75f, 0.32f, 0.98f),
            stackable: false, maxStack: 1, damageBonus: 1, maxHpBonus: 22, maxStaBonus: 6, defBonus: 3);

        RegisterOrUpdate("valkyrie_greaves", "Valkyrie Vanguard Pants",
            "Winged battle greaves. +14 Max HP, +8 Max Stamina, +0.28 Move Speed.",
            "Epic drop from Frontier Camps & Boss. Equip in [PANTS] slot for superior martial agility (+0 ATK).",
            ItemType.Pants, ItemTier.Epic, new Color(0.76f, 0.30f, 0.96f),
            stackable: false, maxStack: 1, damageBonus: 0, maxHpBonus: 14, maxStaBonus: 8, speedBonus: 0.28f);

        // ============================================================
        // 4. LEGENDARY TIER (สีทอง - ลดค่าพลังลง 50%, ตัด % CRIT ออก, ชุดป้องกันเพดาน ATK <= +2)
        // ============================================================
        RegisterOrUpdate("sovereign_greatsword_shard", "Sovereign GreatSword",
            "Mythic blade of the Sovereign King. +19 Attack Damage, +6 Max Stamina.",
            "Legendary drop from Boss Sovereign Golem. Equip in [WEAPON] slot (+2 ATK/level when enhanced).",
            ItemType.Weapon, ItemTier.Legendary, new Color(1.00f, 0.65f, 0.10f),
            stackable: false, maxStack: 1, damageBonus: 19, maxStaBonus: 6, critBonus: 0f);

        RegisterOrUpdate("dragonscale_bulwark", "Dragonscale Bulwark Shield",
            "Forged from ancient dragon scales. +29 Max HP, +11 Max Stamina, +5 Defense, +2 Attack.",
            "Legendary drop from Boss Sovereign Golem. Equip in [SHIELD] slot for top fortification (Role Cap: +2 ATK max).",
            ItemType.Shield, ItemTier.Legendary, new Color(1.00f, 0.74f, 0.14f),
            stackable: false, maxStack: 1, damageBonus: 2, maxHpBonus: 29, maxStaBonus: 11, defBonus: 5);

        RegisterOrUpdate("dragon_slayer_relic", "Dragon-Slayer Chestplate",
            "Legendary dragonfire plate armor. +36 Max HP, +9 Max Stamina, +5 Defense, +2 Attack.",
            "Legendary drop from Boss Sovereign Golem. Equip in [ARMOR] slot for peak survivability (Role Cap: +2 ATK max).",
            ItemType.Armor, ItemTier.Legendary, new Color(1.00f, 0.78f, 0.12f),
            stackable: false, maxStack: 1, damageBonus: 2, maxHpBonus: 36, maxStaBonus: 9, defBonus: 5);

        RegisterOrUpdate("sovereign_war_greaves", "Sovereign War Greaves",
            "Legendary greaves of the Sovereign. +24 Max HP, +12 Max Stamina, +0.40 Move Speed.",
            "Legendary drop from Boss Sovereign Golem. Equip in [PANTS] slot for top speed and endurance (+0 ATK).",
            ItemType.Pants, ItemTier.Legendary, new Color(1.00f, 0.70f, 0.12f),
            stackable: false, maxStack: 1, damageBonus: 0, maxHpBonus: 24, maxStaBonus: 12, speedBonus: 0.40f);

        // ============================================================
        // 5. ALCHEMY & FORGE CRAFTING EXCLUSIVES (ปลดล็อกคุณค่าวัตถุดิบมอนสเตอร์และบอสทั้ง 10 ชิ้น!)
        // ============================================================
        RegisterOrUpdate("forge_catalyst", "Forge Catalyst Stone",
            "Alchemical catalyst: fills +2.50 Boost Bars & +10% Enhance rate at Blacksmith [G], OR click [Use] in bag for +12 ATK (180s) & +20 STA temper buff!",
            "Craft at Town Merchant [G] or Salvage gear. Attach in Blacksmith [G] Forge list or press [Use] for a 3-min ATK temper.",
            ItemType.CraftingMaterial, ItemTier.Epic, new Color(0.76f, 0.36f, 1.00f),
            stackable: true, maxStack: 20);

        RegisterOrUpdate("sovereign_forge_catalyst", "Sovereign Forge Catalyst",
            "Mythic catalyst: fills +4.00 Boost Bars & +15% Enhance rate at Blacksmith [G], OR click [Use] in bag for +24 ATK (240s), +40 STA & +35% HP heal!",
            "Craft at Town Merchant [G] or Salvage Epic/Legendary gear. Attach in Blacksmith [G] Forge list or press [Use] for a 4-min Sovereign temper.",
            ItemType.CraftingMaterial, ItemTier.Legendary, new Color(1.00f, 0.76f, 0.18f),
            stackable: true, maxStack: 20);

        RegisterOrUpdate("dragonfire_elixir", "Dragonfire Soul Elixir",
            "Legendary raid elixir brewed from Soul Dragon Essence & Ember Scale. Restores +90 HP, cleanses ALL Boss Curses (3s immunity), and grants +18 ATK for 90s!",
            "Craft at Safe Zone Merchant [G] -> [CRAFT] tab. Equip on Hotbar [2-7] for Heroic/Mythic World Boss raids.",
            ItemType.Consumable, ItemTier.Legendary, new Color(1.00f, 0.42f, 0.16f),
            stackable: true, maxStack: 10, healAmount: 90, atkBuffBonus: 18, atkBuffDuration: 90f);

        // ============================================================
        // 6. MYTHIC ENDGAME GEAR SETS (Lv.30-80 — ต่อยอด 3: Solar Sovereign + Astral Sovereign)
        // ============================================================
        RegisterOrUpdate("mythic_solar_greatsword", "Solar Sovereign Greatsword",
            "Mythic Endgame blade (Solar Sovereign Set). +30 ATK, +12 Max Stamina. Pair 2/4 pieces for Solar Sovereign Set Bonus!",
            "Drop from Mythic+ World Bosses or Forge at Safe Zone Merchant [G] -> [CRAFT]. (+3 ATK/level + Awakening +11..+15).",
            ItemType.Weapon, ItemTier.Mythic, new Color(1.00f, 0.30f, 0.48f),
            stackable: false, maxStack: 1, damageBonus: 30, maxStaBonus: 12,
            reqClass: CombatClassType.GreatSword, archetype: WeaponArchetype.GreatSword, fallbackIconFromId: "sovereign_greatsword_shard");

        RegisterOrUpdate("mythic_solar_aegis", "Solar Sovereign Aegis",
            "Mythic Endgame tower shield (Solar Sovereign Set). +48 Max HP, +16 Max Stamina, +9 Defense, +3 ATK.",
            "Drop from Mythic+ World Bosses. Pair 2/4 pieces for Solar Sovereign Set Bonus!",
            ItemType.Shield, ItemTier.Mythic, new Color(1.00f, 0.34f, 0.50f),
            stackable: false, maxStack: 1, damageBonus: 3, maxHpBonus: 48, maxStaBonus: 16, defBonus: 9,
            fallbackIconFromId: "dragonscale_bulwark");

        RegisterOrUpdate("mythic_solar_plate", "Solar Sovereign Plate",
            "Mythic Endgame chestplate (Solar Sovereign Set). +62 Max HP, +14 Max Stamina, +10 Defense, +3 ATK.",
            "Drop from Mythic+ World Bosses or Forge at Safe Zone Merchant [G] -> [CRAFT].",
            ItemType.Armor, ItemTier.Mythic, new Color(1.00f, 0.30f, 0.48f),
            stackable: false, maxStack: 1, damageBonus: 3, maxHpBonus: 62, maxStaBonus: 14, defBonus: 10,
            fallbackIconFromId: "dragon_slayer_relic");

        RegisterOrUpdate("mythic_solar_greaves", "Solar Sovereign Greaves",
            "Mythic Endgame greaves (Solar Sovereign Set). +42 Max HP, +18 Max Stamina, +6 Defense, +0.50 Move Speed.",
            "Drop from Mythic+ World Bosses. Pair 2/4 pieces for Solar Sovereign Set Bonus!",
            ItemType.Pants, ItemTier.Mythic, new Color(1.00f, 0.34f, 0.50f),
            stackable: false, maxStack: 1, maxHpBonus: 42, maxStaBonus: 18, defBonus: 6, speedBonus: 0.50f,
            fallbackIconFromId: "sovereign_war_greaves");

        RegisterOrUpdate("mythic_astral_scepter", "Astral Sovereign Scepter",
            "Mythic Endgame arcane staff (Astral Sovereign Set). +34 ATK, +18 Max Stamina. Pair 2/4 pieces for Astral Sovereign Set Bonus!",
            "Drop from Mythic+ World Bosses or Forge at Safe Zone Merchant [G] -> [CRAFT]. (+3 ATK/level + Awakening +11..+15).",
            ItemType.Weapon, ItemTier.Mythic, new Color(0.92f, 0.30f, 1.00f),
            stackable: false, maxStack: 1, damageBonus: 34, maxStaBonus: 18,
            reqClass: CombatClassType.Magic, archetype: WeaponArchetype.MagicStaff, fallbackIconFromId: "skyfire_meteor_staff");

        RegisterOrUpdate("mythic_astral_codex", "Astral Sovereign Codex",
            "Mythic Endgame focus grimoire (Astral Sovereign Set). +36 Max HP, +22 Max Stamina, +7 Defense, +3 ATK.",
            "Drop from Mythic+ World Bosses. Pair 2/4 pieces for Astral Sovereign Set Bonus!",
            ItemType.Shield, ItemTier.Mythic, new Color(0.88f, 0.34f, 1.00f),
            stackable: false, maxStack: 1, damageBonus: 3, maxHpBonus: 36, maxStaBonus: 22, defBonus: 7,
            fallbackIconFromId: "dragonscale_bulwark");

        RegisterOrUpdate("mythic_astral_vestments", "Astral Sovereign Vestments",
            "Mythic Endgame mage robe (Astral Sovereign Set). +48 Max HP, +22 Max Stamina, +8 Defense, +3 ATK.",
            "Drop from Mythic+ World Bosses or Forge at Safe Zone Merchant [G] -> [CRAFT].",
            ItemType.Armor, ItemTier.Mythic, new Color(0.92f, 0.30f, 1.00f),
            stackable: false, maxStack: 1, damageBonus: 3, maxHpBonus: 48, maxStaBonus: 22, defBonus: 8,
            fallbackIconFromId: "dragon_slayer_relic");

        RegisterOrUpdate("mythic_astral_boots", "Astral Sovereign Boots",
            "Mythic Endgame arcane boots (Astral Sovereign Set). +34 Max HP, +24 Max Stamina, +5 Defense, +0.58 Move Speed.",
            "Drop from Mythic+ World Bosses. Pair 2/4 pieces for Astral Sovereign Set Bonus!",
            ItemType.Pants, ItemTier.Mythic, new Color(0.88f, 0.34f, 1.00f),
            stackable: false, maxStack: 1, maxHpBonus: 34, maxStaBonus: 24, defBonus: 5, speedBonus: 0.58f,
            fallbackIconFromId: "sovereign_war_greaves");

        // ============================================================
        // 7. MYSTIC TIER ORES & LIGHT / DARK ENDGAME SETS (ระดับลึกลับ — เซตแสง & เซตมืด)
        // ============================================================
        EnsureMysticItemsRegistered();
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
        CombatClassType? reqClass = null,
        WeaponArchetype? archetype = null,
        string fallbackIconFromId = null)
    {
        if (!_byId.TryGetValue(id, out ItemData item) || item == null)
        {
            item = ScriptableObject.CreateInstance<ItemData>();
            item.hideFlags = HideFlags.HideAndDontSave; // ป้องกัน Unity ลบทิ้งเมื่อเปลี่ยนฉาก Lobby -> Dev_Kulpat!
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
        item.droppable = true;
        if (reqClass.HasValue) item.requiredClass = reqClass.Value;
        if (archetype.HasValue) item.weaponArchetype = archetype.Value;
        if (item.icon == null && !string.IsNullOrEmpty(fallbackIconFromId) && _byId.TryGetValue(fallbackIconFromId, out var donor) && donor != null && donor.icon != null)
            item.icon = donor.icon;
    }

    public static Sprite GetOrCreateFishingRodIcon(ItemTier tier)
    {
        Color accent = tier switch
        {
            ItemTier.Rare => new Color(0.28f, 0.78f, 1.0f, 1f),
            ItemTier.Epic => new Color(0.78f, 0.36f, 1.0f, 1f),
            ItemTier.Legendary => new Color(1.0f, 0.80f, 0.22f, 1f),
            _ => new Color(0.84f, 0.72f, 0.44f, 1f)
        };
        const int sz = 128;
        var tex = new Texture2D(sz, sz, TextureFormat.RGBA32, false);
        tex.filterMode = FilterMode.Bilinear;
        Color[] px = new Color[sz * sz];
        Color wood = Color.Lerp(new Color(0.60f, 0.39f, 0.20f, 1f), accent, 0.42f);
        Color handle = new Color(0.28f, 0.16f, 0.09f, 1f);
        Color lineCol = new Color(0.90f, 0.96f, 1f, 0.92f);
        Color bobRed = new Color(0.95f, 0.22f, 0.20f, 1f);
        Color bobWhite = new Color(0.98f, 0.97f, 0.92f, 1f);

        for (int i = 0; i < px.Length; i++) px[i] = Color.clear;

        void StampDot(float fx, float fy, float rad, Color col)
        {
            int minX = Mathf.Max(0, Mathf.FloorToInt(fx - rad - 1.5f));
            int maxX = Mathf.Min(sz - 1, Mathf.CeilToInt(fx + rad + 1.5f));
            int minY = Mathf.Max(0, Mathf.FloorToInt(fy - rad - 1.5f));
            int maxY = Mathf.Min(sz - 1, Mathf.CeilToInt(fy + rad + 1.5f));
            for (int y = minY; y <= maxY; y++)
            {
                for (int x = minX; x <= maxX; x++)
                {
                    float d = Vector2.Distance(new Vector2(x, y), new Vector2(fx, fy));
                    float a = Mathf.Clamp01(rad + 0.85f - d);
                    if (a <= 0f) continue;
                    Color dst = px[y * sz + x];
                    float srcA = col.a * a;
                    px[y * sz + x] = Color.Lerp(dst, new Color(col.r, col.g, col.b, Mathf.Max(dst.a, srcA)), a);
                }
            }
        }

        // วาดคันเบ็ดโค้งเฉียง 128x128 คมชัดระดับ HD
        for (int i = 0; i <= 200; i++)
        {
            float t = i / 200f;
            float cx = Mathf.Lerp(20f, 104f, t);
            float cy = Mathf.Lerp(20f, 108f, t) + Mathf.Sin(t * Mathf.PI) * 11f;
            float radius = t < 0.24f ? 5.8f : Mathf.Lerp(4.2f, 1.8f, t);
            Color c = t < 0.24f ? handle : (t > 0.82f ? accent : wood);
            StampDot(cx, cy, radius, c);
        }

        // รอกกลมตรงโคนคันเบ็ดพร้อมขอบทองเหลือง
        StampDot(44f, 40f, 10.5f, new Color(0.75f, 0.62f, 0.30f, 1f));
        StampDot(44f, 40f, 7.8f, accent);

        // สายเอ็นจากปลายคันลงมาหาทุ่น
        for (int i = 0; i <= 80; i++)
        {
            float t = i / 80f;
            StampDot(Mathf.Lerp(96f, 104f, t), Mathf.Lerp(40f, 106f, t), 1.1f, lineCol);
        }

        // ทุ่นตกปลาสีแดง/ขาว
        for (int y = 20; y <= 44; y++)
        {
            for (int x = 84; x <= 108; x++)
            {
                float d = Vector2.Distance(new Vector2(x, y), new Vector2(96f, 32f));
                if (d <= 9.6f)
                {
                    float a = Mathf.Clamp01(9.6f + 0.8f - d);
                    Color bc = y >= 32 ? bobRed : bobWhite;
                    px[y * sz + x] = new Color(bc.r, bc.g, bc.b, a);
                }
            }
        }

        tex.SetPixels(px);
        tex.Apply(false, true);
        return Sprite.Create(tex, new Rect(0, 0, sz, sz), new Vector2(0.5f, 0.5f), 128f);
    }

    public static void EnsureFishingRodItemsRegistered()
    {
        if (!_rodLanguageHooked)
        {
            _rodLanguageHooked = true;
            GameLocalization.LanguageChanged += OnFishingLocalizationChanged;
        }
        if (_byId == null) return;
        for (int i = 0; i < FishingCatalog.Rods.Length; i++)
        {
            var r = FishingCatalog.Rods[i];
            ItemTier tier = r.tier switch
            {
                1 => ItemTier.Rare,
                2 => ItemTier.Epic,
                3 => ItemTier.Legendary,
                4 => ItemTier.Mythic,
                5 => ItemTier.Mystic,
                _ => ItemTier.Normal
            };
            Color col = r.tier switch
            {
                1 => new Color(0.28f, 0.78f, 1.0f),
                2 => new Color(0.76f, 0.34f, 1.0f),
                3 => new Color(1.0f, 0.78f, 0.16f),
                4 => new Color(0.95f, 0.22f, 0.24f),
                5 => new Color(0.14f, 0.14f, 0.20f),
                _ => new Color(0.84f, 0.72f, 0.44f)
            };
            RegisterOrUpdate(
                r.rodId,
                GameLocalization.T(r.nameEn, r.nameTh),
                GameLocalization.T(r.descEn, r.descTh),
                GameLocalization.T(
                    "Put on Bottom Hotbar [2-7] or click [Use] in Bag (or press [K]) to hold rod. Cast into Crescent Lake!",
                    "ลากวางบนช่องลัดล่าง [2-7] กด [ใช้งาน] ในกระเป๋า หรือกด [K] เพื่อถือเบ็ดแล้วเหวี่ยงลงทะเลสาบ!"),
                ItemType.Consumable,
                tier,
                col,
                stackable: false,
                maxStack: 1);

            if (_byId.TryGetValue(r.rodId, out var rodItem) && rodItem != null)
            {
                rodItem.droppable = false;
                if (rodItem.icon == null)
                    rodItem.icon = GetOrCreateFishingRodIcon(tier);
            }
        }
    }

    private static void OnFishingLocalizationChanged()
    {
        EnsureMysticItemsRegistered();
        EnsureFishingRodItemsRegistered();
        EnsureFishingConsumablesRegistered();
    }

    public static void EnsureMysticItemsRegistered()
    {
        if (_byId == null) return;

        RegisterOrUpdate("ore_radiant_light",
            GameLocalization.T("Radiant Light Ore", "แร่แสงลึกลับ (Radiant Light Ore)"),
            GameLocalization.T(
                "Sacred golden ore used to forge Mystic [Light Set] gear at the Blacksmith (20 Ores + 50,000 G + Mythic gear).",
                "แร่ศักดิ์สิทธิ์สีทองสว่างสำหรับหลอมอุปกรณ์ระดับลึกลับ [เซตแสง] ที่ร้านตีบวก (ใช้ 20 ชิ้น + 50,000 G + อุปกรณ์ Mythic แดง)"),
            GameLocalization.T(
                "5% drop from Heroic / Mythic+ Boss Chests only.",
                "ดรอป 5% จากหีบบอสระดับยากขึ้นไป (Heroic / Mythic+) เท่านั้น"),
            ItemType.CraftingMaterial, ItemTier.Mystic, new Color(1.00f, 0.94f, 0.55f),
            stackable: true, maxStack: 99, fallbackIconFromId: "sovereign_forge_catalyst");

        RegisterOrUpdate("ore_abyssal_dark",
            GameLocalization.T("Abyssal Dark Ore", "แร่มืดลึกลับ (Abyssal Dark Ore)"),
            GameLocalization.T(
                "Abyssal obsidian ore used to forge Mystic [Dark Set] gear at the Blacksmith (20 Ores + 50,000 G + Mythic gear).",
                "แร่ทมิฬลึกลับสำหรับหลอมอุปกรณ์ระดับลึกลับ [เซตมืด] ที่ร้านตีบวก (ใช้ 20 ชิ้น + 50,000 G + อุปกรณ์ Mythic แดง)"),
            GameLocalization.T(
                "5% drop from Heroic / Mythic+ Boss Chests only.",
                "ดรอป 5% จากหีบบอสระดับยากขึ้นไป (Heroic / Mythic+) เท่านั้น"),
            ItemType.CraftingMaterial, ItemTier.Mystic, new Color(0.54f, 0.22f, 0.92f),
            stackable: true, maxStack: 99, fallbackIconFromId: "forge_catalyst");

        // ---- เซตแสงลึกลับ (Radiant Light Mystic Set) ----
        RegisterOrUpdate("mystic_light_greatsword",
            GameLocalization.T("Radiant Greatsword", "ดาบใหญ่แสงลึกลับ (Radiant Greatsword)"),
            GameLocalization.T(
                "Mystic [Light Set] Weapon: +44 ATK, +24 Max HP, +18 Max STA, +5% Crit (Equip 2/4 pcs for Light Set Bonus).",
                "อาวุธระดับลึกลับ [เซตแสง] +44 ATK, +24 Max HP, +18 Max STA, +5% Crit (สวม 2/4 ชิ้นรับโบนัสเซตแสงลึกลับ)"),
            GameLocalization.T(
                "Blacksmith [Mystic Forge]: 50,000 G + Radiant Light Ore x20 + Solar Sovereign Greatsword",
                "หลอมที่ร้านตีบวก [หลอมระดับลึกลับ]: 50,000 G + แร่แสง x20 + Solar Sovereign Greatsword"),
            ItemType.Weapon, ItemTier.Mystic, new Color(1.00f, 0.94f, 0.62f),
            stackable: false, maxStack: 1, damageBonus: 44, maxHpBonus: 24, maxStaBonus: 18, critBonus: 0.05f,
            reqClass: CombatClassType.GreatSword, archetype: WeaponArchetype.GreatSword, fallbackIconFromId: "mythic_solar_greatsword");

        RegisterOrUpdate("mystic_light_aegis",
            GameLocalization.T("Radiant Aegis", "โล่แสงลึกลับ (Radiant Aegis)"),
            GameLocalization.T(
                "Mystic [Light Set] Shield: +76 Max HP, +22 Max STA, +15 DEF, +6 ATK.",
                "โล่ระดับลึกลับ [เซตแสง] +76 Max HP, +22 Max STA, +15 DEF, +6 ATK"),
            GameLocalization.T(
                "Blacksmith [Mystic Forge]: 50,000 G + Radiant Light Ore x20 + Solar Sovereign Aegis",
                "หลอมที่ร้านตีบวก [หลอมระดับลึกลับ]: 50,000 G + แร่แสง x20 + Solar Sovereign Aegis"),
            ItemType.Shield, ItemTier.Mystic, new Color(1.00f, 0.92f, 0.58f),
            stackable: false, maxStack: 1, damageBonus: 6, maxHpBonus: 76, maxStaBonus: 22, defBonus: 15,
            fallbackIconFromId: "mythic_solar_aegis");

        RegisterOrUpdate("mystic_light_plate",
            GameLocalization.T("Radiant Plate", "ชุดเกราะแสงลึกลับ (Radiant Plate)"),
            GameLocalization.T(
                "Mystic [Light Set] Armor: +98 Max HP, +20 Max STA, +16 DEF, +6 ATK.",
                "เกราะระดับลึกลับ [เซตแสง] +98 Max HP, +20 Max STA, +16 DEF, +6 ATK"),
            GameLocalization.T(
                "Blacksmith [Mystic Forge]: 50,000 G + Radiant Light Ore x20 + Solar Sovereign Plate",
                "หลอมที่ร้านตีบวก [หลอมระดับลึกลับ]: 50,000 G + แร่แสง x20 + Solar Sovereign Plate"),
            ItemType.Armor, ItemTier.Mystic, new Color(1.00f, 0.95f, 0.65f),
            stackable: false, maxStack: 1, damageBonus: 6, maxHpBonus: 98, maxStaBonus: 20, defBonus: 16,
            fallbackIconFromId: "mythic_solar_plate");

        RegisterOrUpdate("mystic_light_greaves",
            GameLocalization.T("Radiant Greaves", "สนับแข้งแสงลึกลับ (Radiant Greaves)"),
            GameLocalization.T(
                "Mystic [Light Set] Greaves: +68 Max HP, +24 Max STA, +10 DEF, +0.60 Move SPD.",
                "กางเกงเกราะระดับลึกลับ [เซตแสง] +68 Max HP, +24 Max STA, +10 DEF, +0.60 Move SPD"),
            GameLocalization.T(
                "Blacksmith [Mystic Forge]: 50,000 G + Radiant Light Ore x20 + Solar Sovereign Greaves",
                "หลอมที่ร้านตีบวก [หลอมระดับลึกลับ]: 50,000 G + แร่แสง x20 + Solar Sovereign Greaves"),
            ItemType.Pants, ItemTier.Mystic, new Color(0.98f, 0.92f, 0.60f),
            stackable: false, maxStack: 1, maxHpBonus: 68, maxStaBonus: 24, defBonus: 10, speedBonus: 0.60f,
            fallbackIconFromId: "mythic_solar_greaves");

        RegisterOrUpdate("mystic_light_scepter",
            GameLocalization.T("Radiant Scepter", "คทาแสงลึกลับ (Radiant Scepter)"),
            GameLocalization.T(
                "Mystic [Light Set] Staff: +48 ATK, +28 Max STA, +20 Max HP, +5% Crit.",
                "คทาระดับลึกลับ [เซตแสง] +48 ATK, +28 Max STA, +20 Max HP, +5% Crit"),
            GameLocalization.T(
                "Blacksmith [Mystic Forge]: 50,000 G + Radiant Light Ore x20 + Astral Sovereign Scepter",
                "หลอมที่ร้านตีบวก [หลอมระดับลึกลับ]: 50,000 G + แร่แสง x20 + Astral Sovereign Scepter"),
            ItemType.Weapon, ItemTier.Mystic, new Color(1.00f, 0.94f, 0.62f),
            stackable: false, maxStack: 1, damageBonus: 48, maxHpBonus: 20, maxStaBonus: 28, critBonus: 0.05f,
            reqClass: CombatClassType.Magic, archetype: WeaponArchetype.MagicStaff, fallbackIconFromId: "mythic_astral_scepter");

        RegisterOrUpdate("mystic_light_codex",
            GameLocalization.T("Radiant Codex", "คัมภีร์แสงลึกลับ (Radiant Codex)"),
            GameLocalization.T(
                "Mystic [Light Set] Off-Hand: +62 Max HP, +28 Max STA, +12 DEF, +8 ATK.",
                "คัมภีร์ระดับลึกลับ [เซตแสง] +62 Max HP, +28 Max STA, +12 DEF, +8 ATK"),
            GameLocalization.T(
                "Blacksmith [Mystic Forge]: 50,000 G + Radiant Light Ore x20 + Astral Sovereign Codex",
                "หลอมที่ร้านตีบวก [หลอมระดับลึกลับ]: 50,000 G + แร่แสง x20 + Astral Sovereign Codex"),
            ItemType.Shield, ItemTier.Mystic, new Color(1.00f, 0.92f, 0.58f),
            stackable: false, maxStack: 1, damageBonus: 8, maxHpBonus: 62, maxStaBonus: 28, defBonus: 12,
            fallbackIconFromId: "mythic_astral_codex");

        RegisterOrUpdate("mystic_light_vestments",
            GameLocalization.T("Radiant Vestments", "อาภรณ์แสงลึกลับ (Radiant Vestments)"),
            GameLocalization.T(
                "Mystic [Light Set] Robe: +80 Max HP, +30 Max STA, +13 DEF, +6 ATK.",
                "อาภรณ์ระดับลึกลับ [เซตแสง] +80 Max HP, +30 Max STA, +13 DEF, +6 ATK"),
            GameLocalization.T(
                "Blacksmith [Mystic Forge]: 50,000 G + Radiant Light Ore x20 + Astral Sovereign Vestments",
                "หลอมที่ร้านตีบวก [หลอมระดับลึกลับ]: 50,000 G + แร่แสง x20 + Astral Sovereign Vestments"),
            ItemType.Armor, ItemTier.Mystic, new Color(1.00f, 0.95f, 0.65f),
            stackable: false, maxStack: 1, damageBonus: 6, maxHpBonus: 80, maxStaBonus: 30, defBonus: 13,
            fallbackIconFromId: "mythic_astral_vestments");

        RegisterOrUpdate("mystic_light_boots",
            GameLocalization.T("Radiant Boots", "รองเท้าแสงลึกลับ (Radiant Boots)"),
            GameLocalization.T(
                "Mystic [Light Set] Boots: +58 Max HP, +32 Max STA, +9 DEF, +0.68 Move SPD.",
                "รองเท้าระดับลึกลับ [เซตแสง] +58 Max HP, +32 Max STA, +9 DEF, +0.68 Move SPD"),
            GameLocalization.T(
                "Blacksmith [Mystic Forge]: 50,000 G + Radiant Light Ore x20 + Astral Sovereign Boots",
                "หลอมที่ร้านตีบวก [หลอมระดับลึกลับ]: 50,000 G + แร่แสง x20 + Astral Sovereign Boots"),
            ItemType.Pants, ItemTier.Mystic, new Color(0.98f, 0.92f, 0.60f),
            stackable: false, maxStack: 1, maxHpBonus: 58, maxStaBonus: 32, defBonus: 9, speedBonus: 0.68f,
            fallbackIconFromId: "mythic_astral_boots");

        // ---- เซตมืดลึกลับ (Abyssal Dark Mystic Set) ----
        RegisterOrUpdate("mystic_dark_greatsword",
            GameLocalization.T("Abyssal Greatsword", "ดาบใหญ่มืดลึกลับ (Abyssal Greatsword)"),
            GameLocalization.T(
                "Mystic [Dark Set] Weapon: +52 ATK, +20 Max STA, +10% Crit (Equip 2/4 pcs for Dark Set Bonus).",
                "อาวุธระดับลึกลับ [เซตมืด] +52 ATK, +20 Max STA, +10% Crit (สวม 2/4 ชิ้นรับโบนัสเซตมืดลึกลับ)"),
            GameLocalization.T(
                "Blacksmith [Mystic Forge]: 50,000 G + Abyssal Dark Ore x20 + Solar Sovereign Greatsword",
                "หลอมที่ร้านตีบวก [หลอมระดับลึกลับ]: 50,000 G + แร่มืด x20 + Solar Sovereign Greatsword"),
            ItemType.Weapon, ItemTier.Mystic, new Color(0.62f, 0.26f, 0.98f),
            stackable: false, maxStack: 1, damageBonus: 52, maxStaBonus: 20, critBonus: 0.10f,
            reqClass: CombatClassType.GreatSword, archetype: WeaponArchetype.GreatSword, fallbackIconFromId: "mythic_solar_greatsword");

        RegisterOrUpdate("mystic_dark_aegis",
            GameLocalization.T("Abyssal Aegis", "โล่มืดลึกลับ (Abyssal Aegis)"),
            GameLocalization.T(
                "Mystic [Dark Set] Shield: +56 Max HP, +26 Max STA, +11 DEF, +12 ATK, +4% Crit.",
                "โล่ระดับลึกลับ [เซตมืด] +56 Max HP, +26 Max STA, +11 DEF, +12 ATK, +4% Crit"),
            GameLocalization.T(
                "Blacksmith [Mystic Forge]: 50,000 G + Abyssal Dark Ore x20 + Solar Sovereign Aegis",
                "หลอมที่ร้านตีบวก [หลอมระดับลึกลับ]: 50,000 G + แร่มืด x20 + Solar Sovereign Aegis"),
            ItemType.Shield, ItemTier.Mystic, new Color(0.56f, 0.22f, 0.95f),
            stackable: false, maxStack: 1, damageBonus: 12, maxHpBonus: 56, maxStaBonus: 26, defBonus: 11, critBonus: 0.04f,
            fallbackIconFromId: "mythic_solar_aegis");

        RegisterOrUpdate("mystic_dark_plate",
            GameLocalization.T("Abyssal Plate", "ชุดเกราะมืดลึกลับ (Abyssal Plate)"),
            GameLocalization.T(
                "Mystic [Dark Set] Armor: +72 Max HP, +24 Max STA, +12 DEF, +12 ATK, +4% Crit.",
                "เกราะระดับลึกลับ [เซตมืด] +72 Max HP, +24 Max STA, +12 DEF, +12 ATK, +4% Crit"),
            GameLocalization.T(
                "Blacksmith [Mystic Forge]: 50,000 G + Abyssal Dark Ore x20 + Solar Sovereign Plate",
                "หลอมที่ร้านตีบวก [หลอมระดับลึกลับ]: 50,000 G + แร่มืด x20 + Solar Sovereign Plate"),
            ItemType.Armor, ItemTier.Mystic, new Color(0.58f, 0.24f, 0.96f),
            stackable: false, maxStack: 1, damageBonus: 12, maxHpBonus: 72, maxStaBonus: 24, defBonus: 12, critBonus: 0.04f,
            fallbackIconFromId: "mythic_solar_plate");

        RegisterOrUpdate("mystic_dark_greaves",
            GameLocalization.T("Abyssal Greaves", "สนับแข้งมืดลึกลับ (Abyssal Greaves)"),
            GameLocalization.T(
                "Mystic [Dark Set] Greaves: +50 Max HP, +28 Max STA, +7 DEF, +6 ATK, +0.72 Move SPD.",
                "กางเกงเกราะระดับลึกลับ [เซตมืด] +50 Max HP, +28 Max STA, +7 DEF, +6 ATK, +0.72 Move SPD"),
            GameLocalization.T(
                "Blacksmith [Mystic Forge]: 50,000 G + Abyssal Dark Ore x20 + Solar Sovereign Greaves",
                "หลอมที่ร้านตีบวก [หลอมระดับลึกลับ]: 50,000 G + แร่มืด x20 + Solar Sovereign Greaves"),
            ItemType.Pants, ItemTier.Mystic, new Color(0.52f, 0.20f, 0.92f),
            stackable: false, maxStack: 1, damageBonus: 6, maxHpBonus: 50, maxStaBonus: 28, defBonus: 7, speedBonus: 0.72f,
            fallbackIconFromId: "mythic_solar_greaves");

        RegisterOrUpdate("mystic_dark_scepter",
            GameLocalization.T("Abyssal Scepter", "คทามืดลึกลับ (Abyssal Scepter)"),
            GameLocalization.T(
                "Mystic [Dark Set] Staff: +58 ATK, +34 Max STA, +10% Crit.",
                "คทาระดับลึกลับ [เซตมืด] +58 ATK, +34 Max STA, +10% Crit"),
            GameLocalization.T(
                "Blacksmith [Mystic Forge]: 50,000 G + Abyssal Dark Ore x20 + Astral Sovereign Scepter",
                "หลอมที่ร้านตีบวก [หลอมระดับลึกลับ]: 50,000 G + แร่มืด x20 + Astral Sovereign Scepter"),
            ItemType.Weapon, ItemTier.Mystic, new Color(0.62f, 0.26f, 0.98f),
            stackable: false, maxStack: 1, damageBonus: 58, maxStaBonus: 34, critBonus: 0.10f,
            reqClass: CombatClassType.Magic, archetype: WeaponArchetype.MagicStaff, fallbackIconFromId: "mythic_astral_scepter");

        RegisterOrUpdate("mystic_dark_codex",
            GameLocalization.T("Abyssal Codex", "คัมภีร์มืดลึกลับ (Abyssal Codex)"),
            GameLocalization.T(
                "Mystic [Dark Set] Off-Hand: +44 Max HP, +34 Max STA, +8 DEF, +14 ATK, +4% Crit.",
                "คัมภีร์ระดับลึกลับ [เซตมืด] +44 Max HP, +34 Max STA, +8 DEF, +14 ATK, +4% Crit"),
            GameLocalization.T(
                "Blacksmith [Mystic Forge]: 50,000 G + Abyssal Dark Ore x20 + Astral Sovereign Codex",
                "หลอมที่ร้านตีบวก [หลอมระดับลึกลับ]: 50,000 G + แร่มืด x20 + Astral Sovereign Codex"),
            ItemType.Shield, ItemTier.Mystic, new Color(0.56f, 0.22f, 0.95f),
            stackable: false, maxStack: 1, damageBonus: 14, maxHpBonus: 44, maxStaBonus: 34, defBonus: 8, critBonus: 0.04f,
            fallbackIconFromId: "mythic_astral_codex");

        RegisterOrUpdate("mystic_dark_vestments",
            GameLocalization.T("Abyssal Vestments", "อาภรณ์มืดลึกลับ (Abyssal Vestments)"),
            GameLocalization.T(
                "Mystic [Dark Set] Robe: +60 Max HP, +36 Max STA, +9 DEF, +12 ATK, +4% Crit.",
                "อาภรณ์ระดับลึกลับ [เซตมืด] +60 Max HP, +36 Max STA, +9 DEF, +12 ATK, +4% Crit"),
            GameLocalization.T(
                "Blacksmith [Mystic Forge]: 50,000 G + Abyssal Dark Ore x20 + Astral Sovereign Vestments",
                "หลอมที่ร้านตีบวก [หลอมระดับลึกลับ]: 50,000 G + แร่มืด x20 + Astral Sovereign Vestments"),
            ItemType.Armor, ItemTier.Mystic, new Color(0.58f, 0.24f, 0.96f),
            stackable: false, maxStack: 1, damageBonus: 12, maxHpBonus: 60, maxStaBonus: 36, defBonus: 9, critBonus: 0.04f,
            fallbackIconFromId: "mythic_astral_vestments");

        RegisterOrUpdate("mystic_dark_boots",
            GameLocalization.T("Abyssal Boots", "รองเท้ามืดลึกลับ (Abyssal Boots)"),
            GameLocalization.T(
                "Mystic [Dark Set] Boots: +42 Max HP, +38 Max STA, +6 DEF, +6 ATK, +0.78 Move SPD.",
                "รองเท้าระดับลึกลับ [เซตมืด] +42 Max HP, +38 Max STA, +6 DEF, +6 ATK, +0.78 Move SPD"),
            GameLocalization.T(
                "Blacksmith [Mystic Forge]: 50,000 G + Abyssal Dark Ore x20 + Astral Sovereign Boots",
                "หลอมที่ร้านตีบวก [หลอมระดับลึกลับ]: 50,000 G + แร่มืด x20 + Astral Sovereign Boots"),
            ItemType.Pants, ItemTier.Mystic, new Color(0.52f, 0.20f, 0.92f),
            stackable: false, maxStack: 1, damageBonus: 6, maxHpBonus: 42, maxStaBonus: 38, defBonus: 6, speedBonus: 0.78f,
            fallbackIconFromId: "mythic_astral_boots");
    }

    public static Sprite GetOrCreateFishMealIcon(Color accent)
    {
        const int sz = 64;
        var tex = new Texture2D(sz, sz, TextureFormat.RGBA32, false);
        tex.filterMode = FilterMode.Bilinear;
        Color[] px = new Color[sz * sz];
        Color plateLight = new Color(0.92f, 0.86f, 0.72f, 1f);
        Color plateRim = new Color(0.54f, 0.38f, 0.22f, 1f);
        Color fishBody = Color.Lerp(new Color(0.96f, 0.68f, 0.34f, 1f), accent, 0.35f);
        Color fishBelly = new Color(0.98f, 0.90f, 0.70f, 1f);
        Color herb = new Color(0.32f, 0.82f, 0.38f, 1f);

        for (int y = 0; y < sz; y++)
        {
            for (int x = 0; x < sz; x++)
            {
                px[y * sz + x] = Color.clear;
                float dx = (x - 32f) / 23f;
                float dy = (y - 30f) / 18f;
                float plateD = dx * dx + dy * dy;
                if (plateD <= 1.0f)
                {
                    px[y * sz + x] = plateD > 0.76f ? plateRim : plateLight;
                }

                // Fish fillet / grilled fish silhouette centered on plate
                float fx = (x - 30f) / 14f;
                float fy = (y - 31f) / 8.5f;
                if (fx * fx + fy * fy <= 1.0f)
                {
                    px[y * sz + x] = y < 30 ? fishBelly : fishBody;
                }
                // Tail fin on right
                if (x >= 42 && x <= 51)
                {
                    float spread = (x - 41f) * 0.85f;
                    if (Mathf.Abs(y - 31f) <= spread)
                        px[y * sz + x] = accent;
                }
                // Herb garnish
                if ((x - 24) * (x - 24) + (y - 37) * (y - 37) <= 12)
                    px[y * sz + x] = herb;
            }
        }
        tex.SetPixels(px);
        tex.Apply(false, true);
        return Sprite.Create(tex, new Rect(0, 0, sz, sz), new Vector2(0.5f, 0.5f), 64f);
    }

    public static void EnsureFishingConsumablesRegistered()
    {
        if (_byId == null) return;

        void RegMeal(string id, string en, string th, ItemTier tier, Color col, int healHp, int sta, int atk, float dur)
        {
            string descEn = atk > 0
                ? $"Angler Kai's packed seafood bento. Restores +{healHp} HP, +{sta} Stamina, and grants +{atk} ATK for {dur:0}s!"
                : $"Angler Kai's hearty camp skewer. Restores +{healHp} HP & +{sta} Stamina!";
            string descTh = atk > 0
                ? $"ข้าวกล่องปลาปรุงพิเศษจากลุงไค! ฟื้น +{healHp} HP, +{sta} STA และบัฟโจมตี +{atk} ATK นาน {dur:0} วินาที"
                : $"ปลาย่างเสียบไม้ปรุงสำเร็จจากลุงไค ฟื้น +{healHp} HP และ +{sta} Stamina";
            string guide = GameLocalization.T(
                "Pack from caught fish inside Angler Kai [G]. Place on Hotbar [2-7] for Dungeon & Boss fights!",
                "ห่อจากปลาที่ตกได้ในสมุดลุงไค [G] วางบนช่องลัด [2-7] เพื่อพกไปสู้บอสในดันเจียน!");

            RegisterOrUpdate(
                id,
                GameLocalization.T(en, th),
                GameLocalization.T(descEn, descTh),
                guide,
                ItemType.Consumable,
                tier,
                col,
                stackable: true,
                maxStack: 20,
                healAmount: healHp,
                staminaRestore: sta,
                atkBuffBonus: atk,
                atkBuffDuration: dur);

            if (_byId.TryGetValue(id, out var mealItem) && mealItem != null && mealItem.icon == null)
                mealItem.icon = GetOrCreateFishMealIcon(col);
        }

        RegMeal("fish_meal_common", "Angler's Skewered Fish", "ปลาย่างเสียบไม้พกพา",
            ItemTier.Normal, new Color(0.82f, 0.86f, 0.88f), 45, 35, 0, 0f);
        RegMeal("fish_meal_uncommon", "Herbed Marsh Fillet", "สเต๊กปลาสมุนไพร",
            ItemTier.Normal, new Color(0.32f, 0.90f, 0.54f), 65, 45, 4, 60f);
        RegMeal("fish_meal_rare", "Glazed Deepfin Bento", "เบนโตะปลาน้ำลึกย่างซอส",
            ItemTier.Rare, new Color(0.28f, 0.74f, 1.00f), 95, 65, 8, 120f);
        RegMeal("fish_meal_epic", "Abyssal Feast Platter", "ชุดอาหารจ้าวทะเลเดือด",
            ItemTier.Epic, new Color(0.76f, 0.34f, 1.00f), 135, 85, 12, 150f);
        RegMeal("fish_meal_legendary", "Leviathan Imperial Feast", "กระยาหารจ้าวสมุทรจักรพรรดิ",
            ItemTier.Legendary, new Color(1.00f, 0.78f, 0.16f), 190, 110, 16, 180f);
    }
}
