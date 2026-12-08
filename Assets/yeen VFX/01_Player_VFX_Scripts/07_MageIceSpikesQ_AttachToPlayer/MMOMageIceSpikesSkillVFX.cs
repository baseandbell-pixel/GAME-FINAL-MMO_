using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

/// <summary>
/// AAA Mage Skill Q VFX: Arcane Frost Nova &amp; Erupting 2-Ring 3D Ice Spires (4 Layers)
/// Designed for Unity 6 (URP) — works standalone (Key Q / Animator Sync) and auto-wires to Elara Skill1 via YeenVFXAutoIntegrator.
/// - Layer 1: Frost Rune Circle &amp; 12 Ground Ice Cracks (0.00s - 1.45s, Horizontal Billboard, Size 8.4, HDR 4.2x, RotY 45 deg/s)
/// - Layer 2: 20x 3D Hexagonal Ice Spires (8 inner @ R=2.15 tilt 18 deg + 12 outer @ R=3.75 tilt 28 deg, +0.05s stagger)
///            each raycasted to real ground and animated via IceSpireAnimationRunner (0.11s Ease-Out Overshoot -> 1.15s hold -> 0.28s melt)
/// - Layer 3: 34 Bouncing 3D Ice Shards (Collision3D Bounce 0.52 / Dampen 0.22) + 42 Frost Wind Streaks (HDR 4.6x)
/// - Layer 4: Sub-Zero Shockwave (Size 9.5, Burst 2) + 24 Lingering Glacial Mist puffs (Alpha Blend)
/// </summary>
[AddComponentMenu("yeen VFX/34. [Player] จอมเวทย์สกิล Q แท่นน้ำแข็งพุ่งแทงรอบตัว 4 เลเยอร์ (Mage Ice Spikes Q)")]
public class MMOMageIceSpikesSkillVFX : MonoBehaviour
{
    [Serializable]
    public class SkillAnimSyncRule
    {
        public string animatorStateName = "SkillQ";
        public int layerIndex = 0;

        [Range(0f, 1f)]
        public float triggerNormalizedTime = 0.25f;

        [NonSerialized] public int lastTriggeredLoop = -1;
    }

    [Header("1. Prefabs & 3D Ice Spire Assets")]
    [Tooltip("Prefab 1 (Layer 1): VFX_IceSkillQ_FrostAnticipation.prefab")]
    public GameObject frostAnticipationPrefab;

    [Tooltip("Prefab 2 (Layer 3 & 4): VFX_IceSkillQ_EruptionBurst.prefab")]
    public GameObject eruptionBurstPrefab;

    [Tooltip("3D Hexagonal Jagged Ice Spire Mesh (13 verts, 18 tris, pivot at base)")]
    public Mesh jaggedIceSpireMesh;

    [Tooltip("URP Lit + Emission Ice Spire Material (M_GlacialIceSpire3D.mat)")]
    public Material glacialIceSpireMaterial;

    [Header("2. 2-Ring 3D Ice Spikes Geometry & Timing")]
    public float anticipationDelay = 0.14f;
    public int innerRingCount = 8;
    public float innerRingRadius = 2.15f;
    public float innerOutwardTiltDeg = 18f;
    public float innerBaseHeightScale = 1.05f;

    public int outerRingCount = 12;
    public float outerRingRadius = 3.75f;
    public float outerOutwardTiltDeg = 28f;
    public float outerBaseHeightScale = 1.35f;
    public float outerRingStaggerDelay = 0.05f;

    public float spikeRiseDuration = 0.11f;
    public float spikeHoldDuration = 1.15f;
    public float spikeMeltDuration = 0.28f;
    public float castCooldown = 1.6f;

    [Header("3. Ground Raycast & Micro Camera Shake")]
    public LayerMask groundLayer = ~(1 << 2);
    public float raycastUpOffset = 4.5f;
    public float raycastMaxDistance = 16.0f;
    public float groundSurfaceOffset = 0.04f;

    public bool enableCameraShake = true;
    public float shakeDuration = 0.22f;
    public float shakeMagnitude = 0.14f;
    public float shakeMaxDistance = 30f;

    [Header("4. Auto-Animator Sync (Read-Only FBX Support)")]
    public Animator targetAnimator;
    public bool enableAutoAnimatorSync = true;
    public List<SkillAnimSyncRule> skillSyncRules = new List<SkillAnimSyncRule>
    {
        new SkillAnimSyncRule { animatorStateName = "SkillQ", layerIndex = 0, triggerNormalizedTime = 0.25f },
        new SkillAnimSyncRule { animatorStateName = "CastQ", layerIndex = 0, triggerNormalizedTime = 0.25f }
    };

    [Header("5. Test Key [Q] & Top-Left OnGUI HUD")]
    public bool enableTestHotkey = true;
    public KeyCode testSkillKey = KeyCode.Q;
    public bool showDebugHUD = true;

    // Runtime state
    private Collider[] _selfColliders;
    private float _lastCastTime = -99f;
    private int _castCount;
    private string _statusText = "Ready (Press Q)";
    private Coroutine _shakeCoroutine;
    private Vector3 _appliedShakeOffset = Vector3.zero;

