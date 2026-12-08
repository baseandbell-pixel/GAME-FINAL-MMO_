using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

/// <summary>
/// หน้าต่างตีบวกอุปกรณ์ระดับ AAA ของ NPC Master Blacksmith (5-Bar Molten Forge × Studio Grimoire Kit):
///   - ใช้ชุด Asset วาดมือครบทุกชุด: ปกหนังเย็บขอบทอง + พื้นผิวหนัง Seamless + หน้าพาร์ชเมนต์ฝั่งกระเป๋า + กรอบ Rarity 5 ระดับ
///     + ปุ่มไม้เปล่า 4 สถานะ (SpriteSwap) + ไอคอนทั่งเหล็ก/เหล็กหลอม/ไฟ/ดาว Level-Up + ตราครั่งแดง + คลิปทองเหลือง
///   - หลอด Boost 5 ขีดแบบ FC Online ไหลสมูทด้วย Time.unscaledDeltaTime + ช่อง Fodder 5 ช่องโชว์ไอคอนจริงและกรอบ Rarity
///   - กติกา Option A (Safe Forge): ตีพลาดไม่แตก ไม่ลดขั้น เสียเฉพาะ Gold + วัตถุดิบ และสะสมแต้ม Pity สูงสุด +60%
///   - ปุ่มกรองเกียร์วงกลม 4 หมวด (All / Weapons / Armor &amp; Shield / Pants) + Hover Tooltip + เอฟเฟกต์แฟลช/สั่นทั่งเมื่อตีบวก
///   - Zero OnGUI(), ล็อกอินพุตผ่าน GameplayInput, ปิดอัตโนมัติเมื่อตาย / เดินห่าง NPC / กด [Esc]
/// </summary>
public partial class BlacksmithPanelUI : MonoBehaviour
{
    public static BlacksmithPanelUI Instance { get; private set; }

    private enum ForgeGearFilter { All = 0, Weapons = 1, ArmorShield = 2, Pants = 3 }

    private const float PanelW = 1320f;
    private const float PanelH = 770f;
    private static readonly Color ForgeAmber = new Color(1.00f, 0.64f, 0.18f, 1f);
    private static readonly Color MoltenCrimson = new Color(0.95f, 0.30f, 0.16f, 1f);
    private static readonly Color ForgeEmerald = new Color(0.24f, 0.94f, 0.64f, 1f);

    public bool IsOpen => _open;
    public bool IsUsingEditableCanvas => _panel != null && _usingPrefabReferences;
    public int TargetSlotIndex => _targetSlotIndex;
    public IReadOnlyList<int> SelectedFodderIndices => _fodderIndices;
    public string LastFeedback => _feedbackText != null ? _feedbackText.text : string.Empty;

    [Header("Studio Forge Grimoire Theme")]
    [SerializeField] private bool useGrimoireForgeTheme = true;

    private InventoryManager _inv;
    private TownNpcInteractable _activeNpc;
    private bool _open;
    private bool _pushedBlocker;
    private bool _usingPrefabReferences;
    private bool _listenersBound;
    private Font _font;

    private int _targetSlotIndex = -1;
    private readonly List<int> _fodderIndices = new List<int>(EnhancementSystem.MaxFodderSlots);
    private ForgeGearFilter _gearFilter = ForgeGearFilter.All;

    // แอนิเมชันหลอด Boost 5 ขีด + เอฟเฟกต์แฟลชตอนตีบวกสำเร็จ/พลาด (Time.unscaledDeltaTime)
    private float _targetBoostBars;
    private float _displayedBoostBars;
    private float _forgeFxTimer;
    private bool _forgeFxWasSuccess;
    private bool _canForgeReady;
    private Vector2 _targetPedestalBasePos;

    [Header("Editable Unity Canvas References — Header")]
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

    // องค์ประกอบเสริมเฉพาะธีม AAA Forge (สร้างใน Init)
    private GameObject _forgeFrameRoot;
    private Text _headerGoldText;
    private readonly Image[] _eqQuickIcons = new Image[4];
    private RectTransform _targetPedestalRt;
    private Image _targetFlashOverlay;
    private RectTransform _successStarRt;
    private Image _successStarImg;
    private Image _rateBannerImg;
    private readonly Image[] _fodderIcons = new Image[5];
    private readonly Text[] _fodderBarTags = new Text[5];
    private readonly Image[] _filterRings = new Image[4];
    private Image _feedbackIcon;

    // Hover Tooltip สีเข้มสำหรับส่องสเตตัสก่อนย่อย Fodder
    private RectTransform _tooltipRect;
    private Text _tooltipTitle;
    private Text _tooltipBody;

    // ป้ายรางวัลกลางจอหลังย่อยอุปกรณ์สำเร็จ
    private GameObject _salvageBannerObj;
    private Text _salvageBannerTitle;
    private Text _salvageBannerBody;
    private float _salvageBannerTimer;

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
            if (useGrimoireForgeTheme)
            {
                // ซ่อน Prefab รุ่นเก่าแล้วสร้างหน้าต่าง Forge ระดับ AAA อัตโนมัติเพื่อให้แสดงผลเหมือนกันทุกฉาก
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
            }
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

    // ------------------------------------------------------------------ สร้างหน้าต่าง Forge ระดับ AAA

