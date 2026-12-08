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
/// AAA Boss VFX System for DragonSoulEater:
/// 3 Haunting Purple Soul Orbs Barrage (4 Layers — Eerie Spectral Violet)
/// - Keeps class name MMODragonCrystalWindBreathVFX so existing scene DragonSoulEater components upgrade seamlessly
/// - Auto-syncs with SouleaterCTRL ("Fireball Shoot", "Fly Fireball Shoot", "Flame Attack")
/// - Fires 3 weaving ghostly purple soul orbs from the dragon's mouth (LateUpdate bone-tracked)
/// - Press [T] to fire 3 purple soul orbs, [Q]/[E] to turn DragonSoulEater's head left/right
/// </summary>
public class MMODragonCrystalWindBreathVFX : MonoBehaviour
{
    [Serializable]
    public class BreathAnimSyncRule
    {
        [Tooltip("Animator State Name (e.g. 'Fireball Shoot', 'Fly Fireball Shoot', 'Flame Attack')")]
        public string animatorStateName = "Fireball Shoot";

        [Tooltip("Animator Layer Index (default 0 = Base Layer)")]
        public int layerIndex = 0;

        [Tooltip("Normalized time (0.0 - 1.0) to fire the 3 purple soul orbs")]
        [Range(0f, 1f)]
        public float triggerNormalizedTime = 0.38f;

        [NonSerialized] public int lastTriggeredLoop = -1;
        [NonSerialized] public bool wasInState = false;
    }

    [Header("1. DragonSoulEater Bone Tracking (LateUpdate)")]
    public Transform dragonHeadOrMouthBone;
    public Transform dragonUpperMouthBone;
    public Transform dragonLowerJawBone;
    public bool autoCalibrateBoneForwardAxis = true;
    public Vector3 mouthLocalPositionOffset = new Vector3(0f, -0.04f, 0.55f);
    public Vector3 mouthLocalRotationOffset = new Vector3(14f, 0f, 0f);
    public Transform mouthBreathOrigin;

    [Header("2. 3 Haunting Purple Soul Orb Prefabs (4 Layers)")]
    [Tooltip("Layer 1: Eerie purple spectral vortex flash in DragonSoulEater's mouth")]
    public GameObject soulChargeMouthPrefab;

    [Tooltip("Layers 2 & 3: Haunting purple soul orb projectile + ghostly trail + rising spirit wisps")]
    public GameObject soulOrbProjectilePrefab;

    [Tooltip("Layer 4: Spectral purple explosion + rising spirit sparks + dark necrotic fog")]
    public GameObject soulOrbImpactPrefab;

    [Header("3. 3-Orb Haunting Volley Settings")]
    [Tooltip("Number of eerie purple soul orbs per cast (default 3)")]
    public int orbCount = 3;

    [Tooltip("Horizontal fan spread angles in degrees for the 3 orbs (-7, 0, +7 so they land close together)")]
    public float fanSpreadAngle = 7f;

    [Tooltip("Stagger delay (seconds) between firing each orb for a creepy rhythmic release")]
    public float staggerBetweenOrbs = 0.12f;

    [Tooltip("Forward glide speed of each soul orb (eerie floating speed)")]
    public float orbSpeed = 13.0f;

    [Tooltip("Gentle downward gravity arc so the 3 orbs drop onto the ground close together")]
    public float orbGravity = 3.2f;

    [Tooltip("Ghostly sinusoidal weave amplitude (meters) as the orbs drift through the air")]
    public float ghostlyWeaveAmplitude = 0.36f;

    [Tooltip("Ghostly weave frequency (Hz)")]
    public float ghostlyWeaveFrequency = 3.2f;

    [Tooltip("Max distance before a soul orb detonates in mid-air")]
    public float orbMaxRange = 28f;

    [Tooltip("SphereCast collision radius for orb impact detection")]
    public float orbHitRadius = 0.45f;

    [Tooltip("Visual scale of each purple soul orb")]
    public float orbScale = 1.15f;

    public LayerMask impactLayerMask = ~(1 << 2);

    [Header("4. Auto-Animator Sync (Read-Only FBX Support)")]
    public Animator targetAnimator;
    public bool enableAutoAnimatorSync = true;
    public List<BreathAnimSyncRule> breathSyncRules = new List<BreathAnimSyncRule>
    {
        new BreathAnimSyncRule { animatorStateName = "Fireball Shoot", layerIndex = 0, triggerNormalizedTime = 0.38f },
        new BreathAnimSyncRule { animatorStateName = "Fly Fireball Shoot", layerIndex = 0, triggerNormalizedTime = 0.38f },
        new BreathAnimSyncRule { animatorStateName = "Flame Attack", layerIndex = 0, triggerNormalizedTime = 0.35f }
    };

    [Header("5. Test Controls & OnGUI HUD")]
    public bool enableTestHotkeys = false;
    public KeyCode fireOrbsKey = KeyCode.T;
    public KeyCode sweepHeadLeftKey = KeyCode.Q;
    public KeyCode sweepHeadRightKey = KeyCode.E;
    public float testHeadSweepMaxAngle = 55f;
    public float testHeadSweepSpeed = 95f;
    public bool showDebugHUD = true;

    [Header("6. Eerie Camera Shake On Impact")]
    public bool enableCameraShake = true;
    public float impactShakeDuration = 0.22f;
    public float impactShakeIntensity = 0.18f;
    public float impactShakeMaxDistance = 32f;

