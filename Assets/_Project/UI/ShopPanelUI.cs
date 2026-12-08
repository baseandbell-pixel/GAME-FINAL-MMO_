using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

/// <summary>
/// หน้าต่างร้านค้าของ NPC Merchant ใน Safe Zone (Studio Grimoire Merchant Ledger Theme):
///   - กรอบปกหนังเย็บขอบทอง + พื้นหนังเข้ม + หน้ากระดาษพาร์ชเมนต์สว่าง + ปุ่มไม้เปล่า 4 สถานะ (SpriteSwap) + ไอคอนวาดมือเต็มสี
///   - แท็บ [BUY]: ซื้อ Consumables, Normal Gear (Lv.1+), Rare Gear (Lv.8+) — ไม่มีขาย Epic/Legendary
///   - แท็บ [SELL]: ขายของในกระเป๋า (บล็อกของที่สวมใส่อยู่), ปุ่ม Sell All Normal (+0), และกล่องยืนยันสำหรับของ Rare+ หรือ +1 ขึ้นไป
///   - แท็บ [BUYBACK]: ซื้อคืน 5 ชิ้นล่าสุดในเซสชันนี้ราคาเท่าทุน (คงค่า +Enhance และแต้ม Pity)
///   - Zero OnGUI(), ใช้ GameplayInput Blocker และปิดอัตโนมัติเมื่อตาย / เดินห่าง NPC / กด [Esc]
/// </summary>
public class ShopPanelUI : MonoBehaviour
{
    public static ShopPanelUI Instance { get; private set; }

    private enum ShopTab { Buy = 0, Sell = 1, Craft = 2, Buyback = 3 }

    private const float PanelW = 1240f;
    private const float PanelH = 748f;

    public bool IsOpen => _open;
    public bool IsUsingEditableCanvas => _panel != null && _usingPrefabReferences;

    [Header("Studio Grimoire Merchant Theme")]
    [SerializeField] private bool useGrimoireShopTheme = true;

    private InventoryManager _inv;
    private TownNpcInteractable _activeNpc;
    private bool _open;
    private bool _pushedBlocker;
    private bool _usingPrefabReferences;
    private bool _listenersBound;
    private ShopTab _tab = ShopTab.Buy;
    private ShopCategory _buyFilter = ShopCategory.All;
    private Font _font;

    [Header("Editable Unity Canvas References — Shop Header & Tabs")]
    [SerializeField] private GameObject _panel;
    [SerializeField] private Text _titleText;
    [SerializeField] private Text _headerStatsText;
    [SerializeField] private Button _tabBuyBtn;
    [SerializeField] private Image _tabBuyBg;
    [SerializeField] private Text _tabBuyText;
    [SerializeField] private Button _tabSellBtn;
    [SerializeField] private Image _tabSellBg;
    [SerializeField] private Text _tabSellText;
    [SerializeField] private Button _tabBuybackBtn;
    [SerializeField] private Image _tabBuybackBg;
    [SerializeField] private Text _tabBuybackText;
    [SerializeField] private Button _closeBtn;
    private Button _tabCraftBtn;
    private Image _tabCraftBg;
    private Text _tabCraftText;

    [Header("Editable Unity Canvas References — Sections & Lists")]
    [SerializeField] private GameObject _buySection;
    [SerializeField] private GameObject _sellSection;
    [SerializeField] private GameObject _buybackSection;
    private GameObject _craftSection;
    [SerializeField] private Button[] _filterBtns = new Button[4];
    [SerializeField] private Image[] _filterBgs = new Image[4];
    [SerializeField] private Text[] _filterTexts = new Text[4];
    [SerializeField] private Transform _buyListContent;
    [SerializeField] private Transform _sellListContent;
    [SerializeField] private Transform _buybackListContent;
    private Transform _craftListContent;

    private readonly List<GameObject> _buyRows = new List<GameObject>();
    private readonly List<GameObject> _sellRows = new List<GameObject>();
    private readonly List<GameObject> _buybackRows = new List<GameObject>();
    private readonly List<GameObject> _craftRows = new List<GameObject>();

    [Header("Editable Unity Canvas References — Bulk Sell, Feedback & Confirm")]
    [SerializeField] private Button _bulkSellBtn;
    [SerializeField] private Text _bulkSellBtnText;
    [SerializeField] private Text _sellSummaryText;
    [SerializeField] private Image _feedbackBg;
    [SerializeField] private Text _feedbackText;
    [SerializeField] private GameObject _confirmOverlay;
    [SerializeField] private Text _confirmTitleText;
    [SerializeField] private Text _confirmBodyText;
    [SerializeField] private Button _confirmYesBtn;
    [SerializeField] private Button _confirmNoBtn;
    private Action _pendingConfirmAction;

    // องค์ประกอบเสริมเฉพาะธีม Grimoire Merchant
    private GameObject _shopFrameRoot;
    private Text _headerGoldText;

    public static void OpenForNpc(TownNpcInteractable npc, InventoryManager inv)
    {
        if (inv == null) return;
        EnsureInstance(inv).OpenInternal(npc, inv);
    }

    public static void CloseIfOpen()
    {
        if (Instance != null && Instance.IsOpen)
            Instance.SetOpen(false);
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

        if (_panel != null)
        {
            if (useGrimoireShopTheme)
            {
                // ซ่อน Prefab รุ่นเก่าแล้วสร้างหน้าต่างร้านค้า Grimoire Merchant ระดับ AAA อัตโนมัติ
                _panel.SetActive(false);
                _panel = null;
                _listenersBound = false;
                Init(null);
            }
            else
            {
                _usingPrefabReferences = true;
                BindSerializedListeners();
                _panel.SetActive(false);
                if (_confirmOverlay != null) _confirmOverlay.SetActive(false);
            }
        }
    }

    private static ShopPanelUI EnsureInstance(InventoryManager inv)
    {
        if (Instance != null)
        {
            if (Instance._panel == null) Instance.Init(inv);
            return Instance;
        }
        var existing = FindAnyObjectByType<ShopPanelUI>();
        if (existing != null)
        {
            Instance = existing;
            if (existing._panel == null) existing.Init(inv);
            return existing;
        }
        var go = new GameObject("ShopPanelUI");
        var ui = go.AddComponent<ShopPanelUI>();
        ui.Init(inv);
        return ui;
    }

    /// <summary>
    /// สำหรับ Editor Prefab Builder: สร้างโครงสร้าง Canvas แบบแก้ไขได้พร้อมเชื่อมปุ่ม/ScrollView ทุกช่องไว้ใน Inspector
    /// </summary>
    public void BuildDefaultEditableHierarchy()
    {
        if (_panel != null) return;
        Init(null);
        _usingPrefabReferences = true;
    }

    private void BindSerializedListeners()
    {
        if (_listenersBound) return;
        _listenersBound = true;

        if (_tabBuyBtn != null) { _tabBuyBtn.onClick.RemoveAllListeners(); _tabBuyBtn.onClick.AddListener(() => { GameAudioManager.Play(GameSfxCue.UiClick); SetTab(ShopTab.Buy); }); }
        if (_tabSellBtn != null) { _tabSellBtn.onClick.RemoveAllListeners(); _tabSellBtn.onClick.AddListener(() => { GameAudioManager.Play(GameSfxCue.UiClick); SetTab(ShopTab.Sell); }); }
        if (_tabCraftBtn != null) { _tabCraftBtn.onClick.RemoveAllListeners(); _tabCraftBtn.onClick.AddListener(() => { GameAudioManager.Play(GameSfxCue.UiClick); SetTab(ShopTab.Craft); }); }
        if (_tabBuybackBtn != null) { _tabBuybackBtn.onClick.RemoveAllListeners(); _tabBuybackBtn.onClick.AddListener(() => { GameAudioManager.Play(GameSfxCue.UiClick); SetTab(ShopTab.Buyback); }); }
        if (_closeBtn != null) { _closeBtn.onClick.RemoveAllListeners(); _closeBtn.onClick.AddListener(() => SetOpen(false)); }
        if (_bulkSellBtn != null) { _bulkSellBtn.onClick.RemoveAllListeners(); _bulkSellBtn.onClick.AddListener(OnBulkSellNormalClicked); }

        if (_filterBtns != null)
        {
            for (int i = 0; i < _filterBtns.Length; i++)
            {
                if (_filterBtns[i] == null) continue;
                int catIdx = i;
                _filterBtns[i].onClick.RemoveAllListeners();
                _filterBtns[i].onClick.AddListener(() => { GameAudioManager.Play(GameSfxCue.UiClick); SetBuyFilter((ShopCategory)catIdx); });
            }
        }

        if (_confirmYesBtn != null)
        {
            _confirmYesBtn.onClick.RemoveAllListeners();
            _confirmYesBtn.onClick.AddListener(() =>
            {
                var act = _pendingConfirmAction;
                HideConfirm();
                act?.Invoke();
            });
        }
        if (_confirmNoBtn != null)
        {
            _confirmNoBtn.onClick.RemoveAllListeners();
            _confirmNoBtn.onClick.AddListener(HideConfirm);
        }
    }

