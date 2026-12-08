using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

/// <summary>
/// AAA Boss VFX System: Toxic Purple-Green Poison &amp; Necrotic Rot Breath VFX (4 Layers)
/// Designed for Boss "The Unknown Trio" ("Rage") in Unity 6 (URP).
/// Features:
/// - Auto-locks to head/jaw bone (FindHeadOrJawBone) in LateUpdate() with configurable local pos/rot offsets
/// - Layer 1: Venom Gland Charge (Billboard, Local, Size 1.6, Acid Green HDR 4.4x, 0.00s - 0.45s)
/// - Layer 2A/2B/2C: Mouth-Locked Venom (Local) + Acid Green Core Stream (World, HDR 4.4x) + Violet Poison Billows (Alpha Blend, Noise 1.05)
/// - Layer 3A/3B: 3D Bouncing Toxic Globules (Mesh + World Collision3D) + High-Speed Violet Venom Streaks (Stretched Billboard)
/// - Layer 4A/4B: Dynamic SphereCastAll Sweeping Corrosive Rot Puddles (Green -> Purple -> Decay Black) &amp; Popping Decay Bubbles
/// - Auto-Animator Sync for Read-Only FBX ("Rage" @ 0.18 - 0.85) + AnimEvent callbacks
/// - Dual Input System: Hold [P] to spray, [Q]/[E] to sweep head left/right + Continuous Camera Rumble + Bottom-Left OnGUI HUD
/// </summary>
[AddComponentMenu("yeen VFX/32. [Boss] พ่นพิษสีม่วงเขียวพร้อมบ่อเน่าเปื่อย 4 เลเยอร์ (Toxic Poison Breath VFX)")]
public class MMOToxicPoisonBreathVFX : MonoBehaviour
{
    [Serializable]
    public class PoisonAnimSyncRule
    {
        [Tooltip("Exact Animator State Name (default: 'Rage')")]
        public string animatorStateName = "Rage";

        [Tooltip("Animator Layer Index (0 = Base Layer)")]
        public int layerIndex = 0;

        [Range(0f, 1f)]
        public float startNormalizedTime = 0.18f;

        [Range(0f, 1f)]
        public float stopNormalizedTime = 0.85f;
    }

    [Header("1. Head / Mouth Bone Lock")]
    [Tooltip("Auto-detected head/jaw bone of The Unknown Trio")]
    public Transform headOrMouthBone;

    [Tooltip("Pivot locked to head/mouth bone in LateUpdate()")]
    public Transform mouthPoisonOrigin;

    [Tooltip("Fine-tune mouth emitter position relative to head/jaw bone")]
    public Vector3 mouthLocalPositionOffset = new Vector3(0f, 0.02f, 0.22f);

    [Tooltip("Fine-tune mouth lob angle relative to head/jaw bone (negative X pitches up slightly so globs arc & drop to ground)")]
    public Vector3 mouthLocalRotationOffset = new Vector3(-16f, 0f, 0f);

    [Header("2. 4-Layer VFX References")]
    public ParticleSystem layer1VenomGlandCharge;
    public ParticleSystem layer2AMouthLockedVenom;
    public ParticleSystem layer2BAcidGreenCoreStream;
    public ParticleSystem layer2CVioletPoisonBillows;
    public ParticleSystem layer3A3DToxicGlobules;
    public ParticleSystem layer3BVenomStreaks;

    [Tooltip("Dynamic impact holder moved along ground/walls via SphereCastAll")]
    public Transform dynamicNecroticRotImpact;
    public ParticleSystem layer4ACorrosiveRotPuddles;
    public ParticleSystem layer4BDecayBubbles;

    [Header("3. Sweeping Raycast & Continuous Camera Rumble")]
    public float maxBreathRange = 18.0f;
    public float sphereCastRadius = 0.45f;
    public LayerMask impactLayerMask = ~(1 << 2);
    public float puddleSurfaceOffset = 0.04f;
    public bool enableCameraRumble = true;
    public float cameraRumbleMagnitude = 0.08f;
    public float cameraRumbleMaxDistance = 32f;

    [Header("4. Auto-Animator Sync ('Rage' - Read-Only FBX Support)")]
    public Animator targetAnimator;
    public bool enableAutoAnimatorSync = true;
    public List<PoisonAnimSyncRule> poisonSyncRules = new List<PoisonAnimSyncRule>
    {
        new PoisonAnimSyncRule
        {
            animatorStateName = "Rage",
            layerIndex = 0,
            startNormalizedTime = 0.18f,
            stopNormalizedTime = 0.85f
        }
    };

    [Header("5. Test Controls (Hold P, Sweep Q/E) & Bottom-Left HUD")]
    public bool enableTestHotkeys = false;
    public KeyCode testBreathHoldKey = KeyCode.P;
    public float testHeadSweepSpeedDeg = 75f;
    public float testHeadSweepMaxAngle = 55f;
    public bool showDebugHUD = true;

    // Runtime state
    private Collider[] _selfColliders;
    private bool _isBreathing;
    private bool _isAnimDriven;
    private bool _isManualEventActive;
    private bool _hasImpactHit;
    private float _testSweepYawDeg;
    private Vector3 _appliedRumbleOffset = Vector3.zero;
    private string _statusText = "Standby (Waiting for 'Rage')";
    private float _currentAnimNormTime;
    private bool _inRageStateNow;

