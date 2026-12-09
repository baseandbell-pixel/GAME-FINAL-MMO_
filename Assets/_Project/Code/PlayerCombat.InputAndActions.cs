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
/// Partial class of PlayerCombat: local input, stamina/SafeZone tick, attack chains and blocking state. Pure cut-and-move preserving GUID 100%.
/// </summary>
public partial class PlayerCombat
{
    // ------------------------------------------------------------------ 1. local input & stamina tick

    // ค่าคงที่ระบบฟื้นฟูเลือดอัตโนมัติ (SafeZone เร็ว + นอกเขตปลอดภัยค่อยๆ ฟื้นหลังจบการต่อสู้)
    public const float SafeZoneRegenPercentPerSec = 0.15f;
    public const float OutOfCombatRegenDelaySeconds = 4.5f;
    public const float OutOfCombatPvpRegenDelaySeconds = 8.0f;
    public const float OutOfCombatRegenPercentPerSec = 0.045f;
    public const float OutOfCombatRegenTickIntervalSeconds = 0.50f;
    private const float OutOfCombatMobThreatRangeSqr = 16f * 16f;
    private const float OutOfCombatBossThreatRangeSqr = 26f * 26f;

    // แฟล็กแจ้งผู้ฟัง (เช่น YeenVFXAutoIntegrator) ว่าการเพิ่ม HP รอบนี้มาจากการพักฟื้นอัตโนมัติ (SafeZone / หลังจบไฟต์) ไม่ใช่การดื่มยาเลือด
    public bool IsSafeZoneRegenTick { get; private set; }
    public bool IsOutOfCombatRegenActive { get; private set; }
    private float _safeZoneHpRegenCarry;
    private float _outOfCombatRegenTickTimer;
    private float _nextRegenThreatScanAt;
    private bool _cachedNearbyRegenThreat;

    /// <summary>
    /// คำนวณอัตราฟื้นฟู HP อัตโนมัติต่อวินาที (Pure helper สำหรับทั้ง Runtime และ EditMode Test):
    ///   - SafeZone: +15% MaxHP/วิ (ขั้นต่ำ 10 HP/วิ)
    ///   - หลังจบไฟต์นอก SafeZone (พ้นช่วงต่อสู้ >= 4.5 วิ, ไม่มีมอน/บอสไล่ล่าใกล้ตัว, ไม่อยู่ใน PvP cooldown):
    ///     ค่อยๆ เพิ่ม +4.5% MaxHP/วิ (ขั้นต่ำ 4 HP/วิ — ใช้เวลา ~20 วิจาก 10%->100%, ไม่เต็มทันทีและยังคงความสำคัญของยาเลือดในไฟต์)
    /// </summary>
    public static float ComputePassiveHpRegenPerSecond(
        int maxHealth,
        bool inSafeZone,
        bool isDead,
        float secondsSinceCombat,
        bool hasNearbyHostile,
        bool isInPvpCooldown,
        bool isActionBusy)
    {
        if (isDead || maxHealth <= 0) return 0f;
        if (inSafeZone) return Mathf.Max(10f, maxHealth * SafeZoneRegenPercentPerSec);
        if (isActionBusy || isInPvpCooldown || hasNearbyHostile) return 0f;
        if (secondsSinceCombat < OutOfCombatRegenDelaySeconds) return 0f;
        return Mathf.Max(4f, maxHealth * OutOfCombatRegenPercentPerSec);
    }

    private bool HasNearbyAggroedHostileCached(float now)
    {
        if (now < _nextRegenThreatScanAt) return _cachedNearbyRegenThreat;
        _nextRegenThreatScanAt = now + 0.25f;
        _cachedNearbyRegenThreat = false;

        Vector3 myPos = transform.position;
        var enemies = EnemyNPC.All;
        for (int i = 0; i < enemies.Count; i++)
        {
            var e = enemies[i];
            if (e == null || !e.IsAlive) continue;
            if (e.State != NpcState.Chasing && e.State != NpcState.Attacking) continue;
            Vector3 diff = e.transform.position - myPos;
            diff.y = 0f;
            float rangeSqr = e.IsBoss ? OutOfCombatBossThreatRangeSqr : OutOfCombatMobThreatRangeSqr;
            if (diff.sqrMagnitude <= rangeSqr)
            {
                _cachedNearbyRegenThreat = true;
                break;
            }
        }
        return _cachedNearbyRegenThreat;
    }

    public bool IsLocallyControlled =>
        Object != null && Object.IsValid &&
        (Object.HasInputAuthority || (Runner != null && Runner.GameMode == GameMode.Shared && Object.HasStateAuthority));

    public override void FixedUpdateNetwork()
    {
        if (!_isSpawned || !Object.HasStateAuthority) return;
        bool inSafe = SafeZone.IsPointInAnySafeZone(transform.position);
        IsInSafeZone = inSafe;

        // ระบบนับถอยหลัง 5 วินาทีเมื่อกดปิดโหมด PvP (ใช้ CurrentSyncedTime ให้ซิงก์ตรงกันทุกเครื่อง!)
        if (IsPvpFlagged && PvpDisableReadyAt > 0.1f && CurrentSyncedTime >= PvpDisableReadyAt)
        {
            IsPvpFlagged = false;
            PvpDisableReadyAt = 0f;
            if (IsLocallyControlled)
                PlayerStatusHud.Instance?.ShowToast(
                    GameLocalization.T("PvP Mode DISABLED (Safe from Players)", "ปิดโหมด PvP แล้ว (ปลอดภัยจากการโจมตีของผู้เล่น)"),
                    UITheme.JadeAccent, 2.8f);
        }

        // เมื่อเดินเข้าสู่เขตปลอดภัย (Comfort Zone) ให้เก็บดาบและปิดสถานะต่อสู้อัตโนมัติทันที
        if (inSafe && (IsWeaponDrawn || IsBlocking))
        {
            SetAuthorityWeaponDrawn(false);
        }

        // ฟื้นฟู HP อัตโนมัติอย่างนุ่มนวล:
        //   1) ใน SafeZone: +15% MaxHP/วิ (ฟื้นเร็วในเมือง)
        //   2) นอก SafeZone หลังจบการต่อสู้ (>= 4.5 วิ ไม่มีศัตรูไล่ล่า): +4.5% MaxHP/วิ (รวมส่งทุก 0.5 วิเพื่อประหยัด bandwidth Fusion 2!)
        int curMaxHp = MaxHealth;
        if (!IsDead && NetworkHealth < curMaxHp)
        {
            float now = Time.time;
            bool actionBusy = IsSkillCasting || IsHitWindowOpen || IsAttackLocked || IsDodging;
            bool pvpCooldown = IsPvpFlagged && LastPvpCombatTime > 0f && (now - LastPvpCombatTime < OutOfCombatPvpRegenDelaySeconds);
            float sinceCombat = Mathf.Max(0f, now - _lastCombatActivityTime);
            bool nearbyThreat = !inSafe && !actionBusy && !pvpCooldown && sinceCombat >= OutOfCombatRegenDelaySeconds
                && HasNearbyAggroedHostileCached(now);

            float healPerSec = ComputePassiveHpRegenPerSecond(
                curMaxHp, inSafe, IsDead, sinceCombat, nearbyThreat, pvpCooldown, actionBusy);

            if (healPerSec > 0f)
            {
                IsOutOfCombatRegenActive = !inSafe;
                _safeZoneHpRegenCarry += healPerSec * Runner.DeltaTime;
                _outOfCombatRegenTickTimer += Runner.DeltaTime;

                bool readyToApply = inSafe
                    ? (_safeZoneHpRegenCarry >= 1f)
                    : (_outOfCombatRegenTickTimer >= OutOfCombatRegenTickIntervalSeconds || NetworkHealth + Mathf.FloorToInt(_safeZoneHpRegenCarry) >= curMaxHp);

                if (readyToApply)
                {
                    int wholeHeal = Mathf.FloorToInt(_safeZoneHpRegenCarry);
                    if (wholeHeal > 0)
                    {
                        _safeZoneHpRegenCarry -= wholeHeal;
                        _outOfCombatRegenTickTimer = 0f;
                        IsSafeZoneRegenTick = true;
                        try
                        {
                            NetworkHealth = Mathf.Min(curMaxHp, NetworkHealth + wholeHeal);
                            HealthChanged?.Invoke(NetworkHealth, curMaxHp);
                        }
                        finally
                        {
                            IsSafeZoneRegenTick = false;
                        }
                    }
                }
            }
            else
            {
                IsOutOfCombatRegenActive = false;
                _safeZoneHpRegenCarry = 0f;
                _outOfCombatRegenTickTimer = 0f;
            }
        }
        else
        {
            IsOutOfCombatRegenActive = false;
            _safeZoneHpRegenCarry = 0f;
            _outOfCombatRegenTickTimer = 0f;
        }

        TickStaminaRegen(Runner.DeltaTime);
        TickGuardDurabilityRegen(Runner.DeltaTime);
    }

