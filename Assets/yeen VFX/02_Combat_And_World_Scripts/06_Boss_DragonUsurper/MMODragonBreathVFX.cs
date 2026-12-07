using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

/// <summary>
/// AAA Boss VFX System 2: Head-Tracked Torrential Dragon Breath (4 Layers)
/// Fixed for Dragon Usurper Red (FourEvilDragonsPBR) in Unity 6 (URP):
/// - Handles 0.01 Maya/3dsMax bone scale cleanly in world meters
/// - Auto-calibrates bone local forward axis so flames ALWAYS fire straight out of the mouth
/// - Tracks Head bone (for clean Q/E head sweep) while anchoring exact mouth position between UpperMouth01 &amp; Jaw01
/// - Auto-attaches in Play Mode if Dragon Usurper is in the scene without manual setup
/// </summary>
public class MMODragonBreathVFX : MonoBehaviour
{
    [Serializable]
    public class AutoAnimSyncRule
    {
        [Tooltip("Animator State Name for breath attack (e.g. 'Flame Attack', 'Fly Flame Attack', 'Fire Breath')")]
        public string stateName = "Flame Attack";

        [Tooltip("Animator Layer Index (default 0 = Base Layer)")]
        public int layerIndex = 0;

        [Tooltip("Normalized time (0.0 - 1.0) to START breathing fire")]
        [Range(0f, 1f)]
        public float startNormalizedTime = 0.20f;

        [Tooltip("Normalized time (0.0 - 1.0) to STOP breathing fire")]
        [Range(0f, 1f)]
        public float stopNormalizedTime = 0.85f;

        [NonSerialized] public bool isRuleActive = false;
    }

    [Header("1. Dragon Bone Tracking (LateUpdate)")]
    [Tooltip("Primary Dragon Head bone (auto-detected under Root/Armature; rotated by Q/E test keys)")]
    public Transform dragonHeadOrMouthBone;

    [Tooltip("Optional upper mouth / snout bone used to compute exact mouth opening position")]
    public Transform dragonUpperMouthBone;

    [Tooltip("Optional lower jaw bone used to compute exact mouth opening position")]
    public Transform dragonLowerJawBone;

    [Tooltip("Auto-calibrate bone forward axis at Awake so flames always shoot forward out of the mouth")]
    public bool autoCalibrateBoneForwardAxis = true;

    [Tooltip("World-meter position offset along the calibrated mouth forward/up/right axes")]
    public Vector3 mouthLocalPositionOffset = new Vector3(0f, -0.05f, 0.45f);

    [Tooltip("Extra Euler rotation offset (e.g. X=12 to aim slightly down toward the ground)")]
    public Vector3 mouthLocalRotationOffset = new Vector3(12f, 0f, 0f);

    [Tooltip("Runtime pivot updated every LateUpdate() to match bone + offset")]
    public Transform pivotDragonMouthOrigin;

    [Header("2. VFX Prefabs (4 Layers)")]
    [Tooltip("Layers 1-3: Throat Charge + Mouth-Locked Core + Flame Cone + Fire Streaks + Pressure Rings")]
    public GameObject breathMouthStreamPrefab;

    [Tooltip("Layer 4: Dynamic Sweeping Ground Scorch Fire + Thick Rising Black Smoke")]
    public GameObject breathGroundImpactPrefab;

    [Tooltip("Runtime pivot moved dynamically to the SphereCast hit point on ground/walls")]
    public Transform pivotDragonBreathImpact;

    [Header("3. Sweeping Ground Scorch Raycast (SphereCastAll)")]
    public float breathMaxRange = 24f;
    public float sphereCastRadius = 0.65f;
    public float impactSurfaceOffset = 0.08f;
    public float impactFollowSmoothSpeed = 24f;
    public LayerMask breathHitLayerMask = ~(1 << 2);

    [Header("4. Auto-Animator Sync (For Read-Only FBX Clips)")]
    public Animator targetAnimator;
    public bool enableAutoAnimatorSync = true;
    public List<AutoAnimSyncRule> autoSyncRules = new List<AutoAnimSyncRule>
    {
        new AutoAnimSyncRule
        {
            stateName = "Flame Attack",
            layerIndex = 0,
            startNormalizedTime = 0.20f,
            stopNormalizedTime = 0.85f
        },
        new AutoAnimSyncRule
        {
            stateName = "Fly Flame Attack",
            layerIndex = 0,
            startNormalizedTime = 0.18f,
            stopNormalizedTime = 0.85f
        },
        new AutoAnimSyncRule
        {
            stateName = "Fire Breath",
            layerIndex = 0,
            startNormalizedTime = 0.20f,
            stopNormalizedTime = 0.85f
        }
    };

    [Header("5. Test Controls (Hold T to Breathe, Q/E to Sweep Head)")]
    public bool enableTestHotkeys = false;
    public KeyCode holdBreathKey = KeyCode.T;
    public KeyCode sweepHeadLeftKey = KeyCode.Q;
    public KeyCode sweepHeadRightKey = KeyCode.E;
    public float testHeadSweepMaxAngle = 55f;
    public float testHeadSweepSpeed = 95f;

    [Header("6. Micro Camera Shake While Breathing")]
    public bool enableBreathCameraShake = true;
    public float breathShakeIntensity = 0.055f;
    public float breathShakeMaxDistance = 30f;

    // Runtime state
    private bool _isBreathingByEvent;
    private bool _isBreathingByAnimSync;
    private bool _isBreathingByHotkey;
    private bool _isCurrentlyActive;

    private GameObject _mouthStreamInstance;
    private ParticleSystem[] _mouthStreamSystems;
    private GameObject _groundImpactInstance;
    private ParticleSystem[] _groundImpactSystems;

