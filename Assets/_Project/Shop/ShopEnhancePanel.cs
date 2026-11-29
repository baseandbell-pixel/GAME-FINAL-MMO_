using System.Collections.Generic;
using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// หน้าต่างตีบวกอุปกรณ์ภายในร้านค้าประจำเมือง ออกแบบตามระบบ FC Online:
/// - ฝั่งซ้าย: การ์ดอุปกรณ์เป้าหมาย, หลอด Boost อัปเกรด 5 ขีด (1-5), ช่องใส่วัตถุดิบ 1-5 ชิ้น
/// - ฝั่งขวา: ตารางอุปกรณ์ในกระเป๋าพร้อมขีด Boost รายชิ้น, ค่าพลัง (PWR), ป้ายระดับ +, และช่องติ๊กเลือก (0/5)
/// </summary>
public class ShopEnhancePanel : MonoBehaviour
{
    [Header("Shop Panel References (ปล่อยว่างไว้ได้ โค้ดจะหาตามชื่ออัตโนมัติ)")]
    [SerializeField] private Transform shopHeader;
    [SerializeField] private GameObject panelBuy;
    [SerializeField] private GameObject panelSell;

    private static readonly Color ColBgDark = new Color32(14, 16, 20, 242);
    private static readonly Color ColCard = new Color32(28, 32, 40, 255);
    private static readonly Color ColSlot = new Color32(20, 23, 30, 255);
    private static readonly Color ColRowAlt = new Color32(24, 28, 36, 255);
    private static readonly Color ColOutline = new Color32(48, 54, 68, 255);
    private static readonly Color ColGold = new Color32(200, 162, 72, 255);
    private static readonly Color ColGoldBright = new Color32(242, 208, 107, 255);
    private static readonly Color ColBoostGreen = new Color32(56, 208, 128, 255);
    private static readonly Color ColBoostFull = new Color32(82, 235, 152, 255);
    private static readonly Color ColTabIdle = new Color32(36, 43, 58, 255);
    private static readonly Color ColTextMuted = new Color32(148, 156, 172, 255);
    private static readonly Color ColError = new Color32(245, 105, 92, 255);
    private static readonly Color ColOrange = new Color32(245, 162, 68, 255);

    // สีป้ายระดับ + สไตล์ FC Online (เทา / ทองแดง / เงิน / ทอง)
    private static readonly Color ColBadgeBase = new Color32(66, 72, 86, 255);
    private static readonly Color ColBadgeBronze = new Color32(168, 107, 62, 255);
    private static readonly Color ColBadgeSilver = new Color32(198, 208, 224, 255);
    private static readonly Color ColBadgeGold = new Color32(235, 186, 48, 255);

    private bool _built;
    private bool _isEnhanceMode;
    private TMP_FontAsset _fontAsset;
    private InventoryManager _subscribedInv;

    // ปุ่มสลับแท็บบน Shop_Header
    private Image _tabShopBg;
    private TMP_Text _tabShopText;
    private Image _tabEnhanceBg;
    private TMP_Text _tabEnhanceText;

    private GameObject _enhanceRoot;

    // ฝั่งซ้าย: แถบอุปกรณ์ที่สวมใส่ 4 ช่อง + การ์ดเป้าหมาย
    private readonly Button[] _eqBtns = new Button[4];
    private readonly TMP_Text[] _eqBtnTexts = new TMP_Text[4];
    private Image _targetBorder;
    private Image _targetIcon;
    private Image _targetLvlBadgeBg;
    private TMP_Text _targetLvlBadgeTxt;
    private TMP_Text _targetTitleText;
    private TMP_Text _targetPowerText;
    private TMP_Text _targetStatsText;
    private Button _changeTargetBtn;

    // ฝั่งซ้าย: หลอด Boost อัปเกรด 5 ขีด (1 | 2 | 3 | 4 | 5)
    private readonly Image[] _gaugeSegmentFills = new Image[5];
    private TMP_Text _boostLabelText;
    private TMP_Text _oddsText;
    private TMP_Text _goldCostText;

    // ฝั่งซ้าย: ช่องใส่วัตถุดิบ 5 ช่อง
    private TMP_Text _fodderHintText;
    private readonly Button[] _fodderBtns = new Button[5];
    private readonly Image[] _fodderBorders = new Image[5];
    private readonly Image[] _fodderIcons = new Image[5];
    private readonly TMP_Text[] _fodderTexts = new TMP_Text[5];

    // ปุ่มและกล่องแจ้งผล
    private Button _autoPickBtn;
    private Button _enhanceBtn;
    private Image _enhanceBtnBg;
    private TMP_Text _enhanceBtnText;
    private TMP_Text _feedbackText;

    // ฝั่งขวา: ตารางรายการวัตถุดิบสไตล์ FC Online
    private TMP_Text _rightCounterText;
    private RectTransform _bagListContent;
    private readonly List<GameObject> _bagRowPool = new List<GameObject>();

    private int _targetSlot = -1;
    private readonly List<int> _fodderSlots = new List<int>(EnhancementSystem.MaxFodderSlots);

    private void Awake()
    {
        EnsureBuilt();
    }

    private void OnEnable()
    {
        EnsureBuilt();
        SubscribeInventory();
        _targetSlot = -1;
        _fodderSlots.Clear();
        SetEnhanceMode(false);
    }

    private void OnDisable()
    {
        UnsubscribeInventory();
        if (panelBuy != null) panelBuy.SetActive(true);
        if (panelSell != null) panelSell.SetActive(true);
        if (_enhanceRoot != null) _enhanceRoot.SetActive(false);
    }

    private void Update()
    {
        if (_subscribedInv != InventoryManager.Local)
        {
            SubscribeInventory();
            if (_isEnhanceMode) Refresh();
        }
    }

    private void SubscribeInventory()
    {
        if (_subscribedInv == InventoryManager.Local) return;
        UnsubscribeInventory();
        _subscribedInv = InventoryManager.Local;
        if (_subscribedInv != null)
            _subscribedInv.Changed += HandleInventoryChanged;
    }

    private void UnsubscribeInventory()
    {
        if (_subscribedInv != null)
        {
            _subscribedInv.Changed -= HandleInventoryChanged;
            _subscribedInv = null;
        }
    }

    private void HandleInventoryChanged()
    {
        if (_isEnhanceMode && gameObject.activeInHierarchy)
            Refresh();
    }

    // ------------------------------------------------------------------ สลับโหมด ซื้อ-ขาย / ตีบวก

    public void SetEnhanceMode(bool enhanceMode)
    {
        _isEnhanceMode = enhanceMode;

        if (panelBuy != null) panelBuy.SetActive(!enhanceMode);
        if (panelSell != null) panelSell.SetActive(!enhanceMode);
        if (_enhanceRoot != null) _enhanceRoot.SetActive(enhanceMode);

        if (_tabShopBg != null) _tabShopBg.color = !enhanceMode ? ColGold : ColTabIdle;
        if (_tabShopText != null) _tabShopText.color = !enhanceMode ? Color.black : Color.white;
        if (_tabEnhanceBg != null) _tabEnhanceBg.color = enhanceMode ? ColGold : ColTabIdle;
        if (_tabEnhanceText != null) _tabEnhanceText.color = enhanceMode ? Color.black : Color.white;

        if (enhanceMode)
        {
            SetFeedback("เลือกอุปกรณ์เป้าหมายก่อน แล้วติ๊กเลือกวัตถุดิบฝั่งขวาได้ 1 ถึง 5 ชิ้น", ColTextMuted);
            Refresh();
        }
    }

