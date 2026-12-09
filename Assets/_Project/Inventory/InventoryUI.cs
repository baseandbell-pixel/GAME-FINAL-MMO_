using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

/// <summary>
/// สมุดบันทึกนักผจญภัย (Illuminated Open Grimoire Tome) สำหรับปุ่ม [I / Tab]:
///   - ปกหนังเย็บขอบทอง + หน้ากระดาษพาร์ชเมนต์อบอุ่น 2 หน้ากางออกพร้อมสันเงาพับกลาง + ที่คั่นริบบิ้นแดง/เขียวด้านซ้าย
///   - หน้าซ้าย: ชื่อ/เลเวล/แถบ EXP + พรีวิวตัวละคร 3D แบบเรียลไทม์ (RenderTexture โชว์ตัวละครและดาบจริง ลากเมาส์หมุนได้ 360°)
///     ขนาบข้างด้วยช่องสวมใส่อุปกรณ์จริง 4 ช่อง (Sword, Shield, Armor, Pants) + แถบ HP/Stamina + สเตตัสรวม + ปุ่ม [+] อัปเกรดสเตตัส
///   - หน้าขวา: ตารางกระเป๋า 48 ช่องแบบเลื่อนได้ (Page 1/2, ซ่อนของที่ใส่อยู่, ลากวางสลับช่อง/ใส่อุปกรณ์/ลากลง Hotbar 2-7 ได้)
///     พร้อมการ์ดรายละเอียดไอเทมและปุ่ม Use / Equip / Lock / Drop
///   - พลิกไปหน้า Item Guide (Compendium) และสลับไป World Map [M] ได้จากที่คั่นริบบิ้นด้านซ้ายของสมุด
/// </summary>
public class InventoryUI : MonoBehaviour
{
    public enum HubTab
    {
        Character = 0,
        Blacksmith = 1,
        Compendium = 2,
        QuestJournal = 5,
        WorldMap = 3,
        SystemMenu = 4
    }

    public enum CompendiumCategory
    {
        All = 0,
        Weapons = 1,
        Shields = 2,
        Armor = 3,
        Pants = 4,
        Consumables = 5
    }

    public static InventoryUI Instance { get; private set; }

    private const int Columns = 6;
    private const float SlotSize = 68f;
    private const float SlotGap = 6f;
    private const float BookWidth = 1320f;
    private const float BookHeight = 760f;
    private const float PageWidth = 480f;
    private const float PageHeight = 602f;

    public bool IsOpen => _open;
    public bool IsBlacksmithTabActive => _activeTab == HubTab.Blacksmith;
    public bool IsCompendiumTabActive => _activeTab == HubTab.Compendium;
    public bool IsWorldMapTabActive => _activeTab == HubTab.WorldMap;
    public bool IsSystemMenuTabActive => _open && _activeTab == HubTab.SystemMenu;
    public int SelectedSlotIndex => _selected;
    public int EnhanceTargetSlotIndex => _enhanceTargetSlot;
    public IReadOnlyList<int> SelectedFodderIndices => _fodderSlots;
    public string HeaderStatsText => _headerStatsText != null ? _headerStatsText.text : string.Empty;
    public string LastEnhanceFeedback => string.Empty;
    public int DisplayedGridSlotCount => _slotBorders != null ? _slotBorders.Length : 0;
    public int ActiveDragInventorySlotIndex => _draggingFromIndex;

    public int VisibleBagItemCount
    {
        get
        {
            if (_inv == null) return 0;
            int n = 0;
            for (int i = 0; i < _inv.Slots.Count; i++)
            {
                if (!_inv.Slots[i].IsEmpty && !_inv.IsSlotEquipped(i)) n++;
            }
            return n;
        }
    }

    private InventoryManager _inv;
    private GameObject _panel;       // Fullscreen desk scrim + book root
    private GameObject _bookRoot;    // Open leather book container (for open animation)
    private CharacterPreviewRig _previewRig;
    private HubTab _activeTab = HubTab.Character;

    // ที่คั่นหนังสือริบบิ้นด้านซ้ายของสมุด (Bookmark Tabs)
    private Text _mainGrimoireTitleText;
    private RectTransform _tabCharRect;
    private Image _tabCharacterBg;
    private Text _tabCharacterText;
    private RectTransform _tabCompRect;
    private Image _tabCompendiumBg;
    private Text _tabCompendiumText;
    private RectTransform _tabQuestRect;
    private Image _tabQuestBg;
    private Text _tabQuestText;
    private RectTransform _tabMapRect;
    private Image _tabMapBg;
    private Text _tabMapText;
    private RectTransform _tabSysRect;
    private Image _tabSysBg;
    private Text _tabSysText;
    private Text _headerStatsText;
    private Text _headerGoldText;

    // 5 โหมดหน้ากระดาษ (Character & Bag | Item Compendium | Quest Journal | World Map Atlas | System & Settings)
    private GameObject _charLeftPageContent;
    private GameObject _bagRightPageContent;
    private GameObject _compLeftPageContent;
    private GameObject _compRightPageContent;
    private GrimoireQuestJournalView _questJournalView;
    private GrimoireWorldMapView _worldMapView;
    private GrimoireSystemMenuView _systemMenuView;

    // หน้าซ้าย: ข้อมูลตัวละคร + พรีวิว 3D + แถบพลัง + สเตตัส
    private Text _charNameText;
    private Text _charLevelText;
    private Image _expBarFill;
    private Text _expBarText;
    private RawImage _previewRawImage;
    private Image _hpBarFill;
    private Text _hpBarText;
    private Image _staBarFill;
    private Text _staBarText;
    private Text _totalStatsText;
    private Text _statPointsText;

    // หน้าขวา: ตารางกระเป๋า 48 ช่อง + ฟิลเตอร์หมวดหมู่ + รายละเอียดไอเทมที่เลือก
    private enum BagFilterMode { All = 0, Weapons = 1, Armor = 2, Consumables = 3 }
    private BagFilterMode _bagFilter = BagFilterMode.All;
    private readonly Image[] _bagFilterRings = new Image[4];
    private Text _bagTitleText;
    private ScrollRect _bagScrollRect;
    private Image _page1BtnBg;
    private Text _page1BtnText;
    private Image _page2BtnBg;
    private Text _page2BtnText;
    private Image[] _slotBorders;
    private Image[] _slotBgs;
    private Image[] _slotIcons;
    private GameObject[] _slotClassLockOverlays;
    private Text[] _slotLabels;
    private Text[] _slotQtyLabels;
    private int[] _visibleToRealSlot;

    private Text _detailTitleText;
    private Text _detailBodyText;
    private Image _detailRarityBar;
    private Button _useBtn, _equipBtn, _lockBtn, _dropBtn;
    private Text _equipBtnText;
    private Text _lockBtnText;

    // หน้าต่างยืนยันก่อนทิ้งของมีค่า (Rare / Epic / Legendary หรือตีบวก +1 ขึ้นไป) ป้องกันกดพลาด
    private GameObject _dropConfirmOverlay;
    private Text _dropConfirmBodyText;
    private int _pendingDropSlotIndex = -1;

    // ช่องสวมใส่อุปกรณ์ 4 ช่องขนาบซ้าย-ขวาของโมเดล 3D
    private class EquipSlotWidget
    {
        public EquipmentSlotType slotType;
        public Image border;
        public Image bg;
        public Image iconRarityOverlay;
        public Image icon;
        public Text nameText;
        public Text statText;
        public Button unequipBtn;
    }
    private readonly EquipSlotWidget[] _equipWidgets = new EquipSlotWidget[4];

    // แถวอัปเกรดสเตตัส 4 ค่า (STR / VIT / END / AGI)
    private class StatAllocWidget
    {
        public PlayerStatType statType;
        public string shortName;
        public string effectDesc;
        public Text labelText;
        public Text costText;
        public Text valueText;
        public Button plusBtn;
    }
    private readonly StatAllocWidget[] _statWidgets = new StatAllocWidget[4];

    // หน้าสารานุกรมไอเทม (Item Compendium Spread)
    private CompendiumCategory _compCategory = CompendiumCategory.All;
    private readonly Image[] _compCatBgs = new Image[6];
    private readonly Text[] _compCatTexts = new Text[6];
    private Transform _compListContent;
    private readonly List<GameObject> _compEntryObjects = new List<GameObject>();
    private string _selectedCompItemId;
    private Image _compDetailBorder;
    private Image _compDetailIcon;
    private Text _compDetailTitle;
    private Text _compDetailSubtitle;
    private Text _compDetailUsage;
    private Text _compDetailStats;

    // คงไว้เพื่อความเข้ากันได้ของ API เดิม
    private int _enhanceTargetSlot = -1;
    private readonly List<int> _fodderSlots = new List<int>();

    // Hover Tooltip สไตล์แผ่นพาร์ชเมนต์
    private RectTransform _tooltipRect;
    private Image _tooltipBorder;
    private Text _tooltipTitle;
    private Text _tooltipBody;
    private int _hoveredCellIndex = -1;

    // Drag & Drop Ghost Icon
    private int _draggingFromIndex = -1;
    private GameObject _dragGhostObj;
    private RectTransform _dragGhostRect;
    private Image _dragGhostBorder;
    private Image _dragGhostIcon;

    private int _selected = -1;
    private bool _open;
    private Font _font;

    public static InventoryUI Create(InventoryManager inv)
    {
        var go = new GameObject("InventoryUI");
        var ui = go.AddComponent<InventoryUI>();
        ui.Init(inv);
        return ui;
    }

    // ------------------------------------------------------------------ สร้างโครงสร้างสมุด Grimoire 2 หน้า

    private void Init(InventoryManager inv)
    {
        Instance = this;
        _inv = inv;
        _font = UITheme.GetFont();
        EnsureEventSystem();

        _previewRig = CharacterPreviewRig.Create(transform);

        var canvasGo = new GameObject("Canvas");
        canvasGo.transform.SetParent(transform, false);
        UITheme.ConfigureCanvas(canvasGo, UISortOrder.InventoryModal, addRaycaster: true);

        // ฉากหลัง Desk Scrim สีเข้มอุ่นเต็มจอ (ไม่ทับ Hotbar เพราะ Hotbar อยู่ที่ UISortOrder.HotbarOverlay = 56)
        var scrim = MakeImage(canvasGo.transform, "GrimoireDeskScrim", GrimoireTheme.DeskScrim);
        _panel = scrim.gameObject;
        FillWithPadding(scrim.rectTransform, 0f);

        // ============================================================
        // แถบหัวด้านบนเหนือตัวสมุด (จัดแนวตรงกับ bookRt ที่ x = 18f, ไม่ชน HUD มุมขวาบน)
        // ============================================================
        var topBar = new GameObject("GrimoireTopBar", typeof(RectTransform));
        topBar.transform.SetParent(scrim.transform, false);
        var topRt = (RectTransform)topBar.transform;
        topRt.anchorMin = topRt.anchorMax = topRt.pivot = new Vector2(0.5f, 0.5f);
        topRt.anchoredPosition = new Vector2(18f, BookHeight * 0.5f + 54f);
        topRt.sizeDelta = new Vector2(BookWidth, 46f);

        var emblem = MakeImage(topRt, "BookEmblem", Color.white);
        Sprite bookIcon = GrimoireTheme.GetIconBook();
        emblem.sprite = bookIcon != null ? bookIcon : HudIcons.GetSprite("scroll");
        emblem.preserveAspect = true;
        emblem.raycastTarget = false;
        Place(emblem.rectTransform, 6f, 3f, 40f, 40f);

        _mainGrimoireTitleText = MakeLabel(topRt, "GrimoireTitle", GameLocalization.T("ADVENTURER'S GRIMOIRE", "คัมภีร์นักผจญภัย"), 22, FontStyle.Bold, TextAnchor.MiddleLeft,
            GrimoireTheme.BrassGoldBright, 56f, 4f, 440f, 38f);
        GameLocalization.EnsureThaiVerticalSafe(_mainGrimoireTitleText);
        UITheme.AddOutline(_mainGrimoireTitleText.gameObject, new Color(0.06f, 0.04f, 0.02f, 0.9f), 1.2f);

        // คง _headerStatsText ไว้เพื่อความเข้ากันได้ของ API/Test แต่ซ่อนไม่ให้แสดง Gold & Level ซ้ำซ้อนบนแถบหัว
        _headerStatsText = MakeLabel(topRt, "HeaderStats", "", 13, FontStyle.Bold, TextAnchor.MiddleRight,
            Color.clear, 468f, 6f, 510f, 34f);

        // ถุงเหรียญทอง (Gold Coin Pill — แสดงจุดเดียวไม่ซ้ำซ้อน)
        var goldPill = MakeImage(topRt, "GoldPouchPill", Color.white);
        GrimoireTheme.ApplySliced(goldPill, GrimoireTheme.GetBtnWoodNormal(), Color.white);
        goldPill.raycastTarget = false;
        Place(goldPill.rectTransform, 1052f, 4f, 198f, 38f);

        var coinIcon = MakeImage(goldPill.transform, "CoinBagIcon", Color.white);
        Sprite goldIcon = GrimoireTheme.GetIconCoinGold();
        if (goldIcon == null) goldIcon = GrimoireTheme.GetIconGoldBag();
        coinIcon.sprite = goldIcon != null ? goldIcon : HudIcons.GetSprite("circle");
        coinIcon.preserveAspect = true;
        coinIcon.raycastTarget = false;
        Place(coinIcon.rectTransform, 10f, 5f, 28f, 28f);

        _headerGoldText = MakeLabel(goldPill.transform, "GoldAmount", "0 G", 15, FontStyle.Bold, TextAnchor.MiddleRight,
            GrimoireTheme.BrassGoldBright, 44f, 4f, 140f, 30f);
        UITheme.AddOutline(_headerGoldText.gameObject);

        // ปุ่มวงกลมปิดสมุด X [I / Esc] (Normal ทอง / Hover แดง จากชุดที่ 2)
        var closeImg = MakeImage(topRt, "CloseBtn", Color.white);
        Place(closeImg.rectTransform, 1264f, 0f, 46f, 46f);
        var closeBtn = closeImg.gameObject.AddComponent<Button>();
        GrimoireTheme.ApplyCloseIconButton(closeBtn, closeImg);
        closeBtn.onClick.AddListener(() => SetOpen(false));

        // ============================================================
        // ตัวสมุดปกหนังเปิดกาง 2 หน้า (1320 x 760 ยกขึ้น +22px เพื่อเว้นที่ Hotbar ล่าง)
        // ============================================================
        var bookGo = new GameObject("OpenGrimoireBook", typeof(RectTransform));
        bookGo.transform.SetParent(scrim.transform, false);
        _bookRoot = bookGo;
        var bookRt = (RectTransform)bookGo.transform;
        bookRt.anchorMin = bookRt.anchorMax = bookRt.pivot = new Vector2(0.5f, 0.5f);
        bookRt.anchoredPosition = new Vector2(18f, 22f);
        bookRt.sizeDelta = new Vector2(BookWidth, BookHeight);

        // ที่คั่นริบบิ้นยื่นออกขอบซ้ายของสมุด (5 แท็บ: Role & Bag | Item Guide | Quests | World Map | Settings)
        BuildLeftBookmarkRibbon(bookRt, "TabCharacter", GameLocalization.T("Role & Bag", "กระเป๋า"), 86f, true,
            () => SetActiveTab(HubTab.Character), out _tabCharRect, out _tabCharacterBg, out _tabCharacterText);
        BuildLeftBookmarkRibbon(bookRt, "TabCompendium", GameLocalization.T("Item Guide", "คู่มือไอเทม"), 156f, false,
            () => SetActiveTab(HubTab.Compendium), out _tabCompRect, out _tabCompendiumBg, out _tabCompendiumText);
        BuildLeftBookmarkRibbon(bookRt, "TabQuestJournal", GameLocalization.T("Quests", "ภารกิจ"), 226f, false,
            () => SetActiveTab(HubTab.QuestJournal), out _tabQuestRect, out _tabQuestBg, out _tabQuestText);
        BuildLeftBookmarkRibbon(bookRt, "TabWorldMap", GameLocalization.T("World Map", "แผนที่โลก"), 296f, false,
            () => SetActiveTab(HubTab.WorldMap), out _tabMapRect, out _tabMapBg, out _tabMapText);
        BuildLeftBookmarkRibbon(bookRt, "TabSystemMenu", GameLocalization.T("Settings", "ตั้งค่า"), 366f, false,
            () => SetActiveTab(HubTab.SystemMenu), out _tabSysRect, out _tabSysBg, out _tabSysText);

        // ฐานสมุดเปิดหน้าคู่แบบวาดมือจริง (OpenBookBase จากชุดที่ 5: ปกหนัง+สันเย็บ+กรอบลายทองในชิ้นเดียว)
        Sprite openBookSp = GrimoireTheme.GetOpenBookBaseSprite();
        RectTransform leftPageRt;
        RectTransform rightPageRt;

        if (openBookSp != null)
        {
            var bookBaseImg = MakeImage(bookRt, "OpenBookBase", Color.white);
            bookBaseImg.sprite = openBookSp;
            bookBaseImg.type = Image.Type.Simple;
            bookBaseImg.raycastTarget = true;
            UITheme.AddShadow(bookBaseImg.gameObject, 6f);
            FillWithPadding(bookBaseImg.rectTransform, 0f);

            // วางพื้นที่เนื้อหาซ้าย-ขวา (480 x 602) ให้อยู่ภายในเส้นกรอบทองประดับมุมของ OpenBookBase อย่างแม่นยำ 100%
            var lpGo = new GameObject("LeftParchmentPage", typeof(RectTransform));
            lpGo.transform.SetParent(bookRt, false);
            leftPageRt = (RectTransform)lpGo.transform;
            Place(leftPageRt, 132f, 56f, PageWidth, PageHeight);

            var rpGo = new GameObject("RightParchmentPage", typeof(RectTransform));
            rpGo.transform.SetParent(bookRt, false);
            rightPageRt = (RectTransform)rpGo.transform;
            Place(rightPageRt, 708f, 56f, PageWidth, PageHeight);
        }
        else
        {
            var coverImg = MakeImage(bookRt, "LeatherCover", Color.white);
            GrimoireTheme.ApplySliced(coverImg, GrimoireTheme.GetLeatherCoverSprite(), Color.white);
            coverImg.raycastTarget = true;
            UITheme.AddShadow(coverImg.gameObject, 6f);
            FillWithPadding(coverImg.rectTransform, 0f);

            var leftPage = MakeImage(bookRt, "LeftParchmentPage", Color.white);
            GrimoireTheme.ApplySliced(leftPage, GrimoireTheme.GetParchmentPageSprite(), Color.white);
            leftPage.raycastTarget = false;
            Place(leftPage.rectTransform, 132f, 56f, PageWidth, PageHeight);
            leftPageRt = leftPage.rectTransform;

            var rightPage = MakeImage(bookRt, "RightParchmentPage", Color.white);
            GrimoireTheme.ApplySliced(rightPage, GrimoireTheme.GetParchmentPageSprite(), Color.white);
            rightPage.raycastTarget = false;
            Place(rightPage.rectTransform, 708f, 56f, PageWidth, PageHeight);
            rightPageRt = rightPage.rectTransform;

            var spineShadow = MakeImage(bookRt, "CenterSpineShadow", Color.white);
            spineShadow.sprite = GrimoireTheme.GetBookSpineShadowSprite();
            spineShadow.raycastTarget = false;
            var spRt = spineShadow.rectTransform;
            spRt.anchorMin = spRt.anchorMax = spRt.pivot = new Vector2(0.5f, 0.5f);
            spRt.anchoredPosition = Vector2.zero;
            spRt.sizeDelta = new Vector2(58f, PageHeight + 48f);
        }

        // ============================================================
        // สร้างเนื้อหาทั้ง 5 หน้าคู่ (Role & Bag | Item Compendium | Quest Journal | World Map Atlas | System & Settings)
        // ============================================================
        BuildCharacterLeftPage(leftPageRt);
        BuildBagRightPage(rightPageRt);
        BuildCompendiumSpread(leftPageRt, rightPageRt);
        _questJournalView = GrimoireQuestJournalView.Create(leftPageRt, rightPageRt, _font, () => SetActiveTab(HubTab.WorldMap));
        _worldMapView = GrimoireWorldMapView.Create(bookRt, _font);
        _systemMenuView = GrimoireSystemMenuView.Create(leftPageRt, rightPageRt, _font, () => SetOpen(false));

        // ============================================================
        // HOVER TOOLTIP & DRAG GHOST
        // ============================================================
        BuildTooltipAndDragGhost(scrim.transform);

        ApplyActiveTabVisuals();
        _panel.SetActive(false);
        _inv.Changed += Refresh;
        GameLocalization.LanguageChanged += OnGrimoireLanguageChanged;
        OnGrimoireLanguageChanged();
        Debug.Log("[InventoryUI] Illuminated Open Grimoire Tome built (1320x760, 5 Spreads, Live EN/TH Localization).");
    }

