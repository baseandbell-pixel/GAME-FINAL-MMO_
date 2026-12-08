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
/// AAA Boss VFX System: Claw-Attached Razor Air Scratch VFX (No Blood — Clean High-Impact Energy Edition)
/// Designed for Boss "The Unknown Trio" in Unity 6 (URP).
/// Features:
/// - Auto-locks LeftClawRig &amp; RightClawRig to real hand/claw bones (hand_l / hand_r) in LateUpdate()
/// - Layer 1: 4-Point Crimson-Rose Star Glint at claw tips (0.00s - 0.24s, Local, HDR 4.8x)
/// - Layer 2A: 3 Silky-Smooth Parallel Razor Claw Trails per hand (numCornerVertices=4, White-Rose -> Crimson-Magenta -> Violet-Red)
/// - Layer 2B: 3D Curved Crescent Triple-Claw Air Slash Wave (Mesh_CurvedClawArc3D, spinning energy arc)
/// - Layer 3: Luminous Air-Tear Plasma Streaks &amp; Embers trailing off the claws
/// - Layer 4: Clean Crimson-Gold Impact Spark Burst &amp; Shockwave Ring on Player hit (no blood marks/splatter)
/// - Auto-Animator Sync for Read-Only FBX attacks + Press [J] test (Dual Input) + Bottom-Left OnGUI HUD
/// </summary>
[AddComponentMenu("yeen VFX/33. [Boss] กรงเล็บข่วนอากาศพลังงาน 4 เลเยอร์ (Claw Air Scratch VFX)")]
public class MMOUnknownTrioClawBloodVFX : MonoBehaviour
{
    [Serializable]
    public class AttackClawSyncRule
    {
        public string animatorStateName = "attack1";
        public int layerIndex = 0;

        [Range(0f, 1f)]
        public float startNormalizedTime = 0.20f;

        [Range(0f, 1f)]
        public float stopNormalizedTime = 0.62f;

        public bool useLeftClaw = true;
        public bool useRightClaw = true;
    }

    [Header("1. Claw Bone Lock (LateUpdate)")]
    public Transform leftClawBone;
    public Transform rightClawBone;
    public Transform leftClawRig;
    public Transform rightClawRig;

    [Tooltip("Fine-tune claw tip offset relative to left hand/claw bone")]
    public Vector3 leftClawTipOffset = new Vector3(0f, 0f, 0.16f);

    [Tooltip("Fine-tune claw tip offset relative to right hand/claw bone")]
    public Vector3 rightClawTipOffset = new Vector3(0f, 0f, 0.16f);

    [Header("2. 4-Layer VFX References & Prefabs")]
    public ParticleSystem leftLayer1Glint;
    public ParticleSystem rightLayer1Glint;
    public TrailRenderer[] leftClawTrails;
    public TrailRenderer[] rightClawTrails;
    public ParticleSystem leftLayer3AirStreaks;
    public ParticleSystem rightLayer3AirStreaks;

    [Tooltip("Prefab 1: VFX_AirScratch_WaveBurst.prefab (3D Curved Triple-Claw Energy Slash)")]
    public GameObject airScratchWaveBurstPrefab;

    [Tooltip("Prefab 2: VFX_ClawAirHit_SparkBurst.prefab (Clean Crimson-Gold Impact Spark Burst, No Blood)")]
    public GameObject clawHitSparkBurstPrefab;

    [Header("3. Player Hit Detection & Micro Camera Shake")]
    public string playerTag = "Player";
    public float clawHitRadius = 1.15f;
    public float frontReachDistance = 1.65f;
    public LayerMask hitLayerMask = ~0;
    public bool enableCameraShake = true;
    public float shakeDuration = 0.16f;
    public float shakeMagnitude = 0.11f;
    public float shakeMaxDistance = 28f;