    // ------------------------------------------------------------------ สร้างโครงสร้าง UI

    private void EnsureBuilt()
    {
        if (_built) return;
        _built = true;

        if (shopHeader == null) shopHeader = transform.Find("Shop_Header");
        if (panelBuy == null)
        {
            var t = transform.Find("Panel_Buy");
            if (t != null) panelBuy = t.gameObject;
        }
        if (panelSell == null)
        {
            var t = transform.Find("Panel_Sell");
            if (t != null) panelSell = t.gameObject;
        }

        var sampleTmp = GetComponentInChildren<TMP_Text>(true);
        if (sampleTmp != null) _fontAsset = sampleTmp.font;

        BuildHeaderTabs();
        BuildEnhanceWorkspace();
    }

    private void BuildHeaderTabs()
    {
        if (shopHeader == null) return;

        CreateHeaderTabButton(shopHeader, "Tab_ShopTrade", "ซื้อ - ขาย", -76f, () => SetEnhanceMode(false),
            out _tabShopBg, out _tabShopText);
        CreateHeaderTabButton(shopHeader, "Tab_ShopEnhance", "ตีบวก (+Gear)", 76f, () => SetEnhanceMode(true),
            out _tabEnhanceBg, out _tabEnhanceText);
    }

    private void CreateHeaderTabButton(Transform parent, string name, string label, float centerX,
        UnityEngine.Events.UnityAction onClick, out Image bgOut, out TMP_Text textOut)
    {
        var img = MakeImage(parent, name, ColTabIdle);
        var rt = img.rectTransform;
        rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
        rt.anchoredPosition = new Vector2(centerX, 0f);
        rt.sizeDelta = new Vector2(142f, 32f);
        AddOutline(img.gameObject, ColGold);

        var btn = img.gameObject.AddComponent<Button>();
        btn.targetGraphic = img;
        btn.onClick.AddListener(onClick);

        textOut = MakeTmp(img.transform, "Text", label, 14f, FontStyles.Bold, TextAlignmentOptions.Center, Color.white);
        StretchFull(textOut.rectTransform, 4f);
        bgOut = img;
    }

    private void BuildEnhanceWorkspace()
    {
        var rootGo = new GameObject("Panel_Enhance", typeof(RectTransform));
        rootGo.transform.SetParent(transform, false);
        _enhanceRoot = rootGo;

        var rootRt = (RectTransform)rootGo.transform;
        rootRt.anchorMin = rootRt.anchorMax = rootRt.pivot = new Vector2(0f, 0f);
        rootRt.anchoredPosition = new Vector2(16f, 42f);
        rootRt.sizeDelta = new Vector2(888f, 456f);

        BuildLeftColumn(rootRt);
        BuildRightTableColumn(rootRt);

        _enhanceRoot.SetActive(false);
    }