    // ------------------------------------------------------------------ สร้างหน้าต่างร้านค้าธีม Grimoire Merchant

    private void Init(InventoryManager inv)
    {
        Instance = this;
        _inv = inv;
        _font = UITheme.GetFont();
        EnsureEventSystem();

        var canvasGo = new GameObject("ShopMerchantCanvas");
        canvasGo.transform.SetParent(transform, false);
        UITheme.ConfigureCanvas(canvasGo, UISortOrder.NpcModal, addRaycaster: true);

        // ฉากหลัง Desk Scrim เต็มจอ
        var scrim = MakeImage(canvasGo.transform, "ShopDeskScrim", GrimoireTheme.DeskScrim);
        _panel = scrim.gameObject;
        FillWithPadding(scrim.rectTransform, 0f);

        // กรอบหลักปกหนังโบราณ + พื้นหนังเข้ม (1240 x 748)
        var outerFrame = MakeImage(scrim.transform, "ShopLeatherFrame", Color.white);
        GrimoireTheme.ApplySliced(outerFrame, GrimoireTheme.GetLeatherCoverSprite(), Color.white);
        UITheme.AddShadow(outerFrame.gameObject, 6f);
        _shopFrameRoot = outerFrame.gameObject;
        var pr = outerFrame.rectTransform;
        pr.anchorMin = pr.anchorMax = pr.pivot = new Vector2(0.5f, 0.5f);
        pr.sizeDelta = new Vector2(PanelW, PanelH);
        pr.anchoredPosition = new Vector2(0f, 16f);

        var inner = MakeImage(outerFrame.transform, "ShopLeatherInner", new Color(0.84f, 0.76f, 0.70f, 0.96f));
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
        inner.raycastTarget = false;
        FillWithPadding(inner.rectTransform, 14f);

        float innerW = PanelW - 28f; // 1212px

        // ============================================================
        // แถบหัวด้านบน: ตราร้านค้า + ชื่อ + 3 แท็บไม้ + สถานะกระเป๋า + เหรียญทอง + ปุ่มปิด X
        // ============================================================
        var header = MakeImage(inner.transform, "HeaderBar", new Color(0.10f, 0.068f, 0.048f, 0.90f));
        header.raycastTarget = false;
        Place(header.rectTransform, 0f, 0f, innerW, 60f);

        var shopIcon = MakeImage(header.transform, "MerchantBadge", Color.white);
        Sprite badgeSp = GrimoireTheme.GetFilterShop();
        if (badgeSp == null) badgeSp = GrimoireTheme.GetIconGoldBag();
        shopIcon.sprite = badgeSp != null ? badgeSp : HudIcons.GetSprite("chest");
        shopIcon.preserveAspect = true;
        shopIcon.raycastTarget = false;
        Place(shopIcon.rectTransform, 12f, 9f, 42f, 42f);

        _titleText = MakeLabel(header.transform, "Title", "TOWN MERCHANT  •  SHOP", 16, FontStyle.Bold,
            TextAnchor.MiddleLeft, GrimoireTheme.BrassGoldBright, 62f, 10f, 240f, 40f);
        UITheme.AddOutline(_titleText.gameObject, new Color(0.05f, 0.03f, 0.01f, 0.92f), 1.2f);

        _tabBuyBtn = MakeWoodTabBtn(header.transform, "TabBuy", "BUY", 310f, 92f, out _tabBuyBg, out _tabBuyText);
        _tabSellBtn = MakeWoodTabBtn(header.transform, "TabSell", "SELL", 408f, 92f, out _tabSellBg, out _tabSellText);
        _tabCraftBtn = MakeWoodTabBtn(header.transform, "TabCraft", "CRAFT", 506f, 114f, out _tabCraftBg, out _tabCraftText);
        _tabBuybackBtn = MakeWoodTabBtn(header.transform, "TabBuyback", "BUYBACK (0)", 626f, 134f, out _tabBuybackBg, out _tabBuybackText);

        _headerStatsText = MakeLabel(header.transform, "HeaderStats", "", 13, FontStyle.Bold,
            TextAnchor.MiddleRight, GrimoireTheme.ParchmentLight, 768f, 12f, 172f, 36f);
        UITheme.AddShadow(_headerStatsText.gameObject, 1.1f);

        // ถุงเหรียญทอง
        var goldPill = MakeImage(header.transform, "GoldPill", Color.white);
        GrimoireTheme.ApplySliced(goldPill, GrimoireTheme.GetBtnWoodNormal(), Color.white);
        goldPill.raycastTarget = false;
        Place(goldPill.rectTransform, 948f, 11f, 194f, 38f);

        var coinImg = MakeImage(goldPill.transform, "CoinIcon", Color.white);
        Sprite coinSp = GrimoireTheme.GetIconCoinGold();
        coinImg.sprite = coinSp != null ? coinSp : HudIcons.GetSprite("circle");
        coinImg.preserveAspect = true;
        coinImg.raycastTarget = false;
        Place(coinImg.rectTransform, 10f, 5f, 28f, 28f);

        _headerGoldText = MakeLabel(goldPill.transform, "GoldValue", "0 G", 15, FontStyle.Bold,
            TextAnchor.MiddleRight, GrimoireTheme.BrassGoldBright, 42f, 4f, 140f, 30f);
        UITheme.AddOutline(_headerGoldText.gameObject);

        // ปุ่มวงกลมปิด X (Gold -> Red)
        var closeImg = MakeImage(header.transform, "CloseBtn", Color.white);
        Place(closeImg.rectTransform, innerW - 56f, 7f, 46f, 46f);
        _closeBtn = closeImg.gameObject.AddComponent<Button>();
        GrimoireTheme.ApplyCloseIconButton(_closeBtn, closeImg);

        MakeGoldDivider(inner.transform, 10f, 58f, innerW - 20f);

        // ============================================================
        // กระดานพาร์ชเมนต์กลางสำหรับบัญชีสินค้า (1184 x 588)
        // ============================================================
        var parchmentBoard = MakeImage(inner.transform, "MerchantParchmentLedger", Color.white);
        GrimoireTheme.ApplySliced(parchmentBoard, GrimoireTheme.GetParchmentPageSprite(), Color.white);
        parchmentBoard.raycastTarget = false;
        Place(parchmentBoard.rectTransform, 14f, 70f, innerW - 28f, 588f);

        float secW = innerW - 72f; // 1140px inside parchment filigree
        float secH = 548f;

        // ============================================================
        // ส่วนแท็บ BUY
        // ============================================================
        _buySection = new GameObject("BuySection", typeof(RectTransform));
        _buySection.transform.SetParent(parchmentBoard.transform, false);
        Place((RectTransform)_buySection.transform, 22f, 20f, secW, secH);

        var filterBar = MakeImage(_buySection.transform, "FilterBar", Color.white);
        GrimoireTheme.ApplySliced(filterBar, GrimoireTheme.GetParchmentInsetSprite(), Color.white);
        filterBar.raycastTarget = false;
        Place(filterBar.rectTransform, 0f, 0f, secW, 48f);

        string[] filterNames = { "All Stock", "Consumables", "Normal Gear (Lv.1+)", "Rare Gear (Lv.8+)" };
        float fx = 10f;
        for (int i = 0; i < 4; i++)
        {
            float fw = i == 0 ? 118f : (i == 1 ? 138f : 176f);
            _filterBtns[i] = MakeWoodSmallBtn(filterBar.transform, $"Filter_{i}", filterNames[i], fx, 8f, fw, 32f,
                () => { }, out _filterBgs[i], out _filterTexts[i]);
            fx += fw + 8f;
        }

        MakeLabel(filterBar.transform, "ExclusiveNote",
            "Epic & Legendary gear are drop-only (Frontier Camps & World Boss)", 11, FontStyle.Italic,
            TextAnchor.MiddleRight, GrimoireTheme.InkSecondary, 650f, 9f, secW - 664f, 30f);

        _buyListContent = BuildScrollList(_buySection.transform, "BuyScroll", 0f, 56f, secW, secH - 56f);

        // ============================================================
        // ส่วนแท็บ SELL
        // ============================================================
        _sellSection = new GameObject("SellSection", typeof(RectTransform));
        _sellSection.transform.SetParent(parchmentBoard.transform, false);
        Place((RectTransform)_sellSection.transform, 22f, 20f, secW, secH);

        var sellBar = MakeImage(_sellSection.transform, "SellActionBar", Color.white);
        GrimoireTheme.ApplySliced(sellBar, GrimoireTheme.GetParchmentInsetSprite(), Color.white);
        sellBar.raycastTarget = false;
        Place(sellBar.rectTransform, 0f, 0f, secW, 52f);

        _sellSummaryText = MakeLabel(sellBar.transform, "SellSummary",
            "Sell spare bag items (~30% base + 20% per +Enhance). Equipped gear is protected.",
            12, FontStyle.Bold, TextAnchor.MiddleLeft, GrimoireTheme.InkPrimary, 14f, 8f, 700f, 36f);

        _bulkSellBtn = MakeWoodSmallBtn(sellBar.transform, "BulkSellBtn", "Sell All Normal (+0)", secW - 384f, 8f, 372f, 36f,
            OnBulkSellNormalClicked, out _, out _bulkSellBtnText);
        _bulkSellBtnText.color = GrimoireTheme.BrassGoldBright;

        _sellListContent = BuildScrollList(_sellSection.transform, "SellScroll", 0f, 60f, secW, secH - 60f);

        // ============================================================
        // ส่วนแท็บ BUYBACK (ซื้อคืน 5 ชิ้นล่าสุดในเซสชันนี้ราคาเท่าทุน)
        // ============================================================
        _buybackSection = new GameObject("BuybackSection", typeof(RectTransform));
        _buybackSection.transform.SetParent(parchmentBoard.transform, false);
        Place((RectTransform)_buybackSection.transform, 22f, 20f, secW, secH);

        var bbBar = MakeImage(_buybackSection.transform, "BuybackInfoBar", Color.white);
        GrimoireTheme.ApplySliced(bbBar, GrimoireTheme.GetParchmentInsetSprite(), Color.white);
        bbBar.raycastTarget = false;
        Place(bbBar.rectTransform, 0f, 0f, secW, 48f);
        MakeLabel(bbBar.transform, "BuybackNote",
            "Accidentally sold an item? Buy back up to your last 5 sold items in this session for exact Gold received (+Enhance & Pity preserved!).",
            12, FontStyle.Bold, TextAnchor.MiddleLeft, GrimoireTheme.InkEmerald, 14f, 8f, secW - 28f, 32f);

        _buybackListContent = BuildScrollList(_buybackSection.transform, "BuybackScroll", 0f, 56f, secW, secH - 56f);

        // ============================================================
        // ส่วนแท็บ CRAFT (ปรุงยา & หลอมหินตีบวกจากวัตถุดิบมอนสเตอร์/บอสทั้ง 10 ชิ้น)
        // ============================================================
        _craftSection = new GameObject("CraftSection", typeof(RectTransform));
        _craftSection.transform.SetParent(parchmentBoard.transform, false);
        Place((RectTransform)_craftSection.transform, 22f, 20f, secW, secH);

        var craftBar = MakeImage(_craftSection.transform, "CraftInfoBar", Color.white);
        GrimoireTheme.ApplySliced(craftBar, GrimoireTheme.GetParchmentInsetSprite(), Color.white);
        craftBar.raycastTarget = false;
        Place(craftBar.rectTransform, 0f, 0f, secW, 48f);
        MakeLabel(craftBar.transform, "CraftNote",
            "Alchemy & Forge: Turn Monster & Boss drops into Potions, Purify Elixirs, Raid Buffs & Blacksmith Catalysts (+10%/+15% Enhance Rate)!",
            12, FontStyle.Bold, TextAnchor.MiddleLeft, GrimoireTheme.InkPrimary, 14f, 8f, secW - 28f, 32f);

        _craftListContent = BuildScrollList(_craftSection.transform, "CraftScroll", 0f, 56f, secW, secH - 56f);

        // ============================================================
        // แถบข้อความแจ้งเตือนด้านล่าง (TooltipDark + เหรียญทอง)
        // ============================================================
        _feedbackBg = MakeImage(inner.transform, "FeedbackBar", Color.white);
        GrimoireTheme.ApplySliced(_feedbackBg, GrimoireTheme.GetTooltipDarkSprite(), Color.white);
        _feedbackBg.raycastTarget = false;
        Place(_feedbackBg.rectTransform, 14f, 666f, innerW - 28f, 48f);

        var fbIcon = MakeImage(_feedbackBg.transform, "FbCoin", Color.white);
        fbIcon.sprite = coinSp != null ? coinSp : HudIcons.GetSprite("circle");
        fbIcon.preserveAspect = true;
        fbIcon.raycastTarget = false;
        Place(fbIcon.rectTransform, 16f, 10f, 28f, 28f);

        _feedbackText = MakeLabel(_feedbackBg.transform, "FeedbackText",
            "Welcome! Buy potions & starter gear, or sell duplicate drops for Gold.", 14, FontStyle.Bold,
            TextAnchor.MiddleLeft, new Color(0.32f, 0.96f, 0.70f, 1f), 54f, 6f, innerW - 96f, 36f);
        UITheme.AddShadow(_feedbackText.gameObject, 1f);

        // ============================================================
        // กล่องยืนยันการขาย (Confirm Dialog Overlay สไตล์ปกหนัง+พาร์ชเมนต์)
        // ============================================================
        BuildConfirmOverlay(scrim.transform);
        BindSerializedListeners();

        _panel.SetActive(false);
    }

