using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

/// <summary>
/// AAA Boss VFX System: 4-Meteor Shower &amp; Crater Impact VFX (4 Layers / 3 Prefabs)
/// Designed for Dragon Usurper Red ("Fly Flame Attack") in Unity 6 (URP).
/// Features:
/// - Auto-Animator Sync for Read-Only FBX clips (default: "Fly Flame Attack" @ 0.35 normalizedTime)
/// - Staggered 4-meteor barrage at 35, 145, 225, 315 degrees with ground Raycast
/// - 3D spinning magma meteors (420 deg/s) with detached TrailRenderer fadeout, crater explosion,
///   bouncing 3D lava rocks (Collision3D), and MicroCameraShake
/// - Dual Input System hotkey [U] + Bottom-Left OnGUI status HUD
/// </summary>
public class MMOMeteorShowerVFX : MonoBehaviour
{
    [Serializable]
    public class MeteorAnimSyncRule
    {
        [Tooltip("Exact Animator State Name (e.g. 'Fly Flame Attack')")]
        public string animatorStateName = "Fly Flame Attack";

        [Tooltip("Animator Layer Index (default 0 = Base Layer)")]
        public int layerIndex = 0;

        [Tooltip("Normalized time (0.0 - 1.0) to launch the 4-meteor barrage")]
        [Range(0f, 1f)]
        public float triggerNormalizedTime = 0.35f;

        [NonSerialized] public int lastTriggeredLoop = -1;
        [NonSerialized] public bool wasInState = false;
    }

    [Header("1. 3 VFX Prefabs (4-Layer Architecture)")]
    [Tooltip("Optional Layer 0: Dark apocalyptic storm cloud canopy in the sky where meteors emerge")]
    public GameObject skyDarkCloudPrefab;

    [Tooltip("Prefab 1 — Layer 1: Ground Target Warning Telegraph Ring")]
    public GameObject warningTelegraphPrefab;

    [Tooltip("Prefab 2 — Layers 2 & 3: Spinning 3D Magma Meteor + Head Aura + Fire Trail + Sky Embers")]
    public GameObject fallingMeteorPrefab;

    [Tooltip("Prefab 3 — Layer 4: Crater Flash + Magma Burst + Bouncing 3D Lava Rocks + Shockwave + Smoke")]
    public GameObject craterExplosionPrefab;

    [Header("2. 4-Meteor Barrage Trajectory & Scale (Dragon Usurper Red)")]
    [Tooltip("Forward distance in front of Dragon Usurper Red for the center of the meteor shower")]
    public float forwardCastDistance = 10.5f;

    [Tooltip("Radius around the center point where the 4 meteors impact (35, 145, 225, 315 deg)")]
    public float impactSpreadRadius = 4.2f;

    [Tooltip("Height above ground where each meteor spawns in the sky")]
    public float skySpawnHeight = 18.0f;

    [Tooltip("Backward offset along dragon's forward axis so meteors fall diagonally forward")]
    public float skyBackwardOffset = 10.0f;

    [Tooltip("Scale multiplier applied to each falling 3D meteor")]
    public float meteorScale = 1.35f;

    [Tooltip("Flight time (seconds) from sky spawn to ground impact (also warning telegraph duration)")]
    public float meteorFallDuration = 0.85f;

    [Tooltip("Delay (seconds) between launching each of the 4 meteors")]
    public float staggerDelayBetweenMeteors = 0.22f;

    [Tooltip("Spin speed (degrees/sec) of the 3D jagged magma meteor while falling")]
    public float meteorSpinSpeed = 420f;

    [Header("3. Ground Raycast & Cleanup")]
    public LayerMask groundLayer = ~(1 << 2);
    public float raycastStartHeight = 25f;
    public float raycastMaxDistance = 60f;
    public float groundSurfaceOffset = 0.06f;
    public float explosionDestroyDelay = 4.8f;

    [Header("4. Auto-Animator Sync (Read-Only FBX Support)")]
    public Animator targetAnimator;
    public bool enableAutoAnimatorSync = true;
    public List<MeteorAnimSyncRule> meteorSyncRules = new List<MeteorAnimSyncRule>
    {
        new MeteorAnimSyncRule
        {
            animatorStateName = "Fly Flame Attack",
            layerIndex = 0,
            triggerNormalizedTime = 0.35f
        }
    };

    [Header("5. Micro Camera Shake")]
    public bool enableCameraShake = true;
    public float shakeDuration = 0.28f;
    public float shakeIntensity = 0.32f;
    public float shakeMaxDistance = 40f;

    [Header("6. Test Controls & Bottom-Left OnGUI HUD")]
    public bool enableTestHotkey = true;
    public KeyCode testCastKey = KeyCode.U;
    public bool showDebugHUD = true;

    // Runtime state
    private static readonly float[] MeteorAnglesDeg = { 35f, 145f, 225f, 315f };
    private Collider[] _selfColliders;
    private Coroutine _shakeCoroutine;
    private Vector3 _appliedShakeOffset = Vector3.zero;
    private int _activeMeteorCount;
    private int _totalCastsCount;
    private string _lastStateDebug = "Idle";
    private EnemyNPC _ownerNpc;
    private bool _ownerNpcLookedUp;

