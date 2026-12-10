using System;
using System.Collections;
using System.Collections.Generic;
using Fusion;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;

/// <summary>
/// Partial class of PlayerCombat: EXP, gold, leveling, scaled stat allocation and persistence hooks. Pure cut-and-move preserving GUID 100%.
/// </summary>
public partial class PlayerCombat
{
    // ------------------------------------------------------------------ EXP, Gold, Leveling, Scaled Stat Allocation & Persistence

    public int GetStatPointValue(PlayerStatType statType)
    {
        if (!_isSpawned) return 0;
        return statType switch
        {
            PlayerStatType.STR => StatPointsSTR,
            PlayerStatType.VIT => StatPointsVIT,
            PlayerStatType.END => StatPointsEND,
            PlayerStatType.AGI => StatPointsAGI,
            _ => 0
        };
    }

    public static int GetAttributeUpgradePointCost(int currentStatValue)
    {
        return currentStatValue >= 10 ? 2 : 1;
    }

    /// <summary>
    /// คำนวณแต้มสเตตัสสะสมทั้งหมดที่ใช้เพื่ออัปเกรดค่าสเตตัส 1 ช่องจาก 0 จนถึง statValue
    /// (ช่วง 0->10 ใช้ 1 แต้ม/ขั้น, ตั้งแต่ 10 ขึ้นไปใช้ 2 แต้ม/ขั้น ตรงกับ GetAttributeUpgradePointCost)
    /// </summary>
    public static int GetCumulativePointsForStatValue(int statValue)
    {
        int v = Mathf.Max(0, statValue);
        int tier1 = Mathf.Min(v, 10);
        int tier2 = Mathf.Max(0, v - 10);
        return tier1 + tier2 * 2;
    }

    public static int GetAttributeUpgradeGoldCost(int currentStatValue)
    {
        // ปรับสมดุลค่าทองอัป Stat ให้สมเหตุสมผลและไม่แย่งเงินตีบวก Blacksmith ช่วงกลาง-ปลายเกม
        if (currentStatValue < 5) return 0;
        if (currentStatValue < 10) return 45;
        if (currentStatValue < 15) return 120;
        return 220 + (currentStatValue - 15) * 40;
    }

    public void AddGold(int amount, string source = "Reward")
    {
        if (!_isSpawned || amount <= 0) return;
        if (Object.HasStateAuthority)
        {
            long nextGold = (long)NetworkGold + amount;
            NetworkGold = (int)Math.Min(MaxSafeGold, Math.Max(0L, nextGold));
            ProgressionChanged?.Invoke();
            if (IsLocallyControlled) CombatHud.NotifyGoldGained(amount, source);
            PlayerSaveManager.RequestAutoSave($"AddGold_{source}");
            Debug.Log($"[PlayerCombat] +{amount} Gold from {source} (total={NetworkGold}).");
        }
        else if (IsLocallyControlled)
        {
            string safeSource = string.IsNullOrEmpty(source) ? "World" : (source.Length > 32 ? source.Substring(0, 32) : source);
            RPC_AddGold(amount, safeSource);
        }
    }

    [Rpc(RpcSources.InputAuthority, RpcTargets.StateAuthority)]
    public void RPC_AddGold(int amount, NetworkString<_32> source)
    {
        if (!Object.HasStateAuthority || amount <= 0) return;
        int clamped = Mathf.Min(amount, MaxSafeGold);
        AddGold(clamped, source.ToString());
    }

    public bool TrySpendGold(int amount)
    {
        if (!_isSpawned || amount < 0) return false;
        if (amount == 0) return true;
        if (NetworkGold < amount) return false;

        if (Object.HasStateAuthority)
        {
            NetworkGold = Mathf.Max(0, NetworkGold - amount);
            ProgressionChanged?.Invoke();
            PlayerSaveManager.RequestAutoSave("SpendGold");
            return true;
        }
        if (IsLocallyControlled)
        {
            RPC_SpendGold(amount);
            return true;
        }
        return false;
    }

