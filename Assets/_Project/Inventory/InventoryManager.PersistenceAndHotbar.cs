using System;
using System.Collections.Generic;
using Fusion;
using UnityEngine;

/// <summary>
/// Partial class of InventoryManager: save data export/restore, hotbar 1-6 and equipment stat totals. Pure cut-and-move preserving GUID 100%.
/// </summary>
public partial class InventoryManager
{
    // ------------------------------------------------------------------ Persistence Export / Restore

    public void ExportSaveData(PlayerSaveData data)
    {
        if (data == null) return;
        data.inventorySlots.Clear();
        for (int i = 0; i < _slots.Count; i++)
        {
            var s = _slots[i];
            if (s.IsEmpty || s.item == null) continue;
            s.EnsureInstanceId();
            data.inventorySlots.Add(new SavedInventorySlotData
            {
                slotIndex = i,
                instanceId = s.instanceId,
                itemId = s.item.itemId,
                quantity = s.quantity,
                enhancementLevel = s.enhancementLevel,
                enhanceFailStacks = s.enhanceFailStacks,
                isLocked = s.isLocked
            });
        }

        data.equippedSlots.Clear();
        foreach (var kv in _equipped)
        {
            if (kv.Value.IsEmpty) continue;
            data.equippedSlots.Add(new SavedEquippedSlotData
            {
                slotType = (int)kv.Key,
                instanceId = kv.Value.instanceId,
                itemId = kv.Value.itemId,
                enhancementLevel = kv.Value.enhancementLevel
            });
        }

        // บันทึกการผูกปุ่มลัด Hotbar 1-6 ลงไฟล์เซฟ JSON
        ValidateHotbarBindings();
        data.hotbarBindings.Clear();
        for (int h = 0; h < HotbarCapacity; h++)
        {
            int invIdx = _hotbarSlotIndices[h];
            var bound = GetSlot(invIdx);
            if (bound == null || bound.IsEmpty || bound.item == null) continue;
            bound.EnsureInstanceId();
            data.hotbarBindings.Add(new SavedHotbarBindingData
            {
                hotbarIndex = h,
                inventorySlotIndex = invIdx,
                instanceId = bound.instanceId,
                itemId = bound.item.itemId
            });
        }
    }

    public void RestoreSaveData(PlayerSaveData data)
    {
        if (data == null) return;

        for (int i = 0; i < _slots.Count; i++) _slots[i].Clear();
        foreach (var kv in _equipped) kv.Value.Clear();
        for (int h = 0; h < HotbarCapacity; h++)
        {
            _hotbarSlotIndices[h] = -1;
            _hotbarInstanceIds[h] = null;
        }

        if (data.inventorySlots != null)
        {
            foreach (var saved in data.inventorySlots)
            {
                if (saved == null || saved.slotIndex < 0 || saved.slotIndex >= _slots.Count) continue;
                var item = ItemRegistry.Get(saved.itemId);
                if (item == null || saved.quantity <= 0) continue;
                // บีบจำนวนไอเทมและระดับตีบวก (+0..+10) ให้อยู่ในขอบเขตที่ถูกต้องเสมอ
                int clampedQty = Mathf.Clamp(saved.quantity, 1, item.MaxStackSize);
                int clampedEnh = item.IsEquippable
                    ? Mathf.Clamp(saved.enhancementLevel, 0, EnhancementSystem.MaxEnhancementLevel)
                    : 0;
                int clampedFailStacks = item.IsEquippable
                    ? Mathf.Clamp(saved.enhanceFailStacks, 0, EnhancementSystem.MaxFailstackPercentPoints)
                    : 0;
                _slots[saved.slotIndex].Set(item, clampedQty, clampedEnh, saved.instanceId, clampedFailStacks, saved.isLocked);
            }
        }

        if (data.equippedSlots != null)
        {
            foreach (var savedEq in data.equippedSlots)
            {
                if (savedEq == null) continue;
                var slotType = (EquipmentSlotType)savedEq.slotType;
                if (!_equipped.TryGetValue(slotType, out var eqRef)) continue;
                var item = ItemRegistry.Get(savedEq.itemId);
                if (item == null || !item.IsEquippable || item.GetEquipmentSlot() != slotType) continue;
                // ป้องกันการสวมใส่อาวุธผิดคลาสที่ค้างมาจากเซฟเก่า (#5/#6)
                if (!CanLocalPlayerEquip(item, out _)) continue;

                int clampedEnh = Mathf.Clamp(savedEq.enhancementLevel, 0, EnhancementSystem.MaxEnhancementLevel);
                int matchingIdx = !string.IsNullOrEmpty(savedEq.instanceId) ? FindSlotIndexByInstanceId(savedEq.instanceId) : -1;
                if (matchingIdx >= 0 && !_slots[matchingIdx].IsEmpty && _slots[matchingIdx].item == item)
                {
                    clampedEnh = _slots[matchingIdx].enhancementLevel;
                }

                eqRef.slotType = slotType;
                eqRef.instanceId = savedEq.instanceId;
                eqRef.itemId = savedEq.itemId;
                eqRef.enhancementLevel = clampedEnh;
            }
        }

        // กู้คืนปุ่มลัด Hotbar 1-6 จากไฟล์เซฟ
        if (data.hotbarBindings != null)
        {
            foreach (var hb in data.hotbarBindings)
            {
                if (hb == null || hb.hotbarIndex < 0 || hb.hotbarIndex >= HotbarCapacity) continue;
                int targetIdx = hb.inventorySlotIndex;
                if (!string.IsNullOrEmpty(hb.instanceId))
                {
                    int byId = FindSlotIndexByInstanceId(hb.instanceId);
                    if (byId >= 0) targetIdx = byId;
                }
                var slot = GetSlot(targetIdx);
                if (slot != null && !slot.IsEmpty && slot.item != null &&
                    (string.IsNullOrEmpty(hb.itemId) || slot.item.itemId == hb.itemId))
                {
                    slot.EnsureInstanceId();
                    _hotbarSlotIndices[hb.hotbarIndex] = targetIdx;
                    _hotbarInstanceIds[hb.hotbarIndex] = slot.instanceId;
                }
            }
        }

        ValidateHotbarBindings();
        AutoMergeStackablesInBag(silent: true);
        if (FishingInventoryState.HasRod)
            GrantFishingRodToBagAndHotbar(FishingCatalog.GetRod(FishingInventoryState.EquippedRodTier).rodId);
        RecomputeBonus();
        Changed?.Invoke();
    }