    private void BuildLeftColumn(Transform parent)
    {
        var leftPanel = MakeImage(parent, "Enhance_LeftPanel", ColBgDark);
        PlaceTopLeft(leftPanel.rectTransform, 0f, 0f, 446f, 456f);
        AddOutline(leftPanel.gameObject, ColOutline);

        // แถบเลือกของที่สวมใส่อยู่ 4 ช่องอย่างรวดเร็ว
        var quickLabel = MakeTmp(leftPanel.transform, "QuickLbl", "อุปกรณ์ที่สวมใส่อยู่ (คลิกเพื่อเลือกตีบวก)", 11.5f,
            FontStyles.Bold, TextAlignmentOptions.Left, ColGoldBright);
        PlaceTopLeft(quickLabel.rectTransform, 10f, 6f, 426f, 18f);

        EquipmentSlotType[] eqOrder = { EquipmentSlotType.Sword, EquipmentSlotType.Shield, EquipmentSlotType.Armor, EquipmentSlotType.Pants };
        string[] eqNames = { "อาวุธ", "โล่", "เกราะ", "กางเกง" };
        for (int i = 0; i < 4; i++)
        {
            EquipmentSlotType captured = eqOrder[i];
            float bx = 10f + i * 107.5f;
            _eqBtns[i] = MakeButton(leftPanel.transform, "Btn_Eq_" + captured, eqNames[i], bx, 26f, 102f, 36f,
                ColCard, ColOutline, 11f, () => SelectEquippedTarget(captured), out _, out _eqBtnTexts[i]);
        }

        // กล่องการ์ดอุปกรณ์เป้าหมาย (สไตล์การ์ดซ้ายบนของ FC Online)
        _targetBorder = MakeImage(leftPanel.transform, "TargetCardBorder", ColGold);
        PlaceTopLeft(_targetBorder.rectTransform, 10f, 68f, 426f, 96f);
        var targetBg = MakeImage(_targetBorder.transform, "TargetBg", ColSlot);
        StretchFull(targetBg.rectTransform, 2f);

        var iconFrame = MakeImage(targetBg.transform, "IconFrame", ColCard);
        PlaceTopLeft(iconFrame.rectTransform, 10f, 12f, 68f, 68f);
        AddOutline(iconFrame.gameObject, ColOutline);

        _targetIcon = MakeImage(iconFrame.transform, "Icon", Color.white);
        _targetIcon.preserveAspect = true;
        _targetIcon.raycastTarget = false;
        StretchFull(_targetIcon.rectTransform, 8f);
        _targetIcon.gameObject.SetActive(false);

        // ป้ายระดับ + มุมล่างขวาของการ์ดไอคอน
        _targetLvlBadgeBg = MakeImage(iconFrame.transform, "LvlBadge", ColBadgeBase);
        PlaceTopLeft(_targetLvlBadgeBg.rectTransform, 36f, 48f, 30f, 18f);
        _targetLvlBadgeTxt = MakeTmp(_targetLvlBadgeBg.transform, "Txt", "+0", 11f, FontStyles.Bold,
            TextAlignmentOptions.Center, Color.white);
        StretchFull(_targetLvlBadgeTxt.rectTransform, 1f);
        _targetLvlBadgeBg.gameObject.SetActive(false);

        _targetTitleText = MakeTmp(targetBg.transform, "TargetTitle", "ยังไม่ได้เลือกอุปกรณ์เป้าหมาย", 14f,
            FontStyles.Bold, TextAlignmentOptions.Left, Color.white);
        PlaceTopLeft(_targetTitleText.rectTransform, 86f, 8f, 240f, 22f);

        _targetPowerText = MakeTmp(targetBg.transform, "TargetPower", "พลัง (PWR): --", 12f,
            FontStyles.Bold, TextAlignmentOptions.Left, ColGoldBright);
        PlaceTopLeft(_targetPowerText.rectTransform, 86f, 30f, 240f, 18f);

        _targetStatsText = MakeTmp(targetBg.transform, "TargetStats",
            "คลิกอุปกรณ์ด้านบน หรือเลือกจากรายการฝั่งขวา", 11.5f, FontStyles.Normal,
            TextAlignmentOptions.TopLeft, ColTextMuted);
        PlaceTopLeft(_targetStatsText.rectTransform, 86f, 50f, 326f, 38f);

        _changeTargetBtn = MakeButton(targetBg.transform, "Btn_ChangeTarget", "เปลี่ยนอุปกรณ์", 328f, 8f, 86f, 24f,
            ColTabIdle, ColOutline, 11f, () =>
            {
                _targetSlot = -1;
                _fodderSlots.Clear();
                SetFeedback("เลือกอุปกรณ์เป้าหมายชิ้นใหม่ได้เลย", ColTextMuted);
                Refresh();
            }, out _, out _);

        // กล่องหลอด Boost อัปเกรด 5 ขีด (1 | 2 | 3 | 4 | 5) + % สำเร็จ + Gold
        var boostBox = MakeImage(leftPanel.transform, "BoostGaugeBox", ColSlot);
        PlaceTopLeft(boostBox.rectTransform, 10f, 170f, 426f, 94f);
        AddOutline(boostBox.gameObject, ColOutline);

        _boostLabelText = MakeTmp(boostBox.transform, "BoostLbl", "Boost อัปเกรด  (0.0 / 5.0 ขีด)", 12.5f,
            FontStyles.Bold, TextAlignmentOptions.Left, Color.white);
        PlaceTopLeft(_boostLabelText.rectTransform, 10f, 6f, 220f, 20f);

        _oddsText = MakeTmp(boostBox.transform, "OddsTxt", "โอกาสสำเร็จ: --", 13f,
            FontStyles.Bold, TextAlignmentOptions.Right, ColBoostGreen);
        PlaceTopLeft(_oddsText.rectTransform, 226f, 6f, 190f, 20f);

        // สร้างหลอด 5 ช่องเรียงกัน (1, 2, 3, 4, 5)
        float segW = 78f;
        float segGap = 4f;
        for (int i = 0; i < 5; i++)
        {
            float sx = 10f + i * (segW + segGap);
            var segBg = MakeImage(boostBox.transform, "BoostSegBg_" + (i + 1), new Color32(34, 39, 48, 255));
            PlaceTopLeft(segBg.rectTransform, sx, 30f, segW, 28f);
            AddOutline(segBg.gameObject, ColOutline);

            var fill = MakeImage(segBg.transform, "Fill", ColBoostGreen);
            fill.sprite = UITheme.GetFillSprite();
            fill.type = Image.Type.Filled;
            fill.fillMethod = Image.FillMethod.Horizontal;
            fill.fillOrigin = (int)Image.OriginHorizontal.Left;
            fill.fillAmount = 0f;
            fill.raycastTarget = false;
            StretchFull(fill.rectTransform, 1.5f);
            _gaugeSegmentFills[i] = fill;

            var numTxt = MakeTmp(segBg.transform, "Num", (i + 1).ToString(), 13f, FontStyles.Bold,
                TextAlignmentOptions.Left, new Color(1f, 1f, 1f, 0.75f));
            PlaceTopLeft(numTxt.rectTransform, 6f, 4f, 24f, 20f);
        }

        _goldCostText = MakeTmp(boostBox.transform, "GoldCost", "ค่าใช้จ่าย: --", 12f,
            FontStyles.Bold, TextAlignmentOptions.Left, ColGoldBright);
        PlaceTopLeft(_goldCostText.rectTransform, 10f, 66f, 406f, 20f);

        // กล่องวัตถุดิบที่เลือก (1 ถึง 5 ชิ้น)
        var fodderBox = MakeImage(leftPanel.transform, "FodderSlotsBox", ColSlot);
        PlaceTopLeft(fodderBox.rectTransform, 10f, 270f, 426f, 96f);
        AddOutline(fodderBox.gameObject, ColOutline);

        _fodderHintText = MakeTmp(fodderBox.transform, "FodderHint",
            "วัตถุดิบที่เลือก (0/5) • เลือกได้ตั้งแต่ 1 ถึง 5 ชิ้น (คลิกเพื่อเอาออก)", 11f,
            FontStyles.Bold, TextAlignmentOptions.Left, ColTextMuted);
        PlaceTopLeft(_fodderHintText.rectTransform, 8f, 5f, 410f, 18f);

        float cardW = 78f;
        float cardGap = 5f;
        for (int i = 0; i < 5; i++)
        {
            int capturedIdx = i;
            float fx = 8f + i * (cardW + cardGap);

            var fBorder = MakeImage(fodderBox.transform, "FodderSlot_" + i, ColOutline);
            PlaceTopLeft(fBorder.rectTransform, fx, 25f, cardW, 64f);
            var fBg = MakeImage(fBorder.transform, "Bg", ColCard);
            StretchFull(fBg.rectTransform, 1.5f);

            var fBtn = fBg.gameObject.AddComponent<Button>();
            fBtn.targetGraphic = fBg;
            fBtn.onClick.AddListener(() =>
            {
                if (capturedIdx < _fodderSlots.Count)
                {
                    _fodderSlots.RemoveAt(capturedIdx);
                    Refresh();
                }
            });

            var fIcon = MakeImage(fBg.transform, "Icon", Color.white);
            fIcon.preserveAspect = true;
            fIcon.raycastTarget = false;
            PlaceTopLeft(fIcon.rectTransform, 22f, 5f, 30f, 30f);
            fIcon.gameObject.SetActive(false);

            var fTxt = MakeTmp(fBg.transform, "Txt", $"#{i + 1}\nว่าง", 10f, FontStyles.Bold,
                TextAlignmentOptions.Center, ColTextMuted);
            PlaceTopLeft(fTxt.rectTransform, 2f, 35f, cardW - 7f, 24f);

            _fodderBorders[i] = fBorder;
            _fodderBtns[i] = fBtn;
            _fodderIcons[i] = fIcon;
            _fodderTexts[i] = fTxt;
        }

        // ปุ่มเลือกอัตโนมัติ (เต็ม 5 ขีด) + ปุ่มตีบวก
        _autoPickBtn = MakeButton(leftPanel.transform, "Btn_AutoPick", "เลือกอัตโนมัติ (5 ขีด)", 10f, 372f, 166f, 36f,
            ColTabIdle, ColGold, 12f, AutoPickToFillBoost, out _, out _);

        _enhanceBtn = MakeButton(leftPanel.transform, "Btn_ExecuteEnhance", "ตีบวกอุปกรณ์", 184f, 372f, 252f, 36f,
            ColBoostGreen, ColGold, 14f, ExecuteEnhance, out _enhanceBtnBg, out _enhanceBtnText);

        // กล่องแจ้งเตือนผลลัพธ์ด้านล่างสุด
        var fbBox = MakeImage(leftPanel.transform, "FeedbackBox", ColSlot);
        PlaceTopLeft(fbBox.rectTransform, 10f, 414f, 426f, 34f);
        _feedbackText = MakeTmp(fbBox.transform, "FeedbackText", "", 11.5f, FontStyles.Bold,
            TextAlignmentOptions.Left, ColTextMuted);
        PlaceTopLeft(_feedbackText.rectTransform, 8f, 3f, 410f, 28f);
    }

