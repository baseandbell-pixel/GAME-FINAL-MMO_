using System;
using System.Collections.Generic;
using Fusion;
using UnityEngine;

/// <summary>
/// Partial class of InventoryManager: NPC shop buy/sell, buyback, alchemy/forge crafting, shared potions, EXP and gold. Pure cut-and-move preserving GUID 100%.
/// </summary>
public partial class InventoryManager
{
    // ------------------------------------------------------------------ NPC Shop Buy / Sell Transactions

    /// <summary>
    /// ซื้อไอเทมจากร้านค้า NPC Merchant พร้อมตรวจเงื่อนไขเลเวล, ทอง และช่องกระเป๋าว่างก่อนหักเงิน (ป้องกันเงินหายหรือของล้น)
    /// </summary>
    public ShopTransactionResult TryBuyFromShop(string itemId, int quantity = 1)
    {
        if (PlayerTradeUI.IsTradeOpen)
            return new ShopTransactionResult { succeeded = false, message = GameLocalization.T("Finish or cancel trading first.", "กรุณาปิดหน้าต่างแลกเปลี่ยนก่อน") };
        if (quantity <= 0)
            return new ShopTransactionResult { succeeded = false, message = "Invalid purchase quantity." };
        if (_combat == null || !_combat.IsSpawned)
            return new ShopTransactionResult { succeeded = false, message = "Player is not ready." };
        if (!ShopCatalog.TryGetEntry(itemId, out ShopEntry entry))
            return new ShopTransactionResult { succeeded = false, message = "This item is not sold at the Merchant." };

        ItemData item = entry.ResolveItem();
        if (item == null)
            return new ShopTransactionResult { succeeded = false, message = "Item definition not found." };

        if (!entry.allowBulkBuy && quantity > 1)
            quantity = 1;

        int playerLvl = Level;
        if (playerLvl < entry.requiredLevel)
        {
            return new ShopTransactionResult
            {
                succeeded = false,
                message = $"Requires Level {entry.requiredLevel} to buy {item.displayName} (You are Lv.{playerLvl})."
            };
        }

        long totalCostLong = (long)entry.buyPrice * quantity;
        if (totalCostLong <= 0L || totalCostLong > PlayerCombat.MaxSafeGold)
            return new ShopTransactionResult { succeeded = false, message = "Invalid total cost." };

        int totalCost = (int)totalCostLong;
        if (_combat.NetworkGold < totalCost)
        {
            return new ShopTransactionResult
            {
                succeeded = false,
                message = $"Need {totalCost:N0} Gold (have {_combat.NetworkGold:N0} G)."
            };
        }

        if (!CanAdd(item, quantity))
        {
            return new ShopTransactionResult
            {
                succeeded = false,
                message = "Inventory bag is full! Sell or use items before buying."
            };
        }

        if (!_combat.TrySpendGold(totalCost))
        {
            return new ShopTransactionResult { succeeded = false, message = "Failed to spend Gold." };
        }

        int leftover = AddItem(item, quantity, 0);
        int actuallyAdded = quantity - leftover;
        if (leftover > 0)
        {
            // คืนเงินส่วนที่เพิ่มลงกระเป๋าไม่ได้ทันทีเพื่อความปลอดภัย 100%
            int refund = leftover * entry.buyPrice;
            if (refund > 0) _combat.AddGold(refund, "ShopRefund");
            totalCost -= refund;
        }

        if (actuallyAdded <= 0)
        {
            return new ShopTransactionResult { succeeded = false, message = "Inventory full — purchase refunded." };
        }

        Changed?.Invoke();
        PlayerSaveManager.RequestAutoSave("ShopBuy");
        string msg = $"Bought {actuallyAdded}x {item.displayName} for {totalCost:N0} G.";
        Debug.Log($"[Shop] {msg}");
        return new ShopTransactionResult
        {
            succeeded = true,
            goldDelta = -totalCost,
            quantityMoved = actuallyAdded,
            message = msg
        };
    }

