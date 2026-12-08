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
/// AAA Boss VFX System: Necromantic Skull Circle &amp; Erupting Light Pillar VFX (4 Layers)
/// Designed for Boss "Lord of the Death" ("Charge") in Unity 6 (URP).
/// Features:
/// - Tracks latest Player position via Tag "Player" and raycasts to real ground
/// - Spawns 8-skull green magic circle under Player's feet, then erupts dual counter-rotating 3D light pillars at 0.60s
/// - Delayed MicroCameraShake synced to 0.60s pillar eruption
/// - Auto-Animator Sync for Read-Only FBX clips (default: "Charge" @ 0.25 normalizedTime)
/// - Dual Input System hotkey [N] + Bottom-Left OnGUI HUD + Full 4-Layer Runtime Fallback
/// </summary>
public class MMOLordOfDeathNecroPillarVFX : MonoBehaviour
{
    [Serializable]
    public class ChargeAnimSyncRule
    {
        [Tooltip("Exact Animator State Name (e.g. 'Charge', 'Casting Attack')")]
        public string animatorStateName = "Charge";

        [Tooltip("Animator Layer Index (default 0 = Base Layer)")]
        public int layerIndex = 0;

        [Tooltip("Normalized time (0.0 - 1.0) to conjure the green skull circle under Player")]
        [Range(0f, 1f)]
        public float triggerNormalizedTime = 0.25f;

        [NonSerialized] public int lastTriggeredLoop = -1;
        [NonSerialized] public bool wasInState = false;
    }

    [Header("1. Prefab & Player Target")]
    [Tooltip("4-Layer Necromantic Skull Circle & Erupting Pillar Prefab (VFX_LordOfDeath_NecroSkullPillar.prefab)")]
    public GameObject necroSkullPillarPrefab;

    [Tooltip("Auto-detected via Tag 'Player'. If null, spawns ahead of Lord of the Death.")]
    public Transform playerTarget;

    [Tooltip("Fallback distance in front of Lord of the Death if no 'Player' object exists in scene")]
    public float fallbackForwardDistance = 6.5f;

    [Header("2. Ground Raycast & Scale")]
    public LayerMask groundLayer = ~(1 << 2);
    public float raycastUpOffset = 6.0f;
    public float raycastMaxDistance = 24.0f;
    public float groundSurfaceOffset = 0.05f;
    public float pillarVfxScale = 1.0f;
    public float vfxDestroyDelay = 3.2f;

    [Header("3. Delayed Eruption Camera Shake")]
    public bool enableCameraShake = true;
    public float pillarEruptionDelay = 0.60f;
    public float shakeDuration = 0.36f;
    public float shakeMagnitude = 0.28f;
    public float shakeMaxDistance = 42f;

    [Header("4. Auto-Animator Sync (Read-Only FBX Support)")]
    public Animator targetAnimator;
    public bool enableAutoAnimatorSync = true;
    public List<ChargeAnimSyncRule> chargeSyncRules = new List<ChargeAnimSyncRule>
    {
        new ChargeAnimSyncRule
        {
            animatorStateName = "Casting Attack",
            layerIndex = 0,
            triggerNormalizedTime = 0.25f
        }
    };

    [Header("5. Live Scythe Blade Trail (StaffHand / SM_Staff)")]
    public bool enableScytheBladeTrail = true;
    public float scytheTrailTime = 0.26f;
    public float scytheTrailWidth = 0.42f;
    public Color scytheTrailStartColor = new Color(0.55f * 4.5f, 1f * 4.5f, 0.68f * 4.5f, 1f);
    public Color scytheTrailEndColor = new Color(0.05f * 2.5f, 0.85f * 2.5f, 0.24f * 2.5f, 0f);

    [Header("6. Test Controls & Bottom-Left OnGUI HUD")]
    public bool enableTestHotkey = true;
    public KeyCode testCastKey = KeyCode.N;
    public bool showDebugHUD = true;

    // Runtime state
    private Collider[] _selfColliders;
    private Coroutine _shakeCoroutine;
    private Vector3 _appliedShakeOffset = Vector3.zero;
    private int _castCount;
    private string _statusText = "Standby";
    private TrailRenderer _scytheTrail;
    private float _scytheTrailForceTimer;

