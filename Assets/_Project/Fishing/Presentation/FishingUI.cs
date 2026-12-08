using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// Full Fishing UI Suite powered by authentic Grimoire RPG assets (GrimoireTheme):
///  - Open-world HUD stays 100% clean: Book & Status Bar (รูป 1 + รูป 2) live exclusively inside Angler Kai [G]
///  - Active fishing overlays only appear when casting/biting/reeling/catching (รูป 3 + รูป 4) using Grimoire_DialogBox,
///    Grimoire_CastBarFrame, Grimoire_BannerRed, Grimoire_WoodFrame, Grimoire_SlotGold/Bronze & Grimoire_CornerGold
///  - 2-Page Leather Book at Angler Kai with Bag/Orders, Rods/Reels, Scroll+Banner Bait Shop, 4x5 Fishpedia & Status Footer
///  - Clean [Esc] consumption, scene/death auto-close, Zero-GC overlay updates, and full TH/EN vertical-safe localization
/// </summary>
[DisallowMultipleComponent]
public sealed class FishingUI : MonoBehaviour
{
    public static FishingUI Instance { get; private set; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatic()
    {
        Instance = null;
        s_rouletteWheelSprite = null;
    }

    private static Sprite s_rouletteWheelSprite;

    public static FishingUI EnsureExists()
    {
        if (Instance != null) return Instance;
        var existing = FindAnyObjectByType<FishingUI>();
        if (existing != null)
        {
            Instance = existing;
            return existing;
        }
        var go = new GameObject("FishingUI");
        return go.AddComponent<FishingUI>();
    }

    private enum NpcTab
    {
        BagBounties = 0,
        RodsReels = 1,
        BaitControls = 2,
        Fishpedia = 3,
        GachaVfx = 4,
        VfxBook = 5
    }

    private enum PediaSortMode
    {
        CatalogOrder = 0,
        CaughtFirst = 1,
        RarityDesc = 2
    }

    public bool IsNpcModalOpen { get; private set; }
    private static int s_lastModalClosedFrame = -1;
    public static bool WasModalClosedThisFrame => Time.frameCount == s_lastModalClosedFrame;

    private Canvas _canvas;
    private Canvas _hudCanvas;
    private Font _font;
    private NpcTab _activeTab = NpcTab.BagBounties;
    private PediaSortMode _pediaSortMode = PediaSortMode.CatalogOrder;
    private bool _pushedBlocker;
    private bool _forceModalRefresh;
    private bool _resetJournalScrollOnRefresh;
    private bool _openedWithLocalPlayer;
    private int _selectedBaitShopIdx;
    private int _rebindingSlot; // 0=none, 1=rod, 2=bait, 3=logbook

    // Pack Rare+ Confirmation Popup inside Kai's Grimoire
    private GameObject _packConfirmGo;
    private Text _packConfirmTitle;
    private Text _packConfirmBody;
    private Text _packConfirmOkText;
    private Text _packConfirmCancelText;
    private int _packConfirmSlotIdx = -1;

    // Overlays (Toast, Cast Charge, Waiting, Bite, Reeling Panel, Catch Card)
    private GameObject _toastGo;
    private Text _toastText;
    private string _modalToastMsg;
    private Color _modalToastCol = Color.white;
    private float _modalToastUntil;

    private GameObject _chargeGo;
    private Button _autoFishBtn;
    private Image _autoFishBtnBg;
    private Text _autoFishBtnText;
    private Image _chargeFill;
    private Image _chargeZoneBadgeImg;
    private Text _chargeLabel;
    private int _lastChargePct = -1;
    private bool _lastChargeWater;
    private bool _lastChargeHotspot;
    private bool _lastChargeThai;
    private FishingZoneKind _lastChargeZone = (FishingZoneKind)(-1);

    private GameObject _waitGo;
    private Image _waitZoneBadgeImg;
    private Text _waitText;
    private int _lastWaitDot = -1;
    private string _lastWaitBaitId;
    private int _lastWaitBaitQty = -1;
    private bool _lastWaitThai;
    private FishingZoneKind _lastWaitZone = (FishingZoneKind)(-1);
    private static readonly string[] s_waitDots = { ".", "..", "..." };

    private GameObject _biteGo;
    private Image _biteFill;
    private Text _biteText;
    private bool _lastBiteThai;

    private GameObject _reelPanelGo;
    private RectTransform _reelPanelRt;
    private static readonly Vector2 ReelPanelBasePos = new Vector2(252f, 10f);
    private RectTransform _trackerRect;
    private Image _trackerImg;
    private RectTransform _fishMarkerRect;
    private Text _reelCatchHeaderText;
    private Text _reelTensionHeaderText;
    private Text _reelFishTitleText;
    private GameObject _surgeBannerGo;
    private Text _surgeBannerText;
    private Image _tensionFill;
    private Image _progressFill;
    private FishSpeciesDef _lastReelFish;
    private bool _lastReelThai;
    private bool _lastReelStunned;
    private int _lastSurgeTenths = -1;
    private bool _lastSurgeThai;

    // Catch Result Card (รูป 3 — ยิ่งระดับสูง ยิ่งอลังการ ไม่มีกรอบทึบบัง)
    private GameObject _catchCardGo;
    private Image _catchInnerPageImg;
    private Image _catchRibbonBg;
    private Image _catchZoneBadgeImg;
    private Image _catchMedalImg;
    private readonly Image[] _catchTierStars = new Image[5];
    private GameObject _catchPbSealGo;
    private Text _catchRarityText;
    private Text _catchNameText;
    private Text _catchStatsText;
    private Text _catchBadgesText;
    private Text _catchDescText;
    private Text _catchContinueText;
    private FishingController.CatchSummary _renderedCatch;
    private bool _hasRenderedCatch;
    private float _catchCardOpenedAt;

    // Angler Kai Field Journal Book Modal (รูป 1 + รูป 2 inside Kai)
    private GameObject _npcModalGo;
    private readonly Image[] _tabBg = new Image[6];
    private readonly RectTransform[] _tabRt = new RectTransform[6];
    private readonly Text[] _tabText = new Text[6];
    private readonly Image[] _tabAlertBadge = new Image[6];
    private Text _sidebarHeaderText;
    private Text _sidebarGoldText;
    private Text _sidebarBagText;
    private Text _kaiStatusFooterText; // Houses รูป 2 Telemetry neatly inside Kai

    // Journal Spread (Tabs 0..1)
    private GameObject _journalSpreadGo;
    private RectTransform _journalLeftRoot;
    private RectTransform _journalRightContent;
    private ScrollRect _journalRightScroll;
    private readonly List<GameObject> _dynamicRows = new List<GameObject>(48);
    private readonly List<(RawImage raw, GameObject qMark, string fishId)> _bagThumbEntries = new List<(RawImage, GameObject, string)>(24);

    // Dirty check cache for Kai modal
    private int _lastModalGold = -1;
    private FishingTimeOfDay _lastModalTime = (FishingTimeOfDay)(-1);
    private FishingWeatherKind _lastModalWeather = (FishingWeatherKind)(-1);
    private bool _lastModalHotspot;
    private FishingHotspotKind _lastModalHotspotKind = (FishingHotspotKind)(-1);
    private int _lastModalHotspotSec = -1;
    private int _lastModalBagCount = -1;
    private int _lastModalPediaCount = -1;
    private int _lastModalBounties = -1;
    private int _lastModalStreak = -1;
    private int _lastModalParty = -1;
    private float _lastModalRoomWeight = -1f;
    private bool _lastModalThai;
    private int _lastModalRodTier = int.MinValue;
    private bool _lastModalHasRod;
    private string _lastModalBaitId;
    private int _lastModalBaitQty = -1;
    private Key _lastModalRodKey = Key.None;
    private Key _lastModalBaitKey = Key.None;
    private Key _lastModalLogKey = Key.None;
    private int _lastModalGachaTickets = -1;
    private int _lastModalOwnedVfx = -1;
    private int _lastModalGachaPulls = -1;
    private int _lastModalVfxMsMask = -1;
    private string _lastModalEquippedVfxId;

    // Tab 4: Gachapon Roulette Wheel (อิงโครงสร้าง Reference รูป 1)
    private GameObject _gachaSpreadGo;
    private RectTransform _gachaWheelRt;
    private RectTransform _gachaPointerRt;
    private Image _gachaWheelCenterBg;
    private Image _gachaWheelCenterIcon;
    private GameObject _gachaRateTooltipGo;
    private Text _gachaRateTooltipText;
    private Text _gachaPullsCountText;
    private Text _gachaDeckTicketText;
    private Text _gachaDeckGoldText;
    private Text _gachaEpicPityText;
    private Image _gachaEpicPityFill;
    private Text _gachaLegPityText;
    private Image _gachaLegPityFill;
    private Button _gachaPull1Btn;
    private Text _gachaPull1BtnText;
    private Button _gachaPull10Btn;
    private Text _gachaPull10BtnText;
    private Button _gachaSkipSpinBtn;
    private Text _gachaGoVfxBookBtnText;
    private Text _gachaPoolBtnText;
    private Text _gachaChaseBannerText;

    // Wheel Spin Kinematics
    private bool _isWheelSpinning;
    private float _wheelSpinElapsed;
    private float _wheelSpinDuration = 1.65f;
    private float _wheelStartAngle;
    private float _wheelTargetAngle;
    private int _wheelLastTickSector = -1;

    // Gacha Result Sequential Reveal Modal (อิงโครงสร้าง Reference รูป 2)
    private GameObject _gachaResultModalGo;
    private Text _gachaResHeaderTitle;
    private Text _gachaResSubSummary;
    private readonly GameObject[] _resCardGo = new GameObject[10];
    private readonly RectTransform[] _resCardRt = new RectTransform[10];
    private readonly Image[] _resCardBg = new Image[10];
    private readonly Image[] _resCardGlowRim = new Image[10];
    private readonly Image[] _resCardMedalBg = new Image[10];
    private readonly Image[] _resCardMedalStar = new Image[10];
    private readonly Text[] _resCardHeadline = new Text[10];
    private readonly Text[] _resCardName = new Text[10];
    private readonly Text[] _resCardStats = new Text[10];
    private Button _resRevealAllBtn;
    private Text _resRevealAllBtnText;
    private Text _resConfirmBtnText;
    private Text _resGoBookBtnText;
    private readonly List<RodVfxRollOutcome> _lastGachaOutcomes = new List<RodVfxRollOutcome>(10);
    private int _resRevealedCount;
    private float _resNextRevealAt;
    private readonly float[] _resCardPopAge = new float[10];

    // Prize Pool Preview Modal (ดูของรางวัลทั้งหมด 50 แบบ + โอกาส)
    private GameObject _gachaPoolModalGo;
    private Text _gachaPoolModalTitle;
    private int _gachaPoolFilterTier = -1;
    private readonly Text[] _gachaPoolFilterLbls = new Text[6];
    private ScrollRect _gachaPoolScroll;
    private readonly GameObject[] _gachaPoolRows = new GameObject[55];
    private readonly Image[] _gachaPoolRowBg = new Image[55];
    private readonly Image[] _gachaPoolRowOrb = new Image[55];
    private readonly Text[] _gachaPoolRowTitle = new Text[55];
    private readonly Text[] _gachaPoolRowStats = new Text[55];
    private readonly Text[] _gachaPoolRowRate = new Text[55];

    // Tab 5: Dedicated VFX Collection Book (เหมือนหน้าสมุดสะสมปลา + สวมใส่เอฟเฟค)
    private GameObject _vfxBookSpreadGo;
    private Image _vfxBannerBg;
    private Text _vfxBannerTitle;
    private Text _vfxRarityPillText;
    private Image _vfxDetailMedalImg;
    private RectTransform _vfxPreviewSpinRt;
    private Image _vfxPreviewOrbBg;
    private Image _vfxPreviewOrbStar;
    private Text _vfxPreviewShapeMeta;
    private Text _vfxBonusStatsText;
    private Text _vfxDescText;
    private Button _vfxEquipBtn;
    private Text _vfxEquipBtnText;
    private Button _vfxClearBtn;
    private Text _vfxClearBtnText;
    private Text _vfxMilestoneTitleText;
    private Image _vfxMilestoneBarFill;
    private Button _vfxMilestoneBtn;
    private Text _vfxMilestoneBtnText;
    private Text _vfxCounterText;
    private Text _vfxFilterPrefixText;
    private Text _vfxFilterBtnText;
    private ScrollRect _vfxGridScroll;
    private int _selectedVfxBookIdx = 0;
    private int _vfxBookFilterMode = 0; // 0=All, 1=Owned, 2..6=Tier 1..5
    private readonly GameObject[] _vfxSlotGo = new GameObject[55];
    private readonly Image[] _vfxSlotBg = new Image[55];
    private readonly Image[] _vfxSlotOrb = new Image[55];
    private readonly Image[] _vfxSlotEquipStar = new Image[55];
    private readonly Image[] _vfxSlotLock = new Image[55];

    // Fishpedia 2-Page Spread (Tab 3)
    private GameObject _fishpediaSpreadGo;
    private RawImage _pediaLiveView;
    private Text _pediaBannerTitle;
    private Image _pediaBannerBg;
    private Image _pediaRarityPillBg;
    private Text _pediaRarityPillText;
    private Image _pediaZoneBadgeImg;
    private Text _pediaZoneBadgeText;
    private GameObject _pediaRecordSealGo;
    private Text _pediaHabitatText;
    private Text _pediaCountText;
    private Text _pediaBiggestDividerText;
    private Text _pediaBiggestStatsText;
    private Text _pediaDescText;
    private Text _pediaMilestoneTitleText;
    private Image _pediaMilestoneBarFill;
    private Button _pediaMilestoneBtn;
    private Text _pediaMilestoneBtnText;

    private Text _pediaCounterText;
    private Text _pediaSortPrefixText;
    private Text _pediaSortBtnText;
    private ScrollRect _pediaGridScroll;
    private int _selectedFishCatalogIdx;
    private const int PediaSlotCapacity = 21;
    private readonly FishSpeciesDef[] _sortedFish = new FishSpeciesDef[PediaSlotCapacity];
    private readonly Image[] _pediaSlotBg = new Image[PediaSlotCapacity];
    private readonly Image[] _pediaSlotRarityFrame = new Image[PediaSlotCapacity];
    private readonly RawImage[] _pediaSlotThumb = new RawImage[PediaSlotCapacity];
    private readonly Image[] _pediaSlotCornerStar = new Image[PediaSlotCapacity];

    // Bait Shop 2-Page Spread (Tab 2)
    private GameObject _baitShopSpreadGo;
    private Text _baitScrollTitle;
    private Image _baitScrollIconImg;
    private Text _baitScrollIconFallbackQ;
    private Text _baitScrollOwnedQty;
    private readonly Image[] _baitScrollStars = new Image[5];
    private Text _baitStatSpeedLbl;
    private Image _baitStatSpeedFill;
    private Text _baitStatLuckLbl;
    private Image _baitStatLuckFill;
    private Text _baitStatNightLbl;
    private Image _baitStatNightFill;
    private Text _baitScrollDesc;
    private Button _baitScrollEquipBtn;
    private Text _baitScrollEquipBtnText;

    private Text _baitRackHeader;
    private readonly Image[] _baitRackBannerBg = new Image[3];
    private readonly Image[] _baitRackIconImg = new Image[3];
    private readonly Text[] _baitRackIconFallbackQ = new Text[3];
    private readonly Text[] _baitRackTitle = new Text[3];
    private readonly Text[] _baitRackEquippedTag = new Text[3];
    private readonly Text[] _baitRackPrice = new Text[3];
    private Button _baitRackBuyBtn;
    private Text _baitRackBuyBtnText;
    private Text _baitRackWalletText;
    private Text _baitRackTapHint;
    private Text _baitKeyHeaderText;
    private readonly Text[] _baitKeyRowLabel = new Text[3];
    private readonly Text[] _baitKeyBtnText = new Text[3];
    private Text _baitKeyResetText;
    private Text _baitKeyTipText;

    // ------------------------------------------------------------------ Lifecycle

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;
        _font = UITheme.GetFont();
        BuildCanvasAndAllPanels();
        FishingInventoryState.Changed += OnInventoryChanged;
        SceneManager.sceneLoaded += OnSceneLoaded;
        GameLocalization.LanguageChanged += OnLanguageChanged;
    }

    private void OnDisable()
    {
        PopBlockerIfOwned();
        FishpediaPreviewStudio.Instance?.StopLivePreview();
    }

    private void OnDestroy()
    {
        FishingInventoryState.Changed -= OnInventoryChanged;
        SceneManager.sceneLoaded -= OnSceneLoaded;
        GameLocalization.LanguageChanged -= OnLanguageChanged;
        FishpediaPreviewStudio.Instance?.StopLivePreview();
        PopBlockerIfOwned();
        if (Instance == this) Instance = null;
    }