    // Shared runtime fallback assets
    private static Mesh _rtGlobuleMesh;
    private static Texture2D _rtGasTex;
    private static Texture2D _rtPuddleTex;
    private static Texture2D _rtBubbleTex;
    private static Texture2D _rtGlowTex;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        _rtGlobuleMesh = null;
        _rtGasTex = null;
        _rtPuddleTex = null;
        _rtBubbleTex = null;
        _rtGlowTex = null;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void RegisterAutoBootstrap()
    {
        SceneManager.sceneLoaded -= OnSceneLoadedAttach;
        SceneManager.sceneLoaded += OnSceneLoadedAttach;
        AttachToUnknownTrioInScene();
    }

    private static void OnSceneLoadedAttach(Scene scene, LoadSceneMode mode)
    {
        AttachToUnknownTrioInScene();
    }

    private static void AttachToUnknownTrioInScene()
    {
        Animator[] animators = UnityEngine.Object.FindObjectsByType<Animator>();
        for (int i = 0; i < animators.Length; i++)
        {
            Animator anim = animators[i];
            if (anim == null || !anim.gameObject.activeInHierarchy) continue;

            string goName = anim.gameObject.name.ToLowerInvariant();
            string ctrlName = anim.runtimeAnimatorController != null
                ? anim.runtimeAnimatorController.name.ToLowerInvariant()
                : string.Empty;

            if (!goName.Contains("unknown") && !goName.Contains("demonboss4") && !ctrlName.Contains("demonboss4"))
                continue;

            if (anim.GetComponent<MMOToxicPoisonBreathVFX>() == null)
            {
                anim.gameObject.AddComponent<MMOToxicPoisonBreathVFX>();
                Debug.Log($"[MMOToxicPoisonBreathVFX] Auto-attached Toxic Poison Breath VFX to '{anim.gameObject.name}'. Hold [P] + [Q/E] or play 'Rage' to test.");
            }
        }
    }

    // =========================================================================
    // LIFECYCLE
    // =========================================================================

    private void Awake()
    {
        if (targetAnimator == null)
            targetAnimator = GetComponent<Animator>() ?? GetComponentInChildren<Animator>();

        if (headOrMouthBone == null)
            headOrMouthBone = FindHeadOrJawBone(transform, targetAnimator);

        _selfColliders = GetComponentsInChildren<Collider>(true);
        EnsureVFXHierarchyReady();
        StopAllLayersImmediate();
    }

    private void OnDisable()
    {
        ResetCameraRumble();
        StopAllLayersImmediate();
    }

    private void Update()
    {
        // 1. Evaluate Animator Auto-Sync for "Rage"
        _inRageStateNow = false;
        _currentAnimNormTime = 0f;
        bool animWantsBreath = false;

        if (enableAutoAnimatorSync && targetAnimator != null && targetAnimator.isActiveAndEnabled && targetAnimator.runtimeAnimatorController != null)
        {
            animWantsBreath = EvaluatePoisonSyncRules();
        }
        _isAnimDriven = animWantsBreath;

        // 2. Dual Input System: Hold [P] + [Q]/[E] sweep
        bool holdP = enableTestHotkeys && IsKeyHeld(testBreathHoldKey);
        if (enableTestHotkeys)
        {
            float sweepInput = 0f;
            if (IsKeyHeld(KeyCode.Q)) sweepInput -= 1f;
            if (IsKeyHeld(KeyCode.E)) sweepInput += 1f;

            if (Mathf.Abs(sweepInput) > 0.01f)
            {
                _testSweepYawDeg = Mathf.Clamp(_testSweepYawDeg + sweepInput * testHeadSweepSpeedDeg * Time.deltaTime, -testHeadSweepMaxAngle, testHeadSweepMaxAngle);
            }
            else if (!holdP)
            {
                _testSweepYawDeg = Mathf.MoveTowards(_testSweepYawDeg, 0f, testHeadSweepSpeedDeg * 1.4f * Time.deltaTime);
            }
        }

        // 3. Toggle poison breath state
        bool shouldBreathe = _isAnimDriven || _isManualEventActive || holdP;
        if (shouldBreathe && !_isBreathing)
        {
            StartPoisonBreath(holdP ? "Hold [P]" : (_isAnimDriven ? "Auto-Sync (Rage)" : "Animation Event"));
        }
        else if (!shouldBreathe && _isBreathing)
        {
            StopPoisonBreath();
        }
    }

    private void LateUpdate()
    {
        // Always lock Pivot_ToxicMouthOrigin to head/jaw bone AFTER animation updates head pose
        UpdateMouthPivotTransform();

        if (_isBreathing)
        {
            UpdateSweepingRotPuddleRaycast();
            if (enableCameraRumble)
                ApplyContinuousCameraRumble();
        }
        else
        {
            ResetCameraRumble();
        }
    }

#if UNITY_EDITOR
    private void OnGUI()
    {
        if (!showDebugHUD) return;

        const float width = 430f;
        const float height = 112f;
        Rect panel = new Rect(14f, Screen.height - height - 14f, width, height);

        Color prev = GUI.color;
        GUI.color = new Color(0.11f, 0.03f, 0.16f, 0.85f);
        GUI.Box(panel, GUIContent.none);
        GUI.color = prev;

        GUILayout.BeginArea(new Rect(panel.x + 10f, panel.y + 8f, panel.width - 20f, panel.height - 16f));
        GUIStyle title = new GUIStyle(GUI.skin.label) { fontStyle = FontStyle.Bold };
        title.normal.textColor = new Color(0.45f, 1f, 0.42f);
        GUILayout.Label($"[The Unknown Trio] Toxic Purple-Green Poison & Rot Breath", title);

        string boneName = headOrMouthBone != null ? headOrMouthBone.name : "Root Fallback";
        string impactInfo = _hasImpactHit ? "GROUND/WALL HIT (Rot Puddles Active)" : "Mid-Air";
        GUILayout.Label($"Bone: {boneName} | สถานะ: {_statusText}");
        GUILayout.Label($"Raycast: {impactInfo} | Rage: {(_inRageStateNow ? $"{_currentAnimNormTime * 100f:0}%" : "Standby")}");
        GUILayout.Label($"ทดสอบ: กด [{testBreathHoldKey}] ค้างเพื่อพ่นพิษ | กด [Q]/[E] หันหัวซ้าย-ขวา (Yaw: {_testSweepYawDeg:0}°)");
        GUILayout.EndArea();
    }
#endif

