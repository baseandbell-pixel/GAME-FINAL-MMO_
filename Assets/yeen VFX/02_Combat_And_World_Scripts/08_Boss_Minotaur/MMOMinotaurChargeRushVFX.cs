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
/// AAA Boss VFX System: Bull Charge &amp; Aerodynamic Wind-Rush VFX (4 Layers)
/// Designed for minotaur1 ("run") in Unity 6 (URP).
/// Features:
/// - Auto-syncs with Animator "run" / "Run" / "Charge" states (Read-Only FBX support)
/// - Layer 1: Sonic Wind-Break Burst on charge start
/// - Layer 2: High-Speed Body Wind-Slipstream (Donut Shape, Y=180, Stretched Billboard)
/// - Layer 3: 3D Front Aerodynamic Wind-Cone + Hoof Dust Trail
/// - Layer 4: SphereCast forward collision detection -> Heavy Charge Collision Shockwave + MicroCameraShake
/// - Dual Input System hotkey: Hold [C] to test + Bottom-Left OnGUI status HUD
/// </summary>
public class MMOMinotaurChargeRushVFX : MonoBehaviour
{
    [Header("1. Animator Auto-Sync (Read-Only FBX Support)")]
    public Animator targetAnimator;
    public bool enableAutoAnimatorSync = true;
    public int animatorLayerIndex = 0;
    public List<string> chargeStateNames = new List<string> { "run", "Run", "Charge", "run_strafe_left45", "run_strafe_right45" };

    [Header("2. Mounted Charge VFX References (Layers 1-3)")]
    [Tooltip("Layer 1: Sonic Wind-Break Burst (fires once when charge starts)")]
    public ParticleSystem layer1SonicBreakBurst;

    [Tooltip("Layer 2: High-Speed Body Wind-Slipstream (Donut Shape, continuous during run)")]
    public ParticleSystem layer2BodyWindSlipstream;

    [Tooltip("Layer 3A: 3D Front Aerodynamic Wind-Cone (Local, continuous during run)")]
    public ParticleSystem layer3AFrontWindCone;

    [Tooltip("Layer 3B: Hoof Dust Trail (World, continuous during run)")]
    public ParticleSystem layer3BHoofDustTrail;

    [Tooltip("Front charge pivot mounted ahead of Minotaur's horns (Pivot_FrontChargeOrigin)")]
    public Transform frontChargePivot;

    [Header("3. Layer 4 Collision Impact & SphereCast")]
    [Tooltip("Prefab spawned when Minotaur slams into a player or wall while charging")]
    public GameObject chargeCollisionImpactPrefab;

    public float collisionCheckRadius = 1.1f;
    public float collisionCheckDistance = 1.6f;
    public float collisionCastHeight = 1.35f;
    public float collisionCooldown = 0.65f;
    public float impactDestroyDelay = 2.5f;
    public LayerMask collisionLayerMask = ~(1 << 2);

    [Header("4. Micro Camera Shake On Collision")]
    public bool enableCameraShake = true;
    public float shakeDuration = 0.22f;
    public float shakeMagnitude = 0.16f;
    public float shakeMaxDistance = 30f;

    [Header("5. Test Controls & OnGUI HUD")]
    public bool enableTestHotkey = true;
    public KeyCode holdChargeTestKey = KeyCode.C;
    public bool showDebugHUD = true;

    // Runtime state
    private bool _isChargingWindActive;
    private bool _isAnimInRunState;
    private bool _isHotkeyHeld;
    private float _nextAllowedCollisionTime;
    private int _collisionCount;
    private Coroutine _shakeCoroutine;
    private Vector3 _appliedShakeOffset = Vector3.zero;

    public bool IsChargingWindActive => _isChargingWindActive;

    // =========================================================================
    // AUTO-BOOTSTRAP FOR MINOTAUR1 IN PLAY MODE
    // =========================================================================

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void RegisterMinotaurChargeAutoBootstrap()
    {
        SceneManager.sceneLoaded -= OnSceneLoadedAttachMinotaurCharge;
        SceneManager.sceneLoaded += OnSceneLoadedAttachMinotaurCharge;
        AttachToMinotaursInActiveScene();
    }