    private void Update()
    {
        if (_blockVfxRoot != null && _blockVfxRoot.activeSelf)
        {
            bool parryFlash = Time.time < _parryFlashUntil;
            if (_blockDome != null)
            {
                float s = parryFlash ? 1.22f : (1f + Mathf.Sin(Time.time * 6f) * 0.035f);
                _blockDome.localScale = new Vector3(1.35f * s, 1.65f * s, 1.15f * s);
                if (_blockDomeRenderer == null) _blockDomeRenderer = _blockDome.GetComponent<Renderer>();
                if (_blockDomeRenderer != null)
                {
                    _blockDomeMpb ??= new MaterialPropertyBlock();
                    Color shieldColor = parryFlash
                        ? new Color(1.0f, 0.92f, 0.35f, 0.55f)
                        : (IsInParryWindow ? new Color(0.32f, 0.98f, 1.0f, 0.34f) : new Color(0.18f, 0.72f, 1.0f, 0.24f));
                    _blockDomeMpb.SetColor("_BaseColor", shieldColor);
                    _blockDomeMpb.SetColor("_Color", shieldColor);
                    _blockDomeRenderer.SetPropertyBlock(_blockDomeMpb);
                }
            }
            if (_blockRing != null)
            {
                float r = parryFlash ? 2.25f : (1.65f + Mathf.Sin(Time.time * 4.5f) * 0.08f);
                _blockRing.localScale = new Vector3(r, 0.02f, r);
            }
        }

        if (!_isSpawned) return;

        if (Object.HasStateAuthority)
        {
            int curBuff = Time.time < _attackBuffUntil ? _attackBuffBonus : 0;
            if (NetworkAttackBuffBonus != curBuff) NetworkAttackBuffBonus = curBuff;
            bool parryReady = Time.time <= _parryCounterReadyUntil;
            if ((bool)NetworkParryCounterReady != parryReady) NetworkParryCounterReady = parryReady;
        }

        if (Object.HasStateAuthority && IsHitWindowOpen && !IsDead)
        {
            PollActiveWeaponHits();
        }

        if (!IsLocallyControlled) return;

        if (IsDead)
        {
            _bufferedUntil = -1f;
            _attackActionLockUntil = -100f;
            SetBlockingInput(false);
            return;
        }

        // ตรวจจับปุ่ม [1] สำหรับชักดาบ / เก็บดาบด้วยตนเองนอกเขตปลอดภัย
        if (PollWeaponTogglePressed())
        {
            if (FishingController.IsFishingModeActive)
                FishingController.ExitLocalFishingMode();
            else
                TryToggleWeaponDraw();
        }

        if (FishingController.IsFishingModeActive)
        {
            _bufferedUntil = -1f;
            SetBlockingInput(false);
            return;
        }

        if (PollDodgePressed())
        {
            TryRequestDodge();
        }

        bool inSafeNow = IsInSafeZone || SafeZone.IsPointInAnySafeZone(transform.position);
        if (inSafeNow && IsAttackLocked)
            _attackActionLockUntil = -100f;

        if (Application.isFocused && Time.time >= _overrideBlockUntil)
        {
            bool blockPressedNow = PollBlockJustPressed();
            if (blockPressedNow && !inSafeNow && !IsWeaponDrawn && IsMageCaster && !IsAttackLocked)
                TrySetWeaponDrawn(true);
            // กด [F] ตั้งการ์ดใช้ระบบความคงทนโล่ตาม Tier (Where Winds Meet) — ไม่ใช้ Stamina และไม่ถูกบล็อกเมื่อ Stamina หมด!
            bool hasGuardIntegrity = !IsGuardBrokenNow && CurrentGuardDurability > 0.5f;
            bool wantBlock = !IsDodging && !IsSkillCasting && !IsAttackLocked &&
                             !inSafeNow && (IsWeaponDrawn || IsMageCaster) && hasGuardIntegrity && PollBlockHeld();
            if (blockPressedNow && !inSafeNow && !IsWeaponDrawn && !IsMageCaster)
            {
                NotifyWeaponMustBeDrawn();
            }
            else if (blockPressedNow && !inSafeNow && IsGuardBrokenNow)
            {
                FloatingDamagePopup.SpawnWarning(
                    transform.position + Vector3.up * 2.15f,
                    GameLocalization.T("GUARD RECOVERING!", "โล่กำลังฟื้นความคงทน!"),
                    new Color(1f, 0.52f, 0.24f, 1f));
            }
            SetBlockingInput(wantBlock);
        }

        // ระบบจับจังหวะคอมโบแบบ Action-RPG (Precision Rhythm Window):
        //   - รับบัฟเฟอร์เฉพาะช่วง 0.16 วินาทีท้ายท่า หรือเมื่อจบอนิเมชันแล้ว (กดรัวมั่วตั้งแต่ต้นท่าจะไม่ต่อให้!)
        //   - ตรวจ Stamina จริง + สถานะ Exhausted ไม่ให้สแปมตีตอน Stamina หมด
        const float rhythmBufferWindow = 0.16f;
        if (PollAttackPressed())
        {
            if (inSafeNow)
            {
                NotifySafeZoneWeaponsDisabled();
            }
            else if (!IsWeaponDrawn && !IsMageCaster)
            {
                NotifyWeaponMustBeDrawn();
            }
            else if (IsExhausted || (!GmInfiniteStamina && CurrentStamina + 0.01f < MinAttackStaminaCost))
            {
                NotifyExhaustedStamina();
            }
            else if (Time.time >= _nextLocalAttackTime - rhythmBufferWindow)
            {
                if (!IsWeaponDrawn && IsMageCaster) TrySetWeaponDrawn(true);
                _bufferedUntil = Time.time + rhythmBufferWindow;
                _bufferedHeavy = false;
            }
        }
        else if (PollHeavyAttackPressed())
        {
            if (inSafeNow)
            {
                NotifySafeZoneWeaponsDisabled();
            }
            else if (!IsWeaponDrawn && !IsMageCaster)
            {
                NotifyWeaponMustBeDrawn();
            }
            else if (IsExhausted || (!GmInfiniteStamina && CurrentStamina + 0.01f < GetAttackStaminaCost(PlayerAttackKind.HeavyCombo, 1)))
            {
                NotifyExhaustedStamina();
            }
            else if (Time.time >= _nextLocalAttackTime - rhythmBufferWindow)
            {
                if (!IsWeaponDrawn && IsMageCaster) TrySetWeaponDrawn(true);
                _bufferedUntil = Time.time + rhythmBufferWindow;
                _bufferedHeavy = true;
            }
        }

        if (_bufferedUntil >= Time.time && Time.time >= _nextLocalAttackTime && !IsDodging && !IsSkillCasting && !IsAttackLocked)
        {
            _bufferedUntil = -1f;
            if (CanAttack)
            {
                if (_localBlockingSent) SetBlockingInput(false);
                if (_bufferedHeavy)
                    TryRequestAttackKind(ResolveContextualHeavyAttackKind());
                else
                    TryRequestAttack();
            }
        }
    }

