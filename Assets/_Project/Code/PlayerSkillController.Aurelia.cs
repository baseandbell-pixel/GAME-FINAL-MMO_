using System;
using System.Collections;
using System.Collections.Generic;
using Fusion;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;

/// <summary>
/// Partial class of PlayerSkillController: Aurelia skill kits (Crimson Cyclone, Skill 2, AoE evaluation, anim/VFX RPCs, Solar Bastion). Pure cut-and-move preserving GUID 100%.
/// </summary>
public sealed partial class PlayerSkillController
{
    // ------------------------------------------------------------------ Skill 1: Crimson Cyclone ([Q])

    private IEnumerator RunCrimsonCycloneRoutine(bool empowered)
    {
        try
        {
            CharacterSkillSpec spec = AureliaSkillCatalog.CrimsonCyclone;
            float radius = empowered ? spec.EmpoweredRadius : spec.BaseRadius;
            float castStart = Time.time;
            int totalHitsLanded = 0;

            Vector3 stepDir = transform.forward;
            stepDir.y = 0f;
            if (stepDir.sqrMagnitude < 0.001f) stepDir = Vector3.forward;
            stepDir.Normalize();

            float stepMoved = 0f;
            float targetStep = AureliaSkillCatalog.Skill1ForwardStepDistance;
            float hit1Deadline = castStart + AureliaSkillCatalog.Skill1Hit1Time + 0.08f;

            // ช่วงง้างก่อนฮิต 1 + ก้าวเดินหน้าเล็กน้อย 0.60m ให้ท่าหมุนมีน้ำหนัก
            while (!_evSkillHit1 && Time.time < hit1Deadline)
            {
                if (!CanContinueSkillExecution()) yield break;
                if (stepMoved < targetStep)
                {
                    float deltaStep = Mathf.Min(targetStep - stepMoved, (targetStep / 0.35f) * Time.deltaTime);
                    if (TryAdvanceLeapSafely(stepDir, deltaStep, ignoreTarget: null))
                        stepMoved += deltaStep;
                    else
                        stepMoved = targetStep;
                }
                yield return null;
            }
            if (!CanContinueSkillExecution()) yield break;

            // ยิง VFX พายุหมุนให้ตรงเฟรมที่ดาบเหวี่ยงรอบ 1 จริง
            RPC_BroadcastCycloneVfx(empowered);

            // Wave 1 (ซิงก์ AnimEvent_SkillHit(1) @ ~0.41s)
            int wave1Hits = ApplyAoESkillHits(
                origin: transform.position,
                radius: radius,
                maxTargets: spec.MaxTargets,
                damageMultiplier: spec.BaseDamageMultiplier,
                isCrit: false,
                slot: SkillSlotIndex.Skill1,
                empowered: empowered,
                applySunder: false,
                staggerDuration: 0f,
                allowBossStagger: false,
                excludeSet: null);
            totalHitsLanded += wave1Hits;

            if (wave1Hits > 0)
            {
                _combat.TriggerLocalDirectionalHitFeedback(transform.right, 0.052f, 0.25f, 0.12f, -1.5f);
            }

            // รอ AnimEvent_SkillHit(2) @ ~0.74s (มี Timeout สำรอง)
            float hit2Deadline = castStart + AureliaSkillCatalog.Skill1Hit2Time + 0.10f;
            while (!_evSkillHit2 && Time.time < hit2Deadline)
            {
                if (!CanContinueSkillExecution()) yield break;
                yield return null;
            }
            if (!CanContinueSkillExecution()) yield break;

            float wave2Mult = empowered
                ? spec.BaseDamageMultiplier * spec.EmpoweredCritMultiplier
                : spec.BaseDamageMultiplier;

            int wave2Hits = ApplyAoESkillHits(
                origin: transform.position,
                radius: radius,
                maxTargets: spec.MaxTargets,
                damageMultiplier: wave2Mult,
                isCrit: empowered,
                slot: SkillSlotIndex.Skill1,
                empowered: empowered,
                applySunder: false,
                staggerDuration: AureliaSkillCatalog.Skill1NormalStaggerSeconds,
                allowBossStagger: false,
                excludeSet: null);
            totalHitsLanded += wave2Hits;

            if (wave2Hits > 0)
            {
                _combat.TriggerLocalDirectionalHitFeedback(-transform.right, empowered ? 0.075f : 0.058f, empowered ? 0.36f : 0.27f, empowered ? 0.16f : 0.13f, empowered ? -3.0f : -1.8f);
            }

            // Empowered Lifesteal (6% Max HP — strictly ONLY when >= 1 living enemy was actually hit!)
            if (empowered && totalHitsLanded > 0)
            {
                int healAmount = Mathf.Max(1, Mathf.RoundToInt(_combat.MaxHealth * AureliaSkillCatalog.Skill1EmpoweredLifestealRatio));
                _combat.HealSelf(healAmount);
                PlayerStatusHud.Instance?.ShowToast($"Crimson Cyclone Lifesteal +{healAmount} HP", new Color(0.45f, 1f, 0.65f, 1f), 1.4f);
            }

            float recoverDeadline = castStart + spec.CastLockDuration;
            while (!_evRecover && Time.time < recoverDeadline)
            {
                if (!CanContinueSkillExecution()) yield break;
                yield return null;
            }
        }
        finally
        {
            FinishSkillCast();
        }
    }

    // ------------------------------------------------------------------ Skill 2: Sovereign Breaker ([X]) — Auto Lock-On Dash Strike