    // Shared runtime fallback assets
    private static Mesh _rtSpireMesh;
    private static Mesh _rtShardMesh;
    private static Texture2D _rtRuneTex;
    private static Texture2D _rtShockTex;
    private static Texture2D _rtSparkTex;
    private static Texture2D _rtMistTex;
    private static Material _rtSpireLitMat;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        _rtSpireMesh = null;
        _rtShardMesh = null;
        _rtRuneTex = null;
        _rtShockTex = null;
        _rtSparkTex = null;
        _rtMistTex = null;
        _rtSpireLitMat = null;
    }

    private void Awake()
    {
        if (targetAnimator == null)
            targetAnimator = GetComponent<Animator>() ?? GetComponentInChildren<Animator>();

        _selfColliders = GetComponentsInChildren<Collider>(true);
    }

    private void OnDisable()
    {
        ResetCameraShake();
    }

    private void Update()
    {
        if (enableAutoAnimatorSync && targetAnimator != null && targetAnimator.isActiveAndEnabled && targetAnimator.runtimeAnimatorController != null)
        {
            EvaluateAutoAnimatorSync();
        }

        if (enableTestHotkey && WasKeyPressedDown(testSkillKey))
        {
            CastIceSpikesSkillQ();
        }
    }

#if UNITY_EDITOR
    private void OnGUI()
    {
        if (!showDebugHUD) return;

        const float width = 395f;
        const float height = 104f;
        Rect panel = new Rect(14f, 14f, width, height);

        Color prev = GUI.color;
        GUI.color = new Color(0.03f, 0.10f, 0.20f, 0.84f);
        GUI.Box(panel, GUIContent.none);
        GUI.color = prev;

        GUILayout.BeginArea(new Rect(panel.x + 10f, panel.y + 8f, panel.width - 20f, panel.height - 16f));
        GUIStyle title = new GUIStyle(GUI.skin.label) { fontStyle = FontStyle.Bold };
        title.normal.textColor = new Color(0.45f, 0.90f, 1f);
        GUILayout.Label($"[Mage Skill Q] Arcane Frost Nova & 20 Ice Spires", title);
        GUILayout.Label($"สถานะ: {_statusText} | ร่ายแล้ว: {_castCount} ครั้ง");
        GUILayout.Label($"วงใน: {innerRingCount} แท่ง (R={innerRingRadius:0.0}m) | วงนอก: {outerRingCount} แท่ง (R={outerRingRadius:0.0}m)");
        GUILayout.Label($"ทดสอบ: กดปุ่ม [{testSkillKey}] หรือเล่นท่า 'SkillQ' / 'CastQ'");
        GUILayout.EndArea();
    }
