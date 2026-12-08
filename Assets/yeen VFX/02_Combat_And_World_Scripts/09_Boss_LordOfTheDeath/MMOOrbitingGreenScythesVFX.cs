using System;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

/// <summary>
/// AAA Boss/Character VFX System: Orbiting Necro-Green Scythes VFX (4 Layers)
/// Syncs automatically to Animator state "Casting Attack" / "CastingAttack" (solves Read-Only FBX clips).
/// Features:
/// - Layer 1: Emerald Summoning Ring (Horizontal Billboard, 0.00s - 0.42s, HDR 4.2x)
/// - Layer 2A: 3x 3D Curved Energy Scythes (120 deg intervals, radius 1.65, 520 deg/s) + InnerCore + Blade-Tip TrailRenderers
/// - Layer 2B: Swirling Wind Ring (Horizontal Billboard, Size 3.55, Rate 8, RotY 480 deg/s)
/// - Layer 3: Orbital Soul Sparks (Stretched Billboard, Donut 1.65/0.25, Rate 55, Orbital Y 7.5, HDR 4.6x)
/// - Layer 4A/4B: Dispersal Shockwave (Burst 2) + Cursed Mist (Alpha Blend, Burst 14) on cast end
/// - Smooth Mathf.MoveTowards scale pop (scalePopSpeed = 12) &amp; clean TrailRenderer Clear() on start
/// - Hold [H] to test anytime (New Input System + Legacy Input) + Bottom-Left OnGUI HUD
/// </summary>
[AddComponentMenu("yeen VFX/31. [Boss] เคียวพลังงานสีเขียวหมุนรอบตัว 4 เลเยอร์ (Orbiting Green Scythes VFX)")]
public class MMOOrbitingGreenScythesVFX : MonoBehaviour
{
    [Header("1. Animator Auto-Sync (Read-Only FBX Support)")]
    [Tooltip("Animator of the character/boss (auto-detected if left empty)")]
    public Animator targetAnimator;

    [Tooltip("Automatically trigger when Animator enters 'Casting Attack' or 'CastingAttack'")]
    public bool enableAutoAnimatorSync = true;

    [Tooltip("Primary Animator State Name")]
    public string castingStateName = "Casting Attack";

    [Tooltip("Alternate Animator State Name (without space)")]
    public string alternateCastingStateName = "CastingAttack";

    [Tooltip("Animator Layer Index (0 = Base Layer)")]
    public int animatorLayerIndex = 0;

    [Range(0f, 1f)]
    public float startNormalizedTime = 0.05f;

    [Range(0f, 1f)]
    public float stopNormalizedTime = 0.92f;

    [Header("2. 4-Layer VFX References")]
    [Tooltip("Root pivot placed around the character's waist (Y ~= 1.15)")]
    public Transform vfxRootPivot;

    [Tooltip("Layer 1: Emerald Summoning Ring (0.00s - 0.42s)")]
    public ParticleSystem layer1SummoningRing;

    [Tooltip("Layer 2A: Rotating pivot holding ScytheBlade_1..3")]
    public Transform layer2AOrbitingScythesPivot;

    [Tooltip("Layer 2A: Blade-tip TrailRenderers on each 3D scythe")]
    public TrailRenderer[] scytheBladeTrails;

    [Tooltip("Layer 2B: Swirling Wind Ring")]
    public ParticleSystem layer2BSwirlingWindRing;

    [Tooltip("Layer 3: Orbital Soul Sparks")]
    public ParticleSystem layer3OrbitalSoulSparks;

    [Tooltip("Layer 4A: Dispersal Shockwave (fires on stop)")]
    public ParticleSystem layer4ADispersalShockwave;

    [Tooltip("Layer 4B: Cursed Mist (fires on stop)")]
    public ParticleSystem layer4BCursedMist;

    [Header("3. Orbit Motion & Scale Pop")]
    [Tooltip("Rotation speed of the 3D scythes around the character (deg/s)")]
    public float orbitSpeedDegPerSec = 520f;

    [Tooltip("Smooth scale pop-in/pop-out speed (Mathf.MoveTowards)")]
    public float scalePopSpeed = 12f;

    [Tooltip("Orbit radius used when building runtime fallback scythes")]
    public float orbitRadius = 1.65f;

    [Tooltip("Waist height offset for the orbiting ring")]
    public float waistHeightOffset = 1.15f;

    [Header("4. Test Controls (Hold H) & Debug HUD")]
    public bool enableHoldTestKey = true;
    public KeyCode testHoldKey = KeyCode.H;
    public bool showDebugHUD = true;

    // Runtime state
    private bool _isOrbitActive;
    private bool _isAnimDrivenActive;
    private bool _isManualEventActive;
    private bool _wasHoldKeyDown;
    private float _currentScaleFactor;
    private string _statusText = "Standby (Waiting for Casting Attack)";
    private float _currentStateNormTime;
    private bool _inCastingStateNow;

