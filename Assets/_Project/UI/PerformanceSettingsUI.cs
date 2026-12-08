using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// หน้าต่างตั้งค่ากราฟิกและประสิทธิภาพแบบเบา (กด [F8] เพื่อเปิด/ปิด)
/// และแถบแสดง FPS / Frame Time / จำนวนผู้เล่น (uGUI อัปเดต 4 Hz, Zero-OnGUI)
/// </summary>
public sealed class PerformanceSettingsUI : MonoBehaviour
{
    public static PerformanceSettingsUI Instance { get; private set; }
    public bool IsOpen { get; private set; }
    public bool IsUsingEditableCanvas => _modalRoot != null && _usingPrefabReferences;

    [Header("Editable Unity Canvas References (UI Team — วาง Canvas/ปุ่ม มาเสียบต่อได้ทันที)")]
    [SerializeField] private Canvas _canvas;
    [SerializeField] private GameObject _fpsPill;
    [SerializeField] private Text _fpsText;
    [SerializeField] private GameObject _modalRoot;

    [Header("Quality & FPS Buttons")]
    [SerializeField] private Button _btnLow;
    [SerializeField] private Button _btnMed;
    [SerializeField] private Button _btnHigh;
    [SerializeField] private Button _btnFps60;
    [SerializeField] private Button _btnFps120;
    [SerializeField] private Button _btnFpsUnlim;
    [SerializeField] private Button _btnToggleFps;
    [SerializeField] private Text _btnToggleFpsLabel;
    [SerializeField] private Text _presetDetailText;
    [SerializeField] private Button _btnClose;

    private bool _usingPrefabReferences;
    private bool _listenersBound;
    private float _nextFpsLabelTime;

    private static readonly Color ColBg = new Color(0.06f, 0.07f, 0.10f, 0.94f);
    private static readonly Color ColGold = new Color(0.84f, 0.68f, 0.34f, 1f);
    private static readonly Color ColActive = new Color(0.68f, 0.52f, 0.20f, 1f);
    private static readonly Color ColIdle = new Color(0.14f, 0.16f, 0.21f, 1f);

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatic()
    {
        Instance = null;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Bootstrap()
    {
        if (Instance != null) return;
        var existing = FindAnyObjectByType<PerformanceSettingsUI>();
        if (existing != null)
        {
            Instance = existing;
            return;
        }
        var go = new GameObject("[PerformanceSettingsUI]");
        DontDestroyOnLoad(go);
        Instance = go.AddComponent<PerformanceSettingsUI>();
    }

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;
        if (_modalRoot != null)
        {
            _usingPrefabReferences = true;
            BindButtonListeners();
            _modalRoot.SetActive(false);
            if (_fpsPill != null) _fpsPill.SetActive(IsInGameplayScene() && MultiplayerPerformanceManager.ShowFpsCounter);
        }
        else
        {
            BuildUi();
            if (_fpsPill != null) _fpsPill.SetActive(IsInGameplayScene() && MultiplayerPerformanceManager.ShowFpsCounter);
        }
        ApplyGrimoireTheme();
        RefreshSelectionVisuals();
        MultiplayerPerformanceManager.SettingsChanged += RefreshSelectionVisuals;
    }