    private Collider[] _selfColliders;
    private float _currentTestHeadYaw;
    private Vector3 _appliedShakeOffset = Vector3.zero;
    private bool _hasLastImpactPoint;
    private Quaternion _calibratedBoneToForward = Quaternion.identity;
    private bool _isBoneCalibrated;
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

    public bool IsBreathing => _isCurrentlyActive;

    // =========================================================================
    // AUTO-BOOTSTRAP FOR DRAGON USURPER IN PLAY MODE
    // =========================================================================

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void RegisterDragonAutoBootstrap()
    {
        SceneManager.sceneLoaded -= OnSceneLoadedAttachDragonVFX;
        SceneManager.sceneLoaded += OnSceneLoadedAttachDragonVFX;
        AttachToDragonsInActiveScene();
    }

    private static void OnSceneLoadedAttachDragonVFX(Scene scene, LoadSceneMode mode)
    {
        AttachToDragonsInActiveScene();
    }

    private static void AttachToDragonsInActiveScene()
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

            bool isSoulEater = ctrlName.Contains("souleater") || goName.Contains("souleater") ||
                               (FindChildRecursive(anim.transform, "UpperMouth") != null && FindChildRecursive(anim.transform, "JawTip") != null);
            if (isSoulEater) continue;

            bool hasUsurperBones = FindChildRecursive(anim.transform, "UpperMouth01") != null && FindChildRecursive(anim.transform, "Jaw01") != null;
            bool isDragon = hasUsurperBones ||
                            ctrlName.Contains("usurper") ||
                            ctrlName.Contains("nightmare") ||
                            ctrlName.Contains("terrorbringer") ||
                            goName.Contains("usurper") ||
                            goName.Contains("dragon");

            if (!isDragon) continue;

            if (anim.GetComponent<MMODragonBreathVFX>() == null)
            {
                anim.gameObject.AddComponent<MMODragonBreathVFX>();
                Debug.Log($"[MMODragonBreathVFX] Auto-attached Blazing Fire Breath VFX to '{anim.gameObject.name}'. Hold T to breathe fire, Q/E to sweep head.");
            }

            if (anim.GetComponent<MMOLeapClawRockSlamVFX>() == null)
            {
                anim.gameObject.AddComponent<MMOLeapClawRockSlamVFX>();
            }

            if (anim.GetComponent<MMOMeteorShowerVFX>() == null)
            {
                anim.gameObject.AddComponent<MMOMeteorShowerVFX>();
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

        AutoDetectDragonBones();
        CalibrateBoneForwardAxis();
        EnsurePivots();
        EnsureInstances(false);
    }

    private void Update()
    {
        if (enableAutoAnimatorSync && targetAnimator != null)
        {
            UpdateAutoAnimatorSync();
        }

        if (enableTestHotkeys)
        {
            _isBreathingByHotkey = IsKeyHeld(holdBreathKey);

            float sweepInput = 0f;
            if (IsKeyHeld(sweepHeadLeftKey)) sweepInput -= 1f;
            if (IsKeyHeld(sweepHeadRightKey)) sweepInput += 1f;

            if (Mathf.Abs(sweepInput) > 0.01f)
            {
                _currentTestHeadYaw = Mathf.Clamp(
                    _currentTestHeadYaw + sweepInput * testHeadSweepSpeed * Time.deltaTime,
                    -testHeadSweepMaxAngle,
                    testHeadSweepMaxAngle);
            }
            else if (!_isBreathingByHotkey && Mathf.Abs(_currentTestHeadYaw) > 0.05f)
            {
                _currentTestHeadYaw = Mathf.MoveTowards(_currentTestHeadYaw, 0f, testHeadSweepSpeed * 0.75f * Time.deltaTime);
            }
        }
        else
        {
            _isBreathingByHotkey = false;
        }

        bool shouldBreathe = _isBreathingByEvent || _isBreathingByAnimSync || _isBreathingByHotkey;
        if (shouldBreathe != _isCurrentlyActive)
        {
            SetBreathActiveInternal(shouldBreathe);
        }
    }

    private void LateUpdate()
    {
        // 1. Apply Q/E head sweep test rotation on top of Animator bone pose (runs after Animator!)
        if (enableTestHotkeys && Mathf.Abs(_currentTestHeadYaw) > 0.01f)
        {
            if (dragonHeadOrMouthBone != null)
            {
                dragonHeadOrMouthBone.Rotate(Vector3.up, _currentTestHeadYaw, Space.World);
            }
        }

        // 2. Lock Pivot_DragonMouthOrigin strictly to Dragon's mouth/head bone (immune to 0.01 Maya bone scale)
        UpdateMouthPivotTransform();

        // 3. Dynamically sweep ground scorch fire, flicker dynamic firelight & camera shake
        if (_isCurrentlyActive)
        {
            UpdateSweepingGroundImpact();
            UpdateBreathCameraShake();
            if (_mouthFireLight != null)
            {
                _mouthFireLight.enabled = true;
                _mouthFireLight.intensity = 5.2f + Mathf.PerlinNoise(Time.time * 18f, 0f) * 3.8f;
            }
        }
        else
        {
            ResetCameraShakeOffset();
            if (_mouthFireLight != null)
                _mouthFireLight.enabled = false;
        }
    }

    private void OnDisable()
    {
        SetBreathActiveInternal(false);
        ResetCameraShakeOffset();
    }

    // =========================================================================
    // PUBLIC API & ANIMATION EVENTS
    // =========================================================================

    public void AnimEvent_StartBreath()
    {
        _isBreathingByEvent = true;
        SetBreathActiveInternal(true);
    }

    public void AnimEvent_StopBreath()
    {
        _isBreathingByEvent = false;
        if (!_isBreathingByAnimSync && !_isBreathingByHotkey)
            SetBreathActiveInternal(false);
    }