    private static void OnSceneLoadedAttachMinotaurCharge(Scene scene, LoadSceneMode mode)
    {
        AttachToMinotaursInActiveScene();
    }

    private static void AttachToMinotaursInActiveScene()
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

            if (!goName.Contains("minotaur") && !ctrlName.Contains("minotaur")) continue;

            if (anim.GetComponent<MMOMinotaurChargeRushVFX>() == null)
            {
                anim.gameObject.AddComponent<MMOMinotaurChargeRushVFX>();
                Debug.Log($"[MMOMinotaurChargeRushVFX] Auto-attached Bull Charge Wind-Rush VFX to '{anim.gameObject.name}'. Hold C to test.");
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

        EnsureRuntimeFallbackLayersIfMissing();
        SetContinuousLayersEmitting(false, true);
    }

    private void Update()
    {
        _isAnimInRunState = enableAutoAnimatorSync && targetAnimator != null && IsAnimatorInChargeState();
        _isHotkeyHeld = enableTestHotkey && IsKeyHeld(holdChargeTestKey);

        bool shouldCharge = _isAnimInRunState || _isHotkeyHeld;
        if (shouldCharge != _isChargingWindActive)
        {
            SetChargeWindActive(shouldCharge);
        }

        if (_isChargingWindActive && Time.time >= _nextAllowedCollisionTime)
        {
            CheckForwardChargeCollision();
        }
    }

    private void OnDisable()
    {
        SetChargeWindActive(false);
        ResetCameraShakeOffset();
    }

#if UNITY_EDITOR
    private void OnGUI()
    {
        if (!showDebugHUD) return;

        float width = 375f;
        float height = 102f;
        // Placed cleanly above the Minotaur Stomp HUD so both can be visible together at bottom-left
        Rect panel = new Rect(14f, Screen.height - height - 130f, width, height);

        GUI.color = new Color(0.03f, 0.08f, 0.14f, 0.82f);
        GUI.Box(panel, GUIContent.none);
        GUI.color = Color.white;

        GUILayout.BeginArea(new Rect(panel.x + 10f, panel.y + 8f, panel.width - 20f, panel.height - 16f));
        GUIStyle title = new GUIStyle(GUI.skin.label) { fontStyle = FontStyle.Bold };
        title.normal.textColor = new Color(0.48f, 0.86f, 1f);
        GUILayout.Label($"[minotaur1] Bull Charge & Wind-Rush VFX", title);
        GUILayout.Label($"สถานะลมพุ่งชน: {(_isChargingWindActive ? "CHARGING (กำลังแหวกลม!)" : "STANDBY")} | พุ่งชนแล้ว: {_collisionCount} ครั้ง");
        GUILayout.Label($"ซิงก์ Animator: run / Run / Charge | ปุ่มทดสอบ: กด [{holdChargeTestKey}] ค้างไว้");
        GUILayout.EndArea();
    }
#endif

    // =========================================================================
    // PUBLIC API & COLLISION IMPACT
    // =========================================================================

    public void SetChargeWindActive(bool active)
    {
        _isChargingWindActive = active;

        if (active)
        {
            // Layer 1: Fire Sonic Wind-Break Burst once at the start of the charge!
            if (layer1SonicBreakBurst != null)
            {
                layer1SonicBreakBurst.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                layer1SonicBreakBurst.Play(true);
            }

            SetContinuousLayersEmitting(true, false);
        }
        else
        {
            SetContinuousLayersEmitting(false, false);
        }
    }