    private void TickStaminaRegen(float dt)
    {
        if (IsDead) return;

        // ภายในเขตปลอดภัย (SafeZone): วิ่ง/กระโดด/กลิ้งหลบฟรี 100% — ล้างอาการหอบและคง Stamina เต็มทันที
        if (IsInSafeZoneNow)
        {
            IsStaminaExhausted = false;
            _sprintExhaustedCooldown = false;
            float safeCap = MaxStamina;
            if (NetworkStamina < safeCap)
                NetworkStamina = Mathf.Min(safeCap, NetworkStamina + Mathf.Max(45f, TotalStaminaRegenRate * 2.5f) * dt);
            return;
        }

        bool sprinting = _capsule != null && _capsule.IsSprinting;
        bool freeSprint = IsFreeExplorationSprintActive;
        // หยุดการฟื้น Stamina เฉพาะระหว่างออกท่าโจมตี/ร่ายสกิล/กลิ้ง/วิ่งสู้จริง (การกด [F] บล็อกไม่กินและไม่แช่ Stamina!)
        if ((sprinting && !freeSprint) || IsDodging || IsHitWindowOpen || IsAttackLocked || IsSkillCasting) return;
        // สำคัญ: ห้ามข้าม staminaRegenDelay แม้จะอยู่นอกการต่อสู้ (กันบั๊กตีหุ่นซ้อมหรือมอนก่อน Aggro แล้ว Stamina เด้งกลับในเฟรมถัดไป!)
        if (Time.time < _nextStaminaRegenTime) return;

        float cap = MaxStamina;
        if (NetworkStamina < cap)
        {
            // หากติดหอบ (Exhausted) ฟื้นตัวช้าลงเล็กน้อยในจังหวะพักหายใจ ก่อนปลดล็อกเมื่อฟื้นถึง 30%
            float regenRate = IsStaminaExhausted ? (TotalStaminaRegenRate * 0.85f) : TotalStaminaRegenRate;
            NetworkStamina = Mathf.Min(cap, NetworkStamina + regenRate * dt);
            float recoverThreshold = Mathf.Max(24f, cap * 0.30f);
            if (IsStaminaExhausted && NetworkStamina >= recoverThreshold)
            {
                IsStaminaExhausted = false;
                _sprintExhaustedCooldown = false;
            }
            else if (!IsStaminaExhausted && _sprintExhaustedCooldown && NetworkStamina >= 18f)
            {
                _sprintExhaustedCooldown = false;
            }
        }
        else if (IsStaminaExhausted)
        {
            IsStaminaExhausted = false;
            _sprintExhaustedCooldown = false;
        }
    }

    /// <summary>
    /// ฟื้นฟูความคงทนโล่ (Where Winds Meet Guard Durability) เมื่อลดการ์ด [F] ลงแล้วครบเวลาหน่วง
    /// เมื่อโล่แตก (IsGuardBroken) จะต้องฟื้นความคงทนถึง 35% ก่อนจึงจะยกบล็อกใหม่ได้
    /// </summary>
    private void TickGuardDurabilityRegen(float dt)
    {
        if (IsDead) return;
        float cap = MaxGuardDurability;

        if (IsInSafeZoneNow)
        {
            IsGuardBroken = false;
            if (NetworkGuardDurability < cap)
                NetworkGuardDurability = cap;
            return;
        }

        if (IsBlocking) return;
        if (Time.time < _nextGuardRegenTime) return;

        if (NetworkGuardDurability < cap)
        {
            float rate = GuardRegenRate * (IsGuardBroken ? 0.85f : 1f);
            NetworkGuardDurability = Mathf.Min(cap, NetworkGuardDurability + rate * dt);
            if (IsGuardBroken && NetworkGuardDurability >= cap * 0.35f)
            {
                IsGuardBroken = false;
            }
        }
        else if (IsGuardBroken)
        {
            IsGuardBroken = false;
        }
    }

    public bool ConsumeSprintStamina(float dt)
    {
        if (!_isSpawned || IsDead) return false;

        if (GmInfiniteStamina)
        {
            _sprintExhaustedCooldown = false;
            if (Object.HasStateAuthority) NetworkStamina = MaxStamina;
            return true;
        }

        // วิ่ง Sprint ฟรีเมื่ออยู่ใน SafeZone หรืออยู่นอกการต่อสู้ (Out-of-Combat) เพื่อสำรวจแผนที่ FinalTestv1 ได้ไม่เหนื่อย
        if (IsFreeExplorationSprintActive)
        {
            _sprintExhaustedCooldown = false;
            return true;
        }

        if (_sprintExhaustedCooldown || NetworkStamina <= 0f)
        {
            _sprintExhaustedCooldown = true;
            return false;
        }

        if (Object.HasStateAuthority)
        {
            float cost = sprintStaminaPerSecond * dt;
            NetworkStamina = Mathf.Max(0f, NetworkStamina - cost);
            _nextStaminaRegenTime = Time.time + staminaRegenDelay;
            if (NetworkStamina <= 0.01f)
            {
                NetworkStamina = 0f;
                _sprintExhaustedCooldown = true;
                return false;
            }
        }
        return NetworkStamina > 0f;
    }