    private void OpenInternal(TownNpcInteractable npc, InventoryManager inv)
    {
        BlacksmithPanelUI.CloseIfOpen();
        if (InventoryUI.Instance != null && InventoryUI.Instance.IsOpen)
            InventoryUI.Instance.SetOpen(false);
        if (MapManager.Instance != null && MapManager.Instance.IsWorldMapOpen)
            MapManager.Instance.SetWorldMapOpen(false);

        if (_inv != inv)
        {
            if (_inv != null) _inv.Changed -= Refresh;
            _inv = inv;
        }
        if (_inv != null)
        {
            _inv.Changed -= Refresh;
            _inv.Changed += Refresh;
        }

        _activeNpc = npc;
        if (_titleText != null)
        {
            string nName = npc != null ? npc.NpcName.ToUpperInvariant() : GameLocalization.T("TOWN MERCHANT", "พ่อค้าประจำเมือง");
            _titleText.text = GameLocalization.Tf("{0}  •  SHOP", "{0}  •  ร้านค้า", nName);
        }

        HideConfirm();
        SetFeedback(
            GameLocalization.T(
                "Welcome! Buy supplies or sell surplus gear (Equipped gear is safe).",
                "ยินดีต้อนรับ! เลือกซื้อเสบียงหรือขายอุปกรณ์ส่วนเกินได้ (ของที่สวมใส่อยู่จะปลอดภัย)"),
            new Color(0.32f, 0.96f, 0.70f, 1f));
        SetOpen(true);
    }

    public void SetOpen(bool open)
    {
        if (open == _open) return;
        if (open && GameplayInput.IsBlocked) return;

        _open = open;
        if (_panel != null) _panel.SetActive(open);

        if (open)
        {
            if (!_pushedBlocker)
            {
                GameplayInput.PushBlocker("ShopPanelUI");
                _pushedBlocker = true;
            }
            _activeNpc?.NotifyConversationState(true, PlayerCombat.Local != null ? PlayerCombat.Local.transform : null);
            GameAudioManager.Play(GameSfxCue.UiOpen);
            if (_shopFrameRoot != null) UIModalAnimator.PlayOpen(_shopFrameRoot);
            ApplyTabVisuals();
            Refresh();
        }
        else
        {
            HideConfirm();
            _activeNpc?.NotifyConversationState(false, null);
            if (_pushedBlocker)
            {
                GameplayInput.PopBlocker("ShopPanelUI");
                _pushedBlocker = false;
            }
            GameAudioManager.Play(GameSfxCue.UiClose);
        }
    }