    private bool IsOwnerNpcDisengaged()
    {
        if (!_ownerNpcLookedUp)
        {
            _ownerNpc = GetComponentInParent<EnemyNPC>();
            _ownerNpcLookedUp = true;
        }
        if (_ownerNpc == null) return false;
        return !_ownerNpc.IsSpawned || !_ownerNpc.IsAlive ||
               _ownerNpc.State == NpcState.Idle ||
               _ownerNpc.State == NpcState.Patrol ||
               _ownerNpc.State == NpcState.Returning;
    }

    private void Awake()
    {
        if (targetAnimator == null)
        {
            targetAnimator = GetComponent<Animator>();
            if (targetAnimator == null)
                targetAnimator = GetComponentInChildren<Animator>();
        }

        _selfColliders = GetComponentsInChildren<Collider>(true);
    }

    private void Update()
    {
        if (enableAutoAnimatorSync && targetAnimator != null)
        {
            UpdateAutoAnimatorSync();
        }

        if (enableTestHotkey && WasKeyPressedDown(testCastKey))
        {
            AnimEvent_CastMeteors();
        }
    }

    private void OnDisable()
    {
        ResetCameraShakeOffset();
    }

#if UNITY_EDITOR
    private void OnGUI()
    {
        if (!showDebugHUD) return;

        float width = 370f;
        float height = 108f;
        Rect panel = new Rect(14f, Screen.height - height - 14f, width, height);

        GUI.color = new Color(0.12f, 0.04f, 0.02f, 0.80f);
        GUI.Box(panel, GUIContent.none);
        GUI.color = Color.white;

        GUILayout.BeginArea(new Rect(panel.x + 10f, panel.y + 8f, panel.width - 20f, panel.height - 16f));
        GUIStyle titleStyle = new GUIStyle(GUI.skin.label) { fontStyle = FontStyle.Bold };
        titleStyle.normal.textColor = new Color(1f, 0.48f, 0.14f);
        GUILayout.Label($"[Dragon Usurper Red] 4-Meteor Shower VFX", titleStyle);
        GUILayout.Label($"สถานะ: {(_activeMeteorCount > 0 ? $"กำลังตก ({_activeMeteorCount} ลูก)" : "พร้อมทำงาน")} | ปล่อยแล้ว: {_totalCastsCount} ชุด");
        GUILayout.Label($"Animator Sync: Fly Flame Attack @ 0.35 ({_lastStateDebug})");
        GUILayout.Label($"ปุ่มทดสอบ: กด [{testCastKey}] เพื่อเรียกฝนอุกกาบาต 4 ลูกด้านหน้ามังกร");
        GUILayout.EndArea();
    }
#endif

    // =========================================================================
    // PUBLIC API & ANIMATION EVENT
    // =========================================================================

    /// <summary>
    /// Animation Event or hotkey entry point: casts the 4-meteor shower in front of Dragon Usurper Red.
    /// </summary>
    public void AnimEvent_CastMeteors()
    {
        Vector3 flatForward = transform.forward;
        flatForward.y = 0f;
        if (flatForward.sqrMagnitude < 0.0001f)
            flatForward = Vector3.forward;
        flatForward.Normalize();

        Vector3 centerWorldPos = transform.position + flatForward * forwardCastDistance;
        CastMeteorShower(centerWorldPos);
    }

    /// <summary>
    /// Launches a staggered 4-meteor barrage centered around centerWorldPos.
    /// </summary>
    public void CastMeteorShower(Vector3 centerWorldPos)
    {
        _totalCastsCount++;
        StartCoroutine(SpawnMeteorBarrageRoutine(centerWorldPos));
    }

    // =========================================================================
    // BARRAGE ROUTINE & GROUND RAYCAST
    // =========================================================================

    private IEnumerator SpawnMeteorBarrageRoutine(Vector3 centerWorldPos)
    {
        Vector3 flatForward = transform.forward;
        flatForward.y = 0f;
        if (flatForward.sqrMagnitude < 0.0001f)
            flatForward = Vector3.forward;
        flatForward.Normalize();

        Quaternion facingRot = Quaternion.LookRotation(flatForward, Vector3.up);

        // Layer 0: Spawn ominous dark storm cloud mass high in the sky where the 4 meteors emerge
        Vector3 cloudCenterPos = centerWorldPos - flatForward * skyBackwardOffset + Vector3.up * (skySpawnHeight + 1.0f);
        SpawnSkyDarkCloudCanopy(cloudCenterPos);

        for (int i = 0; i < MeteorAnglesDeg.Length; i++)
        {
            float rad = MeteorAnglesDeg[i] * Mathf.Deg2Rad;
            Vector3 localRadial = new Vector3(Mathf.Cos(rad), 0f, Mathf.Sin(rad)) * impactSpreadRadius;
            Vector3 sampleWorldPos = centerWorldPos + facingRot * localRadial;

            Vector3 groundHitPos = sampleWorldPos;
            Vector3 groundNormal = Vector3.up;
            if (TryRaycastGround(sampleWorldPos, out Vector3 hitPt, out Vector3 hitNorm))
            {
                groundHitPos = hitPt + hitNorm * groundSurfaceOffset;
                groundNormal = hitNorm;
            }
            else
            {
                groundHitPos.y = transform.position.y + groundSurfaceOffset;
            }

            Vector3 skyStartPos = groundHitPos - flatForward * skyBackwardOffset + Vector3.up * skySpawnHeight;

            // Layer 1: Spawn Warning Telegraph Ring on the ground
            GameObject warningObj = SpawnWarningTelegraph(groundHitPos, groundNormal);

            // Layers 2 & 3: Spawn Spinning 3D Magma Meteor projectile flying diagonally from skyStartPos -> groundHitPos
            SpawnFallingMeteor(skyStartPos, groundHitPos, groundNormal, warningObj);

            if (i < MeteorAnglesDeg.Length - 1 && staggerDelayBetweenMeteors > 0f)
                yield return new WaitForSeconds(staggerDelayBetweenMeteors);
        }
    }

