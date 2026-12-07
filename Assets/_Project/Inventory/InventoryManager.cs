using System;
using System.Collections.Generic;
using Fusion;
using UnityEngine;

/// <summary>
/// Tracks an exact equipped item instance and its +Enhancement Level for each gear slot.
/// </summary>
[Serializable]
public class EquippedGearRef
{
    public EquipmentSlotType slotType;
    public string instanceId;
    public string itemId;
    public int enhancementLevel;

    public bool IsEmpty => string.IsNullOrEmpty(itemId);

    public ItemData ResolveItem() => string.IsNullOrEmpty(itemId) ? null : ItemRegistry.Get(itemId);

    public void Clear()
    {
        instanceId = null;
        itemId = null;
        enhancementLevel = 0;
    }
}

public struct EnhanceResult
{
    public bool attempted;
    public bool succeeded;
    public int previousLevel;
    public int newLevel;
    public int goldSpent;
    public int fodderConsumed;
    public float boostBars;
    public float finalSuccessRate;
    public int pityGainPercent;
    public int totalPityPercentAfter;
    public string message;
}

public struct ShopTransactionResult
{
    public bool succeeded;
    public int goldDelta;      // ติดลบเมื่อซื้อ, เป็นบวกเมื่อขาย
    public int quantityMoved;
    public string message;
}

/// <summary>
/// รายการสินค้าที่เพิ่งขายให้ NPC Merchant ในเซสชันปัจจุบัน (เก็บสูงสุด 5 รายการเพื่อให้ซื้อคืนในราคาเท่าทุนได้)
/// </summary>
public struct ShopBuybackEntry
{
    public string itemId;
    public int quantity;
    public int enhancementLevel;
    public int enhanceFailStacks;
    public int buybackPrice;

    public ItemData ResolveItem() => string.IsNullOrEmpty(itemId) ? null : ItemRegistry.Get(itemId);
}

/// <summary>
/// Per-player inventory &amp; 4-slot equipment manager with exact slotIndex operations,
/// Drag-and-Drop reordering, Equipment Enhancement (+0 to +10), and PlayerSaveManager hooks.
/// </summary>
[RequireComponent(typeof(PlayerCombat))]
public partial class InventoryManager : MonoBehaviour
{
    public static InventoryManager Local { get; private set; }

    // ความจุกระเป๋ามาตรฐานขยายเป็น 48 ช่อง (รองรับอุปกรณ์และยาจำนวนมากโดยไม่กระทบไฟล์เซฟเก่า)
    public const int DefaultBagCapacity = 48;
    // จำนวนช่องอุปกรณ์สวมใส่หลัก (Sword, Shield, Armor, Pants) — สำรองช่องภายในแยกจาก 48 ช่องกระเป๋าเพื่อไม่ให้กินโควตากระเป๋า
    public const int EquipmentSlotCount = 4;

    [Min(1)] [SerializeField] private int capacity = DefaultBagCapacity;
    [Tooltip("Prefab used when dropping items back into the world.")]
    [SerializeField] private WorldItem worldItemPrefab;
    [SerializeField] private bool createUi = true;

    private readonly List<InventorySlot> _slots = new List<InventorySlot>();
    private readonly Dictionary<EquipmentSlotType, EquippedGearRef> _equipped = new Dictionary<EquipmentSlotType, EquippedGearRef>
    {
        { EquipmentSlotType.Sword, new EquippedGearRef { slotType = EquipmentSlotType.Sword } },
        { EquipmentSlotType.Shield, new EquippedGearRef { slotType = EquipmentSlotType.Shield } },
        { EquipmentSlotType.Armor, new EquippedGearRef { slotType = EquipmentSlotType.Armor } },
        { EquipmentSlotType.Pants, new EquippedGearRef { slotType = EquipmentSlotType.Pants } }
    };

    private PlayerCombat _combat;
    private InventoryUI _ui;
    private HotbarUI _hotbarUi;
    private bool _activated;

    // จำนวนช่องปุ่มลัด Hotbar (1-6) และการผูกกับช่องกระเป๋าจริง
    public const int HotbarCapacity = 6;
    private readonly int[] _hotbarSlotIndices = { -1, -1, -1, -1, -1, -1 };
    private readonly string[] _hotbarInstanceIds = new string[HotbarCapacity];

    // ประวัติการขายล่าสุดในเซสชันนี้ (เก็บสูงสุด 5 รายการ สำหรับแท็บ Buyback ของ NPC Shop)
    public const int MaxBuybackHistory = 5;
    private readonly List<ShopBuybackEntry> _buybackHistory = new List<ShopBuybackEntry>(MaxBuybackHistory);
    public IReadOnlyList<ShopBuybackEntry> BuybackHistory => _buybackHistory;

    public bool IsActivated => _activated;
    public IReadOnlyList<InventorySlot> Slots => _slots;
    public int Capacity => capacity;

    /// <summary>จำนวนช่องไอเทมที่อยู่ในกระเป๋าจริง (ไม่นับรวมอุปกรณ์ที่สวมใส่อยู่ใน 4 ช่อง Equipment)</summary>
    public int OccupiedBagSlotCount
    {
        get
        {
            int n = 0;
            for (int i = 0; i < _slots.Count; i++)
            {
                if (!_slots[i].IsEmpty && !IsSlotEquipped(i)) n++;
            }
            return n;
        }
    }

    /// <summary>จำนวนช่องว่างที่เหลือจริงในกระเป๋าหลัก (จากความจุเต็ม 48 ช่อง)</summary>
    public int FreeBagSlotCount => Mathf.Max(0, capacity - OccupiedBagSlotCount);
    public int Experience => _combat != null && _combat.IsSpawned ? _combat.NetworkExperience : _localExpFallback;
    public int Level => _combat != null && _combat.IsSpawned ? _combat.NetworkLevel : 1;
    public int UnspentStatPoints => _combat != null && _combat.IsSpawned ? _combat.NetworkUnspentStatPoints : 0;
    public int Gold => _combat != null && _combat.IsSpawned ? _combat.NetworkGold : 0;

    public string EquippedWeaponId => _equipped[EquipmentSlotType.Sword].itemId;
    public string EquippedShieldId => _equipped[EquipmentSlotType.Shield].itemId;
    public string EquippedArmorId => _equipped[EquipmentSlotType.Armor].itemId;
    public string EquippedPantsId => _equipped[EquipmentSlotType.Pants].itemId;
    public string EquippedEquipmentId => EquippedArmorId;