    // Runtime state
    private Collider[] _selfColliders;
    private float _currentTestHeadYaw;
    private Quaternion _calibratedBoneToForward = Quaternion.identity;
    private bool _isBoneCalibrated;
    private int _activeOrbs;
    private int _totalVolleysFired;
    private Coroutine _shakeCoroutine;
    private Vector3 _appliedShakeOffset = Vector3.zero;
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

    // =========================================================================
    // AUTO-BOOTSTRAP FOR DRAGONSOULEATER IN PLAY MODE
    // =========================================================================

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void RegisterSoulEaterAutoBootstrap()
    {
        SceneManager.sceneLoaded -= OnSceneLoadedAttachSoulEaterVFX;
        SceneManager.sceneLoaded += OnSceneLoadedAttachSoulEaterVFX;
        AttachToSoulEatersInActiveScene();
    }

    private static void OnSceneLoadedAttachSoulEaterVFX(Scene scene, LoadSceneMode mode)
    {
        AttachToSoulEatersInActiveScene();
    }

    private static void AttachToSoulEatersInActiveScene()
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

            bool hasSoulEaterBones = anim.transform.Find("Root_Pelvis") != null ||
                                     (FindChildRecursive(anim.transform, "UpperMouth") != null && FindChildRecursive(anim.transform, "JawTip") != null);

            if (!ctrlName.Contains("souleater") && !goName.Contains("souleater") && !hasSoulEaterBones) continue;

            if (anim.GetComponent<MMODragonCrystalWindBreathVFX>() == null)
            {
                anim.gameObject.AddComponent<MMODragonCrystalWindBreathVFX>();
                Debug.Log($"[DragonSoulEater] Auto-attached 3 Haunting Purple Soul Orbs VFX to '{anim.gameObject.name}'. Press T to fire, Q/E to aim head.");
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
        AutoDetectSoulEaterBones();
        CalibrateBoneForwardAxis();
        EnsureMouthPivot();
    }

    private void Update()
    {
        if (enableAutoAnimatorSync && targetAnimator != null)
        {
            UpdateAutoAnimatorSync();
        }

        if (enableTestHotkeys)
        {
            if (WasKeyPressedDown(fireOrbsKey))
            {
                FireThreeHauntingSoulOrbs();
            }

            float sweepDir = 0f;
            if (IsKeyHeld(sweepHeadLeftKey)) sweepDir -= 1f;
            if (IsKeyHeld(sweepHeadRightKey)) sweepDir += 1f;

            if (Mathf.Abs(sweepDir) > 0.01f)
            {
                _currentTestHeadYaw = Mathf.Clamp(
                    _currentTestHeadYaw + sweepDir * testHeadSweepSpeed * Time.deltaTime,
                    -testHeadSweepMaxAngle,
                    testHeadSweepMaxAngle);
            }
            else if (Mathf.Abs(_currentTestHeadYaw) > 0.05f)
            {
                _currentTestHeadYaw = Mathf.MoveTowards(_currentTestHeadYaw, 0f, testHeadSweepSpeed * 0.65f * Time.deltaTime);
            }
        }
    }

    private void LateUpdate()
    {
        if (enableTestHotkeys && Mathf.Abs(_currentTestHeadYaw) > 0.01f && dragonHeadOrMouthBone != null)
        {
            dragonHeadOrMouthBone.Rotate(Vector3.up, _currentTestHeadYaw, Space.World);
        }

        UpdateMouthPivotTransform();
    }

    private void OnDisable()
    {
        ResetCameraShakeOffset();
    }

#if UNITY_EDITOR
    private void OnGUI()
    {
        if (!showDebugHUD) return;

        Rect panelRect = new Rect(14f, 14f, 385f, 112f);
        GUI.color = new Color(0.07f, 0.02f, 0.12f, 0.82f);
        GUI.Box(panelRect, GUIContent.none);
        GUI.color = Color.white;

        GUILayout.BeginArea(new Rect(panelRect.x + 10f, panelRect.y + 8f, panelRect.width - 20f, panelRect.height - 16f));
        GUIStyle titleStyle = new GUIStyle(GUI.skin.label) { fontStyle = FontStyle.Bold };
        titleStyle.normal.textColor = new Color(0.76f, 0.44f, 1f);
        GUILayout.Label($"[DragonSoulEater] 3 Haunting Purple Soul Orbs VFX", titleStyle);

        string boneInfo = dragonHeadOrMouthBone != null ? dragonHeadOrMouthBone.name : "Root";
        GUILayout.Label($"ลูกแก้วกำลังลอย: {_activeOrbs} ลูก | ยิงไปแล้ว: {_totalVolleysFired} ชุด");
        GUILayout.Label($"กระดูกที่ล็อก: {boneInfo} | มุมหันหัว: {_currentTestHeadYaw:F0}°");
        GUILayout.Label($"ปุ่มทดสอบ: กด [{fireOrbsKey}] = ยิงลูกแก้ววิญญาณม่วง 3 ลูก | [{sweepHeadLeftKey}/{sweepHeadRightKey}] = หันหัว");
        GUILayout.EndArea();
    }
#endif

    // =========================================================================
    // PUBLIC API & ANIMATION EVENTS
    // =========================================================================

    public void AnimEvent_StartBreath() => FireThreeHauntingSoulOrbs();
    public void AnimEvent_StopBreath() { }
    public void AnimEvent_FireSoulOrbs() => FireThreeHauntingSoulOrbs();