    private void SpawnSkyDarkCloudCanopy(Vector3 skyCenterPos)
    {
        GameObject cloudObj = skyDarkCloudPrefab != null
            ? Instantiate(skyDarkCloudPrefab, skyCenterPos, Quaternion.identity)
            : CreateRuntimeSkyDarkCloudFallback(skyCenterPos);

        float totalCloudLife = meteorFallDuration + staggerDelayBetweenMeteors * MeteorAnglesDeg.Length + 2.8f;
        Destroy(cloudObj, totalCloudLife);
    }

    private GameObject SpawnWarningTelegraph(Vector3 groundPos, Vector3 groundNormal)
    {
        Quaternion rot = Quaternion.FromToRotation(Vector3.up, groundNormal);
        GameObject warning = warningTelegraphPrefab != null
            ? Instantiate(warningTelegraphPrefab, groundPos, rot)
            : CreateRuntimeWarningFallback(groundPos, rot);

        Destroy(warning, meteorFallDuration + 0.35f);
        return warning;
    }

    private void SpawnFallingMeteor(Vector3 skyStartPos, Vector3 groundHitPos, Vector3 groundNormal, GameObject warningObj)
    {
        Vector3 travelDir = (groundHitPos - skyStartPos).normalized;
        Quaternion initRot = travelDir.sqrMagnitude > 0.001f ? Quaternion.LookRotation(travelDir, Vector3.up) : Quaternion.identity;

        GameObject meteorObj = fallingMeteorPrefab != null
            ? Instantiate(fallingMeteorPrefab, skyStartPos, initRot)
            : CreateRuntimeFallingMeteorFallback(skyStartPos, initRot);

        meteorObj.transform.localScale = Vector3.one * meteorScale;

        _activeMeteorCount++;
        MeteorFallRunner runner = meteorObj.AddComponent<MeteorFallRunner>();
        runner.Initialize(
            skyStartPos,
            groundHitPos,
            meteorFallDuration,
            meteorSpinSpeed,
            () => OnMeteorImpacted(meteorObj, groundHitPos, groundNormal, warningObj));
    }

    private void OnMeteorImpacted(GameObject meteorObj, Vector3 groundHitPos, Vector3 groundNormal, GameObject warningObj)
    {
        _activeMeteorCount = Mathf.Max(0, _activeMeteorCount - 1);

        // Clean up warning ring immediately on impact
        if (warningObj != null)
            Destroy(warningObj);

        // Detach TrailRenderers so blazing fire trails in the sky fade out smoothly!
        if (meteorObj != null)
        {
            TrailRenderer[] trails = meteorObj.GetComponentsInChildren<TrailRenderer>(true);
            for (int i = 0; i < trails.Length; i++)
            {
                TrailRenderer tr = trails[i];
                if (tr == null) continue;
                tr.emitting = false;
                tr.transform.SetParent(null, true);
                tr.autodestruct = true;
                Destroy(tr.gameObject, tr.time + 0.6f);
            }

            // Detach World-space sky embers so lingering sparks fade cleanly
            ParticleSystem[] psList = meteorObj.GetComponentsInChildren<ParticleSystem>(true);
            for (int i = 0; i < psList.Length; i++)
            {
                ParticleSystem ps = psList[i];
                if (ps != null && ps.main.simulationSpace == ParticleSystemSimulationSpace.World)
                {
                    ps.Stop(false, ParticleSystemStopBehavior.StopEmitting);
                    ps.transform.SetParent(null, true);
                    Destroy(ps.gameObject, ps.main.startLifetime.constantMax + 0.5f);
                }
            }

            Destroy(meteorObj);
        }

        // Layer 4: Spawn Crater Explosion + Bouncing 3D Lava Rocks + Shockwave + Volcanic Smoke
        Quaternion rot = Quaternion.FromToRotation(Vector3.up, groundNormal);
        GameObject explosionObj = craterExplosionPrefab != null
            ? Instantiate(craterExplosionPrefab, groundHitPos, rot)
            : CreateRuntimeCraterExplosionFallback(groundHitPos, rot);

        ParticleSystem[] expSystems = explosionObj.GetComponentsInChildren<ParticleSystem>(true);
        for (int i = 0; i < expSystems.Length; i++)
        {
            if (expSystems[i] != null)
                expSystems[i].Play(true);
        }

        Destroy(explosionObj, Mathf.Max(2f, explosionDestroyDelay));

        if (enableCameraShake)
            TriggerMicroCameraShake(groundHitPos);
    }

