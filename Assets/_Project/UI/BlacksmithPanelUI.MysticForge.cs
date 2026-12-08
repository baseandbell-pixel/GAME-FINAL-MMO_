using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// แท็บ "หลอมระดับลึกลับ (Mystic Forge)" ในหน้าต่างร้านตีบวก (BlacksmithPanelUI):
///   - ใช้ธีม Studio Grimoire เข้าชุดกับร้านตีดาบ 100% (ปกไม้, พาร์ชเมนต์, กรอบ Rarity, ปุ่มไม้ SpriteSwap)
///   - กรองดูได้ทั้ง [ทั้งหมด (16)] / [เซตแสง (8)] / [เซตมืด (8)]
///   - เงื่อนไขหลอมทุกชิ้น: เงิน 50,000 G + แร่แสง/แร่มืด 20 ชิ้น + อุปกรณ์ Mythic แดงต้นทาง 1 ชิ้น
///   - สืบทอดระดับตีบวก (+N) จากอุปกรณ์ Mythic แดงให้อัตโนมัติ!
/// </summary>
public partial class BlacksmithPanelUI
{
    private enum BlacksmithPageTab { Enhance = 0, MysticForge = 1 }
    private enum MysticSetFilter { All = 0, Light = 1, Dark = 2 }

    private static readonly Color MysticCyan = new Color(0.28f, 0.96f, 0.94f, 1f);
    private static readonly Color LightGold = new Color(1.00f, 0.92f, 0.56f, 1f);
    private static readonly Color DarkViolet = new Color(0.76f, 0.46f, 1.00f, 1f);

    private bool _mysticTabBuilt;
    private BlacksmithPageTab _activePageTab = BlacksmithPageTab.Enhance;
    private MysticSetFilter _mysticFilter = MysticSetFilter.All;
    private int _selectedMysticIndex;

    private Button _tabEnhanceBtn;
    private Image _tabEnhanceBg;
    private Text _tabEnhanceTxt;
    private Button _tabMysticBtn;
    private Image _tabMysticBg;
    private Text _tabMysticTxt;

    private readonly List<GameObject> _enhanceColumnObjects = new List<GameObject>(4);
    private GameObject _mysticPageRoot;
    private RectTransform _mysticListContent;
    private readonly List<GameObject> _mysticRowPool = new List<GameObject>(16);

    private readonly Button[] _mysticFilterBtns = new Button[3];
    private readonly Image[] _mysticFilterBgs = new Image[3];
    private readonly Text[] _mysticFilterTxts = new Text[3];
    private Text _mysticListTitleText;
    private Text _mysticReqHeadText;
    private Text _mysticOreHintText;
    private Text _mysticOreSummaryText;

    private Image _mysticPreviewFrame;
    private Image _mysticPreviewIcon;
    private Text _mysticPreviewTitle;
    private Text _mysticPreviewBadge;
    private Text _mysticPreviewStats;
    private Text _mysticPreviewSetBonus;

    private readonly Image[] _mysticReqFrames = new Image[3];
    private readonly Image[] _mysticReqIcons = new Image[3];
    private readonly Text[] _mysticReqTitles = new Text[3];
    private readonly Text[] _mysticReqCounts = new Text[3];

    private Button _mysticCraftBtn;
    private Image _mysticCraftBtnBg;
    private Text _mysticCraftBtnTxt;
    private Text _mysticFeedbackText;