    /// <summary>
    /// ขายไอเทมจากช่องกระเป๋าที่ระบุให้ NPC Merchant (ห้ามขายอุปกรณ์ที่กำลังสวมใส่อยู่เด็ดขาด)
    /// </summary>
    public ShopTransactionResult TrySellSlotToShop(int slotIndex, int quantity = 1)
    {
        if (PlayerTradeUI.IsTradeOpen)
            return new ShopTransactionResult { succeeded = false, message = GameLocalization.T("Finish or cancel trading first.", "กรุณาปิดหน้าต่างแลกเปลี่ยนก่อน") };
        if (quantity <= 0)
            return new ShopTransactionResult { succeeded = false, message = "Invalid sell quantity." };
        if (_combat == null || !_combat.IsSpawned)
            return new ShopTransactionResult { succeeded = false, message = "Player is not ready." };

        var slot = GetSlot(slotIndex);
        if (slot == null || slot.IsEmpty || slot.item == null)
            return new ShopTransactionResult { succeeded = false, message = "Select an item to sell." };
        if (IsSlotEquipped(slotIndex))
            return new ShopTransactionResult { succeeded = false, message = "Unequip this item before selling it." };
        if (slot.isLocked)
            return new ShopTransactionResult { succeeded = false, message = "This item is LOCKED! Unlock it in your bag before selling." };

        ItemData item = slot.item;
        int enhLvl = slot.enhancementLevel;
        int failStacks = slot.enhanceFailStacks;
        int unitPrice = ShopCatalog.GetUnitSellPrice(item, enhLvl);
        if (unitPrice <= 0)
            return new ShopTransactionResult { succeeded = false, message = "Merchant cannot buy this item." };

        int sellQty = Mathf.Min(slot.quantity, quantity);
        int taken = ConsumeSlotAtExactIndex(slotIndex, sellQty);
        if (taken <= 0)
            return new ShopTransactionResult { succeeded = false, message = "Failed to remove item from bag." };

        long totalEarnedLong = (long)unitPrice * taken;
        int totalEarned = (int)Math.Min(PlayerCombat.MaxSafeGold, Math.Max(0L, totalEarnedLong));
        RecordBuyback(item, taken, enhLvl, failStacks, totalEarned);
        _combat.AddGold(totalEarned, "MerchantSell");
        Changed?.Invoke();
        PlayerSaveManager.RequestAutoSave("ShopSell");

        string enhTag = enhLvl > 0 ? $" +{enhLvl}" : "";
        string msg = $"Sold {taken}x {item.displayName}{enhTag} for +{totalEarned:N0} G.";
        Debug.Log($"[Shop] {msg}");
        return new ShopTransactionResult
        {
            succeeded = true,
            goldDelta = totalEarned,
            quantityMoved = taken,
            message = msg
        };
    }

    /// <summary>
    /// คำนวณสรุปจำนวนและยอด Gold ล่วงหน้าสำหรับปุ่ม "Sell All Normal (+0)" โดยไม่รวมของที่สวมใส่อยู่
    /// </summary>
    public void GetBulkNormalSellPreview(out int itemCount, out int totalGold)
    {
        itemCount = 0;
        long totalGoldLong = 0L;
        for (int i = 0; i < _slots.Count; i++)
        {
            if (IsSlotEquipped(i)) continue;
            var s = _slots[i];
            if (s.isLocked || !ShopCatalog.IsBulkSellableNormalGear(s)) continue;
            itemCount += s.quantity;
            totalGoldLong += (long)ShopCatalog.GetUnitSellPrice(s.item, 0) * s.quantity;
        }
        totalGold = (int)Math.Min(PlayerCombat.MaxSafeGold, Math.Max(0L, totalGoldLong));
    }

    /// <summary>
    /// ขายอุปกรณ์ระดับ Normal (+0) ที่ไม่ได้สวมใส่อยู่และไม่ได้ล็อกไว้ทั้งหมดในครั้งเดียว พร้อมเซฟลง Firestore ทันที
    /// </summary>
    public ShopTransactionResult SellAllUnenhancedNormalItems()
    {
        if (PlayerTradeUI.IsTradeOpen)
            return new ShopTransactionResult { succeeded = false, message = GameLocalization.T("Finish or cancel trading first.", "กรุณาปิดหน้าต่างแลกเปลี่ยนก่อน") };
        if (_combat == null || !_combat.IsSpawned)
            return new ShopTransactionResult { succeeded = false, message = "Player is not ready." };

        int soldCount = 0;
        long totalGoldLong = 0L;
        for (int i = 0; i < _slots.Count; i++)
        {
            if (IsSlotEquipped(i)) continue;
            var s = _slots[i];
            if (s.isLocked || !ShopCatalog.IsBulkSellableNormalGear(s)) continue;
            int qty = s.quantity;
            int earned = (int)Math.Min(PlayerCombat.MaxSafeGold, Math.Max(0L, (long)ShopCatalog.GetUnitSellPrice(s.item, 0) * qty));
            RecordBuyback(s.item, qty, 0, s.enhanceFailStacks, earned);
            s.Clear();
            soldCount += qty;
            totalGoldLong += earned;
        }
        int totalGold = (int)Math.Min(PlayerCombat.MaxSafeGold, Math.Max(0L, totalGoldLong));

        if (soldCount <= 0)
            return new ShopTransactionResult { succeeded = false, message = "No un-enhanced Normal gear in bag to sell." };

        ValidateHotbarBindings();
        RecomputeBonus();
        _combat.AddGold(totalGold, "MerchantBulkSell");
        Changed?.Invoke();
        PlayerSaveManager.RequestAutoSave("ShopBulkSell");

        string msg = $"Sold {soldCount} Normal gear item(s) for +{totalGold:N0} G!";
        Debug.Log($"[Shop] {msg}");
        return new ShopTransactionResult
        {
            succeeded = true,
            goldDelta = totalGold,
            quantityMoved = soldCount,
            message = msg
        };
    }