    private void ApplyGrimoireTheme()
    {
        if (_fpsPill != null)
        {
            // ย้ายแถบ FPS ไปมุมซ้ายล่าง (พื้นที่โล่งถาวร ไม่ทับ BossHudUI หรือแบนเนอร์ตรงกลางบน)
            var pillRt = _fpsPill.GetComponent<RectTransform>();
            if (pillRt != null)
            {
                pillRt.anchorMin = Vector2.zero;
                pillRt.anchorMax = Vector2.zero;
                pillRt.pivot = Vector2.zero;
                pillRt.anchoredPosition = new Vector2(18f, 18f);
                pillRt.sizeDelta = new Vector2(268f, 26f);
            }
            var pillBg = _fpsPill.GetComponent<Image>();
            if (pillBg != null)
            {
                pillBg.color = Color.clear;
                pillBg.enabled = false;
            }
            if (_fpsText != null)
            {
                _fpsText.fontSize = 15;
                _fpsText.fontStyle = FontStyle.Bold;
                _fpsText.alignment = TextAnchor.MiddleLeft;
                _fpsText.resizeTextForBestFit = false;
                var frt = _fpsText.rectTransform;
                frt.offsetMin = Vector2.zero;
                frt.offsetMax = Vector2.zero;
                EnsureTextOutlineAndShadow(_fpsText.gameObject);
            }
        }

        if (_modalRoot != null)
        {
            var modalImg = _modalRoot.GetComponent<Image>();
            Sprite leather = GrimoireTheme.GetLeatherCoverSprite();
            if (modalImg != null && leather != null)
                GrimoireTheme.ApplySliced(modalImg, leather, Color.white);
        }

        StyleGrimoireBtn(_btnLow);
        StyleGrimoireBtn(_btnMed);
        StyleGrimoireBtn(_btnHigh);
        StyleGrimoireBtn(_btnFps60);
        StyleGrimoireBtn(_btnFps120);
        StyleGrimoireBtn(_btnFpsUnlim);
        StyleGrimoireBtn(_btnToggleFps);
        StyleGrimoireBtn(_btnClose);
    }

    private static void EnsureTextOutlineAndShadow(GameObject go)
    {
        if (go == null) return;
        var outl = go.GetComponent<Outline>();
        if (outl == null) outl = go.AddComponent<Outline>();
        outl.effectColor = new Color(0.02f, 0.02f, 0.02f, 0.96f);
        outl.effectDistance = new Vector2(1.25f, -1.25f);

        var sh = go.GetComponent<Shadow>();
        if (sh == null) sh = go.AddComponent<Shadow>();
        sh.effectColor = new Color(0f, 0f, 0f, 0.88f);
        sh.effectDistance = new Vector2(1.6f, -1.6f);
    }

    private static void StyleGrimoireBtn(Button btn)
    {
        if (btn == null) return;
        var img = btn.GetComponent<Image>();
        if (img != null) GrimoireTheme.ApplySpriteSwapWoodButton(btn, img);
    }

    /// <summary>
    /// สำหรับ Editor Prefab Builder: สร้างโครงสร้าง Canvas แบบแก้ไขได้พร้อมเชื่อม Reference ทุกปุ่มไว้ใน Inspector
    /// </summary>
    public void BuildDefaultEditableHierarchy()
    {
        if (_modalRoot != null) return;
        BuildUi();
        _usingPrefabReferences = true;
    }

    private void BindButtonListeners()
    {
        if (_listenersBound) return;
        _listenersBound = true;

        if (_btnLow != null) { _btnLow.onClick.RemoveAllListeners(); _btnLow.onClick.AddListener(() => { GameAudioManager.Play(GameSfxCue.UiClick); MultiplayerPerformanceManager.SetQualityPreset(PerformanceQualityPreset.Low); }); }
        if (_btnMed != null) { _btnMed.onClick.RemoveAllListeners(); _btnMed.onClick.AddListener(() => { GameAudioManager.Play(GameSfxCue.UiClick); MultiplayerPerformanceManager.SetQualityPreset(PerformanceQualityPreset.Medium); }); }
        if (_btnHigh != null) { _btnHigh.onClick.RemoveAllListeners(); _btnHigh.onClick.AddListener(() => { GameAudioManager.Play(GameSfxCue.UiClick); MultiplayerPerformanceManager.SetQualityPreset(PerformanceQualityPreset.High); }); }
        if (_btnFps60 != null) { _btnFps60.onClick.RemoveAllListeners(); _btnFps60.onClick.AddListener(() => { GameAudioManager.Play(GameSfxCue.UiClick); MultiplayerPerformanceManager.SetTargetFps(60); }); }
        if (_btnFps120 != null) { _btnFps120.onClick.RemoveAllListeners(); _btnFps120.onClick.AddListener(() => { GameAudioManager.Play(GameSfxCue.UiClick); MultiplayerPerformanceManager.SetTargetFps(120); }); }
        if (_btnFpsUnlim != null) { _btnFpsUnlim.onClick.RemoveAllListeners(); _btnFpsUnlim.onClick.AddListener(() => { GameAudioManager.Play(GameSfxCue.UiClick); MultiplayerPerformanceManager.SetTargetFps(0); }); }
        if (_btnToggleFps != null) { _btnToggleFps.onClick.RemoveAllListeners(); _btnToggleFps.onClick.AddListener(() => { GameAudioManager.Play(GameSfxCue.UiClick); MultiplayerPerformanceManager.SetShowFpsCounter(!MultiplayerPerformanceManager.ShowFpsCounter); }); }
        if (_btnClose != null) { _btnClose.onClick.RemoveAllListeners(); _btnClose.onClick.AddListener(() => SetOpen(false)); }
    }

