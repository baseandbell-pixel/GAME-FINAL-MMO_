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
/// AAA Boss VFX System: DragonSoulEater Celestial Tail Swipe VFX (4 Layers — Rose-Quartz &amp; Copper-Gold)
/// - Tracks DragonSoulEater's deepest tail bone (RigTail5 / TailEnd) &amp; mid tail bone (RigTail3 / Tail02) in LateUpdate()
/// - Auto-syncs with "Tail Attack" / "TailAttack" in SouleaterCTRL (Read-Only FBX support)
/// - Raycasts mid-tail downward to real ground and spawns 3D Curved Crescent Tail Slash + Cosmic Sparks +
///   Bouncing 3D Rose-Quartz Crystals (Collision3D) + Ground Sweep Wave + Shimmer Mist + MicroCameraShake
/// - Press [B] in Play Mode to test full Tail Charge -> Ribbon -> 3D Tail Slash sequence
/// </summary>
public class MMODragonSoulEaterTailVFX : MonoBehaviour
{
    [Serializable]
    public class TailSwipeSyncRule
    {
        [Tooltip("Exact Animator State Name (e.g. 'Tail Attack', 'TailAttack')")]
        public string animatorStateName = "Tail Attack";

        [Tooltip("Animator Layer Index (default 0 = Base Layer)")]
        public int layerIndex = 0;

        [Tooltip("Normalized time (0.0 - 1.0) to start Tail-Tip Vortex Charge & Live Ribbon")]
        [Range(0f, 1f)]
        public float chargeNormalizedTime = 0.12f;

        [Tooltip("Normalized time (0.0 - 1.0) to unleash 3D Tail Slash Wave & Bouncing Crystals")]
        [Range(0f, 1f)]
        public float slashNormalizedTime = 0.38f;

        [NonSerialized] public int lastChargedLoop = -1;
        [NonSerialized] public int lastSlashedLoop = -1;
        [NonSerialized] public bool wasInState = false;
    }

    [Header("1. DragonSoulEater Tail Bone Tracking (LateUpdate)")]
    [Tooltip("Deepest tail tip bone (auto-detects RigTail5, TailEnd, etc.)")]
    public Transform tailTipBone;

    [Tooltip("Mid tail bone used for ground raycast anchor (auto-detects RigTail3, Tail02, etc.)")]
    public Transform tailMidBone;

    [Header("2. Mounted Tail-Tip VFX & Wave Prefab")]
    [Tooltip("Layer 1: Rose-Quartz Vortex Charge (locked to tailTipBone in LateUpdate)")]
    public ParticleSystem tailTipChargeVortex;

    [Tooltip("Layer 2A: Live Tail-Tip Ribbon TrailRenderer (locked to tailTipBone in LateUpdate)")]
    public TrailRenderer liveTailTipRibbon;

    [Tooltip("Layers 2B, 3, 4 Prefab: VFX_SoulEater_TailSwipeWave.prefab")]
    public GameObject tailSwipeWavePrefab;

    [Tooltip("Duration (seconds) the live tail ribbon stays emitting after slash")]
    public float ribbonActiveDuration = 0.65f;

    [Header("3. Ground Raycast & Scale")]
    public LayerMask groundLayer = ~(1 << 2);
    public float raycastUpOffset = 3.5f;
    public float raycastMaxDistance = 16f;
    public float groundSurfaceOffset = 0.08f;
    public float tailWaveScale = 1.0f;
    public float waveDestroyDelay = 3.6f;

    [Header("4. Auto-Animator Sync (Read-Only FBX Support)")]
    public Animator targetAnimator;
    public bool enableAutoAnimatorSync = true;
    public List<TailSwipeSyncRule> tailSyncRules = new List<TailSwipeSyncRule>
    {
        new TailSwipeSyncRule
        {
            animatorStateName = "Tail Attack",
            layerIndex = 0,
            chargeNormalizedTime = 0.12f,
            slashNormalizedTime = 0.38f
        },
        new TailSwipeSyncRule
        {
            animatorStateName = "TailAttack",
            layerIndex = 0,
            chargeNormalizedTime = 0.12f,
            slashNormalizedTime = 0.38f
        }
    };

