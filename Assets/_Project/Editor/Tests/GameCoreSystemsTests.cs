using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

/// <summary>
/// ชุด Automated EditMode Unit Tests สำหรับระบบหลักของ GAME-FINAL-MMO
/// ครอบคลุม: Anti-Arbitrage (Shop &amp; Craft), วัตถุดิบมอนสเตอร์/บอสทั้ง 10 ชิ้น, Forge Catalyst &amp; Blacksmith Pity,
/// เส้นโค้ง Lv.1->80 Soft-Cap, PvP Equalizer, Shield Guard Durability T0-T4, Save SHA-256 Integrity และสมดุลอาวุธ 2 สาย
/// </summary>
[TestFixture]
public class GameCoreSystemsTests
{
    private static readonly string[] AllTenDropMaterials =
    {
        "slime_gel",
        "goblin_charm",
        "turtle_carapace",
        "orc_war_tusk",
        "troll_blood_vial",
        "golem_stone_core",
        "boss_minotaur_horn",
        "boss_void_core",
        "boss_soul_essence",
        "boss_ember_scale"
    };

    [Test]
    public void ShopCatalog_HasNoBuySellArbitrage_AndIncludesPurifyElixir()
    {
        bool foundPurify = false;
        foreach (var entry in ShopCatalog.Entries)
        {
            Assert.IsNotNull(entry, "Shop entry must not be null");
            ItemData item = entry.ResolveItem();
            Assert.IsNotNull(item, $"Shop entry itemId '{entry.itemId}' must resolve in ItemRegistry");
            int sell = ShopCatalog.GetUnitSellPrice(item, 0);
            Assert.Less(sell, entry.buyPrice, $"ARBITRAGE DETECTED on '{entry.itemId}': sell={sell} >= buy={entry.buyPrice}");
            if (entry.itemId == "purify_elixir")
                foundPurify = true;
        }
        Assert.IsTrue(foundPurify, "PurifyElixir must be purchasable in ShopCatalog!");
    }

    [Test]
    public void CraftingCatalog_UsesAll10MonsterAndBossMaterials_WithNoArbitrage()
    {
        var usedMats = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var recipe in CraftingCatalog.Recipes)
        {
            ItemData result = recipe.ResolveResultItem();
            Assert.IsNotNull(result, $"Recipe '{recipe.recipeId}' output '{recipe.resultItemId}' must exist in ItemRegistry");
            Assert.Greater(recipe.resultQuantity, 0);

            int totalInputValue = recipe.goldCost;
            Assert.IsNotNull(recipe.ingredients);
            Assert.Greater(recipe.ingredients.Length, 0);

            foreach (var ing in recipe.ingredients)
            {
                usedMats.Add(ing.itemId);
                ItemData mat = ItemRegistry.Get(ing.itemId);
                Assert.IsNotNull(mat, $"Ingredient '{ing.itemId}' in recipe '{recipe.recipeId}' must exist in ItemRegistry");
                totalInputValue += ShopCatalog.GetUnitSellPrice(mat, 0) * ing.quantity;
            }

            int outputSellValue = ShopCatalog.GetUnitSellPrice(result, 0) * recipe.resultQuantity;
            Assert.LessOrEqual(outputSellValue, totalInputValue,
                $"CRAFT ARBITRAGE on '{recipe.recipeId}': outputSell={outputSellValue} > inputCost={totalInputValue}");
        }