    private bool TryRaycastGround(Vector3 samplePos, out Vector3 hitPoint, out Vector3 hitNormal)
    {
        Vector3 origin = samplePos + Vector3.up * raycastStartHeight;
        RaycastHit[] hits = Physics.RaycastAll(origin, Vector3.down, raycastMaxDistance, groundLayer, QueryTriggerInteraction.Ignore);

        float bestDist = float.MaxValue;
        bool found = false;
        hitPoint = samplePos;
        hitNormal = Vector3.up;

        for (int i = 0; i < hits.Length; i++)
        {
            Collider col = hits[i].collider;
            if (col == null || IsSelfCollider(col)) continue;

            if (hits[i].distance < bestDist)
            {
                bestDist = hits[i].distance;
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
            {
                if (_selfColliders[i] == col) return true;
            }
        }
        return false;
    }

    // =========================================================================
    // AUTO-ANIMATOR SYNC (READ-ONLY FBX SUPPORT FOR "Fly Flame Attack")
    // =========================================================================

    private void UpdateAutoAnimatorSync()
    {
        if (meteorSyncRules == null || meteorSyncRules.Count == 0) return;
        if (IsOwnerNpcDisengaged())
        {
            for (int i = 0; i < meteorSyncRules.Count; i++)
            {
                if (meteorSyncRules[i] == null) continue;
                meteorSyncRules[i].wasInState = false;
                meteorSyncRules[i].lastTriggeredLoop = -1;
            }
            return;
        }

        for (int i = 0; i < meteorSyncRules.Count; i++)
        {
            MeteorAnimSyncRule rule = meteorSyncRules[i];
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
                rule.wasInState = false;
                rule.lastTriggeredLoop = -1;
                continue;
            }

            rule.wasInState = true;
            float normTime = info.normalizedTime;
            int currentLoop = Mathf.FloorToInt(normTime);
            float loopFraction = normTime - currentLoop;
            _lastStateDebug = $"{rule.animatorStateName} ({loopFraction:F2})";

            if (loopFraction >= rule.triggerNormalizedTime && rule.lastTriggeredLoop != currentLoop)
            {
                rule.lastTriggeredLoop = currentLoop;
                AnimEvent_CastMeteors();
            }
        }
    }

    // =========================================================================
    // MICRO CAMERA SHAKE
    // =========================================================================

    private void TriggerMicroCameraShake(Vector3 impactPos)
    {
        Camera cam = MultiplayerPerformanceManager.CachedMainCamera ?? Camera.main;
        if (cam == null) return;

        float dist = Vector3.Distance(cam.transform.position, impactPos);
        if (dist > shakeMaxDistance) return;

        float falloff = Mathf.Clamp01(1f - (dist / Mathf.Max(0.01f, shakeMaxDistance)));
        float strength = shakeIntensity * falloff;
        if (strength <= 0.001f) return;

        if (_shakeCoroutine != null)
        {
            StopCoroutine(_shakeCoroutine);
            ResetCameraShakeOffset();
        }

        _shakeCoroutine = StartCoroutine(CoMicroCameraShake(cam, shakeDuration, strength));
    }

    private IEnumerator CoMicroCameraShake(Camera cam, float duration, float strength)
    {
        float elapsed = 0f;
        while (elapsed < duration && cam != null)
        {
            cam.transform.localPosition -= _appliedShakeOffset;
            float decay = 1f - (elapsed / Mathf.Max(0.001f, duration));
            Vector3 offset = UnityEngine.Random.insideUnitSphere * (strength * decay * decay);
            offset.z *= 0.3f;
            _appliedShakeOffset = offset;
            cam.transform.localPosition += _appliedShakeOffset;

            elapsed += Time.deltaTime;
            yield return null;
        }

        ResetCameraShakeOffset();
        _shakeCoroutine = null;
    }

    private void ResetCameraShakeOffset()
    {
        Camera cam = MultiplayerPerformanceManager.CachedMainCamera ?? Camera.main;
        if (cam != null && _appliedShakeOffset.sqrMagnitude > 0f)
        {
            cam.transform.localPosition -= _appliedShakeOffset;
        }
        _appliedShakeOffset = Vector3.zero;
    }

    // =========================================================================
    // DUAL INPUT SYSTEM SUPPORT (NEW INPUT SYSTEM + LEGACY INPUT)
    // =========================================================================

