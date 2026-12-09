using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Fusion;
using TMPro;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Events;

/// <summary>
/// Partial class of EnemyNPC: personal loot / camp clear RPCs, world HUD and debug gizmos. Pure cut-and-move preserving GUID 100%.
/// </summary>
public partial class EnemyNPC
{
    // ------------------------------------------------------------------ Network RPCs สำหรับ Personal Loot และ Camp Clear

    /// <summary>
    /// Targeted RPC ส่งตรงเฉพาะผู้เล่นที่มีส่วนร่วมทำดาเมจเท่านั้น เพื่อสร้าง LocalPersonalLoot แบบ Client-Local และมอบ EXP
    /// </summary>
    [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
    public void Rpc_SpawnLocalLoot(
        [RpcTarget] PlayerRef targetPlayer,
        NetworkString<_32> itemId,
        int quantity,
        int enhancementLevel,
        Vector3 dropPos,
        int expAmount,
        float damageShare,
        NetworkBool isTopDps)
    {
        if (Runner == null) return;
        if (targetPlayer != PlayerRef.None && Runner.LocalPlayer != targetPlayer) return;

        string idStr = itemId.ToString();
        ItemData itemData = !string.IsNullOrEmpty(idStr) ? ItemRegistry.Get(idStr) : null;
        if (itemData != null)
        {
            string sourceTag = IsBoss ? "Boss Personal Loot" : "Personal Loot";
            LocalPersonalLoot.SpawnLocal(dropPos, itemData, Mathf.Max(1, quantity), Mathf.Max(0, enhancementLevel), LocalPersonalLoot.DefaultLifetimeSeconds, sourceTag);
        }

        if (expAmount > 0)
        {
            if (InventoryManager.Local != null) InventoryManager.Local.AddExperience(expAmount);
            else if (PlayerCombat.Local != null) PlayerCombat.Local.AddExperience(expAmount);
        }

        string rankTag = isTopDps
            ? "TOP DPS ★"
            : (damageShare <= 0f ? "PARTY ASSIST ★" : $"{damageShare * 100f:0}% DMG");
        if (itemData != null)
        {
            PlayerStatusHud.Instance?.ShowToast($"{rankTag} Personal Drop: {itemData.displayName} (+{expAmount} EXP)",
                isTopDps ? new Color(1f, 0.84f, 0.22f) : new Color(0.45f, 0.90f, 1f), 3.0f);
        }
        else if (expAmount > 0)
        {
            PlayerStatusHud.Instance?.ShowToast($"{rankTag} +{expAmount} EXP", new Color(0.45f, 0.90f, 1f), 2.5f);
        }
    }

    /// <summary>
    /// กระจายผลสรุปการเคลียร์แคมป์/บอสพร้อมรายชื่อผู้ร่วมทำดาเมจจาก State Authority ไปยังทุกเครื่องเพื่อสร้างและล็อกสิทธิ์ LootChest
    /// ใช้ NetworkString&lt;_64&gt; (260 ไบต์) เพื่อไม่ให้เกินขีดจำกัด 512 ไบต์ของ Photon Fusion 2 RPC
    /// </summary>
    [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
    public void RPC_NotifyCampCleared(int clearedCampId, NetworkBool isBossCamp, Vector3 chestPos, NetworkString<_64> payloadPart1, NetworkString<_32> payloadPart2)
    {
        SandboxWorldSpawner.Instance?.HandleAuthoritativeCampCleared(clearedCampId, isBossCamp, chestPos, payloadPart1.ToString() + payloadPart2.ToString());
    }

    [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
    public void RPC_HitFeedback(int damage, NetworkBool isCrit, int comboStep, PlayerRef attacker, Vector3 hitPoint, Vector3 hitDir)
    {
        if (animator != null && _hasHitParam) animator.SetTrigger(HitTrigger);
        onHit?.Invoke();
        Damaged?.Invoke(this, damage, isCrit);
        if (!_flashing && gameObject.activeInHierarchy) StartCoroutine(FlashRoutine());

        // 1) Enemy Hit-Stop (หยุด Animator มอนสเตอร์ชั่วครู่ 50–85ms ให้รู้สึกดาบปะทะเนื้อจริง โดยไม่ยุ่งกับ Time.timeScale)
        if (animator != null && gameObject.activeInHierarchy)
        {
            float freezeDur = comboStep >= 4 ? 0.085f : (isCrit || comboStep >= 3 ? 0.068f : 0.052f);
            animator.speed = 0.06f;
            _enemyInHitStop = true;
            _enemyHitStopEndRealtime = Mathf.Max(_enemyHitStopEndRealtime, Time.realtimeSinceStartup + freezeDur);
        }

        Vector3 resolvedPoint = ResolveValidatedHitPoint(hitPoint);
        Vector3 resolvedDir = hitDir.sqrMagnitude > 0.001f ? hitDir.normalized : -transform.forward;

        // 2) ท่าสะดุ้ง/เอนตัวรับแรงกระแทก (Physical Recoil Jolt)
        if (gameObject.activeInHierarchy && IsAlive)
        {
            if (_hitRecoilRoutine != null) StopCoroutine(_hitRecoilRoutine);
            _hitRecoilRoutine = StartCoroutine(HitRecoilRoutine(resolvedDir, isCrit, comboStep));
        }

        // 3) ประกายไฟและรอยเฉือน + 4) ตัวเลขดาเมจ: แสดงเฉพาะเมื่ออยู่ใกล้ผู้เล่น (<= 55m) หรือเป็นผู้โจมตีเอง และไม่อยู่ในเขต SafeZone บ่อน้ำกลางเมือง (กัน VFX/ดาเมจโผล่ที่จุด (0,0,0))
        bool isLocalAttacker = PlayerCombat.Local != null && PlayerCombat.Local.Object != null &&
                               PlayerCombat.Local.Object.IsValid && attacker == PlayerCombat.Local.Object.InputAuthority;
        bool withinVisualRange = isLocalAttacker;
        if (!withinVisualRange && PlayerCombat.Local != null)
        {
            Vector3 toLocal = resolvedPoint - PlayerCombat.Local.transform.position;
            toLocal.y = 0f;
            withinVisualRange = toLocal.sqrMagnitude <= 55f * 55f;
        }
        bool invalidOriginInSafeZone = SafeZone.IsPointInAnySafeZone(resolvedPoint);

        if (withinVisualRange && !invalidOriginInSafeZone)
        {
            if (gameObject.activeInHierarchy)
            {
                SpawnImpactSparks(resolvedPoint, resolvedDir, isCrit, comboStep);
            }

            Vector3 popupPos = resolvedPoint + Vector3.up * 0.24f;
            FloatingDamagePopup.Spawn(popupPos, damage, isCrit, comboStep, isBoss: IsBoss, attacker: attacker);
        }
        CombatHud.NotifyEnemyDamaged(this, damage, attacker, isCrit, comboStep);
    }

    private Vector3 ResolveValidatedHitPoint(Vector3 rawPoint)
    {
        Vector3 fallback = LockPoint != null ? LockPoint.position : transform.position + Vector3.up * 1.25f;
        if (rawPoint == Vector3.zero || float.IsNaN(rawPoint.x)) return fallback;
        // หากเครื่องลูกยังซิงก์ตำแหน่งมอนสเตอร์ไม่เสร็จ (ค้างอยู่ที่จุด (0,0,0) ใน SafeZone) ให้เชื่อพิกัด rawPoint จริงจาก Authority แทนการดึงกลับเข้าบ่อน้ำกลางเมือง
        if (SafeZone.IsPointInAnySafeZone(fallback) && !SafeZone.IsPointInAnySafeZone(rawPoint))
            return rawPoint;
        float maxOffset = IsBoss ? 4.2f : 2.2f;
        if ((rawPoint - fallback).sqrMagnitude > maxOffset * maxOffset)
            return BodyCollider != null ? BodyCollider.ClosestPoint(rawPoint) : fallback;
        return rawPoint;
    }

    private Vector3 ResolveValidatedHitDir(Vector3 attackerPos, Vector3 rawDir)
    {
        Vector3 d = rawDir;
        d.y = 0f;
        if (d.sqrMagnitude < 0.001f)
        {
            d = transform.position - attackerPos;
            d.y = 0f;
        }
        return d.sqrMagnitude > 0.001f ? d.normalized : -transform.forward;
    }

    /// <summary>
    /// ดันศัตรูถอยหลังเล็กน้อยเมื่อโดนฟันบน StateAuthority โดยตรวจสอบ NavMesh + สิ่งกีดขวาง + ขอบ SafeZone กันทะลุกำแพง/ตกแมพ
    /// </summary>
    private void ApplySafeHitKnockback(Vector3 hitDir, bool heavyImpact, int comboStep, float overrideDistance = 0f)
    {
        if (!Object.HasStateAuthority || !IsAlive) return;
        float dist = overrideDistance > 0.01f
            ? overrideDistance
            : (IsBoss
                ? (comboStep >= 4 ? 0.14f : 0f)
                : (comboStep >= 4 ? 0.44f : (heavyImpact || comboStep >= 3 ? 0.30f : 0.18f)));
        if (dist <= 0.01f) return;

        Vector3 flatDir = new Vector3(hitDir.x, 0f, hitDir.z);
        if (flatDir.sqrMagnitude < 0.001f) return;
        flatDir.Normalize();

        Vector3 current = transform.position;
        // ตรวจสิ่งกีดขวางด้านหลังมอนสเตอร์ก่อนดัน
        if (Physics.Raycast(current + Vector3.up * 0.8f, flatDir, out RaycastHit wallHit, dist + 0.45f, ~0, QueryTriggerInteraction.Ignore))
        {
            if (!wallHit.collider.transform.IsChildOf(transform) && wallHit.collider.GetComponentInParent<PlayerCombat>() == null)
            {
                dist = Mathf.Max(0f, wallHit.distance - 0.45f);
                if (dist <= 0.03f) return;
            }
        }

        Vector3 desired = current + flatDir * dist;
        if (SafeZone.IsPointInAnySafeZone(desired)) return;

        if (IsUsingNavMesh)
        {
            if (NavMesh.SamplePosition(desired, out NavMeshHit navHit, 0.65f, NavMesh.AllAreas))
            {
                _navAgent.Move(navHit.position - current);
            }
        }
        else
        {
            desired.y = SandboxWorldSpawner.SampleGroundY(desired, current.y);
            if (Mathf.Abs(desired.y - current.y) <= 0.6f)
            {
                transform.position = desired;
            }
        }
    }

    private IEnumerator HitRecoilRoutine(Vector3 hitDir, bool isCrit, int comboStep)
    {
        Transform visual = animator != null && animator.transform != transform
            ? animator.transform
            : (bodyRenderer != null && bodyRenderer.transform != transform ? bodyRenderer.transform : null);
        if (visual == null) yield break;

        Quaternion baseLocalRot = visual.localRotation;
        Vector3 localDir = transform.InverseTransformDirection(new Vector3(hitDir.x, 0f, hitDir.z));
        if (localDir.sqrMagnitude < 0.001f) localDir = Vector3.back;
        localDir.Normalize();

        float tiltAngle = IsBoss
            ? (comboStep >= 4 ? 5.5f : 2.5f)
            : (comboStep >= 4 ? 14f : (isCrit || comboStep >= 3 ? 11f : 7.5f));
        Vector3 tiltAxis = Vector3.Cross(Vector3.up, localDir);
        if (tiltAxis.sqrMagnitude < 0.001f) tiltAxis = Vector3.right;
        Quaternion peakRot = baseLocalRot * Quaternion.AngleAxis(tiltAngle, tiltAxis.normalized);

        const float inDur = 0.055f;
        const float outDur = 0.14f;
        float t = 0f;
        while (t < inDur && visual != null)
        {
            t += Time.deltaTime;
            visual.localRotation = Quaternion.Slerp(baseLocalRot, peakRot, Mathf.Clamp01(t / inDur));
            yield return null;
        }
        t = 0f;
        while (t < outDur && visual != null)
        {
            t += Time.deltaTime;
            visual.localRotation = Quaternion.Slerp(peakRot, baseLocalRot, Mathf.Clamp01(t / outDur));
            yield return null;
        }
        if (visual != null) visual.localRotation = baseLocalRot;
        _hitRecoilRoutine = null;
    }

    private void SpawnImpactSparks(Vector3 hitPoint, Vector3 hitDir, bool isCrit, int comboStep)
    {
        bool heavy = isCrit || comboStep >= 3;
        Color sparkColor = comboStep >= 4
            ? new Color(1.00f, 0.78f, 0.24f, 0.95f)
            : (isCrit ? new Color(1.00f, 0.56f, 0.22f, 0.95f) : new Color(1.00f, 0.94f, 0.78f, 0.90f));

        var fxRoot = new GameObject("BladeImpactSparkFx");
        fxRoot.transform.position = hitPoint;
        Vector3 slashDir = hitDir.sqrMagnitude > 0.001f ? hitDir.normalized : Vector3.forward;
        fxRoot.transform.rotation = Quaternion.LookRotation(slashDir, Vector3.up);

        // 1) แสงแฟลชกลางจุดสัมผัส (ใช้ Shared Mesh แคชครั้งเดียว แทน CreatePrimitive + Destroy Collider 3 รอบต่อฮิต!)
        var core = CreateCachedSparkPrimitive("ImpactCore", isSphere: true, fxRoot.transform);
        core.transform.localScale = Vector3.one * (heavy ? 0.24f : 0.16f);
        ApplyAdditiveSparkMaterial(core.GetComponent<Renderer>(), sparkColor);

        // 2) รอยเฉือนคมบางรูปกากบาทตามแนวใบดาบ
        for (int i = 0; i < 2; i++)
        {
            var streak = CreateCachedSparkPrimitive(i == 0 ? "SlashStreakA" : "SlashStreakB", isSphere: false, fxRoot.transform);
            streak.transform.localRotation = Quaternion.Euler(0f, 0f, i == 0 ? 34f : -56f);
            streak.transform.localScale = new Vector3(heavy ? 0.028f : 0.018f, heavy ? 0.95f : 0.62f, 0.015f);
            ApplyAdditiveSparkMaterial(streak.GetComponent<Renderer>(), sparkColor);
        }

        // 3) Particle ประกายไฟกลมเรืองแสงกระเด็นตามทิศดาบ (หยุดก่อนตั้งค่า duration เพื่อไม่ให้เกิด Assert!)
        var ps = fxRoot.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var main = ps.main;
        main.playOnAwake = false;
        main.duration = 0.20f;
        main.loop = false;
        main.startLifetime = new ParticleSystem.MinMaxCurve(0.14f, 0.26f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(heavy ? 3.8f : 2.4f, heavy ? 7.6f : 5.0f);
        main.startSize = new ParticleSystem.MinMaxCurve(0.035f, heavy ? 0.085f : 0.06f);
        main.startColor = sparkColor;
        main.gravityModifier = 0.75f;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.stopAction = ParticleSystemStopAction.Destroy;

        var sizeOverLife = ps.sizeOverLifetime;
        sizeOverLife.enabled = true;
        sizeOverLife.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 1f, 1f, 0f));

        var emission = ps.emission;
        emission.rateOverTime = 0f;
        emission.SetBursts(new[] { new ParticleSystem.Burst(0f, (short)(heavy ? 18 : 10)) });

        var shape = ps.shape;
        shape.shapeType = ParticleSystemShapeType.Cone;
        shape.angle = 36f;
        shape.radius = 0.05f;

        var psr = fxRoot.GetComponent<ParticleSystemRenderer>();
        if (psr != null)
        {
            psr.sharedMaterial = GetOrCreateAdditiveSparkMaterial(sparkColor);
        }

        ps.Play();
        StartCoroutine(FadeAndDestroyImpactCore(core, fxRoot, heavy ? 0.14f : 0.10f));
    }

    private static readonly Dictionary<Color32, Material> _sSparkMaterialCache = new Dictionary<Color32, Material>();
    private static Texture2D _sSoftSparkTexture;
    private static Mesh _sSparkSphereMesh;
    private static Mesh _sSparkCubeMesh;

    private static GameObject CreateCachedSparkPrimitive(string goName, bool isSphere, Transform parent)
    {
        Mesh mesh = isSphere ? _sSparkSphereMesh : _sSparkCubeMesh;
        if (mesh == null)
        {
            var tmp = GameObject.CreatePrimitive(isSphere ? PrimitiveType.Sphere : PrimitiveType.Cube);
            var mfTmp = tmp.GetComponent<MeshFilter>();
            mesh = mfTmp != null ? mfTmp.sharedMesh : null;
            Destroy(tmp);
            if (isSphere) _sSparkSphereMesh = mesh;
            else _sSparkCubeMesh = mesh;
        }
        var go = new GameObject(goName);
        go.transform.SetParent(parent, false);
        var mf = go.AddComponent<MeshFilter>();
        mf.sharedMesh = mesh;
        go.AddComponent<MeshRenderer>();
        return go;
    }

    private static Texture2D GetOrCreateSoftSparkTexture()
    {
        if (_sSoftSparkTexture != null) return _sSoftSparkTexture;
        const int sz = 32;
        var tex = new Texture2D(sz, sz, TextureFormat.RGBA32, false);
        tex.wrapMode = TextureWrapMode.Clamp;
        float half = (sz - 1) * 0.5f;
        for (int y = 0; y < sz; y++)
        {
            for (int x = 0; x < sz; x++)
            {
                float dx = (x - half) / half;
                float dy = (y - half) / half;
                float r = Mathf.Sqrt(dx * dx + dy * dy);
                float a = Mathf.Clamp01(1f - r);
                a = a * a * a;
                tex.SetPixel(x, y, new Color(1f, 1f, 1f, a));
            }
        }
        tex.Apply(false, true);
        _sSoftSparkTexture = tex;
        return _sSoftSparkTexture;
    }

    private static Material GetOrCreateAdditiveSparkMaterial(Color color)
    {
        Color32 key = color;
        if (_sSparkMaterialCache.TryGetValue(key, out Material cached) && cached != null)
            return cached;

        Shader s = Shader.Find("Universal Render Pipeline/Unlit")
                   ?? Shader.Find("Sprites/Default");
        var m = new Material(s);
        Texture2D glowTex = GetOrCreateSoftSparkTexture();
        if (m.HasProperty("_BaseMap")) m.SetTexture("_BaseMap", glowTex);
        if (m.HasProperty("_MainTex")) m.SetTexture("_MainTex", glowTex);
        m.color = color;
        if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", color);
        if (m.HasProperty("_Surface")) m.SetFloat("_Surface", 1f);
        if (m.HasProperty("_Blend")) m.SetFloat("_Blend", 2f);
        if (m.HasProperty("_SrcBlend")) m.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
        if (m.HasProperty("_DstBlend")) m.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.One);
        if (m.HasProperty("_ZWrite")) m.SetFloat("_ZWrite", 0f);
        m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        m.renderQueue = 3100;
        _sSparkMaterialCache[key] = m;
        return m;
    }

    private static void ApplyAdditiveSparkMaterial(Renderer r, Color color)
    {
        if (r == null) return;
        r.sharedMaterial = GetOrCreateAdditiveSparkMaterial(color);
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        r.receiveShadows = false;
    }

    private IEnumerator FadeAndDestroyImpactCore(GameObject core, GameObject root, float flashDur)
    {
        float t = 0f;
        Vector3 startScale = root != null ? Vector3.one : Vector3.one;
        while (t < flashDur && core != null)
        {
            t += Time.deltaTime;
            float k = 1f - Mathf.Clamp01(t / flashDur);
            if (core != null) core.transform.localScale = Vector3.one * (0.35f * k + 0.02f);
            yield return null;
        }
        if (core != null) Destroy(core);
        if (root != null)
        {
            foreach (Transform ch in root.transform)
                if (ch != null) ch.gameObject.SetActive(false);
            Destroy(root, 0.35f);
        }
    }

    [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
    public void RPC_PlayAttackFx()
    {
        if (animator != null && _hasAttackParam) animator.SetTrigger(AttackTrigger);
    }

    [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
    public void RPC_BossTelegraph(byte patternByte, Vector3 centerPos, Vector3 dir, float duration)
    {
        if (!gameObject.activeInHierarchy) return;
        BossAttackPattern pattern = (BossAttackPattern)patternByte;
        if (animator != null)
        {
            // สั่งเล่นอนิเมชันเฉพาะของแต่ละท่าบอสใน BossGolemAnimator (ถ้ามี) หรือ Fallback ไป Trigger ทั่วไป
            if (pattern == BossAttackPattern.HeavyCleave && _hasHeavyCleaveParam)
                animator.SetTrigger(HeavyCleaveTrigger);
            else if (pattern == BossAttackPattern.ShockwaveSpinAoE && _hasShockwaveSpinParam)
                animator.SetTrigger(ShockwaveSpinTrigger);
            else if (pattern == BossAttackPattern.DarkVolleyAndCharge && _hasDarkVolleyParam)
                animator.SetTrigger(DarkVolleyTrigger);
            else if (_hasTelegraphParam)
                animator.SetTrigger(TelegraphTrigger);
            else if (_hasAttackParam)
                animator.SetTrigger(AttackTrigger);
        }
        StartCoroutine(TelegraphVisualRoutine(pattern, centerPos, dir, duration));
    }

    [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
    public void RPC_PlayBossShockwaveRelease(Vector3 centerPos, float maxRadius)
    {
        if (!gameObject.activeInHierarchy) return;
        StartCoroutine(BossShockwaveReleaseRoutine(centerPos, maxRadius));
    }

    private void CheckBossPhase2Transition()
    {
        if (!IsBoss || _bossPhase2Triggered || !IsSpawned || !Object.HasStateAuthority || !IsAlive) return;
        if (MaxHealth <= 0 || CurrentHealth > MaxHealth * 0.5f) return;

        _bossPhase2Triggered = true;
        RPC_AnnounceBossPhase2();
        RPC_PlayBossShockwaveRelease(transform.position, 6.8f);
    }

    [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
    public void RPC_AnnounceBossPhase2()
    {
        _bossPhase2Triggered = true;
        FloatingDamagePopup.SpawnWarning(
            transform.position + Vector3.up * 3.4f,
            GameLocalization.T("★ PHASE 2: ENRAGED! ★", "★ เฟส 2: บอสคลั่ง! ★"),
            new Color(1f, 0.22f, 0.16f, 1f),
            isBoss: true);
    }

    [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
    public void RPC_SpawnBossVolley(Vector3 origin, Vector3 aimDir, int damagePerOrb)
    {
        float[] spreadAngles = { -20f, 0f, 20f };
        for (int i = 0; i < spreadAngles.Length; i++)
        {
            Vector3 shotDir = Quaternion.Euler(0f, spreadAngles[i], 0f) * aimDir;
            BossDarkProjectile.Spawn(this, origin, shotDir, damagePerOrb);
        }
    }

    private void ClearBossTelegraphVisuals()
    {
        for (int i = 0; i < _activeTelegraphObjects.Count; i++)
        {
            if (_activeTelegraphObjects[i] != null)
                Destroy(_activeTelegraphObjects[i]);
        }
        _activeTelegraphObjects.Clear();
    }

    private IEnumerator TelegraphVisualRoutine(BossAttackPattern pattern, Vector3 centerPos, Vector3 dir, float duration)
    {
        ClearBossTelegraphVisuals();

        string castName = pattern switch
        {
            BossAttackPattern.HeavyCleave => "Heavy Cleave",
            BossAttackPattern.ShockwaveSpinAoE => "360° Shockwave",
            _ => "Dark Volley"
        };
        ActiveTelegraphName = castName;
        ActiveTelegraphDuration = Mathf.Max(0.05f, duration);
        ActiveTelegraphEndTime = Time.time + ActiveTelegraphDuration;

        string warnText = pattern switch
        {
            BossAttackPattern.HeavyCleave => "! HEAVY CLEAVE !",
            BossAttackPattern.ShockwaveSpinAoE => "! 360° SHOCKWAVE !",
            _ => "! DARK VOLLEY & CHARGE !"
        };
        FloatingDamagePopup.SpawnWarning(transform.position + Vector3.up * 3.1f, warnText, new Color(1f, 0.32f, 0.15f, 1f), isBoss: true);

        Vector3 flatDir = dir;
        flatDir.y = 0f;
        if (flatDir.sqrMagnitude < 0.001f) flatDir = transform.forward;
        else flatDir.Normalize();

        bool isPhase2 = MaxHealth > 0 && ((float)CurrentHealth / MaxHealth) <= 0.5f;
        float maxRadius = pattern == BossAttackPattern.ShockwaveSpinAoE ? (isPhase2 ? 7.4f : 6.2f) : (pattern == BossAttackPattern.HeavyCleave ? 2.65f : 2.8f);
        float diameter = maxRadius * 2f;
        Vector3 targetPos = pattern == BossAttackPattern.HeavyCleave
            ? centerPos + flatDir * 2.1f
            : centerPos;
        targetPos.y = SandboxWorldSpawner.SampleGroundY(targetPos, centerPos.y) + 0.06f;

        // 1) วงขอบเขตอันตรายสูงสุดแบบนิ่ง (Max-Range Danger Ring) เพื่อบอกระยะปลอดภัยให้ผู้เล่น Co-op อ่านจังหวะหลบ/Parry ได้แม่นยำ
        Color ringColor = pattern == BossAttackPattern.DarkVolleyAndCharge
            ? new Color(0.86f, 0.25f, 1f, 0.92f)
            : new Color(1f, 0.24f, 0.12f, 0.94f);
        LineRenderer borderRing = UrpMaterialHelper.CreateGroundCircleRing(
            null,
            "BossTelegraphBorder",
            targetPos,
            maxRadius,
            0.22f,
            ringColor,
            segments: 56,
            yHeight: 0.09f);
        if (borderRing != null) _activeTelegraphObjects.Add(borderRing.gameObject);

        // 2) แถบพุ่งชน / ฟันด้านหน้าสำหรับท่า HeavyCleave และ DarkVolleyAndCharge
        GameObject laneStrip = null;
        if (pattern != BossAttackPattern.ShockwaveSpinAoE)
        {
            float laneLen = pattern == BossAttackPattern.DarkVolleyAndCharge ? 6.8f : 4.6f;
            float laneWid = pattern == BossAttackPattern.DarkVolleyAndCharge ? 2.3f : 2.0f;
            laneStrip = GameObject.CreatePrimitive(PrimitiveType.Cube);
            laneStrip.name = "BossTelegraphLane";
            var lCol = laneStrip.GetComponent<Collider>();
            if (lCol != null) Destroy(lCol);
            Vector3 laneCenter = centerPos + flatDir * (laneLen * 0.5f);
            laneCenter.y = SandboxWorldSpawner.SampleGroundY(laneCenter, centerPos.y) + 0.07f;
            laneStrip.transform.position = laneCenter;
            laneStrip.transform.rotation = Quaternion.LookRotation(flatDir, Vector3.up);
            laneStrip.transform.localScale = new Vector3(laneWid, 0.03f, laneLen);
            Color laneColor = pattern == BossAttackPattern.DarkVolleyAndCharge
                ? new Color(0.78f, 0.16f, 0.96f, 0.42f)
                : new Color(1f, 0.34f, 0.10f, 0.45f);
            UrpMaterialHelper.ApplyTransparentColor(laneStrip.GetComponent<Renderer>(), laneColor);
            _activeTelegraphObjects.Add(laneStrip);
        }

        // 3) วงสีแดงภายในที่ขยายเต็มวงพอดีกับจังหวะลงท่า
        var disc = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        disc.name = "BossTelegraphFill";
        var col = disc.GetComponent<Collider>();
        if (col != null) Destroy(col);
        disc.transform.position = targetPos;
        disc.transform.localScale = new Vector3(0.5f, 0.02f, 0.5f);
        UrpMaterialHelper.ApplyTransparentColor(disc.GetComponent<Renderer>(), new Color(1f, 0.16f, 0.08f, 0.48f));
        _activeTelegraphObjects.Add(disc);

        float t = 0f;
        while (t < duration && disc != null)
        {
            t += Time.deltaTime;
            float progress = Mathf.Clamp01(t / Mathf.Max(0.05f, duration));
            float s = Mathf.Lerp(1.0f, diameter, progress);
            disc.transform.localScale = new Vector3(s, 0.02f, s);
            yield return null;
        }
        ClearBossTelegraphVisuals();
    }

    private IEnumerator BossShockwaveReleaseRoutine(Vector3 centerPos, float maxRadius)
    {
        var ring = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        ring.name = "BossShockwaveBurst";
        var col = ring.GetComponent<Collider>();
        if (col != null) Destroy(col);
        float burstY = SandboxWorldSpawner.SampleGroundY(centerPos, centerPos.y) + 0.10f;
        ring.transform.position = new Vector3(centerPos.x, burstY, centerPos.z);
        UrpMaterialHelper.ApplyTransparentColor(ring.GetComponent<Renderer>(), new Color(1f, 0.48f, 0.10f, 0.72f));

        float elapsed = 0f;
        while (elapsed < 0.30f && ring != null)
        {
            elapsed += Time.deltaTime;
            float s = Mathf.Lerp(1.5f, maxRadius * 2f, elapsed / 0.30f);
            ring.transform.localScale = new Vector3(s, 0.04f, s);
            yield return null;
        }
        if (ring != null) Destroy(ring);
    }

    private IEnumerator FlashRoutine()
    {
        _flashing = true;
        SetColor(Color.white);
        yield return new WaitForSeconds(0.1f);
        _flashing = false;
        if (hasRiggedModel && bodyRenderer != null)
        {
            // คืนค่า Material URP เดิมของโมเดล 3D Golem โดยไม่ทาสีทับพื้นผิว
            bodyRenderer.SetPropertyBlock(null);
        }
        else
        {
            RefreshVisuals();
        }
    }

    private void OnHealthChanged() { }

    private void OnStateChanged()
    {
        if (!IsSpawned) return;
        if (State == NpcState.Dead && !_deathAnimPlayed)
        {
            _deathAnimPlayed = true;
            // ปิด BodyCollider ก่อนเรียก onDeath เพื่อไม่ให้ Raycast ของบ่อกรดสไลม์ / Ground Decal ยิงชนตัวมอนที่เพิ่งตายแล้วลอยกลางอากาศ!
            if (BodyCollider != null) BodyCollider.enabled = false;
            if (animator != null)
            {
                animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                animator.speed = 1f;
                if (_hasIsDeadParam) animator.SetBool(IsDeadParam, true);
                if (_hasDieParam) animator.SetTrigger(DieTrigger);
                int deathHash = Animator.StringToHash("Base Layer.Death");
                if (animator.isActiveAndEnabled && animator.runtimeAnimatorController != null && animator.HasState(0, deathHash))
                    animator.CrossFadeInFixedTime(deathHash, 0.10f, 0, 0f);
            }
            onDeath?.Invoke();
            Died?.Invoke(this);
        }
        if (animator != null && _hasIsStaggeredParam)
        {
            animator.SetBool(IsStaggeredParam, State == NpcState.Staggered);
        }
        RefreshVisuals();
    }

    private void RefreshVisuals()
    {
        bool dead = State == NpcState.Dead;
        if (BodyCollider != null) BodyCollider.enabled = !dead;

        // สำหรับโมเดล 3D จริง (เช่น Boss Golem) ให้รักษาสีและ Texture URP เดิมเอาไว้
        if (hasRiggedModel) return;

        if (IsBoss)
        {
            SetColor(dead ? new Color(0.22f, 0.18f, 0.20f)
                : State == NpcState.Staggered ? new Color(1.0f, 0.85f, 0.18f)
                : State == NpcState.Attacking ? new Color(1.0f, 0.15f, 0.08f)
                : State == NpcState.Chasing ? new Color(0.88f, 0.12f, 0.22f)
                : new Color(0.62f, 0.08f, 0.18f));
        }
        else
        {
            SetColor(dead ? new Color(0.35f, 0.35f, 0.35f)
                : State == NpcState.Staggered ? new Color(1.0f, 0.85f, 0.18f)
                : State == NpcState.Attacking ? new Color(0.95f, 0.2f, 0.2f)
                : State == NpcState.Chasing ? new Color(0.95f, 0.55f, 0.15f)
                : State == NpcState.Returning ? new Color(0.4f, 0.7f, 0.95f)
                : new Color(0.85f, 0.3f, 0.3f));
        }
    }

    private void SetColor(Color c)
    {
        if (bodyRenderer == null) return;
        UrpMaterialHelper.EnsureValidUrpMaterial(bodyRenderer);
        bodyRenderer.GetPropertyBlock(_mpb);
        _mpb.SetColor(BaseColorId, c);
        _mpb.SetColor(ColorId, c);
        bodyRenderer.SetPropertyBlock(_mpb);
    }

    // ------------------------------------------------------------------ หลอดเลือดลอยเหนือหัวมอนสเตอร์และป้ายลอบสังหาร

    // หลอดเลือดและป้ายสถานะ (Stagger / Stealth Backstab) ย้ายไปแสดงผ่าน uGUI (EnemyWorldHealthBar และ BossHudUI) ทั้งหมดแล้ว — Zero OnGUI

    /// <summary>
    /// วาดเส้นขอบเขตโซนลาดตระเวนส่วนตัว (สีฟ้า), ระยะตรวจจับ (สีเหลือง), และระยะ Leash กลับบ้าน (สีแดง) ในหน้าต่าง Scene View
    /// </summary>
    private void OnDrawGizmosSelected()
    {
        Vector3 anchor = PersonalZoneAnchor;
        Gizmos.color = new Color(0.20f, 0.85f, 1.0f, 0.75f);
        Gizmos.DrawWireSphere(anchor, PatrolRadius);
        Gizmos.color = new Color(1.0f, 0.85f, 0.20f, 0.45f);
        Gizmos.DrawWireSphere(transform.position, aggroRadius);
        Gizmos.color = new Color(1.0f, 0.25f, 0.20f, 0.25f);
        Gizmos.DrawWireSphere(anchor, leashRadius);
    }
}