    public void TriggerChargeCollisionImpact(Vector3 hitPoint, Vector3 hitNormal)
    {
        _nextAllowedCollisionTime = Time.time + Mathf.Max(0.15f, collisionCooldown);
        _collisionCount++;

        Vector3 forwardNormal = hitNormal.sqrMagnitude > 0.001f ? hitNormal.normalized : -transform.forward;
        Quaternion rot = Quaternion.LookRotation(forwardNormal, Vector3.up);

        GameObject impactObj = chargeCollisionImpactPrefab != null
            ? Instantiate(chargeCollisionImpactPrefab, hitPoint, rot)
            : CreateRuntimeCollisionImpactFallback(hitPoint, rot);

        ParticleSystem[] psList = impactObj.GetComponentsInChildren<ParticleSystem>(true);
        for (int i = 0; i < psList.Length; i++)
        {
            if (psList[i] != null) psList[i].Play(true);
        }

        Destroy(impactObj, Mathf.Max(1.2f, impactDestroyDelay));

        if (enableCameraShake)
            TriggerMicroCameraShake(hitPoint);
    }

    // =========================================================================
    // ANIMATOR CHECK & FORWARD SPHERECAST COLLISION
    // =========================================================================

    private bool IsAnimatorInChargeState()
    {
        if (chargeStateNames == null || chargeStateNames.Count == 0) return false;
        if (animatorLayerIndex < 0 || animatorLayerIndex >= targetAnimator.layerCount) return false;

        AnimatorStateInfo cur = targetAnimator.GetCurrentAnimatorStateInfo(animatorLayerIndex);
        bool inTransition = targetAnimator.IsInTransition(animatorLayerIndex);
        AnimatorStateInfo next = inTransition ? targetAnimator.GetNextAnimatorStateInfo(animatorLayerIndex) : default;

        for (int i = 0; i < chargeStateNames.Count; i++)
        {
            string s = chargeStateNames[i];
            if (string.IsNullOrEmpty(s)) continue;

            if (cur.IsName(s) || cur.IsName("Base Layer." + s))
                return true;

            if (inTransition && (next.IsName(s) || next.IsName("Base Layer." + s)))
                return true;
        }
        return false;
    }

    private void CheckForwardChargeCollision()
    {
        Vector3 origin = transform.position + Vector3.up * collisionCastHeight;
        Vector3 dir = transform.forward;

        RaycastHit[] hits = Physics.SphereCastAll(
            origin,
            collisionCheckRadius,
            dir,
            collisionCheckDistance,
            collisionLayerMask,
            QueryTriggerInteraction.Ignore);

        for (int i = 0; i < hits.Length; i++)
        {
            RaycastHit hit = hits[i];
            if (hit.collider == null) continue;
            if (hit.transform.root == transform.root) continue; // Ignore minotaur1 itself
            if (hit.normal.y > 0.75f) continue;                 // Ignore flat ground (keep walls/players: normal.y <= 0.75f)

            TriggerChargeCollisionImpact(hit.point, hit.normal);
            return;
        }
    }

    private void SetContinuousLayersEmitting(bool emitting, bool clearOnStop)
    {
        ParticleSystemStopBehavior stopMode = clearOnStop
            ? ParticleSystemStopBehavior.StopEmittingAndClear
            : ParticleSystemStopBehavior.StopEmitting;

        ToggleSystem(layer2BodyWindSlipstream, emitting, stopMode);
        ToggleSystem(layer3AFrontWindCone, emitting, stopMode);
        ToggleSystem(layer3BHoofDustTrail, emitting, stopMode);
    }

    private static void ToggleSystem(ParticleSystem ps, bool play, ParticleSystemStopBehavior stopMode)
    {
        if (ps == null) return;
        if (play)
        {
            var em = ps.emission;
            em.enabled = true;
            if (!ps.isPlaying) ps.Play(true);
        }
        else
        {
            ps.Stop(true, stopMode);
        }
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

        if (_shakeCoroutine != null) { StopCoroutine(_shakeCoroutine); ResetCameraShakeOffset(); }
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
        if (kc == KeyCode.C) { key = Key.C; return true; }
        if (Enum.TryParse(kc.ToString(), true, out Key parsed)) { key = parsed; return true; }
        key = Key.None;
        return false;
    }
#endif

    // =========================================================================
    // 32-SEGMENT 3D AERODYNAMIC WIND CONE MESH (+Z TIP WITH VERTEX COLOR FADE)
    // =========================================================================