    // ------------------------------------------------------------------ ระบบปุ่มลัด Hotbar (1-6) เชื่อมตรงกับ slotIndex / instanceId

    /// <summary>
    /// ผูกช่อง Hotbar (0..5) เข้ากับช่องกระเป๋าจริง (slotIndex) อย่างแม่นยำ
    /// </summary>
    public bool AssignHotbarSlot(int hotbarIndex, int inventorySlotIndex)
    {
        if (hotbarIndex < 0 || hotbarIndex >= HotbarCapacity) return false;
        var slot = GetSlot(inventorySlotIndex);
        if (slot == null || slot.IsEmpty || slot.item == null) return false;

        slot.EnsureInstanceId();
        // ย้ายออกจากช่อง Hotbar เดิมหากไอเทมชิ้นนี้ถูกผูกไว้อยู่อีกช่อง เพื่อไม่ให้เกิดช่องลัดซ้ำซ้อน
        for (int other = 0; other < HotbarCapacity; other++)
        {
            if (other == hotbarIndex) continue;
            if (_hotbarSlotIndices[other] == inventorySlotIndex || _hotbarInstanceIds[other] == slot.instanceId)
            {
                _hotbarSlotIndices[other] = -1;
                _hotbarInstanceIds[other] = null;
            }
        }
        _hotbarSlotIndices[hotbarIndex] = inventorySlotIndex;
        _hotbarInstanceIds[hotbarIndex] = slot.instanceId;
        Changed?.Invoke();
        PlayerSaveManager.RequestAutoSave("AssignHotbar");
        return true;
    }

