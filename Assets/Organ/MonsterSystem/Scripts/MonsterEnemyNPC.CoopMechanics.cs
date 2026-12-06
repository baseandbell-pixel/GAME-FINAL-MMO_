using System.Collections;
using System.Collections.Generic;
using Fusion;
using TMPro;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// ระบบ Co-op Boss Mechanic แบบแยก partial class เพื่อไม่เพิ่มขนาดไฟล์หลักและคง GUID เดิม 100%:
///   - Shared Soak Ring ("SOAK TOGETHER!"): เกิดเฉพาะเมื่อมีผู้เล่นที่ยังมีชีวิตอยู่ในลานบอส >= 2 คนเท่านั้น (โหมดเดี่ยวไม่เกิด)
///   - ผู้เล่นอย่างน้อย 2 คนวิ่งเข้าวงสีทอง (วงจะเปลี่ยนเป็นสีเขียวมรกตทันทีเมื่อคนครบ) ก่อนหมดเวลา 3.2 วิ
///     • สำเร็จ: หารดาเมจลงมาก (~42% ATK / จำนวนคนในวง) + ลด Boss Poise ทันที 28% (อาจทำให้บอส Stagger +45% Team DMG!)
///     • ล้มเหลว: ระเบิดดาเมจ 115% ATK ใส่ผู้เล่นในลานบอส
///     • ขัดจังหวะได้: หากทีมทำบอส Poise Break (Stagger) ระหว่างนับถอยหลัง วงจะถูกยกเลิกทันที
///     • ปลอดภัยตอน Host Migration / ตาย / รีเซ็ต / เพื่อนหลุดจนเหลือคนเดียว
/// </summary>
public partial class MonsterEnemyNPC
{
    public const float BossExposedStaggerBonusRatio = 0.45f;
    public const float CoopSoakCooldownSeconds = 28f;
    public const float CoopSoakInitialDelaySeconds = 12f;
    public const float CoopSoakTelegraphSeconds = 3.2f;
    public const float CoopSoakRingRadius = 4.2f;
    public const float CoopSoakHitSlackMeters = 0.65f;
    public const float CoopSoakTriggerMaxHpFraction = 0.85f;
    public const float CoopSoakSuccessPoisePenaltyFraction = 0.28f;
    public const float CoopSoakMaxArenaRadius = 38f;

    public enum CoopSoakOutcomeCode : byte
    {
        Failed = 0,
        Succeeded = 1,
        InterruptedByStagger = 2,
        Cancelled = 3
    }

    public readonly struct CoopSoakOutcome
    {
        public readonly bool Triggered;
        public readonly int RequiredAllies;
        public readonly bool Succeeded;
        public readonly int DamagePerTarget;
        public readonly float BossPoisePenalty;
        public readonly bool HitWholeArena;

        public CoopSoakOutcome(bool triggered, int requiredAllies, bool succeeded, int damagePerTarget, float bossPoisePenalty, bool hitWholeArena)
        {
            Triggered = triggered;
            RequiredAllies = requiredAllies;
            Succeeded = succeeded;
            DamagePerTarget = damagePerTarget;
            BossPoisePenalty = bossPoisePenalty;
            HitWholeArena = hitWholeArena;
        }
    }

    private Coroutine _coopSoakRoutine;
    private Coroutine _coopSoakVfxRoutine;
    private GameObject _coopSoakVfxRoot;
    private float _nextCoopSoakAt;
    private bool _isCoopSoakActive;
    private static readonly List<PlayerCombat> s_coopSoakArenaBuffer = new List<PlayerCombat>(8);
    private static readonly List<PlayerCombat> s_coopSoakInsideBuffer = new List<PlayerCombat>(8);
    private static readonly int BaseColorShaderId = Shader.PropertyToID("_BaseColor");
    private static readonly int ColorShaderId = Shader.PropertyToID("_Color");

    public static int ComputeRequiredSoakAllies(int livingArenaPlayers)
    {
        if (livingArenaPlayers < 2) return 0;
        return Mathf.Min(2, livingArenaPlayers);
    }