    private void OnDisable()
    {
        if (IsOpen)
        {
            IsOpen = false;
            if (_modalRoot != null) _modalRoot.SetActive(false);
            GameplayInput.PopBlocker("PerformanceSettingsUI");
        }
    }

    private void OnDestroy()
    {
        MultiplayerPerformanceManager.SettingsChanged -= RefreshSelectionVisuals;
        if (IsOpen)
        {
            GameplayInput.PopBlocker("PerformanceSettingsUI");
            IsOpen = false;
        }
        if (Instance == this) Instance = null;
    }

    private static bool IsInGameplayScene()
    {
        if (GUIControl.Instance != null && GUIControl.Instance.isActiveAndEnabled)
            return false;

        string sceneName = SceneManager.GetActiveScene().name;
        if (string.IsNullOrEmpty(sceneName))
            return false;

        return !sceneName.StartsWith("Lobby", System.StringComparison.OrdinalIgnoreCase);
    }

    private void Update()
    {
        bool inGameplay = IsInGameplayScene();

        if (!inGameplay)
        {
            if (IsOpen) SetOpen(false);
            if (_fpsPill != null && _fpsPill.activeSelf)
                _fpsPill.SetActive(false);
            return;
        }

        var kb = Keyboard.current;
        if (kb != null)
        {
            if (kb.f8Key.wasPressedThisFrame)
            {
                bool blockedByOther = GrimoireConfirmModalUI.IsAnyOpen
                    || FishingController.IsActivelyFishing
                    || (CoopChatUI.Instance != null && CoopChatUI.Instance.IsTyping);
                bool grimoireOrSelfOpen = IsOpen || (InventoryUI.Instance != null && InventoryUI.Instance.IsOpen) || LobbyOptionsPanelUI.IsInGameOverlayOpen;
                if (blockedByOther || (!grimoireOrSelfOpen && GameplayInput.IsBlocked))
                    return;

                // คืนค่าให้ [F8] ในเกมเปิด/ปิดหน้าตั้งค่า Graphics ภายในสมุด Grimoire 2 หน้า (ตามที่ baseandbell ฝากไว้)
                if (LobbyOptionsPanelUI.IsInGameOverlayOpen)
                    LobbyOptionsPanelUI.CloseFullScreenInGameIfOpen();

                if (InventoryUI.Instance != null)
                {
                    if (IsOpen) SetOpen(false);
                    InventoryUI.Instance.ToggleGraphicsSettingsTab();
                }
                else
                {
                    SetOpen(!IsOpen);
                }
            }
            else if (IsOpen && kb.escapeKey.wasPressedThisFrame)
            {
                GameplayInput.MarkEscapeConsumed();
                SetOpen(false);
            }
        }

        bool showFps = MultiplayerPerformanceManager.ShowFpsCounter;
        if (_fpsPill != null && _fpsPill.activeSelf != showFps)
            _fpsPill.SetActive(showFps);

        if (showFps && _fpsText != null && Time.unscaledTime >= _nextFpsLabelTime)
        {
            _nextFpsLabelTime = Time.unscaledTime + 0.25f;
            float fps = MultiplayerPerformanceManager.SmoothedFps;
            float ms = MultiplayerPerformanceManager.SmoothedFrameMs;
            int players = MultiplayerPerformanceManager.ActivePlayerCount;
            _fpsText.text = GameLocalization.Tf(
                "{0} FPS  ({1:0.0} ms)  •  {2}P  •  [F8]",
                "{0} เฟรม  ({1:0.0} ms)  •  {2} คน  •  [F8]",
                Mathf.RoundToInt(fps), ms, players);
            _fpsText.color = fps >= 55f
                ? new Color(0.48f, 0.95f, 0.62f, 1f)
                : (fps >= 35f ? new Color(1f, 0.85f, 0.35f, 1f) : new Color(1f, 0.42f, 0.35f, 1f));
        }
    }