#endif

    // =========================================================================
    // PUBLIC API & LIVE-GAME CONFIG
    // =========================================================================

    public void ConfigureForLiveMageSkillQ(bool isLocalOwner)
    {
        enableTestHotkey = false; // PlayerSkillController เป็นตัวรับปุ่ม Q และตรวจ Cooldown/SafeZone เอง
        enableAutoAnimatorSync = false;
        showDebugHUD = false;
        enableCameraShake = false; // ใช้ระบบ Action Camera Shake ของ PlayerFollowCamera แทน (กันกล้องสั่นตีกัน)
        castCooldown = 0.25f;
    }

    /// <summary>Animation Event callback</summary>
    public void AnimEvent_CastIceSpikesQ()
    {
        CastIceSpikesSkillQ(1.0f);
    }

    [ContextMenu("ทดสอบร่ายสกิล Q แท่นน้ำแข็งรอบตัว")]
    public void CastIceSpikesSkillQ()
    {
        CastIceSpikesSkillQ(1.0f);
    }

    public void CastIceSpikesSkillQ(float empoweredScaleMultiplier)
    {
        if (Time.time - _lastCastTime < castCooldown) return;
        _lastCastTime = Time.time;

        _castCount++;
        _statusText = "Casting Frost Nova -> Erupting Spires!";
        StartCoroutine(CoCastIceSpikesSequence(Mathf.Clamp(empoweredScaleMultiplier, 0.75f, 1.5f)));
    }

    // =========================================================================
    // 4-LAYER CASTING SEQUENCE (GROUND RAYCAST + 2-RING 20 SPIRES)
    // =========================================================================

    private IEnumerator CoCastIceSpikesSequence(float scaleMult)
    {
        Vector3 casterOrigin = transform.position;
        Vector3 centerPos = casterOrigin;
        Vector3 centerNormal = Vector3.up;

        if (TryRaycastGround(casterOrigin, out Vector3 hitPt, out Vector3 hitNorm))
        {
            centerPos = hitPt + hitNorm * groundSurfaceOffset;
            centerNormal = hitNorm;
        }

        Quaternion groundRot = Quaternion.FromToRotation(Vector3.up, centerNormal);

        // Layer 1: Frost Rune Circle & 12 Ground Ice Cracks (0.00s - 1.45s)
        GameObject anticipationObj = frostAnticipationPrefab != null
            ? Instantiate(frostAnticipationPrefab, centerPos, groundRot)
            : CreateRuntimeAnticipationFallback(centerPos, groundRot);

        if (Mathf.Abs(scaleMult - 1f) > 0.01f)
            anticipationObj.transform.localScale = Vector3.one * scaleMult;
        RestartAllPS(anticipationObj);
        Destroy(anticipationObj, 2.0f);

        // Wait anticipation beat (0.14s) before spires erupt
        if (anticipationDelay > 0f)
            yield return new WaitForSeconds(anticipationDelay);

        // Layer 3 & 4: Bouncing 3D Ice Shards + Frost Wind Streaks + Sub-Zero Shockwave + Glacial Mist
        GameObject burstObj = eruptionBurstPrefab != null
            ? Instantiate(eruptionBurstPrefab, centerPos, groundRot)
            : CreateRuntimeEruptionBurstFallback(centerPos, groundRot);

        if (Mathf.Abs(scaleMult - 1f) > 0.01f)
            burstObj.transform.localScale = Vector3.one * scaleMult;
        RestartAllPS(burstObj);
        Destroy(burstObj, 3.2f);

        // Layer 2: Inner Ring (8 spires @ R=2.15, tilt 18 deg, height 1.05)
        SpawnIceSpikeRing(centerPos, innerRingCount, innerRingRadius * scaleMult, innerOutwardTiltDeg, innerBaseHeightScale * scaleMult, 0f);

        // Micro Camera Shake on inner ring eruption
        if (enableCameraShake)
            TriggerMicroCameraShake(centerPos);

        // Stagger 0.05s then Outer Ring (12 spires @ R=3.75, tilt 28 deg, height 1.35)
        if (outerRingStaggerDelay > 0f)
            yield return new WaitForSeconds(outerRingStaggerDelay);

        SpawnIceSpikeRing(centerPos, outerRingCount, outerRingRadius * scaleMult, outerOutwardTiltDeg, outerBaseHeightScale * scaleMult, 15f);
        _statusText = "Ice Spires Frozen -> Melting...";
    }

    private void SpawnIceSpikeRing(Vector3 centerPos, int count, float radius, float outwardTiltDeg, float baseHeightScale, float angleOffsetDeg)
    {
        EnsureSpireAssetsReady();
        Mesh meshToUse = jaggedIceSpireMesh != null ? jaggedIceSpireMesh : _rtSpireMesh;
        Material matToUse = glacialIceSpireMaterial != null ? glacialIceSpireMaterial : _rtSpireLitMat;

        for (int i = 0; i < count; i++)
        {
            float baseDeg = angleOffsetDeg + (360f / Mathf.Max(1, count)) * i + UnityEngine.Random.Range(-6f, 6f);
            float rad = baseDeg * Mathf.Deg2Rad;
            Vector3 radialDir = new Vector3(Mathf.Cos(rad), 0f, Mathf.Sin(rad));
            Vector3 samplePos = centerPos + radialDir * radius;

            // Independent per-spire ground raycast (handles hills & stairs accurately)
            Vector3 spirePos = samplePos;
            Vector3 spireNormal = Vector3.up;
            if (TryRaycastGround(samplePos, out Vector3 hitPt, out Vector3 hitNorm))
            {
                spirePos = hitPt;
                spireNormal = hitNorm;
            }

            // Align to ground normal, tilt outward away from caster, then add natural crystal yaw
            Quaternion baseAlign = Quaternion.FromToRotation(Vector3.up, spireNormal);
            Vector3 tangentAxis = Vector3.Cross(spireNormal, radialDir).normalized;
            if (tangentAxis.sqrMagnitude < 0.001f) tangentAxis = Vector3.right;
            Quaternion tiltRot = Quaternion.AngleAxis(outwardTiltDeg + UnityEngine.Random.Range(-4f, 4f), tangentAxis);
            Quaternion twistRot = Quaternion.AngleAxis(UnityEngine.Random.Range(0f, 360f), Vector3.up);

            GameObject spireGo = new GameObject($"IceSpire_R{radius:0.0}_{i + 1}");
            spireGo.transform.position = spirePos;
            spireGo.transform.rotation = tiltRot * baseAlign * twistRot;

            MeshFilter mf = spireGo.AddComponent<MeshFilter>();
            mf.sharedMesh = meshToUse;
            MeshRenderer mr = spireGo.AddComponent<MeshRenderer>();
            mr.sharedMaterial = matToUse;
            mr.shadowCastingMode = ShadowCastingMode.Off; // ปิดเงาไดนามิกบนแท่งน้ำแข็งชั่วคราว (ลด Shadow Draw Calls 20 แท่ง/ร่าย)
            mr.receiveShadows = false;

            float widthScale = UnityEngine.Random.Range(0.78f, 1.24f);
            float heightScale = baseHeightScale * UnityEngine.Random.Range(0.84f, 1.22f);

            IceSpireAnimationRunner runner = spireGo.AddComponent<IceSpireAnimationRunner>();
            runner.Initialize(
                targetScale: new Vector3(widthScale, heightScale, widthScale),
                riseDuration: spikeRiseDuration,
                holdDuration: spikeHoldDuration + UnityEngine.Random.Range(-0.08f, 0.12f),
                meltDuration: spikeMeltDuration);
        }
    }

    // =========================================================================
    // GROUND RAYCAST, AUTO-ANIMATOR SYNC & MICRO CAMERA SHAKE
    // =========================================================================

    private bool TryRaycastGround(Vector3 refPos, out Vector3 hitPoint, out Vector3 hitNormal)
    {
        Vector3 origin = refPos + Vector3.up * raycastUpOffset;
        RaycastHit[] hits = Physics.RaycastAll(origin, Vector3.down, raycastMaxDistance, groundLayer, QueryTriggerInteraction.Ignore);

        float closest = float.MaxValue;
        bool found = false;
        hitPoint = refPos;
        hitNormal = Vector3.up;

        for (int i = 0; i < hits.Length; i++)
        {
            Collider col = hits[i].collider;
            if (col == null || IsSelfCollider(col)) continue;

            if (hits[i].distance < closest)
            {
                closest = hits[i].distance;
                hitPoint = hits[i].point;
                hitNormal = hits[i].normal;
                found = true;
            }
        }

        return found;
    }

    private bool IsSelfCollider(Collider col)
    {
        if (col == null) return false;
        if (col.transform.IsChildOf(transform)) return true;
        if (_selfColliders != null)
        {
            for (int i = 0; i < _selfColliders.Length; i++)
                if (_selfColliders[i] == col) return true;
        }
        return false;
    }

    private void EvaluateAutoAnimatorSync()
    {
        if (skillSyncRules == null || skillSyncRules.Count == 0) return;

        for (int i = 0; i < skillSyncRules.Count; i++)
        {
            SkillAnimSyncRule rule = skillSyncRules[i];
            if (rule == null || string.IsNullOrEmpty(rule.animatorStateName)) continue;
            if (rule.layerIndex < 0 || rule.layerIndex >= targetAnimator.layerCount) continue;

            AnimatorStateInfo info = targetAnimator.GetCurrentAnimatorStateInfo(rule.layerIndex);
            bool inState = info.IsName(rule.animatorStateName) || info.IsName("Base Layer." + rule.animatorStateName);

            if (!inState && targetAnimator.IsInTransition(rule.layerIndex))
            {
                AnimatorStateInfo next = targetAnimator.GetNextAnimatorStateInfo(rule.layerIndex);
                if (next.IsName(rule.animatorStateName) || next.IsName("Base Layer." + rule.animatorStateName))
                {
                    info = next;
                    inState = true;
                }
            }

            if (!inState)
            {
                rule.lastTriggeredLoop = -1;
                continue;
            }

            int loop = Mathf.FloorToInt(info.normalizedTime);
            float frac = info.normalizedTime - loop;
            if (frac >= rule.triggerNormalizedTime && rule.lastTriggeredLoop != loop)
            {
                rule.lastTriggeredLoop = loop;
                CastIceSpikesSkillQ(1.0f);
            }
        }
    }

    private void TriggerMicroCameraShake(Vector3 impactPos)
    {
        Camera cam = Camera.main;
        if (cam == null) return;
        float dist = Vector3.Distance(cam.transform.position, impactPos);
        if (dist > shakeMaxDistance) return;

        float strength = shakeMagnitude * Mathf.Clamp01(1f - dist / Mathf.Max(0.01f, shakeMaxDistance));
        if (strength <= 0.001f) return;

        if (_shakeCoroutine != null)
        {
            StopCoroutine(_shakeCoroutine);
            ResetCameraShake();
        }
        _shakeCoroutine = StartCoroutine(CoMicroShake(cam, shakeDuration, strength));
    }

    private IEnumerator CoMicroShake(Camera cam, float duration, float strength)
    {
        float elapsed = 0f;
        while (elapsed < duration && cam != null)
        {
            cam.transform.localPosition -= _appliedShakeOffset;
            float decay = 1f - elapsed / Mathf.Max(0.001f, duration);
            Vector3 off = UnityEngine.Random.insideUnitSphere * (strength * decay * decay);
            off.z *= 0.25f;
            _appliedShakeOffset = off;
            cam.transform.localPosition += _appliedShakeOffset;
            elapsed += Time.deltaTime;
            yield return null;
        }
        ResetCameraShake();
        _shakeCoroutine = null;
    }

    private void ResetCameraShake()
    {
        Camera cam = Camera.main;
        if (cam != null && _appliedShakeOffset.sqrMagnitude > 0f)
            cam.transform.localPosition -= _appliedShakeOffset;
        _appliedShakeOffset = Vector3.zero;
    }

    // =========================================================================
    // DUAL INPUT SYSTEM (KEY Q)
    // =========================================================================

    private static bool WasKeyPressedDown(KeyCode kc)
    {
        bool pressed = false;
#if ENABLE_INPUT_SYSTEM
        Keyboard kb = Keyboard.current;
        if (kb != null && TryMapKey(kc, out Key key) && kb[key].wasPressedThisFrame)
            pressed = true;
#endif
#if ENABLE_LEGACY_INPUT_MANAGER
        if (!pressed && Input.GetKeyDown(kc))
            pressed = true;
#endif
        return pressed;
    }