    // ------------------------------------------------------------------ Alchemy & Forge Crafting (10 Monster/Boss Materials)

    /// <summary>นับจำนวนไอเทมที่ไม่ได้ล็อกและไม่ได้สวมใส่ตาม itemId</summary>
    public int CountAvailableItemById(string itemId)
    {
        if (string.IsNullOrEmpty(itemId)) return 0;
        int total = 0;
        for (int i = 0; i < _slots.Count; i++)
        {
            if (IsSlotEquipped(i)) continue;
            var s = _slots[i];
            if (s != null && !s.IsEmpty && !s.isLocked && s.item != null
                && string.Equals(s.item.itemId, itemId, StringComparison.OrdinalIgnoreCase))
            {
                total += s.quantity;
            }
        }
        return total;
    }

    /// <summary>หักไอเทมตาม itemId จำนวนที่ระบุ (ข้ามช่องที่ล็อกหรือสวมใส่อยู่)</summary>
    private bool ConsumeAvailableItemsById(string itemId, int neededQty)
    {
        if (neededQty <= 0) return true;
        if (CountAvailableItemById(itemId) < neededQty) return false;

        int remaining = neededQty;
        for (int i = 0; i < _slots.Count && remaining > 0; i++)
        {
            if (IsSlotEquipped(i)) continue;
            var s = _slots[i];
            if (s == null || s.IsEmpty || s.isLocked || s.item == null) continue;
            if (!string.Equals(s.item.itemId, itemId, StringComparison.OrdinalIgnoreCase)) continue;

            int take = Mathf.Min(remaining, s.quantity);
            s.quantity -= take;
            remaining -= take;
            if (s.quantity <= 0) s.Clear();
        }
        return remaining == 0;
    }

    public const float PendingPotionRefundWindowSeconds = 8f;
    private readonly List<(int targetRawEncoded, float expiresAt)> _pendingSharedPotions = new List<(int, float)>();

    /// <summary>บันทึกตั๋วการแบ่งยาที่กำลังส่งไปหาเพื่อน เพื่อกันคนยิง RPC_RefundSharedPotion ปลอมเพื่อปั๊มยา</summary>
    public void RecordPendingSharedPotion(int targetRawEncoded, float nowSeconds = -1f)
    {
        if (targetRawEncoded == 0) return;
        float now = nowSeconds >= 0f ? nowSeconds : Time.realtimeSinceStartup;
        PruneExpiredPendingSharedPotions(now);
        _pendingSharedPotions.Add((targetRawEncoded, now + PendingPotionRefundWindowSeconds));
    }

    /// <summary>ตัดตั๋วแบ่งยาที่ยังไม่หมดอายุสำหรับเพื่อนที่ส่ง Refund กลับมา (ใช้ได้ครั้งเดียวต่อขวด)</summary>
    public bool TryConsumePendingSharedPotion(int fromTargetRawEncoded, float nowSeconds = -1f)
    {
        float now = nowSeconds >= 0f ? nowSeconds : Time.realtimeSinceStartup;
        PruneExpiredPendingSharedPotions(now);
        for (int i = 0; i < _pendingSharedPotions.Count; i++)
        {
            if (_pendingSharedPotions[i].targetRawEncoded == fromTargetRawEncoded)
            {
                _pendingSharedPotions.RemoveAt(i);
                return true;
            }
        }
        return false;
    }