    public static bool ShouldStartCoopSoak(
        bool isBoss,
        bool isAlive,
        bool isStaggered,
        bool isStunned,
        bool isGuarding,
        bool isSlamming,
        bool isSoakActive,
        bool isEngagedState,
        int currentHp,
        int maxHp,
        int livingArenaPlayers,
        float nowSeconds,
        float nextAllowedAt)
    {
        if (!isBoss || !isAlive || isStaggered || isStunned || isGuarding || isSlamming || isSoakActive || !isEngagedState)
            return false;
        if (maxHp <= 0 || currentHp <= 0)
            return false;
        if (livingArenaPlayers < 2)
            return false;
        if (nowSeconds < nextAllowedAt)
            return false;
        float hpFrac = currentHp / (float)maxHp;
        return hpFrac <= CoopSoakTriggerMaxHpFraction;
    }

    public static CoopSoakOutcome ComputeCoopSoakOutcome(
        int livingArenaPlayers,
        int playersInsideRing,
        int bossAttackDamage,
        float bossPoiseMax)
    {
        int req = ComputeRequiredSoakAllies(livingArenaPlayers);
        if (req <= 0)
            return new CoopSoakOutcome(false, 0, false, 0, 0f, false);

        int safeAtk = Mathf.Max(10, bossAttackDamage);
        int inside = Mathf.Clamp(playersInsideRing, 0, livingArenaPlayers);
        if (inside >= req)
        {
            int splitDmg = Mathf.Max(8, Mathf.RoundToInt((safeAtk * 0.42f) / Mathf.Max(1, inside)));
            float poisePenalty = bossPoiseMax > 0f
                ? Mathf.Max(12f, bossPoiseMax * CoopSoakSuccessPoisePenaltyFraction)
                : 0f;
            return new CoopSoakOutcome(true, req, true, splitDmg, poisePenalty, hitWholeArena: false);
        }

        int punishDmg = Mathf.Clamp(Mathf.RoundToInt(safeAtk * 1.15f), 12, Mathf.Max(20, safeAtk * 2));
        return new CoopSoakOutcome(true, req, false, punishDmg, 0f, hitWholeArena: true);
    }

    private void ResetCoopSoakCooldown(float delaySeconds = CoopSoakInitialDelaySeconds)
    {
        _nextCoopSoakAt = Time.time + Mathf.Max(2f, delaySeconds);
    }

    private void CancelCoopSoakLocalAndRoutine(bool broadcastCancelIfAuthority = false)
    {
        if (_coopSoakRoutine != null)
        {
            StopCoroutine(_coopSoakRoutine);
            _coopSoakRoutine = null;
        }
        bool wasActive = _isCoopSoakActive;
        _isCoopSoakActive = false;
        ClearCoopSoakVfxLocal();

        if (broadcastCancelIfAuthority && wasActive && IsSpawned && Object != null && Object.IsValid && Object.HasStateAuthority)
        {
            RPC_CoopSoakResolved(transform.position, CoopSoakRingRadius, (byte)CoopSoakOutcomeCode.Cancelled, 0);
        }
    }

    private void ClearCoopSoakVfxLocal()
    {
        if (_coopSoakVfxRoutine != null)
        {
            StopCoroutine(_coopSoakVfxRoutine);
            _coopSoakVfxRoutine = null;
        }
        if (_coopSoakVfxRoot != null)
        {
            Destroy(_coopSoakVfxRoot);
            _coopSoakVfxRoot = null;
        }
    }

    /// <summary>หัก Boss Poise บนฝั่ง StateAuthority และเข้าสู่ Stagger 4.0s หาก Poise แตก (คืนค่า true เมื่อแตก)</summary>
    private bool ApplyBossPoiseDamageAuthority(float poiseDmg)
    {
        if (!IsSpawned || Object == null || !Object.IsValid || !Object.HasStateAuthority || !IsBoss || !IsAlive)
            return false;
        if (BossPoiseMax <= 0f || State == NpcState.Staggered || poiseDmg <= 0f)
            return false;

        BossPoiseCurrent = Mathf.Max(0f, BossPoiseCurrent - poiseDmg);
        if (BossPoiseCurrent <= 0.01f)
        {
            BossPoiseCurrent = BossPoiseMax;
            bool hadSoak = _isCoopSoakActive;
            StopAllCombatRoutines();
            State = NpcState.Staggered;
            BaseStaggerEndTimeField?.SetValue(this, Time.time + 4.0f);
            if (hadSoak)
                RPC_CoopSoakResolved(transform.position, CoopSoakRingRadius, (byte)CoopSoakOutcomeCode.InterruptedByStagger, 0);
            RPC_BossPoiseBreakFeedback();
            return true;
        }
        return false;
    }