    private IEnumerator RunSovereignBreakerRoutine(bool empowered, EnemyNPC lockedTarget, PlayerCombat lockedPvpTarget = null)
    {
        try
        {
            CharacterSkillSpec spec = AureliaSkillCatalog.SovereignBreaker;
            float castStart = Time.time;
            _breakerPrimaryHits.Clear();
            _breakerPrimaryPvpHits.Clear();

            Vector3 fallbackForward = transform.forward;
            fallbackForward.y = 0f;
            if (fallbackForward.sqrMagnitude < 0.001f) fallbackForward = Vector3.forward;
            fallbackForward.Normalize();

            bool usingPvpLock = lockedTarget == null && lockedPvpTarget != null && PlayerCombat.CanPvpDamage(_combat, lockedPvpTarget);
            float targetEdgeRadius = usingPvpLock ? 0.55f : GetEnemyHorizontalRadius(lockedTarget);
            float initialPlannedDist = usingPvpLock
                ? ComputePlannedSkill2DashDistanceToPoint(lockedPvpTarget.transform.position, targetEdgeRadius)
                : ComputePlannedSkill2DashDistance(lockedTarget, targetEdgeRadius);
            LastSkill2PlannedDashDistance = initialPlannedDist;

            // แสดงเส้นระยะพุ่ง + วงแดงล็อคเป้าเฉพาะเจ้าของเครื่อง (Owner-only)
            if (usingPvpLock)
                UpdateSkill2IndicatorToPoint(lockedPvpTarget.transform.position, fallbackForward, initialPlannedDist, targetEdgeRadius, empowered);
            else
                UpdateSkill2Indicator(lockedTarget, fallbackForward, initialPlannedDist, targetEdgeRadius, empowered);

            // คัตซีนอันติแบบ Hybrid (Local-Only):
            //   - ปกติ = สไตล์ Black Myth: Wukong โฉบข้างมุมเสยต่ำกระชับ
            //   - เกจเต็ม Empowered = สไตล์ Wuthering Waves / Genshin ซูมหน้าฮีโร่ + ป้ายชื่อสกิล + แถบหนังโรง
            // พร้อมให้ I-Frames ระหว่างคัตซีนเพื่อไม่ให้โดนบอสตบตายกลางช็อต
            if (IsLocallyControlled)
            {
                _combat?.GrantSkillInvulnerability(empowered ? 1.02f : 0.72f);
                Vector3 plannedFocus = usingPvpLock
                    ? lockedPvpTarget.transform.position
                    : (lockedTarget != null && lockedTarget.IsSpawned && lockedTarget.IsAlive
                        ? lockedTarget.transform.position
                        : transform.position + fallbackForward * Mathf.Max(2.0f, initialPlannedDist));
                bool hasFocus = usingPvpLock || (lockedTarget != null && lockedTarget.IsSpawned && lockedTarget.IsAlive);

                MysticVisualTheme theme = ResolveAureliaMysticTheme();
                string title;
                string subtitle;
                if (empowered)
                {
                    if (theme == MysticVisualTheme.Light)
                    {
                        title = GameLocalization.T("SOLAR EXECUTION", "พิพากษาสุริยัน");
                        subtitle = GameLocalization.T("Sovereign Light Overdrive", "ปลดปล่อยพลังศักดิ์สิทธิ์ขั้นสุด");
                    }
                    else if (theme == MysticVisualTheme.Dark)
                    {
                        title = GameLocalization.T("ABYSSAL EXECUTION", "ทัณฑ์อนธการ");
                        subtitle = GameLocalization.T("Eclipse Void Overdrive", "ปลดปล่อยพลังความมืดขั้นสุด");
                    }
                    else
                    {
                        title = GameLocalization.T("SOVEREIGN BREAKER", "ดาบราชันย์ทลายปฐพี");
                        subtitle = GameLocalization.T("Valor Overdrive Strike", "ฟาดผ่าปฐพีพลังเต็มพิกัด");
                    }
                }
                else
                {
                    title = GameLocalization.T("SOVEREIGN BREAKER", "ดาบราชันย์ทลายปฐพี");
                    subtitle = GameLocalization.T("GreatSword Cleave", "พุ่งฟาดดาบใหญ่");
                }

                PlayerFollowCamera.StartUltimateCutscene(empowered, isMage: false, fallbackForward, plannedFocus, hasFocus);
                UltimateCutsceneOverlayUI.Play(empowered, isMage: false, theme, title, subtitle);
                if (empowered && GameUserSettings.UltimateCutsceneEnabled)
                    _animDriver?.TriggerUltimateDramaticSlowMo(0.42f, 0.28f, 1.22f, 0.26f);
            }

            // 1) ช่วง Wind-up (~0.16s) รอ AnimEvent_SkillDashStart + หันหน้าตามเป้าและอัปเดตเส้นระยะพุ่ง
            float dashStartDeadline = castStart + AureliaSkillCatalog.Skill2LeapStartTime + 0.06f;
            while (!_evDashStart && Time.time < dashStartDeadline)
            {
                if (!CanContinueSkillExecution()) yield break;
                if (usingPvpLock && PlayerCombat.CanPvpDamage(_combat, lockedPvpTarget))
                {
                    RotateTowardPoint(lockedPvpTarget.transform.position, fallbackForward, 720f, Time.deltaTime);
                    UpdateSkill2IndicatorToPoint(lockedPvpTarget.transform.position, transform.forward, initialPlannedDist, targetEdgeRadius, empowered);
                }
                else
                {
                    RotateTowardSkill2Target(lockedTarget, fallbackForward, 720f, Time.deltaTime);
                    UpdateSkill2Indicator(lockedTarget, transform.forward, initialPlannedDist, targetEdgeRadius, empowered);
                }
                yield return null;
            }
            if (!CanContinueSkillExecution()) yield break;

            // 2) ช่วง Airborne Leap-Dash (~0.16s -> ~0.71s) ติดตามเป้าหมายแม้ศัตรูขยับ + ปิด Gravity ชั่วคราวแล้วคืนใน finally
            if (_rb != null && !_rb.isKinematic)
            {
                _savedGravityState = _rb.useGravity;
                _rb.useGravity = false;
                _gravitySuppressedByDash = true;
            }

            float dashStartTime = Time.time;
            float dashDuration = AureliaSkillCatalog.Skill2LeapDuration;
            float dashEndDeadline = dashStartTime + dashDuration + 0.06f;
            float maxTotalDash = (lockedTarget != null || usingPvpLock)
                ? AureliaSkillCatalog.Skill2MaxLeapDistance
                : AureliaSkillCatalog.Skill2NoTargetDashDistance;
            float traveled = 0f;
            float prevCurveT = 0f;

            while (!_evDashEnd && Time.time < dashEndDeadline)
            {
                if (!CanContinueSkillExecution()) yield break;

                float dt = Time.deltaTime;
                bool enemyAlive = lockedTarget != null && lockedTarget.IsSpawned && lockedTarget.IsAlive;
                bool pvpAlive = usingPvpLock && lockedPvpTarget != null && PlayerCombat.CanPvpDamage(_combat, lockedPvpTarget);
                bool targetAlive = enemyAlive || pvpAlive;

                Vector3 moveDir = fallbackForward;
                float remainingAllowed = Mathf.Max(0f, maxTotalDash - traveled);
                float desiredRemainDist = remainingAllowed;

                if (targetAlive)
                {
                    Vector3 targetWorldPos = enemyAlive ? lockedTarget.transform.position : lockedPvpTarget.transform.position;
                    RotateTowardPoint(targetWorldPos, fallbackForward, 720f, dt);
                    Vector3 toTarget = targetWorldPos - transform.position;
                    toTarget.y = 0f;
                    float centerDist = toTarget.magnitude;
                    if (centerDist > 0.05f) moveDir = toTarget / centerDist;

                    float desiredStop = targetEdgeRadius + AureliaSkillCatalog.Skill2StopOffsetFromTargetEdge;
                    desiredRemainDist = Mathf.Max(0f, centerDist - desiredStop);
                }
                else
                {
                    if (lockedTarget != null || usingPvpLock) break;
                }

                float normT = Mathf.Clamp01((Time.time - dashStartTime) / Mathf.Max(0.05f, dashDuration));
                float curveT = Mathf.SmoothStep(0f, 1f, normT);
                float deltaCurve = Mathf.Max(0f, curveT - prevCurveT);
                prevCurveT = curveT;

                float remainingCurve = Mathf.Max(0.05f, 1f - curveT + deltaCurve);
                float stepDist = targetAlive
                    ? Mathf.Min(desiredRemainDist, Mathf.Min(remainingAllowed, (desiredRemainDist / remainingCurve) * deltaCurve + desiredRemainDist * dt * 2.2f))
                    : Mathf.Min(remainingAllowed, maxTotalDash * deltaCurve);
                stepDist = Mathf.Min(stepDist, 0.55f);

                if (stepDist > 0.002f)
                {
                    if (TryAdvanceLeapSafely(moveDir, stepDist, ignoreTarget: enemyAlive ? lockedTarget : null))
                        traveled += stepDist;
                    else
                        break; // ชนกำแพง/ขอบ SafeZone/ขอบเหว -> หยุดอย่างปลอดภัย
                }

                if (pvpAlive)
                    UpdateSkill2IndicatorToPoint(lockedPvpTarget.transform.position, moveDir, Mathf.Max(0.8f, desiredRemainDist), targetEdgeRadius, empowered);
                else
                    UpdateSkill2Indicator(enemyAlive ? lockedTarget : null, moveDir, Mathf.Max(0.8f, desiredRemainDist), targetEdgeRadius, empowered);
                yield return null;
            }

            RestoreDashGravityIfNeeded();
            _rangeIndicator?.Hide();

            if (!CanContinueSkillExecution()) yield break;

        // 3) ช่วงดาบฟาดลงพื้น (DashEnd ~0.71s -> AnimEvent_SkillHit(3) ~0.83s): เปิด BladeSweep ตรวจโดนที่ใบดาบจริง!
            _skillSweepSequence++;
            _bladeSweep?.BeginSweep(_skillSweepSequence);

            float impactMult = empowered
                ? spec.BaseDamageMultiplier * spec.EmpoweredCritMultiplier
                : spec.BaseDamageMultiplier;
            float staggerDur = empowered
                ? AureliaSkillCatalog.Skill2EmpoweredBossStaggerSeconds
                : AureliaSkillCatalog.Skill2MobStaggerSeconds;

            // เผื่อหน้าต่างตรวจหลัง AnimEvent_SkillHit(3) อย่างน้อย 0.06s กรณีเฟรมกระแทกตรงกับจังหวะสลับท่า
            float impactDeadline = castStart + AureliaSkillCatalog.Skill2ImpactTime + 0.08f;
            int bladeHitsTotal = 0;

            while (!_evSkillHit3 && Time.time < impactDeadline)
            {
                if (!CanContinueSkillExecution()) yield break;
                if (usingPvpLock && PlayerCombat.CanPvpDamage(_combat, lockedPvpTarget))
                    RotateTowardPoint(lockedPvpTarget.transform.position, transform.forward, 540f, Time.deltaTime);
                else
                    RotateTowardSkill2Target(lockedTarget, transform.forward, 540f, Time.deltaTime);
                bladeHitsTotal += ProcessSkill2BladeSweepHits(impactMult, empowered, staggerDur);
                yield return null;
            }
            if (!CanContinueSkillExecution()) yield break;

            // ตรวจใบดาบอีกครั้งตรงเฟรมกระแทกพอดี (AnimEvent_SkillHit(3))
            bladeHitsTotal += ProcessSkill2BladeSweepHits(impactMult, empowered, staggerDur);

            // Impact Assist เฉพาะเป้าหมายหลักที่ล็อคไว้: ตรวจทั้งแนวใบดาบและระยะหน้าตัวผู้เล่นเผื่อจังหวะสวิงหรือบอสขยับถอยตอนง้างท่า
            if (lockedTarget != null && lockedTarget.IsSpawned && lockedTarget.IsAlive && !_breakerPrimaryHits.Contains(lockedTarget))
            {
                Vector3 bladeBase = _bladeSweep != null ? _bladeSweep.BladeBaseWorld : transform.position + Vector3.up * 0.9f;
                Vector3 bladeTip = _bladeSweep != null ? _bladeSweep.BladeTipWorld : transform.position + transform.forward * 1.45f;
                Vector3 closestOnBody = lockedTarget.BodyCollider != null
                    ? BladeSweepDetector.ClosestPointOnColliderToSegment(lockedTarget.BodyCollider, bladeBase, bladeTip)
                    : lockedTarget.transform.position + Vector3.up * 1.0f;
                Vector3 closestOnBlade = BladeSweepDetector.ClosestPointOnSegment(bladeBase, bladeTip, closestOnBody);
                float distToBlade = Vector3.Distance(closestOnBody, closestOnBlade);
                float planarEdgeDist = GetPlanarDistanceToEnemyEdge(transform.position, lockedTarget);
                Vector3 toTarget = closestOnBody - transform.position;
                toTarget.y = 0f;
                bool inFrontOrClose = planarEdgeDist <= 1.85f || toTarget.sqrMagnitude < 0.01f || Vector3.Dot(toTarget.normalized, transform.forward) > -0.25f;

                if (inFrontOrClose && (distToBlade <= Mathf.Max(2.35f, AureliaSkillCatalog.Skill2ImpactAssistRadius) || planarEdgeDist <= 3.05f))
                {
                    ApplySingleSkill2BladeHit(lockedTarget, closestOnBody, transform.forward, impactMult, empowered, staggerDur);
                    bladeHitsTotal++;
                }
            }

            _bladeSweep?.EndSweep();

            // จุดกระแทก VFX และคลื่นช็อกเวฟรอง: ยึดด้านหน้าของตัวละคร 1.1..2.3m (อิงปลายดาบจริงเมื่ออยู่หน้าตัว) เพื่อไม่ให้จุดกระแทกเลยเป้าตัวเล็ก
            Vector3 rawBladeImpact = _bladeSweep != null ? _bladeSweep.BladeTipWorld : transform.position + transform.forward * 1.45f;
            Vector3 flatBladeOffset = new Vector3(rawBladeImpact.x - transform.position.x, 0f, rawBladeImpact.z - transform.position.z);
            float forwardProj = Mathf.Clamp(Vector3.Dot(flatBladeOffset, transform.forward), 1.05f, 2.30f);
            Vector3 clampedImpactXZ = transform.position + transform.forward * forwardProj;
            float groundY = SandboxWorldSpawner.SampleGroundY(clampedImpactXZ, transform.position.y);
            Vector3 impactOrigin = new Vector3(clampedImpactXZ.x, groundY, clampedImpactXZ.z);

            // PvP Parity: ดาบหลักของ Aurelia [X] ทำดาเมจเต็ม (2.20x–3.63x * 0.55 PvP scaling) ใส่ผู้เล่น PvP ในระยะใบดาบ (และกันโดน Shockwave ซ้ำ!)
            bladeHitsTotal += ApplyPrimarySkill2PvpHits(impactOrigin, impactMult, empowered);

            RPC_BroadcastBreakerImpact(impactOrigin, empowered, isSecondaryWave: false);
            if (IsLocallyControlled)
            {
                PlayerFollowCamera.NotifyUltimateCutsceneImpact(impactOrigin);
                UltimateCutsceneOverlayUI.TriggerImpactFlash();
            }

            // Shockwave รองรอบปลายดาบ (65% ATK) ให้ศัตรูรอบข้าง — เป้าที่โดนดาบหลักแล้วไม่โดนซ้ำ!
            float shockRadius = empowered ? spec.EmpoweredRadius : AureliaSkillCatalog.Skill2SecondaryShockwaveRadius;
            int shockHits = ApplyAoESkillHits(
                origin: impactOrigin,
                radius: shockRadius,
                maxTargets: spec.MaxTargets,
                damageMultiplier: AureliaSkillCatalog.Skill2SecondaryShockwaveMultiplier,
                isCrit: false,
                slot: SkillSlotIndex.Skill2,
                empowered: empowered,
                applySunder: true,
                staggerDuration: AureliaSkillCatalog.Skill2MobStaggerSeconds * 0.7f,
                allowBossStagger: false,
                excludeSet: _breakerPrimaryHits,
                excludePvpSet: _breakerPrimaryPvpHits);

            int totalImpactHits = bladeHitsTotal + shockHits;
            if (totalImpactHits > 0)
            {
                _combat.TriggerLocalDirectionalHitFeedback(
                    Vector3.down,
                    empowered ? 0.095f : 0.072f,
                    empowered ? 0.65f : 0.50f,
                    empowered ? 0.28f : 0.22f,
                    empowered ? -6.0f : -4.0f);
            }
            else
            {
                _combat.TriggerLocalDirectionalHitFeedback(Vector3.down, 0f, 0.22f, 0.14f, -1.8f);
            }

            // Empowered Secondary Ground Shockwave Pulse (+45% ATK)
            if (empowered)
            {
                yield return new WaitForSeconds(AureliaSkillCatalog.Skill2EmpoweredPulseDelay);
                if (!CanContinueSkillExecution()) yield break;

                RPC_BroadcastBreakerImpact(impactOrigin, true, isSecondaryWave: true);

                int pulseHits = ApplyAoESkillHits(
                    origin: impactOrigin,
                    radius: shockRadius + 0.65f,
                    maxTargets: spec.MaxTargets,
                    damageMultiplier: AureliaSkillCatalog.Skill2EmpoweredPulseMultiplier,
                    isCrit: false,
                    slot: SkillSlotIndex.Skill2,
                    empowered: true,
                    applySunder: false,
                    staggerDuration: 0f,
                    allowBossStagger: false,
                    excludeSet: null);

                if (pulseHits > 0)
                    _combat.TriggerLocalDirectionalHitFeedback(Vector3.down, 0.045f, 0.28f, 0.16f, -2.5f);
            }

            float recoverDeadline = castStart + spec.CastLockDuration;
            while (!_evRecover && Time.time < recoverDeadline)
            {
                if (!CanContinueSkillExecution()) yield break;
                yield return null;
            }
        }
        finally
        {
            RestoreDashGravityIfNeeded();
            _bladeSweep?.EndSweep();
            _rangeIndicator?.Hide();
            FinishSkillCast();
        }
    }