    public void SetOpen(bool open)
    {
        if (LobbyOptionsPanelUI.IsInGameOverlayOpen)
            LobbyOptionsPanelUI.CloseFullScreenInGameIfOpen();

        // ในฉากเกมหลักให้เปิดหน้า Graphics ภายในสมุด Grimoire 2 หน้าโดยตรง
        if (InventoryUI.Instance != null && IsInGameplayScene())
        {
            if (open)
            {
                if (IsOpen) IsOpen = false;
                if (_modalRoot != null) _modalRoot.SetActive(false);
                InventoryUI.Instance.OpenToGraphicsSettingsTab();
                return;
            }
            else if (InventoryUI.Instance.IsSystemMenuTabActive)
            {
                InventoryUI.Instance.SetOpen(false);
                if (!IsOpen) return;
            }
        }

        if (open == IsOpen) return;
        if (open && GameplayInput.IsBlocked) return;

        IsOpen = open;
        if (_modalRoot != null) _modalRoot.SetActive(open);

        if (open)
        {
            GameplayInput.PushBlocker("PerformanceSettingsUI");
            GameAudioManager.Play(GameSfxCue.UiOpen);
            UIModalAnimator.PlayOpen(_modalRoot);
            RefreshSelectionVisuals();
        }
        else
        {
            GameplayInput.PopBlocker("PerformanceSettingsUI");
            GameAudioManager.Play(GameSfxCue.UiClose);
        }
    }