    /// <summary>คืน Healing Potion 1 ขวดเข้ากระเป๋าเมื่อเพื่อนรับยาไม่สำเร็จ (เลือดเต็ม / ล้ม / เกินระยะ 20m)</summary>
    public bool TryRefundSharedPotionFromAlly(int fromTargetRawEncoded, string itemId = "health_potion", float nowSeconds = -1f, bool triggerAutoSave = true)
    {
        if (!TryConsumePendingSharedPotion(fromTargetRawEncoded, nowSeconds))
            return false;

        EnsureSlotsInitialized();
        ItemData pot = ItemRegistry.Get(string.IsNullOrEmpty(itemId) ? "health_potion" : itemId);
        if (pot == null) return false;

        int leftover = AddItem(pot, 1);
        if (leftover > 0 && _combat != null && _combat.IsSpawned)
            LocalPersonalLoot.SpawnLocalById(_combat.transform.position, pot.itemId, leftover, 0, LocalPersonalLoot.DefaultLifetimeSeconds, "PotionRefund");

        ValidateHotbarBindings();
        AutoMergeStackablesInBag(silent: true);
        Changed?.Invoke();
        if (triggerAutoSave)
            PlayerSaveManager.RequestAutoSave("SharePotionRefund");
        return true;
    }

    private void PruneExpiredPendingSharedPotions(float now)
    {
        for (int i = _pendingSharedPotions.Count - 1; i >= 0; i--)
        {
            if (_pendingSharedPotions[i].expiresAt < now)
                _pendingSharedPotions.RemoveAt(i);
        }
    }

    /// <summary>
    /// แบ่งปัน Healing Potion จากกระเป๋าตัวเอง 1 ขวดเพื่อรักษาเพื่อนร่วมปาร์ตี้ที่อยู่ในระยะ 18m
    /// </summary>
    public bool TryShareHealthPotionWithAlly(PlayerCombat targetAlly, out string feedback)
    {
        feedback = string.Empty;
        if (_combat == null || !_combat.IsSpawned || _combat.IsDead)
        {
            feedback = GameLocalization.T("You cannot share potions right now.", "ไม่สามารถแบ่งยาได้ในขณะนี้");
            return false;
        }
        if (targetAlly == null || !targetAlly.IsSpawned || targetAlly.IsDead)
        {
            feedback = GameLocalization.T("Target ally is downed or unavailable.", "เพื่อนล้มอยู่หรือไม่พร้อมรับยา");
            return false;
        }
        if (targetAlly.NetworkHealth >= targetAlly.MaxHealth)
        {
            feedback = GameLocalization.T("Ally's health is already full.", "เลือดของเพื่อนเต็มอยู่แล้ว");
            return false;
        }
        Vector3 delta = targetAlly.transform.position - _combat.transform.position;
        delta.y = 0f;
        if (delta.magnitude > 18f)
        {
            feedback = GameLocalization.T("Move within 18m of your ally to share a potion.", "เข้าใกล้เพื่อนภายใน 18 ม. เพื่อแบ่งยา");
            return false;
        }
        if (CountAvailableItemById("health_potion") < 1)
        {
            feedback = GameLocalization.T("No Healing Potion in your bag!", "ไม่มียาฟื้นพลังในกระเป๋า!");
            return false;
        }
        if (!ConsumeAvailableItemsById("health_potion", 1))
            return false;

        ItemData pot = ItemRegistry.Get("health_potion");
        int healAmt = pot != null ? Mathf.Max(pot.healAmount, Mathf.RoundToInt(targetAlly.MaxHealth * 0.28f)) : 60;
        if (targetAlly.Object != null && targetAlly.Object.StateAuthority != PlayerRef.None)
            RecordPendingSharedPotion(targetAlly.Object.StateAuthority.RawEncoded);
        _combat.RecordLocalSupportAction(1);
        targetAlly.RPC_ReceiveSharedPotion(PartyManager.GetDisplayName(_combat), healAmt);
        ValidateHotbarBindings();
        Changed?.Invoke();
        PlayerSaveManager.RequestAutoSave("SharePotion");
        feedback = GameLocalization.Tf("Shared Healing Potion with {0}!", "แบ่งยาฟื้นพลังให้ {0} แล้ว!", PartyManager.GetDisplayName(targetAlly));
        return true;
    }