    // =========================================================================
    // AUTO-BOOTSTRAP FOR LORD OF THE DEATH IN PLAY MODE
    // =========================================================================

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void RegisterLordAutoBootstrap()
    {
        SceneManager.sceneLoaded -= OnSceneLoadedAttachLordVFX;
        SceneManager.sceneLoaded += OnSceneLoadedAttachLordVFX;
        AttachToLordsInActiveScene();
    }

    private static void OnSceneLoadedAttachLordVFX(Scene scene, LoadSceneMode mode)
    {
        AttachToLordsInActiveScene();
    }

    private static void AttachToLordsInActiveScene()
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

            if (!goName.Contains("lord") && !goName.Contains("necromancer") && ctrlName != "lord") continue;

            if (anim.GetComponent<MMOLordOfDeathNecroPillarVFX>() == null)
            {
                anim.gameObject.AddComponent<MMOLordOfDeathNecroPillarVFX>();
                Debug.Log($"[MMOLordOfDeathNecroPillarVFX] Auto-attached Necro Skull Pillar VFX to '{anim.gameObject.name}'. Press N to test.");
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

        // Auto-migrate legacy serialized "Charge" rule -> "Casting Attack"
        MigrateLegacyChargeRules();

        _selfColliders = GetComponentsInChildren<Collider>(true);
        TryFindPlayerTarget();

        if (enableScytheBladeTrail)
            EnsureScytheBladeTrail();
    }

    private void MigrateLegacyChargeRules()
    {
        if (chargeSyncRules == null || chargeSyncRules.Count == 0)
        {
            chargeSyncRules = new List<ChargeAnimSyncRule>
            {
                new ChargeAnimSyncRule
                {
                    animatorStateName = "Casting Attack",
                    layerIndex = 0,
                    triggerNormalizedTime = 0.25f
                }
            };
            return;
        }

        bool hasCastingRule = false;
        for (int i = 0; i < chargeSyncRules.Count; i++)
        {
            if (chargeSyncRules[i] != null &&
                string.Equals(chargeSyncRules[i].animatorStateName, "Casting Attack", StringComparison.OrdinalIgnoreCase))
            {
                hasCastingRule = true;
                break;
            }
        }

        if (!hasCastingRule)
        {
            for (int i = 0; i < chargeSyncRules.Count; i++)
            {
                if (chargeSyncRules[i] != null &&
                    string.Equals(chargeSyncRules[i].animatorStateName, "Charge", StringComparison.OrdinalIgnoreCase))
                {
                    chargeSyncRules[i].animatorStateName = "Casting Attack";
                }
            }
        }
    }