    private float ComputePlannedSkill2DashDistance(EnemyNPC lockedTarget, float targetEdgeRadius)
    {
        if (lockedTarget == null || !lockedTarget.IsSpawned || !lockedTarget.IsAlive)
            return AureliaSkillCatalog.Skill2NoTargetDashDistance;
        return ComputePlannedSkill2DashDistanceToPoint(lockedTarget.transform.position, targetEdgeRadius);
    }

    private float ComputePlannedSkill2DashDistanceToPoint(Vector3 targetPos, float targetEdgeRadius)
    {
        Vector3 toTarget = targetPos - transform.position;
        toTarget.y = 0f;
        float desired = toTarget.magnitude - (targetEdgeRadius + AureliaSkillCatalog.Skill2StopOffsetFromTargetEdge);
        return Mathf.Clamp(desired, 0f, AureliaSkillCatalog.Skill2MaxLeapDistance);
    }

    private void RotateTowardSkill2Target(EnemyNPC target, Vector3 fallbackForward, float degPerSec, float dt)
    {
        if (target != null && target.IsSpawned && target.IsAlive)
            RotateTowardPoint(target.transform.position, fallbackForward, degPerSec, dt);
        else
            RotateTowardPoint(transform.position + fallbackForward, fallbackForward, degPerSec, dt);
    }