    /// <summary>
    /// ติดตั้งยา/ไอเทมกดใช้ลงช่องลัด Hotbar [2-7] อัตโนมัติ (โดยไม่ต้องลากเมาส์)
    /// คืนค่าดัชนี Hotbar (0..5) ที่ติดตั้งสำเร็จ
    /// </summary>
    public bool TryAutoAssignConsumableToHotbar(int inventorySlotIndex, out int assignedHotbarSlot)
    {
        assignedHotbarSlot = -1;
        var slot = GetSlot(inventorySlotIndex);
        if (slot == null || slot.IsEmpty || slot.item == null || !slot.item.IsUsable || IsSlotEquipped(inventorySlotIndex))
            return false;

        ValidateHotbarBindings();
        slot.EnsureInstanceId();

        // ถ้าช่องนี้ผูกอยู่แล้ว ให้ยึดช่องเดิม
        for (int h = 0; h < HotbarCapacity; h++)
        {
            if (_hotbarSlotIndices[h] == inventorySlotIndex || _hotbarInstanceIds[h] == slot.instanceId)
            {
                assignedHotbarSlot = h;
                return true;
            }
        }

        // หากมียา/ไอเทมชนิดเดียวกันผูกอยู่ในช่องอื่นแต่ยังมีช่องว่างหรือรวมกองได้ ก็อัปเดตหรือลงช่องว่างแรก
        int targetHotbar = -1;
        for (int h = 0; h < HotbarCapacity; h++)
        {
            var bound = GetHotbarBoundSlot(h);
            if (bound == null || bound.IsEmpty)
            {
                targetHotbar = h;
                break;
            }
        }

        // ถ้าเต็มทั้ง 6 ช่อง ให้แทนช่องที่ไม่ได้ผูกยาไว้ก่อน หรือช่องสุดท้าย
        if (targetHotbar < 0)
        {
            for (int h = 0; h < HotbarCapacity; h++)
            {
                var bound = GetHotbarBoundSlot(h);
                if (bound != null && bound.item != null && !bound.item.IsUsable)
                {
                    targetHotbar = h;
                    break;
                }
            }
            if (targetHotbar < 0) return false;
        }

        if (AssignHotbarSlot(targetHotbar, inventorySlotIndex))
        {
            assignedHotbarSlot = targetHotbar;
            return true;
        }
        return false;
    }

    /// <summary>
    /// เพิ่มคันเบ็ดเข้ากระเป๋าผู้เล่นและผูกเข้าแถบ Hotbar ด้านล่าง [2-7] อัตโนมัติ (หรือแทนที่ช่องเดิมเมื่ออัปเกรด/สลับ Tier)
    /// </summary>
    public bool GrantFishingRodToBagAndHotbar(string rodId, string previousRodId = null)
    {
        if (string.IsNullOrEmpty(rodId)) return false;
        ItemRegistry.EnsureFishingRodItemsRegistered();
        var item = ItemRegistry.Get(rodId);
        if (item == null) return false;

        int existingIdx = -1;
        int reusedHotbarSlot = -1;
        bool hasAnyOtherRod = false;
        for (int s = 0; s < _slots.Count; s++)
        {
            var sl = _slots[s];
            if (sl == null || sl.IsEmpty || sl.item == null) continue;
            if (sl.item == item)
            {
                if (existingIdx < 0) existingIdx = s;
                continue;
            }
            if (FishingCatalog.TryGetRodTierByItemId(sl.item.itemId, out _) ||
                (!string.IsNullOrEmpty(previousRodId) && string.Equals(sl.item.itemId, previousRodId, StringComparison.OrdinalIgnoreCase)))
            {
                hasAnyOtherRod = true;
            }
        }

        if (existingIdx < 0 && !hasAnyOtherRod && !CanAdd(item, 1))
            return false;

        for (int s = _slots.Count - 1; s >= 0; s--)
        {
            var sl = _slots[s];
            if (sl == null || sl.IsEmpty || sl.item == null || sl.item == item) continue;
            bool isOtherRod = FishingCatalog.TryGetRodTierByItemId(sl.item.itemId, out _) ||
                              (!string.IsNullOrEmpty(previousRodId) && string.Equals(sl.item.itemId, previousRodId, StringComparison.OrdinalIgnoreCase));
            if (!isOtherRod) continue;

            for (int h = 0; h < HotbarCapacity; h++)
            {
                if (_hotbarSlotIndices[h] == s || _hotbarInstanceIds[h] == sl.instanceId)
                {
                    reusedHotbarSlot = h;
                    break;
                }
            }
            ConsumeSlotAtExactIndex(s, sl.quantity);
        }

        if (existingIdx < 0)
        {
            if (AddItem(item, 1) > 0) return false;
            for (int s = 0; s < _slots.Count; s++)
            {
                if (_slots[s] != null && !_slots[s].IsEmpty && _slots[s].item == item)
                {
                    existingIdx = s;
                    break;
                }
            }
        }

        if (existingIdx >= 0)
        {
            bool alreadyOnHotbar = false;
            var curSlot = _slots[existingIdx];
            for (int h = 0; h < HotbarCapacity; h++)
            {
                if (_hotbarSlotIndices[h] == existingIdx || (curSlot != null && _hotbarInstanceIds[h] == curSlot.instanceId))
                {
                    alreadyOnHotbar = true;
                    break;
                }
            }

            if (reusedHotbarSlot >= 0)
                AssignHotbarSlot(reusedHotbarSlot, existingIdx);
            else if (!alreadyOnHotbar)
                TryAutoAssignConsumableToHotbar(existingIdx, out _);

            if (!alreadyOnHotbar || reusedHotbarSlot >= 0)
                Changed?.Invoke();
            return true;
        }
        return false;
    }