    public static Mesh CreateAerodynamicWindConeMesh(string meshName = "Mesh_AerodynamicWindCone", int segments = 32)
    {
        int ringVerts = segments + 1;
        // 3 rings: sharp front tip (+Z = 1.45), mid flared body (+Z = 0.45), rear fading base (-Z = -0.75)
        Vector3[] verts = new Vector3[ringVerts * 3];
        Vector2[] uvs = new Vector2[ringVerts * 3];
        Color[] colors = new Color[ringVerts * 3];
        int[] tris = new int[segments * 12];

        float[] zPos = { 1.45f, 0.45f, -0.75f };
        float[] radii = { 0.04f, 0.62f, 1.05f };
        float[] alphas = { 1.0f, 0.72f, 0.0f }; // Vertex color fades smoothly from tip to base!
        float[] vCoord = { 1.0f, 0.5f, 0.0f };

        for (int r = 0; r < 3; r++)
        {
            for (int i = 0; i < ringVerts; i++)
            {
                float u = (float)i / segments;
                float angle = u * Mathf.PI * 2f;
                int idx = r * ringVerts + i;
                verts[idx] = new Vector3(Mathf.Cos(angle) * radii[r], Mathf.Sin(angle) * radii[r], zPos[r]);
                uvs[idx] = new Vector2(u * 2f, vCoord[r]);
                colors[idx] = new Color(1f, 1f, 1f, alphas[r]);
            }
        }

        int t = 0;
        for (int r = 0; r < 2; r++)
        {
            for (int i = 0; i < segments; i++)
            {
                int a = r * ringVerts + i;
                int b = a + 1;
                int c = (r + 1) * ringVerts + i;
                int d = c + 1;

                tris[t++] = a; tris[t++] = c; tris[t++] = b;
                tris[t++] = b; tris[t++] = c; tris[t++] = d;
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
    // RUNTIME FALLBACKS (FULL 4 LAYERS WITH PROCEDURAL TEXTURES)
    // =========================================================================

    private static Texture2D _rtStreakTex;
    private static Texture2D _rtRingTex;
    private static Texture2D _rtConeTex;
    private static Texture2D _rtDustTex;

    private static Texture2D GetRuntimeStreakTex()
    {
        if (_rtStreakTex != null) return _rtStreakTex;
        const int w = 128, h = 32;
        _rtStreakTex = new Texture2D(w, h, TextureFormat.RGBA32, false);
        Color[] px = new Color[w * h];
        for (int y = 0; y < h; y++)
        {
            float dy = Mathf.Abs(((y + 0.5f) / h) - 0.5f) * 2f;
            float cy = Mathf.Pow(Mathf.Clamp01(1f - dy), 2.6f);
            for (int x = 0; x < w; x++)
            {
                float u = (x + 0.5f) / w;
                float taper = Mathf.SmoothStep(0f, 0.18f, u) * Mathf.SmoothStep(1f, 0.12f, u);
                px[y * w + x] = new Color(0.95f, 0.98f, 1f, Mathf.Clamp01(cy * taper * 1.4f));
            }
        }
        _rtStreakTex.SetPixels(px); _rtStreakTex.Apply();
        return _rtStreakTex;
    }

    private static Texture2D GetRuntimeRingTex()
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
                float ring = Mathf.Pow(Mathf.Clamp01(1f - Mathf.Abs(r - 0.78f) / 0.12f), 2.1f);
                px[y * sz + x] = new Color(0.95f, 0.99f, 1f, ring * (r <= 1f ? 1f : 0f));
            }
        }
        _rtRingTex.SetPixels(px); _rtRingTex.Apply();
        return _rtRingTex;
    }

