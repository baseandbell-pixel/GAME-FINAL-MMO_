using System;
using System.Globalization;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

public enum DailyCheckInDayState
{
    LockedFuture = 0,
    ClaimableToday = 1,
    MissedRetroactive = 2,
    Claimed = 3
}

public sealed class DailyCheckInRewardSpec
{
    public int dayNumber; // 1..7
    public string titleEn;
    public string titleTh;
    public int rewardGold;
    public string primaryItemId;
    public string primaryNameEn;
    public string primaryNameTh;
    public int primaryItemQty;
    public string secondaryItemId;
    public string secondaryNameEn;
    public string secondaryNameTh;
    public int secondaryItemQty;
    public bool isGrandPrize;
}

/// <summary>
/// ระบบจัดการกิจกรรมเช็คอินรายวัน 7 วัน (วนรอบอัตโนมัติ):
/// - รีเซ็ตอัตโนมัติเมื่อครบ 7 วัน (วันถัดไปจะเริ่มรอบใหม่ Day 1 วนไปเรื่อยๆ)
/// - รองรับการรับย้อนหลังวันที่พลาดโดยใช้เงิน Gold (2,500 G ต่อวัน)
/// - บันทึกแยกตามบัญชี/โปรไฟล์ผู้เล่น และซิงก์การให้รางวัลเข้ากระเป๋าหลัก + AutoSave
/// </summary>
public static class DailyCheckInManager
{
    public const int TotalDays = 7;
    public const int RetroactiveClaimCostGold = 2500;
    public const int FullCycleMask = (1 << TotalDays) - 1; // 0x7F

    public const int NewbieGiftGold = 3000;
    public const string NewbieHealthPotionId = "health_potion";
    public const int NewbieHealthPotionQty = 10;
    public const string NewbieStaminaElixirId = "stamina_elixir";
    public const int NewbieStaminaElixirQty = 10;

    public static event Action StateChanged;

    public static readonly DailyCheckInRewardSpec[] Rewards =
    {
        new DailyCheckInRewardSpec
        {
            dayNumber = 1,
            titleEn = "Day 1", titleTh = "วันที่ 1",
            rewardGold = 1500,
            primaryItemId = "health_potion",
            primaryNameEn = "Healing Potion", primaryNameTh = "ยาฟื้นพลัง",
            primaryItemQty = 3
        },
        new DailyCheckInRewardSpec
        {
            dayNumber = 2,
            titleEn = "Day 2", titleTh = "วันที่ 2",
            rewardGold = 1500,
            primaryItemId = "stamina_elixir",
            primaryNameEn = "Stamina Elixir", primaryNameTh = "ยาฟื้นสเตมิน่า",
            primaryItemQty = 4
        },
        new DailyCheckInRewardSpec
        {
            dayNumber = 3,
            titleEn = "Day 3", titleTh = "วันที่ 3",
            rewardGold = 3000,
            primaryItemId = "health_potion",
            primaryNameEn = "Healing Potion", primaryNameTh = "ยาฟื้นพลัง",
            primaryItemQty = 5
        },
        new DailyCheckInRewardSpec
        {
            dayNumber = 4,
            titleEn = "Day 4", titleTh = "วันที่ 4",
            rewardGold = 2500,
            primaryItemId = "reinforced_greatsword_oil",
            primaryNameEn = "Weapon Oil", primaryNameTh = "น้ำมันลับอาวุธ",
            primaryItemQty = 2,
            secondaryItemId = "stamina_elixir",
            secondaryNameEn = "Stamina Elixir", secondaryNameTh = "ยาฟื้นสเตมิน่า",
            secondaryItemQty = 4
        },
        new DailyCheckInRewardSpec
        {
            dayNumber = 5,
            titleEn = "Day 5", titleTh = "วันที่ 5",
            rewardGold = 5000,
            primaryItemId = "forge_catalyst",
            primaryNameEn = "Forge Catalyst", primaryNameTh = "หินเร่งตีบวก",
            primaryItemQty = 2
        },
        new DailyCheckInRewardSpec
        {
            dayNumber = 6,
            titleEn = "Day 6", titleTh = "วันที่ 6",
            rewardGold = 4000,
            primaryItemId = "dragonfire_elixir",
            primaryNameEn = "Dragonfire Elixir", primaryNameTh = "ยาเพลิงมังกร",
            primaryItemQty = 2,
            secondaryItemId = "health_potion",
            secondaryNameEn = "Healing Potion", secondaryNameTh = "ยาฟื้นพลัง",
            secondaryItemQty = 6
        },
        new DailyCheckInRewardSpec
        {
            dayNumber = 7,
            titleEn = "DAY 7 GRAND", titleTh = "วันที่ 7 รางวัลใหญ่",
            rewardGold = 10000,
            primaryItemId = "sovereign_forge_catalyst",
            primaryNameEn = "Sovereign Catalyst", primaryNameTh = "หินตีบวกระดับราชา",
            primaryItemQty = 2,
            secondaryItemId = "forge_catalyst",
            secondaryNameEn = "Forge Catalyst", secondaryNameTh = "หินเร่งตีบวก",
            secondaryItemQty = 5,
            isGrandPrize = true
        }
    };

