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

    public static bool HasRod => OwnedRodTier >= 0;
    private static int s_equippedRodTier = -1;
    public static int EquippedRodTier => HasRod ? Mathf.Clamp(s_equippedRodTier >= 0 ? s_equippedRodTier : OwnedRodTier, 0, OwnedRodTier) : 0;
    public static int EquippedReelTier => Mathf.Clamp(OwnedReelTier, 0, FishingCatalog.Reels.Length - 1);
    public static IReadOnlyList<CaughtFishRecord> FishBag => s_fishBag;
    public static int FishBagCount => s_fishBag.Count;
    public static int DiscoveredSpeciesCount => s_pedia.Count;

    public static void SetEquippedRodTier(int tier)
    {
        if (!HasRod) return;
        s_equippedRodTier = Mathf.Clamp(tier, 0, OwnedRodTier);
        if (HasRod && InventoryManager.Local != null && InventoryManager.Local.IsActivated)
            InventoryManager.Local.GrantFishingRodToBagAndHotbar(FishingCatalog.GetRod(OwnedRodTier).rodId);

        Changed?.Invoke();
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
        s_baits.Clear();
        s_fishBag.Clear();
        s_pedia.Clear();
        if (notify) Changed?.Invoke();
    }

    public static int GetBaitCount(string baitId)
    {
        if (string.IsNullOrEmpty(baitId)) return 0;
        return s_baits.TryGetValue(baitId, out int c) ? Mathf.Max(0, c) : 0;
    }

    public static void SelectBait(string baitId)
    {
        if (!string.IsNullOrEmpty(baitId) && GetBaitCount(baitId) <= 0)
            return;
        EquippedBaitId = baitId ?? string.Empty;
        if (HasRod && InventoryManager.Local != null && InventoryManager.Local.IsActivated)
            InventoryManager.Local.GrantFishingRodToBagAndHotbar(FishingCatalog.GetRod(OwnedRodTier).rodId);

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
        if (HasRod && InventoryManager.Local != null && InventoryManager.Local.IsActivated)
            InventoryManager.Local.GrantFishingRodToBagAndHotbar(FishingCatalog.GetRod(OwnedRodTier).rodId);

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
            // สลับไปใช้เหยื่อถัดไปอัตโนมัติถ้ายังมีเหลือ หรือเป็นว่าง
            EquippedBaitId = string.Empty;
            foreach (var kv in s_baits)
            {
                if (kv.Value > 0) { EquippedBaitId = kv.Key; break; }
            }
        }
        Changed?.Invoke();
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
        isNewSpecies = false;
        isNewRecord = false;
        bagFull = false;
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
                caughtAtUnix = DateTimeOffset.UtcNow.ToUnixTimeSeconds()
            });
        }
        else
        {
            bagFull = true;
        }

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

    public static bool TrySellFishAt(int index, out string message, out int goldEarned)
    {
        message = string.Empty;
        goldEarned = 0;
        if (index < 0 || index >= s_fishBag.Count)
        {
            message = GameLocalization.T("Invalid fish slot.", "ไม่พบปลาในช่องนี้");
            return false;
        }

        var inv = InventoryManager.Local;
        var combat = PlayerCombat.Local;
        if (inv == null || combat == null || !combat.IsSpawned)
        {
            message = GameLocalization.T("Player inventory not ready.", "กระเป๋าผู้เล่นยังไม่พร้อม");
            return false;
        }

        var rec = s_fishBag[index];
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

        for (int i = 0; i < s_fishBag.Count; i++)
            totalGold += Mathf.Max(1, s_fishBag[i].sellGold);

        soldCount = s_fishBag.Count;
        s_fishBag.Clear();
        inv.AddGold(totalGold);
        Changed?.Invoke();
        PlayerSaveManager.RequestAutoSave("SellAllFish");

        message = GameLocalization.Tf("Sold all {0} fish for +{1:N0} G!", "ขายปลาทั้งหมด {0} ตัว ได้รับ +{1:N0} G!", soldCount, totalGold);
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

        var combat = PlayerCombat.Local;
        if (combat == null || !combat.IsSpawned || combat.IsDead)
        {
            message = GameLocalization.T("Cannot eat fish right now.", "ยังไม่สามารถกินปลาในตอนนี้ได้");
            return false;
        }

        var rec = s_fishBag[index];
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
            s_baits[spec.rewardBaitId] = GetBaitCount(spec.rewardBaitId) + spec.rewardBaitQty;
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
        if (rec == null || bounty == null) return false;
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
        inv.AddGold(bounty.rewardGold);
        combat.AddExperience(bounty.rewardExp);
        if (!string.IsNullOrEmpty(bounty.rewardBaitId) && bounty.rewardBaitQty > 0)
        {
            s_baits[bounty.rewardBaitId] = GetBaitCount(bounty.rewardBaitId) + bounty.rewardBaitQty;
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
        OwnedRodTier = 0;
        s_equippedRodTier = 0;
        s_baits["bait_worm"] = GetBaitCount("bait_worm") + 3;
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
        var spec = FishingCatalog.Rods[tier];
        int cost = tier == 0 ? 50 : spec.buyCostGold;
        var combat = PlayerCombat.Local;
        if (combat == null || !combat.IsSpawned)
        {
            message = GameLocalization.T("Player not ready.", "ตัวละครยังไม่พร้อม");
            return false;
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
        InventoryManager.Local?.GrantFishingRodToBagAndHotbar(spec.rodId, prevRodId);
        Changed?.Invoke();
        PlayerSaveManager.RequestAutoSave("BuyFishingRod");
        message = GameLocalization.Tf("Equipped {0}!", "ซื้อและสวมใส่ {0} แล้ว!", GameLocalization.T(spec.nameEn, spec.nameTh));
        return true;
    }

    public static bool TryBuyReelUpgrade(int tier, out string message)
    {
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
        if (!combat.TrySpendGold(spec.buyCostPer5))
        {
            message = GameLocalization.T("Gold payment failed.", "หักเงินไม่สำเร็จ");
            return false;
        }

        s_baits[spec.baitId] = GetBaitCount(spec.baitId) + 5;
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
        data.fishingReelTier = OwnedReelTier;
        data.fishingEquippedBaitId = EquippedBaitId ?? string.Empty;
        data.fishingMilestonesMask = ClaimedMilestonesMask;
        data.fishingBountiesCompleted = BountiesCompleted;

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
    }

    public static void RestoreSaveData(PlayerSaveData data)
    {
        ResetToDefaults(notify: false);
        if (data == null)
        {
            Changed?.Invoke();
            return;
        }

        if (data.schemaVersion >= 5)
        {
            OwnedRodTier = Mathf.Clamp(data.fishingRodTier, -1, FishingCatalog.Rods.Length - 1);
            OwnedReelTier = Mathf.Clamp(data.fishingReelTier, 0, FishingCatalog.Reels.Length - 1);
            EquippedBaitId = data.fishingEquippedBaitId ?? string.Empty;
            ClaimedMilestonesMask = data.fishingMilestonesMask;
            BountiesCompleted = Mathf.Max(0, data.fishingBountiesCompleted);

            if (data.fishingBaits != null)
            {
                for (int i = 0; i < data.fishingBaits.Count; i++)
                {
                    var b = data.fishingBaits[i];
                    if (b != null && !string.IsNullOrEmpty(b.baitId) && b.count > 0)
                        s_baits[b.baitId] = b.count;
                }
            }

            if (data.fishingBag != null)
            {
                for (int i = 0; i < data.fishingBag.Count && s_fishBag.Count < MaxFishBagCapacity; i++)
                {
                    var rec = data.fishingBag[i];
                    if (rec != null && !string.IsNullOrEmpty(rec.fishId))
                        s_fishBag.Add(rec);
                }
            }

            if (data.fishingPedia != null)
            {
                for (int i = 0; i < data.fishingPedia.Count; i++)
                {
                    var p = data.fishingPedia[i];
                    if (p != null && !string.IsNullOrEmpty(p.fishId))
                        s_pedia[p.fishId] = p;
                }
            }
        }
        if (HasRod && InventoryManager.Local != null && InventoryManager.Local.IsActivated)
            InventoryManager.Local.GrantFishingRodToBagAndHotbar(FishingCatalog.GetRod(OwnedRodTier).rodId);

        Changed?.Invoke();
    }
}