    private static Texture2D GetRuntimeConeTex()
    {
        if (_rtConeTex != null) return _rtConeTex;
        const int sz = 128;
        _rtConeTex = new Texture2D(sz, sz, TextureFormat.RGBA32, false);
        _rtConeTex.wrapMode = TextureWrapMode.Repeat;
        Color[] px = new Color[sz * sz];
        for (int y = 0; y < sz; y++)
        {
            float v = (y + 0.5f) / sz;
            for (int x = 0; x < sz; x++)
            {
                float u = (x + 0.5f) / sz;
                float spiral = Mathf.Pow(0.5f + 0.5f * Mathf.Sin((u * 6f + v * 3.5f) * Mathf.PI * 2f), 1.8f);
                float vFade = Mathf.SmoothStep(0f, 0.25f, v) * Mathf.SmoothStep(1f, 0.85f, v);
                px[y * sz + x] = new Color(0.88f, 0.96f, 1f, Mathf.Clamp01((0.18f + 0.82f * spiral) * vFade));
            }
        }
        _rtConeTex.SetPixels(px); _rtConeTex.Apply();
        return _rtConeTex;
    }

    private static Texture2D GetRuntimeDustTex()
    {
        if (_rtDustTex != null) return _rtDustTex;
        const int sz = 128;
        _rtDustTex = new Texture2D(sz, sz, TextureFormat.RGBA32, false);
        Color[] px = new Color[sz * sz];
        for (int y = 0; y < sz; y++)
        {
            float dy = ((y + 0.5f) / sz - 0.5f) * 2f;
            for (int x = 0; x < sz; x++)
            {
                float dx = ((x + 0.5f) / sz - 0.5f) * 2f;
                float r = Mathf.Sqrt(dx * dx + dy * dy);
                float mask = Mathf.Pow(Mathf.Clamp01(1f - r), 1.6f);
                float n = 0.5f + 0.5f * Mathf.PerlinNoise(x * 0.06f + 2f, y * 0.06f + 5f);
                px[y * sz + x] = new Color(0.95f, 0.90f, 0.85f, Mathf.Clamp01(mask * n));
            }
        }
        _rtDustTex.SetPixels(px); _rtDustTex.Apply();
        return _rtDustTex;
    }

    private static Mesh CreateRuntimeQuad()
    {
        Mesh mesh = new Mesh { name = "Runtime_SonicQuad" };
        mesh.vertices = new[] { new Vector3(-0.5f, -0.5f, 0f), new Vector3(0.5f, -0.5f, 0f), new Vector3(0.5f, 0.5f, 0f), new Vector3(-0.5f, 0.5f, 0f) };
        mesh.uv = new[] { new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(1f, 1f), new Vector2(0f, 1f) };
        mesh.triangles = new[] { 0, 2, 1, 0, 3, 2 };
        mesh.RecalculateNormals(); mesh.RecalculateBounds();
        return mesh;
    }