    [Rpc(RpcSources.InputAuthority, RpcTargets.StateAuthority)]
    public void RPC_SpendGold(int amount)
    {
        if (!Object.HasStateAuthority || amount <= 0 || NetworkGold < amount) return;
        NetworkGold = Mathf.Max(0, NetworkGold - amount);
        ProgressionChanged?.Invoke();
        PlayerSaveManager.RequestAutoSave("SpendGold");
    }

    /// <summary>Awards EXP and automatically processes Level-Ups (+3 Stat Points per level).</summary>
    public void AddExperience(int amount)
    {
        if (!_isSpawned || amount <= 0) return;
        if (Object.HasStateAuthority)
        {
            ApplyExperienceAuthority(amount);
        }
        else if (IsLocallyControlled)
        {
            RPC_AddExperience(amount);
        }
    }

    [Rpc(RpcSources.InputAuthority, RpcTargets.StateAuthority)]
    public void RPC_AddExperience(int amount)
    {
        if (!Object.HasStateAuthority || amount <= 0) return;
        ApplyExperienceAuthority(amount);
    }

    /// <summary>
    /// คำนวณ EXP และการอัปเลเวลฝั่ง State Authority โดยล็อกเพดานสูงสุดที่ MaxLevel = 30
    /// เมื่อถึง Lv.30 จะหยุดสะสม EXP ทันที (NetworkExperience = 0) เพื่อแสดงสถานะ MAX
    /// </summary>
    private void ApplyExperienceAuthority(int amount)
    {
        int currentLvl = Mathf.Clamp(NetworkLevel, 1, MaxLevel);
        if (currentLvl >= MaxLevel)
        {
            // ถึงเพดาน Lv.30 แล้ว: คงเลเวลไว้ที่ 30 และล้าง EXP ส่วนเกินให้เป็น 0
            NetworkLevel = MaxLevel;
            NetworkExperience = 0;
            ProgressionChanged?.Invoke();
            return;
        }

        int exp = Mathf.Max(0, NetworkExperience) + amount;
        int lvl = currentLvl;
        int pointsGained = 0;

        while (lvl < MaxLevel && exp >= GetExpRequiredForNextLevel(lvl))
        {
            exp -= GetExpRequiredForNextLevel(lvl);
            lvl++;
            pointsGained += StatPointsPerLevel;
        }

        if (lvl >= MaxLevel)
        {
            lvl = MaxLevel;
            exp = 0;
        }

        bool leveledUp = lvl > NetworkLevel;
        NetworkExperience = exp;
        if (leveledUp)
        {
            NetworkLevel = lvl;
            NetworkUnspentStatPoints += pointsGained;
            NetworkHealth = MaxHealth;
            NetworkStamina = MaxStamina;
            Debug.Log($"[PlayerCombat] LEVEL UP! {name} reached Level {NetworkLevel}{(NetworkLevel >= MaxLevel ? " (MAX)" : "")} (+{pointsGained} Stat Points, total unspent={NetworkUnspentStatPoints}).");
        }
        ProgressionChanged?.Invoke();
        PlayerSaveManager.RequestAutoSave(leveledUp ? "LevelUp" : "AddExperience");
    }

    /// <summary>Allocates Stat Points + scaled Gold cost into STR, VIT, END, or AGI.</summary>
    public bool AllocateStatPoint(PlayerStatType statType)
    {
        if (!_isSpawned) return false;
        int curVal = GetStatPointValue(statType);
        if (!CanAllocateStat(statType, curVal, MaxStamina, HardMaxStaminaCap)) return false;
        int ptCost = GetAttributeUpgradePointCost(curVal);
        int goldCost = GetAttributeUpgradeGoldCost(curVal);
        if (NetworkUnspentStatPoints < ptCost || NetworkGold < goldCost) return false;

        if (Object.HasStateAuthority)
        {
            return ApplyAllocateStatAuthority(statType);
        }
        if (IsLocallyControlled)
        {
            RPC_AllocateStatPoint((int)statType);
            return true;
        }
        return false;
    }

    [Rpc(RpcSources.InputAuthority, RpcTargets.StateAuthority)]
    public void RPC_AllocateStatPoint(int statTypeInt)
    {
        if (!Object.HasStateAuthority) return;
        ApplyAllocateStatAuthority((PlayerStatType)statTypeInt);
    }