    private int CollectLivingArenaPlayers(List<PlayerCombat> into)
    {
        into.Clear();
        for (int i = 0; i < PlayerCombat.All.Count; i++)
        {
            var p = PlayerCombat.All[i];
            if (p == null || !p.IsSpawned || p.IsDead) continue;
            if (SafeZone.IsPlayerInAnySafeZone(p)) continue;
            if (BossArenaBarrier.IsAttackerOutsideBossArena(this, p)) continue;
            if (PlanarDistance(transform.position, p.transform.position) > CoopSoakMaxArenaRadius) continue;
            into.Add(p);
        }
        return into.Count;
    }

    private void TickCoopSoakMechanicAuthority()
    {
        if (!IsSpawned || Object == null || !Object.IsValid || !Object.HasStateAuthority || !IsBoss) return;
        bool engaged = State == NpcState.Chasing || State == NpcState.Attacking;
        if (!engaged || !IsAlive || Time.time < _nextCoopSoakAt || _isCoopSoakActive) return;

        int livingCount = CollectLivingArenaPlayers(s_coopSoakArenaBuffer);
        if (!ShouldStartCoopSoak(
                IsBoss, IsAlive, State == NpcState.Staggered, IsStunnedNet, IsGuarding, _isBossSlamming,
                _isCoopSoakActive, engaged, CurrentHealth, MaxHealth, livingCount, Time.time, _nextCoopSoakAt))
            return;

        // เลือกผู้เล่นเป้าหมายภายในลานบอสแบบสุ่มเพื่อกระตุ้นให้ทีมเคลื่อนที่มารวมกลุ่มกัน
        PlayerCombat anchor = s_coopSoakArenaBuffer[Random.Range(0, s_coopSoakArenaBuffer.Count)];
        Vector3 center = anchor.transform.position;
        SnapToGround(ref center, searchUp: 3.0f, searchDown: 12.0f);

        int req = ComputeRequiredSoakAllies(livingCount);
        _isCoopSoakActive = true;
        _nextCoopSoakAt = Time.time + CoopSoakCooldownSeconds + CoopSoakTelegraphSeconds;
        _coopSoakRoutine = StartCoroutine(CoopSoakAuthorityRoutine(center, CoopSoakRingRadius, CoopSoakTelegraphSeconds, req));
    }

    private IEnumerator CoopSoakAuthorityRoutine(Vector3 centerFloor, float radius, float duration, int requiredAllies)
    {
        RPC_CoopSoakStart(centerFloor, radius, duration, requiredAllies);

        float endAt = Time.time + duration;
        while (Time.time < endAt)
        {
            if (!IsSpawned || Object == null || !Object.IsValid || !Object.HasStateAuthority)
            {
                _isCoopSoakActive = false;
                _coopSoakRoutine = null;
                ClearCoopSoakVfxLocal();
                yield break;
            }
            if (!IsAlive || State == NpcState.Returning || State == NpcState.Idle)
            {
                _isCoopSoakActive = false;
                _coopSoakRoutine = null;
                RPC_CoopSoakResolved(centerFloor, radius, (byte)CoopSoakOutcomeCode.Cancelled, 0);
                yield break;
            }
            if (State == NpcState.Staggered)
            {
                _isCoopSoakActive = false;
                _coopSoakRoutine = null;
                RPC_CoopSoakResolved(centerFloor, radius, (byte)CoopSoakOutcomeCode.InterruptedByStagger, 0);
                yield break;
            }
            yield return null;
        }

        _isCoopSoakActive = false;
        _coopSoakRoutine = null;

        if (!IsSpawned || Object == null || !Object.IsValid || !Object.HasStateAuthority || !IsAlive)
        {
            ClearCoopSoakVfxLocal();
            yield break;
        }

        int livingCount = CollectLivingArenaPlayers(s_coopSoakArenaBuffer);
        if (livingCount < 2)
        {
            // หากเพื่อนล้มหรือหลุดจนเหลือคนเดียวระหว่างนับถอยหลัง ให้ยกเลิกอย่างยุติธรรม
            RPC_CoopSoakResolved(centerFloor, radius, (byte)CoopSoakOutcomeCode.Cancelled, 0);
            yield break;
        }

        s_coopSoakInsideBuffer.Clear();
        float effectiveRadius = radius + CoopSoakHitSlackMeters;
        for (int i = 0; i < s_coopSoakArenaBuffer.Count; i++)
        {
            var p = s_coopSoakArenaBuffer[i];
            if (IsWithin3DSkillHit(centerFloor, p.transform.position, effectiveRadius, maxHeightDiff: 3.8f))
                s_coopSoakInsideBuffer.Add(p);
        }

        var outcome = ComputeCoopSoakOutcome(livingCount, s_coopSoakInsideBuffer.Count, ScaledAttackDamage, BossPoiseMax);
        if (!outcome.Triggered)
        {
            RPC_CoopSoakResolved(centerFloor, radius, (byte)CoopSoakOutcomeCode.Cancelled, 0);
            yield break;
        }

        if (outcome.Succeeded)
        {
            for (int i = 0; i < s_coopSoakInsideBuffer.Count; i++)
                s_coopSoakInsideBuffer[i].RPC_ReceiveNpcDamage(Object.Id, outcome.DamagePerTarget);

            RPC_CoopSoakResolved(centerFloor, radius, (byte)CoopSoakOutcomeCode.Succeeded, s_coopSoakInsideBuffer.Count);
            ApplyBossPoiseDamageAuthority(outcome.BossPoisePenalty);
        }
        else
        {
            for (int i = 0; i < s_coopSoakArenaBuffer.Count; i++)
                s_coopSoakArenaBuffer[i].RPC_ReceiveNpcDamage(Object.Id, outcome.DamagePerTarget);

            RPC_CoopSoakResolved(centerFloor, radius, (byte)CoopSoakOutcomeCode.Failed, s_coopSoakInsideBuffer.Count);
        }
    }

