using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

/// <summary>
/// AAA Mage Skill X VFX: Celestial Stone Meteor Coalesce &amp; Wind-Plunge (1 Giant + 4 Orbiting Satellites, 4 Layers, 4 Prefabs)
/// Designed for Unity 6 (URP) — works standalone (Key X / Animator Sync) and auto-wires to Elara Skill2 via YeenVFXAutoIntegrator.
/// - Layer 1: Ground Warning Circle (Prefab 1, Size 6.2, RotY 95) + Sky Debris Gathering Vortex (Prefab 2, Speed -6.8 inward suction)
/// - Layer 2: 1 Giant Natural Granite Meteor (Scale 2.35, 480 deg/s) + 4 Orbiting Satellite Meteors (Scale 0.92, R=2.65, 320 deg/s)
/// - Layer 3: 5 Passing Wind TrailRenderers (1.85 / 0.65) + 3D Plunge Wind Cone (RotZ 420) + Passing Wind Streaks (Rate 65)
/// - Layer 4: Seismic Shockwave (Size 9.2, Burst 2) + 28 Bouncing 3D Stone Debris (Collision3D Bounce 0.50 / Dampen 0.25) + 24 Dust Clouds
/// </summary>
[AddComponentMenu("yeen VFX/35. [Player] จอมเวทย์สกิล X อุกกาบาตหินยักษ์ 1+4 ลูกพุ่งชนพื้น (Mage Skill X Stone Meteor)")]
public class MMOMageSkillXStoneMeteorVFX : MonoBehaviour
{
    [Serializable]
    public class SkillAnimSyncRule
    {
        public string animatorStateName = "SkillX";
        public int layerIndex = 0;

        [Range(0f, 1f)]
        public float triggerNormalizedTime = 0.25f;

        [NonSerialized] public int lastTriggeredLoop = -1;
    }

    [Header("1. 4-Prefab Stone Meteor Architecture")]
    [Tooltip("Prefab 1 (Layer 1A): VFX_SkillX_GroundWarning.prefab")]
    public GameObject groundWarningPrefab;

    [Tooltip("Prefab 2 (Layer 1B): VFX_SkillX_SkyDebrisGather.prefab")]
    public GameObject skyDebrisGatherPrefab;

    [Tooltip("Prefab 3 (Layer 2 & 3): VFX_SkillX_StoneMeteorCluster.prefab")]
    public GameObject stoneMeteorClusterPrefab;

    [Tooltip("Prefab 4 (Layer 4): VFX_SkillX_StoneCraterImpact.prefab")]
    public GameObject stoneCraterImpactPrefab;

    [Header("2. Coalesce, Orbit & 45-Deg Plunge Parameters")]
    public float forwardCastDistance = 8.5f;
    public float skySpawnHeight = 14.5f;

    [Tooltip("มุมพุ่งเฉียงลงพื้น (องศาจากแนวดิ่ง: 45 = พุ่งเฉียง 45 องศาอย่างอลังการ)")]
    [Range(0f, 65f)]
    public float plungeAngleDeg = 45f;

    public float gatherCoalesceDuration = 1.15f;
    public float plungeFallSpeed = 34.0f;
    public float giantSpinSpeedDeg = 480f;
    public float satelliteOrbitSpeedDeg = 320f;
    public float satelliteBaseRadius = 2.65f;
    public float castCooldown = 2.2f;

    [Header("3. Ground Raycast & Heavy Impact Camera Shake")]
    public LayerMask groundLayer = ~(1 << 2);
    public float raycastUpOffset = 6.0f;
    public float raycastMaxDistance = 24.0f;
    public float groundSurfaceOffset = 0.04f;

    public bool enableCameraShake = true;
    public float shakeDuration = 0.34f;
    public float shakeMagnitude = 0.24f;
    public float shakeMaxDistance = 42f;

    [Header("4. Auto-Animator Sync (Read-Only FBX Support)")]
    public Animator targetAnimator;
    public bool enableAutoAnimatorSync = true;
    public List<SkillAnimSyncRule> skillSyncRules = new List<SkillAnimSyncRule>
    {
        new SkillAnimSyncRule { animatorStateName = "SkillX", layerIndex = 0, triggerNormalizedTime = 0.25f },
        new SkillAnimSyncRule { animatorStateName = "CastX", layerIndex = 0, triggerNormalizedTime = 0.25f }
    };

    [Header("5. Test Key [X] & Top-Left OnGUI HUD")]
    public bool enableTestHotkey = true;
    public KeyCode testSkillKey = KeyCode.X;
    public bool showDebugHUD = true;

    // Runtime state
    private Collider[] _selfColliders;
    private float _lastCastTime = -99f;
    private int _castCount;
    private string _statusText = "Ready (Press X)";
    private Coroutine _shakeCoroutine;
    private Vector3 _appliedShakeOffset = Vector3.zero;

    // Shared runtime fallback assets
    private static Mesh _rtStoneMesh;
    private static Mesh _rtWindConeMesh;
    private static Texture2D _rtGraniteTex;
    private static Texture2D _rtWarningTex;
    private static Texture2D _rtWindStreaksTex;
    private static Texture2D _rtShockTex;
    private static Texture2D _rtDustTex;
    private static Texture2D _rtTrailGlowTex;
    private static Material _rtStoneLitMat;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        _rtStoneMesh = null;
        _rtWindConeMesh = null;
        _rtGraniteTex = null;
        _rtWarningTex = null;
        _rtWindStreaksTex = null;
        _rtShockTex = null;
        _rtDustTex = null;
        _rtTrailGlowTex = null;
        _rtStoneLitMat = null;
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
            AnimEvent_CastSkillXMeteor();
        }
    }

#if UNITY_EDITOR
    private void OnGUI()
    {
        if (!showDebugHUD) return;

        const float width = 415f;
        const float height = 104f;
        // Stack neatly below Skill Q top-left HUD (offset Y = 128)
        Rect panel = new Rect(14f, 128f, width, height);

        Color prev = GUI.color;
        GUI.color = new Color(0.14f, 0.11f, 0.07f, 0.85f);
        GUI.Box(panel, GUIContent.none);
        GUI.color = prev;

        GUILayout.BeginArea(new Rect(panel.x + 10f, panel.y + 8f, panel.width - 20f, panel.height - 16f));
        GUIStyle title = new GUIStyle(GUI.skin.label) { fontStyle = FontStyle.Bold };
        title.normal.textColor = new Color(1f, 0.84f, 0.45f);
        GUILayout.Label($"[Mage Skill X] Celestial Stone Meteor (1 Giant + 4 Orbiting)", title);
        GUILayout.Label($"สถานะ: {_statusText} | ร่ายแล้ว: {_castCount} ครั้ง");
        GUILayout.Label($"รวบหิน: {gatherCoalesceDuration:0.00}s | ความเร็วพุ่ง: {plungeFallSpeed:0} m/s | โคจร: {satelliteOrbitSpeedDeg:0}°/s");
        GUILayout.Label($"ทดสอบ: กดปุ่ม [{testSkillKey}] หรือเล่นท่า 'SkillX' / 'CastX'");
        GUILayout.EndArea();
    }