    private void OnDisable()
    {
        if (_pushedBlocker)
        {
            GameplayInput.PopBlocker("ShopPanelUI");
            _pushedBlocker = false;
            _open = false;
        }
    }

    private void OnDestroy()
    {
        if (Instance == this) Instance = null;
        GameLocalization.LanguageChanged -= OnLanguageChanged;
        if (_inv != null) _inv.Changed -= Refresh;
        if (_pushedBlocker)
        {
            GameplayInput.PopBlocker("ShopPanelUI");
            _pushedBlocker = false;
        }
    }

    private void OnLanguageChanged()
    {
        if (_open) Refresh();
    }

    private void Update()
    {
        if (!_open) return;

        var kb = Keyboard.current;
        if (kb != null && kb.escapeKey.wasPressedThisFrame && !GrimoireConfirmModalUI.IsAnyOpen && !GameplayInput.WasEscapeConsumedThisFrame)
        {
            GameplayInput.MarkEscapeConsumed();
            if (_confirmOverlay != null && _confirmOverlay.activeSelf)
                HideConfirm();
            else
                SetOpen(false);
            return;
        }

        var player = PlayerCombat.Local;
        if (player == null || !player.IsSpawned || player.IsDead)
        {
            SetOpen(false);
            return;
        }
        if (_activeNpc != null)
        {
            float dist = Vector3.Distance(player.transform.position, _activeNpc.transform.position);
            if (dist > _activeNpc.AutoCloseDistance)
                SetOpen(false);
        }
    }

    private void SetTab(ShopTab tab)
    {
        _tab = tab;
        HideConfirm();
        ApplyTabVisuals();
        Refresh();
    }

    private void SetBuyFilter(ShopCategory filter)
    {
        _buyFilter = filter;
        Refresh();
    }

    private void ApplyTabVisuals()
    {
        bool isBuy = _tab == ShopTab.Buy;
        bool isSell = _tab == ShopTab.Sell;
        bool isCraft = _tab == ShopTab.Craft;
        bool isBuyback = _tab == ShopTab.Buyback;
        if (_buySection != null) _buySection.SetActive(isBuy);
        if (_sellSection != null) _sellSection.SetActive(isSell);
        if (_craftSection != null) _craftSection.SetActive(isCraft);
        if (_buybackSection != null) _buybackSection.SetActive(isBuyback);

        Color activeTint = new Color(1.16f, 1.06f, 0.88f, 1f);
        Color idleTint = new Color(0.76f, 0.72f, 0.66f, 0.90f);

        if (_tabBuyBg != null) _tabBuyBg.color = isBuy ? activeTint : idleTint;
        if (_tabBuyText != null) _tabBuyText.color = isBuy ? GrimoireTheme.BrassGoldBright : GrimoireTheme.WaxSealText;
        if (_tabSellBg != null) _tabSellBg.color = isSell ? activeTint : idleTint;
        if (_tabSellText != null) _tabSellText.color = isSell ? GrimoireTheme.BrassGoldBright : GrimoireTheme.WaxSealText;
        if (_tabCraftBg != null) _tabCraftBg.color = isCraft ? activeTint : idleTint;
        if (_tabCraftText != null) _tabCraftText.color = isCraft ? GrimoireTheme.BrassGoldBright : GrimoireTheme.WaxSealText;
        if (_tabBuybackBg != null) _tabBuybackBg.color = isBuyback ? activeTint : idleTint;
        if (_tabBuybackText != null) _tabBuybackText.color = isBuyback ? GrimoireTheme.BrassGoldBright : GrimoireTheme.WaxSealText;
    }

    public void Refresh()
    {
        if (!_open || _inv == null) return;

        if (_titleText != null)
        {
            string nName = _activeNpc != null
                ? _activeNpc.NpcName.ToUpperInvariant()
                : GameLocalization.T("SAFE ZONE MERCHANT", "ร้านค้าเขตปลอดภัย");
            _titleText.text = GameLocalization.Tf("{0}  •  PROVISIONS & GEAR", "{0}  •  เสบียงและอุปกรณ์", nName);
        }
        if (_tabBuyText != null)
            _tabBuyText.text = GameLocalization.T("BUY", "ซื้อของ");
        if (_tabSellText != null)
            _tabSellText.text = GameLocalization.T("SELL", "ขายของ");
        if (_tabCraftText != null)
            _tabCraftText.text = GameLocalization.T("CRAFT", "ปรุงยา/หลอม");
        if (_tabBuybackText != null)
            _tabBuybackText.text = GameLocalization.Tf("BUYBACK ({0})", "ซื้อคืน ({0})", _inv.BuybackHistory.Count);

        if (_filterTexts != null && _filterTexts.Length >= 4)
        {
            if (_filterTexts[0] != null) _filterTexts[0].text = GameLocalization.T("All", "ทั้งหมด");
            if (_filterTexts[1] != null) _filterTexts[1].text = GameLocalization.T("Consumables", "ของกดใช้");
            if (_filterTexts[2] != null) _filterTexts[2].text = GameLocalization.T("Normal Gear", "อุปกรณ์ทั่วไป");
            if (_filterTexts[3] != null) _filterTexts[3].text = GameLocalization.T("Rare Gear", "อุปกรณ์หายาก");
        }

        if (_headerGoldText != null)
            _headerGoldText.text = $"{_inv.Gold:N0} G";
        if (_headerStatsText != null)
            _headerStatsText.text = GameLocalization.Tf("Lv.{0}   •   Bag: {1}/{2}", "เลเวล {0}   •   กระเป๋า: {1}/{2}", _inv.Level, _inv.OccupiedBagSlotCount, _inv.Capacity);

        Color activeF = new Color(1.14f, 1.04f, 0.86f, 1f);
        Color idleF = new Color(0.76f, 0.72f, 0.66f, 0.88f);
        for (int i = 0; i < 4; i++)
        {
            bool sel = (int)_buyFilter == i;
            if (_filterBgs[i] != null) _filterBgs[i].color = sel ? activeF : idleF;
            if (_filterTexts[i] != null) _filterTexts[i].color = sel ? GrimoireTheme.BrassGoldBright : GrimoireTheme.WaxSealText;
        }

        if (_tab == ShopTab.Buy)
            RebuildBuyRows();
        else if (_tab == ShopTab.Sell)
            RebuildSellRows();
        else if (_tab == ShopTab.Craft)
            RebuildCraftRows();
        else
            RebuildBuybackRows();
    }

    private string BuildShopCompareSummary(ItemData candidate, int candEnh = 0)
    {
        if (candidate == null || !candidate.IsEquippable || _inv == null) return string.Empty;
        if (!_inv.CanLocalPlayerEquip(candidate, out _))
            return GameLocalization.T(
                "  |  <color=#8C3828>[Wrong Class — Cannot Equip / Sellable]</color>",
                "  |  <color=#8C3828>[ต่างคลาส — ใส่ไม่ได้ / ขายได้]</color>");
        EquipmentSlotType eqSlot = candidate.GetEquipmentSlot();
        var eqRef = _inv.GetEquippedRef(eqSlot);
        ItemData equipped = eqRef != null && !eqRef.IsEmpty ? eqRef.ResolveItem() : null;
        if (equipped == null)
            return GameLocalization.T("  |  <color=#167C4D>▲ Empty Slot</color>", "  |  <color=#167C4D>▲ ช่องว่าง ใส่ได้เลย</color>");

        int eqEnh = eqRef.enhancementLevel;
        var diffs = new List<string>(6);
        AppendShopDelta(diffs, GameLocalization.T("ATK", "โจมตี"), candidate.GetEnhancedDamage(candEnh) - equipped.GetEnhancedDamage(eqEnh));
        AppendShopDelta(diffs, GameLocalization.T("HP", "เลือด"), candidate.GetEnhancedMaxHealth(candEnh) - equipped.GetEnhancedMaxHealth(eqEnh));
        AppendShopDelta(diffs, GameLocalization.T("STA", "สตามิน่า"), candidate.GetEnhancedMaxStamina(candEnh) - equipped.GetEnhancedMaxStamina(eqEnh));
        AppendShopDelta(diffs, GameLocalization.T("DEF", "ป้องกัน"), candidate.GetEnhancedDefense(candEnh) - equipped.GetEnhancedDefense(eqEnh));
        int critDelta = Mathf.RoundToInt((candidate.critChanceBonus - equipped.critChanceBonus) * 100f);
        if (critDelta != 0)
        {
            string col = critDelta > 0 ? "#167C4D" : "#A62828";
            string sign = critDelta > 0 ? "+" : "";
            string arrow = critDelta > 0 ? "▲" : "▼";
            diffs.Add($"<color={col}>{sign}{critDelta}% {GameLocalization.T("CRIT", "คริ")} {arrow}</color>");
        }

        string prefix = GameLocalization.T("vs Equipped: ", "เทียบที่ใส่: ");
        string body = diffs.Count > 0 ? string.Join(" ", diffs) : GameLocalization.T("= Same", "= เท่าเดิม");
        return $"  |  {prefix}{body}";
    }

