using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

/// <summary>
/// ระบบ Game Master (GM System) สำหรับควบคุมและทดสอบเกมในระหว่างเล่น:
///   - กดคีย์ลัดลับตามลำดับ "xx+_+xx" เพื่อเปิดหน้าต่างใส่รหัสผ่านยืนยันตัวตน
///   - ใช้รหัสผ่าน "2005" เพื่อปลดล็อกสิทธิ์ GM และเปิดแผงควบคุม GM Panel
///   - ความสามารถหลัก: ปรับความเร็วเดิน/วิ่ง (0.5x–15x), โหมดบิน (Fly Mode) + ทะลุกำแพง (NoClip),
///     เสกไอเทมทุกชิ้นในเกมพร้อมกำหนดจำนวนและระดับตีบวก (+0 ถึง +10), อมตะ (God Mode),
///     Stamina ไม่จำกัด, ตีทีเดียวตาย (One-Hit Kill), ไม่มีคูลดาวน์สกิล, ปรับ Time Scale,
///     เสก Gold / EXP / เลเวล / Stat Points, ปลดล็อก Waystone ทั้งหมด, วาร์ปไปทุกแคมป์/บอส/พิกัด XYZ,
///     และสังหารมอนสเตอร์รอบตัวหรือทั้งแผนที่
///   - โหลดอัตโนมัติในทุกฉากผ่าน RuntimeInitializeOnLoadMethod (ไม่ต้องลากวางเอง)
/// </summary>
[DisallowMultipleComponent]
public sealed class GMSystemManager : MonoBehaviour
{
#if UNITY_EDITOR || DEVELOPMENT_BUILD
    public static GMSystemManager Instance { get; private set; }

    private const string SecretTriggerSequence = "xx+_+xx";
    private const string GmAccessPassword = "2005";
    private const float SecretSequenceTimeoutSeconds = 5.0f;
    private const string PasswordBlockerKey = "GM_PasswordPopup";
    private const string PanelBlockerKey = "GM_ControlPanel";

    private enum GmTab
    {
        MovementAndCheats = 0,
        CharacterAndEconomy = 1,
        ItemSpawner = 2,
        TeleportAndWorld = 3
    }

    public bool IsAuthenticated { get; private set; }
    public bool IsPasswordPopupOpen => _passwordOpen;
    public bool IsControlPanelOpen => _panelOpen;

    // ---- GM Cheat State (ซิงก์อัตโนมัติไปยัง Local Player แม้เกิดใหม่/เปลี่ยนฉาก) ----
    private float _speedMultiplier = 1f;
    private bool _flyEnabled;
    private float _flySpeed = 18f;
    private bool _noClip;
    private bool _godMode;
    private bool _infiniteStamina;
    private bool _oneHitKill;
    private bool _noSkillCooldown;
    private float _gmTimeScale = 1f;
    private float _nextSkillRefreshAt;

    // ---- Secret Hotkey Detection ("xx+_+xx") ----
    private readonly StringBuilder _secretBuffer = new StringBuilder(32);
    private float _lastSecretKeyTime = -100f;
    private Keyboard _boundKeyboard;

    // ---- UI State ----
    private Font _font;
    private bool _passwordOpen;
    private bool _panelOpen;
    private bool _focusPasswordNextFrame;
    private GmTab _activeTab = GmTab.MovementAndCheats;
    private float _nextLiveStatsRefreshAt;

    // Password Modal UI
    private GameObject _passwordOverlay;
    private InputField _passwordInput;
    private Text _passwordErrorText;

    // Floating Mini GM Status Pill (แสดงเฉพาะเมื่อปลดล็อก GM แล้วและปิดหน้าต่างหลัก)
    private GameObject _miniBadgeRoot;
    private Text _miniBadgeText;

    // Main GM Control Panel UI
    private GameObject _panelOverlay;
    private readonly Button[] _tabButtons = new Button[4];
    private readonly GameObject[] _tabPages = new GameObject[4];
    private Text _panelStatusFooterText;

    // Tab 1: Movement & Cheats UI refs
    private Slider _speedSlider;
    private Text _speedValueText;
    private Slider _flySpeedSlider;
    private Text _flySpeedValueText;
    private Button _flyToggleBtn;
    private Text _flyToggleLabel;
    private Button _noClipToggleBtn;
    private Text _noClipToggleLabel;
    private Button _godToggleBtn;
    private Text _godToggleLabel;
    private Button _infStaToggleBtn;
    private Text _infStaToggleLabel;
    private Button _oneHitToggleBtn;
    private Text _oneHitToggleLabel;
    private Button _noCdToggleBtn;
    private Text _noCdToggleLabel;
    private Text _timeScaleLabel;
    private bool _suppressSliderCallbacks;

    // Tab 2: Character & Economy UI refs
    private Text _liveStatsText;

    // Tab 3: Item Spawner UI refs
    private ItemType? _itemFilter;
    private int _spawnQuantity = 1;
    private int _spawnEnhanceLevel = 0;
    private string _itemSearchQuery = string.Empty;
    private InputField _itemSearchInput;
    private Text _spawnQtyStatusText;
    private Text _spawnEnhStatusText;
    private RectTransform _itemListContent;
    private readonly List<Button> _itemFilterButtons = new List<Button>();
    private readonly List<ItemType?> _itemFilterTypes = new List<ItemType?>();

    // Tab 4: Teleport & World UI refs
    private RectTransform _teleportListContent;
    private InputField _tpXInput;
    private InputField _tpYInput;
    private InputField _tpZInput;

    // ------------------------------------------------------------------ Bootstrap & Lifecycle

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        Instance = null;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Bootstrap()
    {
        EnsureExists();
    }

    public static GMSystemManager EnsureExists()
    {
        if (Instance != null) return Instance;
        var existing = FindAnyObjectByType<GMSystemManager>();
        if (existing != null)
        {
            Instance = existing;
            return existing;
        }

        var go = new GameObject("[GMSystemManager]");
        DontDestroyOnLoad(go);
        Instance = go.AddComponent<GMSystemManager>();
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
        if (transform.parent == null)
            DontDestroyOnLoad(gameObject);

        _font = UITheme.GetFont();
        BuildCanvasUi();
        BindKeyboardTextInput();
    }

    private void OnDestroy()
    {
        UnbindKeyboardTextInput();
        GameplayInput.PopBlocker(PasswordBlockerKey);
        GameplayInput.PopBlocker(PanelBlockerKey);
        if (Mathf.Abs(Time.timeScale - 1f) > 0.001f)
            Time.timeScale = 1f;
        if (Instance == this) Instance = null;
    }

    private void BindKeyboardTextInput()
    {
        var kb = Keyboard.current;
        if (kb == _boundKeyboard) return;
        UnbindKeyboardTextInput();
        if (kb != null)
        {
            kb.onTextInput += OnKeyboardTextInput;
            _boundKeyboard = kb;
        }
    }

    private void UnbindKeyboardTextInput()
    {
        if (_boundKeyboard != null)
        {
            _boundKeyboard.onTextInput -= OnKeyboardTextInput;
            _boundKeyboard = null;
        }
    }

    private void Update()
    {
        BindKeyboardTextInput();

        var kb = Keyboard.current;

        if (_focusPasswordNextFrame && _passwordOpen && _passwordInput != null)
        {
            _focusPasswordNextFrame = false;
            _passwordInput.text = string.Empty;
            EnsureEventSystemExists();
            if (EventSystem.current != null)
                EventSystem.current.SetSelectedGameObject(_passwordInput.gameObject);
            _passwordInput.ActivateInputField();
            _passwordInput.MoveTextEnd(false);
        }

        if (kb != null)
        {
            if (_passwordOpen)
            {
                if (kb.escapeKey.wasPressedThisFrame)
                {
                    ClosePasswordPopup();
                    GameplayInput.MarkEscapeConsumed();
                }
                else if (kb.enterKey.wasPressedThisFrame || kb.numpadEnterKey.wasPressedThisFrame)
                {
                    SubmitPassword();
                }
            }
            else if (_panelOpen)
            {
                if (kb.escapeKey.wasPressedThisFrame)
                {
                    CloseControlPanel();
                    GameplayInput.MarkEscapeConsumed();
                }
            }
        }

        if (IsAuthenticated)
        {
            ApplyGmCheatsToLocalPlayer();

            if (_panelOpen && _activeTab == GmTab.CharacterAndEconomy && Time.unscaledTime >= _nextLiveStatsRefreshAt)
            {
                _nextLiveStatsRefreshAt = Time.unscaledTime + 0.25f;
                RefreshLiveStatsReadout();
            }
        }
    }

    // ------------------------------------------------------------------ Secret Hotkey ("xx+_+xx")

    private void OnKeyboardTextInput(char c)
    {
        if (_passwordOpen) return;
        if (IsAnyTextFieldFocused()) return;
        if (CoopChatUI.Instance != null && CoopChatUI.Instance.IsTyping) return;

        // ตัดอักขระควบคุมออก
        if (char.IsControl(c)) return;

        float now = Time.unscaledTime;
        if (now - _lastSecretKeyTime > SecretSequenceTimeoutSeconds)
            _secretBuffer.Clear();
        _lastSecretKeyTime = now;

        char normalized = NormalizeSecretChar(c);
        _secretBuffer.Append(normalized);

        if (_secretBuffer.Length > 24)
            _secretBuffer.Remove(0, _secretBuffer.Length - 24);

        if (EndsWithSecretSequence(_secretBuffer, SecretTriggerSequence))
        {
            _secretBuffer.Clear();
            OnSecretTriggerMatched();
        }
    }

    /// <summary>
    /// รองรับทั้งแป้นพิมพ์อังกฤษ (ตัวเล็ก/ตัวใหญ่) และกรณีลืมสลับภาษาจากแป้นพิมพ์ไทย (ป=x, ๙=+, ๘=_)
    /// </summary>
    private static char NormalizeSecretChar(char c)
    {
        return c switch
        {
            'X' => 'x',
            'ป' => 'x',
            '๙' => '+',
            '๘' => '_',
            _ => char.ToLowerInvariant(c)
        };
    }

    private static bool EndsWithSecretSequence(StringBuilder buffer, string target)
    {
        int tLen = target.Length;
        if (buffer.Length < tLen) return false;
        int offset = buffer.Length - tLen;
        for (int i = 0; i < tLen; i++)
        {
            if (buffer[offset + i] != target[i]) return false;
        }
        return true;
    }

    private bool IsAnyTextFieldFocused()
    {
        var es = EventSystem.current;
        if (es == null || es.currentSelectedGameObject == null) return false;
        var go = es.currentSelectedGameObject;
        if (go.GetComponent<InputField>() is InputField legacy && legacy.isFocused) return true;
        if (go.GetComponent<TMP_InputField>() is TMP_InputField tmp && tmp.isFocused) return true;
        return false;
    }

    private void OnSecretTriggerMatched()
    {
        EnsureEventSystemExists();
        if (!IsAuthenticated)
        {
            OpenPasswordPopup();
        }
        else
        {
            if (_panelOpen) CloseControlPanel();
            else OpenControlPanel();
        }
    }

    private static void EnsureEventSystemExists()
    {
        if (EventSystem.current != null) return;
        var existing = FindAnyObjectByType<EventSystem>();
        if (existing != null) return;

        var esGo = new GameObject("EventSystem");
        esGo.AddComponent<EventSystem>();
        esGo.AddComponent<InputSystemUIInputModule>();
    }

    // ------------------------------------------------------------------ Password Popup ("2005")

    public void OpenPasswordPopup()
    {
        if (_passwordOverlay == null) return;
        EnsureEventSystemExists();
        _passwordOpen = true;
        _passwordOverlay.SetActive(true);
        UIModalAnimator.PlayOpen(_passwordOverlay.transform.GetChild(0).gameObject);
        GameplayInput.PushBlocker(PasswordBlockerKey);
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;

        if (_passwordErrorText != null) _passwordErrorText.text = string.Empty;
        if (_passwordInput != null) _passwordInput.text = string.Empty;
        _focusPasswordNextFrame = true;
    }