    // Aggregated gear bonuses
    public int GearDamageBonus { get; private set; }
    public int GearMaxHealthBonus { get; private set; }
    public int GearMaxStaminaBonus { get; private set; }
    public int GearDefenseBonus { get; private set; }
    public float GearMoveSpeedBonus { get; private set; }
    public float GearCritChanceBonus { get; private set; }

    public WorldItem WorldItemPrefab => worldItemPrefab;

    /// <summary>Raised whenever slots, equipment, currency, enhancement, or experience change.</summary>
    public event Action Changed;

    private int _localExpFallback;

    // ------------------------------------------------------------------ lifecycle

    private void Awake()
    {
        _combat = GetComponent<PlayerCombat>();
        EnsureSlotsInitialized();
    }

    public void EnsureSlotsInitialized()
    {
        if (capacity < DefaultBagCapacity) capacity = DefaultBagCapacity;
        int totalInternalSlots = capacity + EquipmentSlotCount;
        while (_slots.Count < totalInternalSlots) _slots.Add(new InventorySlot());
    }

    private void Update()
    {
        if (_activated || _combat == null) return;
        if (!_combat.IsSpawned || !_combat.IsLocallyControlled) return;

        _activated = true;
        Local = this;
        AutoMergeStackablesInBag(silent: true);
        _combat.ProgressionChanged += OnProgressionChanged;
        PlayerSaveManager.EnsureExists();
        Debug.Log($"[Inventory] Activated for local player '{name}' ({capacity} slots).");
        if (createUi)
        {
            _ui = InventoryUI.Create(this);
            _hotbarUi = HotbarUI.Create(this);
        }
    }

    private void OnDestroy()
    {
        if (this == Local && PlayerSaveManager.Instance != null && PlayerSaveManager.Instance.HasLoadedOrInitialized)
            PlayerSaveManager.Instance.SaveNow("InventoryOnDestroy");
        if (_combat != null) _combat.ProgressionChanged -= OnProgressionChanged;
        if (Local == this) Local = null;
        if (_ui != null) Destroy(_ui.gameObject);
        if (_hotbarUi != null) Destroy(_hotbarUi.gameObject);
    }

    private void OnProgressionChanged()
    {
        Changed?.Invoke();
    }

    // ------------------------------------------------------------------ add / remove (exact & stacked)

    /// <summary>เทียบชนิดไอเทมสำหรับการรวมกอง (เช็กทั้ง Reference และ itemId เพื่อกันแยกร่างคนละ Asset Instance)</summary>
    public static bool ItemsMatchForStacking(ItemData a, ItemData b)
    {
        if (a == null || b == null) return false;
        return ItemIdsMatchForStacking(a.itemId, b.itemId, a == b);
    }

    public static bool ItemIdsMatchForStacking(string idA, string idB, bool sameReference)
    {
        if (sameReference) return true;
        return !string.IsNullOrEmpty(idA) && string.Equals(idA, idB, StringComparison.Ordinal);
    }

    public bool CanAdd(ItemData item, int quantity)
    {
        if (item == null || quantity <= 0) return false;

        int room = 0;
        int max = item.MaxStackSize;

        if (item.stackable)
        {
            for (int i = 0; i < _slots.Count; i++)
            {
                var s = _slots[i];
                if (s.IsEmpty || IsSlotEquipped(i)) continue;
                if (ItemsMatchForStacking(s.item, item) && s.enhancementLevel == 0) room += s.FreeSpace;
                if (room >= quantity) return true;
            }
        }

        int emptyInternal = 0;
        for (int i = 0; i < _slots.Count; i++)
        {
            if (_slots[i].IsEmpty) emptyInternal++;
        }
        int usableEmptySlots = Mathf.Min(FreeBagSlotCount, emptyInternal);
        room += usableEmptySlots * max;
        return room >= quantity;
    }

    /// <summary>Adds items to existing un-enhanced stacks or empty slots (up to Capacity visible bag slots). Returns quantity that did NOT fit.</summary>
    public int AddItem(ItemData item, int quantity, int enhancementLevel = 0)
    {
        if (item == null || quantity <= 0)
        {
            Debug.LogWarning("[Inventory] AddItem ignored: null item or non-positive quantity.");
            return Mathf.Max(0, quantity);
        }

        int remaining = quantity;
        int max = item.MaxStackSize;

        if (item.stackable && enhancementLevel == 0)
        {
            for (int i = 0; i < _slots.Count && remaining > 0; i++)
            {
                var s = _slots[i];
                if (s.IsEmpty || IsSlotEquipped(i) || !ItemsMatchForStacking(s.item, item) || s.enhancementLevel != 0 || s.FreeSpace <= 0) continue;
                int add = Mathf.Min(s.FreeSpace, remaining);
                s.quantity += add;
                remaining -= add;
            }
        }

        int allowedNewSlots = FreeBagSlotCount;
        for (int i = 0; i < _slots.Count && remaining > 0 && allowedNewSlots > 0; i++)
        {
            var s = _slots[i];
            if (!s.IsEmpty) continue;
            int add = Mathf.Min(max, remaining);
            s.Set(item, add, enhancementLevel);
            remaining -= add;
            allowedNewSlots--;
        }

        int added = quantity - remaining;
        if (added > 0)
        {
            if (item.stackable && enhancementLevel == 0)
                AutoMergeStackablesInBag(silent: true);
            Debug.Log($"[Inventory] +{added}x {item.displayName}{(enhancementLevel > 0 ? $" +{enhancementLevel}" : "")} [{ItemData.GetTierDisplayName(item.tier)}]");
            bool isRestoringSave = PlayerSaveManager.Instance != null && PlayerSaveManager.Instance.IsRestoring;
            if (_activated && this == Local && !isRestoringSave && PlayerStatusHud.Instance != null)
                PlayerStatusHud.Instance.ShowLootFeed(item, added, enhancementLevel);
            Changed?.Invoke();
            PlayerSaveManager.RequestAutoSave("AddItem");
        }
        else
        {
            Debug.LogWarning($"[Inventory] Inventory full: could not add {item.displayName}.");
        }

        return remaining;
    }