    /// <summary>
    /// สลับตำแหน่งไอเทมระหว่างช่อง Hotbar สองช่อง
    /// </summary>
    public bool SwapHotbarSlots(int hotbarA, int hotbarB)
    {
        if (hotbarA < 0 || hotbarA >= HotbarCapacity || hotbarB < 0 || hotbarB >= HotbarCapacity || hotbarA == hotbarB)
            return false;

        int tmpIdx = _hotbarSlotIndices[hotbarA];
        string tmpId = _hotbarInstanceIds[hotbarA];
        _hotbarSlotIndices[hotbarA] = _hotbarSlotIndices[hotbarB];
        _hotbarInstanceIds[hotbarA] = _hotbarInstanceIds[hotbarB];
        _hotbarSlotIndices[hotbarB] = tmpIdx;
        _hotbarInstanceIds[hotbarB] = tmpId;

        ValidateHotbarBindings();
        Changed?.Invoke();
        PlayerSaveManager.RequestAutoSave("SwapHotbar");
        return true;
    }

    /// <summary>
    /// ล้างการผูกปุ่มลัดออกจากช่อง Hotbar โดยไม่ลบไอเทมในกระเป๋า
    /// </summary>
    public void ClearHotbarSlot(int hotbarIndex)
    {
        if (hotbarIndex < 0 || hotbarIndex >= HotbarCapacity) return;
        if (_hotbarSlotIndices[hotbarIndex] < 0 && string.IsNullOrEmpty(_hotbarInstanceIds[hotbarIndex])) return;

        _hotbarSlotIndices[hotbarIndex] = -1;
        _hotbarInstanceIds[hotbarIndex] = null;
        Changed?.Invoke();
        PlayerSaveManager.RequestAutoSave("ClearHotbar");
    }

    /// <summary>
    /// คืนค่าตำแหน่งช่องกระเป๋าจริงที่ผูกกับปุ่มลัด Hotbar (หรือ -1 หากว่าง)
    /// </summary>
    public int GetHotbarBoundInventoryIndex(int hotbarIndex)
    {
        if (hotbarIndex < 0 || hotbarIndex >= HotbarCapacity) return -1;
        ValidateHotbarBindings();
        return _hotbarSlotIndices[hotbarIndex];
    }

    /// <summary>
    /// คืนค่าข้อมูลช่องกระเป๋าที่ผูกอยู่กับปุ่มลัด Hotbar
    /// </summary>
    public InventorySlot GetHotbarBoundSlot(int hotbarIndex)
    {
        int idx = GetHotbarBoundInventoryIndex(hotbarIndex);
        return idx >= 0 ? GetSlot(idx) : null;
    }

    /// <summary>
    /// กดใช้งานไอเทมจากช่อง Hotbar (1-6): ใช้ยา/บัฟ หรือสวมใส่อุปกรณ์จากช่องที่ผูกไว้ทันที
    /// </summary>
    public bool UseHotbarSlot(int hotbarIndex)
    {
        int idx = GetHotbarBoundInventoryIndex(hotbarIndex);
        var slot = GetSlot(idx);
        if (slot == null || slot.IsEmpty || slot.item == null)
        {
            ClearHotbarSlot(hotbarIndex);
            return false;
        }

        if (slot.item.IsUsable)
            return UseItem(idx);

        if (slot.item.IsEquippable)
            return EquipItem(idx);

        return false;
    }

    /// <summary>
    /// ตรวจสอบความถูกต้องของปุ่มลัดทั้ง 6 ช่อง หากไอเทมถูกใช้จนหมดหรือย้ายช่องจะอัปเดต/เคลียร์ให้อัตโนมัติ
    /// </summary>
    public void ValidateHotbarBindings()
    {
        for (int h = 0; h < HotbarCapacity; h++)
        {
            int idx = _hotbarSlotIndices[h];
            string instId = _hotbarInstanceIds[h];
            if (idx < 0 && string.IsNullOrEmpty(instId)) continue;

            var slot = GetSlot(idx);
            if (slot != null && !slot.IsEmpty && (string.IsNullOrEmpty(instId) || slot.instanceId == instId))
            {
                slot.EnsureInstanceId();
                _hotbarInstanceIds[h] = slot.instanceId;
                continue;
            }

            if (!string.IsNullOrEmpty(instId))
            {
                int found = FindSlotIndexByInstanceId(instId);
                if (found >= 0)
                {
                    _hotbarSlotIndices[h] = found;
                    continue;
                }
            }

            _hotbarSlotIndices[h] = -1;
            _hotbarInstanceIds[h] = null;
        }
    }