        foreach (string matId in AllTenDropMaterials)
        {
            Assert.IsTrue(usedMats.Contains(matId), $"Monster/Boss material '{matId}' is NOT used in any CraftingCatalog recipe!");
            ItemData mat = ItemRegistry.Get(matId);
            Assert.IsNotNull(mat, $"Material '{matId}' missing in ItemRegistry");
            Assert.Greater(ShopCatalog.GetUnitSellPrice(mat, 0), 0, $"Material '{matId}' must have positive sell price");
        }
    }

    [Test]
    public void EnhancementSystem_CatalystsBoostBarsAndRate_AndDefensiveRoleCapHolds()
    {
        ItemData targetSword = ItemRegistry.Get("sovereign_greatsword_shard");
        ItemData catalyst = ItemRegistry.Get("forge_catalyst");
        ItemData bossCatalyst = ItemRegistry.Get("sovereign_forge_catalyst");
        Assert.IsNotNull(targetSword);
        Assert.IsNotNull(catalyst);
        Assert.IsNotNull(bossCatalyst);

        var catSlot = new InventorySlot { item = catalyst, quantity = 1, enhancementLevel = 0, instanceId = "cat1" };
        var bossCatSlot = new InventorySlot { item = bossCatalyst, quantity = 1, enhancementLevel = 0, instanceId = "cat2" };

        Assert.IsTrue(EnhancementSystem.IsEligibleFodder(targetSword, "target_sword", catSlot));
        Assert.IsTrue(EnhancementSystem.IsEligibleFodder(targetSword, "target_sword", bossCatSlot));
        Assert.AreEqual(2.50f, EnhancementSystem.GetFodderBarContribution(targetSword, catSlot), 0.001f);
        Assert.AreEqual(4.00f, EnhancementSystem.GetFodderBarContribution(targetSword, bossCatSlot), 0.001f);

        float rateWithCatalyst = EnhancementSystem.CalculateFiveBarSuccessRate(
            targetSword, 9, new[] { bossCatSlot }, 0, out float bars, out float baseScaled, out float pity);
        Assert.AreEqual(4.00f, bars, 0.001f);
        Assert.Greater(rateWithCatalyst, baseScaled + 0.14f, "Sovereign Forge Catalyst must grant +15% flat rate bonus!");

        // Pity bounds
        Assert.AreEqual(6, EnhancementSystem.CalculatePityPointsGainOnFail(5.0f));
        Assert.AreEqual(1, EnhancementSystem.CalculatePityPointsGainOnFail(0.25f));
        Assert.AreEqual(0.60f, EnhancementSystem.GetFailstackBonus(999), 0.001f);

        // Defensive gear ATK Role Cap
        Assert.AreEqual(0, EnhancementSystem.ScaleAttackStat(5, 10, EquipmentSlotType.Shield, ItemTier.Normal));
        Assert.AreEqual(0, EnhancementSystem.ScaleAttackStat(5, 10, EquipmentSlotType.Armor, ItemTier.Rare));
        Assert.AreEqual(1, EnhancementSystem.ScaleAttackStat(5, 10, EquipmentSlotType.Shield, ItemTier.Epic));
        Assert.AreEqual(2, EnhancementSystem.ScaleAttackStat(5, 10, EquipmentSlotType.Armor, ItemTier.Legendary));
    }

    [Test]
    public void Level80Curve_IsMonotonic_AndEndgameSoftCapPreventsPowerExplosion()
    {
        Assert.AreEqual(80, PlayerCombat.MaxLevel);
        int prevExp = 0;
        for (int lv = 1; lv <= PlayerCombat.MaxLevel; lv++)
        {
            int req = PlayerCombat.GetExpRequiredForNextLevel(lv);
            Assert.Greater(req, prevExp, $"EXP curve must be strictly increasing at Lv.{lv}");
            prevExp = req;
        }

        // Verify Lv.1-30 exact baseline preserved
        Assert.AreEqual(290, PlayerCombat.GetLevelHealthBonus(30));
        Assert.AreEqual(14, PlayerCombat.GetLevelAttackBonus(30));

        // Verify Lv.31-80 soft-cap prevents 1-shotting Lv.1-30 content
        int atkLv80 = PlayerCombat.GetLevelAttackBonus(80);
        Assert.Greater(atkLv80, PlayerCombat.GetLevelAttackBonus(30));
        Assert.LessOrEqual(atkLv80, 28, "Lv.80 level ATK bonus must remain soft-capped (<=28)");
    }

    [Test]
    public void PvpEqualizer_PreventsLevel80OneShottingLevel15()
    {
        int victimMaxHp = 220;
        int equalized = PlayerCombat.ComputeEqualizedPvpDamage(
            rawDamage: 300,
            attackerLevel: 80,
            victimLevel: 15,
            attackerAtk: 140,
            victimAtk: 45,
            victimMaxHealth: victimMaxHp);

        int maxAllowed = Mathf.RoundToInt(victimMaxHp * 0.38f);
        Assert.LessOrEqual(equalized, maxAllowed, "PvP Equalizer must cap single hit to <= 38% of victim MaxHP!");
        Assert.Greater(equalized, 0);
    }

    [Test]
    public void ShieldGuardDurability_ScalesMonotonicallyAcrossTiersT0ToT4()
    {
        float t0 = PlayerCombat.ComputeShieldBaseGuardDurability(-1, 0, isMage: true);
        float t1 = PlayerCombat.ComputeShieldBaseGuardDurability(0, 0);
        float t2 = PlayerCombat.ComputeShieldBaseGuardDurability(1, 0);
        float t3 = PlayerCombat.ComputeShieldBaseGuardDurability(2, 0);
        float t4 = PlayerCombat.ComputeShieldBaseGuardDurability(3, 0);
        float t4Plus10 = PlayerCombat.ComputeShieldBaseGuardDurability(3, 10);

        Assert.AreEqual(60f, t0, 0.01f);
        Assert.AreEqual(100f, t1, 0.01f);
        Assert.AreEqual(145f, t2, 0.01f);
        Assert.AreEqual(200f, t3, 0.01f);
        Assert.AreEqual(270f, t4, 0.01f);
        Assert.AreEqual(410f, t4Plus10, 0.01f);

        Assert.Less(PlayerCombat.ComputeShieldMitigation(-1), PlayerCombat.ComputeShieldMitigation(0));
        Assert.Less(PlayerCombat.ComputeShieldMitigation(0), PlayerCombat.ComputeShieldMitigation(1));
        Assert.Less(PlayerCombat.ComputeShieldMitigation(1), PlayerCombat.ComputeShieldMitigation(2));
        Assert.Less(PlayerCombat.ComputeShieldMitigation(2), PlayerCombat.ComputeShieldMitigation(3));
        Assert.AreEqual(0.90f, PlayerCombat.ComputeShieldMitigation(3), 0.001f);
    }

    [Test]
    public void SaveIntegrityHash_DetectsGoldLevelAndEnhancementTampering()
    {
        var data = new PlayerSaveData
        {
            schemaVersion = 3,
            saveRevision = 5,
            playerKey = "uid_unit_test",
            hasInitializedOnce = true,
            level = 25,
            gold = 1200,
            inventorySlots = new List<SavedInventorySlotData>
            {
                new SavedInventorySlotData { slotIndex = 0, itemId = "iron_sword", quantity = 1, enhancementLevel = 3, enhanceFailStacks = 4 }
            }
        };
        data.integrityHash = PlayerSaveManager.ComputeIntegrityHash(data);

        Assert.IsTrue(PlayerSaveManager.VerifyIntegrity(data, out bool isLegacy));
        Assert.IsFalse(isLegacy);

        // Tamper Gold
        data.gold = 999999;
        Assert.IsFalse(PlayerSaveManager.VerifyIntegrity(data, out _), "SHA-256 must detect Gold tampering!");
        data.gold = 1200;

        // Tamper Level
        data.level = 80;
        Assert.IsFalse(PlayerSaveManager.VerifyIntegrity(data, out _), "SHA-256 must detect Level tampering!");
        data.level = 25;

        // Tamper Enhancement
        data.inventorySlots[0].enhancementLevel = 10;
        Assert.IsFalse(PlayerSaveManager.VerifyIntegrity(data, out _), "SHA-256 must detect Enhancement tampering!");
    }

    [Test]
    public void WeaponParity_GreatSword7_Mage7_AndMageIconsIntact()
    {
        string[] guids = AssetDatabase.FindAssets("t:ItemData", new[] { "Assets/_Project/Resources/Items" });
        int gsCount = 0, mageCount = 0, mageIcons = 0, nonMageIcons = 0;
        foreach (var g in guids)
        {
            var item = AssetDatabase.LoadAssetAtPath<ItemData>(AssetDatabase.GUIDToAssetPath(g));
            if (item == null) continue;
            if (item.GetEquipmentSlot() == EquipmentSlotType.Sword)
            {
                if (item.requiredClass == CombatClassType.Magic)
                {
                    mageCount++;
                    if (item.icon != null) mageIcons++;
                }
                else
                {
                    gsCount++;
                    if (item.icon != null) nonMageIcons++;
                }
            }
            else if (item.icon != null)
            {
                nonMageIcons++;
            }
        }

        Assert.AreEqual(7, gsCount, "GreatSword weapon count should be 7");
        Assert.AreEqual(7, mageCount, "Mage weapon count should be 7");
        Assert.AreEqual(7, mageIcons, "All 7 Mage weapons should keep their icons");
        Assert.AreEqual(0, nonMageIcons, "All 39 non-Mage items should retain original icon=null");
    }

    [Test]
    public void DailyBountyDate_ReturnsValidIsoUtcDate()
    {
        string dateStr = QuestSystemManager.ResolveVerifiedUtcDate();
        Assert.IsTrue(DateTime.TryParseExact(dateStr, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out _),
            $"Expected yyyy-MM-dd UTC date, got '{dateStr}'");
    }

    [Test]
    public void MultiQuestSystem_AllowsUpTo4ConcurrentQuests_Blocks5th_AndAbandonFreesSlot()
    {
        Assert.AreEqual(4, QuestSystemManager.MaxActiveQuests);

        var go = new GameObject("TestQuestManager");
        try
        {
            var qm = go.AddComponent<QuestSystemManager>();
            var quests = new NpcQuestConfig[5];
            for (int i = 0; i < 5; i++)
            {
                quests[i] = new NpcQuestConfig
                {
                    questId = i == 0 ? "mq_test_1" : (i == 1 ? "sq_test_2" : $"daily_test_{i}"),
                    questTitle = i == 0 ? "Main Test" : (i == 1 ? "[Side] Side Test" : $"[DAILY] Daily {i}"),
                    isDailyBounty = i >= 2,
                    isRepeatable = i >= 2,
                    requiredKillCount = 3
                };
            }

            Assert.AreEqual(QuestCategory.Main, QuestSystemManager.ResolveQuestCategory(quests[0]));
            Assert.AreEqual(QuestCategory.Side, QuestSystemManager.ResolveQuestCategory(quests[1]));
            Assert.AreEqual(QuestCategory.Daily, QuestSystemManager.ResolveQuestCategory(quests[2]));

            // รับพร้อมกันได้ 4 เควส (Main + Side + Daily)
            for (int i = 0; i < 4; i++)
            {
                Assert.IsTrue(qm.TryAcceptQuest(quests[i], out string err), $"Quest #{i + 1} should accept cleanly: {err}");
            }
            Assert.AreEqual(4, qm.GetActiveQuestCount());
            Assert.IsFalse(qm.CanAcceptMoreQuests);

            // เควสที่ 5 ต้องถูกบล็อกพร้อมข้อความแจ้งเตือน
            Assert.IsFalse(qm.TryAcceptQuest(quests[4], out string fullErr), "5th concurrent quest must be rejected when log is full!");
            Assert.IsFalse(string.IsNullOrEmpty(fullErr));

            // ยกเลิกเควสเฉพาะอัน (#1) -> คืนช่องว่างและรับเควสที่ 5 ได้ทันที
            Assert.IsTrue(qm.TryAbandonQuest(quests[1], out _));
            Assert.AreEqual(3, qm.GetActiveQuestCount());
            Assert.IsTrue(qm.CanAcceptMoreQuests);
            Assert.IsTrue(qm.TryAcceptQuest(quests[4], out string err5), $"5th quest should succeed after freeing a slot: {err5}");
            Assert.AreEqual(4, qm.GetActiveQuestCount());
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(go);
        }
    }

    [Test]
    public void PurifyAndDragonfireElixirs_HaveValidCleanseAndHealDefinitions()
    {
        ItemData purify = ItemRegistry.Get("purify_elixir");
        ItemData dragonfire = ItemRegistry.Get("dragonfire_elixir");
        Assert.IsNotNull(purify, "purify_elixir must exist in ItemRegistry");
        Assert.IsNotNull(dragonfire, "dragonfire_elixir must exist in ItemRegistry");
        Assert.AreEqual(ItemType.Consumable, purify.type);
        Assert.AreEqual(ItemType.Consumable, dragonfire.type);
        Assert.Greater(purify.healAmount, 0, "purify_elixir must restore HP as well as cleanse");
        Assert.Greater(dragonfire.healAmount, 0, "dragonfire_elixir must restore HP");
        Assert.Greater(dragonfire.attackBuffBonus, 0, "dragonfire_elixir must grant ATK buff");
    }

    [Test]
    public void BossOutOfCombatRegen_IsGentleAndCapped_NeverHealsThousandsPerTickSolo()
    {
        Assert.AreEqual(10.0f, EnemyNPC.BossResetCooldownDuration, 0.01f);
        Assert.LessOrEqual(EnemyNPC.BossRegenFractionPerTick, 0.05f, "Boss regen must be <= 5% per 3s tick");

        // Normal Boss (2,000 HP solo): 3% = 60 HP per 3s
        Assert.AreEqual(60, EnemyNPC.ComputeBossRegenHealPerTick(2000, coopPeakPlayers: 1));
        // Mid Boss (5,000 HP solo): 3% = 150 HP per 3s
        Assert.AreEqual(150, EnemyNPC.ComputeBossRegenHealPerTick(5000, coopPeakPlayers: 1));
        // Heroic/Mythic+ Boss (20,000 HP solo): capped at 220 HP per 3s (never heals 5,000 HP!)
        int mythicSoloHeal = EnemyNPC.ComputeBossRegenHealPerTick(20000, coopPeakPlayers: 1);
        Assert.LessOrEqual(mythicSoloHeal, EnemyNPC.BossRegenMaxHealPerTickSolo);
        Assert.AreEqual(220, mythicSoloHeal);
        // 3-player Co-op Boss (25,000 HP): scales fairly to 660 HP per 3s (~220 per player)
        Assert.AreEqual(660, EnemyNPC.ComputeBossRegenHealPerTick(25000, coopPeakPlayers: 3));
    }

    [Test]
    public void CampRangedProjectile_TracksMovingArc_AndHitsPlayerMidFlight()
    {
        Vector3 origin = new Vector3(0f, 1.1f, 0f);
        Vector3 aimPos = new Vector3(0f, 0.9f, 10f);
        float dur = MonsterEnemyNPC.ComputeRangedProjectileDuration(origin, aimPos);
        Assert.GreaterOrEqual(dur, 0.18f);
        Assert.LessOrEqual(dur, 1.45f);

        // At midpoint u = 0.5, projectile is at z = 5 with arc height +0.75
        Vector3 midPos = MonsterEnemyNPC.EvaluateRangedProjectilePosition(origin, aimPos, 0.5f);
        Assert.AreEqual(5.0f, midPos.z, 0.01f);
        Assert.AreEqual(1.75f, midPos.y, 0.01f);

        // Player standing along the flight path at z = 5 must be hit mid-flight even though aimPos is at z = 10
        Vector3 playerInPath = new Vector3(0.4f, 0f, 5.0f);
        Assert.IsTrue(MonsterEnemyNPC.DoesProjectileHitBody(midPos, playerInPath),
            "Moving projectile hitbox must hit player standing along the projectile flight path");

        // Player far outside projectile radius must not be hit
        Vector3 playerFarAway = new Vector3(5.0f, 0f, 5.0f);
        Assert.IsFalse(MonsterEnemyNPC.DoesProjectileHitBody(midPos, playerFarAway),
            "Projectile must not hit player outside its collision radius");
    }

    [Test]
    public void PlayerAnimators_HaveAnyStateToDeath_AndDeathGuards()
    {
        string[] paths =
        {
            "Assets/_Project/Prefabs/GreatSwordPrefab/PlayerAnimator.controller",
            "Assets/_Project/Prefabs/PlayerGreatSwordAnimator.controller",
            "Assets/_Project/Prefabs/ElaraMageAnimator.controller"
        };

        foreach (string path in paths)
        {
            var ctrl = AssetDatabase.LoadAssetAtPath<UnityEditor.Animations.AnimatorController>(path);
            Assert.IsNotNull(ctrl, $"Missing AnimatorController at {path}");
            var sm = ctrl.layers[0].stateMachine;
            UnityEditor.Animations.AnimatorState deathState = null;
            foreach (var st in sm.states)
            {
                if (st.state.name == "Death") { deathState = st.state; break; }
            }
            Assert.IsNotNull(deathState, $"Controller {path} must have a Death state on Base Layer");

            bool hasAnyToDeath = false;
            foreach (var tr in sm.anyStateTransitions)
            {
                if (tr.destinationState == deathState)
                {
                    hasAnyToDeath = true;
                }
                else
                {
                    bool hasDeadGuard = false;
                    foreach (var c in tr.conditions)
                    {
                        if (c.parameter == "Dead") { hasDeadGuard = true; break; }
                    }
                    Assert.IsTrue(hasDeadGuard, $"AnyState transition -> '{tr.destinationState?.name}' in {path} must guard on Dead == false");
                }
            }
            Assert.IsTrue(hasAnyToDeath, $"Controller {path} must have AnyState -> Death transition");
        }
    }

    [Test]
    public void EnhancementSystem_ComputeSalvageYield_ReturnsValidGoldAndCatalysts()
    {
        ItemData commonSword = ItemRegistry.Get("iron_sword");
        ItemData epicSword = ItemRegistry.Get("sovereign_greatsword_shard");
        Assert.IsNotNull(commonSword);
        Assert.IsNotNull(epicSword);

        EnhancementSystem.ComputeSalvageYield(commonSword, 0, out int g0, out string cat0, out int qty0);
        Assert.GreaterOrEqual(g0, 15);
        Assert.IsTrue(string.IsNullOrEmpty(cat0));
        Assert.AreEqual(0, qty0);

        EnhancementSystem.ComputeSalvageYield(epicSword, 5, out int g5, out string cat5, out int qty5);
        Assert.Greater(g5, g0);
        Assert.IsFalse(string.IsNullOrEmpty(cat5));
        Assert.Greater(qty5, 0);
    }

    [Test]
    public void Skill3AndAudioCues_AreDefinedForBothHeroes()
    {
        var aur3 = CharacterSkillCatalog.GetSpec(CharacterIdentityId.Aurelia, SkillSlotIndex.Skill3);
        var ela3 = CharacterSkillCatalog.GetSpec(CharacterIdentityId.Elara, SkillSlotIndex.Skill3);
        Assert.AreEqual("Solar Bastion", aur3.SkillName);
        Assert.AreEqual("Astral Blink", ela3.SkillName);
        Assert.Greater(aur3.CooldownSeconds, 1f);
        Assert.Greater(ela3.CooldownSeconds, 1f);
        Assert.AreEqual(9, GameUserSettings.KeyActionCount);
        Assert.AreEqual(UnityEngine.InputSystem.Key.Z, GameUserSettings.GetDefaultKey(GameKeyAction.Skill3));
    }

    [Test]
    public void InventoryStackMatching_AutoMerge_HotbarAssign_AndReviveGuard()
    {
        Assert.IsTrue(InventoryManager.ItemIdsMatchForStacking("health_potion", "health_potion", sameReference: false));
        Assert.IsFalse(InventoryManager.ItemIdsMatchForStacking("health_potion", "dragonfire_elixir", sameReference: false));
        Assert.IsFalse(PartyManager.AreSamePartyAllies(null, null));

        var go = new GameObject("TestInventoryManager");
        try
        {
            var inv = go.AddComponent<InventoryManager>();
            ItemData hp = ItemRegistry.Get("health_potion");
            ItemData df = ItemRegistry.Get("dragonfire_elixir");
            Assert.IsNotNull(hp);
            Assert.IsNotNull(df);

            Assert.IsTrue(inv.AddItemAtSlot(0, hp, 5));
            Assert.IsTrue(inv.AddItemAtSlot(2, hp, 3));
            int merged = inv.AutoMergeStackablesInBag(silent: true);
            Assert.GreaterOrEqual(merged, 1);
            Assert.AreEqual(8, inv.GetSlot(0).quantity);
            Assert.IsTrue(inv.GetSlot(2).IsEmpty);

            Assert.IsTrue(inv.TryAutoAssignConsumableToHotbar(0, out int assignedSlot));
            Assert.AreEqual(0, assignedSlot);
            Assert.AreEqual(0, inv.GetHotbarBoundInventoryIndex(0));

            Assert.AreNotEqual(HudIcons.GetIconTintColor(hp), HudIcons.GetIconTintColor(df));
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(go);
        }
    }

    [Test]
    public void PrivateRoomPasswordHash_VerifiesCorrectPassword_RejectsWrong_AndSupportsLegacy()
    {
        string hash = LobbyNetwork.ComputePasswordHash("Secret123");
        Assert.IsFalse(string.IsNullOrEmpty(hash));
        Assert.AreNotEqual("Secret123", hash, "Password hash must never equal plaintext");
        Assert.IsTrue(LobbyNetwork.VerifyRoomPassword("Secret123", hash, isHashed: true));
        Assert.IsTrue(LobbyNetwork.VerifyRoomPassword("  Secret123  ", hash, isHashed: true));
        Assert.IsFalse(LobbyNetwork.VerifyRoomPassword("WrongPass", hash, isHashed: true));
        Assert.IsFalse(LobbyNetwork.VerifyRoomPassword("", hash, isHashed: true));
        Assert.IsTrue(LobbyNetwork.VerifyRoomPassword("LegacyPw", "LegacyPw", isHashed: false));
        Assert.IsFalse(LobbyNetwork.VerifyRoomPassword("OtherPw", "LegacyPw", isHashed: false));
    }

    [Test]
    public void PlayerTrade_SanitizesIncomingOffers_AndCanonicalDigestPreventsVersionCollision()
    {
        var hp = ItemRegistry.Get("health_potion");
        var sword = ItemRegistry.Get("iron_sword");
        Assert.IsNotNull(hp);
        Assert.IsNotNull(sword);

        // Reject unknown item, negative quantity, clamp stack size & enhancement level
        Assert.IsFalse(PlayerTradeUI.SanitizeIncomingOfferSlot("nonexistent_item_xyz", 5, 0).IsValid);
        Assert.IsFalse(PlayerTradeUI.SanitizeIncomingOfferSlot("health_potion", -10, 0).IsValid);

        var clampedHp = PlayerTradeUI.SanitizeIncomingOfferSlot("health_potion", 99999, 15);
        Assert.IsTrue(clampedHp.IsValid);
        Assert.AreEqual(hp.MaxStackSize, clampedHp.quantity);
        Assert.AreEqual(0, clampedHp.enhancementLevel, "Consumable must never keep enhancement level");

        var clampedSword = PlayerTradeUI.SanitizeIncomingOfferSlot("iron_sword", 10, 999);
        Assert.IsTrue(clampedSword.IsValid);
        Assert.AreEqual(EnhancementSystem.MaxEnhancementLevel, clampedSword.enhancementLevel);

        Assert.AreEqual(250, PlayerTradeUI.SanitizeIncomingGold(999999, partnerKnownMaxGold: 250));
        Assert.AreEqual(0, PlayerTradeUI.SanitizeIncomingGold(-50, partnerKnownMaxGold: 250));

        // Canonical digest must be identical regardless of perspective (A vs B) and change on any mutation
        var offersA = new PlayerTradeUI.OfferSlot[4];
        offersA[0] = clampedSword;
        var offersB = new PlayerTradeUI.OfferSlot[4];
        offersB[0] = new PlayerTradeUI.OfferSlot { itemId = "health_potion", quantity = 3, enhancementLevel = 0 };

        int digestFromA = PlayerTradeUI.ComputeCanonicalOfferDigest(101, offersA, 500, 202, offersB, 100);
        int digestFromB = PlayerTradeUI.ComputeCanonicalOfferDigest(202, offersB, 100, 101, offersA, 500);
        Assert.AreEqual(digestFromA, digestFromB, "Canonical digest must match across both peers");

        int digestMutatedGold = PlayerTradeUI.ComputeCanonicalOfferDigest(101, offersA, 499, 202, offersB, 100);
        Assert.AreNotEqual(digestFromA, digestMutatedGold, "Changing gold must invalidate locked digest");

        var offersBMutated = (PlayerTradeUI.OfferSlot[])offersB.Clone();
        offersBMutated[0].quantity = 2;
        int digestMutatedQty = PlayerTradeUI.ComputeCanonicalOfferDigest(101, offersA, 500, 202, offersBMutated, 100);
        Assert.AreNotEqual(digestFromA, digestMutatedQty, "Changing item quantity must invalidate locked digest");
    }

    [Test]
    public void WorldItemPrefab_HasAllowStateAuthorityOverrideFlagEnabled()
    {
        var go = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Project/Prefabs/WorldItem.prefab");
        Assert.IsNotNull(go, "WorldItem.prefab must exist");
        var no = go.GetComponent<Fusion.NetworkObject>();
        Assert.IsNotNull(no, "WorldItem.prefab must have NetworkObject");
        Assert.IsTrue((no.Flags & Fusion.NetworkObjectFlags.AllowStateAuthorityOverride) != 0,
            $"WorldItem.prefab must enable AllowStateAuthorityOverride (actual: {no.Flags})");
    }

    [Test]
    public void MythicBossDropPromotion_RequiresMythicPlusTier_AndLevel30()
    {
        Assert.AreEqual(0.05f, LootDropSystem.HighTierBossChestMythicChance, 0.0001f);

        // Direct boss drop promotion (Mythic+ Tier 2, Lv.30+, 5%)
        Assert.IsFalse(LootDropSystem.ShouldPromoteBossDropToMythic(isBoss: false, bossDifficultyTier: 2, playerLevel: 80, roll01: 0.01f));
        Assert.IsFalse(LootDropSystem.ShouldPromoteBossDropToMythic(isBoss: true, bossDifficultyTier: 0, playerLevel: 80, roll01: 0.01f),
            "Normal boss must never promote drops to Mythic");
        Assert.IsFalse(LootDropSystem.ShouldPromoteBossDropToMythic(isBoss: true, bossDifficultyTier: 1, playerLevel: 80, roll01: 0.01f),
            "Heroic direct boss drop must not promote to Mythic");
        Assert.IsFalse(LootDropSystem.ShouldPromoteBossDropToMythic(isBoss: true, bossDifficultyTier: 2, playerLevel: 29, roll01: 0.01f),
            "Players under Lv.30 should not get direct Mythic promotion");
        Assert.IsFalse(LootDropSystem.ShouldPromoteBossDropToMythic(isBoss: true, bossDifficultyTier: 2, playerLevel: 65, roll01: 0.06f));
        Assert.IsTrue(LootDropSystem.ShouldPromoteBossDropToMythic(isBoss: true, bossDifficultyTier: 2, playerLevel: 30, roll01: 0.049f));
        Assert.IsTrue(LootDropSystem.ShouldPromoteBossDropToMythic(isBoss: true, bossDifficultyTier: 2, playerLevel: 80, roll01: 0.0f));

        // High-tier Boss Chest (Heroic Tier 1 & Mythic+ Tier 2): Guaranteed 1x Gold + exact 5% Red (Mythic)
        Assert.IsFalse(LootDropSystem.ShouldGuaranteeGoldInBossChest(isBossChest: false, bossDifficultyTier: 2));
        Assert.IsFalse(LootDropSystem.ShouldGuaranteeGoldInBossChest(isBossChest: true, bossDifficultyTier: 0));
        Assert.IsTrue(LootDropSystem.ShouldGuaranteeGoldInBossChest(isBossChest: true, bossDifficultyTier: 1));
        Assert.IsTrue(LootDropSystem.ShouldGuaranteeGoldInBossChest(isBossChest: true, bossDifficultyTier: 2));

        Assert.IsFalse(LootDropSystem.TryRollHighTierBossChestMythic(isBossChest: false, bossDifficultyTier: 2, fixedRoll01: 0.0f));
        Assert.IsFalse(LootDropSystem.TryRollHighTierBossChestMythic(isBossChest: true, bossDifficultyTier: 0, fixedRoll01: 0.0f));
        Assert.IsTrue(LootDropSystem.TryRollHighTierBossChestMythic(isBossChest: true, bossDifficultyTier: 1, fixedRoll01: 0.049f));
        Assert.IsFalse(LootDropSystem.TryRollHighTierBossChestMythic(isBossChest: true, bossDifficultyTier: 1, fixedRoll01: 0.05f));
        Assert.IsTrue(LootDropSystem.TryRollHighTierBossChestMythic(isBossChest: true, bossDifficultyTier: 2, fixedRoll01: 0.049f));
        Assert.IsFalse(LootDropSystem.TryRollHighTierBossChestMythic(isBossChest: true, bossDifficultyTier: 2, fixedRoll01: 0.05f));
    }

    [Test]
    public void LegacyLocalQuestSave_MigratesAutomaticallyToScopedAccountFile()
    {
        int testSlot = CharacterProfileManager.MaxProfileSlots - 1;
        string testAccount = "unit_test_migr_" + Guid.NewGuid().ToString("N").Substring(0, 8);
        string legacyPath = QuestSystemManager.GetLegacyLocalQuestSavePath(testSlot);
        string scopedPath = QuestSystemManager.GetLocalQuestSavePath(testSlot, testAccount);
        bool hadPreExistingLegacy = System.IO.File.Exists(legacyPath);
        string legacyBackup = hadPreExistingLegacy ? System.IO.File.ReadAllText(legacyPath) : null;
        try
        {
            if (System.IO.File.Exists(scopedPath)) System.IO.File.Delete(scopedPath);
            System.IO.File.WriteAllText(legacyPath, "{\"quests\":[]}");

            string resolved = QuestSystemManager.ResolveReadableLocalQuestSavePath(testSlot, testAccount, autoMigrateLegacy: true);
            Assert.AreEqual(scopedPath, resolved);
            Assert.IsTrue(System.IO.File.Exists(scopedPath), "Legacy quest file should be copied to scoped account path");
        }
        finally
        {
            if (System.IO.File.Exists(scopedPath)) System.IO.File.Delete(scopedPath);
            if (hadPreExistingLegacy) System.IO.File.WriteAllText(legacyPath, legacyBackup);
            else if (System.IO.File.Exists(legacyPath)) System.IO.File.Delete(legacyPath);
        }
    }

    [Test]
    public void CampPartialClearReset_TriggersAfter3MinutesOfInactivity_OnlyWhenNotEngaged()
    {
        Assert.AreEqual(180f, MonsterSpawnZone.PartialClearResetSeconds, 0.01f);
        Assert.AreEqual(180f, SandboxWorldSpawner.PartialClearResetSeconds, 0.01f);
        Assert.IsFalse(MonsterSpawnZone.ShouldResetPartiallyClearedCamp(livingCount: 4, targetCount: 4, anyEngaged: false, idleSeconds: 300f));
        Assert.IsFalse(MonsterSpawnZone.ShouldResetPartiallyClearedCamp(livingCount: 0, targetCount: 4, anyEngaged: false, idleSeconds: 300f));
        Assert.IsFalse(MonsterSpawnZone.ShouldResetPartiallyClearedCamp(livingCount: 2, targetCount: 4, anyEngaged: true, idleSeconds: 300f));
        Assert.IsFalse(MonsterSpawnZone.ShouldResetPartiallyClearedCamp(livingCount: 2, targetCount: 4, anyEngaged: false, idleSeconds: 179.5f));
        Assert.IsTrue(MonsterSpawnZone.ShouldResetPartiallyClearedCamp(livingCount: 2, targetCount: 4, anyEngaged: false, idleSeconds: 180f));
    }

    [Test]
    public void LootChest_BlocksUnconfiguredAndZeroDamagePlayers_NeverGrantsFalseTopDps()
    {
        var go = new GameObject("TestLootChest");
        try
        {
            var chest = go.AddComponent<LootChest>();
            var fighter = Fusion.PlayerRef.FromEncoded(1);
            var freeloader = Fusion.PlayerRef.FromEncoded(2);

            // Unconfigured chest must NOT grant free access or TOP DPS
            Assert.IsFalse(chest.IsPlayerEligible(freeloader, out var unconf));
            Assert.IsFalse(unconf.isTopDps);

            // Configured chest grants access only to positive damage contributors
            var map = new Dictionary<int, LootChest.ParticipantContribution>
            {
                { fighter.RawEncoded, new LootChest.ParticipantContribution { playerRawEncoded = fighter.RawEncoded, damageShare = 1f, isTopDps = true } },
                { freeloader.RawEncoded, new LootChest.ParticipantContribution { playerRawEncoded = freeloader.RawEncoded, damageShare = 0f, isTopDps = true } }
            };
            chest.ConfigureParticipation(map);

            Assert.IsTrue(chest.IsPlayerEligible(fighter, out var fContrib));
            Assert.IsTrue(fContrib.isTopDps);
            Assert.IsFalse(chest.IsPlayerEligible(freeloader, out var freeContrib));
            Assert.IsFalse(freeContrib.isTopDps);
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(go);
        }
    }

    [Test]
    public void CraftingCatalog_IncludesAll8MythicSetPieces()
    {
        string[] expectedMythicIds =
        {
            "mythic_solar_greatsword", "mythic_solar_aegis", "mythic_solar_plate", "mythic_solar_greaves",
            "mythic_astral_scepter", "mythic_astral_codex", "mythic_astral_vestments", "mythic_astral_boots"
        };
        var craftedIds = new HashSet<string>(StringComparer.Ordinal);
        foreach (var r in CraftingCatalog.Recipes)
            if (r != null && !string.IsNullOrEmpty(r.resultItemId))
                craftedIds.Add(r.resultItemId);

        foreach (var id in expectedMythicIds)
        {
            Assert.IsNotNull(ItemRegistry.Get(id), $"Mythic item '{id}' must exist in ItemRegistry");
            Assert.IsTrue(craftedIds.Contains(id), $"CraftingCatalog must contain a recipe for Mythic item '{id}'");
        }
    }

    [Test]
    public void EquipmentSetBonus_Computes2And4PieceSolarAndAstralBonuses()
    {
        var solar2 = EquipmentSetBonusSystem.Compute(new[]
        {
            ItemRegistry.Get("mythic_solar_greatsword"),
            ItemRegistry.Get("mythic_solar_plate")
        });
        Assert.AreEqual(18, solar2.damageBonus);
        Assert.AreEqual(160, solar2.maxHealthBonus);
        Assert.IsFalse(string.IsNullOrEmpty(solar2.summaryText));

        var solar4 = EquipmentSetBonusSystem.Compute(new[]
        {
            ItemRegistry.Get("mythic_solar_greatsword"),
            ItemRegistry.Get("mythic_solar_aegis"),
            ItemRegistry.Get("mythic_solar_plate"),
            ItemRegistry.Get("mythic_solar_greaves")
        });
        Assert.AreEqual(40, solar4.damageBonus);
        Assert.AreEqual(360, solar4.maxHealthBonus);
        Assert.AreEqual(18, solar4.defenseBonus);

        var astral4 = EquipmentSetBonusSystem.Compute(new[]
        {
            ItemRegistry.Get("mythic_astral_scepter"),
            ItemRegistry.Get("mythic_astral_codex"),
            ItemRegistry.Get("mythic_astral_vestments"),
            ItemRegistry.Get("mythic_astral_boots")
        });
        Assert.AreEqual(52, astral4.damageBonus);
        Assert.AreEqual(40, astral4.maxStaminaBonus);
    }

    [Test]
    public void WorldItemPrefab_HasHighPingSafeDespawnDelay()
    {
        var go = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Project/Prefabs/WorldItem.prefab");
        Assert.IsNotNull(go, "WorldItem.prefab must exist");
        var wi = go.GetComponent<WorldItem>();
        Assert.IsNotNull(wi, "WorldItem.prefab must have WorldItem component");
        var so = new SerializedObject(wi);
        var prop = so.FindProperty("despawnDelay");
        Assert.IsNotNull(prop, "WorldItem must serialize despawnDelay");
        Assert.GreaterOrEqual(prop.floatValue, 2.0f,
            $"WorldItem despawnDelay should be >= 2.0s for high-ping pickups (actual: {prop.floatValue})");
    }

    [Test]
    public void LocalQuestSaveIntegrityHash_DetectsTampering_AndAllowsLegacyUnsigned()
    {
        var env = new QuestSystemManager.LocalQuestSaveEnvelope
        {
            schemaVersion = 2,
            profileSlot = 0,
            profileCreatedUtcTicks = 638000000000000000L,
            quests = new List<QuestProgress>
            {
                new QuestProgress
                {
                    questId = "daily_04_mythic_titan_hunt",
                    status = QuestStatus.InProgress,
                    currentKills = 1,
                    completedCount = 0,
                    lastCompletedUtcDate = ""
                }
            }
        };
        env.integrityHash = QuestSystemManager.ComputeQuestSaveHash(env);
        Assert.IsFalse(string.IsNullOrEmpty(env.integrityHash));
        Assert.IsTrue(QuestSystemManager.VerifyQuestSaveIntegrity(env, out bool wasLegacyValid));
        Assert.IsFalse(wasLegacyValid);

        // Tampering kills or status must fail integrity check
        env.quests[0].currentKills = 2;
        Assert.IsFalse(QuestSystemManager.VerifyQuestSaveIntegrity(env, out _), "Tampered kill count must be rejected");
        env.quests[0].currentKills = 1;
        env.quests[0].completedCount = 5;
        Assert.IsFalse(QuestSystemManager.VerifyQuestSaveIntegrity(env, out _), "Tampered completedCount must be rejected");

        // Unsigned schemaVersion >= 2 must be rejected
        var unsignedV2 = new QuestSystemManager.LocalQuestSaveEnvelope { schemaVersion = 2, integrityHash = "" };
        Assert.IsFalse(QuestSystemManager.VerifyQuestSaveIntegrity(unsignedV2, out _), "Unsigned v2 save must be rejected");

        // Legacy unsigned JSON (no schemaVersion field) must deserialize as < 2 and be accepted
        var legacy = JsonUtility.FromJson<QuestSystemManager.LocalQuestSaveEnvelope>("{\"profileSlot\":0,\"quests\":[]}");
        Assert.Less(legacy.schemaVersion, 2, "Legacy JSON without schemaVersion must deserialize with schemaVersion < 2");
        Assert.IsTrue(QuestSystemManager.VerifyQuestSaveIntegrity(legacy, out bool isLegacy));
        Assert.IsTrue(isLegacy);
    }

    [Test]
    public void MythicPlusBossAffix_AssignsDeterministically_AndAppliesOnlyOnTier2()
    {
        Assert.AreEqual(MonsterEnemyNPC.MythicAffixKind.None, MonsterEnemyNPC.GetMythicAffix(12345, bossTier: 0));
        Assert.AreEqual(MonsterEnemyNPC.MythicAffixKind.None, MonsterEnemyNPC.GetMythicAffix(12345, bossTier: 1));

        var seen = new HashSet<MonsterEnemyNPC.MythicAffixKind>();
        for (int sig = 0; sig < 3; sig++)
        {
            var a1 = MonsterEnemyNPC.GetMythicAffix(sig, bossTier: 2);
            var a2 = MonsterEnemyNPC.GetMythicAffix(sig, bossTier: 2);
            Assert.AreEqual(a1, a2, "Affix must be deterministic for a given zoneSignature");
            Assert.AreNotEqual(MonsterEnemyNPC.MythicAffixKind.None, a1);
            Assert.IsFalse(string.IsNullOrEmpty(MonsterEnemyNPC.GetMythicAffixLabel(a1)));
            seen.Add(a1);
        }
        Assert.AreEqual(3, seen.Count, "All 3 Mythic+ affixes (Molten, Ironclad, Vampiric) should be reachable");

        // Negative / int.MinValue signatures must not throw OverflowException
        Assert.AreNotEqual(MonsterEnemyNPC.MythicAffixKind.None, MonsterEnemyNPC.GetMythicAffix(int.MinValue, bossTier: 2));

        // Vampiric heal scales at 2% MaxHP, capped at 120
        Assert.AreEqual(0, MonsterEnemyNPC.ComputeVampiricHealAmount(0));
        Assert.AreEqual(40, MonsterEnemyNPC.ComputeVampiricHealAmount(2000));
        Assert.AreEqual(120, MonsterEnemyNPC.ComputeVampiricHealAmount(50000));
    }

    [Test]
    public void MonsterSpawnZone_AuthoritativeResetAndDestroy_ClearDamageLedgerAndTimestamp()
    {
        const int testSig = 77123459;
        var attacker = Fusion.PlayerRef.FromEncoded(7);
        try
        {
            MonsterSpawnZone.ClearZoneDamageLedger(testSig);
            MonsterSpawnZone.RecordZoneDamageFromAuthority(testSig, attacker, 250f);
            Assert.IsTrue(MonsterSpawnZone.TryGetZoneLastDamageTime(testSig, out _), "Damage timestamp should be recorded");
            Assert.IsFalse(string.IsNullOrEmpty(MonsterSpawnZone.BuildZoneContributorPayload(testSig)), "Contributor payload should exist before reset");

            MonsterSpawnZone.HandleAuthoritativeZoneReset(testSig);
            Assert.IsFalse(MonsterSpawnZone.TryGetZoneLastDamageTime(testSig, out _), "Reset must remove timestamp from s_zoneLastDamageAt");
            Assert.IsTrue(string.IsNullOrEmpty(MonsterSpawnZone.BuildZoneContributorPayload(testSig)), "Reset must clear damage ledger");

            // Also verify OnDisable/OnDestroy cleans s_zoneLastDamageAt for that zone's signature
            var go = new GameObject("TestCampZoneCleanup");
            go.SetActive(false);
            var zone = go.AddComponent<MonsterSpawnZone>();
            var sigField = typeof(MonsterSpawnZone).GetField("_zoneSignature", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            Assert.IsNotNull(sigField);
            sigField.SetValue(zone, testSig);
            MonsterSpawnZone.RecordZoneDamageFromAuthority(testSig, attacker, 100f);
            Assert.IsTrue(MonsterSpawnZone.TryGetZoneLastDamageTime(testSig, out _));
            // Unity skips OnDestroy on never-awakened inactive objects in EditMode, so invoke lifecycle method directly
            var onDestroy = typeof(MonsterSpawnZone).GetMethod("OnDestroy", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            Assert.IsNotNull(onDestroy, "MonsterSpawnZone must define OnDestroy() for static tracking cleanup");
            onDestroy.Invoke(zone, null);
            UnityEngine.Object.DestroyImmediate(go);
            Assert.IsFalse(MonsterSpawnZone.TryGetZoneLastDamageTime(testSig, out _), "OnDestroy must remove _zoneSignature from s_zoneLastDamageAt");
        }
        finally
        {
            MonsterSpawnZone.ClearZoneDamageLedger(testSig);
        }
    }

    [Test]
    public void SharedPotionRefund_RefundsValidPendingShare_RejectsForgedDuplicateAndExpired()
    {
        var go = new GameObject("TestPotionRefundInv");
        try
        {
            var inv = go.AddComponent<InventoryManager>();
            inv.EnsureSlotsInitialized();
            const int allyA = 11;
            const int allyB = 22;

            // Forged refund without pending share ticket must be rejected
            Assert.IsFalse(inv.TryRefundSharedPotionFromAlly(allyA, "health_potion", nowSeconds: 100f, triggerAutoSave: false));
            Assert.AreEqual(0, inv.CountAvailableItemById("health_potion"));

            // Valid share ticket to allyA: wrong ally rejected, right ally refunds exactly 1, duplicate rejected
            inv.RecordPendingSharedPotion(allyA, nowSeconds: 100f);
            Assert.IsFalse(inv.TryRefundSharedPotionFromAlly(allyB, "health_potion", nowSeconds: 101f, triggerAutoSave: false));
            Assert.IsTrue(inv.TryRefundSharedPotionFromAlly(allyA, "health_potion", nowSeconds: 101f, triggerAutoSave: false));
            Assert.AreEqual(1, inv.CountAvailableItemById("health_potion"));
            Assert.IsFalse(inv.TryRefundSharedPotionFromAlly(allyA, "health_potion", nowSeconds: 101.2f, triggerAutoSave: false),
                "Duplicate refund for the same shared potion must be rejected");
            Assert.AreEqual(1, inv.CountAvailableItemById("health_potion"));

            // Expired ticket must be rejected
            inv.RecordPendingSharedPotion(allyA, nowSeconds: 200f);
            float expiredTime = 200f + InventoryManager.PendingPotionRefundWindowSeconds + 0.5f;
            Assert.IsFalse(inv.TryRefundSharedPotionFromAlly(allyA, "health_potion", nowSeconds: expiredTime, triggerAutoSave: false));
            Assert.AreEqual(1, inv.CountAvailableItemById("health_potion"));
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(go);
        }
    }

    [Test]
    public void PrivateRoomPasswordHash_BindsSessionIdToSalt_PreventsCrossRoomCollision()
    {
        string hashRoomA = LobbyNetwork.ComputePasswordHash("1234", "Room_AAA111");
        string hashRoomB = LobbyNetwork.ComputePasswordHash("1234", "Room_BBB222");
        string legacyV1 = LobbyNetwork.ComputePasswordHash("1234");

        Assert.IsTrue(hashRoomA.StartsWith("v2:", StringComparison.Ordinal));
        Assert.IsTrue(hashRoomB.StartsWith("v2:", StringComparison.Ordinal));
        Assert.AreNotEqual(hashRoomA, hashRoomB, "Same password in two different rooms must produce distinct salted hashes");
        Assert.AreNotEqual(hashRoomA, legacyV1);

        Assert.IsTrue(LobbyNetwork.VerifyRoomPassword("1234", hashRoomA, isHashed: true, sessionId: "Room_AAA111"));
        Assert.IsTrue(LobbyNetwork.VerifyRoomPassword("  1234  ", hashRoomA, isHashed: true, sessionId: "Room_AAA111"));
        Assert.IsFalse(LobbyNetwork.VerifyRoomPassword("1234", hashRoomA, isHashed: true, sessionId: "Room_BBB222"),
            "v2 room hash must reject verification against a different sessionId");
        Assert.IsFalse(LobbyNetwork.VerifyRoomPassword("1234", hashRoomA, isHashed: true, sessionId: null),
            "v2 room hash must reject verification when sessionId is missing");
        Assert.IsFalse(LobbyNetwork.VerifyRoomPassword("9999", hashRoomA, isHashed: true, sessionId: "Room_AAA111"));

        // Legacy v1 fixed-salt hash remains backwards-compatible
        Assert.IsTrue(LobbyNetwork.VerifyRoomPassword("1234", legacyV1, isHashed: true, sessionId: "Room_AAA111"));
    }

    [Test]
    public void PhotonAppSettings_HasNonEmptyAppVersion_AndFixedRegion()
    {
        var scoped = LobbyNetwork.BuildScopedPhotonAppSettings();
        Assert.IsNotNull(scoped);
        Assert.IsFalse(string.IsNullOrWhiteSpace(scoped.AppVersion), "Photon AppVersion must not be empty (prevents version mismatch desync)");
        Assert.IsFalse(string.IsNullOrWhiteSpace(scoped.FixedRegion), "Photon FixedRegion must not be empty (prevents friends splitting regions)");

        var global = Fusion.Photon.Realtime.PhotonAppSettings.Global;
        Assert.IsNotNull(global);
        Assert.IsFalse(string.IsNullOrWhiteSpace(global.AppSettings.AppVersion), "PhotonAppSettings.asset AppVersion must be set");
        Assert.IsFalse(string.IsNullOrWhiteSpace(global.AppSettings.FixedRegion), "PhotonAppSettings.asset FixedRegion must be set");
    }

    [Test]
    public void NpcDamageSourceGuard_AllowsNpcAuthorityAndSelf_BlocksThirdPartySpoof()
    {
        var hostNpcAuth = Fusion.PlayerRef.FromEncoded(1);
        var victim = Fusion.PlayerRef.FromEncoded(2);
        var attackerThirdParty = Fusion.PlayerRef.FromEncoded(3);

        Assert.IsTrue(PlayerCombat.IsValidNpcDamageSource(Fusion.PlayerRef.None, hostNpcAuth, victim));
        Assert.IsTrue(PlayerCombat.IsValidNpcDamageSource(hostNpcAuth, hostNpcAuth, victim), "NPC StateAuthority must be allowed");
        Assert.IsTrue(PlayerCombat.IsValidNpcDamageSource(victim, hostNpcAuth, victim), "Victim self-reported local projectile hit must be allowed");
        Assert.IsFalse(PlayerCombat.IsValidNpcDamageSource(attackerThirdParty, hostNpcAuth, victim),
            "3rd-party player must NOT be allowed to spoof NPC/DoT damage onto a teammate");
        Assert.GreaterOrEqual(PlayerCombat.BossNpcDamageMaxRange, 40f,
            "Boss NPC damage range cap must cover ranged Mage kiting/projectiles");
    }

    [Test]
    public void PvpKillCredit_DeduplicatesSameVictimDeath_AndCooldownSpam()
    {
        var go = new GameObject("TestPvpKillDedup");
        try
        {
            var pc = go.AddComponent<PlayerCombat>();
            Assert.IsTrue(pc.TryRegisterPvpKillCredit(victimKey: 55, victimDeathCount: 1, nowSeconds: 100f));
            Assert.IsFalse(pc.TryRegisterPvpKillCredit(victimKey: 55, victimDeathCount: 1, nowSeconds: 101f), "Same death count must be rejected");
            Assert.IsFalse(pc.TryRegisterPvpKillCredit(victimKey: 55, victimDeathCount: 1, nowSeconds: 120f), "Same death count even later must be rejected");
            Assert.IsFalse(pc.TryRegisterPvpKillCredit(victimKey: 55, victimDeathCount: 2, nowSeconds: 101f), "Within cooldown must be rejected");
            Assert.IsTrue(pc.TryRegisterPvpKillCredit(victimKey: 55, victimDeathCount: 2, nowSeconds: 105f), "New death after cooldown must count");
            Assert.IsTrue(pc.TryRegisterPvpKillCredit(victimKey: 99, victimDeathCount: 1, nowSeconds: 101f), "Different victim must count independently");
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(go);
        }
    }

    [Test]
    public void ShopCatalog_HasNoBuyToSalvageArbitrage()
    {
        foreach (var entry in ShopCatalog.Entries)
        {
            if (entry == null) continue;
            var item = entry.ResolveItem();
            Assert.IsNotNull(item, $"Shop entry '{entry.itemId}' missing in ItemRegistry");
            if (!item.IsEquippable) continue;
            EnhancementSystem.ComputeSalvageYield(item, 0, out int salvageGold, out string catId, out int catQty);
            int catSell = 0;
            if (!string.IsNullOrEmpty(catId) && catQty > 0)
            {
                var catItem = ItemRegistry.Get(catId);
                if (catItem != null) catSell = ShopCatalog.GetUnitSellPrice(catItem, 0) * catQty;
            }
            Assert.Less(salvageGold + catSell, entry.buyPrice,
                $"Buy->Salvage arbitrage on '{entry.itemId}': yield={salvageGold + catSell} >= buy={entry.buyPrice}");
        }
    }

    [Test]
    public void AssetHealth_NoDuplicateFinalTestFbx_NoCommittedOAuthSecret_AndTgaBudget()
    {
        Assert.IsFalse(System.IO.File.Exists("Assets/UI game Most/UI_Assets/FinalTestv1.fbx"),
            "Duplicate FinalTestv1.fbx in UI_Assets must stay removed");

        // Split prefix so this test file itself never trips secret scanners
        string forbiddenPrefix = "GOC" + "SPX-";
        foreach (string path in new[] { "Assets/Code/GUIControl.cs", "Assets/Scenes/Lobby.unity", "Assets/UI game Most/Canvas.prefab" })
        {
            if (!System.IO.File.Exists(path)) continue;
            string txt = System.IO.File.ReadAllText(path);
            Assert.IsFalse(txt.Contains(forbiddenPrefix), $"Hardcoded Google OAuth secret detected in {path}");
        }

        const long maxTgaBytes = 8L * 1024L * 1024L;
        foreach (string dir in new[] { "Assets/Organ/EnemyOG/DemonBoss4", "Assets/Organ/EnemyOG/Feyloom" })
        {
            if (!System.IO.Directory.Exists(dir)) continue;
            foreach (string fp in System.IO.Directory.GetFiles(dir, "*.tga", System.IO.SearchOption.AllDirectories))
            {
                long len = new System.IO.FileInfo(fp).Length;
                Assert.LessOrEqual(len, maxTgaBytes, $"Oversized uncompressed TGA detected: {fp} ({len / 1048576.0:0.0} MB)");
            }
        }
    }

    [Test]
    public void BossCoopSoak_NeverTriggersSolo_RespectsHpThresholdCooldownAndStates()
    {
        // Valid 2-player boss below 85% HP & past cooldown -> triggers
        Assert.IsTrue(MonsterEnemyNPC.ShouldStartCoopSoak(
            isBoss: true, isAlive: true, isStaggered: false, isStunned: false, isGuarding: false,
            isSlamming: false, isSoakActive: false, isEngagedState: true,
            currentHp: 850, maxHp: 1000, livingArenaPlayers: 2, nowSeconds: 50f, nextAllowedAt: 40f));

        // Solo player (0 or 1) must NEVER trigger soak
        Assert.IsFalse(MonsterEnemyNPC.ShouldStartCoopSoak(true, true, false, false, false, false, false, true, 500, 1000, 1, 50f, 40f),
            "Solo player must never receive Co-op Shared Soak");
        Assert.IsFalse(MonsterEnemyNPC.ShouldStartCoopSoak(true, true, false, false, false, false, false, true, 500, 1000, 0, 50f, 40f));

        // Non-boss, dead, staggered, stunned, guarding, slamming, active soak, not engaged -> blocked
        Assert.IsFalse(MonsterEnemyNPC.ShouldStartCoopSoak(false, true, false, false, false, false, false, true, 500, 1000, 3, 50f, 40f));
        Assert.IsFalse(MonsterEnemyNPC.ShouldStartCoopSoak(true, false, false, false, false, false, false, true, 0, 1000, 3, 50f, 40f));
        Assert.IsFalse(MonsterEnemyNPC.ShouldStartCoopSoak(true, true, true, false, false, false, false, true, 500, 1000, 3, 50f, 40f));
        Assert.IsFalse(MonsterEnemyNPC.ShouldStartCoopSoak(true, true, false, true, false, false, false, true, 500, 1000, 3, 50f, 40f));
        Assert.IsFalse(MonsterEnemyNPC.ShouldStartCoopSoak(true, true, false, false, true, false, false, true, 500, 1000, 3, 50f, 40f));
        Assert.IsFalse(MonsterEnemyNPC.ShouldStartCoopSoak(true, true, false, false, false, true, false, true, 500, 1000, 3, 50f, 40f));
        Assert.IsFalse(MonsterEnemyNPC.ShouldStartCoopSoak(true, true, false, false, false, false, true, true, 500, 1000, 3, 50f, 40f));
        Assert.IsFalse(MonsterEnemyNPC.ShouldStartCoopSoak(true, true, false, false, false, false, false, false, 500, 1000, 3, 50f, 40f));

        // Above 85% HP or before cooldown -> blocked
        Assert.IsFalse(MonsterEnemyNPC.ShouldStartCoopSoak(true, true, false, false, false, false, false, true, 900, 1000, 2, 50f, 40f));
        Assert.IsFalse(MonsterEnemyNPC.ShouldStartCoopSoak(true, true, false, false, false, false, false, true, 500, 1000, 2, 39.9f, 40f));
    }

    [Test]
    public void BossCoopSoak_OutcomeSplitsDamageAndCracksPoiseOnSuccess_PunishesSafelyOnFail()
    {
        // Solo -> not triggered
        var solo = MonsterEnemyNPC.ComputeCoopSoakOutcome(livingArenaPlayers: 1, playersInsideRing: 1, bossAttackDamage: 100, bossPoiseMax: 200f);
        Assert.IsFalse(solo.Triggered);
        Assert.AreEqual(0, solo.DamagePerTarget);
        Assert.AreEqual(0f, solo.BossPoisePenalty);

        // 2-player success: reduced split damage + 28% poise penalty
        var ok2 = MonsterEnemyNPC.ComputeCoopSoakOutcome(livingArenaPlayers: 2, playersInsideRing: 2, bossAttackDamage: 100, bossPoiseMax: 200f);
        Assert.IsTrue(ok2.Triggered);
        Assert.IsTrue(ok2.Succeeded);
        Assert.IsFalse(ok2.HitWholeArena);
        Assert.AreEqual(2, ok2.RequiredAllies);
        Assert.AreEqual(21, ok2.DamagePerTarget);
        Assert.AreEqual(56f, ok2.BossPoisePenalty, 0.5f);

        // 4-player full stack splits damage even further than 2-player stack
        var ok4 = MonsterEnemyNPC.ComputeCoopSoakOutcome(livingArenaPlayers: 4, playersInsideRing: 4, bossAttackDamage: 100, bossPoiseMax: 300f);
        Assert.IsTrue(ok4.Succeeded);
        Assert.Less(ok4.DamagePerTarget, ok2.DamagePerTarget, "More allies stacking in soak ring must reduce per-player damage");
        Assert.AreEqual(84f, ok4.BossPoisePenalty, 0.5f);

        // Fail (only 1 of 3 inside): arena punish > baseAtk, stays <= 2x baseAtk (within RPC_ReceiveNpcDamage maxAllowed clamp)
        var fail = MonsterEnemyNPC.ComputeCoopSoakOutcome(livingArenaPlayers: 3, playersInsideRing: 1, bossAttackDamage: 100, bossPoiseMax: 200f);
        Assert.IsTrue(fail.Triggered);
        Assert.IsFalse(fail.Succeeded);
        Assert.IsTrue(fail.HitWholeArena);
        Assert.Greater(fail.DamagePerTarget, 100);
        Assert.LessOrEqual(fail.DamagePerTarget, 200, "Punish damage must not exceed RPC_ReceiveNpcDamage maxAllowed (2x ScaledAttackDamage)");
        Assert.AreEqual(0f, fail.BossPoisePenalty);

        // Boundary safety: 0 atk, 0 poise, oversized inside count never throws or yields negative
        var edge = MonsterEnemyNPC.ComputeCoopSoakOutcome(livingArenaPlayers: 2, playersInsideRing: 999, bossAttackDamage: 0, bossPoiseMax: 0f);
        Assert.IsTrue(edge.Succeeded);
        Assert.GreaterOrEqual(edge.DamagePerTarget, 8);
        Assert.AreEqual(0f, edge.BossPoisePenalty);
    }

    [Test]
    public void BossCoopSoak_InvariantsMatchNpcDamageRangeAndHumanReactionTime()
    {
        Assert.AreEqual(0.45f, MonsterEnemyNPC.BossExposedStaggerBonusRatio, 0.001f);
        Assert.GreaterOrEqual(MonsterEnemyNPC.CoopSoakTelegraphSeconds, 2.5f, "Players need >= 2.5s to react and stack");
        Assert.GreaterOrEqual(MonsterEnemyNPC.CoopSoakRingRadius, 3.5f, "Soak ring must comfortably fit 2-4 players");
        Assert.LessOrEqual(MonsterEnemyNPC.CoopSoakMaxArenaRadius, PlayerCombat.BossNpcDamageMaxRange,
            "Soak arena radius must stay within RPC_ReceiveNpcDamage BossNpcDamageMaxRange so hits are never silently dropped");
    }

    [Test]
    public void MythicDailyQuest_RequiresMythicPlusTier2_AndLevel50()
    {
        Assert.IsTrue(NpcQuestConfig.MatchesBossDifficultyRequirement(requiredTier: 0, isBoss: false, actualBossTier: 0));
        Assert.IsFalse(NpcQuestConfig.MatchesBossDifficultyRequirement(requiredTier: 2, isBoss: false, actualBossTier: 2), "Non-boss must never satisfy Mythic+ quest");
        Assert.IsFalse(NpcQuestConfig.MatchesBossDifficultyRequirement(requiredTier: 2, isBoss: true, actualBossTier: 0), "Normal boss must NOT satisfy Mythic+ daily quest");
        Assert.IsFalse(NpcQuestConfig.MatchesBossDifficultyRequirement(requiredTier: 2, isBoss: true, actualBossTier: 1), "Heroic boss must NOT satisfy Mythic+ daily quest");
        Assert.IsTrue(NpcQuestConfig.MatchesBossDifficultyRequirement(requiredTier: 2, isBoss: true, actualBossTier: 2));

        Assert.IsTrue(NpcQuestConfig.MeetsAcceptLevelRequirement(requiredMinLevel: 0, playerLevel: 1));
        Assert.IsFalse(NpcQuestConfig.MeetsAcceptLevelRequirement(requiredMinLevel: 50, playerLevel: 15), "Lv.15 must NOT accept Lv.50 Mythic+ daily quest");
        Assert.IsFalse(NpcQuestConfig.MeetsAcceptLevelRequirement(requiredMinLevel: 50, playerLevel: 49));
        Assert.IsTrue(NpcQuestConfig.MeetsAcceptLevelRequirement(requiredMinLevel: 50, playerLevel: 50));
    }

    [Test]
    public void BossInstantSummon_BlocksActiveBoss_AndImminentRespawn()
    {
        Assert.IsFalse(MonsterSpawnZone.CanTriggerInstantBossRespawn(livingCount: 1, remainingRespawnSeconds: 60f), "Cannot instant-summon while boss is alive");
        Assert.IsFalse(MonsterSpawnZone.CanTriggerInstantBossRespawn(livingCount: 0, remainingRespawnSeconds: 0f), "Cannot charge gold when boss is ready to spawn");
        Assert.IsFalse(MonsterSpawnZone.CanTriggerInstantBossRespawn(livingCount: 0, remainingRespawnSeconds: 1.2f), "Cannot charge gold when respawn is <= 1.5s away");
        Assert.IsTrue(MonsterSpawnZone.CanTriggerInstantBossRespawn(livingCount: 0, remainingRespawnSeconds: 10f));
    }

    [Test]
    public void PostBossMvpSummary_FormatsEnglishAndThaiCleanly_WithSupportAndTime()
    {
        string en = MonsterEnemyNPC.FormatPostBossMvpSummary("Minotaur", bossTier: 2, "Aurelia", 14200, 62, "Elara", 38, "Elara", 3, 95, thai: false);
        Assert.IsTrue(en.Contains("Minotaur") && en.Contains("[MYTHIC+]") && en.Contains("1:35"));
        Assert.IsTrue(en.Contains("MVP: Aurelia") && en.Contains("62%") && en.Contains("#2 Elara (38%)"));
        Assert.IsTrue(en.Contains("Support: Elara (3 heal/revive)"));

        string th = MonsterEnemyNPC.FormatPostBossMvpSummary("BossOgre", bossTier: 0, "Aurelia", 5000, 100, "", 0, "", 0, 42, thai: true);
        Assert.IsTrue(th.Contains("BossOgre") && th.Contains("42วิ") && th.Contains("MVP: Aurelia (100%"));
        Assert.IsFalse(th.Contains("#2"), "Solo clear should not show runner-up");
        Assert.IsFalse(th.Contains("ซัพพอร์ต"), "Zero support actions should omit support badge");
    }

    [Test]
    public void QuestSystemManager_PrunesDestroyedSubscribedEnemies()
    {
        var mgrGo = new GameObject("TestQuestMgrPrune");
        var enemyGo = new GameObject("TestDestroyedEnemy");
        try
        {
            var mgr = mgrGo.AddComponent<QuestSystemManager>();
            var enemy = enemyGo.AddComponent<EnemyNPC>();
            var field = typeof(QuestSystemManager).GetField("_subscribedEnemies", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            Assert.IsNotNull(field);
            var set = (HashSet<EnemyNPC>)field.GetValue(mgr);
            set.Add(enemy);
            Assert.AreEqual(1, set.Count);

            UnityEngine.Object.DestroyImmediate(enemyGo);
            int removed = mgr.PruneDestroyedSubscribedEnemies();
            Assert.AreEqual(1, removed);
            Assert.AreEqual(0, set.Count);
        }
        finally
        {
            if (enemyGo != null) UnityEngine.Object.DestroyImmediate(enemyGo);
            UnityEngine.Object.DestroyImmediate(mgrGo);
        }
    }

    [Test]
    public void OutOfCombatHpRegen_GraduallyHealsAfterDelay_BlocksInCombatPvpAndNearbyThreat()
    {
        // Dead or invalid MaxHP -> 0
        Assert.AreEqual(0f, PlayerCombat.ComputePassiveHpRegenPerSecond(500, inSafeZone: true, isDead: true, 99f, false, false, false));
        Assert.AreEqual(0f, PlayerCombat.ComputePassiveHpRegenPerSecond(0, inSafeZone: false, isDead: false, 99f, false, false, false));

        // SafeZone -> fast sanctuary heal (15% MaxHP/s, min 10)
        Assert.AreEqual(75f, PlayerCombat.ComputePassiveHpRegenPerSecond(500, inSafeZone: true, isDead: false, 0f, true, true, true), 0.01f);

        // Outside SafeZone: blocked during combat delay, nearby aggro hostile, PvP cooldown, or busy casting/attacking
        Assert.AreEqual(0f, PlayerCombat.ComputePassiveHpRegenPerSecond(500, false, false, 4.4f, false, false, false));
        Assert.AreEqual(0f, PlayerCombat.ComputePassiveHpRegenPerSecond(500, false, false, 12f, hasNearbyHostile: true, false, false));
        Assert.AreEqual(0f, PlayerCombat.ComputePassiveHpRegenPerSecond(500, false, false, 12f, false, isInPvpCooldown: true, false));
        Assert.AreEqual(0f, PlayerCombat.ComputePassiveHpRegenPerSecond(500, false, false, 12f, false, false, isActionBusy: true));

        // After delay & safe from threats: gradual 4.5% MaxHP/s (not instant full!)
        float ooc500 = PlayerCombat.ComputePassiveHpRegenPerSecond(500, false, false, PlayerCombat.OutOfCombatRegenDelaySeconds, false, false, false);
        Assert.AreEqual(22.5f, ooc500, 0.01f);
        Assert.Less(ooc500, 500f * 0.10f, "Out-of-combat regen must be gradual, not instant full-heal");

        // Low MaxHP floor -> at least 4 HP/s
        Assert.AreEqual(4f, PlayerCombat.ComputePassiveHpRegenPerSecond(60, false, false, 10f, false, false, false), 0.01f);
    }

    [Test]
    public void LootDropSystem_CampsDropOnlyNormalRareEpic_LegendaryIsBossOnly()
    {
        Assert.AreEqual(0f, ItemRegistry.LegendaryChance, 0.0001f);
        Assert.AreEqual(0f, ItemRegistry.EnemyLegendaryChance, 0.0001f);
        Assert.GreaterOrEqual(ItemRegistry.BossLegendaryChance, 0.099f);

        Assert.IsFalse(LootDropSystem.IsItemTierAllowedForDrop(isBoss: false, ItemTier.Legendary));
        Assert.IsFalse(LootDropSystem.IsItemTierAllowedForDrop(isBoss: false, ItemTier.Mythic));
        Assert.IsTrue(LootDropSystem.IsItemTierAllowedForDrop(isBoss: false, ItemTier.Epic));
        Assert.IsTrue(LootDropSystem.IsItemTierAllowedForDrop(isBoss: true, ItemTier.Legendary));

        // ItemRegistry.RollTieredLoot must cap at Epic even at fixedRoll01 = 1.0f
        ItemRegistry.RollTieredLoot(out ItemTier tieredMax, fixedRoll01: 1.0f);
        Assert.AreEqual(ItemTier.Epic, tieredMax);

        // Regular camp enemies & camp chests must NEVER roll Legendary even for Top DPS with 100% share and roll = 1.0f
        foreach (bool isChest in new[] { false, true })
        {
            var odds = LootDropSystem.CalculatePlayerTierOdds(isBoss: false, damageShare: 1f, isTopDps: true, isChest: isChest, bossDifficultyTier: 2);
            Assert.AreEqual(0f, odds.legendaryChance, 0.0001f);
            Assert.AreEqual(1f, odds.normalChance + odds.rareChance + odds.epicChance, 0.001f);

            foreach (float r in new[] { 0f, 0.5f, 0.9f, 0.9999f, 1.0f })
            {
                var dropped = LootDropSystem.RollDamageWeightedLoot(isBoss: false, 1f, true, out ItemTier tier, out _, fixedRoll01: r, isChest: isChest, bossDifficultyTier: 2, looterLevel: 80);
                Assert.IsNotNull(dropped);
                Assert.Less(tier, ItemTier.Legendary, $"Non-boss (isChest={isChest}, roll={r}) must never drop Legendary/Mythic!");
            }
        }

        // Boss drops MUST allow Legendary and scale up on Heroic & Mythic+
        var bossNormal = LootDropSystem.CalculatePlayerTierOdds(isBoss: true, 1f, true, isChest: true, bossDifficultyTier: 0);
        var bossHeroic = LootDropSystem.CalculatePlayerTierOdds(isBoss: true, 1f, true, isChest: true, bossDifficultyTier: 1);
        var bossMythic = LootDropSystem.CalculatePlayerTierOdds(isBoss: true, 1f, true, isChest: true, bossDifficultyTier: 2);
        Assert.Greater(bossNormal.legendaryChance, 0.05f);
        Assert.Greater(bossHeroic.legendaryChance, bossNormal.legendaryChance);
        Assert.GreaterOrEqual(bossMythic.legendaryChance, bossHeroic.legendaryChance);

        LootDropSystem.RollDamageWeightedLoot(isBoss: true, 1f, true, out ItemTier bossMaxTier, out _, fixedRoll01: 0.9999f, isChest: true, bossDifficultyTier: 0, looterLevel: 30);
        Assert.AreEqual(ItemTier.Legendary, bossMaxTier);

        // Verify all non-boss MonsterAnimationConfig assets contain no Legendary/Mythic entries
        foreach (var guid in AssetDatabase.FindAssets("t:MonsterAnimationConfig"))
        {
            var cfg = AssetDatabase.LoadAssetAtPath<MonsterAnimationConfig>(AssetDatabase.GUIDToAssetPath(guid));
            if (cfg == null || cfg.isBoss || cfg.lootDrops == null) continue;
            foreach (var d in cfg.lootDrops)
            {
                if (d == null || d.item == null) continue;
                Assert.Less(d.item.tier, ItemTier.Legendary, $"Non-boss config '{cfg.monsterName}' contains Legendary+ drop '{d.item.itemId}'");
            }
        }
    }

    [Test]
    public void BossAndNormalBaseStats_PreserveLv1To30_AndSoftCapMythicPlusEndgame()
    {
        // Lv.1-30 normal mobs preserved exactly
        EnemyNPC.ComputeNormalEnemyBaseStats(1, out int hp1, out int atk1, out int def1, out int exp1);
        Assert.AreEqual(75, hp1); Assert.AreEqual(10, atk1); Assert.AreEqual(0, def1); Assert.AreEqual(50, exp1);
        EnemyNPC.ComputeNormalEnemyBaseStats(20, out int hp20, out int atk20, out int def20, out _);
        Assert.AreEqual(597, hp20); Assert.AreEqual(38, atk20); Assert.AreEqual(9, def20);

        // Lv.20-30 bosses preserved exactly
        EnemyNPC.ComputeBossBaseStats(25, out int bhp25, out int batk25, out int bdef25, out int bexp25);
        Assert.AreEqual(2700, bhp25); Assert.AreEqual(58, batk25); Assert.AreEqual(14, bdef25); Assert.AreEqual(1600, bexp25);

        // Lv.75 Mythic+ boss soft-capped (preventing double-dip with x2.45 HP / x1.45 ATK)
        EnemyNPC.ComputeBossBaseStats(75, out int bhp75, out int batk75, out int bdef75, out int bexp75);
        Assert.Greater(bhp75, 3600);
        Assert.LessOrEqual(bhp75, 6000, "Mythic+ Lv.75 base boss HP must be soft-capped to avoid 160k+ 4P sponge");
        Assert.LessOrEqual(batk75, 100, "Mythic+ Lv.75 base boss ATK must be soft-capped to avoid instant one-shots");
        Assert.LessOrEqual(bdef75, 30, "Mythic+ Lv.75 base boss DEF must stay penetrable for Lv.50-80 players");
        Assert.Greater(bexp75, bexp25);

        // Co-op 4-player boss scaling smooth & monotonic
        Assert.AreEqual(1.00f, EnemyNPC.ComputeCoopBossHealthMultiplier(1), 0.001f);
        Assert.AreEqual(3.10f, EnemyNPC.ComputeCoopBossHealthMultiplier(4), 0.001f);
        Assert.AreEqual(1.30f, EnemyNPC.ComputeCoopBossAttackMultiplier(4), 0.001f);
        Assert.AreEqual(1.24f, EnemyNPC.ComputeCoopBossDefenseMultiplier(4), 0.001f);

        // Aurelia 3-hit combo (2 normal + 1 finisher) reaches Empowered Valor threshold (50) just like Elara
        float aureliaComboValor = AureliaSkillCatalog.ValorGainNormalHit * 2f + AureliaSkillCatalog.ValorGainComboFinisher;
        Assert.GreaterOrEqual(aureliaComboValor, AureliaSkillCatalog.ValorPoiseThreshold);
    }

    [Test]
    public void BossDamageSyncThrottle_SendsFirstHitAndFlushImmediately_ThrottlesBursts()
    {
        Assert.IsTrue(EnemyNPC.ShouldSendThrottledDamageSync(isFirstHitFromPlayer: true, forceFlush: false, elapsedSinceLastSync: 0f, minIntervalSeconds: 0.25f));
        Assert.IsTrue(EnemyNPC.ShouldSendThrottledDamageSync(isFirstHitFromPlayer: false, forceFlush: true, elapsedSinceLastSync: 0.01f, minIntervalSeconds: 0.25f));
        Assert.IsFalse(EnemyNPC.ShouldSendThrottledDamageSync(isFirstHitFromPlayer: false, forceFlush: false, elapsedSinceLastSync: 0.10f, minIntervalSeconds: 0.25f));
        Assert.IsTrue(EnemyNPC.ShouldSendThrottledDamageSync(isFirstHitFromPlayer: false, forceFlush: false, elapsedSinceLastSync: 0.25f, minIntervalSeconds: 0.25f));
    }

    [Test]
    public void MonsterGrounding_ComputeGroundedSpawnY_SupportsScaledBossesAndNormalMobs()
    {
        // Normal 1.2x Orc (capH=1.99, cy=0 -> pivH=1.194)
        float orcY = MonsterSpawnZone.ComputeGroundedSpawnY(floorY: 1.16f, capsuleHeight: 1.99f, capsuleCenterY: 0f, lossyScaleY: 1.2f);
        Assert.AreEqual(2.354f, orcY, 0.01f);

        // Scaled 3.0x DragonFly on Red_Boss_Arena deck Y=2.08 (capH=3.34, cy=0 -> pivH=5.01, NOT hardcoded +1.2!)
        float dragonY = MonsterSpawnZone.ComputeGroundedSpawnY(floorY: 2.08f, capsuleHeight: 3.34f, capsuleCenterY: 0f, lossyScaleY: 3.0f);
        Assert.AreEqual(7.09f, dragonY, 0.01f);

        // Scaled 3.0x LordOfDeath on swamp Y=0.52 (capH=2.89 -> pivH=4.335)
        float lichY = MonsterSpawnZone.ComputeGroundedSpawnY(floorY: 0.52f, capsuleHeight: 2.89f, capsuleCenterY: 0f, lossyScaleY: 3.0f);
        Assert.AreEqual(4.855f, lichY, 0.01f);

        // Scaled 2.0x Minotaur on temple arena deck Y=2.39 (capH=3.90 -> pivH=3.90)
        float minoY = MonsterSpawnZone.ComputeGroundedSpawnY(floorY: 2.39f, capsuleHeight: 3.90f, capsuleCenterY: 0f, lossyScaleY: 2.0f);
        Assert.AreEqual(6.29f, minoY, 0.01f);

        // Negative/tiny scale clamps safely above floor
        float minClamp = MonsterSpawnZone.ComputeGroundedSpawnY(floorY: 2.0f, capsuleHeight: 0.1f, capsuleCenterY: 0f, lossyScaleY: 0.1f);
        Assert.AreEqual(2.2f, minClamp, 0.001f);
    }

    [Test]
    public void MonsterHillMovement_WalkableTerrainMeshAndUpwardSlope_NotBlockedAsWall()
    {
        // MeshCollider ground like 1_Terrain_Base (bounds.max.y=165m across mountain continent) must NOT act as horizontal wall
        Assert.IsFalse(MonsterEnemyNPC.ShouldTreatColliderAsHorizontalObstacle("1_Terrain_Base", 0, false, false, 165.2f, 5.0f, 0.9f));
        Assert.IsFalse(MonsterEnemyNPC.ShouldTreatColliderAsHorizontalObstacle("Red_Boss_Arena", 0, false, false, 15.1f, 2.08f, 0.9f));
        Assert.IsFalse(MonsterEnemyNPC.ShouldTreatColliderAsHorizontalObstacle("2A_Continent_Dirt_Roads", 0, false, false, 18.0f, 2.5f, 0.9f));
        Assert.IsFalse(MonsterEnemyNPC.ShouldTreatColliderAsHorizontalObstacle("Water_Unified_Plane", 4, false, false, 44.39f, 2.0f, 0.9f));
        Assert.IsFalse(MonsterEnemyNPC.ShouldTreatColliderAsHorizontalObstacle("Bush_NoCol_01", 0, false, false, 4.0f, 1.0f, 0.9f));

        // Actual vertical obstacles (walls, houses, tree trunks, pillars) above step height MUST still block
        Assert.IsTrue(MonsterEnemyNPC.ShouldTreatColliderAsHorizontalObstacle("2D_Tudor_House_02", 0, false, false, 9.6f, 2.24f, 0.9f));
        Assert.IsTrue(MonsterEnemyNPC.ShouldTreatColliderAsHorizontalObstacle("Capital_Wall_Segment", 0, false, false, 24.0f, 2.24f, 0.9f));
        Assert.IsFalse(MonsterEnemyNPC.ShouldTreatColliderAsHorizontalObstacle("Low_Curb_Stone", 0, false, false, 2.6f, 2.24f, 0.9f));

        // Upward penetration normal (walkable slope up to ~63 deg) must be ignored instead of pushing enemies down hills
        Assert.IsTrue(MonsterEnemyNPC.ShouldIgnoreSlopePenetration(new Vector3(0.5f, 0.72f, 0.0f).normalized));
        Assert.IsFalse(MonsterEnemyNPC.ShouldIgnoreSlopePenetration(new Vector3(1.0f, 0.05f, 0.0f).normalized));
    }

    [Test]
    public void PlayerAndMonsterAnimators_HaveStealthAssassination_AndSkillCastCombatExit()
    {
        var playerAc = AssetDatabase.LoadAssetAtPath<UnityEditor.Animations.AnimatorController>(
            "Assets/_Project/Prefabs/GreatSwordPrefab/PlayerAnimator.controller");
        Assert.IsNotNull(playerAc, "PlayerAnimator.controller must exist");

        UnityEditor.Animations.AnimatorState stealth = null;
        foreach (var cs in playerAc.layers[0].stateMachine.states)
            if (cs.state.name == "Stealth Assassination") { stealth = cs.state; break; }
        Assert.IsNotNull(stealth, "PlayerAnimator.controller Base Layer must contain 'Stealth Assassination'");
        Assert.IsNotNull(stealth.motion, "'Stealth Assassination' state must have a slash AnimationClip assigned");
        Assert.Greater(stealth.transitions.Length, 0, "'Stealth Assassination' must exit back to locomotion/idle");

        var monsterAc = AssetDatabase.LoadAssetAtPath<UnityEditor.Animations.AnimatorController>(
            "Assets/Organ/MonsterSystem/Animations/AC_Monster_Base.controller");
        Assert.IsNotNull(monsterAc, "AC_Monster_Base.controller must exist");

        bool hasCombatExit = false;
        foreach (var csm in monsterAc.layers[0].stateMachine.stateMachines)
        {
            if (csm.stateMachine.name != "Skills") continue;
            foreach (var cs in csm.stateMachine.states)
            {
                if (cs.state.name != "Skill_Cast") continue;
                foreach (var tr in cs.state.transitions)
                {
                    if (tr.destinationState == null || tr.destinationState.name != "Locomotion") continue;
                    foreach (var cond in tr.conditions)
                        if (cond.parameter == "IsCombat" && cond.mode == UnityEditor.Animations.AnimatorConditionMode.IfNot)
                            hasCombatExit = true;
                }
            }
        }
        Assert.IsTrue(hasCombatExit, "AC_Monster_Base Skills/Skill_Cast must have a !IsCombat exit to Locomotion so disengaged DragonFly never loops meteors");
    }

    [Test]
    public void GameAudioLibrary_RestoresOriginalWarmProceduralUiSounds()
    {
        var lib = AssetDatabase.LoadAssetAtPath<UnityEngine.Object>("Assets/_Project/Resources/Audio/GameAudioLibrary.asset");
        Assert.IsNotNull(lib, "GameAudioLibrary.asset must exist");
        var so = new SerializedObject(lib);
        foreach (string field in new[] { "uiClick", "uiHover", "uiOpen", "uiClose" })
        {
            var entry = so.FindProperty(field);
            Assert.IsNotNull(entry, $"GameAudioLibrary must have '{field}' field");
            Assert.IsNull(entry.FindPropertyRelative("clip").objectReferenceValue, $"'{field}.clip' must be null to play warm original procedural UI sound");
            Assert.AreEqual(0, entry.FindPropertyRelative("variations").arraySize, $"'{field}.variations' must be empty");
        }
    }

    [Test]
    public void AudioManager_HasComfortableFirstLaunchDefaults_AndHeadroomCeiling()
    {
        Assert.LessOrEqual(GameAudioManager.DefaultMasterVolume, 0.55f, "Default Master volume should be comfortable on first launch");
        Assert.LessOrEqual(GameAudioManager.DefaultSfxVolume, 0.65f);
        Assert.LessOrEqual(GameAudioManager.DefaultBgmVolume, 0.50f);
        // Even at 100% slider, AudioListener volume stays below ear-blasting 0 dBFS
        float maxListener = GameAudioManager.ComputeListenerVolume(1.0f);
        Assert.Greater(maxListener, 0.35f);
        Assert.LessOrEqual(maxListener, 0.60f);
        Assert.AreEqual(0f, GameAudioManager.ComputeListenerVolume(0f), 0.0001f);
        Assert.Less(GameAudioManager.ComputePerceptualGain(0.5f), 0.5f, "Perceptual gain curve should attenuate mid-range smoothly");
    }

    [Test]
    public void StatAllocation_CapsStaminaAt400_AndBlocksSpendingPastLimits()
    {
        Assert.AreEqual(400f, PlayerCombat.HardMaxStaminaCap, 0.01f);
        Assert.IsTrue(PlayerCombat.CanAllocateStat(PlayerStatType.END, currentStatValue: 20, currentMaxStamina: 210f));
        Assert.IsFalse(PlayerCombat.CanAllocateStat(PlayerStatType.END, currentStatValue: 45, currentMaxStamina: 400f),
            "END allocation must be blocked once MaxStamina reaches 400");
        Assert.IsFalse(PlayerCombat.CanAllocateStat(PlayerStatType.END, currentStatValue: PlayerCombat.MaxEndStatValue, currentMaxStamina: 380f));
        Assert.IsTrue(PlayerCombat.CanAllocateStat(PlayerStatType.STR, currentStatValue: 49, currentMaxStamina: 100f));
        Assert.IsFalse(PlayerCombat.CanAllocateStat(PlayerStatType.STR, currentStatValue: PlayerCombat.MaxSingleStatValue, currentMaxStamina: 100f),
            "STR/VIT/AGI must be blocked at MaxSingleStatValue so leveling up cannot bypass cap");
        Assert.IsFalse(PlayerCombat.CanAllocateStat(PlayerStatType.VIT, currentStatValue: 50, currentMaxStamina: 100f));
        Assert.IsFalse(PlayerCombat.CanAllocateStat(PlayerStatType.AGI, currentStatValue: 50, currentMaxStamina: 100f));
    }

    [Test]
    public void BossDifficultyRebalance_IncreasesAllThreeTiers_AndPotionCooldownsPreventSpam()
    {
        MonsterEnemyNPC.GetBossDifficultyMultipliers(0, out float nHp, out float nAtk, out float nPoise);
        MonsterEnemyNPC.GetBossDifficultyMultipliers(1, out float hHp, out float hAtk, out float hPoise);
        MonsterEnemyNPC.GetBossDifficultyMultipliers(2, out float mHp, out float mAtk, out float mPoise);

        Assert.Greater(nHp, 1.15f); Assert.Greater(nAtk, 1.10f); Assert.Greater(nPoise, 1.05f);
        Assert.Greater(hHp, nHp); Assert.Greater(hAtk, nAtk); Assert.Greater(hPoise, nPoise);
        Assert.Greater(mHp, hHp); Assert.Greater(mAtk, hAtk); Assert.Greater(mPoise, hPoise);

        // Shared potion cooldown prevents multi-slot hotbar / bag cheese during boss fights
        float hpBossCd = InventoryManager.ComputeEffectivePotionCooldown(isBossFight: true, isHp: true, isStamina: false, isPurify: false);
        float hpNormCd = InventoryManager.ComputeEffectivePotionCooldown(isBossFight: false, isHp: true, isStamina: false, isPurify: false);
        float staBossCd = InventoryManager.ComputeEffectivePotionCooldown(isBossFight: true, isHp: false, isStamina: true, isPurify: false);
        Assert.GreaterOrEqual(hpNormCd, 5.0f);
        Assert.Greater(hpBossCd, hpNormCd);
        Assert.GreaterOrEqual(staBossCd, 6.0f);
    }

    [Test]
    public void StylizedTreasureChest_PrefabLoadsWithLidAndPadlockPivots()
    {
        var prefab = Resources.Load<GameObject>("Prefabs/StylizedTreasureChest");
        Assert.IsNotNull(prefab, "Resources/Prefabs/StylizedTreasureChest.prefab must exist");
        Transform lid = null, padlock = null;
        foreach (var t in prefab.GetComponentsInChildren<Transform>(true))
        {
            if (t.name == "LidPivot") lid = t;
            if (t.name == "PadlockPivot") padlock = t;
        }
        Assert.IsNotNull(lid, "Treasure chest prefab must contain LidPivot");
        Assert.IsNotNull(padlock, "Treasure chest prefab must contain PadlockPivot for Stage-2 unlock pop animation");
    }

    [Test]
    public void PrefabsAndSettings_HaveFixedPasswordPopup_ReviveBarSprite_And4KCanvasScaler()
    {
        var crp = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/UI game Most/CreateRoomPanel.prefab");
        Assert.IsNotNull(crp);
        var pp = crp.GetComponentInChildren<PasswordPopupUI>(true);
        Assert.IsNotNull(pp);
        Assert.IsNotNull(new SerializedObject(pp).FindProperty("panelRoot").objectReferenceValue, "PasswordPopupUI.panelRoot must be assigned");

        var prompt = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Project/Prefabs/UI/UI_InteractionPrompt.prefab");
        Assert.IsNotNull(prompt);
        UnityEngine.UI.Image holdFill = null;
        foreach (var img in prompt.GetComponentsInChildren<UnityEngine.UI.Image>(true))
            if (img.name == "HoldProgressFill") { holdFill = img; break; }
        Assert.IsNotNull(holdFill);
        Assert.IsNotNull(holdFill.sprite, "HoldProgressFill must have a Sprite assigned so Image.Type.Filled renders progress smoothly");

        var canvas = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/UI game Most/Canvas.prefab");
        Assert.IsNotNull(canvas);
        Assert.AreEqual(0.5f, canvas.GetComponent<UnityEngine.UI.CanvasScaler>().matchWidthOrHeight, 0.01f);

        var elf = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Organ/Models/Prefab/Role/elf-wizard/MageFinal/Elf6.prefab");
        Assert.IsNotNull(elf);
        Assert.IsNotNull(new SerializedObject(elf.GetComponent<InventoryManager>()).FindProperty("worldItemPrefab").objectReferenceValue, "Elf6 InventoryManager.worldItemPrefab must be wired");
    }

    [Test]
    public void PlayerDropAndTrade_AreDisabled()
    {
        var go = new GameObject("TempInvTest");
        try
        {
            var inv = go.AddComponent<InventoryManager>();
            Assert.IsFalse(inv.DropItem(0), "Player inventory DropItem must return false when disabled");
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(go);
        }
    }

    [MenuItem("Tools/GAME-FINAL-MMO/Run Core Unit Tests")]
    public static string RunAllFromEditor()
    {
        var suite = new GameCoreSystemsTests();
        var tests = new (string name, Action fn)[]
        {
            (nameof(ShopCatalog_HasNoBuySellArbitrage_AndIncludesPurifyElixir), suite.ShopCatalog_HasNoBuySellArbitrage_AndIncludesPurifyElixir),
            (nameof(CraftingCatalog_UsesAll10MonsterAndBossMaterials_WithNoArbitrage), suite.CraftingCatalog_UsesAll10MonsterAndBossMaterials_WithNoArbitrage),
            (nameof(EnhancementSystem_CatalystsBoostBarsAndRate_AndDefensiveRoleCapHolds), suite.EnhancementSystem_CatalystsBoostBarsAndRate_AndDefensiveRoleCapHolds),
            (nameof(Level80Curve_IsMonotonic_AndEndgameSoftCapPreventsPowerExplosion), suite.Level80Curve_IsMonotonic_AndEndgameSoftCapPreventsPowerExplosion),
            (nameof(PvpEqualizer_PreventsLevel80OneShottingLevel15), suite.PvpEqualizer_PreventsLevel80OneShottingLevel15),
            (nameof(ShieldGuardDurability_ScalesMonotonicallyAcrossTiersT0ToT4), suite.ShieldGuardDurability_ScalesMonotonicallyAcrossTiersT0ToT4),
            (nameof(SaveIntegrityHash_DetectsGoldLevelAndEnhancementTampering), suite.SaveIntegrityHash_DetectsGoldLevelAndEnhancementTampering),
            (nameof(WeaponParity_GreatSword7_Mage7_AndMageIconsIntact), suite.WeaponParity_GreatSword7_Mage7_AndMageIconsIntact),
            (nameof(DailyBountyDate_ReturnsValidIsoUtcDate), suite.DailyBountyDate_ReturnsValidIsoUtcDate),
            (nameof(MultiQuestSystem_AllowsUpTo4ConcurrentQuests_Blocks5th_AndAbandonFreesSlot), suite.MultiQuestSystem_AllowsUpTo4ConcurrentQuests_Blocks5th_AndAbandonFreesSlot),
            (nameof(PurifyAndDragonfireElixirs_HaveValidCleanseAndHealDefinitions), suite.PurifyAndDragonfireElixirs_HaveValidCleanseAndHealDefinitions),
            (nameof(BossOutOfCombatRegen_IsGentleAndCapped_NeverHealsThousandsPerTickSolo), suite.BossOutOfCombatRegen_IsGentleAndCapped_NeverHealsThousandsPerTickSolo),
            (nameof(CampRangedProjectile_TracksMovingArc_AndHitsPlayerMidFlight), suite.CampRangedProjectile_TracksMovingArc_AndHitsPlayerMidFlight),
            (nameof(PlayerAnimators_HaveAnyStateToDeath_AndDeathGuards), suite.PlayerAnimators_HaveAnyStateToDeath_AndDeathGuards),
            (nameof(EnhancementSystem_ComputeSalvageYield_ReturnsValidGoldAndCatalysts), suite.EnhancementSystem_ComputeSalvageYield_ReturnsValidGoldAndCatalysts),
            (nameof(Skill3AndAudioCues_AreDefinedForBothHeroes), suite.Skill3AndAudioCues_AreDefinedForBothHeroes),
            (nameof(InventoryStackMatching_AutoMerge_HotbarAssign_AndReviveGuard), suite.InventoryStackMatching_AutoMerge_HotbarAssign_AndReviveGuard),
            (nameof(PrivateRoomPasswordHash_VerifiesCorrectPassword_RejectsWrong_AndSupportsLegacy), suite.PrivateRoomPasswordHash_VerifiesCorrectPassword_RejectsWrong_AndSupportsLegacy),
            (nameof(PlayerTrade_SanitizesIncomingOffers_AndCanonicalDigestPreventsVersionCollision), suite.PlayerTrade_SanitizesIncomingOffers_AndCanonicalDigestPreventsVersionCollision),
            (nameof(WorldItemPrefab_HasAllowStateAuthorityOverrideFlagEnabled), suite.WorldItemPrefab_HasAllowStateAuthorityOverrideFlagEnabled),
            (nameof(MythicBossDropPromotion_RequiresMythicPlusTier_AndLevel30), suite.MythicBossDropPromotion_RequiresMythicPlusTier_AndLevel30),
            (nameof(LegacyLocalQuestSave_MigratesAutomaticallyToScopedAccountFile), suite.LegacyLocalQuestSave_MigratesAutomaticallyToScopedAccountFile),
            (nameof(CampPartialClearReset_TriggersAfter3MinutesOfInactivity_OnlyWhenNotEngaged), suite.CampPartialClearReset_TriggersAfter3MinutesOfInactivity_OnlyWhenNotEngaged),
            (nameof(LootChest_BlocksUnconfiguredAndZeroDamagePlayers_NeverGrantsFalseTopDps), suite.LootChest_BlocksUnconfiguredAndZeroDamagePlayers_NeverGrantsFalseTopDps),
            (nameof(CraftingCatalog_IncludesAll8MythicSetPieces), suite.CraftingCatalog_IncludesAll8MythicSetPieces),
            (nameof(EquipmentSetBonus_Computes2And4PieceSolarAndAstralBonuses), suite.EquipmentSetBonus_Computes2And4PieceSolarAndAstralBonuses),
            (nameof(WorldItemPrefab_HasHighPingSafeDespawnDelay), suite.WorldItemPrefab_HasHighPingSafeDespawnDelay),
            (nameof(LocalQuestSaveIntegrityHash_DetectsTampering_AndAllowsLegacyUnsigned), suite.LocalQuestSaveIntegrityHash_DetectsTampering_AndAllowsLegacyUnsigned),
            (nameof(MythicPlusBossAffix_AssignsDeterministically_AndAppliesOnlyOnTier2), suite.MythicPlusBossAffix_AssignsDeterministically_AndAppliesOnlyOnTier2),
            (nameof(MonsterSpawnZone_AuthoritativeResetAndDestroy_ClearDamageLedgerAndTimestamp), suite.MonsterSpawnZone_AuthoritativeResetAndDestroy_ClearDamageLedgerAndTimestamp),
            (nameof(SharedPotionRefund_RefundsValidPendingShare_RejectsForgedDuplicateAndExpired), suite.SharedPotionRefund_RefundsValidPendingShare_RejectsForgedDuplicateAndExpired),
            (nameof(PrivateRoomPasswordHash_BindsSessionIdToSalt_PreventsCrossRoomCollision), suite.PrivateRoomPasswordHash_BindsSessionIdToSalt_PreventsCrossRoomCollision),
            (nameof(PhotonAppSettings_HasNonEmptyAppVersion_AndFixedRegion), suite.PhotonAppSettings_HasNonEmptyAppVersion_AndFixedRegion),
            (nameof(NpcDamageSourceGuard_AllowsNpcAuthorityAndSelf_BlocksThirdPartySpoof), suite.NpcDamageSourceGuard_AllowsNpcAuthorityAndSelf_BlocksThirdPartySpoof),
            (nameof(PvpKillCredit_DeduplicatesSameVictimDeath_AndCooldownSpam), suite.PvpKillCredit_DeduplicatesSameVictimDeath_AndCooldownSpam),
            (nameof(ShopCatalog_HasNoBuyToSalvageArbitrage), suite.ShopCatalog_HasNoBuyToSalvageArbitrage),
            (nameof(AssetHealth_NoDuplicateFinalTestFbx_NoCommittedOAuthSecret_AndTgaBudget), suite.AssetHealth_NoDuplicateFinalTestFbx_NoCommittedOAuthSecret_AndTgaBudget),
            (nameof(BossCoopSoak_NeverTriggersSolo_RespectsHpThresholdCooldownAndStates), suite.BossCoopSoak_NeverTriggersSolo_RespectsHpThresholdCooldownAndStates),
            (nameof(BossCoopSoak_OutcomeSplitsDamageAndCracksPoiseOnSuccess_PunishesSafelyOnFail), suite.BossCoopSoak_OutcomeSplitsDamageAndCracksPoiseOnSuccess_PunishesSafelyOnFail),
            (nameof(BossCoopSoak_InvariantsMatchNpcDamageRangeAndHumanReactionTime), suite.BossCoopSoak_InvariantsMatchNpcDamageRangeAndHumanReactionTime),
            (nameof(MythicDailyQuest_RequiresMythicPlusTier2_AndLevel50), suite.MythicDailyQuest_RequiresMythicPlusTier2_AndLevel50),
            (nameof(BossInstantSummon_BlocksActiveBoss_AndImminentRespawn), suite.BossInstantSummon_BlocksActiveBoss_AndImminentRespawn),
            (nameof(PostBossMvpSummary_FormatsEnglishAndThaiCleanly_WithSupportAndTime), suite.PostBossMvpSummary_FormatsEnglishAndThaiCleanly_WithSupportAndTime),
            (nameof(QuestSystemManager_PrunesDestroyedSubscribedEnemies), suite.QuestSystemManager_PrunesDestroyedSubscribedEnemies),
            (nameof(OutOfCombatHpRegen_GraduallyHealsAfterDelay_BlocksInCombatPvpAndNearbyThreat), suite.OutOfCombatHpRegen_GraduallyHealsAfterDelay_BlocksInCombatPvpAndNearbyThreat),
            (nameof(LootDropSystem_CampsDropOnlyNormalRareEpic_LegendaryIsBossOnly), suite.LootDropSystem_CampsDropOnlyNormalRareEpic_LegendaryIsBossOnly),
            (nameof(BossAndNormalBaseStats_PreserveLv1To30_AndSoftCapMythicPlusEndgame), suite.BossAndNormalBaseStats_PreserveLv1To30_AndSoftCapMythicPlusEndgame),
            (nameof(BossDamageSyncThrottle_SendsFirstHitAndFlushImmediately_ThrottlesBursts), suite.BossDamageSyncThrottle_SendsFirstHitAndFlushImmediately_ThrottlesBursts),
            (nameof(MonsterGrounding_ComputeGroundedSpawnY_SupportsScaledBossesAndNormalMobs), suite.MonsterGrounding_ComputeGroundedSpawnY_SupportsScaledBossesAndNormalMobs),
            (nameof(MonsterHillMovement_WalkableTerrainMeshAndUpwardSlope_NotBlockedAsWall), suite.MonsterHillMovement_WalkableTerrainMeshAndUpwardSlope_NotBlockedAsWall),
            (nameof(PlayerAndMonsterAnimators_HaveStealthAssassination_AndSkillCastCombatExit), suite.PlayerAndMonsterAnimators_HaveStealthAssassination_AndSkillCastCombatExit),
            (nameof(GameAudioLibrary_RestoresOriginalWarmProceduralUiSounds), suite.GameAudioLibrary_RestoresOriginalWarmProceduralUiSounds),
            (nameof(AudioManager_HasComfortableFirstLaunchDefaults_AndHeadroomCeiling), suite.AudioManager_HasComfortableFirstLaunchDefaults_AndHeadroomCeiling),
            (nameof(StatAllocation_CapsStaminaAt400_AndBlocksSpendingPastLimits), suite.StatAllocation_CapsStaminaAt400_AndBlocksSpendingPastLimits),
            (nameof(BossDifficultyRebalance_IncreasesAllThreeTiers_AndPotionCooldownsPreventSpam), suite.BossDifficultyRebalance_IncreasesAllThreeTiers_AndPotionCooldownsPreventSpam),
            (nameof(StylizedTreasureChest_PrefabLoadsWithLidAndPadlockPivots), suite.StylizedTreasureChest_PrefabLoadsWithLidAndPadlockPivots),
            (nameof(PrefabsAndSettings_HaveFixedPasswordPopup_ReviveBarSprite_And4KCanvasScaler), suite.PrefabsAndSettings_HaveFixedPasswordPopup_ReviveBarSprite_And4KCanvasScaler),
            (nameof(PlayerDropAndTrade_AreDisabled), suite.PlayerDropAndTrade_AreDisabled),
        };

        int passed = 0, failed = 0;
        var sb = new StringBuilder();
        foreach (var t in tests)
        {
            try
            {
                t.fn();
                passed++;
                sb.AppendLine($"  [PASS] {t.name}");
            }
            catch (Exception ex)
            {
                failed++;
                sb.AppendLine($"  [FAIL] {t.name}: {ex.Message}");
            }
        }
        sb.Insert(0, $"=== CORE UNIT TESTS: {passed}/{tests.Length} PASSED (failed={failed}) ===\n");
        Debug.Log(sb.ToString());
        return sb.ToString();
    }
}
