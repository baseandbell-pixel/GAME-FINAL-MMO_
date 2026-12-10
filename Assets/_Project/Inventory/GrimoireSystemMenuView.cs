using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// หน้าตั้งค่าและระบบเกมแบบสมุดเปิด 2 หน้า (Illuminated Grimoire System & Options Spread) ฝังอยู่ในสมุด [I / Esc / F8]:
///   - หน้าซ้าย (480x602) แยกเป็น 3 หมวดหมู่โปร่งสะอาด ไม่ยัดอัดแน่น:
///     1. GENERAL (ทั่วไป): สลับภาษา ไทย / English ทันทีทั้งเกม + แผงปรับเสียง 4 แชนเนล + คีย์ลัดด่วน
///     2. GRAPHICS [F8] (กราฟิก): Quality Preset (LOW/MEDIUM/HIGH), Frame Rate Cap, Display Mode, VSync, Corner FPS Counter
///     3. GAMEPLAY (การเล่น): Mouse Sensitivity, Camera FOV, Cam Shake, Invert Y, Hold RMB + 5 สวิตช์ HUD Overlays
///   - หน้าขวา (480x602): สถานะตัวละคร/โซน/เควสต์/Cloud Save + ปุ่ม Resume / Save / Unstuck / Leave World
///   - รองรับการสลับภาษา ไทย <-> อังกฤษ ยกชุด 100% พร้อมปรับการจัดวางให้เป็นระเบียบทั้งสองภาษา
/// </summary>
public sealed class GrimoireSystemMenuView : MonoBehaviour
{
    public enum SettingsSubPage
    {
        Audio = 0,
        Graphics = 1,
        Gameplay = 2
    }

    private Font _font;
    private GameObject _leftContent;
    private GameObject _rightContent;
    private System.Action _onCloseGrimoire;

    // หัวเรื่องและแท็บย่อยหน้าซ้าย
    public SettingsSubPage ActiveSubPage { get; private set; } = SettingsSubPage.Audio;
    private Text _optTitleText;
    private Text _optSubText;
    private Button _subTabAudioBtn;
    private Text _subTabAudioText;
    private Button _subTabGraphicsBtn;
    private Text _subTabGraphicsText;
    private Button _subTabGameplayBtn;
    private Text _subTabGameplayText;
    private GameObject _subPageAudio;
    private GameObject _subPageGraphics;
    private GameObject _subPageGameplay;

    // Sub-Page 1: Language + Audio + Shortcuts
    private Text _langHeaderText;
    private Button _btnLangEn;
    private Button _btnLangTh;
    private Text _audioHeaderText;
    private Text _muteBtnText;
    private Text _resetAudioBtnText;
    private Slider _masterSlider;
    private Slider _sfxSlider;
    private Slider _uiSlider;
    private Slider _bgmSlider;
    private Text _masterLbl;
    private Text _sfxLbl;
    private Text _uiLbl;
    private Text _bgmLbl;
    private Text _masterPct;
    private Text _sfxPct;
    private Text _uiPct;
    private Text _bgmPct;
    private Text _keysHeaderText;
    private Text _keysLeftText;
    private Text _keysRightText;
    private Text _controlsBtnAudioText;
    private bool _suppressSliderEvents;
    private float _preMuteMasterVolume = 0.85f;

    // Sub-Page 2: Graphics & Display [F8]
    private Text _perfHeaderText;
    private Text _displaySummaryText;
    private Text _qualityLblText;
    private Button _btnLow;
    private Text _btnLowText;
    private Button _btnMed;
    private Text _btnMedText;
    private Button _btnHigh;
    private Text _btnHighText;
    private Text _presetDetailText;
    private Text _fpsCapLblText;
    private Button _btnFps60;
    private Text _btnFps60Text;
    private Button _btnFps120;
    private Text _btnFps120Text;
    private Button _btnFpsUnlim;
    private Text _btnFpsUnlimText;
    private Text _perfFootText;
    private Text _dispHeaderText;
    private Text _dispModeLblText;
    private Button _btnDispFullscreen;
    private Text _btnDispFullText;
    private Button _btnDispBorderless;
    private Text _btnDispBorderlessText;
    private Button _btnDispWindowed;
    private Text _btnDispWindowedText;
    private Button _btnRes720;
    private Button _btnRes1080;
    private Button _btnRes1440;
    private Button _btnRes4K;
    private Text _syncOverlayLblText;
    private Button _btnVSync;
    private Text _btnVSyncLabel;
    private Button _btnToggleFps;
    private Text _btnToggleFpsLabel;
    private Text _dispNoteText;

    // Sub-Page 3: Gameplay, Camera & HUD Overlays
    private Text _camHeaderText;
    private Text _resetCamBtnText;
    private Slider _mouseSensSlider;
    private Slider _fovSlider;
    private Slider _shakeSlider;
    private Text _mouseSensTitle;
    private Text _fovTitle;
    private Text _shakeTitle;
    private Text _mouseSensLabel;
    private Text _fovLabel;
    private Text _shakeLabel;
    private Button _btnInvertY;
    private Text _btnInvertYLabel;
    private Button _btnHoldRmb;
    private Text _btnHoldRmbLabel;
    private Text _hudHeaderText;
    private Button _btnDamageNumbers;
    private Text _btnDamageNumbersLabel;
    private Button _btnLowHpVignette;
    private Text _btnLowHpVignetteLabel;
    private Button _btnControlsHint;
    private Text _btnControlsHintLabel;
    private Button _btnDirMarkers;
    private Text _btnDirMarkersLabel;
    private Button _btnLootLabels;
    private Text _btnLootLabelsLabel;
    private Button _btnUltimateCutscene;
    private Text _btnUltimateCutsceneLabel;
    private Text _controlsBtnPlayText;
    private Text _hudTipText;

    // หน้าขวา: Session Status + Action Buttons + Feedback
    private Text _sessTitleText;
    private Text _sessBadgeText;
    private Text _sessionHeroText;
    private Text _sessionZoneText;
    private Text _sessionSaveText;
    private Text _sessionQuestText;
    private Button _abandonQuestBtn;
    private Text _abandonQuestBtnText;
    private Text _resumeBtnText;
    private Text _dailyCheckInBtnText;
    private Text _safeHeaderText;
    private Text _saveNowBtnText;
    private Button _unstuckBtn;
    private Text _unstuckBtnText;
    private Text _leaveHeaderText;
    private Text _returnLobbyBtnText;
    private Text _quitGameBtnText;
    private Text _leaveNoteText;
    private Text _feedbackText;

    // Zero-GC Dirty Checks
    private int _lastUnstuckState = -1;
    private int _lastUnstuckSecs = -1;
    private int _lastZoneState = -1;
    private int _lastLevel = -1;
    private string _lastNick;
    private string _lastSaveLabel = "Ready (Local + Cloud)";
    private Color _lastSaveColor = new Color(0.11f, 0.44f, 0.30f, 1f);

    public static GrimoireSystemMenuView Create(Transform leftPage, Transform rightPage, Font font, System.Action onCloseGrimoire)
    {
        var hostGo = new GameObject("GrimoireSystemMenuHost");
        hostGo.transform.SetParent(leftPage.parent, false);
        var view = hostGo.AddComponent<GrimoireSystemMenuView>();
        view.Build(leftPage, rightPage, font, onCloseGrimoire);
        return view;
    }

    private void Build(Transform leftPage, Transform rightPage, Font font, System.Action onCloseGrimoire)
    {
        _font = font != null ? font : UITheme.GetFont();
        _onCloseGrimoire = onCloseGrimoire;

        GameLocalization.EnsureLoaded();
        GameUserSettings.EnsureLoaded();
        BuildLeftOptionsPage(leftPage);
        BuildRightSessionPage(rightPage);

        PlayerSaveManager.SaveStateChanged += OnSaveStateChanged;
        MultiplayerPerformanceManager.SettingsChanged += RefreshGraphicsVisuals;
        GameUserSettings.SettingsChanged += OnUserSettingsChanged;
        GameLocalization.LanguageChanged += OnLanguageChanged;
        GameAudioManager.VolumeChanged += OnAudioVolumeChanged;

        ApplyLocalizedStaticLabels();
        SelectSubPage(SettingsSubPage.Audio, silent: true);
        SetVisible(false);
    }

    private void OnDestroy()
    {
        PlayerSaveManager.SaveStateChanged -= OnSaveStateChanged;
        MultiplayerPerformanceManager.SettingsChanged -= RefreshGraphicsVisuals;
        GameUserSettings.SettingsChanged -= OnUserSettingsChanged;
        GameLocalization.LanguageChanged -= OnLanguageChanged;
        GameAudioManager.VolumeChanged -= OnAudioVolumeChanged;
    }

    private void OnAudioVolumeChanged()
    {
        if (_leftContent != null && _leftContent.activeInHierarchy)
            SyncAudioSliders();
    }

    public void SetVisible(bool visible)
    {
        if (_leftContent != null) _leftContent.SetActive(visible);
        if (_rightContent != null) _rightContent.SetActive(visible);
        if (visible) RefreshOnOpen();
    }

    public void SelectSubPage(SettingsSubPage page, bool silent = false)
    {
        ActiveSubPage = page;
        if (_subPageAudio != null) _subPageAudio.SetActive(page == SettingsSubPage.Audio);
        if (_subPageGraphics != null) _subPageGraphics.SetActive(page == SettingsSubPage.Graphics);
        if (_subPageGameplay != null) _subPageGameplay.SetActive(page == SettingsSubPage.Gameplay);

        SetOptionHighlight(_subTabAudioBtn, page == SettingsSubPage.Audio);
        SetOptionHighlight(_subTabGraphicsBtn, page == SettingsSubPage.Graphics);
        SetOptionHighlight(_subTabGameplayBtn, page == SettingsSubPage.Gameplay);

        if (!silent)
        {
            switch (page)
            {
                case SettingsSubPage.Audio:
                    RefreshLanguageButtons();
                    SyncAudioSliders();
                    break;
                case SettingsSubPage.Graphics:
                    RefreshGraphicsVisuals();
                    break;
                case SettingsSubPage.Gameplay:
                    RefreshGameplayVisuals();
                    break;
            }
        }
    }

    public void RefreshOnOpen()
    {
        GameUserSettings.EnsureLoaded();
        ApplyLocalizedStaticLabels();
        RefreshLanguageButtons();
        SyncAudioSliders();
        RefreshGraphicsVisuals();
        RefreshGameplayVisuals();
        SelectSubPage(ActiveSubPage, silent: true);
        RefreshLiveSessionInfo(force: true);
        RefreshUnstuckButtonState(force: true);
        SetFeedback(
            GameLocalization.T("All settings apply immediately and save automatically.", "การตั้งค่าทั้งหมดมีผลทันทีและบันทึกให้อัตโนมัติ"),
            GrimoireTheme.InkSecondary);
    }