    // Shared runtime fallback assets
    private static Mesh _rtScytheMesh;
    private static Texture2D _rtBladeTex;
    private static Texture2D _rtRingTex;
    private static Texture2D _rtSparkTex;
    private static Texture2D _rtMistTex;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        _rtScytheMesh = null;
        _rtBladeTex = null;
        _rtRingTex = null;
        _rtSparkTex = null;
        _rtMistTex = null;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void RegisterAutoBootstrap()
    {
        SceneManager.sceneLoaded -= OnSceneLoadedAttach;
        SceneManager.sceneLoaded += OnSceneLoadedAttach;
        AttachToLordsInScene();
    }

    private static void OnSceneLoadedAttach(Scene scene, LoadSceneMode mode)
    {
        AttachToLordsInScene();
    }

    private static void AttachToLordsInScene()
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

            if (anim.GetComponent<MMOOrbitingGreenScythesVFX>() == null)
            {
                anim.gameObject.AddComponent<MMOOrbitingGreenScythesVFX>();
                Debug.Log($"[MMOOrbitingGreenScythesVFX] Auto-attached Orbiting Green Scythes VFX to '{anim.gameObject.name}'. Hold [H] or play 'Casting Attack' to test.");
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

        EnsureVFXHierarchyReady();
        ForceImmediateHiddenState();
    }

    private void OnDisable()
    {
        ForceImmediateHiddenState();
    }

    private void Update()
    {
        // 1. Evaluate Animator Auto-Sync for "Casting Attack" / "CastingAttack"
        bool animWantsActive = false;
        _inCastingStateNow = false;
        _currentStateNormTime = 0f;

        if (enableAutoAnimatorSync && targetAnimator != null && targetAnimator.isActiveAndEnabled && targetAnimator.runtimeAnimatorController != null)
        {
            animWantsActive = EvaluateCastingAttackState();
        }
        _isAnimDrivenActive = animWantsActive;

        // 2. Evaluate Hold [H] Test Key (Dual Input System)
        bool holdKeyDown = enableHoldTestKey && IsKeyHeld(testHoldKey);
        _wasHoldKeyDown = holdKeyDown;

        // 3. Combine activation sources
        bool shouldBeActive = _isAnimDrivenActive || _isManualEventActive || holdKeyDown;
        if (shouldBeActive && !_isOrbitActive)
        {
            StartOrbitingScythes(holdKeyDown ? "Hold Key [H]" : (_isAnimDrivenActive ? "Auto-Sync (Casting Attack)" : "Animation Event"));
        }
        else if (!shouldBeActive && _isOrbitActive)
        {
            StopOrbitingScythes();
        }

        // 4. Smooth scale pop (Mathf.MoveTowards) & 520 deg/s continuous orbit rotation
        UpdatePivotMotionAndScale();
    }

#if UNITY_EDITOR
    private void OnGUI()
    {
        if (!showDebugHUD) return;

        const float width = 410f;
        const float height = 104f;
        // Positioned above bottom-left Necro Pillar HUD (offset Y = 132) so both HUDs stack cleanly
        Rect panel = new Rect(14f, Screen.height - height - 132f, width, height);

        Color prev = GUI.color;
        GUI.color = new Color(0.02f, 0.14f, 0.06f, 0.84f);
        GUI.Box(panel, GUIContent.none);
        GUI.color = prev;

        GUILayout.BeginArea(new Rect(panel.x + 10f, panel.y + 8f, panel.width - 20f, panel.height - 16f));
        GUIStyle title = new GUIStyle(GUI.skin.label) { fontStyle = FontStyle.Bold };
        title.normal.textColor = new Color(0.35f, 1f, 0.58f);
        GUILayout.Label($"[Orbiting Green Scythes VFX] {gameObject.name}", title);
        GUILayout.Label($"สถานะ: {_statusText} | Scale: {_currentScaleFactor:0.00}");
        string animInfo = _inCastingStateNow
            ? $"Casting Attack ({_currentStateNormTime * 100f:0}%)"
            : (targetAnimator != null ? "Standby / Other State" : "No Animator");
        GUILayout.Label($"Animator: {animInfo} | ความเร็วหมุน: {orbitSpeedDegPerSec:0} deg/s");
        GUILayout.Label($"ทดสอบ: กดปุ่ม [{testHoldKey}] ค้างไว้ หรือเล่นท่า '{castingStateName}'");
        GUILayout.EndArea();
    }
#endif

    // =========================================================================
    // PUBLIC API & ANIMATION EVENTS
    // =========================================================================

    /// <summary>Animation Event or Boss AI call: immediately starts the orbiting green scythes.</summary>
    public void AnimEvent_StartScytheOrbit()
    {
        _isManualEventActive = true;
        if (!_isOrbitActive)
            StartOrbitingScythes("Animation Event");
    }