    private void EnsureRuntimeFallbackLayersIfMissing()
    {
        if (layer1SonicBreakBurst != null && layer2BodyWindSlipstream != null && layer3AFrontWindCone != null) return;

        if (frontChargePivot == null)
        {
            Transform ex = transform.Find("Pivot_FrontChargeOrigin");
            if (ex != null) frontChargePivot = ex;
            else
            {
                GameObject p = new GameObject("Pivot_FrontChargeOrigin");
                p.transform.SetParent(transform, false);
                p.transform.localPosition = new Vector3(0f, 1.45f, 1.15f);
                frontChargePivot = p.transform;
            }
        }

        Material streakMat = CreateRuntimeParticleMaterial(true, Color.white, GetRuntimeStreakTex());
        Material ringMat = CreateRuntimeParticleMaterial(true, Color.white, GetRuntimeRingTex());
        Material coneMat = CreateRuntimeParticleMaterial(true, Color.white, GetRuntimeConeTex());
        Material dustMat = CreateRuntimeParticleMaterial(false, new Color(0.58f, 0.48f, 0.38f, 0.78f), GetRuntimeDustTex());

        // Layer 1: Sonic Wind-Break Burst
        if (layer1SonicBreakBurst == null)
        {
            GameObject go = new GameObject("L1_Anticipation_SonicWindBreak");
            go.transform.SetParent(frontChargePivot, false);
            go.transform.localPosition = new Vector3(0f, 0f, 0.35f);
            layer1SonicBreakBurst = go.AddComponent<ParticleSystem>();
            layer1SonicBreakBurst.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var m = layer1SonicBreakBurst.main;
            m.loop = false; m.startLifetime = 0.34f; m.startSpeed = 0f; m.startSize = 3.2f;
            m.startColor = new Color(0.76f * 4.2f, 0.94f * 4.2f, 1f * 4.2f, 1f);
            m.simulationSpace = ParticleSystemSimulationSpace.World; m.playOnAwake = false;
            var em = layer1SonicBreakBurst.emission; em.rateOverTime = 0f; em.SetBursts(new[] { new ParticleSystem.Burst(0f, 1) });
            var sh = layer1SonicBreakBurst.shape; sh.enabled = false;
            var sz = layer1SonicBreakBurst.sizeOverLifetime; sz.enabled = true;
            sz.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 0.25f), new Keyframe(0.35f, 1.05f), new Keyframe(1f, 1.65f)));
            var ren = layer1SonicBreakBurst.GetComponent<ParticleSystemRenderer>();
            ren.renderMode = ParticleSystemRenderMode.Mesh; ren.mesh = CreateRuntimeQuad();
            ren.alignment = ParticleSystemRenderSpace.Local; ren.material = ringMat;
        }

        // Layer 2: High-Speed Body Wind-Slipstream (Donut + Local +Z VelocityOverLifetime so streaks flow backward!)
        if (layer2BodyWindSlipstream == null)
        {
            GameObject go = new GameObject("L2_Main_BodyWindSlipstream");
            go.transform.SetParent(frontChargePivot, false);
            go.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);
            layer2BodyWindSlipstream = go.AddComponent<ParticleSystem>();
            layer2BodyWindSlipstream.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var m = layer2BodyWindSlipstream.main;
            m.loop = true; m.startLifetime = new ParticleSystem.MinMaxCurve(0.20f, 0.34f);
            m.startSpeed = 0.5f;
            m.startSize = new ParticleSystem.MinMaxCurve(0.14f, 0.28f);
            m.startColor = new Color(0.76f * 4.2f, 0.94f * 4.2f, 1f * 4.2f, 1f);
            m.simulationSpace = ParticleSystemSimulationSpace.World; m.playOnAwake = false;
            var em = layer2BodyWindSlipstream.emission; em.rateOverTime = 75f;
            var sh = layer2BodyWindSlipstream.shape; sh.shapeType = ParticleSystemShapeType.Donut; sh.radius = 0.85f; sh.donutRadius = 0.25f;
            var vel = layer2BodyWindSlipstream.velocityOverLifetime;
            vel.enabled = true; vel.space = ParticleSystemSimulationSpace.Local;
            vel.x = new ParticleSystem.MinMaxCurve(0f, 0f);
            vel.y = new ParticleSystem.MinMaxCurve(0f, 0f);
            vel.z = new ParticleSystem.MinMaxCurve(14f, 22f);
            vel.orbitalX = new ParticleSystem.MinMaxCurve(0f, 0f);
            vel.orbitalY = new ParticleSystem.MinMaxCurve(0f, 0f);
            vel.orbitalZ = new ParticleSystem.MinMaxCurve(0f, 0f);
            vel.orbitalOffsetX = new ParticleSystem.MinMaxCurve(0f, 0f);
            vel.orbitalOffsetY = new ParticleSystem.MinMaxCurve(0f, 0f);
            vel.orbitalOffsetZ = new ParticleSystem.MinMaxCurve(0f, 0f);
            vel.radial = new ParticleSystem.MinMaxCurve(0f, 0f);
            vel.speedModifier = new ParticleSystem.MinMaxCurve(1f, 1f);
            var ren = layer2BodyWindSlipstream.GetComponent<ParticleSystemRenderer>();
            ren.renderMode = ParticleSystemRenderMode.Stretch; ren.velocityScale = 0.055f; ren.lengthScale = 5.2f; ren.material = streakMat;
        }

        // Layer 3A: 3D Front Aerodynamic Wind-Cone
        if (layer3AFrontWindCone == null)
        {
            GameObject go = new GameObject("L3A_Secondary_FrontWindCone");
            go.transform.SetParent(frontChargePivot, false);
            layer3AFrontWindCone = go.AddComponent<ParticleSystem>();
            layer3AFrontWindCone.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var m = layer3AFrontWindCone.main;
            m.loop = true; m.startLifetime = 0.34f; m.startSpeed = 0f; m.startSize = 1.45f;
            m.startColor = new Color(0.50f * 3.4f, 0.86f * 3.4f, 1f * 3.4f, 0.85f);
            m.simulationSpace = ParticleSystemSimulationSpace.Local; m.playOnAwake = false;
            var em = layer3AFrontWindCone.emission; em.rateOverTime = 6f;
            var sh = layer3AFrontWindCone.shape; sh.enabled = false;
            var rot = layer3AFrontWindCone.rotationOverLifetime; rot.enabled = true; rot.z = 360f * Mathf.Deg2Rad;
            var ren = layer3AFrontWindCone.GetComponent<ParticleSystemRenderer>();
            ren.renderMode = ParticleSystemRenderMode.Mesh; ren.mesh = CreateAerodynamicWindConeMesh("Runtime_WindCone");
            ren.alignment = ParticleSystemRenderSpace.Local; ren.material = coneMat;
        }

        // Layer 3B: Hoof Dust Trail
        if (layer3BHoofDustTrail == null)
        {
            GameObject go = new GameObject("L3B_Secondary_HoofDustTrail");
            go.transform.SetParent(transform, false);
            go.transform.localPosition = new Vector3(0f, 0.15f, -0.35f);
            layer3BHoofDustTrail = go.AddComponent<ParticleSystem>();
            layer3BHoofDustTrail.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var m = layer3BHoofDustTrail.main;
            m.loop = true; m.startLifetime = new ParticleSystem.MinMaxCurve(0.6f, 1.1f);
            m.startSpeed = new ParticleSystem.MinMaxCurve(1.2f, 2.8f);
            m.startSize = new ParticleSystem.MinMaxCurve(0.85f, 1.65f);
            m.simulationSpace = ParticleSystemSimulationSpace.World; m.playOnAwake = false;
            var em = layer3BHoofDustTrail.emission; em.rateOverTime = 24f;
            var sh = layer3BHoofDustTrail.shape; sh.shapeType = ParticleSystemShapeType.Box; sh.scale = new Vector3(1.1f, 0.2f, 0.9f);
            layer3BHoofDustTrail.GetComponent<ParticleSystemRenderer>().material = dustMat;
        }
    }

    private GameObject CreateRuntimeCollisionImpactFallback(Vector3 pos, Quaternion rot)
    {
        GameObject root = new GameObject("VFX_ChargeCollision_RuntimeFallback");
        root.transform.SetPositionAndRotation(pos, rot);
        ParticleSystem ps = root.AddComponent<ParticleSystem>();
        var m = ps.main;
        m.loop = false; m.startLifetime = 0.45f; m.startSpeed = new ParticleSystem.MinMaxCurve(6f, 14f);
        m.startSize = new ParticleSystem.MinMaxCurve(0.15f, 0.35f);
        m.startColor = new Color(1f * 4.4f, 0.62f * 4.4f, 0.16f * 4.4f, 1f);
        var em = ps.emission; em.rateOverTime = 0f; em.SetBursts(new[] { new ParticleSystem.Burst(0f, 26) });
        var sh = ps.shape; sh.shapeType = ParticleSystemShapeType.Hemisphere; sh.radius = 0.5f;
        var ren = ps.GetComponent<ParticleSystemRenderer>();
        ren.renderMode = ParticleSystemRenderMode.Stretch; ren.lengthScale = 3.5f;
        ren.material = CreateRuntimeParticleMaterial(true, Color.white, GetRuntimeStreakTex());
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