    private bool ApplyAllocateStatAuthority(PlayerStatType statType)
    {
        int curVal = GetStatPointValue(statType);
        if (!CanAllocateStat(statType, curVal, MaxStamina, HardMaxStaminaCap)) return false;
        int ptCost = GetAttributeUpgradePointCost(curVal);
        int goldCost = GetAttributeUpgradeGoldCost(curVal);

        if (NetworkUnspentStatPoints < ptCost || NetworkGold < goldCost) return false;

        int prevMaxHp = MaxHealth;
        float prevMaxSta = MaxStamina;

        NetworkUnspentStatPoints -= ptCost;
        NetworkGold -= goldCost;

        switch (statType)
        {
            case PlayerStatType.STR: StatPointsSTR++; break;
            case PlayerStatType.VIT: StatPointsVIT++; break;
            case PlayerStatType.END: StatPointsEND++; break;
            case PlayerStatType.AGI: StatPointsAGI++; break;
            default:
                NetworkUnspentStatPoints += ptCost;
                NetworkGold += goldCost;
                return false;
        }

        int hpDelta = MaxHealth - prevMaxHp;
        if (hpDelta > 0 && !IsDead) NetworkHealth = Mathf.Min(MaxHealth, NetworkHealth + hpDelta);

        float staDelta = MaxStamina - prevMaxSta;
        if (staDelta > 0f && !IsDead) NetworkStamina = Mathf.Min(MaxStamina, NetworkStamina + staDelta);

        Debug.Log($"[PlayerCombat] Allocated +1 {statType} (cost {ptCost}pt + {goldCost}g). STR={StatPointsSTR}, VIT={StatPointsVIT}, END={StatPointsEND}, AGI={StatPointsAGI}.");
        ProgressionChanged?.Invoke();
        PlayerSaveManager.RequestAutoSave($"Allocate_{statType}");
        return true;
    }

    /// <summary>
    /// ส่งออกข้อมูลตัวละครลงไฟล์เซฟ โดยควบคุมเลเวลไม่เกิน MaxLevel (30) และ Stamina ไม่เกินเพดาน 150
    /// </summary>
    public void ExportSaveData(PlayerSaveData data)
    {
        if (data == null || !_isSpawned) return;
        int clampedLvl = Mathf.Clamp(NetworkLevel, 1, MaxLevel);
        data.level = clampedLvl;
        data.experience = clampedLvl >= MaxLevel ? 0 : Mathf.Max(0, NetworkExperience);
        data.unspentStatPoints = Mathf.Max(0, NetworkUnspentStatPoints);
        data.statSTR = StatPointsSTR;
        data.statVIT = StatPointsVIT;
        data.statEND = StatPointsEND;
        data.statAGI = StatPointsAGI;
        data.gold = Mathf.Max(0, NetworkGold);
        data.currentHealth = Mathf.Clamp(NetworkHealth, 0, MaxHealth);
        data.currentStamina = Mathf.Clamp(NetworkStamina, 0f, MaxStamina);
    }