    /// <summary>Animation Event or Boss AI call: stops orbiting scythes and triggers dispersal shockwave + mist.</summary>
    public void AnimEvent_StopScytheOrbit()
    {
        _isManualEventActive = false;
        if (_isOrbitActive && !_isAnimDrivenActive && !_wasHoldKeyDown)
            StopOrbitingScythes();
    }

    public void StartOrbitingScythes(string sourceLabel = "Script")
    {
        EnsureVFXHierarchyReady();
        _isOrbitActive = true;
        _statusText = $"ACTIVE ({sourceLabel})";

        // Layer 1: Anticipation Emerald Summoning Ring burst
        if (layer1SummoningRing != null)
        {
            layer1SummoningRing.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            layer1SummoningRing.Play(true);
        }

        // Layer 2A: Activate 3D scythes pivot & clear old trails before enabling emitting
        if (layer2AOrbitingScythesPivot != null)
            layer2AOrbitingScythesPivot.gameObject.SetActive(true);

        if (scytheBladeTrails != null)
        {
            for (int i = 0; i < scytheBladeTrails.Length; i++)
            {
                if (scytheBladeTrails[i] == null) continue;
                scytheBladeTrails[i].Clear();
                scytheBladeTrails[i].emitting = true;
            }
        }

        // Layer 2B: Swirling Wind Ring continuous
        if (layer2BSwirlingWindRing != null)
            layer2BSwirlingWindRing.Play(true);

        // Layer 3: Orbital Soul Sparks continuous
        if (layer3OrbitalSoulSparks != null)
            layer3OrbitalSoulSparks.Play(true);
    }

    public void StopOrbitingScythes()
    {
        _isOrbitActive = false;
        _statusText = "Dispersed -> Standby";

        // Turn off blade trails cleanly so they fade out without snapping
        if (scytheBladeTrails != null)
        {
            for (int i = 0; i < scytheBladeTrails.Length; i++)
            {
                if (scytheBladeTrails[i] != null)
                    scytheBladeTrails[i].emitting = false;
            }
        }

        // Stop continuous mid-layers (let existing particles finish fading)
        if (layer2BSwirlingWindRing != null)
            layer2BSwirlingWindRing.Stop(true, ParticleSystemStopBehavior.StopEmitting);

        if (layer3OrbitalSoulSparks != null)
            layer3OrbitalSoulSparks.Stop(true, ParticleSystemStopBehavior.StopEmitting);

        // Layer 4A: Immediate Dispersal Shockwave (World Space, Burst 2)
        if (layer4ADispersalShockwave != null)
        {
            layer4ADispersalShockwave.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            layer4ADispersalShockwave.Play(true);
        }

        // Layer 4B: Cursed Mist (Alpha Blend, Burst 14)
        if (layer4BCursedMist != null)
        {
            layer4BCursedMist.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            layer4BCursedMist.Play(true);
        }
    }

    // =========================================================================
    // ANIMATOR SYNC & MOTION UPDATE
    // =========================================================================

    private bool EvaluateCastingAttackState()
    {
        if (animatorLayerIndex < 0 || animatorLayerIndex >= targetAnimator.layerCount)
            return false;

        AnimatorStateInfo info = targetAnimator.GetCurrentAnimatorStateInfo(animatorLayerIndex);
        bool matched = IsCastingState(info);

        if (!matched && targetAnimator.IsInTransition(animatorLayerIndex))
        {
            AnimatorStateInfo next = targetAnimator.GetNextAnimatorStateInfo(animatorLayerIndex);
            if (IsCastingState(next))
            {
                info = next;
                matched = true;
            }
        }

        if (!matched) return false;

        _inCastingStateNow = true;
        float frac = info.normalizedTime - Mathf.Floor(info.normalizedTime);
        _currentStateNormTime = frac;

        return frac >= startNormalizedTime && frac <= stopNormalizedTime;
    }

    private bool IsCastingState(AnimatorStateInfo info)
    {
        if (!string.IsNullOrEmpty(castingStateName) &&
            (info.IsName(castingStateName) || info.IsName("Base Layer." + castingStateName)))
            return true;

        if (!string.IsNullOrEmpty(alternateCastingStateName) &&
            (info.IsName(alternateCastingStateName) || info.IsName("Base Layer." + alternateCastingStateName)))
            return true;

        return false;
    }