    // =========================================================================
    // PUBLIC API & ANIMATION EVENTS
    // =========================================================================

    public void AnimEvent_StartPoisonBreath()
    {
        _isManualEventActive = true;
        if (!_isBreathing)
            StartPoisonBreath("Animation Event");
    }

    public void AnimEvent_StopPoisonBreath()
    {
        _isManualEventActive = false;
        if (_isBreathing && !_isAnimDriven)
            StopPoisonBreath();
    }

    public void StartPoisonBreath(string sourceLabel = "Script")
    {
        EnsureVFXHierarchyReady();
        _isBreathing = true;
        _statusText = $"SPRAYING ({sourceLabel})";

        // Layer 1: Venom Gland Charge burst (0.00s - 0.45s)
        if (layer1VenomGlandCharge != null)
        {
            layer1VenomGlandCharge.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            layer1VenomGlandCharge.Play(true);
        }

        // Layer 2 & 3: Continuous toxic breath streams & 3D globules
        PlayEmitter(layer2AMouthLockedVenom);
        PlayEmitter(layer2BAcidGreenCoreStream);
        PlayEmitter(layer2CVioletPoisonBillows);
        PlayEmitter(layer3A3DToxicGlobules);
        PlayEmitter(layer3BVenomStreaks);
    }

    public void StopPoisonBreath()
    {
        _isBreathing = false;
        _hasImpactHit = false;
        _statusText = "Standby";

        StopEmitterSoft(layer1VenomGlandCharge);
        StopEmitterSoft(layer2AMouthLockedVenom);
        StopEmitterSoft(layer2BAcidGreenCoreStream);
        StopEmitterSoft(layer2CVioletPoisonBillows);
        StopEmitterSoft(layer3A3DToxicGlobules);
        StopEmitterSoft(layer3BVenomStreaks);
        StopEmitterSoft(layer4ACorrosiveRotPuddles);
        StopEmitterSoft(layer4BDecayBubbles);
        ResetCameraRumble();
    }

    // =========================================================================
    // HEAD/JAW BONE SEARCH, LATEUPDATE LOCK & SWEEPING RAYCAST
    // =========================================================================

    public static Transform FindHeadOrJawBone(Transform root, Animator anim = null)
    {
        if (root == null) return null;

        Transform[] all = root.GetComponentsInChildren<Transform>(true);
        string[] keywords = { "rigjaw", "jaw", "mouth", "righead", "head" };

        for (int k = 0; k < keywords.Length; k++)
        {
            string key = keywords[k];
            Transform exactMatch = null;
            Transform partialMatch = null;

            for (int i = 0; i < all.Length; i++)
            {
                Transform t = all[i];
                if (t == root) continue;
                string lower = t.name.ToLowerInvariant();

                // Skip decorative attachments like Head_Horn2, Head_Chain1, Spikes, Hair
                if (lower.Contains("horn") || lower.Contains("chain") || lower.Contains("spike") || lower.Contains("hair") || lower.Contains("mesh"))
                    continue;

                if (lower == key)
                {
                    exactMatch = t;
                    break;
                }
                if (partialMatch == null && lower.Contains(key))
                {
                    partialMatch = t;
                }
            }

            if (exactMatch != null) return exactMatch;
            if (partialMatch != null) return partialMatch;
        }

        if (anim != null && anim.isHuman)
        {
            Transform humanHead = anim.GetBoneTransform(HumanBodyBones.Head);
            if (humanHead != null) return humanHead;
        }

        return null;
    }

    private void UpdateMouthPivotTransform()
    {
        if (mouthPoisonOrigin == null) return;

        if (headOrMouthBone != null)
        {
            Vector3 worldPos = headOrMouthBone.TransformPoint(mouthLocalPositionOffset);
            Quaternion boneRot = headOrMouthBone.rotation * Quaternion.Euler(mouthLocalRotationOffset);
            if (Mathf.Abs(_testSweepYawDeg) > 0.01f)
                boneRot = Quaternion.AngleAxis(_testSweepYawDeg, Vector3.up) * boneRot;

            mouthPoisonOrigin.SetPositionAndRotation(worldPos, boneRot);
        }
        else
        {
            Vector3 fallbackPos = transform.TransformPoint(new Vector3(0f, 1.85f, 0.55f) + mouthLocalPositionOffset);
            Quaternion fallbackRot = transform.rotation * Quaternion.Euler(mouthLocalRotationOffset + new Vector3(0f, _testSweepYawDeg, 0f));
            mouthPoisonOrigin.SetPositionAndRotation(fallbackPos, fallbackRot);
        }
    }

