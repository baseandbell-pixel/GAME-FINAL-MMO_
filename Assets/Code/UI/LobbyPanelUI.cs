using System.Collections.Generic;
using Fusion;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

/// <summary>
/// หน้า Lobby รอผู้เล่น 4 คนสไตล์ Dark-Fantasy Campfire (จัดระเบียบแถบ Header / Left Grimoire Sidebar / Footer Bar คมชัดไร้การทับซ้อน):
///   - ปิด UI สี่เหลี่ยมเดิมของ Prefab ถาวร (ไม่ปล่อยให้ปุ่ม PLAY เก่าเด้งกลับมาซ้อนทับ!)
///   - ขอบจอใส่ Vignette อุ่นบางๆ เพิ่มมิติให้ฉาก 3D ตรงกลางโดดเด่นเต็มตา
///   - แถบซ้าย Grimoire Leather Sidebar (96px) พร้อมตรา CompassRose ด้านบน, 4 ปุ่มสล็อตวาดมือพร้อมป้ายชื่อย่ออ่านง่าย และตราครั่ง WaxSeal ด้านล่าง
///   - แถบบนจัดเรียงสมมาตร: ป้ายผู้เล่น 4 ที่นั่ง (236x64) + แถบทรัพย์สินและฮีโร่ (Gold | Level | Hero) สูงเท่ากับปุ่มสลับภาษา EN ⇄ ไทย เป๊ะ
///   - แถบล่างจัดเรียงเป็นระเบียบ: ← LEAVE [ESC] + แถบสถานะปาร์ตี้ฝั่งซ้าย และปุ่ม PLAY (Host) + READY เรืองแสงฝั่งขวาพร้อม Auto-Fit ฟอนต์ไม่ล้นกรอบ
/// </summary>
public class LobbyPanelUI : MonoBehaviour
{
    [Header("Cards (exactly 4 - one per seat)")]
    public PlayerCardUI[] cards = new PlayerCardUI[LobbyNetwork.MaxPlayers];

    [Header("3D Lobby Stage & Slots")]
    public GameObject lobbyStage;
    public GameObject[] characterSlots = new GameObject[LobbyNetwork.MaxPlayers];

    [Header("Avatars (drop your avatar sprites here)")]
    public Sprite[] avatarSprites = new Sprite[LobbyNetwork.AvatarCount];

    [Header("Controls (Preserved Prefab Refs)")]
    public Button readyButton;
    public TMP_Text readyButtonLabel;
    public Button playButton;
    public TMP_Text playButtonLabel;
    [Tooltip("Hide the PLAY button entirely for players that are not the first player.")]
    public bool hidePlayForNonHost = true;
    [Tooltip("Everybody in the room has to be ready before PLAY becomes clickable.")]
    public bool requireAllReady = true;
    [Tooltip("Smallest number of players the first player can start the map with.")]
    public int minPlayersToStart = 1;
    public Button leaveButton;
    public Button editPlayerButton;
    public TMP_Text statusText;

    [Header("Edit popup")]
    public EditPlayerPanelUI editPlayerPanel;

    [Tooltip("How often the cards are refreshed, in seconds.")]
    public float refreshInterval = 0.1f;

    [Header("Host change notice")]
    [Tooltip("How long the 'new host' message stays on the status line, in seconds.")]
    public float hostNoticeDuration = 4f;

    // พาเล็ตสี Dark Fantasy Campfire & Grimoire Gold
    private static readonly Color GoldBright = new Color(0.98f, 0.85f, 0.46f, 1f);
    private static readonly Color GoldAntique = new Color(0.78f, 0.64f, 0.36f, 1f);
    private static readonly Color IvoryText = new Color(0.96f, 0.94f, 0.89f, 1f);
    private static readonly Color MutedGold = new Color(0.78f, 0.72f, 0.58f, 0.92f);
    private static readonly Color CrimsonGlow = new Color(0.92f, 0.18f, 0.15f, 1f);
    private static readonly Color EmeraldGlow = new Color(0.24f, 0.82f, 0.46f, 1f);

    private struct SeatCrestUI
    {
        public Image plaqueImg;
        public Button seatButton;
        public Button kickButton;
        public GameObject filledGroup;
        public Image avatarImg;
        public Text unknownAvatarText;
        public Image hostCrownImg;
        public Text nameText;
        public Image readyRibbonImg;
        public Text readyText;
        public GameObject emptyGroup;
        public Text emptyText;
    }

    private struct OverheadReadyBadgeUI
    {
        public GameObject root;
        public RectTransform rect;
        public Image bgImg;
        public Text questionOrbText;
        public Text nameText;
        public Text statusText;
    }

    private readonly OverheadReadyBadgeUI[] _overheadReadyBadges = new OverheadReadyBadgeUI[LobbyNetwork.MaxPlayers];
    private Camera _lobbyStageCam;

    private sealed class LobbyButtonHoverSfx : MonoBehaviour, IPointerEnterHandler
    {
        public Button targetButton;
        public void OnPointerEnter(PointerEventData eventData)
        {
            if (targetButton != null && targetButton.interactable)
            {
                if (GUIControl.Instance != null) GUIControl.Instance.PlayButtonHoverSound();
                else GameAudioManager.PlayUiHover();
            }
        }
    }

    private static void AttachHoverSfx(Button btn)
    {
        if (btn == null) return;
        var hook = btn.gameObject.GetComponent<LobbyButtonHoverSfx>();
        if (hook == null) hook = btn.gameObject.AddComponent<LobbyButtonHoverSfx>();
        hook.targetButton = btn;
    }

    float _nextRefresh;
    string _notice;
    float _noticeUntil;
    readonly List<LobbyPlayer> _sorted = new List<LobbyPlayer>();

    // Campfire Grimoire HUD Elements
    private Font _font;
    private GameObject _hudOverlayRoot;
    private RectTransform _topHeaderStripRect;
    private readonly SeatCrestUI[] _seatCrests = new SeatCrestUI[LobbyNetwork.MaxPlayers];

    // Live 3D Hero Swap in Lobby Seats
    private readonly int[] _seatVisualHeroIds = { -1, -1, -1, -1, -1, -1, -1, -1 };
    private readonly GameObject[] _seatDynamicModels = new GameObject[LobbyNetwork.MaxPlayers];
    private readonly float[] _seatGroundWorldY = new float[LobbyNetwork.MaxPlayers];
    private readonly bool[] _seatHasGroundY = new bool[LobbyNetwork.MaxPlayers];
    private readonly bool[] _seatNeedsGroundSnap = new bool[LobbyNetwork.MaxPlayers];
    private int _lastLaidOutRoomCap = -1;

    // Lobby Chat & Copy Room
    private readonly List<string> _lobbyChatLines = new List<string>(24);
    private string _lastChatSessionKey = string.Empty;
    private CanvasGroup _lobbyChatGroup;
    private Text _lobbyChatFeedText;
    private InputField _lobbyChatInput;
    private Text _lobbyChatPlaceholder;
    private Text _lobbyChatSendLabel;
    private float _lobbyChatLastActivityAt = -100f;
    private Button _copyRoomBtn;
    private Text _copyRoomLabel;

    // Left Rail
    private readonly Image[] _railSlotBgs = new Image[4];
    private readonly Text[] _railCaptionTexts = new Text[4];
    private GameObject _railTooltipObj;
    private RectTransform _railTooltipRect;
    private Text _railTooltipText;

    // Optional Side Info Drawer (Room Info / Controls Guide)
    private GameObject _sideDrawerObj;
    private Text _sideDrawerTitle;
    private Text _sideDrawerBody;
    private int _activeDrawerMode; // 0 = closed, 1 = room info, 2 = controls guide

    // Top-Right Profile & Gold Bar
    private Text _topGoldText;
    private Text _topLevelText;
    private Image _topHeroCrestIcon;
    private Text _topHeroNameText;

    // Bottom-Left Controls
    private Button _newLeaveBtn;
    private Text _newLeaveLabel;
    private Text _newStatusText;

    // Bottom-Right Action Cluster
    private Image _readyGlowImg;
    private Button _newReadyBtn;
    private Image _newReadyImg;
    private Text _newReadyLabel;
    private Image _playGlowImg;
    private Button _newPlayBtn;
    private Image _newPlayImg;
    private Text _newPlayLabel;
    private bool _cachedLocalReady;
    private bool _cachedCanStartPlay;
    private bool _mandatoryPopupTriggeredThisRoom;
    private bool _launchCountdownActive;
    private float _launchCountdownRemain;
    private int _lastCountdownSec = -1;

    // Procedural Sprites
    private readonly List<Texture2D> _genTextures = new List<Texture2D>();
    private readonly List<Sprite> _genSprites = new List<Sprite>();
    private Sprite _edgeVignetteSprite;
    private Sprite _radialGlowSprite;
    private Sprite _circleMaskSprite;

    // B5: Non-destructive Dark-Fantasy Dusk & Campfire 3D Stage Atmosphere (restored cleanly on disable)
    private bool _atmosphereSaved;
    private Color _savedAmbientLight;
    private float _savedAmbientIntensity;
    private bool _savedFog;
    private Color _savedFogColor;
    private float _savedFogDensity;
    private FogMode _savedFogMode;
    private Light _savedMainSun;
    private float _savedSunIntensity;
    private Color _savedSunColor;
    private Light _campfireLight;
    private GameObject _campfireLightGo;

    void Awake()
    {
        _font = UITheme.GetFont();
        BuildCampfireLobbyHud();
    }

    void OnDestroy()
    {
        RestoreLobbyAtmosphere();
        if (_campfireLightGo != null) Destroy(_campfireLightGo);
        GameLocalization.LanguageChanged -= OnLanguageChanged;
        for (int i = 0; i < _genSprites.Count; i++)
            if (_genSprites[i] != null) Destroy(_genSprites[i]);
        _genSprites.Clear();
        for (int i = 0; i < _genTextures.Count; i++)
            if (_genTextures[i] != null) Destroy(_genTextures[i]);
        _genTextures.Clear();
    }

    void OnEnable()
    {
        if (lobbyStage != null) lobbyStage.SetActive(true);
        ApplyLobbyDuskAtmosphere();
        EnsureLegacyChildrenHidden();

        _activeDrawerMode = 0;
        _mandatoryPopupTriggeredThisRoom = false;
        _launchCountdownActive = false;
        _lastCountdownSec = -1;
        if (_sideDrawerObj != null) _sideDrawerObj.SetActive(false);
        HideRailTooltip();

        if (_newLeaveBtn != null) _newLeaveBtn.interactable = true;

        if (LobbyNetwork.Instance != null) LobbyNetwork.Instance.OnMasterClientChanged += OnMasterClientChanged;
        GameLocalization.LanguageChanged -= OnLanguageChanged;
        GameLocalization.LanguageChanged += OnLanguageChanged;
        LobbyPlayer.OnLobbyChatReceived -= OnLobbyChatMessage;
        LobbyPlayer.OnLobbyChatReceived += OnLobbyChatMessage;
        LobbyPlayer.OnLocalKicked -= OnLocalKickedByHost;
        LobbyPlayer.OnLocalKicked += OnLocalKickedByHost;

        string activeSessionKey = (LobbyNetwork.Instance != null && !string.IsNullOrEmpty(LobbyNetwork.Instance.LastSessionName))
            ? LobbyNetwork.Instance.LastSessionName
            : "__local_lobby__";
        if (!string.Equals(_lastChatSessionKey, activeSessionKey, System.StringComparison.Ordinal) || _lobbyChatLines.Count == 0)
        {
            _lastChatSessionKey = activeSessionKey;
            _lobbyChatLines.Clear();
            AppendSystemChatLine(GameLocalization.T(
                "Welcome to the Party Lobby! Press [Enter] to chat with teammates.",
                "ยินดีต้อนรับสู่ห้องปาร์ตี้! กด [Enter] เพื่อพิมพ์แชทกับเพื่อนร่วมทีม"));
        }
        else
        {
            RefreshLobbyChatFeed();
        }

        RefreshRailCaptions();
        RefreshProfileWealthHeader();
        Refresh();
    }

    void OnDisable()
    {
        _mandatoryPopupTriggeredThisRoom = false;
        _launchCountdownActive = false;
        _lastCountdownSec = -1;
        RestoreLobbyAtmosphere();
        if (lobbyStage != null) lobbyStage.SetActive(false);
        if (LobbyNetwork.Instance != null) LobbyNetwork.Instance.OnMasterClientChanged -= OnMasterClientChanged;
        GameLocalization.LanguageChanged -= OnLanguageChanged;
        LobbyPlayer.OnLobbyChatReceived -= OnLobbyChatMessage;
        LobbyPlayer.OnLocalKicked -= OnLocalKickedByHost;
    }

    private void ApplyLobbyDuskAtmosphere()
    {
        if (lobbyStage == null) return;
        if (!_atmosphereSaved)
        {
            _savedAmbientLight = RenderSettings.ambientLight;
            _savedAmbientIntensity = RenderSettings.ambientIntensity;
            _savedFog = RenderSettings.fog;
            _savedFogColor = RenderSettings.fogColor;
            _savedFogDensity = RenderSettings.fogDensity;
            _savedFogMode = RenderSettings.fogMode;

            // หา Directional Light หลักในฉาก Lobby เพื่อปรับลดความจ้าให้เป็นแสงพลบค่ำแบบ Dark Fantasy
            _savedMainSun = RenderSettings.sun;
            if (_savedMainSun == null)
            {
                var lights = FindObjectsByType<Light>(FindObjectsInactive.Exclude);
                for (int i = 0; i < lights.Length; i++)
                {
                    if (lights[i] != null && lights[i].type == LightType.Directional)
                    {
                        _savedMainSun = lights[i];
                        break;
                    }
                }
            }
            if (_savedMainSun != null)
            {
                _savedSunIntensity = _savedMainSun.intensity;
                _savedSunColor = _savedMainSun.color;
            }
            _atmosphereSaved = true;
        }

        RenderSettings.ambientLight = new Color(0.22f, 0.19f, 0.27f, 1f);
        RenderSettings.ambientIntensity = 0.72f;
        RenderSettings.fog = true;
        RenderSettings.fogMode = FogMode.ExponentialSquared;
        RenderSettings.fogColor = new Color(0.085f, 0.075f, 0.12f, 1f);
        RenderSettings.fogDensity = 0.012f;

        if (_savedMainSun != null)
        {
            _savedMainSun.intensity = Mathf.Min(_savedSunIntensity * 0.52f, 0.78f);
            _savedMainSun.color = new Color(0.86f, 0.72f, 0.64f, 1f);
        }

        // สร้างแสงกองไฟอุ่นๆ ส่องกระทบฮีโร่ในฉาก 3D Lobby (กระพริบเบาๆ ใน Update)
        if (_campfireLightGo == null)
        {
            _campfireLightGo = new GameObject("LobbyCampfireWarmLight");
            _campfireLightGo.transform.SetParent(lobbyStage.transform, false);
            _campfireLight = _campfireLightGo.AddComponent<Light>();
            _campfireLight.type = LightType.Point;
            _campfireLight.color = new Color(1.00f, 0.58f, 0.24f, 1f);
            _campfireLight.intensity = 5.2f;
            _campfireLight.range = 16f;
            _campfireLight.shadows = LightShadows.None;
        }

        Vector3 firePos = lobbyStage.transform.position + new Vector3(-2.4f, 1.45f, 2.2f);
        if (characterSlots != null && characterSlots.Length > 0 && characterSlots[0] != null)
            firePos = characterSlots[0].transform.position + new Vector3(-1.8f, 1.35f, 1.6f);
        _campfireLightGo.transform.position = firePos;
        _campfireLightGo.SetActive(true);
    }

    private void RestoreLobbyAtmosphere()
    {
        if (_campfireLightGo != null)
            _campfireLightGo.SetActive(false);

        if (!_atmosphereSaved) return;
        _atmosphereSaved = false;

        RenderSettings.ambientLight = _savedAmbientLight;
        RenderSettings.ambientIntensity = _savedAmbientIntensity;
        RenderSettings.fog = _savedFog;
        RenderSettings.fogColor = _savedFogColor;
        RenderSettings.fogDensity = _savedFogDensity;
        RenderSettings.fogMode = _savedFogMode;

        if (_savedMainSun != null)
        {
            _savedMainSun.intensity = _savedSunIntensity;
            _savedMainSun.color = _savedSunColor;
        }
    }

    void OnLanguageChanged()
    {
        RefreshRailCaptions();
        RefreshProfileWealthHeader();
        RefreshLobbyChatLabels();
        Refresh();
        if (_activeDrawerMode > 0) RefreshDrawerContent();
    }

    void OnMasterClientChanged(PlayerRef master, bool localIsMaster)
    {
        _notice = localIsMaster
            ? GameLocalization.T("The host left — you are the host now.", "หัวหน้าห้องออกแล้ว — คุณคือหัวหน้าห้องคนใหม่")
            : GameLocalization.Tf("The host left — {0} is the host now.", "หัวหน้าห้องออกแล้ว — {0} เป็นหัวหน้าห้องคนใหม่", NickOf(master));
        _noticeUntil = Time.unscaledTime + hostNoticeDuration;
        AppendSystemChatLine(_notice);
        Refresh();
    }

