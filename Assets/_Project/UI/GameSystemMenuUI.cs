using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// เมนูระบบหลักเมื่อกด [Esc] (System / Pause Menu), ป๊อปอัปแจ้งเตือนเน็ตหลุด (Disconnect Recovery Modal)
/// และป้ายสถานะการเซฟ Cloud/Local (Save Status Micro-Badge):
///   - กด [Esc] เมื่ออยู่ในฉากเกมและไม่มีหน้าต่างอื่นเปิด/เพิ่งปิดในเฟรมนี้ เพื่อเปิดเมนู
///   - รวมปุ่ม Resume, Graphics [F8], แถบปรับเสียง Master/SFX/UI/BGM (เชื่อม GameAudioManager), Unstuck, Save Now, Return to Lobby, Quit
///   - Zero OnGUI(), อัปเดตเฉพาะตอนเปิดเมนูหรือเกิด Event SaveStateChanged เพื่อคง FPS 4–10 คน
/// </summary>
public sealed class GameSystemMenuUI : MonoBehaviour
{
    public static GameSystemMenuUI Instance { get; private set; }

    private const float MenuW = 560f;
    private const float MenuH = 660f;

    public bool IsMenuOpen => _menuOpen || (InventoryUI.Instance != null && InventoryUI.Instance.IsSystemMenuTabActive);
    public bool IsDisconnectModalOpen => _disconnectOpen;
    public bool IsUsingEditableCanvas => _menuOverlay != null && _usingPrefabReferences;

    private bool _menuOpen;
    private bool _disconnectOpen;
    private bool _pushedMenuBlocker;
    private bool _pushedDisconnectBlocker;
    private bool _usingPrefabReferences;
    private bool _listenersBound;
    private Font _font;

    [Header("Editable Unity Canvas References — System Menu [Esc] (UI Team)")]
    [SerializeField] private GameObject _menuOverlay;
    [SerializeField] private Button _resumeBtn;
    [SerializeField] private Button _graphicsBtn;
    [SerializeField] private Button _unstuckBtn;
    [SerializeField] private Text _unstuckBtnText;
    [SerializeField] private Button _saveNowBtn;
    [SerializeField] private Button _returnLobbyBtn;
    [SerializeField] private Button _quitBtn;
    [SerializeField] private Text _statusFeedbackText;

    [Header("Editable Audio Settings Sliders (Linked to GameAudioManager)")]
    [SerializeField] private Slider _masterSlider;
    [SerializeField] private Slider _sfxSlider;
    [SerializeField] private Slider _uiSlider;
    [SerializeField] private Slider _bgmSlider;
    [SerializeField] private Text _masterPct;
    [SerializeField] private Text _sfxPct;
    [SerializeField] private Text _uiPct;
    [SerializeField] private Text _bgmPct;
    private bool _suppressSliderEvents;

    [Header("Editable Disconnect Recovery Modal (Linked to LobbyNetwork)")]
    [SerializeField] private GameObject _disconnectOverlay;
    [SerializeField] private Text _disconnectReasonText;
    [SerializeField] private Button _disconnectReconnectBtn;
    [SerializeField] private Button _disconnectHostNewBtn;
    [SerializeField] private Button _disconnectReturnBtn;
    private bool _isReconnecting;