    private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        HidePackConfirmModal();
        if (IsNpcModalOpen)
            CloseNpcModal();
        _hasRenderedCatch = false;
    }

    private void OnInventoryChanged()
    {
        _forceModalRefresh = true;
    }

    private void OnLanguageChanged()
    {
        _lastChargePct = -1;
        _lastWaitDot = -1;
        _lastWaitZone = (FishingZoneKind)(-1);
        _lastBiteThai = !GameLocalization.IsThai;
        _lastReelThai = !GameLocalization.IsThai;
        _lastSurgeThai = !GameLocalization.IsThai;
        _hasRenderedCatch = false;
        _forceModalRefresh = true;
        if (IsNpcModalOpen)
            RefreshModalContents();
    }

    // ------------------------------------------------------------------ Modal Controls (Strictly inside Angler Kai)

    public void OpenNpcModal(AnglerNpcInteractable npc)
    {
        IsNpcModalOpen = true;
        if (!FishingInventoryState.HasRod)
            _activeTab = NpcTab.RodsReels;
        else if (FishingInventoryState.FishBagCount > 0)
            _activeTab = NpcTab.BagBounties;

        _resetJournalScrollOnRefresh = true;
        ShowModalInternal();
    }

    public void OpenFishpediaStandalone()
    {
        IsNpcModalOpen = true;
        _activeTab = NpcTab.Fishpedia;
        _resetJournalScrollOnRefresh = true;
        ShowModalInternal();
    }

    private void ShowModalInternal()
    {
        _openedWithLocalPlayer = PlayerCombat.Local != null;
        if (_npcModalGo != null)
            _npcModalGo.SetActive(true);

        if (!_pushedBlocker)
        {
            GameplayInput.PushBlocker("FishingUI_NpcModal");
            _pushedBlocker = true;
        }
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;

        GameAudioManager.Play(GameSfxCue.UiOpen);
        _forceModalRefresh = true;
        RefreshModalContents();
    }

    public void CloseNpcModal()
    {
        if (!IsNpcModalOpen) return;
        HidePackConfirmModal();
        HideGachaResultModal();
        HideGachaPoolModal();
        if (_gachaRateTooltipGo != null) _gachaRateTooltipGo.SetActive(false);
        if (_isWheelSpinning)
        {
            _isWheelSpinning = false;
            if (_gachaWheelRt != null)
                _gachaWheelRt.localRotation = Quaternion.Euler(0f, 0f, _wheelTargetAngle);
            if (_gachaPointerRt != null)
                _gachaPointerRt.localRotation = Quaternion.identity;
        }
        if (_gachaSkipSpinBtn != null) _gachaSkipSpinBtn.gameObject.SetActive(false);
        if (_gachaPull1Btn != null) _gachaPull1Btn.interactable = true;
        if (_gachaPull10Btn != null) _gachaPull10Btn.interactable = true;
        IsNpcModalOpen = false;
        s_lastModalClosedFrame = Time.frameCount;
        _openedWithLocalPlayer = false;
        _rebindingSlot = 0;
        if (_npcModalGo != null) _npcModalGo.SetActive(false);
        FishpediaPreviewStudio.Instance?.StopLivePreview();
        PopBlockerIfOwned();
        GameAudioManager.Play(GameSfxCue.UiClose);
    }

    private void PopBlockerIfOwned()
    {
        if (_pushedBlocker)
        {
            GameplayInput.PopBlocker("FishingUI_NpcModal");
            _pushedBlocker = false;
        }
    }

    private void Update()
    {
        var kb = Keyboard.current;
        PlayerCombat local = PlayerCombat.Local;

        if (IsNpcModalOpen)
        {
            if ((local != null && local.IsDead) || (_openedWithLocalPlayer && local == null))
            {
                CloseNpcModal();
            }
            else if (_rebindingSlot > 0 && kb != null)
            {
                if (kb.escapeKey.wasPressedThisFrame && !GrimoireConfirmModalUI.IsAnyOpen && !GameplayInput.WasEscapeConsumedThisFrame)
                {
                    GameplayInput.MarkEscapeConsumed();
                    _rebindingSlot = 0;
                    _forceModalRefresh = true;
                }
                else
                {
                    var allKeys = kb.allKeys;
                    for (int i = 0; i < allKeys.Count; i++)
                    {
                        var ctrl = allKeys[i];
                        if (ctrl != null && ctrl.wasPressedThisFrame && ctrl.keyCode != Key.None)
                        {
                            ApplyFishingRebindKey(_rebindingSlot, ctrl.keyCode);
                            break;
                        }
                    }
                }
            }
            else if (kb != null && kb.escapeKey.wasPressedThisFrame && !GrimoireConfirmModalUI.IsAnyOpen && !GameplayInput.WasEscapeConsumedThisFrame)
            {
                GameplayInput.MarkEscapeConsumed();
                if (_gachaResultModalGo != null && _gachaResultModalGo.activeSelf)
                    HideGachaResultModal();
                else if (_gachaPoolModalGo != null && _gachaPoolModalGo.activeSelf)
                    HideGachaPoolModal();
                else if (_packConfirmGo != null && _packConfirmGo.activeSelf)
                    HidePackConfirmModal();
                else
                    CloseNpcModal();
            }
            else if (kb != null && kb[FishingController.KeyPrefs.LogbookKey].wasPressedThisFrame &&
                     (_packConfirmGo == null || !_packConfirmGo.activeSelf) &&
                     (_gachaResultModalGo == null || !_gachaResultModalGo.activeSelf) &&
                     (_gachaPoolModalGo == null || !_gachaPoolModalGo.activeSelf) &&
                     _activeTab == NpcTab.Fishpedia)
            {
                CloseNpcModal();
            }
            else
            {
                RefreshModalContentsIfDirty();
                UpdateGachaWheelAndRevealAnimations();
                if (FishpediaPreviewStudio.Instance != null && FishpediaPreviewStudio.Instance.ConsumeReadyThumbDirtyFlag())
                {
                    if (_activeTab == NpcTab.Fishpedia)
                        RefreshFishpediaGridThumbnailsOnly();
                    else if (_activeTab == NpcTab.BagBounties)
                        RefreshBagRowThumbnailsOnly();
                }
            }
        }

        UpdateActiveMinigameOverlays();
    }

    // ------------------------------------------------------------------ Active Fishing Overlays (รูป 3 & รูป 4)

    private void UpdateActiveMinigameOverlays()
    {
        FishingController fc = FishingController.LocalInstance;
        FishingController.FishingState state = fc != null ? fc.State : FishingController.FishingState.StanceOff;
        bool isTh = GameLocalization.IsThai;

        // Toast
        bool showCtrlToast = fc != null && !string.IsNullOrEmpty(fc.StatusToastMessage) && Time.time < fc.StatusToastUntil;
        bool showModalToast = !showCtrlToast && !string.IsNullOrEmpty(_modalToastMsg) && Time.time < _modalToastUntil;
        bool showToast = showCtrlToast || showModalToast;
        if (_toastGo.activeSelf != showToast)
        {
            _toastGo.SetActive(showToast);
            if (showToast) _toastGo.transform.SetAsLastSibling();
        }
        if (showToast)
        {
            string msg = showCtrlToast ? fc.StatusToastMessage : _modalToastMsg;
            Color col = showCtrlToast ? fc.StatusToastColor : _modalToastCol;
            if (!string.Equals(_toastText.text, msg, StringComparison.Ordinal))
            {
                _toastText.text = msg;
                _toastGo.transform.SetAsLastSibling();
            }
            _toastText.color = col;
        }

        // Compact non-intrusive Auto-Fishing toggle pill (แสดงเฉพาะตอนถือไม้เบ็ดและอยู่ในพื้นที่ตกปลาเท่านั้น!)
        bool showAutoBtn = fc != null && fc.CanShowAutoFishingButton && !IsNpcModalOpen;
        if (_autoFishBtn != null)
        {
            if (_autoFishBtn.gameObject.activeSelf != showAutoBtn)
                _autoFishBtn.gameObject.SetActive(showAutoBtn);
            if (showAutoBtn)
            {
                bool autoOn = fc.AutoFishingEnabled;
                if (_autoFishBtnText != null)
                {
                    _autoFishBtnText.text = autoOn
                        ? GameLocalization.T("✦ [0] Auto-Fish: ON", "✦ [0] ออโต้ตกปลา: เปิด")
                        : GameLocalization.T("[0] Auto-Fish: OFF", "[0] ออโต้ตกปลา: ปิด");
                    _autoFishBtnText.color = autoOn ? new Color(0.45f, 1.00f, 0.78f, 1f) : GrimoireTheme.ParchmentLight;
                }
                if (_autoFishBtnBg != null)
                    _autoFishBtnBg.color = autoOn ? new Color(0.75f, 1.00f, 0.90f, 0.96f) : new Color(0.88f, 0.85f, 0.80f, 0.90f);
            }
        }

        // Cast Charge
        bool showCharge = state == FishingController.FishingState.CastingCharge;
        if (_chargeGo.activeSelf != showCharge) _chargeGo.SetActive(showCharge);
        if (showCharge)
        {
            _chargeFill.fillAmount = fc.CastChargeNormalized;
            bool inGoldCast = fc.CastChargeNormalized >= 0.82f && fc.CastChargeNormalized <= 0.96f;
            _chargeFill.color = !fc.AimTargetIsWater
                ? new Color(0.86f, 0.28f, 0.24f, 1f)
                : (fc.AimTargetInHotspot
                    ? FishingEnvironment.GetHotspotColor(fc.AimTargetHotspotKind)
                    : (inGoldCast ? GrimoireTheme.BrassGoldBright : new Color(0.24f, 0.78f, 0.90f, 1f)));

            int pct = Mathf.Clamp(Mathf.RoundToInt(fc.CastChargeNormalized * 100f), 0, 100);
            if (_chargeZoneBadgeImg != null && fc.AimTargetZone != _lastChargeZone)
            {
                _lastChargeZone = fc.AimTargetZone;
                Sprite zb = GrimoireTheme.GetZoneBadgeSprite((int)fc.AimTargetZone);
                _chargeZoneBadgeImg.sprite = zb;
                _chargeZoneBadgeImg.enabled = zb != null;
            }
            if (pct != _lastChargePct || _lastChargeWater != fc.AimTargetIsWater || _lastChargeHotspot != fc.AimTargetInHotspot || _lastChargeThai != isTh)
            {
                _lastChargePct = pct;
                _lastChargeWater = fc.AimTargetIsWater;
                _lastChargeHotspot = fc.AimTargetInHotspot;
                _lastChargeThai = isTh;

                string zoneLbl = FishingCatalog.GetZoneLabel(fc.AimTargetZone);
                _chargeLabel.text = fc.AimTargetIsWater
                    ? (fc.AimTargetInHotspot
                        ? GameLocalization.Tf("★ HOTSPOT ({0}) {1}%", "★ วงพิเศษ ({0}) เหวี่ยง {1}%", zoneLbl, pct)
                        : (inGoldCast
                            ? GameLocalization.Tf("★ GOLDEN ZONE ({0}) {1}%!", "★ จุดทอง ({0}) เหวี่ยง {1}%!", zoneLbl, pct)
                            : GameLocalization.Tf("{0} • CAST {1}%", "{0} • กำลังเหวี่ยง {1}%", zoneLbl, pct)))
                    : GameLocalization.T("AIM AT WATER!", "เล็งให้ลงผิวน้ำ!");
            }
        }

        // Waiting For Bite
        bool showWait = state == FishingController.FishingState.WaitingForBite;
        if (_waitGo.activeSelf != showWait) _waitGo.SetActive(showWait);
        if (showWait)
        {
            if (_waitZoneBadgeImg != null && fc.ActiveWaterZone != _lastWaitZone)
            {
                _lastWaitZone = fc.ActiveWaterZone;
                Sprite zb = GrimoireTheme.GetZoneBadgeSprite((int)fc.ActiveWaterZone);
                _waitZoneBadgeImg.sprite = zb;
                _waitZoneBadgeImg.enabled = zb != null;
            }
            int dotIdx = (int)(Time.time * 2.4f) % 3;
            string baitId = FishingInventoryState.EquippedBaitId ?? string.Empty;
            int baitQty = !string.IsNullOrEmpty(baitId) ? FishingInventoryState.GetBaitCount(baitId) : 0;

            if (dotIdx != _lastWaitDot || !string.Equals(baitId, _lastWaitBaitId, StringComparison.Ordinal) || baitQty != _lastWaitBaitQty || isTh != _lastWaitThai)
            {
                _lastWaitDot = dotIdx;
                _lastWaitBaitId = baitId;
                _lastWaitBaitQty = baitQty;
                _lastWaitThai = isTh;

                string dots = s_waitDots[dotIdx];
                FishingBaitSpec activeB = FishingCatalog.GetBait(baitId);
                string baitInfo = (activeB != null && baitQty > 0)
                    ? GameLocalization.Tf("  •  <color=#8BE6B8>★ {0} (x{1})</color>", "  •  <color=#8BE6B8>★ เหยื่อ: {0} (x{1})</color>", GameLocalization.T(activeB.nameEn, activeB.nameTh), baitQty)
                    : GameLocalization.T("  •  No Bait", "  •  ไม่ใส่เหยื่อ");

                _waitText.text = GameLocalization.Tf(
                    "Waiting for bite{0}{1}   [LMB Cancel]",
                    "กำลังรอปลากินเหยื่อ{0}{1}   [คลิกซ้ายเก็บสาย]",
                    dots, baitInfo);
            }
        }

        // Bite Alert
        bool showBite = state == FishingController.FishingState.BiteHookWindow;
        if (_biteGo.activeSelf != showBite) _biteGo.SetActive(showBite);
        if (showBite)
        {
            _biteFill.fillAmount = Mathf.Clamp01(fc.BiteRemainingSeconds / Mathf.Max(0.05f, fc.BiteTotalSeconds));
            float pulse = 1f + Mathf.Sin(Time.time * 24f) * 0.055f;
            _biteGo.transform.localScale = new Vector3(pulse, pulse, 1f);
            if (_lastBiteThai != isTh || string.IsNullOrEmpty(_biteText.text))
            {
                _lastBiteThai = isTh;
                _biteText.text = GameLocalization.T("! FISH BITING — CLICK [LMB] TO HOOK !", "! ปลาตอดแล้ว — รีบกด [คลิกซ้าย] วัดเบ็ด !");
            }
        }

        // Reeling Minigame (รูป 4)
        bool showReel = state == FishingController.FishingState.ReelingMinigame && fc.HookedFish != null;
        if (_reelPanelGo.activeSelf != showReel) _reelPanelGo.SetActive(showReel);
        if (showReel)
        {
            const float trackHeight = 292f;
            float halfH = trackHeight * fc.MinigameTrackerSize;
            _trackerRect.sizeDelta = new Vector2(44f, halfH);
            _trackerRect.anchoredPosition = new Vector2(0f, (fc.MinigameTrackerPos - 0.5f) * trackHeight);
            _trackerImg.color = fc.MinigameFishInZone
                ? new Color(0.64f, 1f, 0.72f, 0.96f)
                : new Color(1f, 0.76f, 0.34f, 0.88f);

            _fishMarkerRect.anchoredPosition = new Vector2(0f, (fc.MinigameFishPos - 0.5f) * trackHeight);

            _tensionFill.fillAmount = fc.MinigameLineTension;
            if (fc.MinigameLineTension >= 0.85f)
            {
                float flash = Mathf.PingPong(Time.time * 10f, 1f);
                _tensionFill.color = Color.Lerp(new Color(0.96f, 0.16f, 0.16f, 1f), new Color(1f, 0.90f, 0.36f, 1f), flash);
                if (_reelPanelRt != null)
                    _reelPanelRt.anchoredPosition = ReelPanelBasePos + new Vector2(Mathf.Sin(Time.time * 52f) * 2.8f, Mathf.Cos(Time.time * 43f) * 1.4f);
            }
            else
            {
                _tensionFill.color = fc.MinigameLineTension > 0.72f
                    ? new Color(0.92f, 0.22f, 0.20f, 1f)
                    : (fc.MinigameLineTension > 0.50f ? new Color(0.96f, 0.70f, 0.22f, 1f) : new Color(0.28f, 0.78f, 0.92f, 1f));
                if (_reelPanelRt != null)
                    _reelPanelRt.anchoredPosition = ReelPanelBasePos;
            }

            _progressFill.fillAmount = fc.MinigameCatchProgress;

            if (_lastReelFish != fc.HookedFish || _lastReelThai != isTh || _lastReelStunned != fc.MinigameFishStunned)
            {
                _lastReelFish = fc.HookedFish;
                _lastReelThai = isTh;
                _lastReelStunned = fc.MinigameFishStunned;
                _reelCatchHeaderText.text = GameLocalization.T("CATCH", "จับปลา");
                _reelTensionHeaderText.text = GameLocalization.T("TENSION", "แรงตึง");
                // ไม่บอกชื่อหรือระดับปลาตอนกำลังเย่อ — ไปเฉลยอย่างยิ่งใหญ่ตอนตกได้แล้ว!
                _reelFishTitleText.text = fc.MinigameFishStunned
                    ? GameLocalization.T("<color=#74FFA8>★ STUNNED! PULL! ★</color>", "<color=#74FFA8>★ มึนงง! กรอเลย! ★</color>")
                    : GameLocalization.T("HOOKED! REEL IN", "ปลาติดเบ็ดแล้ว! เย่อเลย");
            }

            if (_surgeBannerGo.activeSelf != fc.MinigameSurgeActive)
                _surgeBannerGo.SetActive(fc.MinigameSurgeActive);
            if (fc.MinigameSurgeActive)
            {
                float p = 1f + Mathf.Sin(Time.time * 22f) * 0.04f;
                _surgeBannerGo.transform.localScale = new Vector3(p, p, 1f);
                int tenths = Mathf.Max(0, Mathf.CeilToInt(fc.MinigameSurgeRemaining * 10f));
                if (tenths != _lastSurgeTenths || _lastSurgeThai != isTh)
                {
                    _lastSurgeTenths = tenths;
                    _lastSurgeThai = isTh;
                    float sec = tenths * 0.1f;
                    _surgeBannerText.text = GameLocalization.Tf(
                        "SURGE! PRESS [RMB] TO COUNTER ({0:0.0}s)",
                        "ปลากระชาก! กด [คลิกขวา] สวนกลับ ({0:0.0}วิ)", sec);
                }
            }
        }

        // Catch Result Card (รูป 3 — แสดงผลตามระดับปลา)
        bool showCatch = state == FishingController.FishingState.CatchResult && fc.LastCatchSummary.HasValue;
        if (_catchCardGo.activeSelf != showCatch)
        {
            _catchCardGo.SetActive(showCatch);
            if (showCatch) _catchCardOpenedAt = Time.time;
            else _hasRenderedCatch = false;
        }
        if (showCatch)
        {
            if (!_hasRenderedCatch || _renderedCatch.Species != fc.LastCatchSummary.Value.Species || Math.Abs(_renderedCatch.WeightKg - fc.LastCatchSummary.Value.WeightKg) > 0.001f)
            {
                _renderedCatch = fc.LastCatchSummary.Value;
                _hasRenderedCatch = true;
                RenderCatchCard(_renderedCatch);
            }
            float animT = Mathf.Clamp01((Time.time - _catchCardOpenedAt) / 0.18f);
            float popScale = animT < 1f ? Mathf.Lerp(0.90f, 1.02f, animT) : 1f;
            if (_renderedCatch.Species.rarity >= FishRarity.Epic)
                popScale *= (1f + Mathf.Sin(Time.time * 4.2f) * (_renderedCatch.Species.rarity == FishRarity.Legendary ? 0.016f : 0.008f));
            _catchCardGo.transform.localScale = new Vector3(popScale, popScale, 1f);
        }
    }

    private void RenderCatchCard(FishingController.CatchSummary s)
    {
        FishRarity rar = s.Species.rarity;
        Color rarCol = FishingCatalog.GetRarityColor(rar);
        bool isLegendary = rar >= FishRarity.Legendary;

        if (_catchRibbonBg != null)
        {
            Sprite legendGoldBanner = GrimoireTheme.GetBannerGoldSprite();
            Sprite normalBanner = GrimoireTheme.GetBannerWideRedSprite() ?? GrimoireTheme.GetBannerRedSprite();
            _catchRibbonBg.sprite = (isLegendary && legendGoldBanner != null) ? legendGoldBanner : normalBanner;
            _catchRibbonBg.type = Image.Type.Simple;
            _catchRibbonBg.preserveAspect = false;
            _catchRibbonBg.color = isLegendary
                ? Color.white
                : (rar == FishRarity.Common ? new Color(0.84f, 0.80f, 0.78f, 1f) : Color.Lerp(rarCol, Color.white, 0.56f));
        }

        if (_catchInnerPageImg != null)
        {
            _catchInnerPageImg.color = rar switch
            {
                FishRarity.Mystic => new Color(0.95f, 0.90f, 1.00f, 1f),
                FishRarity.Legendary => new Color(1f, 0.96f, 0.80f, 1f),
                FishRarity.Epic => new Color(0.97f, 0.93f, 1f, 1f),
                FishRarity.Rare => new Color(0.92f, 0.96f, 1f, 1f),
                FishRarity.Uncommon => new Color(0.93f, 0.99f, 0.94f, 1f),
                _ => Color.white
            };
        }

        if (_catchZoneBadgeImg != null)
        {
            Sprite zb = GrimoireTheme.GetZoneBadgeSprite((int)s.Zone);
            _catchZoneBadgeImg.sprite = zb;
            _catchZoneBadgeImg.enabled = zb != null;
        }

        if (_catchMedalImg != null)
        {
            Sprite medalSp = rar >= FishRarity.Rare ? GrimoireTheme.GetMedalSprite(rar switch
            {
                FishRarity.Mystic => ItemTier.Legendary,
                FishRarity.Legendary => ItemTier.Legendary,
                FishRarity.Epic => ItemTier.Epic,
                _ => ItemTier.Rare
            }) : null;
            _catchMedalImg.sprite = medalSp;
            _catchMedalImg.gameObject.SetActive(medalSp != null);
        }

        int starCount = rar switch
        {
            FishRarity.Uncommon => 1,
            FishRarity.Rare => 2,
            FishRarity.Epic => 3,
            FishRarity.Legendary => 5,
            FishRarity.Mystic => 5,
            _ => 0
        };
        for (int i = 0; i < 5; i++)
        {
            if (_catchTierStars[i] != null)
                _catchTierStars[i].gameObject.SetActive(i < starCount);
        }

        if (_catchPbSealGo != null)
            _catchPbSealGo.SetActive(s.IsNewPersonalBest || s.IsNewDiscovery);

        _catchRarityText.color = isLegendary ? GrimoireTheme.InkCrimson : GrimoireTheme.WaxSealText;
        _catchRarityText.text = isLegendary
            ? $"★ {FishingCatalog.GetRarityLabel(rar).ToUpperInvariant()} ★"
            : FishingCatalog.GetRarityLabel(rar).ToUpperInvariant();
        _catchNameText.text = GameLocalization.T(s.Species.nameEn, s.Species.nameTh);
        _catchNameText.color = rar >= FishRarity.Rare ? GrimoireTheme.InkPrimary : GrimoireTheme.InkPrimary;
        _catchStatsText.text = GameLocalization.Tf(
            "Weight: <b>{0:0.00} kg</b>   •   Value: <color=#8A5610><b>{1} G</b></color>   •   {2}",
            "น้ำหนัก: <b>{0:0.00} กก.</b>   •   ราคา: <color=#8A5610><b>{1} G</b></color>   •   {2}",
            s.WeightKg, s.SellGold, FishingCatalog.GetZoneLabel(s.Zone));

        string badges = string.Empty;
        if (s.IsNewDiscovery) badges += GameLocalization.T("★ NEW FISHPEDIA SPECIES!   ", "★ บันทึกสายพันธุ์ใหม่ในสมุด!   ");
        if (s.IsNewPersonalBest) badges += GameLocalization.T("★ NEW RECORD!   ", "★ สถิติน้ำหนักใหม่!   ");
        if (s.WasGoldenCast) badges += GameLocalization.T("★ GOLDEN CAST   ", "★ เหวี่ยงจุดทอง   ");
        if (s.WasPerfectHook) badges += GameLocalization.T("★ PERFECT HOOK   ", "★ วัดเบ็ดเฉียบคม   ");
        if (s.StreakCount >= 2) badges += GameLocalization.Tf("★ STREAK x{0}   ", "★ ต่อเนื่อง x{0}   ", s.StreakCount);
        if (!string.IsNullOrEmpty(s.BonusTreasureItemName))
            badges += GameLocalization.Tf("★ TREASURE: {0}!   ", "★ สมบัติ: {0}!   ", s.BonusTreasureItemName);
        if (!string.IsNullOrEmpty(s.BonusCombatDropName))
            badges += GameLocalization.Tf("★ RELIC DROP: {0}!   ", "★ ดรอปไอเทมต่อสู้: {0}!   ", s.BonusCombatDropName);
        if (s.BonusGachaTicketGranted)
            badges += GameLocalization.T("★ +1 ROD GACHA TICKET!   ", "★ +1 ตั๋วกาชาเอฟเฟคเบ็ด!   ");
        if (s.BagWasFull)
            badges += GameLocalization.Tf(" (Creel Full -> Released +{0} G)", " (กระเป๋าเต็ม -> ปล่อยคืนรับ +{0} G)", s.OverflowReleaseGold);
        _catchBadgesText.text = badges;
        _catchDescText.text = GameLocalization.T(s.Species.descEn, s.Species.descTh);
        _catchContinueText.text = GameLocalization.T("[LMB / Enter] Continue Fishing", "[คลิกซ้าย / Enter] เก็บปลา & ตกต่อ");
    }

    // ------------------------------------------------------------------ Modal Dirty Check & Refresh (Inside Kai)

    private void RefreshModalContentsIfDirty()
    {
        PlayerCombat local = PlayerCombat.Local;
        int gold = local != null && local.IsSpawned ? local.NetworkGold : 0;
        FishingEnvironment env = FishingEnvironment.Instance;
        FishingTimeOfDay tod = env != null ? env.CurrentTimeOfDay : FishingTimeOfDay.Day;
        FishingWeatherKind weather = env != null ? env.CurrentWeather : FishingWeatherKind.Clear;
        bool hotspot = env != null && env.HasActiveHotspot;
        FishingHotspotKind hotspotKind = env != null ? env.ActiveHotspotKind : FishingHotspotKind.School;
        int hotspotSec = (hotspot && _activeTab == NpcTab.BagBounties) ? env.HotspotRemainingSeconds : -1;
        int bag = FishingInventoryState.FishBagCount;
        int pedia = FishingInventoryState.DiscoveredSpeciesCount;
        int bounties = FishingInventoryState.BountiesCompleted;
        int streak = FishingInventoryState.CatchStreak;
        int partyAnglers = FishingController.LocalInstance != null ? FishingController.LocalInstance.NearbyCoopAnglers : 0;
        float roomW = FishingController.CoopHeaviestCatch.HasValue ? FishingController.CoopHeaviestCatch.Value.WeightKg : -1f;
        bool isTh = GameLocalization.IsThai;
        int rodTier = FishingInventoryState.EquippedRodTier;
        bool hasRod = FishingInventoryState.HasRod;
        string baitId = FishingInventoryState.EquippedBaitId ?? string.Empty;
        int baitQty = !string.IsNullOrEmpty(baitId) ? FishingInventoryState.GetBaitCount(baitId) : 0;
        Key rk = FishingController.KeyPrefs.RodToggleKey;
        Key bk = FishingController.KeyPrefs.BaitCycleKey;
        Key lk = FishingController.KeyPrefs.LogbookKey;
        int tkt = FishingInventoryState.GachaTickets;
        int ownedVfx = FishingInventoryState.OwnedRodVfxCount;
        int pulls = FishingInventoryState.GachaPullCount;
        int vfxMask = FishingInventoryState.ClaimedVfxMilestonesMask;
        string eqVfx = FishingInventoryState.EquippedRodVfxId ?? string.Empty;

        if (!_forceModalRefresh &&
            gold == _lastModalGold &&
            tod == _lastModalTime &&
            weather == _lastModalWeather &&
            hotspot == _lastModalHotspot &&
            hotspotKind == _lastModalHotspotKind &&
            hotspotSec == _lastModalHotspotSec &&
            bag == _lastModalBagCount &&
            pedia == _lastModalPediaCount &&
            bounties == _lastModalBounties &&
            streak == _lastModalStreak &&
            partyAnglers == _lastModalParty &&
            Math.Abs(roomW - _lastModalRoomWeight) < 0.001f &&
            isTh == _lastModalThai &&
            rodTier == _lastModalRodTier &&
            hasRod == _lastModalHasRod &&
            string.Equals(baitId, _lastModalBaitId, StringComparison.Ordinal) &&
            baitQty == _lastModalBaitQty &&
            rk == _lastModalRodKey &&
            bk == _lastModalBaitKey &&
            lk == _lastModalLogKey &&
            tkt == _lastModalGachaTickets &&
            ownedVfx == _lastModalOwnedVfx &&
            pulls == _lastModalGachaPulls &&
            vfxMask == _lastModalVfxMsMask &&
            string.Equals(eqVfx, _lastModalEquippedVfxId, StringComparison.Ordinal))
        {
            return;
        }

        _forceModalRefresh = false;
        _lastModalGold = gold;
        _lastModalTime = tod;
        _lastModalWeather = weather;
        _lastModalHotspot = hotspot;
        _lastModalHotspotKind = hotspotKind;
        _lastModalHotspotSec = hotspotSec;
        _lastModalBagCount = bag;
        _lastModalPediaCount = pedia;
        _lastModalBounties = bounties;
        _lastModalStreak = streak;
        _lastModalParty = partyAnglers;
        _lastModalRoomWeight = roomW;
        _lastModalThai = isTh;
        _lastModalRodTier = rodTier;
        _lastModalHasRod = hasRod;
        _lastModalBaitId = baitId;
        _lastModalBaitQty = baitQty;
        _lastModalRodKey = rk;
        _lastModalBaitKey = bk;
        _lastModalLogKey = lk;
        _lastModalGachaTickets = tkt;
        _lastModalOwnedVfx = ownedVfx;
        _lastModalGachaPulls = pulls;
        _lastModalVfxMsMask = vfxMask;
        _lastModalEquippedVfxId = eqVfx;

        RefreshModalContents();
    }

    private void RefreshModalContents()
    {
        HidePackConfirmModal();
        PlayerCombat local = PlayerCombat.Local;
        int gold = local != null && local.IsSpawned ? local.NetworkGold : 0;
        float savedScrollPos = _journalRightScroll != null ? _journalRightScroll.verticalNormalizedPosition : 1f;

        _sidebarHeaderText.text = GameLocalization.T("ANGLER\nKAI", "สมุดบันทึก\nลุงไค");
        _sidebarGoldText.text = $"{gold:N0} G";
        _sidebarBagText.text = GameLocalization.Tf("{0}/{1} Fish", "{0}/{1} ตัว", FishingInventoryState.FishBagCount, FishingInventoryState.MaxBagSlots);

        RefreshKaiStatusFooter();
        RefreshTabVisuals();
        ClearDynamicRows();

        bool isPedia = _activeTab == NpcTab.Fishpedia;
        bool isBait = _activeTab == NpcTab.BaitControls;
        bool isGacha = _activeTab == NpcTab.GachaVfx;
        bool isVfxBook = _activeTab == NpcTab.VfxBook;
        if (!isGacha && _gachaRateTooltipGo != null && _gachaRateTooltipGo.activeSelf)
            _gachaRateTooltipGo.SetActive(false);
        if (!isGacha && _isWheelSpinning)
            FinishWheelSpinAndReveal();
        _journalSpreadGo.SetActive(!isPedia && !isBait && !isGacha && !isVfxBook);
        _fishpediaSpreadGo.SetActive(isPedia);
        _baitShopSpreadGo.SetActive(isBait);
        if (_gachaSpreadGo != null) _gachaSpreadGo.SetActive(isGacha);
        if (_vfxBookSpreadGo != null) _vfxBookSpreadGo.SetActive(isVfxBook);

        if (isPedia)
        {
            RefreshFishpediaBook();
            if (_resetJournalScrollOnRefresh && _pediaGridScroll != null)
                _pediaGridScroll.verticalNormalizedPosition = 1f;
        }
        else if (isBait)
        {
            FishpediaPreviewStudio.Instance?.StopLivePreview();
            RefreshBaitShopSpread();
        }
        else if (isGacha)
        {
            FishpediaPreviewStudio.Instance?.StopLivePreview();
            RefreshGachaMachineSpread();
        }
        else if (isVfxBook)
        {
            FishpediaPreviewStudio.Instance?.StopLivePreview();
            RefreshVfxBookSpread();
            if (_resetJournalScrollOnRefresh && _vfxGridScroll != null)
                _vfxGridScroll.verticalNormalizedPosition = 1f;
        }
        else
        {
            FishpediaPreviewStudio.Instance?.StopLivePreview();
            switch (_activeTab)
            {
                case NpcTab.BagBounties: BuildBagAndBountiesSpread(); break;
                case NpcTab.RodsReels: BuildRodsAndReelsSpread(); break;
            }
            LayoutRebuilder.ForceRebuildLayoutImmediate(_journalLeftRoot);
            LayoutRebuilder.ForceRebuildLayoutImmediate(_journalRightContent);
            if (_journalRightScroll != null)
            {
                _journalRightScroll.verticalNormalizedPosition = _resetJournalScrollOnRefresh ? 1f : Mathf.Clamp01(savedScrollPos);
            }
        }
        _resetJournalScrollOnRefresh = false;
    }

    private void RefreshKaiStatusFooter()
    {
        // All telemetry from old HUD pill (รูป 2) now rendered cleanly inside Angler Kai's wooden status plaque
        string rodText;
        if (FishingInventoryState.HasRod)
        {
            FishingRodSpec rSpec = FishingCatalog.GetRod(FishingInventoryState.EquippedRodTier);
            rodText = GameLocalization.T(rSpec.nameEn, rSpec.nameTh);
        }
        else
        {
            rodText = GameLocalization.T("No Rod (Claim Free Starter Rod in Rods tab!)", "ยังไม่มีเบ็ด (รับฟรีในแท็บ เบ็ด & รอก!)");
        }

        string baitId = FishingInventoryState.EquippedBaitId ?? string.Empty;
        int baitQty = !string.IsNullOrEmpty(baitId) ? FishingInventoryState.GetBaitCount(baitId) : 0;
        FishingBaitSpec bSpec = FishingCatalog.GetBait(baitId);
        string baitText = (bSpec != null && baitQty > 0)
            ? GameLocalization.Tf("{0} (x{1})", "{0} (x{1})", GameLocalization.T(bSpec.nameEn, bSpec.nameTh), baitQty)
            : GameLocalization.T("No Bait", "ไม่ใส่เหยื่อ");

        FishingEnvironment env = FishingEnvironment.Instance;
        string todText = env != null
            ? env.GetTimeWeatherDisplayLabel()
            : GameLocalization.T("Day • Clear", "กลางวัน • ฟ้าใส");

        string kRod = FishingController.KeyPrefs.Label(FishingController.KeyPrefs.RodToggleKey);
        string kBait = FishingController.KeyPrefs.Label(FishingController.KeyPrefs.BaitCycleKey);
        string kLog = FishingController.KeyPrefs.Label(FishingController.KeyPrefs.LogbookKey);

        _kaiStatusFooterText.text = GameLocalization.Tf(
            "<color=#FFD875>{0}</color>  •  {1}  •  Bag {2}/{3}  •  {4}   |   [{5}] Rod  [{6}] Bait  [{7}] Book",
            "<color=#FFD875>{0}</color>  •  {1}  •  ปลา {2}/{3}  •  {4}   |   [{5}] เบ็ด  [{6}] เหยื่อ  [{7}] สมุดปลา",
            rodText, baitText, FishingInventoryState.FishBagCount, FishingInventoryState.MaxBagSlots, todText, kRod, kBait, kLog);
    }

    private void RefreshTabVisuals()
    {
        FishingInventoryState.GetActiveBountyProgress(out _, out _, out bool bountyReady);
        int bagCount = FishingInventoryState.FishBagCount;
        string bagBadge = bountyReady ? " ★" : (bagCount > 0 ? $" ({bagCount})" : "");
        string rodBadge = !FishingInventoryState.HasRod ? " !" : "";
        int disc = FishingInventoryState.DiscoveredSpeciesCount;
        int tktCount = FishingInventoryState.GachaTickets;
        string tktBadge = tktCount > 0 ? $" ({tktCount})" : "";
        int ownedVfxCount = FishingInventoryState.OwnedRodVfxCount;

        string[] labels =
        {
            GameLocalization.T("Bag & Orders", "กระเป๋า & ใบสั่ง") + bagBadge,
            GameLocalization.T("Rods & Reels", "เบ็ด & รอก") + rodBadge,
            GameLocalization.T("Bait & Keys", "เหยื่อ & ปุ่ม"),
            GameLocalization.Tf("Fishpedia ({0})", "สมุดปลา ({0})", disc),
            GameLocalization.T("Rod Gacha", "ตู้กาชาเบ็ด") + tktBadge,
            GameLocalization.Tf("VFX Book ({0})", "สมุดเอฟเฟค ({0})", ownedVfxCount)
        };

        int claimableMs = FishingInventoryState.GetNextClaimableMilestoneIndex();
        int claimableVfxMs = FishingInventoryState.GetNextClaimableVfxMilestoneIndex();
        for (int i = 0; i < 6; i++)
        {
            bool active = (int)_activeTab == i;
            if (active)
            {
                Sprite actSp = GrimoireTheme.GetRibbonRedSprite();
                GrimoireTheme.ApplySliced(_tabBg[i], actSp, Color.white);
            }
            else
            {
                Sprite normSp = GrimoireTheme.GetBtnWoodNormal();
                GrimoireTheme.ApplySliced(_tabBg[i], normSp != null ? normSp : GrimoireTheme.GetWoodPlaqueSprite(), new Color(0.88f, 0.84f, 0.80f, 1f));
            }
            _tabRt[i].anchoredPosition = new Vector2(active ? 16f : 4f, -92f - i * 52f);
            _tabRt[i].sizeDelta = new Vector2(active ? 136f : 126f, 46f);
            _tabText[i].text = labels[i];
            _tabText[i].color = active ? GrimoireTheme.BrassGoldBright : GrimoireTheme.WaxSealText;

            if (_tabAlertBadge[i] != null)
            {
                Sprite badgeSp = i switch
                {
                    0 when bountyReady => GrimoireTheme.GetAlertDiamondGoldSprite(),
                    1 when !FishingInventoryState.HasRod => GrimoireTheme.GetAlertDotRedSprite(),
                    3 when claimableMs >= 0 => GrimoireTheme.GetAlertDiamondGoldSprite(),
                    4 when tktCount > 0 => GrimoireTheme.GetAlertDiamondGoldSprite(),
                    5 when claimableVfxMs >= 0 => GrimoireTheme.GetAlertDiamondGoldSprite(),
                    _ => null
                };
                _tabAlertBadge[i].sprite = badgeSp;
                _tabAlertBadge[i].gameObject.SetActive(badgeSp != null);
            }
        }
    }

    private void ClearDynamicRows()
    {
        _bagThumbEntries.Clear();
        for (int i = 0; i < _dynamicRows.Count; i++)
        {
            if (_dynamicRows[i] != null)
                Destroy(_dynamicRows[i]);
        }
        _dynamicRows.Clear();
    }

    // ------------------------------------------------------------------ Tab 0: Bag & Bounties Spread

    private void BuildBagAndBountiesSpread()
    {
        CreatePageRibbonHeader(_journalLeftRoot, GrimoireTheme.GetBannerWideRedSprite(), Color.white, GameLocalization.T("ANGLER DISPATCH", "ใบสั่งประจำวันลุงไค"));

        FishingInventoryState.GetActiveBountyProgress(out FishingCatalog.FishingBountyDef bounty, out int matchCount, out bool bountyReady);
        if (bounty != null)
        {
            string bTitle = GameLocalization.T(bounty.titleEn, bounty.titleTh);
            string bCriteria;
            if (!string.IsNullOrEmpty(bounty.requiredFishId))
            {
                var reqDef = FishingCatalog.GetFish(bounty.requiredFishId);
                string reqName = reqDef != null ? GameLocalization.T(reqDef.nameEn, reqDef.nameTh) : bounty.requiredFishId;
                bCriteria = GameLocalization.Tf("Deliver {0}x {1} (excl. ★ locked)", "ส่ง {1} จำนวน {0} ตัว (ไม่รวมติดดาว ★)", bounty.requiredCount, reqName);
            }
            else if (bounty.requiredZoneKind >= 0)
            {
                string zName = FishingCatalog.GetZoneLabel((FishingZoneKind)bounty.requiredZoneKind);
                bCriteria = GameLocalization.Tf("Deliver {0} fish from {1}", "ส่งปลาจำนวน {0} ตัว จากโซน {1}", bounty.requiredCount, zName);
            }
            else if (bounty.minWeightKg > 0.01f)
            {
                bCriteria = GameLocalization.Tf("Deliver {0} fish weighing >= {1:0.0} kg", "ส่งปลาจำนวน {0} ตัว (หนัก >= {1:0.0} กก.)", bounty.requiredCount, bounty.minWeightKg);
            }
            else
            {
                bCriteria = GameLocalization.Tf("Deliver {0} fish ({1}+)", "ส่งปลาจำนวน {0} ตัว (ระดับ {1} ขึ้นไป)", bounty.requiredCount, FishingCatalog.GetRarityLabel(bounty.minRarity));
            }

            FishingBaitSpec rwBait = FishingCatalog.GetBait(bounty.rewardBaitId);
            string rwBaitStr = rwBait != null ? $", +{bounty.rewardBaitQty} {GameLocalization.T(rwBait.nameEn, rwBait.nameTh)}" : "";
            string rewardLine = GameLocalization.Tf("Reward: +{0} G, +{1} EXP{2}", "รางวัล: +{0} G, +{1} EXP{2}", bounty.rewardGold, bounty.rewardExp, rwBaitStr);

            GameObject bountyCard = CreateGrimoireCard(_journalLeftRoot, 168f, new Color(0.96f, 0.92f, 0.84f, 0.96f), raritySlot: null, iconSprite: null);
            GameObject qPin = MakeSimpleSprite("BountyPin", bountyCard.transform, GrimoireTheme.GetPinQuest(), Color.white);
            AnchorTopLeft((RectTransform)qPin.transform, 14f, -12f, 22f, 22f);

            Text bt = MakeText("BTitle", bountyCard.transform, Vector2.zero, Vector2.zero, 15, FontStyle.Bold, GrimoireTheme.InkPrimary, TextAnchor.MiddleLeft);
            AnchorTopLeft(bt.rectTransform, 42f, -10f, 332f, 26f);
            ApplyBestFit(bt, 11, 15);
            bt.text = bTitle;

            Text bc = MakeText("BCriteria", bountyCard.transform, Vector2.zero, Vector2.zero, 12, FontStyle.Normal, GrimoireTheme.InkSecondary, TextAnchor.MiddleLeft);
            AnchorTopLeft(bc.rectTransform, 16f, -38f, 356f, 22f);
            ApplyBestFit(bc, 9, 12);
            bc.text = bCriteria;

            // Gauge Slot (พื้นไม้เข้มเรียบคม ไม่ใช้ SlotBronze 57x56 ที่บิดขอบ)
            Image pFill = CreateCleanGaugeBar("ProgBg", bountyCard.transform, 16f, -68f, 286f, 16f,
                bountyReady ? new Color(0.32f, 0.78f, 0.34f, 1f) : new Color(0.84f, 0.60f, 0.18f, 1f));
            pFill.fillAmount = Mathf.Clamp01((float)matchCount / Mathf.Max(1, bounty.requiredCount));

            Text pt = MakeText("PVal", bountyCard.transform, Vector2.zero, Vector2.zero, 12, FontStyle.Bold, GrimoireTheme.InkPrimary, TextAnchor.MiddleRight);
            AnchorTopLeft(pt.rectTransform, 308f, -66f, 64f, 22f);
            pt.text = $"{Mathf.Min(matchCount, bounty.requiredCount)}/{bounty.requiredCount}";

            Text br = MakeText("BReward", bountyCard.transform, Vector2.zero, Vector2.zero, 12, FontStyle.Bold, GrimoireTheme.InkGoldAccent, TextAnchor.MiddleLeft);
            AnchorTopLeft(br.rectTransform, 16f, -94f, 356f, 22f);
            ApplyBestFit(br, 9, 12);
            br.text = rewardLine;

            Text bcCount = MakeText("BDone", bountyCard.transform, Vector2.zero, Vector2.zero, 11, FontStyle.Italic, GrimoireTheme.InkMuted, TextAnchor.MiddleLeft);
            AnchorTopLeft(bcCount.rectTransform, 16f, -126f, 194f, 26f);
            bcCount.text = GameLocalization.Tf("Orders completed: {0}", "ส่งใบสั่งสะสม: {0} ใบ", FishingInventoryState.BountiesCompleted);

            Button turnIn = CreateGrimoireWoodButton("TurnIn", bountyCard.transform, new Vector2(154f, 34f),
                bountyReady ? GameLocalization.T("Turn In Order ✓", "ส่งใบสั่งปลา ✓") : GameLocalization.T("In Progress", "ยังไม่ครบ"),
                12, bountyReady ? GrimoireTheme.BrassGoldBright : GrimoireTheme.WaxSealText, () =>
                {
                    bool ok = FishingInventoryState.TryTurnInAnglerBounty(out string msg);
                    ShowModalFeedback(msg, ok);
                    if (ok) GameAudioManager.PlayFishingSfx(GameAudioManager.FishingAudioCue.BountyTurnIn);
                    _forceModalRefresh = true;
                });
            turnIn.interactable = bountyReady;
            AnchorTopLeft((RectTransform)turnIn.transform, 220f, -122f, 154f, 34f);
        }

        // Local Field Notes Card (Co-op synced time/weather + Hotspot Countdown + Streak & Zone Set Mastery)
        GameObject noteCard = CreateGrimoireCard(_journalLeftRoot, 248f, new Color(0.96f, 0.92f, 0.84f, 0.96f), raritySlot: null, iconSprite: null);
        Text nTitle = MakeText("NTitle", noteCard.transform, Vector2.zero, Vector2.zero, 13, FontStyle.Bold, GrimoireTheme.InkCrimson, TextAnchor.MiddleCenter);
        AnchorTopLeft(nTitle.rectTransform, 14f, -8f, 360f, 22f);
        nTitle.text = GameLocalization.T("~ ROOM RECORD & ZONE MASTERY ~", "~ บันทึกห้อง & โบนัสสมุดประจำโซน ~");

        AddGoldDivider(noteCard.transform, 24f, -32f, 340f);

        FishingEnvironment env = FishingEnvironment.Instance;
        string timeLabel = env != null ? env.GetTimeWeatherDisplayLabel() : GameLocalization.T("Day • Clear", "กลางวัน • ฟ้าใส");
        string nextPhaseStr = env != null ? env.GetNextPhaseCountdownLabel() : "";
        string hotspotStr;
        if (env != null && env.HasActiveHotspot)
        {
            int sec = Mathf.Max(0, env.HotspotRemainingSeconds);
            hotspotStr = $"{FishingEnvironment.GetHotspotLabel(env.ActiveHotspotKind)} ({sec / 60:00}:{sec % 60:00})";
        }
        else
        {
            hotspotStr = GameLocalization.T("Quiet Water (Hotspot soon!)", "ผิวน้ำสงบ (รอวงฝูงปลาถัดไป)");
        }

        string roomRec = FishingController.CoopHeaviestCatch.HasValue
            ? GameLocalization.Tf(
                "Heaviest: <b>{0}</b> ({1:0.00} kg) — {2}",
                "สถิติห้อง: <b>{0}</b> ({1:0.00} กก.) โดย {2}",
                FishingController.CoopHeaviestCatch.Value.ResolveLocalizedFishName(),
                FishingController.CoopHeaviestCatch.Value.WeightKg,
                FishingController.CoopHeaviestCatch.Value.AnglerName)
            : GameLocalization.T(
                "No Rare+ room record yet — cast into a Hotspot!",
                "ยังไม่มีสถิติปลาหายากประจำห้อง — ลองเหวี่ยงลงวงพิเศษ!");

        int streak = FishingInventoryState.CatchStreak;
        int nearbyParty = FishingController.LocalInstance != null ? FishingController.LocalInstance.NearbyCoopAnglers : 0;
        string bonusStr = GameLocalization.Tf(
            "Streak: <b>x{0}</b> (+{1:0}% Gold/Luck)  •  Co-op Buddies: <b>{2}</b>",
            "ตกต่อเนื่อง: <b>x{0}</b> (+{1:0}% โชค/ราคา)  •  เพื่อนตกด้วยกัน: <b>{2}</b>",
            streak, FishingInventoryState.GetStreakLuckBonus() * 100f, nearbyParty);

        Text nBody = MakeText("NBody", noteCard.transform, Vector2.zero, Vector2.zero, 11, FontStyle.Normal, GrimoireTheme.InkPrimary, TextAnchor.UpperLeft);
        AnchorTopLeft(nBody.rectTransform, 16f, -40f, 356f, 120f);
        ApplyBestFit(nBody, 8, 11);
        nBody.text = $"• {timeLabel} ({nextPhaseStr})\n• {hotspotStr}\n• {bonusStr}\n• {roomRec}";

        FishingInventoryState.GetZoneMasteryProgress(FishingZoneKind.Lake, out int lD, out int lT, out bool lOk);
        FishingInventoryState.GetZoneMasteryProgress(FishingZoneKind.Swamp, out int sD, out int sT, out bool sOk);
        FishingInventoryState.GetZoneMasteryProgress(FishingZoneKind.Coast, out int cD, out int cT, out bool cOk);
        FishingInventoryState.GetZoneMasteryProgress(FishingZoneKind.Deep, out int dD, out int dT, out bool dOk);

        string FmtZone(string lbl, int d, int t, bool done, string perk)
        {
            string col = done ? "#267335" : "#6B5742";
            string tick = done ? "✓" : "";
            return $"<color={col}><b>{lbl} {d}/{t}{tick}</b> ({perk})</color>";
        }

        Text masteryTxt = MakeText("ZoneMastery", noteCard.transform, Vector2.zero, Vector2.zero, 10, FontStyle.Bold, GrimoireTheme.InkPrimary, TextAnchor.MiddleCenter);
        AnchorTopLeft(masteryTxt.rectTransform, 12f, -162f, 364f, 54f);
        ApplyBestFit(masteryTxt, 8, 10);
        masteryTxt.text =
            $"{FmtZone(FishingCatalog.GetZoneLabel(FishingZoneKind.Lake), lD, lT, lOk, "+10% Gold")}  •  {FmtZone(FishingCatalog.GetZoneLabel(FishingZoneKind.Swamp), sD, sT, sOk, GameLocalization.T("+15% Heal", "+15% ฮีล"))}\n" +
            $"{FmtZone(FishingCatalog.GetZoneLabel(FishingZoneKind.Coast), cD, cT, cOk, GameLocalization.T("+10% STA", "+10% สตามินา"))}  •  {FmtZone(FishingCatalog.GetZoneLabel(FishingZoneKind.Deep), dD, dT, dOk, GameLocalization.T("+6% Boss DMG", "+6% ตีบอส"))}";

        Text syncNote = MakeText("SyncNote", noteCard.transform, Vector2.zero, Vector2.zero, 10, FontStyle.Italic, GrimoireTheme.InkSecondary, TextAnchor.MiddleCenter);
        AnchorTopLeft(syncNote.rectTransform, 16f, -218f, 356f, 22f);
        ApplyBestFit(syncNote, 8, 10);
        syncNote.text = GameLocalization.T(
            "Complete a zone in Fishpedia [L] to unlock passive perks permanently!",
            "สะสมปลาครบแต่ละโซนในสมุด [L] เพื่อปลดล็อกบัฟติดตัวถาวร!");

        // ---- RIGHT PAGE: Fish Basket & Lock / Pack Bento / Eat / Sell ----
        CreatePageRibbonHeader(_journalRightContent, GrimoireTheme.GetBannerWideRedSprite(), new Color(0.88f, 0.92f, 1f, 1f),
            GameLocalization.Tf("FISH BASKET ({0}/{1})", "กระเป๋าเก็บปลา ({0}/{1})", FishingInventoryState.FishBagCount, FishingInventoryState.MaxBagSlots));

        int unlockedGold = FishingInventoryState.GetUnlockedBagValueGold(out int unlockedCount, out int lockedCount);
        GameObject sellBar = MakeGrimoirePanel("SellAllBar", _journalRightContent, GrimoireTheme.GetParchmentInsetSprite(), new Color(0.96f, 0.92f, 0.84f, 0.96f));
        LayoutElement sellLe = sellBar.AddComponent<LayoutElement>();
        sellLe.preferredHeight = 46f;
        _dynamicRows.Add(sellBar);

        Text bagValTxt = MakeText("BagVal", sellBar.transform, Vector2.zero, Vector2.zero, 12, FontStyle.Bold, GrimoireTheme.InkPrimary, TextAnchor.MiddleLeft);
        AnchorTopLeft(bagValTxt.rectTransform, 12f, -9f, 184f, 28f);
        ApplyBestFit(bagValTxt, 9, 12);
        bagValTxt.text = lockedCount > 0
            ? GameLocalization.Tf("Sellable: <color=#8A5610>{0:N0} G</color> ({1} ★ kept)", "ขายได้: <color=#8A5610>{0:N0} G</color> (ล็อก ★ {1})", unlockedGold, lockedCount)
            : GameLocalization.Tf("Total: <color=#8A5610>{0:N0} G</color>", "มูลค่ารวม: <color=#8A5610>{0:N0} G</color>", unlockedGold);

        Button sellAllBtn = CreateGrimoireWoodButton("SellAll", sellBar.transform, new Vector2(170f, 32f),
            GameLocalization.Tf("Sell {0} (+{1} G)", "ขายที่ปลดล็อก (+{1} G)", unlockedCount, unlockedGold), 11, GrimoireTheme.BrassGoldBright, () =>
            {
                bool ok = FishingInventoryState.TrySellAllFish(out string msg, out _, out _);
                ShowModalFeedback(msg, ok);
                _forceModalRefresh = true;
            });
        sellAllBtn.interactable = unlockedCount > 0;
        AnchorTopLeft((RectTransform)sellAllBtn.transform, 198f, -7f, 170f, 32f);

        IReadOnlyList<CaughtFishRecord> bag = FishingInventoryState.FishBag;
        if (bag.Count == 0)
        {
            AddEmptyJournalNote(_journalRightContent,
                GameLocalization.T(
                    "Your basket is empty!\nStand near Crescent Lake and press [K] to fish.",
                    "กระเป๋าปลายังว่างเปล่า!\nเดินไปริมทะเลสาบ กด [K] ถือเบ็ด แล้วกด [คลิกซ้าย] ค้างเพื่อเหวี่ยงเบ็ดตกปลา"));
            return;
        }

        for (int i = 0; i < bag.Count; i++)
        {
            int idx = i;
            CaughtFishRecord rec = bag[i];
            FishSpeciesDef def = FishingCatalog.GetFish(rec.fishId);
            if (def == null) continue;

            FishingCatalog.GetFishMealStats(def, rec.weightKg, out int healHp, out float restoreSta, out int atkBonus, out float dur);
            string fishName = GameLocalization.T(def.nameEn, def.nameTh);
            string pbTag = rec.isPersonalBest ? GameLocalization.T(" ★PB", " ★สถิติ") : "";
            string buffTxt = atkBonus > 0
                ? GameLocalization.Tf(" • +{0}ATK", " • +{0}ATK", atkBonus)
                : "";

            GameObject row = CreateGrimoireCard(_journalRightContent, 66f,
                rec.isFavorite ? new Color(1.00f, 0.95f, 0.82f, 0.98f) : new Color(0.96f, 0.92f, 0.84f, 0.96f),
                raritySlot: def.rarity, iconSprite: null);

            FishpediaPreviewStudio studio = FishpediaPreviewStudio.EnsureExists();
            Transform slotTr = row.transform.Find("IconSlot");
            if (slotTr != null && studio != null)
            {
                bool thumbReady = studio.TryGetCachedThumbnail(rec.fishId, discovered: true, out Texture2D fishThumb);
                Transform qTr = slotTr.Find("QMark");
                var rawGo = new GameObject("BagFishThumb", typeof(RectTransform), typeof(CanvasRenderer), typeof(RawImage));
                rawGo.transform.SetParent(slotTr, false);
                StretchFull(rawGo.transform, new Vector2(-8f, -8f));
                RawImage raw = rawGo.GetComponent<RawImage>();
                raw.texture = thumbReady ? fishThumb : null;
                raw.raycastTarget = false;
                rawGo.SetActive(thumbReady);
                if (qTr != null) qTr.gameObject.SetActive(!thumbReady);
                _bagThumbEntries.Add((raw, qTr != null ? qTr.gameObject : null, rec.fishId));
            }

            ItemTier mapBagTier = def.rarity switch { FishRarity.Rare => ItemTier.Rare, FishRarity.Epic => ItemTier.Epic, FishRarity.Legendary => ItemTier.Legendary, _ => ItemTier.Normal };
            Text tTitle = MakeText("Title", row.transform, Vector2.zero, Vector2.zero, 12, FontStyle.Bold, GrimoireTheme.GetInkTierColor(mapBagTier), TextAnchor.MiddleLeft);
            AnchorTopLeft(tTitle.rectTransform, 60f, -8f, 132f, 24f);
            ApplyBestFit(tTitle, 8, 12);
            tTitle.text = $"{fishName}<color=#8A5610>{pbTag}</color>";

            Text tSub = MakeText("Sub", row.transform, Vector2.zero, Vector2.zero, 10, FontStyle.Normal, GrimoireTheme.InkSecondary, TextAnchor.MiddleLeft);
            AnchorTopLeft(tSub.rectTransform, 60f, -34f, 132f, 22f);
            ApplyBestFit(tSub, 7, 10);
            tSub.text = GameLocalization.Tf("{0:0.00}kg • +{1}HP/{2:0}STA{3}", "{0:0.00}กก. ฮีล+{1}/STA+{2:0}{3}", rec.weightKg, healHp, restoreSta, buffTxt);

            Button favBtn = CreateGrimoireWoodButton("Fav", row.transform, new Vector2(28f, 34f),
                rec.isFavorite ? "★" : "☆", 13,
                rec.isFavorite ? GrimoireTheme.BrassGoldBright : GrimoireTheme.ParchmentMid, () =>
                {
                    bool ok = FishingInventoryState.ToggleFavoriteAt(idx, out _, out string msg);
                    ShowModalFeedback(msg, ok);
                    _forceModalRefresh = true;
                });
            AnchorTopLeft((RectTransform)favBtn.transform, 194f, -16f, 28f, 34f);

            Button packBtn = CreateGrimoireWoodButton("Pack", row.transform, new Vector2(42f, 34f),
                GameLocalization.T("Pack", "ห่อ"), 10, new Color(0.72f, 0.92f, 1.0f, 1f), () =>
                {
                    if (def.rarity >= FishRarity.Rare)
                    {
                        ShowPackConfirmModal(idx, fishName, def.rarity, rec.sellGold, healHp, restoreSta, atkBonus, dur);
                    }
                    else
                    {
                        bool ok = FishingInventoryState.TryPackFishAsFood(idx, out string msg);
                        ShowModalFeedback(msg, ok);
                        _forceModalRefresh = true;
                    }
                });
            packBtn.interactable = !rec.isFavorite;
            AnchorTopLeft((RectTransform)packBtn.transform, 225f, -16f, 42f, 34f);

            Button eatBtn = CreateGrimoireWoodButton("Eat", row.transform, new Vector2(40f, 34f),
                GameLocalization.T("Eat", "กิน"), 10, new Color(0.68f, 0.96f, 0.68f, 1f), () =>
                {
                    bool ok = FishingInventoryState.TryEatFishAt(idx, out string msg);
                    ShowModalFeedback(msg, ok);
                    _forceModalRefresh = true;
                });
            eatBtn.interactable = !rec.isFavorite;
            AnchorTopLeft((RectTransform)eatBtn.transform, 270f, -16f, 40f, 34f);

            Button sellBtn = CreateGrimoireWoodButton("Sell", row.transform, new Vector2(58f, 34f),
                rec.isFavorite ? GameLocalization.T("Safe", "ล็อก") : $"{rec.sellGold}G", 10,
                rec.isFavorite ? GrimoireTheme.ParchmentMid : GrimoireTheme.BrassGoldBright, () =>
                {
                    bool ok = FishingInventoryState.TrySellFishAt(idx, out string msg, out _);
                    ShowModalFeedback(msg, ok);
                    _forceModalRefresh = true;
                });
            sellBtn.interactable = !rec.isFavorite;
            AnchorTopLeft((RectTransform)sellBtn.transform, 313f, -16f, 58f, 34f);
        }
    }

    // ------------------------------------------------------------------ Tab 1: Rods & Reels Spread

    private void BuildRodsAndReelsSpread()
    {
        CreatePageRibbonHeader(_journalLeftRoot, GrimoireTheme.GetBannerWideRedSprite(), Color.white, GameLocalization.T("FISHING RODS (6 TIERS)", "คันเบ็ดตกปลา 6 ระดับ"));

        FishingRodSpec[] rods = FishingCatalog.Rods;
        for (int i = 0; i < rods.Length; i++)
        {
            FishingRodSpec r = rods[i];
            int tier = r.tier;
            bool owned = FishingInventoryState.OwnedRodTier >= tier;
            bool equipped = FishingInventoryState.HasRod && FishingInventoryState.EquippedRodTier == tier;
            bool isFreeStarter = tier == 0 && !FishingInventoryState.HasRod;

            FishRarity mapRar = tier switch { 1 => FishRarity.Rare, 2 => FishRarity.Epic, 3 => FishRarity.Legendary, 4 => FishRarity.Legendary, 5 => FishRarity.Mystic, _ => FishRarity.Common };
            ItemTier itemTier = tier switch { 1 => ItemTier.Rare, 2 => ItemTier.Epic, 3 => ItemTier.Legendary, 4 => ItemTier.Mythic, 5 => ItemTier.Mystic, _ => ItemTier.Normal };
            Sprite rodIcon = ItemRegistry.Get(r.rodId)?.icon ?? ItemRegistry.GetOrCreateFishingRodIcon(itemTier);
            string stats = GameLocalization.Tf(
                "Range {0:0}m • Luck +{1:0}% • Calm -{2:0}%",
                "ระยะ {0:0}ม. • โชค +{1:0}% • ลดดุ {2:0}%",
                r.maxCastDistance, r.rareLuckBonus * 100f, (1f - r.fishCalmFactor) * 100f);

            string btnLbl = equipped
                ? GameLocalization.T("Equipped ✓", "ถืออยู่ ✓")
                : (owned ? GameLocalization.T("Equip", "สวมใส่") : (isFreeStarter ? GameLocalization.T("FREE!", "รับฟรี!") : $"{r.buyCostGold:N0} G"));

            Color btnTxtCol = equipped ? GrimoireTheme.ParchmentMid : (isFreeStarter ? new Color(0.65f, 1f, 0.68f, 1f) : GrimoireTheme.BrassGoldBright);

            GameObject card = CreateGrimoireCard(_journalLeftRoot, 74f, new Color(0.96f, 0.92f, 0.84f, 0.96f), raritySlot: mapRar, iconSprite: rodIcon);
            Text tt = MakeText("Title", card.transform, Vector2.zero, Vector2.zero, 13, FontStyle.Bold, GrimoireTheme.InkPrimary, TextAnchor.MiddleLeft);
            AnchorTopLeft(tt.rectTransform, 64f, -4f, 184f, 20f);
            ApplyBestFit(tt, 9, 13);
            tt.text = GameLocalization.T(r.nameEn, r.nameTh);

            Text ts = MakeText("Stats", card.transform, Vector2.zero, Vector2.zero, 10, FontStyle.Bold, GrimoireTheme.InkGoldAccent, TextAnchor.MiddleLeft);
            AnchorTopLeft(ts.rectTransform, 64f, -24f, 184f, 18f);
            ApplyBestFit(ts, 8, 10);
            ts.text = stats;

            Text td = MakeText("Desc", card.transform, Vector2.zero, Vector2.zero, 9, FontStyle.Normal, GrimoireTheme.InkSecondary, TextAnchor.UpperLeft);
            AnchorTopLeft(td.rectTransform, 64f, -43f, 184f, 26f);
            td.lineSpacing = 0.90f;
            ApplyBestFit(td, 8, 9);
            td.text = GameLocalization.T(r.descEn, r.descTh);

            Sprite medalSp = GrimoireTheme.GetMedalSprite(Mathf.Min(tier, 3));
            if (medalSp != null)
            {
                GameObject medalGo = MakeSimpleSprite("TierMedal", card.transform, medalSp, Color.white);
                AnchorTopLeft((RectTransform)medalGo.transform, 250f, -13f, 22f, 46f);
            }

            Button actionBtn = CreateGrimoireWoodButton("Act", card.transform, new Vector2(96f, 34f), btnLbl, 11, btnTxtCol, () =>
            {
                bool ok;
                string msg;
                if (owned)
                {
                    FishingInventoryState.SetEquippedRodTier(tier);
                    ok = true;
                    msg = GameLocalization.Tf("Equipped {0}", "เปลี่ยนใช้ {0} แล้ว", GameLocalization.T(r.nameEn, r.nameTh));
                }
                else if (isFreeStarter)
                {
                    ok = FishingInventoryState.TryClaimStarterRodKit(out msg);
                }
                else
                {
                    ok = FishingInventoryState.TryBuyRodUpgrade(tier, out msg);
                }
                ShowModalFeedback(msg, ok);
                _forceModalRefresh = true;
            });
            actionBtn.interactable = !equipped;
            AnchorTopLeft((RectTransform)actionBtn.transform, 278f, -20f, 96f, 34f);
        }

        // ---- RIGHT PAGE: Spinning Reels & Guide ----
        CreatePageRibbonHeader(_journalRightContent, GrimoireTheme.GetBannerWideRedSprite(), Color.white, GameLocalization.T("SPINNING REELS", "รอกตกปลา & สมรรถนะ"));

        FishingReelSpec[] reels = FishingCatalog.Reels;
        for (int i = 0; i < reels.Length; i++)
        {
            FishingReelSpec rl = reels[i];
            int tier = rl.tier;
            bool owned = FishingInventoryState.OwnedReelTier >= tier;
            bool needRod = !FishingInventoryState.HasRod && tier > 0;
            FishRarity mapRar = tier switch { 1 => FishRarity.Rare, 2 => FishRarity.Epic, 3 => FishRarity.Legendary, _ => FishRarity.Common };

            string stats = GameLocalization.Tf(
                "Speed x{0:0.00} • Tension x{1:0.00} • Bar +{2:0}%",
                "กรอ x{0:0.00} • รับตึง x{1:0.00} • แถบ +{2:0}%",
                rl.reelSpeedBonus, rl.maxTensionCapacity, (rl.trackerHeightScale - 1f) * 100f);

            string btnLbl = owned
                ? GameLocalization.T("Owned ✓", "มีแล้ว ✓")
                : (needRod ? GameLocalization.T("Need Rod", "ต้องมีเบ็ด") : $"{rl.buyCostGold:N0} G");

            GameObject card = CreateGrimoireCard(_journalRightContent, 96f, new Color(0.96f, 0.92f, 0.84f, 0.96f), raritySlot: mapRar, iconSprite: null);
            Text tt = MakeText("Title", card.transform, Vector2.zero, Vector2.zero, 14, FontStyle.Bold, GrimoireTheme.InkPrimary, TextAnchor.MiddleLeft);
            AnchorTopLeft(tt.rectTransform, 64f, -7f, 184f, 22f);
            ApplyBestFit(tt, 10, 14);
            tt.text = GameLocalization.T(rl.nameEn, rl.nameTh);

            Text ts = MakeText("Stats", card.transform, Vector2.zero, Vector2.zero, 11, FontStyle.Bold, GrimoireTheme.InkGoldAccent, TextAnchor.MiddleLeft);
            AnchorTopLeft(ts.rectTransform, 64f, -30f, 184f, 20f);
            ApplyBestFit(ts, 9, 11);
            ts.text = stats;

            Text td = MakeText("Desc", card.transform, Vector2.zero, Vector2.zero, 10, FontStyle.Normal, GrimoireTheme.InkSecondary, TextAnchor.UpperLeft);
            AnchorTopLeft(td.rectTransform, 64f, -52f, 184f, 36f);
            td.lineSpacing = 0.92f;
            ApplyBestFit(td, 8, 10);
            td.text = GameLocalization.T(rl.descEn, rl.descTh);

            Sprite reelMedalSp = GrimoireTheme.GetMedalSprite(tier);
            if (reelMedalSp != null)
            {
                GameObject medalGo = MakeSimpleSprite("TierMedal", card.transform, reelMedalSp, Color.white);
                AnchorTopLeft((RectTransform)medalGo.transform, 250f, -22f, 24f, 52f);
            }

            Button buyBtn = CreateGrimoireWoodButton("BuyReel", card.transform, new Vector2(96f, 36f), btnLbl, 12,
                owned ? GrimoireTheme.ParchmentMid : GrimoireTheme.BrassGoldBright, () =>
                {
                    bool ok = FishingInventoryState.TryBuyReelUpgrade(tier, out string msg);
                    ShowModalFeedback(msg, ok);
                    _forceModalRefresh = true;
                });
            buyBtn.interactable = !owned && !needRod;
            AnchorTopLeft((RectTransform)buyBtn.transform, 278f, -30f, 96f, 36f);
        }

        GameObject gearNote = CreateGrimoireCard(_journalRightContent, 72f, new Color(0.96f, 0.92f, 0.84f, 0.96f), raritySlot: null, iconSprite: null);
        Text gTxt = MakeText("GN", gearNote.transform, Vector2.zero, Vector2.zero, 11, FontStyle.Normal, GrimoireTheme.InkSecondary, TextAnchor.MiddleLeft);
        AnchorTopLeft(gTxt.rectTransform, 14f, -8f, 356f, 56f);
        ApplyBestFit(gTxt, 9, 11);
        gTxt.text = GameLocalization.T(
            "<b>Tackle Tip:</b> Better rods boost rare catch luck & calm wild fish. Better reels widen the green catch zone and prevent snapping!",
            "<b>เคล็ดลับนักตกปลา:</b> คันเบ็ดระดับสูงช่วยเพิ่มโอกาสได้ปลาหายากและลดความพยศ ส่วนรอกระดับสูงช่วยขยายแถบสีเขียวและรับแรงตึงได้มากขึ้น!");
    }

    // ------------------------------------------------------------------ Tab 2: Bait Shop (Mystery ? Placeholders + Grimoire Slots)

    private void RefreshBaitShopSpread()
    {
        FishingBaitSpec[] baits = FishingCatalog.Baits;
        _selectedBaitShopIdx = Mathf.Clamp(_selectedBaitShopIdx, 0, baits.Length - 1);
        FishingBaitSpec sel = baits[_selectedBaitShopIdx];
        int selQty = FishingInventoryState.GetBaitCount(sel.baitId);
        bool selEquipped = string.Equals(FishingInventoryState.EquippedBaitId, sel.baitId, StringComparison.OrdinalIgnoreCase) && selQty > 0;

        PlayerCombat local = PlayerCombat.Local;
        int playerGold = local != null ? local.NetworkGold : 0;

        // Left Grimoire_QuestScroll Showcase
        _baitScrollTitle.text = GameLocalization.T(sel.nameEn, sel.nameTh).ToUpperInvariant();
        _baitScrollOwnedQty.text = selQty.ToString();

        Sprite selBaitSp = GrimoireTheme.GetBaitIconSprite(sel.baitId);
        if (_baitScrollIconImg != null)
        {
            _baitScrollIconImg.sprite = selBaitSp;
            _baitScrollIconImg.enabled = selBaitSp != null;
        }
        if (_baitScrollIconFallbackQ != null)
            _baitScrollIconFallbackQ.gameObject.SetActive(selBaitSp == null);

        int starRating = _selectedBaitShopIdx switch { 0 => 2, 1 => 4, _ => 5 };
        Sprite starSp = GrimoireTheme.GetStarGoldSprite() ?? GrimoireTheme.GetIconLevelStar();
        for (int s = 0; s < 5; s++)
        {
            bool lit = s < starRating;
            _baitScrollStars[s].sprite = starSp;
            _baitScrollStars[s].color = lit ? Color.white : new Color(0.28f, 0.25f, 0.23f, 0.72f);
        }

        _baitStatSpeedLbl.text = GameLocalization.T("Bite Speed", "ความเร็วตอด");
        _baitStatSpeedFill.fillAmount = Mathf.Clamp01(sel.waitSpeedBonus / 0.45f);

        _baitStatLuckLbl.text = GameLocalization.T("Rare Luck", "โชคหายาก");
        _baitStatLuckFill.fillAmount = Mathf.Clamp01(sel.rarityLuckBonus / 0.45f);

        _baitStatNightLbl.text = GameLocalization.T("Night Lure", "ล่อปลากลางคืน");
        _baitStatNightFill.fillAmount = sel.luresNightFish ? 0.92f : 0.22f;

        _baitScrollDesc.text = GameLocalization.T(sel.descEn, sel.descTh);

        _baitScrollEquipBtn.interactable = selQty > 0 && !selEquipped;
        _baitScrollEquipBtnText.color = selEquipped ? new Color(0.65f, 1f, 0.68f, 1f) : (selQty > 0 ? GrimoireTheme.BrassGoldBright : GrimoireTheme.ParchmentMid);
        _baitScrollEquipBtnText.text = selEquipped
            ? GameLocalization.T("Currently Equipped ✓", "กำลังใช้งาน ✓")
            : (selQty > 0 ? GameLocalization.T("Equip Bait", "ใส่เหยื่อนี้") : GameLocalization.T("Out of Stock", "ยังไม่มีเหยื่อ"));

        // Right Hanging Shop Board (Grimoire_SlotGold / SlotBronze + Mystery '?')
        _baitRackHeader.text = GameLocalization.T("ANGLER KAI'S BAIT SHOP  (PACK OF 5)", "ร้านเหยื่อลุงไค  (ชุดละ 5 ชิ้น)");

        for (int i = 0; i < 3 && i < baits.Length; i++)
        {
            FishingBaitSpec b = baits[i];
            int q = FishingInventoryState.GetBaitCount(b.baitId);
            bool selected = i == _selectedBaitShopIdx;
            bool isUsing = string.Equals(FishingInventoryState.EquippedBaitId, b.baitId, StringComparison.OrdinalIgnoreCase) && q > 0;

            GrimoireTheme.ApplySliced(_baitRackBannerBg[i],
                selected ? GrimoireTheme.GetSlotGoldSprite() : GrimoireTheme.GetSlotBronzeSprite(),
                selected ? Color.white : new Color(0.84f, 0.80f, 0.74f, 0.95f));

            Sprite rackSp = GrimoireTheme.GetBaitIconSprite(b.baitId);
            if (_baitRackIconImg[i] != null)
            {
                _baitRackIconImg[i].sprite = rackSp;
                _baitRackIconImg[i].enabled = rackSp != null;
            }
            if (_baitRackIconFallbackQ[i] != null)
                _baitRackIconFallbackQ[i].gameObject.SetActive(rackSp == null);

            _baitRackTitle[i].text = GameLocalization.T(b.nameEn, b.nameTh);
            _baitRackTitle[i].color = selected ? GrimoireTheme.BrassGoldBright : GrimoireTheme.WaxSealText;

            _baitRackEquippedTag[i].gameObject.SetActive(q > 0 || isUsing);
            if (isUsing)
            {
                _baitRackEquippedTag[i].text = GameLocalization.Tf("✓ x{0}", "✓ x{0}", q);
                _baitRackEquippedTag[i].color = new Color(0.56f, 0.98f, 0.66f, 1f);
            }
            else if (q > 0)
            {
                _baitRackEquippedTag[i].text = $"x{q}";
                _baitRackEquippedTag[i].color = GrimoireTheme.ParchmentLight;
            }

            _baitRackPrice[i].text = $"{b.buyCostPer5}";
        }

        _baitRackBuyBtnText.text = GameLocalization.Tf("BUY  +5  ({0} G)", "ซื้อ  +5  ({0} G)", sel.buyCostPer5);
        bool canAfford = playerGold >= sel.buyCostPer5;
        string colHex = canAfford ? "#A6E896" : "#FF9988";
        _baitRackWalletText.text = GameLocalization.Tf(
            "Your Gold: <color={0}><b>{1:N0} G</b></color>   •   Pack adds +5 Bait",
            "เงินของคุณ: <color={0}><b>{1:N0} G</b></color>   •   ซื้อครั้งละ 5 ชิ้น",
            colHex, playerGold);
        _baitRackTapHint.text = GameLocalization.T(
            "Select a bait slot above to view details & equip on the scroll",
            "คลิกเลือกเหยื่อด้านบนเพื่อดูค่าพลังและกดใส่เหยื่อทางซ้าย");

        // Compact Controls Rebind Footer
        _baitKeyHeaderText.text = GameLocalization.T("Fishing Keybinds", "ตั้งค่าปุ่มลัดตกปลา");
        string[] kNames =
        {
            GameLocalization.T("Draw / Stow Rod", "ถือ / เก็บคันเบ็ด"),
            GameLocalization.T("Cycle Bait", "สลับเปลี่ยนเหยื่อ"),
            GameLocalization.T("Fishpedia Book", "เปิดสมุดปลา")
        };
        string[] kCodes =
        {
            FishingController.KeyPrefs.Label(FishingController.KeyPrefs.RodToggleKey),
            FishingController.KeyPrefs.Label(FishingController.KeyPrefs.BaitCycleKey),
            FishingController.KeyPrefs.Label(FishingController.KeyPrefs.LogbookKey)
        };
        for (int k = 0; k < 3; k++)
        {
            bool wait = _rebindingSlot == (k + 1);
            _baitKeyRowLabel[k].text = kNames[k];
            _baitKeyBtnText[k].color = wait ? GrimoireTheme.BrassGoldBright : GrimoireTheme.WaxSealText;
            _baitKeyBtnText[k].text = wait ? GameLocalization.T("Press Key...", "กดปุ่ม...") : $"[ {kCodes[k]} ]";
        }
        _baitKeyResetText.text = GameLocalization.T("Reset Keys", "คืนค่าปุ่ม");
        _baitKeyTipText.text = GameLocalization.T(
            "Cast/Reel: [LMB]  •  Counter Surge: [RMB]  •  Angler Shop: [G]",
            "เหวี่ยง/ดึงปลา: [คลิกซ้าย]  •  สวนกระชาก: [คลิกขวา]  •  ลุงไค: [G]");
    }

    // ------------------------------------------------------------------ Tab 3: Fishpedia 2-Page Book (Grimoire Assets)

    private void BuildSortedFishList()
    {
        FishSpeciesDef[] src = FishingCatalog.AllFish;
        int n = Mathf.Min(PediaSlotCapacity, src.Length);
        for (int i = 0; i < n; i++) _sortedFish[i] = src[i];

        if (_pediaSortMode == PediaSortMode.CaughtFirst)
        {
            Array.Sort(_sortedFish, 0, n, Comparer<FishSpeciesDef>.Create((a, b) =>
            {
                var ea = FishingInventoryState.GetPediaEntry(a.fishId);
                var eb = FishingInventoryState.GetPediaEntry(b.fishId);
                int ca = (ea != null && ea.caughtCount > 0) ? 1 : 0;
                int cb = (eb != null && eb.caughtCount > 0) ? 1 : 0;
                if (cb != ca) return cb.CompareTo(ca);
                return b.rarity.CompareTo(a.rarity);
            }));
        }
        else if (_pediaSortMode == PediaSortMode.RarityDesc)
        {
            Array.Sort(_sortedFish, 0, n, Comparer<FishSpeciesDef>.Create((a, b) => b.rarity.CompareTo(a.rarity)));
        }
    }

    private void RefreshFishpediaBook()
    {
        BuildSortedFishList();

        FishSpeciesDef[] all = FishingCatalog.AllFish;
        _selectedFishCatalogIdx = Mathf.Clamp(_selectedFishCatalogIdx, 0, all.Length - 1);
        FishSpeciesDef sel = all[_selectedFishCatalogIdx];
        FishpediaEntryData entry = FishingInventoryState.GetPediaEntry(sel.fishId);
        bool discovered = entry != null && entry.caughtCount > 0;

        FishpediaPreviewStudio studio = FishpediaPreviewStudio.EnsureExists();
        if (studio != null)
        {
            studio.SetLivePreview(sel.fishId, discovered);
            if (_pediaLiveView != null && studio.LiveTexture != null)
                _pediaLiveView.texture = studio.LiveTexture;
        }

        Color rarCol = FishingCatalog.GetRarityColor(sel.rarity);
        _pediaBannerBg.sprite = GrimoireTheme.GetBannerWideRedSprite() ?? GrimoireTheme.GetBannerRedSprite();
        _pediaBannerBg.type = Image.Type.Simple;
        _pediaBannerBg.preserveAspect = false;
        _pediaBannerBg.color = discovered ? Color.Lerp(rarCol, Color.white, 0.72f) : new Color(0.76f, 0.72f, 0.70f, 1f);
        _pediaBannerTitle.color = GrimoireTheme.WaxSealText;
        _pediaBannerTitle.text = discovered
            ? GameLocalization.T(sel.nameEn, sel.nameTh).ToUpperInvariant()
            : GameLocalization.T("??? (UNCAUGHT)", "??? (ยังไม่เคยตกได้)");

        GrimoireTheme.ApplySliced(_pediaRarityPillBg, GrimoireTheme.GetWoodPlaqueSprite(), Color.white);
        _pediaRarityPillText.text = FishingCatalog.GetRarityLabel(sel.rarity);
        _pediaRarityPillText.color = Color.Lerp(rarCol, Color.white, 0.42f);
        _pediaZoneBadgeText.text = FishingCatalog.GetZoneLabel(sel.primaryZone);
        if (_pediaZoneBadgeImg != null)
        {
            Sprite zb = GrimoireTheme.GetZoneBadgeSprite((int)sel.primaryZone);
            _pediaZoneBadgeImg.sprite = zb;
            _pediaZoneBadgeImg.enabled = zb != null;
        }
        if (_pediaRecordSealGo != null)
            _pediaRecordSealGo.SetActive(discovered);

        string envStr = sel.envPreference switch
        {
            FishEnvironmentPreference.NightOnly => GameLocalization.T("Night Only", "ออกหากินกลางคืน"),
            FishEnvironmentPreference.RainPreferred => GameLocalization.T("Rain / Storm Preferred", "ชุกชุมช่วงฝนตก / พายุ"),
            FishEnvironmentPreference.NightOrRain => GameLocalization.T("Night or Rain / Storm", "กลางคืน & ช่วงฝนตก"),
            _ => GameLocalization.T("All Day", "ออกได้ตลอดทั้งวัน")
        };

        FishingInventoryState.GetZoneMasteryProgress(sel.primaryZone, out int zDisc, out int zTot, out bool zDone);
        string zSetTag = zDone
            ? GameLocalization.Tf("({0}/{1} ✓ Mastery!)", "(ครบโซน {0}/{1} ✓!)", zDisc, zTot)
            : GameLocalization.Tf("({0}/{1} Set)", "({0}/{1} โซนนี้)", zDisc, zTot);
        _pediaHabitatText.text = $"{FishingCatalog.GetZoneLabel(sel.primaryZone)} {zSetTag}  •  {envStr}";
        _pediaCountText.text = discovered
            ? GameLocalization.Tf("Total Count: <b>{0}</b>", "จำนวนที่จับได้ทั้งหมด: <b>{0} ตัว</b>", entry.caughtCount)
            : GameLocalization.T("Total Count: <b>0</b>", "จำนวนที่จับได้ทั้งหมด: <b>0 ตัว</b>");

        _pediaBiggestDividerText.text = GameLocalization.T("~  BIGGEST CATCH  ~", "~  สถิติสูงสุด  ~");

        if (discovered)
        {
            int maxValEst = Mathf.Max(5, Mathf.RoundToInt(sel.basePriceGold + entry.bestWeightKg * sel.pricePerKgGold));
            _pediaBiggestStatsText.text = GameLocalization.Tf(
                "Record: <b>{0:0.00} kg</b>  |  Est. {1} G\nRange: {2:0.00}–{3:0.00} kg  •  Wildness {4:0.0}x",
                "น้ำหนักสูงสุด: <b>{0:0.00} กก.</b>  |  ราคา ~{1} G\nช่วงน้ำหนักสายพันธุ์: {2:0.00}–{3:0.00} กก. • ความพยศ {4:0.0}x",
                entry.bestWeightKg, maxValEst, sel.minWeightKg, sel.maxWeightKg, sel.wildness);
        }
        else
        {
            string hint;
            if (sel.envPreference == FishEnvironmentPreference.NightOnly)
            {
                hint = GameLocalization.T("Night time, Storm Vortex, or Dusk + Glowfly/Kraken Bait.", "ช่วงกลางคืน, วงพายุ หรือช่วงโพล้เพล้ + เหยื่อหิ่งห้อย/คราเคน");
            }
            else if (sel.primaryZone == FishingZoneKind.Deep && !sel.appearsInAnyZone)
            {
                hint = GameLocalization.T("Deep Lake only (>=13.5m from shore) — upgrade Rod Tier 1-3!", "เฉพาะน้ำลึกกลางบ่อ (>=13.5ม.) — ใช้เบ็ดระดับ 1–3 เหวี่ยงให้ถึง!");
            }
            else if (sel.primaryZone == FishingZoneKind.Swamp)
            {
                hint = GameLocalization.T("Thrives near Swamp Reeds & shallow banks.", "ชุกชุมแถบบึงกก & ริมตลิ่งหนองน้ำ (Swamp)");
            }
            else if (sel.primaryZone == FishingZoneKind.Coast)
            {
                hint = GameLocalization.T("Thrives at eastern Coast surf & sandy shores.", "ชุกชุมแถบชายหาดฝั่งตะวันออก (Coast)");
            }
            else
            {
                hint = GameLocalization.Tf("Best in {0} or active Hotspots.", "ชุกชุมในโซน {0} หรือวงฝูงปลาพิเศษ", FishingCatalog.GetZoneLabel(sel.primaryZone));
            }
            _pediaBiggestStatsText.text = GameLocalization.Tf(
                "Range: {0:0.00}–{1:0.00} kg\n<i>{2}</i>",
                "น้ำหนักโดยประมาณ: {0:0.00}–{1:0.00} กก.\n<i>{2}</i>",
                sel.minWeightKg, sel.maxWeightKg, hint);
        }

        _pediaDescText.text = discovered
            ? GameLocalization.T(sel.descEn, sel.descTh)
            : GameLocalization.T("Catch this species once to reveal its full angler log.", "จับปลาชนิดนี้ให้ได้อย่างน้อย 1 ตัวเพื่อปลดล็อกบันทึกข้อมูล");

        // Milestone Progress Strip
        int discCount = FishingInventoryState.DiscoveredSpeciesCount;
        int claimableIdx = FishingInventoryState.GetNextClaimableMilestoneIndex();
        FishingCatalog.FishpediaMilestoneSpec targetMs = claimableIdx >= 0 ? FishingCatalog.Milestones[claimableIdx] : null;
        if (targetMs == null)
        {
            for (int m = 0; m < FishingCatalog.Milestones.Length; m++)
            {
                if (!FishingInventoryState.IsMilestoneClaimed(m))
                {
                    targetMs = FishingCatalog.Milestones[m];
                    break;
                }
            }
        }

        if (targetMs != null)
        {
            _pediaMilestoneBarFill.fillAmount = Mathf.Clamp01((float)discCount / Mathf.Max(1, targetMs.requiredSpecies));
            _pediaMilestoneTitleText.text = GameLocalization.Tf(
                "Collection Milestone ({0}/{1}): +{2} G",
                "เป้าหมายสมุดปลา ({0}/{1} ชนิด): รางวัล +{2} G",
                Mathf.Min(discCount, targetMs.requiredSpecies), targetMs.requiredSpecies, targetMs.rewardGold);

            bool canClaim = claimableIdx >= 0;
            _pediaMilestoneBtn.interactable = canClaim;
            _pediaMilestoneBtnText.color = canClaim ? GrimoireTheme.BrassGoldBright : GrimoireTheme.ParchmentMid;
            _pediaMilestoneBtnText.text = canClaim
                ? GameLocalization.T("Claim!", "รับรางวัล!")
                : GameLocalization.Tf("{0} left", "อีก {0}", Mathf.Max(1, targetMs.requiredSpecies - discCount));
        }
        else
        {
            _pediaMilestoneBarFill.fillAmount = 1f;
            _pediaMilestoneTitleText.text = GameLocalization.T("All Fishpedia Milestones Claimed!", "ครบทุกเป้าหมายสมุดปลาแล้ว!");
            _pediaMilestoneBtn.interactable = false;
            _pediaMilestoneBtnText.color = GrimoireTheme.ParchmentMid;
            _pediaMilestoneBtnText.text = GameLocalization.T("Done ✓", "ครบ ✓");
        }

        // Right Page Counter, Sort & 4x5 Grimoire Slots
        _pediaCounterText.text = $"{discCount} / {all.Length}";
        _pediaSortPrefixText.text = GameLocalization.T("SORT BY", "เรียงตาม");
        _pediaSortBtnText.text = _pediaSortMode switch
        {
            PediaSortMode.CaughtFirst => GameLocalization.T("CAUGHT", "ค้นพบแล้ว"),
            PediaSortMode.RarityDesc => GameLocalization.T("RARITY", "ความหายาก"),
            _ => GameLocalization.T("DEFAULT", "ทั้งหมด")
        };

        RefreshFishpediaGridThumbnailsOnly();
    }

    private void RefreshFishpediaGridThumbnailsOnly()
    {
        FishSpeciesDef[] all = FishingCatalog.AllFish;
        FishSpeciesDef sel = all[Mathf.Clamp(_selectedFishCatalogIdx, 0, all.Length - 1)];
        FishpediaPreviewStudio studio = FishpediaPreviewStudio.EnsureExists();

        for (int i = 0; i < PediaSlotCapacity; i++)
        {
            FishSpeciesDef def = _sortedFish[i];
            if (def == null) continue;
            FishpediaEntryData e = FishingInventoryState.GetPediaEntry(def.fishId);
            bool isDisc = e != null && e.caughtCount > 0;
            bool isSel = def == sel;

            GrimoireTheme.ApplySliced(_pediaSlotBg[i],
                isSel ? GrimoireTheme.GetSlotGoldSprite() : GrimoireTheme.GetSlotBronzeSprite(),
                isSel ? Color.white : (isDisc ? new Color(0.98f, 0.94f, 0.86f, 1f) : new Color(0.84f, 0.80f, 0.74f, 0.94f)));

            // ไม่วางกรอบสีทับรูปปลา (เพื่อไม่ให้กรอบมาบังตัวปลาในสมุดตามคำขอ)
            if (_pediaSlotRarityFrame[i] != null)
                _pediaSlotRarityFrame[i].gameObject.SetActive(false);

            _pediaSlotCornerStar[i].gameObject.SetActive(isDisc);
            if (isDisc)
            {
                _pediaSlotCornerStar[i].color = def.rarity >= FishRarity.Rare
                    ? GrimoireTheme.BrassGoldBright
                    : new Color(0.95f, 0.92f, 0.82f, 0.9f);
            }

            if (studio != null)
            {
                Texture2D thumb = studio.GetOrRenderThumbnail(def.fishId, isDisc);
                _pediaSlotThumb[i].texture = thumb;
                _pediaSlotThumb[i].color = isDisc ? Color.white : new Color(0.24f, 0.20f, 0.16f, 0.90f);
            }
        }
    }

    private void OnClickPediaGridSlot(int sortedIndex)
    {
        if (sortedIndex < 0 || sortedIndex >= _sortedFish.Length || _sortedFish[sortedIndex] == null) return;
        FishSpeciesDef chosen = _sortedFish[sortedIndex];
        for (int c = 0; c < FishingCatalog.AllFish.Length; c++)
        {
            if (FishingCatalog.AllFish[c] == chosen)
            {
                _selectedFishCatalogIdx = c;
                break;
            }
        }
        GameAudioManager.Play(GameSfxCue.UiClick);
        RefreshFishpediaBook();
    }

    private void RefreshBagRowThumbnailsOnly()
    {
        if (_bagThumbEntries.Count == 0) return;
        FishpediaPreviewStudio studio = FishpediaPreviewStudio.EnsureExists();
        if (studio == null) return;
        for (int i = 0; i < _bagThumbEntries.Count; i++)
        {
            var item = _bagThumbEntries[i];
            if (item.raw == null || item.raw.texture != null) continue;
            if (studio.TryGetCachedThumbnail(item.fishId, discovered: true, out Texture2D tex) && tex != null)
            {
                item.raw.texture = tex;
                item.raw.gameObject.SetActive(true);
                if (item.qMark != null) item.qMark.SetActive(false);
            }
        }
    }

    private static bool IsReservedSystemOrUiKey(Key k)
    {
        return k == Key.I || k == Key.M || k == Key.G || k == Key.E || k == Key.R ||
               k == Key.Enter || k == Key.NumpadEnter || k == Key.Tab ||
               k == Key.LeftShift || k == Key.RightShift ||
               k == Key.LeftCtrl || k == Key.RightCtrl ||
               k == Key.LeftAlt || k == Key.RightAlt;
    }

    private void ApplyFishingRebindKey(int slot, Key newKey)
    {
        if (!GameUserSettings.IsAllowedRebindKey(newKey) || IsReservedSystemOrUiKey(newKey))
        {
            ShowModalFeedback(GameLocalization.T(
                "That key is reserved by movement/interaction/UI controls!",
                "ปุ่มนี้สงวนไว้สำหรับควบคุมหลัก โต้ตอบ NPC หรือเมนูระบบ กรุณาเลือกปุ่มอื่น!"), false);
            return;
        }

        for (int i = 0; i < GameUserSettings.KeyActionCount; i++)
        {
            if (GameUserSettings.GetKey((GameKeyAction)i) == newKey)
            {
                ShowModalFeedback(GameLocalization.Tf(
                    "Key [{0}] is already bound to main combat/UI controls!",
                    "ปุ่ม [{0}] ถูกใช้งานอยู่ในระบบต่อสู้/เมนูหลักแล้ว กรุณาเลือกปุ่มอื่น!",
                    FishingController.KeyPrefs.Label(newKey)), false);
                return;
            }
        }

        Key prev = slot switch
        {
            1 => FishingController.KeyPrefs.RodToggleKey,
            2 => FishingController.KeyPrefs.BaitCycleKey,
            _ => FishingController.KeyPrefs.LogbookKey
        };

        if (slot != 1 && FishingController.KeyPrefs.RodToggleKey == newKey)
            FishingController.KeyPrefs.RodToggleKey = prev;
        else if (slot != 2 && FishingController.KeyPrefs.BaitCycleKey == newKey)
            FishingController.KeyPrefs.BaitCycleKey = prev;
        else if (slot != 3 && FishingController.KeyPrefs.LogbookKey == newKey)
            FishingController.KeyPrefs.LogbookKey = prev;

        if (slot == 1) FishingController.KeyPrefs.RodToggleKey = newKey;
        else if (slot == 2) FishingController.KeyPrefs.BaitCycleKey = newKey;
        else if (slot == 3) FishingController.KeyPrefs.LogbookKey = newKey;

        _rebindingSlot = 0;
        GameAudioManager.Play(GameSfxCue.UiClick);
        _forceModalRefresh = true;
    }

    private void ShowPackConfirmModal(int bagIdx, string fishName, FishRarity rarity, int sellGold, int _eatHealHp, float _eatRestoreSta, int _eatAtkBonus, float _eatDur)
    {
        if (_packConfirmGo == null) return;
        _packConfirmSlotIdx = bagIdx;
        FishingCatalog.GetPackedBentoStats(rarity, out int healHp, out float restoreSta, out int atkBonus, out float dur);
        string rarLbl = FishingCatalog.GetRarityLabel(rarity);
        _packConfirmTitle.text = GameLocalization.Tf("Pack {0} Fish into Bento?", "ยืนยันห่อปลาระดับ {0}?", rarLbl);
        string atkStr = atkBonus > 0
            ? GameLocalization.Tf(", +{0} ATK ({1:0}s)", ", +{0} ATK ({1:0}วิ)", atkBonus, dur)
            : "";
        _packConfirmBody.text = GameLocalization.Tf(
            "<b>{0}</b> (Worth {1:N0} G)\nPacks into 1 Bento (+{2} HP, +{3:0} STA{4}).\nPacked meals cannot be turned in for Bounties and sell for less than raw fish.",
            "<b>{0}</b> (มูลค่า {1:N0} G)\nจะถูกแปรรูปเป็นข้าวกล่อง (+{2} HP, +{3:0} STA{4})\nเมื่อห่อแล้วจะส่งใบสั่งลุงไคไม่ได้ และขายได้ราคาน้อยกว่าปลาสด",
            fishName, sellGold, healHp, restoreSta, atkStr);
        _packConfirmOkText.text = GameLocalization.T("Pack Bento", "ยืนยันห่อ");
        _packConfirmCancelText.text = GameLocalization.T("Cancel", "ยกเลิก");
        _packConfirmGo.transform.SetAsLastSibling();
        _packConfirmGo.SetActive(true);
        GameAudioManager.Play(GameSfxCue.UiOpen);
    }

    private void HidePackConfirmModal()
    {
        _packConfirmSlotIdx = -1;
        if (_packConfirmGo != null && _packConfirmGo.activeSelf)
            _packConfirmGo.SetActive(false);
    }

    private void ShowModalFeedback(string msg, bool success)
    {
        GameAudioManager.Play(success ? GameSfxCue.UiClick : GameSfxCue.Warning);
        if (string.IsNullOrEmpty(msg) || _toastGo == null) return;
        _modalToastMsg = msg;
        _modalToastCol = success ? GrimoireTheme.BrassGoldBright : new Color(1f, 0.54f, 0.48f, 1f);
        _modalToastUntil = Time.time + 2.8f;
        _toastText.text = msg;
        _toastText.color = _modalToastCol;
        _toastGo.SetActive(true);
        _toastGo.transform.SetAsLastSibling();
    }

    // ------------------------------------------------------------------ Canvas & Asset-Backed Panels Construction

    private void BuildCanvasAndAllPanels()
    {
        GameObject hudCanvasGo = new GameObject("FishingHudCanvas");
        hudCanvasGo.transform.SetParent(transform, false);
        _hudCanvas = UITheme.ConfigureCanvas(hudCanvasGo, UISortOrder.InventoryModal - 3, addRaycaster: true);

        GameObject canvasGo = new GameObject("FishingUICanvas");
        canvasGo.transform.SetParent(transform, false);
        _canvas = UITheme.ConfigureCanvas(canvasGo, UISortOrder.NpcModal, addRaycaster: true);

        BuildMinigameOverlays(_hudCanvas.transform);
        BuildCatchCard(_hudCanvas.transform);
        BuildFieldJournalBookModal(canvasGo.transform);
        BuildToast(canvasGo.transform);
    }

    private void BuildToast(Transform root)
    {
        _toastGo = MakeGrimoirePanel("FishingToast", root, GrimoireTheme.GetTooltipDarkSprite(), Color.white);
        RectTransform rt = (RectTransform)_toastGo.transform;
        rt.anchorMin = new Vector2(0.5f, 1f);
        rt.anchorMax = new Vector2(0.5f, 1f);
        rt.pivot = new Vector2(0.5f, 1f);
        rt.anchoredPosition = new Vector2(0f, -88f);
        rt.sizeDelta = new Vector2(540f, 48f);

        _toastText = MakeText("Msg", _toastGo.transform, Vector2.zero, new Vector2(506f, 36f), 14, FontStyle.Bold, Color.white, TextAnchor.MiddleCenter);
        ApplyBestFit(_toastText, 10, 14);
        DisableAllRaycastsRecursive(_toastGo);
        _toastGo.SetActive(false);
    }

    private void BuildMinigameOverlays(Transform root)
    {
        // Compact Auto-Fishing Toggle Button (UI เล็กกะทัดรัดไม่รกตา แสดงเฉพาะตอนถือเบ็ดริมน้ำ)
        _autoFishBtn = CreateGrimoireWoodButton("AutoFishToggleBtn", root, new Vector2(168f, 32f), "Auto-Fish: OFF", 11, GrimoireTheme.ParchmentLight, () =>
        {
            FishingController.LocalInstance?.ToggleAutoFishing();
            GameAudioManager.Play(GameSfxCue.UiClick);
        });
        _autoFishBtnBg = _autoFishBtn.GetComponent<Image>();
        _autoFishBtnText = _autoFishBtn.GetComponentInChildren<Text>();
        RectTransform afRt = (RectTransform)_autoFishBtn.transform;
        afRt.anchorMin = new Vector2(0.5f, 0f);
        afRt.anchorMax = new Vector2(0.5f, 0f);
        afRt.pivot = new Vector2(0.5f, 0f);
        afRt.anchoredPosition = new Vector2(0f, 184f);
        _autoFishBtn.gameObject.SetActive(false);

        // Cast Power Bar (Grimoire_WoodPlaque + Zone Badge + Golden Sweet-Spot Band 82%..96%)
        _chargeGo = MakeGrimoirePanel("CastChargeBar", root, GrimoireTheme.GetWoodPlaqueSprite(), Color.white);
        RectTransform cRt = (RectTransform)_chargeGo.transform;
        cRt.anchorMin = new Vector2(0.5f, 0f);
        cRt.anchorMax = new Vector2(0.5f, 0f);
        cRt.pivot = new Vector2(0.5f, 0f);
        cRt.anchoredPosition = new Vector2(0f, 136f);
        cRt.sizeDelta = new Vector2(416f, 40f);

        GameObject cZoneGo = MakeSimpleSprite("ZoneBadge", _chargeGo.transform, GrimoireTheme.GetZoneBadgeSprite(0), Color.white);
        AnchorTopLeft((RectTransform)cZoneGo.transform, 8f, -5f, 30f, 30f);
        _chargeZoneBadgeImg = cZoneGo.GetComponent<Image>();

        GameObject fillWrap = MakePanel("Wrap", _chargeGo.transform, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), new Vector2(16f, 0f), new Vector2(-46f, -10f), Color.clear);
        _chargeFill = MakeFillImage("Fill", fillWrap.transform, new Color(0.24f, 0.78f, 0.90f, 1f));
        // Golden Cast Zone Marker (0.82 .. 0.96)
        MakePanel("GoldZone", fillWrap.transform, new Vector2(0.82f, 0f), new Vector2(0.96f, 1f), new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero, new Color(1f, 0.85f, 0.25f, 0.36f));
        _chargeLabel = MakeText("Label", _chargeGo.transform, new Vector2(14f, 0f), new Vector2(340f, 28f), 12, FontStyle.Bold, Color.white, TextAnchor.MiddleCenter);
        ApplyBestFit(_chargeLabel, 9, 12);
        DisableAllRaycastsRecursive(_chargeGo);
        _chargeGo.SetActive(false);

        // Waiting For Bite (Grimoire_TooltipDark + Zone Badge)
        _waitGo = MakeGrimoirePanel("WaitingBar", root, GrimoireTheme.GetTooltipDarkSprite(), Color.white);
        RectTransform wRt = (RectTransform)_waitGo.transform;
        wRt.anchorMin = new Vector2(0.5f, 0f);
        wRt.anchorMax = new Vector2(0.5f, 0f);
        wRt.pivot = new Vector2(0.5f, 0f);
        wRt.anchoredPosition = new Vector2(0f, 136f);
        wRt.sizeDelta = new Vector2(532f, 44f);
        GameObject wZoneGo = MakeSimpleSprite("WaitZoneBadge", _waitGo.transform, GrimoireTheme.GetZoneBadgeSprite(0), Color.white);
        AnchorTopLeft((RectTransform)wZoneGo.transform, 10f, -7f, 30f, 30f);
        _waitZoneBadgeImg = wZoneGo.GetComponent<Image>();
        _waitText = MakeText("WaitTxt", _waitGo.transform, new Vector2(14f, 0f), new Vector2(456f, 32f), 12, FontStyle.Bold, GrimoireTheme.ParchmentLight, TextAnchor.MiddleCenter);
        ApplyBestFit(_waitText, 9, 12);
        DisableAllRaycastsRecursive(_waitGo);
        _waitGo.SetActive(false);

        // Bite Alert (BannerWideRed แบบ Simple ไม่บิดขอบ + MouseLMB)
        _biteGo = MakePanel("BiteAlert", root, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, 162f), new Vector2(486f, 68f), Color.white);
        Image biteImg = _biteGo.GetComponent<Image>();
        biteImg.sprite = GrimoireTheme.GetBannerWideRedSprite() ?? GrimoireTheme.GetBannerRedSprite();
        biteImg.type = Image.Type.Simple;
        biteImg.preserveAspect = false;
        _biteFill = MakeFillImage("TimerFill", _biteGo.transform, new Color(1f, 0.85f, 0.30f, 0.24f));
        ((RectTransform)_biteFill.transform).offsetMin = new Vector2(54f, 16f);
        ((RectTransform)_biteFill.transform).offsetMax = new Vector2(-54f, -12f);
        Sprite lmbSp = GrimoireTheme.GetMousePromptSprite(rightButton: false);
        if (lmbSp != null)
        {
            GameObject lmbGo = MakeSimpleSprite("MouseLmbIcon", _biteGo.transform, lmbSp, Color.white);
            RectTransform mRt = (RectTransform)lmbGo.transform;
            mRt.anchorMin = new Vector2(0f, 0.5f);
            mRt.anchorMax = new Vector2(0f, 0.5f);
            mRt.pivot = new Vector2(0.5f, 0.5f);
            mRt.anchoredPosition = new Vector2(72f, 5f);
            mRt.sizeDelta = new Vector2(22f, 32f);
        }
        _biteText = MakeText("BiteTxt", _biteGo.transform, new Vector2(14f, 5f), new Vector2(332f, 34f), 15, FontStyle.Bold, GrimoireTheme.BrassGoldBright, TextAnchor.MiddleCenter);
        ApplyBestFit(_biteText, 11, 15);
        UITheme.AddOutline(_biteText.gameObject, new Color(0.14f, 0.03f, 0.02f, 0.92f), 1.1f);
        DisableAllRaycastsRecursive(_biteGo);
        _biteGo.SetActive(false);

        // Reeling Minigame Panel (แบบเดิมที่ดูง่ายสบายตา: TooltipDark + แถบจับปลาเขียวสว่างชัด)
        _reelPanelGo = MakeGrimoirePanel("ReelingPanel", root, GrimoireTheme.GetTooltipDarkSprite(), Color.white);
        _reelPanelRt = (RectTransform)_reelPanelGo.transform;
        _reelPanelRt.anchorMin = new Vector2(0.5f, 0.5f);
        _reelPanelRt.anchorMax = new Vector2(0.5f, 0.5f);
        _reelPanelRt.pivot = new Vector2(0.5f, 0.5f);
        _reelPanelRt.anchoredPosition = ReelPanelBasePos;
        _reelPanelRt.sizeDelta = new Vector2(180f, 404f);

        GameObject headerPlaque = MakeGrimoirePanel("HeaderPlaque", _reelPanelGo.transform, GrimoireTheme.GetWoodPlaqueSprite(), Color.white);
        AnchorTopLeft((RectTransform)headerPlaque.transform, 14f, -10f, 152f, 32f);
        _reelFishTitleText = MakeText("StatusTitle", headerPlaque.transform, Vector2.zero, new Vector2(138f, 24f), 12, FontStyle.Bold, GrimoireTheme.BrassGoldBright, TextAnchor.MiddleCenter);
        ApplyBestFit(_reelFishTitleText, 9, 12);

        _reelCatchHeaderText = MakeText("CatchHead", _reelPanelGo.transform, Vector2.zero, Vector2.zero, 11, FontStyle.Bold, GrimoireTheme.BrassGoldBright, TextAnchor.MiddleCenter);
        AnchorTopLeft(_reelCatchHeaderText.rectTransform, 14f, -46f, 58f, 18f);

        // Catch Column Slot (Grimoire_SlotBronze + Grimoire_FishCatchBarGreen)
        GameObject colTrack = MakeGrimoirePanel("Track", _reelPanelGo.transform, GrimoireTheme.GetSlotBronzeSprite(), Color.white);
        AnchorTopLeft((RectTransform)colTrack.transform, 17f, -68f, 52f, 304f);

        Sprite catchBarSp = GrimoireTheme.GetFishCatchBarGreenSprite() ?? GrimoireTheme.GetSlotGoldSprite();
        GameObject trackerGo = MakeGrimoirePanel("TrackerZone", colTrack.transform, catchBarSp, new Color(0.64f, 1f, 0.72f, 0.96f));
        _trackerRect = (RectTransform)trackerGo.transform;
        _trackerRect.anchorMin = new Vector2(0.5f, 0.5f);
        _trackerRect.anchorMax = new Vector2(0.5f, 0.5f);
        _trackerRect.pivot = new Vector2(0.5f, 0.5f);
        _trackerRect.anchoredPosition = Vector2.zero;
        _trackerRect.sizeDelta = new Vector2(44f, 70f);
        _trackerImg = trackerGo.GetComponent<Image>();

        GameObject fishMarker = MakeGrimoirePanel("FishMarker", colTrack.transform, GrimoireTheme.GetSlotRoundGoldSprite(), Color.white);
        _fishMarkerRect = (RectTransform)fishMarker.transform;
        _fishMarkerRect.anchorMin = new Vector2(0.5f, 0.5f);
        _fishMarkerRect.anchorMax = new Vector2(0.5f, 0.5f);
        _fishMarkerRect.pivot = new Vector2(0.5f, 0.5f);
        _fishMarkerRect.anchoredPosition = Vector2.zero;
        _fishMarkerRect.sizeDelta = new Vector2(30f, 30f);
        GameObject fishIcon = MakeSimpleSprite("FishStar", fishMarker.transform, GrimoireTheme.GetIconLevelStar(), new Color(1f, 0.80f, 0.24f, 1f));
        StretchFull(fishIcon.transform, new Vector2(-10f, -10f));

        // Progress Bar (middle Grimoire_SlotBronze + Vertical Fill)
        GameObject progTrack = MakeGrimoirePanel("ProgTrack", _reelPanelGo.transform, GrimoireTheme.GetSlotBronzeSprite(), Color.white);
        AnchorTopLeft((RectTransform)progTrack.transform, 81f, -68f, 26f, 304f);
        GameObject progInner = MakePanel("Inner", progTrack.transform, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(-10f, -10f), Color.clear);
        _progressFill = MakeVerticalFillImage("ProgFill", progInner.transform, new Color(0.36f, 0.86f, 0.36f, 1f));

        // Tension Bar (right Grimoire_SlotBronze + Vertical Fill)
        _reelTensionHeaderText = MakeText("TenHead", _reelPanelGo.transform, Vector2.zero, Vector2.zero, 10, FontStyle.Bold, new Color(0.98f, 0.82f, 0.58f, 1f), TextAnchor.MiddleCenter);
        AnchorTopLeft(_reelTensionHeaderText.rectTransform, 102f, -46f, 68f, 18f);

        GameObject tenTrack = MakeGrimoirePanel("TenTrack", _reelPanelGo.transform, GrimoireTheme.GetSlotBronzeSprite(), Color.white);
        AnchorTopLeft((RectTransform)tenTrack.transform, 123f, -68f, 26f, 304f);
        GameObject tenInner = MakePanel("Inner", tenTrack.transform, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(-10f, -10f), Color.clear);
        _tensionFill = MakeVerticalFillImage("TenFill", tenInner.transform, new Color(0.28f, 0.80f, 0.94f, 1f));

        // Surge Banner (ริบบิ้นเรียบง่าย อ่านไว ไม่งง)
        _surgeBannerGo = MakePanel("SurgeBanner", _reelPanelGo.transform, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, -66f), new Vector2(406f, 58f), Color.white);
        Image sImg = _surgeBannerGo.GetComponent<Image>();
        sImg.sprite = GrimoireTheme.GetBannerWideRedSprite() ?? GrimoireTheme.GetBannerRedSprite();
        sImg.type = Image.Type.Simple;
        sImg.preserveAspect = false;
        Sprite rmbSp = GrimoireTheme.GetMousePromptSprite(rightButton: true);
        if (rmbSp != null)
        {
            GameObject rmbGo = MakeSimpleSprite("MouseRmbIcon", _surgeBannerGo.transform, rmbSp, Color.white);
            RectTransform rmRt = (RectTransform)rmbGo.transform;
            rmRt.anchorMin = new Vector2(0f, 0.5f);
            rmRt.anchorMax = new Vector2(0f, 0.5f);
            rmRt.pivot = new Vector2(0.5f, 0.5f);
            rmRt.anchoredPosition = new Vector2(64f, 5f);
            rmRt.sizeDelta = new Vector2(20f, 28f);
        }
        _surgeBannerText = MakeText("SurgeTxt", _surgeBannerGo.transform, new Vector2(14f, 5f), new Vector2(276f, 30f), 13, FontStyle.Bold, GrimoireTheme.BrassGoldBright, TextAnchor.MiddleCenter);
        ApplyBestFit(_surgeBannerText, 9, 13);
        UITheme.AddOutline(_surgeBannerText.gameObject, new Color(0.14f, 0.03f, 0.02f, 0.92f), 1.0f);
        _surgeBannerGo.SetActive(false);

        DisableAllRaycastsRecursive(_reelPanelGo);
        _reelPanelGo.SetActive(false);
    }

    private void BuildCatchCard(Transform root)
    {
        // รูป 3: WoodFrame outer backdrop framing ParchmentPage cleanly inside (never overlapping opaque wood over text!)
        _catchCardGo = MakeGrimoirePanel("CatchCard", root, GrimoireTheme.GetWoodFrameSprite(), Color.white);
        RectTransform cRt = (RectTransform)_catchCardGo.transform;
        cRt.anchorMin = new Vector2(0.5f, 0.5f);
        cRt.anchorMax = new Vector2(0.5f, 0.5f);
        cRt.pivot = new Vector2(0.5f, 0.5f);
        cRt.anchoredPosition = new Vector2(0f, -142f);
        cRt.sizeDelta = new Vector2(560f, 232f);

        GameObject innerPage = MakeGrimoirePanel("InnerPage", _catchCardGo.transform, GrimoireTheme.GetParchmentPageSprite(), Color.white);
        StretchFull(innerPage.transform, new Vector2(-18f, -18f));
        _catchInnerPageImg = innerPage.GetComponent<Image>();
        _catchInnerPageImg.raycastTarget = false;

        GameObject rib = MakePanel("RarityRibbon", _catchCardGo.transform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 0.5f), new Vector2(0f, 2f), new Vector2(316f, 56f), Color.white);
        _catchRibbonBg = rib.GetComponent<Image>();
        _catchRibbonBg.sprite = GrimoireTheme.GetBannerWideRedSprite() ?? GrimoireTheme.GetBannerRedSprite();
        _catchRibbonBg.type = Image.Type.Simple;
        _catchRibbonBg.preserveAspect = false;
        _catchRarityText = MakeText("RarTxt", rib.transform, new Vector2(0f, 5f), new Vector2(226f, 28f), 13, FontStyle.Bold, GrimoireTheme.WaxSealText, TextAnchor.MiddleCenter);
        UITheme.AddOutline(_catchRarityText.gameObject, new Color(0.14f, 0.03f, 0.02f, 0.90f), 1.0f);

        GameObject cZoneCoin = MakeSimpleSprite("ZoneCoin", innerPage.transform, GrimoireTheme.GetZoneBadgeSprite(0), Color.white);
        AnchorTopLeft((RectTransform)cZoneCoin.transform, 14f, -12f, 40f, 40f);
        _catchZoneBadgeImg = cZoneCoin.GetComponent<Image>();

        // ริบบิ้นเหรียญเกียรติยศตามระดับ (Rare / Epic / Legendary — วางขอบซ้ายล่างหน้าการ์ด ไม่ทับข้อความ)
        GameObject cMedalGo = MakeSimpleSprite("TierMedal", _catchCardGo.transform, GrimoireTheme.GetMedalSprite(ItemTier.Legendary), Color.white);
        RectTransform cMedRt = (RectTransform)cMedalGo.transform;
        cMedRt.anchorMin = new Vector2(0f, 1f);
        cMedRt.anchorMax = new Vector2(0f, 1f);
        cMedRt.pivot = new Vector2(0.5f, 0.5f);
        cMedRt.anchoredPosition = new Vector2(4f, -12f);
        cMedRt.sizeDelta = new Vector2(30f, 70f);
        _catchMedalImg = cMedalGo.GetComponent<Image>();
        cMedalGo.SetActive(false);

        // ดาวทอง 1-5 ดวงตามความหายากปลาที่ตกได้ (อยู่ใต้ริบบิ้นด้านบน)
        Sprite catchStarSp = GrimoireTheme.GetStarGoldSprite() ?? GrimoireTheme.GetIconLevelStar();
        float starRowX = (542f - (5 * 22f - 2f)) * 0.5f;
        for (int s = 0; s < 5; s++)
        {
            GameObject stGo = MakeSimpleSprite($"CatchStar_{s}", innerPage.transform, catchStarSp, Color.white);
            AnchorTopLeft((RectTransform)stGo.transform, starRowX + s * 22f, -4f, 20f, 20f);
            _catchTierStars[s] = stGo.GetComponent<Image>();
            stGo.SetActive(false);
        }

        _catchNameText = MakeText("Name", innerPage.transform, Vector2.zero, Vector2.zero, 22, FontStyle.Bold, GrimoireTheme.InkPrimary, TextAnchor.MiddleCenter);
        AnchorTopLeft(_catchNameText.rectTransform, 64f, -24f, 414f, 32f);
        ApplyBestFit(_catchNameText, 14, 22);

        Sprite pbSealSp = GrimoireTheme.GetSealPersonalBestSprite();
        if (pbSealSp != null)
        {
            _catchPbSealGo = MakeSimpleSprite("PersonalBestSeal", _catchCardGo.transform, pbSealSp, Color.white);
            RectTransform pbRt = (RectTransform)_catchPbSealGo.transform;
            pbRt.anchorMin = new Vector2(1f, 1f);
            pbRt.anchorMax = new Vector2(1f, 1f);
            pbRt.pivot = new Vector2(0.5f, 0.5f);
            pbRt.anchoredPosition = new Vector2(-10f, -10f);
            pbRt.sizeDelta = new Vector2(64f, 64f);
            Sprite ribBannerSp = GrimoireTheme.GetRibbonCatchBannerSprite();
            if (ribBannerSp != null)
            {
                GameObject subRib = MakeSimpleSprite("SubRibbon", _catchPbSealGo.transform, ribBannerSp, Color.white);
                ((RectTransform)subRib.transform).anchoredPosition = new Vector2(0f, -22f);
                ((RectTransform)subRib.transform).sizeDelta = new Vector2(34f, 36f);
            }
            _catchPbSealGo.SetActive(false);
        }

        AddGoldDivider(innerPage.transform, 71f, -58f, 400f);

        _catchStatsText = MakeText("Stats", innerPage.transform, Vector2.zero, Vector2.zero, 13, FontStyle.Normal, GrimoireTheme.InkPrimary, TextAnchor.MiddleCenter);
        AnchorTopLeft(_catchStatsText.rectTransform, 20f, -68f, 502f, 24f);
        ApplyBestFit(_catchStatsText, 10, 13);

        _catchBadgesText = MakeText("Badges", innerPage.transform, Vector2.zero, Vector2.zero, 12, FontStyle.Bold, GrimoireTheme.InkCrimson, TextAnchor.MiddleCenter);
        AnchorTopLeft(_catchBadgesText.rectTransform, 20f, -94f, 502f, 22f);
        ApplyBestFit(_catchBadgesText, 9, 12);

        _catchDescText = MakeText("Desc", innerPage.transform, Vector2.zero, Vector2.zero, 12, FontStyle.Italic, GrimoireTheme.InkSecondary, TextAnchor.UpperCenter);
        AnchorTopLeft(_catchDescText.rectTransform, 28f, -120f, 486f, 46f);
        ApplyBestFit(_catchDescText, 9, 12);

        GameObject footBtn = MakeGrimoirePanel("ContinuePlaque", innerPage.transform, GrimoireTheme.GetWoodPlaqueSprite(), Color.white);
        AnchorTopLeft((RectTransform)footBtn.transform, 131f, -170f, 280f, 34f);
        _catchContinueText = MakeText("Cont", footBtn.transform, Vector2.zero, new Vector2(260f, 24f), 12, FontStyle.Bold, GrimoireTheme.BrassGoldBright, TextAnchor.MiddleCenter);

        // ปิด raycastTarget บนการ์ดผลจับปลาทั้งหมด เพื่อไม่ให้ IsPointerOverGameObject() ไปขวางการคลิกซ้ายเก็บปลา & ตกต่อ!
        DisableAllRaycastsRecursive(_catchCardGo);
        _catchCardGo.SetActive(false);
    }

    // ------------------------------------------------------------------ Angler Kai Grimoire Modal (รูป 1 + รูป 2 Inside Kai)

    private void BuildFieldJournalBookModal(Transform root)
    {
        _npcModalGo = MakePanel("AnglerGrimoireModal", root, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero, GrimoireTheme.DeskScrim);
        Button scrimClose = _npcModalGo.AddComponent<Button>();
        scrimClose.transition = Selectable.Transition.None;
        scrimClose.onClick.AddListener(CloseNpcModal);

        // Outer Container (1116 x 674)
        GameObject bookOuter = MakePanel("BookOuter", _npcModalGo.transform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(-24f, 4f), new Vector2(1116f, 674f), Color.clear);
        bookOuter.GetComponent<Image>().raycastTarget = false;

        // 1) Left Bookmark Column (Authentic Grimoire WoodPlaque / RibbonRed / BtnWood / SlotRoundGold)
        GameObject headerPlate = MakeGrimoirePanel("TitlePlaque", bookOuter.transform, GrimoireTheme.GetWoodPlaqueSprite(), Color.white);
        AnchorTopLeft((RectTransform)headerPlate.transform, 8f, -18f, 136f, 68f);

        GameObject bookIcon = MakeSimpleSprite("BookIcon", headerPlate.transform, GrimoireTheme.GetIconBook(), Color.white);
        AnchorTopLeft((RectTransform)bookIcon.transform, 6f, -18f, 32f, 32f);
        _sidebarHeaderText = MakeText("JournalTag", headerPlate.transform, Vector2.zero, Vector2.zero, 12, FontStyle.Bold, GrimoireTheme.BrassGoldBright, TextAnchor.MiddleCenter);
        AnchorTopLeft(_sidebarHeaderText.rectTransform, 38f, -8f, 92f, 52f);
        ApplyBestFit(_sidebarHeaderText, 9, 12);

        for (int i = 0; i < 6; i++)
        {
            int idx = i;
            GameObject tabGo = MakeGrimoirePanel($"BookmarkTab_{i}", bookOuter.transform, GrimoireTheme.GetBtnWoodNormal(), Color.white);
            _tabBg[i] = tabGo.GetComponent<Image>();
            _tabRt[i] = (RectTransform)tabGo.transform;
            AnchorTopLeft(_tabRt[i], 4f, -92f - i * 52f, 126f, 46f);

            Button tBtn = tabGo.AddComponent<Button>();
            tBtn.onClick.AddListener(() =>
            {
                _activeTab = (NpcTab)idx;
                _rebindingSlot = 0;
                _resetJournalScrollOnRefresh = true;
                GameAudioManager.Play(GameSfxCue.UiClick);
                _forceModalRefresh = true;
                RefreshModalContents();
            });

            _tabText[i] = MakeText("Lbl", tabGo.transform, Vector2.zero, new Vector2(102f, 36f), 12, FontStyle.Bold, GrimoireTheme.WaxSealText, TextAnchor.MiddleCenter);
            ApplyBestFit(_tabText[i], 8, 12);

            GameObject dotGo = MakeSimpleSprite("AlertBadge", tabGo.transform, GrimoireTheme.GetAlertDotRedSprite(), Color.white);
            RectTransform dRt = (RectTransform)dotGo.transform;
            dRt.anchorMin = new Vector2(1f, 1f);
            dRt.anchorMax = new Vector2(1f, 1f);
            dRt.pivot = new Vector2(0.5f, 0.5f);
            dRt.anchoredPosition = new Vector2(-6f, -6f);
            dRt.sizeDelta = new Vector2(18f, 18f);
            _tabAlertBadge[i] = dotGo.GetComponent<Image>();
            dotGo.SetActive(false);
        }

        // Bottom-Left Gold Medallion Coin (Grimoire_SlotRoundGold + Grimoire_IconCoinGold + Grimoire_WoodPlaque)
        GameObject charmBg = MakeGrimoirePanel("GoldCharm", bookOuter.transform, GrimoireTheme.GetSlotRoundGoldSprite(), Color.white);
        AnchorTopLeft((RectTransform)charmBg.transform, 28f, -424f, 88f, 88f);
        GameObject coinIcon = MakeSimpleSprite("CoinSprite", charmBg.transform, GrimoireTheme.GetIconCoinGold(), Color.white);
        StretchFull(coinIcon.transform, new Vector2(-24f, -24f));

        GameObject goldTag = MakeGrimoirePanel("GoldTag", bookOuter.transform, GrimoireTheme.GetWoodPlaqueSprite(), Color.white);
        AnchorTopLeft((RectTransform)goldTag.transform, 14f, -520f, 118f, 64f);

        _sidebarGoldText = MakeText("Gold", goldTag.transform, Vector2.zero, Vector2.zero, 14, FontStyle.Bold, GrimoireTheme.BrassGoldBright, TextAnchor.MiddleCenter);
        AnchorTopLeft(_sidebarGoldText.rectTransform, 6f, -8f, 106f, 24f);
        ApplyBestFit(_sidebarGoldText, 10, 14);

        _sidebarBagText = MakeText("Bag", goldTag.transform, Vector2.zero, Vector2.zero, 11, FontStyle.Normal, GrimoireTheme.ParchmentLight, TextAnchor.MiddleCenter);
        AnchorTopLeft(_sidebarBagText.rectTransform, 6f, -34f, 106f, 20f);
        ApplyBestFit(_sidebarBagText, 8, 11);

        // 2) Leather Hardcover Book Frame (Grimoire_LeatherCover already contains built-in brass corners)
        GameObject leatherCover = MakeGrimoirePanel("LeatherCover", bookOuter.transform, GrimoireTheme.GetLeatherCoverSprite(), Color.white);
        AnchorTopLeft((RectTransform)leatherCover.transform, 136f, -6f, 970f, 662f);

        // Swallow inner clicks so background scrim doesn't trigger
        Button swallowBtn = leatherCover.AddComponent<Button>();
        swallowBtn.transition = Selectable.Transition.None;

        GameObject clasp = MakeSimpleSprite("LeatherClasp", leatherCover.transform, GrimoireTheme.GetBookClaspSprite(), Color.white);
        RectTransform claspRt = (RectTransform)clasp.transform;
        claspRt.anchorMin = new Vector2(1f, 0.5f);
        claspRt.anchorMax = new Vector2(1f, 0.5f);
        claspRt.pivot = new Vector2(0.5f, 0.5f);
        claspRt.anchoredPosition = new Vector2(6f, 16f);
        claspRt.sizeDelta = new Vector2(40f, 76f);

        // Page Stack + Cream Parchment Spread (shifted slightly up to house Kai Status Footer Bar below)
        GameObject pageStack = MakeGrimoirePanel("PageStack", leatherCover.transform, GrimoireTheme.GetPageStackSprite(), new Color(0.92f, 0.88f, 0.80f, 1f));
        AnchorTopLeft((RectTransform)pageStack.transform, 18f, -14f, 934f, 590f);
        pageStack.GetComponent<Image>().raycastTarget = false;

        GameObject spreadBg = MakeGrimoirePanel("ParchmentSpread", leatherCover.transform, GrimoireTheme.GetParchmentPageSprite(), Color.white);
        AnchorTopLeft((RectTransform)spreadBg.transform, 28f, -22f, 914f, 574f);

        // Journal Spread (Tabs 0..1)
        _journalSpreadGo = MakePanel("JournalSpread", spreadBg.transform, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero, Color.clear);
        _journalSpreadGo.GetComponent<Image>().raycastTarget = false;

        GameObject leftGo = MakePanel("LeftPage", _journalSpreadGo.transform, Vector2.zero, Vector2.zero, new Vector2(0f, 1f), Vector2.zero, Vector2.zero, Color.clear);
        AnchorTopLeft((RectTransform)leftGo.transform, 22f, -16f, 388f, 542f);
        leftGo.GetComponent<Image>().raycastTarget = false;
        VerticalLayoutGroup lvlg = leftGo.AddComponent<VerticalLayoutGroup>();
        lvlg.spacing = 10f;
        lvlg.padding = new RectOffset(0, 0, 0, 8);
        lvlg.childForceExpandHeight = false;
        lvlg.childForceExpandWidth = true;
        _journalLeftRoot = (RectTransform)leftGo.transform;

        BuildJournalRightScroll(_journalSpreadGo.transform);

        // Bait Shop Spread (Tab 2)
        BuildBaitShopSpread(spreadBg.transform);

        // Fishpedia Spread (Tab 3)
        BuildFishpediaSpread(spreadBg.transform);

        // Rod Gachapon Wheel Machine (Tab 4) & VFX Collection Book (Tab 5)
        BuildGachaMachineSpread(spreadBg.transform);
        BuildVfxBookSpread(spreadBg.transform);

        // Center Spine Shadow & Crimson Bookmark Ribbon (Grimoire_BookSpineShadow + Grimoire_RibbonRed)
        GameObject spineCrease = MakeSimpleSprite("SpineCrease", spreadBg.transform, GrimoireTheme.GetBookSpineShadowSprite(), new Color(1f, 1f, 1f, 0.72f));
        RectTransform spRt = (RectTransform)spineCrease.transform;
        spRt.anchorMin = new Vector2(0.5f, 0f);
        spRt.anchorMax = new Vector2(0.5f, 1f);
        spRt.pivot = new Vector2(0.5f, 0.5f);
        spRt.anchoredPosition = Vector2.zero;
        spRt.sizeDelta = new Vector2(44f, 4f);
        spineCrease.GetComponent<Image>().preserveAspect = false;

        GameObject silkRibbon = MakeSimpleSprite("SilkBookmark", spreadBg.transform, GrimoireTheme.GetRibbonRedSprite(), Color.white);
        RectTransform srRt = (RectTransform)silkRibbon.transform;
        srRt.anchorMin = new Vector2(0.5f, 0f);
        srRt.anchorMax = new Vector2(0.5f, 0f);
        srRt.pivot = new Vector2(0.5f, 1f);
        srRt.anchoredPosition = new Vector2(0f, 10f);
        srRt.sizeDelta = new Vector2(26f, 38f);
        srRt.localRotation = Quaternion.Euler(0f, 0f, 90f);

        // Integrated รูป 2 Telemetry Footer Bar at Bottom of Kai's Book (clean smooth WoodPlaque without hotbar dividers)
        GameObject statusBar = MakeGrimoirePanel("KaiStatusFooter", leatherCover.transform, GrimoireTheme.GetWoodPlaqueSprite(), Color.white);
        AnchorTopLeft((RectTransform)statusBar.transform, 24f, -603f, 922f, 44f);
        _kaiStatusFooterText = MakeText("FooterStatus", statusBar.transform, Vector2.zero, new Vector2(886f, 30f), 12, FontStyle.Bold, GrimoireTheme.ParchmentLight, TextAnchor.MiddleCenter);
        ApplyBestFit(_kaiStatusFooterText, 9, 12);

        // Top-Right Close Button (Grimoire_BtnCloseGold / Red)
        Button closeBtn = MakeButton("CloseBtn", leatherCover.transform, Vector2.zero, new Vector2(42f, 42f), Color.white, "", 14, out _, CloseNpcModal);
        GrimoireTheme.ApplyCloseIconButton(closeBtn, closeBtn.GetComponent<Image>());
        RectTransform cRt = (RectTransform)closeBtn.transform;
        cRt.anchorMin = new Vector2(1f, 1f);
        cRt.anchorMax = new Vector2(1f, 1f);
        cRt.pivot = new Vector2(0.5f, 0.5f);
        cRt.anchoredPosition = new Vector2(-12f, -12f);

        // Pack Rare+ Fish Confirmation Overlay
        _packConfirmGo = MakePanel("PackConfirmOverlay", _npcModalGo.transform, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero, new Color(0f, 0f, 0f, 0.56f));
        Button packScrimBtn = _packConfirmGo.AddComponent<Button>();
        packScrimBtn.transition = Selectable.Transition.None;
        packScrimBtn.onClick.AddListener(HidePackConfirmModal);

        GameObject pcBox = MakeGrimoirePanel("ConfirmBox", _packConfirmGo.transform, GrimoireTheme.GetWoodFrameSprite(), Color.white);
        RectTransform pcRt = (RectTransform)pcBox.transform;
        pcRt.anchorMin = new Vector2(0.5f, 0.5f);
        pcRt.anchorMax = new Vector2(0.5f, 0.5f);
        pcRt.pivot = new Vector2(0.5f, 0.5f);
        pcRt.anchoredPosition = Vector2.zero;
        pcRt.sizeDelta = new Vector2(440f, 224f);
        Button pcSwallow = pcBox.AddComponent<Button>();
        pcSwallow.transition = Selectable.Transition.None;

        GameObject pcPage = MakeGrimoirePanel("Inner", pcBox.transform, GrimoireTheme.GetParchmentPageSprite(), Color.white);
        StretchFull(pcPage.transform, new Vector2(-18f, -18f));
        pcPage.GetComponent<Image>().raycastTarget = false;

        _packConfirmTitle = MakeText("Title", pcPage.transform, Vector2.zero, Vector2.zero, 15, FontStyle.Bold, GrimoireTheme.InkCrimson, TextAnchor.MiddleCenter);
        AnchorTopLeft(_packConfirmTitle.rectTransform, 14f, -12f, 394f, 30f);
        ApplyBestFit(_packConfirmTitle, 11, 15);

        AddGoldDivider(pcPage.transform, 24f, -44f, 374f);

        _packConfirmBody = MakeText("Body", pcPage.transform, Vector2.zero, Vector2.zero, 12, FontStyle.Normal, GrimoireTheme.InkPrimary, TextAnchor.MiddleCenter);
        AnchorTopLeft(_packConfirmBody.rectTransform, 16f, -54f, 390f, 92f);
        ApplyBestFit(_packConfirmBody, 9, 12);

        Button confirmBtn = CreateGrimoireWoodButton("Confirm", pcPage.transform, new Vector2(154f, 38f), "Pack", 12, GrimoireTheme.BrassGoldBright, () =>
        {
            int targetIdx = _packConfirmSlotIdx;
            HidePackConfirmModal();
            if (targetIdx >= 0)
            {
                bool ok = FishingInventoryState.TryPackFishAsFood(targetIdx, out string msg);
                ShowModalFeedback(msg, ok);
                _forceModalRefresh = true;
            }
        });
        _packConfirmOkText = confirmBtn.GetComponentInChildren<Text>();
        AnchorTopLeft((RectTransform)confirmBtn.transform, 42f, -154f, 154f, 38f);

        Button cancelBtn = CreateGrimoireWoodButton("Cancel", pcPage.transform, new Vector2(154f, 38f), "Cancel", 12, GrimoireTheme.WaxSealText, HidePackConfirmModal);
        _packConfirmCancelText = cancelBtn.GetComponentInChildren<Text>();
        AnchorTopLeft((RectTransform)cancelBtn.transform, 226f, -154f, 154f, 38f);

        _packConfirmGo.SetActive(false);

        // Overlays inside Kai Modal: Sequential Gacha Reward Popup (รูป 2) + 50-Item Prize Pool Viewer
        BuildGachaResultModal(_npcModalGo.transform);
        BuildGachaPoolModal(_npcModalGo.transform);

        _npcModalGo.SetActive(false);
    }

    private void BuildJournalRightScroll(Transform parent)
    {
        GameObject view = MakePanel("RightScroll", parent, Vector2.zero, Vector2.zero, new Vector2(0f, 1f), Vector2.zero, Vector2.zero, Color.clear);
        AnchorTopLeft((RectTransform)view.transform, 480f, -16f, 396f, 542f);
        view.AddComponent<RectMask2D>();

        ScrollRect sr = view.AddComponent<ScrollRect>();
        sr.horizontal = false;
        sr.vertical = true;
        sr.scrollSensitivity = 32f;

        GameObject content = new GameObject("Content", typeof(RectTransform), typeof(VerticalLayoutGroup), typeof(ContentSizeFitter));
        content.transform.SetParent(view.transform, false);
        RectTransform cRt = (RectTransform)content.transform;
        cRt.anchorMin = new Vector2(0f, 1f);
        cRt.anchorMax = new Vector2(1f, 1f);
        cRt.pivot = new Vector2(0.5f, 1f);
        cRt.anchoredPosition = Vector2.zero;
        cRt.sizeDelta = new Vector2(-16f, 0f);

        VerticalLayoutGroup vlg = content.GetComponent<VerticalLayoutGroup>();
        vlg.spacing = 8f;
        vlg.padding = new RectOffset(0, 4, 0, 12);
        vlg.childForceExpandHeight = false;
        vlg.childForceExpandWidth = true;

        ContentSizeFitter csf = content.GetComponent<ContentSizeFitter>();
        csf.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

        // Scrollbar framed with Grimoire assets
        GameObject sbGo = MakeGrimoirePanel("Scrollbar", parent, GrimoireTheme.GetParchmentInsetSprite(), new Color(0.84f, 0.78f, 0.68f, 0.9f));
        AnchorTopLeft((RectTransform)sbGo.transform, 880f, -20f, 12f, 534f);

        GameObject slideArea = new GameObject("SlidingArea", typeof(RectTransform));
        slideArea.transform.SetParent(sbGo.transform, false);
        RectTransform saRt = (RectTransform)slideArea.transform;
        saRt.anchorMin = Vector2.zero;
        saRt.anchorMax = Vector2.one;
        saRt.sizeDelta = new Vector2(-2f, -4f);

        GameObject handleGo = MakeGrimoirePanel("Handle", slideArea.transform, GrimoireTheme.GetWoodPlaqueSprite(), Color.white);
        StretchFull(handleGo.transform);

        Scrollbar sb = sbGo.AddComponent<Scrollbar>();
        sb.direction = Scrollbar.Direction.BottomToTop;
        sb.handleRect = (RectTransform)handleGo.transform;
        sb.targetGraphic = handleGo.GetComponent<Image>();

        sr.content = cRt;
        sr.verticalScrollbar = sb;
        sr.verticalScrollbarVisibility = ScrollRect.ScrollbarVisibility.AutoHide;

        _journalRightScroll = sr;
        _journalRightContent = cRt;
    }

    private void BuildBaitShopSpread(Transform spreadParent)
    {
        _baitShopSpreadGo = MakePanel("BaitShopSpread", spreadParent, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero, Color.clear);
        _baitShopSpreadGo.GetComponent<Image>().raycastTarget = false;

        // ---- LEFT PAGE: Grimoire_QuestScroll Showcase ----
        GameObject leftPage = MakePanel("BaitLeftScrollArea", _baitShopSpreadGo.transform, Vector2.zero, Vector2.zero, new Vector2(0f, 1f), Vector2.zero, Vector2.zero, Color.clear);
        AnchorTopLeft((RectTransform)leftPage.transform, 24f, -14f, 396f, 546f);
        leftPage.GetComponent<Image>().raycastTarget = false;

        GameObject scrollSheet = MakeGrimoirePanel("QuestScroll", leftPage.transform, GrimoireTheme.GetQuestScrollSprite(), Color.white);
        AnchorTopLeft((RectTransform)scrollSheet.transform, 8f, -4f, 380f, 536f);

        _baitScrollTitle = MakeText("BaitTitle", scrollSheet.transform, Vector2.zero, Vector2.zero, 18, FontStyle.Bold, GrimoireTheme.InkPrimary, TextAnchor.MiddleCenter);
        AnchorTopLeft(_baitScrollTitle.rectTransform, 32f, -38f, 316f, 32f);
        ApplyBestFit(_baitScrollTitle, 11, 18);

        // Medallion with Circular Masked Bait Artwork (เอากรอบเหลี่ยมออก ให้รูปเหยื่ออยู่ในวงกลมเนียนๆ)
        GameObject medBg = MakePanel("Medallion", scrollSheet.transform, Vector2.zero, Vector2.zero, new Vector2(0f, 1f), Vector2.zero, Vector2.zero, Color.clear);
        medBg.GetComponent<Image>().raycastTarget = false;
        AnchorTopLeft((RectTransform)medBg.transform, 124f, -76f, 132f, 132f);

        GameObject circleMaskGo = MakeSimpleSprite("BaitCircleMask", medBg.transform, GrimoireTheme.GetCircleMaskSprite(), new Color(0.11f, 0.09f, 0.07f, 1f));
        StretchFull(circleMaskGo.transform, new Vector2(-20f, -20f));
        Mask circleMask = circleMaskGo.AddComponent<Mask>();
        circleMask.showMaskGraphic = true;

        GameObject baitArtGo = MakeSimpleSprite("BaitArt", circleMaskGo.transform, GrimoireTheme.GetBaitIconSprite("worm"), Color.white);
        StretchFull(baitArtGo.transform, new Vector2(20f, 20f));
        _baitScrollIconImg = baitArtGo.GetComponent<Image>();
        _baitScrollIconFallbackQ = MakeText("QMark", circleMaskGo.transform, Vector2.zero, new Vector2(68f, 68f), 42, FontStyle.Bold, GrimoireTheme.BrassGoldBright, TextAnchor.MiddleCenter);
        _baitScrollIconFallbackQ.text = "?";
        _baitScrollIconFallbackQ.gameObject.SetActive(false);

        GameObject ring = MakeSimpleSprite("Ring", medBg.transform, GrimoireTheme.GetAvatarRingSprite(), Color.white);
        StretchFull(ring.transform, new Vector2(4f, 4f));

        GameObject qtyBadge = MakeSimpleSprite("QtyWax", medBg.transform, GrimoireTheme.GetWaxSealSprite(), new Color(0.45f, 0.52f, 0.94f, 1f));
        RectTransform qRt = (RectTransform)qtyBadge.transform;
        qRt.anchorMin = new Vector2(1f, 1f);
        qRt.anchorMax = new Vector2(1f, 1f);
        qRt.pivot = new Vector2(0.5f, 0.5f);
        qRt.anchoredPosition = new Vector2(-10f, -10f);
        qRt.sizeDelta = new Vector2(44f, 44f);
        _baitScrollOwnedQty = MakeText("Qty", qtyBadge.transform, Vector2.zero, new Vector2(36f, 30f), 15, FontStyle.Bold, Color.white, TextAnchor.MiddleCenter);
        ApplyBestFit(_baitScrollOwnedQty, 10, 15);

        // 5 Grimoire_IconLevelStar Rating Row
        float starsStartX = 190f - (5 * 30f - 4f) * 0.5f;
        Sprite starSp = GrimoireTheme.GetIconLevelStar();
        for (int s = 0; s < 5; s++)
        {
            GameObject stGo = MakeSimpleSprite($"Star_{s}", scrollSheet.transform, starSp, Color.white);
            _baitScrollStars[s] = stGo.GetComponent<Image>();
            AnchorTopLeft((RectTransform)stGo.transform, starsStartX + s * 30f, -214f, 26f, 26f);
        }

        // 3 Clean Recessed Gauge Bars
        CreateBaitStatBar(scrollSheet.transform, -252f, out _baitStatSpeedLbl, out _baitStatSpeedFill);
        CreateBaitStatBar(scrollSheet.transform, -284f, out _baitStatLuckLbl, out _baitStatLuckFill);
        CreateBaitStatBar(scrollSheet.transform, -316f, out _baitStatNightLbl, out _baitStatNightFill);

        _baitScrollDesc = MakeText("Desc", scrollSheet.transform, Vector2.zero, Vector2.zero, 12, FontStyle.Bold, GrimoireTheme.InkPrimary, TextAnchor.MiddleCenter);
        AnchorTopLeft(_baitScrollDesc.rectTransform, 32f, -352f, 316f, 70f);
        ApplyBestFit(_baitScrollDesc, 10, 13);

        _baitScrollEquipBtn = CreateGrimoireWoodButton("EquipBait", scrollSheet.transform, new Vector2(214f, 38f), "...", 13, GrimoireTheme.BrassGoldBright, () =>
        {
            FishingBaitSpec cur = FishingCatalog.Baits[Mathf.Clamp(_selectedBaitShopIdx, 0, FishingCatalog.Baits.Length - 1)];
            FishingInventoryState.SelectBait(cur.baitId);
            ShowModalFeedback(
                GameLocalization.Tf("Equipped {0}!", "ใส่ {0} แล้ว!", GameLocalization.T(cur.nameEn, cur.nameTh)),
                true);
            _forceModalRefresh = true;
        });
        _baitScrollEquipBtnText = _baitScrollEquipBtn.GetComponentInChildren<Text>();
        AnchorTopLeft((RectTransform)_baitScrollEquipBtn.transform, 83f, -434f, 214f, 38f);

        // ---- RIGHT PAGE: Dark Leather/Wood Bait Shop Board + High-Contrast Keybind Footer ----
        GameObject rightPage = MakePanel("BaitRightArea", _baitShopSpreadGo.transform, Vector2.zero, Vector2.zero, new Vector2(0f, 1f), Vector2.zero, Vector2.zero, Color.clear);
        AnchorTopLeft((RectTransform)rightPage.transform, 478f, -14f, 412f, 546f);
        rightPage.GetComponent<Image>().raycastTarget = false;

        GameObject shopBoard = MakeGrimoirePanel("ShopBoard", rightPage.transform, GrimoireTheme.GetWoodCardDarkSprite(), Color.white);
        AnchorTopLeft((RectTransform)shopBoard.transform, 2f, -4f, 408f, 382f);

        _baitRackHeader = MakeText("RackHead", shopBoard.transform, Vector2.zero, Vector2.zero, 13, FontStyle.Bold, GrimoireTheme.BrassGoldBright, TextAnchor.MiddleCenter);
        AnchorTopLeft(_baitRackHeader.rectTransform, 14f, -12f, 380f, 24f);
        ApplyBestFit(_baitRackHeader, 10, 13);

        AddGoldDivider(shopBoard.transform, 14f, -38f, 380f);

        Sprite coinSp = GrimoireTheme.GetIconCoinGold();
        for (int i = 0; i < 3; i++)
        {
            int idx = i;
            float bx = 18f + i * 130f;

            GameObject bGo = MakeGrimoirePanel($"ShopSlot_{i}", shopBoard.transform, GrimoireTheme.GetSlotBronzeSprite(), Color.white);
            _baitRackBannerBg[i] = bGo.GetComponent<Image>();
            AnchorTopLeft((RectTransform)bGo.transform, bx, -48f, 114f, 138f);

            Button bBtn = bGo.AddComponent<Button>();
            bBtn.onClick.AddListener(() =>
            {
                _selectedBaitShopIdx = idx;
                GameAudioManager.Play(GameSfxCue.UiClick);
                RefreshBaitShopSpread();
            });

            // Crisp Bait Square Icon (Worm / Glowfly / Kraken) inside each slot
            GameObject artBox = MakePanel("BaitArtBox", bGo.transform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(21f, -11f), new Vector2(72f, 72f), Color.clear);
            artBox.GetComponent<Image>().raycastTarget = false;
            GameObject rackArtGo = MakeSimpleSprite("BaitArt", artBox.transform, GrimoireTheme.GetBaitIconSprite("worm"), Color.white);
            StretchFull(rackArtGo.transform, Vector2.zero);
            _baitRackIconImg[i] = rackArtGo.GetComponent<Image>();
            _baitRackIconFallbackQ[i] = MakeText("QMark", artBox.transform, Vector2.zero, new Vector2(48f, 48f), 30, FontStyle.Bold, GrimoireTheme.BrassGoldBright, TextAnchor.MiddleCenter);
            _baitRackIconFallbackQ[i].text = "?";
            _baitRackIconFallbackQ[i].gameObject.SetActive(false);

            _baitRackTitle[i] = MakeText("Title", bGo.transform, Vector2.zero, Vector2.zero, 12, FontStyle.Bold, Color.white, TextAnchor.MiddleCenter);
            AnchorTopLeft(_baitRackTitle[i].rectTransform, 8f, -84f, 98f, 22f);
            ApplyBestFit(_baitRackTitle[i], 7, 12);

            _baitRackEquippedTag[i] = MakeText("EqTag", bGo.transform, Vector2.zero, Vector2.zero, 11, FontStyle.Bold, Color.white, TextAnchor.MiddleCenter);
            AnchorTopLeft(_baitRackEquippedTag[i].rectTransform, 8f, -108f, 98f, 20f);
            ApplyBestFit(_baitRackEquippedTag[i], 8, 11);

            GameObject coin = MakeSimpleSprite($"Coin_{i}", shopBoard.transform, coinSp, Color.white);
            AnchorTopLeft((RectTransform)coin.transform, bx + 20f, -196f, 22f, 22f);

            _baitRackPrice[i] = MakeText($"Price_{i}", shopBoard.transform, Vector2.zero, Vector2.zero, 15, FontStyle.Bold, GrimoireTheme.BrassGoldBright, TextAnchor.MiddleLeft);
            AnchorTopLeft(_baitRackPrice[i].rectTransform, bx + 46f, -193f, 64f, 28f);
        }

        // Giant Crisp Wood+Gold BUY Button (zero ribbon clipping!)
        GameObject buyFrame = MakeGrimoirePanel("BuyGoldFrame", shopBoard.transform, GrimoireTheme.GetSlotGoldSprite(), GrimoireTheme.BrassGoldBright);
        AnchorTopLeft((RectTransform)buyFrame.transform, 78f, -240f, 252f, 54f);
        buyFrame.GetComponent<Image>().raycastTarget = false;

        _baitRackBuyBtn = CreateGrimoireWoodButton("BuySelectedBait", buyFrame.transform, new Vector2(242f, 44f), "BUY", 16, GrimoireTheme.BrassGoldBright, () =>
        {
            FishingBaitSpec b = FishingCatalog.Baits[Mathf.Clamp(_selectedBaitShopIdx, 0, FishingCatalog.Baits.Length - 1)];
            bool ok = FishingInventoryState.TryBuyBaitPack(b.baitId, out string msg);
            ShowModalFeedback(msg, ok);
            _forceModalRefresh = true;
        });
        _baitRackBuyBtnText = _baitRackBuyBtn.GetComponentInChildren<Text>();
        AnchorTopLeft((RectTransform)_baitRackBuyBtn.transform, 5f, -5f, 242f, 44f);

        _baitRackWalletText = MakeText("Wallet", shopBoard.transform, Vector2.zero, Vector2.zero, 12, FontStyle.Normal, GrimoireTheme.ParchmentLight, TextAnchor.MiddleCenter);
        AnchorTopLeft(_baitRackWalletText.rectTransform, 26f, -298f, 356f, 22f);
        ApplyBestFit(_baitRackWalletText, 9, 12);

        _baitRackTapHint = MakeText("RackTapHint", shopBoard.transform, Vector2.zero, Vector2.zero, 11, FontStyle.Italic, GrimoireTheme.ParchmentMid, TextAnchor.MiddleCenter);
        AnchorTopLeft(_baitRackTapHint.rectTransform, 26f, -322f, 356f, 22f);
        ApplyBestFit(_baitRackTapHint, 8, 11);

        // Bottom Keybinds Card (High-contrast ParchmentInset alone without opaque WoodTrim)
        GameObject keyCard = MakeGrimoirePanel("KeybindFooter", rightPage.transform, GrimoireTheme.GetParchmentInsetSprite(), new Color(0.96f, 0.92f, 0.84f, 0.96f));
        AnchorTopLeft((RectTransform)keyCard.transform, 2f, -394f, 408f, 146f);

        _baitKeyHeaderText = MakeText("KeyHead", keyCard.transform, Vector2.zero, Vector2.zero, 13, FontStyle.Bold, GrimoireTheme.InkCrimson, TextAnchor.MiddleLeft);
        AnchorTopLeft(_baitKeyHeaderText.rectTransform, 16f, -10f, 230f, 24f);

        Button resetKeysBtn = CreateGrimoireWoodButton("ResetKeys", keyCard.transform, new Vector2(124f, 26f), "...", 10, GrimoireTheme.WaxSealText, () =>
        {
            _rebindingSlot = 0;
            FishingController.KeyPrefs.ResetDefaults();
            GameAudioManager.Play(GameSfxCue.UiClick);
            _forceModalRefresh = true;
        });
        _baitKeyResetText = resetKeysBtn.GetComponentInChildren<Text>();
        AnchorTopLeft((RectTransform)resetKeysBtn.transform, 268f, -10f, 124f, 26f);

        for (int k = 0; k < 3; k++)
        {
            int slotIdx = k + 1;
            float kx = 12f + k * 130f;
            _baitKeyRowLabel[k] = MakeText($"KLbl_{k}", keyCard.transform, Vector2.zero, Vector2.zero, 11, FontStyle.Bold, GrimoireTheme.InkPrimary, TextAnchor.MiddleCenter);
            AnchorTopLeft(_baitKeyRowLabel[k].rectTransform, kx, -40f, 124f, 20f);
            ApplyBestFit(_baitKeyRowLabel[k], 8, 11);

            Button kbBtn = CreateGrimoireWoodButton($"KeyBind_{k}", keyCard.transform, new Vector2(124f, 34f), "...", 12, GrimoireTheme.WaxSealText, () =>
            {
                _rebindingSlot = _rebindingSlot == slotIdx ? 0 : slotIdx;
                GameAudioManager.Play(GameSfxCue.UiClick);
                _forceModalRefresh = true;
            });
            _baitKeyBtnText[k] = kbBtn.GetComponentInChildren<Text>();
            AnchorTopLeft((RectTransform)kbBtn.transform, kx, -62f, 124f, 34f);
        }

        _baitKeyTipText = MakeText("Tip", keyCard.transform, Vector2.zero, Vector2.zero, 11, FontStyle.Bold, GrimoireTheme.InkPrimary, TextAnchor.MiddleCenter);
        AnchorTopLeft(_baitKeyTipText.rectTransform, 14f, -106f, 380f, 26f);
        ApplyBestFit(_baitKeyTipText, 8, 11);

        _baitShopSpreadGo.SetActive(false);
    }

    private void CreateBaitStatBar(Transform parent, float yPos, out Text labelOut, out Image fillOut)
    {
        labelOut = MakeText("StatLbl", parent, Vector2.zero, Vector2.zero, 12, FontStyle.Bold, GrimoireTheme.InkPrimary, TextAnchor.MiddleLeft);
        AnchorTopLeft(labelOut.rectTransform, 32f, yPos, 118f, 22f);
        ApplyBestFit(labelOut, 9, 12);

        fillOut = CreateCleanGaugeBar("StatTrack", parent, 152f, yPos - 2f, 196f, 16f, new Color(0.36f, 0.84f, 0.24f, 1f));
    }

    private void BuildFishpediaSpread(Transform spreadParent)
    {
        _fishpediaSpreadGo = MakePanel("FishpediaSpread", spreadParent, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero, Color.clear);
        _fishpediaSpreadGo.GetComponent<Image>().raycastTarget = false;

        // ---- LEFT PAGE ----
        GameObject leftPage = MakePanel("PediaLeft", _fishpediaSpreadGo.transform, Vector2.zero, Vector2.zero, new Vector2(0f, 1f), Vector2.zero, Vector2.zero, Color.clear);
        AnchorTopLeft((RectTransform)leftPage.transform, 24f, -14f, 396f, 546f);
        leftPage.GetComponent<Image>().raycastTarget = false;

        GameObject banner = MakePanel("SpeciesRibbon", leftPage.transform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(8f, -1f), new Vector2(380f, 54f), Color.white);
        _pediaBannerBg = banner.GetComponent<Image>();
        _pediaBannerBg.sprite = GrimoireTheme.GetBannerWideRedSprite() ?? GrimoireTheme.GetBannerRedSprite();
        _pediaBannerBg.type = Image.Type.Simple;
        _pediaBannerBg.preserveAspect = false;
        _pediaBannerBg.raycastTarget = false;
        _pediaBannerTitle = MakeText("Title", banner.transform, new Vector2(0f, 5f), new Vector2(262f, 30f), 14, FontStyle.Bold, GrimoireTheme.WaxSealText, TextAnchor.MiddleCenter);
        ApplyBestFit(_pediaBannerTitle, 10, 14);
        UITheme.AddOutline(_pediaBannerTitle.gameObject, new Color(0.14f, 0.03f, 0.02f, 0.90f), 1.0f);

        // Showcase Box: High-contrast ParchmentInset (zero opaque WoodFrame blocking fish view)
        GameObject showcaseBox = MakeGrimoirePanel("ShowcaseBox", leftPage.transform, GrimoireTheme.GetParchmentInsetSprite(), new Color(0.95f, 0.90f, 0.81f, 0.96f));
        AnchorTopLeft((RectTransform)showcaseBox.transform, 8f, -54f, 380f, 186f);

        GameObject liveGo = new GameObject("LiveFish3D", typeof(RectTransform), typeof(CanvasRenderer), typeof(RawImage));
        liveGo.transform.SetParent(showcaseBox.transform, false);
        RectTransform lRt = (RectTransform)liveGo.transform;
        lRt.anchorMin = new Vector2(0.5f, 0.5f);
        lRt.anchorMax = new Vector2(0.5f, 0.5f);
        lRt.sizeDelta = new Vector2(304f, 158f);
        lRt.anchoredPosition = new Vector2(0f, 10f);
        _pediaLiveView = liveGo.GetComponent<RawImage>();
        _pediaLiveView.raycastTarget = false;

        // เหรียญโซนน้ำมุมบนซ้ายของ ShowcaseBox (ไม่ทับข้อความใน ZonePill)
        GameObject zBadgeGo = MakeSimpleSprite("ZoneIcon", showcaseBox.transform, GrimoireTheme.GetZoneBadgeSprite(0), Color.white);
        AnchorTopLeft((RectTransform)zBadgeGo.transform, 10f, -8f, 36f, 36f);
        _pediaZoneBadgeImg = zBadgeGo.GetComponent<Image>();

        GameObject rarPill = MakeGrimoirePanel("RarityPill", showcaseBox.transform, GrimoireTheme.GetWoodPlaqueSprite(), Color.white);
        _pediaRarityPillBg = rarPill.GetComponent<Image>();
        AnchorTopLeft((RectTransform)rarPill.transform, 12f, -150f, 134f, 26f);
        _pediaRarityPillText = MakeText("Rar", rarPill.transform, Vector2.zero, new Vector2(120f, 20f), 11, FontStyle.Bold, GrimoireTheme.WaxSealText, TextAnchor.MiddleCenter);
        ApplyBestFit(_pediaRarityPillText, 8, 11);

        GameObject zonePill = MakeGrimoirePanel("ZonePill", showcaseBox.transform, GrimoireTheme.GetWoodPlaqueSprite(), Color.white);
        AnchorTopLeft((RectTransform)zonePill.transform, 204f, -150f, 164f, 26f);
        _pediaZoneBadgeText = MakeText("Zone", zonePill.transform, Vector2.zero, new Vector2(150f, 20f), 10, FontStyle.Bold, GrimoireTheme.WaxSealText, TextAnchor.MiddleCenter);
        ApplyBestFit(_pediaZoneBadgeText, 8, 10);

        // Habitat Pin using Grimoire_PinQuest
        GameObject pinImgGo = MakeSimpleSprite("LocationPin", leftPage.transform, GrimoireTheme.GetPinQuest(), Color.white);
        AnchorTopLeft((RectTransform)pinImgGo.transform, 10f, -248f, 24f, 24f);

        _pediaHabitatText = MakeText("Habitat", leftPage.transform, Vector2.zero, Vector2.zero, 13, FontStyle.Bold, GrimoireTheme.InkPrimary, TextAnchor.MiddleLeft);
        AnchorTopLeft(_pediaHabitatText.rectTransform, 38f, -247f, 346f, 26f);
        ApplyBestFit(_pediaHabitatText, 10, 13);

        _pediaCountText = MakeText("TotalCount", leftPage.transform, Vector2.zero, Vector2.zero, 13, FontStyle.Normal, GrimoireTheme.InkPrimary, TextAnchor.MiddleLeft);
        AnchorTopLeft(_pediaCountText.rectTransform, 12f, -278f, 326f, 24f);

        Sprite pediaSealSp = GrimoireTheme.GetSealPersonalBestSprite();
        if (pediaSealSp != null)
        {
            _pediaRecordSealGo = MakeSimpleSprite("RecordSeal", leftPage.transform, pediaSealSp, Color.white);
            AnchorTopLeft((RectTransform)_pediaRecordSealGo.transform, 338f, -270f, 44f, 44f);
            _pediaRecordSealGo.SetActive(false);
        }

        _pediaBiggestDividerText = MakeText("BiggestHead", leftPage.transform, Vector2.zero, Vector2.zero, 14, FontStyle.Bold, GrimoireTheme.InkCrimson, TextAnchor.MiddleCenter);
        AnchorTopLeft(_pediaBiggestDividerText.rectTransform, 8f, -306f, 380f, 24f);
        AddGoldDivider(leftPage.transform, 24f, -331f, 348f);

        _pediaBiggestStatsText = MakeText("BiggestBody", leftPage.transform, Vector2.zero, Vector2.zero, 12, FontStyle.Normal, GrimoireTheme.InkPrimary, TextAnchor.UpperLeft);
        AnchorTopLeft(_pediaBiggestStatsText.rectTransform, 14f, -340f, 368f, 44f);
        ApplyBestFit(_pediaBiggestStatsText, 9, 12);

        _pediaDescText = MakeText("SpeciesLore", leftPage.transform, Vector2.zero, Vector2.zero, 12, FontStyle.Italic, GrimoireTheme.InkSecondary, TextAnchor.UpperLeft);
        AnchorTopLeft(_pediaDescText.rectTransform, 14f, -388f, 368f, 68f);
        ApplyBestFit(_pediaDescText, 9, 12);

        // Milestone Strip (Clean high-contrast ParchmentInset + SlotBronze progress bar)
        GameObject msCard = MakeGrimoirePanel("MilestoneCard", leftPage.transform, GrimoireTheme.GetParchmentInsetSprite(), new Color(0.96f, 0.92f, 0.84f, 0.96f));
        AnchorTopLeft((RectTransform)msCard.transform, 8f, -464f, 380f, 74f);

        _pediaMilestoneTitleText = MakeText("MsTitle", msCard.transform, Vector2.zero, Vector2.zero, 12, FontStyle.Bold, GrimoireTheme.InkPrimary, TextAnchor.MiddleLeft);
        AnchorTopLeft(_pediaMilestoneTitleText.rectTransform, 12f, -8f, 252f, 24f);
        ApplyBestFit(_pediaMilestoneTitleText, 9, 12);

        _pediaMilestoneBarFill = CreateCleanGaugeBar("MsTrack", msCard.transform, 12f, -38f, 250f, 16f, new Color(0.38f, 0.78f, 0.34f, 1f));

        _pediaMilestoneBtn = CreateGrimoireWoodButton("ClaimMs", msCard.transform, new Vector2(98f, 40f), "...", 11, GrimoireTheme.WaxSealText, () =>
        {
            int idx = FishingInventoryState.GetNextClaimableMilestoneIndex();
            if (idx >= 0)
            {
                bool ok = FishingInventoryState.TryClaimFishpediaMilestone(idx, out string msg);
                ShowModalFeedback(msg, ok);
                _forceModalRefresh = true;
            }
        });
        _pediaMilestoneBtnText = _pediaMilestoneBtn.GetComponentInChildren<Text>();
        AnchorTopLeft((RectTransform)_pediaMilestoneBtn.transform, 272f, -17f, 98f, 40f);

        // ---- RIGHT PAGE: Counter + Wood Sort Button + 4x5 Grimoire Slot Grid ----
        GameObject rightPage = MakePanel("PediaRight", _fishpediaSpreadGo.transform, Vector2.zero, Vector2.zero, new Vector2(0f, 1f), Vector2.zero, Vector2.zero, Color.clear);
        AnchorTopLeft((RectTransform)rightPage.transform, 480f, -14f, 412f, 546f);
        rightPage.GetComponent<Image>().raycastTarget = false;

        _pediaCounterText = MakeText("Counter", rightPage.transform, Vector2.zero, Vector2.zero, 24, FontStyle.Bold, GrimoireTheme.InkGoldAccent, TextAnchor.MiddleLeft);
        AnchorTopLeft(_pediaCounterText.rectTransform, 6f, -2f, 136f, 38f);

        _pediaSortPrefixText = MakeText("SortLbl", rightPage.transform, Vector2.zero, Vector2.zero, 12, FontStyle.Bold, GrimoireTheme.InkSecondary, TextAnchor.MiddleRight);
        AnchorTopLeft(_pediaSortPrefixText.rectTransform, 144f, -8f, 106f, 26f);

        Button sortBtn = CreateGrimoireWoodButton("SortBtn", rightPage.transform, new Vector2(120f, 30f), "DEFAULT", 11, GrimoireTheme.WaxSealText, () =>
        {
            _pediaSortMode = (PediaSortMode)(((int)_pediaSortMode + 1) % 3);
            GameAudioManager.Play(GameSfxCue.UiClick);
            RefreshFishpediaBook();
        });
        _pediaSortBtnText = sortBtn.GetComponentInChildren<Text>();
        AnchorTopLeft((RectTransform)sortBtn.transform, 258f, -6f, 120f, 30f);
        ApplyBestFit(_pediaSortBtnText, 8, 11);

        GameObject gridView = MakePanel("GridView", rightPage.transform, Vector2.zero, Vector2.zero, new Vector2(0f, 1f), Vector2.zero, Vector2.zero, Color.clear);
        AnchorTopLeft((RectTransform)gridView.transform, 2f, -44f, 384f, 496f);
        gridView.AddComponent<RectMask2D>();
        _pediaGridScroll = gridView.AddComponent<ScrollRect>();
        _pediaGridScroll.horizontal = false;
        _pediaGridScroll.vertical = true;
        _pediaGridScroll.scrollSensitivity = 28f;

        GameObject gridRoot = new GameObject("GridContent", typeof(RectTransform), typeof(GridLayoutGroup), typeof(ContentSizeFitter));
        gridRoot.transform.SetParent(gridView.transform, false);
        RectTransform gRt = (RectTransform)gridRoot.transform;
        gRt.anchorMin = new Vector2(0f, 1f);
        gRt.anchorMax = new Vector2(1f, 1f);
        gRt.pivot = new Vector2(0.5f, 1f);
        gRt.anchoredPosition = Vector2.zero;
        gRt.sizeDelta = Vector2.zero;

        GridLayoutGroup glg = gridRoot.GetComponent<GridLayoutGroup>();
        glg.cellSize = new Vector2(86f, 84f);
        glg.spacing = new Vector2(10f, 10f);
        glg.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
        glg.constraintCount = 4;
        glg.padding = new RectOffset(4, 4, 6, 10);

        ContentSizeFitter gCsf = gridRoot.GetComponent<ContentSizeFitter>();
        gCsf.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

        Sprite starSp = GrimoireTheme.GetIconLevelStar();
        for (int i = 0; i < PediaSlotCapacity; i++)
        {
            int idx = i;
            GameObject tileGo = MakeGrimoirePanel($"PediaSlot_{i}", gridRoot.transform, GrimoireTheme.GetSlotBronzeSprite(), Color.white);
            RectTransform tRect = (RectTransform)tileGo.transform;
            tRect.sizeDelta = new Vector2(86f, 84f);
            _pediaSlotBg[i] = tileGo.GetComponent<Image>();

            Button tileBtn = tileGo.AddComponent<Button>();
            tileBtn.onClick.AddListener(() => OnClickPediaGridSlot(idx));

            GameObject rarOverlay = MakeGrimoirePanel("RarityFrame", tileGo.transform, GrimoireTheme.GetRarityNormalSprite(), Color.white);
            StretchFull(rarOverlay.transform);
            rarOverlay.GetComponent<Image>().raycastTarget = false;
            _pediaSlotRarityFrame[i] = rarOverlay.GetComponent<Image>();
            rarOverlay.SetActive(false);

            GameObject rawGo = new GameObject("FishThumb", typeof(RectTransform), typeof(CanvasRenderer), typeof(RawImage));
            rawGo.transform.SetParent(tileGo.transform, false);
            RectTransform tRt = (RectTransform)rawGo.transform;
            tRt.anchorMin = Vector2.zero;
            tRt.anchorMax = Vector2.one;
            tRt.sizeDelta = new Vector2(-10f, -10f);
            RawImage rImg = rawGo.GetComponent<RawImage>();
            rImg.raycastTarget = false;
            _pediaSlotThumb[i] = rImg;

            GameObject starGo = MakeSimpleSprite("CaughtStar", tileGo.transform, starSp, Color.white);
            RectTransform stRt = (RectTransform)starGo.transform;
            stRt.anchorMin = new Vector2(1f, 0f);
            stRt.anchorMax = new Vector2(1f, 0f);
            stRt.pivot = new Vector2(1f, 0f);
            stRt.anchoredPosition = new Vector2(-5f, 5f);
            stRt.sizeDelta = new Vector2(16f, 16f);
            _pediaSlotCornerStar[i] = starGo.GetComponent<Image>();
            starGo.SetActive(false);
        }

        GameObject sbGo = MakeGrimoirePanel("PediaScrollbar", rightPage.transform, GrimoireTheme.GetParchmentInsetSprite(), new Color(0.84f, 0.78f, 0.68f, 0.9f));
        AnchorTopLeft((RectTransform)sbGo.transform, 394f, -46f, 12f, 488f);

        GameObject slideArea = new GameObject("SlidingArea", typeof(RectTransform));
        slideArea.transform.SetParent(sbGo.transform, false);
        RectTransform saRt = (RectTransform)slideArea.transform;
        saRt.anchorMin = Vector2.zero;
        saRt.anchorMax = Vector2.one;
        saRt.sizeDelta = new Vector2(-2f, -4f);

        GameObject handleGo = MakeGrimoirePanel("Handle", slideArea.transform, GrimoireTheme.GetWoodPlaqueSprite(), Color.white);
        StretchFull(handleGo.transform);

        Scrollbar sb = sbGo.AddComponent<Scrollbar>();
        sb.direction = Scrollbar.Direction.BottomToTop;
        sb.handleRect = (RectTransform)handleGo.transform;
        sb.targetGraphic = handleGo.GetComponent<Image>();

        _pediaGridScroll.content = gRt;
        _pediaGridScroll.verticalScrollbar = sb;
        _pediaGridScroll.verticalScrollbarVisibility = ScrollRect.ScrollbarVisibility.AutoHide;

        _fishpediaSpreadGo.SetActive(false);
    }

    // ------------------------------------------------------------------ Tab 4: Spinning Roulette Gacha Machine (Reference รูป 1)

    private static readonly int[] s_wheelSectorTiers = { 4, 0, 1, 0, 2, 0, 1, 3 };

    private void BuildGachaMachineSpread(Transform spreadParent)
    {
        _gachaSpreadGo = MakePanel("GachaMachineSpread", spreadParent, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero, Color.clear);
        _gachaSpreadGo.GetComponent<Image>().raycastTarget = false;

        // ---- LEFT PAGE: Mechanical Spinning Prize Wheel + [?] Hover Tooltip ----
        GameObject leftGo = MakePanel("GachaLeft", _gachaSpreadGo.transform, Vector2.zero, Vector2.zero, new Vector2(0f, 1f), Vector2.zero, Vector2.zero, Color.clear);
        AnchorTopLeft((RectTransform)leftGo.transform, 20f, -12f, 412f, 550f);
        leftGo.GetComponent<Image>().raycastTarget = false;

        GameObject hdrRib = MakePanel("GachaRibbon", leftGo.transform, Vector2.zero, Vector2.zero, new Vector2(0f, 1f), Vector2.zero, Vector2.zero, Color.white);
        AnchorTopLeft((RectTransform)hdrRib.transform, 4f, 0f, 344f, 44f);
        Image hdrImg = hdrRib.GetComponent<Image>();
        hdrImg.sprite = GrimoireTheme.GetBannerWideRedSprite() ?? GrimoireTheme.GetBannerRedSprite();
        hdrImg.type = Image.Type.Simple;
        hdrImg.preserveAspect = false;
        hdrImg.raycastTarget = false;
        Text hdrTxt = MakeText("HeadTxt", hdrRib.transform, new Vector2(0f, 4f), new Vector2(236f, 26f), 14, FontStyle.Bold, GrimoireTheme.WaxSealText, TextAnchor.MiddleCenter);
        ApplyBestFit(hdrTxt, 10, 14);
        UITheme.AddOutline(hdrTxt.gameObject, new Color(0.14f, 0.03f, 0.02f, 0.90f), 1.0f);
        hdrTxt.text = GameLocalization.T("ROD VFX ROULETTE", "ตู้วงล้อกาชาเบ็ด");

        // Compact [?] Button Top-Right with Hover Rate Tooltip
        Button helpBtn = CreateGrimoireWoodButton("GachaRateHelpBtn", leftGo.transform, new Vector2(36f, 36f), "?", 17, GrimoireTheme.BrassGoldBright, () =>
        {
            if (_gachaRateTooltipGo != null)
            {
                bool show = !_gachaRateTooltipGo.activeSelf;
                _gachaRateTooltipGo.SetActive(show);
                if (show) _gachaRateTooltipGo.transform.SetAsLastSibling();
            }
        });
        AnchorTopLeft((RectTransform)helpBtn.transform, 356f, -4f, 36f, 36f);
        AddHoverTooltipTriggers(helpBtn.gameObject,
            onEnter: () =>
            {
                if (_gachaRateTooltipGo != null)
                {
                    _gachaRateTooltipGo.SetActive(true);
                    _gachaRateTooltipGo.transform.SetAsLastSibling();
                }
            },
            onExit: () =>
            {
                if (_gachaRateTooltipGo != null)
                    _gachaRateTooltipGo.SetActive(false);
            });

        // Main Wheel Stage Card (WoodCardDark — 396 x 404, ศูนย์กลางวงล้ออยู่ที่ (198, -190))
        GameObject wheelCard = MakeGrimoirePanel("WheelStageCard", leftGo.transform, GrimoireTheme.GetWoodCardDarkSprite(), Color.white);
        AnchorTopLeft((RectTransform)wheelCard.transform, 0f, -48f, 396f, 404f);

        Vector2 wheelCenterPos = new Vector2(198f, -190f);

        // Outer Rim Glow Halo (วงกลมสมมาตร 100% ไม่ใช้ AvatarRing ที่มีหางด้านล่าง ทำให้วงล้อตรงกรอบเป๊ะทุกมุม 360°)
        Sprite circleSp = GrimoireTheme.GetCircleMaskSprite();
        GameObject wheelBackRim = MakeSimpleSprite("WheelRimGlow", wheelCard.transform, circleSp, new Color(0.95f, 0.78f, 0.34f, 0.95f));
        RectTransform rimRt = (RectTransform)wheelBackRim.transform;
        rimRt.anchorMin = new Vector2(0f, 1f);
        rimRt.anchorMax = new Vector2(0f, 1f);
        rimRt.pivot = new Vector2(0.5f, 0.5f);
        rimRt.anchoredPosition = wheelCenterPos;
        rimRt.sizeDelta = new Vector2(304f, 304f);

        GameObject wheelInnerBezel = MakeSimpleSprite("WheelInnerBezel", wheelCard.transform, circleSp, new Color(0.10f, 0.08f, 0.06f, 1f));
        RectTransform ibRt = (RectTransform)wheelInnerBezel.transform;
        ibRt.anchorMin = new Vector2(0f, 1f);
        ibRt.anchorMax = new Vector2(0f, 1f);
        ibRt.pivot = new Vector2(0.5f, 0.5f);
        ibRt.anchoredPosition = wheelCenterPos;
        ibRt.sizeDelta = new Vector2(294f, 294f);

        // Rotating 8-Sector Prize Wheel Sprite (ตั้ง pivot ก่อนกำหนดตำแหน่ง -> หมุนอยู่กลางกรอบทอง 100%!)
        GameObject wheelGo = MakeSimpleSprite("PrizeWheelDisc", wheelCard.transform, GetOrCreateRouletteWheelSprite(), Color.white);
        _gachaWheelRt = (RectTransform)wheelGo.transform;
        _gachaWheelRt.anchorMin = new Vector2(0f, 1f);
        _gachaWheelRt.anchorMax = new Vector2(0f, 1f);
        _gachaWheelRt.pivot = new Vector2(0.5f, 0.5f);
        _gachaWheelRt.anchoredPosition = wheelCenterPos;
        _gachaWheelRt.sizeDelta = new Vector2(288f, 288f);

        // 8 Tier Jewel Gems placed cleanly on the 8 wheel slices
        Sprite gemStarSp = GrimoireTheme.GetIconLevelStar();
        Sprite diceSp = GrimoireTheme.GetRollDiceSprite();
        for (int s = 0; s < 8; s++)
        {
            int tier = s_wheelSectorTiers[s];
            float deg = s * 45f;
            float rad = deg * Mathf.Deg2Rad;
            Vector2 pos = new Vector2(Mathf.Sin(rad) * 95f, Mathf.Cos(rad) * 95f);

            GameObject slotBadge = MakeSimpleSprite($"WheelSector_{s}", _gachaWheelRt, circleSp,
                FishingCatalog.GetRarityColor(FishingRodVfxCatalog.ToDisplayRarity(tier)));
            RectTransform sbRt = (RectTransform)slotBadge.transform;
            sbRt.anchorMin = new Vector2(0.5f, 0.5f);
            sbRt.anchorMax = new Vector2(0.5f, 0.5f);
            sbRt.pivot = new Vector2(0.5f, 0.5f);
            sbRt.anchoredPosition = pos;
            sbRt.sizeDelta = new Vector2(36f, 36f);

            GameObject badgeInner = MakeSimpleSprite("SecInner", slotBadge.transform, circleSp, new Color(0.11f, 0.12f, 0.16f, 0.94f));
            StretchFull(badgeInner.transform, new Vector2(-5f, -5f));

            GameObject iconGo = MakeSimpleSprite("SecIcon", badgeInner.transform, tier == 3 ? (gemStarSp ?? diceSp) : (tier >= 1 ? gemStarSp : diceSp),
                tier == 0 ? new Color(0.84f, 0.88f, 0.94f, 1f) : Color.white);
            StretchFull(iconGo.transform, new Vector2(-6f, -6f));
        }

        // Fixed Center Circular Medallion Hub (วงกลมสมมาตรกึ่งกลางวงล้อเป๊ะที่ (198, -190))
        GameObject hubOuter = MakeSimpleSprite("WheelCenterHubRim", wheelCard.transform, circleSp, new Color(0.95f, 0.78f, 0.34f, 1f));
        RectTransform hubOuterRt = (RectTransform)hubOuter.transform;
        hubOuterRt.anchorMin = new Vector2(0f, 1f);
        hubOuterRt.anchorMax = new Vector2(0f, 1f);
        hubOuterRt.pivot = new Vector2(0.5f, 0.5f);
        hubOuterRt.anchoredPosition = wheelCenterPos;
        hubOuterRt.sizeDelta = new Vector2(88f, 88f);

        GameObject hubGo = MakeSimpleSprite("WheelCenterHub", hubOuter.transform, circleSp, new Color(0.11f, 0.12f, 0.17f, 1f));
        StretchFull(hubGo.transform, new Vector2(-8f, -8f));
        _gachaWheelCenterBg = hubGo.GetComponent<Image>();
        _gachaWheelCenterBg.raycastTarget = false;

        GameObject hubIcon = MakeSimpleSprite("HubIcon", hubGo.transform, diceSp ?? gemStarSp, Color.white);
        StretchFull(hubIcon.transform, new Vector2(-18f, -18f));
        _gachaWheelCenterIcon = hubIcon.GetComponent<Image>();

        // Top Pointer Marker (เข็มชี้ตำแหน่ง 12 นาฬิกาตรงกึ่งกลาง X=198 ขอบบนวงล้อ Y=-34 เป๊ะ!)
        GameObject ptrGo = MakeSimpleSprite("WheelPointer", wheelCard.transform, GrimoireTheme.GetAlertDiamondGoldSprite(), new Color(0.95f, 0.22f, 0.20f, 1f));
        _gachaPointerRt = (RectTransform)ptrGo.transform;
        _gachaPointerRt.anchorMin = new Vector2(0f, 1f);
        _gachaPointerRt.anchorMax = new Vector2(0f, 1f);
        _gachaPointerRt.pivot = new Vector2(0.5f, 0.85f);
        _gachaPointerRt.anchoredPosition = new Vector2(198f, -34f);
        _gachaPointerRt.sizeDelta = new Vector2(28f, 34f);
        GameObject ptrPin = MakeSimpleSprite("PtrTip", ptrGo.transform, GrimoireTheme.GetAlertDiamondGoldSprite(), GrimoireTheme.BrassGoldBright);
        RectTransform ptRt = (RectTransform)ptrPin.transform;
        ptRt.anchorMin = new Vector2(0.5f, 0.5f);
        ptRt.anchorMax = new Vector2(0.5f, 0.5f);
        ptRt.pivot = new Vector2(0.5f, 0.5f);
        ptRt.anchoredPosition = new Vector2(0f, -2f);
        ptRt.sizeDelta = new Vector2(16f, 18f);

        Text wheelHint = MakeText("WheelBottomTxt", wheelCard.transform, Vector2.zero, Vector2.zero, 11, FontStyle.Bold, GrimoireTheme.BrassGoldBright, TextAnchor.MiddleCenter);
        AnchorTopLeft(wheelHint.rectTransform, 18f, -366f, 360f, 24f);
        ApplyBestFit(wheelHint, 8, 11);
        wheelHint.text = GameLocalization.T("Spin the Arcane Wheel for 50 Unique Rod VFX!", "หมุนวงล้อลุ้น 50 เอฟเฟคคันเบ็ดสุดอลังการ!");

        // Bottom Info Strip
        GameObject chaseCard = MakeGrimoirePanel("ChaseSummaryBox", leftGo.transform, GrimoireTheme.GetParchmentInsetSprite(), new Color(0.96f, 0.92f, 0.84f, 0.98f));
        AnchorTopLeft((RectTransform)chaseCard.transform, 0f, -458f, 396f, 84f);
        _gachaChaseBannerText = MakeText("ChaseTxt", chaseCard.transform, Vector2.zero, Vector2.zero, 11, FontStyle.Bold, GrimoireTheme.InkPrimary, TextAnchor.MiddleCenter);
        AnchorTopLeft(_gachaChaseBannerText.rectTransform, 14f, -8f, 368f, 68f);
        ApplyBestFit(_gachaChaseBannerText, 8, 11);

        // Hover Rate Tooltip (Built last in LeftPage so it renders cleanly on top!)
        _gachaRateTooltipGo = MakeGrimoirePanel("GachaRateTooltip", leftGo.transform, GrimoireTheme.GetTooltipDarkSprite(), Color.white);
        AnchorTopLeft((RectTransform)_gachaRateTooltipGo.transform, 78f, -44f, 314f, 212f);
        _gachaRateTooltipText = MakeText("RateTxt", _gachaRateTooltipGo.transform, Vector2.zero, Vector2.zero, 11, FontStyle.Normal, GrimoireTheme.ParchmentLight, TextAnchor.UpperLeft);
        AnchorTopLeft(_gachaRateTooltipText.rectTransform, 16f, -14f, 282f, 184f);
        ApplyBestFit(_gachaRateTooltipText, 8, 11);
        DisableAllRaycastsRecursive(_gachaRateTooltipGo);
        _gachaRateTooltipGo.SetActive(false);

        // ---- RIGHT PAGE: Control Deck, 10x / 1x Buttons, Prize Pool & VFX Book Links ----
        GameObject rightGo = MakePanel("GachaRight", _gachaSpreadGo.transform, Vector2.zero, Vector2.zero, new Vector2(0f, 1f), Vector2.zero, Vector2.zero, Color.clear);
        AnchorTopLeft((RectTransform)rightGo.transform, 478f, -12f, 412f, 550f);
        rightGo.GetComponent<Image>().raycastTarget = false;

        GameObject deckBox = MakeGrimoirePanel("ConsoleDeckCard", rightGo.transform, GrimoireTheme.GetWoodCardDarkSprite(), Color.white);
        AnchorTopLeft((RectTransform)deckBox.transform, 0f, -4f, 396f, 186f);

        GameObject pullsPlaque = MakeGrimoirePanel("PullsPlaque", deckBox.transform, GrimoireTheme.GetWoodPlaqueSprite(), Color.white);
        AnchorTopLeft((RectTransform)pullsPlaque.transform, 24f, -14f, 348f, 32f);
        _gachaPullsCountText = MakeText("PullsTxt", pullsPlaque.transform, Vector2.zero, Vector2.zero, 13, FontStyle.Bold, GrimoireTheme.BrassGoldBright, TextAnchor.MiddleCenter);
        AnchorTopLeft(_gachaPullsCountText.rectTransform, 10f, -2f, 328f, 28f);
        ApplyBestFit(_gachaPullsCountText, 9, 13);

        GameObject tktIcon = MakeSimpleSprite("DeckTktIcon", deckBox.transform, GrimoireTheme.GetRollPassSprite() ?? GrimoireTheme.GetIconCoinGold(), Color.white);
        AnchorTopLeft((RectTransform)tktIcon.transform, 38f, -54f, 20f, 18f);
        _gachaDeckTicketText = MakeText("DeckTkt", deckBox.transform, Vector2.zero, Vector2.zero, 12, FontStyle.Bold, new Color(0.64f, 1f, 0.72f, 1f), TextAnchor.MiddleLeft);
        AnchorTopLeft(_gachaDeckTicketText.rectTransform, 64f, -52f, 130f, 22f);
        ApplyBestFit(_gachaDeckTicketText, 9, 12);

        GameObject goldIcon = MakeSimpleSprite("DeckCoinIcon", deckBox.transform, GrimoireTheme.GetIconCoinGold(), Color.white);
        AnchorTopLeft((RectTransform)goldIcon.transform, 204f, -54f, 18f, 18f);
        _gachaDeckGoldText = MakeText("DeckGold", deckBox.transform, Vector2.zero, Vector2.zero, 12, FontStyle.Bold, GrimoireTheme.BrassGoldBright, TextAnchor.MiddleLeft);
        AnchorTopLeft(_gachaDeckGoldText.rectTransform, 228f, -52f, 132f, 22f);
        ApplyBestFit(_gachaDeckGoldText, 9, 12);

        _gachaEpicPityText = MakeText("EpicPity", deckBox.transform, Vector2.zero, Vector2.zero, 11, FontStyle.Bold, new Color(0.84f, 0.66f, 1.00f, 1f), TextAnchor.MiddleLeft);
        AnchorTopLeft(_gachaEpicPityText.rectTransform, 38f, -80f, 320f, 18f);
        ApplyBestFit(_gachaEpicPityText, 8, 11);
        _gachaEpicPityFill = CreateCleanGaugeBar("EpicBar", deckBox.transform, 38f, -100f, 320f, 13f, new Color(0.72f, 0.34f, 1.00f, 1f));

        _gachaLegPityText = MakeText("LegPity", deckBox.transform, Vector2.zero, Vector2.zero, 11, FontStyle.Bold, GrimoireTheme.BrassGoldBright, TextAnchor.MiddleLeft);
        AnchorTopLeft(_gachaLegPityText.rectTransform, 38f, -120f, 320f, 18f);
        ApplyBestFit(_gachaLegPityText, 8, 11);
        _gachaLegPityFill = CreateCleanGaugeBar("LegBar", deckBox.transform, 38f, -140f, 320f, 13f, new Color(1.00f, 0.78f, 0.20f, 1f));

        // Giant Luminous Pull Buttons (1x = 3,000 G | 10x = 28,000 G — Gold Only!)
        GameObject p1Frame = MakeGrimoirePanel("Pull1Frame", rightGo.transform, GrimoireTheme.GetSlotGoldSprite(), GrimoireTheme.BrassGoldBright);
        AnchorTopLeft((RectTransform)p1Frame.transform, 0f, -198f, 396f, 52f);
        p1Frame.GetComponent<Image>().raycastTarget = false;
        _gachaPull1Btn = CreateGrimoireWoodButton("Pull1Btn", p1Frame.transform, new Vector2(386f, 42f), "ROLL x1 (3,000 G)", 14, GrimoireTheme.BrassGoldBright, () => StartWheelSpin(1));
        _gachaPull1BtnText = _gachaPull1Btn.GetComponentInChildren<Text>();
        AnchorTopLeft((RectTransform)_gachaPull1Btn.transform, 5f, -5f, 386f, 42f);

        GameObject p10Frame = MakeGrimoirePanel("Pull10Frame", rightGo.transform, GrimoireTheme.GetSlotGoldSprite(), new Color(1f, 0.88f, 0.35f, 1f));
        AnchorTopLeft((RectTransform)p10Frame.transform, 0f, -256f, 396f, 56f);
        p10Frame.GetComponent<Image>().raycastTarget = false;
        _gachaPull10Btn = CreateGrimoireWoodButton("Pull10Btn", p10Frame.transform, new Vector2(386f, 46f), "ROLL x10 (28,000 G)", 15, new Color(1f, 0.94f, 0.56f, 1f), () => StartWheelSpin(10));
        _gachaPull10BtnText = _gachaPull10Btn.GetComponentInChildren<Text>();
        AnchorTopLeft((RectTransform)_gachaPull10Btn.transform, 5f, -5f, 386f, 46f);

        // Prize Pool Preview & Go To VFX Book Buttons
        Button poolBtn = CreateGrimoireWoodButton("OpenPoolBtn", rightGo.transform, new Vector2(396f, 44f), "Preview All 55 Rewards", 12, GrimoireTheme.ParchmentLight, OpenGachaPoolModal);
        _gachaPoolBtnText = poolBtn.GetComponentInChildren<Text>();
        AnchorTopLeft((RectTransform)poolBtn.transform, 0f, -320f, 396f, 44f);

        Button goBookBtn = CreateGrimoireWoodButton("GoVfxBookBtn", rightGo.transform, new Vector2(396f, 48f), "Open VFX Collection & Equip", 13, GrimoireTheme.BrassGoldBright, () =>
        {
            _activeTab = NpcTab.VfxBook;
            _resetJournalScrollOnRefresh = true;
            GameAudioManager.Play(GameSfxCue.UiClick);
            _forceModalRefresh = true;
            RefreshModalContents();
        });
        _gachaGoVfxBookBtnText = goBookBtn.GetComponentInChildren<Text>();
        AnchorTopLeft((RectTransform)goBookBtn.transform, 0f, -370f, 396f, 48f);

        _gachaSkipSpinBtn = CreateGrimoireWoodButton("SkipSpinBtn", wheelCard.transform, new Vector2(150f, 30f), "Skip Spin >>", 11, new Color(1f, 0.92f, 0.54f, 1f), FinishWheelSpinAndReveal);
        AnchorTopLeft((RectTransform)_gachaSkipSpinBtn.transform, 123f, -364f, 150f, 30f);
        _gachaSkipSpinBtn.gameObject.SetActive(false);

        GameObject guideCard = MakeGrimoirePanel("GachaGuideCard", rightGo.transform, GrimoireTheme.GetParchmentInsetSprite(), new Color(0.96f, 0.92f, 0.84f, 0.96f));
        AnchorTopLeft((RectTransform)guideCard.transform, 0f, -428f, 396f, 114f);
        Text guideTxt = MakeText("GuideTxt", guideCard.transform, Vector2.zero, Vector2.zero, 11, FontStyle.Normal, GrimoireTheme.InkPrimary, TextAnchor.MiddleCenter);
        AnchorTopLeft(guideTxt.rectTransform, 14f, -10f, 368f, 94f);
        ApplyBestFit(guideTxt, 8, 11);
        guideTxt.text = GameLocalization.T(
            "<b>Why roll Rod VFX?</b>\n• 55 escalating 3D Halo & Aura effects — including <b>5 Ultra-Rare MYSTIC</b> effects!\n• Gold Only: <b>3,000 G (1x)</b> or <b>28,000 G (10x)</b> (no fish exchange).\n• Boosts Fishing & up to <b>+260% Combat Item Drop Rate</b>!",
            "<b>ทำไมต้องสุ่มเอฟเฟคคันเบ็ด?</b>\n• สะสมเอฟเฟค 3D ครบ 55 แบบ รวม <b>ระดับลึกลับ 5 ชิ้นพิเศษสุดโหด!</b>\n• ใช้เงิน Gold สุ่มเท่านั้น: <b>3,000 G (1x)</b> หรือ <b>28,000 G (10x)</b> (แลกด้วยปลาไม่ได้)\n• ช่วยค่าตกปลา + <b>บวกเรตดรอปอุปกรณ์ต่อสู้สูงสุดถึง +260%!</b>");

        _gachaSpreadGo.SetActive(false);
    }

    private void StartWheelSpin(int pullCount)
    {
        if (_isWheelSpinning) return;
        if (!FishingInventoryState.TryRollGachapon(pullCount, out List<RodVfxRollOutcome> outcomes, out string msg) || outcomes.Count == 0)
        {
            ShowModalFeedback(msg, false);
            return;
        }

        _lastGachaOutcomes.Clear();
        _lastGachaOutcomes.AddRange(outcomes);

        FishingRodVfxSpec best = outcomes[0].Spec;
        for (int i = 1; i < outcomes.Count; i++)
        {
            if (outcomes[i].Spec.recommendedTier > best.recommendedTier ||
                (!outcomes[i].IsDuplicate && outcomes[i].Spec.recommendedTier == best.recommendedTier))
                best = outcomes[i].Spec;
        }
        int bestIdx = FishingRodVfxCatalog.FindIndex(best.vfxId);
        if (bestIdx >= 0) _selectedVfxBookIdx = bestIdx;

        // เลือกช่องบนวงล้อ 8 ส่วนให้ตรงระดับที่ออกดีที่สุด
        var matchingSectors = new List<int>(4);
        for (int s = 0; s < s_wheelSectorTiers.Length; s++)
        {
            if (s_wheelSectorTiers[s] == best.recommendedTier)
                matchingSectors.Add(s);
        }
        int targetSec = matchingSectors.Count > 0 ? matchingSectors[UnityEngine.Random.Range(0, matchingSectors.Count)] : 1;
        float targetBaseMod = targetSec * 45f + UnityEngine.Random.Range(-11f, 11f);
        float curZ = _gachaWheelRt != null ? _gachaWheelRt.localEulerAngles.z : 0f;
        float curMod = ((curZ % 360f) + 360f) % 360f;
        float deltaMod = ((targetBaseMod - curMod) + 360f) % 360f;
        _wheelStartAngle = curZ;
        _wheelTargetAngle = curZ + 360f * 5f + deltaMod;
        _wheelSpinElapsed = 0f;
        _wheelSpinDuration = 1.65f;
        _wheelLastTickSector = -1;
        _isWheelSpinning = true;

        if (_gachaSkipSpinBtn != null) _gachaSkipSpinBtn.gameObject.SetActive(true);
        if (_gachaPull1Btn != null) _gachaPull1Btn.interactable = false;
        if (_gachaPull10Btn != null) _gachaPull10Btn.interactable = false;

        GameAudioManager.PlayFishingSfx(GameAudioManager.FishingAudioCue.CastCharge, 0.85f);
        _forceModalRefresh = true;
        RefreshGachaMachineSpread();
    }

    private void FinishWheelSpinAndReveal()
    {
        if (_isWheelSpinning)
        {
            _isWheelSpinning = false;
            if (_gachaWheelRt != null)
                _gachaWheelRt.localRotation = Quaternion.Euler(0f, 0f, _wheelTargetAngle);
            if (_gachaPointerRt != null)
                _gachaPointerRt.localRotation = Quaternion.identity;
        }
        if (_gachaSkipSpinBtn != null) _gachaSkipSpinBtn.gameObject.SetActive(false);
        if (_gachaPull1Btn != null) _gachaPull1Btn.interactable = true;
        if (_gachaPull10Btn != null) _gachaPull10Btn.interactable = true;
        OpenGachaResultModal();
    }

    private void UpdateGachaWheelAndRevealAnimations()
    {
        // 1. Wheel spin kinematics (Tab 4)
        if (_isWheelSpinning && _gachaWheelRt != null)
        {
            _wheelSpinElapsed += Time.unscaledDeltaTime;
            float t = Mathf.Clamp01(_wheelSpinElapsed / Mathf.Max(0.2f, _wheelSpinDuration));
            float eased = 1f - Mathf.Pow(1f - t, 4f);
            float curAngle = Mathf.Lerp(_wheelStartAngle, _wheelTargetAngle, eased);
            _gachaWheelRt.localRotation = Quaternion.Euler(0f, 0f, curAngle);

            int sectorNow = Mathf.FloorToInt((((curAngle + 22.5f) % 360f) + 360f) % 360f / 45f);
            if (sectorNow != _wheelLastTickSector)
            {
                _wheelLastTickSector = sectorNow;
                GameAudioManager.PlayFishingSfx(GameAudioManager.FishingAudioCue.ReelTick, 0.55f, Mathf.Lerp(1.25f, 0.85f, t));
                if (_gachaPointerRt != null)
                    _gachaPointerRt.localRotation = Quaternion.Euler(0f, 0f, -18f * (1f - t * 0.5f));
            }
            else if (_gachaPointerRt != null)
            {
                _gachaPointerRt.localRotation = Quaternion.Lerp(_gachaPointerRt.localRotation, Quaternion.identity, Time.unscaledDeltaTime * 16f);
            }

            if (t >= 1f)
                FinishWheelSpinAndReveal();
        }

        // 2. Sequential Card Pop-In Animation (Gacha Result Modal รูป 2)
        if (_gachaResultModalGo != null && _gachaResultModalGo.activeSelf)
        {
            int total = Mathf.Min(_lastGachaOutcomes.Count, 10);
            if (_resRevealedCount < total && Time.unscaledTime >= _resNextRevealAt)
            {
                RevealNextGachaResultCard();
            }

            for (int i = 0; i < _resRevealedCount && i < total; i++)
            {
                if (_resCardPopAge[i] < 0.35f)
                {
                    _resCardPopAge[i] += Time.unscaledDeltaTime;
                    float n = Mathf.Clamp01(_resCardPopAge[i] / 0.24f);
                    float sc = n < 0.6f
                        ? Mathf.Lerp(0.15f, 1.15f, n / 0.6f)
                        : Mathf.Lerp(1.15f, 1.0f, (n - 0.6f) / 0.4f);
                    if (_resCardRt[i] != null)
                        _resCardRt[i].localScale = new Vector3(sc, sc, 1f);

                    if (_resCardGlowRim[i] != null)
                    {
                        Color gc = _resCardGlowRim[i].color;
                        gc.a = Mathf.Lerp(0.95f, 0.32f, n);
                        _resCardGlowRim[i].color = gc;
                    }
                }
            }
        }

        // 3. Spin Emblem on Tab 5 VFX Book
        if (_activeTab == NpcTab.VfxBook && _vfxPreviewSpinRt != null)
            _vfxPreviewSpinRt.Rotate(0f, 0f, -Time.unscaledDeltaTime * 28f);
    }

    private void RefreshGachaMachineSpread()
    {
        if (_gachaSpreadGo == null) return;

        if (_gachaSkipSpinBtn != null) _gachaSkipSpinBtn.gameObject.SetActive(_isWheelSpinning);
        if (_gachaPull1Btn != null) _gachaPull1Btn.interactable = !_isWheelSpinning;
        if (_gachaPull10Btn != null) _gachaPull10Btn.interactable = !_isWheelSpinning;

        PlayerCombat local = PlayerCombat.Local;
        int playerGold = local != null ? local.NetworkGold : 0;
        int epPity = FishingInventoryState.GachaEpicPity;
        int legPity = FishingInventoryState.GachaLegendPity;

        _gachaPullsCountText.text = GameLocalization.Tf("TOTAL ROLLS: {0}", "จำนวนการสุ่มสะสม: {0} ครั้ง", FishingInventoryState.GachaPullCount);
        _gachaDeckTicketText.text = GameLocalization.T("Gold Only", "ใช้เงิน Gold เท่านั้น");
        _gachaDeckGoldText.text = GameLocalization.Tf("Gold: {0:N0} G", "เงิน: {0:N0} G", playerGold);

        _gachaEpicPityText.text = GameLocalization.Tf("Tier 3+ Guarantee: {0} / {1}", "การันตีระดับ 3+ (Epic): {0} / {1}", epPity, FishingRodVfxCatalog.EpicPlusPityThreshold);
        _gachaEpicPityFill.fillAmount = Mathf.Clamp01((float)epPity / FishingRodVfxCatalog.EpicPlusPityThreshold);

        _gachaLegPityText.text = GameLocalization.Tf("Tier 4-5 Guarantee: {0} / {1}", "การันตีระดับ 4-5 ตำนาน/ลึกลับ: {0} / {1}", legPity, FishingRodVfxCatalog.LegendaryPityThreshold);
        _gachaLegPityFill.fillAmount = Mathf.Clamp01((float)legPity / FishingRodVfxCatalog.LegendaryPityThreshold);

        int cost1 = FishingInventoryState.GetGachaPullGoldCost(1, out _);
        _gachaPull1BtnText.text = GameLocalization.Tf("SPIN x1  ({0:N0} G)", "หมุนกาชา x1  ({0:N0} G)", cost1);
        _gachaPull1BtnText.color = playerGold >= cost1 ? GrimoireTheme.BrassGoldBright : GrimoireTheme.ParchmentMid;

        int cost10 = FishingInventoryState.GetGachaPullGoldCost(10, out _);
        _gachaPull10BtnText.text = GameLocalization.Tf("SPIN x10  ({0:N0} G • Save 2,000 G!)", "หมุนกาชา x10  ({0:N0} G • ประหยัด 2,000 G!)", cost10);
        _gachaPull10BtnText.color = playerGold >= cost10 ? new Color(1f, 0.94f, 0.56f, 1f) : GrimoireTheme.ParchmentMid;

        int totalFx = FishingRodVfxCatalog.AllEffects.Length;
        _gachaPoolBtnText.text = GameLocalization.Tf("View All {0} Rewards & Rates", "ดูของรางวัลทั้งหมด ({0} แบบ) & เรตออก", totalFx);
        _gachaGoVfxBookBtnText.text = GameLocalization.Tf("Open VFX Book & Equip ({0}/{1})", "เปิดสมุดเอฟเฟค & สวมใส่ ({0}/{1})", FishingInventoryState.OwnedRodVfxCount, totalFx);

        float r0 = FishingRodVfxCatalog.GetTierRatePercent(0);
        float r1 = FishingRodVfxCatalog.GetTierRatePercent(1);
        float r2 = FishingRodVfxCatalog.GetTierRatePercent(2);
        float r3 = FishingRodVfxCatalog.GetTierRatePercent(3);
        float r4 = FishingRodVfxCatalog.GetTierRatePercent(4);
        _gachaChaseBannerText.text = GameLocalization.Tf(
            "<color=#6E563B><b>ODDS [?]:</b></color> T1 {0:0}% • <color=#1C56A3>T2 {1:0}%</color> • <color=#73299E>T3 {2:0}%</color> • <color=#AD4D0A>T4 {3:0.0}%</color> • <color=#1A1A26><b>T5 {4:0.0}%</b></color>\nOwned: <b>{5}/{6}</b>  •  Gold Only (3,000 / 28,000 G)",
            "<color=#6E563B><b>โอกาส [?]:</b></color> T1 {0:0}% • <color=#1C56A3>T2 {1:0}%</color> • <color=#73299E>T3 {2:0}%</color> • <color=#AD4D0A>T4 {3:0.0}%</color> • <color=#1A1A26><b>T5 ลึกลับ {4:0.0}%</b></color>\nปลดล็อกแล้ว: <b>{5}/{6}</b>  •  ใช้เงิน Gold สุ่มเท่านั้น",
            r0, r1, r2, r3, r4, FishingInventoryState.OwnedRodVfxCount, totalFx);

        _gachaRateTooltipText.text = GameLocalization.Tf(
            "<b><color=#FFD875>GACHAPON RULES & ODDS (GOLD ONLY)</color></b>\n" +
            "• <b>Tier 1 (Common • 12):</b> {0:0.0}% (Dupe: +150 G)\n" +
            "• <b>Tier 2 (Rare • 14):</b> {1:0.0}% (Dupe: +300 G)\n" +
            "• <b>Tier 3 (Epic • 14):</b> {2:0.0}% (Dupe: +650 G)\n" +
            "• <b>Tier 4 (Mythic • 10):</b> {3:0.0}% (Dupe: +1,400 G)\n" +
            "• <b>Tier 5 (MYSTIC • 5 ONLY!):</b> {4:0.0}% (Dupe: +3,500 G)\n\n" +
            "<color=#A8E6CF>• Pity: 20 rolls = T3+  |  50 rolls = T4/T5!\n" +
            "• Price: 3,000 G / 1x  or  28,000 G / 10x</color>",
            "<b><color=#FFD875>กติกาและเรตออกตู้กาชา (ใช้เงิน Gold เท่านั้น)</color></b>\n" +
            "• <b>ระดับ 1 ทั่วไป (12 แบบ):</b> {0:0.0}% (ซ้ำ +150 G)\n" +
            "• <b>ระดับ 2 หายาก (14 แบบ):</b> {1:0.0}% (ซ้ำ +300 G)\n" +
            "• <b>ระดับ 3 มหากาพย์ (14 แบบ):</b> {2:0.0}% (ซ้ำ +650 G)\n" +
            "• <b>ระดับ 4 มหาตำนาน (10 แบบ):</b> {3:0.0}% (ซ้ำ +1,400 G)\n" +
            "• <b>ระดับ 5 ลึกลับ (5 ชิ้นเท่านั้น!):</b> {4:0.0}% (ซ้ำ +3,500 G)\n\n" +
            "<color=#A8E6CF>• การันตี: ครบ 20 ครั้งออก T3+ / ครบ 50 ครั้งออก T4-T5!\n" +
            "• ค่าสุ่ม: 3,000 G ต่อครั้ง หรือ 28,000 G ต่อ 10 ครั้ง</color>",
            r0, r1, r2, r3, r4);
    }

    // ------------------------------------------------------------------ Sequential Gacha Result Modal (Reference รูป 2)

    private void BuildGachaResultModal(Transform modalRoot)
    {
        _gachaResultModalGo = MakePanel("GachaResultModal", modalRoot, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero, new Color(0.02f, 0.03f, 0.06f, 0.84f));
        Button scrimBtn = _gachaResultModalGo.AddComponent<Button>();
        scrimBtn.transition = Selectable.Transition.None;
        scrimBtn.onClick.AddListener(() =>
        {
            if (_resRevealedCount < _lastGachaOutcomes.Count)
                RevealAllRemainingResultCards();
            else
                HideGachaResultModal();
        });

        GameObject panel = MakeGrimoirePanel("ResultFrame", _gachaResultModalGo.transform, GrimoireTheme.GetWoodFrameSprite(), new Color(0.16f, 0.18f, 0.24f, 0.98f));
        RectTransform pRt = (RectTransform)panel.transform;
        pRt.anchorMin = new Vector2(0.5f, 0.5f);
        pRt.anchorMax = new Vector2(0.5f, 0.5f);
        pRt.pivot = new Vector2(0.5f, 0.5f);
        pRt.anchoredPosition = Vector2.zero;
        pRt.sizeDelta = new Vector2(960f, 596f);
        Button swallow = panel.AddComponent<Button>();
        swallow.transition = Selectable.Transition.None;

        GameObject innerSlate = MakePanel("DarkSlateBg", panel.transform, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(-16f, -16f), new Color(0.08f, 0.10f, 0.15f, 0.98f));
        innerSlate.GetComponent<Image>().raycastTarget = false;

        _gachaResHeaderTitle = MakeText("ResHead", innerSlate.transform, Vector2.zero, Vector2.zero, 22, FontStyle.Bold, new Color(0.96f, 0.90f, 0.64f, 1f), TextAnchor.MiddleCenter);
        AnchorTopLeft(_gachaResHeaderTitle.rectTransform, 24f, -14f, 896f, 34f);
        ApplyBestFit(_gachaResHeaderTitle, 14, 22);
        UITheme.AddOutline(_gachaResHeaderTitle.gameObject, Color.black, 1.2f);

        _gachaResSubSummary = MakeText("ResSub", innerSlate.transform, Vector2.zero, Vector2.zero, 13, FontStyle.Bold, new Color(0.76f, 0.86f, 0.98f, 1f), TextAnchor.MiddleCenter);
        AnchorTopLeft(_gachaResSubSummary.rectTransform, 24f, -48f, 896f, 24f);
        ApplyBestFit(_gachaResSubSummary, 9, 13);

        // 10 Reference-2 Sleek Dark Vertical Stat/Medal Cards
        Sprite roundSlot = GrimoireTheme.GetSlotRoundGoldSprite();
        Sprite starSp = GrimoireTheme.GetIconLevelStar();
        for (int i = 0; i < 10; i++)
        {
            GameObject cGo = MakePanel($"RewardCard_{i}", innerSlate.transform, Vector2.zero, Vector2.zero, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero, new Color(0.13f, 0.15f, 0.22f, 0.96f));
            _resCardGo[i] = cGo;
            _resCardRt[i] = (RectTransform)cGo.transform;
            _resCardBg[i] = cGo.GetComponent<Image>();

            GameObject rimGo = MakeGrimoirePanel("GlowRim", cGo.transform, GrimoireTheme.GetSlotGoldSprite(), Color.white);
            StretchFull(rimGo.transform);
            _resCardGlowRim[i] = rimGo.GetComponent<Image>();
            _resCardGlowRim[i].raycastTarget = false;

            GameObject medalBg = MakeGrimoirePanel("MedalOrb", cGo.transform, roundSlot, Color.white);
            RectTransform mRt = (RectTransform)medalBg.transform;
            mRt.anchorMin = new Vector2(0.5f, 1f);
            mRt.anchorMax = new Vector2(0.5f, 1f);
            mRt.pivot = new Vector2(0.5f, 1f);
            mRt.anchoredPosition = new Vector2(0f, -10f);
            mRt.sizeDelta = new Vector2(56f, 56f);
            _resCardMedalBg[i] = medalBg.GetComponent<Image>();

            GameObject mStar = MakeSimpleSprite("MedalStar", medalBg.transform, starSp, Color.white);
            StretchFull(mStar.transform, new Vector2(-14f, -14f));
            _resCardMedalStar[i] = mStar.GetComponent<Image>();

            _resCardHeadline[i] = MakeText("Headline", cGo.transform, Vector2.zero, Vector2.zero, 14, FontStyle.Bold, Color.white, TextAnchor.MiddleCenter);
            RectTransform hRt = _resCardHeadline[i].rectTransform;
            hRt.anchorMin = new Vector2(0f, 1f);
            hRt.anchorMax = new Vector2(1f, 1f);
            hRt.pivot = new Vector2(0.5f, 1f);
            hRt.anchoredPosition = new Vector2(0f, -72f);
            hRt.sizeDelta = new Vector2(-14f, 24f);
            ApplyBestFit(_resCardHeadline[i], 9, 14);

            _resCardName[i] = MakeText("VfxName", cGo.transform, Vector2.zero, Vector2.zero, 12, FontStyle.Bold, Color.white, TextAnchor.MiddleCenter);
            RectTransform nRt = _resCardName[i].rectTransform;
            nRt.anchorMin = new Vector2(0f, 1f);
            nRt.anchorMax = new Vector2(1f, 1f);
            nRt.pivot = new Vector2(0.5f, 1f);
            nRt.anchoredPosition = new Vector2(0f, -98f);
            nRt.sizeDelta = new Vector2(-14f, 44f);
            ApplyBestFit(_resCardName[i], 8, 12);

            _resCardStats[i] = MakeText("StatsLine", cGo.transform, Vector2.zero, Vector2.zero, 10, FontStyle.Normal, new Color(0.55f, 0.96f, 0.65f, 1f), TextAnchor.MiddleCenter);
            RectTransform sRt = _resCardStats[i].rectTransform;
            sRt.anchorMin = new Vector2(0f, 0f);
            sRt.anchorMax = new Vector2(1f, 0f);
            sRt.pivot = new Vector2(0.5f, 0f);
            sRt.anchoredPosition = new Vector2(0f, 10f);
            sRt.sizeDelta = new Vector2(-14f, 34f);
            ApplyBestFit(_resCardStats[i], 8, 10);

            cGo.SetActive(false);
        }

        // Bottom Luminous Golden CTA Banner (Reference รูป 2 Yellow LOOT Bar)
        Button goBookBtn = CreateGrimoireWoodButton("ResGoBookBtn", innerSlate.transform, new Vector2(210f, 44f), "Go to VFX Book", 12, GrimoireTheme.BrassGoldBright, () =>
        {
            HideGachaResultModal();
            _activeTab = NpcTab.VfxBook;
            _resetJournalScrollOnRefresh = true;
            _forceModalRefresh = true;
            RefreshModalContents();
        });
        _resGoBookBtnText = goBookBtn.GetComponentInChildren<Text>();
        AnchorTopLeft((RectTransform)goBookBtn.transform, 38f, -510f, 210f, 44f);

        GameObject confirmFrame = MakeGrimoirePanel("YellowBannerFrame", innerSlate.transform, GrimoireTheme.GetSlotGoldSprite(), new Color(1f, 0.86f, 0.16f, 1f));
        AnchorTopLeft((RectTransform)confirmFrame.transform, 272f, -506f, 400f, 52f);
        confirmFrame.GetComponent<Image>().raycastTarget = false;
        Button confirmBtn = MakeButton("ConfirmCollectBtn", confirmFrame.transform, Vector2.zero, new Vector2(390f, 42f), new Color(0.96f, 0.78f, 0.12f, 1f), "CONFIRM & STORE", 16, out _resConfirmBtnText, HideGachaResultModal);
        _resConfirmBtnText.color = new Color(0.14f, 0.08f, 0.02f, 1f);
        ApplyBestFit(_resConfirmBtnText, 11, 16);
        StretchFull(confirmBtn.transform, new Vector2(-10f, -10f));

        _resRevealAllBtn = CreateGrimoireWoodButton("RevealAllBtn", innerSlate.transform, new Vector2(210f, 44f), "Reveal All >>", 12, GrimoireTheme.ParchmentLight, RevealAllRemainingResultCards);
        _resRevealAllBtnText = _resRevealAllBtn.GetComponentInChildren<Text>();
        AnchorTopLeft((RectTransform)_resRevealAllBtn.transform, 696f, -510f, 210f, 44f);

        _gachaResultModalGo.SetActive(false);
    }

    private void OpenGachaResultModal()
    {
        if (_gachaResultModalGo == null || _lastGachaOutcomes.Count == 0) return;

        int n = Mathf.Min(_lastGachaOutcomes.Count, 10);
        int newCount = 0;
        int totalSalt = 0;
        for (int i = 0; i < n; i++)
        {
            if (!_lastGachaOutcomes[i].IsDuplicate) newCount++;
            else totalSalt += _lastGachaOutcomes[i].RefundGold;
        }

        _gachaResHeaderTitle.text = GameLocalization.T("GACHAPON REWARDS", "รางวัลเปิดตู้กาชาเอฟเฟคคันเบ็ด");
        _gachaResSubSummary.text = GameLocalization.Tf(
            "New Unlocks: <color=#74F798><b>{0}</b></color>   •   Salt Refunds: <color=#FFD875><b>+{1:N0} G</b></color>   •   Total Rolls: {2}",
            "ปลดล็อกใหม่: <color=#74F798><b>{0} แบบ</b></color>   •   เกลือแปลงเป็นเงินคืน: <color=#FFD875><b>+{1:N0} G</b></color>   •   สะสม {2} ครั้ง",
            newCount, totalSalt, FishingInventoryState.GachaPullCount);

        _resConfirmBtnText.text = GameLocalization.T("COLLECT REWARDS", "รับรางวัลทั้งหมด");
        _resGoBookBtnText.text = GameLocalization.T("Equip in VFX Book", "ไปสวมใส่ในสมุดเอฟเฟค");
        _resRevealAllBtnText.text = GameLocalization.T("Reveal All >>", "เปิดรวดเดียว >>");

        bool single = n == 1;
        for (int i = 0; i < 10; i++)
        {
            if (i >= n || _lastGachaOutcomes[i].Spec == null)
            {
                _resCardGo[i].SetActive(false);
                continue;
            }

            var oc = _lastGachaOutcomes[i];
            var sp = oc.Spec;
            FishRarity dRar = FishingRodVfxCatalog.ToDisplayRarity(sp.recommendedTier);
            Color rCol = FishingCatalog.GetRarityColor(dRar);

            RectTransform rt = _resCardRt[i];
            rt.anchorMin = new Vector2(0f, 1f);
            rt.anchorMax = new Vector2(0f, 1f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            if (single)
            {
                rt.sizeDelta = new Vector2(260f, 340f);
                rt.anchoredPosition = new Vector2(472f, -280f);
            }
            else
            {
                int col = i % 5;
                int row = i / 5;
                rt.sizeDelta = new Vector2(174f, 196f);
                rt.anchoredPosition = new Vector2(104f + col * 184f, -186f - row * 206f);
            }

            _resCardBg[i].color = sp.recommendedTier >= 3
                ? new Color(0.22f, 0.16f, 0.08f, 0.98f)
                : (sp.recommendedTier == 2 ? new Color(0.18f, 0.12f, 0.26f, 0.98f) : new Color(0.12f, 0.14f, 0.21f, 0.96f));
            _resCardGlowRim[i].color = new Color(rCol.r, rCol.g, rCol.b, 0.85f);
            _resCardMedalBg[i].color = Color.Lerp(Color.white, rCol, 0.45f);
            _resCardMedalStar[i].color = sp.primaryColor;

            _resCardHeadline[i].color = oc.IsDuplicate ? new Color(1f, 0.80f, 0.36f, 1f) : new Color(0.46f, 1f, 0.62f, 1f);
            _resCardHeadline[i].text = oc.IsDuplicate
                ? GameLocalization.Tf("SALT +{0}G", "เกลือ +{0}G", oc.RefundGold)
                : GameLocalization.Tf("★ NEW T{0}!", "★ ใหม่ T{0}!", sp.recommendedTier + 1);

            _resCardName[i].color = rCol;
            _resCardName[i].text = GameLocalization.T(sp.nameEn, sp.nameTh);

            int dropPct = Mathf.RoundToInt((sp.combatDropMultiplier - 1f) * 100f);
            _resCardStats[i].color = sp.recommendedTier >= 2 ? new Color(0.68f, 1f, 0.86f, 1f) : new Color(0.76f, 0.86f, 0.94f, 1f);
            _resCardStats[i].text = GameLocalization.Tf(
                "+{0}% Item Drop\n+{1:0}% Fish Gold",
                "ดรอปของ +{0}%\nราคาปลา +{1:0}%",
                dropPct, sp.sellGoldBonusPct * 100f);

            rt.localScale = new Vector3(0.01f, 0.01f, 1f);
            _resCardPopAge[i] = 0f;
            _resCardGo[i].SetActive(false);
        }

        _resRevealedCount = 0;
        _resNextRevealAt = Time.unscaledTime + 0.08f;
        _resRevealAllBtn.gameObject.SetActive(n > 1);
        _gachaResultModalGo.transform.SetAsLastSibling();
        _gachaResultModalGo.SetActive(true);
        RevealNextGachaResultCard();
    }

    private void RevealNextGachaResultCard()
    {
        int n = Mathf.Min(_lastGachaOutcomes.Count, 10);
        if (_resRevealedCount >= n) return;

        int i = _resRevealedCount;
        _resRevealedCount++;
        _resCardGo[i].SetActive(true);
        _resCardPopAge[i] = 0f;

        var sp = _lastGachaOutcomes[i].Spec;
        if (sp != null)
        {
            if (sp.recommendedTier >= 3)
                GameAudioManager.PlayFishingSfx(GameAudioManager.FishingAudioCue.CatchRare, 1.0f, 1.15f);
            else if (sp.recommendedTier == 2)
                GameAudioManager.PlayFishingSfx(GameAudioManager.FishingAudioCue.BountyTurnIn, 0.85f);
            else
                GameAudioManager.Play(GameSfxCue.UiClick);
        }

        _resNextRevealAt = Time.unscaledTime + (sp != null && sp.recommendedTier >= 2 ? 0.22f : 0.13f);
        if (_resRevealedCount >= n && _resRevealAllBtn != null)
            _resRevealAllBtn.gameObject.SetActive(false);
    }

    private void RevealAllRemainingResultCards()
    {
        int n = Mathf.Min(_lastGachaOutcomes.Count, 10);
        while (_resRevealedCount < n)
            RevealNextGachaResultCard();
    }

    private void HideGachaResultModal()
    {
        if (_gachaResultModalGo != null && _gachaResultModalGo.activeSelf)
            _gachaResultModalGo.SetActive(false);
    }

    // ------------------------------------------------------------------ 50-Item Prize Pool Preview Modal

    private void BuildGachaPoolModal(Transform modalRoot)
    {
        _gachaPoolModalGo = MakePanel("GachaPoolModal", modalRoot, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero, new Color(0f, 0f, 0f, 0.68f));
        Button scrimBtn = _gachaPoolModalGo.AddComponent<Button>();
        scrimBtn.transition = Selectable.Transition.None;
        scrimBtn.onClick.AddListener(HideGachaPoolModal);

        GameObject box = MakeGrimoirePanel("PoolBox", _gachaPoolModalGo.transform, GrimoireTheme.GetWoodFrameSprite(), Color.white);
        RectTransform bRt = (RectTransform)box.transform;
        bRt.anchorMin = new Vector2(0.5f, 0.5f);
        bRt.anchorMax = new Vector2(0.5f, 0.5f);
        bRt.pivot = new Vector2(0.5f, 0.5f);
        bRt.anchoredPosition = Vector2.zero;
        bRt.sizeDelta = new Vector2(880f, 576f);
        Button swallow = box.AddComponent<Button>();
        swallow.transition = Selectable.Transition.None;

        GameObject innerPage = MakeGrimoirePanel("InnerPage", box.transform, GrimoireTheme.GetParchmentPageSprite(), Color.white);
        StretchFull(innerPage.transform, new Vector2(-18f, -18f));
        innerPage.GetComponent<Image>().raycastTarget = false;

        _gachaPoolModalTitle = MakeText("PoolTitle", innerPage.transform, Vector2.zero, Vector2.zero, 17, FontStyle.Bold, GrimoireTheme.InkCrimson, TextAnchor.MiddleCenter);
        AnchorTopLeft(_gachaPoolModalTitle.rectTransform, 24f, -10f, 796f, 30f);
        ApplyBestFit(_gachaPoolModalTitle, 11, 17);

        Button closeBtn = MakeButton("ClosePoolBtn", box.transform, Vector2.zero, new Vector2(38f, 38f), Color.white, "", 12, out _, HideGachaPoolModal);
        GrimoireTheme.ApplyCloseIconButton(closeBtn, closeBtn.GetComponent<Image>());
        RectTransform cRt = (RectTransform)closeBtn.transform;
        cRt.anchorMin = new Vector2(1f, 1f);
        cRt.anchorMax = new Vector2(1f, 1f);
        cRt.pivot = new Vector2(0.5f, 0.5f);
        cRt.anchoredPosition = new Vector2(-10f, -10f);

        int[] filterVals = { -1, 0, 1, 2, 3, 4 };
        for (int f = 0; f < 6; f++)
        {
            int fv = filterVals[f];
            Button fBtn = CreateGrimoireWoodButton($"FilterBtn_{f}", innerPage.transform, new Vector2(128f, 30f), "...", 10, GrimoireTheme.BrassGoldBright, () =>
            {
                _gachaPoolFilterTier = fv;
                GameAudioManager.Play(GameSfxCue.UiClick);
                RefreshGachaPoolModal();
            });
            _gachaPoolFilterLbls[f] = fBtn.GetComponentInChildren<Text>();
            ApplyBestFit(_gachaPoolFilterLbls[f], 8, 10);
            AnchorTopLeft((RectTransform)fBtn.transform, 18f + f * 134f, -44f, 128f, 30f);
        }

        GameObject view = MakePanel("PoolScrollView", innerPage.transform, Vector2.zero, Vector2.zero, new Vector2(0f, 1f), Vector2.zero, Vector2.zero, Color.clear);
        AnchorTopLeft((RectTransform)view.transform, 16f, -82f, 800f, 444f);
        view.AddComponent<RectMask2D>();
        _gachaPoolScroll = view.AddComponent<ScrollRect>();
        _gachaPoolScroll.horizontal = false;
        _gachaPoolScroll.vertical = true;
        _gachaPoolScroll.scrollSensitivity = 32f;

        GameObject content = new GameObject("PoolContent", typeof(RectTransform), typeof(VerticalLayoutGroup), typeof(ContentSizeFitter));
        content.transform.SetParent(view.transform, false);
        RectTransform ctRt = (RectTransform)content.transform;
        ctRt.anchorMin = new Vector2(0f, 1f);
        ctRt.anchorMax = new Vector2(1f, 1f);
        ctRt.pivot = new Vector2(0.5f, 1f);
        ctRt.anchoredPosition = Vector2.zero;
        ctRt.sizeDelta = new Vector2(-14f, 0f);

        VerticalLayoutGroup vlg = content.GetComponent<VerticalLayoutGroup>();
        vlg.spacing = 6f;
        vlg.padding = new RectOffset(2, 2, 2, 10);
        vlg.childForceExpandHeight = false;
        vlg.childForceExpandWidth = true;
        content.GetComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;

        Sprite orbSlot = GrimoireTheme.GetSlotRoundGoldSprite();
        Sprite starSp = GrimoireTheme.GetIconLevelStar();
        var all = FishingRodVfxCatalog.AllEffects;
        for (int i = 0; i < all.Length && i < _gachaPoolRows.Length; i++)
        {
            GameObject row = MakeGrimoirePanel($"PoolRow_{i}", content.transform, GrimoireTheme.GetParchmentInsetSprite(), new Color(0.96f, 0.92f, 0.84f, 0.96f));
            row.AddComponent<LayoutElement>().preferredHeight = 52f;
            _gachaPoolRows[i] = row;
            _gachaPoolRowBg[i] = row.GetComponent<Image>();

            GameObject orbBg = MakeGrimoirePanel("Orb", row.transform, orbSlot, Color.white);
            AnchorTopLeft((RectTransform)orbBg.transform, 8f, -6f, 40f, 40f);
            orbBg.GetComponent<Image>().raycastTarget = false;
            GameObject orbStar = MakeSimpleSprite("Star", orbBg.transform, starSp, Color.white);
            StretchFull(orbStar.transform, new Vector2(-10f, -10f));
            _gachaPoolRowOrb[i] = orbStar.GetComponent<Image>();

            _gachaPoolRowTitle[i] = MakeText("Title", row.transform, Vector2.zero, Vector2.zero, 13, FontStyle.Bold, GrimoireTheme.InkPrimary, TextAnchor.MiddleLeft);
            AnchorTopLeft(_gachaPoolRowTitle[i].rectTransform, 56f, -4f, 486f, 22f);
            ApplyBestFit(_gachaPoolRowTitle[i], 9, 13);

            _gachaPoolRowStats[i] = MakeText("Stats", row.transform, Vector2.zero, Vector2.zero, 10, FontStyle.Normal, GrimoireTheme.InkSecondary, TextAnchor.MiddleLeft);
            AnchorTopLeft(_gachaPoolRowStats[i].rectTransform, 56f, -26f, 486f, 20f);
            ApplyBestFit(_gachaPoolRowStats[i], 8, 10);

            _gachaPoolRowRate[i] = MakeText("Rate", row.transform, Vector2.zero, Vector2.zero, 11, FontStyle.Bold, GrimoireTheme.InkGoldAccent, TextAnchor.MiddleRight);
            AnchorTopLeft(_gachaPoolRowRate[i].rectTransform, 548f, -6f, 222f, 40f);
            ApplyBestFit(_gachaPoolRowRate[i], 8, 11);
        }

        GameObject sbGo = MakeGrimoirePanel("PoolScrollbar", innerPage.transform, GrimoireTheme.GetParchmentInsetSprite(), new Color(0.84f, 0.78f, 0.68f, 0.9f));
        AnchorTopLeft((RectTransform)sbGo.transform, 822f, -82f, 12f, 444f);
        GameObject slideArea = new GameObject("SlidingArea", typeof(RectTransform));
        slideArea.transform.SetParent(sbGo.transform, false);
        StretchFull(slideArea.transform, new Vector2(-2f, -4f));
        GameObject handleGo = MakeGrimoirePanel("Handle", slideArea.transform, GrimoireTheme.GetWoodPlaqueSprite(), Color.white);
        StretchFull(handleGo.transform);
        Scrollbar sb = sbGo.AddComponent<Scrollbar>();
        sb.direction = Scrollbar.Direction.BottomToTop;
        sb.handleRect = (RectTransform)handleGo.transform;
        sb.targetGraphic = handleGo.GetComponent<Image>();

        _gachaPoolScroll.content = ctRt;
        _gachaPoolScroll.verticalScrollbar = sb;
        _gachaPoolScroll.verticalScrollbarVisibility = ScrollRect.ScrollbarVisibility.AutoHide;

        _gachaPoolModalGo.SetActive(false);
    }

    private void OpenGachaPoolModal()
    {
        if (_gachaPoolModalGo == null) return;
        if (_gachaRateTooltipGo != null) _gachaRateTooltipGo.SetActive(false);
        RefreshGachaPoolModal();
        _gachaPoolModalGo.transform.SetAsLastSibling();
        _gachaPoolModalGo.SetActive(true);
        if (_gachaPoolScroll != null) _gachaPoolScroll.verticalNormalizedPosition = 1f;
        GameAudioManager.Play(GameSfxCue.UiOpen);
    }

    private void HideGachaPoolModal()
    {
        if (_gachaPoolModalGo != null && _gachaPoolModalGo.activeSelf)
            _gachaPoolModalGo.SetActive(false);
    }

    private void RefreshGachaPoolModal()
    {
        _gachaPoolModalTitle.text = GameLocalization.Tf("ALL {0} ROD VFX REWARDS & DROP RATES", "รายการเอฟเฟคคันเบ็ดทั้งหมด {0} แบบ & โอกาสออก", FishingRodVfxCatalog.AllEffects.Length);
        string[] fltNames =
        {
            GameLocalization.T("All (55)", "ทั้งหมด (55)"),
            GameLocalization.T("T1 Common (12)", "T1 ทั่วไป (12)"),
            GameLocalization.T("T2 Rare (14)", "T2 หายาก (14)"),
            GameLocalization.T("T3 Epic (14)", "T3 มหากาพย์ (14)"),
            GameLocalization.T("T4 Mythic (10)", "T4 ตำนาน (10)"),
            GameLocalization.T("T5 Mystic (5)", "T5 ลึกลับ (5)")
        };
        int[] filterVals = { -1, 0, 1, 2, 3, 4 };
        for (int f = 0; f < 6; f++)
        {
            _gachaPoolFilterLbls[f].text = fltNames[f];
            _gachaPoolFilterLbls[f].color = _gachaPoolFilterTier == filterVals[f] ? new Color(0.56f, 1f, 0.64f, 1f) : GrimoireTheme.BrassGoldBright;
        }

        int totalW = 0;
        var all = FishingRodVfxCatalog.AllEffects;
        for (int i = 0; i < all.Length; i++) totalW += Mathf.Max(1, all[i].gachaWeight);

        for (int i = 0; i < all.Length && i < _gachaPoolRows.Length; i++)
        {
            var sp = all[i];
            bool show = _gachaPoolFilterTier < 0 || sp.recommendedTier == _gachaPoolFilterTier;
            _gachaPoolRows[i].SetActive(show);
            if (!show) continue;

            bool owned = FishingInventoryState.HasRodVfx(sp.vfxId);
            _gachaPoolRowBg[i].color = owned ? new Color(0.98f, 0.95f, 0.84f, 0.98f) : new Color(0.92f, 0.88f, 0.82f, 0.92f);
            _gachaPoolRowOrb[i].color = sp.primaryColor;

            ItemTier mapT = sp.recommendedTier switch { 1 => ItemTier.Rare, 2 => ItemTier.Epic, 3 => ItemTier.Legendary, 4 => ItemTier.Mystic, _ => ItemTier.Normal };
            string ownedTag = owned ? GameLocalization.T("  [OWNED ✓]", "  [มีแล้ว ✓]") : "";
            _gachaPoolRowTitle[i].color = GrimoireTheme.GetInkTierColor(mapT);
            _gachaPoolRowTitle[i].text = $"[{FishingRodVfxCatalog.GetTierDisplayName(sp.recommendedTier)}] {GameLocalization.T(sp.nameEn, sp.nameTh)}{ownedTag}";

            int dropPct = Mathf.RoundToInt((sp.combatDropMultiplier - 1f) * 100f);
            _gachaPoolRowStats[i].text = GameLocalization.Tf(
                "+{0}% Combat Item Drop  •  +{1:0}% Gold  •  +{2:0}% Rare Fish  •  -{3:0}% Wait",
                "เรตดรอปของต่อสู้ +{0}%  •  ราคาปลา +{1:0}%  •  โชคปลาหายาก +{2:0}%  •  รอไว -{3:0}%",
                dropPct, sp.sellGoldBonusPct * 100f, sp.rareFishLuckBonus * 100f, sp.waitReductionBonus * 100f);

            float exactRatePct = (sp.gachaWeight * 100f) / Mathf.Max(1, totalW);
            _gachaPoolRowRate[i].text = GameLocalization.Tf(
                "{0:0.00}% chance\nSalt: +{1} G",
                "โอกาส {0:0.00}%\nซ้ำคืน +{1} G",
                exactRatePct, FishingRodVfxCatalog.GetDuplicateRefundGold(sp.recommendedTier));
        }
    }

    // ------------------------------------------------------------------ Tab 5: Dedicated VFX Book (เหมือนหน้าสมุดสะสมปลา + สวมใส่เอฟเฟค)

    private void BuildVfxBookSpread(Transform spreadParent)
    {
        _vfxBookSpreadGo = MakePanel("VfxBookSpread", spreadParent, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero, Color.clear);
        _vfxBookSpreadGo.GetComponent<Image>().raycastTarget = false;

        // ---- LEFT PAGE: Inspect Active/Selected VFX + Stats + Equip + Collection Milestones ----
        GameObject leftPage = MakePanel("VfxLeft", _vfxBookSpreadGo.transform, Vector2.zero, Vector2.zero, new Vector2(0f, 1f), Vector2.zero, Vector2.zero, Color.clear);
        AnchorTopLeft((RectTransform)leftPage.transform, 20f, -14f, 396f, 546f);
        leftPage.GetComponent<Image>().raycastTarget = false;

        GameObject banGo = MakePanel("VfxBanner", leftPage.transform, Vector2.zero, Vector2.zero, new Vector2(0f, 1f), Vector2.zero, Vector2.zero, Color.white);
        AnchorTopLeft((RectTransform)banGo.transform, 10f, 0f, 376f, 52f);
        _vfxBannerBg = banGo.GetComponent<Image>();
        _vfxBannerBg.sprite = GrimoireTheme.GetBannerWideRedSprite() ?? GrimoireTheme.GetBannerRedSprite();
        _vfxBannerBg.type = Image.Type.Simple;
        _vfxBannerBg.preserveAspect = false;
        _vfxBannerBg.raycastTarget = false;

        _vfxBannerTitle = MakeText("BanTitle", banGo.transform, new Vector2(0f, 4f), new Vector2(256f, 28f), 14, FontStyle.Bold, GrimoireTheme.WaxSealText, TextAnchor.MiddleCenter);
        ApplyBestFit(_vfxBannerTitle, 9, 14);
        UITheme.AddOutline(_vfxBannerTitle.gameObject, new Color(0.14f, 0.03f, 0.02f, 0.92f), 1.1f);

        // Dark Ornamental Stage Showcase Card (Matching Fishpedia Showcase size)
        GameObject stageCard = MakeGrimoirePanel("VfxStageCard", leftPage.transform, GrimoireTheme.GetWoodCardDarkSprite(), Color.white);
        AnchorTopLeft((RectTransform)stageCard.transform, 14f, -58f, 368f, 156f);

        // วงแหวนรูนหมุนจัดกึ่งกลางด้วย anchor/pivot (0.5, 0.5) ไม่ให้เหวี่ยงหลุดกรอบซ้าย!
        GameObject spinAura = MakeSimpleSprite("SpinAura", stageCard.transform, GrimoireTheme.GetRuneSpinnerSprite() ?? GrimoireTheme.GetRadialWheelSprite(), Color.white);
        _vfxPreviewSpinRt = (RectTransform)spinAura.transform;
        _vfxPreviewSpinRt.anchorMin = new Vector2(0.5f, 0.5f);
        _vfxPreviewSpinRt.anchorMax = new Vector2(0.5f, 0.5f);
        _vfxPreviewSpinRt.pivot = new Vector2(0.5f, 0.5f);
        _vfxPreviewSpinRt.anchoredPosition = Vector2.zero;
        _vfxPreviewSpinRt.sizeDelta = new Vector2(126f, 126f);

        GameObject pOrb = MakeGrimoirePanel("StageOrb", stageCard.transform, GrimoireTheme.GetSlotRoundGoldSprite(), Color.white);
        RectTransform pOrbRt = (RectTransform)pOrb.transform;
        pOrbRt.anchorMin = new Vector2(0.5f, 0.5f);
        pOrbRt.anchorMax = new Vector2(0.5f, 0.5f);
        pOrbRt.pivot = new Vector2(0.5f, 0.5f);
        pOrbRt.anchoredPosition = Vector2.zero;
        pOrbRt.sizeDelta = new Vector2(74f, 74f);
        _vfxPreviewOrbBg = pOrb.GetComponent<Image>();
        _vfxPreviewOrbBg.raycastTarget = false;

        GameObject pStar = MakeSimpleSprite("StageStar", pOrb.transform, GrimoireTheme.GetIconLevelStar(), Color.white);
        StretchFull(pStar.transform, new Vector2(-18f, -18f));
        _vfxPreviewOrbStar = pStar.GetComponent<Image>();

        GameObject medalGo = MakeSimpleSprite("VfxMedal", stageCard.transform, GrimoireTheme.GetMedalSprite(0), Color.white);
        AnchorTopLeft((RectTransform)medalGo.transform, 16f, -10f, 26f, 56f);
        _vfxDetailMedalImg = medalGo.GetComponent<Image>();

        GameObject rarPill = MakeGrimoirePanel("RarityPill", leftPage.transform, GrimoireTheme.GetWoodPlaqueSprite(), Color.white);
        AnchorTopLeft((RectTransform)rarPill.transform, 14f, -220f, 166f, 28f);
        _vfxRarityPillText = MakeText("RarTxt", rarPill.transform, Vector2.zero, new Vector2(148f, 20f), 11, FontStyle.Bold, GrimoireTheme.BrassGoldBright, TextAnchor.MiddleCenter);
        ApplyBestFit(_vfxRarityPillText, 8, 11);

        _vfxPreviewShapeMeta = MakeText("ShapeMeta", leftPage.transform, Vector2.zero, Vector2.zero, 11, FontStyle.Bold, GrimoireTheme.InkGoldAccent, TextAnchor.MiddleRight);
        AnchorTopLeft(_vfxPreviewShapeMeta.rectTransform, 184f, -220f, 198f, 28f);
        ApplyBestFit(_vfxPreviewShapeMeta, 8, 11);

        // Stats + Lore Box (รวมค่าพลัง + คำอธิบายไว้ในกรอบครีมเดียวกัน ไม่ให้ฟอนต์ลอยหลุดนอกกรอบ!)
        GameObject statCard = MakeGrimoirePanel("VfxStatCard", leftPage.transform, GrimoireTheme.GetParchmentInsetSprite(), new Color(0.96f, 0.92f, 0.84f, 0.98f));
        AnchorTopLeft((RectTransform)statCard.transform, 14f, -254f, 368f, 144f);
        _vfxBonusStatsText = MakeText("StatsTxt", statCard.transform, Vector2.zero, Vector2.zero, 11, FontStyle.Bold, GrimoireTheme.InkPrimary, TextAnchor.MiddleCenter);
        AnchorTopLeft(_vfxBonusStatsText.rectTransform, 14f, -8f, 340f, 70f);
        ApplyBestFit(_vfxBonusStatsText, 8, 11);

        AddGoldDivider(statCard.transform, 24f, -82f, 320f);

        _vfxDescText = MakeText("VfxLore", statCard.transform, Vector2.zero, Vector2.zero, 11, FontStyle.Italic, GrimoireTheme.InkSecondary, TextAnchor.MiddleCenter);
        AnchorTopLeft(_vfxDescText.rectTransform, 14f, -88f, 340f, 48f);
        ApplyBestFit(_vfxDescText, 8, 11);

        // Equip & Classic Revert Buttons
        _vfxEquipBtn = CreateGrimoireWoodButton("EquipBookVfxBtn", leftPage.transform, new Vector2(216f, 40f), "Equip Effect", 12, GrimoireTheme.BrassGoldBright, () =>
        {
            var all = FishingRodVfxCatalog.AllEffects;
            var sp = all[Mathf.Clamp(_selectedVfxBookIdx, 0, all.Length - 1)];
            bool ok = FishingInventoryState.TrySelectRodVfx(sp.vfxId, out string msg);
            ShowModalFeedback(msg, ok);
            _forceModalRefresh = true;
        });
        _vfxEquipBtnText = _vfxEquipBtn.GetComponentInChildren<Text>();
        AnchorTopLeft((RectTransform)_vfxEquipBtn.transform, 14f, -408f, 216f, 40f);

        _vfxClearBtn = CreateGrimoireWoodButton("ClearBookVfxBtn", leftPage.transform, new Vector2(142f, 40f), "Classic Aura", 11, GrimoireTheme.ParchmentLight, () =>
        {
            FishingInventoryState.TrySelectRodVfx(string.Empty, out string msg);
            ShowModalFeedback(msg, true);
            _forceModalRefresh = true;
        });
        _vfxClearBtnText = _vfxClearBtn.GetComponentInChildren<Text>();
        AnchorTopLeft((RectTransform)_vfxClearBtn.transform, 240f, -408f, 142f, 40f);

        // VFX Collection Milestone Strip (Matching Fishpedia!)
        GameObject msCard = MakeGrimoirePanel("VfxMilestoneCard", leftPage.transform, GrimoireTheme.GetParchmentInsetSprite(), new Color(0.96f, 0.92f, 0.84f, 0.96f));
        AnchorTopLeft((RectTransform)msCard.transform, 14f, -458f, 368f, 76f);
        _vfxMilestoneTitleText = MakeText("VfxMsTitle", msCard.transform, Vector2.zero, Vector2.zero, 12, FontStyle.Bold, GrimoireTheme.InkPrimary, TextAnchor.MiddleLeft);
        AnchorTopLeft(_vfxMilestoneTitleText.rectTransform, 14f, -10f, 238f, 24f);
        ApplyBestFit(_vfxMilestoneTitleText, 8, 12);
        _vfxMilestoneBarFill = CreateCleanGaugeBar("VfxMsTrack", msCard.transform, 14f, -42f, 236f, 16f, new Color(0.38f, 0.78f, 0.34f, 1f));
        _vfxMilestoneBtn = CreateGrimoireWoodButton("ClaimVfxMs", msCard.transform, new Vector2(98f, 40f), "...", 11, GrimoireTheme.WaxSealText, () =>
        {
            int idx = FishingInventoryState.GetNextClaimableVfxMilestoneIndex();
            if (idx >= 0)
            {
                bool ok = FishingInventoryState.TryClaimVfxMilestone(idx, out string msg);
                ShowModalFeedback(msg, ok);
                _forceModalRefresh = true;
            }
        });
        _vfxMilestoneBtnText = _vfxMilestoneBtn.GetComponentInChildren<Text>();
        AnchorTopLeft((RectTransform)_vfxMilestoneBtn.transform, 258f, -18f, 98f, 40f);

        // ---- RIGHT PAGE: Counter + Filter + 50-Slot Collection Grid (4 Columns matching Fishpedia!) ----
        GameObject rightPage = MakePanel("VfxRight", _vfxBookSpreadGo.transform, Vector2.zero, Vector2.zero, new Vector2(0f, 1f), Vector2.zero, Vector2.zero, Color.clear);
        AnchorTopLeft((RectTransform)rightPage.transform, 480f, -14f, 412f, 546f);
        rightPage.GetComponent<Image>().raycastTarget = false;

        _vfxCounterText = MakeText("Counter", rightPage.transform, Vector2.zero, Vector2.zero, 22, FontStyle.Bold, GrimoireTheme.InkGoldAccent, TextAnchor.MiddleLeft);
        AnchorTopLeft(_vfxCounterText.rectTransform, 8f, -4f, 136f, 34f);
        ApplyBestFit(_vfxCounterText, 14, 22);

        _vfxFilterPrefixText = MakeText("FilterLbl", rightPage.transform, Vector2.zero, Vector2.zero, 12, FontStyle.Bold, GrimoireTheme.InkSecondary, TextAnchor.MiddleRight);
        AnchorTopLeft(_vfxFilterPrefixText.rectTransform, 148f, -8f, 92f, 26f);
        ApplyBestFit(_vfxFilterPrefixText, 9, 12);

        Button filterBtn = CreateGrimoireWoodButton("VfxFilterBtn", rightPage.transform, new Vector2(130f, 30f), "ALL", 11, GrimoireTheme.WaxSealText, () =>
        {
            _vfxBookFilterMode = (_vfxBookFilterMode + 1) % 7;
            GameAudioManager.Play(GameSfxCue.UiClick);
            RefreshVfxBookSpread();
        });
        _vfxFilterBtnText = filterBtn.GetComponentInChildren<Text>();
        AnchorTopLeft((RectTransform)filterBtn.transform, 248f, -6f, 130f, 30f);
        ApplyBestFit(_vfxFilterBtnText, 8, 11);

        GameObject gridView = MakePanel("VfxGridView", rightPage.transform, Vector2.zero, Vector2.zero, new Vector2(0f, 1f), Vector2.zero, Vector2.zero, Color.clear);
        AnchorTopLeft((RectTransform)gridView.transform, 2f, -46f, 384f, 492f);
        gridView.AddComponent<RectMask2D>();
        _vfxGridScroll = gridView.AddComponent<ScrollRect>();
        _vfxGridScroll.horizontal = false;
        _vfxGridScroll.vertical = true;
        _vfxGridScroll.scrollSensitivity = 32f;

        GameObject gridRoot = new GameObject("VfxGridContent", typeof(RectTransform), typeof(GridLayoutGroup), typeof(ContentSizeFitter));
        gridRoot.transform.SetParent(gridView.transform, false);
        RectTransform gRt = (RectTransform)gridRoot.transform;
        gRt.anchorMin = new Vector2(0f, 1f);
        gRt.anchorMax = new Vector2(1f, 1f);
        gRt.pivot = new Vector2(0.5f, 1f);
        gRt.anchoredPosition = Vector2.zero;
        gRt.sizeDelta = Vector2.zero;

        GridLayoutGroup glg = gridRoot.GetComponent<GridLayoutGroup>();
        glg.cellSize = new Vector2(86f, 76f);
        glg.spacing = new Vector2(8f, 8f);
        glg.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
        glg.constraintCount = 4;
        glg.padding = new RectOffset(4, 4, 6, 10);
        gridRoot.GetComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;

        Sprite starSp = GrimoireTheme.GetIconLevelStar();
        Sprite lockSp = GrimoireTheme.GetLockSprite(locked: false);
        for (int i = 0; i < FishingRodVfxCatalog.AllEffects.Length && i < _vfxSlotGo.Length; i++)
        {
            int idx = i;
            GameObject tileGo = MakeGrimoirePanel($"VfxBookSlot_{i}", gridRoot.transform, GrimoireTheme.GetSlotBronzeSprite(), Color.white);
            ((RectTransform)tileGo.transform).sizeDelta = new Vector2(86f, 76f);
            _vfxSlotBg[i] = tileGo.GetComponent<Image>();
            _vfxSlotGo[i] = tileGo;

            Button tileBtn = tileGo.AddComponent<Button>();
            tileBtn.onClick.AddListener(() =>
            {
                _selectedVfxBookIdx = idx;
                GameAudioManager.Play(GameSfxCue.UiClick);
                RefreshVfxBookSpread();
            });

            GameObject orbGo = MakeSimpleSprite("VfxOrb", tileGo.transform, starSp, Color.white);
            AnchorTopLeft((RectTransform)orbGo.transform, 19f, -12f, 48f, 48f);
            _vfxSlotOrb[i] = orbGo.GetComponent<Image>();

            GameObject eqStarGo = MakeSimpleSprite("EquipStar", tileGo.transform, starSp, GrimoireTheme.BrassGoldBright);
            RectTransform esRt = (RectTransform)eqStarGo.transform;
            esRt.anchorMin = new Vector2(1f, 0f);
            esRt.anchorMax = new Vector2(1f, 0f);
            esRt.pivot = new Vector2(1f, 0f);
            esRt.anchoredPosition = new Vector2(-5f, 5f);
            esRt.sizeDelta = new Vector2(18f, 18f);
            _vfxSlotEquipStar[i] = eqStarGo.GetComponent<Image>();

            GameObject lkGo = MakeSimpleSprite("LockIcon", tileGo.transform, lockSp, new Color(0.75f, 0.72f, 0.68f, 0.85f));
            AnchorTopLeft((RectTransform)lkGo.transform, 6f, -6f, 18f, 18f);
            _vfxSlotLock[i] = lkGo.GetComponent<Image>();
        }

        GameObject sbGo = MakeGrimoirePanel("VfxScrollbar", rightPage.transform, GrimoireTheme.GetParchmentInsetSprite(), new Color(0.84f, 0.78f, 0.68f, 0.9f));
        AnchorTopLeft((RectTransform)sbGo.transform, 394f, -46f, 12f, 488f);
        GameObject slideArea = new GameObject("SlidingArea", typeof(RectTransform));
        slideArea.transform.SetParent(sbGo.transform, false);
        StretchFull(slideArea.transform, new Vector2(-2f, -4f));
        GameObject handleGo = MakeGrimoirePanel("Handle", slideArea.transform, GrimoireTheme.GetWoodPlaqueSprite(), Color.white);
        StretchFull(handleGo.transform);

        Scrollbar sb = sbGo.AddComponent<Scrollbar>();
        sb.direction = Scrollbar.Direction.BottomToTop;
        sb.handleRect = (RectTransform)handleGo.transform;
        sb.targetGraphic = handleGo.GetComponent<Image>();

        _vfxGridScroll.content = gRt;
        _vfxGridScroll.verticalScrollbar = sb;
        _vfxGridScroll.verticalScrollbarVisibility = ScrollRect.ScrollbarVisibility.AutoHide;

        _vfxBookSpreadGo.SetActive(false);
    }

    private void RefreshVfxBookSpread()
    {
        if (_vfxBookSpreadGo == null) return;

        var all = FishingRodVfxCatalog.AllEffects;
        _selectedVfxBookIdx = Mathf.Clamp(_selectedVfxBookIdx, 0, all.Length - 1);
        FishingRodVfxSpec sel = all[_selectedVfxBookIdx];
        bool owned = FishingInventoryState.HasRodVfx(sel.vfxId);
        string eqId = FishingInventoryState.EquippedRodVfxId ?? string.Empty;
        bool isEquipped = owned && string.Equals(eqId, sel.vfxId, StringComparison.OrdinalIgnoreCase);

        FishRarity rar = FishingRodVfxCatalog.ToDisplayRarity(sel.recommendedTier);
        Color rCol = FishingCatalog.GetRarityColor(rar);

        _vfxBannerBg.color = owned ? Color.Lerp(rCol, Color.white, 0.72f) : new Color(0.76f, 0.72f, 0.70f, 1f);
        _vfxBannerTitle.text = owned
            ? GameLocalization.T(sel.nameEn, sel.nameTh).ToUpperInvariant()
            : GameLocalization.T("??? (LOCKED IN GACHA)", "??? (ยังไม่ปลดล็อก)");

        _vfxDetailMedalImg.sprite = GrimoireTheme.GetMedalSprite(sel.recommendedTier);
        _vfxDetailMedalImg.color = owned ? Color.white : new Color(0.35f, 0.35f, 0.35f, 0.85f);

        _vfxPreviewSpinRt.gameObject.SetActive(owned);
        _vfxPreviewSpinRt.GetComponent<Image>().color = owned ? sel.secondaryColor : Color.clear;
        _vfxPreviewOrbBg.color = owned ? Color.Lerp(Color.white, sel.tipGlowColor, 0.40f) : new Color(0.24f, 0.22f, 0.20f, 0.90f);
        _vfxPreviewOrbStar.color = owned ? sel.primaryColor : new Color(0.10f, 0.10f, 0.10f, 0.88f);

        _vfxRarityPillText.text = FishingRodVfxCatalog.GetTierDisplayName(sel.recommendedTier);
        _vfxRarityPillText.color = Color.Lerp(rCol, Color.white, 0.42f);
        _vfxPreviewShapeMeta.text = GameLocalization.Tf(
            "{0} Trails • {1} Gems • {2} Halos",
            "{0} เกลียวแสง • {1} มณี • {2} วงแหวน",
            sel.trailCount, sel.crystalCount, sel.haloRings);

        int dropBoostPct = Mathf.RoundToInt((sel.combatDropMultiplier - 1f) * 100f);
        _vfxBonusStatsText.text = GameLocalization.Tf(
            "<color=#B32B19><b>★ Combat Item Drop from Fish: +{0}% ({1:0.00}x)</b></color>\nBite Speed +{2:0}% • Calm +{3:0}% • Fish Gold +{4:0}% • Rare Luck +{5:0}%",
            "<color=#B32B19><b>★ เพิ่มเรตดรอปอุปกรณ์/ไอเทมต่อสู้จากปลา: +{0}% ({1:0.00}x)</b></color>\nปลากินไว +{2:0}% • ปลาเชื่อง +{3:0}% • ราคาปลา +{4:0}% • โชคหายาก +{5:0}%",
            dropBoostPct, sel.combatDropMultiplier, sel.waitReductionBonus * 100f, sel.fishCalmBonus * 100f, sel.sellGoldBonusPct * 100f, sel.rareFishLuckBonus * 100f);

        _vfxDescText.text = owned
            ? GameLocalization.T(sel.descEn, sel.descTh)
            : GameLocalization.T("Spin the Rod Gachapon Roulette tab to unlock this effect!", "สุ่มตู้วงล้อกาชาเบ็ดเพื่อปลดล็อกเอฟเฟคนี้มาสวมใส่!");

        _vfxEquipBtn.interactable = owned && !isEquipped;
        _vfxEquipBtnText.color = isEquipped ? new Color(0.65f, 1f, 0.68f, 1f) : (owned ? GrimoireTheme.BrassGoldBright : GrimoireTheme.ParchmentMid);
        _vfxEquipBtnText.text = isEquipped
            ? GameLocalization.T("Equipped ✓", "กำลังสวมใส่อยู่ ✓")
            : (owned ? GameLocalization.T("Equip VFX", "สวมใส่เอฟเฟคนี้") : GameLocalization.T("Locked", "ยังไม่มีเอฟเฟค"));

        bool usingClassic = string.IsNullOrEmpty(eqId);
        _vfxClearBtn.interactable = !usingClassic;
        _vfxClearBtnText.text = usingClassic ? GameLocalization.T("Classic ✓", "แบบเดิม ✓") : GameLocalization.T("Use Classic", "กลับใช้แบบเดิม");

        // Collection Milestone Strip
        int ownedCount = FishingInventoryState.OwnedRodVfxCount;
        int claimIdx = FishingInventoryState.GetNextClaimableVfxMilestoneIndex();
        VfxCollectionMilestoneSpec targetMs = claimIdx >= 0 ? FishingRodVfxCatalog.CollectionMilestones[claimIdx] : null;
        if (targetMs == null)
        {
            for (int m = 0; m < FishingRodVfxCatalog.CollectionMilestones.Length; m++)
            {
                if (!FishingInventoryState.IsVfxMilestoneClaimed(m))
                {
                    targetMs = FishingRodVfxCatalog.CollectionMilestones[m];
                    break;
                }
            }
        }
        if (targetMs != null)
        {
            _vfxMilestoneBarFill.fillAmount = Mathf.Clamp01((float)ownedCount / Mathf.Max(1, targetMs.requiredUnlocked));
            _vfxMilestoneTitleText.text = GameLocalization.Tf(
                "VFX Milestone ({0}/{1}): +{2:N0}G",
                "สะสมครบ ({0}/{1}): +{2:N0}G",
                Mathf.Min(ownedCount, targetMs.requiredUnlocked), targetMs.requiredUnlocked, targetMs.rewardGold);
            bool canClaim = claimIdx >= 0;
            _vfxMilestoneBtn.interactable = canClaim;
            _vfxMilestoneBtnText.color = canClaim ? GrimoireTheme.BrassGoldBright : GrimoireTheme.ParchmentMid;
            _vfxMilestoneBtnText.text = canClaim ? GameLocalization.T("Claim!", "รับรางวัล!") : GameLocalization.Tf("{0} left", "อีก {0}", Mathf.Max(1, targetMs.requiredUnlocked - ownedCount));
        }
        else
        {
            _vfxMilestoneBarFill.fillAmount = 1f;
            _vfxMilestoneTitleText.text = GameLocalization.Tf("All {0} VFX Collected!", "ครบทุกเอฟเฟคทั้ง {0} แบบแล้ว!", all.Length);
            _vfxMilestoneBtn.interactable = false;
            _vfxMilestoneBtnText.color = GrimoireTheme.ParchmentMid;
            _vfxMilestoneBtnText.text = GameLocalization.T("Done ✓", "ครบ ✓");
        }

        // Right Page Counter & 55-Slot Grid
        _vfxCounterText.text = $"{ownedCount} / {all.Length}";
        _vfxFilterPrefixText.text = GameLocalization.T("FILTER", "กรองดู");
        _vfxFilterBtnText.text = _vfxBookFilterMode switch
        {
            1 => GameLocalization.T("OWNED", "มีแล้ว"),
            2 => GameLocalization.T("TIER 1", "ระดับ 1"),
            3 => GameLocalization.T("TIER 2", "ระดับ 2"),
            4 => GameLocalization.T("TIER 3", "ระดับ 3"),
            5 => GameLocalization.T("TIER 4", "ระดับ 4"),
            6 => GameLocalization.T("MYSTIC", "ลึกลับ"),
            _ => GameLocalization.T("ALL (55)", "ทั้งหมด")
        };

        for (int i = 0; i < all.Length && i < _vfxSlotGo.Length; i++)
        {
            var sp = all[i];
            bool rowOwned = FishingInventoryState.HasRodVfx(sp.vfxId);
            bool show = _vfxBookFilterMode switch
            {
                1 => rowOwned,
                2 => sp.recommendedTier == 0,
                3 => sp.recommendedTier == 1,
                4 => sp.recommendedTier == 2,
                5 => sp.recommendedTier == 3,
                6 => sp.recommendedTier == 4,
                _ => true
            };
            _vfxSlotGo[i].SetActive(show);
            if (!show) continue;

            bool rowSel = i == _selectedVfxBookIdx;
            bool rowEq = rowOwned && string.Equals(eqId, sp.vfxId, StringComparison.OrdinalIgnoreCase);

            GrimoireTheme.ApplySliced(_vfxSlotBg[i],
                rowSel ? GrimoireTheme.GetSlotGoldSprite() : GrimoireTheme.GetSlotBronzeSprite(),
                rowSel ? Color.white : (rowOwned ? new Color(0.98f, 0.94f, 0.86f, 1f) : new Color(0.76f, 0.72f, 0.68f, 0.88f)));

            _vfxSlotOrb[i].color = rowOwned ? sp.primaryColor : new Color(0.18f, 0.16f, 0.14f, 0.88f);
            _vfxSlotLock[i].gameObject.SetActive(!rowOwned);
            _vfxSlotEquipStar[i].gameObject.SetActive(rowOwned);
            _vfxSlotEquipStar[i].color = rowEq
                ? GrimoireTheme.BrassGoldBright
                : new Color(0.86f, 0.86f, 0.86f, 0.68f);
        }
    }

    private static void AddHoverTooltipTriggers(GameObject target, Action onEnter, Action onExit)
    {
        if (target == null) return;
        EventTrigger et = target.GetComponent<EventTrigger>();
        if (et == null) et = target.AddComponent<EventTrigger>();

        var enterEntry = new EventTrigger.Entry { eventID = EventTriggerType.PointerEnter };
        enterEntry.callback.AddListener(_ => onEnter?.Invoke());
        et.triggers.Add(enterEntry);

        var exitEntry = new EventTrigger.Entry { eventID = EventTriggerType.PointerExit };
        exitEntry.callback.AddListener(_ => onExit?.Invoke());
        et.triggers.Add(exitEntry);
    }

    private static Sprite GetOrCreateRouletteWheelSprite()
    {
        if (s_rouletteWheelSprite != null) return s_rouletteWheelSprite;

        const int sz = 384;
        var tex = new Texture2D(sz, sz, TextureFormat.RGBA32, false)
        {
            name = "Grimoire_GachaWheel_Proc",
            filterMode = FilterMode.Bilinear,
            wrapMode = TextureWrapMode.Clamp
        };
        var px = new Color[sz * sz];
        float half = (sz - 1) * 0.5f;

        Color[] secColors =
        {
            new Color(0.96f, 0.72f, 0.14f, 1f), // 0: Tier 3 Mythic Gold
            new Color(0.20f, 0.24f, 0.34f, 1f), // 1: Tier 0 Common Slate
            new Color(0.16f, 0.42f, 0.78f, 1f), // 2: Tier 1 Rare Sapphire
            new Color(0.22f, 0.26f, 0.36f, 1f), // 3: Tier 0 Common Slate
            new Color(0.54f, 0.20f, 0.76f, 1f), // 4: Tier 2 Epic Violet
            new Color(0.20f, 0.24f, 0.34f, 1f), // 5: Tier 0 Common Slate
            new Color(0.16f, 0.42f, 0.78f, 1f), // 6: Tier 1 Rare Sapphire
            new Color(0.54f, 0.20f, 0.76f, 1f)  // 7: Tier 2 Epic Violet
        };
        Color brassGold = new Color(0.88f, 0.70f, 0.28f, 1f);
        Color darkSteel = new Color(0.10f, 0.11f, 0.16f, 1f);

        for (int y = 0; y < sz; y++)
        {
            float ny = (y - half) / half;
            for (int x = 0; x < sz; x++)
            {
                float nx = (x - half) / half;
                float r = Mathf.Sqrt(nx * nx + ny * ny);
                if (r > 0.99f)
                {
                    px[y * sz + x] = Color.clear;
                    continue;
                }

                float aa = Mathf.Clamp01((0.99f - r) / 0.018f);
                Color col;
                if (r > 0.90f)
                {
                    // Outer metallic gold rim
                    float shade = 0.75f + 0.25f * Mathf.Clamp01(1f - Mathf.Abs(r - 0.945f) * 20f);
                    col = brassGold * shade;
                }
                else if (r < 0.32f)
                {
                    col = darkSteel;
                }
                else if (r < 0.36f)
                {
                    col = brassGold;
                }
                else
                {
                    // 8 pie wedges clockwise from top (+Y)
                    float cwDeg = ((Mathf.Atan2(nx, ny) * Mathf.Rad2Deg) + 360f) % 360f;
                    float shifted = (cwDeg + 22.5f) % 360f;
                    int sector = Mathf.Clamp(Mathf.FloorToInt(shifted / 45f), 0, 7);
                    float localAng = shifted - sector * 45f;
                    bool onSpoke = localAng < 1.4f || localAng > 43.6f;
                    float grad = Mathf.Lerp(0.76f, 1.12f, Mathf.Clamp01((r - 0.36f) / 0.54f));
                    col = onSpoke ? brassGold : secColors[sector] * grad;
                }
                col.a = aa;
                px[y * sz + x] = col;
            }
        }

        tex.SetPixels(px);
        tex.Apply(false, true);
        s_rouletteWheelSprite = Sprite.Create(tex, new Rect(0, 0, sz, sz), new Vector2(0.5f, 0.5f), 100f);
        return s_rouletteWheelSprite;
    }

    // ------------------------------------------------------------------ Grimoire Widget Helpers

    private void CreatePageRibbonHeader(Transform parent, Sprite bannerSprite, Color tint, string title)
    {
        GameObject wrap = MakePanel("PageHeaderWrap", parent, Vector2.zero, Vector2.zero, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero, Color.clear);
        LayoutElement le = wrap.AddComponent<LayoutElement>();
        le.preferredHeight = 56f;
        wrap.GetComponent<Image>().raycastTarget = false;

        GameObject rib = MakePanel("Ribbon", wrap.transform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(368f, 56f), tint);
        Image ribImg = rib.GetComponent<Image>();
        ribImg.sprite = bannerSprite;
        ribImg.type = Image.Type.Simple;
        ribImg.preserveAspect = false;
        ribImg.raycastTarget = false;

        Text t = MakeText("HeadTxt", rib.transform, new Vector2(0f, 5f), new Vector2(246f, 28f), 14, FontStyle.Bold, GrimoireTheme.WaxSealText, TextAnchor.MiddleCenter);
        ApplyBestFit(t, 10, 14);
        UITheme.AddOutline(t.gameObject, new Color(0.14f, 0.03f, 0.02f, 0.90f), 1.0f);
        t.text = title;

        _dynamicRows.Add(wrap);
    }

    private static Image CreateCleanGaugeBar(string name, Transform parent, float x, float y, float width, float height, Color fillColor)
    {
        GameObject trackGo = MakePanel(name, parent, Vector2.zero, Vector2.zero, new Vector2(0f, 1f), Vector2.zero, Vector2.zero, new Color(0.20f, 0.14f, 0.10f, 0.96f));
        UITheme.ApplySlicedStyle(trackGo.GetComponent<Image>(), new Color(0.20f, 0.14f, 0.10f, 0.96f));
        trackGo.GetComponent<Image>().raycastTarget = false;
        AnchorTopLeft((RectTransform)trackGo.transform, x, y, width, height);

        GameObject inner = MakePanel("Inner", trackGo.transform, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(-4f, -4f), Color.clear);
        inner.GetComponent<Image>().raycastTarget = false;
        return MakeFillImage("Fill", inner.transform, fillColor);
    }

    private GameObject CreateGrimoireCard(Transform parent, float height, Color tint, FishRarity? raritySlot, Sprite iconSprite)
    {
        GameObject card = MakeGrimoirePanel("GrimoireCard", parent, GrimoireTheme.GetParchmentInsetSprite(), tint);
        LayoutElement le = card.AddComponent<LayoutElement>();
        le.preferredHeight = height;

        if (raritySlot.HasValue)
        {
            float slotSz = Mathf.Min(48f, height - 16f);
            float yOff = -(height - slotSz) * 0.5f;
            Sprite boxSp = GrimoireTheme.GetMarketIconBoxSprite(false);
            GameObject iconSlot = MakeGrimoirePanel("IconSlot", card.transform, boxSp != null ? boxSp : GrimoireTheme.GetWoodPlaqueSprite(), Color.white);
            AnchorTopLeft((RectTransform)iconSlot.transform, 10f, yOff, slotSz, slotSz);
            iconSlot.GetComponent<Image>().raycastTarget = false;

            GameObject innerBg = MakePanel("InnerBg", iconSlot.transform, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(-8f, -8f), new Color(0.14f, 0.10f, 0.08f, 0.94f));
            innerBg.GetComponent<Image>().raycastTarget = false;

            if (iconSprite != null)
            {
                GameObject ic = MakeSimpleSprite("Icon", iconSlot.transform, iconSprite, Color.white);
                StretchFull(ic.transform, new Vector2(-8f, -8f));
            }
            else
            {
                Text qMark = MakeText("QMark", iconSlot.transform, Vector2.zero, new Vector2(slotSz - 8f, slotSz - 8f), 20, FontStyle.Bold, GrimoireTheme.BrassGoldBright, TextAnchor.MiddleCenter);
                qMark.text = "?";
            }
        }

        _dynamicRows.Add(card);
        return card;
    }

    private void AddEmptyJournalNote(Transform parent, string msg)
    {
        GameObject note = CreateGrimoireCard(parent, 130f, new Color(0.96f, 0.92f, 0.84f, 0.96f), raritySlot: null, iconSprite: null);
        Text txt = MakeText("EmptyTxt", note.transform, Vector2.zero, Vector2.zero, 13, FontStyle.Italic, GrimoireTheme.InkSecondary, TextAnchor.MiddleCenter);
        AnchorTopLeft(txt.rectTransform, 18f, -14f, 344f, 102f);
        ApplyBestFit(txt, 10, 13);
        txt.text = msg;
    }

    private Button CreateGrimoireWoodButton(string name, Transform parent, Vector2 size, string label, int fontSize, Color labelColor, Action onClick)
    {
        Button btn = MakeButton(name, parent, Vector2.zero, size, Color.white, label, fontSize, out Text lbl, onClick);
        GrimoireTheme.ApplySpriteSwapWoodButton(btn, btn.GetComponent<Image>());
        lbl.color = labelColor;
        ApplyBestFit(lbl, Mathf.Max(8, fontSize - 4), fontSize);
        return btn;
    }

    private static void AddGoldDivider(Transform parent, float x, float y, float width)
    {
        Sprite div = GrimoireTheme.GetDividerGoldSprite() ?? GrimoireTheme.GetParchmentDividerSprite();
        GameObject go = MakeSimpleSprite("GoldDivider", parent, div, Color.white);
        go.GetComponent<Image>().preserveAspect = false;
        AnchorTopLeft((RectTransform)go.transform, x, y, width, 10f);
    }

    // ------------------------------------------------------------------ Base UI Primitives

    private static GameObject MakePanel(string name, Transform parent, Vector2 anchorMin, Vector2 anchorMax, Vector2 pivot, Vector2 pos, Vector2 size, Color color)
    {
        GameObject go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        go.transform.SetParent(parent, false);
        RectTransform rt = (RectTransform)go.transform;
        rt.anchorMin = anchorMin;
        rt.anchorMax = anchorMax;
        rt.pivot = pivot;
        rt.anchoredPosition = pos;
        rt.sizeDelta = size;
        go.GetComponent<Image>().color = color;
        return go;
    }

    private static GameObject MakeGrimoirePanel(string name, Transform parent, Sprite sprite, Color tint)
    {
        GameObject go = MakePanel(name, parent, Vector2.zero, Vector2.zero, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero, tint);
        GrimoireTheme.ApplySliced(go.GetComponent<Image>(), sprite, tint);
        return go;
    }

    private static GameObject MakeSimpleSprite(string name, Transform parent, Sprite sprite, Color tint)
    {
        GameObject go = MakePanel(name, parent, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero, tint);
        Image img = go.GetComponent<Image>();
        img.sprite = sprite;
        img.type = Image.Type.Simple;
        img.preserveAspect = true;
        img.raycastTarget = false;
        return go;
    }

    private Text MakeText(string name, Transform parent, Vector2 pos, Vector2 size, int fontSize, FontStyle style, Color color, TextAnchor align)
    {
        GameObject go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
        go.transform.SetParent(parent, false);
        RectTransform rt = (RectTransform)go.transform;
        rt.anchoredPosition = pos;
        rt.sizeDelta = size;
        Text t = go.GetComponent<Text>();
        t.font = _font;
        t.fontSize = fontSize;
        t.fontStyle = style;
        t.color = color;
        t.alignment = align;
        t.supportRichText = true;
        t.raycastTarget = false;
        GameLocalization.EnsureThaiVerticalSafe(t);
        return t;
    }

    private Button MakeButton(string name, Transform parent, Vector2 pos, Vector2 size, Color bgColor, string label, int fontSize, out Text labelText, Action onClick)
    {
        GameObject go = MakePanel(name, parent, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), pos, size, bgColor);
        Button btn = go.AddComponent<Button>();
        if (onClick != null) btn.onClick.AddListener(() => onClick());
        labelText = MakeText("Label", go.transform, Vector2.zero, size - new Vector2(8f, 4f), fontSize, FontStyle.Bold, Color.white, TextAnchor.MiddleCenter);
        labelText.text = label;
        return btn;
    }

    private static Image MakeFillImage(string name, Transform parent, Color color)
    {
        GameObject go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        go.transform.SetParent(parent, false);
        RectTransform rt = (RectTransform)go.transform;
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.sizeDelta = Vector2.zero;
        Image img = go.GetComponent<Image>();
        img.sprite = UITheme.GetFillSprite();
        img.color = color;
        img.type = Image.Type.Filled;
        img.fillMethod = Image.FillMethod.Horizontal;
        img.fillAmount = 1f;
        img.raycastTarget = false;
        return img;
    }

    private static Image MakeVerticalFillImage(string name, Transform parent, Color color)
    {
        Image img = MakeFillImage(name, parent, color);
        img.fillMethod = Image.FillMethod.Vertical;
        img.fillOrigin = 0;
        return img;
    }

    private static void DisableAllRaycastsRecursive(GameObject root)
    {
        if (root == null) return;
        foreach (Graphic g in root.GetComponentsInChildren<Graphic>(true))
        {
            if (g != null) g.raycastTarget = false;
        }
    }

    private static void StretchFull(Transform t, Vector2 sizeDelta = default)
    {
        RectTransform rt = (RectTransform)t;
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.anchoredPosition = Vector2.zero;
        rt.sizeDelta = sizeDelta;
    }

    private static void ApplyBestFit(Text t, int minSize, int maxSize)
    {
        if (t == null) return;
        t.resizeTextForBestFit = true;
        t.resizeTextMinSize = minSize;
        t.resizeTextMaxSize = maxSize;
    }

    private static void AnchorTopLeft(RectTransform rt, float x, float y, float w, float h)
    {
        rt.anchorMin = new Vector2(0f, 1f);
        rt.anchorMax = new Vector2(0f, 1f);
        rt.pivot = new Vector2(0f, 1f);
        rt.anchoredPosition = new Vector2(x, y);
        rt.sizeDelta = new Vector2(w, h);
    }
}