    private void Init(InventoryManager inv)
    {
        Instance = this;
        _inv = inv;
        _font = UITheme.GetFont();
        EnsureEventSystem();

        var canvasGo = new GameObject("BlacksmithForgeCanvas");
        canvasGo.transform.SetParent(transform, false);
        UITheme.ConfigureCanvas(canvasGo, UISortOrder.NpcModal, addRaycaster: true);

        // ฉากหลัง Desk Scrim เต็มจอ
        var scrim = MakeImage(canvasGo.transform, "ForgeDeskScrim", GrimoireTheme.DeskScrim);
        _panel = scrim.gameObject;
        FillWithPadding(scrim.rectTransform, 0f);

        // ============================================================
        // ตัวกรอบหลักสไตล์ปกหนังโบราณ + พื้นหนังเข้ม (1320 x 770)
        // ============================================================
        var outerFrame = MakeImage(scrim.transform, "BlacksmithLeatherFrame", Color.white);
        GrimoireTheme.ApplySliced(outerFrame, GrimoireTheme.GetLeatherCoverSprite(), Color.white);
        UITheme.AddShadow(outerFrame.gameObject, 6f);
        _forgeFrameRoot = outerFrame.gameObject;
        var pr = outerFrame.rectTransform;
        pr.anchorMin = pr.anchorMax = pr.pivot = new Vector2(0.5f, 0.5f);
        pr.sizeDelta = new Vector2(PanelW, PanelH);
        pr.anchoredPosition = new Vector2(0f, 12f);

        var inner = MakeImage(outerFrame.transform, "ForgeLeatherInner", new Color(0.84f, 0.76f, 0.70f, 0.96f));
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

        float innerW = PanelW - 28f;

        // ============================================================
        // แถบหัวด้านบน: ทั่งเหล็ก + เหล็กหลอม + ชื่อ + ป้ายเหรียญทอง + ตราครั่ง + ปุ่มปิด X
        // ============================================================
        var header = MakeImage(inner.transform, "HeaderBar", new Color(0.10f, 0.065f, 0.045f, 0.88f));
        header.raycastTarget = false;
        Place(header.rectTransform, 0f, 0f, innerW, 60f);

        var anvilIcon = MakeImage(header.transform, "AnvilIcon", Color.white);
        Sprite anvilSp = GrimoireTheme.GetRpgIcon("Icon_Anvil");
        anvilIcon.sprite = anvilSp != null ? anvilSp : HudIcons.GetSprite("sword");
        anvilIcon.preserveAspect = true;
        anvilIcon.raycastTarget = false;
        Place(anvilIcon.rectTransform, 14f, 8f, 44f, 44f);

        var ingotIcon = MakeImage(header.transform, "IngotIcon", Color.white);
        Sprite ingotSp = GrimoireTheme.GetRpgIcon("Icon_Ingot");
        if (ingotSp != null)
        {
            ingotIcon.sprite = ingotSp;
            ingotIcon.preserveAspect = true;
            ingotIcon.raycastTarget = false;
            Place(ingotIcon.rectTransform, 62f, 12f, 36f, 36f);
        }
        else
        {
            ingotIcon.gameObject.SetActive(false);
        }

        _titleText = MakeLabel(header.transform, "Title", "MASTER BLACKSMITH  •  5-BAR MOLTEN FORGE", 18, FontStyle.Bold,
            TextAnchor.MiddleLeft, GrimoireTheme.BrassGoldBright, 106f, 10f, 520f, 40f);
        UITheme.AddOutline(_titleText.gameObject, new Color(0.05f, 0.03f, 0.01f, 0.92f), 1.2f);

        _headerStatsText = MakeLabel(header.transform, "HeaderStats", "", 13, FontStyle.Bold,
            TextAnchor.MiddleRight, GrimoireTheme.ParchmentLight, 632f, 12f, 326f, 36f);
        UITheme.AddShadow(_headerStatsText.gameObject, 1.2f);

        // ถุงเหรียญทอง
        var goldPill = MakeImage(header.transform, "GoldPill", Color.white);
        GrimoireTheme.ApplySliced(goldPill, GrimoireTheme.GetBtnWoodNormal(), Color.white);
        goldPill.raycastTarget = false;
        Place(goldPill.rectTransform, 972f, 11f, 198f, 38f);

        var coinImg = MakeImage(goldPill.transform, "CoinIcon", Color.white);
        Sprite coinSp = GrimoireTheme.GetIconCoinGold();
        coinImg.sprite = coinSp != null ? coinSp : HudIcons.GetSprite("circle");
        coinImg.preserveAspect = true;
        coinImg.raycastTarget = false;
        Place(coinImg.rectTransform, 10f, 5f, 28f, 28f);

        _headerGoldText = MakeLabel(goldPill.transform, "GoldValue", "0 G", 15, FontStyle.Bold,
            TextAnchor.MiddleRight, GrimoireTheme.BrassGoldBright, 42f, 4f, 144f, 30f);
        UITheme.AddOutline(_headerGoldText.gameObject);

        // ตราครั่งแดง + ปุ่มวงกลมปิด X (Gold → Red)
        Sprite waxSp = GrimoireTheme.GetWaxSealSprite();
        if (waxSp != null)
        {
            var wax = MakeImage(header.transform, "ForgeWaxSeal", Color.white);
            wax.sprite = waxSp;
            wax.preserveAspect = true;
            wax.raycastTarget = false;
            Place(wax.rectTransform, 1180f, 7f, 46f, 46f);
        }

        var closeImg = MakeImage(header.transform, "CloseBtn", Color.white);
        Place(closeImg.rectTransform, innerW - 56f, 7f, 46f, 46f);
        _closeBtn = closeImg.gameObject.AddComponent<Button>();
        GrimoireTheme.ApplyCloseIconButton(_closeBtn, closeImg);

        MakeGoldDivider(inner.transform, 10f, 58f, innerW - 20f);

        // ============================================================
        // คอลัมน์ซ้าย (404px): เลือกอุปกรณ์ + แท่นพรีวิวเป้าหมาย + เทียบสเตตัสพาร์ชเมนต์
        // ============================================================
        var leftCol = MakeImage(inner.transform, "TargetColumn", Color.white);
        GrimoireTheme.ApplySliced(leftCol, GrimoireTheme.GetWoodFrameSprite(), new Color(0.90f, 0.84f, 0.78f, 0.96f));
        leftCol.raycastTarget = false;
        Place(leftCol.rectTransform, 14f, 72f, 404f, 610f);

        var leftBg = MakeImage(leftCol.transform, "LeftInner", new Color(0.11f, 0.075f, 0.055f, 0.88f));
        leftBg.raycastTarget = false;
        FillWithPadding(leftBg.rectTransform, 8f);

        MakeLabel(leftBg.transform, "EqTitle", "1. SELECT TARGET EQUIPMENT", 14, FontStyle.Bold,
            TextAnchor.MiddleLeft, GrimoireTheme.BrassGoldBright, 12f, 10f, 364f, 24f);
        UITheme.AddShadow(leftBg.transform.Find("EqTitle").gameObject, 1f);

        // ปุ่มลัด 4 ช่องอุปกรณ์ที่สวมใส่อยู่ พร้อมไอคอนเงา/ไอคอนจริง
        EquipmentSlotType[] eqTypes = { EquipmentSlotType.Sword, EquipmentSlotType.Shield, EquipmentSlotType.Armor, EquipmentSlotType.Pants };
        string[] eqNames = { "WEAPON", "SHIELD", "ARMOR", "PANTS" };
        for (int i = 0; i < 4; i++)
        {
            float bx = (i % 2) == 0 ? 10f : 198f;
            float by = i < 2 ? 40f : 94f;
            var bg = MakeImage(leftBg.transform, $"EqQuick_{i}", Color.white);
            Place(bg.rectTransform, bx, by, 180f, 48f);
            var btn = bg.gameObject.AddComponent<Button>();
            GrimoireTheme.ApplySpriteSwapWoodButton(btn, bg);

            var qIcon = MakeImage(bg.transform, "Icon", Color.white);
            Sprite sil = GrimoireTheme.GetEmptyEquipmentSilhouette(eqTypes[i]);
            qIcon.sprite = sil != null ? sil : HudIcons.GetForEquipmentSlot(eqTypes[i]);
            qIcon.preserveAspect = true;
            qIcon.raycastTarget = false;
            Place(qIcon.rectTransform, 8f, 6f, 34f, 36f);
            _eqQuickIcons[i] = qIcon;

            _eqQuickBtns[i] = btn;
            _eqQuickBgs[i] = bg;
            _eqQuickTexts[i] = MakeLabel(bg.transform, "Txt", eqNames[i], 11, FontStyle.Bold,
                TextAnchor.MiddleLeft, GrimoireTheme.WaxSealText, 46f, 4f, 128f, 40f);
            UITheme.AddShadow(_eqQuickTexts[i].gameObject, 1f);
        }

        // แท่นพรีวิวอุปกรณ์เป้าหมาย (กรอบ PortraitFrame + กรอบ Rarity เรืองแสง + แฟลชตอนตีบวก)
        var targetBox = MakeImage(leftBg.transform, "TargetPedestal", Color.white);
        GrimoireTheme.ApplySliced(targetBox, GrimoireTheme.GetTooltipDarkSprite(), Color.white);
        targetBox.raycastTarget = false;
        Place(targetBox.rectTransform, 10f, 152f, 368f, 152f);
        _targetPedestalRt = targetBox.rectTransform;
        _targetPedestalBasePos = _targetPedestalRt.anchoredPosition;

        _targetBorder = MakeImage(targetBox.transform, "TargetRarityFrame", Color.white);
        GrimoireTheme.ApplySliced(_targetBorder, GrimoireTheme.GetSlotGoldSprite(), GrimoireTheme.BrassGold);
        _targetBorder.raycastTarget = false;
        Place(_targetBorder.rectTransform, 16f, 16f, 92f, 92f);

        var tInner = MakeImage(_targetBorder.transform, "IconBg", new Color(0.10f, 0.08f, 0.06f, 0.90f));
        tInner.raycastTarget = false;
        FillWithPadding(tInner.rectTransform, 7f);

        _targetIcon = MakeImage(tInner.transform, "Icon", Color.white);
        _targetIcon.preserveAspect = true;
        _targetIcon.raycastTarget = false;
        FillWithPadding(_targetIcon.rectTransform, 6f);

        // เลเยอร์แฟลชตอนตีบวกสำเร็จ (ทอง) / พลาด (แดง) + ดาว Level-Up
        _targetFlashOverlay = MakeImage(targetBox.transform, "ForgeFlashOverlay", new Color(1f, 0.88f, 0.35f, 0f));
        _targetFlashOverlay.raycastTarget = false;
        FillWithPadding(_targetFlashOverlay.rectTransform, 4f);

        Sprite starSp = GrimoireTheme.GetIconLevelStar();
        if (starSp != null)
        {
            _successStarImg = MakeImage(targetBox.transform, "SuccessStarBurst", new Color(1f, 1f, 1f, 0f));
            _successStarImg.sprite = starSp;
            _successStarImg.preserveAspect = true;
            _successStarImg.raycastTarget = false;
            _successStarRt = _successStarImg.rectTransform;
            _successStarRt.anchorMin = _successStarRt.anchorMax = _successStarRt.pivot = new Vector2(0f, 1f);
            _successStarRt.anchoredPosition = new Vector2(62f, -62f);
            _successStarRt.sizeDelta = new Vector2(88f, 88f);
        }

        _targetTitleText = MakeLabel(targetBox.transform, "TargetTitle", "No Target Selected", 16, FontStyle.Bold,
            TextAnchor.UpperLeft, GrimoireTheme.BrassGoldBright, 118f, 16f, 236f, 48f);
        UITheme.AddOutline(_targetTitleText.gameObject);

        _targetSubtitleText = MakeLabel(targetBox.transform, "TargetSub", "Pick equipment to forge (+1..+10)", 12, FontStyle.Normal,
            TextAnchor.UpperLeft, GrimoireTheme.ParchmentLight, 118f, 66f, 236f, 36f);

        _clearTargetBtn = MakeWoodButton(targetBox.transform, "ClearTarget", "Change / Clear Target", 18f, 108f, 332f, 28f, ClearTarget, out Text clrTxt);
        clrTxt.fontSize = 11;

        // การ์ดเทียบสเตตัสก่อน / หลังตีบวกบนแผ่นพาร์ชเมนต์อบอุ่น (เว้นขอบ 30px พ้นลายมุมกรอบกระดาษ 100%)
        var statBox = MakeImage(leftBg.transform, "StatCompareParchment", Color.white);
        GrimoireTheme.ApplySliced(statBox, GrimoireTheme.GetParchmentPageSprite(), Color.white);
        statBox.raycastTarget = false;
        Place(statBox.rectTransform, 10f, 314f, 368f, 180f);

        MakeLabel(statBox.transform, "StatTitle", "UPGRADE STAT PREVIEW (FLAT)", 12, FontStyle.Bold,
            TextAnchor.MiddleLeft, GrimoireTheme.InkCrimson, 30f, 24f, 308f, 22f);
        _statCompareText = MakeLabel(statBox.transform, "StatBody",
            "Select equipment to preview exact +1 level stat gains.", 12, FontStyle.Bold,
            TextAnchor.UpperLeft, GrimoireTheme.InkPrimary, 30f, 48f, 308f, 108f);

        // กล่องรับประกันตีพลาดไม่แตก (Safe Forge Option A — พื้นมืดตัดขอบเขียวมรกตอ่านชัด)
        var ruleBox = MakeImage(leftBg.transform, "SafetyNoteBox", new Color(0.16f, 0.56f, 0.40f, 0.90f));
        UITheme.ApplySlicedStyle(ruleBox, new Color(0.16f, 0.56f, 0.40f, 0.90f));
        ruleBox.raycastTarget = false;
        Place(ruleBox.rectTransform, 10f, 502f, 368f, 84f);

        var ruleInner = MakeImage(ruleBox.transform, "RuleInner", new Color(0.05f, 0.12f, 0.09f, 0.96f));
        UITheme.ApplySlicedStyle(ruleInner, new Color(0.05f, 0.12f, 0.09f, 0.96f));
        ruleInner.raycastTarget = false;
        FillWithPadding(ruleInner.rectTransform, 2f);

        var shieldBadge = MakeImage(ruleInner.transform, "SafeShield", Color.white);
        Sprite buffDef = GrimoireTheme.GetIconBuffDef();
        shieldBadge.sprite = buffDef != null ? buffDef : HudIcons.GetSprite("shield");
        shieldBadge.preserveAspect = true;
        shieldBadge.raycastTarget = false;
        Place(shieldBadge.rectTransform, 10f, 16f, 46f, 46f);

        MakeLabel(ruleInner.transform, "RuleTitle", "SAFE FORGE  •  NO BREAK / NO DOWNGRADE", 11, FontStyle.Bold,
            TextAnchor.MiddleLeft, ForgeEmerald, 62f, 7f, 294f, 20f);
        MakeLabel(ruleInner.transform, "RuleBody",
            "• Fail never breaks or drops +level.\n" +
            "• Pity (+1%..+6% per bar) stacks to +60%.\n" +
            "• Enhanced fodder (+N) adds +0.25 Bars/lv!",
            11, FontStyle.Normal, TextAnchor.UpperLeft, GrimoireTheme.ParchmentLight, 62f, 27f, 294f, 50f);

        // ============================================================
        // คอลัมน์กลาง (440px): แท่นหลอม 5-BAR BOOST GAUGE + 5 ช่อง FODDER โชว์ไอคอนจริง
        // ============================================================
        var midCol = MakeImage(inner.transform, "ForgeColumn", Color.white);
        GrimoireTheme.ApplySliced(midCol, GrimoireTheme.GetWoodFrameSprite(), new Color(0.92f, 0.84f, 0.76f, 0.98f));
        midCol.raycastTarget = false;
        Place(midCol.rectTransform, 428f, 72f, 440f, 610f);

        var midBg = MakeImage(midCol.transform, "MidInner", new Color(0.12f, 0.07f, 0.05f, 0.90f));
        midBg.raycastTarget = false;
        FillWithPadding(midBg.rectTransform, 8f);

        var fireIcon = MakeImage(midBg.transform, "FireEmblem", Color.white);
        Sprite fireSp = GrimoireTheme.GetRpgIcon("Icon_Fireball");
        if (fireSp != null)
        {
            fireIcon.sprite = fireSp;
            fireIcon.preserveAspect = true;
            fireIcon.raycastTarget = false;
            Place(fireIcon.rectTransform, 12f, 6f, 30f, 30f);
        }
        else fireIcon.gameObject.SetActive(false);

        MakeLabel(midBg.transform, "BoostHeader", "2. 5-BAR MOLTEN BOOST GAUGE", 15, FontStyle.Bold,
            TextAnchor.MiddleLeft, ForgeAmber, 48f, 9f, 364f, 26f);
        UITheme.AddOutline(midBg.transform.Find("BoostHeader").gameObject);

        // แบนเนอร์ริบบิ้นแสดง % สำเร็จขนาดใหญ่ (BannerCrimson สัดส่วน 3.70:1 ข้อความกึ่งกลางโค้งริบบิ้น)
        Sprite rateBannerSp = GrimoireTheme.GetBannerCrimsonSprite();
        _rateBannerImg = MakeImage(midBg.transform, "SuccessRateBanner", rateBannerSp != null ? Color.white : new Color(0.26f, 0.08f, 0.06f, 0.95f));
        if (rateBannerSp != null)
        {
            _rateBannerImg.sprite = rateBannerSp;
            _rateBannerImg.type = Image.Type.Simple;
            _rateBannerImg.preserveAspect = false;
        }
        else
        {
            UITheme.ApplySlicedStyle(_rateBannerImg, new Color(0.26f, 0.08f, 0.06f, 0.95f));
        }
        _rateBannerImg.raycastTarget = false;
        UITheme.AddShadow(_rateBannerImg.gameObject, 2.5f);
        Place(_rateBannerImg.rectTransform, 15f, 34f, 394f, 106f);

        _successRateLabel = MakeLabel(_rateBannerImg.transform, "RateLabel", "SUCCESS CHANCE: —", 15, FontStyle.Bold,
            TextAnchor.MiddleCenter, GrimoireTheme.BrassGoldBright, 78f, 9f, 238f, 36f);
        _successRateLabel.horizontalOverflow = HorizontalWrapMode.Overflow;
        UITheme.AddOutline(_successRateLabel.gameObject, new Color(0.05f, 0.02f, 0.01f, 0.95f), 1.4f);

        // กล่องหลอด Boost 5 ขีด (เว้นระยะใต้ริบบิ้นแดงไม่ให้เกยตัดหางริบบิ้น)
        var gaugeBox = MakeImage(midBg.transform, "FiveBarGaugeBox", Color.white);
        GrimoireTheme.ApplySliced(gaugeBox, GrimoireTheme.GetTooltipDarkSprite(), Color.white);
        gaugeBox.raycastTarget = false;
        Place(gaugeBox.rectTransform, 12f, 142f, 400f, 108f);

        _boostBarsLabel = MakeLabel(gaugeBox.transform, "BarsLabel", "BOOST:  0.00 / 5.00 BARS", 13, FontStyle.Bold,
            TextAnchor.MiddleCenter, GrimoireTheme.BrassGoldBright, 12f, 10f, 376f, 22f);

        float barStartX = 18f;
        float barW = 68f;
        float barGap = 6f;
        for (int b = 0; b < 5; b++)
        {
            float bx = barStartX + b * (barW + barGap);
            var segBg = MakeImage(gaugeBox.transform, $"BarBg_{b + 1}", Color.white);
            GrimoireTheme.ApplySliced(segBg, GrimoireTheme.GetSlotBronzeSprite(), new Color(0.28f, 0.22f, 0.18f, 1f));
            segBg.raycastTarget = false;
            Place(segBg.rectTransform, bx, 36f, barW, 36f);

            var fill = MakeImage(segBg.transform, "Fill", ForgeAmber);
            fill.sprite = UITheme.GetFillSprite();
            fill.type = Image.Type.Filled;
            fill.fillMethod = Image.FillMethod.Horizontal;
            fill.fillOrigin = (int)Image.OriginHorizontal.Left;
            fill.fillAmount = 0f;
            fill.raycastTarget = false;
            FillWithPadding(fill.rectTransform, 4f);
            _barFills[b] = fill;

            var numLbl = MakeLabel(segBg.transform, "Num", $"{b + 1}", 14, FontStyle.Bold,
                TextAnchor.MiddleCenter, Color.white, 0f, 0f, barW, 36f);
            UITheme.AddOutline(numLbl.gameObject);
        }

        _pityInfoLabel = MakeLabel(gaugeBox.transform, "PityLabel", "Attach 1–5 spare gear items from the parchment list.", 11, FontStyle.Bold,
            TextAnchor.MiddleCenter, GrimoireTheme.ParchmentLight, 14f, 76f, 372f, 26f);

        // ช่องใส่วัตถุดิบ 5 ช่องแบบ Square Medallions โชว์ไอคอนจริง + กรอบ Rarity + ค่า +Bar!
        MakeLabel(midBg.transform, "FodderHeader", "3. SACRIFICE FODDER SLOTS  (1–5 Items • Click to Remove)", 12, FontStyle.Bold,
            TextAnchor.MiddleLeft, GrimoireTheme.BrassGoldBright, 14f, 258f, 396f, 20f);

        float fSlotSize = 74f;
        float fGap = 7f;
        float fStartX = 14f;
        for (int f = 0; f < EnhancementSystem.MaxFodderSlots; f++)
        {
            float fx = fStartX + f * (fSlotSize + fGap);
            var fBorder = MakeImage(midBg.transform, $"FodderSlot_{f + 1}", Color.white);
            GrimoireTheme.ApplySliced(fBorder, GrimoireTheme.GetSlotGoldSprite(), GrimoireTheme.BrassGoldDark);
            Place(fBorder.rectTransform, fx, 282f, fSlotSize, fSlotSize);

            var fInner = MakeImage(fBorder.transform, "Inner", new Color(0.12f, 0.09f, 0.07f, 0.94f));
            FillWithPadding(fInner.rectTransform, 5f);

            var btn = fBorder.gameObject.AddComponent<Button>();
            btn.targetGraphic = fInner;
            UITheme.ApplyButtonColors(btn,
                new Color(0.14f, 0.10f, 0.08f, 0.94f),
                new Color(0.28f, 0.18f, 0.12f, 1f),
                new Color(0.08f, 0.05f, 0.04f, 1f),
                new Color(0.10f, 0.08f, 0.07f, 0.72f));

            var fIcon = MakeImage(fInner.transform, "Icon", new Color(0.55f, 0.45f, 0.35f, 0.35f));
            fIcon.sprite = ingotSp != null ? ingotSp : HudIcons.GetSprite("empty");
            fIcon.preserveAspect = true;
            fIcon.raycastTarget = false;
            Place(fIcon.rectTransform, 13f, 5f, 38f, 38f);

            var fBarTag = MakeLabel(fInner.transform, "BarTag", $"#{f + 1}", 9, FontStyle.Bold,
                TextAnchor.MiddleCenter, GrimoireTheme.ParchmentMid, 2f, 43f, fSlotSize - 14f, 16f);
            GameLocalization.EnsureThaiVerticalSafe(fBarTag);
            UITheme.AddOutline(fBarTag.gameObject);

            // ข้อความซ่อนไว้สำหรับ Compatibility (และ tooltip hover)
            var fTxt = MakeLabel(fInner.transform, "Txt", "", 9, FontStyle.Bold,
                TextAnchor.UpperRight, GrimoireTheme.BrassGoldBright, 2f, 2f, fSlotSize - 14f, 14f);
            UITheme.AddOutline(fTxt.gameObject);

            _fodderBtns[f] = btn;
            _fodderBorders[f] = fBorder;
            _fodderIcons[f] = fIcon;
            _fodderBarTags[f] = fBarTag;
            _fodderTexts[f] = fTxt;
        }

        // สรุปรายละเอียด Fodder + ปุ่มลัด Auto-Fill 5 Bars & Clear All
        MakeGoldDivider(midBg.transform, 14f, 366f, 396f);

        _autoFillBtn = MakeWoodButton(midBg.transform, "AutoFillBtn", "Auto-Fill 5 Bars (Normal/Rare)", 14f, 386f, 260f, 40f, AutoFillFiveBars, out Text afTxt);
        afTxt.fontSize = 12;
        afTxt.color = GrimoireTheme.BrassGoldBright;

        _clearFodderBtn = MakeWoodButton(midBg.transform, "ClearFodderBtn", "Clear All", 282f, 386f, 128f, 40f, ClearFodder, out Text cfTxt);
        cfTxt.fontSize = 12;

        // กล่องค่าใช้จ่าย Gold (ใช้แผ่นป้าย TooltipDark ให้เหรียญทองและตัวเลขเด่นชัด)
        var costWell = MakeImage(midBg.transform, "GoldCostBox", Color.white);
        GrimoireTheme.ApplySliced(costWell, GrimoireTheme.GetTooltipDarkSprite(), Color.white);
        costWell.raycastTarget = false;
        Place(costWell.rectTransform, 14f, 440f, 396f, 44f);

        var costCoin = MakeImage(costWell.transform, "CostCoin", Color.white);
        costCoin.sprite = coinSp != null ? coinSp : HudIcons.GetSprite("circle");
        costCoin.preserveAspect = true;
        costCoin.raycastTarget = false;
        Place(costCoin.rectTransform, 14f, 8f, 28f, 28f);

        _goldCostText = MakeLabel(costWell.transform, "GoldCost", "Forge Cost: —", 14, FontStyle.Bold,
            TextAnchor.MiddleLeft, GrimoireTheme.BrassGoldBright, 50f, 6f, 336f, 32f);
        UITheme.AddShadow(_goldCostText.gameObject, 1f);

        // ปุ่ม ENHANCE หลักขนาดใหญ่พร้อมไอคอนทั่งเหล็ก + ลูกไฟ 2 ข้าง (4-State SpriteSwap)
        _enhanceBtnBg = MakeImage(midBg.transform, "EnhanceBtn", Color.white);
        Place(_enhanceBtnBg.rectTransform, 14f, 500f, 396f, 76f);
        _enhanceBtn = _enhanceBtnBg.gameObject.AddComponent<Button>();
        GrimoireTheme.ApplySpriteSwapWoodButton(_enhanceBtn, _enhanceBtnBg);

        var eAnvil = MakeImage(_enhanceBtnBg.transform, "LeftAnvil", Color.white);
        eAnvil.sprite = anvilSp != null ? anvilSp : HudIcons.GetSprite("sword");
        eAnvil.preserveAspect = true;
        eAnvil.raycastTarget = false;
        Place(eAnvil.rectTransform, 16f, 18f, 40f, 40f);

        if (fireSp != null)
        {
            var eFire = MakeImage(_enhanceBtnBg.transform, "RightFire", Color.white);
            eFire.sprite = fireSp;
            eFire.preserveAspect = true;
            eFire.raycastTarget = false;
            Place(eFire.rectTransform, 340f, 18f, 40f, 40f);
        }

        _enhanceBtnText = MakeLabel(_enhanceBtnBg.transform, "EnhanceTxt", "SELECT TARGET & FODDER", 16, FontStyle.Bold,
            TextAnchor.MiddleCenter, GrimoireTheme.BrassGoldBright, 60f, 6f, 276f, 64f);
        UITheme.AddOutline(_enhanceBtnText.gameObject, new Color(0.05f, 0.02f, 0.01f, 0.95f), 1.3f);

        // ============================================================
        // คอลัมน์ขวา (410px): แผ่นพาร์ชเมนต์รายการเกียร์ในกระเป๋า + ปุ่ม Filter วงกลม 4 หมวด
        // ============================================================
        var rightCol = MakeImage(inner.transform, "BagParchmentColumn", Color.white);
        GrimoireTheme.ApplySliced(rightCol, GrimoireTheme.GetParchmentPageSprite(), Color.white);
        rightCol.raycastTarget = false;
        Place(rightCol.rectTransform, 876f, 72f, 404f, 610f);

        MakeLabel(rightCol.transform, "BagHeader", "SPARE GEAR IN BAG", 15, FontStyle.Bold,
            TextAnchor.MiddleLeft, GrimoireTheme.InkCrimson, 34f, 26f, 336f, 24f);
        MakeLabel(rightCol.transform, "BagSub", "Click [+Bar] as Fodder or [Target] to enhance:", 11, FontStyle.Italic,
            TextAnchor.MiddleLeft, GrimoireTheme.InkSecondary, 34f, 50f, 336f, 18f);

        // ปุ่มกรองเกียร์วงกลม 4 หมวด (ชุดที่ 4: All / Weapons / Armor & Shield / Pants — เว้นพ้นลายกรอบพาร์ชเมนต์)
        Sprite[] fIcons =
        {
            GrimoireTheme.GetFilterAll(),
            GrimoireTheme.GetFilterWeapons(),
            GrimoireTheme.GetFilterArmor(),
            GrimoireTheme.GetIconBoots()
        };
        string[] fLabels = { "All", "Sword", "Gear", "Pants" };
        for (int i = 0; i < 4; i++)
        {
            ForgeGearFilter capturedFilter = (ForgeGearFilter)i;
            float fx = 32f + i * 85f;
            var ring = MakeImage(rightCol.transform, "FilterRing_" + i, i == 0 ? GrimoireTheme.BrassGoldBright : new Color(0.45f, 0.35f, 0.22f, 0.5f));
            ring.sprite = HudIcons.GetSprite("circle");
            ring.raycastTarget = false;
            Place(ring.rectTransform, fx, 72f, 34f, 34f);
            _filterRings[i] = ring;

            var fBtnImg = MakeImage(rightCol.transform, "FilterBtn_" + i, Color.white);
            fBtnImg.sprite = fIcons[i] != null ? fIcons[i] : HudIcons.GetSprite("circle");
            fBtnImg.preserveAspect = true;
            Place(fBtnImg.rectTransform, fx + 2f, 74f, 30f, 30f);
            var fBtn = fBtnImg.gameObject.AddComponent<Button>();
            fBtn.targetGraphic = fBtnImg;
            GrimoireTheme.ApplyWoodButtonColors(fBtn);
            fBtn.onClick.AddListener(() =>
            {
                _gearFilter = capturedFilter;
                GameAudioManager.Play(GameSfxCue.UiClick);
                Refresh();
            });

            MakeLabel(rightCol.transform, "FilterLbl_" + i, fLabels[i], 10, FontStyle.Bold,
                TextAnchor.MiddleLeft, GrimoireTheme.InkPrimary, fx + 36f, 77f, 48f, 24f);
        }

        _bagListContent = BuildScrollList(rightCol.transform, "BagScroll", 26f, 114f, 352f, 466f);

        // ============================================================
        // แถบข้อความผลลัพธ์ด้านล่าง (TooltipDark + ไอคอนทั่ง/ดาว)
        // ============================================================
        var fbBg = MakeImage(inner.transform, "FeedbackBar", Color.white);
        GrimoireTheme.ApplySliced(fbBg, GrimoireTheme.GetTooltipDarkSprite(), Color.white);
        fbBg.raycastTarget = false;
        Place(fbBg.rectTransform, 14f, 688f, innerW - 28f, 48f);

        _feedbackIcon = MakeImage(fbBg.transform, "FeedbackIcon", Color.white);
        _feedbackIcon.sprite = anvilSp != null ? anvilSp : HudIcons.GetSprite("sword");
        _feedbackIcon.preserveAspect = true;
        _feedbackIcon.raycastTarget = false;
        Place(_feedbackIcon.rectTransform, 16f, 9f, 30f, 30f);

        _feedbackText = MakeLabel(fbBg.transform, "FeedbackTxt",
            "Select equipment on the left, fill up to 5 Molten Boost Bars, then forge!", 14, FontStyle.Bold,
            TextAnchor.MiddleLeft, ForgeEmerald, 56f, 6f, innerW - 96f, 36f);
        UITheme.AddShadow(_feedbackText.gameObject, 1f);

        // Hover Tooltip สีเข้มสำหรับส่องสเตตัสก่อนย่อย
        BuildHoverTooltip(scrim.transform);

        // ป้ายสรุปรางวัลกลางจอหลังย่อยอุปกรณ์
        BuildSalvageCenterBanner(scrim.transform);

        BindSerializedListeners();
        _panel.SetActive(false);
    }