    private bool TryConsumeAuthorityStamina(float cost, bool requireFullCost = true)
    {
        if (!Object.HasStateAuthority) return false;
        if (GmInfiniteStamina)
        {
            NetworkStamina = MaxStamina;
            IsStaminaExhausted = false;
            _sprintExhaustedCooldown = false;
            return true;
        }
        if (IsStaminaExhausted || NetworkStamina <= 0.01f) return false;
        if (requireFullCost && NetworkStamina + 0.01f < cost) return false;

        NetworkStamina = Mathf.Max(0f, NetworkStamina - cost);
        // หลังใช้ Stamina ทุกครั้งต้องรอหน่วงเวลาฟื้นฟูจริง; หากหมดเกลี้ยงจะติดสถานะ Exhausted (หอบ 2.0 วิ + ต้องฟื้นถึง 30%)!
        if (NetworkStamina <= 0.5f)
        {
            NetworkStamina = 0f;
            IsStaminaExhausted = true;
            _sprintExhaustedCooldown = true;
            _nextStaminaRegenTime = Time.time + 2.0f;
            if (IsLocallyControlled) NotifyExhaustedStamina();
        }
        else
        {
            _nextStaminaRegenTime = Time.time + Mathf.Max(1.30f, staminaRegenDelay);
        }
        return true;
    }

    public bool TryConsumeStaminaForSkill(float cost)
    {
        if (!_isSpawned || !Object.HasStateAuthority || IsDead) return false;
        if (GmInfiniteStamina)
        {
            NetworkStamina = MaxStamina;
            IsStaminaExhausted = false;
            _sprintExhaustedCooldown = false;
            return true;
        }
        if (cost <= 0f) return true;
        if (IsStaminaExhausted || NetworkStamina + 0.01f < cost) return false;
        return TryConsumeAuthorityStamina(cost, requireFullCost: true);
    }

    public void MarkCombatActivity()
    {
        _lastCombatActivityTime = Time.time;
    }

    public void TriggerLocalHitFeedback(float hitStopDur, float shakeAmp, float shakeDur)
    {
        TriggerLocalDirectionalHitFeedback(Vector3.zero, hitStopDur, shakeAmp, shakeDur, 0f);
    }

    public void TriggerLocalDirectionalHitFeedback(Vector3 worldImpulseDir, float hitStopDur, float shakeAmp, float shakeDur, float fovPunchDegrees = 0f)
    {
        if (!IsLocallyControlled) return;
        if (enableCombatHitStop && hitStopDur > 0f)
            _animationDriver?.TriggerHitStop(hitStopDur, 0.06f);
        if (enableCameraShake && shakeAmp > 0f)
            PlayerFollowCamera.ShakeActiveDirectional(worldImpulseDir, shakeAmp, shakeDur, fovPunchDegrees);
    }

    public void SetStamina(float value)
    {
        if (!_isSpawned || !Object.HasStateAuthority) return;
        NetworkStamina = Mathf.Clamp(value, 0f, MaxStamina);
        if (NetworkStamina <= 0.5f)
        {
            IsStaminaExhausted = true;
            _sprintExhaustedCooldown = true;
            _nextStaminaRegenTime = Time.time + 2.0f;
        }
        else if (NetworkStamina >= Mathf.Max(24f, MaxStamina * 0.30f))
        {
            IsStaminaExhausted = false;
            _sprintExhaustedCooldown = false;
        }
    }

    public void RestoreStamina(float amount)
    {
        if (!_isSpawned || !Object.HasStateAuthority || IsDead || amount <= 0f) return;
        float before = NetworkStamina;
        NetworkStamina = Mathf.Min(MaxStamina, NetworkStamina + amount);
        IsStaminaExhausted = false;
        _sprintExhaustedCooldown = false;
        Debug.Log($"[PlayerCombat] Restored {NetworkStamina - before:0} Stamina ({before:0} -> {NetworkStamina:0}/{MaxStamina:0}).");
    }

    public void ApplyAttackBuff(int bonusDamage, float durationSeconds)
    {
        if (bonusDamage <= 0 || durationSeconds <= 0f) return;
        _attackBuffBonus = Mathf.Clamp(bonusDamage, 1, 35);
        _attackBuffUntil = Time.time + Mathf.Clamp(durationSeconds, 1f, 300f);
        if (_isSpawned && Object.HasStateAuthority)
            NetworkAttackBuffBonus = _attackBuffBonus;
        ProgressionChanged?.Invoke();
        GameDebug.Log($"[PlayerCombat] Applied +{_attackBuffBonus} Attack Buff for {durationSeconds:0}s.");
    }

    /// <summary>
    /// ตรวจจับการกดปุ่มโจมตีปกติ (คลิกซ้าย Mouse Left Button)
    /// </summary>
    private static bool PollAttackPressed()
    {
        if (!Application.isFocused || GameplayInput.IsBlocked) return false;

        var mouse = Mouse.current;
        if (mouse == null || !mouse.leftButton.wasPressedThisFrame) return false;

        if (EventSystem.current != null && EventSystem.current.IsPointerOverGameObject()) return false;

        return true;
    }

    /// <summary>
    /// ตรวจจับการกดปุ่มโจมตีหนัก (คลิกขวา RMB; หรือ fallback เป็นปุ่ม R เมื่อเปิดโหมดคลิกขวาค้างเพื่อหันกล้อง)
    /// เพื่อสั่งท่า Heavy Slash / Heavy Arcane Bolt / Run Heavy / Jump Heavy
    /// </summary>
    private static bool PollHeavyAttackPressed()
    {
        if (!Application.isFocused || GameplayInput.IsBlocked) return false;
        if (EventSystem.current != null && EventSystem.current.IsPointerOverGameObject()) return false;

        var kb = Keyboard.current;
        if (GameUserSettings.HoldRightMouseToLook)
        {
            return kb != null && kb.rKey.wasPressedThisFrame && !IsAnyTextFieldFocused();
        }

        if (kb != null && (kb.leftAltKey.isPressed || kb.rightAltKey.isPressed))
            return false;
        if (Cursor.lockState != CursorLockMode.Locked)
            return false;

        var mouse = Mouse.current;
        return mouse != null && mouse.rightButton.wasPressedThisFrame;
    }

    // ปุ่มควบคุมมาตรฐานของระบบต่อสู้ (Block/Parry = F เท่านั้น ตัด Alt ออก, Dodge = Left Ctrl เพื่อไม่ชนกับ Spacebar กระโดด)
    public const Key BlockParryKey = Key.F;
    public const Key DodgeKey = Key.LeftCtrl;

    /// <summary>
    /// ตรวจจับการกดค้างปุ่มตั้งการ์ด/ปัดป้อง (ปุ่ม F เท่านั้น — ตัด LeftAlt / RightAlt และปุ่มเมาส์ออกทั้งหมด)
    /// </summary>
    private static bool PollBlockHeld()
    {
        if (!Application.isFocused || GameplayInput.IsBlocked || IsAnyTextFieldFocused()) return false;

        return GameUserSettings.IsPressed(GameKeyAction.GuardParry);
    }