    /// <summary>
    /// ย่อยอุปกรณ์ที่ไม่ได้สวมใส่และไม่ได้ล็อก เพื่อเปลี่ยนเป็น Gold + หิน Forge Catalyst
    /// </summary>
    public ShopTransactionResult TrySalvageSlot(int slotIndex)
    {
        if (PlayerTradeUI.IsTradeOpen)
            return new ShopTransactionResult { succeeded = false, message = GameLocalization.T("Finish or cancel trading first.", "กรุณาปิดหน้าต่างแลกเปลี่ยนก่อน") };
        var s = GetSlot(slotIndex);
        if (s == null || s.IsEmpty || s.item == null || !s.item.IsEquippable)
            return new ShopTransactionResult { succeeded = false, message = GameLocalization.T("Select a spare equipment piece to salvage.", "เลือกอุปกรณ์สำรองที่ต้องการย่อย") };
        if (IsSlotEquipped(slotIndex))
            return new ShopTransactionResult { succeeded = false, message = GameLocalization.T("Unequip the item before salvaging.", "ถอดอุปกรณ์ออกก่อนย่อย") };
        if (s.item.tier >= ItemTier.Mythic)
            return new ShopTransactionResult { succeeded = false, message = GameLocalization.T("Mythic & Mystic gear cannot be salvaged.", "อุปกรณ์ระดับ Mythic / ลึกลับ ไม่สามารถย่อยได้") };
        if (s.isLocked)
            return new ShopTransactionResult { succeeded = false, message = GameLocalization.T("Unlock the item before salvaging.", "ปลดล็อกไอเทมก่อนย่อย") };

        EnhancementSystem.ComputeSalvageYield(s.item, s.enhancementLevel, out int goldYield, out string catId, out int catQty);
        ItemData catItem = (!string.IsNullOrEmpty(catId) && catQty > 0) ? ItemRegistry.Get(catId) : null;
        string salvagedName = s.item.displayName;
        // s.Clear() frees 1 bag slot immediately, so a 48/48 full bag can still receive the returned Forge Catalyst!
        s.Clear();

        if (goldYield > 0) AddGold(goldYield);
        if (catItem != null) AddItem(catItem, catQty);

        ValidateHotbarBindings();
        Changed?.Invoke();
        PlayerSaveManager.RequestAutoSave("SalvageGear");

        string msg = catItem != null
            ? GameLocalization.Tf("Salvaged {0} -> +{1:N0} G & {2} x{3}!", "ย่อย {0} -> ได้ +{1:N0} G และ {2} x{3}!", salvagedName, goldYield, catItem.displayName, catQty)
            : GameLocalization.Tf("Salvaged {0} -> +{1:N0} G!", "ย่อย {0} -> ได้ +{1:N0} G!", salvagedName, goldYield);
        return new ShopTransactionResult { succeeded = true, goldDelta = goldYield, quantityMoved = 1, message = msg };
    }

