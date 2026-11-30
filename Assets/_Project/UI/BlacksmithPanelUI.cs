using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

/// <summary>
/// หน้าต่างตีบวกอุปกรณ์ของ NPC Master Blacksmith ใน Safe Zone (FC Online 5-Bar Boost × Action MMO Safety Hybrid):
///   - หลอด Boost 5 ขีดชัดเจน (Bar 1..5): ใส่วัตถุดิบได้อิสระ 1–5 ชิ้น เห็นอัตราสำเร็จรวม Pity แบบเรียลไทม์
///   - กติกา Option A (MMO Friendly): ตีพลาดไม่แตก ไม่ลดขั้น เสียเฉพาะ Gold + วัตถุดิบ และได้แต้ม Pity สเกลตามขีด Boost
///   - ปุ่ม Auto-Fill 5 Bars เลือกวัตถุดิบ Normal/Rare อัตโนมัติ (ข้าม Epic/Legendary เพื่อกันเผลอย่อยของแรร์!)
///   - Zero OnGUI(), ใช้ GameplayInput Blocker และปิดอัตโนมัติเมื่อเดินห่าง NPC หรือกด [Esc]
/// </summary>
public class BlacksmithPanelUI : MonoBehaviour
{
    public static BlacksmithPanelUI Instance { get; private set; }

    private const float PanelW = 1240f;
    private const float PanelH = 750f;
    private static readonly Color ForgeAmber = new Color(1.00f, 0.64f, 0.18f, 1f);
    private static readonly Color ForgeButton = new Color(0.76f, 0.36f, 0.10f, 1f);

    public bool IsOpen => _open;
    public bool IsUsingEditableCanvas => _panel != null && _usingPrefabReferences;
    public int TargetSlotIndex => _targetSlotIndex;
    public IReadOnlyList<int> SelectedFodderIndices => _fodderIndices;
    public string LastFeedback => _feedbackText != null ? _feedbackText.text : string.Empty;

    private InventoryManager _inv;
    private TownNpcInteractable _activeNpc;
    private bool _open;
    private bool _pushedBlocker;
    private bool _usingPrefabReferences;
    private bool _listenersBound;
    private Font _font;

    private int _targetSlotIndex = -1;
    private readonly List<int> _fodderIndices = new List<int>(EnhancementSystem.MaxFodderSlots);

    [Header("Editable Unity Canvas References — Header (UI Team)")]
    [SerializeField] private GameObject _panel;
    [SerializeField] private Text _titleText;
    [SerializeField] private Text _headerStatsText;
    [SerializeField] private Button _closeBtn;

    [Header("Editable Unity Canvas References — Target Equipment (Left Column)")]
    [SerializeField] private Button[] _eqQuickBtns = new Button[4];
    [SerializeField] private Image[] _eqQuickBgs = new Image[4];
    [SerializeField] private Text[] _eqQuickTexts = new Text[4];
    [SerializeField] private Image _targetBorder;
    [SerializeField] private Image _targetIcon;
    [SerializeField] private Text _targetTitleText;
    [SerializeField] private Text _targetSubtitleText;
    [SerializeField] private Text _statCompareText;
    [SerializeField] private Button _clearTargetBtn;

    [Header("Editable Unity Canvas References — FC Online 5-Bar Boost Gauge (Center Column)")]
    [SerializeField] private Image[] _barFills = new Image[5];
    [SerializeField] private Text _boostBarsLabel;
    [SerializeField] private Text _successRateLabel;
    [SerializeField] private Text _pityInfoLabel;
    [SerializeField] private Button[] _fodderBtns = new Button[5];
    [SerializeField] private Image[] _fodderBorders = new Image[5];
    [SerializeField] private Text[] _fodderTexts = new Text[5];
    [SerializeField] private Button _autoFillBtn;
    [SerializeField] private Button _clearFodderBtn;
    [SerializeField] private Text _goldCostText;
    [SerializeField] private Button _enhanceBtn;
    [SerializeField] private Image _enhanceBtnBg;
    [SerializeField] private Text _enhanceBtnText;
    [SerializeField] private Text _feedbackText;