    private void RotateTowardPoint(Vector3 targetPos, Vector3 fallbackForward, float degPerSec, float dt)
    {
        Vector3 dir = fallbackForward;
        Vector3 to = targetPos - transform.position;
        to.y = 0f;
        if (to.sqrMagnitude > 0.01f) dir = to.normalized;
        if (dir.sqrMagnitude > 0.001f)
        {
            Quaternion wanted = Quaternion.LookRotation(dir, Vector3.up);
            transform.rotation = Quaternion.RotateTowards(transform.rotation, wanted, degPerSec * dt);
        }
    }

    private void UpdateSkill2Indicator(EnemyNPC lockedTarget, Vector3 dir, float plannedDist, float targetEdgeRadius, bool empowered)
    {
        if (!IsLocallyControlled || _rangeIndicator == null) return;
        bool hasTarget = lockedTarget != null && lockedTarget.IsSpawned && lockedTarget.IsAlive;
        Vector3 endPos = hasTarget
            ? lockedTarget.transform.position
            : transform.position + dir.normalized * Mathf.Max(1f, plannedDist);
        float ringRadius = hasTarget ? Mathf.Clamp(targetEdgeRadius + 0.45f, 0.85f, 3.0f) : 1.15f;
        _rangeIndicator.Show(transform.position, endPos, hasTarget, ringRadius, empowered, autoHideSeconds: 0.45f);
    }