    private void EnsureMysticForgeTabBuilt()
    {
        if (_mysticTabBuilt || _forgeFrameRoot == null) return;

        Transform inner = _forgeFrameRoot.transform.Find("ForgeLeatherInner");
        if (inner == null) return;
        Transform header = inner.Find("HeaderBar");
        if (header == null) return;

        _mysticTabBuilt = true;
        _enhanceColumnObjects.Clear();
        string[] enhanceNames = { "TargetColumn", "ForgeColumn", "BagParchmentColumn" };
        for (int i = 0; i < enhanceNames.Length; i++)
        {
            Transform col = inner.Find(enhanceNames[i]);
            if (col != null) _enhanceColumnObjects.Add(col.gameObject);
        }

        // ย่อขนาดกรอบหัวข้อเดิมให้พอดีไม่ชนปุ่มแท็บ
        if (_titleText != null)
        {
            Place(_titleText.rectTransform, 102f, 10f, 326f, 40f);
            ApplyBestFit(_titleText, 11, 17);
        }
        if (_headerStatsText != null)
        {
            Place(_headerStatsText.rectTransform, 838f, 12f, 124f, 36f);
            ApplyBestFit(_headerStatsText, 9, 12);
        }

        // ปุ่มสลับ 2 แท็บบน HeaderBar: [ตีบวกอุปกรณ์] | [✦ หลอมระดับลึกลับ]
        _tabEnhanceBg = MakeImage(header, "TabEnhanceBtn", Color.white);
        Place(_tabEnhanceBg.rectTransform, 438f, 10f, 184f, 40f);
        _tabEnhanceBtn = _tabEnhanceBg.gameObject.AddComponent<Button>();
        GrimoireTheme.ApplySpriteSwapWoodButton(_tabEnhanceBtn, _tabEnhanceBg);
        _tabEnhanceTxt = MakeLabel(_tabEnhanceBg.transform, "Txt", "ตีบวกอุปกรณ์", 13, FontStyle.Bold,
            TextAnchor.MiddleCenter, GrimoireTheme.BrassGoldBright, 8f, 4f, 168f, 32f);
        ApplyBestFit(_tabEnhanceTxt, 9, 13);
        UITheme.AddOutline(_tabEnhanceTxt.gameObject);
        _tabEnhanceBtn.onClick.AddListener(() => SwitchBlacksmithPageTab(BlacksmithPageTab.Enhance));

        _tabMysticBg = MakeImage(header, "TabMysticBtn", Color.white);
        Place(_tabMysticBg.rectTransform, 630f, 10f, 200f, 40f);
        _tabMysticBtn = _tabMysticBg.gameObject.AddComponent<Button>();
        GrimoireTheme.ApplySpriteSwapWoodButton(_tabMysticBtn, _tabMysticBg);
        _tabMysticTxt = MakeLabel(_tabMysticBg.transform, "Txt", "✦ หลอมระดับลึกลับ", 13, FontStyle.Bold,
            TextAnchor.MiddleCenter, MysticCyan, 8f, 4f, 184f, 32f);
        ApplyBestFit(_tabMysticTxt, 9, 13);
        UITheme.AddOutline(_tabMysticTxt.gameObject);
        _tabMysticBtn.onClick.AddListener(() => SwitchBlacksmithPageTab(BlacksmithPageTab.MysticForge));

        BuildMysticForgePage(inner);
        ApplyActivePageVisibility();
    }

    private void SwitchBlacksmithPageTab(BlacksmithPageTab tab)
    {
        if (_activePageTab == tab) return;
        _activePageTab = tab;
        GameAudioManager.Play(GameSfxCue.UiClick);
        ApplyActivePageVisibility();
        Refresh();
    }

    private void ApplyActivePageVisibility()
    {
        bool isMystic = _activePageTab == BlacksmithPageTab.MysticForge;
        for (int i = 0; i < _enhanceColumnObjects.Count; i++)
        {
            if (_enhanceColumnObjects[i] != null)
                _enhanceColumnObjects[i].SetActive(!isMystic);
        }
        if (_mysticPageRoot != null)
            _mysticPageRoot.SetActive(isMystic);

        if (_tabEnhanceBg != null)
            _tabEnhanceBg.color = !isMystic ? new Color(1.00f, 0.92f, 0.72f, 1f) : new Color(0.68f, 0.64f, 0.60f, 0.92f);
        if (_tabMysticBg != null)
            _tabMysticBg.color = isMystic ? new Color(0.76f, 1.00f, 0.98f, 1f) : new Color(0.68f, 0.64f, 0.60f, 0.92f);
    }