    private static string s_loadedKey = string.Empty;
    private static DateTime s_cycleStartDate;
    private static int s_claimedMask;
    private static string s_lastClaimDateStr = string.Empty;
    private static string s_lastAutoPopupDateStr = string.Empty;
    private static int s_completedCycles;
    private static bool s_newbieGiftClaimed;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        s_loadedKey = string.Empty;
        s_claimedMask = 0;
        s_lastClaimDateStr = string.Empty;
        s_lastAutoPopupDateStr = string.Empty;
        s_completedCycles = 0;
        s_newbieGiftClaimed = false;
        StateChanged = null;
    }

    public static DateTime GetCurrentDate()
    {
        if (!string.IsNullOrEmpty(PlayerSaveManager.CloudServerUtcDate) &&
            DateTime.TryParseExact(PlayerSaveManager.CloudServerUtcDate, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTime serverDate))
        {
            return serverDate.Date;
        }
        return DateTime.UtcNow.Date;
    }

    public static string GetCurrentDateString() => GetCurrentDate().ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    private static string PrefPrefix(string key) => $"KOT_DailyCheckIn_{key}_";

    public static void EnsureLoaded()
    {
        string activeKey = PlayerSaveManager.ResolveActivePlayerKey();
        if (string.IsNullOrEmpty(activeKey)) activeKey = "LocalSandboxPlayer";

        DateTime today = GetCurrentDate();
        if (!string.Equals(s_loadedKey, activeKey, StringComparison.Ordinal))
        {
            s_loadedKey = activeKey;
            string p = PrefPrefix(activeKey);
            string startRaw = PlayerPrefs.GetString(p + "Start", string.Empty);
            if (!DateTime.TryParseExact(startRaw, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out s_cycleStartDate))
            {
                s_cycleStartDate = today;
                s_claimedMask = 0;
                s_lastClaimDateStr = string.Empty;
                s_lastAutoPopupDateStr = string.Empty;
                s_completedCycles = PlayerPrefs.GetInt(p + "Cycles", 0);
                s_newbieGiftClaimed = PlayerPrefs.GetInt(p + "NewbieClaimed", 0) == 1;
                SavePrefs();
            }
            else
            {
                s_claimedMask = PlayerPrefs.GetInt(p + "Mask", 0) & FullCycleMask;
                s_lastClaimDateStr = PlayerPrefs.GetString(p + "LastClaim", string.Empty);
                s_lastAutoPopupDateStr = PlayerPrefs.GetString(p + "LastPop", string.Empty);
                s_completedCycles = Mathf.Max(0, PlayerPrefs.GetInt(p + "Cycles", 0));
                s_newbieGiftClaimed = PlayerPrefs.GetInt(p + "NewbieClaimed", 0) == 1;
            }
        }

        EvaluateAutoReset(today);
    }

    private static void EvaluateAutoReset(DateTime today)
    {
        int daysElapsed = (today - s_cycleStartDate.Date).Days;
        string todayStr = today.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

        bool passedCycle = daysElapsed < 0 || daysElapsed >= TotalDays;
        bool finishedAllAndNewDay = (s_claimedMask & FullCycleMask) == FullCycleMask &&
                                    !string.Equals(s_lastClaimDateStr, todayStr, StringComparison.Ordinal);

        if (passedCycle || finishedAllAndNewDay)
        {
            if ((s_claimedMask & FullCycleMask) == FullCycleMask)
                s_completedCycles++;
            s_cycleStartDate = today;
            s_claimedMask = 0;
            SavePrefs();
        }
    }

    private static void SavePrefs()
    {
        if (string.IsNullOrEmpty(s_loadedKey)) return;
        string p = PrefPrefix(s_loadedKey);
        PlayerPrefs.SetString(p + "Start", s_cycleStartDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
        PlayerPrefs.SetInt(p + "Mask", s_claimedMask);
        PlayerPrefs.SetString(p + "LastClaim", s_lastClaimDateStr ?? string.Empty);
        PlayerPrefs.SetString(p + "LastPop", s_lastAutoPopupDateStr ?? string.Empty);
        PlayerPrefs.SetInt(p + "Cycles", s_completedCycles);
        PlayerPrefs.SetInt(p + "NewbieClaimed", s_newbieGiftClaimed ? 1 : 0);
        PlayerPrefs.Save();
    }

    public static void ClearPrefsForSaveKey(string saveKey)
    {
        if (string.IsNullOrEmpty(saveKey)) return;
        string p = PrefPrefix(saveKey);
        PlayerPrefs.DeleteKey(p + "Start");
        PlayerPrefs.DeleteKey(p + "Mask");
        PlayerPrefs.DeleteKey(p + "LastClaim");
        PlayerPrefs.DeleteKey(p + "LastPop");
        PlayerPrefs.DeleteKey(p + "Cycles");
        PlayerPrefs.DeleteKey(p + "NewbieClaimed");
        PlayerPrefs.Save();
        if (string.Equals(s_loadedKey, saveKey, StringComparison.Ordinal))
        {
            s_loadedKey = string.Empty;
            s_claimedMask = 0;
            s_lastClaimDateStr = string.Empty;
            s_lastAutoPopupDateStr = string.Empty;
            s_completedCycles = 0;
            s_newbieGiftClaimed = false;
        }
    }

    public static void ExportSaveData(PlayerSaveData data)
    {
        if (data == null) return;
        EnsureLoaded();
        data.newbieGiftClaimed = s_newbieGiftClaimed;
        data.dailyCheckInStartDate = s_cycleStartDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        data.dailyCheckInMask = s_claimedMask;
        data.dailyCheckInLastClaimDate = s_lastClaimDateStr ?? string.Empty;
        data.dailyCheckInCycles = s_completedCycles;
    }

    public static void ResetForFreshCharacter()
    {
        s_loadedKey = PlayerSaveManager.ResolveActivePlayerKey();
        s_cycleStartDate = GetCurrentDate();
        s_claimedMask = 0;
        s_lastClaimDateStr = string.Empty;
        s_lastAutoPopupDateStr = string.Empty;
        s_completedCycles = 0;
        s_newbieGiftClaimed = false;
        SavePrefs();
        StateChanged?.Invoke();
    }

    public static void RestoreSaveData(PlayerSaveData data)
    {
        if (data == null) return;
        // ใช้ข้อมูลจากไฟล์เซฟตัวละคร (JSON / Cloud Save) เป็นแหล่งข้อมูลหลักเสมอ
        // ป้องกัน PlayerPrefs ค้างจากบัญชีอื่น/โหมด Guest/บิลด์เก่าทำให้ขึ้นว่า "รับแล้ว" ทั้งที่ผู้เล่นยังไม่เคยกดรับ!
        s_loadedKey = PlayerSaveManager.ResolveActivePlayerKey();
        if (string.IsNullOrEmpty(s_loadedKey)) s_loadedKey = "LocalSandboxPlayer";

        DateTime today = GetCurrentDate();
        s_newbieGiftClaimed = data.newbieGiftClaimed;
        s_completedCycles = Mathf.Max(0, data.dailyCheckInCycles);

        if (!string.IsNullOrEmpty(data.dailyCheckInStartDate) &&
            DateTime.TryParseExact(data.dailyCheckInStartDate, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTime savedStart))
        {
            s_cycleStartDate = savedStart.Date;
            s_claimedMask = data.dailyCheckInMask & FullCycleMask;
            s_lastClaimDateStr = data.dailyCheckInLastClaimDate ?? string.Empty;
        }
        else
        {
            s_cycleStartDate = today;
            s_claimedMask = 0;
            s_lastClaimDateStr = string.Empty;
        }

        EvaluateAutoReset(today);
        SavePrefs();
        StateChanged?.Invoke();
    }

    public static int CurrentCycleDay
    {
        get
        {
            EnsureLoaded();
            int diff = (GetCurrentDate() - s_cycleStartDate.Date).Days;
            return Mathf.Clamp(diff + 1, 1, TotalDays);
        }
    }

    public static int CycleNumber
    {
        get
        {
            EnsureLoaded();
            return s_completedCycles + 1;
        }
    }

    public static int ClaimedCount
    {
        get
        {
            EnsureLoaded();
            int c = 0;
            for (int i = 0; i < TotalDays; i++)
                if ((s_claimedMask & (1 << i)) != 0) c++;
            return c;
        }
    }

    public static DailyCheckInDayState GetDayState(int dayIndex0to6)
    {
        EnsureLoaded();
        if (dayIndex0to6 < 0 || dayIndex0to6 >= TotalDays) return DailyCheckInDayState.LockedFuture;
        if ((s_claimedMask & (1 << dayIndex0to6)) != 0) return DailyCheckInDayState.Claimed;

        int dayNum = dayIndex0to6 + 1;
        int curDay = CurrentCycleDay;
        if (dayNum == curDay) return DailyCheckInDayState.ClaimableToday;
        if (dayNum < curDay) return DailyCheckInDayState.MissedRetroactive;
        return DailyCheckInDayState.LockedFuture;
    }

    public static bool HasClaimedToday => GetDayState(CurrentCycleDay - 1) == DailyCheckInDayState.Claimed;

    public static bool HasClaimedNewbieGift
    {
        get
        {
            EnsureLoaded();
            return s_newbieGiftClaimed;
        }
    }

    public static bool HasUnclaimedTodayOrMissed
    {
        get
        {
            EnsureLoaded();
            return !HasClaimedToday;
        }
    }

    public static bool HasAnyUnclaimedEventReward
    {
        get
        {
            EnsureLoaded();
            return !HasClaimedToday || !s_newbieGiftClaimed;
        }
    }

    public static bool TryClaimNewbieGift(out string message)
    {
        EnsureLoaded();
        if (s_newbieGiftClaimed)
        {
            message = GameLocalization.T("Newbie Starter Pack already claimed!", "รับของขวัญผู้เล่นใหม่ไปแล้ว!");
            return false;
        }

        PlayerCombat combat = PlayerCombat.Local;
        InventoryManager inv = InventoryManager.Local;
        if (combat == null || !combat.IsSpawned || inv == null || !inv.IsActivated)
        {
            message = GameLocalization.T("Character is not ready yet.", "ตัวละครยังไม่พร้อมรับรางวัล");
            return false;
        }

        int neededSlots = 0;
        ItemData hpItem = ItemRegistry.Get(NewbieHealthPotionId);
        if (hpItem != null && !CanFitIntoExistingStacks(inv, hpItem, NewbieHealthPotionQty))
            neededSlots++;
        ItemData staItem = ItemRegistry.Get(NewbieStaminaElixirId);
        if (staItem != null && !CanFitIntoExistingStacks(inv, staItem, NewbieStaminaElixirQty))
            neededSlots++;

        if (inv.FreeBagSlotCount < neededSlots)
        {
            message = GameLocalization.T(
                "Main bag is full! Free at least 2 slots before claiming.",
                "กระเป๋าหลักเต็ม! กรุณาเคลียร์ช่องว่างอย่างน้อย 2 ช่องก่อนกดรับ");
            return false;
        }

        inv.AddGold(NewbieGiftGold);
        GrantRewardItem(inv, NewbieHealthPotionId, NewbieHealthPotionQty);
        GrantRewardItem(inv, NewbieStaminaElixirId, NewbieStaminaElixirQty);

        s_newbieGiftClaimed = true;
        SavePrefs();
        PlayerSaveManager.RequestAutoSave("NewbieStarterGift");
        StateChanged?.Invoke();

        message = GameLocalization.T(
            "Starter Gift claimed: +3,000 G, Healing Potion x10, Stamina Elixir x10!",
            "รับของขวัญผู้เล่นใหม่สำเร็จ: +3,000 G, ยาฟื้นพลัง x10, ยาฟื้นสเตมิน่า x10!");
        return true;
    }

    public static bool ShouldAutoPopupToday()
    {
        EnsureLoaded();
        if (HasClaimedToday) return false;
        string todayStr = GetCurrentDateString();
        return !string.Equals(s_lastAutoPopupDateStr, todayStr, StringComparison.Ordinal);
    }

    public static void MarkAutoPoppedToday()
    {
        EnsureLoaded();
        s_lastAutoPopupDateStr = GetCurrentDateString();
        SavePrefs();
    }

    public static bool TryClaimDay(int dayIndex0to6, out string message)
    {
        EnsureLoaded();
        if (dayIndex0to6 < 0 || dayIndex0to6 >= TotalDays)
        {
            message = GameLocalization.T("Invalid day.", "วันที่ไม่ถูกต้อง");
            return false;
        }

        DailyCheckInDayState st = GetDayState(dayIndex0to6);
        if (st == DailyCheckInDayState.Claimed)
        {
            message = GameLocalization.T("Already claimed!", "รับรางวัลวันนี้ไปแล้ว!");
            return false;
        }
        if (st == DailyCheckInDayState.LockedFuture)
        {
            message = GameLocalization.Tf("Come back on Day {0}!", "กลับมาเปิดรับได้ในวันที่ {0}!", dayIndex0to6 + 1);
            return false;
        }

        PlayerCombat combat = PlayerCombat.Local;
        InventoryManager inv = InventoryManager.Local;
        if (combat == null || !combat.IsSpawned || inv == null || !inv.IsActivated)
        {
            message = GameLocalization.T("Character is not ready yet.", "ตัวละครยังไม่พร้อมรับรางวัล");
            return false;
        }

        DailyCheckInRewardSpec spec = Rewards[dayIndex0to6];
        if (!HasEnoughBagSpaceForReward(inv, spec))
        {
            message = GameLocalization.T(
                "Main bag is full! Free at least 2 slots before claiming.",
                "กระเป๋าหลักเต็ม! กรุณาเคลียร์ช่องว่างก่อนกดรับรางวัล");
            return false;
        }

        bool isRetro = st == DailyCheckInDayState.MissedRetroactive;
        if (isRetro)
        {
            if (combat.NetworkGold < RetroactiveClaimCostGold)
            {
                message = GameLocalization.Tf(
                    "Need {0:N0} G to claim a missed day!",
                    "ต้องใช้เงิน {0:N0} G เพื่อรับรางวัลย้อนหลัง!",
                    RetroactiveClaimCostGold);
                return false;
            }
            if (!combat.TrySpendGold(RetroactiveClaimCostGold))
            {
                message = GameLocalization.T("Gold payment failed.", "หักเงินไม่สำเร็จ");
                return false;
            }
        }

        if (spec.rewardGold > 0)
            inv.AddGold(spec.rewardGold);

        GrantRewardItem(inv, spec.primaryItemId, spec.primaryItemQty);
        GrantRewardItem(inv, spec.secondaryItemId, spec.secondaryItemQty);

        s_claimedMask |= (1 << dayIndex0to6);
        s_lastClaimDateStr = GetCurrentDateString();
        if (!isRetro)
            s_lastAutoPopupDateStr = s_lastClaimDateStr;
        SavePrefs();

        PlayerSaveManager.RequestAutoSave("DailyCheckIn");
        StateChanged?.Invoke();

        string rewardSummary = FormatRewardSummaryShort(spec);
        message = isRetro
            ? GameLocalization.Tf(
                "Retroactive Day {0} claimed (-{1:N0} G): {2}",
                "รับย้อนหลังวันที่ {0} สำเร็จ (-{1:N0} G): {2}",
                spec.dayNumber, RetroactiveClaimCostGold, rewardSummary)
            : GameLocalization.Tf(
                "Day {0} reward claimed: {1}",
                "รับรางวัลเช็คอินวันที่ {0} สำเร็จ: {1}",
                spec.dayNumber, rewardSummary);
        return true;
    }

    private static bool HasEnoughBagSpaceForReward(InventoryManager inv, DailyCheckInRewardSpec spec)
    {
        if (inv == null || spec == null) return false;
        int neededEmptySlots = 0;
        if (!string.IsNullOrEmpty(spec.primaryItemId) && spec.primaryItemQty > 0)
        {
            ItemData pItem = ItemRegistry.Get(spec.primaryItemId);
            if (pItem != null && !CanFitIntoExistingStacks(inv, pItem, spec.primaryItemQty))
                neededEmptySlots++;
        }
        if (!string.IsNullOrEmpty(spec.secondaryItemId) && spec.secondaryItemQty > 0)
        {
            ItemData sItem = ItemRegistry.Get(spec.secondaryItemId);
            if (sItem != null && !CanFitIntoExistingStacks(inv, sItem, spec.secondaryItemQty))
                neededEmptySlots++;
        }
        return inv.FreeBagSlotCount >= neededEmptySlots;
    }

    private static bool CanFitIntoExistingStacks(InventoryManager inv, ItemData item, int qty)
    {
        if (inv == null || item == null || !item.stackable || item.maxStack <= 1) return false;
        int rem = qty;
        var slots = inv.Slots;
        for (int i = 0; i < slots.Count; i++)
        {
            var slot = slots[i];
            if (slot != null && !slot.IsEmpty && slot.item != null && slot.item.itemId == item.itemId)
            {
                int space = Mathf.Max(0, item.maxStack - slot.quantity);
                rem -= space;
                if (rem <= 0) return true;
            }
        }
        return false;
    }

    private static void GrantRewardItem(InventoryManager inv, string itemId, int qty)
    {
        if (inv == null || string.IsNullOrEmpty(itemId) || qty <= 0) return;
        ItemData item = ItemRegistry.Get(itemId);
        if (item != null)
            inv.AddItem(item, qty);
    }

    public static string GetLocalizedItemName(string itemId, string fallbackEn, string fallbackTh)
    {
        if (GameLocalization.IsThai && !string.IsNullOrEmpty(fallbackTh))
            return fallbackTh;
        if (!string.IsNullOrEmpty(fallbackEn))
            return fallbackEn;
        ItemData it = ItemRegistry.Get(itemId);
        return it != null ? it.displayName : itemId;
    }

    public static string FormatRewardSummaryShort(DailyCheckInRewardSpec spec)
    {
        if (spec == null) return string.Empty;
        string s = spec.rewardGold > 0 ? $"{spec.rewardGold:N0} G" : string.Empty;
        if (!string.IsNullOrEmpty(spec.primaryItemId) && spec.primaryItemQty > 0)
        {
            string n = GetLocalizedItemName(spec.primaryItemId, spec.primaryNameEn, spec.primaryNameTh);
            s = string.IsNullOrEmpty(s) ? $"{n} x{spec.primaryItemQty}" : $"{s} + {n} x{spec.primaryItemQty}";
        }
        if (!string.IsNullOrEmpty(spec.secondaryItemId) && spec.secondaryItemQty > 0)
        {
            string n2 = GetLocalizedItemName(spec.secondaryItemId, spec.secondaryNameEn, spec.secondaryNameTh);
            s = string.IsNullOrEmpty(s) ? $"{n2} x{spec.secondaryItemQty}" : $"{s} + {n2} x{spec.secondaryItemQty}";
        }
        return s;
    }
}