    private void OnGrimoireLanguageChanged()
    {
        if (_mainGrimoireTitleText != null)
            _mainGrimoireTitleText.text = GameLocalization.T("ADVENTURER'S GRIMOIRE", "คัมภีร์นักผจญภัย");
        if (_tabCharacterText != null) _tabCharacterText.text = GameLocalization.T("Role & Bag", "กระเป๋า");
        if (_tabCompendiumText != null) _tabCompendiumText.text = GameLocalization.T("Item Guide", "คู่มือไอเทม");
        if (_tabQuestText != null) _tabQuestText.text = GameLocalization.T("Quests", "ภารกิจ");
        if (_tabMapText != null) _tabMapText.text = GameLocalization.T("World Map", "แผนที่โลก");
        if (_tabSysText != null) _tabSysText.text = GameLocalization.T("Settings", "ตั้งค่า");

        if (_charLeftPageContent != null)
        {
            SetChildLabelText(_charLeftPageContent.transform, "AllocTitle", GameLocalization.T("ATTRIBUTES & UPGRADE", "ค่าสถานะและการอัปเกรด"));
            if (_equipWidgets != null)
            {
                for (int i = 0; i < _equipWidgets.Length; i++)
                {
                    if (_equipWidgets[i] == null) continue;
                    SetChildLabelText(_equipWidgets[i].border.transform, "SlotHeader", GameLocalization.SlotName(_equipWidgets[i].slotType).ToUpperInvariant());
                    if (_equipWidgets[i].unequipBtn != null)
                        SetChildLabelText(_equipWidgets[i].unequipBtn.transform, "Text", GameLocalization.T("Remove", "ถอด"));
                }
            }
        }

        if (_bagRightPageContent != null)
        {
            SetChildLabelText(_bagRightPageContent.transform, "BagSortBtn/Text", GameLocalization.T("Sort", "เรียง"));
            if (_page1BtnText != null) _page1BtnText.text = GameLocalization.T("Page 1", "หน้า 1");
            if (_page2BtnText != null) _page2BtnText.text = GameLocalization.T("Page 2", "หน้า 2");
            SetChildLabelText(_bagRightPageContent.transform, "BagFilterLbl_0", GameLocalization.T("All", "ทั้งหมด"));
            SetChildLabelText(_bagRightPageContent.transform, "BagFilterLbl_1", GameLocalization.T("Weapons", "อาวุธ"));
            SetChildLabelText(_bagRightPageContent.transform, "BagFilterLbl_2", GameLocalization.T("Armor", "เกราะ"));
            SetChildLabelText(_bagRightPageContent.transform, "BagFilterLbl_3", GameLocalization.T("Potions", "ยา"));
            if (_useBtn != null) SetChildLabelText(_useBtn.transform, "Text", GameLocalization.T("Use", "ใช้งาน"));
            if (_dropBtn != null) SetChildLabelText(_dropBtn.transform, "Text", GameLocalization.T("Drop", "ทิ้ง"));
        }

        if (_compLeftPageContent != null)
        {
            SetChildLabelText(_compLeftPageContent.transform, "CompTitle", GameLocalization.T("ITEM COMPENDIUM", "คู่มือไอเทม"));
            SetChildLabelText(_compLeftPageContent.transform, "CompSub", GameLocalization.T("Gear stats, rarities & combat tips", "ค่าสถานะ ระดับความหายาก และคำแนะนำ"));
            string[] catLabels =
            {
                GameLocalization.T("All Items", "ทั้งหมด"),
                GameLocalization.T("Weapons", "อาวุธ"),
                GameLocalization.T("Shields", "โล่"),
                GameLocalization.T("Armor", "ชุดเกราะ"),
                GameLocalization.T("Greaves", "กางเกงเกราะ"),
                GameLocalization.T("Consumables", "ของกดใช้")
            };
            for (int i = 0; i < catLabels.Length; i++)
                SetChildLabelText(_compLeftPageContent.transform, $"CompCat_{i}/Text", catLabels[i]);
        }

        if (_compRightPageContent != null)
        {
            SetChildLabelText(_compRightPageContent.transform, "UsageHeader", GameLocalization.T("HOW IT WORKS & USAGE GUIDE", "วิธีใช้งานและคำแนะนำ"));
            SetChildLabelText(_compRightPageContent.transform, "StatsHeader", GameLocalization.T("FULL STAT BREAKDOWN", "รายละเอียดค่าสถานะทั้งหมด"));
        }

        if (_dropConfirmOverlay != null)
        {
            SetChildLabelText(_dropConfirmOverlay.transform, "DropConfirmFrame/Parchment/Title", GameLocalization.T("CONFIRM DROP VALUABLE ITEM", "ยืนยันการทิ้งไอเทมมีค่า"));
            SetChildLabelText(_dropConfirmOverlay.transform, "DropConfirmFrame/Parchment/CancelDropBtn/Text", GameLocalization.T("Cancel", "ยกเลิก"));
            SetChildLabelText(_dropConfirmOverlay.transform, "DropConfirmFrame/Parchment/ConfirmDropBtn/Text", GameLocalization.T("Drop Item", "ยืนยันทิ้ง"));
        }

        if (_open) Refresh();
    }

    private static void SetChildLabelText(Transform parent, string path, string text)
    {
        if (parent == null) return;
        var tr = parent.Find(path);
        if (tr == null) return;
        var t = tr.GetComponent<Text>();
        if (t != null) t.text = text;
    }

    private void BuildLeftBookmarkRibbon(Transform bookParent, string name, string label, float y, bool active,
        UnityEngine.Events.UnityAction onClick, out RectTransform rectOut, out Image bgOut, out Text textOut)
    {
        var img = MakeImage(bookParent, name, active ? GrimoireTheme.RibbonRedTint : GrimoireTheme.RibbonIdleTint);
        GrimoireTheme.ApplySliced(img, active ? GrimoireTheme.GetRibbonRedSprite() : GrimoireTheme.GetRibbonGreenSprite(),
            active ? GrimoireTheme.RibbonRedTint : GrimoireTheme.RibbonIdleTint);
        UITheme.AddShadow(img.gameObject, 2.5f);

        float x = active ? -124f : -106f;
        Place(img.rectTransform, x, y, 146f, 50f);

        var btn = img.gameObject.AddComponent<Button>();
        btn.targetGraphic = img;
        GrimoireTheme.ApplyWoodButtonColors(btn);
        btn.onClick.AddListener(onClick);

        textOut = MakeLabel(img.transform, "Text", label, 13, FontStyle.Bold, TextAnchor.MiddleCenter,
            GrimoireTheme.WaxSealText, 12f, 6f, 108f, 36f);
        UITheme.AddOutline(textOut.gameObject, new Color(0.08f, 0.04f, 0.02f, 0.85f), 1f);

        rectOut = img.rectTransform;
        bgOut = img;
    }

    // ------------------------------------------------------------------ SPREAD 1 LEFT: CHARACTER SHEET + 3D LIVE PREVIEW

    private void BuildCharacterLeftPage(Transform leftPage)
    {
        var root = new GameObject("CharacterSheetPage", typeof(RectTransform));
        root.transform.SetParent(leftPage, false);
        FillWithPadding((RectTransform)root.transform, 0f);
        _charLeftPageContent = root;

        // 1. ส่วนหัว: ชื่อตัวละคร + ป้ายเลเวล + แถบ EXP สีน้ำตาลทอง (จัดพอดีภายในกรอบทอง 480x602)
        _charNameText = MakeLabel(root.transform, "CharName", "Adventurer", 20, FontStyle.Bold, TextAnchor.MiddleLeft,
            GrimoireTheme.InkCrimson, 6f, 8f, 286f, 26f);

        _charLevelText = MakeLabel(root.transform, "CharLevel", "Lv.1", 15, FontStyle.Bold, TextAnchor.MiddleRight,
            GrimoireTheme.InkPrimary, 294f, 8f, 180f, 26f);

        // แถบ EXP แบบเส้นหมึกเรฟที่ 1
        var expTrack = MakeImage(root.transform, "ExpTrack", GrimoireTheme.BarTrackBrown);
        expTrack.raycastTarget = false;
        Place(expTrack.rectTransform, 6f, 38f, 468f, 18f);

        _expBarFill = MakeImage(expTrack.transform, "ExpFill", GrimoireTheme.ExpBarInk);
        _expBarFill.sprite = UITheme.GetFillSprite();
        _expBarFill.raycastTarget = false;
        FillWithPadding(_expBarFill.rectTransform, 2f);

        _expBarText = MakeLabel(expTrack.transform, "ExpText", "EXP 0 / 100", 11, FontStyle.Bold, TextAnchor.MiddleCenter,
            GrimoireTheme.WaxSealText, 0f, 0f, 468f, 18f);
        UITheme.AddShadow(_expBarText.gameObject, 1f);

        // 2. โซนกลาง: 3D Live Character Preview ในกรอบแนวตั้งลวดลายทองเหลือง (188 x 230) ขนาบด้วยช่องสวมใส่ 4 ช่องสมมาตร
        var stageFrame = MakeImage(root.transform, "Preview3DArch", Color.white);
        Sprite portraitSp = GrimoireTheme.GetPortraitFrameSprite();
        if (portraitSp != null)
        {
            stageFrame.sprite = portraitSp;
            stageFrame.type = Image.Type.Simple;
        }
        else
        {
            GrimoireTheme.ApplySliced(stageFrame, GrimoireTheme.GetParchmentInsetSprite(), Color.white);
        }
        stageFrame.raycastTarget = false;
        Place(stageFrame.rectTransform, 146f, 64f, 188f, 230f);

        // เว้นขอบในหลบลายกรอบทองเหลืองหนาของ PortraitFrame (บน 24px, ล่าง 20px, ซ้าย-ขวา 18px) เพื่อไม่ให้หัว/เท้าชนกรอบ
        var stageInner = MakeImage(stageFrame.transform, "Preview3DInner", new Color(0.55f, 0.44f, 0.30f, 0.08f));
        stageInner.raycastTarget = false;
        stageInner.rectTransform.anchorMin = Vector2.zero;
        stageInner.rectTransform.anchorMax = Vector2.one;
        stageInner.rectTransform.offsetMin = new Vector2(18f, 20f);
        stageInner.rectTransform.offsetMax = new Vector2(-18f, -24f);

        // RawImage แสดงผล RenderTexture ตัวละคร 3D จริง + รองรับลากเมาส์หมุน 360°
        var rawGo = new GameObject("Live3DPreview", typeof(RectTransform), typeof(CanvasRenderer), typeof(RawImage));
        rawGo.transform.SetParent(stageInner.transform, false);
        FillWithPadding((RectTransform)rawGo.transform, 0f);
        _previewRawImage = rawGo.GetComponent<RawImage>();
        _previewRawImage.texture = _previewRig != null ? _previewRig.Texture : null;
        _previewRawImage.color = Color.white;
        _previewRawImage.raycastTarget = true;

        var rotRelay = rawGo.AddComponent<PreviewRotateRelay>();
        rotRelay.rig = _previewRig;

        // 4 ช่องอุปกรณ์วางขนาบซ้าย-ขวา (Left: Sword & Armor | Right: Shield & Pants, 134 x 110)
        BuildEquipSlotWidget(root.transform, 0, EquipmentSlotType.Sword, "WEAPON", 4f, 66f);
        BuildEquipSlotWidget(root.transform, 2, EquipmentSlotType.Armor, "ARMOR", 4f, 182f);
        BuildEquipSlotWidget(root.transform, 1, EquipmentSlotType.Shield, "SHIELD", 342f, 66f);
        BuildEquipSlotWidget(root.transform, 3, EquipmentSlotType.Pants, "PANTS", 342f, 182f);

        // เส้นคั่นทอง
        MakeParchmentDivider(root.transform, 6f, 302f, 468f);

        // 3. โซนแถบ HP / Stamina (พร้อมไอคอนจากแผ่นเรฟ) + ตารางค่าพลังรวม (พาร์ชเมนต์สว่างอ่านชัด)
        BuildVitalBar(root.transform, "HpVital", GrimoireTheme.GetIconHeart(), "HP", GrimoireTheme.HpBarInk,
            6f, 312f, 228f, out _hpBarFill, out _hpBarText);
        BuildVitalBar(root.transform, "StaVital", GrimoireTheme.GetIconStamina(), "STA", GrimoireTheme.StaBarInk,
            246f, 312f, 228f, out _staBarFill, out _staBarText);

        var statsWell = MakeImage(root.transform, "TotalStatsLedger", Color.white);
        GrimoireTheme.ApplySliced(statsWell, GrimoireTheme.GetParchmentInsetSprite(), Color.white);
        statsWell.raycastTarget = false;
        Place(statsWell.rectTransform, 6f, 338f, 468f, 60f);

        _totalStatsText = MakeLabel(statsWell.transform, "TotalBody", "", 11, FontStyle.Bold, TextAnchor.MiddleLeft,
            GrimoireTheme.InkPrimary, 12f, 4f, 444f, 52f);
        _totalStatsText.resizeTextForBestFit = true;
        _totalStatsText.resizeTextMinSize = 8;
        _totalStatsText.resizeTextMaxSize = 11;
        _totalStatsText.verticalOverflow = VerticalWrapMode.Truncate;

        MakeParchmentDivider(root.transform, 6f, 403f, 468f);

        // 4. โซนอัปเกรดสเตตัส 4 ค่า (STR / VIT / END / AGI — จบที่ y=594 เหนือเส้นขอบทองด้านล่าง!)
        MakeLabel(root.transform, "AllocTitle", "ATTRIBUTES & UPGRADE", 13, FontStyle.Bold, TextAnchor.MiddleLeft,
            GrimoireTheme.InkCrimson, 6f, 412f, 232f, 22f);
        _statPointsText = MakeLabel(root.transform, "UnspentPts", "Pts: 0", 12, FontStyle.Bold, TextAnchor.MiddleRight,
            GrimoireTheme.InkGoldAccent, 240f, 412f, 234f, 22f);

        BuildStatRow(root.transform, 0, PlayerStatType.STR, "STR", "+1 ATK", 438f);
        BuildStatRow(root.transform, 1, PlayerStatType.VIT, "VIT", "+6 HP", 478f);
        BuildStatRow(root.transform, 2, PlayerStatType.END, "END", "+4 STA / +4% Reg", 518f);
        BuildStatRow(root.transform, 3, PlayerStatType.AGI, "AGI", "+0.08 SPD / +1.5% ASPD (Max 20)", 558f);
    }