    /// <summary>
    /// Prefers the Dragon's Head bone (so head rotation/sweep turns the whole head cleanly),
    /// falling back to mouth/snout/jaw if no Head bone exists.
    /// </summary>
    public static Transform AutoFindDragonMouthOrHeadBone(Transform root)
    {
        if (root == null) return null;

        Transform[] all = root.GetComponentsInChildren<Transform>(true);
        Transform foundHead = null;
        Transform foundMouth = null;
        Transform foundSnout = null;
        Transform foundJaw = null;

        for (int i = 0; i < all.Length; i++)
        {
            Transform t = all[i];
            if (t == root || t.name.StartsWith("Pivot_")) continue;

            string lower = t.name.ToLowerInvariant();
            if (foundHead == null && (lower == "head" || (lower.Contains("head") && !lower.Contains("end") && !lower.Contains("nub"))))
                foundHead = t;
            else if (foundMouth == null && lower.Contains("mouth") && !lower.Contains("02"))
                foundMouth = t;
            else if (foundSnout == null && lower.Contains("snout"))
                foundSnout = t;
            else if (foundJaw == null && lower.Contains("jaw") && !lower.Contains("02"))
                foundJaw = t;
        }

        if (foundHead != null) return foundHead;
        if (foundMouth != null) return foundMouth;
        if (foundSnout != null) return foundSnout;
        if (foundJaw != null) return foundJaw;
        return root;
    }

    private void AutoDetectDragonBones()
    {
        if (dragonHeadOrMouthBone == null)
            dragonHeadOrMouthBone = AutoFindDragonMouthOrHeadBone(transform);

        Transform[] all = transform.GetComponentsInChildren<Transform>(true);
        for (int i = 0; i < all.Length; i++)
        {
            Transform t = all[i];
            if (t == transform || t.name.StartsWith("Pivot_")) continue;
            string lower = t.name.ToLowerInvariant();

            if (dragonUpperMouthBone == null && (lower.Contains("uppermouth01") || lower.Contains("mouth01") || lower.Contains("snout")))
                dragonUpperMouthBone = t;
            if (dragonLowerJawBone == null && (lower.Contains("jaw01") || lower == "jaw"))
                dragonLowerJawBone = t;
        }
    }