    /// <summary>
    /// Fires 3 eerie weaving purple soul orbs in a haunting fan from DragonSoulEater's mouth.
    /// </summary>
    public void FireThreeHauntingSoulOrbs()
    {
        _totalVolleysFired++;
        StartCoroutine(CoFireThreeSoulOrbs());
    }

    private IEnumerator CoFireThreeSoulOrbs()
    {
        EnsureMouthPivot();
        UpdateMouthPivotTransform();

        // Layer 1: Eerie mouth spectral charge vortex
        GameObject charge = soulChargeMouthPrefab != null
            ? Instantiate(soulChargeMouthPrefab, mouthBreathOrigin)
            : CreateRuntimeMouthChargeFallback(mouthBreathOrigin);
        charge.transform.localPosition = Vector3.zero;
        charge.transform.localRotation = Quaternion.identity;
        Destroy(charge, 1.25f);

        int count = Mathf.Max(1, orbCount);
        for (int i = 0; i < count; i++)
        {
            UpdateMouthPivotTransform();

            float yawAngle = 0f;
            if (count == 3)
                yawAngle = (i == 0) ? 0f : (i == 1 ? -fanSpreadAngle : fanSpreadAngle);
            else if (count > 1)
                yawAngle = Mathf.Lerp(-fanSpreadAngle, fanSpreadAngle, (float)i / (count - 1));

            Vector3 spawnPos = mouthBreathOrigin.position;
            Quaternion spreadRot = Quaternion.AngleAxis(yawAngle, Vector3.up);
            Vector3 launchDir = (spreadRot * mouthBreathOrigin.forward).normalized;

            SpawnSingleSoulOrb(spawnPos, launchDir, i);

            if (i < count - 1 && staggerBetweenOrbs > 0f)
                yield return new WaitForSeconds(staggerBetweenOrbs);
        }
    }

    private void SpawnSingleSoulOrb(Vector3 spawnPos, Vector3 launchDir, int orbIndex)
    {
        Quaternion rot = launchDir.sqrMagnitude > 0.001f ? Quaternion.LookRotation(launchDir, Vector3.up) : Quaternion.identity;
        GameObject orbObj = soulOrbProjectilePrefab != null
            ? Instantiate(soulOrbProjectilePrefab, spawnPos, rot)
            : CreateRuntimeSoulOrbFallback(spawnPos, rot);

        orbObj.transform.localScale = Vector3.one * orbScale;
        _activeOrbs++;

        HauntingSoulOrbRunner runner = orbObj.AddComponent<HauntingSoulOrbRunner>();
        float phaseOffset = orbIndex * 2.1f;
        runner.Initialize(
            launchDir,
            orbSpeed,
            orbGravity,
            ghostlyWeaveAmplitude,
            ghostlyWeaveFrequency,
            phaseOffset,
            orbMaxRange,
            orbHitRadius,
            impactLayerMask,
            IsSelfCollider,
            (hitPos, hitNormal) => OnSoulOrbImpact(orbObj, hitPos, hitNormal));
    }

    private void OnSoulOrbImpact(GameObject orbObj, Vector3 hitPos, Vector3 hitNormal)
    {
        _activeOrbs = Mathf.Max(0, _activeOrbs - 1);

        if (orbObj != null)
        {
            TrailRenderer[] trails = orbObj.GetComponentsInChildren<TrailRenderer>(true);
            for (int i = 0; i < trails.Length; i++)
            {
                TrailRenderer tr = trails[i];
                if (tr == null) continue;
                tr.emitting = false;
                tr.transform.SetParent(null, true);
                tr.autodestruct = true;
                Destroy(tr.gameObject, tr.time + 0.6f);
            }

            ParticleSystem[] psList = orbObj.GetComponentsInChildren<ParticleSystem>(true);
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

            Destroy(orbObj);
        }

        Quaternion rot = Quaternion.FromToRotation(Vector3.up, hitNormal);
        GameObject impact = soulOrbImpactPrefab != null
            ? Instantiate(soulOrbImpactPrefab, hitPos, rot)
            : CreateRuntimeSoulImpactFallback(hitPos, rot);

        ParticleSystem[] expPs = impact.GetComponentsInChildren<ParticleSystem>(true);
        for (int i = 0; i < expPs.Length; i++)
        {
            if (expPs[i] != null) expPs[i].Play(true);
        }

        Destroy(impact, 3.6f);

        if (enableCameraShake)
            TriggerMicroCameraShake(hitPos);
    }

    // =========================================================================
    // BONE TRACKING & ANIMATOR SYNC
    // =========================================================================

    public static Transform AutoFindSoulEaterHeadOrJawBone(Transform root)
    {
        if (root == null) return null;
        Transform[] all = root.GetComponentsInChildren<Transform>(true);
        Transform foundRigHead = null, foundHead = null, foundRigJaw = null, foundJaw = null;

        for (int i = 0; i < all.Length; i++)
        {
            Transform t = all[i];
            if (t == root || t.name.StartsWith("Pivot_")) continue;
            string lower = t.name.ToLowerInvariant();
            if (foundRigHead == null && lower.Contains("righead")) foundRigHead = t;
            else if (foundHead == null && (lower == "head" || (lower.Contains("head") && !lower.Contains("end")))) foundHead = t;
            else if (foundRigJaw == null && lower.Contains("rigjaw")) foundRigJaw = t;
            else if (foundJaw == null && (lower == "jaw" || lower == "jaw01")) foundJaw = t;
        }

        return foundRigHead ?? foundHead ?? foundRigJaw ?? foundJaw ?? root;
    }