    [Header("4. Auto-Animator Sync (Read-Only FBX Support)")]
    public Animator targetAnimator;
    public bool enableAutoAnimatorSync = true;
    public List<AttackClawSyncRule> attackSyncRules = new List<AttackClawSyncRule>
    {
        new AttackClawSyncRule { animatorStateName = "Attack", layerIndex = 0, startNormalizedTime = 0.20f, stopNormalizedTime = 0.62f, useLeftClaw = false, useRightClaw = true },
        new AttackClawSyncRule { animatorStateName = "Attack1", layerIndex = 0, startNormalizedTime = 0.20f, stopNormalizedTime = 0.62f, useLeftClaw = false, useRightClaw = true },
        new AttackClawSyncRule { animatorStateName = "Attack2", layerIndex = 0, startNormalizedTime = 0.18f, stopNormalizedTime = 0.65f, useLeftClaw = true, useRightClaw = false },
        new AttackClawSyncRule { animatorStateName = "Attack3", layerIndex = 0, startNormalizedTime = 0.22f, stopNormalizedTime = 0.68f, useLeftClaw = true, useRightClaw = true },
        new AttackClawSyncRule { animatorStateName = "Claw Attack", layerIndex = 0, startNormalizedTime = 0.20f, stopNormalizedTime = 0.65f, useLeftClaw = true, useRightClaw = true },
        new AttackClawSyncRule { animatorStateName = "attack1", layerIndex = 0, startNormalizedTime = 0.20f, stopNormalizedTime = 0.62f, useLeftClaw = false, useRightClaw = true },
        new AttackClawSyncRule { animatorStateName = "attack2", layerIndex = 0, startNormalizedTime = 0.18f, stopNormalizedTime = 0.65f, useLeftClaw = true, useRightClaw = false },
        new AttackClawSyncRule { animatorStateName = "attack3", layerIndex = 0, startNormalizedTime = 0.22f, stopNormalizedTime = 0.68f, useLeftClaw = true, useRightClaw = true },
        new AttackClawSyncRule { animatorStateName = "attack4", layerIndex = 0, startNormalizedTime = 0.22f, stopNormalizedTime = 0.70f, useLeftClaw = true, useRightClaw = true }
    };

    [Header("5. Test Controls (Key J) & Bottom-Left OnGUI HUD")]
    public bool enableTestHotkey = true;
    public KeyCode testSwingKey = KeyCode.J;
    public float testSwingDuration = 0.42f;
    public bool showDebugHUD = true;

    // Runtime state
    private bool _inSwingWindow;
    private bool _activeUseLeft;
    private bool _activeUseRight;
    private bool _hasHitPlayerThisSwing;
    private bool _isAnimDrivenSwing;
    private bool _isManualEventSwing;
    private float _testSwingTimer;
    private Coroutine _shakeCoroutine;
    private Vector3 _appliedShakeOffset = Vector3.zero;
    private int _hitCount;
    private string _statusText = "Standby";

    // Shared runtime fallback assets
    private static Mesh _rtClawArcMesh;
    private static Texture2D _rtScratchTex;
    private static Texture2D _rtStarGlintTex;
    private static Texture2D _rtTrailGlowTex;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        _rtClawArcMesh = null;
        _rtScratchTex = null;
        _rtStarGlintTex = null;
        _rtTrailGlowTex = null;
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

            if (anim.GetComponent<MMOUnknownTrioClawBloodVFX>() == null)
            {
                anim.gameObject.AddComponent<MMOUnknownTrioClawBloodVFX>();
                Debug.Log($"[MMOUnknownTrioClawBloodVFX] Auto-attached Claw Air Scratch VFX to '{anim.gameObject.name}'. Press [J] to test.");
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

        if (leftClawBone == null || rightClawBone == null)
            AutoFindClawBones(transform, targetAnimator, ref leftClawBone, ref rightClawBone);

        EnsureClawRigsReady();
        ForceDisableAllTrailsAndParticles();
    }

    private void OnDisable()
    {
        ResetCameraShake();
        ForceDisableAllTrailsAndParticles();
    }

    private void Update()
    {
        bool animWantsSwing = false;
        bool animLeft = true;
        bool animRight = true;

        if (enableAutoAnimatorSync && targetAnimator != null && targetAnimator.isActiveAndEnabled && targetAnimator.runtimeAnimatorController != null)
        {
            animWantsSwing = EvaluateAttackSyncRules(out animLeft, out animRight);
        }
        _isAnimDrivenSwing = animWantsSwing;

        if (enableTestHotkey && WasKeyPressedDown(testSwingKey))
        {
            _testSwingTimer = testSwingDuration;
            StartClawScratch(true, true, "Test Key [J]");
        }

        bool testActive = false;
        if (_testSwingTimer > 0f)
        {
            _testSwingTimer -= Time.deltaTime;
            testActive = _testSwingTimer > 0f;
        }

        bool shouldSwing = _isAnimDrivenSwing || _isManualEventSwing || testActive;
        if (shouldSwing && !_inSwingWindow)
        {
            StartClawScratch(animWantsSwing ? animLeft : true, animWantsSwing ? animRight : true,
                _isAnimDrivenSwing ? "Auto-Sync (Attack)" : "Animation Event");
        }
        else if (!shouldSwing && _inSwingWindow)
        {
            StopClawScratch();
        }
    }

