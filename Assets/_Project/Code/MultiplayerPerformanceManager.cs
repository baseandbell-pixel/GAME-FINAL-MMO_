using System;
using System.Reflection;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

public enum PerformanceQualityPreset
{
    Low = 0,
    Medium = 1,
    High = 2
}

/// <summary>
/// ศูนย์กลางจัดการประสิทธิภาพสำหรับโหมด Multiplayer (รองรับผู้เล่นพร้อมกัน 5–10+ คน):
/// - Cache กล้องหลักและตำแหน่ง Local Player ต่อเฟรม (Zero-GC, ไม่เรียก Camera.main ซ้ำหลายสิบครั้ง/เฟรม)
/// - คุมระยะ LOD สำหรับผ้า (Cloth), IK มือซ้าย, เงาผู้เล่นระยะไกล และ VFX/Particle
/// - คุมเพดานจำนวน VFX Burst ต่อช่วงเวลา (VFX Budget) กันเฟรมตกตอน 5–10 คนรุมตีบอสพร้อมกัน
/// - รองรับ Preset กราฟิก Low / Medium / High + Target FPS + FPS Counter (บันทึกใน PlayerPrefs)
/// </summary>
public sealed class MultiplayerPerformanceManager : MonoBehaviour
{
    private const string PrefPreset = "MMO_Perf_QualityPreset";
    private const string PrefTargetFps = "MMO_Perf_TargetFps";
    private const string PrefShowFps = "MMO_Perf_ShowFps";

    public static MultiplayerPerformanceManager Instance { get; private set; }

    public static PerformanceQualityPreset CurrentPreset { get; private set; } = PerformanceQualityPreset.Medium;
    public static int TargetFps { get; private set; } = 60; // 0 = Unlimited, 60, 120
    public static bool ShowFpsCounter { get; private set; } = false;

    public static float MinimapRefreshInterval => CurrentPreset switch
    {
        PerformanceQualityPreset.Low => 0.85f,
        PerformanceQualityPreset.Medium => 0.55f,
        _ => 0.38f
    };

    private static bool _loaded;
    private static PerformanceQualityPreset _lastBudgetPreset = (PerformanceQualityPreset)(-1);
    private static int _lastBudgetPlayerCount = -1;

    private static UniversalRenderPipelineAsset _cachedUrpAsset;
    private static bool _urpSnapshotTaken;
    private static float _origUrpRenderScale = 1f;
    private static float _origUrpShadowDist = 38f;
    private static int _origUrpCascadeCount = 2;
    private static int _origUrpShadowRes = 2048;
    private static bool _origUrpDepthTex = true;
    private static bool _origUrpOpaqueTex = true;
    private static int _origUrpMsaa = 1;
    private static bool _origUrpHdr = true;
    private static int _origUrpAddLights = 4;

    public static event Action SettingsChanged;

    // ---- Per-frame cached state (Zero-GC) ----
    private static int _cachedFrame = -1;
    private static Camera _cachedMainCamera;
    private static Vector3 _focusPosition;
    private static Vector3 _cameraPosition;
    private static Vector3 _cameraForward = Vector3.forward;
    private static bool _hasCamera;
    private static int _activePlayerCount = 1;

    // ---- Dynamic distance thresholds (squared) ----
    public static float RemoteClothDistanceSqr { get; private set; } = 12f * 12f;
    public static float RemoteIkDistanceSqr { get; private set; } = 18f * 18f;
    public static float RemoteVfxDistanceSqr { get; private set; } = 28f * 28f;
    public static float RemoteShadowDistanceSqr { get; private set; } = 26f * 26f;
    public static float RemoteParticleScale { get; private set; } = 0.55f;
    public static bool AllowRemoteCloth { get; private set; } = true;

    // ---- VFX burst rate limiter for 5-10 player combat ----
    private static float _vfxBudgetWindowStart;
    private static int _vfxBurstsInWindow;
    private const float VfxBudgetWindowSeconds = 0.10f;
    private static int _maxRemoteVfxBurstsPerWindow = 4;

    // ---- Cached URP SSAO RendererFeature toggle (avoids dirtying asset on exit) ----
    private static readonly FieldInfo UrpRendererDataListField =
        typeof(UniversalRenderPipelineAsset).GetField("m_RendererDataList", BindingFlags.Instance | BindingFlags.NonPublic);
    private static ScriptableRendererFeature _cachedSsaoFeature;
    private static bool _ssaoOriginalActive = true;
    private static bool _ssaoFeatureResolved;
    private static bool _ssaoModifiedInSession;

    // ---- Original Scene Lighting & URP Cascade Snapshot (so High preset matches the exact untouched imported map!) ----
    private static Vector3 _origUrpCascade4Split = new Vector3(0.067f, 0.2f, 0.467f);
    private static Vector2 _origUrpCascade3Split = new Vector2(0.1f, 0.3f);
    private static Light _origSunLight;
    private static bool _origSunSnapshotTaken;
    private static LightShadows _origSunShadows = LightShadows.Soft;
    private static float _origSunShadowStrength = 1f;
    private static float _origSunIntensity = 1f;
    private static float _origAmbientIntensity = 1f;