#endif

    // =========================================================================
    // PUBLIC API & LIVE-GAME CONFIG
    // =========================================================================

    public void ConfigureForLiveMageSkillX(bool isLocalOwner)
    {
        enableTestHotkey = false; // PlayerSkillController รับปุ่ม X และตรวจ Cooldown/SafeZone เอง
        enableAutoAnimatorSync = false;
        showDebugHUD = false;
        enableCameraShake = false; // ใช้ Action Camera Shake ของ PlayerFollowCamera แทน (กันกล้องสั่นซ้อนกัน)
        gatherCoalesceDuration = 0.50f; // ปรับจังหวะรวบหิน + พุ่งลง (~0.92s) ให้ตรงจังหวะดาเมจใน PlayerSkillController พอดี
        plungeFallSpeed = 48.0f;
        castCooldown = 0.20f;
    }

    /// <summary>Animation Event callback</summary>
    [ContextMenu("ทดสอบร่ายสกิล X อุกกาบาตหิน 1+4 ลูก")]
    public void AnimEvent_CastSkillXMeteor()
    {
        Vector3 flatFwd = transform.forward;
        flatFwd.y = 0f;
        if (flatFwd.sqrMagnitude < 0.0001f) flatFwd = Vector3.forward;
        Vector3 targetPos = transform.position + flatFwd.normalized * forwardCastDistance;
        CastStoneMeteorSkillX(targetPos, 1.0f);
    }

    public void CastStoneMeteorSkillX(Vector3 targetWorldPos)
    {
        CastStoneMeteorSkillX(targetWorldPos, 1.0f);
    }

    public void CastStoneMeteorSkillX(Vector3 targetWorldPos, float scaleMultiplier)
    {
        if (Time.time - _lastCastTime < castCooldown) return;
        _lastCastTime = Time.time;

        Vector3 groundPos = targetWorldPos;
        Vector3 groundNormal = Vector3.up;
        if (TryRaycastGround(targetWorldPos, out Vector3 hitPt, out Vector3 hitNorm))
        {
            groundPos = hitPt + hitNorm * groundSurfaceOffset;
            groundNormal = hitNorm;
        }

        Quaternion groundRot = Quaternion.FromToRotation(Vector3.up, groundNormal);

        // Compute 45-degree diagonal sky spawn position behind/above the target along caster's forward direction
        Vector3 approachDir = groundPos - transform.position;
        approachDir.y = 0f;
        if (approachDir.sqrMagnitude < 0.01f)
        {
            approachDir = transform.forward;
            approachDir.y = 0f;
        }
        approachDir = approachDir.sqrMagnitude > 0.0001f ? approachDir.normalized : Vector3.forward;

        float horizontalBackOffset = skySpawnHeight * Mathf.Tan(Mathf.Clamp(plungeAngleDeg, 0f, 65f) * Mathf.Deg2Rad);
        Vector3 skyPos = groundPos + Vector3.up * skySpawnHeight - approachDir * horizontalBackOffset;

        // Prefab 1 (Layer 1A): Ground Warning Circle
        GameObject warningObj = groundWarningPrefab != null
            ? Instantiate(groundWarningPrefab, groundPos, groundRot)
            : CreateRuntimeGroundWarningFallback(groundPos, groundRot);
        RestartAllPS(warningObj);
        Destroy(warningObj, gatherCoalesceDuration + 0.85f);

        // Prefab 2 (Layer 1B): Sky Debris Gathering Vortex (Speed = -6.8 inward suction)
        GameObject gatherObj = skyDebrisGatherPrefab != null
            ? Instantiate(skyDebrisGatherPrefab, skyPos, Quaternion.identity)
            : CreateRuntimeSkyGatherFallback(skyPos);
        RestartAllPS(gatherObj);
        Destroy(gatherObj, gatherCoalesceDuration + 0.6f);

        // Prefab 3 (Layer 2 & 3): 1 Giant + 4 Orbiting Stone Meteors + Wind Trails & Plunge Cone
        GameObject clusterObj = stoneMeteorClusterPrefab != null
            ? Instantiate(stoneMeteorClusterPrefab, skyPos, Quaternion.identity)
            : CreateRuntimeMeteorClusterFallback(skyPos);

        StoneMeteorClusterRunner runner = clusterObj.GetComponent<StoneMeteorClusterRunner>();
        if (runner == null) runner = clusterObj.AddComponent<StoneMeteorClusterRunner>();

        runner.Initialize(
            owner: this,
            skyStartPos: skyPos,
            groundImpactPos: groundPos,
            groundNormal: groundNormal,
            targetScale: Mathf.Clamp(scaleMultiplier, 0.75f, 1.45f),
            gatherDuration: gatherCoalesceDuration,
            fallSpeed: plungeFallSpeed,
            giantSpinSpeed: giantSpinSpeedDeg,
            orbitSpeed: satelliteOrbitSpeedDeg,
            baseOrbitRadius: satelliteBaseRadius);

        _castCount++;
        _statusText = "Gathering Sky Stones -> Plunging!";
    }

    internal void HandleMeteorClusterImpact(Vector3 impactPos, Vector3 groundNormal)
    {
        Quaternion rot = Quaternion.FromToRotation(Vector3.up, groundNormal);
        GameObject impactObj = stoneCraterImpactPrefab != null
            ? Instantiate(stoneCraterImpactPrefab, impactPos, rot)
            : CreateRuntimeCraterImpactFallback(impactPos, rot);

        RestartAllPS(impactObj);
        Destroy(impactObj, 3.6f);

        if (enableCameraShake)
            TriggerMicroCameraShake(impactPos);

        _statusText = "IMPACT! Seismic Stone Shatter!";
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
                AnimEvent_CastSkillXMeteor();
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
    // DUAL INPUT SYSTEM (KEY X)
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
        if (kc == KeyCode.X) { key = Key.X; return true; }
        if (Enum.TryParse(kc.ToString(), true, out Key parsed)) { key = parsed; return true; }
        key = Key.None;
        return false;
    }