    private void LateUpdate()
    {
        UpdateClawRigTransforms();

        if (_inSwingWindow && !_hasHitPlayerThisSwing)
        {
            DetectAndSparkPlayer();
        }
    }

#if UNITY_EDITOR
    private void OnGUI()
    {
        if (!showDebugHUD) return;

        const float width = 430f;
        const float height = 104f;
        Rect panel = new Rect(14f, Screen.height - height - 136f, width, height);

        Color prev = GUI.color;
        GUI.color = new Color(0.16f, 0.03f, 0.09f, 0.85f);
        GUI.Box(panel, GUIContent.none);
        GUI.color = prev;

        GUILayout.BeginArea(new Rect(panel.x + 10f, panel.y + 8f, panel.width - 20f, panel.height - 16f));
        GUIStyle title = new GUIStyle(GUI.skin.label) { fontStyle = FontStyle.Bold };
        title.normal.textColor = new Color(1f, 0.45f, 0.65f);
        GUILayout.Label($"[The Unknown Trio] Razor Claw Air Scratch VFX (Clean Energy)", title);

        string lName = leftClawBone != null ? leftClawBone.name : "None";
        string rName = rightClawBone != null ? rightClawBone.name : "None";
        GUILayout.Label($"Claw Bones: L={lName} | R={rName}");
        GUILayout.Label($"สถานะ: {_statusText} | Impact Sparks: {_hitCount}");
        GUILayout.Label($"ทดสอบ: กดปุ่ม [{testSwingKey}] ตวัดกรงเล็บพลังงาน 3 นิ้ว (ไม่มีรอยเลือด)");
        GUILayout.EndArea();
    }
#endif

    // =========================================================================
    // PUBLIC API & ANIMATION EVENTS
    // =========================================================================

    public void AnimEvent_StartClawScratch()
    {
        _isManualEventSwing = true;
        StartClawScratch(true, true, "Animation Event");
    }

    public void AnimEvent_StopClawScratch()
    {
        _isManualEventSwing = false;
        if (_inSwingWindow && !_isAnimDrivenSwing)
            StopClawScratch();
    }

    public void TriggerBloodImpactOnPlayer(Transform playerTr)
    {
        if (playerTr == null) return;
        Vector3 hitPoint = playerTr.position + Vector3.up * 1.15f;
        Collider col = playerTr.GetComponentInChildren<Collider>();
        if (col != null)
        {
            Vector3 refPt = rightClawRig != null ? rightClawRig.position : transform.position + transform.forward;
            hitPoint = col.ClosestPoint(refPt);
        }

        Vector3 dir = (hitPoint - transform.position).normalized;
        if (dir.sqrMagnitude < 0.001f) dir = transform.forward;
        SpawnCleanImpactSparkVFX(hitPoint, dir);
    }

    // =========================================================================
    // SWING CONTROL & CLEAN SPARK IMPACT DETECTION (NO BLOOD)
    // =========================================================================

    private void StartClawScratch(bool useLeft, bool useRight, string source)
    {
        EnsureClawRigsReady();
        _inSwingWindow = true;
        _activeUseLeft = useLeft;
        _activeUseRight = useRight;
        _hasHitPlayerThisSwing = false;
        _statusText = $"SWINGING ({source})";

        if (useLeft)
        {
            PlayOneShot(leftLayer1Glint);
            SetTrailsEmitting(leftClawTrails, true, true);
            PlayEmitter(leftLayer3AirStreaks);
            SpawnAirScratchWave(leftClawRig, 28f);
        }

        if (useRight)
        {
            PlayOneShot(rightLayer1Glint);
            SetTrailsEmitting(rightClawTrails, true, true);
            PlayEmitter(rightLayer3AirStreaks);
            SpawnAirScratchWave(rightClawRig, -28f);
        }
    }

    private void StopClawScratch()
    {
        _inSwingWindow = false;
        _statusText = "Standby";

        SetTrailsEmitting(leftClawTrails, false, false);
        SetTrailsEmitting(rightClawTrails, false, false);
        StopSoft(leftLayer3AirStreaks);
        StopSoft(rightLayer3AirStreaks);
    }

    private bool DetectAndSparkPlayer()
    {
        Vector3[] checkPoints = new Vector3[3];
        int count = 0;
        if (_activeUseLeft && leftClawRig != null) checkPoints[count++] = leftClawRig.position;
        if (_activeUseRight && rightClawRig != null) checkPoints[count++] = rightClawRig.position;
        checkPoints[count++] = transform.position + transform.forward * frontReachDistance + Vector3.up * 1.15f;

        for (int p = 0; p < count; p++)
        {
            Collider[] hits = Physics.OverlapSphere(checkPoints[p], clawHitRadius, hitLayerMask, QueryTriggerInteraction.Collide);
            for (int i = 0; i < hits.Length; i++)
            {
                Collider col = hits[i];
                if (col == null || col.transform.IsChildOf(transform)) continue;
                if (!IsPlayerCollider(col)) continue;

                Vector3 contactPoint = col.ClosestPoint(checkPoints[p]);
                Vector3 dir = (contactPoint - transform.position).normalized;
                if (dir.sqrMagnitude < 0.001f) dir = transform.forward;

                SpawnCleanImpactSparkVFX(contactPoint, dir);
                _hasHitPlayerThisSwing = true;
                _statusText = $"RAZOR HIT on '{col.gameObject.name}'!";
                return true;
            }
        }

        return false;
    }