    /// <summary>
    /// ตรวจจับปุ่มกลิ้งหลบ (Left Ctrl เท่านั้น — ยกเลิก Spacebar เพราะย้าย Spacebar ไปเป็นปุ่มกระโดด Jump แล้ว)
    /// </summary>
    private static bool PollDodgePressed()
    {
        if (!Application.isFocused || GameplayInput.IsBlocked || IsAnyTextFieldFocused()) return false;

        var kb = Keyboard.current;
        return kb != null && kb.leftCtrlKey.wasPressedThisFrame;
    }

    /// <summary>
    /// ตรวจจับปุ่มสลับชักดาบ / เก็บดาบ (ค่าเริ่มต้น [1] — ปรับปุ่มได้ใน Settings → Keybinds)
    /// </summary>
    private static bool PollWeaponTogglePressed()
    {
        if (!Application.isFocused || GameplayInput.IsBlocked || IsAnyTextFieldFocused()) return false;
        if (InventoryUI.Instance != null && InventoryUI.Instance.IsOpen) return false;
        if (MapManager.Instance != null && MapManager.Instance.IsWorldMapOpen) return false;
        if (CoopChatUI.Instance != null && CoopChatUI.Instance.IsQuickPingOpen) return false;

        if (GameUserSettings.WasPressedThisFrame(GameKeyAction.DrawWeapon)) return true;
        var kb = Keyboard.current;
        return kb != null && GameUserSettings.GetKey(GameKeyAction.DrawWeapon) == Key.Digit1 && kb.numpad1Key.wasPressedThisFrame;
    }

    /// <summary>
    /// ตรวจจับจังหวะกดปุ่มบล็อกครั้งแรกในเฟรมนี้ (ค่าเริ่มต้น [F] — ปรับปุ่มได้ใน Settings → Keybinds)
    /// </summary>
    private static bool PollBlockJustPressed()
    {
        if (!Application.isFocused || GameplayInput.IsBlocked || IsAnyTextFieldFocused()) return false;
        return GameUserSettings.WasPressedThisFrame(GameKeyAction.GuardParry);
    }

    /// <summary>
    /// ตรวจสอบว่าผู้เล่นกำลังพิมพ์ในช่อง InputField หรือไม่ เพื่อไม่ให้ปุ่มลัดทำงานชนกับการพิมพ์
    /// </summary>
    private static bool IsAnyTextFieldFocused()
    {
        if (EventSystem.current == null) return false;
        var selected = EventSystem.current.currentSelectedGameObject;
        if (selected == null) return false;
        return selected.GetComponent<TMP_InputField>() != null || selected.GetComponent<UnityEngine.UI.InputField>() != null;
    }

    /// <summary>
    /// แสดงข้อความแจ้งเตือนแบบหน่วงเวลาให้กด [1] ชักดาบก่อนโจมตีหรือตั้งการ์ด
    /// </summary>
    public void NotifyWeaponMustBeDrawn()
    {
        if (Time.unscaledTime - _lastSheathedPromptTime < 1.4f) return;
        _lastSheathedPromptTime = Time.unscaledTime;
        string msg = GameLocalization.T(
            "Press [1] to Draw GreatSword before attacking!",
            "กด [1] ชักดาบก่อนโจมตี!");
        PlayerStatusHud.Instance?.ShowToast(msg, new Color(1f, 0.84f, 0.25f), 2.2f);
        Debug.Log($"[PlayerCombat] Combat action blocked while sheathed: {msg}");
    }

    public void NotifySafeZoneWeaponsDisabled()
    {
        if (Time.unscaledTime - _lastSafeZonePromptTime < 1.4f) return;
        _lastSafeZonePromptTime = Time.unscaledTime;
        PlayerStatusHud.Instance?.ShowToast("Comfort Zone: Weapons Disabled", new Color(0.32f, 0.96f, 0.72f), 2.0f);
    }

    /// <summary>
    /// สลับสถานะชักดาบ / เก็บดาบด้วยตนเอง (เรียกจากปุ่ม [1] หรือสคริปต์ทดสอบ)
    /// </summary>
    public bool TryToggleWeaponDraw()
    {
        return TrySetWeaponDrawn(!IsWeaponDrawn);
    }

    /// <summary>
    /// สั่งเปลี่ยนสถานะชักดาบ (true) หรือเก็บดาบ (false) พร้อมซิงก์ผ่าน Photon Fusion ไปยังทุกเครื่อง
    /// </summary>
    public bool TrySetWeaponDrawn(bool drawn)
    {
        if (!_isSpawned || !IsLocallyControlled || IsDead || IsSkillCasting) return false;
        if (drawn && FishingController.IsFishingModeActive) return false;
        if (Time.time < _nextWeaponToggleTime) return false;

        bool inSafe = IsInSafeZone || SafeZone.IsPointInAnySafeZone(transform.position);
        if (drawn && inSafe)
        {
            NotifySafeZoneWeaponsDisabled();
            return false;
        }

        if (IsWeaponDrawn == drawn) return false;

        _nextWeaponToggleTime = Time.time + 0.32f;
        _bufferedUntil = -1f;
        if (!drawn && _localBlockingSent) SetBlockingInput(false);

        if (Object.HasStateAuthority)
            SetAuthorityWeaponDrawn(drawn);
        else
            RPC_SetWeaponDrawn(drawn);

        return true;
    }

    [Rpc(RpcSources.InputAuthority, RpcTargets.StateAuthority)]
    public void RPC_SetWeaponDrawn(NetworkBool drawn)
    {
        if (!Object.HasStateAuthority) return;
        SetAuthorityWeaponDrawn(drawn);
    }

    /// <summary>
    /// อัปเดตสถานะการชักดาบฝั่ง State Authority (บังคับเก็บดาบเสมอหากอยู่ในเขตปลอดภัยหรือตาย)
    /// </summary>
    private void SetAuthorityWeaponDrawn(bool wantDrawn)
    {
        if (!Object.HasStateAuthority) return;

        bool inSafe = IsInSafeZone || SafeZone.IsPointInAnySafeZone(transform.position);
        bool effectiveDrawn = !IsDead && !inSafe && wantDrawn;

        if (!effectiveDrawn)
        {
            if (IsBlocking) SetAuthorityBlockingState(false);
            if (IsHitWindowOpen) CloseHitWindow();
        }

        if (IsWeaponDrawn == effectiveDrawn) return;

        IsWeaponDrawn = effectiveDrawn;
        Debug.Log($"[PlayerCombat] Weapon stance changed -> {(effectiveDrawn ? "DRAWN (Combat Ready)" : "SHEATHED (Exploration Mode)")}.");
    }

    /// <summary>
    /// Callback บนทุกเครื่องเมื่อค่า Networked IsWeaponDrawn เปลี่ยนแปลง (อัปเดตแอนิเมชันและแจ้ง Event ให้ทีม UI/Audio)
    /// </summary>
    private void OnWeaponDrawnChanged()
    {
        if (!_isSpawned) return;
        bool drawn = IsWeaponDrawn && !IsInSafeZone && !IsDead;
        _animationDriver?.NotifyWeaponDrawnChanged(drawn);
        WeaponDrawnChanged?.Invoke(drawn);
    }