    public void ClosePasswordPopup()
    {
        if (!_passwordOpen) return;
        _passwordOpen = false;
        _focusPasswordNextFrame = false;
        if (_passwordOverlay != null) _passwordOverlay.SetActive(false);
        GameplayInput.PopBlocker(PasswordBlockerKey);
        if (EventSystem.current != null)
            EventSystem.current.SetSelectedGameObject(null);
    }

    private void SubmitPassword()
    {
        string entered = _passwordInput != null ? _passwordInput.text.Trim() : string.Empty;
        if (entered == GmAccessPassword)
        {
            IsAuthenticated = true;
            ClosePasswordPopup();
            ShowToast("[GM] ยืนยันรหัสผ่านสำเร็จ — เปิดใช้งานระบบ GM แล้ว", UITheme.JadeAccent);
            UpdateMiniBadge();
            OpenControlPanel();
        }
        else
        {
            if (_passwordErrorText != null)
                _passwordErrorText.text = "รหัสผ่านไม่ถูกต้อง! กรุณาลองใหม่อีกครั้ง";
            if (_passwordInput != null)
            {
                _passwordInput.text = string.Empty;
                _passwordInput.ActivateInputField();
            }
        }
    }

    // ------------------------------------------------------------------ GM Control Panel Open/Close

    public void OpenControlPanel()
    {
        if (!IsAuthenticated || _panelOverlay == null) return;
        EnsureEventSystemExists();
        _panelOpen = true;
        _panelOverlay.SetActive(true);
        UIModalAnimator.PlayOpen(_panelOverlay.transform.GetChild(0).gameObject);
        GameplayInput.PushBlocker(PanelBlockerKey);
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;

        RefreshAllControlWidgets();
        SelectTab(_activeTab);
        UpdateMiniBadge();
    }

    public void CloseControlPanel()
    {
        if (!_panelOpen) return;
        _panelOpen = false;
        if (_panelOverlay != null) _panelOverlay.SetActive(false);
        GameplayInput.PopBlocker(PanelBlockerKey);
        if (EventSystem.current != null)
            EventSystem.current.SetSelectedGameObject(null);
        UpdateMiniBadge();
    }

    private void SelectTab(GmTab tab)
    {
        _activeTab = tab;
        for (int i = 0; i < _tabPages.Length; i++)
        {
            bool active = i == (int)tab;
            if (_tabPages[i] != null) _tabPages[i].SetActive(active);
            if (_tabButtons[i] != null)
            {
                if (active) UITheme.ApplyGoldButtonStyle(_tabButtons[i]);
                else UITheme.ApplyObsidianButtonStyle(_tabButtons[i]);
            }
        }

        if (tab == GmTab.CharacterAndEconomy)
            RefreshLiveStatsReadout();
        else if (tab == GmTab.ItemSpawner)
            RebuildItemSpawnerList();
        else if (tab == GmTab.TeleportAndWorld)
            RebuildTeleportList();
    }

    // ------------------------------------------------------------------ GM Gameplay Sync & Actions

    private void ApplyGmCheatsToLocalPlayer()
    {
        var capsule = PlayerCapsule.Local;
        if (capsule != null)
        {
            capsule.GmSpeedMultiplier = _speedMultiplier;
            capsule.GmFlyEnabled = _flyEnabled;
            capsule.GmFlySpeed = _flySpeed;
            capsule.GmNoClip = _noClip;
        }

        var combat = PlayerCombat.Local;
        if (combat != null)
        {
            combat.GmGodMode = _godMode;
            combat.GmInfiniteStamina = _infiniteStamina;
            combat.GmOneHitKill = _oneHitKill;
        }

        if (_noSkillCooldown && Time.unscaledTime >= _nextSkillRefreshAt)
        {
            _nextSkillRefreshAt = Time.unscaledTime + 0.15f;
            var skillCtrl = PlayerSkillController.Local;
            if (skillCtrl != null)
            {
                skillCtrl.ResetCooldownsForTest();
                skillCtrl.SetValorForTest(AureliaSkillCatalog.MaxValor);
            }
        }
    }

    private void SetSpeedMultiplier(float mult)
    {
        _speedMultiplier = Mathf.Clamp(mult, 0.5f, 15f);
        if (PlayerCapsule.Local != null)
            PlayerCapsule.Local.GmSpeedMultiplier = _speedMultiplier;

        _suppressSliderCallbacks = true;
        if (_speedSlider != null) _speedSlider.value = _speedMultiplier;
        if (_speedValueText != null) _speedValueText.text = $"{_speedMultiplier:0.0}x";
        _suppressSliderCallbacks = false;

        UpdateMiniBadge();
        SetFooterStatus($"ปรับความเร็วเคลื่อนที่เป็น {_speedMultiplier:0.0}x");
    }

    private void SetFlySpeed(float speed)
    {
        _flySpeed = Mathf.Clamp(speed, 5f, 60f);
        if (PlayerCapsule.Local != null)
            PlayerCapsule.Local.GmFlySpeed = _flySpeed;

        _suppressSliderCallbacks = true;
        if (_flySpeedSlider != null) _flySpeedSlider.value = _flySpeed;
        if (_flySpeedValueText != null) _flySpeedValueText.text = $"{_flySpeed:0} m/s";
        _suppressSliderCallbacks = false;

        SetFooterStatus($"ปรับความเร็วบินเป็น {_flySpeed:0} m/s");
    }

    private void SetFlyEnabled(bool enabled)
    {
        _flyEnabled = enabled;
        if (!_flyEnabled) _noClip = false;
        if (PlayerCapsule.Local != null)
        {
            PlayerCapsule.Local.GmFlyEnabled = _flyEnabled;
            PlayerCapsule.Local.GmNoClip = _noClip;
        }
        RefreshToggleVisuals();
        UpdateMiniBadge();
        SetFooterStatus(_flyEnabled
            ? "เปิดโหมดบินแล้ว (WASD บิน / Space ขึ้น / Ctrl หรือ C ลง / Shift เร่ง)"
            : "ปิดโหมดบินแล้ว");
    }

    private void SetNoClipEnabled(bool enabled)
    {
        _noClip = enabled;
        if (_noClip && !_flyEnabled) _flyEnabled = true;
        if (PlayerCapsule.Local != null)
        {
            PlayerCapsule.Local.GmFlyEnabled = _flyEnabled;
            PlayerCapsule.Local.GmNoClip = _noClip;
        }
        RefreshToggleVisuals();
        UpdateMiniBadge();
        SetFooterStatus(_noClip ? "เปิด NoClip ทะลุสิ่งกีดขวาง + โหมดบินแล้ว" : "ปิด NoClip แล้ว");
    }

    private void SetGodMode(bool enabled)
    {
        _godMode = enabled;
        if (PlayerCombat.Local != null) PlayerCombat.Local.GmGodMode = _godMode;
        RefreshToggleVisuals();
        UpdateMiniBadge();
        SetFooterStatus(_godMode ? "เปิดโหมดอมตะ (God Mode) แล้ว" : "ปิดโหมดอมตะแล้ว");
    }

    private void SetInfiniteStamina(bool enabled)
    {
        _infiniteStamina = enabled;
        if (PlayerCombat.Local != null) PlayerCombat.Local.GmInfiniteStamina = _infiniteStamina;
        RefreshToggleVisuals();
        UpdateMiniBadge();
        SetFooterStatus(_infiniteStamina ? "เปิด Stamina ไม่จำกัดแล้ว" : "ปิด Stamina ไม่จำกัดแล้ว");
    }

    private void SetOneHitKill(bool enabled)
    {
        _oneHitKill = enabled;
        if (PlayerCombat.Local != null) PlayerCombat.Local.GmOneHitKill = _oneHitKill;
        RefreshToggleVisuals();
        UpdateMiniBadge();
        SetFooterStatus(_oneHitKill ? "เปิด One-Hit Kill (ตีทีเดียวตาย) แล้ว" : "ปิด One-Hit Kill แล้ว");
    }

    private void SetNoSkillCooldown(bool enabled)
    {
        _noSkillCooldown = enabled;
        if (_noSkillCooldown && PlayerSkillController.Local != null)
        {
            PlayerSkillController.Local.ResetCooldownsForTest();
            PlayerSkillController.Local.SetValorForTest(AureliaSkillCatalog.MaxValor);
        }
        RefreshToggleVisuals();
        UpdateMiniBadge();
        SetFooterStatus(_noSkillCooldown ? "เปิด ไม่มีคูลดาวน์สกิล + Valor เต็มแล้ว" : "ปิด ไม่มีคูลดาวน์สกิลแล้ว");
    }

    private void SetTimeScale(float scale)
    {
        _gmTimeScale = Mathf.Clamp(scale, 0.1f, 3f);
        Time.timeScale = _gmTimeScale;
        if (_timeScaleLabel != null)
            _timeScaleLabel.text = $"ความเร็วเวลาเกม (Time Scale): {_gmTimeScale:0.00}x";
        SetFooterStatus($"ปรับความเร็วเวลาเกมเป็น {_gmTimeScale:0.00}x");
    }

    private void DoFullHeal()
    {
        var combat = PlayerCombat.Local;
        if (combat == null)
        {
            SetFooterStatus("ไม่พบตัวละครผู้เล่นในฉากนี้");
            return;
        }
        combat.GmFullRestore();
        ShowToast("[GM] ฟื้นฟู HP & Stamina เต็ม 100%", UITheme.JadeAccent);
        SetFooterStatus("ฟื้นฟู HP และ Stamina เต็มแล้ว");
        RefreshLiveStatsReadout();
    }

    private void DoReviveSelf()
    {
        var combat = PlayerCombat.Local;
        if (combat == null)
        {
            SetFooterStatus("ไม่พบตัวละครผู้เล่นในฉากนี้");
            return;
        }
        combat.GmReviveSelf();
        ShowToast("[GM] ชุบชีวิตตัวละครสำเร็จ!", UITheme.JadeAccent);
        SetFooterStatus("ชุบชีวิตตัวละครแล้ว");
        RefreshLiveStatsReadout();
    }

    private void DoAddGold(int amount)
    {
        var combat = PlayerCombat.Local;
        if (combat == null)
        {
            SetFooterStatus("ไม่พบตัวละครผู้เล่นในฉากนี้");
            return;
        }
        combat.AddGold(amount, "GM");
        ShowToast($"[GM] เสกเงิน +{amount:N0} Gold", UITheme.BrushedGoldBright);
        SetFooterStatus($"เพิ่มเงิน +{amount:N0} Gold สำเร็จ");
        RefreshLiveStatsReadout();
    }

    private void DoAddLevels(int delta)
    {
        var combat = PlayerCombat.Local;
        if (combat == null)
        {
            SetFooterStatus("ไม่พบตัวละครผู้เล่นในฉากนี้");
            return;
        }
        int target = Mathf.Clamp(combat.ClampedLevel + delta, 1, PlayerCombat.MaxLevel);
        combat.GmSetLevel(target);
        ShowToast($"[GM] ปรับเลเวลเป็น Lv.{target}", UITheme.ExpAmber);
        SetFooterStatus($"ปรับเลเวลเป็น Lv.{target} สำเร็จ");
        RefreshLiveStatsReadout();
    }

    private void DoSetMaxLevel()
    {
        var combat = PlayerCombat.Local;
        if (combat == null)
        {
            SetFooterStatus("ไม่พบตัวละครผู้เล่นในฉากนี้");
            return;
        }
        combat.GmSetLevel(PlayerCombat.MaxLevel);
        ShowToast($"[GM] ปรับเลเวลสูงสุด Lv.{PlayerCombat.MaxLevel}!", UITheme.BrushedGoldBright);
        SetFooterStatus($"ปรับเลเวลเป็น Lv.{PlayerCombat.MaxLevel} (MAX) สำเร็จ");
        RefreshLiveStatsReadout();
    }