    /// <summary>Adds an item directly into a specific slotIndex if empty (used by tests or exact placement).</summary>
    public bool AddItemAtSlot(int slotIndex, ItemData item, int quantity = 1, int enhancementLevel = 0)
    {
        var s = GetSlot(slotIndex);
        if (s == null || !s.IsEmpty || item == null || quantity <= 0) return false;
        s.Set(item, Mathf.Min(item.MaxStackSize, quantity), enhancementLevel);
        Changed?.Invoke();
        PlayerSaveManager.RequestAutoSave("AddItemAtSlot");
        return true;
    }

    /// <summary>Consumes quantity STRICTLY from the given slotIndex (never scans from slot 0).</summary>
    public int ConsumeSlotAtExactIndex(int slotIndex, int quantity = 1)
    {
        var s = GetSlot(slotIndex);
        if (s == null || s.IsEmpty || quantity <= 0) return 0;

        int take = Mathf.Min(s.quantity, quantity);
        string consumedInstanceId = s.instanceId;
        string itemName = s.item.displayName;

        s.quantity -= take;
        if (s.quantity <= 0)
        {
            s.Clear();
            UnequipByInstanceId(consumedInstanceId);
        }

        ValidateHotbarBindings();
        Debug.Log($"[Inventory] Slot {slotIndex}: consumed {take}x {itemName}.");
        RecomputeBonus();
        Changed?.Invoke();
        PlayerSaveManager.RequestAutoSave("ConsumeExactSlot");
        return take;
    }

    public int Count(ItemData item)
    {
        int n = 0;
        foreach (var s in _slots) if (!s.IsEmpty && ItemsMatchForStacking(s.item, item)) n += s.quantity;
        return n;
    }

    /// <summary>รวมกองไอเทมชนิดเดียวกันในกระเป๋าให้อัตโนมัติ (เช่น ยาฟื้นพลังชนิดเดียวกัน) โดยยังคงการผูก Hotbar ไว้ครบถ้วน</summary>
    public int AutoMergeStackablesInBag(bool silent = false)
    {
        if (_slots == null || _slots.Count == 0) return 0;
        int merges = 0;

        for (int aIdx = 0; aIdx < _slots.Count; aIdx++)
        {
            if (IsSlotEquipped(aIdx)) continue;
            var a = _slots[aIdx];
            if (a == null || a.IsEmpty || a.item == null || !a.item.stackable || a.enhancementLevel > 0 || a.FreeSpace <= 0)
                continue;

            for (int bIdx = aIdx + 1; bIdx < _slots.Count && a.FreeSpace > 0; bIdx++)
            {
                if (IsSlotEquipped(bIdx)) continue;
                var b = _slots[bIdx];
                if (b == null || b.IsEmpty || b.enhancementLevel > 0 || !ItemsMatchForStacking(a.item, b.item))
                    continue;

                int move = Mathf.Min(b.quantity, a.FreeSpace);
                if (move <= 0) continue;

                a.EnsureInstanceId();
                a.quantity += move;
                b.quantity -= move;
                merges++;

                if (b.quantity <= 0)
                {
                    string oldId = b.instanceId;
                    b.Clear();
                    // ย้ายการผูก Hotbar ที่เคยชี้ไปยังช่องที่ถูกยุบรวมให้ชี้มาที่กองหลักแทน (ถ้ามีปุ่มอื่นผูกกองหลักอยู่แล้วให้ล้างออกเพื่อกันซ้ำ)
                    for (int h = 0; h < HotbarCapacity; h++)
                    {
                        if (_hotbarSlotIndices[h] == bIdx || (!string.IsNullOrEmpty(oldId) && _hotbarInstanceIds[h] == oldId))
                        {
                            bool targetAlreadyBound = false;
                            for (int other = 0; other < HotbarCapacity; other++)
                            {
                                if (other == h) continue;
                                if (_hotbarSlotIndices[other] == aIdx || _hotbarInstanceIds[other] == a.instanceId)
                                {
                                    targetAlreadyBound = true;
                                    break;
                                }
                            }
                            _hotbarSlotIndices[h] = targetAlreadyBound ? -1 : aIdx;
                            _hotbarInstanceIds[h] = targetAlreadyBound ? null : a.instanceId;
                        }
                    }
                }
            }
        }

        if (merges > 0)
        {
            ValidateHotbarBindings();
            if (!silent)
            {
                Changed?.Invoke();
                PlayerSaveManager.RequestAutoSave("AutoMergeStacks");
            }
        }
        return merges;
    }

    // ------------------------------------------------------------------ Drag-and-Drop Reordering

    /// <summary>Moves, merges (if un-enhanced stackable), or swaps two exact inventory slots.</summary>
    public bool SwapOrMoveSlots(int fromIndex, int toIndex)
    {
        if (fromIndex == toIndex) return false;
        var fromSlot = GetSlot(fromIndex);
        var toSlot = GetSlot(toIndex);
        if (fromSlot == null || toSlot == null || fromSlot.IsEmpty) return false;

        // Merge un-enhanced identical stackables
        bool mergedCompletely = false;
        if (!toSlot.IsEmpty && ItemsMatchForStacking(fromSlot.item, toSlot.item) && fromSlot.item.stackable &&
            fromSlot.enhancementLevel == 0 && toSlot.enhancementLevel == 0 && toSlot.FreeSpace > 0)
        {
            int move = Mathf.Min(fromSlot.quantity, toSlot.FreeSpace);
            toSlot.quantity += move;
            fromSlot.quantity -= move;
            if (fromSlot.quantity <= 0)
            {
                fromSlot.Clear();
                mergedCompletely = true;
            }
        }
        else
        {
            var temp = new InventorySlot();
            temp.CopyFrom(toSlot);
            toSlot.CopyFrom(fromSlot);
            fromSlot.CopyFrom(temp);
        }

        // อัปเดตตำแหน่ง Hotbar ที่ผูกไว้ให้ตามช่องที่ย้ายหรือรวมกองอัตโนมัติ
        for (int h = 0; h < HotbarCapacity; h++)
        {
            if (_hotbarSlotIndices[h] == fromIndex)
            {
                _hotbarSlotIndices[h] = toIndex;
                _hotbarInstanceIds[h] = toSlot.instanceId;
            }
            else if (!mergedCompletely && _hotbarSlotIndices[h] == toIndex)
            {
                _hotbarSlotIndices[h] = fromIndex;
                _hotbarInstanceIds[h] = fromSlot.instanceId;
            }
        }
        ValidateHotbarBindings();

        Debug.Log($"[Inventory] Moved/Swapped slot {fromIndex} <-> slot {toIndex}.");
        Changed?.Invoke();
        PlayerSaveManager.RequestAutoSave("DragSwapSlots");
        return true;
    }