#if ENABLE_INPUT_SYSTEM
    private static bool TryMapKey(KeyCode kc, out Key key)
    {
        if (kc == KeyCode.Q) { key = Key.Q; return true; }
        if (Enum.TryParse(kc.ToString(), true, out Key parsed)) { key = parsed; return true; }
        key = Key.None;
        return false;
    }
#endif

    // =========================================================================
    // PROCEDURAL 3D MESHES (HEXAGONAL SPIRE: 13 VERTS / 18 TRIS, PIVOT AT BASE)
    // =========================================================================

    public static Mesh CreateJaggedIceSpire3DMesh(string meshName = "Mesh_JaggedIceSpire3D")
    {
        // 13 vertices: 0..5 bottom hex ring (y=-0.15), 6..11 mid-upper jagged hex ring (y=1.10..1.32), 12 sharp apex (y=2.35)
        // 18 triangles: 12 side-wall lower tris (6 quads) + 6 upper pyramid tris meeting apex
        Vector3[] verts = new Vector3[13];
        Vector2[] uvs = new Vector2[13];

        float[] baseRadii = { 0.44f, 0.39f, 0.46f, 0.41f, 0.45f, 0.38f };
        float[] midRadii  = { 0.28f, 0.22f, 0.31f, 0.24f, 0.29f, 0.21f };
        float[] midHeights = { 1.15f, 1.28f, 1.12f, 1.32f, 1.18f, 1.25f };

        for (int i = 0; i < 6; i++)
        {
            float ang = i * 60f * Mathf.Deg2Rad;
            float c = Mathf.Cos(ang);
            float s = Mathf.Sin(ang);

            verts[i] = new Vector3(c * baseRadii[i], -0.15f, s * baseRadii[i]);
            uvs[i] = new Vector2(i / 6f, 0f);

            float midAng = ang + 0.14f; // slight crystal facet twist
            verts[6 + i] = new Vector3(Mathf.Cos(midAng) * midRadii[i], midHeights[i], Mathf.Sin(midAng) * midRadii[i]);
            uvs[6 + i] = new Vector2(i / 6f, 0.55f);
        }

        verts[12] = new Vector3(0.02f, 2.35f, -0.01f); // Sharp jagged tip
        uvs[12] = new Vector2(0.5f, 1f);

        int[] tris = new int[18 * 3];
        int t = 0;
        for (int i = 0; i < 6; i++)
        {
            int next = (i + 1) % 6;
            int b0 = i;
            int b1 = next;
            int m0 = 6 + i;
            int m1 = 6 + next;

            // Lower hex facet (2 tris)
            tris[t++] = b0; tris[t++] = m0; tris[t++] = b1;
            tris[t++] = b1; tris[t++] = m0; tris[t++] = m1;

            // Upper apex facet (1 tri)
            tris[t++] = m0; tris[t++] = 12; tris[t++] = m1;
        }

        Mesh mesh = new Mesh { name = meshName };
        mesh.vertices = verts;
        mesh.uv = uvs;
        mesh.triangles = tris;
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        return mesh;
    }

    public static Mesh CreateIceCrystalShard3DMesh(string meshName = "Mesh_IceCrystalShard3D")
    {
        // Sharp 6-vertex crystalline octahedron-like ice shard
        Vector3[] verts =
        {
            new Vector3(0f, 0.24f, 0f),     // Top tip
            new Vector3(0.11f, 0.02f, 0.04f),
            new Vector3(-0.04f, 0.01f, 0.12f),
            new Vector3(-0.12f, -0.02f, -0.03f),
            new Vector3(0.05f, 0.01f, -0.10f),
            new Vector3(0f, -0.18f, 0f)     // Bottom tip
        };

        int[] tris =
        {
            0,1,2, 0,2,3, 0,3,4, 0,4,1,
            5,2,1, 5,3,2, 5,4,3, 5,1,4
        };

        Mesh mesh = new Mesh { name = meshName };
        mesh.vertices = verts;
        mesh.triangles = tris;
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        return mesh;
    }

    // =========================================================================
    // PROCEDURAL FROST TEXTURES (4 TEXTURES SHARED BY GENERATOR & RUNTIME)
    // =========================================================================

    public static Texture2D GenerateFrostRuneAndCracksTexture(int size = 512)
    {
        Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
        Color[] px = new Color[size * size];

        for (int y = 0; y < size; y++)
        {
            float ny = (y + 0.5f) / size;
            float dy = (ny - 0.5f) * 2f;
            for (int x = 0; x < size; x++)
            {
                float nx = (x + 0.5f) / size;
                float dx = (nx - 0.5f) * 2f;
                float r = Mathf.Sqrt(dx * dx + dy * dy);
                if (r > 1f) { px[y * size + x] = Color.clear; continue; }

                float ang = Mathf.Atan2(dy, dx);

                // Outer & inner frost rune rings
                float ring1 = Mathf.Exp(-Mathf.Pow((r - 0.88f) / 0.024f, 2f));
                float ring2 = Mathf.Exp(-Mathf.Pow((r - 0.54f) / 0.022f, 2f)) * 0.90f;

                // 6-pointed snowflake star inside
                float hexWave = Mathf.Abs(Mathf.Cos(ang * 3f));
                float starR = 0.22f + 0.34f * Mathf.Pow(hexWave, 2.2f);
                float snowflake = Mathf.Exp(-Mathf.Pow((r - starR) / 0.024f, 2f)) * (r < 0.60f ? 1f : 0f);
                float spokes6 = Mathf.Pow(Mathf.Abs(Mathf.Cos(ang * 3f)), 24f) * (1f - SmoothStep(0.55f, 0.88f, r)) * 0.85f;

                // 12 jagged radial ice cracks using Perlin Noise angular jitter
                float jitter = (Mathf.PerlinNoise(nx * 10f + 2.1f, ny * 10f + 4.3f) - 0.5f) * 0.24f;
                float crack12 = Mathf.Pow(Mathf.Abs(Mathf.Cos((ang + jitter) * 6f)), 32f);
                float crackMask = SmoothStep(0.14f, 0.26f, r) * (1f - SmoothStep(0.78f, 0.98f, r));
                float cracks = crack12 * crackMask * 0.95f;

                float alpha = Mathf.Clamp01(ring1 + ring2 + snowflake + spokes6 + cracks);
                Color col = Color.Lerp(new Color(0.22f, 0.78f, 1f), new Color(0.90f, 0.98f, 1f), Mathf.Clamp01(ring1 * 0.75f + snowflake * 0.65f));
                px[y * size + x] = new Color(col.r, col.g, col.b, alpha);
            }
        }

        tex.SetPixels(px);
        tex.Apply();
        return tex;
    }

    public static Texture2D GenerateGlacialShockwaveRingTexture(int size = 256)
    {
        Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
        Color[] px = new Color[size * size];

        for (int y = 0; y < size; y++)
        {
            float dy = ((y + 0.5f) / size - 0.5f) * 2f;
            for (int x = 0; x < size; x++)
            {
                float dx = ((x + 0.5f) / size - 0.5f) * 2f;
                float r = Mathf.Sqrt(dx * dx + dy * dy);
                if (r > 1f) { px[y * size + x] = Color.clear; continue; }

                float sharpRim = Mathf.Exp(-Mathf.Pow((r - 0.84f) / 0.042f, 2f));
                float innerTrail = SmoothStep(0.54f, 0.84f, r) * (1f - SmoothStep(0.84f, 0.96f, r)) * 0.65f;
                float alpha = Mathf.Clamp01(sharpRim + innerTrail);
                px[y * size + x] = new Color(0.55f, 0.92f, 1f, alpha);
            }
        }

        tex.SetPixels(px);
        tex.Apply();
        return tex;
    }

    public static Texture2D GenerateFrostSparkGlowTexture(int size = 128)
    {
        Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
        Color[] px = new Color[size * size];

        for (int y = 0; y < size; y++)
        {
            float dy = ((y + 0.5f) / size - 0.5f) * 2f;
            for (int x = 0; x < size; x++)
            {
                float dx = ((x + 0.5f) / size - 0.5f) * 2f;
                float r = Mathf.Sqrt(dx * dx + dy * dy);
                float alpha = Mathf.Clamp01((Mathf.Exp(-r * r * 6f) * 0.8f + Mathf.Exp(-r * r * 24f) * 0.85f) * (1f - SmoothStep(0.78f, 1f, r)));
                px[y * size + x] = new Color(0.88f, 0.98f, 1f, alpha);
            }
        }

        tex.SetPixels(px);
        tex.Apply();
        return tex;
    }

    public static Texture2D GenerateSubZeroMistCloudTexture(int size = 256)
    {
        Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
        Color[] px = new Color[size * size];

        for (int y = 0; y < size; y++)
        {
            float ny = (y + 0.5f) / size;
            float dy = (ny - 0.5f) * 2f;
            for (int x = 0; x < size; x++)
            {
                float nx = (x + 0.5f) / size;
                float dx = (nx - 0.5f) * 2f;
                float r = Mathf.Sqrt(dx * dx + dy * dy);
                if (r >= 1f) { px[y * size + x] = Color.clear; continue; }

                float mask = Mathf.Pow(1f - r, 1.75f);
                float n1 = Mathf.PerlinNoise(nx * 4.5f + 1.2f, ny * 4.5f + 3.1f);
                float n2 = Mathf.PerlinNoise(nx * 9.0f + 5.7f, ny * 9.0f + 2.4f);
                float alpha = Mathf.Clamp01((n1 * 0.65f + n2 * 0.35f) * 1.4f * mask);
                px[y * size + x] = new Color(0.75f, 0.94f, 1f, alpha);
            }
        }

        tex.SetPixels(px);
        tex.Apply();
        return tex;
    }

    // =========================================================================
    // RUNTIME FALLBACK PREFAB BUILDERS (WORKS EVEN BEFORE CLICKING MENU 34)
    // =========================================================================

    private static void EnsureSpireAssetsReady()
    {
        if (_rtSpireMesh == null) _rtSpireMesh = CreateJaggedIceSpire3DMesh();
        if (_rtShardMesh == null) _rtShardMesh = CreateIceCrystalShard3DMesh();
        if (_rtSpireLitMat == null)
        {
            Shader s = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            _rtSpireLitMat = new Material(s);
            if (_rtSpireLitMat.HasProperty("_BaseColor")) _rtSpireLitMat.SetColor("_BaseColor", new Color(0.42f, 0.86f, 1f, 1f));
            if (_rtSpireLitMat.HasProperty("_Smoothness")) _rtSpireLitMat.SetFloat("_Smoothness", 0.92f);
            if (_rtSpireLitMat.HasProperty("_Metallic")) _rtSpireLitMat.SetFloat("_Metallic", 0.15f);
            if (_rtSpireLitMat.HasProperty("_EmissionColor")) _rtSpireLitMat.SetColor("_EmissionColor", new Color(0.24f * 1.85f, 0.78f * 1.85f, 1f * 1.85f, 1f));
            _rtSpireLitMat.EnableKeyword("_EMISSION");
        }
    }

    private GameObject CreateRuntimeAnticipationFallback(Vector3 pos, Quaternion rot)
    {
        if (_rtRuneTex == null) _rtRuneTex = GenerateFrostRuneAndCracksTexture(256);
        Material mat = CreateRuntimeParticleMat(true, new Color(0.24f * 4.2f, 0.82f * 4.2f, 1f * 4.2f, 1f), _rtRuneTex);

        GameObject root = new GameObject("VFX_IceSkillQ_FrostAnticipation_Fallback");
        root.transform.SetPositionAndRotation(pos, rot);
        ParticleSystem ps = CreateStoppedPS(root.transform, "L1_Anticipation_FrostRuneCircle");
        var m = ps.main;
        m.duration = 1.50f; m.loop = false; m.playOnAwake = false;
        m.startLifetime = 1.45f; m.startSpeed = 0f; m.startSize = 8.4f;
        var em = ps.emission; em.rateOverTime = 0f; em.SetBursts(new[] { new ParticleSystem.Burst(0f, 1) });
        var sh = ps.shape; sh.enabled = false;
        var rotMod = ps.rotationOverLifetime; rotMod.enabled = true; rotMod.separateAxes = true;
        rotMod.y = 45f * Mathf.Deg2Rad; rotMod.z = 45f * Mathf.Deg2Rad;
        var ren = ps.GetComponent<ParticleSystemRenderer>();
        ren.renderMode = ParticleSystemRenderMode.HorizontalBillboard; ren.material = mat;
        return root;
    }

    private GameObject CreateRuntimeEruptionBurstFallback(Vector3 pos, Quaternion rot)
    {
        EnsureSpireAssetsReady();
        if (_rtShockTex == null) _rtShockTex = GenerateGlacialShockwaveRingTexture(128);
        if (_rtSparkTex == null) _rtSparkTex = GenerateFrostSparkGlowTexture(128);
        if (_rtMistTex == null) _rtMistTex = GenerateSubZeroMistCloudTexture(128);

        Material streakMat = CreateRuntimeParticleMat(true, new Color(0.85f * 4.6f, 0.96f * 4.6f, 1f * 4.6f, 1f), _rtSparkTex);
        Material shockMat = CreateRuntimeParticleMat(true, new Color(0.18f * 3.6f, 0.56f * 3.6f, 1f * 3.6f, 1f), _rtShockTex);
        Material mistMat = CreateRuntimeParticleMat(false, new Color(0.68f, 0.92f, 1f, 0.55f), _rtMistTex);

        GameObject root = new GameObject("VFX_IceSkillQ_EruptionBurst_Fallback");
        root.transform.SetPositionAndRotation(pos, rot);

        // L3A: Bouncing 3D Ice Shards
        ParticleSystem ps3a = CreateStoppedPS(root.transform, "L3A_Secondary_BouncingIceShards");
        var m3a = ps3a.main;
        m3a.duration = 1.6f; m3a.loop = false; m3a.playOnAwake = false;
        m3a.startLifetime = new ParticleSystem.MinMaxCurve(0.85f, 1.45f);
        m3a.startSpeed = new ParticleSystem.MinMaxCurve(5.5f, 11.0f);
        m3a.startSize = new ParticleSystem.MinMaxCurve(0.55f, 1.25f);
        m3a.startRotation3D = true;
        m3a.startRotationX = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
        m3a.startRotationY = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
        m3a.startRotationZ = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
        m3a.gravityModifier = 2.1f; m3a.simulationSpace = ParticleSystemSimulationSpace.World;
        var em3a = ps3a.emission; em3a.rateOverTime = 0f; em3a.SetBursts(new[] { new ParticleSystem.Burst(0f, 34) });
        var sh3a = ps3a.shape; sh3a.enabled = true; sh3a.shapeType = ParticleSystemShapeType.Donut; sh3a.radius = 2.6f; sh3a.donutRadius = 0.4f; sh3a.rotation = new Vector3(-90f, 0f, 0f);
        var rot3a = ps3a.rotationOverLifetime; rot3a.enabled = true; rot3a.separateAxes = true;
        rot3a.x = 260f * Mathf.Deg2Rad; rot3a.y = 320f * Mathf.Deg2Rad; rot3a.z = 220f * Mathf.Deg2Rad;
        var col3a = ps3a.collision; col3a.enabled = true; col3a.type = ParticleSystemCollisionType.World; col3a.mode = ParticleSystemCollisionMode.Collision3D;
        col3a.bounce = 0.52f; col3a.dampen = 0.22f;
        var ren3a = ps3a.GetComponent<ParticleSystemRenderer>();
        ren3a.renderMode = ParticleSystemRenderMode.Mesh; ren3a.mesh = _rtShardMesh; ren3a.material = _rtSpireLitMat;

        // L3B: Frost Wind Streaks
        ParticleSystem ps3b = CreateStoppedPS(root.transform, "L3B_Secondary_FrostWindStreaks");
        var m3b = ps3b.main;
        m3b.duration = 0.85f; m3b.loop = false; m3b.playOnAwake = false;
        m3b.startLifetime = new ParticleSystem.MinMaxCurve(0.28f, 0.55f); m3b.startSpeed = new ParticleSystem.MinMaxCurve(9f, 16f);
        m3b.startSize = new ParticleSystem.MinMaxCurve(0.08f, 0.16f);
        var em3b = ps3b.emission; em3b.rateOverTime = 0f; em3b.SetBursts(new[] { new ParticleSystem.Burst(0f, 42) });
        var sh3b = ps3b.shape; sh3b.enabled = true; sh3b.shapeType = ParticleSystemShapeType.Circle; sh3b.radius = 2.8f; sh3b.rotation = new Vector3(-90f, 0f, 0f);
        var ren3b = ps3b.GetComponent<ParticleSystemRenderer>();
        ren3b.renderMode = ParticleSystemRenderMode.Stretch; ren3b.velocityScale = 0.055f; ren3b.lengthScale = 4.2f; ren3b.material = streakMat;

        // L4A: Sub-Zero Shockwave
        ParticleSystem ps4a = CreateStoppedPS(root.transform, "L4A_Impact_SubZeroShockwave");
        var m4a = ps4a.main;
        m4a.duration = 0.65f; m4a.loop = false; m4a.playOnAwake = false;
        m4a.startLifetime = 0.52f; m4a.startSpeed = 0f; m4a.startSize = 9.5f;
        var em4a = ps4a.emission; em4a.rateOverTime = 0f; em4a.SetBursts(new[] { new ParticleSystem.Burst(0f, 1), new ParticleSystem.Burst(0.08f, 1) });
        var sh4a = ps4a.shape; sh4a.enabled = false;
        var sz4a = ps4a.sizeOverLifetime; sz4a.enabled = true;
        sz4a.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 0.25f), new Keyframe(1f, 1.25f)));
        var ren4a = ps4a.GetComponent<ParticleSystemRenderer>();
        ren4a.renderMode = ParticleSystemRenderMode.HorizontalBillboard; ren4a.material = shockMat;

        // L4B: Glacial Mist
        ParticleSystem ps4b = CreateStoppedPS(root.transform, "L4B_Residual_GlacialMist");
        var m4b = ps4b.main;
        m4b.duration = 1.9f; m4b.loop = false; m4b.playOnAwake = false;
        m4b.startLifetime = new ParticleSystem.MinMaxCurve(1.1f, 1.85f); m4b.startSpeed = new ParticleSystem.MinMaxCurve(0.6f, 1.8f);
        m4b.startSize = new ParticleSystem.MinMaxCurve(1.4f, 2.5f); m4b.gravityModifier = -0.15f;
        var em4b = ps4b.emission; em4b.rateOverTime = 0f; em4b.SetBursts(new[] { new ParticleSystem.Burst(0f, 24) });
        var sh4b = ps4b.shape; sh4b.enabled = true; sh4b.shapeType = ParticleSystemShapeType.Circle; sh4b.radius = 3.2f; sh4b.rotation = new Vector3(-90f, 0f, 0f);
        ps4b.GetComponent<ParticleSystemRenderer>().material = mistMat;

        return root;
    }

    private static ParticleSystem CreateStoppedPS(Transform parent, string name)
    {
        GameObject go = new GameObject(name);
        go.transform.SetParent(parent, false);
        ParticleSystem ps = go.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        return ps;
    }

    private static void RestartAllPS(GameObject root)
    {
        ParticleSystem[] systems = root.GetComponentsInChildren<ParticleSystem>(true);
        for (int i = 0; i < systems.Length; i++)
        {
            if (systems[i] == null) continue;
            systems[i].Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            systems[i].Play(true);
        }
    }

    private static readonly System.Collections.Generic.Dictionary<string, Material> s_rtParticleMatCache = new();

    private static Material CreateRuntimeParticleMat(bool additive, Color baseColor, Texture2D tex)
    {
        string key = $"{additive}_{(int)(baseColor.r * 100f)}_{(int)(baseColor.g * 100f)}_{(int)(baseColor.b * 100f)}_{(int)(baseColor.a * 100f)}_{(tex != null ? tex.GetHashCode() : 0)}";
        if (s_rtParticleMatCache.TryGetValue(key, out Material cached) && cached != null)
            return cached;

        Shader shader = Shader.Find("Universal Render Pipeline/Particles/Unlit")
                        ?? Shader.Find("Particles/Standard Unlit")
                        ?? Shader.Find("Sprites/Default");
        Material mat = new Material(shader);
        if (tex != null)
        {
            if (mat.HasProperty("_BaseMap")) mat.SetTexture("_BaseMap", tex);
            if (mat.HasProperty("_MainTex")) mat.SetTexture("_MainTex", tex);
        }
        if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", baseColor);
        if (mat.HasProperty("_Color")) mat.SetColor("_Color", baseColor);
        if (mat.HasProperty("_Surface")) mat.SetFloat("_Surface", 1f);
        if (mat.HasProperty("_Blend")) mat.SetFloat("_Blend", additive ? 2f : 0f);
        if (mat.HasProperty("_SrcBlend")) mat.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
        if (mat.HasProperty("_DstBlend")) mat.SetInt("_DstBlend", (int)(additive ? BlendMode.One : BlendMode.OneMinusSrcAlpha));
        if (mat.HasProperty("_ZWrite")) mat.SetInt("_ZWrite", 0);
        if (mat.HasProperty("_Cull")) mat.SetInt("_Cull", (int)CullMode.Off);
        mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        mat.DisableKeyword("_ALPHAPREMULTIPLY_ON");
        mat.renderQueue = (int)RenderQueue.Transparent;
        s_rtParticleMatCache[key] = mat;
        return mat;
    }

    private static float SmoothStep(float e0, float e1, float x)
    {
        float t = Mathf.Clamp01((x - e0) / Mathf.Max(0.0001f, e1 - e0));
        return t * t * (3f - 2f * t);
    }
}