    private void OnLanguageChanged()
    {
        ApplyLocalizedStaticLabels();
        RefreshLanguageButtons();
        UpdateVolumeLabels();
        RefreshGraphicsVisuals();
        RefreshGameplayVisuals();
        RefreshLiveSessionInfo(force: true);
        RefreshUnstuckButtonState(force: true);
    }

    private void Update()
    {
        if (_rightContent == null || !_rightContent.activeInHierarchy) return;
        RefreshLiveSessionInfo(force: false);
        RefreshUnstuckButtonState(force: false);
    }

    // ------------------------------------------------------------------ LEFT PAGE: 3 CLEAN SETTINGS SUB-PAGES (480 x 602)

    private void BuildLeftOptionsPage(Transform leftPage)
    {
        var root = new GameObject("SystemOptionsLeftPage", typeof(RectTransform));
        root.transform.SetParent(leftPage, false);
        FillWithPadding((RectTransform)root.transform, 0f);
        _leftContent = root;

        Sprite gearSp = GrimoireTheme.GetBtnGear();
        if (gearSp != null)
        {
            var gearImg = MakeImage(root.transform, "GearEmblem", Color.white);
            gearImg.sprite = gearSp;
            gearImg.preserveAspect = true;
            gearImg.raycastTarget = false;
            Place(gearImg.rectTransform, 6f, 7f, 24f, 24f);
        }

        _optTitleText = MakeLabel(root.transform, "OptTitle", "SETTINGS & OPTIONS", 17, FontStyle.Bold, TextAnchor.MiddleLeft,
            GrimoireTheme.InkCrimson, gearSp != null ? 36f : 6f, 6f, 260f, 26f);
        _optSubText = MakeLabel(root.transform, "OptSub", "Saved Automatically", 10, FontStyle.Italic, TextAnchor.MiddleRight,
            GrimoireTheme.InkSecondary, 296f, 8f, 178f, 22f);

        MakeParchmentDivider(root.transform, 6f, 38f, 468f);

        _subTabAudioBtn = MakeWoodButton(root.transform, "SubTabGeneral", "GENERAL", 6f, 48f, 150f, 34f,
            () => SelectSubPage(SettingsSubPage.Audio), out _subTabAudioText);
        _subTabAudioText.fontSize = 12;

        _subTabGraphicsBtn = MakeWoodButton(root.transform, "SubTabGraphics", "GRAPHICS", 165f, 48f, 150f, 34f,
            () => SelectSubPage(SettingsSubPage.Graphics), out _subTabGraphicsText);
        _subTabGraphicsText.fontSize = 12;

        _subTabGameplayBtn = MakeWoodButton(root.transform, "SubTabGameplay", "GAMEPLAY", 324f, 48f, 150f, 34f,
            () => SelectSubPage(SettingsSubPage.Gameplay), out _subTabGameplayText);
        _subTabGameplayText.fontSize = 12;

        BuildGeneralAudioSubPage(root.transform);
        BuildGraphicsSubPage(root.transform);
        BuildGameplaySubPage(root.transform);
    }

    // ---------------- Sub-Page 1: GENERAL (LANGUAGE + AUDIO + SHORTCUTS) ----------------

    private void BuildGeneralAudioSubPage(Transform parent)
    {
        var page = new GameObject("SubPage_General", typeof(RectTransform));
        page.transform.SetParent(parent, false);
        FillWithPadding((RectTransform)page.transform, 0f);
        _subPageAudio = page;

        // การ์ด 1: ภาษา (468 x 84, y = 92..176)
        var langCard = MakeParchmentCard(page.transform, "LanguageCard", 6f, 92f, 468f, 84f, Color.white);
        _langHeaderText = MakeLabel(langCard.transform, "LangHeader", "LANGUAGE / ภาษา", 12, FontStyle.Bold, TextAnchor.MiddleLeft,
            GrimoireTheme.InkCrimson, 14f, 9f, 440f, 20f);

        _btnLangEn = MakeWoodButton(langCard.transform, "BtnLangEn", "English", 14f, 36f, 214f, 36f, () =>
        {
            GameLocalization.SetLanguage(GameLanguage.English);
            SetFeedback("Language switched to English.", GrimoireTheme.InkEmerald);
        }, out Text enTxt);
        enTxt.fontSize = 13;

        _btnLangTh = MakeWoodButton(langCard.transform, "BtnLangTh", "ภาษาไทย", 240f, 36f, 214f, 36f, () =>
        {
            GameLocalization.SetLanguage(GameLanguage.Thai);
            SetFeedback("เปลี่ยนภาษาของเกมเป็นภาษาไทยเรียบร้อยแล้ว", GrimoireTheme.InkEmerald);
        }, out Text thTxt);
        thTxt.fontSize = 13;

        MakeParchmentDivider(page.transform, 6f, 184f, 468f);

        // การ์ด 2: เสียง 4 แชนเนล (468 x 236, y = 194..430)
        var audioCard = MakeParchmentCard(page.transform, "AudioMixerCard", 6f, 194f, 468f, 236f, Color.white);

        _audioHeaderText = MakeLabel(audioCard.transform, "AudioHeader", "SOUND CHANNELS", 12, FontStyle.Bold, TextAnchor.MiddleLeft,
            GrimoireTheme.InkCrimson, 14f, 10f, 200f, 22f);

        MakeWoodButton(audioCard.transform, "ResetAudioBtn", "Reset", 248f, 8f, 94f, 26f, () =>
        {
            GameAudioManager.SetMasterVolume(GameAudioManager.DefaultMasterVolume);
            GameAudioManager.SetSfxVolume(GameAudioManager.DefaultSfxVolume);
            GameAudioManager.SetUiVolume(GameAudioManager.DefaultUiVolume);
            GameAudioManager.SetBgmVolume(GameAudioManager.DefaultBgmVolume);
            SyncAudioSliders();
            SetFeedback(GameLocalization.T("Audio channels restored to default levels.", "คืนค่าระดับเสียงเป็นค่าเริ่มต้นแล้ว"), GrimoireTheme.InkEmerald);
        }, out _resetAudioBtnText);
        _resetAudioBtnText.fontSize = 11;

        MakeWoodButton(audioCard.transform, "MuteAllBtn", "Mute All", 350f, 8f, 104f, 26f, OnToggleMuteAll, out _muteBtnText);
        _muteBtnText.fontSize = 11;

        BuildCompactSliderRow(audioCard.transform, "Master", 46f, 0f, 1f,
            v => { if (!_suppressSliderEvents) { GameAudioManager.SetMasterVolume(v); UpdateVolumeLabels(); } },
            out _masterLbl, out _masterSlider, out _masterPct);
        BuildCompactSliderRow(audioCard.transform, "SFX", 90f, 0f, 1f,
            v => { if (!_suppressSliderEvents) { GameAudioManager.SetSfxVolume(v); UpdateVolumeLabels(); } },
            out _sfxLbl, out _sfxSlider, out _sfxPct);
        BuildCompactSliderRow(audioCard.transform, "UI", 134f, 0f, 1f,
            v => { if (!_suppressSliderEvents) { GameAudioManager.SetUiVolume(v); UpdateVolumeLabels(); } },
            out _uiLbl, out _uiSlider, out _uiPct);
        BuildCompactSliderRow(audioCard.transform, "BGM", 178f, 0f, 1f,
            v => { if (!_suppressSliderEvents) { GameAudioManager.SetBgmVolume(v); UpdateVolumeLabels(); } },
            out _bgmLbl, out _bgmSlider, out _bgmPct);

        MakeParchmentDivider(page.transform, 6f, 438f, 468f);

        // การ์ด 3: คีย์ลัดด่วน + ปุ่มคู่มือ (468 x 138, y = 448..586)
        var keysCard = MakeParchmentCard(page.transform, "QuickKeysCard", 6f, 448f, 468f, 138f, Color.white);
        _keysHeaderText = MakeLabel(keysCard.transform, "KeysHeader", "QUICK KEYBINDS", 12, FontStyle.Bold, TextAnchor.MiddleLeft,
            GrimoireTheme.InkCrimson, 14f, 8f, 440f, 20f);

        _keysLeftText = MakeLabel(keysCard.transform, "KeysLeft", "", 11, FontStyle.Bold, TextAnchor.UpperLeft,
            GrimoireTheme.InkPrimary, 14f, 32f, 218f, 58f);
        _keysRightText = MakeLabel(keysCard.transform, "KeysRight", "", 11, FontStyle.Bold, TextAnchor.UpperLeft,
            GrimoireTheme.InkPrimary, 240f, 32f, 214f, 58f);

        MakeWoodButton(keysCard.transform, "ControlsBtnAudio", "View Full Controls Guide  [H]", 14f, 94f, 440f, 34f, () =>
        {
            _onCloseGrimoire?.Invoke();
            ControlsGuideUI.Instance?.SetModalOpen(true);
        }, out _controlsBtnAudioText);
        _controlsBtnAudioText.fontSize = 12;
        _controlsBtnAudioText.color = GrimoireTheme.BrassGoldBright;
    }

    // ---------------- Sub-Page 2: GRAPHICS & DISPLAY [F8] ----------------

