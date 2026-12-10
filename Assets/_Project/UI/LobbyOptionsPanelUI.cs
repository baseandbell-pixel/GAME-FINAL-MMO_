using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

/// <summary>
/// หน้าตั้งค่าในฉาก Lobby / Main Menu สไตล์ AAA Dark Fantasy (Smoky Obsidian Vignette + Left Brush-Stroke Rail + Borderless Stage):
///   - พื้นหลังสโมคกี้ไล่ระดับซ้ายเข้ม-ขวาโปร่ง ปล่อยให้ฉาก 3D ล็อบบี้เรืองแสงอ่อนๆ ด้านขวา
///   - แถบนำทางด้านบน (GENERAL | GRAPHICS | GAMEPLAY) พร้อมเส้นใต้สว่าง, เพชรทองเหนือแท็บ และค่าสถานะจอ/FPS มุมขวาบน
///   - แถบหมวดหมู่ด้านซ้าย 6 หมวดพร้อมแถบแปรงพู่กันสีงาช้าง (Painterly Brush-Stroke Highlight) สำหรับหมวดที่เลือก
///   - พื้นที่รายละเอียดฝั่งขวาแบบไร้กรอบรกตา พร้อมตราประจำหมวด Grimoire_AvatarRing + หัวข้อใหญ่ + สไลเดอร์เพชรทอง
///   - เชื่อมตรงกับระบบตั้งค่าในเกมจริงทั้งหมด (ภาษา / เสียง 4 แชนเนล / กราฟิก / จอภาพ / กล้อง / HUD) และบันทึกอัตโนมัติ
/// </summary>
public sealed class LobbyOptionsPanelUI : MonoBehaviour
{
    public enum SettingsTab
    {
        General = 0,
        Graphics = 1,
        Gameplay = 2
    }

    private enum SettingsCategory
    {
        Language = 0,
        Audio = 1,
        GraphicsQuality = 2,
        DisplayOverlay = 3,
        CameraControls = 4,
        CombatHud = 5
    }

    private static readonly Color IvoryBright = new Color(0.96f, 0.94f, 0.89f, 1f);
    private static readonly Color InkDark = new Color(0.11f, 0.09f, 0.07f, 1f);
    private static readonly Color GoldBright = new Color(0.98f, 0.86f, 0.48f, 1f);
    private static readonly Color GoldAntique = new Color(0.78f, 0.64f, 0.36f, 1f);
    private static readonly Color MutedIvory = new Color(0.76f, 0.72f, 0.64f, 0.88f);
    private static readonly Color SoftSubtle = new Color(0.64f, 0.59f, 0.50f, 0.76f);
    private static readonly Color EmeraldGlow = new Color(0.46f, 0.90f, 0.66f, 1f);

    private struct TopTabUI
    {
        public Text label;
        public GameObject activeDecor;
    }

    private struct RailCategoryUI
    {
        public Image brushBg;
        public Image idleBg;
        public Image icon;
        public Text label;
    }

    private Action _onClose;
    private Font _font;
    private bool _built;
    private bool _suppressSliderEvents;
    private float _preMuteMasterVolume = 0.85f;
    private SettingsCategory _activeCategory = SettingsCategory.Language;

    // Top Header
    private readonly TopTabUI[] _topTabs = new TopTabUI[3];
    private Text _topResBadge;
    private Text _topFpsBadge;
    private Text _topLangPillLabel;

    // Left Category Rail (6 enlarged brush-stroke rows)
    private Text _railCaptionText;
    private readonly RailCategoryUI[] _railRows = new RailCategoryUI[6];

    // Right Stage Header (Heraldic Crest + Big Title + Subtitle)
    private Image _stageCrestIcon;
    private Text _stageTitleText;
    private Text _stageSubtitleText;

    // 6 Sub-Category Content Containers (Keybinds merged into CameraControls)
    private readonly GameObject[] _catPages = new GameObject[6];

    // Footer
    private Text _feedbackText;
    private Text _backPromptText;
    private Text _autoSavedText;

    // Category 0: Language
    private Button _btnLangEn;
    private Button _btnLangTh;
    private Text _langNoteText;

    // Category 1: Audio Mixer
    private Text _masterLbl;
    private Text _sfxLbl;
    private Text _uiLbl;
    private Text _bgmLbl;
    private Slider _masterSlider;
    private Slider _sfxSlider;
    private Slider _uiSlider;
    private Slider _bgmSlider;
    private Text _masterPct;
    private Text _sfxPct;
    private Text _uiPct;
    private Text _bgmPct;
    private Text _muteBtnText;
    private Text _resetAudioBtnText;
    private Text _audioNoteText;

    // Category 2: Graphics Quality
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

    // Category 3: Display & FPS
    private Text _dispModeLblText;
    private Button _btnDispFullscreen;
    private Text _btnDispFullText;
    private Button _btnDispBorderless;
    private Text _btnDispBorderlessText;
    private Button _btnDispWindowed;
    private Text _btnDispWindowedText;
    private Text _resLblText;
    private Button _btnRes4K;
    private Button _btnRes1440;
    private Button _btnRes1080;
    private Button _btnRes900;
    private Button _btnRes768;
    private Button _btnRes720;
    private Text _syncOverlayLblText;
    private Button _btnVSync;
    private Text _btnVSyncLabel;
    private Button _btnToggleFps;
    private Text _btnToggleFpsLabel;
    private Text _dispNoteText;

    // Category 4: Camera & Controls
    private Text _mouseSensTitle;
    private Text _fovTitle;
    private Text _shakeTitle;
    private Slider _mouseSensSlider;
    private Slider _fovSlider;
    private Slider _shakeSlider;
    private Text _mouseSensLabel;
    private Text _fovLabel;
    private Text _shakeLabel;
    private Button _btnInvertY;
    private Text _btnInvertYLabel;
    private Button _btnHoldRmb;
    private Text _btnHoldRmbLabel;
    private Text _resetCamBtnText;

    // Category 5: Combat & HUD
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
    private Button _btnNetworkPing;
    private Text _btnNetworkPingLabel;
    private Button _btnQuestTracker;
    private Text _btnQuestTrackerLabel;
    private Button _btnUltimateCutscene;
    private Text _btnUltimateCutsceneLabel;
    private Text _hudScaleTitle;
    private Slider _hudScaleSlider;
    private Text _hudScaleValueLabel;
    private Text _replayTutBtnText;
    private Text _hudTipText;

    // Category 6: Keybinds (B6)
    private readonly Button[] _keybindBtns = new Button[GameUserSettings.KeyActionCount];
    private readonly Text[] _keybindKeyLabels = new Text[GameUserSettings.KeyActionCount];
    private readonly Text[] _keybindActionLabels = new Text[GameUserSettings.KeyActionCount];
    private Text _resetKeybindsBtnText;
    private Text _keybindsTipText;
    private int _rebindingActionIndex = -1;

    // โหมดเปิดใช้งานเต็มจอจากภายในเกม (Unified Settings ทั้งในเกมและนอกเกม!)
    private static LobbyOptionsPanelUI _inGameOverlayInstance;
    private bool _isInGameModal;
    private bool _pushedInGameBlocker;
    private const string InGameBlockerName = "UnifiedFullScreenSettings";

    public static bool IsInGameOverlayOpen => _inGameOverlayInstance != null && _inGameOverlayInstance.gameObject.activeSelf;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStaticOverlay()
    {
        _inGameOverlayInstance = null;
    }

    /// <summary>เปิดหน้าตั้งค่า Astrolabe เต็มจอชุดเดียวกับหน้า Lobby จากภายในเกม</summary>
    public static LobbyOptionsPanelUI OpenFullScreenInGame(Action onClosed = null, SettingsTab initialTab = SettingsTab.General)
    {
        if (_inGameOverlayInstance == null)
        {
            var hostGo = new GameObject("[UnifiedInGameOptionsUI]");
            UITheme.ConfigureCanvas(hostGo, UISortOrder.PerformanceSettings + 2, addRaycaster: true);
            var panelGo = new GameObject("UnifiedOptionsPanel", typeof(RectTransform));
            panelGo.transform.SetParent(hostGo.transform, false);
            var rt = (RectTransform)panelGo.transform;
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
            _inGameOverlayInstance = panelGo.AddComponent<LobbyOptionsPanelUI>();
            _inGameOverlayInstance._isInGameModal = true;
        }

        var inst = _inGameOverlayInstance;
        inst.Initialize(() =>
        {
            inst.CloseInGameModal();
            onClosed?.Invoke();
        });

        if (!inst._pushedInGameBlocker)
        {
            GameplayInput.PushBlocker(InGameBlockerName);
            inst._pushedInGameBlocker = true;
        }

        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
        inst.transform.parent.gameObject.SetActive(true);
        inst.gameObject.SetActive(true);
        inst.RefreshOnOpen();
        inst.SelectTab(initialTab, silent: true);
        GameAudioManager.Play(GameSfxCue.UiOpen);
        return inst;
    }

    public static void CloseFullScreenInGameIfOpen()
    {
        if (_inGameOverlayInstance != null && _inGameOverlayInstance.gameObject.activeSelf)
        {
            _inGameOverlayInstance.CloseInGameModal();
            GameAudioManager.Play(GameSfxCue.UiClose);
        }
    }

    private void CloseInGameModal()
    {
        if (_pushedInGameBlocker)
        {
            GameplayInput.PopBlocker(InGameBlockerName);
            _pushedInGameBlocker = false;
        }
        gameObject.SetActive(false);
        if (transform.parent != null)
            transform.parent.gameObject.SetActive(false);
    }

    // Procedural Sprites & Ambient Motion (ชุดเดียวกับหน้า Character Select 3D)
    private const int FloatingMoteCount = 14;

    private struct FloatingMote
    {
        public RectTransform rect;
        public Image img;
        public float baseX;
        public float y;
        public float speed;
        public float phase;
        public float swayAmp;
        public float maxAlpha;
    }

    private readonly List<Texture2D> _genTextures = new List<Texture2D>();
    private readonly List<Sprite> _genSprites = new List<Sprite>();
    private Sprite _smokyBackdropSprite;
    private Sprite _astrolabeSprite;
    private Sprite _brushActiveSprite;
    private Sprite _circleMaskSprite;
    private Sprite _warmCandleGlowSprite;
    private RectTransform _bgAstrolabeRect;
    private RectTransform _bgWheelRect;
    private RectTransform _bgCompassRect;
    private readonly FloatingMote[] _motes = new FloatingMote[FloatingMoteCount];

    public void Initialize(Action onClose)
    {
        _onClose = onClose;
        if (_built) return;
        _built = true;

        GameLocalization.EnsureLoaded();
        GameUserSettings.EnsureLoaded();
        GameAudioManager.EnsureExists();
        _font = UITheme.GetFont();

        BuildProceduralSprites();
        PrepareRootContainer();
        BuildReferenceLayout();

        GameLocalization.LanguageChanged += OnAnySettingChanged;
        GameAudioManager.VolumeChanged += OnAudioVolumeChanged;
        MultiplayerPerformanceManager.SettingsChanged += OnAnySettingChanged;
        GameUserSettings.SettingsChanged += OnAnySettingChanged;

        ApplyLocalizedLabels();
        SelectCategory(SettingsCategory.Language, silent: true);
        RefreshAllVisuals();
    }

    private void OnEnable()
    {
        if (!_built) return;
        RefreshOnOpen();
    }

    private void OnDestroy()
    {
        if (_pushedInGameBlocker)
        {
            GameplayInput.PopBlocker(InGameBlockerName);
            _pushedInGameBlocker = false;
        }
        if (_inGameOverlayInstance == this) _inGameOverlayInstance = null;

        GameLocalization.LanguageChanged -= OnAnySettingChanged;
        GameAudioManager.VolumeChanged -= OnAudioVolumeChanged;
        MultiplayerPerformanceManager.SettingsChanged -= OnAnySettingChanged;
        GameUserSettings.SettingsChanged -= OnAnySettingChanged;

        for (int i = 0; i < _genSprites.Count; i++)
            if (_genSprites[i] != null) Destroy(_genSprites[i]);
        _genSprites.Clear();
        for (int i = 0; i < _genTextures.Count; i++)
            if (_genTextures[i] != null) Destroy(_genTextures[i]);
        _genTextures.Clear();
    }

    private void Update()
    {
        float dt = Time.unscaledDeltaTime;
        float now = Time.unscaledTime;

        // หมุนวงแหวนเวท 3 ชั้นสวนทางกันเหมือนหน้าเลือกตัวละคร 3D
        if (_bgAstrolabeRect != null) _bgAstrolabeRect.Rotate(0f, 0f, -2.0f * dt);
        if (_bgWheelRect != null) _bgWheelRect.Rotate(0f, 0f, 3.2f * dt);
        if (_bgCompassRect != null) _bgCompassRect.Rotate(0f, 0f, -1.4f * dt);

        // ละอองทองลอยขึ้นช้าๆ (Zero-GC)
        for (int i = 0; i < _motes.Length; i++)
        {
            if (_motes[i].rect == null || _motes[i].img == null) continue;
            float y = _motes[i].y + _motes[i].speed * dt;
            if (y > 420f) y = -420f;
            _motes[i].y = y;

            float x = _motes[i].baseX + Mathf.Sin(now * 0.85f + _motes[i].phase) * _motes[i].swayAmp;
            _motes[i].rect.anchoredPosition = new Vector2(x, y);

            float norm = Mathf.InverseLerp(-420f, 420f, y);
            float fade = Mathf.Sin(norm * Mathf.PI);
            float shimmer = 0.72f + 0.28f * Mathf.Sin(now * 2.1f + _motes[i].phase * 1.7f);
            Color mc = _motes[i].img.color;
            mc.a = _motes[i].maxAlpha * fade * shimmer;
            _motes[i].img.color = mc;
        }

        var kb = Keyboard.current;
        if (kb != null && _rebindingActionIndex >= 0)
        {
            if (kb.escapeKey.wasPressedThisFrame)
            {
                if (_isInGameModal) GameplayInput.MarkEscapeConsumed();
                _rebindingActionIndex = -1;
                RefreshKeybindVisuals();
                SetFeedback(GameLocalization.T("Keybind change cancelled.", "ยกเลิกการเปลี่ยนปุ่มแล้ว"), MutedIvory);
                return;
            }

            var allKeys = kb.allKeys;
            for (int i = 0; i < allKeys.Count; i++)
            {
                var kCtrl = allKeys[i];
                if (kCtrl == null || !kCtrl.wasPressedThisFrame) continue;

                Key pressed = kCtrl.keyCode;
                GameKeyAction targetAction = (GameKeyAction)_rebindingActionIndex;
                if (!GameUserSettings.IsAllowedRebindKey(pressed))
                {
                    SetFeedback(GameLocalization.T(
                        "That key is reserved for core movement/menus. Choose another key.",
                        "ปุ่มนี้สงวนไว้สำหรับระบบหลัก กรุณาเลือกปุ่มอื่น"), GoldBright);
                    return;
                }

                if (GameUserSettings.SetKey(targetAction, pressed, out GameKeyAction swappedWith))
                {
                    PlayUiClick();
                    _rebindingActionIndex = -1;
                    RefreshKeybindVisuals();
                    string keyName = GameUserSettings.FormatKeyName(pressed);
                    if (swappedWith != targetAction)
                    {
                        SetFeedback(GameLocalization.Tf(
                            "Bound [{0}] (swapped with {1}).",
                            "ตั้งปุ่ม [{0}] แล้ว (สลับกับ {1} อัตโนมัติ)",
                            keyName, GetKeyActionName(swappedWith)), EmeraldGlow);
                    }
                    else
                    {
                        SetFeedback(GameLocalization.Tf(
                            "Bound {0} to [{1}].",
                            "ตั้งปุ่ม {0} เป็น [{1}] เรียบร้อย",
                            GetKeyActionName(targetAction), keyName), EmeraldGlow);
                    }
                }
                return;
            }
            return;
        }

        if (kb != null && kb.escapeKey.wasPressedThisFrame && !GrimoireConfirmModalUI.IsAnyOpen)
        {
            if (_isInGameModal) GameplayInput.MarkEscapeConsumed();
            PlayUiClick();
            _onClose?.Invoke();
        }
    }