    private void BuildMysticForgePage(Transform inner)
    {
        // พื้นที่เนื้อหาทั้งหมด: 1264 x 610 (ตำแหน่งเดียวกับ 3 คอลัมน์ตีบวก ไม่ล้นกรอบ 100%)
        var pageGo = new GameObject("MysticForgePage", typeof(RectTransform));
        pageGo.transform.SetParent(inner, false);
        Place((RectTransform)pageGo.transform, 14f, 72f, 1264f, 610f);
        _mysticPageRoot = pageGo;

        // ==================== ฝั่งซ้าย (470 x 610): รายการสูตรหลอมระดับลึกลับ ====================
        var leftFrame = MakeImage(pageGo.transform, "MysticListFrame", Color.white);
        GrimoireTheme.ApplySliced(leftFrame, GrimoireTheme.GetWoodFrameSprite(), new Color(0.92f, 0.88f, 0.84f, 0.98f));
        leftFrame.raycastTarget = false;
        Place(leftFrame.rectTransform, 0f, 0f, 470f, 610f);

        var leftInner = MakeImage(leftFrame.transform, "Inner", new Color(0.10f, 0.08f, 0.07f, 0.90f));
        leftInner.raycastTarget = false;
        FillWithPadding(leftInner.rectTransform, 10f);

        _mysticListTitleText = MakeLabel(leftInner.transform, "ListTitle",
            GameLocalization.T("✦ Mystic Forge Recipes (Light / Dark Sets)", "✦ รายการหลอมระดับลึกลับ (เซตแสง / เซตมืด)"), 14, FontStyle.Bold,
            TextAnchor.MiddleLeft, MysticCyan, 12f, 8f, 426f, 26f);
        ApplyBestFit(_mysticListTitleText, 10, 14);
        UITheme.AddOutline(_mysticListTitleText.gameObject);

        // แถบปุ่มกรอง 3 ปุ่ม: ทั้งหมด | เซตแสง | เซตมืด
        string[] filterLabels =
        {
            GameLocalization.T("All (16)", "ทั้งหมด (16)"),
            GameLocalization.T("Light Set (8)", "เซตแสง (8)"),
            GameLocalization.T("Dark Set (8)", "เซตมืด (8)")
        };
        Color[] filterCols = { GrimoireTheme.ParchmentLight, LightGold, DarkViolet };
        for (int f = 0; f < 3; f++)
        {
            int idx = f;
            var fBg = MakeImage(leftInner.transform, $"FilterBtn_{f}", Color.white);
            Place(fBg.rectTransform, 12f + f * 144f, 40f, 138f, 34f);
            var fBtn = fBg.gameObject.AddComponent<Button>();
            GrimoireTheme.ApplySpriteSwapWoodButton(fBtn, fBg);
            var fTxt = MakeLabel(fBg.transform, "Txt", filterLabels[f], 12, FontStyle.Bold,
                TextAnchor.MiddleCenter, filterCols[f], 6f, 3f, 126f, 28f);
            ApplyBestFit(fTxt, 8, 12);
            fBtn.onClick.AddListener(() =>
            {
                _mysticFilter = (MysticSetFilter)idx;
                _selectedMysticIndex = 0;
                GameAudioManager.Play(GameSfxCue.UiClick);
                RefreshMysticForgeUI();
            });
            _mysticFilterBtns[f] = fBtn;
            _mysticFilterBgs[f] = fBg;
            _mysticFilterTxts[f] = fTxt;
        }

        // แถบแสดงจำนวนแร่แสง & แร่มืดที่มีอยู่
        var oreBar = MakeImage(leftInner.transform, "OreSummaryBar", Color.white);
        GrimoireTheme.ApplySliced(oreBar, GrimoireTheme.GetTooltipDarkSprite(), Color.white);
        oreBar.raycastTarget = false;
        Place(oreBar.rectTransform, 12f, 80f, 426f, 32f);
        _mysticOreSummaryText = MakeLabel(oreBar.transform, "Txt", "", 12, FontStyle.Bold,
            TextAnchor.MiddleCenter, GrimoireTheme.ParchmentLight, 8f, 3f, 410f, 26f);
        ApplyBestFit(_mysticOreSummaryText, 8, 12);

        // รายการ ScrollView สูตรหลอม
        _mysticListContent = (RectTransform)BuildScrollList(leftInner.transform, "MysticRecipeScroll", 12f, 118f, 426f, 462f);

        // ==================== ฝั่งขวา (778 x 610): แท่นหลอมและเงื่อนไขวัตถุดิบ ====================
        var rightFrame = MakeImage(pageGo.transform, "MysticDetailFrame", Color.white);
        GrimoireTheme.ApplySliced(rightFrame, GrimoireTheme.GetWoodFrameSprite(), new Color(0.92f, 0.88f, 0.84f, 0.98f));
        rightFrame.raycastTarget = false;
        Place(rightFrame.rectTransform, 486f, 0f, 778f, 610f);

        var rightInner = MakeImage(rightFrame.transform, "Inner", new Color(0.11f, 0.08f, 0.065f, 0.92f));
        rightInner.raycastTarget = false;
        FillWithPadding(rightInner.rectTransform, 10f);

        // กล่องพรีวิวอุปกรณ์ระดับลึกลับ (ด้านบน)
        var previewBox = MakeImage(rightInner.transform, "PreviewCard", Color.white);
        GrimoireTheme.ApplySliced(previewBox, GrimoireTheme.GetTooltipDarkSprite(), Color.white);
        previewBox.raycastTarget = false;
        Place(previewBox.rectTransform, 14f, 12f, 730f, 210f);

        _mysticPreviewFrame = MakeImage(previewBox.transform, "IconFrame", Color.white);
        GrimoireTheme.ApplySliced(_mysticPreviewFrame, GrimoireTheme.GetSlotGoldSprite(), new Color(0.10f, 0.10f, 0.13f, 1f));
        _mysticPreviewFrame.raycastTarget = false;
        Place(_mysticPreviewFrame.rectTransform, 18f, 20f, 106f, 106f);

        var pIconBg = MakeImage(_mysticPreviewFrame.transform, "Bg", new Color(0.08f, 0.08f, 0.11f, 0.94f));
        pIconBg.raycastTarget = false;
        FillWithPadding(pIconBg.rectTransform, 8f);

        _mysticPreviewIcon = MakeImage(pIconBg.transform, "Icon", Color.white);
        _mysticPreviewIcon.preserveAspect = true;
        _mysticPreviewIcon.raycastTarget = false;
        FillWithPadding(_mysticPreviewIcon.rectTransform, 6f);

        _mysticPreviewTitle = MakeLabel(previewBox.transform, "Title", "", 18, FontStyle.Bold,
            TextAnchor.MiddleLeft, LightGold, 138f, 18f, 574f, 34f);
        ApplyBestFit(_mysticPreviewTitle, 12, 18);
        UITheme.AddOutline(_mysticPreviewTitle.gameObject);

        _mysticPreviewBadge = MakeLabel(previewBox.transform, "Badge", "", 12, FontStyle.Bold,
            TextAnchor.MiddleLeft, MysticCyan, 138f, 52f, 574f, 24f);
        ApplyBestFit(_mysticPreviewBadge, 9, 12);

        _mysticPreviewStats = MakeLabel(previewBox.transform, "Stats", "", 13, FontStyle.Bold,
            TextAnchor.UpperLeft, GrimoireTheme.ParchmentLight, 138f, 80f, 574f, 52f);
        ApplyBestFit(_mysticPreviewStats, 9, 13);

        // กล่องโบนัสเซต (พาร์ชเมนต์ด้านล่างของ PreviewCard)
        var setBox = MakeImage(previewBox.transform, "SetBonusStrip", Color.white);
        GrimoireTheme.ApplySliced(setBox, GrimoireTheme.GetParchmentInsetSprite(), new Color(0.96f, 0.93f, 0.86f, 0.96f));
        setBox.raycastTarget = false;
        Place(setBox.rectTransform, 18f, 138f, 694f, 58f);
        _mysticPreviewSetBonus = MakeLabel(setBox.transform, "Txt", "", 11, FontStyle.Bold,
            TextAnchor.MiddleCenter, GrimoireTheme.InkPrimary, 12f, 5f, 670f, 48f);
        ApplyBestFit(_mysticPreviewSetBonus, 8, 11);

        // หัวข้อวัตถุดิบที่ต้องใช้ (3 ช่องเรียงแนวนอนสมดุล)
        _mysticReqHeadText = MakeLabel(rightInner.transform, "ReqHead",
            GameLocalization.T(
                "Required Materials for Mystic Ascension (Enhancement +N transfers automatically)",
                "วัตถุดิบที่ต้องใช้ในการหลอมขึ้นระดับลึกลับ (สืบทอดระดับตีบวก +N ให้อัตโนมัติ)"), 13, FontStyle.Bold,
            TextAnchor.MiddleLeft, GrimoireTheme.BrassGoldBright, 16f, 232f, 726f, 26f);
        ApplyBestFit(_mysticReqHeadText, 9, 13);

        for (int r = 0; r < 3; r++)
        {
            float rx = 14f + r * 248f;
            var card = MakeImage(rightInner.transform, $"ReqCard_{r}", Color.white);
            GrimoireTheme.ApplySliced(card, GrimoireTheme.GetWoodCardDarkSprite(), Color.white);
            card.raycastTarget = false;
            Place(card.rectTransform, rx, 264f, 234f, 174f);

            var rFrame = MakeImage(card.transform, "SlotFrame", Color.white);
            GrimoireTheme.ApplySliced(rFrame, GrimoireTheme.GetSlotGoldSprite(), GrimoireTheme.BrassGold);
            rFrame.raycastTarget = false;
            Place(rFrame.rectTransform, 79f, 16f, 76f, 76f);

            var rBg = MakeImage(rFrame.transform, "Bg", new Color(0.08f, 0.07f, 0.06f, 0.94f));
            rBg.raycastTarget = false;
            FillWithPadding(rBg.rectTransform, 6f);

            var rIcon = MakeImage(rBg.transform, "Icon", Color.white);
            rIcon.preserveAspect = true;
            rIcon.raycastTarget = false;
            FillWithPadding(rIcon.rectTransform, 5f);

            var rTitle = MakeLabel(card.transform, "Title", "", 12, FontStyle.Bold,
                TextAnchor.MiddleCenter, GrimoireTheme.ParchmentLight, 12f, 98f, 210f, 34f);
            ApplyBestFit(rTitle, 8, 12);

            var rCount = MakeLabel(card.transform, "Count", "", 12, FontStyle.Bold,
                TextAnchor.MiddleCenter, ForgeEmerald, 12f, 134f, 210f, 28f);
            ApplyBestFit(rCount, 8, 12);

            _mysticReqFrames[r] = rFrame;
            _mysticReqIcons[r] = rIcon;
            _mysticReqTitles[r] = rTitle;
            _mysticReqCounts[r] = rCount;
        }

        // คำอธิบายแหล่งหาแร่
        _mysticOreHintText = MakeLabel(rightInner.transform, "OreSourceHint",
            GameLocalization.T(
                "• Light / Dark Ore: 5% drop from Heroic / Mythic+ Boss Chests  •  Source Mythic gear must be in bag (unequip first)",
                "• แร่แสง / แร่มืด ดรอป 5% จากหีบบอสระดับยากขึ้นไป (Heroic / Mythic+)  •  อุปกรณ์ Mythic แดงต้นทางต้องอยู่ในกระเป๋า (ถอดสวมใส่ก่อนหลอม)"),
            11, FontStyle.Italic, TextAnchor.MiddleCenter, GrimoireTheme.ParchmentMid, 16f, 446f, 726f, 26f);
        ApplyBestFit(_mysticOreHintText, 8, 11);

        // ปุ่มหลอมหลักขนาดใหญ่ (Wood + Gold Frame)
        var btnFrame = MakeImage(rightInner.transform, "CraftBtnGoldFrame", Color.white);
        GrimoireTheme.ApplySliced(btnFrame, GrimoireTheme.GetSlotGoldSprite(), MysticCyan);
        btnFrame.raycastTarget = false;
        Place(btnFrame.rectTransform, 144f, 480f, 470f, 66f);

        _mysticCraftBtnBg = MakeImage(btnFrame.transform, "CraftMysticBtn", Color.white);
        FillWithPadding(_mysticCraftBtnBg.rectTransform, 5f);
        _mysticCraftBtn = _mysticCraftBtnBg.gameObject.AddComponent<Button>();
        GrimoireTheme.ApplySpriteSwapWoodButton(_mysticCraftBtn, _mysticCraftBtnBg);
        _mysticCraftBtnTxt = MakeLabel(_mysticCraftBtnBg.transform, "Txt", "✦ หลอมเป็นระดับลึกลับ (50,000 G)", 15, FontStyle.Bold,
            TextAnchor.MiddleCenter, MysticCyan, 12f, 6f, 436f, 44f);
        ApplyBestFit(_mysticCraftBtnTxt, 10, 15);
        UITheme.AddOutline(_mysticCraftBtnTxt.gameObject);
        _mysticCraftBtn.onClick.AddListener(OnClickCraftMysticItem);

        _mysticFeedbackText = MakeLabel(rightInner.transform, "Feedback", "", 12, FontStyle.Bold,
            TextAnchor.MiddleCenter, ForgeEmerald, 16f, 552f, 726f, 28f);
        ApplyBestFit(_mysticFeedbackText, 9, 12);
    }