    private void BuildUi()
    {
        var canvasGo = new GameObject("PerformanceSettingsCanvas");
        canvasGo.layer = 5; // UI
        canvasGo.transform.SetParent(transform, false);
        _canvas = canvasGo.AddComponent<Canvas>();
        _canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        _canvas.sortingOrder = UISortOrder.PerformanceSettings;

        var scaler = canvasGo.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;
        canvasGo.AddComponent<GraphicRaycaster>();

        Font font = UITheme.GetFont();

        // 1. Floating FPS Font Only (No background UI card/panel)
        _fpsPill = new GameObject("FpsCounterPill");
        _fpsPill.transform.SetParent(canvasGo.transform, false);
        var pillRt = _fpsPill.AddComponent<RectTransform>();
        pillRt.anchorMin = Vector2.zero;
        pillRt.anchorMax = Vector2.zero;
        pillRt.pivot = Vector2.zero;
        pillRt.anchoredPosition = new Vector2(18f, 18f);
        pillRt.sizeDelta = new Vector2(260f, 24f);

        var fpsTextGo = new GameObject("FpsText");
        fpsTextGo.transform.SetParent(_fpsPill.transform, false);
        var fpsRt = fpsTextGo.AddComponent<RectTransform>();
        fpsRt.anchorMin = Vector2.zero;
        fpsRt.anchorMax = Vector2.one;
        fpsRt.offsetMin = Vector2.zero;
        fpsRt.offsetMax = Vector2.zero;
        _fpsText = fpsTextGo.AddComponent<Text>();
        _fpsText.font = font;
        _fpsText.fontSize = 15;
        _fpsText.fontStyle = FontStyle.Bold;
        _fpsText.alignment = TextAnchor.MiddleLeft;
        _fpsText.raycastTarget = false;
        EnsureTextOutlineAndShadow(fpsTextGo);
        _fpsPill.SetActive(MultiplayerPerformanceManager.ShowFpsCounter);

        // 2. Settings Modal ([F8])
        _modalRoot = new GameObject("PerformanceSettingsModal");
        _modalRoot.transform.SetParent(canvasGo.transform, false);
        var modalRt = _modalRoot.AddComponent<RectTransform>();
        modalRt.anchorMin = new Vector2(0.5f, 0.5f);
        modalRt.anchorMax = new Vector2(0.5f, 0.5f);
        modalRt.pivot = new Vector2(0.5f, 0.5f);
        modalRt.sizeDelta = new Vector2(460f, 340f);
        var modalBg = _modalRoot.AddComponent<Image>();
        modalBg.color = ColBg;
        var outline = _modalRoot.AddComponent<Outline>();
        outline.effectColor = ColGold;
        outline.effectDistance = new Vector2(1.5f, -1.5f);

        CreateLabel(_modalRoot.transform, font, GameLocalization.T("PERFORMANCE & GRAPHICS  [F8]", "ตั้งค่ากราฟิกและประสิทธิภาพ  [F8]"), 18, FontStyle.Bold, ColGold, new Vector2(0f, 140f), new Vector2(420f, 30f));

        // Quality Row
        CreateLabel(_modalRoot.transform, font, GameLocalization.T("Graphics Quality Preset", "ระดับคุณภาพกราฟิก"), 14, FontStyle.Bold, Color.white, new Vector2(0f, 94f), new Vector2(420f, 22f));
        _btnLow = CreateButton(_modalRoot.transform, font, GameLocalization.T("LOW", "ต่ำ"), new Vector2(-135f, 56f), new Vector2(120f, 36f),
            () => MultiplayerPerformanceManager.SetQualityPreset(PerformanceQualityPreset.Low));
        _btnMed = CreateButton(_modalRoot.transform, font, GameLocalization.T("MEDIUM", "กลาง"), new Vector2(0f, 56f), new Vector2(120f, 36f),
            () => MultiplayerPerformanceManager.SetQualityPreset(PerformanceQualityPreset.Medium));
        _btnHigh = CreateButton(_modalRoot.transform, font, GameLocalization.T("HIGH", "สูง"), new Vector2(135f, 56f), new Vector2(120f, 36f),
            () => MultiplayerPerformanceManager.SetQualityPreset(PerformanceQualityPreset.High));

        _presetDetailText = CreateLabel(_modalRoot.transform, font, "", 12, FontStyle.Normal, new Color(0.78f, 0.82f, 0.88f, 1f), new Vector2(0f, 22f), new Vector2(420f, 22f));

        // Target FPS Row
        CreateLabel(_modalRoot.transform, font, GameLocalization.T("Frame Rate Cap", "จำกัดเฟรมเรต (FPS)"), 14, FontStyle.Bold, Color.white, new Vector2(0f, -14f), new Vector2(420f, 22f));
        _btnFps60 = CreateButton(_modalRoot.transform, font, "60 FPS", new Vector2(-135f, -52f), new Vector2(120f, 36f),
            () => MultiplayerPerformanceManager.SetTargetFps(60));
        _btnFps120 = CreateButton(_modalRoot.transform, font, "120 FPS", new Vector2(0f, -52f), new Vector2(120f, 36f),
            () => MultiplayerPerformanceManager.SetTargetFps(120));
        _btnFpsUnlim = CreateButton(_modalRoot.transform, font, GameLocalization.T("UNLIMITED", "ไม่จำกัด"), new Vector2(135f, -52f), new Vector2(120f, 36f),
            () => MultiplayerPerformanceManager.SetTargetFps(0));

        // FPS Counter Toggle + Close
        _btnToggleFps = CreateButton(_modalRoot.transform, font, GameLocalization.T("FPS Counter: OFF", "ตัวนับ FPS: ปิด"), new Vector2(-95f, -122f), new Vector2(200f, 38f),
            () => MultiplayerPerformanceManager.SetShowFpsCounter(!MultiplayerPerformanceManager.ShowFpsCounter));
        _btnToggleFpsLabel = _btnToggleFps.GetComponentInChildren<Text>();

        _btnClose = CreateButton(_modalRoot.transform, font, GameLocalization.T("Close [F8 / Esc]", "ปิด [F8 / Esc]"), new Vector2(115f, -122f), new Vector2(170f, 38f),
            () => SetOpen(false));

        BindButtonListeners();
        _modalRoot.SetActive(false);
    }

