using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

/// <summary>
/// หน้าจอเลือกโปรไฟล์และตัวละคร 3D แบบเต็มจอสไตล์ AAA Dark Fantasy (Pre-Spawn Character Showcase):
///   - พื้นหลังบรอนซ์เข้มเรืองแสงทับลายหนัง (Grimoire_BgLeatherTile) + วงแหวนเวท 3 ชั้นหมุนสวนทาง
///     (Procedural Runic Astrolabe + Grimoire_RadialWheel + Grimoire_CompassRose) + ละอองทองลอยช้าๆ
///   - ฝั่งซ้าย: แถบปุ่มกรองแนวตั้งกดได้จริง + กริดภาพ Portrait 3D พื้นใสกรอบทองคมกริบไร้ส่วนล้น + ช่องตั้งชื่อโปรไฟล์
///   - ตรงกลาง: โมเดล 3D สด (Aurelia / Elara) เต็มตัวไร้กรอบ หมุนดูได้ 360° พร้อมปุ่มลูกศรหมุนซ้าย-ขวา
///   - ฝั่งขวา: การ์ดข้อมูลตัวละครวาดมือ (Grimoire_TooltipDark) พร้อมตราคลาส Grimoire_AvatarRing แบบมาสก์กลมเป๊ะ,
///     หลอด Level/EXP ในกรอบ Grimoire_CastBarFrame, ตารางค่าพลังพร้อมไอคอนวาดมือ, เส้นคั่น Grimoire_DividerGold กึ่งกลางเป๊ะ,
///     เหรียญค่าสถานะทรงกลมแท้ (STR / VIT / END / AGI) และช่องสกิล 3 ช่องพร้อมป้ายคีย์ PASSIVE / Q / X ชัดเจนไม่โดนขอบทับ
///   - รองรับ 3 โปรไฟล์แยกเซฟอิสระ 100% (1 โปรไฟล์ = ล็อกฮีโร่ 1 ตัวถาวร) และสลับภาษา ไทย/อังกฤษ ได้ทันทีบนหน้านี้
/// </summary>
[DisallowMultipleComponent]
public sealed class CharacterSelectPopupUI : MonoBehaviour
{
    public static CharacterSelectPopupUI Instance { get; private set; }

    [Serializable]
    public struct ProfileSlotWidgets
    {
        public GameObject cardRoot;
        public Image cardBorderImage;
        public Image accentBarImage;
        public RawImage portraitImage;
        public TMP_Text slotHeaderText;
        public TMP_Text profileNameText;
        public TMP_Text characterClassText;
        public TMP_Text statsText;
        public TMP_Text badgeText;
        public Button primaryButton;
        public TMP_Text primaryButtonLabel;
        public Button deleteButton;
        public TMP_Text deleteButtonLabel;
    }

    [Serializable]
    public struct CharacterCardWidgets
    {
        public CharacterIdentityId characterId;
        public Button selectButton;
        public Image cardBorderImage;
        public Image accentBarImage;
        public TMP_Text nameText;
        public TMP_Text roleText;
        public TMP_Text descriptionText;
        public TMP_Text badgeText;
    }

    [Header("Editable Unity Canvas References (Preserved for Prefab Compatibility)")]
    [SerializeField] private GameObject popupRoot;
    [SerializeField] private TMP_Text mainTitleText;
    [SerializeField] private TMP_Text mainSubtitleText;
    [SerializeField] private TMP_Text ruleNoticeText;
    [SerializeField] private TMP_Text statusErrorText;

    [Header("View A: Profile Slots (Legacy Prefab Refs)")]
    [SerializeField] private GameObject profileListView;
    [SerializeField] private ProfileSlotWidgets[] slotWidgets = new ProfileSlotWidgets[CharacterProfileManager.MaxProfileSlots];

    [Header("View B: Create New Profile + Live 3D Model Preview")]
    [SerializeField] private GameObject createProfileView;
    [SerializeField] private TMP_Text createHeaderText;
    [SerializeField] private TMP_InputField profileNameInput;
    [SerializeField] private RawImage livePreviewImage;
    [SerializeField] private TMP_Text previewHeroNameText;
    [SerializeField] private TMP_Text previewHintText;
    [SerializeField] private GameObject aureliaPreviewPrefab;
    [SerializeField] private GameObject elaraPreviewPrefab;
    [SerializeField] private CharacterCardWidgets[] characterCards = new CharacterCardWidgets[2];
    [SerializeField] private Button confirmCreateButton;
    [SerializeField] private TMP_Text confirmCreateLabel;
    [SerializeField] private Button backButton;
    [SerializeField] private TMP_Text backButtonLabel;

    public bool IsOpen => popupRoot != null && popupRoot.activeSelf;
    public bool IsInCreateView => _inCreateMode;
    public bool HasActivePreviewStudio => _previewStudio != null && _previewStudio.LiveTexture != null;
    public GameObject AureliaPreviewPrefab => aureliaPreviewPrefab;
    public GameObject ElaraPreviewPrefab => elaraPreviewPrefab;

    private const string BlockerName = "CharacterSelectPopup";
    private const int FloatingMoteCount = 14;

    // พาเล็ตสีสไตล์ Dark Fantasy Bronze & Antique Gold
    private static readonly Color GoldBright = new Color(0.98f, 0.85f, 0.46f, 1f);
    private static readonly Color GoldAntique = new Color(0.78f, 0.64f, 0.36f, 1f);
    private static readonly Color IvoryText = new Color(0.96f, 0.94f, 0.89f, 1f);
    private static readonly Color MutedGoldText = new Color(0.78f, 0.72f, 0.58f, 0.94f);
    private static readonly Color CardBgDark = new Color(0.068f, 0.055f, 0.045f, 0.92f);
    private static readonly Color CardPaintedTint = new Color(0.84f, 0.78f, 0.70f, 0.96f);
    private static readonly Color SlotBgDark = new Color(0.085f, 0.072f, 0.060f, 0.94f);

    private struct GridTileUI
    {
        public GameObject root;
        public Button button;
        public Image outerGlow;
        public Image backingImg;
        public Image portraitBackdrop;
        public Image frameOverlayImg;
        public RawImage portraitRaw;
        public Image silhouetteIcon;
        public Image silhouetteScrim;
        public GameObject levelFooter;
        public Text levelCaptionText;
        public Text levelNumberText;
        public GameObject topTagBg;
        public Text topBadgeText;
        public Text centerEmptyText;
    }

    private struct SkillTileUI
    {
        public GameObject root;
        public Image backingImg;
        public Image frameOverlayImg;
        public Image iconImg;
        public Image keyPillBg;
        public Outline keyPillOutline;
        public Text keyText;
    }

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

    private struct AvatarTileUI
    {
        public GameObject root;
        public Button button;
        public Image outerGlow;
        public Image backingImg;
        public Image portraitImg;
        public Image frameOverlayImg;
        public Text indexBadgeText;
        public Text heroNameText;
    }

    private static readonly string[] AvatarTitlesTh =
    {
        "อัศวินเหล็ก",
        "เรนเจอร์เอลฟ์",
        "จอมเวทสูงสุด",
        "โจรเงา",
        "พาลาดินทองคำ",
        "แม่มดเหมันต์",
        "วีรสตรีโล่เหล็ก",
        "เบอร์เซิร์กเกอร์คนแคระ",
        "จักรพรรดินีรัตติกาล",
        "ขุนศึกนรก"
    };

    private CharacterPreviewStudio _previewStudio;
    private Font _font;

    // สถานะการเลือกปัจจุบัน
    private bool _lobbyEditMode;
    private Action _onLobbyEditClosed;
    private Button _lobbyBackBtn;
    private Text _lobbyBackLabel;
    private bool _inCreateMode;
    private bool _inAccountProfileEditMode;
    private int _selectedProfileSlot;
    private int _pendingCreateSlot = -1;
    private CharacterIdentityId _selectedNewCharacter = CharacterIdentityId.Aurelia;
    private bool _hasManualHeroPreview;
    private CharacterIdentityId _manualHeroPreview = CharacterIdentityId.Aurelia;
    private int _pendingDeleteConfirmSlot = -1;
    private float _deleteConfirmExpireTime = -1f;

    // สถานะแท็บ Customize Face (แต่งหน้าตา ทรงผม ตา คิ้ว จมูก หนวด หู แบบ 3D สด!)
    private bool _inFaceCustomizeMode;
    private ModularFaceConfig _editingFace;
    private bool _hasEditingFace;
    private bool _faceZoomActive = true;
    private bool _facePreviewArmor;
    private string _faceStatusMsg = string.Empty;

    // สถานะแท็บ Edit Profile (แก้ไขชื่อโปรไฟล์บัญชี + เลือกรูป Avatar 0..9)
    private int _editAvatarIndex;
    private bool _isSavingAccountProfile;
    private string _accountProfileStatusMsg = string.Empty;
    private Color _accountProfileStatusColor = MutedGoldText;
    private bool _hasExplicitAccountStatus;

    // องค์ประกอบ Showcase UI แบบเต็มจอ
    private GameObject _showcaseRoot;
    private RectTransform _astrolabeRect;
    private RectTransform _radialWheelRect;
    private RectTransform _compassRoseRect;
    private GameObject _heroStageFloorGlow;
    private RawImage _center3DRawImage;
    private GameObject _centerRotateControls;
    private GameObject _leftRosterColumn;
    private GameObject _rightCharacterCard;
    private GameObject _faceCustomizerCard;
    private Text _faceHeaderText;
    private Text _faceSubHeaderText;
    private Text _faceZoomBtnLabel;
    private Text _faceArmorToggleLabel;
    private Text _faceStatusText;
    private readonly Text[] _faceStyleLabels = new Text[6];
    private readonly Image[,] _faceColorSwatches = new Image[6, 5];
    private readonly Image[] _skinToneSwatches = new Image[6];
    private Text _dragHintText;
    private readonly FloatingMote[] _motes = new FloatingMote[FloatingMoteCount];

    // Top Header
    private Text _tabProfilesText;
    private GameObject _tabProfilesDecor;
    private Text _tabCreateText;
    private GameObject _tabCreateDecor;
    private Text _tabCustomizeFaceText;
    private GameObject _tabCustomizeFaceDecor;
    private Text _tabEditProfileText;
    private GameObject _tabEditProfileDecor;
    private Text _langToggleLabel;

    // View C: Edit Account Profile (Tall Portrait Grid + Heroic Showcase)
    private GameObject _accountProfileViewRoot;
    private Text _editGridHeaderText;
    private readonly AvatarTileUI[] _avatarTiles = new AvatarTileUI[LobbyNetwork.AvatarCount];
    private Text _editNameHeaderText;
    private Text _editNameCounterText;
    private InputField _editAccountNameInput;
    private Text _editAccountNamePlaceholder;
    private Text _editAccountStatusText;
    private Image _showcaseBannerGlow;
    private Image _showcasePortraitImg;
    private Image _showcasePortraitFrame;
    private Text _showcaseDisplayNameText;
    private Text _showcaseArchetypeText;
    private Text _showcaseExpLabelText;
    private Image _showcaseExpFill;
    private Text _showcaseExpNumbersText;
    private Text _showcaseMetaLineText;

    // Left Column (Clickable Sidebar Rail + Grid 3x2 + Name Input)
    private Text _leftSectionTitle;
    private readonly Image[] _sidebarSlotBgs = new Image[3];
    private readonly Image[] _sidebarIcons = new Image[3];
    private readonly GridTileUI[] _gridTiles = new GridTileUI[6];
    private GameObject _createNameBox;
    private Text _createNameHeaderText;
    private InputField _customNameInput;
    private Text _customNamePlaceholder;
    private Text _leftRuleText;
    private Text _leftErrorText;

    // Right Column (Ornate Character Sheet Card)
    private Image _crestIconImage;
    private Text _cardHeroNameText;
    private Text _cardLoreText;
    private Text _cardLevelLeftText;
    private Text _cardExpRightText;
    private Image _cardExpFill;
    private readonly Image[] _statIcons = new Image[6];
    private readonly Text[] _statKeys = new Text[6];
    private readonly Text[] _statValues = new Text[6];
    private Text _abilitiesHeaderText;
    private readonly Text[] _abilityLabels = new Text[4];
    private readonly Text[] _abilityValues = new Text[4];
    private Text _skillsHeaderText;
    private readonly SkillTileUI[] _skillTiles = new SkillTileUI[3];

    // Skill Hover Tooltip
    private GameObject _skillTooltipObj;
    private RectTransform _skillTooltipRect;
    private Text _skillTooltipTitle;
    private Text _skillTooltipBody;

    // Bottom Action Bar
    private Text _bottomHintText;
    private Button _primaryActionBtn;
    private Text _primaryActionLabel;
    private Button _secondaryActionBtn;
    private Text _secondaryActionLabel;

