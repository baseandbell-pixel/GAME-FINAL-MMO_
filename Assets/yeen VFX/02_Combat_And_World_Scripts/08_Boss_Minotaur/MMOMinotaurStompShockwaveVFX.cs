using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

/// <summary>
/// AAA Boss VFX System: Copper-Gold Stomp Shockwave VFX (4 Layers)
/// Designed for minotaur1 ("attack4_kick" &amp; "attack5_kick") in Unity 6 (URP).
/// Features:
/// - Auto-Animator Sync for Read-Only FBX clips ("attack4_kick" @ 0.45 right foot, "attack5_kick" @ 0.48 left foot)
/// - Automatic left/right foot/hoof bone detection + downward ground Raycast aligned to groundNormal
/// - Heavy MicroCameraShake (0.25s, 0.18 magnitude)
/// - Dual Input System hotkey [V] + Bottom-Left OnGUI status HUD + Runtime 4-layer fallback
/// </summary>
public class MMOMinotaurStompShockwaveVFX : MonoBehaviour
{
    [Serializable]
    public class StompAnimSyncRule
    {
        [Tooltip("Exact Animator State Name (e.g. 'attack4_kick', 'attack5_kick')")]
        public string animatorStateName = "attack4_kick";

        [Tooltip("Animator Layer Index (default 0 = Base Layer)")]
        public int layerIndex = 0;

        [Tooltip("Normalized time (0.0 - 1.0) when Minotaur's hoof slams the ground")]
        [Range(0f, 1f)]
        public float triggerNormalizedTime = 0.45f;

        [Tooltip("True = spawn under Right Foot bone; False = spawn under Left Foot bone")]
        public bool useRightFoot = true;

        [NonSerialized] public int lastTriggeredLoop = -1;
        [NonSerialized] public bool wasInState = false;
    }

    [Header("1. Prefab & Foot Bone References")]
    [Tooltip("4-Layer Copper-Gold Stomp Shockwave Prefab (VFX_CopperStompShockwave.prefab)")]
    public GameObject stompShockwavePrefab;

    [Tooltip("Right foot / hoof bone (auto-detected if left null)")]
    public Transform rightFootBone;

    [Tooltip("Left foot / hoof bone (auto-detected if left null)")]
    public Transform leftFootBone;

    [Header("2. Ground Raycast & Scale")]
    public LayerMask groundLayer = ~(1 << 2);
    public float raycastUpOffset = 2.5f;
    public float raycastMaxDistance = 12f;
    public float groundSurfaceOffset = 0.05f;
    public float stompVfxScale = 1.0f;
    public float vfxDestroyDelay = 3.2f;

    [Header("3. Auto-Animator Sync (Read-Only FBX Support)")]
    public Animator targetAnimator;
    public bool enableAutoAnimatorSync = true;
    public List<StompAnimSyncRule> stompSyncRules = new List<StompAnimSyncRule>
    {
        new StompAnimSyncRule
        {
            animatorStateName = "attack4_kick",
            layerIndex = 0,
            triggerNormalizedTime = 0.45f,
            useRightFoot = true
        },
        new StompAnimSyncRule
        {
            animatorStateName = "attack5_kick",
            layerIndex = 0,
            triggerNormalizedTime = 0.48f,
            useRightFoot = false
        }
    };

    [Header("4. Heavy Micro Camera Shake")]
    public bool enableCameraShake = true;
    public float shakeDuration = 0.25f;
    public float shakeMagnitude = 0.18f;
    public float shakeMaxDistance = 30f;

    [Header("5. Test Controls & Bottom-Left OnGUI HUD")]
    public bool enableTestHotkey = true;
    public KeyCode testStompKey = KeyCode.V;
    public bool showDebugHUD = true;

    // Runtime state
    private Collider[] _selfColliders;
    private Coroutine _shakeCoroutine;
    private Vector3 _appliedShakeOffset = Vector3.zero;
    private bool _nextTestRightFoot = true;
    private int _stompCount;
    private string _lastStompInfo = "Standby";

