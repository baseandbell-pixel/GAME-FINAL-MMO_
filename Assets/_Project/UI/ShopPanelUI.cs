using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

/// <summary>
/// หน้าต่างร้านค้าของ NPC Merchant ใน Safe Zone (ธีม Dark Obsidian + Brushed Gold + Jade Accent):
///   - แท็บ [BUY]: ซื้อ Consumables, Normal Gear (Lv.1+), Rare Gear (Lv.8+) — ไม่มีขาย Epic/Legendary
///   - แท็บ [SELL]: ขายของในกระเป๋า (บล็อกของที่สวมใส่อยู่), ปุ่ม Sell All Normal (+0), และกล่องยืนยันสำหรับของ Rare+ หรือ +1 ขึ้นไป
///   - Zero OnGUI(), อัปเดตเฉพาะตอนเปิด/เกิด Event, ใช้ GameplayInput Blocker และปิดอัตโนมัติเมื่อเดินห่าง NPC หรือกด [Esc]
/// </summary>
public class ShopPanelUI : MonoBehaviour
{
    public static ShopPanelUI Instance { get; private set; }

    private enum ShopTab { Buy = 0, Sell = 1, Buyback = 2 }

    private const float PanelW = 1180f;
    private const float PanelH = 720f;

    public bool IsOpen => _open;
    public bool IsUsingEditableCanvas => _panel != null && _usingPrefabReferences;

    private InventoryManager _inv;
    private TownNpcInteractable _activeNpc;
    private bool _open;
    private bool _pushedBlocker;
    private bool _usingPrefabReferences;
    private bool _listenersBound;
    private ShopTab _tab = ShopTab.Buy;
    private ShopCategory _buyFilter = ShopCategory.All;
    private Font _font;

    [Header("Editable Unity Canvas References — Shop Header & Tabs (UI Team)")]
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

    [Header("Editable Unity Canvas References — Sections & Lists (UI Team)")]
    [SerializeField] private GameObject _buySection;
    [SerializeField] private GameObject _sellSection;
    [SerializeField] private GameObject _buybackSection;
    [SerializeField] private Button[] _filterBtns = new Button[4];
    [SerializeField] private Image[] _filterBgs = new Image[4];
    [SerializeField] private Text[] _filterTexts = new Text[4];
    [SerializeField] private Transform _buyListContent;
    [SerializeField] private Transform _sellListContent;
    [SerializeField] private Transform _buybackListContent;

    private readonly List<GameObject> _buyRows = new List<GameObject>();
    private readonly List<GameObject> _sellRows = new List<GameObject>();
    private readonly List<GameObject> _buybackRows = new List<GameObject>();