    private static bool WasKeyPressedDown(KeyCode kc)
    {
        bool pressed = false;
#if ENABLE_INPUT_SYSTEM
        Keyboard kb = Keyboard.current;
        if (kb != null && TryConvertKeyCode(kc, out Key key))
        {
            if (kb[key].wasPressedThisFrame)
                pressed = true;
        }
#endif
#if ENABLE_LEGACY_INPUT_MANAGER
        if (!pressed && Input.GetKeyDown(kc))
            pressed = true;
#endif
        return pressed;
    }

#if ENABLE_INPUT_SYSTEM
    private static bool TryConvertKeyCode(KeyCode kc, out Key key)
    {
        if (kc == KeyCode.U) { key = Key.U; return true; }
        if (Enum.TryParse(kc.ToString(), true, out Key parsed)) { key = parsed; return true; }
        key = Key.None;
        return false;
    }
#endif

    // =========================================================================
    // PROCEDURAL 3D METEOR MESH (10 VERTICES, 16 TRIANGULAR FACES)
    // =========================================================================

    public static Mesh CreateJaggedMeteor3DMesh(string meshName = "Mesh_JaggedMeteor3D")
    {
        // Exact 10 vertices, 16 triangular faces (top/bottom apexes + two staggered 4-vertex rocky rings)
        Vector3[] v = new Vector3[10]
        {
            new Vector3( 0.05f,  0.64f, -0.04f), // 0 top apex
            new Vector3( 0.56f,  0.24f,  0.14f), // 1 upper ring
            new Vector3(-0.08f,  0.28f,  0.60f), // 2
            new Vector3(-0.58f,  0.20f, -0.06f), // 3
            new Vector3( 0.06f,  0.22f, -0.54f), // 4
            new Vector3( 0.42f, -0.22f,  0.46f), // 5 lower ring (rotated 45 deg)
            new Vector3(-0.46f, -0.26f,  0.40f), // 6
            new Vector3(-0.40f, -0.20f, -0.46f), // 7
            new Vector3( 0.46f, -0.24f, -0.40f), // 8
            new Vector3(-0.04f, -0.62f,  0.06f)  // 9 bottom apex
        };

        int[] tris = new int[]
        {
            // Top cap (4 faces)
            0, 2, 1,
            0, 3, 2,
            0, 4, 3,
            0, 1, 4,
            // Middle jagged belt (8 faces)
            1, 2, 5,
            2, 6, 5,
            2, 3, 6,
            3, 7, 6,
            3, 4, 7,
            4, 8, 7,
            4, 1, 8,
            1, 5, 8,
            // Bottom cap (4 faces)
            9, 5, 6,
            9, 6, 7,
            9, 7, 8,
            9, 8, 5
        };

        Vector2[] uvs = new Vector2[10];
        for (int i = 0; i < 10; i++)
            uvs[i] = new Vector2(0.5f + v[i].x * 0.5f, 0.5f + v[i].y * 0.5f);

        Mesh mesh = new Mesh { name = meshName };
        mesh.vertices = v;
        mesh.uv = uvs;
        mesh.triangles = tris;
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        return mesh;
    }

    // =========================================================================
    // PROCEDURAL LAVA-CRACK ROCK TEXTURES & RUNTIME FALLBACKS
    // =========================================================================

    private static Mesh _rtMeteorMesh;
    private static Texture2D _rtRockAlbedoTex;
    private static Texture2D _rtRockCrackEmissionTex;
    private static Texture2D _rtSoftCloudTex;

    public static void GenerateLavaCrackRockTextures(int size, out Texture2D albedoTex, out Texture2D emissionCrackTex)
    {
        albedoTex = new Texture2D(size, size, TextureFormat.RGBA32, false);
        emissionCrackTex = new Texture2D(size, size, TextureFormat.RGBA32, false);

        // Deterministic Voronoi cell centers for sharp branching volcanic lava cracks
        const int cellCount = 24;
        Vector2[] pts = new Vector2[cellCount];
        System.Random rng = new System.Random(1337);
        for (int i = 0; i < cellCount; i++)
            pts[i] = new Vector2((float)rng.NextDouble(), (float)rng.NextDouble());

        Color[] albPx = new Color[size * size];
        Color[] emPx = new Color[size * size];

        for (int y = 0; y < size; y++)
        {
            float v = (y + 0.5f) / size;
            for (int x = 0; x < size; x++)
            {
                float u = (x + 0.5f) / size;
                // Organic warp for jagged rocky cracks
                float wu = u + (Mathf.PerlinNoise(u * 8f + 1.2f, v * 8f + 3.4f) - 0.5f) * 0.065f;
                float wv = v + (Mathf.PerlinNoise(u * 8f + 6.7f, v * 8f + 2.1f) - 0.5f) * 0.065f;

                float d1 = 99f, d2 = 99f;
                for (int i = 0; i < cellCount; i++)
                {
                    // Tileable wrap-around distance
                    float dx = Mathf.Abs(wu - pts[i].x);
                    if (dx > 0.5f) dx = 1f - dx;
                    float dy = Mathf.Abs(wv - pts[i].y);
                    if (dy > 0.5f) dy = 1f - dy;
                    float dist = Mathf.Sqrt(dx * dx + dy * dy);
                    if (dist < d1) { d2 = d1; d1 = dist; }
                    else if (dist < d2) { d2 = dist; }
                }

                float edge = d2 - d1;
                float crackCore = Mathf.Pow(Mathf.Clamp01(1f - edge / 0.030f), 1.8f);
                float crackHeat = Mathf.Pow(Mathf.Clamp01(1f - edge / 0.065f), 2.4f) * 0.55f;
                float rockNoise = Mathf.PerlinNoise(u * 12f, v * 12f) * 0.65f + Mathf.PerlinNoise(u * 28f + 4f, v * 28f + 9f) * 0.35f;

                // Dark volcanic basalt stone albedo
                float stone = Mathf.Lerp(0.11f, 0.27f, rockNoise) * (1f - crackCore * 0.7f);
                albPx[y * size + x] = new Color(stone * 1.04f, stone * 0.96f, stone * 0.92f, 1f);

                // Sharp glowing red-orange lava veins in the cracks!
                float r = Mathf.Clamp01(crackCore * 1.0f + crackHeat * 0.85f);
                float g = Mathf.Clamp01(crackCore * 0.32f + crackHeat * 0.14f);
                float b = Mathf.Clamp01(crackCore * 0.03f);
                emPx[y * size + x] = new Color(r, g, b, 1f);
            }
        }

        albedoTex.SetPixels(albPx);
        albedoTex.Apply();
        emissionCrackTex.SetPixels(emPx);
        emissionCrackTex.Apply();
    }