    [Header("Editable Save Status Badge (Linked to PlayerSaveManager)")]
    [SerializeField] private CanvasGroup _saveBadgeGroup;
    [SerializeField] private Image _saveBadgeDot;
    [SerializeField] private Text _saveBadgeText;
    private float _saveBadgeHideAt;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        Instance = null;
    }

    public static GameSystemMenuUI EnsureExists()
    {
        if (Instance != null) return Instance;
        var existing = FindAnyObjectByType<GameSystemMenuUI>();
        if (existing != null)
        {
            Instance = existing;
            return existing;
        }

        var go = new GameObject("[GameSystemMenuUI]");
        DontDestroyOnLoad(go);
        Instance = go.AddComponent<GameSystemMenuUI>();
        return Instance;
    }

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;
        // เรียก DontDestroyOnLoad เฉพาะเมื่อเป็น Root Object (ถ้าวางใต้ TeamUI_Canvases ใน Scene จะทำงานเฉพาะฉากนั้นอย่างสะอาด)
        if (transform.parent == null)
            DontDestroyOnLoad(gameObject);

        _font = UITheme.GetFont();
        if (_menuOverlay != null)
        {
            _usingPrefabReferences = true;
            BindSerializedListeners();
            ApplyGrimoireThemeToPrefabOverlays();
            _menuOverlay.SetActive(false);
            if (_disconnectOverlay != null) _disconnectOverlay.SetActive(false);
            if (_saveBadgeGroup != null) _saveBadgeGroup.alpha = 0f;
        }
        else
        {
            BuildCanvas();
        }
        PlayerSaveManager.SaveStateChanged += OnSaveStateChanged;
    }

    private void ApplyGrimoireThemeToPrefabOverlays()
    {
        if (_saveBadgeGroup != null)
        {
            var rt = _saveBadgeGroup.GetComponent<RectTransform>();
            if (rt != null) rt.anchoredPosition = new Vector2(18f, 52f);
            var bg = _saveBadgeGroup.GetComponent<Image>();
            Sprite wood = GrimoireTheme.GetBtnWoodNormal();
            if (bg != null && wood != null)
                GrimoireTheme.ApplySliced(bg, wood, new Color(0.92f, 0.88f, 0.82f, 0.94f));
        }
        if (_disconnectOverlay != null)
        {
            var frame = _disconnectOverlay.transform.Find("DisconnectFrame")?.GetComponent<Image>();
            Sprite leather = GrimoireTheme.GetLeatherCoverSprite();
            if (frame != null && leather != null)
                GrimoireTheme.ApplySliced(frame, leather, Color.white);
            if (_disconnectReturnBtn != null)
            {
                var btnImg = _disconnectReturnBtn.GetComponent<Image>();
                if (btnImg != null) GrimoireTheme.ApplySpriteSwapWoodButton(_disconnectReturnBtn, btnImg);
            }
            if (_disconnectReconnectBtn != null)
            {
                var btnImg = _disconnectReconnectBtn.GetComponent<Image>();
                if (btnImg != null) GrimoireTheme.ApplySpriteSwapWoodButton(_disconnectReconnectBtn, btnImg);
            }
        }
    }

    /// <summary>
    /// สำหรับ Editor Prefab Builder: สร้างโครงสร้าง Canvas แบบแก้ไขได้พร้อมผูกทุกปุ่ม/Slider ไว้ใน Inspector
    /// </summary>
    public void BuildDefaultEditableHierarchy()
    {
        if (_menuOverlay != null) return;
        _font = UITheme.GetFont();
        BuildCanvas();
        _usingPrefabReferences = true;
    }

    private void BindSerializedListeners()
    {
        if (_listenersBound) return;
        _listenersBound = true;

        if (_resumeBtn != null) { _resumeBtn.onClick.RemoveAllListeners(); _resumeBtn.onClick.AddListener(() => SetMenuOpen(false)); }
        if (_graphicsBtn != null)
        {
            _graphicsBtn.onClick.RemoveAllListeners();
            _graphicsBtn.onClick.AddListener(() =>
            {
                SetMenuOpen(false, silent: true);
                if (InventoryUI.Instance != null)
                    InventoryUI.Instance.OpenToGraphicsSettingsTab();
                else
                    PerformanceSettingsUI.Instance?.SetOpen(true);
            });
        }
        if (_unstuckBtn != null)
        {
            _unstuckBtn.onClick.RemoveAllListeners();
            _unstuckBtn.onClick.AddListener(() =>
            {
                if (GameStabilityManager.EnsureExists().TryUnstuckToSafeZone(out string msg))
                    SetMenuOpen(false);
                else
                    SetMenuFeedback(msg, new Color(1f, 0.50f, 0.35f));
            });
        }
        if (_saveNowBtn != null)
        {
            _saveNowBtn.onClick.RemoveAllListeners();
            _saveNowBtn.onClick.AddListener(() =>
            {
                bool ok = PlayerSaveManager.EnsureExists().SaveNow("ManualSystemMenu");
                GameAudioManager.Play(ok ? GameSfxCue.UiClick : GameSfxCue.Warning);
                SetMenuFeedback(ok ? "Progress saved successfully!" : "Player not ready to save yet.",
                    ok ? UITheme.JadeAccent : new Color(1f, 0.50f, 0.35f));
            });
        }
        if (_returnLobbyBtn != null)
        {
            _returnLobbyBtn.onClick.RemoveAllListeners();
            _returnLobbyBtn.onClick.AddListener(() =>
            {
                GrimoireConfirmModalUI.Show(
                    GameLocalization.T("RETURN TO LOBBY?", "กลับหน้าล็อบบี้หรือไม่?"),
                    GameLocalization.T(
                        "Your hero progress will be saved automatically before leaving this realm.",
                        "ความคืบหน้าตัวละครจะถูกบันทึกอัตโนมัติก่อนออกจากโลกนี้"),
                    GameLocalization.T("Save & Leave", "บันทึกและออก"),
                    GameLocalization.T("Stay", "อยู่ต่อ"),
                    () =>
                    {
                        SetMenuOpen(false, silent: true);
                        GameStabilityManager.EnsureExists().SaveAndReturnToLobby();
                    },
                    isDanger: true);
            });
        }
        if (_quitBtn != null)
        {
            _quitBtn.onClick.RemoveAllListeners();
            _quitBtn.onClick.AddListener(() =>
            {
                GrimoireConfirmModalUI.Show(
                    GameLocalization.T("QUIT GAME?", "ออกจากเกมหรือไม่?"),
                    GameLocalization.T(
                        "Your progress will be saved before closing the game.",
                        "ระบบจะบันทึกข้อมูลให้เรียบร้อยก่อนปิดเกม"),
                    GameLocalization.T("Save & Quit", "บันทึกและปิดเกม"),
                    GameLocalization.T("Cancel", "ยกเลิก"),
                    () => GameStabilityManager.EnsureExists().SaveAndQuitGame(),
                    isDanger: true);
            });
        }
        if (_disconnectReconnectBtn != null)
        {
            _disconnectReconnectBtn.onClick.RemoveAllListeners();
            _disconnectReconnectBtn.onClick.AddListener(OnClickReconnectRetry);
        }
        if (_disconnectReturnBtn != null)
        {
            _disconnectReturnBtn.onClick.RemoveAllListeners();
            _disconnectReturnBtn.onClick.AddListener(() =>
            {
                if (_isReconnecting) return;
                HideDisconnectModal();
                GameStabilityManager.EnsureExists().SaveAndReturnToLobby();
            });
        }

        if (_masterSlider != null) { _masterSlider.onValueChanged.RemoveAllListeners(); _masterSlider.onValueChanged.AddListener(v => { if (!_suppressSliderEvents) { GameAudioManager.SetMasterVolume(v); UpdateVolumeLabels(); } }); }
        if (_sfxSlider != null) { _sfxSlider.onValueChanged.RemoveAllListeners(); _sfxSlider.onValueChanged.AddListener(v => { if (!_suppressSliderEvents) { GameAudioManager.SetSfxVolume(v); UpdateVolumeLabels(); } }); }
        if (_uiSlider != null) { _uiSlider.onValueChanged.RemoveAllListeners(); _uiSlider.onValueChanged.AddListener(v => { if (!_suppressSliderEvents) { GameAudioManager.SetUiVolume(v); UpdateVolumeLabels(); } }); }
        if (_bgmSlider != null) { _bgmSlider.onValueChanged.RemoveAllListeners(); _bgmSlider.onValueChanged.AddListener(v => { if (!_suppressSliderEvents) { GameAudioManager.SetBgmVolume(v); UpdateVolumeLabels(); } }); }
    }

    private void OnDisable()
    {
        if (_pushedMenuBlocker)
        {
            _pushedMenuBlocker = false;
            _menuOpen = false;
            if (_menuOverlay != null) _menuOverlay.SetActive(false);
            GameplayInput.PopBlocker("SystemMenuUI");
        }
        if (_pushedDisconnectBlocker)
        {
            _pushedDisconnectBlocker = false;
            _disconnectOpen = false;
            if (_disconnectOverlay != null) _disconnectOverlay.SetActive(false);
            GameplayInput.PopBlocker("DisconnectModalUI");
        }
    }

    private void OnDestroy()
    {
        PlayerSaveManager.SaveStateChanged -= OnSaveStateChanged;
        if (_pushedMenuBlocker) GameplayInput.PopBlocker("SystemMenuUI");
        if (_pushedDisconnectBlocker) GameplayInput.PopBlocker("DisconnectModalUI");
        if (Instance == this) Instance = null;
    }

    public void ResetForNewScene()
    {
        SetMenuOpen(false, silent: true);
        HideDisconnectModal();
    }

    private static bool IsInGameplayScene()
    {
        string sceneName = SceneManager.GetActiveScene().name;
        return !string.IsNullOrEmpty(sceneName) &&
               !sceneName.StartsWith("Lobby", System.StringComparison.OrdinalIgnoreCase);
    }

    private void Update()
    {
        // จางป้าย Save Status Micro-Badge เมื่อนิ่งเกิน 3.5 วินาที (Zero-GC)
        if (_saveBadgeGroup != null && _saveBadgeGroup.alpha > 0.001f && Time.unscaledTime >= _saveBadgeHideAt)
        {
            _saveBadgeGroup.alpha = Mathf.MoveTowards(_saveBadgeGroup.alpha, 0f, Time.unscaledDeltaTime * 1.4f);
        }

        if (_disconnectOpen) return;

        // อัปเดตข้อความ Cooldown บนปุ่ม Unstuck เฉพาะตอนเปิดเมนูอยู่
        if (_menuOpen)
        {
            RefreshUnstuckButtonState();
        }

        var kb = Keyboard.current;
        if (kb == null || !kb.escapeKey.wasPressedThisFrame) return;

        // หากมี UI อื่นเพิ่งใช้ [Esc] ปิดตัวเองในเฟรมนี้ ห้ามเด้ง System Menu ซ้อนเด็ดขาด!
        if (GameplayInput.WasEscapeConsumedThisFrame) return;

        if (IsMenuOpen)
        {
            GameplayInput.MarkEscapeConsumed();
            SetMenuOpen(false);
            return;
        }

        // เปิด System Menu เฉพาะเมื่ออยู่ในฉากเกมและไม่มีหน้าต่างอื่นบล็อกอยู่
        if (!IsInGameplayScene() || GameplayInput.IsBlocked) return;
        if (PlayerCombat.Local == null || !PlayerCombat.Local.IsSpawned) return;

        GameplayInput.MarkEscapeConsumed();
        SetMenuOpen(true);
    }

    public void SetMenuOpen(bool open, bool silent = false)
    {
        // เมื่อสมุด Grimoire (InventoryUI) พร้อมใช้งาน ให้เปิด/ปิดหน้า Settings & Options 2 หน้าภายในสมุดแทนกล่องแยก!
        if (InventoryUI.Instance != null && !_disconnectOpen)
        {
            if (open)
            {
                if (GameplayInput.IsBlocked) return;
                InventoryUI.Instance.OpenToSystemMenuTab();
                return;
            }
            else if (InventoryUI.Instance.IsSystemMenuTabActive)
            {
                InventoryUI.Instance.SetOpen(false);
                if (!_menuOpen) return;
            }
        }

        if (open == _menuOpen) return;
        if (open && (_disconnectOpen || GameplayInput.IsBlocked)) return;

        _menuOpen = open;
        if (_menuOverlay != null) _menuOverlay.SetActive(open);

        if (open)
        {
            EnsureEventSystem();
            if (!_pushedMenuBlocker)
            {
                GameplayInput.PushBlocker("SystemMenuUI");
                _pushedMenuBlocker = true;
            }
            SyncAudioSliders();
            RefreshUnstuckButtonState();
            SetMenuFeedback("Game paused locally — multiplayer world continues in real time.", UITheme.TextSecondary);
            if (!silent) GameAudioManager.Play(GameSfxCue.UiOpen);
        }
        else
        {
            if (_pushedMenuBlocker)
            {
                GameplayInput.PopBlocker("SystemMenuUI");
                _pushedMenuBlocker = false;
            }
            if (!silent) GameAudioManager.Play(GameSfxCue.UiClose);
        }
    }

    public void ShowDisconnectModal(string reason)
    {
        SetMenuOpen(false, silent: true);
        EnsureEventSystem();
        _disconnectOpen = true;
        _isReconnecting = false;
        EnsureDisconnectButtonsReady();

        if (_disconnectOverlay != null)
        {
            var titleTr = _disconnectOverlay.transform.Find("DisconnectFrame/Inner/Title");
            if (titleTr != null)
            {
                var titleTxt = titleTr.GetComponent<Text>();
                if (titleTxt != null)
                {
                    titleTxt.text = GameLocalization.T("CONNECTION LOST", "การเชื่อมต่อขาดหาย");
                    titleTxt.resizeTextForBestFit = true;
                    titleTxt.resizeTextMinSize = 14;
                    titleTxt.resizeTextMaxSize = 20;
                }
            }
        }
        if (_disconnectReconnectBtn != null)
        {
            _disconnectReconnectBtn.interactable = true;
            var recTxt = _disconnectReconnectBtn.GetComponentInChildren<Text>();
            if (recTxt != null)
            {
                recTxt.text = GameLocalization.T("Retry Rejoin", "ลองเข้าห้องเดิม");
                recTxt.resizeTextForBestFit = true;
                recTxt.resizeTextMinSize = 10;
                recTxt.resizeTextMaxSize = 14;
                GameLocalization.EnsureThaiVerticalSafe(recTxt);
            }
        }
        if (_disconnectHostNewBtn != null)
        {
            _disconnectHostNewBtn.interactable = true;
            var hostTxt = _disconnectHostNewBtn.GetComponentInChildren<Text>();
            if (hostTxt != null)
            {
                hostTxt.text = GameLocalization.T("Host New Room", "เปิดห้องใหม่");
                hostTxt.resizeTextForBestFit = true;
                hostTxt.resizeTextMinSize = 10;
                hostTxt.resizeTextMaxSize = 14;
                GameLocalization.EnsureThaiVerticalSafe(hostTxt);
            }
        }
        if (_disconnectReturnBtn != null)
        {
            _disconnectReturnBtn.interactable = true;
            var retTxt = _disconnectReturnBtn.GetComponentInChildren<Text>();
            if (retTxt != null)
            {
                retTxt.text = GameLocalization.T("Return Lobby", "กลับล็อบบี้");
                retTxt.resizeTextForBestFit = true;
                retTxt.resizeTextMinSize = 10;
                retTxt.resizeTextMaxSize = 14;
                GameLocalization.EnsureThaiVerticalSafe(retTxt);
            }
        }
        if (_disconnectReasonText != null)
        {
            _disconnectReasonText.resizeTextForBestFit = true;
            _disconnectReasonText.resizeTextMinSize = 10;
            _disconnectReasonText.resizeTextMaxSize = 14;
            GameLocalization.EnsureThaiVerticalSafe(_disconnectReasonText);
            string fallbackReason = GameLocalization.T("Connection to multiplayer room was lost.", "การเชื่อมต่อกับห้องมัลติเพลเยอร์ขาดหาย");
            _disconnectReasonText.text =
                $"{(string.IsNullOrEmpty(reason) ? fallbackReason : reason)}\n\n" +
                GameLocalization.T(
                    "Your inventory, Gold, and enhancements have been saved safely.\nWhen your internet returns, click Retry to resume playing or Return to Lobby.",
                    "กระเป๋า เงินทอง และระดับตีบวกของคุณถูกบันทึกไว้อย่างปลอดภัยแล้ว\nเมื่ออินเทอร์เน็ตกลับมาแล้ว กด 'ลองเชื่อมต่อใหม่' เพื่อเล่นต่อ หรือกลับหน้าห้องรวมได้ทันที");
        }
        if (_disconnectOverlay != null) _disconnectOverlay.SetActive(true);
        if (!_pushedDisconnectBlocker)
        {
            GameplayInput.PushBlocker("DisconnectModalUI");
            _pushedDisconnectBlocker = true;
        }
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
    }

    private void EnsureDisconnectButtonsReady()
    {
        if (_disconnectOverlay == null) return;
        Transform inner = _disconnectOverlay.transform.Find("DisconnectFrame/Inner");
        if (inner == null) return;

        if (_disconnectReconnectBtn == null)
        {
            Transform existing = inner.Find("ReconnectBtn");
            if (existing != null)
                _disconnectReconnectBtn = existing.GetComponent<Button>();
        }

        if (_disconnectReconnectBtn == null)
        {
            _disconnectReconnectBtn = MakeButton(inner, "ReconnectBtn", GameLocalization.T("Retry Rejoin", "ลองเข้าห้องเดิม"), 18f, 206f, 160f, 44f,
                UITheme.JadeButton, OnClickReconnectRetry);
            _disconnectReconnectBtn.onClick.RemoveAllListeners();
            _disconnectReconnectBtn.onClick.AddListener(OnClickReconnectRetry);
        }
        else
        {
            var rr = _disconnectReconnectBtn.GetComponent<RectTransform>();
            if (rr != null) Place(rr, 18f, 206f, 160f, 44f);
        }

        if (_disconnectHostNewBtn == null)
        {
            Transform existingHost = inner.Find("HostNewRoomBtn");
            if (existingHost != null)
                _disconnectHostNewBtn = existingHost.GetComponent<Button>();
        }
        if (_disconnectHostNewBtn == null)
        {
            _disconnectHostNewBtn = MakeButton(inner, "HostNewRoomBtn", GameLocalization.T("Host New Room", "เปิดห้องใหม่"), 186f, 206f, 156f, 44f,
                new Color(0.22f, 0.36f, 0.56f), OnClickHostNewRoomAfterDisconnect);
        }
        _disconnectHostNewBtn.onClick.RemoveAllListeners();
        _disconnectHostNewBtn.onClick.AddListener(OnClickHostNewRoomAfterDisconnect);

        if (_disconnectReturnBtn != null)
        {
            var rrt = _disconnectReturnBtn.GetComponent<RectTransform>();
            if (rrt != null)
                Place(rrt, 350f, 206f, 160f, 44f);
        }
    }

    private void OnClickReconnectRetry() => ExecuteDisconnectRecovery(allowCreateFallbackRoom: false);
    private void OnClickHostNewRoomAfterDisconnect() => ExecuteDisconnectRecovery(allowCreateFallbackRoom: true);

    private async void ExecuteDisconnectRecovery(bool allowCreateFallbackRoom)
    {
        if (_isReconnecting) return;
        _isReconnecting = true;
        GameAudioManager.Play(GameSfxCue.UiClick);

        if (_disconnectReconnectBtn != null) _disconnectReconnectBtn.interactable = false;
        if (_disconnectHostNewBtn != null) _disconnectHostNewBtn.interactable = false;
        if (_disconnectReturnBtn != null) _disconnectReturnBtn.interactable = false;

        var activeBtn = allowCreateFallbackRoom ? _disconnectHostNewBtn : _disconnectReconnectBtn;
        var recTxt = activeBtn != null ? activeBtn.GetComponentInChildren<Text>() : null;
        if (recTxt != null) recTxt.text = GameLocalization.T("Connecting...", "กำลังเชื่อมต่อ...");

        if (_disconnectReasonText != null)
        {
            _disconnectReasonText.text = allowCreateFallbackRoom
                ? GameLocalization.T("Creating a new room and restoring your character...", "กำลังสร้างห้องใหม่และกู้คืนข้อมูลตัวละคร...")
                : GameLocalization.T("Checking internet connection and rejoining friends' room...\nYour progress is safe.", "กำลังตรวจสอบอินเทอร์เน็ตและกลับเข้าห้องเพื่อน...\nข้อมูลตัวละครของคุณถูกบันทึกไว้ครบถ้วน");
        }

        bool ok = false;
        string statusMsg = GameLocalization.T("Connection error — please try again.", "เกิดข้อผิดพลาดในการเชื่อมต่อ — กรุณาลองใหม่");
        try
        {
            (ok, statusMsg) = await GameStabilityManager.EnsureExists().TryReconnectAfterDisconnectAsync(allowCreateFallbackRoom);
        }
        catch (System.Exception ex)
        {
            Debug.LogError($"[GameSystemMenuUI] Disconnect recovery failed: {ex.Message}");
            ok = false;
        }
        if (this == null) return;

        if (!ok)
        {
            _isReconnecting = false;
            GameAudioManager.Play(GameSfxCue.Warning);
            if (_disconnectReconnectBtn != null) _disconnectReconnectBtn.interactable = true;
            if (_disconnectHostNewBtn != null) _disconnectHostNewBtn.interactable = true;
            if (_disconnectReturnBtn != null) _disconnectReturnBtn.interactable = true;
            if (recTxt != null)
                recTxt.text = allowCreateFallbackRoom
                    ? GameLocalization.T("Host New Room", "เปิดห้องใหม่")
                    : GameLocalization.T("Retry Rejoin", "ลองเข้าห้องเดิม");
            if (_disconnectReasonText != null)
            {
                _disconnectReasonText.text =
                    $"{statusMsg}\n\n" +
                    GameLocalization.T(
                        "Your inventory, Gold, and enhancements remain saved safely.",
                        "กระเป๋า เงินทอง และระดับตีบวกของคุณยังคงถูกบันทึกไว้อย่างปลอดภัย");
            }
        }
    }

    public void HideDisconnectModal()
    {
        _disconnectOpen = false;
        if (_disconnectOverlay != null) _disconnectOverlay.SetActive(false);
        if (_pushedDisconnectBlocker)
        {
            GameplayInput.PopBlocker("DisconnectModalUI");
            _pushedDisconnectBlocker = false;
        }
    }

    private void OnSaveStateChanged(CloudSaveState state, string text)
    {
        if (_saveBadgeGroup == null || _saveBadgeText == null || _saveBadgeDot == null) return;
        if (!IsInGameplayScene()) return;

        _saveBadgeText.text = string.IsNullOrEmpty(text) ? state.ToString() : text;
        switch (state)
        {
            case CloudSaveState.Saving:
                _saveBadgeDot.color = UITheme.BrushedGoldBright;
                _saveBadgeText.color = UITheme.BrushedGoldBright;
                _saveBadgeHideAt = Time.unscaledTime + 10f;
                break;
            case CloudSaveState.CloudSaved:
                _saveBadgeDot.color = UITheme.JadeAccent;
                _saveBadgeText.color = UITheme.JadeAccent;
                _saveBadgeHideAt = Time.unscaledTime + 3.5f;
                break;
            case CloudSaveState.LocalBackupOnly:
                _saveBadgeDot.color = new Color(1.0f, 0.72f, 0.28f, 1f);
                _saveBadgeText.color = new Color(1.0f, 0.80f, 0.42f, 1f);
                _saveBadgeHideAt = Time.unscaledTime + 4.5f;
                break;
            default:
                _saveBadgeHideAt = Time.unscaledTime;
                break;
        }
        _saveBadgeGroup.alpha = 1f;
    }

    private void RefreshUnstuckButtonState()
    {
        if (_unstuckBtn == null || _unstuckBtnText == null) return;
        var player = PlayerCombat.Local;
        var mgr = GameStabilityManager.EnsureExists();
        float cd = mgr.UnstuckCooldownRemaining;

        if (player != null && player.IsInCombat)
        {
            _unstuckBtn.interactable = false;
            _unstuckBtnText.text = "Unstuck to Safe Zone  (Disabled in Combat)";
        }
        else if (cd > 0.1f)
        {
            _unstuckBtn.interactable = false;
            _unstuckBtnText.text = $"Unstuck to Safe Zone  (Cooldown {Mathf.CeilToInt(cd)}s)";
        }
        else
        {
            _unstuckBtn.interactable = true;
            _unstuckBtnText.text = "Unstuck  •  Return to Safe Zone";
        }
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
    }

    private void SetMenuFeedback(string msg, Color color)
    {
        if (_statusFeedbackText != null)
        {
            _statusFeedbackText.text = msg;
            _statusFeedbackText.color = color;
        }
    }

    // ------------------------------------------------------------------ UI Construction (Zero OnGUI)

    private void BuildCanvas()
    {
        var canvasGo = new GameObject("SystemMenuCanvas");
        canvasGo.transform.SetParent(transform, false);
        var canvas = canvasGo.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = UISortOrder.SystemMenu;
        var scaler = canvasGo.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;
        canvasGo.AddComponent<GraphicRaycaster>();

        BuildSaveStatusBadge(canvasGo.transform);
        BuildPauseMenuOverlay(canvasGo.transform);
        BuildDisconnectOverlay(canvasGo.transform);
    }

    private void BuildSaveStatusBadge(Transform canvasRoot)
    {
        Sprite woodBadge = GrimoireTheme.GetBtnWoodNormal();
        var pill = MakeImage(canvasRoot, "SaveStatusBadge", woodBadge != null ? Color.white : new Color(0.11f, 0.08f, 0.06f, 0.92f));
        if (woodBadge != null)
            GrimoireTheme.ApplySliced(pill, woodBadge, new Color(0.92f, 0.88f, 0.82f, 0.94f));
        else
            UITheme.ApplySlicedStyle(pill, new Color(0.11f, 0.08f, 0.06f, 0.92f));
        pill.raycastTarget = false;
        UITheme.AddShadow(pill.gameObject, 2f);
        var rt = pill.rectTransform;
        rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0f, 0f);
        // วางเหนือแถบ FPS มุมซ้ายล่าง (FPS อยู่ที่ y=18..44) ไม่ให้ทับกันเมื่อเปิด FPS Counter
        rt.anchoredPosition = new Vector2(18f, 52f);
        rt.sizeDelta = new Vector2(246f, 30f);

        _saveBadgeGroup = pill.gameObject.AddComponent<CanvasGroup>();
        _saveBadgeGroup.alpha = 0f;
        _saveBadgeGroup.blocksRaycasts = false;
        _saveBadgeGroup.interactable = false;

        _saveBadgeDot = MakeImage(pill.transform, "Dot", UITheme.JadeAccent);
        _saveBadgeDot.sprite = HudIcons.GetSprite("circle");
        _saveBadgeDot.raycastTarget = false;
        Place(_saveBadgeDot.rectTransform, 12f, 9f, 12f, 12f);

        _saveBadgeText = MakeLabel(pill.transform, "Text", "Cloud Saved", 12, FontStyle.Bold,
            TextAnchor.MiddleLeft, GrimoireTheme.BrassGoldBright, 30f, 3f, 206f, 24f);
        UITheme.AddOutline(_saveBadgeText.gameObject);
    }

    private void BuildPauseMenuOverlay(Transform canvasRoot)
    {
        var dim = MakeImage(canvasRoot, "SystemMenuOverlay", GrimoireTheme.DeskScrim);
        FillWithPadding(dim.rectTransform, 0f);
        _menuOverlay = dim.gameObject;

        // กรอบเมนูระบบสไตล์ปกหนังโบราณขอบทอง (LeatherCover + BgLeatherTile จากชุดที่ 1 & 5)
        var frame = MakeImage(dim.transform, "MenuFrame", Color.white);
        GrimoireTheme.ApplySliced(frame, GrimoireTheme.GetLeatherCoverSprite(), Color.white);
        UITheme.AddShadow(frame.gameObject, 5f);
        var fr = frame.rectTransform;
        fr.anchorMin = fr.anchorMax = fr.pivot = new Vector2(0.5f, 0.5f);
        fr.sizeDelta = new Vector2(MenuW, MenuH);
        fr.anchoredPosition = Vector2.zero;

        var inner = MakeImage(frame.transform, "Inner", new Color(0.75f, 0.68f, 0.62f, 0.92f));
        Sprite leatherTile = GrimoireTheme.GetBgLeatherTileSprite();
        if (leatherTile != null)
        {
            inner.sprite = leatherTile;
            inner.type = Image.Type.Simple;
        }
        else
        {
            UITheme.ApplySlicedStyle(inner, UITheme.ObsidianDeep);
        }
        FillWithPadding(inner.rectTransform, 14f);

        var header = MakeImage(inner.transform, "Header", new Color(0.10f, 0.07f, 0.05f, 0.86f));
        Place(header.rectTransform, 0f, 0f, MenuW - 28f, 52f);
        MakeLabel(header.transform, "Title", "SYSTEM MENU  •  OPTIONS & SAFETY", 16, FontStyle.Bold,
            TextAnchor.MiddleCenter, GrimoireTheme.BrassGoldBright, 12f, 8f, MenuW - 52f, 36f);

        float contentW = MenuW - 68f;
        float y = 64f;

        // 1. ปุ่ม Resume & Graphics [F8]
        _resumeBtn = MakeButton(inner.transform, "ResumeBtn", "Resume Game  [Esc]", 20f, y, contentW, 44f,
            UITheme.JadeButton, () => SetMenuOpen(false));
        y += 54f;

        _graphicsBtn = MakeButton(inner.transform, "GraphicsBtn", "Graphics & FPS Settings  [F8]", 20f, y, contentW, 42f,
            new Color(0.16f, 0.20f, 0.30f), () =>
            {
                SetMenuOpen(false, silent: true);
                if (InventoryUI.Instance != null)
                    InventoryUI.Instance.OpenToGraphicsSettingsTab();
                else
                    PerformanceSettingsUI.Instance?.SetOpen(true);
            });
        y += 54f;

        // 2. กล่องปรับระดับเสียง Audio (เชื่อมต่อ GameAudioManager พร้อมรับคลิปเสียงในอนาคต)
        var audioBox = MakeImage(inner.transform, "AudioBox", UITheme.ObsidianPanel);
        UITheme.ApplySlicedStyle(audioBox, UITheme.ObsidianPanel);
        Place(audioBox.rectTransform, 20f, y, contentW, 184f);

        MakeLabel(audioBox.transform, "AudioTitle", "AUDIO VOLUME  (Saved Automatically)", 13, FontStyle.Bold,
            TextAnchor.MiddleLeft, UITheme.BrushedGoldBright, 14f, 10f, contentW - 28f, 22f);

        BuildVolumeRow(audioBox.transform, "Master", 38f, contentW, v => { if (!_suppressSliderEvents) { GameAudioManager.SetMasterVolume(v); UpdateVolumeLabels(); } }, out _masterSlider, out _masterPct);
        BuildVolumeRow(audioBox.transform, "SFX", 70f, contentW, v => { if (!_suppressSliderEvents) { GameAudioManager.SetSfxVolume(v); UpdateVolumeLabels(); } }, out _sfxSlider, out _sfxPct);
        BuildVolumeRow(audioBox.transform, "UI", 102f, contentW, v => { if (!_suppressSliderEvents) { GameAudioManager.SetUiVolume(v); UpdateVolumeLabels(); } }, out _uiSlider, out _uiPct);
        BuildVolumeRow(audioBox.transform, "BGM", 134f, contentW, v => { if (!_suppressSliderEvents) { GameAudioManager.SetBgmVolume(v); UpdateVolumeLabels(); } }, out _bgmSlider, out _bgmPct);

        MakeLabel(audioBox.transform, "AudioNote", "Audio channels ready — drop clips into GameAudioLibrary anytime.",
            11, FontStyle.Italic, TextAnchor.MiddleLeft, UITheme.TextMuted, 14f, 160f, contentW - 28f, 18f);
        y += 196f;

        // 3. ปุ่ม Unstuck & Save Now
        _unstuckBtn = MakeButton(inner.transform, "UnstuckBtn", "Unstuck  •  Return to Safe Zone", 20f, y, contentW, 42f,
            new Color(0.56f, 0.36f, 0.14f), () => { }, out _unstuckBtnText);
        y += 52f;

        _saveNowBtn = MakeButton(inner.transform, "SaveNowBtn", "Save Progress Now  (Local + Cloud)", 20f, y, contentW, 40f,
            new Color(0.14f, 0.34f, 0.48f), () => { });
        y += 52f;

        // 4. Return to Lobby & Quit
        _returnLobbyBtn = MakeButton(inner.transform, "ReturnLobbyBtn", "Save & Return to Lobby", 20f, y, contentW, 42f,
            new Color(0.42f, 0.24f, 0.18f), () => { });
        y += 52f;

        _quitBtn = MakeButton(inner.transform, "QuitBtn", "Save & Quit Game", 20f, y, contentW, 40f,
            new Color(0.46f, 0.16f, 0.16f), () => { });
        y += 48f;

        _statusFeedbackText = MakeLabel(inner.transform, "StatusText", "", 12, FontStyle.Normal,
            TextAnchor.MiddleCenter, UITheme.TextSecondary, 20f, y, contentW, 28f);

        _menuOverlay.SetActive(false);
    }

    private void BuildDisconnectOverlay(Transform canvasRoot)
    {
        var dim = MakeImage(canvasRoot, "DisconnectOverlay", GrimoireTheme.DeskScrim);
        FillWithPadding(dim.rectTransform, 0f);
        _disconnectOverlay = dim.gameObject;

        var frame = MakeImage(dim.transform, "DisconnectFrame", Color.white);
        Sprite leather = GrimoireTheme.GetLeatherCoverSprite();
        if (leather != null)
            GrimoireTheme.ApplySliced(frame, leather, Color.white);
        else
            UITheme.ApplySlicedStyle(frame, new Color(0.88f, 0.34f, 0.24f, 1f));
        UITheme.AddShadow(frame.gameObject, 5f);
        var fr = frame.rectTransform;
        fr.anchorMin = fr.anchorMax = fr.pivot = new Vector2(0.5f, 0.5f);
        fr.sizeDelta = new Vector2(560f, 304f);
        fr.anchoredPosition = Vector2.zero;

        var inner = MakeImage(frame.transform, "Inner", Color.white);
        GrimoireTheme.ApplySliced(inner, GrimoireTheme.GetParchmentPageSprite(), Color.white);
        FillWithPadding(inner.rectTransform, 16f);

        MakeLabel(inner.transform, "Title", GameLocalization.T("CONNECTION LOST", "การเชื่อมต่อขาดหาย"), 20, FontStyle.Bold,
            TextAnchor.MiddleCenter, GrimoireTheme.InkCrimson, 18f, 14f, 492f, 36f);

        _disconnectReasonText = MakeLabel(inner.transform, "Body", "", 14, FontStyle.Bold,
            TextAnchor.MiddleCenter, GrimoireTheme.InkPrimary, 22f, 56f, 484f, 138f);

        _disconnectReconnectBtn = MakeButton(inner.transform, "ReconnectBtn", GameLocalization.T("Retry / Reconnect", "ลองเชื่อมต่อใหม่"), 22f, 206f, 232f, 44f,
            UITheme.JadeButton, () => { });

        _disconnectReturnBtn = MakeButton(inner.transform, "ReturnLobbyBtn", GameLocalization.T("Return to Lobby", "กลับสู่หน้าห้องรวม"), 272f, 206f, 232f, 44f,
            UITheme.JadeButton, () => { });

        BindSerializedListeners();
        _disconnectOverlay.SetActive(false);
    }

    private void BuildVolumeRow(Transform parent, string label, float y, float totalW,
        UnityEngine.Events.UnityAction<float> onChanged, out Slider slider, out Text pctLabel)
    {
        MakeLabel(parent, $"Lbl_{label}", label, 13, FontStyle.Bold, TextAnchor.MiddleLeft,
            UITheme.TextPrimary, 14f, y, 76f, 24f);

        var sliderGo = new GameObject($"Slider_{label}", typeof(RectTransform));
        sliderGo.transform.SetParent(parent, false);
        Place((RectTransform)sliderGo.transform, 94f, y + 4f, totalW - 166f, 16f);

        var bg = MakeImage(sliderGo.transform, "Bg", new Color(0.14f, 0.17f, 0.24f, 1f));
        FillWithPadding(bg.rectTransform, 0f);

        var fillArea = new GameObject("FillArea", typeof(RectTransform));
        fillArea.transform.SetParent(sliderGo.transform, false);
        FillWithPadding((RectTransform)fillArea.transform, 2f);

        var fill = MakeImage(fillArea.transform, "Fill", UITheme.BrushedGold);
        FillWithPadding(fill.rectTransform, 0f);

        var handleArea = new GameObject("HandleArea", typeof(RectTransform));
        handleArea.transform.SetParent(sliderGo.transform, false);
        FillWithPadding((RectTransform)handleArea.transform, 0f);

        var handle = MakeImage(handleArea.transform, "Handle", UITheme.BrushedGoldBright);
        handle.rectTransform.sizeDelta = new Vector2(14f, 22f);

        slider = sliderGo.AddComponent<Slider>();
        slider.minValue = 0f;
        slider.maxValue = 1f;
        slider.fillRect = fill.rectTransform;
        slider.handleRect = handle.rectTransform;
        slider.targetGraphic = handle;
        slider.onValueChanged.AddListener(onChanged);

        pctLabel = MakeLabel(parent, $"Pct_{label}", "100%", 12, FontStyle.Bold, TextAnchor.MiddleRight,
            UITheme.BrushedGoldBright, totalW - 66f, y, 52f, 24f);
    }

    private Button MakeButton(Transform parent, string name, string text, float x, float y, float w, float h,
        Color color, UnityEngine.Events.UnityAction onClick)
    {
        return MakeButton(parent, name, text, x, y, w, h, color, onClick, out _);
    }

    private Button MakeButton(Transform parent, string name, string text, float x, float y, float w, float h,
        Color color, UnityEngine.Events.UnityAction onClick, out Text label)
    {
        var bg = MakeImage(parent, name, Color.white);
        Place(bg.rectTransform, x, y, w, h);
        var btn = bg.gameObject.AddComponent<Button>();
        GrimoireTheme.ApplySpriteSwapWoodButton(btn, bg);
        btn.onClick.AddListener(onClick);
        label = MakeLabel(bg.transform, "Label", text, 14, FontStyle.Bold, TextAnchor.MiddleCenter,
            GrimoireTheme.WaxSealText, 8f, 0f, w - 16f, h);
        UITheme.AddShadow(label.gameObject, 1f);
        return btn;
    }

    private Image MakeImage(Transform parent, string name, Color color)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        go.transform.SetParent(parent, false);
        var img = go.GetComponent<Image>();
        img.color = color;
        return img;
    }

    private Text MakeLabel(Transform parent, string name, string content, int size, FontStyle style,
        TextAnchor align, Color color, float x, float y, float w, float h)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
        go.transform.SetParent(parent, false);
        var t = go.GetComponent<Text>();
        t.font = _font;
        t.text = content;
        t.fontSize = size;
        t.fontStyle = style;
        t.alignment = align;
        t.color = color;
        t.horizontalOverflow = HorizontalWrapMode.Wrap;
        t.verticalOverflow = VerticalWrapMode.Truncate;
        t.raycastTarget = false;
        Place(t.rectTransform, x, y, w, h);
        return t;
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

    private static void EnsureEventSystem()
    {
        if (FindAnyObjectByType<EventSystem>() != null) return;
        var es = new GameObject("EventSystem");
        es.AddComponent<EventSystem>();
        es.AddComponent<InputSystemUIInputModule>();
    }
}