    private void Update()
    {
        if (enableAutoAnimatorSync && targetAnimator != null)
        {
            UpdateAutoAnimatorSync();
        }

        if (enableScytheBladeTrail)
        {
            UpdateScytheBladeTrail();
        }

        if (enableTestHotkey && WasKeyPressedDown(testCastKey))
        {
            _scytheTrailForceTimer = 0.75f;
            AnimEvent_CastNecroPillar();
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

        float width = 390f;
        float height = 108f;
        Rect panel = new Rect(14f, Screen.height - height - 14f, width, height);

        GUI.color = new Color(0.02f, 0.11f, 0.05f, 0.82f);
        GUI.Box(panel, GUIContent.none);
        GUI.color = Color.white;

        GUILayout.BeginArea(new Rect(panel.x + 10f, panel.y + 8f, panel.width - 20f, panel.height - 16f));
        GUIStyle title = new GUIStyle(GUI.skin.label) { fontStyle = FontStyle.Bold };
        title.normal.textColor = new Color(0.32f, 1f, 0.56f);
        GUILayout.Label($"[Lord of the Death] Necro Skull Circle & Pillar VFX", title);

        string targetLabel = playerTarget != null ? $"Player ({playerTarget.name})" : "No 'Player' Tag (Front Fallback)";
        GUILayout.Label($"เป้าหมาย: {targetLabel}");
        GUILayout.Label($"สถานะ: {_statusText} | ร่ายไปแล้ว: {_castCount} ครั้ง");
        GUILayout.Label($"ปุ่มทดสอบ: กด [{testCastKey}] (ซิงก์ท่า Casting Attack @ 0.25 อัตโนมัติ)");
        GUILayout.EndArea();
    }
#endif

    // =========================================================================
    // PUBLIC API & ANIMATION EVENT
    // =========================================================================

    /// <summary>
    /// Animation Event or AI callback: spawns the green skull circle &amp; erupting pillar at latest Player position.
    /// </summary>
    public void AnimEvent_CastNecroPillar()
    {
        SpawnNecroCircleAtLatestPlayerPos();
    }

    public void SpawnNecroCircleAtLatestPlayerPos()
    {
        if (playerTarget == null)
            TryFindPlayerTarget();

        Vector3 targetWorldPos;
        if (playerTarget != null)
        {
            targetWorldPos = playerTarget.position;
        }
        else
        {
            Vector3 flatFwd = transform.forward;
            flatFwd.y = 0f;
            if (flatFwd.sqrMagnitude < 0.0001f) flatFwd = Vector3.forward;
            targetWorldPos = transform.position + flatFwd.normalized * fallbackForwardDistance;
        }

        Vector3 spawnPos = targetWorldPos;
        Vector3 groundNormal = Vector3.up;

        if (TryRaycastGround(targetWorldPos, out Vector3 hitPt, out Vector3 hitNorm))
        {
            spawnPos = hitPt + hitNorm * groundSurfaceOffset;
            groundNormal = hitNorm;
        }
        else
        {
            spawnPos.y = targetWorldPos.y + groundSurfaceOffset;
        }

        Quaternion rot = Quaternion.FromToRotation(Vector3.up, groundNormal);
        GameObject instance = necroSkullPillarPrefab != null
            ? Instantiate(necroSkullPillarPrefab, spawnPos, rot)
            : CreateRuntimeNecroPillarFallback(spawnPos, rot);

        if (Mathf.Abs(pillarVfxScale - 1f) > 0.001f)
            instance.transform.localScale = Vector3.one * pillarVfxScale;

        ParticleSystem[] systems = instance.GetComponentsInChildren<ParticleSystem>(true);
        for (int i = 0; i < systems.Length; i++)
        {
            if (systems[i] != null)
            {
                systems[i].Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                systems[i].Play(true);
            }
        }

        Destroy(instance, Mathf.Max(2.2f, vfxDestroyDelay));

        _castCount++;
        _statusText = "Skull Circle Conjured -> Pillar Erupting!";

        if (enableCameraShake)
            StartCoroutine(DelayedPillarShakeRoutine(spawnPos));
    }

    // =========================================================================
    // PLAYER LOOKUP, GROUND RAYCAST & AUTO-ANIMATOR SYNC
    // =========================================================================

    private void TryFindPlayerTarget()
    {
        try
        {
            GameObject playerGo = GameObject.FindGameObjectWithTag("Player");
            if (playerGo != null)
                playerTarget = playerGo.transform;
        }
        catch (UnityException)
        {
            // Tag "Player" not defined in project
        }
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
            if (col == null) continue;
            if (IsSelfOrPlayerCollider(col)) continue;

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

    private bool IsSelfOrPlayerCollider(Collider col)
    {
        if (col == null) return false;
        if (col.transform.IsChildOf(transform)) return true;
        if (playerTarget != null && col.transform.IsChildOf(playerTarget)) return true;
        if (_selfColliders != null)
        {
            for (int i = 0; i < _selfColliders.Length; i++)
                if (_selfColliders[i] == col) return true;
        }
        return false;
    }

    private void UpdateAutoAnimatorSync()
    {
        if (chargeSyncRules == null || chargeSyncRules.Count == 0) return;

        for (int i = 0; i < chargeSyncRules.Count; i++)
        {
            ChargeAnimSyncRule rule = chargeSyncRules[i];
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
                SpawnNecroCircleAtLatestPlayerPos();
            }
        }
    }

    // =========================================================================
    // LIVE SCYTHE BLADE TRAIL (ATTACHED TO SM_Staff / StaffHand)
    // =========================================================================

    private void EnsureScytheBladeTrail()
    {
        if (_scytheTrail != null) return;

        Transform scytheAnchor = FindScytheTipAnchor();
        if (scytheAnchor == null) return;

        Transform existing = scytheAnchor.Find("VFX_ScytheBladeTrail");
        if (existing != null)
        {
            _scytheTrail = existing.GetComponent<TrailRenderer>();
            if (_scytheTrail != null) return;
        }

        GameObject trailGo = new GameObject("VFX_ScytheBladeTrail");
        trailGo.transform.SetParent(scytheAnchor, false);

        // Place at the outer blade tip of SM_Staff (or offset if fallback hand bone)
        Renderer staffRen = scytheAnchor.GetComponentInChildren<Renderer>();
        if (staffRen != null)
        {
            Bounds b = staffRen.bounds;
            // Pick the farthest corner along the staff's upper/blade end
            Vector3 tipWorld = b.center + scytheAnchor.up * (b.extents.magnitude * 0.65f);
            trailGo.transform.position = tipWorld;
        }
        else
        {
            trailGo.transform.localPosition = new Vector3(0f, 1.35f, 0f);
        }

        _scytheTrail = trailGo.AddComponent<TrailRenderer>();
        _scytheTrail.time = scytheTrailTime;
        _scytheTrail.minVertexDistance = 0.05f;
        _scytheTrail.widthCurve = new AnimationCurve(
            new Keyframe(0f, scytheTrailWidth),
            new Keyframe(0.45f, scytheTrailWidth * 0.55f),
            new Keyframe(1f, 0f));

        Gradient tg = new Gradient();
        tg.SetKeys(
            new[]
            {
                new GradientColorKey(new Color(0.75f, 1f, 0.82f), 0f),
                new GradientColorKey(new Color(0.14f, 0.95f, 0.34f), 0.45f),
                new GradientColorKey(new Color(0.02f, 0.45f, 0.14f), 1f)
            },
            new[]
            {
                new GradientAlphaKey(0.95f, 0f),
                new GradientAlphaKey(0.65f, 0.50f),
                new GradientAlphaKey(0f, 1f)
            });
        _scytheTrail.colorGradient = tg;
        _scytheTrail.material = CreateRuntimeParticleMaterial(true, scytheTrailStartColor, null);
        _scytheTrail.shadowCastingMode = ShadowCastingMode.Off;
        _scytheTrail.receiveShadows = false;
        _scytheTrail.emitting = false;
    }

    private Transform FindScytheTipAnchor()
    {
        Transform[] all = GetComponentsInChildren<Transform>(true);
        for (int i = 0; i < all.Length; i++)
        {
            if (all[i] != transform && all[i].name.IndexOf("SM_Staff", StringComparison.OrdinalIgnoreCase) >= 0)
                return all[i];
        }
        for (int i = 0; i < all.Length; i++)
        {
            if (all[i] != transform && all[i].name.IndexOf("StaffHand", StringComparison.OrdinalIgnoreCase) >= 0)
                return all[i];
        }
        if (targetAnimator != null && targetAnimator.isHuman)
        {
            Transform rh = targetAnimator.GetBoneTransform(HumanBodyBones.RightHand);
            if (rh != null) return rh;
        }
        return null;
    }

    private void UpdateScytheBladeTrail()
    {
        if (_scytheTrail == null)
            EnsureScytheBladeTrail();
        if (_scytheTrail == null) return;

        bool shouldEmit = false;
        if (_scytheTrailForceTimer > 0f)
        {
            _scytheTrailForceTimer -= Time.deltaTime;
            shouldEmit = true;
        }
        else if (targetAnimator != null && targetAnimator.isActiveAndEnabled && targetAnimator.runtimeAnimatorController != null)
        {
            AnimatorStateInfo info = targetAnimator.GetCurrentAnimatorStateInfo(0);
            if (IsScytheSwingState(info))
            {
                shouldEmit = true;
            }
            else if (targetAnimator.IsInTransition(0))
            {
                AnimatorStateInfo next = targetAnimator.GetNextAnimatorStateInfo(0);
                if (IsScytheSwingState(next)) shouldEmit = true;
            }
        }

        if (_scytheTrail.emitting != shouldEmit)
            _scytheTrail.emitting = shouldEmit;
    }

    private static bool IsScytheSwingState(AnimatorStateInfo info)
    {
        return info.IsName("Attack Melee") || info.IsName("Base Layer.Attack Melee")
            || info.IsName("Attack1") || info.IsName("Base Layer.Attack1")
            || info.IsName("Charge Attack") || info.IsName("Base Layer.Charge Attack")
            || info.IsName("Casting Attack") || info.IsName("Base Layer.Casting Attack")
            || info.IsName("Attack_01") || info.IsName("Base Layer.Attack_01")
            || info.IsName("Attack_02") || info.IsName("Base Layer.Attack_02")
            || info.IsName("Attack_03") || info.IsName("Base Layer.Attack_03")
            || info.IsName("Skill_Cast") || info.IsName("Base Layer.Skill_Cast")
            || info.IsName("Skill_Release") || info.IsName("Base Layer.Skill_Release");
    }

    // =========================================================================
    // DELAYED PILLAR ERUPTION CAMERA SHAKE & DUAL INPUT
    // =========================================================================

    private IEnumerator DelayedPillarShakeRoutine(Vector3 impactPos)
    {
        if (pillarEruptionDelay > 0f)
            yield return new WaitForSeconds(pillarEruptionDelay);

        Camera cam = Camera.main;
        if (cam == null) yield break;

        float dist = Vector3.Distance(cam.transform.position, impactPos);
        if (dist > shakeMaxDistance) yield break;

        float strength = shakeMagnitude * Mathf.Clamp01(1f - (dist / Mathf.Max(0.01f, shakeMaxDistance)));
        if (strength <= 0.001f) yield break;

        if (_shakeCoroutine != null)
        {
            StopCoroutine(_shakeCoroutine);
            ResetCameraShakeOffset();
        }

        _shakeCoroutine = StartCoroutine(CoMicroShake(cam, shakeDuration, strength));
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
        if (kc == KeyCode.N) { key = Key.N; return true; }
        if (Enum.TryParse(kc.ToString(), true, out Key parsed)) { key = parsed; return true; }
        key = Key.None;
        return false;
    }
#endif

    // =========================================================================
    // PROCEDURAL 3D LIGHT PILLAR MESH (36 SEGMENTS, 5 RINGS, HEIGHT 9.5, VERTEX ALPHA FADE)
    // =========================================================================

    public static Mesh CreateNecroLightPillar3DMesh(string meshName = "Mesh_NecroLightPillar3D", int segments = 36, float height = 24.0f)
    {
        // Straight vertical cylindrical column shooting straight up into the sky (uniform radius = 1.0)
        float[] ringY = { 0f, height * 0.08f, height * 0.45f, height * 0.82f, height };
        float[] ringR = { 1.0f, 1.0f, 1.0f, 1.0f, 1.0f };
        float[] ringA = { 0.0f, 1.0f, 0.96f, 0.65f, 0.0f };
        float[] ringV = { 0.0f, 0.12f, 0.50f, 0.85f, 1.0f };

        int cols = segments + 1;
        int rows = ringY.Length;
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
                verts[idx] = new Vector3(Mathf.Cos(ang) * ringR[r], ringY[r], Mathf.Sin(ang) * ringR[r]);
                uvs[idx] = new Vector2(u * 2f, ringV[r]);
                colors[idx] = new Color(1f, 1f, 1f, ringA[r]);
            }
        }