    private void UpdateSweepingRotPuddleRaycast()
    {
        if (mouthPoisonOrigin == null || dynamicNecroticRotImpact == null) return;

        // Trace the actual parabolic gravity arc of the lobbed poison globs so puddles land exactly where globs hit the ground
        Vector3 prevPos = mouthPoisonOrigin.position;
        Vector3 velocity = mouthPoisonOrigin.forward * 10.5f;
        Vector3 gravity = Physics.gravity * 2.2f;
        const int arcSteps = 16;
        const float dt = 0.09f;

        bool found = false;
        Vector3 bestPoint = prevPos;
        Vector3 bestNormal = Vector3.up;

        for (int step = 0; step < arcSteps; step++)
        {
            velocity += gravity * dt;
            Vector3 nextPos = prevPos + velocity * dt;
            Vector3 seg = nextPos - prevPos;
            float segLen = seg.magnitude;

            if (segLen > 0.001f)
            {
                RaycastHit[] hits = Physics.SphereCastAll(prevPos, sphereCastRadius, seg / segLen, segLen, impactLayerMask, QueryTriggerInteraction.Ignore);
                float closestDist = float.MaxValue;
                for (int i = 0; i < hits.Length; i++)
                {
                    Collider col = hits[i].collider;
                    if (col == null || IsSelfCollider(col)) continue;

                    if (hits[i].distance < closestDist)
                    {
                        closestDist = hits[i].distance;
                        bestPoint = hits[i].point;
                        bestNormal = hits[i].normal;
                        found = true;
                    }
                }
                if (found) break;
            }

            prevPos = nextPos;
        }

        _hasImpactHit = found;
        if (found)
        {
            dynamicNecroticRotImpact.position = bestPoint + bestNormal * puddleSurfaceOffset;
            dynamicNecroticRotImpact.rotation = Quaternion.FromToRotation(Vector3.up, bestNormal);

            PlayEmitter(layer4ACorrosiveRotPuddles);
            PlayEmitter(layer4BDecayBubbles);
        }
        else
        {
            StopEmitterSoft(layer4ACorrosiveRotPuddles);
            StopEmitterSoft(layer4BDecayBubbles);
        }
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
    // AUTO-ANIMATOR SYNC & CAMERA RUMBLE
    // =========================================================================

    private bool EvaluatePoisonSyncRules()
    {
        if (poisonSyncRules == null || poisonSyncRules.Count == 0) return false;

        for (int i = 0; i < poisonSyncRules.Count; i++)
        {
            PoisonAnimSyncRule rule = poisonSyncRules[i];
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

            if (!inState) continue;

            _inRageStateNow = true;
            float frac = info.normalizedTime - Mathf.Floor(info.normalizedTime);
            _currentAnimNormTime = frac;

            if (frac >= rule.startNormalizedTime && frac <= rule.stopNormalizedTime)
                return true;
        }

        return false;
    }

    private void ApplyContinuousCameraRumble()
    {
        Camera cam = Camera.main;
        if (cam == null) return;

        cam.transform.localPosition -= _appliedRumbleOffset;

        float dist = Vector3.Distance(cam.transform.position, transform.position);
        float atten = Mathf.Clamp01(1f - dist / Mathf.Max(0.01f, cameraRumbleMaxDistance));
        float mag = cameraRumbleMagnitude * atten;

        if (mag > 0.0005f)
        {
            float t = Time.time * 28f;
            float rx = (Mathf.PerlinNoise(t, 0.3f) - 0.5f) * 2f * mag;
            float ry = (Mathf.PerlinNoise(0.7f, t) - 0.5f) * 2f * mag;
            _appliedRumbleOffset = new Vector3(rx, ry, 0f);
            cam.transform.localPosition += _appliedRumbleOffset;
        }
        else
        {
            _appliedRumbleOffset = Vector3.zero;
        }
    }

    private void ResetCameraRumble()
    {
        Camera cam = Camera.main;
        if (cam != null && _appliedRumbleOffset.sqrMagnitude > 0f)
            cam.transform.localPosition -= _appliedRumbleOffset;
        _appliedRumbleOffset = Vector3.zero;
    }

    private static void PlayEmitter(ParticleSystem ps)
    {
        if (ps != null && !ps.isEmitting)
            ps.Play(true);
    }

    private static void StopEmitterSoft(ParticleSystem ps)
    {
        if (ps != null && ps.isEmitting)
            ps.Stop(true, ParticleSystemStopBehavior.StopEmitting);
    }

    private void StopAllLayersImmediate()
    {
        _isBreathing = false;
        _hasImpactHit = false;
        StopClear(layer1VenomGlandCharge);
        StopClear(layer2AMouthLockedVenom);
        StopClear(layer2BAcidGreenCoreStream);
        StopClear(layer2CVioletPoisonBillows);
        StopClear(layer3A3DToxicGlobules);
        StopClear(layer3BVenomStreaks);
        StopClear(layer4ACorrosiveRotPuddles);
        StopClear(layer4BDecayBubbles);
    }

    private static void StopClear(ParticleSystem ps)
    {
        if (ps != null)
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
    }

    // =========================================================================
    // DUAL INPUT SYSTEM (HOLD P, Q/E SWEEP)
    // =========================================================================

    private static bool IsKeyHeld(KeyCode kc)
    {
        bool held = false;
#if ENABLE_INPUT_SYSTEM
        Keyboard kb = Keyboard.current;
        if (kb != null && TryMapKey(kc, out Key key) && kb[key].isPressed)
            held = true;
#endif
#if ENABLE_LEGACY_INPUT_MANAGER
        if (!held && Input.GetKey(kc))
            held = true;
#endif
        return held;
    }

#if ENABLE_INPUT_SYSTEM
    private static bool TryMapKey(KeyCode kc, out Key key)
    {
        if (kc == KeyCode.P) { key = Key.P; return true; }
        if (kc == KeyCode.Q) { key = Key.Q; return true; }
        if (kc == KeyCode.E) { key = Key.E; return true; }
        if (Enum.TryParse(kc.ToString(), true, out Key parsed)) { key = parsed; return true; }
        key = Key.None;
        return false;
    }
#endif

    // =========================================================================
    // PROCEDURAL 3D TOXIC GLOBULE MESH (16x12 TEARDROP/SLIME GLOBULE)
    // =========================================================================

    public static Mesh CreateToxicGlobule3DMesh(string meshName = "Mesh_ToxicGlobule3D", int lonSegments = 16, int latSegments = 12)
    {
        int cols = lonSegments + 1;
        int rows = latSegments + 1;
        Vector3[] verts = new Vector3[cols * rows];
        Vector2[] uvs = new Vector2[cols * rows];
        int[] tris = new int[lonSegments * latSegments * 6];

        for (int r = 0; r < rows; r++)
        {
            float v = (float)r / latSegments; // 0 = rear tapered tail, 1 = front rounded droplet bulb
            float phi = v * Mathf.PI;
            float sinPhi = Mathf.Sin(phi);
            float cosPhi = Mathf.Cos(phi);

            // Teardrop profile: bulbous front, stretched slime tail at rear
            float z = -cosPhi * 0.24f;
            float radiusProfile = sinPhi * (0.11f + 0.05f * v);

            for (int c = 0; c < cols; c++)
            {
                float u = (float)c / lonSegments;
                float theta = u * Mathf.PI * 2f;

                // Subtle organic slime wobble
                float wobble = 1f + 0.14f * Mathf.Sin(theta * 3f + v * 5f);
                float rad = radiusProfile * wobble;

                int idx = r * cols + c;
                verts[idx] = new Vector3(Mathf.Cos(theta) * rad, Mathf.Sin(theta) * rad, z);
                uvs[idx] = new Vector2(u, v);
            }
        }

        int ti = 0;
        for (int r = 0; r < latSegments; r++)
        {
            for (int c = 0; c < lonSegments; c++)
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
        mesh.triangles = tris;
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        return mesh;
    }

    // =========================================================================
    // PROCEDURAL TEXTURE GENERATORS (4 TEXTURES SHARED BY GENERATOR & RUNTIME)
    // =========================================================================

    public static Texture2D GenerateToxicPoisonGasTexture(int size = 256)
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

                float mask = Mathf.Pow(1f - r, 1.65f);
                float n1 = Mathf.PerlinNoise(nx * 4.2f + 1.1f, ny * 4.2f + 2.3f);
                float n2 = Mathf.PerlinNoise(nx * 9.6f + 6.4f, ny * 9.6f + 3.9f);
                float billow = Mathf.Clamp01((n1 * 0.65f + n2 * 0.35f) * 1.45f * mask);
                px[y * size + x] = new Color(1f, 1f, 1f, billow);
            }
        }