    private void BuildRightTableColumn(Transform parent)
    {
        var rightPanel = MakeImage(parent, "Enhance_RightPanel", ColBgDark);
        PlaceTopLeft(rightPanel.rectTransform, 456f, 0f, 432f, 456f);
        AddOutline(rightPanel.gameObject, ColOutline);

        var noteTxt = MakeTmp(rightPanel.transform, "NoteTxt",
            "โอกาสสำเร็จจะเพิ่มขึ้นเมื่อใช้อุปกรณ์ Tier หรือ + สูง", 11.5f, FontStyles.Normal,
            TextAlignmentOptions.Left, ColTextMuted);
        PlaceTopLeft(noteTxt.rectTransform, 10f, 8f, 340f, 22f);

        _rightCounterText = MakeTmp(rightPanel.transform, "CounterTxt", "0/5", 18f, FontStyles.Bold,
            TextAlignmentOptions.Right, Color.white);
        PlaceTopLeft(_rightCounterText.rectTransform, 354f, 4f, 68f, 26f);

        // หัวตารางสไตล์ FC Online: Boost | ชื่ออุปกรณ์ | พลัง | ระดับ | เลือก
        var headerBg = MakeImage(rightPanel.transform, "TableHeader", ColCard);
        PlaceTopLeft(headerBg.rectTransform, 8f, 34f, 416f, 24f);
        AddOutline(headerBg.gameObject, ColOutline);

        PlaceHeaderCol(headerBg.transform, "Boost", 6f, 56f, TextAlignmentOptions.Center);
        PlaceHeaderCol(headerBg.transform, "ชื่ออุปกรณ์", 68f, 198f, TextAlignmentOptions.Left);
        PlaceHeaderCol(headerBg.transform, "พลัง", 270f, 44f, TextAlignmentOptions.Center);
        PlaceHeaderCol(headerBg.transform, "ระดับ", 318f, 42f, TextAlignmentOptions.Center);
        PlaceHeaderCol(headerBg.transform, "เลือก", 364f, 46f, TextAlignmentOptions.Center);

        // พื้นที่รายการ ScrollRect ล็อกขนาดตายตัว
        var scrollGo = new GameObject("EnhanceBagScroll", typeof(RectTransform), typeof(CanvasRenderer),
            typeof(Image), typeof(RectMask2D), typeof(ScrollRect));
        scrollGo.transform.SetParent(rightPanel.transform, false);

        var scrollRt = (RectTransform)scrollGo.transform;
        PlaceTopLeft(scrollRt, 8f, 60f, 416f, 388f);

        var scrollImg = scrollGo.GetComponent<Image>();
        scrollImg.color = new Color(0f, 0f, 0f, 0f);
        scrollImg.raycastTarget = true;

        var contentGo = new GameObject("Content", typeof(RectTransform), typeof(VerticalLayoutGroup), typeof(ContentSizeFitter));
        contentGo.transform.SetParent(scrollRt, false);

        var contentRt = (RectTransform)contentGo.transform;
        contentRt.anchorMin = new Vector2(0f, 1f);
        contentRt.anchorMax = new Vector2(0f, 1f);
        contentRt.pivot = new Vector2(0f, 1f);
        contentRt.anchoredPosition = Vector2.zero;
        contentRt.sizeDelta = new Vector2(416f, 0f);

        var vlg = contentGo.GetComponent<VerticalLayoutGroup>();
        vlg.padding = new RectOffset(2, 2, 4, 8);
        vlg.spacing = 4f;
        vlg.childAlignment = TextAnchor.UpperLeft;
        vlg.childControlWidth = true;
        vlg.childControlHeight = false;
        vlg.childForceExpandWidth = true;
        vlg.childForceExpandHeight = false;

        var csf = contentGo.GetComponent<ContentSizeFitter>();
        csf.horizontalFit = ContentSizeFitter.FitMode.Unconstrained;
        csf.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

        var scroll = scrollGo.GetComponent<ScrollRect>();
        scroll.viewport = scrollRt;
        scroll.content = contentRt;
        scroll.horizontal = false;
        scroll.vertical = true;
        scroll.movementType = ScrollRect.MovementType.Clamped;
        scroll.scrollSensitivity = 35f;

        _bagListContent = contentRt;
    }

    private void PlaceHeaderCol(Transform parent, string text, float x, float w, TextAlignmentOptions align)
    {
        var t = MakeTmp(parent, "Col_" + text, text, 11.5f, FontStyles.Bold, align, ColTextMuted);
        PlaceTopLeft(t.rectTransform, x, 2f, w, 20f);
    }

    // ------------------------------------------------------------------ ลอจิกการเลือกและการตีบวก

    private void SelectEquippedTarget(EquipmentSlotType slotType)
    {
        var inv = InventoryManager.Local;
        if (inv == null) return;

        var eqRef = inv.GetEquippedRef(slotType);
        if (eqRef == null || eqRef.IsEmpty)
        {
            SetFeedback($"ยังไม่ได้สวมใส่ {slotType} — เลือกอุปกรณ์จากตารางฝั่งขวาได้", ColOrange);
            return;
        }

        int slotIdx = inv.FindSlotIndexByInstanceId(eqRef.instanceId);
        if (slotIdx < 0) return;

        _targetSlot = slotIdx;
        _fodderSlots.Clear();
        var item = eqRef.ResolveItem();
        SetFeedback($"เลือก {item?.displayName ?? slotType.ToString()} เป็นเป้าหมายแล้ว ติ๊กเลือกวัตถุดิบฝั่งขวาได้เลย", ColBoostGreen);
        Refresh();
    }