    private void UpdateSkill2IndicatorToPoint(Vector3 targetPos, Vector3 dir, float plannedDist, float targetEdgeRadius, bool empowered)
    {
        if (!IsLocallyControlled || _rangeIndicator == null) return;
        float ringRadius = Mathf.Clamp(targetEdgeRadius + 0.45f, 0.85f, 3.0f);
        _rangeIndicator.Show(transform.position, targetPos, true, ringRadius, empowered, autoHideSeconds: 0.45f);
    }

    private int ApplyPrimarySkill2PvpHits(Vector3 impactOrigin, float impactMult, bool empowered)
    {
        if (_combat == null || !_combat.IsPvpFlagged || _combat.Object == null || !_combat.Object.IsValid) return 0;

        int baseAtk = Mathf.Max(1, _combat.TotalAttackDamage);
        int pvpDmg = Mathf.Max(1, Mathf.RoundToInt(baseAtk * impactMult * 0.55f));
        float bladeReach = empowered ? 2.45f : 2.10f;
        int hits = 0;

        for (int i = 0; i < PlayerCombat.All.Count; i++)
        {
            PlayerCombat target = PlayerCombat.All[i];
            if (!PlayerCombat.CanPvpDamage(_combat, target)) continue;
            if (_breakerPrimaryPvpHits.Contains(target)) continue;

            Vector3 diff = target.transform.position - impactOrigin;
            if (Mathf.Abs(diff.y) > 3.2f) continue;
            diff.y = 0f;
            if (diff.magnitude > bladeReach) continue;

            _breakerPrimaryPvpHits.Add(target);
            Vector3 hitDir = diff.sqrMagnitude > 0.001f ? diff.normalized : transform.forward;
            target.RPC_ReceivePvpDamage(_combat.Object.Id, pvpDmg, empowered, target.transform.position + Vector3.up * 1.1f, hitDir);
            hits++;
        }

        if (hits > 0)
        {
            _combat.MarkCombatActivity();
            _lastValorCombatTime = Time.time;
        }
        return hits;
    }