    // =========================================================================
    // AUTO-BOOTSTRAP FOR MINOTAUR1 IN PLAY MODE
    // =========================================================================

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void RegisterMinotaurAutoBootstrap()
    {
        SceneManager.sceneLoaded -= OnSceneLoadedAttachMinotaur;
        SceneManager.sceneLoaded += OnSceneLoadedAttachMinotaur;
        AttachToMinotaursInActiveScene();
    }

    private static void OnSceneLoadedAttachMinotaur(Scene scene, LoadSceneMode mode)
    {
        AttachToMinotaursInActiveScene();
    }

    private static void AttachToMinotaursInActiveScene()
    {
        Animator[] animators = UnityEngine.Object.FindObjectsByType<Animator>(FindObjectsSortMode.None);
        for (int i = 0; i < animators.Length; i++)
        {
            Animator anim = animators[i];
            if (anim == null || !anim.gameObject.activeInHierarchy) continue;

            string goName = anim.gameObject.name.ToLowerInvariant();
            string ctrlName = anim.runtimeAnimatorController != null
                ? anim.runtimeAnimatorController.name.ToLowerInvariant()
                : string.Empty;

            if (!goName.Contains("minotaur") && !ctrlName.Contains("minotaur")) continue;

            if (anim.GetComponent<MMOMinotaurStompShockwaveVFX>() == null)
            {
                anim.gameObject.AddComponent<MMOMinotaurStompShockwaveVFX>();
                Debug.Log($"[MMOMinotaurStompShockwaveVFX] Auto-attached Copper-Gold Stomp VFX to '{anim.gameObject.name}'. Press V to test.");
            }
        }
    }

    // =========================================================================
    // LIFECYCLE
    // =========================================================================

    private void Awake()
    {
        if (targetAnimator == null)
        {
            targetAnimator = GetComponent<Animator>();
            if (targetAnimator == null)
                targetAnimator = GetComponentInChildren<Animator>();
        }

        _selfColliders = GetComponentsInChildren<Collider>(true);
        AutoDetectFootBones();
    }

    private void Update()
    {
        if (enableAutoAnimatorSync && targetAnimator != null)
        {
            UpdateAutoAnimatorSync();
        }

        if (enableTestHotkey && WasKeyPressedDown(testStompKey))
        {
            TriggerStompShockwave(_nextTestRightFoot);
            _nextTestRightFoot = !_nextTestRightFoot;
        }
    }

    private void OnDisable()
    {
        ResetCameraShakeOffset();
    }

    private void OnGUI()
    {
        if (!showDebugHUD) return;

        float width = 375f;
        float height = 108f;
        Rect panel = new Rect(14f, Screen.height - height - 14f, width, height);

        GUI.color = new Color(0.12f, 0.06f, 0.02f, 0.82f);
        GUI.Box(panel, GUIContent.none);
        GUI.color = Color.white;

        GUILayout.BeginArea(new Rect(panel.x + 10f, panel.y + 8f, panel.width - 20f, panel.height - 16f));
        GUIStyle title = new GUIStyle(GUI.skin.label) { fontStyle = FontStyle.Bold };
        title.normal.textColor = new Color(1f, 0.62f, 0.28f);
        GUILayout.Label($"[minotaur1] Copper-Gold Stomp Shockwave VFX", title);

        string rName = rightFootBone != null ? rightFootBone.name : "Root";
        string lName = leftFootBone != null ? leftFootBone.name : "Root";
        GUILayout.Label($"กระดูกเท้า: R={rName} | L={lName}");
        GUILayout.Label($"สถานะ: {_lastStompInfo} | กระทืบไปแล้ว: {_stompCount} ครั้ง");
        GUILayout.Label($"ปุ่มทดสอบ: กด [{testStompKey}] เพื่อกระทืบคลื่นช็อกเวฟสีทองแดง (ซิงก์ attack4/5_kick)");
        GUILayout.EndArea();
    }