    private void OnLocalKickedByHost(string hostName)
    {
        _notice = GameLocalization.Tf("Removed from room by {0}.", "ถูกเชิญออกจากห้องโดย {0}", hostName);
        _noticeUntil = Time.unscaledTime + 5f;
    }

    string NickOf(PlayerRef player)
    {
        foreach (var p in LobbyPlayer.All)
        {
            if (p != null && p.Object != null && p.Object.IsValid && p.Object.InputAuthority == player)
                return p.Nick.Value;
        }
        return $"Player {player.PlayerId}";
    }

    void Update()
    {
        if (_campfireLight != null && _campfireLightGo != null && _campfireLightGo.activeInHierarchy)
        {
            float t = Time.unscaledTime;
            float flicker = Mathf.Sin(t * 6.8f) * 0.42f + Mathf.Sin(t * 14.3f) * 0.22f;
            _campfireLight.intensity = 5.2f + flicker;
        }

        // D4: นับถอยหลัง 3-2-1 ก่อนดึงเพื่อนร่วมทีมเข้าเกม (Host กดซ้ำเพื่อยกเลิกได้ หรือยกเลิกอัตโนมัติถ้ามีคนยกเลิกพร้อม)
        if (_launchCountdownActive)
        {
            var net = LobbyNetwork.Instance;
            if (net == null || !net.IsFirstPlayer || !_cachedCanStartPlay)
            {
                CancelLaunchCountdown(notify: true);
            }
            else
            {
                _launchCountdownRemain -= Time.unscaledDeltaTime;
                int sec = Mathf.CeilToInt(_launchCountdownRemain);
                if (sec > 0 && sec != _lastCountdownSec)
                {
                    _lastCountdownSec = sec;
                    PlayUiClick();
                    _notice = GameLocalization.Tf("Launching adventure in {0}...", "กำลังเริ่มการผจญภัยใน {0} วินาที...", sec);
                    _noticeUntil = Time.unscaledTime + 1.5f;
                    if (_newPlayLabel != null)
                        _newPlayLabel.text = GameLocalization.Tf("CANCEL ({0}s)", "ยกเลิก ({0}วิ)", sec);
                    if (_newStatusText != null)
                        _newStatusText.text = _notice;
                }
                if (_launchCountdownRemain <= 0f)
                {
                    _launchCountdownActive = false;
                    _lastCountdownSec = -1;
                    if (_newPlayBtn != null) _newPlayBtn.interactable = false;
                    net.StartGame();
                }
            }
        }

        float pulse = 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * 3.2f);
        if (_readyGlowImg != null)
        {
            Color rc = _cachedLocalReady ? EmeraldGlow : CrimsonGlow;
            rc.a = _cachedLocalReady ? (0.30f + 0.16f * pulse) : (0.38f + 0.22f * pulse);
            _readyGlowImg.color = rc;
        }
        if (_playGlowImg != null)
        {
            Color pc = GoldBright;
            pc.a = _cachedCanStartPlay ? (0.34f + 0.24f * pulse) : 0f;
            _playGlowImg.color = pc;
        }

        // จางกล่อง Lobby Chat เล็กน้อยตอนไม่ใช้งาน เพื่อไม่ให้แย่งซีนฉาก 3D
        bool chatFocused = _lobbyChatInput != null && _lobbyChatInput.isFocused;
        if (_lobbyChatGroup != null)
        {
            float targetAlpha = (chatFocused || Time.unscaledTime - _lobbyChatLastActivityAt < 10f) ? 0.96f : 0.48f;
            _lobbyChatGroup.alpha = Mathf.MoveTowards(_lobbyChatGroup.alpha, targetAlpha, Time.unscaledDeltaTime * 2.5f);
        }

        var kb = Keyboard.current;
        bool charSelectOpen = CharacterSelectPopupUI.Instance != null && CharacterSelectPopupUI.Instance.IsOpen;
        bool confirmOpen = GrimoireConfirmModalUI.IsAnyOpen;

        bool localNetValid = LobbyPlayer.Local != null && LobbyPlayer.Local.Object != null && LobbyPlayer.Local.Object.IsValid;
        if (!_mandatoryPopupTriggeredThisRoom && !charSelectOpen &&
            localNetValid && !LobbyPlayer.Local.HasCharacterCreated &&
            !CharacterProfileManager.HasAnyCreatedProfile() &&
            _hudOverlayRoot != null && _hudOverlayRoot.activeInHierarchy)
        {
            _mandatoryPopupTriggeredThisRoom = true;
            var charSelect = CharacterSelectPopupUI.Instance != null
                ? CharacterSelectPopupUI.Instance
                : FindAnyObjectByType<CharacterSelectPopupUI>(FindObjectsInactive.Include);
            if (charSelect != null)
            {
                bool restoreStage = lobbyStage != null && lobbyStage.activeSelf;
                if (restoreStage) lobbyStage.SetActive(false);
                charSelect.OpenForMandatoryCreation(
                    onCreated: () =>
                    {
                        if (this != null && gameObject.activeInHierarchy && restoreStage && lobbyStage != null)
                            lobbyStage.SetActive(true);
                        if (LobbyPlayer.Local != null)
                            LobbyPlayer.Local.SyncActiveHeroFromProfileManager();
                        if (this != null)
                        {
                            RefreshProfileWealthHeader();
                            Refresh();
                        }
                    },
                    onCancelled: null,
                    allowCancel: false);
                return;
            }
        }

        // กด [Enter] เพื่อเปิด/ส่ง Lobby Chat ทันที
        if (kb != null && !charSelectOpen && !confirmOpen &&
            (kb.enterKey.wasPressedThisFrame || kb.numpadEnterKey.wasPressedThisFrame))
        {
            if (chatFocused)
            {
                OnClickSendLobbyChat();
            }
            else if (_lobbyChatInput != null)
            {
                _lobbyChatInput.ActivateInputField();
                _lobbyChatLastActivityAt = Time.unscaledTime;
            }
        }

        // กด [Esc]: ปิดแชท -> ปิด Drawer -> ถามยืนยันออกจากห้อง
        if (kb != null && kb.escapeKey.wasPressedThisFrame && !confirmOpen && !GameplayInput.WasEscapeConsumedThisFrame)
        {
            if (!charSelectOpen)
            {
                if (chatFocused && EventSystem.current != null)
                {
                    EventSystem.current.SetSelectedGameObject(null);
                }
                else if (_activeDrawerMode > 0)
                    SetDrawerMode(0);
                else if (_newLeaveBtn != null && _newLeaveBtn.interactable)
                    OnClickLeave();
            }
        }

