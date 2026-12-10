using System;
using UnityEngine;
using UnityEngine.InputSystem;

public enum AllySkillVfxMode
{
    Auto = 0,
    Full = 1,
    Reduced = 2,
    Minimal = 3
}

public enum GameKeyAction
{
    DrawWeapon = 0,
    Skill1 = 1,
    Skill2 = 2,
    GuardParry = 3,
    PartyMenu = 4,
    PvpToggle = 5,
    QuickPing = 6,
    CornerHints = 7,
    Skill3 = 8
}

/// <summary>
/// ตัวจัดการการตั้งค่าผู้เล่นเพิ่มเติม (Camera, Display Mode, VSync, Combat HUD, Keybinds)
/// บันทึกลง PlayerPrefs อัตโนมัติและซิงก์สดเข้าสู่ PlayerFollowCamera, MultiplayerPerformanceManager,
/// FloatingDamagePopup และ PlayerStatusHud ทันทีที่ปรับค่าในสมุด Grimoire
/// </summary>
public static class GameUserSettings
{
    public const int KeyActionCount = 9;
    private static readonly Key[] DefaultKeys =
    {
        Key.Digit1, // DrawWeapon
        Key.Q,      // Skill1
        Key.X,      // Skill2
        Key.F,      // GuardParry
        Key.P,      // PartyMenu
        Key.V,      // PvpToggle
        Key.T,      // QuickPing
        Key.F1,     // CornerHints
        Key.Z       // Skill3
    };
    private static readonly Key[] CurrentKeys = new Key[KeyActionCount];
    private const string PrefMouseSens = "GameOpt_MouseSensMult";
    private const string PrefInvertY = "GameOpt_InvertY";
    private const string PrefCameraFov = "GameOpt_CameraFov";
    private const string PrefCameraShake = "GameOpt_CameraShake";
    private const string PrefHoldRmbLook = "GameOpt_HoldRmbLook";
    private const string PrefVSync = "GameOpt_VSync";
    private const string PrefDisplayMode = "GameOpt_DisplayMode";
    private const string PrefResWidth = "GameOpt_ResWidth";
    private const string PrefResHeight = "GameOpt_ResHeight";
    private const string PrefDamageNumbers = "GameOpt_ShowDamageNumbers";
    private const string PrefLowHpVignette = "GameOpt_ShowLowHpVignette";
    private const string PrefControlsHint = "GameOpt_ShowControlsHintV3";
    private const string PrefDirectionalMarkers = "GameOpt_ShowDirectionalMarkers";
    private const string PrefWorldLootLabels = "GameOpt_ShowWorldLootLabels";
    private const string PrefHudScale = "GameOpt_HudScale";
    private const string PrefShowNetworkPing = "GameOpt_ShowNetworkPing";
    private const string PrefShowQuestTracker = "GameOpt_ShowQuestTracker";
    private const string PrefTutorialCompleted = "GameTut_CompletedV1";
    private const string PrefAllyVfxMode = "GameOpt_AllyVfxMode";
    private const string PrefUltimateCutscene = "GameOpt_UltimateCutscene";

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
    public static int ResolutionWidth { get; private set; } = 1920;
    public static int ResolutionHeight { get; private set; } = 1080;
    public static bool ShowDamageNumbers { get; private set; } = true;
    public static bool ShowLowHpVignette { get; private set; } = true;
    public static bool ShowControlsHint { get; private set; } = false;
    public static bool ShowDirectionalMarkers { get; private set; } = true;
    public static bool ShowWorldLootLabels { get; private set; } = true;
    public static float HudScale { get; private set; } = 1.0f;
    public static bool ShowNetworkPing { get; private set; } = true;
    public static bool ShowQuestTracker { get; private set; } = true;
    public static bool OnboardingTutorialCompleted { get; private set; }
    public static AllySkillVfxMode AllyVfxMode { get; private set; } = AllySkillVfxMode.Auto;
    public static bool UltimateCutsceneEnabled { get; private set; } = true;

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

        int savedResW = PlayerPrefs.GetInt(PrefResWidth, 0);
        int savedResH = PlayerPrefs.GetInt(PrefResHeight, 0);
        ResolutionWidth = savedResW >= 800 ? savedResW : Mathf.Max(800, Screen.width);
        ResolutionHeight = savedResH >= 600 ? savedResH : Mathf.Max(600, Screen.height);