    /// <summary>
    /// นำข้อมูลจากไฟล์เซฟกลับมาใช้ โดยบังคับ Clamp เลเวลไม่เกิน MaxLevel = 30, ตรวจสอบงบแต้มสเตตัสไม่เกินแต้มจริงของเลเวลนั้น,
    /// และจำกัดเพดาน Gold / HP / Stamina เพื่อป้องกันการแก้ไขไฟล์เซฟโกงค่า
    /// </summary>
    public void ApplySaveData(PlayerSaveData data)
    {
        if (data == null || !_isSpawned) return;
        if (!Object.HasStateAuthority) return;

        int clampedLvl = Mathf.Clamp(data.level, 1, MaxLevel);
        int maxEarnedPoints = Mathf.Max(0, clampedLvl - 1) * StatPointsPerLevel;

        int str = Mathf.Clamp(data.statSTR, 0, MaxSingleStatValue);
        int vit = Mathf.Clamp(data.statVIT, 0, MaxSingleStatValue);
        int end = Mathf.Clamp(data.statEND, 0, MaxEndStatValue);
        int agi = Mathf.Clamp(data.statAGI, 0, MaxAgiStatValue);

        int rawSpentBeforeCap = GetCumulativePointsForStatValue(Mathf.Max(0, data.statSTR))
                              + GetCumulativePointsForStatValue(Mathf.Max(0, data.statVIT))
                              + GetCumulativePointsForStatValue(Mathf.Max(0, data.statEND))
                              + GetCumulativePointsForStatValue(Mathf.Max(0, data.statAGI));

        int spent = GetCumulativePointsForStatValue(str)
                  + GetCumulativePointsForStatValue(vit)
                  + GetCumulativePointsForStatValue(end)
                  + GetCumulativePointsForStatValue(agi);

        int refundedCapPoints = Mathf.Max(0, Mathf.Min(rawSpentBeforeCap, maxEarnedPoints) - spent);

        if (spent > maxEarnedPoints)
        {
            int rawSpent = spent;
            while (spent > maxEarnedPoints && (str > 0 || vit > 0 || end > 0 || agi > 0))
            {
                if (str >= vit && str >= end && str >= agi) str--;
                else if (vit >= str && vit >= end && vit >= agi) vit--;
                else if (end >= str && end >= vit && end >= agi) end--;
                else agi--;

                spent = GetCumulativePointsForStatValue(str)
                      + GetCumulativePointsForStatValue(vit)
                      + GetCumulativePointsForStatValue(end)
                      + GetCumulativePointsForStatValue(agi);
            }
            Debug.LogWarning($"[PlayerCombat] Save stat budget sanitized for Lv.{clampedLvl} (spent {rawSpent} > max {maxEarnedPoints}) -> STR={str}, VIT={vit}, END={end}, AGI={agi} (spent={spent}).");
        }

        int remainingBudget = Mathf.Max(0, maxEarnedPoints - spent);
        int clampedUnspent = Mathf.Clamp(data.unspentStatPoints + refundedCapPoints, 0, remainingBudget);
        if (data.unspentStatPoints > remainingBudget)
        {
            Debug.LogWarning($"[PlayerCombat] Save unspentStatPoints sanitized for Lv.{clampedLvl}: {data.unspentStatPoints} -> {clampedUnspent}.");
        }

        NetworkLevel = clampedLvl;
        NetworkExperience = clampedLvl >= MaxLevel
            ? 0
            : Mathf.Clamp(data.experience, 0, Mathf.Max(0, GetExpRequiredForNextLevel(clampedLvl) - 1));
        NetworkUnspentStatPoints = clampedUnspent;
        StatPointsSTR = str;
        StatPointsVIT = vit;
        StatPointsEND = end;
        StatPointsAGI = agi;
        NetworkGold = Mathf.Clamp(data.gold, 0, MaxSafeGold);
        NetworkHealth = Mathf.Clamp(NetworkHealth, 1, MaxHealth);
        NetworkStamina = Mathf.Clamp(NetworkStamina, 1f, MaxStamina);
        ProgressionChanged?.Invoke();
    }

    /// <summary>
    /// กำหนดค่า HP และ Stamina จากไฟล์เซฟหลังสวมใส่อุปกรณ์ครบแล้ว โดย Clamp ตาม MaxHealth และ MaxStamina (<= 150) ใหม่เสมอ
    /// </summary>
    public void ApplySaveHealthAndStamina(int savedHp, float savedStamina)
    {
        if (!_isSpawned || !Object.HasStateAuthority) return;
        NetworkHealth = savedHp > 0 ? Mathf.Clamp(savedHp, 1, MaxHealth) : MaxHealth;
        NetworkStamina = savedStamina > 0f ? Mathf.Clamp(savedStamina, 1f, MaxStamina) : MaxStamina;
        HealthChanged?.Invoke(NetworkHealth, MaxHealth);
        StaminaChanged?.Invoke(NetworkStamina, MaxStamina);
    }