    private void BuildVitalBar(Transform parent, string name, Sprite iconSprite, string tag, Color fillColor,
        float x, float y, float width, out Image fillOut, out Text textOut)
    {
        var icon = MakeImage(parent, name + "_Icon", Color.white);
        icon.sprite = iconSprite != null ? iconSprite : HudIcons.GetSprite("circle");
        icon.preserveAspect = true;
        icon.raycastTarget = false;
        Place(icon.rectTransform, x, y, 24f, 24f);

        var track = MakeImage(parent, name + "_Track", GrimoireTheme.BarTrackBrown);
        track.raycastTarget = false;
        Place(track.rectTransform, x + 28f, y + 2f, width - 28f, 20f);

        fillOut = MakeImage(track.transform, "Fill", fillColor);
        fillOut.sprite = UITheme.GetFillSprite();
        fillOut.raycastTarget = false;
        FillWithPadding(fillOut.rectTransform, 2f);

        textOut = MakeLabel(track.transform, "Text", tag, 11, FontStyle.Bold, TextAnchor.MiddleCenter,
            GrimoireTheme.WaxSealText, 0f, 0f, width - 28f, 20f);
        UITheme.AddShadow(textOut.gameObject, 1f);
    }

    private void BuildEquipSlotWidget(Transform parent, int idx, EquipmentSlotType slotType, string header, float x, float y)
    {
        // การ์ดช่องอุปกรณ์ใช้พาร์ชเมนต์ขอบบรอนซ์สว่างสะอาดตา ส่วนกรอบ Rarity สวมพอดีเฉพาะรอบกล่องไอคอนจัตุรัส
        var border = MakeImage(parent, "EquipSlot_" + slotType, Color.white);
        GrimoireTheme.ApplySliced(border, GrimoireTheme.GetParchmentInsetSprite(), Color.white);
        border.raycastTarget = false;
        Place(border.rectTransform, x, y, 134f, 110f);

        var bg = MakeImage(border.transform, "Bg", new Color(0.95f, 0.90f, 0.78f, 0.01f));
        FillWithPadding(bg.rectTransform, 2f);

        var dropRelay = bg.gameObject.AddComponent<EquipDropRelay>();
        dropRelay.owner = this;
        dropRelay.slotType = slotType;

        MakeLabel(bg.transform, "SlotHeader", header, 9, FontStyle.Bold, TextAnchor.MiddleLeft,
            GrimoireTheme.InkCrimson, 5f, 3f, 60f, 16f);

        var unequipBtn = MakeWoodButton(bg.transform, "UnequipBtn", "Remove", 67f, 2f, 59f, 20f, () =>
        {
            _inv.UnequipSlot(slotType);
        }, out Text uTxt);
        uTxt.fontSize = 11;
        uTxt.color = GrimoireTheme.WaxSealText;

        // กล่องไอคอนจัตุรัส 48x48 พร้อมกรอบสี Tier คมบาง 2.5px (ไม่ใช้ RarityFrame หนาที่บังไอคอนมิด!)
        var iconFrame = MakeImage(bg.transform, "IconFrame", GrimoireTheme.BrassGoldDark);
        UITheme.ApplySlicedStyle(iconFrame, GrimoireTheme.BrassGoldDark);
        iconFrame.raycastTarget = false;
        Place(iconFrame.rectTransform, 41f, 23f, 48f, 48f);

        var iconInner = MakeImage(iconFrame.transform, "IconInner", new Color(0.24f, 0.19f, 0.13f, 0.92f));
        UITheme.ApplySlicedStyle(iconInner, new Color(0.24f, 0.19f, 0.13f, 0.92f));
        iconInner.raycastTarget = false;
        FillWithPadding(iconInner.rectTransform, 2.5f);

        var icon = MakeImage(iconInner.transform, "Icon", Color.white);
        Sprite sil = GrimoireTheme.GetEmptyEquipmentSilhouette(slotType);
        icon.sprite = sil != null ? sil : GrimoireTheme.GetSlotIconForEquipment(slotType);
        icon.preserveAspect = true;
        icon.raycastTarget = false;
        FillWithPadding(icon.rectTransform, 1.5f);

        var nameLbl = MakeLabel(bg.transform, "ItemName", "Empty", 10, FontStyle.Bold, TextAnchor.MiddleCenter,
            GrimoireTheme.InkMuted, 3f, 73f, 124f, 16f);

        var statLbl = MakeLabel(bg.transform, "ItemStats", "-", 9, FontStyle.Normal, TextAnchor.MiddleCenter,
            GrimoireTheme.InkSecondary, 3f, 89f, 124f, 16f);

        _equipWidgets[idx] = new EquipSlotWidget
        {
            slotType = slotType,
            border = border,
            bg = bg,
            iconRarityOverlay = iconFrame,
            icon = icon,
            nameText = nameLbl,
            statText = statLbl,
            unequipBtn = unequipBtn
        };
    }

    private void BuildStatRow(Transform parent, int idx, PlayerStatType statType, string statName, string desc, float y)
    {
        var rowBg = MakeImage(parent, "StatRow_" + statName, Color.white);
        GrimoireTheme.ApplySliced(rowBg, GrimoireTheme.GetParchmentInsetSprite(), Color.white);
        rowBg.raycastTarget = false;
        Place(rowBg.rectTransform, 6f, y, 468f, 36f);

        var lbl = MakeLabel(rowBg.transform, "StatName", $"{statName}  ({desc})", 12, FontStyle.Bold, TextAnchor.MiddleLeft,
            GrimoireTheme.InkPrimary, 10f, 4f, 212f, 28f);

        var costLbl = MakeLabel(rowBg.transform, "StatCost", "1pt + 10g", 11, FontStyle.Bold, TextAnchor.MiddleRight,
            GrimoireTheme.InkGoldAccent, 224f, 4f, 122f, 28f);

        var valLbl = MakeLabel(rowBg.transform, "StatValue", "0", 14, FontStyle.Bold, TextAnchor.MiddleRight,
            GrimoireTheme.InkCrimson, 350f, 4f, 54f, 28f);

        StatHoldUpgradeButton holdUpgrade = null;
        var plus = MakeWoodButton(rowBg.transform, "PlusBtn", "+", 416f, 4f, 42f, 28f, () =>
        {
            if (holdUpgrade != null && holdUpgrade.ConsumeSuppressedClick()) return;
            if (PlayerCombat.Local != null && PlayerCombat.Local.AllocateStatPoint(statType))
                Refresh();
            if (UnityEngine.EventSystems.EventSystem.current != null &&
                UnityEngine.EventSystems.EventSystem.current.currentSelectedGameObject == rowBg.transform.Find("PlusBtn")?.gameObject)
                UnityEngine.EventSystems.EventSystem.current.SetSelectedGameObject(null);
        }, out Text pTxt);
        plus.navigation = new Navigation { mode = Navigation.Mode.None };
        holdUpgrade = plus.gameObject.AddComponent<StatHoldUpgradeButton>();
        holdUpgrade.Setup(plus, () =>
        {
            if (PlayerCombat.Local != null && PlayerCombat.Local.AllocateStatPoint(statType))
            {
                Refresh();
                return true;
            }
            return false;
        });
        pTxt.fontSize = 17;
        pTxt.color = GrimoireTheme.BrassGoldBright;

        _statWidgets[idx] = new StatAllocWidget
        {
            statType = statType,
            shortName = statName,
            effectDesc = desc,
            labelText = lbl,
            costText = costLbl,
            valueText = valLbl,
            plusBtn = plus
        };
    }

    // ------------------------------------------------------------------ SPREAD 1 RIGHT: 48-SLOT PARCHMENT BAG & INSPECTOR

    private void BuildBagRightPage(Transform rightPage)
    {
        var root = new GameObject("InventoryStashPage", typeof(RectTransform));
        root.transform.SetParent(rightPage, false);
        FillWithPadding((RectTransform)root.transform, 0f);
        _bagRightPageContent = root;

        _bagTitleText = MakeLabel(root.transform, "InvTitle",
            $"INVENTORY BAG  (0 / {_inv.Capacity})", 15, FontStyle.Bold, TextAnchor.MiddleLeft,
            GrimoireTheme.InkCrimson, 6f, 8f, 236f, 26f);

        // ปุ่มเรียงของอัตโนมัติ (Sort) + ปุ่มสลับหน้า Page 1 / Page 2
        MakeWoodButton(root.transform, "BagSortBtn", "Sort", 246f, 7f, 62f, 27f, OnSortBagClicked, out Text sortTxt);
        sortTxt.fontSize = 13;
        sortTxt.color = GrimoireTheme.BrassGoldBright;

        var p1Btn = MakeWoodButton(root.transform, "BagPage1Btn", "Page 1", 314f, 7f, 76f, 27f, () => JumpBagToPage(0), out _page1BtnText);
        _page1BtnBg = p1Btn.GetComponent<Image>();
        _page1BtnText.fontSize = 13;

        var p2Btn = MakeWoodButton(root.transform, "BagPage2Btn", "Page 2", 396f, 7f, 76f, 27f, () => JumpBagToPage(1), out _page2BtnText);
        _page2BtnBg = p2Btn.GetComponent<Image>();
        _page2BtnText.fontSize = 13;

        // ปุ่มกรองหมวดหมู่กระเป๋าแบบวงกลม 4 หมวด (จัดระยะสมดุลเต็มความกว้าง 468px)
        Sprite[] filterIcons =
        {
            GrimoireTheme.GetFilterAll(),
            GrimoireTheme.GetFilterWeapons(),
            GrimoireTheme.GetFilterArmor(),
            GrimoireTheme.GetFilterPotions()
        };
        string[] filterLabels = { "All", "Weapon", "Gear", "Potion" };
        for (int f = 0; f < 4; f++)
        {
            BagFilterMode mode = (BagFilterMode)f;
            float fx = 8f + f * 116f;
            var ring = MakeImage(root.transform, "BagFilterRing_" + f, f == 0 ? GrimoireTheme.BrassGoldBright : new Color(0.45f, 0.35f, 0.22f, 0.55f));
            ring.sprite = HudIcons.GetSprite("circle");
            ring.raycastTarget = false;
            Place(ring.rectTransform, fx, 40f, 32f, 32f);
            _bagFilterRings[f] = ring;

            var fImg = MakeImage(root.transform, "BagFilter_" + f, Color.white);
            fImg.sprite = filterIcons[f] != null ? filterIcons[f] : HudIcons.GetSprite("circle");
            fImg.preserveAspect = true;
            Place(fImg.rectTransform, fx + 2f, 42f, 28f, 28f);
            var fBtn = fImg.gameObject.AddComponent<Button>();
            fBtn.targetGraphic = fImg;
            GrimoireTheme.ApplyWoodButtonColors(fBtn);
            fBtn.onClick.AddListener(() =>
            {
                _bagFilter = mode;
                GameAudioManager.Play(GameSfxCue.UiClick);
                RefreshInventoryGrid();
            });

            MakeLabel(root.transform, "BagFilterLbl_" + f, filterLabels[f], 11, FontStyle.Bold, TextAnchor.MiddleLeft,
                GrimoireTheme.InkPrimary, fx + 36f, 44f, 74f, 24f);
        }

        // กรอบ ScrollView ตารางกระเป๋า 48 ช่อง (6 x 8, SlotSize 68px -> แสดงพอดีเป๊ะ 4 แถวต่อหน้า 24 ช่อง)
        var scrollGo = new GameObject("BagScrollView", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(ScrollRect));
        scrollGo.transform.SetParent(root.transform, false);
        var scrollBg = scrollGo.GetComponent<Image>();
        GrimoireTheme.ApplySliced(scrollBg, GrimoireTheme.GetParchmentInsetSprite(), new Color(0.92f, 0.86f, 0.74f, 0.94f));
        Place((RectTransform)scrollGo.transform, 4f, 78f, 472f, 318f);

        var viewportGo = new GameObject("Viewport", typeof(RectTransform), typeof(RectMask2D), typeof(Image));
        viewportGo.transform.SetParent(scrollGo.transform, false);
        var vpImg = viewportGo.GetComponent<Image>();
        vpImg.color = new Color(0f, 0f, 0f, 0.01f);
        var vpRt = (RectTransform)viewportGo.transform;
        vpRt.anchorMin = Vector2.zero;
        vpRt.anchorMax = Vector2.one;
        vpRt.offsetMin = new Vector2(8f, 8f);
        vpRt.offsetMax = new Vector2(-18f, -8f);

        int count = _inv.Capacity;
        int totalRows = Mathf.CeilToInt(count / (float)Columns);
        float contentHeight = Mathf.Max(304f, totalRows * (SlotSize + SlotGap) + 8f);

        var contentGo = new GameObject("BagGridContent", typeof(RectTransform));
        contentGo.transform.SetParent(vpRt, false);
        var contentRt = (RectTransform)contentGo.transform;
        contentRt.anchorMin = new Vector2(0f, 1f);
        contentRt.anchorMax = new Vector2(1f, 1f);
        contentRt.pivot = new Vector2(0.5f, 1f);
        contentRt.anchoredPosition = Vector2.zero;
        contentRt.sizeDelta = new Vector2(0f, contentHeight);

        // Scrollbar ทองเหลืองด้านขวา
        var sbGo = new GameObject("BagScrollbar", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Scrollbar));
        sbGo.transform.SetParent(scrollGo.transform, false);
        var sbBg = sbGo.GetComponent<Image>();
        sbBg.color = new Color(0.32f, 0.24f, 0.16f, 0.75f);
        var sbRt = (RectTransform)sbGo.transform;
        sbRt.anchorMin = new Vector2(1f, 0f);
        sbRt.anchorMax = new Vector2(1f, 1f);
        sbRt.pivot = new Vector2(1f, 0.5f);
        sbRt.anchoredPosition = new Vector2(-5f, 0f);
        sbRt.sizeDelta = new Vector2(9f, -16f);

        var handleArea = new GameObject("SlidingArea", typeof(RectTransform));
        handleArea.transform.SetParent(sbRt, false);
        FillWithPadding((RectTransform)handleArea.transform, 0f);