    private void BuildSalvageCenterBanner(Transform scrimParent)
    {
        var banner = MakeImage(scrimParent, "SalvageCenterRewardBanner", Color.white);
        GrimoireTheme.ApplySliced(banner, GrimoireTheme.GetTooltipDarkSprite(), new Color(0.14f, 0.10f, 0.08f, 0.96f));
        UITheme.AddShadow(banner.gameObject, 6f);
        var rt = banner.rectTransform;
        rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
        rt.anchoredPosition = Vector2.zero;
        rt.sizeDelta = new Vector2(460f, 148f);

        var border = MakeImage(banner.transform, "GoldRim", GrimoireTheme.BrassGoldBright);
        GrimoireTheme.ApplySliced(border, GrimoireTheme.GetSlotGoldSprite(), GrimoireTheme.BrassGoldBright);
        border.raycastTarget = false;
        FillWithPadding(border.rectTransform, 0f);

        var btn = banner.gameObject.AddComponent<Button>();
        btn.transition = Selectable.Transition.None;
        btn.onClick.AddListener(() => { _salvageBannerTimer = 0f; if (_salvageBannerObj != null) _salvageBannerObj.SetActive(false); });

        _salvageBannerTitle = MakeLabel(banner.transform, "Title", "", 18, FontStyle.Bold,
            TextAnchor.MiddleCenter, GrimoireTheme.BrassGoldBright, 20f, 18f, 420f, 32f);
        UITheme.AddShadow(_salvageBannerTitle.gameObject, 1.5f);

        _salvageBannerBody = MakeLabel(banner.transform, "Body", "", 15, FontStyle.Bold,
            TextAnchor.MiddleCenter, new Color(0.45f, 0.98f, 0.68f, 1f), 20f, 54f, 420f, 56f);
        _salvageBannerBody.supportRichText = true;
        UITheme.AddShadow(_salvageBannerBody.gameObject, 1f);

        var hint = MakeLabel(banner.transform, "DismissHint",
            GameLocalization.T("(Click anywhere to close)", "(คลิกเพื่อปิด)"),
            10, FontStyle.Italic, TextAnchor.MiddleCenter, GrimoireTheme.ParchmentMid, 20f, 114f, 420f, 20f);
        hint.raycastTarget = false;

        _salvageBannerObj = banner.gameObject;
        _salvageBannerObj.SetActive(false);
    }