    private void BuildGraphicsSubPage(Transform parent)
    {
        var page = new GameObject("SubPage_Graphics", typeof(RectTransform));
        page.transform.SetParent(parent, false);
        FillWithPadding((RectTransform)page.transform, 0f);
        _subPageGraphics = page;

        // การ์ด 1: Quality Preset & Frame Rate Cap (468 x 240, y = 92..332)
        var perfCard = MakeParchmentCard(page.transform, "PerformanceQualityCard", 6f, 92f, 468f, 240f, Color.white);

        _perfHeaderText = MakeLabel(perfCard.transform, "PerfHeader", "QUALITY & PERFORMANCE  [F8]", 12, FontStyle.Bold, TextAnchor.MiddleLeft,
            GrimoireTheme.InkCrimson, 14f, 12f, 270f, 20f);
        _displaySummaryText = MakeLabel(perfCard.transform, "DispSummary", "1920×1080 • 120 FPS",
            11, FontStyle.Bold, TextAnchor.MiddleRight, GrimoireTheme.InkSecondary, 284f, 12f, 170f, 20f);

        _qualityLblText = MakeLabel(perfCard.transform, "QualityLbl", "Graphics Quality Preset", 12, FontStyle.Bold, TextAnchor.MiddleLeft,
            GrimoireTheme.InkPrimary, 14f, 40f, 440f, 18f);

        _btnLow = MakeWoodButton(perfCard.transform, "BtnQualityLow", "LOW", 14f, 64f, 140f, 38f, () =>
        {
            MultiplayerPerformanceManager.SetQualityPreset(PerformanceQualityPreset.Low);
            SetFeedback(GameLocalization.T("Graphics quality set to LOW.", "ปรับคุณภาพกราฟิกเป็น ต่ำ แล้ว"), GrimoireTheme.InkEmerald);
        }, out _btnLowText);
        _btnLowText.fontSize = 13;

        _btnMed = MakeWoodButton(perfCard.transform, "BtnQualityMed", "MEDIUM", 164f, 64f, 140f, 38f, () =>
        {
            MultiplayerPerformanceManager.SetQualityPreset(PerformanceQualityPreset.Medium);
            SetFeedback(GameLocalization.T("Graphics quality set to MEDIUM.", "ปรับคุณภาพกราฟิกเป็น ปานกลาง แล้ว"), GrimoireTheme.InkEmerald);
        }, out _btnMedText);
        _btnMedText.fontSize = 13;

        _btnHigh = MakeWoodButton(perfCard.transform, "BtnQualityHigh", "HIGH", 314f, 64f, 140f, 38f, () =>
        {
            MultiplayerPerformanceManager.SetQualityPreset(PerformanceQualityPreset.High);
            SetFeedback(GameLocalization.T("Graphics quality set to HIGH.", "ปรับคุณภาพกราฟิกเป็น สูง แล้ว"), GrimoireTheme.InkEmerald);
        }, out _btnHighText);
        _btnHighText.fontSize = 13;

        _presetDetailText = MakeLabel(perfCard.transform, "PresetDetail", "",
            11, FontStyle.Italic, TextAnchor.MiddleCenter, GrimoireTheme.InkSecondary, 14f, 108f, 440f, 28f);

        _fpsCapLblText = MakeLabel(perfCard.transform, "FpsCapLbl", "Frame Rate Cap", 12, FontStyle.Bold, TextAnchor.MiddleLeft,
            GrimoireTheme.InkPrimary, 14f, 144f, 440f, 18f);

        _btnFps60 = MakeWoodButton(perfCard.transform, "BtnFps60", "60 FPS", 14f, 168f, 140f, 38f, () =>
        {
            MultiplayerPerformanceManager.SetTargetFps(60);
            SetFeedback(GameLocalization.T("Frame rate cap set to 60 FPS.", "จำกัดเฟรมเรตไว้ที่ 60 เฟรมแล้ว"), GrimoireTheme.InkEmerald);
        }, out _btnFps60Text);
        _btnFps60Text.fontSize = 13;

        _btnFps120 = MakeWoodButton(perfCard.transform, "BtnFps120", "120 FPS", 164f, 168f, 140f, 38f, () =>
        {
            MultiplayerPerformanceManager.SetTargetFps(120);
            SetFeedback(GameLocalization.T("Frame rate cap set to 120 FPS.", "จำกัดเฟรมเรตไว้ที่ 120 เฟรมแล้ว"), GrimoireTheme.InkEmerald);
        }, out _btnFps120Text);
        _btnFps120Text.fontSize = 13;

        _btnFpsUnlim = MakeWoodButton(perfCard.transform, "BtnFpsUnlim", "UNLIMITED", 314f, 168f, 140f, 38f, () =>
        {
            MultiplayerPerformanceManager.SetTargetFps(0);
            SetFeedback(GameLocalization.T("Frame rate cap set to UNLIMITED.", "ปลดล็อกเฟรมเรตเป็นไม่จำกัดแล้ว"), GrimoireTheme.InkEmerald);
        }, out _btnFpsUnlimText);
        _btnFpsUnlimText.fontSize = 13;

        _perfFootText = MakeLabel(perfCard.transform, "PerfFoot", "",
            10, FontStyle.Italic, TextAnchor.MiddleCenter, GrimoireTheme.InkMuted, 14f, 214f, 440f, 18f);

        MakeParchmentDivider(page.transform, 6f, 342f, 468f);

        // การ์ด 2: Display Mode, VSync & FPS Overlay (468 x 232, y = 354..586)
        var dispCard = MakeParchmentCard(page.transform, "DisplayOverlayCard", 6f, 354f, 468f, 232f, Color.white);

        _dispHeaderText = MakeLabel(dispCard.transform, "DispHeader", "DISPLAY & OVERLAY", 12, FontStyle.Bold, TextAnchor.MiddleLeft,
            GrimoireTheme.InkCrimson, 14f, 12f, 440f, 20f);

        _dispModeLblText = MakeLabel(dispCard.transform, "DispModeLbl", "Display Mode & Resolution (720p–4K)", 11, FontStyle.Bold, TextAnchor.MiddleLeft,
            GrimoireTheme.InkPrimary, 14f, 34f, 440f, 16f);

        _btnDispFullscreen = MakeWoodButton(dispCard.transform, "BtnDispFull", "FULLSCREEN", 14f, 54f, 140f, 30f, () =>
        {
            GameUserSettings.SetDisplayMode(FullScreenMode.ExclusiveFullScreen);
            SetFeedback(GameLocalization.T("Display mode set to Fullscreen.", "เปลี่ยนโหมดจอภาพเป็น เต็มจอ แล้ว"), GrimoireTheme.InkEmerald);
        }, out _btnDispFullText);
        _btnDispFullText.fontSize = 11;

        _btnDispBorderless = MakeWoodButton(dispCard.transform, "BtnDispBorderless", "BORDERLESS", 164f, 54f, 140f, 30f, () =>
        {
            GameUserSettings.SetDisplayMode(FullScreenMode.FullScreenWindow);
            SetFeedback(GameLocalization.T("Display mode set to Borderless.", "เปลี่ยนโหมดจอภาพเป็น ไร้ขอบ แล้ว"), GrimoireTheme.InkEmerald);
        }, out _btnDispBorderlessText);
        _btnDispBorderlessText.fontSize = 11;

        _btnDispWindowed = MakeWoodButton(dispCard.transform, "BtnDispWindowed", "WINDOWED", 314f, 54f, 140f, 30f, () =>
        {
            GameUserSettings.SetDisplayMode(FullScreenMode.Windowed);
            SetFeedback(GameLocalization.T("Display mode set to Windowed.", "เปลี่ยนโหมดจอภาพเป็น หน้าต่าง แล้ว"), GrimoireTheme.InkEmerald);
        }, out _btnDispWindowedText);
        _btnDispWindowedText.fontSize = 11;

        _btnRes720 = MakeWoodButton(dispCard.transform, "BtnRes720", "720p", 14f, 92f, 104f, 28f, () =>
        {
            GameUserSettings.SetResolution(1280, 720);
            RefreshGraphicsVisuals();
            SetFeedback(GameLocalization.T("Resolution: 1280×720 (HD)", "ความละเอียด: 1280×720 (HD)"), GrimoireTheme.InkEmerald);
        }, out var t720); t720.fontSize = 11;
        _btnRes1080 = MakeWoodButton(dispCard.transform, "BtnRes1080", "1080p", 126f, 92f, 104f, 28f, () =>
        {
            GameUserSettings.SetResolution(1920, 1080);
            RefreshGraphicsVisuals();
            SetFeedback(GameLocalization.T("Resolution: 1920×1080 (FHD)", "ความละเอียด: 1920×1080 (FHD)"), GrimoireTheme.InkEmerald);
        }, out var t1080); t1080.fontSize = 11;
        _btnRes1440 = MakeWoodButton(dispCard.transform, "BtnRes1440", "1440p", 238f, 92f, 104f, 28f, () =>
        {
            GameUserSettings.SetResolution(2560, 1440);
            RefreshGraphicsVisuals();
            SetFeedback(GameLocalization.T("Resolution: 2560×1440 (2K)", "ความละเอียด: 2560×1440 (2K)"), GrimoireTheme.InkEmerald);
        }, out var t1440); t1440.fontSize = 11;
        _btnRes4K = MakeWoodButton(dispCard.transform, "BtnRes4K", "4K UHD", 350f, 92f, 104f, 28f, () =>
        {
            GameUserSettings.SetResolution(3840, 2160);
            RefreshGraphicsVisuals();
            SetFeedback(GameLocalization.T("Resolution: 3840×2160 (4K)", "ความละเอียด: 3840×2160 (4K)"), GrimoireTheme.InkEmerald);
        }, out var t4k); t4k.fontSize = 11;

        _syncOverlayLblText = MakeLabel(dispCard.transform, "SyncOverlayLbl", "Vertical Sync & Performance Overlay", 11, FontStyle.Bold, TextAnchor.MiddleLeft,
            GrimoireTheme.InkPrimary, 14f, 126f, 440f, 16f);

        _btnVSync = MakeWoodButton(dispCard.transform, "BtnVSync", "VSync: OFF", 14f, 146f, 214f, 34f, () =>
        {
            bool next = !GameUserSettings.VSyncEnabled;
            GameUserSettings.SetVSyncEnabled(next);
            SetFeedback(next
                ? GameLocalization.T("VSync enabled (synced to monitor).", "เปิดใช้งาน VSync แล้ว")
                : GameLocalization.T("VSync disabled.", "ปิดใช้งาน VSync แล้ว"), GrimoireTheme.InkEmerald);
        }, out _btnVSyncLabel);
        _btnVSyncLabel.fontSize = 12;

        _btnToggleFps = MakeWoodButton(dispCard.transform, "BtnToggleFps", "FPS Counter: OFF", 240f, 146f, 214f, 34f, () =>
        {
            bool next = !MultiplayerPerformanceManager.ShowFpsCounter;
            MultiplayerPerformanceManager.SetShowFpsCounter(next);
            SetFeedback(next
                ? GameLocalization.T("Corner FPS counter enabled.", "เปิดแถบแสดงเฟรมเรตแล้ว")
                : GameLocalization.T("Corner FPS counter hidden.", "ซ่อนแถบแสดงเฟรมเรตแล้ว"), GrimoireTheme.InkSecondary);
        }, out _btnToggleFpsLabel);
        _btnToggleFpsLabel.fontSize = 12;

        _dispNoteText = MakeLabel(dispCard.transform, "DispNote", "",
            10, FontStyle.Italic, TextAnchor.MiddleCenter, GrimoireTheme.InkMuted, 14f, 184f, 440f, 36f);
    }