    private static void AppendShopDelta(List<string> list, string stat, int delta)
    {
        if (delta == 0) return;
        string col = delta > 0 ? "#167C4D" : "#A62828";
        string sign = delta > 0 ? "+" : "";
        string arrow = delta > 0 ? "▲" : "▼";
        list.Add($"<color={col}>{sign}{delta} {stat} {arrow}</color>");
    }

    private void RebuildBuyRows()
    {
        ClearRows(_buyRows);
        var entries = ShopCatalog.Entries;
        int playerLvl = _inv.Level;
        int playerGold = _inv.Gold;

        for (int i = 0; i < entries.Count; i++)
        {
            var e = entries[i];
            if (_buyFilter != ShopCategory.All && e.category != _buyFilter) continue;
            var item = e.ResolveItem();
            if (item == null) continue;

            var row = MakeRowContainer(_buyListContent, $"BuyRow_{e.itemId}", 84f);
            _buyRows.Add(row);

            Color tierCol = ItemData.GetTierColor(item.tier);
            Color inkTier = GrimoireTheme.GetInkTierColor(item.tier);
            BuildItemIconBox(row.transform, item, tierCol, 12f, 14f, 56f);

            string title = $"{item.displayName}   [{GameLocalization.TierName(item.tier)}]";
            var titleLbl = MakeLabel(row.transform, "Name", title, 16, FontStyle.Bold, TextAnchor.MiddleLeft,
                inkTier, 80f, 6f, 595f, 28f);
            GameLocalization.EnsureThaiVerticalSafe(titleLbl);

            string comparePart = BuildShopCompareSummary(item);
            string statsLine = string.IsNullOrEmpty(comparePart)
                ? $"{item.GetFormattedStatsSummary(0)}  •  {e.shopNote}"
                : $"{item.GetFormattedStatsSummary(0)}{comparePart}";
            var statLbl = MakeLabel(row.transform, "Stats", statsLine, 14, FontStyle.Normal, TextAnchor.MiddleLeft,
                GrimoireTheme.InkPrimary, 80f, 34f, 604f, 44f);
            statLbl.supportRichText = true;
            statLbl.resizeTextForBestFit = true;
            statLbl.resizeTextMinSize = 11;
            statLbl.resizeTextMaxSize = 14;

            bool lvlOk = playerLvl >= e.requiredLevel;
            bool gold1Ok = playerGold >= e.buyPrice;
            bool canAdd1 = _inv.CanAdd(item, 1);

            Color priceCol = !lvlOk ? GrimoireTheme.InkCrimson : (gold1Ok ? GrimoireTheme.InkGoldAccent : GrimoireTheme.InkCrimson);
            string reqTag = lvlOk
                ? $"{e.buyPrice:N0} G"
                : GameLocalization.Tf("{0:N0} G  (Req Lv.{1})", "{0:N0} G  (ต้องการ Lv.{1})", e.buyPrice, e.requiredLevel);
            MakeLabel(row.transform, "Price", reqTag, 14, FontStyle.Bold, TextAnchor.MiddleRight,
                priceCol, 690f, 18f, 198f, 38f);

            string capturedId = e.itemId;
            if (e.allowBulkBuy)
            {
                bool buy1Ready = lvlOk && gold1Ok && canAdd1;
                MakeWoodActionButton(row.transform, "Buy1", GameLocalization.T("Buy x1", "ซื้อ x1"), 902f, 18f, 98f, 40f, buy1Ready,
                    GrimoireTheme.BrassGoldBright, () => ExecuteBuy(capturedId, 1));

                bool buy5Ready = lvlOk && playerGold >= e.buyPrice * 5 && _inv.CanAdd(item, 5);
                MakeWoodActionButton(row.transform, "Buy5", GameLocalization.T("Buy x5", "ซื้อ x5"), 1006f, 18f, 98f, 40f, buy5Ready,
                    GrimoireTheme.WaxSealText, () => ExecuteBuy(capturedId, 5));
            }
            else
            {
                bool buyReady = lvlOk && gold1Ok && canAdd1;
                string lbl = !lvlOk
                    ? GameLocalization.Tf("Lv.{0} Locked", "ล็อก เลเวล {0}", e.requiredLevel)
                    : GameLocalization.T("Buy Item", "ซื้อไอเทม");
                MakeWoodActionButton(row.transform, "Buy1", lbl, 902f, 18f, 202f, 40f, buyReady,
                    GrimoireTheme.BrassGoldBright, () => ExecuteBuy(capturedId, 1));
            }
        }
    }