    private bool IsPlayerCollider(Collider col)
    {
        if (string.IsNullOrEmpty(playerTag)) return false;
        try
        {
            if (col.CompareTag(playerTag)) return true;
            if (col.transform.root != null && col.transform.root.CompareTag(playerTag)) return true;
        }
        catch (UnityException)
        {
        }
        return false;
    }

    private void SpawnAirScratchWave(Transform clawRig, float rollZDeg)
    {
        Vector3 spawnPos = transform.position + transform.forward * 1.15f + Vector3.up * 1.30f;
        if (clawRig != null)
            spawnPos = Vector3.Lerp(clawRig.position, spawnPos, 0.45f);

        Quaternion spawnRot = Quaternion.LookRotation(transform.forward, Vector3.up) * Quaternion.Euler(0f, 0f, rollZDeg);

        GameObject go = airScratchWaveBurstPrefab != null
            ? Instantiate(airScratchWaveBurstPrefab, spawnPos, spawnRot)
            : CreateRuntimeAirScratchWaveFallback(spawnPos, spawnRot);

        RestartAllPS(go);
        Destroy(go, 1.2f);
    }

    private void SpawnCleanImpactSparkVFX(Vector3 hitPoint, Vector3 hitDir)
    {
        Quaternion rot = Quaternion.LookRotation(hitDir.normalized, Vector3.up);

        GameObject go = clawHitSparkBurstPrefab != null
            ? Instantiate(clawHitSparkBurstPrefab, hitPoint, rot)
            : CreateRuntimeCleanImpactFallback(hitPoint, rot);

        RestartAllPS(go);
        Destroy(go, 1.6f);

        _hitCount++;
        if (enableCameraShake)
            TriggerMicroCameraShake(hitPoint);
    }

    // =========================================================================
    // CLAW BONE AUTO-FIND & LATEUPDATE LOCK
    // =========================================================================

    public static void AutoFindClawBones(Transform root, Animator anim, ref Transform leftBone, ref Transform rightBone)
    {
        if (anim != null && anim.isHuman)
        {
            if (leftBone == null) leftBone = anim.GetBoneTransform(HumanBodyBones.LeftHand);
            if (rightBone == null) rightBone = anim.GetBoneTransform(HumanBodyBones.RightHand);
            if (leftBone != null && rightBone != null) return;
        }

        Transform[] all = root.GetComponentsInChildren<Transform>(true);
        if (leftBone == null) leftBone = FindSideClawBone(all, root, true);
        if (rightBone == null) rightBone = FindSideClawBone(all, root, false);
    }

    private static Transform FindSideClawBone(Transform[] all, Transform root, bool isLeft)
    {
        string[] bodyKeys = { "claw", "hand", "palm" };
        string[] sideKeys = isLeft ? new[] { "left", "l_", "_l" } : new[] { "right", "r_", "_r" };

        for (int b = 0; b < bodyKeys.Length; b++)
        {
            for (int i = 0; i < all.Length; i++)
            {
                Transform t = all[i];
                if (t == root) continue;
                string lower = t.name.ToLowerInvariant();
                if (lower.Contains("ik_") || lower.Contains("root") || lower.Contains("gun") || lower.Contains("mesh"))
                    continue;
                if (!lower.Contains(bodyKeys[b])) continue;

                for (int s = 0; s < sideKeys.Length; s++)
                {
                    if (lower.Contains(sideKeys[s]))
                        return t;
                }
            }
        }
        return null;
    }

    private void UpdateClawRigTransforms()
    {
        if (leftClawRig != null && leftClawBone != null)
        {
            leftClawRig.position = leftClawBone.TransformPoint(leftClawTipOffset);
            leftClawRig.rotation = leftClawBone.rotation;
        }

        if (rightClawRig != null && rightClawBone != null)
        {
            rightClawRig.position = rightClawBone.TransformPoint(rightClawTipOffset);
            rightClawRig.rotation = rightClawBone.rotation;
        }
    }

    // =========================================================================
    // AUTO-ANIMATOR SYNC & MICRO CAMERA SHAKE
    // =========================================================================