    private List<CraftingRecipe> GetFilteredMysticRecipes()
    {
        var list = new List<CraftingRecipe>(16);
        var all = CraftingCatalog.MysticRecipes;
        for (int i = 0; i < all.Count; i++)
        {
            var r = all[i];
            if (r == null) continue;
            if (_mysticFilter == MysticSetFilter.Light && r.isDarkMysticSet) continue;
            if (_mysticFilter == MysticSetFilter.Dark && !r.isDarkMysticSet) continue;
            list.Add(r);
        }
        return list;
    }

    private void RefreshMysticForgeUI()
    {
        if (!_mysticTabBuilt || _inv == null) return;

        // อัปเดตป้ายภาษาบนแท็บ
        if (_tabEnhanceTxt != null)
            _tabEnhanceTxt.text = GameLocalization.T("Enhance Gear", "ตีบวกอุปกรณ์");
        if (_tabMysticTxt != null)
            _tabMysticTxt.text = GameLocalization.T("✦ Mystic Forge", "✦ หลอมระดับลึกลับ");

        if (_activePageTab != BlacksmithPageTab.MysticForge) return;

        if (_mysticListTitleText != null)
            _mysticListTitleText.text = GameLocalization.T("✦ Mystic Forge Recipes (Light / Dark Sets)", "✦ รายการหลอมระดับลึกลับ (เซตแสง / เซตมืด)");
        if (_mysticFilterTxts[0] != null)
            _mysticFilterTxts[0].text = GameLocalization.T("All (16)", "ทั้งหมด (16)");
        if (_mysticFilterTxts[1] != null)
            _mysticFilterTxts[1].text = GameLocalization.T("Light Set (8)", "เซตแสง (8)");
        if (_mysticFilterTxts[2] != null)
            _mysticFilterTxts[2].text = GameLocalization.T("Dark Set (8)", "เซตมืด (8)");
        if (_mysticReqHeadText != null)
            _mysticReqHeadText.text = GameLocalization.T(
                "Required Materials for Mystic Ascension (Enhancement +N transfers automatically)",
                "วัตถุดิบที่ต้องใช้ในการหลอมขึ้นระดับลึกลับ (สืบทอดระดับตีบวก +N ให้อัตโนมัติ)");
        if (_mysticOreHintText != null)
            _mysticOreHintText.text = GameLocalization.T(
                "• Light / Dark Ore: 5% drop from Heroic / Mythic+ Boss Chests  •  Source Mythic gear must be in bag (unequip first)",
                "• แร่แสง / แร่มืด ดรอป 5% จากหีบบอสระดับยากขึ้นไป (Heroic / Mythic+)  •  อุปกรณ์ Mythic แดงต้นทางต้องอยู่ในกระเป๋า (ถอดสวมใส่ก่อนหลอม)");

        int lightOres = _inv.CountAvailableItemById("ore_radiant_light");
        int darkOres = _inv.CountAvailableItemById("ore_abyssal_dark");
        int playerGold = PlayerCombat.Local != null && PlayerCombat.Local.IsSpawned ? PlayerCombat.Local.NetworkGold : 0;

        if (_mysticOreSummaryText != null)
        {
            _mysticOreSummaryText.text = GameLocalization.Tf(
                "<color=#FFF08A>Radiant Light Ore: {0}</color>   •   <color=#C480FF>Abyssal Dark Ore: {1}</color>",
                "<color=#FFF08A>แร่แสงลึกลับ: {0} ชิ้น</color>   •   <color=#C480FF>แร่มืดลึกลับ: {1} ชิ้น</color>",
                lightOres, darkOres);
        }

        for (int f = 0; f < 3; f++)
        {
            if (_mysticFilterBgs[f] != null)
                _mysticFilterBgs[f].color = (int)_mysticFilter == f ? Color.white : new Color(0.68f, 0.64f, 0.60f, 0.90f);
        }

        var recipes = GetFilteredMysticRecipes();
        if (recipes.Count == 0) return;
        _selectedMysticIndex = Mathf.Clamp(_selectedMysticIndex, 0, recipes.Count - 1);

        // เคลียร์แถวเก่าและสร้างรายการใหม่ให้เรียบร้อย
        for (int i = 0; i < _mysticRowPool.Count; i++)
        {
            if (_mysticRowPool[i] != null) Destroy(_mysticRowPool[i]);
        }
        _mysticRowPool.Clear();

        float rowH = 66f;
        for (int i = 0; i < recipes.Count; i++)
        {
            int idx = i;
            CraftingRecipe rec = recipes[i];
            ItemData outItem = rec.ResolveResultItem();
            bool selected = i == _selectedMysticIndex;
            bool canCraft = CanCraftMysticRecipeNow(rec, playerGold, out _, out _, out _);

            var rowBg = MakeImage(_mysticListContent, $"MysticRow_{i}", Color.white);
            GrimoireTheme.ApplySliced(rowBg,
                selected ? GrimoireTheme.GetSlotGoldSprite() : GrimoireTheme.GetParchmentInsetSprite(),
                selected ? new Color(1.00f, 0.96f, 0.86f, 1f) : new Color(0.92f, 0.88f, 0.80f, 0.94f));
            var rowLe = rowBg.gameObject.AddComponent<LayoutElement>();
            rowLe.minHeight = rowH;
            rowLe.preferredHeight = rowH;
            rowLe.flexibleWidth = 1f;
            rowBg.rectTransform.sizeDelta = new Vector2(400f, rowH);

            var btn = rowBg.gameObject.AddComponent<Button>();
            btn.onClick.AddListener(() =>
            {
                _selectedMysticIndex = idx;
                GameAudioManager.Play(GameSfxCue.UiClick);
                RefreshMysticForgeUI();
            });

            Color mysticFrameCol = rec.isDarkMysticSet ? new Color(0.10f, 0.10f, 0.13f, 1f) : ItemData.MysticLightOrange;
            var iconFrame = MakeImage(rowBg.transform, "IconFrame", mysticFrameCol);
            GrimoireTheme.ApplySliced(iconFrame, GrimoireTheme.GetSlotGoldSprite(), mysticFrameCol);
            iconFrame.raycastTarget = false;
            Place(iconFrame.rectTransform, 10f, 9f, 48f, 48f);

            var iconBox = MakeImage(iconFrame.transform, "IconBg", new Color(0.10f, 0.08f, 0.08f, 0.92f));
            iconBox.raycastTarget = false;
            FillWithPadding(iconBox.rectTransform, 3f);

            var iconImg = MakeImage(iconBox.transform, "Icon", Color.white);
            iconImg.sprite = outItem != null ? HudIcons.GetForItem(outItem) : HudIcons.GetSprite("sword");
            iconImg.preserveAspect = true;
            iconImg.raycastTarget = false;
            FillWithPadding(iconImg.rectTransform, 3f);

            string titleStr = GameLocalization.T(rec.displayNameEn, rec.displayNameTh);
            var rTitle = MakeLabel(rowBg.transform, "Title", titleStr, 13, FontStyle.Bold,
                TextAnchor.MiddleLeft, GrimoireTheme.InkPrimary, 66f, 8f, 232f, 24f);
            ApplyBestFit(rTitle, 9, 13);

            string setTag = rec.isDarkMysticSet
                ? GameLocalization.T("Abyssal Dark Set", "เซตมืดลึกลับ")
                : GameLocalization.T("Radiant Light Set", "เซตแสงลึกลับ");
            var rSub = MakeLabel(rowBg.transform, "Sub", setTag, 10, FontStyle.Bold,
                TextAnchor.MiddleLeft, rec.isDarkMysticSet ? new Color(0.42f, 0.14f, 0.68f, 1f) : new Color(0.58f, 0.36f, 0.04f, 1f),
                66f, 34f, 220f, 22f);
            ApplyBestFit(rSub, 8, 10);

            string badgeStr = canCraft
                ? GameLocalization.T("READY ✓", "พร้อมหลอม ✓")
                : GameLocalization.T("Need Mats", "วัตถุดิบไม่พอ");
            var rStatus = MakeLabel(rowBg.transform, "Status", badgeStr, 11, FontStyle.Bold,
                TextAnchor.MiddleRight, canCraft ? new Color(0.08f, 0.52f, 0.24f, 1f) : new Color(0.56f, 0.20f, 0.16f, 1f),
                298f, 18f, 90f, 30f);
            ApplyBestFit(rStatus, 8, 11);

            _mysticRowPool.Add(rowBg.gameObject);
        }

        // อัปเดตฝั่งขวา (พรีวิว + 3 ช่องวัตถุดิบ + ปุ่มหลอม)
        CraftingRecipe sel = recipes[_selectedMysticIndex];
        ItemData resItem = sel.ResolveResultItem();
        bool ready = CanCraftMysticRecipeNow(sel, playerGold, out int haveMythic, out int haveOre, out bool goldOk);

        if (_mysticPreviewFrame != null)
            _mysticPreviewFrame.color = sel.isDarkMysticSet ? new Color(0.10f, 0.10f, 0.13f, 1f) : ItemData.MysticLightOrange;
        if (_mysticPreviewIcon != null)
            _mysticPreviewIcon.sprite = resItem != null ? HudIcons.GetForItem(resItem) : HudIcons.GetSprite("sword");
        if (_mysticPreviewTitle != null)
        {
            _mysticPreviewTitle.text = GameLocalization.T(sel.displayNameEn, sel.displayNameTh);
            _mysticPreviewTitle.color = sel.isDarkMysticSet ? DarkViolet : LightGold;
        }
        if (_mysticPreviewBadge != null)
        {
            _mysticPreviewBadge.text = sel.isDarkMysticSet
                ? GameLocalization.T("✦ MYSTIC TIER  •  ABYSSAL DARK SET", "✦ ระดับลึกลับ (MYSTIC)  •  เซตมืด")
                : GameLocalization.T("✦ MYSTIC TIER  •  RADIANT LIGHT SET", "✦ ระดับลึกลับ (MYSTIC)  •  เซตแสง");
        }
        if (_mysticPreviewStats != null && resItem != null)
            _mysticPreviewStats.text = resItem.GetFormattedStatsSummary(0);

        if (_mysticPreviewSetBonus != null)
        {
            _mysticPreviewSetBonus.text = sel.isDarkMysticSet
                ? GameLocalization.T(
                    "Abyssal Dark Set Bonus — (2/4): +38 ATK, +28 STA, +0.25 SPD  |  (4/4): +88 ATK, +340 HP, +55 STA, +16 DEF, +0.75 SPD",
                    "โบนัสเซตมืดลึกลับ — (2/4): +38 ATK, +28 STA, +0.25 SPD  |  (4/4): +88 ATK, +340 HP, +55 STA, +16 DEF, +0.75 SPD")
                : GameLocalization.T(
                    "Radiant Light Set Bonus — (2/4): +28 ATK, +260 HP, +12 DEF  |  (4/4): +65 ATK, +580 HP, +32 DEF, +25 STA, +0.55 SPD",
                    "โบนัสเซตแสงลึกลับ — (2/4): +28 ATK, +260 HP, +12 DEF  |  (4/4): +65 ATK, +580 HP, +32 DEF, +25 STA, +0.55 SPD");
        }

        // ช่องที่ 1: อุปกรณ์ Mythic แดงต้นทาง
        ItemData mythicSrc = sel.ingredients != null && sel.ingredients.Length > 0 ? ItemRegistry.Get(sel.ingredients[0].itemId) : null;
        if (_mysticReqFrames[0] != null) _mysticReqFrames[0].color = ItemData.GetTierColor(ItemTier.Mythic);
        if (_mysticReqIcons[0] != null) _mysticReqIcons[0].sprite = mythicSrc != null ? HudIcons.GetForItem(mythicSrc) : HudIcons.GetSprite("sword");
        if (_mysticReqTitles[0] != null) _mysticReqTitles[0].text = mythicSrc != null ? mythicSrc.displayName : "Mythic Gear";
        if (_mysticReqCounts[0] != null)
        {
            _mysticReqCounts[0].text = haveMythic >= 1
                ? GameLocalization.Tf("Owned: {0} / 1 ✓", "มีในกระเป๋า: {0} / 1 ✓", haveMythic)
                : GameLocalization.T("Missing (0 / 1)", "ขาด 1 ชิ้น (ถอดลงกระเป๋า)");
            _mysticReqCounts[0].color = haveMythic >= 1 ? ForgeEmerald : MoltenCrimson;
        }

        // ช่องที่ 2: แร่แสง / แร่มืด 20 ชิ้น
        ItemData oreItem = sel.ingredients != null && sel.ingredients.Length > 1 ? ItemRegistry.Get(sel.ingredients[1].itemId) : null;
        if (_mysticReqFrames[1] != null) _mysticReqFrames[1].color = sel.isDarkMysticSet ? new Color(0.10f, 0.10f, 0.13f, 1f) : ItemData.MysticLightOrange;
        if (_mysticReqIcons[1] != null) _mysticReqIcons[1].sprite = oreItem != null ? HudIcons.GetForItem(oreItem) : GrimoireTheme.GetRpgIcon("Icon_Ingot");
        if (_mysticReqTitles[1] != null) _mysticReqTitles[1].text = sel.isDarkMysticSet
            ? GameLocalization.T("Abyssal Dark Ore", "แร่มืดลึกลับ")
            : GameLocalization.T("Radiant Light Ore", "แร่แสงลึกลับ");
        if (_mysticReqCounts[1] != null)
        {
            _mysticReqCounts[1].text = $"{haveOre} / 20" + (haveOre >= 20 ? " ✓" : "");
            _mysticReqCounts[1].color = haveOre >= 20 ? ForgeEmerald : MoltenCrimson;
        }

        // ช่องที่ 3: เงิน 50,000 G
        if (_mysticReqFrames[2] != null) _mysticReqFrames[2].color = GrimoireTheme.BrassGoldBright;
        if (_mysticReqIcons[2] != null) _mysticReqIcons[2].sprite = GrimoireTheme.GetIconCoinGold() ?? HudIcons.GetSprite("circle");
        if (_mysticReqTitles[2] != null) _mysticReqTitles[2].text = GameLocalization.T("Forge Fee: 50,000 G", "ค่าหลอม: 50,000 G");
        if (_mysticReqCounts[2] != null)
        {
            _mysticReqCounts[2].text = $"{playerGold:N0} / {sel.goldCost:N0} G" + (goldOk ? " ✓" : "");
            _mysticReqCounts[2].color = goldOk ? ForgeEmerald : MoltenCrimson;
        }

        if (_mysticCraftBtn != null)
            _mysticCraftBtn.interactable = ready;
        if (_mysticCraftBtnTxt != null)
        {
            _mysticCraftBtnTxt.text = ready
                ? GameLocalization.Tf("✦ ASCEND TO MYSTIC ({0:N0} G)", "✦ หลอมขึ้นระดับลึกลับ ({0:N0} G)", sel.goldCost)
                : GameLocalization.T("REQUIREMENTS NOT MET", "วัตถุดิบหรือเงินยังไม่ครบ");
            _mysticCraftBtnTxt.color = ready ? MysticCyan : GrimoireTheme.ParchmentMid;
        }
    }