    // =========================================================================
    // PUBLIC API & ANIMATION EVENTS
    // =========================================================================

    /// <summary>
    /// Animation Event callback (defaults to right foot stomp).
    /// </summary>
    public void AnimEvent_StompShockwave()
    {
        TriggerStompShockwave(true);
    }

    /// <summary>
    /// Raycasts from Minotaur's right or left foot onto ground and spawns the 4-layer Copper-Gold Stomp Shockwave.
    /// </summary>
    public void TriggerStompShockwave(bool useRightFoot)
    {
        Transform foot = useRightFoot ? rightFootBone : leftFootBone;
        Vector3 samplePos;
        if (foot != null)
        {
            samplePos = foot.position;
        }
        else
        {
            Vector3 sideOffset = transform.right * (useRightFoot ? 0.45f : -0.45f);
            samplePos = transform.position + transform.forward * 0.85f + sideOffset;
        }

        Vector3 spawnPos = samplePos;
        Vector3 groundNormal = Vector3.up;

        if (TryRaycastGround(samplePos, out Vector3 hitPoint, out Vector3 hitNormal))
        {
            spawnPos = hitPoint + hitNormal * groundSurfaceOffset;
            groundNormal = hitNormal;
        }
        else
        {
            spawnPos.y = transform.position.y + groundSurfaceOffset;
        }

        Quaternion rot = Quaternion.FromToRotation(Vector3.up, groundNormal);
        GameObject instance = stompShockwavePrefab != null
            ? Instantiate(stompShockwavePrefab, spawnPos, rot)
            : CreateRuntimeStompFallback(spawnPos, rot);

        if (Mathf.Abs(stompVfxScale - 1f) > 0.001f)
            instance.transform.localScale = Vector3.one * stompVfxScale;

        ParticleSystem[] systems = instance.GetComponentsInChildren<ParticleSystem>(true);
        for (int i = 0; i < systems.Length; i++)
        {
            if (systems[i] != null) systems[i].Play(true);
        }

        Destroy(instance, Mathf.Max(1.8f, vfxDestroyDelay));

        _stompCount++;
        _lastStompInfo = useRightFoot ? "Right Foot Stomp!" : "Left Foot Stomp!";

        if (enableCameraShake)
            TriggerMicroCameraShake(spawnPos);
    }

    // =========================================================================
    // FOOT BONE AUTO-DETECTION & GROUND RAYCAST
    // =========================================================================

    public void AutoDetectFootBones()
    {
        if (targetAnimator != null && targetAnimator.isHuman)
        {
            if (rightFootBone == null) rightFootBone = targetAnimator.GetBoneTransform(HumanBodyBones.RightFoot);
            if (leftFootBone == null) leftFootBone = targetAnimator.GetBoneTransform(HumanBodyBones.LeftFoot);
        }

        Transform[] all = GetComponentsInChildren<Transform>(true);
        Transform fallbackRight = null;
        Transform fallbackLeft = null;

        for (int i = 0; i < all.Length; i++)
        {
            Transform t = all[i];
            if (t == transform) continue;
            string lower = t.name.ToLowerInvariant();
            bool isIk = lower.Contains("ik_");

            bool isRight = lower.Contains("r_foot") || lower.Contains("rightfoot") || lower.Contains("foot_r") || lower.Contains("r_hoof") || lower.Contains("hoof_r");
            bool isLeft = lower.Contains("l_foot") || lower.Contains("leftfoot") || lower.Contains("foot_l") || lower.Contains("l_hoof") || lower.Contains("hoof_l");

            if (isRight)
            {
                if (!isIk && rightFootBone == null) rightFootBone = t;
                else if (fallbackRight == null) fallbackRight = t;
            }
            if (isLeft)
            {
                if (!isIk && leftFootBone == null) leftFootBone = t;
                else if (fallbackLeft == null) fallbackLeft = t;
            }
        }

        if (rightFootBone == null) rightFootBone = fallbackRight;
        if (leftFootBone == null) leftFootBone = fallbackLeft;
    }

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