    // ---------------- Sub-Page 3: GAMEPLAY, CAMERA & HUD OVERLAYS ----------------

    private void BuildGameplaySubPage(Transform parent)
    {
        var page = new GameObject("SubPage_Gameplay", typeof(RectTransform));
        page.transform.SetParent(parent, false);
        FillWithPadding((RectTransform)page.transform, 0f);
        _subPageGameplay = page;

        // การ์ด 1: Camera & Controls (468 x 238, y = 92..330)
        var camCard = MakeParchmentCard(page.transform, "CameraControlsCard", 6f, 92f, 468f, 238f, Color.white);

        _camHeaderText = MakeLabel(camCard.transform, "CamHeader", "CAMERA & CONTROLS", 12, FontStyle.Bold, TextAnchor.MiddleLeft,
            GrimoireTheme.InkCrimson, 14f, 10f, 250f, 22f);

        MakeWoodButton(camCard.transform, "ResetCamBtn", "Reset Defaults", 334f, 8f, 120f, 26f, () =>
        {
            GameUserSettings.ResetCameraAndGameplayDefaults();
            RefreshGameplayVisuals();
            SetFeedback(GameLocalization.T("Camera & HUD settings restored to defaults.", "คืนค่ากล้องและการแสดงผลเป็นค่าเริ่มต้นแล้ว"), GrimoireTheme.InkEmerald);
        }, out _resetCamBtnText);
        _resetCamBtnText.fontSize = 10;

        BuildCompactSliderRow(camCard.transform, "Mouse Sens", 46f, 0.35f, 2.50f,
            v => { if (!_suppressSliderEvents) { GameUserSettings.SetMouseSensitivityMultiplier(v); UpdateGameplayLabels(); } },
            out _mouseSensTitle, out _mouseSensSlider, out _mouseSensLabel);
        BuildCompactSliderRow(camCard.transform, "Camera FOV", 90f, 55f, 80f,
            v => { if (!_suppressSliderEvents) { GameUserSettings.SetCameraFov(v); UpdateGameplayLabels(); } },
            out _fovTitle, out _fovSlider, out _fovLabel);
        BuildCompactSliderRow(camCard.transform, "Cam Shake", 134f, 0f, 1f,
            v => { if (!_suppressSliderEvents) { GameUserSettings.SetCameraShakeStrength(v); UpdateGameplayLabels(); } },
            out _shakeTitle, out _shakeSlider, out _shakeLabel);

        _btnInvertY = MakeWoodButton(camCard.transform, "BtnInvertY", "Invert Y: OFF", 14f, 184f, 214f, 38f, () =>
        {
            bool next = !GameUserSettings.InvertCameraY;
            GameUserSettings.SetInvertCameraY(next);
            SetFeedback(next
                ? GameLocalization.T("Camera Y-Axis inverted.", "กลับทิศแกนตั้งกล้องแล้ว")
                : GameLocalization.T("Camera Y-Axis normal.", "ตั้งแกนตั้งกล้องเป็นปกติแล้ว"), GrimoireTheme.InkEmerald);
        }, out _btnInvertYLabel);
        _btnInvertYLabel.fontSize = 12;

        _btnHoldRmb = MakeWoodButton(camCard.transform, "BtnHoldRmb", "Hold RMB: OFF", 240f, 184f, 214f, 38f, () =>
        {
            bool next = !GameUserSettings.HoldRightMouseToLook;
            GameUserSettings.SetHoldRightMouseToLook(next);
            SetFeedback(next
                ? GameLocalization.T("Camera rotates while holding Right Mouse.", "หมุนกล้องเฉพาะตอนกดคลิกขวาค้าง")
                : GameLocalization.T("Free-look camera enabled.", "หมุนกล้องอิสระด้วยเมาส์แล้ว"), GrimoireTheme.InkEmerald);
        }, out _btnHoldRmbLabel);
        _btnHoldRmbLabel.fontSize = 12;

        MakeParchmentDivider(page.transform, 6f, 338f, 468f);

        // การ์ด 2: Combat & HUD Overlays (468 x 238, y = 348..586 — 2 คอลัมน์ x 3 แถว โล่งสมมาตร!)
        var hudCard = MakeParchmentCard(page.transform, "CombatHudCard", 6f, 348f, 468f, 238f, Color.white);

        _hudHeaderText = MakeLabel(hudCard.transform, "HudHeader", "COMBAT & HUD OVERLAYS", 12, FontStyle.Bold, TextAnchor.MiddleLeft,
            GrimoireTheme.InkCrimson, 14f, 10f, 440f, 20f);

        _btnDamageNumbers = MakeWoodButton(hudCard.transform, "BtnDamageNumbers", "Damage Numbers: ON", 14f, 40f, 214f, 38f, () =>
        {
            bool next = !GameUserSettings.ShowDamageNumbers;
            GameUserSettings.SetShowDamageNumbers(next);
            SetFeedback(next
                ? GameLocalization.T("Damage numbers enabled.", "เปิดแสดงตัวเลขความเสียหายแล้ว")
                : GameLocalization.T("Damage numbers hidden.", "ซ่อนตัวเลขความเสียหายแล้ว"), GrimoireTheme.InkSecondary);
        }, out _btnDamageNumbersLabel);
        _btnDamageNumbersLabel.fontSize = 11;

        _btnLowHpVignette = MakeWoodButton(hudCard.transform, "BtnLowHpVignette", "Low-HP Flash: ON", 240f, 40f, 214f, 38f, () =>
        {
            bool next = !GameUserSettings.ShowLowHpVignette;
            GameUserSettings.SetShowLowHpVignette(next);
            SetFeedback(next
                ? GameLocalization.T("Low-HP vignette & hit flash enabled.", "เปิดขอบจอแดงเตือนเลือดต่ำแล้ว")
                : GameLocalization.T("Low-HP vignette & hit flash hidden.", "ปิดขอบจอแดงเตือนเลือดต่ำแล้ว"), GrimoireTheme.InkSecondary);
        }, out _btnLowHpVignetteLabel);
        _btnLowHpVignetteLabel.fontSize = 11;

        _btnControlsHint = MakeWoodButton(hudCard.transform, "BtnControlsHint", "Controls Hint: ON", 14f, 88f, 214f, 38f, () =>
        {
            bool next = !GameUserSettings.ShowControlsHint;
            GameUserSettings.SetShowControlsHint(next);
            SetFeedback(next
                ? GameLocalization.T("Corner controls hint enabled.", "เปิดป้ายแนะนำปุ่มมุมจอแล้ว")
                : GameLocalization.T("Corner controls hint hidden.", "ซ่อนป้ายแนะนำปุ่มมุมจอแล้ว"), GrimoireTheme.InkSecondary);
        }, out _btnControlsHintLabel);
        _btnControlsHintLabel.fontSize = 11;

        _btnDirMarkers = MakeWoodButton(hudCard.transform, "BtnDirMarkers", "Compass Pins: ON", 240f, 88f, 214f, 38f, () =>
        {
            bool next = !GameUserSettings.ShowDirectionalMarkers;
            GameUserSettings.SetShowDirectionalMarkers(next);
            SetFeedback(next
                ? GameLocalization.T("Directional edge markers enabled.", "เปิดหมุดชี้ทิศขอบจอแล้ว")
                : GameLocalization.T("Directional edge markers hidden.", "ซ่อนหมุดชี้ทิศขอบจอแล้ว"), GrimoireTheme.InkSecondary);
        }, out _btnDirMarkersLabel);
        _btnDirMarkersLabel.fontSize = 11;

        _btnLootLabels = MakeWoodButton(hudCard.transform, "BtnLootLabels", "Loot Labels: ON", 14f, 136f, 214f, 38f, () =>
        {
            bool next = !GameUserSettings.ShowWorldLootLabels;
            GameUserSettings.SetShowWorldLootLabels(next);
            SetFeedback(next
                ? GameLocalization.T("World loot nameplates enabled.", "เปิดป้ายชื่อไอเทมตกพื้นแล้ว")
                : GameLocalization.T("World loot nameplates hidden.", "ซ่อนป้ายชื่อไอเทมตกพื้นแล้ว"), GrimoireTheme.InkSecondary);
        }, out _btnLootLabelsLabel);
        _btnLootLabelsLabel.fontSize = 11;

        MakeWoodButton(hudCard.transform, "ControlsBtnPlay", "Controls Guide  [H]", 240f, 136f, 214f, 38f, () =>
        {
            _onCloseGrimoire?.Invoke();
            ControlsGuideUI.Instance?.SetModalOpen(true);
        }, out _controlsBtnPlayText);
        _controlsBtnPlayText.fontSize = 11;
        _controlsBtnPlayText.color = GrimoireTheme.BrassGoldBright;

        _btnUltimateCutscene = MakeWoodButton(hudCard.transform, "BtnUltimateCutscene", "Ultimate Cutscene: ON", 14f, 184f, 214f, 38f, () =>
        {
            bool next = !GameUserSettings.UltimateCutsceneEnabled;
            GameUserSettings.SetUltimateCutsceneEnabled(next);
            SetFeedback(next
                ? GameLocalization.T("Cinematic ultimate [X] cutscene enabled.", "เปิดคัตซีนสกิลอันติ [X] แล้ว")
                : GameLocalization.T("Cinematic ultimate [X] cutscene disabled.", "ปิดคัตซีนสกิลอันติ [X] แล้ว"), GrimoireTheme.InkEmerald);
        }, out _btnUltimateCutsceneLabel);
        _btnUltimateCutsceneLabel.fontSize = 11;

        _hudTipText = MakeLabel(hudCard.transform, "HudTip", "",
            10, FontStyle.Italic, TextAnchor.MiddleCenter, GrimoireTheme.InkMuted, 240f, 184f, 214f, 38f);
    }