    private bool CanCraftMysticRecipeNow(CraftingRecipe rec, int playerGold, out int haveMythic, out int haveOre, out bool goldOk)
    {
        haveMythic = 0;
        haveOre = 0;
        goldOk = playerGold >= rec.goldCost;
        if (_inv == null || rec == null || rec.ingredients == null || rec.ingredients.Length < 2)
            return false;

        haveMythic = _inv.CountAvailableItemById(rec.ingredients[0].itemId);
        haveOre = _inv.CountAvailableItemById(rec.ingredients[1].itemId);
        return goldOk && haveMythic >= rec.ingredients[0].quantity && haveOre >= rec.ingredients[1].quantity;
    }

    private void OnClickCraftMysticItem()
    {
        if (_inv == null) return;
        var recipes = GetFilteredMysticRecipes();
        if (recipes.Count == 0) return;
        CraftingRecipe sel = recipes[Mathf.Clamp(_selectedMysticIndex, 0, recipes.Count - 1)];

        var res = _inv.TryCraftRecipe(sel.recipeId);
        if (res.succeeded)
        {
            GameAudioManager.Play(GameSfxCue.ForgeSuccess);
            if (_mysticFeedbackText != null)
            {
                _mysticFeedbackText.color = ForgeEmerald;
                _mysticFeedbackText.text = GameLocalization.Tf(
                    "✦ FORGED MYSTIC GEAR: {0}!",
                    "✦ หลอมสำเร็จ! ได้รับ {0} เข้ากระเป๋าแล้ว!",
                    GameLocalization.T(sel.displayNameEn, sel.displayNameTh));
            }
            PlayerStatusHud.Instance?.ShowToast(
                GameLocalization.Tf("✦ MYSTIC ASCENSION! Forged {0}!", "✦ หลอมระดับลึกลับสำเร็จ! ได้รับ {0}!", GameLocalization.T(sel.displayNameEn, sel.displayNameTh)),
                MysticCyan, 4.0f);
        }
        else
        {
            GameAudioManager.Play(GameSfxCue.ForgeFail);
            if (_mysticFeedbackText != null)
            {
                _mysticFeedbackText.color = MoltenCrimson;
                _mysticFeedbackText.text = res.message;
            }
        }
        Refresh();
    }

    private static void ApplyBestFit(Text t, int minSize, int maxSize)
    {
        if (t == null) return;
        t.resizeTextForBestFit = true;
        t.resizeTextMinSize = minSize;
        t.resizeTextMaxSize = maxSize;
    }
}