    // =========================================================================
    // AUTO-ANIMATOR SYNC (READ-ONLY FBX SUPPORT)
    // =========================================================================

    private void UpdateAutoAnimatorSync()
    {
        if (stompSyncRules == null || stompSyncRules.Count == 0) return;

        for (int i = 0; i < stompSyncRules.Count; i++)
        {
            StompAnimSyncRule rule = stompSyncRules[i];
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
            int loop = Mathf.FloorToInt(info.normalizedTime);
            float frac = info.normalizedTime - loop;

            if (frac >= rule.triggerNormalizedTime && rule.lastTriggeredLoop != loop)
            {
                rule.lastTriggeredLoop = loop;
                TriggerStompShockwave(rule.useRightFoot);
            }
        }
    }

    // =========================================================================
    // HEAVY MICRO CAMERA SHAKE & DUAL INPUT
    // =========================================================================

    private void TriggerMicroCameraShake(Vector3 impactPos)
    {
        Camera cam = Camera.main;
        if (cam == null) return;

        float dist = Vector3.Distance(cam.transform.position, impactPos);
        if (dist > shakeMaxDistance) return;

        float strength = shakeMagnitude * Mathf.Clamp01(1f - (dist / Mathf.Max(0.01f, shakeMaxDistance)));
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
        Camera cam = Camera.main;
        if (cam != null && _appliedShakeOffset.sqrMagnitude > 0f)
            cam.transform.localPosition -= _appliedShakeOffset;
        _appliedShakeOffset = Vector3.zero;
    }

    private static bool WasKeyPressedDown(KeyCode kc)
    {
        bool pressed = false;
#if ENABLE_INPUT_SYSTEM
        Keyboard kb = Keyboard.current;
        if (kb != null && TryConvertKey(kc, out Key key) && kb[key].wasPressedThisFrame) pressed = true;
#endif
#if ENABLE_LEGACY_INPUT_MANAGER
        if (!pressed && Input.GetKeyDown(kc)) pressed = true;
#endif
        return pressed;
    }

#if ENABLE_INPUT_SYSTEM
    private static bool TryConvertKey(KeyCode kc, out Key key)
    {
        if (kc == KeyCode.V) { key = Key.V; return true; }
        if (Enum.TryParse(kc.ToString(), true, out Key parsed)) { key = parsed; return true; }
        key = Key.None;
        return false;
    }
#endif

    // =========================================================================
    // PROCEDURAL 3D DEBRIS MESH (10 VERTICES, 16 TRIANGULAR FACES) & FALLBACK
    // =========================================================================