    private void AutoDetectSoulEaterBones()
    {
        if (dragonHeadOrMouthBone == null)
            dragonHeadOrMouthBone = AutoFindSoulEaterHeadOrJawBone(transform);

        Transform[] all = transform.GetComponentsInChildren<Transform>(true);
        for (int i = 0; i < all.Length; i++)
        {
            Transform t = all[i];
            if (t == transform || t.name.StartsWith("Pivot_")) continue;
            string lower = t.name.ToLowerInvariant();
            if (dragonUpperMouthBone == null && (lower.Contains("uppermouth") || lower.Contains("snout")))
                dragonUpperMouthBone = t;
            if (dragonLowerJawBone == null && (lower == "jaw" || lower == "jaw01" || lower.Contains("rigjaw")))
                dragonLowerJawBone = t;
        }
    }

    private void CalibrateBoneForwardAxis()
    {
        if (!autoCalibrateBoneForwardAxis || dragonHeadOrMouthBone == null)
        {
            _calibratedBoneToForward = Quaternion.identity;
            _isBoneCalibrated = true;
            return;
        }

        Vector3 desiredForward = transform.forward;
        if (dragonUpperMouthBone != null && dragonHeadOrMouthBone != dragonUpperMouthBone)
        {
            Vector3 headToMouth = dragonUpperMouthBone.position - dragonHeadOrMouthBone.position;
            if (headToMouth.sqrMagnitude > 0.0025f)
                desiredForward = headToMouth.normalized;
        }
        if (desiredForward.sqrMagnitude < 0.0001f) desiredForward = Vector3.forward;

        Quaternion desiredWorldRot = Quaternion.LookRotation(desiredForward, Vector3.up);
        _calibratedBoneToForward = Quaternion.Inverse(dragonHeadOrMouthBone.rotation) * desiredWorldRot;
        _isBoneCalibrated = true;
    }

    private void UpdateMouthPivotTransform()
    {
        EnsureMouthPivot();
        if (!_isBoneCalibrated) CalibrateBoneForwardAxis();

        if (dragonHeadOrMouthBone != null)
        {
            Quaternion alignedRot = dragonHeadOrMouthBone.rotation * _calibratedBoneToForward * Quaternion.Euler(mouthLocalRotationOffset);
            Vector3 anchor = (dragonUpperMouthBone != null && dragonLowerJawBone != null)
                ? (dragonUpperMouthBone.position + dragonLowerJawBone.position) * 0.5f
                : (dragonUpperMouthBone != null ? dragonUpperMouthBone.position : dragonHeadOrMouthBone.position);

            mouthBreathOrigin.position = anchor + alignedRot * mouthLocalPositionOffset;
            mouthBreathOrigin.rotation = alignedRot;
            mouthBreathOrigin.localScale = Vector3.one;
        }
        else
        {
            Quaternion rot = transform.rotation * Quaternion.Euler(mouthLocalRotationOffset);
            if (Mathf.Abs(_currentTestHeadYaw) > 0.01f)
                rot = Quaternion.AngleAxis(_currentTestHeadYaw, Vector3.up) * rot;
            mouthBreathOrigin.position = transform.position + transform.up * 2.1f + rot * (mouthLocalPositionOffset + Vector3.forward * 1.4f);
            mouthBreathOrigin.rotation = rot;
            mouthBreathOrigin.localScale = Vector3.one;
        }
    }

    private void EnsureMouthPivot()
    {
        if (mouthBreathOrigin != null) return;
        Transform existing = transform.Find("Pivot_DragonMouthOrigin");
        if (existing != null)
        {
            mouthBreathOrigin = existing;
            return;
        }
        GameObject go = new GameObject("Pivot_DragonMouthOrigin");
        go.transform.SetParent(transform, false);
        mouthBreathOrigin = go.transform;
    }