    private void BuildCompactSliderRow(Transform parent, string title, float y,
        float minVal, float maxVal, UnityEngine.Events.UnityAction<float> onChanged,
        out Text titleLabel, out Slider slider, out Text valueLabel)
    {
        titleLabel = MakeLabel(parent, $"Lbl_{title}", title, 12, FontStyle.Bold, TextAnchor.MiddleLeft,
            GrimoireTheme.InkPrimary, 14f, y, 108f, 26f);

        var sliderGo = new GameObject($"Slider_{title}", typeof(RectTransform));
        sliderGo.transform.SetParent(parent, false);
        Place((RectTransform)sliderGo.transform, 126f, y + 7f, 260f, 12f);

        var trackBg = MakeImage(sliderGo.transform, "TrackBg", new Color(0.28f, 0.20f, 0.13f, 0.92f));
        UITheme.ApplySlicedStyle(trackBg, new Color(0.28f, 0.20f, 0.13f, 0.92f));
        trackBg.raycastTarget = false;
        FillWithPadding(trackBg.rectTransform, 0f);

        var fillArea = new GameObject("FillArea", typeof(RectTransform));
        fillArea.transform.SetParent(sliderGo.transform, false);
        FillWithPadding((RectTransform)fillArea.transform, 2f);

        var fill = MakeImage(fillArea.transform, "Fill", GrimoireTheme.BrassGold);
        fill.sprite = UITheme.GetFillSprite();
        fill.raycastTarget = false;
        FillWithPadding(fill.rectTransform, 0f);

        var handleArea = new GameObject("HandleArea", typeof(RectTransform));
        handleArea.transform.SetParent(sliderGo.transform, false);
        var haRt = (RectTransform)handleArea.transform;
        haRt.anchorMin = Vector2.zero; haRt.anchorMax = Vector2.one;
        haRt.offsetMin = new Vector2(8f, 0f); haRt.offsetMax = new Vector2(-8f, 0f);

        var handle = MakeImage(handleArea.transform, "Handle", GrimoireTheme.BrassGoldBright);
        handle.sprite = HudIcons.GetSprite("diamond");
        UITheme.AddShadow(handle.gameObject, 1.3f);
        handle.rectTransform.sizeDelta = new Vector2(16f, 16f);

        slider = sliderGo.AddComponent<Slider>();
        slider.minValue = minVal;
        slider.maxValue = maxVal;
        slider.fillRect = fill.rectTransform;
        slider.handleRect = handle.rectTransform;
        slider.targetGraphic = handle;
        slider.onValueChanged.AddListener(onChanged);

        valueLabel = MakeLabel(parent, $"Val_{title}", "100%", 12, FontStyle.Bold, TextAnchor.MiddleRight,
            GrimoireTheme.InkCrimson, 394f, y, 60f, 26f);
    }

    // ------------------------------------------------------------------ RIGHT PAGE: SESSION, SAFETY & EXIT (480 x 602)

    private void BuildRightSessionPage(Transform rightPage)
    {
        var root = new GameObject("SystemSessionRightPage", typeof(RectTransform));
        root.transform.SetParent(rightPage, false);
        FillWithPadding((RectTransform)root.transform, 0f);
        _rightContent = root;

        _sessTitleText = MakeLabel(root.transform, "SessTitle", "ADVENTURE SESSION", 18, FontStyle.Bold, TextAnchor.MiddleLeft,
            GrimoireTheme.InkCrimson, 6f, 8f, 286f, 26f);
        _sessBadgeText = MakeLabel(root.transform, "SessBadge", "REAL-TIME CO-OP", 11, FontStyle.Bold, TextAnchor.MiddleRight,
            GrimoireTheme.InkEmerald, 296f, 10f, 178f, 22f);

        MakeParchmentDivider(root.transform, 6f, 40f, 468f);

        var statusCard = MakeParchmentCard(root.transform, "SessionStatusCard", 6f, 50f, 468f, 118f, Color.white);

        _sessionHeroText = MakeLabel(statusCard.transform, "HeroLine", "Adventurer  •  Lv.1", 14, FontStyle.Bold,
            TextAnchor.MiddleLeft, GrimoireTheme.InkPrimary, 14f, 10f, 440f, 24f);
        _sessionZoneText = MakeLabel(statusCard.transform, "ZoneLine", "", 12, FontStyle.Bold,
            TextAnchor.MiddleLeft, GrimoireTheme.InkEmerald, 14f, 38f, 440f, 22f);
        _sessionSaveText = MakeLabel(statusCard.transform, "SaveLine", "", 11, FontStyle.Bold,
            TextAnchor.MiddleLeft, GrimoireTheme.InkSecondary, 14f, 62f, 440f, 20f);
        _sessionQuestText = MakeLabel(statusCard.transform, "QuestLine", "", 11, FontStyle.Bold,
            TextAnchor.MiddleLeft, GrimoireTheme.InkMuted, 14f, 86f, 306f, 24f);
        _abandonQuestBtn = MakeWoodButton(statusCard.transform, "AbandonQuestBtn", "Abandon Quest", 326f, 85f, 128f, 26f, () =>
        {
            var qm = QuestSystemManager.Instance;
            if (qm != null && qm.TryAbandonActiveQuest(out string title))
            {
                GameAudioManager.Play(GameSfxCue.UiClick);
                SetFeedback(GameLocalization.Tf("Abandoned quest: {0}", "ยกเลิกภารกิจ: {0}", title), GrimoireTheme.InkCrimson);
                RefreshLiveSessionInfo(force: true);
            }
        }, out _abandonQuestBtnText);
        _abandonQuestBtnText.fontSize = 10;
        _abandonQuestBtnText.color = new Color(1.00f, 0.72f, 0.66f, 1f);
        _abandonQuestBtn.gameObject.SetActive(false);

        MakeWoodButton(root.transform, "ResumeHeroBtn", "RESUME  [Esc]", 6f, 178f, 228f, 46f, () =>
        {
            _onCloseGrimoire?.Invoke();
        }, out _resumeBtnText);
        _resumeBtnText.fontSize = 14;
        _resumeBtnText.color = GrimoireTheme.BrassGoldBright;

        MakeWoodButton(root.transform, "DailyCheckInBtn", "✦ 7-Day Check-In [U]", 242f, 178f, 232f, 46f, () =>
        {
            _onCloseGrimoire?.Invoke();
            DailyCheckInUI.EnsureExists().OpenModal();
        }, out _dailyCheckInBtnText);
        _dailyCheckInBtnText.fontSize = 13;
        _dailyCheckInBtnText.color = new Color(1.00f, 0.90f, 0.45f, 1f);

        MakeParchmentDivider(root.transform, 6f, 234f, 468f);

        var safetyCard = MakeParchmentCard(root.transform, "SafetyCard", 6f, 244f, 468f, 138f, Color.white);
        _safeHeaderText = MakeLabel(safetyCard.transform, "SafeHeader", "SAVE & CHARACTER SAFETY", 12, FontStyle.Bold, TextAnchor.MiddleLeft,
            GrimoireTheme.InkCrimson, 14f, 10f, 440f, 20f);

        MakeWoodButton(safetyCard.transform, "SaveNowBtn", "Save Progress Now  (Local + Cloud)", 14f, 36f, 440f, 40f, () =>
        {
            bool ok = PlayerSaveManager.EnsureExists().SaveNow("ManualSystemMenu");
            GameAudioManager.Play(ok ? GameSfxCue.UiClick : GameSfxCue.Warning);
            SetFeedback(ok
                ? GameLocalization.T("Progress saved to Local & Cloud successfully!", "บันทึกข้อมูลลงเครื่องและคลาวด์สำเร็จแล้ว!")
                : GameLocalization.T("Player is not ready to save yet.", "ตัวละครยังไม่พร้อมบันทึกในขณะนี้"),
                ok ? GrimoireTheme.InkEmerald : GrimoireTheme.InkCrimson);
        }, out _saveNowBtnText);
        _saveNowBtnText.fontSize = 13;

        _unstuckBtn = MakeWoodButton(safetyCard.transform, "UnstuckBtn", "Unstuck  •  Return to Safe Zone", 14f, 84f, 440f, 40f, () =>
        {
            if (GameStabilityManager.EnsureExists().TryUnstuckToSafeZone(out string msg))
                _onCloseGrimoire?.Invoke();
            else
                SetFeedback(msg, GrimoireTheme.InkCrimson);
        }, out _unstuckBtnText);
        _unstuckBtnText.fontSize = 13;

        MakeParchmentDivider(root.transform, 6f, 392f, 468f);

        var leaveCard = MakeParchmentCard(root.transform, "LeaveCard", 6f, 402f, 468f, 124f, new Color(1.00f, 0.95f, 0.93f, 1f));
        _leaveHeaderText = MakeLabel(leaveCard.transform, "LeaveHeader", "LEAVE WORLD", 12, FontStyle.Bold, TextAnchor.MiddleLeft,
            GrimoireTheme.InkCrimson, 14f, 10f, 440f, 20f);

        MakeWoodButton(leaveCard.transform, "ReturnLobbyBtn", "Save & Return\nto Lobby", 14f, 36f, 214f, 50f, () =>
        {
            GrimoireConfirmModalUI.Show(
                GameLocalization.T("RETURN TO LOBBY?", "กลับหน้าล็อบบี้หรือไม่?"),
                GameLocalization.T(
                    "Your character progress, items, and quests will be saved before returning to the Lobby.",
                    "ระบบจะบันทึกตัวละคร ไอเทม และเควสต์ให้เรียบร้อยก่อนกลับหน้าล็อบบี้"),
                GameLocalization.T("Save & Return", "บันทึกและกลับล็อบบี้"),
                GameLocalization.T("Cancel", "ยกเลิก"),
                () =>
                {
                    _onCloseGrimoire?.Invoke();
                    GameStabilityManager.EnsureExists().SaveAndReturnToLobby();
                },
                isDanger: true);
        }, out _returnLobbyBtnText);
        _returnLobbyBtnText.fontSize = 12;

        MakeWoodButton(leaveCard.transform, "QuitGameBtn", "Save & Quit\nGame", 240f, 36f, 214f, 50f, () =>
        {
            GrimoireConfirmModalUI.Show(
                GameLocalization.T("QUIT GAME?", "ออกจากเกมหรือไม่?"),
                GameLocalization.T(
                    "Save your hero progress and close the game?",
                    "ต้องการบันทึกความคืบหน้าและปิดเกมหรือไม่?"),
                GameLocalization.T("Save & Quit", "บันทึกและออกเกม"),
                GameLocalization.T("Cancel", "ยกเลิก"),
                () => GameStabilityManager.EnsureExists().SaveAndQuitGame(),
                isDanger: true);
        }, out _quitGameBtnText);
        _quitGameBtnText.fontSize = 12;
        _quitGameBtnText.color = new Color(1.00f, 0.72f, 0.66f, 1f);

        _leaveNoteText = MakeLabel(leaveCard.transform, "LeaveNote", "",
            10, FontStyle.Italic, TextAnchor.MiddleCenter, GrimoireTheme.InkSecondary, 14f, 94f, 440f, 20f);

        var fbCard = MakeParchmentCard(root.transform, "FeedbackCard", 6f, 536f, 468f, 52f, Color.white);
        _feedbackText = MakeLabel(fbCard.transform, "FeedbackText", "", 12, FontStyle.Bold, TextAnchor.MiddleCenter,
            GrimoireTheme.InkSecondary, 12f, 6f, 444f, 40f);
    }

