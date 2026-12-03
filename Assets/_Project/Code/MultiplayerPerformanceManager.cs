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

    public static PerformanceQualityPreset CurrentPreset { get; private set; } = PerformanceQualityPreset.High;
    public static int TargetFps { get; private set; } = 120; // 0 = Unlimited, 60, 120
    public static bool ShowFpsCounter { get; private set; } = false;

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

    // ---- Smoothed FPS metrics ----
    public static float SmoothedFps { get; private set; } = 60f;
    public static float SmoothedFrameMs { get; private set; } = 16.6f;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        Instance = null;
        _cachedFrame = -1;
        _cachedMainCamera = null;
        _hasCamera = false;
        _activePlayerCount = 1;
        _vfxBudgetWindowStart = 0f;
        _vfxBurstsInWindow = 0;
        _cachedSsaoFeature = null;
        _ssaoFeatureResolved = false;
        _ssaoModifiedInSession = false;
        SettingsChanged = null;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Bootstrap()
    {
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
        LoadSavedSettings();
        SceneManager.sceneLoaded += OnSceneLoaded;
        OptimizeLoadedWorldScene();
    }

    private void OnDestroy()
    {
        if (Instance == this)
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            RestoreSsaoFeatureOnExit();
            Instance = null;
        }
    }

    private void OnApplicationQuit()
    {
        RestoreSsaoFeatureOnExit();
    }

    private static void RestoreSsaoFeatureOnExit()
    {
        if (_ssaoModifiedInSession && _cachedSsaoFeature != null)
        {
            _cachedSsaoFeature.SetActive(_ssaoOriginalActive);
            _ssaoModifiedInSession = false;
        }
    }

    private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        _cachedMainCamera = null;
        OptimizeLoadedWorldScene();
        ApplyCameraClipForPreset();
        ApplyTerrainQualityForPreset();
    }

    // Unused physics-compatible layers (28..30) for spherical per-layer view-distance culling on massive open-world maps
    private const int LayerGrassFoliage = 28;
    private const int LayerSmallProps = 29;
    private const int LayerScatteredTrees = 30;
    private static readonly float[] _layerCullDistances = new float[32];

    /// <summary>
    /// ปรับปรุงวัตถุฉากสถิตอัตโนมัติตอนโหลดแมป:
    /// - ปิดเงากอหญ้าเล็กๆ (343+ กอ) และแยก Layer ระยะมองเห็น (หญ้า / พร็อพ / ต้นไม้เดี่ยว) ด้วย Spherical Layer Cull Distances
    ///   โดยยังคงภูเขา, ป่าใหญ่ (Forest_*), เมือง และพื้นแผนที่มองเห็นไกลสุดขอบฟ้าเหมือนเดิม
    /// - เปิด GPU Instancing บนวัสดุต้นไม้/พร็อพ
    /// </summary>
    private static void OptimizeLoadedWorldScene()
    {
        var worldRoot = GameObject.Find("FinalTestv1");
        if (worldRoot == null) return;

        var renderers = worldRoot.GetComponentsInChildren<MeshRenderer>(false);
        for (int i = 0; i < renderers.Length; i++)
        {
            var mr = renderers[i];
            if (mr == null) continue;

            string n = mr.gameObject.name;
            if (n.IndexOf("Grass", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                mr.shadowCastingMode = ShadowCastingMode.Off;
                mr.gameObject.layer = LayerGrassFoliage;
            }
            else if (n.IndexOf("4_Tree_", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                mr.gameObject.layer = LayerScatteredTrees;
            }
            else if (n.IndexOf("Crates", StringComparison.OrdinalIgnoreCase) >= 0 ||
                     n.IndexOf("AFrame", StringComparison.OrdinalIgnoreCase) >= 0 ||
                     n.IndexOf("Barrel", StringComparison.OrdinalIgnoreCase) >= 0 ||
                     n.IndexOf("Fence", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                mr.gameObject.layer = LayerSmallProps;
            }

            var mats = mr.sharedMaterials;
            for (int m = 0; m < mats.Length; m++)
            {
                if (mats[m] != null && !mats[m].enableInstancing)
                    mats[m].enableInstancing = true;
            }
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
                targetFar = 750f;
                grassDist = 55f;
                propDist = 110f;
                treeDist = 180f;
                break;

            case PerformanceQualityPreset.Medium:
                targetFar = 1050f;
                grassDist = 85f;
                propDist = 150f;
                treeDist = 260f;
                break;

            default: // High
                targetFar = 1400f;
                grassDist = 120f;
                propDist = 200f;
                treeDist = 360f;
                break;
        }

        if (cam.farClipPlane > 500f)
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
        int savedPreset = PlayerPrefs.GetInt(PrefPreset, (int)PerformanceQualityPreset.High);
        CurrentPreset = (PerformanceQualityPreset)Mathf.Clamp(savedPreset, 0, 2);

        TargetFps = PlayerPrefs.GetInt(PrefTargetFps, 120);
        if (TargetFps != 0 && TargetFps != 60 && TargetFps != 120) TargetFps = 120;

        ShowFpsCounter = PlayerPrefs.GetInt(PrefShowFps, 0) == 1;
        ApplyAllRuntimeSettings();
    }

    public static void SetQualityPreset(PerformanceQualityPreset preset)
    {
        CurrentPreset = preset;
        PlayerPrefs.SetInt(PrefPreset, (int)preset);
        PlayerPrefs.Save();
        ApplyAllRuntimeSettings();
        SettingsChanged?.Invoke();
    }

    public static void SetTargetFps(int fps)
    {
        TargetFps = fps;
        PlayerPrefs.SetInt(PrefTargetFps, fps);
        PlayerPrefs.Save();
        ApplyFrameRateLimit();
        SettingsChanged?.Invoke();
    }

    public static void SetShowFpsCounter(bool show)
    {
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
        switch (CurrentPreset)
        {
            case PerformanceQualityPreset.Low:
                if (urp != null)
                {
                    urp.renderScale = 0.78f;
                    urp.shadowDistance = 28f;
                    urp.shadowCascadeCount = 1;
                    urp.msaaSampleCount = 1;
                    urp.supportsHDR = false;
                    urp.maxAdditionalLightsCount = 2;
                }
                SetSsaoFeatureEnabled(false);
                QualitySettings.skinWeights = SkinWeights.TwoBones;
                QualitySettings.lodBias = 0.85f;
                QualitySettings.globalTextureMipmapLimit = 1; // ลดความละเอียดเท็กซ์เจอร์ลงครึ่งหนึ่ง ลด VRAM ~75%
                QualitySettings.anisotropicFiltering = AnisotropicFiltering.Disable;
                QualitySettings.particleRaycastBudget = 64;
                QualitySettings.streamingMipmapsMemoryBudget = 512f;
                QualitySettings.shadowResolution = UnityEngine.ShadowResolution.Low;
                break;

            case PerformanceQualityPreset.Medium:
                if (urp != null)
                {
                    urp.renderScale = 0.90f;
                    urp.shadowDistance = 42f;
                    urp.shadowCascadeCount = 2;
                    urp.msaaSampleCount = 1;
                    urp.supportsHDR = true;
                    urp.maxAdditionalLightsCount = 4;
                }
                SetSsaoFeatureEnabled(true);
                QualitySettings.skinWeights = SkinWeights.TwoBones;
                QualitySettings.lodBias = 1.25f;
                QualitySettings.globalTextureMipmapLimit = 0;
                QualitySettings.anisotropicFiltering = AnisotropicFiltering.Enable;
                QualitySettings.particleRaycastBudget = 128;
                QualitySettings.streamingMipmapsMemoryBudget = 768f;
                QualitySettings.shadowResolution = UnityEngine.ShadowResolution.Medium;
                break;

            default: // High
                if (urp != null)
                {
                    urp.renderScale = 1.0f;
                    urp.shadowDistance = 54f;
                    urp.shadowCascadeCount = 2;
                    urp.msaaSampleCount = 1;
                    urp.supportsHDR = true;
                    urp.maxAdditionalLightsCount = 4;
                }
                SetSsaoFeatureEnabled(true);
                QualitySettings.skinWeights = SkinWeights.FourBones;
                QualitySettings.lodBias = 1.55f;
                QualitySettings.globalTextureMipmapLimit = 0;
                QualitySettings.anisotropicFiltering = AnisotropicFiltering.ForceEnable;
                QualitySettings.particleRaycastBudget = 256;
                QualitySettings.streamingMipmapsMemoryBudget = 1024f;
                QualitySettings.shadowResolution = UnityEngine.ShadowResolution.High;
                break;
        }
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