    /// <summary>
    /// รวมกองไอเทมที่ซ้อนกันได้และจัดเรียงช่องในกระเป๋าอัตโนมัติ (ไม่แตะต้องช่องอุปกรณ์ที่กำลังสวมใส่อยู่)
    /// เรียงอุปกรณ์ก่อนยา -> ระดับ Tier สูงก่อน -> ค่าตีบวกสูงก่อน -> ชื่อ และอัปเดตตำแหน่ง Hotbar ตาม instanceId เดิม
    /// </summary>
    public bool SortBag()
    {
        if (_slots == null || _slots.Count == 0) return false;

        // เก็บเฉพาะดัชนีช่องในกระเป๋าจริง (ข้ามช่องที่สวมใส่อยู่ใน _equipped เพื่อคงการอ้างอิงให้ปลอดภัย 100%)
        var bagIndices = new List<int>(_slots.Count);
        for (int i = 0; i < _slots.Count; i++)
        {
            if (!IsSlotEquipped(i))
                bagIndices.Add(i);
        }
        if (bagIndices.Count == 0) return false;

        // 1. รวมกองไอเทมซ้อนได้ (เฉพาะชิ้นที่ไม่ได้ตีบวก) ให้เต็มกองก่อนเรียง (รวมตาม itemId ด้วย)
        AutoMergeStackablesInBag(silent: true);

        // 2. เก็บรายการช่องที่มีของและจัดเรียงตามหมวดหมู่ -> ช่องอุปกรณ์ -> Tier -> ตีบวก -> ล็อก -> ชื่อ
        var filled = new List<InventorySlot>(bagIndices.Count);
        for (int k = 0; k < bagIndices.Count; k++)
        {
            var s = _slots[bagIndices[k]];
            if (s != null && !s.IsEmpty && s.item != null)
            {
                var copy = new InventorySlot();
                copy.CopyFrom(s);
                filled.Add(copy);
            }
        }

        if (filled.Count == 0) return false;

        filled.Sort((a, b) =>
        {
            int typeA = a.item.IsEquippable ? 0 : (a.item.IsUsable ? 1 : 2);
            int typeB = b.item.IsEquippable ? 0 : (b.item.IsUsable ? 1 : 2);
            if (typeA != typeB) return typeA.CompareTo(typeB);

            EquipmentSlotType eqA = a.item.GetEquipmentSlot();
            EquipmentSlotType eqB = b.item.GetEquipmentSlot();
            if (eqA != eqB) return eqA.CompareTo(eqB);

            int tierCmp = b.item.tier.CompareTo(a.item.tier);
            if (tierCmp != 0) return tierCmp;

            int enhCmp = b.enhancementLevel.CompareTo(a.enhancementLevel);
            if (enhCmp != 0) return enhCmp;

            int lockCmp = b.isLocked.CompareTo(a.isLocked);
            if (lockCmp != 0) return lockCmp;

            return string.Compare(a.item.displayName, b.item.displayName, System.StringComparison.OrdinalIgnoreCase);
        });

        // 3. เขียนกลับลงเฉพาะช่องในกระเป๋าจริง (bagIndices) และเคลียร์ช่องว่างด้านท้าย
        for (int k = 0; k < bagIndices.Count; k++)
        {
            int slotIdx = bagIndices[k];
            if (k < filled.Count)
                _slots[slotIdx].CopyFrom(filled[k]);
            else
                _slots[slotIdx].Clear();
        }

        // 4. อัปเดต index ที่ Hotbar ผูกไว้ตาม instanceId เดิม
        for (int h = 0; h < HotbarCapacity; h++)
        {
            if (!string.IsNullOrEmpty(_hotbarInstanceIds[h]))
            {
                int newIdx = FindSlotIndexByInstanceId(_hotbarInstanceIds[h]);
                _hotbarSlotIndices[h] = newIdx;
            }
        }
        ValidateHotbarBindings();

        Changed?.Invoke();
        PlayerSaveManager.RequestAutoSave("SortBag");
        return true;
    }

    /// <summary>Equips an item dragged directly from inventory slotIndex onto an Equipment slot card.</summary>
    public bool EquipFromDrag(int fromSlotIndex, EquipmentSlotType targetSlotType)
    {
        var s = GetSlot(fromSlotIndex);
        if (s == null || s.IsEmpty || !s.item.IsEquippable) return false;
        if (s.item.GetEquipmentSlot() != targetSlotType) return false;
        return EquipSlotByIndex(fromSlotIndex, toggleOffIfAlreadyEquipped: false);
    }

    // ------------------------------------------------------------------ Shared Global Potion Cooldowns (กันสแปมยาเลือด/สเตมิน่าตีบอส)
    public const float HpPotionCooldownNormal = 6.5f;
    public const float HpPotionCooldownBoss = 8.5f;
    public const float StaminaPotionCooldownNormal = 6.0f;
    public const float StaminaPotionCooldownBoss = 8.0f;
    public const float PurifyPotionCooldown = 4.0f;
    public const float CatalystPotionCooldown = 5.0f;

    private float _nextHpPotionAt;
    private float _nextStaminaPotionAt;
    private float _nextPurifyPotionAt;
    private float _nextCatalystUseAt;

    public static float ComputeEffectivePotionCooldown(bool isBossFight, bool isHp, bool isStamina, bool isPurify, bool isCatalyst = false)
    {
        if (isCatalyst) return CatalystPotionCooldown;
        if (isPurify && !isHp && !isStamina) return PurifyPotionCooldown;
        if (isHp) return isBossFight ? HpPotionCooldownBoss : HpPotionCooldownNormal;
        if (isStamina) return isBossFight ? StaminaPotionCooldownBoss : StaminaPotionCooldownNormal;
        return 1.0f;
    }

