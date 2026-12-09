using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Fusion;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Partial class of MonsterEnemyNPC: Fusion 2 network RPCs broadcast to all peers. Pure cut-and-move preserving GUID 100%.
/// </summary>
public partial class MonsterEnemyNPC
{
    // ------------------------------------------------------------------ RPCs (All Peers)

    [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
    public void RPC_MonsterPlayAttack(int attackIndex, NetworkBool isCounter)
    {
        animatorBridge?.SetGuarding(false);
        animatorBridge?.TriggerAttack(attackIndex);
        if (IsBoss) PulseWeaponTrailBrief(0.42f);
        PlayRandomClip(animatorBridge?.Config?.attackSwingClips);
        if (isCounter)
        {
            FloatingDamagePopup.SpawnWarning(GetOverheadPopupPosition(), "COUNTER!", new Color(1.0f, 0.42f, 0.12f, 1f));
        }
    }

    [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
    public void RPC_MonsterParryTelegraph(float duration, NetworkBool isHeavyBrute)
    {
        if (!gameObject.activeInHierarchy || !IsAlive) return;
        if (_parryGlintRoutine != null) StopCoroutine(_parryGlintRoutine);
        _parryGlintRoutine = StartCoroutine(ParryGlintRoutine(Mathf.Clamp(duration, 0.12f, 0.50f), isHeavyBrute));
    }

    private IEnumerator ParryGlintRoutine(float duration, bool showBruteRing)
    {
        SetParryGlintVisible(true);
        // แสดงวงเตือนพื้นจางๆ ทั้งมอนปกติและตัวใหญ่ เพื่อให้อ่านจังหวะกด [F] Perfect Parry ได้ชัดเจนทั้งแมป
        SetBruteRingVisible(true);
        animatorBridge?.PlayBlockFlash();

        // สร้างดาวประกายทอง-แดงสไตล์ Where Winds Meet / Sekiro เหนืออาวุธ/ตัวมอนเพื่อชูจังหวะปัดป้อง [F]
        Vector3 glintPos = _parryGlintRoot != null
            ? _parryGlintRoot.transform.position
            : (transform.position + Vector3.up * 1.45f + transform.forward * 0.6f);
        if (MultiplayerPerformanceManager.ShouldSpawnWorldVfx(glintPos, false, isBoss: IsBoss))
            EnemyNPC.SpawnParryGlintBurst(glintPos, duration, isHeavy: showBruteRing || IsBoss);

        float elapsed = 0f;
        while (elapsed < duration && IsAlive && !IsStunnedNet && State != NpcState.Staggered)
        {
            elapsed += Time.deltaTime;
            float t = Mathf.Clamp01(elapsed / Mathf.Max(0.05f, duration));
            if (_parryGlintRoot != null)
            {
                float s = Mathf.Lerp(0.32f, showBruteRing ? 1.15f : 0.92f, Mathf.Sin(t * Mathf.PI));
                _parryGlintRoot.transform.localScale = new Vector3(s, s * 1.45f, s);
                _parryGlintRoot.transform.Rotate(0f, 420f * Time.deltaTime, 200f * Time.deltaTime, Space.Self);
            }
            if (_bruteRingRoot != null)
            {
                float ringMax = showBruteRing ? (AttackRange * 1.75f) : (AttackRange * 1.25f);
                float r = Mathf.Lerp(0.65f, ringMax, t);
                _bruteRingRoot.transform.localScale = new Vector3(r, 0.02f, r);
            }
            yield return null;
        }

        SetParryGlintVisible(false);
        SetBruteRingVisible(false);
        _parryGlintRoutine = null;
    }

    [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
    public void RPC_MonsterHitFeedback(NetworkBool flinch)
    {
        if (animatorBridge == null) return;
        if (flinch) animatorBridge.TriggerHit();
        animatorBridge.PlayHitFlash();
        PlayRandomClip(animatorBridge.Config?.hitReactClips);
    }

    [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
    public void RPC_MonsterGuardFeedback(byte feedbackByte)
    {
        var kind = (MonsterGuardFeedback)feedbackByte;
        Vector3 topPos = GetOverheadPopupPosition();

        switch (kind)
        {
            case MonsterGuardFeedback.GuardRaised:
                SetGuardVfxVisible(true);
                animatorBridge?.SetGuarding(true);
                PlayClip(animatorBridge?.Config?.guardRaiseClip);
                FloatingDamagePopup.SpawnWarning(topPos, "GUARD!", new Color(1.0f, 0.78f, 0.22f, 1f));
                break;

            case MonsterGuardFeedback.Blocked:
                animatorBridge?.SetGuarding(false);
                animatorBridge?.PlayBlockFlash();
                animatorBridge?.TriggerVisualHitStop(0.048f);
                BossVfxFactory.SpawnWeaponClashSparks(transform.position + transform.forward * 1.1f + Vector3.up * 1.35f, new Color(1.0f, 0.92f, 0.42f, 1f), sparkCount: 28);
                PlayClip(animatorBridge?.Config?.guardBlockClip);
                FloatingDamagePopup.SpawnWarning(topPos, "BLOCKED!", new Color(0.95f, 0.85f, 0.25f, 1f));
                break;

            case MonsterGuardFeedback.GuardBreak:
                SetGuardVfxVisible(false);
                SetStunVfxVisible(true);
                animatorBridge?.SetGuarding(false);
                animatorBridge?.PlayHitFlash();
                animatorBridge?.TriggerVisualHitStop(0.065f);
                BossVfxFactory.SpawnWeaponClashSparks(transform.position + transform.forward * 1.1f + Vector3.up * 1.45f, new Color(1.0f, 0.45f, 0.14f, 1f), sparkCount: 42);
                animatorBridge?.SetStunned(true);
                PlayClip(animatorBridge?.Config?.guardBreakClip);
                FloatingDamagePopup.SpawnWarning(topPos, "GUARD BREAK!", new Color(1.0f, 0.30f, 0.15f, 1f));
                break;
        }
    }

    [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
    public void RPC_BossSlamTelegraph(Vector3 groundCenter, float radius, float duration)
    {
        animatorBridge?.StartSkillCast(0);
        // Sync with teammate's BossHudUI Cast Bar so "GROUND SLAM" fills live on the top Boss HUD!
        float safeDur = Mathf.Max(0.10f, duration);
        BaseTelegraphNameProp?.SetValue(this, "GROUND SLAM");
        BaseTelegraphDurationProp?.SetValue(this, safeDur);
        BaseTelegraphEndTimeProp?.SetValue(this, Time.time + safeDur);
        FloatingDamagePopup.SpawnWarning(GetOverheadPopupPosition(), "SLAM!", new Color(1.0f, 0.22f, 0.12f, 1f), isBoss: IsBoss);
        if (_slamVfxRoutine != null) StopCoroutine(_slamVfxRoutine);
        _slamVfxRoutine = StartCoroutine(BossSlamTelegraphRoutine(groundCenter, radius, duration));
    }

    [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
    public void RPC_BossSlamImpact(Vector3 groundCenter, float radius)
    {
        ClearActiveSlamTelegraph();
        if (!IsAlive) return;
        animatorBridge?.ReleaseSkill();
        PlayRandomClip(animatorBridge?.Config?.attackSwingClips);
        if (_slamVfxRoutine != null) StopCoroutine(_slamVfxRoutine);
        _slamVfxRoutine = StartCoroutine(BossSlamShockwaveRoutine(groundCenter, radius));
    }

    [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
    public void RPC_BossCleaveTelegraph(Vector3 groundCenter, float radius, float duration)
    {
        if (!IsAlive) return;
        animatorBridge?.StartSkillCast(0);
        // ซิงก์ขึ้น BossHudUI Cast Bar ให้ผู้เล่นทุกคนเห็นคำว่า "360° CLEAVE" บนหัวจอแบบเรียลไทม์
        float safeDur = Mathf.Max(0.10f, duration);
        BaseTelegraphNameProp?.SetValue(this, "360° CLEAVE");
        BaseTelegraphDurationProp?.SetValue(this, safeDur);
        BaseTelegraphEndTimeProp?.SetValue(this, Time.time + safeDur);
        FloatingDamagePopup.SpawnWarning(GetOverheadPopupPosition() + Vector3.up * 0.65f, "CLEAVE!", new Color(1.0f, 0.32f, 0.12f, 1f), isBoss: IsBoss);
        if (_slamVfxRoutine != null) StopCoroutine(_slamVfxRoutine);
        _slamVfxRoutine = StartCoroutine(BossSlamTelegraphRoutine(groundCenter, radius, duration));
    }

    [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
    public void RPC_BossCleaveImpact(Vector3 groundCenter, float radius)
    {
        ClearActiveSlamTelegraph();
        if (!IsAlive) return;
        animatorBridge?.ReleaseSkill();
        int swingIdx = animatorBridge != null && animatorBridge.AttackVariantCount >= 2 ? 1 : 0;
        animatorBridge?.TriggerAttack(swingIdx);
        PlayRandomClip(animatorBridge?.Config?.attackSwingClips);
        if (_slamVfxRoutine != null) StopCoroutine(_slamVfxRoutine);
        _slamVfxRoutine = StartCoroutine(BossCleaveSpinAndWaveRoutine(groundCenter, radius));
    }

    // ---- Unique Multi-Boss Skill RPCs & URP-Safe Colored VFX ----

    private void PushBossCastBarUi(string castName, float duration)
    {
        float safeDur = Mathf.Max(0.10f, duration);
        BaseTelegraphNameProp?.SetValue(this, castName);
        BaseTelegraphDurationProp?.SetValue(this, safeDur);
        BaseTelegraphEndTimeProp?.SetValue(this, Time.time + safeDur);
    }

    [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
    public void RPC_BossMultiPointTelegraph(
        byte skillCode, int count, Vector3 p0, Vector3 p1, Vector3 p2, Vector3 p3,
        float radius, float duration, NetworkString<_32> castName, NetworkString<_16> popupTag)
    {
        if (!IsAlive) return;
        animatorBridge?.StartSkillCast(0);
        Color accent = GetBossSkillVfxColor();
        PushBossCastBarUi(castName.ToString(), duration);
        FloatingDamagePopup.SpawnWarning(GetOverheadPopupPosition() + Vector3.up * 0.5f, popupTag.ToString(), accent, isBoss: IsBoss);
        if (_slamVfxRoutine != null) StopCoroutine(_slamVfxRoutine);
        _slamVfxRoutine = StartCoroutine(BossMultiPointTelegraphVfxRoutine(count, p0, p1, p2, p3, radius, duration, accent));
    }

    [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
    public void RPC_BossMultiPointImpact(byte skillCode, int count, Vector3 p0, Vector3 p1, Vector3 p2, Vector3 p3, float radius)
    {
        ClearActiveSlamTelegraph();
        if (!IsAlive) return;
        animatorBridge?.ReleaseSkill();
        PlayRandomClip(animatorBridge?.Config?.attackSwingClips);
        Color accent = GetBossSkillVfxColor();
        Color sec = skillCode == 3 ? new Color(1f, 0.85f, 0.25f, 1f) : Color.Lerp(accent, Color.white, 0.35f);
        Vector3[] pts = { p0, p1, p2, p3 };
        int n = Mathf.Clamp(count, 1, 4);
        for (int i = 0; i < n; i++)
        {
            BossVfxFactory.SpawnImpactBurst(pts[i], radius, accent, sec, particleCount: 44);
            BossVfxFactory.SpawnGroundDecal(pts[i], radius * 0.85f, accent, lingerSeconds: 4.4f);
        }
        TriggerLocalBossCameraShake(0.32f, 0.26f, 1.8f);
        if (_slamVfxRoutine != null) StopCoroutine(_slamVfxRoutine);
        _slamVfxRoutine = StartCoroutine(BossMultiPointImpactVfxRoutine(skillCode, count, p0, p1, p2, p3, radius, accent));
    }

    [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
    public void RPC_BossLaneTelegraph(
        Vector3 startFloor, Vector3 dir, float length, float width, float duration,
        NetworkString<_32> castName, NetworkString<_16> popupTag)
    {
        if (!IsAlive) return;
        animatorBridge?.StartSkillCast(0);
        Color accent = GetBossSkillVfxColor();
        PushBossCastBarUi(castName.ToString(), duration);
        FloatingDamagePopup.SpawnWarning(GetOverheadPopupPosition() + Vector3.up * 0.5f, popupTag.ToString(), accent, isBoss: IsBoss);
        if (_slamVfxRoutine != null) StopCoroutine(_slamVfxRoutine);
        _slamVfxRoutine = StartCoroutine(BossLaneTelegraphVfxRoutine(startFloor, dir, length, width, duration, accent));
    }

    [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
    public void RPC_BossConeTelegraph(
        Vector3 originFloor, Vector3 dir, float range, float halfAngleDeg, float duration,
        NetworkString<_32> castName, NetworkString<_16> popupTag)
    {
        if (!IsAlive) return;
        animatorBridge?.StartSkillCast(0);
        Color accent = GetBossSkillVfxColor();
        PushBossCastBarUi(castName.ToString(), duration);
        FloatingDamagePopup.SpawnWarning(GetOverheadPopupPosition() + Vector3.up * 0.5f, popupTag.ToString(), accent, isBoss: IsBoss);
        if (_slamVfxRoutine != null) StopCoroutine(_slamVfxRoutine);
        _slamVfxRoutine = StartCoroutine(BossConeTelegraphVfxRoutine(originFloor, dir, range, halfAngleDeg, duration, accent));
    }

    [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
    public void RPC_BossConeBreathBurst(Vector3 originFloor, Vector3 dir, float range, float halfAngleDeg)
    {
        ClearActiveSlamTelegraph();
        if (!IsAlive) return;
        animatorBridge?.ReleaseSkill();
        PlayRandomClip(animatorBridge?.Config?.attackSwingClips);
        Color accent = GetBossSkillVfxColor();
        Vector3 mouthPos = transform.position + Vector3.up * 1.45f + dir.normalized * 1.6f;
        BossVfxFactory.SpawnFlameBreathParticles(mouthPos, dir, range, halfAngleDeg, 0.90f);
        TriggerLocalBossCameraShake(0.30f, 0.40f, 2.2f);
        if (_slamVfxRoutine != null) StopCoroutine(_slamVfxRoutine);
        _slamVfxRoutine = StartCoroutine(BossConeBreathBurstVfxRoutine(originFloor, dir, range, halfAngleDeg, accent));
    }

    [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
    public void RPC_BossThemedCleaveTelegraph(
        Vector3 groundCenter, float radius, float duration,
        NetworkString<_32> castName, NetworkString<_16> popupTag)
    {
        if (!IsAlive) return;
        animatorBridge?.StartSkillCast(0);
        Color accent = GetBossSkillVfxColor();
        PushBossCastBarUi(castName.ToString(), duration);
        FloatingDamagePopup.SpawnWarning(GetOverheadPopupPosition() + Vector3.up * 0.6f, popupTag.ToString(), accent, isBoss: IsBoss);
        if (_slamVfxRoutine != null) StopCoroutine(_slamVfxRoutine);
        _slamVfxRoutine = StartCoroutine(BossColoredDiscTelegraphVfxRoutine(groundCenter, radius, duration, accent));
    }

    [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
    public void RPC_BossThemedWaveImpact(Vector3 groundCenter, float radius, NetworkBool spinBoss)
    {
        ClearActiveSlamTelegraph();
        if (!IsAlive) return;
        animatorBridge?.ReleaseSkill();
        int swingIdx = animatorBridge != null && animatorBridge.AttackVariantCount >= 2 ? 1 : 0;
        animatorBridge?.TriggerAttack(swingIdx);
        PlayRandomClip(animatorBridge?.Config?.attackSwingClips);
        Color accent = GetBossSkillVfxColor();
        BossVfxFactory.SpawnSlashArcParticles(groundCenter, transform.forward, radius, accent);
        BossVfxFactory.SpawnImpactBurst(groundCenter, radius * 0.72f, accent, Color.white, particleCount: 38);
        BossVfxFactory.SpawnGroundDecal(groundCenter, radius * 0.78f, accent, lingerSeconds: 4.8f);
        PulseWeaponTrailBrief(0.45f);
        TriggerLocalBossCameraShake(0.36f, 0.28f, 2.2f);
        if (_slamVfxRoutine != null) StopCoroutine(_slamVfxRoutine);
        _slamVfxRoutine = StartCoroutine(BossColoredWaveVfxRoutine(groundCenter, radius, accent, spinBoss));
    }

    [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
    public void RPC_BossHealPopup(int healAmount)
    {
        if (healAmount <= 0) return;
        FloatingDamagePopup.SpawnWarning(GetOverheadPopupPosition() + Vector3.up * 0.9f, $"+{healAmount:N0} SOUL DRAIN", new Color(0.45f, 1.0f, 0.62f, 1f), isBoss: IsBoss);
    }

    private static readonly RaycastHit[] s_telegraphGroundHits = new RaycastHit[24];

    private static void AlignTelegraphToGroundSlope(Transform t, Vector3 floorCenter)
    {
        if (t == null) return;
        int hitCount = Physics.RaycastNonAlloc(
            new Vector3(floorCenter.x, floorCenter.y + 3.0f, floorCenter.z),
            Vector3.down,
            s_telegraphGroundHits,
            8.0f,
            ~0,
            QueryTriggerInteraction.Ignore);
        bool found = false;
        float bestDelta = float.MaxValue;
        RaycastHit bestHit = default;
        for (int i = 0; i < hitCount; i++)
        {
            RaycastHit h = s_telegraphGroundHits[i];
            Collider hc = h.collider;
            if (hc == null || h.normal.y < 0.65f) continue;
            if (hc.attachedRigidbody != null || hc is CharacterController) continue;
            if (hc.gameObject.layer == 4) continue;
            if (hc.GetComponentInParent<EnemyNPC>() != null) continue;
            if (hc.GetComponentInParent<PlayerCombat>() != null) continue;
            if (hc.name.IndexOf("Water", System.StringComparison.OrdinalIgnoreCase) >= 0) continue;
            if (hc.name.IndexOf("NoCol", System.StringComparison.OrdinalIgnoreCase) >= 0) continue;

            float delta = Mathf.Abs(h.point.y - floorCenter.y);
            if (!found || delta < bestDelta)
            {
                bestDelta = delta;
                bestHit = h;
                found = true;
            }
        }
        if (found)
        {
            t.position = bestHit.point + bestHit.normal * 0.08f;
            t.rotation = Quaternion.FromToRotation(Vector3.up, bestHit.normal);
        }
    }

    private static GameObject SpawnUrpColoredPrimitive(PrimitiveType type, string name, Transform parent, Color color)
    {
        GameObject go = GameObject.CreatePrimitive(type);
        go.name = name;
        var col = go.GetComponent<Collider>();
        if (col != null) Destroy(col);
        if (parent != null) go.transform.SetParent(parent, false);
        var r = go.GetComponent<Renderer>();
        if (r != null)
            UrpMaterialHelper.ApplyTransparentColor(r, color, disableShadows: true);
        return go;
    }

    private static readonly Color TelegraphDangerRingRed = new Color(1.00f, 0.12f, 0.10f, 0.96f);
    private static readonly Color TelegraphDangerOuterRed = new Color(0.95f, 0.14f, 0.12f, 0.28f);
    private static readonly Color TelegraphDangerInnerRed = new Color(1.00f, 0.26f, 0.14f, 0.56f);

    private static void AttachRedDangerRingOutline(Transform parent, Vector3 localCenter, float radius, float lineWidth = 0.22f)
    {
        if (parent == null || radius <= 0.05f) return;
        var ringGo = new GameObject("RedDangerBorderRing");
        ringGo.transform.SetParent(parent, false);
        ringGo.transform.localPosition = localCenter + new Vector3(0f, 0.045f, 0f);
        ringGo.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);

        var lr = ringGo.AddComponent<LineRenderer>();
        lr.useWorldSpace = false;
        lr.loop = true;
        lr.alignment = LineAlignment.TransformZ;
        lr.startWidth = lineWidth;
        lr.endWidth = lineWidth;
        lr.numCornerVertices = 2;
        lr.shadowCastingMode = ShadowCastingMode.Off;
        lr.receiveShadows = false;
        Material ringMat = UrpMaterialHelper.GetUnlitTransparentMaterial();
        if (ringMat != null) lr.sharedMaterial = ringMat;
        lr.startColor = TelegraphDangerRingRed;
        lr.endColor = TelegraphDangerRingRed;

        const int segs = 48;
        lr.positionCount = segs;
        for (int i = 0; i < segs; i++)
        {
            float a = (i / (float)segs) * Mathf.PI * 2f;
            lr.SetPosition(i, new Vector3(Mathf.Cos(a) * radius, Mathf.Sin(a) * radius, 0f));
        }
    }

    private static void AttachRedDangerRectOutline(Transform parent, Vector3 localCenter, float width, float length, float lineWidth = 0.20f)
    {
        if (parent == null || width <= 0.05f || length <= 0.05f) return;
        var outlineGo = new GameObject("RedDangerBorderRect");
        outlineGo.transform.SetParent(parent, false);
        outlineGo.transform.localPosition = localCenter + new Vector3(0f, 0.045f, 0f);
        outlineGo.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);

        var lr = outlineGo.AddComponent<LineRenderer>();
        lr.useWorldSpace = false;
        lr.loop = true;
        lr.alignment = LineAlignment.TransformZ;
        lr.startWidth = lineWidth;
        lr.endWidth = lineWidth;
        lr.numCornerVertices = 2;
        lr.shadowCastingMode = ShadowCastingMode.Off;
        lr.receiveShadows = false;
        Material ringMat = UrpMaterialHelper.GetUnlitTransparentMaterial();
        if (ringMat != null) lr.sharedMaterial = ringMat;
        lr.startColor = TelegraphDangerRingRed;
        lr.endColor = TelegraphDangerRingRed;

        float hw = width * 0.5f;
        float hl = length * 0.5f;
        lr.positionCount = 4;
        lr.SetPosition(0, new Vector3(-hw, -hl, 0f));
        lr.SetPosition(1, new Vector3(hw, -hl, 0f));
        lr.SetPosition(2, new Vector3(hw, hl, 0f));
        lr.SetPosition(3, new Vector3(-hw, hl, 0f));
    }

    private IEnumerator BossColoredDiscTelegraphVfxRoutine(Vector3 groundCenter, float radius, float duration, Color accent, bool clearRoutineHandle = true)
    {
        ClearActiveSlamTelegraph();
        GameObject root = new GameObject("BossThemedDiscTelegraphVFX");
        root.transform.position = new Vector3(groundCenter.x, groundCenter.y + 0.08f, groundCenter.z);
        AlignTelegraphToGroundSlope(root.transform, groundCenter);
        _activeSlamTelegraphGo = root;
        RegisterTransientBossVfx(root, Mathf.Max(0.1f, duration) + 0.35f);

        Color outerCol = Color.Lerp(TelegraphDangerOuterRed, accent, 0.22f);
        outerCol.a = 0.30f;
        Color innerCol = Color.Lerp(TelegraphDangerInnerRed, new Color(1.0f, 0.22f, 0.14f, 0.58f), 0.45f);
        innerCol.a = 0.58f;
        GameObject outer = SpawnUrpColoredPrimitive(PrimitiveType.Cylinder, "Outer", root.transform, outerCol);
        outer.transform.localScale = new Vector3(radius * 2f, 0.015f, radius * 2f);
        GameObject inner = SpawnUrpColoredPrimitive(PrimitiveType.Cylinder, "Inner", root.transform, innerCol);
        inner.transform.localPosition = new Vector3(0f, 0.02f, 0f);
        inner.transform.localScale = new Vector3(0.3f, 0.02f, 0.3f);
        AttachRedDangerRingOutline(root.transform, Vector3.zero, radius, 0.24f);
        BossVfxFactory.NotifyLegacyBossVfxCreated(root);

        float start = Time.time;
        float safeDur = Mathf.Max(0.1f, duration);
        while (Time.time - start < safeDur && _activeSlamTelegraphGo != null && IsAlive)
        {
            float t = Mathf.Clamp01((Time.time - start) / safeDur);
            float d = Mathf.Lerp(0.35f, radius * 2f, t);
            inner.transform.localScale = new Vector3(d, 0.02f, d);
            yield return null;
        }
        ClearActiveSlamTelegraph();
        if (clearRoutineHandle) _slamVfxRoutine = null;
    }

    private IEnumerator BossMultiPointTelegraphVfxRoutine(
        int count, Vector3 p0, Vector3 p1, Vector3 p2, Vector3 p3, float radius, float duration, Color accent)
    {
        ClearActiveSlamTelegraph();
        GameObject root = new GameObject("BossMultiPointTelegraphVFX");
        _activeSlamTelegraphGo = root;
        RegisterTransientBossVfx(root, Mathf.Max(0.1f, duration) + 0.35f);

        Vector3[] pts = { p0, p1, p2, p3 };
        int n = Mathf.Clamp(count, 1, 4);
        var inners = new Transform[n];
        Color outerCol = Color.Lerp(TelegraphDangerOuterRed, accent, 0.22f);
        outerCol.a = 0.30f;
        Color innerCol = Color.Lerp(TelegraphDangerInnerRed, new Color(1.0f, 0.22f, 0.14f, 0.58f), 0.45f);
        innerCol.a = 0.58f;

        for (int i = 0; i < n; i++)
        {
            GameObject slot = new GameObject($"Point_{i}");
            slot.transform.SetParent(root.transform, false);
            slot.transform.position = new Vector3(pts[i].x, pts[i].y + 0.06f, pts[i].z);
            AlignTelegraphToGroundSlope(slot.transform, pts[i]);

            GameObject outer = SpawnUrpColoredPrimitive(PrimitiveType.Cylinder, "Outer", slot.transform, outerCol);
            outer.transform.localScale = new Vector3(radius * 2f, 0.015f, radius * 2f);
            GameObject inner = SpawnUrpColoredPrimitive(PrimitiveType.Cylinder, "Inner", slot.transform, innerCol);
            inner.transform.localPosition = new Vector3(0f, 0.02f, 0f);
            inner.transform.localScale = new Vector3(0.3f, 0.02f, 0.3f);
            AttachRedDangerRingOutline(slot.transform, Vector3.zero, radius, 0.24f);
            inners[i] = inner.transform;
        }
        BossVfxFactory.NotifyLegacyBossVfxCreated(root);

        float start = Time.time;
        float safeDur = Mathf.Max(0.1f, duration);
        while (Time.time - start < safeDur && _activeSlamTelegraphGo != null && IsAlive)
        {
            float t = Mathf.Clamp01((Time.time - start) / safeDur);
            float d = Mathf.Lerp(0.35f, radius * 2f, t);
            for (int i = 0; i < n; i++)
                if (inners[i] != null) inners[i].localScale = new Vector3(d, 0.02f, d);
            yield return null;
        }
        ClearActiveSlamTelegraph();
        _slamVfxRoutine = null;
    }

    private IEnumerator BossMultiPointImpactVfxRoutine(
        byte skillCode, int count, Vector3 p0, Vector3 p1, Vector3 p2, Vector3 p3, float radius, Color accent)
    {
        GameObject root = new GameObject("BossMultiPointImpactVFX");
        const float animDur = 0.42f;
        RegisterTransientBossVfx(root, animDur + 0.35f);
        Vector3[] pts = { p0, p1, p2, p3 };
        int n = Mathf.Clamp(count, 1, 4);
        Color bright = new Color(Mathf.Min(1f, accent.r + 0.25f), Mathf.Min(1f, accent.g + 0.25f), Mathf.Min(1f, accent.b + 0.25f), 0.78f);

        // skillCode 1 = Soul Fireballs (arc from mouth), 3 = Skyfire Meteors (drop from sky), 2 & 4 = Void/Necrotic Pillars (erupt from floor)
        var projectiles = new Transform[n];
        var starts = new Vector3[n];
        var waves = new Transform[n];
        Vector3 mouthOrigin = transform.position + Vector3.up * 2.2f + transform.forward * 1.1f;

        for (int i = 0; i < n; i++)
        {
            if (skillCode == 1 || skillCode == 3)
            {
                GameObject orb = SpawnUrpColoredPrimitive(PrimitiveType.Sphere, $"Proj_{i}", root.transform, bright);
                orb.transform.localScale = Vector3.one * (skillCode == 3 ? 2.15f : 1.55f);
                starts[i] = skillCode == 3 ? (pts[i] + new Vector3(Random.Range(-2.0f, 2.0f), 15.0f, Random.Range(-2.0f, 2.0f))) : mouthOrigin;
                orb.transform.position = starts[i];
                projectiles[i] = orb.transform;
            }
            else
            {
                GameObject pillar = SpawnUrpColoredPrimitive(PrimitiveType.Cylinder, $"Pillar_{i}", root.transform, bright);
                pillar.transform.position = new Vector3(pts[i].x, pts[i].y + 3.2f, pts[i].z);
                pillar.transform.localScale = new Vector3(radius * 1.25f, 3.2f, radius * 1.25f);
                projectiles[i] = pillar.transform;
            }

            GameObject wave = SpawnUrpColoredPrimitive(PrimitiveType.Cylinder, $"Wave_{i}", root.transform, new Color(accent.r, accent.g, accent.b, 0.52f));
            wave.transform.position = new Vector3(pts[i].x, pts[i].y + 0.10f, pts[i].z);
            wave.transform.localScale = new Vector3(0.4f, 0.06f, 0.4f);
            waves[i] = wave.transform;
        }
        BossVfxFactory.NotifyLegacyBossVfxCreated(root);

        float elapsed = 0f;
        while (elapsed < animDur && root != null)
        {
            elapsed += Time.deltaTime;
            float t = Mathf.Clamp01(elapsed / animDur);
            for (int i = 0; i < n; i++)
            {
                if (projectiles[i] != null)
                {
                    if (skillCode == 1 || skillCode == 3)
                    {
                        float arc = skillCode == 1 ? Mathf.Sin(t * Mathf.PI) * 2.4f : 0f;
                        projectiles[i].position = Vector3.Lerp(starts[i], pts[i] + Vector3.up * 0.4f, t) + Vector3.up * arc;
                    }
                    else
                    {
                        float sx = Mathf.Lerp(radius * 1.25f, 0.25f, t);
                        float sy = Mathf.Lerp(0.4f, 3.6f, Mathf.Sin(t * Mathf.PI));
                        projectiles[i].localScale = new Vector3(sx, Mathf.Max(0.1f, sy), sx);
                        projectiles[i].position = new Vector3(pts[i].x, pts[i].y + sy, pts[i].z);
                    }
                }
                if (waves[i] != null)
                {
                    float d = Mathf.Lerp(radius * 0.4f, radius * 2.2f, t);
                    waves[i].localScale = new Vector3(d, Mathf.Lerp(0.18f, 0.01f, t), d);
                }
            }
            yield return null;
        }

        if (root != null) Destroy(root);
        _slamVfxRoutine = null;
    }

    private IEnumerator BossLaneTelegraphVfxRoutine(Vector3 startFloor, Vector3 dir, float length, float width, float duration, Color accent)
    {
        ClearActiveSlamTelegraph();
        GameObject root = new GameObject("BossLaneTelegraphVFX");
        Vector3 flatDir = new Vector3(dir.x, 0f, dir.z);
        if (flatDir.sqrMagnitude < 0.001f) flatDir = transform.forward;
        flatDir.Normalize();
        root.transform.position = new Vector3(startFloor.x, startFloor.y + 0.08f, startFloor.z);
        root.transform.rotation = Quaternion.LookRotation(flatDir, Vector3.up);
        _activeSlamTelegraphGo = root;
        RegisterTransientBossVfx(root, Mathf.Max(0.1f, duration) + 0.35f);

        GameObject outer = SpawnUrpColoredPrimitive(PrimitiveType.Cube, "LaneOuter", root.transform, new Color(0.95f, 0.14f, 0.12f, 0.30f));
        outer.transform.localPosition = new Vector3(0f, 0f, length * 0.5f);
        outer.transform.localScale = new Vector3(width, 0.03f, length);

        GameObject inner = SpawnUrpColoredPrimitive(PrimitiveType.Cube, "LaneInner", root.transform, new Color(1.0f, 0.24f, 0.14f, 0.58f));
        inner.transform.localPosition = new Vector3(0f, 0.02f, 0.2f);
        inner.transform.localScale = new Vector3(width * 0.90f, 0.03f, 0.4f);
        AttachRedDangerRectOutline(root.transform, new Vector3(0f, 0f, length * 0.5f), width, length, 0.20f);
        BossVfxFactory.NotifyLegacyBossVfxCreated(root);

        float start = Time.time;
        float safeDur = Mathf.Max(0.1f, duration);
        while (Time.time - start < safeDur && _activeSlamTelegraphGo != null && IsAlive)
        {
            float t = Mathf.Clamp01((Time.time - start) / safeDur);
            float curLen = Mathf.Lerp(0.4f, length, t);
            inner.transform.localPosition = new Vector3(0f, 0.02f, curLen * 0.5f);
            inner.transform.localScale = new Vector3(width * 0.90f, 0.03f, curLen);
            yield return null;
        }
        ClearActiveSlamTelegraph();
        _slamVfxRoutine = null;
    }

    private IEnumerator BossConeTelegraphVfxRoutine(Vector3 originFloor, Vector3 dir, float range, float halfAngleDeg, float duration, Color accent)
    {
        ClearActiveSlamTelegraph();
        GameObject root = new GameObject("BossConeTelegraphVFX");
        Vector3 flatDir = new Vector3(dir.x, 0f, dir.z);
        if (flatDir.sqrMagnitude < 0.001f) flatDir = transform.forward;
        flatDir.Normalize();
        root.transform.position = new Vector3(originFloor.x, originFloor.y + 0.08f, originFloor.z);
        root.transform.rotation = Quaternion.LookRotation(flatDir, Vector3.up);
        _activeSlamTelegraphGo = root;
        RegisterTransientBossVfx(root, Mathf.Max(0.1f, duration) + 0.35f);

        // Build a crisp 5-ray fan cone out of flat URP bars so players immediately read the 90° breath zone!
        const int rays = 5;
        var fills = new Transform[rays];
        Color outerCol = new Color(0.95f, 0.14f, 0.12f, 0.32f);
        Color innerCol = new Color(1.0f, 0.28f, 0.14f, 0.60f);
        for (int i = 0; i < rays; i++)
        {
            float frac = (i / (float)(rays - 1)) * 2f - 1f;
            float ang = frac * halfAngleDeg;
            GameObject rayPivot = new GameObject($"Ray_{i}");
            rayPivot.transform.SetParent(root.transform, false);
            rayPivot.transform.localRotation = Quaternion.Euler(0f, ang, 0f);

            GameObject outer = SpawnUrpColoredPrimitive(PrimitiveType.Cube, "Outer", rayPivot.transform, outerCol);
            outer.transform.localPosition = new Vector3(0f, 0f, range * 0.5f);
            outer.transform.localScale = new Vector3(2.4f, 0.03f, range);

            GameObject inner = SpawnUrpColoredPrimitive(PrimitiveType.Cube, "Inner", rayPivot.transform, innerCol);
            inner.transform.localPosition = new Vector3(0f, 0.02f, 0.25f);
            inner.transform.localScale = new Vector3(1.9f, 0.03f, 0.5f);
            AttachRedDangerRectOutline(rayPivot.transform, new Vector3(0f, 0f, range * 0.5f), 2.4f, range, 0.16f);
            fills[i] = inner.transform;
        }
        BossVfxFactory.NotifyLegacyBossVfxCreated(root);

        float start = Time.time;
        float safeDur = Mathf.Max(0.1f, duration);
        while (Time.time - start < safeDur && _activeSlamTelegraphGo != null && IsAlive)
        {
            float t = Mathf.Clamp01((Time.time - start) / safeDur);
            float curLen = Mathf.Lerp(0.5f, range, t);
            for (int i = 0; i < rays; i++)
            {
                if (fills[i] == null) continue;
                fills[i].localPosition = new Vector3(0f, 0.02f, curLen * 0.5f);
                fills[i].localScale = new Vector3(1.9f, 0.03f, curLen);
            }
            yield return null;
        }
        ClearActiveSlamTelegraph();
        _slamVfxRoutine = null;
    }

    private IEnumerator BossConeBreathBurstVfxRoutine(Vector3 originFloor, Vector3 dir, float range, float halfAngleDeg, Color accent)
    {
        GameObject root = new GameObject("BossFlameBreathVFX");
        const float burstDur = 0.85f;
        RegisterTransientBossVfx(root, burstDur + 0.40f);
        Vector3 flatDir = new Vector3(dir.x, 0f, dir.z);
        if (flatDir.sqrMagnitude < 0.001f) flatDir = transform.forward;
        flatDir.Normalize();
        Vector3 mouth = originFloor + Vector3.up * 2.1f + flatDir * 1.4f;

        const int flameCount = 22;
        var flames = new Transform[flameCount];
        var flameDirs = new Vector3[flameCount];
        for (int i = 0; i < flameCount; i++)
        {
            float ang = Random.Range(-halfAngleDeg, halfAngleDeg);
            flameDirs[i] = Quaternion.Euler(0f, ang, 0f) * flatDir;
            Color c = i % 2 == 0 ? new Color(1.0f, 0.38f, 0.06f, 0.85f) : new Color(1.0f, 0.78f, 0.14f, 0.80f);
            GameObject f = SpawnUrpColoredPrimitive(PrimitiveType.Sphere, $"Flame_{i}", root.transform, c);
            f.transform.position = mouth;
            f.transform.localScale = Vector3.one * 0.95f;
            flames[i] = f.transform;
        }
        BossVfxFactory.NotifyLegacyBossVfxCreated(root);

        float elapsed = 0f;
        while (elapsed < burstDur && root != null)
        {
            elapsed += Time.deltaTime;
            float t = Mathf.Clamp01(elapsed / burstDur);
            for (int i = 0; i < flameCount; i++)
            {
                if (flames[i] == null) continue;
                float phase = Mathf.Repeat(t * 2.2f + (i / (float)flameCount), 1f);
                flames[i].position = mouth + flameDirs[i] * (range * phase) + Vector3.down * (phase * 1.2f);
                float s = Mathf.Lerp(0.6f, 2.2f, phase) * (1f - t * 0.35f);
                flames[i].localScale = Vector3.one * Mathf.Max(0.15f, s);
            }
            yield return null;
        }

        if (root != null) Destroy(root);
        _slamVfxRoutine = null;
    }

    private IEnumerator BossColoredWaveVfxRoutine(Vector3 groundCenter, float radius, Color accent, bool spinBoss)
    {
        GameObject ring = SpawnUrpColoredPrimitive(PrimitiveType.Cylinder, "BossThemedWaveVFX", null, new Color(accent.r, accent.g, accent.b, 0.62f));
        const float waveDur = 0.30f;
        RegisterTransientBossVfx(ring, waveDur + 0.35f);
        ring.transform.position = new Vector3(groundCenter.x, groundCenter.y + 0.55f, groundCenter.z);
        BossVfxFactory.NotifyLegacyBossVfxCreated(ring);

        Quaternion startRot = transform.rotation;
        float elapsed = 0f;
        while (elapsed < waveDur && ring != null)
        {
            elapsed += Time.deltaTime;
            float t = Mathf.Clamp01(elapsed / waveDur);
            if (spinBoss && Object != null && Object.IsValid && Object.HasStateAuthority && IsAlive)
                transform.rotation = startRot * Quaternion.Euler(0f, 360f * t, 0f);

            float diam = Mathf.Lerp(radius * 0.45f, radius * 2.15f, t);
            float h = Mathf.Lerp(0.24f, 0.02f, t);
            ring.transform.localScale = new Vector3(diam, h, diam);
            yield return null;
        }

        if (spinBoss && Object != null && Object.IsValid && Object.HasStateAuthority && IsAlive)
            transform.rotation = startRot;
        if (ring != null) Destroy(ring);
        _slamVfxRoutine = null;
    }

    private IEnumerator BossCleaveSpinAndWaveRoutine(Vector3 groundCenter, float radius)
    {
        EnsureSharedVfxMaterials();
        GameObject ring = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        ring.name = "BossCleave360WaveVFX";
        const float spinDur = 0.28f;
        RegisterTransientBossVfx(ring, spinDur + 0.35f);
        var col = ring.GetComponent<Collider>();
        if (col != null) Destroy(col);
        ring.transform.position = new Vector3(groundCenter.x, groundCenter.y + 0.85f, groundCenter.z);
        var wr = ring.GetComponent<Renderer>();
        if (wr != null)
        {
            wr.shadowCastingMode = ShadowCastingMode.Off;
            wr.receiveShadows = false;
            if (s_slamInnerFillMat != null) wr.sharedMaterial = s_slamInnerFillMat;
        }
        BossVfxFactory.NotifyLegacyBossVfxCreated(ring);

        // หมุนตัวบอสอยู่กับที่ 360° (ไม่เคลื่อนที่ จึงไม่ทะลุกำแพงและไม่กระตุกข้ามเน็ต) พร้อมวงคลื่นดาบกวาดรอบตัว
        Quaternion startRot = transform.rotation;
        float elapsed = 0f;
        while (elapsed < spinDur && ring != null)
        {
            elapsed += Time.deltaTime;
            float t = Mathf.Clamp01(elapsed / spinDur);
            if (Object != null && Object.IsValid && Object.HasStateAuthority && IsAlive)
                transform.rotation = startRot * Quaternion.Euler(0f, 360f * t, 0f);

            float diam = Mathf.Lerp(radius * 0.45f, radius * 2.15f, t);
            float h = Mathf.Lerp(0.18f, 0.02f, t);
            ring.transform.localScale = new Vector3(diam, h, diam);
            yield return null;
        }

        if (Object != null && Object.IsValid && Object.HasStateAuthority && IsAlive)
            transform.rotation = startRot;
        if (ring != null) Destroy(ring);
        _slamVfxRoutine = null;
    }

    // (Boss Enrage, Intro Roar, Singularity, SkyDive, Status & Support RPCs ถูกแยกไปที่ MonsterEnemyNPC.BossVfxRpcs.cs)

    // ---- 3D Height-Aware Hitboxes, Co-op Threat Table, Role Signifiers, Personal Boss Loot & Species RPCs ----

    private bool IsGroundJumpableWaveKit()
    {
        BossSkillKit k = GetBossSkillKit();
        return k == BossSkillKit.MinotaurWarbull || k == BossSkillKit.AncientGolemElite || k == BossSkillKit.DefaultOgre;
    }

    private static bool IsPlayerGroundedForWave(float groundY, float playerY)
    {
        // Jumping clears ground shockwaves cleanly (player jump height ~1.5-2.0m above floor)!
        return playerY <= groundY + 1.35f && playerY >= groundY - 2.2f;
    }

    private static bool IsWithin3DSkillHit(Vector3 centerFloor, Vector3 playerPos, float radius, float maxHeightDiff = 3.6f)
    {
        if (PlanarDistance(centerFloor, playerPos) > radius) return false;
        return playerPos.y <= centerFloor.y + maxHeightDiff && playerPos.y >= centerFloor.y - 2.8f;
    }

    private void TickBossThreatTableAuthority()
    {
        if (!IsBoss || !IsAlive || DamageDealtMap == null || DamageDealtMap.Count < 2) return;

        PlayerCombat currentTarget = ResolveCurrentTarget();
        PlayerCombat bestThreatPlayer = null;
        float bestThreatScore = -1f;
        float currentTargetScore = -1f;

        float maxRange = personalLeashRadius + 6.0f;
        for (int i = 0; i < PlayerCombat.All.Count; i++)
        {
            PlayerCombat p = PlayerCombat.All[i];
            if (p == null || !p.IsSpawned || p.IsDead || SafeZone.IsPlayerInAnySafeZone(p)) continue;
            float dist = PlanarDistance(transform.position, p.transform.position);
            if (dist > maxRange) continue;

            PlayerRef pRef = p.Object != null ? (p.Object.InputAuthority != PlayerRef.None ? p.Object.InputAuthority : p.Object.StateAuthority) : PlayerRef.None;
            float dealt = (pRef != PlayerRef.None && DamageDealtMap.TryGetValue(pRef, out float d)) ? d : 0f;
            // Threat = Damage Dealt + Melee Tank Proximity Bonus (encourages tanks up close & pulls off eternal kiters!)
            float proxBonus = Mathf.Clamp(12f - dist, 0f, 12f) * 18f;
            float score = dealt + proxBonus;

            if (p == currentTarget) currentTargetScore = score;
            if (score > bestThreatScore)
            {
                bestThreatScore = score;
                bestThreatPlayer = p;
            }
        }

        if (bestThreatPlayer != null && bestThreatPlayer != currentTarget && bestThreatPlayer.Object != null &&
            (currentTarget == null || bestThreatScore >= currentTargetScore * 1.15f))
        {
            TargetId = bestThreatPlayer.Object.Id;
            RPC_MonsterSpeciesCallout(GameLocalization.T("AGGRO SHIFT!", "บอสเปลี่ยนเป้าหมาย!"), GetBossSkillVfxColor());
        }
    }

    private void RallyNearbyAlliesAuthority(PlayerCombat target, float radius)
    {
        if (target == null || target.Object == null) return;
        for (int i = 0; i < All.Count; i++)
        {
            if (All[i] is MonsterEnemyNPC ally && ally != this && ally.IsSpawned && ally.IsAlive && !ally.IsBoss)
            {
                if ((ally.State == NpcState.Idle || ally.State == NpcState.Patrol) &&
                    PlanarDistance(transform.position, ally.transform.position) <= radius)
                {
                    ally.TargetId = target.Object.Id;
                    ally.State = NpcState.Chasing;
                }
            }
        }
    }

    private void OnCombatRoleVisualChanged()
    {
        RefreshRoleSignifierVisual();
    }

    private void RefreshRoleSignifierVisual()
    {
        // ปิดลูกกลมสีเขียว/วงแหวนลอยรอบมอนสเตอร์ออกทั้งหมดตามฟีดแบ็ก (#14)
        if (_roleSignifierRoot != null && _roleSignifierRoot.activeSelf)
            _roleSignifierRoot.SetActive(false);
    }

    private IEnumerator SlimeAcidPoolDamageAuthorityRoutine(Vector3 poolPos, float radius, float duration)
    {
        float endAt = Time.time + duration;
        int tickDmg = Mathf.Max(4, Mathf.RoundToInt(AttackDamage * 0.45f));
        while (Time.time < endAt && Object != null && Object.IsValid && Object.HasStateAuthority)
        {
            for (int i = 0; i < PlayerCombat.All.Count; i++)
            {
                PlayerCombat p = PlayerCombat.All[i];
                if (p == null || !p.IsSpawned || p.IsDead || SafeZone.IsPlayerInAnySafeZone(p)) continue;
                if (PlanarDistance(poolPos, p.transform.position) <= radius && IsPlayerGroundedForWave(poolPos.y, p.transform.position.y))
                    p.RPC_ReceiveNpcDamage(Object.Id, tickDmg);
            }
            yield return new WaitForSeconds(0.85f);
        }
    }

    [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
    public void RPC_SlimeDeathAcidPool(Vector3 poolPos, float radius, float duration)
    {
        if (!CombatHud.IsWithinCombatVisualRange(poolPos, false)) return;
        StartCoroutine(SlimeAcidPoolVisualRoutine(poolPos, radius, duration));
    }

    private IEnumerator SlimeAcidPoolVisualRoutine(Vector3 poolPos, float radius, float duration)
    {
        BossVfxFactory.SpawnGroundDecal(poolPos, radius, new Color(0.28f, 0.96f, 0.22f, 0.92f), duration);
        BossVfxFactory.SpawnImpactBurst(poolPos, radius * 0.8f, new Color(0.35f, 1f, 0.25f, 1f), new Color(0.15f, 0.65f, 0.12f, 1f), 20);
        yield return new WaitForSeconds(duration);
    }

    [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
    public void RPC_BossPoiseBreakFeedback()
    {
        ClearActiveSlamTelegraph();
        animatorBridge?.SetStunned(true);
        Color gold = new Color(1.0f, 0.86f, 0.22f, 1f);
        FloatingDamagePopup.SpawnWarning(GetOverheadPopupPosition() + Vector3.up * 0.6f, "POISE BROKEN! +45%", gold, isBoss: true);
        BossVfxFactory.SpawnImpactBurst(transform.position, 4.2f, gold, Color.white, 36);
        // Visual-Only Hit-Stop + Clash Sparks on Poise Break!
        animatorBridge?.TriggerVisualHitStop(0.065f);
        BossVfxFactory.SpawnWeaponClashSparks(transform.position + Vector3.up * 1.4f, gold, 34);
        TriggerLocalBossCameraShake(0.42f, 0.32f, 2.8f);
        if (CombatHud.IsWithinCombatVisualRange(transform.position, true))
        {
            BossStatusEffectController.ShowCinematicBannerLocal(
                GameLocalization.T("⚡ POISE BROKEN  —  +45% TEAM DMG!", "⚡ บอสเสียหลัก!  ทั้งทีมตีแรงขึ้น +45%"),
                GameLocalization.T("4.0s Burst Window — Unleash team skills now!", "ช่วงรุมโจมตี 4.0 วิ — ระดมสกิลพร้อมกันได้เลย!"),
                gold, 2.4f);
        }
    }

    [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
    public void RPC_WeaponClashSparkAndHitStop(Vector3 impactPoint, NetworkBool triggerHitStop)
    {
        if (!CombatHud.IsWithinCombatVisualRange(impactPoint, IsBoss)) return;
        Color sparkCol = IsBoss ? Color.Lerp(GetBossSkillVfxColor(), new Color(1f, 0.88f, 0.35f), 0.65f) : new Color(1f, 0.86f, 0.38f);
        BossVfxFactory.SpawnWeaponClashSparks(impactPoint, sparkCol, triggerHitStop ? 28 : 16);
        if (triggerHitStop && IsAlive)
            animatorBridge?.TriggerVisualHitStop(0.052f);
    }

    private void CacheStrikeWeaponBone()
    {
        _strikeBone = null;
        if (animatorBridge == null || animatorBridge.VisualRoot == null) return;
        if (animatorBridge.Animator != null && animatorBridge.Animator.isHuman)
        {
            _strikeBone = animatorBridge.Animator.GetBoneTransform(HumanBodyBones.RightHand)
                       ?? animatorBridge.Animator.GetBoneTransform(HumanBodyBones.LeftHand);
            if (_strikeBone != null) return;
        }
        Transform[] bones = animatorBridge.VisualRoot.GetComponentsInChildren<Transform>(true);
        for (int i = 0; i < bones.Length; i++)
        {
            string n = bones[i].name;
            if (n.IndexOf("axe", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                n.IndexOf("weapon", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                n.IndexOf("scythe", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                n.IndexOf("hand_r", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                n.IndexOf("RightHand", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                n.IndexOf("Jaw", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                n.IndexOf("hand.R", System.StringComparison.OrdinalIgnoreCase) >= 0)
            {
                _strikeBone = bones[i];
                return;
            }
        }
    }

    [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
    public void RPC_MonsterSpeciesCallout(NetworkString<_16> label, Color color)
    {
        // ปิดป๊อปอัปแจ้งเตือนสถานะมอนสเตอร์ที่รกสายตา (BOSS RESET, GUARD, FLEEING, AGGRO SHIFT ฯลฯ) ตามฟีดแบ็ก (#14)
    }

    [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
    public void RPC_BossChargeTrailBurst(Vector3 floorPos)
    {
        if (!CombatHud.IsWithinCombatVisualRange(floorPos, true)) return;
        Color accent = GetBossSkillVfxColor();
        BossVfxFactory.SpawnImpactBurst(floorPos, 2.2f, accent, Color.white, 16);
        TriggerLocalBossCameraShake(0.18f, 0.12f, 0.8f);
    }

    [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
    public void RPC_GrantPersonalBossLoot([RpcTarget] PlayerRef targetPlayer, Vector3 dropPos, NetworkString<_32> itemId, int quantity, NetworkString<_32> source)
    {
        if (Runner == null) return;
        if (targetPlayer != PlayerRef.None && Runner.LocalPlayer != targetPlayer) return;
        LocalPersonalLoot.SpawnLocalById(dropPos, itemId.ToString(), Mathf.Max(1, quantity), 0, LocalPersonalLoot.DefaultLifetimeSeconds, source.ToString());
    }

    private void TriggerLocalBossCameraShake(float intensity, float duration, float fovPunch)
    {
        if (PlayerFollowCamera.Active == null) return;
        var local = PlayerCombat.Local;
        if (local == null || !local.IsSpawned) return;
        float dist = PlanarDistance(transform.position, local.transform.position);
        if (dist > 45f) return;
        float falloff = Mathf.Clamp01(1f - (dist / 45f) * 0.65f);
        PlayerFollowCamera.Active.TriggerDirectionalShake(local.transform.position - transform.position, intensity * falloff, duration, fovPunch * falloff);
    }

    /// <summary>
    /// Targeted RPC ส่ง Gold รายตัวของมอนสเตอร์ตรงไปยังผู้เล่นที่มีส่วนร่วมทำดาเมจ และกันคนนอกปาร์ตี้ได้เงินจากมอนธรรมดา (#10)
    /// </summary>
    [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
    public void RPC_GrantMonsterGold([RpcTarget] PlayerRef targetPlayer, int amount, NetworkString<_32> source, PlayerRef killerRef, NetworkBool isBossMonster)
    {
        if (amount <= 0 || Runner == null) return;
        if (targetPlayer == PlayerRef.None || Runner.LocalPlayer != targetPlayer) return;

        // สำหรับมอนสเตอร์ทั่วไป: ให้เงินเฉพาะผู้สังหารหรือเพื่อนที่อยู่ในปาร์ตี้เดียวกันเท่านั้น!
        if (!isBossMonster && killerRef != PlayerRef.None &&
            !PartyManager.IsSelfOrPartyMember(killerRef, Runner.LocalPlayer))
        {
            return;
        }

        var local = PlayerCombat.Local;
        if (local != null && local.IsSpawned)
        {
            string src = source.ToString();
            local.AddGold(amount, string.IsNullOrEmpty(src) ? "Monster" : src);
        }
    }

    [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
    public void RPC_NotifyMonsterZoneCleared(int clearedZoneSignature, NetworkString<_64> payloadPart1, NetworkString<_32> payloadPart2, byte clearedBossDifficultyTier)
    {
        MonsterSpawnZone.HandleAuthoritativeZoneCleared(clearedZoneSignature, payloadPart1.ToString() + payloadPart2.ToString(), clearedBossDifficultyTier);
    }

    [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
    public void RPC_NotifyMonsterZoneReset(int resetZoneSignature)
    {
        MonsterSpawnZone.HandleAuthoritativeZoneReset(resetZoneSignature);
    }

    protected override void OnRemoteDamageContributionSynced(PlayerRef attacker, float delta)
    {
        // ซิงก์ดาเมจสะสมรายโซนบนทุกเครื่องแบบเรียลไทม์ (ป้องกันข้อมูลขาดตอนหากเกิด Host Migration หรือ RPC แคมป์เคลียร์ล่าช้า)
        if (ZoneSignature != 0 && attacker != PlayerRef.None && delta > 0f)
        {
            MonsterSpawnZone.RecordZoneDamageFromAuthority(ZoneSignature, attacker, delta);
        }
    }

    public override void StateAuthorityChanged()
    {
        base.StateAuthorityChanged();
        if (!IsSpawned || Object == null || !Object.IsValid) return;
        CancelCoopSoakLocalAndRoutine();
        ResetCoopSoakCooldown(CoopSoakInitialDelaySeconds);

        // ปิด NavMeshAgent เสมอสำหรับ MonsterEnemyNPC (ป้องกันสไลด์/จมพื้นหลังรับช่วง StateAuthority)
        var nav = GetComponent<UnityEngine.AI.NavMeshAgent>();
        if (nav != null && nav.enabled) nav.enabled = false;

        if (Object.HasStateAuthority)
        {
            // คำนวณตัวคูณสายพันธุ์ซ้ำโดยคงเลือดปัจจุบันไว้ (แก้บั๊ก MaxHealth/Defense เพี้ยนหลัง Host ออกจากห้อง)
            _speciesStatsApplied = false;
            ApplySpeciesStatMultipliers();
            if (IsBoss)
            {
                int mult = Mathf.Max(1, CoopPeakPlayerCount);
                NetworkMaxHealth = Mathf.Max(NetworkMaxHealth, MaxHealth);
                MaxHealth = NetworkMaxHealth;
                if (CurrentHealth > MaxHealth) CurrentHealth = MaxHealth;
            }
            _monsterBaseDefense = GetCanonicalBaseDefense();
            if (State == NpcState.Dead && _deathStamp <= 0f)
                _deathStamp = Time.time;
        }
    }

    private void OnGuardVisualStateChanged()
    {
        bool guarding = IsGuarding && IsAlive;
        SetGuardVfxVisible(guarding);
        animatorBridge?.SetGuarding(guarding);
    }

    private void OnStunVisualStateChanged()
    {
        bool stunned = IsStunnedNet && IsAlive;
        animatorBridge?.SetStunned(stunned);
        SetStunVfxVisible(stunned);
    }

    private void OnEnrageVisualStateChanged()
    {
        bool enraged = IsEnragedNet && IsAlive;
        animatorBridge?.SetPersistentEnrageGlow(enraged);
        animatorBridge?.SetSpeedScale(enraged ? 1.18f : 1.0f);
    }
}