    private void RefreshSelectionVisuals()
    {
        if (_modalRoot == null) return;

        var preset = MultiplayerPerformanceManager.CurrentPreset;
        SetButtonHighlight(_btnLow, preset == PerformanceQualityPreset.Low);
        SetButtonHighlight(_btnMed, preset == PerformanceQualityPreset.Medium);
        SetButtonHighlight(_btnHigh, preset == PerformanceQualityPreset.High);

        if (_presetDetailText != null)
        {
            _presetDetailText.text = preset switch
            {
                PerformanceQualityPreset.Low => GameLocalization.T("80% Scale • 1 Shadow Cascade • Remote Cloth OFF (Best for 8-10 Players)", "ความละเอียด 80% • เงา 1 ชั้น • ปิดผ้าคลุมเพื่อน (ลื่นสุดสำหรับ 8-10 คน)"),
                PerformanceQualityPreset.Medium => GameLocalization.T("90% Scale • 2 Shadow Cascades • Balanced 5-10 Players", "ความละเอียด 90% • เงา 2 ชั้น • สมดุลสำหรับห้อง 5-10 คน"),
                _ => GameLocalization.T("100% Scale • 2 Shadow Cascades • Full Local Detail + Smart Remote LOD", "ความละเอียด 100% • เงา 2 ชั้น • รายละเอียดเต็ม + ปรับ LOD เพื่อนอัตโนมัติ")
            };
        }

        int fps = MultiplayerPerformanceManager.TargetFps;
        SetButtonHighlight(_btnFps60, fps == 60);
        SetButtonHighlight(_btnFps120, fps == 120);
        SetButtonHighlight(_btnFpsUnlim, fps == 0);

        bool showFps = MultiplayerPerformanceManager.ShowFpsCounter;
        SetButtonHighlight(_btnToggleFps, showFps);
        if (_btnToggleFpsLabel != null)
            _btnToggleFpsLabel.text = showFps
                ? GameLocalization.T("FPS Counter: ON", "ตัวนับ FPS: เปิด")
                : GameLocalization.T("FPS Counter: OFF", "ตัวนับ FPS: ปิด");
    }

    private static void SetButtonHighlight(Button btn, bool active)
    {
        if (btn == null) return;
        var img = btn.GetComponent<Image>();
        if (img != null)
            img.color = active ? new Color(1.22f, 1.06f, 0.72f, 1f) : new Color(0.68f, 0.62f, 0.56f, 0.92f);
        var txt = btn.GetComponentInChildren<Text>();
        if (txt != null)
            txt.color = active ? GrimoireTheme.BrassGoldBright : GrimoireTheme.WaxSealText;
    }

    private static Text CreateLabel(Transform parent, Font font, string text, int size, FontStyle style, Color color, Vector2 pos, Vector2 sizeDelta)
    {
        var go = new GameObject("Label");
        go.transform.SetParent(parent, false);
        var rt = go.AddComponent<RectTransform>();
        rt.anchoredPosition = pos;
        rt.sizeDelta = sizeDelta;
        var t = go.AddComponent<Text>();
        t.font = font;
        t.text = text;
        t.fontSize = size;
        t.fontStyle = style;
        t.color = color;
        t.alignment = TextAnchor.MiddleCenter;
        t.raycastTarget = false;
        return t;
    }

    private static Button CreateButton(Transform parent, Font font, string label, Vector2 pos, Vector2 sizeDelta, UnityEngine.Events.UnityAction onClick)
    {
        var go = new GameObject("Btn_" + label);
        go.transform.SetParent(parent, false);
        var rt = go.AddComponent<RectTransform>();
        rt.anchoredPosition = pos;
        rt.sizeDelta = sizeDelta;
        var img = go.AddComponent<Image>();
        img.color = ColIdle;
        var outline = go.AddComponent<Outline>();
        outline.effectColor = new Color(ColGold.r, ColGold.g, ColGold.b, 0.55f);
        outline.effectDistance = new Vector2(1f, -1f);
        var btn = go.AddComponent<Button>();
        btn.onClick.AddListener(onClick);

        var textGo = new GameObject("Text");
        textGo.transform.SetParent(go.transform, false);
        var trt = textGo.AddComponent<RectTransform>();
        trt.anchorMin = Vector2.zero;
        trt.anchorMax = Vector2.one;
        trt.offsetMin = Vector2.zero;
        trt.offsetMax = Vector2.zero;
        var t = textGo.AddComponent<Text>();
        t.font = font;
        t.text = label;
        t.fontSize = 14;
        t.fontStyle = FontStyle.Bold;
        t.color = Color.white;
        t.alignment = TextAnchor.MiddleCenter;
        t.raycastTarget = false;
        return btn;
    }
}