    public float GetRemainingItemCooldown(ItemData item)
    {
        if (item == null) return 0f;
        float now = Time.unscaledTime;
        if (CraftingCatalog.IsForgeCatalyst(item))
            return Mathf.Max(0f, _nextCatalystUseAt - now);
        bool isPurify = item.itemId == "purify_elixir";
        if (isPurify)
            return Mathf.Max(0f, _nextPurifyPotionAt - now);
        float rem = 0f;
        if (item.healAmount > 0) rem = Mathf.Max(rem, _nextHpPotionAt - now);
        if (item.staminaRestoreAmount > 0) rem = Mathf.Max(rem, _nextStaminaPotionAt - now);
        return rem;
    }

    // ------------------------------------------------------------------ Exact-Slot Use / Equip / Drop

    public bool UseItem(int slotIndex)
    {
        var s = GetSlot(slotIndex);
        if (s == null || s.IsEmpty) return false;

        var item = s.item;
        bool isCatalyst = CraftingCatalog.IsForgeCatalyst(item);
        if (!item.IsUsable && !isCatalyst)
        {
            Debug.LogWarning($"[Inventory] Slot {slotIndex} ({item.displayName}) is not usable.");
            return false;
        }
        if (_combat == null || !_combat.IsSpawned || _combat.IsDead)
        {
            Debug.LogWarning("[Inventory] Cannot use items right now (dead or not spawned).");
            return false;
        }

        // บังคับคูลดาวน์ยารวมทุกช่อง (ทั้ง Hotbar 2–7 และคลิกใช้จากกระเป๋า) กันสแปมยาวิ่งหนีบอส
        float remCd = GetRemainingItemCooldown(item);
        if (remCd > 0.05f)
        {
            if (_activated && this == Local && PlayerStatusHud.Instance != null)
            {
                PlayerStatusHud.Instance.ShowToast(
                    GameLocalization.Tf("Potion on cooldown ({0:0.0}s)", "ยาติดคูลดาวน์อีก {0:0.0} วิ", remCd),
                    new Color(1.0f, 0.78f, 0.34f), 1.4f);
            }
            return false;
        }
        bool inBossFight = BossHudUI.Instance != null && BossHudUI.Instance.IsVisible;

        // คันเบ็ดตกปลา (Fishing Rods) — กดใช้จากกระเป๋าหรือแถบ Hotbar [2-7] เพื่อถือ/เก็บเบ็ดในมือโดยไม่ถูกใช้หมด!
        if (FishingCatalog.TryGetRodTierByItemId(item.itemId, out int rodTier))
        {
            FishingInventoryState.SetEquippedRodTier(rodTier);
            if (this == Local)
                FishingController.LocalInstance?.ToggleFishingModeForHotbar(rodTier);
            return true;
        }

        // หินตีบวก (Forge Catalyst / Sovereign Forge Catalyst) สามารถกด [Use] ในกระเป๋าเพื่อเสริมพลังอาวุธชั่วคราว (Temper Buff) ได้ทันที
        // นอกเหนือจากนำไปใช้เพิ่มโอกาส +2.5/+4.0 Bars & +10%/+15% ที่ช่างตีเหล็ก [G]
        if (isCatalyst)
        {
            bool isSov = item.itemId == "sovereign_forge_catalyst";
            int atkBonus = isSov ? 24 : 12;
            float buffDur = isSov ? 240f : 180f;
            int staRestore = isSov ? 40 : 20;
            if (isSov && _combat.NetworkHealth < _combat.MaxHealth)
            {
                int healAmt = Mathf.Max(90, Mathf.RoundToInt(_combat.MaxHealth * 0.35f));
                _combat.HealSelf(healAmt);
            }
            _combat.RestoreStamina(staRestore);
            _combat.ApplyAttackBuff(atkBonus, buffDur);
            (_combat as PlayerCombat)?.PlayConsumableBuffEffect();
            GameAudioManager.Play(GameSfxCue.ShopBuy);
            if (_activated && this == Local && PlayerStatusHud.Instance != null)
            {
                PlayerStatusHud.Instance.ShowToast(
                    GameLocalization.Tf(
                        "{0} infused: +{1} ATK ({2:0}s) & +{3} STA!",
                        "ปลุกพลัง {0}: โจมตี +{1} ({2:0} วิ) และฟื้น +{3} STA!",
                        item.displayName, atkBonus, buffDur, staRestore),
                    ItemData.GetTierColor(item.tier), 3.0f);
            }
            _nextCatalystUseAt = Time.unscaledTime + ComputeEffectivePotionCooldown(inBossFight, false, false, false, isCatalyst: true);
            if (isSov)
                _nextHpPotionAt = Mathf.Max(_nextHpPotionAt, Time.unscaledTime + ComputeEffectivePotionCooldown(inBossFight, isHp: true, false, false) * 0.65f);
            ConsumeSlotAtExactIndex(slotIndex, 1);
            return true;
        }

        bool appliedAny = false;
        bool isPurifyElixir = item.itemId == "purify_elixir";
        bool isCleanseElixir = isPurifyElixir || item.itemId == "dragonfire_elixir";

        // 1) ล้างคำสาป/สถานะผิดปกติก่อนฮีลเสมอ เพื่อปลด Necro Curse (ลดฮีล 50%) ก่อนฟื้นเลือด
        //    และอนุญาตให้กดใช้ล้างสถานะได้แม้เลือดเต็ม 100% หรือกดเปิดเกราะกันสถานะ 3 วิระหว่างสู้บอสได้
        if (isCleanseElixir)
        {
            var statusCtrl = BossStatusEffectController.LocalInstance != null
                ? BossStatusEffectController.LocalInstance
                : BossStatusEffectController.EnsureFor(_combat as PlayerCombat);
            if (statusCtrl != null)
            {
                bool hasDebuffs = statusCtrl.HasActiveDebuffs;
                bool needsHeal = _combat.NetworkHealth < _combat.MaxHealth;
                bool hasOtherEffects = item.staminaRestoreAmount > 0 || item.attackBuffBonus > 0;
                bool canPrePopInBoss = BossHudUI.Instance != null && BossHudUI.Instance.IsVisible && !statusCtrl.IsPurifyImmune;

                if (hasDebuffs || needsHeal || hasOtherEffects || canPrePopInBoss)
                {
                    statusCtrl.CleanseAllStatuses(grantBonusHeal: false);
                    if (hasDebuffs || canPrePopInBoss)
                        appliedAny = true;
                }
            }
        }

        // 2) ฟื้นพลังชีวิต (รองรับทั้งยาเลือดทั่วไป, Purify Elixir และ Dragonfire Elixir โดยไม่โดนฮีลซ้ำ 2 รอบ)
        if (item.healAmount > 0 || isPurifyElixir)
        {
            if (_combat.NetworkHealth < _combat.MaxHealth)
            {
                int effectiveHeal = isPurifyElixir
                    ? Mathf.Max(Mathf.Max(20, item.healAmount), Mathf.RoundToInt(_combat.MaxHealth * 0.15f))
                    : Mathf.Max(item.healAmount, Mathf.RoundToInt(_combat.MaxHealth * 0.28f));
                _combat.HealSelf(effectiveHeal);
                appliedAny = true;
            }
            else if (!appliedAny && item.staminaRestoreAmount <= 0 && item.attackBuffBonus <= 0)
            {
                Debug.LogWarning(isPurifyElixir
                    ? "[Inventory] No active debuffs to cleanse and health is full - Purify Elixir not consumed."
                    : "[Inventory] Health is already full - potion not consumed.");
                return false;
            }
        }

        if (item.staminaRestoreAmount > 0)
        {
            _combat.RestoreStamina(item.staminaRestoreAmount);
            appliedAny = true;
        }

        if (item.attackBuffBonus > 0)
        {
            float duration = item.attackBuffDuration > 0f ? item.attackBuffDuration : 30f;
            _combat.ApplyAttackBuff(item.attackBuffBonus, duration);
            appliedAny = true;
        }

        if (!appliedAny) return false;

        float nowCd = Time.unscaledTime;
        if (isPurifyElixir)
            _nextPurifyPotionAt = nowCd + ComputeEffectivePotionCooldown(inBossFight, false, false, isPurify: true);
        if (item.healAmount > 0 && !isPurifyElixir)
            _nextHpPotionAt = nowCd + ComputeEffectivePotionCooldown(inBossFight, isHp: true, false, false);
        if (item.staminaRestoreAmount > 0)
            _nextStaminaPotionAt = nowCd + ComputeEffectivePotionCooldown(inBossFight, false, isStamina: true, false);

        // สั่งเล่นอนิเมชัน Buff บนโมเดล GreatSword และซิงก์ให้ทุกเครื่องเห็น
        (_combat as PlayerCombat)?.PlayConsumableBuffEffect();

        Debug.Log($"[Inventory] Used item strictly at slot {slotIndex}: {item.displayName}.");
        ConsumeSlotAtExactIndex(slotIndex, 1);
        return true;
    }