        var handleGo = new GameObject("Handle", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        handleGo.transform.SetParent(handleArea.transform, false);
        var handleImg = handleGo.GetComponent<Image>();
        UITheme.ApplySlicedStyle(handleImg, GrimoireTheme.BrassGold);
        var handleRt = (RectTransform)handleGo.transform;
        FillWithPadding(handleRt, 0f);

        var scrollbar = sbGo.GetComponent<Scrollbar>();
        scrollbar.direction = Scrollbar.Direction.BottomToTop;
        scrollbar.handleRect = handleRt;
        scrollbar.targetGraphic = handleImg;

        _bagScrollRect = scrollGo.GetComponent<ScrollRect>();
        _bagScrollRect.viewport = vpRt;
        _bagScrollRect.content = contentRt;
        _bagScrollRect.horizontal = false;
        _bagScrollRect.vertical = true;
        _bagScrollRect.movementType = ScrollRect.MovementType.Clamped;
        _bagScrollRect.scrollSensitivity = 36f;
        _bagScrollRect.verticalScrollbar = scrollbar;
        _bagScrollRect.verticalScrollbarVisibility = ScrollRect.ScrollbarVisibility.Permanent;
        _bagScrollRect.onValueChanged.AddListener(_ => UpdateBagPageButtonHighlights());

        _slotBorders = new Image[count];
        _slotBgs = new Image[count];
        _slotIcons = new Image[count];
        _slotClassLockOverlays = new GameObject[count];
        _slotLabels = new Text[count];
        _slotQtyLabels = new Text[count];
        _visibleToRealSlot = new int[count];

        for (int i = 0; i < count; i++)
        {
            _visibleToRealSlot[i] = i;
            int col = i % Columns, row = i / Columns;
            float x = 4f + col * (SlotSize + SlotGap);
            float y = 4f + row * (SlotSize + SlotGap);

            // กรอบเส้นคมบาง 2.5px ตามระดับ Tier (สะอาด ไม่ใช้ RarityFrame หนาฟุ้งที่บังไอคอน)
            var borderImg = MakeImage(contentRt, "SlotBorder" + i, GrimoireTheme.BrassGoldDark);
            UITheme.ApplySlicedStyle(borderImg, GrimoireTheme.BrassGoldDark);
            borderImg.raycastTarget = false;
            Place(borderImg.rectTransform, x, y, SlotSize, SlotSize);

            var bgImg = MakeImage(borderImg.transform, "SlotBg", GrimoireTheme.ParchmentSlotEmpty);
            UITheme.ApplySlicedStyle(bgImg, GrimoireTheme.ParchmentSlotEmpty);
            FillWithPadding(bgImg.rectTransform, 2.5f);

            var btn = bgImg.gameObject.AddComponent<Button>();
            btn.targetGraphic = bgImg;
            int capturedCell = i;
            btn.onClick.AddListener(() => OnGridCellClicked(capturedCell));

            var relay = bgImg.gameObject.AddComponent<SlotDragRelay>();
            relay.owner = this;
            relay.cellIndex = capturedCell;
            relay.scrollRect = _bagScrollRect;

            // ไอคอนวาดมือเต็มช่องคมชัดแบบเกม RPG แท้ๆ (ไม่ยัดชื่อยาวๆ ให้ถูกตัดคำรกในช่อง 68x68)
            var iconImg = MakeImage(bgImg.transform, "Icon", Color.white);
            iconImg.raycastTarget = false;
            iconImg.preserveAspect = true;
            FillWithPadding(iconImg.rectTransform, 2f);
            iconImg.gameObject.SetActive(false);

            // แผ่นล็อกสีเทาเมื่อเป็นไอเทมต่างคลาส (ใช้งานไม่ได้ แต่ขายร้านได้ตามปกติ #6)
            var lockOverlay = MakeImage(bgImg.transform, "ClassLockOverlay", new Color(0.18f, 0.18f, 0.20f, 0.68f));
            lockOverlay.raycastTarget = false;
            FillWithPadding(lockOverlay.rectTransform, 1f);
            var lockBadge = MakeLabel(lockOverlay.transform, "LockBadge", "LOCK", 10, FontStyle.Bold,
                TextAnchor.LowerCenter, new Color(0.92f, 0.90f, 0.86f, 0.96f), 2f, SlotSize - 22f, SlotSize - 10f, 16f);
            UITheme.AddOutline(lockBadge.gameObject, new Color(0.05f, 0.05f, 0.05f, 0.98f), 1.1f);
            lockOverlay.gameObject.SetActive(false);

            // คง _slotLabels ไว้เป็นตัวว่างเพื่อความเข้ากันได้ ไม่แสดงข้อความเบียดในช่องไอคอน
            var label = MakeLabel(bgImg.transform, "Label", "", 9, FontStyle.Bold, TextAnchor.LowerCenter,
                Color.clear, 0f, 0f, 1f, 1f);
            label.gameObject.SetActive(false);

            var qty = MakeLabel(borderImg.transform, "Qty", "", 11, FontStyle.Bold, TextAnchor.UpperRight,
                GrimoireTheme.WaxSealText, 3f, 3f, SlotSize - 8f, 16f);
            UITheme.AddOutline(qty.gameObject, new Color(0.06f, 0.04f, 0.02f, 0.96f), 1.1f);

            _slotBorders[i] = borderImg;
            _slotBgs[i] = bgImg;
            _slotIcons[i] = iconImg;
            _slotClassLockOverlays[i] = lockOverlay.gameObject;
            _slotLabels[i] = label;
            _slotQtyLabels[i] = qty;
        }

        MakeParchmentDivider(root.transform, 6f, 405f, 468f);

        // กล่องรายละเอียดไอเทมที่เลือก (พาร์ชเมนต์สว่างขอบบรอนซ์ อ่านหมึกเข้มชัด 100%)
        var detailFrame = MakeImage(root.transform, "SelectedDetailBox", Color.white);
        GrimoireTheme.ApplySliced(detailFrame, GrimoireTheme.GetParchmentInsetSprite(), Color.white);
        detailFrame.raycastTarget = false;
        Place(detailFrame.rectTransform, 6f, 416f, 468f, 118f);

        _detailRarityBar = MakeImage(detailFrame.transform, "RarityStripe", GrimoireTheme.BrassGoldDark);
        _detailRarityBar.raycastTarget = false;
        Place(_detailRarityBar.rectTransform, 5f, 6f, 5f, 106f);

        _detailTitleText = MakeLabel(detailFrame.transform, "DetailTitle", "Select an item to inspect.", 14, FontStyle.Bold, TextAnchor.MiddleLeft,
            GrimoireTheme.InkPrimary, 18f, 8f, 440f, 24f);
        _detailBodyText = MakeLabel(detailFrame.transform, "DetailBody", "", 12, FontStyle.Normal, TextAnchor.UpperLeft,
            GrimoireTheme.InkSecondary, 18f, 35f, 440f, 76f);

        // ปุ่มจัดการไอเทม 3 ปุ่ม (นำปุ่ม Drop/ทิ้งของออกตามคำขอ และขยาย 3 ปุ่มให้เต็มแถวสวยงาม)
        _useBtn = MakeWoodButton(root.transform, "UseBtn", "Use", 6f, 544f, 150f, 40f, OnUseOrAutoClick, out _);
        _equipBtn = MakeWoodButton(root.transform, "EquipBtn", "Equip", 165f, 544f, 150f, 40f, OnEquipOrTargetClick, out _equipBtnText);
        _lockBtn = MakeWoodButton(root.transform, "LockBtn", "Lock", 324f, 544f, 150f, 40f, () =>
        {
            if (_selected >= 0 && _inv.ToggleSlotLock(_selected))
            {
                GameAudioManager.Play(GameSfxCue.ItemLock);
                Refresh();
            }
        }, out _lockBtnText);
        _dropBtn = MakeWoodButton(root.transform, "DropBtn", "Drop", 363f, 544f, 111f, 40f, OnDropClicked, out _);
        if (_dropBtn != null)
        {
            _dropBtn.interactable = false;
            _dropBtn.gameObject.SetActive(false);
        }
    }

    // ------------------------------------------------------------------ SPREAD 2: ITEM COMPENDIUM (2-PAGE ENCYCLOPEDIA)

    private void BuildCompendiumSpread(Transform leftPage, Transform rightPage)
    {
        // หน้าซ้ายสารานุกรม (480 x 602): หมวดหมู่ 6 ปุ่ม + รายการไอเทม
        var leftRoot = new GameObject("CompendiumLeftPage", typeof(RectTransform));
        leftRoot.transform.SetParent(leftPage, false);
        FillWithPadding((RectTransform)leftRoot.transform, 0f);
        _compLeftPageContent = leftRoot;

        MakeLabel(leftRoot.transform, "CompTitle", "ITEM COMPENDIUM", 18, FontStyle.Bold, TextAnchor.MiddleLeft,
            GrimoireTheme.InkCrimson, 6f, 8f, 240f, 26f);
        MakeLabel(leftRoot.transform, "CompSub", "Gear stats, rarities & combat tips", 11, FontStyle.Italic, TextAnchor.MiddleRight,
            GrimoireTheme.InkSecondary, 242f, 10f, 232f, 22f);

        string[] catNames = { "All Items", "Weapons", "Shields", "Armor", "Pants", "Consumables" };
        for (int i = 0; i < 6; i++)
        {
            CompendiumCategory cat = (CompendiumCategory)i;
            int col = i % 3;
            int row = i / 3;
            float cx = 6f + col * 158f;
            float cy = 42f + row * 36f;
            var btn = MakeWoodButton(leftRoot.transform, "CompCat_" + i, catNames[i], cx, cy, 152f, 30f, () =>
            {
                _compCategory = cat;
                RefreshCompendium();
            }, out _compCatTexts[i]);
            _compCatBgs[i] = btn.GetComponent<Image>();
            _compCatTexts[i].fontSize = 13;
        }

        MakeParchmentDivider(leftRoot.transform, 6f, 118f, 468f);

        var listFrame = MakeImage(leftRoot.transform, "CompListFrame", Color.white);
        GrimoireTheme.ApplySliced(listFrame, GrimoireTheme.GetParchmentInsetSprite(), new Color(0.92f, 0.86f, 0.74f, 0.94f));
        listFrame.raycastTarget = false;
        Place(listFrame.rectTransform, 6f, 128f, 468f, 466f);

        var scrollGo = new GameObject("ScrollView", typeof(RectTransform), typeof(Image), typeof(RectMask2D), typeof(ScrollRect));
        scrollGo.transform.SetParent(listFrame.transform, false);
        FillWithPadding((RectTransform)scrollGo.transform, 8f);
        scrollGo.GetComponent<Image>().color = new Color(0f, 0f, 0f, 0.01f);

        var contentGo = new GameObject("Content", typeof(RectTransform), typeof(VerticalLayoutGroup), typeof(ContentSizeFitter));
        contentGo.transform.SetParent(scrollGo.transform, false);
        var contentRt = (RectTransform)contentGo.transform;
        contentRt.anchorMin = new Vector2(0f, 1f);
        contentRt.anchorMax = new Vector2(1f, 1f);
        contentRt.pivot = new Vector2(0.5f, 1f);
        contentRt.anchoredPosition = Vector2.zero;
        contentRt.sizeDelta = Vector2.zero;

        var vlg = contentGo.GetComponent<VerticalLayoutGroup>();
        vlg.spacing = 6f;
        vlg.padding = new RectOffset(4, 4, 4, 4);
        vlg.childControlWidth = true;
        vlg.childControlHeight = false;
        vlg.childForceExpandWidth = true;
        vlg.childForceExpandHeight = false;

        contentGo.GetComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;

        var scroll = scrollGo.GetComponent<ScrollRect>();
        scroll.viewport = (RectTransform)scrollGo.transform;
        scroll.content = contentRt;
        scroll.horizontal = false;
        scroll.vertical = true;
        scroll.scrollSensitivity = 28f;
        _compListContent = contentRt;

        // หน้าขวาสารานุกรม (480 x 602): รายละเอียดไอเทมแบบหน้าคู่มือ
        var rightRoot = new GameObject("CompendiumRightPage", typeof(RectTransform));
        rightRoot.transform.SetParent(rightPage, false);
        FillWithPadding((RectTransform)rightRoot.transform, 0f);
        _compRightPageContent = rightRoot;

        _compDetailBorder = MakeImage(rightRoot.transform, "DetailMedallionFrame", GrimoireTheme.BrassGold);
        GrimoireTheme.ApplySliced(_compDetailBorder, GrimoireTheme.GetSlotRoundGoldSprite(), GrimoireTheme.BrassGold);
        _compDetailBorder.raycastTarget = false;
        Place(_compDetailBorder.rectTransform, 8f, 12f, 88f, 88f);

        var iconBg = MakeImage(_compDetailBorder.transform, "IconBg", GrimoireTheme.ParchmentSlotFilled);
        iconBg.raycastTarget = false;
        FillWithPadding(iconBg.rectTransform, 6f);

        _compDetailIcon = MakeImage(iconBg.transform, "Icon", Color.white);
        _compDetailIcon.preserveAspect = true;
        _compDetailIcon.raycastTarget = false;
        FillWithPadding(_compDetailIcon.rectTransform, 8f);

        _compDetailTitle = MakeLabel(rightRoot.transform, "CompDetailTitle", "Select an item", 19, FontStyle.Bold, TextAnchor.UpperLeft,
            GrimoireTheme.InkCrimson, 108f, 14f, 364f, 32f);
        _compDetailSubtitle = MakeLabel(rightRoot.transform, "CompDetailSub", "", 12, FontStyle.Bold, TextAnchor.UpperLeft,
            GrimoireTheme.InkSecondary, 108f, 50f, 364f, 48f);

        MakeParchmentDivider(rightRoot.transform, 6f, 112f, 468f);

        MakeLabel(rightRoot.transform, "UsageHeader", "HOW IT WORKS & USAGE GUIDE", 13, FontStyle.Bold, TextAnchor.MiddleLeft,
            GrimoireTheme.InkCrimson, 8f, 124f, 464f, 22f);
        _compDetailUsage = MakeLabel(rightRoot.transform, "UsageBody", "", 12, FontStyle.Normal, TextAnchor.UpperLeft,
            GrimoireTheme.InkPrimary, 8f, 150f, 464f, 186f);

        MakeParchmentDivider(rightRoot.transform, 6f, 346f, 468f);

        MakeLabel(rightRoot.transform, "StatsHeader", "FULL STAT BREAKDOWN", 13, FontStyle.Bold, TextAnchor.MiddleLeft,
            GrimoireTheme.InkEmerald, 8f, 358f, 464f, 22f);
        _compDetailStats = MakeLabel(rightRoot.transform, "StatsBody", "", 12, FontStyle.Bold, TextAnchor.UpperLeft,
            GrimoireTheme.InkPrimary, 8f, 384f, 464f, 210f);
    }

    private void BuildTooltipAndDragGhost(Transform scrimParent)
    {
        var tipBorder = MakeImage(scrimParent, "HoverTooltip", Color.white);
        Sprite darkTip = GrimoireTheme.GetTooltipDarkSprite();
        GrimoireTheme.ApplySliced(tipBorder, darkTip != null ? darkTip : GrimoireTheme.GetParchmentPageSprite(), Color.white);
        UITheme.AddShadow(tipBorder.gameObject, 4f);
        tipBorder.raycastTarget = false;
        _tooltipBorder = tipBorder;
        _tooltipRect = tipBorder.rectTransform;
        _tooltipRect.anchorMin = _tooltipRect.anchorMax = new Vector2(0.5f, 0.5f);
        _tooltipRect.pivot = new Vector2(0f, 1f);
        _tooltipRect.sizeDelta = new Vector2(346f, 168f);

        _tooltipTitle = MakeLabel(tipBorder.transform, "TipTitle", "", 14, FontStyle.Bold, TextAnchor.UpperLeft,
            GrimoireTheme.BrassGoldBright, 20f, 14f, 306f, 40f);
        UITheme.AddShadow(_tooltipTitle.gameObject, 1f);
        _tooltipBody = MakeLabel(tipBorder.transform, "TipBody", "", 12, FontStyle.Normal, TextAnchor.UpperLeft,
            GrimoireTheme.ParchmentLight, 20f, 56f, 306f, 164f);
        _tooltipRect.gameObject.SetActive(false);

        _dragGhostBorder = MakeImage(scrimParent, "DragGhost", GrimoireTheme.BrassGold);
        GrimoireTheme.ApplySliced(_dragGhostBorder, GrimoireTheme.GetSlotGoldSprite(), GrimoireTheme.BrassGold);
        _dragGhostBorder.raycastTarget = false;
        _dragGhostObj = _dragGhostBorder.gameObject;
        _dragGhostRect = _dragGhostBorder.rectTransform;
        _dragGhostRect.sizeDelta = new Vector2(64f, 64f);

        var ghostInner = MakeImage(_dragGhostRect, "Inner", GrimoireTheme.ParchmentSlotSelected);
        ghostInner.raycastTarget = false;
        FillWithPadding(ghostInner.rectTransform, 4f);
        _dragGhostIcon = MakeImage(ghostInner.transform, "Icon", Color.white);
        _dragGhostIcon.raycastTarget = false;
        _dragGhostIcon.preserveAspect = true;
        FillWithPadding(_dragGhostIcon.rectTransform, 6f);
        _dragGhostObj.SetActive(false);
    }

    private static void EnsureEventSystem()
    {
        if (EventSystem.current != null || FindAnyObjectByType<EventSystem>() != null) return;
        var es = new GameObject("EventSystem");
        es.AddComponent<EventSystem>();
        var module = es.AddComponent<InputSystemUIInputModule>();
        module.AssignDefaultActions();
    }

    // ------------------------------------------------------------------ Input & Lifecycle

    private void Update()
    {
        if (_inv == null) return;

        var local = PlayerCombat.Local;
        bool localDead = local != null && local.IsSpawned && local.IsDead;
        if (_open && localDead && _activeTab != HubTab.SystemMenu)
        {
            SetOpen(false);
            return;
        }

        var kb = Keyboard.current;
        if (kb == null) return;

        if ((kb.iKey.wasPressedThisFrame || kb.tabKey.wasPressedThisFrame) && !GrimoireConfirmModalUI.IsAnyOpen)
        {
            if (!_open && (localDead || FishingController.IsActivelyFishing || GameplayInput.IsBlocked)) return;

            if (_open && _activeTab != HubTab.Character)
                SetActiveTab(HubTab.Character);
            else if (_open)
                SetOpen(false);
            else
            {
                _activeTab = HubTab.Character;
                SetOpen(true);
            }
        }
        else if (_open && kb.escapeKey.wasPressedThisFrame && !GrimoireConfirmModalUI.IsAnyOpen && !GameplayInput.WasEscapeConsumedThisFrame)
        {
            GameplayInput.MarkEscapeConsumed();
            if (_dropConfirmOverlay != null && _dropConfirmOverlay.activeSelf)
                HideDropConfirm();
            else
                SetOpen(false);
        }

        if (_open && _hoveredCellIndex >= 0 && _draggingFromIndex < 0)
            UpdateHoverTooltipPosition();
    }

    public void SwitchToWorldMapTab()
    {
        OpenToWorldMapTab();
    }

    public void OpenToWorldMapTab()
    {
        if (!_open)
        {
            _activeTab = HubTab.WorldMap;
            SetOpen(true);
        }
        else
        {
            SetActiveTab(HubTab.WorldMap);
        }
    }

    public void OpenToEnhancementTab()
    {
        Debug.Log("[InventoryUI] Enhancement moved to Master Blacksmith NPC in Safe Zone ([G]).");
        if (!_open)
        {
            _activeTab = HubTab.Character;
            SetOpen(true);
        }
        else
        {
            SetActiveTab(HubTab.Character);
        }
    }

    public void OpenToCompendiumTab()
    {
        if (!_open)
        {
            _activeTab = HubTab.Compendium;
            SetOpen(true);
        }
        else
        {
            SetActiveTab(HubTab.Compendium);
        }
    }

    public void OpenToSystemMenuTab()
    {
        if (!_open)
        {
            _activeTab = HubTab.SystemMenu;
            SetOpen(true);
        }
        else
        {
            SetActiveTab(HubTab.SystemMenu);
        }
    }