    [Header("Editable Unity Canvas References — Bulk Sell, Feedback & Confirm (UI Team)")]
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
        if (_panel != null)
        {
            _usingPrefabReferences = true;
            BindSerializedListeners();
            _panel.SetActive(false);
            if (_confirmOverlay != null) _confirmOverlay.SetActive(false);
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

    private void Init(InventoryManager inv)
    {
        Instance = this;
        _inv = inv;
        _font = UITheme.GetFont();
        EnsureEventSystem();

        var canvasGo = new GameObject("Canvas");
        canvasGo.transform.SetParent(transform, false);
        var canvas = canvasGo.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 60;
        var scaler = canvasGo.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;
        canvasGo.AddComponent<GraphicRaycaster>();

        // กรอบหลักสี Brushed Gold + พื้นใน Dark Obsidian
        var frame = MakeImage(canvasGo.transform, "ShopOuterFrame", UITheme.BrushedGold);
        UITheme.ApplySlicedStyle(frame, UITheme.BrushedGold);
        UITheme.AddShadow(frame.gameObject, 3f);
        _panel = frame.gameObject;
        var pr = frame.rectTransform;
        pr.anchorMin = pr.anchorMax = pr.pivot = new Vector2(0.5f, 0.5f);
        pr.sizeDelta = new Vector2(PanelW, PanelH);
        pr.anchoredPosition = new Vector2(0f, 16f);

        var inner = MakeImage(_panel.transform, "PanelInner", UITheme.ObsidianDeep);
        UITheme.ApplySlicedStyle(inner, UITheme.ObsidianDeep);
        FillWithPadding(inner.rectTransform, 3f);

        // ============================================================
        // แถบหัวด้านบน
        // ============================================================
        var header = MakeImage(inner.transform, "HeaderBar", UITheme.ObsidianHeader);
        Place(header.rectTransform, 0f, 0f, PanelW - 6f, 56f);

        _titleText = MakeLabel(header.transform, "Title", "TOWN MERCHANT  •  SHOP", 16, FontStyle.Bold,
            TextAnchor.MiddleLeft, UITheme.BrushedGoldBright, 16f, 10f, 276f, 36f);
        UITheme.AddShadow(_titleText.gameObject, 1f);

        _tabBuyBtn = MakeTabBtn(header.transform, "TabBuy", "[ BUY ]", 296f, 114f, true, () => { }, out _tabBuyBg, out _tabBuyText);
        _tabSellBtn = MakeTabBtn(header.transform, "TabSell", "[ SELL ]", 418f, 114f, false, () => { }, out _tabSellBg, out _tabSellText);
        _tabBuybackBtn = MakeTabBtn(header.transform, "TabBuyback", "[ BUYBACK (0) ]", 540f, 166f, false, () => { }, out _tabBuybackBg, out _tabBuybackText);

        _headerStatsText = MakeLabel(header.transform, "HeaderStats", "", 14, FontStyle.Bold,
            TextAnchor.MiddleRight, UITheme.BrushedGoldBright, 712f, 10f, 314f, 36f);

        _closeBtn = MakeTabBtn(header.transform, "CloseBtn", "Close [Esc]", 1036f, 122f, false, () => { }, out _, out _);

        // ============================================================
        // ส่วนแท็บ BUY
        // ============================================================
        _buySection = new GameObject("BuySection", typeof(RectTransform));
        _buySection.transform.SetParent(inner.transform, false);
        Place((RectTransform)_buySection.transform, 16f, 66f, PanelW - 38f, 578f);

        // แถบกรองหมวดหมู่สินค้า
        var filterBar = MakeImage(_buySection.transform, "FilterBar", UITheme.ObsidianPanel);
        UITheme.ApplySlicedStyle(filterBar, UITheme.ObsidianPanel);
        Place(filterBar.rectTransform, 0f, 0f, PanelW - 38f, 46f);

        string[] filterNames = { "All Stock", "Consumables", "Normal Gear (Lv.1+)", "Rare Gear (Lv.8+)" };
        float fx = 10f;
        for (int i = 0; i < 4; i++)
        {
            float fw = i == 0 ? 128f : (i == 1 ? 148f : 186f);
            _filterBtns[i] = MakeSmallBtn(filterBar.transform, $"Filter_{i}", filterNames[i], fx, 7f, fw, 32f,
                () => { }, out _filterBgs[i], out _filterTexts[i]);
            fx += fw + 8f;
        }

        MakeLabel(filterBar.transform, "ExclusiveNote",
            "Epic & Legendary gear are drop-only (Frontier Camps & BossOgre)", 12, FontStyle.Italic,
            TextAnchor.MiddleRight, UITheme.TextSecondary, 680f, 8f, 450f, 30f);

        _buyListContent = BuildScrollList(_buySection.transform, "BuyScroll", 0f, 54f, PanelW - 38f, 524f);

        // ============================================================
        // ส่วนแท็บ SELL
        // ============================================================
        _sellSection = new GameObject("SellSection", typeof(RectTransform));
        _sellSection.transform.SetParent(inner.transform, false);
        Place((RectTransform)_sellSection.transform, 16f, 66f, PanelW - 38f, 578f);

        var sellBar = MakeImage(_sellSection.transform, "SellActionBar", UITheme.ObsidianPanel);
        UITheme.ApplySlicedStyle(sellBar, UITheme.ObsidianPanel);
        Place(sellBar.rectTransform, 0f, 0f, PanelW - 38f, 52f);

        _sellSummaryText = MakeLabel(sellBar.transform, "SellSummary",
            "Sell spare bag items (~30% base + 20% per +Enhance). Equipped gear is protected.",
            13, FontStyle.Normal, TextAnchor.MiddleLeft, UITheme.TextSecondary, 14f, 8f, 680f, 36f);

        var bulkBg = MakeImage(sellBar.transform, "BulkSellBtn", new Color(0.54f, 0.34f, 0.12f, 1f));
        UITheme.ApplySlicedStyle(bulkBg, new Color(0.54f, 0.34f, 0.12f, 1f));
        Place(bulkBg.rectTransform, PanelW - 38f - 374f, 8f, 362f, 36f);
        _bulkSellBtn = bulkBg.gameObject.AddComponent<Button>();
        _bulkSellBtn.targetGraphic = bulkBg;
        _bulkSellBtn.onClick.AddListener(OnBulkSellNormalClicked);
        _bulkSellBtnText = MakeLabel(bulkBg.transform, "Label", "Sell All Normal (+0)", 13, FontStyle.Bold,
            TextAnchor.MiddleCenter, Color.white, 6f, 0f, 350f, 36f);

        _sellListContent = BuildScrollList(_sellSection.transform, "SellScroll", 0f, 60f, PanelW - 38f, 518f);

        // ============================================================
        // ส่วนแท็บ BUYBACK (ซื้อคืน 5 ชิ้นล่าสุดในเซสชันนี้ราคาเท่าทุน)
        // ============================================================
        _buybackSection = new GameObject("BuybackSection", typeof(RectTransform));
        _buybackSection.transform.SetParent(inner.transform, false);
        Place((RectTransform)_buybackSection.transform, 16f, 66f, PanelW - 38f, 578f);

        var bbBar = MakeImage(_buybackSection.transform, "BuybackInfoBar", UITheme.ObsidianPanel);
        UITheme.ApplySlicedStyle(bbBar, UITheme.ObsidianPanel);
        Place(bbBar.rectTransform, 0f, 0f, PanelW - 38f, 46f);
        MakeLabel(bbBar.transform, "BuybackNote",
            "Accidentally sold an item? Buy back up to your last 5 sold items in this session for the exact Gold received (+Enhance & Pity preserved!).",
            13, FontStyle.Normal, TextAnchor.MiddleLeft, UITheme.JadeAccent, 14f, 8f, PanelW - 70f, 30f);

        _buybackListContent = BuildScrollList(_buybackSection.transform, "BuybackScroll", 0f, 54f, PanelW - 38f, 524f);

        // ============================================================
        // แถบข้อความแจ้งเตือนด้านล่าง
        // ============================================================
        _feedbackBg = MakeImage(inner.transform, "FeedbackBar", UITheme.ObsidianHeader);
        UITheme.ApplySlicedStyle(_feedbackBg, UITheme.ObsidianHeader);
        Place(_feedbackBg.rectTransform, 16f, 654f, PanelW - 38f, 44f);
        _feedbackText = MakeLabel(_feedbackBg.transform, "FeedbackText",
            "Welcome! Buy potions & starter gear, or sell duplicate drops for Gold.", 14, FontStyle.Bold,
            TextAnchor.MiddleLeft, UITheme.JadeAccent, 16f, 4f, PanelW - 70f, 36f);

        // ============================================================
        // กล่องยืนยันการขาย (Confirm Dialog Overlay)
        // ============================================================
        BuildConfirmOverlay(inner.transform);
        BindSerializedListeners();

        _panel.SetActive(false);
    }

    private void OpenInternal(TownNpcInteractable npc, InventoryManager inv)
    {
        // ปิดหน้าต่างอื่นก่อนเพื่อไม่ให้ซ้อนทับและป้องกัน Blocker ค้าง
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
            string nName = npc != null ? npc.NpcName.ToUpperInvariant() : "TOWN MERCHANT";
            _titleText.text = $"{nName}  •  SAFE ZONE SHOP";
        }

        HideConfirm();
        SetFeedback("Welcome! Buy supplies or sell surplus gear (Equipped gear is safe).", UITheme.JadeAccent);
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
        if (_inv != null) _inv.Changed -= Refresh;
        if (_pushedBlocker)
        {
            GameplayInput.PopBlocker("ShopPanelUI");
            _pushedBlocker = false;
        }
    }