    private void DoAddExp(int amount)
    {
        var combat = PlayerCombat.Local;
        if (combat == null)
        {
            SetFooterStatus("ไม่พบตัวละครผู้เล่นในฉากนี้");
            return;
        }
        combat.AddExperience(amount);
        ShowToast($"[GM] เพิ่ม +{amount:N0} EXP", UITheme.ExpAmber);
        SetFooterStatus($"เพิ่ม +{amount:N0} EXP สำเร็จ");
        RefreshLiveStatsReadout();
    }

    private void DoAddStatPoints(int amount)
    {
        var combat = PlayerCombat.Local;
        if (combat == null)
        {
            SetFooterStatus("ไม่พบตัวละครผู้เล่นในฉากนี้");
            return;
        }
        combat.GmAddStatPoints(amount);
        ShowToast($"[GM] เพิ่ม +{amount} Stat Points", UITheme.JadeAccent);
        SetFooterStatus($"เพิ่ม +{amount} Stat Points สำเร็จ");
        RefreshLiveStatsReadout();
    }

    private void DoUnlockAllWaystones()
    {
        int unlocked = 0;
        for (int i = 0; i < TeleportWaystone.All.Count; i++)
        {
            var ws = TeleportWaystone.All[i];
            if (ws == null) continue;
            if (TeleportWaystone.UnlockWaystone(ws.WaystoneId, saveImmediately: false))
                unlocked++;
        }
        PlayerSaveManager.RequestAutoSave("GM_UnlockAllWaystones");
        ShowToast($"[GM] ปลดล็อกหินวาร์ปทั้งหมดแล้ว (+{unlocked} จุด)", UITheme.StaminaCyan);
        SetFooterStatus($"ปลดล็อก Waystone ทั้งหมด ({TeleportWaystone.All.Count} จุด)");
    }

    private void DoForceSave()
    {
        if (PlayerSaveManager.Instance != null)
        {
            PlayerSaveManager.Instance.SaveNow("GM_ManualSave");
            ShowToast("[GM] บันทึกข้อมูลเซฟสำเร็จ!", UITheme.JadeAccent);
            SetFooterStatus("บันทึกข้อมูลเซฟเรียบร้อยแล้ว");
        }
        else
        {
            SetFooterStatus("ไม่พบระบบ PlayerSaveManager ในฉากนี้");
        }
    }

    private void DoSpawnItem(ItemData item, int qty, int enhanceLevel)
    {
        var inv = InventoryManager.Local;
        if (inv == null)
        {
            SetFooterStatus("ไม่พบกระเป๋า InventoryManager.Local (เข้าฉากเกมก่อน)");
            return;
        }
        if (item == null) return;

        int enh = item.IsEquippable ? Mathf.Clamp(enhanceLevel, 0, EnhancementSystem.MaxEnhancementLevel) : 0;
        int actualQty = Mathf.Max(1, qty);
        int leftover = inv.AddItem(item, actualQty, enh);
        int added = actualQty - leftover;

        if (added > 0)
        {
            string enhTag = enh > 0 ? $" +{enh}" : string.Empty;
            ShowToast($"[GM] เสก {item.displayName}{enhTag} x{added}", ItemData.GetTierColor(item.tier));
            SetFooterStatus($"เสก {item.displayName}{enhTag} x{added} เข้ากระเป๋าแล้ว" + (leftover > 0 ? $" (กระเป๋าเต็ม เหลือ {leftover})" : ""));
        }
        else
        {
            SetFooterStatus("กระเป๋าเต็ม! ไม่สามารถเสกไอเทมเพิ่มได้");
        }
    }

    private void DoSpawnLegendarySet()
    {
        string[] ids =
        {
            "sovereign_greatsword_shard",
            "dragonscale_bulwark",
            "dragon_slayer_relic",
            "sovereign_war_greaves"
        };
        int count = 0;
        for (int i = 0; i < ids.Length; i++)
        {
            var item = ItemRegistry.Get(ids[i]);
            if (item != null && InventoryManager.Local != null)
            {
                if (InventoryManager.Local.AddItem(item, 1, 10) == 0)
                    count++;
            }
        }
        ShowToast($"[GM] เสกชุด Legendary +10 ({count}/4 ชิ้น)", ItemData.GetTierColor(ItemTier.Legendary));
        SetFooterStatus($"เสกชุด Legendary +10 เข้ากระเป๋า {count}/4 ชิ้น");
    }

    private void DoSpawnConsumablePack()
    {
        string[] ids = { "health_potion", "stamina_elixir", "reinforced_greatsword_oil" };
        for (int i = 0; i < ids.Length; i++)
        {
            var item = ItemRegistry.Get(ids[i]);
            if (item != null && InventoryManager.Local != null)
                InventoryManager.Local.AddItem(item, 10, 0);
        }
        ShowToast("[GM] เสกยาเลือด + Stamina + น้ำมันดาบ อย่างละ x10", UITheme.JadeAccent);
        SetFooterStatus("เสกชุดยาและบัฟอย่างละ x10 เข้ากระเป๋าแล้ว");
    }

    private void DoTeleportTo(Vector3 targetPos, string label)
    {
        var capsule = PlayerCapsule.Local;
        var combat = PlayerCombat.Local;
        bool ok;
        if (capsule != null)
        {
            ok = capsule.TeleportCharacter(targetPos, bypassCooldown: false);
        }
        else if (combat != null)
        {
            ok = combat.TeleportTo(targetPos, bypassCooldown: false);
        }
        else
        {
            SetFooterStatus("ไม่พบตัวละครผู้เล่นสำหรับวาร์ป");
            return;
        }

        if (!ok)
        {
            SetFooterStatus("กำลังวาร์ป กรุณารอสักครู่ก่อนกดซ้ำ...");
            return;
        }

        ShowToast($"[GM] วาร์ปไปยัง {label}", UITheme.StaminaCyan);
        SetFooterStatus($"วาร์ปไปยัง {label} ({targetPos.x:0.0}, {targetPos.y:0.0}, {targetPos.z:0.0})");
        SyncCoordsFromPlayer();
    }

    private void DoKillEnemies(float maxDistanceMeters)
    {
        var local = PlayerCombat.Local;
        Vector3 origin = local != null ? local.transform.position : Vector3.zero;
        int killed = 0;

        for (int i = EnemyNPC.All.Count - 1; i >= 0; i--)
        {
            var npc = EnemyNPC.All[i];
            if (npc == null || !npc.IsSpawned || !npc.IsAlive) continue;
            if (maxDistanceMeters > 0f && local != null)
            {
                float d = Vector3.Distance(origin, npc.transform.position);
                if (d > maxDistanceMeters) continue;
            }
            npc.RPC_GmInstantKill();
            killed++;
        }

        string scope = maxDistanceMeters > 0f ? $"ในระยะ {maxDistanceMeters:0}m" : "ทั้งแผนที่";
        ShowToast($"[GM] สังหารศัตรู {killed} ตัว ({scope})", UITheme.CrimsonDanger);
        SetFooterStatus($"สังหารศัตรู{scope}สำเร็จ {killed} ตัว");
    }

    private void DoForceRespawnAllZones()
    {
        int count = 0;
        for (int i = 0; i < MonsterSpawnZone.All.Count; i++)
        {
            var z = MonsterSpawnZone.All[i];
            if (z != null && z.TryForceInstantRespawn())
                count++;
        }
        ShowToast($"[GM] สั่งเกิดใหม่ทุกแคมป์และบอสทันที ({count} โซน)", UITheme.StaminaCyan);
        SetFooterStatus($"รีเซ็ตเวลาเกิดใหม่ทุกแคมป์เรียบร้อย ({count} โซน)");
    }

    private void DoFillValorAndResetCooldowns()
    {
        var skillCtrl = PlayerSkillController.Local;
        if (skillCtrl == null)
        {
            SetFooterStatus("ไม่พบ PlayerSkillController ของตัวละคร");
            return;
        }
        skillCtrl.ResetCooldownsForTest();
        skillCtrl.SetValorForTest(AureliaSkillCatalog.MaxValor);
        ShowToast("[GM] เติม Valor/Resonance เต็ม 100% + รีเซ็ตคูลดาวน์แล้ว!", UITheme.BrushedGoldBright);
        SetFooterStatus("เติมพลัง Valor เต็มพิกัดและรีเซ็ตคูลดาวน์ [Q]/[X] แล้ว");
        RefreshLiveStatsReadout();
    }

    private void ResetAllGmCheats()
    {
        _speedMultiplier = 1f;
        _flyEnabled = false;
        _flySpeed = 18f;
        _noClip = false;
        _godMode = false;
        _infiniteStamina = false;
        _oneHitKill = false;
        _noSkillCooldown = false;
        _gmTimeScale = 1f;
        Time.timeScale = 1f;

        ApplyGmCheatsToLocalPlayer();
        RefreshAllControlWidgets();
        UpdateMiniBadge();
        ShowToast("[GM] รีเซ็ตค่า GM ทั้งหมดกลับเป็นปกติแล้ว", UITheme.TextSecondary);
        SetFooterStatus("รีเซ็ตค่า GM ทั้งหมดกลับสู่ค่าเริ่มต้นแล้ว");
    }

    private void LockGmSession()
    {
        ResetAllGmCheats();
        IsAuthenticated = false;
        CloseControlPanel();
        UpdateMiniBadge();
        ShowToast("[GM] ล็อกระบบ GM แล้ว (พิมพ์ xx+_+xx และรหัส 2005 เพื่อเปิดใหม่)", UITheme.BrushedGold);
    }

    // ------------------------------------------------------------------ UI Building

    private void BuildCanvasUi()
    {
        var canvasGo = new GameObject("GMSystemCanvas");
        canvasGo.transform.SetParent(transform, false);
        UITheme.ConfigureCanvas(canvasGo, UISortOrder.GmModal, addRaycaster: true);

        BuildMiniBadge(canvasGo.transform);
        BuildPasswordPopup(canvasGo.transform);
        BuildControlPanel(canvasGo.transform);
    }

