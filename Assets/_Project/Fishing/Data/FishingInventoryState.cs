using System;
using System.Collections.Generic;
using UnityEngine;

[Serializable]
public class CaughtFishRecord
{
    public string fishId;
    public float weightKg;
    public int sellGold;
    public int zoneKind;
    public bool isPersonalBest;
    public bool isFavorite;
    public long caughtAtUnix;
}

[Serializable]
public class FishpediaEntryData
{
    public string fishId;
    public int caughtCount;
    public float bestWeightKg;
}

[Serializable]
public class SavedFishingBaitCount
{
    public string baitId;
    public int count;
}

/// <summary>
/// สถานะอุปกรณ์ตกปลา กระเป๋าเก็บปลา และสมุดสะสมปลา (Fishpedia) ของผู้เล่นเครื่องนี้
/// ซิงก์เก็บลง PlayerSaveData (Local Atomic JSON + Firestore Cloud Sync + SHA-256) อัตโนมัติ
/// </summary>
public static class FishingInventoryState
{
    public static event Action Changed;

    public const int MaxBagSlots = 60;
    private const int MaxFishBagCapacity = MaxBagSlots;

    // -1 = ยังไม่มีคันเบ็ด (ซื้อจาก NPC นักตกปลาตรงบ่อ หรือรับคันเบ็ดฝึกหัดชุดเริ่มต้น)
    public static int OwnedRodTier { get; private set; } = -1;
    public static int OwnedReelTier { get; private set; } = 0;
    public static string EquippedBaitId { get; private set; } = string.Empty;
    public static int ClaimedMilestonesMask { get; private set; } = 0;
    public static int BountiesCompleted { get; private set; } = 0;

    private static readonly Dictionary<string, int> s_baits = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
    private static readonly List<CaughtFishRecord> s_fishBag = new List<CaughtFishRecord>(24);
    private static readonly Dictionary<string, FishpediaEntryData> s_pedia = new Dictionary<string, FishpediaEntryData>(StringComparer.OrdinalIgnoreCase);
    private static readonly HashSet<string> s_ownedRodVfx = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

    public static string EquippedRodVfxId { get; private set; } = string.Empty;
    public static int GachaTickets { get; private set; } = 0;
    public static int GachaPullCount { get; private set; } = 0;
    public static int GachaEpicPity { get; private set; } = 0;
    public static int GachaLegendPity { get; private set; } = 0;
    public static int ClaimedVfxMilestonesMask { get; private set; } = 0;
    public static int OwnedRodVfxCount => s_ownedRodVfx.Count;
    public static bool HasRodVfx(string vfxId) => !string.IsNullOrEmpty(vfxId) && s_ownedRodVfx.Contains(vfxId);

    public static bool HasRod => OwnedRodTier >= 0;
    private static int s_equippedRodTier = -1;
    public static int EquippedRodTier => HasRod ? Mathf.Clamp(s_equippedRodTier >= 0 ? s_equippedRodTier : OwnedRodTier, 0, OwnedRodTier) : 0;
    public static int EquippedReelTier => Mathf.Clamp(OwnedReelTier, 0, FishingCatalog.Reels.Length - 1);
    public static IReadOnlyList<CaughtFishRecord> FishBag => s_fishBag;
    public static int FishBagCount => s_fishBag.Count;
    public static int DiscoveredSpeciesCount => s_pedia.Count;
    public static int CatchStreak { get; private set; }
    public static int BestCatchStreak { get; private set; }

    // โบนัสสะสมสมุดปลาครบแต่ละโซน (Collection Mastery Set Perks — เชื่อมสู่ระบบต่อสู้ & เศรษฐกิจ)
    public static bool HasLakeSetMastery { get; private set; }   // +10% ราคาขายปลา
    public static bool HasSwampSetMastery { get; private set; }  // +15% พลังฟื้นฟูยา/อาหาร
    public static bool HasCoastSetMastery { get; private set; }  // +10% อัตราฟื้น Stamina
    public static bool HasDeepSetMastery { get; private set; }   // +6% ดาเมจบอส/มอนสเตอร์

    public static void RecomputeCollectionMasteries()
    {
        bool lake = true, swamp = true, coast = true, deep = true;
        int lakeN = 0, swampN = 0, coastN = 0, deepN = 0;
        for (int i = 0; i < FishingCatalog.AllFish.Length; i++)
        {
            var f = FishingCatalog.AllFish[i];
            bool got = s_pedia.TryGetValue(f.fishId, out var e) && e != null && e.caughtCount > 0;
            switch (f.primaryZone)
            {
                case FishingZoneKind.Lake: lakeN++; if (!got) lake = false; break;
                case FishingZoneKind.Swamp: swampN++; if (!got) swamp = false; break;
                case FishingZoneKind.Coast: coastN++; if (!got) coast = false; break;
                case FishingZoneKind.Deep: deepN++; if (!got) deep = false; break;
            }
        }
        HasLakeSetMastery = lake && lakeN > 0;
        HasSwampSetMastery = swamp && swampN > 0;
        HasCoastSetMastery = coast && coastN > 0;
        HasDeepSetMastery = deep && deepN > 0;
    }

    public static void GetZoneMasteryProgress(FishingZoneKind zone, out int caught, out int total, out bool complete)
    {
        caught = 0;
        total = 0;
        for (int i = 0; i < FishingCatalog.AllFish.Length; i++)
        {
            var f = FishingCatalog.AllFish[i];
            if (f.primaryZone != zone) continue;
            total++;
            if (s_pedia.TryGetValue(f.fishId, out var e) && e != null && e.caughtCount > 0)
                caught++;
        }
        complete = total > 0 && caught >= total;
    }

    public static float GetStreakLuckBonus() => Mathf.Min(0.25f, CatchStreak * 0.04f);
    public static float GetStreakGoldMultiplier() => (1f + Mathf.Min(0.20f, CatchStreak * 0.03f)) * (HasLakeSetMastery ? 1.10f : 1f);

    public static void IncrementCatchStreak(bool notify = true)
    {
        CatchStreak = Mathf.Min(99, CatchStreak + 1);
        if (CatchStreak > BestCatchStreak) BestCatchStreak = CatchStreak;
        if (notify) Changed?.Invoke();
    }

    public static void ResetCatchStreak()
    {
        if (CatchStreak <= 0) return;
        CatchStreak = 0;
        Changed?.Invoke();
    }