    public static Mesh CreateStompDebris3DMesh(string meshName = "Mesh_StompDebris3D")
    {
        // Exact 10 vertices, 16 triangular faces (jagged polygonal earth/rock chunk)
        Vector3[] v = new Vector3[10]
        {
            new Vector3( 0.04f,  0.56f, -0.03f),
            new Vector3( 0.52f,  0.20f,  0.14f),
            new Vector3(-0.06f,  0.24f,  0.54f),
            new Vector3(-0.54f,  0.18f, -0.05f),
            new Vector3( 0.05f,  0.20f, -0.50f),
            new Vector3( 0.38f, -0.20f,  0.42f),
            new Vector3(-0.42f, -0.24f,  0.36f),
            new Vector3(-0.36f, -0.18f, -0.42f),
            new Vector3( 0.42f, -0.22f, -0.36f),
            new Vector3(-0.03f, -0.54f,  0.05f)
        };

        int[] tris = new int[]
        {
            0, 2, 1,  0, 3, 2,  0, 4, 3,  0, 1, 4,
            1, 2, 5,  2, 6, 5,  2, 3, 6,  3, 7, 6,
            3, 4, 7,  4, 8, 7,  4, 1, 8,  1, 5, 8,
            9, 5, 6,  9, 6, 7,  9, 7, 8,  9, 8, 5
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

    private static Mesh _rtDebrisMesh;
    private static Texture2D _rtCopperRingTex;
    private static Texture2D _rtCracksTex;
    private static Texture2D _rtGlowTex;

    private static Texture2D GetRuntimeCopperRingTex()
    {
        if (_rtCopperRingTex != null) return _rtCopperRingTex;
        const int sz = 256;
        _rtCopperRingTex = new Texture2D(sz, sz, TextureFormat.RGBA32, false);
        Color[] px = new Color[sz * sz];
        for (int y = 0; y < sz; y++)
        {
            float dy = ((y + 0.5f) / sz - 0.5f) * 2f;
            for (int x = 0; x < sz; x++)
            {
                float dx = ((x + 0.5f) / sz - 0.5f) * 2f;
                float r = Mathf.Sqrt(dx * dx + dy * dy);
                float a = Mathf.Atan2(dy, dx);
                float rip = 0.03f * Mathf.Sin(a * 14f);
                float outer = Mathf.Pow(Mathf.Clamp01(1f - Mathf.Abs(r - (0.82f + rip)) / 0.09f), 2f);
                float inner = Mathf.Pow(Mathf.Clamp01(1f - Mathf.Abs(r - 0.64f) / 0.08f), 1.9f) * 0.7f;
                px[y * sz + x] = new Color(1f, 0.92f, 0.82f, Mathf.Clamp01(outer + inner) * (r <= 1f ? 1f : 0f));
            }
        }
        _rtCopperRingTex.SetPixels(px); _rtCopperRingTex.Apply();
        return _rtCopperRingTex;
    }

    private static Texture2D GetRuntimeCracksTex()
    {
        if (_rtCracksTex != null) return _rtCracksTex;
        const int sz = 256;
        _rtCracksTex = new Texture2D(sz, sz, TextureFormat.RGBA32, false);
        Color[] px = new Color[sz * sz];
        for (int y = 0; y < sz; y++)
        {
            float dy = ((y + 0.5f) / sz - 0.5f) * 2f;
            for (int x = 0; x < sz; x++)
            {
                float dx = ((x + 0.5f) / sz - 0.5f) * 2f;
                float r = Mathf.Sqrt(dx * dx + dy * dy);
                float ang = Mathf.Atan2(dy, dx);
                float flash = Mathf.Pow(Mathf.Clamp01(1f - r / 0.42f), 2.4f);
                float warp = (Mathf.PerlinNoise(dx * 5f + 4f, dy * 5f + 7f) - 0.5f) * 0.24f;
                float crack = Mathf.Pow(Mathf.Clamp01(1f - Mathf.Abs(Mathf.Sin((ang + warp) * 6f)) / 0.14f), 2.5f);
                float fade = Mathf.SmoothStep(0.06f, 0.18f, r) * Mathf.Clamp01(1f - r / 0.96f);
                px[y * sz + x] = new Color(1f, 0.92f, 0.80f, Mathf.Clamp01(flash + crack * fade) * (r <= 1f ? 1f : 0f));
            }
        }
        _rtCracksTex.SetPixels(px); _rtCracksTex.Apply();
        return _rtCracksTex;
    }

    private static Texture2D GetRuntimeGlowTex()
    {
        if (_rtGlowTex != null) return _rtGlowTex;
        const int sz = 128;
        _rtGlowTex = new Texture2D(sz, sz, TextureFormat.RGBA32, false);
        Color[] px = new Color[sz * sz];
        for (int y = 0; y < sz; y++)
        {
            float dy = ((y + 0.5f) / sz - 0.5f) * 2f;
            for (int x = 0; x < sz; x++)
            {
                float dx = ((x + 0.5f) / sz - 0.5f) * 2f;
                float r = Mathf.Sqrt(dx * dx + dy * dy);
                px[y * sz + x] = new Color(1f, 0.94f, 0.84f, Mathf.Pow(Mathf.Clamp01(1f - r), 2.2f));
            }
        }
        _rtGlowTex.SetPixels(px); _rtGlowTex.Apply();
        return _rtGlowTex;
    }

    private GameObject CreateRuntimeStompFallback(Vector3 pos, Quaternion rot)
    {
        GameObject root = new GameObject("VFX_CopperStomp_RuntimeFallback");
        root.transform.SetPositionAndRotation(pos, rot);
        if (_rtDebrisMesh == null) _rtDebrisMesh = CreateStompDebris3DMesh("Runtime_StompDebris3D");

        Material crackMat = CreateRuntimeParticleMaterial(true, Color.white, GetRuntimeCracksTex());
        Material ringMat = CreateRuntimeParticleMaterial(true, Color.white, GetRuntimeCopperRingTex());
        Material glowMat = CreateRuntimeParticleMaterial(true, Color.white, GetRuntimeGlowTex());
        Material dustMat = CreateRuntimeParticleMaterial(false, new Color(0.65f, 0.48f, 0.34f, 0.78f), GetRuntimeGlowTex());

        // Layer 1: Foot Impact Flash & 12-Spoke Radial Ground Cracks
        GameObject l1 = new GameObject("L1_Anticipation_FootFlashAndCracks");
        l1.transform.SetParent(root.transform, false);
        ParticleSystem ps1 = l1.AddComponent<ParticleSystem>();
        var m1 = ps1.main;
        m1.loop = false; m1.startLifetime = 0.42f; m1.startSpeed = 0f; m1.startSize = 3.2f;
        m1.startColor = new Color(1f * 4.8f, 0.62f * 4.8f, 0.24f * 4.8f, 1f);
        var em1 = ps1.emission; em1.rateOverTime = 0f; em1.SetBursts(new[] { new ParticleSystem.Burst(0f, 1) });
        var sh1 = ps1.shape; sh1.enabled = false;
        var ren1 = ps1.GetComponent<ParticleSystemRenderer>();
        ren1.renderMode = ParticleSystemRenderMode.HorizontalBillboard; ren1.material = crackMat;

        // Layer 2: Expanding 2-Ring Copper-Gold Shockwave
        GameObject ringObj = new GameObject("L2_Main_CopperShockwaveRings");
        ringObj.transform.SetParent(root.transform, false);
        ParticleSystem psRing = ringObj.AddComponent<ParticleSystem>();
        var mr = psRing.main;
        mr.loop = false; mr.startLifetime = 0.46f; mr.startSpeed = 0f; mr.startSize = 6.2f;
        mr.startColor = new Color(1f * 4.4f, 0.56f * 4.4f, 0.22f * 4.4f, 1f);
        var emr = psRing.emission; emr.rateOverTime = 0f;
        emr.SetBursts(new[] { new ParticleSystem.Burst(0f, 1), new ParticleSystem.Burst(0.06f, 1) });
        var shr = psRing.shape; shr.enabled = false;
        var szr = psRing.sizeOverLifetime; szr.enabled = true;
        szr.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 0.12f), new Keyframe(0.4f, 0.88f), new Keyframe(1f, 1.35f)));
        var renR = psRing.GetComponent<ParticleSystemRenderer>();
        renR.renderMode = ParticleSystemRenderMode.HorizontalBillboard; renR.material = ringMat;