    /// <summary>ปรุงยา / หลอมหินตีบวกจากวัตถุดิบมอนสเตอร์และบอสทั้ง 10 ชิ้น พร้อมเซฟทันที</summary>
    public ShopTransactionResult TryCraftRecipe(string recipeId)
    {
        if (PlayerTradeUI.IsTradeOpen)
            return new ShopTransactionResult { succeeded = false, message = GameLocalization.T("Finish or cancel trading first.", "กรุณาปิดหน้าต่างแลกเปลี่ยนก่อน") };
        if (_combat == null || !_combat.IsSpawned)
            return new ShopTransactionResult { succeeded = false, message = GameLocalization.T("Player is not ready.", "ตัวละครยังไม่พร้อม") };

        if (!CraftingCatalog.TryGetRecipe(recipeId, out CraftingRecipe recipe) || recipe == null)
            return new ShopTransactionResult { succeeded = false, message = GameLocalization.T("Recipe not found.", "ไม่พบสูตรคราฟต์นี้") };

        if (Level < recipe.requiredLevel)
            return new ShopTransactionResult { succeeded = false, message = GameLocalization.Tf("Requires Lv.{0}.", "ต้องมีเลเวล {0} ขึ้นไป", recipe.requiredLevel) };

        ItemData resultItem = recipe.ResolveResultItem();
        if (resultItem == null)
            return new ShopTransactionResult { succeeded = false, message = GameLocalization.T("Craft output item missing.", "ไม่พบข้อมูลไอเทมผลลัพธ์") };

        if (_combat.NetworkGold < recipe.goldCost)
            return new ShopTransactionResult { succeeded = false, message = GameLocalization.Tf("Need {0:N0} G (have {1:N0} G).", "เงินไม่พอ ต้องใช้ {0:N0} G (มี {1:N0} G)", recipe.goldCost, _combat.NetworkGold) };

        if (recipe.ingredients != null)
        {
            for (int i = 0; i < recipe.ingredients.Length; i++)
            {
                var ing = recipe.ingredients[i];
                int have = CountAvailableItemById(ing.itemId);
                if (have < ing.quantity)
                {
                    ItemData mat = ItemRegistry.Get(ing.itemId);
                    string matName = mat != null ? mat.displayName : ing.itemId;
                    return new ShopTransactionResult
                    {
                        succeeded = false,
                        message = GameLocalization.Tf("Need {0} ({1}/{2}).", "วัตถุดิบไม่พอ: {0} ({1}/{2})", matName, have, ing.quantity)
                    };
                }
            }
        }

        bool mysticWillFreeSlot = recipe.isMysticForge && recipe.resultQuantity == 1 && recipe.ingredients != null && recipe.ingredients.Length > 0;
        if (!mysticWillFreeSlot && !CanAdd(resultItem, recipe.resultQuantity))
            return new ShopTransactionResult { succeeded = false, message = GameLocalization.T("Bag is full! Free a slot before crafting.", "กระเป๋าเต็ม! กรุณาเคลียร์ช่องว่างก่อนคราฟต์") };

        if (recipe.goldCost > 0 && !_combat.TrySpendGold(recipe.goldCost))
            return new ShopTransactionResult { succeeded = false, message = GameLocalization.T("Failed to spend Gold.", "ไม่สามารถหักเงินได้") };

        // สำหรับการหลอมระดับลึกลับ (Mystic Forge): เลือกช่องไอเทมต้นทางที่ไม่ได้ล็อกและไม่ได้สวมใส่ที่มีระดับตีบวกสูงสุด แล้วหักช่องนั้นโดยตรง (กันบัคดูด +N จากชิ้นที่ล็อกหรือชิ้นอื่น)
        int inheritedEnhance = 0;
        int mysticSourceSlotIndex = -1;
        if (recipe.isMysticForge && recipe.ingredients != null && recipe.ingredients.Length > 0 && recipe.ingredients[0].quantity == 1)
        {
            string srcId = recipe.ingredients[0].itemId;
            for (int s = 0; s < _slots.Count; s++)
            {
                var sl = _slots[s];
                if (sl != null && !sl.IsEmpty && !sl.isLocked && sl.item != null && !IsSlotEquipped(s) &&
                    string.Equals(sl.item.itemId, srcId, System.StringComparison.OrdinalIgnoreCase))
                {
                    if (mysticSourceSlotIndex < 0 || sl.enhancementLevel > inheritedEnhance)
                    {
                        mysticSourceSlotIndex = s;
                        inheritedEnhance = sl.enhancementLevel;
                    }
                }
            }
        }

        if (recipe.ingredients != null)
        {
            for (int i = 0; i < recipe.ingredients.Length; i++)
            {
                if (i == 0 && mysticSourceSlotIndex >= 0 && mysticSourceSlotIndex < _slots.Count)
                {
                    var srcSlot = _slots[mysticSourceSlotIndex];
                    if (srcSlot != null && !srcSlot.IsEmpty)
                    {
                        srcSlot.quantity -= 1;
                        if (srcSlot.quantity <= 0) srcSlot.Clear();
                        continue;
                    }
                }
                ConsumeAvailableItemsById(recipe.ingredients[i].itemId, recipe.ingredients[i].quantity);
            }
        }

        int leftover = AddItem(resultItem, recipe.resultQuantity, inheritedEnhance);
        int added = Mathf.Max(0, recipe.resultQuantity - leftover);
        ValidateHotbarBindings();
        AutoMergeStackablesInBag(silent: true);
        RecomputeBonus();
        Changed?.Invoke();
        PlayerSaveManager.RequestAutoSave($"Craft_{recipe.recipeId}");

        string msg = GameLocalization.Tf("Crafted {0}x {1}!", "ปรุง/หลอมสำเร็จ: {1} x{0}!", added, resultItem.displayName);
        GameDebug.Log($"[Craft] {msg} (-{recipe.goldCost}G)");
        return new ShopTransactionResult
        {
            succeeded = true,
            goldDelta = -recipe.goldCost,
            quantityMoved = added,
            message = msg
        };
    }