        tex.SetPixels(px);
        tex.Apply();
        return tex;
    }

    public static Texture2D GenerateCorrosiveRotPuddleTexture(int size = 512)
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
                float ang = Mathf.Atan2(dy, dx);

                // Jagged corrosive edge distortion using dual Perlin Noise
                float edgeNoise = Mathf.PerlinNoise(nx * 5.2f + 2.1f, ny * 5.2f + 4.7f) * 0.28f
                                + Mathf.PerlinNoise(Mathf.Cos(ang) * 2f + 5f, Mathf.Sin(ang) * 2f + 5f) * 0.16f;
                float distortedR = r + edgeNoise - 0.22f;

                if (distortedR > 0.94f) { px[y * size + x] = Color.clear; continue; }

                float bodyAlpha = 1f - SmoothStep(0.70f, 0.92f, distortedR);
                float acidRim = Mathf.Exp(-Mathf.Pow((distortedR - 0.78f) / 0.055f, 2f));

                // Corrosive bubble pits inside the puddle
                float pitNoise = Mathf.PerlinNoise(nx * 14f + 8.3f, ny * 14f + 1.9f);
                float pits = SmoothStep(0.58f, 0.80f, pitNoise) * 0.45f;

                Color col = Color.Lerp(new Color(0.52f, 0.85f, 0.58f), new Color(0.95f, 1f, 0.85f), Mathf.Clamp01(acidRim * 0.9f + pits * 0.5f));
                float alpha = Mathf.Clamp01(bodyAlpha * (0.78f + pits * 0.22f) + acidRim * 0.45f);
                px[y * size + x] = new Color(col.r, col.g, col.b, alpha);
            }
        }

        tex.SetPixels(px);
        tex.Apply();
        return tex;
    }

    public static Texture2D GenerateToxicAcidBubbleTexture(int size = 128)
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
                if (r >= 1f) { px[y * size + x] = Color.clear; continue; }

                // Translucent center + bright glowing rim + specular highlight dot
                float rim = Mathf.Exp(-Mathf.Pow((r - 0.82f) / 0.11f, 2f));
                float fill = (1f - SmoothStep(0.84f, 0.98f, r)) * 0.24f;
                float specDist = Mathf.Sqrt((dx + 0.30f) * (dx + 0.30f) + (dy - 0.32f) * (dy - 0.32f));
                float spec = Mathf.Exp(-specDist * specDist * 28f) * 0.95f;

                float alpha = Mathf.Clamp01(rim * 0.92f + fill + spec);
                px[y * size + x] = new Color(0.78f, 1f, 0.65f, alpha);
            }
        }

        tex.SetPixels(px);
        tex.Apply();
        return tex;
    }

    public static Texture2D GenerateVenomCoreGlowTexture(int size = 128)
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
                float alpha = Mathf.Clamp01((Mathf.Exp(-r * r * 5.2f) * 0.82f + Mathf.Exp(-r * r * 22f) * 0.70f) * (1f - SmoothStep(0.78f, 1f, r)));
                px[y * size + x] = new Color(1f, 1f, 1f, alpha);
            }
        }

        tex.SetPixels(px);
        tex.Apply();
        return tex;
    }

    // =========================================================================
    // RUNTIME SELF-HEALING 4-LAYER FALLBACK (WORKS EVEN BEFORE CLICKING MENU 32)
    // =========================================================================

    private void EnsureVFXHierarchyReady()
    {
        if (mouthPoisonOrigin != null &&
            layer1VenomGlandCharge != null &&
            layer2AMouthLockedVenom != null &&
            layer2BAcidGreenCoreStream != null &&
            layer2CVioletPoisonBillows != null &&
            layer3A3DToxicGlobules != null &&
            layer3BVenomStreaks != null &&
            dynamicNecroticRotImpact != null &&
            layer4ACorrosiveRotPuddles != null &&
            layer4BDecayBubbles != null)
        {
            return;
        }

        if (_rtGlobuleMesh == null) _rtGlobuleMesh = CreateToxicGlobule3DMesh();
        if (_rtGasTex == null) _rtGasTex = GenerateToxicPoisonGasTexture(128);
        if (_rtPuddleTex == null) _rtPuddleTex = GenerateCorrosiveRotPuddleTexture(256);
        if (_rtBubbleTex == null) _rtBubbleTex = GenerateToxicAcidBubbleTexture(128);
        if (_rtGlowTex == null) _rtGlowTex = GenerateVenomCoreGlowTexture(128);

        Material acidAddMat = CreateRuntimeParticleMat(true, new Color(0.45f * 4.4f, 1f * 4.4f, 0.14f * 4.4f, 1f), _rtGasTex);
        Material glowAddMat = CreateRuntimeParticleMat(true, new Color(0.48f * 4.4f, 1f * 4.4f, 0.16f * 4.4f, 1f), _rtGlowTex);
        Material violetStreakMat = CreateRuntimeParticleMat(true, new Color(0.72f * 3.8f, 0.18f * 3.8f, 1f * 3.8f, 1f), _rtGlowTex);
        Material violetFogMat = CreateRuntimeParticleMat(false, new Color(0.32f, 0.08f, 0.48f, 0.78f), _rtGasTex);
        Material puddleMat = CreateRuntimeParticleMat(false, Color.white, _rtPuddleTex);
        Material bubbleMat = CreateRuntimeParticleMat(true, new Color(0.45f * 2.4f, 1f * 2.4f, 0.25f * 2.4f, 0.95f), _rtBubbleTex);
        Material globuleLitMat = CreateRuntimeLitGlobuleMat();

        Transform root = transform.Find("VFX_ToxicPoisonBreath_Root");
        if (root == null)
        {
            GameObject rGo = new GameObject("VFX_ToxicPoisonBreath_Root");
            rGo.transform.SetParent(transform, false);
            root = rGo.transform;
        }

        if (mouthPoisonOrigin == null)
        {
            GameObject mGo = new GameObject("Pivot_ToxicMouthOrigin");
            mGo.transform.SetParent(root, false);
            mouthPoisonOrigin = mGo.transform;
        }

        // Layer 1: Venom Gland Charge (0.00s - 0.45s)
        if (layer1VenomGlandCharge == null)
        {
            ParticleSystem ps = CreateStoppedPS(mouthPoisonOrigin, "L1_Anticipation_VenomGlandCharge");
            var m = ps.main;
            m.duration = 0.48f; m.loop = false; m.playOnAwake = false;
            m.startLifetime = 0.45f; m.startSpeed = 0f; m.startSize = 1.6f;
            m.startColor = new Color(0.45f * 4.4f, 1f * 4.4f, 0.15f * 4.4f, 1f);
            m.simulationSpace = ParticleSystemSimulationSpace.Local;
            var em = ps.emission; em.rateOverTime = 0f; em.SetBursts(new[] { new ParticleSystem.Burst(0f, 1) });
            var sh = ps.shape; sh.enabled = false;
            var ren = ps.GetComponent<ParticleSystemRenderer>();
            ren.renderMode = ParticleSystemRenderMode.Billboard; ren.material = glowAddMat;
            layer1VenomGlandCharge = ps;
        }

        // Layer 2A: Mouth-Locked Venom (Local, Speed 12, Life 0.15, Rate 45)
        if (layer2AMouthLockedVenom == null)
        {
            ParticleSystem ps = CreateStoppedPS(mouthPoisonOrigin, "L2A_Main_MouthLockedVenom");
            var m = ps.main;
            m.loop = true; m.playOnAwake = false;
            m.startLifetime = 0.15f; m.startSpeed = 12f; m.startSize = new ParticleSystem.MinMaxCurve(0.65f, 1.15f);
            m.simulationSpace = ParticleSystemSimulationSpace.Local;
            var em = ps.emission; em.rateOverTime = 45f;
            var sh = ps.shape; sh.enabled = true; sh.shapeType = ParticleSystemShapeType.Cone; sh.angle = 7f; sh.radius = 0.14f;
            var ren = ps.GetComponent<ParticleSystemRenderer>();
            ren.renderMode = ParticleSystemRenderMode.Billboard; ren.material = acidAddMat;
            layer2AMouthLockedVenom = ps;
        }

        // Layer 2B: Lobbed Acid Green Poison Globs Core (World, Gravity 2.0, Arc & Drop)
        if (layer2BAcidGreenCoreStream == null)
        {
            ParticleSystem ps = CreateStoppedPS(mouthPoisonOrigin, "L2B_Main_AcidGreenCoreStream");
            var m = ps.main;
            m.loop = true; m.playOnAwake = false;
            m.startLifetime = new ParticleSystem.MinMaxCurve(0.85f, 1.35f); m.startSpeed = new ParticleSystem.MinMaxCurve(8.5f, 13.0f);
            m.startSize = new ParticleSystem.MinMaxCurve(0.85f, 1.45f);
            m.gravityModifier = 2.0f;
            m.simulationSpace = ParticleSystemSimulationSpace.World;
            var em = ps.emission; em.rateOverTime = 26f;
            var sh = ps.shape; sh.enabled = true; sh.shapeType = ParticleSystemShapeType.Cone; sh.angle = 13f; sh.radius = 0.18f;
            var rot = ps.rotationOverLifetime; rot.enabled = true; rot.z = 200f * Mathf.Deg2Rad;
            var colMod = ps.collision; colMod.enabled = true; colMod.type = ParticleSystemCollisionType.World; colMod.mode = ParticleSystemCollisionMode.Collision3D;
            colMod.bounce = 0.15f; colMod.dampen = 0.75f;
            var ren = ps.GetComponent<ParticleSystemRenderer>();
            ren.renderMode = ParticleSystemRenderMode.Billboard; ren.material = acidAddMat;
            layer2BAcidGreenCoreStream = ps;
        }

        // Layer 2C: Heavy Violet Poison Billows trailing the falling globs (Alpha Blend, World, Gravity 1.55)
        if (layer2CVioletPoisonBillows == null)
        {
            ParticleSystem ps = CreateStoppedPS(mouthPoisonOrigin, "L2C_Main_VioletPoisonBillows");
            var m = ps.main;
            m.loop = true; m.playOnAwake = false;
            m.startLifetime = new ParticleSystem.MinMaxCurve(0.95f, 1.45f); m.startSpeed = new ParticleSystem.MinMaxCurve(7.5f, 12.0f);
            m.startSize = new ParticleSystem.MinMaxCurve(1.15f, 2.15f);
            m.gravityModifier = 1.55f;
            m.simulationSpace = ParticleSystemSimulationSpace.World;
            var em = ps.emission; em.rateOverTime = 34f;
            var sh = ps.shape; sh.enabled = true; sh.shapeType = ParticleSystemShapeType.Cone; sh.angle = 16f; sh.radius = 0.24f;
            var noise = ps.noise; noise.enabled = true; noise.strength = 0.85f; noise.frequency = 0.65f;
            var colMod = ps.collision; colMod.enabled = true; colMod.type = ParticleSystemCollisionType.World; colMod.mode = ParticleSystemCollisionMode.Collision3D;
            colMod.bounce = 0.10f; colMod.dampen = 0.80f;
            var ren = ps.GetComponent<ParticleSystemRenderer>();
            ren.renderMode = ParticleSystemRenderMode.Billboard; ren.material = violetFogMat;
            layer2CVioletPoisonBillows = ps;
        }

        // Layer 3A: Chunky 3D Lobbed Toxic Globs (Mesh, World, Heavy Gravity 2.4, World Collision3D Splash/Bounce)
        if (layer3A3DToxicGlobules == null)
        {
            ParticleSystem ps = CreateStoppedPS(mouthPoisonOrigin, "L3A_Secondary_3DToxicGlobules");
            var m = ps.main;
            m.loop = true; m.playOnAwake = false;
            m.startLifetime = new ParticleSystem.MinMaxCurve(1.15f, 1.85f); m.startSpeed = new ParticleSystem.MinMaxCurve(8.5f, 13.5f);
            m.startSize = new ParticleSystem.MinMaxCurve(1.15f, 2.10f); m.gravityModifier = 2.4f;
            m.simulationSpace = ParticleSystemSimulationSpace.World;
            var em = ps.emission; em.rateOverTime = 24f;
            var sh = ps.shape; sh.enabled = true; sh.shapeType = ParticleSystemShapeType.Cone; sh.angle = 16f; sh.radius = 0.22f;
            var col = ps.collision; col.enabled = true; col.type = ParticleSystemCollisionType.World; col.mode = ParticleSystemCollisionMode.Collision3D;
            col.bounce = 0.28f; col.dampen = 0.55f;
            var ren = ps.GetComponent<ParticleSystemRenderer>();
            ren.renderMode = ParticleSystemRenderMode.Mesh; ren.mesh = _rtGlobuleMesh; ren.material = globuleLitMat;
            layer3A3DToxicGlobules = ps;
        }

        // Layer 3B: Falling Venom Droplet Streaks (Stretched Billboard, Gravity 2.2)
        if (layer3BVenomStreaks == null)
        {
            ParticleSystem ps = CreateStoppedPS(mouthPoisonOrigin, "L3B_Secondary_VenomStreaks");
            var m = ps.main;
            m.loop = true; m.playOnAwake = false;
            m.startLifetime = new ParticleSystem.MinMaxCurve(0.60f, 1.05f); m.startSpeed = new ParticleSystem.MinMaxCurve(9.5f, 14.5f);
            m.startSize = new ParticleSystem.MinMaxCurve(0.10f, 0.20f);
            m.gravityModifier = 2.2f;
            m.simulationSpace = ParticleSystemSimulationSpace.World;
            var em = ps.emission; em.rateOverTime = 36f;
            var sh = ps.shape; sh.enabled = true; sh.shapeType = ParticleSystemShapeType.Cone; sh.angle = 15f; sh.radius = 0.20f;
            var ren = ps.GetComponent<ParticleSystemRenderer>();
            ren.renderMode = ParticleSystemRenderMode.Stretch; ren.velocityScale = 0.05f; ren.lengthScale = 3.6f; ren.material = violetStreakMat;
            layer3BVenomStreaks = ps;
        }

        // Layer 4: Dynamic Necrotic Rot Impact Holder
        if (dynamicNecroticRotImpact == null)
        {
            GameObject impGo = new GameObject("Dynamic_NecroticRotImpact");
            impGo.transform.SetParent(root, false);
            dynamicNecroticRotImpact = impGo.transform;
        }

        // Layer 4A: Corrosive Rot Puddles (Horizontal Billboard, World, Life 1.8-2.8, Size 2.2-3.4, Rate 14)
        if (layer4ACorrosiveRotPuddles == null)
        {
            ParticleSystem ps = CreateStoppedPS(dynamicNecroticRotImpact, "L4A_Impact_CorrosiveRotPuddles");
            var m = ps.main;
            m.loop = true; m.playOnAwake = false;
            m.startLifetime = new ParticleSystem.MinMaxCurve(1.8f, 2.8f); m.startSpeed = 0f;
            m.startSize = new ParticleSystem.MinMaxCurve(2.2f, 3.4f);
            m.simulationSpace = ParticleSystemSimulationSpace.World;
            var em = ps.emission; em.rateOverTime = 14f;
            var sh = ps.shape; sh.enabled = true; sh.shapeType = ParticleSystemShapeType.Circle; sh.radius = 0.75f; sh.rotation = new Vector3(-90f, 0f, 0f);
            var col = ps.colorOverLifetime; col.enabled = true;
            Gradient g = new Gradient();
            g.SetKeys(
                new[] { new GradientColorKey(new Color(0.42f, 1f, 0.18f), 0f), new GradientColorKey(new Color(0.55f, 0.14f, 0.72f), 0.48f), new GradientColorKey(new Color(0.06f, 0.03f, 0.08f), 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(0.90f, 0.12f), new GradientAlphaKey(0.78f, 0.72f), new GradientAlphaKey(0f, 1f) });
            col.color = new ParticleSystem.MinMaxGradient(g);
            var ren = ps.GetComponent<ParticleSystemRenderer>();
            ren.renderMode = ParticleSystemRenderMode.HorizontalBillboard; ren.material = puddleMat;
            layer4ACorrosiveRotPuddles = ps;
        }

        // Layer 4B: Decay Bubbles (Billboard, World, Rate 32, Gravity -0.25, Size Curve 0.25 -> 1.35 -> 1.5 -> 0.0)
        if (layer4BDecayBubbles == null)
        {
            ParticleSystem ps = CreateStoppedPS(dynamicNecroticRotImpact, "L4B_Residual_DecayBubbles");
            var m = ps.main;
            m.loop = true; m.playOnAwake = false;
            m.startLifetime = new ParticleSystem.MinMaxCurve(0.55f, 1.05f); m.startSpeed = new ParticleSystem.MinMaxCurve(0.35f, 0.95f);
            m.startSize = new ParticleSystem.MinMaxCurve(0.22f, 0.42f); m.gravityModifier = -0.25f;
            m.simulationSpace = ParticleSystemSimulationSpace.World;
            var em = ps.emission; em.rateOverTime = 32f;
            var sh = ps.shape; sh.enabled = true; sh.shapeType = ParticleSystemShapeType.Circle; sh.radius = 1.45f; sh.rotation = new Vector3(-90f, 0f, 0f);
            var sz = ps.sizeOverLifetime; sz.enabled = true;
            sz.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(
                new Keyframe(0f, 0.25f), new Keyframe(0.58f, 1.35f), new Keyframe(0.88f, 1.50f), new Keyframe(1f, 0.0f)));
            var ren = ps.GetComponent<ParticleSystemRenderer>();
            ren.renderMode = ParticleSystemRenderMode.Billboard; ren.material = bubbleMat;
            layer4BDecayBubbles = ps;
        }
    }

    private static ParticleSystem CreateStoppedPS(Transform parent, string name)
    {
        GameObject go = new GameObject(name);
        go.transform.SetParent(parent, false);
        ParticleSystem ps = go.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        return ps;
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

    private static Material CreateRuntimeLitGlobuleMat()
    {
        Shader shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
        Material mat = new Material(shader);
        if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", new Color(0.28f, 0.85f, 0.14f, 1f));
        if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", 0.88f);
        if (mat.HasProperty("_EmissionColor")) mat.SetColor("_EmissionColor", new Color(0.40f * 3.5f, 1f * 3.5f, 0.12f * 3.5f, 1f));
        mat.EnableKeyword("_EMISSION");
        return mat;
    }

    private static float SmoothStep(float e0, float e1, float x)
    {
        float t = Mathf.Clamp01((x - e0) / Mathf.Max(0.0001f, e1 - e0));
        return t * t * (3f - 2f * t);
    }
}