    [Header("Editable Unity Canvas References — Spare Bag List (Right Column)")]
    [SerializeField] private Transform _bagListContent;
    private readonly List<GameObject> _bagRows = new List<GameObject>();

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
        }
    }

    private static BlacksmithPanelUI EnsureInstance(InventoryManager inv)
    {
        if (Instance != null)
        {
            if (Instance._panel == null) Instance.Init(inv);
            return Instance;
        }
        var existing = FindAnyObjectByType<BlacksmithPanelUI>();
        if (existing != null)
        {
            Instance = existing;
            if (existing._panel == null) existing.Init(inv);
            return existing;
        }
        var go = new GameObject("BlacksmithPanelUI");
        var ui = go.AddComponent<BlacksmithPanelUI>();
        ui.Init(inv);
        return ui;
    }

    /// <summary>
    /// สำหรับ Editor Prefab Builder: สร้างโครงสร้าง Canvas แบบแก้ไขได้พร้อมผูกหลอด Boost 5 ขีดและทุกปุ่มไว้ใน Inspector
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

        if (_closeBtn != null) { _closeBtn.onClick.RemoveAllListeners(); _closeBtn.onClick.AddListener(() => SetOpen(false)); }
        if (_clearTargetBtn != null) { _clearTargetBtn.onClick.RemoveAllListeners(); _clearTargetBtn.onClick.AddListener(ClearTarget); }
        if (_autoFillBtn != null) { _autoFillBtn.onClick.RemoveAllListeners(); _autoFillBtn.onClick.AddListener(() => { GameAudioManager.Play(GameSfxCue.UiClick); AutoFillFiveBars(); }); }
        if (_clearFodderBtn != null) { _clearFodderBtn.onClick.RemoveAllListeners(); _clearFodderBtn.onClick.AddListener(() => { GameAudioManager.Play(GameSfxCue.UiClick); ClearFodder(); }); }
        if (_enhanceBtn != null) { _enhanceBtn.onClick.RemoveAllListeners(); _enhanceBtn.onClick.AddListener(OnEnhanceClicked); }

        EquipmentSlotType[] eqTypes = { EquipmentSlotType.Sword, EquipmentSlotType.Shield, EquipmentSlotType.Armor, EquipmentSlotType.Pants };
        if (_eqQuickBtns != null)
        {
            for (int i = 0; i < _eqQuickBtns.Length && i < eqTypes.Length; i++)
            {
                if (_eqQuickBtns[i] == null) continue;
                var slotType = eqTypes[i];
                _eqQuickBtns[i].onClick.RemoveAllListeners();
                _eqQuickBtns[i].onClick.AddListener(() => { GameAudioManager.Play(GameSfxCue.UiClick); SelectEquippedAsTarget(slotType); });
            }
        }

        if (_fodderBtns != null)
        {
            for (int f = 0; f < _fodderBtns.Length; f++)
            {
                if (_fodderBtns[f] == null) continue;
                int slotIdx = f;
                _fodderBtns[f].onClick.RemoveAllListeners();
                _fodderBtns[f].onClick.AddListener(() => { GameAudioManager.Play(GameSfxCue.UiClick); RemoveFodderAt(slotIdx); });
            }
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

        var frame = MakeImage(canvasGo.transform, "BlacksmithOuterFrame", UITheme.BrushedGold);
        UITheme.ApplySlicedStyle(frame, UITheme.BrushedGold);
        UITheme.AddShadow(frame.gameObject, 3f);
        _panel = frame.gameObject;
        var pr = frame.rectTransform;
        pr.anchorMin = pr.anchorMax = pr.pivot = new Vector2(0.5f, 0.5f);
        pr.sizeDelta = new Vector2(PanelW, PanelH);
        pr.anchoredPosition = new Vector2(0f, 14f);

        var inner = MakeImage(_panel.transform, "PanelInner", UITheme.ObsidianDeep);
        UITheme.ApplySlicedStyle(inner, UITheme.ObsidianDeep);
        FillWithPadding(inner.rectTransform, 3f);

        // ============================================================
        // แถบหัวด้านบน
        // ============================================================
        var header = MakeImage(inner.transform, "HeaderBar", UITheme.ObsidianHeader);
        Place(header.rectTransform, 0f, 0f, PanelW - 6f, 56f);

        _titleText = MakeLabel(header.transform, "Title", "MASTER BLACKSMITH  •  5-BAR BOOST FORGE", 16, FontStyle.Bold,
            TextAnchor.MiddleLeft, ForgeAmber, 18f, 10f, 520f, 36f);
        UITheme.AddShadow(_titleText.gameObject, 1f);

        _headerStatsText = MakeLabel(header.transform, "HeaderStats", "", 14, FontStyle.Bold,
            TextAnchor.MiddleRight, UITheme.BrushedGoldBright, 560f, 10f, 520f, 36f);

        _closeBtn = MakeActionButton(header.transform, "CloseBtn", "Close [Esc]", 1096f, 9f, 124f, 38f,
            new Color(0.16f, 0.19f, 0.27f), true, () => { });

        // ============================================================
        // คอลัมน์ซ้าย: เลือกอุปกรณ์เป้าหมาย + แสดงสเตตัสก่อน/หลัง (396px)
        // ============================================================
        var leftCol = MakeImage(inner.transform, "TargetColumn", UITheme.ObsidianPanel);
        UITheme.ApplySlicedStyle(leftCol, UITheme.ObsidianPanel);
        Place(leftCol.rectTransform, 14f, 66f, 396f, 610f);

        MakeLabel(leftCol.transform, "EqTitle", "1. SELECT TARGET EQUIPMENT", 14, FontStyle.Bold,
            TextAnchor.MiddleLeft, UITheme.BrushedGoldBright, 14f, 12f, 368f, 24f);
        MakeLabel(leftCol.transform, "EqSub", "Pick Equipped Gear below or click [Target] from your Bag:", 12, FontStyle.Normal,
            TextAnchor.MiddleLeft, UITheme.TextSecondary, 14f, 36f, 368f, 20f);

        EquipmentSlotType[] eqTypes = { EquipmentSlotType.Sword, EquipmentSlotType.Shield, EquipmentSlotType.Armor, EquipmentSlotType.Pants };
        string[] eqNames = { "WEAPON", "SHIELD", "ARMOR", "PANTS" };
        for (int i = 0; i < 4; i++)
        {
            int idx = i;
            float bx = (i % 2) == 0 ? 14f : 204f;
            float by = i < 2 ? 62f : 112f;
            var bg = MakeImage(leftCol.transform, $"EqQuick_{i}", UITheme.ObsidianSlot);
            UITheme.ApplySlicedStyle(bg, UITheme.ObsidianSlot);
            Place(bg.rectTransform, bx, by, 178f, 44f);
            var btn = bg.gameObject.AddComponent<Button>();
            btn.targetGraphic = bg;
            btn.onClick.AddListener(() => SelectEquippedAsTarget(eqTypes[idx]));
            _eqQuickBtns[i] = btn;
            _eqQuickBgs[i] = bg;
            _eqQuickTexts[i] = MakeLabel(bg.transform, "Txt", eqNames[i], 12, FontStyle.Bold,
                TextAnchor.MiddleCenter, UITheme.TextPrimary, 6f, 2f, 166f, 40f);
        }

        // กล่องแสดงไอเทมเป้าหมาย
        var targetBox = MakeImage(leftCol.transform, "TargetBox", UITheme.ObsidianDeep);
        UITheme.ApplySlicedStyle(targetBox, UITheme.ObsidianDeep);
        Place(targetBox.rectTransform, 14f, 168f, 368f, 134f);

        _targetBorder = MakeImage(targetBox.transform, "TargetIconBorder", UITheme.BrushedGoldDark);
        UITheme.ApplySlicedStyle(_targetBorder, UITheme.BrushedGoldDark);
        Place(_targetBorder.rectTransform, 14f, 18f, 82f, 82f);
        var tInner = MakeImage(_targetBorder.transform, "IconBg", UITheme.ObsidianSlot);
        FillWithPadding(tInner.rectTransform, 3f);
        _targetIcon = MakeImage(tInner.transform, "Icon", Color.white);
        _targetIcon.preserveAspect = true;
        FillWithPadding(_targetIcon.rectTransform, 8f);

        _targetTitleText = MakeLabel(targetBox.transform, "TargetTitle", "No Target Selected", 16, FontStyle.Bold,
            TextAnchor.UpperLeft, UITheme.TextPrimary, 108f, 18f, 248f, 46f);
        _targetSubtitleText = MakeLabel(targetBox.transform, "TargetSub", "Choose equipment to forge (+1..+10)", 13, FontStyle.Normal,
            TextAnchor.UpperLeft, UITheme.TextSecondary, 108f, 66f, 248f, 34f);

        _clearTargetBtn = MakeActionButton(targetBox.transform, "ClearTarget", "Change / Clear Target", 14f, 104f, 340f, 24f,
            new Color(0.18f, 0.21f, 0.29f), true, ClearTarget);

        // กล่องเทียบสเตตัสก่อน / หลังตีบวก
        var statBox = MakeImage(leftCol.transform, "StatCompareBox", UITheme.ObsidianDeep);
        UITheme.ApplySlicedStyle(statBox, UITheme.ObsidianDeep);
        Place(statBox.rectTransform, 14f, 314f, 368f, 182f);

        MakeLabel(statBox.transform, "StatTitle", "UPGRADE STAT PREVIEW (FLAT INTEGER)", 13, FontStyle.Bold,
            TextAnchor.MiddleLeft, UITheme.JadeAccent, 12f, 10f, 344f, 22f);
        _statCompareText = MakeLabel(statBox.transform, "StatBody",
            "Select an item to preview exact +1 level stat gains.", 14, FontStyle.Normal,
            TextAnchor.UpperLeft, UITheme.TextPrimary, 12f, 38f, 344f, 134f);

        // กล่องอธิบายกฎปลอดภัย Option A
        var ruleBox = MakeImage(leftCol.transform, "SafetyNoteBox", new Color(0.08f, 0.16f, 0.15f, 0.95f));
        UITheme.ApplySlicedStyle(ruleBox, new Color(0.08f, 0.16f, 0.15f, 0.95f));
        Place(ruleBox.rectTransform, 14f, 508f, 368f, 88f);
        MakeLabel(ruleBox.transform, "RuleTitle", "SAFE FORGE GUARANTEE (NO DOWNGRADE)", 12, FontStyle.Bold,
            TextAnchor.MiddleLeft, UITheme.JadeAccent, 12f, 8f, 344f, 20f);
        MakeLabel(ruleBox.transform, "RuleBody",
            "• Failed attempts NEVER break or downgrade gear.\n" +
            "• Pity (+1%..+6% based on Boost Bars) stacks up to +60%.\n" +
            "• Enhanced fodder (+N) adds +0.25 Bars per +level!",
            12, FontStyle.Normal, TextAnchor.UpperLeft, UITheme.TextSecondary, 12f, 30f, 344f, 54f);

        // ============================================================
        // คอลัมน์กลาง: FC ONLINE 5-BAR BOOST GAUGE + 5 FODDER SLOTS (412px)
        // ============================================================
        var midCol = MakeImage(inner.transform, "ForgeColumn", UITheme.ObsidianPanel);
        UITheme.ApplySlicedStyle(midCol, UITheme.ObsidianPanel);
        Place(midCol.rectTransform, 420f, 66f, 412f, 610f);

        MakeLabel(midCol.transform, "BoostHeader", "2. 5-BAR BOOST GAUGE  (FC ONLINE STYLE)", 14, FontStyle.Bold,
            TextAnchor.MiddleLeft, ForgeAmber, 14f, 12f, 384f, 24f);

        // กล่องหลอด Boost 5 ขีด
        var gaugeBox = MakeImage(midCol.transform, "FiveBarGaugeBox", UITheme.ObsidianDeep);
        UITheme.ApplySlicedStyle(gaugeBox, UITheme.ObsidianDeep);
        Place(gaugeBox.rectTransform, 14f, 42f, 384f, 152f);

        _boostBarsLabel = MakeLabel(gaugeBox.transform, "BarsLabel", "BOOST:  0.00 / 5.00 BARS", 13, FontStyle.Bold,
            TextAnchor.MiddleCenter, UITheme.BrushedGoldBright, 8f, 10f, 368f, 24f);

        // วาด 5 ช่องหลอดเรียงต่อกัน
        float barStartX = 16f;
        float barW = 66f;
        float barGap = 6f;
        for (int b = 0; b < 5; b++)
        {
            float bx = barStartX + b * (barW + barGap);
            var segBg = MakeImage(gaugeBox.transform, $"BarBg_{b + 1}", new Color(0.14f, 0.16f, 0.22f, 1f));
            UITheme.ApplySlicedStyle(segBg, new Color(0.14f, 0.16f, 0.22f, 1f));
            Place(segBg.rectTransform, bx, 40f, barW, 34f);

            var fill = MakeImage(segBg.transform, "Fill", ForgeAmber);
            fill.sprite = UITheme.GetFillSprite();
            fill.type = Image.Type.Filled;
            fill.fillMethod = Image.FillMethod.Horizontal;
            fill.fillOrigin = (int)Image.OriginHorizontal.Left;
            fill.fillAmount = 0f;
            FillWithPadding(fill.rectTransform, 2f);
            _barFills[b] = fill;

            var numLbl = MakeLabel(segBg.transform, "Num", $"{b + 1}", 14, FontStyle.Bold,
                TextAnchor.MiddleCenter, Color.white, 0f, 0f, barW, 34f);
            UITheme.AddShadow(numLbl.gameObject, 1.5f);
        }

        _successRateLabel = MakeLabel(gaugeBox.transform, "RateLabel", "SUCCESS CHANCE:  0%", 18, FontStyle.Bold,
            TextAnchor.MiddleCenter, UITheme.TextPrimary, 10f, 82f, 364f, 30f);
        _pityInfoLabel = MakeLabel(gaugeBox.transform, "PityLabel", "Add 1–5 spare gear items from the right panel.", 12, FontStyle.Normal,
            TextAnchor.MiddleCenter, UITheme.TextSecondary, 10f, 114f, 364f, 32f);

        // ช่องใส่วัตถุดิบ 5 ช่อง (คลิกเพื่อถอดออก)
        MakeLabel(midCol.transform, "FodderHeader", "3. FODDER SLOTS  (1–5 Items • Click to Remove)", 12, FontStyle.Bold,
            TextAnchor.MiddleLeft, UITheme.BrushedGoldBright, 14f, 206f, 384f, 22f);

        for (int f = 0; f < EnhancementSystem.MaxFodderSlots; f++)
        {
            int slotIdx = f;
            float fy = 232f + f * 44f;
            var fBorder = MakeImage(midCol.transform, $"FodderSlot_{f + 1}", new Color(0.24f, 0.27f, 0.34f));
            UITheme.ApplySlicedStyle(fBorder, new Color(0.24f, 0.27f, 0.34f));
            Place(fBorder.rectTransform, 14f, fy, 384f, 38f);

            var fInner = MakeImage(fBorder.transform, "Inner", UITheme.ObsidianSlot);
            FillWithPadding(fInner.rectTransform, 2f);

            var btn = fBorder.gameObject.AddComponent<Button>();
            btn.targetGraphic = fInner;
            btn.onClick.AddListener(() => RemoveFodderAt(slotIdx));

            _fodderBtns[f] = btn;
            _fodderBorders[f] = fBorder;
            _fodderTexts[f] = MakeLabel(fInner.transform, "Txt", $"[ Slot {f + 1} ]  Empty — click bag item on right", 13, FontStyle.Normal,
                TextAnchor.MiddleLeft, UITheme.TextMuted, 10f, 0f, 360f, 34f);
        }

        // ปุ่มลัด Auto-Fill 5 Bars & Clear Fodder
        _autoFillBtn = MakeActionButton(midCol.transform, "AutoFillBtn", "Auto-Fill 5 Bars (Normal/Rare)", 14f, 460f, 248f, 38f,
            UITheme.JadeButton, true, AutoFillFiveBars);
        _clearFodderBtn = MakeActionButton(midCol.transform, "ClearFodderBtn", "Clear All", 270f, 460f, 128f, 38f,
            new Color(0.22f, 0.24f, 0.32f), true, ClearFodder);

        // ค่าใช้จ่าย Gold & ปุ่ม ENHANCE หลัก
        _goldCostText = MakeLabel(midCol.transform, "GoldCost", "Forge Cost:  —", 15, FontStyle.Bold,
            TextAnchor.MiddleCenter, UITheme.BrushedGoldBright, 14f, 506f, 384f, 28f);

        _enhanceBtnBg = MakeImage(midCol.transform, "EnhanceBtn", ForgeButton);
        UITheme.ApplySlicedStyle(_enhanceBtnBg, ForgeButton);
        Place(_enhanceBtnBg.rectTransform, 14f, 538f, 384f, 56f);
        _enhanceBtn = _enhanceBtnBg.gameObject.AddComponent<Button>();
        _enhanceBtn.targetGraphic = _enhanceBtnBg;
        _enhanceBtn.onClick.AddListener(OnEnhanceClicked);
        _enhanceBtnText = MakeLabel(_enhanceBtnBg.transform, "EnhanceTxt", "SELECT TARGET & FODDER", 16, FontStyle.Bold,
            TextAnchor.MiddleCenter, Color.white, 8f, 0f, 368f, 56f);
        UITheme.AddShadow(_enhanceBtnText.gameObject, 1.5f);

        // ============================================================
        // คอลัมน์ขวา: รายการอุปกรณ์ในกระเป๋า (386px)
        // ============================================================
        var rightCol = MakeImage(inner.transform, "BagColumn", UITheme.ObsidianPanel);
        UITheme.ApplySlicedStyle(rightCol, UITheme.ObsidianPanel);
        Place(rightCol.rectTransform, 842f, 66f, 378f, 610f);

        MakeLabel(rightCol.transform, "BagHeader", "SPARE EQUIPMENT IN BAG", 14, FontStyle.Bold,
            TextAnchor.MiddleLeft, UITheme.BrushedGoldBright, 14f, 12f, 350f, 24f);
        MakeLabel(rightCol.transform, "BagSub", "Use [+Bar] as Fodder or [Target] to enhance bag gear:", 12, FontStyle.Normal,
            TextAnchor.MiddleLeft, UITheme.TextSecondary, 14f, 36f, 350f, 20f);

        _bagListContent = BuildScrollList(rightCol.transform, "BagScroll", 10f, 62f, 358f, 536f);

        // ============================================================
        // แถบข้อความผลลัพธ์ด้านล่าง
        // ============================================================
        var fbBg = MakeImage(inner.transform, "FeedbackBar", UITheme.ObsidianHeader);
        UITheme.ApplySlicedStyle(fbBg, UITheme.ObsidianHeader);
        Place(fbBg.rectTransform, 14f, 686f, PanelW - 34f, 44f);
        _feedbackText = MakeLabel(fbBg.transform, "FeedbackTxt",
            "Select equipment on the left, fill up to 5 Boost Bars, then forge!", 14, FontStyle.Bold,
            TextAnchor.MiddleLeft, UITheme.JadeAccent, 16f, 4f, PanelW - 66f, 36f);

        BindSerializedListeners();
        _panel.SetActive(false);
    }

    private void OpenInternal(TownNpcInteractable npc, InventoryManager inv)
    {
        ShopPanelUI.CloseIfOpen();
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
            string nName = npc != null ? npc.NpcName.ToUpperInvariant() : "MASTER BLACKSMITH";
            _titleText.text = $"{nName}  •  5-BAR BOOST FORGE";
        }

        // ถ้ายังไม่ได้เลือกเป้าหมาย ให้เลือกอาวุธที่สวมใส่อยู่เป็นค่าเริ่มต้นเพื่อความสะดวก
        if (_targetSlotIndex < 0)
        {
            AutoSelectInitialTarget();
        }

        SetFeedback("Select gear and fill 1–5 Boost Bars to raise your success rate!", UITheme.JadeAccent);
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
                GameplayInput.PushBlocker("BlacksmithPanelUI");
                _pushedBlocker = true;
            }
            _activeNpc?.NotifyConversationState(true, PlayerCombat.Local != null ? PlayerCombat.Local.transform : null);
            GameAudioManager.Play(GameSfxCue.UiOpen);
            Refresh();
        }
        else
        {
            _activeNpc?.NotifyConversationState(false, null);
            if (_pushedBlocker)
            {
                GameplayInput.PopBlocker("BlacksmithPanelUI");
                _pushedBlocker = false;
            }
            GameAudioManager.Play(GameSfxCue.UiClose);
        }
    }

    private void OnDisable()
    {
        if (_pushedBlocker)
        {
            GameplayInput.PopBlocker("BlacksmithPanelUI");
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
            GameplayInput.PopBlocker("BlacksmithPanelUI");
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
            {
                SetOpen(false);
            }
        }
    }

    // ------------------------------------------------------------------ Actions

    private void AutoSelectInitialTarget()
    {
        if (_inv == null) return;
        EquipmentSlotType[] order = { EquipmentSlotType.Sword, EquipmentSlotType.Armor, EquipmentSlotType.Shield, EquipmentSlotType.Pants };
        for (int i = 0; i < order.Length; i++)
        {
            var eq = _inv.GetEquippedRef(order[i]);
            if (eq != null && !eq.IsEmpty)
            {
                int idx = _inv.FindSlotIndexByInstanceId(eq.instanceId);
                if (idx >= 0)
                {
                    _targetSlotIndex = idx;
                    _fodderIndices.Clear();
                    return;
                }
            }
        }
    }

    public void SelectTargetSlot(int slotIndex)
    {
        if (_inv == null) return;
        var s = _inv.GetSlot(slotIndex);
        if (s == null || s.IsEmpty || s.item == null || !s.item.IsEquippable) return;
        _targetSlotIndex = slotIndex;
        _fodderIndices.Clear();
        SetFeedback($"Selected {s.item.displayName} +{s.enhancementLevel} as Forge Target.", UITheme.BrushedGoldBright);
        Refresh();
    }

    private void SelectEquippedAsTarget(EquipmentSlotType slotType)
    {
        if (_inv == null) return;
        var eq = _inv.GetEquippedRef(slotType);
        if (eq == null || eq.IsEmpty)
        {
            SetFeedback($"No item equipped in [{slotType}] slot.", new Color(1f, 0.55f, 0.35f));
            return;
        }
        int idx = _inv.FindSlotIndexByInstanceId(eq.instanceId);
        if (idx >= 0) SelectTargetSlot(idx);
    }

    private void ClearTarget()
    {
        _targetSlotIndex = -1;
        _fodderIndices.Clear();
        Refresh();
    }

    public void ToggleFodderSlot(int slotIndex)
    {
        if (_inv == null || _targetSlotIndex < 0) return;
        if (_fodderIndices.Contains(slotIndex))
        {
            _fodderIndices.Remove(slotIndex);
            Refresh();
            return;
        }

        if (_fodderIndices.Count >= EnhancementSystem.MaxFodderSlots)
        {
            SetFeedback($"All {EnhancementSystem.MaxFodderSlots} fodder slots are full.", UITheme.BrushedGoldBright);
            return;
        }

        if (slotIndex == _targetSlotIndex || _inv.IsSlotEquipped(slotIndex)) return;
        var target = _inv.GetSlot(_targetSlotIndex);
        var cand = _inv.GetSlot(slotIndex);
        if (target == null || target.IsEmpty || cand == null || cand.IsEmpty) return;

        if (!EnhancementSystem.IsEligibleFodder(target.item, target.instanceId, cand))
        {
            SetFeedback("This item cannot be used as fodder.", new Color(1f, 0.45f, 0.35f));
            return;
        }

        _fodderIndices.Add(slotIndex);
        Refresh();
    }

    private void RemoveFodderAt(int fodderListIdx)
    {
        if (fodderListIdx < 0 || fodderListIdx >= _fodderIndices.Count) return;
        _fodderIndices.RemoveAt(fodderListIdx);
        Refresh();
    }

    private void ClearFodder()
    {
        _fodderIndices.Clear();
        Refresh();
    }

    /// <summary>
    /// เลือกวัตถุดิบอัตโนมัติ (เฉพาะ Normal และ Rare ที่ไม่ได้สวมใส่อยู่ เรียงจากระดับต่ำและ +0 ก่อน)
    /// เพื่อเติมหลอดให้ใกล้/ครบ 5.0 ขีด โดยข้าม Epic/Legendary เสมอเพื่อกันเผลอย่อยของแรร์!
    /// </summary>
    public void AutoFillFiveBars()
    {
        if (_inv == null || _targetSlotIndex < 0)
        {
            SetFeedback("Select target equipment first.", new Color(1f, 0.55f, 0.35f));
            return;
        }
        var target = _inv.GetSlot(_targetSlotIndex);
        if (target == null || target.IsEmpty || target.item == null) return;
        if (target.enhancementLevel >= EnhancementSystem.MaxEnhancementLevel) return;

        _fodderIndices.Clear();

        var candidates = new List<int>();
        for (int i = 0; i < _inv.Slots.Count; i++)
        {
            if (i == _targetSlotIndex || _inv.IsSlotEquipped(i)) continue;
            var s = _inv.Slots[i];
            if (!EnhancementSystem.IsEligibleFodder(target.item, target.instanceId, s)) continue;
            // ป้องกันการเผลอย่อยของ Epic / Legendary โดยอัตโนมัติ (ผู้เล่นต้องกดเลือกเองถ้าจะใช้)
            if (s.item.tier >= ItemTier.Epic) continue;
            candidates.Add(i);
        }

        // เรียงจาก Tier ต่ำสุดและ +0 ก่อน เพื่อให้ประหยัดของมีค่า
        candidates.Sort((a, b) =>
        {
            var sa = _inv.Slots[a];
            var sb = _inv.Slots[b];
            int cmpEnh = sa.enhancementLevel.CompareTo(sb.enhancementLevel);
            if (cmpEnh != 0) return cmpEnh;
            return sa.item.tier.CompareTo(sb.item.tier);
        });

        float accBars = 0f;
        for (int i = 0; i < candidates.Count && _fodderIndices.Count < EnhancementSystem.MaxFodderSlots; i++)
        {
            if (accBars >= EnhancementSystem.MaxBoostBars - 0.001f) break;
            int idx = candidates[i];
            _fodderIndices.Add(idx);
            accBars += EnhancementSystem.GetFodderBarContribution(target.item, _inv.Slots[idx]);
        }

        if (_fodderIndices.Count == 0)
        {
            SetFeedback("No spare Normal/Rare gear in bag (Epic/Legendary must be added manually).", new Color(1f, 0.65f, 0.32f));
        }
        else
        {
            float clamped = Mathf.Min(EnhancementSystem.MaxBoostBars, accBars);
            SetFeedback($"Auto-filled {_fodderIndices.Count} fodder item(s) -> {clamped:0.00} / 5.00 Bars.", UITheme.JadeAccent);
        }
        Refresh();
    }

    private void OnEnhanceClicked()
    {
        if (_inv == null || _targetSlotIndex < 0) return;
        GameAudioManager.Play(GameSfxCue.ForgeAttempt);
        EnhanceResult res = _inv.TryEnhanceItem(_targetSlotIndex, _fodderIndices);
        _fodderIndices.Clear();

        if (!res.attempted)
        {
            GameAudioManager.Play(GameSfxCue.Warning);
            SetFeedback(res.message, new Color(1f, 0.45f, 0.35f));
        }
        else if (res.succeeded)
        {
            GameAudioManager.Play(GameSfxCue.ForgeSuccess);
            SetFeedback(res.message, UITheme.BrushedGoldBright);
        }
        else
        {
            GameAudioManager.Play(GameSfxCue.ForgeFail);
            SetFeedback(res.message, new Color(1f, 0.65f, 0.25f));
        }
        Refresh();
    }

    private void SetFeedback(string msg, Color col)
    {
        if (_feedbackText != null)
        {
            _feedbackText.text = msg;
            _feedbackText.color = col;
        }
    }

    // ------------------------------------------------------------------ Refresh UI

    private void SanitizeSelection()
    {
        if (_inv == null) return;
        if (_targetSlotIndex >= 0)
        {
            var t = _inv.GetSlot(_targetSlotIndex);
            if (t == null || t.IsEmpty || t.item == null || !t.item.IsEquippable)
            {
                _targetSlotIndex = -1;
                _fodderIndices.Clear();
            }
        }

        var target = _targetSlotIndex >= 0 ? _inv.GetSlot(_targetSlotIndex) : null;
        for (int i = _fodderIndices.Count - 1; i >= 0; i--)
        {
            int idx = _fodderIndices[i];
            if (target == null || idx == _targetSlotIndex || _inv.IsSlotEquipped(idx))
            {
                _fodderIndices.RemoveAt(i);
                continue;
            }
            var fs = _inv.GetSlot(idx);
            if (!EnhancementSystem.IsEligibleFodder(target.item, target.instanceId, fs))
            {
                _fodderIndices.RemoveAt(i);
            }
        }
    }

    public void Refresh()
    {
        if (!_open || _inv == null) return;
        SanitizeSelection();

        if (_headerStatsText != null)
        {
            _headerStatsText.text = $"Gold: {_inv.Gold:N0} G   |   Lv.{_inv.Level}   |   Bag: {_inv.OccupiedBagSlotCount}/{_inv.Capacity}";
        }

        // 1. ปุ่มลัด Equipped 4 ช่อง
        EquipmentSlotType[] eqTypes = { EquipmentSlotType.Sword, EquipmentSlotType.Shield, EquipmentSlotType.Armor, EquipmentSlotType.Pants };
        string[] eqShort = { "WEAPON", "SHIELD", "ARMOR", "PANTS" };
        for (int i = 0; i < 4; i++)
        {
            var eq = _inv.GetEquippedRef(eqTypes[i]);
            bool hasItem = eq != null && !eq.IsEmpty;
            int eqSlotIdx = hasItem ? _inv.FindSlotIndexByInstanceId(eq.instanceId) : -1;
            bool isSelectedTarget = hasItem && eqSlotIdx == _targetSlotIndex;

            if (_eqQuickBgs[i] != null)
                _eqQuickBgs[i].color = isSelectedTarget ? UITheme.BrushedGoldDark : UITheme.ObsidianSlot;
            if (_eqQuickTexts[i] != null)
            {
                if (hasItem)
                {
                    var item = eq.ResolveItem();
                    string enh = eq.enhancementLevel > 0 ? $" +{eq.enhancementLevel}" : "";
                    _eqQuickTexts[i].text = $"{eqShort[i]}: {(item != null ? ShortName(item.displayName, 14) : "")}{enh}";
                    _eqQuickTexts[i].color = item != null ? ItemData.GetTierColor(item.tier) : UITheme.TextPrimary;
                }
                else
                {
                    _eqQuickTexts[i].text = $"{eqShort[i]}: (Empty)";
                    _eqQuickTexts[i].color = UITheme.TextMuted;
                }
            }
        }

        // 2. ข้อมูลอุปกรณ์เป้าหมาย + หลอด Boost 5 ขีด
        var target = _targetSlotIndex >= 0 ? _inv.GetSlot(_targetSlotIndex) : null;
        bool hasTarget = target != null && !target.IsEmpty && target.item != null;
        bool isMax = hasTarget && target.enhancementLevel >= EnhancementSystem.MaxEnhancementLevel;

        if (!hasTarget)
        {
            _targetBorder.color = UITheme.BrushedGoldDark;
            _targetIcon.sprite = HudIcons.GetSprite("empty");
            _targetTitleText.text = "No Target Selected";
            _targetTitleText.color = UITheme.TextMuted;
            _targetSubtitleText.text = "Pick Equipped Gear above or [Target] in Bag";
            _statCompareText.text = "Select equipment to preview exact stat upgrades.";
            _clearTargetBtn.interactable = false;

            UpdateFiveBarVisuals(0f);
            _boostBarsLabel.text = "BOOST GAUGE:  0.00 / 5.00 BARS";
            _successRateLabel.text = "SUCCESS CHANCE:  —";
            _successRateLabel.color = UITheme.TextMuted;
            _pityInfoLabel.text = "Select a target equipment item first.";
            _goldCostText.text = "Forge Cost:  —";
            _enhanceBtn.interactable = false;
            _enhanceBtnBg.color = new Color(0.20f, 0.22f, 0.28f);
            _enhanceBtnText.text = "SELECT TARGET EQUIPMENT";
        }
        else
        {
            ItemData item = target.item;
            int curLvl = target.enhancementLevel;
            Color tierCol = ItemData.GetTierColor(item.tier);
            _targetBorder.color = tierCol;
            _targetIcon.sprite = HudIcons.GetForItem(item);
            _targetTitleText.text = $"{item.displayName}  +{curLvl}";
            _targetTitleText.color = tierCol;
            _targetSubtitleText.text = $"[{ItemData.GetTierDisplayName(item.tier)}]  •  {(_inv.IsSlotEquipped(_targetSlotIndex) ? "Currently Equipped" : "In Bag")}";
            _clearTargetBtn.interactable = true;

            if (isMax)
            {
                _statCompareText.text = $"MAXIMUM ENHANCEMENT (+{EnhancementSystem.MaxEnhancementLevel}) REACHED!\n\nCurrent Stats:\n{item.GetFormattedStatsSummary(curLvl)}";
                UpdateFiveBarVisuals(EnhancementSystem.MaxBoostBars);
                _boostBarsLabel.text = "BOOST GAUGE:  MAX (+10)";
                _successRateLabel.text = "FULLY ENHANCED!";
                _successRateLabel.color = UITheme.BrushedGoldBright;
                _pityInfoLabel.text = "This equipment is already at maximum power.";
                _goldCostText.text = "Forge Cost:  MAX";
                _enhanceBtn.interactable = false;
                _enhanceBtnBg.color = new Color(0.22f, 0.30f, 0.24f);
                _enhanceBtnText.text = "MAXIMUM +10 REACHED";
            }
            else
            {
                var spec = EnhancementSystem.GetNextSpec(item, curLvl);
                _statCompareText.text = BuildStatDiffText(item, curLvl, curLvl + 1);

                var fodderSlots = new List<InventorySlot>(_fodderIndices.Count);
                for (int i = 0; i < _fodderIndices.Count; i++)
                {
                    var fs = _inv.GetSlot(_fodderIndices[i]);
                    if (fs != null && !fs.IsEmpty) fodderSlots.Add(fs);
                }

                float finalRate = EnhancementSystem.CalculateFiveBarSuccessRate(
                    item, curLvl, fodderSlots, target.enhanceFailStacks,
                    out float boostBars, out float baseScaled, out float pityBonus);

                UpdateFiveBarVisuals(boostBars);

                int finalPct = Mathf.RoundToInt(finalRate * 100f);
                int basePct = Mathf.RoundToInt(baseScaled * 100f);
                int pityPct = Mathf.RoundToInt(pityBonus * 100f);
                int maxPct = Mathf.RoundToInt(spec.successRate * 100f);
                int failPityGain = fodderSlots.Count > 0 ? EnhancementSystem.CalculatePityPointsGainOnFail(boostBars) : 0;

                _boostBarsLabel.text = $"BOOST:  {boostBars:0.00} / 5.00 BARS   (Max Rate: {maxPct}%)";
                _successRateLabel.text = fodderSlots.Count > 0
                    ? $"SUCCESS CHANCE:  {finalPct}%"
                    : "ADD 1–5 FODDER TO FILL GAUGE";
                _successRateLabel.color = fodderSlots.Count == 0
                    ? UITheme.TextMuted
                    : (finalPct >= 75 ? UITheme.JadeAccent : (finalPct >= 45 ? UITheme.BrushedGoldBright : ForgeAmber));

                _pityInfoLabel.text = fodderSlots.Count > 0
                    ? $"Base ({boostBars:0.00} Bars): {basePct}%  +  Pity Bonus: +{pityPct}%  |  On Fail: +{failPityGain}% Pity"
                    : $"Saved Pity on this item: +{pityPct}% / +60%  •  No downgrade on fail";

                bool enoughGold = _inv.Gold >= spec.goldCost;
                _goldCostText.text = $"Forge Cost:  {spec.goldCost:N0} Gold   (You have {_inv.Gold:N0} G)";
                _goldCostText.color = enoughGold ? UITheme.BrushedGoldBright : new Color(1f, 0.40f, 0.34f);

                bool canForge = enoughGold && fodderSlots.Count >= EnhancementSystem.MinFodderSlots;
                _enhanceBtn.interactable = canForge;
                _enhanceBtnBg.color = canForge ? ForgeButton : new Color(0.20f, 0.22f, 0.28f);
                _enhanceBtnText.text = !enoughGold
                    ? $"NEED {spec.goldCost:N0} GOLD"
                    : (fodderSlots.Count == 0
                        ? "ATTACH 1–5 FODDER ITEMS"
                        : $"ENHANCE  +{curLvl} -> +{curLvl + 1}   ({finalPct}%)");
            }
        }

        // 3. อัปเดตช่องวัตถุดิบ 5 ช่อง
        for (int f = 0; f < EnhancementSystem.MaxFodderSlots; f++)
        {
            if (f < _fodderIndices.Count)
            {
                var fs = _inv.GetSlot(_fodderIndices[f]);
                if (fs != null && !fs.IsEmpty && fs.item != null && hasTarget)
                {
                    float contrib = EnhancementSystem.GetFodderBarContribution(target.item, fs);
                    Color c = ItemData.GetTierColor(fs.item.tier);
                    string enhTag = fs.enhancementLevel > 0 ? $" +{fs.enhancementLevel}" : "";
                    _fodderBorders[f].color = c;
                    _fodderTexts[f].text = $"[{f + 1}] {fs.item.displayName}{enhTag}   (+{contrib:0.00} Bars)   [x]";
                    _fodderTexts[f].color = c;
                    _fodderBtns[f].interactable = true;
                    continue;
                }
            }

            _fodderBorders[f].color = new Color(0.24f, 0.27f, 0.34f);
            _fodderTexts[f].text = $"[ Slot {f + 1} ]  Empty — click bag item on right";
            _fodderTexts[f].color = UITheme.TextMuted;
            _fodderBtns[f].interactable = false;
        }

        if (_autoFillBtn != null) _autoFillBtn.interactable = hasTarget && !isMax;
        if (_clearFodderBtn != null) _clearFodderBtn.interactable = _fodderIndices.Count > 0;

        // 4. สร้างรายการอุปกรณ์ในกระเป๋าฝั่งขวา
        RebuildBagRows(target, hasTarget && !isMax);
    }

    private void UpdateFiveBarVisuals(float boostBars)
    {
        float clamped = Mathf.Clamp(boostBars, 0f, EnhancementSystem.MaxBoostBars);
        Color barCol = clamped >= 4.99f
            ? UITheme.JadeAccent
            : (clamped >= 3.0f ? UITheme.BrushedGoldBright : ForgeAmber);

        for (int i = 0; i < 5; i++)
        {
            float segFill = Mathf.Clamp01(clamped - i);
            if (_barFills[i] != null)
            {
                _barFills[i].fillAmount = segFill;
                _barFills[i].color = barCol;
            }
        }
    }

    private void RebuildBagRows(InventorySlot target, bool canAttachFodder)
    {
        for (int i = 0; i < _bagRows.Count; i++)
        {
            if (_bagRows[i] != null) Destroy(_bagRows[i]);
        }
        _bagRows.Clear();

        int count = 0;
        for (int i = 0; i < _inv.Slots.Count; i++)
        {
            if (_inv.IsSlotEquipped(i)) continue;
            var s = _inv.Slots[i];
            if (s == null || s.IsEmpty || s.item == null || !s.item.IsEquippable) continue;

            count++;
            int capturedIdx = i;
            bool isTarget = i == _targetSlotIndex;
            bool isAttached = _fodderIndices.Contains(i);
            Color tierCol = ItemData.GetTierColor(s.item.tier);

            var rowBg = MakeImage(_bagListContent, $"BagGear_{i}", isAttached ? new Color(0.11f, 0.24f, 0.20f) : UITheme.ObsidianSlot);
            UITheme.ApplySlicedStyle(rowBg, isAttached ? new Color(0.11f, 0.24f, 0.20f) : UITheme.ObsidianSlot);
            var le = rowBg.gameObject.AddComponent<LayoutElement>();
            le.preferredHeight = 64f;
            le.minHeight = 64f;
            _bagRows.Add(rowBg.gameObject);

            // ไอคอนเล็ก
            var ib = MakeImage(rowBg.transform, "IconB", tierCol);
            Place(ib.rectTransform, 8f, 10f, 44f, 44f);
            var ii = MakeImage(ib.transform, "Icon", Color.white);
            ii.sprite = HudIcons.GetForItem(s.item);
            ii.preserveAspect = true;
            FillWithPadding(ii.rectTransform, 4f);

            string enhTag = s.enhancementLevel > 0 ? $" +{s.enhancementLevel}" : "";
            MakeLabel(rowBg.transform, "Name", $"{ShortName(s.item.displayName, 20)}{enhTag}", 13, FontStyle.Bold,
                TextAnchor.MiddleLeft, tierCol, 58f, 6f, 162f, 22f);

            string tierSub = $"[{ItemData.GetTierDisplayName(s.item.tier)}]";
            if (canAttachFodder && !isTarget)
            {
                float contrib = EnhancementSystem.GetFodderBarContribution(target.item, s);
                tierSub += $"  +{contrib:0.00} Bar";
            }
            MakeLabel(rowBg.transform, "Sub", tierSub, 12, FontStyle.Normal,
                TextAnchor.MiddleLeft, UITheme.TextSecondary, 58f, 32f, 162f, 22f);

            if (isTarget)
            {
                MakeLabel(rowBg.transform, "TargetTag", "TARGET", 12, FontStyle.Bold,
                    TextAnchor.MiddleCenter, UITheme.BrushedGoldBright, 224f, 16f, 114f, 32f);
            }
            else if (s.isLocked)
            {
                MakeActionButton(rowBg.transform, "SetTarget", "Target", 222f, 16f, 54f, 32f,
                    new Color(0.24f, 0.26f, 0.34f), true, () => SelectTargetSlot(capturedIdx));
                MakeLabel(rowBg.transform, "LockTag", "LOCKED", 11, FontStyle.Bold,
                    TextAnchor.MiddleCenter, UITheme.BrushedGoldBright, 280f, 16f, 58f, 32f);
            }
            else
            {
                MakeActionButton(rowBg.transform, "SetTarget", "Target", 222f, 16f, 54f, 32f,
                    new Color(0.24f, 0.26f, 0.34f), true, () => SelectTargetSlot(capturedIdx));

                string addLbl = isAttached ? "Added" : "+Bar";
                Color addCol = isAttached ? new Color(0.62f, 0.28f, 0.16f) : (canAttachFodder ? UITheme.JadeButton : new Color(0.20f, 0.22f, 0.28f));
                var addBtn = MakeActionButton(rowBg.transform, "ToggleFodder", addLbl, 280f, 16f, 58f, 32f,
                    addCol, canAttachFodder || isAttached, () => ToggleFodderSlot(capturedIdx));
                addBtn.interactable = canAttachFodder || isAttached;
            }
        }

        if (count == 0)
        {
            var emptyBg = MakeImage(_bagListContent, "NoSpareGear", UITheme.ObsidianSlot);
            var le = emptyBg.gameObject.AddComponent<LayoutElement>();
            le.preferredHeight = 76f;
            _bagRows.Add(emptyBg.gameObject);
            MakeLabel(emptyBg.transform, "Txt",
                "No spare equipment in your bag.\nHunt Camps/Bosses or buy gear from Merchant!",
                13, FontStyle.Italic, TextAnchor.MiddleCenter, UITheme.TextMuted, 10f, 8f, 326f, 60f);
        }
    }

    private static string BuildStatDiffText(ItemData item, int curLvl, int nextLvl)
    {
        var lines = new List<string>(5);
        int atk0 = item.GetEnhancedDamage(curLvl), atk1 = item.GetEnhancedDamage(nextLvl);
        if (atk0 > 0 || atk1 > 0) lines.Add(FormatLine("Attack (ATK)", atk0, atk1));

        int hp0 = item.GetEnhancedMaxHealth(curLvl), hp1 = item.GetEnhancedMaxHealth(nextLvl);
        if (hp0 > 0 || hp1 > 0) lines.Add(FormatLine("Max Health", hp0, hp1));

        int def0 = item.GetEnhancedDefense(curLvl), def1 = item.GetEnhancedDefense(nextLvl);
        if (def0 > 0 || def1 > 0) lines.Add(FormatLine("Defense", def0, def1));

        int sta0 = item.GetEnhancedMaxStamina(curLvl), sta1 = item.GetEnhancedMaxStamina(nextLvl);
        if (sta0 > 0 || sta1 > 0) lines.Add(FormatLine("Max Stamina", sta0, sta1));

        float spd0 = item.GetEnhancedMoveSpeed(curLvl), spd1 = item.GetEnhancedMoveSpeed(nextLvl);
        if (spd0 > 0.001f || spd1 > 0.001f)
        {
            float d = spd1 - spd0;
            lines.Add(d > 0.001f
                ? $"Move Speed :  +{spd0:0.00}  ->  +{spd1:0.00}  (+{d:0.00})"
                : $"Move Speed :  +{spd0:0.00}");
        }

        return lines.Count > 0 ? string.Join("\n", lines) : "No primary stat changes.";
    }

    private static string FormatLine(string label, int cur, int next)
    {
        int delta = next - cur;
        return delta > 0
            ? $"{label} :  +{cur}  ->  +{next}  (+{delta})"
            : $"{label} :  +{cur}";
    }

    private static string ShortName(string s, int maxLen)
    {
        if (string.IsNullOrEmpty(s) || s.Length <= maxLen) return s;
        return s.Substring(0, maxLen - 2) + "..";
    }

    // ------------------------------------------------------------------ UI Builder Helpers

    private Transform BuildScrollList(Transform parent, string name, float x, float y, float w, float h)
    {
        var bg = MakeImage(parent, name, UITheme.ObsidianDeep);
        UITheme.ApplySlicedStyle(bg, UITheme.ObsidianDeep);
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
        FillWithPadding(vpRt, 5f);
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
        vlg.padding = new RectOffset(3, 3, 3, 6);
        vlg.childControlWidth = true;
        vlg.childControlHeight = false;
        vlg.childForceExpandWidth = true;
        vlg.childForceExpandHeight = false;

        var fitter = content.GetComponent<ContentSizeFitter>();
        fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

        scroll.content = crt;
        return content.transform;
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
        MakeLabel(bg.transform, "Label", text, 12, FontStyle.Bold, TextAnchor.MiddleCenter,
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