    private void UpdateAutoAnimatorSync()
    {
        if (breathSyncRules == null || breathSyncRules.Count == 0) return;
        if (IsOwnerNpcDisengaged())
        {
            for (int i = 0; i < breathSyncRules.Count; i++)
            {
                if (breathSyncRules[i] == null) continue;
                breathSyncRules[i].wasInState = false;
                breathSyncRules[i].lastTriggeredLoop = -1;
            }
            return;
        }

        for (int i = 0; i < breathSyncRules.Count; i++)
        {
            BreathAnimSyncRule rule = breathSyncRules[i];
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
                FireThreeHauntingSoulOrbs();
            }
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
    // CAMERA SHAKE & DUAL INPUT
    // =========================================================================

    private void TriggerMicroCameraShake(Vector3 impactPos)
    {
        Camera cam = Camera.main;
        if (cam == null) return;
        float dist = Vector3.Distance(cam.transform.position, impactPos);
        if (dist > impactShakeMaxDistance) return;
        float strength = impactShakeIntensity * Mathf.Clamp01(1f - dist / Mathf.Max(0.01f, impactShakeMaxDistance));
        if (strength <= 0.001f) return;

        if (_shakeCoroutine != null) { StopCoroutine(_shakeCoroutine); ResetCameraShakeOffset(); }
        _shakeCoroutine = StartCoroutine(CoMicroShake(cam, impactShakeDuration, strength));
    }

    private IEnumerator CoMicroShake(Camera cam, float duration, float strength)
    {
        float t = 0f;
        while (t < duration && cam != null)
        {
            cam.transform.localPosition -= _appliedShakeOffset;
            float decay = 1f - (t / duration);
            Vector3 off = UnityEngine.Random.insideUnitSphere * (strength * decay * decay);
            off.z *= 0.3f;
            _appliedShakeOffset = off;
            cam.transform.localPosition += _appliedShakeOffset;
            t += Time.deltaTime;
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

    private static bool IsKeyHeld(KeyCode kc)
    {
        bool held = false;
#if ENABLE_INPUT_SYSTEM
        Keyboard kb = Keyboard.current;
        if (kb != null && TryConvertKey(kc, out Key key) && kb[key].isPressed) held = true;
#endif
#if ENABLE_LEGACY_INPUT_MANAGER
        if (!held && Input.GetKey(kc)) held = true;
#endif
        return held;
    }

#if ENABLE_INPUT_SYSTEM
    private static bool TryConvertKey(KeyCode kc, out Key key)
    {
        if (kc == KeyCode.T) { key = Key.T; return true; }
        if (kc == KeyCode.Q) { key = Key.Q; return true; }
        if (kc == KeyCode.E) { key = Key.E; return true; }
        if (Enum.TryParse(kc.ToString(), true, out Key parsed)) { key = parsed; return true; }
        key = Key.None;
        return false;
    }
#endif

    // =========================================================================
    // RUNTIME PROCEDURAL FALLBACKS (HAUNTING PURPLE SOUL ORBS)
    // =========================================================================

    private static Texture2D _rtWispTex;
    private static Texture2D _rtSoulFlameTex;
    private static Texture2D _rtRingTex;

    private static Texture2D GetRuntimeWispTexture()
    {
        if (_rtWispTex != null) return _rtWispTex;
        const int sz = 128;
        _rtWispTex = new Texture2D(sz, sz, TextureFormat.RGBA32, false);
        Color[] px = new Color[sz * sz];
        for (int y = 0; y < sz; y++)
        {
            float dy = ((y + 0.5f) / sz - 0.5f) * 2f;
            for (int x = 0; x < sz; x++)
            {
                float dx = ((x + 0.5f) / sz - 0.5f) * 2f;
                float r = Mathf.Sqrt(dx * dx + dy * dy);
                float mask = Mathf.Pow(Mathf.Clamp01(1f - r), 2.1f);
                float n = 0.65f + 0.35f * Mathf.PerlinNoise(x * 0.06f + 3f, y * 0.06f + 7f);
                px[y * sz + x] = new Color(0.95f, 0.88f, 1f, Mathf.Clamp01(mask * n));
            }
        }
        _rtWispTex.SetPixels(px);
        _rtWispTex.Apply();
        return _rtWispTex;
    }

    private static Texture2D GetRuntimeSoulFlameTexture()
    {
        if (_rtSoulFlameTex != null) return _rtSoulFlameTex;
        const int sz = 128;
        _rtSoulFlameTex = new Texture2D(sz, sz, TextureFormat.RGBA32, false);
        Color[] px = new Color[sz * sz];
        for (int y = 0; y < sz; y++)
        {
            float v = (y + 0.5f) / sz; // 0 bottom, 1 top tip
            for (int x = 0; x < sz; x++)
            {
                float u = (x + 0.5f) / sz;
                float sway = 0.09f * Mathf.Sin(v * 7.5f) * v;
                float dx = Mathf.Abs((u - 0.5f) + sway) * 2f;
                float width = Mathf.Lerp(0.62f, 0.06f, Mathf.Pow(v, 0.72f)) * Mathf.SmoothStep(0f, 0.18f, v);
                float body = Mathf.Clamp01(1f - dx / Mathf.Max(0.02f, width));
                float n = Mathf.PerlinNoise(u * 5.5f + 1.3f, v * 5.5f + 4.2f);
                float alpha = Mathf.Clamp01(Mathf.Pow(body, 1.45f) * (0.55f + 0.75f * n) * (1f - v * 0.65f));
                px[y * sz + x] = new Color(0.96f, 0.90f, 1f, alpha);
            }
        }
        _rtSoulFlameTex.SetPixels(px);
        _rtSoulFlameTex.Apply();
        return _rtSoulFlameTex;
    }

    private static Texture2D GetRuntimeRingTexture()
    {
        if (_rtRingTex != null) return _rtRingTex;
        const int sz = 128;
        _rtRingTex = new Texture2D(sz, sz, TextureFormat.RGBA32, false);
        Color[] px = new Color[sz * sz];
        for (int y = 0; y < sz; y++)
        {
            float dy = ((y + 0.5f) / sz - 0.5f) * 2f;
            for (int x = 0; x < sz; x++)
            {
                float dx = ((x + 0.5f) / sz - 0.5f) * 2f;
                float r = Mathf.Sqrt(dx * dx + dy * dy);
                float ang = Mathf.Atan2(dy, dx);
                float waveR = 0.72f + 0.06f * Mathf.Sin(ang * 5f);
                float ring = Mathf.Pow(Mathf.Clamp01(1f - Mathf.Abs(r - waveR) / 0.14f), 1.85f);
                px[y * sz + x] = new Color(0.95f, 0.85f, 1f, ring * (r <= 1f ? 1f : 0f));
            }
        }
        _rtRingTex.SetPixels(px);
        _rtRingTex.Apply();
        return _rtRingTex;
    }

    private GameObject CreateRuntimeMouthChargeFallback(Transform parent)
    {
        GameObject root = new GameObject("VFX_SoulMouthCharge_Fallback");
        root.transform.SetParent(parent, false);
        ParticleSystem ps = root.AddComponent<ParticleSystem>();
        var m = ps.main;
        m.loop = false; m.startLifetime = 0.45f; m.startSpeed = 0f; m.startSize = 2.0f;
        m.startColor = new Color(0.65f * 4.0f, 0.16f * 4.0f, 1f * 4.0f, 1f);
        m.simulationSpace = ParticleSystemSimulationSpace.Local;
        var em = ps.emission; em.rateOverTime = 0f; em.SetBursts(new[] { new ParticleSystem.Burst(0f, 2) });
        var sh = ps.shape; sh.enabled = false;
        var rot = ps.rotationOverLifetime; rot.enabled = true; rot.z = 280f * Mathf.Deg2Rad;
        ps.GetComponent<ParticleSystemRenderer>().material = CreateRuntimeParticleMaterial(true, Color.white, GetRuntimeRingTexture());
        return root;
    }

    private GameObject CreateRuntimeSoulOrbFallback(Vector3 pos, Quaternion rot)
    {
        GameObject root = new GameObject("VFX_HauntingSoulOrb_Fallback");
        root.transform.SetPositionAndRotation(pos, rot);

        Material addWispMat = CreateRuntimeParticleMaterial(true, Color.white, GetRuntimeWispTexture());
        Material addFlameMat = CreateRuntimeParticleMaterial(true, Color.white, GetRuntimeSoulFlameTexture());
        Material addRingMat = CreateRuntimeParticleMaterial(true, Color.white, GetRuntimeRingTexture());
        Material darkMistMat = CreateRuntimeParticleMaterial(false, new Color(0.10f, 0.01f, 0.20f, 0.90f), GetRuntimeWispTexture());

        // CRITICAL FIX: Disable & destroy primitive Collider immediately so SphereCast NEVER hits self on Frame 1!
        GameObject core = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        core.name = "L2A_Main_DarkSoulOrbCore";
        Collider primCol = core.GetComponent<Collider>();
        if (primCol != null) { primCol.enabled = false; Destroy(primCol); }
        core.transform.SetParent(root.transform, false);
        core.transform.localScale = Vector3.one * 0.56f;
        Shader lit = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
        Material coreMat = new Material(lit);
        if (coreMat.HasProperty("_BaseColor")) coreMat.SetColor("_BaseColor", new Color(0.08f, 0.01f, 0.16f, 1f));
        if (coreMat.HasProperty("_Smoothness")) coreMat.SetFloat("_Smoothness", 0.95f);
        if (coreMat.HasProperty("_EmissionColor"))
        {
            coreMat.EnableKeyword("_EMISSION");
            coreMat.SetColor("_EmissionColor", new Color(0.70f * 3.8f, 0.18f * 3.8f, 1f * 3.8f));
        }
        core.GetComponent<MeshRenderer>().sharedMaterial = coreMat;

        // Real Dynamic Violet Point Light on each Soul Orb for eerie illumination
        Light orbLight = root.AddComponent<Light>();
        orbLight.type = LightType.Point;
        orbLight.color = new Color(0.68f, 0.22f, 1f);
        orbLight.intensity = 4.5f;
        orbLight.range = 7.5f;

        // L2B: Blazing Spectral Lavender-Violet Halo & Spinning Eclipse Ring
        GameObject halo = new GameObject("L2B_Main_GhostlyEclipseRing");
        halo.transform.SetParent(root.transform, false);
        ParticleSystem psHalo = halo.AddComponent<ParticleSystem>();
        var mh = psHalo.main;
        mh.loop = true; mh.startLifetime = 0.35f; mh.startSpeed = 0f;
        mh.startSize = new ParticleSystem.MinMaxCurve(1.15f, 1.55f);
        mh.startColor = new Color(0.72f * 4.0f, 0.28f * 4.0f, 1f * 4.0f, 1f);
        mh.simulationSpace = ParticleSystemSimulationSpace.Local;
        var emh = psHalo.emission; emh.rateOverTime = 14f;
        var shh = psHalo.shape; shh.enabled = false;
        var roth = psHalo.rotationOverLifetime; roth.enabled = true; roth.z = 260f * Mathf.Deg2Rad;
        psHalo.GetComponent<ParticleSystemRenderer>().material = addRingMat;

        // L2C: Swirling Ghost-Flame Tongues licking off the soul orb
        GameObject soulFlames = new GameObject("L2C_Main_SoulFireTongues");
        soulFlames.transform.SetParent(root.transform, false);
        ParticleSystem psSF = soulFlames.AddComponent<ParticleSystem>();
        var msf = psSF.main;
        msf.loop = true; msf.startLifetime = new ParticleSystem.MinMaxCurve(0.28f, 0.52f);
        msf.startSpeed = new ParticleSystem.MinMaxCurve(0.8f, 2.4f);
        msf.startSize = new ParticleSystem.MinMaxCurve(0.75f, 1.45f);
        msf.gravityModifier = -0.35f;
        msf.startColor = new ParticleSystem.MinMaxGradient(
            new Color(0.85f * 3.8f, 0.55f * 3.8f, 1f * 3.8f, 1f),
            new Color(0.50f * 3.8f, 0.06f * 3.8f, 1f * 3.8f, 1f));
        msf.simulationSpace = ParticleSystemSimulationSpace.World;
        var emsf = psSF.emission; emsf.rateOverTime = 55f;
        var shsf = psSF.shape; shsf.shapeType = ParticleSystemShapeType.Sphere; shsf.radius = 0.28f;
        var nsf = psSF.noise; nsf.enabled = true; nsf.strength = 1.25f; nsf.frequency = 2.0f;
        var colsf = psSF.colorOverLifetime; colsf.enabled = true;
        Gradient gsf = new Gradient();
        gsf.SetKeys(
            new[] { new GradientColorKey(new Color(0.92f, 0.72f, 1f), 0f), new GradientColorKey(new Color(0.55f, 0.08f, 1f), 0.5f), new GradientColorKey(new Color(0.18f, 0.01f, 0.40f), 1f) },
            new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(0.95f, 0.18f), new GradientAlphaKey(0f, 1f) });
        colsf.color = new ParticleSystem.MinMaxGradient(gsf);
        psSF.GetComponent<ParticleSystemRenderer>().material = addFlameMat;

        // L3A: Smooth Tapered Spectral Ribbon Trail
        GameObject trailObj = new GameObject("L3A_Secondary_SpectralSoulTrail");
        trailObj.transform.SetParent(root.transform, false);
        TrailRenderer tr = trailObj.AddComponent<TrailRenderer>();
        tr.time = 0.60f;
        tr.minVertexDistance = 0.10f;
        tr.widthCurve = new AnimationCurve(new Keyframe(0f, 0.90f), new Keyframe(0.4f, 0.45f), new Keyframe(1f, 0f));
        Gradient tg = new Gradient();
        tg.SetKeys(
            new[] { new GradientColorKey(new Color(0.92f, 0.75f, 1f), 0f), new GradientColorKey(new Color(0.54f, 0.08f, 1f), 0.42f), new GradientColorKey(new Color(0.12f, 0.01f, 0.28f), 1f) },
            new[] { new GradientAlphaKey(0.95f, 0f), new GradientAlphaKey(0.60f, 0.45f), new GradientAlphaKey(0f, 1f) });
        tr.colorGradient = tg;
        tr.material = addWispMat;

        // L3B: Dark Abyssal Soul Shadow Mist (high contrast behind the bright violet flames!)
        GameObject dark = new GameObject("L3C_Secondary_DarkNecroticMist");
        dark.transform.SetParent(root.transform, false);
        ParticleSystem psD = dark.AddComponent<ParticleSystem>();
        var md = psD.main;
        md.loop = true; md.startLifetime = new ParticleSystem.MinMaxCurve(0.55f, 1.0f);
        md.startSpeed = 0.5f; md.startSize = new ParticleSystem.MinMaxCurve(0.95f, 1.65f);
        md.gravityModifier = -0.15f;
        md.simulationSpace = ParticleSystemSimulationSpace.World;
        var emd = psD.emission; emd.rateOverTime = 28f;
        psD.GetComponent<ParticleSystemRenderer>().material = darkMistMat;

        return root;
    }

    private GameObject CreateRuntimeSoulImpactFallback(Vector3 pos, Quaternion rot)
    {
        GameObject root = new GameObject("VFX_SoulOrbImpact_Fallback");
        root.transform.SetPositionAndRotation(pos, rot);
        Material addFlameMat = CreateRuntimeParticleMaterial(true, Color.white, GetRuntimeSoulFlameTexture());
        Material addRingMat = CreateRuntimeParticleMaterial(true, Color.white, GetRuntimeRingTexture());
        Material darkMistMat = CreateRuntimeParticleMaterial(false, new Color(0.12f, 0.02f, 0.24f, 0.88f), GetRuntimeWispTexture());

        // Expanding Spectral Shockwave Ring
        GameObject ring = new GameObject("L4A_Impact_SpectralRing");
        ring.transform.SetParent(root.transform, false);
        ParticleSystem psR = ring.AddComponent<ParticleSystem>();
        var mr = psR.main;
        mr.loop = false; mr.startLifetime = 0.45f; mr.startSpeed = 0f; mr.startSize = 4.4f;
        mr.startColor = new Color(0.68f * 4.0f, 0.20f * 4.0f, 1f * 4.0f, 1f);
        var emr = psR.emission; emr.rateOverTime = 0f; emr.SetBursts(new[] { new ParticleSystem.Burst(0f, 1) });
        var shr = psR.shape; shr.enabled = false;
        var szr = psR.sizeOverLifetime; szr.enabled = true;
        szr.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 0.2f), new Keyframe(0.45f, 1.05f), new Keyframe(1f, 1.55f)));
        var renR = psR.GetComponent<ParticleSystemRenderer>();
        renR.renderMode = ParticleSystemRenderMode.HorizontalBillboard;
        renR.material = addRingMat;