    // ------------------------------------------------------------------ Equipment Enhancement (+0 to +10, FC Online 5-Bar Boost)

    /// <summary>
    /// ตีบวกอุปกรณ์ (+0 -> +10) ผ่าน NPC Blacksmith ด้วยระบบหลอด Boost 5 ขีด (1–5 วัตถุดิบ) + Pity กันเกลือ:
    ///   - ตีพลาดไม่ลดขั้น (Option A) เสียเฉพาะ Gold + วัตถุดิบ และสะสม Pity ตามสัดส่วนหลอด Boost ที่เติม
    /// </summary>
    public EnhanceResult TryEnhanceItem(int targetInventorySlotIndex, List<int> fodderSlotIndices, float? forcedRoll01 = null)
    {
        var targetSlot = GetSlot(targetInventorySlotIndex);
        if (targetSlot == null || targetSlot.IsEmpty || targetSlot.item == null || !targetSlot.item.IsEquippable)
        {
            return new EnhanceResult { attempted = false, message = "Select valid equipment to enhance." };
        }
        if (fodderSlotIndices != null)
        {
            for (int f = 0; f < fodderSlotIndices.Count; f++)
            {
                var fs = GetSlot(fodderSlotIndices[f]);
                if (fs != null && !fs.IsEmpty && fs.item != null && fs.item.tier >= ItemTier.Mythic)
                    return new EnhanceResult { attempted = false, message = GameLocalization.T("Mythic & Mystic gear cannot be used as enhancement fodder.", "อุปกรณ์ระดับ Mythic / ลึกลับ ห้ามใช้เป็นวัตถุดิบตีบวก") };
            }
        }
        if (targetSlot.enhancementLevel >= EnhancementSystem.MaxEnhancementLevel)
        {
            return new EnhanceResult { attempted = false, message = $"Already at maximum +{EnhancementSystem.MaxEnhancementLevel}." };
        }
        if (_combat == null || !_combat.IsSpawned)
        {
            return new EnhanceResult { attempted = false, message = "Player not ready." };
        }

        targetSlot.EnsureInstanceId();
        var spec = EnhancementSystem.GetNextSpec(targetSlot.item, targetSlot.enhancementLevel);

        if (_combat.NetworkGold < spec.goldCost)
        {
            return new EnhanceResult { attempted = false, message = $"Need {spec.goldCost:N0} Gold (have {_combat.NetworkGold:N0} G)." };
        }

        // คัดกรองช่องวัตถุดิบ 1–5 ชิ้น (อนุญาตให้ใช้หินตีบวกแบบ Stackable ซ้ำจากกองเดียวกันได้ตามจำนวนที่มีอยู่จริง)
        var uniqueFodder = new List<int>(EnhancementSystem.MaxFodderSlots);
        var fodderSlots = new List<InventorySlot>(EnhancementSystem.MaxFodderSlots);
        var usedPerSlot = new Dictionary<int, int>();
        if (fodderSlotIndices != null)
        {
            for (int i = 0; i < fodderSlotIndices.Count && uniqueFodder.Count < EnhancementSystem.MaxFodderSlots; i++)
            {
                int idx = fodderSlotIndices[i];
                if (idx == targetInventorySlotIndex || IsSlotEquipped(idx)) continue;
                var fs = GetSlot(idx);
                if (!EnhancementSystem.IsEligibleFodder(targetSlot.item, targetSlot.instanceId, fs, spec.minFodderTier)) continue;
                usedPerSlot.TryGetValue(idx, out int usedCount);
                int maxAllowed = CraftingCatalog.IsForgeCatalyst(fs.item) ? Mathf.Max(1, fs.quantity) : 1;
                if (usedCount >= maxAllowed) continue;

                usedPerSlot[idx] = usedCount + 1;
                uniqueFodder.Add(idx);
                fodderSlots.Add(fs);
            }
        }

        if (uniqueFodder.Count < EnhancementSystem.MinFodderSlots)
        {
            return new EnhanceResult
            {
                attempted = false,
                message = "Add 1 to 5 spare equipment items to fill the 5-Bar Boost Gauge."
            };
        }

        float finalRate = EnhancementSystem.CalculateFiveBarSuccessRate(
            targetSlot.item,
            targetSlot.enhancementLevel,
            fodderSlots,
            targetSlot.enhanceFailStacks,
            out float boostBars,
            out _,
            out _);

        // หัก Gold และลบวัตถุดิบที่เลือกทั้งหมด (1–5 ชิ้น)
        if (!_combat.TrySpendGold(spec.goldCost))
        {
            return new EnhanceResult { attempted = false, message = "Failed to spend Gold." };
        }

        for (int i = 0; i < uniqueFodder.Count; i++)
        {
            ConsumeSlotAtExactIndex(uniqueFodder[i], 1);
        }

        int prevLvl = targetSlot.enhancementLevel;
        float roll = forcedRoll01.HasValue ? Mathf.Clamp01(forcedRoll01.Value) : UnityEngine.Random.value;
        bool success = roll <= finalRate;
        int pityGain = 0;

        if (success)
        {
            targetSlot.enhancementLevel++;
            targetSlot.enhanceFailStacks = 0; // รีเซ็ตแต้ม Pity เมื่อตีบวกสำเร็จ
            EquipmentSlotType slotType = targetSlot.item.GetEquipmentSlot();
            if (_equipped.TryGetValue(slotType, out var eq) && eq.instanceId == targetSlot.instanceId)
            {
                eq.enhancementLevel = targetSlot.enhancementLevel;
            }
            RecomputeBonus();
        }
        else
        {
            // กติกา Option A (MMO Friendly): ไม่ลดขั้น + สะสม Pity แปรผันตามสัดส่วนหลอด Boost 5 ขีด (+1%..+6%)
            if (EnhancementSystem.EnableHighLevelDowngrade && targetSlot.enhancementLevel >= 6)
            {
                targetSlot.enhancementLevel = Mathf.Max(5, targetSlot.enhancementLevel - 1);
                EquipmentSlotType slotType = targetSlot.item.GetEquipmentSlot();
                if (_equipped.TryGetValue(slotType, out var eq) && eq.instanceId == targetSlot.instanceId)
                {
                    eq.enhancementLevel = targetSlot.enhancementLevel;
                }
                RecomputeBonus();
            }

            pityGain = EnhancementSystem.CalculatePityPointsGainOnFail(boostBars);
            targetSlot.enhanceFailStacks = Mathf.Min(
                EnhancementSystem.MaxFailstackPercentPoints,
                targetSlot.enhanceFailStacks + pityGain);
        }

        Changed?.Invoke();
        PlayerSaveManager.RequestAutoSave(success ? "EnhanceSuccess" : "EnhanceFail");

        int totalPityPct = Mathf.RoundToInt(EnhancementSystem.GetFailstackBonus(targetSlot.enhanceFailStacks) * 100f);
        string msg = success
            ? $"SUCCESS! {targetSlot.item.displayName} enhanced +{prevLvl} -> +{targetSlot.enhancementLevel}! ({boostBars:0.00}/5 Bars)"
            : $"FAILED! Lost {spec.goldCost:N0} G & {uniqueFodder.Count} fodder ({targetSlot.item.displayName} stays +{targetSlot.enhancementLevel}, Pity +{pityGain}% -> +{totalPityPct}%!).";
        Debug.Log($"[Enhancement] {msg} (bars={boostBars:0.00}/5, rate={finalRate * 100f:0.0}%, roll={roll:0.00}, pityPct={totalPityPct}%)");

        return new EnhanceResult
        {
            attempted = true,
            succeeded = success,
            previousLevel = prevLvl,
            newLevel = targetSlot.enhancementLevel,
            goldSpent = spec.goldCost,
            fodderConsumed = uniqueFodder.Count,
            boostBars = boostBars,
            finalSuccessRate = finalRate,
            pityGainPercent = pityGain,
            totalPityPercentAfter = totalPityPct,
            message = msg
        };
    }

    public int FindSlotIndexByInstanceId(string instanceId)
    {
        if (string.IsNullOrEmpty(instanceId)) return -1;
        for (int i = 0; i < _slots.Count; i++)
        {
            if (!_slots[i].IsEmpty && _slots[i].instanceId == instanceId) return i;
        }
        return -1;
    }

    // ------------------------------------------------------------------ EXP & Gold

    public void AddExperience(int amount)
    {
        if (amount <= 0) return;
        _localExpFallback += amount;
        if (_combat != null && _combat.IsSpawned)
            _combat.AddExperience(amount);
        Changed?.Invoke();
    }

    public void AddGold(int amount, string source = "Reward")
    {
        if (_combat != null && _combat.IsSpawned)
            _combat.AddGold(amount, source);
    }
}