    public void ToggleSystemMenuTab()
    {
        if (_open && _activeTab == HubTab.SystemMenu)
        {
            SetOpen(false);
        }
        else if (!_open)
        {
            if (GameplayInput.IsBlocked) return;
            _activeTab = HubTab.SystemMenu;
            SetOpen(true);
        }
        else
        {
            SetActiveTab(HubTab.SystemMenu);
        }
    }

    public void OpenToGraphicsSettingsTab()
    {
        OpenToSystemMenuTab();
        _systemMenuView?.SelectSubPage(GrimoireSystemMenuView.SettingsSubPage.Graphics);
    }

    public void ToggleGraphicsSettingsTab()
    {
        if (_open && _activeTab == HubTab.SystemMenu && _systemMenuView != null &&
            _systemMenuView.ActiveSubPage == GrimoireSystemMenuView.SettingsSubPage.Graphics)
        {
            SetOpen(false);
            return;
        }

        if (!_open && GameplayInput.IsBlocked) return;
        OpenToGraphicsSettingsTab();
    }

    public void SetActiveTab(HubTab tab)
    {
        HubTab resolved = tab == HubTab.Blacksmith ? HubTab.Character : tab;
        bool changed = resolved != _activeTab;
        _activeTab = resolved;
        ApplyActiveTabVisuals();
        if (changed && _open)
        {
            HideTooltip();
            EndDragGhost();
            GameAudioManager.Play(GameSfxCue.UiClick);
            if (_activeTab == HubTab.WorldMap && _worldMapView != null)
            {
                UIModalAnimator.PlayOpen(_worldMapView.gameObject);
            }
            else if (_activeTab == HubTab.QuestJournal && _questJournalView != null)
            {
                _questJournalView.Refresh();
            }
            else if (_activeTab == HubTab.SystemMenu)
            {
                _systemMenuView?.RefreshOnOpen();
            }
            else
            {
                UIModalAnimator.PlayOpen(_activeTab == HubTab.Character ? _charLeftPageContent : _compLeftPageContent);
                UIModalAnimator.PlayOpen(_activeTab == HubTab.Character ? _bagRightPageContent : _compRightPageContent);
            }
        }
        if (_previewRig != null)
        {
            bool showPreview = _open && _activeTab == HubTab.Character;
            _previewRig.SetPreviewActive(showPreview);
            if (_previewRawImage != null)
            {
                _previewRawImage.texture = _previewRig.Texture;
                _previewRawImage.color = Color.white;
            }
        }
        MapManager.Instance?.SetEmbeddedWorldMapCameraMode(_open && _activeTab == HubTab.WorldMap);
        Refresh();
    }

    public void SetEnhanceTargetSlot(int slotIndex)
    {
        _enhanceTargetSlot = slotIndex;
        _fodderSlots.Clear();
        Refresh();
    }

    public void SelectEquippedAsEnhanceTarget(EquipmentSlotType slotType)
    {
        if (_inv == null) return;
        var eqRef = _inv.GetEquippedRef(slotType);
        if (eqRef.IsEmpty) return;
        int idx = _inv.FindSlotIndexByInstanceId(eqRef.instanceId);
        if (idx >= 0)
        {
            _enhanceTargetSlot = idx;
            _selected = idx;
            _fodderSlots.Clear();
        }
        Refresh();
    }

    private void ApplyActiveTabVisuals()
    {
        bool charTab = _activeTab == HubTab.Character;
        bool compTab = _activeTab == HubTab.Compendium;
        bool questTab = _activeTab == HubTab.QuestJournal;
        bool mapTab = _activeTab == HubTab.WorldMap;
        bool sysTab = _activeTab == HubTab.SystemMenu;

        if (_charLeftPageContent != null) _charLeftPageContent.SetActive(charTab);
        if (_bagRightPageContent != null) _bagRightPageContent.SetActive(charTab);
        if (_compLeftPageContent != null) _compLeftPageContent.SetActive(compTab);
        if (_compRightPageContent != null) _compRightPageContent.SetActive(compTab);
        if (_questJournalView != null) _questJournalView.SetVisible(questTab);
        if (_worldMapView != null) _worldMapView.gameObject.SetActive(mapTab);
        if (_systemMenuView != null) _systemMenuView.SetVisible(sysTab);

        UpdateRibbonTabVisual(_tabCharRect, _tabCharacterBg, _tabCharacterText, charTab, 86f);
        UpdateRibbonTabVisual(_tabCompRect, _tabCompendiumBg, _tabCompendiumText, compTab, 156f);
        UpdateRibbonTabVisual(_tabQuestRect, _tabQuestBg, _tabQuestText, questTab, 226f);
        UpdateRibbonTabVisual(_tabMapRect, _tabMapBg, _tabMapText, mapTab, 296f);
        UpdateRibbonTabVisual(_tabSysRect, _tabSysBg, _tabSysText, sysTab, 366f);
    }

    private static void UpdateRibbonTabVisual(RectTransform rt, Image bg, Text txt, bool active, float y)
    {
        if (rt != null) rt.anchoredPosition = new Vector2(active ? -124f : -106f, -y);
        if (bg != null)
        {
            GrimoireTheme.ApplySliced(bg,
                active ? GrimoireTheme.GetRibbonRedSprite() : GrimoireTheme.GetRibbonGreenSprite(),
                active ? GrimoireTheme.RibbonRedTint : GrimoireTheme.RibbonIdleTint);
        }
        if (txt != null)
            txt.color = active ? GrimoireTheme.BrassGoldBright : GrimoireTheme.WaxSealText;
    }

    public void SetOpen(bool open)
    {
        if (open == _open || _panel == null) return;

        if (open && GameplayInput.IsBlocked)
        {
            Debug.LogWarning("[InventoryUI] Another UI is already open - ignoring open request.");
            return;
        }

        _open = open;
        _panel.SetActive(open);

        if (!open)
        {
            HideTooltip();
            HideDropConfirm();
            EndDragGhost();
            if (_previewRig != null) _previewRig.SetPreviewActive(false);
            MapManager.Instance?.SetEmbeddedWorldMapCameraMode(false);
            GameplayInput.PopBlocker("InventoryUI");
            GameAudioManager.Play(GameSfxCue.UiClose);
        }
        else
        {
            GameplayInput.PushBlocker("InventoryUI");
            GameAudioManager.Play(GameSfxCue.UiOpen);
            ApplyActiveTabVisuals();
            if (_previewRig != null)
            {
                _previewRig.SetPreviewActive(_activeTab == HubTab.Character);
                if (_previewRawImage != null) _previewRawImage.texture = _previewRig.Texture;
            }
            MapManager.Instance?.SetEmbeddedWorldMapCameraMode(_activeTab == HubTab.WorldMap);
            UIModalAnimator.PlayOpen(_bookRoot);
            Refresh();
        }
        Debug.Log("[InventoryUI] " + (open ? $"Opened Grimoire ({_activeTab})." : "Closed Grimoire."));
    }

    private void OnDisable()
    {
        if (_previewRig != null) _previewRig.SetPreviewActive(false);
        MapManager.Instance?.SetEmbeddedWorldMapCameraMode(false);
        if (_open)
        {
            _open = false;
            if (_panel != null) _panel.SetActive(false);
            HideTooltip();
            EndDragGhost();
            GameplayInput.PopBlocker("InventoryUI");
        }
    }

    private void OnDestroy()
    {
        GameLocalization.LanguageChanged -= OnGrimoireLanguageChanged;
        if (_previewRig != null) _previewRig.SetPreviewActive(false);
        MapManager.Instance?.SetEmbeddedWorldMapCameraMode(false);
        if (Instance == this) Instance = null;
        if (_inv != null) _inv.Changed -= Refresh;
        if (_open) GameplayInput.PopBlocker("InventoryUI");
    }

    // ------------------------------------------------------------------ Interactions & Drag-Drop

    public int GetRealSlotIndexForCell(int cellIndex)
    {
        if (_visibleToRealSlot == null || cellIndex < 0 || cellIndex >= _visibleToRealSlot.Length)
            return -1;
        return _visibleToRealSlot[cellIndex];
    }

    private int FindFirstEmptyBagSlotIndex()
    {
        if (_inv == null) return -1;
        for (int i = 0; i < _inv.Slots.Count; i++)
        {
            if (_inv.Slots[i].IsEmpty && !_inv.IsSlotEquipped(i)) return i;
        }
        return -1;
    }

    private void OnGridCellClicked(int cellIndex)
    {
        if (_inv == null) return;
        int realIndex = GetRealSlotIndexForCell(cellIndex);
        _selected = realIndex >= 0 ? realIndex : -1;
        GameAudioManager.Play(GameSfxCue.UiClick);
        Refresh();
    }

    private void OnGridCellRightClicked(int cellIndex)
    {
        if (_inv == null) return;
        int realIndex = GetRealSlotIndexForCell(cellIndex);
        if (realIndex < 0) return;
        var slot = _inv.GetSlot(realIndex);
        if (slot == null || slot.IsEmpty || slot.item == null) return;

        _selected = realIndex;
        if (slot.item.IsEquippable)
            _inv.EquipItem(realIndex);
        else if (slot.item.IsUsable)
            _inv.UseItem(realIndex);
        HideTooltip();
        Refresh();
    }

    private void OnEquipSlotRightClicked(EquipmentSlotType slotType)
    {
        if (_inv == null) return;
        if (_inv.UnequipSlot(slotType))
        {
            GameAudioManager.Play(GameSfxCue.UiClick);
            Refresh();
        }
    }

    private void OnSortBagClicked()
    {
        if (_inv == null) return;
        if (_inv.SortBag())
        {
            _selected = -1;
            GameAudioManager.Play(GameSfxCue.UiClick);
            Refresh();
        }
    }

    private void OpenUnifiedAstrolabeSettingsFromBook()
    {
        if (!_open) return;
        GameAudioManager.Play(GameSfxCue.UiClick);
        if (_panel != null) _panel.SetActive(false);
        LobbyOptionsPanelUI.OpenFullScreenInGame(() =>
        {
            if (this != null && _open && _panel != null)
            {
                _panel.SetActive(true);
                Refresh();
            }
        }, LobbyOptionsPanelUI.SettingsTab.General);
    }

    private void OnDropClicked()
    {
        // ปิดระบบ Drop ของออกจากตัวผู้เล่นตามคำขอ
    }

    private void LegacyOnDropClickedDisabled()
    {
        if (_inv == null || _selected < 0) return;
        var slot = _inv.GetSlot(_selected);
        if (slot == null || slot.IsEmpty || slot.item == null) return;

        if (_inv.IsSlotLocked(_selected))
        {
            PlayerStatusHud.Instance?.ShowToast(
                GameLocalization.T("Unlock this item first before dropping.", "กรุณาปลดล็อกไอเทมนี้ก่อนทิ้ง"),
                new Color(1f, 0.72f, 0.28f));
            return;
        }

        // ขอคำยืนยันก่อนทิ้งของหายาก (Rare / Epic / Legendary) หรืออุปกรณ์ที่ตีบวกแล้ว (+1 ขึ้นไป)
        bool isValuable = slot.item.tier >= ItemTier.Rare || slot.enhancementLevel > 0;
        if (isValuable)
        {
            ShowDropConfirm(_selected, slot);
            return;
        }

        _inv.DropItem(_selected);
    }

    private void ShowDropConfirm(int slotIndex, InventorySlot slot)
    {
        if (slot == null || slot.item == null) return;
        string enhTag = slot.enhancementLevel > 0 ? $" +{slot.enhancementLevel}" : string.Empty;
        string tierName = GameLocalization.TierName(slot.item.tier);
        int capturedIdx = slotIndex;

        GameAudioManager.Play(GameSfxCue.Warning);
        GrimoireConfirmModalUI.Show(
            GameLocalization.T("DROP VALUABLE ITEM?", "ยืนยันการทิ้งไอเทมมีค่า?"),
            GameLocalization.Tf(
                "Drop {0}{1} [{2}] onto the ground?\n\nTip: Use Lock to protect rare or enhanced gear.",
                "ต้องการทิ้ง {0}{1} [{2}] ลงพื้นหรือไม่?\n\nเคล็ดลับ: กดปุ่ม 'ล็อก' เพื่อป้องกันการเผลอทิ้งหรือขายอุปกรณ์มีค่า",
                slot.item.displayName, enhTag, tierName),
            GameLocalization.T("DROP ITEM", "ทิ้งไอเทม"),
            GameLocalization.T("CANCEL", "ยกเลิก"),
            () =>
            {
                if (_inv != null && capturedIdx >= 0)
                    _inv.DropItem(capturedIdx);
            },
            isDanger: true);
    }

    private void HideDropConfirm()
    {
        _pendingDropSlotIndex = -1;
        if (_dropConfirmOverlay != null && _dropConfirmOverlay.activeSelf)
            _dropConfirmOverlay.SetActive(false);
    }

    private void BuildDropConfirmOverlay()
    {
        var scrim = MakeImage(_panel.transform, "DropConfirmOverlay", new Color(0.03f, 0.02f, 0.015f, 0.76f));
        FillWithPadding(scrim.rectTransform, 0f);
        _dropConfirmOverlay = scrim.gameObject;

        var frame = MakeImage(scrim.transform, "DropConfirmFrame", Color.white);
        GrimoireTheme.ApplySliced(frame, GrimoireTheme.GetLeatherCoverSprite(), Color.white);
        UITheme.AddShadow(frame.gameObject, 6f);
        var frt = frame.rectTransform;
        frt.anchorMin = frt.anchorMax = frt.pivot = new Vector2(0.5f, 0.5f);
        frt.sizeDelta = new Vector2(468f, 236f);
        frt.anchoredPosition = Vector2.zero;

        var page = MakeImage(frt, "Parchment", Color.white);
        GrimoireTheme.ApplySliced(page, GrimoireTheme.GetParchmentPageSprite(), Color.white);
        FillWithPadding(page.rectTransform, 14f);

        MakeLabel(page.transform, "Title", "CONFIRM DROP VALUABLE ITEM", 15, FontStyle.Bold, TextAnchor.MiddleCenter,
            GrimoireTheme.InkCrimson, 14f, 12f, 412f, 26f);

        _dropConfirmBodyText = MakeLabel(page.transform, "Body", "", 13, FontStyle.Bold, TextAnchor.MiddleCenter,
            GrimoireTheme.InkPrimary, 18f, 46f, 404f, 92f);

        MakeWoodButton(page.transform, "CancelDropBtn", "Cancel", 36f, 152f, 170f, 40f, () =>
        {
            GameAudioManager.Play(GameSfxCue.UiClick);
            HideDropConfirm();
        }, out _);

        MakeWoodButton(page.transform, "ConfirmDropBtn", "Drop Item", 234f, 152f, 170f, 40f, () =>
        {
            int idx = _pendingDropSlotIndex;
            HideDropConfirm();
            if (idx >= 0 && _inv != null)
                _inv.DropItem(idx);
        }, out Text confirmTxt);
        confirmTxt.color = new Color(1.0f, 0.72f, 0.66f, 1f);

        _dropConfirmOverlay.SetActive(false);
    }

    private void OnUseOrAutoClick()
    {
        if (_inv == null || _selected < 0) return;
        _inv.UseItem(_selected);
    }

    private void OnEquipOrTargetClick()
    {
        if (_inv == null || _selected < 0) return;
        var slot = _inv.GetSlot(_selected);
        if (slot != null && !slot.IsEmpty && slot.item != null && slot.item.IsUsable)
        {
            if (_inv.TryAutoAssignConsumableToHotbar(_selected, out int hSlot))
            {
                GameAudioManager.Play(GameSfxCue.UiClick);
                PlayerStatusHud.Instance?.ShowToast(
                    GameLocalization.Tf("Equipped {0} -> Hotbar [{1}]", "ติดตั้ง {0} ลงช่องลัด [{1}] แล้ว!", slot.item.displayName, hSlot + 2),
                    GrimoireTheme.BrassGoldBright, 2.2f);
                Refresh();
            }
            return;
        }
        _inv.EquipItem(_selected);
    }

    private void OnCellBeginDrag(int cellIndex, PointerEventData eventData)
    {
        if (!_open || _inv == null) return;
        int realIndex = GetRealSlotIndexForCell(cellIndex);
        var slot = _inv.GetSlot(realIndex);
        if (slot == null || slot.IsEmpty || slot.item == null) return;

        _draggingFromIndex = realIndex;
        HideTooltip();

        Color tierCol = ItemData.GetItemTierColor(slot.item);
        _dragGhostBorder.color = tierCol;
        _dragGhostIcon.sprite = HudIcons.GetForItem(slot.item);
        _dragGhostIcon.color = HudIcons.GetIconTintColor(slot.item);
        _dragGhostObj.SetActive(true);
        UpdateDragGhostPosition(eventData);
    }

    private void OnCellDrag(PointerEventData eventData)
    {
        if (_draggingFromIndex < 0 || _dragGhostObj == null || !_dragGhostObj.activeSelf) return;
        UpdateDragGhostPosition(eventData);
    }

    private void OnCellDrop(int targetCellIndex)
    {
        int from = _draggingFromIndex;
        EndDragGhost();
        if (from < 0 || _inv == null) return;

        int targetRealIndex = GetRealSlotIndexForCell(targetCellIndex);
        if (targetRealIndex < 0) targetRealIndex = FindFirstEmptyBagSlotIndex();
        if (targetRealIndex < 0 || from == targetRealIndex) return;

        if (_inv.SwapOrMoveSlots(from, targetRealIndex))
        {
            _selected = targetRealIndex;
            Refresh();
        }
    }