        // Rising Haunted Soul Flames (28 spirits curling upward!)
        GameObject burst = new GameObject("L4B_Impact_SoulSpiritBurst");
        burst.transform.SetParent(root.transform, false);
        ParticleSystem psB = burst.AddComponent<ParticleSystem>();
        var mb = psB.main;
        mb.loop = false; mb.startLifetime = new ParticleSystem.MinMaxCurve(0.8f, 1.55f);
        mb.startSpeed = new ParticleSystem.MinMaxCurve(2.5f, 7.0f);
        mb.startSize = new ParticleSystem.MinMaxCurve(0.55f, 1.45f);
        mb.gravityModifier = -0.42f;
        mb.startColor = new Color(0.72f * 4.0f, 0.22f * 4.0f, 1f * 4.0f, 1f);
        var emb = psB.emission; emb.rateOverTime = 0f; emb.SetBursts(new[] { new ParticleSystem.Burst(0f, 28) });
        var shb = psB.shape; shb.shapeType = ParticleSystemShapeType.Sphere; shb.radius = 0.65f;
        var nb = psB.noise; nb.enabled = true; nb.strength = 1.75f;
        psB.GetComponent<ParticleSystemRenderer>().material = addFlameMat;

        // Lingering Dark Purple Necrotic Fog
        GameObject fog = new GameObject("L4C_Residual_HauntingPurpleFog");
        fog.transform.SetParent(root.transform, false);
        ParticleSystem psF = fog.AddComponent<ParticleSystem>();
        var mf = psF.main;
        mf.loop = false; mf.startLifetime = new ParticleSystem.MinMaxCurve(1.4f, 2.3f);
        mf.startSpeed = new ParticleSystem.MinMaxCurve(0.8f, 2.4f);
        mf.startSize = new ParticleSystem.MinMaxCurve(1.8f, 3.4f);
        mf.gravityModifier = -0.18f;
        var emf = psF.emission; emf.rateOverTime = 0f; emf.SetBursts(new[] { new ParticleSystem.Burst(0f, 14) });
        psF.GetComponent<ParticleSystemRenderer>().material = darkMistMat;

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

/// <summary>
/// Moves each haunting purple soul orb forward with an eerie ghostly sinusoidal weave
/// and detects ground/wall/target impacts via SphereCast.
/// </summary>
public class HauntingSoulOrbRunner : MonoBehaviour
{
    private Vector3 _forward;
    private Vector3 _right;
    private Vector3 _up;
    private Vector3 _basePos;
    private Vector3 _velocity;
    private float _gravity;
    private float _speed;
    private float _weaveAmp;
    private float _weaveFreq;
    private float _phase;
    private float _maxRange;
    private float _hitRadius;
    private LayerMask _hitMask;
    private Func<Collider, bool> _isSelf;
    private Action<Vector3, Vector3> _onImpact;