    /// <summary>Syncs total equipped gear bonuses (Sword + Shield + Armor + Pants) and Shield Tier over Photon Fusion.</summary>
    public void ApplyEquipmentBonuses(int dmgBonus, int maxHpBonus, int maxStaBonus, int defBonus, float moveSpeedBonus, float critBonus, int shieldTier = -1, int shieldEnhancement = 0)
    {
        if (!_isSpawned) return;
        if (Object.HasStateAuthority)
        {
            SetEquipmentBonusesAuthority(dmgBonus, maxHpBonus, maxStaBonus, defBonus, moveSpeedBonus, critBonus, shieldTier, shieldEnhancement);
        }
        else if (IsLocallyControlled)
        {
            RPC_SyncEquipmentBonuses(dmgBonus, maxHpBonus, maxStaBonus, defBonus, moveSpeedBonus, critBonus, shieldTier, shieldEnhancement);
        }
    }

    [Rpc(RpcSources.InputAuthority, RpcTargets.StateAuthority)]
    public void RPC_SyncEquipmentBonuses(int dmgBonus, int maxHpBonus, int maxStaBonus, int defBonus, float moveSpeedBonus, float critBonus, int shieldTier, int shieldEnhancement)
    {
        if (!Object.HasStateAuthority) return;
        SetEquipmentBonusesAuthority(dmgBonus, maxHpBonus, maxStaBonus, defBonus, moveSpeedBonus, critBonus, shieldTier, shieldEnhancement);
    }

    private void SetEquipmentBonusesAuthority(int dmgBonus, int maxHpBonus, int maxStaBonus, int defBonus, float moveSpeedBonus, float critBonus, int shieldTier, int shieldEnhancement)
    {
        int prevMaxHp = MaxHealth;
        float prevMaxSta = MaxStamina;
        float prevMaxGuard = MaxGuardDurability;

        // บีบเพดานโบนัสอุปกรณ์ฝั่ง State Authority (ขยายรองรับ Mythic + Set Bonus + Awakening +15)
        NetworkGearDamageBonus = Mathf.Clamp(dmgBonus, 0, 450);
        NetworkGearMaxHealthBonus = Mathf.Clamp(maxHpBonus, 0, 3000);
        NetworkGearMaxStaminaBonus = Mathf.Clamp(maxStaBonus, 0, 180);
        NetworkGearDefenseBonus = Mathf.Clamp(defBonus, 0, 450);
        NetworkGearMoveSpeedBonus = Mathf.Clamp(moveSpeedBonus, 0f, 5f);
        NetworkGearCritBonus = Mathf.Clamp(critBonus, 0f, 1f);
        NetworkShieldTier = Mathf.Clamp(shieldTier, -1, 4);
        NetworkShieldEnhancement = Mathf.Clamp(shieldEnhancement, 0, EnhancementSystem.MaxEnhancementLevel);

        float guardDiff = MaxGuardDurability - prevMaxGuard;
        if (guardDiff > 0f && !IsDead && !IsGuardBroken)
            NetworkGuardDurability = Mathf.Min(MaxGuardDurability, NetworkGuardDurability + guardDiff);
        else if (NetworkGuardDurability > MaxGuardDurability)
            NetworkGuardDurability = MaxGuardDurability;

        int hpDiff = MaxHealth - prevMaxHp;
        if (hpDiff > 0 && !IsDead)
            NetworkHealth = Mathf.Min(MaxHealth, NetworkHealth + hpDiff);
        else if (NetworkHealth > MaxHealth)
            NetworkHealth = MaxHealth;

        float staDiff = MaxStamina - prevMaxSta;
        if (staDiff > 0f && !IsDead)
            NetworkStamina = Mathf.Min(MaxStamina, NetworkStamina + staDiff);
        else if (NetworkStamina > MaxStamina)
            NetworkStamina = MaxStamina;

        ProgressionChanged?.Invoke();
    }

    private void OnProgressionNetChanged()
    {
        if (!_isSpawned) return;
        ProgressionChanged?.Invoke();
        HealthChanged?.Invoke(NetworkHealth, MaxHealth);
        StaminaChanged?.Invoke(NetworkStamina, MaxStamina);
    }

