using System;
using System.Collections.Generic;
using UnityEngine;

[Serializable]
public struct CraftIngredient
{
    public string itemId;
    public int quantity;

    public CraftIngredient(string id, int qty)
    {
        itemId = id;
        quantity = Mathf.Max(1, qty);
    }
}

[Serializable]
public sealed class CraftingRecipe
{
    public string recipeId;
    public string displayNameEn;
    public string displayNameTh;
    public string descriptionEn;
    public string descriptionTh;
    public string resultItemId;
    public int resultQuantity;
    public int goldCost;
    public int requiredLevel;
    public CraftIngredient[] ingredients;

    public ItemData ResolveResultItem() => string.IsNullOrEmpty(resultItemId) ? null : ItemRegistry.Get(resultItemId);
}

/// <summary>
/// ระบบปรุงยา &amp; หลอมวัตถุดิบ (Alchemy &amp; Forge Crafting System):
///   - ปลดล็อกการใช้งานจริงให้วัตถุดิบดรอปจากมอนสเตอร์และบอสทั้ง 10 ชิ้น:
///     slime_gel, goblin_charm, turtle_carapace, orc_war_tusk, troll_blood_vial, golem_stone_core,
///     boss_minotaur_horn, boss_void_core, boss_soul_essence, boss_ember_scale
///   - ออกแบบให้ไม่มีช่องโหว่ Arbitrage (มูลค่าขายคืนของผลลัพธ์ <= ราคาวัตถุดิบ + ค่าหลอม Gold เสมอ)
/// </summary>
public static class CraftingCatalog
{
    private static readonly List<CraftingRecipe> s_recipes = new List<CraftingRecipe>
    {
        new CraftingRecipe
        {
            recipeId = "craft_healing_potion_x2",
            displayNameEn = "Alchemical Healing Potion x2",
            displayNameTh = "ปรุงยาฟื้นพลังชีวิต x2",
            descriptionEn = "Distill Slime Gel into 2 Healing Potions (saves 55G vs buying!).",
            descriptionTh = "สกัดเจลสไลม์เป็นยาเลือด 2 ขวด (ประหยัดกว่าซื้อร้าน 55G!)",
            resultItemId = "health_potion",
            resultQuantity = 2,
            goldCost = 15,
            requiredLevel = 1,
            ingredients = new[]
            {
                new CraftIngredient("slime_gel", 2)
            }
        },
        new CraftingRecipe
        {
            recipeId = "craft_stamina_elixir_x2",
            displayNameEn = "Alchemical Stamina Elixir x2",
            displayNameTh = "ปรุงยาฟื้นสตามิน่า x2",
            descriptionEn = "Brew Goblin Charm & Turtle Carapace into 2 Stamina Elixirs.",
            descriptionTh = "ผสมเครื่องรางก็อบลินและกระดองเต่าเป็นยาสตามิน่า 2 ขวด",
            resultItemId = "stamina_elixir",
            resultQuantity = 2,
            goldCost = 25,
            requiredLevel = 3,
            ingredients = new[]
            {
                new CraftIngredient("goblin_charm", 2),
                new CraftIngredient("turtle_carapace", 1)
            }
        },
        new CraftingRecipe
        {
            recipeId = "craft_battle_oil",
            displayNameEn = "Reinforced Battle Oil (+10 ATK)",
            displayNameTh = "หลอมน้ำมันลับอาวุธ (+10 ATK / 60 วิ)",
            descriptionEn = "Refine Orc War Tusks & Slime Gel into +10 ATK Combat Oil.",
            descriptionTh = "หลอมเขี้ยวสงครามออร์คกับเจลสไลม์เป็นน้ำมันเพิ่มพลังโจมตี +10 ATK",
            resultItemId = "reinforced_greatsword_oil",
            resultQuantity = 1,
            goldCost = 15,
            requiredLevel = 5,
            ingredients = new[]
            {
                new CraftIngredient("orc_war_tusk", 2),
                new CraftIngredient("slime_gel", 1)
            }
        },
        new CraftingRecipe
        {
            recipeId = "craft_purify_elixir_x2",
            displayNameEn = "Purify Elixir x2 (Boss Curse Cleanse)",
            displayNameTh = "ปรุงยาล้างคำสาปบอส x2",
            descriptionEn = "Purify Troll Blood & Turtle Carapace to cleanse Boss Curse, Burn, Chill & Soul Drain!",
            descriptionTh = "สกัดโลหิตโทรลล์กับกระดองเต่า ล้างคำสาป/พิษ/ไฟไหม้จากบอสทันที + ฮีล 15% + กันสถานะ 3 วิ!",
            resultItemId = "purify_elixir",
            resultQuantity = 2,
            goldCost = 15,
            requiredLevel = 8,
            ingredients = new[]
            {
                new CraftIngredient("troll_blood_vial", 2),
                new CraftIngredient("turtle_carapace", 1)
            }
        },
        new CraftingRecipe
        {
            recipeId = "craft_forge_catalyst",
            displayNameEn = "Forge Catalyst (+2.5 Bars & +10% Enhance)",
            displayNameTh = "หลอมหินเสริมตีบวก (+2.5 ขีด & +10% โอกาสสำเร็จ)",
            descriptionEn = "Slot into Blacksmith Enhancement to fill +2.5 Boost Bars AND add +10% flat success rate!",
            descriptionTh = "ใช้ใส่ช่องวัตถุดิบที่ช่างตีเหล็กเพื่อเติมหลอด +2.5 ขีด พร้อมบวกโอกาสตีบวกสำเร็จเพิ่มตรงๆ +10%!",
            resultItemId = "forge_catalyst",
            resultQuantity = 1,
            goldCost = 90,
            requiredLevel = 12,
            ingredients = new[]
            {
                new CraftIngredient("golem_stone_core", 1),
                new CraftIngredient("orc_war_tusk", 1)
            }
        },
        new CraftingRecipe
        {
            recipeId = "craft_sovereign_catalyst",
            displayNameEn = "Sovereign Forge Catalyst (+4.0 Bars & +15%)",
            displayNameTh = "หลอมหินตีบวกจักรพรรดิ (+4.0 ขีด & +15% โอกาสสำเร็จ)",
            descriptionEn = "Boss-grade Catalyst: fills +4.0 Boost Bars AND grants +15% flat enhancement success!",
            descriptionTh = "หินตีบวกระดับบอส: เติมหลอด Boost ทันที +4.0 ขีด พร้อมโบนัสโอกาสตีบวกสำเร็จ +15%!",
            resultItemId = "sovereign_forge_catalyst",
            resultQuantity = 1,
            goldCost = 180,
            requiredLevel = 18,
            ingredients = new[]
            {
                new CraftIngredient("boss_minotaur_horn", 1),
                new CraftIngredient("boss_void_core", 1)
            }
        },
        new CraftingRecipe
        {
            recipeId = "craft_dragonfire_elixir",
            displayNameEn = "Dragonfire Soul Elixir (+18 ATK / 90s + Full Cleanse)",
            displayNameTh = "โอสถเพลิงมังกรวิญญาณ (+18 ATK / 90 วิ + ล้างสถานะ + ฮีล 90)",
            descriptionEn = "Ultimate Boss Raid Elixir brewed from Soul Essence & Ember Dragon Scale!",
            descriptionTh = "สุดยอดน้ำยาล่าบอสจากแก่นวิญญาณและเกล็ดมังกรเพลิง: +18 ATK นาน 90 วิ, ฮีล +90 HP และล้างคำสาปทันที!",
            resultItemId = "dragonfire_elixir",
            resultQuantity = 2,
            goldCost = 80,
            requiredLevel = 22,
            ingredients = new[]
            {
                new CraftIngredient("boss_soul_essence", 1),
                new CraftIngredient("boss_ember_scale", 1)
            }
        },
        // ============================================================
        // ENDGAME MYTHIC FORGING RECIPES (Lv.45-55 — Gold Sink + Boss Mats)
        // ============================================================
        new CraftingRecipe
        {
            recipeId = "craft_mythic_solar_greatsword",
            displayNameEn = "Forge: Solar Sovereign Greatsword [Mythic]",
            displayNameTh = "หลอมดาบใหญ่อัศวินสุริยัน [ระดับ Mythic]",
            descriptionEn = "Endgame Mythic Knight Weapon (+30 ATK, +12 STA, Solar Sovereign Set).",
            descriptionTh = "อาวุธระดับ Mythic สายอัศวิน (+30 ATK, +12 STA, เซ็ตอัศวินสุริยัน 2/4 ชิ้น)",
            resultItemId = "mythic_solar_greatsword",
            resultQuantity = 1,
            goldCost = 3200,
            requiredLevel = 45,
            ingredients = new[]
            {
                new CraftIngredient("sovereign_forge_catalyst", 2),
                new CraftIngredient("boss_ember_scale", 2),
                new CraftIngredient("boss_minotaur_horn", 1)
            }
        },
        new CraftingRecipe
        {
            recipeId = "craft_mythic_astral_scepter",
            displayNameEn = "Forge: Astral Sovereign Scepter [Mythic]",
            displayNameTh = "หลอมคทาจอมเวทดารา [ระดับ Mythic]",
            descriptionEn = "Endgame Mythic Mage Weapon (+34 ATK, +18 STA, Astral Sovereign Set).",
            descriptionTh = "อาวุธระดับ Mythic สายจอมเวท (+34 ATK, +18 STA, เซ็ตจอมเวทดารา 2/4 ชิ้น)",
            resultItemId = "mythic_astral_scepter",
            resultQuantity = 1,
            goldCost = 3200,
            requiredLevel = 45,
            ingredients = new[]
            {
                new CraftIngredient("sovereign_forge_catalyst", 2),
                new CraftIngredient("boss_soul_essence", 2),
                new CraftIngredient("boss_void_core", 1)
            }
        },
        new CraftingRecipe
        {
            recipeId = "craft_mythic_solar_plate",
            displayNameEn = "Forge: Solar Sovereign Plate [Mythic]",
            displayNameTh = "หลอมเกราะอัศวินสุริยัน [ระดับ Mythic]",
            descriptionEn = "Endgame Mythic Armor (+62 HP, +14 STA, +10 DEF, Solar Sovereign Set).",
            descriptionTh = "เกราะระดับ Mythic (+62 HP, +14 STA, +10 DEF, เซ็ตอัศวินสุริยัน 2/4 ชิ้น)",
            resultItemId = "mythic_solar_plate",
            resultQuantity = 1,
            goldCost = 2600,
            requiredLevel = 50,
            ingredients = new[]
            {
                new CraftIngredient("sovereign_forge_catalyst", 2),
                new CraftIngredient("boss_minotaur_horn", 2)
            }
        },
        new CraftingRecipe
        {
            recipeId = "craft_mythic_astral_vestments",
            displayNameEn = "Forge: Astral Sovereign Vestments [Mythic]",
            displayNameTh = "หลอมเสื้อคลุมจอมเวทดารา [ระดับ Mythic]",
            descriptionEn = "Endgame Mythic Mage Armor (+48 HP, +22 STA, +8 DEF, Astral Sovereign Set).",
            descriptionTh = "เสื้อคลุมระดับ Mythic (+48 HP, +22 STA, +8 DEF, เซ็ตจอมเวทดารา 2/4 ชิ้น)",
            resultItemId = "mythic_astral_vestments",
            resultQuantity = 1,
            goldCost = 2600,
            requiredLevel = 50,
            ingredients = new[]
            {
                new CraftIngredient("sovereign_forge_catalyst", 2),
                new CraftIngredient("boss_void_core", 2)
            }
        },
        new CraftingRecipe
        {
            recipeId = "craft_mythic_solar_aegis",
            displayNameEn = "Forge: Solar Sovereign Aegis [Mythic]",
            displayNameTh = "หลอมโล่อัศวินสุริยัน [ระดับ Mythic]",
            descriptionEn = "Endgame Mythic Shield (+48 HP, +16 STA, +9 DEF, +3 ATK, Solar Sovereign Set).",
            descriptionTh = "โล่ระดับ Mythic (+48 HP, +16 STA, +9 DEF, +3 ATK, เซ็ตอัศวินสุริยัน 2/4 ชิ้น)",
            resultItemId = "mythic_solar_aegis",
            resultQuantity = 1,
            goldCost = 2400,
            requiredLevel = 48,
            ingredients = new[]
            {
                new CraftIngredient("sovereign_forge_catalyst", 2),
                new CraftIngredient("boss_ember_scale", 1),
                new CraftIngredient("boss_minotaur_horn", 1)
            }
        },
        new CraftingRecipe
        {
            recipeId = "craft_mythic_solar_greaves",
            displayNameEn = "Forge: Solar Sovereign Greaves [Mythic]",
            displayNameTh = "หลอมสนับแข้งอัศวินสุริยัน [ระดับ Mythic]",
            descriptionEn = "Endgame Mythic Greaves (+42 HP, +18 STA, +6 DEF, +0.50 SPD, Solar Sovereign Set).",
            descriptionTh = "กางเกง/รองเท้าระดับ Mythic (+42 HP, +18 STA, +6 DEF, +0.50 SPD, เซ็ตอัศวินสุริยัน)",
            resultItemId = "mythic_solar_greaves",
            resultQuantity = 1,
            goldCost = 2200,
            requiredLevel = 48,
            ingredients = new[]
            {
                new CraftIngredient("sovereign_forge_catalyst", 2),
                new CraftIngredient("boss_ember_scale", 2)
            }
        },
        new CraftingRecipe
        {
            recipeId = "craft_mythic_astral_codex",
            displayNameEn = "Forge: Astral Sovereign Codex [Mythic]",
            displayNameTh = "หลอมคัมภีร์จอมเวทดารา [ระดับ Mythic]",
            descriptionEn = "Endgame Mythic Focus (+36 HP, +22 STA, +7 DEF, +3 ATK, Astral Sovereign Set).",
            descriptionTh = "คัมภีร์/โล่เวทระดับ Mythic (+36 HP, +22 STA, +7 DEF, +3 ATK, เซ็ตจอมเวทดารา)",
            resultItemId = "mythic_astral_codex",
            resultQuantity = 1,
            goldCost = 2400,
            requiredLevel = 48,
            ingredients = new[]
            {
                new CraftIngredient("sovereign_forge_catalyst", 2),
                new CraftIngredient("boss_soul_essence", 1),
                new CraftIngredient("boss_void_core", 1)
            }
        },
        new CraftingRecipe
        {
            recipeId = "craft_mythic_astral_boots",
            displayNameEn = "Forge: Astral Sovereign Boots [Mythic]",
            displayNameTh = "หลอมรองเท้าจอมเวทดารา [ระดับ Mythic]",
            descriptionEn = "Endgame Mythic Boots (+34 HP, +24 STA, +5 DEF, +0.58 SPD, Astral Sovereign Set).",
            descriptionTh = "รองเท้าเวทระดับ Mythic (+34 HP, +24 STA, +5 DEF, +0.58 SPD, เซ็ตจอมเวทดารา)",
            resultItemId = "mythic_astral_boots",
            resultQuantity = 1,
            goldCost = 2200,
            requiredLevel = 48,
            ingredients = new[]
            {
                new CraftIngredient("sovereign_forge_catalyst", 2),
                new CraftIngredient("boss_soul_essence", 2)
            }
        }
    };

    private static Dictionary<string, CraftingRecipe> s_byId;

    public static IReadOnlyList<CraftingRecipe> Recipes => s_recipes;

    public static bool TryGetRecipe(string recipeId, out CraftingRecipe recipe)
    {
        if (s_byId == null)
        {
            s_byId = new Dictionary<string, CraftingRecipe>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < s_recipes.Count; i++)
            {
                if (s_recipes[i] != null && !string.IsNullOrEmpty(s_recipes[i].recipeId))
                    s_byId[s_recipes[i].recipeId] = s_recipes[i];
            }
        }
        if (string.IsNullOrEmpty(recipeId))
        {
            recipe = null;
            return false;
        }
        return s_byId.TryGetValue(recipeId, out recipe);
    }

    public static bool IsForgeCatalyst(ItemData item)
    {
        if (item == null || string.IsNullOrEmpty(item.itemId)) return false;
        return item.itemId == "forge_catalyst" || item.itemId == "sovereign_forge_catalyst";
    }
}