    /// <summary>
    /// Computes the exact local rotation correction from dragonHeadOrMouthBone to the dragon's true forward/up axes.
    /// Fixes FBX rigs (like FourEvilDragonsPBR) where bone axes are rotated 90 deg or scaled 0.01x.
    /// </summary>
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
            {
                // Project onto horizontal forward if nearly aligned, keeping natural snout pitch
                desiredForward = headToMouth.normalized;
            }
        }

        if (desiredForward.sqrMagnitude < 0.0001f)
            desiredForward = Vector3.forward;

        Quaternion desiredWorldRot = Quaternion.LookRotation(desiredForward, Vector3.up);
        _calibratedBoneToForward = Quaternion.Inverse(dragonHeadOrMouthBone.rotation) * desiredWorldRot;
        _isBoneCalibrated = true;
    }

    // =========================================================================
    // INTERNAL CONTROL & BONE TRACKING
    // =========================================================================

    private void SetBreathActiveInternal(bool active)
    {
        _isCurrentlyActive = active;
        EnsurePivots();
        EnsureInstances(active);

        if (_mouthStreamSystems != null)
        {
            for (int i = 0; i < _mouthStreamSystems.Length; i++)
            {
                ParticleSystem ps = _mouthStreamSystems[i];
                if (ps == null) continue;
                if (active)
                {
                    var emission = ps.emission;
                    emission.enabled = true;
                    ps.Play(false);
                }
                else
                {
                    ps.Stop(false, ParticleSystemStopBehavior.StopEmitting);
                }
            }
        }

        if (!active)
        {
            SetGroundImpactEmitting(false);
            _hasLastImpactPoint = false;
        }
    }

    private void UpdateMouthPivotTransform()
    {
        EnsurePivots();

        if (!_isBoneCalibrated)
            CalibrateBoneForwardAxis();

        if (dragonHeadOrMouthBone != null)
        {
            Quaternion alignedWorldRot = dragonHeadOrMouthBone.rotation * _calibratedBoneToForward * Quaternion.Euler(mouthLocalRotationOffset);

            // Compute exact mouth anchor in world space (immune to 0.01 Maya bone scale!)
            Vector3 anchorWorldPos;
            if (dragonUpperMouthBone != null && dragonLowerJawBone != null)
            {
                anchorWorldPos = (dragonUpperMouthBone.position + dragonLowerJawBone.position) * 0.5f;
            }
            else if (dragonUpperMouthBone != null)
            {
                anchorWorldPos = dragonUpperMouthBone.position;
            }
            else
            {
                anchorWorldPos = dragonHeadOrMouthBone.position;
            }

            pivotDragonMouthOrigin.position = anchorWorldPos + alignedWorldRot * mouthLocalPositionOffset;
            pivotDragonMouthOrigin.rotation = alignedWorldRot;
            pivotDragonMouthOrigin.localScale = Vector3.one;
        }
        else
        {
            Quaternion rot = transform.rotation * Quaternion.Euler(mouthLocalRotationOffset);
            if (Mathf.Abs(_currentTestHeadYaw) > 0.01f)
                rot = Quaternion.AngleAxis(_currentTestHeadYaw, Vector3.up) * rot;

            pivotDragonMouthOrigin.position = transform.position + transform.up * 2.2f + rot * (mouthLocalPositionOffset + Vector3.forward * 1.4f);
            pivotDragonMouthOrigin.rotation = rot;
            pivotDragonMouthOrigin.localScale = Vector3.one;
        }
    }

    private void UpdateSweepingGroundImpact()
    {
        if (pivotDragonMouthOrigin == null || pivotDragonBreathImpact == null) return;

        Vector3 origin = pivotDragonMouthOrigin.position;
        Vector3 dir = pivotDragonMouthOrigin.forward;

        bool foundHit = TrySphereCastEnvironment(origin, dir, breathMaxRange, out Vector3 bestPoint, out Vector3 bestNormal);

        // Fallback probe angled slightly downward so flat-aimed flames still scorch the ground beneath the stream
        if (!foundHit)
        {
            Vector3 angledDownDir = (dir + Vector3.down * 0.36f).normalized;
            foundHit = TrySphereCastEnvironment(origin, angledDownDir, breathMaxRange, out bestPoint, out bestNormal);
        }

        if (foundHit)
        {
            Vector3 targetPos = bestPoint + bestNormal * impactSurfaceOffset;
            Quaternion targetRot = Quaternion.FromToRotation(Vector3.up, bestNormal);

            if (!_hasLastImpactPoint)
            {
                pivotDragonBreathImpact.SetPositionAndRotation(targetPos, targetRot);
                _hasLastImpactPoint = true;
            }
            else
            {
                float t = 1f - Mathf.Exp(-impactFollowSmoothSpeed * Time.deltaTime);
                pivotDragonBreathImpact.position = Vector3.Lerp(pivotDragonBreathImpact.position, targetPos, t);
                pivotDragonBreathImpact.rotation = Quaternion.Slerp(pivotDragonBreathImpact.rotation, targetRot, t);
            }

            SetGroundImpactEmitting(true);
        }
        else
        {
            SetGroundImpactEmitting(false);
        }
    }

    private bool TrySphereCastEnvironment(Vector3 origin, Vector3 dir, float maxDist, out Vector3 bestPoint, out Vector3 bestNormal)
    {
        RaycastHit[] hits = Physics.SphereCastAll(
            origin,
            sphereCastRadius,
            dir,
            maxDist,
            breathHitLayerMask,
            QueryTriggerInteraction.Ignore);

        float closestDist = float.MaxValue;
        bool foundHit = false;
        bestPoint = Vector3.zero;
        bestNormal = Vector3.up;

        for (int i = 0; i < hits.Length; i++)
        {
            Collider col = hits[i].collider;
            if (col == null || IsSelfCollider(col)) continue;

            if (hits[i].distance < closestDist)
            {
                closestDist = hits[i].distance;
                bestPoint = hits[i].point;
                bestNormal = hits[i].normal;
                foundHit = true;
            }
        }

        return foundHit;
    }

    private void SetGroundImpactEmitting(bool emitting)
    {
        if (_groundImpactSystems == null) return;

        for (int i = 0; i < _groundImpactSystems.Length; i++)
        {
            ParticleSystem ps = _groundImpactSystems[i];
            if (ps == null) continue;

            if (emitting)
            {
                var em = ps.emission;
                em.enabled = true;
                if (!ps.isPlaying)
                    ps.Play(false);
            }
            else
            {
                if (ps.isEmitting)
                    ps.Stop(false, ParticleSystemStopBehavior.StopEmitting);
            }
        }
    }

    private void UpdateAutoAnimatorSync()
    {
        if (autoSyncRules == null || autoSyncRules.Count == 0 || IsOwnerNpcDisengaged())
        {
            if (autoSyncRules != null)
            {
                for (int i = 0; i < autoSyncRules.Count; i++)
                {
                    if (autoSyncRules[i] != null) autoSyncRules[i].isRuleActive = false;
                }
            }
            _isBreathingByAnimSync = false;
            return;
        }

        bool anyRuleActive = false;

        for (int i = 0; i < autoSyncRules.Count; i++)
        {
            AutoAnimSyncRule rule = autoSyncRules[i];
            if (rule == null || string.IsNullOrEmpty(rule.stateName)) continue;
            if (rule.layerIndex < 0 || rule.layerIndex >= targetAnimator.layerCount) continue;

            AnimatorStateInfo info = targetAnimator.GetCurrentAnimatorStateInfo(rule.layerIndex);
            bool inState = info.IsName(rule.stateName) || info.IsName("Base Layer." + rule.stateName);

            if (!inState && targetAnimator.IsInTransition(rule.layerIndex))
            {
                AnimatorStateInfo nextInfo = targetAnimator.GetNextAnimatorStateInfo(rule.layerIndex);
                if (nextInfo.IsName(rule.stateName) || nextInfo.IsName("Base Layer." + rule.stateName))
                {
                    info = nextInfo;
                    inState = true;
                }
            }

            if (!inState)
            {
                rule.isRuleActive = false;
                continue;
            }

            float loopFraction = info.normalizedTime - Mathf.Floor(info.normalizedTime);
            bool withinWindow = loopFraction >= rule.startNormalizedTime && loopFraction <= rule.stopNormalizedTime;
            rule.isRuleActive = withinWindow;
            if (withinWindow)
                anyRuleActive = true;
        }

        _isBreathingByAnimSync = anyRuleActive;
    }

    private void EnsurePivots()
    {
        if (pivotDragonMouthOrigin == null)
        {
            Transform existingMouth = transform.Find("Pivot_DragonMouthOrigin");
            if (existingMouth != null)
            {
                pivotDragonMouthOrigin = existingMouth;
            }
            else
            {
                GameObject mouthGo = new GameObject("Pivot_DragonMouthOrigin");
                mouthGo.transform.SetParent(transform, false);
                pivotDragonMouthOrigin = mouthGo.transform;
            }
        }

        if (pivotDragonBreathImpact == null)
        {
            Transform existingImpact = transform.Find("Pivot_DragonBreathImpact");
            if (existingImpact != null)
            {
                pivotDragonBreathImpact = existingImpact;
            }
            else
            {
                GameObject impactGo = new GameObject("Pivot_DragonBreathImpact");
                impactGo.transform.SetParent(transform, false);
                pivotDragonBreathImpact = impactGo.transform;
            }
        }
    }

    private void EnsureInstances(bool startPlaying)
    {
        if (_mouthStreamInstance == null && pivotDragonMouthOrigin != null)
        {
            if (breathMouthStreamPrefab != null)
            {
                _mouthStreamInstance = Instantiate(breathMouthStreamPrefab, pivotDragonMouthOrigin);
                _mouthStreamInstance.transform.localPosition = Vector3.zero;
                _mouthStreamInstance.transform.localRotation = Quaternion.identity;
            }
            else
            {
                _mouthStreamInstance = CreateFallbackMouthStream(pivotDragonMouthOrigin);
            }

            _mouthStreamSystems = _mouthStreamInstance.GetComponentsInChildren<ParticleSystem>(true);
            if (!startPlaying)
            {
                for (int i = 0; i < _mouthStreamSystems.Length; i++)
                    _mouthStreamSystems[i].Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            }
        }

        if (_groundImpactInstance == null && pivotDragonBreathImpact != null)
        {
            if (breathGroundImpactPrefab != null)
            {
                _groundImpactInstance = Instantiate(breathGroundImpactPrefab, pivotDragonBreathImpact);
                _groundImpactInstance.transform.localPosition = Vector3.zero;
                _groundImpactInstance.transform.localRotation = Quaternion.identity;
            }
            else
            {
                _groundImpactInstance = CreateFallbackGroundImpact(pivotDragonBreathImpact);
            }

            _groundImpactSystems = _groundImpactInstance.GetComponentsInChildren<ParticleSystem>(true);
            for (int i = 0; i < _groundImpactSystems.Length; i++)
                _groundImpactSystems[i].Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        }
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

    private void UpdateBreathCameraShake()
    {
        if (!enableBreathCameraShake) return;
        Camera cam = Camera.main;
        if (cam == null || pivotDragonMouthOrigin == null) return;

        cam.transform.localPosition -= _appliedShakeOffset;
        float dist = Vector3.Distance(cam.transform.position, pivotDragonMouthOrigin.position);
        float falloff = Mathf.Clamp01(1f - (dist / Mathf.Max(0.01f, breathShakeMaxDistance)));
        float strength = breathShakeIntensity * falloff;

        if (strength > 0.0005f)
        {
            Vector3 offset = UnityEngine.Random.insideUnitSphere * strength;
            offset.z *= 0.25f;
            _appliedShakeOffset = offset;
            cam.transform.localPosition += _appliedShakeOffset;
        }
        else
        {
            _appliedShakeOffset = Vector3.zero;
        }
    }

    private void ResetCameraShakeOffset()
    {
        Camera cam = Camera.main;
        if (cam != null && _appliedShakeOffset.sqrMagnitude > 0f)
        {
            cam.transform.localPosition -= _appliedShakeOffset;
        }
        _appliedShakeOffset = Vector3.zero;
    }

    // =========================================================================
    // DUAL INPUT SYSTEM SUPPORT (NEW INPUT SYSTEM + LEGACY INPUT)
    // =========================================================================

    private static bool IsKeyHeld(KeyCode keyCode)
    {
        bool held = false;
#if ENABLE_INPUT_SYSTEM
        Keyboard kb = Keyboard.current;
        if (kb != null && TryConvertKeyCode(keyCode, out Key inputKey))
        {
            if (kb[inputKey].isPressed)
                held = true;
        }
#endif
#if ENABLE_LEGACY_INPUT_MANAGER
        if (!held && Input.GetKey(keyCode))
            held = true;
#endif
        return held;
    }

#if ENABLE_INPUT_SYSTEM
    private static bool TryConvertKeyCode(KeyCode kc, out Key key)
    {
        switch (kc)
        {
            case KeyCode.T: key = Key.T; return true;
            case KeyCode.Q: key = Key.Q; return true;
            case KeyCode.E: key = Key.E; return true;
            case KeyCode.K: key = Key.K; return true;
            case KeyCode.R: key = Key.R; return true;
            case KeyCode.F: key = Key.F; return true;
            default:
                if (Enum.TryParse(kc.ToString(), true, out Key parsed))
                {
                    key = parsed;
                    return true;
                }
                key = Key.None;
                return false;
        }
    }
#endif

    // =========================================================================
    // FULL 4-LAYER RUNTIME PROCEDURAL FALLBACKS (WITH PROCEDURAL TEXTURES)
    // =========================================================================

    private static Texture2D _rtFlameTex;
    private static Texture2D _rtFlameTongueTex;
    private static Texture2D _rtRingTex;
    private Light _mouthFireLight;

    private static Texture2D GetRuntimeFlameTongueTexture()
    {
        if (_rtFlameTongueTex != null) return _rtFlameTongueTex;
        const int sz = 128;
        _rtFlameTongueTex = new Texture2D(sz, sz, TextureFormat.RGBA32, false);
        Color[] px = new Color[sz * sz];
        for (int y = 0; y < sz; y++)
        {
            float v = (y + 0.5f) / sz; // 0 base -> 1 flickering flame tip
            for (int x = 0; x < sz; x++)
            {
                float u = (x + 0.5f) / sz;
                float lick = 0.11f * Mathf.Sin(v * 8.5f) * v;
                float dx = Mathf.Abs((u - 0.5f) + lick) * 2f;
                float width = Mathf.Lerp(0.68f, 0.05f, Mathf.Pow(v, 0.68f)) * Mathf.SmoothStep(0f, 0.16f, v);
                float flameBody = Mathf.Clamp01(1f - dx / Mathf.Max(0.02f, width));
                float turb = Mathf.PerlinNoise(u * 6.5f + 2.1f, v * 6.5f + 5.3f);
                float alpha = Mathf.Clamp01(Mathf.Pow(flameBody, 1.35f) * (0.55f + 0.80f * turb) * (1f - v * 0.55f));
                px[y * sz + x] = new Color(1f, 0.96f, 0.88f, alpha);
            }
        }
        _rtFlameTongueTex.SetPixels(px);
        _rtFlameTongueTex.Apply();
        return _rtFlameTongueTex;
    }

    private static Texture2D GetRuntimeSoftFlameTexture()
    {
        if (_rtFlameTex != null) return _rtFlameTex;
        const int sz = 128;
        _rtFlameTex = new Texture2D(sz, sz, TextureFormat.RGBA32, false);
        Color[] px = new Color[sz * sz];
        for (int y = 0; y < sz; y++)
        {
            float dy = ((y + 0.5f) / sz - 0.5f) * 2f;
            for (int x = 0; x < sz; x++)
            {
                float dx = ((x + 0.5f) / sz - 0.5f) * 2f;
                float r = Mathf.Sqrt(dx * dx + dy * dy);
                float mask = Mathf.Pow(Mathf.Clamp01(1f - r), 1.6f);
                float n = 0.55f + 0.45f * Mathf.PerlinNoise(x * 0.06f + 2f, y * 0.06f + 4f);
                px[y * sz + x] = new Color(1f, 0.95f, 0.85f, Mathf.Clamp01(mask * n));
            }
        }
        _rtFlameTex.SetPixels(px);
        _rtFlameTex.Apply();
        return _rtFlameTex;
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
                float ring = Mathf.Pow(Mathf.Clamp01(1f - Mathf.Abs(r - 0.74f) / 0.16f), 1.8f);
                px[y * sz + x] = new Color(1f, 0.92f, 0.72f, ring);
            }
        }
        _rtRingTex.SetPixels(px);
        _rtRingTex.Apply();
        return _rtRingTex;
    }

    private GameObject CreateFallbackMouthStream(Transform parent)
    {
        GameObject root = new GameObject("VFX_DragonBreathStream_RuntimeFallback");
        root.transform.SetParent(parent, false);

        Material flameAddMat = CreateRuntimeParticleMaterial(true, Color.white, GetRuntimeSoftFlameTexture());
        Material flameTongueMat = CreateRuntimeParticleMaterial(true, Color.white, GetRuntimeFlameTongueTexture());
        Material ringAddMat = CreateRuntimeParticleMaterial(true, Color.white, GetRuntimeRingTexture());

        // Dynamic flickering firelight inside dragon's mouth
        if (_mouthFireLight == null)
        {
            _mouthFireLight = root.AddComponent<Light>();
            _mouthFireLight.type = LightType.Point;
            _mouthFireLight.color = new Color(1f, 0.24f, 0.04f);
            _mouthFireLight.intensity = 6.5f;
            _mouthFireLight.range = 14f;
            _mouthFireLight.enabled = false;
        }

        // L1: Throat Magma Charge (Blazing Fiery Red HDR)
        GameObject l1 = new GameObject("L1_Anticipation_ThroatCharge");
        l1.transform.SetParent(root.transform, false);
        ParticleSystem ps1 = l1.AddComponent<ParticleSystem>();
        var m1 = ps1.main;
        m1.loop = true;
        m1.startLifetime = 0.22f;
        m1.startSpeed = 0f;
        m1.startSize = 1.6f;
        m1.startColor = new Color(1f * 3.6f, 0.14f * 3.6f, 0.005f, 1f);
        m1.simulationSpace = ParticleSystemSimulationSpace.Local;
        m1.playOnAwake = false;
        var e1 = ps1.emission; e1.rateOverTime = 14f;
        var s1 = ps1.shape; s1.enabled = false;
        ApplyFieryRedGradient(ps1, new Color(1f, 0.22f, 0.01f), new Color(0.9f, 0.03f, 0f));
        ps1.GetComponent<ParticleSystemRenderer>().material = flameAddMat;

        // L2A: Mouth-Locked Core (Local, Scorching Fiery Red HDR)
        GameObject l2a = new GameObject("L2A_Main_MouthLockedCore");
        l2a.transform.SetParent(root.transform, false);
        ParticleSystem ps2a = l2a.AddComponent<ParticleSystem>();
        var m2a = ps2a.main;
        m2a.loop = true;
        m2a.startLifetime = 0.14f;
        m2a.startSpeed = 12f;
        m2a.startSize = new ParticleSystem.MinMaxCurve(0.65f, 1.15f);
        m2a.startColor = new Color(1f * 3.4f, 0.13f * 3.4f, 0.004f, 1f);
        m2a.simulationSpace = ParticleSystemSimulationSpace.Local;
        m2a.playOnAwake = false;
        var e2a = ps2a.emission; e2a.rateOverTime = 50f;
        var s2a = ps2a.shape; s2a.shapeType = ParticleSystemShapeType.Cone; s2a.angle = 7f; s2a.radius = 0.16f;
        ApplyFieryRedGradient(ps2a, new Color(1f, 0.18f, 0.01f), new Color(0.88f, 0.02f, 0f));
        ps2a.GetComponent<ParticleSystemRenderer>().material = flameAddMat;

        // L2C: Outer Dragon Flames (World, Blazing Crimson-Red Fire)
        GameObject l2c = new GameObject("L2C_Main_OuterDragonFlames");
        l2c.transform.SetParent(root.transform, false);
        ParticleSystem ps2c = l2c.AddComponent<ParticleSystem>();
        var m2c = ps2c.main;
        m2c.loop = true;
        m2c.startLifetime = new ParticleSystem.MinMaxCurve(0.45f, 0.78f);
        m2c.startSpeed = new ParticleSystem.MinMaxCurve(18f, 27f);
        m2c.startSize = new ParticleSystem.MinMaxCurve(0.95f, 2.2f);
        m2c.startColor = new Color(1f * 3.0f, 0.05f * 3.0f, 0.0f, 1f);
        m2c.simulationSpace = ParticleSystemSimulationSpace.World;
        m2c.playOnAwake = false;
        var e2c = ps2c.emission; e2c.rateOverTime = 80f;
        var s2c = ps2c.shape; s2c.shapeType = ParticleSystemShapeType.Cone; s2c.angle = 14f; s2c.radius = 0.28f;
        var n2c = ps2c.noise; n2c.enabled = true; n2c.strength = 0.95f;
        ApplyFieryRedGradient(ps2c, new Color(1f, 0.12f, 0.01f), new Color(0.55f, 0.01f, 0f));
        ps2c.GetComponent<ParticleSystemRenderer>().material = flameAddMat;

        // L2D: REAL FLICKERING FLAME TONGUES (Sharp licking fire plumes curling off the roaring jet!)
        GameObject l2d = new GameObject("L2D_Main_BlazingFlameTongues");
        l2d.transform.SetParent(root.transform, false);
        ParticleSystem ps2d = l2d.AddComponent<ParticleSystem>();
        var m2d = ps2d.main;
        m2d.loop = true;
        m2d.startLifetime = new ParticleSystem.MinMaxCurve(0.32f, 0.62f);
        m2d.startSpeed = new ParticleSystem.MinMaxCurve(14f, 24f);
        m2d.startSize = new ParticleSystem.MinMaxCurve(0.95f, 2.15f);
        m2d.startRotation = new ParticleSystem.MinMaxCurve(-0.45f, 0.45f);
        m2d.gravityModifier = -0.45f; // Flame tongues curl upward naturally!
        m2d.startColor = new Color(1f * 3.5f, 0.16f * 3.5f, 0.0f, 1f);
        m2d.simulationSpace = ParticleSystemSimulationSpace.World;
        m2d.playOnAwake = false;
        var e2d = ps2d.emission; e2d.rateOverTime = 95f;
        var s2d = ps2d.shape; s2d.shapeType = ParticleSystemShapeType.Cone; s2d.angle = 15f; s2d.radius = 0.30f;
        var n2d = ps2d.noise; n2d.enabled = true; n2d.strength = 1.35f; n2d.frequency = 2.0f; n2d.scrollSpeed = 3.0f;
        ApplyFieryRedGradient(ps2d, new Color(1f, 0.32f, 0.02f), new Color(0.75f, 0.02f, 0f));
        ps2d.GetComponent<ParticleSystemRenderer>().material = flameTongueMat;

        // L3C: Flying Hot Fire Embers swirling out of the blaze
        GameObject l3c = new GameObject("L3C_Secondary_FlyingFireEmbers");
        l3c.transform.SetParent(root.transform, false);
        ParticleSystem ps3c = l3c.AddComponent<ParticleSystem>();
        var m3c = ps3c.main;
        m3c.loop = true;
        m3c.startLifetime = new ParticleSystem.MinMaxCurve(0.55f, 1.15f);
        m3c.startSpeed = new ParticleSystem.MinMaxCurve(12f, 25f);
        m3c.startSize = new ParticleSystem.MinMaxCurve(0.08f, 0.22f);
        m3c.gravityModifier = -0.25f;
        m3c.startColor = new Color(1f * 4.4f, 0.26f * 4.4f, 0.01f, 1f);
        m3c.simulationSpace = ParticleSystemSimulationSpace.World;
        m3c.playOnAwake = false;
        var e3c = ps3c.emission; e3c.rateOverTime = 70f;
        var s3c = ps3c.shape; s3c.shapeType = ParticleSystemShapeType.Cone; s3c.angle = 18f; s3c.radius = 0.35f;
        var n3c = ps3c.noise; n3c.enabled = true; n3c.strength = 1.6f; n3c.frequency = 2.2f;
        ps3c.GetComponent<ParticleSystemRenderer>().material = flameAddMat;

        // L3A: High-Speed Fire Streaks (Blazing Fiery Red HDR)
        GameObject l3a = new GameObject("L3A_Secondary_FireStreaks");
        l3a.transform.SetParent(root.transform, false);
        ParticleSystem ps3a = l3a.AddComponent<ParticleSystem>();
        var m3a = ps3a.main;
        m3a.loop = true;
        m3a.startLifetime = new ParticleSystem.MinMaxCurve(0.28f, 0.48f);
        m3a.startSpeed = new ParticleSystem.MinMaxCurve(28f, 38f);
        m3a.startSize = new ParticleSystem.MinMaxCurve(0.16f, 0.32f);
        m3a.startColor = new Color(1f * 3.5f, 0.10f * 3.5f, 0.0f, 1f);
        m3a.simulationSpace = ParticleSystemSimulationSpace.World;
        m3a.playOnAwake = false;
        var e3a = ps3a.emission; e3a.rateOverTime = 55f;
        var s3a = ps3a.shape; s3a.shapeType = ParticleSystemShapeType.Cone; s3a.angle = 13f; s3a.radius = 0.25f;
        ApplyFieryRedGradient(ps3a, new Color(1f, 0.16f, 0.01f), new Color(0.85f, 0.02f, 0f));
        var r3a = ps3a.GetComponent<ParticleSystemRenderer>();
        r3a.renderMode = ParticleSystemRenderMode.Stretch;
        r3a.velocityScale = 0.04f;
        r3a.lengthScale = 3.5f;
        r3a.material = flameAddMat;

        // L3B: Pressure Rings (Blazing Fiery Red HDR)
        GameObject l3b = new GameObject("L3B_Secondary_PressureRings");
        l3b.transform.SetParent(root.transform, false);
        ParticleSystem ps3b = l3b.AddComponent<ParticleSystem>();
        var m3b = ps3b.main;
        m3b.loop = true;
        m3b.startLifetime = 0.40f;
        m3b.startSpeed = 24f;
        m3b.startSize = 0.9f;
        m3b.startColor = new Color(1f * 3.2f, 0.08f * 3.2f, 0.0f, 1f);
        ApplyFieryRedGradient(ps3b, new Color(1f, 0.14f, 0.01f), new Color(0.80f, 0.01f, 0f));
        m3b.simulationSpace = ParticleSystemSimulationSpace.World;
        m3b.playOnAwake = false;
        var e3b = ps3b.emission; e3b.rateOverTime = 10f;
        var s3b = ps3b.shape; s3b.shapeType = ParticleSystemShapeType.Cone; s3b.angle = 2f; s3b.radius = 0.08f;
        var r3b = ps3b.GetComponent<ParticleSystemRenderer>();
        r3b.renderMode = ParticleSystemRenderMode.Mesh;
        r3b.mesh = CreateRuntimeQuadMesh();
        r3b.alignment = ParticleSystemRenderSpace.Velocity;
        r3b.material = ringAddMat;

        return root;
    }

    private GameObject CreateFallbackGroundImpact(Transform parent)
    {
        GameObject root = new GameObject("VFX_DragonBreathImpact_RuntimeFallback");
        root.transform.SetParent(parent, false);

        Material fireMat = CreateRuntimeParticleMaterial(true, Color.white, GetRuntimeSoftFlameTexture());
        Material smokeMat = CreateRuntimeParticleMaterial(false, new Color(0.11f, 0.09f, 0.09f, 0.85f), GetRuntimeSoftFlameTexture());

        // L4A: Ground Scorch Fire (Blazing Fiery Red HDR)
        GameObject l4a = new GameObject("L4A_Impact_GroundScorchFire");
        l4a.transform.SetParent(root.transform, false);
        ParticleSystem ps4a = l4a.AddComponent<ParticleSystem>();
        var m4a = ps4a.main;
        m4a.loop = true;
        m4a.startLifetime = new ParticleSystem.MinMaxCurve(0.65f, 1.1f);
        m4a.startSpeed = new ParticleSystem.MinMaxCurve(1.2f, 3.2f);
        m4a.startSize = new ParticleSystem.MinMaxCurve(1.1f, 2.2f);
        m4a.startColor = new Color(1f * 3.2f, 0.06f * 3.2f, 0.0f, 1f);
        ApplyFieryRedGradient(ps4a, new Color(1f, 0.14f, 0.01f), new Color(0.60f, 0.01f, 0f));
        m4a.gravityModifier = -0.22f;
        m4a.simulationSpace = ParticleSystemSimulationSpace.World;
        m4a.playOnAwake = false;
        var e4a = ps4a.emission; e4a.rateOverTime = 38f;
        var s4a = ps4a.shape; s4a.shapeType = ParticleSystemShapeType.Circle; s4a.radius = 1.3f; s4a.rotation = new Vector3(-90f, 0f, 0f);
        ps4a.GetComponent<ParticleSystemRenderer>().material = fireMat;

        // L4B: Thick Black Smoke
        GameObject l4b = new GameObject("L4B_Residual_ThickBlackSmoke");
        l4b.transform.SetParent(root.transform, false);
        ParticleSystem ps4b = l4b.AddComponent<ParticleSystem>();
        var m4b = ps4b.main;
        m4b.loop = true;
        m4b.startLifetime = new ParticleSystem.MinMaxCurve(1.3f, 2.2f);
        m4b.startSpeed = new ParticleSystem.MinMaxCurve(0.8f, 2.0f);
        m4b.startSize = new ParticleSystem.MinMaxCurve(1.4f, 2.6f);
        m4b.gravityModifier = -0.35f;
        m4b.simulationSpace = ParticleSystemSimulationSpace.World;
        m4b.playOnAwake = false;
        var e4b = ps4b.emission; e4b.rateOverTime = 24f;
        var s4b = ps4b.shape; s4b.shapeType = ParticleSystemShapeType.Circle; s4b.radius = 1.4f; s4b.rotation = new Vector3(-90f, 0f, 0f);
        ps4b.GetComponent<ParticleSystemRenderer>().material = smokeMat;

        return root;
    }

    private static void ApplyFieryRedGradient(ParticleSystem ps, Color startHotRed, Color endDeepCrimson)
    {
        var col = ps.colorOverLifetime;
        col.enabled = true;
        Gradient g = new Gradient();
        g.SetKeys(
            new[]
            {
                new GradientColorKey(startHotRed, 0f),
                new GradientColorKey(new Color(0.95f, 0.04f, 0f), 0.5f),
                new GradientColorKey(endDeepCrimson, 1f)
            },
            new[]
            {
                new GradientAlphaKey(0f, 0f),
                new GradientAlphaKey(0.95f, 0.15f),
                new GradientAlphaKey(0.75f, 0.65f),
                new GradientAlphaKey(0f, 1f)
            });
        col.color = new ParticleSystem.MinMaxGradient(g);
    }

    private static Mesh CreateRuntimeQuadMesh()
    {
        Mesh mesh = new Mesh { name = "Runtime_BreathRingQuad" };
        mesh.vertices = new[]
        {
            new Vector3(-0.5f, -0.5f, 0f),
            new Vector3( 0.5f, -0.5f, 0f),
            new Vector3( 0.5f,  0.5f, 0f),
            new Vector3(-0.5f,  0.5f, 0f)
        };
        mesh.uv = new[] { new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(1f, 1f), new Vector2(0f, 1f) };
        mesh.triangles = new[] { 0, 2, 1, 0, 3, 2 };
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        return mesh;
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
        mat.SetOverrideTag("RenderType", "Transparent");
        mat.renderQueue = (int)RenderQueue.Transparent;
        return mat;
    }
}