    private void ShowSalvageCenterBanner(string itemName, int goldYield, string catName, int catQty)
    {
        if (_salvageBannerObj == null) return;
        _salvageBannerTitle.text = GameLocalization.Tf("SALVAGED: {0}", "ย่อยอุปกรณ์สำเร็จ: {0}", itemName);
        if (!string.IsNullOrEmpty(catName) && catQty > 0)
        {
            _salvageBannerBody.text = GameLocalization.Tf(
                "<color=#FFD97A>+{0:N0} Gold</color>   &   <color=#7CF5B4>+{1}x {2}</color>",
                "<color=#FFD97A>+{0:N0} ทอง</color>   และ   <color=#7CF5B4>+{1}x {2}</color>",
                goldYield, catQty, catName);
        }
        else
        {
            _salvageBannerBody.text = GameLocalization.Tf(
                "<color=#FFD97A>+{0:N0} Gold</color>",
                "<color=#FFD97A>+{0:N0} ทอง</color>",
                goldYield);
        }
        _salvageBannerTimer = 2.8f;
        _salvageBannerObj.SetActive(true);
        _salvageBannerObj.transform.SetAsLastSibling();
    }

    private void BuildHoverTooltip(Transform scrimParent)
    {
        var tip = MakeImage(scrimParent, "ForgeHoverTooltip", Color.white);
        GrimoireTheme.ApplySliced(tip, GrimoireTheme.GetTooltipDarkSprite(), Color.white);
        UITheme.AddShadow(tip.gameObject, 4f);
        tip.raycastTarget = false;
        _tooltipRect = tip.rectTransform;
        _tooltipRect.anchorMin = _tooltipRect.anchorMax = new Vector2(0.5f, 0.5f);
        _tooltipRect.pivot = new Vector2(1f, 1f);
        _tooltipRect.sizeDelta = new Vector2(310f, 142f);

        _tooltipTitle = MakeLabel(tip.transform, "TipTitle", "", 14, FontStyle.Bold, TextAnchor.UpperLeft,
            GrimoireTheme.BrassGoldBright, 18f, 14f, 274f, 36f);
        UITheme.AddShadow(_tooltipTitle.gameObject, 1f);
        _tooltipBody = MakeLabel(tip.transform, "TipBody", "", 12, FontStyle.Normal, TextAnchor.UpperLeft,
            GrimoireTheme.ParchmentLight, 18f, 52f, 274f, 78f);
        _tooltipRect.gameObject.SetActive(false);
    }

    private static Color GetDarkUiTierColor(ItemData item)
    {
        if (item == null) return Color.white;
        if (ItemData.IsMysticLightItem(item)) return ItemData.MysticLightOrange;
        return item.tier == ItemTier.Mystic
            ? new Color(0.86f, 0.58f, 1.00f, 1f)
            : ItemData.GetTierColor(item.tier);
    }

    private void ShowForgeTooltip(InventorySlot slot, Vector2 screenPos)
    {
        if (_tooltipRect == null || slot == null || slot.IsEmpty || slot.item == null) return;
        var item = slot.item;
        string enh = slot.enhancementLevel > 0 ? $" +{slot.enhancementLevel}" : "";
        _tooltipTitle.color = GetDarkUiTierColor(item);
        _tooltipTitle.text = $"{item.displayName}{enh}\n[{GameLocalization.TierName(item.tier)}]";
        _tooltipBody.text = item.GetFormattedStatsSummary(slot.enhancementLevel);

        if (RectTransformUtility.ScreenPointToLocalPointInRectangle((RectTransform)_panel.transform, screenPos, null, out Vector2 local))
        {
            local.x = Mathf.Clamp(local.x - 16f, -320f, 620f);
            local.y = Mathf.Clamp(local.y + 12f, -240f, 340f);
            _tooltipRect.localPosition = local;
        }
        _tooltipRect.gameObject.SetActive(true);
    }

    private void HideForgeTooltip()
    {
        if (_tooltipRect != null && _tooltipRect.gameObject.activeSelf)
            _tooltipRect.gameObject.SetActive(false);
    }