    public void RefreshOnOpen()
    {
        if (!_built) return;
        _rebindingActionIndex = -1;
        GameLocalization.EnsureLoaded();
        GameUserSettings.EnsureLoaded();
        ApplyLocalizedLabels();
        RefreshAllVisuals();
        SelectCategory(_activeCategory, silent: true);
        SetFeedback(
            GameLocalization.T(
                "All settings apply immediately and carry into the game.",
                "การตั้งค่าทั้งหมดมีผลทันทีและบันทึกต่อเนื่องเข้าสู่ในเกมอัตโนมัติ"),
            MutedIvory);
    }

    public void SelectTab(SettingsTab tab, bool silent = false)
    {
        SettingsCategory cat = tab switch
        {
            SettingsTab.Graphics => SettingsCategory.GraphicsQuality,
            SettingsTab.Gameplay => SettingsCategory.CameraControls,
            _ => SettingsCategory.Language
        };
        SelectCategory(cat, silent);
    }

    private void SelectCategory(SettingsCategory cat, bool silent = false)
    {
        if (!silent) PlayUiClick();
        _rebindingActionIndex = -1;
        _activeCategory = cat;

        SettingsTab activeTab = cat switch
        {
            SettingsCategory.GraphicsQuality or SettingsCategory.DisplayOverlay => SettingsTab.Graphics,
            SettingsCategory.CameraControls or SettingsCategory.CombatHud => SettingsTab.Gameplay,
            _ => SettingsTab.General
        };

        for (int t = 0; t < _topTabs.Length; t++)
        {
            bool isTabActive = t == (int)activeTab;
            if (_topTabs[t].label != null)
                _topTabs[t].label.color = isTabActive ? IvoryBright : SoftSubtle;
            if (_topTabs[t].activeDecor != null)
                _topTabs[t].activeDecor.SetActive(isTabActive);
        }

        for (int c = 0; c < _railRows.Length; c++)
        {
            bool sel = c == (int)cat;
            if (_railRows[c].brushBg != null) _railRows[c].brushBg.gameObject.SetActive(sel);
            if (_railRows[c].idleBg != null) _railRows[c].idleBg.gameObject.SetActive(!sel);
            if (_railRows[c].label != null)
            {
                _railRows[c].label.color = sel ? InkDark : MutedIvory;
                _railRows[c].label.fontStyle = sel ? FontStyle.Bold : FontStyle.Normal;
            }
            if (_railRows[c].icon != null)
                _railRows[c].icon.color = Color.white;
            if (_catPages[c] != null)
                _catPages[c].SetActive(sel);
        }

        RefreshStageHeader();
    }

    private void OnAnySettingChanged()
    {
        if (!_built) return;
        ApplyLocalizedLabels();
        RefreshAllVisuals();
    }

    private void OnAudioVolumeChanged()
    {
        if (!_built) return;
        SyncAudioSliders();
    }

    // ------------------------------------------------------------------ Layout Construction (Reference-Matched)

    private void PrepareRootContainer()
    {
        var rootRt = GetComponent<RectTransform>();
        if (rootRt != null)
        {
            rootRt.anchorMin = Vector2.zero;
            rootRt.anchorMax = Vector2.one;
            rootRt.pivot = new Vector2(0.5f, 0.5f);
            rootRt.anchoredPosition = Vector2.zero;
            rootRt.sizeDelta = Vector2.zero;
        }

        var rootImg = GetComponent<Image>();
        if (rootImg != null)
        {
            rootImg.sprite = _smokyBackdropSprite;
            rootImg.color = Color.white;
            rootImg.raycastTarget = true;
        }

        for (int i = 0; i < transform.childCount; i++)
            transform.GetChild(i).gameObject.SetActive(false);
    }

    private void BuildReferenceLayout()
    {
        var canvasRoot = new GameObject("DarkFantasySettingsRoot", typeof(RectTransform));
        canvasRoot.transform.SetParent(transform, false);
        FillWithPadding((RectTransform)canvasRoot.transform, 0f);

        // 1. ผิวหนังโบราณ Grimoire_BgLeatherTile โทนเดียวกับหน้า Character Select 3D
        Sprite leatherTile = GrimoireTheme.GetBgLeatherTileSprite();
        if (leatherTile != null)
        {
            var grain = MakeImage(canvasRoot.transform, "LeatherGrainWall", new Color(0.55f, 0.44f, 0.34f, 0.14f));
            grain.sprite = leatherTile;
            grain.type = Image.Type.Tiled;
            grain.raycastTarget = false;
            FillWithPadding(grain.rectTransform, 0f);
        }

        // 2. วงแหวนเวททองคำ 3 ชั้นหมุนสวนทางกัน (Astrolabe 840px + RadialWheel 540px + CompassRose 360px) เหมือนหน้า Character Select 100%!
        Vector2 circlePos = new Vector2(96f, -12f);

        if (_astrolabeSprite != null)
        {
            var astro = MakeImage(canvasRoot.transform, "BackdropAstrolabeOuter", new Color(0.95f, 0.80f, 0.45f, 0.28f));
            astro.sprite = _astrolabeSprite;
            astro.raycastTarget = false;
            _bgAstrolabeRect = astro.rectTransform;
            _bgAstrolabeRect.anchorMin = _bgAstrolabeRect.anchorMax = _bgAstrolabeRect.pivot = new Vector2(0.5f, 0.5f);
            _bgAstrolabeRect.anchoredPosition = circlePos;
            _bgAstrolabeRect.sizeDelta = new Vector2(840f, 840f);
        }

        Sprite wheelSp = GrimoireTheme.GetRadialWheelSprite();
        if (wheelSp != null)
        {
            var wheel = MakeImage(canvasRoot.transform, "BackdropRadialWheelMid", new Color(0.95f, 0.78f, 0.46f, 0.13f));
            wheel.sprite = wheelSp;
            wheel.preserveAspect = true;
            wheel.raycastTarget = false;
            _bgWheelRect = wheel.rectTransform;
            _bgWheelRect.anchorMin = _bgWheelRect.anchorMax = _bgWheelRect.pivot = new Vector2(0.5f, 0.5f);
            _bgWheelRect.anchoredPosition = circlePos;
            _bgWheelRect.sizeDelta = new Vector2(540f, 540f);
        }

        Sprite compassSp = GrimoireTheme.GetCompassRoseSprite();
        if (compassSp != null)
        {
            var comp = MakeImage(canvasRoot.transform, "BackdropCompassRoseInner", new Color(1.00f, 0.86f, 0.56f, 0.18f));
            comp.sprite = compassSp;
            comp.preserveAspect = true;
            comp.raycastTarget = false;
            _bgCompassRect = comp.rectTransform;
            _bgCompassRect.anchorMin = _bgCompassRect.anchorMax = _bgCompassRect.pivot = new Vector2(0.5f, 0.5f);
            _bgCompassRect.anchoredPosition = circlePos;
            _bgCompassRect.sizeDelta = new Vector2(360f, 360f);
        }

        // 2.5 แสงพื้นสีทองอุ่นๆ ด้านล่างวงแหวน + ละอองทองลอยช้าๆ
        if (_warmCandleGlowSprite != null)
        {
            var floorGlow = MakeImage(canvasRoot.transform, "FloorSpotlight", new Color(0.94f, 0.74f, 0.38f, 0.22f));
            floorGlow.sprite = _warmCandleGlowSprite;
            floorGlow.raycastTarget = false;
            var fgrt = floorGlow.rectTransform;
            fgrt.anchorMin = fgrt.anchorMax = fgrt.pivot = new Vector2(0.5f, 0.5f);
            fgrt.anchoredPosition = new Vector2(circlePos.x, -412f);
            fgrt.sizeDelta = new Vector2(520f, 118f);

            BuildFloatingDustMotes(canvasRoot.transform, circlePos.x);
        }

        // 3. เส้นคั่นแนวตั้งสีทองบางคั่นแถบซ้ายกับพื้นที่รายละเอียดฝั่งขวา (ขยายเต็มพื้นที่มากขึ้น)
        var vDiv = MakeImage(canvasRoot.transform, "RailStageDivider", new Color(0.84f, 0.70f, 0.42f, 0.22f));
        vDiv.raycastTarget = false;
        var vdrt = vDiv.rectTransform;
        vdrt.anchorMin = new Vector2(0f, 0f);
        vdrt.anchorMax = new Vector2(0f, 1f);
        vdrt.pivot = new Vector2(0.5f, 0.5f);
        vdrt.anchoredPosition = new Vector2(468f, 0f);
        vdrt.offsetMin = new Vector2(467.5f, 88f);
        vdrt.offsetMax = new Vector2(468.5f, -104f);

        BuildTopNavigationBar(canvasRoot.transform);
        BuildLeftCategoryRail(canvasRoot.transform);
        BuildRightContentStage(canvasRoot.transform);
        BuildBottomFooterBar(canvasRoot.transform);
    }

    private void BuildFloatingDustMotes(Transform parent, float centerX)
    {
        var layer = new GameObject("GoldenDustMotes", typeof(RectTransform));
        layer.transform.SetParent(parent, false);
        var lrt = (RectTransform)layer.transform;
        lrt.anchorMin = lrt.anchorMax = lrt.pivot = new Vector2(0.5f, 0.5f);
        lrt.anchoredPosition = new Vector2(centerX, 0f);
        lrt.sizeDelta = new Vector2(760f, 840f);

        for (int i = 0; i < FloatingMoteCount; i++)
        {
            float t = i / (float)FloatingMoteCount;
            float baseX = Mathf.Lerp(-320f, 320f, (i * 0.6180339f) % 1f);
            float startY = Mathf.Lerp(-410f, 410f, t);
            float sz = 5f + (i % 4) * 2.2f;

            var img = MakeImage(lrt, $"Mote_{i}", new Color(1f, 0.86f, 0.48f, 0.24f));
            img.sprite = _warmCandleGlowSprite;
            img.raycastTarget = false;
            var rt = img.rectTransform;
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = new Vector2(baseX, startY);
            rt.sizeDelta = new Vector2(sz, sz);

            _motes[i] = new FloatingMote
            {
                rect = rt,
                img = img,
                baseX = baseX,
                y = startY,
                speed = 15f + (i % 5) * 6f,
                phase = i * 1.37f,
                swayAmp = 14f + (i % 3) * 10f,
                maxAlpha = 0.22f + (i % 4) * 0.07f
            };
        }
    }

    private void BuildTopNavigationBar(Transform parent)
    {
        var bar = new GameObject("TopNavBar", typeof(RectTransform));
        bar.transform.SetParent(parent, false);
        var brt = (RectTransform)bar.transform;
        brt.anchorMin = new Vector2(0f, 1f);
        brt.anchorMax = new Vector2(1f, 1f);
        brt.pivot = new Vector2(0.5f, 1f);
        brt.anchoredPosition = Vector2.zero;
        brt.sizeDelta = new Vector2(0f, 78f);

        var barBg = bar.AddComponent<Image>();
        barBg.color = new Color(0.03f, 0.025f, 0.02f, 0.76f);
        barBg.raycastTarget = false;

        var hairline = MakeImage(brt, "TopBarHairline", new Color(0.86f, 0.76f, 0.54f, 0.24f));
        hairline.raycastTarget = false;
        var hrt = hairline.rectTransform;
        hrt.anchorMin = new Vector2(0.03f, 0f);
        hrt.anchorMax = new Vector2(0.97f, 0f);
        hrt.pivot = new Vector2(0.5f, 0f);
        hrt.sizeDelta = new Vector2(0f, 1f);

        string[] tabNames = { "GENERAL", "GRAPHICS", "GAMEPLAY" };
        float[] tabOffsets = { -204f, 0f, 204f };
        for (int i = 0; i < 3; i++)
        {
            int capturedTab = i;
            var tGo = new GameObject($"TopTab_{i}", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Button));
            tGo.transform.SetParent(brt, false);
            var trt = (RectTransform)tGo.transform;
            trt.anchorMin = trt.anchorMax = trt.pivot = new Vector2(0.5f, 0.5f);
            trt.anchoredPosition = new Vector2(tabOffsets[i], 0f);
            trt.sizeDelta = new Vector2(186f, 58f);
            tGo.GetComponent<Image>().color = new Color(0f, 0f, 0f, 0.004f);
            var btn = tGo.GetComponent<Button>();
            btn.transition = Selectable.Transition.None;
            btn.onClick.AddListener(() => SelectTab((SettingsTab)capturedTab));
            AttachHoverSfx(btn);

            var lbl = MakeLabel(trt, "Label", tabNames[i], 18, FontStyle.Bold, TextAnchor.MiddleCenter, IvoryBright, 0f, 0f, 186f, 58f);
            lbl.resizeTextForBestFit = true;
            lbl.resizeTextMinSize = 13;
            lbl.resizeTextMaxSize = 18;
            FillWithPadding(lbl.rectTransform, 6f);

            var decor = new GameObject("ActiveDecor", typeof(RectTransform));
            decor.transform.SetParent(trt, false);
            FillWithPadding((RectTransform)decor.transform, 0f);

            var underline = MakeImage(decor.transform, "Underline", IvoryBright);
            underline.raycastTarget = false;
            var urt = underline.rectTransform;
            urt.anchorMin = urt.anchorMax = urt.pivot = new Vector2(0.5f, 0f);
            urt.anchoredPosition = new Vector2(0f, -8f);
            urt.sizeDelta = new Vector2(116f, 2f);

            var diamond = MakeImage(decor.transform, "TopDiamond", GoldBright);
            diamond.sprite = HudIcons.GetSprite("diamond");
            diamond.raycastTarget = false;
            var drt = diamond.rectTransform;
            drt.anchorMin = drt.anchorMax = drt.pivot = new Vector2(0.5f, 1f);
            drt.anchoredPosition = new Vector2(0f, -2f);
            drt.sizeDelta = new Vector2(9f, 9f);

            _topTabs[i] = new TopTabUI { label = lbl, activeDecor = decor };

            if (i < 2)
            {
                var sep = MakeImage(brt, $"TabSep_{i}", new Color(0.84f, 0.76f, 0.60f, 0.22f));
                sep.raycastTarget = false;
                var srt = sep.rectTransform;
                srt.anchorMin = srt.anchorMax = srt.pivot = new Vector2(0.5f, 0.5f);
                srt.anchoredPosition = new Vector2((tabOffsets[i] + tabOffsets[i + 1]) * 0.5f, 0f);
                srt.sizeDelta = new Vector2(1f, 16f);
            }
        }