    private void OnBagRowClicked(int realSlotIndex)
    {
        var inv = InventoryManager.Local;
        if (inv == null) return;

        var clicked = inv.GetSlot(realSlotIndex);
        if (clicked == null || clicked.IsEmpty || clicked.item == null || !clicked.item.IsEquippable) return;

        // ถ้ายังไม่ได้เลือกเป้าหมาย -> ตั้งชิ้นนี้เป็นเป้าหมาย
        if (_targetSlot < 0)
        {
            _targetSlot = realSlotIndex;
            _fodderSlots.Clear();
            SetFeedback($"ตั้ง {clicked.item.displayName} เป็นเป้าหมายแล้ว ติ๊กวัตถุดิบฝั่งขวาได้ 1-5 ชิ้น", ColBoostGreen);
            Refresh();
            return;
        }

        // ถ้าคลิกชิ้นที่เป็นเป้าหมายอยู่แล้ว -> ไม่ให้เอาตัวเองมาเป็นวัตถุดิบ
        if (realSlotIndex == _targetSlot)
        {
            SetFeedback("ชิ้นนี้คืออุปกรณ์เป้าหมาย (กด 'เปลี่ยนอุปกรณ์' หากต้องการสลับชิ้น)", ColGoldBright);
            return;
        }

        // สลับติ๊กเลือก/ยกเลิกวัตถุดิบ
        if (_fodderSlots.Contains(realSlotIndex))
        {
            _fodderSlots.Remove(realSlotIndex);
            Refresh();
            return;
        }

        var targetSlot = inv.GetSlot(_targetSlot);
        if (targetSlot == null || targetSlot.IsEmpty || targetSlot.item == null) return;
        if (targetSlot.enhancementLevel >= EnhancementSystem.MaxEnhancementLevel)
        {
            SetFeedback("อุปกรณ์เป้าหมายตีบวกถึงระดับสูงสุด +10 แล้ว", ColGoldBright);
            return;
        }

        if (_fodderSlots.Count >= EnhancementSystem.MaxFodderSlots)
        {
            SetFeedback($"เลือกวัตถุดิบครบสูงสุด {EnhancementSystem.MaxFodderSlots} ชิ้นแล้ว", ColOrange);
            return;
        }

        if (!EnhancementSystem.IsEligibleFodder(targetSlot.item, targetSlot.instanceId, clicked))
        {
            SetFeedback("อุปกรณ์ชิ้นนี้ไม่สามารถใช้เป็นวัตถุดิบได้", ColError);
            return;
        }

        _fodderSlots.Add(realSlotIndex);
        Refresh();
    }

    /// <summary>
    /// เลือกวัตถุดิบอัตโนมัติ (เริ่มจากของระดับต่ำก่อน) จนกว่าหลอด Boost จะเต็ม 5.0 ขีด หรือครบ 5 ชิ้น
    /// </summary>
    private void AutoPickToFillBoost()
    {
        var inv = InventoryManager.Local;
        if (inv == null) return;

        var targetSlot = inv.GetSlot(_targetSlot);
        if (targetSlot == null || targetSlot.IsEmpty || targetSlot.item == null || !targetSlot.item.IsEquippable)
        {
            SetFeedback("กรุณาเลือกอุปกรณ์เป้าหมายก่อน", ColError);
            return;
        }
        if (targetSlot.enhancementLevel >= EnhancementSystem.MaxEnhancementLevel) return;

        _fodderSlots.Clear();

        var candidates = new List<int>();
        for (int i = 0; i < inv.Slots.Count; i++)
        {
            if (i == _targetSlot || inv.IsSlotEquipped(i)) continue;
            var s = inv.Slots[i];
            if (EnhancementSystem.IsEligibleFodder(targetSlot.item, targetSlot.instanceId, s))
                candidates.Add(i);
        }

        // เรียงจากพลังน้อยไปมาก เพื่อประหยัดของแรร์ก่อน
        candidates.Sort((a, b) =>
        {
            var sa = inv.Slots[a];
            var sb = inv.Slots[b];
            int pa = EnhancementSystem.GetGearPowerRating(sa.item, sa.enhancementLevel);
            int pb = EnhancementSystem.GetGearPowerRating(sb.item, sb.enhancementLevel);
            return pa.CompareTo(pb);
        });

        float accBoost = 0f;
        for (int i = 0; i < candidates.Count && _fodderSlots.Count < EnhancementSystem.MaxFodderSlots; i++)
        {
            if (accBoost >= EnhancementSystem.MaxBoostGauge - 0.001f) break;
            int slotIdx = candidates[i];
            var fs = inv.Slots[slotIdx];
            float add = EnhancementSystem.CalculateSingleFodderBoost(targetSlot.item, targetSlot.enhancementLevel, fs.item, fs.enhancementLevel);
            _fodderSlots.Add(slotIdx);
            accBoost = Mathf.Min(EnhancementSystem.MaxBoostGauge, accBoost + add);
        }

        if (_fodderSlots.Count == 0)
            SetFeedback("ไม่พบอุปกรณ์สำรองในกระเป๋าสำหรับใช้เป็นวัตถุดิบ", ColOrange);
        else
            SetFeedback($"เลือกวัตถุดิบอัตโนมัติ {_fodderSlots.Count} ชิ้น (Boost {accBoost:0.0}/5.0 ขีด)", ColBoostGreen);

        Refresh();
    }

    private void ExecuteEnhance()
    {
        var inv = InventoryManager.Local;
        if (inv == null) return;

        EnhanceResult res = inv.TryEnhanceItem(_targetSlot, _fodderSlots);
        _fodderSlots.Clear();

        if (!res.attempted)
            SetFeedback(res.message, ColError);
        else if (res.succeeded)
            SetFeedback(res.message, ColBoostFull);
        else
            SetFeedback(res.message, ColOrange);

        Refresh();
    }

    // ------------------------------------------------------------------ รีเฟรชหน้าจอทั้งหมด

    public void Refresh()
    {
        var inv = InventoryManager.Local;
        var combat = PlayerCombat.Local;
        int playerGold = (combat != null && combat.IsSpawned) ? combat.NetworkGold : 0;

        if (inv == null) return;

        for (int i = _fodderSlots.Count - 1; i >= 0; i--)
        {
            int idx = _fodderSlots[i];
            var fs = inv.GetSlot(idx);
            if (idx == _targetSlot || fs == null || fs.IsEmpty || inv.IsSlotEquipped(idx))
                _fodderSlots.RemoveAt(i);
        }

        RefreshEquippedBar(inv);
        RefreshTargetAndBoostGauge(inv, playerGold);
        RefreshRightTable(inv);
    }

    private void RefreshEquippedBar(InventoryManager inv)
    {
        EquipmentSlotType[] eqOrder = { EquipmentSlotType.Sword, EquipmentSlotType.Shield, EquipmentSlotType.Armor, EquipmentSlotType.Pants };
        string[] eqNames = { "อาวุธ", "โล่", "เกราะ", "กางเกง" };

        for (int i = 0; i < 4; i++)
        {
            var eqRef = inv.GetEquippedRef(eqOrder[i]);
            var item = eqRef != null ? eqRef.ResolveItem() : null;
            if (eqRef != null && !eqRef.IsEmpty && item != null)
            {
                string enh = eqRef.enhancementLevel > 0 ? $" +{eqRef.enhancementLevel}" : "";
                _eqBtnTexts[i].text = $"{eqNames[i]}\n{item.displayName}{enh}";
                _eqBtnTexts[i].color = ItemData.GetTierColor(item.tier);
                _eqBtns[i].interactable = true;
            }
            else
            {
                _eqBtnTexts[i].text = $"{eqNames[i]}\n(ว่าง)";
                _eqBtnTexts[i].color = ColTextMuted;
                _eqBtns[i].interactable = false;
            }
        }
    }