    private void BuildMiniBadge(Transform canvasParent)
    {
        _miniBadgeRoot = new GameObject("GM_MiniBadge", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Button));
        _miniBadgeRoot.transform.SetParent(canvasParent, false);
        var rt = (RectTransform)_miniBadgeRoot.transform;
        rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 1f);
        rt.anchoredPosition = new Vector2(0f, -12f);
        rt.sizeDelta = new Vector2(360f, 30f);

        var bg = _miniBadgeRoot.GetComponent<Image>();
        UITheme.ApplySlicedStyle(bg, Color.white);

        var border = CreateChildImage(_miniBadgeRoot.transform, "Border", Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
        UITheme.ApplyDoubleGoldBorder(border, UITheme.BrushedGold);

        var btn = _miniBadgeRoot.GetComponent<Button>();
        UITheme.ApplyButtonColors(
            btn,
            normal: new Color(0.08f, 0.10f, 0.14f, 0.90f),
            hover: new Color(0.14f, 0.18f, 0.25f, 0.96f),
            pressed: new Color(0.05f, 0.06f, 0.10f, 0.96f),
            disabled: UITheme.ObsidianSlot);
        btn.onClick.AddListener(OpenControlPanel);

        _miniBadgeText = CreateText(_miniBadgeRoot.transform, "Label", "GM MODE ACTIVE  •  คลิกเพื่อเปิดแผง GM", 13, FontStyle.Bold, UITheme.BrushedGoldBright, TextAnchor.MiddleCenter);
        StretchFill(_miniBadgeText.rectTransform, 8f, 2f);
        _miniBadgeText.raycastTarget = false;

        _miniBadgeRoot.SetActive(false);
    }

    private void BuildPasswordPopup(Transform canvasParent)
    {
        _passwordOverlay = new GameObject("GM_PasswordOverlay", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        _passwordOverlay.transform.SetParent(canvasParent, false);
        StretchFill((RectTransform)_passwordOverlay.transform, 0f, 0f);
        _passwordOverlay.GetComponent<Image>().color = UITheme.ModalScrim;

        var card = new GameObject("PasswordCard", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        card.transform.SetParent(_passwordOverlay.transform, false);
        var crt = (RectTransform)card.transform;
        crt.anchorMin = crt.anchorMax = crt.pivot = new Vector2(0.5f, 0.5f);
        crt.sizeDelta = new Vector2(460f, 275f);
        UITheme.ApplySlicedStyle(card.GetComponent<Image>(), UITheme.ObsidianDeep);

        var border = CreateChildImage(card.transform, "GoldBorder", Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
        UITheme.ApplyDoubleGoldBorder(border, UITheme.BrushedGold);

        // Header bar
        var header = CreateChildImage(card.transform, "HeaderBg", new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(8f, -54f), new Vector2(-8f, -8f));
        header.color = UITheme.ObsidianHeader;

        var title = CreateText(header.transform, "Title", "GM AUTHENTICATION  •  ยืนยันรหัสผู้ดูแล", 18, FontStyle.Bold, UITheme.BrushedGoldBright, TextAnchor.MiddleCenter);
        StretchFill(title.rectTransform, 10f, 4f);

        var sub = CreateText(card.transform, "Subtitle", "กรุณากรอกรหัสผ่านเพื่อเปิดใช้งานฟังก์ชัน GM ในเกม", 14, FontStyle.Normal, UITheme.TextSecondary, TextAnchor.MiddleCenter);
        PlaceRect(sub.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, -76f), new Vector2(420f, 28f));

        // Password InputField
        _passwordInput = CreateInputField(card.transform, "PasswordInput", "ใส่รหัสผ่าน...", 400f, 44f, isPassword: true);
        PlaceRect((RectTransform)_passwordInput.transform, new Vector2(0.5f, 1f), new Vector2(0f, -124f), new Vector2(380f, 44f));

        // Error label
        _passwordErrorText = CreateText(card.transform, "ErrorText", string.Empty, 13, FontStyle.Bold, UITheme.CrimsonDanger, TextAnchor.MiddleCenter);
        PlaceRect(_passwordErrorText.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, -166f), new Vector2(410f, 26f));

        // Buttons row
        var confirmBtn = CreateStyledButton(card.transform, "ConfirmBtn", "ยืนยัน (Enter)", 175f, 42f, isJade: true, onClick: SubmitPassword);
        PlaceRect((RectTransform)confirmBtn.transform, new Vector2(0.5f, 0f), new Vector2(-98f, 44f), new Vector2(175f, 42f));

        var cancelBtn = CreateStyledButton(card.transform, "CancelBtn", "ยกเลิก (Esc)", 175f, 42f, isJade: false, onClick: ClosePasswordPopup);
        PlaceRect((RectTransform)cancelBtn.transform, new Vector2(0.5f, 0f), new Vector2(98f, 44f), new Vector2(175f, 42f));

        _passwordOverlay.SetActive(false);
    }

    private void BuildControlPanel(Transform canvasParent)
    {
        _panelOverlay = new GameObject("GM_ControlOverlay", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        _panelOverlay.transform.SetParent(canvasParent, false);
        StretchFill((RectTransform)_panelOverlay.transform, 0f, 0f);
        _panelOverlay.GetComponent<Image>().color = UITheme.ModalScrim;

        var panel = new GameObject("GMPanel", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        panel.transform.SetParent(_panelOverlay.transform, false);
        var prt = (RectTransform)panel.transform;
        prt.anchorMin = prt.anchorMax = prt.pivot = new Vector2(0.5f, 0.5f);
        prt.sizeDelta = new Vector2(960f, 690f);
        UITheme.ApplySlicedStyle(panel.GetComponent<Image>(), UITheme.ObsidianDeep);

        var border = CreateChildImage(panel.transform, "GoldBorder", Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
        UITheme.ApplyDoubleGoldBorder(border, UITheme.BrushedGold);

        // Top Header
        var header = CreateChildImage(panel.transform, "Header", new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(10f, -58f), new Vector2(-10f, -10f));
        header.color = UITheme.ObsidianHeader;

        var title = CreateText(header.transform, "Title", "GM CONTROL PANEL  •  ระบบควบคุมผู้ดูแลเกม", 20, FontStyle.Bold, UITheme.BrushedGoldBright, TextAnchor.MiddleLeft);
        PlaceRect(title.rectTransform, new Vector2(0f, 0.5f), new Vector2(16f, 0f), new Vector2(520f, 38f), new Vector2(0f, 0.5f));

        var hotkeyHint = CreateText(header.transform, "Hint", "คีย์ลัดเปิด/ปิด: xx+_+xx  |  Esc ปิด", 13, FontStyle.Normal, UITheme.TextMuted, TextAnchor.MiddleRight);
        PlaceRect(hotkeyHint.rectTransform, new Vector2(1f, 0.5f), new Vector2(-112f, 0f), new Vector2(260f, 30f), new Vector2(1f, 0.5f));

        var closeBtn = CreateStyledButton(header.transform, "CloseBtn", "ปิด [X]", 88f, 32f, isJade: false, onClick: CloseControlPanel);
        PlaceRect((RectTransform)closeBtn.transform, new Vector2(1f, 0.5f), new Vector2(-12f, 0f), new Vector2(88f, 32f), new Vector2(1f, 0.5f));

        // Tab Bar
        var tabBar = new GameObject("TabBar", typeof(RectTransform), typeof(HorizontalLayoutGroup));
        tabBar.transform.SetParent(panel.transform, false);
        var tabRt = (RectTransform)tabBar.transform;
        tabRt.anchorMin = new Vector2(0f, 1f);
        tabRt.anchorMax = new Vector2(1f, 1f);
        tabRt.offsetMin = new Vector2(16f, -106f);
        tabRt.offsetMax = new Vector2(-16f, -66f);
        var tabLayout = tabBar.GetComponent<HorizontalLayoutGroup>();
        tabLayout.spacing = 8f;
        tabLayout.childControlWidth = true;
        tabLayout.childControlHeight = true;
        tabLayout.childForceExpandWidth = true;
        tabLayout.childForceExpandHeight = true;

        string[] tabNames =
        {
            "1. เคลื่อนที่ & บิน",
            "2. ตัวละคร & เงิน",
            "3. เสกไอเทม",
            "4. วาร์ป & โลก"
        };

        for (int i = 0; i < 4; i++)
        {
            GmTab captured = (GmTab)i;
            var tb = CreateStyledButton(tabBar.transform, $"Tab_{i}", tabNames[i], 200f, 38f, isJade: false, onClick: () => SelectTab(captured));
            _tabButtons[i] = tb;
        }

        // Content Area
        var contentHost = new GameObject("ContentHost", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        contentHost.transform.SetParent(panel.transform, false);
        var chRt = (RectTransform)contentHost.transform;
        chRt.anchorMin = Vector2.zero;
        chRt.anchorMax = Vector2.one;
        chRt.offsetMin = new Vector2(16f, 44f);
        chRt.offsetMax = new Vector2(-16f, -114f);
        UITheme.ApplySlicedStyle(contentHost.GetComponent<Image>(), UITheme.ObsidianPanel);

        // Build 4 Tab Pages
        _tabPages[0] = BuildTab1_MovementAndCheats(contentHost.transform);
        _tabPages[1] = BuildTab2_CharacterAndEconomy(contentHost.transform);
        _tabPages[2] = BuildTab3_ItemSpawner(contentHost.transform);
        _tabPages[3] = BuildTab4_TeleportAndWorld(contentHost.transform);

        // Status Footer
        _panelStatusFooterText = CreateText(panel.transform, "FooterStatus", "พร้อมใช้งานระบบ GM — เลือกคำสั่งที่ต้องการด้านบน", 13, FontStyle.Normal, UITheme.JadeAccent, TextAnchor.MiddleLeft);
        var frt = _panelStatusFooterText.rectTransform;
        frt.anchorMin = new Vector2(0f, 0f);
        frt.anchorMax = new Vector2(1f, 0f);
        frt.offsetMin = new Vector2(20f, 10f);
        frt.offsetMax = new Vector2(-20f, 38f);

        _panelOverlay.SetActive(false);
    }

    // ------------------------------------------------------------------ Tab 1: Movement, Fly & Cheats

    private GameObject BuildTab1_MovementAndCheats(Transform parent)
    {
        var pageRoot = CreateTabPage(parent, "Page_Movement");
        var page = CreateTabScrollContainer(pageRoot.transform, "Tab1Scroll", 16f, 12f);

        // Section: Move Speed
        AddSectionTitle(page.transform, "ความเร็วการเคลื่อนที่ (Move Speed Multiplier)");
        var speedRow = CreateHorizontalRow(page.transform, 38f, 10f);
        _speedSlider = CreateSlider(speedRow.transform, 0.5f, 15f, 1f, v =>
        {
            if (!_suppressSliderCallbacks) SetSpeedMultiplier(v);
        });
        SetFlexWidth(_speedSlider.gameObject, 1f);
        _speedValueText = CreateText(speedRow.transform, "SpeedVal", "1.0x", 15, FontStyle.Bold, UITheme.BrushedGoldBright, TextAnchor.MiddleCenter);
        SetFixedWidth(_speedValueText.gameObject, 66f);

        float[] speedPresets = { 1f, 2f, 3f, 5f, 10f };
        for (int i = 0; i < speedPresets.Length; i++)
        {
            float p = speedPresets[i];
            var b = CreateStyledButton(speedRow.transform, $"Spd_{p}", $"{p:0}x", 54f, 32f, isJade: false, onClick: () => SetSpeedMultiplier(p));
            SetFixedWidth(b.gameObject, 54f);
        }

        // Section: Fly Mode & NoClip
        AddSectionTitle(page.transform, "โหมดบินอิสระ (Fly Mode)  •  WASD บิน / Space ขึ้น / Ctrl หรือ C ลง / Shift เร่งความเร็ว");
        var flyToggleRow = CreateHorizontalRow(page.transform, 42f, 12f);
        CreateToggleButton(flyToggleRow.transform, "โหมดบิน (Fly Mode)", () => SetFlyEnabled(!_flyEnabled), out _flyToggleBtn, out _flyToggleLabel);
        CreateToggleButton(flyToggleRow.transform, "ทะลุกำแพง (NoClip)", () => SetNoClipEnabled(!_noClip), out _noClipToggleBtn, out _noClipToggleLabel);

        var flySpeedRow = CreateHorizontalRow(page.transform, 36f, 10f);
        var flyLbl = CreateText(flySpeedRow.transform, "FlySpdLbl", "ความเร็วบิน:", 14, FontStyle.Normal, UITheme.TextSecondary, TextAnchor.MiddleLeft);
        SetFixedWidth(flyLbl.gameObject, 100f);
        _flySpeedSlider = CreateSlider(flySpeedRow.transform, 5f, 60f, 18f, v =>
        {
            if (!_suppressSliderCallbacks) SetFlySpeed(v);
        });
        SetFlexWidth(_flySpeedSlider.gameObject, 1f);
        _flySpeedValueText = CreateText(flySpeedRow.transform, "FlySpdVal", "18 m/s", 14, FontStyle.Bold, UITheme.StaminaCyan, TextAnchor.MiddleCenter);
        SetFixedWidth(_flySpeedValueText.gameObject, 78f);

        // Section: Combat Cheats
        AddSectionTitle(page.transform, "โหมดช่วยเล่นและต่อสู้ (Combat Cheats)");
        var cheatRow1 = CreateHorizontalRow(page.transform, 44f, 12f);
        CreateToggleButton(cheatRow1.transform, "อมตะ (God Mode)", () => SetGodMode(!_godMode), out _godToggleBtn, out _godToggleLabel);
        CreateToggleButton(cheatRow1.transform, "Stamina ไม่จำกัด", () => SetInfiniteStamina(!_infiniteStamina), out _infStaToggleBtn, out _infStaToggleLabel);

        var cheatRow2 = CreateHorizontalRow(page.transform, 44f, 12f);
        CreateToggleButton(cheatRow2.transform, "ตีทีเดียวตาย (One-Hit Kill)", () => SetOneHitKill(!_oneHitKill), out _oneHitToggleBtn, out _oneHitToggleLabel);
        CreateToggleButton(cheatRow2.transform, "สกิลไร้คูลดาวน์ + Valor เต็ม", () => SetNoSkillCooldown(!_noSkillCooldown), out _noCdToggleBtn, out _noCdToggleLabel);

        // Section: Instant Recovery & Time Scale
        AddSectionTitle(page.transform, "คำสั่งด่วน & ความเร็วเวลาเกม");
        var quickRow = CreateHorizontalRow(page.transform, 40f, 10f);
        var healBtn = CreateStyledButton(quickRow.transform, "FullHeal", "ฟื้นเลือด & Stamina เต็ม", 210f, 38f, isJade: true, onClick: DoFullHeal);
        SetFlexWidth(healBtn.gameObject, 1f);
        var revBtn = CreateStyledButton(quickRow.transform, "Revive", "ชุบชีวิตทันที (Revive)", 190f, 38f, isJade: true, onClick: DoReviveSelf);
        SetFlexWidth(revBtn.gameObject, 1f);
        var resetBtn = CreateStyledButton(quickRow.transform, "ResetAll", "รีเซ็ตโกงทั้งหมด", 160f, 38f, isJade: false, onClick: ResetAllGmCheats);
        SetFlexWidth(resetBtn.gameObject, 0.85f);

        var timeRow = CreateHorizontalRow(page.transform, 36f, 8f);
        _timeScaleLabel = CreateText(timeRow.transform, "TimeLbl", "ความเร็วเวลาเกม (Time Scale): 1.00x", 14, FontStyle.Normal, UITheme.TextSecondary, TextAnchor.MiddleLeft);
        SetFlexWidth(_timeScaleLabel.gameObject, 1f);
        float[] scales = { 0.25f, 0.5f, 1f, 1.5f, 2f };
        for (int i = 0; i < scales.Length; i++)
        {
            float s = scales[i];
            var tb = CreateStyledButton(timeRow.transform, $"TS_{s}", $"{s:0.##}x", 62f, 32f, isJade: false, onClick: () => SetTimeScale(s));
            SetFixedWidth(tb.gameObject, 62f);
        }

        return pageRoot;
    }

    // ------------------------------------------------------------------ Tab 2: Character, Level & Economy

    private GameObject BuildTab2_CharacterAndEconomy(Transform parent)
    {
        var pageRoot = CreateTabPage(parent, "Page_Economy");
        var page = CreateTabScrollContainer(pageRoot.transform, "Tab2Scroll", 16f, 12f);

        // Live Stats Card
        var statsCard = new GameObject("StatsCard", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(LayoutElement));
        statsCard.transform.SetParent(page.transform, false);
        statsCard.GetComponent<LayoutElement>().preferredHeight = 96f;
        UITheme.ApplySlicedStyle(statsCard.GetComponent<Image>(), UITheme.ObsidianHeader);
        _liveStatsText = CreateText(statsCard.transform, "LiveStats", "กำลังอ่านข้อมูลตัวละคร...", 14, FontStyle.Normal, UITheme.TextPrimary, TextAnchor.MiddleLeft);
        StretchFill(_liveStatsText.rectTransform, 16f, 8f);

        // Gold Spawner
        AddSectionTitle(page.transform, "เสกเงิน (Add Gold)");
        var goldRow = CreateHorizontalRow(page.transform, 42f, 10f);
        int[] goldAmounts = { 1000, 10000, 100000, 1000000 };
        for (int i = 0; i < goldAmounts.Length; i++)
        {
            int amt = goldAmounts[i];
            var b = CreateStyledButton(goldRow.transform, $"Gold_{amt}", $"+{amt:N0} G", 180f, 40f, isJade: false, onClick: () => DoAddGold(amt));
            UITheme.ApplyGoldButtonStyle(b);
            SetFlexWidth(b.gameObject, 1f);
        }

        // Level & EXP & Stat Points
        AddSectionTitle(page.transform, "ปรับเลเวล / EXP / แต้มสเตตัส (Progression)");
        var lvlRow = CreateHorizontalRow(page.transform, 42f, 10f);
        SetFlexWidth(CreateStyledButton(lvlRow.transform, "Lvl1", "+1 Level", 140f, 40f, isJade: true, onClick: () => DoAddLevels(1)).gameObject, 1f);
        SetFlexWidth(CreateStyledButton(lvlRow.transform, "Lvl5", "+5 Levels", 140f, 40f, isJade: true, onClick: () => DoAddLevels(5)).gameObject, 1f);
        var maxBtn = CreateStyledButton(lvlRow.transform, "LvlMax", $"Max Level (Lv.{PlayerCombat.MaxLevel})", 180f, 40f, isJade: false, onClick: DoSetMaxLevel);
        UITheme.ApplyGoldButtonStyle(maxBtn);
        SetFlexWidth(maxBtn.gameObject, 1.2f);

        var statRow = CreateHorizontalRow(page.transform, 42f, 10f);
        SetFlexWidth(CreateStyledButton(statRow.transform, "Exp1000", "+1,000 EXP", 160f, 40f, isJade: false, onClick: () => DoAddExp(1000)).gameObject, 1f);
        SetFlexWidth(CreateStyledButton(statRow.transform, "Exp10000", "+10,000 EXP", 160f, 40f, isJade: false, onClick: () => DoAddExp(10000)).gameObject, 1f);
        SetFlexWidth(CreateStyledButton(statRow.transform, "Stat10", "+10 Stat Points", 170f, 40f, isJade: true, onClick: () => DoAddStatPoints(10)).gameObject, 1f);

        // Utilities
        AddSectionTitle(page.transform, "ระบบอำนวยความสะดวก (Utilities & Combat Power)");
        var utilRow = CreateHorizontalRow(page.transform, 42f, 10f);
        SetFlexWidth(CreateStyledButton(utilRow.transform, "UnlockWS", "ปลดล็อกหินวาร์ปทั้งหมด (Waystones)", 240f, 40f, isJade: true, onClick: DoUnlockAllWaystones).gameObject, 1.15f);
        var valorBtn = CreateStyledButton(utilRow.transform, "MaxValor", "Valor เต็ม + รีเซ็ต CD", 190f, 40f, isJade: false, onClick: DoFillValorAndResetCooldowns);
        UITheme.ApplyGoldButtonStyle(valorBtn);
        SetFlexWidth(valorBtn.gameObject, 1f);
        SetFlexWidth(CreateStyledButton(utilRow.transform, "SaveNow", "บังคับเซฟทันที (Save)", 180f, 40f, isJade: false, onClick: DoForceSave).gameObject, 0.9f);

        return pageRoot;
    }

    // ------------------------------------------------------------------ Tab 3: Item Spawner

    private GameObject BuildTab3_ItemSpawner(Transform parent)
    {
        var page = CreateTabPage(parent, "Page_Items");
        var vlg = page.AddComponent<VerticalLayoutGroup>();
        vlg.padding = new RectOffset(14, 14, 12, 12);
        vlg.spacing = 8f;
        vlg.childControlWidth = true;
        vlg.childControlHeight = false;
        vlg.childForceExpandWidth = true;
        vlg.childForceExpandHeight = false;

        // Top quick bundles + search
        var topRow = CreateHorizontalRow(page.transform, 36f, 8f);
        _itemSearchInput = CreateInputField(topRow.transform, "ItemSearch", "ค้นหาชื่อหรือ ID ไอเทม...", 260f, 34f, isPassword: false);
        _itemSearchInput.onValueChanged.AddListener(q =>
        {
            _itemSearchQuery = q ?? string.Empty;
            RebuildItemSpawnerList();
        });
        SetFlexWidth(_itemSearchInput.gameObject, 1.2f);

        var legBtn = CreateStyledButton(topRow.transform, "SpawnLegSet", "เสกชุด Legendary +10 ครบเซ็ต", 210f, 34f, isJade: false, onClick: DoSpawnLegendarySet);
        UITheme.ApplyGoldButtonStyle(legBtn);
        SetFlexWidth(legBtn.gameObject, 1f);

        var potBtn = CreateStyledButton(topRow.transform, "SpawnPotPack", "เสกชุดยา & บัฟ x10", 160f, 34f, isJade: true, onClick: DoSpawnConsumablePack);
        SetFlexWidth(potBtn.gameObject, 0.8f);

        // Category Filters
        var filterRow = CreateHorizontalRow(page.transform, 32f, 6f);
        (string label, ItemType? type)[] filters =
        {
            ("ทั้งหมด", null),
            ("อาวุธ", ItemType.Weapon),
            ("โล่", ItemType.Shield),
            ("เกราะ", ItemType.Armor),
            ("กางเกง", ItemType.Pants),
            ("ยา/บัฟ", ItemType.Consumable)
        };
        _itemFilterButtons.Clear();
        _itemFilterTypes.Clear();
        for (int i = 0; i < filters.Length; i++)
        {
            ItemType? captured = filters[i].type;
            var fb = CreateStyledButton(filterRow.transform, $"Filter_{i}", filters[i].label, 90f, 30f, isJade: false, onClick: () =>
            {
                _itemFilter = captured;
                UpdateItemFilterHighlight();
                RebuildItemSpawnerList();
            });
            SetFlexWidth(fb.gameObject, 1f);
            _itemFilterButtons.Add(fb);
            _itemFilterTypes.Add(captured);
        }

        // Quantity & Enhancement controls
        var optRow = CreateHorizontalRow(page.transform, 32f, 6f);
        _spawnQtyStatusText = CreateText(optRow.transform, "QtyLbl", "จำนวน: x1", 13, FontStyle.Bold, UITheme.TextPrimary, TextAnchor.MiddleLeft);
        SetFixedWidth(_spawnQtyStatusText.gameObject, 92f);
        int[] qtys = { 1, 5, 10, 50 };
        for (int i = 0; i < qtys.Length; i++)
        {
            int q = qtys[i];
            var qb = CreateStyledButton(optRow.transform, $"Qty_{q}", $"x{q}", 46f, 28f, isJade: false, onClick: () =>
            {
                _spawnQuantity = q;
                if (_spawnQtyStatusText != null) _spawnQtyStatusText.text = $"จำนวน: x{_spawnQuantity}";
            });
            SetFixedWidth(qb.gameObject, 46f);
        }

        _spawnEnhStatusText = CreateText(optRow.transform, "EnhLbl", "   ตีบวกอุปกรณ์: +0", 13, FontStyle.Bold, UITheme.BrushedGoldBright, TextAnchor.MiddleLeft);
        SetFixedWidth(_spawnEnhStatusText.gameObject, 140f);
        int[] enhs = { 0, 3, 5, 7, 10 };
        for (int i = 0; i < enhs.Length; i++)
        {
            int e = enhs[i];
            var eb = CreateStyledButton(optRow.transform, $"Enh_{e}", $"+{e}", 46f, 28f, isJade: false, onClick: () =>
            {
                _spawnEnhanceLevel = e;
                if (_spawnEnhStatusText != null) _spawnEnhStatusText.text = $"   ตีบวกอุปกรณ์: +{_spawnEnhanceLevel}";
                RebuildItemSpawnerList();
            });
            SetFixedWidth(eb.gameObject, 46f);
        }

        // Quick-Spawn Preset Row สำหรับระบบใหม่ (แร่ลึกลับ / เซตแสง / เซตมืด / Mythic แดง / ตกปลา MAX)
        var presetRow = CreateHorizontalRow(page.transform, 34f, 6f);
        var bOres = CreateStyledButton(presetRow.transform, "PresetOres", "แร่แสง+มืด x20", 120f, 30f, isJade: false, onClick: DoSpawnMysticOresPack);
        SetFlexWidth(bOres.gameObject, 1f);
        var bLight = CreateStyledButton(presetRow.transform, "PresetLight", "เซตแสงลึกลับ", 110f, 30f, isJade: false, onClick: () => DoSpawnMysticSetPack(isDark: false));
        SetFlexWidth(bLight.gameObject, 1f);
        var bDark = CreateStyledButton(presetRow.transform, "PresetDark", "เซตมืดลึกลับ", 110f, 30f, isJade: false, onClick: () => DoSpawnMysticSetPack(isDark: true));
        SetFlexWidth(bDark.gameObject, 1f);
        var bMythic = CreateStyledButton(presetRow.transform, "PresetMythic", "เซต Mythic แดง", 115f, 30f, isJade: false, onClick: DoSpawnRedMythicSetPack);
        SetFlexWidth(bMythic.gameObject, 1f);
        var bFish = CreateStyledButton(presetRow.transform, "PresetFish", "ตกปลา MAX+10ตั๋ว", 125f, 30f, isJade: true, onClick: DoGrantFishingMaxPack);
        SetFlexWidth(bFish.gameObject, 1f);

        // Scrollable Item List
        _itemListContent = CreateScrollView(page.transform, "ItemScroll", 284f);
        UpdateItemFilterHighlight();

        return page;
    }

    private void DoSpawnMysticOresPack()
    {
        var inv = InventoryManager.Local;
        if (inv == null) return;
        ItemData l = ItemRegistry.Get("ore_radiant_light");
        ItemData d = ItemRegistry.Get("ore_abyssal_dark");
        if (l != null) inv.AddItem(l, 20);
        if (d != null) inv.AddItem(d, 20);
        ShowToast("[GM] เสกแร่แสงลึกลับ x20 + แร่มืดลึกลับ x20!", new Color(0.88f, 0.90f, 0.96f, 1f));
        SetFooterStatus("เสกแร่ลึกลับ (แสง+มืด) อย่างละ 20 ชิ้นแล้ว");
    }

    private void DoSpawnMysticSetPack(bool isDark)
    {
        var inv = InventoryManager.Local;
        var combat = PlayerCombat.Local;
        if (inv == null) return;
        bool isMage = combat != null && combat.IsMageCaster;
        string pfx = isDark ? "mystic_dark_" : "mystic_light_";
        string[] ids = isMage
            ? new[] { pfx + "scepter", pfx + "codex", pfx + "vestments", pfx + "boots" }
            : new[] { pfx + "greatsword", pfx + "aegis", pfx + "plate", pfx + "greaves" };
        int count = 0;
        for (int i = 0; i < ids.Length; i++)
        {
            ItemData it = ItemRegistry.Get(ids[i]);
            if (it != null && inv.AddItem(it, 1, _spawnEnhanceLevel) == 0) count++;
        }
        string setName = isDark ? "เซตมืดลึกลับ" : "เซตแสงลึกลับ";
        ShowToast($"[GM] เสก{setName} ({count}/4 ชิ้น +{_spawnEnhanceLevel})", new Color(0.88f, 0.90f, 0.96f, 1f));
        SetFooterStatus($"เสก{setName} ครบ {count}/4 ชิ้นแล้ว");
    }

    private void DoSpawnRedMythicSetPack()
    {
        var inv = InventoryManager.Local;
        var combat = PlayerCombat.Local;
        if (inv == null) return;
        bool isMage = combat != null && combat.IsMageCaster;
        string[] ids = isMage
            ? new[] { "mythic_astral_scepter", "mythic_astral_codex", "mythic_astral_vestments", "mythic_astral_boots" }
            : new[] { "mythic_solar_greatsword", "mythic_solar_aegis", "mythic_solar_plate", "mythic_solar_greaves" };
        int count = 0;
        for (int i = 0; i < ids.Length; i++)
        {
            ItemData it = ItemRegistry.Get(ids[i]);
            if (it != null && inv.AddItem(it, 1, _spawnEnhanceLevel) == 0) count++;
        }
        ShowToast($"[GM] เสกชุด Mythic แดง ({count}/4 ชิ้น +{_spawnEnhanceLevel})", ItemData.GetTierColor(ItemTier.Mythic));
        SetFooterStatus($"เสกชุด Mythic แดง {count}/4 ชิ้นแล้ว");
    }

    private void DoGrantFishingMaxPack()
    {
        FishingInventoryState.GrantGachaTickets(10);
        FishingInventoryState.TryClaimStarterRodKit(out _);
        FishingInventoryState.SetEquippedRodTier(FishingCatalog.Rods.Length - 1);
        for (int i = 0; i < FishingCatalog.Baits.Length; i++)
            FishingInventoryState.GrantBait(FishingCatalog.Baits[i].baitId, 20);
        ShowToast("[GM] แจกตั๋วกาชาเบ็ด +10 ใบ + เหยื่อทุกชนิด x20!", UITheme.BrushedGoldBright);
        SetFooterStatus("เพิ่มตั๋วกาชาเบ็ด +10 และเหยื่อทุกชนิด x20 แล้ว");
    }

    private void UpdateItemFilterHighlight()
    {
        for (int i = 0; i < _itemFilterButtons.Count; i++)
        {
            var btn = _itemFilterButtons[i];
            if (btn == null) continue;
            if (_itemFilterTypes[i] == _itemFilter) UITheme.ApplyJadeButtonStyle(btn);
            else UITheme.ApplyObsidianButtonStyle(btn);
        }
    }

    private void RebuildItemSpawnerList()
    {
        if (_itemListContent == null) return;
        ClearChildren(_itemListContent);

        var items = ItemRegistry.GetCompendiumItems(_itemFilter);
        string query = _itemSearchQuery != null ? _itemSearchQuery.Trim() : string.Empty;

        int shown = 0;
        for (int i = 0; i < items.Count; i++)
        {
            var item = items[i];
            if (item == null) continue;
            if (!string.IsNullOrEmpty(query))
            {
                bool matchName = item.displayName != null && item.displayName.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0;
                bool matchId = item.itemId != null && item.itemId.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0;
                if (!matchName && !matchId) continue;
            }

            shown++;
            var row = new GameObject($"ItemRow_{item.itemId}", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(HorizontalLayoutGroup), typeof(LayoutElement));
            row.transform.SetParent(_itemListContent, false);
            row.GetComponent<LayoutElement>().preferredHeight = 46f;
            UITheme.ApplySlicedStyle(row.GetComponent<Image>(), UITheme.ObsidianSlot);
            var hlg = row.GetComponent<HorizontalLayoutGroup>();
            hlg.padding = new RectOffset(10, 10, 4, 4);
            hlg.spacing = 10f;
            hlg.childAlignment = TextAnchor.MiddleLeft;
            hlg.childControlWidth = true;
            hlg.childControlHeight = true;
            hlg.childForceExpandWidth = false;

            Color tierColor = item.tier == ItemTier.Mystic ? new Color(0.88f, 0.90f, 0.96f, 1f) : ItemData.GetTierColor(item.tier);
            var badge = CreateText(row.transform, "Tier", $"[{ItemData.GetTierDisplayName(item.tier)}]", 12, FontStyle.Bold, tierColor, TextAnchor.MiddleCenter);
            SetFixedWidth(badge.gameObject, 88f);

            int previewEnh = item.IsEquippable ? _spawnEnhanceLevel : 0;
            string enhSuffix = previewEnh > 0 ? $" +{previewEnh}" : string.Empty;
            string summary = item.GetFormattedStatsSummary(previewEnh);
            var nameText = CreateText(row.transform, "Name", $"{item.displayName}{enhSuffix}\n<color=#9AA6B8><size=11>{summary}</size></color>", 13, FontStyle.Bold, UITheme.TextPrimary, TextAnchor.MiddleLeft);
            nameText.supportRichText = true;
            SetFlexWidth(nameText.gameObject, 1f);

            ItemData capturedItem = item;
            var spawnBtn = CreateStyledButton(row.transform, "SpawnBtn", "เสก", 78f, 34f, isJade: true, onClick: () => DoSpawnItem(capturedItem, _spawnQuantity, _spawnEnhanceLevel));
            SetFixedWidth(spawnBtn.gameObject, 78f);
        }

        if (shown == 0)
        {
            var empty = CreateText(_itemListContent, "Empty", "ไม่พบไอเทมที่ตรงกับคำค้นหา", 14, FontStyle.Normal, UITheme.TextMuted, TextAnchor.MiddleCenter);
            var le = empty.gameObject.AddComponent<LayoutElement>();
            le.preferredHeight = 40f;
        }
    }

    // ------------------------------------------------------------------ Tab 4: Teleport & World

    private GameObject BuildTab4_TeleportAndWorld(Transform parent)
    {
        var page = CreateTabPage(parent, "Page_World");
        var vlg = page.AddComponent<VerticalLayoutGroup>();
        vlg.padding = new RectOffset(14, 14, 12, 12);
        vlg.spacing = 10f;
        vlg.childControlWidth = true;
        vlg.childControlHeight = false;
        vlg.childForceExpandWidth = true;
        vlg.childForceExpandHeight = false;

        // Custom Coordinates Teleport
        AddSectionTitle(page.transform, "วาร์ปตามพิกัด (Custom XYZ Teleport)");
        var xyzRow = CreateHorizontalRow(page.transform, 36f, 8f);
        _tpXInput = CreateInputField(xyzRow.transform, "TpX", "X", 95f, 34f, false);
        SetFixedWidth(_tpXInput.gameObject, 100f);
        _tpYInput = CreateInputField(xyzRow.transform, "TpY", "Y", 95f, 34f, false);
        SetFixedWidth(_tpYInput.gameObject, 100f);
        _tpZInput = CreateInputField(xyzRow.transform, "TpZ", "Z", 95f, 34f, false);
        SetFixedWidth(_tpZInput.gameObject, 100f);

        SetFlexWidth(CreateStyledButton(xyzRow.transform, "CopyPos", "ดึงพิกัดปัจจุบัน", 130f, 34f, isJade: false, onClick: SyncCoordsFromPlayer).gameObject, 1f);
        SetFlexWidth(CreateStyledButton(xyzRow.transform, "GoPos", "วาร์ปไปพิกัดนี้", 130f, 34f, isJade: true, onClick: () =>
        {
            if (TryParseFloat(_tpXInput?.text, out float x) &&
                TryParseFloat(_tpYInput?.text, out float y) &&
                TryParseFloat(_tpZInput?.text, out float z))
            {
                DoTeleportTo(new Vector3(x, y, z), "พิกัดกำหนดเอง");
            }
            else
            {
                SetFooterStatus("กรุณากรอกพิกัด X, Y, Z เป็นตัวเลขให้ถูกต้อง");
            }
        }).gameObject, 1f);

        // Dynamic World Locations ScrollView
        AddSectionTitle(page.transform, "จุดวาร์ปในฉากปัจจุบัน (Safe Zone / Waystones / Boss / Monster Camps)");
        _teleportListContent = CreateScrollView(page.transform, "TeleportScroll", 265f);

        // Enemy & Session Controls
        AddSectionTitle(page.transform, "จัดการมอนสเตอร์และเซสชัน GM");
        var worldBtnRow = CreateHorizontalRow(page.transform, 40f, 8f);
        var killNearBtn = CreateStyledButton(worldBtnRow.transform, "KillNear", "สังหารมอนรอบตัว (25m)", 160f, 38f, isJade: false, onClick: () => DoKillEnemies(25f));
        UITheme.ApplyButtonColors(killNearBtn, new Color(0.55f, 0.14f, 0.14f, 1f), UITheme.CrimsonDanger, new Color(0.38f, 0.08f, 0.08f, 1f), UITheme.ObsidianSlot);
        SetFlexWidth(killNearBtn.gameObject, 1f);

        var killAllBtn = CreateStyledButton(worldBtnRow.transform, "KillAll", "สังหารมอน & บอสทั้งแมพ", 160f, 38f, isJade: false, onClick: () => DoKillEnemies(-1f));
        UITheme.ApplyButtonColors(killAllBtn, new Color(0.62f, 0.12f, 0.16f, 1f), UITheme.CrimsonDanger, new Color(0.40f, 0.06f, 0.10f, 1f), UITheme.ObsidianSlot);
        SetFlexWidth(killAllBtn.gameObject, 1f);

        var respawnBtn = CreateStyledButton(worldBtnRow.transform, "RespawnAll", "เกิดใหม่ทุกแคมป์/บอส", 165f, 38f, isJade: true, onClick: DoForceRespawnAllZones);
        SetFlexWidth(respawnBtn.gameObject, 1f);

        var lockBtn = CreateStyledButton(worldBtnRow.transform, "LockGm", "ล็อก GM (2005)", 140f, 38f, isJade: false, onClick: LockGmSession);
        UITheme.ApplyGoldButtonStyle(lockBtn);
        SetFlexWidth(lockBtn.gameObject, 0.85f);

        return page;
    }

    private void RebuildTeleportList()
    {
        if (_teleportListContent == null) return;
        ClearChildren(_teleportListContent);
        SyncCoordsFromPlayer();

        int count = 0;

        if (SafeZone.Instance != null)
        {
            AddTeleportRow("Safe Zone (เมืองปลอดภัย)", SafeZone.Instance.ReconnectSpawnPosition, UITheme.JadeAccent);
            count++;
        }

        for (int i = 0; i < TeleportWaystone.All.Count; i++)
        {
            var ws = TeleportWaystone.All[i];
            if (ws == null) continue;
            AddTeleportRow($"[Waystone] {ws.DisplayName}", ws.GetSafeArrivalPosition(), UITheme.StaminaCyan);
            count++;
        }

        for (int i = 0; i < MonsterSpawnZone.All.Count; i++)
        {
            var zone = MonsterSpawnZone.All[i];
            if (zone == null) continue;
            Vector3 pos = zone.GetMapMarkerPosition();
            float groundY = SandboxWorldSpawner.SampleGroundY(pos, pos.y);
            Vector3 arrival = new Vector3(pos.x, groundY + 0.6f, pos.z);
            string tag = zone.IsBossZone ? "[BOSS]" : "[Zone]";
            Color col = zone.IsBossZone ? UITheme.CrimsonDanger : UITheme.ExpAmber;
            AddTeleportRow($"{tag} {zone.ResolvedDisplayName}", arrival, col);
            count++;
        }

        if (SandboxWorldSpawner.Instance != null)
        {
            var spawner = SandboxWorldSpawner.Instance;
            for (int i = 0; i < spawner.Camps.Count; i++)
            {
                var camp = spawner.Camps[i];
                if (camp == null) continue;
                float groundY = SandboxWorldSpawner.SampleGroundY(camp.Center, camp.Center.y);
                AddTeleportRow($"[Camp {camp.CampId}] {camp.CampName} (Lv.{camp.MinLevel}-{camp.MaxLevel})", new Vector3(camp.Center.x, groundY + 0.6f, camp.Center.z), UITheme.TextPrimary);
                count++;
            }

            Vector3 bossCenter = spawner.BossArenaCenter;
            float bossY = SandboxWorldSpawner.SampleGroundY(bossCenter, bossCenter.y);
            AddTeleportRow($"[BOSS ARENA] Boss Citadel (Lv.{spawner.BossArenaZoneLevel})", new Vector3(bossCenter.x, bossY + 0.6f, bossCenter.z - 8f), UITheme.BrushedGoldBright);
            count++;
        }

        if (count == 0)
        {
            var empty = CreateText(_teleportListContent, "NoTp", "ไม่พบจุดวาร์ปในฉากนี้ (ใช้พิกัด XYZ ด้านบนแทนได้)", 13, FontStyle.Normal, UITheme.TextMuted, TextAnchor.MiddleCenter);
            empty.gameObject.AddComponent<LayoutElement>().preferredHeight = 36f;
        }
    }

    private void AddTeleportRow(string label, Vector3 destination, Color accentColor)
    {
        var row = new GameObject($"TpRow_{label}", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(HorizontalLayoutGroup), typeof(LayoutElement));
        row.transform.SetParent(_teleportListContent, false);
        row.GetComponent<LayoutElement>().preferredHeight = 38f;
        UITheme.ApplySlicedStyle(row.GetComponent<Image>(), UITheme.ObsidianSlot);
        var hlg = row.GetComponent<HorizontalLayoutGroup>();
        hlg.padding = new RectOffset(10, 10, 4, 4);
        hlg.spacing = 10f;
        hlg.childAlignment = TextAnchor.MiddleLeft;
        hlg.childControlWidth = true;
        hlg.childControlHeight = true;
        hlg.childForceExpandWidth = false;

        var title = CreateText(row.transform, "Lbl", $"{label}   <color=#8C99AE>({destination.x:0}, {destination.y:0}, {destination.z:0})</color>", 13, FontStyle.Bold, accentColor, TextAnchor.MiddleLeft);
        title.supportRichText = true;
        SetFlexWidth(title.gameObject, 1f);

        Vector3 destCopy = destination;
        string labelCopy = label;
        var goBtn = CreateStyledButton(row.transform, "TpBtn", "วาร์ป", 78f, 28f, isJade: true, onClick: () => DoTeleportTo(destCopy, labelCopy));
        SetFixedWidth(goBtn.gameObject, 78f);
    }

    private void SyncCoordsFromPlayer()
    {
        Vector3 pos = Vector3.zero;
        if (PlayerCapsule.Local != null) pos = PlayerCapsule.Local.transform.position;
        else if (PlayerCombat.Local != null) pos = PlayerCombat.Local.transform.position;

        if (_tpXInput != null) _tpXInput.text = pos.x.ToString("0.0", CultureInfo.InvariantCulture);
        if (_tpYInput != null) _tpYInput.text = pos.y.ToString("0.0", CultureInfo.InvariantCulture);
        if (_tpZInput != null) _tpZInput.text = pos.z.ToString("0.0", CultureInfo.InvariantCulture);
    }

    // ------------------------------------------------------------------ UI Refresh Helpers

    private void RefreshAllControlWidgets()
    {
        _suppressSliderCallbacks = true;
        if (_speedSlider != null) _speedSlider.value = _speedMultiplier;
        if (_speedValueText != null) _speedValueText.text = $"{_speedMultiplier:0.0}x";
        if (_flySpeedSlider != null) _flySpeedSlider.value = _flySpeed;
        if (_flySpeedValueText != null) _flySpeedValueText.text = $"{_flySpeed:0} m/s";
        if (_timeScaleLabel != null) _timeScaleLabel.text = $"ความเร็วเวลาเกม (Time Scale): {_gmTimeScale:0.00}x";
        _suppressSliderCallbacks = false;

        RefreshToggleVisuals();
        RefreshLiveStatsReadout();
    }

    private void RefreshToggleVisuals()
    {
        ApplyToggleState(_flyToggleBtn, _flyToggleLabel, "โหมดบิน (Fly Mode)", _flyEnabled);
        ApplyToggleState(_noClipToggleBtn, _noClipToggleLabel, "ทะลุกำแพง (NoClip)", _noClip);
        ApplyToggleState(_godToggleBtn, _godToggleLabel, "อมตะ (God Mode)", _godMode);
        ApplyToggleState(_infStaToggleBtn, _infStaToggleLabel, "Stamina ไม่จำกัด", _infiniteStamina);
        ApplyToggleState(_oneHitToggleBtn, _oneHitToggleLabel, "ตีทีเดียวตาย (One-Hit Kill)", _oneHitKill);
        ApplyToggleState(_noCdToggleBtn, _noCdToggleLabel, "สกิลไร้คูลดาวน์ + Valor เต็ม", _noSkillCooldown);
    }

    private static void ApplyToggleState(Button btn, Text lbl, string title, bool active)
    {
        if (btn != null)
        {
            if (active) UITheme.ApplyJadeButtonStyle(btn);
            else UITheme.ApplyObsidianButtonStyle(btn);
        }
        if (lbl != null)
        {
            lbl.text = active ? $"{title}:  ON" : $"{title}:  OFF";
            lbl.color = active ? Color.white : UITheme.TextSecondary;
        }
    }

    private void RefreshLiveStatsReadout()
    {
        if (_liveStatsText == null) return;
        var combat = PlayerCombat.Local;
        var capsule = PlayerCapsule.Local;
        if (combat == null)
        {
            _liveStatsText.text = "ยังไม่มีตัวละครผู้เล่นในฉากนี้ (กรุณาเข้าห้องเกมเพื่อใช้งานฟังก์ชันตัวละคร)";
            return;
        }

        Vector3 pos = capsule != null ? capsule.transform.position : combat.transform.position;
        string lvStr = combat.IsMaxLevel
            ? $"Lv.{PlayerCombat.MaxLevel} [MAX]"
            : $"Lv.{combat.ClampedLevel} (EXP {combat.NetworkExperience}/{combat.ExpToNextLevel})";

        _liveStatsText.text =
            $"{lvStr}   |   Gold: {combat.NetworkGold:N0} G   |   Stat Points: {combat.NetworkUnspentStatPoints}\n" +
            $"HP: {combat.NetworkHealth}/{combat.MaxHealth}   |   STA: {combat.CurrentStamina:0}/{combat.MaxStamina:0}   |   ATK: {combat.TotalAttackDamage}   |   DEF: {combat.TotalDefense}\n" +
            $"Position: ({pos.x:0.0}, {pos.y:0.0}, {pos.z:0.0})   |   GM Speed: {_speedMultiplier:0.0}x   |   Fly: {(_flyEnabled ? "ON" : "OFF")}";
    }

    private void UpdateMiniBadge()
    {
        if (_miniBadgeRoot == null) return;
        bool show = IsAuthenticated && !_panelOpen && !_passwordOpen;
        _miniBadgeRoot.SetActive(show);
        if (!show || _miniBadgeText == null) return;

        var tags = new List<string>(6) { "GM" };
        if (_flyEnabled) tags.Add(_noClip ? "FLY+NOCLIP" : "FLY");
        if (Mathf.Abs(_speedMultiplier - 1f) > 0.05f) tags.Add($"SPD {_speedMultiplier:0.0}x");
        if (_godMode) tags.Add("GOD");
        if (_infiniteStamina) tags.Add("INF-STA");
        if (_oneHitKill) tags.Add("1-HIT");
        if (_noSkillCooldown) tags.Add("NO-CD");

        _miniBadgeText.text = tags.Count > 1
            ? string.Join(" | ", tags) + "  (คลิกเปิดแผง)"
            : "GM MODE UNLOCKED  •  คลิกหรือพิมพ์ xx+_+xx";
    }

    private void SetFooterStatus(string message)
    {
        if (_panelStatusFooterText != null)
            _panelStatusFooterText.text = message;
    }

    private static void ShowToast(string message, Color color)
    {
        if (PlayerStatusHud.Instance != null)
            PlayerStatusHud.Instance.ShowToast(message, color, 2.8f);
        else
            Debug.Log(message);
    }

    // ------------------------------------------------------------------ UI Primitives

    private GameObject CreateTabPage(Transform parent, string name)
    {
        var page = new GameObject(name, typeof(RectTransform));
        page.transform.SetParent(parent, false);
        StretchFill((RectTransform)page.transform, 0f, 0f);
        page.SetActive(false);
        return page;
    }

    private void AddSectionTitle(Transform parent, string text)
    {
        var t = CreateText(parent, "SectionTitle", text, 14, FontStyle.Bold, UITheme.BrushedGoldBright, TextAnchor.MiddleLeft);
        var le = t.gameObject.AddComponent<LayoutElement>();
        le.preferredHeight = 24f;
    }

    private GameObject CreateHorizontalRow(Transform parent, float height, float spacing)
    {
        var row = new GameObject("Row", typeof(RectTransform), typeof(HorizontalLayoutGroup), typeof(LayoutElement));
        row.transform.SetParent(parent, false);
        row.GetComponent<LayoutElement>().preferredHeight = height;
        var hlg = row.GetComponent<HorizontalLayoutGroup>();
        hlg.spacing = spacing;
        hlg.childAlignment = TextAnchor.MiddleLeft;
        hlg.childControlWidth = true;
        hlg.childControlHeight = true;
        hlg.childForceExpandWidth = false;
        hlg.childForceExpandHeight = true;
        return row;
    }

    private void CreateToggleButton(Transform parent, string label, Action onClick, out Button btnOut, out Text textComp)
    {
        var btn = CreateStyledButton(parent, $"Toggle_{label}", $"{label}:  OFF", 220f, 40f, isJade: false, onClick: onClick);
        SetFlexWidth(btn.gameObject, 1f);
        btnOut = btn;
        textComp = btn.GetComponentInChildren<Text>();
    }

    private Button CreateStyledButton(Transform parent, string name, string label, float width, float height, bool isJade, Action onClick)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Button));
        go.transform.SetParent(parent, false);
        var rt = (RectTransform)go.transform;
        rt.sizeDelta = new Vector2(width, height);

        var img = go.GetComponent<Image>();
        UITheme.ApplySlicedStyle(img, Color.white);

        var btn = go.GetComponent<Button>();
        if (isJade) UITheme.ApplyJadeButtonStyle(btn);
        else UITheme.ApplyObsidianButtonStyle(btn);
        if (onClick != null) btn.onClick.AddListener(() => onClick());

        var txt = CreateText(go.transform, "Text", label, 13, FontStyle.Bold, UITheme.TextPrimary, TextAnchor.MiddleCenter);
        StretchFill(txt.rectTransform, 6f, 2f);
        txt.raycastTarget = false;
        return btn;
    }

    private GameObject CreateTabScrollContainer(Transform parent, string name, float padX, float padY)
    {
        var scrollGo = new GameObject(name, typeof(RectTransform), typeof(ScrollRect), typeof(RectMask2D));
        scrollGo.transform.SetParent(parent, false);
        StretchFill((RectTransform)scrollGo.transform, 2f, 2f);

        var content = new GameObject("Content", typeof(RectTransform), typeof(VerticalLayoutGroup), typeof(ContentSizeFitter));
        content.transform.SetParent(scrollGo.transform, false);
        var crt = (RectTransform)content.transform;
        crt.anchorMin = new Vector2(0f, 1f);
        crt.anchorMax = new Vector2(1f, 1f);
        crt.pivot = new Vector2(0.5f, 1f);
        crt.offsetMin = Vector2.zero;
        crt.offsetMax = Vector2.zero;

        var vlg = content.GetComponent<VerticalLayoutGroup>();
        vlg.padding = new RectOffset((int)padX, (int)padX, (int)padY, (int)padY);
        vlg.spacing = 10f;
        vlg.childControlWidth = true;
        vlg.childControlHeight = false;
        vlg.childForceExpandWidth = true;
        vlg.childForceExpandHeight = false;

        var fitter = content.GetComponent<ContentSizeFitter>();
        fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

        var sr = scrollGo.GetComponent<ScrollRect>();
        sr.viewport = (RectTransform)scrollGo.transform;
        sr.content = crt;
        sr.horizontal = false;
        sr.vertical = true;
        sr.movementType = ScrollRect.MovementType.Clamped;
        sr.scrollSensitivity = 36f;
        return content;
    }

    private Slider CreateSlider(Transform parent, float min, float max, float initial, Action<float> onValueChanged)
    {
        var go = new GameObject("Slider", typeof(RectTransform), typeof(Slider));
        go.transform.SetParent(parent, false);

        // ครอบแทร็กด้วยความสูง 10px คงที่ เพื่อป้องกัน Unity Slider ยืดแถบเขียวจนสูงเท่าแถว
        var track = new GameObject("Track", typeof(RectTransform));
        track.transform.SetParent(go.transform, false);
        var trt = (RectTransform)track.transform;
        trt.anchorMin = new Vector2(0f, 0.5f);
        trt.anchorMax = new Vector2(1f, 0.5f);
        trt.pivot = new Vector2(0.5f, 0.5f);
        trt.anchoredPosition = Vector2.zero;
        trt.sizeDelta = new Vector2(-12f, 10f);

        var bg = CreateChildImage(track.transform, "Background", Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
        bg.color = UITheme.ObsidianSlotEmpty;
        var bgOut = bg.gameObject.AddComponent<Outline>();
        bgOut.effectColor = new Color(0.78f, 0.64f, 0.36f, 0.42f);
        bgOut.effectDistance = new Vector2(1f, -1f);

        var fillArea = new GameObject("Fill Area", typeof(RectTransform));
        fillArea.transform.SetParent(track.transform, false);
        StretchFill((RectTransform)fillArea.transform, 1f, 1f);

        var fill = CreateChildImage(fillArea.transform, "Fill", Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
        fill.sprite = UITheme.GetFillSprite();
        fill.color = UITheme.JadeAccent;

        var handleArea = new GameObject("Handle Slide Area", typeof(RectTransform));
        handleArea.transform.SetParent(go.transform, false);
        StretchFill((RectTransform)handleArea.transform, 8f, 0f);

        var handle = CreateChildImage(handleArea.transform, "Handle", new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(-9f, -11f), new Vector2(9f, 11f));
        UITheme.ApplySlicedStyle(handle, UITheme.BrushedGoldBright);

        var slider = go.GetComponent<Slider>();
        slider.minValue = min;
        slider.maxValue = max;
        slider.value = initial;
        slider.fillRect = fill.rectTransform;
        slider.handleRect = handle.rectTransform;
        slider.targetGraphic = handle;
        slider.direction = Slider.Direction.LeftToRight;
        if (onValueChanged != null)
            slider.onValueChanged.AddListener(v => onValueChanged(v));

        return slider;
    }

    private InputField CreateInputField(Transform parent, string name, string placeholder, float width, float height, bool isPassword)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(InputField));
        go.transform.SetParent(parent, false);
        var rt = (RectTransform)go.transform;
        rt.sizeDelta = new Vector2(width, height);

        var img = go.GetComponent<Image>();
        UITheme.ApplySlicedStyle(img, UITheme.ObsidianSlotEmpty);

        var border = CreateChildImage(go.transform, "Border", Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
        UITheme.ApplyDoubleGoldBorder(border, UITheme.BrushedGoldDark);

        var ph = CreateText(go.transform, "Placeholder", placeholder, 14, FontStyle.Italic, UITheme.TextMuted, TextAnchor.MiddleLeft);
        StretchFill(ph.rectTransform, 12f, 4f);
        ph.raycastTarget = false;

        var text = CreateText(go.transform, "Text", string.Empty, 15, FontStyle.Normal, UITheme.TextPrimary, TextAnchor.MiddleLeft);
        StretchFill(text.rectTransform, 12f, 4f);
        text.supportRichText = false;

        var input = go.GetComponent<InputField>();
        input.targetGraphic = img;
        input.textComponent = text;
        input.placeholder = ph;
        input.caretColor = UITheme.BrushedGoldBright;
        input.selectionColor = new Color(0.18f, 0.84f, 0.64f, 0.35f);
        input.contentType = isPassword ? InputField.ContentType.Password : InputField.ContentType.Standard;
        return input;
    }

    private RectTransform CreateScrollView(Transform parent, string name, float height)
    {
        var scrollGo = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(ScrollRect), typeof(LayoutElement));
        scrollGo.transform.SetParent(parent, false);
        var le = scrollGo.GetComponent<LayoutElement>();
        le.preferredHeight = height;
        le.flexibleHeight = 1f;
        UITheme.ApplySlicedStyle(scrollGo.GetComponent<Image>(), UITheme.ObsidianDeep);

        var viewport = new GameObject("Viewport", typeof(RectTransform), typeof(RectMask2D));
        viewport.transform.SetParent(scrollGo.transform, false);
        StretchFill((RectTransform)viewport.transform, 6f, 6f);

        var content = new GameObject("Content", typeof(RectTransform), typeof(VerticalLayoutGroup), typeof(ContentSizeFitter));
        content.transform.SetParent(viewport.transform, false);
        var crt = (RectTransform)content.transform;
        crt.anchorMin = new Vector2(0f, 1f);
        crt.anchorMax = new Vector2(1f, 1f);
        crt.pivot = new Vector2(0.5f, 1f);
        crt.offsetMin = Vector2.zero;
        crt.offsetMax = Vector2.zero;

        var vlg = content.GetComponent<VerticalLayoutGroup>();
        vlg.spacing = 6f;
        vlg.padding = new RectOffset(4, 4, 4, 4);
        vlg.childControlWidth = true;
        vlg.childControlHeight = false;
        vlg.childForceExpandWidth = true;
        vlg.childForceExpandHeight = false;

        var fitter = content.GetComponent<ContentSizeFitter>();
        fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

        var sr = scrollGo.GetComponent<ScrollRect>();
        sr.viewport = (RectTransform)viewport.transform;
        sr.content = crt;
        sr.horizontal = false;
        sr.vertical = true;
        sr.movementType = ScrollRect.MovementType.Clamped;
        sr.scrollSensitivity = 36f;

        return crt;
    }

    private Text CreateText(Transform parent, string name, string content, int fontSize, FontStyle style, Color color, TextAnchor align)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
        go.transform.SetParent(parent, false);
        var txt = go.GetComponent<Text>();
        txt.font = _font;
        txt.text = content;
        txt.fontSize = fontSize;
        txt.fontStyle = style;
        txt.color = color;
        txt.alignment = align;
        GameLocalization.EnsureThaiVerticalSafe(txt);
        return txt;
    }

    private static Image CreateChildImage(Transform parent, string name, Vector2 anchorMin, Vector2 anchorMax, Vector2 offsetMin, Vector2 offsetMax)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        go.transform.SetParent(parent, false);
        var rt = (RectTransform)go.transform;
        rt.anchorMin = anchorMin;
        rt.anchorMax = anchorMax;
        rt.offsetMin = offsetMin;
        rt.offsetMax = offsetMax;
        return go.GetComponent<Image>();
    }

    private static void StretchFill(RectTransform rt, float padX, float padY)
    {
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = new Vector2(padX, padY);
        rt.offsetMax = new Vector2(-padX, -padY);
    }

    private static void PlaceRect(RectTransform rt, Vector2 anchor, Vector2 anchoredPos, Vector2 size, Vector2? pivot = null)
    {
        rt.anchorMin = anchor;
        rt.anchorMax = anchor;
        rt.pivot = pivot ?? new Vector2(0.5f, 0.5f);
        rt.anchoredPosition = anchoredPos;
        rt.sizeDelta = size;
    }

    private static void SetFixedWidth(GameObject go, float width)
    {
        var le = go.GetComponent<LayoutElement>();
        if (le == null) le = go.AddComponent<LayoutElement>();
        le.minWidth = width;
        le.preferredWidth = width;
        le.flexibleWidth = 0f;
    }

    private static void SetFlexWidth(GameObject go, float weight)
    {
        var le = go.GetComponent<LayoutElement>();
        if (le == null) le = go.AddComponent<LayoutElement>();
        le.flexibleWidth = weight;
    }

    private static void ClearChildren(Transform parent)
    {
        for (int i = parent.childCount - 1; i >= 0; i--)
            Destroy(parent.GetChild(i).gameObject);
    }

    private static bool TryParseFloat(string s, out float value)
    {
        if (string.IsNullOrWhiteSpace(s))
        {
            value = 0f;
            return false;
        }
        return float.TryParse(s.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out value)
            || float.TryParse(s.Trim(), NumberStyles.Float, CultureInfo.CurrentCulture, out value);
    }
#else
    // Release Build Stub — โค้ด GM, Hotkey ลับ และรหัสผ่านถูกตัดออก 100% ใน Release Build!
    public static GMSystemManager Instance => null;
    public bool IsAuthenticated => false;
    public bool IsPasswordPopupOpen => false;
    public bool IsControlPanelOpen => false;
    public static GMSystemManager EnsureExists() => null;
#endif
}