    private static Texture2D GetRuntimeSoftCloudTexture()
    {
        if (_rtSoftCloudTex != null) return _rtSoftCloudTex;
        const int sz = 128;
        _rtSoftCloudTex = new Texture2D(sz, sz, TextureFormat.RGBA32, false);
        Color[] px = new Color[sz * sz];
        for (int y = 0; y < sz; y++)
        {
            float dy = ((y + 0.5f) / sz - 0.5f) * 2f;
            for (int x = 0; x < sz; x++)
            {
                float dx = ((x + 0.5f) / sz - 0.5f) * 2f;
                float r = Mathf.Sqrt(dx * dx + dy * dy);
                float mask = Mathf.Pow(Mathf.Clamp01(1f - r), 1.55f);
                float fbm = Mathf.PerlinNoise(x * 0.035f + 2f, y * 0.035f + 5f) * 0.65f +
                            Mathf.PerlinNoise(x * 0.09f + 7f, y * 0.09f + 1f) * 0.35f;
                px[y * sz + x] = new Color(0.95f, 0.92f, 0.92f, Mathf.Clamp01(mask * (0.45f + fbm * 0.85f)));
            }
        }
        _rtSoftCloudTex.SetPixels(px);
        _rtSoftCloudTex.Apply();
        return _rtSoftCloudTex;
    }

    private static Material CreateRuntimeLavaCrackRockMaterial()
    {
        if (_rtRockAlbedoTex == null || _rtRockCrackEmissionTex == null)
            GenerateLavaCrackRockTextures(256, out _rtRockAlbedoTex, out _rtRockCrackEmissionTex);

        Shader lit = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
        Material mat = new Material(lit);
        if (mat.HasProperty("_BaseMap")) mat.SetTexture("_BaseMap", _rtRockAlbedoTex);
        if (mat.HasProperty("_MainTex")) mat.SetTexture("_MainTex", _rtRockAlbedoTex);
        if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", Color.white);
        if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", 0.16f);
        if (mat.HasProperty("_EmissionMap")) mat.SetTexture("_EmissionMap", _rtRockCrackEmissionTex);
        if (mat.HasProperty("_EmissionColor"))
        {
            mat.EnableKeyword("_EMISSION");
            mat.SetColor("_EmissionColor", new Color(1f * 3.8f, 0.28f * 3.8f, 0.02f * 3.8f));
        }
        return mat;
    }