    private bool EvaluateAttackSyncRules(out bool useLeft, out bool useRight)
    {
        useLeft = false;
        useRight = false;
        if (attackSyncRules == null || attackSyncRules.Count == 0) return false;

        for (int i = 0; i < attackSyncRules.Count; i++)
        {
            AttackClawSyncRule rule = attackSyncRules[i];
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

            float frac = info.normalizedTime - Mathf.Floor(info.normalizedTime);
            if (frac >= rule.startNormalizedTime && frac <= rule.stopNormalizedTime)
            {
                useLeft = rule.useLeftClaw;
                useRight = rule.useRightClaw;
                return true;
            }
        }

        return false;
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
    // INPUT & PARTICLE HELPERS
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
        if (kc == KeyCode.J) { key = Key.J; return true; }
        if (Enum.TryParse(kc.ToString(), true, out Key parsed)) { key = parsed; return true; }
        key = Key.None;
        return false;
    }
#endif

    private static void SetTrailsEmitting(TrailRenderer[] trails, bool emitting, bool clearFirst)
    {
        if (trails == null) return;
        for (int i = 0; i < trails.Length; i++)
        {
            if (trails[i] == null) continue;
            if (clearFirst) trails[i].Clear();
            trails[i].emitting = emitting;
        }
    }

    private static void PlayOneShot(ParticleSystem ps)
    {
        if (ps == null) return;
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        ps.Play(true);
    }

    private static void PlayEmitter(ParticleSystem ps)
    {
        if (ps != null && !ps.isEmitting) ps.Play(true);
    }

