using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>
/// แถบแสดงผลสกิลประจำตัวละคร Aurelia &amp; Elara แบบ 4-Way Diamond Cross Radial HUD มุมขวาล่างสไตล์ Action-RPG Dark Fantasy:
///   - ▲ บน (วงกลม + วงแหวนเกจ Radial 360°): เกจ Passive ประจำตัว (Aegis Valor / Astral Resonance 0..100) พร้อมไฟเรืองเมื่อ EMPOWERED!
///   - ◄ ซ้าย (เพชรเอียง 45°): สกิล [Q] (Crimson Cyclone / Astral Nova) พร้อม Cooldown Sweep, คูลดาวน์ตัวเลข และป้ายคีย์
///   - ► ขวา (เพชรเอียง 45°): สกิล [X] (Sovereign Breaker / Arcane Comet) พร้อม Cooldown Sweep, คูลดาวน์ตัวเลข และป้ายคีย์
///   - ▼ ล่าง (วงกลมสลักลาย): ช่อง Ultimate สำรองสำหรับอัปเดตในอนาคต (คงซิลลูเอต 4 ทิศสมมาตรโปร่งสวย)
/// คงฟิลด์ SerializeField เดิมไว้ครบเพื่อความเข้ากันได้ 100% กับ UI_AureliaSkillHUD.prefab
/// </summary>
[DisallowMultipleComponent]
public sealed class AureliaSkillHudUI : MonoBehaviour
{
    public static AureliaSkillHudUI Instance { get; private set; }

    [Header("Editable Unity Canvas References (Preserved for Prefab Compatibility)")]
    [SerializeField] private GameObject hudRoot;
    [SerializeField] private TMP_Text characterHeaderText;
    [SerializeField] private TMP_Text valorValueText;
    [SerializeField] private TMP_Text valorStateBadgeText;
    [SerializeField] private Image valorFillImage;
    [SerializeField] private Image panelBorderImage;

    [Header("Skill 1 Slot ([Q] Crimson Cyclone / Astral Nova)")]
    [SerializeField] private Image skill1BorderImage;
    [SerializeField] private Image skill1CooldownOverlay;
    [SerializeField] private TMP_Text skill1KeyText;
    [SerializeField] private TMP_Text skill1NameText;
    [SerializeField] private TMP_Text skill1CooldownText;
    [SerializeField] private TMP_Text skill1CostText;

    [Header("Skill 2 Slot ([X] Sovereign Breaker / Arcane Comet)")]
    [SerializeField] private Image skill2BorderImage;
    [SerializeField] private Image skill2CooldownOverlay;
    [SerializeField] private TMP_Text skill2KeyText;
    [SerializeField] private TMP_Text skill2NameText;
    [SerializeField] private TMP_Text skill2CooldownText;
    [SerializeField] private TMP_Text skill2CostText;

    // พาเล็ตสีสไตล์ Dark Fantasy Bronze & Elemental Glow
    private static readonly Color GoldBright = new Color(1.00f, 0.86f, 0.36f, 1f);
    private static readonly Color GoldAntique = new Color(0.78f, 0.64f, 0.36f, 0.94f);
    private static readonly Color BorderMuted = new Color(0.38f, 0.36f, 0.34f, 0.72f);
    private static readonly Color IvoryText = new Color(0.96f, 0.94f, 0.89f, 1f);
    private static readonly Color ValorCrimson = new Color(0.90f, 0.24f, 0.28f, 1f);
    private static readonly Color ValorAmber = new Color(0.98f, 0.62f, 0.16f, 1f);
    private static readonly Color ValorGold = new Color(1.00f, 0.86f, 0.28f, 1f);
    private static readonly Color ArcaneCyan = new Color(0.28f, 0.82f, 1.00f, 1f);
    private static readonly Color ArcaneViolet = new Color(0.70f, 0.44f, 1.00f, 1f);
    private static readonly Color ArcaneStarlight = new Color(0.88f, 0.82f, 1.00f, 1f);
    private static readonly Color StaminaReadyCol = new Color(0.60f, 0.90f, 1.00f, 0.94f);
    private static readonly Color StaminaLowCol = new Color(1.00f, 0.38f, 0.34f, 1f);

    private struct DiamondSkillNode
    {
        public Image empoweredGlow;
        public Image fillBg;
        public Image iconImg;
        public Image cdSweep;
        public Image borderImg;
        public Text cdText;
        public Outline keyOutline;
        public Text keyText;
        public Text costText;
    }

    private Font _font;
    private GameObject _clusterRoot;

    // ▲ Top Node (Passive Gauge Core)
    private Image _topEmpoweredHalo;
    private Image _topGaugeRing;
    private Image _topInnerBezel;
    private Image _topPassiveIcon;
    private Outline _topValPillOutline;
    private Text _topValText;
    private Text _topStateBadge;

    // ◄ Left Node ([Q]) & ► Right Node ([X]) & ▼ Bottom Guard/Parry Medallion ([F])
    private DiamondSkillNode _leftNode;
    private DiamondSkillNode _rightNode;
    private Image _guardBackImg;
    private Image _guardRingImg;
    private Image _guardGlyphImg;
    private Text _guardKeyText;

    // ◄▼ Skill 3 Tactical Medallion ([C] Solar Bastion / Astral Blink)
    private DiamondSkillNode _skill3Node;
    private int _lastCd3Tenths = -999;
    private int _lastCost3 = -1;

    // Hover Tooltip (ยึดมุมขวาล่างเหนือคลัสเตอร์ ไม่หลุดขอบจอ)
    private GameObject _tooltipObj;
    private RectTransform _tooltipRect;
    private Text _tooltipTitle;
    private Text _tooltipBody;
    private int _hoveredSkillIdx = -1;

    // State Cache (Zero-GC ใน Update)
    private CharacterIdentityId _lastHeroId = (CharacterIdentityId)255;
    private int _lastValorInt = -1;
    private int _lastStateHash = -1;
    private int _lastCd1Tenths = -999;
    private int _lastCd2Tenths = -999;
    private int _lastCost1 = -1;
    private int _lastCost2 = -1;

    // Procedural Sprites (ทำความสะอาดใน OnDestroy)
    private readonly List<Texture2D> _genTextures = new List<Texture2D>();
    private readonly List<Sprite> _genSprites = new List<Sprite>();
    private Sprite _solidWhiteSprite;
    private Sprite _radialGlowSprite;
    private Sprite _diamondFillSprite;
    private Sprite _diamondBorderSprite;