    private void RefreshTargetAndBoostGauge(InventoryManager inv, int playerGold)
    {
        var targetSlot = inv.GetSlot(_targetSlot);
        if (targetSlot == null || targetSlot.IsEmpty || targetSlot.item == null || !targetSlot.item.IsEquippable)
        {
            _targetSlot = -1;
            _fodderSlots.Clear();

            _targetBorder.color = ColOutline;
            _targetIcon.gameObject.SetActive(false);
            _targetLvlBadgeBg.gameObject.SetActive(false);
            _targetTitleText.text = "ยังไม่ได้เลือกอุปกรณ์เป้าหมาย";
            _targetTitleText.color = Color.white;
            _targetPowerText.text = "พลัง (PWR): --";
            _targetStatsText.text = "คลิกอุปกรณ์ที่ใส่อยู่ด้านบน หรือคลิกเลือกจากตารางฝั่งขวา";
            _changeTargetBtn.interactable = false;

            UpdateBoostSegments(0f, false);
            _boostLabelText.text = "Boost อัปเกรด  (0.0 / 5.0 ขีด)";
            _oddsText.text = "โอกาสสำเร็จ: --";
            _oddsText.color = ColTextMuted;
            _goldCostText.text = $"ค่าใช้จ่าย: --   |   เงินที่มี: {playerGold:N0} G";
            _goldCostText.color = ColGoldBright;

            RefreshFodderCards(inv, false);
            _autoPickBtn.interactable = false;
            _enhanceBtn.interactable = false;
            _enhanceBtnBg.color = ColTabIdle;
            _enhanceBtnText.text = "ตีบวกอุปกรณ์";
            return;
        }

        var tItem = targetSlot.item;
        int curLvl = targetSlot.enhancementLevel;
        Color tc = ItemData.GetTierColor(tItem.tier);
        int pwr = EnhancementSystem.GetGearPowerRating(tItem, curLvl);

        _targetBorder.color = tc;
        _targetIcon.gameObject.SetActive(true);
        _targetIcon.sprite = HudIcons.GetForItem(tItem);
        _targetIcon.color = tc;
        _targetLvlBadgeBg.gameObject.SetActive(true);
        ApplyLevelBadgeStyle(_targetLvlBadgeBg, _targetLvlBadgeTxt, curLvl);
        _changeTargetBtn.interactable = true;

        bool isMax = curLvl >= EnhancementSystem.MaxEnhancementLevel;
        _targetTitleText.color = tc;
        _targetTitleText.text = isMax
            ? $"{tItem.displayName} (MAX)"
            : $"{tItem.displayName}  +{curLvl} -> +{curLvl + 1}";
        _targetPowerText.text = $"พลัง (PWR): {pwr}  •  {ItemData.GetTierDisplayName(tItem.tier)}";

        if (isMax)
        {
            _targetStatsText.text = "ตีบวกถึงระดับสูงสุด +10 แล้ว";
            UpdateBoostSegments(5f, true);
            _boostLabelText.text = "Boost อัปเกรด  (MAX +10)";
            _oddsText.text = "สูงสุดแล้ว";
            _oddsText.color = ColGoldBright;
            _goldCostText.text = $"เงินที่มี: {playerGold:N0} G";
            RefreshFodderCards(inv, true);
            _autoPickBtn.interactable = false;
            _enhanceBtn.interactable = false;
            _enhanceBtnBg.color = ColTabIdle;
            _enhanceBtnText.text = "MAX +10";
            return;
        }

        var spec = EnhancementSystem.GetNextSpec(tItem, curLvl);
        _targetStatsText.text = BuildStatDiffText(tItem, curLvl, spec.targetLevel);

        var selectedSlotObjs = new List<InventorySlot>(_fodderSlots.Count);
        for (int i = 0; i < _fodderSlots.Count; i++)
        {
            var fs = inv.GetSlot(_fodderSlots[i]);
            if (fs != null && !fs.IsEmpty) selectedSlotObjs.Add(fs);
        }

        float rate = EnhancementSystem.CalculateBoostAndRate(tItem, curLvl, selectedSlotObjs, out float totalBoost);
        int pct = Mathf.RoundToInt(rate * 100f);
        int maxPct = Mathf.RoundToInt(spec.successRate * 100f);
        bool isFullGauge = totalBoost >= EnhancementSystem.MaxBoostGauge - 0.001f;

        UpdateBoostSegments(totalBoost, isFullGauge);
        _boostLabelText.text = $"Boost อัปเกรด  ({totalBoost:0.0} / 5.0 ขีด)";

        if (selectedSlotObjs.Count == 0)
        {
            _oddsText.text = $"โอกาส: 0% (เต็ม 5 ขีด = {maxPct}%)";
            _oddsText.color = ColTextMuted;
        }
        else
        {
            _oddsText.text = $"โอกาสสำเร็จ: {pct}% (สูงสุด {maxPct}%)";
            _oddsText.color = rate >= 0.65f ? ColBoostFull : (rate >= 0.35f ? ColGoldBright : ColOrange);
        }

        bool hasGold = playerGold >= spec.goldCost;
        _goldCostText.text = $"ค่าใช้จ่าย: {spec.goldCost:N0} G   |   เงินที่มี: {playerGold:N0} G";
        _goldCostText.color = hasGold ? ColGoldBright : ColError;

        RefreshFodderCards(inv, false);

        bool canEnhance = hasGold && _fodderSlots.Count > 0;
        _autoPickBtn.interactable = true;
        _enhanceBtn.interactable = canEnhance;
        _enhanceBtnBg.color = canEnhance ? (isFullGauge ? ColBoostFull : ColBoostGreen) : ColTabIdle;
        _enhanceBtnText.text = _fodderSlots.Count > 0
            ? $"ตีบวก +{curLvl + 1}  ({pct}%)"
            : "เลือกวัตถุดิบอย่างน้อย 1 ชิ้น";
    }

    private void UpdateBoostSegments(float totalBoost, bool isFull)
    {
        Color fillCol = isFull ? ColBoostFull : ColBoostGreen;
        for (int i = 0; i < 5; i++)
        {
            float segVal = Mathf.Clamp01(totalBoost - i);
            _gaugeSegmentFills[i].fillAmount = segVal;
            _gaugeSegmentFills[i].color = fillCol;
        }
    }

    private void RefreshFodderCards(InventoryManager inv, bool isMax)
    {
        _fodderHintText.text = $"วัตถุดิบที่เลือก ({_fodderSlots.Count}/{EnhancementSystem.MaxFodderSlots}) • เลือกได้ 1 ถึง 5 ชิ้น (คลิกช่องเพื่อเอาออก)";
        _rightCounterText.text = $"{_fodderSlots.Count}/{EnhancementSystem.MaxFodderSlots}";
        _rightCounterText.color = _fodderSlots.Count >= EnhancementSystem.MaxFodderSlots ? ColGoldBright : Color.white;

        for (int i = 0; i < 5; i++)
        {
            if (isMax)
            {
                _fodderBorders[i].color = ColOutline;
                _fodderIcons[i].gameObject.SetActive(false);
                _fodderTexts[i].text = "MAX";
                _fodderTexts[i].color = ColTextMuted;
                _fodderBtns[i].interactable = false;
            }
            else if (i < _fodderSlots.Count)
            {
                var fs = inv.GetSlot(_fodderSlots[i]);
                if (fs != null && !fs.IsEmpty && fs.item != null)
                {
                    Color fc = ItemData.GetTierColor(fs.item.tier);
                    _fodderBorders[i].color = fc;
                    _fodderIcons[i].gameObject.SetActive(true);
                    _fodderIcons[i].sprite = HudIcons.GetForItem(fs.item);
                    _fodderIcons[i].color = fc;
                    string enh = fs.enhancementLevel > 0 ? $"+{fs.enhancementLevel} " : "";
                    _fodderTexts[i].text = enh + fs.item.displayName;
                    _fodderTexts[i].color = fc;
                    _fodderBtns[i].interactable = true;
                }
            }
            else
            {
                _fodderBorders[i].color = ColOutline;
                _fodderIcons[i].gameObject.SetActive(false);
                _fodderTexts[i].text = $"#{i + 1}\nว่าง";
                _fodderTexts[i].color = ColTextMuted;
                _fodderBtns[i].interactable = false;
            }
        }
    }