    private float _traveled;
    private float _elapsed;
    private bool _impacted;

    public void Initialize(
        Vector3 launchDir,
        float speed,
        float gravity,
        float weaveAmplitude,
        float weaveFrequency,
        float phaseOffset,
        float maxRange,
        float hitRadius,
        LayerMask hitMask,
        Func<Collider, bool> isSelfCheck,
        Action<Vector3, Vector3> onImpact)
    {
        _forward = launchDir.normalized;
        _right = Vector3.Cross(Vector3.up, _forward).normalized;
        if (_right.sqrMagnitude < 0.001f) _right = Vector3.right;
        _up = Vector3.Cross(_forward, _right).normalized;

        _basePos = transform.position;
        _speed = Mathf.Max(1f, speed);
        _velocity = _forward * _speed;
        _gravity = Mathf.Max(0f, gravity);
        _weaveAmp = weaveAmplitude;
        _weaveFreq = weaveFrequency;
        _phase = phaseOffset;
        _maxRange = Mathf.Max(2f, maxRange);
        _hitRadius = Mathf.Max(0.1f, hitRadius);
        _hitMask = hitMask;
        _isSelf = isSelfCheck;
        _onImpact = onImpact;
    }

    private static readonly RaycastHit[] s_sphereCastBuffer = new RaycastHit[16];