    // Procedural Textures (ทำความสะอาดใน OnDestroy เพื่อไม่ให้รั่วหน่วยความจำ)
    private readonly List<Texture2D> _generatedTextures = new List<Texture2D>();
    private readonly List<Sprite> _generatedSprites = new List<Sprite>();
    private Sprite _ringMedallionSprite;
    private Sprite _circleFillSprite;
    private Sprite _cleanGoldFrameSprite;
    private Sprite _bottomFadeSprite;
    private Sprite _topFadeSprite;
    private Sprite _astrolabeSprite;
    private Sprite _radialBackdropSprite;
    private Sprite _floorGlowSprite;
    private Sprite _verticalBannerSprite;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        Instance = null;
    }

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;
        _font = UITheme.GetFont();
        GameLocalization.LanguageChanged += OnLanguageChanged;
        if (popupRoot != null) popupRoot.SetActive(false);
    }

    private void OnDestroy()
    {
        GameLocalization.LanguageChanged -= OnLanguageChanged;
        DisposePreviewStudio();
        CleanupGeneratedAssets();
        GameplayInput.PopBlocker(BlockerName);
        if (Instance == this) Instance = null;
    }

    private void Update()
    {
        if (!IsOpen) return;

        float dt = Time.unscaledDeltaTime;
        float now = Time.unscaledTime;

        // คงเคอร์เซอร์เมาส์ให้คลิก/ลากหมุน 3D ได้เสมอ และกัน [Esc] ทะลุไปเปิด System Menu
        if (Cursor.lockState != CursorLockMode.None || !Cursor.visible)
        {
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }

        // หมุนวงแหวนเวท 3 ชั้นสวนทางกันด้านหลังฮีโร่อย่างนุ่มนวล และเลื่อนศูนย์กลางไปโอบรับกรอบโปรไฟล์ฝั่งขวาเมื่ออยู่ในแท็บ Edit Profile
        Vector2 targetWheelPos = _inAccountProfileEditMode ? new Vector2(460f, 52f) : new Vector2(-12f, -12f);
        float lerpT = 1f - Mathf.Exp(-7.5f * dt);
        if (_astrolabeRect != null)
        {
            _astrolabeRect.Rotate(0f, 0f, -2.0f * dt);
            _astrolabeRect.anchoredPosition = Vector2.Lerp(_astrolabeRect.anchoredPosition, targetWheelPos, lerpT);
        }
        if (_radialWheelRect != null)
        {
            _radialWheelRect.Rotate(0f, 0f, 3.2f * dt);
            _radialWheelRect.anchoredPosition = Vector2.Lerp(_radialWheelRect.anchoredPosition, targetWheelPos, lerpT);
        }
        if (_compassRoseRect != null)
        {
            _compassRoseRect.Rotate(0f, 0f, -1.4f * dt);
            _compassRoseRect.anchoredPosition = Vector2.Lerp(_compassRoseRect.anchoredPosition, targetWheelPos, lerpT);
        }

        // อัปเดตละอองทองลอยขึ้นช้าๆ ด้านหลังฮีโร่ (Zero-GC)
        for (int i = 0; i < _motes.Length; i++)
        {
            if (_motes[i].rect == null || _motes[i].img == null) continue;
            float y = _motes[i].y + _motes[i].speed * dt;
            if (y > 390f) y = -390f;
            _motes[i].y = y;

            float x = _motes[i].baseX + Mathf.Sin(now * 0.85f + _motes[i].phase) * _motes[i].swayAmp;
            _motes[i].rect.anchoredPosition = new Vector2(x, y);

            float norm = Mathf.InverseLerp(-390f, 390f, y);
            float fade = Mathf.Sin(norm * Mathf.PI);
            float shimmer = 0.72f + 0.28f * Mathf.Sin(now * 2.1f + _motes[i].phase * 1.7f);
            Color mc = _motes[i].img.color;
            mc.a = _motes[i].maxAlpha * fade * shimmer;
            _motes[i].img.color = mc;
        }

        // ชีพจรแสงทองเรืองอ่อนๆ รอบการ์ด Portrait ที่กำลังถูกเลือก (ทั้งหน้า Hero และหน้า Edit Profile)
        float glowAlpha = 0.34f + 0.16f * Mathf.Sin(now * 2.8f);
        for (int i = 0; i < _gridTiles.Length; i++)
        {
            var g = _gridTiles[i].outerGlow;
            if (g != null && g.gameObject.activeSelf)
            {
                Color c = g.color;
                c.a = glowAlpha;
                g.color = c;
            }
        }
        for (int i = 0; i < _avatarTiles.Length; i++)
        {
            var g = _avatarTiles[i].outerGlow;
            if (g != null && g.gameObject.activeSelf)
            {
                Color c = g.color;
                c.a = glowAlpha;
                g.color = c;
            }
        }

        if (Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame && !GrimoireConfirmModalUI.IsAnyOpen && !GameplayInput.WasEscapeConsumedThisFrame)
        {
            GameplayInput.MarkEscapeConsumed();
            if (_inAccountProfileEditMode)
            {
                if (!_isSavingAccountProfile)
                {
                    GameAudioManager.Play(GameSfxCue.UiClick);
                    SwitchToProfileMode();
                }
            }
            else if (_inCreateMode)
            {
                SwitchToProfileMode();
            }
            else if (_lobbyEditMode)
            {
                GameAudioManager.Play(GameSfxCue.UiClose);
                ClosePopup();
            }
        }

        if (_pendingDeleteConfirmSlot >= 0 && now > _deleteConfirmExpireTime)
        {
            _pendingDeleteConfirmSlot = -1;
            RefreshShowcase();
        }
    }

    private void OnLanguageChanged()
    {
        if (_showcaseRoot == null) return;
        RefreshLanguageToggleLabel();
        if (IsOpen) RefreshShowcase();
    }

    /// <summary>เปิดหน้าเลือกโปรไฟล์ 3D ก่อน Spawn (ปฏิเสธทันทีหากล็อกตัวละครเข้าโลกแล้ว)</summary>
    public bool OpenForPreSpawn()
    {
        if (CharacterProfileManager.IsLockedInWorld || CharacterProfileManager.HasSelectedProfileForSession)
            return false;

        if (popupRoot == null) return false;

        _lobbyEditMode = false;
        _onLobbyEditClosed = null;

        EnsureShowcaseBuilt();
        if (_lobbyBackBtn != null) _lobbyBackBtn.gameObject.SetActive(false);

        GameplayInput.PushBlocker(BlockerName);
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;

        popupRoot.SetActive(true);
        EnsurePreviewStudioReady();
        SetErrorText("");
        _pendingDeleteConfirmSlot = -1;
        _hasManualHeroPreview = false;
        _inAccountProfileEditMode = false;

        // เลือกช่องที่เคยเล่นล่าสุดหรือช่องที่มีโปรไฟล์แล้วเป็นค่าเริ่มต้น (ถ้าว่างหมดให้เลือกช่อง 0)
        var manifest = CharacterProfileManager.LoadOrCreateManifest();
        int initialSlot = manifest.lastSelectedSlot;
        if (initialSlot < 0 || initialSlot >= CharacterProfileManager.MaxProfileSlots || !manifest.slots[initialSlot].isCreated)
        {
            initialSlot = 0;
            for (int i = 0; i < CharacterProfileManager.MaxProfileSlots; i++)
            {
                if (manifest.slots[i].isCreated) { initialSlot = i; break; }
            }
        }
        _selectedProfileSlot = initialSlot;

        SwitchToProfileMode();
        return true;
    }

    /// <summary>เปิดหน้าเลือกตัวละคร 3D + แก้ไขโปรไฟล์จากปุ่มในฉาก Lobby</summary>
    public bool OpenForLobbyEdit(Action onClosed = null, bool startInAccountProfileTab = false)
    {
        if (popupRoot == null) return false;

        _lobbyEditMode = true;
        _onLobbyEditClosed = onClosed;

        EnsureShowcaseBuilt();
        if (_lobbyBackBtn != null) _lobbyBackBtn.gameObject.SetActive(true);

        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;

        popupRoot.SetActive(true);
        EnsurePreviewStudioReady();
        SetErrorText("");
        _pendingDeleteConfirmSlot = -1;
        _hasManualHeroPreview = false;

        var manifest = CharacterProfileManager.LoadOrCreateManifest();
        int initialSlot = CharacterProfileManager.PendingLobbyProfileSlot >= 0
            ? CharacterProfileManager.PendingLobbyProfileSlot
            : manifest.lastSelectedSlot;

        if (initialSlot < 0 || initialSlot >= CharacterProfileManager.MaxProfileSlots || !manifest.slots[initialSlot].isCreated)
        {
            initialSlot = 0;
            for (int i = 0; i < CharacterProfileManager.MaxProfileSlots; i++)
            {
                if (manifest.slots[i].isCreated) { initialSlot = i; break; }
            }
        }
        _selectedProfileSlot = initialSlot;

        if (startInAccountProfileTab)
            SwitchToAccountProfileMode();
        else
            SwitchToProfileMode();
        return true;
    }

    public void ClosePopup()
    {
        if (_isSavingAccountProfile) return;
        HideSkillTooltip();
        _inAccountProfileEditMode = false;
        if (popupRoot != null) popupRoot.SetActive(false);
        DisposePreviewStudio();
        GameplayInput.PopBlocker(BlockerName);

        var cb = _onLobbyEditClosed;
        _onLobbyEditClosed = null;
        _lobbyEditMode = false;
        cb?.Invoke();
    }

    private void SyncSelectedProfileToLobbyCard(int slotIndex)
    {
        var summary = CharacterProfileManager.GetSlotSummary(slotIndex);
        if (!summary.IsCreated) return;

        var api = GoogleAPI.instance;
        bool hasAccountName = api != null && !string.IsNullOrWhiteSpace(api.username);

        // รักษาชื่อบัญชีและรูปโปรไฟล์ (0..9) ที่ผู้เล่นตั้งไว้ในแท็บ Edit Profile ไว้เสมอ ไม่ไปเขียนทับด้วยค่าเริ่มต้น!
        int avatarIdx = api != null
            ? Mathf.Clamp(api.avatarId, 0, LobbyNetwork.AvatarCount - 1)
            : (summary.CharacterId == CharacterIdentityId.Elara ? 1 : 0);

        string displayName = hasAccountName
            ? api.username
            : (!string.IsNullOrWhiteSpace(summary.ProfileName)
                ? summary.ProfileName
                : CharacterRosterCatalog.Get(summary.CharacterId).DisplayName);

        displayName = GoogleAPI.ClampName(displayName);

        if (api != null && !hasAccountName)
        {
            api.username = displayName;
            api.avatarId = avatarIdx;
            _ = api.SaveProfileAsync();
        }

        if (LobbyPlayer.Local != null)
        {
            LobbyPlayer.Local.ApplyProfile(displayName, avatarIdx);
            LobbyPlayer.Local.SetHeroCharacter(summary.CharacterId);
            LobbyPlayer.Local.SyncActiveHeroFromProfileManager();
        }
    }

    public bool SelectAndEnterProfile(int slotIndex)
    {
        if (_lobbyEditMode)
        {
            var summary = CharacterProfileManager.GetSlotSummary(slotIndex);
            if (!summary.IsCreated)
            {
                SetErrorText(GameLocalization.T("Please create a hero in this slot first.", "กรุณาสร้างตัวละครในช่องนี้ก่อน"));
                return false;
            }
            CharacterProfileManager.SetPendingLobbyProfileSlot(slotIndex);
            CharacterProfileManager.TryConfirmProfileForSession(slotIndex, out _);
            SyncSelectedProfileToLobbyCard(slotIndex);
            GameAudioManager.Play(GameSfxCue.UiClick);
            ClosePopup();
            return true;
        }

        if (!CharacterProfileManager.TryConfirmProfileForSession(slotIndex, out string err))
        {
            SetErrorText(err);
            return false;
        }
        GameAudioManager.Play(GameSfxCue.UiClick);
        ClosePopup();
        return true;
    }

    public bool CreateAndEnterProfile(int slotIndex, CharacterIdentityId characterId, string customName = null)
    {
        uint faceToSave = _hasEditingFace
            ? _editingFace.Pack()
            : ModularFaceConfig.DefaultForClass(characterId == CharacterIdentityId.Elara).Pack();

        if (!CharacterProfileManager.TryCreateProfile(slotIndex, characterId, customName, out string createErr, packedFace: faceToSave))
        {
            SetErrorText(createErr);
            return false;
        }

        if (_lobbyEditMode)
        {
            CharacterProfileManager.SetPendingLobbyProfileSlot(slotIndex);
            CharacterProfileManager.TryConfirmProfileForSession(slotIndex, out _);
            SyncSelectedProfileToLobbyCard(slotIndex);
            GameAudioManager.Play(GameSfxCue.UiOpen);
            ClosePopup();
            return true;
        }

        if (!CharacterProfileManager.TryConfirmProfileForSession(slotIndex, out string confirmErr))
        {
            SetErrorText(confirmErr);
            return false;
        }
        GameAudioManager.Play(GameSfxCue.UiOpen);
        ClosePopup();
        return true;
    }

    public void ShowCreateProfileView(int slotIndex)
    {
        _pendingCreateSlot = Mathf.Clamp(slotIndex, 0, CharacterProfileManager.MaxProfileSlots - 1);
        _selectedProfileSlot = _pendingCreateSlot;
        _selectedNewCharacter = _hasManualHeroPreview ? _manualHeroPreview : PickRecommendedCharacterForSlot(_pendingCreateSlot);
        _hasManualHeroPreview = false;
        _inCreateMode = true;
        _inFaceCustomizeMode = false;
        _inAccountProfileEditMode = false;
        _pendingDeleteConfirmSlot = -1;
        SetErrorText("");
        HideSkillTooltip();

        if (_customNameInput != null) _customNameInput.text = string.Empty;
        EnsurePreviewStudioReady();
        if (_previewStudio != null) _previewStudio.SetFaceZoomMode(false);
        RefreshShowcase();
    }

    public void SelectNewHeroForPreview(CharacterIdentityId cid)
    {
        _selectedNewCharacter = cid;
        _manualHeroPreview = cid;
        _hasManualHeroPreview = !_inCreateMode;
        RefreshShowcase();
    }

    private void SwitchToProfileMode()
    {
        _inCreateMode = false;
        _inFaceCustomizeMode = false;
        _inAccountProfileEditMode = false;
        _pendingCreateSlot = -1;
        _pendingDeleteConfirmSlot = -1;
        _hasManualHeroPreview = false;
        SetErrorText("");
        HideSkillTooltip();
        if (_previewStudio != null) _previewStudio.SetFaceZoomMode(false);
        RefreshShowcase();
    }

    public void SwitchToFaceCustomizeMode()
    {
        _inFaceCustomizeMode = true;
        _inAccountProfileEditMode = false;
        _pendingDeleteConfirmSlot = -1;
        _faceStatusMsg = string.Empty;
        _faceZoomActive = true;
        _facePreviewArmor = false;
        SetErrorText("");
        HideSkillTooltip();
        SeedFaceEditorFromCurrent();
        EnsurePreviewStudioReady();
        if (_previewStudio != null) _previewStudio.SetFaceZoomMode(_faceZoomActive);
        RefreshShowcase();
    }

    private void SeedFaceEditorFromCurrent()
    {
        CharacterIdentityId hero = ResolveSpotlightHero(out CharacterProfileSummary activeSummary, out bool showingCreated);
        bool isMage = hero == CharacterIdentityId.Elara;
        uint packed = showingCreated
            ? CharacterProfileManager.GetProfileFace(activeSummary.SlotIndex, isMage)
            : (_hasEditingFace ? _editingFace.Pack() : ModularFaceConfig.DefaultForClass(isMage).Pack());
        _editingFace = ModularFaceConfig.Unpack(packed, isMage);
        _hasEditingFace = true;
    }

    private void SaveCurrentFaceEdits()
    {
        CharacterIdentityId hero = ResolveSpotlightHero(out CharacterProfileSummary activeSummary, out bool showingCreated);
        uint packed = _editingFace.Pack();
        int targetSlot = _inCreateMode && _pendingCreateSlot >= 0 ? _pendingCreateSlot : activeSummary.SlotIndex;

        if (showingCreated || targetSlot >= 0)
        {
            CharacterProfileManager.SaveProfileFace(targetSlot, packed);
            if (showingCreated)
            {
                // อัปเดตช่องโปรไฟล์ที่เลือกอยู่ให้ตรงกับตัวที่เพิ่งแต่งทันที เพื่อให้พอกลับ Lobby เจอตัวที่เพิ่งแต่ง 100%!
                var m = CharacterProfileManager.LoadOrCreateManifest();
                m.lastSelectedSlot = targetSlot;
                CharacterProfileManager.SaveManifest(m);
                CharacterProfileManager.SetPendingLobbyProfileSlot(targetSlot);
                SyncSelectedProfileToLobbyCard(targetSlot);
            }
            if (LobbyPlayer.Local != null)
                LobbyPlayer.Local.SyncActiveHeroFromProfileManager();
            if (GUIControl.Instance != null)
                GUIControl.Instance.RefreshMainMenuModularHero();
            if (_previewStudio != null)
            {
                _previewStudio.ApplyProfileGear(hero, targetSlot, showingCreated, overridePackedFace: packed, previewFullArmor: false, forceHideHelmet: true);
                _previewStudio.RecapturePortraitSnapshot(hero);
            }
        }

        GameAudioManager.Play(GameSfxCue.UiOpen);
        _faceStatusMsg = showingCreated
            ? GameLocalization.Tf("Saved face to Slot #{0}!", "บันทึกหน้าตาลงช่องที่ {0} เรียบร้อย!", targetSlot + 1)
            : GameLocalization.T("Face ready! Create your hero to lock it in.", "ตั้งค่าหน้าตาแล้ว! กดสร้างตัวละครเพื่อใช้งานทันที");
        RefreshShowcase();
    }

    private void RandomizeFaceEdits()
    {
        GameAudioManager.Play(GameSfxCue.UiClick);
        _editingFace = ModularFaceConfig.Randomize(allowBeard: true);
        _hasEditingFace = true;
        _faceStatusMsg = GameLocalization.T("Randomized! Click Save Face to apply.", "สุ่มหน้าตาใหม่แล้ว! กดบันทึกเพื่อใช้งาน");
        RefreshShowcase();
    }

    public void SwitchToAccountProfileMode()
    {
        _inCreateMode = false;
        _inFaceCustomizeMode = false;
        _inAccountProfileEditMode = true;
        if (_previewStudio != null) _previewStudio.SetFaceZoomMode(false);
        _pendingCreateSlot = -1;
        _pendingDeleteConfirmSlot = -1;
        _hasManualHeroPreview = false;
        SetErrorText("");
        HideSkillTooltip();
        SeedAccountProfileEditorFromCurrent();
        RefreshShowcase();
    }

    private void SeedAccountProfileEditorFromCurrent()
    {
        var api = GoogleAPI.instance;
        string currentName = api != null && !string.IsNullOrWhiteSpace(api.username)
            ? api.username
            : (LobbyPlayer.Local != null ? LobbyPlayer.Local.Nick.Value : "Adventurer");

        int currentAvatar = api != null
            ? api.avatarId
            : (LobbyPlayer.Local != null ? LobbyPlayer.Local.AvatarIndex : 0);

        _editAvatarIndex = Mathf.Clamp(currentAvatar, 0, LobbyNetwork.AvatarCount - 1);
        _hasExplicitAccountStatus = false;
        _accountProfileStatusMsg = string.Empty;
        _accountProfileStatusColor = MutedGoldText;

        if (_editAccountNameInput != null)
        {
            _editAccountNameInput.characterLimit = GoogleAPI.MaxNameLength;
            _editAccountNameInput.SetTextWithoutNotify(GoogleAPI.ClampName(currentName));
        }
    }

    private void ResetAccountProfileEdits()
    {
        if (_isSavingAccountProfile) return;
        GameAudioManager.Play(GameSfxCue.UiClick);
        SeedAccountProfileEditorFromCurrent();
        RefreshAccountProfileView();
    }

    private async void SaveAccountProfileAsync()
    {
        if (_isSavingAccountProfile) return;

        string raw = _editAccountNameInput != null ? _editAccountNameInput.text : string.Empty;
        string trimmed = raw != null ? raw.Trim() : string.Empty;
        if (string.IsNullOrEmpty(trimmed))
        {
            GameAudioManager.Play(GameSfxCue.Warning);
            _hasExplicitAccountStatus = true;
            _accountProfileStatusMsg = GameLocalization.T(
                "Please enter a display name before saving.",
                "กรุณากรอกชื่อโปรไฟล์ก่อนกดบันทึก");
            _accountProfileStatusColor = new Color(1f, 0.44f, 0.36f, 1f);
            RefreshAccountProfileView();
            return;
        }

        string newName = GoogleAPI.ClampName(trimmed);
        int newAvatar = Mathf.Clamp(_editAvatarIndex, 0, LobbyNetwork.AvatarCount - 1);
        if (_editAccountNameInput != null) _editAccountNameInput.SetTextWithoutNotify(newName);

        var api = GoogleAPI.instance;
        if (api == null)
        {
            if (LobbyPlayer.Local != null)
                LobbyPlayer.Local.ApplyProfile(newName, newAvatar);

            GameAudioManager.Play(GameSfxCue.UiOpen);
            _hasExplicitAccountStatus = true;
            _accountProfileStatusMsg = GameLocalization.T(
                "Applied for this session (not signed in to cloud account).",
                "อัปเดตชื่อและรูปสำหรับรอบนี้แล้ว (ยังไม่ได้เชื่อมต่อบัญชีคลาวด์)");
            _accountProfileStatusColor = GoldBright;
            RefreshShowcase();
            return;
        }

        _isSavingAccountProfile = true;
        _hasExplicitAccountStatus = true;
        _accountProfileStatusMsg = GameLocalization.T("Saving profile to account...", "กำลังบันทึกโปรไฟล์เข้าสู่บัญชี...");
        _accountProfileStatusColor = GoldBright;
        RefreshShowcase();

        string previousName = api.username;
        int previousAvatar = api.avatarId;

        api.username = newName;
        api.avatarId = newAvatar;

        bool ok = await api.SaveProfileAsync();
        if (this == null) return;

        _isSavingAccountProfile = false;

        if (!ok)
        {
            api.username = previousName;
            api.avatarId = previousAvatar;
            GameAudioManager.Play(GameSfxCue.Warning);
            _hasExplicitAccountStatus = true;
            _accountProfileStatusMsg = GameLocalization.T(
                "Save failed — please check your connection and try again.",
                "บันทึกไม่สำเร็จ — กรุณาตรวจสอบการเชื่อมต่อแล้วลองใหม่");
            _accountProfileStatusColor = new Color(1f, 0.44f, 0.36f, 1f);
            RefreshShowcase();
            return;
        }

        if (LobbyPlayer.Local != null)
            LobbyPlayer.Local.ApplyProfile(newName, newAvatar);

        GameAudioManager.Play(GameSfxCue.UiOpen);
        _hasExplicitAccountStatus = true;
        _accountProfileStatusMsg = GameLocalization.T(
            "✓ Profile saved & synced live to Lobby!",
            "✓ บันทึกโปรไฟล์และอัปเดตหน้าล็อบบี้เรียบร้อยแล้ว!");
        _accountProfileStatusColor = new Color(0.45f, 0.94f, 0.58f, 1f);
        RefreshShowcase();
    }

    private Sprite ResolveLobbyAvatarSprite(int index)
    {
        int clamped = Mathf.Clamp(index, 0, LobbyNetwork.AvatarCount - 1);
        Sprite sp = HudIcons.GetLobbyAvatarSprite(clamped);
        if (sp != null) return sp;

        var lobby = FindAnyObjectByType<LobbyPanelUI>(FindObjectsInactive.Include);
        if (lobby != null)
        {
            var all = lobby.GetResolvedAvatarSprites();
            if (all != null && clamped < all.Length && all[clamped] != null)
                return all[clamped];
        }
        return null;
    }

    // ------------------------------------------------------------------ 3D Preview Studio

    private void EnsurePreviewStudioReady()
    {
        if (_previewStudio != null && _previewStudio.LiveTexture != null) return;

        GameObject aureliaSrc = aureliaPreviewPrefab;
        GameObject elaraSrc = elaraPreviewPrefab;
        if (aureliaSrc == null || elaraSrc == null)
        {
            var gsc = FindAnyObjectByType<GameSceneController>();
            if (gsc != null)
            {
                if (aureliaSrc == null && gsc.aureliaPrefab != null) aureliaSrc = gsc.aureliaPrefab.gameObject;
                if (elaraSrc == null && gsc.elaraPrefab != null) elaraSrc = gsc.elaraPrefab.gameObject;
            }
        }

        if (aureliaSrc == null && elaraSrc == null) return;

        if (_previewStudio == null)
        {
            _previewStudio = gameObject.GetComponent<CharacterPreviewStudio>();
            if (_previewStudio == null)
                _previewStudio = gameObject.AddComponent<CharacterPreviewStudio>();
        }

        _previewStudio.Initialize(aureliaSrc, elaraSrc);

        if (_center3DRawImage != null)
        {
            _center3DRawImage.texture = _previewStudio.LiveTexture;
            _center3DRawImage.color = Color.white;
            var drag = _center3DRawImage.GetComponent<CharacterPreviewDragHandler>();
            if (drag == null) drag = _center3DRawImage.gameObject.AddComponent<CharacterPreviewDragHandler>();
            drag.studio = _previewStudio;
        }
    }

    private void DisposePreviewStudio()
    {
        if (_center3DRawImage != null) _center3DRawImage.texture = null;
        if (livePreviewImage != null) livePreviewImage.texture = null;
        for (int i = 0; i < _gridTiles.Length; i++)
        {
            if (_gridTiles[i].portraitRaw != null) _gridTiles[i].portraitRaw.texture = null;
        }
        if (_previewStudio != null)
        {
            _previewStudio.DisposeStudio();
            Destroy(_previewStudio);
            _previewStudio = null;
        }
    }

    private CharacterIdentityId PickRecommendedCharacterForSlot(int slotIndex)
    {
        var manifest = CharacterProfileManager.LoadOrCreateManifest();
        bool hasAurelia = false;
        bool hasElara = false;
        for (int i = 0; i < manifest.slots.Count; i++)
        {
            if (!manifest.slots[i].isCreated) continue;
            if (manifest.slots[i].CharacterIdentity == CharacterIdentityId.Aurelia) hasAurelia = true;
            else if (manifest.slots[i].CharacterIdentity == CharacterIdentityId.Elara) hasElara = true;
        }
        if (hasAurelia && !hasElara) return CharacterIdentityId.Elara;
        return CharacterIdentityId.Aurelia;
    }

    private CharacterIdentityId ResolveSpotlightHero(out CharacterProfileSummary activeSummary, out bool showingCreatedProfile)
    {
        if (_inCreateMode)
        {
            showingCreatedProfile = false;
            activeSummary = new CharacterProfileSummary
            {
                SlotIndex = _pendingCreateSlot,
                IsCreated = false,
                ProfileName = "",
                CharacterId = _selectedNewCharacter,
                Level = 1,
                Experience = 0,
                Gold = 0
            };
            return _selectedNewCharacter;
        }

        if (_hasManualHeroPreview)
        {
            showingCreatedProfile = false;
            activeSummary = new CharacterProfileSummary
            {
                SlotIndex = _selectedProfileSlot,
                IsCreated = false,
                ProfileName = "",
                CharacterId = _manualHeroPreview,
                Level = 1,
                Experience = 0,
                Gold = 0
            };
            return _manualHeroPreview;
        }

        activeSummary = CharacterProfileManager.GetSlotSummary(_selectedProfileSlot);
        showingCreatedProfile = activeSummary.IsCreated;
        return showingCreatedProfile
            ? activeSummary.CharacterId
            : PickRecommendedCharacterForSlot(_selectedProfileSlot);
    }

    // ------------------------------------------------------------------ Refresh UI State

    private void RefreshShowcase()
    {
        if (_showcaseRoot == null) return;
        RefreshLanguageToggleLabel();

        bool isProfilesTab = !_inCreateMode && !_inFaceCustomizeMode && !_inAccountProfileEditMode;
        bool isCreateTab = _inCreateMode && !_inFaceCustomizeMode && !_inAccountProfileEditMode;
        bool isFaceTab = _inFaceCustomizeMode && !_inAccountProfileEditMode;
        bool isEditAccountTab = _inAccountProfileEditMode;

        // 1. Top Tabs (4 แท็บ: Characters & Profiles | Create New Hero | Customize Face | Edit Profile)
        if (_tabProfilesText != null)
        {
            _tabProfilesText.text = GameLocalization.T("Characters & Profiles", "โปรไฟล์ตัวละคร");
            _tabProfilesText.color = isProfilesTab ? GoldBright : MutedGoldText;
        }
        if (_tabProfilesDecor != null) _tabProfilesDecor.SetActive(isProfilesTab);

        if (_tabCreateText != null)
        {
            _tabCreateText.text = GameLocalization.T("Create New Hero", "สร้างตัวละครใหม่");
            _tabCreateText.color = isCreateTab ? GoldBright : MutedGoldText;
        }
        if (_tabCreateDecor != null) _tabCreateDecor.SetActive(isCreateTab);

        if (_tabCustomizeFaceText != null)
        {
            _tabCustomizeFaceText.text = GameLocalization.T("Customize Face", "แต่งหน้าตา");
            _tabCustomizeFaceText.color = isFaceTab ? GoldBright : MutedGoldText;
        }
        if (_tabCustomizeFaceDecor != null) _tabCustomizeFaceDecor.SetActive(isFaceTab);

        if (_tabEditProfileText != null)
        {
            _tabEditProfileText.text = GameLocalization.T("Edit Profile", "แก้ไขโปรไฟล์");
            _tabEditProfileText.color = isEditAccountTab ? GoldBright : MutedGoldText;
        }
        if (_tabEditProfileDecor != null) _tabEditProfileDecor.SetActive(isEditAccountTab);

        if (_lobbyBackLabel != null)
            _lobbyBackLabel.text = GameLocalization.T("← Back to Lobby", "← กลับหน้าล็อบบี้");
        if (_lobbyBackBtn != null)
            _lobbyBackBtn.interactable = !_isSavingAccountProfile;

        // สลับการแสดงผลระหว่างเวทีตัวละคร 3D, หน้าแต่งหน้าตา, และหน้า Edit Account Profile
        bool showHeroStage = !isEditAccountTab;
        if (_heroStageFloorGlow != null) _heroStageFloorGlow.SetActive(showHeroStage);
        if (_center3DRawImage != null) _center3DRawImage.gameObject.SetActive(showHeroStage);
        if (_centerRotateControls != null) _centerRotateControls.SetActive(showHeroStage);
        if (_leftRosterColumn != null) _leftRosterColumn.SetActive(showHeroStage);
        if (_rightCharacterCard != null) _rightCharacterCard.SetActive(showHeroStage && !isFaceTab);
        if (_faceCustomizerCard != null) _faceCustomizerCard.SetActive(isFaceTab);
        if (_accountProfileViewRoot != null) _accountProfileViewRoot.SetActive(isEditAccountTab);

        if (isEditAccountTab)
        {
            HideSkillTooltip();
            if (_bottomHintText != null)
                _bottomHintText.text = GameLocalization.T(
                    "Select Tall Portrait   •   Type Display Name for Live Preview   •   Save Syncs to Account & Lobby",
                    "เลือกรูปโปรไฟล์แนวตั้ง   •   พิมพ์ชื่อเพื่อดูตัวอย่างสด   •   กดบันทึกเพื่อซิงก์บัญชีและล็อบบี้");

            if (_primaryActionBtn != null) _primaryActionBtn.interactable = !_isSavingAccountProfile;
            if (_primaryActionLabel != null)
                _primaryActionLabel.text = _isSavingAccountProfile
                    ? GameLocalization.T("SAVING...", "กำลังบันทึก...")
                    : GameLocalization.T("SAVE PROFILE", "บันทึกโปรไฟล์");

            if (_secondaryActionBtn != null)
            {
                _secondaryActionBtn.gameObject.SetActive(true);
                _secondaryActionBtn.interactable = !_isSavingAccountProfile;
            }
            if (_secondaryActionLabel != null)
            {
                _secondaryActionLabel.text = GameLocalization.T("Reset", "คืนค่าเดิม");
                _secondaryActionLabel.color = IvoryText;
            }

            RefreshAccountProfileView();
            return;
        }

        if (_primaryActionBtn != null) _primaryActionBtn.interactable = true;
        if (_secondaryActionBtn != null) _secondaryActionBtn.interactable = true;

        if (_dragHintText != null)
            _dragHintText.text = GameLocalization.T("Drag Model to Rotate 360°", "ลากที่ตัวละครเพื่อหมุนดู 360°");

        if (_bottomHintText != null)
            _bottomHintText.text = GameLocalization.T(
                "Click Portrait to Inspect   •   Drag Hero 360°   •   Rule: 1 Profile = 1 Locked Hero",
                "คลิกภาพเพื่อดูรายละเอียด   •   ลากตัวละครหมุน 360°   •   กติกา: 1 โปรไฟล์ = ล็อกฮีโร่ 1 ตัวถาวร");

        if (_leftRuleText != null)
            _leftRuleText.text = GameLocalization.T(
                "Each profile is permanently bound to one hero with its own isolated save file.",
                "แต่ละโปรไฟล์ผูกติดกับฮีโร่ 1 ตัวถาวรและแยกไฟล์เซฟอิสระ (กันสลับตัวแก้ทางในเกม)");

        // 2. Determine which Hero & Profile Summary is spotlighted on Center 3D Stage & Right Card
        CharacterIdentityId spotlightHero = ResolveSpotlightHero(out CharacterProfileSummary activeSummary, out bool showingCreatedProfile);

        // โชว์ฮีโร่ตัวจริงบนเวที 3D ตรงกลางทันที + ใส่ชุดเกราะ 6 ช่องจริง (ตัวเปล่าหากยังไม่ได้ใส่ของ!) + หน้าตาที่แต่งไว้
        EnsurePreviewStudioReady();
        if (_previewStudio != null)
        {
            _previewStudio.ShowHero(spotlightHero, resetYaw: false);
            _previewStudio.SetFaceZoomMode(isFaceTab && _faceZoomActive);
            uint faceOverride = (isFaceTab || (_inCreateMode && _hasEditingFace)) ? _editingFace.Pack() : 0u;
            _previewStudio.ApplyProfileGear(
                spotlightHero,
                activeSummary.SlotIndex,
                showingCreatedProfile,
                overridePackedFace: faceOverride,
                previewFullArmor: isFaceTab && _facePreviewArmor,
                forceHideHelmet: isFaceTab);
        }

        // ไฮไลต์แถบปุ่มกรองแนวตั้งด้านซ้าย (Grimoire_SlotGold vs Grimoire_SlotBronze)
        Sprite slotGold = GrimoireTheme.GetSlotGoldSprite();
        Sprite slotBronze = GrimoireTheme.GetSlotBronzeSprite();
        for (int s = 0; s < _sidebarIcons.Length; s++)
        {
            bool lit = (s == 0 && !_inCreateMode && !_hasManualHeroPreview)
                || (s == 1 && spotlightHero == CharacterIdentityId.Aurelia)
                || (s == 2 && spotlightHero == CharacterIdentityId.Elara);

            if (_sidebarIcons[s] != null)
                _sidebarIcons[s].color = lit ? Color.white : new Color(0.70f, 0.64f, 0.54f, 0.52f);

            if (_sidebarSlotBgs[s] != null)
            {
                Sprite bgSp = lit ? slotGold : slotBronze;
                if (bgSp != null)
                    GrimoireTheme.ApplySliced(_sidebarSlotBgs[s], bgSp, lit ? Color.white : new Color(0.68f, 0.62f, 0.54f, 0.72f));
            }
        }

        // 3. Left Grid (6 Square Portrait Tiles) — การตั้งชื่อผู้เล่นรวมไว้ที่แท็บ Edit Profile หน้าเดียวเท่านั้น
        if (_leftSectionTitle != null)
            _leftSectionTitle.text = _inCreateMode
                ? GameLocalization.Tf("CHOOSE HERO  •  SLOT #{0}", "เลือกฮีโร่ประจำโปรไฟล์  •  ช่องที่ {0}", _pendingCreateSlot + 1)
                : GameLocalization.T("YOUR PROFILE SLOTS  (3 MAX)", "ช่องโปรไฟล์ของคุณ  (สูงสุด 3 ช่อง)");

        if (_createNameBox != null) _createNameBox.SetActive(false);

        RefreshLeftGrid(spotlightHero);

        // 4. Right Ornate Character Sheet Card หรือ Face Customizer Card
        if (isFaceTab)
        {
            RefreshFaceCustomizerCard(spotlightHero, activeSummary, showingCreatedProfile);
            if (_primaryActionLabel != null)
                _primaryActionLabel.text = GameLocalization.T("SAVE FACE", "บันทึกหน้าตา");
            if (_secondaryActionBtn != null) _secondaryActionBtn.gameObject.SetActive(true);
            if (_secondaryActionLabel != null)
            {
                _secondaryActionLabel.text = GameLocalization.T("Randomize", "สุ่มหน้าตา");
                _secondaryActionLabel.color = GoldBright;
            }
            if (_bottomHintText != null)
                _bottomHintText.text = GameLocalization.T(
                    "Customize Hair, Eyes, Brows, Nose, Beard & Ears   •   Drag Hero 360°   •   Farm Monsters to Equip 6-Slot Modular Armor!",
                    "แต่งทรงผม ดวงตา คิ้ว จมูก หนวด และหูได้อิสระ   •   ลากหมุนดู 360°   •   ตีมอนฟาร์มเกราะ 6 ช่องมาใส่เปลี่ยนชุดจริง!");
            return;
        }

        RefreshRightCharacterCard(spotlightHero, activeSummary, showingCreatedProfile);

        // 5. Bottom Right CTA & Secondary Button
        var selectedSlotSummary = CharacterProfileManager.GetSlotSummary(_selectedProfileSlot);
        if (_inCreateMode)
        {
            var chosen = CharacterRosterCatalog.Get(_selectedNewCharacter);
            if (_primaryActionLabel != null)
                _primaryActionLabel.text = _lobbyEditMode
                    ? GameLocalization.Tf("CREATE & SELECT  {0}", "สร้างและเลือก  {0}", chosen.DisplayName.ToUpperInvariant())
                    : GameLocalization.Tf("CREATE & PLAY  {0}", "สร้างและเข้าเล่น  {0}", chosen.DisplayName.ToUpperInvariant());
            if (_secondaryActionBtn != null) _secondaryActionBtn.gameObject.SetActive(true);
            if (_secondaryActionLabel != null)
            {
                _secondaryActionLabel.text = GameLocalization.T("← Back", "← ย้อนกลับ");
                _secondaryActionLabel.color = IvoryText;
            }
        }
        else if (selectedSlotSummary.IsCreated && !_hasManualHeroPreview)
        {
            if (_primaryActionLabel != null)
                _primaryActionLabel.text = _lobbyEditMode
                    ? GameLocalization.T("SELECT HERO", "เลือกตัวละครนี้")
                    : GameLocalization.T("ENTER WORLD", "เข้าสู่โลก");
            if (_secondaryActionBtn != null) _secondaryActionBtn.gameObject.SetActive(true);
            if (_secondaryActionLabel != null)
            {
                bool confirming = _pendingDeleteConfirmSlot == _selectedProfileSlot;
                _secondaryActionLabel.text = confirming
                    ? GameLocalization.T("Confirm Delete?", "ยืนยันลบถาวร?")
                    : GameLocalization.T("Delete Profile", "ลบโปรไฟล์");
                _secondaryActionLabel.color = confirming ? new Color(1f, 0.35f, 0.30f, 1f) : new Color(0.96f, 0.72f, 0.66f, 1f);
            }
        }
        else if (_hasManualHeroPreview)
        {
            var chosen = CharacterRosterCatalog.Get(_manualHeroPreview);
            int freeSlot = FindFirstEmptyProfileSlot();
            if (freeSlot >= 0)
            {
                if (_primaryActionLabel != null)
                    _primaryActionLabel.text = GameLocalization.Tf("+ CREATE {0}", "+ สร้าง {0}", chosen.DisplayName.ToUpperInvariant());
            }
            else if (selectedSlotSummary.IsCreated)
            {
                if (_primaryActionLabel != null)
                    _primaryActionLabel.text = GameLocalization.T("ENTER WORLD", "เข้าสู่โลก");
            }
            else
            {
                if (_primaryActionLabel != null)
                    _primaryActionLabel.text = GameLocalization.T("BACK TO SLOTS", "กลับหน้าโปรไฟล์");
            }

            if (_secondaryActionBtn != null) _secondaryActionBtn.gameObject.SetActive(true);
            if (_secondaryActionLabel != null)
            {
                _secondaryActionLabel.text = GameLocalization.T("← My Slots", "← ช่องโปรไฟล์");
                _secondaryActionLabel.color = IvoryText;
            }
        }
        else
        {
            if (_primaryActionLabel != null)
                _primaryActionLabel.text = GameLocalization.Tf("+ CREATE IN SLOT #{0}", "+ สร้างโปรไฟล์ช่องที่ {0}", _selectedProfileSlot + 1);
            if (_secondaryActionBtn != null) _secondaryActionBtn.gameObject.SetActive(false);
        }
    }

    private void RefreshLeftGrid(CharacterIdentityId spotlightHero)
    {
        Sprite slotGold = GrimoireTheme.GetSlotGoldSprite();
        Sprite slotBronze = GrimoireTheme.GetSlotBronzeSprite();
        Sprite frameNormal = GrimoireTheme.GetRarityNormalSprite();

        if (!_inCreateMode)
        {
            // โหมดโปรไฟล์: แสดงกริด 3x2 ขนาดกะทัดรัด (128x148) ครบทั้ง 6 ช่อง
            const float tileW = 128f;
            const float tileH = 148f;
            const float gapX = 14f;
            const float gapY = 16f;
            for (int i = 0; i < 6; i++)
            {
                var rt = (RectTransform)_gridTiles[i].root.transform;
                PlaceTopLeft(rt, 56f + (i % 3) * (tileW + gapX), 36f + (i / 3) * (tileH + gapY), tileW, tileH);
                _gridTiles[i].root.SetActive(true);
            }

            // แถวบน (0..2): ช่องโปรไฟล์จริง 3 ช่อง
            for (int i = 0; i < 3; i++)
            {
                var tile = _gridTiles[i];
                var info = CharacterProfileManager.GetSlotSummary(i);
                bool selected = !_hasManualHeroPreview && _selectedProfileSlot == i;

                tile.button.interactable = true;
                tile.outerGlow.gameObject.SetActive(selected);
                ApplyTileFrame(tile, selected, info.IsCreated, slotGold, slotBronze, frameNormal);

                if (info.IsCreated)
                {
                    Texture2D snap = _previewStudio != null ? _previewStudio.GetPortraitSnapshot(info.CharacterId) : null;
                    tile.portraitBackdrop.color = info.CharacterId == CharacterIdentityId.Elara
                        ? new Color(0.10f, 0.095f, 0.115f, 0.96f)
                        : new Color(0.12f, 0.095f, 0.072f, 0.96f);
                    tile.portraitRaw.texture = snap;
                    tile.portraitRaw.color = selected ? Color.white : new Color(0.90f, 0.88f, 0.84f, 0.96f);
                    tile.portraitRaw.gameObject.SetActive(snap != null);
                    tile.silhouetteIcon.gameObject.SetActive(false);
                    tile.silhouetteScrim.gameObject.SetActive(false);
                    tile.centerEmptyText.gameObject.SetActive(false);

                    tile.topTagBg.SetActive(true);
                    string shortName = string.IsNullOrWhiteSpace(info.ProfileName)
                        ? CharacterRosterCatalog.Get(info.CharacterId).DisplayName
                        : info.ProfileName;
                    if (shortName.Length > 11) shortName = shortName.Substring(0, 10) + "…";
                    tile.topBadgeText.text = shortName;
                    tile.topBadgeText.color = selected ? GoldBright : IvoryText;

                    tile.levelFooter.SetActive(true);
                    tile.levelCaptionText.text = GameLocalization.T("Level", "เลเวล");
                    tile.levelNumberText.text = info.Level.ToString();
                }
                else
                {
                    tile.portraitBackdrop.color = new Color(0.075f, 0.062f, 0.050f, 0.96f);
                    tile.portraitRaw.texture = null;
                    tile.portraitRaw.gameObject.SetActive(false);
                    tile.silhouetteIcon.gameObject.SetActive(false);
                    tile.silhouetteScrim.gameObject.SetActive(false);
                    tile.levelFooter.SetActive(false);
                    tile.topTagBg.SetActive(true);
                    tile.topBadgeText.text = GameLocalization.Tf("SLOT {0}", "ช่อง {0}", i + 1);
                    tile.topBadgeText.color = selected ? GoldBright : MutedGoldText;
                    tile.centerEmptyText.gameObject.SetActive(true);
                    tile.centerEmptyText.text = GameLocalization.T("+\nNEW", "+\nว่าง");
                    tile.centerEmptyText.color = selected ? GoldBright : new Color(0.72f, 0.64f, 0.50f, 0.84f);
                }
            }

            // แถวล่าง (3..5): พรีวิวฮีโร่ที่เล่นได้ (Aurelia / Elara) + ช่องเงามืดปริศนาในอนาคต
            for (int i = 3; i < 6; i++)
            {
                var tile = _gridTiles[i];
                if (i == 3 || i == 4)
                {
                    CharacterIdentityId heroId = i == 3 ? CharacterIdentityId.Aurelia : CharacterIdentityId.Elara;
                    var roster = CharacterRosterCatalog.Get(heroId);
                    bool selectedPreview = _hasManualHeroPreview && _manualHeroPreview == heroId;
                    Texture2D snap = _previewStudio != null ? _previewStudio.GetPortraitSnapshot(heroId) : null;

                    tile.button.interactable = true;
                    tile.outerGlow.gameObject.SetActive(selectedPreview);
                    ApplyTileFrame(tile, selectedPreview, true, slotGold, slotBronze, frameNormal);

                    tile.portraitBackdrop.color = heroId == CharacterIdentityId.Elara
                        ? new Color(0.10f, 0.095f, 0.115f, 0.96f)
                        : new Color(0.12f, 0.095f, 0.072f, 0.96f);
                    tile.portraitRaw.texture = snap;
                    tile.portraitRaw.color = selectedPreview ? Color.white : new Color(0.86f, 0.84f, 0.80f, 0.92f);
                    tile.portraitRaw.gameObject.SetActive(snap != null);
                    tile.silhouetteIcon.gameObject.SetActive(false);
                    tile.silhouetteScrim.gameObject.SetActive(false);
                    tile.centerEmptyText.gameObject.SetActive(false);
                    tile.topTagBg.SetActive(true);
                    tile.topBadgeText.text = roster.DisplayName;
                    tile.topBadgeText.color = selectedPreview ? GoldBright : MutedGoldText;
                    tile.levelFooter.SetActive(true);
                    tile.levelCaptionText.text = GameLocalization.T("Preview", "ดูตัวละคร");
                    tile.levelNumberText.text = heroId == CharacterIdentityId.Aurelia ? "⚔" : "✦";
                }
                else
                {
                    SetupLockedSilhouetteTile(tile, 9, slotBronze, frameNormal);
                }
            }
        }
        else
        {
            // โหมดสร้างโปรไฟล์ใหม่: โชว์ 2 ฮีโร่ที่เล่นได้ (Aurelia & Elara) เป็นการ์ดใหญ่เต็มตา (198x278) ซ่อนกล่อง LOCKED รกตา!
            const float bigW = 198f;
            const float bigH = 278f;
            const float bigGap = 16f;
            for (int i = 0; i < 6; i++)
            {
                var tile = _gridTiles[i];
                if (i == 0 || i == 1)
                {
                    tile.root.SetActive(true);
                    PlaceTopLeft((RectTransform)tile.root.transform, 56f + i * (bigW + bigGap), 36f, bigW, bigH);

                    CharacterIdentityId heroId = i == 0 ? CharacterIdentityId.Aurelia : CharacterIdentityId.Elara;
                    var roster = CharacterRosterCatalog.Get(heroId);
                    bool selected = _selectedNewCharacter == heroId;
                    Texture2D snap = _previewStudio != null ? _previewStudio.GetPortraitSnapshot(heroId) : null;

                    tile.button.interactable = true;
                    tile.outerGlow.gameObject.SetActive(selected);
                    ApplyTileFrame(tile, selected, true, slotGold, slotBronze, frameNormal);

                    tile.portraitBackdrop.color = heroId == CharacterIdentityId.Elara
                        ? new Color(0.10f, 0.095f, 0.115f, 0.96f)
                        : new Color(0.12f, 0.095f, 0.072f, 0.96f);
                    tile.portraitRaw.texture = snap;
                    tile.portraitRaw.color = selected ? Color.white : new Color(0.76f, 0.74f, 0.70f, 0.92f);
                    tile.portraitRaw.gameObject.SetActive(snap != null);
                    tile.silhouetteIcon.gameObject.SetActive(false);
                    tile.silhouetteScrim.gameObject.SetActive(false);
                    tile.centerEmptyText.gameObject.SetActive(false);

                    tile.topTagBg.SetActive(true);
                    tile.topBadgeText.text = roster.DisplayName;
                    tile.topBadgeText.color = selected ? GoldBright : IvoryText;

                    tile.levelFooter.SetActive(true);
                    tile.levelCaptionText.text = GameLocalization.T(roster.RoleEn, roster.RoleTh);
                    tile.levelNumberText.text = heroId == CharacterIdentityId.Aurelia ? "⚔  Lv.1" : "✦  Lv.1";
                }
                else
                {
                    tile.root.SetActive(false);
                }
            }
        }
    }

    private void ApplyTileFrame(
        GridTileUI tile,
        bool selected,
        bool populated,
        Sprite slotGold,
        Sprite slotBronze,
        Sprite frameNormal)
    {
        if (tile.backingImg != null)
        {
            Sprite back = selected ? slotGold : slotBronze;
            if (back != null)
                GrimoireTheme.ApplySliced(tile.backingImg, back, selected ? Color.white : (populated ? new Color(0.84f, 0.78f, 0.70f, 0.96f) : new Color(0.62f, 0.56f, 0.48f, 0.90f)));
            else
                tile.backingImg.color = SlotBgDark;
        }

        // ใช้กรอบทองคมบางสะอาด (_cleanGoldFrameSprite) สำหรับช่องที่ถูกเลือก เพื่อไม่บังป้าย SLOT / ชื่อตัวละคร และไม่มีพิกเซลขยะที่มุม
        if (tile.frameOverlayImg != null)
        {
            if (selected && _cleanGoldFrameSprite != null)
            {
                GrimoireTheme.ApplySliced(tile.frameOverlayImg, _cleanGoldFrameSprite, GoldBright);
            }
            else if (frameNormal != null)
            {
                GrimoireTheme.ApplySliced(
                    tile.frameOverlayImg,
                    frameNormal,
                    populated ? new Color(0.76f, 0.64f, 0.44f, 0.68f) : new Color(0.42f, 0.36f, 0.30f, 0.48f));
            }
        }
    }

    private void SetupLockedSilhouetteTile(GridTileUI tile, int avatarIndex, Sprite slotBronze, Sprite frameNormal)
    {
        tile.button.interactable = false;
        tile.outerGlow.gameObject.SetActive(false);
        tile.portraitBackdrop.color = new Color(0.055f, 0.048f, 0.042f, 0.96f);

        if (tile.backingImg != null && slotBronze != null)
            GrimoireTheme.ApplySliced(tile.backingImg, slotBronze, new Color(0.45f, 0.40f, 0.35f, 0.86f));
        if (tile.frameOverlayImg != null && frameNormal != null)
            GrimoireTheme.ApplySliced(tile.frameOverlayImg, frameNormal, new Color(0.32f, 0.28f, 0.24f, 0.50f));

        tile.portraitRaw.texture = null;
        tile.portraitRaw.gameObject.SetActive(false);

        Sprite sil = HudIcons.GetLobbyAvatarSprite(avatarIndex);
        if (sil == null) sil = GrimoireTheme.GetRpgIcon("Icon_ShadowHood");
        tile.silhouetteIcon.sprite = sil;
        tile.silhouetteIcon.preserveAspect = false;
        tile.silhouetteIcon.color = new Color(0.22f, 0.19f, 0.17f, 0.58f);
        tile.silhouetteIcon.gameObject.SetActive(sil != null);
        tile.silhouetteScrim.gameObject.SetActive(true);

        tile.levelFooter.SetActive(false);
        tile.topTagBg.SetActive(false);
        tile.centerEmptyText.gameObject.SetActive(true);
        tile.centerEmptyText.text = GameLocalization.T("LOCKED", "เร็วๆ นี้");
        tile.centerEmptyText.color = new Color(0.62f, 0.56f, 0.46f, 0.68f);
    }

    private void RefreshRightCharacterCard(CharacterIdentityId heroId, CharacterProfileSummary summary, bool showingCreatedProfile)
    {
        var roster = CharacterRosterCatalog.Get(heroId);
        bool isElara = heroId == CharacterIdentityId.Elara;

        // ตราคลาสทรงกลมด้านบนสุดของการ์ด (มาสก์กลมเป๊ะภายในรูของ Grimoire_AvatarRing)
        if (_crestIconImage != null)
        {
            Sprite crest = GrimoireTheme.GetRpgIcon(isElara ? "Icon_Staff" : "Icon_Battleaxe");
            if (crest == null) crest = GrimoireTheme.GetRpgIcon(isElara ? "Icon_Crystal" : "Icon_Fireball");
            _crestIconImage.sprite = crest;
            _crestIconImage.color = Color.white;
        }

        // ชื่อหลัก & คำโปรย
        if (_cardHeroNameText != null)
        {
            if (showingCreatedProfile && !string.IsNullOrWhiteSpace(summary.ProfileName))
                _cardHeroNameText.text = $"{summary.ProfileName}  ({roster.DisplayName})";
            else
                _cardHeroNameText.text = $"{roster.DisplayName} — {roster.Title}";
        }

        if (_cardLoreText != null)
        {
            string lore = isElara
                ? GameLocalization.T(
                    "\"Keeper of the Astral Leylines — weaves ranged arcane bolts, frost shockwaves, and starfall comets from afar.\"",
                    "\"ผู้พิทักษ์แห่งเส้นสายเวทอาร์เคน — ร่ายศรเวทระยะไกล คลื่นเหมันต์รอบตัว และเรียกดาวตกทำลายล้างจากแนวหลัง\"")
                : GameLocalization.T(
                    "\"Sworn to the Oath of the Sunblade — cleaves through enemy lines with crimson cyclones and armor-shattering strikes.\"",
                    "\"ผู้สาบานตนแห่งดาบสุริยัน — ทะลวงแนวหน้าด้วยพายุคมดาบสีชาดและท่าพุ่งฟาดทลายเกราะอันทรงพลัง\"");
            _cardLoreText.text = lore;
        }

        // Level Bar
        int lvl = Mathf.Clamp(summary.Level > 0 ? summary.Level : 1, 1, PlayerCombat.MaxLevel);
        int exp = Mathf.Max(0, summary.Experience);
        int nextExp = Mathf.Max(100, lvl * 120);
        float expFrac = lvl >= PlayerCombat.MaxLevel ? 1f : Mathf.Clamp01(exp / (float)nextExp);

        if (_cardLevelLeftText != null)
            _cardLevelLeftText.text = GameLocalization.Tf(
                "<color=#F8E8B0>Level {0}</color><color=#9E927A> / {1}</color>",
                "<color=#F8E8B0>เลเวล {0}</color><color=#9E927A> / {1}</color>",
                lvl, PlayerCombat.MaxLevel);

        if (_cardExpRightText != null)
        {
            _cardExpRightText.text = lvl >= PlayerCombat.MaxLevel
                ? "MAX LEVEL"
                : $"{exp:N0} / {nextExp:N0} EXP";
        }
        if (_cardExpFill != null)
            _cardExpFill.rectTransform.anchorMax = new Vector2(Mathf.Max(0.05f, expFrac), 1f);

        // ตารางค่าสถานะ 6 แถว + ไอคอนวาดมือ Grimoire ประจำแต่ละแถว
        int str = summary.StatSTR;
        int vit = summary.StatVIT;
        int end = summary.StatEND;
        int agi = summary.StatAGI;

        int estAtk = (isElara ? 16 : 20) + (lvl - 1) * 4 + str * 3;
        int estHp = (isElara ? 110 : 140) + (lvl - 1) * 18 + vit * 15;
        int estSta = Mathf.Min(150, 100 + end * 5);

        Sprite weaponIcon = isElara ? GrimoireTheme.GetRpgIcon("Icon_Staff") : GrimoireTheme.GetIconArmor();
        Sprite[] rowIcons =
        {
            GrimoireTheme.GetIconLevelStar(),
            weaponIcon,
            GrimoireTheme.GetIconSword(),
            GrimoireTheme.GetIconHeart(),
            GrimoireTheme.GetIconStamina(),
            GrimoireTheme.GetIconCoinGold()
        };

        string[] keysEn = { "Archetype", "Weaponry", "Attack", "Health", "Stamina", "Gold" };
        string[] keysTh = { "สายอาชีพ", "อาวุธประจำกาย", "พลังโจมตี", "พลังชีวิต", "สตามิน่า", "เงินทอง" };
        string[] vals =
        {
            GameLocalization.T(roster.RoleEn, roster.RoleTh),
            isElara ? GameLocalization.T("Arcane Staff & Tome", "คทาอาร์เคนและตำราเวท") : GameLocalization.T("GreatSword", "ดาบใหญ่ GreatSword"),
            estAtk.ToString("N0"),
            estHp.ToString("N0"),
            estSta.ToString("N0"),
            $"{summary.Gold:N0} G"
        };

        for (int i = 0; i < 6; i++)
        {
            if (_statIcons[i] != null)
            {
                _statIcons[i].sprite = rowIcons[i];
                _statIcons[i].gameObject.SetActive(rowIcons[i] != null);
            }
            if (_statKeys[i] != null) _statKeys[i].text = GameLocalization.T(keysEn[i], keysTh[i]);
            if (_statValues[i] != null) _statValues[i].text = vals[i];
        }

        // เหรียญสเตตัสทรงกลม 4 ช่อง (STR / VIT / END / AGI)
        if (_abilitiesHeaderText != null)
            _abilitiesHeaderText.text = GameLocalization.T("Attributes", "ค่าสถานะหลัก");

        string[] abNames = { "STR", "VIT", "END", "AGI" };
        int[] abVals = { 10 + str, 10 + vit, 10 + end, 10 + agi };
        for (int i = 0; i < 4; i++)
        {
            if (_abilityLabels[i] != null) _abilityLabels[i].text = abNames[i];
            if (_abilityValues[i] != null) _abilityValues[i].text = abVals[i].ToString();
        }

        // สกิลประจำตัว 3 ช่อง (PASSIVE / Q / X) — ป้ายคีย์อยู่บนสุดคมชัด ไม่มีขอบบังหรือพิกเซลเกิน!
        if (_skillsHeaderText != null)
            _skillsHeaderText.text = GameLocalization.T("Hero Skills (3/3) • Click to Preview", "สกิลประจำตัว (3/3) • คลิกดูพรีวิว");

        string[] iconNames = isElara
            ? new[] { "Icon_Crystal", "Icon_IceShard", "Icon_Lightning" }
            : new[] { "Icon_RoyalShield", "Icon_Fireball", "Icon_Battleaxe" };
        string[] keyLabels = { "PASSIVE", "Q", "X" };

        Sprite elaraOverlay = GrimoireTheme.GetRarityEpicSprite();
        Color accentCol = isElara ? new Color(0.72f, 0.50f, 0.96f, 0.92f) : GoldAntique;
        Color keyTextCol = isElara ? new Color(0.86f, 0.78f, 1.00f, 1f) : GoldBright;

        for (int i = 0; i < 3; i++)
        {
            var st = _skillTiles[i];
            Sprite sp = GrimoireTheme.GetRpgIcon(iconNames[i]);
            if (st.iconImg != null)
            {
                st.iconImg.sprite = sp;
                st.iconImg.color = sp != null ? Color.white : GoldAntique;
            }
            if (st.keyText != null)
            {
                st.keyText.text = keyLabels[i];
                st.keyText.color = keyTextCol;
            }
            if (st.keyPillOutline != null)
                st.keyPillOutline.effectColor = accentCol;

            if (st.frameOverlayImg != null)
            {
                if (isElara && elaraOverlay != null)
                    GrimoireTheme.ApplySliced(st.frameOverlayImg, elaraOverlay, Color.white);
                else if (_cleanGoldFrameSprite != null)
                    GrimoireTheme.ApplySliced(st.frameOverlayImg, _cleanGoldFrameSprite, GoldBright);
            }
        }
    }

    // ------------------------------------------------------------------ Click & Hover Handlers

    private void OnClickSidebarFilter(int index)
    {
        GameAudioManager.Play(GameSfxCue.UiClick);
        SetErrorText("");

        if (index == 0)
        {
            SwitchToProfileMode();
            return;
        }

        CharacterIdentityId targetHero = index == 1 ? CharacterIdentityId.Aurelia : CharacterIdentityId.Elara;
        if (_inCreateMode)
        {
            _selectedNewCharacter = targetHero;
        }
        else
        {
            _hasManualHeroPreview = true;
            _manualHeroPreview = targetHero;
            _pendingDeleteConfirmSlot = -1;
        }
        RefreshShowcase();
        if (_previewStudio != null)
            _previewStudio.ShowHero(targetHero, resetYaw: true);
    }

    private void OnClickRotateHero(float deltaPixelsX)
    {
        GameAudioManager.Play(GameSfxCue.UiClick);
        if (_previewStudio != null)
            _previewStudio.AddDragRotation(deltaPixelsX);
    }

    private void OnClickGridTile(int index)
    {
        GameAudioManager.Play(GameSfxCue.UiClick);
        SetErrorText("");

        if (!_inCreateMode)
        {
            if (index < 3)
            {
                _hasManualHeroPreview = false;
                _selectedProfileSlot = index;
                _pendingDeleteConfirmSlot = -1;
                if (_inFaceCustomizeMode) SeedFaceEditorFromCurrent();
                RefreshShowcase();
            }
            else if (index == 3 || index == 4)
            {
                CharacterIdentityId hero = index == 3 ? CharacterIdentityId.Aurelia : CharacterIdentityId.Elara;
                _hasManualHeroPreview = true;
                _manualHeroPreview = hero;
                _pendingDeleteConfirmSlot = -1;
                if (_inFaceCustomizeMode) SeedFaceEditorFromCurrent();
                RefreshShowcase();
                if (_previewStudio != null)
                    _previewStudio.ShowHero(hero, resetYaw: true);
            }
        }
        else
        {
            if (index == 0) _selectedNewCharacter = CharacterIdentityId.Aurelia;
            else if (index == 1) _selectedNewCharacter = CharacterIdentityId.Elara;
            if (_inFaceCustomizeMode) SeedFaceEditorFromCurrent();
            RefreshShowcase();
        }
    }

    private void OnClickPrimaryAction()
    {
        if (_inAccountProfileEditMode)
        {
            SaveAccountProfileAsync();
            return;
        }

        if (_inFaceCustomizeMode)
        {
            SaveCurrentFaceEdits();
            return;
        }

        if (_inCreateMode)
        {
            if (_pendingCreateSlot < 0) _pendingCreateSlot = Mathf.Clamp(_selectedProfileSlot, 0, CharacterProfileManager.MaxProfileSlots - 1);
            // การตั้งชื่อผู้เล่นรวมไว้ที่แท็บ Edit Profile หน้าเดียวเท่านั้น (ช่องฮีโร่ใช้ชื่อประจำตัวฮีโร่โดยตรง)
            CreateAndEnterProfile(_pendingCreateSlot, _selectedNewCharacter, null);
            return;
        }

        if (_hasManualHeroPreview)
        {
            int freeSlot = FindFirstEmptyProfileSlot();
            if (freeSlot >= 0)
            {
                GameAudioManager.Play(GameSfxCue.UiClick);
                ShowCreateProfileView(freeSlot);
                return;
            }
            _hasManualHeroPreview = false;
        }

        var summary = CharacterProfileManager.GetSlotSummary(_selectedProfileSlot);
        if (summary.IsCreated)
        {
            SelectAndEnterProfile(_selectedProfileSlot);
        }
        else
        {
            GameAudioManager.Play(GameSfxCue.UiClick);
            ShowCreateProfileView(_selectedProfileSlot);
        }
    }

    private void OnClickSecondaryAction()
    {
        if (_inAccountProfileEditMode)
        {
            ResetAccountProfileEdits();
            return;
        }

        if (_inFaceCustomizeMode)
        {
            RandomizeFaceEdits();
            return;
        }

        if (_inCreateMode || _hasManualHeroPreview)
        {
            GameAudioManager.Play(GameSfxCue.UiClick);
            SwitchToProfileMode();
            return;
        }

        int targetSlot = _selectedProfileSlot;
        var summary = CharacterProfileManager.GetSlotSummary(targetSlot);
        if (!summary.IsCreated) return;

        string heroLabel = CharacterRosterCatalog.Get(summary.CharacterId).DisplayName;
        GrimoireConfirmModalUI.Show(
            GameLocalization.T("DELETE HERO PROFILE?", "ลบโปรไฟล์ตัวละครถาวร?"),
            GameLocalization.Tf(
                "Permanently delete Slot #{0} ({1} — Lv.{2}, {3:N0} G)?\nThis save file cannot be recovered.",
                "ต้องการลบช่องที่ {0} ({1} — เลเวล {2}, {3:N0} G) ถาวรหรือไม่?\nไฟล์เซฟนี้ไม่สามารถกู้คืนได้",
                targetSlot + 1, heroLabel, Mathf.Max(1, summary.Level), summary.Gold),
            GameLocalization.T("Delete Permanently", "ลบถาวร"),
            GameLocalization.T("Keep Hero", "ยกเลิก"),
            () =>
            {
                if (this == null) return;
                _pendingDeleteConfirmSlot = -1;
                if (!CharacterProfileManager.TryDeleteProfile(targetSlot, out string err))
                {
                    SetErrorText(err);
                    return;
                }
                GameAudioManager.Play(GameSfxCue.UiClose);
                RefreshShowcase();
            },
            isDanger: true);
    }

    private void OnSkillTileHoverEnter(int skillSlotIdx, RectTransform tileRt)
    {
        if (_skillTooltipObj == null) return;
        CharacterIdentityId heroId = ResolveSpotlightHero(out _, out _);

        bool isElara = heroId == CharacterIdentityId.Elara;
        if (isElara)
        {
            if (skillSlotIdx == 0)
            {
                _skillTooltipTitle.text = GameLocalization.T("Passive: Astral Resonance", "พาสซีฟ: เสียงสะท้อนดวงดาว");
                _skillTooltipBody.text = GameLocalization.T(
                    "Build Resonance (0–100) with Arcane Bolts & Parries. At 100 Resonance, your next [Q] or [X] becomes EMPOWERED!",
                    "สะสมพลัง Resonance (0–100) จากการยิงศรเวทและปัดป้อง เมื่อเต็ม 100 สกิล [Q] หรือ [X] ครั้งถัดไปจะเสริมพลังเต็มพิกัด!");
            }
            else if (skillSlotIdx == 1)
            {
                var spec = ElaraSkillCatalog.AstralNova;
                _skillTooltipTitle.text = GameLocalization.T("[Q] Astral Nova", "[Q] แอสทรัลโนวา");
                _skillTooltipBody.text = GameLocalization.Tf(
                    "Cost: {0:0} STA • CD: {1:0.#}s\n360° Frost-Arcane blast that staggers nearby foes. Empowered: wider blast + heals 6% Max HP!",
                    "ใช้ {0:0} STA • คูลดาวน์ {1:0.#} วิ\nระเบิดคลื่นเวทรอบตัว 360° หยุดศัตรูใกล้ตัว (เสริมพลัง: วงกว้างขึ้น + ฮีล 6% Max HP!)",
                    spec.StaminaCost, spec.CooldownSeconds);
            }
            else
            {
                var spec = ElaraSkillCatalog.ArcaneComet;
                _skillTooltipTitle.text = GameLocalization.T("[X] Arcane Comet", "[X] ดาวตกอาร์เคน");
                _skillTooltipBody.text = GameLocalization.Tf(
                    "Cost: {0:0} STA • CD: {1:0.#}s\nLock-on ranged starfall (12.5m) applying Sundered (+15% DMG). Empowered: double starfall + boss stagger!",
                    "ใช้ {0:0} STA • คูลดาวน์ {1:0.#} วิ\nล็อกเป้าระยะไกล (12.5 ม.) เรียกดาวตกติดเกราะแตก (+15% DMG) (เสริมพลัง: ดาวตกซ้ำ + หยุดบอส!)",
                    spec.StaminaCost, spec.CooldownSeconds);
            }
        }
        else
        {
            if (skillSlotIdx == 0)
            {
                _skillTooltipTitle.text = GameLocalization.T("Passive: Aegis Valor", "พาสซีฟ: เกจสุริยัน Aegis Valor");
                _skillTooltipBody.text = GameLocalization.T(
                    "Gain Valor (0–100) from strikes & Perfect Parries. 50+ grants Poise & -20% Block STA; 100 Empowers [Q] or [X]!",
                    "สะสม Valor (0–100) จากการฟันและปัดป้อง 50+ ได้เกราะแกร่ง & ลดสตามิน่าการ์ด 20%; เต็ม 100 เสริมพลัง [Q]/[X]!");
            }
            else if (skillSlotIdx == 1)
            {
                var spec = AureliaSkillCatalog.CrimsonCyclone;
                _skillTooltipTitle.text = GameLocalization.T("[Q] Crimson Cyclone", "[Q] พายุคมดาบสีชาด");
                _skillTooltipBody.text = GameLocalization.Tf(
                    "Cost: {0:0} STA • CD: {1:0.#}s\n360° dual-hit GreatSword spin. Empowered: massive burst damage + 6% Max HP lifesteal!",
                    "ใช้ {0:0} STA • คูลดาวน์ {1:0.#} วิ\nหมุนดาบใหญ่ฟาดฟันรอบตัว 360° ต่อเนื่อง 2 จังหวะ (เสริมพลัง: ดาเมจแรงขึ้น + ดูดเลือด 6% Max HP!)",
                    spec.StaminaCost, spec.CooldownSeconds);
            }
            else
            {
                var spec = AureliaSkillCatalog.SovereignBreaker;
                _skillTooltipTitle.text = GameLocalization.T("[X] Sovereign Breaker", "[X] ทัณฑ์ผ่าปฐพี");
                _skillTooltipBody.text = GameLocalization.Tf(
                    "Cost: {0:0} STA • CD: {1:0.#}s\nAuto lock-on dash cleave applying Sundered (+15% DMG). Empowered: secondary shockwave + boss stagger!",
                    "ใช้ {0:0} STA • คูลดาวน์ {1:0.#} วิ\nพุ่งล็อกเป้าฟาดดาบหนักติดสถานะเกราะแตก (+15% DMG) (เสริมพลัง: คลื่นกระแทกซ้ำ + หยุดบอส!)",
                    spec.StaminaCost, spec.CooldownSeconds);
            }
        }

        if (tileRt != null)
            _skillTooltipRect.position = tileRt.TransformPoint(new Vector3(-18f, tileRt.rect.height * 0.5f + 16f, 0f));
        _skillTooltipObj.SetActive(true);
    }

    private void HideSkillTooltip()
    {
        if (_skillTooltipObj != null && _skillTooltipObj.activeSelf)
            _skillTooltipObj.SetActive(false);
    }

    private void OnSkillTileClicked(int skillSlotIdx)
    {
        CharacterIdentityId heroId = ResolveSpotlightHero(out _, out _);
        if (GUIControl.Instance != null) GUIControl.Instance.PlayButtonClickSound();
        else GameAudioManager.Play(GameSfxCue.UiClick);
        if (_previewStudio != null)
            _previewStudio.TriggerSkillPreview(heroId, skillSlotIdx);

        bool isElara = heroId == CharacterIdentityId.Elara;
        string skillLabel;
        if (isElara)
        {
            skillLabel = skillSlotIdx == 0
                ? GameLocalization.T("Passive: Astral Resonance", "พาสซีฟ: เสียงสะท้อนดวงดาว")
                : (skillSlotIdx == 1
                    ? GameLocalization.T("[Q] Astral Nova", "[Q] แอสทรัลโนวา")
                    : GameLocalization.T("[X] Arcane Comet", "[X] ดาวตกอาร์เคน"));
        }
        else
        {
            skillLabel = skillSlotIdx == 0
                ? GameLocalization.T("Passive: Aegis Valor", "พาสซีฟ: เกจสุริยัน Aegis Valor")
                : (skillSlotIdx == 1
                    ? GameLocalization.T("[Q] Crimson Cyclone", "[Q] พายุคมดาบสีชาด")
                    : GameLocalization.T("[X] Sovereign Breaker", "[X] ทัณฑ์ผ่าปฐพี"));
        }

        if (_bottomHintText != null)
            _bottomHintText.text = GameLocalization.Tf("★ Previewing {0}", "★ กำลังพรีวิวสกิล: {0}", skillLabel);
    }

    private int FindFirstEmptyProfileSlot()
    {
        for (int i = 0; i < CharacterProfileManager.MaxProfileSlots; i++)
        {
            if (!CharacterProfileManager.GetSlotSummary(i).IsCreated) return i;
        }
        return -1;
    }

    private void SetErrorText(string msg)
    {
        if (_leftErrorText != null)
        {
            _leftErrorText.text = msg ?? string.Empty;
            _leftErrorText.gameObject.SetActive(!string.IsNullOrEmpty(msg));
        }
        if (statusErrorText != null)
        {
            statusErrorText.text = msg ?? string.Empty;
            statusErrorText.gameObject.SetActive(!string.IsNullOrEmpty(msg));
        }
    }

    private void RefreshLanguageToggleLabel()
    {
        if (_langToggleLabel != null)
            _langToggleLabel.text = GameLocalization.IsThai ? "ภาษา: ไทย ⇄ EN" : "Lang: EN ⇄ ไทย";
    }

    // ------------------------------------------------------------------ Build Full-Screen AAA Dark Fantasy UI

    private void EnsureShowcaseBuilt()
    {
        if (_showcaseRoot != null || popupRoot == null) return;

        // ซ่อนพาเนลเก่าของ Prefab เพื่อแสดง Showcase เต็มจอแทน (ยังคง Prefab refs เดิมครบ)
        for (int i = 0; i < popupRoot.transform.childCount; i++)
            popupRoot.transform.GetChild(i).gameObject.SetActive(false);

        BuildProceduralSprites();

        var rootGo = new GameObject("DarkFantasyShowcaseRoot", typeof(RectTransform));
        rootGo.transform.SetParent(popupRoot.transform, false);
        _showcaseRoot = rootGo;
        Stretch((RectTransform)rootGo.transform, 0f);

        // 1. พื้นหลังเรเดียนท์บรอนซ์เข้มเรืองแสงกลางจอ + ลายหนัง Grimoire_BgLeatherTile อ่อนๆ เพิ่มผิวสัมผัส
        var bgImg = MakeImage(rootGo.transform, "AtmosphericBackdrop", Color.white);
        bgImg.sprite = _radialBackdropSprite;
        bgImg.raycastTarget = true;
        Stretch(bgImg.rectTransform, 0f);

        Sprite leatherTile = GrimoireTheme.GetBgLeatherTileSprite();
        if (leatherTile != null)
        {
            var leatherImg = MakeImage(rootGo.transform, "LeatherGrainOverlay", new Color(0.55f, 0.44f, 0.34f, 0.14f));
            leatherImg.sprite = leatherTile;
            leatherImg.type = Image.Type.Tiled;
            leatherImg.raycastTarget = false;
            Stretch(leatherImg.rectTransform, 0f);
        }

        // 2. วงแหวนเวท 3 ชั้นหมุนสวนทางด้านหลังฮีโร่ 3D (Runic Astrolabe + RadialWheel + CompassRose)
        var astroImg = MakeImage(rootGo.transform, "ArcaneAstrolabeOuter", new Color(0.95f, 0.80f, 0.45f, 0.30f));
        astroImg.sprite = _astrolabeSprite;
        astroImg.raycastTarget = false;
        _astrolabeRect = astroImg.rectTransform;
        _astrolabeRect.anchorMin = _astrolabeRect.anchorMax = _astrolabeRect.pivot = new Vector2(0.5f, 0.5f);
        _astrolabeRect.anchoredPosition = new Vector2(-12f, -12f);
        _astrolabeRect.sizeDelta = new Vector2(840f, 840f);

        Sprite wheelSp = GrimoireTheme.GetRadialWheelSprite();
        if (wheelSp != null)
        {
            var wheelImg = MakeImage(rootGo.transform, "GrimoireRadialWheelMid", new Color(0.95f, 0.78f, 0.46f, 0.13f));
            wheelImg.sprite = wheelSp;
            wheelImg.preserveAspect = true;
            wheelImg.raycastTarget = false;
            _radialWheelRect = wheelImg.rectTransform;
            _radialWheelRect.anchorMin = _radialWheelRect.anchorMax = _radialWheelRect.pivot = new Vector2(0.5f, 0.5f);
            _radialWheelRect.anchoredPosition = new Vector2(-12f, -12f);
            _radialWheelRect.sizeDelta = new Vector2(540f, 540f);
        }

        Sprite compassSp = GrimoireTheme.GetCompassRoseSprite();
        if (compassSp != null)
        {
            var compImg = MakeImage(rootGo.transform, "GrimoireCompassRoseInner", new Color(1.0f, 0.86f, 0.56f, 0.18f));
            compImg.sprite = compassSp;
            compImg.preserveAspect = true;
            compImg.raycastTarget = false;
            _compassRoseRect = compImg.rectTransform;
            _compassRoseRect.anchorMin = _compassRoseRect.anchorMax = _compassRoseRect.pivot = new Vector2(0.5f, 0.5f);
            _compassRoseRect.anchoredPosition = new Vector2(-12f, -12f);
            _compassRoseRect.sizeDelta = new Vector2(360f, 360f);
        }

        // 2.5 ละอองทองเรืองแสงลอยขึ้นช้าๆ สร้างบรรยากาศเวทมนตร์ด้านหลังตัวละคร
        BuildFloatingDustMotes(rootGo.transform);

        // แสงสะท้อนพื้นอ่อนๆ ใต้เท้าฮีโร่
        var floorGlow = MakeImage(rootGo.transform, "FloorSpotlight", new Color(0.94f, 0.74f, 0.38f, 0.26f));
        floorGlow.sprite = _floorGlowSprite;
        floorGlow.raycastTarget = false;
        _heroStageFloorGlow = floorGlow.gameObject;
        var fgrt = floorGlow.rectTransform;
        fgrt.anchorMin = fgrt.anchorMax = fgrt.pivot = new Vector2(0.5f, 0.5f);
        fgrt.anchoredPosition = new Vector2(-12f, -412f);
        fgrt.sizeDelta = new Vector2(500f, 116f);

        // 3. เวทีฮีโร่ 3D เต็มตัวพื้นใสตรงกลาง (ลากเมาส์หมุน 360° ได้อิสระ!)
        var heroGo = new GameObject("Center3DHeroStage", typeof(RectTransform), typeof(CanvasRenderer), typeof(RawImage));
        heroGo.transform.SetParent(rootGo.transform, false);
        _center3DRawImage = heroGo.GetComponent<RawImage>();
        _center3DRawImage.color = Color.white;
        _center3DRawImage.raycastTarget = true;
        var hrt = (RectTransform)heroGo.transform;
        hrt.anchorMin = hrt.anchorMax = hrt.pivot = new Vector2(0.5f, 0.5f);
        hrt.anchoredPosition = new Vector2(-12f, -18f);
        hrt.sizeDelta = new Vector2(675f, 900f);

        // แถบหมุนตัวละคร 360° ด้านล่างเวที (ปุ่ม Grimoire_ArrowLeft + ข้อความ + Grimoire_ArrowRight)
        BuildCenterRotationControls(rootGo.transform);

        // 4. แถบหัวข้อด้านบนแบบเรียบหรู (Top Navigation Bar)
        BuildTopHeaderBar(rootGo.transform);

        // 5. คอลัมน์ซ้าย: ไอคอนกรองกดได้ + กริด Portrait 3x2 + ช่องตั้งชื่อโปรไฟล์
        BuildLeftRosterColumn(rootGo.transform);

        // 6. คอลัมน์ขวา: การ์ดข้อมูลตัวละครวาดมือขอบทองสลักลาย (Ornate Character Sheet Card)
        BuildRightCharacterCard(rootGo.transform);

        // 6.2 แท็บแต่งหน้าตาตัวละคร 3D (Customize Face: ทรงผม ดวงตา คิ้ว จมูก หนวดเครา หู)
        BuildFaceCustomizerCard(rootGo.transform);

        // 6.5 แท็บ Edit Profile: หน้าแก้ไขชื่อโปรไฟล์บัญชี + เลือกรูปแนวตั้ง 10 แบบ (สไตล์ Assassin's Creed + Grimoire)
        BuildAccountProfileView(rootGo.transform);

        // 7. แถบปุ่มดำเนินการด้านล่าง (Bottom Action Bar)
        BuildBottomActionBar(rootGo.transform);

        // 8. Tooltip สกิล (สร้างหลังสุดเพื่อให้ลอยทับทุกอย่าง)
        BuildSkillTooltip(rootGo.transform);
    }

    private void BuildFloatingDustMotes(Transform parent)
    {
        var layer = new GameObject("GoldenDustMotes", typeof(RectTransform));
        layer.transform.SetParent(parent, false);
        var lrt = (RectTransform)layer.transform;
        lrt.anchorMin = lrt.anchorMax = lrt.pivot = new Vector2(0.5f, 0.5f);
        lrt.anchoredPosition = new Vector2(-12f, 0f);
        lrt.sizeDelta = new Vector2(680f, 800f);

        for (int i = 0; i < FloatingMoteCount; i++)
        {
            float t = i / (float)FloatingMoteCount;
            float baseX = Mathf.Lerp(-260f, 260f, (i * 0.6180339f) % 1f);
            float startY = Mathf.Lerp(-380f, 380f, t);
            float sz = 5f + (i % 4) * 2.2f;

            var img = MakeImage(lrt, $"Mote_{i}", new Color(1f, 0.86f, 0.48f, 0.28f));
            img.sprite = _floorGlowSprite;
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
                speed = 16f + (i % 5) * 6.5f,
                phase = i * 1.37f,
                swayAmp = 14f + (i % 3) * 10f,
                maxAlpha = 0.24f + (i % 4) * 0.08f
            };
        }
    }

    private void BuildCenterRotationControls(Transform parent)
    {
        var bar = new GameObject("CenterRotateControls", typeof(RectTransform));
        bar.transform.SetParent(parent, false);
        _centerRotateControls = bar;
        var brt = (RectTransform)bar.transform;
        brt.anchorMin = brt.anchorMax = brt.pivot = new Vector2(0.5f, 0f);
        brt.anchoredPosition = new Vector2(-12f, 36f);
        brt.sizeDelta = new Vector2(360f, 32f);

        BuildRotateArrowButton(brt, "RotateLeftBtn", -148f, GrimoireTheme.GetArrowLeft(), () => OnClickRotateHero(65f));

        _dragHintText = MakeText(brt, "DragHint", "", 12, FontStyle.Italic, TextAnchor.MiddleCenter,
            new Color(0.88f, 0.78f, 0.58f, 0.84f));
        var dhrt = _dragHintText.rectTransform;
        dhrt.anchorMin = dhrt.anchorMax = dhrt.pivot = new Vector2(0.5f, 0.5f);
        dhrt.anchoredPosition = Vector2.zero;
        dhrt.sizeDelta = new Vector2(246f, 24f);

        BuildRotateArrowButton(brt, "RotateRightBtn", 148f, GrimoireTheme.GetArrowRight(), () => OnClickRotateHero(-65f));
    }

    private void BuildRotateArrowButton(Transform parent, string name, float offsetX, Sprite arrowSprite, UnityEngine.Events.UnityAction onClick)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Button));
        go.transform.SetParent(parent, false);
        var rt = (RectTransform)go.transform;
        rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
        rt.anchoredPosition = new Vector2(offsetX, 0f);
        rt.sizeDelta = new Vector2(30f, 30f);

        var img = go.GetComponent<Image>();
        if (arrowSprite != null)
        {
            img.sprite = arrowSprite;
            img.preserveAspect = true;
            img.color = new Color(0.96f, 0.86f, 0.64f, 0.90f);
        }
        else
        {
            img.color = GoldAntique;
        }

        var btn = go.GetComponent<Button>();
        btn.targetGraphic = img;
        var colors = btn.colors;
        colors.normalColor = new Color(0.92f, 0.84f, 0.66f, 0.86f);
        colors.highlightedColor = Color.white;
        colors.pressedColor = GoldBright;
        btn.colors = colors;
        btn.onClick.AddListener(onClick);
    }

    private void BuildTopHeaderBar(Transform parent)
    {
        var bar = new GameObject("TopHeaderBar", typeof(RectTransform));
        bar.transform.SetParent(parent, false);
        var brt = (RectTransform)bar.transform;
        brt.anchorMin = new Vector2(0f, 1f);
        brt.anchorMax = new Vector2(1f, 1f);
        brt.pivot = new Vector2(0.5f, 1f);
        brt.anchoredPosition = Vector2.zero;
        brt.sizeDelta = new Vector2(0f, 78f);

        // เส้นทองบางๆ พาดยาวด้านล่างแถบหัวข้อ
        var line = MakeImage(brt, "HeaderHairline", new Color(0.82f, 0.68f, 0.40f, 0.24f));
        line.raycastTarget = false;
        var lrt = line.rectTransform;
        lrt.anchorMin = new Vector2(0.05f, 0f);
        lrt.anchorMax = new Vector2(0.95f, 0f);
        lrt.pivot = new Vector2(0.5f, 0f);
        lrt.sizeDelta = new Vector2(0f, 1.5f);

        // แท็บที่ 1: Characters & Profiles
        BuildHeaderTab(brt, "TabProfiles", -330f, () =>
        {
            if (_isSavingAccountProfile) return;
            if (_inCreateMode || _inFaceCustomizeMode || _inAccountProfileEditMode)
            {
                GameAudioManager.Play(GameSfxCue.UiClick);
                SwitchToProfileMode();
            }
        }, out _tabProfilesText, out _tabProfilesDecor);

        // แท็บที่ 2: Create New Hero
        BuildHeaderTab(brt, "TabCreate", -110f, () =>
        {
            if (_isSavingAccountProfile) return;
            if (!_inCreateMode || _inFaceCustomizeMode || _inAccountProfileEditMode)
            {
                int free = FindFirstEmptyProfileSlot();
                if (free >= 0)
                {
                    GameAudioManager.Play(GameSfxCue.UiClick);
                    ShowCreateProfileView(free);
                }
                else
                {
                    if (_inAccountProfileEditMode || _inFaceCustomizeMode) SwitchToProfileMode();
                    GameAudioManager.Play(GameSfxCue.Warning);
                    SetErrorText(GameLocalization.T(
                        "All 3 profile slots are full. Delete a slot first to create a new hero.",
                        "โปรไฟล์เต็มทั้ง 3 ช่องแล้ว กรุณาลบโปรไฟล์เก่าก่อนสร้างใหม่"));
                }
            }
        }, out _tabCreateText, out _tabCreateDecor);

        // แท็บที่ 3: Customize Face (แต่งหน้าตาทรงผมตัวละคร 3D สด!)
        BuildHeaderTab(brt, "TabCustomizeFace", 110f, () =>
        {
            if (_isSavingAccountProfile) return;
            if (!_inFaceCustomizeMode)
            {
                GameAudioManager.Play(GameSfxCue.UiClick);
                SwitchToFaceCustomizeMode();
            }
        }, out _tabCustomizeFaceText, out _tabCustomizeFaceDecor);

        // แท็บที่ 4: Edit Profile (แก้ไขชื่อโปรไฟล์บัญชี + เลือกรูปโปรไฟล์แนวตั้ง 10 แบบ)
        BuildHeaderTab(brt, "TabEditProfile", 330f, () =>
        {
            if (_isSavingAccountProfile) return;
            if (!_inAccountProfileEditMode)
            {
                GameAudioManager.Play(GameSfxCue.UiClick);
                SwitchToAccountProfileMode();
            }
        }, out _tabEditProfileText, out _tabEditProfileDecor);

        // ปุ่มสลับภาษา ไทย/อังกฤษ มุมขวาบน (ใช้ปุ่มไม้วาดมือ 4 สถานะแท้ของ Grimoire)
        var langGo = new GameObject("LangToggleBtn", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Button));
        langGo.transform.SetParent(brt, false);
        var lgRt = (RectTransform)langGo.transform;
        lgRt.anchorMin = lgRt.anchorMax = lgRt.pivot = new Vector2(1f, 0.5f);
        lgRt.anchoredPosition = new Vector2(-52f, 0f);
        lgRt.sizeDelta = new Vector2(158f, 38f);

        var lgImg = langGo.GetComponent<Image>();
        var lgBtn = langGo.GetComponent<Button>();
        GrimoireTheme.ApplySpriteSwapWoodButton(lgBtn, lgImg);
        lgBtn.onClick.AddListener(() =>
        {
            GameAudioManager.Play(GameSfxCue.UiClick);
            GameLocalization.SetLanguage(GameLocalization.IsThai ? GameLanguage.English : GameLanguage.Thai);
        });

        _langToggleLabel = MakeText(lgRt, "Label", "Lang: EN ⇄ ไทย", 12, FontStyle.Bold, TextAnchor.MiddleCenter, GoldBright);
        Stretch(_langToggleLabel.rectTransform, 4f);
        UITheme.AddOutline(_langToggleLabel.gameObject);

        // ปุ่มกลับหน้า Lobby มุมซ้ายบน (แสดงเฉพาะตอนเปิดจากปุ่ม EDIT ในฉาก Lobby)
        var backGo = new GameObject("LobbyBackBtn", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Button));
        backGo.transform.SetParent(brt, false);
        var bkRt = (RectTransform)backGo.transform;
        bkRt.anchorMin = bkRt.anchorMax = bkRt.pivot = new Vector2(0f, 0.5f);
        bkRt.anchoredPosition = new Vector2(52f, 0f);
        bkRt.sizeDelta = new Vector2(188f, 38f);

        var bkImg = backGo.GetComponent<Image>();
        _lobbyBackBtn = backGo.GetComponent<Button>();
        GrimoireTheme.ApplySpriteSwapWoodButton(_lobbyBackBtn, bkImg);
        _lobbyBackBtn.onClick.AddListener(() =>
        {
            if (_isSavingAccountProfile) return;
            GameAudioManager.Play(GameSfxCue.UiClose);
            ClosePopup();
        });

        _lobbyBackLabel = MakeText(bkRt, "Label", "← Back to Lobby", 12, FontStyle.Bold, TextAnchor.MiddleCenter, GoldBright);
        Stretch(_lobbyBackLabel.rectTransform, 4f);
        UITheme.AddOutline(_lobbyBackLabel.gameObject);
        backGo.SetActive(_lobbyEditMode);
    }

    private void BuildHeaderTab(Transform parent, string name, float offsetX, UnityEngine.Events.UnityAction onClick,
        out Text labelText, out GameObject activeDecor)
    {
        var tabGo = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Button));
        tabGo.transform.SetParent(parent, false);
        var trt = (RectTransform)tabGo.transform;
        trt.anchorMin = trt.anchorMax = trt.pivot = new Vector2(0.5f, 0.5f);
        trt.anchoredPosition = new Vector2(offsetX, 0f);
        trt.sizeDelta = new Vector2(216f, 54f);
        tabGo.GetComponent<Image>().color = new Color(0f, 0f, 0f, 0.004f);
        var btn = tabGo.GetComponent<Button>();
        btn.transition = Selectable.Transition.None;
        btn.onClick.AddListener(onClick);

        labelText = MakeText(trt, "Label", "", 16, FontStyle.Bold, TextAnchor.MiddleCenter, GoldBright);
        Stretch(labelText.rectTransform, 4f);
        UITheme.AddOutline(labelText.gameObject);

        // ชุดตกแต่งแท็บที่ถูกเลือก: เส้นคั่นลายทอง Grimoire_DividerGold กึ่งกลางเป๊ะ + ตราดาว Grimoire_IconLevelStar
        var decorGo = new GameObject("ActiveDecor", typeof(RectTransform));
        decorGo.transform.SetParent(trt, false);
        Stretch((RectTransform)decorGo.transform, 0f);
        activeDecor = decorGo;

        Sprite divSp = GrimoireTheme.GetDividerGoldSprite();
        var underline = MakeImage(decorGo.transform, "GoldDivider", GoldBright);
        underline.raycastTarget = false;
        var urt = underline.rectTransform;
        urt.anchorMin = urt.anchorMax = urt.pivot = new Vector2(0.5f, 0f);
        if (divSp != null)
        {
            underline.sprite = divSp;
            underline.preserveAspect = true;
            underline.color = new Color(1f, 0.90f, 0.62f, 0.96f);
            urt.anchoredPosition = new Vector2(0f, -15f);
            urt.sizeDelta = new Vector2(204f, 20f);
        }
        else
        {
            urt.anchoredPosition = new Vector2(0f, -12f);
            urt.sizeDelta = new Vector2(166f, 2.5f);
        }

        Sprite starSp = GrimoireTheme.GetIconLevelStar();
        var crest = MakeImage(decorGo.transform, "TabStar", GoldBright);
        crest.sprite = starSp != null ? starSp : HudIcons.GetSprite("diamond");
        crest.preserveAspect = true;
        crest.raycastTarget = false;
        var drt = crest.rectTransform;
        drt.anchorMin = drt.anchorMax = drt.pivot = new Vector2(0.5f, 1f);
        drt.anchoredPosition = new Vector2(0f, 6f);
        drt.sizeDelta = starSp != null ? new Vector2(18f, 18f) : new Vector2(10f, 10f);
    }

    private void BuildLeftRosterColumn(Transform parent)
    {
        var col = new GameObject("LeftRosterColumn", typeof(RectTransform));
        col.transform.SetParent(parent, false);
        _leftRosterColumn = col;
        var crt = (RectTransform)col.transform;
        crt.anchorMin = crt.anchorMax = crt.pivot = new Vector2(0f, 1f);
        crt.anchoredPosition = new Vector2(40f, -118f);
        crt.sizeDelta = new Vector2(486f, 780f);

        // 1. แถบปุ่มกรองแนวตั้งฝั่งซ้ายสุด (กดได้จริง: Profiles / Aurelia / Elara ด้วยไอคอนวาดมือ Grimoire)
        Sprite[] sideSprites =
        {
            GrimoireTheme.GetFilterAll(),
            GrimoireTheme.GetFilterWeapons(),
            GrimoireTheme.GetFilterScroll()
        };
        Sprite slotBronze = GrimoireTheme.GetSlotBronzeSprite();
        for (int s = 0; s < 3; s++)
        {
            int capturedSide = s;
            var btnGo = new GameObject($"SideFilterBtn_{s}", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Button));
            btnGo.transform.SetParent(crt, false);
            var brt = (RectTransform)btnGo.transform;
            brt.anchorMin = brt.anchorMax = brt.pivot = new Vector2(0f, 1f);
            brt.anchoredPosition = new Vector2(0f, -38f - s * 56f);
            brt.sizeDelta = new Vector2(40f, 40f);

            var bgImg = btnGo.GetComponent<Image>();
            if (slotBronze != null)
                GrimoireTheme.ApplySliced(bgImg, slotBronze, Color.white);
            else
                bgImg.color = SlotBgDark;

            var btn = btnGo.GetComponent<Button>();
            btn.targetGraphic = bgImg;
            btn.onClick.AddListener(() => OnClickSidebarFilter(capturedSide));
            _sidebarSlotBgs[s] = bgImg;

            var iconImg = MakeImage(brt, "Icon", Color.white);
            iconImg.sprite = sideSprites[s];
            iconImg.preserveAspect = true;
            iconImg.raycastTarget = false;
            Stretch(iconImg.rectTransform, 7f);
            _sidebarIcons[s] = iconImg;
        }

        // หัวข้อย่อยเหนือกริด
        _leftSectionTitle = MakeText(crt, "LeftTitle", "", 13, FontStyle.Bold, TextAnchor.MiddleLeft, GoldAntique);
        PlaceTopLeft(_leftSectionTitle.rectTransform, 56f, 0f, 420f, 26f);

        // 2. กริดภาพ Portrait 3x2 (ขนาด 128x148 กรอบคมบางสะอาด ไม่บังตัวหนังสือและไม่มีพิกเซลล้น)
        const float tileW = 128f;
        const float tileH = 148f;
        const float gapX = 14f;
        const float gapY = 16f;

        for (int i = 0; i < 6; i++)
        {
            int captured = i;
            int colIdx = i % 3;
            int rowIdx = i / 3;
            float tx = 56f + colIdx * (tileW + gapX);
            float ty = 36f + rowIdx * (tileH + gapY);

            var tileRoot = new GameObject($"PortraitTile_{i}", typeof(RectTransform));
            tileRoot.transform.SetParent(crt, false);
            var trt = (RectTransform)tileRoot.transform;
            PlaceTopLeft(trt, tx, ty, tileW, tileH);

            // แสงขอบทองเรืองนุ่มๆ ด้านนอกเมื่อถูกเลือก
            var glowImg = MakeImage(trt, "OuterGlow", new Color(1.0f, 0.80f, 0.34f, 0.42f));
            glowImg.sprite = _floorGlowSprite;
            glowImg.raycastTarget = false;
            Stretch(glowImg.rectTransform, -10f);

            // แผ่นพื้นหลังช่องสล็อตวาดมือ (Grimoire_SlotGold / Grimoire_SlotBronze)
            var backingImg = MakeImage(trt, "SlotBacking", SlotBgDark);
            if (slotBronze != null) GrimoireTheme.ApplySliced(backingImg, slotBronze, Color.white);
            Stretch(backingImg.rectTransform, 0f);
            var btn = backingImg.gameObject.AddComponent<Button>();
            btn.targetGraphic = backingImg;
            btn.onClick.AddListener(() => OnClickGridTile(captured));

            // พื้นหลังสีบรอนซ์เข้มด้านในให้ภาพ Portrait 3D พื้นใสกลมกลืนสนิท
            var portraitBg = MakeImage(backingImg.transform, "PortraitBackdrop", new Color(0.10f, 0.085f, 0.068f, 0.96f));
            portraitBg.raycastTarget = false;
            Stretch(portraitBg.rectTransform, 5f);

            // ภาพ Portrait 3D สี่เหลี่ยมแบบพื้นใส (RGBA32)
            var rawGo = new GameObject("Portrait3D", typeof(RectTransform), typeof(CanvasRenderer), typeof(RawImage));
            rawGo.transform.SetParent(backingImg.transform, false);
            var rawImg = rawGo.GetComponent<RawImage>();
            rawImg.raycastTarget = false;
            Stretch((RectTransform)rawGo.transform, 5f);

            // ภาพเงา Avatar แฟนตาซีสำหรับช่อง Locked
            var silImg = MakeImage(backingImg.transform, "Silhouette", new Color(0.22f, 0.19f, 0.17f, 0.58f));
            silImg.raycastTarget = false;
            Stretch(silImg.rectTransform, 5f);

            var silScrim = MakeImage(backingImg.transform, "SilhouetteScrim", new Color(0.04f, 0.03f, 0.025f, 0.54f));
            silScrim.raycastTarget = false;
            Stretch(silScrim.rectTransform, 5f);
            silScrim.gameObject.SetActive(false);

            // แถบไล่เงาเนียนด้านล่างสำหรับ "Level X" (โปร่งใสบน -> เข้มล่าง ไม่ตัดหน้าฮีโร่แข็งๆ)
            var footer = MakeImage(backingImg.transform, "LevelFooter", Color.white);
            footer.sprite = _bottomFadeSprite;
            footer.raycastTarget = false;
            var frt = footer.rectTransform;
            frt.anchorMin = new Vector2(0f, 0f);
            frt.anchorMax = new Vector2(1f, 0f);
            frt.pivot = new Vector2(0.5f, 0f);
            frt.offsetMin = new Vector2(5f, 5f);
            frt.offsetMax = new Vector2(-5f, 50f);

            var lvlCap = MakeText(frt, "LvlCaption", "Level", 10, FontStyle.Normal, TextAnchor.UpperLeft, MutedGoldText);
            PlaceTopLeft(lvlCap.rectTransform, 8f, 6f, 92f, 14f);
            UITheme.AddOutline(lvlCap.gameObject);

            var lvlNum = MakeText(frt, "LvlNum", "1", 18, FontStyle.Bold, TextAnchor.LowerLeft, IvoryText);
            PlaceTopLeft(lvlNum.rectTransform, 8f, 18f, 96f, 23f);
            UITheme.AddOutline(lvlNum.gameObject);

            // แถบไล่เงาเนียนด้านบนสำหรับชื่อโปรไฟล์/ช่อง SLOT
            var topBg = MakeImage(backingImg.transform, "TopTagBg", Color.white);
            topBg.sprite = _topFadeSprite;
            topBg.raycastTarget = false;
            var tbrt = topBg.rectTransform;
            tbrt.anchorMin = new Vector2(0f, 1f);
            tbrt.anchorMax = new Vector2(1f, 1f);
            tbrt.pivot = new Vector2(0.5f, 1f);
            tbrt.offsetMin = new Vector2(5f, -30f);
            tbrt.offsetMax = new Vector2(-5f, -5f);

            var topTxt = MakeText(tbrt, "TopBadge", "", 11, FontStyle.Bold, TextAnchor.MiddleLeft, IvoryText);
            topTxt.rectTransform.anchorMin = Vector2.zero;
            topTxt.rectTransform.anchorMax = Vector2.one;
            topTxt.rectTransform.offsetMin = new Vector2(7f, 3f);
            topTxt.rectTransform.offsetMax = new Vector2(-6f, -1f);
            UITheme.AddOutline(topTxt.gameObject);

            // ข้อความกลางช่องว่าง ("+ NEW" / "LOCKED")
            var emptyTxt = MakeText(backingImg.transform, "EmptyTxt", "", 14, FontStyle.Bold, TextAnchor.MiddleCenter, MutedGoldText);
            Stretch(emptyTxt.rectTransform, 8f);
            UITheme.AddOutline(emptyTxt.gameObject);

            // กรอบบางคมกริบทับขอบนอกสุด (ไม่กินพื้นที่ข้อความและไม่มีพิกเซลขยะ)
            var frameOverlay = MakeImage(trt, "SelectionFrameOverlay", Color.white);
            frameOverlay.raycastTarget = false;
            Stretch(frameOverlay.rectTransform, 0f);

            _gridTiles[i] = new GridTileUI
            {
                root = tileRoot,
                button = btn,
                outerGlow = glowImg,
                backingImg = backingImg,
                portraitBackdrop = portraitBg,
                frameOverlayImg = frameOverlay,
                portraitRaw = rawImg,
                silhouetteIcon = silImg,
                silhouetteScrim = silScrim,
                levelFooter = footer.gameObject,
                levelCaptionText = lvlCap,
                levelNumberText = lvlNum,
                topTagBg = topBg.gameObject,
                topBadgeText = topTxt,
                centerEmptyText = emptyTxt
            };
        }

        // 3. กติกาและข้อความ Error ด้านล่างกริด (การตั้งชื่อผู้เล่นรวมไว้ที่แท็บ Edit Profile หน้าเดียว)
        _leftRuleText = MakeText(crt, "RuleNote", "", 12, FontStyle.Italic, TextAnchor.UpperLeft, new Color(0.78f, 0.72f, 0.60f, 0.82f));
        _leftRuleText.horizontalOverflow = HorizontalWrapMode.Wrap;
        PlaceTopLeft(_leftRuleText.rectTransform, 56f, 376f, 412f, 52f);

        _leftErrorText = MakeText(crt, "ErrorText", "", 13, FontStyle.Bold, TextAnchor.UpperLeft, new Color(1f, 0.45f, 0.36f, 1f));
        _leftErrorText.horizontalOverflow = HorizontalWrapMode.Wrap;
        PlaceTopLeft(_leftErrorText.rectTransform, 56f, 434f, 412f, 52f);
        _leftErrorText.gameObject.SetActive(false);
    }

    private void BuildRightCharacterCard(Transform parent)
    {
        // การ์ดข้อมูลตัวละครวาดมือ Grimoire_TooltipDark (มีมุมทองเหลืองสลักลายในตัว 4 มุม เรียบเนียนไม่ล้นขอบ)
        var card = MakeImage(parent, "RightCharacterSheetCard", CardBgDark);
        _rightCharacterCard = card.gameObject;
        Sprite cardPlaque = GrimoireTheme.GetTooltipDarkSprite();
        if (cardPlaque != null)
            GrimoireTheme.ApplySliced(card, cardPlaque, CardPaintedTint);
        card.raycastTarget = true;
        var crt = card.rectTransform;
        crt.anchorMin = crt.anchorMax = crt.pivot = new Vector2(1f, 1f);
        crt.anchoredPosition = new Vector2(-50f, -122f);
        crt.sizeDelta = new Vector2(474f, 774f);
        UITheme.AddShadow(card.gameObject, 6f);

        // ตราคลาสทรงกลมด้านบนกึ่งกลาง: จัดศูนย์กลางตรงรูวงกลมของ Grimoire_AvatarRing เป๊ะ (normYFromTop = 0.3885) + Mask วงกลมไร้กรอบสี่เหลี่ยม!
        var crestHolder = new GameObject("TopCrestMedallion", typeof(RectTransform));
        crestHolder.transform.SetParent(crt, false);
        var chRt = (RectTransform)crestHolder.transform;
        chRt.anchorMin = chRt.anchorMax = chRt.pivot = new Vector2(0.5f, 1f);
        chRt.anchoredPosition = new Vector2(0f, 44f);
        chRt.sizeDelta = new Vector2(96f, 113f);

        var maskCircleGo = new GameObject("CrestMaskCircle", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Mask));
        maskCircleGo.transform.SetParent(chRt, false);
        var mcImg = maskCircleGo.GetComponent<Image>();
        mcImg.sprite = _circleFillSprite;
        mcImg.color = new Color(0.08f, 0.068f, 0.056f, 1f);
        mcImg.raycastTarget = false;
        var maskComp = maskCircleGo.GetComponent<Mask>();
        maskComp.showMaskGraphic = true;
        var mcRt = (RectTransform)maskCircleGo.transform;
        mcRt.anchorMin = mcRt.anchorMax = mcRt.pivot = new Vector2(0.5f, 0.5f);
        mcRt.anchoredPosition = new Vector2(0f, 12.5f);
        mcRt.sizeDelta = new Vector2(68f, 68f);

        _crestIconImage = MakeImage(mcRt, "CrestIcon", Color.white);
        _crestIconImage.preserveAspect = true;
        _crestIconImage.raycastTarget = false;
        var ciRt = _crestIconImage.rectTransform;
        ciRt.anchorMin = ciRt.anchorMax = ciRt.pivot = new Vector2(0.5f, 0.5f);
        ciRt.anchoredPosition = Vector2.zero;
        ciRt.sizeDelta = new Vector2(44f, 44f);

        Sprite avatarRingSp = GrimoireTheme.GetAvatarRingSprite();
        if (avatarRingSp != null)
        {
            var ringImg = MakeImage(chRt, "GrimoireAvatarRing", Color.white);
            ringImg.sprite = avatarRingSp;
            ringImg.preserveAspect = true;
            ringImg.raycastTarget = false;
            Stretch(ringImg.rectTransform, 0f);
        }

        // ชื่อฮีโร่ / โปรไฟล์ + คำโปรย Lore
        _cardHeroNameText = MakeText(crt, "HeroName", "Aurelia", 24, FontStyle.Bold, TextAnchor.MiddleCenter, IvoryText);
        PlaceTopLeft(_cardHeroNameText.rectTransform, 24f, 58f, 426f, 34f);
        UITheme.AddOutline(_cardHeroNameText.gameObject);

        _cardLoreText = MakeText(crt, "HeroLore", "", 12, FontStyle.Italic, TextAnchor.UpperCenter, MutedGoldText);
        _cardLoreText.horizontalOverflow = HorizontalWrapMode.Wrap;
        _cardLoreText.lineSpacing = 1.18f;
        PlaceTopLeft(_cardLoreText.rectTransform, 30f, 96f, 414f, 54f);

        // แถบ Level X / 30 + หลอด EXP ในกรอบวาดมือ Grimoire_CastBarFrame (center โปร่งใส 100%)
        _cardLevelLeftText = MakeText(crt, "LevelLeft", "Level 1 / 30", 16, FontStyle.Bold, TextAnchor.MiddleLeft, IvoryText);
        _cardLevelLeftText.supportRichText = true;
        PlaceTopLeft(_cardLevelLeftText.rectTransform, 30f, 154f, 210f, 24f);

        _cardExpRightText = MakeText(crt, "ExpRight", "0 / 120 EXP", 12, FontStyle.Normal, TextAnchor.MiddleRight, MutedGoldText);
        PlaceTopLeft(_cardExpRightText.rectTransform, 244f, 156f, 200f, 22f);

        var expBox = new GameObject("ExpBarBox", typeof(RectTransform));
        expBox.transform.SetParent(crt, false);
        PlaceTopLeft((RectTransform)expBox.transform, 30f, 181f, 414f, 18f);

        var expTrack = MakeImage(expBox.transform, "ExpTrack", new Color(0.14f, 0.11f, 0.08f, 0.88f));
        expTrack.raycastTarget = false;
        var etRt = expTrack.rectTransform;
        etRt.anchorMin = Vector2.zero;
        etRt.anchorMax = Vector2.one;
        etRt.offsetMin = new Vector2(10f, 5f);
        etRt.offsetMax = new Vector2(-10f, -5f);

        _cardExpFill = MakeImage(expTrack.transform, "ExpFill", GoldBright);
        _cardExpFill.sprite = UITheme.GetFillSprite();
        _cardExpFill.raycastTarget = false;
        _cardExpFill.rectTransform.anchorMin = Vector2.zero;
        _cardExpFill.rectTransform.anchorMax = new Vector2(0.1f, 1f);
        _cardExpFill.rectTransform.offsetMin = Vector2.zero;
        _cardExpFill.rectTransform.offsetMax = Vector2.zero;

        Sprite castFrame = GrimoireTheme.GetCastBarFrameSprite();
        if (castFrame != null)
        {
            var barFrame = MakeImage(expBox.transform, "CastBarFrameOverlay", Color.white);
            GrimoireTheme.ApplySliced(barFrame, castFrame, new Color(0.98f, 0.90f, 0.74f, 0.96f));
            barFrame.raycastTarget = false;
            Stretch(barFrame.rectTransform, 0f);
        }

        // ตารางค่าพลัง 6 แถว พร้อมไอคอนวาดมือ Grimoire (18x18) ด้านซ้ายทุกแถว
        float statStartY = 208f;
        float statRowH = 33f;
        for (int i = 0; i < 6; i++)
        {
            float y = statStartY + i * statRowH;

            var iconImg = MakeImage(crt, $"StatIcon_{i}", Color.white);
            iconImg.preserveAspect = true;
            iconImg.raycastTarget = false;
            PlaceTopLeft(iconImg.rectTransform, 30f, y + 5f, 18f, 18f);
            _statIcons[i] = iconImg;

            _statKeys[i] = MakeText(crt, $"StatKey_{i}", "", 13, FontStyle.Normal, TextAnchor.MiddleLeft, MutedGoldText);
            PlaceTopLeft(_statKeys[i].rectTransform, 54f, y, 152f, 28f);

            _statValues[i] = MakeText(crt, $"StatVal_{i}", "", 14, FontStyle.Bold, TextAnchor.MiddleRight, IvoryText);
            PlaceTopLeft(_statValues[i].rectTransform, 206f, y, 238f, 28f);

            if (i < 5)
            {
                var sep = MakeImage(crt, $"StatSep_{i}", new Color(0.78f, 0.64f, 0.36f, 0.16f));
                sep.raycastTarget = false;
                PlaceTopLeft(sep.rectTransform, 30f, y + 30f, 414f, 1f);
            }
        }

        // เส้นคั่นลายทองวาดมือ Grimoire_DividerGold กึ่งกลางเป๊ะ (pivot.x = 0.5!) ก่อนส่วน Attributes
        PlaceOrnateDivider(crt, "DivAbilities", 412f);

        // เหรียญสเตตัสทรงกลมแท้ 4 ช่อง (STR / VIT / END / AGI — คมชัดแบบเรฟ Gandalf)
        _abilitiesHeaderText = MakeText(crt, "AbilitiesHeader", "Attributes", 13, FontStyle.Bold, TextAnchor.MiddleCenter, GoldBright);
        PlaceTopLeft(_abilitiesHeaderText.rectTransform, 30f, 434f, 414f, 22f);

        const float orbSize = 78f;
        const float orbGap = 22f;
        float orbStartX = (474f - (orbSize * 4f + orbGap * 3f)) * 0.5f;
        for (int i = 0; i < 4; i++)
        {
            var orb = MakeImage(crt, $"AbilityOrb_{i}", Color.white);
            orb.sprite = _ringMedallionSprite;
            orb.preserveAspect = true;
            orb.raycastTarget = false;
            PlaceTopLeft(orb.rectTransform, orbStartX + i * (orbSize + orbGap), 462f, orbSize, orbSize);

            _abilityLabels[i] = MakeText(orb.transform, "Lbl", "STR", 10, FontStyle.Bold, TextAnchor.UpperCenter, GoldBright);
            PlaceTopLeft(_abilityLabels[i].rectTransform, 4f, 15f, orbSize - 8f, 16f);

            _abilityValues[i] = MakeText(orb.transform, "Val", "10", 20, FontStyle.Bold, TextAnchor.LowerCenter, IvoryText);
            PlaceTopLeft(_abilityValues[i].rectTransform, 4f, 32f, orbSize - 8f, 30f);
            UITheme.AddOutline(_abilityValues[i].gameObject);
        }

        // เส้นคั่นลายทองวาดมือ Grimoire_DividerGold กึ่งกลางเป๊ะ ก่อนส่วน Hero Skills (3/3)
        PlaceOrnateDivider(crt, "DivSkills", 554f);

        _skillsHeaderText = MakeText(crt, "SkillsHeader", "Hero Skills (3/3)", 13, FontStyle.Bold, TextAnchor.MiddleCenter, GoldBright);
        PlaceTopLeft(_skillsHeaderText.rectTransform, 30f, 576f, 414f, 22f);

        // ช่องสกิล 3 ช่อง (86x86) + ป้ายคีย์ PASSIVE / Q / X ลอยเด่นเหนือขอบล่าง ไม่โดนกรอบทับ!
        Sprite slotGold = GrimoireTheme.GetSlotGoldSprite();
        const float skSize = 86f;
        const float skGap = 28f;
        float skStartX = (474f - (skSize * 3f + skGap * 2f)) * 0.5f;
        for (int i = 0; i < 3; i++)
        {
            int capturedIdx = i;
            var skRoot = new GameObject($"SkillTile_{i}", typeof(RectTransform));
            skRoot.transform.SetParent(crt, false);
            var srt = (RectTransform)skRoot.transform;
            PlaceTopLeft(srt, skStartX + i * (skSize + skGap), 608f, skSize, skSize);

            var skBack = MakeImage(srt, "Backing", new Color(0.08f, 0.06f, 0.05f, 0.96f));
            if (slotGold != null) GrimoireTheme.ApplySliced(skBack, slotGold, new Color(0.86f, 0.80f, 0.72f, 0.98f));
            skBack.raycastTarget = true;
            Stretch(skBack.rectTransform, 0f);

            var skIcon = MakeImage(srt, "Icon", Color.white);
            skIcon.preserveAspect = true;
            skIcon.raycastTarget = false;
            var icRt = skIcon.rectTransform;
            icRt.anchorMin = Vector2.zero;
            icRt.anchorMax = Vector2.one;
            icRt.offsetMin = new Vector2(11f, 14f);
            icRt.offsetMax = new Vector2(-11f, -9f);

            // กรอบลวดลายทับไอคอน (Aurelia = ขอบทองคมบางไร้พิกเซลล้น / Elara = Grimoire_RarityEpic)
            var skOverlay = MakeImage(srt, "RarityOverlay", Color.white);
            skOverlay.raycastTarget = false;
            Stretch(skOverlay.rectTransform, -1f);

            // ป้ายคีย์ PASSIVE / Q / X วางบนสุด (Last Sibling) พาดขอบล่างอย่างคมชัด อ่านง่าย 100%
            var keyBg = MakeImage(srt, "KeyPill", new Color(0.055f, 0.045f, 0.038f, 0.96f));
            keyBg.raycastTarget = false;
            var kbrt = keyBg.rectTransform;
            kbrt.anchorMin = kbrt.anchorMax = kbrt.pivot = new Vector2(0.5f, 0f);
            kbrt.anchoredPosition = new Vector2(0f, -8f);
            kbrt.sizeDelta = new Vector2(68f, 20f);
            var keyOutline = keyBg.gameObject.AddComponent<Outline>();
            keyOutline.effectColor = GoldAntique;
            keyOutline.effectDistance = new Vector2(1f, -1f);

            var keyTxt = MakeText(kbrt, "Key", "Q", 10, FontStyle.Bold, TextAnchor.MiddleCenter, GoldBright);
            Stretch(keyTxt.rectTransform, 1f);

            var trigger = skBack.gameObject.AddComponent<EventTrigger>();
            var enter = new EventTrigger.Entry { eventID = EventTriggerType.PointerEnter };
            RectTransform capturedRt = srt;
            enter.callback.AddListener(_ => OnSkillTileHoverEnter(capturedIdx, capturedRt));
            trigger.triggers.Add(enter);
            var exit = new EventTrigger.Entry { eventID = EventTriggerType.PointerExit };
            exit.callback.AddListener(_ => HideSkillTooltip());
            trigger.triggers.Add(exit);
            var click = new EventTrigger.Entry { eventID = EventTriggerType.PointerClick };
            click.callback.AddListener(_ => OnSkillTileClicked(capturedIdx));
            trigger.triggers.Add(click);

            _skillTiles[i] = new SkillTileUI
            {
                root = skRoot,
                backingImg = skBack,
                frameOverlayImg = skOverlay,
                iconImg = skIcon,
                keyPillBg = keyBg,
                keyPillOutline = keyOutline,
                keyText = keyTxt
            };
        }
    }

    private static void PlaceOrnateDivider(RectTransform parent, string name, float y)
    {
        Sprite divSp = GrimoireTheme.GetDividerGoldSprite();
        var div = MakeImage(parent, name, new Color(0.95f, 0.84f, 0.58f, 0.82f));
        div.raycastTarget = false;
        var rt = div.rectTransform;
        // ใช้ Center-Top anchor & pivot (0.5, 1) เสมอเพื่อให้ preserveAspect จัดกึ่งกลางเป๊ะไม่เบี้ยวซ้าย!
        rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 1f);
        if (divSp != null)
        {
            div.sprite = divSp;
            div.preserveAspect = true;
            rt.anchoredPosition = new Vector2(0f, -y);
            rt.sizeDelta = new Vector2(360f, 24f);
        }
        else
        {
            div.color = new Color(0.76f, 0.62f, 0.34f, 0.28f);
            rt.anchoredPosition = new Vector2(0f, -(y + 10f));
            rt.sizeDelta = new Vector2(414f, 1f);
        }
    }

    private void BuildBottomActionBar(Transform parent)
    {
        _bottomHintText = MakeText(parent, "BottomHints", "", 12, FontStyle.Normal, TextAnchor.MiddleLeft, MutedGoldText);
        var bhrt = _bottomHintText.rectTransform;
        bhrt.anchorMin = bhrt.anchorMax = bhrt.pivot = new Vector2(0f, 0f);
        bhrt.anchoredPosition = new Vector2(52f, 34f);
        bhrt.sizeDelta = new Vector2(680f, 28f);

        var secGo = new GameObject("SecondaryActionBtn", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Button));
        secGo.transform.SetParent(parent, false);
        var srt = (RectTransform)secGo.transform;
        srt.anchorMin = srt.anchorMax = srt.pivot = new Vector2(1f, 0f);
        srt.anchoredPosition = new Vector2(-334f, 34f);
        srt.sizeDelta = new Vector2(162f, 48f);
        var secImg = secGo.GetComponent<Image>();
        _secondaryActionBtn = secGo.GetComponent<Button>();
        GrimoireTheme.ApplySpriteSwapWoodButton(_secondaryActionBtn, secImg);
        _secondaryActionBtn.onClick.AddListener(OnClickSecondaryAction);
        _secondaryActionLabel = MakeText(srt, "Label", "Back", 14, FontStyle.Bold, TextAnchor.MiddleCenter, IvoryText);
        Stretch(_secondaryActionLabel.rectTransform, 6f);
        UITheme.AddOutline(_secondaryActionLabel.gameObject);

        var priGo = new GameObject("PrimaryActionBtn", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Button));
        priGo.transform.SetParent(parent, false);
        var prt = (RectTransform)priGo.transform;
        prt.anchorMin = prt.anchorMax = prt.pivot = new Vector2(1f, 0f);
        prt.anchoredPosition = new Vector2(-52f, 34f);
        prt.sizeDelta = new Vector2(268f, 48f);
        var priImg = priGo.GetComponent<Image>();
        _primaryActionBtn = priGo.GetComponent<Button>();
        GrimoireTheme.ApplySpriteSwapWoodButton(_primaryActionBtn, priImg);
        _primaryActionBtn.onClick.AddListener(OnClickPrimaryAction);
        UITheme.AddShadow(priGo, 3f);
        _primaryActionLabel = MakeText(prt, "Label", "ENTER WORLD", 15, FontStyle.Bold, TextAnchor.MiddleCenter, GoldBright);
        Stretch(_primaryActionLabel.rectTransform, 6f);
        UITheme.AddOutline(_primaryActionLabel.gameObject);
    }

    private void BuildSkillTooltip(Transform parent)
    {
        var tipGo = new GameObject("HeroSkillTooltip", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        tipGo.transform.SetParent(parent, false);
        var tipImg = tipGo.GetComponent<Image>();
        Sprite plaque = GrimoireTheme.GetTooltipDarkSprite();
        if (plaque != null)
            GrimoireTheme.ApplySliced(tipImg, plaque, new Color(0.96f, 0.92f, 0.86f, 0.98f));
        else
            UITheme.ApplySlicedStyle(tipImg, CardBgDark);
        tipImg.raycastTarget = false;
        UITheme.AddShadow(tipGo, 4f);

        _skillTooltipObj = tipGo;
        _skillTooltipRect = (RectTransform)tipGo.transform;
        _skillTooltipRect.anchorMin = _skillTooltipRect.anchorMax = new Vector2(0.5f, 0.5f);
        _skillTooltipRect.pivot = new Vector2(0.5f, 0f);
        _skillTooltipRect.sizeDelta = new Vector2(364f, 118f);

        _skillTooltipTitle = MakeText(_skillTooltipRect, "Title", "", 13, FontStyle.Bold, TextAnchor.MiddleLeft, GoldBright);
        PlaceTopLeft(_skillTooltipTitle.rectTransform, 18f, 12f, 328f, 22f);

        _skillTooltipBody = MakeText(_skillTooltipRect, "Body", "", 12, FontStyle.Normal, TextAnchor.UpperLeft, IvoryText);
        _skillTooltipBody.horizontalOverflow = HorizontalWrapMode.Wrap;
        _skillTooltipBody.lineSpacing = 1.15f;
        PlaceTopLeft(_skillTooltipBody.rectTransform, 18f, 38f, 328f, 70f);

        tipGo.SetActive(false);
    }

    // ------------------------------------------------------------------ View C: Edit Account Profile (Tall-Portrait Reference Layout)

    private void BuildFaceCustomizerCard(Transform parent)
    {
        var card = MakeImage(parent, "RightFaceCustomizerCard", CardBgDark);
        _faceCustomizerCard = card.gameObject;
        Sprite cardPlaque = GrimoireTheme.GetTooltipDarkSprite();
        if (cardPlaque != null)
            GrimoireTheme.ApplySliced(card, cardPlaque, CardPaintedTint);
        card.raycastTarget = true;

        var crt = card.rectTransform;
        crt.anchorMin = crt.anchorMax = crt.pivot = new Vector2(1f, 1f);
        crt.anchoredPosition = new Vector2(-50f, -122f);
        crt.sizeDelta = new Vector2(474f, 774f);
        UITheme.AddShadow(card.gameObject, 6f);

        // หัวข้อใหญ่ + คำอธิบายย่อย
        _faceHeaderText = MakeText(crt, "FaceHeader", "CUSTOMIZE FACE", 22, FontStyle.Bold, TextAnchor.MiddleCenter, GoldBright);
        PlaceTopLeft(_faceHeaderText.rectTransform, 24f, 24f, 426f, 34f);

        _faceSubHeaderText = MakeText(crt, "FaceSubHeader", "Hair • Eyes • Brows • Nose • Beard • Ears", 12, FontStyle.Italic, TextAnchor.MiddleCenter, MutedGoldText);
        PlaceTopLeft(_faceSubHeaderText.rectTransform, 24f, 58f, 426f, 22f);

        // ปุ่มสลับมุมกล้อง (Zoom Face / Full Body) และ ปุ่มลองชุดเกราะ (Bare / Preview Armor)
        BuildSmallFaceToggleBtn(crt, "BtnZoomFace", 28f, 92f, 202f, 34f, out _faceZoomBtnLabel, () =>
        {
            GameAudioManager.Play(GameSfxCue.UiClick);
            _faceZoomActive = !_faceZoomActive;
            RefreshShowcase();
        });
        BuildSmallFaceToggleBtn(crt, "BtnToggleArmorPreview", 244f, 92f, 202f, 34f, out _faceArmorToggleLabel, () =>
        {
            GameAudioManager.Play(GameSfxCue.UiClick);
            _facePreviewArmor = !_facePreviewArmor;
            RefreshShowcase();
        });

        // 5 เฉดสีที่ตรงกับสีจริงของแพ็ค GanzSe 100%:
        // Hair/Brows/Beard Color 1..5: 1=ดำเข้ม, 2=น้ำตาลช็อกโกแลต, 3=น้ำตาลเกาลัด, 4=ทองบลอนด์, 5=เทาเงิน
        Color[] hairPalette =
        {
            new Color(0.16f, 0.15f, 0.17f, 1f),
            new Color(0.32f, 0.21f, 0.14f, 1f),
            new Color(0.58f, 0.35f, 0.20f, 1f),
            new Color(0.80f, 0.62f, 0.26f, 1f),
            new Color(0.64f, 0.68f, 0.74f, 1f)
        };
        // Eyes Color 1..5: 1=ดำเข้ม, 2=น้ำตาล, 3=น้ำเงิน, 4=ฟ้าสว่าง, 5=เขียวมรกต
        Color[] eyePalette =
        {
            new Color(0.14f, 0.15f, 0.17f, 1f),
            new Color(0.42f, 0.26f, 0.15f, 1f),
            new Color(0.20f, 0.48f, 0.85f, 1f),
            new Color(0.32f, 0.80f, 0.96f, 1f),
            new Color(0.20f, 0.56f, 0.28f, 1f)
        };
        // 6 โทนสีผิว (Skin Tone 0..5)
        Color[] skinUiSwatches =
        {
            new Color(0.87f, 0.72f, 0.60f, 1f), // 0: Natural Peach
            new Color(0.96f, 0.86f, 0.79f, 1f), // 1: Porcelain Fair
            new Color(0.79f, 0.61f, 0.47f, 1f), // 2: Warm Tan
            new Color(0.60f, 0.42f, 0.30f, 1f), // 3: Sun Bronze
            new Color(0.38f, 0.26f, 0.19f, 1f), // 4: Deep Espresso
            new Color(0.74f, 0.78f, 0.88f, 1f)  // 5: Moonlit Pale
        };

        // แถวปรับสีผิว (SKIN TONE) ด้านบนสุด
        var skinBox = MakeImage(crt, "FaceRow_SkinTone", new Color(0.08f, 0.065f, 0.05f, 0.56f));
        PlaceTopLeft(skinBox.rectTransform, 26f, 134f, 422f, 46f);
        var skinTitle = MakeText(skinBox.transform, "SkinTitle", "SKIN / สีผิว", 12, FontStyle.Bold, TextAnchor.MiddleLeft, GoldBright);
        PlaceTopLeft(skinTitle.rectTransform, 12f, 7f, 128f, 32f);
        for (int s = 0; s < 6; s++)
        {
            int toneIdx = s;
            var sBorder = MakeImage(skinBox.transform, $"SkinBorder_{s}", GoldAntique);
            PlaceTopLeft(sBorder.rectTransform, 150f + s * 44f, 9f, 36f, 28f);
            _skinToneSwatches[s] = sBorder;

            var swGo = new GameObject($"SkinSwatch_{s}", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Button));
            swGo.transform.SetParent(sBorder.transform, false);
            Stretch((RectTransform)swGo.transform, 2.5f);
            var swImg = swGo.GetComponent<Image>();
            swImg.color = skinUiSwatches[s];
            var swBtn = swGo.GetComponent<Button>();
            swBtn.targetGraphic = swImg;
            swBtn.onClick.AddListener(() =>
            {
                GameAudioManager.Play(GameSfxCue.UiClick);
                _hasEditingFace = true;
                _editingFace.skinTone = (byte)toneIdx;
                _faceStatusMsg = string.Empty;
                RefreshShowcase();
            });
        }

        // 0: Hair (0=Bald, 1..5) + 5 Colors
        BuildFaceFeatureRow(crt, 0, 186f, "HAIR / ทรงผม", hasColors: true, hairPalette,
            onPrev: () => StepFaceField(0, -1), onNext: () => StepFaceField(0, 1),
            onColor: c => SetFaceColor(0, c));

        // 1: Eyes (1..5) + 5 Colors
        BuildFaceFeatureRow(crt, 1, 276f, "EYES / ดวงตา", hasColors: true, eyePalette,
            onPrev: () => StepFaceField(1, -1), onNext: () => StepFaceField(1, 1),
            onColor: c => SetFaceColor(1, c));

        // 2: Eyebrows (1..5) + 5 Colors
        BuildFaceFeatureRow(crt, 2, 366f, "EYEBROWS / คิ้ว", hasColors: true, hairPalette,
            onPrev: () => StepFaceField(2, -1), onNext: () => StepFaceField(2, 1),
            onColor: c => SetFaceColor(2, c));

        // 3: Nose (1..5)
        BuildFaceFeatureRow(crt, 3, 456f, "NOSE / จมูก", hasColors: false, null,
            onPrev: () => StepFaceField(3, -1), onNext: () => StepFaceField(3, 1),
            onColor: null);

        // 4: Face Hair / Beard (0=None, 1..5) + 5 Colors
        BuildFaceFeatureRow(crt, 4, 518f, "BEARD / หนวดเครา", hasColors: true, hairPalette,
            onPrev: () => StepFaceField(4, -1), onNext: () => StepFaceField(4, 1),
            onColor: c => SetFaceColor(4, c));

        // 5: Ears (1=Human, 2=Elf)
        BuildFaceFeatureRow(crt, 5, 608f, "EARS / หู", hasColors: false, null,
            onPrev: () => StepFaceField(5, -1), onNext: () => StepFaceField(5, 1),
            onColor: null);

        // ข้อความสถานะด้านล่างการ์ด
        _faceStatusText = MakeText(crt, "FaceStatus", "", 13, FontStyle.Bold, TextAnchor.MiddleCenter, GoldBright);
        PlaceTopLeft(_faceStatusText.rectTransform, 24f, 678f, 426f, 34f);

        _faceCustomizerCard.SetActive(false);
    }

    private void BuildSmallFaceToggleBtn(Transform parent, string name, float x, float y, float w, float h, out Text lblOut, Action onClick)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Button));
        go.transform.SetParent(parent, false);
        PlaceTopLeft((RectTransform)go.transform, x, y, w, h);
        var img = go.GetComponent<Image>();
        var btn = go.GetComponent<Button>();
        GrimoireTheme.ApplySpriteSwapWoodButton(btn, img);
        btn.onClick.AddListener(() => onClick?.Invoke());
        lblOut = MakeText(go.transform, "Lbl", "", 12, FontStyle.Bold, TextAnchor.MiddleCenter, IvoryText);
        Stretch(lblOut.rectTransform, 2f);
    }

    private void BuildFaceFeatureRow(Transform parent, int rowIdx, float y, string title, bool hasColors, Color[] palette,
        Action onPrev, Action onNext, Action<int> onColor)
    {
        var box = MakeImage(parent, $"FaceRow_{rowIdx}", new Color(0.08f, 0.065f, 0.05f, 0.56f));
        PlaceTopLeft(box.rectTransform, 26f, y, 422f, hasColors ? 86f : 56f);

        var titleTxt = MakeText(box.transform, "Title", title, 12, FontStyle.Bold, TextAnchor.MiddleLeft, GoldBright);
        PlaceTopLeft(titleTxt.rectTransform, 12f, 8f, 162f, 32f);

        // ปุ่ม < [Style Label] >
        BuildSmallFaceToggleBtn(box.transform, "BtnPrev", 178f, 8f, 38f, 32f, out Text prevLbl, onPrev);
        prevLbl.text = "<";
        prevLbl.fontSize = 15;

        _faceStyleLabels[rowIdx] = MakeText(box.transform, "StyleVal", "Style 1", 13, FontStyle.Bold, TextAnchor.MiddleCenter, IvoryText);
        PlaceTopLeft(_faceStyleLabels[rowIdx].rectTransform, 220f, 8f, 146f, 32f);

        BuildSmallFaceToggleBtn(box.transform, "BtnNext", 370f, 8f, 38f, 32f, out Text nextLbl, onNext);
        nextLbl.text = ">";
        nextLbl.fontSize = 15;

        if (hasColors && palette != null)
        {
            var colLbl = MakeText(box.transform, "ColLbl", "Color", 11, FontStyle.Normal, TextAnchor.MiddleLeft, MutedGoldText);
            PlaceTopLeft(colLbl.rectTransform, 12f, 48f, 70f, 26f);

            for (int c = 0; c < 5; c++)
            {
                int colorVal = c + 1;
                var border = MakeImage(box.transform, $"SwatchBorder_{c}", GoldAntique);
                PlaceTopLeft(border.rectTransform, 178f + c * 46f, 47f, 36f, 28f);
                _faceColorSwatches[rowIdx, c] = border;

                var swGo = new GameObject($"Swatch_{c}", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Button));
                swGo.transform.SetParent(border.transform, false);
                Stretch((RectTransform)swGo.transform, 2.5f);
                var swImg = swGo.GetComponent<Image>();
                swImg.color = palette[c];
                var swBtn = swGo.GetComponent<Button>();
                swBtn.targetGraphic = swImg;
                swBtn.onClick.AddListener(() =>
                {
                    GameAudioManager.Play(GameSfxCue.UiClick);
                    onColor?.Invoke(colorVal);
                });
            }
        }
    }

    private void StepFaceField(int rowIdx, int delta)
    {
        GameAudioManager.Play(GameSfxCue.UiClick);
        _hasEditingFace = true;
        switch (rowIdx)
        {
            case 0: // Hair 0..5
                _editingFace.hairType = (byte)((_editingFace.hairType + delta + 6) % 6);
                break;
            case 1: // Eyes 1..5
                _editingFace.eyesType = (byte)(((_editingFace.eyesType - 1 + delta + 5) % 5) + 1);
                break;
            case 2: // Eyebrows 1..5
                _editingFace.eyebrowType = (byte)(((_editingFace.eyebrowType - 1 + delta + 5) % 5) + 1);
                break;
            case 3: // Nose 1..5
                _editingFace.noseType = (byte)(((_editingFace.noseType - 1 + delta + 5) % 5) + 1);
                break;
            case 4: // Beard 0..5
                _editingFace.faceHairType = (byte)((_editingFace.faceHairType + delta + 6) % 6);
                break;
            case 5: // Ears 1..2
                _editingFace.earsType = _editingFace.earsType == 1 ? (byte)2 : (byte)1;
                break;
        }
        _faceStatusMsg = string.Empty;
        RefreshShowcase();
    }

    private void SetFaceColor(int rowIdx, int color1To5)
    {
        _hasEditingFace = true;
        byte col = (byte)Mathf.Clamp(color1To5, 1, 5);
        switch (rowIdx)
        {
            case 0: _editingFace.hairColor = col; break;
            case 1: _editingFace.eyesColor = col; break;
            case 2: _editingFace.eyebrowColor = col; break;
            case 4: _editingFace.faceHairColor = col; break;
        }
        _faceStatusMsg = string.Empty;
        RefreshShowcase();
    }

    private void RefreshFaceCustomizerCard(CharacterIdentityId hero, CharacterProfileSummary summary, bool showingCreated)
    {
        if (!_hasEditingFace) SeedFaceEditorFromCurrent();

        string heroName = CharacterRosterCatalog.Get(hero).DisplayName;
        if (_faceHeaderText != null)
            _faceHeaderText.text = GameLocalization.T("CUSTOMIZE FACE", "แต่งหน้าตาตัวละคร");
        if (_faceSubHeaderText != null)
            _faceSubHeaderText.text = showingCreated
                ? GameLocalization.Tf("Slot #{0} • {1} (Live 3D Preview)", "ช่องที่ {0} • {1} (พรีวิว 3D สด)", summary.SlotIndex + 1, heroName)
                : GameLocalization.Tf("New {0} • Starts Bare (Farm Armor In-Game!)", "{0} ใหม่ • เริ่มต้นตัวเปล่า (ตีมอนหาชุดใส่ในเกม!)", heroName);

        if (_faceZoomBtnLabel != null)
            _faceZoomBtnLabel.text = _faceZoomActive
                ? GameLocalization.T("Cam: Face Zoom", "กล้อง: ซูมใบหน้า")
                : GameLocalization.T("Cam: Full Body", "กล้อง: เต็มตัว");

        if (_faceArmorToggleLabel != null)
            _faceArmorToggleLabel.text = _facePreviewArmor
                ? GameLocalization.T("View: Armor Preview", "มุมมอง: ลองชุดเกราะ")
                : GameLocalization.T("View: Real / Bare", "มุมมอง: ชุดจริง / ตัวเปล่า");

        if (_faceStyleLabels[0] != null)
            _faceStyleLabels[0].text = _editingFace.hairType == 0
                ? GameLocalization.T("Bald (None)", "หัวโล้น")
                : GameLocalization.Tf("Hair #{0}", "ทรงผม #{0}", _editingFace.hairType);
        if (_faceStyleLabels[1] != null)
            _faceStyleLabels[1].text = GameLocalization.Tf("Eyes #{0}", "ดวงตา #{0}", _editingFace.eyesType);
        if (_faceStyleLabels[2] != null)
            _faceStyleLabels[2].text = GameLocalization.Tf("Brows #{0}", "คิ้ว #{0}", _editingFace.eyebrowType);
        if (_faceStyleLabels[3] != null)
            _faceStyleLabels[3].text = GameLocalization.Tf("Nose #{0}", "จมูก #{0}", _editingFace.noseType);
        if (_faceStyleLabels[4] != null)
            _faceStyleLabels[4].text = _editingFace.faceHairType == 0
                ? GameLocalization.T("Clean (None)", "ไม่มีหนวด")
                : GameLocalization.Tf("Beard #{0}", "หนวด #{0}", _editingFace.faceHairType);
        if (_faceStyleLabels[5] != null)
            _faceStyleLabels[5].text = _editingFace.earsType == 2
                ? GameLocalization.T("Elf Ears", "หูเอลฟ์")
                : GameLocalization.T("Human Ears", "หูมนุษย์");

        int[] selectedColors = { _editingFace.hairColor, _editingFace.eyesColor, _editingFace.eyebrowColor, 0, _editingFace.faceHairColor, 0 };
        for (int r = 0; r < 6; r++)
        {
            if (selectedColors[r] <= 0) continue;
            for (int c = 0; c < 5; c++)
            {
                var sw = _faceColorSwatches[r, c];
                if (sw == null) continue;
                bool active = (c + 1) == selectedColors[r];
                sw.color = active ? new Color(1.0f, 0.88f, 0.32f, 1f) : new Color(0.28f, 0.22f, 0.16f, 0.80f);
            }
        }

        for (int s = 0; s < _skinToneSwatches.Length; s++)
        {
            if (_skinToneSwatches[s] == null) continue;
            bool active = s == _editingFace.skinTone;
            _skinToneSwatches[s].color = active ? new Color(1.0f, 0.88f, 0.32f, 1f) : new Color(0.28f, 0.22f, 0.16f, 0.80f);
        }

        if (_faceStatusText != null)
            _faceStatusText.text = _faceStatusMsg;
    }

    private void BuildAccountProfileView(Transform parent)
    {
        var viewGo = new GameObject("AccountProfileEditView", typeof(RectTransform));
        viewGo.transform.SetParent(parent, false);
        _accountProfileViewRoot = viewGo;
        Stretch((RectTransform)viewGo.transform, 0f);

        Sprite slotBronze = GrimoireTheme.GetSlotBronzeSprite();
        Sprite tooltipPlaque = GrimoireTheme.GetTooltipDarkSprite();

        // ==================== LEFT SIDE: TALL PORTRAIT PICKER (5x2) + DISPLAY NAME EDITOR ====================
        var leftCol = new GameObject("LeftProfilePickerColumn", typeof(RectTransform));
        leftCol.transform.SetParent(viewGo.transform, false);
        var lrt = (RectTransform)leftCol.transform;
        lrt.anchorMin = lrt.anchorMax = lrt.pivot = new Vector2(0f, 1f);
        lrt.anchoredPosition = new Vector2(58f, -108f);
        lrt.sizeDelta = new Vector2(824f, 824f);

        _editGridHeaderText = MakeText(lrt, "EditGridHeader", "", 13, FontStyle.Bold, TextAnchor.MiddleLeft, GoldAntique);
        PlaceTopLeft(_editGridHeaderText.rectTransform, 0f, 0f, 816f, 26f);

        var gridLine = MakeImage(lrt, "EditGridHairline", new Color(0.82f, 0.68f, 0.40f, 0.24f));
        gridLine.raycastTarget = false;
        PlaceTopLeft(gridLine.rectTransform, 0f, 30f, 816f, 1.5f);

        const float tileW = 152f;
        const float tileH = 236f;
        const float gapX = 14f;
        const float gapY = 16f;

        for (int i = 0; i < LobbyNetwork.AvatarCount; i++)
        {
            int capturedIdx = i;
            int colIdx = i % 5;
            int rowIdx = i / 5;
            float tx = colIdx * (tileW + gapX);
            float ty = 42f + rowIdx * (tileH + gapY);

            var tileRoot = new GameObject($"TallAvatarTile_{i}", typeof(RectTransform));
            tileRoot.transform.SetParent(lrt, false);
            var trt = (RectTransform)tileRoot.transform;
            PlaceTopLeft(trt, tx, ty, tileW, tileH);

            // แสงเรืองทองอ่อนๆ รอบการ์ดที่กำลังถูกเลือก
            var glowImg = MakeImage(trt, "OuterGlow", new Color(1.0f, 0.80f, 0.34f, 0.42f));
            glowImg.sprite = _floorGlowSprite;
            glowImg.raycastTarget = false;
            Stretch(glowImg.rectTransform, -10f);
            glowImg.gameObject.SetActive(false);

            // แผ่นพื้นหลังช่องสล็อตวาดมือ + ปุ่มคลิกเลือก
            var backingImg = MakeImage(trt, "SlotBacking", SlotBgDark);
            if (slotBronze != null) GrimoireTheme.ApplySliced(backingImg, slotBronze, Color.white);
            Stretch(backingImg.rectTransform, 0f);
            var btn = backingImg.gameObject.AddComponent<Button>();
            btn.targetGraphic = backingImg;
            btn.onClick.AddListener(() => OnClickSelectAccountAvatar(capturedIdx));

            // กรอบครอปแนวตั้งแบบ Object-Fit Cover (RectMask2D + รูปจัตุรัส 232x232 ไม่ยืดหน้า!)
            var maskGo = new GameObject("PortraitMask", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(RectMask2D));
            maskGo.transform.SetParent(backingImg.transform, false);
            var maskBg = maskGo.GetComponent<Image>();
            maskBg.color = new Color(0.068f, 0.055f, 0.046f, 0.98f);
            maskBg.raycastTarget = false;
            Stretch((RectTransform)maskGo.transform, 5f);

            var portraitImg = MakeImage(maskGo.transform, "AvatarPortrait", Color.white);
            portraitImg.preserveAspect = true;
            portraitImg.raycastTarget = false;
            var prt = portraitImg.rectTransform;
            prt.anchorMin = prt.anchorMax = prt.pivot = new Vector2(0.5f, 0.5f);
            prt.anchoredPosition = new Vector2(0f, 8f);
            prt.sizeDelta = new Vector2(232f, 232f);

            // ไล่เงามืดเนียนด้านบนสำหรับป้ายเลข #01..#10
            var topFade = MakeImage(backingImg.transform, "TopFade", Color.white);
            topFade.sprite = _topFadeSprite;
            topFade.raycastTarget = false;
            var tfrt = topFade.rectTransform;
            tfrt.anchorMin = new Vector2(0f, 1f);
            tfrt.anchorMax = new Vector2(1f, 1f);
            tfrt.pivot = new Vector2(0.5f, 1f);
            tfrt.offsetMin = new Vector2(5f, -30f);
            tfrt.offsetMax = new Vector2(-5f, -5f);

            var idxTxt = MakeText(tfrt, "IndexBadge", $"#{i + 1:00}", 10, FontStyle.Bold, TextAnchor.MiddleLeft, MutedGoldText);
            idxTxt.rectTransform.anchorMin = Vector2.zero;
            idxTxt.rectTransform.anchorMax = Vector2.one;
            idxTxt.rectTransform.offsetMin = new Vector2(8f, 2f);
            idxTxt.rectTransform.offsetMax = new Vector2(-6f, -2f);
            UITheme.AddOutline(idxTxt.gameObject);

            // ไล่เงามืดเนียนด้านล่างสำหรับชื่อสายอาชีพของ Avatar
            var botFade = MakeImage(backingImg.transform, "BottomFade", Color.white);
            botFade.sprite = _bottomFadeSprite;
            botFade.raycastTarget = false;
            var bfrt = botFade.rectTransform;
            bfrt.anchorMin = new Vector2(0f, 0f);
            bfrt.anchorMax = new Vector2(1f, 0f);
            bfrt.pivot = new Vector2(0.5f, 0f);
            bfrt.offsetMin = new Vector2(5f, 5f);
            bfrt.offsetMax = new Vector2(-5f, 68f);

            var heroTxt = MakeText(bfrt, "HeroTitle", AvatarPalette.GetHeroName(i), 11, FontStyle.Bold, TextAnchor.LowerLeft, IvoryText);
            heroTxt.resizeTextForBestFit = true;
            heroTxt.resizeTextMinSize = 9;
            heroTxt.resizeTextMaxSize = 12;
            heroTxt.rectTransform.anchorMin = Vector2.zero;
            heroTxt.rectTransform.anchorMax = Vector2.one;
            heroTxt.rectTransform.offsetMin = new Vector2(8f, 6f);
            heroTxt.rectTransform.offsetMax = new Vector2(-8f, -12f);
            UITheme.AddOutline(heroTxt.gameObject);

            // กรอบทองคมบางทับขอบนอกสุด
            var frameOverlay = MakeImage(trt, "SelectionFrameOverlay", Color.white);
            frameOverlay.raycastTarget = false;
            Stretch(frameOverlay.rectTransform, 0f);

            _avatarTiles[i] = new AvatarTileUI
            {
                root = tileRoot,
                button = btn,
                outerGlow = glowImg,
                backingImg = backingImg,
                portraitImg = portraitImg,
                frameOverlayImg = frameOverlay,
                indexBadgeText = idxTxt,
                heroNameText = heroTxt
            };
        }

        // กล่องแก้ไขชื่อโปรไฟล์บัญชี (Grimoire_TooltipDark ด้านล่างกริด)
        var namePlaque = MakeImage(lrt, "AccountNameEditorPlaque", CardBgDark);
        if (tooltipPlaque != null)
            GrimoireTheme.ApplySliced(namePlaque, tooltipPlaque, CardPaintedTint);
        PlaceTopLeft(namePlaque.rectTransform, 0f, 554f, 816f, 166f);
        UITheme.AddShadow(namePlaque.gameObject, 5f);

        Sprite scrollIc = GrimoireTheme.GetFilterScroll();
        if (scrollIc != null)
        {
            var ic = MakeImage(namePlaque.transform, "NameHeaderIcon", GoldBright);
            ic.sprite = scrollIc;
            ic.preserveAspect = true;
            ic.raycastTarget = false;
            PlaceTopLeft(ic.rectTransform, 22f, 16f, 20f, 20f);
        }

        _editNameHeaderText = MakeText(namePlaque.transform, "NameHeader", "ACCOUNT DISPLAY NAME", 13, FontStyle.Bold, TextAnchor.MiddleLeft, GoldBright);
        PlaceTopLeft(_editNameHeaderText.rectTransform, 48f, 14f, 540f, 24f);

        _editNameCounterText = MakeText(namePlaque.transform, "CharCounter", "0 / 16", 12, FontStyle.Bold, TextAnchor.MiddleRight, MutedGoldText);
        PlaceTopLeft(_editNameCounterText.rectTransform, 640f, 14f, 152f, 24f);

        var inputGo = new GameObject("AccountDisplayNameInput", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(InputField));
        inputGo.transform.SetParent(namePlaque.transform, false);
        PlaceTopLeft((RectTransform)inputGo.transform, 22f, 48f, 772f, 50f);
        var inBg = inputGo.GetComponent<Image>();
        if (slotBronze != null)
            GrimoireTheme.ApplySliced(inBg, slotBronze, new Color(0.84f, 0.78f, 0.70f, 0.98f));
        else
            inBg.color = new Color(0.05f, 0.04f, 0.032f, 0.96f);

        _editAccountNamePlaceholder = MakeText(inputGo.transform, "Placeholder", "Enter display name...", 16, FontStyle.Italic, TextAnchor.MiddleLeft, new Color(0.68f, 0.62f, 0.52f, 0.75f));
        _editAccountNamePlaceholder.rectTransform.anchorMin = Vector2.zero;
        _editAccountNamePlaceholder.rectTransform.anchorMax = Vector2.one;
        _editAccountNamePlaceholder.rectTransform.offsetMin = new Vector2(18f, 6f);
        _editAccountNamePlaceholder.rectTransform.offsetMax = new Vector2(-18f, -6f);

        var inText = MakeText(inputGo.transform, "Text", "", 18, FontStyle.Bold, TextAnchor.MiddleLeft, IvoryText);
        inText.supportRichText = false;
        inText.rectTransform.anchorMin = Vector2.zero;
        inText.rectTransform.anchorMax = Vector2.one;
        inText.rectTransform.offsetMin = new Vector2(18f, 6f);
        inText.rectTransform.offsetMax = new Vector2(-18f, -6f);

        _editAccountNameInput = inputGo.GetComponent<InputField>();
        _editAccountNameInput.textComponent = inText;
        _editAccountNameInput.placeholder = _editAccountNamePlaceholder;
        _editAccountNameInput.characterLimit = GoogleAPI.MaxNameLength;
        _editAccountNameInput.onValueChanged.AddListener(_ =>
        {
            _hasExplicitAccountStatus = false;
            RefreshAccountProfileShowcaseTextOnly();
        });

        _editAccountStatusText = MakeText(namePlaque.transform, "StatusText", "", 12, FontStyle.Normal, TextAnchor.MiddleLeft, MutedGoldText);
        _editAccountStatusText.horizontalOverflow = HorizontalWrapMode.Wrap;
        PlaceTopLeft(_editAccountStatusText.rectTransform, 24f, 108f, 768f, 44f);

        // ==================== RIGHT SIDE: HEROIC TALL PORTRAIT SHOWCASE (REFERENCE IMAGE 3) ====================
        var rightCol = new GameObject("RightProfileShowcaseColumn", typeof(RectTransform));
        rightCol.transform.SetParent(viewGo.transform, false);
        var rrt = (RectTransform)rightCol.transform;
        rrt.anchorMin = rrt.anchorMax = rrt.pivot = new Vector2(1f, 1f);
        rrt.anchoredPosition = new Vector2(-76f, -108f);
        rrt.sizeDelta = new Vector2(848f, 824f);

        // 1. แถบธงพิธีการสีบรอนซ์-ทองแนวตั้งด้านหลังรูปโปรไฟล์ (แบบเรฟรูปที่ 3)
        var bannerImg = MakeImage(rrt, "VerticalCeremonialBanner", Color.white);
        bannerImg.sprite = _verticalBannerSprite;
        bannerImg.raycastTarget = false;
        var brt = bannerImg.rectTransform;
        brt.anchorMin = brt.anchorMax = brt.pivot = new Vector2(0.5f, 1f);
        brt.anchoredPosition = new Vector2(0f, -2f);
        brt.sizeDelta = new Vector2(476f, 774f);

        var leftTrim = MakeImage(brt, "BannerLeftTrim", new Color(0.86f, 0.72f, 0.42f, 0.26f));
        leftTrim.raycastTarget = false;
        leftTrim.rectTransform.anchorMin = new Vector2(0f, 0.14f);
        leftTrim.rectTransform.anchorMax = new Vector2(0f, 0.99f);
        leftTrim.rectTransform.pivot = new Vector2(0f, 0.5f);
        leftTrim.rectTransform.sizeDelta = new Vector2(1.5f, 0f);

        var rightTrim = MakeImage(brt, "BannerRightTrim", new Color(0.86f, 0.72f, 0.42f, 0.26f));
        rightTrim.raycastTarget = false;
        rightTrim.rectTransform.anchorMin = new Vector2(1f, 0.14f);
        rightTrim.rectTransform.anchorMax = new Vector2(1f, 0.99f);
        rightTrim.rectTransform.pivot = new Vector2(1f, 0.5f);
        rightTrim.rectTransform.sizeDelta = new Vector2(1.5f, 0f);

        PlaceOrnateDivider(brt, "BannerTopCrest", 2f);

        // 2. แสงเรืองโอบหลังรูปโปรไฟล์ (ปรับโทนสีตาม AvatarPalette อ่อนๆ)
        _showcaseBannerGlow = MakeImage(rrt, "ShowcaseHalo", new Color(0.95f, 0.78f, 0.42f, 0.20f));
        _showcaseBannerGlow.sprite = _floorGlowSprite;
        _showcaseBannerGlow.raycastTarget = false;
        var sgrt = _showcaseBannerGlow.rectTransform;
        sgrt.anchorMin = sgrt.anchorMax = sgrt.pivot = new Vector2(0.5f, 1f);
        sgrt.anchoredPosition = new Vector2(0f, -18f);
        sgrt.sizeDelta = new Vector2(580f, 580f);

        // 3. กรอบรูปโปรไฟล์แนวตั้งขนาดใหญ่ (Object-Fit Cover ไม่ยืดหน้า + เงาล่างเนียนรับตัวหนังสือ!)
        var portraitHolder = new GameObject("HeroShowcasePortrait", typeof(RectTransform));
        portraitHolder.transform.SetParent(rrt, false);
        var phRt = (RectTransform)portraitHolder.transform;
        phRt.anchorMin = phRt.anchorMax = phRt.pivot = new Vector2(0.5f, 1f);
        phRt.anchoredPosition = new Vector2(0f, -34f);
        phRt.sizeDelta = new Vector2(432f, 536f);

        var bigMaskGo = new GameObject("PortraitMask", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(RectMask2D));
        bigMaskGo.transform.SetParent(phRt, false);
        var bigMaskBg = bigMaskGo.GetComponent<Image>();
        bigMaskBg.color = new Color(0.06f, 0.048f, 0.040f, 0.98f);
        bigMaskBg.raycastTarget = false;
        Stretch((RectTransform)bigMaskGo.transform, 5f);

        _showcasePortraitImg = MakeImage(bigMaskGo.transform, "LargeAvatarImage", Color.white);
        _showcasePortraitImg.preserveAspect = true;
        _showcasePortraitImg.raycastTarget = false;
        var spRt = _showcasePortraitImg.rectTransform;
        spRt.anchorMin = spRt.anchorMax = spRt.pivot = new Vector2(0.5f, 0.5f);
        spRt.anchoredPosition = new Vector2(0f, 12f);
        spRt.sizeDelta = new Vector2(548f, 548f);

        var bigBottomFade = MakeImage(phRt, "ShowcaseBottomFade", new Color(1f, 1f, 1f, 0.98f));
        bigBottomFade.sprite = _bottomFadeSprite;
        bigBottomFade.raycastTarget = false;
        var bbfRt = bigBottomFade.rectTransform;
        bbfRt.anchorMin = new Vector2(0f, 0f);
        bbfRt.anchorMax = new Vector2(1f, 0f);
        bbfRt.pivot = new Vector2(0.5f, 0f);
        bbfRt.offsetMin = new Vector2(5f, 5f);
        bbfRt.offsetMax = new Vector2(-5f, 232f);

        _showcasePortraitFrame = MakeImage(phRt, "ShowcaseGoldFrame", new Color(0.95f, 0.80f, 0.44f, 0.86f));
        if (_cleanGoldFrameSprite != null)
            GrimoireTheme.ApplySliced(_showcasePortraitFrame, _cleanGoldFrameSprite, new Color(0.95f, 0.80f, 0.44f, 0.86f));
        _showcasePortraitFrame.raycastTarget = false;
        Stretch(_showcasePortraitFrame.rectTransform, 0f);

        // 4. ชุดตัวอักษรขนาดใหญ่สไตล์ Assassin's Creed ซ้อนขอบล่างรูปโปรไฟล์อย่างสง่างาม
        _showcaseDisplayNameText = MakeText(rrt, "ShowcaseDisplayName", "ADVENTURER", 38, FontStyle.Bold, TextAnchor.MiddleCenter, IvoryText);
        _showcaseDisplayNameText.resizeTextForBestFit = true;
        _showcaseDisplayNameText.resizeTextMinSize = 22;
        _showcaseDisplayNameText.resizeTextMaxSize = 40;
        var dnRt = _showcaseDisplayNameText.rectTransform;
        dnRt.anchorMin = dnRt.anchorMax = dnRt.pivot = new Vector2(0.5f, 1f);
        dnRt.anchoredPosition = new Vector2(0f, -502f);
        dnRt.sizeDelta = new Vector2(780f, 58f);
        UITheme.AddOutline(_showcaseDisplayNameText.gameObject);
        UITheme.AddShadow(_showcaseDisplayNameText.gameObject, 3f);

        _showcaseArchetypeText = MakeText(rrt, "ShowcaseArchetype", "IRON KNIGHT", 14, FontStyle.Bold, TextAnchor.MiddleCenter, GoldBright);
        var atRt = _showcaseArchetypeText.rectTransform;
        atRt.anchorMin = atRt.anchorMax = atRt.pivot = new Vector2(0.5f, 1f);
        atRt.anchoredPosition = new Vector2(0f, -560f);
        atRt.sizeDelta = new Vector2(760f, 26f);
        UITheme.AddOutline(_showcaseArchetypeText.gameObject);

        PlaceOrnateDivider(rrt, "ShowcaseMidDivider", 590f);

        _showcaseExpLabelText = MakeText(rrt, "ShowcaseExpCaption", "•  LEVEL 1  •  EXP  •", 13, FontStyle.Bold, TextAnchor.MiddleCenter, MutedGoldText);
        var elRt = _showcaseExpLabelText.rectTransform;
        elRt.anchorMin = elRt.anchorMax = elRt.pivot = new Vector2(0.5f, 1f);
        elRt.anchoredPosition = new Vector2(0f, -618f);
        elRt.sizeDelta = new Vector2(520f, 22f);

        // แถบความคืบหน้า EXP โทนทอง-อำพันสไตล์เรฟรูปที่ 3
        var expTrack = MakeImage(rrt, "ShowcaseExpTrack", new Color(0.16f, 0.13f, 0.10f, 0.90f));
        expTrack.raycastTarget = false;
        var trkRt = expTrack.rectTransform;
        trkRt.anchorMin = trkRt.anchorMax = trkRt.pivot = new Vector2(0.5f, 1f);
        trkRt.anchoredPosition = new Vector2(0f, -648f);
        trkRt.sizeDelta = new Vector2(520f, 10f);
        var trkOutline = expTrack.gameObject.AddComponent<Outline>();
        trkOutline.effectColor = new Color(0.84f, 0.68f, 0.38f, 0.42f);
        trkOutline.effectDistance = new Vector2(1f, -1f);

        _showcaseExpFill = MakeImage(expTrack.transform, "ShowcaseExpFill", new Color(0.96f, 0.64f, 0.24f, 1f));
        _showcaseExpFill.sprite = UITheme.GetFillSprite();
        _showcaseExpFill.raycastTarget = false;
        _showcaseExpFill.rectTransform.anchorMin = Vector2.zero;
        _showcaseExpFill.rectTransform.anchorMax = new Vector2(0.15f, 1f);
        _showcaseExpFill.rectTransform.offsetMin = Vector2.zero;
        _showcaseExpFill.rectTransform.offsetMax = Vector2.zero;

        _showcaseExpNumbersText = MakeText(rrt, "ShowcaseExpNumbers", "0 / 120", 18, FontStyle.Bold, TextAnchor.MiddleCenter, IvoryText);
        _showcaseExpNumbersText.supportRichText = true;
        var enRt = _showcaseExpNumbersText.rectTransform;
        enRt.anchorMin = enRt.anchorMax = enRt.pivot = new Vector2(0.5f, 1f);
        enRt.anchoredPosition = new Vector2(0f, -666f);
        enRt.sizeDelta = new Vector2(520f, 30f);
        UITheme.AddOutline(_showcaseExpNumbersText.gameObject);

        _showcaseMetaLineText = MakeText(rrt, "ShowcaseMetaLine", "", 12, FontStyle.Normal, TextAnchor.MiddleCenter, MutedGoldText);
        var mlRt = _showcaseMetaLineText.rectTransform;
        mlRt.anchorMin = mlRt.anchorMax = mlRt.pivot = new Vector2(0.5f, 1f);
        mlRt.anchoredPosition = new Vector2(0f, -700f);
        mlRt.sizeDelta = new Vector2(640f, 24f);

        viewGo.SetActive(false);
    }

    private void OnClickSelectAccountAvatar(int avatarIndex)
    {
        if (_isSavingAccountProfile) return;
        GameAudioManager.Play(GameSfxCue.UiClick);
        _editAvatarIndex = Mathf.Clamp(avatarIndex, 0, LobbyNetwork.AvatarCount - 1);
        _hasExplicitAccountStatus = false;
        RefreshAccountProfileView();
    }

    private void RefreshAccountProfileView()
    {
        if (_accountProfileViewRoot == null) return;

        if (_editGridHeaderText != null)
            _editGridHeaderText.text = GameLocalization.Tf(
                "CHOOSE AN AVATAR PORTRAIT   •   {0} HERO CRESTS",
                "เลือกรูปโปรไฟล์ประจำตัว   •   ทั้งหมด {0} แบบ",
                LobbyNetwork.AvatarCount);

        if (_editNameHeaderText != null)
            _editNameHeaderText.text = GameLocalization.T(
                "ACCOUNT DISPLAY NAME",
                "ชื่อโปรไฟล์ที่แสดงในล็อบบี้และเกม");

        if (_editAccountNamePlaceholder != null)
            _editAccountNamePlaceholder.text = GameLocalization.T(
                "Enter your adventurer name...",
                "กรอกชื่อนักผจญภัยของคุณ...");

        if (_editAccountNameInput != null)
            _editAccountNameInput.interactable = !_isSavingAccountProfile;

        Sprite slotGold = GrimoireTheme.GetSlotGoldSprite();
        Sprite slotBronze = GrimoireTheme.GetSlotBronzeSprite();
        Sprite frameNormal = GrimoireTheme.GetRarityNormalSprite();

        for (int i = 0; i < _avatarTiles.Length; i++)
        {
            var tile = _avatarTiles[i];
            if (tile.root == null) continue;

            bool selected = i == _editAvatarIndex;
            if (tile.button != null) tile.button.interactable = !_isSavingAccountProfile;
            if (tile.outerGlow != null) tile.outerGlow.gameObject.SetActive(selected);

            if (tile.backingImg != null)
            {
                Sprite back = selected ? slotGold : slotBronze;
                if (back != null)
                    GrimoireTheme.ApplySliced(tile.backingImg, back, selected ? Color.white : new Color(0.76f, 0.70f, 0.62f, 0.94f));
                else
                    tile.backingImg.color = SlotBgDark;
            }

            if (tile.portraitImg != null)
            {
                Sprite avSp = ResolveLobbyAvatarSprite(i);
                tile.portraitImg.sprite = avSp;
                // การ์ดที่เลือกสว่างเต็มที่ การ์ดที่ยังไม่เลือกหม่นลงสไตล์เรฟรูปที่ 3
                tile.portraitImg.color = selected ? Color.white : new Color(0.56f, 0.53f, 0.50f, 0.94f);
            }

            if (tile.frameOverlayImg != null)
            {
                if (selected && _cleanGoldFrameSprite != null)
                    GrimoireTheme.ApplySliced(tile.frameOverlayImg, _cleanGoldFrameSprite, GoldBright);
                else if (frameNormal != null)
                    GrimoireTheme.ApplySliced(tile.frameOverlayImg, frameNormal, new Color(0.58f, 0.48f, 0.34f, 0.56f));
            }

            if (tile.indexBadgeText != null)
            {
                tile.indexBadgeText.text = $"#{i + 1:00}";
                tile.indexBadgeText.color = selected ? GoldBright : MutedGoldText;
            }

            if (tile.heroNameText != null)
            {
                string title = GameLocalization.IsThai && i < AvatarTitlesTh.Length
                    ? AvatarTitlesTh[i]
                    : AvatarPalette.GetHeroName(i);
                tile.heroNameText.text = title;
                tile.heroNameText.color = selected ? GoldBright : new Color(0.84f, 0.80f, 0.72f, 0.88f);
            }
        }

        // อัปเดตฝั่งขวา (รูปใหญ่ + ชื่อ + EXP)
        if (_showcasePortraitImg != null)
            _showcasePortraitImg.sprite = ResolveLobbyAvatarSprite(_editAvatarIndex);

        Color paletteCol = AvatarPalette.Get(_editAvatarIndex);
        if (_showcaseBannerGlow != null)
            _showcaseBannerGlow.color = Color.Lerp(GoldBright, paletteCol, 0.42f) * new Color(1f, 1f, 1f, 0.22f);

        RefreshAccountProfileShowcaseTextOnly();
    }

    private void RefreshAccountProfileShowcaseTextOnly()
    {
        string raw = _editAccountNameInput != null ? _editAccountNameInput.text : string.Empty;
        string trimmed = raw != null ? raw.Trim() : string.Empty;

        if (_editNameCounterText != null)
        {
            int len = raw != null ? raw.Length : 0;
            _editNameCounterText.text = $"{len} / {GoogleAPI.MaxNameLength}";
            _editNameCounterText.color = len == 0 ? new Color(1f, 0.48f, 0.38f, 1f) : MutedGoldText;
        }

        if (_editAccountStatusText != null)
        {
            if (_hasExplicitAccountStatus && !string.IsNullOrEmpty(_accountProfileStatusMsg))
            {
                _editAccountStatusText.text = _accountProfileStatusMsg;
                _editAccountStatusText.color = _accountProfileStatusColor;
            }
            else
            {
                _editAccountStatusText.text = GameLocalization.T(
                    "Click Save Profile below to sync your display name and portrait to your account and live Lobby.",
                    "กดปุ่ม 'บันทึกโปรไฟล์' ด้านล่างเพื่ออัปเดตชื่อและรูปโปรไฟล์เข้าสู่บัญชีและหน้าล็อบบี้ทันที");
                _editAccountStatusText.color = MutedGoldText;
            }
        }

        if (_showcaseDisplayNameText != null)
        {
            string displayTitle = string.IsNullOrEmpty(trimmed)
                ? GameLocalization.T("ADVENTURER", "นักผจญภัย")
                : trimmed;
            _showcaseDisplayNameText.text = GameLocalization.IsThai ? displayTitle : displayTitle.ToUpperInvariant();
        }

        if (_showcaseArchetypeText != null)
        {
            int idx = Mathf.Clamp(_editAvatarIndex, 0, LobbyNetwork.AvatarCount - 1);
            if (GameLocalization.IsThai && idx < AvatarTitlesTh.Length)
            {
                _showcaseArchetypeText.text = $"{AvatarTitlesTh[idx]}   •   รูปโปรไฟล์ #{idx + 1:00}";
            }
            else
            {
                string spacedHero = BuildSpacedUppercase(AvatarPalette.GetHeroName(idx));
                _showcaseArchetypeText.text = $"{spacedHero}   •   #{idx + 1:00}";
            }
        }

        // แสดงความคืบหน้า EXP / Level / Gold จริงของช่องโปรไฟล์ฮีโร่ที่เลือกไว้
        var summary = CharacterProfileManager.GetSlotSummary(_selectedProfileSlot);
        int lvl = Mathf.Clamp(summary.IsCreated && summary.Level > 0 ? summary.Level : 1, 1, PlayerCombat.MaxLevel);
        int exp = summary.IsCreated ? Mathf.Max(0, summary.Experience) : 0;
        int nextExp = Mathf.Max(100, lvl * 120);
        float expFrac = lvl >= PlayerCombat.MaxLevel ? 1f : Mathf.Clamp01(exp / (float)nextExp);

        if (_showcaseExpLabelText != null)
            _showcaseExpLabelText.text = GameLocalization.Tf("•   LEVEL {0}   •   EXP   •", "•   เลเวล {0}   •   ค่าประสบการณ์   •", lvl);

        if (_showcaseExpFill != null)
            _showcaseExpFill.rectTransform.anchorMax = new Vector2(Mathf.Max(0.06f, expFrac), 1f);

        if (_showcaseExpNumbersText != null)
        {
            _showcaseExpNumbersText.text = lvl >= PlayerCombat.MaxLevel
                ? "<color=#F8E8B0>MAX LEVEL</color>"
                : $"<color=#F5F0E3>{exp:N0}</color><color=#9E927A> / {nextExp:N0}</color>";
        }

        if (_showcaseMetaLineText != null)
        {
            string heroLabel = summary.IsCreated
                ? CharacterRosterCatalog.Get(summary.CharacterId).DisplayName
                : GameLocalization.T("No Hero Selected", "ยังไม่ได้เลือกฮีโร่");
            int gold = summary.IsCreated ? summary.Gold : 0;
            _showcaseMetaLineText.text = GameLocalization.Tf(
                "Active Hero: {0}   •   Gold: {1:N0} G   •   Avatar #{2:00} / {3}",
                "ฮีโร่ที่ใช้งาน: {0}   •   เงินทอง: {1:N0} G   •   รูปโปรไฟล์ #{2:00} / {3}",
                heroLabel, gold, _editAvatarIndex + 1, LobbyNetwork.AvatarCount);
        }
    }

    private static string BuildSpacedUppercase(string input)
    {
        if (string.IsNullOrEmpty(input)) return string.Empty;
        string up = input.ToUpperInvariant();
        var sb = new System.Text.StringBuilder(up.Length * 2);
        for (int i = 0; i < up.Length; i++)
        {
            if (i > 0) sb.Append(' ');
            sb.Append(up[i]);
        }
        return sb.ToString();
    }

    // ------------------------------------------------------------------ Procedural Dark-Fantasy Artwork

    private void BuildProceduralSprites()
    {
        _radialBackdropSprite = CreateRadialBackdropSprite();
        _astrolabeSprite = CreateAstrolabeSprite();
        _ringMedallionSprite = CreateRingMedallionSprite();
        _circleFillSprite = CreateCircleFillSprite();
        _cleanGoldFrameSprite = CreateCleanGoldFrameSprite();
        _bottomFadeSprite = CreateVerticalFadeSprite(darkAtBottom: true);
        _topFadeSprite = CreateVerticalFadeSprite(darkAtBottom: false);
        _floorGlowSprite = CreateFloorGlowSprite();
        _verticalBannerSprite = CreateVerticalBannerSprite();
    }

    private Sprite CreateVerticalBannerSprite()
    {
        const int w = 64;
        const int h = 256;
        var tex = new Texture2D(w, h, TextureFormat.RGBA32, false)
        {
            filterMode = FilterMode.Bilinear,
            wrapMode = TextureWrapMode.Clamp
        };
        var px = new Color[w * h];
        Color topCol = new Color(0.46f, 0.34f, 0.20f, 0.36f);
        Color midCol = new Color(0.28f, 0.20f, 0.12f, 0.26f);
        Color botCol = new Color(0.05f, 0.04f, 0.03f, 0.00f);

        for (int y = 0; y < h; y++)
        {
            float t = y / (float)(h - 1); // 0 = bottom, 1 = top
            Color rowCol = t > 0.45f
                ? Color.Lerp(midCol, topCol, (t - 0.45f) / 0.55f)
                : Color.Lerp(botCol, midCol, t / 0.45f);
            for (int x = 0; x < w; x++)
            {
                float nx = Mathf.Abs((x / (float)(w - 1)) * 2f - 1f);
                float edgeSoft = 1f - Mathf.Pow(nx, 6f) * 0.28f;
                Color c = rowCol;
                c.a *= edgeSoft;
                px[y * w + x] = c;
            }
        }
        tex.SetPixels(px);
        tex.Apply();
        var sp = Sprite.Create(tex, new Rect(0, 0, w, h), new Vector2(0.5f, 0.5f));
        _generatedTextures.Add(tex);
        _generatedSprites.Add(sp);
        return sp;
    }

    private Sprite CreateRadialBackdropSprite()
    {
        const int sz = 256;
        var tex = new Texture2D(sz, sz, TextureFormat.RGBA32, false)
        {
            filterMode = FilterMode.Bilinear,
            wrapMode = TextureWrapMode.Clamp
        };
        var px = new Color[sz * sz];
        Color centerCol = new Color(0.25f, 0.19f, 0.115f, 1f);
        Color midCol = new Color(0.11f, 0.085f, 0.058f, 1f);
        Color edgeCol = new Color(0.032f, 0.025f, 0.020f, 1f);

        for (int y = 0; y < sz; y++)
        {
            float dy = (y / (float)(sz - 1) - 0.52f) * 1.65f;
            for (int x = 0; x < sz; x++)
            {
                float dx = (x / (float)(sz - 1) - 0.50f) * 2.0f;
                float r = Mathf.Clamp01(Mathf.Sqrt(dx * dx + dy * dy));
                Color c = r < 0.45f
                    ? Color.Lerp(centerCol, midCol, r / 0.45f)
                    : Color.Lerp(midCol, edgeCol, (r - 0.45f) / 0.55f);
                px[y * sz + x] = c;
            }
        }
        tex.SetPixels(px);
        tex.Apply();
        var sp = Sprite.Create(tex, new Rect(0, 0, sz, sz), new Vector2(0.5f, 0.5f));
        _generatedTextures.Add(tex);
        _generatedSprites.Add(sp);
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
        _generatedTextures.Add(tex);
        _generatedSprites.Add(sp);
        return sp;
    }

    private Sprite CreateRingMedallionSprite()
    {
        const int sz = 256;
        var tex = new Texture2D(sz, sz, TextureFormat.RGBA32, false)
        {
            filterMode = FilterMode.Bilinear,
            wrapMode = TextureWrapMode.Clamp
        };
        var px = new Color[sz * sz];
        float half = (sz - 1) * 0.5f;
        Color centerCol = new Color(0.115f, 0.095f, 0.075f, 0.96f);
        Color edgeDark = new Color(0.055f, 0.045f, 0.038f, 0.98f);

        for (int y = 0; y < sz; y++)
        {
            float ny = (y - half) / half;
            for (int x = 0; x < sz; x++)
            {
                float nx = (x - half) / half;
                float r = Mathf.Sqrt(nx * nx + ny * ny);
                if (r > 1f)
                {
                    px[y * sz + x] = Color.clear;
                }
                else
                {
                    float outerRing = RingAlpha(r, 0.945f, 0.036f);
                    float innerRing = RingAlpha(r, 0.855f, 0.014f) * 0.55f;
                    float ring = Mathf.Max(outerRing, innerRing);
                    float edgeFade = Mathf.Clamp01((1f - r) / 0.025f);
                    Color baseFill = Color.Lerp(centerCol, edgeDark, Mathf.Clamp01(r * 1.05f));
                    Color rimCol = Color.Lerp(GoldAntique, GoldBright, Mathf.Clamp01((ny + 1f) * 0.5f) * 0.65f);
                    Color c = Color.Lerp(baseFill, rimCol, ring);
                    c.a = Mathf.Max(baseFill.a * edgeFade, ring * edgeFade);
                    px[y * sz + x] = c;
                }
            }
        }
        tex.SetPixels(px);
        tex.Apply();
        var sp = Sprite.Create(tex, new Rect(0, 0, sz, sz), new Vector2(0.5f, 0.5f));
        _generatedTextures.Add(tex);
        _generatedSprites.Add(sp);
        return sp;
    }

    private Sprite CreateCircleFillSprite()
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
                float a = Mathf.Clamp01((1f - r) / 0.035f);
                px[y * sz + x] = new Color(1f, 1f, 1f, a);
            }
        }
        tex.SetPixels(px);
        tex.Apply();
        var sp = Sprite.Create(tex, new Rect(0, 0, sz, sz), new Vector2(0.5f, 0.5f));
        _generatedTextures.Add(tex);
        _generatedSprites.Add(sp);
        return sp;
    }

    /// <summary>กรอบทองบางคมกริบ 9-Sliced (3px bevel + 4 มุมเพชรจิ๋ว) โปร่งใส 100% ตรงกลาง ไม่มีพิกเซลล้นมุมและไม่บังข้อความ</summary>
    private Sprite CreateCleanGoldFrameSprite()
    {
        const int sz = 64;
        var tex = new Texture2D(sz, sz, TextureFormat.RGBA32, false)
        {
            filterMode = FilterMode.Bilinear,
            wrapMode = TextureWrapMode.Clamp
        };
        var px = new Color[sz * sz];

        for (int y = 0; y < sz; y++)
        {
            for (int x = 0; x < sz; x++)
            {
                int dx = Mathf.Min(x, sz - 1 - x);
                int dy = Mathf.Min(y, sz - 1 - y);
                int d = Mathf.Min(dx, dy);

                float a = 0f;
                float lum = 1f;
                if (d == 0) { a = 0.72f; lum = 0.78f; }
                else if (d == 1 || d == 2) { a = 1.00f; lum = 1.00f; }
                else if (d == 3) { a = 0.55f; lum = 0.85f; }
                else if (d == 4) { a = 0.18f; lum = 0.90f; }

                // เติมประกายทองจิ๋วที่ 4 มุมด้านใน (dx+dy <= 9) ให้หรูหราแต่ไม่กินเนื้อที่ข้อความ
                if (dx <= 6 && dy <= 6 && dx + dy <= 8 && d >= 2)
                {
                    a = Mathf.Max(a, 0.92f);
                    lum = 1.00f;
                }

                px[y * sz + x] = new Color(lum, lum, lum, a);
            }
        }
        tex.SetPixels(px);
        tex.Apply();
        var sp = Sprite.Create(tex, new Rect(0, 0, sz, sz), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect, new Vector4(12, 12, 12, 12));
        _generatedTextures.Add(tex);
        _generatedSprites.Add(sp);
        return sp;
    }

    private Sprite CreateVerticalFadeSprite(bool darkAtBottom)
    {
        const int w = 4;
        const int h = 64;
        var tex = new Texture2D(w, h, TextureFormat.RGBA32, false)
        {
            filterMode = FilterMode.Bilinear,
            wrapMode = TextureWrapMode.Clamp
        };
        var px = new Color[w * h];
        for (int y = 0; y < h; y++)
        {
            float t = y / (float)(h - 1); // 0 = bottom, 1 = top
            float a = darkAtBottom
                ? Mathf.Pow(1f - t, 1.45f) * 0.88f
                : Mathf.Pow(t, 1.55f) * 0.80f;
            Color c = new Color(0.035f, 0.028f, 0.022f, a);
            for (int x = 0; x < w; x++) px[y * w + x] = c;
        }
        tex.SetPixels(px);
        tex.Apply();
        var sp = Sprite.Create(tex, new Rect(0, 0, w, h), new Vector2(0.5f, 0.5f));
        _generatedTextures.Add(tex);
        _generatedSprites.Add(sp);
        return sp;
    }

    private Sprite CreateFloorGlowSprite()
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
                float a = Mathf.Pow(Mathf.Clamp01(1f - r), 2.2f);
                px[y * sz + x] = new Color(1f, 1f, 1f, a);
            }
        }
        tex.SetPixels(px);
        tex.Apply();
        var sp = Sprite.Create(tex, new Rect(0, 0, sz, sz), new Vector2(0.5f, 0.5f));
        _generatedTextures.Add(tex);
        _generatedSprites.Add(sp);
        return sp;
    }

    private static float RingAlpha(float r, float radius, float halfWidth)
    {
        float d = Mathf.Abs(r - radius);
        return Mathf.Clamp01(1f - d / halfWidth);
    }

    private void CleanupGeneratedAssets()
    {
        for (int i = 0; i < _generatedSprites.Count; i++)
            if (_generatedSprites[i] != null) Destroy(_generatedSprites[i]);
        _generatedSprites.Clear();
        for (int i = 0; i < _generatedTextures.Count; i++)
            if (_generatedTextures[i] != null) Destroy(_generatedTextures[i]);
        _generatedTextures.Clear();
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
