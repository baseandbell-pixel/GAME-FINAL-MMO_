using System;
using UnityEngine;

/// <summary>
/// ตัวจัดการการตั้งค่าผู้เล่นเพิ่มเติม (Camera, Display Mode, VSync, Combat HUD)
/// บันทึกลง PlayerPrefs อัตโนมัติและซิงก์สดเข้าสู่ PlayerFollowCamera, MultiplayerPerformanceManager,
/// FloatingDamagePopup และ PlayerStatusHud ทันทีที่ปรับค่าในสมุด Grimoire
/// </summary>
public static class GameUserSettings
{
    private const string PrefMouseSens = "GameOpt_MouseSensMult";
    private const string PrefInvertY = "GameOpt_InvertY";
    private const string PrefCameraFov = "GameOpt_CameraFov";
    private const string PrefCameraShake = "GameOpt_CameraShake";
    private const string PrefHoldRmbLook = "GameOpt_HoldRmbLook";
    private const string PrefVSync = "GameOpt_VSync";
    private const string PrefDisplayMode = "GameOpt_DisplayMode";
    private const string PrefDamageNumbers = "GameOpt_ShowDamageNumbers";
    private const string PrefLowHpVignette = "GameOpt_ShowLowHpVignette";
    private const string PrefControlsHint = "GameOpt_ShowControlsHintV3";
    private const string PrefDirectionalMarkers = "GameOpt_ShowDirectionalMarkers";
    private const string PrefWorldLootLabels = "GameOpt_ShowWorldLootLabels";
    private const string PrefHudScale = "GameOpt_HudScale";
    private const string PrefShowNetworkPing = "GameOpt_ShowNetworkPing";
    private const string PrefTutorialCompleted = "GameTut_CompletedV1";

    public const float DefaultMouseSensitivity = 0.11f;
    public const float DefaultCameraFov = 60f;
    public const float MinHudScale = 0.80f;
    public const float MaxHudScale = 1.20f;

    public static float MouseSensitivityMultiplier { get; private set; } = 1.0f;
    public static bool InvertCameraY { get; private set; }
    public static float CameraFov { get; private set; } = DefaultCameraFov;
    public static float CameraShakeStrength { get; private set; } = 1.0f;
    public static bool HoldRightMouseToLook { get; private set; }
    public static bool VSyncEnabled { get; private set; }
    public static FullScreenMode DisplayMode { get; private set; } = FullScreenMode.FullScreenWindow;
    public static bool ShowDamageNumbers { get; private set; } = true;
    public static bool ShowLowHpVignette { get; private set; } = true;
    public static bool ShowControlsHint { get; private set; } = false;
    public static bool ShowDirectionalMarkers { get; private set; } = true;
    public static bool ShowWorldLootLabels { get; private set; } = true;
    public static float HudScale { get; private set; } = 1.0f;
    public static bool ShowNetworkPing { get; private set; } = true;
    public static bool OnboardingTutorialCompleted { get; private set; }

    public static event Action SettingsChanged;
    public static event Action OnboardingResetRequested;