    private void Update()
    {
        if (!_open) return;

        var kb = Keyboard.current;
        if (kb != null && kb.escapeKey.wasPressedThisFrame)
        {
            GameplayInput.MarkEscapeConsumed();
            if (_confirmOverlay != null && _confirmOverlay.activeSelf)
                HideConfirm();
            else
                SetOpen(false);
            return;
        }

        // ปิดอัตโนมัติหากผู้เล่นตายหรือเดินห่างจาก NPC เกินระยะที่กำหนด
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
            {
                SetOpen(false);
            }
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
        bool isBuyback = _tab == ShopTab.Buyback;
        if (_buySection != null) _buySection.SetActive(isBuy);
        if (_sellSection != null) _sellSection.SetActive(isSell);
        if (_buybackSection != null) _buybackSection.SetActive(isBuyback);

        Color activeBg = UITheme.BrushedGold;
        Color idleBg = new Color(0.14f, 0.17f, 0.24f, 1f);
        Color activeTxt = new Color(0.08f, 0.06f, 0.02f, 1f);

        if (_tabBuyBg != null) _tabBuyBg.color = isBuy ? activeBg : idleBg;
        if (_tabBuyText != null) _tabBuyText.color = isBuy ? activeTxt : Color.white;
        if (_tabSellBg != null) _tabSellBg.color = isSell ? activeBg : idleBg;
        if (_tabSellText != null) _tabSellText.color = isSell ? activeTxt : Color.white;
        if (_tabBuybackBg != null) _tabBuybackBg.color = isBuyback ? activeBg : idleBg;
        if (_tabBuybackText != null) _tabBuybackText.color = isBuyback ? activeTxt : Color.white;
    }