    private void RebuildSellRows()
    {
        ClearRows(_sellRows);

        _inv.GetBulkNormalSellPreview(out int normalCount, out int normalGold);
        if (_bulkSellBtn != null)
            _bulkSellBtn.interactable = normalCount > 0;
        if (_bulkSellBtnText != null)
        {
            _bulkSellBtnText.text = normalCount > 0
                ? GameLocalization.Tf("Sell All Normal (+0)  •  {0} item(s) (+{1:N0} G)", "ขายของทั่วไปทั้งหมด (+0)  •  {0} ชิ้น (+{1:N0} G)", normalCount, normalGold)
                : GameLocalization.T("Sell All Normal (+0)  •  None in Bag", "ขายของทั่วไปทั้งหมด (+0)  •  ไม่มีในกระเป๋า");
            _bulkSellBtnText.color = normalCount > 0 ? GrimoireTheme.BrassGoldBright : new Color(0.84f, 0.80f, 0.74f, 0.70f);
        }

        int shown = 0;
        for (int i = 0; i < _inv.Slots.Count; i++)
        {
            if (_inv.IsSlotEquipped(i)) continue;
            var slot = _inv.Slots[i];
            if (slot == null || slot.IsEmpty || slot.item == null) continue;

            shown++;
            ItemData item = slot.item;
            int enhLvl = slot.enhancementLevel;
            int qty = slot.quantity;
            int unitSell = ShopCatalog.GetUnitSellPrice(item, enhLvl);
            int stackSell = unitSell * qty;
            int capturedSlot = i;

            var row = MakeRowContainer(_sellListContent, $"SellRow_{i}", 84f);
            _sellRows.Add(row);

            Color tierCol = ItemData.GetTierColor(item.tier);
            Color inkTier = GrimoireTheme.GetInkTierColor(item.tier);
            BuildItemIconBox(row.transform, item, tierCol, 12f, 14f, 56f);

            string enhTag = enhLvl > 0 ? $"  +{enhLvl}" : "";
            string qtyTag = qty > 1 ? $"  x{qty}" : "";
            string lockTag = slot.isLocked ? GameLocalization.T("  [LOCKED]", "  [ล็อก]") : "";
            var sellNameLbl = MakeLabel(row.transform, "Name", $"{item.displayName}{enhTag}{qtyTag}{lockTag}   [{GameLocalization.TierName(item.tier)}]",
                16, FontStyle.Bold, TextAnchor.MiddleLeft, inkTier, 80f, 6f, 595f, 28f);
            GameLocalization.EnsureThaiVerticalSafe(sellNameLbl);

            string enhBonusNote = enhLvl > 0 ? GameLocalization.Tf("  (+{0}% enhance value)", "  (มูลค่าตีบวก +{0}%)", enhLvl * 20) : "";
            string sellCompare = BuildShopCompareSummary(item, enhLvl);
            var sellStatLbl = MakeLabel(row.transform, "Stats", $"{item.GetFormattedStatsSummary(enhLvl)}{enhBonusNote}{sellCompare}",
                14, FontStyle.Normal, TextAnchor.MiddleLeft, GrimoireTheme.InkPrimary, 80f, 34f, 604f, 44f);
            sellStatLbl.supportRichText = true;
            sellStatLbl.resizeTextForBestFit = true;
            sellStatLbl.resizeTextMinSize = 11;
            sellStatLbl.resizeTextMaxSize = 14;

            MakeLabel(row.transform, "Value",
                unitSell > 0
                    ? GameLocalization.Tf("+{0:N0} G each", "+{0:N0} G / ชิ้น", unitSell)
                    : GameLocalization.T("Unsellable", "ขายไม่ได้"),
                14, FontStyle.Bold,
                TextAnchor.MiddleRight,
                unitSell > 0 ? GrimoireTheme.InkEmerald : GrimoireTheme.InkMuted,
                690f, 22f, slot.isLocked ? 174f : 198f, 38f);

            if (unitSell <= 0)
            {
                MakeWoodActionButton(row.transform, "NoSellBtn", GameLocalization.T("Bound (Keep)", "ของเฉพาะตัว"), 902f, 17f, 202f, 40f, false,
                    GrimoireTheme.ParchmentMid, () => { });
            }
            else if (slot.isLocked)
            {
                Sprite lockSp = GrimoireTheme.GetLockSprite(true);
                if (lockSp != null)
                {
                    var lockImg = MakeImage(row.transform, "LockIcon", Color.white);
                    lockImg.sprite = lockSp;
                    lockImg.preserveAspect = true;
                    lockImg.raycastTarget = false;
                    Place(lockImg.rectTransform, 872f, 25f, 20f, 24f);
                }
                MakeWoodActionButton(row.transform, "LockedBtn", GameLocalization.T("LOCKED (Protected)", "ถูกล็อก (ป้องกันการขาย)"), 902f, 17f, 202f, 40f, false,
                    GrimoireTheme.ParchmentMid, () => { });
            }
            else if (qty > 1)
            {
                MakeWoodActionButton(row.transform, "Sell1", GameLocalization.T("Sell x1", "ขาย x1"), 902f, 17f, 94f, 40f, true,
                    GrimoireTheme.WaxSealText, () => RequestSellSlot(capturedSlot, 1));
                MakeWoodActionButton(row.transform, "SellAll", GameLocalization.Tf("All (+{0:N0}G)", "ทั้งหมด (+{0:N0}G)", stackSell), 1002f, 17f, 102f, 40f, true,
                    GrimoireTheme.BrassGoldBright, () => RequestSellSlot(capturedSlot, qty));
            }
            else
            {
                MakeWoodActionButton(row.transform, "Sell1", GameLocalization.Tf("Sell (+{0:N0} G)", "ขาย (+{0:N0} G)", unitSell), 902f, 17f, 202f, 40f, true,
                    GrimoireTheme.BrassGoldBright, () => RequestSellSlot(capturedSlot, 1));
            }
        }

        if (shown == 0)
        {
            var emptyRow = MakeRowContainer(_sellListContent, "SellEmpty", 72f);
            _sellRows.Add(emptyRow);
            MakeLabel(emptyRow.transform, "EmptyMsg",
                GameLocalization.T("No sellable spare items in your bag. (Equipped gear is safely protected.)", "ไม่มีไอเทมสำรองที่ขายได้ในกระเป๋า (อุปกรณ์ที่สวมใส่อยู่จะได้รับการป้องกัน)"),
                13, FontStyle.Italic, TextAnchor.MiddleCenter, GrimoireTheme.InkSecondary, 20f, 14f, 1060f, 44f);
        }
    }

    private void RebuildBuybackRows()
    {
        ClearRows(_buybackRows);
        var history = _inv.BuybackHistory;
        int playerGold = _inv.Gold;

        if (history.Count == 0)
        {
            var emptyRow = MakeRowContainer(_buybackListContent, "BuybackEmpty", 76f);
            _buybackRows.Add(emptyRow);
            MakeLabel(emptyRow.transform, "EmptyMsg",
                GameLocalization.T("No recently sold items in this session. Items you sell can be bought back here at exact sell price.", "ยังไม่มีไอเทมที่เพิ่งขายในรอบนี้ ไอเทมที่ขายไปสามารถซื้อคืนได้ที่นี่ในราคาเท่าเดิม"),
                13, FontStyle.Italic, TextAnchor.MiddleCenter, GrimoireTheme.InkSecondary, 20f, 16f, 1060f, 44f);
            return;
        }

        for (int i = 0; i < history.Count; i++)
        {
            var entry = history[i];
            var item = entry.ResolveItem();
            if (item == null) continue;

            int capturedIdx = i;
            var row = MakeRowContainer(_buybackListContent, $"BuybackRow_{i}", 84f);
            _buybackRows.Add(row);

            Color tierCol = ItemData.GetTierColor(item.tier);
            Color inkTier = GrimoireTheme.GetInkTierColor(item.tier);
            BuildItemIconBox(row.transform, item, tierCol, 12f, 14f, 56f);

            string enhTag = entry.enhancementLevel > 0 ? $"  +{entry.enhancementLevel}" : "";
            string qtyTag = entry.quantity > 1 ? $"  x{entry.quantity}" : "";
            var bbNameLbl = MakeLabel(row.transform, "Name", $"{item.displayName}{enhTag}{qtyTag}   [{GameLocalization.TierName(item.tier)}]",
                16, FontStyle.Bold, TextAnchor.MiddleLeft, inkTier, 80f, 6f, 595f, 28f);
            GameLocalization.EnsureThaiVerticalSafe(bbNameLbl);

            string pityNote = entry.enhanceFailStacks > 0 ? GameLocalization.Tf("  •  Saved Pity: +{0}%", "  •  แต้มสะสมตีบวก: +{0}%", entry.enhanceFailStacks) : "";
            string bbCompare = BuildShopCompareSummary(item, entry.enhancementLevel);
            var bbStatLbl = MakeLabel(row.transform, "Stats", $"{item.GetFormattedStatsSummary(entry.enhancementLevel)}{pityNote}{bbCompare}",
                14, FontStyle.Normal, TextAnchor.MiddleLeft, GrimoireTheme.InkPrimary, 80f, 34f, 604f, 44f);
            bbStatLbl.supportRichText = true;
            bbStatLbl.resizeTextForBestFit = true;
            bbStatLbl.resizeTextMinSize = 11;
            bbStatLbl.resizeTextMaxSize = 14;

            bool canAfford = playerGold >= entry.buybackPrice;
            bool canAdd = _inv.CanAdd(item, entry.quantity);
            bool ready = canAfford && canAdd;

            MakeLabel(row.transform, "Price", $"{entry.buybackPrice:N0} G", 14, FontStyle.Bold,
                TextAnchor.MiddleRight, canAfford ? GrimoireTheme.InkGoldAccent : GrimoireTheme.InkCrimson, 690f, 18f, 198f, 38f);

            MakeWoodActionButton(row.transform, "BuybackBtn", GameLocalization.T("Buy Back", "ซื้อคืน"), 902f, 17f, 202f, 40f, ready,
                GrimoireTheme.BrassGoldBright, () => ExecuteBuyback(capturedIdx));
        }
    }