        ShowDamageNumbers = PlayerPrefs.GetInt(PrefDamageNumbers, 1) == 1;
        ShowLowHpVignette = PlayerPrefs.GetInt(PrefLowHpVignette, 1) == 1;
        ShowControlsHint = PlayerPrefs.GetInt(PrefControlsHint, 0) == 1;
        ShowDirectionalMarkers = PlayerPrefs.GetInt(PrefDirectionalMarkers, 1) == 1;
        ShowWorldLootLabels = PlayerPrefs.GetInt(PrefWorldLootLabels, 1) == 1;
        HudScale = Mathf.Clamp(PlayerPrefs.GetFloat(PrefHudScale, 1.0f), MinHudScale, MaxHudScale);
        ShowNetworkPing = PlayerPrefs.GetInt(PrefShowNetworkPing, 1) == 1;
        ShowQuestTracker = PlayerPrefs.GetInt(PrefShowQuestTracker, 1) == 1;
        OnboardingTutorialCompleted = PlayerPrefs.GetInt(PrefTutorialCompleted, 0) == 1;
        AllyVfxMode = (AllySkillVfxMode)Mathf.Clamp(PlayerPrefs.GetInt(PrefAllyVfxMode, 0), 0, 3);
        UltimateCutsceneEnabled = PlayerPrefs.GetInt(PrefUltimateCutscene, 1) == 1;

        LoadKeybindsFromPrefs();