    public void Refresh()
    {
        if (!_open || _inv == null) return;

        if (_tabBuybackText != null)
            _tabBuybackText.text = $"[ BUYBACK ({_inv.BuybackHistory.Count}) ]";

        if (_headerStatsText != null)
        {
            _headerStatsText.text = $"Gold: {_inv.Gold:N0} G   |   Lv.{_inv.Level}   |   Bag: {_inv.OccupiedBagSlotCount}/{_inv.Capacity}";
        }

        // อัปเดตสีปุ่มกรองหมวดหมู่ Buy
        Color activeF = UITheme.JadeButton;
        Color idleF = new Color(0.13f, 0.16f, 0.23f, 1f);
        for (int i = 0; i < 4; i++)
        {
            bool sel = (int)_buyFilter == i;
            if (_filterBgs[i] != null) _filterBgs[i].color = sel ? activeF : idleF;
            if (_filterTexts[i] != null) _filterTexts[i].color = sel ? Color.white : UITheme.TextSecondary;
        }

        if (_tab == ShopTab.Buy)
            RebuildBuyRows();
        else if (_tab == ShopTab.Sell)
            RebuildSellRows();
        else
            RebuildBuybackRows();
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

            var row = MakeRowContainer(_buyListContent, $"BuyRow_{e.itemId}", 76f);
            _buyRows.Add(row);

            Color tierCol = ItemData.GetTierColor(item.tier);
            BuildItemIconBox(row.transform, item, tierCol, 12f, 10f, 56f);

            string title = $"{item.displayName}  [{ItemData.GetTierDisplayName(item.tier)}]";
            MakeLabel(row.transform, "Name", title, 15, FontStyle.Bold, TextAnchor.MiddleLeft,
                tierCol, 80f, 8f, 440f, 24f);

            string statsLine = $"{item.GetFormattedStatsSummary(0)}  •  {e.shopNote}";
            MakeLabel(row.transform, "Stats", statsLine, 12, FontStyle.Normal, TextAnchor.MiddleLeft,
                UITheme.TextSecondary, 80f, 36f, 620f, 28f);

            bool lvlOk = playerLvl >= e.requiredLevel;
            bool gold1Ok = playerGold >= e.buyPrice;
            bool canAdd1 = _inv.CanAdd(item, 1);

            Color priceCol = !lvlOk ? new Color(0.95f, 0.45f, 0.35f) : (gold1Ok ? UITheme.BrushedGoldBright : new Color(0.95f, 0.38f, 0.32f));
            string reqTag = lvlOk ? $"{e.buyPrice:N0} G" : $"{e.buyPrice:N0} G  (Req Lv.{e.requiredLevel})";
            MakeLabel(row.transform, "Price", reqTag, 15, FontStyle.Bold, TextAnchor.MiddleRight,
                priceCol, 706f, 18f, 194f, 38f);

            string capturedId = e.itemId;
            if (e.allowBulkBuy)
            {
                bool buy1Ready = lvlOk && gold1Ok && canAdd1;
                var b1 = MakeActionButton(row.transform, "Buy1", "Buy x1", 914f, 18f, 94f, 40f,
                    buy1Ready ? UITheme.JadeButton : new Color(0.20f, 0.22f, 0.28f), buy1Ready,
                    () => ExecuteBuy(capturedId, 1));
                b1.interactable = buy1Ready;

                bool buy5Ready = lvlOk && playerGold >= e.buyPrice * 5 && _inv.CanAdd(item, 5);
                var b5 = MakeActionButton(row.transform, "Buy5", "Buy x5", 1016f, 18f, 94f, 40f,
                    buy5Ready ? new Color(0.16f, 0.48f, 0.62f) : new Color(0.20f, 0.22f, 0.28f), buy5Ready,
                    () => ExecuteBuy(capturedId, 5));
                b5.interactable = buy5Ready;
            }
            else
            {
                bool buyReady = lvlOk && gold1Ok && canAdd1;
                string lbl = !lvlOk ? $"Lv.{e.requiredLevel} Locked" : "Buy";
                var b1 = MakeActionButton(row.transform, "Buy1", lbl, 914f, 18f, 196f, 40f,
                    buyReady ? UITheme.JadeButton : new Color(0.20f, 0.22f, 0.28f), buyReady,
                    () => ExecuteBuy(capturedId, 1));
                b1.interactable = buyReady;
            }
        }
    }

    private void RebuildSellRows()
    {
        ClearRows(_sellRows);

        _inv.GetBulkNormalSellPreview(out int normalCount, out int normalGold);
        if (_bulkSellBtn != null)
        {
            _bulkSellBtn.interactable = normalCount > 0;
            var img = _bulkSellBtn.GetComponent<Image>();
            if (img != null)
                img.color = normalCount > 0 ? new Color(0.68f, 0.42f, 0.14f, 1f) : new Color(0.20f, 0.22f, 0.28f, 1f);
        }
        if (_bulkSellBtnText != null)
        {
            _bulkSellBtnText.text = normalCount > 0
                ? $"Sell All Normal (+0)  •  {normalCount} item(s) (+{normalGold:N0} G)"
                : "Sell All Normal (+0)  •  None in Bag";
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

            var row = MakeRowContainer(_sellListContent, $"SellRow_{i}", 74f);
            _sellRows.Add(row);

            Color tierCol = ItemData.GetTierColor(item.tier);
            BuildItemIconBox(row.transform, item, tierCol, 12f, 9f, 56f);

            string enhTag = enhLvl > 0 ? $"  +{enhLvl}" : "";
            string qtyTag = qty > 1 ? $"  x{qty}" : "";
            string lockTag = slot.isLocked ? "  [LOCKED]" : "";
            MakeLabel(row.transform, "Name", $"{item.displayName}{enhTag}{qtyTag}{lockTag}  [{ItemData.GetTierDisplayName(item.tier)}]",
                15, FontStyle.Bold, TextAnchor.MiddleLeft, tierCol, 80f, 8f, 540f, 24f);

            string enhBonusNote = enhLvl > 0 ? $"  (includes +{enhLvl * 20}% enhance value)" : "";
            MakeLabel(row.transform, "Stats", $"{item.GetFormattedStatsSummary(enhLvl)}{enhBonusNote}",
                12, FontStyle.Normal, TextAnchor.MiddleLeft, UITheme.TextSecondary, 80f, 36f, 610f, 26f);

            MakeLabel(row.transform, "Value", $"+{unitSell:N0} G each", 15, FontStyle.Bold,
                TextAnchor.MiddleRight, UITheme.BrushedGoldBright, 700f, 18f, 198f, 38f);

            if (slot.isLocked)
            {
                MakeActionButton(row.transform, "LockedBtn", "LOCKED (In Bag)", 914f, 17f, 198f, 40f,
                    new Color(0.24f, 0.22f, 0.16f), false, () => { });
            }
            else if (qty > 1)
            {
                MakeActionButton(row.transform, "Sell1", "Sell x1", 914f, 17f, 92f, 40f,
                    new Color(0.56f, 0.34f, 0.14f), true,
                    () => RequestSellSlot(capturedSlot, 1));
                MakeActionButton(row.transform, "SellAll", $"All (+{stackSell:N0}G)", 1012f, 17f, 102f, 40f,
                    new Color(0.68f, 0.30f, 0.14f), true,
                    () => RequestSellSlot(capturedSlot, qty));
            }
            else
            {
                MakeActionButton(row.transform, "Sell1", $"Sell (+{unitSell:N0} G)", 914f, 17f, 198f, 40f,
                    new Color(0.60f, 0.36f, 0.14f), true,
                    () => RequestSellSlot(capturedSlot, 1));
            }
        }

        if (shown == 0)
        {
            var emptyRow = MakeRowContainer(_sellListContent, "SellEmpty", 72f);
            _sellRows.Add(emptyRow);
            MakeLabel(emptyRow.transform, "EmptyMsg",
                "No sellable spare items in your bag. (Equipped gear is safely protected.)",
                14, FontStyle.Italic, TextAnchor.MiddleCenter, UITheme.TextMuted, 20f, 14f, PanelW - 90f, 44f);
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
                "No recently sold items in this session. Items you sell can be bought back here at exact sell price.",
                14, FontStyle.Italic, TextAnchor.MiddleCenter, UITheme.TextMuted, 20f, 16f, PanelW - 90f, 44f);
            return;
        }

        for (int i = 0; i < history.Count; i++)
        {
            var entry = history[i];
            var item = entry.ResolveItem();
            if (item == null) continue;

            int capturedIdx = i;
            var row = MakeRowContainer(_buybackListContent, $"BuybackRow_{i}", 74f);
            _buybackRows.Add(row);

            Color tierCol = ItemData.GetTierColor(item.tier);
            BuildItemIconBox(row.transform, item, tierCol, 12f, 9f, 56f);

            string enhTag = entry.enhancementLevel > 0 ? $"  +{entry.enhancementLevel}" : "";
            string qtyTag = entry.quantity > 1 ? $"  x{entry.quantity}" : "";
            MakeLabel(row.transform, "Name", $"{item.displayName}{enhTag}{qtyTag}  [{ItemData.GetTierDisplayName(item.tier)}]",
                15, FontStyle.Bold, TextAnchor.MiddleLeft, tierCol, 80f, 8f, 540f, 24f);

            string pityNote = entry.enhanceFailStacks > 0 ? $"  •  Saved Pity: +{entry.enhanceFailStacks}%" : "";
            MakeLabel(row.transform, "Stats", $"{item.GetFormattedStatsSummary(entry.enhancementLevel)}{pityNote}",
                12, FontStyle.Normal, TextAnchor.MiddleLeft, UITheme.TextSecondary, 80f, 36f, 610f, 26f);

            bool canAfford = playerGold >= entry.buybackPrice;
            bool canAdd = _inv.CanAdd(item, entry.quantity);
            bool ready = canAfford && canAdd;

            MakeLabel(row.transform, "Price", $"{entry.buybackPrice:N0} G", 15, FontStyle.Bold,
                TextAnchor.MiddleRight, canAfford ? UITheme.BrushedGoldBright : new Color(1f, 0.40f, 0.34f), 700f, 18f, 198f, 38f);

            MakeActionButton(row.transform, "BuybackBtn", "Buy Back", 914f, 17f, 198f, 40f,
                ready ? UITheme.JadeButton : new Color(0.20f, 0.22f, 0.28f), ready,
                () => ExecuteBuyback(capturedIdx));
        }
    }

    private void ExecuteBuy(string itemId, int qty)
    {
        if (_inv == null) return;
        var res = _inv.TryBuyFromShop(itemId, qty);
        GameAudioManager.Play(res.succeeded ? GameSfxCue.ShopBuy : GameSfxCue.Warning);
        SetFeedback(res.message, res.succeeded ? UITheme.JadeAccent : new Color(1f, 0.45f, 0.35f));
        Refresh();
    }

    private void ExecuteBuyback(int buybackIndex)
    {
        if (_inv == null) return;
        var res = _inv.TryBuybackFromShop(buybackIndex);
        GameAudioManager.Play(res.succeeded ? GameSfxCue.ShopBuyback : GameSfxCue.Warning);
        SetFeedback(res.message, res.succeeded ? UITheme.JadeAccent : new Color(1f, 0.45f, 0.35f));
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
        SetFeedback(res.message, res.succeeded ? UITheme.BrushedGoldBright : new Color(1f, 0.45f, 0.35f));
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
                SetFeedback(res.message, res.succeeded ? UITheme.BrushedGoldBright : new Color(1f, 0.45f, 0.35f));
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
        var dim = MakeImage(parent, "ConfirmOverlay", new Color(0.02f, 0.02f, 0.04f, 0.80f));
        FillWithPadding(dim.rectTransform, 0f);
        _confirmOverlay = dim.gameObject;

        var box = MakeImage(dim.transform, "ConfirmBox", UITheme.BrushedGold);
        UITheme.ApplySlicedStyle(box, UITheme.BrushedGold);
        var br = box.rectTransform;
        br.anchorMin = br.anchorMax = br.pivot = new Vector2(0.5f, 0.5f);
        br.sizeDelta = new Vector2(540f, 246f);
        br.anchoredPosition = Vector2.zero;

        var boxInner = MakeImage(box.transform, "ConfirmInner", UITheme.ObsidianPanel);
        UITheme.ApplySlicedStyle(boxInner, UITheme.ObsidianPanel);
        FillWithPadding(boxInner.rectTransform, 3f);

        _confirmTitleText = MakeLabel(boxInner.transform, "ConfirmTitle", "CONFIRM SALE", 17, FontStyle.Bold,
            TextAnchor.MiddleCenter, UITheme.BrushedGoldBright, 16f, 14f, 502f, 32f);

        _confirmBodyText = MakeLabel(boxInner.transform, "ConfirmBody", "", 14, FontStyle.Normal,
            TextAnchor.MiddleCenter, UITheme.TextPrimary, 22f, 54f, 490f, 114f);

        _confirmYesBtn = MakeActionButton(boxInner.transform, "ConfirmYes", "Confirm Sell", 72f, 178f, 180f, 44f,
            new Color(0.72f, 0.30f, 0.14f), true, () => { });

        _confirmNoBtn = MakeActionButton(boxInner.transform, "ConfirmNo", "Cancel", 282f, 178f, 180f, 44f,
            new Color(0.20f, 0.24f, 0.32f), true, () => { });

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
        var bg = MakeImage(parent, name, UITheme.ObsidianPanel);
        UITheme.ApplySlicedStyle(bg, UITheme.ObsidianPanel);
        Place(bg.rectTransform, x, y, w, h);

        var scroll = bg.gameObject.AddComponent<ScrollRect>();
        scroll.horizontal = false;
        scroll.vertical = true;
        scroll.movementType = ScrollRect.MovementType.Clamped;
        scroll.scrollSensitivity = 32f;

        var viewport = new GameObject("Viewport", typeof(RectTransform), typeof(Image), typeof(Mask));
        viewport.transform.SetParent(bg.transform, false);
        var vpImg = viewport.GetComponent<Image>();
        vpImg.color = new Color(1f, 1f, 1f, 0.01f);
        viewport.GetComponent<Mask>().showMaskGraphic = false;
        var vpRt = (RectTransform)viewport.transform;
        FillWithPadding(vpRt, 6f);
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

        var fitter = content.GetComponent<ContentSizeFitter>();
        fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

        scroll.content = crt;
        return content.transform;
    }

    private GameObject MakeRowContainer(Transform parent, string name, float height)
    {
        var bg = MakeImage(parent, name, UITheme.ObsidianSlot);
        UITheme.ApplySlicedStyle(bg, UITheme.ObsidianSlot);
        var le = bg.gameObject.AddComponent<LayoutElement>();
        le.preferredHeight = height;
        le.minHeight = height;
        return bg.gameObject;
    }

    private void BuildItemIconBox(Transform parent, ItemData item, Color tierCol, float x, float y, float size)
    {
        var border = MakeImage(parent, "IconBorder", tierCol);
        UITheme.ApplySlicedStyle(border, tierCol);
        Place(border.rectTransform, x, y, size, size);

        var inner = MakeImage(border.transform, "IconBg", UITheme.ObsidianDeep);
        FillWithPadding(inner.rectTransform, 2f);

        var icon = MakeImage(inner.transform, "Icon", Color.white);
        icon.sprite = HudIcons.GetForItem(item);
        icon.preserveAspect = true;
        FillWithPadding(icon.rectTransform, 6f);
    }

    private void ClearRows(List<GameObject> rows)
    {
        for (int i = 0; i < rows.Count; i++)
        {
            if (rows[i] != null) Destroy(rows[i]);
        }
        rows.Clear();
    }

    private Button MakeTabBtn(Transform parent, string name, string text, float x, float w, bool active,
        UnityEngine.Events.UnityAction onClick, out Image bg, out Text label)
    {
        Color bgCol = active ? UITheme.BrushedGold : new Color(0.14f, 0.17f, 0.24f, 1f);
        bg = MakeImage(parent, name, bgCol);
        UITheme.ApplySlicedStyle(bg, bgCol);
        Place(bg.rectTransform, x, 9f, w, 38f);
        var btn = bg.gameObject.AddComponent<Button>();
        btn.targetGraphic = bg;
        btn.onClick.AddListener(onClick);
        label = MakeLabel(bg.transform, "Label", text, 14, FontStyle.Bold, TextAnchor.MiddleCenter,
            active ? new Color(0.08f, 0.06f, 0.02f) : Color.white, 4f, 0f, w - 8f, 38f);
        return btn;
    }

    private Button MakeSmallBtn(Transform parent, string name, string text, float x, float y, float w, float h,
        UnityEngine.Events.UnityAction onClick, out Image bg, out Text label)
    {
        bg = MakeImage(parent, name, new Color(0.13f, 0.16f, 0.23f, 1f));
        UITheme.ApplySlicedStyle(bg, new Color(0.13f, 0.16f, 0.23f, 1f));
        Place(bg.rectTransform, x, y, w, h);
        var btn = bg.gameObject.AddComponent<Button>();
        btn.targetGraphic = bg;
        btn.onClick.AddListener(onClick);
        label = MakeLabel(bg.transform, "Label", text, 13, FontStyle.Bold, TextAnchor.MiddleCenter,
            Color.white, 4f, 0f, w - 8f, h);
        return btn;
    }

    private Button MakeActionButton(Transform parent, string name, string text, float x, float y, float w, float h,
        Color color, bool enabled, UnityEngine.Events.UnityAction onClick)
    {
        var bg = MakeImage(parent, name, color);
        UITheme.ApplySlicedStyle(bg, color);
        Place(bg.rectTransform, x, y, w, h);
        var btn = bg.gameObject.AddComponent<Button>();
        btn.targetGraphic = bg;
        btn.interactable = enabled;
        btn.onClick.AddListener(onClick);
        MakeLabel(bg.transform, "Label", text, 13, FontStyle.Bold, TextAnchor.MiddleCenter,
            enabled ? Color.white : UITheme.TextMuted, 4f, 0f, w - 8f, h);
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