    // ------------------------------------------------------------------ Lifecycle & Open / Close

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
            string nName = npc != null ? npc.NpcName.ToUpperInvariant() : GameLocalization.T("MASTER BLACKSMITH", "ช่างตีเหล็กปรมาจารย์");
            _titleText.text = GameLocalization.Tf("{0}  •  5-BAR MOLTEN FORGE", "{0}  •  เตาหลอมตีบวก 5 ขั้น", nName);
        }

        if (_targetSlotIndex < 0)
            AutoSelectInitialTarget();

        SetFeedback(GameLocalization.T(
            "Select gear and fill 1–5 Molten Boost Bars to maximize your forge success rate!",
            "เลือกอุปกรณ์และใส่ของย่อย 1–5 ชิ้นเพื่อเพิ่มโอกาสตีบวกให้สูงสุด!"), ForgeEmerald);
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
            if (_forgeFrameRoot != null) UIModalAnimator.PlayOpen(_forgeFrameRoot);
            _displayedBoostBars = 0f;
            _forgeFxTimer = 0f;
            EnsureMysticForgeTabBuilt();
            RefreshLocalizedForgeStaticLabels();
            Refresh();
        }
        else
        {
            HideForgeTooltip();
            _salvageBannerTimer = 0f;
            if (_salvageBannerObj != null) _salvageBannerObj.SetActive(false);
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
        HideForgeTooltip();
        _salvageBannerTimer = 0f;
        if (_salvageBannerObj != null) _salvageBannerObj.SetActive(false);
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

        float dt = Time.unscaledDeltaTime;

        // 1. แอนิเมชันหลอด Boost 5 ขีดไหลสมูท
        if (!Mathf.Approximately(_displayedBoostBars, _targetBoostBars))
        {
            _displayedBoostBars = Mathf.MoveTowards(_displayedBoostBars, _targetBoostBars, dt * 8.5f);
            ApplyFiveBarFillVisuals(_displayedBoostBars);
        }

        // 2. แอนิเมชันแฟลชผลลัพธ์ตีบวก (Success = แสงทอง+ดาวระเบิด | Fail = แฟลชแดง+สั่นแท่น)
        if (_forgeFxTimer > 0f)
        {
            _forgeFxTimer = Mathf.Max(0f, _forgeFxTimer - dt);
            float t = Mathf.Clamp01(_forgeFxTimer / 0.55f);

            if (_targetFlashOverlay != null)
            {
                Color c = _forgeFxWasSuccess ? GrimoireTheme.BrassGoldBright : MoltenCrimson;
                c.a = t * 0.55f;
                _targetFlashOverlay.color = c;
            }

            if (_forgeFxWasSuccess && _successStarImg != null && _successStarRt != null)
            {
                float pop = 1f + (1f - t) * 0.45f;
                _successStarRt.localScale = new Vector3(pop, pop, 1f);
                _successStarImg.color = new Color(1f, 0.96f, 0.72f, t);
            }
            else if (!_forgeFxWasSuccess && _targetPedestalRt != null)
            {
                float shake = Mathf.Sin(Time.unscaledTime * 68f) * 7f * t;
                _targetPedestalRt.anchoredPosition = _targetPedestalBasePos + new Vector2(shake, 0f);
            }

            if (_forgeFxTimer <= 0.001f)
            {
                if (_targetFlashOverlay != null) _targetFlashOverlay.color = new Color(1f, 1f, 1f, 0f);
                if (_successStarImg != null) _successStarImg.color = new Color(1f, 1f, 1f, 0f);
                if (_targetPedestalRt != null) _targetPedestalRt.anchoredPosition = _targetPedestalBasePos;
            }
        }

        // 2b. ป้ายแจ้งผลรางวัลย่อยอุปกรณ์กลางจอ
        if (_salvageBannerTimer > 0f)
        {
            _salvageBannerTimer = Mathf.Max(0f, _salvageBannerTimer - dt);
            if (_salvageBannerTimer <= 0.001f && _salvageBannerObj != null)
                _salvageBannerObj.SetActive(false);
        }

        // 3. ชีพจรสีทองนุ่ม ๆ บนปุ่ม FORGE เมื่อพร้อมกดตีบวก
        if (_enhanceBtnText != null && _canForgeReady)
        {
            float glow = 0.88f + Mathf.Sin(Time.unscaledTime * 5.2f) * 0.12f;
            _enhanceBtnText.color = new Color(1f, 0.84f * glow + 0.14f, 0.42f * glow, 1f);
        }

        // 4. ปุ่ม [Esc], ตาย, หรือเดินห่าง NPC
        var kb = Keyboard.current;
        if (kb != null && kb.escapeKey.wasPressedThisFrame && !GrimoireConfirmModalUI.IsAnyOpen && !GameplayInput.WasEscapeConsumedThisFrame)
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
                SetOpen(false);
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
        SetFeedback($"Selected {s.item.displayName} +{s.enhancementLevel} as Forge Target.", GrimoireTheme.BrassGoldBright);
        Refresh();
    }

    private void SelectEquippedAsTarget(EquipmentSlotType slotType)
    {
        if (_inv == null) return;
        var eq = _inv.GetEquippedRef(slotType);
        if (eq == null || eq.IsEmpty)
        {
            SetFeedback($"No item equipped in [{slotType}] slot.", ForgeAmber);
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

    private int CountAttachedOccurrences(int slotIndex)
    {
        int n = 0;
        for (int i = 0; i < _fodderIndices.Count; i++)
            if (_fodderIndices[i] == slotIndex) n++;
        return n;
    }

    public void ToggleFodderSlot(int slotIndex)
    {
        if (_inv == null || _targetSlotIndex < 0) return;
        if (slotIndex == _targetSlotIndex || _inv.IsSlotEquipped(slotIndex)) return;
        var target = _inv.GetSlot(_targetSlotIndex);
        var cand = _inv.GetSlot(slotIndex);
        if (target == null || target.IsEmpty || cand == null || cand.IsEmpty) return;

        bool isCatalyst = CraftingCatalog.IsForgeCatalyst(cand.item);
        int attachedCount = CountAttachedOccurrences(slotIndex);

        if (!isCatalyst && attachedCount > 0)
        {
            _fodderIndices.Remove(slotIndex);
            Refresh();
            return;
        }

        if (_fodderIndices.Count >= EnhancementSystem.MaxFodderSlots || (isCatalyst && attachedCount >= cand.quantity))
        {
            if (isCatalyst && attachedCount > 0)
            {
                _fodderIndices.Remove(slotIndex);
                Refresh();
                return;
            }
            SetFeedback($"All {EnhancementSystem.MaxFodderSlots} fodder slots are full.", GrimoireTheme.BrassGoldBright);
            return;
        }

        if (!EnhancementSystem.IsEligibleFodder(target.item, target.instanceId, cand))
        {
            SetFeedback("This item cannot be used as fodder.", MoltenCrimson);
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

    public void AutoFillFiveBars()
    {
        if (_inv == null || _targetSlotIndex < 0)
        {
            SetFeedback("Select target equipment first.", ForgeAmber);
            return;
        }
        var target = _inv.GetSlot(_targetSlotIndex);
        if (target == null || target.IsEmpty || target.item == null) return;
        if (target.enhancementLevel >= EnhancementSystem.MaxEnhancementLevel) return;

        _fodderIndices.Clear();

        var candidates = new List<int>();
        var catalysts = new List<int>();
        for (int i = 0; i < _inv.Slots.Count; i++)
        {
            if (i == _targetSlotIndex || _inv.IsSlotEquipped(i)) continue;
            var s = _inv.Slots[i];
            if (!EnhancementSystem.IsEligibleFodder(target.item, target.instanceId, s)) continue;
            if (CraftingCatalog.IsForgeCatalyst(s.item))
            {
                catalysts.Add(i);
                continue;
            }
            if (s.item.tier >= ItemTier.Epic) continue;
            candidates.Add(i);
        }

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

        // หากอุปกรณ์ธรรมดา/หายากไม่พอเต็ม 5 ขีด ให้ดึง Forge Catalyst มาช่วยเติมขีด Boost ให้อัตโนมัติด้วย
        for (int c = 0; c < catalysts.Count && _fodderIndices.Count < EnhancementSystem.MaxFodderSlots && accBars < EnhancementSystem.MaxBoostBars - 0.001f; c++)
        {
            int idx = catalysts[c];
            var cs = _inv.Slots[idx];
            int maxUse = cs != null ? cs.quantity : 0;
            for (int q = 0; q < maxUse && _fodderIndices.Count < EnhancementSystem.MaxFodderSlots && accBars < EnhancementSystem.MaxBoostBars - 0.001f; q++)
            {
                _fodderIndices.Add(idx);
                accBars += EnhancementSystem.GetFodderBarContribution(target.item, cs);
            }
        }

        if (_fodderIndices.Count == 0)
            SetFeedback(GameLocalization.T(
                "No spare Normal/Rare gear in bag (Epic/Legendary must be added manually).",
                "ไม่มีอุปกรณ์ทั่วไป/หายากสำรองในกระเป๋า (ระดับมหากาพย์/ตำนานต้องเลือกเอง)"), ForgeAmber);
        else
            SetFeedback(GameLocalization.Tf(
                "Auto-filled {0} fodder item(s) -> {1:0.00} / 5.00 Bars.",
                "เติมของย่อยอัตโนมัติ {0} ชิ้น -> {1:0.00} / 5.00 แถบ",
                _fodderIndices.Count, Mathf.Min(EnhancementSystem.MaxBoostBars, accBars)), ForgeEmerald);

        Refresh();
    }

    private void OnEnhanceClicked()
    {
        if (_inv == null || _targetSlotIndex < 0) return;

        int valuableCount = 0;
        string sampleName = "";
        for (int i = 0; i < _fodderIndices.Count; i++)
        {
            var s = _inv.GetSlot(_fodderIndices[i]);
            if (s == null || s.IsEmpty || s.item == null) continue;
            if (CraftingCatalog.IsForgeCatalyst(s.item)) continue;
            if (s.item.tier >= ItemTier.Rare || s.enhancementLevel > 0)
            {
                valuableCount++;
                if (string.IsNullOrEmpty(sampleName))
                    sampleName = s.enhancementLevel > 0 ? $"{s.item.displayName} +{s.enhancementLevel}" : s.item.displayName;
            }
        }

        if (valuableCount > 0)
        {
            GrimoireConfirmModalUI.Show(
                GameLocalization.T("CONSUME VALUABLE FODDER?", "ยืนยันใช้ไอเทมระดับสูงย่อยตีบวก?"),
                GameLocalization.Tf(
                    "Sacrifice {0} Rare/Enhanced gear item(s) (e.g. {1})? They will be permanently destroyed!",
                    "คุณกำลังจะนำอุปกรณ์หายาก/ตีบวกแล้วจำนวน {0} ชิ้น (เช่น {1}) มาย่อยตีบวก\nไอเทมย่อยจะหายไปถาวร ต้องการดำเนินการต่อหรือไม่?",
                    valuableCount, sampleName),
                GameLocalization.T("FORGE NOW", "ยืนยันตีบวก"),
                GameLocalization.T("CANCEL", "ยกเลิก"),
                ExecuteEnhanceConfirmed,
                isDanger: true);
            return;
        }

        ExecuteEnhanceConfirmed();
    }

    private void ExecuteEnhanceConfirmed()
    {
        if (_inv == null || _targetSlotIndex < 0) return;
        GameAudioManager.Play(GameSfxCue.ForgeAttempt);
        EnhanceResult res = _inv.TryEnhanceItem(_targetSlotIndex, _fodderIndices);
        _fodderIndices.Clear();

        if (!res.attempted)
        {
            GameAudioManager.Play(GameSfxCue.Warning);
            SetFeedback(res.message, MoltenCrimson);
        }
        else if (res.succeeded)
        {
            GameAudioManager.Play(GameSfxCue.ForgeSuccess);
            _forgeFxWasSuccess = true;
            _forgeFxTimer = 0.55f;
            if (_feedbackIcon != null)
            {
                Sprite star = GrimoireTheme.GetIconLevelStar();
                if (star != null) _feedbackIcon.sprite = star;
            }
            SetFeedback(GameLocalization.Tf("★ FORGE SUCCESS!  {0}", "★ ตีบวกสำเร็จ!  {0}", res.message), GrimoireTheme.BrassGoldBright);
        }
        else
        {
            GameAudioManager.Play(GameSfxCue.ForgeFail);
            _forgeFxWasSuccess = false;
            _forgeFxTimer = 0.45f;
            if (_feedbackIcon != null)
            {
                Sprite anvil = GrimoireTheme.GetRpgIcon("Icon_Anvil");
                if (anvil != null) _feedbackIcon.sprite = anvil;
            }
            SetFeedback(GameLocalization.Tf("FORGE FAILED (Safe — No Downgrade!)  {0}", "ตีบวกไม่สำเร็จ (ปลอดภัย ไม่ลดขั้น!)  {0}", res.message), ForgeAmber);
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

    private void RefreshLocalizedForgeStaticLabels()
    {
        if (_forgeFrameRoot == null) return;
        Transform inner = _forgeFrameRoot.transform.Find("ForgeLeatherInner");
        if (inner == null) return;

        Transform leftBg = inner.Find("TargetColumn/LeftInner");
        if (leftBg != null)
        {
            SetChildTxt(leftBg, "EqTitle", GameLocalization.T("1. SELECT TARGET EQUIPMENT", "1. เลือกอุปกรณ์ที่ต้องการตีบวก"));
            SetChildTxt(leftBg, "TargetPedestal/ClearTarget/Label", GameLocalization.T("Change / Clear Target", "เปลี่ยน / ล้างเป้าหมาย"));
            SetChildTxt(leftBg, "StatCompareParchment/StatTitle", GameLocalization.T("UPGRADE STAT PREVIEW (FLAT)", "ตัวอย่างค่าสถานะหลังตีบวก"));
            SetChildTxt(leftBg, "SafetyNoteBox/RuleInner/RuleTitle", GameLocalization.T("SAFE FORGE  •  NO BREAK / NO DOWNGRADE", "ตีบวกปลอดภัย  •  ไม่แตก / ไม่ลดขั้น"));
            SetChildTxt(leftBg, "SafetyNoteBox/RuleInner/RuleBody", GameLocalization.T(
                "• Fail never breaks or drops +level.\n• Pity (+1%..+6% per bar) stacks to +60%.\n• Enhanced fodder (+N) adds +0.25 Bars/lv!",
                "• ตีพลาดไม่แตกและไม่ลดระดับตีบวก\n• แต้มสะสม (+1%..+6% ต่อแถบ) สะสมได้ถึง +60%\n• ของย่อยที่ตีบวก (+N) เพิ่มแถบ +0.25 ต่อขั้น!"));
        }

        Transform midBg = inner.Find("ForgeColumn/MidInner");
        if (midBg != null)
        {
            SetChildTxt(midBg, "BoostHeader", GameLocalization.T("2. 5-BAR MOLTEN BOOST GAUGE", "2. เกจหลอมเสริมโอกาส 5 ขั้น"));
            SetChildTxt(midBg, "FodderHeader", GameLocalization.T("3. SACRIFICE FODDER SLOTS  (1–5 Items • Click to Remove)", "3. ช่องใส่ของย่อย  (1–5 ชิ้น • คลิกเพื่อนำออก)"));
            SetChildTxt(midBg, "AutoFillBtn/Label", GameLocalization.T("Auto-Fill 5 Bars (Normal/Rare)", "เติมอัตโนมัติ 5 แถบ (ทั่วไป/หายาก)"));
            SetChildTxt(midBg, "ClearFodderBtn/Label", GameLocalization.T("Clear All", "ล้างทั้งหมด"));
        }

        Transform bagCol = inner.Find("BagParchmentColumn");
        if (bagCol != null)
        {
            SetChildTxt(bagCol, "BagHeader", GameLocalization.T("SPARE GEAR IN BAG", "อุปกรณ์สำรองในกระเป๋า"));
            SetChildTxt(bagCol, "BagSub", GameLocalization.T("Click [+Bar] as Fodder or [Target] to enhance", "กด [+แถบ] เพื่อใช้ย่อย หรือ [เป้าหมาย] เพื่อตีบวก"));
        }
    }

    private static void SetChildTxt(Transform root, string path, string text)
    {
        if (root == null) return;
        var tr = root.Find(path);
        if (tr == null) return;
        var t = tr.GetComponent<Text>();
        if (t != null) t.text = text;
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
        var seenCounts = new Dictionary<int, int>();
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
                continue;
            }
            seenCounts.TryGetValue(idx, out int used);
            int maxAllowed = CraftingCatalog.IsForgeCatalyst(fs.item) ? Mathf.Max(1, fs.quantity) : 1;
            if (used >= maxAllowed)
            {
                _fodderIndices.RemoveAt(i);
                continue;
            }
            seenCounts[idx] = used + 1;
        }
    }

    public void Refresh()
    {
        if (!_open || _inv == null) return;
        EnsureMysticForgeTabBuilt();
        SanitizeSelection();
        HideForgeTooltip();
        RefreshMysticForgeUI();

        if (_headerGoldText != null)
            _headerGoldText.text = $"{_inv.Gold:N0} G";
        if (_headerStatsText != null)
            _headerStatsText.text = GameLocalization.Tf(
                "Lv.{0}   •   Bag: {1}/{2}",
                "เลเวล {0}   •   กระเป๋า: {1}/{2}",
                _inv.Level, _inv.OccupiedBagSlotCount, _inv.Capacity);

        // 1. ปุ่มลัด Equipped 4 ช่อง
        EquipmentSlotType[] eqTypes = { EquipmentSlotType.Sword, EquipmentSlotType.Shield, EquipmentSlotType.Armor, EquipmentSlotType.Pants };
        string[] eqShort =
        {
            GameLocalization.T("WEAPON", "อาวุธ"),
            GameLocalization.T("SHIELD", "โล่"),
            GameLocalization.T("ARMOR", "เกราะ"),
            GameLocalization.T("GREAVES", "กางเกง")
        };
        for (int i = 0; i < 4; i++)
        {
            var eq = _inv.GetEquippedRef(eqTypes[i]);
            bool hasItem = eq != null && !eq.IsEmpty;
            int eqSlotIdx = hasItem ? _inv.FindSlotIndexByInstanceId(eq.instanceId) : -1;
            bool isSelectedTarget = hasItem && eqSlotIdx == _targetSlotIndex;

            if (_eqQuickIcons[i] != null)
            {
                if (hasItem)
                {
                    var item = eq.ResolveItem();
                    _eqQuickIcons[i].sprite = item != null ? HudIcons.GetForItem(item) : HudIcons.GetForEquipmentSlot(eqTypes[i]);
                    _eqQuickIcons[i].color = item != null ? HudIcons.GetIconTintColor(item) : Color.white;
                }
                else
                {
                    Sprite sil = GrimoireTheme.GetEmptyEquipmentSilhouette(eqTypes[i]);
                    _eqQuickIcons[i].sprite = sil != null ? sil : HudIcons.GetForEquipmentSlot(eqTypes[i]);
                    _eqQuickIcons[i].color = new Color(0.85f, 0.80f, 0.72f, 0.72f);
                }
            }

            if (_eqQuickTexts[i] != null)
            {
                if (hasItem)
                {
                    var item = eq.ResolveItem();
                    string enh = eq.enhancementLevel > 0 ? $" +{eq.enhancementLevel}" : "";
                    string prefix = isSelectedTarget ? "▶ " : "";
                    _eqQuickTexts[i].text = $"{prefix}{eqShort[i]}\n{(item != null ? ShortName(item.displayName, 14) : "")}{enh}";
                    _eqQuickTexts[i].color = isSelectedTarget ? GrimoireTheme.BrassGoldBright : (item != null ? GetDarkUiTierColor(item) : GrimoireTheme.WaxSealText);
                }
                else
                {
                    _eqQuickTexts[i].text = $"{eqShort[i]}\n{GameLocalization.T("(Empty)", "(ว่าง)")}";
                    _eqQuickTexts[i].color = UITheme.TextMuted;
                }
            }
        }

        // 2. ข้อมูลอุปกรณ์เป้าหมาย + หลอด Boost 5 ขีด
        var target = _targetSlotIndex >= 0 ? _inv.GetSlot(_targetSlotIndex) : null;
        bool hasTarget = target != null && !target.IsEmpty && target.item != null;
        bool isMax = hasTarget && target.enhancementLevel >= EnhancementSystem.MaxEnhancementLevel;
        _canForgeReady = false;

        if (!hasTarget)
        {
            UITheme.ApplySlicedStyle(_targetBorder, GrimoireTheme.BrassGoldDark);
            Sprite anvil = GrimoireTheme.GetRpgIcon("Icon_Anvil");
            _targetIcon.sprite = anvil != null ? anvil : HudIcons.GetSprite("empty");
            _targetIcon.color = new Color(0.70f, 0.62f, 0.52f, 0.65f);
            _targetTitleText.text = GameLocalization.T("No Target Selected", "ยังไม่ได้เลือกอุปกรณ์");
            _targetTitleText.color = GrimoireTheme.ParchmentMid;
            _targetSubtitleText.text = GameLocalization.T("Pick Equipped Gear above or [Target] in Bag", "เลือกอุปกรณ์ด้านบน หรือกด [เป้าหมาย] ในกระเป๋า");
            _statCompareText.text = GameLocalization.T("Select equipment to preview exact stat gains.", "เลือกอุปกรณ์เพื่อดูค่าสถานะที่จะเพิ่มขึ้น");
            _clearTargetBtn.interactable = false;

            SetTargetBoostBars(0f);
            _boostBarsLabel.text = GameLocalization.T("BOOST GAUGE:  0.00 / 5.00 BARS", "เกจเสริมโอกาส:  0.00 / 5.00 แถบ");
            _successRateLabel.text = GameLocalization.T("SUCCESS CHANCE:  —", "โอกาสสำเร็จ:  —");
            _successRateLabel.color = GrimoireTheme.ParchmentMid;
            _pityInfoLabel.text = GameLocalization.T("Select a target equipment item first.", "กรุณาเลือกอุปกรณ์เป้าหมายก่อน");
            _goldCostText.text = GameLocalization.T("Forge Cost:  —", "ค่าตีบวก:  —");
            _enhanceBtn.interactable = false;
            _enhanceBtnText.text = GameLocalization.T("SELECT TARGET EQUIPMENT", "เลือกอุปกรณ์ที่จะตีบวก");
            _enhanceBtnText.color = GrimoireTheme.ParchmentMid;
        }
        else
        {
            ItemData item = target.item;
            int curLvl = target.enhancementLevel;
            Color tierCol = GetDarkUiTierColor(item);
            UITheme.ApplySlicedStyle(_targetBorder, tierCol);
            _targetIcon.sprite = HudIcons.GetForItem(item);
            _targetIcon.color = HudIcons.GetIconTintColor(item);
            _targetTitleText.text = $"{item.displayName}  +{curLvl}";
            _targetTitleText.color = tierCol;
            string locStr = _inv.IsSlotEquipped(_targetSlotIndex)
                ? GameLocalization.T("Currently Equipped", "กำลังสวมใส่อยู่")
                : GameLocalization.T("In Bag", "อยู่ในกระเป๋า");
            _targetSubtitleText.text = $"[{GameLocalization.TierName(item.tier)}]  •  {locStr}";
            _clearTargetBtn.interactable = true;

            if (isMax)
            {
                _statCompareText.text = GameLocalization.Tf(
                    "MAXIMUM ENHANCEMENT (+{0}) REACHED!\n\nCurrent Stats:\n{1}",
                    "ตีบวกถึงระดับสูงสุด (+{0}) แล้ว!\n\nค่าสถานะปัจจุบัน:\n{1}",
                    EnhancementSystem.MaxEnhancementLevel, item.GetFormattedStatsSummary(curLvl));
                SetTargetBoostBars(EnhancementSystem.MaxBoostBars);
                int maxLv = EnhancementSystem.MaxEnhancementLevel;
                _boostBarsLabel.text = GameLocalization.Tf("BOOST GAUGE:  MAX (+{0})", "เกจเสริมโอกาส:  เต็มขั้น (+{0})", maxLv);
                _successRateLabel.text = GameLocalization.Tf("★ FULLY AWAKENED +{0}! ★", "★ ตีบวกปลุกพลังเต็มขั้น +{0} แล้ว! ★", maxLv);
                _successRateLabel.color = GrimoireTheme.BrassGoldBright;
                _pityInfoLabel.text = GameLocalization.T("This equipment has reached its maximum forge power.", "อุปกรณ์ชิ้นนี้มีพลังตีบวกสูงสุดแล้ว");
                _goldCostText.text = GameLocalization.T("Forge Cost:  MAX", "ค่าตีบวก:  สูงสุดแล้ว");
                _enhanceBtn.interactable = false;
                _enhanceBtnText.text = GameLocalization.Tf("MAXIMUM +{0} REACHED", "ถึงระดับสูงสุด +{0} แล้ว", maxLv);
                _enhanceBtnText.color = GrimoireTheme.BrassGoldBright;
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

                SetTargetBoostBars(boostBars);

                int finalPct = Mathf.RoundToInt(finalRate * 100f);
                int basePct = Mathf.RoundToInt(baseScaled * 100f);
                int pityPct = Mathf.RoundToInt(pityBonus * 100f);
                int maxPct = Mathf.RoundToInt(spec.successRate * 100f);
                int failPityGain = fodderSlots.Count > 0 ? EnhancementSystem.CalculatePityPointsGainOnFail(boostBars) : 0;

                _boostBarsLabel.text = GameLocalization.Tf(
                    "BOOST:  {0:0.00} / 5.00 BARS   (Max Rate: {1}%)",
                    "เสริมโอกาส:  {0:0.00} / 5.00 แถบ   (สูงสุด: {1}%)",
                    boostBars, maxPct);
                _successRateLabel.text = fodderSlots.Count > 0
                    ? GameLocalization.Tf("SUCCESS CHANCE:  {0}%", "โอกาสสำเร็จ:  {0}%", finalPct)
                    : GameLocalization.T("ADD 1–5 FODDER TO FILL", "ใส่ของย่อย 1–5 ชิ้นเพื่อเติมเกจ");
                _successRateLabel.color = fodderSlots.Count == 0
                    ? GrimoireTheme.ParchmentLight
                    : (finalPct >= 75 ? ForgeEmerald : (finalPct >= 45 ? GrimoireTheme.BrassGoldBright : ForgeAmber));

                int catBonusPct = Mathf.Max(0, finalPct - (basePct + pityPct));
                _pityInfoLabel.text = fodderSlots.Count > 0
                    ? (catBonusPct > 0
                        ? GameLocalization.Tf("Base: {0}% + Pity: +{1}% + Catalyst: +{2}%  •  Fail: +{3}%", "พื้นฐาน: {0}% + สะสม: +{1}% + หินเสริม: +{2}%  •  พลาด +{3}%", basePct, pityPct, catBonusPct, failPityGain)
                        : GameLocalization.Tf("Base ({0:0.00}B): {1}%  +  Pity: +{2}%  •  On Fail: +{3}% Pity", "พื้นฐาน ({0:0.00}): {1}%  +  แต้มสะสม: +{2}%  •  พลาดได้ +{3}%", boostBars, basePct, pityPct, failPityGain))
                    : GameLocalization.Tf("Saved Pity: +{0}% / +60%  •  Safe Forge (No Downgrade)", "แต้มสะสม: +{0}% / +60%  •  ปลอดภัย (ไม่ลดขั้น)", pityPct);

                bool enoughGold = _inv.Gold >= spec.goldCost;
                _goldCostText.text = GameLocalization.Tf(
                    "Forge Cost:  {0:N0} Gold   (Have {1:N0} G)",
                    "ค่าตีบวก:  {0:N0} ทอง   (มีอยู่ {1:N0} G)",
                    spec.goldCost, _inv.Gold);
                _goldCostText.color = enoughGold ? GrimoireTheme.BrassGoldBright : MoltenCrimson;

                _canForgeReady = enoughGold && fodderSlots.Count >= EnhancementSystem.MinFodderSlots;
                _enhanceBtn.interactable = _canForgeReady;
                _enhanceBtnText.text = !enoughGold
                    ? GameLocalization.Tf("NEED {0:N0} GOLD", "ต้องการ {0:N0} ทอง", spec.goldCost)
                    : (fodderSlots.Count == 0
                        ? GameLocalization.T("ATTACH 1–5 FODDER ITEMS", "ใส่ของย่อย 1–5 ชิ้นก่อนตีบวก")
                        : GameLocalization.Tf("FORGE  +{0} → +{1}   ({2}%)", "ตีบวก  +{0} → +{1}   ({2}%)", curLvl, curLvl + 1, finalPct));
                _enhanceBtnText.color = _canForgeReady ? GrimoireTheme.BrassGoldBright : GrimoireTheme.ParchmentMid;
            }
        }

        // 3. อัปเดตช่อง Fodder 5 ช่อง (โชว์ไอคอนจริง + กรอบ Rarity + ค่า +Bar)
        Sprite ingotSp = GrimoireTheme.GetRpgIcon("Icon_Ingot");
        for (int f = 0; f < EnhancementSystem.MaxFodderSlots; f++)
        {
            if (f < _fodderIndices.Count)
            {
                var fs = _inv.GetSlot(_fodderIndices[f]);
                if (fs != null && !fs.IsEmpty && fs.item != null && hasTarget)
                {
                    float contrib = EnhancementSystem.GetFodderBarContribution(target.item, fs);
                    Color c = ItemData.GetItemTierColor(fs.item);
                    UITheme.ApplySlicedStyle(_fodderBorders[f], c);

                    if (_fodderIcons[f] != null)
                    {
                        _fodderIcons[f].sprite = HudIcons.GetForItem(fs.item);
                        _fodderIcons[f].color = HudIcons.GetIconTintColor(fs.item);
                    }
                    if (_fodderBarTags[f] != null)
                    {
                        _fodderBarTags[f].text = $"+{contrib:0.00}";
                        _fodderBarTags[f].color = ForgeEmerald;
                    }
                    _fodderTexts[f].text = fs.enhancementLevel > 0 ? $"+{fs.enhancementLevel}" : "×";
                    _fodderTexts[f].color = GrimoireTheme.BrassGoldBright;
                    _fodderBtns[f].interactable = true;
                    continue;
                }
            }

            UITheme.ApplySlicedStyle(_fodderBorders[f], GrimoireTheme.BrassGoldDark);
            if (_fodderIcons[f] != null)
            {
                _fodderIcons[f].sprite = ingotSp != null ? ingotSp : HudIcons.GetSprite("empty");
                _fodderIcons[f].color = new Color(0.55f, 0.45f, 0.35f, 0.32f);
            }
            if (_fodderBarTags[f] != null)
            {
                _fodderBarTags[f].text = GameLocalization.Tf("Slot {0}", "ช่อง {0}", f + 1);
                _fodderBarTags[f].color = UITheme.TextMuted;
            }
            _fodderTexts[f].text = "";
            _fodderBtns[f].interactable = false;
        }

        if (_autoFillBtn != null) _autoFillBtn.interactable = hasTarget && !isMax;
        if (_clearFodderBtn != null) _clearFodderBtn.interactable = _fodderIndices.Count > 0;

        // 4. ไฮไลต์ปุ่ม Filter วงกลมและสร้างรายการเกียร์ฝั่งพาร์ชเมนต์ขวา
        for (int i = 0; i < _filterRings.Length; i++)
        {
            if (_filterRings[i] != null)
                _filterRings[i].color = (int)_gearFilter == i ? GrimoireTheme.BrassGoldBright : new Color(0.35f, 0.27f, 0.18f, 0.45f);
        }
        RebuildBagRows(target, hasTarget && !isMax);
    }

    private void SetTargetBoostBars(float boostBars)
    {
        _targetBoostBars = Mathf.Clamp(boostBars, 0f, EnhancementSystem.MaxBoostBars);
        ApplyFiveBarFillVisuals(_displayedBoostBars);
    }

    private void ApplyFiveBarFillVisuals(float boostBars)
    {
        float clamped = Mathf.Clamp(boostBars, 0f, EnhancementSystem.MaxBoostBars);
        Color barCol = clamped >= 4.99f
            ? ForgeEmerald
            : (clamped >= 3.0f ? GrimoireTheme.BrassGoldBright : ForgeAmber);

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

    private static bool MatchesForgeFilter(ItemData item, ForgeGearFilter filter)
    {
        if (filter == ForgeGearFilter.All || item == null) return true;
        if (CraftingCatalog.IsForgeCatalyst(item)) return false;
        EquipmentSlotType slot = item.GetEquipmentSlot();
        return filter switch
        {
            ForgeGearFilter.Weapons => slot == EquipmentSlotType.Sword,
            ForgeGearFilter.ArmorShield => slot == EquipmentSlotType.Armor || slot == EquipmentSlotType.Shield,
            ForgeGearFilter.Pants => slot == EquipmentSlotType.Pants,
            _ => true
        };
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
            if (s == null || s.IsEmpty || s.item == null) continue;
            bool isCatalyst = CraftingCatalog.IsForgeCatalyst(s.item);
            if (!s.item.IsEquippable && !isCatalyst) continue;
            if (!MatchesForgeFilter(s.item, _gearFilter)) continue;

            count++;
            int capturedIdx = i;
            bool isTarget = i == _targetSlotIndex;
            int attachedCount = CountAttachedOccurrences(i);
            bool isAttached = attachedCount > 0;
            Color tierCol = ItemData.GetItemTierColor(s.item);
            Color inkTier = GrimoireTheme.GetInkTierColor(s.item);

            Sprite marketRowSp = GrimoireTheme.GetMarketRowSprite(isTarget);
            bool hasMarketRow = marketRowSp != null;
            Color rowTint = hasMarketRow
                ? (isAttached ? new Color(0.84f, 1.0f, 0.84f, 1f) : Color.white)
                : (isAttached
                    ? new Color(0.84f, 0.96f, 0.84f, 0.98f)
                    : (isTarget ? new Color(1.00f, 0.94f, 0.78f, 0.98f) : Color.white));
            var rowBg = MakeImage(_bagListContent, $"BagGear_{i}", rowTint);
            GrimoireTheme.ApplySliced(rowBg, hasMarketRow ? marketRowSp : GrimoireTheme.GetParchmentInsetSprite(), rowTint);
            var le = rowBg.gameObject.AddComponent<LayoutElement>();
            le.preferredHeight = 64f;
            le.minHeight = 64f;
            _bagRows.Add(rowBg.gameObject);

            // Hover Tooltip เพื่อดูสเตตัสก่อนกดย่อย
            var hover = rowBg.gameObject.AddComponent<ForgeRowHoverRelay>();
            hover.owner = this;
            hover.slot = s;

            // ไอคอนพร้อมกรอบ MarketIconBox + ขอบสี Tier บาง
            Sprite mBoxSp = GrimoireTheme.GetMarketIconBoxSprite(isTarget || isAttached);
            var ib = MakeImage(rowBg.transform, "IconB", mBoxSp != null ? Color.white : tierCol);
            if (mBoxSp != null)
                GrimoireTheme.ApplySliced(ib, mBoxSp, Color.white);
            else
                UITheme.ApplySlicedStyle(ib, tierCol);
            ib.raycastTarget = false;
            Place(ib.rectTransform, 8f, 8f, 48f, 48f);

            var ibInner = MakeImage(ib.transform, "Bg", new Color(0.14f, 0.11f, 0.08f, 0.92f));
            UITheme.ApplySlicedStyle(ibInner, new Color(0.14f, 0.11f, 0.08f, 0.92f));
            ibInner.raycastTarget = false;
            FillWithPadding(ibInner.rectTransform, mBoxSp != null ? 5f : 2.5f);

            var ii = MakeImage(ibInner.transform, "Icon", HudIcons.GetIconTintColor(s.item));
            ii.sprite = HudIcons.GetForItem(s.item);
            ii.preserveAspect = true;
            ii.raycastTarget = false;
            FillWithPadding(ii.rectTransform, 1.5f);

            Color nameCol = hasMarketRow
                ? (tierCol == Color.white ? GrimoireTheme.ParchmentLight : Color.Lerp(tierCol, Color.white, 0.38f))
                : inkTier;
            Color subCol = hasMarketRow ? GrimoireTheme.ParchmentMid : GrimoireTheme.InkSecondary;

            string enhTag = s.enhancementLevel > 0 ? $" +{s.enhancementLevel}" : (s.quantity > 1 ? $" x{s.quantity}" : "");
            MakeLabel(rowBg.transform, "Name", $"{ShortName(s.item.displayName, 18)}{enhTag}", 12, FontStyle.Bold,
                TextAnchor.MiddleLeft, nameCol, 60f, 8f, 132f, 22f);

            string tierSub = isCatalyst
                ? GameLocalization.T("[Catalyst]", "[หินตีบวก]")
                : $"[{ItemData.GetTierDisplayName(s.item.tier)}]";
            if (canAttachFodder && !isTarget)
            {
                float contrib = EnhancementSystem.GetFodderBarContribution(target.item, s);
                string bonusTag = s.item.itemId == "sovereign_forge_catalyst" ? " +15%" : (s.item.itemId == "forge_catalyst" ? " +10%" : "");
                tierSub += $" +{contrib:0.00}B{bonusTag}";
            }
            MakeLabel(rowBg.transform, "Sub", tierSub, 11, FontStyle.Bold,
                TextAnchor.MiddleLeft, subCol, 60f, 34f, 132f, 20f);

            if (isTarget)
            {
                MakeLabel(rowBg.transform, "TargetTag", "★ TARGET", 12, FontStyle.Bold,
                    TextAnchor.MiddleCenter, hasMarketRow ? GrimoireTheme.BrassGoldBright : GrimoireTheme.InkCrimson, 194f, 16f, 136f, 32f);
            }
            else if (s.isLocked)
            {
                if (!isCatalyst)
                {
                    MakeWoodButton(rowBg.transform, "SetTarget", "Target", 194f, 16f, 60f, 32f, () => SelectTargetSlot(capturedIdx), out Text tTxt);
                    tTxt.fontSize = 10;
                }
                Sprite lockSp = GrimoireTheme.GetLockSprite(true);
                if (lockSp != null)
                {
                    var lockImg = MakeImage(rowBg.transform, "LockIcon", Color.white);
                    lockImg.sprite = lockSp;
                    lockImg.preserveAspect = true;
                    lockImg.raycastTarget = false;
                    Place(lockImg.rectTransform, 256f, 21f, 18f, 22f);
                }
                MakeLabel(rowBg.transform, "LockTag", "LOCKED", 10, FontStyle.Bold,
                    TextAnchor.MiddleCenter, hasMarketRow ? new Color(0.65f, 1f, 0.72f, 1f) : GrimoireTheme.InkCrimson, 272f, 16f, 62f, 32f);
            }
            else if (isCatalyst)
            {
                bool canAddMore = canAttachFodder && _fodderIndices.Count < EnhancementSystem.MaxFodderSlots && attachedCount < s.quantity;
                string addLbl = isAttached ? $"+1 ({attachedCount})" : "+Bar";
                var addBtn = MakeWoodButton(rowBg.transform, "ToggleFodder", addLbl, 194f, 16f, 72f, 32f, () => ToggleFodderSlot(capturedIdx), out Text aTxt);
                aTxt.fontSize = 10;
                aTxt.color = GrimoireTheme.BrassGoldBright;
                addBtn.interactable = canAddMore;

                if (isAttached)
                {
                    var remBtn = MakeWoodButton(rowBg.transform, "RemoveCatalyst", "-1", 270f, 16f, 64f, 32f, () =>
                    {
                        _fodderIndices.Remove(capturedIdx);
                        Refresh();
                    }, out Text rTxt);
                    rTxt.fontSize = 11;
                    rTxt.color = ForgeAmber;
                }
            }
            else
            {
                MakeWoodButton(rowBg.transform, "SetTarget", "Target", 194f, 16f, 46f, 32f, () => SelectTargetSlot(capturedIdx), out Text tTxt);
                tTxt.fontSize = 10;

                bool protectedEndgameTier = s.item.tier >= ItemTier.Mythic;
                string addLbl = isAttached ? "Remove" : "+Bar";
                var addBtn = MakeWoodButton(rowBg.transform, "ToggleFodder", addLbl, 242f, 16f, 46f, 32f, () => ToggleFodderSlot(capturedIdx), out Text aTxt);
                aTxt.fontSize = 10;
                aTxt.color = isAttached ? ForgeAmber : GrimoireTheme.BrassGoldBright;
                addBtn.interactable = !protectedEndgameTier && (canAttachFodder || isAttached);

                if (!isAttached && !protectedEndgameTier)
                {
                    var salvBtn = MakeWoodButton(rowBg.transform, "SalvageBtn", GameLocalization.T("Salv", "ย่อย"), 290f, 16f, 44f, 32f, () => OnSalvageBagSlot(capturedIdx), out Text sTxt);
                    sTxt.fontSize = 10;
                    sTxt.color = new Color(0.95f, 0.78f, 0.42f, 1f);
                }
            }
        }

        if (count == 0)
        {
            var emptyBg = MakeImage(_bagListContent, "NoSpareGear", GrimoireTheme.ParchmentSlotEmpty);
            emptyBg.raycastTarget = false;
            var le = emptyBg.gameObject.AddComponent<LayoutElement>();
            le.preferredHeight = 82f;
            _bagRows.Add(emptyBg.gameObject);
            MakeLabel(emptyBg.transform, "Txt",
                "No spare equipment matches this filter.\nHunt Monster Camps/Bosses or buy gear from Town Merchant!",
                12, FontStyle.Italic, TextAnchor.MiddleCenter, GrimoireTheme.InkSecondary, 10f, 8f, 328f, 64f);
        }
    }

    private void OnSalvageBagSlot(int slotIndex)
    {
        if (_inv == null) return;
        var s = _inv.GetSlot(slotIndex);
        if (s == null || s.IsEmpty || s.item == null) return;

        ItemData salvagedItem = s.item;
        int salvagedEnh = s.enhancementLevel;
        string salvagedDisplay = salvagedEnh > 0 ? $"{salvagedItem.displayName} +{salvagedEnh}" : salvagedItem.displayName;

        void ExecuteSalvage()
        {
            if (_inv == null) return;
            var res = _inv.TrySalvageSlot(slotIndex);
            GameAudioManager.Play(res.succeeded ? GameSfxCue.ShopSell : GameSfxCue.Warning);
            SetFeedback(res.message, res.succeeded ? ForgeEmerald : MoltenCrimson);
            if (res.succeeded)
            {
                EnhancementSystem.ComputeSalvageYield(salvagedItem, salvagedEnh, out int goldYield, out string catId, out int catQty);
                ItemData catItem = (!string.IsNullOrEmpty(catId) && catQty > 0) ? ItemRegistry.Get(catId) : null;
                ShowSalvageCenterBanner(salvagedDisplay, goldYield, catItem != null ? catItem.displayName : null, catQty);
                PlayerStatusHud.Instance?.ShowToast(res.message, ForgeEmerald, 2.8f);
            }
            SanitizeSelection();
            Refresh();
        }

        if (s.item.tier >= ItemTier.Rare || s.enhancementLevel > 0)
        {
            GrimoireConfirmModalUI.Show(
                GameLocalization.T("SALVAGE VALUABLE GEAR?", "ยืนยันการย่อยอุปกรณ์หายาก?"),
                GameLocalization.Tf("Dismantle {0} permanently into Gold & Forge Catalyst?", "ย่อย {0} ทิ้งถาวรเพื่อแลก Gold และหินตีบวกหรือไม่?", s.item.displayName),
                GameLocalization.T("SALVAGE", "ยืนยันย่อย"),
                GameLocalization.T("CANCEL", "ยกเลิก"),
                ExecuteSalvage,
                isDanger: true);
            return;
        }
        ExecuteSalvage();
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
                ? $"Move Speed :  +{spd0:0.00} → +{spd1:0.00}  (+{d:0.00})"
                : $"Move Speed :  +{spd0:0.00}");
        }

        return lines.Count > 0 ? string.Join("\n", lines) : "No primary stat changes.";
    }

    private static string FormatLine(string label, int cur, int next)
    {
        int delta = next - cur;
        return delta > 0
            ? $"{label} :  +{cur} → +{next}  (+{delta})"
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
        var bg = MakeImage(parent, name, new Color(0.76f, 0.66f, 0.48f, 0.55f));
        GrimoireTheme.ApplySliced(bg, GrimoireTheme.GetWoodFrameSprite(), new Color(0.86f, 0.77f, 0.60f, 0.85f));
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
        vlg.padding = new RectOffset(2, 2, 2, 6);
        vlg.childControlWidth = true;
        vlg.childControlHeight = false;
        vlg.childForceExpandWidth = true;
        vlg.childForceExpandHeight = false;

        content.GetComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;

        scroll.content = crt;
        return content.transform;
    }

    private static void MakeGoldDivider(Transform parent, float x, float y, float w)
    {
        var div = MakeImage(parent, "GoldDivider", Color.white);
        Sprite goldDiv = GrimoireTheme.GetDividerGoldSprite();
        div.sprite = goldDiv != null ? goldDiv : GrimoireTheme.GetParchmentDividerSprite();
        div.raycastTarget = false;
        Place(div.rectTransform, x, y, w, goldDiv != null ? 14f : 3f);
    }

    private Button MakeWoodButton(Transform parent, string name, string text, float x, float y, float w, float h,
        UnityEngine.Events.UnityAction onClick, out Text label)
    {
        var bg = MakeImage(parent, name, Color.white);
        Place(bg.rectTransform, x, y, w, h);
        var btn = bg.gameObject.AddComponent<Button>();
        GrimoireTheme.ApplySpriteSwapWoodButton(btn, bg);
        btn.onClick.AddListener(onClick);
        label = MakeLabel(bg.transform, "Label", text, 12, FontStyle.Bold, TextAnchor.MiddleCenter,
            GrimoireTheme.WaxSealText, 4f, 0f, w - 8f, h);
        UITheme.AddShadow(label.gameObject, 1f);
        return btn;
    }

    private static Image MakeImage(Transform parent, string name, Color color)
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
        if (EventSystem.current != null || FindAnyObjectByType<EventSystem>() != null) return;
        var es = new GameObject("EventSystem");
        es.AddComponent<EventSystem>();
        var module = es.AddComponent<InputSystemUIInputModule>();
        module.AssignDefaultActions();
    }

    private class ForgeRowHoverRelay : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
    {
        public BlacksmithPanelUI owner;
        public InventorySlot slot;
        public void OnPointerEnter(PointerEventData eventData) => owner?.ShowForgeTooltip(slot, eventData.position);
        public void OnPointerExit(PointerEventData eventData) => owner?.HideForgeTooltip();
    }
}