        int t = 0;
        for (int r = 0; r < rows - 1; r++)
        {
            for (int c = 0; c < segments; c++)
            {
                int a = r * cols + c;
                int b = a + 1;
                int d = (r + 1) * cols + c;
                int e = d + 1;

                tris[t++] = a; tris[t++] = d; tris[t++] = b;
                tris[t++] = b; tris[t++] = d; tris[t++] = e;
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
    // PROCEDURAL 8-SKULL MAGIC CIRCLE TEXTURE (SHARED BY RUNTIME & GENERATOR)
    // =========================================================================

    public static Texture2D GenerateNecroSkullMagicCircleTexture(int size)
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
                float ang = Mathf.Atan2(dy, dx);

                if (r > 1f)
                {
                    px[y * size + x] = Color.clear;
                    continue;
                }

                // 3 Concentric Magic Rings
                float ring1 = Mathf.Pow(Mathf.Clamp01(1f - Mathf.Abs(r - 0.92f) / 0.032f), 2.0f);
                float ring2 = Mathf.Pow(Mathf.Clamp01(1f - Mathf.Abs(r - 0.62f) / 0.026f), 2.0f);
                float ring3 = Mathf.Pow(Mathf.Clamp01(1f - Mathf.Abs(r - 0.36f) / 0.024f), 2.0f);

                // 8-Pointed Necromantic Star inside center ring
                float starVal = 0f;
                if (r < 0.62f)
                {
                    float a1 = Mathf.Abs(Mathf.Cos(ang * 2f));
                    float a2 = Mathf.Abs(Mathf.Cos((ang + Mathf.PI * 0.25f) * 2f));
                    float starR1 = 0.22f + 0.36f * Mathf.Pow(a1, 1.8f);
                    float starR2 = 0.22f + 0.36f * Mathf.Pow(a2, 1.8f);
                    float s1 = Mathf.Pow(Mathf.Clamp01(1f - Mathf.Abs(r - starR1) / 0.024f), 2.0f);
                    float s2 = Mathf.Pow(Mathf.Clamp01(1f - Mathf.Abs(r - starR2) / 0.024f), 2.0f);
                    starVal = Mathf.Max(s1, s2) * 0.9f;
                }

                // 8 Procedural Skulls placed evenly around the outer ring (radius = 0.77)
                float skullVal = 0f;
                float skullRingR = 0.77f;
                for (int s = 0; s < 8; s++)
                {
                    float sa = s * (Mathf.PI * 2f / 8f);
                    float cx = Mathf.Cos(sa) * skullRingR;
                    float cy = Mathf.Sin(sa) * skullRingR;

                    // Local skull coordinates rotated so skull upright faces outward
                    float rx = dx - cx;
                    float ry = dy - cy;
                    float cosS = Mathf.Cos(-sa + Mathf.PI * 0.5f);
                    float sinS = Mathf.Sin(-sa + Mathf.PI * 0.5f);
                    float lx = (rx * cosS - ry * sinS) / 0.115f; // normalized skull local X
                    float ly = (rx * sinS + ry * cosS) / 0.115f; // normalized skull local Y (+Y = top of cranium)

                    if (lx * lx + ly * ly < 1.6f)
                    {
                        // Medallion frame ring around each skull
                        float lr = Mathf.Sqrt(lx * lx + ly * ly);
                        float medallion = Mathf.Pow(Mathf.Clamp01(1f - Mathf.Abs(lr - 1.02f) / 0.12f), 2.0f) * 0.85f;

                        // Cranium (upper oval) + Jaw (lower narrower rectangle/rounded chin)
                        float craniumDist = Mathf.Sqrt((lx / 0.72f) * (lx / 0.72f) + ((ly - 0.18f) / 0.62f) * ((ly - 0.18f) / 0.62f));
                        float cranium = Mathf.Clamp01((1f - craniumDist) * 7f);

                        float jawMask = (Mathf.Abs(lx) < 0.44f && ly < 0.08f && ly > -0.72f) ? 1f : 0f;
                        float skullSilhouette = Mathf.Clamp01(cranium + jawMask);

                        // Carve 2 hollow eye sockets
                        float eyeL = Mathf.Sqrt(((lx + 0.28f) / 0.20f) * ((lx + 0.28f) / 0.20f) + ((ly - 0.10f) / 0.18f) * ((ly - 0.10f) / 0.18f));
                        float eyeR = Mathf.Sqrt(((lx - 0.28f) / 0.20f) * ((lx - 0.28f) / 0.20f) + ((ly - 0.10f) / 0.18f) * ((ly - 0.10f) / 0.18f));
                        float eyesCut = (eyeL < 1f || eyeR < 1f) ? 1f : 0f;

                        // Carve inverted-V nasal cavity
                        float noseCut = (Mathf.Abs(lx) < 0.11f && ly < -0.06f && ly > -0.32f) ? 1f : 0f;

                        // Carve vertical teeth gaps on jaw
                        float teethCut = (ly < -0.38f && ly > -0.70f && (Mathf.Abs(lx) < 0.035f || Mathf.Abs(Mathf.Abs(lx) - 0.20f) < 0.035f)) ? 1f : 0f;

                        float carvedSkull = Mathf.Clamp01(skullSilhouette - eyesCut - noseCut - teethCut);
                        skullVal = Mathf.Max(skullVal, Mathf.Max(medallion, carvedSkull));
                    }
                }

                float runeGlow = Mathf.Clamp01(1f - r) * 0.16f;
                float alpha = Mathf.Clamp01(Mathf.Max(Mathf.Max(ring1, ring2), Mathf.Max(ring3, Mathf.Max(starVal, skullVal))) + runeGlow);
                px[y * size + x] = new Color(0.72f, 1f, 0.80f, alpha);
            }
        }

