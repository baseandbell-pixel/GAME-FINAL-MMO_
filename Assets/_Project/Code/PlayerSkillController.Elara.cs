using System;
using System.Collections;
using System.Collections.Generic;
using Fusion;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;

/// <summary>
/// Partial class of PlayerSkillController: Elara skill kits (Astral Blink, Astral Nova, Arcane Comet). Pure cut-and-move preserving GUID 100%.
/// </summary>
public sealed partial class PlayerSkillController
{
    // ------------------------------------------------------------------ Elara Skill 3: Astral Blink ([Z])

    private IEnumerator RunAstralBlinkRoutine(bool empowered)
    {
        try
        {
            CharacterSkillSpec spec = ElaraSkillCatalog.AstralBlink;
            float castStart = Time.time;
            Vector3 departPos = transform.position;

            if (Object != null && Object.HasStateAuthority)
            {
                // True 0.42s phase invulnerability (i-Frames) + Cleanse Chill/Burn + Stamina/Resonance sustain!
                _combat.GrantSkillInvulnerability(empowered ? 0.50f : 0.42f);
                _combat.RestoreStamina(empowered ? 30f : 20f);
                if (empowered)
                {
                    int heal = Mathf.Max(8, Mathf.RoundToInt(_combat.MaxHealth * 0.08f));
                    _combat.HealSelf(heal);
                }
                else
                {
                    AddValor(12f);
                }
                BossStatusEffectController.EnsureFor(_combat)?.CleanseAllStatuses(grantBonusHeal: false, silentIfEmpty: true);
            }
            if (IsLocallyControlled)
            {
                if (empowered) GameAudioManager.Play(GameSfxCue.SkillEmpoweredCast);
                GameAudioManager.PlaySkill3(isMage: true);
            }

            // ระเบิด Astral Singularity ณ จุดเดิมก่อนวาร์ปออก (ชะงักมอนระยะประชิด + ดาเมจสมดุล)
            float radius = empowered ? Mathf.Max(5.4f, spec.EmpoweredRadius) : Mathf.Max(4.2f, spec.BaseRadius);
            float dmgMult = Mathf.Max(1.40f, spec.BaseDamageMultiplier) * (empowered ? 1.38f : 1f);
            ApplyAoESkillHits(
                origin: departPos,
                radius: radius,
                maxTargets: spec.MaxTargets,
                damageMultiplier: dmgMult,
                isCrit: empowered,
                slot: SkillSlotIndex.Skill3,
                empowered: empowered,
                applySunder: false,
                staggerDuration: empowered ? 1.45f : 1.10f,
                allowBossStagger: empowered,
                excludeSet: null);

            // พุ่งเทเลพอร์ตระยะกลางแบบ Frame-Rate Independent (0.14s) ตามทิศกดเดิน (หรือถอยฉากออกจากศัตรู)
            Vector3 blinkDir = Vector3.zero;
            if (_capsule != null && PlayerFollowCamera.Active != null)
            {
                var kb = UnityEngine.InputSystem.Keyboard.current;
                float h = 0f, v = 0f;
                if (kb != null)
                {
                    if (kb.dKey.isPressed) h += 1f;
                    if (kb.aKey.isPressed) h -= 1f;
                    if (kb.wKey.isPressed) v += 1f;
                    if (kb.sKey.isPressed) v -= 1f;
                }
                if (Mathf.Abs(h) > 0.1f || Mathf.Abs(v) > 0.1f)
                {
                    Vector3 camFwd = PlayerFollowCamera.Active.transform.forward; camFwd.y = 0f; camFwd.Normalize();
                    Vector3 camRight = PlayerFollowCamera.Active.transform.right; camRight.y = 0f; camRight.Normalize();
                    blinkDir = (camFwd * v + camRight * h).normalized;
                }
            }
            if (blinkDir.sqrMagnitude < 0.01f)
            {
                blinkDir = -transform.forward;
                blinkDir.y = 0f;
                blinkDir = blinkDir.sqrMagnitude > 0.01f ? blinkDir.normalized : Vector3.back;
            }

            float totalDist = empowered ? 9.0f : 7.5f;
            const float warpDuration = 0.14f;
            float warped = 0f;
            float warpElapsed = 0f;
            while (warpElapsed < warpDuration && warped < totalDist)
            {
                if (!CanContinueSkillExecution()) yield break;
                float dt = Time.deltaTime;
                warpElapsed += dt;
                float targetDist = Mathf.Min(totalDist, totalDist * Mathf.Clamp01(warpElapsed / warpDuration));
                float remainStep = targetDist - warped;
                // แบ่งเดินทีละ <= 0.50m และ ignoreAllEnemies = true เพื่อให้วาร์ปผ่านมอนได้ลื่นไม่ติด 0m และไม่ทะลุกำแพงแม้ FPS ตก!
                bool blocked = false;
                while (remainStep > 0.01f)
                {
                    float sub = Mathf.Min(0.50f, remainStep);
                    if (!TryAdvanceLeapSafely(blinkDir, sub, ignoreTarget: null, ignoreAllEnemies: true))
                    {
                        blocked = true;
                        break;
                    }
                    warped += sub;
                    remainStep -= sub;
                }
                if (blocked) break;
                yield return null;
            }

            Vector3 arrivePos = transform.position;
            RPC_BroadcastElaraBlinkArrival(departPos, arrivePos, empowered);
            if (IsLocallyControlled)
            {
                PlayerFollowCamera.ShakeActiveDirectional(blinkDir, empowered ? 0.38f : 0.25f, 0.18f, empowered ? 3.0f : 2.0f);
                PlayerStatusHud.Instance?.ShowToast(
                    GameLocalization.T(
                        empowered ? "★ EMPOWERED ASTRAL BLINK! (Phase i-Frame • Cleanse • +8% HP)" : "ASTRAL BLINK! (Phase i-Frame • Cleanse • +20 STA)",
                        empowered ? "★ พริบตาแอสทรัลขั้นสุดยอด! (อมตะชั่วขณะ • ล้างสถานะ • ฮีล 8%)" : "พริบตาแอสทรัล! (อมตะชั่วขณะ • ล้างสถานะ • +20 STA)"),
                    new Color(0.52f, 0.92f, 1.00f, 1f), 2.0f);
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

    [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
    private void RPC_BroadcastElaraBlinkArrival(Vector3 departPos, Vector3 arrivePos, NetworkBool empowered)
    {
        SpawnAstralBlinkArrivalAndBeamVfx(departPos, arrivePos, empowered, !IsLocallyControlled);
    }

    private void SpawnSolarBastionVfx(bool empowered, bool lightweightRemote)
    {
        float radius = empowered ? Mathf.Max(5.6f, AureliaSkillCatalog.SolarBastion.EmpoweredRadius) : Mathf.Max(4.5f, AureliaSkillCatalog.SolarBastion.BaseRadius);
        float sanctuaryDur = empowered ? 5.2f : 4.0f;
        GetAureliaSkillColors(empowered, out Color primaryCol, out _, out _, out Color sparkA, out _, out _);

        var cat = EquipmentVisualCatalog.Instance;
        if (cat == null) return;
        MysticVisualTheme theme = ResolveAureliaMysticTheme();

        // 1) เอฟเฟกต์กดใช้จริงจาก Magic Effects FREE (ตัดเสากระบอก 6 ต้นและวงแหวนโปรโตไทป์ทิ้ง 100%!)
        Vector3 castPos = new Vector3(transform.position.x, transform.position.y + 0.08f, transform.position.z);
        GameObject circlePrefab = theme == MysticVisualTheme.Dark ? cat.hovlMagicCircleDarkPrefab : cat.hovlMagicCircleLightPrefab;
        SpawnHovlSkillPrefab(circlePrefab, castPos, Quaternion.identity, radius * 0.24f, primaryCol, 1.35f, alphaScale: 0.65f);
        if (!lightweightRemote)
        {
            GameObject burstPrefab = theme == MysticVisualTheme.Dark ? cat.hovlElectroHitPrefab : cat.hovlHolyHitPrefab;
            SpawnHovlSkillPrefab(burstPrefab, castPos + Vector3.up * 0.95f, Quaternion.identity, 0.95f, sparkA, 1.1f, alphaScale: 0.62f);
        }

        // 2) โล่พลังงานโปร่งใสติดตัว Aurelia ตลอดช่วงบัฟ (-35% DMG) — เห็นตัวละครข้างในชัดเจนไม่ทึบเป็นลูกบอล!
        var shieldRoot = new GameObject("VFX_Aurelia_SolarSanctuaryDome");
        shieldRoot.transform.SetParent(transform, false);
        float invY = 1f / Mathf.Max(0.1f, Mathf.Abs(transform.lossyScale.y));
        shieldRoot.transform.localPosition = Vector3.zero;
        shieldRoot.transform.localScale = Vector3.one * invY;

        GameObject shieldPrefab = theme == MysticVisualTheme.Dark
            ? (cat.hovlMagicShieldPinkPrefab != null ? cat.hovlMagicShieldPinkPrefab : cat.hovlMagicShieldYellowPrefab)
            : cat.hovlMagicShieldYellowPrefab;
        if (shieldPrefab != null)
        {
            // ปรับขนาดพอดีตัว (0.68x) และความโปร่งใสแบบกระจกพลังงาน (alphaScale 0.22f) ไม่บังตัวละคร!
            SpawnHovlSkillPrefab(shieldPrefab, new Vector3(0f, 0.98f, 0f), Quaternion.identity, 0.68f, primaryCol, sanctuaryDur, parent: shieldRoot.transform, loop: true, alphaScale: 0.22f);
        }
        if (circlePrefab != null)
        {
            SpawnHovlSkillPrefab(circlePrefab, new Vector3(0f, 0.05f, 0f), Quaternion.identity, 0.44f, primaryCol, sanctuaryDur, parent: shieldRoot.transform, loop: true, alphaScale: 0.48f);
        }

        var shieldRunner = shieldRoot.AddComponent<UltimateAnchoredAuraRunner>();
        shieldRunner.Init(duration: sanctuaryDur, spinDegreesPerSec: 45f, baseScale: invY, ownerCombat: _combat);
    }

    private void SpawnAstralBlinkVfx(Vector3 atPos, bool empowered, bool lightweightRemote)
    {
        float radius = empowered ? Mathf.Max(5.4f, ElaraSkillCatalog.AstralBlink.EmpoweredRadius) : Mathf.Max(4.2f, ElaraSkillCatalog.AstralBlink.BaseRadius);
        var root = new GameObject("VFX_Elara_AstralBlinkDepart");
        root.transform.position = new Vector3(atPos.x, atPos.y + 0.12f, atPos.z);

        var outerRing = BuildFlatRingMesh("BlinkDepartOuter", radius * 0.64f, radius, lightweightRemote ? 16 : 28, GetArcaneVfxMaterial(violetAccent: true));
        outerRing.transform.SetParent(root.transform, false);

        var innerRing = BuildFlatRingMesh("BlinkDepartInner", radius * 0.28f, radius * 0.46f, lightweightRemote ? 12 : 20, GetArcaneVfxMaterial(violetAccent: false));
        innerRing.transform.SetParent(root.transform, false);
        innerRing.transform.localPosition = new Vector3(0f, 0.08f, 0f);

        // ร่างแสง Astral Afterimage เสารัศมี ณ จุดเดิมก่อนแตกเป็นสะเก็ดดาว
        CreateUltimatePrimitive(root.transform, "AstralAfterimageCore", PrimitiveType.Cylinder,
            new Vector3(0f, 1.15f, 0f), new Vector3(0.68f, 1.15f, 0.68f),
            new Color(0.55f, 0.86f, 1.00f, 0.52f));

        SpawnPlayerSkillSparkBurst(atPos + Vector3.up * 0.9f, radius * 0.78f,
            new Color(0.66f, 0.34f, 1.00f, 1f), new Color(0.38f, 0.95f, 1.00f, 1f), lightweightRemote ? 14 : (empowered ? 34 : 24));

        var anim = root.AddComponent<UltimateCataclysmVfxRunner>();
        anim.Init(duration: 0.62f, spinDegreesPerSec: -380f, startScale: 0.28f, endScale: 1.08f, riseSpeed: 0.14f, fadePointLight: null);
    }

    private void SpawnAstralBlinkArrivalAndBeamVfx(Vector3 departPos, Vector3 arrivePos, bool empowered, bool lightweightRemote)
    {
        // 1) ลำแสง Astral Warp Beam เชื่อมจุดออกตัว -> จุดโผล่ข้ามสนามรบ!
        Vector3 p0 = departPos + Vector3.up * 1.05f;
        Vector3 p1 = arrivePos + Vector3.up * 1.05f;
        Vector3 delta = p1 - p0;
        float dist = delta.magnitude;
        if (dist > 0.6f)
        {
            var beamRoot = new GameObject("VFX_Elara_AstralWarpBeam");
            beamRoot.transform.position = (p0 + p1) * 0.5f;
            beamRoot.transform.rotation = Quaternion.LookRotation(delta / dist, Vector3.up);

            CreateUltimatePrimitive(beamRoot.transform, "WarpRibbonOuter", PrimitiveType.Cube,
                Vector3.zero, new Vector3(empowered ? 0.52f : 0.36f, empowered ? 0.52f : 0.36f, dist),
                new Color(0.64f, 0.32f, 1.00f, 0.44f));
            CreateUltimatePrimitive(beamRoot.transform, "WarpRibbonCore", PrimitiveType.Cube,
                Vector3.zero, new Vector3(0.16f, 0.16f, dist),
                new Color(0.52f, 0.96f, 1.00f, 0.86f));

            var beamRunner = beamRoot.AddComponent<UltimateStaticPillarVfxRunner>();
            beamRunner.Init(duration: 0.42f, dropFromHeight: 0f, shrinkXZOnly: false, fadePointLight: null);
        }

        // 2) วงแสง Dimensional Arrival Flash ณ จุดที่ Elara วาร์ปมาถึง
        var arrRoot = new GameObject("VFX_Elara_AstralBlinkArrive");
        arrRoot.transform.position = new Vector3(arrivePos.x, arrivePos.y + 0.14f, arrivePos.z);

        var arrRing = BuildFlatRingMesh("BlinkArriveRing", 0.55f, empowered ? 2.45f : 1.95f, lightweightRemote ? 14 : 24, GetArcaneVfxMaterial(violetAccent: false));
        arrRing.transform.SetParent(arrRoot.transform, false);

        Light flashLight = null;
        // งดสร้าง PointLight ชั่วคราวในสกิลเพื่อคุมเฟรมเรต 60+ FPS และกัน URP 6 RenderGraph ForwardLights NRE

        SpawnPlayerSkillSparkBurst(arrivePos + Vector3.up * 0.9f, 2.4f,
            new Color(0.38f, 0.94f, 1.00f, 1f), new Color(0.92f, 0.96f, 1.00f, 1f), lightweightRemote ? 12 : 24);

        var arrAnim = arrRoot.AddComponent<UltimateCataclysmVfxRunner>();
        arrAnim.Init(duration: 0.50f, spinDegreesPerSec: 440f, startScale: 0.35f, endScale: 1.15f, riseSpeed: 0.25f, fadePointLight: flashLight);
    }

    // ------------------------------------------------------------------ Elara Skill 1: Astral Nova ([Q])

    private IEnumerator RunAstralNovaRoutine(bool empowered)
    {
        try
        {
            var spec = ElaraSkillCatalog.AstralNova;
            float castStart = Time.time;
            float triggerDeadline = castStart + ElaraSkillCatalog.Skill1TriggerFallbackDelay;
            while (!_evSkillHit1 && Time.time < triggerDeadline)
            {
                if (!CanContinueSkillExecution()) yield break;
                yield return null;
            }

            if (!CanContinueSkillExecution()) yield break;

            RPC_BroadcastElaraNovaVfx(empowered);
            if (IsLocallyControlled)
                GameAudioManager.Play(empowered ? GameSfxCue.SkillEmpoweredCast : GameSfxCue.MageNovaCast);

            float radius = empowered ? spec.EmpoweredRadius : spec.BaseRadius;
            float dmgMult = spec.BaseDamageMultiplier * (empowered ? spec.EmpoweredCritMultiplier : 1f);
            float staggerDur = empowered ? ElaraSkillCatalog.Skill1EmpoweredStaggerSeconds : ElaraSkillCatalog.Skill1NormalStaggerSeconds;

            int hits = ApplyAoESkillHits(
                transform.position,
                radius,
                spec.MaxTargets,
                dmgMult,
                isCrit: empowered,
                SkillSlotIndex.Skill1,
                empowered,
                applySunder: false,
                staggerDuration: staggerDur,
                allowBossStagger: empowered,
                excludeSet: null);

            if (hits > 0)
            {
                // แรงกระแทกวงเวทย์ผลักมอนสเตอร์ที่ประชิดตัวถอยหลัง + ดูดพลังฟื้นฟูเลือดเมื่อ Empowered
                if (empowered && Object.HasStateAuthority)
                {
                    int heal = Mathf.Max(5, Mathf.RoundToInt(_combat.MaxHealth * ElaraSkillCatalog.Skill1EmpoweredHealRatio));
                    _combat.HealSelf(heal);
                    PlayerStatusHud.Instance?.ShowToast($"Astral Nova Barrier +{heal} HP", new Color(0.45f, 0.92f, 1f, 1f), 1.4f);
                }

                if (IsLocallyControlled)
                {
                    GameAudioManager.Play(empowered ? GameSfxCue.SkillEmpoweredCast : GameSfxCue.SwordHit);
                    _combat.TriggerLocalDirectionalHitFeedback(Vector3.up, empowered ? 0.045f : 0.025f, empowered ? 0.28f : 0.17f, 0.16f, empowered ? -2.2f : -1.0f);
                }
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

    // ------------------------------------------------------------------ Elara Skill 2: Arcane Comet ([X])

    private IEnumerator RunArcaneCometRoutine(bool empowered, EnemyNPC autoTarget, PlayerCombat autoPvpTarget = null)
    {
        try
        {
            var spec = ElaraSkillCatalog.ArcaneComet;
            float castStart = Time.time;

            // เช็กเงื่อนไข Combo Overcharge จากการจบคอมโบ 3 ฮิต (ซ้าย->ขวา->2มือ): ขยายวงระเบิด +30% และเพิ่มดาเมจหมู่ +35%!
            bool comboOvercharged = HasElaraComboOvercharge;
            if (comboOvercharged)
            {
                _elaraComboOverchargeUntil = -100f;
                if (IsLocallyControlled)
                {
                    FloatingDamagePopup.SpawnWarning(
                        transform.position + Vector3.up * 2.35f,
                        GameLocalization.T("COMBO CATACLYSM!", "คอมโบมหาประลัย!"),
                        new Color(1.0f, 0.56f, 0.16f, 1f), isBoss: true);
                }
            }

            bool hasEnemyTarget = autoTarget != null && autoTarget.IsSpawned && autoTarget.IsAlive;
            bool hasPvpTarget = !hasEnemyTarget && autoPvpTarget != null && PlayerCombat.CanPvpDamage(_combat, autoPvpTarget);
            bool hasTarget = hasEnemyTarget || hasPvpTarget;
            Vector3 impactOrigin;
            if (hasEnemyTarget)
            {
                impactOrigin = autoTarget.transform.position;
            }
            else if (hasPvpTarget)
            {
                impactOrigin = autoPvpTarget.transform.position;
            }
            else
            {
                Vector3 fwd = transform.forward; fwd.y = 0f;
                if (fwd.sqrMagnitude < 0.001f) fwd = Vector3.forward;
                fwd.Normalize();
                impactOrigin = transform.position + fwd * ElaraSkillCatalog.Skill2NoTargetDistance;
            }
            impactOrigin.y = SandboxWorldSpawner.SampleGroundY(impactOrigin, impactOrigin.y);
            LastSkill2PlannedDashDistance = Vector3.Distance(transform.position, impactOrigin);

            float baseRadius = empowered ? spec.EmpoweredRadius : spec.BaseRadius;
            float radius = comboOvercharged ? (baseRadius * ElaraSkillCatalog.ComboOverchargeSkill2RadiusBonus) : baseRadius;
            bool superShower = empowered || comboOvercharged;
            int meteorCount = superShower ? ElaraSkillCatalog.Skill2EmpoweredMeteorCount : ElaraSkillCatalog.Skill2NormalMeteorCount; // 4 ก้อนปกติ / 6 ก้อนเมื่อ Empowered หรือ Combo Overcharge!
            float meteorStagger = superShower ? ElaraSkillCatalog.Skill2EmpoweredMeteorStaggerSeconds : ElaraSkillCatalog.Skill2MeteorStaggerSeconds;
            float fallDuration = SuppressBuiltinMageSkillVfx ? 0.92f : ElaraSkillCatalog.Skill2CometFallDuration;
            if (SuppressBuiltinMageSkillVfx) meteorStagger = superShower ? 0.06f : 0.08f;
            float totalRainDuration = (meteorCount - 1) * meteorStagger + fallDuration;
            int showerSeed = UnityEngine.Random.Range(1, 65535);

            if (IsLocallyControlled && _rangeIndicator != null)
            {
                _rangeIndicator.Show(
                    transform.position,
                    impactOrigin,
                    hasTarget,
                    radius,
                    superShower,
                    autoHideSeconds: totalRainDuration + 0.25f,
                    arcaneTheme: true);
            }

            // ส่งสัญญาณเรียกสายฝนอุกกาบาต (4–6 ก้อน) พุ่งลงทั่ววงเป้าหมายบนทุกเครื่องในห้อง Co-op ด้วย RPC เดียว!
            RPC_BroadcastElaraMeteorShowerCast(impactOrigin, radius, meteorCount, showerSeed, superShower);
            if (IsLocallyControlled)
            {
                GameAudioManager.Play(superShower ? GameSfxCue.SkillEmpoweredCast : GameSfxCue.Skill1Swing);
                _combat?.GrantSkillInvulnerability(superShower ? 1.05f : 0.72f);

                Vector3 castFwd = impactOrigin - transform.position;
                castFwd.y = 0f;
                if (castFwd.sqrMagnitude < 0.01f) castFwd = transform.forward;
                MysticVisualTheme theme = ResolveAureliaMysticTheme();
                string title = superShower
                    ? GameLocalization.T("CELESTIAL CATACLYSM", "มหาภัยอุกกาบาตดารา")
                    : GameLocalization.T("ARCANE COMET", "ดาวหางอาคม");
                string subtitle = superShower
                    ? GameLocalization.T("Resonance Overdrive", "ปลดปล่อยพลังเวทขั้นสุด")
                    : GameLocalization.T("Starfall Barrage", "ฝนดาวตกทำลายล้าง");

                PlayerFollowCamera.StartUltimateCutscene(superShower, isMage: true, castFwd, impactOrigin, hasImpactFocus: true);
                UltimateCutsceneOverlayUI.Play(superShower, isMage: true, theme, title, subtitle);
                if (superShower && GameUserSettings.UltimateCutsceneEnabled)
                    _animDriver?.TriggerUltimateDramaticSlowMo(0.44f, 0.28f, 1.20f, 0.24f);
            }

            float mainMult = spec.BaseDamageMultiplier * (empowered ? spec.EmpoweredCritMultiplier : 1f);
            if (comboOvercharged) mainMult *= ElaraSkillCatalog.ComboOverchargeSkill2DamageBonus;

            // ประมวลผลดาเมจทีละก้อนตามเวลาตกกระทบจริงของอุกกาบาตแต่ละลูก (ก้อน 1..N-1 กระจายรอบวง + ก้อนสุดท้ายถล่มกลางวง!)
            int totalHits = 0;
            for (int m = 0; m < meteorCount; m++)
            {
                bool isFinal = (m == meteorCount - 1);
                float dropDelay = m * meteorStagger;
                // Strictly monotonic impact schedule so no meteor overtakes a previous one and gets dropped by 0.06s rate-limit
                float mFallDur = isFinal ? fallDuration * 1.08f : fallDuration;
                float impactAt = castStart + dropDelay + mFallDur;
                while (Time.time < impactAt)
                {
                    if (!CanContinueSkillExecution()) yield break;
                    yield return null;
                }
                if (!CanContinueSkillExecution()) yield break;

                Vector3 dropPos = ArcaneProjectile.ComputeMeteorImpactPoint(impactOrigin, radius, m, meteorCount, showerSeed);
                float blastRadius = isFinal ? radius : Mathf.Max(2.35f, radius * 0.64f);
                // Balanced boss burst (~4.6x-5.2x total instead of 11.2x) while keeping the final Supernova hit punchy
                float meteorDamageMult = isFinal
                    ? (mainMult * (superShower ? 0.44f : 0.48f))
                    : (mainMult * (superShower ? 0.18f : 0.24f));

                RPC_BroadcastElaraCometImpact(dropPos, superShower, isSecondaryWave: !isFinal);

                int hits = ApplyAoESkillHits(
                    dropPos,
                    blastRadius,
                    comboOvercharged ? spec.MaxTargets + 4 : spec.MaxTargets,
                    meteorDamageMult,
                    isCrit: isFinal && superShower,
                    SkillSlotIndex.Skill2,
                    superShower,
                    applySunder: (m == 0 || isFinal),
                    staggerDuration: isFinal ? ElaraSkillCatalog.Skill2MobStaggerSeconds : 0.35f,
                    allowBossStagger: isFinal && superShower,
                    excludeSet: null);
                totalHits += hits;

                if (IsLocallyControlled)
                {
                    if (m == 0)
                    {
                        PlayerFollowCamera.NotifyUltimateCutsceneImpact(impactOrigin);
                        UltimateCutsceneOverlayUI.TriggerImpactFlash();
                    }
                    else if (isFinal)
                    {
                        UltimateCutsceneOverlayUI.TriggerImpactFlash();
                    }

                    if (isFinal)
                    {
                        GameAudioManager.Play(totalHits > 0 ? GameSfxCue.Skill2Slam : GameSfxCue.Skill1Swing);
                        _combat.TriggerLocalDirectionalHitFeedback(
                            Vector3.down,
                            hits > 0 ? (superShower ? 0.065f : 0.035f) : 0f,
                            superShower ? 0.44f : 0.28f,
                            0.22f,
                            superShower ? -3.4f : -2.0f);
                    }
                    else
                    {
                        GameAudioManager.Play(GameSfxCue.Skill1Swing);
                        _combat.TriggerLocalDirectionalHitFeedback(
                            Vector3.down,
                            0f,
                            superShower ? 0.16f : 0.11f,
                            0.11f,
                            -0.75f);
                    }
                }
            }

            // เมื่อ Empowered (100 Astral Resonance) หรือติด Combo Overcharge: ระเบิดคลื่นช็อกเวฟรอบสุดท้ายหลังฝนอุกกาบาต!
            if (superShower)
            {
                yield return new WaitForSeconds(ElaraSkillCatalog.Skill2EmpoweredAftershockDelay);
                if (!CanContinueSkillExecution()) yield break;

                RPC_BroadcastElaraCometImpact(impactOrigin, true, isSecondaryWave: true);
                int waveHits = ApplyAoESkillHits(
                    impactOrigin,
                    radius + 0.85f,
                    spec.MaxTargets + 4,
                    spec.BaseDamageMultiplier * ElaraSkillCatalog.Skill2EmpoweredAftershockMultiplier * (comboOvercharged ? 1.20f : 1f),
                    isCrit: true,
                    SkillSlotIndex.Skill2,
                    empowered: true,
                    applySunder: false,
                    staggerDuration: ElaraSkillCatalog.Skill2EmpoweredBossStaggerSeconds,
                    allowBossStagger: true,
                    excludeSet: null);

                if (waveHits > 0 && IsLocallyControlled)
                    _combat.TriggerLocalDirectionalHitFeedback(Vector3.down, 0.04f, 0.28f, 0.16f, -2.2f);
            }

            float recoverDeadline = Mathf.Max(castStart + spec.CastLockDuration, castStart + totalRainDuration + 0.12f);
            while (!_evRecover && Time.time < recoverDeadline)
            {
                if (!CanContinueSkillExecution()) yield break;
                yield return null;
            }
        }
        finally
        {
            _rangeIndicator?.Hide();
            FinishSkillCast();
        }
    }

    [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
    private void RPC_BroadcastElaraNovaVfx(NetworkBool empowered)
    {
        ElaraSkillVfxTriggered?.Invoke(_combat, this, SkillSlotIndex.Skill1, empowered, transform.position);
        if (SuppressBuiltinMageSkillVfx) return;

        bool lightweightRemote = GameUserSettings.ShouldUseLightweightAllyVfx(IsLocallyControlled);
        float radius = empowered ? ElaraSkillCatalog.AstralNova.EmpoweredRadius : ElaraSkillCatalog.AstralNova.BaseRadius;
        var root = new GameObject("VFX_Elara_AstralNova");
        root.transform.SetParent(transform, false);
        root.transform.localPosition = new Vector3(0f, 0.45f, 0f);

        var outerRing = BuildFlatRingMesh("NovaOuter", radius * 0.72f, radius, lightweightRemote ? 16 : 28,
            GetArcaneVfxMaterial(violetAccent: empowered));
        outerRing.transform.SetParent(root.transform, false);

        if (!lightweightRemote)
        {
            var innerRing = BuildFlatRingMesh("NovaInner", radius * 0.34f, radius * 0.56f, 22,
                GetArcaneVfxMaterial(violetAccent: !empowered));
            innerRing.transform.SetParent(root.transform, false);
            innerRing.transform.localPosition = new Vector3(0f, 0.18f, 0f);
            ArcaneProjectile.SpawnBurstVisual(transform.position + Vector3.up * 0.65f, empowered ? 1.85f : 1.35f, empowered);
        }

        var anim = root.AddComponent<SkillRingVfxRunner>();
        anim.Init(duration: 0.58f, spinDegreesPerSec: -480f, startScale: 0.22f, endScale: 1.08f, riseSpeed: 0.30f);
    }

    [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
    private void RPC_BroadcastElaraCometCast(Vector3 impactOrigin, NetworkBool empowered)
    {
        if (SuppressBuiltinMageSkillVfx) return;
        ArcaneProjectile.SpawnFallingCometVisual(impactOrigin, ElaraSkillCatalog.Skill2CometFallDuration, empowered);
    }

    [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
    private void RPC_BroadcastElaraMeteorShowerCast(Vector3 impactOrigin, float areaRadius, int meteorCount, int seed, NetworkBool empowered)
    {
        ElaraSkillVfxTriggered?.Invoke(_combat, this, SkillSlotIndex.Skill2, empowered, impactOrigin);

        // เมื่อเปิดใช้ Yeen VFX ให้เล่นเฉพาะ Effect ของ Yeen (MMOMageSkillXStoneMeteorVFX) ไม่ซ้อนกับวงเวทย์/รอยแยก Procedural เดิม
        if (SuppressBuiltinMageSkillVfx) return;

        bool lightweightRemote = GameUserSettings.ShouldUseLightweightAllyVfx(IsLocallyControlled);
        float stagger = (bool)empowered
            ? ElaraSkillCatalog.Skill2EmpoweredMeteorStaggerSeconds
            : ElaraSkillCatalog.Skill2MeteorStaggerSeconds;
        float circleDur = Mathf.Max(1.35f, (meteorCount - 1) * stagger + ElaraSkillCatalog.Skill2CometFallDuration + 0.35f);

        SpawnElaraUltimateMagicCircleAndRift(impactOrigin, areaRadius, circleDur, empowered, lightweightRemote);

        ArcaneProjectile.SpawnMeteorShowerVisual(
            impactOrigin,
            areaRadius,
            meteorCount,
            ElaraSkillCatalog.Skill2CometFallDuration,
            stagger,
            empowered,
            seed,
            lightweightRemote);
    }

    [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
    private void RPC_BroadcastElaraCometImpact(Vector3 impactOrigin, NetworkBool empowered, NetworkBool isSecondaryWave)
    {
        bool lightweightRemote = GameUserSettings.ShouldUseLightweightAllyVfx(IsLocallyControlled);
        float radius = (bool)isSecondaryWave
            ? (empowered ? 3.15f : 2.45f)
            : (empowered ? ElaraSkillCatalog.ArcaneComet.EmpoweredRadius : ElaraSkillCatalog.ArcaneComet.BaseRadius);

        // เสียงระเบิดอุกกาบาตแบบ 3D Spatial Audio ณ จุดตกจริงทุกเครื่อง
        GameAudioManager.PlayCometImpact(impactOrigin);

        if (!isSecondaryWave && IsLocallyControlled)
            PlayerFollowCamera.ShakeActiveDirectional(Vector3.down, empowered ? 0.72f : 0.54f, empowered ? 0.36f : 0.26f, empowered ? 4.8f : 3.4f);

        // ใช้ Yeen Stone Meteor impact VFX ล้วน ไม่ซ้อนกับเสา/โดม Supernova เดิม
        if (SuppressBuiltinMageSkillVfx) return;

        if (!isSecondaryWave)
        {
            SpawnElaraUltimateSupernovaBurst(impactOrigin, radius, empowered, lightweightRemote);
        }

        var root = new GameObject(isSecondaryWave ? "VFX_Elara_CometAftershock" : "VFX_Elara_CometImpact");
        root.transform.position = new Vector3(impactOrigin.x, impactOrigin.y + 0.08f, impactOrigin.z);

        var ring = BuildFlatRingMesh("CometShockwave", radius * 0.68f, radius, lightweightRemote ? 16 : 28,
            GetArcaneVfxMaterial(violetAccent: !isSecondaryWave));
        ring.transform.SetParent(root.transform, false);

        if (!lightweightRemote)
        {
            var core = BuildFlatRingMesh("CometCoreRing", radius * 0.22f, radius * 0.48f, 20,
                GetArcaneVfxMaterial(violetAccent: isSecondaryWave));
            core.transform.SetParent(root.transform, false);
            core.transform.localPosition = new Vector3(0f, 0.06f, 0f);
            ArcaneProjectile.SpawnBurstVisual(impactOrigin + Vector3.up * 0.35f, isSecondaryWave ? 1.6f : (empowered ? 2.4f : 1.9f), empowered);
        }

        var anim = root.AddComponent<SkillRingVfxRunner>();
        anim.Init(duration: isSecondaryWave ? 0.50f : 0.68f, spinDegreesPerSec: 260f, startScale: 0.22f, endScale: 1.16f, riseSpeed: 0.08f);
    }

    private static Material GetArcaneVfxMaterial(bool violetAccent)
    {
        if (violetAccent)
        {
            if (_sArcaneVioletMat == null)
                _sArcaneVioletMat = CreateUnlitVfxMat(new Color(0.72f, 0.36f, 1.00f, 0.62f));
            return _sArcaneVioletMat;
        }
        if (_sArcaneCyanMat == null)
            _sArcaneCyanMat = CreateUnlitVfxMat(new Color(0.28f, 0.86f, 1.00f, 0.58f));
        return _sArcaneCyanMat;
    }

    [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
    private void RPC_BroadcastCycloneVfx(NetworkBool empowered)
    {
        bool lightweightRemote = GameUserSettings.ShouldUseLightweightAllyVfx(IsLocallyControlled);
        SpawnCrimsonCycloneVfx(empowered, lightweightRemote);
    }

    [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
    private void RPC_BroadcastBreakerImpact(Vector3 impactOrigin, NetworkBool empowered, NetworkBool isSecondaryWave)
    {
        bool lightweightRemote = GameUserSettings.ShouldUseLightweightAllyVfx(IsLocallyControlled);
        SpawnSovereignImpactVfx(impactOrigin, empowered, isSecondaryWave, lightweightRemote);
    }
}