    private void RebuildCraftRows()
    {
        if (_craftListContent == null) return;
        ClearRows(_craftRows);
        var recipes = CraftingCatalog.Recipes;
        int playerGold = _inv.Gold;
        int playerLevel = _inv.Level;

        for (int i = 0; i < recipes.Count; i++)
        {
            CraftingRecipe r = recipes[i];
            if (r == null) continue;
            ItemData resultItem = r.ResolveResultItem();
            if (resultItem == null) continue;

            string capturedId = r.recipeId;
            var row = MakeRowContainer(_craftListContent, $"CraftRow_{i}", 108f);
            _craftRows.Add(row);

            Color tierCol = ItemData.GetTierColor(resultItem.tier);
            Color inkTier = GrimoireTheme.GetInkTierColor(resultItem.tier);
            BuildItemIconBox(row.transform, resultItem, tierCol, 12f, 26f, 56f);

            string title = GameLocalization.T(r.displayNameEn, r.displayNameTh);
            string lvTag = r.requiredLevel > 1 ? $"  (Lv.{r.requiredLevel}+)" : "";
            var craftNameLbl = MakeLabel(row.transform, "Name", $"{title}{lvTag}   [{GameLocalization.TierName(resultItem.tier)}]",
                16, FontStyle.Bold, TextAnchor.MiddleLeft, inkTier, 80f, 6f, 650f, 28f);
            GameLocalization.EnsureThaiVerticalSafe(craftNameLbl);

            // รายการวัตถุดิบพร้อมสีเขียว/แดงเข้มอ่านง่ายตามจำนวนจริงในกระเป๋า
            bool hasAllMats = true;
            var parts = new List<string>(4);
            if (r.ingredients != null)
            {
                for (int k = 0; k < r.ingredients.Length; k++)
                {
                    var ing = r.ingredients[k];
                    int have = _inv.CountAvailableItemById(ing.itemId);
                    bool ok = have >= ing.quantity;
                    if (!ok) hasAllMats = false;
                    ItemData mat = ItemRegistry.Get(ing.itemId);
                    string matName = mat != null ? mat.displayName : ing.itemId;
                    string hex = ok ? "#0F6B3E" : "#9E1C1C";
                    parts.Add($"<b><color={hex}>{matName} {have}/{ing.quantity}</color></b>");
                }
            }
            string ingText = string.Join("  +  ", parts);
            string desc = GameLocalization.T(r.descriptionEn, r.descriptionTh);
            var matLbl = MakeLabel(row.transform, "Ingredients", $"{ingText}\n{desc}",
                13, FontStyle.Normal, TextAnchor.MiddleLeft, GrimoireTheme.InkPrimary, 80f, 34f, 650f, 66f);
            matLbl.supportRichText = true;
            matLbl.resizeTextForBestFit = true;
            matLbl.resizeTextMinSize = 11;
            matLbl.resizeTextMaxSize = 13;

            bool levelOk = playerLevel >= r.requiredLevel;
            bool goldOk = playerGold >= r.goldCost;
            bool bagOk = _inv.CanAdd(resultItem, r.resultQuantity);
            bool ready = levelOk && goldOk && hasAllMats && bagOk;

            MakeLabel(row.transform, "Price", $"{r.goldCost:N0} G", 14, FontStyle.Bold,
                TextAnchor.MiddleRight, goldOk ? GrimoireTheme.InkGoldAccent : GrimoireTheme.InkCrimson, 730f, 22f, 158f, 38f);

            string btnLabel = !levelOk
                ? $"Lv.{r.requiredLevel}+"
                : (!bagOk ? GameLocalization.T("Bag Full", "กระเป๋าเต็ม") : GameLocalization.T("Craft", "หลอม/ปรุง"));
            MakeWoodActionButton(row.transform, "CraftBtn", btnLabel, 902f, 22f, 202f, 40f, ready,
                GrimoireTheme.BrassGoldBright, () => ExecuteCraft(capturedId));
        }
    }

    private void ExecuteCraft(string recipeId)
    {
        if (_inv == null) return;
        var res = _inv.TryCraftRecipe(recipeId);
        if (res.succeeded)
        {
            GameAudioManager.Play(GameSfxCue.UiClick);
            SetFeedback(res.message, new Color(0.32f, 0.96f, 0.70f, 1f));
        }
        else
        {
            GameAudioManager.Play(GameSfxCue.Warning);
            SetFeedback(res.message, new Color(1.0f, 0.42f, 0.34f, 1f));
        }
        Refresh();
    }

    private void ExecuteBuy(string itemId, int qty)
    {
        if (_inv == null) return;
        var res = _inv.TryBuyFromShop(itemId, qty);
        GameAudioManager.Play(res.succeeded ? GameSfxCue.ShopBuy : GameSfxCue.Warning);
        SetFeedback(res.message, res.succeeded ? new Color(0.32f, 0.96f, 0.70f, 1f) : new Color(1f, 0.45f, 0.35f));
        Refresh();
    }

    private void ExecuteBuyback(int buybackIndex)
    {
        if (_inv == null) return;
        var res = _inv.TryBuybackFromShop(buybackIndex);
        GameAudioManager.Play(res.succeeded ? GameSfxCue.ShopBuyback : GameSfxCue.Warning);
        SetFeedback(res.message, res.succeeded ? new Color(0.32f, 0.96f, 0.70f, 1f) : new Color(1f, 0.45f, 0.35f));
        Refresh();
    }

    private void RequestSellSlot(int slotIndex, int qty)
    {
        if (_inv == null) return;
        var slot = _inv.GetSlot(slotIndex);
        if (slot == null || slot.IsEmpty || slot.item == null) return;

        if (ShopCatalog.RequiresSellConfirmation(slot.item, slot.enhancementLevel))
        {
            int sellQty = Mathf.Min(slot.quantity, qty);
            int totalGold = ShopCatalog.GetUnitSellPrice(slot.item, slot.enhancementLevel) * sellQty;
            string enhTag = slot.enhancementLevel > 0 ? $" +{slot.enhancementLevel}" : "";
            ShowConfirm(
                "CONFIRM VALUABLE SALE",
                $"Sell {sellQty}x [{ItemData.GetTierDisplayName(slot.item.tier)}] {slot.item.displayName}{enhTag}\nfor +{totalGold:N0} Gold?\n\n(This item can also be used as Blacksmith 5-Bar Fodder!)",
                () => ExecuteSellSlot(slotIndex, sellQty));
            return;
        }

        ExecuteSellSlot(slotIndex, qty);
    }

    private void ExecuteSellSlot(int slotIndex, int qty)
    {
        if (_inv == null) return;
        var res = _inv.TrySellSlotToShop(slotIndex, qty);
        GameAudioManager.Play(res.succeeded ? GameSfxCue.ShopSell : GameSfxCue.Warning);
        SetFeedback(res.message, res.succeeded ? GrimoireTheme.BrassGoldBright : new Color(1f, 0.45f, 0.35f));
        Refresh();
    }

    private void OnBulkSellNormalClicked()
    {
        if (_inv == null) return;
        _inv.GetBulkNormalSellPreview(out int count, out int gold);
        if (count <= 0) return;

        ShowConfirm(
            "SELL ALL NORMAL (+0) GEAR",
            $"Sell {count} un-enhanced Normal equipment item(s) from your bag\nfor +{gold:N0} Gold?\n\n(Locked items, Equipped items, Potions, Rare/Epic/Legendary, and +1 gear are kept safe.)",
            () =>
            {
                var res = _inv.SellAllUnenhancedNormalItems();
                GameAudioManager.Play(res.succeeded ? GameSfxCue.ShopSell : GameSfxCue.Warning);
                SetFeedback(res.message, res.succeeded ? GrimoireTheme.BrassGoldBright : new Color(1f, 0.45f, 0.35f));
                Refresh();
            });
    }

    private void SetFeedback(string message, Color color)
    {
        if (_feedbackText != null)
        {
            _feedbackText.text = message;
            _feedbackText.color = color;
        }
    }

    // ------------------------------------------------------------------ Confirm Dialog Helpers