    // ------------------------------------------------------------------ Full Bilingual Label Sync

    private void ApplyLocalizedStaticLabels()
    {
        if (_optTitleText != null) _optTitleText.text = GameLocalization.T("SETTINGS & OPTIONS", "การตั้งค่าระบบ");
        if (_optSubText != null) _optSubText.text = GameLocalization.T("Saved Automatically", "บันทึกอัตโนมัติ");
        if (_subTabAudioText != null) _subTabAudioText.text = GameLocalization.T("GENERAL", "ทั่วไป");
        if (_subTabGraphicsText != null) _subTabGraphicsText.text = GameLocalization.T("GRAPHICS", "กราฟิก");
        if (_subTabGameplayText != null) _subTabGameplayText.text = GameLocalization.T("GAMEPLAY", "การเล่น");

        if (_langHeaderText != null) _langHeaderText.text = GameLocalization.T("LANGUAGE  •  ภาษา", "ภาษาของเกม  •  LANGUAGE");
        if (_audioHeaderText != null) _audioHeaderText.text = GameLocalization.T("SOUND CHANNELS", "ระดับเสียง");
        if (_resetAudioBtnText != null) _resetAudioBtnText.text = GameLocalization.T("Reset", "รีเซ็ต");
        if (_masterLbl != null) _masterLbl.text = GameLocalization.T("Master", "เสียงหลัก");
        if (_sfxLbl != null) _sfxLbl.text = GameLocalization.T("Effects (SFX)", "เอฟเฟกต์");
        if (_uiLbl != null) _uiLbl.text = GameLocalization.T("Interface", "เสียงเมนู");
        if (_bgmLbl != null) _bgmLbl.text = GameLocalization.T("Music (BGM)", "ดนตรีประกอบ");

        if (_keysHeaderText != null) _keysHeaderText.text = GameLocalization.T("QUICK KEYBINDS", "ปุ่มลัดสำคัญ");
        if (_keysLeftText != null)
            _keysLeftText.text = GameLocalization.T(
                "[I / Tab]  Bag   •   [M]  World Map   •   [U]  Check-In\n[B]  Bestiary   •   [P]  Party   •   [V]  PvP",
                "[I / Tab]  กระเป๋า   •   [M]  แผนที่   •   [U]  เช็คอิน 7 วัน\n[B]  สมุดบอส   •   [P]  ปาร์ตี้   •   [V]  PvP");
        if (_keysRightText != null)
            _keysRightText.text = GameLocalization.T(
                "[1]  Weapon   •   [2–7]  Hotbar   •   [Enter]  Chat\n[E / G]  Loot / NPC   •   [T]  Quick Ping",
                "[1]  อาวุธ   •   [2–7]  ช่องลัด   •   [Enter]  แชท\n[E / G]  เก็บ / คุย   •   [T]  ส่งสัญญาณ");
        if (_controlsBtnAudioText != null)
            _controlsBtnAudioText.text = GameLocalization.T("View Full Controls Guide  [H]", "เปิดคู่มือปุ่มควบคุมทั้งหมด  [H]");

        if (_perfHeaderText != null) _perfHeaderText.text = GameLocalization.T("QUALITY & PERFORMANCE  [F8]", "คุณภาพและประสิทธิภาพ  [F8]");
        if (_qualityLblText != null) _qualityLblText.text = GameLocalization.T("Graphics Quality Preset", "ระดับคุณภาพกราฟิก");
        if (_btnLowText != null) _btnLowText.text = GameLocalization.T("LOW", "ต่ำ");
        if (_btnMedText != null) _btnMedText.text = GameLocalization.T("MEDIUM", "ปานกลาง");
        if (_btnHighText != null) _btnHighText.text = GameLocalization.T("HIGH", "สูง");
        if (_fpsCapLblText != null) _fpsCapLblText.text = GameLocalization.T("Frame Rate Cap", "จำกัดอัตราเฟรม (FPS)");
        if (_btnFps60Text != null) _btnFps60Text.text = GameLocalization.T("60 FPS", "60 เฟรม");
        if (_btnFps120Text != null) _btnFps120Text.text = GameLocalization.T("120 FPS", "120 เฟรม");
        if (_btnFpsUnlimText != null) _btnFpsUnlimText.text = GameLocalization.T("UNLIMITED", "ไม่จำกัด");
        if (_perfFootText != null)
            _perfFootText.text = GameLocalization.T(
                "Lower presets reduce remote cloth & shadow cost during large boss fights.",
                "ระดับที่ต่ำลงช่วยเพิ่มความลื่นไหลเมื่อสู้บอสร่วมกับเพื่อนหลายคน");

        if (_dispHeaderText != null) _dispHeaderText.text = GameLocalization.T("DISPLAY & OVERLAY", "จอภาพและการแสดงผล");
        if (_dispModeLblText != null) _dispModeLblText.text = GameLocalization.T("Display Mode", "รูปแบบหน้าจอ");
        if (_btnDispFullText != null) _btnDispFullText.text = GameLocalization.T("FULLSCREEN", "เต็มจอ");
        if (_btnDispBorderlessText != null) _btnDispBorderlessText.text = GameLocalization.T("BORDERLESS", "ไร้ขอบ");
        if (_btnDispWindowedText != null) _btnDispWindowedText.text = GameLocalization.T("WINDOWED", "หน้าต่าง");
        if (_syncOverlayLblText != null) _syncOverlayLblText.text = GameLocalization.T("Vertical Sync & FPS Overlay", "ซิงก์ภาพและตัววัดเฟรมเรต");
        if (_dispNoteText != null)
            _dispNoteText.text = GameLocalization.T(
                "VSync prevents screen tearing and overrides the FPS cap while ON.\nDisplay Mode applies in standalone builds.",
                "VSync ช่วยลดภาพฉีกขาดและใช้แทนการจำกัดเฟรมเมื่อเปิดใช้งาน\nรูปแบบหน้าจอจะมีผลเต็มรูปแบบเมื่อเล่นตัวเกมที่บิลด์แล้ว");

        if (_camHeaderText != null) _camHeaderText.text = GameLocalization.T("CAMERA & CONTROLS", "กล้องและการควบคุม");
        if (_resetCamBtnText != null) _resetCamBtnText.text = GameLocalization.T("Reset Defaults", "คืนค่าเริ่มต้น");
        if (_mouseSensTitle != null) _mouseSensTitle.text = GameLocalization.T("Mouse Sens", "ความไวเมาส์");
        if (_fovTitle != null) _fovTitle.text = GameLocalization.T("Camera FOV", "มุมมองกล้อง");
        if (_shakeTitle != null) _shakeTitle.text = GameLocalization.T("Cam Shake", "แรงสั่นกล้อง");
        if (_hudHeaderText != null) _hudHeaderText.text = GameLocalization.T("COMBAT & HUD OVERLAYS", "การแสดงผลบนหน้าจอ");
        if (_controlsBtnPlayText != null) _controlsBtnPlayText.text = GameLocalization.T("Controls Guide  [H]", "คู่มือปุ่มกด  [H]");
        if (_hudTipText != null)
            _hudTipText.text = GameLocalization.T(
                "All HUD toggles apply immediately.",
                "การตั้งค่า HUD มีผลทันที");

        if (_sessTitleText != null) _sessTitleText.text = GameLocalization.T("ADVENTURE SESSION", "เซสชันการผจญภัย");
        if (_sessBadgeText != null) _sessBadgeText.text = GameLocalization.T("REAL-TIME CO-OP", "ร่วมผจญภัยออนไลน์");
        if (_abandonQuestBtnText != null) _abandonQuestBtnText.text = GameLocalization.T("Abandon Quest", "ยกเลิกภารกิจ");
        if (_resumeBtnText != null) _resumeBtnText.text = GameLocalization.T("RESUME  [Esc]", "กลับสู่เกม  [Esc]");
        if (_dailyCheckInBtnText != null) _dailyCheckInBtnText.text = GameLocalization.T("✦ 7-Day Check-In  [U]", "✦ เช็คอิน 7 วัน  [U]");
        if (_safeHeaderText != null) _safeHeaderText.text = GameLocalization.T("SAVE & CHARACTER SAFETY", "บันทึกและความปลอดภัย");
        if (_saveNowBtnText != null) _saveNowBtnText.text = GameLocalization.T("Save Progress Now  (Local + Cloud)", "บันทึกความคืบหน้าทันที (เครื่องและคลาวด์)");
        if (_leaveHeaderText != null) _leaveHeaderText.text = GameLocalization.T("LEAVE WORLD", "ออกจากโลกเกม");
        if (_returnLobbyBtnText != null) _returnLobbyBtnText.text = GameLocalization.T("Save & Return\nto Lobby", "บันทึกและกลับ\nหน้าห้องรวม");
        if (_quitGameBtnText != null) _quitGameBtnText.text = GameLocalization.T("Save & Quit\nGame", "บันทึกและ\nออกจากเกม");
        if (_leaveNoteText != null)
            _leaveNoteText.text = GameLocalization.T(
                "Inventory, Gold, quests & gear levels are saved safely before leaving.",
                "กระเป๋า เงิน ภารกิจ และระดับตีบวกทั้งหมดจะถูกบันทึกอย่างปลอดภัยก่อนออก");
    }

    private void RefreshLanguageButtons()
    {
        bool isTh = GameLocalization.IsThai;
        SetOptionHighlight(_btnLangEn, !isTh);
        SetOptionHighlight(_btnLangTh, isTh);
    }

    private void OnUserSettingsChanged()
    {
        RefreshGraphicsVisuals();
        RefreshGameplayVisuals();
    }

    private void OnToggleMuteAll()
    {
        if (GameAudioManager.MasterVolume > 0.001f)
        {
            _preMuteMasterVolume = GameAudioManager.MasterVolume;
            GameAudioManager.SetMasterVolume(0f);
        }
        else
        {
            GameAudioManager.SetMasterVolume(Mathf.Max(0.25f, _preMuteMasterVolume));
        }
        SyncAudioSliders();
    }