    private static void StopSoft(ParticleSystem ps)
    {
        if (ps != null && ps.isEmitting) ps.Stop(true, ParticleSystemStopBehavior.StopEmitting);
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

    private void ForceDisableAllTrailsAndParticles()
    {
        _inSwingWindow = false;
        SetTrailsEmitting(leftClawTrails, false, true);
        SetTrailsEmitting(rightClawTrails, false, true);
        if (leftLayer1Glint != null) leftLayer1Glint.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        if (rightLayer1Glint != null) rightLayer1Glint.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        if (leftLayer3AirStreaks != null) leftLayer3AirStreaks.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        if (rightLayer3AirStreaks != null) rightLayer3AirStreaks.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
    }

    // =========================================================================
    // PROCEDURAL 3D CURVED CRESCENT CLAW ARC MESH (36 SEGMENTS, VERTEX ALPHA FADE)
    // =========================================================================

    public static Mesh CreateCurvedClawArc3DMesh(string meshName = "Mesh_CurvedClawArc3D", int segments = 36, float arcAngleDeg = 155f)
    {
        float halfRad = arcAngleDeg * 0.5f * Mathf.Deg2Rad;
        const float outerR = 1.15f;
        const float innerR = 0.42f;

        Vector3[] verts = new Vector3[(segments + 1) * 2];
        Vector2[] uvs = new Vector2[verts.Length];
        Color[] colors = new Color[verts.Length];
        int[] tris = new int[segments * 6];

        for (int i = 0; i <= segments; i++)
        {
            float t = (float)i / segments;
            float ang = Mathf.Lerp(-halfRad, halfRad, t);
            float sinA = Mathf.Sin(ang);
            float cosA = Mathf.Cos(ang);

            float tipTaper = Mathf.Sin(t * Mathf.PI);
            float localInner = Mathf.Lerp(outerR * 0.97f, innerR, Mathf.Pow(tipTaper, 0.52f));
            float tipAlpha = Mathf.Pow(tipTaper, 0.65f);

            int v0 = i * 2;
            int v1 = v0 + 1;

            verts[v0] = new Vector3(sinA * localInner, 0f, cosA * localInner);
            verts[v1] = new Vector3(sinA * outerR, 0f, cosA * outerR);

            uvs[v0] = new Vector2(t, 0f);
            uvs[v1] = new Vector2(t, 1f);

            colors[v0] = new Color(1f, 1f, 1f, tipAlpha * 0.65f);
            colors[v1] = new Color(1f, 1f, 1f, tipAlpha);
        }

        int ti = 0;
        for (int i = 0; i < segments; i++)
        {
            int a = i * 2;
            int b = a + 1;
            int c = a + 2;
            int d = a + 3;
            tris[ti++] = a; tris[ti++] = b; tris[ti++] = c;
            tris[ti++] = b; tris[ti++] = d; tris[ti++] = c;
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
    // PROCEDURAL TEXTURES (AAA RAZOR ENERGY CLAW, 4-POINT STAR GLINT, SILKY TRAIL)
    // =========================================================================

    public static Texture2D GenerateTripleClawScratchTexture(int width = 512, int height = 256)
    {
        Texture2D tex = new Texture2D(width, height, TextureFormat.RGBA32, false);
        Color[] px = new Color[width * height];

        for (int y = 0; y < height; y++)
        {
            float v = (y + 0.5f) / height; // 0 = inner arc, 1 = outer razor edge
            for (int x = 0; x < width; x++)
            {
                float u = (x + 0.5f) / width; // 0..1 along arc length
                float endMask = SmoothStep(0f, 0.14f, u) * (1f - SmoothStep(0.80f, 1f, u));

                // 3 razor-sharp energy claw blades with white-hot core + glowing plasma aura
                float c1Core = Mathf.Exp(-Mathf.Pow((v - 0.86f) / 0.030f, 2f)) * 1.25f;
                float c1Aura = Mathf.Exp(-Mathf.Pow((v - 0.86f) / 0.095f, 2f)) * 0.55f;

                float c2Core = Mathf.Exp(-Mathf.Pow((v - 0.54f) / 0.028f, 2f)) * 1.10f;
                float c2Aura = Mathf.Exp(-Mathf.Pow((v - 0.54f) / 0.085f, 2f)) * 0.48f;

                float c3Core = Mathf.Exp(-Mathf.Pow((v - 0.24f) / 0.024f, 2f)) * 0.90f;
                float c3Aura = Mathf.Exp(-Mathf.Pow((v - 0.24f) / 0.072f, 2f)) * 0.38f;

                float plasmaNoise = Mathf.PerlinNoise(u * 14f + 2.3f, v * 8f + 1.1f) * 0.25f;
                float coreVal = Mathf.Clamp01((c1Core + c2Core + c3Core) * endMask);
                float totalAlpha = Mathf.Clamp01((c1Core + c1Aura + c2Core + c2Aura + c3Core + c3Aura + plasmaNoise * (c1Aura + c2Aura)) * endMask);

                // White-rose hot center transitioning to vibrant crimson-magenta aura
                Color col = Color.Lerp(new Color(1f, 0.14f, 0.36f), new Color(1f, 0.92f, 0.96f), Mathf.Clamp01(coreVal * 0.92f));
                px[y * width + x] = new Color(col.r, col.g, col.b, totalAlpha);
            }
        }

        tex.SetPixels(px);
        tex.Apply();
        return tex;
    }

    public static Texture2D GenerateStarGlintTexture(int size = 256)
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

                float mask = 1f - SmoothStep(0.75f, 1f, r);
                float core = Mathf.Exp(-r * r * 18f);
                float hSpike = Mathf.Exp(-Mathf.Abs(dy) * 22f) * Mathf.Exp(-Mathf.Abs(dx) * 1.6f);
                float vSpike = Mathf.Exp(-Mathf.Abs(dx) * 22f) * Mathf.Exp(-Mathf.Abs(dy) * 1.9f) * 0.85f;
                float val = Mathf.Clamp01((core + hSpike + vSpike) * mask);
                Color col = Color.Lerp(new Color(1f, 0.18f, 0.42f), Color.white, Mathf.Clamp01(core * 1.2f));
                px[y * size + x] = new Color(col.r, col.g, col.b, val);
            }
        }

        tex.SetPixels(px);
        tex.Apply();
        return tex;
    }