    private void OnEquipSlotDrop(EquipmentSlotType targetSlotType)
    {
        int from = _draggingFromIndex;
        EndDragGhost();
        if (from < 0 || _inv == null) return;

        if (_inv.EquipFromDrag(from, targetSlotType))
        {
            _selected = -1;
            Refresh();
        }
    }

    private void OnCellEndDrag() => EndDragGhost();

    private void EndDragGhost()
    {
        _draggingFromIndex = -1;
        if (_dragGhostObj != null && _dragGhostObj.activeSelf)
            _dragGhostObj.SetActive(false);
    }

    private void UpdateDragGhostPosition(PointerEventData eventData)
    {
        if (_panel == null || _dragGhostRect == null) return;
        if (RectTransformUtility.ScreenPointToLocalPointInRectangle(
                (RectTransform)_panel.transform, eventData.position, eventData.pressEventCamera, out Vector2 localPoint))
        {
            _dragGhostRect.localPosition = localPoint;
        }
    }

    // ------------------------------------------------------------------ Hover Tooltip

    private void OnCellHoverEnter(int cellIndex)
    {
        _hoveredCellIndex = cellIndex;
        int realIndex = GetRealSlotIndexForCell(cellIndex);
        if (!_open || _draggingFromIndex >= 0 || _inv == null || realIndex < 0 || realIndex >= _inv.Slots.Count)
        {
            HideTooltip();
            return;
        }

        var slot = _inv.Slots[realIndex];
        if (slot == null || slot.IsEmpty) { HideTooltip(); return; }

        var item = slot.item;
        int enh = slot.enhancementLevel;
        _tooltipTitle.color = ItemData.GetItemTierColor(item);
        string enhSuffix = enh > 0 ? $" +{enh}" : "";
        _tooltipTitle.text = $"{item.displayName}{enhSuffix}\n[{GameLocalization.TierName(item.tier)} {FormatItemCategory(item)}]";

        string body = BuildItemStatSummary(item, enh, includeDesc: true);
        bool isEquippedSlot = _inv.IsSlotEquipped(realIndex);
        bool classRestricted = item.IsEquippable && !_inv.CanLocalPlayerEquip(item, out _);
        string compare = classRestricted
            ? GameLocalization.T(
                "<color=#FF7868>✕ Class Restricted — Cannot equip (Sellable at Shop)</color>",
                "<color=#FF7868>✕ อุปกรณ์ต่างคลาส — ใส่ไม่ได้ (แต่ขายร้านค้าได้ปกติ)</color>")
            : BuildEquippedCompareText(item, enh, isEquippedSlot, darkBackground: true);
        bool hasCompare = !string.IsNullOrEmpty(compare);
        _tooltipBody.text = hasCompare ? $"{body}\n\n{compare}" : body;
        _tooltipRect.sizeDelta = new Vector2(356f, hasCompare ? 238f : 164f);

        _tooltipRect.gameObject.SetActive(true);
        UpdateHoverTooltipPosition();
    }

    private string BuildEquippedCompareText(ItemData candidate, int candEnh, bool isAlreadyEquipped = false, bool darkBackground = true)
    {
        if (candidate == null || !candidate.IsEquippable || _inv == null) return string.Empty;

        string colUp = darkBackground ? "#4CF59A" : "#147A4B";
        string colDown = darkBackground ? "#FF6B6B" : "#A62828";
        string colGold = darkBackground ? "#F0CC70" : "#8A5E14";
        string colSame = darkBackground ? "#C8C0B0" : "#5B4A38";

        if (isAlreadyEquipped)
            return GameLocalization.T(
                $"<color={colGold}>★ Currently Equipped</color>",
                $"<color={colGold}>★ กำลังสวมใส่อยู่</color>");

        EquipmentSlotType eqSlot = candidate.GetEquipmentSlot();
        var eqRef = _inv.GetEquippedRef(eqSlot);
        ItemData equipped = eqRef != null && !eqRef.IsEmpty ? eqRef.ResolveItem() : null;
        if (equipped == null)
            return GameLocalization.T(
                $"<color={colUp}>▲ Equipped Slot Empty — Direct Upgrade!</color>",
                $"<color={colUp}>▲ ช่องสวมใส่ว่าง — สวมใส่อัปเกรดได้ทันที!</color>");

        int eqEnh = eqRef.enhancementLevel;
        var diffs = new List<string>(6);
        AppendStatDelta(diffs, GameLocalization.T("ATK", "โจมตี"), candidate.GetEnhancedDamage(candEnh) - equipped.GetEnhancedDamage(eqEnh), colUp, colDown);
        AppendStatDelta(diffs, GameLocalization.T("HP", "เลือด"), candidate.GetEnhancedMaxHealth(candEnh) - equipped.GetEnhancedMaxHealth(eqEnh), colUp, colDown);
        AppendStatDelta(diffs, GameLocalization.T("STA", "สตามิน่า"), candidate.GetEnhancedMaxStamina(candEnh) - equipped.GetEnhancedMaxStamina(eqEnh), colUp, colDown);
        AppendStatDelta(diffs, GameLocalization.T("DEF", "ป้องกัน"), candidate.GetEnhancedDefense(candEnh) - equipped.GetEnhancedDefense(eqEnh), colUp, colDown);
        float spdDelta = candidate.GetEnhancedMoveSpeed(candEnh) - equipped.GetEnhancedMoveSpeed(eqEnh);
        if (Mathf.Abs(spdDelta) >= 0.005f)
        {
            string col = spdDelta > 0f ? colUp : colDown;
            string sign = spdDelta > 0f ? "+" : "";
            string arrow = spdDelta > 0f ? "▲" : "▼";
            string spdLbl = GameLocalization.T("SPD", "ความเร็ว");
            diffs.Add($"<color={col}>{sign}{spdDelta:0.00} {spdLbl} {arrow}</color>");
        }
        int critDeltaPct = Mathf.RoundToInt((candidate.critChanceBonus - equipped.critChanceBonus) * 100f);
        if (critDeltaPct != 0)
        {
            string col = critDeltaPct > 0 ? colUp : colDown;
            string sign = critDeltaPct > 0 ? "+" : "";
            string arrow = critDeltaPct > 0 ? "▲" : "▼";
            string critLbl = GameLocalization.T("CRIT", "คริ");
            diffs.Add($"<color={col}>{sign}{critDeltaPct}% {critLbl} {arrow}</color>");
        }

        string eqEnhTag = eqEnh > 0 ? $" +{eqEnh}" : "";
        string deltaLine = diffs.Count > 0
            ? string.Join("   ", diffs)
            : GameLocalization.T($"<color={colSame}>= Identical Stats</color>", $"<color={colSame}>= ค่าสถานะเท่ากัน</color>");
        string header = GameLocalization.Tf(
            $"<color={colGold}>vs Equipped ({{0}}{{1}}):</color>",
            $"<color={colGold}>เทียบกับที่สวมใส่ ({{0}}{{1}}):</color>",
            equipped.displayName, eqEnhTag);
        return $"{header}\n{deltaLine}";
    }

    private static void AppendStatDelta(List<string> list, string name, int delta, string colUp, string colDown)
    {
        if (delta == 0) return;
        string col = delta > 0 ? colUp : colDown;
        string sign = delta > 0 ? "+" : "";
        string arrow = delta > 0 ? "▲" : "▼";
        list.Add($"<color={col}>{sign}{delta} {name} {arrow}</color>");
    }

    private void OnCellHoverExit(int cellIndex)
    {
        if (_hoveredCellIndex == cellIndex)
        {
            _hoveredCellIndex = -1;
            HideTooltip();
        }
    }

    private void HideTooltip()
    {
        if (_tooltipRect != null && _tooltipRect.gameObject.activeSelf)
            _tooltipRect.gameObject.SetActive(false);
    }

    private void UpdateHoverTooltipPosition()
    {
        if (_tooltipRect == null || !_tooltipRect.gameObject.activeSelf || _hoveredCellIndex < 0 || _hoveredCellIndex >= _slotBorders.Length)
            return;

        var slotRt = _slotBorders[_hoveredCellIndex].rectTransform;
        Vector3 worldTopRight = slotRt.TransformPoint(new Vector3(SlotSize + 10f, 0f, 0f));
        Vector2 localPos = _panel.transform.InverseTransformPoint(worldTopRight);
        localPos.x = Mathf.Clamp(localPos.x, -620f, 560f);
        localPos.y = Mathf.Clamp(localPos.y, -260f, 340f);
        _tooltipRect.localPosition = localPos;
    }

    // ------------------------------------------------------------------ Data Binding / Refresh

    public void Refresh()
    {
        if (!_open || _inv == null) return;

        var combat = PlayerCombat.Local;
        if (combat != null && !combat.IsSpawned) combat = null;
        var capsule = PlayerCapsule.Local;
        if (capsule != null && (capsule.Object == null || !capsule.Object.IsValid)) capsule = null;
        int gold = combat != null ? combat.NetworkGold : 0;

        if (_headerGoldText != null)
            _headerGoldText.text = $"{gold:N0} G";

        if (_headerStatsText != null)
        {
            bool isMaxLevel = combat != null && combat.IsMaxLevel;
            if (isMaxLevel)
                _headerStatsText.text = $"Lv.{PlayerCombat.MaxLevel} (MAX)  |  EXP MAX  |  {gold:N0} G";
            else
            {
                int nextExp = combat != null ? combat.ExpToNextLevel : 100;
                _headerStatsText.text = $"Lv.{_inv.Level}  |  EXP {_inv.Experience}/{nextExp}  |  {gold:N0} G";
            }
        }

        if (_activeTab == HubTab.Blacksmith)
            _activeTab = HubTab.Character;

        if (_activeTab == HubTab.Character)
        {
            RefreshCharacterPage(combat, capsule, gold);
            RefreshInventoryGrid();
            RefreshSelectedInspector();
        }
        else if (_activeTab == HubTab.Compendium)
        {
            RefreshCompendium();
        }
        // HubTab.WorldMap อัปเดตแผนที่และหมุดแบบเรียลไทม์ผ่าน GrimoireWorldMapView.Update()
    }

    private void RefreshCharacterPage(PlayerCombat combat, PlayerCapsule capsule, int gold)
    {
        // ชื่อ, เลเวล และแถบ EXP
        if (_charNameText != null)
        {
            string nick = capsule != null ? capsule.Nick.Value : null;
            _charNameText.text = string.IsNullOrEmpty(nick) ? "Adventurer" : nick;
        }

        bool isMaxLevel = combat != null && combat.IsMaxLevel;
        int lvl = combat != null ? Mathf.Clamp(combat.NetworkLevel, 1, PlayerCombat.MaxLevel) : _inv.Level;
        if (_charLevelText != null)
            _charLevelText.text = isMaxLevel ? $"Lv.{PlayerCombat.MaxLevel} MAX" : $"Lv.{lvl}";

        if (_expBarFill != null && _expBarText != null)
        {
            if (isMaxLevel)
            {
                _expBarFill.rectTransform.anchorMax = new Vector2(1f, 1f);
                _expBarText.text = $"EXP  MAX  (Lv.{PlayerCombat.MaxLevel})";
            }
            else
            {
                int curExp = combat != null ? combat.NetworkExperience : _inv.Experience;
                int nextExp = Mathf.Max(1, combat != null ? combat.ExpToNextLevel : 100);
                float expFrac = Mathf.Clamp01(curExp / (float)nextExp);
                _expBarFill.rectTransform.anchorMax = new Vector2(expFrac, 1f);
                _expBarText.text = $"EXP  {curExp:N0} / {nextExp:N0}  ({Mathf.RoundToInt(expFrac * 100f)}%)";
            }
        }

        // ช่องสวมใส่อุปกรณ์ 4 ช่อง (การ์ดพาร์ชเมนต์สว่าง + กรอบสี Tier คมบางรอบไอคอน ไม่บังไอคอน!)
        for (int i = 0; i < _equipWidgets.Length; i++)
        {
            var w = _equipWidgets[i];
            if (w == null) continue;
            var eqRef = _inv.GetEquippedRef(w.slotType);
            ItemData equipped = eqRef.ResolveItem();
            if (!eqRef.IsEmpty && equipped != null)
            {
                int enh = eqRef.enhancementLevel;
                Color tierCol = ItemData.GetItemTierColor(equipped);
                Color inkTier = GrimoireTheme.GetInkTierColor(equipped);

                GrimoireTheme.ApplySliced(w.border, GrimoireTheme.GetParchmentInsetSprite(), Color.Lerp(Color.white, tierCol, 0.10f));
                if (w.iconRarityOverlay != null)
                    w.iconRarityOverlay.color = tierCol;
                w.icon.sprite = HudIcons.GetForItem(equipped);
                w.icon.color = HudIcons.GetIconTintColor(equipped);
                w.nameText.text = enh > 0 ? $"{equipped.displayName} +{enh}" : equipped.displayName;
                w.nameText.color = inkTier;
                w.statText.text = BuildCompactEquipStatSummary(equipped, enh);
                w.unequipBtn.gameObject.SetActive(true);
            }
            else
            {
                GrimoireTheme.ApplySliced(w.border, GrimoireTheme.GetParchmentInsetSprite(), new Color(0.95f, 0.91f, 0.82f, 0.90f));
                if (w.iconRarityOverlay != null)
                    w.iconRarityOverlay.color = GrimoireTheme.BrassGoldDark;
                Sprite sil = GrimoireTheme.GetEmptyEquipmentSilhouette(w.slotType);
                w.icon.sprite = sil != null ? sil : GrimoireTheme.GetSlotIconForEquipment(w.slotType);
                w.icon.color = sil != null ? new Color(0.92f, 0.88f, 0.80f, 0.75f) : new Color(0.55f, 0.45f, 0.30f, 0.58f);
                w.nameText.text = GameLocalization.T("Empty Slot", "ช่องว่าง");
                w.nameText.color = GrimoireTheme.InkMuted;
                w.statText.text = "-";
                w.unequipBtn.gameObject.SetActive(false);
            }
        }

        // แถบพลัง HP/Stamina + ตารางค่าพลังรวม + อัปเกรดสเตตัส
        if (combat != null)
        {
            int curHp = Mathf.Max(0, combat.NetworkHealth);
            int maxHp = Mathf.Max(1, combat.MaxHealth);
            if (_hpBarFill != null) _hpBarFill.rectTransform.anchorMax = new Vector2(Mathf.Clamp01(curHp / (float)maxHp), 1f);
            if (_hpBarText != null) _hpBarText.text = $"HP  {curHp} / {maxHp}";

            float curSta = Mathf.Max(0f, combat.CurrentStamina);
            float maxSta = Mathf.Max(1f, combat.MaxStamina);
            if (_staBarFill != null) _staBarFill.rectTransform.anchorMax = new Vector2(Mathf.Clamp01(curSta / maxSta), 1f);
            if (_staBarText != null) _staBarText.text = $"STA  {curSta:0} / {maxSta:0}";

            float spd = capsule != null ? capsule.TotalMoveSpeed : 6f;
            float aspdPct = combat.TotalAttackSpeedMultiplier * 100f;
            string baseStats = GameLocalization.Tf(
                "ATK: {0}  •  DEF: {1}  •  SPD: {2:0.00} m/s  •  ASPD: {3:0}%  •  Cap STA: {4:0}\nCRIT: Skill-Based (Combo Finisher / Perfect Parry / Backstab)",
                "โจมตี: {0}  •  ป้องกัน: {1}  •  เดิน: {2:0.00} ม./วิ  •  ตีไว: {3:0}%  •  STA สูงสุด: {4:0}\nคริติคอล: ตามฝีมือ (คอมโบปิดท้าย / ปัดป้องสมบูรณ์ / แทงข้างหลัง)",
                combat.TotalAttackDamage, combat.TotalDefense, spd, aspdPct, PlayerCombat.HardMaxStaminaCap);
            string setSummary = _inv != null ? _inv.ActiveSetBonusSummary : string.Empty;
            _totalStatsText.text = string.IsNullOrEmpty(setSummary)
                ? baseStats
                : $"{baseStats}\n<color=#7A2B12>{setSummary.Replace("\n", "  |  ")}</color>";

            int pts = combat.NetworkUnspentStatPoints;
            _statPointsText.text = GameLocalization.Tf("Available Pts: {0}   •   {1:N0} G", "แต้มคงเหลือ: {0}   •   {1:N0} ทอง", pts, gold);
            _statPointsText.color = pts > 0 ? GrimoireTheme.InkCrimson : GrimoireTheme.InkSecondary;

            int[] statVals = { combat.StatPointsSTR, combat.StatPointsVIT, combat.StatPointsEND, combat.StatPointsAGI };
            PlayerStatType[] statTypes = { PlayerStatType.STR, PlayerStatType.VIT, PlayerStatType.END, PlayerStatType.AGI };
            for (int i = 0; i < _statWidgets.Length; i++)
            {
                var sw = _statWidgets[i];
                int curVal = statVals[i];
                PlayerStatType st = i < statTypes.Length ? statTypes[i] : PlayerStatType.STR;
                bool isCapped = !PlayerCombat.CanAllocateStat(st, curVal, combat.MaxStamina, PlayerCombat.HardMaxStaminaCap);
                int ptCost = PlayerCombat.GetAttributeUpgradePointCost(curVal);
                int goldCost = PlayerCombat.GetAttributeUpgradeGoldCost(curVal);
                bool canUpgrade = !isCapped && pts >= ptCost && gold >= goldCost;

                sw.valueText.text = curVal.ToString();
                if (isCapped)
                {
                    sw.costText.text = st == PlayerStatType.END
                        ? GameLocalization.Tf("MAX ({0:0} STA)", "เต็ม ({0:0} STA)", PlayerCombat.HardMaxStaminaCap)
                        : GameLocalization.Tf("MAX ({0})", "เต็ม ({0})", PlayerCombat.GetStatPointCap(st));
                    sw.costText.color = GrimoireTheme.InkCrimson;
                }
                else
                {
                    sw.costText.text = GameLocalization.Tf("{0}pt + {1}g", "{0} แต้ม + {1} ทอง", ptCost, goldCost);
                    sw.costText.color = canUpgrade ? GrimoireTheme.InkEmerald : GrimoireTheme.InkMuted;
                }
                sw.plusBtn.interactable = canUpgrade;
                var plusTxt = sw.plusBtn.GetComponentInChildren<Text>();
                if (plusTxt != null)
                {
                    plusTxt.text = isCapped ? "MAX" : "+";
                    plusTxt.color = canUpgrade ? GrimoireTheme.BrassGoldBright : new Color(0.80f, 0.78f, 0.74f, 0.48f);
                }
            }
        }
    }