    private void RefreshRightTable(InventoryManager inv)
    {
        for (int i = 0; i < _bagRowPool.Count; i++)
        {
            if (_bagRowPool[i] != null) Destroy(_bagRowPool[i]);
        }
        _bagRowPool.Clear();

        var targetSlot = inv.GetSlot(_targetSlot);
        bool hasValidTarget = targetSlot != null && !targetSlot.IsEmpty && targetSlot.item != null
            && targetSlot.enhancementLevel < EnhancementSystem.MaxEnhancementLevel;

        // รวบรวมอุปกรณ์สำรองในกระเป๋าและเรียงจากพลังมากไปน้อย (เหมือนเรียง OVR ใน FC Online)
        var gearIndices = new List<int>();
        for (int i = 0; i < inv.Slots.Count; i++)
        {
            var s = inv.Slots[i];
            if (s == null || s.IsEmpty || s.item == null || !s.item.IsEquippable) continue;
            if (inv.IsSlotEquipped(i)) continue;
            gearIndices.Add(i);
        }

        gearIndices.Sort((a, b) =>
        {
            var sa = inv.Slots[a];
            var sb = inv.Slots[b];
            int pa = EnhancementSystem.GetGearPowerRating(sa.item, sa.enhancementLevel);
            int pb = EnhancementSystem.GetGearPowerRating(sb.item, sb.enhancementLevel);
            return pb.CompareTo(pa);
        });

        for (int r = 0; r < gearIndices.Count; r++)
        {
            int realSlot = gearIndices[r];
            var slot = inv.Slots[realSlot];
            float itemBoost = hasValidTarget && realSlot != _targetSlot
                ? EnhancementSystem.CalculateSingleFodderBoost(targetSlot.item, targetSlot.enhancementLevel, slot.item, slot.enhancementLevel)
                : 0f;

            CreateTableRow(realSlot, slot, itemBoost, r % 2 == 1, hasValidTarget);
        }

        if (gearIndices.Count == 0)
        {
            var emptyObj = new GameObject("EmptyNote", typeof(RectTransform), typeof(LayoutElement));
            emptyObj.transform.SetParent(_bagListContent, false);
            var le = emptyObj.GetComponent<LayoutElement>();
            le.minHeight = 48f;
            le.preferredHeight = 48f;

            var txt = MakeTmp(emptyObj.transform, "Txt", "ไม่มีอุปกรณ์สำรองในกระเป๋า", 13f, FontStyles.Normal,
                TextAlignmentOptions.Center, ColTextMuted);
            StretchFull(txt.rectTransform, 4f);
            _bagRowPool.Add(emptyObj);
        }
    }

    private void CreateTableRow(int realSlotIndex, InventorySlot slot, float singleBoost, bool altRow, bool hasTarget)
    {
        bool isTarget = realSlotIndex == _targetSlot;
        bool isSelectedFodder = _fodderSlots.Contains(realSlotIndex);
        Color tc = ItemData.GetTierColor(slot.item.tier);

        Color borderCol = isTarget ? ColGoldBright : (isSelectedFodder ? ColBoostGreen : ColOutline);
        var rowBorder = MakeImage(_bagListContent, "GearRow_" + realSlotIndex, borderCol);
        var le = rowBorder.gameObject.AddComponent<LayoutElement>();
        le.minHeight = 48f;
        le.preferredHeight = 48f;

        Color bgCol = isSelectedFodder
            ? new Color32(28, 46, 40, 255)
            : (altRow ? ColRowAlt : ColCard);
        var rowBg = MakeImage(rowBorder.transform, "Bg", bgCol);
        StretchFull(rowBg.rectTransform, 1f);

        var btn = rowBg.gameObject.AddComponent<Button>();
        btn.targetGraphic = rowBg;
        int capturedSlot = realSlotIndex;
        btn.onClick.AddListener(() => OnBagRowClicked(capturedSlot));

        // 1. คอลัมน์ Boost (หลอดเล็ก 5 ขีดสไตล์ FC Online)
        for (int b = 0; b < 5; b++)
        {
            float bx = 7f + b * 10f;
            var miniBg = MakeImage(rowBg.transform, "MiniB_" + b, new Color32(42, 47, 58, 255));
            miniBg.raycastTarget = false;
            PlaceTopLeft(miniBg.rectTransform, bx, 10f, 8f, 14f);

            float barFill = Mathf.Clamp01(singleBoost - b);
            if (barFill > 0.01f)
            {
                var miniFill = MakeImage(miniBg.transform, "F", ColBoostGreen);
                miniFill.sprite = UITheme.GetFillSprite();
                miniFill.type = Image.Type.Filled;
                miniFill.fillMethod = Image.FillMethod.Horizontal;
                miniFill.fillOrigin = (int)Image.OriginHorizontal.Left;
                miniFill.fillAmount = barFill;
                miniFill.raycastTarget = false;
                StretchFull(miniFill.rectTransform, 0.5f);
            }
        }

        string boostNum = (hasTarget && !isTarget) ? $"+{singleBoost:0.0}" : "-";
        var miniNumTxt = MakeTmp(rowBg.transform, "BoostVal", boostNum, 10f, FontStyles.Bold,
            TextAlignmentOptions.Center, (hasTarget && !isTarget) ? ColBoostGreen : ColTextMuted);
        PlaceTopLeft(miniNumTxt.rectTransform, 5f, 26f, 52f, 16f);

        // 2. คอลัมน์ไอคอน + ชื่ออุปกรณ์
        var icon = MakeImage(rowBg.transform, "Icon", tc);
        icon.sprite = HudIcons.GetForItem(slot.item);
        icon.preserveAspect = true;
        icon.raycastTarget = false;
        PlaceTopLeft(icon.rectTransform, 64f, 8f, 30f, 30f);

        var nameTxt = MakeTmp(rowBg.transform, "Name", slot.item.displayName, 12.5f, FontStyles.Bold,
            TextAlignmentOptions.Left, isTarget ? ColTextMuted : tc);
        PlaceTopLeft(nameTxt.rectTransform, 100f, 6f, 164f, 18f);

        var tierTxt = MakeTmp(rowBg.transform, "Tier", ItemData.GetTierDisplayName(slot.item.tier), 10.5f,
            FontStyles.Normal, TextAlignmentOptions.Left, ColTextMuted);
        PlaceTopLeft(tierTxt.rectTransform, 100f, 25f, 164f, 16f);

        // 3. คอลัมน์พลัง (PWR — คล้าย OVR)
        int pwr = EnhancementSystem.GetGearPowerRating(slot.item, slot.enhancementLevel);
        var pwrTxt = MakeTmp(rowBg.transform, "Power", pwr.ToString(), 13f, FontStyles.Bold,
            TextAlignmentOptions.Center, Color.white);
        PlaceTopLeft(pwrTxt.rectTransform, 268f, 12f, 44f, 22f);

        // 4. คอลัมน์ป้ายระดับ +
        var badgeBg = MakeImage(rowBg.transform, "LvlBadge", ColBadgeBase);
        badgeBg.raycastTarget = false;
        PlaceTopLeft(badgeBg.rectTransform, 320f, 13f, 34f, 20f);
        var badgeTxt = MakeTmp(badgeBg.transform, "Txt", "", 11.5f, FontStyles.Bold, TextAlignmentOptions.Center, Color.white);
        StretchFull(badgeTxt.rectTransform, 1f);
        ApplyLevelBadgeStyle(badgeBg, badgeTxt, slot.enhancementLevel);

        // 5. คอลัมน์ช่องติ๊กเลือก [✓] หรือสถานะเป้าหมาย
        if (isTarget)
        {
            var tagTxt = MakeTmp(rowBg.transform, "TargetTag", "เป้าหมาย", 10.5f, FontStyles.Bold,
                TextAlignmentOptions.Center, ColGoldBright);
            PlaceTopLeft(tagTxt.rectTransform, 358f, 13f, 50f, 20f);
        }
        else if (!hasTarget)
        {
            var pickTxt = MakeTmp(rowBg.transform, "PickTag", "เลือก", 11f, FontStyles.Bold,
                TextAlignmentOptions.Center, ColGoldBright);
            PlaceTopLeft(pickTxt.rectTransform, 360f, 13f, 46f, 20f);
        }
        else
        {
            var chkBorder = MakeImage(rowBg.transform, "ChkBorder", isSelectedFodder ? ColBoostGreen : ColOutline);
            chkBorder.raycastTarget = false;
            PlaceTopLeft(chkBorder.rectTransform, 374f, 12f, 22f, 22f);

            var chkInner = MakeImage(chkBorder.transform, "Inner", isSelectedFodder ? ColBoostGreen : ColSlot);
            chkInner.raycastTarget = false;
            StretchFull(chkInner.rectTransform, 2f);

            var chkMark = MakeTmp(chkInner.transform, "Mark", isSelectedFodder ? "✓" : "", 14f, FontStyles.Bold,
                TextAlignmentOptions.Center, Color.black);
            StretchFull(chkMark.rectTransform, 0f);
        }

        _bagRowPool.Add(rowBorder.gameObject);
    }