    private void UpdatePivotMotionAndScale()
    {
        float targetScale = _isOrbitActive ? 1f : 0f;
        _currentScaleFactor = Mathf.MoveTowards(_currentScaleFactor, targetScale, scalePopSpeed * Time.deltaTime);

        if (layer2AOrbitingScythesPivot != null)
        {
            layer2AOrbitingScythesPivot.localScale = Vector3.one * _currentScaleFactor;

            if (_currentScaleFactor > 0.001f)
            {
                if (!layer2AOrbitingScythesPivot.gameObject.activeSelf)
                    layer2AOrbitingScythesPivot.gameObject.SetActive(true);

                layer2AOrbitingScythesPivot.Rotate(0f, orbitSpeedDegPerSec * Time.deltaTime, 0f, Space.Self);
            }
            else if (layer2AOrbitingScythesPivot.gameObject.activeSelf)
            {
                layer2AOrbitingScythesPivot.gameObject.SetActive(false);
            }
        }
    }

    private void ForceImmediateHiddenState()
    {
        _isOrbitActive = false;
        _isAnimDrivenActive = false;
        _isManualEventActive = false;
        _currentScaleFactor = 0f;

        if (layer2AOrbitingScythesPivot != null)
        {
            layer2AOrbitingScythesPivot.localScale = Vector3.zero;
            layer2AOrbitingScythesPivot.gameObject.SetActive(false);
        }

        if (scytheBladeTrails != null)
        {
            for (int i = 0; i < scytheBladeTrails.Length; i++)
            {
                if (scytheBladeTrails[i] == null) continue;
                scytheBladeTrails[i].emitting = false;
                scytheBladeTrails[i].Clear();
            }
        }

        StopAndClear(layer1SummoningRing);
        StopAndClear(layer2BSwirlingWindRing);
        StopAndClear(layer3OrbitalSoulSparks);
        StopAndClear(layer4ADispersalShockwave);
        StopAndClear(layer4BCursedMist);
    }

    private static void StopAndClear(ParticleSystem ps)
    {
        if (ps != null)
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
    }

    // =========================================================================
    // DUAL INPUT SYSTEM (HOLD KEY H)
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
        if (kc == KeyCode.H) { key = Key.H; return true; }
        if (Enum.TryParse(kc.ToString(), true, out Key parsed)) { key = parsed; return true; }
        key = Key.None;
        return false;
    }