        tex.SetPixels(px);
        tex.Apply();
        return tex;
    }

    // =========================================================================
    // RUNTIME 4-LAYER FALLBACK (WORKS EVEN BEFORE CLICKING MENU 30)
    // =========================================================================

    private static Texture2D _rtSkullCircleTex;
    private static Mesh _rtPillarMesh;

    private GameObject CreateRuntimeNecroPillarFallback(Vector3 pos, Quaternion rot)
    {
        GameObject root = new GameObject("VFX_NecroSkullPillar_RuntimeFallback");
        root.transform.SetPositionAndRotation(pos, rot);

        if (_rtSkullCircleTex == null) _rtSkullCircleTex = GenerateNecroSkullMagicCircleTexture(256);
        if (_rtPillarMesh == null) _rtPillarMesh = CreateNecroLightPillar3DMesh("Runtime_NecroPillar");

        Material circleMat = CreateRuntimeParticleMaterial(true, Color.white, _rtSkullCircleTex);
        Material pillarMat = CreateRuntimeParticleMaterial(true, new Color(0.55f, 1f, 0.65f, 1f), null);

        // Layer 1: Green Skull Magic Circle
        GameObject l1 = new GameObject("L1_Anticipation_GreenSkullCircle");
        l1.transform.SetParent(root.transform, false);
        ParticleSystem ps1 = l1.AddComponent<ParticleSystem>();
        ps1.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var m1 = ps1.main;
        m1.duration = 1.80f; m1.loop = false; m1.playOnAwake = false; m1.startLifetime = 1.75f; m1.startSpeed = 0f; m1.startSize = 4.6f;
        m1.startColor = new Color(0.18f * 4.2f, 1f * 4.2f, 0.36f * 4.2f, 1f);
        var em1 = ps1.emission; em1.rateOverTime = 0f; em1.SetBursts(new[] { new ParticleSystem.Burst(0f, 1) });
        var sh1 = ps1.shape; sh1.enabled = false;
        var rot1 = ps1.rotationOverLifetime; rot1.enabled = true; rot1.separateAxes = true;
        rot1.y = 75f * Mathf.Deg2Rad; rot1.z = 75f * Mathf.Deg2Rad;
        var ren1 = ps1.GetComponent<ParticleSystemRenderer>();
        ren1.renderMode = ParticleSystemRenderMode.HorizontalBillboard; ren1.material = circleMat;

        // Layer 2A: Violent Sky-Piercing Outer Necro Pillar at 0.60s
        GameObject l2a = new GameObject("L2A_Main_OuterNecroPillar");
        l2a.transform.SetParent(root.transform, false);
        ParticleSystem ps2a = l2a.AddComponent<ParticleSystem>();
        ps2a.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var m2a = ps2a.main;
        m2a.duration = 1.70f; m2a.loop = false; m2a.playOnAwake = false; m2a.startLifetime = 1.05f; m2a.startSpeed = 0f; m2a.startSize = 2.15f;
        m2a.startColor = new Color(0.14f * 5.8f, 1f * 5.8f, 0.32f * 5.8f, 1f);
        var em2a = ps2a.emission; em2a.rateOverTime = 0f; em2a.SetBursts(new[] { new ParticleSystem.Burst(0.60f, 1) });
        var sh2a = ps2a.shape; sh2a.enabled = false;
        var rot2a = ps2a.rotationOverLifetime; rot2a.enabled = true; rot2a.separateAxes = true; rot2a.y = 320f * Mathf.Deg2Rad;
        var sz2a = ps2a.sizeOverLifetime; sz2a.enabled = true; sz2a.separateAxes = true;
        sz2a.x = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 0.25f), new Keyframe(0.06f, 1.38f), new Keyframe(0.65f, 1.05f), new Keyframe(1f, 0.08f)));
        sz2a.y = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 0.02f), new Keyframe(0.05f, 1.55f), new Keyframe(1f, 1.85f)));
        sz2a.z = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 0.25f), new Keyframe(0.06f, 1.38f), new Keyframe(0.65f, 1.05f), new Keyframe(1f, 0.08f)));
        var ren2a = ps2a.GetComponent<ParticleSystemRenderer>();
        ren2a.renderMode = ParticleSystemRenderMode.Mesh; ren2a.mesh = _rtPillarMesh; ren2a.alignment = ParticleSystemRenderSpace.Local; ren2a.material = pillarMat;

        // Layer 2B: Blinding White-Green Inner Core Pillar (Counter-Rotating -420 deg/s)
        GameObject l2b = new GameObject("L2B_Main_InnerCorePillar");
        l2b.transform.SetParent(root.transform, false);
        ParticleSystem ps2b = l2b.AddComponent<ParticleSystem>();
        ps2b.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var m2b = ps2b.main;
        m2b.duration = 1.70f; m2b.loop = false; m2b.playOnAwake = false; m2b.startLifetime = 1.05f; m2b.startSpeed = 0f; m2b.startSize = 1.20f;
        m2b.startColor = new Color(0.80f * 6.5f, 1f * 6.5f, 0.85f * 6.5f, 1f);
        var em2b = ps2b.emission; em2b.rateOverTime = 0f; em2b.SetBursts(new[] { new ParticleSystem.Burst(0.60f, 1) });
        var sh2b = ps2b.shape; sh2b.enabled = false;
        var rot2b = ps2b.rotationOverLifetime; rot2b.enabled = true; rot2b.separateAxes = true; rot2b.y = -420f * Mathf.Deg2Rad;
        var sz2b = ps2b.sizeOverLifetime; sz2b.enabled = true; sz2b.separateAxes = true;
        sz2b.x = sz2a.x; sz2b.y = sz2a.y; sz2b.z = sz2a.z;
        var ren2b = ps2b.GetComponent<ParticleSystemRenderer>();
        ren2b.renderMode = ParticleSystemRenderMode.Mesh; ren2b.mesh = _rtPillarMesh; ren2b.alignment = ParticleSystemRenderSpace.Local; ren2b.material = pillarMat;

        // Layer 3: Violent Straight-Up Vertical Soul Streaks (Burst 68, Speed 22-36 m/s)
        GameObject l3 = new GameObject("L3_Secondary_SpiralingSoulWisps");
        l3.transform.SetParent(root.transform, false);
        ParticleSystem ps3 = l3.AddComponent<ParticleSystem>();
        ps3.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var m3 = ps3.main;
        m3.duration = 1.60f; m3.loop = false; m3.playOnAwake = false; m3.startLifetime = new ParticleSystem.MinMaxCurve(0.50f, 0.85f);
        m3.startSpeed = 0f; m3.startSize = new ParticleSystem.MinMaxCurve(0.18f, 0.34f);
        m3.startColor = new Color(0.28f * 5.2f, 1f * 5.2f, 0.45f * 5.2f, 1f);
        m3.simulationSpace = ParticleSystemSimulationSpace.World;
        var em3 = ps3.emission; em3.rateOverTime = 0f; em3.SetBursts(new[] { new ParticleSystem.Burst(0.60f, 68) });
        var sh3 = ps3.shape; sh3.shapeType = ParticleSystemShapeType.Circle; sh3.radius = 1.45f; sh3.rotation = new Vector3(-90f, 0f, 0f);
        var vel3 = ps3.velocityOverLifetime; vel3.enabled = true; vel3.space = ParticleSystemSimulationSpace.Local;
        vel3.x = new ParticleSystem.MinMaxCurve(0f, 0f);
        vel3.y = new ParticleSystem.MinMaxCurve(22f, 36f);
        vel3.z = new ParticleSystem.MinMaxCurve(0f, 0f);
        vel3.orbitalX = new ParticleSystem.MinMaxCurve(0f, 0f);
        vel3.orbitalY = new ParticleSystem.MinMaxCurve(0f, 0f);
        vel3.orbitalZ = new ParticleSystem.MinMaxCurve(0f, 0f);
        vel3.orbitalOffsetX = new ParticleSystem.MinMaxCurve(0f, 0f);
        vel3.orbitalOffsetY = new ParticleSystem.MinMaxCurve(0f, 0f);
        vel3.orbitalOffsetZ = new ParticleSystem.MinMaxCurve(0f, 0f);
        vel3.radial = new ParticleSystem.MinMaxCurve(0f, 0f);
        vel3.speedModifier = new ParticleSystem.MinMaxCurve(1f, 1f);
        var ren3 = ps3.GetComponent<ParticleSystemRenderer>();
        ren3.renderMode = ParticleSystemRenderMode.Stretch; ren3.velocityScale = 0.065f; ren3.lengthScale = 6.2f; ren3.material = pillarMat;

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