        // Layer 3A: High-Velocity Copper Sparks
        GameObject sparksObj = new GameObject("L3A_Secondary_CopperSparks");
        sparksObj.transform.SetParent(root.transform, false);
        ParticleSystem psSp = sparksObj.AddComponent<ParticleSystem>();
        var msp = psSp.main;
        msp.loop = false; msp.startLifetime = new ParticleSystem.MinMaxCurve(0.38f, 0.75f);
        msp.startSpeed = new ParticleSystem.MinMaxCurve(7.5f, 14f); msp.startSize = new ParticleSystem.MinMaxCurve(0.12f, 0.26f);
        msp.gravityModifier = 1.1f; msp.simulationSpace = ParticleSystemSimulationSpace.World;
        msp.startColor = new Color(1f * 4.5f, 0.56f * 4.5f, 0.18f * 4.5f, 1f);
        var emsp = psSp.emission; emsp.rateOverTime = 0f; emsp.SetBursts(new[] { new ParticleSystem.Burst(0.01f, 28) });
        var shsp = psSp.shape; shsp.shapeType = ParticleSystemShapeType.Cone; shsp.angle = 65f; shsp.radius = 0.55f; shsp.rotation = new Vector3(-90f, 0f, 0f);
        var renSp = psSp.GetComponent<ParticleSystemRenderer>();
        renSp.renderMode = ParticleSystemRenderMode.Stretch; renSp.velocityScale = 0.055f; renSp.lengthScale = 4.2f; renSp.material = glowMat;

