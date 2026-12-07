using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

/// <summary>
/// AAA Boss VFX System 1: Leap Claw Slam &amp; Bouncing 3D Ground Rocks (4 Layers)
/// Designed for Dragon Usurper Red in Unity 6 (URP).
/// Supports Animation Events, Read-Only FBX Auto-Animator Sync, and Key K testing.
/// </summary>
public class MMOLeapClawRockSlamVFX : MonoBehaviour
{
    public enum LeapClawSyncAction
    {
        StartLeapWind = 0,
        StopLeapWind = 1,
        TriggerClawSlamImpact = 2
    }

    [Serializable]
    public class AutoAnimSyncRule
    {
        [Tooltip("Exact or partial Animator State Name (e.g. 'Jump', 'Claw Attack', 'Basic Attack', 'Land')")]
        public string stateName = "Claw Attack";

        [Tooltip("Layer index in Animator (default 0 = Base Layer)")]
        public int layerIndex = 0;

        [Tooltip("Normalized time (0.0 - 1.0) to trigger this action")]
        [Range(0f, 1f)]
        public float triggerNormalizedTime = 0.42f;

        [Tooltip("Action to execute at triggerNormalizedTime")]
        public LeapClawSyncAction action = LeapClawSyncAction.TriggerClawSlamImpact;

        [Tooltip("Forward distance from dragon root for claw impact raycast")]
        public float customForwardOffset = -1f;

        [NonSerialized] public int lastTriggeredLoop = -1;
        [NonSerialized] public bool wasInState = false;
    }

    [Header("1. Prefab & Pivot References")]
    [Tooltip("Layer 1: Leap Crimson Wind Trail prefab (attached to dragon body during leap)")]
    public GameObject leapWindTrailPrefab;

    [Tooltip("Layers 2-4: Claw Slam + Bouncing 3D Rocks + Shockwave + Dust prefab")]
    public GameObject clawRockSlamImpactPrefab;

    [Tooltip("Optional body/chest pivot for Layer 1 wind trail. Auto-created if null.")]
    public Transform leapWindPivot;

    [Tooltip("Local offset for the Leap Wind Trail pivot relative to dragon root")]
    public Vector3 leapWindLocalOffset = new Vector3(0f, 1.8f, 0.2f);

    [Header("2. Ground Impact Raycast Settings")]
    [Tooltip("Default forward offset in front of dragon where claws slam the ground")]
    public float impactForwardOffset = 2.6f;

    [Tooltip("Height above dragon root to start downward ground raycast")]
    public float raycastStartHeight = 4.5f;

    [Tooltip("Maximum downward raycast distance to locate ground")]
    public float raycastMaxDistance = 20f;

    [Tooltip("Vertical lift above hit point so bouncing rocks spawn cleanly above floor")]
    public float groundSurfaceOffset = 0.08f;

    [Tooltip("Layers considered as ground for Raycast (default: Everything except Ignore Raycast)")]
    public LayerMask groundLayerMask = ~(1 << 2);

    [Tooltip("Overall scale multiplier for the impact VFX")]
    [Range(0.25f, 4f)]
    public float impactScale = 1f;

    [Tooltip("Lifetime before spawned impact VFX instance is destroyed")]
    public float impactDestroyDelay = 4.2f;

    [Header("3. Micro Camera Shake")]
    public bool enableCameraShake = true;
    public float shakeDuration = 0.28f;
    public float shakeIntensity = 0.26f;
    public float shakeMaxDistance = 28f;

    [Header("4. Auto-Animator Sync (For Read-Only FBX Clips)")]
    public Animator targetAnimator;
    public bool enableAutoAnimatorSync = true;
    public List<AutoAnimSyncRule> autoSyncRules = new List<AutoAnimSyncRule>
    {
        new AutoAnimSyncRule
        {
            stateName = "Claw Attack",
            layerIndex = 0,
            triggerNormalizedTime = 0.42f,
            action = LeapClawSyncAction.TriggerClawSlamImpact
        }
    };

    [Header("5. Test Controls")]
    public bool enableTestHotkey = true;
    public KeyCode testSlamKey = KeyCode.K;
    [Tooltip("Delay between Layer 1 Leap Wind and Layers 2-4 Slam Impact when pressing K")]
    public float testLeapLeadTime = 0.28f;