    public bool IsHudVisible => hudRoot != null && hudRoot.activeSelf;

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
        BuildDiamondCrossHud();
        if (hudRoot != null) hudRoot.SetActive(false);
    }

    private void OnDestroy()
    {
        GameLocalization.LanguageChanged -= OnLanguageChanged;
        CleanupGeneratedSprites();
        if (Instance == this) Instance = null;
    }

    private void OnLanguageChanged()
    {
        _lastStateHash = -1;
        _lastCd1Tenths = -999;
        _lastCd2Tenths = -999;
        _lastCd3Tenths = -999;
        if (_hoveredSkillIdx >= 0 && _tooltipObj != null && _tooltipObj.activeSelf)
            RefreshTooltipContent(_hoveredSkillIdx);
    }

    // ------------------------------------------------------------------ Build AAA Action-MMO Skill Dock (Uniform Upright Beveled Frames)

    private void BuildDiamondCrossHud()
    {
        if (hudRoot == null || _clusterRoot != null) return;

        // ซ่อนกรอบสี่เหลี่ยมแบบเก่าของ Prefab (ยังคง serialized refs เดิมไว้ 100%)
        for (int i = 0; i < hudRoot.transform.childCount; i++)
            hudRoot.transform.GetChild(i).gameObject.SetActive(false);

        var oldBg = hudRoot.GetComponent<Image>();
        if (oldBg != null) oldBg.enabled = false;

        // แถบสกิลสไตล์ MMO ค่ายใหญ่ (Lost Ark / BDO / FFXIV) ในธีม Grimoire Dark Bronze & Antique Gold
        var rootRt = hudRoot.GetComponent<RectTransform>();
        if (rootRt != null)
        {
            rootRt.anchorMin = rootRt.anchorMax = rootRt.pivot = new Vector2(1f, 0f);
            rootRt.anchoredPosition = new Vector2(-22f, 20f);
            rootRt.sizeDelta = new Vector2(326f, 158f);
        }

        BuildProceduralSprites();

        var clusterGo = new GameObject("MmoSkillDockCluster", typeof(RectTransform));
        clusterGo.transform.SetParent(hudRoot.transform, false);
        _clusterRoot = clusterGo;
        var crt = (RectTransform)clusterGo.transform;
        crt.anchorMin = crt.anchorMax = crt.pivot = new Vector2(0.5f, 0.5f);
        crt.anchoredPosition = Vector2.zero;
        crt.sizeDelta = new Vector2(326f, 158f);

        // 1. แผ่นฐาน Grimoire Dark Fantasy (ใช้ Sprite ขอบทองเหลืองวาดมือถ้ามี เพื่อความพรีเมียมเข้าชุดกับ Hotbar & Boss HUD)
        var dockPlate = MakeImage(crt, "MmoDockPlate", new Color(0.065f, 0.055f, 0.048f, 0.90f));
        Sprite grimoireFrame = GrimoireTheme.GetTooltipDarkSprite();
        if (grimoireFrame != null)
            GrimoireTheme.ApplySliced(dockPlate, grimoireFrame, new Color(0.92f, 0.86f, 0.78f, 0.94f));
        else
        {
            var dockOutline = dockPlate.gameObject.AddComponent<Outline>();
            dockOutline.effectColor = new Color(0.82f, 0.68f, 0.36f, 0.65f);
            dockOutline.effectDistance = new Vector2(1.4f, -1.4f);
        }
        dockPlate.raycastTarget = false;
        PlaceCenter(dockPlate.rectTransform, 0f, -8f, 322f, 134f);
        UITheme.AddShadow(dockPlate.gameObject, 4f);

        // เส้นคั่นทองบางระหว่างแถบเกจ Passive กับแถวสกิลทั้ง 4 ช่อง
        var midDivider = MakeImage(dockPlate.transform, "MidGoldDivider", new Color(0.86f, 0.72f, 0.38f, 0.32f));
        midDivider.raycastTarget = false;
        PlaceCenter(midDivider.rectTransform, 0f, 26f, 294f, 1.2f);

        // 2. TOP BAR: แถบเกจ Passive แนวนอน (Aegis Valor / Astral Resonance 0..100) + ไอคอน + ตัวเลข + ป้ายสถานะเหนือกรอบ
        BuildTopGaugeNode(crt);

        // 3. SKILL ROW (4 ช่องสี่เหลี่ยมตั้งตรงขอบทองสมมาตร): [Q]  [Z]  [F]  |  [X] ULT
        _leftNode = BuildMmoSkillSlot(crt, "SkillSlot_Q", new Vector2(-111f, -21f), 58f, "Q", 1, isUltimate: false);
        _skill3Node = BuildMmoSkillSlot(crt, "SkillSlot_Z", new Vector2(-39f, -21f), 58f, "Z", 4, isUltimate: false);
        BuildBottomUltimateSocket(crt); // ช่อง [F] Guard & Parry (X = +33, ขนาด 58x58 เท่ากันเป๊ะ!)
        _rightNode = BuildMmoSkillSlot(crt, "SkillSlot_X_Ult", new Vector2(108f, -19f), 62f, "X", 2, isUltimate: true);

        // 4. Hover Tooltip (ยึดมุมขวาล่างเหนือแถบสกิลพอดี ไม่ล้นขอบจอ)
        BuildSkillTooltip(hudRoot.transform.parent);
    }

    private void BuildTopGaugeNode(RectTransform parent)
    {
        var nodeGo = new GameObject("TopPassiveGaugeBar", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        nodeGo.transform.SetParent(parent, false);
        var nrt = (RectTransform)nodeGo.transform;
        PlaceCenter(nrt, 0f, 36f, 298f, 28f);
        var hitImg = nodeGo.GetComponent<Image>();
        hitImg.color = new Color(0f, 0f, 0f, 0.004f);
        hitImg.raycastTarget = true;
        AttachHoverRelay(nodeGo, 0);

        // แสงเรืองด้านหลังแถบเกจเมื่อ Empowered 100% หรือ Poise 50+
        _topEmpoweredHalo = MakeImage(nrt, "EmpoweredHalo", new Color(1f, 0.84f, 0.34f, 0f));
        _topEmpoweredHalo.sprite = _radialGlowSprite;
        _topEmpoweredHalo.raycastTarget = false;
        PlaceCenter(_topEmpoweredHalo.rectTransform, 0f, 0f, 314f, 52f);

        // กรอบไอคอน Passive ด้านซ้ายสุด (ทรงสี่เหลี่ยมตั้งตรง 28x28)
        var iconFrame = MakeImage(nrt, "PassiveIconFrame", new Color(0.06f, 0.052f, 0.046f, 0.96f));
        iconFrame.sprite = _diamondFillSprite;
        iconFrame.raycastTarget = false;
        PlaceCenter(iconFrame.rectTransform, -133f, 0f, 28f, 28f);
        _topInnerBezel = MakeImage(iconFrame.transform, "InnerBezel", GoldAntique);
        _topInnerBezel.sprite = _diamondBorderSprite;
        _topInnerBezel.raycastTarget = false;
        Stretch(_topInnerBezel.rectTransform, 0f);

        _topPassiveIcon = MakeImage(iconFrame.transform, "PassiveIcon", Color.white);
        _topPassiveIcon.preserveAspect = true;
        _topPassiveIcon.raycastTarget = false;
        PlaceCenter(_topPassiveIcon.rectTransform, 0f, 0f, 20f, 20f);

        // รางแถบเกจแนวนอนฝังร่องลึก (208x14)
        var trackImg = MakeImage(nrt, "GaugeTrack", new Color(0.07f, 0.06f, 0.055f, 0.98f));
        trackImg.sprite = _solidWhiteSprite;
        trackImg.raycastTarget = false;
        PlaceCenter(trackImg.rectTransform, -6f, 0f, 208f, 14f);
        var trackOutline = trackImg.gameObject.AddComponent<Outline>();
        trackOutline.effectColor = new Color(0.76f, 0.62f, 0.34f, 0.72f);
        trackOutline.effectDistance = new Vector2(1.1f, -1.1f);

        // แถบเติมสีเกจแนวนอน (ต้องใส่ _solidWhiteSprite เพื่อให้ Image.Type.Filled ตัดตาม fillAmount จริง 0..1!)
        _topGaugeRing = MakeImage(trackImg.transform, "GaugeFillBar", ValorCrimson);
        _topGaugeRing.sprite = _solidWhiteSprite;
        _topGaugeRing.type = Image.Type.Filled;
        _topGaugeRing.fillMethod = Image.FillMethod.Horizontal;
        _topGaugeRing.fillOrigin = (int)Image.OriginHorizontal.Left;
        _topGaugeRing.fillAmount = 0f;
        _topGaugeRing.raycastTarget = false;
        Stretch(_topGaugeRing.rectTransform, 1.5f);

        // แสงเงาสะท้อนบางๆ ด้านบนของหลอดเกจ (สไตล์หลอดเกจ MMO เงางาม)
        var glossStrip = MakeImage(trackImg.transform, "GaugeGloss", new Color(1f, 1f, 1f, 0.14f));
        glossStrip.raycastTarget = false;
        var grt = glossStrip.rectTransform;
        grt.anchorMin = new Vector2(0f, 0.54f);
        grt.anchorMax = new Vector2(1f, 0.92f);
        grt.offsetMin = new Vector2(2f, 0f);
        grt.offsetMax = new Vector2(-2f, 0f);

        // ขีดแบ่งครึ่ง 50% (Poise / Surge Milestone)
        var midTick = MakeImage(trackImg.transform, "MidTick50", new Color(1f, 0.92f, 0.64f, 0.78f));
        midTick.raycastTarget = false;
        PlaceCenter(midTick.rectTransform, 0f, 0f, 1.6f, 14f);

        // ป้ายตัวเลขค่าเกจ (0..100) ด้านขวาสุดของแถบเกจ
        var valPill = MakeImage(nrt, "ValuePill", new Color(0.055f, 0.048f, 0.042f, 0.96f));
        valPill.sprite = _solidWhiteSprite;
        valPill.raycastTarget = false;
        PlaceCenter(valPill.rectTransform, 126f, 0f, 38f, 18f);
        _topValPillOutline = valPill.gameObject.AddComponent<Outline>();
        _topValPillOutline.effectColor = GoldAntique;
        _topValPillOutline.effectDistance = new Vector2(1f, -1f);

        _topValText = MakeText(valPill.transform, "ValTxt", "0", 11, FontStyle.Bold, TextAnchor.MiddleCenter, IvoryText);
        Stretch(_topValText.rectTransform, 0f);

        // แถบสถานะเหนือแผ่นฐานชัดเจน (ยกพ้นขอบทองด้านบน +4px กันสระไทยชิดขอบ!)
        _topStateBadge = MakeText(nrt, "StateBadge", "", 11, FontStyle.Bold, TextAnchor.MiddleCenter, GoldBright);
        PlaceCenter(_topStateBadge.rectTransform, 0f, 35f, 290f, 18f);
        UITheme.AddOutline(_topStateBadge.gameObject);
    }

    private DiamondSkillNode BuildMmoSkillSlot(
        RectTransform parent,
        string name,
        Vector2 pos,
        float slotSize,
        string defaultKey,
        int skillIndex,
        bool isUltimate)
    {
        var nodeGo = new GameObject(name, typeof(RectTransform));
        nodeGo.transform.SetParent(parent, false);
        var nrt = (RectTransform)nodeGo.transform;
        PlaceCenter(nrt, pos.x, pos.y, slotSize + 8f, slotSize + 24f);

        // 1. แสงเรืองด้านหลังเมื่อ Empowered พร้อมใช้
        var glowImg = MakeImage(nrt, "EmpoweredGlow", new Color(1f, 0.84f, 0.34f, 0f));
        glowImg.sprite = _radialGlowSprite;
        glowImg.raycastTarget = false;
        float glowSz = isUltimate ? (slotSize + 34f) : (slotSize + 22f);
        PlaceCenter(glowImg.rectTransform, 0f, 2f, glowSz, glowSz);

        // 2. ช่องสี่เหลี่ยมตั้งตรงขอบมน + Mask คมกริบ
        var bodyGo = new GameObject("SlotBody", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Mask));
        bodyGo.transform.SetParent(nrt, false);
        var bodyImg = bodyGo.GetComponent<Image>();
        bodyImg.sprite = _diamondFillSprite;
        bodyImg.color = isUltimate
            ? new Color(0.15f, 0.10f, 0.075f, 0.96f)
            : new Color(0.085f, 0.075f, 0.068f, 0.95f);
        bodyImg.raycastTarget = true;
        bodyGo.GetComponent<Mask>().showMaskGraphic = true;
        var brt = (RectTransform)bodyGo.transform;
        PlaceCenter(brt, 0f, 2f, slotSize, slotSize);
        AttachHoverRelay(bodyGo, skillIndex);

        // 3. ไอคอนสกิลเต็มช่องคมชัดสดใส
        var iconImg = MakeImage(brt, "SkillIcon", Color.white);
        iconImg.preserveAspect = true;
        iconImg.raycastTarget = false;
        PlaceCenter(iconImg.rectTransform, 0f, 0f, slotSize - 8f, slotSize - 8f);

        // 4. Radial Cooldown Sweep (ต้องใส่ _solidWhiteSprite เพื่อให้ fillAmount ทำงานจริง และเริ่มปิดไว้เมื่อพร้อมใช้!)
        var cdImg = MakeImage(brt, "CooldownSweep", new Color(0.02f, 0.02f, 0.04f, 0.80f));
        cdImg.sprite = _solidWhiteSprite;
        cdImg.type = Image.Type.Filled;
        cdImg.fillMethod = Image.FillMethod.Radial360;
        cdImg.fillOrigin = (int)Image.Origin360.Top;
        cdImg.fillClockwise = true;
        cdImg.fillAmount = 0f;
        cdImg.enabled = false;
        cdImg.raycastTarget = false;
        Stretch(cdImg.rectTransform, 0f);

        // 5. กรอบโลหะสีทองสองชั้นตั้งตรง
        var borderImg = MakeImage(nrt, "SlotBorder", isUltimate ? GoldBright : GoldAntique);
        borderImg.sprite = _diamondBorderSprite;
        borderImg.raycastTarget = false;
        PlaceCenter(borderImg.rectTransform, 0f, 2f, slotSize + 3f, slotSize + 3f);

        // ป้าย ULT สีทองวางมุมขวาบนของช่อง [X] (ไม่ทับปุ่ม [X] มุมซ้ายล่าง และห่างจาก ValuePill ด้านบนอย่างสะอาด!)
        if (isUltimate)
        {
            var ultCrown = MakeImage(nrt, "UltimateCrownBadge", new Color(0.18f, 0.11f, 0.04f, 0.98f));
            ultCrown.sprite = _solidWhiteSprite;
            ultCrown.raycastTarget = false;
            PlaceCenter(ultCrown.rectTransform, (slotSize * 0.5f) - 13f, (slotSize * 0.5f) - 4f, 26f, 13f);
            var uOut = ultCrown.gameObject.AddComponent<Outline>();
            uOut.effectColor = GoldBright;
            uOut.effectDistance = new Vector2(1f, -1f);
            var uTxt = MakeText(ultCrown.transform, "UltLbl", "ULT", 8, FontStyle.Bold, TextAnchor.MiddleCenter, GoldBright);
            Stretch(uTxt.rectTransform, 0f);
        }

        // 6. ตัวเลขคูลดาวน์ตรงกลางช่อง
        var cdTxt = MakeText(nrt, "CooldownTxt", "", isUltimate ? 18 : 16, FontStyle.Bold, TextAnchor.MiddleCenter, IvoryText);
        PlaceCenter(cdTxt.rectTransform, 0f, 2f, slotSize, 26f);
        UITheme.AddOutline(cdTxt.gameObject);
        cdTxt.gameObject.SetActive(false);

        // 7. ป้ายคีย์ [Q] / [Z] / [X] ซุกมุมซ้ายล่างของช่อง (กว้าง 24px รองรับคีย์รีแมปอย่าง Ctrl/Tab/MB4)
        var keyPill = MakeImage(nrt, "KeyBadge", new Color(0.045f, 0.040f, 0.036f, 0.96f));
        keyPill.sprite = _solidWhiteSprite;
        keyPill.raycastTarget = false;
        PlaceCenter(keyPill.rectTransform, -(slotSize * 0.5f) + 12f, -(slotSize * 0.5f) + 10f, 24f, 16f);
        var keyOutline = keyPill.gameObject.AddComponent<Outline>();
        keyOutline.effectColor = isUltimate ? GoldBright : GoldAntique;
        keyOutline.effectDistance = new Vector2(1f, -1f);

        var keyTxt = MakeText(keyPill.transform, "KeyTxt", defaultKey, 10, FontStyle.Bold, TextAnchor.MiddleCenter, GoldBright);
        Stretch(keyTxt.rectTransform, 0f);

        // 8. ค่าร่ายสตามิน่าใต้ช่องเรียงแนวเดียวกันเป๊ะ (อยู่ในขอบแผ่นฐานพอดี ไม่ล้นออกด้านล่าง!)
        var costTxt = MakeText(nrt, "CostTxt", "", 10, FontStyle.Bold, TextAnchor.MiddleCenter, StaminaReadyCol);
        PlaceCenter(costTxt.rectTransform, 0f, -(slotSize * 0.5f) - 9f, 58f, 15f);
        UITheme.AddOutline(costTxt.gameObject);

        return new DiamondSkillNode
        {
            empoweredGlow = glowImg,
            fillBg = bodyImg,
            iconImg = iconImg,
            cdSweep = cdImg,
            borderImg = borderImg,
            cdText = cdTxt,
            keyOutline = keyOutline,
            keyText = keyTxt,
            costText = costTxt
        };
    }

    private void BuildBottomUltimateSocket(RectTransform parent)
    {
        // ช่อง [F] Guard & Perfect Parry ใช้กรอบสี่เหลี่ยมตั้งตรงขนาด 58x58 แนวเดียวกับ [Q] และ [Z] เป๊ะ!
        var sockGo = new GameObject("SkillSlot_F_Guard", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        sockGo.transform.SetParent(parent, false);
        var srt = (RectTransform)sockGo.transform;
        PlaceCenter(srt, 33f, -19f, 58f, 58f);

        _guardBackImg = sockGo.GetComponent<Image>();
        _guardBackImg.sprite = _diamondFillSprite;
        _guardBackImg.color = new Color(0.08f, 0.09f, 0.11f, 0.95f);
        _guardBackImg.raycastTarget = true;
        AttachHoverRelay(sockGo, 3);

        _guardRingImg = MakeImage(srt, "SocketBorder", GoldAntique);
        _guardRingImg.sprite = _diamondBorderSprite;
        _guardRingImg.raycastTarget = false;
        PlaceCenter(_guardRingImg.rectTransform, 0f, 0f, 61f, 61f);

        Sprite shieldSp = GrimoireTheme.GetRpgIcon("Icon_RoyalShield");
        if (shieldSp == null) shieldSp = GrimoireTheme.GetIconShield();
        _guardGlyphImg = MakeImage(srt, "GuardGlyph", new Color(0.92f, 0.95f, 1.00f, 0.96f));
        _guardGlyphImg.sprite = shieldSp;
        _guardGlyphImg.preserveAspect = true;
        _guardGlyphImg.raycastTarget = false;
        PlaceCenter(_guardGlyphImg.rectTransform, 0f, 0f, 44f, 44f);

        // ป้ายคีย์ [F] ซุกมุมซ้ายล่างแนวเดียวกับ [Q], [Z], [X] เป๊ะ!
        var fKeyPill = MakeImage(srt, "GuardKeyPill", new Color(0.045f, 0.040f, 0.036f, 0.96f));
        fKeyPill.sprite = _solidWhiteSprite;
        fKeyPill.raycastTarget = false;
        PlaceCenter(fKeyPill.rectTransform, -17f, -21f, 24f, 16f);
        var fOut = fKeyPill.gameObject.AddComponent<Outline>();
        fOut.effectColor = GoldAntique;
        fOut.effectDistance = new Vector2(1f, -1f);

        string kGuard = GameUserSettings.GetKeyLabel(GameKeyAction.GuardParry);
        _guardKeyText = MakeText(fKeyPill.transform, "GuardKeyLbl", kGuard, 10, FontStyle.Bold, TextAnchor.MiddleCenter, GoldBright);
        Stretch(_guardKeyText.rectTransform, 0f);

        var guardSub = MakeText(srt, "GuardSubLbl", "GUARD", 9, FontStyle.Bold, TextAnchor.MiddleCenter, new Color(0.76f, 0.86f, 0.96f, 0.90f));
        PlaceCenter(guardSub.rectTransform, 0f, -40f, 58f, 14f);
        UITheme.AddOutline(guardSub.gameObject);
    }

    private void AttachHoverRelay(GameObject target, int skillIdx)
    {
        var relay = target.GetComponent<AureliaSkillHoverRelay>();
        if (relay == null) relay = target.AddComponent<AureliaSkillHoverRelay>();
        relay.owner = this;
        relay.skillIndex = skillIdx;
    }

    private void BuildSkillTooltip(Transform canvasParent)
    {
        if (canvasParent == null || _tooltipObj != null) return;

        var tipGo = new GameObject("AureliaSkillTooltip", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        tipGo.transform.SetParent(canvasParent, false);
        var tipImg = tipGo.GetComponent<Image>();
        Sprite plaque = GrimoireTheme.GetTooltipDarkSprite();
        if (plaque != null)
            GrimoireTheme.ApplySliced(tipImg, plaque, new Color(0.96f, 0.92f, 0.86f, 0.97f));
        else
            UITheme.ApplySlicedStyle(tipImg, UITheme.ObsidianPanel);
        tipImg.raycastTarget = false;
        UITheme.AddShadow(tipGo, 4f);

        // ยึดมุมขวาล่างเหนือแถบสกิล MMO พอดี -> ไม่ล้นขอบขวาของจอในทุกความละเอียด!
        _tooltipObj = tipGo;
        _tooltipRect = (RectTransform)tipGo.transform;
        _tooltipRect.anchorMin = _tooltipRect.anchorMax = _tooltipRect.pivot = new Vector2(1f, 0f);
        _tooltipRect.anchoredPosition = new Vector2(-24f, 178f);
        _tooltipRect.sizeDelta = new Vector2(346f, 124f);

        _tooltipTitle = MakeText(_tooltipRect, "Title", "", 13, FontStyle.Bold, TextAnchor.MiddleLeft, GrimoireTheme.BrassGoldBright);
        var trt = _tooltipTitle.rectTransform;
        trt.anchorMin = new Vector2(0f, 1f);
        trt.anchorMax = new Vector2(1f, 1f);
        trt.pivot = new Vector2(0.5f, 1f);
        trt.anchoredPosition = new Vector2(0f, -11f);
        trt.sizeDelta = new Vector2(-30f, 22f);
        UITheme.AddOutline(_tooltipTitle.gameObject);

        _tooltipBody = MakeText(_tooltipRect, "Body", "", 11, FontStyle.Normal, TextAnchor.UpperLeft, GrimoireTheme.ParchmentLight);
        _tooltipBody.supportRichText = true;
        _tooltipBody.horizontalOverflow = HorizontalWrapMode.Wrap;
        _tooltipBody.lineSpacing = 1.15f;
        var brt = _tooltipBody.rectTransform;
        brt.anchorMin = Vector2.zero;
        brt.anchorMax = Vector2.one;
        brt.offsetMin = new Vector2(15f, 11f);
        brt.offsetMax = new Vector2(-15f, -35f);

        tipGo.SetActive(false);
    }

    // ------------------------------------------------------------------ Hover Tooltip Logic

    internal void OnSkillHoverEnter(int skillIndex, RectTransform slotRt)
    {
        if (_tooltipObj == null) return;
        _hoveredSkillIdx = skillIndex;
        // หากป้าย [F1] Keys กำลังกางอยู่เหนือแถบสกิล ให้เลื่อน Tooltip ขึ้นไปวางเหนือป้าย [F1] เพื่อไม่ให้ซ้อนทับกัน!
        if (_tooltipRect != null)
        {
            bool hintOpen = ControlsGuideUI.Instance != null && ControlsGuideUI.Instance.IsCornerHintExpanded;
            _tooltipRect.anchoredPosition = new Vector2(-24f, hintOpen ? 284f : 184f);
        }
        RefreshTooltipContent(skillIndex);
        _tooltipObj.SetActive(true);
    }

    internal void OnSkillHoverExit(int skillIndex)
    {
        if (_hoveredSkillIdx == skillIndex)
        {
            _hoveredSkillIdx = -1;
            if (_tooltipObj != null && _tooltipObj.activeSelf)
                _tooltipObj.SetActive(false);
        }
    }

    private void RefreshTooltipContent(int skillIndex)
    {
        if (_tooltipTitle == null || _tooltipBody == null) return;
        var skills = PlayerSkillController.Local;
        bool isElara = skills != null && skills.CharacterIdentity == CharacterIdentityId.Elara;

        if (skillIndex == 0)
        {
            string kS1 = GameUserSettings.GetKeyLabel(GameKeyAction.Skill1);
            string kS2 = GameUserSettings.GetKeyLabel(GameKeyAction.Skill2);
            string kS3 = GameUserSettings.GetKeyLabel(GameKeyAction.Skill3);
            if (isElara)
            {
                _tooltipTitle.text = GameLocalization.T("Passive: Astral Resonance (0–100)", "พาสซีฟ: เสียงสะท้อนดวงดาว (0–100)");
                _tooltipBody.text = GameLocalization.Tf(
                    "Build Resonance from Arcane Bolts & Parries.\n<b>50+ Surge:</b> Enhanced Arcane Flow.\n<color=#8AEBFF>★ 100 Empowered:</color> Next [{0}], [{1}], or [{2}] unleashes full astral burst!",
                    "สะสม Resonance จากศรเวทย์และปัดป้อง\n<b>50+ คลื่นเวทย์:</b> เสริมโฟลว์อาร์เคน\n<color=#8AEBFF>★ 100 เต็มพิกัด:</color> สกิล [{0}], [{1}] หรือ [{2}] ครั้งถัดไปจะเสริมพลังขั้นสุด!",
                    kS1, kS2, kS3);
            }
            else
            {
                _tooltipTitle.text = GameLocalization.T("Passive: Aegis Valor (0–100)", "พาสซีฟ: เกจสุริยัน Aegis Valor (0–100)");
                _tooltipBody.text = GameLocalization.Tf(
                    "Build Valor from GreatSword strikes & Perfect Parries.\n<b>50+ Poise:</b> Stagger resistance & -20% Block STA.\n<color=#FFD166>★ 100 Empowered:</color> Next [{0}], [{1}], or [{2}] unleashes Sunblade burst!",
                    "สะสม Valor จากการฟันและปัดป้องสมบูรณ์\n<b>50+ เกราะแกร่ง:</b> กันชะงัก & ลดสตามิน่าการ์ด 20%\n<color=#FFD166>★ 100 เต็มพิกัด:</color> สกิล [{0}], [{1}] หรือ [{2}] ครั้งถัดไปจะเสริมพลังขั้นสุด!",
                    kS1, kS2, kS3);
            }
        }
        else if (skillIndex == 1)
        {
            string kS1 = GameUserSettings.GetKeyLabel(GameKeyAction.Skill1);
            if (isElara)
            {
                var spec = ElaraSkillCatalog.AstralNova;
                _tooltipTitle.text = GameLocalization.Tf("[{0}] Astral Nova", "[{0}] แอสทรัลโนวา", kS1);
                _tooltipBody.text = GameLocalization.Tf(
                    "Cost: {0:0} STA  •  Cooldown: {1:0.#}s\n360° Frost-Arcane shockwave around Elara that staggers nearby foes.\n<color=#8AEBFF>★ Empowered (100 Resonance):</color> Wider blast + restores 6% Max HP!",
                    "ใช้สตามิน่า: {0:0}  •  คูลดาวน์: {1:0.#} วิ\nระเบิดคลื่นเวทย์รอบตัว 360° ทำให้มอนสเตอร์ระยะใกล้ชะงัก\n<color=#8AEBFF>★ พลังเต็มพิกัด (100 Resonance):</color> วงกว้างขึ้นและฟื้นเลือด 6% Max HP!",
                    spec.StaminaCost, spec.CooldownSeconds);
            }
            else
            {
                var spec = AureliaSkillCatalog.CrimsonCyclone;
                _tooltipTitle.text = GameLocalization.Tf("[{0}] Crimson Cyclone", "[{0}] พายุเพลิงสีชาด", kS1);
                _tooltipBody.text = GameLocalization.Tf(
                    "Cost: {0:0} STA  •  Cooldown: {1:0.#}s\nSpinning multi-hit GreatSword slash around Aurelia.\n<color=#FFD166>★ Empowered (100 Valor):</color> Massive AoE burst + 6% Max HP lifesteal!",
                    "ใช้สตามิน่า: {0:0}  •  คูลดาวน์: {1:0.#} วิ\nหมุนดาบใหญ่ฟาดฟันรอบทิศทางต่อเนื่อง 2 จังหวะ\n<color=#FFD166>★ พลังเต็มพิกัด (100 Valor):</color> ระเบิดวงกว้างแรงขึ้นพร้อมดูดเลือด 6% Max HP!",
                    spec.StaminaCost, spec.CooldownSeconds);
            }
        }
        else if (skillIndex == 2)
        {
            string kS2 = GameUserSettings.GetKeyLabel(GameKeyAction.Skill2);
            if (isElara)
            {
                var spec = ElaraSkillCatalog.ArcaneComet;
                _tooltipTitle.text = GameLocalization.Tf("[{0}] Arcane Comet", "[{0}] ดาวตกอาร์เคน", kS2);
                _tooltipBody.text = GameLocalization.Tf(
                    "Cost: {0:0} STA  •  Cooldown: {1:0.#}s\nAuto lock-on ranged starfall (12.5m) applying <b>Sundered (+15% DMG)</b>.\n<color=#D6A8FF>★ Empowered (100 Resonance):</color> Double starfall aftershock + boss stagger!",
                    "ใช้สตามิน่า: {0:0}  •  คูลดาวน์: {1:0.#} วิ\nล็อคเป้าระยะไกล (12.5m) เรียกดาวตกเวทย์ติด <b>เกราะแตก (+15% DMG)</b>\n<color=#D6A8FF>★ พลังเต็มพิกัด (100 Resonance):</color> ระเบิดดาวตกซ้ำรอบสองและหยุดบอสได้!",
                    spec.StaminaCost, spec.CooldownSeconds);
            }
            else
            {
                var spec = AureliaSkillCatalog.SovereignBreaker;
                _tooltipTitle.text = GameLocalization.Tf("[{0}] Sovereign Breaker", "[{0}] ทัณฑ์ทลายเกราะ", kS2);
                _tooltipBody.text = GameLocalization.Tf(
                    "Cost: {0:0} STA  •  Cooldown: {1:0.#}s\nAuto lock-on dash cleave applying <b>Sundered (+15% DMG)</b>.\n<color=#FFD166>★ Empowered (100 Valor):</color> Secondary shockwave + boss stagger!",
                    "ใช้สตามิน่า: {0:0}  •  คูลดาวน์: {1:0.#} วิ\nพุ่งล็อกเป้าฟาดดาบหนักติด <b>เกราะแตก (+15% DMG)</b>\n<color=#FFD166>★ พลังเต็มพิกัด (100 Valor):</color> คลื่นกระแทกซ้ำและหยุดบอสได้!",
                    spec.StaminaCost, spec.CooldownSeconds);
            }
        }
        else if (skillIndex == 4)
        {
            string kS3 = GameUserSettings.GetKeyLabel(GameKeyAction.Skill3);
            if (isElara)
            {
                var spec = ElaraSkillCatalog.AstralBlink;
                _tooltipTitle.text = GameLocalization.Tf("[{0}] Astral Blink", "[{0}] พริบตาแอสทรัล", kS3);
                _tooltipBody.text = GameLocalization.Tf(
                    "Cost: {0:0} STA  •  Cooldown: {1:0.#}s\nPhase-blink 7.5m with i-Frames, cleanse Chill/Burn, restore +20 STA & leave an Astral Singularity blast.\n<color=#8AEBFF>★ Empowered (100 Resonance):</color> Wider 9m warp + Boss Stagger + +8% HP!",
                    "ใช้สตามิน่า: {0:0}  •  คูลดาวน์: {1:0.#} วิ\nวาร์ปหลบ 7.5m พร้อมอมตะชั่วขณะ ล้างสถานะ ฟื้น +20 STA และทิ้งวงระเบิดเวทย์\n<color=#8AEBFF>★ พลังเต็มพิกัด (100 Resonance):</color> วาร์ปไกล 9m + หยุดบอส + ฟื้นเลือด 8%!",
                    spec.StaminaCost, spec.CooldownSeconds);
            }
            else
            {
                var spec = AureliaSkillCatalog.SolarBastion;
                _tooltipTitle.text = GameLocalization.Tf("[{0}] Solar Bastion", "[{0}] ปราการสุริยัน", kS3);
                _tooltipBody.text = GameLocalization.Tf(
                    "Cost: {0:0} STA  •  Cooldown: {1:0.#}s\nSummon Golden Sanctuary (-35% DMG for 4s), cleanse DoTs, restore +28 STA & +6% HP, and blast nearby foes.\n<color=#FFD166>★ Empowered (100 Valor):</color> 5.2s Sanctuary + +12% HP + Sunder & Boss Stagger!",
                    "ใช้สตามิน่า: {0:0}  •  คูลดาวน์: {1:0.#} วิ\nกางโดมสุริยันลดดาเมจ 35% นาน 4 วิ ล้างคำสาป/ไฟ ฟื้น +28 STA & +6% HP พร้อมคลื่นกระแทก\n<color=#FFD166>★ พลังเต็มพิกัด (100 Valor):</color> อยู่นาน 5.2 วิ + ฮีล 12% HP + เกราะแตก & หยุดบอส!",
                    spec.StaminaCost, spec.CooldownSeconds);
            }
        }
        else
        {
            string kGuard = GameUserSettings.GetKeyLabel(GameKeyAction.GuardParry);
            _tooltipTitle.text = GameLocalization.Tf("[{0}] Guard & Perfect Parry", "[{0}] ตั้งการ์ด & ปัดป้องสมบูรณ์", kGuard);
            _tooltipBody.text = GameLocalization.T(
                "Hold to Guard (-75% incoming damage). Tap right before impact to trigger a <color=#4CF59A>Perfect Parry</color>: 0 damage + guaranteed Critical Counter!",
                "กดค้างเพื่อตั้งการ์ด (ลดดาเมจ 75%) กดจังหวะก่อนโดนตีเพื่อ <color=#4CF59A>ปัดป้องสมบูรณ์</color>: ไม่เสียเลือด + ฟันสวนติดคริ 100%!");
        }
    }

    // ------------------------------------------------------------------ Per-Frame Update (Zero-GC)

    private void Update()
    {
        var player = PlayerCombat.Local;
        var skills = PlayerSkillController.Local;
        bool isSupportedHero = skills != null &&
                               (skills.CharacterIdentity == CharacterIdentityId.Aurelia ||
                                skills.CharacterIdentity == CharacterIdentityId.Elara);
        bool shouldShow = player != null && player.IsSpawned && isSupportedHero &&
                          !GameplayInput.IsBlocked;

        if (hudRoot != null && hudRoot.activeSelf != shouldShow)
        {
            hudRoot.SetActive(shouldShow);
            if (!shouldShow && _tooltipObj != null && _tooltipObj.activeSelf)
                _tooltipObj.SetActive(false);
        }

        if (!shouldShow || _clusterRoot == null) return;

        bool isElara = skills.CharacterIdentity == CharacterIdentityId.Elara;
        if (_lastHeroId != skills.CharacterIdentity)
        {
            _lastHeroId = skills.CharacterIdentity;
            ApplyHeroArtTheme(isElara, skills);
        }

        bool inSafe = player.IsInSafeZone || SafeZone.IsPointInAnySafeZone(player.transform.position);
        bool drawn = player.IsWeaponDrawn || isElara;
        bool dead = player.IsDead;
        float valor = skills.CurrentValor;
        float maxValor = Mathf.Max(1f, skills.MaxValor);
        float valorFrac = Mathf.Clamp01(valor / maxValor);
        bool empowered = skills.IsEmpoweredReady && !inSafe && !dead;
        bool poiseActive = skills.IsValorPoiseActive && !inSafe && !dead;
        float pulse = 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * 5.2f);

        // 1. ▲ TOP NODE: วงแหวนเกจ Passive + สถานะ
        if (_topGaugeRing != null)
        {
            _topGaugeRing.fillAmount = valorFrac;
            _topGaugeRing.color = isElara
                ? (empowered ? ArcaneStarlight : (poiseActive ? ArcaneViolet : ArcaneCyan))
                : (empowered ? ValorGold : (poiseActive ? ValorAmber : ValorCrimson));
        }

        if (_topInnerBezel != null)
        {
            _topInnerBezel.color = empowered
                ? Color.Lerp(GoldAntique, isElara ? ArcaneStarlight : GoldBright, 0.55f + 0.45f * pulse)
                : (inSafe || !drawn ? BorderMuted : GoldAntique);
        }

        if (_topValPillOutline != null)
            _topValPillOutline.effectColor = empowered ? (isElara ? ArcaneStarlight : GoldBright) : GoldAntique;

        if (_topEmpoweredHalo != null)
        {
            Color hc = isElara ? ArcaneViolet : ValorGold;
            hc.a = empowered ? (0.34f + 0.26f * pulse) : (poiseActive ? 0.14f : 0f);
            _topEmpoweredHalo.color = hc;
        }

        if (_topPassiveIcon != null)
            _topPassiveIcon.color = (!inSafe && drawn && !dead) ? Color.white : new Color(0.60f, 0.58f, 0.56f, 0.55f);

        int valorInt = Mathf.RoundToInt(valor);
        if (valorInt != _lastValorInt)
        {
            _lastValorInt = valorInt;
            if (_topValText != null) _topValText.text = valorInt.ToString();
        }
        if (_topValText != null)
            _topValText.color = empowered ? (isElara ? ArcaneStarlight : GoldBright) : IvoryText;

        int stateCode = inSafe ? 1 : (!drawn ? 2 : (empowered ? 3 : (poiseActive ? 4 : 0)));
        int stateHash = stateCode * 10 + (isElara ? 1 : 0) + (GameLocalization.IsThai ? 100 : 0);
        if (stateHash != _lastStateHash)
        {
            _lastStateHash = stateHash;
            UpdateTopStateBadge(stateCode, isElara);
        }

        // 2. ◄ LEFT NODE ([Q]) & ► RIGHT NODE ([X])
        var spec1 = CharacterSkillCatalog.GetSpec(skills.CharacterIdentity, SkillSlotIndex.Skill1);
        UpdateDiamondSkillNode(
            ref _leftNode,
            skills,
            player,
            SkillSlotIndex.Skill1,
            spec1,
            isElara,
            isLeft: true,
            inSafe,
            drawn,
            dead,
            empowered,
            pulse,
            ref _lastCd1Tenths,
            ref _lastCost1);

        var spec2 = CharacterSkillCatalog.GetSpec(skills.CharacterIdentity, SkillSlotIndex.Skill2);
        UpdateDiamondSkillNode(
            ref _rightNode,
            skills,
            player,
            SkillSlotIndex.Skill2,
            spec2,
            isElara,
            isLeft: false,
            inSafe,
            drawn,
            dead,
            empowered,
            pulse,
            ref _lastCd2Tenths,
            ref _lastCost2);

        var spec3 = CharacterSkillCatalog.GetSpec(skills.CharacterIdentity, SkillSlotIndex.Skill3);
        UpdateDiamondSkillNode(
            ref _skill3Node,
            skills,
            player,
            SkillSlotIndex.Skill3,
            spec3,
            isElara,
            isLeft: true,
            inSafe,
            drawn,
            dead,
            empowered,
            pulse,
            ref _lastCd3Tenths,
            ref _lastCost3);

        // 3. ซิงก์ป้ายปุ่มลัดสกิลและการ์ดสดตาม Keybind Remapping + อัปเดตแสงวงแหวน Guard/Parry ด้านล่าง
        string kS1 = GameUserSettings.GetKeyLabel(GameKeyAction.Skill1);
        if (_leftNode.keyText != null && !string.Equals(_leftNode.keyText.text, kS1, System.StringComparison.Ordinal))
            _leftNode.keyText.text = kS1;

        string kS2 = GameUserSettings.GetKeyLabel(GameKeyAction.Skill2);
        if (_rightNode.keyText != null && !string.Equals(_rightNode.keyText.text, kS2, System.StringComparison.Ordinal))
            _rightNode.keyText.text = kS2;

        string kS3 = GameUserSettings.GetKeyLabel(GameKeyAction.Skill3);
        if (_skill3Node.keyText != null && !string.Equals(_skill3Node.keyText.text, kS3, System.StringComparison.Ordinal))
            _skill3Node.keyText.text = kS3;

        string kGuard = GameUserSettings.GetKeyLabel(GameKeyAction.GuardParry);
        if (_guardKeyText != null && !string.Equals(_guardKeyText.text, kGuard, System.StringComparison.Ordinal))
            _guardKeyText.text = kGuard;

        if (_guardRingImg != null && _guardBackImg != null && _guardGlyphImg != null)
        {
            bool blocking = player.IsBlocking && !dead && !inSafe;
            bool parryReady = player.IsParryCounterReady && !dead && !inSafe;
            if (parryReady)
            {
                _guardRingImg.color = Color.Lerp(GoldBright, new Color(0.45f, 1f, 0.78f, 1f), pulse);
                _guardBackImg.color = new Color(0.18f, 0.24f, 0.14f, 0.94f);
                _guardGlyphImg.color = GoldBright;
            }
            else if (blocking)
            {
                _guardRingImg.color = new Color(0.32f, 0.92f, 1f, 1f);
                _guardBackImg.color = new Color(0.08f, 0.20f, 0.28f, 0.94f);
                _guardGlyphImg.color = new Color(0.70f, 0.96f, 1f, 1f);
            }
            else
            {
                bool active = drawn && !inSafe && !dead;
                _guardRingImg.color = active ? GoldAntique : BorderMuted;
                _guardBackImg.color = active ? new Color(0.06f, 0.08f, 0.11f, 0.88f) : new Color(0.05f, 0.045f, 0.04f, 0.65f);
                _guardGlyphImg.color = active ? new Color(0.84f, 0.90f, 0.96f, 0.90f) : new Color(0.55f, 0.52f, 0.48f, 0.48f);
            }
        }
    }

    private void ApplyHeroArtTheme(bool isElara, PlayerSkillController skills)
    {
        if (_topPassiveIcon != null)
            _topPassiveIcon.sprite = GrimoireTheme.GetRpgIcon(isElara ? "Icon_Crystal" : "Icon_RoyalShield");

        if (_leftNode.iconImg != null)
            _leftNode.iconImg.sprite = GrimoireTheme.GetRpgIcon(isElara ? "Icon_IceShard" : "Icon_CycloneSword");

        if (_rightNode.iconImg != null)
            _rightNode.iconImg.sprite = GrimoireTheme.GetRpgIcon(isElara ? "Icon_Lightning" : "Icon_Battleaxe");

        if (_skill3Node.iconImg != null)
            _skill3Node.iconImg.sprite = GrimoireTheme.GetRpgIcon(isElara ? "Icon_ShadowHood" : "Icon_Holy");

        if (_skill3Node.keyText != null)
            _skill3Node.keyText.text = GameUserSettings.GetKeyLabel(GameKeyAction.Skill3);

        if (_skill3Node.fillBg != null)
            _skill3Node.fillBg.color = isElara
                ? new Color(0.08f, 0.26f, 0.30f, 0.88f)
                : new Color(0.28f, 0.20f, 0.06f, 0.88f);

        if (_leftNode.keyText != null)
            _leftNode.keyText.text = GameUserSettings.GetKeyLabel(GameKeyAction.Skill1);

        if (_rightNode.keyText != null)
            _rightNode.keyText.text = GameUserSettings.GetKeyLabel(GameKeyAction.Skill2);

        if (_guardKeyText != null)
            _guardKeyText.text = GameUserSettings.GetKeyLabel(GameKeyAction.GuardParry);

        // พื้นหลังโปร่งแสงสีประจำธาตุในช่องเพชรซ้าย-ขวา (โทน Teal-Cyan / Crimson-Amber / Astral Violet แบบเรฟ!)
        if (_leftNode.fillBg != null)
            _leftNode.fillBg.color = isElara
                ? new Color(0.08f, 0.24f, 0.28f, 0.88f)
                : new Color(0.24f, 0.14f, 0.08f, 0.88f);

        if (_rightNode.fillBg != null)
            _rightNode.fillBg.color = isElara
                ? new Color(0.18f, 0.10f, 0.28f, 0.88f)
                : new Color(0.28f, 0.09f, 0.10f, 0.88f);
    }

    private void UpdateTopStateBadge(int stateCode, bool isElara)
    {
        if (_topStateBadge == null) return;
        switch (stateCode)
        {
            case 1:
                _topStateBadge.text = GameLocalization.T("SAFE ZONE", "เขตปลอดภัย");
                _topStateBadge.color = new Color(0.36f, 0.96f, 0.74f, 0.92f);
                break;
            case 2:
                _topStateBadge.text = GameLocalization.T("PRESS [1] DRAW", "กด [1] ชักอาวุธ");
                _topStateBadge.color = new Color(1.00f, 0.72f, 0.34f, 0.96f);
                break;
            case 3:
                _topStateBadge.text = GameLocalization.T("★ EMPOWERED!", "★ พลังเต็มพิกัด!");
                _topStateBadge.color = isElara ? ArcaneStarlight : GoldBright;
                break;
            case 4:
                _topStateBadge.text = isElara
                    ? GameLocalization.T("ARCANE FLOW", "โฟลว์อาร์เคน")
                    : GameLocalization.T("POISE • BLK -20%", "เกราะแกร่ง • กัน -20%");
                _topStateBadge.color = isElara ? ArcaneViolet : ValorAmber;
                break;
            default:
                _topStateBadge.text = "";
                break;
        }
    }

    private static void UpdateDiamondSkillNode(
        ref DiamondSkillNode node,
        PlayerSkillController skills,
        PlayerCombat player,
        SkillSlotIndex slot,
        CharacterSkillSpec spec,
        bool isElara,
        bool isLeft,
        bool inSafe,
        bool drawn,
        bool dead,
        bool empowered,
        float pulse,
        ref int lastCdTenths,
        ref int lastCostInt)
    {
        float cdRemain = skills.GetCooldownRemaining(slot);
        float cdNorm = skills.GetCooldownNormalized(slot);
        bool onCd = cdRemain > 0.02f;
        bool enoughSta = player.GmInfiniteStamina || (player.CurrentStamina + 0.01f >= spec.StaminaCost);
        bool usable = !inSafe && drawn && !dead && !onCd && enoughSta;

        // 1. Cooldown Sweep ภายในกรอบสี่เหลี่ยม (ปิด enabled ทันทีเมื่อพร้อมใช้เพื่อไม่ให้เกิดม่านมืดบังไอคอน!)
        if (node.cdSweep != null)
        {
            if (onCd)
            {
                node.cdSweep.enabled = true;
                node.cdSweep.fillAmount = cdNorm;
                node.cdSweep.color = new Color(0.03f, 0.03f, 0.05f, 0.80f);
            }
            else if (inSafe || !drawn || dead)
            {
                node.cdSweep.enabled = true;
                node.cdSweep.fillAmount = 1f;
                node.cdSweep.color = new Color(0.04f, 0.04f, 0.05f, 0.48f);
            }
            else if (!enoughSta)
            {
                node.cdSweep.enabled = true;
                node.cdSweep.fillAmount = 1f;
                node.cdSweep.color = new Color(0.42f, 0.07f, 0.07f, 0.40f);
            }
            else
            {
                node.cdSweep.fillAmount = 0f;
                node.cdSweep.enabled = false;
            }
        }

        // 2. ตัวเลขคูลดาวน์กลางเพชร (Zero-GC)
        int cdTenths = onCd ? Mathf.CeilToInt(cdRemain * 10f) : 0;
        if (cdTenths != lastCdTenths)
        {
            lastCdTenths = cdTenths;
            if (node.cdText != null)
            {
                if (cdTenths > 0)
                {
                    node.cdText.text = cdTenths >= 100
                        ? (cdTenths / 10).ToString()
                        : (cdTenths / 10f).ToString("0.0");
                    node.cdText.gameObject.SetActive(true);
                }
                else
                {
                    node.cdText.gameObject.SetActive(false);
                }
            }
        }

        // 3. ไอคอน & สีขอบเพชร + แสงเรือง Empowered
        if (node.iconImg != null)
            node.iconImg.color = usable ? Color.white : new Color(0.62f, 0.62f, 0.64f, 0.62f);

        Color readyAccent = isElara
            ? (isLeft ? ArcaneCyan : ArcaneViolet)
            : (isLeft ? ValorAmber : ValorCrimson);

        if (node.borderImg != null)
        {
            if (empowered && usable)
                node.borderImg.color = Color.Lerp(readyAccent, isElara ? ArcaneStarlight : GoldBright, 0.55f + 0.45f * pulse);
            else if (usable)
                node.borderImg.color = Color.Lerp(GoldAntique, readyAccent, 0.45f);
            else
                node.borderImg.color = BorderMuted;
        }

        if (node.keyOutline != null)
            node.keyOutline.effectColor = (empowered && usable) ? (isElara ? ArcaneStarlight : GoldBright) : (usable ? GoldAntique : BorderMuted);

        if (node.empoweredGlow != null)
        {
            Color gc = isElara ? ArcaneStarlight : ValorGold;
            gc.a = (empowered && usable) ? (0.30f + 0.24f * pulse) : 0f;
            node.empoweredGlow.color = gc;
        }

        // 4. ป้ายค่าสตามิน่าใต้เพชร
        int costInt = Mathf.RoundToInt(spec.StaminaCost);
        if (costInt != lastCostInt)
        {
            lastCostInt = costInt;
            if (node.costText != null) node.costText.text = $"{costInt} STA";
        }
        if (node.costText != null)
        {
            node.costText.gameObject.SetActive(!onCd && !inSafe && !dead);
            node.costText.color = enoughSta ? StaminaReadyCol : StaminaLowCol;
        }
    }

    // ------------------------------------------------------------------ Procedural Crisp Sprites

    private void BuildProceduralSprites()
    {
        _solidWhiteSprite = CreateSolidWhiteSprite();
        _radialGlowSprite = CreateRadialGlowSprite();
        _diamondFillSprite = CreateDiamondFillSprite();
        _diamondBorderSprite = CreateDiamondBorderSprite();
    }

    private Sprite CreateSolidWhiteSprite()
    {
        var tex = new Texture2D(4, 4, TextureFormat.RGBA32, false)
        {
            filterMode = FilterMode.Point,
            wrapMode = TextureWrapMode.Clamp
        };
        var px = new Color[16];
        for (int i = 0; i < px.Length; i++) px[i] = Color.white;
        tex.SetPixels(px);
        tex.Apply();
        return RegisterSprite(tex);
    }

    private Sprite CreateRadialGlowSprite()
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
                float a = Mathf.Pow(Mathf.Clamp01(1f - r), 2.1f);
                px[y * sz + x] = new Color(1f, 1f, 1f, a);
            }
        }
        tex.SetPixels(px);
        tex.Apply();
        return RegisterSprite(tex);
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
                float a = Mathf.Clamp01((1f - r) / 0.03f);
                px[y * sz + x] = new Color(1f, 1f, 1f, a);
            }
        }
        tex.SetPixels(px);
        tex.Apply();
        return RegisterSprite(tex);
    }

    private Sprite CreateRingArcSprite(float innerR, float outerR)
    {
        const int sz = 192;
        var tex = new Texture2D(sz, sz, TextureFormat.RGBA32, false)
        {
            filterMode = FilterMode.Bilinear,
            wrapMode = TextureWrapMode.Clamp
        };
        var px = new Color[sz * sz];
        float half = (sz - 1) * 0.5f;
        const float aa = 0.025f;
        for (int y = 0; y < sz; y++)
        {
            float ny = (y - half) / half;
            for (int x = 0; x < sz; x++)
            {
                float nx = (x - half) / half;
                float r = Mathf.Sqrt(nx * nx + ny * ny);
                float inFade = Mathf.Clamp01((r - innerR) / aa);
                float outFade = Mathf.Clamp01((outerR - r) / aa);
                float a = inFade * outFade;
                px[y * sz + x] = new Color(1f, 1f, 1f, a);
            }
        }
        tex.SetPixels(px);
        tex.Apply();
        return RegisterSprite(tex);
    }

    private Sprite CreateDiamondFillSprite()
    {
        const int sz = 96;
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
                float edge = Mathf.Max(Mathf.Abs(nx), Mathf.Abs(ny));
                float a = Mathf.Clamp01((1f - edge) / 0.05f);
                // ไล่แสงนุ่มๆ จากกลางเพชรออกขอบให้ดูเหมือนอัญมณีโปร่งแสงแบบเรฟ
                float grad = Mathf.Lerp(1.12f, 0.72f, Mathf.Clamp01(edge));
                px[y * sz + x] = new Color(grad, grad, grad, a);
            }
        }
        tex.SetPixels(px);
        tex.Apply();
        return RegisterSprite(tex);
    }

    private Sprite CreateDiamondBorderSprite()
    {
        const int sz = 96;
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
                float edge = Mathf.Max(Mathf.Abs(nx), Mathf.Abs(ny));
                // ขอบนอกคม + เส้นในบางๆ โปร่งใสตรงกลาง 100%
                float outer = Mathf.Clamp01(1f - Mathf.Abs(edge - 0.94f) / 0.045f);
                float inner = Mathf.Clamp01(1f - Mathf.Abs(edge - 0.84f) / 0.022f) * 0.42f;
                float a = Mathf.Clamp01(Mathf.Max(outer, inner));
                px[y * sz + x] = new Color(1f, 1f, 1f, a);
            }
        }
        tex.SetPixels(px);
        tex.Apply();
        return RegisterSprite(tex);
    }

    private Sprite RegisterSprite(Texture2D tex)
    {
        var sp = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f));
        _genTextures.Add(tex);
        _genSprites.Add(sp);
        return sp;
    }

    private void CleanupGeneratedSprites()
    {
        for (int i = 0; i < _genSprites.Count; i++)
            if (_genSprites[i] != null) Destroy(_genSprites[i]);
        _genSprites.Clear();
        for (int i = 0; i < _genTextures.Count; i++)
            if (_genTextures[i] != null) Destroy(_genTextures[i]);
        _genTextures.Clear();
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

    private static void PlaceCenter(RectTransform rt, float x, float y, float w, float h)
    {
        rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
        rt.anchoredPosition = new Vector2(x, y);
        rt.sizeDelta = new Vector2(w, h);
    }

    private static void Stretch(RectTransform rt, float pad)
    {
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = new Vector2(pad, pad);
        rt.offsetMax = new Vector2(-pad, -pad);
    }
}

public sealed class AureliaSkillHoverRelay : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
{
    public AureliaSkillHudUI owner;
    public int skillIndex;

    public void OnPointerEnter(PointerEventData eventData)
    {
        if (owner != null)
            owner.OnSkillHoverEnter(skillIndex, transform as RectTransform);
    }

    public void OnPointerExit(PointerEventData eventData)
    {
        if (owner != null)
            owner.OnSkillHoverExit(skillIndex);
    }
}