    public void JumpBagToPage(int pageIndex)
    {
        if (_bagScrollRect == null) return;
        _bagScrollRect.verticalNormalizedPosition = pageIndex <= 0 ? 1f : 0f;
        UpdateBagPageButtonHighlights();
    }

    private void UpdateBagPageButtonHighlights()
    {
        if (_bagScrollRect == null || _page1BtnBg == null || _page2BtnBg == null) return;
        bool onPage1 = _bagScrollRect.verticalNormalizedPosition >= 0.5f;
        _page1BtnBg.color = onPage1 ? new Color(1.12f, 1.02f, 0.85f, 1f) : new Color(0.76f, 0.72f, 0.66f, 0.90f);
        _page2BtnBg.color = !onPage1 ? new Color(1.12f, 1.02f, 0.85f, 1f) : new Color(0.76f, 0.72f, 0.66f, 0.90f);
        if (_page1BtnText != null) _page1BtnText.color = onPage1 ? GrimoireTheme.BrassGoldBright : GrimoireTheme.WaxSealText;
        if (_page2BtnText != null) _page2BtnText.color = !onPage1 ? GrimoireTheme.BrassGoldBright : GrimoireTheme.WaxSealText;
    }

    private static bool MatchesBagFilter(ItemData item, BagFilterMode filter)
    {
        if (filter == BagFilterMode.All || item == null) return true;
        return filter switch
        {
            BagFilterMode.Weapons => item.GetEquipmentSlot() == EquipmentSlotType.Sword,
            BagFilterMode.Armor => item.GetEquipmentSlot() == EquipmentSlotType.Shield
                || item.GetEquipmentSlot() == EquipmentSlotType.Armor
                || item.GetEquipmentSlot() == EquipmentSlotType.Pants,
            BagFilterMode.Consumables => item.type == ItemType.Consumable,
            _ => true
        };
    }

    private void RefreshInventoryGrid()
    {
        for (int f = 0; f < _bagFilterRings.Length; f++)
        {
            if (_bagFilterRings[f] != null)
            {
                bool active = (int)_bagFilter == f;
                _bagFilterRings[f].color = active ? GrimoireTheme.BrassGoldBright : new Color(0.35f, 0.27f, 0.18f, 0.45f);
            }
        }

        var slots = _inv.Slots;
        var visibleList = new List<int>(_slotBgs.Length);
        var emptyList = new List<int>(_slotBgs.Length);
        int totalBagItems = 0;
        for (int r = 0; r < slots.Count; r++)
        {
            if (_inv.IsSlotEquipped(r)) continue;
            if (!slots[r].IsEmpty)
            {
                totalBagItems++;
                if (MatchesBagFilter(slots[r].item, _bagFilter))
                    visibleList.Add(r);
            }
            else
            {
                emptyList.Add(r);
            }
        }

        if (_bagTitleText != null)
        {
            _bagTitleText.text = _bagFilter == BagFilterMode.All
                ? GameLocalization.Tf("INVENTORY BAG  ({0} / {1})", "กระเป๋าสัมภาระ  ({0} / {1})", totalBagItems, _inv.Capacity)
                : GameLocalization.Tf("INVENTORY BAG  ({0} shown / {1})", "กระเป๋าสัมภาระ  (แสดง {0} / {1})", visibleList.Count, totalBagItems);
        }
        UpdateBagPageButtonHighlights();

        for (int cell = 0; cell < _slotBgs.Length; cell++)
        {
            int realIdx = cell < visibleList.Count
                ? visibleList[cell]
                : (cell - visibleList.Count < emptyList.Count ? emptyList[cell - visibleList.Count] : -1);
            _visibleToRealSlot[cell] = realIdx;

            var s = realIdx >= 0 ? slots[realIdx] : null;
            bool selected = realIdx >= 0 && realIdx == _selected;

            if (s == null || s.IsEmpty)
            {
                _slotBorders[cell].color = selected ? GrimoireTheme.BrassGoldBright : new Color(0.52f, 0.42f, 0.27f, 0.65f);
                _slotBgs[cell].color = selected ? GrimoireTheme.ParchmentSlotSelected : GrimoireTheme.ParchmentSlotEmpty;
                _slotIcons[cell].gameObject.SetActive(false);
                if (_slotClassLockOverlays != null && cell < _slotClassLockOverlays.Length && _slotClassLockOverlays[cell] != null)
                    _slotClassLockOverlays[cell].SetActive(false);
                _slotQtyLabels[cell].text = "";
                continue;
            }

            bool classRestricted = s.item.IsEquippable && !_inv.CanLocalPlayerEquip(s.item, out _);
            Color tierColor = classRestricted ? new Color(0.46f, 0.46f, 0.50f, 0.90f) : ItemData.GetItemTierColor(s.item);
            _slotBorders[cell].color = selected ? GrimoireTheme.BrassGoldBright : tierColor;
            // พื้นช่องโทนเข้มนุ่มเพื่อให้ไอคอนสี Tier สว่างคมชัด (หากต่างคลาสจะขึ้นเป็นล็อกสีเทา #6)
            _slotBgs[cell].color = classRestricted
                ? new Color(0.18f, 0.18f, 0.20f, 0.94f)
                : (selected
                    ? Color.Lerp(new Color(0.32f, 0.25f, 0.16f, 0.98f), tierColor, 0.28f)
                    : Color.Lerp(new Color(0.22f, 0.17f, 0.12f, 0.92f), tierColor, 0.14f));

            _slotIcons[cell].gameObject.SetActive(true);
            _slotIcons[cell].sprite = HudIcons.GetForItem(s.item);
            _slotIcons[cell].color = classRestricted
                ? new Color(0.42f, 0.42f, 0.45f, 0.78f)
                : HudIcons.GetIconTintColor(s.item);

            if (_slotClassLockOverlays != null && cell < _slotClassLockOverlays.Length && _slotClassLockOverlays[cell] != null)
                _slotClassLockOverlays[cell].SetActive(classRestricted);

            if (s.isLocked)
            {
                _slotQtyLabels[cell].text = s.enhancementLevel > 0 ? $"[L]+{s.enhancementLevel}" : "[L]";
                _slotQtyLabels[cell].color = new Color(1f, 0.48f, 0.42f, 1f);
            }
            else if (s.enhancementLevel > 0)
            {
                _slotQtyLabels[cell].text = $"+{s.enhancementLevel}";
                _slotQtyLabels[cell].color = new Color(0.45f, 0.98f, 0.68f, 1f);
            }
            else
            {
                _slotQtyLabels[cell].text = s.quantity > 1 ? $"x{s.quantity}" : "";
                _slotQtyLabels[cell].color = GrimoireTheme.WaxSealText;
            }
        }
    }

    private void RefreshSelectedInspector()
    {
        var slots = _inv.Slots;
        InventorySlot sel = (_selected >= 0 && _selected < slots.Count) ? slots[_selected] : null;

        if (sel == null || sel.IsEmpty)
        {
            _detailRarityBar.color = GrimoireTheme.BrassGoldDark;
            _detailTitleText.text = GameLocalization.T("Select an item to inspect.", "เลือกไอเทมเพื่อดูรายละเอียด");
            _detailTitleText.color = GrimoireTheme.InkPrimary;
            _detailBodyText.text = GameLocalization.T(
                "Tip: Drag gear onto the 4 Equipment slots on the Left Page, or drag potions onto Hotbar [2-7] below. Drag on your 3D character to rotate!",
                "เคล็ดลับ: ลากอุปกรณ์ไปใส่ช่องสวมใส่ 4 ช่องด้านซ้าย หรือลากยาไปวางบนแถบ [2-7] ด้านล่าง และลากบนตัวละคร 3D เพื่อหมุนดูได้!");
            _useBtn.interactable = false;
            _equipBtn.interactable = _dropBtn.interactable = false;
            if (_lockBtn != null) _lockBtn.interactable = false;
            if (_lockBtnText != null) _lockBtnText.text = GameLocalization.T("Lock", "ล็อก");
            _equipBtnText.text = GameLocalization.T("Equip", "สวมใส่");
            return;
        }

        var item = sel.item;
        int enh = sel.enhancementLevel;
        bool classRestricted = item.IsEquippable && !_inv.CanLocalPlayerEquip(item, out string classReason);
        Color inkTier = classRestricted ? new Color(0.42f, 0.42f, 0.45f, 1f) : GrimoireTheme.GetInkTierColor(item);
        _detailRarityBar.color = classRestricted ? new Color(0.48f, 0.48f, 0.52f, 1f) : ItemData.GetItemTierColor(item);
        _detailTitleText.color = inkTier;
        string enhSuffix = enh > 0 ? $" +{enh}" : "";
        string lockSuffix = sel.isLocked ? GameLocalization.T(" [LOCKED]", " [ล็อก]") : "";
        string classTag = classRestricted ? GameLocalization.T(" [CLASS LOCKED]", " [ต่างคลาส]") : "";
        _detailTitleText.text = $"{item.displayName}{enhSuffix}{lockSuffix}{classTag}   [{GameLocalization.TierName(item.tier)} {GameLocalization.ItemTypeName(item.type)}]";
        bool isEquippedSlot = _inv.IsSlotEquipped(_selected);
        string compareLine = classRestricted
            ? GameLocalization.T(
                "<color=#A62828>✕ Wrong Class — Cannot equip (can still be sold at Shop)</color>",
                "<color=#A62828>✕ อุปกรณ์ต่างคลาส — ใช้งานไม่ได้ (แต่ขายที่ร้านค้าได้ปกติ)</color>")
            : BuildEquippedCompareText(item, enh, isEquippedSlot, darkBackground: false);
        string bodyText = GameLocalization.Tf("Bag Slot #{0}  •  Qty: {1}/{2}\n", "ช่องกระเป๋า #{0}  •  จำนวน: {1}/{2}\n", _selected + 1, sel.quantity, item.MaxStackSize) +
                          BuildItemStatSummary(item, enh, includeDesc: true);
        if (!string.IsNullOrEmpty(compareLine))
            bodyText += "\n" + compareLine;
        _detailBodyText.supportRichText = true;
        _detailBodyText.text = bodyText;

        _useBtn.interactable = item.IsUsable || CraftingCatalog.IsForgeCatalyst(item);
        _equipBtn.interactable = (item.IsEquippable && !classRestricted) || item.IsUsable;
        _equipBtnText.text = item.IsUsable
            ? GameLocalization.T("To Hotbar", "ใส่ช่องลัด")
            : (classRestricted
                ? GameLocalization.T("Locked", "ต่างคลาส")
                : (_inv.IsSlotEquipped(_selected)
                    ? GameLocalization.T("Unequip", "ถอดออก")
                    : GameLocalization.T("Equip", "สวมใส่")));
        if (_lockBtn != null) _lockBtn.interactable = true;
        if (_lockBtnText != null) _lockBtnText.text = sel.isLocked
            ? GameLocalization.T("Unlock", "ปลดล็อก")
            : GameLocalization.T("Lock", "ล็อก");
        _dropBtn.interactable = item.droppable && !_inv.IsSlotEquipped(_selected) && !sel.isLocked;
    }

    // ------------------------------------------------------------------ Item Compendium Spread

    public void RefreshCompendium()
    {
        for (int i = 0; i < 6; i++)
        {
            bool active = (int)_compCategory == i;
            if (_compCatBgs[i] != null)
                _compCatBgs[i].color = active ? new Color(1.12f, 1.02f, 0.85f, 1f) : new Color(0.78f, 0.73f, 0.66f, 0.90f);
            if (_compCatTexts[i] != null)
                _compCatTexts[i].color = active ? GrimoireTheme.BrassGoldBright : GrimoireTheme.WaxSealText;
        }

        if (_compListContent == null) return;
        for (int i = 0; i < _compEntryObjects.Count; i++)
        {
            if (_compEntryObjects[i] != null) Destroy(_compEntryObjects[i]);
        }
        _compEntryObjects.Clear();

        var filtered = new List<ItemData>();
        foreach (var kv in ItemRegistry.All)
        {
            var item = kv.Value;
            if (item == null || ItemRegistry.IsRemovedJunkItem(item.itemId)) continue;
            if (!MatchesCompendiumCategory(item, _compCategory)) continue;
            filtered.Add(item);
        }

        filtered.Sort((a, b) =>
        {
            int c = a.tier.CompareTo(b.tier);
            if (c != 0) return c;
            return string.Compare(a.displayName, b.displayName, StringComparison.Ordinal);
        });

        ItemData selectedItem = null;
        for (int i = 0; i < filtered.Count; i++)
        {
            var item = filtered[i];
            if (item.itemId == _selectedCompItemId) selectedItem = item;
            bool isSelected = item.itemId == _selectedCompItemId;
            Color tc = ItemData.GetItemTierColor(item);
            Color inkTier = GrimoireTheme.GetInkTierColor(item);

            var rowBorder = MakeImage(_compListContent, "CompEntry_" + item.itemId, isSelected ? GrimoireTheme.BrassGoldBright : GrimoireTheme.BrassGoldDark);
            GrimoireTheme.ApplySliced(rowBorder, GrimoireTheme.GetSlotGoldSprite(), isSelected ? GrimoireTheme.BrassGoldBright : GrimoireTheme.BrassGoldDark);
            var le = rowBorder.gameObject.AddComponent<LayoutElement>();
            le.preferredHeight = 60f;
            le.minHeight = 60f;

            var rowBg = MakeImage(rowBorder.transform, "Bg", GrimoireTheme.GetSlotTierTint(item, isSelected));
            FillWithPadding(rowBg.rectTransform, 4f);
            var btn = rowBg.gameObject.AddComponent<Button>();
            btn.targetGraphic = rowBg;
            ItemData captured = item;
            btn.onClick.AddListener(() =>
            {
                _selectedCompItemId = captured.itemId;
                GameAudioManager.Play(GameSfxCue.UiClick);
                RefreshCompendium();
            });

            var icon = MakeImage(rowBg.transform, "Icon", HudIcons.GetIconTintColor(item));
            icon.sprite = HudIcons.GetForItem(item);
            icon.preserveAspect = true;
            icon.raycastTarget = false;
            Place(icon.rectTransform, 8f, 6f, 40f, 40f);

            MakeLabel(rowBg.transform, "Title", item.displayName, 13, FontStyle.Bold, TextAnchor.UpperLeft,
                inkTier, 54f, 6f, 368f, 22f);
            MakeLabel(rowBg.transform, "Meta", $"{ItemData.GetTierDisplayName(item.tier)}  •  {FormatItemCategory(item)}", 11, FontStyle.Normal, TextAnchor.LowerLeft,
                GrimoireTheme.InkSecondary, 54f, 28f, 368f, 18f);

            _compEntryObjects.Add(rowBorder.gameObject);
        }

        if (selectedItem == null && filtered.Count > 0)
        {
            selectedItem = filtered[0];
            _selectedCompItemId = selectedItem.itemId;
        }

        RenderCompendiumDetail(selectedItem);
    }

    private static bool MatchesCompendiumCategory(ItemData item, CompendiumCategory cat)
    {
        if (cat == CompendiumCategory.All) return true;
        return cat switch
        {
            CompendiumCategory.Weapons => item.GetEquipmentSlot() == EquipmentSlotType.Sword,
            CompendiumCategory.Shields => item.GetEquipmentSlot() == EquipmentSlotType.Shield,
            CompendiumCategory.Armor => item.GetEquipmentSlot() == EquipmentSlotType.Armor,
            CompendiumCategory.Pants => item.GetEquipmentSlot() == EquipmentSlotType.Pants,
            CompendiumCategory.Consumables => item.type == ItemType.Consumable,
            _ => true
        };
    }