    [Header("5. Micro Camera Shake")]
    public bool enableCameraShake = true;
    public float shakeDuration = 0.22f;
    public float shakeMagnitude = 0.14f;
    public float shakeMaxDistance = 32f;

    [Header("6. Test Controls & Bottom-Left OnGUI HUD")]
    public bool enableTestHotkey = true;
    public KeyCode testTailSwipeKey = KeyCode.B;
    public float testChargeLeadTime = 0.28f;
    public bool showDebugHUD = true;

    // Runtime state
    private Collider[] _selfColliders;
    private Coroutine _ribbonDisableCo;
    private Coroutine _testSequenceCo;
    private Coroutine _shakeCo;
    private Vector3 _appliedShakeOffset = Vector3.zero;
    private int _swipeCount;
    private string _statusLabel = "Standby";

    // =========================================================================
    // AUTO-BOOTSTRAP FOR DRAGONSOULEATER IN PLAY MODE
    // =========================================================================

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void RegisterSoulEaterTailAutoBootstrap()
    {
        SceneManager.sceneLoaded -= OnSceneLoadedAttachTailVFX;
        SceneManager.sceneLoaded += OnSceneLoadedAttachTailVFX;
        AttachToSoulEatersInActiveScene();
    }

    private static void OnSceneLoadedAttachTailVFX(Scene scene, LoadSceneMode mode)
    {
        AttachToSoulEatersInActiveScene();
    }

    private static void AttachToSoulEatersInActiveScene()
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

            bool hasSoulEaterBones = anim.transform.Find("Root_Pelvis") != null ||
                                     (FindChildRecursive(anim.transform, "UpperMouth") != null && FindChildRecursive(anim.transform, "JawTip") != null);

            if (!ctrlName.Contains("souleater") && !goName.Contains("souleater") && !hasSoulEaterBones) continue;