    [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
    public void RPC_CoopSoakStart(Vector3 centerFloor, float radius, float duration, int requiredAllies)
    {
        ClearCoopSoakVfxLocal();
        _coopSoakVfxRoutine = StartCoroutine(CoopSoakVisualRoutine(centerFloor, radius, duration, requiredAllies));

        if (CombatHud.IsWithinCombatVisualRange(centerFloor, true))
        {
            Color gold = new Color(1.0f, 0.84f, 0.25f, 1f);
            BossStatusEffectController.ShowCinematicBannerLocal(
                GameLocalization.Tf("✦ STACK TOGETHER! ({0}+ ALLIES)", "✦ รวมกลุ่มในวงสีทอง! ({0}+ คน)", requiredAllies),
                GameLocalization.T("Share impact to crack Boss Poise -28% (or Stagger Boss to cancel!)", "ช่วยกันรับแรงกระแทกเพื่อลดค่าทรงตัวบอส -28% (หรือทำให้บอสเสียหลักเพื่อยกเลิก!)"),
                gold,
                Mathf.Min(2.9f, duration));
            FloatingDamagePopup.SpawnWarning(centerFloor + Vector3.up * 2.2f,
                GameLocalization.Tf("SOAK x{0}!", "รวมกลุ่ม x{0}!", requiredAllies), gold, isBoss: true);
        }
    }

    [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
    public void RPC_CoopSoakResolved(Vector3 centerFloor, float radius, byte outcomeCode, int playersInside)
    {
        ClearCoopSoakVfxLocal();
        if (!CombatHud.IsWithinCombatVisualRange(centerFloor, true)) return;

        var code = (CoopSoakOutcomeCode)outcomeCode;
        switch (code)
        {
            case CoopSoakOutcomeCode.Succeeded:
            {
                Color emerald = new Color(0.26f, 0.96f, 0.58f, 1f);
                Color gold = new Color(1.0f, 0.88f, 0.30f, 1f);
                BossVfxFactory.SpawnImpactBurst(centerFloor, radius * 1.15f, emerald, gold, 38);
                TriggerLocalBossCameraShake(0.24f, 0.20f, 1.4f);
                FloatingDamagePopup.SpawnWarning(centerFloor + Vector3.up * 2.3f,
                    GameLocalization.Tf("SOAKED! ({0})", "สำเร็จ! ({0} คน)", playersInside), emerald, isBoss: true);
                PlayerStatusHud.Instance?.ShowToast(
                    GameLocalization.Tf("✦ Co-op Soak Success ({0} allies)! Boss Poise -28%!", "✦ รวมพลังรับดาเมจสำเร็จ ({0} คน)! ค่าทรงตัวบอส -28%!", playersInside),
                    emerald, 3.0f);
                break;
            }
            case CoopSoakOutcomeCode.Failed:
            {
                Color crimson = new Color(1.0f, 0.28f, 0.20f, 1f);
                BossVfxFactory.SpawnImpactBurst(centerFloor, radius * 1.55f, crimson, new Color(1f, 0.62f, 0.18f, 1f), 46);
                TriggerLocalBossCameraShake(0.42f, 0.30f, 2.6f);
                FloatingDamagePopup.SpawnWarning(centerFloor + Vector3.up * 2.3f,
                    GameLocalization.T("SOAK FAILED!", "รวมกลุ่มไม่ครบ!"), crimson, isBoss: true);
                PlayerStatusHud.Instance?.ShowToast(
                    GameLocalization.T("⚠ Soak failed! Stack inside the golden ring with an ally next time!", "⚠ รวมกลุ่มไม่ครบ! ครั้งหน้าให้วิ่งเข้าวงสีทองพร้อมเพื่อน!"),
                    crimson, 3.2f);
                break;
            }
            case CoopSoakOutcomeCode.InterruptedByStagger:
            {
                Color cyan = new Color(0.45f, 0.92f, 1.0f, 1f);
                BossVfxFactory.SpawnImpactBurst(centerFloor, radius * 0.8f, cyan, Color.white, 20);
                PlayerStatusHud.Instance?.ShowToast(
                    GameLocalization.T("⚡ Boss Soak INTERRUPTED by Stagger!", "⚡ ยกเลิกวงรวมพลังได้เพราะบอสเสียหลัก!"),
                    cyan, 2.4f);
                break;
            }
        }
    }

    private IEnumerator CoopSoakVisualRoutine(Vector3 centerFloor, float radius, float duration, int requiredAllies)
    {
        var root = new GameObject("BossCoopSoakRing");
        _coopSoakVfxRoot = root;
        root.transform.position = centerFloor + Vector3.up * 0.06f;

        // 1. Hollow crisp outer circle via LineRenderer (URP Unlit Transparent — never pink in builds)
        var lr = root.AddComponent<LineRenderer>();
        lr.useWorldSpace = false;
        lr.loop = true;
        const int segs = 48;
        lr.positionCount = segs;
        lr.startWidth = 0.22f;
        lr.endWidth = 0.22f;
        lr.shadowCastingMode = ShadowCastingMode.Off;
        lr.receiveShadows = false;
        var lineMat = UrpMaterialHelper.GetUnlitTransparentMaterial();
        if (lineMat != null) lr.sharedMaterial = lineMat;
        for (int i = 0; i < segs; i++)
        {
            float ang = (i / (float)segs) * Mathf.PI * 2f;
            lr.SetPosition(i, new Vector3(Mathf.Cos(ang) * radius, 0.04f, Mathf.Sin(ang) * radius));
        }

        // 2. Expanding countdown inner disc
        var fillGo = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        fillGo.name = "SoakInnerFill";
        var col = fillGo.GetComponent<Collider>();
        if (col != null) Destroy(col);
        fillGo.transform.SetParent(root.transform, false);
        fillGo.transform.localScale = new Vector3(0.4f, 0.012f, 0.4f);
        var fillRend = fillGo.GetComponent<Renderer>();
        UrpMaterialHelper.ApplyTransparentColor(fillRend, new Color(1.0f, 0.82f, 0.22f, 0.26f), disableShadows: true);

        // 3. Soft vertical beacon pillar so teammates spot the ring instantly
        var beamGo = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        beamGo.name = "SoakBeacon";
        var bCol = beamGo.GetComponent<Collider>();
        if (bCol != null) Destroy(bCol);
        beamGo.transform.SetParent(root.transform, false);
        beamGo.transform.localPosition = new Vector3(0f, 3.2f, 0f);
        beamGo.transform.localScale = new Vector3(0.42f, 3.2f, 0.42f);
        var beamRend = beamGo.GetComponent<Renderer>();
        UrpMaterialHelper.ApplyTransparentColor(beamRend, new Color(1.0f, 0.86f, 0.30f, 0.22f), disableShadows: true);

        // 4. Floating world counter label ("1/2  2.4s")
        var lblGo = new GameObject("SoakLabel");
        lblGo.transform.SetParent(root.transform, false);
        lblGo.transform.localPosition = new Vector3(0f, 2.35f, 0f);
        var tmp = lblGo.AddComponent<TextMeshPro>();
        tmp.alignment = TextAlignmentOptions.Center;
        tmp.fontSize = 4.2f;
        tmp.textWrappingMode = TextWrappingModes.NoWrap;
        GameLocalization.EnsureTmpThaiSupport(tmp);

        var mpbEdge = new MaterialPropertyBlock();
        var mpbFill = new MaterialPropertyBlock();
        var mpbBeam = new MaterialPropertyBlock();
        float start = Time.time;
        float safeEnd = start + Mathf.Max(0.25f, duration) + 0.35f;
        float checkRadius = radius + CoopSoakHitSlackMeters;

        while (root != null && Time.time < safeEnd)
        {
            float elapsed = Time.time - start;
            float t = Mathf.Clamp01(elapsed / Mathf.Max(0.1f, duration));
            float rem = Mathf.Max(0f, duration - elapsed);

            int inside = 0;
            for (int i = 0; i < PlayerCombat.All.Count; i++)
            {
                var p = PlayerCombat.All[i];
                if (p == null || !p.IsSpawned || p.IsDead) continue;
                if (IsWithin3DSkillHit(centerFloor, p.transform.position, checkRadius, maxHeightDiff: 3.8f))
                    inside++;
            }

            bool ready = inside >= requiredAllies;
            float pulse = 0.85f + 0.15f * Mathf.Sin(Time.time * 10f);
            Color edgeCol = ready
                ? new Color(0.22f, 0.98f, 0.56f, 0.95f)
                : new Color(1.0f, 0.82f, 0.22f, 0.95f);
            Color fillCol = ready
                ? new Color(0.22f, 0.96f, 0.54f, 0.30f * pulse)
                : new Color(1.0f, 0.78f, 0.18f, 0.26f * pulse);
            Color beamCol = ready
                ? new Color(0.28f, 1.0f, 0.62f, 0.24f * pulse)
                : new Color(1.0f, 0.86f, 0.30f, 0.20f * pulse);

            lr.startColor = edgeCol;
            lr.endColor = edgeCol;
            mpbEdge.SetColor(BaseColorShaderId, edgeCol);
            mpbEdge.SetColor(ColorShaderId, edgeCol);
            lr.SetPropertyBlock(mpbEdge);

            float diam = Mathf.Lerp(radius * 0.25f, radius * 2.0f, t);
            fillGo.transform.localScale = new Vector3(diam, 0.012f, diam);
            mpbFill.SetColor(BaseColorShaderId, fillCol);
            mpbFill.SetColor(ColorShaderId, fillCol);
            fillRend.SetPropertyBlock(mpbFill);

            mpbBeam.SetColor(BaseColorShaderId, beamCol);
            mpbBeam.SetColor(ColorShaderId, beamCol);
            beamRend.SetPropertyBlock(mpbBeam);

            tmp.color = edgeCol;
            tmp.text = ready
                ? GameLocalization.Tf("✓ READY {0}/{1}\n{2:0.0}s", "✓ ครบแล้ว {0}/{1}\n{2:0.0}วิ", inside, requiredAllies, rem)
                : GameLocalization.Tf("STACK {0}/{1}\n{2:0.0}s", "รวมกลุ่ม {0}/{1}\n{2:0.0}วิ", inside, requiredAllies, rem);

            Camera cam = MultiplayerPerformanceManager.CachedMainCamera;
            if (cam != null)
                lblGo.transform.rotation = cam.transform.rotation;

            yield return null;
        }

        if (_coopSoakVfxRoot == root) _coopSoakVfxRoot = null;
        if (root != null) Destroy(root);
        _coopSoakVfxRoutine = null;
    }

    // =========================================================================
    // Post-Boss MVP Summary (Co-op Chat + Toast — ไม่แก้ไข Layout UI ของเพื่อน)
    // =========================================================================

    private readonly Dictionary<int, int> _bossSupportBaselineByPlayer = new Dictionary<int, int>();
    private bool _bossSupportBaselineCaptured;

    private void ResetBossMvpSupportBaseline()
    {
        _bossSupportBaselineByPlayer.Clear();
        _bossSupportBaselineCaptured = false;
    }

    private void CaptureBossSupportBaselineIfNeeded()
    {
        if (_bossSupportBaselineCaptured || !IsSpawned || !IsBoss) return;
        _bossSupportBaselineCaptured = true;
        _bossSupportBaselineByPlayer.Clear();
        for (int i = 0; i < PlayerCombat.All.Count; i++)
        {
            var p = PlayerCombat.All[i];
            if (p == null || !p.IsSpawned || p.Object == null || !p.Object.IsValid) continue;
            PlayerRef pRef = PartyManager.GetPlayerRef(p);
            if (pRef == PlayerRef.None) continue;
            _bossSupportBaselineByPlayer[pRef.RawEncoded] = p.NetworkSupportActions;
        }
    }

    private static string TruncateSafe(string value, int maxChars)
    {
        if (string.IsNullOrWhiteSpace(value)) return string.Empty;
        string trimmed = value.Trim();
        return trimmed.Length <= maxChars ? trimmed : trimmed.Substring(0, maxChars);
    }

    /// <summary>จัดรูปแบบข้อความสรุป Post-Boss MVP (Pure helper — ทดสอบด้วย EditMode Unit Test ได้โดยตรง)</summary>
    public static string FormatPostBossMvpSummary(
        string bossName,
        int bossTier,
        string mvpName,
        int mvpDamage,
        int mvpPct,
        string runnerUpName,
        int runnerUpPct,
        string supportName,
        int supportCount,
        int clearSeconds,
        bool thai)
    {
        string safeBoss = string.IsNullOrWhiteSpace(bossName) ? (thai ? "บอส" : "Boss") : bossName.Trim();
        string tierTag = bossTier >= 2
            ? (thai ? " [มายา+]" : " [MYTHIC+]")
            : (bossTier == 1 ? (thai ? " [วีรบุรุษ]" : " [HEROIC]") : string.Empty);

        string timePart = clearSeconds > 0
            ? (clearSeconds >= 60
                ? $" ({clearSeconds / 60}:{clearSeconds % 60:00})"
                : (thai ? $" ({clearSeconds}วิ)" : $" ({clearSeconds}s)"))
            : string.Empty;

        var sb = new System.Text.StringBuilder(160);
        sb.Append(thai ? "🏆 ปราบบอส: " : "🏆 DEFEATED: ")
          .Append(safeBoss).Append(tierTag).Append(timePart);

        if (!string.IsNullOrWhiteSpace(mvpName))
        {
            int pct = Mathf.Clamp(mvpPct, 0, 100);
            int dmg = Mathf.Max(0, mvpDamage);
            sb.Append(thai
                ? $"  •  MVP: {mvpName.Trim()} ({pct}% / {dmg:N0} DMG)"
                : $"  •  MVP: {mvpName.Trim()} ({pct}% / {dmg:N0} DMG)");
        }

        if (!string.IsNullOrWhiteSpace(runnerUpName) && runnerUpPct > 0)
        {
            sb.Append($"  •  #2 {runnerUpName.Trim()} ({Mathf.Clamp(runnerUpPct, 0, 100)}%)");
        }

        if (!string.IsNullOrWhiteSpace(supportName) && supportCount > 0)
        {
            sb.Append(thai
                ? $"  •  ซัพพอร์ต: {supportName.Trim()} (ช่วย {supportCount} ครั้ง)"
                : $"  •  Support: {supportName.Trim()} ({supportCount} heal/revive)");
        }

        return sb.ToString();
    }

    private void BroadcastPostBossMvpSummaryAuthority(PlayerCombat fallbackKiller)
    {
        if (!IsSpawned || Object == null || !Object.IsValid || !Object.HasStateAuthority || !IsBoss)
            return;

        var ranked = new List<(string name, float dmg)>(4);
        float totalDmg = 0f;
        var dmgMap = DamageDealtMap;
        if (dmgMap != null && dmgMap.Count > 0)
        {
            foreach (var kv in dmgMap)
            {
                if (kv.Key == PlayerRef.None || kv.Value <= 0f) continue;
                var pc = PartyManager.FindCombatByRef(kv.Key);
                string pName = pc != null ? PartyManager.GetDisplayName(pc) : $"P{kv.Key.PlayerId}";
                ranked.Add((pName, kv.Value));
                totalDmg += kv.Value;
            }
        }
        if (ranked.Count == 0 && fallbackKiller != null && fallbackKiller.IsSpawned)
        {
            float fallbackDmg = Mathf.Max(1f, ScaledMaxHealth);
            ranked.Add((PartyManager.GetDisplayName(fallbackKiller), fallbackDmg));
            totalDmg = fallbackDmg;
        }
        if (ranked.Count == 0 || totalDmg <= 0f) return;

        ranked.Sort((a, b) => b.dmg.CompareTo(a.dmg));
        string mvpName = TruncateSafe(ranked[0].name, 16);
        int mvpDamage = Mathf.Max(1, Mathf.RoundToInt(ranked[0].dmg));
        byte mvpPct = (byte)Mathf.Clamp(Mathf.RoundToInt((ranked[0].dmg / totalDmg) * 100f), 1, 100);

        string runnerName = ranked.Count >= 2 ? TruncateSafe(ranked[1].name, 16) : string.Empty;
        byte runnerPct = ranked.Count >= 2
            ? (byte)Mathf.Clamp(Mathf.RoundToInt((ranked[1].dmg / totalDmg) * 100f), 0, 100)
            : (byte)0;

        string bestSupportName = string.Empty;
        int bestSupportDelta = 0;
        for (int i = 0; i < PlayerCombat.All.Count; i++)
        {
            var p = PlayerCombat.All[i];
            if (p == null || !p.IsSpawned) continue;
            PlayerRef pRef = PartyManager.GetPlayerRef(p);
            if (pRef == PlayerRef.None) continue;
            int baseCount = _bossSupportBaselineByPlayer.TryGetValue(pRef.RawEncoded, out int b) ? b : p.NetworkSupportActions;
            int delta = Mathf.Max(0, p.NetworkSupportActions - baseCount);
            if (delta > bestSupportDelta)
            {
                bestSupportDelta = delta;
                bestSupportName = TruncateSafe(PartyManager.GetDisplayName(p), 16);
            }
        }

        string bossTitle = animatorBridge?.Config != null && !string.IsNullOrWhiteSpace(animatorBridge.Config.monsterName)
            ? animatorBridge.Config.monsterName
            : gameObject.name.Replace("(Clone)", "").Trim();
        byte tier = (byte)Mathf.Clamp(Mathf.Max(BossDifficultyTierNet, IsHeroicNet ? 1 : 0), 0, 2);
        int clearSec = (_bossFightStartStamp > 0.1f) ? Mathf.Clamp(Mathf.RoundToInt(Time.time - _bossFightStartStamp), 1, 36000) : 0;

        ResetBossMvpSupportBaseline();
        // Payload: 132 + 68*3 + 12 = ~348 bytes (well under Photon Fusion 2's 512-byte RPC limit)
        RPC_BroadcastBossMvpSummary(
            TruncateSafe(bossTitle, 32),
            tier,
            mvpName,
            mvpDamage,
            mvpPct,
            runnerName,
            runnerPct,
            bestSupportName,
            (byte)Mathf.Clamp(bestSupportDelta, 0, 255),
            clearSec);
    }

    [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
    public void RPC_BroadcastBossMvpSummary(
        NetworkString<_32> bossName,
        byte bossTier,
        NetworkString<_16> mvpName,
        int mvpDamage,
        byte mvpPct,
        NetworkString<_16> runnerUpName,
        byte runnerUpPct,
        NetworkString<_16> supportName,
        byte supportCount,
        int clearSeconds)
    {
        string en = FormatPostBossMvpSummary(
            bossName.ToString(), bossTier,
            mvpName.ToString(), mvpDamage, mvpPct,
            runnerUpName.ToString(), runnerUpPct,
            supportName.ToString(), supportCount,
            clearSeconds, thai: false);
        string th = FormatPostBossMvpSummary(
            bossName.ToString(), bossTier,
            mvpName.ToString(), mvpDamage, mvpPct,
            runnerUpName.ToString(), runnerUpPct,
            supportName.ToString(), supportCount,
            clearSeconds, thai: true);
        string summary = GameLocalization.T(en, th);

        CoopChatUI.ReceiveNetworkMessage("MVP", summary, 0, PlayerRef.None);
        PlayerStatusHud.Instance?.ShowToast(summary, GrimoireTheme.BrassGoldBright, 5.2f);
    }
}