    /// <summary>Equips or toggles equip strictly on the exact slotIndex clicked.</summary>
    public bool EquipItem(int slotIndex)
    {
        return EquipSlotByIndex(slotIndex, toggleOffIfAlreadyEquipped: true);
    }

    /// <summary>
    /// ตรวจสอบสิทธิ์สวมใส่อุปกรณ์ตามสายอาชีพ: อาวุธ (Sword/Staff/Grimoire) บังคับตรงคลาส GreatSword vs Magic
    /// ส่วนโล่ (Shield), ชุดเกราะ (Armor) และกางเกง (Pants) ใช้ร่วมกันได้ทุกคลาส
    /// </summary>
    public bool CanLocalPlayerEquip(ItemData item, out string denyReason)
    {
        denyReason = string.Empty;
        if (item == null || !item.IsEquippable)
        {
            denyReason = GameLocalization.T("This item cannot be equipped.", "ไอเทมนี้ไม่สามารถสวมใส่ได้");
            return false;
        }

        if (item.GetEquipmentSlot() == EquipmentSlotType.Sword)
        {
            var combat = _combat != null ? _combat : PlayerCombat.Local;
            if (combat != null)
            {
                bool playerIsMage = combat.IsMageCaster;
                bool weaponIsMage = item.requiredClass == CombatClassType.Magic ||
                                    item.weaponArchetype == WeaponArchetype.MagicStaff;
                if (playerIsMage != weaponIsMage)
                {
                    denyReason = weaponIsMage
                        ? GameLocalization.T(
                            $"Cannot equip {item.displayName}: Mage class (Elara) only!",
                            $"สวมใส่ {item.displayName} ไม่ได้: อาวุธเฉพาะสายเวท (Elara) เท่านั้น!")
                        : GameLocalization.T(
                            $"Cannot equip {item.displayName}: GreatSword class (Aurelia) only!",
                            $"สวมใส่ {item.displayName} ไม่ได้: อาวุธเฉพาะสายดาบใหญ่ (Aurelia) เท่านั้น!");
                    return false;
                }
            }
        }
        return true;
    }

    private bool EquipSlotByIndex(int slotIndex, bool toggleOffIfAlreadyEquipped)
    {
        var s = GetSlot(slotIndex);
        if (s == null || s.IsEmpty) return false;
        s.EnsureInstanceId();

        var item = s.item;
        if (!item.IsEquippable)
        {
            Debug.LogWarning($"[Inventory] Slot {slotIndex} ({item.displayName}) cannot be equipped.");
            return false;
        }

        EquipmentSlotType slotType = item.GetEquipmentSlot();
        var eqRef = _equipped[slotType];

        if (toggleOffIfAlreadyEquipped && eqRef.instanceId == s.instanceId)
        {
            if (OccupiedBagSlotCount >= capacity)
            {
                Debug.LogWarning($"[Inventory] Cannot unequip {item.displayName}: bag is full ({OccupiedBagSlotCount}/{capacity}).");
                PlayerStatusHud.Instance?.ShowToast($"Inventory Bag is full ({capacity}/{capacity})! Free a slot before unequipping.", new Color(1f, 0.35f, 0.25f));
                return false;
            }
            eqRef.Clear();
            Debug.Log($"[Inventory] Unequipped slot {slotIndex} ({item.displayName} +{s.enhancementLevel}).");
        }
        else
        {
            if (!CanLocalPlayerEquip(item, out string denyReason))
            {
                Debug.LogWarning($"[Inventory] Blocked cross-class weapon equip: {denyReason}");
                PlayerStatusHud.Instance?.ShowToast(denyReason, new Color(1f, 0.42f, 0.22f), 2.8f);
                return false;
            }
            eqRef.slotType = slotType;
            eqRef.instanceId = s.instanceId;
            eqRef.itemId = item.itemId;
            eqRef.enhancementLevel = s.enhancementLevel;
            Debug.Log($"[Inventory] Equipped EXACT slot {slotIndex}: {item.displayName} +{s.enhancementLevel} (instance={s.instanceId}).");
        }

        RecomputeBonus();
        Changed?.Invoke();
        PlayerSaveManager.RequestAutoSave("EquipItem");
        return true;
    }

