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
/// Partial class of PlayerCombat: Fusion 2 RPC pipeline, hit window, hit resolution and NPC damage validation. Pure cut-and-move preserving GUID 100%.
/// </summary>
public partial class PlayerCombat
{
    // ------------------------------------------------------------------ 2. RPC pipeline

    [Rpc(RpcSources.InputAuthority, RpcTargets.StateAuthority)]
    public void RPC_RequestAttack()
    {
        ExecuteAuthorityAttack(PlayerAttackKind.LightCombo);
    }

    /// <summary>
    /// รับคำขอโจมตีระบุประเภทท่าทางจาก Input Authority ไปยัง State Authority เพื่อซิงก์ทุกเครื่อง
    /// </summary>
    [Rpc(RpcSources.InputAuthority, RpcTargets.StateAuthority)]
    public void RPC_RequestAttackKind(byte attackKindByte)
    {
        ExecuteAuthorityAttack((PlayerAttackKind)attackKindByte);
    }

    /// <summary>
    /// ประมวลผลการโจมตีฝั่ง State Authority: หัก Stamina, คำนวณ Combo และกระจาย RPC ไปยังผู้เล่นทุกคน
    /// </summary>
    private void ExecuteAuthorityAttack(PlayerAttackKind kind)
    {
        if (!Object.HasStateAuthority) return;
        if (IsDead) return;
        if (IsInSafeZone || SafeZone.IsPointInAnySafeZone(transform.position)) return;
        if (!IsWeaponDrawn)
        {
            if (IsMageCaster)
                SetAuthorityWeaponDrawn(true);
            else
                return;
        }
        if (IsStaminaExhausted || NetworkStamina <= 0.01f) return;

        float now = Time.time;
        if (now < _nextAuthorityAttackTime - cooldownTolerance) return;

        bool canChainKind = kind == PlayerAttackKind.LightCombo || kind == PlayerAttackKind.HeavyCombo;
        int nextStep = (canChainKind && _authorityComboStep < 3 && now <= _authorityComboWindowExpiresAt)
            ? (_authorityComboStep + 1)
            : 1;

        float staminaCost = GetAttackStaminaCost(kind, nextStep);
        if (!TryConsumeAuthorityStamina(staminaCost, requireFullCost: true)) return;

        _authorityComboStep = nextStep;
        GetAttackTimingDetailed(kind, _authorityComboStep, out float actionLock, out float postRecovery, out _, out _);
        _attackActionLockUntil = Mathf.Max(_attackActionLockUntil, now + actionLock);
        _nextAuthorityAttackTime = now + actionLock + postRecovery;
        _authorityComboWindowExpiresAt = (canChainKind && _authorityComboStep < 3)
            ? (_nextAuthorityAttackTime + ComboLinkWindowDuration)
            : -100f;
        _lastCombatActivityTime = now;

        if (IsBlocking)
        {
            IsBlocking = false;
            _blockStartedTime = -100f;
            UpdateBlockVfxVisual(false);
        }

        _lastAuthorityAttackTime = now;
        ComboStep = _authorityComboStep;

        _sequenceCounter++;
        if (kind == PlayerAttackKind.LightCombo)
            RPC_BroadcastAttack(_sequenceCounter, _authorityComboStep);
        else
            RPC_BroadcastAttackKind(_sequenceCounter, _authorityComboStep, (byte)kind);
    }