    private GameObject CreateRuntimeSkyDarkCloudFallback(Vector3 skyPos)
    {
        GameObject root = new GameObject("VFX_MeteorSkyDarkClouds_RuntimeFallback");
        root.transform.position = skyPos;

        Material darkCloudMat = CreateRuntimeParticleMaterial(false, new Color(0.06f, 0.05f, 0.06f, 0.92f));
        if (darkCloudMat.HasProperty("_BaseMap")) darkCloudMat.SetTexture("_BaseMap", GetRuntimeSoftCloudTexture());
        Material glowMat = CreateRuntimeParticleMaterial(true, Color.white);
        if (glowMat.HasProperty("_BaseMap")) glowMat.SetTexture("_BaseMap", GetRuntimeSoftCloudTexture());

        // L0A: Huge Swirling Black Storm Clouds in the Sky
        GameObject clouds = new GameObject("L0A_Sky_DarkStormClouds");
        clouds.transform.SetParent(root.transform, false);
        ParticleSystem psC = clouds.AddComponent<ParticleSystem>();
        psC.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var mc = psC.main;
        mc.duration = 2.6f; mc.loop = false;
        mc.startLifetime = new ParticleSystem.MinMaxCurve(2.2f, 3.4f);
        mc.startSpeed = new ParticleSystem.MinMaxCurve(0.4f, 1.4f);
        mc.startSize = new ParticleSystem.MinMaxCurve(7.5f, 13.5f);
        mc.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
        mc.startColor = new Color(0.05f, 0.04f, 0.05f, 0.92f);
        mc.simulationSpace = ParticleSystemSimulationSpace.World;
        var emc = psC.emission; emc.rateOverTime = 16f; emc.SetBursts(new[] { new ParticleSystem.Burst(0f, 18) });
        var shc = psC.shape; shc.shapeType = ParticleSystemShapeType.Circle; shc.radius = 7.5f; shc.rotation = new Vector3(90f, 0f, 0f);
        var rotc = psC.rotationOverLifetime; rotc.enabled = true; rotc.z = new ParticleSystem.MinMaxCurve(-0.45f, 0.45f);
        var colc = psC.colorOverLifetime; colc.enabled = true;
        Gradient gc = new Gradient();
        gc.SetKeys(
            new[] { new GradientColorKey(new Color(0.07f, 0.05f, 0.06f), 0f), new GradientColorKey(new Color(0.03f, 0.03f, 0.04f), 1f) },
            new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(0.92f, 0.18f), new GradientAlphaKey(0.85f, 0.72f), new GradientAlphaKey(0f, 1f) });
        colc.color = new ParticleSystem.MinMaxGradient(gc);
        psC.GetComponent<ParticleSystemRenderer>().material = darkCloudMat;

        // L0B: Red-Orange Apocalyptic Sky Rift Glow underneath the black clouds
        GameObject rift = new GameObject("L0B_Sky_CloudCoreMagmaGlow");
        rift.transform.SetParent(root.transform, false);
        rift.transform.localPosition = new Vector3(0f, -1.2f, 0f);
        ParticleSystem psR = rift.AddComponent<ParticleSystem>();
        psR.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var mr = psR.main;
        mr.duration = 2.2f; mr.loop = false;
        mr.startLifetime = new ParticleSystem.MinMaxCurve(1.6f, 2.4f);
        mr.startSpeed = 0.2f;
        mr.startSize = new ParticleSystem.MinMaxCurve(5.5f, 9.5f);
        mr.startColor = new Color(1f * 2.6f, 0.20f * 2.6f, 0.02f, 0.75f);
        var emr = psR.emission; emr.rateOverTime = 6f; emr.SetBursts(new[] { new ParticleSystem.Burst(0f, 6) });
        var shr = psR.shape; shr.shapeType = ParticleSystemShapeType.Circle; shr.radius = 4.5f; shr.rotation = new Vector3(90f, 0f, 0f);
        psR.GetComponent<ParticleSystemRenderer>().material = glowMat;