    private int ProcessSkill2BladeSweepHits(float impactMult, bool empowered, float staggerDur)
    {
        if (_bladeSweep == null || !_bladeSweep.IsSweepActive) return 0;
        int count = _bladeSweep.SampleSweep(_skillBladeHits, radiusOverride: 0.34f, edgeGraceOverride: 0.35f);
        int applied = 0;
        for (int i = 0; i < count; i++)
        {
            BladeHitResult hit = _skillBladeHits[i];
            if (hit.Target == null || !hit.Target.IsSpawned || !hit.Target.IsAlive) continue;
            if (_breakerPrimaryHits.Contains(hit.Target)) continue;

            ApplySingleSkill2BladeHit(hit.Target, hit.HitPoint, hit.HitDirection, impactMult, empowered, staggerDur);
            applied++;
        }
        return applied;
    }

    private void ApplySingleSkill2BladeHit(EnemyNPC npc, Vector3 hitPoint, Vector3 hitDir, float impactMult, bool empowered, float staggerDur)
    {
        if (npc == null || !_breakerPrimaryHits.Add(npc)) return;

        int baseAtk = Mathf.Max(1, _combat.TotalAttackDamage);
        int rawDamage = Mathf.Max(1, Mathf.RoundToInt(baseAtk * impactMult));

        if (npc is TrainingDummyNPC localTd && localTd.IsLocalFallback)
        {
            localTd.ApplyLocalFallbackHit(rawDamage, empowered, hitPoint, hitDir);
        }
        else if (npc.HasValidNetState)
        {
            npc.RPC_ApplySunder(AureliaSkillCatalog.Skill2SunderDurationSeconds);
            SunderApplied?.Invoke(npc);
            if (_combat != null && _combat.GmOneHitKill)
                npc.RPC_GmInstantKill();
            else
                npc.RPC_TakeSkillDamage(
                    (npc.IsBoss && FishingInventoryState.HasDeepSetMastery && _combat != null && _combat.IsLocallyControlled)
                        ? Mathf.Max(1, Mathf.RoundToInt(rawDamage * 1.06f))
                        : rawDamage,
                    isCrit: empowered, (byte)SkillSlotIndex.Skill2, empowered, hitPoint, hitDir);

            if (staggerDur > 0.05f)
                npc.RPC_ApplySkillStagger(staggerDur, allowBossStagger: empowered);
        }

        _combat.MarkCombatActivity();
        _lastValorCombatTime = Time.time;
    }

    private bool CanContinueSkillExecution()
    {
        if (!_isSpawned || _combat == null || _combat.IsDead) return false;
        if (_combat.IsInSafeZone || SafeZone.IsPointInAnySafeZone(transform.position)) return false;
        return true;
    }

    private void FinishSkillCast()
    {
        _activeCastRoutine = null;
        _localCasting = false;
        _castSafetyDeadline = -1f;
        RestoreDashGravityIfNeeded();
        _bladeSweep?.EndSweep();
        _rangeIndicator?.Hide();
        if (_capsule != null) _capsule.MovementLocked = _combat != null && _combat.IsDead;
        if (_combat != null) _combat.IsSkillCasting = false;
        if (_isSpawned && Object != null && Object.IsValid && Object.HasStateAuthority)
            NetworkIsCastingSkill = false;
    }

    /// <summary>
    /// ตรวจ CapsuleCast + Ground Raycast + SafeZone Boundary + Max Vertical Climb ก่อนเคลื่อนที่ระหว่างพุ่ง
    /// ยกเว้น Collider ของเป้าหมายที่ล็อคไว้เพื่อไม่ให้หยุดค้างก่อนถึงระยะฟาดดาบ แต่ยังกันทะลุกำแพง/รั้ว/เหว 100%
    /// </summary>
    private bool TryAdvanceLeapSafely(Vector3 dir, float stepDist, EnemyNPC ignoreTarget, bool ignoreAllEnemies = false)
    {
        if (stepDist <= 0.0001f) return true;

        Vector3 current = transform.position;
        Vector3 next = current + dir * stepDist;

        // ห้ามพุ่งทะลุเข้าไปใน Safe Zone
        if (SafeZone.IsPointInAnySafeZone(next))
            return false;

        // CapsuleCast ตรวจสิ่งกีดขวางแข็ง (กำแพง/รั้ว/เสา) — ยกเว้นตัวเป้าหมายที่ล็อค ผู้เล่นคนอื่น พื้น/ทางลาด และไอเทมดรอป
        float capsuleRadius = 0.34f;
        Vector3 p1 = current + Vector3.up * 0.65f;
        Vector3 p2 = current + Vector3.up * 1.65f;
        RaycastHit[] hits = Physics.CapsuleCastAll(p1, p2, capsuleRadius, dir, stepDist + 0.12f, leapObstacleMask, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < hits.Length; i++)
        {
            Collider col = hits[i].collider;
            if (col == null) continue;
            if (col.transform.IsChildOf(transform) || col.transform == transform) continue;
            if (ignoreTarget != null && (col.transform.IsChildOf(ignoreTarget.transform) || col.transform == ignoreTarget.transform)) continue;
            if (col.GetComponentInParent<PlayerCombat>() != null) continue;
            if (hits[i].normal.y >= 0.55f) continue; // ทางลาด/พื้นเดินได้ไม่ถือเป็นกำแพง
            if (col.GetComponentInParent<EnemyNPC>() != null && (ignoreAllEnemies || ignoreTarget != null)) continue; // มอนสเตอร์ไม่หยุดท่าพุ่ง/วาร์ป
            return false;
        }

        // Ground Raycast กันพุ่งตกเหว/ออกนอกพื้นที่เดินได้ และกันใช้สกิลปีนที่สูงเกิน 1.25m
        if (!Physics.Raycast(next + Vector3.up * 1.4f, Vector3.down, out RaycastHit groundHit, 3.6f, leapObstacleMask, QueryTriggerInteraction.Ignore))
            return false;
        if (groundHit.point.y - current.y > AureliaSkillCatalog.Skill2MaxVerticalClimbMeters)
            return false;

        Vector3 targetPos = new Vector3(next.x, Mathf.Lerp(current.y, groundHit.point.y, 0.65f), next.z);
        if (_cc != null && _cc.enabled)
        {
            _cc.Move(targetPos - current);
            if (_rb != null) _rb.position = transform.position;
        }
        else if (_rb != null && !_rb.isKinematic)
        {
            _rb.MovePosition(targetPos);
        }
        else
        {
            transform.position = targetPos;
        }

        return true;
    }