        // บังคับใช้ค่า VSync, Resolution และ DisplayMode ที่บันทึกไว้ทันทีตอนเริ่มเกม
        QualitySettings.vSyncCount = VSyncEnabled ? 1 : 0;
        if (!Application.isEditor)
        {
            if (savedResW >= 800 && savedResH >= 600 &&
                (Screen.width != ResolutionWidth || Screen.height != ResolutionHeight || (savedMode >= 0 && Screen.fullScreenMode != DisplayMode)))
            {
                Screen.SetResolution(ResolutionWidth, ResolutionHeight, DisplayMode);
            }
            else if (savedMode >= 0 && Screen.fullScreenMode != DisplayMode)
            {
                Screen.fullScreenMode = DisplayMode;
            }
        }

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
            if (ResolutionWidth >= 800 && ResolutionHeight >= 600)
                Screen.SetResolution(ResolutionWidth, ResolutionHeight, mode);
            else
                Screen.fullScreenMode = mode;
        }
        SettingsChanged?.Invoke();
    }

    public static void SetResolution(int width, int height)
    {
        EnsureLoaded();
        ResolutionWidth = Mathf.Clamp(width, 800, 7680);
        ResolutionHeight = Mathf.Clamp(height, 600, 4320);
        PlayerPrefs.SetInt(PrefResWidth, ResolutionWidth);
        PlayerPrefs.SetInt(PrefResHeight, ResolutionHeight);
        PlayerPrefs.Save();

        if (!Application.isEditor)
            Screen.SetResolution(ResolutionWidth, ResolutionHeight, DisplayMode);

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

    public static void SetShowQuestTracker(bool show)
    {
        EnsureLoaded();
        ShowQuestTracker = show;
        PlayerPrefs.SetInt(PrefShowQuestTracker, show ? 1 : 0);
        PlayerPrefs.Save();
        SettingsChanged?.Invoke();
    }

    public static void SetUltimateCutsceneEnabled(bool enabled)
    {
        EnsureLoaded();
        UltimateCutsceneEnabled = enabled;
        PlayerPrefs.SetInt(PrefUltimateCutscene, enabled ? 1 : 0);
        PlayerPrefs.Save();
        if (!enabled)
        {
            PlayerFollowCamera.CancelUltimateCutscene();
            UltimateCutsceneOverlayUI.Cancel();
        }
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
        ShowQuestTracker = true;
        UltimateCutsceneEnabled = true;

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
        PlayerPrefs.SetInt(PrefShowQuestTracker, 1);
        PlayerPrefs.SetInt(PrefUltimateCutscene, 1);
        PlayerPrefs.Save();

        ApplyToActiveCamera();
        SettingsChanged?.Invoke();
    }

    // ------------------------------------------------------------------ Configurable Keybinds (B6)

    private static void LoadKeybindsFromPrefs()
    {
        for (int i = 0; i < KeyActionCount; i++)
        {
            Key def = DefaultKeys[i];
            int saved = PlayerPrefs.GetInt("GameKey_" + ((GameKeyAction)i), (int)def);
            Key parsed = (Key)saved;
            CurrentKeys[i] = IsAllowedRebindKey(parsed) ? parsed : def;
        }
    }

    public static Key GetDefaultKey(GameKeyAction action)
    {
        int idx = (int)action;
        if (idx < 0 || idx >= KeyActionCount) return Key.None;
        return DefaultKeys[idx];
    }

    public static Key GetKey(GameKeyAction action)
    {
        EnsureLoaded();
        int idx = (int)action;
        if (idx < 0 || idx >= KeyActionCount) return Key.None;
        return CurrentKeys[idx] != Key.None ? CurrentKeys[idx] : DefaultKeys[idx];
    }

    public static bool IsPressed(GameKeyAction action)
    {
        var kb = Keyboard.current;
        if (kb == null) return false;
        Key key = GetKey(action);
        return key != Key.None && kb[key].isPressed;
    }

    public static bool WasPressedThisFrame(GameKeyAction action)
    {
        var kb = Keyboard.current;
        if (kb == null) return false;
        Key key = GetKey(action);
        return key != Key.None && kb[key].wasPressedThisFrame;
    }

    public static bool IsAllowedRebindKey(Key key)
    {
        if (key == Key.None) return false;
        switch (key)
        {
            case Key.Escape:
            case Key.Enter:
            case Key.NumpadEnter:
            case Key.Tab:
            case Key.Backquote:
            case Key.W:
            case Key.A:
            case Key.S:
            case Key.D:
            case Key.Space:
            case Key.LeftShift:
            case Key.RightShift:
            case Key.F8:
            case Key.LeftWindows:
            case Key.RightWindows:
            case Key.PrintScreen:
                return false;
            default:
                return key >= Key.Space && key <= Key.F12;
        }
    }

    public static bool SetKey(GameKeyAction action, Key newKey, out GameKeyAction swappedWith)
    {
        EnsureLoaded();
        swappedWith = action;
        int idx = (int)action;
        if (idx < 0 || idx >= KeyActionCount || !IsAllowedRebindKey(newKey))
            return false;

        Key oldKey = CurrentKeys[idx];
        if (oldKey == newKey) return true;

        // ป้องกันปุ่มซ้ำกันโดยสลับปุ่มให้อัตโนมัติ (Collision-Free Swap)
        for (int i = 0; i < KeyActionCount; i++)
        {
            if (i != idx && CurrentKeys[i] == newKey)
            {
                CurrentKeys[i] = oldKey;
                PlayerPrefs.SetInt("GameKey_" + ((GameKeyAction)i), (int)oldKey);
                swappedWith = (GameKeyAction)i;
                break;
            }
        }

        CurrentKeys[idx] = newKey;
        PlayerPrefs.SetInt("GameKey_" + action, (int)newKey);
        PlayerPrefs.Save();
        SettingsChanged?.Invoke();
        return true;
    }

    public static void ResetKeybindsToDefaults()
    {
        EnsureLoaded();
        for (int i = 0; i < KeyActionCount; i++)
        {
            CurrentKeys[i] = DefaultKeys[i];
            PlayerPrefs.SetInt("GameKey_" + ((GameKeyAction)i), (int)DefaultKeys[i]);
        }
        PlayerPrefs.Save();
        SettingsChanged?.Invoke();
    }

    public static string GetKeyLabel(GameKeyAction action)
    {
        return FormatKeyName(GetKey(action));
    }

    public static string FormatKeyName(Key key)
    {
        if (key >= Key.Digit0 && key <= Key.Digit9)
            return ((int)(key - Key.Digit0)).ToString();
        if (key >= Key.Numpad0 && key <= Key.Numpad9)
            return "Num" + ((int)(key - Key.Numpad0));
        return key.ToString().ToUpperInvariant();
    }

    public static void SetAllyVfxMode(AllySkillVfxMode mode)
    {
        EnsureLoaded();
        if (AllyVfxMode == mode) return;
        AllyVfxMode = mode;
        PlayerPrefs.SetInt(PrefAllyVfxMode, (int)mode);
        PlayerPrefs.Save();
        SettingsChanged?.Invoke();
    }

    public static bool ShouldUseLightweightAllyVfx(bool isLocalPlayer)
    {
        if (isLocalPlayer) return false;
        EnsureLoaded();
        return AllyVfxMode != AllySkillVfxMode.Full;
    }

    public static float GetAllySparkCountMultiplier(bool isLocalPlayer)
    {
        if (isLocalPlayer) return 1.0f;
        EnsureLoaded();
        return AllyVfxMode switch
        {
            AllySkillVfxMode.Full => 1.0f,
            AllySkillVfxMode.Reduced => 0.50f,
            AllySkillVfxMode.Minimal => 0.0f,
            _ => (PlayerCombat.All.Count >= 5 ? 0.35f : 0.75f)
        };
    }

    public static void ApplyToActiveCamera()
    {
        var cam = PlayerFollowCamera.Active;
        if (cam != null)
            cam.ApplyUserSettings();
    }
}