    /// <summary>
    /// สั่งโจมตีปกติแบบฉลาดตามบริบท (Stealth Assassination / Jump Attack / Run Attack / Light Combo)
    /// </summary>
    public bool TryRequestAttack()
    {
        return TryRequestAttackKind(ResolveContextualLightAttackKind());
    }

    /// <summary>
    /// คำนวณระยะเวลา Cooldown, ระยะล็อกการเคลื่อนที่ (ActionLock) และช่วงเปิด Hitbox แยกตามอัตลักษณ์ของแต่ละอาชีพ:
    ///   - Aurelia (ดาบใหญ่หนักแน่น): ฟันช้าลงมีน้ำหนักชัดเจน (0.78s -> 0.86s -> 1.08s + พักเปิดช่อง 0.32s)
    ///   - Elara (จอมเวท 3 จังหวะ ซ้าย -> ขวา -> 2 มือ): ร่ายเป็นจังหวะไม่รัวเป็นปืนกล (0.58s -> 0.62s -> 0.92s + พักเปิดช่อง 0.26s)
    /// </summary>
    public void GetAttackTiming(PlayerAttackKind kind, int comboStep, out float cooldown, out float hitDelay, out float hitDuration)
    {
        GetAttackTimingDetailed(kind, comboStep, out float actionLock, out float postRecovery, out hitDelay, out hitDuration);
        cooldown = actionLock + postRecovery;
    }

    public void GetAttackTimingDetailed(PlayerAttackKind kind, int comboStep, out float actionLock, out float postRecovery, out float hitDelay, out float hitDuration)
    {
        if (IsMageCaster)
        {
            switch (kind)
            {
                case PlayerAttackKind.HeavyCombo:
                case PlayerAttackKind.RunHeavyAttack:
                case PlayerAttackKind.JumpHeavyAttack:
                case PlayerAttackKind.RunJumpHeavyAttack:
                    actionLock = 0.92f;
                    postRecovery = 0.28f;
                    hitDelay = 0.24f;
                    hitDuration = 0.22f;
                    ApplyAttackSpeedToTimings(ref actionLock, ref postRecovery, ref hitDelay, ref hitDuration);
                    return;

                case PlayerAttackKind.RunAttack:
                case PlayerAttackKind.JumpAttack:
                    actionLock = 0.64f;
                    postRecovery = 0.10f;
                    hitDelay = 0.22f;
                    hitDuration = 0.18f;
                    ApplyAttackSpeedToTimings(ref actionLock, ref postRecovery, ref hitDelay, ref hitDuration);
                    return;

                default:
                    // คอมโบจอมเวทซิงก์ตรงกับความยาวจริงของอนิเมชัน (exitTime) เป๊ะ:
                    // ฮิต 1 มือซ้าย (0.65s) -> ฮิต 2 มือขวา (0.67s) -> ฮิต 3 สองมือ AoE (0.80s + พักเปิดช่อง)
                    if (comboStep >= 3)
                    {
                        actionLock = 0.80f;
                        postRecovery = 0.24f;
                        hitDelay = 0.20f;
                        hitDuration = 0.24f;
                    }
                    else if (comboStep == 2)
                    {
                        actionLock = 0.66f;
                        postRecovery = 0.04f;
                        hitDelay = 0.24f;
                        hitDuration = 0.18f;
                    }
                    else
                    {
                        actionLock = 0.64f;
                        postRecovery = 0.04f;
                        hitDelay = 0.23f;
                        hitDuration = 0.18f;
                    }
                    ApplyAttackSpeedToTimings(ref actionLock, ref postRecovery, ref hitDelay, ref hitDuration);
                    return;
            }
        }

        // Aurelia (GreatSword Juggernaut): ซิงก์ความเร็ว + exitTime ให้ตรงช่วงฟันจริงของคลิป 100% (ตัดหางท่ายืนรอทิ้ง ไม่ค้าง ไม่เดินสไลด์!)
        switch (kind)
        {
            case PlayerAttackKind.HeavyCombo:
                actionLock = 1.18f;
                postRecovery = 0.32f;
                hitDelay = 0.56f;
                hitDuration = 0.40f;
                break;

            case PlayerAttackKind.RunAttack:
                actionLock = 0.82f;
                postRecovery = 0.14f;
                hitDelay = 0.28f;
                hitDuration = 0.38f;
                break;

            case PlayerAttackKind.RunHeavyAttack:
                actionLock = 1.22f;
                postRecovery = 0.30f;
                hitDelay = 0.44f;
                hitDuration = 0.44f;
                break;

            case PlayerAttackKind.JumpAttack:
                actionLock = 0.74f;
                postRecovery = 0.12f;
                hitDelay = 0.20f;
                hitDuration = 0.34f;
                break;

            case PlayerAttackKind.JumpHeavyAttack:
            case PlayerAttackKind.RunJumpHeavyAttack:
                actionLock = 1.08f;
                postRecovery = 0.28f;
                hitDelay = 0.32f;
                hitDuration = 0.40f;
                break;

            case PlayerAttackKind.StealthAssassination:
                actionLock = 1.10f;
                postRecovery = 0.20f;
                hitDelay = 0.24f;
                hitDuration = 0.36f;
                break;

                default:
                    // LightCombo ดาบใหญ่: ซิงก์เฟรมฟันจริงของ 1Hand_Up_Attack_B_1..3 และปลดล็อกตรงจังหวะ exitTime พอดี
                    if (comboStep >= 3)
                    {
                        actionLock = 1.10f;
                        postRecovery = 0.28f;
                        hitDelay = 0.44f;
                        hitDuration = 0.48f;
                    }
                    else if (comboStep == 2)
                    {
                        actionLock = 0.88f;
                        postRecovery = 0.06f;
                        hitDelay = 0.32f;
                        hitDuration = 0.40f;
                    }
                    else
                    {
                        actionLock = 0.90f;
                        postRecovery = 0.06f;
                        hitDelay = 0.40f;
                        hitDuration = 0.42f;
                    }
                    break;
            }

            ApplyAttackSpeedToTimings(ref actionLock, ref postRecovery, ref hitDelay, ref hitDuration);
        }

        private void ApplyAttackSpeedToTimings(ref float actionLock, ref float postRecovery, ref float hitDelay, ref float hitDuration)
        {
            float spd = TotalAttackSpeedMultiplier;
            if (spd <= 1.001f) return;
            float inv = 1f / spd;
            actionLock *= inv;
            postRecovery *= inv;
            hitDelay *= inv;
            hitDuration *= inv;
        }

    private const float ComboLinkWindowDuration = 0.75f;