    // ------------------------------------------------------------------ Authoritative AoE Target Evaluation (Collider-Edge Accurate)

    private int ApplyAoESkillHits(
        Vector3 origin,
        float radius,
        int maxTargets,
        float damageMultiplier,
        bool isCrit,
        SkillSlotIndex slot,
        bool empowered,
        bool applySunder,
        float staggerDuration,
        bool allowBossStagger,
        HashSet<EnemyNPC> excludeSet,
        HashSet<PlayerCombat> excludePvpSet = null)
    {
        if (_combat == null || _combat.IsDead) return 0;
        if (_combat.IsInSafeZone || SafeZone.IsPointInAnySafeZone(transform.position)) return 0;

        _sTargetBuffer.Clear();

        for (int i = 0; i < EnemyNPC.All.Count; i++)
        {
            EnemyNPC npc = EnemyNPC.All[i];
            if (npc == null || !npc.IsSpawned || !npc.IsAlive) continue;
            if (excludeSet != null && excludeSet.Contains(npc)) continue;

            // วัดระยะแนวราบถึง "ผิว Collider" ของศัตรูจริง (ไม่ใช่แค่ Pivot)
            float edgeDist = GetPlanarDistanceToEnemyEdge(origin, npc);
            if (edgeDist > radius) continue;

            // กันตีทะลุกำแพงสูงหรือต่างระดับชั้นมากเกินไป (วัดจากจุดที่ใกล้สุดบน Collider เพื่อรองรับบอสบิน/ตัวสูง)
            float closestY = npc.BodyCollider != null
                ? npc.BodyCollider.ClosestPoint(origin + Vector3.up * 1.0f).y
                : npc.transform.position.y;
            if (Mathf.Abs(closestY - (origin.y + 1.0f)) > 4.5f) continue;

            _sTargetBuffer.Add(npc);
        }

        if (_sTargetBuffer.Count == 0)
            return ApplyPvpSkillAreaDamage(origin, radius, damageMultiplier, isCrit, excludePvpSet);

        _sTargetBuffer.Sort((a, b) =>
        {
            float da = GetPlanarDistanceToEnemyEdge(origin, a);
            float db = GetPlanarDistanceToEnemyEdge(origin, b);
            return da.CompareTo(db);
        });

        int count = Mathf.Min(maxTargets, _sTargetBuffer.Count);
        int baseAtk = Mathf.Max(1, _combat.TotalAttackDamage);
        int rawDamage = Mathf.Max(1, Mathf.RoundToInt(baseAtk * damageMultiplier));

        var hitSet = new HashSet<EnemyNPC>();
        int appliedHits = 0;

        for (int i = 0; i < count; i++)
        {
            EnemyNPC npc = _sTargetBuffer[i];
            if (npc == null || !hitSet.Add(npc)) continue;

            Vector3 hitPoint = npc.BodyCollider != null
                ? npc.BodyCollider.ClosestPoint(origin + Vector3.up * 1.0f)
                : npc.transform.position + Vector3.up * 1.0f;
            Vector3 hitDir = npc.transform.position - origin;
            hitDir.y = 0f;
            hitDir = hitDir.sqrMagnitude > 0.001f ? hitDir.normalized : transform.forward;

            if (npc is TrainingDummyNPC localTd2 && localTd2.IsLocalFallback)
            {
                localTd2.ApplyLocalFallbackHit(rawDamage, isCrit, hitPoint, hitDir);
            }
            else if (npc.HasValidNetState)
            {
                if (applySunder)
                {
                    npc.RPC_ApplySunder(AureliaSkillCatalog.Skill2SunderDurationSeconds);
                    SunderApplied?.Invoke(npc);
                }

                if (_combat != null && _combat.GmOneHitKill)
                    npc.RPC_GmInstantKill();
                else
                    npc.RPC_TakeSkillDamage(
                        (npc.IsBoss && FishingInventoryState.HasDeepSetMastery && _combat != null && _combat.IsLocallyControlled)
                            ? Mathf.Max(1, Mathf.RoundToInt(rawDamage * 1.06f))
                            : rawDamage,
                        isCrit, (byte)slot, empowered, hitPoint, hitDir);

                if (staggerDuration > 0.05f)
                {
                    npc.RPC_ApplySkillStagger(staggerDuration, allowBossStagger);
                }
            }

            appliedHits++;
        }

        appliedHits += ApplyPvpSkillAreaDamage(origin, radius, damageMultiplier, isCrit, excludePvpSet);

        if (appliedHits > 0)
        {
            _combat.MarkCombatActivity();
            _lastValorCombatTime = Time.time;
        }

        return appliedHits;
    }

    private int ApplyPvpSkillAreaDamage(Vector3 origin, float radius, float damageMultiplier, bool isCrit, HashSet<PlayerCombat> excludePvpSet = null)
    {
        if (_combat == null || !_combat.IsPvpFlagged || _combat.Object == null || !_combat.Object.IsValid) return 0;
        int baseAtk = Mathf.Max(1, _combat.TotalAttackDamage);
        int pvpDmg = Mathf.Max(1, Mathf.RoundToInt(baseAtk * damageMultiplier * 0.55f));
        int hits = 0;
        for (int i = 0; i < PlayerCombat.All.Count; i++)
        {
            PlayerCombat target = PlayerCombat.All[i];
            if (!PlayerCombat.CanPvpDamage(_combat, target)) continue;
            if (excludePvpSet != null && excludePvpSet.Contains(target)) continue;
            Vector3 diff = target.transform.position - origin;
            if (Mathf.Abs(diff.y) > 3.5f) continue;
            diff.y = 0f;
            if (diff.magnitude > radius + 0.7f) continue;

            Vector3 hitDir = diff.sqrMagnitude > 0.001f ? diff.normalized : transform.forward;
            target.RPC_ReceivePvpDamage(_combat.Object.Id, pvpDmg, isCrit, target.transform.position + Vector3.up * 1.1f, hitDir);
            hits++;
        }
        return hits;
    }