        // Layer 3B: Bouncing 3D Ground Debris
        GameObject debObj = new GameObject("L3B_Secondary_BouncingGroundDebris");
        debObj.transform.SetParent(root.transform, false);
        ParticleSystem psDeb = debObj.AddComponent<ParticleSystem>();
        var md = psDeb.main;
        md.loop = false; md.startLifetime = new ParticleSystem.MinMaxCurve(1.1f, 1.55f);
        md.startSpeed = new ParticleSystem.MinMaxCurve(5.5f, 11.5f);
        md.startSize = new ParticleSystem.MinMaxCurve(0.22f, 0.52f);
        md.gravityModifier = 2.2f; md.simulationSpace = ParticleSystemSimulationSpace.World;
        var emd = psDeb.emission; emd.rateOverTime = 0f; emd.SetBursts(new[] { new ParticleSystem.Burst(0.01f, 16) });
        var shd = psDeb.shape; shd.shapeType = ParticleSystemShapeType.Cone; shd.angle = 52f; shd.radius = 0.6f; shd.rotation = new Vector3(-90f, 0f, 0f);
        var cold = psDeb.collision;
        cold.enabled = true; cold.type = ParticleSystemCollisionType.World; cold.mode = ParticleSystemCollisionMode.Collision3D;
        cold.bounce = 0.52f; cold.dampen = 0.22f;
        var renD = psDeb.GetComponent<ParticleSystemRenderer>();
        renD.renderMode = ParticleSystemRenderMode.Mesh; renD.mesh = _rtDebrisMesh;
        Shader lit = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
        renD.material = new Material(lit) { color = new Color(0.36f, 0.28f, 0.22f, 1f) };

        // Layer 4: Radial Dust Surge
        GameObject dustObj = new GameObject("L4_Residual_RadialDustSurge");
        dustObj.transform.SetParent(root.transform, false);
        ParticleSystem psDust = dustObj.AddComponent<ParticleSystem>();
        var mdust = psDust.main;
        mdust.loop = false; mdust.startLifetime = new ParticleSystem.MinMaxCurve(0.75f, 1.15f);
        mdust.startSpeed = new ParticleSystem.MinMaxCurve(3.2f, 6.2f); mdust.startSize = new ParticleSystem.MinMaxCurve(1.1f, 2.2f);
        mdust.simulationSpace = ParticleSystemSimulationSpace.World;
        var emdust = psDust.emission; emdust.rateOverTime = 0f; emdust.SetBursts(new[] { new ParticleSystem.Burst(0.03f, 18) });
        var shdust = psDust.shape; shdust.shapeType = ParticleSystemShapeType.Circle; shdust.radius = 0.85f; shdust.rotation = new Vector3(-90f, 0f, 0f);
        psDust.GetComponent<ParticleSystemRenderer>().material = dustMat;

        return root;
    }

    private static Material CreateRuntimeParticleMaterial(bool additive, Color baseColor, Texture2D tex)
    {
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
        mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        mat.DisableKeyword("_ALPHAPREMULTIPLY_ON");
        mat.renderQueue = (int)RenderQueue.Transparent;
        return mat;
    }
}