    private void SyncAudioSliders()
    {
        _suppressSliderEvents = true;
        if (_masterSlider != null) _masterSlider.value = GameAudioManager.MasterVolume;
        if (_sfxSlider != null) _sfxSlider.value = GameAudioManager.SfxVolume;
        if (_uiSlider != null) _uiSlider.value = GameAudioManager.UiVolume;
        if (_bgmSlider != null) _bgmSlider.value = GameAudioManager.BgmVolume;
        UpdateVolumeLabels();
        _suppressSliderEvents = false;
    }

    private void UpdateVolumeLabels()
    {
        if (_masterPct != null) _masterPct.text = $"{Mathf.RoundToInt(GameAudioManager.MasterVolume * 100f)}%";
        if (_sfxPct != null) _sfxPct.text = $"{Mathf.RoundToInt(GameAudioManager.SfxVolume * 100f)}%";
        if (_uiPct != null) _uiPct.text = $"{Mathf.RoundToInt(GameAudioManager.UiVolume * 100f)}%";
        if (_bgmPct != null) _bgmPct.text = $"{Mathf.RoundToInt(GameAudioManager.BgmVolume * 100f)}%";
        if (_muteBtnText != null)
            _muteBtnText.text = GameAudioManager.MasterVolume <= 0.001f
                ? GameLocalization.T("Unmute", "เปิดเสียง")
                : GameLocalization.T("Mute All", "ปิดเสียง");
    }

    private void RefreshGraphicsVisuals()
    {
        GameUserSettings.EnsureLoaded();
        var preset = MultiplayerPerformanceManager.CurrentPreset;
        SetOptionHighlight(_btnLow, preset == PerformanceQualityPreset.Low);
        SetOptionHighlight(_btnMed, preset == PerformanceQualityPreset.Medium);
        SetOptionHighlight(_btnHigh, preset == PerformanceQualityPreset.High);

        if (_presetDetailText != null)
        {
            _presetDetailText.text = preset switch
            {
                PerformanceQualityPreset.Low => GameLocalization.T(
                    "75% Render Scale  •  1 Shadow Cascade  •  Remote Cloth OFF (Max FPS for 4P Co-op)",
                    "ความละเอียดเรนเดอร์ 75%  •  เงา 1 ชั้น  •  ปิดผ้าคลุมผู้เล่นอื่น (ลื่นสุดสำหรับปาร์ตี้ 4 คน)"),
                PerformanceQualityPreset.Medium => GameLocalization.T(
                    "100% Scale  •  3 Shadow Cascades (2K, 95m)  •  MSAA 2x  •  Rich HDR",
                    "ความละเอียด 100%  •  เงานุ่ม 3 ชั้น (2K, 95ม.)  •  MSAA 2x  •  แสง HDR"),
                _ => GameLocalization.T(
                    "100% Scale  •  3 Shadow Cascades (2K, 115m)  •  MSAA 2x  •  SSAO ON",
                    "ความละเอียด 100%  •  เงานุ่ม 3 ชั้น (2K, 115ม.)  •  MSAA 2x  •  เปิด SSAO")
            };
        }

        int fps = MultiplayerPerformanceManager.TargetFps;
        SetOptionHighlight(_btnFps60, fps == 60);
        SetOptionHighlight(_btnFps120, fps == 120);
        SetOptionHighlight(_btnFpsUnlim, fps == 0);

        FullScreenMode mode = GameUserSettings.DisplayMode;
        SetOptionHighlight(_btnDispFullscreen, mode == FullScreenMode.ExclusiveFullScreen);
        SetOptionHighlight(_btnDispBorderless, mode == FullScreenMode.FullScreenWindow || mode == FullScreenMode.MaximizedWindow);
        SetOptionHighlight(_btnDispWindowed, mode == FullScreenMode.Windowed);

        int rw = GameUserSettings.ResolutionWidth;
        int rh = GameUserSettings.ResolutionHeight;
        SetOptionHighlight(_btnRes720, rw == 1280 && rh == 720);
        SetOptionHighlight(_btnRes1080, rw == 1920 && rh == 1080);
        SetOptionHighlight(_btnRes1440, rw == 2560 && rh == 1440);
        SetOptionHighlight(_btnRes4K, rw == 3840 && rh == 2160);

        bool vsync = GameUserSettings.VSyncEnabled;
        SetOptionHighlight(_btnVSync, vsync);
        if (_btnVSyncLabel != null)
            _btnVSyncLabel.text = vsync ? GameLocalization.T("VSync: ON", "VSync: เปิด") : GameLocalization.T("VSync: OFF", "VSync: ปิด");

        bool showFps = MultiplayerPerformanceManager.ShowFpsCounter;
        SetOptionHighlight(_btnToggleFps, showFps);
        if (_btnToggleFpsLabel != null)
            _btnToggleFpsLabel.text = showFps ? GameLocalization.T("FPS Counter: ON", "แสดงเฟรมเรต: เปิด") : GameLocalization.T("FPS Counter: OFF", "แสดงเฟรมเรต: ปิด");

        if (_displaySummaryText != null)
        {
            string fpsStr = vsync ? "VSync" : (fps > 0 ? $"{fps} FPS" : GameLocalization.T("Uncapped", "ไม่จำกัด"));
            _displaySummaryText.text = $"{Screen.width}×{Screen.height}  •  {fpsStr}";
        }
    }

    private void RefreshGameplayVisuals()
    {
        GameUserSettings.EnsureLoaded();
        _suppressSliderEvents = true;
        if (_mouseSensSlider != null) _mouseSensSlider.value = GameUserSettings.MouseSensitivityMultiplier;
        if (_fovSlider != null) _fovSlider.value = GameUserSettings.CameraFov;
        if (_shakeSlider != null) _shakeSlider.value = GameUserSettings.CameraShakeStrength;
        UpdateGameplayLabels();
        _suppressSliderEvents = false;

        SetOptionHighlight(_btnInvertY, GameUserSettings.InvertCameraY);
        if (_btnInvertYLabel != null)
            _btnInvertYLabel.text = GameUserSettings.InvertCameraY
                ? GameLocalization.T("Invert Y-Axis: ON", "กลับแกนตั้ง: เปิด")
                : GameLocalization.T("Invert Y-Axis: OFF", "กลับแกนตั้ง: ปิด");

        SetOptionHighlight(_btnHoldRmb, GameUserSettings.HoldRightMouseToLook);
        if (_btnHoldRmbLabel != null)
            _btnHoldRmbLabel.text = GameUserSettings.HoldRightMouseToLook
                ? GameLocalization.T("Hold RMB Look: ON", "คลิกขวาค้างหมุน: เปิด")
                : GameLocalization.T("Hold RMB Look: OFF", "คลิกขวาค้างหมุน: ปิด");

        SetOptionHighlight(_btnDamageNumbers, GameUserSettings.ShowDamageNumbers);
        if (_btnDamageNumbersLabel != null)
            _btnDamageNumbersLabel.text = GameUserSettings.ShowDamageNumbers
                ? GameLocalization.T("Damage Numbers: ON", "ตัวเลขดาเมจ: เปิด")
                : GameLocalization.T("Damage Numbers: OFF", "ตัวเลขดาเมจ: ปิด");

        SetOptionHighlight(_btnLowHpVignette, GameUserSettings.ShowLowHpVignette);
        if (_btnLowHpVignetteLabel != null)
            _btnLowHpVignetteLabel.text = GameUserSettings.ShowLowHpVignette
                ? GameLocalization.T("Low-HP Flash: ON", "ขอบแดงเตือนเลือด: เปิด")
                : GameLocalization.T("Low-HP Flash: OFF", "ขอบแดงเตือนเลือด: ปิด");

        SetOptionHighlight(_btnControlsHint, GameUserSettings.ShowControlsHint);
        if (_btnControlsHintLabel != null)
            _btnControlsHintLabel.text = GameUserSettings.ShowControlsHint
                ? GameLocalization.T("Controls Hint: ON", "ป้ายปุ่มมุมจอ: เปิด")
                : GameLocalization.T("Controls Hint: OFF", "ป้ายปุ่มมุมจอ: ปิด");

        SetOptionHighlight(_btnDirMarkers, GameUserSettings.ShowDirectionalMarkers);
        if (_btnDirMarkersLabel != null)
            _btnDirMarkersLabel.text = GameUserSettings.ShowDirectionalMarkers
                ? GameLocalization.T("Compass Pins: ON", "หมุดชี้ทิศขอบจอ: เปิด")
                : GameLocalization.T("Compass Pins: OFF", "หมุดชี้ทิศขอบจอ: ปิด");

        SetOptionHighlight(_btnLootLabels, GameUserSettings.ShowWorldLootLabels);
        if (_btnLootLabelsLabel != null)
            _btnLootLabelsLabel.text = GameUserSettings.ShowWorldLootLabels
                ? GameLocalization.T("Loot Labels: ON", "ป้ายชื่อของตกพื้น: เปิด")
                : GameLocalization.T("Loot Labels: OFF", "ป้ายชื่อของตกพื้น: ปิด");

        SetOptionHighlight(_btnUltimateCutscene, GameUserSettings.UltimateCutsceneEnabled);
        if (_btnUltimateCutsceneLabel != null)
            _btnUltimateCutsceneLabel.text = GameUserSettings.UltimateCutsceneEnabled
                ? GameLocalization.T("Ultimate Cutscene: ON", "คัตซีนอันติ: เปิด")
                : GameLocalization.T("Ultimate Cutscene: OFF", "คัตซีนอันติ: ปิด");
    }

    private void UpdateGameplayLabels()
    {
        if (_mouseSensLabel != null)
            _mouseSensLabel.text = $"{Mathf.RoundToInt(GameUserSettings.MouseSensitivityMultiplier * 100f)}%";
        if (_fovLabel != null)
            _fovLabel.text = $"{Mathf.RoundToInt(GameUserSettings.CameraFov)}°";
        if (_shakeLabel != null)
            _shakeLabel.text = $"{Mathf.RoundToInt(GameUserSettings.CameraShakeStrength * 100f)}%";
    }

    private static void SetOptionHighlight(Button btn, bool active)
    {
        if (btn == null) return;
        var img = btn.GetComponent<Image>();
        if (img != null)
            img.color = active ? new Color(1.24f, 1.08f, 0.72f, 1f) : new Color(0.76f, 0.70f, 0.64f, 0.94f);
        var txt = btn.GetComponentInChildren<Text>();
        if (txt != null)
            txt.color = active ? GrimoireTheme.BrassGoldBright : GrimoireTheme.WaxSealText;
    }