        return root;
    }

    private GameObject CreateRuntimeWarningFallback(Vector3 pos, Quaternion rot)
    {
        GameObject root = new GameObject("VFX_MeteorWarning_RuntimeFallback");
        root.transform.SetPositionAndRotation(pos, rot);
        ParticleSystem ps = root.AddComponent<ParticleSystem>();
        var m = ps.main;
        m.loop = true; m.startLifetime = meteorFallDuration; m.startSpeed = 0f;
        m.startSize = 3.2f;
        m.startColor = new Color(1f * 3.8f, 0.25f * 3.8f, 0.04f * 3.8f, 1f);
        var em = ps.emission; em.rateOverTime = 0f; em.SetBursts(new[] { new ParticleSystem.Burst(0f, 1) });
        var sh = ps.shape; sh.enabled = false;
        var ren = ps.GetComponent<ParticleSystemRenderer>();
        ren.renderMode = ParticleSystemRenderMode.HorizontalBillboard;
        ren.material = CreateRuntimeParticleMaterial(true, Color.white);
        return root;
    }

    private GameObject CreateRuntimeFallingMeteorFallback(Vector3 pos, Quaternion rot)
    {
        GameObject root = new GameObject("VFX_MeteorFalling_RuntimeFallback");
        root.transform.SetPositionAndRotation(pos, rot);

        if (_rtMeteorMesh == null) _rtMeteorMesh = CreateJaggedMeteor3DMesh("Runtime_JaggedMeteor3D");
        Material lavaCrackMat = CreateRuntimeLavaCrackRockMaterial();

        GameObject rockObj = new GameObject("L2A_Main_3DMagmaMeteor");
        rockObj.transform.SetParent(root.transform, false);
        rockObj.AddComponent<MeshFilter>().sharedMesh = _rtMeteorMesh;
        MeshRenderer mr = rockObj.AddComponent<MeshRenderer>();
        mr.sharedMaterial = lavaCrackMat;

        GameObject trailObj = new GameObject("L3A_Secondary_MeteorFireTrail");
        trailObj.transform.SetParent(root.transform, false);
        TrailRenderer tr = trailObj.AddComponent<TrailRenderer>();
        tr.time = 0.38f;
        tr.widthCurve = new AnimationCurve(new Keyframe(0f, 1.35f), new Keyframe(0.45f, 0.55f), new Keyframe(1f, 0f));
        tr.material = CreateRuntimeParticleMaterial(true, new Color(1f, 0.35f, 0.04f, 1f));

        return root;
    }

    private GameObject CreateRuntimeCraterExplosionFallback(Vector3 pos, Quaternion rot)
    {
        GameObject root = new GameObject("VFX_MeteorCrater_RuntimeFallback");
        root.transform.SetPositionAndRotation(pos, rot);
        if (_rtMeteorMesh == null) _rtMeteorMesh = CreateJaggedMeteor3DMesh("Runtime_JaggedMeteor3D");
        Material lavaCrackMat = CreateRuntimeLavaCrackRockMaterial();

        GameObject rocksObj = new GameObject("L4C_Impact_BouncingLavaRocks");
        rocksObj.transform.SetParent(root.transform, false);
        ParticleSystem ps = rocksObj.AddComponent<ParticleSystem>();
        var m = ps.main;
        m.loop = false; m.startLifetime = new ParticleSystem.MinMaxCurve(1.4f, 2.3f);
        m.startSpeed = new ParticleSystem.MinMaxCurve(6.5f, 13f);
        m.startSize = new ParticleSystem.MinMaxCurve(0.28f, 0.65f);
        m.gravityModifier = 2.2f;
        m.simulationSpace = ParticleSystemSimulationSpace.World;
        var em = ps.emission; em.rateOverTime = 0f; em.SetBursts(new[] { new ParticleSystem.Burst(0f, 18) });
        var sh = ps.shape; sh.shapeType = ParticleSystemShapeType.Hemisphere; sh.radius = 0.8f;
        var col = ps.collision;
        col.enabled = true; col.type = ParticleSystemCollisionType.World; col.mode = ParticleSystemCollisionMode.Collision3D;
        col.bounce = 0.55f; col.dampen = 0.22f;
        var ren = ps.GetComponent<ParticleSystemRenderer>();
        ren.renderMode = ParticleSystemRenderMode.Mesh;
        ren.mesh = _rtMeteorMesh;
        ren.material = lavaCrackMat;

        return root;
    }

    private static Material CreateRuntimeParticleMaterial(bool additive, Color baseColor)
    {
        Shader shader = Shader.Find("Universal Render Pipeline/Particles/Unlit")
                        ?? Shader.Find("Particles/Standard Unlit")
                        ?? Shader.Find("Sprites/Default");
        Material mat = new Material(shader);
        if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", baseColor);
        if (mat.HasProperty("_Color")) mat.SetColor("_Color", baseColor);
        if (mat.HasProperty("_Surface")) mat.SetFloat("_Surface", 1f);
        if (mat.HasProperty("_Blend")) mat.SetFloat("_Blend", additive ? 2f : 0f);
        if (mat.HasProperty("_SrcBlend")) mat.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
        if (mat.HasProperty("_DstBlend")) mat.SetInt("_DstBlend", (int)(additive ? BlendMode.One : BlendMode.OneMinusSrcAlpha));
        if (mat.HasProperty("_ZWrite")) mat.SetInt("_ZWrite", 0);
        mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        mat.DisableKeyword("_ALPHAPREMULTIPLY_ON");
        mat.renderQueue = (int)RenderQueue.Transparent;
        return mat;
    }
}

/// <summary>
/// Runtime projectile mover attached to each falling 3D magma meteor.
/// Flies diagonally from skyStartPos to groundTargetPos while spinning L2A_Main_3DMagmaMeteor at 420 deg/s.
/// </summary>
public class MeteorFallRunner : MonoBehaviour
{
    private Vector3 _startPos;
    private Vector3 _targetPos;
    private float _duration;
    private float _spinSpeed;
    private float _elapsed;
    private bool _impacted;
    private Action _onImpact;
    private Transform _spinMeshTransform;
    private Vector3 _spinAxis;

    public void Initialize(Vector3 startPos, Vector3 targetPos, float duration, float spinSpeed, Action onImpact)
    {
        _startPos = startPos;
        _targetPos = targetPos;
        _duration = Mathf.Max(0.1f, duration);
        _spinSpeed = spinSpeed;
        _onImpact = onImpact;
        _elapsed = 0f;
        _impacted = false;

        _spinMeshTransform = transform.Find("L2A_Main_3DMagmaMeteor") ?? transform;
        _spinAxis = new Vector3(0.65f, 1f, 0.45f).normalized;
    }

    private void Update()
    {
        if (_impacted) return;

        _elapsed += Time.deltaTime;
        float t = Mathf.Clamp01(_elapsed / _duration);
        // Accelerating gravity curve (feels heavy & meteoric!)
        float easedT = Mathf.Lerp(t, t * t, 0.35f);
        transform.position = Vector3.LerpUnclamped(_startPos, _targetPos, easedT);

        if (_spinMeshTransform != null)
        {
            _spinMeshTransform.Rotate(_spinAxis, _spinSpeed * Time.deltaTime, Space.Self);
        }

        if (t >= 1f)
        {
            _impacted = true;
            _onImpact?.Invoke();
        }
    }
}