        if (Time.unscaledTime < _nextRefresh) return;
        _nextRefresh = Time.unscaledTime + refreshInterval;
        Refresh();
    }

    // ------------------------------------------------------------------ Actions

    public void OnClickReady()
    {
        if (LobbyPlayer.Local == null) return;
        PlayUiClick();
        LobbyPlayer.Local.ToggleReady();
        Refresh();
    }

    public void OnClickEditPlayer()
    {
        OpenCharacterShowcase(startInAccountProfileTab: false);
    }

    public void OnClickEditAccountProfile()
    {
        OpenCharacterShowcase(startInAccountProfileTab: true);
    }

    private void OpenCharacterShowcase(bool startInAccountProfileTab)
    {
        PlayUiClick();
        SetDrawerMode(0);

        var charSelect = CharacterSelectPopupUI.Instance != null
            ? CharacterSelectPopupUI.Instance
            : FindAnyObjectByType<CharacterSelectPopupUI>(FindObjectsInactive.Include);

        if (charSelect != null)
        {
            bool restoreStage = lobbyStage != null && lobbyStage.activeSelf;
            if (restoreStage) lobbyStage.SetActive(false);

            charSelect.OpenForLobbyEdit(() =>
            {
                if (this != null && gameObject.activeInHierarchy && restoreStage && lobbyStage != null)
                    lobbyStage.SetActive(true);
                if (this != null)
                {
                    RefreshProfileWealthHeader();
                    Refresh();
                }
            }, startInAccountProfileTab);
            return;
        }

        if (editPlayerPanel == null) return;
        if (editPlayerPanel.lobbyPanel == null) editPlayerPanel.lobbyPanel = this;
        editPlayerPanel.Open();
    }

    public void OnClickPlay()
    {
        var net = LobbyNetwork.Instance;
        if (net == null || !net.IsFirstPlayer) return;
        PlayUiClick();

        if (_launchCountdownActive)
        {
            CancelLaunchCountdown(notify: true);
            return;
        }

        _launchCountdownActive = true;
        _launchCountdownRemain = 3.0f;
        _lastCountdownSec = -1;
        AppendSystemChatLine(GameLocalization.T(
            "Host started 3s launch countdown! Click CANCEL to abort.",
            "หัวหน้าห้องเริ่มนับถอยหลัง 3 วินาทีก่อนเข้าเกม! (กดซ้ำเพื่อยกเลิกได้)"));
        if (LobbyPlayer.Local != null)
            LobbyPlayer.Local.SendLobbyChat(GameLocalization.T("★ Launching in 3... 2... 1...", "★ กำลังเริ่มเกมใน 3... 2... 1..."));
    }

    private void CancelLaunchCountdown(bool notify)
    {
        if (!_launchCountdownActive) return;
        _launchCountdownActive = false;
        _lastCountdownSec = -1;
        if (notify)
        {
            _notice = GameLocalization.T("Launch countdown cancelled.", "ยกเลิกการนับถอยหลังเริ่มเกมแล้ว");
            _noticeUntil = Time.unscaledTime + 3.0f;
            AppendSystemChatLine(_notice);
        }
        Refresh();
    }

    public void OnClickLeave()
    {
        PlayUiClick();
        GrimoireConfirmModalUI.Show(
            GameLocalization.T("LEAVE PARTY ROOM?", "ออกจากห้องปาร์ตี้หรือไม่?"),
            GameLocalization.T(
                "Return to the Room Browser? You can rejoin or create a new realm anytime.",
                "ต้องการออกจากห้องนี้เพื่อกลับหน้ารวมห้องหรือไม่?"),
            GameLocalization.T("Leave Room", "ออกจากห้อง"),
            GameLocalization.T("Stay", "อยู่ต่อ"),
            ExecuteLeaveLobbyNow,
            isDanger: true);
    }

    private void ExecuteLeaveLobbyNow()
    {
        if (_newLeaveBtn != null) _newLeaveBtn.interactable = false;
        if (_newReadyBtn != null) _newReadyBtn.interactable = false;
        if (_newPlayBtn != null) _newPlayBtn.interactable = false;

        if (LobbyNetwork.Instance != null)
            LobbyNetwork.Instance.LeaveLobby();
    }

    private void OnClickKickSeat(int seatIdx)
    {
        if (seatIdx < 0 || seatIdx >= _sorted.Count) return;
        var net = LobbyNetwork.Instance;
        if (net == null || !net.IsFirstPlayer) return;

        var target = _sorted[seatIdx];
        if (target == null || target == LobbyPlayer.Local) return;
        string targetName = !string.IsNullOrWhiteSpace(target.Nick.Value) ? target.Nick.Value : $"Player #{seatIdx + 1}";

        GrimoireConfirmModalUI.Show(
            GameLocalization.T("KICK PLAYER?", "เชิญผู้เล่นออกจากห้อง?"),
            GameLocalization.Tf(
                "Remove {0} from this party lobby?",
                "ต้องการเชิญ {0} ออกจากห้องปาร์ตี้นี้หรือไม่?",
                targetName),
            GameLocalization.T("Kick", "เชิญออก"),
            GameLocalization.T("Cancel", "ยกเลิก"),
            () =>
            {
                if (LobbyPlayer.Local != null && target != null)
                {
                    LobbyPlayer.Local.RequestKickFromHost(target);
                    AppendSystemChatLine(GameLocalization.Tf("Host removed {0} from the room.", "หัวหน้าห้องได้เชิญ {0} ออกจากห้องแล้ว", targetName));
                }
            },
            isDanger: true);
    }

    private void OnClickCopyRoomName()
    {
        PlayUiClick();
        string roomName = GetCurrentRoomDisplayName();
        GUIUtility.systemCopyBuffer = roomName;
        _notice = GameLocalization.Tf("✓ Copied room name: {0}", "✓ คัดลอกชื่อห้องแล้ว: {0}", roomName);
        _noticeUntil = Time.unscaledTime + 3.0f;
        AppendSystemChatLine(_notice);
        Refresh();
    }

    private string GetCurrentRoomDisplayName()
    {
        var net = LobbyNetwork.Instance;
        if (net != null && net.Runner != null && net.Runner.SessionInfo.IsValid)
        {
            if (net.Runner.SessionInfo.Properties != null &&
                net.Runner.SessionInfo.Properties.TryGetValue("roomName", out var prop) &&
                prop.IsString)
                return (string)prop;
            return net.Runner.SessionInfo.Name;
        }
        return "Realm Lobby";
    }

    private void OnClickSendLobbyChat()
    {
        if (_lobbyChatInput == null) return;
        string txt = _lobbyChatInput.text != null ? _lobbyChatInput.text.Trim() : string.Empty;
        _lobbyChatInput.text = string.Empty;
        _lobbyChatLastActivityAt = Time.unscaledTime;

        if (EventSystem.current != null)
            EventSystem.current.SetSelectedGameObject(null);

        if (string.IsNullOrEmpty(txt)) return;

        if (LobbyPlayer.Local != null)
            LobbyPlayer.Local.SendLobbyChat(txt);
        else
            OnLobbyChatMessage("You", txt);
    }

    private void OnLobbyChatMessage(string sender, string message)
    {
        if (string.IsNullOrEmpty(message)) return;
        string safeSender = string.IsNullOrEmpty(sender) ? "Adventurer" : sender;
        _lobbyChatLines.Add($"<color=#F8DA76>{safeSender}:</color> {message}");
        if (_lobbyChatLines.Count > 24) _lobbyChatLines.RemoveAt(0);
        _lobbyChatLastActivityAt = Time.unscaledTime;
        RefreshLobbyChatFeed();
    }

    private void AppendSystemChatLine(string message)
    {
        if (string.IsNullOrEmpty(message)) return;
        _lobbyChatLines.Add($"<color=#96D9A6>• {message}</color>");
        if (_lobbyChatLines.Count > 24) _lobbyChatLines.RemoveAt(0);
        _lobbyChatLastActivityAt = Time.unscaledTime;
        RefreshLobbyChatFeed();
    }

    private void RefreshLobbyChatFeed()
    {
        if (_lobbyChatFeedText == null) return;
        int start = Mathf.Max(0, _lobbyChatLines.Count - 4);
        var sb = new System.Text.StringBuilder();
        for (int i = start; i < _lobbyChatLines.Count; i++)
        {
            if (i > start) sb.Append('\n');
            sb.Append(_lobbyChatLines[i]);
        }
        _lobbyChatFeedText.text = sb.ToString();
    }

    private void RefreshLobbyChatLabels()
    {
        if (_lobbyChatPlaceholder != null)
            _lobbyChatPlaceholder.text = GameLocalization.T("Press [Enter] to chat...", "กด [Enter] เพื่อพิมพ์แชท...");
        if (_lobbyChatSendLabel != null)
            _lobbyChatSendLabel.text = GameLocalization.T("SEND", "ส่ง");
        if (_copyRoomLabel != null)
            _copyRoomLabel.text = GameLocalization.T("COPY ROOM", "คัดลอกชื่อห้อง");
    }

    /// <summary>ขยายจุดยืนตัวละคร 3D บนเวที Lobby จาก 4 เป็น 8 ตำแหน่ง (แถวหน้า 4 + แถวหลัง 4 เยื้องสลับฟันปลาไม่บังกัน)</summary>
    private void EnsureEight3DCharacterSlots()
    {
        if (characterSlots == null || characterSlots.Length == 0 || characterSlots[0] == null) return;
        if (characterSlots.Length >= LobbyNetwork.MaxPlayers && characterSlots[LobbyNetwork.MaxPlayers - 1] != null) return;

        int existingLen = characterSlots.Length;
        var expanded = new GameObject[LobbyNetwork.MaxPlayers];
        for (int i = 0; i < existingLen && i < expanded.Length; i++)
            expanded[i] = characterSlots[i];

        Transform parentTr = expanded[0].transform.parent;
        Vector3 avgPos = Vector3.zero;
        Vector3 avgFwd = Vector3.zero;
        int validCnt = 0;
        for (int i = 0; i < Mathf.Min(4, existingLen); i++)
        {
            if (expanded[i] == null) continue;
            avgPos += expanded[i].transform.position;
            avgFwd += expanded[i].transform.forward;
            validCnt++;
        }
        if (validCnt > 0) avgPos /= validCnt;

        Vector3 backDir = Vector3.back;
        if (_lobbyStageCam == null && lobbyStage != null)
            _lobbyStageCam = lobbyStage.GetComponentInChildren<Camera>(true);
        if (_lobbyStageCam != null)
        {
            Vector3 awayFromCam = avgPos - _lobbyStageCam.transform.position;
            awayFromCam.y = 0f;
            if (awayFromCam.sqrMagnitude > 0.01f) backDir = awayFromCam.normalized;
        }
        else if (avgFwd.sqrMagnitude > 0.01f)
        {
            Vector3 negFwd = -avgFwd;
            negFwd.y = 0f;
            if (negFwd.sqrMagnitude > 0.01f) backDir = negFwd.normalized;
        }
        Vector3 rightDir = Vector3.Cross(Vector3.up, backDir).normalized;

        // เรียง 4 จุดแถวหน้า (0..3) จากซ้ายไปขวาตามมุมกล้อง แล้ววาง 4 จุดแถวหลัง (4..7) ตรงช่องว่างสลับฟันปลาเป๊ะๆ ไม่บังกัน!
        Vector3 p0 = expanded[0].transform.position;
        Vector3 p1 = (existingLen > 1 && expanded[1] != null) ? expanded[1].transform.position : p0 + rightDir * 2.0f;
        Vector3 p2 = (existingLen > 2 && expanded[2] != null) ? expanded[2].transform.position : p1 + rightDir * 2.0f;
        Vector3 p3 = (existingLen > 3 && expanded[3] != null) ? expanded[3].transform.position : p2 + rightDir * 2.0f;

        // วาง 4 จุดแถวหลัง (4..7) ตามเส้น Perspective Ray จากกล้องผ่านช่องว่างแถวหน้า เพื่อให้เห็นยืนสลับฟันปลาตรงช่องว่างเป๊ะๆ ไม่โดนมุมกล้องดึงเข้ากลางไปซ้อนหลังตัวแถวหน้า
        Vector3 PlaceAlongCameraGapRay(Vector3 frontAnchor, float backDist)
        {
            if (_lobbyStageCam != null)
            {
                Vector3 camPos = _lobbyStageCam.transform.position;
                Vector3 rayXZ = frontAnchor - camPos;
                rayXZ.y = 0f;
                float frontDepth = Vector3.Dot(rayXZ, backDir);
                if (frontDepth > 0.5f)
                {
                    float scale = (frontDepth + backDist) / frontDepth;
                    return new Vector3(camPos.x + rayXZ.x * scale, frontAnchor.y, camPos.z + rayXZ.z * scale);
                }
            }
            return frontAnchor + backDir * backDist;
        }

        Vector3[] backRowPositions =
        {
            PlaceAlongCameraGapRay(Vector3.Lerp(p0, p1, 0.50f), 2.10f), // Slot 4: กลางช่องว่างระหว่างซ้ายนอกกับซ้ายใน (ตรงช่องว่างสายตาเป๊ะ)
            PlaceAlongCameraGapRay(Vector3.Lerp(p1, p2, 0.24f), 2.25f), // Slot 5: ซ้ายกลางถนน (ช่องว่างตรงกลางขนาดใหญ่)
            PlaceAlongCameraGapRay(Vector3.Lerp(p1, p2, 0.76f), 2.25f), // Slot 6: ขวากลางถนน (ช่องว่างตรงกลางขนาดใหญ่)
            PlaceAlongCameraGapRay(Vector3.Lerp(p2, p3, 0.50f), 2.10f)  // Slot 7: กลางช่องว่างระหว่างขวาในกับขวานอก (ตรงช่องว่างสายตาเป๊ะ)
        };

        for (int i = 0; i < LobbyNetwork.MaxPlayers; i++)
        {
            if (expanded[i] != null) continue;
            GameObject refFront = expanded[i % Mathf.Max(1, Mathf.Min(4, existingLen))] ?? expanded[0];
            var backSlot = new GameObject($"LobbySeat3D_{i}");
            if (parentTr != null) backSlot.transform.SetParent(parentTr, true);

            int backIdx = Mathf.Clamp(i - 4, 0, backRowPositions.Length - 1);
            backSlot.transform.position = backRowPositions[backIdx];
            backSlot.transform.rotation = refFront.transform.rotation;
            backSlot.transform.localScale = refFront.transform.localScale;
            backSlot.SetActive(false);
            expanded[i] = backSlot;
        }

        characterSlots = expanded;
    }

    private void SyncLobby3DHeroEquipment(int slotIndex, LobbyPlayer p)
    {
        if (p == null || slotIndex < 0 || slotIndex >= _seatDynamicModels.Length) return;
        GameObject model = _seatDynamicModels[slotIndex];
        if (model == null) return;
        var eqVis = model.GetComponent<PlayerEquipmentVisuals>();
        if (eqVis == null) return;

        eqVis.ApplyAppearance(p.AppearanceCode, force: false);
        eqVis.ApplyLoadout(
            p.EquippedWeaponId.Value,
            p.EquippedShieldId.Value,
            p.EquippedArmorId.Value,
            p.EquippedPantsId.Value,
            p.EquippedWeaponEnh,
            force: false);
        bool hasWeapon = !string.IsNullOrEmpty(p.EquippedWeaponId.Value);
        eqVis.SetCombatStance(hasWeapon);
        foreach (var anim in model.GetComponentsInChildren<Animator>(true))
        {
            if (!anim.isActiveAndEnabled || anim.runtimeAnimatorController == null) continue;
            foreach (var param in anim.parameters)
            {
                if (param.type == AnimatorControllerParameterType.Bool && param.name == "InCombat")
                    anim.SetBool(param.nameHash, hasWeapon);
            }
        }
    }

    private void SyncLobby3DHeroSlot(int slotIndex, bool hasPlayer, int heroId)
    {
        EnsureEight3DCharacterSlots();
        if (characterSlots == null || slotIndex < 0 || slotIndex >= characterSlots.Length) return;
        GameObject slotObj = characterSlots[slotIndex];
        if (slotObj == null) return;

        if (slotObj.activeSelf != hasPlayer)
            slotObj.SetActive(hasPlayer);

        if (!hasPlayer) return;
        if (heroId < 0)
        {
            // เพื่อนที่ยังไม่สร้างตัวละคร: ซ่อนโมเดล 3D ออกทั้งหมด (แสดงเป็น "?" แทนจนกว่าจะสร้างเสร็จ!)
            if (_seatDynamicModels[slotIndex] != null)
            {
                Destroy(_seatDynamicModels[slotIndex]);
                _seatDynamicModels[slotIndex] = null;
            }
            _seatVisualHeroIds[slotIndex] = -1;
            for (int c = 0; c < slotObj.transform.childCount; c++)
                slotObj.transform.GetChild(c).gameObject.SetActive(false);
            var rootRends = slotObj.GetComponents<Renderer>();
            for (int r = 0; r < rootRends.Length; r++)
                rootRends[r].enabled = false;
            return;
        }
        if (_seatVisualHeroIds[slotIndex] == heroId && _seatDynamicModels[slotIndex] != null) return;

        var charSelect = CharacterSelectPopupUI.Instance != null
            ? CharacterSelectPopupUI.Instance
            : FindAnyObjectByType<CharacterSelectPopupUI>(FindObjectsInactive.Include);

        GameObject prefab = null;
        if (charSelect != null)
            prefab = heroId == 1 ? charSelect.ElaraPreviewPrefab : charSelect.AureliaPreviewPrefab;

        if (prefab == null) return;

        // 1. วัดระดับพื้นถนน/พื้นยืนจริงของช่องนี้ก่อนซ่อนหุ่นเดิม (ป้องกันขาตัวละครจมดินหรือลอย!)
        if (!_seatHasGroundY[slotIndex])
        {
            _seatGroundWorldY[slotIndex] = MeasureSeatGroundWorldY(slotObj);
            _seatHasGroundY[slotIndex] = true;
        }

        // ล้างโมเดลชั่วคราวเดิมของช่องนี้ก่อนสร้างฮีโร่ใหม่
        if (_seatDynamicModels[slotIndex] != null)
        {
            Destroy(_seatDynamicModels[slotIndex]);
            _seatDynamicModels[slotIndex] = null;
        }

        // ซ่อนเมชหุ่นเดิมใน Slot เพื่อแสดงฮีโร่ตัวจริงแทน
        for (int c = 0; c < slotObj.transform.childCount; c++)
            slotObj.transform.GetChild(c).gameObject.SetActive(false);

        var rootRenderers = slotObj.GetComponents<Renderer>();
        for (int r = 0; r < rootRenderers.Length; r++)
            rootRenderers[r].enabled = false;

        // สร้างใน Parent ปิดชั่วคราวแล้วถอดสคริปต์ระบบเกมออกทันที (กัน Awake/Physics/RootMotion ขยับตัวละคร)
        var tempHolder = new GameObject("TempInactiveHeroSpawn");
        tempHolder.SetActive(false);
        GameObject inst = Instantiate(prefab, tempHolder.transform);
        inst.name = $"LobbyHeroVisual_{(heroId == 1 ? "Elara" : "Aurelia")}";

        StripPreviewComponents(inst);
        var lobbyEqVis = inst.GetComponent<PlayerEquipmentVisuals>();
        if (lobbyEqVis != null) lobbyEqVis.SetManagedExternally(true);
        foreach (var anim in inst.GetComponentsInChildren<Animator>(true))
        {
            anim.applyRootMotion = false;
            anim.cullingMode = AnimatorCullingMode.AlwaysAnimate;
        }
        foreach (var smr in inst.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            smr.updateWhenOffscreen = true;

        inst.transform.SetParent(slotObj.transform, false);
        inst.transform.localPosition = Vector3.zero;
        inst.transform.localRotation = Quaternion.identity;
        inst.transform.localScale = Vector3.one;
        Destroy(tempHolder);

        if (heroId == 0)
        {
            foreach (var anim in inst.GetComponentsInChildren<Animator>(true))
            {
                if (!anim.isActiveAndEnabled || anim.runtimeAnimatorController == null) continue;
                foreach (var param in anim.parameters)
                {
                    if (param.type != AnimatorControllerParameterType.Bool) continue;
                    if (param.name == "Grounded" || param.name == "SkipDraw" || param.name == "InCombat")
                        anim.SetBool(param.nameHash, true);
                    else if (param.name == "Moving")
                        anim.SetBool(param.nameHash, false);
                }
                anim.Update(0.05f);
            }
        }

        _seatDynamicModels[slotIndex] = inst;
        _seatVisualHeroIds[slotIndex] = heroId;
        SnapSeatHeroFeetToGround(slotIndex);
        _seatNeedsGroundSnap[slotIndex] = true;
    }

    /// <summary>
    /// ลบสคริปต์และคอมโพเนนต์ฟิสิกส์ของตัวละครพรีวิวตามลำดับ Dependency ([RequireComponent])
    /// เพื่อไม่ให้ Unity แจ้ง Error "Can't remove X because Y depends on it"
    /// </summary>
    private static void StripPreviewComponents(GameObject root)
    {
        if (root == null) return;

        var pending = new List<Component>();
        pending.AddRange(root.GetComponentsInChildren<MonoBehaviour>(true));
        pending.AddRange(root.GetComponentsInChildren<CharacterController>(true));
        pending.AddRange(root.GetComponentsInChildren<Rigidbody>(true));
        pending.AddRange(root.GetComponentsInChildren<Collider>(true));

        for (int i = 0; i < pending.Count; i++)
        {
            if (pending[i] is PlayerEquipmentVisuals) continue;
            if (pending[i] is UnityEngine.Behaviour b)
                b.enabled = false;
        }

        // วนลบทีละรอบ โดยลบเฉพาะ Component ที่ไม่มี Component อื่นบน GameObject เดียวกันต้องการ ([RequireComponent])
        int maxPasses = pending.Count + 2;
        for (int pass = 0; pass < maxPasses && pending.Count > 0; pass++)
        {
            bool removedAny = false;
            for (int i = pending.Count - 1; i >= 0; i--)
            {
                Component comp = pending[i];
                if (comp == null || comp is PlayerEquipmentVisuals)
                {
                    pending.RemoveAt(i);
                    continue;
                }

                if (IsRequiredByOtherComponent(comp))
                    continue;

                DestroyImmediate(comp);
                pending.RemoveAt(i);
                removedAny = true;
            }

            if (!removedAny)
                break;
        }
    }

    private static bool IsRequiredByOtherComponent(Component target)
    {
        if (target == null || target.gameObject == null) return false;
        System.Type targetType = target.GetType();

        foreach (Component other in target.gameObject.GetComponents<Component>())
        {
            if (other == null || other == target) continue;

            object[] attrs = System.Attribute.GetCustomAttributes(other.GetType(), typeof(RequireComponent), true);
            for (int i = 0; i < attrs.Length; i++)
            {
                if (attrs[i] is RequireComponent req)
                {
                    if ((req.m_Type0 != null && req.m_Type0.IsAssignableFrom(targetType)) ||
                        (req.m_Type1 != null && req.m_Type1.IsAssignableFrom(targetType)) ||
                        (req.m_Type2 != null && req.m_Type2.IsAssignableFrom(targetType)))
                    {
                        return true;
                    }
                }
            }
        }

        return false;
    }

    void LateUpdate()
    {
        for (int i = 0; i < _seatNeedsGroundSnap.Length; i++)
        {
            if (!_seatNeedsGroundSnap[i]) continue;
            _seatNeedsGroundSnap[i] = false;
            SnapSeatHeroFeetToGround(i);
        }

        Update3DOverheadReadyBadges();
    }

    private void Update3DOverheadReadyBadges()
    {
        bool stageActive = lobbyStage != null && lobbyStage.activeInHierarchy && _hudOverlayRoot != null && _hudOverlayRoot.activeInHierarchy;
        bool popupBlocking = CharacterSelectPopupUI.Instance != null && CharacterSelectPopupUI.Instance.IsOpen;
        if (!stageActive || popupBlocking)
        {
            for (int i = 0; i < _overheadReadyBadges.Length; i++)
            {
                if (_overheadReadyBadges[i].root != null && _overheadReadyBadges[i].root.activeSelf)
                    _overheadReadyBadges[i].root.SetActive(false);
            }
            return;
        }

        if (_lobbyStageCam == null || !_lobbyStageCam.isActiveAndEnabled)
            _lobbyStageCam = lobbyStage.GetComponentInChildren<Camera>(false);
        Camera cam = _lobbyStageCam != null ? _lobbyStageCam : MultiplayerPerformanceManager.CachedMainCamera;
        if (cam == null) return;

        // คำนวณกรอบหน้า/ศีรษะของฮีโร่แถวหน้า (0..3) ในพิกัดหน้าจอ เพื่อไม่ให้ป้ายชื่อของตัวละครเตี้ยแถวหลัง (เช่น Elara) มาบังหน้าฮีโร่แถวหน้า!
        var frontFaceRects = new List<Rect>(4);
        int frontMax = Mathf.Min(4, _sorted.Count);
        for (int f = 0; f < frontMax; f++)
        {
            if (_sorted[f] == null || characterSlots == null || f >= characterSlots.Length || characterSlots[f] == null) continue;
            if (TryComputeLobbyHeroUpperBodyViewportRect(f, cam, out Rect faceRect))
                frontFaceRects.Add(faceRect);
        }

        const float badgeHalfW = 0.044f;
        const float badgeHalfH = 0.023f;
        const float minVy = 0.20f;
        const float maxVy = 0.815f;

        var net = LobbyNetwork.Instance;
        var placedBadges = new List<(int seat, Vector2 vp)>(LobbyNetwork.MaxPlayers);
        for (int i = 0; i < LobbyNetwork.MaxPlayers; i++)
        {
            var badge = _overheadReadyBadges[i];
            if (badge.root == null) continue;

            bool hasPlayer = i < _sorted.Count && _sorted[i] != null && characterSlots != null && i < characterSlots.Length && characterSlots[i] != null;
            if (!hasPlayer)
            {
                if (badge.root.activeSelf) badge.root.SetActive(false);
                continue;
            }

            var p = _sorted[i];
            bool hasHero = p.HasCharacterCreated && p.HeroCharacterId >= 0;
            Vector3 headWorld = hasHero
                ? ResolveLobbyHeroHeadWorldPos(i)
                : characterSlots[i].transform.position + Vector3.up * 1.45f;
            if (i >= 4) headWorld += Vector3.up * 0.28f;
            Vector3 vp = cam.WorldToViewportPoint(headWorld);
            if (vp.z <= 0.1f || vp.x < -0.1f || vp.x > 1.1f || vp.y < -0.1f || vp.y > 1.15f)
            {
                if (badge.root.activeSelf) badge.root.SetActive(false);
                continue;
            }

            if (!badge.root.activeSelf) badge.root.SetActive(true);
            float vx = Mathf.Clamp(vp.x, 0.12f, 0.90f);
            float vy = Mathf.Clamp(vp.y, minVy, maxVy);

            // กันป้ายชื่อแถวหลังทับใบหน้า/ศีรษะฮีโร่แถวหน้า (โดยเฉพาะกรณี Elara เตี้ยอยู่หลัง Aurelia สูง)
            if (i >= 4 && frontFaceRects.Count > 0)
            {
                for (int pass = 0; pass < 2; pass++)
                {
                    Rect bRect = new Rect(vx - badgeHalfW, vy - badgeHalfH, badgeHalfW * 2f, badgeHalfH * 2f);
                    for (int f = 0; f < frontFaceRects.Count; f++)
                    {
                        if (bRect.Overlaps(frontFaceRects[f]))
                        {
                            vy = Mathf.Clamp(frontFaceRects[f].yMax + badgeHalfH + 0.012f, minVy, maxVy);
                            bRect = new Rect(vx - badgeHalfW, vy - badgeHalfH, badgeHalfW * 2f, badgeHalfH * 2f);
                        }
                    }
                }
            }

            // กันป้ายชื่อชนกันเอง (3 รอบ: ยกขึ้นก่อน หากติดเพดานด้านบนค่อยขยับออกด้านข้างเข้าช่องว่าง)
            for (int pass = 0; pass < 3; pass++)
            {
                for (int prev = 0; prev < placedBadges.Count; prev++)
                {
                    Vector2 otherVp = placedBadges[prev].vp;
                    if (Mathf.Abs(vx - otherVp.x) < 0.088f && Mathf.Abs(vy - otherVp.y) < 0.052f)
                    {
                        float lifted = otherVp.y + 0.054f;
                        if (lifted <= maxVy)
                        {
                            vy = lifted;
                        }
                        else
                        {
                            float dir = vx >= otherVp.x ? 1f : -1f;
                            vx = Mathf.Clamp(otherVp.x + dir * 0.092f, 0.12f, 0.90f);
                        }
                    }
                }
            }

            placedBadges.Add((i, new Vector2(vx, vy)));
            badge.rect.anchorMin = badge.rect.anchorMax = new Vector2(vx, vy);
            badge.rect.anchoredPosition = Vector2.zero;

            bool isHost = net != null && net.MasterClient.IsRealPlayer && p.Object != null && p.Object.InputAuthority == net.MasterClient;
            string nick = !string.IsNullOrWhiteSpace(p.Nick.Value) ? p.Nick.Value : $"Player {i + 1}";
            if (nick.Length > 14) nick = nick.Substring(0, 13) + "…";
            badge.nameText.text = (isHost ? "★ " : "") + nick;
            badge.nameText.color = p == LobbyPlayer.Local ? GoldBright : IvoryText;

            if (!hasHero)
            {
                if (badge.questionOrbText != null && !badge.questionOrbText.gameObject.activeSelf)
                    badge.questionOrbText.gameObject.SetActive(true);
                badge.statusText.text = GameLocalization.T("?  Creating Hero...", "?  รอสร้างตัวละคร...");
                badge.statusText.color = new Color(1.0f, 0.88f, 0.45f, 1f);
                badge.bgImg.color = new Color(0.24f, 0.16f, 0.05f, 0.92f);
                continue;
            }

            if (badge.questionOrbText != null && badge.questionOrbText.gameObject.activeSelf)
                badge.questionOrbText.gameObject.SetActive(false);
            bool ready = p.IsReady;
            badge.statusText.text = ready
                ? GameLocalization.T("✓ READY", "✓ พร้อมแล้ว")
                : GameLocalization.T("NOT READY", "ยังไม่พร้อม");
            badge.statusText.color = ready ? new Color(0.54f, 1.0f, 0.68f, 1f) : new Color(1.0f, 0.68f, 0.60f, 1f);
            badge.bgImg.color = ready ? new Color(0.08f, 0.22f, 0.13f, 0.90f) : new Color(0.24f, 0.08f, 0.09f, 0.88f);
        }
    }

    private bool TryComputeLobbyHeroUpperBodyViewportRect(int slotIndex, Camera cam, out Rect rect)
    {
        rect = default;
        if (cam == null || slotIndex < 0 || slotIndex >= _seatDynamicModels.Length) return false;
        GameObject model = _seatDynamicModels[slotIndex];
        if (model == null) return false;

        var skinned = model.GetComponentsInChildren<SkinnedMeshRenderer>(false);
        Bounds combined = default;
        bool hasBounds = false;
        for (int s = 0; s < skinned.Length; s++)
        {
            var smr = skinned[s];
            if (smr == null || !smr.enabled) continue;
            Bounds b = smr.bounds;
            if (b.size.y < 0.15f || b.size.y > 4.0f) continue;
            if (!hasBounds) { combined = b; hasBounds = true; }
            else combined.Encapsulate(b);
        }
        if (!hasBounds) return false;

        float headBotY = combined.max.y - combined.size.y * 0.44f;
        float headTopY = combined.max.y + 0.05f;
        float halfX = Mathf.Max(0.24f, combined.extents.x * 0.72f);
        Vector3 c = combined.center;

        Vector3[] pts =
        {
            new Vector3(c.x - halfX, headBotY, c.z),
            new Vector3(c.x + halfX, headBotY, c.z),
            new Vector3(c.x - halfX, headTopY, c.z),
            new Vector3(c.x + halfX, headTopY, c.z)
        };

        float minX = float.PositiveInfinity, maxX = float.NegativeInfinity;
        float minY = float.PositiveInfinity, maxY = float.NegativeInfinity;
        for (int k = 0; k < pts.Length; k++)
        {
            Vector3 vp = cam.WorldToViewportPoint(pts[k]);
            if (vp.z <= 0.1f) return false;
            if (vp.x < minX) minX = vp.x;
            if (vp.x > maxX) maxX = vp.x;
            if (vp.y < minY) minY = vp.y;
            if (vp.y > maxY) maxY = vp.y;
        }

        const float padX = 0.012f;
        const float padY = 0.008f;
        rect = Rect.MinMaxRect(minX - padX, minY - padY, maxX + padX, maxY + padY);
        return true;
    }

    private Vector3 ResolveLobbyHeroHeadWorldPos(int slotIndex)
    {
        GameObject model = (slotIndex >= 0 && slotIndex < _seatDynamicModels.Length) ? _seatDynamicModels[slotIndex] : null;
        if (model != null)
        {
            var skinned = model.GetComponentsInChildren<SkinnedMeshRenderer>(false);
            float maxY = float.NegativeInfinity;
            Vector3 centerSum = Vector3.zero;
            int cnt = 0;
            for (int i = 0; i < skinned.Length; i++)
            {
                if (skinned[i] == null || !skinned[i].enabled) continue;
                Bounds b = skinned[i].bounds;
                maxY = Mathf.Max(maxY, b.max.y);
                centerSum += b.center;
                cnt++;
            }
            if (cnt > 0 && !float.IsInfinity(maxY))
            {
                Vector3 c = centerSum / cnt;
                return new Vector3(c.x, maxY + 0.22f, c.z);
            }
        }
        GameObject slotObj = characterSlots[slotIndex];
        return slotObj.transform.position + Vector3.up * 2.15f;
    }

    private float MeasureSeatGroundWorldY(GameObject slotObj)
    {
        Vector3 origin = slotObj.transform.position + Vector3.up * 3.0f;
        RaycastHit[] hits = Physics.RaycastAll(origin, Vector3.down, 8.0f);
        bool foundFloor = false;
        float bestFloorY = float.NegativeInfinity;

        for (int i = 0; i < hits.Length; i++)
        {
            Transform hitTr = hits[i].transform;
            if (hitTr == null) continue;
            if (hitTr == slotObj.transform || hitTr.IsChildOf(slotObj.transform)) continue;
            // เลือกพื้นผิวด้านบนสุดที่อยู่ต่ำกว่าหรือใกล้ระดับ Slot
            if (hits[i].point.y <= slotObj.transform.position.y + 0.6f && hits[i].point.y > bestFloorY)
            {
                bestFloorY = hits[i].point.y;
                foundFloor = true;
            }
        }
        if (foundFloor) return bestFloorY;

        // Fallback: วัดขอบล่างสุดของหุ่นต้นฉบับใน Slot
        var origRenderers = slotObj.GetComponentsInChildren<Renderer>(false);
        float minY = float.PositiveInfinity;
        for (int i = 0; i < origRenderers.Length; i++)
        {
            if (origRenderers[i] != null && origRenderers[i].enabled)
                minY = Mathf.Min(minY, origRenderers[i].bounds.min.y);
        }
        return float.IsInfinity(minY) ? slotObj.transform.position.y : minY;
    }

    private void SnapSeatHeroFeetToGround(int slotIndex)
    {
        if (slotIndex < 0 || slotIndex >= _seatDynamicModels.Length) return;
        GameObject inst = _seatDynamicModels[slotIndex];
        if (inst == null || !_seatHasGroundY[slotIndex]) return;

        foreach (var anim in inst.GetComponentsInChildren<Animator>(true))
        {
            if (anim != null && anim.isActiveAndEnabled)
                anim.Update(0f);
        }

        // วัดขอบล่างสุดเฉพาะ SkinnedMeshRenderer (ตัวละคร+เท้า) เพื่อไม่ให้ปลายดาบใหญ่บนหลังดึงตัวละครลอย!
        float minY = float.PositiveInfinity;
        var skinned = inst.GetComponentsInChildren<SkinnedMeshRenderer>(false);
        for (int i = 0; i < skinned.Length; i++)
        {
            if (skinned[i] != null && skinned[i].enabled)
                minY = Mathf.Min(minY, skinned[i].bounds.min.y);
        }
        if (float.IsInfinity(minY))
        {
            var allRends = inst.GetComponentsInChildren<Renderer>(false);
            for (int i = 0; i < allRends.Length; i++)
            {
                if (allRends[i] != null && allRends[i].enabled)
                    minY = Mathf.Min(minY, allRends[i].bounds.min.y);
            }
        }
        if (float.IsInfinity(minY)) return;

        float targetY = _seatGroundWorldY[slotIndex] + 0.01f;
        float deltaY = targetY - minY;
        if (Mathf.Abs(deltaY) > 0.002f && Mathf.Abs(deltaY) < 4.0f)
            inst.transform.position += Vector3.up * deltaY;
    }

    private void OnClickOpenSettings()
    {
        PlayUiClick();
        SetDrawerMode(0);
        if (GUIControl.Instance != null)
            GUIControl.Instance.OpenOptionsFromLobby();
    }

    private void SetDrawerMode(int mode)
    {
        _activeDrawerMode = (_activeDrawerMode == mode) ? 0 : mode;
        if (_sideDrawerObj != null)
            _sideDrawerObj.SetActive(_activeDrawerMode > 0);
        if (_activeDrawerMode > 0)
            RefreshDrawerContent();
        UpdateRailSlotHighlights();
    }

    // ------------------------------------------------------------------ Live State Refresh

    void Refresh()
    {
        // ป้องกันไม่ให้ Legacy Prefab UI เด้งกลับมาซ้อนทับเด็ดขาด
        EnsureLegacyChildrenHidden();

        _sorted.Clear();
        for (int i = LobbyPlayer.All.Count - 1; i >= 0; i--)
        {
            var p = LobbyPlayer.All[i];
            if (p == null || p.Object == null || !p.Object.IsValid)
            {
                LobbyPlayer.All.RemoveAt(i);
                continue;
            }
            _sorted.Add(p);
        }
        _sorted.Sort((a, b) => a.Object.InputAuthority.PlayerId.CompareTo(b.Object.InputAuthority.PlayerId));

        var net = LobbyNetwork.Instance;
        int roomCap = net != null ? net.ActiveRoomMaxPlayers : LobbyNetwork.DefaultMaxPlayers;
        LayoutSeatCrestsForRoomCapacity(roomCap);
        bool localIsHost = net != null && net.IsFirstPlayer;
        int readyCount = 0;
        bool allHaveHeroes = _sorted.Count > 0;

        for (int i = 0; i < LobbyNetwork.MaxPlayers; i++)
        {
            bool hasPlayer = i < _sorted.Count && i < roomCap;

            if (hasPlayer)
            {
                var p = _sorted[i];
                bool hasHero = p.HasCharacterCreated && p.HeroCharacterId >= 0;
                if (!hasHero) allHaveHeroes = false;
                if (hasHero && p.IsReady) readyCount++;
                bool isHost = net != null && net.MasterClient.IsRealPlayer && p.Object.InputAuthority == net.MasterClient;
                bool isLocal = p == LobbyPlayer.Local;
                Sprite av = GetAvatar(p.AvatarIndex);
                int heroId = hasHero ? p.HeroCharacterId : -1;

                SyncLobby3DHeroSlot(i, true, heroId);
                SyncLobby3DHeroEquipment(i, p);
                UpdateSeatCrest(i, true, av, p.Nick.Value, p.IsReady, isLocal, isHost, canKick: localIsHost && !isLocal, heroCharacterId: heroId);
            }
            else
            {
                SyncLobby3DHeroSlot(i, false, -1);
                UpdateSeatCrest(i, false, null, "", false, false, false, canKick: false, heroCharacterId: -1);
            }
        }

        bool localValid = LobbyPlayer.Local != null && LobbyPlayer.Local.Object != null && LobbyPlayer.Local.Object.IsValid;
        bool localHasHero = localValid && LobbyPlayer.Local.HasCharacterCreated;
        bool localReady = localHasHero && LobbyPlayer.Local.IsReady;
        _cachedLocalReady = localReady;

        string readyLbl = !localHasHero
            ? GameLocalization.T("CREATE HERO FIRST", "สร้างตัวละครก่อน")
            : (localReady
                ? GameLocalization.T("CANCEL READY", "ยกเลิกพร้อม")
                : GameLocalization.T("READY", "พร้อม"));

        if (_newReadyBtn != null) _newReadyBtn.interactable = localHasHero;
        if (_newReadyLabel != null)
        {
            _newReadyLabel.text = readyLbl;
            _newReadyLabel.color = localReady ? new Color(0.86f, 1.00f, 0.88f, 1f) : IvoryText;
        }
        if (_newReadyImg != null)
        {
            _newReadyImg.color = localReady
                ? new Color(0.74f, 1.10f, 0.82f, 1f)
                : new Color(1.18f, 0.72f, 0.68f, 1f);
        }

        if (_newLeaveLabel != null)
            _newLeaveLabel.text = GameLocalization.T("LEAVE  [ESC]", "ออกห้อง  [ESC]");

        UpdatePlayButton(_sorted.Count, readyCount, allHaveHeroes);

        int total = _sorted.Count;
        string statusLine;
        if (_notice != null && Time.unscaledTime < _noticeUntil)
        {
            statusLine = _notice;
        }
        else
        {
            _notice = null;
            statusLine = total >= roomCap && readyCount == total
                ? GameLocalization.T("All adventurers ready!", "นักผจญภัยทุกคนพร้อมแล้ว!")
                : GameLocalization.Tf(
                    "Party  {0}/{1}   •   Ready  {2}/{0}",
                    "ปาร์ตี้  {0}/{1}   •   พร้อมแล้ว  {2}/{0}",
                    total, roomCap, readyCount);
        }

        if (_newStatusText != null)
            _newStatusText.text = statusLine;

        if (_activeDrawerMode == 1)
            RefreshDrawerContent();
    }

    private void EnsureLegacyChildrenHidden()
    {
        if (_hudOverlayRoot == null) return;
        for (int i = 0; i < transform.childCount; i++)
        {
            GameObject childGo = transform.GetChild(i).gameObject;
            if (childGo == _hudOverlayRoot) continue;
            if (editPlayerPanel != null && childGo == editPlayerPanel.gameObject) continue;
            if (childGo.activeSelf) childGo.SetActive(false);
        }
    }

    private void UpdateSeatCrest(int idx, bool occupied, Sprite avatar, string nick, bool isReady, bool isLocal, bool isHost, bool canKick, int heroCharacterId = -1)
    {
        var sc = _seatCrests[idx];
        if (sc.plaqueImg == null) return;

        sc.filledGroup.SetActive(occupied);
        sc.emptyGroup.SetActive(!occupied);

        bool canClickOwnProfile = occupied && isLocal;
        sc.plaqueImg.raycastTarget = canClickOwnProfile;
        if (sc.seatButton != null)
            sc.seatButton.interactable = canClickOwnProfile;
        if (sc.kickButton != null)
            sc.kickButton.gameObject.SetActive(occupied && canKick);

        if (!occupied)
        {
            Sprite slotBr = GrimoireTheme.GetSlotBronzeSprite();
            if (slotBr != null)
                GrimoireTheme.ApplySliced(sc.plaqueImg, slotBr, new Color(0.60f, 0.54f, 0.46f, 0.74f));
            else
                sc.plaqueImg.color = new Color(0.08f, 0.07f, 0.06f, 0.68f);

            sc.emptyText.text = GameLocalization.T("+   OPEN SEAT", "+   ที่นั่งว่าง");
            return;
        }

        Sprite plaqueSp = GrimoireTheme.GetTooltipDarkSprite();
        Color tint = isLocal
            ? new Color(1.00f, 0.92f, 0.76f, 0.98f)
            : new Color(0.86f, 0.80f, 0.72f, 0.96f);
        if (plaqueSp != null)
            GrimoireTheme.ApplySliced(sc.plaqueImg, plaqueSp, tint);
        else
            sc.plaqueImg.color = tint;

        bool creatingHero = heroCharacterId < 0;
        if (sc.avatarImg != null)
        {
            sc.avatarImg.enabled = !creatingHero;
            if (!creatingHero && avatar != null)
                sc.avatarImg.sprite = avatar;
        }
        if (sc.unknownAvatarText != null)
            sc.unknownAvatarText.gameObject.SetActive(creatingHero);

        if (sc.hostCrownImg != null)
            sc.hostCrownImg.gameObject.SetActive(isHost);

        if (sc.nameText != null)
        {
            string display = string.IsNullOrWhiteSpace(nick) ? "Adventurer" : nick;
            if (display.Length > 13) display = display.Substring(0, 12) + "…";
            sc.nameText.text = isLocal ? $"{display} ★" : display;
            sc.nameText.color = isLocal ? GoldBright : IvoryText;
        }

        if (sc.readyText != null)
        {
            if (creatingHero)
            {
                sc.readyText.text = GameLocalization.T("?  •  CREATING HERO", "?  •  รอสร้างตัวละคร");
            }
            else
            {
                string heroShort = heroCharacterId == (int)CharacterIdentityId.Elara ? "Elara" : "Aurelia";
                string readyTag = isReady
                    ? GameLocalization.T("READY", "พร้อม")
                    : GameLocalization.T("WAITING", "รอพร้อม");
                sc.readyText.text = $"{heroShort}  •  {readyTag}";
            }
        }

        if (sc.readyRibbonImg != null)
        {
            if (creatingHero)
            {
                sc.readyRibbonImg.sprite = null;
                sc.readyRibbonImg.type = Image.Type.Simple;
                sc.readyRibbonImg.color = new Color(0.52f, 0.36f, 0.08f, 0.94f);
            }
            else
            {
                Sprite rib = isReady ? GrimoireTheme.GetRibbonGreenSprite() : GrimoireTheme.GetRibbonRedSprite();
                if (rib != null)
                    GrimoireTheme.ApplySliced(sc.readyRibbonImg, rib, Color.white);
                else
                    sc.readyRibbonImg.color = isReady ? new Color(0.14f, 0.48f, 0.28f, 0.95f) : new Color(0.54f, 0.14f, 0.16f, 0.92f);
            }
        }
    }

    void UpdatePlayButton(int total, int readyCount, bool allHaveHeroes = true)
    {
        var net = LobbyNetwork.Instance;
        bool isFirstPlayer = net != null && net.IsFirstPlayer;
        bool enoughPlayers = total >= Mathf.Max(1, minPlayersToStart);
        bool allReady = !requireAllReady || (total > 0 && readyCount == total && allHaveHeroes);
        bool canPlay = isFirstPlayer && enoughPlayers && allReady && allHaveHeroes;
        _cachedCanStartPlay = canPlay;

        string lbl;
        if (_launchCountdownActive && canPlay)
        {
            int sec = Mathf.Max(1, Mathf.CeilToInt(_launchCountdownRemain));
            lbl = GameLocalization.Tf("CANCEL ({0}s)", "ยกเลิก ({0}วิ)", sec);
        }
        else
        {
            lbl = !isFirstPlayer ? GameLocalization.T("WAITING FOR HOST", "รอหัวหน้าห้อง")
                : !allHaveHeroes ? GameLocalization.T("CREATING HERO...", "รอสร้างตัวละคร...")
                : !enoughPlayers ? GameLocalization.T("WAITING FOR PLAYERS", "รอผู้เล่นเพิ่ม")
                : !allReady ? GameLocalization.T("WAITING FOR READY", "รอทุกคนพร้อม")
                : GameLocalization.T("PLAY", "เริ่มเกม");
        }

        // อัปเดตเฉพาะปุ่มใหม่ _newPlayBtn (ห้ามเปิด playButton เดิมของ Prefab!)
        if (_newPlayBtn != null)
        {
            bool showBtn = !hidePlayForNonHost || isFirstPlayer;
            if (_newPlayBtn.gameObject.activeSelf != showBtn)
                _newPlayBtn.gameObject.SetActive(showBtn);
            _newPlayBtn.interactable = canPlay;
        }
        if (_newPlayImg != null)
        {
            _newPlayImg.color = canPlay
                ? new Color(1.16f, 1.02f, 0.74f, 1f)
                : new Color(0.68f, 0.62f, 0.55f, 0.92f);
        }
        if (_newPlayLabel != null)
        {
            _newPlayLabel.text = lbl;
            _newPlayLabel.color = canPlay ? GoldBright : MutedGold;
        }
    }

    private void RefreshRailCaptions()
    {
        string[] labels =
        {
            GameLocalization.T("HERO", "ฮีโร่"),
            GameLocalization.T("ROOM", "ห้อง"),
            GameLocalization.T("KEYS", "ปุ่ม"),
            GameLocalization.T("CONFIG", "ตั้งค่า")
        };
        for (int i = 0; i < _railCaptionTexts.Length; i++)
        {
            if (_railCaptionTexts[i] != null)
                _railCaptionTexts[i].text = labels[i];
        }
    }

    private void RefreshProfileWealthHeader()
    {
        var manifest = CharacterProfileManager.LoadOrCreateManifest();
        int slot = manifest.lastSelectedSlot;
        if (slot < 0 || slot >= CharacterProfileManager.MaxProfileSlots || !manifest.slots[slot].isCreated)
        {
            slot = 0;
            for (int i = 0; i < CharacterProfileManager.MaxProfileSlots; i++)
            {
                if (manifest.slots[i].isCreated) { slot = i; break; }
            }
        }

        var summary = CharacterProfileManager.GetSlotSummary(slot);
        bool hasCreated = summary.IsCreated;
        CharacterIdentityId heroId = hasCreated ? summary.CharacterId : CharacterIdentityId.Aurelia;
        bool isElara = heroId == CharacterIdentityId.Elara;
        var roster = CharacterRosterCatalog.Get(heroId);

        if (_topGoldText != null)
            _topGoldText.text = $"{summary.Gold:N0} G";
        if (_topLevelText != null)
            _topLevelText.text = $"Lv.{Mathf.Max(1, summary.Level)}";
        if (_topHeroCrestIcon != null)
            _topHeroCrestIcon.sprite = GrimoireTheme.GetRpgIcon(isElara ? "Icon_Staff" : "Icon_Battleaxe");
        if (_topHeroNameText != null)
        {
            string heroLabel = hasCreated && !string.IsNullOrWhiteSpace(summary.ProfileName)
                ? summary.ProfileName
                : roster.DisplayName;
            if (heroLabel.Length > 11) heroLabel = heroLabel.Substring(0, 10) + "…";
            _topHeroNameText.text = heroLabel;
        }
    }

    private void RefreshDrawerContent()
    {
        if (_sideDrawerTitle == null || _sideDrawerBody == null) return;

        if (_activeDrawerMode == 1)
        {
            var net = LobbyNetwork.Instance;
            string roomName = "Realm Lobby";
            if (net != null && net.Runner != null && net.Runner.SessionInfo.IsValid)
            {
                if (net.Runner.SessionInfo.Properties != null &&
                    net.Runner.SessionInfo.Properties.TryGetValue("roomName", out var prop) &&
                    prop.IsString)
                    roomName = (string)prop;
                else
                    roomName = net.Runner.SessionInfo.Name;
            }
            string hostName = (net != null && net.MasterClient.IsRealPlayer) ? NickOf(net.MasterClient) : "-";
            int total = _sorted.Count;
            int ready = 0;
            for (int i = 0; i < _sorted.Count; i++) if (_sorted[i].IsReady) ready++;

            int drawerRoomCap = net != null ? net.ActiveRoomMaxPlayers : LobbyNetwork.DefaultMaxPlayers;
            _sideDrawerTitle.text = GameLocalization.T("REALM LOBBY INFO", "ข้อมูลห้องปาร์ตี้");
            _sideDrawerBody.text = GameLocalization.Tf(
                "Realm:  {0}\nHost:  {1}\nParty:  {2} / {3} Adventurers\nReady:  {4} / {2}\n\nTip: Click HERO on the left sidebar to choose your 3D profile or inspect hero skills before starting!",
                "ชื่อห้อง:  {0}\nหัวหน้าห้อง:  {1}\nจำนวนผู้เล่น:  {2} / {3} คน\nพร้อมแล้ว:  {4} / {2} คน\n\nคำแนะนำ: กดปุ่ม 'ฮีโร่' แถบซ้ายเพื่อเลือกโปรไฟล์ 3D หรือเช็กสกิลตัวละครก่อนเริ่มเกมได้ทันที!",
                roomName, hostName, total, drawerRoomCap, ready);
        }
        else if (_activeDrawerMode == 2)
        {
            _sideDrawerTitle.text = GameLocalization.T("QUICK CONTROLS", "ปุ่มควบคุมหลัก");
            _sideDrawerBody.text = GameLocalization.T(
                "[1]  Draw / Sheathe Weapon\n[LMB]  Attack / Arcane Bolt\n[Q] & [X]  Hero Skills\n[F]  Guard / Perfect Parry\n[Shift]  Sprint / Roll (2x puts out Burn!)\n[I / Tab]  Grimoire   •   [B]  Bestiary\n[M]  World Map   •   [H]  Full Guide",
                "[1]  ชัก / เก็บอาวุธ\n[คลิกซ้าย]  โจมตี / ยิงลูกบอลเวท\n[Q] และ [X]  สกิลประจำตัวฮีโร่\n[F]  ตั้งการ์ด / ปัดป้องสมบูรณ์\n[Shift]  วิ่งเร็ว / กลิ้ง (กลิ้ง 2 ครั้งดับไฟไหม้!)\n[I / Tab]  สมุด Grimoire   •   [B]  สมุดบอส\n[M]  แผนที่โลก   •   [H]  คู่มือปุ่มทั้งหมด");
        }
    }

    private void UpdateRailSlotHighlights()
    {
        Sprite slotGold = GrimoireTheme.GetSlotGoldSprite();
        Sprite slotBronze = GrimoireTheme.GetSlotBronzeSprite();
        for (int i = 0; i < _railSlotBgs.Length; i++)
        {
            if (_railSlotBgs[i] == null) continue;
            bool active = (i == 1 && _activeDrawerMode == 1) || (i == 2 && _activeDrawerMode == 2);
            Sprite sp = active ? slotGold : slotBronze;
            if (sp != null)
                GrimoireTheme.ApplySliced(_railSlotBgs[i], sp, active ? Color.white : new Color(0.86f, 0.80f, 0.72f, 0.96f));
        }
    }

    public Sprite[] GetResolvedAvatarSprites()
    {
        if (avatarSprites != null && avatarSprites.Length >= LobbyNetwork.AvatarCount)
        {
            bool allValid = true;
            for (int i = 0; i < LobbyNetwork.AvatarCount; i++)
            {
                if (avatarSprites[i] == null) { allValid = false; break; }
            }
            if (allValid) return avatarSprites;
        }
        return HudIcons.GetAllLobbyAvatarSprites();
    }

    Sprite GetAvatar(int index)
    {
        int clamped = Mathf.Clamp(index, 0, LobbyNetwork.AvatarCount - 1);
        if (avatarSprites != null && avatarSprites.Length >= LobbyNetwork.AvatarCount && avatarSprites[clamped] != null)
            return avatarSprites[clamped];
        return HudIcons.GetLobbyAvatarSprite(clamped);
    }

    // ------------------------------------------------------------------ Build Campfire Dark-Fantasy Grimoire HUD

    private void BuildCampfireLobbyHud()
    {
        if (_hudOverlayRoot != null) return;

        var rootRt = GetComponent<RectTransform>();
        if (rootRt != null)
        {
            rootRt.anchorMin = Vector2.zero;
            rootRt.anchorMax = Vector2.one;
            rootRt.offsetMin = Vector2.zero;
            rootRt.offsetMax = Vector2.zero;
        }
        var rootImg = GetComponent<Image>();
        if (rootImg != null) rootImg.enabled = false;

        BuildProceduralSprites();

        var rootGo = new GameObject("CampfireGrimoireLobbyHUD", typeof(RectTransform));
        rootGo.transform.SetParent(transform, false);
        _hudOverlayRoot = rootGo;
        Stretch((RectTransform)rootGo.transform, 0f);

        EnsureLegacyChildrenHidden();

        // 1. เงา Vignette รอบขอบจอทั้ง 4 ด้าน (กลางจอ 100% ใสเพื่อโชว์ตัวละคร 3D พร้อมเพิ่มมิติให้ฉากดูหรูขึ้นทันที!)
        var vignette = MakeImage(rootGo.transform, "CinemaEdgeVignette", Color.white);
        vignette.sprite = _edgeVignetteSprite;
        vignette.raycastTarget = false;
        Stretch(vignette.rectTransform, 0f);

        Build3DOverheadReadyBadges(rootGo.transform);

        // 2. แถบหัวข้อด้านบน & แถบฐานด้านล่างแบบสถาปัตยกรรม Dark-Fantasy (คุมระเบียบเส้นแนวทั้งหมดให้ตรงเป๊ะ!)
        BuildArchitecturalHeaderAndFooterBars(rootGo.transform);

        // 3. แถบไอคอนแนวตั้งฝั่งซ้าย (Grimoire Leather Sidebar + CompassRose + 4 ปุ่มพร้อมชื่อย่อ + WaxSeal)
        BuildLeftIconRail(rootGo.transform);

        // 4. แถบป้ายผู้เล่น 4 ที่นั่งด้านบน (จัดเรียงสมมาตร อ่านชัด ไม่มีป้ายทับกัน)
        BuildTopPlayerCrests(rootGo.transform);

        // 5. แถบทรัพย์สินและฮีโร่มุมขวาบน (เรียงแนวเดียวกับปุ่มสลับภาษา EN ⇄ ไทย เป๊ะ!)
        BuildTopRightProfileRibbon(rootGo.transform);

        // 6. แถบปุ่มล่างซ้าย (← LEAVE [ESC] + แถบสถานะปาร์ตี้)
        BuildBottomLeftBar(rootGo.transform);

        // 7. ปุ่มหลักล่างขวา (PLAY สำหรับ Host + READY เรืองแสงพร้อม Auto-Fit ฟอนต์!)
        BuildBottomRightActionBar(rootGo.transform);

        // 8. แชทห้อง Lobby (Co-op Party Chat) + ลิ้นชักข้อมูลย่อย + Rail Tooltip
        BuildLobbyChatPanel(rootGo.transform);
        BuildSideInfoDrawer(rootGo.transform);
        BuildRailTooltip(rootGo.transform);

        if (editPlayerPanel != null)
            editPlayerPanel.transform.SetAsLastSibling();
    }

    private void BuildArchitecturalHeaderAndFooterBars(Transform parent)
    {
        // แถบ Header ด้านบน (สูง 94px, เข้มสโมคกี้บาง + เส้นทองล่างบาง)
        var topBar = MakeImage(parent, "TopHeaderStrip", new Color(0.038f, 0.030f, 0.024f, 0.68f));
        topBar.raycastTarget = false;
        var trt = topBar.rectTransform;
        _topHeaderStripRect = trt;
        trt.anchorMin = new Vector2(0f, 1f);
        trt.anchorMax = new Vector2(1f, 1f);
        trt.pivot = new Vector2(0.5f, 1f);
        trt.sizeDelta = new Vector2(0f, 94f);

        var topLine = MakeImage(trt, "TopGoldLine", new Color(0.84f, 0.70f, 0.42f, 0.34f));
        topLine.raycastTarget = false;
        var tlrt = topLine.rectTransform;
        tlrt.anchorMin = new Vector2(0f, 0f);
        tlrt.anchorMax = new Vector2(1f, 0f);
        tlrt.pivot = new Vector2(0.5f, 0f);
        tlrt.sizeDelta = new Vector2(0f, 1.5f);

        // แถบ Footer ด้านล่าง (สูง 86px, เข้มสโมคกี้ + เส้นทองบนบาง)
        var botBar = MakeImage(parent, "BottomFooterStrip", new Color(0.038f, 0.030f, 0.024f, 0.78f));
        botBar.raycastTarget = false;
        var brt = botBar.rectTransform;
        brt.anchorMin = new Vector2(0f, 0f);
        brt.anchorMax = new Vector2(1f, 0f);
        brt.pivot = new Vector2(0.5f, 0f);
        brt.sizeDelta = new Vector2(0f, 86f);

        var botLine = MakeImage(brt, "BottomGoldLine", new Color(0.84f, 0.70f, 0.42f, 0.34f));
        botLine.raycastTarget = false;
        var blrt = botLine.rectTransform;
        blrt.anchorMin = new Vector2(0f, 1f);
        blrt.anchorMax = new Vector2(1f, 1f);
        blrt.pivot = new Vector2(0.5f, 1f);
        blrt.sizeDelta = new Vector2(0f, 1.5f);
    }

    private void BuildLeftIconRail(Transform parent)
    {
        var railGo = new GameObject("LeftGrimoireIconRail", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        railGo.transform.SetParent(parent, false);
        var rrt = (RectTransform)railGo.transform;
        rrt.anchorMin = new Vector2(0f, 0f);
        rrt.anchorMax = new Vector2(0f, 1f);
        rrt.pivot = new Vector2(0f, 0.5f);
        rrt.anchoredPosition = Vector2.zero;
        rrt.sizeDelta = new Vector2(96f, 0f);

        var railBg = railGo.GetComponent<Image>();
        railBg.color = new Color(0.048f, 0.038f, 0.030f, 0.86f);
        railBg.raycastTarget = false;

        Sprite leatherTile = GrimoireTheme.GetBgLeatherTileSprite();
        if (leatherTile != null)
        {
            var grain = MakeImage(rrt, "RailLeatherGrain", new Color(0.56f, 0.45f, 0.34f, 0.26f));
            grain.sprite = leatherTile;
            grain.type = Image.Type.Tiled;
            grain.raycastTarget = false;
            Stretch(grain.rectTransform, 0f);
        }

        // เส้นทองบางขอบขวาของแถบซ้าย
        var rightEdge = MakeImage(rrt, "RightGoldHairline", new Color(0.84f, 0.70f, 0.42f, 0.36f));
        rightEdge.raycastTarget = false;
        var ert = rightEdge.rectTransform;
        ert.anchorMin = new Vector2(1f, 0f);
        ert.anchorMax = new Vector2(1f, 1f);
        ert.pivot = new Vector2(1f, 0.5f);
        ert.sizeDelta = new Vector2(1.5f, 0f);

        // ตราเข็มทิศ CompassRose ประดับหัวแถบซ้ายอย่างหรูหรา
        Sprite compassSp = GrimoireTheme.GetCompassRoseSprite();
        if (compassSp != null)
        {
            var comp = MakeImage(rrt, "RailTopCrest", new Color(0.95f, 0.82f, 0.52f, 0.58f));
            comp.sprite = compassSp;
            comp.preserveAspect = true;
            comp.raycastTarget = false;
            var crt = comp.rectTransform;
            crt.anchorMin = crt.anchorMax = crt.pivot = new Vector2(0.5f, 1f);
            crt.anchoredPosition = new Vector2(0f, -18f);
            crt.sizeDelta = new Vector2(56f, 56f);
        }

        // ตราครั่ง Grimoire_WaxSeal ประดับปลายล่างของแถบซ้ายให้สมดุลเต็มแถบ
        Sprite sealSp = GrimoireTheme.GetWaxSealSprite();
        if (sealSp != null)
        {
            var seal = MakeImage(rrt, "RailBottomSeal", new Color(0.92f, 0.86f, 0.78f, 0.72f));
            seal.sprite = sealSp;
            seal.preserveAspect = true;
            seal.raycastTarget = false;
            var srt = seal.rectTransform;
            srt.anchorMin = srt.anchorMax = srt.pivot = new Vector2(0.5f, 0f);
            srt.anchoredPosition = new Vector2(0f, 20f);
            srt.sizeDelta = new Vector2(46f, 46f);
        }

        Sprite slotBronze = GrimoireTheme.GetSlotBronzeSprite();
        Sprite[] railIcons =
        {
            GrimoireTheme.GetRpgIcon("Icon_Battleaxe") != null ? GrimoireTheme.GetRpgIcon("Icon_Battleaxe") : GrimoireTheme.GetFilterWeapons(),
            GrimoireTheme.GetRpgIcon("Icon_Crown") != null ? GrimoireTheme.GetRpgIcon("Icon_Crown") : GrimoireTheme.GetFilterAll(),
            GrimoireTheme.GetRpgIcon("Icon_Scroll") != null ? GrimoireTheme.GetRpgIcon("Icon_Scroll") : GrimoireTheme.GetFilterScroll(),
            GrimoireTheme.GetBtnGear()
        };

        UnityEngine.Events.UnityAction[] actions =
        {
            OnClickEditPlayer,
            () => { PlayUiClick(); SetDrawerMode(1); },
            () => { PlayUiClick(); SetDrawerMode(2); },
            OnClickOpenSettings
        };

        // จัดเรียงปุ่ม 4 ช่องตรงกลางแนวตั้งอย่างสมดุล พร้อมป้ายคำย่ออ่านชัดเจนใต้ปุ่มทุกช่อง!
        for (int i = 0; i < 4; i++)
        {
            int capturedIdx = i;
            float y = -132f - i * 96f;

            var btnGo = new GameObject($"RailSlot_{i}", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Button));
            btnGo.transform.SetParent(rrt, false);
            var brt = (RectTransform)btnGo.transform;
            brt.anchorMin = brt.anchorMax = brt.pivot = new Vector2(0.5f, 1f);
            brt.anchoredPosition = new Vector2(0f, y);
            brt.sizeDelta = new Vector2(60f, 60f);

            var bgImg = btnGo.GetComponent<Image>();
            if (slotBronze != null) GrimoireTheme.ApplySliced(bgImg, slotBronze, new Color(0.88f, 0.82f, 0.74f, 0.96f));
            else bgImg.color = new Color(0.10f, 0.08f, 0.06f, 0.92f);
            _railSlotBgs[i] = bgImg;

            var btn = btnGo.GetComponent<Button>();
            btn.targetGraphic = bgImg;
            btn.onClick.AddListener(actions[i]);
            AttachHoverSfx(btn);

            var icImg = MakeImage(brt, "Icon", Color.white);
            icImg.sprite = railIcons[i];
            icImg.preserveAspect = true;
            icImg.raycastTarget = false;
            Stretch(icImg.rectTransform, 11f);

            if (i == 0)
            {
                Sprite starSp = GrimoireTheme.GetIconLevelStar();
                if (starSp != null)
                {
                    var pip = MakeImage(brt, "HeroStarPip", GoldBright);
                    pip.sprite = starSp;
                    pip.preserveAspect = true;
                    pip.raycastTarget = false;
                    var prt = pip.rectTransform;
                    prt.anchorMin = prt.anchorMax = prt.pivot = new Vector2(1f, 1f);
                    prt.anchoredPosition = new Vector2(5f, 5f);
                    prt.sizeDelta = new Vector2(20f, 20f);
                }
            }

            // ป้ายคำย่อใต้แต่ละปุ่ม (HERO / ROOM / KEYS / CONFIG)
            var capTxt = MakeText(rrt, $"RailCap_{i}", "", 11, FontStyle.Bold, TextAnchor.MiddleCenter, MutedGold);
            capTxt.resizeTextForBestFit = true;
            capTxt.resizeTextMinSize = 8;
            capTxt.resizeTextMaxSize = 11;
            var crt = capTxt.rectTransform;
            crt.anchorMin = crt.anchorMax = crt.pivot = new Vector2(0.5f, 1f);
            crt.anchoredPosition = new Vector2(0f, y - 64f);
            crt.sizeDelta = new Vector2(88f, 18f);
            UITheme.AddOutline(capTxt.gameObject);
            _railCaptionTexts[i] = capTxt;

            var trigger = btnGo.AddComponent<EventTrigger>();
            var enter = new EventTrigger.Entry { eventID = EventTriggerType.PointerEnter };
            RectTransform capturedRt = brt;
            enter.callback.AddListener(_ => ShowRailTooltip(capturedIdx, capturedRt));
            trigger.triggers.Add(enter);
            var exit = new EventTrigger.Entry { eventID = EventTriggerType.PointerExit };
            exit.callback.AddListener(_ => HideRailTooltip());
            trigger.triggers.Add(exit);
        }
    }

    private void BuildTopPlayerCrests(Transform parent)
    {
        // วาง 4 ป้ายผู้เล่นเรียงเป็นระเบียบจากซ้ายไปขวาหลัง Left Rail (x = 114 .. 1136) เว้นระยะปลอดภัยก่อน Top-Right Wealth Bar
        var strip = new GameObject("TopPlayerCrestStrip", typeof(RectTransform));
        strip.transform.SetParent(parent, false);
        var srt = (RectTransform)strip.transform;
        srt.anchorMin = srt.anchorMax = srt.pivot = new Vector2(0f, 1f);
        srt.anchoredPosition = new Vector2(114f, -15f);
        srt.sizeDelta = new Vector2(1012f, 64f);

        Sprite plaqueSp = GrimoireTheme.GetTooltipDarkSprite();
        Sprite avatarRingSp = GrimoireTheme.GetAvatarRingSprite();
        Sprite crownSp = GrimoireTheme.GetRpgIcon("Icon_Crown");

        const float cardW = 242f;
        const float cardH = 64f;
        const float gap = 14f;

        for (int i = 0; i < LobbyNetwork.MaxPlayers; i++)
        {
            int capturedSeat = i;
            var cardImg = MakeImage(srt, $"SeatCrest_{i}", new Color(0.86f, 0.80f, 0.72f, 0.96f));
            if (plaqueSp != null) GrimoireTheme.ApplySliced(cardImg, plaqueSp, new Color(0.86f, 0.80f, 0.72f, 0.96f));
            cardImg.raycastTarget = false;
            var seatBtn = cardImg.gameObject.AddComponent<Button>();
            seatBtn.targetGraphic = cardImg;
            seatBtn.transition = Selectable.Transition.ColorTint;
            var seatColors = seatBtn.colors;
            seatColors.normalColor = Color.white;
            seatColors.highlightedColor = new Color(1.08f, 1.03f, 0.92f, 1f);
            seatColors.pressedColor = new Color(0.92f, 0.84f, 0.68f, 1f);
            seatColors.disabledColor = Color.white;
            seatBtn.colors = seatColors;
            seatBtn.interactable = false;
            seatBtn.onClick.AddListener(OnClickEditAccountProfile);
            var crt = cardImg.rectTransform;
            crt.anchorMin = crt.anchorMax = crt.pivot = new Vector2(0f, 1f);
            crt.anchoredPosition = new Vector2(i * (cardW + gap), 0f);
            crt.sizeDelta = new Vector2(cardW, cardH);
            UITheme.AddShadow(cardImg.gameObject, 3f);

            // --- Filled Group ---
            var filled = new GameObject("FilledGroup", typeof(RectTransform));
            filled.transform.SetParent(crt, false);
            Stretch((RectTransform)filled.transform, 0f);

            // Avatar วงกลม + Grimoire_AvatarRing ด้านซ้าย
            var avHolder = new GameObject("AvatarMedallion", typeof(RectTransform));
            avHolder.transform.SetParent(filled.transform, false);
            var avhRt = (RectTransform)avHolder.transform;
            avhRt.anchorMin = avhRt.anchorMax = avhRt.pivot = new Vector2(0f, 0.5f);
            avhRt.anchoredPosition = new Vector2(9f, 0f);
            avhRt.sizeDelta = new Vector2(48f, 56f);

            var maskGo = new GameObject("Mask", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Mask));
            maskGo.transform.SetParent(avhRt, false);
            var mImg = maskGo.GetComponent<Image>();
            mImg.sprite = _circleMaskSprite;
            mImg.color = new Color(0.08f, 0.068f, 0.056f, 1f);
            mImg.raycastTarget = false;
            maskGo.GetComponent<Mask>().showMaskGraphic = true;
            var mRt = (RectTransform)maskGo.transform;
            mRt.anchorMin = mRt.anchorMax = mRt.pivot = new Vector2(0.5f, 0.5f);
            mRt.anchoredPosition = new Vector2(0f, 6.2f);
            mRt.sizeDelta = new Vector2(36f, 36f);

            var avImg = MakeImage(mRt, "Avatar", Color.white);
            avImg.preserveAspect = false;
            avImg.raycastTarget = false;
            Stretch(avImg.rectTransform, 0f);

            var unknownTxt = MakeText(mRt, "UnknownMark", "?", 24, FontStyle.Bold, TextAnchor.MiddleCenter, GoldBright);
            unknownTxt.raycastTarget = false;
            Stretch(unknownTxt.rectTransform, 0f);
            UITheme.AddOutline(unknownTxt.gameObject);
            unknownTxt.gameObject.SetActive(false);

            if (avatarRingSp != null)
            {
                var ring = MakeImage(avhRt, "Ring", Color.white);
                ring.sprite = avatarRingSp;
                ring.preserveAspect = true;
                ring.raycastTarget = false;
                Stretch(ring.rectTransform, 0f);
            }

            // ชื่อผู้เล่น (14pt คมชัด) + มงกุฎ Host
            var nameTxt = MakeText(filled.transform, "Name", "Player", 14, FontStyle.Bold, TextAnchor.MiddleLeft, IvoryText);
            nameTxt.resizeTextForBestFit = true;
            nameTxt.resizeTextMinSize = 11;
            nameTxt.resizeTextMaxSize = 14;
            PlaceTopLeft(nameTxt.rectTransform, 64f, 7f, 146f, 22f);
            UITheme.AddOutline(nameTxt.gameObject);

            var crownImg = MakeImage(filled.transform, "HostCrown", GoldBright);
            crownImg.sprite = crownSp != null ? crownSp : GrimoireTheme.GetIconLevelStar();
            crownImg.preserveAspect = true;
            crownImg.raycastTarget = false;
            PlaceTopLeft(crownImg.rectTransform, 212f, 8f, 20f, 20f);
            crownImg.gameObject.SetActive(false);

            // ปุ่มเชิญออกจากห้อง (×) สำหรับ Host เท่านั้น (ไม่แสดงบนการ์ดตัวเอง)
            var kickGo = new GameObject("KickBtn", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Button));
            kickGo.transform.SetParent(filled.transform, false);
            PlaceTopLeft((RectTransform)kickGo.transform, 212f, 6f, 22f, 22f);
            var kickImg = kickGo.GetComponent<Image>();
            kickImg.color = new Color(0.58f, 0.14f, 0.14f, 0.92f);
            var kickBtn = kickGo.GetComponent<Button>();
            kickBtn.targetGraphic = kickImg;
            kickBtn.onClick.AddListener(() => OnClickKickSeat(capturedSeat));
            var kickLbl = MakeText(kickGo.transform, "X", "×", 15, FontStyle.Bold, TextAnchor.MiddleCenter, IvoryText);
            Stretch(kickLbl.rectTransform, 0f);
            kickGo.SetActive(false);

            // ริบบิ้น READY / NOT READY (สูง 24px อ่านชัดเต็มตา!)
            var ribImg = MakeImage(filled.transform, "ReadyRibbon", new Color(0.54f, 0.14f, 0.16f, 0.94f));
            ribImg.raycastTarget = false;
            PlaceTopLeft(ribImg.rectTransform, 64f, 33f, 164f, 24f);

            var ribTxt = MakeText(ribImg.transform, "ReadyTxt", "NOT READY", 11, FontStyle.Bold, TextAnchor.MiddleCenter, IvoryText);
            ribTxt.resizeTextForBestFit = true;
            ribTxt.resizeTextMinSize = 8;
            ribTxt.resizeTextMaxSize = 11;
            ribTxt.rectTransform.anchorMin = Vector2.zero;
            ribTxt.rectTransform.anchorMax = Vector2.one;
            ribTxt.rectTransform.offsetMin = new Vector2(14f, 5f);
            ribTxt.rectTransform.offsetMax = new Vector2(-14f, 1f);
            UITheme.AddOutline(ribTxt.gameObject);

            // --- Empty Group ---
            var empty = new GameObject("EmptyGroup", typeof(RectTransform));
            empty.transform.SetParent(crt, false);
            Stretch((RectTransform)empty.transform, 0f);

            var emptyTxt = MakeText(empty.transform, "EmptyTxt", "+   OPEN SEAT", 13, FontStyle.Italic, TextAnchor.MiddleCenter, new Color(0.80f, 0.74f, 0.62f, 0.80f));
            Stretch(emptyTxt.rectTransform, 6f);
            UITheme.AddOutline(emptyTxt.gameObject);

            _seatCrests[i] = new SeatCrestUI
            {
                plaqueImg = cardImg,
                seatButton = seatBtn,
                kickButton = kickBtn,
                filledGroup = filled,
                avatarImg = avImg,
                unknownAvatarText = unknownTxt,
                hostCrownImg = crownImg,
                nameText = nameTxt,
                readyRibbonImg = ribImg,
                readyText = ribTxt,
                emptyGroup = empty,
                emptyText = emptyTxt
            };
        }

        _lastLaidOutRoomCap = -1;
        int initCap = LobbyNetwork.Instance != null ? LobbyNetwork.Instance.ActiveRoomMaxPlayers : LobbyNetwork.DefaultMaxPlayers;
        LayoutSeatCrestsForRoomCapacity(initCap);
    }

    /// <summary>จัดวางป้ายที่นั่งด้านบนตามจำนวนผู้เล่นสูงสุดจริงของห้อง (4 คน = 1 แถวเหมือนเดิม, 5–8 คน = 2 แถว × 4 ช่องกะทัดรัด)</summary>
    private void LayoutSeatCrestsForRoomCapacity(int roomCap)
    {
        roomCap = Mathf.Clamp(roomCap, LobbyNetwork.MinRoomPlayers, LobbyNetwork.MaxPlayers);
        if (_lastLaidOutRoomCap == roomCap) return;
        _lastLaidOutRoomCap = roomCap;

        const float cardW = 242f;
        const float cardH = 64f;
        bool twoRows = roomCap > 4;
        if (_topHeaderStripRect != null)
            _topHeaderStripRect.sizeDelta = new Vector2(0f, twoRows ? 146f : 94f);
        float scale = twoRows ? 0.86f : 1.0f;
        float stepX = twoRows ? (cardW * scale + 12f) : (cardW + 14f);
        float stepY = cardH * scale + 8f;

        for (int i = 0; i < _seatCrests.Length; i++)
        {
            var crest = _seatCrests[i];
            if (crest.plaqueImg == null) continue;
            bool visible = i < roomCap;
            if (crest.plaqueImg.gameObject.activeSelf != visible)
                crest.plaqueImg.gameObject.SetActive(visible);
            if (!visible) continue;

            int row = twoRows ? (i / 4) : 0;
            int col = twoRows ? (i % 4) : i;
            var crt = crest.plaqueImg.rectTransform;
            crt.localScale = new Vector3(scale, scale, 1f);
            crt.anchoredPosition = new Vector2(col * stepX, -row * stepY);
        }
    }

    private void BuildTopRightProfileRibbon(Transform parent)
    {
        // แถบทรัพย์สิน + เลเวล + ฮีโร่ปัจจุบัน มุมขวาบน (เรียงแนวเดียวกับปุ่ม EN ⇄ ไทย ที่ x = -24, y = -20, h = 44 เป๊ะ!)
        var barGo = new GameObject("TopRightProfileRibbon", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Button));
        barGo.transform.SetParent(parent, false);
        var brt = (RectTransform)barGo.transform;
        brt.anchorMin = brt.anchorMax = brt.pivot = new Vector2(1f, 1f);
        brt.anchoredPosition = new Vector2(-196f, -20f);
        brt.sizeDelta = new Vector2(368f, 44f);

        var bg = barGo.GetComponent<Image>();
        Sprite plaque = GrimoireTheme.GetTooltipDarkSprite();
        if (plaque != null) GrimoireTheme.ApplySliced(bg, plaque, new Color(0.88f, 0.82f, 0.74f, 0.96f));
        else bg.color = new Color(0.06f, 0.05f, 0.04f, 0.92f);

        var btn = barGo.GetComponent<Button>();
        btn.targetGraphic = bg;
        btn.onClick.AddListener(OnClickEditPlayer);

        // 1) Gold
        var coinImg = MakeImage(brt, "GoldIcon", Color.white);
        coinImg.sprite = GrimoireTheme.GetIconCoinGold();
        coinImg.preserveAspect = true;
        coinImg.raycastTarget = false;
        PlaceTopLeft(coinImg.rectTransform, 16f, 11f, 22f, 22f);

        _topGoldText = MakeText(brt, "GoldTxt", "0 G", 14, FontStyle.Bold, TextAnchor.MiddleLeft, GoldBright);
        _topGoldText.resizeTextForBestFit = true;
        _topGoldText.resizeTextMinSize = 10;
        _topGoldText.resizeTextMaxSize = 14;
        PlaceTopLeft(_topGoldText.rectTransform, 42f, 7f, 92f, 26f);
        UITheme.AddOutline(_topGoldText.gameObject);

        PlaceTinyVerticalDivider(brt, 138f);

        // 2) Level
        var starImg = MakeImage(brt, "LvlStar", Color.white);
        starImg.sprite = GrimoireTheme.GetIconLevelStar();
        starImg.preserveAspect = true;
        starImg.raycastTarget = false;
        PlaceTopLeft(starImg.rectTransform, 148f, 12f, 20f, 20f);

        _topLevelText = MakeText(brt, "LvlTxt", "Lv.1", 14, FontStyle.Bold, TextAnchor.MiddleLeft, IvoryText);
        _topLevelText.resizeTextForBestFit = true;
        _topLevelText.resizeTextMinSize = 10;
        _topLevelText.resizeTextMaxSize = 14;
        PlaceTopLeft(_topLevelText.rectTransform, 172f, 7f, 54f, 26f);
        UITheme.AddOutline(_topLevelText.gameObject);

        PlaceTinyVerticalDivider(brt, 230f);

        // 3) Active Hero
        _topHeroCrestIcon = MakeImage(brt, "HeroCrest", Color.white);
        _topHeroCrestIcon.preserveAspect = true;
        _topHeroCrestIcon.raycastTarget = false;
        PlaceTopLeft(_topHeroCrestIcon.rectTransform, 240f, 10f, 24f, 24f);

        _topHeroNameText = MakeText(brt, "HeroName", "Aurelia", 14, FontStyle.Bold, TextAnchor.MiddleLeft, GoldBright);
        _topHeroNameText.resizeTextForBestFit = true;
        _topHeroNameText.resizeTextMinSize = 11;
        _topHeroNameText.resizeTextMaxSize = 14;
        PlaceTopLeft(_topHeroNameText.rectTransform, 268f, 7f, 88f, 26f);
        UITheme.AddOutline(_topHeroNameText.gameObject);
    }

    private static void PlaceTinyVerticalDivider(RectTransform parent, float x)
    {
        var sep = MakeImage(parent, "Sep", new Color(0.84f, 0.70f, 0.42f, 0.30f));
        sep.raycastTarget = false;
        PlaceTopLeft(sep.rectTransform, x, 10f, 1.5f, 24f);
    }

    private void BuildBottomLeftBar(Transform parent)
    {
        // ปุ่ม ← LEAVE [ESC] (190x48 จัดกลางแนวตั้งใน Footer Bar 86px!)
        var leaveGo = new GameObject("CampfireLeaveBtn", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Button));
        leaveGo.transform.SetParent(parent, false);
        var lrt = (RectTransform)leaveGo.transform;
        lrt.anchorMin = lrt.anchorMax = lrt.pivot = new Vector2(0f, 0f);
        lrt.anchoredPosition = new Vector2(114f, 19f);
        lrt.sizeDelta = new Vector2(190f, 48f);

        var lImg = leaveGo.GetComponent<Image>();
        _newLeaveBtn = leaveGo.GetComponent<Button>();
        GrimoireTheme.ApplySpriteSwapWoodButton(_newLeaveBtn, lImg);
        _newLeaveBtn.onClick.AddListener(OnClickLeave);
        AttachHoverSfx(_newLeaveBtn);

        Sprite arrowSp = GrimoireTheme.GetArrowLeft();
        if (arrowSp != null)
        {
            var arrow = MakeImage(lrt, "ArrowLeft", GoldBright);
            arrow.sprite = arrowSp;
            arrow.preserveAspect = true;
            arrow.raycastTarget = false;
            var art = arrow.rectTransform;
            art.anchorMin = art.anchorMax = art.pivot = new Vector2(0f, 0.5f);
            art.anchoredPosition = new Vector2(14f, 0f);
            art.sizeDelta = new Vector2(20f, 20f);
        }

        _newLeaveLabel = MakeText(lrt, "LeaveLbl", "LEAVE  [ESC]", 14, FontStyle.Bold, TextAnchor.MiddleCenter, IvoryText);
        _newLeaveLabel.resizeTextForBestFit = true;
        _newLeaveLabel.resizeTextMinSize = 11;
        _newLeaveLabel.resizeTextMaxSize = 14;
        _newLeaveLabel.rectTransform.anchorMin = Vector2.zero;
        _newLeaveLabel.rectTransform.anchorMax = Vector2.one;
        _newLeaveLabel.rectTransform.offsetMin = new Vector2(36f, 6f);
        _newLeaveLabel.rectTransform.offsetMax = new Vector2(-12f, -2f);
        UITheme.AddOutline(_newLeaveLabel.gameObject);

        // แถบสถานะปาร์ตี้ในกรอบ TooltipDark กะทัดรัด (320x44 จัดกึ่งกลางแนวตั้งข้างปุ่ม Leave)
        var statPill = MakeImage(parent, "StatusPill", new Color(0.84f, 0.78f, 0.70f, 0.90f));
        Sprite plaque = GrimoireTheme.GetTooltipDarkSprite();
        if (plaque != null) GrimoireTheme.ApplySliced(statPill, plaque, new Color(0.84f, 0.78f, 0.70f, 0.90f));
        statPill.raycastTarget = false;
        var sprt = statPill.rectTransform;
        sprt.anchorMin = sprt.anchorMax = sprt.pivot = new Vector2(0f, 0f);
        sprt.anchoredPosition = new Vector2(318f, 21f);
        sprt.sizeDelta = new Vector2(340f, 44f);

        _newStatusText = MakeText(sprt, "CampfireStatusTxt", "", 15, FontStyle.Bold, TextAnchor.MiddleCenter, GoldBright);
        _newStatusText.resizeTextForBestFit = true;
        _newStatusText.resizeTextMinSize = 12;
        _newStatusText.resizeTextMaxSize = 15;
        _newStatusText.rectTransform.anchorMin = Vector2.zero;
        _newStatusText.rectTransform.anchorMax = Vector2.one;
        _newStatusText.rectTransform.offsetMin = new Vector2(12f, 6f);
        _newStatusText.rectTransform.offsetMax = new Vector2(-12f, -2f);
        UITheme.AddOutline(_newStatusText.gameObject);

        // ปุ่มคัดลอกชื่อห้องสำหรับส่งชวนเพื่อน (วางข้างป้ายสถานะปาร์ตี้)
        var copyGo = new GameObject("CopyRoomBtn", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Button));
        copyGo.transform.SetParent(parent, false);
        var cprt = (RectTransform)copyGo.transform;
        cprt.anchorMin = cprt.anchorMax = cprt.pivot = new Vector2(0f, 0f);
        cprt.anchoredPosition = new Vector2(672f, 21f);
        cprt.sizeDelta = new Vector2(154f, 44f);
        var copyImg = copyGo.GetComponent<Image>();
        _copyRoomBtn = copyGo.GetComponent<Button>();
        GrimoireTheme.ApplySpriteSwapWoodButton(_copyRoomBtn, copyImg);
        _copyRoomBtn.onClick.AddListener(OnClickCopyRoomName);
        AttachHoverSfx(_copyRoomBtn);

        _copyRoomLabel = MakeText(cprt, "CopyLbl", "COPY ROOM", 12, FontStyle.Bold, TextAnchor.MiddleCenter, GoldBright);
        _copyRoomLabel.resizeTextForBestFit = true;
        _copyRoomLabel.resizeTextMinSize = 10;
        _copyRoomLabel.resizeTextMaxSize = 12;
        _copyRoomLabel.rectTransform.anchorMin = Vector2.zero;
        _copyRoomLabel.rectTransform.anchorMax = Vector2.one;
        _copyRoomLabel.rectTransform.offsetMin = new Vector2(8f, 6f);
        _copyRoomLabel.rectTransform.offsetMax = new Vector2(-8f, -2f);
        UITheme.AddOutline(_copyRoomLabel.gameObject);
    }

    private void BuildLobbyChatPanel(Transform parent)
    {
        var chatGo = new GameObject("LobbyPartyChatPanel", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(CanvasGroup));
        chatGo.transform.SetParent(parent, false);
        _lobbyChatGroup = chatGo.GetComponent<CanvasGroup>();
        _lobbyChatGroup.alpha = 0.86f;

        var crt = (RectTransform)chatGo.transform;
        crt.anchorMin = crt.anchorMax = crt.pivot = new Vector2(0f, 0f);
        crt.anchoredPosition = new Vector2(114f, 132f);
        crt.sizeDelta = new Vector2(368f, 186f);

        var bg = chatGo.GetComponent<Image>();
        Sprite plaque = GrimoireTheme.GetTooltipDarkSprite();
        if (plaque != null) GrimoireTheme.ApplySliced(bg, plaque, new Color(0.84f, 0.78f, 0.70f, 0.90f));
        else bg.color = new Color(0.055f, 0.045f, 0.038f, 0.86f);
        UITheme.AddShadow(chatGo, 3f);

        _lobbyChatFeedText = MakeText(crt, "ChatFeed", "", 12, FontStyle.Normal, TextAnchor.LowerLeft, IvoryText);
        _lobbyChatFeedText.supportRichText = true;
        _lobbyChatFeedText.horizontalOverflow = HorizontalWrapMode.Wrap;
        _lobbyChatFeedText.verticalOverflow = VerticalWrapMode.Truncate;
        _lobbyChatFeedText.resizeTextForBestFit = true;
        _lobbyChatFeedText.resizeTextMinSize = 10;
        _lobbyChatFeedText.resizeTextMaxSize = 12;
        _lobbyChatFeedText.lineSpacing = 1.08f;
        var frt = _lobbyChatFeedText.rectTransform;
        frt.anchorMin = Vector2.zero;
        frt.anchorMax = Vector2.one;
        frt.offsetMin = new Vector2(14f, 52f);
        frt.offsetMax = new Vector2(-14f, -12f);
        UITheme.AddOutline(_lobbyChatFeedText.gameObject);

        // ช่องพิมพ์แชท + ปุ่ม SEND ด้านล่างของกล่องแชท
        var inGo = new GameObject("ChatInput", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(InputField));
        inGo.transform.SetParent(crt, false);
        var irt = (RectTransform)inGo.transform;
        irt.anchorMin = new Vector2(0f, 0f);
        irt.anchorMax = new Vector2(1f, 0f);
        irt.pivot = new Vector2(0.5f, 0f);
        irt.offsetMin = new Vector2(12f, 10f);
        irt.offsetMax = new Vector2(-78f, 40f);

        var inBg = inGo.GetComponent<Image>();
        Sprite slotBr = GrimoireTheme.GetSlotBronzeSprite();
        if (slotBr != null) GrimoireTheme.ApplySliced(inBg, slotBr, new Color(0.82f, 0.76f, 0.68f, 0.96f));
        else inBg.color = new Color(0.04f, 0.032f, 0.026f, 0.94f);

        _lobbyChatPlaceholder = MakeText(inGo.transform, "Placeholder", "Press [Enter] to chat...", 12, FontStyle.Italic, TextAnchor.MiddleLeft, new Color(0.68f, 0.62f, 0.52f, 0.76f));
        _lobbyChatPlaceholder.resizeTextForBestFit = true;
        _lobbyChatPlaceholder.resizeTextMinSize = 9;
        _lobbyChatPlaceholder.resizeTextMaxSize = 12;
        _lobbyChatPlaceholder.rectTransform.anchorMin = Vector2.zero;
        _lobbyChatPlaceholder.rectTransform.anchorMax = Vector2.one;
        _lobbyChatPlaceholder.rectTransform.offsetMin = new Vector2(10f, 2f);
        _lobbyChatPlaceholder.rectTransform.offsetMax = new Vector2(-8f, -2f);

        var inTxt = MakeText(inGo.transform, "Text", "", 13, FontStyle.Normal, TextAnchor.MiddleLeft, IvoryText);
        inTxt.supportRichText = false;
        inTxt.resizeTextForBestFit = true;
        inTxt.resizeTextMinSize = 10;
        inTxt.resizeTextMaxSize = 13;
        inTxt.rectTransform.anchorMin = Vector2.zero;
        inTxt.rectTransform.anchorMax = Vector2.one;
        inTxt.rectTransform.offsetMin = new Vector2(10f, 2f);
        inTxt.rectTransform.offsetMax = new Vector2(-8f, -2f);

        _lobbyChatInput = inGo.GetComponent<InputField>();
        _lobbyChatInput.textComponent = inTxt;
        _lobbyChatInput.placeholder = _lobbyChatPlaceholder;
        _lobbyChatInput.characterLimit = 120;

        var sendGo = new GameObject("SendBtn", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Button));
        sendGo.transform.SetParent(crt, false);
        var srt = (RectTransform)sendGo.transform;
        srt.anchorMin = srt.anchorMax = srt.pivot = new Vector2(1f, 0f);
        srt.anchoredPosition = new Vector2(-12f, 10f);
        srt.sizeDelta = new Vector2(60f, 30f);
        var sendBtn = sendGo.GetComponent<Button>();
        GrimoireTheme.ApplySpriteSwapWoodButton(sendBtn, sendGo.GetComponent<Image>());
        sendBtn.onClick.AddListener(OnClickSendLobbyChat);
        AttachHoverSfx(sendBtn);

        _lobbyChatSendLabel = MakeText(srt, "SendLbl", "SEND", 11, FontStyle.Bold, TextAnchor.MiddleCenter, GoldBright);
        _lobbyChatSendLabel.resizeTextForBestFit = true;
        _lobbyChatSendLabel.resizeTextMinSize = 8;
        _lobbyChatSendLabel.resizeTextMaxSize = 11;
        _lobbyChatSendLabel.rectTransform.anchorMin = Vector2.zero;
        _lobbyChatSendLabel.rectTransform.anchorMax = Vector2.one;
        _lobbyChatSendLabel.rectTransform.offsetMin = new Vector2(4f, 5f);
        _lobbyChatSendLabel.rectTransform.offsetMax = new Vector2(-4f, -1f);
        UITheme.AddOutline(_lobbyChatSendLabel.gameObject);

        RefreshLobbyChatLabels();
    }

    private void BuildBottomRightActionBar(Transform parent)
    {
        // 1. ปุ่ม PLAY สำหรับ Host (258x54 ข้างซ้ายปุ่ม READY พร้อม BestFit ฟอนต์ไม่ล้นขอบ!)
        _playGlowImg = MakeImage(parent, "PlayAuraGlow", new Color(1f, 0.85f, 0.36f, 0f));
        _playGlowImg.sprite = _radialGlowSprite;
        _playGlowImg.raycastTarget = false;
        var pgrt = _playGlowImg.rectTransform;
        pgrt.anchorMin = pgrt.anchorMax = pgrt.pivot = new Vector2(1f, 0f);
        pgrt.anchoredPosition = new Vector2(-280f, 2f);
        pgrt.sizeDelta = new Vector2(292f, 84f);

        var playGo = new GameObject("CampfirePlayBtn", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Button));
        playGo.transform.SetParent(parent, false);
        var prt = (RectTransform)playGo.transform;
        prt.anchorMin = prt.anchorMax = prt.pivot = new Vector2(1f, 0f);
        prt.anchoredPosition = new Vector2(-296f, 16f);
        prt.sizeDelta = new Vector2(258f, 54f);
        _newPlayImg = playGo.GetComponent<Image>();
        _newPlayBtn = playGo.GetComponent<Button>();
        GrimoireTheme.ApplySpriteSwapWoodButton(_newPlayBtn, _newPlayImg);
        _newPlayBtn.onClick.AddListener(OnClickPlay);
        AttachHoverSfx(_newPlayBtn);
        UITheme.AddShadow(playGo, 4f);

        _newPlayLabel = MakeText(prt, "PlayLbl", "PLAY", 17, FontStyle.Bold, TextAnchor.MiddleCenter, GoldBright);
        _newPlayLabel.resizeTextForBestFit = true;
        _newPlayLabel.resizeTextMinSize = 13;
        _newPlayLabel.resizeTextMaxSize = 18;
        _newPlayLabel.rectTransform.anchorMin = Vector2.zero;
        _newPlayLabel.rectTransform.anchorMax = Vector2.one;
        _newPlayLabel.rectTransform.offsetMin = new Vector2(14f, 6f);
        _newPlayLabel.rectTransform.offsetMax = new Vector2(-14f, -2f);
        UITheme.AddOutline(_newPlayLabel.gameObject);

        // 2. ปุ่ม READY มุมขวาล่าง (252x54 เรืองแสงสีแดงเพลิง / เขียวมรกต พร้อม BestFit ฟอนต์คมกริบ!)
        _readyGlowImg = MakeImage(parent, "ReadyEmberGlow", new Color(0.92f, 0.18f, 0.15f, 0.44f));
        _readyGlowImg.sprite = _radialGlowSprite;
        _readyGlowImg.raycastTarget = false;
        var rgrt = _readyGlowImg.rectTransform;
        rgrt.anchorMin = rgrt.anchorMax = rgrt.pivot = new Vector2(1f, 0f);
        rgrt.anchoredPosition = new Vector2(-10f, 2f);
        rgrt.sizeDelta = new Vector2(292f, 86f);

        var readyGo = new GameObject("CampfireReadyBtn", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Button));
        readyGo.transform.SetParent(parent, false);
        var rrt = (RectTransform)readyGo.transform;
        rrt.anchorMin = rrt.anchorMax = rrt.pivot = new Vector2(1f, 0f);
        rrt.anchoredPosition = new Vector2(-24f, 16f);
        rrt.sizeDelta = new Vector2(252f, 54f);
        _newReadyImg = readyGo.GetComponent<Image>();
        _newReadyBtn = readyGo.GetComponent<Button>();
        GrimoireTheme.ApplySpriteSwapWoodButton(_newReadyBtn, _newReadyImg);
        _newReadyBtn.onClick.AddListener(OnClickReady);
        AttachHoverSfx(_newReadyBtn);
        UITheme.AddShadow(readyGo, 4f);

        _newReadyLabel = MakeText(rrt, "ReadyLbl", "READY", 19, FontStyle.Bold, TextAnchor.MiddleCenter, IvoryText);
        _newReadyLabel.resizeTextForBestFit = true;
        _newReadyLabel.resizeTextMinSize = 14;
        _newReadyLabel.resizeTextMaxSize = 19;
        _newReadyLabel.rectTransform.anchorMin = Vector2.zero;
        _newReadyLabel.rectTransform.anchorMax = Vector2.one;
        _newReadyLabel.rectTransform.offsetMin = new Vector2(14f, 6f);
        _newReadyLabel.rectTransform.offsetMax = new Vector2(-14f, -2f);
        UITheme.AddOutline(_newReadyLabel.gameObject);
    }

    private void Build3DOverheadReadyBadges(Transform parent)
    {
        var layer = new GameObject("OverheadReadyBadgesLayer", typeof(RectTransform));
        layer.transform.SetParent(parent, false);
        Stretch((RectTransform)layer.transform, 0f);

        Sprite plaque = GrimoireTheme.GetTooltipDarkSprite();
        for (int i = 0; i < LobbyNetwork.MaxPlayers; i++)
        {
            var root = MakeImage(layer.transform, $"HeroReadyBadge_{i}", new Color(0.18f, 0.08f, 0.08f, 0.88f));
            if (plaque != null) GrimoireTheme.ApplySliced(root, plaque, new Color(0.18f, 0.08f, 0.08f, 0.88f));
            root.raycastTarget = false;
            var rt = root.rectTransform;
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0f);
            rt.anchoredPosition = Vector2.zero;
            rt.sizeDelta = new Vector2(158f, 44f);
            UITheme.AddShadow(root.gameObject, 2f);

            var orbTxt = MakeText(rt, "QuestionOrb", "?", 48, FontStyle.Bold, TextAnchor.MiddleCenter, GoldBright);
            orbTxt.raycastTarget = false;
            orbTxt.rectTransform.anchorMin = orbTxt.rectTransform.anchorMax = new Vector2(0.5f, 1f);
            orbTxt.rectTransform.pivot = new Vector2(0.5f, 0f);
            orbTxt.rectTransform.anchoredPosition = new Vector2(0f, 6f);
            orbTxt.rectTransform.sizeDelta = new Vector2(72f, 58f);
            UITheme.AddOutline(orbTxt.gameObject);
            UITheme.AddShadow(orbTxt.gameObject, 2f);
            orbTxt.gameObject.SetActive(false);

            var nameTxt = MakeText(rt, "Name", "Adventurer", 12, FontStyle.Bold, TextAnchor.MiddleCenter, IvoryText);
            nameTxt.resizeTextForBestFit = true;
            nameTxt.resizeTextMinSize = 9;
            nameTxt.resizeTextMaxSize = 12;
            nameTxt.rectTransform.anchorMin = new Vector2(0f, 0.48f);
            nameTxt.rectTransform.anchorMax = new Vector2(1f, 0.96f);
            nameTxt.rectTransform.offsetMin = new Vector2(6f, 0f);
            nameTxt.rectTransform.offsetMax = new Vector2(-6f, 0f);
            UITheme.AddOutline(nameTxt.gameObject);

            var statusTxt = MakeText(rt, "Status", "NOT READY", 11, FontStyle.Bold, TextAnchor.MiddleCenter, IvoryText);
            statusTxt.resizeTextForBestFit = true;
            statusTxt.resizeTextMinSize = 9;
            statusTxt.resizeTextMaxSize = 12;
            statusTxt.rectTransform.anchorMin = new Vector2(0f, 0.04f);
            statusTxt.rectTransform.anchorMax = new Vector2(1f, 0.50f);
            statusTxt.rectTransform.offsetMin = new Vector2(6f, 0f);
            statusTxt.rectTransform.offsetMax = new Vector2(-6f, 0f);
            UITheme.AddOutline(statusTxt.gameObject);

            root.gameObject.SetActive(false);
            _overheadReadyBadges[i] = new OverheadReadyBadgeUI
            {
                root = root.gameObject,
                rect = rt,
                bgImg = root,
                questionOrbText = orbTxt,
                nameText = nameTxt,
                statusText = statusTxt
            };
        }
    }

    private void BuildSideInfoDrawer(Transform parent)
    {
        var drawerGo = new GameObject("LobbySideInfoDrawer", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        drawerGo.transform.SetParent(parent, false);
        var drt = (RectTransform)drawerGo.transform;
        drt.anchorMin = drt.anchorMax = drt.pivot = new Vector2(0f, 1f);
        drt.anchoredPosition = new Vector2(112f, -124f);
        drt.sizeDelta = new Vector2(380f, 260f);

        var img = drawerGo.GetComponent<Image>();
        Sprite plaque = GrimoireTheme.GetTooltipDarkSprite();
        if (plaque != null) GrimoireTheme.ApplySliced(img, plaque, new Color(0.88f, 0.82f, 0.74f, 0.96f));
        else img.color = new Color(0.06f, 0.05f, 0.04f, 0.94f);
        UITheme.AddShadow(drawerGo, 5f);

        _sideDrawerTitle = MakeText(drt, "Title", "", 16, FontStyle.Bold, TextAnchor.MiddleLeft, GoldBright);
        PlaceTopLeft(_sideDrawerTitle.rectTransform, 22f, 16f, 300f, 28f);
        UITheme.AddOutline(_sideDrawerTitle.gameObject);

        var closeGo = new GameObject("CloseBtn", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Button));
        closeGo.transform.SetParent(drt, false);
        var crt = (RectTransform)closeGo.transform;
        crt.anchorMin = crt.anchorMax = crt.pivot = new Vector2(1f, 1f);
        crt.anchoredPosition = new Vector2(-14f, -14f);
        crt.sizeDelta = new Vector2(26f, 26f);
        GrimoireTheme.ApplyCloseIconButton(closeGo.GetComponent<Button>(), closeGo.GetComponent<Image>());
        closeGo.GetComponent<Button>().onClick.AddListener(() => { PlayUiClick(); SetDrawerMode(0); });

        Sprite divSp = GrimoireTheme.GetDividerGoldSprite();
        if (divSp != null)
        {
            var div = MakeImage(drt, "Divider", new Color(0.95f, 0.84f, 0.56f, 0.76f));
            div.sprite = divSp;
            div.preserveAspect = true;
            div.raycastTarget = false;
            var dvrt = div.rectTransform;
            dvrt.anchorMin = dvrt.anchorMax = dvrt.pivot = new Vector2(0.5f, 1f);
            dvrt.anchoredPosition = new Vector2(0f, -46f);
            dvrt.sizeDelta = new Vector2(300f, 20f);
        }

        _sideDrawerBody = MakeText(drt, "Body", "", 14, FontStyle.Normal, TextAnchor.UpperLeft, IvoryText);
        _sideDrawerBody.horizontalOverflow = HorizontalWrapMode.Wrap;
        _sideDrawerBody.lineSpacing = 1.25f;
        PlaceTopLeft(_sideDrawerBody.rectTransform, 22f, 70f, 336f, 174f);

        _sideDrawerObj = drawerGo;
        drawerGo.SetActive(false);
    }

    private void BuildRailTooltip(Transform parent)
    {
        var tipGo = new GameObject("RailHoverTooltip", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        tipGo.transform.SetParent(parent, false);
        var img = tipGo.GetComponent<Image>();
        Sprite plaque = GrimoireTheme.GetTooltipDarkSprite();
        if (plaque != null) GrimoireTheme.ApplySliced(img, plaque, new Color(0.92f, 0.86f, 0.78f, 0.96f));
        else img.color = new Color(0.06f, 0.05f, 0.04f, 0.95f);
        img.raycastTarget = false;

        _railTooltipObj = tipGo;
        _railTooltipRect = (RectTransform)tipGo.transform;
        _railTooltipRect.anchorMin = _railTooltipRect.anchorMax = new Vector2(0f, 0.5f);
        _railTooltipRect.pivot = new Vector2(0f, 0.5f);
        _railTooltipRect.sizeDelta = new Vector2(236f, 40f);

        _railTooltipText = MakeText(_railTooltipRect, "TipTxt", "", 13, FontStyle.Bold, TextAnchor.MiddleCenter, GoldBright);
        Stretch(_railTooltipText.rectTransform, 8f);

        tipGo.SetActive(false);
    }

    private void ShowRailTooltip(int idx, RectTransform slotRt)
    {
        if (_railTooltipObj == null || _railTooltipText == null) return;
        _railTooltipText.text = idx switch
        {
            0 => GameLocalization.T("Edit Hero & 3D Profile", "เลือกฮีโร่และโปรไฟล์ 3D"),
            1 => GameLocalization.T("Realm & Party Info", "ข้อมูลห้องและปาร์ตี้"),
            2 => GameLocalization.T("Quick Controls Guide", "คู่มือปุ่มควบคุมด่วน"),
            _ => GameLocalization.T("Game Settings", "ตั้งค่าเกม")
        };
        if (slotRt != null)
            _railTooltipRect.position = slotRt.TransformPoint(new Vector3(46f, 0f, 0f));
        _railTooltipObj.SetActive(true);
    }

    private void HideRailTooltip()
    {
        if (_railTooltipObj != null && _railTooltipObj.activeSelf)
            _railTooltipObj.SetActive(false);
    }

    // ------------------------------------------------------------------ Procedural Sprites & UI Helpers

    private void BuildProceduralSprites()
    {
        _edgeVignetteSprite = CreateEdgeVignetteSprite();
        _radialGlowSprite = CreateRadialGlowSprite();
        _circleMaskSprite = CreateCircleMaskSprite();
    }

    /// <summary>เงา Vignette อุ่นรอบขอบจอทั้ง 4 ด้าน (กลางจอใส 100%) ช่วยให้ฉาก 3D และ UI ดูหรูมีมิติขึ้นทันที</summary>
    private Sprite CreateEdgeVignetteSprite()
    {
        const int w = 256;
        const int h = 144;
        var tex = new Texture2D(w, h, TextureFormat.RGBA32, false)
        {
            filterMode = FilterMode.Bilinear,
            wrapMode = TextureWrapMode.Clamp
        };
        var px = new Color[w * h];
        for (int y = 0; y < h; y++)
        {
            float ny = (y / (float)(h - 1) - 0.5f) * 2f;
            for (int x = 0; x < w; x++)
            {
                float nx = (x / (float)(w - 1) - 0.5f) * 2f;
                float r = Mathf.Sqrt(nx * nx * 0.72f + ny * ny * 0.95f);
                float a = Mathf.Clamp01((r - 0.62f) / 0.65f);
                a = a * a * 0.62f;
                px[y * w + x] = new Color(0.045f, 0.035f, 0.025f, a);
            }
        }
        tex.SetPixels(px);
        tex.Apply();
        var sp = Sprite.Create(tex, new Rect(0, 0, w, h), new Vector2(0.5f, 0.5f));
        _genTextures.Add(tex);
        _genSprites.Add(sp);
        return sp;
    }

    private Sprite CreateRadialGlowSprite()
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
                float a = Mathf.Pow(Mathf.Clamp01(1f - r), 2.0f);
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
                float a = Mathf.Clamp01((1f - r) / 0.04f);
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

    private static void PlayUiClick()
    {
        if (GUIControl.Instance != null)
            GUIControl.Instance.PlayButtonClickSound();
        else
            GameAudioManager.Play(GameSfxCue.UiClick);
    }

    private static Image MakeImage(Transform parent, string name, Color color)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        go.transform.SetParent(parent, false);
        var img = go.GetComponent<Image>();
        img.color = color;
        return img;
    }

    private Text MakeText(Transform parent, string name, string content, int size, FontStyle style, TextAnchor align, Color color)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
        go.transform.SetParent(parent, false);
        var txt = go.GetComponent<Text>();
        txt.font = _font != null ? _font : UITheme.GetFont();
        txt.text = content;
        txt.fontSize = size;
        txt.fontStyle = style;
        txt.alignment = align;
        txt.color = color;
        txt.raycastTarget = false;
        GameLocalization.EnsureThaiVerticalSafe(txt);
        return txt;
    }

    private static void Stretch(RectTransform rt, float pad)
    {
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = new Vector2(pad, pad);
        rt.offsetMax = new Vector2(-pad, -pad);
    }

    private static void PlaceTopLeft(RectTransform rt, float x, float y, float w, float h)
    {
        rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0f, 1f);
        rt.anchoredPosition = new Vector2(x, -y);
        rt.sizeDelta = new Vector2(w, h);
    }
}