    private void RefreshLiveSessionInfo(bool force)
    {
        var combat = PlayerCombat.Local;
        var capsule = PlayerCapsule.Local;

        bool capsuleValid = capsule != null && capsule.Object != null && capsule.Object.IsValid;
        string nick = capsuleValid && !string.IsNullOrEmpty(capsule.Nick.Value) ? capsule.Nick.Value : GameLocalization.T("Adventurer", "นักผจญภัย");
        int lvl = combat != null && combat.IsSpawned ? Mathf.Clamp(combat.NetworkLevel, 1, PlayerCombat.MaxLevel) : 1;
        bool isMax = combat != null && combat.IsSpawned && combat.IsMaxLevel;

        if (force || lvl != _lastLevel || !string.Equals(nick, _lastNick, System.StringComparison.Ordinal))
        {
            _lastLevel = lvl;
            _lastNick = nick;
            if (_sessionHeroText != null)
                _sessionHeroText.text = isMax
                    ? GameLocalization.Tf("{0}   •   Lv.{1} MAX", "{0}   •   เลเวล {1} สูงสุด", nick, PlayerCombat.MaxLevel)
                    : GameLocalization.Tf("{0}   •   Lv.{1}", "{0}   •   เลเวล {1}", nick, lvl);
        }

        int zoneState = 0;
        if (combat != null && combat.IsSpawned)
        {
            if (combat.IsDead) zoneState = 3;
            else if (combat.IsInSafeZone || SafeZone.IsPlayerInAnySafeZone(combat)) zoneState = 1;
            else if (combat.IsInCombat) zoneState = 2;
        }
        if (force || zoneState != _lastZoneState)
        {
            _lastZoneState = zoneState;
            if (_sessionZoneText != null)
            {
                switch (zoneState)
                {
                    case 1:
                        _sessionZoneText.text = GameLocalization.T("Location: Safe Zone (Sanctuary • Combat Locked)", "พื้นที่: เขตปลอดภัย (งดการต่อสู้)");
                        _sessionZoneText.color = GrimoireTheme.InkEmerald;
                        break;
                    case 2:
                        _sessionZoneText.text = GameLocalization.T("Location: Wilderness (In Combat — Unstuck Locked)", "พื้นที่: เขตอันตราย (กำลังต่อสู้ — ล็อกปุ่มปลดค้าง)");
                        _sessionZoneText.color = GrimoireTheme.InkCrimson;
                        break;
                    case 3:
                        _sessionZoneText.text = GameLocalization.T("Status: Defeated (Respawning...)", "สถานะ: พ่ายแพ้ (กำลังเกิดใหม่...)");
                        _sessionZoneText.color = GrimoireTheme.InkCrimson;
                        break;
                    default:
                        _sessionZoneText.text = GameLocalization.T("Location: Open World (Exploration)", "พื้นที่: โลกกว้าง (กำลังสำรวจ)");
                        _sessionZoneText.color = GrimoireTheme.InkGoldAccent;
                        break;
                }
            }
        }

        if (force && _sessionSaveText != null)
        {
            _sessionSaveText.text = GameLocalization.Tf("Cloud Save: {0}", "สถานะการบันทึก: {0}", _lastSaveLabel);
            _sessionSaveText.color = _lastSaveColor;
        }

        if (_sessionQuestText != null && _abandonQuestBtn != null)
        {
            var qm = QuestSystemManager.Instance;
            NpcQuestConfig activeQuest = null;
            int activeCount = qm != null ? qm.GetActiveQuestCount() : 0;
            bool hasQuest = qm != null && qm.HasActiveQuest(out activeQuest) && activeQuest != null;
            if (hasQuest)
            {
                var prog = qm.GetProgress(activeQuest);
                string extra = activeCount > 1 ? $" (+{activeCount - 1})" : "";
                _sessionQuestText.text = GameLocalization.Tf(
                    "Quest [{0}/{1}]: {2} ({3}/{4}){5}",
                    "ภารกิจ [{0}/{1}]: {2} ({3}/{4}){5}",
                    activeCount, QuestSystemManager.MaxActiveQuests, activeQuest.questTitle, prog.currentKills, activeQuest.requiredKillCount, extra);
                _sessionQuestText.color = prog.status == QuestStatus.ReadyToTurnIn ? GrimoireTheme.InkEmerald : GrimoireTheme.InkCrimson;
                if (!_abandonQuestBtn.gameObject.activeSelf) _abandonQuestBtn.gameObject.SetActive(true);
            }
            else
            {
                _sessionQuestText.text = GameLocalization.T("Active Quest: None (Talk to Quest NPCs [G])", "ภารกิจปัจจุบัน: ไม่มี (คุยกับ NPC ภารกิจ [G])");
                _sessionQuestText.color = GrimoireTheme.InkMuted;
                if (_abandonQuestBtn.gameObject.activeSelf) _abandonQuestBtn.gameObject.SetActive(false);
            }
        }
    }

    private void RefreshUnstuckButtonState(bool force)
    {
        if (_unstuckBtn == null || _unstuckBtnText == null) return;
        var player = PlayerCombat.Local;
        var mgr = GameStabilityManager.EnsureExists();
        float cd = mgr.UnstuckCooldownRemaining;

        int state = (player != null && player.IsInCombat) ? 1 : (cd > 0.1f ? 2 : 0);
        int secs = state == 2 ? Mathf.CeilToInt(cd) : 0;
        if (!force && state == _lastUnstuckState && secs == _lastUnstuckSecs) return;

        _lastUnstuckState = state;
        _lastUnstuckSecs = secs;

        if (state == 1)
        {
            _unstuckBtn.interactable = false;
            _unstuckBtnText.text = GameLocalization.T("Unstuck to Safe Zone  (Disabled in Combat)", "ปลดค้างกลับเขตปลอดภัย (ปิดชั่วคราวขณะต่อสู้)");
            _unstuckBtnText.color = new Color(0.84f, 0.80f, 0.74f, 0.72f);
        }
        else if (state == 2)
        {
            _unstuckBtn.interactable = false;
            _unstuckBtnText.text = GameLocalization.Tf("Unstuck to Safe Zone  (Cooldown {0}s)", "ปลดค้างกลับเขตปลอดภัย (รออีก {0} วินาที)", secs);
            _unstuckBtnText.color = new Color(0.84f, 0.80f, 0.74f, 0.72f);
        }
        else
        {
            _unstuckBtn.interactable = true;
            _unstuckBtnText.text = GameLocalization.T("Unstuck  •  Return to Safe Zone", "ปลดค้างตัวละคร  •  กลับสู่เขตปลอดภัย");
            _unstuckBtnText.color = GrimoireTheme.WaxSealText;
        }
    }

    private void OnSaveStateChanged(CloudSaveState state, string text)
    {
        _lastSaveLabel = string.IsNullOrEmpty(text) ? state.ToString() : text;
        _lastSaveColor = state switch
        {
            CloudSaveState.CloudSaved => GrimoireTheme.InkEmerald,
            CloudSaveState.Saving => GrimoireTheme.InkGoldAccent,
            CloudSaveState.LocalBackupOnly => GrimoireTheme.InkGoldAccent,
            _ => GrimoireTheme.InkSecondary
        };
        if (_sessionSaveText != null)
        {
            _sessionSaveText.text = GameLocalization.Tf("Cloud Save: {0}", "สถานะการบันทึก: {0}", _lastSaveLabel);
            _sessionSaveText.color = _lastSaveColor;
        }
    }

    private void SetFeedback(string msg, Color color)
    {
        if (_feedbackText != null)
        {
            _feedbackText.text = msg;
            _feedbackText.color = color;
        }
    }

    // ------------------------------------------------------------------ Helpers

    private static Image MakeParchmentCard(Transform parent, string name, float x, float y, float w, float h, Color tint)
    {
        var img = MakeImage(parent, name, tint);
        GrimoireTheme.ApplySliced(img, GrimoireTheme.GetParchmentInsetSprite(), tint);
        img.raycastTarget = false;
        Place(img.rectTransform, x, y, w, h);
        return img;
    }

    private static void FillWithPadding(RectTransform rt, float pad)
    {
        rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one;
        rt.offsetMin = new Vector2(pad, pad); rt.offsetMax = new Vector2(-pad, -pad);
    }

    private static void Place(RectTransform rt, float x, float y, float w, float h)
    {
        rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0f, 1f);
        rt.anchoredPosition = new Vector2(x, -y);
        rt.sizeDelta = new Vector2(w, h);
    }

    private static Image MakeImage(Transform parent, string name, Color color)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        go.transform.SetParent(parent, false);
        var img = go.GetComponent<Image>();
        img.color = color;
        return img;
    }

    private static void MakeParchmentDivider(Transform parent, float x, float y, float w)
    {
        var div = MakeImage(parent, "Divider", Color.white);
        Sprite goldDiv = GrimoireTheme.GetDividerGoldSprite();
        div.sprite = goldDiv != null ? goldDiv : GrimoireTheme.GetParchmentDividerSprite();
        div.raycastTarget = false;
        Place(div.rectTransform, x, goldDiv != null ? y - 6f : y, w, goldDiv != null ? 16f : 3f);
    }

    private Text MakeLabel(Transform parent, string name, string text, int size, FontStyle style, TextAnchor anchor,
        Color color, float x, float y, float w, float h)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
        go.transform.SetParent(parent, false);
        Place((RectTransform)go.transform, x, y, w, h);
        var t = go.GetComponent<Text>();
        t.font = _font;
        t.fontSize = size;
        t.fontStyle = style;
        t.alignment = anchor;
        t.color = color;
        t.text = text;
        t.raycastTarget = false;
        t.horizontalOverflow = HorizontalWrapMode.Wrap;
        t.verticalOverflow = VerticalWrapMode.Truncate;
        GameLocalization.EnsureThaiVerticalSafe(t);
        return t;
    }

    private Button MakeWoodButton(Transform parent, string name, string label, float x, float y, float w, float h,
        UnityEngine.Events.UnityAction onClick, out Text labelOut)
    {
        var img = MakeImage(parent, name, Color.white);
        Place(img.rectTransform, x, y, w, h);

        var btn = img.gameObject.AddComponent<Button>();
        GrimoireTheme.ApplySpriteSwapWoodButton(btn, img);
        btn.onClick.AddListener(() =>
        {
            GameAudioManager.Play(GameSfxCue.UiClick);
            onClick?.Invoke();
        });

        labelOut = MakeLabel(img.transform, "Text", label, 13, FontStyle.Bold, TextAnchor.MiddleCenter,
            GrimoireTheme.WaxSealText, 6f, 2f, w - 12f, h - 4f);
        UITheme.AddShadow(labelOut.gameObject, 1f);
        return btn;
    }
}