    // Runtime state
    private GameObject _activeLeapWindInstance;
    private ParticleSystem[] _activeLeapWindSystems;
    private Coroutine _testSequenceCoroutine;
    private Coroutine _shakeCoroutine;
    private Vector3 _appliedShakeOffset = Vector3.zero;
    private Collider[] _selfColliders;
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
        EnsureLeapWindPivot();
    }

    private void Update()
    {
        if (enableAutoAnimatorSync && targetAnimator != null)
        {
            UpdateAutoAnimatorSync();
        }

        if (enableTestHotkey && IsKeyPressedDown(testSlamKey))
        {
            TriggerFullTestLeapSlam();
        }
    }

    private void OnDisable()
    {
        StopLeapWind();
        ResetCameraShakeOffset();
    }

    // =========================================================================
    // PUBLIC API & ANIMATION EVENTS
    // =========================================================================

    /// <summary>
    /// Animation Event: Call at the start of the dragon's leap into the air.
    /// </summary>
    public void AnimEvent_StartLeapWind()
    {
        StartLeapWind();
    }

    /// <summary>
    /// Animation Event: Call to manually stop the leap crimson wind trail.
    /// </summary>
    public void AnimEvent_StopLeapWind()
    {
        StopLeapWind();
    }

    /// <summary>
    /// Animation Event: Call on the exact frame the dragon's claws slam into the ground.
    /// </summary>
    public void AnimEvent_ClawSlamImpact()
    {
        StopLeapWind();
        TriggerClawSlamImpact(impactForwardOffset);
    }

    /// <summary>
    /// Starts Layer 1: Leap Crimson Wind Trail attached to the dragon.
    /// </summary>
    public void StartLeapWind()
    {
        EnsureLeapWindPivot();

        if (_activeLeapWindInstance == null)
        {
            if (leapWindTrailPrefab != null)
            {
                _activeLeapWindInstance = Instantiate(leapWindTrailPrefab, leapWindPivot);
                _activeLeapWindInstance.transform.localPosition = Vector3.zero;
                _activeLeapWindInstance.transform.localRotation = Quaternion.identity;
            }
            else
            {
                _activeLeapWindInstance = CreateFallbackLeapWindObject(leapWindPivot);
            }

            _activeLeapWindSystems = _activeLeapWindInstance.GetComponentsInChildren<ParticleSystem>(true);
        }

        if (_activeLeapWindSystems != null)
        {
            for (int i = 0; i < _activeLeapWindSystems.Length; i++)
            {
                ParticleSystem ps = _activeLeapWindSystems[i];
                if (ps == null) continue;
                var emission = ps.emission;
                emission.enabled = true;
                if (!ps.isPlaying)
                    ps.Play(true);
            }
        }
    }

    /// <summary>
    /// Stops emission of Layer 1 Leap Wind Trail smoothly so existing trails fade out.
    /// </summary>
    public void StopLeapWind()
    {
        if (_activeLeapWindSystems == null) return;

        for (int i = 0; i < _activeLeapWindSystems.Length; i++)
        {
            ParticleSystem ps = _activeLeapWindSystems[i];
            if (ps == null) continue;
            ps.Stop(true, ParticleSystemStopBehavior.StopEmitting);
        }
    }

    /// <summary>
    /// Raycasts downward onto real ground and spawns Layers 2, 3, and 4 (Claw Slash, Bouncing 3D Rocks, Shockwave &amp; Dust).
    /// </summary>
    public void TriggerClawSlamImpact(float forwardOffsetOverride = -1f)
    {
        float fwdOffset = forwardOffsetOverride >= 0f ? forwardOffsetOverride : impactForwardOffset;
        Vector3 horizontalForward = transform.forward;
        horizontalForward.y = 0f;
        if (horizontalForward.sqrMagnitude < 0.0001f)
            horizontalForward = Vector3.forward;
        horizontalForward.Normalize();

        Vector3 targetPoint = transform.position + horizontalForward * fwdOffset;
        Vector3 spawnPos = targetPoint;
        Vector3 groundNormal = Vector3.up;

        if (TryFindGroundPoint(targetPoint, out Vector3 hitPoint, out Vector3 hitNormal))
        {
            spawnPos = hitPoint + hitNormal * groundSurfaceOffset;
            groundNormal = hitNormal;
        }
        else
        {
            spawnPos.y = transform.position.y + groundSurfaceOffset;
        }

        Quaternion alignToGround = Quaternion.FromToRotation(Vector3.up, groundNormal);
        Quaternion spawnRot = alignToGround * Quaternion.LookRotation(horizontalForward, Vector3.up);

        GameObject impactInstance;
        if (clawRockSlamImpactPrefab != null)
        {
            impactInstance = Instantiate(clawRockSlamImpactPrefab, spawnPos, spawnRot);
        }
        else
        {
            impactInstance = CreateFallbackClawSlamObject(spawnPos, spawnRot);
        }

        if (Mathf.Abs(impactScale - 1f) > 0.001f)
        {
            impactInstance.transform.localScale = Vector3.one * impactScale;
        }

        ParticleSystem[] systems = impactInstance.GetComponentsInChildren<ParticleSystem>(true);
        for (int i = 0; i < systems.Length; i++)
        {
            if (systems[i] != null)
                systems[i].Play(true);
        }

        Destroy(impactInstance, Mathf.Max(1.5f, impactDestroyDelay));

        if (enableCameraShake)
        {
            TriggerMicroCameraShake(spawnPos);
        }
    }

    /// <summary>
    /// Full test sequence triggered by Key K: Leap Wind Trail -> Downward Claw Slam &amp; Bouncing Rocks.
    /// </summary>
    public void TriggerFullTestLeapSlam()
    {
        if (_testSequenceCoroutine != null)
            StopCoroutine(_testSequenceCoroutine);

        _testSequenceCoroutine = StartCoroutine(CoTestLeapClawSlam());
    }

    private IEnumerator CoTestLeapClawSlam()
    {
        StartLeapWind();
        if (testLeapLeadTime > 0f)
            yield return new WaitForSeconds(testLeapLeadTime);

        StopLeapWind();
        TriggerClawSlamImpact(impactForwardOffset);
        _testSequenceCoroutine = null;
    }

    // =========================================================================
    // AUTO-ANIMATOR SYNC (READ-ONLY FBX SUPPORT)
    // =========================================================================

    private void UpdateAutoAnimatorSync()
    {
        if (autoSyncRules == null || autoSyncRules.Count == 0) return;
        if (IsOwnerNpcDisengaged())
        {
            for (int i = 0; i < autoSyncRules.Count; i++)
            {
                AutoAnimSyncRule rule = autoSyncRules[i];
                if (rule == null) continue;
                if (rule.wasInState && rule.action == LeapClawSyncAction.StartLeapWind)
                    StopLeapWind();
                rule.wasInState = false;
                rule.lastTriggeredLoop = -1;
            }
            return;
        }

        for (int i = 0; i < autoSyncRules.Count; i++)
        {
            AutoAnimSyncRule rule = autoSyncRules[i];
            if (rule == null || string.IsNullOrEmpty(rule.stateName)) continue;
            if (rule.layerIndex < 0 || rule.layerIndex >= targetAnimator.layerCount) continue;

            AnimatorStateInfo stateInfo = targetAnimator.GetCurrentAnimatorStateInfo(rule.layerIndex);
            bool inState = stateInfo.IsName(rule.stateName) ||
                           stateInfo.IsName("Base Layer." + rule.stateName);

            if (!inState && targetAnimator.IsInTransition(rule.layerIndex))
            {
                AnimatorStateInfo nextInfo = targetAnimator.GetNextAnimatorStateInfo(rule.layerIndex);
                if (nextInfo.IsName(rule.stateName) || nextInfo.IsName("Base Layer." + rule.stateName))
                {
                    stateInfo = nextInfo;
                    inState = true;
                }
            }

            if (!inState)
            {
                if (rule.wasInState && rule.action == LeapClawSyncAction.StartLeapWind)
                {
                    StopLeapWind();
                }
                rule.wasInState = false;
                rule.lastTriggeredLoop = -1;
                continue;
            }

            rule.wasInState = true;
            float normTime = stateInfo.normalizedTime;
            int currentLoop = Mathf.FloorToInt(normTime);
            float loopFraction = normTime - currentLoop;

            if (loopFraction >= rule.triggerNormalizedTime && rule.lastTriggeredLoop != currentLoop)
            {
                rule.lastTriggeredLoop = currentLoop;
                switch (rule.action)
                {
                    case LeapClawSyncAction.StartLeapWind:
                        StartLeapWind();
                        break;
                    case LeapClawSyncAction.StopLeapWind:
                        StopLeapWind();
                        break;
                    case LeapClawSyncAction.TriggerClawSlamImpact:
                        StopLeapWind();
                        TriggerClawSlamImpact(rule.customForwardOffset);
                        break;
                }
            }
        }
    }

    // =========================================================================
    // GROUND RAYCAST & MICRO CAMERA SHAKE
    // =========================================================================

    private bool TryFindGroundPoint(Vector3 referencePoint, out Vector3 hitPoint, out Vector3 hitNormal)
    {
        Vector3 rayOrigin = referencePoint + Vector3.up * raycastStartHeight;
        RaycastHit[] hits = Physics.RaycastAll(rayOrigin, Vector3.down, raycastMaxDistance, groundLayerMask, QueryTriggerInteraction.Ignore);

        float closestDist = float.MaxValue;
        bool found = false;
        hitPoint = referencePoint;
        hitNormal = Vector3.up;

        for (int i = 0; i < hits.Length; i++)
        {
            Collider col = hits[i].collider;
            if (col == null || IsSelfCollider(col)) continue;

            if (hits[i].distance < closestDist)
            {
                closestDist = hits[i].distance;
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

    private void TriggerMicroCameraShake(Vector3 impactWorldPos)
    {
        Camera cam = Camera.main;
        if (cam == null) return;

        float dist = Vector3.Distance(cam.transform.position, impactWorldPos);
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
            Vector3 randomOffset = UnityEngine.Random.insideUnitSphere * (strength * decay * decay);
            randomOffset.z *= 0.35f;
            _appliedShakeOffset = randomOffset;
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
        {
            cam.transform.localPosition -= _appliedShakeOffset;
        }
        _appliedShakeOffset = Vector3.zero;
    }

    private void EnsureLeapWindPivot()
    {
        if (leapWindPivot != null) return;

        Transform existing = transform.Find("Pivot_LeapCrimsonWind");
        if (existing != null)
        {
            leapWindPivot = existing;
            return;
        }

        GameObject pivotObj = new GameObject("Pivot_LeapCrimsonWind");
        pivotObj.transform.SetParent(transform, false);
        pivotObj.transform.localPosition = leapWindLocalOffset;
        pivotObj.transform.localRotation = Quaternion.identity;
        leapWindPivot = pivotObj.transform;
    }

    // =========================================================================
    // DUAL INPUT SYSTEM SUPPORT (NEW INPUT SYSTEM + LEGACY INPUT)
    // =========================================================================

    private static bool IsKeyPressedDown(KeyCode keyCode)
    {
        bool pressed = false;
#if ENABLE_INPUT_SYSTEM
        Keyboard kb = Keyboard.current;
        if (kb != null && TryConvertKeyCode(keyCode, out Key inputKey))
        {
            if (kb[inputKey].wasPressedThisFrame)
                pressed = true;
        }
#endif
#if ENABLE_LEGACY_INPUT_MANAGER
        if (!pressed && Input.GetKeyDown(keyCode))
            pressed = true;
#endif
        return pressed;
    }

#if ENABLE_INPUT_SYSTEM
    private static bool TryConvertKeyCode(KeyCode kc, out Key key)
    {
        switch (kc)
        {
            case KeyCode.K: key = Key.K; return true;
            case KeyCode.J: key = Key.J; return true;
            case KeyCode.L: key = Key.L; return true;
            case KeyCode.T: key = Key.T; return true;
            case KeyCode.Q: key = Key.Q; return true;
            case KeyCode.E: key = Key.E; return true;
            case KeyCode.R: key = Key.R; return true;
            case KeyCode.F: key = Key.F; return true;
            case KeyCode.G: key = Key.G; return true;
            case KeyCode.Space: key = Key.Space; return true;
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
    // RUNTIME PROCEDURAL FALLBACK (GUARANTEES PLAY-MODE VISUALS EVEN WITHOUT PREFABS)
    // =========================================================================

    private GameObject CreateFallbackLeapWindObject(Transform parent)
    {
        GameObject root = new GameObject("VFX_LeapCrimsonWind_RuntimeFallback");
        root.transform.SetParent(parent, false);

        ParticleSystem ps = root.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var main = ps.main;
        main.duration = 1f;
        main.loop = true;
        main.startLifetime = new ParticleSystem.MinMaxCurve(0.22f, 0.36f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(7f, 12f);
        main.startSize = new ParticleSystem.MinMaxCurve(0.18f, 0.35f);
        main.startColor = new Color(1f * 4.4f, 0.18f * 4.4f, 0.05f * 4.4f, 1f);
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.playOnAwake = false;

        var emission = ps.emission;
        emission.rateOverTime = 55f;

        var shape = ps.shape;
        shape.shapeType = ParticleSystemShapeType.Sphere;
        shape.radius = 1.15f;

        var renderer = ps.GetComponent<ParticleSystemRenderer>();
        renderer.renderMode = ParticleSystemRenderMode.Stretch;
        renderer.velocityScale = 0.05f;
        renderer.lengthScale = 4.5f;
        renderer.material = CreateRuntimeParticleMaterial(true, Color.white);

        return root;
    }

    private GameObject CreateFallbackClawSlamObject(Vector3 pos, Quaternion rot)
    {
        GameObject root = new GameObject("VFX_ClawRockSlam_RuntimeFallback");
        root.transform.SetPositionAndRotation(pos, rot);

        // Layer 3 fallback: Bouncing rocks
        GameObject rocksObj = new GameObject("L3_Secondary_BouncingRocks");
        rocksObj.transform.SetParent(root.transform, false);
        ParticleSystem ps = rocksObj.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var main = ps.main;
        main.duration = 2.5f;
        main.loop = false;
        main.startLifetime = new ParticleSystem.MinMaxCurve(1.6f, 2.5f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(6.5f, 12.5f);
        main.startSize = new ParticleSystem.MinMaxCurve(0.24f, 0.56f);
        main.startRotation3D = true;
        main.startRotationX = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
        main.startRotationY = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
        main.startRotationZ = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
        main.gravityModifier = 2.2f;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.playOnAwake = false;

        var emission = ps.emission;
        emission.rateOverTime = 0f;
        emission.SetBursts(new[] { new ParticleSystem.Burst(0f, 20) });

        var shape = ps.shape;
        shape.shapeType = ParticleSystemShapeType.Cone;
        shape.angle = 48f;
        shape.radius = 0.65f;
        shape.rotation = new Vector3(-90f, 0f, 0f);

        var collision = ps.collision;
        collision.enabled = true;
        collision.type = ParticleSystemCollisionType.World;
        collision.mode = ParticleSystemCollisionMode.Collision3D;
        collision.bounce = new ParticleSystem.MinMaxCurve(0.45f, 0.68f);
        collision.dampen = new ParticleSystem.MinMaxCurve(0.15f, 0.30f);

        var rotOverLife = ps.rotationOverLifetime;
        rotOverLife.enabled = true;
        rotOverLife.separateAxes = true;
        rotOverLife.x = new ParticleSystem.MinMaxCurve(-5f, 5f);
        rotOverLife.y = new ParticleSystem.MinMaxCurve(-5f, 5f);
        rotOverLife.z = new ParticleSystem.MinMaxCurve(-5f, 5f);

        var renderer = ps.GetComponent<ParticleSystemRenderer>();
        renderer.renderMode = ParticleSystemRenderMode.Mesh;
        renderer.mesh = CreateRuntimeJaggedRockMesh();
        Shader litShader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
        Material rockMat = new Material(litShader);
        rockMat.color = new Color(0.32f, 0.27f, 0.24f, 1f);
        renderer.material = rockMat;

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
        mat.renderQueue = 3000;
        return mat;
    }

    private static Mesh CreateRuntimeJaggedRockMesh()
    {
        Mesh mesh = new Mesh { name = "Runtime_JaggedGroundRock" };
        Vector3[] verts = new Vector3[]
        {
            new Vector3( 0.00f,  0.58f,  0.04f),
            new Vector3( 0.52f,  0.16f,  0.12f),
            new Vector3( 0.14f,  0.10f,  0.56f),
            new Vector3(-0.48f,  0.22f,  0.22f),
            new Vector3(-0.36f,  0.12f, -0.44f),
            new Vector3( 0.34f,  0.20f, -0.42f),
            new Vector3( 0.02f, -0.52f, -0.05f),
            new Vector3( 0.30f, -0.34f,  0.34f)
        };
        int[] tris = new int[]
        {
            0,2,1, 0,3,2, 0,4,3, 0,5,4, 0,1,5,
            1,2,7, 2,3,7, 3,4,6, 4,5,6, 5,1,6,
            1,7,6, 3,6,7
        };
        mesh.vertices = verts;
        mesh.triangles = tris;
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        return mesh;
    }
}