/// <summary>
/// หน้าต่างกิจกรรมเช็คอินรายวัน 7 วัน (สไตล์ Grimoire ของเกมเรา แยกภาษาไทย/อังกฤษคมชัด ไม่ล้นกรอบ):
/// - เด้งขึ้นมาอัตโนมัติครั้งแรกของวันเมื่อยังไม่ได้รับรางวัลวันนี้ (ถ้ารับไปแล้วจะไม่เด้งซ้ำอีก)
/// - มีปุ่มเช็คอิน 7 วัน [U] อยู่ข้างซ้ายของ Minimap และในสมุด Grimoire กดเปิดดู/รับย้อนหลังได้ตลอดเวลา
/// - รองรับรับย้อนหลังวันที่พลาดด้วยเงิน Gold (2,500 G) และรีเซ็ตวนรอบอัตโนมัติเมื่อครบ 7 วัน
/// </summary>
[DisallowMultipleComponent]
public sealed class DailyCheckInUI : MonoBehaviour
{
    public static DailyCheckInUI Instance { get; private set; }
    public bool IsOpen { get; private set; }

    private const string BlockerTag = "DailyCheckInUI";

    private Canvas _canvas;
    private GameObject _hudToggleGo;
    private Button _hudToggleBtn;
    private Text _hudToggleText;
    private GameObject _hudNotifyDot;

    private GameObject _modalRootGo;
    private Text _headerTitleText;
    private Text _headerSubtitleText;
    private Text _goldBalanceText;
    private Text _feedbackText;
    private float _feedbackClearAt;
    private Text _footerHintText;

    private enum EventTab { CheckIn7Day = 0, NewbieGift = 1 }
    private EventTab _activeTab = EventTab.CheckIn7Day;
    private GameObject _checkInPageGo;
    private GameObject _newbiePageGo;
    private Text _sidebarHeaderText;
    private Image _tabCheckInBg;
    private Text _tabCheckInText;
    private GameObject _tabCheckInDot;
    private Image _tabNewbieBg;
    private Text _tabNewbieText;
    private GameObject _tabNewbieDot;

    private Text _newbieBannerTitle;
    private Text _newbieBannerDesc;
    private readonly Image[] _newbieRewardIcons = new Image[3];
    private readonly Text[] _newbieRewardTitles = new Text[3];
    private readonly Text[] _newbieRewardSubtitles = new Text[3];
    private Button _newbieClaimBtn;
    private Image _newbieClaimBtnImg;
    private Text _newbieClaimBtnText;

    private readonly GameObject[] _cardGo = new GameObject[DailyCheckInManager.TotalDays];
    private readonly Image[] _cardFrameImg = new Image[DailyCheckInManager.TotalDays];
    private readonly Image[] _cardBgImg = new Image[DailyCheckInManager.TotalDays];
    private readonly Text[] _cardDayText = new Text[DailyCheckInManager.TotalDays];
    private readonly Image[] _cardIconImg = new Image[DailyCheckInManager.TotalDays];
    private readonly Text[] _cardQtyBadgeText = new Text[DailyCheckInManager.TotalDays];
    private readonly Text[] _cardGoldText = new Text[DailyCheckInManager.TotalDays];
    private readonly Text[] _cardRewardText = new Text[DailyCheckInManager.TotalDays];
    private readonly Button[] _cardActionBtn = new Button[DailyCheckInManager.TotalDays];
    private readonly Image[] _cardActionBtnImg = new Image[DailyCheckInManager.TotalDays];
    private readonly Text[] _cardActionBtnText = new Text[DailyCheckInManager.TotalDays];
    private readonly Image[] _cardDimOverlay = new Image[DailyCheckInManager.TotalDays];

    private bool _built;
    private bool _hasAttemptedAutoPopupThisSession;
    private string _lastCheckedPlayerKey = string.Empty;
    private float _spawnReadyAt = -1f;
    private float _nextHudRefreshAt;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        Instance = null;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Bootstrap()
    {
        EnsureExists();
    }