    [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
    public void RPC_BroadcastAttack(int sequence, int comboStep = 1)
    {
        ApplyBroadcastAttack(sequence, comboStep, PlayerAttackKind.LightCombo);
    }

    /// <summary>
    /// กระจายคำสั่งเล่นท่าโจมตีพิเศษ (Heavy, Run, Jump, Stealth Assassination, SpellCast) ไปยังทุกเครื่อง
    /// </summary>
    [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
    public void RPC_BroadcastAttackKind(int sequence, int comboStep, byte attackKindByte)
    {
        ApplyBroadcastAttack(sequence, comboStep, (PlayerAttackKind)attackKindByte);
    }

    private void ApplyBroadcastAttack(int sequence, int comboStep, PlayerAttackKind kind)
    {
        CurrentSequence = sequence;
        ComboStep = comboStep;
        CurrentAttackKind = kind;
        _lastCombatActivityTime = Time.time;

        // ล็อกการเคลื่อนที่บนทุกเครื่องให้ตรงกับความยาวอนิเมชันโจมตีจริง (ห้ามเดิน/วิ่ง/แดชจนกว่าอนิเมชันจะจบ)
        GetAttackTimingDetailed(kind, comboStep, out float actionLock, out _, out _, out _);
        _attackActionLockUntil = Mathf.Max(_attackActionLockUntil, Time.time + actionLock);

        if (_animationDriver != null)
            _animationDriver.PlayAttackKind(kind, comboStep);
        else if (animator != null && _attackTriggerHash != 0)
            animator.SetTrigger(_attackTriggerHash);

        if (IsLocallyControlled)
            PlayerFollowCamera.NotifyAttackChoreography(kind, comboStep, IsMageCaster);

        if (attackVfx != null) attackVfx.Play();
        onAttackStarted?.Invoke();
        AttackPerformed?.Invoke(kind, comboStep);

        if (_hitWindowRoutine != null) StopCoroutine(_hitWindowRoutine);
        if (IsMageCaster || kind == PlayerAttackKind.SpellCast)
            _hitWindowRoutine = StartCoroutine(FireArcaneBoltRoutine(sequence, comboStep, kind));
        else
            _hitWindowRoutine = StartCoroutine(HitWindowRoutine(kind, comboStep));
    }

    private static bool IsHeavyMageCastKind(PlayerAttackKind kind)
    {
        return kind == PlayerAttackKind.HeavyCombo ||
               kind == PlayerAttackKind.RunHeavyAttack ||
               kind == PlayerAttackKind.JumpHeavyAttack ||
               kind == PlayerAttackKind.RunJumpHeavyAttack;
    }

    private IEnumerator FireArcaneBoltRoutine(int sequence, int comboStep, PlayerAttackKind kind)
    {
        CloseHitWindow();

        // ล็อคหันหน้าหาเป้าหมายระยะไกลเบาๆ (รองรับทั้งมอนสเตอร์และคู่ต่อสู้ PvP) เพื่อให้ยิงเวทย์ตรงเป้าสวยงาม
        EnemyNPC aimTarget = FindSoftAimEnemyForBolt();
        PlayerCombat aimPvpTarget = aimTarget == null ? FindSoftAimPvpPlayerForBolt() : null;
        if (IsLocallyControlled)
        {
            Transform softTr = aimTarget != null ? aimTarget.transform : (aimPvpTarget != null ? aimPvpTarget.transform : null);
            if (softTr != null)
            {
                Vector3 toTarget = softTr.position - transform.position;
                toTarget.y = 0f;
                if (toTarget.sqrMagnitude > 0.04f)
                    transform.rotation = Quaternion.LookRotation(toTarget.normalized, Vector3.up);
            }
        }

        bool isHeavyCast = IsHeavyMageCastKind(kind);
        bool isComboFinisherCast = !isHeavyCast && comboStep >= 3;
        GetAttackTimingDetailed(kind, comboStep, out _, out _, out float releaseDelay, out _);
        yield return new WaitForSeconds(releaseDelay);
        if (!_isSpawned || IsDead || IsInSafeZone)
        {
            _hitWindowRoutine = null;
            yield break;
        }

        Vector3 spawnOrigin = transform.position + Vector3.up * 0.85f + transform.forward * 0.55f;
        Vector3 fireDir = transform.forward;
        if (aimTarget != null && aimTarget.IsSpawned && aimTarget.IsAlive)
        {
            Vector3 toAim = ArcaneProjectile.GetEnemyAimPoint(aimTarget) - spawnOrigin;
            if (toAim.sqrMagnitude > 0.04f)
                fireDir = toAim.normalized;
        }
        else if (aimPvpTarget != null && CanPvpDamage(this, aimPvpTarget))
        {
            Vector3 toAim = (aimPvpTarget.transform.position + Vector3.up * 1.1f) - spawnOrigin;
            if (toAim.sqrMagnitude > 0.04f)
                fireDir = toAim.normalized;
        }

        bool isEmpoweredVisual = isHeavyCast || comboStep >= 3;
        float hitRadius = isHeavyCast ? ElaraSkillCatalog.HeavyBoltHitRadius : ElaraSkillCatalog.BasicBoltHitRadius;
        bool authoritative = Object != null && Object.HasStateAuthority;
        if (IsLocallyControlled)
            GameAudioManager.Play(isEmpoweredVisual ? GameSfxCue.Skill1Swing : GameSfxCue.SwordSwing);

        ArcaneProjectile.Spawn(
            spawnOrigin,
            fireDir,
            ElaraSkillCatalog.BasicBoltSpeed,
            ElaraSkillCatalog.BasicBoltRange,
            hitRadius,
            isEmpoweredVisual,
            authoritative,
            aimTarget,
            (hitNpc, hitPoint, hitDir) => ApplyArcaneBoltHit(hitNpc, hitPoint, hitDir, sequence, comboStep, kind),
            pvpOwner: this,
            onHitPvpPlayer: (hitPlayer, hitPoint, hitDir) => ApplyArcaneBoltPvpHit(hitPlayer, hitPoint, hitDir, sequence, comboStep, kind));

        _hitWindowRoutine = null;
    }

    private PlayerCombat FindSoftAimPvpPlayerForBolt()
    {
        if (!IsPvpFlagged) return null;
        float maxRange = ElaraSkillCatalog.BasicBoltRange;
        float maxCone = ElaraSkillCatalog.BasicBoltAutoAimCone;
        Vector3 origin = transform.position;
        Vector3 fwd = transform.forward; fwd.y = 0f;
        if (fwd.sqrMagnitude < 0.001f) fwd = Vector3.forward;
        fwd.Normalize();

        PlayerCombat best = null;
        float bestScore = float.MaxValue;
        for (int i = 0; i < All.Count; i++)
        {
            PlayerCombat p = All[i];
            if (!CanPvpDamage(this, p)) continue;
            Vector3 toP = p.transform.position - origin;
            if (Mathf.Abs(toP.y) > 4.0f) continue;
            toP.y = 0f;
            float dist = toP.magnitude;
            if (dist < 0.3f || dist > maxRange) continue;
            float angle = Vector3.Angle(fwd, toP / dist);
            if (angle > maxCone) continue;
            float score = dist + angle * 0.14f;
            if (score < bestScore)
            {
                bestScore = score;
                best = p;
            }
        }
        return best;
    }

    private EnemyNPC FindSoftAimEnemyForBolt()
    {
        if (_cachedTargetLock == null) _cachedTargetLock = GetComponent<TargetLockSystem>();
        if (_cachedTargetLock != null && _cachedTargetLock.IsLocked && _cachedTargetLock.CurrentTarget is EnemyNPC lockedNpc)
        {
            if (lockedNpc != null && lockedNpc.IsSpawned && lockedNpc.IsAlive)
            {
                float d = Vector3.Distance(transform.position, lockedNpc.transform.position);
                if (d <= ElaraSkillCatalog.BasicBoltRange + 1.5f)
                    return lockedNpc;
            }
        }

        EnemyNPC best = null;
        float bestScore = float.MaxValue;
        float maxRange = ElaraSkillCatalog.BasicBoltRange;
        float maxCone = ElaraSkillCatalog.BasicBoltAutoAimCone;
        Vector3 origin = transform.position;
        Vector3 fwd = transform.forward; fwd.y = 0f;
        if (fwd.sqrMagnitude < 0.001f) fwd = Vector3.forward;
        fwd.Normalize();

        for (int i = 0; i < EnemyNPC.All.Count; i++)
        {
            var npc = EnemyNPC.All[i];
            if (npc == null || !npc.IsSpawned || !npc.IsAlive) continue;

            Vector3 diff = npc.transform.position - origin;
            Vector3 flat = new Vector3(diff.x, 0f, diff.z);
            float dist = flat.magnitude;
            if (dist > maxRange || dist < 0.1f) continue;

            float angle = Vector3.Angle(fwd, flat / dist);
            if (angle > maxCone) continue;

            float score = dist + angle * 0.14f;
            if (score < bestScore)
            {
                bestScore = score;
                best = npc;
            }
        }
        return best;
    }

    private void ApplyArcaneBoltHit(EnemyNPC npc, Vector3 hitPoint, Vector3 hitDir, int sequence, int comboStep, PlayerAttackKind kind)
    {
        if (!_isSpawned || !Object.HasStateAuthority || IsDead || npc == null || !npc.IsSpawned || !npc.IsAlive) return;
        if (IsInSafeZone || SafeZone.IsPointInAnySafeZone(transform.position)) return;

        bool isLocalFallback = npc is TrainingDummyNPC localTdCheck && localTdCheck.IsLocalFallback;
        if (!isLocalFallback)
        {
            if (!npc.HasValidNetState) return;
            NetworkId id = npc.Object.Id;
            if (_lastNpcHitSequence.TryGetValue(id, out int lastSeq) && lastSeq == sequence) return;
            _lastNpcHitSequence[id] = sequence;
        }

        bool isHeavyCast = IsHeavyMageCastKind(kind);
        bool isRunCast = kind == PlayerAttackKind.RunAttack;
        bool isFinisher = !isHeavyCast && comboStep >= 3;
        bool parryWindowReady = Time.time <= _parryCounterReadyUntil;
        bool isCrit = isFinisher || (!isLocalFallback && npc.IsStaggered) || parryWindowReady;
        float mult;
        if (isHeavyCast)
            mult = ElaraSkillCatalog.HeavyBoltDamageMultiplier;
        else if (isRunCast)
            mult = ElaraSkillCatalog.RunBoltDamageMultiplier;
        else if (isFinisher)
            mult = ElaraSkillCatalog.BasicBoltFinisherMultiplier;
        else
            mult = comboStep == 2 ? ElaraSkillCatalog.BasicBoltStep2Multiplier : ElaraSkillCatalog.BasicBoltDamageMultiplier;

        if (isCrit && !isFinisher) mult = Mathf.Max(mult, isHeavyCast ? 1.65f : 1.40f);
        if (parryWindowReady) _parryCounterReadyUntil = -100f;

        int finalDamage = Mathf.Max(1, Mathf.RoundToInt(TotalAttackDamage * mult));
        if (IsLocallyControlled && !isLocalFallback && npc.IsBoss && FishingInventoryState.HasDeepSetMastery)
            finalDamage = Mathf.Max(1, Mathf.RoundToInt(finalDamage * 1.06f));
        _lastCombatActivityTime = Time.time;

        int reportComboStep = isHeavyCast ? 3 : comboStep;
        if (npc is TrainingDummyNPC localTd && localTd.IsLocalFallback)
        {
            localTd.ApplyLocalFallbackHit(finalDamage, isCrit, hitPoint, hitDir);
            HitLanded?.Invoke(npc, finalDamage, isCrit);
            DetailedHitLanded?.Invoke(npc, finalDamage, isCrit, reportComboStep);
        }
        else if (GmOneHitKill)
        {
            int lethal = Mathf.Max(finalDamage, npc.CurrentHealth);
            npc.RPC_GmInstantKill();
            HitLanded?.Invoke(npc, lethal, true);
            DetailedHitLanded?.Invoke(npc, lethal, true, reportComboStep);
        }
        else
        {
            npc.RPC_TakeDamageWithCrit(finalDamage, isCrit, reportComboStep, hitPoint, hitDir);
            HitLanded?.Invoke(npc, finalDamage, isCrit);
            DetailedHitLanded?.Invoke(npc, finalDamage, isCrit, reportComboStep);
        }

        // คอมโบจอมเวทขั้น 3 (2 มือ): ระเบิด AoE รอบจุดปะทะ (3.4m) + เปิดบัฟ Arcane Combo Overcharge เสริมพลังให้สกิล [X]!
        if (isFinisher)
        {
            ApplyElaraComboFinisherAoESplash(npc, hitPoint, sequence);
            if (_cachedSkillCtrl == null) _cachedSkillCtrl = GetComponent<PlayerSkillController>();
            _cachedSkillCtrl?.TriggerElaraComboOvercharge();
        }

        if (IsLocallyControlled)
        {
            GameAudioManager.Play(isCrit ? GameSfxCue.SkillEmpoweredCast : GameSfxCue.SwordHit);
            if (enableCameraShake)
                PlayerFollowCamera.ShakeActiveDirectional(hitDir, (isFinisher || isHeavyCast) ? 0.16f : 0.08f, (isFinisher || isHeavyCast) ? 0.14f : 0.09f);
        }
    }

    /// <summary>ระเบิด AoE รอบจุดปะทะเมื่อ Elara จบคอมโบ 3 ฮิต (ซ้าย -> ขวา -> 2 มือ) เพื่อเน้นจุดเด่นพลังโจมตีหมู่สูง!</summary>
    private void ApplyElaraComboFinisherAoESplash(EnemyNPC primaryTarget, Vector3 impactCenter, int sequence)
    {
        float splashRadius = ElaraSkillCatalog.FinisherSplashRadius;
        int splashDmg = Mathf.Max(1, Mathf.RoundToInt(TotalAttackDamage * ElaraSkillCatalog.FinisherSplashDamageMultiplier));

        for (int i = 0; i < EnemyNPC.All.Count; i++)
        {
            EnemyNPC other = EnemyNPC.All[i];
            if (other == null || other == primaryTarget || !other.IsSpawned || !other.IsAlive) continue;

            Vector3 pt = other.BodyCollider != null ? other.BodyCollider.ClosestPoint(impactCenter) : other.transform.position + Vector3.up * 1.0f;
            Vector3 diff = pt - impactCenter;
            if (Mathf.Abs(diff.y) > 3.2f) continue;
            diff.y = 0f;
            if (diff.magnitude > splashRadius) continue;

            Vector3 dir = diff.sqrMagnitude > 0.001f ? diff.normalized : transform.forward;
            if (other is TrainingDummyNPC localTd && localTd.IsLocalFallback)
            {
                localTd.ApplyLocalFallbackHit(splashDmg, false, pt, dir);
                continue;
            }
            if (!other.HasValidNetState) continue;

            if (GmOneHitKill)
                other.RPC_GmInstantKill();
            else
                other.RPC_TakeDamageWithCrit(splashDmg, false, 3, pt, dir);
        }

        if (IsPvpFlagged && Object != null && Object.IsValid)
        {
            int pvpSplash = Mathf.Max(1, Mathf.RoundToInt(splashDmg * 0.55f));
            for (int i = 0; i < PlayerCombat.All.Count; i++)
            {
                PlayerCombat p = PlayerCombat.All[i];
                if (!CanPvpDamage(this, p)) continue;
                Vector3 diff = p.transform.position - impactCenter;
                if (Mathf.Abs(diff.y) > 3.2f) continue;
                diff.y = 0f;
                if (diff.magnitude > splashRadius) continue;
                Vector3 dir = diff.sqrMagnitude > 0.001f ? diff.normalized : transform.forward;
                p.RPC_ReceivePvpDamage(Object.Id, pvpSplash, false, p.transform.position + Vector3.up * 1.05f, dir);
            }
        }
    }

    /// <summary>
    /// ซิงก์อนิเมชันรับแรงกระแทกขณะตั้งการ์ดปกติ (Block Hit) ข้ามเครือข่ายพร้อมแจ้ง Event
    /// </summary>
    [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
    public void RPC_BroadcastBlockHit(int reducedDamage = 0)
    {
        if (!IsDead) _animationDriver?.PlayBlockImpact();
        if (enableCameraShake && IsLocallyControlled)
            PlayerFollowCamera.ShakeActive(0.10f, 0.10f);
        BlockImpacted?.Invoke(reducedDamage);
    }

    /// <summary>
    /// ซิงก์เอฟเฟกต์ปัดป้องสมบูรณ์ (Perfect Parry) ไปยังทุกเครื่อง พร้อม Hit-Stop, Camera Shake และ Event
    /// </summary>
    [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
    public void RPC_BroadcastParrySuccess(NetworkId attackerNpcId)
    {
        if (IsDead) return;
        _parryFlashUntil = Time.time + 0.25f;
        _animationDriver?.PlayParryImpact();

        EnemyNPC attackerNpc = null;
        if (Runner != null && attackerNpcId.IsValid && Runner.TryFindObject(attackerNpcId, out NetworkObject npcObj) && npcObj != null)
            attackerNpc = npcObj.GetComponent<EnemyNPC>();

        FloatingDamagePopup.SpawnWarning(transform.position + Vector3.up * 2.25f, "PERFECT PARRY!", new Color(0.28f, 0.96f, 1.0f, 1f));

        if (IsLocallyControlled)
        {
            if (enableCombatHitStop) _animationDriver?.TriggerHitStop(0.065f, 0.05f);
            PlayerFollowCamera.NotifyParrySnapActive();
            if (enableCameraShake) PlayerFollowCamera.ShakeActive(0.24f, 0.16f);
        }

        ParrySucceeded?.Invoke(attackerNpc);
    }

    /// <summary>
    /// ซิงก์อนิเมชันการ์ดแตก (Guard Break / Stunned) เมื่อ Stamina หมดขณะตั้งการ์ด
    /// </summary>
    [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
    public void RPC_BroadcastGuardBreak()
    {
        if (!IsDead) _animationDriver?.PlayGuardBreak();
        if (enableCameraShake && IsLocallyControlled)
            PlayerFollowCamera.ShakeActive(0.22f, 0.18f);
        GuardBroken?.Invoke();
    }

    [Rpc(RpcSources.InputAuthority, RpcTargets.StateAuthority)]
    public void RPC_RequestConsumableBuff()
    {
        if (!Object.HasStateAuthority || IsDead) return;
        RPC_BroadcastConsumableBuff();
    }

    /// <summary>
    /// ซิงก์อนิเมชันใช้ยา/บัฟ (Buff) ข้ามเครือข่ายไปยังผู้เล่นทุกคน
    /// </summary>
    [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
    public void RPC_BroadcastConsumableBuff()
    {
        if (!IsDead) _animationDriver?.PlayBuff();
    }

    [Rpc(RpcSources.InputAuthority, RpcTargets.StateAuthority)]
    public void RPC_RequestDodge(float rollX, float rollY)
    {
        if (!Object.HasStateAuthority || IsDead || IsAttackLocked || IsSkillCasting) return;
        // ภายในเขตปลอดภัย (SafeZone) กลิ้งหลบ/แดชฟรี 100% ไม่ลด Stamina และไม่ติดหอบ!
        bool freeSafeDodge = IsInSafeZoneNow;
        if (!freeSafeDodge)
        {
            if (IsStaminaExhausted) return;
            if (!TryConsumeAuthorityStamina(dodgeStaminaCost * EndStaminaCostMultiplier, requireFullCost: true)) return;
        }

        if (IsBlocking)
        {
            IsBlocking = false;
            UpdateBlockVfxVisual(false);
        }
        _dodgeInvulnerableUntil = Time.time + dodgeDuration;
        RPC_BroadcastDodge(rollX, rollY);
    }

    [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
    public void RPC_BroadcastDodge(float rollX, float rollY)
    {
        _dodgeInvulnerableUntil = Time.time + dodgeDuration;
        if (_hitWindowRoutine != null) { StopCoroutine(_hitWindowRoutine); _hitWindowRoutine = null; }
        CloseHitWindow();
        UpdateBlockVfxVisual(false);

        if (_animationDriver != null)
            _animationDriver.PlayDodge(rollX, rollY);
    }

    [Rpc(RpcSources.InputAuthority, RpcTargets.StateAuthority)]
    public void RPC_SetBlocking(NetworkBool blocking)
    {
        SetAuthorityBlockingState(blocking);
    }

    [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
    public void RPC_BroadcastBlocking(NetworkBool blocking)
    {
        UpdateBlockVfxVisual(blocking && !IsDead);
        if (_animationDriver != null)
            _animationDriver.SetBlocking(blocking);
    }

    private void OnBlockingChanged()
    {
        UpdateBlockVfxVisual(IsBlocking && !IsDead);
        if (_animationDriver != null)
            _animationDriver.SetBlocking(IsBlocking);
    }

    private void UpdateBlockVfxVisual(bool active)
    {
        if (_blockVfxRoot == null) BuildBlockShieldVfx();
        if (_blockVfxRoot != null && _blockVfxRoot.activeSelf != active)
            _blockVfxRoot.SetActive(active);
    }

    private void OnStaminaChanged()
    {
        if (!_isSpawned) return;
        StaminaChanged?.Invoke(NetworkStamina, MaxStamina);
    }

    // ------------------------------------------------------------------ 3. hit window

    private IEnumerator HitWindowRoutine(PlayerAttackKind kind, int comboStep)
    {
        CloseHitWindow();

        if (useAnimationEvents)
        {
            yield return new WaitForSeconds(hitWindowSafetyTimeout);
        }
        else
        {
            GetAttackTiming(kind, comboStep, out _, out float delay, out float duration);
            if (delay > 0f) yield return new WaitForSeconds(delay);
            OpenHitWindow();
            yield return new WaitForSeconds(Mathf.Min(duration, hitWindowSafetyTimeout));
        }

        CloseHitWindow();
        _hitWindowRoutine = null;
    }

    public void AnimEvent_OpenHitWindow() { if (useAnimationEvents) OpenHitWindow(); }
    public void AnimEvent_CloseHitWindow() { if (useAnimationEvents) CloseHitWindow(); }

    private void OpenHitWindow()
    {
        if (!_isSpawned || IsDead) return;
        IsHitWindowOpen = true;
        SetHitbox(true);
        _bladeSweep?.BeginSweep(CurrentSequence);
        if (Object.HasStateAuthority) PollActiveWeaponHits();
    }

    private void CloseHitWindow()
    {
        IsHitWindowOpen = false;
        SetHitbox(false);
        _bladeSweep?.EndSweep();
    }

    private void SetHitbox(bool active)
    {
        if (weaponHitbox != null) weaponHitbox.enabled = active;
        if (hitboxDebugVisual != null) hitboxDebugVisual.enabled = false;
    }

    // ------------------------------------------------------------------ 4. hit resolution

    private void OnTriggerEnter(Collider other)
    {
        HandleTriggerOverlap(other);
    }

    private void OnTriggerStay(Collider other)
    {
        HandleTriggerOverlap(other);
    }

    private void HandleTriggerOverlap(Collider other)
    {
        if (!_isSpawned || !Object.HasStateAuthority) return;
        if (IsDead || other == null) return;

        var npc = other.GetComponentInParent<EnemyNPC>();
        if (npc != null)
        {
            TryHitNpc(npc, other);
            return;
        }

        var attacker = other.GetComponentInParent<PlayerCombat>();
        if (attacker == null || attacker == this || !attacker._isSpawned) return;

        // ป้องกันการฟันทำดาเมจเพื่อนร่วมทีมในโหมด Co-op (หากไม่ได้เปิด allowFriendlyFirePvp ทั้งสองฝั่ง)
        if (!allowFriendlyFirePvp || !attacker.allowFriendlyFirePvp) return;

        if (other != attacker.weaponHitbox || !attacker.IsHitWindowOpen || attacker.IsDead) return;
        if (!WeaponOverlapsBody(attacker)) return;
        if ((attacker.transform.position - transform.position).sqrMagnitude > maxHitDistance * maxHitDistance) return;

        NetworkId attackerId = attacker.Object.Id;
        if (_lastHitSequenceByAttacker.TryGetValue(attackerId, out int lastSeq) && lastSeq == attacker.CurrentSequence) return;
        _lastHitSequenceByAttacker[attackerId] = attacker.CurrentSequence;

        RPC_TakeDamage(attacker.TotalAttackDamage);
    }

    private void PollActiveWeaponHits()
    {
        if (!IsHitWindowOpen || weaponHitbox == null) return;
        // ไม่เรียก Physics.SyncTransforms() ทุกเฟรมขณะโจมตี (ลดอาการกระตุกตอนสแปมตีบนแมพที่มี MeshCollider 596 ชิ้น — BladeSweep ใช้พิกัด Transform โลกตรงๆ อยู่แล้ว)

        // 1) ตรวจการกวาดของใบดาบจริงแบบ Continuous Sweep (Anti-Tunneling + Exact Contact Point)
        if (_bladeSweep != null && _bladeSweep.IsSweepActive)
        {
            int count = _bladeSweep.SampleSweep(_bladeHitBuffer);
            for (int i = 0; i < count; i++)
            {
                BladeHitResult hit = _bladeHitBuffer[i];
                if (hit.Target != null && hit.Target.BodyCollider != null)
                {
                    TryHitNpc(hit.Target, hit.Target.BodyCollider, hasSweptContact: true, hit.HitPoint, hit.HitDirection);
                }
            }
        }

        // 2) ตรวจวงฟันกว้างของดาบใหญ่ (GreatSword Wide Frontal Cleave Arc: 2.90m–3.25m ถึงผิว Collider ศัตรู)
        //    แก้ปัญหาเก่าที่ต้องเดินชิดตัวศัตรูมากเกินไป ทำให้ดาบใหญ่กวาดโดนสมจริงตามความยาวใบดาบ!
        Vector3 origin = transform.position;
        Vector3 fwd = transform.forward;
        fwd.y = 0f;
        if (fwd.sqrMagnitude < 0.001f) fwd = Vector3.forward;
        fwd.Normalize();
        bool isHeavyOrFinisher = ComboStep >= 3 ||
                                 CurrentAttackKind == PlayerAttackKind.HeavyCombo ||
                                 CurrentAttackKind == PlayerAttackKind.RunHeavyAttack ||
                                 CurrentAttackKind == PlayerAttackKind.JumpHeavyAttack ||
                                 CurrentAttackKind == PlayerAttackKind.RunJumpHeavyAttack;
        float cleaveReach = isHeavyOrFinisher ? 3.25f : 2.90f;
        float cleaveHalfAngle = isHeavyOrFinisher ? 72f : 64f; // กวาดวงหน้า 128°-144°

        for (int i = 0; i < EnemyNPC.All.Count; i++)
        {
            EnemyNPC npc = EnemyNPC.All[i];
            if (npc == null || !npc.IsSpawned || !npc.IsAlive || npc.BodyCollider == null) continue;
            if (_bladeSweep != null && _bladeSweep.HasAlreadyHit(npc)) continue;

            // ตรวจว่าอยู่ในวงฟันดาบใหญ่ด้านหน้า (วัดถึงผิว Collider จริง)
            Vector3 closestEdge = npc.BodyCollider.ClosestPoint(origin + Vector3.up * 1.0f);
            Vector3 toEdge = closestEdge - origin;
            if (Mathf.Abs(toEdge.y) <= 1.75f)
            {
                Vector3 flat = new Vector3(toEdge.x, 0f, toEdge.z);
                float edgeDist = flat.magnitude;
                if (edgeDist <= cleaveReach && (edgeDist <= 0.85f || Vector3.Angle(fwd, flat / edgeDist) <= cleaveHalfAngle))
                {
                    Vector3 hitDir = edgeDist > 0.01f ? (flat / edgeDist) : fwd;
                    TryHitNpc(npc, npc.BodyCollider, hasSweptContact: true, closestEdge, hitDir);
                    continue;
                }
            }

            TryHitNpc(npc, npc.BodyCollider, hasSweptContact: false, Vector3.zero, Vector3.zero);
        }

        // 3) MMO PvP Melee Check: เมื่อเปิดธง PvP ตรงกันทั้งสองฝั่ง (นอกเขตปลอดภัยหรือในลานฝึกซ้อม!)
        if (IsPvpFlagged)
            PollPvpMeleeHitsAuthority();
    }

    private bool WeaponOverlapsBody(PlayerCombat attacker)
    {
        if (_bodyCollider == null || attacker.weaponHitbox == null) return false;

        Transform w = attacker.weaponHitbox.transform;
        Transform b = _bodyCollider.transform;
        return Physics.ComputePenetration(
            attacker.weaponHitbox, w.position, w.rotation,
            _bodyCollider, b.position, b.rotation,
            out _, out _);
    }

    // ------------------------------------------------------------------ NPC interaction

    private readonly Dictionary<NetworkId, int> _lastNpcHitSequence = new Dictionary<NetworkId, int>();
    private readonly Dictionary<NetworkId, float> _lastNpcAttackTime = new Dictionary<NetworkId, float>();
    private const float NpcDamageRangeSlack = 3.5f;

    /// <summary>
    /// คำนวณดาเมจและเงื่อนไข Critical Hit แบบเน้นฝีมือ (Skill-Based Critical Rework):
    ///   - ฮิต 1 และ ฮิต 2 (Light / Heavy): ไม่ติดคริติคอลอัตโนมัติ (ตัด ComboStep == 2 Auto-Crit และตัดสุ่ม % ออกทั้งหมด)
    ///   - ติด Critical Hit เฉพาะ 3 เงื่อนไขฝีมือเท่านั้น:
    ///       1) Combo Finisher (ฮิตสุดท้าย ComboStep >= 3): Light 1.55x / Heavy 1.75x
    ///       2) Timed Parry Counter-Slash (ตีศัตรูที่ติด Stagger หรือฟันสวนภายในหน้าต่างหลัง Perfect Parry): 1.75x
    ///       3) Stealth Assassination Backstab (ลอบสังหารมอนสเตอร์ทั่วไปจากด้านหลัง): 2.50x
    /// </summary>
    public int EvaluateSkillBasedStrike(
        int baseAtk,
        PlayerAttackKind attackKind,
        int comboStep,
        bool targetIsBoss,
        bool targetIsStaggered,
        bool parryCounterWindowActive,
        out bool isCrit,
        out bool isParryCounter,
        out float appliedMultiplier)
    {
        bool isStealthStrike = attackKind == PlayerAttackKind.StealthAssassination && !targetIsBoss;
        bool isHeavyStrike = attackKind == PlayerAttackKind.HeavyCombo ||
                             attackKind == PlayerAttackKind.RunHeavyAttack ||
                             attackKind == PlayerAttackKind.JumpHeavyAttack ||
                             attackKind == PlayerAttackKind.RunJumpHeavyAttack;

        // 1) เฉพาะฮิตสุดท้ายของคอมโบ (ComboStep >= 3) เท่านั้นที่เป็น Combo Finisher CRIT
        bool isComboFinisher = comboStep >= 3 &&
                               (attackKind == PlayerAttackKind.LightCombo || attackKind == PlayerAttackKind.HeavyCombo);

        // 2) ฟันสวนกลับใส่ศัตรูที่ติด Stagger หรือภายในหน้าต่างหลังปัดป้องสมบูรณ์ (Timed Parry Counter-Slash)
        isParryCounter = !isStealthStrike && (targetIsStaggered || parryCounterWindowActive);

        // 3) รวมเงื่อนไข Critical Hit (ไม่มีการสุ่ม % และไม่มีการคริใน Combo ฮิต 1–2)
        isCrit = isStealthStrike || isComboFinisher || isParryCounter;

        if (isStealthStrike)
        {
            appliedMultiplier = stealthBackstabCritMultiplier; // 2.50x Backstab CRIT
        }
        else if (isParryCounter)
        {
            // สวนกลับหลัง Perfect Parry การันตี CRIT 2.15x สมพลังดาบใหญ่!
            appliedMultiplier = Mathf.Max(parryCounterCritMultiplier, 2.15f);
        }
        else if (isComboFinisher)
        {
            // ฮิตปิดคอมโบดาบใหญ่ (ฮิต 3): ฟันหนักและทรงพลังมหาศาลสมความช้าของท่า (Light 3 = 1.95x CRIT, Heavy = 2.25x CRIT)
            appliedMultiplier = isHeavyStrike ? 2.25f : 1.95f;
        }
        else if (isHeavyStrike)
        {
            // ท่าฟันหนักดาบใหญ่: ดาเมจหนักมหาศาล 2.15x (ช้าแต่แรงสะใจ!)
            appliedMultiplier = 2.15f;
        }
        else if (attackKind == PlayerAttackKind.RunAttack || attackKind == PlayerAttackKind.JumpAttack)
        {
            appliedMultiplier = 1.30f;
        }
        else
        {
            // ท่าฟันดาบใหญ่ฮิต 1–2: แรงขึ้นชัดเจน (1.25x -> 1.45x) ชดเชยความช้าและน้ำหนักดาบใหญ่
            appliedMultiplier = comboStep == 2 ? 1.45f : 1.25f;
        }

        return Mathf.Max(1, Mathf.RoundToInt(baseAtk * appliedMultiplier));
    }

    private void TryHitNpc(EnemyNPC npc, Collider other)
    {
        TryHitNpc(npc, other, hasSweptContact: false, Vector3.zero, Vector3.zero);
    }

    private void TryHitNpc(EnemyNPC npc, Collider other, bool hasSweptContact, Vector3 sweptHitPoint, Vector3 sweptHitDir)
    {
        if (!IsHitWindowOpen || weaponHitbox == null) return;
        if (IsInSafeZone || SafeZone.IsPointInAnySafeZone(transform.position)) return;
        if (!npc.IsSpawned || !npc.IsAlive || npc.BodyCollider == null || other != npc.BodyCollider) return;

        Vector3 bladeBase = _bladeSweep != null ? _bladeSweep.BladeBaseWorld : weaponHitbox.transform.position;
        Vector3 bladeTip = _bladeSweep != null ? _bladeSweep.BladeTipWorld : weaponHitbox.transform.position + weaponHitbox.transform.forward * 1.35f;

        Vector3 hitPoint = sweptHitPoint;
        Vector3 hitDir = sweptHitDir;

        if (!hasSweptContact)
        {
            Transform w = weaponHitbox.transform;
            Transform b = npc.BodyCollider.transform;
            bool bladeOverlap = Physics.ComputePenetration(weaponHitbox, w.position, w.rotation, npc.BodyCollider, b.position, b.rotation, out _, out _);

            if (!bladeOverlap)
            {
                // ยอมรับระยะเผื่อวงฟันดาบใหญ่ (0.65m แนวราบ + 1.15m แนวตั้งสำหรับ Slime/Goblin)
                Vector3 closestOnBody = BladeSweepDetector.ClosestPointOnColliderToSegment(npc.BodyCollider, bladeBase, bladeTip);
                Vector3 closestOnBlade = BladeSweepDetector.ClosestPointOnSegment(bladeBase, bladeTip, closestOnBody);
                Vector3 diff = closestOnBody - closestOnBlade;
                const float maxPlanarGrace = 0.65f;
                const float maxVerticalGrace = 1.15f;
                float planarSqr = diff.x * diff.x + diff.z * diff.z;
                if (planarSqr > maxPlanarGrace * maxPlanarGrace || Mathf.Abs(diff.y) > maxVerticalGrace)
                    return;

                hitPoint = closestOnBody;
            }
            else
            {
                hitPoint = BladeSweepDetector.ClosestPointOnColliderToSegment(npc.BodyCollider, bladeBase, bladeTip);
            }
        }

        if (hitDir.sqrMagnitude < 0.001f)
        {
            hitDir = npc.transform.position - transform.position;
            hitDir.y = 0f;
            hitDir = hitDir.sqrMagnitude > 0.001f ? hitDir.normalized : transform.forward;
        }

        bool isLocalFallback2 = npc is TrainingDummyNPC localTdCheck2 && localTdCheck2.IsLocalFallback;
        NetworkId id = default;
        if (!isLocalFallback2)
        {
            if (!npc.HasValidNetState) return;
            id = npc.Object.Id;
            if (_lastNpcHitSequence.TryGetValue(id, out int seq) && seq == CurrentSequence) return;
            _lastNpcHitSequence[id] = CurrentSequence;
        }
        _bladeSweep?.MarkTargetHit(npc);

        bool npcIsBoss = !isLocalFallback2 && npc.IsBoss;
        int totalAtk = TotalAttackDamage;
        bool isStealthStrike = CurrentAttackKind == PlayerAttackKind.StealthAssassination && !npcIsBoss;
        bool isHeavyStrike = CurrentAttackKind == PlayerAttackKind.HeavyCombo ||
                             CurrentAttackKind == PlayerAttackKind.RunHeavyAttack ||
                             CurrentAttackKind == PlayerAttackKind.JumpHeavyAttack ||
                             CurrentAttackKind == PlayerAttackKind.RunJumpHeavyAttack;

        bool parryWindowReady = Time.time <= _parryCounterReadyUntil;
        int finalDamage = EvaluateSkillBasedStrike(
            totalAtk,
            CurrentAttackKind,
            ComboStep,
            npcIsBoss,
            !isLocalFallback2 && npc.IsStaggered,
            parryWindowReady,
            out bool isCrit,
            out bool isParryCounter,
            out float appliedMult);
        if (IsLocallyControlled && npcIsBoss && FishingInventoryState.HasDeepSetMastery)
            finalDamage = Mathf.Max(1, Mathf.RoundToInt(finalDamage * 1.06f));

        // เมื่อใช้โบนัสฟันสวนกลับหลัง Perfect Parry แล้ว ให้ล้างหน้าต่างทันที (1 Perfect Parry = 1 Counter CRIT)
        if (isParryCounter && parryWindowReady)
        {
            _parryCounterReadyUntil = -100f;
        }

        _lastCombatActivityTime = Time.time;

        Debug.Log($"[PlayerCombat] Swing #{CurrentSequence} ({CurrentAttackKind}, Combo {ComboStep}, x{appliedMult:0.00}{(isCrit ? " CRIT!" : "")}{(isParryCounter ? " PARRY-COUNTER!" : "")}) hit NPC {npc.name} (id={id}) for {finalDamage} (TotalATK={totalAtk}) at {hitPoint}.");
        if (npc is TrainingDummyNPC localTd2 && localTd2.IsLocalFallback)
        {
            localTd2.ApplyLocalFallbackHit(finalDamage, isCrit, hitPoint, hitDir);
            HitLanded?.Invoke(npc, finalDamage, isCrit);
            DetailedHitLanded?.Invoke(npc, finalDamage, isCrit, ComboStep);
        }
        else if (GmOneHitKill)
        {
            int lethal = Mathf.Max(finalDamage, npc.CurrentHealth);
            npc.RPC_GmInstantKill();
            HitLanded?.Invoke(npc, lethal, true);
            DetailedHitLanded?.Invoke(npc, lethal, true, ComboStep);
        }
        else
        {
            npc.RPC_TakeDamageWithCrit(finalDamage, isCrit, ComboStep, hitPoint, hitDir);
            HitLanded?.Invoke(npc, finalDamage, isCrit);
            DetailedHitLanded?.Invoke(npc, finalDamage, isCrit, ComboStep);
        }

        // ตอบสนองความหนักแน่นของการฟันฝั่งเครื่องผู้เล่น (Network-Safe Hit-Stop + Directional Camera Shake + FOV Punch)
        if (IsLocallyControlled)
        {
            float hitStopDur = isStealthStrike ? 0.090f
                : (isCrit || isHeavyStrike ? 0.068f : 0.048f);
            float shakeAmp = isStealthStrike ? 0.45f
                : (isCrit ? 0.34f : (isHeavyStrike ? 0.28f : 0.18f));
            float shakeDur = isStealthStrike ? 0.18f
                : (isCrit || isHeavyStrike ? 0.14f : 0.10f);
            float fovPunch = isStealthStrike ? -4.0f
                : (isCrit || isHeavyStrike ? -2.2f : 0f);

            TriggerLocalDirectionalHitFeedback(hitDir, hitStopDur, shakeAmp, shakeDur, fovPunch);
        }
    }

    public const float BossNpcDamageMaxRange = 42f;

    /// <summary>
    /// อนุญาตให้เฉพาะ StateAuthority ของมอนสเตอร์/บอส หรือเครื่องของเหยื่อเอง (สำหรับโปรเจกไทล์ฝั่ง local)
    /// ยิง RPC ดาเมจ/DoT ใส่ผู้เล่นได้เท่านั้น — ป้องกันผู้เล่นคนที่ 3 ยิง RPC ปลอมสังหารเพื่อนในโหมด PvE
    /// </summary>
    public static bool IsValidNpcDamageSource(PlayerRef rpcSource, PlayerRef npcAuthority, PlayerRef victimAuthority)
    {
        if (rpcSource == PlayerRef.None) return true; // local invocation inside same authority
        if (victimAuthority != PlayerRef.None && rpcSource == victimAuthority) return true;
        if (npcAuthority != PlayerRef.None && rpcSource == npcAuthority) return true;
        return npcAuthority == PlayerRef.None;
    }

    [Rpc(RpcSources.All, RpcTargets.StateAuthority)]
    public void RPC_ReceiveNpcDamage(NetworkId npcId, int patternDamageOverride = 0, RpcInfo info = default)
    {
        if (!Object.HasStateAuthority || IsDead) return;
        if (IsInSafeZone || SafeZone.IsPointInAnySafeZone(transform.position))
        {
            Debug.Log("[PlayerCombat] NPC damage blocked: player is inside Comfort Zone.");
            return;
        }

        if (Runner == null || !Runner.TryFindObject(npcId, out NetworkObject npcObject) || npcObject == null)
        {
            Debug.LogWarning($"[PlayerCombat] NPC damage rejected: object {npcId} not found.");
            return;
        }

        if (!IsValidNpcDamageSource(info.Source, npcObject.StateAuthority, Object.StateAuthority))
        {
            Debug.LogWarning($"[PlayerCombat] NPC damage rejected: unauthorized RPC source {info.Source} for NPC owned by {npcObject.StateAuthority}.");
            return;
        }

        var npc = npcObject.GetComponent<EnemyNPC>();
        if (npc == null || !npc.IsAlive)
        {
            Debug.LogWarning($"[PlayerCombat] NPC damage rejected: {npcId} is not a living EnemyNPC.");
            return;
        }

        float limit = npc.IsBoss ? BossNpcDamageMaxRange : Mathf.Max(14f, npc.AttackRange + NpcDamageRangeSlack);
        if ((npc.transform.position - transform.position).sqrMagnitude > limit * limit)
        {
            Debug.LogWarning($"[PlayerCombat] NPC damage rejected: {npc.name} out of range.");
            return;
        }

        float now = Time.time;
        float minInterval = npc.IsBoss ? Mathf.Min(0.18f, npc.AttackCooldown * 0.25f) : (npc.AttackCooldown * 0.4f);
        if (_lastNpcAttackTime.TryGetValue(npcId, out float last) && now - last < minInterval)
        {
            return;
        }
        _lastNpcAttackTime[npcId] = now;
        _lastCombatActivityTime = now;

        int maxAllowed = npc.IsBoss ? npc.ScaledAttackDamage * 2 : npc.ScaledAttackDamage + 4;
        int incoming = patternDamageOverride > 0
            ? Mathf.Clamp(patternDamageOverride, 1, maxAllowed)
            : npc.CurrentAttackDamage;
        Debug.Log($"[PlayerCombat] {npc.name} hits {name} for {incoming}.");
        ApplyIncomingDamageAuthority(incoming, npc);
    }

    public void HealSelf(int amount)
    {
        if (!_isSpawned || !Object.HasStateAuthority || IsDead || amount <= 0) return;
        int effectiveAmount = (IsLocallyControlled && FishingInventoryState.HasSwampSetMastery)
            ? Mathf.Max(1, Mathf.RoundToInt(amount * 1.15f))
            : amount;
        if (IsLocallyControlled && BossStatusEffectController.LocalInstance != null && BossStatusEffectController.LocalInstance.IsCursed)
        {
            effectiveAmount = Mathf.Max(1, Mathf.RoundToInt(effectiveAmount * BossStatusEffectController.LocalInstance.HealingEfficiencyMultiplier));
            FloatingDamagePopup.SpawnWarning(transform.position + Vector3.up * 2.15f,
                GameLocalization.T("CURSED (-50% HEAL)", "คำสาป (-50% ฮีล)"), new Color(0.28f, 0.96f, 0.52f, 1f), isBoss: false);
        }
        int before = NetworkHealth;
        NetworkHealth = Mathf.Min(MaxHealth, NetworkHealth + effectiveAmount);
        Debug.Log($"[PlayerCombat] Healed {NetworkHealth - before} ({before} -> {NetworkHealth}/{MaxHealth}).");
    }

    /// <summary>GM: ฟื้นฟู HP และ Stamina เต็มทันที</summary>
    public void GmFullRestore()
    {
        if (!_isSpawned || !Object.HasStateAuthority) return;
        if (IsDead)
        {
            GmReviveSelf();
            return;
        }
        NetworkHealth = MaxHealth;
        NetworkStamina = MaxStamina;
        _sprintExhaustedCooldown = false;
        HealthChanged?.Invoke(NetworkHealth, MaxHealth);
        StaminaChanged?.Invoke(NetworkStamina, MaxStamina);
    }

    /// <summary>GM: ชุบชีวิตตัวเองทันที ณ ตำแหน่งปัจจุบันพร้อม HP/Stamina เต็ม</summary>
    public void GmReviveSelf()
    {
        if (!_isSpawned || !Object.HasStateAuthority) return;
        if (_respawnRoutine != null)
        {
            StopCoroutine(_respawnRoutine);
            _respawnRoutine = null;
        }
        _lastHitSequenceByAttacker.Clear();
        NetworkHealth = MaxHealth;
        NetworkStamina = MaxStamina;
        _sprintExhaustedCooldown = false;
        _reviveInvulnerableUntil = Time.time + 2.0f;
        ApplyHealthState(forceNotify: true);
    }

    /// <summary>GM: เพิ่มแต้มสเตตัส (Stat Points) โดยตรง</summary>
    public void GmAddStatPoints(int amount)
    {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        if (!_isSpawned || !Object.HasStateAuthority || amount <= 0) return;
        NetworkUnspentStatPoints = Mathf.Clamp(NetworkUnspentStatPoints + amount, 0, 999);
        ProgressionChanged?.Invoke();
        PlayerSaveManager.RequestAutoSave("GM_AddStatPoints");
#endif
    }

    /// <summary>GM: ปรับเลเวลตัวละครตรงไปยังเป้าหมาย (1..MaxLevel — เปิดเฉพาะ Editor / Development Build เท่านั้น)</summary>
    public void GmSetLevel(int targetLevel)
    {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        if (!_isSpawned || !Object.HasStateAuthority) return;
        int clamped = Mathf.Clamp(targetLevel, 1, MaxLevel);
        int delta = clamped - NetworkLevel;
        NetworkLevel = clamped;
        if (clamped >= MaxLevel) NetworkExperience = 0;
        if (delta > 0) NetworkUnspentStatPoints += delta * StatPointsPerLevel;
        NetworkHealth = MaxHealth;
        NetworkStamina = MaxStamina;
        _sprintExhaustedCooldown = false;
        ProgressionChanged?.Invoke();
        HealthChanged?.Invoke(NetworkHealth, MaxHealth);
        StaminaChanged?.Invoke(NetworkStamina, MaxStamina);
        PlayerSaveManager.RequestAutoSave("GM_SetLevel");
#endif
    }
}