    private static bool _loaded;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatic()
    {
        _loaded = false;
        SettingsChanged = null;
        OnboardingResetRequested = null;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Bootstrap()
    {
        EnsureLoaded();
    }

    public static void EnsureLoaded()
    {
        if (_loaded) return;
        _loaded = true;

        MouseSensitivityMultiplier = Mathf.Clamp(PlayerPrefs.GetFloat(PrefMouseSens, 1.0f), 0.35f, 2.50f);
        InvertCameraY = PlayerPrefs.GetInt(PrefInvertY, 0) == 1;
        CameraFov = Mathf.Clamp(PlayerPrefs.GetFloat(PrefCameraFov, DefaultCameraFov), 55f, 80f);
        CameraShakeStrength = Mathf.Clamp01(PlayerPrefs.GetFloat(PrefCameraShake, 1.0f));
        HoldRightMouseToLook = PlayerPrefs.GetInt(PrefHoldRmbLook, 0) == 1;
        VSyncEnabled = PlayerPrefs.GetInt(PrefVSync, 0) == 1;

        int savedMode = PlayerPrefs.GetInt(PrefDisplayMode, -1);
        DisplayMode = savedMode switch
        {
            0 => FullScreenMode.ExclusiveFullScreen,
            1 => FullScreenMode.FullScreenWindow,
            2 => FullScreenMode.Windowed,
            _ => Screen.fullScreenMode
        };

        ShowDamageNumbers = PlayerPrefs.GetInt(PrefDamageNumbers, 1) == 1;
        ShowLowHpVignette = PlayerPrefs.GetInt(PrefLowHpVignette, 1) == 1;
        ShowControlsHint = PlayerPrefs.GetInt(PrefControlsHint, 0) == 1;
        ShowDirectionalMarkers = PlayerPrefs.GetInt(PrefDirectionalMarkers, 1) == 1;
        ShowWorldLootLabels = PlayerPrefs.GetInt(PrefWorldLootLabels, 1) == 1;
        HudScale = Mathf.Clamp(PlayerPrefs.GetFloat(PrefHudScale, 1.0f), MinHudScale, MaxHudScale);
        ShowNetworkPing = PlayerPrefs.GetInt(PrefShowNetworkPing, 1) == 1;
        OnboardingTutorialCompleted = PlayerPrefs.GetInt(PrefTutorialCompleted, 0) == 1;

        // บังคับใช้ค่า VSync และ DisplayMode ที่บันทึกไว้ทันทีตอนเริ่มเกม
        QualitySettings.vSyncCount = VSyncEnabled ? 1 : 0;
        if (!Application.isEditor && savedMode >= 0 && Screen.fullScreenMode != DisplayMode)
            Screen.fullScreenMode = DisplayMode;

        ApplyToActiveCamera();
    }

    public static void SetMouseSensitivityMultiplier(float mult)
    {
        EnsureLoaded();
        MouseSensitivityMultiplier = Mathf.Clamp(mult, 0.35f, 2.50f);
        PlayerPrefs.SetFloat(PrefMouseSens, MouseSensitivityMultiplier);
        PlayerPrefs.Save();
        ApplyToActiveCamera();
        SettingsChanged?.Invoke();
    }

    public static void SetInvertCameraY(bool invert)
    {
        EnsureLoaded();
        InvertCameraY = invert;
        PlayerPrefs.SetInt(PrefInvertY, invert ? 1 : 0);
        PlayerPrefs.Save();
        ApplyToActiveCamera();
        SettingsChanged?.Invoke();
    }

    public static void SetCameraFov(float fov)
    {
        EnsureLoaded();
        CameraFov = Mathf.Clamp(Mathf.Round(fov), 55f, 80f);
        PlayerPrefs.SetFloat(PrefCameraFov, CameraFov);
        PlayerPrefs.Save();
        ApplyToActiveCamera();
        SettingsChanged?.Invoke();
    }

    public static void SetCameraShakeStrength(float strength)
    {
        EnsureLoaded();
        CameraShakeStrength = Mathf.Clamp01(strength);
        PlayerPrefs.SetFloat(PrefCameraShake, CameraShakeStrength);
        PlayerPrefs.Save();
        SettingsChanged?.Invoke();
    }

    public static void SetHoldRightMouseToLook(bool hold)
    {
        EnsureLoaded();
        HoldRightMouseToLook = hold;
        PlayerPrefs.SetInt(PrefHoldRmbLook, hold ? 1 : 0);
        PlayerPrefs.Save();
        ApplyToActiveCamera();
        SettingsChanged?.Invoke();
    }

    public static void SetVSyncEnabled(bool enabled)
    {
        EnsureLoaded();
        VSyncEnabled = enabled;
        PlayerPrefs.SetInt(PrefVSync, enabled ? 1 : 0);
        PlayerPrefs.Save();
        QualitySettings.vSyncCount = enabled ? 1 : 0;
        if (!enabled)
        {
            int cap = MultiplayerPerformanceManager.TargetFps;
            Application.targetFrameRate = cap > 0 ? cap : -1;
        }
        SettingsChanged?.Invoke();
    }

    public static void SetDisplayMode(FullScreenMode mode)
    {
        EnsureLoaded();
        DisplayMode = mode;
        int code = mode switch
        {
            FullScreenMode.ExclusiveFullScreen => 0,
            FullScreenMode.Windowed => 2,
            _ => 1
        };
        PlayerPrefs.SetInt(PrefDisplayMode, code);
        PlayerPrefs.Save();

        if (!Application.isEditor)
        {
            Screen.fullScreenMode = mode;
        }
        SettingsChanged?.Invoke();
    }

    public static void SetShowDamageNumbers(bool show)
    {
        EnsureLoaded();
        ShowDamageNumbers = show;
        PlayerPrefs.SetInt(PrefDamageNumbers, show ? 1 : 0);
        PlayerPrefs.Save();
        SettingsChanged?.Invoke();
    }

    public static void SetShowLowHpVignette(bool show)
    {
        EnsureLoaded();
        ShowLowHpVignette = show;
        PlayerPrefs.SetInt(PrefLowHpVignette, show ? 1 : 0);
        PlayerPrefs.Save();
        SettingsChanged?.Invoke();
    }

    public static void SetShowControlsHint(bool show)
    {
        EnsureLoaded();
        ShowControlsHint = show;
        PlayerPrefs.SetInt(PrefControlsHint, show ? 1 : 0);
        PlayerPrefs.Save();
        SettingsChanged?.Invoke();
    }

    public static void SetShowDirectionalMarkers(bool show)
    {
        EnsureLoaded();
        ShowDirectionalMarkers = show;
        PlayerPrefs.SetInt(PrefDirectionalMarkers, show ? 1 : 0);
        PlayerPrefs.Save();
        SettingsChanged?.Invoke();
    }

    public static void SetShowWorldLootLabels(bool show)
    {
        EnsureLoaded();
        ShowWorldLootLabels = show;
        PlayerPrefs.SetInt(PrefWorldLootLabels, show ? 1 : 0);
        PlayerPrefs.Save();
        SettingsChanged?.Invoke();
    }

    public static void SetHudScale(float scale)
    {
        EnsureLoaded();
        HudScale = Mathf.Clamp(Mathf.Round(scale * 20f) / 20f, MinHudScale, MaxHudScale);
        PlayerPrefs.SetFloat(PrefHudScale, HudScale);
        PlayerPrefs.Save();
        SettingsChanged?.Invoke();
    }

    public static void SetShowNetworkPing(bool show)
    {
        EnsureLoaded();
        ShowNetworkPing = show;
        PlayerPrefs.SetInt(PrefShowNetworkPing, show ? 1 : 0);
        PlayerPrefs.Save();
        SettingsChanged?.Invoke();
    }

    public static void MarkOnboardingTutorialCompleted(bool completed = true)
    {
        EnsureLoaded();
        OnboardingTutorialCompleted = completed;
        PlayerPrefs.SetInt(PrefTutorialCompleted, completed ? 1 : 0);
        PlayerPrefs.Save();
        SettingsChanged?.Invoke();
    }

    public static void ResetOnboardingTutorial()
    {
        EnsureLoaded();
        OnboardingTutorialCompleted = false;
        PlayerPrefs.SetInt(PrefTutorialCompleted, 0);
        PlayerPrefs.Save();
        OnboardingResetRequested?.Invoke();
        SettingsChanged?.Invoke();
    }

    public static void ResetCameraAndGameplayDefaults()
    {
        EnsureLoaded();
        MouseSensitivityMultiplier = 1.0f;
        InvertCameraY = false;
        CameraFov = DefaultCameraFov;
        CameraShakeStrength = 1.0f;
        HoldRightMouseToLook = false;
        ShowDamageNumbers = true;
        ShowLowHpVignette = true;
        ShowControlsHint = false;
        ShowDirectionalMarkers = true;
        ShowWorldLootLabels = true;
        HudScale = 1.0f;
        ShowNetworkPing = true;

        PlayerPrefs.SetFloat(PrefMouseSens, MouseSensitivityMultiplier);
        PlayerPrefs.SetInt(PrefInvertY, 0);
        PlayerPrefs.SetFloat(PrefCameraFov, CameraFov);
        PlayerPrefs.SetFloat(PrefCameraShake, CameraShakeStrength);
        PlayerPrefs.SetInt(PrefHoldRmbLook, 0);
        PlayerPrefs.SetInt(PrefDamageNumbers, 1);
        PlayerPrefs.SetInt(PrefLowHpVignette, 1);
        PlayerPrefs.SetInt(PrefControlsHint, 0);
        PlayerPrefs.SetInt(PrefDirectionalMarkers, 1);
        PlayerPrefs.SetInt(PrefWorldLootLabels, 1);
        PlayerPrefs.SetFloat(PrefHudScale, HudScale);
        PlayerPrefs.SetInt(PrefShowNetworkPing, 1);
        PlayerPrefs.Save();

        ApplyToActiveCamera();
        SettingsChanged?.Invoke();
    }

    public static void ApplyToActiveCamera()
    {
        var cam = PlayerFollowCamera.Active;
        if (cam != null)
            cam.ApplyUserSettings();
    }
}