#endif

    // =========================================================================
    // PROCEDURAL 3D CURVED ENERGY SCYTHE MESH (32 SEGMENTS, 3 VERTEX ROWS, ALPHA FADE)
    // SHARED BY BOTH GENERATOR & RUNTIME FALLBACK
    // =========================================================================

    public static Mesh CreateCurvedEnergyScythe3DMesh(string meshName = "Mesh_GreenEnergyScythe3D", int segments = 32)
    {
        // 3 rows per segment: Row 0 = Inner concave razor edge, Row 1 = Thick glowing center spine, Row 2 = Outer convex edge
        int cols = segments + 1;
        Vector3[] verts = new Vector3[cols * 3];
        Vector2[] uvs = new Vector2[cols * 3];
        Color[] colors = new Color[cols * 3];
        int[] tris = new int[segments * 12]; // 2 strips * 2 tris * 3 indices

        const float arcStartDeg = -68f;
        const float arcEndDeg = 76f;
        const float baseRadius = 0.85f;
        const float maxChordWidth = 0.44f;
        const float spineThickness = 0.055f;

        for (int i = 0; i <= segments; i++)
        {
            float t = (float)i / segments; // 0 = hilt/root, 1 = lethal crescent tip
            float angRad = Mathf.Lerp(arcStartDeg, arcEndDeg, t) * Mathf.Deg2Rad;

            // Taper width: starts moderately wide at hilt, swells near t=0.35, tapers to razor point at t=1.0
            float swell = Mathf.Sin(Mathf.Pow(t, 0.72f) * Mathf.PI);
            float width = maxChordWidth * Mathf.Lerp(0.18f, 1.0f, swell) * (1f - Mathf.Pow(t, 2.6f) * 0.96f);

            // Crescent curve spirals slightly outward toward the tip for aggressive reaper silhouette
            float rOuter = baseRadius + 0.22f * Mathf.Sin(t * Mathf.PI * 0.85f) + 0.14f * t;
            float rInner = Mathf.Max(0.12f, rOuter - width);
            float rSpine = Mathf.Lerp(rInner, rOuter, 0.56f);

            float cosA = Mathf.Cos(angRad);
            float sinA = Mathf.Sin(angRad);

            // Subtle vertical sweep along the blade for 3D depth
            float ySweep = Mathf.Sin(t * Mathf.PI) * 0.06f;
            float ridgeLift = spineThickness * Mathf.Sin(t * Mathf.PI);

            // Vertex Color Alpha Fade: soft fade at root & razor tip, bright glowing body
            float rootFade = Mathf.Clamp01(t / 0.12f);
            float tipFade = Mathf.Clamp01((1f - t) / 0.14f);
            float longitudinalAlpha = Mathf.Lerp(0.25f, 1f, rootFade) * Mathf.Lerp(0.35f, 1f, tipFade);

            int idxInner = i * 3 + 0;
            int idxSpine = i * 3 + 1;
            int idxOuter = i * 3 + 2;

            verts[idxInner] = new Vector3(cosA * rInner, ySweep, sinA * rInner);
            verts[idxSpine] = new Vector3(cosA * rSpine, ySweep + ridgeLift, sinA * rSpine);
            verts[idxOuter] = new Vector3(cosA * rOuter, ySweep, sinA * rOuter);

            uvs[idxInner] = new Vector2(t, 0.0f);
            uvs[idxSpine] = new Vector2(t, 0.5f);
            uvs[idxOuter] = new Vector2(t, 1.0f);

            colors[idxInner] = new Color(0.55f, 1f, 0.70f, longitudinalAlpha * 0.72f);
            colors[idxSpine] = new Color(1f, 1f, 1f, longitudinalAlpha);
            colors[idxOuter] = new Color(0.85f, 1f, 0.90f, longitudinalAlpha * 0.92f);
        }

        int ti = 0;
        for (int i = 0; i < segments; i++)
        {
            int a0 = i * 3 + 0;
            int a1 = i * 3 + 1;
            int a2 = i * 3 + 2;
            int b0 = (i + 1) * 3 + 0;
            int b1 = (i + 1) * 3 + 1;
            int b2 = (i + 1) * 3 + 2;

            // Inner -> Spine strip
            tris[ti++] = a0; tris[ti++] = b0; tris[ti++] = a1;
            tris[ti++] = a1; tris[ti++] = b0; tris[ti++] = b1;

            // Spine -> Outer strip
            tris[ti++] = a1; tris[ti++] = b1; tris[ti++] = a2;
            tris[ti++] = a2; tris[ti++] = b1; tris[ti++] = b2;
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
    // PROCEDURAL TEXTURE GENERATORS (SHARED BY GENERATOR & RUNTIME FALLBACK)
    // =========================================================================

    public static Texture2D GenerateScytheBladeTexture(int width = 256, int height = 128)
    {
        Texture2D tex = new Texture2D(width, height, TextureFormat.RGBA32, false);
        Color[] px = new Color[width * height];

        for (int y = 0; y < height; y++)
        {
            float v = (y + 0.5f) / height; // 0 = inner concave, 0.5 = spine, 1 = outer cutting edge
            for (int x = 0; x < width; x++)
            {
                float u = (x + 0.5f) / width; // 0 = root, 1 = tip

                // Razor bright outer edge + glowing center spine
                float outerEdge = Mathf.Exp(-Mathf.Pow((v - 0.88f) / 0.11f, 2f)) * 1.15f;
                float centerSpine = Mathf.Exp(-Mathf.Pow((v - 0.52f) / 0.08f, 2f)) * 0.92f;
                float innerGlow = Mathf.Exp(-Mathf.Pow((v - 0.18f) / 0.18f, 2f)) * 0.45f;

                // Necro rune energy ripples flowing along the blade
                float runeWave = Mathf.Sin(u * 38f - v * 10f) * 0.5f + 0.5f;
                float runeBand = Mathf.Pow(runeWave, 3.0f) * Mathf.Exp(-Mathf.Pow((v - 0.55f) / 0.25f, 2f)) * 0.55f;

                // Smooth taper at root & tip
                float endMask = SmoothStep(0f, 0.10f, u) * (1f - SmoothStep(0.86f, 1f, u));
                float intensity = Mathf.Clamp01((outerEdge + centerSpine + innerGlow + runeBand) * endMask);

                Color col = Color.Lerp(new Color(0.10f, 0.95f, 0.34f), new Color(0.88f, 1f, 0.90f), Mathf.Clamp01(outerEdge * 0.75f + centerSpine * 0.55f));
                px[y * width + x] = new Color(col.r, col.g, col.b, intensity);
            }
        }

        tex.SetPixels(px);
        tex.Apply();
        return tex;
    }

    public static Texture2D GenerateSummonRingTexture(int size = 512)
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
                if (r > 1f) { px[y * size + x] = Color.clear; continue; }

                float ang = Mathf.Atan2(dy, dx);

                // Dual concentric emerald rings
                float outerRing = Mathf.Exp(-Mathf.Pow((r - 0.88f) / 0.030f, 2f));
                float innerRing = Mathf.Exp(-Mathf.Pow((r - 0.60f) / 0.025f, 2f)) * 0.85f;

                // 6 swirling curved scythe-blade motifs between inner & outer rings
                float swirlAngle = ang * 6f + (r - 0.74f) * 14f;
                float bladeArc = Mathf.Pow(Mathf.Clamp01(Mathf.Sin(swirlAngle)), 3.2f);
                float radialBand = Mathf.Exp(-Mathf.Pow((r - 0.74f) / 0.11f, 2f));
                float bladePattern = bladeArc * radialBand * 0.95f;

                // Soft inner aura
                float centerAura = Mathf.Exp(-Mathf.Pow((r - 0.35f) / 0.16f, 2f)) * 0.25f;

                float alpha = Mathf.Clamp01(outerRing + innerRing + bladePattern + centerAura);
                Color col = Color.Lerp(new Color(0.14f, 0.95f, 0.36f), new Color(0.82f, 1f, 0.88f), Mathf.Clamp01(outerRing * 0.8f));
                px[y * size + x] = new Color(col.r, col.g, col.b, alpha);
            }
        }

        tex.SetPixels(px);
        tex.Apply();
        return tex;
    }

    public static Texture2D GenerateScytheSparkTexture(int size = 128)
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
                float glow = Mathf.Exp(-r * r * 6.5f);
                float core = Mathf.Exp(-r * r * 26f);
                float alpha = Mathf.Clamp01((glow * 0.75f + core * 0.85f) * (1f - SmoothStep(0.75f, 1f, r)));
                px[y * size + x] = new Color(0.86f, 1f, 0.90f, alpha);
            }
        }

        tex.SetPixels(px);
        tex.Apply();
        return tex;
    }

    public static Texture2D GenerateScytheMistTexture(int size = 256)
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

                float radialMask = Mathf.Pow(1f - r, 1.8f);
                float n1 = Mathf.PerlinNoise(nx * 4.5f + 1.3f, ny * 4.5f + 2.7f);
                float n2 = Mathf.PerlinNoise(nx * 9.5f + 5.1f, ny * 9.5f + 3.4f) * 0.5f;
                float cloud = Mathf.Clamp01((n1 * 0.72f + n2 * 0.45f) * radialMask * 1.45f);
                px[y * size + x] = new Color(0.10f, 0.42f, 0.18f, cloud);
            }
        }

        tex.SetPixels(px);
        tex.Apply();
        return tex;
    }

    // =========================================================================
    // RUNTIME SELF-HEALING 4-LAYER FALLBACK (WORKS IMMEDIATELY EVEN BEFORE MENU 31)
    // =========================================================================

    private void EnsureVFXHierarchyReady()
    {
        if (layer2AOrbitingScythesPivot != null &&
            layer1SummoningRing != null &&
            layer2BSwirlingWindRing != null &&
            layer3OrbitalSoulSparks != null &&
            layer4ADispersalShockwave != null &&
            layer4BCursedMist != null)
        {
            return;
        }

        if (_rtScytheMesh == null) _rtScytheMesh = CreateCurvedEnergyScythe3DMesh();
        if (_rtBladeTex == null) _rtBladeTex = GenerateScytheBladeTexture(256, 128);
        if (_rtRingTex == null) _rtRingTex = GenerateSummonRingTexture(256);
        if (_rtSparkTex == null) _rtSparkTex = GenerateScytheSparkTexture(128);
        if (_rtMistTex == null) _rtMistTex = GenerateScytheMistTexture(128);

        Material bladeMat = CreateRuntimeMaterial(true, new Color(0.18f * 4.2f, 1f * 4.2f, 0.38f * 4.2f, 1f), _rtBladeTex);
        Material coreMat = CreateRuntimeMaterial(true, new Color(0.85f * 5.0f, 1f * 5.0f, 0.90f * 5.0f, 1f), _rtSparkTex);
        Material ringMat = CreateRuntimeMaterial(true, new Color(0.16f * 4.2f, 1f * 4.2f, 0.36f * 4.2f, 1f), _rtRingTex);
        Material sparkMat = CreateRuntimeMaterial(true, new Color(0.75f * 4.6f, 1f * 4.6f, 0.82f * 4.6f, 1f), _rtSparkTex);
        Material mistMat = CreateRuntimeMaterial(false, new Color(0.10f, 0.45f, 0.18f, 0.78f), _rtMistTex);

        if (vfxRootPivot == null)
        {
            Transform existingRoot = transform.Find("VFX_OrbitingGreenScythes_Root");
            if (existingRoot == null)
            {
                GameObject rootGo = new GameObject("VFX_OrbitingGreenScythes_Root");
                rootGo.transform.SetParent(transform, false);
                rootGo.transform.localPosition = new Vector3(0f, waistHeightOffset, 0f);
                existingRoot = rootGo.transform;
            }
            vfxRootPivot = existingRoot;
        }

        // Layer 1: Emerald Summoning Ring (0.00s - 0.42s)
        if (layer1SummoningRing == null)
        {
            ParticleSystem ps = CreateStoppedPS(vfxRootPivot, "L1_Anticipation_EmeraldSummoningRing");
            var m = ps.main;
            m.duration = 0.45f; m.loop = false; m.playOnAwake = false;
            m.startLifetime = 0.42f; m.startSpeed = 0f; m.startSize = 3.8f;
            m.startColor = new Color(0.16f * 4.2f, 1f * 4.2f, 0.36f * 4.2f, 1f);
            m.simulationSpace = ParticleSystemSimulationSpace.Local;
            var em = ps.emission; em.rateOverTime = 0f; em.SetBursts(new[] { new ParticleSystem.Burst(0f, 1) });
            var sh = ps.shape; sh.enabled = false;
            var rot = ps.rotationOverLifetime; rot.enabled = true; rot.separateAxes = true;
            rot.y = 180f * Mathf.Deg2Rad; rot.z = 180f * Mathf.Deg2Rad;
            var sz = ps.sizeOverLifetime; sz.enabled = true;
            sz.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 0.25f), new Keyframe(0.45f, 1.05f), new Keyframe(1f, 1.20f)));
            var ren = ps.GetComponent<ParticleSystemRenderer>();
            ren.renderMode = ParticleSystemRenderMode.HorizontalBillboard; ren.material = ringMat;
            layer1SummoningRing = ps;
        }

        // Layer 2A: 3x 3D Orbiting Scythes Pivot + InnerCore + TrailRenderer
        if (layer2AOrbitingScythesPivot == null)
        {
            GameObject pivotGo = new GameObject("L2A_Main_OrbitingScythesPivot");
            pivotGo.transform.SetParent(vfxRootPivot, false);
            layer2AOrbitingScythesPivot = pivotGo.transform;
            scytheBladeTrails = new TrailRenderer[3];

            for (int i = 0; i < 3; i++)
            {
                float angleDeg = i * 120f;
                float angleRad = angleDeg * Mathf.Deg2Rad;

                GameObject bladeGo = new GameObject($"ScytheBlade_{i + 1}");
                bladeGo.transform.SetParent(layer2AOrbitingScythesPivot, false);
                bladeGo.transform.localPosition = new Vector3(Mathf.Cos(angleRad) * orbitRadius, 0f, Mathf.Sin(angleRad) * orbitRadius);
                bladeGo.transform.localRotation = Quaternion.Euler(14f, -angleDeg, -18f);

                MeshFilter mf = bladeGo.AddComponent<MeshFilter>();
                mf.sharedMesh = _rtScytheMesh;
                MeshRenderer mr = bladeGo.AddComponent<MeshRenderer>();
                mr.sharedMaterial = bladeMat;
                mr.shadowCastingMode = ShadowCastingMode.Off;
                mr.receiveShadows = false;

                // InnerCore
                GameObject coreGo = new GameObject("InnerCore");
                coreGo.transform.SetParent(bladeGo.transform, false);
                coreGo.transform.localScale = new Vector3(0.92f, 0.85f, 0.92f);
                MeshFilter cmf = coreGo.AddComponent<MeshFilter>();
                cmf.sharedMesh = _rtScytheMesh;
                MeshRenderer cmr = coreGo.AddComponent<MeshRenderer>();
                cmr.sharedMaterial = coreMat;
                cmr.shadowCastingMode = ShadowCastingMode.Off;
                cmr.receiveShadows = false;

                // Blade-tip TrailRenderer
                GameObject trailGo = new GameObject("BladeTipTrail");
                trailGo.transform.SetParent(bladeGo.transform, false);
                trailGo.transform.localPosition = new Vector3(0.24f, 0.04f, 0.96f);
                TrailRenderer tr = trailGo.AddComponent<TrailRenderer>();
                tr.time = 0.22f;
                tr.minVertexDistance = 0.05f;
                tr.widthCurve = new AnimationCurve(new Keyframe(0f, 0.55f), new Keyframe(0.45f, 0.22f), new Keyframe(1f, 0f));
                tr.sharedMaterial = coreMat;
                tr.shadowCastingMode = ShadowCastingMode.Off;
                tr.receiveShadows = false;
                tr.emitting = false;
                scytheBladeTrails[i] = tr;
            }
        }

        // Layer 2B: Swirling Wind Ring
        if (layer2BSwirlingWindRing == null)
        {
            ParticleSystem ps = CreateStoppedPS(vfxRootPivot, "L2B_Main_SwirlingWindRing");
            var m = ps.main;
            m.duration = 1.0f; m.loop = true; m.playOnAwake = false;
            m.startLifetime = 0.45f; m.startSpeed = 0f; m.startSize = 3.55f;
            m.startColor = new Color(0.08f * 3.2f, 0.85f * 3.2f, 0.24f * 3.2f, 0.85f);
            m.simulationSpace = ParticleSystemSimulationSpace.Local;
            var em = ps.emission; em.rateOverTime = 8f;
            var sh = ps.shape; sh.enabled = false;
            var rot = ps.rotationOverLifetime; rot.enabled = true; rot.separateAxes = true;
            rot.y = 480f * Mathf.Deg2Rad; rot.z = 480f * Mathf.Deg2Rad;
            var ren = ps.GetComponent<ParticleSystemRenderer>();
            ren.renderMode = ParticleSystemRenderMode.HorizontalBillboard; ren.material = ringMat;
            layer2BSwirlingWindRing = ps;
        }

        // Layer 3: Orbital Soul Sparks
        if (layer3OrbitalSoulSparks == null)
        {
            ParticleSystem ps = CreateStoppedPS(vfxRootPivot, "L3_Secondary_OrbitalSoulSparks");
            var m = ps.main;
            m.duration = 1.0f; m.loop = true; m.playOnAwake = false;
            m.startLifetime = new ParticleSystem.MinMaxCurve(0.35f, 0.65f);
            m.startSpeed = 0.2f;
            m.startSize = new ParticleSystem.MinMaxCurve(0.08f, 0.16f);
            m.startColor = new Color(0.75f * 4.6f, 1f * 4.6f, 0.82f * 4.6f, 1f);
            m.simulationSpace = ParticleSystemSimulationSpace.Local;
            var em = ps.emission; em.rateOverTime = 55f;
            var sh = ps.shape;
            sh.enabled = true; sh.shapeType = ParticleSystemShapeType.Donut;
            sh.radius = orbitRadius; sh.donutRadius = 0.25f;
            sh.rotation = new Vector3(-90f, 0f, 0f);
            var vel = ps.velocityOverLifetime;
            vel.enabled = true; vel.space = ParticleSystemSimulationSpace.Local;
            vel.orbitalY = 7.5f;
            var ren = ps.GetComponent<ParticleSystemRenderer>();
            ren.renderMode = ParticleSystemRenderMode.Stretch;
            ren.velocityScale = 0.05f; ren.lengthScale = 3.8f; ren.material = sparkMat;
            layer3OrbitalSoulSparks = ps;
        }

        // Layer 4A: Dispersal Shockwave (World, Size 5.2, Burst 2)
        if (layer4ADispersalShockwave == null)
        {
            ParticleSystem ps = CreateStoppedPS(vfxRootPivot, "L4A_Residual_DispersalShockwave");
            var m = ps.main;
            m.duration = 0.55f; m.loop = false; m.playOnAwake = false;
            m.startLifetime = 0.45f; m.startSpeed = 0f; m.startSize = 5.2f;
            m.startColor = new Color(0.22f * 4.5f, 1f * 4.5f, 0.42f * 4.5f, 1f);
            m.simulationSpace = ParticleSystemSimulationSpace.World;
            var em = ps.emission; em.rateOverTime = 0f;
            em.SetBursts(new[] { new ParticleSystem.Burst(0f, 1), new ParticleSystem.Burst(0.08f, 1) });
            var sh = ps.shape; sh.enabled = false;
            var sz = ps.sizeOverLifetime; sz.enabled = true;
            sz.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 0.35f), new Keyframe(1f, 1.35f)));
            var ren = ps.GetComponent<ParticleSystemRenderer>();
            ren.renderMode = ParticleSystemRenderMode.HorizontalBillboard; ren.material = ringMat;
            layer4ADispersalShockwave = ps;
        }

        // Layer 4B: Cursed Mist (Alpha Blend, Circle Radius 1.65, Burst 14)
        if (layer4BCursedMist == null)
        {
            ParticleSystem ps = CreateStoppedPS(vfxRootPivot, "L4B_Residual_CursedMist");
            var m = ps.main;
            m.duration = 1.2f; m.loop = false; m.playOnAwake = false;
            m.startLifetime = new ParticleSystem.MinMaxCurve(0.75f, 1.25f);
            m.startSpeed = new ParticleSystem.MinMaxCurve(0.8f, 2.2f);
            m.startSize = new ParticleSystem.MinMaxCurve(1.1f, 1.9f);
            m.startColor = new Color(0.08f, 0.42f, 0.16f, 0.72f);
            m.simulationSpace = ParticleSystemSimulationSpace.World;
            var em = ps.emission; em.rateOverTime = 0f;
            em.SetBursts(new[] { new ParticleSystem.Burst(0f, 14) });
            var sh = ps.shape;
            sh.enabled = true; sh.shapeType = ParticleSystemShapeType.Circle;
            sh.radius = orbitRadius; sh.rotation = new Vector3(-90f, 0f, 0f);
            var ren = ps.GetComponent<ParticleSystemRenderer>();
            ren.renderMode = ParticleSystemRenderMode.Billboard; ren.material = mistMat;
            layer4BCursedMist = ps;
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

    private static Material CreateRuntimeMaterial(bool additive, Color baseColor, Texture2D tex)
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

    private static float SmoothStep(float e0, float e1, float x)
    {
        float t = Mathf.Clamp01((x - e0) / Mathf.Max(0.0001f, e1 - e0));
        return t * t * (3f - 2f * t);
    }
}