    private void Update()
    {
        if (_impacted) return;

        float dt = Time.deltaTime;
        _elapsed += dt;
        _velocity += Vector3.down * (_gravity * dt);
        Vector3 moveStep = _velocity * dt;
        _traveled += moveStep.magnitude;
        _basePos += moveStep;

        // Eerie floating ghostly weave (ramps in smoothly from 0 so orb exits cleanly from mouth)
        float ramp = Mathf.Clamp01(_elapsed * 2.5f);
        float swayX = Mathf.Sin(_elapsed * _weaveFreq * Mathf.PI * 2f + _phase) * _weaveAmp * ramp;
        float swayY = Mathf.Cos(_elapsed * (_weaveFreq * 0.72f) * Mathf.PI * 2f + _phase) * (_weaveAmp * 0.55f) * ramp;

        Vector3 nextPos = _basePos + _right * swayX + _up * swayY;
        Vector3 delta = nextPos - transform.position;
        float dist = delta.magnitude;

        if (dist > 0.0001f)
        {
            int hitCount = Physics.SphereCastNonAlloc(transform.position, _hitRadius, delta / dist, s_sphereCastBuffer, dist, _hitMask, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < hitCount; i++)
            {
                if (s_sphereCastBuffer[i].collider == null) continue;
                if (s_sphereCastBuffer[i].collider.transform.IsChildOf(transform)) continue;
                if (_isSelf != null && _isSelf(s_sphereCastBuffer[i].collider)) continue;

                _impacted = true;
                transform.position = s_sphereCastBuffer[i].point;
                _onImpact?.Invoke(s_sphereCastBuffer[i].point, s_sphereCastBuffer[i].normal);
                return;
            }
        }

        transform.position = nextPos;
        transform.Rotate(new Vector3(0.4f, 1f, 0.3f), 180f * dt, Space.Self);

        if (_traveled >= _maxRange)
        {
            _impacted = true;
            _onImpact?.Invoke(transform.position, Vector3.up);
        }
    }
}