    public static DailyCheckInUI EnsureExists()
    {
        if (Instance != null) return Instance;
        var existing = FindAnyObjectByType<DailyCheckInUI>();
        if (existing != null)
        {
            Instance = existing;
            return existing;
        }
        var go = new GameObject("[DailyCheckInUI]");
        DontDestroyOnLoad(go);
        Instance = go.AddComponent<DailyCheckInUI>();
        return Instance;
    }

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;
        DontDestroyOnLoad(gameObject);
        SceneManager.sceneLoaded += OnSceneLoaded;
        GameLocalization.LanguageChanged += OnLanguageChanged;
        DailyCheckInManager.StateChanged += OnCheckInStateChanged;
    }

    private void OnDisable()
    {
        if (IsOpen) CloseModal();
    }

    private void OnDestroy()
    {
        SceneManager.sceneLoaded -= OnSceneLoaded;
        GameLocalization.LanguageChanged -= OnLanguageChanged;
        DailyCheckInManager.StateChanged -= OnCheckInStateChanged;
        if (IsOpen) GameplayInput.PopBlocker(BlockerTag);
        if (Instance == this) Instance = null;
    }

    private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        CloseModal();
        _hasAttemptedAutoPopupThisSession = false;
        _spawnReadyAt = -1f;
    }

    private void OnLanguageChanged()
    {
        if (_built) RefreshAll();
    }

    private void OnCheckInStateChanged()
    {
        if (_built) RefreshAll();
    }

    private void Update()
    {
        PlayerCombat local = PlayerCombat.Local;
        bool inGameplayWorld = local != null && local.IsSpawned && !local.IsDead &&
                               InventoryManager.Local != null && InventoryManager.Local.IsActivated;

        if (!inGameplayWorld)
        {
            if (IsOpen) CloseModal();
            if (_hudToggleGo != null && _hudToggleGo.activeSelf)
                _hudToggleGo.SetActive(false);
            _spawnReadyAt = -1f;
            return;
        }

        if (!_built) BuildUI();

        if (_spawnReadyAt < 0f)
            _spawnReadyAt = Time.unscaledTime + 1.85f;

        bool otherModalBlocking = !IsOpen && GameplayInput.IsBlocked;
        bool showHudBtn = !otherModalBlocking && !IsOpen && !FishingController.IsActivelyFishing;
        if (_hudToggleGo != null && _hudToggleGo.activeSelf != showHudBtn)
            _hudToggleGo.SetActive(showHudBtn);

        var kb = Keyboard.current;
        if (kb != null && kb.uKey.wasPressedThisFrame && !GrimoireConfirmModalUI.IsAnyOpen)
        {
            if (IsOpen)
            {
                CloseModal();
                return;
            }
            if (!GameplayInput.IsBlocked && !FishingController.IsActivelyFishing)
            {
                OpenModal();
                return;
            }
        }

        bool saveReady = PlayerSaveManager.Instance == null || PlayerSaveManager.Instance.HasLoadedOrInitialized;
        if (saveReady)
        {
            string currentKey = PlayerSaveManager.ResolveActivePlayerKey();
            if (!string.Equals(_lastCheckedPlayerKey, currentKey, StringComparison.Ordinal))
            {
                _lastCheckedPlayerKey = currentKey;
                _hasAttemptedAutoPopupThisSession = false;
                RefreshHudToggleButton();
            }
        }

        if (!_hasAttemptedAutoPopupThisSession && saveReady && Time.unscaledTime >= _spawnReadyAt)
        {
            if (!GameplayInput.IsBlocked && !FishingController.IsActivelyFishing)
            {
                _hasAttemptedAutoPopupThisSession = true;
                if (DailyCheckInManager.ShouldAutoPopupToday())
                {
                    DailyCheckInManager.MarkAutoPoppedToday();
                    OpenModal();
                }
            }
        }

        if (IsOpen)
        {
            if (kb != null && kb.escapeKey.wasPressedThisFrame &&
                !GrimoireConfirmModalUI.IsAnyOpen && !GameplayInput.WasEscapeConsumedThisFrame)
            {
                GameplayInput.MarkEscapeConsumed();
                CloseModal();
            }

            if (_feedbackClearAt > 0f && Time.unscaledTime >= _feedbackClearAt && _feedbackText != null)
            {
                _feedbackText.text = string.Empty;
                _feedbackClearAt = 0f;
            }
        }
        else if (Time.unscaledTime >= _nextHudRefreshAt)
        {
            _nextHudRefreshAt = Time.unscaledTime + 1.5f;
            RefreshHudToggleButton();
        }
    }

    public void ToggleModal()
    {
        if (IsOpen) CloseModal();
        else OpenModal();
    }

    public void OpenModal()
    {
        if (!_built) BuildUI();
        if (IsOpen) return;
        if (FishingController.IsActivelyFishing) return;
        IsOpen = true;
        GameplayInput.PushBlocker(BlockerTag);
        if (_modalRootGo != null) _modalRootGo.SetActive(true);
        if (_hudToggleGo != null) _hudToggleGo.SetActive(false);
        RefreshAll();
        GameAudioManager.Play(GameSfxCue.UiClick);
    }

    public void CloseModal()
    {
        if (!IsOpen) return;
        IsOpen = false;
        GameplayInput.PopBlocker(BlockerTag);
        if (_modalRootGo != null) _modalRootGo.SetActive(false);
        RefreshHudToggleButton();
    }

    // ------------------------------------------------------------------ UI Construction (Grimoire Theme)

    private void BuildUI()
    {
        if (_built) return;
        _built = true;

        _canvas = gameObject.AddComponent<Canvas>();
        _canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        _canvas.sortingOrder = UISortOrder.NpcModal + 3;
        var scaler = gameObject.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;
        gameObject.AddComponent<GraphicRaycaster>();

        Font font = UITheme.GetFont();

        BuildHudToggleButton(font);
        BuildModal(font);

        RefreshAll();
    }

    private void BuildHudToggleButton(Font font)
    {
        _hudToggleGo = new GameObject("DailyCheckInHudBtn", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Button));
        _hudToggleGo.transform.SetParent(transform, false);
        RectTransform rt = (RectTransform)_hudToggleGo.transform;
        rt.anchorMin = new Vector2(1f, 1f);
        rt.anchorMax = new Vector2(1f, 1f);
        rt.pivot = new Vector2(1f, 1f);
        // วางทางซ้ายของ PlayerStatusHud (_statusCard อยู่ที่ x = -18..-434) เพื่อให้มองเห็นชัดทันทีและไม่ทับหลอดเลือดหรือมินิแมป!
        rt.anchoredPosition = new Vector2(-448f, -18f);
        rt.sizeDelta = new Vector2(174f, 42f);

        Image bg = _hudToggleGo.GetComponent<Image>();
        GrimoireTheme.ApplySliced(bg, GrimoireTheme.GetBtnWoodNormal(), new Color(1f, 0.96f, 0.86f, 0.98f));
        var frameOutline = _hudToggleGo.AddComponent<Outline>();
        frameOutline.effectColor = new Color(0.95f, 0.76f, 0.28f, 0.95f);
        frameOutline.effectDistance = new Vector2(1.5f, -1.5f);

        _hudToggleBtn = _hudToggleGo.GetComponent<Button>();
        _hudToggleBtn.onClick.AddListener(ToggleModal);

        var icGo = new GameObject("Icon", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        icGo.transform.SetParent(_hudToggleGo.transform, false);
        RectTransform icRt = (RectTransform)icGo.transform;
        icRt.anchorMin = new Vector2(0f, 0.5f);
        icRt.anchorMax = new Vector2(0f, 0.5f);
        icRt.pivot = new Vector2(0f, 0.5f);
        icRt.anchoredPosition = new Vector2(10f, 0f);
        icRt.sizeDelta = new Vector2(22f, 22f);
        Image icImg = icGo.GetComponent<Image>();
        icImg.sprite = GrimoireTheme.GetIconCoinGold() ?? GrimoireTheme.GetIconGoldBag();
        icImg.preserveAspect = true;
        icImg.raycastTarget = false;

        _hudToggleText = MakeText("Label", _hudToggleGo.transform, font, 13, FontStyle.Bold, GrimoireTheme.BrassGoldBright, TextAnchor.MiddleLeft);
        RectTransform tRt = _hudToggleText.rectTransform;
        tRt.anchorMin = Vector2.zero;
        tRt.anchorMax = Vector2.one;
        tRt.offsetMin = new Vector2(38f, 2f);
        tRt.offsetMax = new Vector2(-12f, -2f);
        _hudToggleText.resizeTextForBestFit = true;
        _hudToggleText.resizeTextMinSize = 10;
        _hudToggleText.resizeTextMaxSize = 13;

        _hudNotifyDot = new GameObject("NotifyDot", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        _hudNotifyDot.transform.SetParent(_hudToggleGo.transform, false);
        RectTransform dRt = (RectTransform)_hudNotifyDot.transform;
        dRt.anchorMin = new Vector2(1f, 1f);
        dRt.anchorMax = new Vector2(1f, 1f);
        dRt.pivot = new Vector2(0.5f, 0.5f);
        dRt.anchoredPosition = new Vector2(-2f, -2f);
        dRt.sizeDelta = new Vector2(18f, 18f);
        Image dotImg = _hudNotifyDot.GetComponent<Image>();
        dotImg.sprite = GrimoireTheme.GetSlotRoundGoldSprite();
        dotImg.color = new Color(0.95f, 0.22f, 0.18f, 1f);
        dotImg.raycastTarget = false;
        Text dotTxt = MakeText("Bang", _hudNotifyDot.transform, font, 11, FontStyle.Bold, Color.white, TextAnchor.MiddleCenter);
        StretchFull(dotTxt.rectTransform, Vector2.zero);
        dotTxt.text = "!";

        _hudToggleGo.SetActive(false);
    }

    private void BuildModal(Font font)
    {
        _modalRootGo = new GameObject("DailyCheckInModal", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Button));
        _modalRootGo.transform.SetParent(transform, false);
        StretchFull((RectTransform)_modalRootGo.transform, Vector2.zero);
        _modalRootGo.GetComponent<Image>().color = GrimoireTheme.DeskScrim;
        Button scrimBtn = _modalRootGo.GetComponent<Button>();
        scrimBtn.transition = Selectable.Transition.None;
        scrimBtn.onClick.AddListener(CloseModal);

        // กรอบไม้ Grimoire หลัก (1316 x 624 — มีแถบแท็บซ้ายสไตล์หน้าอีเวนต์ + พื้นที่เนื้อหาขวา 1052px พอดีเป๊ะ)
        const float FrameW = 1316f;
        const float FrameH = 624f;
        const float SidebarX = 18f;
        const float SidebarW = 176f;
        const float ContentX = 206f;
        const float ContentW = 1052f;
        GameObject frameGo = new GameObject("MainFrame", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Button));
        frameGo.transform.SetParent(_modalRootGo.transform, false);
        RectTransform fRt = (RectTransform)frameGo.transform;
        fRt.anchorMin = new Vector2(0.5f, 0.5f);
        fRt.anchorMax = new Vector2(0.5f, 0.5f);
        fRt.pivot = new Vector2(0.5f, 0.5f);
        fRt.anchoredPosition = Vector2.zero;
        fRt.sizeDelta = new Vector2(FrameW, FrameH);
        GrimoireTheme.ApplySliced(frameGo.GetComponent<Image>(), GrimoireTheme.GetWoodFrameSprite(), Color.white);
        frameGo.GetComponent<Button>().transition = Selectable.Transition.None;

        // แผ่นกระดาษโบราณด้านใน (Inset 20px ทุกด้าน -> 1276 x 584)
        GameObject innerGo = new GameObject("ParchmentInner", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        innerGo.transform.SetParent(frameGo.transform, false);
        StretchFull((RectTransform)innerGo.transform, new Vector2(-40f, -40f));
        Image innerImg = innerGo.GetComponent<Image>();
        GrimoireTheme.ApplySliced(innerImg, GrimoireTheme.GetParchmentPageSprite(), new Color(0.98f, 0.95f, 0.89f, 1f));
        innerImg.raycastTarget = false;

        // 0) แถบเมนูแท็บด้านซ้าย (Events Sidebar — เช็คอิน 7 วัน / ของขวัญผู้เล่นใหม่)
        GameObject sidebarGo = new GameObject("EventSidebar", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        sidebarGo.transform.SetParent(innerGo.transform, false);
        AnchorTopLeft((RectTransform)sidebarGo.transform, SidebarX, -18f, SidebarW, 552f);
        Image sbImg = sidebarGo.GetComponent<Image>();
        GrimoireTheme.ApplySliced(sbImg, GrimoireTheme.GetWoodPlaqueSprite(), new Color(0.84f, 0.78f, 0.70f, 0.96f));
        sbImg.raycastTarget = false;

        _sidebarHeaderText = MakeText("SidebarTitle", sidebarGo.transform, font, 16, FontStyle.Bold, GrimoireTheme.BrassGoldBright, TextAnchor.MiddleCenter);
        AnchorTopLeft(_sidebarHeaderText.rectTransform, 10f, -14f, SidebarW - 20f, 32f);

        BuildSidebarTabButton(sidebarGo.transform, font, "TabCheckIn", -58f, out _tabCheckInBg, out _tabCheckInText, out _tabCheckInDot, () => SwitchTab(EventTab.CheckIn7Day));
        BuildSidebarTabButton(sidebarGo.transform, font, "TabNewbie", -124f, out _tabNewbieBg, out _tabNewbieText, out _tabNewbieDot, () => SwitchTab(EventTab.NewbieGift));

        // 1) แถบหัวข้อด้านบนฝั่งขวา (1052 x 82)
        GameObject headerGo = new GameObject("HeaderPlaque", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        headerGo.transform.SetParent(innerGo.transform, false);
        AnchorTopLeft((RectTransform)headerGo.transform, ContentX, -18f, ContentW, 82f);
        Image hImg = headerGo.GetComponent<Image>();
        GrimoireTheme.ApplySliced(hImg, GrimoireTheme.GetWoodPlaqueSprite(), new Color(0.96f, 0.92f, 0.86f, 0.98f));
        hImg.raycastTarget = false;

        _headerTitleText = MakeText("Title", headerGo.transform, font, 22, FontStyle.Bold, GrimoireTheme.BrassGoldBright, TextAnchor.MiddleLeft);
        AnchorTopLeft(_headerTitleText.rectTransform, 24f, -10f, 690f, 36f);
        _headerTitleText.resizeTextForBestFit = true;
        _headerTitleText.resizeTextMinSize = 16;
        _headerTitleText.resizeTextMaxSize = 22;

        _headerSubtitleText = MakeText("Subtitle", headerGo.transform, font, 15, FontStyle.Bold, GrimoireTheme.ParchmentLight, TextAnchor.MiddleLeft);
        AnchorTopLeft(_headerSubtitleText.rectTransform, 24f, -46f, 690f, 28f);
        _headerSubtitleText.resizeTextForBestFit = true;
        _headerSubtitleText.resizeTextMinSize = 12;
        _headerSubtitleText.resizeTextMaxSize = 15;

        // ป้ายแสดงเงิน Gold มุมขวาของ Header (ธีมกรอบทองกลมกลืนกับไม้ Grimoire)
        GameObject goldPill = new GameObject("GoldPill", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        goldPill.transform.SetParent(headerGo.transform, false);
        RectTransform gRt = (RectTransform)goldPill.transform;
        gRt.anchorMin = new Vector2(1f, 0.5f);
        gRt.anchorMax = new Vector2(1f, 0.5f);
        gRt.pivot = new Vector2(1f, 0.5f);
        gRt.anchoredPosition = new Vector2(-20f, 0f);
        gRt.sizeDelta = new Vector2(276f, 44f);
        Image gImg = goldPill.GetComponent<Image>();
        GrimoireTheme.ApplySliced(gImg, GrimoireTheme.GetSlotGoldSprite(), new Color(0.32f, 0.23f, 0.14f, 0.96f));
        gImg.raycastTarget = false;

        GameObject coinGo = new GameObject("CoinIcon", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        coinGo.transform.SetParent(goldPill.transform, false);
        RectTransform cRt = (RectTransform)coinGo.transform;
        cRt.anchorMin = new Vector2(0f, 0.5f);
        cRt.anchorMax = new Vector2(0f, 0.5f);
        cRt.pivot = new Vector2(0f, 0.5f);
        cRt.anchoredPosition = new Vector2(12f, 0f);
        cRt.sizeDelta = new Vector2(24f, 24f);
        Image cImg = coinGo.GetComponent<Image>();
        cImg.sprite = GrimoireTheme.GetIconCoinGold() ?? GrimoireTheme.GetIconGoldBag();
        cImg.preserveAspect = true;
        cImg.raycastTarget = false;

        _goldBalanceText = MakeText("GoldText", goldPill.transform, font, 15, FontStyle.Bold, GrimoireTheme.BrassGoldBright, TextAnchor.MiddleRight);
        RectTransform gtRt = _goldBalanceText.rectTransform;
        gtRt.anchorMin = Vector2.zero;
        gtRt.anchorMax = Vector2.one;
        gtRt.offsetMin = new Vector2(42f, 2f);
        gtRt.offsetMax = new Vector2(-14f, -2f);
        _goldBalanceText.resizeTextForBestFit = true;
        _goldBalanceText.resizeTextMinSize = 11;
        _goldBalanceText.resizeTextMaxSize = 15;

        // ปุ่มปิด [X] มุมขวาบนของกรอบหลัก
        GameObject closeGo = new GameObject("CloseBtn", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Button));
        closeGo.transform.SetParent(frameGo.transform, false);
        RectTransform clRt = (RectTransform)closeGo.transform;
        clRt.anchorMin = new Vector2(1f, 1f);
        clRt.anchorMax = new Vector2(1f, 1f);
        clRt.pivot = new Vector2(0.5f, 0.5f);
        clRt.anchoredPosition = new Vector2(-12f, -12f);
        clRt.sizeDelta = new Vector2(40f, 40f);
        Image clImg = closeGo.GetComponent<Image>();
        GrimoireTheme.ApplySliced(clImg, GrimoireTheme.GetBtnWoodNormal(), Color.white);
        Text xTxt = MakeText("X", closeGo.transform, font, 18, FontStyle.Bold, GrimoireTheme.BrassGoldBright, TextAnchor.MiddleCenter);
        StretchFull(xTxt.rectTransform, Vector2.zero);
        xTxt.text = "X";
        closeGo.GetComponent<Button>().onClick.AddListener(CloseModal);

        // 2A) หน้า 1: แถวการ์ดรางวัลเช็คอิน 7 วัน (Day 1..6 กว้าง 134x374 + Day 7 กว้าง 194x390 — รวมความกว้าง 1052px พอดีเป๊ะ)
        _checkInPageGo = new GameObject("CheckIn7DayPage", typeof(RectTransform));
        _checkInPageGo.transform.SetParent(innerGo.transform, false);
        StretchFull((RectTransform)_checkInPageGo.transform, Vector2.zero);

        const float CardGap = 9f;
        const float NormalW = 134f;
        const float NormalH = 374f;
        const float GrandW = 194f;
        const float GrandH = 390f;
        float startX = ContentX;
        float baseTopY = -120f;

        for (int i = 0; i < DailyCheckInManager.TotalDays; i++)
        {
            bool isGrand = DailyCheckInManager.Rewards[i].isGrandPrize;
            float w = isGrand ? GrandW : NormalW;
            float h = isGrand ? GrandH : NormalH;
            float y = isGrand ? (baseTopY + 8f) : baseTopY;
            float x = startX + i * (NormalW + CardGap);

            BuildDayCard(_checkInPageGo.transform, font, i, x, y, w, h, isGrand);
        }

        // 2B) หน้า 2: ของขวัญผู้เล่นใหม่ (Newbie Starter Pack: 3,000 G + ยาเพิ่มเลือด x10 + ยาสเตมิน่า x10)
        BuildNewbieGiftPage(innerGo.transform, font, ContentX, ContentW);

        // 3) แถบข้อความผลลัพธ์ (เหนือ Footer)
        _feedbackText = MakeText("FeedbackText", innerGo.transform, font, 14, FontStyle.Bold, GrimoireTheme.InkEmerald, TextAnchor.MiddleCenter);
        AnchorTopLeft(_feedbackText.rectTransform, ContentX, -504f, ContentW, 26f);
        _feedbackText.resizeTextForBestFit = true;
        _feedbackText.resizeTextMinSize = 11;
        _feedbackText.resizeTextMaxSize = 14;

        // 4) แถบคำอธิบายด้านล่าง (อยู่ในขอบกระดาษเรียบร้อย ไม่ล้นกรอบ)
        GameObject footerGo = new GameObject("FooterStrip", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        footerGo.transform.SetParent(innerGo.transform, false);
        AnchorTopLeft((RectTransform)footerGo.transform, ContentX, -534f, ContentW, 36f);
        Image footImg = footerGo.GetComponent<Image>();
        GrimoireTheme.ApplySliced(footImg, GrimoireTheme.GetWoodPlaqueSprite(), new Color(0.88f, 0.84f, 0.78f, 0.92f));
        footImg.raycastTarget = false;

        _footerHintText = MakeText("FooterText", footerGo.transform, font, 14, FontStyle.Bold, GrimoireTheme.ParchmentLight, TextAnchor.MiddleCenter);
        RectTransform fhRt = _footerHintText.rectTransform;
        fhRt.anchorMin = Vector2.zero;
        fhRt.anchorMax = Vector2.one;
        fhRt.offsetMin = new Vector2(14f, 2f);
        fhRt.offsetMax = new Vector2(-14f, -2f);
        _footerHintText.resizeTextForBestFit = true;
        _footerHintText.resizeTextMinSize = 11;
        _footerHintText.resizeTextMaxSize = 14;

        _modalRootGo.SetActive(false);
    }

    private void BuildSidebarTabButton(
        Transform parent, Font font, string name, float y,
        out Image bgImg, out Text labelTxt, out GameObject notifyDot, Action onClick)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Button));
        go.transform.SetParent(parent, false);
        AnchorTopLeft((RectTransform)go.transform, 10f, y, 156f, 54f);
        bgImg = go.GetComponent<Image>();
        GrimoireTheme.ApplySliced(bgImg, GrimoireTheme.GetBtnWoodNormal(), Color.white);
        Button btn = go.GetComponent<Button>();
        btn.onClick.AddListener(() => { GameAudioManager.Play(GameSfxCue.UiClick); onClick?.Invoke(); });

        labelTxt = MakeText("Label", go.transform, font, 14, FontStyle.Bold, GrimoireTheme.WaxSealText, TextAnchor.MiddleCenter);
        RectTransform lRt = labelTxt.rectTransform;
        lRt.anchorMin = Vector2.zero;
        lRt.anchorMax = Vector2.one;
        lRt.offsetMin = new Vector2(8f, 4f);
        lRt.offsetMax = new Vector2(-8f, -4f);
        labelTxt.resizeTextForBestFit = true;
        labelTxt.resizeTextMinSize = 11;
        labelTxt.resizeTextMaxSize = 14;

        notifyDot = new GameObject("Dot", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        notifyDot.transform.SetParent(go.transform, false);
        RectTransform dRt = (RectTransform)notifyDot.transform;
        dRt.anchorMin = new Vector2(1f, 1f);
        dRt.anchorMax = new Vector2(1f, 1f);
        dRt.pivot = new Vector2(0.5f, 0.5f);
        dRt.anchoredPosition = new Vector2(-4f, -4f);
        dRt.sizeDelta = new Vector2(18f, 18f);
        Image dImg = notifyDot.GetComponent<Image>();
        dImg.sprite = GrimoireTheme.GetSlotRoundGoldSprite();
        dImg.color = new Color(0.95f, 0.22f, 0.18f, 1f);
        dImg.raycastTarget = false;
        Text bang = MakeText("Bang", notifyDot.transform, font, 11, FontStyle.Bold, Color.white, TextAnchor.MiddleCenter);
        StretchFull(bang.rectTransform, Vector2.zero);
        bang.text = "!";
    }

    private void BuildNewbieGiftPage(Transform parent, Font font, float contentX, float contentW)
    {
        _newbiePageGo = new GameObject("NewbieGiftPage", typeof(RectTransform));
        _newbiePageGo.transform.SetParent(parent, false);
        StretchFull((RectTransform)_newbiePageGo.transform, Vector2.zero);

        // แบนเนอร์ต้อนรับด้านบน
        var bannerGo = new GameObject("NewbieBanner", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        bannerGo.transform.SetParent(_newbiePageGo.transform, false);
        AnchorTopLeft((RectTransform)bannerGo.transform, contentX, -112f, contentW, 74f);
        Image bImg = bannerGo.GetComponent<Image>();
        GrimoireTheme.ApplySliced(bImg, GrimoireTheme.GetSlotGoldSprite(), new Color(0.97f, 0.92f, 0.80f, 0.96f));
        bImg.raycastTarget = false;

        _newbieBannerTitle = MakeText("BannerTitle", bannerGo.transform, font, 21, FontStyle.Bold, GrimoireTheme.BrassGoldBright, TextAnchor.MiddleCenter);
        AnchorTopLeft(_newbieBannerTitle.rectTransform, 18f, -8f, contentW - 36f, 32f);

        _newbieBannerDesc = MakeText("BannerDesc", bannerGo.transform, font, 15, FontStyle.Bold, GrimoireTheme.ParchmentLight, TextAnchor.MiddleCenter);
        AnchorTopLeft(_newbieBannerDesc.rectTransform, 18f, -40f, contentW - 36f, 28f);

        // การ์ดของขวัญ 3 ช่อง (3,000 G / ยาฟื้นพลัง x10 / ยาสเตมิน่า x10)
        const float gap = 22f;
        float cardW = (contentW - gap * 2f) / 3f;
        const float cardH = 224f;
        for (int i = 0; i < 3; i++)
        {
            float cx = contentX + i * (cardW + gap);
            var card = new GameObject($"NewbieReward_{i}", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            card.transform.SetParent(_newbiePageGo.transform, false);
            AnchorTopLeft((RectTransform)card.transform, cx, -200f, cardW, cardH);
            Image cFrame = card.GetComponent<Image>();
            GrimoireTheme.ApplySliced(cFrame, GrimoireTheme.GetSlotGoldSprite(), Color.white);
            cFrame.raycastTarget = false;

            var cBg = new GameObject("Bg", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            cBg.transform.SetParent(card.transform, false);
            StretchFull((RectTransform)cBg.transform, new Vector2(-12f, -12f));
            Image bgI = cBg.GetComponent<Image>();
            bgI.color = new Color(0.96f, 0.91f, 0.80f, 0.97f);
            bgI.raycastTarget = false;

            var slot = new GameObject("IconFrame", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            slot.transform.SetParent(cBg.transform, false);
            RectTransform slRt = (RectTransform)slot.transform;
            slRt.anchorMin = new Vector2(0.5f, 1f);
            slRt.anchorMax = new Vector2(0.5f, 1f);
            slRt.pivot = new Vector2(0.5f, 1f);
            slRt.anchoredPosition = new Vector2(0f, -18f);
            slRt.sizeDelta = new Vector2(96f, 96f);
            Image slImg = slot.GetComponent<Image>();
            GrimoireTheme.ApplySliced(slImg, GrimoireTheme.GetSlotGoldSprite(), Color.white);
            slImg.raycastTarget = false;

            var ic = new GameObject("Icon", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            ic.transform.SetParent(slot.transform, false);
            StretchFull((RectTransform)ic.transform, new Vector2(-18f, -18f));
            Image icImg = ic.GetComponent<Image>();
            icImg.preserveAspect = true;
            icImg.raycastTarget = false;
            _newbieRewardIcons[i] = icImg;

            _newbieRewardTitles[i] = MakeText("Title", cBg.transform, font, 20, FontStyle.Bold, GrimoireTheme.InkPrimary, TextAnchor.MiddleCenter);
            RectTransform tRt = _newbieRewardTitles[i].rectTransform;
            tRt.anchorMin = new Vector2(0f, 1f);
            tRt.anchorMax = new Vector2(1f, 1f);
            tRt.pivot = new Vector2(0.5f, 1f);
            tRt.anchoredPosition = new Vector2(0f, -122f);
            tRt.sizeDelta = new Vector2(-16f, 34f);

            _newbieRewardSubtitles[i] = MakeText("Sub", cBg.transform, font, 15, FontStyle.Bold, GrimoireTheme.InkPrimary, TextAnchor.MiddleCenter);
            RectTransform sRt = _newbieRewardSubtitles[i].rectTransform;
            sRt.anchorMin = new Vector2(0f, 1f);
            sRt.anchorMax = new Vector2(1f, 1f);
            sRt.pivot = new Vector2(0.5f, 1f);
            sRt.anchoredPosition = new Vector2(0f, -156f);
            sRt.sizeDelta = new Vector2(-16f, 44f);
        }

        // ปุ่มกดรับของขวัญผู้เล่นใหม่ขนาดใหญ่ด้านล่าง
        var claimGo = new GameObject("ClaimNewbieBtn", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Button));
        claimGo.transform.SetParent(_newbiePageGo.transform, false);
        AnchorTopLeft((RectTransform)claimGo.transform, contentX + (contentW - 400f) * 0.5f, -438f, 400f, 56f);
        _newbieClaimBtnImg = claimGo.GetComponent<Image>();
        GrimoireTheme.ApplySliced(_newbieClaimBtnImg, GrimoireTheme.GetRibbonGreenSprite(), Color.white);
        _newbieClaimBtn = claimGo.GetComponent<Button>();
        _newbieClaimBtn.onClick.AddListener(OnClickClaimNewbieGift);

        _newbieClaimBtnText = MakeText("Label", claimGo.transform, font, 17, FontStyle.Bold, Color.white, TextAnchor.MiddleCenter);
        StretchFull(_newbieClaimBtnText.rectTransform, new Vector2(-16f, -6f));

        _newbiePageGo.SetActive(false);
    }

    private void SwitchTab(EventTab tab)
    {
        _activeTab = tab;
        RefreshAll();
    }

    private void OnClickClaimNewbieGift()
    {
        if (DailyCheckInManager.TryClaimNewbieGift(out string msg))
        {
            GameAudioManager.Play(GameSfxCue.ForgeSuccess);
            ShowFeedback(msg, GrimoireTheme.InkEmerald);
            PlayerStatusHud.Instance?.ShowToast(msg, GrimoireTheme.BrassGoldBright, 3.8f);
        }
        else
        {
            GameAudioManager.Play(GameSfxCue.Warning);
            ShowFeedback(msg, GrimoireTheme.InkCrimson);
        }
        RefreshAll();
    }

    private void BuildDayCard(Transform parent, Font font, int index, float x, float y, float w, float h, bool isGrand)
    {
        GameObject cardGo = new GameObject($"DayCard_{index + 1}", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        cardGo.transform.SetParent(parent, false);
        AnchorTopLeft((RectTransform)cardGo.transform, x, y, w, h);
        _cardGo[index] = cardGo;

        Image frameImg = cardGo.GetComponent<Image>();
        GrimoireTheme.ApplySliced(frameImg, isGrand ? GrimoireTheme.GetSlotGoldSprite() : GrimoireTheme.GetSlotBronzeSprite(), Color.white);
        frameImg.raycastTarget = false;
        _cardFrameImg[index] = frameImg;

        // พื้นหลังในการ์ด
        GameObject bgGo = new GameObject("CardBg", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        bgGo.transform.SetParent(cardGo.transform, false);
        StretchFull((RectTransform)bgGo.transform, new Vector2(-10f, -10f));
        Image bgImg = bgGo.GetComponent<Image>();
        bgImg.color = isGrand ? new Color(0.22f, 0.14f, 0.09f, 0.96f) : new Color(0.95f, 0.90f, 0.80f, 0.96f);
        bgImg.raycastTarget = false;
        _cardBgImg[index] = bgImg;

        // 1) หัวการ์ด: วันที่ 1..7 (สูง 34px)
        GameObject dayHeaderGo = new GameObject("DayHeader", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        dayHeaderGo.transform.SetParent(bgGo.transform, false);
        RectTransform dhRt = (RectTransform)dayHeaderGo.transform;
        dhRt.anchorMin = new Vector2(0f, 1f);
        dhRt.anchorMax = new Vector2(1f, 1f);
        dhRt.pivot = new Vector2(0.5f, 1f);
        dhRt.anchoredPosition = new Vector2(0f, -6f);
        dhRt.sizeDelta = new Vector2(-12f, 34f);
        Image dhImg = dayHeaderGo.GetComponent<Image>();
        GrimoireTheme.ApplySliced(dhImg, isGrand ? GrimoireTheme.GetRibbonRedSprite() : GrimoireTheme.GetWoodPlaqueSprite(), Color.white);
        dhImg.raycastTarget = false;

        _cardDayText[index] = MakeText("DayLabel", dayHeaderGo.transform, font, 15, FontStyle.Bold,
            isGrand ? GrimoireTheme.BrassGoldBright : GrimoireTheme.ParchmentLight, TextAnchor.MiddleCenter);
        RectTransform dlRt = _cardDayText[index].rectTransform;
        dlRt.anchorMin = Vector2.zero;
        dlRt.anchorMax = Vector2.one;
        dlRt.offsetMin = new Vector2(6f, 2f);
        dlRt.offsetMax = new Vector2(-6f, -2f);
        _cardDayText[index].resizeTextForBestFit = true;
        _cardDayText[index].resizeTextMinSize = 11;
        _cardDayText[index].resizeTextMaxSize = 15;

        // 2) ช่องไอเทมหลักตรงกลางบน (84x84 / 96x96) + ป้ายจำนวนมุมขวาล่าง
        float iconBoxSize = isGrand ? 96f : 84f;
        GameObject slotGo = new GameObject("IconSlot", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        slotGo.transform.SetParent(bgGo.transform, false);
        RectTransform slRt = (RectTransform)slotGo.transform;
        slRt.anchorMin = new Vector2(0.5f, 1f);
        slRt.anchorMax = new Vector2(0.5f, 1f);
        slRt.pivot = new Vector2(0.5f, 1f);
        slRt.anchoredPosition = new Vector2(0f, -52f);
        slRt.sizeDelta = new Vector2(iconBoxSize, iconBoxSize);
        Image slImg = slotGo.GetComponent<Image>();
        GrimoireTheme.ApplySliced(slImg, isGrand ? GrimoireTheme.GetSlotGoldSprite() : GrimoireTheme.GetSlotBronzeSprite(), Color.white);
        slImg.raycastTarget = false;

        GameObject icGo = new GameObject("RewardIcon", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        icGo.transform.SetParent(slotGo.transform, false);
        StretchFull((RectTransform)icGo.transform, new Vector2(-20f, -20f));
        Image icImg = icGo.GetComponent<Image>();
        icImg.preserveAspect = true;
        icImg.raycastTarget = false;
        _cardIconImg[index] = icImg;

        GameObject qtyPill = new GameObject("QtyPill", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        qtyPill.transform.SetParent(slotGo.transform, false);
        RectTransform qpRt = (RectTransform)qtyPill.transform;
        qpRt.anchorMin = new Vector2(1f, 0f);
        qpRt.anchorMax = new Vector2(1f, 0f);
        qpRt.pivot = new Vector2(1f, 0f);
        qpRt.anchoredPosition = new Vector2(-4f, 4f);
        qpRt.sizeDelta = new Vector2(34f, 20f);
        Image qpImg = qtyPill.GetComponent<Image>();
        qpImg.color = new Color(0.10f, 0.07f, 0.04f, 0.88f);
        qpImg.raycastTarget = false;

        _cardQtyBadgeText[index] = MakeText("QtyText", qtyPill.transform, font, 11, FontStyle.Bold, GrimoireTheme.BrassGoldBright, TextAnchor.MiddleCenter);
        StretchFull(_cardQtyBadgeText[index].rectTransform, Vector2.zero);

        // 3) แถบเงินรางวัล (+X,XXX G) แยกบรรทัดชัดเจน
        float goldTopY = isGrand ? -154f : -142f;
        _cardGoldText[index] = MakeText("GoldAmount", bgGo.transform, font, isGrand ? 18 : 16, FontStyle.Bold,
            isGrand ? GrimoireTheme.BrassGoldBright : new Color(0.52f, 0.26f, 0.02f, 1f), TextAnchor.MiddleCenter);
        RectTransform gdRt = _cardGoldText[index].rectTransform;
        gdRt.anchorMin = new Vector2(0f, 1f);
        gdRt.anchorMax = new Vector2(1f, 1f);
        gdRt.pivot = new Vector2(0.5f, 1f);
        gdRt.anchoredPosition = new Vector2(0f, goldTopY);
        gdRt.sizeDelta = new Vector2(-12f, 28f);
        _cardGoldText[index].resizeTextForBestFit = true;
        _cardGoldText[index].resizeTextMinSize = 12;
        _cardGoldText[index].resizeTextMaxSize = isGrand ? 18 : 16;

        // 4) รายละเอียดไอเทมรางวัล (ใหญ่ คมชัด อ่านง่าย ไม่ซ้อนทับไอคอนหรือปุ่มด้านล่าง)
        _cardRewardText[index] = MakeText("RewardItems", bgGo.transform, font, isGrand ? 15 : 14, FontStyle.Bold,
            isGrand ? GrimoireTheme.ParchmentLight : GrimoireTheme.InkPrimary, TextAnchor.UpperCenter);
        RectTransform rwRt = _cardRewardText[index].rectTransform;
        rwRt.anchorMin = new Vector2(0f, 0f);
        rwRt.anchorMax = new Vector2(1f, 1f);
        rwRt.offsetMin = new Vector2(6f, 70f);
        rwRt.offsetMax = new Vector2(-6f, goldTopY - 30f);
        _cardRewardText[index].lineSpacing = 1.15f;
        _cardRewardText[index].resizeTextForBestFit = true;
        _cardRewardText[index].resizeTextMinSize = 11;
        _cardRewardText[index].resizeTextMaxSize = isGrand ? 15 : 14;

        // แผ่นฟิล์มจางๆ เฉพาะวันที่รับไปแล้ว (วางใต้ปุ่มเพื่อไม่ทับข้อความและไม่ดูรก)
        GameObject dimGo = new GameObject("ClaimedDim", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        dimGo.transform.SetParent(bgGo.transform, false);
        StretchFull((RectTransform)dimGo.transform, Vector2.zero);
        Image dimImg = dimGo.GetComponent<Image>();
        dimImg.color = new Color(0.10f, 0.08f, 0.06f, 0.28f);
        dimImg.raycastTarget = false;
        dimGo.SetActive(false);
        _cardDimOverlay[index] = dimImg;

        // 5) ปุ่มกดรับรางวัล / รับย้อนหลัง / สถานะ ด้านล่างการ์ด (สูง 50px, เว้นขอบล่าง 12px)
        GameObject btnGo = new GameObject("ActionBtn", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Button));
        btnGo.transform.SetParent(bgGo.transform, false);
        RectTransform bRt = (RectTransform)btnGo.transform;
        bRt.anchorMin = new Vector2(0f, 0f);
        bRt.anchorMax = new Vector2(1f, 0f);
        bRt.pivot = new Vector2(0.5f, 0f);
        bRt.anchoredPosition = new Vector2(0f, 12f);
        bRt.sizeDelta = new Vector2(-14f, 50f);

        Image btnImg = btnGo.GetComponent<Image>();
        GrimoireTheme.ApplySliced(btnImg, GrimoireTheme.GetBtnWoodNormal(), Color.white);
        _cardActionBtnImg[index] = btnImg;

        Button btn = btnGo.GetComponent<Button>();
        int capturedDay = index;
        btn.onClick.AddListener(() => OnClickDayCard(capturedDay));
        _cardActionBtn[index] = btn;

        _cardActionBtnText[index] = MakeText("BtnLabel", btnGo.transform, font, 14, FontStyle.Bold, Color.white, TextAnchor.MiddleCenter);
        RectTransform btRt = _cardActionBtnText[index].rectTransform;
        btRt.anchorMin = Vector2.zero;
        btRt.anchorMax = Vector2.one;
        btRt.offsetMin = new Vector2(6f, 3f);
        btRt.offsetMax = new Vector2(-6f, -3f);
        _cardActionBtnText[index].resizeTextForBestFit = true;
        _cardActionBtnText[index].resizeTextMinSize = 11;
        _cardActionBtnText[index].resizeTextMaxSize = 14;
    }

    private void OnClickDayCard(int dayIndex)
    {
        if (DailyCheckInManager.TryClaimDay(dayIndex, out string msg))
        {
            GameAudioManager.Play(GameSfxCue.ForgeSuccess);
            ShowFeedback(msg, GrimoireTheme.InkEmerald);
            PlayerStatusHud.Instance?.ShowToast(msg, GrimoireTheme.BrassGoldBright, 3.6f);
        }
        else
        {
            GameAudioManager.Play(GameSfxCue.Warning);
            ShowFeedback(msg, GrimoireTheme.InkCrimson);
        }
        RefreshAll();
    }

    private void ShowFeedback(string msg, Color color)
    {
        if (_feedbackText == null) return;
        _feedbackText.text = msg ?? string.Empty;
        _feedbackText.color = color;
        _feedbackClearAt = Time.unscaledTime + 4.5f;
    }

    private void RefreshHudToggleButton()
    {
        if (_hudToggleText != null)
            _hudToggleText.text = GameLocalization.T("Events & Gifts [U]", "กิจกรรมและของขวัญ [U]");
        if (_hudNotifyDot != null)
            _hudNotifyDot.SetActive(DailyCheckInManager.HasAnyUnclaimedEventReward);
    }

    private void RefreshAll()
    {
        RefreshHudToggleButton();
        if (_headerTitleText == null) return;

        bool onNewbie = _activeTab == EventTab.NewbieGift;
        if (_checkInPageGo != null) _checkInPageGo.SetActive(!onNewbie);
        if (_newbiePageGo != null) _newbiePageGo.SetActive(onNewbie);

        if (_sidebarHeaderText != null)
            _sidebarHeaderText.text = GameLocalization.T("EVENTS", "กิจกรรม");
        if (_tabCheckInText != null)
            _tabCheckInText.text = GameLocalization.T("7-Day Check-In", "เช็คอิน 7 วัน");
        if (_tabNewbieText != null)
            _tabNewbieText.text = GameLocalization.T("Newbie Gift", "ของขวัญผู้เล่นใหม่");
        if (_tabCheckInDot != null)
            _tabCheckInDot.SetActive(DailyCheckInManager.HasUnclaimedTodayOrMissed);
        if (_tabNewbieDot != null)
            _tabNewbieDot.SetActive(!DailyCheckInManager.HasClaimedNewbieGift);

        if (_tabCheckInBg != null)
        {
            GrimoireTheme.ApplySliced(_tabCheckInBg, !onNewbie ? GrimoireTheme.GetRibbonRedSprite() : GrimoireTheme.GetBtnWoodNormal(), Color.white);
            if (_tabCheckInText != null) _tabCheckInText.color = !onNewbie ? GrimoireTheme.BrassGoldBright : GrimoireTheme.WaxSealText;
        }
        if (_tabNewbieBg != null)
        {
            GrimoireTheme.ApplySliced(_tabNewbieBg, onNewbie ? GrimoireTheme.GetRibbonRedSprite() : GrimoireTheme.GetBtnWoodNormal(), Color.white);
            if (_tabNewbieText != null) _tabNewbieText.color = onNewbie ? GrimoireTheme.BrassGoldBright : GrimoireTheme.WaxSealText;
        }

        int cycleNum = DailyCheckInManager.CycleNumber;
        int curDay = DailyCheckInManager.CurrentCycleDay;
        int claimedCount = DailyCheckInManager.ClaimedCount;

        int gold = PlayerCombat.Local != null && PlayerCombat.Local.IsSpawned ? PlayerCombat.Local.NetworkGold : 0;
        _goldBalanceText.text = GameLocalization.Tf("{0:N0} G", "{0:N0} G", gold);

        if (onNewbie)
        {
            _headerTitleText.text = GameLocalization.T("NEWBIE ADVENTURER GIFT", "ของขวัญต้อนรับผู้เล่นใหม่");
            _headerSubtitleText.text = GameLocalization.T(
                "One-time welcome supply pack for every new character  |  Free to claim!",
                "ชุดเสบียงเริ่มต้นฟรีสำหรับนักผจญภัยหน้าใหม่ (รับได้ 1 ครั้งต่อตัวละคร)");
            _footerHintText.text = GameLocalization.T(
                "Includes 3,000 G + Healing Potion x10 + Stamina Elixir x10  |  Press [U] anytime to toggle",
                "รับฟรีทันที 3,000 G + ยาเพิ่มเลือด x10 + ยาสเตมิน่า x10  |  กดปุ่ม [U] เปิดดูได้ตลอด");

            RefreshNewbieGiftPage();
            return;
        }

        _headerTitleText.text = GameLocalization.Tf(
            "7-DAY DAILY CHECK-IN  (Cycle #{0})",
            "กิจกรรมเช็คอินรายวัน 7 วัน  (รอบที่ {0})",
            cycleNum);
        _headerSubtitleText.text = GameLocalization.Tf(
            "Today: Day {0} / 7   |   Claimed: {1} / 7   |   Auto-resets after Day 7",
            "วันนี้: วันที่ {0} / 7   |   รับแล้ว: {1} / 7 วัน   |   ครบ 7 วันรีเซ็ตวนรอบใหม่ให้อัตโนมัติ",
            curDay, claimedCount);

        _footerHintText.text = GameLocalization.Tf(
            "Auto-opens once daily until claimed  |  Missed a day? Claim retroactively for {0:N0} G  |  Press [U] anytime to toggle",
            "เด้งเตือนรับรางวัลครั้งแรกของวันอัตโนมัติ  |  พลาดวันก่อนหน้ากดรับย้อนหลังได้ในราคา {0:N0} G  |  กดปุ่ม [U] เปิดดูได้ตลอด",
            DailyCheckInManager.RetroactiveClaimCostGold);

        for (int i = 0; i < DailyCheckInManager.TotalDays; i++)
        {
            var spec = DailyCheckInManager.Rewards[i];
            var st = DailyCheckInManager.GetDayState(i);
            bool isGrand = spec.isGrandPrize;

            _cardDayText[i].text = GameLocalization.T(spec.titleEn, spec.titleTh);

            // ดึงไอคอนจริงของไอเทมจาก HudIcons (ยาแดง / ยาสเตมิน่า / น้ำมันลับอาวุธ / หินตีบวก) พร้อม Tint ที่ถูกต้อง!
            ItemData primaryItem = !string.IsNullOrEmpty(spec.primaryItemId) ? ItemRegistry.Get(spec.primaryItemId) : null;
            Sprite itemSp = primaryItem != null ? HudIcons.GetForItem(primaryItem) : null;
            if (itemSp != null)
            {
                _cardIconImg[i].sprite = itemSp;
                _cardIconImg[i].color = HudIcons.GetIconTintColor(primaryItem);
            }
            else
            {
                _cardIconImg[i].sprite = GrimoireTheme.GetIconCoinGold() ?? GrimoireTheme.GetIconGoldBag();
                _cardIconImg[i].color = Color.white;
            }
            _cardQtyBadgeText[i].text = spec.primaryItemQty > 0 ? $"x{spec.primaryItemQty}" : "G";

            _cardGoldText[i].text = $"+{spec.rewardGold:N0} G";
            _cardRewardText[i].text = BuildCardRewardItemsText(spec);

            bool claimed = st == DailyCheckInDayState.Claimed;
            if (_cardDimOverlay[i] != null)
                _cardDimOverlay[i].gameObject.SetActive(claimed);

            if (st == DailyCheckInDayState.ClaimableToday)
            {
                GrimoireTheme.ApplySliced(_cardFrameImg[i], GrimoireTheme.GetSlotGoldSprite(), new Color(1.00f, 0.96f, 0.72f, 1f));
                _cardBgImg[i].color = isGrand ? new Color(0.28f, 0.18f, 0.10f, 0.98f) : new Color(0.99f, 0.95f, 0.80f, 0.98f);
                _cardActionBtn[i].interactable = true;
                GrimoireTheme.ApplySliced(_cardActionBtnImg[i], GrimoireTheme.GetRibbonGreenSprite(), Color.white);
                _cardActionBtnText[i].color = Color.white;
                _cardActionBtnText[i].text = GameLocalization.T("CLAIM FREE", "รับฟรีวันนี้");
            }
            else if (st == DailyCheckInDayState.MissedRetroactive)
            {
                GrimoireTheme.ApplySliced(_cardFrameImg[i], GrimoireTheme.GetSlotGoldSprite(), new Color(0.96f, 0.74f, 0.42f, 1f));
                _cardBgImg[i].color = isGrand ? new Color(0.24f, 0.15f, 0.10f, 0.96f) : new Color(0.94f, 0.87f, 0.75f, 0.96f);
                _cardActionBtn[i].interactable = true;
                GrimoireTheme.ApplySliced(_cardActionBtnImg[i], GrimoireTheme.GetBtnWoodNormal(), new Color(1f, 0.90f, 0.74f, 1f));
                _cardActionBtnText[i].color = gold >= DailyCheckInManager.RetroactiveClaimCostGold
                    ? GrimoireTheme.BrassGoldBright
                    : new Color(1f, 0.52f, 0.44f, 1f);
                _cardActionBtnText[i].text = GameLocalization.Tf(
                    "Makeup\n{0:N0} G",
                    "รับย้อนหลัง\n{0:N0} G",
                    DailyCheckInManager.RetroactiveClaimCostGold);
            }
            else if (claimed)
            {
                GrimoireTheme.ApplySliced(_cardFrameImg[i], GrimoireTheme.GetSlotBronzeSprite(), new Color(0.80f, 0.78f, 0.74f, 0.95f));
                _cardBgImg[i].color = isGrand ? new Color(0.18f, 0.13f, 0.09f, 0.95f) : new Color(0.86f, 0.82f, 0.73f, 0.95f);
                _cardActionBtn[i].interactable = false;
                GrimoireTheme.ApplySliced(_cardActionBtnImg[i], GrimoireTheme.GetRibbonGreenSprite(), new Color(0.55f, 0.72f, 0.58f, 0.92f));
                _cardActionBtnText[i].color = new Color(0.92f, 0.98f, 0.92f, 1f);
                _cardActionBtnText[i].text = GameLocalization.T("CLAIMED", "รับแล้ว");
            }
            else // LockedFuture
            {
                GrimoireTheme.ApplySliced(_cardFrameImg[i], isGrand ? GrimoireTheme.GetSlotGoldSprite() : GrimoireTheme.GetSlotBronzeSprite(), new Color(0.88f, 0.84f, 0.78f, 0.96f));
                _cardBgImg[i].color = isGrand ? new Color(0.22f, 0.14f, 0.09f, 0.96f) : new Color(0.93f, 0.88f, 0.78f, 0.95f);
                _cardActionBtn[i].interactable = false;
                GrimoireTheme.ApplySliced(_cardActionBtnImg[i], GrimoireTheme.GetBtnWoodDisabled(), new Color(0.85f, 0.82f, 0.78f, 0.96f));
                _cardActionBtnText[i].color = GrimoireTheme.ParchmentLight;
                _cardActionBtnText[i].text = GameLocalization.Tf("Day {0}", "วันที่ {0}", spec.dayNumber);
            }
        }
    }

    private void RefreshNewbieGiftPage()
    {
        if (_newbieBannerTitle != null)
            _newbieBannerTitle.text = GameLocalization.T("WELCOME, ADVENTURER! — STARTER SUPPLY PACK", "ยินดีต้อนรับนักผจญภัย! — ของขวัญเริ่มต้น");
        if (_newbieBannerDesc != null)
            _newbieBannerDesc.text = GameLocalization.T(
                "Claim your free Gold and Potions to kick off your journey in Kingdom of the Titans.",
                "รับเงินทุนและยาฟื้นฟูฟรี เพื่อช่วยให้เริ่มต้นผจญภัยได้อย่างราบรื่นและพร้อมลุยทันที");

        // Slot 0: 3,000 G
        if (_newbieRewardIcons[0] != null)
        {
            _newbieRewardIcons[0].sprite = GrimoireTheme.GetIconCoinGold() ?? GrimoireTheme.GetIconGoldBag();
            _newbieRewardIcons[0].color = Color.white;
        }
        if (_newbieRewardTitles[0] != null)
            _newbieRewardTitles[0].text = $"+{DailyCheckInManager.NewbieGiftGold:N0} G";
        if (_newbieRewardSubtitles[0] != null)
            _newbieRewardSubtitles[0].text = GameLocalization.T("Starter Gold\nFor gear, potions & waystones", "เงินทุนเริ่มต้น\nใช้ซื้อของและปลดล็อกจุดวาร์ป");

        // Slot 1: Healing Potion x10
        ItemData hpItem = ItemRegistry.Get(DailyCheckInManager.NewbieHealthPotionId);
        if (_newbieRewardIcons[1] != null)
        {
            _newbieRewardIcons[1].sprite = hpItem != null ? HudIcons.GetForItem(hpItem) : GrimoireTheme.GetIconHeart();
            _newbieRewardIcons[1].color = hpItem != null ? HudIcons.GetIconTintColor(hpItem) : Color.white;
        }
        if (_newbieRewardTitles[1] != null)
            _newbieRewardTitles[1].text = GameLocalization.Tf("Healing Potion x{0}", "ยาเพิ่มเลือด x{0}", DailyCheckInManager.NewbieHealthPotionQty);
        if (_newbieRewardSubtitles[1] != null)
            _newbieRewardSubtitles[1].text = GameLocalization.T("Restores HP quickly\nduring tough battles", "ฟื้นฟูพลังชีวิตอย่างรวดเร็ว\nระหว่างต่อสู้กับมอนและบอส");

        // Slot 2: Stamina Elixir x10
        ItemData staItem = ItemRegistry.Get(DailyCheckInManager.NewbieStaminaElixirId);
        if (_newbieRewardIcons[2] != null)
        {
            _newbieRewardIcons[2].sprite = staItem != null ? HudIcons.GetForItem(staItem) : GrimoireTheme.GetIconStamina();
            _newbieRewardIcons[2].color = staItem != null ? HudIcons.GetIconTintColor(staItem) : Color.white;
        }
        if (_newbieRewardTitles[2] != null)
            _newbieRewardTitles[2].text = GameLocalization.Tf("Stamina Elixir x{0}", "ยาสเตมิน่า x{0}", DailyCheckInManager.NewbieStaminaElixirQty);
        if (_newbieRewardSubtitles[2] != null)
            _newbieRewardSubtitles[2].text = GameLocalization.T("Restores Stamina for\ndodging, blocking & sprinting", "ฟื้นฟูสเตมิน่าทันที\nใช้กลิ้งหลบ บล็อก และวิ่ง");

        bool claimed = DailyCheckInManager.HasClaimedNewbieGift;
        if (_newbieClaimBtn != null)
            _newbieClaimBtn.interactable = !claimed;
        if (_newbieClaimBtnImg != null)
        {
            GrimoireTheme.ApplySliced(_newbieClaimBtnImg, GrimoireTheme.GetRibbonGreenSprite(),
                claimed ? new Color(0.55f, 0.72f, 0.58f, 0.92f) : Color.white);
        }
        if (_newbieClaimBtnText != null)
        {
            _newbieClaimBtnText.text = claimed
                ? GameLocalization.T("STARTER PACK CLAIMED", "รับของขวัญผู้เล่นใหม่เรียบร้อยแล้ว")
                : GameLocalization.T("CLAIM STARTER PACK (FREE)", "กดรับของขวัญผู้เล่นใหม่ (ฟรี)");
            _newbieClaimBtnText.color = claimed ? new Color(0.92f, 0.98f, 0.92f, 1f) : Color.white;
        }
    }

    private static string BuildCardRewardItemsText(DailyCheckInRewardSpec spec)
    {
        if (spec == null) return string.Empty;
        string txt = string.Empty;
        if (!string.IsNullOrEmpty(spec.primaryItemId) && spec.primaryItemQty > 0)
        {
            string n = DailyCheckInManager.GetLocalizedItemName(spec.primaryItemId, spec.primaryNameEn, spec.primaryNameTh);
            txt = $"{n}\nx{spec.primaryItemQty}";
        }
        if (!string.IsNullOrEmpty(spec.secondaryItemId) && spec.secondaryItemQty > 0)
        {
            string n2 = DailyCheckInManager.GetLocalizedItemName(spec.secondaryItemId, spec.secondaryNameEn, spec.secondaryNameTh);
            txt += $"\n{n2} x{spec.secondaryItemQty}";
        }
        return txt.Trim();
    }

    private static Text MakeText(string name, Transform parent, Font font, int size, FontStyle style, Color color, TextAnchor align)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
        go.transform.SetParent(parent, false);
        var txt = go.GetComponent<Text>();
        txt.font = font;
        txt.fontSize = size;
        txt.fontStyle = style;
        txt.color = color;
        txt.alignment = align;
        txt.supportRichText = true;
        txt.raycastTarget = false;
        GameLocalization.EnsureThaiVerticalSafe(txt);
        return txt;
    }

    private static void StretchFull(RectTransform rt, Vector2 sizeDelta)
    {
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.anchoredPosition = Vector2.zero;
        rt.sizeDelta = sizeDelta;
    }

    private static void AnchorTopLeft(RectTransform rt, float x, float y, float w, float h)
    {
        rt.anchorMin = new Vector2(0f, 1f);
        rt.anchorMax = new Vector2(0f, 1f);
        rt.pivot = new Vector2(0f, 1f);
        rt.anchoredPosition = new Vector2(x, y);
        rt.sizeDelta = new Vector2(w, h);
    }
}