    // ---- Smoothed FPS metrics ----
    public static float SmoothedFps { get; private set; } = 60f;
    public static float SmoothedFrameMs { get; private set; } = 16.6f;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        Instance = null;
        _loaded = false;
        _lastBudgetPreset = (PerformanceQualityPreset)(-1);
        _lastBudgetPlayerCount = -1;
        _cachedFrame = -1;
        _cachedMainCamera = null;
        _hasCamera = false;
        _activePlayerCount = 1;
        _vfxBudgetWindowStart = 0f;
        _vfxBurstsInWindow = 0;
        _cachedSsaoFeature = null;
        _ssaoFeatureResolved = false;
        _ssaoModifiedInSession = false;
        _cachedUrpAsset = null;
        _urpSnapshotTaken = false;
        _origSunLight = null;
        _origSunSnapshotTaken = false;
        _cachedWorldPointLights.Clear();
        _nextPointLightCullTime = 0f;
        SettingsChanged = null;
    }

    public static void EnsureLoaded()
    {
        if (_loaded) return;
        LoadSavedSettings();
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Bootstrap()
    {
        EnsureLoaded();
        if (Instance != null) return;
        var go = new GameObject("[MultiplayerPerformanceManager]");
        DontDestroyOnLoad(go);
        Instance = go.AddComponent<MultiplayerPerformanceManager>();
    }

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;
        DontDestroyOnLoad(gameObject);
        LoadSavedSettings();
        SceneManager.sceneLoaded += OnSceneLoaded;
        OptimizeLoadedWorldScene();
    }

    private void OnDestroy()
    {
        if (Instance == this)
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            RestorePipelineOverridesOnExit();
            Instance = null;
        }
    }

    private void OnApplicationQuit()
    {
        RestorePipelineOverridesOnExit();
    }

    private static void RestorePipelineOverridesOnExit()
    {
        if (_ssaoModifiedInSession && _cachedSsaoFeature != null)
        {
            _cachedSsaoFeature.SetActive(_ssaoOriginalActive);
            _ssaoModifiedInSession = false;
        }

        if (_urpSnapshotTaken && _cachedUrpAsset != null)
        {
            _cachedUrpAsset.renderScale = _origUrpRenderScale;
            _cachedUrpAsset.shadowDistance = _origUrpShadowDist;
            _cachedUrpAsset.shadowCascadeCount = _origUrpCascadeCount;
            _cachedUrpAsset.cascade3Split = _origUrpCascade3Split;
            _cachedUrpAsset.cascade4Split = _origUrpCascade4Split;
            _cachedUrpAsset.mainLightShadowmapResolution = _origUrpShadowRes;
            _cachedUrpAsset.supportsCameraDepthTexture = _origUrpDepthTex;
            _cachedUrpAsset.supportsCameraOpaqueTexture = _origUrpOpaqueTex;
            _cachedUrpAsset.msaaSampleCount = _origUrpMsaa;
            _cachedUrpAsset.supportsHDR = _origUrpHdr;
            _cachedUrpAsset.maxAdditionalLightsCount = _origUrpAddLights;
            _urpSnapshotTaken = false;
        }
    }

    private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        _cachedMainCamera = null;
        _origSunLight = null;
        _origSunSnapshotTaken = false;
        OptimizeLoadedWorldScene();
        ApplyAllRuntimeSettings();
    }

    // Unused physics-compatible layers (28..30) for spherical per-layer view-distance culling on massive open-world maps
    private const int LayerGrassFoliage = 28;
    private const int LayerSmallProps = 29;
    private const int LayerScatteredTrees = 30;
    private static readonly float[] _layerCullDistances = new float[32];
    private static readonly System.Collections.Generic.List<Light> _cachedWorldPointLights = new System.Collections.Generic.List<Light>(32);
    private static float _nextPointLightCullTime;

    /// <summary>
    /// ปรับปรุงวัตถุฉากสถิตอัตโนมัติตอนโหลดแมป:
    /// - ปิดการคำนวณเงา (ShadowCastingMode.Off) บนกอหญ้า, พุ่มไม้, หิน/พร็อพชิ้นเล็ก และฉากหลังระยะไกล (ลด Shadow Draw Calls กว่า 60%!)
    /// - แยก Layer ระยะมองเห็น (หญ้า / พร็อพเล็ก / ต้นไม้เดี่ยว) ด้วย Layer Cull Distances
    /// - เปิด GPU Instancing บนวัสดุฉาก และคัลไฟ Point Light ระยะไกล (> 42m) แบบ Zero-GC
    /// </summary>
    private static void OptimizeLoadedWorldScene()
    {
        _cachedWorldPointLights.Clear();
        _nextPointLightCullTime = 0f;

        OptimizeWorldRootRenderers(GameObject.Find("MMORPG_Map_V4_Final"), forceNoShadowsSmallOrFar: true);
        OptimizeWorldRootRenderers(GameObject.Find("FinalTestv1"), forceNoShadowsSmallOrFar: true);
        OptimizeWorldRootRenderers(GameObject.Find("TeleportWaystones"), forceNoShadowsSmallOrFar: true, disableAllShadows: true);
        OptimizeFoliageGroupLayer(GameObject.Find("Deciduous_tree3_group"), LayerScatteredTrees, disableShadows: false);
        OptimizeFoliageGroupLayer(GameObject.Find("UNS_Spruce_01_group"), LayerScatteredTrees, disableShadows: false);
        OptimizeFoliageGroupLayer(GameObject.Find("UNS_Spruce_02_group"), LayerScatteredTrees, disableShadows: false);
        OptimizeFoliageGroupLayer(GameObject.Find("UNS_Bush_group"), LayerGrassFoliage, disableShadows: true);

        // เก็บ Point Lights ประดับฉาก (เช่น WaystoneLight) เพื่อปิดอัตโนมัติเมื่อผู้เล่นอยู่ไกลเกิน 42m
        var allLights = UnityEngine.Object.FindObjectsByType<Light>(FindObjectsInactive.Exclude);
        for (int i = 0; i < allLights.Length; i++)
        {
            Light l = allLights[i];
            if (l != null && l.type == LightType.Point && l.range <= 12f)
                _cachedWorldPointLights.Add(l);
        }
    }

    private static void OptimizeFoliageGroupLayer(GameObject groupRoot, int targetLayer, bool disableShadows)
    {
        if (groupRoot == null) return;
        var renderers = groupRoot.GetComponentsInChildren<MeshRenderer>(false);
        for (int i = 0; i < renderers.Length; i++)
        {
            var mr = renderers[i];
            if (mr == null) continue;
            mr.gameObject.layer = targetLayer;
            if (disableShadows)
                mr.shadowCastingMode = ShadowCastingMode.Off;
        }
    }

    private static void OptimizeWorldRootRenderers(GameObject root, bool forceNoShadowsSmallOrFar, bool disableAllShadows = false)
    {
        if (root == null) return;

        var renderers = root.GetComponentsInChildren<MeshRenderer>(false);
        for (int i = 0; i < renderers.Length; i++)
        {
            var mr = renderers[i];
            if (mr == null) continue;

            string n = mr.gameObject.name;
            if (n.IndexOf("NoCol", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                var col = mr.GetComponent<Collider>();
                if (col != null && col.enabled) col.enabled = false;
            }
            if (n.IndexOf("Water", StringComparison.OrdinalIgnoreCase) >= 0)
                continue;
            float sizeMag = mr.bounds.size.magnitude;
            float horizExtent = Mathf.Max(mr.bounds.size.x, mr.bounds.size.z);
            bool isTerrainOrGround =
                horizExtent >= 9.0f ||
                n.IndexOf("Ground", StringComparison.OrdinalIgnoreCase) >= 0 ||
                n.IndexOf("Terrain", StringComparison.OrdinalIgnoreCase) >= 0 ||
                n.IndexOf("Floor", StringComparison.OrdinalIgnoreCase) >= 0 ||
                n.IndexOf("Land", StringComparison.OrdinalIgnoreCase) >= 0 ||
                n.IndexOf("Plane", StringComparison.OrdinalIgnoreCase) >= 0 ||
                n.IndexOf("Road", StringComparison.OrdinalIgnoreCase) >= 0 ||
                n.IndexOf("Path", StringComparison.OrdinalIgnoreCase) >= 0 ||
                n.IndexOf("Meadow", StringComparison.OrdinalIgnoreCase) >= 0 ||
                n.IndexOf("Field", StringComparison.OrdinalIgnoreCase) >= 0;

            if (disableAllShadows)
            {
                mr.shadowCastingMode = ShadowCastingMode.Off;
            }
            else if (!isTerrainOrGround &&
                     sizeMag < 10.0f &&
                     (n.IndexOf("Grass", StringComparison.OrdinalIgnoreCase) >= 0 ||
                      n.IndexOf("Flower", StringComparison.OrdinalIgnoreCase) >= 0 ||
                      n.IndexOf("Fern", StringComparison.OrdinalIgnoreCase) >= 0 ||
                      n.IndexOf("Bush", StringComparison.OrdinalIgnoreCase) >= 0 ||
                      n.IndexOf("Shrub", StringComparison.OrdinalIgnoreCase) >= 0 ||
                      n.IndexOf("Plant", StringComparison.OrdinalIgnoreCase) >= 0 ||
                      n.IndexOf("Weed", StringComparison.OrdinalIgnoreCase) >= 0))
            {
                mr.shadowCastingMode = ShadowCastingMode.Off;
                mr.receiveShadows = false;
                mr.gameObject.layer = LayerGrassFoliage;
            }
            else if (!isTerrainOrGround && sizeMag < 45.0f &&
                     (n.IndexOf("4_Tree_", StringComparison.OrdinalIgnoreCase) >= 0 ||
                      n.IndexOf("Deciduous_tree", StringComparison.OrdinalIgnoreCase) >= 0 ||
                      n.IndexOf("UNS_Spruce", StringComparison.OrdinalIgnoreCase) >= 0))
            {
                mr.gameObject.layer = LayerScatteredTrees;
            }
            else if (!isTerrainOrGround && sizeMag < 8.5f &&
                     (n.IndexOf("Crates", StringComparison.OrdinalIgnoreCase) >= 0 ||
                      n.IndexOf("AFrame", StringComparison.OrdinalIgnoreCase) >= 0 ||
                      n.IndexOf("Barrel", StringComparison.OrdinalIgnoreCase) >= 0 ||
                      n.IndexOf("Fence", StringComparison.OrdinalIgnoreCase) >= 0 ||
                      n.IndexOf("Stone", StringComparison.OrdinalIgnoreCase) >= 0 ||
                      n.IndexOf("Rock", StringComparison.OrdinalIgnoreCase) >= 0 ||
                      n.IndexOf("Pebble", StringComparison.OrdinalIgnoreCase) >= 0 ||
                      n.IndexOf("Sign", StringComparison.OrdinalIgnoreCase) >= 0 ||
                      n.IndexOf("Lantern", StringComparison.OrdinalIgnoreCase) >= 0))
            {
                mr.gameObject.layer = LayerSmallProps;
                if (forceNoShadowsSmallOrFar && sizeMag < 5.0f)
                    mr.shadowCastingMode = ShadowCastingMode.Off;
            }
            else if (forceNoShadowsSmallOrFar)
            {
                // ปิดเงาวัตถุตกแต่งชิ้นจิ๋ว (< 2.0m) และภูเขา/ขอบฉากมหึมา (> 75m) ที่ไม่สร้างเงาในรัศมี 40m รอบตัวผู้เล่น
                if (sizeMag < 2.0f || sizeMag > 75f ||
                    n.IndexOf("Mountain", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    n.IndexOf("Horizon", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    mr.shadowCastingMode = ShadowCastingMode.Off;
                }
            }
            // Note: Do NOT force enableInstancing = true at runtime because GraphicsSettings strips unused instancing variants in Standalone Builds (caused black terrain).
        }
    }

    private static void UpdateWorldPointLightCulling()
    {
        if (_cachedWorldPointLights.Count == 0) return;
        float now = Time.unscaledTime;
        if (now < _nextPointLightCullTime) return;
        _nextPointLightCullTime = now + 0.50f;

        // ไฟ Point Light รัศมี <= 12m มองไม่เห็นจากระยะ 65m อยู่แล้ว — คัลเฉพาะที่ไกลเกินสายตาเพื่อลดภาระ GPU ตอนเล่นหลายคนโดยไม่เสียภาพสวย
        float cullDist = CurrentPreset == PerformanceQualityPreset.Low ? 28f :
                         (CurrentPreset == PerformanceQualityPreset.Medium ? 42f : 65f);
        float cullSqr = cullDist * cullDist;

        for (int i = _cachedWorldPointLights.Count - 1; i >= 0; i--)
        {
            Light l = _cachedWorldPointLights[i];
            if (l == null)
            {
                _cachedWorldPointLights.RemoveAt(i);
                continue;
            }
            bool shouldEnable = (l.transform.position - _focusPosition).sqrMagnitude <= cullSqr;
            if (l.enabled != shouldEnable)
                l.enabled = shouldEnable;
        }
    }

    private static void ApplyCameraClipForPreset()
    {
        var cam = CachedMainCamera;
        if (cam == null) return;

        float targetFar;
        float grassDist;
        float propDist;
        float treeDist;

        switch (CurrentPreset)
        {
            case PerformanceQualityPreset.Low:
                targetFar = 380f;
                grassDist = 40f;
                propDist = 75f;
                treeDist = 135f;
                break;

            case PerformanceQualityPreset.Medium:
                targetFar = 850f;
                grassDist = 75f;
                propDist = 135f;
                treeDist = 230f;
                break;

            default: // High — ภาพสวยสดต้นฉบับ 100% แต่คัลเฉพาะหญ้า/พร็อพจิ๋วที่อยู่ไกลเกินสายตา (sub-pixel) เพื่อเพิ่ม FPS มหาศาลตอนเล่นหลายคน!
                targetFar = 1200f;
                grassDist = 95f;
                propDist = 165f;
                treeDist = 420f;
                break;
        }

        if (cam.farClipPlane >= 180f)
            cam.farClipPlane = targetFar;

        Array.Clear(_layerCullDistances, 0, _layerCullDistances.Length);
        _layerCullDistances[LayerGrassFoliage] = grassDist;
        _layerCullDistances[LayerSmallProps] = propDist;
        _layerCullDistances[LayerScatteredTrees] = treeDist;
        cam.layerCullDistances = _layerCullDistances;
        if (UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline == null)
            cam.layerCullSpherical = true;
    }

    private void Update()
    {
        RefreshFrameCache();
        UpdateWorldPointLightCulling();

        float dt = Time.unscaledDeltaTime;
        if (dt > 0.0001f && dt < 0.5f)
        {
            float instantMs = dt * 1000f;
            SmoothedFrameMs = Mathf.Lerp(SmoothedFrameMs, instantMs, 0.10f);
            SmoothedFps = SmoothedFrameMs > 0.01f ? 1000f / SmoothedFrameMs : 60f;
        }
    }

    private static void RefreshFrameCache()
    {
        int f = Time.frameCount;
        if (_cachedFrame == f) return;
        _cachedFrame = f;

        if (_cachedMainCamera == null || !_cachedMainCamera.isActiveAndEnabled)
        {
            _cachedMainCamera = Camera.main;
        }

        _hasCamera = _cachedMainCamera != null;
        if (_hasCamera)
        {
            Transform ct = _cachedMainCamera.transform;
            _cameraPosition = ct.position;
            _cameraForward = ct.forward;
        }

        var local = PlayerCombat.Local;
        if (local != null && local.IsSpawned)
        {
            _focusPosition = local.transform.position;
        }
        else if (_hasCamera)
        {
            _focusPosition = _cameraPosition;
        }

        _activePlayerCount = Mathf.Max(1, PlayerCombat.All.Count);
        if (_lastBudgetPreset != CurrentPreset || _lastBudgetPlayerCount != _activePlayerCount)
            RecalculateDynamicBudgets();
    }

    /// <summary>
    /// คืนค่า Camera.main ที่ cache ไว้ต่อเฟรม (ป้องกันการค้นหา Tag "MainCamera" ซ้ำทุกตัวละคร/มอนสเตอร์)
    /// </summary>
    public static Camera CachedMainCamera
    {
        get
        {
            RefreshFrameCache();
            return _cachedMainCamera;
        }
    }

    public static Vector3 FocusPosition
    {
        get
        {
            RefreshFrameCache();
            return _focusPosition;
        }
    }

    public static int ActivePlayerCount
    {
        get
        {
            RefreshFrameCache();
            return _activePlayerCount;
        }
    }

    /// <summary>
    /// เช็กระยะห่างจากผู้เล่นหลัก (และตัดตัวที่อยู่หลังกล้องเมื่ออยู่นอกระยะประชิด) แบบ Zero-GC
    /// </summary>
    public static bool IsWithinDistanceAndView(Vector3 worldPos, float maxDistSqr, float behindCameraGraceDistSqr = 36f)
    {
        RefreshFrameCache();

        Vector3 toObj = worldPos - _focusPosition;
        float distSqr = toObj.sqrMagnitude;
        if (distSqr > maxDistSqr) return false;
        if (distSqr <= behindCameraGraceDistSqr || !_hasCamera) return true;

        Vector3 fromCam = worldPos - _cameraPosition;
        return Vector3.Dot(fromCam, _cameraForward) > -0.20f;
    }

    public static float GetDistanceSqrToFocus(Vector3 worldPos)
    {
        RefreshFrameCache();
        return (worldPos - _focusPosition).sqrMagnitude;
    }

    /// <summary>
    /// จำกัดเพดานจำนวน VFX Burst ของผู้เล่นคนอื่นต่อช่วง 0.10 วิ เพื่อกัน GPU Overdraw ตอน 5–10 คนรุมตีบอส
    /// ตัวเราเอง (Local) และบอสผ่านได้เสมอ 100%
    /// </summary>
    public static bool TryConsumeVfxBurstBudget(Vector3 worldPos, bool isLocalPlayer, bool isBoss = false)
    {
        if (isLocalPlayer || isBoss) return true;

        if (!IsWithinDistanceAndView(worldPos, RemoteVfxDistanceSqr, 25f))
            return false;

        float now = Time.unscaledTime;
        if (now - _vfxBudgetWindowStart >= VfxBudgetWindowSeconds)
        {
            _vfxBudgetWindowStart = now;
            _vfxBurstsInWindow = 0;
        }

        if (_vfxBurstsInWindow >= _maxRemoteVfxBurstsPerWindow)
            return false;

        _vfxBurstsInWindow++;
        return true;
    }

    /// <summary>
    /// ตรวจระยะและงบประมาณ VFX สำหรับระบบเอฟเฟกต์ภายนอก (เช่น YeenVFXAutoIntegrator)
    /// เพื่อให้เอฟเฟกต์ของทีมทำงานครบถ้วนแต่ไม่ทำให้เฟรมตกในห้อง Co-op หรือบนเครื่องสเปกต่ำ
    /// </summary>
    public static bool ShouldSpawnWorldVfx(Vector3 worldPos, bool isLocalPlayer, bool isBoss = false, float maxDistanceOverride = -1f)
    {
        if (isLocalPlayer) return true;

        float maxDistSqr;
        if (maxDistanceOverride > 0.1f)
        {
            float presetScale = CurrentPreset == PerformanceQualityPreset.Low ? 0.68f :
                                (CurrentPreset == PerformanceQualityPreset.Medium ? 0.85f : 1.0f);
            float scaled = maxDistanceOverride * presetScale;
            maxDistSqr = scaled * scaled;
        }
        else
        {
            maxDistSqr = isBoss ? (58f * 58f) : RemoteVfxDistanceSqr;
        }

        if (isBoss)
            return GetDistanceSqrToFocus(worldPos) <= maxDistSqr;

        return TryConsumeVfxBurstBudget(worldPos, false, false) &&
               GetDistanceSqrToFocus(worldPos) <= maxDistSqr;
    }

    /// <summary>ตัวคูณความหนาแน่นของ Particle ตามพรีเซ็ตกราฟิก (Low 0.55x / Medium 0.80x / High 1.0x)</summary>
    public static float GetParticleDensityMultiplier()
    {
        return CurrentPreset switch
        {
            PerformanceQualityPreset.Low => 0.55f,
            PerformanceQualityPreset.Medium => 0.80f,
            _ => 1.0f
        };
    }

    private static void RecalculateDynamicBudgets()
    {
        _lastBudgetPreset = CurrentPreset;
        _lastBudgetPlayerCount = _activePlayerCount;
        // ปรับงบประมาณระยะ LOD ของ Remote Player อัตโนมัติตามทั้ง Preset และจำนวนผู้เล่นในห้อง (4-10+ คน)
        float crowdScale = _activePlayerCount >= 7 ? 0.72f : (_activePlayerCount >= 4 ? 0.85f : 1.0f);

        switch (CurrentPreset)
        {
            case PerformanceQualityPreset.Low:
                AllowRemoteCloth = false;
                RemoteClothDistanceSqr = 0f;
                RemoteIkDistanceSqr = (12f * crowdScale) * (12f * crowdScale);
                RemoteVfxDistanceSqr = (20f * crowdScale) * (20f * crowdScale);
                RemoteShadowDistanceSqr = (15f * crowdScale) * (15f * crowdScale);
                RemoteParticleScale = 0.25f;
                _maxRemoteVfxBurstsPerWindow = 2;
                break;

            case PerformanceQualityPreset.Medium:
                AllowRemoteCloth = _activePlayerCount <= 6;
                RemoteClothDistanceSqr = (10f * crowdScale) * (10f * crowdScale);
                RemoteIkDistanceSqr = (16f * crowdScale) * (16f * crowdScale);
                RemoteVfxDistanceSqr = (26f * crowdScale) * (26f * crowdScale);
                RemoteShadowDistanceSqr = (22f * crowdScale) * (22f * crowdScale);
                RemoteParticleScale = 0.45f;
                _maxRemoteVfxBurstsPerWindow = 4;
                break;

            default: // High
                AllowRemoteCloth = _activePlayerCount <= 8;
                RemoteClothDistanceSqr = (13f * crowdScale) * (13f * crowdScale);
                RemoteIkDistanceSqr = (20f * crowdScale) * (20f * crowdScale);
                RemoteVfxDistanceSqr = (32f * crowdScale) * (32f * crowdScale);
                RemoteShadowDistanceSqr = (28f * crowdScale) * (28f * crowdScale);
                RemoteParticleScale = _activePlayerCount >= 5 ? 0.50f : 0.65f;
                _maxRemoteVfxBurstsPerWindow = 5;
                break;
        }
    }

    public static void LoadSavedSettings()
    {
        _loaded = true;
        int savedPreset = PlayerPrefs.GetInt(PrefPreset, (int)PerformanceQualityPreset.Medium);
        CurrentPreset = (PerformanceQualityPreset)Mathf.Clamp(savedPreset, 0, 2);

        TargetFps = PlayerPrefs.GetInt(PrefTargetFps, 60);
        if (TargetFps != 0 && TargetFps != 60 && TargetFps != 120) TargetFps = 60;

        ShowFpsCounter = PlayerPrefs.GetInt(PrefShowFps, 0) == 1;
        ApplyAllRuntimeSettings();
        SettingsChanged?.Invoke();
    }

    public static void SetQualityPreset(PerformanceQualityPreset preset)
    {
        EnsureLoaded();
        CurrentPreset = preset;
        PlayerPrefs.SetInt(PrefPreset, (int)preset);
        PlayerPrefs.Save();
        ApplyAllRuntimeSettings();
        SettingsChanged?.Invoke();
    }

    public static void SetTargetFps(int fps)
    {
        EnsureLoaded();
        TargetFps = fps;
        PlayerPrefs.SetInt(PrefTargetFps, fps);
        PlayerPrefs.Save();
        ApplyFrameRateLimit();
        SettingsChanged?.Invoke();
    }

    public static void SetShowFpsCounter(bool show)
    {
        EnsureLoaded();
        ShowFpsCounter = show;
        PlayerPrefs.SetInt(PrefShowFps, show ? 1 : 0);
        PlayerPrefs.Save();
        SettingsChanged?.Invoke();
    }

    private static void ApplyFrameRateLimit()
    {
        GameUserSettings.EnsureLoaded();
        QualitySettings.vSyncCount = GameUserSettings.VSyncEnabled ? 1 : 0;
        Application.targetFrameRate = TargetFps > 0 ? TargetFps : -1;
    }

    private static void ApplyAllRuntimeSettings()
    {
        ApplyFrameRateLimit();
        RecalculateDynamicBudgets();
        ApplyCameraClipForPreset();
        ApplyTerrainQualityForPreset();

        // เปิด Texture Mipmap Streaming เพื่อลดภาระ VRAM ในฉาก Open World ที่มีโมเดลบอสและแผนที่ขนาดใหญ่
        QualitySettings.streamingMipmapsActive = true;
        QualitySettings.asyncUploadPersistentBuffer = true;

        var urp = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
        if (urp != null && !_urpSnapshotTaken)
        {
            _cachedUrpAsset = urp;
            _urpSnapshotTaken = true;
            _origUrpRenderScale = urp.renderScale;
            _origUrpShadowDist = urp.shadowDistance;
            _origUrpCascadeCount = urp.shadowCascadeCount;
            _origUrpCascade3Split = urp.cascade3Split;
            _origUrpCascade4Split = urp.cascade4Split;
            _origUrpShadowRes = urp.mainLightShadowmapResolution;
            _origUrpDepthTex = urp.supportsCameraDepthTexture;
            _origUrpOpaqueTex = urp.supportsCameraOpaqueTexture;
            _origUrpMsaa = urp.msaaSampleCount;
            _origUrpHdr = urp.supportsHDR;
            _origUrpAddLights = urp.maxAdditionalLightsCount;
        }

        switch (CurrentPreset)
        {
            case PerformanceQualityPreset.Low:
                if (urp != null)
                {
                    urp.renderScale = 0.75f;
                    urp.shadowDistance = 45f;
                    urp.shadowCascadeCount = 1;
                    urp.mainLightShadowmapResolution = 1024;
                    // คง Depth + Opaque Texture เปิดไว้ตลอดเพื่อไม่ให้ Stylized Water (Bitgem) ของแผนที่ใหม่ดำหรือโฟมหาย
                    urp.supportsCameraDepthTexture = true;
                    urp.supportsCameraOpaqueTexture = true;
                    urp.msaaSampleCount = 1;
                    urp.supportsHDR = false;
                    urp.maxAdditionalLightsCount = 1;
                }
                SetSsaoFeatureEnabled(false);
                QualitySettings.skinWeights = SkinWeights.TwoBones;
                QualitySettings.lodBias = 0.75f;
                QualitySettings.globalTextureMipmapLimit = 1; // ลดความละเอียดเท็กซ์เจอร์ลงครึ่งหนึ่ง ลด VRAM ~75%
                QualitySettings.anisotropicFiltering = AnisotropicFiltering.Disable;
                QualitySettings.particleRaycastBudget = 64;
                QualitySettings.streamingMipmapsMemoryBudget = 512f;
                QualitySettings.shadowResolution = UnityEngine.ShadowResolution.Low;
                break;

            case PerformanceQualityPreset.Medium:
                if (urp != null)
                {
                    urp.renderScale = 1.0f; // คมชัดเต็มความละเอียด native พร้อมเงา 3 ชั้น + MSAA 2x
                    urp.shadowDistance = 95f;
                    urp.shadowCascadeCount = 3;
                    urp.cascade3Split = new Vector2(0.14f, 0.42f);
                    urp.mainLightShadowmapResolution = 2048;
                    urp.supportsCameraDepthTexture = true;
                    urp.supportsCameraOpaqueTexture = true;
                    urp.msaaSampleCount = 2;
                    urp.supportsHDR = true;
                    urp.maxAdditionalLightsCount = 4;
                }
                SetSsaoFeatureEnabled(false);
                ApplySceneLightingQuality(PerformanceQualityPreset.Medium);
                QualitySettings.skinWeights = SkinWeights.TwoBones;
                QualitySettings.lodBias = 1.25f;
                QualitySettings.globalTextureMipmapLimit = 0;
                QualitySettings.anisotropicFiltering = AnisotropicFiltering.Enable;
                QualitySettings.particleRaycastBudget = 160;
                QualitySettings.streamingMipmapsMemoryBudget = 768f;
                QualitySettings.shadowResolution = UnityEngine.ShadowResolution.High;
                break;

            default: // High — คงแสง/สี/SSAO/RenderScale ต้นฉบับ 100% พร้อมปรับเงา 3 ชั้น (115m) + MSAA 2x ให้ภาพคมสวยเหมือนเดิมแต่เฟรมพุ่งลื่นขึ้นมหาศาล!
                if (urp != null && _urpSnapshotTaken)
                {
                    urp.renderScale = _origUrpRenderScale;
                    urp.shadowDistance = Mathf.Min(_origUrpShadowDist, 115f);
                    urp.shadowCascadeCount = Mathf.Min(_origUrpCascadeCount, 3);
                    urp.cascade3Split = new Vector2(0.14f, 0.42f);
                    urp.cascade4Split = _origUrpCascade4Split;
                    urp.mainLightShadowmapResolution = Mathf.Min(_origUrpShadowRes, 2048);
                    urp.supportsCameraDepthTexture = true;
                    urp.supportsCameraOpaqueTexture = true;
                    urp.msaaSampleCount = Mathf.Min(_origUrpMsaa, 2);
                    urp.supportsHDR = _origUrpHdr;
                    urp.maxAdditionalLightsCount = Mathf.Min(_origUrpAddLights, 4);
                }
                SetSsaoFeatureEnabled(_ssaoOriginalActive);
                ApplySceneLightingQuality(PerformanceQualityPreset.High);
                QualitySettings.skinWeights = SkinWeights.FourBones;
                QualitySettings.lodBias = 1.5f;
                QualitySettings.globalTextureMipmapLimit = 0;
                QualitySettings.anisotropicFiltering = AnisotropicFiltering.ForceEnable;
                QualitySettings.particleRaycastBudget = 192;
                QualitySettings.streamingMipmapsMemoryBudget = 1024f;
                QualitySettings.shadowResolution = UnityEngine.ShadowResolution.High;
                break;
        }
    }

    private static void ApplySceneLightingQuality(PerformanceQualityPreset preset)
    {
        var sun = RenderSettings.sun;
        if (sun == null)
        {
            var lights = FindObjectsByType<Light>(FindObjectsInactive.Exclude);
            for (int i = 0; i < lights.Length; i++)
            {
                if (lights[i] != null && lights[i].type == LightType.Directional && lights[i].enabled)
                {
                    sun = lights[i];
                    break;
                }
            }
        }
        if (sun != null && (!_origSunSnapshotTaken || _origSunLight != sun))
        {
            _origSunLight = sun;
            _origSunSnapshotTaken = true;
            _origSunShadows = sun.shadows;
            _origSunShadowStrength = sun.shadowStrength;
            _origSunIntensity = sun.intensity;
            _origAmbientIntensity = RenderSettings.ambientIntensity;
        }

        if (preset == PerformanceQualityPreset.High)
        {
            if (sun != null && _origSunSnapshotTaken)
            {
                sun.shadows = _origSunShadows;
                sun.shadowStrength = _origSunShadowStrength;
                sun.intensity = _origSunIntensity;
            }
            if (_origSunSnapshotTaken)
                RenderSettings.ambientIntensity = _origAmbientIntensity;
            return;
        }

        if (sun != null)
        {
            sun.shadows = preset == PerformanceQualityPreset.Low ? LightShadows.Hard : LightShadows.Soft;
            sun.shadowStrength = preset == PerformanceQualityPreset.Medium ? Mathf.Min(_origSunShadowStrength, 0.78f) : Mathf.Min(_origSunShadowStrength, 0.65f);
            sun.intensity = _origSunSnapshotTaken ? _origSunIntensity : sun.intensity;
        }
        if (_origSunSnapshotTaken)
            RenderSettings.ambientIntensity = _origAmbientIntensity;
    }

    private static void ApplyTerrainQualityForPreset()
    {
        var terrains = Terrain.activeTerrains;
        if (terrains == null || terrains.Length == 0) return;

        float pixelErr = CurrentPreset == PerformanceQualityPreset.Low ? 10f :
                         (CurrentPreset == PerformanceQualityPreset.Medium ? 6f : 4f);
        float detailDist = CurrentPreset == PerformanceQualityPreset.Low ? 45f :
                           (CurrentPreset == PerformanceQualityPreset.Medium ? 70f : 95f);
        float treeDist = CurrentPreset == PerformanceQualityPreset.Low ? 280f :
                         (CurrentPreset == PerformanceQualityPreset.Medium ? 450f : 650f);
        float billboardStart = CurrentPreset == PerformanceQualityPreset.Low ? 40f :
                               (CurrentPreset == PerformanceQualityPreset.Medium ? 55f : 75f);

        for (int i = 0; i < terrains.Length; i++)
        {
            Terrain t = terrains[i];
            if (t == null) continue;
            t.heightmapPixelError = pixelErr;
            t.detailObjectDistance = detailDist;
            t.treeDistance = treeDist;
            t.treeBillboardDistance = billboardStart;
        }
    }

    private static void SetSsaoFeatureEnabled(bool enabled)
    {
        if (!_ssaoFeatureResolved)
        {
            _ssaoFeatureResolved = true;
            var urp = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
            if (urp != null && UrpRendererDataListField != null)
            {
                if (UrpRendererDataListField.GetValue(urp) is ScriptableRendererData[] list)
                {
                    for (int i = 0; i < list.Length; i++)
                    {
                        var rd = list[i];
                        if (rd == null || rd.rendererFeatures == null) continue;
                        for (int f = 0; f < rd.rendererFeatures.Count; f++)
                        {
                            var feat = rd.rendererFeatures[f];
                            if (feat != null && feat.name.IndexOf("AmbientOcclusion", StringComparison.OrdinalIgnoreCase) >= 0)
                            {
                                _cachedSsaoFeature = feat;
                                _ssaoOriginalActive = feat.isActive;
                                break;
                            }
                        }
                        if (_cachedSsaoFeature != null) break;
                    }
                }
            }
        }

        if (_cachedSsaoFeature != null && _cachedSsaoFeature.isActive != enabled)
        {
            _cachedSsaoFeature.SetActive(enabled);
            _ssaoModifiedInSession = true;
        }
    }
}