        // มุมขวาบน: แสดง Resolution • FPS Cap และปุ่มสลับภาษาด่วน (เหมือนตัวเลขมุมขวาบนในเรฟ)
        _topResBadge = MakeLabel(brt, "ResBadge", "1920×1080", 15, FontStyle.Bold, TextAnchor.MiddleRight, MutedIvory, 0f, 0f, 140f, 30f);
        var rrt = _topResBadge.rectTransform;
        rrt.anchorMin = rrt.anchorMax = rrt.pivot = new Vector2(1f, 0.5f);
        rrt.anchoredPosition = new Vector2(-334f, 0f);
        rrt.sizeDelta = new Vector2(140f, 30f);

        _topFpsBadge = MakeLabel(brt, "FpsBadge", "120 FPS", 15, FontStyle.Bold, TextAnchor.MiddleRight, GoldBright, 0f, 0f, 110f, 30f);
        var frt = _topFpsBadge.rectTransform;
        frt.anchorMin = frt.anchorMax = frt.pivot = new Vector2(1f, 0.5f);
        frt.anchoredPosition = new Vector2(-210f, 0f);
        frt.sizeDelta = new Vector2(110f, 30f);

        var langGo = new GameObject("TopLangBtn", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Button));
        langGo.transform.SetParent(brt, false);
        var lrt = (RectTransform)langGo.transform;
        lrt.anchorMin = lrt.anchorMax = lrt.pivot = new Vector2(1f, 0.5f);
        lrt.anchoredPosition = new Vector2(-42f, 0f);
        lrt.sizeDelta = new Vector2(150f, 38f);
        var lImg = langGo.GetComponent<Image>();
        lImg.color = new Color(0.11f, 0.09f, 0.075f, 0.88f);
        var lOut = langGo.AddComponent<Outline>();
        lOut.effectColor = new Color(0.78f, 0.64f, 0.36f, 0.62f);
        lOut.effectDistance = new Vector2(1f, -1f);
        var lBtn = langGo.GetComponent<Button>();
        AttachHoverSfx(lBtn);
        lBtn.onClick.AddListener(() =>
        {
            PlayUiClick();
            GameLocalization.SetLanguage(GameLocalization.IsThai ? GameLanguage.English : GameLanguage.Thai);
        });
        _topLangPillLabel = MakeLabel(lrt, "Label", "EN ⇄ ไทย", 15, FontStyle.Bold, TextAnchor.MiddleCenter, GoldBright, 0f, 0f, 150f, 38f);
        _topLangPillLabel.resizeTextForBestFit = true;
        _topLangPillLabel.resizeTextMinSize = 11;
        _topLangPillLabel.resizeTextMaxSize = 15;
        FillWithPadding(_topLangPillLabel.rectTransform, 4f);
    }

    private void BuildLeftCategoryRail(Transform parent)
    {
        var rail = new GameObject("LeftCategoryRail", typeof(RectTransform));
        rail.transform.SetParent(parent, false);
        var rrt = (RectTransform)rail.transform;
        rrt.anchorMin = rrt.anchorMax = rrt.pivot = new Vector2(0f, 1f);
        rrt.anchoredPosition = new Vector2(56f, -116f);
        rrt.sizeDelta = new Vector2(384f, 620f);

        _railCaptionText = MakeLabel(rrt, "RailCaption", "▸  SETTINGS", 15, FontStyle.Bold, TextAnchor.MiddleLeft, SoftSubtle, 12f, 0f, 360f, 28f);

        string[] iconNames = { "Icon_Scroll", "Icon_Lantern", "Icon_Crystal", "Icon_TreasureMap", "Icon_Quiver", "Icon_RoyalShield" };
        for (int i = 0; i < 6; i++)
        {
            int capturedCat = i;
            float y = 44f + i * 78f;

            var rowGo = new GameObject($"RailRow_{i}", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Button));
            rowGo.transform.SetParent(rrt, false);
            Place((RectTransform)rowGo.transform, 0f, y, 368f, 62f);
            rowGo.GetComponent<Image>().color = new Color(0f, 0f, 0f, 0.004f);
            var btn = rowGo.GetComponent<Button>();
            btn.transition = Selectable.Transition.None;
            btn.onClick.AddListener(() => SelectCategory((SettingsCategory)capturedCat));
            AttachHoverSfx(btn);

            var idleBg = MakeImage(rowGo.transform, "IdleBg", new Color(0.06f, 0.05f, 0.042f, 0.48f));
            idleBg.raycastTarget = false;
            FillWithPadding(idleBg.rectTransform, 2f);

            var brushBg = MakeImage(rowGo.transform, "BrushActiveBg", Color.white);
            brushBg.sprite = _brushActiveSprite;
            brushBg.raycastTarget = false;
            var brt = brushBg.rectTransform;
            brt.anchorMin = Vector2.zero;
            brt.anchorMax = Vector2.one;
            brt.offsetMin = new Vector2(-10f, -4f);
            brt.offsetMax = new Vector2(20f, 4f);
            brushBg.gameObject.SetActive(false);

            // เหรียญสีเข้มล้อมรอบไอคอน เพื่อไม่ให้ไอคอนสีเข้มกลายเป็นก้อนดำเมื่ออยู่บนแถบสีงาช้าง
            var badgeBg = MakeImage(rowGo.transform, "IconBadge", new Color(0.08f, 0.065f, 0.052f, 0.94f));
            badgeBg.sprite = _circleMaskSprite;
            badgeBg.raycastTarget = false;
            Place(badgeBg.rectTransform, 14f, 10f, 42f, 42f);
            var bRim = badgeBg.gameObject.AddComponent<Outline>();
            bRim.effectColor = new Color(0.84f, 0.68f, 0.36f, 0.72f);
            bRim.effectDistance = new Vector2(1.2f, -1.2f);

            var icImg = MakeImage(badgeBg.transform, "Icon", Color.white);
            Sprite sp = GrimoireTheme.GetRpgIcon(iconNames[i]);
            icImg.sprite = sp != null ? sp : HudIcons.GetSprite("diamond");
            icImg.preserveAspect = true;
            icImg.raycastTarget = false;
            FillWithPadding(icImg.rectTransform, 6f);

            var lbl = MakeLabel(rowGo.transform, "Label", "", 18, FontStyle.Normal, TextAnchor.MiddleLeft, MutedIvory, 68f, 4f, 286f, 54f);
            lbl.resizeTextForBestFit = true;
            lbl.resizeTextMinSize = 13;
            lbl.resizeTextMaxSize = 18;

            _railRows[i] = new RailCategoryUI
            {
                brushBg = brushBg,
                idleBg = idleBg,
                icon = icImg,
                label = lbl
            };
        }
    }

    private void BuildRightContentStage(Transform parent)
    {
        var stage = new GameObject("RightContentStage", typeof(RectTransform));
        stage.transform.SetParent(parent, false);
        var srt = (RectTransform)stage.transform;
        srt.anchorMin = srt.anchorMax = srt.pivot = new Vector2(0f, 1f);
        srt.anchoredPosition = new Vector2(512f, -108f);
        srt.sizeDelta = new Vector2(1320f, 840f);

        var crestHolder = new GameObject("StageCrest", typeof(RectTransform));
        crestHolder.transform.SetParent(srt, false);
        Place((RectTransform)crestHolder.transform, 0f, 0f, 86f, 100f);

        var maskCircleGo = new GameObject("CrestMask", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Mask));
        maskCircleGo.transform.SetParent(crestHolder.transform, false);
        var mcImg = maskCircleGo.GetComponent<Image>();
        mcImg.sprite = _circleMaskSprite;
        mcImg.color = new Color(0.09f, 0.075f, 0.06f, 0.96f);
        mcImg.raycastTarget = false;
        maskCircleGo.GetComponent<Mask>().showMaskGraphic = true;
        var mcRt = (RectTransform)maskCircleGo.transform;
        mcRt.anchorMin = mcRt.anchorMax = mcRt.pivot = new Vector2(0.5f, 0.5f);
        mcRt.anchoredPosition = new Vector2(0f, 10f);
        mcRt.sizeDelta = new Vector2(62f, 62f);

        _stageCrestIcon = MakeImage(mcRt, "CrestIcon", Color.white);
        _stageCrestIcon.preserveAspect = true;
        _stageCrestIcon.raycastTarget = false;
        var ciRt = _stageCrestIcon.rectTransform;
        ciRt.anchorMin = ciRt.anchorMax = ciRt.pivot = new Vector2(0.5f, 0.5f);
        ciRt.anchoredPosition = Vector2.zero;
        ciRt.sizeDelta = new Vector2(40f, 40f);

        Sprite avatarRing = GrimoireTheme.GetAvatarRingSprite();
        if (avatarRing != null)
        {
            var ringImg = MakeImage(crestHolder.transform, "AvatarRing", Color.white);
            ringImg.sprite = avatarRing;
            ringImg.preserveAspect = true;
            ringImg.raycastTarget = false;
            FillWithPadding(ringImg.rectTransform, 0f);
        }

        _stageTitleText = MakeLabel(srt, "StageTitle", "LANGUAGE", 30, FontStyle.Bold, TextAnchor.MiddleLeft, IvoryBright, 108f, 4f, 1180f, 42f);
        _stageTitleText.resizeTextForBestFit = true;
        _stageTitleText.resizeTextMinSize = 22;
        _stageTitleText.resizeTextMaxSize = 30;
        UITheme.AddOutline(_stageTitleText.gameObject);

        _stageSubtitleText = MakeLabel(srt, "StageSubtitle", "", 16, FontStyle.Normal, TextAnchor.UpperLeft, MutedIvory, 108f, 50f, 1180f, 52f);
        _stageSubtitleText.lineSpacing = 1.20f;

        var sep = MakeImage(srt, "StageDivider", new Color(0.84f, 0.72f, 0.46f, 0.30f));
        sep.raycastTarget = false;
        Place(sep.rectTransform, 0f, 114f, 1280f, 2f);

        // พื้นที่เนื้อหาขนาดใหญ่ (6 หมวดหลัก พร้อม ScrollBar สำหรับ Camera + Keybinds)
        var contentHost = new GameObject("CategoryPagesHost", typeof(RectTransform));
        contentHost.transform.SetParent(srt, false);
        Place((RectTransform)contentHost.transform, 0f, 136f, 1290f, 700f);

        BuildCategoryLanguage(contentHost.transform);
        BuildCategoryAudio(contentHost.transform);
        BuildCategoryGraphics(contentHost.transform);
        BuildCategoryDisplay(contentHost.transform);
        BuildCategoryCameraAndKeybinds(contentHost.transform);
        BuildCategoryCombatHud(contentHost.transform);
    }

    private void BuildCategoryLanguage(Transform parent)
    {
        var page = CreatePageRoot(parent, "Cat_Language", 0);

        _btnLangEn = MakeDarkOptionButton(page.transform, "BtnLangEn", "ENGLISH  (EN)", 0f, 10f, 560f, 66f, () =>
        {
            PlayUiClick();
            GameLocalization.SetLanguage(GameLanguage.English);
            SetFeedback("Language switched to English.", EmeraldGlow);
        }, out Text enTxt);
        enTxt.fontSize = 18;

        _btnLangTh = MakeDarkOptionButton(page.transform, "BtnLangTh", "ภาษาไทย  (TH)", 600f, 10f, 560f, 66f, () =>
        {
            PlayUiClick();
            GameLocalization.SetLanguage(GameLanguage.Thai);
            SetFeedback("เปลี่ยนภาษาของเกมเป็นภาษาไทยเรียบร้อยแล้ว", EmeraldGlow);
        }, out Text thTxt);
        thTxt.fontSize = 18;

        _langNoteText = MakeLabel(page.transform, "LangNote", "", 15, FontStyle.Italic, TextAnchor.UpperLeft, SoftSubtle, 4f, 98f, 1160f, 60f);
    }

    private void BuildCategoryAudio(Transform parent)
    {
        var page = CreatePageRoot(parent, "Cat_Audio", 1);

        BuildDarkSliderRow(page.transform, "Master", 8f, 0f, 1f, v =>
        {
            if (_suppressSliderEvents) return;
            GameAudioManager.SetMasterVolume(v);
            UpdateVolumeLabels();
        }, out _masterLbl, out _masterSlider, out _masterPct);

        BuildDarkSliderRow(page.transform, "SFX", 82f, 0f, 1f, v =>
        {
            if (_suppressSliderEvents) return;
            GameAudioManager.SetSfxVolume(v);
            UpdateVolumeLabels();
        }, out _sfxLbl, out _sfxSlider, out _sfxPct);

        BuildDarkSliderRow(page.transform, "UI", 156f, 0f, 1f, v =>
        {
            if (_suppressSliderEvents) return;
            GameAudioManager.SetUiVolume(v);
            UpdateVolumeLabels();
        }, out _uiLbl, out _uiSlider, out _uiPct);

        BuildDarkSliderRow(page.transform, "BGM", 230f, 0f, 1f, v =>
        {
            if (_suppressSliderEvents) return;
            GameAudioManager.SetBgmVolume(v);
            UpdateVolumeLabels();
        }, out _bgmLbl, out _bgmSlider, out _bgmPct);

        MakeDarkActionButton(page.transform, "BtnMuteAll", "Mute All", 0f, 326f, 270f, 54f, OnToggleMuteAll, out _muteBtnText);
        MakeDarkActionButton(page.transform, "BtnResetAudio", "Reset Audio", 296f, 326f, 270f, 54f, () =>
        {
            PlayUiClick();
            GameAudioManager.SetMasterVolume(GameAudioManager.DefaultMasterVolume);
            GameAudioManager.SetSfxVolume(GameAudioManager.DefaultSfxVolume);
            GameAudioManager.SetUiVolume(GameAudioManager.DefaultUiVolume);
            GameAudioManager.SetBgmVolume(GameAudioManager.DefaultBgmVolume);
            SyncAudioSliders();
            SetFeedback(GameLocalization.T("Audio volumes restored to default.", "คืนค่าระดับเสียงทั้งหมดเป็นค่าเริ่มต้นแล้ว"), EmeraldGlow);
        }, out _resetAudioBtnText);

        _audioNoteText = MakeLabel(page.transform, "AudioNote", "", 15, FontStyle.Italic, TextAnchor.UpperLeft, SoftSubtle, 4f, 404f, 1160f, 56f);
    }

    private void BuildCategoryGraphics(Transform parent)
    {
        var page = CreatePageRoot(parent, "Cat_Graphics", 2);

        _qualityLblText = MakeLabel(page.transform, "QualityLbl", "GRAPHICS QUALITY PRESET", 15, FontStyle.Bold, TextAnchor.MiddleLeft, GoldAntique, 0f, 0f, 700f, 30f);

        _btnLow = MakeDarkOptionButton(page.transform, "BtnLow", "LOW", 0f, 40f, 376f, 60f, () =>
        {
            PlayUiClick();
            MultiplayerPerformanceManager.SetQualityPreset(PerformanceQualityPreset.Low);
            SetFeedback(GameLocalization.T("Graphics quality set to Low (Max FPS).", "ตั้งค่ากราฟิกระดับต่ำเพื่อเฟรมเรตสูงสุด"), EmeraldGlow);
        }, out _btnLowText);

        _btnMed = MakeDarkOptionButton(page.transform, "BtnMed", "MEDIUM", 404f, 40f, 376f, 60f, () =>
        {
            PlayUiClick();
            MultiplayerPerformanceManager.SetQualityPreset(PerformanceQualityPreset.Medium);
            SetFeedback(GameLocalization.T("Graphics quality set to Medium (Balanced).", "ตั้งค่ากราฟิกระดับปานกลาง (สมดุล)"), EmeraldGlow);
        }, out _btnMedText);

        _btnHigh = MakeDarkOptionButton(page.transform, "BtnHigh", "HIGH", 808f, 40f, 376f, 60f, () =>
        {
            PlayUiClick();
            MultiplayerPerformanceManager.SetQualityPreset(PerformanceQualityPreset.High);
            SetFeedback(GameLocalization.T("Graphics quality set to High Fidelity.", "ตั้งค่ากราฟิกระดับสูงเรียบร้อยแล้ว"), EmeraldGlow);
        }, out _btnHighText);

        _presetDetailText = MakeLabel(page.transform, "PresetDetail", "", 15, FontStyle.Italic, TextAnchor.UpperLeft, MutedIvory, 2f, 116f, 1180f, 44f);

        _fpsCapLblText = MakeLabel(page.transform, "FpsCapLbl", "FRAME RATE CAP", 15, FontStyle.Bold, TextAnchor.MiddleLeft, GoldAntique, 0f, 184f, 700f, 30f);

        _btnFps60 = MakeDarkOptionButton(page.transform, "BtnFps60", "60 FPS", 0f, 224f, 376f, 60f, () =>
        {
            PlayUiClick();
            MultiplayerPerformanceManager.SetTargetFps(60);
            SetFeedback(GameLocalization.T("Frame rate capped at 60 FPS.", "จำกัดเฟรมเรตสูงสุดที่ 60 FPS"), EmeraldGlow);
        }, out _btnFps60Text);

        _btnFps120 = MakeDarkOptionButton(page.transform, "BtnFps120", "120 FPS", 404f, 224f, 376f, 60f, () =>
        {
            PlayUiClick();
            MultiplayerPerformanceManager.SetTargetFps(120);
            SetFeedback(GameLocalization.T("Frame rate capped at 120 FPS.", "จำกัดเฟรมเรตสูงสุดที่ 120 FPS"), EmeraldGlow);
        }, out _btnFps120Text);

        _btnFpsUnlim = MakeDarkOptionButton(page.transform, "BtnFpsUnlim", "UNLIMITED", 808f, 224f, 376f, 60f, () =>
        {
            PlayUiClick();
            MultiplayerPerformanceManager.SetTargetFps(0);
            SetFeedback(GameLocalization.T("Frame rate unlocked (Unlimited).", "ปลดล็อกเฟรมเรตไม่จำกัดแล้ว"), EmeraldGlow);
        }, out _btnFpsUnlimText);
    }

    private void BuildCategoryDisplay(Transform parent)
    {
        var page = CreatePageRoot(parent, "Cat_Display", 3);

        _dispModeLblText = MakeLabel(page.transform, "DispModeLbl", "DISPLAY MODE", 15, FontStyle.Bold, TextAnchor.MiddleLeft, GoldAntique, 0f, 0f, 700f, 30f);

        _btnDispFullscreen = MakeDarkOptionButton(page.transform, "BtnDispFull", "FULLSCREEN", 0f, 40f, 376f, 60f, () =>
        {
            PlayUiClick();
            GameUserSettings.SetDisplayMode(FullScreenMode.ExclusiveFullScreen);
            SetFeedback(GameLocalization.T("Display mode set to Exclusive Fullscreen.", "สลับหน้าจอเป็นโหมดเต็มจอแล้ว"), EmeraldGlow);
        }, out _btnDispFullText);

        _btnDispBorderless = MakeDarkOptionButton(page.transform, "BtnDispBorderless", "BORDERLESS", 404f, 40f, 376f, 60f, () =>
        {
            PlayUiClick();
            GameUserSettings.SetDisplayMode(FullScreenMode.FullScreenWindow);
            SetFeedback(GameLocalization.T("Display mode set to Borderless Window.", "สลับหน้าจอเป็นโหมดเต็มจอไร้ขอบแล้ว"), EmeraldGlow);
        }, out _btnDispBorderlessText);

        _btnDispWindowed = MakeDarkOptionButton(page.transform, "BtnDispWindowed", "WINDOWED", 808f, 40f, 376f, 60f, () =>
        {
            PlayUiClick();
            GameUserSettings.SetDisplayMode(FullScreenMode.Windowed);
            SetFeedback(GameLocalization.T("Display mode set to Windowed.", "สลับหน้าจอเป็นโหมดหน้าต่างแล้ว"), EmeraldGlow);
        }, out _btnDispWindowedText);

        _resLblText = MakeLabel(page.transform, "ResLbl", "RESOLUTION (720p – 4K)", 15, FontStyle.Bold, TextAnchor.MiddleLeft, GoldAntique, 0f, 126f, 700f, 30f);

        // 6 ปุ่มความละเอียดมาตรฐานตั้งแต่ 720p ถึง 4K (แถวเดียวกะทัดรัด 184px x 6 = 1,184px)
        _btnRes4K = MakeDarkOptionButton(page.transform, "BtnRes4K", "3840×2160", 0f, 166f, 184f, 54f, () =>
        {
            PlayUiClick();
            GameUserSettings.SetResolution(3840, 2160);
            SetFeedback(GameLocalization.T("Resolution set to 3840×2160 (4K UHD).", "ตั้งความละเอียดหน้าจอเป็น 3840×2160 (4K) แล้ว"), EmeraldGlow);
        }, out _);

        _btnRes1440 = MakeDarkOptionButton(page.transform, "BtnRes1440", "2560×1440", 200f, 166f, 184f, 54f, () =>
        {
            PlayUiClick();
            GameUserSettings.SetResolution(2560, 1440);
            SetFeedback(GameLocalization.T("Resolution set to 2560×1440 (QHD).", "ตั้งความละเอียดหน้าจอเป็น 2560×1440 (2K) แล้ว"), EmeraldGlow);
        }, out _);

        _btnRes1080 = MakeDarkOptionButton(page.transform, "BtnRes1080", "1920×1080", 400f, 166f, 184f, 54f, () =>
        {
            PlayUiClick();
            GameUserSettings.SetResolution(1920, 1080);
            SetFeedback(GameLocalization.T("Resolution set to 1920×1080 (FHD).", "ตั้งความละเอียดหน้าจอเป็น 1920×1080 (Full HD) แล้ว"), EmeraldGlow);
        }, out _);

        _btnRes900 = MakeDarkOptionButton(page.transform, "BtnRes900", "1600×900", 600f, 166f, 184f, 54f, () =>
        {
            PlayUiClick();
            GameUserSettings.SetResolution(1600, 900);
            SetFeedback(GameLocalization.T("Resolution set to 1600×900.", "ตั้งความละเอียดหน้าจอเป็น 1600×900 แล้ว"), EmeraldGlow);
        }, out _);

        _btnRes768 = MakeDarkOptionButton(page.transform, "BtnRes768", "1366×768", 800f, 166f, 184f, 54f, () =>
        {
            PlayUiClick();
            GameUserSettings.SetResolution(1366, 768);
            SetFeedback(GameLocalization.T("Resolution set to 1366×768.", "ตั้งความละเอียดหน้าจอเป็น 1366×768 แล้ว"), EmeraldGlow);
        }, out _);

        _btnRes720 = MakeDarkOptionButton(page.transform, "BtnRes720", "1280×720", 1000f, 166f, 184f, 54f, () =>
        {
            PlayUiClick();
            GameUserSettings.SetResolution(1280, 720);
            SetFeedback(GameLocalization.T("Resolution set to 1280×720 (HD).", "ตั้งความละเอียดหน้าจอเป็น 1280×720 (HD) แล้ว"), EmeraldGlow);
        }, out _);

        _syncOverlayLblText = MakeLabel(page.transform, "SyncOverlayLbl", "VSYNC & IN-GAME FPS COUNTER", 15, FontStyle.Bold, TextAnchor.MiddleLeft, GoldAntique, 0f, 250f, 800f, 30f);

        _btnVSync = MakeDarkOptionButton(page.transform, "BtnVSync", "VSync: OFF", 0f, 290f, 578f, 60f, () =>
        {
            PlayUiClick();
            bool next = !GameUserSettings.VSyncEnabled;
            GameUserSettings.SetVSyncEnabled(next);
            SetFeedback(next
                ? GameLocalization.T("VSync enabled (eliminates screen tearing).", "เปิด VSync เรียบร้อยแล้ว")
                : GameLocalization.T("VSync disabled (lowest input latency).", "ปิด VSync แล้ว (ตอบสนองไวสุด)"), EmeraldGlow);
        }, out _btnVSyncLabel);

        _btnToggleFps = MakeDarkOptionButton(page.transform, "BtnToggleFps", "In-Game FPS: OFF", 606f, 290f, 578f, 60f, () =>
        {
            PlayUiClick();
            bool next = !MultiplayerPerformanceManager.ShowFpsCounter;
            MultiplayerPerformanceManager.SetShowFpsCounter(next);
            SetFeedback(next
                ? GameLocalization.T("In-game corner FPS counter enabled.", "เปิดแถบแสดงเฟรมเรตในเกมแล้ว")
                : GameLocalization.T("In-game corner FPS counter hidden.", "ซ่อนแถบแสดงเฟรมเรตในเกมแล้ว"), MutedIvory);
        }, out _btnToggleFpsLabel);

        _dispNoteText = MakeLabel(page.transform, "DispNote", "", 15, FontStyle.Italic, TextAnchor.UpperLeft, SoftSubtle, 2f, 372f, 1180f, 56f);
    }

    private void BuildCategoryCameraAndKeybinds(Transform parent)
    {
        var page = CreatePageRoot(parent, "Cat_Camera", 4);

        var scrollGo = new GameObject("CamScroll", typeof(RectTransform), typeof(ScrollRect), typeof(RectMask2D));
        scrollGo.transform.SetParent(page.transform, false);
        FillWithPadding((RectTransform)scrollGo.transform, 0f);

        var content = new GameObject("ScrollContent", typeof(RectTransform));
        content.transform.SetParent(scrollGo.transform, false);
        var crt = (RectTransform)content.transform;
        crt.anchorMin = new Vector2(0f, 1f);
        crt.anchorMax = new Vector2(1f, 1f);
        crt.pivot = new Vector2(0.5f, 1f);
        crt.anchoredPosition = Vector2.zero;
        crt.sizeDelta = new Vector2(0f, 830f);

        var sr = scrollGo.GetComponent<ScrollRect>();
        sr.viewport = (RectTransform)scrollGo.transform;
        sr.content = crt;
        sr.horizontal = false;
        sr.vertical = true;
        sr.scrollSensitivity = 40f;

        BuildDarkSliderRow(crt, "MouseSens", 6f, 0.35f, 2.50f, v =>
        {
            if (_suppressSliderEvents) return;
            GameUserSettings.SetMouseSensitivityMultiplier(v);
            UpdateGameplayLabels();
        }, out _mouseSensTitle, out _mouseSensSlider, out _mouseSensLabel);

        BuildDarkSliderRow(crt, "CameraFov", 74f, 55f, 80f, v =>
        {
            if (_suppressSliderEvents) return;
            GameUserSettings.SetCameraFov(v);
            UpdateGameplayLabels();
        }, out _fovTitle, out _fovSlider, out _fovLabel);

        BuildDarkSliderRow(crt, "CameraShake", 142f, 0f, 1f, v =>
        {
            if (_suppressSliderEvents) return;
            GameUserSettings.SetCameraShakeStrength(v);
            UpdateGameplayLabels();
        }, out _shakeTitle, out _shakeSlider, out _shakeLabel);

        _btnInvertY = MakeDarkOptionButton(crt, "BtnInvertY", "Invert Y: OFF", 0f, 218f, 578f, 56f, () =>
        {
            PlayUiClick();
            bool next = !GameUserSettings.InvertCameraY;
            GameUserSettings.SetInvertCameraY(next);
            SetFeedback(next
                ? GameLocalization.T("Camera Y-Axis inverted.", "กลับทิศแกนตั้งกล้องแล้ว")
                : GameLocalization.T("Camera Y-Axis normal.", "ตั้งแกนตั้งกล้องเป็นปกติแล้ว"), EmeraldGlow);
        }, out _btnInvertYLabel);

        _btnHoldRmb = MakeDarkOptionButton(crt, "BtnHoldRmb", "Hold RMB: OFF", 606f, 218f, 578f, 56f, () =>
        {
            PlayUiClick();
            bool next = !GameUserSettings.HoldRightMouseToLook;
            GameUserSettings.SetHoldRightMouseToLook(next);
            SetFeedback(next
                ? GameLocalization.T("Camera rotates while holding Right Mouse.", "หมุนกล้องเฉพาะตอนกดคลิกขวาค้าง")
                : GameLocalization.T("Free-look camera enabled.", "หมุนกล้องอิสระด้วยเมาส์แล้ว"), EmeraldGlow);
        }, out _btnHoldRmbLabel);

        MakeDarkActionButton(crt, "BtnResetCam", "Reset Defaults", 0f, 288f, 280f, 50f, () =>
        {
            PlayUiClick();
            GameUserSettings.ResetCameraAndGameplayDefaults();
            SetFeedback(GameLocalization.T("Camera & HUD settings reset to defaults.", "คืนค่ากล้องและการแสดงผลเป็นค่าเริ่มต้นแล้ว"), EmeraldGlow);
        }, out _resetCamBtnText);

        // ---- KEYBIND REMAPPING รวมอยู่ในหน้าเดียวกันตามผู้ใช้ร้องขอ ----
        var kbSep = MakeImage(crt, "KeybindDivider", new Color(0.84f, 0.72f, 0.46f, 0.24f));
        kbSep.raycastTarget = false;
        Place(kbSep.rectTransform, 0f, 356f, 1220f, 1.5f);

        var kbHeader = MakeLabel(crt, "KeybindHeader",
            GameLocalization.T("KEYBIND REMAPPING  (Click any keycap to rebind)", "ตั้งค่าปุ่มควบคุม  (คลิกช่องปุ่มเพื่อเปลี่ยนคีย์ลัด)"),
            16, FontStyle.Bold, TextAnchor.MiddleLeft, GoldBright, 0f, 368f, 900f, 30f);

        for (int i = 0; i < GameUserSettings.KeyActionCount; i++)
        {
            int capturedIdx = i;
            int col = i % 2;
            int row = i / 2;
            float x = col == 0 ? 0f : 606f;
            float y = 408f + row * 66f;

            var rowBg = MakeImage(crt, $"KeyRow_{i}", new Color(0.08f, 0.068f, 0.056f, 0.82f));
            rowBg.raycastTarget = false;
            Place(rowBg.rectTransform, x, y, 578f, 56f);
            var rowOut = rowBg.gameObject.AddComponent<Outline>();
            rowOut.effectColor = new Color(0.78f, 0.64f, 0.36f, 0.28f);
            rowOut.effectDistance = new Vector2(1f, -1f);

            _keybindActionLabels[i] = MakeLabel(rowBg.transform, "ActionLbl", "", 16, FontStyle.Bold,
                TextAnchor.MiddleLeft, IvoryBright, 18f, 4f, 366f, 48f);

            _keybindBtns[i] = MakeDarkOptionButton(rowBg.transform, $"KeyCapBtn_{i}", "", 392f, 7f, 170f, 42f, () =>
            {
                PlayUiClick();
                _rebindingActionIndex = capturedIdx;
                RefreshKeybindVisuals();
                SetFeedback(GameLocalization.Tf(
                    "Press any key for {0}... ([Esc] to cancel)",
                    "กดปุ่มที่ต้องการสำหรับ {0}... (กด [Esc] เพื่อยกเลิก)",
                    GetKeyActionName((GameKeyAction)capturedIdx)), GoldBright);
            }, out _keybindKeyLabels[i]);
            _keybindKeyLabels[i].fontSize = 15;
        }

        MakeDarkActionButton(crt, "BtnResetKeybinds", "Reset Default Keybinds", 0f, 746f, 340f, 50f, () =>
        {
            PlayUiClick();
            _rebindingActionIndex = -1;
            GameUserSettings.ResetKeybindsToDefaults();
            RefreshKeybindVisuals();
            SetFeedback(GameLocalization.T("All keybinds restored to default.", "คืนค่าปุ่มควบคุมทั้งหมดเป็นค่าเริ่มต้นแล้ว"), EmeraldGlow);
        }, out _resetKeybindsBtnText);

        _keybindsTipText = MakeLabel(crt, "KeybindsTip", "", 14, FontStyle.Italic, TextAnchor.MiddleLeft, SoftSubtle, 360f, 746f, 840f, 50f);
    }

    private void BuildCategoryCombatHud(Transform parent)
    {
        var page = CreatePageRoot(parent, "Cat_CombatHud", 5);

        _btnDamageNumbers = MakeDarkOptionButton(page.transform, "BtnDmgNums", "Damage Numbers: ON", 0f, 8f, 578f, 60f, () =>
        {
            PlayUiClick();
            bool next = !GameUserSettings.ShowDamageNumbers;
            GameUserSettings.SetShowDamageNumbers(next);
            SetFeedback(next
                ? GameLocalization.T("Damage numbers enabled.", "เปิดแสดงตัวเลขความเสียหายแล้ว")
                : GameLocalization.T("Damage numbers hidden.", "ซ่อนตัวเลขความเสียหายแล้ว"), MutedIvory);
        }, out _btnDamageNumbersLabel);

        _btnLowHpVignette = MakeDarkOptionButton(page.transform, "BtnLowHp", "Low-HP Flash: ON", 606f, 8f, 578f, 60f, () =>
        {
            PlayUiClick();
            bool next = !GameUserSettings.ShowLowHpVignette;
            GameUserSettings.SetShowLowHpVignette(next);
            SetFeedback(next
                ? GameLocalization.T("Low-HP vignette & hit flash enabled.", "เปิดขอบจอแดงเตือนเลือดต่ำแล้ว")
                : GameLocalization.T("Low-HP vignette & hit flash hidden.", "ปิดขอบจอแดงเตือนเลือดต่ำแล้ว"), MutedIvory);
        }, out _btnLowHpVignetteLabel);

        _btnControlsHint = MakeDarkOptionButton(page.transform, "BtnControlsHint", "Controls Hint: OFF", 0f, 84f, 578f, 60f, () =>
        {
            PlayUiClick();
            bool next = !GameUserSettings.ShowControlsHint;
            GameUserSettings.SetShowControlsHint(next);
            SetFeedback(next
                ? GameLocalization.T("Corner controls hint enabled.", "เปิดป้ายแนะนำปุ่มมุมจอแล้ว")
                : GameLocalization.T("Corner controls hint folded to compact pill.", "พับป้ายแนะนำปุ่มเป็นปุ่มกะทัดรัดแล้ว"), MutedIvory);
        }, out _btnControlsHintLabel);

        _btnDirMarkers = MakeDarkOptionButton(page.transform, "BtnDirMarkers", "Compass Pins: ON", 606f, 84f, 578f, 60f, () =>
        {
            PlayUiClick();
            bool next = !GameUserSettings.ShowDirectionalMarkers;
            GameUserSettings.SetShowDirectionalMarkers(next);
            SetFeedback(next
                ? GameLocalization.T("Directional edge markers enabled.", "เปิดหมุดชี้ทิศขอบจอแล้ว")
                : GameLocalization.T("Directional edge markers hidden.", "ซ่อนหมุดชี้ทิศขอบจอแล้ว"), MutedIvory);
        }, out _btnDirMarkersLabel);

        _btnLootLabels = MakeDarkOptionButton(page.transform, "BtnLootLabels", "Loot Labels: ON", 0f, 160f, 578f, 60f, () =>
        {
            PlayUiClick();
            bool next = !GameUserSettings.ShowWorldLootLabels;
            GameUserSettings.SetShowWorldLootLabels(next);
            SetFeedback(next
                ? GameLocalization.T("World loot nameplates enabled.", "เปิดป้ายชื่อไอเทมตกพื้นแล้ว")
                : GameLocalization.T("World loot nameplates hidden.", "ซ่อนป้ายชื่อไอเทมตกพื้นแล้ว"), MutedIvory);
        }, out _btnLootLabelsLabel);

        _btnNetworkPing = MakeDarkOptionButton(page.transform, "BtnNetworkPing", "Network Ping: ON", 606f, 160f, 578f, 60f, () =>
        {
            PlayUiClick();
            bool next = !GameUserSettings.ShowNetworkPing;
            GameUserSettings.SetShowNetworkPing(next);
            SetFeedback(next
                ? GameLocalization.T("Live network ping badge enabled.", "เปิดแสดงค่า Ping อินเทอร์เน็ตแล้ว")
                : GameLocalization.T("Live network ping badge hidden.", "ซ่อนป้ายค่า Ping แล้ว"), MutedIvory);
        }, out _btnNetworkPingLabel);

        BuildDarkSliderRow(page.transform, "HudScale", 242f, GameUserSettings.MinHudScale, GameUserSettings.MaxHudScale,
            v => { if (!_suppressSliderEvents) { GameUserSettings.SetHudScale(v); UpdateGameplayLabels(); } },
            out _hudScaleTitle, out _hudScaleSlider, out _hudScaleValueLabel);

        MakeDarkActionButton(page.transform, "BtnReplayTutorial", "Replay Onboarding Guide", 0f, 322f, 578f, 56f, () =>
        {
            PlayUiClick();
            GameUserSettings.ResetOnboardingTutorial();
            SetFeedback(GameLocalization.T("Beginner onboarding checklist will show again in-game.", "รีเซ็ตคู่มือแนะนำผู้เล่นใหม่แล้ว (จะแสดงอีกครั้งเมื่อเข้าเกม)"), EmeraldGlow);
        }, out _replayTutBtnText);

        _btnQuestTracker = MakeDarkOptionButton(page.transform, "BtnQuestTracker", "Quest Tracker: ON", 606f, 322f, 578f, 56f, () =>
        {
            PlayUiClick();
            bool next = !GameUserSettings.ShowQuestTracker;
            GameUserSettings.SetShowQuestTracker(next);
            SetFeedback(next
                ? GameLocalization.T("On-screen Mini Quest Tracker enabled.", "เปิดแผงติดตามภารกิจบนหน้าจอแล้ว")
                : GameLocalization.T("On-screen Mini Quest Tracker hidden.", "ซ่อนแผงติดตามภารกิจบนหน้าจอแล้ว"), MutedIvory);
        }, out _btnQuestTrackerLabel);

        _btnUltimateCutscene = MakeDarkOptionButton(page.transform, "BtnUltimateCutscene", "Ultimate Cutscene: ON", 0f, 392f, 578f, 56f, () =>
        {
            PlayUiClick();
            bool next = !GameUserSettings.UltimateCutsceneEnabled;
            GameUserSettings.SetUltimateCutsceneEnabled(next);
            SetFeedback(next
                ? GameLocalization.T("Cinematic ultimate [X] cutscene enabled.", "เปิดคัตซีนสกิลอันติ [X] แล้ว")
                : GameLocalization.T("Cinematic ultimate [X] cutscene disabled.", "ปิดคัตซีนสกิลอันติ [X] แล้ว"), MutedIvory);
        }, out _btnUltimateCutsceneLabel);

        _hudTipText = MakeLabel(page.transform, "HudTip", "", 15, FontStyle.Italic, TextAnchor.MiddleLeft, SoftSubtle, 606f, 392f, 578f, 56f);
        _hudTipText.resizeTextForBestFit = true;
        _hudTipText.resizeTextMinSize = 11;
        _hudTipText.resizeTextMaxSize = 15;
    }

    private void RefreshKeybindVisuals()
    {
        for (int i = 0; i < _keybindBtns.Length; i++)
        {
            bool listening = _rebindingActionIndex == i;
            if (_keybindActionLabels[i] != null)
                _keybindActionLabels[i].text = GetKeyActionName((GameKeyAction)i);

            if (_keybindKeyLabels[i] != null)
            {
                _keybindKeyLabels[i].text = listening
                    ? GameLocalization.T("PRESS KEY...", "กดปุ่ม...")
                    : $"[ {GameUserSettings.GetKeyLabel((GameKeyAction)i)} ]";
                _keybindKeyLabels[i].color = listening ? GoldBright : IvoryBright;
            }
            SetDarkOptionHighlight(_keybindBtns[i], listening);
        }
    }

    private static string GetKeyActionName(GameKeyAction action)
    {
        return action switch
        {
            GameKeyAction.DrawWeapon => GameLocalization.T("Draw / Sheath Weapon", "ชัก / เก็บอาวุธ"),
            GameKeyAction.Skill1 => GameLocalization.T("Hero Skill 1", "สกิลฮีโร่ 1"),
            GameKeyAction.Skill2 => GameLocalization.T("Hero Skill 2", "สกิลฮีโร่ 2"),
            GameKeyAction.Skill3 => GameLocalization.T("Hero Skill 3", "สกิลฮีโร่ 3"),
            GameKeyAction.GuardParry => GameLocalization.T("Guard / Parry", "ตั้งการ์ด / ปัดป้อง"),
            GameKeyAction.PartyMenu => GameLocalization.T("Party Window", "หน้าต่างปาร์ตี้"),
            GameKeyAction.PvpToggle => GameLocalization.T("Toggle PvP Flag", "สลับโหมด PvP"),
            GameKeyAction.QuickPing => GameLocalization.T("Co-op Quick Ping", "ส่งสัญญาณปิงด่วน"),
            GameKeyAction.CornerHints => GameLocalization.T("Toggle Corner Hints", "เปิด/ปิดคำใบ้มุมจอ"),
            _ => action.ToString()
        };
    }

    private void BuildBottomFooterBar(Transform parent)
    {
        var bar = new GameObject("BottomFooterBar", typeof(RectTransform));
        bar.transform.SetParent(parent, false);
        var brt = (RectTransform)bar.transform;
        brt.anchorMin = new Vector2(0f, 0f);
        brt.anchorMax = new Vector2(1f, 0f);
        brt.pivot = new Vector2(0.5f, 0f);
        brt.anchoredPosition = Vector2.zero;
        brt.sizeDelta = new Vector2(0f, 56f);

        var line = MakeImage(brt, "FooterLine", new Color(0.86f, 0.76f, 0.54f, 0.18f));
        line.raycastTarget = false;
        var lrt = line.rectTransform;
        lrt.anchorMin = new Vector2(0.03f, 1f);
        lrt.anchorMax = new Vector2(0.97f, 1f);
        lrt.pivot = new Vector2(0.5f, 1f);
        lrt.sizeDelta = new Vector2(0f, 1f);

        _feedbackText = MakeLabel(brt, "FeedbackText", "", 12, FontStyle.Italic, TextAnchor.MiddleLeft, MutedIvory, 0f, 0f, 680f, 36f);
        var fbrt = _feedbackText.rectTransform;
        fbrt.anchorMin = fbrt.anchorMax = fbrt.pivot = new Vector2(0f, 0.5f);
        fbrt.anchoredPosition = new Vector2(64f, 0f);
        fbrt.sizeDelta = new Vector2(680f, 36f);

        _autoSavedText = MakeLabel(brt, "AutoSaved", "AUTO-SAVED", 11, FontStyle.Normal, TextAnchor.MiddleRight, SoftSubtle, 0f, 0f, 180f, 28f);
        var art = _autoSavedText.rectTransform;
        art.anchorMin = art.anchorMax = art.pivot = new Vector2(1f, 0.5f);
        art.anchoredPosition = new Vector2(-216f, 0f);
        art.sizeDelta = new Vector2(180f, 28f);

        // ปุ่มย้อนกลับสไตล์ Minimal Key Prompt มุมขวาล่าง (เหมือน [X] BACK ในเรฟ)
        var backGo = new GameObject("BackFooterBtn", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Button));
        backGo.transform.SetParent(brt, false);
        var bkrt = (RectTransform)backGo.transform;
        bkrt.anchorMin = bkrt.anchorMax = bkrt.pivot = new Vector2(1f, 0.5f);
        bkrt.anchoredPosition = new Vector2(-56f, 0f);
        bkrt.sizeDelta = new Vector2(204f, 42f);
        var bkImg = backGo.GetComponent<Image>();
        bkImg.color = new Color(0.11f, 0.09f, 0.075f, 0.85f);
        var bkOut = backGo.AddComponent<Outline>();
        bkOut.effectColor = new Color(0.78f, 0.64f, 0.36f, 0.65f);
        bkOut.effectDistance = new Vector2(1f, -1f);
        var bkBtn = backGo.GetComponent<Button>();
        AttachHoverSfx(bkBtn);
        bkBtn.onClick.AddListener(() =>
        {
            PlayUiClick();
            _onClose?.Invoke();
        });

        _backPromptText = MakeLabel(bkrt, "BackLbl", "[Esc]  BACK", 15, FontStyle.Bold, TextAnchor.MiddleCenter, IvoryBright, 0f, 0f, 204f, 42f);
        _backPromptText.resizeTextForBestFit = true;
        _backPromptText.resizeTextMinSize = 12;
        _backPromptText.resizeTextMaxSize = 15;
        FillWithPadding(_backPromptText.rectTransform, 6f);
    }

    // ------------------------------------------------------------------ Localization & Visual Refresh

    private void RefreshStageHeader()
    {
        string iconName;
        string title;
        string sub;
        switch (_activeCategory)
        {
            case SettingsCategory.Language:
                iconName = "Icon_Scroll";
                title = GameLocalization.T("GAME LANGUAGE", "ภาษาของเกม");
                sub = GameLocalization.T(
                    "Switch all menus, quest logs, bestiary entries, and combat hints instantly between English and Thai.",
                    "สลับภาษาของเมนูทั้งหมด สมุดภารกิจ สารานุกรมบอส และคำใบ้การต่อสู้ระหว่างอังกฤษและไทยได้ทันที");
                break;
            case SettingsCategory.Audio:
                iconName = "Icon_Lantern";
                title = GameLocalization.T("AUDIO MIXER", "ระบบเสียงและดนตรี");
                sub = GameLocalization.T(
                    "Fine-tune Master, Combat SFX, UI clicks, and BGM channels with live real-time feedback.",
                    "ปรับสมดุลเสียงหลัก เอฟเฟกต์การต่อสู้ เสียงปุ่มกด และเพลงประกอบโดยมีผลทันทีแบบเรียลไทม์");
                break;
            case SettingsCategory.GraphicsQuality:
                iconName = "Icon_Crystal";
                title = GameLocalization.T("GRAPHICS QUALITY", "คุณภาพกราฟิกและเฟรมเรต");
                sub = GameLocalization.T(
                    "Optimize shadows, render scale, and frame rate cap for smooth 4-player co-op boss raids.",
                    "ปรับระดับเงา ความละเอียด และเพดานเฟรมเรตให้ลื่นไหลแม้ลงบอสโลกพร้อมเพื่อนเต็มห้อง 4 คน");
                break;
            case SettingsCategory.DisplayOverlay:
                iconName = "Icon_TreasureMap";
                title = GameLocalization.T("DISPLAY & OVERLAY", "หน้าจอและการแสดงผล");
                sub = GameLocalization.T(
                    "Configure fullscreen window mode, vertical sync, and the in-game corner FPS counter.",
                    "ตั้งค่าโหมดเต็มจอ/หน้าต่าง การซิงค์ภาพ (VSync) และตัวนับเฟรมเรตมุมจอในเกม");
                break;
            case SettingsCategory.CameraControls:
                iconName = "Icon_Quiver";
                title = GameLocalization.T("CAMERA, CONTROLS & KEYBINDS", "กล้อง การควบคุม และคีย์ลัด");
                sub = GameLocalization.T(
                    "Tune mouse sensitivity, FOV, camera shake, and customize combat skill or HUD keybinds in one place.",
                    "ปรับความไวเมาส์ มุมมองกล้อง แรงสั่น และตั้งค่าปุ่มลัดสกิล/หน้าต่างต่างๆ ครบในหน้าเดียว");
                break;
            default:
                iconName = "Icon_RoyalShield";
                title = GameLocalization.T("COMBAT & HUD OVERLAYS", "การแสดงผลต่อสู้และ HUD");
                sub = GameLocalization.T(
                    "Customize floating damage numbers, low-HP warning vignette, edge compass pins, and world loot tags.",
                    "เปิด/ปิดตัวเลขดาเมจ ขอบจอแดงเตือนเลือดต่ำ หมุดชี้ทิศขอบจอ และป้ายชื่อไอเทมตกพื้น");
                break;
        }

        if (_stageCrestIcon != null)
            _stageCrestIcon.sprite = GrimoireTheme.GetRpgIcon(iconName);
        if (_stageTitleText != null) _stageTitleText.text = title;
        if (_stageSubtitleText != null) _stageSubtitleText.text = sub;
    }

    private void ApplyLocalizedLabels()
    {
        if (_topTabs[0].label != null) _topTabs[0].label.text = GameLocalization.T("GENERAL", "ทั่วไป");
        if (_topTabs[1].label != null) _topTabs[1].label.text = GameLocalization.T("GRAPHICS", "กราฟิก");
        if (_topTabs[2].label != null) _topTabs[2].label.text = GameLocalization.T("GAMEPLAY", "การเล่น");

        if (_topLangPillLabel != null)
            _topLangPillLabel.text = GameLocalization.IsThai ? "ภาษา: ไทย ⇄ EN" : "Lang: EN ⇄ ไทย";

        if (_railCaptionText != null)
            _railCaptionText.text = GameLocalization.T("▸  SETTINGS", "▸  หมวดหมู่ตั้งค่า");

        string[] railLabels =
        {
            GameLocalization.T("LANGUAGE", "ภาษาของเกม"),
            GameLocalization.T("AUDIO MIXER", "ระบบเสียง"),
            GameLocalization.T("GRAPHICS QUALITY", "คุณภาพกราฟิก"),
            GameLocalization.T("DISPLAY & FPS", "หน้าจอและเฟรมเรต"),
            GameLocalization.T("CAMERA & KEYBINDS", "กล้องและคีย์ลัด"),
            GameLocalization.T("COMBAT & HUD", "การแสดงผลต่อสู้")
        };
        for (int i = 0; i < _railRows.Length; i++)
        {
            if (_railRows[i].label != null) _railRows[i].label.text = railLabels[i];
        }

        RefreshStageHeader();

        if (_resetKeybindsBtnText != null)
            _resetKeybindsBtnText.text = GameLocalization.T("Reset Default Keybinds", "คืนค่าปุ่มเริ่มต้นทั้งหมด");
        if (_keybindsTipText != null)
            _keybindsTipText.text = GameLocalization.T(
                "Core movement (WASD / Space / Shift) and system keys (Esc / Enter / F8) remain reserved for reliability.",
                "ปุ่มเดินหลัก (WASD / Space / Shift) และปุ่มระบบ (Esc / Enter / F8) ถูกสงวนไว้เพื่อความเสถียรของเกม");

        if (_backPromptText != null) _backPromptText.text = GameLocalization.T("[Esc]  BACK", "[Esc]  ย้อนกลับ");
        if (_autoSavedText != null) _autoSavedText.text = GameLocalization.T("SAVED AUTOMATICALLY", "บันทึกอัตโนมัติ");

        if (_langNoteText != null)
            _langNoteText.text = GameLocalization.T(
                "Language preference is saved to your profile and synced across Login, Lobby, and In-Game.",
                "ภาษาที่เลือกจะถูกบันทึกไว้และใช้งานร่วมกันทั้งหน้าล็อกอิน ล็อบบี้ และภายในเกม");

        if (_masterLbl != null) _masterLbl.text = GameLocalization.T("Master Volume", "เสียงหลัก (Master)");
        if (_sfxLbl != null) _sfxLbl.text = GameLocalization.T("Sound Effects", "เอฟเฟกต์ (SFX)");
        if (_uiLbl != null) _uiLbl.text = GameLocalization.T("UI Sounds", "เสียงปุ่ม (UI)");
        if (_bgmLbl != null) _bgmLbl.text = GameLocalization.T("Music (BGM)", "เพลงประกอบ (BGM)");
        if (_resetAudioBtnText != null) _resetAudioBtnText.text = GameLocalization.T("Reset Audio", "คืนค่าระดับเสียง");
        if (_audioNoteText != null) _audioNoteText.text = GameLocalization.T(
            "Audio levels apply immediately to Lobby music, button clicks, and all in-game sounds.",
            "ระดับเสียงมีผลทันทีทั้งเพลงหน้าล็อบบี้ เสียงปุ่มกด และเสียงภายในเกมทั้งหมด");

        if (_qualityLblText != null) _qualityLblText.text = GameLocalization.T("GRAPHICS QUALITY PRESET", "ระดับคุณภาพกราฟิก");
        if (_btnLowText != null) _btnLowText.text = GameLocalization.T("LOW", "ต่ำ");
        if (_btnMedText != null) _btnMedText.text = GameLocalization.T("MEDIUM", "ปานกลาง");
        if (_btnHighText != null) _btnHighText.text = GameLocalization.T("HIGH", "สูง");
        if (_fpsCapLblText != null) _fpsCapLblText.text = GameLocalization.T("FRAME RATE CAP", "จำกัดเฟรมเรต (FPS)");
        if (_btnFps60Text != null) _btnFps60Text.text = GameLocalization.T("60 FPS", "60 เฟรม");
        if (_btnFps120Text != null) _btnFps120Text.text = GameLocalization.T("120 FPS", "120 เฟรม");
        if (_btnFpsUnlimText != null) _btnFpsUnlimText.text = GameLocalization.T("UNLIMITED", "ไม่จำกัด");

        if (_dispModeLblText != null) _dispModeLblText.text = GameLocalization.T("DISPLAY MODE", "โหมดหน้าจอ");
        if (_resLblText != null) _resLblText.text = GameLocalization.T("SCREEN RESOLUTION", "ความละเอียดหน้าจอ");
        if (_btnDispFullText != null) _btnDispFullText.text = GameLocalization.T("FULLSCREEN", "เต็มจอ");
        if (_btnDispBorderlessText != null) _btnDispBorderlessText.text = GameLocalization.T("BORDERLESS", "เต็มจอไร้ขอบ");
        if (_btnDispWindowedText != null) _btnDispWindowedText.text = GameLocalization.T("WINDOWED", "หน้าต่าง");
        if (_syncOverlayLblText != null) _syncOverlayLblText.text = GameLocalization.T("VERTICAL SYNC & FPS OVERLAY", "ซิงค์ภาพ (VSync) และตัวนับเฟรมเรต");
        if (_dispNoteText != null) _dispNoteText.text = GameLocalization.T(
            "Corner FPS Counter appears inside the game world only (kept clean on Login & Lobby).",
            "แถบแสดงเฟรมเรตจะขึ้นเฉพาะเมื่อเข้าฉากเล่นเกมแล้ว (ซ่อนในหน้า Login และ Lobby)");

        if (_mouseSensTitle != null) _mouseSensTitle.text = GameLocalization.T("Mouse Sensitivity", "ความไวเมาส์");
        if (_fovTitle != null) _fovTitle.text = GameLocalization.T("Camera FOV", "มุมมองกล้อง (FOV)");
        if (_shakeTitle != null) _shakeTitle.text = GameLocalization.T("Camera Shake", "แรงสั่นกล้อง");
        if (_resetCamBtnText != null) _resetCamBtnText.text = GameLocalization.T("Reset Defaults", "คืนค่าเริ่มต้น");
        if (_hudScaleTitle != null) _hudScaleTitle.text = GameLocalization.T("HUD Scale", "ขนาด HUD บนจอ");
        if (_replayTutBtnText != null) _replayTutBtnText.text = GameLocalization.T("Replay Beginner Guide", "ดูคู่มือผู้เล่นใหม่อีกครั้ง");

        if (_hudTipText != null) _hudTipText.text = GameLocalization.T(
            "Saved to your profile — HUD Scale & Ping apply live both in Lobby and In-Game.",
            "บันทึกอัตโนมัติ — ขนาด HUD และค่า Ping มีผลทันทีทั้งหน้าล็อบบี้และในเกม");
    }

    private void RefreshAllVisuals()
    {
        SetDarkOptionHighlight(_btnLangEn, !GameLocalization.IsThai);
        SetDarkOptionHighlight(_btnLangTh, GameLocalization.IsThai);
        SyncAudioSliders();
        RefreshGraphicsVisuals();
        RefreshGameplayVisuals();
        RefreshKeybindVisuals();
    }

    private void OnToggleMuteAll()
    {
        PlayUiClick();
        if (GameAudioManager.MasterVolume > 0.01f)
        {
            _preMuteMasterVolume = GameAudioManager.MasterVolume;
            GameAudioManager.SetMasterVolume(0f);
            SetFeedback(GameLocalization.T("All game audio muted.", "ปิดเสียงเกมทั้งหมดแล้ว"), MutedIvory);
        }
        else
        {
            GameAudioManager.SetMasterVolume(Mathf.Clamp(_preMuteMasterVolume, 0.25f, 1f));
            SetFeedback(GameLocalization.T("Game audio restored.", "เปิดเสียงเกมกลับมาแล้ว"), EmeraldGlow);
        }
        SyncAudioSliders();
    }

    private void SyncAudioSliders()
    {
        _suppressSliderEvents = true;
        if (_masterSlider != null) _masterSlider.SetValueWithoutNotify(GameAudioManager.MasterVolume);
        if (_sfxSlider != null) _sfxSlider.SetValueWithoutNotify(GameAudioManager.SfxVolume);
        if (_uiSlider != null) _uiSlider.SetValueWithoutNotify(GameAudioManager.UiVolume);
        if (_bgmSlider != null) _bgmSlider.SetValueWithoutNotify(GameAudioManager.BgmVolume);
        _suppressSliderEvents = false;
        UpdateVolumeLabels();
    }

    private void UpdateVolumeLabels()
    {
        if (_masterPct != null) _masterPct.text = $"{Mathf.RoundToInt(GameAudioManager.MasterVolume * 100f)}%";
        if (_sfxPct != null) _sfxPct.text = $"{Mathf.RoundToInt(GameAudioManager.SfxVolume * 100f)}%";
        if (_uiPct != null) _uiPct.text = $"{Mathf.RoundToInt(GameAudioManager.UiVolume * 100f)}%";
        if (_bgmPct != null) _bgmPct.text = $"{Mathf.RoundToInt(GameAudioManager.BgmVolume * 100f)}%";
        if (_muteBtnText != null)
        {
            _muteBtnText.text = GameAudioManager.MasterVolume <= 0.01f
                ? GameLocalization.T("Unmute", "เปิดเสียง")
                : GameLocalization.T("Mute All", "ปิดเสียงทั้งหมด");
        }
    }

    private void RefreshGraphicsVisuals()
    {
        var p = MultiplayerPerformanceManager.CurrentPreset;
        SetDarkOptionHighlight(_btnLow, p == PerformanceQualityPreset.Low);
        SetDarkOptionHighlight(_btnMed, p == PerformanceQualityPreset.Medium);
        SetDarkOptionHighlight(_btnHigh, p == PerformanceQualityPreset.High);

        int cap = MultiplayerPerformanceManager.TargetFps;
        SetDarkOptionHighlight(_btnFps60, cap == 60);
        SetDarkOptionHighlight(_btnFps120, cap == 120);
        SetDarkOptionHighlight(_btnFpsUnlim, cap <= 0);

        if (_topResBadge != null)
            _topResBadge.text = $"{Screen.width}×{Screen.height}";
        if (_topFpsBadge != null)
            _topFpsBadge.text = cap <= 0 ? "∞ FPS" : $"{cap} FPS";

        if (_presetDetailText != null)
        {
            _presetDetailText.text = p switch
            {
                PerformanceQualityPreset.Low => GameLocalization.T(
                    "Max FPS (Co-op 4P): Render 75% • Shadows 40m • Remote Cloth OFF",
                    "ลื่นสูงสุด (Co-op 4 คน): เรนเดอร์ 75% • เงา 40 ม. • ปิดผ้าคลุมระยะไกล"),
                PerformanceQualityPreset.Medium => GameLocalization.T(
                    "Balanced Crisp: Render 100% • Soft Shadows 95m (3 Cascades, 2K) • MSAA 2x • ACES HDR",
                    "สมดุลคมชัด: เรนเดอร์ 100% • เงานุ่ม 95 ม. (3 ชั้น, 2K) • MSAA 2x • แสง HDR"),
                _ => GameLocalization.T(
                    "High Fidelity: Render 100% • Soft Shadows 145m (4 Cascades, 4K) • MSAA 4x • SSAO ON",
                    "ภาพและแสงสูงสุด: เรนเดอร์ 100% • เงานุ่ม 145 ม. (4 ชั้น, 4K) • MSAA 4x • เปิด SSAO")
            };
        }

        var dm = GameUserSettings.DisplayMode;
        SetDarkOptionHighlight(_btnDispFullscreen, dm == FullScreenMode.ExclusiveFullScreen);
        SetDarkOptionHighlight(_btnDispBorderless, dm == FullScreenMode.FullScreenWindow);
        SetDarkOptionHighlight(_btnDispWindowed, dm == FullScreenMode.Windowed);

        int resW = GameUserSettings.ResolutionWidth;
        int resH = GameUserSettings.ResolutionHeight;
        SetDarkOptionHighlight(_btnRes4K, resW == 3840 && resH == 2160);
        SetDarkOptionHighlight(_btnRes1440, resW == 2560 && resH == 1440);
        SetDarkOptionHighlight(_btnRes1080, resW == 1920 && resH == 1080);
        SetDarkOptionHighlight(_btnRes900, resW == 1600 && resH == 900);
        SetDarkOptionHighlight(_btnRes768, resW == 1366 && resH == 768);
        SetDarkOptionHighlight(_btnRes720, resW == 1280 && resH == 720);

        bool vsync = GameUserSettings.VSyncEnabled;
        SetDarkOptionHighlight(_btnVSync, vsync);
        if (_btnVSyncLabel != null)
            _btnVSyncLabel.text = vsync ? GameLocalization.T("VSync: ON", "VSync: เปิด") : GameLocalization.T("VSync: OFF", "VSync: ปิด");

        bool showFps = MultiplayerPerformanceManager.ShowFpsCounter;
        SetDarkOptionHighlight(_btnToggleFps, showFps);
        if (_btnToggleFpsLabel != null)
            _btnToggleFpsLabel.text = showFps ? GameLocalization.T("In-Game FPS: ON", "เฟรมเรตในเกม: เปิด") : GameLocalization.T("In-Game FPS: OFF", "เฟรมเรตในเกม: ปิด");
    }

    private void RefreshGameplayVisuals()
    {
        _suppressSliderEvents = true;
        if (_mouseSensSlider != null) _mouseSensSlider.SetValueWithoutNotify(GameUserSettings.MouseSensitivityMultiplier);
        if (_fovSlider != null) _fovSlider.SetValueWithoutNotify(GameUserSettings.CameraFov);
        if (_shakeSlider != null) _shakeSlider.SetValueWithoutNotify(GameUserSettings.CameraShakeStrength);
        if (_hudScaleSlider != null) _hudScaleSlider.SetValueWithoutNotify(GameUserSettings.HudScale);
        _suppressSliderEvents = false;
        UpdateGameplayLabels();

        SetToggleButton(_btnInvertY, _btnInvertYLabel, GameUserSettings.InvertCameraY,
            "Invert Y: ON", "Invert Y: OFF", "กลับแกนตั้ง: เปิด", "กลับแกนตั้ง: ปิด");
        SetToggleButton(_btnHoldRmb, _btnHoldRmbLabel, GameUserSettings.HoldRightMouseToLook,
            "Hold RMB: ON", "Hold RMB: OFF", "คลิกขวาค้างหมุนกล้อง: เปิด", "คลิกขวาค้างหมุนกล้อง: ปิด");
        SetToggleButton(_btnDamageNumbers, _btnDamageNumbersLabel, GameUserSettings.ShowDamageNumbers,
            "Damage Numbers: ON", "Damage Numbers: OFF", "ตัวเลขดาเมจ: เปิด", "ตัวเลขดาเมจ: ปิด");
        SetToggleButton(_btnLowHpVignette, _btnLowHpVignetteLabel, GameUserSettings.ShowLowHpVignette,
            "Low-HP Flash: ON", "Low-HP Flash: OFF", "เตือนเลือดต่ำ: เปิด", "เตือนเลือดต่ำ: ปิด");
        SetToggleButton(_btnControlsHint, _btnControlsHintLabel, GameUserSettings.ShowControlsHint,
            "Controls Hint: ON", "Controls Hint: OFF", "ป้ายแนะนำปุ่ม: เปิด", "ป้ายแนะนำปุ่ม: ปิด");
        SetToggleButton(_btnDirMarkers, _btnDirMarkersLabel, GameUserSettings.ShowDirectionalMarkers,
            "Compass Pins: ON", "Compass Pins: OFF", "หมุดชี้ทิศขอบจอ: เปิด", "หมุดชี้ทิศขอบจอ: ปิด");
        SetToggleButton(_btnLootLabels, _btnLootLabelsLabel, GameUserSettings.ShowWorldLootLabels,
            "Loot Labels: ON", "Loot Labels: OFF", "ป้ายชื่อของตก: เปิด", "ป้ายชื่อของตก: ปิด");
        SetToggleButton(_btnNetworkPing, _btnNetworkPingLabel, GameUserSettings.ShowNetworkPing,
            "Network Ping: ON", "Network Ping: OFF", "แสดงค่า Ping: เปิด", "แสดงค่า Ping: ปิด");
        SetToggleButton(_btnQuestTracker, _btnQuestTrackerLabel, GameUserSettings.ShowQuestTracker,
            "Quest Tracker: ON", "Quest Tracker: OFF", "แผงติดตามเควส: เปิด", "แผงติดตามเควส: ปิด");
        SetToggleButton(_btnUltimateCutscene, _btnUltimateCutsceneLabel, GameUserSettings.UltimateCutsceneEnabled,
            "Ultimate Cutscene: ON", "Ultimate Cutscene: OFF", "คัตซีนสกิลอันติ: เปิด", "คัตซีนสกิลอันติ: ปิด");
    }

    private void UpdateGameplayLabels()
    {
        if (_mouseSensLabel != null) _mouseSensLabel.text = $"{GameUserSettings.MouseSensitivityMultiplier:0.00}x";
        if (_fovLabel != null) _fovLabel.text = $"{Mathf.RoundToInt(GameUserSettings.CameraFov)}°";
        if (_shakeLabel != null) _shakeLabel.text = $"{Mathf.RoundToInt(GameUserSettings.CameraShakeStrength * 100f)}%";
        if (_hudScaleValueLabel != null) _hudScaleValueLabel.text = $"{Mathf.RoundToInt(GameUserSettings.HudScale * 100f)}%";
    }

    private void SetToggleButton(Button btn, Text lbl, bool on, string enOn, string enOff, string thOn, string thOff)
    {
        SetDarkOptionHighlight(btn, on);
        if (lbl != null)
            lbl.text = on ? GameLocalization.T(enOn, thOn) : GameLocalization.T(enOff, thOff);
    }

    private void SetFeedback(string msg, Color color)
    {
        if (_feedbackText == null) return;
        _feedbackText.text = msg;
        _feedbackText.color = color;
    }

    private static void PlayUiClick()
    {
        if (GUIControl.Instance != null)
            GUIControl.Instance.PlayButtonClickSound();
        else
            GameAudioManager.Play(GameSfxCue.UiClick);
    }

    // ------------------------------------------------------------------ Dark-Fantasy Widget Builders

    private GameObject CreatePageRoot(Transform parent, string name, int catIndex)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        FillWithPadding((RectTransform)go.transform, 0f);
        _catPages[catIndex] = go;
        return go;
    }

    private Button MakeDarkOptionButton(Transform parent, string name, string label, float x, float y, float w, float h,
        UnityEngine.Events.UnityAction onClick, out Text labelText)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Button));
        go.transform.SetParent(parent, false);
        Place((RectTransform)go.transform, x, y, w, h);

        var img = go.GetComponent<Image>();
        img.color = new Color(0.08f, 0.068f, 0.056f, 0.84f);

        var outline = go.AddComponent<Outline>();
        outline.effectColor = new Color(0.68f, 0.56f, 0.34f, 0.38f);
        outline.effectDistance = new Vector2(1.2f, -1.2f);

        var btn = go.GetComponent<Button>();
        btn.targetGraphic = img;
        btn.onClick.AddListener(onClick);
        AttachHoverSfx(btn);

        // เพชรทองเล็กๆ ด้านซ้าย (ติดเมื่อเลือกอยู่)
        var pip = MakeImage(go.transform, "ActivePip", GoldBright);
        pip.sprite = HudIcons.GetSprite("diamond");
        pip.raycastTarget = false;
        Place(pip.rectTransform, 14f, (h - 10f) * 0.5f, 10f, 10f);
        pip.gameObject.SetActive(false);

        labelText = MakeLabel(go.transform, "Label", label, 17, FontStyle.Bold, TextAnchor.MiddleCenter, MutedIvory, 30f, 2f, w - 42f, h - 4f);
        labelText.resizeTextForBestFit = true;
        labelText.resizeTextMinSize = 13;
        labelText.resizeTextMaxSize = 17;
        return btn;
    }

    private Button MakeDarkActionButton(Transform parent, string name, string label, float x, float y, float w, float h,
        UnityEngine.Events.UnityAction onClick, out Text labelText)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Button));
        go.transform.SetParent(parent, false);
        Place((RectTransform)go.transform, x, y, w, h);

        var img = go.GetComponent<Image>();
        var btn = go.GetComponent<Button>();
        GrimoireTheme.ApplySpriteSwapWoodButton(btn, img);
        btn.onClick.AddListener(onClick);
        AttachHoverSfx(btn);

        labelText = MakeLabel(go.transform, "Label", label, 17, FontStyle.Bold, TextAnchor.MiddleCenter, GoldBright, 12f, 2f, w - 24f, h - 4f);
        labelText.resizeTextForBestFit = true;
        labelText.resizeTextMinSize = 13;
        labelText.resizeTextMaxSize = 17;
        UITheme.AddOutline(labelText.gameObject);
        return btn;
    }

    private sealed class OptionsButtonHoverSfx : MonoBehaviour, IPointerEnterHandler
    {
        public Button target;
        public void OnPointerEnter(PointerEventData eventData)
        {
            if (target != null && target.interactable)
            {
                if (GUIControl.Instance != null) GUIControl.Instance.PlayButtonHoverSound();
                else GameAudioManager.PlayUiHover();
            }
        }
    }

    private static void AttachHoverSfx(Button btn)
    {
        if (btn == null) return;
        var h = btn.gameObject.GetComponent<OptionsButtonHoverSfx>();
        if (h == null) h = btn.gameObject.AddComponent<OptionsButtonHoverSfx>();
        h.target = btn;
    }

    private static void SetDarkOptionHighlight(Button btn, bool active)
    {
        if (btn == null) return;
        var img = btn.GetComponent<Image>();
        if (img != null)
            img.color = active
                ? new Color(0.18f, 0.145f, 0.105f, 0.94f)
                : new Color(0.07f, 0.06f, 0.05f, 0.72f);

        var outline = btn.GetComponent<Outline>();
        if (outline != null)
            outline.effectColor = active
                ? new Color(0.98f, 0.85f, 0.46f, 0.96f)
                : new Color(0.68f, 0.56f, 0.34f, 0.28f);

        var pip = btn.transform.Find("ActivePip");
        if (pip != null) pip.gameObject.SetActive(active);

        var lbl = btn.GetComponentInChildren<Text>();
        if (lbl != null) lbl.color = active ? IvoryBright : MutedIvory;
    }

    private void BuildDarkSliderRow(Transform parent, string title, float y, float minVal, float maxVal,
        UnityEngine.Events.UnityAction<float> onChanged, out Text titleLabel, out Slider slider, out Text valueLabel)
    {
        titleLabel = MakeLabel(parent, $"Lbl_{title}", title, 18, FontStyle.Bold, TextAnchor.MiddleLeft, IvoryBright, 0f, y, 296f, 44f);

        var sliderGo = new GameObject($"Slider_{title}", typeof(RectTransform));
        sliderGo.transform.SetParent(parent, false);
        Place((RectTransform)sliderGo.transform, 312f, y + 14f, 740f, 16f);

        var trackBg = MakeImage(sliderGo.transform, "TrackBg", new Color(0.16f, 0.13f, 0.10f, 0.92f));
        trackBg.raycastTarget = false;
        FillWithPadding(trackBg.rectTransform, 0f);
        var trOut = trackBg.gameObject.AddComponent<Outline>();
        trOut.effectColor = new Color(0.78f, 0.64f, 0.36f, 0.36f);
        trOut.effectDistance = new Vector2(1.2f, -1.2f);

        var fillArea = new GameObject("FillArea", typeof(RectTransform));
        fillArea.transform.SetParent(sliderGo.transform, false);
        FillWithPadding((RectTransform)fillArea.transform, 2f);

        var fill = MakeImage(fillArea.transform, "Fill", GoldBright);
        fill.sprite = UITheme.GetFillSprite();
        fill.raycastTarget = false;
        FillWithPadding(fill.rectTransform, 0f);

        var handleArea = new GameObject("HandleArea", typeof(RectTransform));
        handleArea.transform.SetParent(sliderGo.transform, false);
        var haRt = (RectTransform)handleArea.transform;
        haRt.anchorMin = Vector2.zero;
        haRt.anchorMax = Vector2.one;
        haRt.offsetMin = new Vector2(11f, 0f);
        haRt.offsetMax = new Vector2(-11f, 0f);

        var handle = MakeImage(handleArea.transform, "Handle", IvoryBright);
        handle.sprite = HudIcons.GetSprite("diamond");
        UITheme.AddShadow(handle.gameObject, 2f);
        handle.rectTransform.sizeDelta = new Vector2(24f, 24f);

        slider = sliderGo.AddComponent<Slider>();
        slider.minValue = minVal;
        slider.maxValue = maxVal;
        slider.fillRect = fill.rectTransform;
        slider.handleRect = handle.rectTransform;
        slider.targetGraphic = handle;
        slider.onValueChanged.AddListener(onChanged);

        valueLabel = MakeLabel(parent, $"Val_{title}", "100%", 18, FontStyle.Bold, TextAnchor.MiddleRight, GoldBright, 1072f, y, 108f, 44f);
    }

    // ------------------------------------------------------------------ Procedural Atmospheric Art

    private void BuildProceduralSprites()
    {
        _smokyBackdropSprite = CreateSmokyVignetteBackdrop();
        _astrolabeSprite = CreateAstrolabeSprite();
        _brushActiveSprite = CreatePainterlyBrushBanner();
        _circleMaskSprite = CreateCircleMaskSprite();
        _warmCandleGlowSprite = CreateWarmCandleGlowSprite();
    }

    private Sprite CreateSmokyVignetteBackdrop()
    {
        const int sz = 256;
        var tex = new Texture2D(sz, sz, TextureFormat.RGBA32, false)
        {
            filterMode = FilterMode.Bilinear,
            wrapMode = TextureWrapMode.Clamp
        };
        var px = new Color[sz * sz];
        // พาเล็ตสีเรเดียนท์บรอนซ์เข้ม-ดำนิลสูตรเดียวกับหน้า Character Select 3D เป๊ะ 100%!
        Color centerCol = new Color(0.25f, 0.19f, 0.115f, 1f);
        Color midCol = new Color(0.11f, 0.085f, 0.058f, 1f);
        Color edgeCol = new Color(0.032f, 0.025f, 0.020f, 1f);

        for (int y = 0; y < sz; y++)
        {
            float dy = (y / (float)(sz - 1) - 0.52f) * 1.65f;
            for (int x = 0; x < sz; x++)
            {
                float dx = (x / (float)(sz - 1) - 0.55f) * 2.0f;
                float r = Mathf.Clamp01(Mathf.Sqrt(dx * dx + dy * dy));
                Color c = r < 0.45f
                    ? Color.Lerp(centerCol, midCol, r / 0.45f)
                    : Color.Lerp(midCol, edgeCol, (r - 0.45f) / 0.55f);
                c.a = 1f;
                px[y * sz + x] = c;
            }
        }
        tex.SetPixels(px);
        tex.Apply();
        var sp = Sprite.Create(tex, new Rect(0, 0, sz, sz), new Vector2(0.5f, 0.5f));
        _genTextures.Add(tex);
        _genSprites.Add(sp);
        return sp;
    }

    private Sprite CreateAstrolabeSprite()
    {
        const int sz = 512;
        var tex = new Texture2D(sz, sz, TextureFormat.RGBA32, false)
        {
            filterMode = FilterMode.Bilinear,
            wrapMode = TextureWrapMode.Clamp
        };
        var px = new Color[sz * sz];
        float half = (sz - 1) * 0.5f;

        for (int y = 0; y < sz; y++)
        {
            float ny = (y - half) / half;
            for (int x = 0; x < sz; x++)
            {
                float nx = (x - half) / half;
                float r = Mathf.Sqrt(nx * nx + ny * ny);
                float a = 0f;

                a = Mathf.Max(a, RingAlpha(r, 0.96f, 0.009f) * 0.95f);
                a = Mathf.Max(a, RingAlpha(r, 0.89f, 0.006f) * 0.65f);
                a = Mathf.Max(a, RingAlpha(r, 0.72f, 0.008f) * 0.85f);
                a = Mathf.Max(a, RingAlpha(r, 0.68f, 0.004f) * 0.45f);
                a = Mathf.Max(a, RingAlpha(r, 0.44f, 0.006f) * 0.55f);

                float ang = Mathf.Atan2(ny, nx);
                if (r >= 0.89f && r <= 0.96f)
                {
                    float tick = Mathf.Abs(Mathf.Sin(ang * 18f));
                    if (tick > 0.96f) a = Mathf.Max(a, 0.72f);
                }
                if (r >= 0.68f && r <= 0.72f)
                {
                    float tick = Mathf.Abs(Mathf.Sin(ang * 36f));
                    if (tick > 0.92f) a = Mathf.Max(a, 0.50f);
                }
                if (r >= 0.44f && r <= 0.96f)
                {
                    float spoke = Mathf.Abs(Mathf.Sin(ang * 4f));
                    if (spoke < 0.018f) a = Mathf.Max(a, 0.35f * (1f - spoke / 0.018f));
                }
                if (r < 0.96f)
                    a = Mathf.Max(a, Mathf.Clamp01(1f - r / 0.96f) * 0.09f);

                px[y * sz + x] = new Color(1f, 1f, 1f, Mathf.Clamp01(a));
            }
        }
        tex.SetPixels(px);
        tex.Apply();
        var sp = Sprite.Create(tex, new Rect(0, 0, sz, sz), new Vector2(0.5f, 0.5f));
        _genTextures.Add(tex);
        _genSprites.Add(sp);
        return sp;
    }

    private static float RingAlpha(float r, float radius, float halfWidth)
    {
        float d = Mathf.Abs(r - radius);
        return Mathf.Clamp01(1f - d / halfWidth);
    }

    private Sprite CreateWarmCandleGlowSprite()
    {
        const int sz = 128;
        var tex = new Texture2D(sz, sz, TextureFormat.RGBA32, false)
        {
            filterMode = FilterMode.Bilinear,
            wrapMode = TextureWrapMode.Clamp
        };
        var px = new Color[sz * sz];
        float half = (sz - 1) * 0.5f;
        for (int y = 0; y < sz; y++)
        {
            float ny = (y - half) / half;
            for (int x = 0; x < sz; x++)
            {
                float nx = (x - half) / half;
                float r = Mathf.Sqrt(nx * nx + ny * ny);
                float a = Mathf.Pow(Mathf.Clamp01(1f - r), 2.1f);
                px[y * sz + x] = new Color(1f, 1f, 1f, a);
            }
        }
        tex.SetPixels(px);
        tex.Apply();
        var sp = Sprite.Create(tex, new Rect(0, 0, sz, sz), new Vector2(0.5f, 0.5f));
        _genTextures.Add(tex);
        _genSprites.Add(sp);
        return sp;
    }

    /// <summary>แถบแปรงพู่กันสีงาช้างขอบขรุขระ (Signature Painterly Brush-Stroke Highlight แบบเรฟ ACTIVE)</summary>
    private Sprite CreatePainterlyBrushBanner()
    {
        const int w = 256;
        const int h = 48;
        var tex = new Texture2D(w, h, TextureFormat.RGBA32, false)
        {
            filterMode = FilterMode.Bilinear,
            wrapMode = TextureWrapMode.Clamp
        };
        var px = new Color[w * h];
        Color parchmentIvory = new Color(0.93f, 0.91f, 0.85f, 1f);
        Color warmEdge = new Color(0.82f, 0.78f, 0.70f, 1f);

        for (int y = 0; y < h; y++)
        {
            float ny = (y / (float)(h - 1)) * 2f - 1f;
            float yAbs = Mathf.Abs(ny);
            // สร้างลวดลายปลายพู่กันขรุขระแบบออร์แกนิก (deterministic, zero RNG)
            float raggedRight = 0.78f
                + Mathf.Sin(y * 0.85f) * 0.08f
                + Mathf.Cos(y * 1.95f) * 0.06f
                + Mathf.Sin(y * 3.40f) * 0.04f;
            float raggedLeft = 0.025f + Mathf.Abs(Mathf.Sin(y * 1.4f)) * 0.02f;
            float topBotRough = 0.86f + Mathf.Sin(y * 2.1f) * 0.04f;

            for (int x = 0; x < w; x++)
            {
                float nx = x / (float)(w - 1);
                float topFade = Mathf.Clamp01((topBotRough + Mathf.Sin(nx * 24f) * 0.05f - yAbs) / 0.14f);
                float leftFade = Mathf.Clamp01((nx - raggedLeft) / 0.025f);
                float rightFade = Mathf.Clamp01((raggedRight - nx) / 0.11f);
                // เส้นขนแปรงแตกปลายเบาๆ ทางขวา
                float bristle = nx > raggedRight - 0.14f
                    ? Mathf.Clamp01(0.55f + 0.45f * Mathf.Sin(y * 2.8f + nx * 18f))
                    : 1f;
                float a = Mathf.Clamp01(topFade * leftFade * rightFade * bristle * 0.96f);
                Color c = Color.Lerp(parchmentIvory, warmEdge, Mathf.Clamp01(nx * 0.55f + yAbs * 0.25f));
                c.a = a;
                px[y * w + x] = c;
            }
        }
        tex.SetPixels(px);
        tex.Apply();
        var sp = Sprite.Create(tex, new Rect(0, 0, w, h), new Vector2(0.5f, 0.5f));
        _genTextures.Add(tex);
        _genSprites.Add(sp);
        return sp;
    }

    private Sprite CreateCircleMaskSprite()
    {
        const int sz = 96;
        var tex = new Texture2D(sz, sz, TextureFormat.RGBA32, false)
        {
            filterMode = FilterMode.Bilinear,
            wrapMode = TextureWrapMode.Clamp
        };
        var px = new Color[sz * sz];
        float half = (sz - 1) * 0.5f;
        for (int y = 0; y < sz; y++)
        {
            float ny = (y - half) / half;
            for (int x = 0; x < sz; x++)
            {
                float nx = (x - half) / half;
                float r = Mathf.Sqrt(nx * nx + ny * ny);
                float a = Mathf.Clamp01((1f - r) / 0.035f);
                px[y * sz + x] = new Color(1f, 1f, 1f, a);
            }
        }
        tex.SetPixels(px);
        tex.Apply();
        var sp = Sprite.Create(tex, new Rect(0, 0, sz, sz), new Vector2(0.5f, 0.5f));
        _genTextures.Add(tex);
        _genSprites.Add(sp);
        return sp;
    }

    // ------------------------------------------------------------------ Small UI Helpers

    private static Image MakeImage(Transform parent, string name, Color color)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        go.transform.SetParent(parent, false);
        var img = go.GetComponent<Image>();
        img.color = color;
        return img;
    }

    private Text MakeLabel(Transform parent, string name, string text, int size, FontStyle style, TextAnchor align,
        Color color, float x, float y, float w, float h)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
        go.transform.SetParent(parent, false);
        Place((RectTransform)go.transform, x, y, w, h);
        var txt = go.GetComponent<Text>();
        txt.font = _font != null ? _font : UITheme.GetFont();
        txt.text = text;
        txt.fontSize = size;
        txt.fontStyle = style;
        txt.alignment = align;
        txt.color = color;
        txt.horizontalOverflow = HorizontalWrapMode.Wrap;
        txt.raycastTarget = false;
        GameLocalization.EnsureThaiVerticalSafe(txt);
        return txt;
    }

    private static void Place(RectTransform rt, float x, float y, float w, float h)
    {
        rt.anchorMin = new Vector2(0f, 1f);
        rt.anchorMax = new Vector2(0f, 1f);
        rt.pivot = new Vector2(0f, 1f);
        rt.anchoredPosition = new Vector2(x, -y);
        rt.sizeDelta = new Vector2(w, h);
    }

    private static void FillWithPadding(RectTransform rt, float pad)
    {
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = new Vector2(pad, pad);
        rt.offsetMax = new Vector2(-pad, -pad);
    }
}