    private bool _hasPendingVisualSync;
    private string _pendingVisualWeaponId = string.Empty;
    private string _pendingVisualShieldId = string.Empty;
    private string _pendingVisualArmorId = string.Empty;
    private string _pendingVisualPantsId = string.Empty;
    private byte _pendingVisualWeaponEnh;

    /// <summary>
    /// ซิงก์รหัสอุปกรณ์ที่สวมใส่ทั้ง 4 ช่อง + ระดับตีบวกอาวุธ ผ่าน Photon Fusion 2 เพื่อเปลี่ยนโมเดล 3D บนตัวละครทุกเครื่องในห้อง Co-op
    /// </summary>
    public void ApplyEquippedVisuals(string weaponId, string shieldId, string armorId, string pantsId, int weaponEnhancement)
    {
        string w = weaponId ?? string.Empty;
        string s = shieldId ?? string.Empty;
        string a = armorId ?? string.Empty;
        string p = pantsId ?? string.Empty;
        byte enh = (byte)Mathf.Clamp(weaponEnhancement, 0, EnhancementSystem.MaxEnhancementLevel);

        if (!_isSpawned)
        {
            _hasPendingVisualSync = true;
            _pendingVisualWeaponId = w;
            _pendingVisualShieldId = s;
            _pendingVisualArmorId = a;
            _pendingVisualPantsId = p;
            _pendingVisualWeaponEnh = enh;
            if (_equipmentVisuals == null) _equipmentVisuals = GetComponent<PlayerEquipmentVisuals>();
            _equipmentVisuals?.ApplyLoadout(w, s, a, p, enh, force: false);
            return;
        }

        _hasPendingVisualSync = false;
        if (Object.HasStateAuthority)
        {
            SetEquippedVisualsAuthority(w, s, a, p, enh);
        }
        else if (IsLocallyControlled)
        {
            RPC_SyncEquippedVisuals(w, s, a, p, enh);
        }
    }

    private void FlushPendingEquippedVisuals()
    {
        if (!_isSpawned || !_hasPendingVisualSync) return;
        _hasPendingVisualSync = false;
        ApplyEquippedVisuals(_pendingVisualWeaponId, _pendingVisualShieldId, _pendingVisualArmorId, _pendingVisualPantsId, _pendingVisualWeaponEnh);
    }

    [Rpc(RpcSources.InputAuthority, RpcTargets.StateAuthority)]
    public void RPC_SyncEquippedVisuals(NetworkString<_32> weaponId, NetworkString<_32> shieldId, NetworkString<_32> armorId, NetworkString<_32> pantsId, byte weaponEnhancement)
    {
        if (!Object.HasStateAuthority) return;
        SetEquippedVisualsAuthority(weaponId.Value, shieldId.Value, armorId.Value, pantsId.Value, weaponEnhancement);
    }

    private void SetEquippedVisualsAuthority(string weaponId, string shieldId, string armorId, string pantsId, byte weaponEnhancement)
    {
        NetworkEquippedWeaponId = weaponId ?? string.Empty;
        NetworkEquippedShieldId = shieldId ?? string.Empty;
        NetworkEquippedArmorId = armorId ?? string.Empty;
        NetworkEquippedPantsId = pantsId ?? string.Empty;
        NetworkWeaponEnhanceLevel = weaponEnhancement;
        RefreshEquippedVisualsFromNetwork(force: false);
    }

    private void OnEquippedVisualsNetChanged()
    {
        if (!_isSpawned) return;
        RefreshEquippedVisualsFromNetwork(force: false);
    }

    public void RefreshEquippedVisualsFromNetwork(bool force = false)
    {
        if (_equipmentVisuals == null)
            _equipmentVisuals = GetComponent<PlayerEquipmentVisuals>();
        if (_equipmentVisuals == null) return;

        _equipmentVisuals.ApplyAppearance(NetworkAppearanceCode, force: force);
        _equipmentVisuals.ApplyLoadout(
            NetworkEquippedWeaponId.Value,
            NetworkEquippedShieldId.Value,
            NetworkEquippedArmorId.Value,
            NetworkEquippedPantsId.Value,
            NetworkWeaponEnhanceLevel,
            force: force);
    }
}