    // ------------------------------------------------------------------ Networked Animation & Owner-Bound VFX RPCs

    [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
    private void RPC_BroadcastSkillCast(byte slotByte, NetworkBool empowered, Vector3 origin, Vector3 forward)
    {
        SkillSlotIndex slot = (SkillSlotIndex)slotByte;

        // Play synced skill animation on this player's Animator
        _animDriver?.PlaySkillAnimation(slot);

        // ชูมุมกล้อง Action Camera สไตล์ Wukong / Where Winds Meet ตอนปล่อยสกิลใหญ่ [Q] / [X]
        if (IsLocallyControlled)
        {
            bool isMage = characterIdentity == CharacterIdentityId.Elara;
            PlayerFollowCamera.NotifySkillChoreography(slot, (bool)empowered || HasElaraComboOvercharge, isMage);
        }

        // Skill 1 VFX ถูกยิงตรงจังหวะ AnimEvent_SkillHit(1) ผ่าน RPC_BroadcastCycloneVfx
        if (slot == SkillSlotIndex.Skill2 && characterIdentity == CharacterIdentityId.Aurelia)
        {
            bool lightweightRemote = GameUserSettings.ShouldUseLightweightAllyVfx(IsLocallyControlled);
            SpawnSovereignLeapTrailVfx(empowered, lightweightRemote);
        }
        else if (slot == SkillSlotIndex.Skill3)
        {
            bool lightweightRemote = GameUserSettings.ShouldUseLightweightAllyVfx(IsLocallyControlled);
            if (characterIdentity == CharacterIdentityId.Elara)
                SpawnAstralBlinkVfx(origin, empowered, lightweightRemote);
            else
                SpawnSolarBastionVfx(empowered, lightweightRemote);
        }
    }

    // ------------------------------------------------------------------ Aurelia Skill 3: Solar Bastion ([Z])

    private IEnumerator RunSolarBastionRoutine(bool empowered)
    {
        try
        {
            CharacterSkillSpec spec = AureliaSkillCatalog.SolarBastion;
            float castStart = Time.time;

            if (Object != null && Object.HasStateAuthority)
            {
                float bastionDur = empowered ? 5.2f : 4.0f;
                _combat.ActivateSolarBastionBuff(bastionDur);
                _combat.RestoreStamina(empowered ? 38f : 28f);
                int heal = Mathf.Max(8, Mathf.RoundToInt(_combat.MaxHealth * (empowered ? 0.12f : 0.06f)));
                _combat.HealSelf(heal);
                if (!empowered)
                    AddValor(12f);
                BossStatusEffectController.EnsureFor(_combat)?.CleanseAllStatuses(grantBonusHeal: false, silentIfEmpty: true);
            }

            if (IsLocallyControlled)
            {
                if (empowered) GameAudioManager.Play(GameSfxCue.SkillEmpoweredCast);
                GameAudioManager.PlaySkill3(isMage: false);
                PlayerFollowCamera.ShakeActiveDirectional(Vector3.up, empowered ? 0.45f : 0.30f, 0.22f, empowered ? 2.6f : 1.6f);
                PlayerStatusHud.Instance?.ShowToast(
                    GameLocalization.T(
                        empowered ? "★ EMPOWERED SOLAR SANCTUARY! (-35% DMG 5.2s • Cleanse • +12% HP)" : "SOLAR BASTION! (-35% DMG 4s • Cleanse • +6% HP & +28 STA)",
                        empowered ? "★ ปราการสุริยันขั้นสุดยอด! (ลดดาเมจ 35% 5.2วิ • ล้างคำสาป • ฮีล 12%)" : "ปราการสุริยัน! (ลดดาเมจ 35% 4วิ • ล้างคำสาป • ฮีล 6% & +28 STA)"),
                    new Color(1f, 0.86f, 0.32f, 1f), 2.3f);
            }

            // จังหวะกระแทกโล่สุริยันปล่อยคลื่นกระแทกรอบตัว 360°
            float triggerAt = castStart + 0.14f;
            while (Time.time < triggerAt)
            {
                if (!CanContinueSkillExecution()) yield break;
                yield return null;
            }
            if (!CanContinueSkillExecution()) yield break;

            float radius = empowered ? Mathf.Max(5.6f, spec.EmpoweredRadius) : Mathf.Max(4.5f, spec.BaseRadius);
            float dmgMult = Mathf.Max(1.35f, spec.BaseDamageMultiplier) * (empowered ? 1.38f : 1f);
            int hits = ApplyAoESkillHits(
                origin: transform.position,
                radius: radius,
                maxTargets: spec.MaxTargets,
                damageMultiplier: dmgMult,
                isCrit: empowered,
                slot: SkillSlotIndex.Skill3,
                empowered: empowered,
                applySunder: empowered,
                staggerDuration: empowered ? 1.30f : 1.00f,
                allowBossStagger: empowered,
                excludeSet: null);

            if (hits > 0 && IsLocallyControlled)
            {
                _combat.TriggerLocalDirectionalHitFeedback(Vector3.up, empowered ? 0.055f : 0.036f, empowered ? 0.32f : 0.22f, 0.16f, -1.8f);
            }

            float recoverDeadline = castStart + spec.CastLockDuration;
            while (Time.time < recoverDeadline)
            {
                if (!CanContinueSkillExecution()) yield break;
                yield return null;
            }
        }
        finally
        {
            FinishSkillCast();
        }
    }
}