    /// <summary>Convenience overload when equipping by ItemData directly (finds matching slot index).</summary>
    public bool EquipItem(ItemData item)
    {
        if (item == null || !item.IsEquippable) return false;
        for (int i = 0; i < _slots.Count; i++)
        {
            if (!_slots[i].IsEmpty && _slots[i].item == item)
                return EquipSlotByIndex(i, toggleOffIfAlreadyEquipped: false);
        }
        return false;
    }

    public bool UnequipSlot(EquipmentSlotType slotType)
    {
        if (!_equipped.TryGetValue(slotType, out EquippedGearRef eq) || eq.IsEmpty) return false;
        if (OccupiedBagSlotCount >= capacity)
        {
            Debug.LogWarning($"[Inventory] Cannot unequip gear slot {slotType}: bag is full ({OccupiedBagSlotCount}/{capacity}).");
            PlayerStatusHud.Instance?.ShowToast($"Inventory Bag is full ({capacity}/{capacity})! Free a slot before unequipping.", new Color(1f, 0.35f, 0.25f));
            return false;
        }
        eq.Clear();
        Debug.Log($"[Inventory] Unequipped gear slot {slotType}.");
        RecomputeBonus();
        Changed?.Invoke();
        PlayerSaveManager.RequestAutoSave("UnequipSlot");
        return true;
    }

    private void UnequipByInstanceId(string instanceId)
    {
        if (string.IsNullOrEmpty(instanceId)) return;
        foreach (var kv in _equipped)
        {
            if (kv.Value.instanceId == instanceId)
                kv.Value.Clear();
        }
    }

    public EquippedGearRef GetEquippedRef(EquipmentSlotType slotType)
    {
        return _equipped.TryGetValue(slotType, out var eq) ? eq : null;
    }

    public ItemData GetEquippedItem(EquipmentSlotType slotType)
    {
        return _equipped.TryGetValue(slotType, out var eq) ? eq.ResolveItem() : null;
    }

    public int GetEquippedEnhancementLevel(EquipmentSlotType slotType)
    {
        return _equipped.TryGetValue(slotType, out var eq) && !eq.IsEmpty ? eq.enhancementLevel : 0;
    }

    public bool IsSlotEquipped(int slotIndex)
    {
        var s = GetSlot(slotIndex);
        if (s == null || s.IsEmpty) return false;
        if (string.IsNullOrEmpty(s.instanceId)) return false;
        EquipmentSlotType slotType = s.item.GetEquipmentSlot();
        if (slotType == EquipmentSlotType.None) return false;
        return _equipped.TryGetValue(slotType, out var eq) && eq.instanceId == s.instanceId;
    }

    public bool IsEquipped(ItemData item)
    {
        if (item == null) return false;
        foreach (var kv in _equipped)
        {
            if (!kv.Value.IsEmpty && kv.Value.itemId == item.itemId) return true;
        }
        return false;
    }

    /// <summary>
    /// ระบบทิ้งไอเทมจากตัวผู้เล่นถูกปิดใช้งานถาวรตามคำขอ (เพื่อป้องกันการทิ้งของผิดพลาด/ปั๊มของ)
    /// </summary>
    public bool DropItem(int slotIndex)
    {
        return false;
    }

    private bool LegacyDropItemDisabled(int slotIndex)
    {
        var s = GetSlot(slotIndex);
        if (s == null || s.IsEmpty) return false;
        if (IsSlotEquipped(slotIndex))
        {
            Debug.LogWarning($"[Inventory] Cannot drop equipped item at slot {slotIndex} ({s.item.displayName}). Unequip first.");
            return false;
        }
        if (s.isLocked)
        {
            Debug.LogWarning($"[Inventory] Cannot drop locked item at slot {slotIndex} ({s.item.displayName}). Unlock first.");
            return false;
        }
        if (!s.item.droppable)
        {
            Debug.LogWarning($"[Inventory] {s.item.displayName} cannot be dropped.");
            return false;
        }

        Vector3 pos = transform.position + transform.forward * 1.5f;
        pos.y = SandboxWorldSpawner.SampleGroundY(pos, transform.position.y) + 0.4f;

        var item = s.item;
        int qty = s.quantity;
        int enh = s.enhancementLevel;
        int failStacks = s.enhanceFailStacks;
        string instId = s.instanceId;

        // ป้องกันการปั๊มของใน Shared Mode (Anti-Dupe Policy): ผูกสิทธิ์ไอเทมที่โยนลงพื้นให้เก็บได้เฉพาะเจ้าของเดิม (Personal-Only)
        PlayerRef ownerRef = default;
        if (_combat != null && _combat.IsSpawned)
        {
            if (_combat.Object != null && _combat.Object.IsValid && _combat.Object.StateAuthority != PlayerRef.None)
                ownerRef = _combat.Object.StateAuthority;
            else if (_combat.Runner != null && _combat.Runner.IsRunning)
                ownerRef = _combat.Runner.LocalPlayer;
        }

        ConsumeSlotAtExactIndex(slotIndex, qty);

        if (SpawnWorldItem(item, qty, pos, enh, allowedLooter: ownerRef, isPlayerDropped: true) == null)
        {
            var rollbackSlot = GetSlot(slotIndex);
            if (rollbackSlot != null && rollbackSlot.IsEmpty)
            {
                rollbackSlot.Set(item, qty, enh, instId, failStacks);
                RecomputeBonus();
                Changed?.Invoke();
                PlayerSaveManager.RequestAutoSave("DropItemRollback");
            }
            Debug.LogWarning("[Inventory] Drop failed - item restored safely to original slot.");
            return false;
        }

        PlayerStatusHud.Instance?.ShowToast($"Dropped {qty}x {item.displayName} (Personal-Only — disappears in 30s)", new Color(0.95f, 0.78f, 0.36f), 2.5f);
        Debug.Log($"[Inventory] Dropped strictly slot {slotIndex}: {qty}x {item.displayName} (Personal-Only owner={ownerRef}).");
        return true;
    }