            if (anim.GetComponent<MMODragonSoulEaterTailVFX>() == null)
            {
                anim.gameObject.AddComponent<MMODragonSoulEaterTailVFX>();
                Debug.Log($"[MMODragonSoulEaterTailVFX] Auto-attached Celestial Tail Swipe VFX to '{anim.gameObject.name}'. Press B to test.");
            }
        }
    }

    private static Transform FindChildRecursive(Transform parent, string exactName)
    {
        if (parent == null) return null;
        for (int i = 0; i < parent.childCount; i++)
        {
            Transform c = parent.GetChild(i);
            if (c.name == exactName) return c;
            Transform found = FindChildRecursive(c, exactName);
            if (found != null) return found;
        }
        return null;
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
        AutoFindSoulEaterTailBones();
        EnsureMountedTailTipFallbacks();

        if (liveTailTipRibbon != null)
            liveTailTipRibbon.emitting = false;
        if (tailTipChargeVortex != null)
            tailTipChargeVortex.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
    }

    private void Update()
    {
        if (enableAutoAnimatorSync && targetAnimator != null)
        {
            UpdateAutoAnimatorSync();
        }

        if (enableTestHotkey && WasKeyPressedDown(testTailSwipeKey))
        {
            TriggerFullTestTailSwipe();
        }
    }

    private void LateUpdate()
    {
        if (tailTipBone != null)
        {
            Vector3 tipWorldPos = tailTipBone.position;
            if (tailTipChargeVortex != null)
                tailTipChargeVortex.transform.position = tipWorldPos;
            if (liveTailTipRibbon != null)
                liveTailTipRibbon.transform.position = tipWorldPos;
        }
    }

    private void OnDisable()
    {
        if (liveTailTipRibbon != null) liveTailTipRibbon.emitting = false;
        if (tailTipChargeVortex != null) tailTipChargeVortex.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        ResetCameraShakeOffset();
    }

    private void OnGUI()
    {
        if (!showDebugHUD) return;

        float width = 385f;
        float height = 108f;
        Rect panel = new Rect(14f, Screen.height - height - 14f, width, height);

        GUI.color = new Color(0.11f, 0.04f, 0.09f, 0.82f);
        GUI.Box(panel, GUIContent.none);
        GUI.color = Color.white;

        GUILayout.BeginArea(new Rect(panel.x + 10f, panel.y + 8f, panel.width - 20f, panel.height - 16f));
        GUIStyle title = new GUIStyle(GUI.skin.label) { fontStyle = FontStyle.Bold };
        title.normal.textColor = new Color(1f, 0.62f, 0.84f);
        GUILayout.Label($"[DragonSoulEater] Celestial Tail Swipe VFX", title);

        string tipName = tailTipBone != null ? tailTipBone.name : "Root";
        string midName = tailMidBone != null ? tailMidBone.name : "Root";
        GUILayout.Label($"กระดูกหาง: ปลาย={tipName} | กลาง={midName}");
        GUILayout.Label($"สถานะ: {_statusLabel} | สะบัดหางไปแล้ว: {_swipeCount} ครั้ง");
        GUILayout.Label($"ปุ่มทดสอบ: กด [{testTailSwipeKey}] (ซิงก์ท่า Tail Attack อัตโนมัติ)");
        GUILayout.EndArea();
    }

    // =========================================================================
    // PUBLIC API & ANIMATION EVENTS
    // =========================================================================

    /// <summary>
    /// Animation Event: Starts Layer 1 Tail-Tip Vortex Charge and Layer 2A Live Tail-Tip Ribbon.
    /// </summary>
    public void AnimEvent_TailCharge()
    {
        EnsureMountedTailTipFallbacks();
        _statusLabel = "Charging Tail Tip...";

        if (tailTipChargeVortex != null)
        {
            if (tailTipBone != null) tailTipChargeVortex.transform.position = tailTipBone.position;
            tailTipChargeVortex.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            tailTipChargeVortex.Play(true);
        }

        if (liveTailTipRibbon != null)
        {
            if (tailTipBone != null) liveTailTipRibbon.transform.position = tailTipBone.position;
            liveTailTipRibbon.Clear();
            liveTailTipRibbon.emitting = true;

            if (_ribbonDisableCo != null) StopCoroutine(_ribbonDisableCo);
            _ribbonDisableCo = StartCoroutine(CoStopRibbonAfterDelay(ribbonActiveDuration + 0.35f));
        }
    }

    /// <summary>
    /// Animation Event: Raycasts mid-tail onto ground and unleashes 3D Curved Crescent Tail Slash + Crystals + Shockwave.
    /// </summary>
    public void AnimEvent_TailSlash()
    {
        Vector3 anchorRef = tailMidBone != null
            ? tailMidBone.position
            : (tailTipBone != null ? tailTipBone.position : transform.position - transform.forward * 2.2f);

        Vector3 spawnPos = anchorRef;
        Vector3 groundNormal = Vector3.up;

        if (TryRaycastGround(anchorRef, out Vector3 hitPoint, out Vector3 hitNormal))
        {
            spawnPos = hitPoint + hitNormal * groundSurfaceOffset;
            groundNormal = hitNormal;
        }
        else
        {
            spawnPos.y = transform.position.y + groundSurfaceOffset;
        }

        Vector3 flatForward = transform.forward;
        flatForward.y = 0f;
        if (flatForward.sqrMagnitude < 0.0001f) flatForward = Vector3.forward;
        Quaternion rot = Quaternion.FromToRotation(Vector3.up, groundNormal) * Quaternion.LookRotation(flatForward.normalized, Vector3.up);

        GameObject wave = tailSwipeWavePrefab != null
            ? Instantiate(tailSwipeWavePrefab, spawnPos, rot)
            : CreateRuntimeTailSwipeWaveFallback(spawnPos, rot);

        if (Mathf.Abs(tailWaveScale - 1f) > 0.001f)
            wave.transform.localScale = Vector3.one * tailWaveScale;

        ParticleSystem[] psList = wave.GetComponentsInChildren<ParticleSystem>(true);
        for (int i = 0; i < psList.Length; i++)
        {
            if (psList[i] != null) psList[i].Play(true);
        }

        Destroy(wave, Mathf.Max(2.0f, waveDestroyDelay));

        // Keep live ribbon glowing briefly through follow-through
        if (liveTailTipRibbon != null)
        {
            liveTailTipRibbon.emitting = true;
            if (_ribbonDisableCo != null) StopCoroutine(_ribbonDisableCo);
            _ribbonDisableCo = StartCoroutine(CoStopRibbonAfterDelay(ribbonActiveDuration));
        }

        _swipeCount++;
        _statusLabel = "Tail Swipe Unleashed!";

        if (enableCameraShake)
            TriggerMicroCameraShake(spawnPos);
    }

    public void TriggerFullTestTailSwipe()
    {
        if (_testSequenceCo != null) StopCoroutine(_testSequenceCo);
        _testSequenceCo = StartCoroutine(CoFullTestTailSwipe());
    }

    private IEnumerator CoFullTestTailSwipe()
    {
        AnimEvent_TailCharge();
        if (testChargeLeadTime > 0f)
            yield return new WaitForSeconds(testChargeLeadTime);
        AnimEvent_TailSlash();
        _testSequenceCo = null;
    }

    private IEnumerator CoStopRibbonAfterDelay(float delay)
    {
        yield return new WaitForSeconds(Mathf.Max(0.1f, delay));
        if (liveTailTipRibbon != null)
            liveTailTipRibbon.emitting = false;
        _statusLabel = "Standby";
        _ribbonDisableCo = null;
    }

    // =========================================================================
    // TAIL BONE AUTO-DETECTION (SUPPORTS RigTail1..5 AND Tail01..TailEnd)
    // =========================================================================

    public void AutoFindSoulEaterTailBones()
    {
        Transform[] all = GetComponentsInChildren<Transform>(true);
        List<Transform> tailBones = new List<Transform>();

        for (int i = 0; i < all.Length; i++)
        {
            Transform t = all[i];
            if (t == transform || t.name.StartsWith("L1_") || t.name.StartsWith("L2A_") || t.name.StartsWith("Pivot_"))
                continue;

            string lower = t.name.ToLowerInvariant();
            if (lower.Contains("tail"))
                tailBones.Add(t);
        }

        if (tailBones.Count == 0) return;

        // Sort tail bones by hierarchy depth (deepest = tail tip), breaking ties by trailing digits / "end" / "tip"
        tailBones.Sort((a, b) =>
        {
            int scoreA = GetTailBoneDepthScore(a);
            int scoreB = GetTailBoneDepthScore(b);
            return scoreA.CompareTo(scoreB);
        });

        if (tailTipBone == null)
            tailTipBone = tailBones[tailBones.Count - 1];

        if (tailMidBone == null)
        {
            int midIdx = Mathf.Clamp(tailBones.Count / 2, 0, tailBones.Count - 1);
            tailMidBone = tailBones[midIdx];
        }
    }

    private int GetTailBoneDepthScore(Transform t)
    {
        int depth = 0;
        Transform cur = t;
        while (cur != null && cur != transform)
        {
            depth++;
            cur = cur.parent;
        }

        string lower = t.name.ToLowerInvariant();
        int bonus = 0;
        if (lower.Contains("end") || lower.Contains("tip")) bonus += 100;

        // Extract trailing number if present (e.g. RigTail5 -> 5)
        int num = 0;
        for (int i = 0; i < lower.Length; i++)
        {
            if (char.IsDigit(lower[i]))
                num = num * 10 + (lower[i] - '0');
        }

        return depth * 20 + num * 5 + bonus;
    }

    // =========================================================================
    // AUTO-ANIMATOR SYNC & GROUND RAYCAST
    // =========================================================================

    private void UpdateAutoAnimatorSync()
    {
        if (tailSyncRules == null || tailSyncRules.Count == 0) return;

        for (int i = 0; i < tailSyncRules.Count; i++)
        {
            TailSwipeSyncRule rule = tailSyncRules[i];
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
                rule.lastChargedLoop = -1;
                rule.lastSlashedLoop = -1;
                continue;
            }

            rule.wasInState = true;
            int loop = Mathf.FloorToInt(info.normalizedTime);
            float frac = info.normalizedTime - loop;

            if (frac >= rule.chargeNormalizedTime && rule.lastChargedLoop != loop)
            {
                rule.lastChargedLoop = loop;
                AnimEvent_TailCharge();
            }

            if (frac >= rule.slashNormalizedTime && rule.lastSlashedLoop != loop)
            {
                rule.lastSlashedLoop = loop;
                AnimEvent_TailSlash();
            }
        }
    }

    private bool TryRaycastGround(Vector3 refPos, out Vector3 hitPoint, out Vector3 hitNormal)
    {
        Vector3 origin = refPos + Vector3.up * raycastUpOffset;
        RaycastHit[] hits = Physics.RaycastAll(origin, Vector3.down, raycastMaxDistance, groundLayer, QueryTriggerInteraction.Ignore);

        float best = float.MaxValue;
        bool found = false;
        hitPoint = refPos;
        hitNormal = Vector3.up;

        for (int i = 0; i < hits.Length; i++)
        {
            Collider col = hits[i].collider;
            if (col == null || IsSelfCollider(col)) continue;

            if (hits[i].distance < best)
            {
                best = hits[i].distance;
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
    // MICRO CAMERA SHAKE & DUAL INPUT
    // =========================================================================

    private void TriggerMicroCameraShake(Vector3 impactPos)
    {
        Camera cam = Camera.main;
        if (cam == null) return;
        float dist = Vector3.Distance(cam.transform.position, impactPos);
        if (dist > shakeMaxDistance) return;
        float strength = shakeMagnitude * Mathf.Clamp01(1f - dist / Mathf.Max(0.01f, shakeMaxDistance));
        if (strength <= 0.001f) return;

        if (_shakeCo != null) { StopCoroutine(_shakeCo); ResetCameraShakeOffset(); }
        _shakeCo = StartCoroutine(CoMicroShake(cam, shakeDuration, strength));
    }

    private IEnumerator CoMicroShake(Camera cam, float duration, float strength)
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
        _shakeCo = null;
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
        if (kc == KeyCode.B) { key = Key.B; return true; }
        if (Enum.TryParse(kc.ToString(), true, out Key parsed)) { key = parsed; return true; }
        key = Key.None;
        return false;
    }
#endif

    // =========================================================================
    // PROCEDURAL 3D MESHES (44-SEG 165-DEG CRESCENT ARC + HEX CRYSTAL)
    // =========================================================================

    public static Mesh CreateTailSlashArcMesh(string meshName = "Mesh_SoulEaterTailSlashArc", int segments = 44, float arcDegrees = 165f)
    {
        int cols = segments + 1;
        Vector3[] verts = new Vector3[cols * 2];
        Vector2[] uvs = new Vector2[cols * 2];
        Color[] colors = new Color[cols * 2];
        int[] tris = new int[segments * 6];

        float halfArc = arcDegrees * 0.5f * Mathf.Deg2Rad;
        float baseInnerR = 0.72f;
        float baseOuterR = 1.48f;

        for (int i = 0; i < cols; i++)
        {
            float t = (float)i / segments;
            float angle = Mathf.Lerp(-halfArc, halfArc, t);

            // Sharp crescent taper at both ends (t=0 and t=1)
            float taper = Mathf.Sin(t * Mathf.PI);
            taper = Mathf.Pow(Mathf.Clamp01(taper), 0.70f);
            float midR = (baseInnerR + baseOuterR) * 0.5f;
            float halfWidth = ((baseOuterR - baseInnerR) * 0.5f) * Mathf.Max(0.03f, taper);

            float innerR = midR - halfWidth;
            float outerR = midR + halfWidth;

            float sinA = Mathf.Sin(angle);
            float cosA = Mathf.Cos(angle);

            int idxInner = i * 2;
            int idxOuter = idxInner + 1;

            verts[idxInner] = new Vector3(sinA * innerR, 0.08f * taper, cosA * innerR);
            verts[idxOuter] = new Vector3(sinA * outerR, -0.04f * taper, cosA * outerR);

            uvs[idxInner] = new Vector2(t, 0f);
            uvs[idxOuter] = new Vector2(t, 1f);

            // Vertex Color fades to 0 at leading/trailing tips for razor-sharp crescent ends
            float tipAlpha = Mathf.SmoothStep(0f, 0.14f, t) * Mathf.SmoothStep(1f, 0.86f, t);
            colors[idxInner] = new Color(1f, 0.85f, 0.92f, tipAlpha * 0.55f);
            colors[idxOuter] = new Color(1f, 1f, 1f, tipAlpha);
        }

        int ti = 0;
        for (int i = 0; i < segments; i++)
        {
            int a = i * 2;
            int b = a + 1;
            int c = a + 2;
            int d = a + 3;
            tris[ti++] = a; tris[ti++] = c; tris[ti++] = b;
            tris[ti++] = b; tris[ti++] = c; tris[ti++] = d;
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

    public static Mesh CreateTailCrystalMesh(string meshName = "Mesh_SoulEaterTailRock")
    {
        // Jagged 3D ground rock chunk (10 vertices, 16 triangular faces)
        Vector3[] v = new Vector3[10]
        {
            new Vector3( 0.05f,  0.54f, -0.04f),
            new Vector3( 0.52f,  0.20f,  0.14f),
            new Vector3(-0.07f,  0.24f,  0.54f),
            new Vector3(-0.54f,  0.18f, -0.05f),
            new Vector3( 0.06f,  0.20f, -0.50f),
            new Vector3( 0.38f, -0.20f,  0.42f),
            new Vector3(-0.42f, -0.24f,  0.36f),
            new Vector3(-0.36f, -0.18f, -0.42f),
            new Vector3( 0.42f, -0.22f, -0.36f),
            new Vector3(-0.04f, -0.52f,  0.05f)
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

    // =========================================================================
    // RUNTIME PROCEDURAL FALLBACKS
    // =========================================================================

    private static Texture2D _rtSoftGlowTex;
    private static Texture2D GetRuntimeSoftGlowTex()
    {
        if (_rtSoftGlowTex != null) return _rtSoftGlowTex;
        const int sz = 128;
        _rtSoftGlowTex = new Texture2D(sz, sz, TextureFormat.RGBA32, false);
        Color[] px = new Color[sz * sz];
        for (int y = 0; y < sz; y++)
        {
            float dy = ((y + 0.5f) / sz - 0.5f) * 2f;
            for (int x = 0; x < sz; x++)
            {
                float dx = ((x + 0.5f) / sz - 0.5f) * 2f;
                float r = Mathf.Sqrt(dx * dx + dy * dy);
                px[y * sz + x] = new Color(1f, 0.92f, 0.96f, Mathf.Pow(Mathf.Clamp01(1f - r), 2.1f));
            }
        }
        _rtSoftGlowTex.SetPixels(px); _rtSoftGlowTex.Apply();
        return _rtSoftGlowTex;
    }

    private void EnsureMountedTailTipFallbacks()
    {
        Material addMat = CreateRuntimeParticleMaterial(true, Color.white, GetRuntimeSoftGlowTex());

        if (tailTipChargeVortex == null)
        {
            GameObject go = new GameObject("L1_Anticipation_TailTipCharge");
            go.transform.SetParent(transform, false);
            tailTipChargeVortex = go.AddComponent<ParticleSystem>();
            tailTipChargeVortex.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var m = tailTipChargeVortex.main;
            m.loop = false; m.startLifetime = 0.42f; m.startSpeed = 0f; m.startSize = 1.65f;
            m.startColor = new Color(1f * 4.0f, 0.42f * 4.0f, 0.78f * 4.0f, 1f);
            m.simulationSpace = ParticleSystemSimulationSpace.Local; m.playOnAwake = false;
            var em = tailTipChargeVortex.emission; em.rateOverTime = 0f; em.SetBursts(new[] { new ParticleSystem.Burst(0f, 2) });
            var sh = tailTipChargeVortex.shape; sh.enabled = false;
            var rot = tailTipChargeVortex.rotationOverLifetime; rot.enabled = true; rot.z = 320f * Mathf.Deg2Rad;
            tailTipChargeVortex.GetComponent<ParticleSystemRenderer>().material = addMat;
        }

        if (liveTailTipRibbon == null)
        {
            GameObject go = new GameObject("L2A_Main_LiveTailTipRibbon");
            go.transform.SetParent(transform, false);
            liveTailTipRibbon = go.AddComponent<TrailRenderer>();
            liveTailTipRibbon.time = 0.28f;
            liveTailTipRibbon.widthCurve = new AnimationCurve(new Keyframe(0f, 0.85f), new Keyframe(0.5f, 0.35f), new Keyframe(1f, 0f));
            Gradient tg = new Gradient();
            tg.SetKeys(
                new[] { new GradientColorKey(new Color(1f, 0.88f, 0.92f), 0f), new GradientColorKey(new Color(1f, 0.38f, 0.74f), 0.45f), new GradientColorKey(new Color(0.85f, 0.45f, 0.22f), 1f) },
                new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0.8f, 0.55f), new GradientAlphaKey(0f, 1f) });
            liveTailTipRibbon.colorGradient = tg;
            liveTailTipRibbon.material = addMat;
            liveTailTipRibbon.emitting = false;
        }
    }

    private GameObject CreateRuntimeTailSwipeWaveFallback(Vector3 pos, Quaternion rot)
    {
        GameObject root = new GameObject("VFX_SoulEaterTailSwipe_RuntimeFallback");
        root.transform.SetPositionAndRotation(pos, rot);

        Material addMat = CreateRuntimeParticleMaterial(true, Color.white, GetRuntimeSoftGlowTex());

        // L2B: 3D Curved Crescent Tail Slash Arc
        GameObject arcObj = new GameObject("L2B_Main_3DTailSlashArc");
        arcObj.transform.SetParent(root.transform, false);
        arcObj.transform.localPosition = new Vector3(0f, 0.75f, 0f);
        ParticleSystem psArc = arcObj.AddComponent<ParticleSystem>();
        var ma = psArc.main;
        ma.loop = false; ma.startLifetime = 0.38f; ma.startSpeed = 0f; ma.startSize = 2.35f;
        ma.startColor = new Color(1f * 4.0f, 0.46f * 4.0f, 0.82f * 4.0f, 1f);
        var ema = psArc.emission; ema.rateOverTime = 0f;
        ema.SetBursts(new[] { new ParticleSystem.Burst(0.00f, 1), new ParticleSystem.Burst(0.04f, 1) });
        var sha = psArc.shape; sha.enabled = false;
        var rota = psArc.rotationOverLifetime; rota.enabled = true; rota.separateAxes = true; rota.y = 420f * Mathf.Deg2Rad;
        var renA = psArc.GetComponent<ParticleSystemRenderer>();
        renA.renderMode = ParticleSystemRenderMode.Mesh; renA.mesh = CreateTailSlashArcMesh("Runtime_TailSlashArc");
        renA.alignment = ParticleSystemRenderSpace.Local; renA.material = addMat;

        // L3B: Bouncing 3D Ground Rocks
        GameObject cryObj = new GameObject("L3B_Secondary_BouncingGroundRocks");
        cryObj.transform.SetParent(root.transform, false);
        ParticleSystem psCry = cryObj.AddComponent<ParticleSystem>();
        var mc = psCry.main;
        mc.loop = false; mc.startLifetime = new ParticleSystem.MinMaxCurve(1.1f, 1.7f);
        mc.startSpeed = new ParticleSystem.MinMaxCurve(6f, 12f); mc.startSize = new ParticleSystem.MinMaxCurve(0.24f, 0.58f);
        mc.gravityModifier = 2.1f; mc.simulationSpace = ParticleSystemSimulationSpace.World;
        var emc = psCry.emission; emc.rateOverTime = 0f; emc.SetBursts(new[] { new ParticleSystem.Burst(0.02f, 18) });
        var shc = psCry.shape; shc.shapeType = ParticleSystemShapeType.Circle; shc.radius = 2.4f; shc.arc = 165f; shc.rotation = new Vector3(-90f, 0f, 0f);
        var colc = psCry.collision; colc.enabled = true; colc.type = ParticleSystemCollisionType.World; colc.mode = ParticleSystemCollisionMode.Collision3D;
        colc.bounce = 0.55f; colc.dampen = 0.22f;
        var renC = psCry.GetComponent<ParticleSystemRenderer>();
        renC.renderMode = ParticleSystemRenderMode.Mesh; renC.mesh = CreateTailCrystalMesh("Runtime_TailRock");
        Shader lit = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
        Material rockMat = new Material(lit);
        if (rockMat.HasProperty("_BaseColor")) rockMat.SetColor("_BaseColor", new Color(0.36f, 0.30f, 0.25f, 1f));
        if (rockMat.HasProperty("_Color")) rockMat.SetColor("_Color", new Color(0.36f, 0.30f, 0.25f, 1f));
        if (rockMat.HasProperty("_Smoothness")) rockMat.SetFloat("_Smoothness", 0.14f);
        renC.material = rockMat;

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
        if (mat.HasProperty("_Cull")) mat.SetInt("_Cull", (int)CullMode.Off);
        mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        mat.DisableKeyword("_ALPHAPREMULTIPLY_ON");
        mat.renderQueue = (int)RenderQueue.Transparent;
        return mat;
    }
}