    /// <summary>
    /// หันหน้าหาเป้าหมาย (TargetLock -> ศัตรูที่อยู่ด้านหน้า -> ทิศกล้อง) 1 จังหวะตอนเริ่มกดโจมตี
    /// จากนั้นล็อกเท้าอยู่กับที่ 100% ตลอดอนิเมชันโจมตีเพื่อไม่ให้เดินสไลด์!
    /// </summary>
    private void SnapFacingOnAttackStart()
    {
        if (!IsLocallyControlled) return;

        Vector3 aimDir = Vector3.zero;
        if (_cachedTargetLock == null) _cachedTargetLock = GetComponent<TargetLockSystem>();
        if (_cachedTargetLock != null && _cachedTargetLock.IsLocked && _cachedTargetLock.CurrentTarget != null && _cachedTargetLock.CurrentTarget.LockPoint != null)
        {
            aimDir = _cachedTargetLock.CurrentTarget.LockPoint.position - transform.position;
        }
        else if (IsMageCaster)
        {
            EnemyNPC softNpc = FindSoftAimEnemyForBolt();
            if (softNpc != null) aimDir = softNpc.transform.position - transform.position;
            else
            {
                PlayerCombat softPvp = FindSoftAimPvpPlayerForBolt();
                if (softPvp != null) aimDir = softPvp.transform.position - transform.position;
            }
        }
        else
        {
            // ดาบใหญ่ Aurelia: ช่วยหันหาศัตรู (หรือคู่ต่อสู้ PvP) ใกล้สุดด้านหน้าเพื่อให้ฟันตรงเป้าสมูทเท่ากันทั้ง PvE และ PvP
            EnemyNPC nearNpc = FindNearestMeleeEnemyInFront(4.2f, 95f);
            PlayerCombat nearPvp = FindNearestMeleePvpPlayerInFront(4.6f, 100f);
            if (nearNpc != null && nearPvp != null)
            {
                float dNpc = (nearNpc.transform.position - transform.position).sqrMagnitude;
                float dPvp = (nearPvp.transform.position - transform.position).sqrMagnitude;
                aimDir = (dPvp < dNpc ? nearPvp.transform.position : nearNpc.transform.position) - transform.position;
            }
            else if (nearPvp != null) aimDir = nearPvp.transform.position - transform.position;
            else if (nearNpc != null) aimDir = nearNpc.transform.position - transform.position;
        }

        if (aimDir.sqrMagnitude < 0.04f && _capsule != null && _capsule.MovementReference != null)
            aimDir = _capsule.MovementReference.forward;

        aimDir.y = 0f;
        if (aimDir.sqrMagnitude > 0.01f)
            transform.rotation = Quaternion.LookRotation(aimDir.normalized, Vector3.up);
    }

    private PlayerCombat FindNearestMeleePvpPlayerInFront(float maxDist, float maxAngle)
    {
        if (!IsPvpFlagged) return null;
        Vector3 origin = transform.position;
        Vector3 refFwd = (_capsule != null && _capsule.MovementReference != null) ? _capsule.MovementReference.forward : transform.forward;
        refFwd.y = 0f;
        if (refFwd.sqrMagnitude < 0.0001f) refFwd = transform.forward;
        refFwd.Normalize();

        PlayerCombat best = null;
        float bestScore = float.MaxValue;
        for (int i = 0; i < All.Count; i++)
        {
            PlayerCombat other = All[i];
            if (!CanPvpDamage(this, other)) continue;
            Vector3 d = other.transform.position - origin;
            if (Mathf.Abs(d.y) > 2.8f) continue;
            d.y = 0f;
            float dist = d.magnitude;
            if (dist > maxDist || dist < 0.05f) continue;
            float ang = Vector3.Angle(refFwd, d / dist);
            if (ang > maxAngle) continue;
            float score = dist + ang * 0.04f;
            if (score < bestScore) { bestScore = score; best = other; }
        }
        return best;
    }

    private EnemyNPC FindNearestMeleeEnemyInFront(float maxDist, float maxAngle)
    {
        Vector3 origin = transform.position;
        Vector3 refFwd = (_capsule != null && _capsule.MovementReference != null) ? _capsule.MovementReference.forward : transform.forward;
        refFwd.y = 0f;
        if (refFwd.sqrMagnitude < 0.001f) refFwd = transform.forward;
        refFwd.Normalize();

        EnemyNPC best = null;
        float bestScore = float.MaxValue;
        for (int i = 0; i < EnemyNPC.All.Count; i++)
        {
            var npc = EnemyNPC.All[i];
            if (npc == null || !npc.IsSpawned || !npc.IsAlive) continue;
            Vector3 to = npc.transform.position - origin;
            if (Mathf.Abs(to.y) > 2.8f) continue;
            to.y = 0f;
            float dist = to.magnitude;
            if (dist < 0.1f || dist > maxDist) continue;
            float ang = Vector3.Angle(refFwd, to / dist);
            if (ang > maxAngle) continue;
            float score = dist + ang * 0.04f;
            if (score < bestScore)
            {
                bestScore = score;
                best = npc;
            }
        }
        return best;
    }

    /// <summary>
    /// สั่งโจมตีตามรูปแบบท่าที่ระบุ (ส่งผ่าน Photon Fusion RPC เพื่อซิงก์ทุกเครื่อง)
    /// </summary>
    public bool TryRequestAttackKind(PlayerAttackKind kind)
    {
        if (!_isSpawned || !IsLocallyControlled || IsDead || IsSkillCasting || IsAttackLocked) return false;
        if (IsInSafeZone || SafeZone.IsPointInAnySafeZone(transform.position))
        {
            Debug.Log("[PlayerCombat] Attack prevented: Inside Comfort Zone (Safe Haven).");
            return false;
        }
        if (!IsWeaponDrawn)
        {
            if (IsMageCaster)
            {
                TrySetWeaponDrawn(true);
            }
            else
            {
                NotifyWeaponMustBeDrawn();
                return false;
            }
        }

        bool isChainableKind = kind == PlayerAttackKind.LightCombo || kind == PlayerAttackKind.HeavyCombo;
        int predictedStep = (isChainableKind && _localPredictedComboStep < 3 && Time.time <= _localComboWindowExpiresAt)
            ? (_localPredictedComboStep + 1)
            : 1;

        float requiredStamina = GetAttackStaminaCost(kind, predictedStep);
        if (IsExhausted || (!GmInfiniteStamina && CurrentStamina + 0.01f < requiredStamina))
        {
            NotifyExhaustedStamina();
            return false;
        }
        if (Time.time < _nextLocalAttackTime) return false;

        _localPredictedComboStep = predictedStep;
        _lastLocalAttackTime = Time.time;

        GetAttackTimingDetailed(kind, predictedStep, out float actionLock, out float postRecovery, out _, out _);
        _attackActionLockUntil = Time.time + actionLock;
        _nextLocalAttackTime = Time.time + actionLock + postRecovery;
        _localComboWindowExpiresAt = (isChainableKind && predictedStep < 3)
            ? (_nextLocalAttackTime + ComboLinkWindowDuration)
            : -100f;
        _lastCombatActivityTime = Time.time;

        // หันหน้า 1 จังหวะตามเป้า/กล้องก่อนล็อกเท้าอยู่กับที่ตลอดอนิเมชันโจมตี!
        SnapFacingOnAttackStart();

        if (kind == PlayerAttackKind.LightCombo)
            RPC_RequestAttack();
        else
            RPC_RequestAttackKind((byte)kind);
        return true;
    }