    private void BuildConfirmOverlay(Transform parent)
    {
        var dim = MakeImage(parent, "ConfirmOverlay", new Color(0.02f, 0.015f, 0.012f, 0.78f));
        FillWithPadding(dim.rectTransform, 0f);
        _confirmOverlay = dim.gameObject;

        var box = MakeImage(dim.transform, "ConfirmBox", Color.white);
        GrimoireTheme.ApplySliced(box, GrimoireTheme.GetLeatherCoverSprite(), Color.white);
        UITheme.AddShadow(box.gameObject, 5f);
        var br = box.rectTransform;
        br.anchorMin = br.anchorMax = br.pivot = new Vector2(0.5f, 0.5f);
        br.sizeDelta = new Vector2(560f, 264f);
        br.anchoredPosition = Vector2.zero;

        var boxInner = MakeImage(box.transform, "ConfirmInner", Color.white);
        GrimoireTheme.ApplySliced(boxInner, GrimoireTheme.GetParchmentPageSprite(), Color.white);
        FillWithPadding(boxInner.rectTransform, 14f);

        _confirmTitleText = MakeLabel(boxInner.transform, "ConfirmTitle", "CONFIRM SALE", 17, FontStyle.Bold,
            TextAnchor.MiddleCenter, GrimoireTheme.InkCrimson, 22f, 18f, 488f, 30f);

        _confirmBodyText = MakeLabel(boxInner.transform, "ConfirmBody", "", 13, FontStyle.Bold,
            TextAnchor.MiddleCenter, GrimoireTheme.InkPrimary, 26f, 52f, 480f, 110f);

        _confirmYesBtn = MakeWoodActionButton(boxInner.transform, "ConfirmYes", "Confirm Sell", 72f, 174f, 184f, 42f, true,
            new Color(1.00f, 0.78f, 0.60f, 1f), () => { });

        _confirmNoBtn = MakeWoodActionButton(boxInner.transform, "ConfirmNo", "Cancel", 276f, 174f, 184f, 42f, true,
            GrimoireTheme.WaxSealText, () => { });

        _confirmOverlay.SetActive(false);
    }

    private void ShowConfirm(string title, string body, Action onConfirm)
    {
        _pendingConfirmAction = onConfirm;
        if (_confirmTitleText != null) _confirmTitleText.text = title;
        if (_confirmBodyText != null) _confirmBodyText.text = body;
        if (_confirmOverlay != null) _confirmOverlay.SetActive(true);
    }

    private void HideConfirm()
    {
        _pendingConfirmAction = null;
        if (_confirmOverlay != null) _confirmOverlay.SetActive(false);
    }

    // ------------------------------------------------------------------ UI Builder Helpers

    private Transform BuildScrollList(Transform parent, string name, float x, float y, float w, float h)
    {
        var bg = MakeImage(parent, name, new Color(0.92f, 0.86f, 0.74f, 0.90f));
        GrimoireTheme.ApplySliced(bg, GrimoireTheme.GetParchmentInsetSprite(), new Color(0.92f, 0.86f, 0.74f, 0.90f));
        Place(bg.rectTransform, x, y, w, h);

        var scroll = bg.gameObject.AddComponent<ScrollRect>();
        scroll.horizontal = false;
        scroll.vertical = true;
        scroll.movementType = ScrollRect.MovementType.Clamped;
        scroll.scrollSensitivity = 32f;

        var viewport = new GameObject("Viewport", typeof(RectTransform), typeof(Image), typeof(RectMask2D));
        viewport.transform.SetParent(bg.transform, false);
        viewport.GetComponent<Image>().color = new Color(0f, 0f, 0f, 0.01f);
        var vpRt = (RectTransform)viewport.transform;
        FillWithPadding(vpRt, 8f);
        scroll.viewport = vpRt;

        var content = new GameObject("Content", typeof(RectTransform), typeof(VerticalLayoutGroup), typeof(ContentSizeFitter));
        content.transform.SetParent(viewport.transform, false);
        var crt = (RectTransform)content.transform;
        crt.anchorMin = new Vector2(0f, 1f);
        crt.anchorMax = new Vector2(1f, 1f);
        crt.pivot = new Vector2(0.5f, 1f);
        crt.anchoredPosition = Vector2.zero;
        crt.sizeDelta = Vector2.zero;

        var vlg = content.GetComponent<VerticalLayoutGroup>();
        vlg.spacing = 6f;
        vlg.padding = new RectOffset(4, 4, 4, 6);
        vlg.childControlWidth = true;
        vlg.childControlHeight = false;
        vlg.childForceExpandWidth = true;
        vlg.childForceExpandHeight = false;

        content.GetComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
        scroll.content = crt;
        return content.transform;
    }

    private GameObject MakeRowContainer(Transform parent, string name, float height)
    {
        var bg = MakeImage(parent, name, Color.white);
        GrimoireTheme.ApplySliced(bg, GrimoireTheme.GetParchmentInsetSprite(), Color.white);
        bg.raycastTarget = false;
        var le = bg.gameObject.AddComponent<LayoutElement>();
        le.preferredHeight = height;
        le.minHeight = height;
        return bg.gameObject;
    }

    private void BuildItemIconBox(Transform parent, ItemData item, Color tierCol, float x, float y, float size)
    {
        Sprite mBoxSp = GrimoireTheme.GetMarketIconBoxSprite(false);
        var border = MakeImage(parent, "IconBorder", mBoxSp != null ? Color.white : tierCol);
        if (mBoxSp != null)
            GrimoireTheme.ApplySliced(border, mBoxSp, Color.white);
        else
            UITheme.ApplySlicedStyle(border, tierCol);
        border.raycastTarget = false;
        Place(border.rectTransform, x, y, size, size);

        var inner = MakeImage(border.transform, "IconBg", new Color(0.16f, 0.12f, 0.09f, 0.94f));
        inner.raycastTarget = false;
        FillWithPadding(inner.rectTransform, mBoxSp != null ? 5f : 2.5f);

        var icon = MakeImage(inner.transform, "Icon", HudIcons.GetIconTintColor(item));
        icon.sprite = HudIcons.GetForItem(item);
        icon.preserveAspect = true;
        icon.raycastTarget = false;
        FillWithPadding(icon.rectTransform, 1.5f);
    }

    private void ClearRows(List<GameObject> rows)
    {
        for (int i = 0; i < rows.Count; i++)
        {
            if (rows[i] != null) Destroy(rows[i]);
        }
        rows.Clear();
    }

    private Button MakeWoodTabBtn(Transform parent, string name, string text, float x, float w, out Image bg, out Text label)
    {
        bg = MakeImage(parent, name, Color.white);
        Place(bg.rectTransform, x, 11f, w, 38f);
        var btn = bg.gameObject.AddComponent<Button>();
        GrimoireTheme.ApplySpriteSwapWoodButton(btn, bg);
        label = MakeLabel(bg.transform, "Label", text, 13, FontStyle.Bold, TextAnchor.MiddleCenter,
            GrimoireTheme.WaxSealText, 4f, 0f, w - 8f, 38f);
        UITheme.AddShadow(label.gameObject, 1f);
        return btn;
    }

    private Button MakeWoodSmallBtn(Transform parent, string name, string text, float x, float y, float w, float h,
        UnityEngine.Events.UnityAction onClick, out Image bg, out Text label)
    {
        bg = MakeImage(parent, name, Color.white);
        Place(bg.rectTransform, x, y, w, h);
        var btn = bg.gameObject.AddComponent<Button>();
        GrimoireTheme.ApplySpriteSwapWoodButton(btn, bg);
        btn.onClick.AddListener(onClick);
        label = MakeLabel(bg.transform, "Label", text, 12, FontStyle.Bold, TextAnchor.MiddleCenter,
            GrimoireTheme.WaxSealText, 4f, 0f, w - 8f, h);
        UITheme.AddShadow(label.gameObject, 1f);
        return btn;
    }

    private Button MakeWoodActionButton(Transform parent, string name, string text, float x, float y, float w, float h,
        bool enabled, Color textColor, UnityEngine.Events.UnityAction onClick)
    {
        var bg = MakeImage(parent, name, Color.white);
        Place(bg.rectTransform, x, y, w, h);
        var btn = bg.gameObject.AddComponent<Button>();
        GrimoireTheme.ApplySpriteSwapWoodButton(btn, bg);
        btn.interactable = enabled;
        btn.onClick.AddListener(onClick);
        var lbl = MakeLabel(bg.transform, "Label", text, 12, FontStyle.Bold, TextAnchor.MiddleCenter,
            enabled ? textColor : new Color(0.84f, 0.80f, 0.74f, 0.65f), 4f, 0f, w - 8f, h);
        UITheme.AddShadow(lbl.gameObject, 1f);
        return btn;
    }

    private static void MakeGoldDivider(Transform parent, float x, float y, float w)
    {
        var div = new GameObject("GoldDivider", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        div.transform.SetParent(parent, false);
        var img = div.GetComponent<Image>();
        Sprite sp = GrimoireTheme.GetDividerGoldSprite();
        img.sprite = sp != null ? sp : UITheme.GetHorizontalDividerSprite();
        img.color = Color.white;
        img.raycastTarget = false;
        Place(img.rectTransform, x, sp != null ? y - 6f : y, w, sp != null ? 16f : 3f);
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