    private static void ApplyLevelBadgeStyle(Image bg, TMP_Text txt, int level)
    {
        txt.text = $"+{level}";
        if (level >= 8)
        {
            bg.color = ColBadgeGold;
            txt.color = Color.black;
        }
        else if (level >= 5)
        {
            bg.color = ColBadgeSilver;
            txt.color = Color.black;
        }
        else if (level >= 2)
        {
            bg.color = ColBadgeBronze;
            txt.color = Color.white;
        }
        else
        {
            bg.color = ColBadgeBase;
            txt.color = Color.white;
        }
    }

    private static string BuildStatDiffText(ItemData item, int curLvl, int nextLvl)
    {
        var sb = new StringBuilder();
        int curDmg = item.GetEnhancedDamage(curLvl);
        int nxtDmg = item.GetEnhancedDamage(nextLvl);
        if (curDmg > 0 || nxtDmg > 0)
            sb.Append(nxtDmg > curDmg ? $"ATK +{curDmg}->{nxtDmg}  " : $"ATK +{curDmg}  ");
        if (item.maxHealthBonus > 0)
            sb.Append($"HP +{item.GetEnhancedMaxHealth(curLvl)}->{item.GetEnhancedMaxHealth(nextLvl)}  ");
        if (item.defenseBonus > 0)
            sb.Append($"DEF +{item.GetEnhancedDefense(curLvl)}->{item.GetEnhancedDefense(nextLvl)}  ");
        if (item.maxStaminaBonus > 0)
            sb.Append($"STA +{item.GetEnhancedMaxStamina(curLvl)}->{item.GetEnhancedMaxStamina(nextLvl)}  ");
        if (item.moveSpeedBonus > 0f)
            sb.Append($"SPD +{item.GetEnhancedMoveSpeed(curLvl):0.00}->{item.GetEnhancedMoveSpeed(nextLvl):0.00}");

        return sb.Length > 0 ? sb.ToString().Trim() : "เพิ่มค่าพลังอุปกรณ์ตามระดับตีบวก";
    }

    private void SetFeedback(string msg, Color color)
    {
        if (_feedbackText == null) return;
        _feedbackText.text = msg;
        _feedbackText.color = color;
    }

    // ------------------------------------------------------------------ UI Helpers

    private static Image MakeImage(Transform parent, string name, Color color)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        go.transform.SetParent(parent, false);
        var img = go.GetComponent<Image>();
        img.color = color;
        return img;
    }

    private TMP_Text MakeTmp(Transform parent, string name, string text, float size, FontStyles style,
        TextAlignmentOptions align, Color color)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(TextMeshProUGUI));
        go.transform.SetParent(parent, false);
        var t = go.GetComponent<TextMeshProUGUI>();
        if (_fontAsset != null) t.font = _fontAsset;
        t.text = text;
        t.fontSize = size;
        t.fontStyle = style;
        t.alignment = align;
        t.color = color;
        t.raycastTarget = false;
        t.overflowMode = TextOverflowModes.Ellipsis;
        return t;
    }

    private Button MakeButton(Transform parent, string name, string label, float x, float y, float w, float h,
        Color bgColor, Color outlineColor, float fontSize, UnityEngine.Events.UnityAction onClick,
        out Image bgOut, out TMP_Text textOut)
    {
        var img = MakeImage(parent, name, bgColor);
        PlaceTopLeft(img.rectTransform, x, y, w, h);
        AddOutline(img.gameObject, outlineColor);

        var btn = img.gameObject.AddComponent<Button>();
        btn.targetGraphic = img;
        btn.onClick.AddListener(onClick);

        textOut = MakeTmp(img.transform, "Text", label, fontSize, FontStyles.Bold, TextAlignmentOptions.Center, Color.white);
        StretchFull(textOut.rectTransform, 3f);

        bgOut = img;
        return btn;
    }

    private static void AddOutline(GameObject go, Color color)
    {
        var ol = go.AddComponent<Outline>();
        ol.effectColor = color;
        ol.effectDistance = new Vector2(1f, -1f);
    }

    private static void PlaceTopLeft(RectTransform rt, float x, float y, float w, float h)
    {
        rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0f, 1f);
        rt.anchoredPosition = new Vector2(x, -y);
        rt.sizeDelta = new Vector2(w, h);
    }

    private static void StretchFull(RectTransform rt, float pad)
    {
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = new Vector2(pad, pad);
        rt.offsetMax = new Vector2(-pad, -pad);
    }
}