    public static void SetEquippedRodTier(int tier, bool notify = true)
    {
        if (!HasRod) return;
        int targetTier = Mathf.Clamp(tier, 0, OwnedRodTier);
        if (targetTier == s_equippedRodTier && !notify) return;
        string prevRodId = FishingCatalog.GetRod(EquippedRodTier).rodId;
        s_equippedRodTier = targetTier;
        string newRodId = FishingCatalog.GetRod(s_equippedRodTier).rodId;
        if (HasRod && InventoryManager.Local != null && InventoryManager.Local.IsActivated)
            InventoryManager.Local.GrantFishingRodToBagAndHotbar(newRodId, prevRodId);

        if (notify)
        {
            Changed?.Invoke();
            PlayerSaveManager.RequestAutoSave("EquipFishingRod");
        }
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatic()
    {
        Changed = null;
        ResetToDefaults(notify: false);
    }

    public static void ResetToDefaults(bool notify = true)
    {
        OwnedRodTier = -1;
        s_equippedRodTier = -1;
        OwnedReelTier = 0;
        EquippedBaitId = string.Empty;
        ClaimedMilestonesMask = 0;
        BountiesCompleted = 0;
        CatchStreak = 0;
        BestCatchStreak = 0;
        s_baits.Clear();
        s_fishBag.Clear();
        s_pedia.Clear();
        s_ownedRodVfx.Clear();
        EquippedRodVfxId = string.Empty;
        GachaTickets = 0;
        GachaPullCount = 0;
        GachaEpicPity = 0;
        GachaLegendPity = 0;
        ClaimedVfxMilestonesMask = 0;
        HasLakeSetMastery = false;
        HasSwampSetMastery = false;
        HasCoastSetMastery = false;
        HasDeepSetMastery = false;
        if (notify) Changed?.Invoke();
    }

    public static int GetBaitCount(string baitId)
    {
        if (string.IsNullOrEmpty(baitId)) return 0;
        return s_baits.TryGetValue(baitId, out int c) ? Mathf.Max(0, c) : 0;
    }

    public static void GrantBait(string baitId, int amount)
    {
        if (string.IsNullOrEmpty(baitId) || amount <= 0) return;
        s_baits[baitId] = GetBaitCount(baitId) + amount;
        if (string.IsNullOrEmpty(EquippedBaitId)) EquippedBaitId = baitId;
        Changed?.Invoke();
        PlayerSaveManager.RequestAutoSave("GrantBait");
    }

    public static void SelectBait(string baitId)
    {
        if (!string.IsNullOrEmpty(baitId) && GetBaitCount(baitId) <= 0)
            return;
        EquippedBaitId = baitId ?? string.Empty;
        Changed?.Invoke();
    }

    public static void CycleEquippedBait()
    {
        int startIdx = -1;
        for (int i = 0; i < FishingCatalog.Baits.Length; i++)
        {
            if (FishingCatalog.Baits[i].baitId == EquippedBaitId)
            {
                startIdx = i;
                break;
            }
        }
        for (int step = 1; step <= FishingCatalog.Baits.Length; step++)
        {
            int idx = (startIdx + step + FishingCatalog.Baits.Length) % FishingCatalog.Baits.Length;
            string cand = FishingCatalog.Baits[idx].baitId;
            if (GetBaitCount(cand) > 0)
            {
                EquippedBaitId = cand;
                Changed?.Invoke();
                return;
            }
        }
        EquippedBaitId = string.Empty;
        Changed?.Invoke();
    }

    public static string ConsumeActiveBaitForCast()
    {
        if (string.IsNullOrEmpty(EquippedBaitId)) return string.Empty;
        int cur = GetBaitCount(EquippedBaitId);
        if (cur <= 0)
        {
            EquippedBaitId = string.Empty;
            Changed?.Invoke();
            return string.Empty;
        }
        string used = EquippedBaitId;
        s_baits[used] = cur - 1;
        if (s_baits[used] <= 0)
        {
            s_baits.Remove(used);
            // สลับไปใช้เหยื่อถัดไปแบบมีลำดับชัดเจนตาม FishingCatalog.Baits
            EquippedBaitId = string.Empty;
            for (int i = 0; i < FishingCatalog.Baits.Length; i++)
            {
                string cand = FishingCatalog.Baits[i].baitId;
                if (GetBaitCount(cand) > 0)
                {
                    EquippedBaitId = cand;
                    break;
                }
            }
        }
        Changed?.Invoke();
        PlayerSaveManager.RequestAutoSave("ConsumeBait");
        return used;
    }

    public static FishpediaEntryData GetPediaEntry(string fishId)
    {
        if (string.IsNullOrEmpty(fishId)) return null;
        return s_pedia.TryGetValue(fishId, out var entry) ? entry : null;
    }

    public static bool RecordCatch(
        FishSpeciesDef species,
        float weightKg,
        int sellGold,
        FishingZoneKind zone,
        out bool isNewSpecies,
        out bool isNewRecord,
        out bool bagFull)
    {
        return RecordCatch(species, weightKg, sellGold, zone, out isNewSpecies, out isNewRecord, out bagFull, out _);
    }

    public static bool RecordCatch(
        FishSpeciesDef species,
        float weightKg,
        int sellGold,
        FishingZoneKind zone,
        out bool isNewSpecies,
        out bool isNewRecord,
        out bool bagFull,
        out int overflowReleaseGold)
    {
        isNewSpecies = false;
        isNewRecord = false;
        bagFull = false;
        overflowReleaseGold = 0;
        if (species == null) return false;

        if (!s_pedia.TryGetValue(species.fishId, out var entry))
        {
            entry = new FishpediaEntryData
            {
                fishId = species.fishId,
                caughtCount = 0,
                bestWeightKg = 0f
            };
            s_pedia[species.fishId] = entry;
            isNewSpecies = true;
        }

        entry.caughtCount++;
        if (weightKg > entry.bestWeightKg + 0.005f)
        {
            entry.bestWeightKg = weightKg;
            isNewRecord = true;
        }

        if (s_fishBag.Count < MaxFishBagCapacity)
        {
            s_fishBag.Add(new CaughtFishRecord
            {
                fishId = species.fishId,
                weightKg = weightKg,
                sellGold = sellGold,
                zoneKind = (int)zone,
                isPersonalBest = isNewRecord,
                isFavorite = false,
                caughtAtUnix = DateTimeOffset.UtcNow.ToUnixTimeSeconds()
            });
        }
        else
        {
            // กระเป๋าปลาเต็ม -> ปล่อยคืนลงน้ำอัตโนมัติพร้อมรับเงินปลอบใจ 50% (ไม่เสียปลาฟรี)
            bagFull = true;
            overflowReleaseGold = Mathf.Max(5, sellGold / 2);
            var inv = InventoryManager.Local;
            if (inv != null && PlayerCombat.Local != null && PlayerCombat.Local.IsSpawned)
                inv.AddGold(overflowReleaseGold);
        }

        if (isNewSpecies)
            RecomputeCollectionMasteries();

        Changed?.Invoke();
        FishpediaPreviewStudio.Instance?.InvalidateThumbnail(species.fishId);
        PlayerSaveManager.RequestAutoSave("FishingCatch");
        return true;
    }

    public static int GetTotalBagValueGold()
    {
        int sum = 0;
        for (int i = 0; i < s_fishBag.Count; i++)
            sum += Mathf.Max(0, s_fishBag[i].sellGold);
        return sum;
    }

    public static int GetUnlockedBagValueGold(out int unlockedCount, out int lockedCount)
    {
        int sum = 0;
        unlockedCount = 0;
        lockedCount = 0;
        for (int i = 0; i < s_fishBag.Count; i++)
        {
            if (s_fishBag[i].isFavorite)
            {
                lockedCount++;
            }
            else
            {
                unlockedCount++;
                sum += Mathf.Max(0, s_fishBag[i].sellGold);
            }
        }
        return sum;
    }

    public static bool ToggleFavoriteAt(int index, out bool isFavoriteNow, out string message)
    {
        isFavoriteNow = false;
        if (index < 0 || index >= s_fishBag.Count)
        {
            message = GameLocalization.T("Invalid fish slot.", "ไม่พบปลาในช่องนี้");
            return false;
        }
        var rec = s_fishBag[index];
        rec.isFavorite = !rec.isFavorite;
        isFavoriteNow = rec.isFavorite;
        var def = FishingCatalog.GetFish(rec.fishId);
        string fName = def != null ? GameLocalization.T(def.nameEn, def.nameTh) : rec.fishId;
        Changed?.Invoke();
        PlayerSaveManager.RequestAutoSave("ToggleFishFavorite");
        message = isFavoriteNow
            ? GameLocalization.Tf("Locked ★ {0} (protected from sell/orders).", "ติดดาวล็อก ★ {0} แล้ว (กันเผลอขาย/ส่งใบสั่ง)", fName)
            : GameLocalization.Tf("Unlocked {0}.", "ปลดล็อก ★ {0} แล้ว", fName);
        return true;
    }

    public static bool TrySellFishAt(int index, out string message, out int goldEarned)
    {
        message = string.Empty;
        goldEarned = 0;
        if (index < 0 || index >= s_fishBag.Count)
        {
            message = GameLocalization.T("Invalid fish slot.", "ไม่พบปลาในช่องนี้");
            return false;
        }

        var rec = s_fishBag[index];
        if (rec.isFavorite)
        {
            message = GameLocalization.T("Locked fish ★ cannot be sold! Unstar it first.", "ปลานี้ติดดาว ★ ล็อกไว้! กดปลดดาวก่อนขาย");
            return false;
        }

        var inv = InventoryManager.Local;
        var combat = PlayerCombat.Local;
        if (inv == null || combat == null || !combat.IsSpawned)
        {
            message = GameLocalization.T("Player inventory not ready.", "กระเป๋าผู้เล่นยังไม่พร้อม");
            return false;
        }

        var def = FishingCatalog.GetFish(rec.fishId);
        string fName = def != null ? GameLocalization.T(def.nameEn, def.nameTh) : rec.fishId;
        goldEarned = Mathf.Max(1, rec.sellGold);

        inv.AddGold(goldEarned);
        s_fishBag.RemoveAt(index);
        Changed?.Invoke();
        PlayerSaveManager.RequestAutoSave("SellFish");

        message = GameLocalization.Tf("Sold {0} ({1:0.00} kg) for +{2:N0} G!", "ขาย {0} ({1:0.00} กก.) ได้ +{2:N0} G!", fName, rec.weightKg, goldEarned);
        return true;
    }

    public static bool TrySellAllFish(out string message, out int totalGold, out int soldCount)
    {
        totalGold = 0;
        soldCount = 0;
        if (s_fishBag.Count == 0)
        {
            message = GameLocalization.T("Your fish creel is empty!", "ยังไม่มีปลาในกระเป๋าปลา!");
            return false;
        }

        var inv = InventoryManager.Local;
        var combat = PlayerCombat.Local;
        if (inv == null || combat == null || !combat.IsSpawned)
        {
            message = GameLocalization.T("Player inventory not ready.", "กระเป๋าผู้เล่นยังไม่พร้อม");
            return false;
        }

        int lockedKept = 0;
        for (int i = s_fishBag.Count - 1; i >= 0; i--)
        {
            if (s_fishBag[i].isFavorite)
            {
                lockedKept++;
                continue;
            }
            totalGold += Mathf.Max(1, s_fishBag[i].sellGold);
            soldCount++;
            s_fishBag.RemoveAt(i);
        }

        if (soldCount <= 0)
        {
            message = GameLocalization.T("All fish in your basket are locked ★!", "ปลาทุกตัวในกระเป๋าติดดาวล็อก ★ ไว้ทั้งหมด!");
            return false;
        }

        inv.AddGold(totalGold);
        Changed?.Invoke();
        PlayerSaveManager.RequestAutoSave("SellAllFish");

        message = lockedKept > 0
            ? GameLocalization.Tf("Sold {0} fish for +{1:N0} G ({2} ★ locked kept safe).", "ขายปลา {0} ตัว ได้รับ +{1:N0} G (เก็บปลาติดดาว ★ ไว้ {2} ตัว)", soldCount, totalGold, lockedKept)
            : GameLocalization.Tf("Sold all {0} fish for +{1:N0} G!", "ขายปลาทั้งหมด {0} ตัว ได้รับ +{1:N0} G!", soldCount, totalGold);
        return true;
    }

    /// <summary>
    /// กิน/ปรุงปลาสดจากกระเป๋าปลาเพื่อฟื้นฟู HP และ Stamina ให้ผู้เล่นใช้ประโยชน์จากปลาที่ตกได้นอกเหนือจากการขาย
    /// </summary>
    public static bool TryEatFishAt(int index, out string message)
    {
        if (index < 0 || index >= s_fishBag.Count)
        {
            message = GameLocalization.T("Fish not found.", "ไม่พบปลาที่เลือก");
            return false;
        }

        var rec = s_fishBag[index];
        if (rec.isFavorite)
        {
            message = GameLocalization.T("Locked fish ★ cannot be eaten! Unstar it first.", "ปลานี้ติดดาว ★ ล็อกไว้! กดปลดดาวก่อนกิน");
            return false;
        }

        var combat = PlayerCombat.Local;
        if (combat == null || !combat.IsSpawned || combat.IsDead)
        {
            message = GameLocalization.T("Cannot eat fish right now.", "ยังไม่สามารถกินปลาในตอนนี้ได้");
            return false;
        }

        var def = FishingCatalog.GetFish(rec.fishId);
        FishingCatalog.GetFishMealStats(def, rec.weightKg, out int healHp, out float restoreSta, out int atkBuff, out float buffSec);

        combat.HealSelf(healHp);
        combat.RestoreStamina(restoreSta);
        if (atkBuff > 0)
            combat.ApplyAttackBuff(atkBuff, buffSec);

        s_fishBag.RemoveAt(index);
        Changed?.Invoke();
        PlayerSaveManager.RequestAutoSave("EatFish");

        string fName = def != null ? GameLocalization.T(def.nameEn, def.nameTh) : rec.fishId;
        message = atkBuff > 0
            ? GameLocalization.Tf("Feasted on {0} (+{1} HP, +{2:0} STA, +{3} ATK {4:0}s)!", "กิน {0} (+{1} HP, +{2:0} STA, บัฟ +{3} ATK {4:0}วิ)!", fName, healHp, restoreSta, atkBuff, buffSec)
            : GameLocalization.Tf("Ate {0} (+{1} HP, +{2:0} STA)!", "กิน {0} (+{1} HP, +{2:0} STA)!", fName, healHp, restoreSta);
        return true;
    }

    /// <summary>
    /// ห่อปลาเป็นเสบียงอาหาร (Fish Meal Bento) ใส่กระเป๋าหลัก & ผูกเข้าช่อง Hotbar [2-7] สำหรับพกไปลุยดันเจียน/สู้บอส!
    /// </summary>
    public static bool TryPackFishAsFood(int index, out string message)
    {
        if (index < 0 || index >= s_fishBag.Count)
        {
            message = GameLocalization.T("Fish not found.", "ไม่พบปลาที่เลือก");
            return false;
        }

        var rec = s_fishBag[index];
        if (rec.isFavorite)
        {
            message = GameLocalization.T("Locked fish ★ cannot be cooked! Unstar it first.", "ปลานี้ติดดาว ★ ล็อกไว้! กดปลดดาวก่อนห่ออาหาร");
            return false;
        }

        var inv = InventoryManager.Local;
        var combat = PlayerCombat.Local;
        if (inv == null || !inv.IsActivated || combat == null || !combat.IsSpawned)
        {
            message = GameLocalization.T("Inventory not ready.", "กระเป๋าผู้เล่นยังไม่พร้อม");
            return false;
        }

        var def = FishingCatalog.GetFish(rec.fishId);
        FishRarity rar = def != null ? def.rarity : FishRarity.Common;
        string mealId = FishingCatalog.GetBentoItemIdForRarity(rar);
        ItemData mealItem = ItemRegistry.Get(mealId);
        if (mealItem == null)
        {
            message = GameLocalization.T("Meal recipe unavailable.", "ไม่พบสูตรปรุงอาหาร");
            return false;
        }

        if (!inv.CanAdd(mealItem, 1))
        {
            message = GameLocalization.T("Main Inventory Bag is FULL! Clear a slot first.", "กระเป๋าหลักเต็มแล้ว! กรุณาเคลียร์ช่องกระเป๋าก่อน");
            return false;
        }

        if (inv.AddItem(mealItem, 1) > 0)
        {
            message = GameLocalization.T("Could not pack fish meal.", "ใส่กล่องอาหารลงกระเป๋าไม่สำเร็จ");
            return false;
        }

        int slotIdx = -1;
        for (int s = 0; s < inv.Slots.Count; s++)
        {
            if (inv.Slots[s] != null && !inv.Slots[s].IsEmpty && inv.Slots[s].item == mealItem)
            {
                slotIdx = s;
                break;
            }
        }
        int hotbarKeyNum = -1;
        if (slotIdx >= 0 && inv.TryAutoAssignConsumableToHotbar(slotIdx, out int hIdx))
            hotbarKeyNum = hIdx + 2;

        s_fishBag.RemoveAt(index);
        Changed?.Invoke();
        PlayerSaveManager.RequestAutoSave("PackFishMeal");

        message = hotbarKeyNum >= 2
            ? GameLocalization.Tf("Packed {0} onto Hotbar [{1}]!", "ห่อ {0} ส่งเข้าช่องลัด [{1}] แล้ว!", mealItem.displayName, hotbarKeyNum)
            : GameLocalization.Tf("Packed {0} into your bag!", "ห่อ {0} ใส่กระเป๋าหลักแล้ว!", mealItem.displayName);
        return true;
    }

    public static bool IsMilestoneClaimed(int milestoneIdx)
    {
        if (milestoneIdx < 0 || milestoneIdx >= FishingCatalog.Milestones.Length) return false;
        return (ClaimedMilestonesMask & (1 << milestoneIdx)) != 0;
    }

    public static int GetNextClaimableMilestoneIndex()
    {
        int discovered = DiscoveredSpeciesCount;
        for (int i = 0; i < FishingCatalog.Milestones.Length; i++)
        {
            if (!IsMilestoneClaimed(i) && discovered >= FishingCatalog.Milestones[i].requiredSpecies)
                return i;
        }
        return -1;
    }

    public static bool TryClaimFishpediaMilestone(int milestoneIdx, out string message)
    {
        if (milestoneIdx < 0 || milestoneIdx >= FishingCatalog.Milestones.Length)
        {
            message = GameLocalization.T("Invalid milestone.", "ขั้นรางวัลไม่ถูกต้อง");
            return false;
        }
        if (IsMilestoneClaimed(milestoneIdx))
        {
            message = GameLocalization.T("Already claimed!", "รับรางวัลขั้นนี้ไปแล้ว");
            return false;
        }
        var spec = FishingCatalog.Milestones[milestoneIdx];
        if (DiscoveredSpeciesCount < spec.requiredSpecies)
        {
            message = GameLocalization.Tf("Discover {0} species first.", "สะสมปลาให้ครบ {0} สายพันธุ์ก่อน", spec.requiredSpecies);
            return false;
        }

        var combat = PlayerCombat.Local;
        var inv = InventoryManager.Local;
        if (combat == null || inv == null || !combat.IsSpawned)
        {
            message = GameLocalization.T("Player not ready.", "ตัวละครยังไม่พร้อม");
            return false;
        }

        ClaimedMilestonesMask |= (1 << milestoneIdx);
        inv.AddGold(spec.rewardGold);
        combat.AddExperience(spec.rewardExp);
        if (!string.IsNullOrEmpty(spec.rewardBaitId) && spec.rewardBaitQty > 0)
        {
            s_baits[spec.rewardBaitId] = Mathf.Clamp(GetBaitCount(spec.rewardBaitId) + spec.rewardBaitQty, 1, 999);
            if (string.IsNullOrEmpty(EquippedBaitId)) EquippedBaitId = spec.rewardBaitId;
        }

        Changed?.Invoke();
        PlayerSaveManager.RequestAutoSave("FishpediaMilestone");
        message = GameLocalization.Tf(
            "Fishpedia ({0}/20): +{1:N0} G, +{2} EXP & +{3} Bait!",
            "รางวัลสมุดปลา ({0}/20): +{1:N0} G, +{2} EXP และเหยื่อ +{3} ชิ้น!",
            spec.requiredSpecies, spec.rewardGold, spec.rewardExp, spec.rewardBaitQty);
        return true;
    }

    public static void GetActiveBountyProgress(out FishingCatalog.FishingBountyDef bounty, out int matchingCount, out bool ready)
    {
        bounty = FishingCatalog.GetBountyForIndex(BountiesCompleted);
        matchingCount = 0;
        for (int i = 0; i < s_fishBag.Count; i++)
        {
            if (DoesFishMatchBounty(s_fishBag[i], bounty))
                matchingCount++;
        }
        ready = matchingCount >= bounty.requiredCount;
    }

    private static bool DoesFishMatchBounty(CaughtFishRecord rec, FishingCatalog.FishingBountyDef bounty)
    {
        if (rec == null || bounty == null || rec.isFavorite) return false;
        if (!string.IsNullOrEmpty(bounty.requiredFishId) &&
            !string.Equals(rec.fishId, bounty.requiredFishId, StringComparison.OrdinalIgnoreCase))
            return false;
        if (bounty.requiredZoneKind >= 0 && rec.zoneKind != bounty.requiredZoneKind)
            return false;
        if (rec.weightKg + 0.001f < bounty.minWeightKg) return false;
        var def = FishingCatalog.GetFish(rec.fishId);
        FishRarity rar = def != null ? def.rarity : FishRarity.Common;
        return rar >= bounty.minRarity;
    }

    public static bool TryTurnInAnglerBounty(out string message)
    {
        GetActiveBountyProgress(out var bounty, out _, out bool ready);
        if (!ready)
        {
            message = GameLocalization.T("Catch the requested fish first!", "ยังจับปลาไม่ครบตามใบสั่งลุงไค");
            return false;
        }

        var combat = PlayerCombat.Local;
        var inv = InventoryManager.Local;
        if (combat == null || inv == null || !combat.IsSpawned)
        {
            message = GameLocalization.T("Player not ready.", "ตัวละครยังไม่พร้อม");
            return false;
        }

        int need = bounty.requiredCount;
        // ส่งปลาที่ราคาถูกสุดก่อนเพื่อรักษาปลาตัวท็อปไว้ขายเอง
        var matchingIndices = new List<int>(need);
        var candidates = new List<int>(s_fishBag.Count);
        for (int i = 0; i < s_fishBag.Count; i++)
        {
            if (DoesFishMatchBounty(s_fishBag[i], bounty))
                candidates.Add(i);
        }
        candidates.Sort((a, b) => s_fishBag[a].sellGold.CompareTo(s_fishBag[b].sellGold));
        for (int i = 0; i < need && i < candidates.Count; i++)
            matchingIndices.Add(candidates[i]);

        matchingIndices.Sort((a, b) => b.CompareTo(a));
        for (int i = 0; i < matchingIndices.Count; i++)
            s_fishBag.RemoveAt(matchingIndices[i]);

        BountiesCompleted++;
        GachaTickets = Mathf.Clamp(GachaTickets + 1, 0, 9999);
        inv.AddGold(bounty.rewardGold);
        combat.AddExperience(bounty.rewardExp);
        if (!string.IsNullOrEmpty(bounty.rewardBaitId) && bounty.rewardBaitQty > 0)
        {
            s_baits[bounty.rewardBaitId] = Mathf.Clamp(GetBaitCount(bounty.rewardBaitId) + bounty.rewardBaitQty, 1, 999);
            if (string.IsNullOrEmpty(EquippedBaitId)) EquippedBaitId = bounty.rewardBaitId;
        }

        Changed?.Invoke();
        PlayerSaveManager.RequestAutoSave("TurnInFishingBounty");
        message = GameLocalization.Tf(
            "Bounty Complete! +{0:N0} G, +{1} EXP & +{2} Bait!",
            "ส่งใบสั่งลุงไคสำเร็จ! +{0:N0} G, +{1} EXP และเหยื่อ +{2} ชิ้น!",
            bounty.rewardGold, bounty.rewardExp, bounty.rewardBaitQty);
        return true;
    }

    public static bool TryClaimStarterRodKit(out string message)
    {
        if (OwnedRodTier >= 0)
        {
            message = GameLocalization.T("You already own a Fishing Rod!", "คุณมีคันเบ็ดตกปลาอยู่แล้ว!");
            return false;
        }
        var inv = InventoryManager.Local;
        if (inv != null && inv.IsActivated)
        {
            var starterItem = ItemRegistry.Get(FishingCatalog.GetRod(0).rodId);
            if (starterItem != null && inv.Count(starterItem) == 0 && !inv.CanAdd(starterItem, 1))
            {
                message = GameLocalization.T(
                    "Main inventory is full! Free 1 bag slot to claim your Starter Rod.",
                    "กระเป๋าหลักเต็ม! กรุณาเคลียร์ช่องว่างอย่างน้อย 1 ช่องก่อนรับคันเบ็ดฟรี");
                return false;
            }
        }
        OwnedRodTier = 0;
        s_equippedRodTier = 0;
        s_baits["bait_worm"] = Mathf.Clamp(GetBaitCount("bait_worm") + 3, 1, 999);
        if (string.IsNullOrEmpty(EquippedBaitId)) EquippedBaitId = "bait_worm";
        InventoryManager.Local?.GrantFishingRodToBagAndHotbar(FishingCatalog.GetRod(0).rodId);
        Changed?.Invoke();
        PlayerSaveManager.RequestAutoSave("ClaimStarterRod");
        message = GameLocalization.T("Received Apprentice Bamboo Rod + 3x Earthworm Bait!", "ได้รับคันเบ็ดไม้ไผ่ฝึกหัด + เหยื่อไส้เดือน 3 ชิ้นแล้ว!");
        return true;
    }

    public static bool TryBuyRodUpgrade(int tier, out string message)
    {
        if (tier < 0 || tier >= FishingCatalog.Rods.Length)
        {
            message = GameLocalization.T("Invalid rod tier.", "ระดับคันเบ็ดไม่ถูกต้อง");
            return false;
        }
        if (OwnedRodTier >= tier)
        {
            message = GameLocalization.T("You already own this rod tier or higher!", "คุณมีคันเบ็ดระดับนี้หรือสูงกว่าแล้ว!");
            return false;
        }
        if (tier == 0 && !HasRod)
            return TryClaimStarterRodKit(out message);

        // ป้องกันการซื้อข้ามขั้น (ต้องปลดล็อกตามลำดับ Tier 0 -> 1 -> 2 -> 3)
        if (tier > 0 && OwnedRodTier < tier - 1)
        {
            var reqSpec = FishingCatalog.GetRod(tier - 1);
            message = GameLocalization.Tf(
                "Unlock {0} first!",
                "กรุณาซื้อ {0} ก่อนปลดล็อกขั้นถัดไป!",
                GameLocalization.T(reqSpec.nameEn, reqSpec.nameTh));
            return false;
        }

        var spec = FishingCatalog.Rods[tier];
        int cost = spec.buyCostGold;
        var combat = PlayerCombat.Local;
        if (combat == null || !combat.IsSpawned)
        {
            message = GameLocalization.T("Player not ready.", "ตัวละครยังไม่พร้อม");
            return false;
        }
        var inv = InventoryManager.Local;
        if (!HasRod && inv != null && inv.IsActivated)
        {
            ItemData checkRod = ItemRegistry.Get(spec.rodId);
            if (checkRod != null && !inv.CanAdd(checkRod, 1))
            {
                message = GameLocalization.T("Main bag is full! Clear 1 slot first.", "กระเป๋าหลักเต็มแล้ว! เคลียร์ช่องว่าง 1 ช่องก่อนซื้อเบ็ด");
                return false;
            }
        }
        if (combat.NetworkGold < cost)
        {
            message = GameLocalization.Tf("Need {0:N0} G (have {1:N0} G).", "เงินไม่พอ ต้องใช้ {0:N0} G (มี {1:N0} G)", cost, combat.NetworkGold);
            return false;
        }
        if (cost > 0 && !combat.TrySpendGold(cost))
        {
            message = GameLocalization.T("Gold payment failed.", "หักเงินไม่สำเร็จ");
            return false;
        }

        string prevRodId = OwnedRodTier >= 0 ? FishingCatalog.GetRod(OwnedRodTier).rodId : null;
        OwnedRodTier = tier;
        s_equippedRodTier = tier;
        inv?.GrantFishingRodToBagAndHotbar(spec.rodId, prevRodId);
        Changed?.Invoke();
        PlayerSaveManager.RequestAutoSave("BuyFishingRod");
        message = GameLocalization.Tf("Equipped {0}!", "ซื้อและสวมใส่ {0} แล้ว!", GameLocalization.T(spec.nameEn, spec.nameTh));
        return true;
    }

    public static bool TryBuyReelUpgrade(int tier, out string message)
    {
        if (!HasRod)
        {
            message = GameLocalization.T("Claim a Fishing Rod first!", "รับคันเบ็ดตกปลาก่อนซื้อรอก!");
            return false;
        }
        if (tier <= 0 || tier >= FishingCatalog.Reels.Length)
        {
            message = GameLocalization.T("Invalid reel tier.", "ระดับรอกไม่ถูกต้อง");
            return false;
        }
        if (OwnedReelTier >= tier)
        {
            message = GameLocalization.T("You already own this reel tier or higher!", "คุณมีรอกระดับนี้หรือสูงกว่าแล้ว!");
            return false;
        }
        if (OwnedReelTier < tier - 1)
        {
            var reqReel = FishingCatalog.GetReel(tier - 1);
            message = GameLocalization.Tf(
                "Unlock {0} first!",
                "กรุณาอัปเกรด {0} ก่อนขั้นถัดไป!",
                GameLocalization.T(reqReel.nameEn, reqReel.nameTh));
            return false;
        }
        var spec = FishingCatalog.Reels[tier];
        var combat = PlayerCombat.Local;
        if (combat == null || !combat.IsSpawned)
        {
            message = GameLocalization.T("Player not ready.", "ตัวละครยังไม่พร้อม");
            return false;
        }
        if (combat.NetworkGold < spec.buyCostGold)
        {
            message = GameLocalization.Tf("Need {0:N0} G (have {1:N0} G).", "เงินไม่พอ ต้องใช้ {0:N0} G (มี {1:N0} G)", spec.buyCostGold, combat.NetworkGold);
            return false;
        }
        if (!combat.TrySpendGold(spec.buyCostGold))
        {
            message = GameLocalization.T("Gold payment failed.", "หักเงินไม่สำเร็จ");
            return false;
        }

        OwnedReelTier = tier;
        Changed?.Invoke();
        PlayerSaveManager.RequestAutoSave("BuyFishingReel");
        message = GameLocalization.Tf("Equipped {0}!", "อัปเกรดเป็น {0} แล้ว!", GameLocalization.T(spec.nameEn, spec.nameTh));
        return true;
    }

    public static bool TryBuyBaitPack(string baitId, out string message)
    {
        var spec = FishingCatalog.GetBait(baitId);
        if (spec == null)
        {
            message = GameLocalization.T("Unknown bait.", "ไม่พบเหยื่อนี้");
            return false;
        }
        var combat = PlayerCombat.Local;
        if (combat == null || !combat.IsSpawned)
        {
            message = GameLocalization.T("Player not ready.", "ตัวละครยังไม่พร้อม");
            return false;
        }
        if (combat.NetworkGold < spec.buyCostPer5)
        {
            message = GameLocalization.Tf("Need {0:N0} G (have {1:N0} G).", "เงินไม่พอ ต้องใช้ {0:N0} G (มี {1:N0} G)", spec.buyCostPer5, combat.NetworkGold);
            return false;
        }
        int curBait = GetBaitCount(spec.baitId);
        if (curBait >= 999)
        {
            message = GameLocalization.T("Bait pouch is full (Max 999)!", "คลังเหยื่อชนิดนี้เต็มแล้ว (สูงสุด 999 ชิ้น)");
            return false;
        }

        if (!combat.TrySpendGold(spec.buyCostPer5))
        {
            message = GameLocalization.T("Gold payment failed.", "หักเงินไม่สำเร็จ");
            return false;
        }
        s_baits[spec.baitId] = Mathf.Clamp(curBait + 5, 1, 999);
        EquippedBaitId = spec.baitId;
        Changed?.Invoke();
        PlayerSaveManager.RequestAutoSave("BuyFishingBait");
        message = GameLocalization.Tf("Bought +5 {0}!", "ซื้อ {0} +5 ชิ้นแล้ว!", GameLocalization.T(spec.nameEn, spec.nameTh));
        return true;
    }

    // ------------------------------------------------------------------ Save / Restore

    public static void ExportSaveData(PlayerSaveData data)
    {
        if (data == null) return;
        data.fishingRodTier = OwnedRodTier;
        data.fishingEquippedRodTier = s_equippedRodTier;
        data.fishingReelTier = OwnedReelTier;
        data.fishingEquippedBaitId = EquippedBaitId ?? string.Empty;
        data.fishingMilestonesMask = ClaimedMilestonesMask;
        data.fishingBountiesCompleted = BountiesCompleted;
        data.fishingCatchStreak = CatchStreak;
        data.fishingBestCatchStreak = BestCatchStreak;

        data.fishingBaits ??= new List<SavedFishingBaitCount>();
        data.fishingBaits.Clear();
        foreach (var kv in s_baits)
        {
            if (!string.IsNullOrEmpty(kv.Key) && kv.Value > 0)
                data.fishingBaits.Add(new SavedFishingBaitCount { baitId = kv.Key, count = kv.Value });
        }

        data.fishingBag ??= new List<CaughtFishRecord>();
        data.fishingBag.Clear();
        for (int i = 0; i < s_fishBag.Count; i++)
        {
            if (s_fishBag[i] != null) data.fishingBag.Add(s_fishBag[i]);
        }

        data.fishingPedia ??= new List<FishpediaEntryData>();
        data.fishingPedia.Clear();
        foreach (var kv in s_pedia)
        {
            if (kv.Value != null) data.fishingPedia.Add(kv.Value);
        }

        data.fishingEquippedRodVfxId = EquippedRodVfxId ?? string.Empty;
        data.fishingGachaTickets = GachaTickets;
        data.fishingGachaPullCount = GachaPullCount;
        data.fishingGachaEpicPity = GachaEpicPity;
        data.fishingGachaLegendPity = GachaLegendPity;
        data.fishingVfxMilestonesMask = ClaimedVfxMilestonesMask;
        data.fishingOwnedRodVfxIds ??= new List<string>();
        data.fishingOwnedRodVfxIds.Clear();
        foreach (var vfx in s_ownedRodVfx)
        {
            if (!string.IsNullOrEmpty(vfx))
                data.fishingOwnedRodVfxIds.Add(vfx);
        }
        data.fishingOwnedRodVfxIds.Sort(StringComparer.Ordinal);
    }

    public static void GetActiveVfxBonuses(
        out float waitReduction,
        out float fishCalmBonus,
        out float sellGoldBonusPct,
        out float rareFishLuckBonus,
        out float combatDropMultiplier)
    {
        FishingRodVfxSpec spec = !string.IsNullOrEmpty(EquippedRodVfxId) ? FishingRodVfxCatalog.Get(EquippedRodVfxId) : null;
        if (spec == null)
        {
            waitReduction = 0f;
            fishCalmBonus = 0f;
            sellGoldBonusPct = 0f;
            rareFishLuckBonus = 0f;
            combatDropMultiplier = 1f;
            return;
        }
        waitReduction = Mathf.Clamp(spec.waitReductionBonus, 0f, 0.20f);
        fishCalmBonus = Mathf.Clamp(spec.fishCalmBonus, 0f, 0.20f);
        sellGoldBonusPct = Mathf.Clamp(spec.sellGoldBonusPct, 0f, 0.30f);
        rareFishLuckBonus = Mathf.Clamp(spec.rareFishLuckBonus, 0f, 0.25f);
        combatDropMultiplier = Mathf.Clamp(spec.combatDropMultiplier, 1f, 3.5f);
    }

    public static bool IsVfxMilestoneClaimed(int index)
        => index >= 0 && index < 30 && (ClaimedVfxMilestonesMask & (1 << index)) != 0;

    public static int GetNextClaimableVfxMilestoneIndex()
    {
        int owned = OwnedRodVfxCount;
        for (int i = 0; i < FishingRodVfxCatalog.CollectionMilestones.Length; i++)
        {
            if (!IsVfxMilestoneClaimed(i) && owned >= FishingRodVfxCatalog.CollectionMilestones[i].requiredUnlocked)
                return i;
        }
        return -1;
    }

    public static bool TryClaimVfxMilestone(int index, out string message)
    {
        if (index < 0 || index >= FishingRodVfxCatalog.CollectionMilestones.Length)
        {
            message = GameLocalization.T("Invalid milestone.", "รางวัลสะสมไม่ถูกต้อง");
            return false;
        }
        if (IsVfxMilestoneClaimed(index))
        {
            message = GameLocalization.T("Already claimed!", "รับรางวัลนี้ไปแล้ว");
            return false;
        }
        var ms = FishingRodVfxCatalog.CollectionMilestones[index];
        if (OwnedRodVfxCount < ms.requiredUnlocked)
        {
            message = GameLocalization.Tf("Need {0} VFX unlocked first!", "ต้องสะสมเอฟเฟคให้ครบ {0} แบบก่อน!", ms.requiredUnlocked);
            return false;
        }
        var combat = PlayerCombat.Local;
        var inv = InventoryManager.Local;
        if (combat == null || !combat.IsSpawned || inv == null || !inv.IsActivated)
        {
            message = GameLocalization.T("Join game world first!", "เข้าเล่นในฉากก่อนรับรางวัล");
            return false;
        }
        ClaimedVfxMilestonesMask |= (1 << index);
        inv.AddGold(ms.rewardGold);
        GachaTickets = Mathf.Clamp(GachaTickets + ms.rewardTickets, 0, 9999);
        Changed?.Invoke();
        PlayerSaveManager.RequestAutoSave("ClaimVfxMilestone");
        message = GameLocalization.Tf("Milestone Reward: +{0:N0} G & +{1} Gacha Tickets!", "รางวัลสะสมเอฟเฟค: +{0:N0} G และ +{1} ตั๋วกาชา!", ms.rewardGold, ms.rewardTickets);
        return true;
    }

    public static void GrantGachaTickets(int count, bool notify = true)
    {
        if (count <= 0) return;
        GachaTickets = Mathf.Clamp(GachaTickets + count, 0, 9999);
        if (notify) Changed?.Invoke();
        PlayerSaveManager.RequestAutoSave("FishingGachaTicket");
    }

    public static bool TrySelectRodVfx(string vfxId, out string message)
    {
        if (string.IsNullOrEmpty(vfxId))
        {
            EquippedRodVfxId = string.Empty;
            Changed?.Invoke();
            PlayerSaveManager.RequestAutoSave("SelectRodVfx");
            message = GameLocalization.T("Switched to classic Tier rod aura.", "เปลี่ยนเป็นออร่ามาตรฐานประจำระดับเบ็ดแล้ว");
            return true;
        }
        FishingRodVfxSpec spec = FishingRodVfxCatalog.Get(vfxId);
        if (spec == null || !HasRodVfx(spec.vfxId))
        {
            message = GameLocalization.T("You haven't unlocked this rod effect yet!", "ยังไม่ได้ปลดล็อกเอฟเฟคนี้จากตู้กาชาปอง!");
            return false;
        }
        EquippedRodVfxId = spec.vfxId;
        Changed?.Invoke();
        PlayerSaveManager.RequestAutoSave("SelectRodVfx");
        message = GameLocalization.Tf("Equipped Rod VFX: {0}!", "สวมใส่เอฟเฟคคันเบ็ด: {0} แล้ว!", GameLocalization.T(spec.nameEn, spec.nameTh));
        return true;
    }

    public static int GetGachaPullGoldCost(int pullCount, out int ticketsUsed)
    {
        int n = pullCount >= 10 ? 10 : 1;
        ticketsUsed = Mathf.Min(Mathf.Max(0, GachaTickets), n);
        int remaining = n - ticketsUsed;
        if (remaining <= 0) return 0;
        if (n == 1) return FishingRodVfxCatalog.PullCostGoldSingle;
        if (ticketsUsed == 0) return FishingRodVfxCatalog.PullCostGoldTen;
        return remaining * (FishingRodVfxCatalog.PullCostGoldTen / 10);
    }

    public static bool TryRollGachapon(int pullCount, out List<RodVfxRollOutcome> outcomes, out string message, System.Random rngOverride = null)
    {
        int n = pullCount >= 10 ? 10 : 1;
        outcomes = new List<RodVfxRollOutcome>(n);
        int goldCost = GetGachaPullGoldCost(n, out int ticketsToSpend);

        PlayerCombat combat = PlayerCombat.Local;
        InventoryManager inv = InventoryManager.Local;
        if (goldCost > 0)
        {
            if (combat == null || !combat.IsSpawned || inv == null || !inv.IsActivated)
            {
                message = GameLocalization.T("Join/Spawn in world before spinning with Gold!", "กรุณาเข้าเล่นในฉากก่อนสุ่มด้วยเงิน Gold");
                return false;
            }
            if (combat.NetworkGold < goldCost)
            {
                message = GameLocalization.Tf("Need {0:N0} Gold (or Gacha Tickets)!", "ต้องใช้ {0:N0} G (หรือตั๋วกาชา)!", goldCost);
                return false;
            }
            if (!combat.TrySpendGold(goldCost))
            {
                message = GameLocalization.T("Gold payment failed.", "หักเงินไม่สำเร็จ");
                return false;
            }
        }

        if (ticketsToSpend > 0)
            GachaTickets = Mathf.Max(0, GachaTickets - ticketsToSpend);

        System.Random rng = rngOverride ?? new System.Random();
        int totalRefundGold = 0;
        string bestUnlockedId = null;
        int bestTier = -1;

        for (int i = 0; i < n; i++)
        {
            bool usedTkt = i < ticketsToSpend;
            FishingRodVfxSpec rolled = FishingRodVfxCatalog.RollSingle(
                rng, GachaEpicPity, GachaLegendPity, id => s_ownedRodVfx.Contains(id), out bool hitPity);

            GachaPullCount = Mathf.Clamp(GachaPullCount + 1, 0, 999999);
            if (rolled.recommendedTier >= 3)
            {
                GachaLegendPity = 0;
                GachaEpicPity = 0;
            }
            else if (rolled.recommendedTier >= 2)
            {
                GachaEpicPity = 0;
                GachaLegendPity++;
            }
            else
            {
                GachaEpicPity++;
                GachaLegendPity++;
            }

            bool isDup = !s_ownedRodVfx.Add(rolled.vfxId);
            int refund = 0;
            if (isDup)
            {
                refund = FishingRodVfxCatalog.GetDuplicateRefundGold(rolled.recommendedTier);
                totalRefundGold += refund;
            }
            else if (rolled.recommendedTier >= bestTier)
            {
                bestTier = rolled.recommendedTier;
                bestUnlockedId = rolled.vfxId;
            }

            outcomes.Add(new RodVfxRollOutcome(rolled, isDup, refund, usedTkt, hitPity));
        }

        if (totalRefundGold > 0 && inv != null && combat != null && combat.IsSpawned)
            inv.AddGold(totalRefundGold);

        if (string.IsNullOrEmpty(EquippedRodVfxId) && !string.IsNullOrEmpty(bestUnlockedId))
            EquippedRodVfxId = bestUnlockedId;

        Changed?.Invoke();
        PlayerSaveManager.RequestAutoSave("FishingGachaPull");

        FishingRodVfxSpec highlight = outcomes[0].Spec;
        for (int i = 1; i < outcomes.Count; i++)
        {
            if (outcomes[i].Spec.recommendedTier > highlight.recommendedTier ||
                (!outcomes[i].IsDuplicate && outcomes[i].Spec.recommendedTier == highlight.recommendedTier))
                highlight = outcomes[i].Spec;
        }
        string hlName = GameLocalization.T(highlight.nameEn, highlight.nameTh);
        message = n == 1
            ? (outcomes[0].IsDuplicate
                ? GameLocalization.Tf("Salt Duplicate: {0} (+{1} G)", "สุ่มได้ซ้ำ (เกลือ): {0} (รับเงินคืน +{1} G)", hlName, totalRefundGold)
                : GameLocalization.Tf("★ UNLOCKED: {0} ({1})!", "★ ปลดล็อกเอฟเฟคใหม่: {0} ({1})!", hlName, FishingRodVfxCatalog.GetTierDisplayName(highlight.recommendedTier)))
            : GameLocalization.Tf("x10 Gacha! Highlight: {0} (T{1}){2}", "เปิดกาชา x10! เด่นสุด: {0} (T{1}){2}",
                hlName, highlight.recommendedTier + 1,
                totalRefundGold > 0 ? GameLocalization.Tf(" • Salt +{0} G", " • เงินคืนซ้ำ +{0} G", totalRefundGold) : "");
        return true;
    }

    public static void RestoreSaveData(PlayerSaveData data, bool strictSanitize = false)
    {
        ResetToDefaults(notify: false);
        if (data == null)
        {
            Changed?.Invoke();
            return;
        }

        if (strictSanitize)
        {
            Debug.LogWarning("[FishingInventoryState] Strict sanitization applied due to save integrity mismatch.");
            if (data.schemaVersion >= 5 && data.fishingRodTier >= 0)
                OwnedRodTier = 0;
            bool duringSaveRestore = PlayerSaveManager.Instance != null && PlayerSaveManager.Instance.IsRestoring;
            if (!duringSaveRestore && HasRod && InventoryManager.Local != null && InventoryManager.Local.IsActivated)
                InventoryManager.Local.GrantFishingRodToBagAndHotbar(FishingCatalog.GetRod(OwnedRodTier).rodId);
            Changed?.Invoke();
            return;
        }

        if (data.schemaVersion >= 5)
        {
            OwnedRodTier = Mathf.Clamp(data.fishingRodTier, -1, FishingCatalog.Rods.Length - 1);
            s_equippedRodTier = HasRod
                ? Mathf.Clamp(data.fishingEquippedRodTier >= 0 ? data.fishingEquippedRodTier : OwnedRodTier, 0, OwnedRodTier)
                : -1;
            OwnedReelTier = HasRod ? Mathf.Clamp(data.fishingReelTier, 0, FishingCatalog.Reels.Length - 1) : 0;
            CatchStreak = Mathf.Clamp(data.fishingCatchStreak, 0, 99);
            BestCatchStreak = Mathf.Clamp(Mathf.Max(CatchStreak, data.fishingBestCatchStreak), 0, 99);
            int validMilestoneMask = (1 << FishingCatalog.Milestones.Length) - 1;
            ClaimedMilestonesMask = data.fishingMilestonesMask & validMilestoneMask;
            BountiesCompleted = Mathf.Clamp(data.fishingBountiesCompleted, 0, 99999);

            if (data.fishingBaits != null)
            {
                for (int i = 0; i < data.fishingBaits.Count; i++)
                {
                    var b = data.fishingBaits[i];
                    if (b == null || string.IsNullOrEmpty(b.baitId) || b.count <= 0) continue;
                    if (FishingCatalog.GetBait(b.baitId) == null) continue;
                    s_baits[b.baitId] = Mathf.Clamp(b.count, 1, 999);
                }
            }

            if (!string.IsNullOrEmpty(data.fishingEquippedBaitId) &&
                FishingCatalog.GetBait(data.fishingEquippedBaitId) != null &&
                GetBaitCount(data.fishingEquippedBaitId) > 0)
            {
                EquippedBaitId = data.fishingEquippedBaitId;
            }
            else
            {
                EquippedBaitId = string.Empty;
            }

            if (data.fishingBag != null)
            {
                for (int i = 0; i < data.fishingBag.Count && s_fishBag.Count < MaxFishBagCapacity; i++)
                {
                    var rec = data.fishingBag[i];
                    if (rec == null || string.IsNullOrEmpty(rec.fishId)) continue;
                    var def = FishingCatalog.GetFish(rec.fishId);
                    if (def == null) continue;

                    float clampedW = Mathf.Clamp(rec.weightKg, def.minWeightKg, def.maxWeightKg);
                    int maxLegalGold = Mathf.Max(10, Mathf.RoundToInt((def.basePriceGold + def.maxWeightKg * def.pricePerKgGold) * 2.05f));
                    int fallbackGold = Mathf.Max(5, Mathf.RoundToInt(def.basePriceGold + clampedW * def.pricePerKgGold));

                    s_fishBag.Add(new CaughtFishRecord
                    {
                        fishId = def.fishId,
                        weightKg = clampedW,
                        sellGold = Mathf.Clamp(rec.sellGold <= 0 ? fallbackGold : rec.sellGold, 5, maxLegalGold),
                        zoneKind = Mathf.Clamp(rec.zoneKind, 0, 3),
                        isPersonalBest = rec.isPersonalBest,
                        isFavorite = rec.isFavorite,
                        caughtAtUnix = rec.caughtAtUnix
                    });
                }
            }

            if (data.fishingPedia != null)
            {
                for (int i = 0; i < data.fishingPedia.Count; i++)
                {
                    var p = data.fishingPedia[i];
                    if (p == null || string.IsNullOrEmpty(p.fishId) || p.caughtCount <= 0) continue;
                    var def = FishingCatalog.GetFish(p.fishId);
                    if (def == null) continue;

                    s_pedia[def.fishId] = new FishpediaEntryData
                    {
                        fishId = def.fishId,
                        caughtCount = Mathf.Clamp(p.caughtCount, 1, 999999),
                        bestWeightKg = Mathf.Clamp(p.bestWeightKg, 0f, def.maxWeightKg)
                    };
                }
            }
            RecomputeCollectionMasteries();
        }

        if (data.schemaVersion >= 7)
        {
            GachaTickets = Mathf.Clamp(data.fishingGachaTickets, 0, 9999);
            GachaPullCount = Mathf.Clamp(data.fishingGachaPullCount, 0, 999999);
            GachaEpicPity = Mathf.Clamp(data.fishingGachaEpicPity, 0, FishingRodVfxCatalog.EpicPlusPityThreshold);
            GachaLegendPity = Mathf.Clamp(data.fishingGachaLegendPity, 0, FishingRodVfxCatalog.LegendaryPityThreshold);

            if (data.fishingOwnedRodVfxIds != null)
            {
                for (int i = 0; i < data.fishingOwnedRodVfxIds.Count; i++)
                {
                    string vid = data.fishingOwnedRodVfxIds[i];
                    if (!string.IsNullOrEmpty(vid) && FishingRodVfxCatalog.Get(vid) != null)
                        s_ownedRodVfx.Add(vid);
                }
            }

            if (!string.IsNullOrEmpty(data.fishingEquippedRodVfxId) && HasRodVfx(data.fishingEquippedRodVfxId))
                EquippedRodVfxId = data.fishingEquippedRodVfxId;
            else
                EquippedRodVfxId = string.Empty;
        }
        if (data.schemaVersion >= 8)
        {
            int validVfxMs = (1 << FishingRodVfxCatalog.CollectionMilestones.Length) - 1;
            ClaimedVfxMilestonesMask = data.fishingVfxMilestonesMask & validVfxMs;
        }
        bool restoringSave = PlayerSaveManager.Instance != null && PlayerSaveManager.Instance.IsRestoring;
        if (!restoringSave && HasRod && InventoryManager.Local != null && InventoryManager.Local.IsActivated)
            InventoryManager.Local.GrantFishingRodToBagAndHotbar(FishingCatalog.GetRod(EquippedRodTier).rodId);

        Changed?.Invoke();
    }
}
