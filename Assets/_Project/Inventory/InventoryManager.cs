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
public class InventoryManager : MonoBehaviour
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
            if (_activated && this == Local && PlayerStatusHud.Instance != null)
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
    /// ทิ้งไอเทมจากช่องที่เลือกอย่างปลอดภัย (ห้ามทิ้งไอเทมที่กำลังสวมใส่ ตัดของ + เซฟไฟล์ก่อนเสก WorldItem และวางบนผิวพื้นจริง)
    /// </summary>
    public bool DropItem(int slotIndex)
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

        if (!CanAdd(resultItem, recipe.resultQuantity))
            return new ShopTransactionResult { succeeded = false, message = GameLocalization.T("Bag is full! Free a slot before crafting.", "กระเป๋าเต็ม! กรุณาเคลียร์ช่องว่างก่อนคราฟต์") };

        if (recipe.goldCost > 0 && !_combat.TrySpendGold(recipe.goldCost))
            return new ShopTransactionResult { succeeded = false, message = GameLocalization.T("Failed to spend Gold.", "ไม่สามารถหักเงินได้") };

        if (recipe.ingredients != null)
        {
            for (int i = 0; i < recipe.ingredients.Length; i++)
                ConsumeAvailableItemsById(recipe.ingredients[i].itemId, recipe.ingredients[i].quantity);
        }

        int leftover = AddItem(resultItem, recipe.resultQuantity);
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
            if (targetHotbar < 0) targetHotbar = 0;
        }

        if (AssignHotbarSlot(targetHotbar, inventorySlotIndex))
        {
            assignedHotbarSlot = targetHotbar;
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
        if (_equipped.TryGetValue(EquipmentSlotType.Shield, out var shieldRef) && shieldRef != null && !shieldRef.IsEmpty)
        {
            var shieldItem = shieldRef.ResolveItem();
            if (shieldItem != null)
            {
                shieldTier = (int)shieldItem.tier;
                shieldEnh = Mathf.Clamp(shieldRef.enhancementLevel, 0, EnhancementSystem.MaxEnhancementLevel);
            }
        }

        if (_combat != null)
            _combat.ApplyEquipmentBonuses(dmg, hp, sta, def, spd, crit, shieldTier, shieldEnh);

        Debug.Log($"[Inventory] Gear Totals -> ATK +{dmg}, HP +{hp}, STA +{sta}, DEF +{def}, SPD +{spd:0.00}, CRIT +{crit * 100f:0}%, ShieldTier={shieldTier} (+{shieldEnh}).");
    }
}
