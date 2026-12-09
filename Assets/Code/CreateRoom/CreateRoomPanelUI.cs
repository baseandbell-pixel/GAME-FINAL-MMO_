using System.Collections.Generic;
using Fusion;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class CreateRoomPanelUI : MonoBehaviour
{
    [Header("Controls")]
    public Button createRoomButton;
    public Button backButton;
    public TMP_InputField roomNameInput;

    [Header("Private Room Settings")]
    [Tooltip("Toggle สำหรับเลือกว่าจะตั้งเป็นห้อง Private หรือไม่")]
    public Toggle privateToggle;
    [Tooltip("ช่องกรอกรหัสผ่าน (จะแสดง/เปิดให้พิมพ์เมื่อติ๊ก Private)")]
    public TMP_InputField passwordInput;
    [Tooltip("ข้อความแจ้งเตือน เช่น กรณีกดสร้างห้อง Private แต่ลืมใส่รหัสผ่าน (Optional)")]
    public TMP_Text warningText;
    [Tooltip("หน้าต่าง Popup สำหรับให้ผู้เล่นคนอื่นกรอกรหัสผ่านตอนกด Join")]
    public PasswordPopupUI passwordPopup;

    [Header("Room List")]
    public Transform roomListContainer;
    public RoomItemUI roomItemPrefab;

    [Header("Empty State (Optional)")]
    public GameObject emptyListPlaceholder;
    public GameObject[] blankSlotRows;

    [Header("Navigation")]
    public GUIControl guiControl;

    readonly List<RoomItemUI> _spawnedItems = new List<RoomItemUI>();
    readonly Dictionary<string, SessionInfo> _sessionLookup = new Dictionary<string, SessionInfo>();
    bool _isRequesting;

    // แถบค้นหา + ตัวกรองด่วน (Hide Full / Public Only) + ปุ่มรีเฟรช + Empty State บนหน้ากระดาษฝั่งซ้ายของสมุดเปิด
    private GameObject _leftBrowserChromeRoot;
    private InputField _searchInput;
    private Text _searchPlaceholder;
    private Text _refreshBtnLabel;
    private Button _filterHideFullBtn;
    private Image _filterHideFullBg;
    private Text _filterHideFullLabel;
    private Button _filterPublicOnlyBtn;
    private Image _filterPublicOnlyBg;
    private Text _filterPublicOnlyLabel;
    private Text _roomCountBadgeText;
    private int _lastShownRoomCount;
    private int _lastTotalRoomCount;
    private bool _filterHideFull;
    private bool _filterPublicOnly;
    private GameObject _parchmentEmptyState;
    private Text _parchmentEmptyTitle;
    private Text _parchmentEmptySub;
    private string _searchQuery = string.Empty;
    private IReadOnlyList<SessionInfo> _lastSessions;

    // ตัวเลือกจำนวนผู้เล่นสูงสุด (4 / 5 / 6 / 7 / 8 คน) บนหน้าขวาของสมุดเปิด (ค่าเริ่มต้น = 4)
    private GameObject _maxPlayersSelectorRoot;
    private Text _maxPlayersTitleText;
    private Text _maxPlayersHintText;
    private readonly Button[] _maxPlayerButtons = new Button[5];
    private readonly Image[] _maxPlayerBgs = new Image[5];
    private readonly Text[] _maxPlayerLabels = new Text[5];
    private int _selectedMaxPlayers = LobbyNetwork.DefaultMaxPlayers;
    private bool _shiftedCreateBtnForSelector;
    private bool _alignedPasswordInput;

    GUIControl Gui => guiControl != null ? guiControl : GUIControl.Instance;

    void Awake()
    {
        if (passwordPopup == null)
            passwordPopup = FindAnyObjectByType<PasswordPopupUI>(FindObjectsInactive.Include);
    }

    void OnEnable()
    {
        EnsureLeftBrowserChrome();
        EnsureMaxPlayersSelector();
        if (createRoomButton) createRoomButton.onClick.AddListener(OnClickCreateRoom);
        if (backButton) backButton.onClick.AddListener(OnClickBack);
        if (privateToggle) privateToggle.onValueChanged.AddListener(OnPrivateToggleChanged);
        GameLocalization.LanguageChanged += OnLanguageChanged;

        if (warningText) warningText.text = "";
        OnPrivateToggleChanged(privateToggle != null && privateToggle.isOn);

        if (LobbyNetwork.Instance != null)
        {
            LobbyNetwork.Instance.OnSessionListChanged += RefreshRoomList;
            RefreshRoomList(LobbyNetwork.Instance.CachedSessions);
            if (LobbyNetwork.Instance.CurrentState == LobbyNetwork.State.Idle ||
                LobbyNetwork.Instance.CurrentState == LobbyNetwork.State.Failed ||
                LobbyNetwork.Instance.Runner == null ||
                LobbyNetwork.Instance.Runner.IsShutdown)
            {
                _ = EnsureSessionLobbyConnectedAsync();
            }
        }
        else
        {
            RefreshRoomList(null);
        }

        RefreshLocalizedTexts();
        SetInteractable(true);
    }

    void OnDisable()
    {
        if (createRoomButton) createRoomButton.onClick.RemoveListener(OnClickCreateRoom);
        if (backButton) backButton.onClick.RemoveListener(OnClickBack);
        if (privateToggle) privateToggle.onValueChanged.RemoveListener(OnPrivateToggleChanged);
        GameLocalization.LanguageChanged -= OnLanguageChanged;

        if (LobbyNetwork.Instance != null)
            LobbyNetwork.Instance.OnSessionListChanged -= RefreshRoomList;
    }

    void OnLanguageChanged()
    {
        RefreshLocalizedTexts();
        RefreshRoomList(_lastSessions);
    }

    void RefreshLocalizedTexts()
    {
        if (createRoomButton != null)
        {
            var lbl = createRoomButton.GetComponentInChildren<TMP_Text>(true);
            if (lbl != null)
            {
                GameLocalization.EnsureTmpThaiSupport(lbl);
                lbl.enableAutoSizing = true;
                lbl.fontSizeMin = 12f;
                lbl.fontSizeMax = 18f;
                lbl.margin = new Vector4(10f, 3f, 10f, 3f);
                lbl.text = GameLocalization.T("CREATE ROOM", "สร้างห้อง");
            }
        }
        if (backButton != null)
        {
            var lbl = backButton.GetComponentInChildren<TMP_Text>(true);
            if (lbl != null)
            {
                GameLocalization.EnsureTmpThaiSupport(lbl);
                lbl.enableAutoSizing = true;
                lbl.fontSizeMin = 12f;
                lbl.fontSizeMax = 17f;
                lbl.margin = new Vector4(12f, 4f, 12f, 4f);
                lbl.text = GameLocalization.T("← BACK", "← ย้อนกลับ");
            }
        }
        if (emptyListPlaceholder != null)
        {
            var lbl = emptyListPlaceholder.GetComponentInChildren<TMP_Text>(true);
            if (lbl != null)
            {
                GameLocalization.EnsureTmpThaiSupport(lbl);
                lbl.text = GameLocalization.T("No active rooms found. Create one to start!", "ยังไม่มีห้องที่เปิดอยู่ กดสร้างห้องใหม่ได้เลย!");
            }
        }
        if (_searchPlaceholder != null)
            _searchPlaceholder.text = GameLocalization.T("Search open realms...", "ค้นหาชื่อห้องที่เปิดอยู่...");
        if (_refreshBtnLabel != null)
            _refreshBtnLabel.text = GameLocalization.T("REFRESH", "รีเฟรช");
        RefreshFilterPillsVisual();
        RefreshMaxPlayersSelectorVisual();
        RefreshEmptyStateText();
    }

    private void RefreshFilterPillsVisual()
    {
        Color activeBg = new Color(0.28f, 0.20f, 0.10f, 0.94f);
        Color idleBg = new Color(0.76f, 0.67f, 0.52f, 0.62f);
        Color activeTxt = new Color(0.98f, 0.85f, 0.46f, 1f);
        Color idleTxt = new Color(0.20f, 0.14f, 0.08f, 0.92f);

        if (_filterHideFullBg != null) _filterHideFullBg.color = _filterHideFull ? activeBg : idleBg;
        if (_filterHideFullLabel != null)
        {
            _filterHideFullLabel.color = _filterHideFull ? activeTxt : idleTxt;
            _filterHideFullLabel.text = (_filterHideFull ? "✓ " : "○ ") + GameLocalization.T("Hide Full", "ซ่อนห้องเต็ม");
        }

        if (_filterPublicOnlyBg != null) _filterPublicOnlyBg.color = _filterPublicOnly ? activeBg : idleBg;
        if (_filterPublicOnlyLabel != null)
        {
            _filterPublicOnlyLabel.color = _filterPublicOnly ? activeTxt : idleTxt;
            _filterPublicOnlyLabel.text = (_filterPublicOnly ? "✓ " : "○ ") + GameLocalization.T("Public Only", "เฉพาะสาธารณะ");
        }
        RefreshRoomCountBadge();
    }

    private void RefreshRoomCountBadge()
    {
        if (_roomCountBadgeText == null) return;
        if (_lastTotalRoomCount <= 0)
        {
            _roomCountBadgeText.text = GameLocalization.T("0 Realms", "0 ห้อง");
        }
        else if (_lastShownRoomCount == _lastTotalRoomCount)
        {
            _roomCountBadgeText.text = GameLocalization.Tf("{0} Realms", "{0} ห้อง", _lastTotalRoomCount);
        }
        else
        {
            _roomCountBadgeText.text = GameLocalization.Tf("Showing {0}/{1}", "แสดง {0}/{1}", _lastShownRoomCount, _lastTotalRoomCount);
        }
    }

    private void RefreshEmptyStateText()
    {
        if (_parchmentEmptyTitle == null || _parchmentEmptySub == null) return;
        bool hasQuery = !string.IsNullOrWhiteSpace(_searchQuery) || _filterHideFull || _filterPublicOnly;
        if (hasQuery)
        {
            _parchmentEmptyTitle.text = GameLocalization.T("NO MATCHING REALMS", "ไม่พบห้องที่ตรงเงื่อนไข");
            _parchmentEmptySub.text = GameLocalization.T(
                "Try clearing the search box or disabling filters above.",
                "ลองล้างคำค้นหา หรือปิดตัวกรองห้องด้านบน");
        }
        else
        {
            _parchmentEmptyTitle.text = GameLocalization.T("NO OPEN REALMS YET", "ยังไม่มีห้องที่เปิดอยู่");
            _parchmentEmptySub.text = GameLocalization.T(
                "Forge a new party realm on the right page,\nor click Refresh to check for friends' rooms.",
                "สามารถตั้งชื่อและสร้างห้องปาร์ตี้ใหม่ได้ที่หน้าขวา\nหรือกดปุ่มรีเฟรชเพื่อตรวจสอบห้องของเพื่อน");
        }
    }

    /// <summary>สร้างแถบค้นหา ปุ่มรีเฟรช และป้าย Empty State สไตล์หมึกน้ำตาลเข้มบนหน้ากระดาษฝั่งซ้ายของสมุดเปิด</summary>
    private void EnsureLeftBrowserChrome()
    {
        if (_leftBrowserChromeRoot != null) return;

        Font font = UITheme.GetFont();
        Color inkDark = new Color(0.16f, 0.10f, 0.06f, 1f);
        Color inkCrimson = new Color(0.46f, 0.10f, 0.08f, 1f);
        Color inkMuted = new Color(0.36f, 0.26f, 0.17f, 0.90f);

        var rootGo = new GameObject("GrimoireRoomBrowserChrome", typeof(RectTransform));
        rootGo.transform.SetParent(transform, false);
        _leftBrowserChromeRoot = rootGo;
        var rrt = (RectTransform)rootGo.transform;
        rrt.anchorMin = new Vector2(0.08f, 0.10f);
        rrt.anchorMax = new Vector2(0.47f, 0.88f);
        rrt.offsetMin = Vector2.zero;
        rrt.offsetMax = Vector2.zero;

        // แถบค้นหา + ปุ่ม Refresh ด้านบนหน้าซ้าย
        var searchGo = new GameObject("RealmSearchInput", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(InputField));
        searchGo.transform.SetParent(rrt, false);
        var srt = (RectTransform)searchGo.transform;
        srt.anchorMin = new Vector2(0f, 1f);
        srt.anchorMax = new Vector2(1f, 1f);
        srt.pivot = new Vector2(0f, 1f);
        srt.offsetMin = new Vector2(12f, -44f);
        srt.offsetMax = new Vector2(-124f, -4f);

        var sBg = searchGo.GetComponent<Image>();
        Sprite insetSp = GrimoireTheme.GetParchmentInsetSprite();
        if (insetSp != null) GrimoireTheme.ApplySliced(sBg, insetSp, new Color(0.92f, 0.85f, 0.72f, 0.95f));
        else sBg.color = new Color(0.86f, 0.78f, 0.64f, 0.85f);

        var phGo = new GameObject("Placeholder", typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
        phGo.transform.SetParent(srt, false);
        _searchPlaceholder = phGo.GetComponent<Text>();
        _searchPlaceholder.font = font;
        _searchPlaceholder.fontSize = 14;
        _searchPlaceholder.fontStyle = FontStyle.Italic;
        _searchPlaceholder.alignment = TextAnchor.MiddleLeft;
        _searchPlaceholder.color = inkMuted;
        _searchPlaceholder.raycastTarget = false;
        GameLocalization.EnsureThaiVerticalSafe(_searchPlaceholder);
        var phRt = _searchPlaceholder.rectTransform;
        phRt.anchorMin = Vector2.zero; phRt.anchorMax = Vector2.one;
        phRt.offsetMin = new Vector2(14f, 4f); phRt.offsetMax = new Vector2(-10f, -4f);

        var txGo = new GameObject("Text", typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
        txGo.transform.SetParent(srt, false);
        var inTxt = txGo.GetComponent<Text>();
        inTxt.font = font;
        inTxt.fontSize = 15;
        inTxt.fontStyle = FontStyle.Bold;
        inTxt.alignment = TextAnchor.MiddleLeft;
        inTxt.color = inkDark;
        inTxt.supportRichText = false;
        GameLocalization.EnsureThaiVerticalSafe(inTxt);
        var txRt = inTxt.rectTransform;
        txRt.anchorMin = Vector2.zero; txRt.anchorMax = Vector2.one;
        txRt.offsetMin = new Vector2(14f, 4f); txRt.offsetMax = new Vector2(-10f, -4f);

        _searchInput = searchGo.GetComponent<InputField>();
        _searchInput.textComponent = inTxt;
        _searchInput.placeholder = _searchPlaceholder;
        _searchInput.characterLimit = 28;
        _searchInput.onValueChanged.AddListener(q =>
        {
            _searchQuery = q != null ? q.Trim() : string.Empty;
            RefreshRoomList(_lastSessions);
        });

        var refGo = new GameObject("RefreshRoomsBtn", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Button));
        refGo.transform.SetParent(rrt, false);
        var rbt = (RectTransform)refGo.transform;
        rbt.anchorMin = new Vector2(1f, 1f);
        rbt.anchorMax = new Vector2(1f, 1f);
        rbt.pivot = new Vector2(1f, 1f);
        rbt.anchoredPosition = new Vector2(-12f, -4f);
        rbt.sizeDelta = new Vector2(104f, 40f);
        var refBtn = refGo.GetComponent<Button>();
        GrimoireTheme.ApplySpriteSwapWoodButton(refBtn, refGo.GetComponent<Image>());
        LobbyGrimoireStyler.AttachHoverSound(refBtn);
        refBtn.onClick.AddListener(OnClickRefreshRooms);

        var refLblGo = new GameObject("Lbl", typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
        refLblGo.transform.SetParent(rbt, false);
        _refreshBtnLabel = refLblGo.GetComponent<Text>();
        _refreshBtnLabel.font = font;
        _refreshBtnLabel.fontSize = 12;
        _refreshBtnLabel.fontStyle = FontStyle.Bold;
        _refreshBtnLabel.alignment = TextAnchor.MiddleCenter;
        _refreshBtnLabel.resizeTextForBestFit = true;
        _refreshBtnLabel.resizeTextMinSize = 9;
        _refreshBtnLabel.resizeTextMaxSize = 12;
        _refreshBtnLabel.color = new Color(0.98f, 0.85f, 0.46f, 1f);
        _refreshBtnLabel.raycastTarget = false;
        GameLocalization.EnsureThaiVerticalSafe(_refreshBtnLabel);
        UITheme.AddOutline(refLblGo);
        var rlRt = _refreshBtnLabel.rectTransform;
        rlRt.anchorMin = Vector2.zero; rlRt.anchorMax = Vector2.one;
        rlRt.offsetMin = new Vector2(4f, 2f); rlRt.offsetMax = new Vector2(-4f, -2f);

        // ตัวกรองด่วน (Hide Full / Public Only) ใต้ช่องค้นหาฝั่งซ้าย
        CreateFilterPill(rrt, "FilterHideFullBtn", 12f, -50f, 150f, font,
            out _filterHideFullBtn, out _filterHideFullBg, out _filterHideFullLabel, () =>
            {
                GameAudioManager.Play(GameSfxCue.UiClick);
                _filterHideFull = !_filterHideFull;
                RefreshFilterPillsVisual();
                RefreshRoomList(_lastSessions);
            });
        CreateFilterPill(rrt, "FilterPublicOnlyBtn", 170f, -50f, 168f, font,
            out _filterPublicOnlyBtn, out _filterPublicOnlyBg, out _filterPublicOnlyLabel, () =>
            {
                GameAudioManager.Play(GameSfxCue.UiClick);
                _filterPublicOnly = !_filterPublicOnly;
                RefreshFilterPillsVisual();
                RefreshRoomList(_lastSessions);
            });

        // ป้ายนับจำนวนห้องที่แสดง / ทั้งหมด (D3)
        var cntGo = new GameObject("RoomCountBadge", typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
        cntGo.transform.SetParent(rrt, false);
        var crt = (RectTransform)cntGo.transform;
        crt.anchorMin = crt.anchorMax = crt.pivot = new Vector2(1f, 1f);
        crt.anchoredPosition = new Vector2(-14f, -50f);
        crt.sizeDelta = new Vector2(150f, 28f);
        _roomCountBadgeText = cntGo.GetComponent<Text>();
        _roomCountBadgeText.font = font;
        _roomCountBadgeText.fontSize = 12;
        _roomCountBadgeText.fontStyle = FontStyle.Bold;
        _roomCountBadgeText.alignment = TextAnchor.MiddleRight;
        _roomCountBadgeText.color = inkCrimson;
        _roomCountBadgeText.raycastTarget = false;
        GameLocalization.EnsureThaiVerticalSafe(_roomCountBadgeText);

        RefreshFilterPillsVisual();

        // Empty State สวยๆ ตรงกลางหน้าซ้ายเมื่อยังไม่มีห้องเปิดอยู่
        var emptyGo = new GameObject("ParchmentEmptyState", typeof(RectTransform));
        emptyGo.transform.SetParent(rrt, false);
        _parchmentEmptyState = emptyGo;
        var ert = (RectTransform)emptyGo.transform;
        ert.anchorMin = ert.anchorMax = ert.pivot = new Vector2(0.5f, 0.5f);
        ert.anchoredPosition = new Vector2(0f, -12f);
        ert.sizeDelta = new Vector2(480f, 220f);

        Sprite compass = GrimoireTheme.GetCompassRoseSprite();
        if (compass != null)
        {
            var iconGo = new GameObject("CompassEmblem", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            iconGo.transform.SetParent(ert, false);
            var ic = iconGo.GetComponent<Image>();
            ic.sprite = compass;
            ic.preserveAspect = true;
            ic.color = new Color(0.46f, 0.30f, 0.16f, 0.42f);
            ic.raycastTarget = false;
            var icRt = ic.rectTransform;
            icRt.anchorMin = icRt.anchorMax = icRt.pivot = new Vector2(0.5f, 1f);
            icRt.anchoredPosition = new Vector2(0f, -6f);
            icRt.sizeDelta = new Vector2(78f, 78f);
        }

        var etGo = new GameObject("EmptyTitle", typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
        etGo.transform.SetParent(ert, false);
        _parchmentEmptyTitle = etGo.GetComponent<Text>();
        _parchmentEmptyTitle.font = font;
        _parchmentEmptyTitle.fontSize = 20;
        _parchmentEmptyTitle.fontStyle = FontStyle.Bold;
        _parchmentEmptyTitle.alignment = TextAnchor.MiddleCenter;
        _parchmentEmptyTitle.color = inkCrimson;
        _parchmentEmptyTitle.raycastTarget = false;
        GameLocalization.EnsureThaiVerticalSafe(_parchmentEmptyTitle);
        var etRt = _parchmentEmptyTitle.rectTransform;
        etRt.anchorMin = etRt.anchorMax = etRt.pivot = new Vector2(0.5f, 1f);
        etRt.anchoredPosition = new Vector2(0f, -94f);
        etRt.sizeDelta = new Vector2(460f, 34f);

        var esGo = new GameObject("EmptySub", typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
        esGo.transform.SetParent(ert, false);
        _parchmentEmptySub = esGo.GetComponent<Text>();
        _parchmentEmptySub.font = font;
        _parchmentEmptySub.fontSize = 14;
        _parchmentEmptySub.fontStyle = FontStyle.Italic;
        _parchmentEmptySub.alignment = TextAnchor.UpperCenter;
        _parchmentEmptySub.color = inkMuted;
        _parchmentEmptySub.horizontalOverflow = HorizontalWrapMode.Wrap;
        _parchmentEmptySub.lineSpacing = 1.25f;
        _parchmentEmptySub.raycastTarget = false;
        GameLocalization.EnsureThaiVerticalSafe(_parchmentEmptySub);
        var esRt = _parchmentEmptySub.rectTransform;
        esRt.anchorMin = esRt.anchorMax = esRt.pivot = new Vector2(0.5f, 1f);
        esRt.anchoredPosition = new Vector2(0f, -134f);
        esRt.sizeDelta = new Vector2(440f, 76f);
    }

    private static void CreateFilterPill(
        Transform parent, string name, float x, float y, float w, Font font,
        out Button btn, out Image bg, out Text label, System.Action onClick)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Button));
        go.transform.SetParent(parent, false);
        var rt = (RectTransform)go.transform;
        rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0f, 1f);
        rt.anchoredPosition = new Vector2(x, y);
        rt.sizeDelta = new Vector2(w, 28f);

        bg = go.GetComponent<Image>();
        bg.color = new Color(0.76f, 0.67f, 0.52f, 0.62f);
        btn = go.GetComponent<Button>();
        btn.targetGraphic = bg;
        if (onClick != null) btn.onClick.AddListener(() => onClick());

        var lblGo = new GameObject("Lbl", typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
        lblGo.transform.SetParent(rt, false);
        label = lblGo.GetComponent<Text>();
        label.font = font;
        label.fontSize = 12;
        label.fontStyle = FontStyle.Bold;
        label.alignment = TextAnchor.MiddleCenter;
        label.resizeTextForBestFit = true;
        label.resizeTextMinSize = 9;
        label.resizeTextMaxSize = 12;
        label.raycastTarget = false;
        GameLocalization.EnsureThaiVerticalSafe(label);
        var lrt = label.rectTransform;
        lrt.anchorMin = Vector2.zero;
        lrt.anchorMax = Vector2.one;
        lrt.offsetMin = new Vector2(6f, 2f);
        lrt.offsetMax = new Vector2(-6f, -2f);
    }

    private async System.Threading.Tasks.Task EnsureSessionLobbyConnectedAsync()
    {
        try
        {
            var net = LobbyNetwork.Instance;
            if (net == null) return;
            await net.ConnectToPhotonAsync();
            if (this != null && isActiveAndEnabled)
                RefreshRoomList(net.CachedSessions);
        }
        catch (System.Exception ex)
        {
            Debug.LogWarning($"[CreateRoomPanelUI] Auto-connect to SessionLobby failed: {ex.Message}");
        }
    }

    private async void OnClickRefreshRooms()
    {
        if (_isRequesting) return;
        try
        {
            GameAudioManager.Play(GameSfxCue.UiClick);
            var net = LobbyNetwork.Instance;
            if (net == null) return;
            _isRequesting = true;
            SetInteractable(false);
            await net.ForceRefreshSessionListAsync();
            if (this == null) return;
            RefreshRoomList(net.CachedSessions);
        }
        catch (System.Exception ex)
        {
            Debug.LogWarning($"[CreateRoomPanelUI] RefreshRooms failed: {ex.Message}");
        }
        finally
        {
            _isRequesting = false;
            if (this != null) SetInteractable(true);
        }
    }

    /// <summary>เปิด/ปิด ช่องกรอกรหัสผ่านตามสถานะของ Toggle Private</summary>
    void OnPrivateToggleChanged(bool isPrivate)
    {
        if (warningText) warningText.text = "";

        if (passwordInput != null)
        {
            passwordInput.gameObject.SetActive(isPrivate);
            if (!isPrivate) passwordInput.text = "";
            else if (!_alignedPasswordInput)
            {
                _alignedPasswordInput = true;
                if (roomNameInput != null)
                {
                    var nrt = roomNameInput.GetComponent<RectTransform>();
                    if (nrt != null && nrt.sizeDelta.y > 58f)
                        nrt.sizeDelta = new Vector2(nrt.sizeDelta.x, 56f);
                }
                var prt = passwordInput.GetComponent<RectTransform>();
                if (prt != null)
                    prt.anchoredPosition += new Vector2(0f, -54f);
            }
        }
    }

    public async void OnClickCreateRoom()
    {
        if (_isRequesting) return;

        var net = LobbyNetwork.Instance != null ? LobbyNetwork.Instance : FindAnyObjectByType<LobbyNetwork>();
        if (net == null)
        {
            Debug.LogError("[CreateRoomPanelUI] LobbyNetwork not found in scene — cannot create room.");
            return;
        }

        bool isPrivate = privateToggle != null && privateToggle.isOn;
        string password = passwordInput != null ? passwordInput.text.Trim() : "";

        if (isPrivate && string.IsNullOrEmpty(password))
        {
            if (warningText)
            {
                GameLocalization.EnsureTmpThaiSupport(warningText);
                warningText.text = GameLocalization.T(
                    "Please enter a password for private room.",
                    "กรุณากรอกรหัสผ่านสำหรับห้องส่วนตัว");
            }
            if (passwordInput) passwordInput.ActivateInputField();
            return;
        }

        if (warningText) warningText.text = "";

        _isRequesting = true;
        SetInteractable(false);
        GrimoireLoadingScreenUI.Show(
            GameLocalization.T("FORGING PARTY REALM", "กำลังสร้างห้องปาร์ตี้"),
            GameLocalization.T("Connecting to Photon Fusion server...", "กำลังเชื่อมต่อเซิร์ฟเวอร์ Photon Fusion..."),
            autoHideOnSceneLoad: false, maxTimeoutSec: 12f);

        bool ok = false;
        try
        {
            string customName = roomNameInput ? roomNameInput.text : null;
            ok = await net.CreateRoomAsync(customName, isPrivate, password, _selectedMaxPlayers);
        }
        catch (System.Exception ex)
        {
            Debug.LogError($"[CreateRoomPanelUI] CreateRoomAsync threw: {ex.Message}");
            if (warningText)
            {
                GameLocalization.EnsureTmpThaiSupport(warningText);
                warningText.text = GameLocalization.T(
                    "Connection failed while creating room. Please try again.",
                    "เชื่อมต่อไม่สำเร็จระหว่างสร้างห้อง กรุณาลองใหม่อีกครั้ง");
            }
        }
        finally
        {
            _isRequesting = false;
            GrimoireLoadingScreenUI.Hide(0.20f);
            if (!ok && this != null)
                SetInteractable(true);
        }

        if (!ok || this == null) return;

        if (Gui != null) Gui.OpenLobbyPanel();
    }

    void OnClickJoinRoom(string sessionName)
    {
        if (_isRequesting || LobbyNetwork.Instance == null) return;

        if (_sessionLookup.TryGetValue(sessionName, out var session))
        {
            bool isPrivate = GetIsPrivate(session);
            if (isPrivate)
            {
                string displayName = GetDisplayName(session);
                string expectedSecret = GetPasswordSecret(session, out bool isHashed);

                if (passwordPopup != null)
                {
                    passwordPopup.Open(displayName, expectedSecret, isHashed, (typedPassword) =>
                    {
                        _ = ExecuteJoinRoomAsync(sessionName, isPrivate: true, password: typedPassword);
                    }, sessionId: sessionName);
                    return;
                }
                else
                {
                    Debug.LogError("[CreateRoomPanelUI] ห้องนี้เป็น Private แต่ยังไม่ได้สร้าง PasswordPopupUI ใน Scene!");
                    return;
                }
            }
        }

        _ = ExecuteJoinRoomAsync(sessionName, isPrivate: false, password: "");
    }

    async System.Threading.Tasks.Task ExecuteJoinRoomAsync(string sessionName, bool isPrivate = false, string password = "")
    {
        if (_isRequesting || LobbyNetwork.Instance == null) return;

        _isRequesting = true;
        SetInteractable(false);
        GrimoireLoadingScreenUI.Show(
            GameLocalization.T("JOINING PARTY REALM", "กำลังเข้าร่วมห้องปาร์ตี้"),
            GameLocalization.T("Synchronizing party roster...", "กำลังเชื่อมต่อข้อมูลห้องและสมาชิกปาร์ตี้..."),
            autoHideOnSceneLoad: true, maxTimeoutSec: 15f);

        bool ok = await LobbyNetwork.Instance.JoinRoomAsync(sessionName, isPrivate, password);

        _isRequesting = false;
        if (!ok)
        {
            GrimoireLoadingScreenUI.Hide(0.20f);
            SetInteractable(true);
            return;
        }

        if (LobbyNetwork.Instance.CurrentState == LobbyNetwork.State.InLobby)
        {
            GrimoireLoadingScreenUI.Hide(0.20f);
            if (Gui != null) Gui.OpenLobbyPanel();
        }
    }

    void OnClickBack()
    {
        if (_isRequesting) return;
        if (Gui != null) Gui.BackToMenuPanel();
    }

    void RefreshRoomList(IReadOnlyList<SessionInfo> sessions)
    {
        _lastSessions = sessions;
        foreach (var item in _spawnedItems)
        {
            if (item != null) Destroy(item.gameObject);
        }
        _spawnedItems.Clear();
        _sessionLookup.Clear();

        int totalValidRooms = 0;
        int activeRoomCount = 0;
        string filter = _searchQuery;
        bool hasFilter = !string.IsNullOrWhiteSpace(filter);

        if (sessions != null && roomListContainer != null && roomItemPrefab != null)
        {
            foreach (var session in sessions)
            {
                if (!session.IsValid || !session.IsVisible) continue;
                totalValidRooms++;

                string displayName = GetDisplayName(session);
                if (hasFilter &&
                    displayName.IndexOf(filter, System.StringComparison.OrdinalIgnoreCase) < 0 &&
                    session.Name.IndexOf(filter, System.StringComparison.OrdinalIgnoreCase) < 0)
                {
                    continue;
                }

                _sessionLookup[session.Name] = session;
                bool isPrivate = GetIsPrivate(session);
                bool isInGame = GetIsInGame(session);
                int effectiveMax = session.MaxPlayers > 0 ? session.MaxPlayers : LobbyNetwork.MaxPlayers;
                bool isFullOrClosed = session.PlayerCount >= effectiveMax || !session.IsOpen;

                if (_filterHideFull && isFullOrClosed) continue;
                if (_filterPublicOnly && isPrivate) continue;

                var row = Instantiate(roomItemPrefab, roomListContainer);
                row.Setup(
                    session.Name,
                    displayName,
                    session.PlayerCount,
                    session.MaxPlayers,
                    session.IsOpen,
                    isPrivate,
                    OnClickJoinRoom,
                    isInGame
                );
                _spawnedItems.Add(row);
                activeRoomCount++;
            }
        }

        _lastTotalRoomCount = totalValidRooms;
        _lastShownRoomCount = activeRoomCount;
        RefreshRoomCountBadge();

        bool hasRooms = activeRoomCount > 0;
        if (emptyListPlaceholder) emptyListPlaceholder.SetActive(false);
        if (_parchmentEmptyState != null)
        {
            _parchmentEmptyState.SetActive(!hasRooms);
            if (!hasRooms) RefreshEmptyStateText();
        }

        if (blankSlotRows != null)
        {
            for (int i = 0; i < blankSlotRows.Length; i++)
            {
                if (blankSlotRows[i] != null)
                    blankSlotRows[i].SetActive(i >= activeRoomCount);
            }
        }
    }

    string GetDisplayName(SessionInfo session)
    {
        if (session.Properties != null &&
            session.Properties.TryGetValue("roomName", out var roomProp) &&
            roomProp.IsString)
        {
            return (string)roomProp;
        }
        return session.Name;
    }

    bool GetIsInGame(SessionInfo session)
    {
        if (session.Properties != null &&
            session.Properties.TryGetValue("inGame", out var inGameProp) &&
            inGameProp.IsInt)
        {
            return (int)inGameProp == 1;
        }
        return false;
    }

    bool GetIsPrivate(SessionInfo session)
    {
        if (session.Properties != null &&
            session.Properties.TryGetValue("isPrivate", out var privProp) &&
            privProp.IsInt)
        {
            return (int)privProp == 1;
        }
        return false;
    }

    string GetPasswordSecret(SessionInfo session, out bool isHashed)
    {
        isHashed = false;
        if (session.Properties != null)
        {
            if (session.Properties.TryGetValue("passwordHash", out var hashProp) && hashProp.IsString)
            {
                string h = (string)hashProp;
                if (!string.IsNullOrEmpty(h))
                {
                    isHashed = true;
                    return h;
                }
            }
            if (session.Properties.TryGetValue("password", out var passProp) && passProp.IsString)
            {
                return (string)passProp;
            }
        }
        return "";
    }

    void SetInteractable(bool value)
    {
        if (createRoomButton) createRoomButton.interactable = value;
        if (backButton) backButton.interactable = value;
        if (roomNameInput) roomNameInput.interactable = value;
        if (privateToggle) privateToggle.interactable = value;
        if (passwordInput) passwordInput.interactable = value;
        if (_searchInput) _searchInput.interactable = value;
        for (int i = 0; i < _maxPlayerButtons.Length; i++)
        {
            if (_maxPlayerButtons[i] != null) _maxPlayerButtons[i].interactable = value;
        }
    }

    /// <summary>สร้างแถบเลือกจำนวนผู้เล่นสูงสุด [4] [5] [6] [7] [8] บนหน้ากระดาษฝั่งขวาของสมุดสร้างห้อง</summary>
    private void EnsureMaxPlayersSelector()
    {
        if (_maxPlayersSelectorRoot != null) return;

        Font font = UITheme.GetFont();
        Color inkDark = new Color(0.18f, 0.11f, 0.06f, 1f);
        Color inkMuted = new Color(0.36f, 0.25f, 0.16f, 0.92f);

        var rootGo = new GameObject("GrimoireMaxPlayersSelector", typeof(RectTransform));
        rootGo.transform.SetParent(transform, false);
        _maxPlayersSelectorRoot = rootGo;
        var rrt = (RectTransform)rootGo.transform;
        // วางบนหน้าขวา ใต้ช่อง Private Realm และเหนือปุ่ม CREATE ROOM อย่างเป็นระเบียบ ไม่ทับซ้อนกัน
        rrt.anchorMin = new Vector2(0.565f, 0.215f);
        rrt.anchorMax = new Vector2(0.875f, 0.308f);
        rrt.offsetMin = Vector2.zero;
        rrt.offsetMax = Vector2.zero;

        // ขยับปุ่ม CREATE ROOM ลงมาเล็กน้อยสู่พื้นที่ว่างด้านล่างหน้ากระดาษ เพื่อไม่ให้บังแถบคำอธิบายของ Max Players
        if (!_shiftedCreateBtnForSelector && createRoomButton != null)
        {
            var crt = createRoomButton.GetComponent<RectTransform>();
            if (crt != null)
            {
                crt.anchoredPosition += new Vector2(0f, -68f);
                _shiftedCreateBtnForSelector = true;
            }
        }

        var titleGo = new GameObject("Title", typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
        titleGo.transform.SetParent(rrt, false);
        _maxPlayersTitleText = titleGo.GetComponent<Text>();
        _maxPlayersTitleText.font = font;
        _maxPlayersTitleText.fontSize = 13;
        _maxPlayersTitleText.fontStyle = FontStyle.Bold;
        _maxPlayersTitleText.alignment = TextAnchor.MiddleLeft;
        _maxPlayersTitleText.color = inkDark;
        _maxPlayersTitleText.raycastTarget = false;
        GameLocalization.EnsureThaiVerticalSafe(_maxPlayersTitleText);
        var trt = _maxPlayersTitleText.rectTransform;
        trt.anchorMin = new Vector2(0f, 0.74f);
        trt.anchorMax = new Vector2(1f, 1f);
        trt.offsetMin = new Vector2(2f, 0f);
        trt.offsetMax = new Vector2(-2f, 0f);

        // แถวปุ่ม 5 ปุ่ม: [ 4 ] [ 5 ] [ 6 ] [ 7 ] [ 8 ]
        var rowGo = new GameObject("BtnRow", typeof(RectTransform));
        rowGo.transform.SetParent(rrt, false);
        var rowRt = (RectTransform)rowGo.transform;
        rowRt.anchorMin = new Vector2(0f, 0.28f);
        rowRt.anchorMax = new Vector2(1f, 0.71f);
        rowRt.offsetMin = new Vector2(0f, 0f);
        rowRt.offsetMax = new Vector2(0f, 0f);

        Sprite insetSp = GrimoireTheme.GetParchmentInsetSprite();
        const int count = 5;
        const float gapFrac = 0.022f;
        float slotW = (1f - gapFrac * (count - 1)) / count;

        for (int i = 0; i < count; i++)
        {
            int cap = LobbyNetwork.MinRoomPlayers + i;
            var btnGo = new GameObject($"MaxP_{cap}", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Button));
            btnGo.transform.SetParent(rowRt, false);
            var brt = (RectTransform)btnGo.transform;
            float xMin = i * (slotW + gapFrac);
            brt.anchorMin = new Vector2(xMin, 0f);
            brt.anchorMax = new Vector2(xMin + slotW, 1f);
            brt.offsetMin = Vector2.zero;
            brt.offsetMax = Vector2.zero;

            var bg = btnGo.GetComponent<Image>();
            if (insetSp != null) GrimoireTheme.ApplySliced(bg, insetSp, Color.white);
            var btn = btnGo.GetComponent<Button>();
            btn.targetGraphic = bg;
            LobbyGrimoireStyler.AttachHoverSound(btn);
            btn.onClick.AddListener(() =>
            {
                _selectedMaxPlayers = cap;
                GameAudioManager.Play(GameSfxCue.UiClick);
                RefreshMaxPlayersSelectorVisual();
            });

            var lblGo = new GameObject("Lbl", typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
            lblGo.transform.SetParent(brt, false);
            var lbl = lblGo.GetComponent<Text>();
            lbl.font = font;
            lbl.fontSize = 15;
            lbl.fontStyle = FontStyle.Bold;
            lbl.alignment = TextAnchor.MiddleCenter;
            lbl.text = $"{cap}P";
            lbl.raycastTarget = false;
            var lrt = lbl.rectTransform;
            lrt.anchorMin = Vector2.zero;
            lrt.anchorMax = Vector2.one;
            lrt.offsetMin = Vector2.zero;
            lrt.offsetMax = Vector2.zero;

            _maxPlayerButtons[i] = btn;
            _maxPlayerBgs[i] = bg;
            _maxPlayerLabels[i] = lbl;
        }

        var hintGo = new GameObject("Hint", typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
        hintGo.transform.SetParent(rrt, false);
        _maxPlayersHintText = hintGo.GetComponent<Text>();
        _maxPlayersHintText.font = font;
        _maxPlayersHintText.fontSize = 11;
        _maxPlayersHintText.fontStyle = FontStyle.Italic;
        _maxPlayersHintText.alignment = TextAnchor.MiddleLeft;
        _maxPlayersHintText.color = inkMuted;
        _maxPlayersHintText.resizeTextForBestFit = true;
        _maxPlayersHintText.resizeTextMinSize = 9;
        _maxPlayersHintText.resizeTextMaxSize = 11;
        _maxPlayersHintText.raycastTarget = false;
        GameLocalization.EnsureThaiVerticalSafe(_maxPlayersHintText);
        var hrt = _maxPlayersHintText.rectTransform;
        hrt.anchorMin = new Vector2(0f, 0f);
        hrt.anchorMax = new Vector2(1f, 0.26f);
        hrt.offsetMin = new Vector2(4f, 0f);
        hrt.offsetMax = new Vector2(-4f, 0f);

        RefreshMaxPlayersSelectorVisual();
    }

    private void RefreshMaxPlayersSelectorVisual()
    {
        if (_maxPlayersTitleText != null)
        {
            _maxPlayersTitleText.text = GameLocalization.Tf(
                "MAX PLAYERS: {0}",
                "จำนวนผู้เล่นสูงสุด: {0} คน",
                _selectedMaxPlayers);
        }

        Color activeBg = new Color(0.28f, 0.19f, 0.09f, 0.96f);
        Color idleBg = new Color(0.82f, 0.74f, 0.60f, 0.78f);
        Color activeTxt = new Color(1.00f, 0.86f, 0.44f, 1f);
        Color idleTxt = new Color(0.22f, 0.15f, 0.08f, 0.94f);

        for (int i = 0; i < _maxPlayerBgs.Length; i++)
        {
            int cap = LobbyNetwork.MinRoomPlayers + i;
            bool sel = cap == _selectedMaxPlayers;
            if (_maxPlayerBgs[i] != null) _maxPlayerBgs[i].color = sel ? activeBg : idleBg;
            if (_maxPlayerLabels[i] != null)
            {
                _maxPlayerLabels[i].color = sel ? activeTxt : idleTxt;
                _maxPlayerLabels[i].text = sel ? $"★ {cap}" : $"{cap}";
            }
        }

        if (_maxPlayersHintText != null)
        {
            _maxPlayersHintText.text = _selectedMaxPlayers <= 4
                ? GameLocalization.T(
                    "4P Standard Co-op — balanced party & smooth performance",
                    "4 คน: ปาร์ตี้มาตรฐาน ลื่นไหลและสมดุล")
                : GameLocalization.Tf(
                    "{0}P Large Raid — Boss scaling & Ally VFX auto-optimized",
                    "{0} คน: ห้องใหญ่ (ปรับสมดุลบอสและลดเอฟเฟกต์เพื่อนอัตโนมัติ)",
                    _selectedMaxPlayers);
        }
    }
}