    private void RenderCompendiumDetail(ItemData item)
    {
        if (item == null)
        {
            _compDetailBorder.color = GrimoireTheme.BrassGoldDark;
            _compDetailIcon.gameObject.SetActive(false);
            _compDetailTitle.text = GameLocalization.T("No items in this category.", "ไม่มีไอเทมในหมวดนี้");
            _compDetailSubtitle.text = "";
            _compDetailUsage.text = "";
            _compDetailStats.text = "";
            return;
        }

        Color tc = ItemData.GetItemTierColor(item);
        Color inkTier = GrimoireTheme.GetInkTierColor(item);
        _compDetailBorder.color = tc;
        _compDetailIcon.gameObject.SetActive(true);
        _compDetailIcon.sprite = HudIcons.GetForItem(item);
        _compDetailIcon.color = HudIcons.GetIconTintColor(item);

        _compDetailTitle.color = inkTier;
        _compDetailTitle.text = item.displayName;
        _compDetailSubtitle.color = GrimoireTheme.InkSecondary;
        _compDetailSubtitle.text = GameLocalization.Tf(
            "Rarity: {0}   •   Category: {1}\nMax Stack: {2}",
            "ระดับ: {0}   •   หมวดหมู่: {1}\nซ้อนได้สูงสุด: {2}",
            GameLocalization.TierName(item.tier), FormatItemCategory(item), item.MaxStackSize);

        _compDetailUsage.text = BuildCompendiumUsageGuide(item);
        _compDetailStats.text = BuildCompendiumFullStats(item);
    }

    private static string BuildCompendiumUsageGuide(ItemData item)
    {
        string desc = string.IsNullOrEmpty(item.description) ? "" : item.description + "\n\n";
        if (FishingCatalog.TryGetRodTierByItemId(item.itemId, out _))
        {
            return desc +
                "• Place on Hotbar [2-7] OR press [K] near any lake, swamp, or coast to draw this Fishing Rod.\n" +
                "• Hold [LMB] to cast into the water, watch for bites, and click/hold [LMB] to reel! Press [RMB] to Surge Counter during blue glow.\n" +
                "• Visit Angler Kai [G] or [L] to view Fishpedia, upgrade Rod & Reel, buy bait, or turn in daily bounties.";
        }
        if (item.type == ItemType.Consumable)
        {
            return desc +
                "• Drag this item from your Inventory Bag onto Hotbar slots [2-7] at the bottom of the screen for instant activation during combat.\n" +
                "• Using a potion triggers the Buff animation across Photon Fusion Shared Mode.";
        }

        return item.GetEquipmentSlot() switch
        {
            EquipmentSlotType.Sword => desc +
                $"• Class Required: {(item.requiredClass == CombatClassType.Magic ? "Mage (Elara) ONLY" : "GreatSword (Aurelia) ONLY")}\n" +
                "• Equip in the WEAPON slot (removed from bag grid while equipped).\n" +
                "• Press [1] outside Safe Zone to Draw/Sheathe. [LMB] 3-Hit Combo, [RMB] Heavy Attack, [Q]/[Z]/[X] Skills.\n" +
                "• Enhances with flat ATK (+1 to +3 per level) up to +15 (Awakening +11..+15) at the Town Blacksmith [G].",
            EquipmentSlotType.Shield => desc +
                $"• Where Winds Meet Guard System ([F] Block — ZERO Stamina Cost!):\n" +
                $"• {FormatShieldGuardTierLine(item, 0)} (At +15: {GetShieldMaxGuard(item, EnhancementSystem.MaxEnhancementLevel):0} Guard)\n" +
                "• Tap [F] right on enemy flash for Perfect Parry: 0 damage, 0 Guard loss, +25% Guard restored & Counter CRIT!\n" +
                "• Enhance (+Guard Durability, +HP/lv, +1 DEF every 2 levels) up to +15 at the Town Blacksmith [G].",
            EquipmentSlotType.Armor => desc +
                "• Equip in the ARMOR slot for flat Defense and Max HP survivability.\n" +
                "• Enhance (+HP/lv, +1 DEF every 2 levels) up to +15 at the Town Blacksmith [G] using any gear tier as Fodder.",
            EquipmentSlotType.Pants => desc +
                "• Equip in the PANTS slot for flat Max HP, Max Stamina (capped at 150 total), and Move Speed.\n" +
                "• Enhance (+HP/lv, +1 STA every 2 levels, +0.02 SPD/lv) up to +15 at the Town Blacksmith [G].",
            _ => desc + "• Standard adventurer item."
        };
    }

    private static float GetShieldMaxGuard(ItemData item, int enhancementLevel)
    {
        if (item == null) return 80f;
        int enh = Mathf.Clamp(enhancementLevel, 0, EnhancementSystem.MaxEnhancementLevel);
        return item.tier switch
        {
            ItemTier.Normal => 100f + enh * 5f,
            ItemTier.Rare => 145f + enh * 7f,
            ItemTier.Epic => 200f + enh * 10f,
            ItemTier.Legendary => 270f + enh * 14f,
            ItemTier.Mythic => 360f + enh * 18f,
            _ => 100f + enh * 5f
        };
    }

    private static int GetShieldBlockMitigationPercent(ItemData item)
    {
        if (item == null) return 65;
        return item.tier switch
        {
            ItemTier.Normal => 72,
            ItemTier.Rare => 78,
            ItemTier.Epic => 84,
            ItemTier.Legendary => 90,
            ItemTier.Mythic => 94,
            _ => 72
        };
    }

    private static int GetShieldGuardRegenRate(ItemData item)
    {
        if (item == null) return 14;
        return item.tier switch
        {
            ItemTier.Normal => 18,
            ItemTier.Rare => 22,
            ItemTier.Epic => 27,
            ItemTier.Legendary => 34,
            _ => 18
        };
    }

    private static string FormatShieldGuardTierLine(ItemData item, int enhancementLevel)
    {
        float guard = GetShieldMaxGuard(item, enhancementLevel);
        int mit = GetShieldBlockMitigationPercent(item);
        int regen = GetShieldGuardRegenRate(item);
        return GameLocalization.Tf(
            "Guard Durability: {0:0} | Block: -{1}% DMG | Regen: {2}/s (0 STA)",
            "ความคงทนโล่: {0:0} | กันดาเมจ -{1}% | ฟื้น {2}/วิ (ไม่เสีย STA)",
            guard, mit, regen);
    }

    private static string BuildCompendiumFullStats(ItemData item)
    {
        var sb = new System.Text.StringBuilder();
        if (item.GetEquipmentSlot() == EquipmentSlotType.Sword)
        {
            string cls = item.requiredClass == CombatClassType.Magic
                ? GameLocalization.T("Mage (Elara) Only", "เฉพาะสายเวท (Elara)")
                : GameLocalization.T("GreatSword (Aurelia) Only", "เฉพาะสายดาบใหญ่ (Aurelia)");
            sb.AppendLine($"• Class: {cls}");
        }
        int baseDmg = item.GetEnhancedDamage(0);
        int maxDmg = item.GetEnhancedDamage(10);
        if (baseDmg != 0)
        {
            sb.AppendLine(maxDmg > baseDmg
                ? $"• Attack Damage: +{baseDmg}  (At +10: +{maxDmg})"
                : $"• Attack Damage: +{baseDmg}  (Role Cap: Fixed +{maxDmg})");
        }
        if (item.GetEquipmentSlot() == EquipmentSlotType.Shield)
        {
            sb.AppendLine($"• Guard Durability [F]: {GetShieldMaxGuard(item, 0):0}  (At +10: {GetShieldMaxGuard(item, 10):0})");
            sb.AppendLine($"• Block Mitigation: -{GetShieldBlockMitigationPercent(item)}% DMG  |  Regen: {GetShieldGuardRegenRate(item)}/s (0 Stamina)");
        }
        if (item.defenseBonus != 0) sb.AppendLine($"• Defense: +{item.defenseBonus}  (At +10: +{item.GetEnhancedDefense(10)})");
        if (item.maxHealthBonus != 0) sb.AppendLine($"• Max Health: +{item.maxHealthBonus}  (At +10: +{item.GetEnhancedMaxHealth(10)})");
        if (item.maxStaminaBonus != 0) sb.AppendLine($"• Max Stamina: +{item.maxStaminaBonus}  (At +10: +{item.GetEnhancedMaxStamina(10)})");
        if (item.moveSpeedBonus > 0f) sb.AppendLine($"• Move Speed: +{item.moveSpeedBonus:0.00} m/s  (At +10: +{item.GetEnhancedMoveSpeed(10):0.00} m/s)");
        if (item.healAmount > 0) sb.AppendLine($"• Instant Heal: 28% Max HP (min +{item.healAmount} HP)");
        if (item.staminaRestoreAmount > 0) sb.AppendLine($"• Stamina Restore: +{item.staminaRestoreAmount} STA");
        if (item.attackBuffBonus > 0) sb.AppendLine($"• Attack Buff: +{item.attackBuffBonus} ATK for {item.attackBuffDuration:0}s");
        if (sb.Length == 0) sb.AppendLine("• Utility / Special Item");
        return sb.ToString().TrimEnd();
    }

    private static string FormatItemCategory(ItemData item)
    {
        return item.GetEquipmentSlot() switch
        {
            EquipmentSlotType.Sword => item.requiredClass == CombatClassType.Magic ? "Mage Weapon" : "GreatSword",
            EquipmentSlotType.Shield => $"Shield (T{(int)item.tier + 1})",
            EquipmentSlotType.Armor => "Armor",
            EquipmentSlotType.Pants => "Pants",
            _ => item.type.ToString()
        };
    }

    private static string BuildCompactEquipStatSummary(ItemData item, int enhancementLevel)
    {
        var parts = new List<string>(5);
        int dmg = item.GetEnhancedDamage(enhancementLevel);
        int hp = item.GetEnhancedMaxHealth(enhancementLevel);
        int sta = item.GetEnhancedMaxStamina(enhancementLevel);
        int def = item.GetEnhancedDefense(enhancementLevel);
        float spd = item.GetEnhancedMoveSpeed(enhancementLevel);

        if (item.GetEquipmentSlot() == EquipmentSlotType.Shield)
            parts.Add($"{GetShieldMaxGuard(item, enhancementLevel):0} GUARD (-{GetShieldBlockMitigationPercent(item)}%)");
        if (dmg != 0) parts.Add($"+{dmg} ATK");
        if (hp != 0) parts.Add($"+{hp} HP");
        if (sta != 0) parts.Add($"+{sta} STA");
        if (def != 0) parts.Add($"+{def} DEF");
        if (spd > 0.001f) parts.Add($"+{spd:0.0} SPD");
        return parts.Count > 0 ? string.Join(" · ", parts) : "-";
    }

    private static string BuildItemStatSummary(ItemData item, int enhancementLevel, bool includeDesc)
    {
        var sb = new System.Text.StringBuilder();
        int dmg = item.GetEnhancedDamage(enhancementLevel);
        int hp = item.GetEnhancedMaxHealth(enhancementLevel);
        int sta = item.GetEnhancedMaxStamina(enhancementLevel);
        int def = item.GetEnhancedDefense(enhancementLevel);
        float spd = item.GetEnhancedMoveSpeed(enhancementLevel);

        if (item.GetEquipmentSlot() == EquipmentSlotType.Sword)
        {
            string clsTag = item.requiredClass == CombatClassType.Magic
                ? GameLocalization.T("[Mage Only] ", "[เฉพาะจอมเวท] ")
                : GameLocalization.T("[GreatSword Only] ", "[เฉพาะนักดาบ] ");
            sb.Append(clsTag);
        }
        if (dmg != 0) sb.Append($"+{dmg} ATK  ");
        if (hp != 0) sb.Append($"+{hp} Max HP  ");
        if (sta != 0) sb.Append($"+{sta} Max STA  ");
        if (def != 0) sb.Append($"+{def} DEF  ");
        if (spd > 0f) sb.Append($"+{spd:0.00} SPD  ");
        if (item.GetEquipmentSlot() == EquipmentSlotType.Shield)
        {
            if (sb.Length > 0) sb.Append("\n");
            sb.Append(FormatShieldGuardTierLine(item, enhancementLevel));
        }
        if (item.healAmount > 0) sb.Append($"Heals 28% Max HP (min +{item.healAmount} HP)  ");
        if (item.staminaRestoreAmount > 0) sb.Append($"+{item.staminaRestoreAmount} STA  ");
        if (item.attackBuffBonus > 0) sb.Append($"+{item.attackBuffBonus} ATK ({item.attackBuffDuration:0}s)  ");

        if (includeDesc && !string.IsNullOrEmpty(item.description))
        {
            if (sb.Length > 0) sb.Append("\n");
            sb.Append(item.description);
        }
        return sb.ToString().Trim();
    }

    // ------------------------------------------------------------------ uGUI Helpers

    private static void FillWithPadding(RectTransform rt, float pad)
    {
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = new Vector2(pad, pad);
        rt.offsetMax = new Vector2(-pad, -pad);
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
        var div = MakeImage(parent, "ParchmentDivider", Color.white);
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
        t.supportRichText = true;
        t.raycastTarget = false;
        t.horizontalOverflow = HorizontalWrapMode.Wrap;
        t.verticalOverflow = VerticalWrapMode.Truncate;
        return t;
    }

    private Button MakeWoodButton(Transform parent, string name, string label, float x, float y, float w, float h,
        UnityEngine.Events.UnityAction onClick, out Text labelOut)
    {
        var img = MakeImage(parent, name, Color.white);
        Place(img.rectTransform, x, y, w, h);

        var btn = img.gameObject.AddComponent<Button>();
        GrimoireTheme.ApplySpriteSwapWoodButton(btn, img);
        btn.onClick.AddListener(onClick);

        labelOut = MakeLabel(img.transform, "Text", label, 13, FontStyle.Bold, TextAnchor.MiddleCenter,
            GrimoireTheme.WaxSealText, 4f, 2f, w - 8f, h - 4f);
        UITheme.AddShadow(labelOut.gameObject, 1f);
        return btn;
    }

    private class PreviewRotateRelay : MonoBehaviour, IDragHandler, IPointerClickHandler
    {
        public CharacterPreviewRig rig;
        public void OnDrag(PointerEventData eventData)
        {
            if (rig != null)
                rig.AddOrbitYaw(-eventData.delta.x * 0.65f);
        }
        public void OnPointerClick(PointerEventData eventData)
        {
            if (eventData.clickCount >= 2 && rig != null)
                rig.ResetOrbit();
        }
    }

    private class SlotDragRelay : MonoBehaviour,
        IPointerEnterHandler, IPointerExitHandler, IPointerClickHandler,
        IBeginDragHandler, IDragHandler, IEndDragHandler, IDropHandler, IScrollHandler
    {
        public InventoryUI owner;
        public int cellIndex;
        public ScrollRect scrollRect;
        public void OnPointerEnter(PointerEventData eventData) => owner?.OnCellHoverEnter(cellIndex);
        public void OnPointerExit(PointerEventData eventData) => owner?.OnCellHoverExit(cellIndex);
        public void OnPointerClick(PointerEventData eventData)
        {
            if (eventData.button == PointerEventData.InputButton.Right)
                owner?.OnGridCellRightClicked(cellIndex);
        }
        public void OnBeginDrag(PointerEventData eventData) => owner?.OnCellBeginDrag(cellIndex, eventData);
        public void OnDrag(PointerEventData eventData) => owner?.OnCellDrag(eventData);
        public void OnEndDrag(PointerEventData eventData) => owner?.OnCellEndDrag();
        public void OnDrop(PointerEventData eventData) => owner?.OnCellDrop(cellIndex);
        public void OnScroll(PointerEventData eventData) => scrollRect?.OnScroll(eventData);
    }

    private class EquipDropRelay : MonoBehaviour, IDropHandler, IPointerClickHandler
    {
        public InventoryUI owner;
        public EquipmentSlotType slotType;
        public void OnDrop(PointerEventData eventData) => owner?.OnEquipSlotDrop(slotType);
        public void OnPointerClick(PointerEventData eventData)
        {
            if (eventData.button == PointerEventData.InputButton.Right)
                owner?.OnEquipSlotRightClicked(slotType);
        }
    }

    private class StatHoldUpgradeButton : MonoBehaviour, IPointerDownHandler, IPointerUpHandler, IPointerExitHandler
    {
        private Button _btn;
        private System.Func<bool> _stepAction;
        private bool _held;
        private bool _suppressNextClick;
        private float _holdElapsed;
        private float _repeatCooldown;

        public void Setup(Button btn, System.Func<bool> stepAction)
        {
            _btn = btn;
            _stepAction = stepAction;
        }

        public bool ConsumeSuppressedClick()
        {
            if (!_suppressNextClick) return false;
            _suppressNextClick = false;
            return true;
        }

        public void OnPointerDown(PointerEventData eventData)
        {
            if (eventData.button != PointerEventData.InputButton.Left || _btn == null || !_btn.interactable) return;
            _held = true;
            _suppressNextClick = false;
            _holdElapsed = 0f;
            _repeatCooldown = 0.38f;
        }

        public void OnPointerUp(PointerEventData eventData) => CancelHold();
        public void OnPointerExit(PointerEventData eventData) => CancelHold();
        private void OnDisable() => CancelHold();

        private void CancelHold()
        {
            _held = false;
            _holdElapsed = 0f;
        }

        private void Update()
        {
            if (!_held || _btn == null || !_btn.interactable || _stepAction == null)
            {
                if (_held) CancelHold();
                return;
            }

            float dt = Time.unscaledDeltaTime;
            _holdElapsed += dt;
            _repeatCooldown -= dt;
            if (_repeatCooldown > 0f) return;

            _suppressNextClick = true;
            bool ok = _stepAction();
            if (!ok)
            {
                CancelHold();
                return;
            }

            // กดค้าง 0.4–1.5s = อัปเรื่อยๆ, กดค้างถึง ~3s = เร่งอัปเร็วต่อเนื่องอัตโนมัติ
            if (_holdElapsed >= 2.8f) _repeatCooldown = 0.035f;
            else if (_holdElapsed >= 1.4f) _repeatCooldown = 0.075f;
            else _repeatCooldown = 0.14f;
        }
    }
}