/// <summary>
/// Controls each individual 3D Ice Spire's lifecycle:
/// Ease-Out Overshoot eruption (0.11s) -> Frozen Hold (1.15s) -> Smooth Melt back into ground (0.28s) -> Destroy.
/// </summary>
public class IceSpireAnimationRunner : MonoBehaviour
{
    private Vector3 _targetScale;
    private float _riseDuration;
    private float _holdDuration;
    private float _meltDuration;
    private float _elapsed;
    private bool _initialized;

    public void Initialize(Vector3 targetScale, float riseDuration, float holdDuration, float meltDuration)
    {
        _targetScale = targetScale;
        _riseDuration = Mathf.Max(0.03f, riseDuration);
        _holdDuration = Mathf.Max(0.05f, holdDuration);
        _meltDuration = Mathf.Max(0.05f, meltDuration);
        _elapsed = 0f;
        _initialized = true;
        transform.localScale = new Vector3(_targetScale.x * 0.2f, 0.01f, _targetScale.z * 0.2f);
    }

    private void Update()
    {
        if (!_initialized) return;

        _elapsed += Time.deltaTime;
        if (_elapsed < _riseDuration)
        {
            // Ease-Out Back (Overshoot) for snappy ice eruption punch
            float t = _elapsed / _riseDuration;
            float inv = t - 1f;
            const float overshoot = 1.70158f;
            float easeOutBack = 1f + (overshoot + 1f) * inv * inv * inv + overshoot * inv * inv;
            float xz = Mathf.Lerp(0.25f, 1f, Mathf.Clamp01(t * 1.4f));
            transform.localScale = new Vector3(_targetScale.x * xz, _targetScale.y * Mathf.Max(0.01f, easeOutBack), _targetScale.z * xz);
        }
        else if (_elapsed < _riseDuration + _holdDuration)
        {
            transform.localScale = _targetScale;
        }
        else if (_elapsed < _riseDuration + _holdDuration + _meltDuration)
        {
            float m = (_elapsed - _riseDuration - _holdDuration) / _meltDuration;
            float smooth = 1f - m * m;
            transform.localScale = new Vector3(_targetScale.x * Mathf.Lerp(1f, 0.35f, m), _targetScale.y * Mathf.Max(0.001f, smooth), _targetScale.z * Mathf.Lerp(1f, 0.35f, m));
        }
        else
        {
            Destroy(gameObject);
        }
    }
}