#endif

    // =========================================================================
    // PROCEDURAL 3D MESHES (SCULPTED FACETED STONE METEOR + 32-SEG WIND CONE)
    // =========================================================================

    public static Mesh CreateNaturalStoneMeteor3DMesh(string meshName = "Mesh_NaturalStoneMeteor3D")
    {
        // High-detail sculpted rocky meteor boulder (16x10 rugged geodesic grid with Voronoi/ridge displacement & crisp rock facets)
        const int lonSegs = 16;
        const int latSegs = 10;
        int cols = lonSegs + 1;
        int rows = latSegs + 1;

        Vector3[] smoothVerts = new Vector3[cols * rows];
        Vector2[] smoothUvs = new Vector2[cols * rows];

        for (int r = 0; r < rows; r++)
        {
            float v = (float)r / latSegs;
            float phi = v * Mathf.PI;
            float sinPhi = Mathf.Sin(phi);
            float cosPhi = Mathf.Cos(phi);

            for (int c = 0; c < cols; c++)
            {
                float u = (float)c / lonSegs;
                float theta = u * Mathf.PI * 2f;
                Vector3 dir = new Vector3(sinPhi * Mathf.Cos(theta), cosPhi, sinPhi * Mathf.Sin(theta));

                // Multi-octave rocky crags + impact crater dimples + tectonic ridge creases
                float n1 = Mathf.PerlinNoise(dir.x * 2.1f + 3.4f, dir.z * 2.1f + dir.y * 1.7f + 5.2f);
                float n2 = Mathf.PerlinNoise(dir.y * 4.6f + 8.1f, dir.x * 4.6f - dir.z * 3.8f + 1.9f);
                float ridge = 1f - Mathf.Abs(n2 * 2f - 1f);
                float crater = Mathf.Clamp01(Vector3.Dot(dir, new Vector3(0.55f, 0.62f, 0.56f).normalized));
                float craterDip = Mathf.Pow(crater, 6f) * 0.14f;

                float radius = 0.44f + (n1 - 0.5f) * 0.16f + (ridge - 0.5f) * 0.08f - craterDip;
                int idx = r * cols + c;
                smoothVerts[idx] = dir * radius;
                smoothUvs[idx] = new Vector2(u * 2f, v * 2f);
            }
        }

        // Convert to flat-shaded crisp rock facets so every chiseled stone edge catches URP Lit light sharply
        int triCount = lonSegs * latSegs * 2;
        Vector3[] flatVerts = new Vector3[triCount * 3];
        Vector2[] flatUvs = new Vector2[triCount * 3];
        int[] tris = new int[triCount * 3];
        int vi = 0;

        for (int r = 0; r < latSegs; r++)
        {
            for (int c = 0; c < lonSegs; c++)
            {
                int a = r * cols + c;
                int b = a + 1;
                int d = (r + 1) * cols + c;
                int e = d + 1;

                flatVerts[vi] = smoothVerts[a]; flatUvs[vi] = smoothUvs[a]; tris[vi] = vi; vi++;
                flatVerts[vi] = smoothVerts[d]; flatUvs[vi] = smoothUvs[d]; tris[vi] = vi; vi++;
                flatVerts[vi] = smoothVerts[b]; flatUvs[vi] = smoothUvs[b]; tris[vi] = vi; vi++;

                flatVerts[vi] = smoothVerts[b]; flatUvs[vi] = smoothUvs[b]; tris[vi] = vi; vi++;
                flatVerts[vi] = smoothVerts[d]; flatUvs[vi] = smoothUvs[d]; tris[vi] = vi; vi++;
                flatVerts[vi] = smoothVerts[e]; flatUvs[vi] = smoothUvs[e]; tris[vi] = vi; vi++;
            }
        }

        Mesh mesh = new Mesh { name = meshName };
        mesh.vertices = flatVerts;
        mesh.uv = flatUvs;
        mesh.triangles = tris;
        mesh.RecalculateNormals();
        mesh.RecalculateTangents();
        mesh.RecalculateBounds();
        return mesh;
    }

    public static Mesh CreatePlungeWindCone3DMesh(string meshName = "Mesh_StonePlungeWindCone3D", int segments = 32)
    {
        float[] ringZ = { -2.2f, -0.6f, 0.8f, 2.4f }; // Tip at +Z (pointed down when rotated Euler(90,0,0))
        float[] ringR = { 2.85f, 2.15f, 1.35f, 0.35f };
        float[] ringA = { 0.0f, 0.85f, 0.95f, 0.0f };
        float[] ringV = { 0.0f, 0.35f, 0.72f, 1.0f };

        int cols = segments + 1;
        int rows = ringZ.Length;
        Vector3[] verts = new Vector3[cols * rows];
        Vector2[] uvs = new Vector2[cols * rows];
        Color[] colors = new Color[cols * rows];
        int[] tris = new int[segments * (rows - 1) * 6];

        for (int r = 0; r < rows; r++)
        {
            for (int c = 0; c < cols; c++)
            {
                float u = (float)c / segments;
                float ang = u * Mathf.PI * 2f;
                int idx = r * cols + c;
                verts[idx] = new Vector3(Mathf.Cos(ang) * ringR[r], Mathf.Sin(ang) * ringR[r], ringZ[r]);
                uvs[idx] = new Vector2(u * 2f, ringV[r]);
                colors[idx] = new Color(1f, 1f, 1f, ringA[r]);
            }
        }

        int ti = 0;
        for (int r = 0; r < rows - 1; r++)
        {
            for (int c = 0; c < segments; c++)
            {
                int a = r * cols + c;
                int b = a + 1;
                int d = (r + 1) * cols + c;
                int e = d + 1;
                tris[ti++] = a; tris[ti++] = d; tris[ti++] = b;
                tris[ti++] = b; tris[ti++] = d; tris[ti++] = e;
            }
        }

        Mesh mesh = new Mesh { name = meshName };
        mesh.vertices = verts;
        mesh.uv = uvs;
        mesh.colors = colors;
        mesh.triangles = tris;
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        return mesh;
    }

    // =========================================================================
    // PROCEDURAL TEXTURES (6 TEXTURES SHARED BY GENERATOR & RUNTIME)
    // =========================================================================

    public static Texture2D GenerateNaturalGraniteStoneTexture(int size = 512)
    {
        Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
        Color[] px = new Color[size * size];

        // Tileable Voronoi rock-plate cell centers for crisp chiseled fissures & weathered granite plates
        const int grid = 6;
        Vector2[,] cells = new Vector2[grid, grid];
        for (int gy = 0; gy < grid; gy++)
        {
            for (int gx = 0; gx < grid; gx++)
            {
                float jx = Mathf.PerlinNoise(gx * 3.17f + 1.1f, gy * 5.23f + 2.3f);
                float jy = Mathf.PerlinNoise(gx * 4.71f + 6.4f, gy * 2.89f + 4.1f);
                cells[gx, gy] = new Vector2(gx + 0.15f + jx * 0.70f, gy + 0.15f + jy * 0.70f);
            }
        }

        for (int y = 0; y < size; y++)
        {
            float ny = (y + 0.5f) / size;
            for (int x = 0; x < size; x++)
            {
                float nx = (x + 0.5f) / size;

                // Warp UV slightly with Perlin noise so cracks look jagged & natural (not straight polygons)
                float warpX = (Mathf.PerlinNoise(nx * 10f + 2.1f, ny * 10f + 4.7f) - 0.5f) * 0.32f;
                float warpY = (Mathf.PerlinNoise(nx * 10f + 7.3f, ny * 10f + 1.9f) - 0.5f) * 0.32f;
                float pxG = nx * grid + warpX;
                float pyG = ny * grid + warpY;

                int cx = Mathf.FloorToInt(pxG);
                int cy = Mathf.FloorToInt(pyG);
                float d1 = 99f, d2 = 99f;
                float cellShade = 0.5f;

                for (int oy = -1; oy <= 1; oy++)
                {
                    for (int ox = -1; ox <= 1; ox++)
                    {
                        int gx = ((cx + ox) % grid + grid) % grid;
                        int gy = ((cy + oy) % grid + grid) % grid;
                        Vector2 p = cells[gx, gy];
                        float dx = (cx + ox + (p.x - gx)) - pxG;
                        float dy = (cy + oy + (p.y - gy)) - pyG;
                        float d = Mathf.Sqrt(dx * dx + dy * dy);
                        if (d < d1)
                        {
                            d2 = d1; d1 = d;
                            cellShade = Mathf.PerlinNoise(gx * 2.3f + 0.5f, gy * 3.7f + 0.9f);
                        }
                        else if (d < d2)
                        {
                            d2 = d;
                        }
                    }
                }

                // Sharp deep dark fissure along Voronoi cell boundary + bright chiseled bevel lip
                float edgeDist = d2 - d1;
                float deepCrack = 1f - SmoothStep(0.015f, 0.085f, edgeDist);
                float bevelHighlight = SmoothStep(0.06f, 0.14f, edgeDist) * (1f - SmoothStep(0.14f, 0.28f, edgeDist));

                // Multi-scale granite grain & mineral speckles
                float strata = Mathf.PerlinNoise(nx * 7.5f + 1.2f, ny * 14f + 3.4f);
                float microGrain = Mathf.PerlinNoise(nx * 28f + 5.1f, ny * 28f + 8.3f);
                float quartzVein = SmoothStep(0.78f, 0.90f, microGrain) * 0.18f;

                float baseTone = Mathf.Lerp(0.36f, 0.66f, cellShade * 0.45f + strata * 0.35f + microGrain * 0.20f);
                baseTone += bevelHighlight * 0.16f + quartzVein;
                baseTone = Mathf.Lerp(baseTone, 0.10f, deepCrack * 0.92f); // Crisp dark rock cracks!

                Color graniteCol = new Color(
                    Mathf.Clamp01(baseTone * 1.04f),
                    Mathf.Clamp01(baseTone * 0.99f),
                    Mathf.Clamp01(baseTone * 0.91f),
                    1f);
                px[y * size + x] = graniteCol;
            }
        }

        tex.SetPixels(px);
        tex.Apply();
        return tex;
    }

    public static Texture2D GenerateGraniteNormalMapFromAlbedo(Texture2D albedoTex, float strength = 3.2f)
    {
        int w = albedoTex.width;
        int h = albedoTex.height;
        Color[] src = albedoTex.GetPixels();
        Color[] nrm = new Color[w * h];

        for (int y = 0; y < h; y++)
        {
            int ym = (y - 1 + h) % h;
            int yp = (y + 1) % h;
            for (int x = 0; x < w; x++)
            {
                int xm = (x - 1 + w) % w;
                int xp = (x + 1) % w;

                float hL = src[y * w + xm].grayscale;
                float hR = src[y * w + xp].grayscale;
                float hD = src[ym * w + x].grayscale;
                float hU = src[yp * w + x].grayscale;

                Vector3 n = new Vector3((hL - hR) * strength, (hD - hU) * strength, 1f).normalized;
                nrm[y * w + x] = new Color(n.x * 0.5f + 0.5f, n.y * 0.5f + 0.5f, n.z * 0.5f + 0.5f, 1f);
            }
        }

        Texture2D normalTex = new Texture2D(w, h, TextureFormat.RGBA32, false, true);
        normalTex.SetPixels(nrm);
        normalTex.Apply();
        return normalTex;
    }

    public static Texture2D GenerateStoneWarningCircleTexture(int size = 512)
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

                float outerRing = Mathf.Exp(-Mathf.Pow((r - 0.90f) / 0.025f, 2f));
                float centerTarget = Mathf.Exp(-Mathf.Pow((r - 0.42f) / 0.028f, 2f)) * 0.95f;
                float centerDot = Mathf.Exp(-r * r * 32f) * 0.55f;

                // 4 satellite sub-target rings evenly spaced at 90 degrees
                float subTargets = 0f;
                for (int s = 0; s < 4; s++)
                {
                    float sa = s * Mathf.PI * 0.5f;
                    float sx = Mathf.Cos(sa) * 0.68f;
                    float sy = Mathf.Sin(sa) * 0.68f;
                    float sr = Mathf.Sqrt((dx - sx) * (dx - sx) + (dy - sy) * (dy - sy));
                    subTargets = Mathf.Max(subTargets, Mathf.Exp(-Mathf.Pow((sr - 0.14f) / 0.024f, 2f)) * 0.92f);
                }

                float alpha = Mathf.Clamp01(outerRing + centerTarget + centerDot + subTargets);
                px[y * size + x] = new Color(0.96f, 0.78f, 0.42f, alpha);
            }
        }
        tex.SetPixels(px);
        tex.Apply();
        return tex;
    }

    public static Texture2D GenerateWindRushStreaksTexture(int size = 256)
    {
        Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
        Color[] px = new Color[size * size];
        for (int y = 0; y < size; y++)
        {
            float v = (y + 0.5f) / size;
            float vFade = SmoothStep(0f, 0.18f, v) * (1f - SmoothStep(0.82f, 1f, v));
            for (int x = 0; x < size; x++)
            {
                float u = (x + 0.5f) / size;
                float streak = Mathf.Pow(Mathf.PerlinNoise(u * 22f + 1.1f, v * 3.5f + 2.3f), 2.0f);
                float alpha = Mathf.Clamp01(streak * 1.4f * vFade);
                px[y * size + x] = new Color(0.92f, 0.95f, 1f, alpha);
            }
        }
        tex.SetPixels(px);
        tex.Apply();
        return tex;
    }

    public static Texture2D GenerateSeismicShockRingTexture(int size = 256)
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
                float rim = Mathf.Exp(-Mathf.Pow((r - 0.84f) / 0.045f, 2f));
                float body = SmoothStep(0.56f, 0.84f, r) * (1f - SmoothStep(0.84f, 0.96f, r)) * 0.65f;
                px[y * size + x] = new Color(0.95f, 0.84f, 0.62f, Mathf.Clamp01(rim + body));
            }
        }
        tex.SetPixels(px);
        tex.Apply();
        return tex;
    }

    public static Texture2D GenerateStoneDustCloudTexture(int size = 256)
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
                float n1 = Mathf.PerlinNoise(nx * 4.5f + 1.8f, ny * 4.5f + 3.2f);
                float n2 = Mathf.PerlinNoise(nx * 9.5f + 6.2f, ny * 9.5f + 1.5f);
                px[y * size + x] = new Color(0.55f, 0.50f, 0.44f, Mathf.Clamp01((n1 * 0.65f + n2 * 0.35f) * 1.45f * mask));
            }
        }
        tex.SetPixels(px);
        tex.Apply();
        return tex;
    }

    public static Texture2D GenerateWindTrailGlowTexture(int size = 128)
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
                float alpha = Mathf.Clamp01((Mathf.Exp(-r * r * 6f) * 0.8f + Mathf.Exp(-r * r * 24f) * 0.8f) * (1f - SmoothStep(0.78f, 1f, r)));
                px[y * size + x] = new Color(0.95f, 0.97f, 1f, alpha);
            }
        }
        tex.SetPixels(px);
        tex.Apply();
        return tex;
    }

    // =========================================================================
    // RUNTIME SELF-HEALING FALLBACKS (WORKS EVEN BEFORE CLICKING MENU 35)
    // =========================================================================

    private static void EnsureRuntimeAssets()
    {
        if (_rtStoneMesh == null) _rtStoneMesh = CreateNaturalStoneMeteor3DMesh();
        if (_rtWindConeMesh == null) _rtWindConeMesh = CreatePlungeWindCone3DMesh();
        if (_rtGraniteTex == null) _rtGraniteTex = GenerateNaturalGraniteStoneTexture(256);
        if (_rtWarningTex == null) _rtWarningTex = GenerateStoneWarningCircleTexture(256);
        if (_rtWindStreaksTex == null) _rtWindStreaksTex = GenerateWindRushStreaksTexture(128);
        if (_rtShockTex == null) _rtShockTex = GenerateSeismicShockRingTexture(128);
        if (_rtDustTex == null) _rtDustTex = GenerateStoneDustCloudTexture(128);
        if (_rtTrailGlowTex == null) _rtTrailGlowTex = GenerateWindTrailGlowTexture(128);

        if (_rtStoneLitMat == null)
        {
            Texture2D rtNormal = GenerateGraniteNormalMapFromAlbedo(_rtGraniteTex, 3.4f);
            Shader s = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            _rtStoneLitMat = new Material(s);
            if (_rtStoneLitMat.HasProperty("_BaseMap")) _rtStoneLitMat.SetTexture("_BaseMap", _rtGraniteTex);
            if (_rtStoneLitMat.HasProperty("_BumpMap"))
            {
                _rtStoneLitMat.SetTexture("_BumpMap", rtNormal);
                if (_rtStoneLitMat.HasProperty("_BumpScale")) _rtStoneLitMat.SetFloat("_BumpScale", 1.65f);
                _rtStoneLitMat.EnableKeyword("_NORMALMAP");
            }
            if (_rtStoneLitMat.HasProperty("_BaseColor")) _rtStoneLitMat.SetColor("_BaseColor", new Color(0.54f, 0.51f, 0.47f, 1f));
            if (_rtStoneLitMat.HasProperty("_Smoothness")) _rtStoneLitMat.SetFloat("_Smoothness", 0.22f);
            if (_rtStoneLitMat.HasProperty("_Metallic")) _rtStoneLitMat.SetFloat("_Metallic", 0.06f);
        }
    }

    private GameObject CreateRuntimeGroundWarningFallback(Vector3 pos, Quaternion rot)
    {
        EnsureRuntimeAssets();
        Material mat = CreateRuntimeParticleMat(true, new Color(0.96f * 3.0f, 0.78f * 3.0f, 0.42f * 3.0f, 1f), _rtWarningTex);
        GameObject root = new GameObject("VFX_SkillX_GroundWarning_Fallback");
        root.transform.SetPositionAndRotation(pos, rot);
        ParticleSystem ps = CreateStoppedPS(root.transform, "L1A_Anticipation_GroundTarget");
        var m = ps.main;
        m.duration = 1.6f; m.loop = false; m.playOnAwake = false; m.startLifetime = 1.45f; m.startSpeed = 0f; m.startSize = 6.2f;
        var em = ps.emission; em.rateOverTime = 0f; em.SetBursts(new[] { new ParticleSystem.Burst(0f, 1) });
        var sh = ps.shape; sh.enabled = false;
        var r = ps.rotationOverLifetime; r.enabled = true; r.separateAxes = true; r.y = 95f * Mathf.Deg2Rad; r.z = 95f * Mathf.Deg2Rad;
        var ren = ps.GetComponent<ParticleSystemRenderer>();
        ren.renderMode = ParticleSystemRenderMode.HorizontalBillboard; ren.material = mat;
        return root;
    }

    private GameObject CreateRuntimeSkyGatherFallback(Vector3 pos)
    {
        EnsureRuntimeAssets();
        Material windMat = CreateRuntimeParticleMat(true, new Color(0.90f * 3.0f, 0.94f * 3.0f, 1f * 3.0f, 0.9f), _rtShockTex);
        GameObject root = new GameObject("VFX_SkillX_SkyDebrisGather_Fallback");
        root.transform.position = pos;

        ParticleSystem ring = CreateStoppedPS(root.transform, "L1B_SkyGravityWindRing");
        var mr = ring.main; mr.duration = 1.2f; mr.loop = false; mr.playOnAwake = false; mr.startLifetime = 1.1f; mr.startSpeed = 0f; mr.startSize = 7.5f;
        var emr = ring.emission; emr.rateOverTime = 0f; emr.SetBursts(new[] { new ParticleSystem.Burst(0f, 1) });
        var szr = ring.sizeOverLifetime; szr.enabled = true;
        szr.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 1.25f), new Keyframe(0.55f, 0.35f), new Keyframe(1f, 0.05f)));
        var renr = ring.GetComponent<ParticleSystemRenderer>();
        renr.renderMode = ParticleSystemRenderMode.HorizontalBillboard; renr.material = windMat;

        ParticleSystem chunks = CreateStoppedPS(root.transform, "L1B_CoalescingStoneChunks");
        var mc = chunks.main; mc.duration = 1.15f; mc.loop = false; mc.playOnAwake = false;
        mc.startLifetime = 0.85f; mc.startSpeed = -6.8f; mc.startSize = new ParticleSystem.MinMaxCurve(0.45f, 0.95f);
        var emc = chunks.emission; emc.rateOverTime = 26f;
        var shc = chunks.shape; shc.enabled = true; shc.shapeType = ParticleSystemShapeType.Sphere; shc.radius = 5.5f;
        var renc = chunks.GetComponent<ParticleSystemRenderer>();
        renc.renderMode = ParticleSystemRenderMode.Mesh; renc.mesh = _rtStoneMesh; renc.material = _rtStoneLitMat;
        return root;
    }

    private GameObject CreateRuntimeMeteorClusterFallback(Vector3 pos)
    {
        EnsureRuntimeAssets();
        Material trailMat = CreateRuntimeParticleMat(true, new Color(0.92f * 2.8f, 0.95f * 2.8f, 1f * 2.8f, 0.88f), _rtTrailGlowTex);
        Material coneMat = CreateRuntimeParticleMat(true, new Color(0.90f * 2.6f, 0.94f * 2.6f, 1f * 2.6f, 0.85f), _rtWindStreaksTex);

        GameObject root = new GameObject("VFX_SkillX_StoneMeteorCluster_Fallback");
        root.transform.position = pos;

        // L2A: Giant Stone Meteor
        GameObject giant = new GameObject("L2A_Main_GiantStoneMeteor");
        giant.transform.SetParent(root.transform, false);
        giant.transform.localScale = Vector3.one * 2.35f;
        giant.AddComponent<MeshFilter>().sharedMesh = _rtStoneMesh;
        giant.AddComponent<MeshRenderer>().sharedMaterial = _rtStoneLitMat;

        TrailRenderer giantTrail = CreateWindTrail(giant.transform, "L3A_GiantMeteorWindTrail", 1.85f, trailMat);

        // L2B: 4 Orbiting Satellite Stone Meteors
        GameObject orbitRing = new GameObject("L2B_Main_SatelliteOrbitRing");
        orbitRing.transform.SetParent(root.transform, false);
        Transform[] satTransforms = new Transform[4];
        TrailRenderer[] allTrails = new TrailRenderer[5];
        allTrails[0] = giantTrail;

        for (int i = 0; i < 4; i++)
        {
            float ang = i * 90f * Mathf.Deg2Rad;
            GameObject sat = new GameObject($"SatelliteStoneMeteor_{i + 1}");
            sat.transform.SetParent(orbitRing.transform, false);
            sat.transform.localPosition = new Vector3(Mathf.Cos(ang) * satelliteBaseRadius, 0f, Mathf.Sin(ang) * satelliteBaseRadius);
            sat.transform.localScale = Vector3.one * 0.92f;
            sat.AddComponent<MeshFilter>().sharedMesh = _rtStoneMesh;
            sat.AddComponent<MeshRenderer>().sharedMaterial = _rtStoneLitMat;
            satTransforms[i] = sat.transform;
            allTrails[1 + i] = CreateWindTrail(sat.transform, $"SatelliteWindTrail_{i + 1}", 0.65f, trailMat);
        }

        // L3B: Plunge Wind Cone
        ParticleSystem cone = CreateStoppedPS(root.transform, "L3B_Secondary_PlungeWindCone");
        cone.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
        var mcone = cone.main; mcone.loop = true; mcone.playOnAwake = false; mcone.startLifetime = 0.35f; mcone.startSpeed = 0f; mcone.startSize = 1.0f;
        mcone.simulationSpace = ParticleSystemSimulationSpace.Local;
        var emcone = cone.emission; emcone.rateOverTime = 8f;
        var shcone = cone.shape; shcone.enabled = false;
        var rcone = cone.rotationOverLifetime; rcone.enabled = true; rcone.z = 420f * Mathf.Deg2Rad;
        var rencone = cone.GetComponent<ParticleSystemRenderer>();
        rencone.renderMode = ParticleSystemRenderMode.Mesh; rencone.mesh = _rtWindConeMesh; rencone.alignment = ParticleSystemRenderSpace.Local; rencone.material = coneMat;

        // L3C: Passing Wind Streaks
        ParticleSystem streaks = CreateStoppedPS(root.transform, "L3C_Secondary_PassingWindStreaks");
        var ms = streaks.main; ms.loop = true; ms.playOnAwake = false; ms.startLifetime = 0.32f; ms.startSpeed = 12f; ms.startSize = new ParticleSystem.MinMaxCurve(0.08f, 0.16f);
        ms.simulationSpace = ParticleSystemSimulationSpace.World;
        var ems = streaks.emission; ems.rateOverTime = 65f;
        var shs = streaks.shape; shs.enabled = true; shs.shapeType = ParticleSystemShapeType.Donut; shs.radius = 2.4f; shs.donutRadius = 0.35f; shs.rotation = new Vector3(-90f, 0f, 0f);
        var rens = streaks.GetComponent<ParticleSystemRenderer>();
        rens.renderMode = ParticleSystemRenderMode.Stretch; rens.velocityScale = 0.055f; rens.lengthScale = 5.2f; rens.material = trailMat;

        StoneMeteorClusterRunner runner = root.AddComponent<StoneMeteorClusterRunner>();
        runner.giantMeteorTransform = giant.transform;
        runner.satelliteOrbitRing = orbitRing.transform;
        runner.satelliteMeteors = satTransforms;
        runner.windTrails = allTrails;
        runner.plungeWindCone = cone;
        runner.passingWindStreaks = streaks;
        return root;
    }

    private GameObject CreateRuntimeCraterImpactFallback(Vector3 pos, Quaternion rot)
    {
        EnsureRuntimeAssets();
        Material shockMat = CreateRuntimeParticleMat(true, new Color(0.95f * 3.4f, 0.82f * 3.4f, 0.56f * 3.4f, 1f), _rtShockTex);
        Material dustMat = CreateRuntimeParticleMat(false, new Color(0.52f, 0.46f, 0.40f, 0.72f), _rtDustTex);

        GameObject root = new GameObject("VFX_SkillX_StoneCraterImpact_Fallback");
        root.transform.SetPositionAndRotation(pos, rot);

        // L4A: Seismic Shockwave (Size 9.2, Burst 2)
        ParticleSystem ps4a = CreateStoppedPS(root.transform, "L4A_Impact_SeismicShockwave");
        var m4a = ps4a.main; m4a.duration = 0.7f; m4a.loop = false; m4a.playOnAwake = false; m4a.startLifetime = 0.55f; m4a.startSpeed = 0f; m4a.startSize = 9.2f;
        var em4a = ps4a.emission; em4a.rateOverTime = 0f; em4a.SetBursts(new[] { new ParticleSystem.Burst(0f, 1), new ParticleSystem.Burst(0.08f, 1) });
        var sz4a = ps4a.sizeOverLifetime; sz4a.enabled = true; sz4a.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 0.2f), new Keyframe(1f, 1.3f)));
        var ren4a = ps4a.GetComponent<ParticleSystemRenderer>(); ren4a.renderMode = ParticleSystemRenderMode.HorizontalBillboard; ren4a.material = shockMat;

        // L4B: Bouncing 3D Stone Debris (Burst 28, Gravity 2.4, Collision3D Bounce 0.50 / Dampen 0.25)
        ParticleSystem ps4b = CreateStoppedPS(root.transform, "L4B_Impact_BouncingStoneDebris");
        var m4b = ps4b.main; m4b.duration = 1.9f; m4b.loop = false; m4b.playOnAwake = false;
        m4b.startLifetime = new ParticleSystem.MinMaxCurve(1.1f, 1.85f); m4b.startSpeed = new ParticleSystem.MinMaxCurve(6.5f, 13.5f);
        m4b.startSize = new ParticleSystem.MinMaxCurve(0.45f, 1.05f); m4b.gravityModifier = 2.4f; m4b.simulationSpace = ParticleSystemSimulationSpace.World;
        var em4b = ps4b.emission; em4b.rateOverTime = 0f; em4b.SetBursts(new[] { new ParticleSystem.Burst(0f, 28) });
        var sh4b = ps4b.shape; sh4b.enabled = true; sh4b.shapeType = ParticleSystemShapeType.Cone; sh4b.angle = 52f; sh4b.radius = 1.1f; sh4b.rotation = new Vector3(-90f, 0f, 0f);
        var col4b = ps4b.collision; col4b.enabled = true; col4b.type = ParticleSystemCollisionType.World; col4b.mode = ParticleSystemCollisionMode.Collision3D;
        col4b.bounce = 0.50f; col4b.dampen = 0.25f;
        var ren4b = ps4b.GetComponent<ParticleSystemRenderer>(); ren4b.renderMode = ParticleSystemRenderMode.Mesh; ren4b.mesh = _rtStoneMesh; ren4b.material = _rtStoneLitMat;

        // L4C: Stone Dust Cloud (Alpha Blend, Gravity -0.18, Burst 24)
        ParticleSystem ps4c = CreateStoppedPS(root.transform, "L4C_Residual_StoneDustCloud");
        var m4c = ps4c.main; m4c.duration = 2.2f; m4c.loop = false; m4c.playOnAwake = false;
        m4c.startLifetime = new ParticleSystem.MinMaxCurve(1.2f, 2.1f); m4c.startSpeed = new ParticleSystem.MinMaxCurve(1.2f, 3.6f);
        m4c.startSize = new ParticleSystem.MinMaxCurve(1.8f, 3.4f); m4c.gravityModifier = -0.18f; m4c.simulationSpace = ParticleSystemSimulationSpace.World;
        var em4c = ps4c.emission; em4c.rateOverTime = 0f; em4c.SetBursts(new[] { new ParticleSystem.Burst(0f, 24) });
        var sh4c = ps4c.shape; sh4c.enabled = true; sh4c.shapeType = ParticleSystemShapeType.Circle; sh4c.radius = 2.2f; sh4c.rotation = new Vector3(-90f, 0f, 0f);
        ps4c.GetComponent<ParticleSystemRenderer>().material = dustMat;

        return root;
    }

    private static TrailRenderer CreateWindTrail(Transform parent, string name, float width, Material mat)
    {
        GameObject go = new GameObject(name);
        go.transform.SetParent(parent, false);
        TrailRenderer tr = go.AddComponent<TrailRenderer>();
        tr.time = 0.32f; tr.minVertexDistance = 0.08f;
        tr.widthCurve = new AnimationCurve(new Keyframe(0f, width), new Keyframe(0.55f, width * 0.45f), new Keyframe(1f, 0f));
        Gradient g = new Gradient();
        g.SetKeys(
            new[] { new GradientColorKey(new Color(0.94f, 0.96f, 1f), 0f), new GradientColorKey(new Color(0.58f, 0.60f, 0.64f), 1f) },
            new[] { new GradientAlphaKey(0.88f, 0f), new GradientAlphaKey(0f, 1f) });
        tr.colorGradient = g;
        tr.sharedMaterial = mat;
        tr.shadowCastingMode = ShadowCastingMode.Off; tr.receiveShadows = false;
        tr.emitting = false;
        return tr;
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
/// 2-Phase Runner for the 1 Giant + 4 Orbiting Satellite Stone Meteors:
/// Phase 1 (Coalesce 0.00s - 1.15s): Ease-Out scale 0.05 -> targetScale, compress satellite orbit 1.55x -> 1.0x while spinning.
/// Phase 2 (Plunge): Enable 5 wind trails + 3D wind cone + wind streaks, plunge at 34 m/s -> trigger impact &amp; detach trails cleanly.
/// </summary>
public class StoneMeteorClusterRunner : MonoBehaviour
{
    public Transform giantMeteorTransform;
    public Transform satelliteOrbitRing;
    public Transform[] satelliteMeteors;
    public TrailRenderer[] windTrails;
    public ParticleSystem plungeWindCone;
    public ParticleSystem passingWindStreaks;

    private MMOMageSkillXStoneMeteorVFX _owner;
    private Vector3 _groundImpactPos;
    private Vector3 _groundNormal;
    private float _targetScale = 1f;
    private float _gatherDuration = 1.15f;
    private float _fallSpeed = 34f;
    private float _giantSpinSpeed = 480f;
    private float _orbitSpeed = 320f;
    private float _baseOrbitRadius = 2.65f;

    private float _elapsed;
    private bool _plungeStarted;
    private bool _impacted;
    private bool _initialized;

    public void Initialize(
        MMOMageSkillXStoneMeteorVFX owner,
        Vector3 skyStartPos,
        Vector3 groundImpactPos,
        Vector3 groundNormal,
        float targetScale,
        float gatherDuration,
        float fallSpeed,
        float giantSpinSpeed,
        float orbitSpeed,
        float baseOrbitRadius)
    {
        _owner = owner;
        _groundImpactPos = groundImpactPos;
        _groundNormal = groundNormal;
        _targetScale = targetScale;
        _gatherDuration = Mathf.Max(0.15f, gatherDuration);
        _fallSpeed = Mathf.Max(5f, fallSpeed);
        _giantSpinSpeed = giantSpinSpeed;
        _orbitSpeed = orbitSpeed;
        _baseOrbitRadius = baseOrbitRadius;

        transform.position = skyStartPos;
        transform.localScale = Vector3.one * 0.05f;

        if (windTrails != null)
        {
            for (int i = 0; i < windTrails.Length; i++)
            {
                if (windTrails[i] == null) continue;
                windTrails[i].emitting = false;
                windTrails[i].Clear();
            }
        }
        if (plungeWindCone != null) plungeWindCone.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        if (passingWindStreaks != null) passingWindStreaks.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

        _elapsed = 0f;
        _plungeStarted = false;
        _impacted = false;
        _initialized = true;
    }

    private void Update()
    {
        if (!_initialized || _impacted) return;

        float dt = Time.deltaTime;
        _elapsed += dt;

        // Spin giant meteor & satellites continuously
        if (giantMeteorTransform != null)
            giantMeteorTransform.Rotate(new Vector3(0.45f, 1f, 0.35f) * (_giantSpinSpeed * dt), Space.Self);

        if (satelliteOrbitRing != null)
            satelliteOrbitRing.Rotate(new Vector3(0.22f, 1f, 0.18f) * (_orbitSpeed * dt), Space.Self);

        if (satelliteMeteors != null)
        {
            float satSpin = _giantSpinSpeed * 1.35f * dt;
            for (int i = 0; i < satelliteMeteors.Length; i++)
            {
                if (satelliteMeteors[i] != null)
                    satelliteMeteors[i].Rotate(new Vector3(0.6f, 1f, 0.5f) * satSpin, Space.Self);
            }
        }

        // Phase 1: Coalesce on sky (0.00s -> gatherDuration)
        if (_elapsed < _gatherDuration)
        {
            float t = Mathf.Clamp01(_elapsed / _gatherDuration);
            float easeOut = 1f - Mathf.Pow(1f - t, 3f);
            transform.localScale = Vector3.one * Mathf.Lerp(0.05f, _targetScale, easeOut);

            float radiusFactor = Mathf.Lerp(1.55f, 1.0f, easeOut);
            if (satelliteMeteors != null)
            {
                for (int i = 0; i < satelliteMeteors.Length; i++)
                {
                    if (satelliteMeteors[i] == null) continue;
                    float ang = i * 90f * Mathf.Deg2Rad;
                    float r = _baseOrbitRadius * radiusFactor;
                    satelliteMeteors[i].localPosition = new Vector3(Mathf.Cos(ang) * r, 0f, Mathf.Sin(ang) * r);
                }
            }
            return;
        }

        // Enter Phase 2: Plunge at 45-degree angle!
        if (!_plungeStarted)
        {
            _plungeStarted = true;
            transform.localScale = Vector3.one * _targetScale;

            // Aim the 3D plunge wind cone exactly along the 45-degree diagonal dive direction
            Vector3 plungeDir = (_groundImpactPos - transform.position).normalized;
            if (plungeWindCone != null && plungeDir.sqrMagnitude > 0.001f)
            {
                plungeWindCone.transform.rotation = Quaternion.LookRotation(plungeDir, Vector3.up);
            }

            if (windTrails != null)
            {
                for (int i = 0; i < windTrails.Length; i++)
                {
                    if (windTrails[i] == null) continue;
                    windTrails[i].Clear();
                    windTrails[i].emitting = true;
                }
            }
            if (plungeWindCone != null) plungeWindCone.Play(true);
            if (passingWindStreaks != null) passingWindStreaks.Play(true);
        }

        // Move straight down to ground impact point
        Vector3 toGround = _groundImpactPos - transform.position;
        float dist = toGround.magnitude;
        float step = _fallSpeed * dt;

        if (dist <= step + 0.15f)
        {
            transform.position = _groundImpactPos;
            TriggerGroundImpact();
        }
        else
        {
            transform.position += (toGround / dist) * step;
        }
    }

    private void TriggerGroundImpact()
    {
        _impacted = true;

        // Detach all 5 TrailRenderers so sky wind streaks fade out cleanly
        if (windTrails != null)
        {
            for (int i = 0; i < windTrails.Length; i++)
            {
                if (windTrails[i] == null) continue;
                windTrails[i].transform.SetParent(null, true);
                windTrails[i].emitting = false;
                windTrails[i].autodestruct = true;
            }
        }

        if (_owner != null)
            _owner.HandleMeteorClusterImpact(_groundImpactPos, _groundNormal);

        Destroy(gameObject);
    }
}