    /// <summary>
    /// วิเคราะห์บริบทการโจมตีเบา (LMB): ลอบสังหารด้านหลัง -> กลางอากาศ -> วิ่งโจมตี -> คอมโบปกติ
    /// รองรับทั้ง Aurelia (GreatSword) และ Elara (Mage — ใช้ท่า Light Attack 1..3 / Run Attack / Jump Attack ของ Organ ครบทุกท่า!)
    /// </summary>
    public PlayerAttackKind ResolveContextualLightAttackKind()
    {
        if (IsMageCaster || ActiveWeaponArchetype != WeaponArchetype.GreatSword)
        {
            if (_capsule != null && !_capsule.IsGrounded)
                return PlayerAttackKind.JumpAttack;
            if (_capsule != null && _capsule.IsSprinting)
                return PlayerAttackKind.RunAttack;
            return PlayerAttackKind.LightCombo;
        }

        for (int i = 0; i < EnemyNPC.All.Count; i++)
        {
            var npc = EnemyNPC.All[i];
            if (npc != null && npc.IsSpawned && npc.IsAlive && npc.CanBeAssassinatedBy(transform))
                return PlayerAttackKind.StealthAssassination;
        }

        if (_capsule != null && !_capsule.IsGrounded)
            return PlayerAttackKind.JumpAttack;

        if (_capsule != null && _capsule.IsSprinting)
            return PlayerAttackKind.RunAttack;

        return PlayerAttackKind.LightCombo;
    }

    /// <summary>
    /// วิเคราะห์บริบทการโจมตีหนัก (ปุ่ม R): วิ่งกระโดดตีหนัก -> กระโดดตีหนัก -> วิ่งตีหนัก -> ตีหนักปกติ
    /// สำหรับ Elara จะใช้ท่า Heavy Attack / Run Heavy Attack / Jump Heavy Attack ของ Organ เพื่อยิง Charged Heavy Arcane Orb (ทำลายเกราะได้!)
    /// </summary>
    public PlayerAttackKind ResolveContextualHeavyAttackKind()
    {
        bool sprinting = _capsule != null && _capsule.IsSprinting;
        bool airborne = _capsule != null && !_capsule.IsGrounded;

        if (airborne && sprinting) return PlayerAttackKind.RunJumpHeavyAttack;
        if (airborne) return PlayerAttackKind.JumpHeavyAttack;
        if (sprinting) return PlayerAttackKind.RunHeavyAttack;
        return PlayerAttackKind.HeavyCombo;
    }

    /// <summary>
    /// สั่งเล่นอนิเมชัน Buff เมื่อผู้เล่นใช้ไอเทมยาฟื้นฟูหรือยาเพิ่มพลังโจมตี
    /// </summary>
    public void PlayConsumableBuffEffect()
    {
        if (!_isSpawned || IsDead) return;
        if (Object.HasStateAuthority)
            RPC_BroadcastConsumableBuff();
        else if (IsLocallyControlled)
            RPC_RequestConsumableBuff();
    }

    public bool TryRequestDodge()
    {
        // ห้ามแดช/กลิ้งหลบแคนเซิลกลางช่วงฟันโดนหรือร่ายสกิล — แต่ยอมให้ Dodge-Cancel ช่วงปลาย Recovery (0.28s สุดท้าย) เพื่อให้คอมแบตคมขึ้น!
        if (!_isSpawned || !IsLocallyControlled || IsDead || IsSkillCasting || (IsAttackLocked && !IsInDodgeCancelRecoveryWindow)) return false;
        bool freeSafeDodge = IsInSafeZoneNow;
        if (!freeSafeDodge && (IsExhausted || (!GmInfiniteStamina && CurrentStamina + 0.01f < EffectiveDodgeStaminaCost)))
        {
            NotifyExhaustedStamina();
            return false;
        }
        if (Time.time < _nextLocalDodgeTime) return false;
        if (IsInDodgeCancelRecoveryWindow) _attackActionLockUntil = -100f;

        _nextLocalDodgeTime = Time.time + dodgeCooldown;
        SetBlockingInput(false);

        Vector3 worldDir = _capsule != null ? _capsule.DesiredMoveWorld() : Vector3.zero;
        if (worldDir.sqrMagnitude < 0.001f)
            worldDir = transform.forward;
        worldDir.Normalize();

        if (_capsule != null)
            _capsule.StartDash(worldDir, dodgeDistance, dodgeDuration);

        Vector3 localDir = Quaternion.Inverse(transform.rotation) * worldDir;
        Vector2 roll2D = new Vector2(localDir.x, localDir.z);
        if (roll2D.sqrMagnitude < 0.001f) roll2D = Vector2.up;
        else roll2D.Normalize();

        RPC_RequestDodge(roll2D.x, roll2D.y);
        return true;
    }

    public void SetBlockingInput(bool blocking, float holdSeconds = 0f)
    {
        if (!_isSpawned || !IsLocallyControlled) return;
        bool inSafe = IsInSafeZoneNow;
        if (IsDead || inSafe || (!IsWeaponDrawn && !IsMageCaster) || IsGuardBrokenNow || CurrentGuardDurability <= 0.5f)
            blocking = false;
        if (holdSeconds > 0f) _overrideBlockUntil = Time.time + holdSeconds;

        if (_capsule != null)
            _capsule.SpeedMultiplier = blocking ? blockMoveSpeedMultiplier : 1f;

        if (_localBlockingSent == blocking) return;
        _localBlockingSent = blocking;
        if (Object.HasStateAuthority)
        {
            SetAuthorityBlockingState(!IsDead && blocking);
        }
        else
        {
            RPC_SetBlocking(blocking);
        }
    }

    /// <summary>
    /// อัปเดตสถานะการตั้งการ์ดฝั่ง State Authority พร้อมบันทึกเวลาเริ่มตั้งการ์ดสำหรับหน้าต่าง Perfect Parry (ใช้ความคงทนโล่ตาม Tier ไม่กิน Stamina!)
    /// </summary>
    private void SetAuthorityBlockingState(bool wantBlock)
    {
        if (!Object.HasStateAuthority) return;

        bool inSafe = IsInSafeZoneNow;
        bool effectiveBlock = !IsDead && !inSafe && (IsWeaponDrawn || IsMageCaster) &&
                              !IsGuardBroken && NetworkGuardDurability > 0.5f && wantBlock;
        bool wasBlocking = IsBlocking;
        IsBlocking = effectiveBlock;

        if (effectiveBlock && !wasBlocking)
        {
            // เปิดหน้าต่าง Perfect Parry เฉพาะเมื่อพ้นคูลดาวน์ Parry แล้ว (ป้องกันการกดบล็อกรัวๆ เพื่อโกง Parry)
            if (Time.time >= _nextParryReadyTime)
            {
                _blockStartedTime = Time.time;
                _nextParryReadyTime = Time.time + parryCooldownSeconds;
            }
            else
            {
                _blockStartedTime = -100f;
            }
        }
        else if (!effectiveBlock)
        {
            _blockStartedTime = -100f;
            if (wasBlocking)
                _nextGuardRegenTime = Mathf.Max(_nextGuardRegenTime, Time.time + 0.85f);
        }

        UpdateBlockVfxVisual(IsBlocking);
        RPC_BroadcastBlocking(IsBlocking);
    }
}