    // ------------------------------------------------------------------ helpers

    public InventorySlot GetSlot(int index)
    {
        EnsureSlotsInitialized();
        if (index < 0 || index >= _slots.Count) return null;
        return _slots[index];
    }

    public string ActiveSetBonusSummary { get; private set; } = string.Empty;

    public void RecomputeBonus()
    {
        int dmg = 0, hp = 0, sta = 0, def = 0;
        float spd = 0f, crit = 0f;
        var equippedList = new List<ItemData>(4);

        foreach (var kv in _equipped)
        {
            var eq = kv.Value;
            if (eq == null || eq.IsEmpty) continue;
            var item = eq.ResolveItem();
            if (item == null) continue;
            equippedList.Add(item);

            int enh = eq.enhancementLevel;
            dmg += item.GetEnhancedDamage(enh);
            hp += item.GetEnhancedMaxHealth(enh);
            sta += item.GetEnhancedMaxStamina(enh);
            def += item.GetEnhancedDefense(enh);
            spd += item.GetEnhancedMoveSpeed(enh);
            crit += item.GetEnhancedCritChance(enh);
        }

        // รวมโบนัสเซ็ตอุปกรณ์ 2 ชิ้น / 4 ชิ้น (Endgame Set Bonus)
        var setBonus = EquipmentSetBonusSystem.Compute(equippedList);
        dmg += setBonus.damageBonus;
        hp += setBonus.maxHealthBonus;
        sta += setBonus.maxStaminaBonus;
        def += setBonus.defenseBonus;
        spd += setBonus.moveSpeedBonus;
        ActiveSetBonusSummary = setBonus.summaryText;

        GearDamageBonus = dmg;
        GearMaxHealthBonus = hp;
        GearMaxStaminaBonus = sta;
        GearDefenseBonus = def;
        GearMoveSpeedBonus = spd;
        GearCritChanceBonus = crit;

        int shieldTier = -1;
        int shieldEnh = 0;
        string weaponId = string.Empty;
        int weaponEnh = 0;
        string shieldId = string.Empty;
        string armorId = string.Empty;
        string pantsId = string.Empty;

        if (_equipped.TryGetValue(EquipmentSlotType.Sword, out var weaponRef) && weaponRef != null && !weaponRef.IsEmpty)
        {
            var weaponItem = weaponRef.ResolveItem();
            if (weaponItem != null)
            {
                weaponId = weaponItem.itemId;
                weaponEnh = Mathf.Clamp(weaponRef.enhancementLevel, 0, EnhancementSystem.MaxEnhancementLevel);
            }
        }
        if (_equipped.TryGetValue(EquipmentSlotType.Shield, out var shieldRef) && shieldRef != null && !shieldRef.IsEmpty)
        {
            var shieldItem = shieldRef.ResolveItem();
            if (shieldItem != null)
            {
                shieldId = shieldItem.itemId;
                shieldTier = (int)shieldItem.tier;
                shieldEnh = Mathf.Clamp(shieldRef.enhancementLevel, 0, EnhancementSystem.MaxEnhancementLevel);
            }
        }
        if (_equipped.TryGetValue(EquipmentSlotType.Armor, out var armorRef) && armorRef != null && !armorRef.IsEmpty)
        {
            var armorItem = armorRef.ResolveItem();
            if (armorItem != null) armorId = armorItem.itemId;
        }
        if (_equipped.TryGetValue(EquipmentSlotType.Pants, out var pantsRef) && pantsRef != null && !pantsRef.IsEmpty)
        {
            var pantsItem = pantsRef.ResolveItem();
            if (pantsItem != null) pantsId = pantsItem.itemId;
        }

        if (_combat != null)
        {
            _combat.ApplyEquipmentBonuses(dmg, hp, sta, def, spd, crit, shieldTier, shieldEnh);
            _combat.ApplyEquippedVisuals(weaponId, shieldId, armorId, pantsId, weaponEnh);
        }

        Debug.Log($"[Inventory] Gear Totals -> ATK +{dmg}, HP +{hp}, STA +{sta}, DEF +{def}, SPD +{spd:0.00}, CRIT +{crit * 100f:0}%, ShieldTier={shieldTier} (+{shieldEnh}).");
    }
}