    /// <summary>
    /// สร้างไอเทมตกบนพื้นในโลก (รองรับระดับตีบวก, เจ้าของไอเทมส่วนตัว, และตัวนับถอยหลัง 30 วินาทีเมื่อผู้เล่นโยนทิ้ง)
    /// </summary>
    public WorldItem SpawnWorldItem(ItemData item, int quantity, Vector3 position, int enhancementLevel = 0, PlayerRef allowedLooter = default, bool isPlayerDropped = false)
    {
        if (worldItemPrefab == null)
        {
            Debug.LogWarning("[Inventory] worldItemPrefab is not assigned - cannot spawn world items.");
            return null;
        }
        return WorldItem.Spawn(_combat != null ? _combat.Runner : null, worldItemPrefab, position, item, quantity, allowedLooter, isPlayerDropped, enhancementLevel);
    }

    // ------------------------------------------------------------------ Item Lock (ล็อกของกันเผลอขาย/ทิ้ง/ย่อยตีบวก)

    public bool IsSlotLocked(int slotIndex)
    {
        var s = GetSlot(slotIndex);
        return s != null && !s.IsEmpty && s.isLocked;
    }

    public bool SetSlotLock(int slotIndex, bool locked)
    {
        var s = GetSlot(slotIndex);
        if (s == null || s.IsEmpty || s.item == null) return false;
        if (s.isLocked == locked) return true;
        s.isLocked = locked;
        Changed?.Invoke();
        PlayerSaveManager.RequestAutoSave(locked ? "LockItem" : "UnlockItem");
        Debug.Log($"[Inventory] {(locked ? "Locked" : "Unlocked")} slot {slotIndex}: {s.item.displayName}.");
        return true;
    }

    public bool ToggleSlotLock(int slotIndex)
    {
        var s = GetSlot(slotIndex);
        if (s == null || s.IsEmpty) return false;
        return SetSlotLock(slotIndex, !s.isLocked);
    }

    private void RecordBuyback(ItemData item, int quantity, int enhLvl, int failStacks, int totalGoldReceived)
    {
        if (item == null || quantity <= 0 || totalGoldReceived <= 0) return;
        _buybackHistory.Insert(0, new ShopBuybackEntry
        {
            itemId = item.itemId,
            quantity = quantity,
            enhancementLevel = enhLvl,
            enhanceFailStacks = failStacks,
            buybackPrice = totalGoldReceived
        });
        while (_buybackHistory.Count > MaxBuybackHistory)
            _buybackHistory.RemoveAt(_buybackHistory.Count - 1);
    }

    /// <summary>
    /// ซื้อคืนไอเทมที่เพิ่งขายให้ NPC Merchant ในเซสชันปัจจุบันในราคาเท่าทุน (0% Arbitrage)
    /// </summary>
    public ShopTransactionResult TryBuybackFromShop(int buybackIndex)
    {
        if (PlayerTradeUI.IsTradeOpen)
            return new ShopTransactionResult { succeeded = false, message = GameLocalization.T("Finish or cancel trading first.", "กรุณาปิดหน้าต่างแลกเปลี่ยนก่อน") };
        if (_combat == null || !_combat.IsSpawned)
            return new ShopTransactionResult { succeeded = false, message = "Player is not ready." };
        if (buybackIndex < 0 || buybackIndex >= _buybackHistory.Count)
            return new ShopTransactionResult { succeeded = false, message = "Buyback item is no longer available." };

        var entry = _buybackHistory[buybackIndex];
        var item = entry.ResolveItem();
        if (item == null || entry.quantity <= 0)
        {
            _buybackHistory.RemoveAt(buybackIndex);
            return new ShopTransactionResult { succeeded = false, message = "Item definition not found." };
        }

        long minBuybackLong = (long)ShopCatalog.GetUnitSellPrice(item, entry.enhancementLevel) * entry.quantity;
        int safeBuybackPrice = (int)Math.Min(PlayerCombat.MaxSafeGold, Math.Max(minBuybackLong, Math.Max(0, entry.buybackPrice)));

        if (_combat.NetworkGold < safeBuybackPrice)
        {
            return new ShopTransactionResult
            {
                succeeded = false,
                message = $"Need {safeBuybackPrice:N0} Gold to buy back {item.displayName} (have {_combat.NetworkGold:N0} G)."
            };
        }

        if (!CanAdd(item, entry.quantity))
        {
            return new ShopTransactionResult { succeeded = false, message = "Inventory bag is full! Free a slot before buyback." };
        }

        if (!_combat.TrySpendGold(safeBuybackPrice))
        {
            return new ShopTransactionResult { succeeded = false, message = "Failed to spend Gold." };
        }

        // คืนไอเทมพร้อมระดับตีบวก (+N) และแต้ม Pity เดิมครบถ้วน
        bool restored = false;
        if (entry.enhancementLevel > 0 || entry.enhanceFailStacks > 0 || !item.stackable)
        {
            for (int i = 0; i < _slots.Count; i++)
            {
                if (_slots[i].IsEmpty && FreeBagSlotCount > 0)
                {
                    _slots[i].Set(item, Mathf.Min(item.MaxStackSize, entry.quantity), entry.enhancementLevel, null, entry.enhanceFailStacks, false);
                    restored = true;
                    break;
                }
            }
        }
        else
        {
            restored = AddItem(item, entry.quantity, 0) == 0;
        }

        if (!restored)
        {
            _combat.AddGold(safeBuybackPrice, "BuybackRefund");
            return new ShopTransactionResult { succeeded = false, message = "Inventory full — buyback refunded." };
        }

        _buybackHistory.RemoveAt(buybackIndex);
        Changed?.Invoke();
        PlayerSaveManager.RequestAutoSave("ShopBuyback");

        string enhTag = entry.enhancementLevel > 0 ? $" +{entry.enhancementLevel}" : "";
        string msg = $"Bought back {entry.quantity}x {item.displayName}{enhTag} for {safeBuybackPrice:N0} G.";
        Debug.Log($"[Shop] {msg}");
        return new ShopTransactionResult
        {
            succeeded = true,
            goldDelta = -safeBuybackPrice,
            quantityMoved = entry.quantity,
            message = msg
        };
    }
}