    public static Texture2D GenerateClawTrailGlowTexture(int size = 128)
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
                float core = Mathf.Exp(-r * r * 26f);
                float aura = Mathf.Exp(-r * r * 5.8f) * 0.82f;
                float alpha = Mathf.Clamp01((core + aura) * (1f - SmoothStep(0.78f, 1f, r)));
                px[y * size + x] = new Color(1f, 1f, 1f, alpha);
            }
        }

        tex.SetPixels(px);
        tex.Apply();
        return tex;
    }

    // =========================================================================
    // RUNTIME SELF-HEALING FALLBACKS (NO BLOOD, PURE RAZOR ENERGY)
    // =========================================================================

    private void EnsureClawRigsReady()
    {
        if (leftClawRig != null && rightClawRig != null &&
            leftClawTrails != null && leftClawTrails.Length == 3 &&
            rightClawTrails != null && rightClawTrails.Length == 3)
        {
            return;
        }

        if (_rtStarGlintTex == null) _rtStarGlintTex = GenerateStarGlintTexture(128);
        if (_rtTrailGlowTex == null) _rtTrailGlowTex = GenerateClawTrailGlowTexture(128);

        Material trailMat = CreateRuntimeParticleMat(true, new Color(1f * 4.8f, 0.22f * 4.8f, 0.42f * 4.8f, 1f), _rtTrailGlowTex);
        Material glintMat = CreateRuntimeParticleMat(true, new Color(1f * 4.8f, 0.25f * 4.8f, 0.45f * 4.8f, 1f), _rtStarGlintTex);
        Material streakMat = CreateRuntimeParticleMat(true, new Color(1f * 4.0f, 0.52f * 4.0f, 0.68f * 4.0f, 1f), _rtTrailGlowTex);

        Transform root = transform.Find("VFX_ClawScratchBlood_Root");
        if (root == null)
        {
            GameObject rGo = new GameObject("VFX_ClawScratchBlood_Root");
            rGo.transform.SetParent(transform, false);
            root = rGo.transform;
        }

        if (leftClawRig == null)
            BuildRuntimeHandRig(root, "LeftClawRig", trailMat, glintMat, streakMat, out leftClawRig, out leftLayer1Glint, out leftClawTrails, out leftLayer3AirStreaks);

        if (rightClawRig == null)
            BuildRuntimeHandRig(root, "RightClawRig", trailMat, glintMat, streakMat, out rightClawRig, out rightLayer1Glint, out rightClawTrails, out rightLayer3AirStreaks);
    }

    private static void BuildRuntimeHandRig(
        Transform root, string rigName, Material trailMat, Material glintMat, Material streakMat,
        out Transform rigTr, out ParticleSystem glintPs, out TrailRenderer[] trails, out ParticleSystem streaksPs)
    {
        GameObject rigGo = new GameObject(rigName);
        rigGo.transform.SetParent(root, false);
        rigTr = rigGo.transform;

        glintPs = CreateStoppedPS(rigTr, "L1_Anticipation_ClawCrimsonGlint");
        var m1 = glintPs.main;
        m1.duration = 0.26f; m1.loop = false; m1.playOnAwake = false;
        m1.startLifetime = 0.24f; m1.startSpeed = 0f; m1.startSize = 0.95f;
        m1.simulationSpace = ParticleSystemSimulationSpace.Local;
        var em1 = glintPs.emission; em1.rateOverTime = 0f; em1.SetBursts(new[] { new ParticleSystem.Burst(0f, 1) });
        var sh1 = glintPs.shape; sh1.enabled = false;
        glintPs.GetComponent<ParticleSystemRenderer>().material = glintMat;

        float[] offsets = { -0.14f, 0.0f, 0.14f };
        trails = new TrailRenderer[3];
        AnimationCurve wCurve = new AnimationCurve(
            new Keyframe(0f, 0.16f), new Keyframe(0.35f, 0.09f), new Keyframe(0.75f, 0.025f), new Keyframe(1f, 0f));
        Gradient tg = new Gradient();
        tg.SetKeys(
            new[]
            {
                new GradientColorKey(new Color(1f, 0.90f, 0.94f), 0f),
                new GradientColorKey(new Color(1f, 0.16f, 0.36f), 0.42f),
                new GradientColorKey(new Color(0.45f, 0.04f, 0.32f), 1f)
            },
            new[]
            {
                new GradientAlphaKey(1f, 0f),
                new GradientAlphaKey(0.78f, 0.50f),
                new GradientAlphaKey(0f, 1f)
            });

        for (int i = 0; i < 3; i++)
        {
            GameObject tGo = new GameObject($"ClawFingerTrail_{i + 1}");
            tGo.transform.SetParent(rigTr, false);
            tGo.transform.localPosition = new Vector3(offsets[i], 0f, 0f);
            TrailRenderer tr = tGo.AddComponent<TrailRenderer>();
            tr.time = 0.24f; tr.minVertexDistance = 0.025f;
            tr.numCornerVertices = 4; tr.numCapVertices = 4;
            tr.widthCurve = wCurve; tr.colorGradient = tg;
            tr.sharedMaterial = trailMat;
            tr.shadowCastingMode = ShadowCastingMode.Off; tr.receiveShadows = false;
            tr.emitting = false;
            trails[i] = tr;
        }

        streaksPs = CreateStoppedPS(rigTr, "L3_Secondary_AirTearWindStreaks");
        var m3 = streaksPs.main;
        m3.loop = true; m3.playOnAwake = false;
        m3.startLifetime = new ParticleSystem.MinMaxCurve(0.20f, 0.38f); m3.startSpeed = new ParticleSystem.MinMaxCurve(4.0f, 8.5f);
        m3.startSize = new ParticleSystem.MinMaxCurve(0.05f, 0.12f);
        m3.simulationSpace = ParticleSystemSimulationSpace.World;
        var em3 = streaksPs.emission; em3.rateOverTime = 60f;
        var sh3 = streaksPs.shape; sh3.enabled = true; sh3.shapeType = ParticleSystemShapeType.Sphere; sh3.radius = 0.22f;
        var ren3 = streaksPs.GetComponent<ParticleSystemRenderer>();
        ren3.renderMode = ParticleSystemRenderMode.Stretch; ren3.velocityScale = 0.05f; ren3.lengthScale = 4.2f; ren3.material = streakMat;
    }

    private GameObject CreateRuntimeAirScratchWaveFallback(Vector3 pos, Quaternion rot)
    {
        if (_rtClawArcMesh == null) _rtClawArcMesh = CreateCurvedClawArc3DMesh();
        if (_rtScratchTex == null) _rtScratchTex = GenerateTripleClawScratchTexture(512, 256);
        Material mat = CreateRuntimeParticleMat(true, new Color(1f * 4.8f, 0.28f * 4.8f, 0.45f * 4.8f, 1f), _rtScratchTex);

        GameObject root = new GameObject("VFX_AirScratch_WaveBurst_Fallback");
        root.transform.SetPositionAndRotation(pos, rot);
        ParticleSystem ps = CreateStoppedPS(root.transform, "L2B_Main_AirClawWave");
        var m = ps.main;
        m.duration = 0.32f; m.loop = false; m.playOnAwake = false;
        m.startLifetime = 0.28f; m.startSpeed = 4.2f; m.startSize = 2.15f;
        m.simulationSpace = ParticleSystemSimulationSpace.World;
        var em = ps.emission; em.rateOverTime = 0f; em.SetBursts(new[] { new ParticleSystem.Burst(0f, 1) });
        var sh = ps.shape; sh.enabled = false;
        var rotMod = ps.rotationOverLifetime; rotMod.enabled = true; rotMod.separateAxes = true; rotMod.y = -460f * Mathf.Deg2Rad;
        var ren = ps.GetComponent<ParticleSystemRenderer>();
        ren.renderMode = ParticleSystemRenderMode.Mesh;
        ren.mesh = _rtClawArcMesh;
        ren.alignment = ParticleSystemRenderSpace.Local;
        ren.material = mat;
        return root;
    }

    private GameObject CreateRuntimeCleanImpactFallback(Vector3 pos, Quaternion rot)
    {
        if (_rtStarGlintTex == null) _rtStarGlintTex = GenerateStarGlintTexture(128);
        if (_rtTrailGlowTex == null) _rtTrailGlowTex = GenerateClawTrailGlowTexture(128);
        Material flashMat = CreateRuntimeParticleMat(true, new Color(1f * 5.0f, 0.72f * 5.0f, 0.55f * 5.0f, 1f), _rtStarGlintTex);
        Material sparkMat = CreateRuntimeParticleMat(true, new Color(1f * 4.6f, 0.32f * 4.6f, 0.52f * 4.6f, 1f), _rtTrailGlowTex);

        GameObject root = new GameObject("VFX_ClawAirHit_SparkBurst_Fallback");
        root.transform.SetPositionAndRotation(pos, rot);

        ParticleSystem flash = CreateStoppedPS(root.transform, "L4A_Impact_RazorFlash");
        var mf = flash.main;
        mf.duration = 0.25f; mf.loop = false; mf.playOnAwake = false;
        mf.startLifetime = 0.22f; mf.startSpeed = 0f; mf.startSize = 2.0f;
        var emf = flash.emission; emf.rateOverTime = 0f; emf.SetBursts(new[] { new ParticleSystem.Burst(0f, 1) });
        flash.GetComponent<ParticleSystemRenderer>().material = flashMat;

        ParticleSystem sparks = CreateStoppedPS(root.transform, "L4B_Impact_CrimsonGoldSparks");
        var ms = sparks.main;
        ms.duration = 0.55f; ms.loop = false; ms.playOnAwake = false;
        ms.startLifetime = new ParticleSystem.MinMaxCurve(0.25f, 0.50f); ms.startSpeed = new ParticleSystem.MinMaxCurve(6.5f, 14f);
        ms.startSize = new ParticleSystem.MinMaxCurve(0.07f, 0.14f); ms.gravityModifier = 0.5f;
        var ems = sparks.emission; ems.rateOverTime = 0f; ems.SetBursts(new[] { new ParticleSystem.Burst(0f, 24) });
        var shs = sparks.shape; shs.enabled = true; shs.shapeType = ParticleSystemShapeType.Cone; shs.angle = 48f; shs.radius = 0.15f;
        var rens = sparks.GetComponent<ParticleSystemRenderer>();
        rens.renderMode = ParticleSystemRenderMode.Stretch; rens.velocityScale = 0.055f; rens.lengthScale = 4.2f; rens.material = sparkMat;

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
