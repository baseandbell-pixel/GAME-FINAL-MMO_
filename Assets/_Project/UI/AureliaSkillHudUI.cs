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
    private Sprite _radialGlowSprite;
    private Sprite _circleFillSprite;
    private Sprite _ringArcSprite;
    private Sprite _thinCircleRingSprite;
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
        if (_hoveredSkillIdx >= 0 && _tooltipObj != null && _tooltipObj.activeSelf)
            RefreshTooltipContent(_hoveredSkillIdx);
    }

    // ------------------------------------------------------------------ Build 4-Way Diamond Cross Cluster

    private void BuildDiamondCrossHud()
    {
        if (hudRoot == null || _clusterRoot != null) return;

        // ซ่อนกรอบสี่เหลี่ยมแบบเก่าของ Prefab (ยังคง serialized refs เดิมไว้ 100%)
        for (int i = 0; i < hudRoot.transform.childCount; i++)
            hudRoot.transform.GetChild(i).gameObject.SetActive(false);

        var oldBg = hudRoot.GetComponent<Image>();
        if (oldBg != null) oldBg.enabled = false;

        // ยึดมุมขวาล่างแบบ Action-RPG 5 ช่องสมมาตร (276x248) ระยะห่างพอดีไม่บังฉาก ไม่ทับข้อความ STA และไม่ชน [F1] Keys
        var rootRt = hudRoot.GetComponent<RectTransform>();
        if (rootRt != null)
        {
            rootRt.anchorMin = rootRt.anchorMax = rootRt.pivot = new Vector2(1f, 0f);
            rootRt.anchoredPosition = new Vector2(-18f, 22f);
            rootRt.sizeDelta = new Vector2(276f, 248f);
        }

        BuildProceduralSprites();

        var clusterGo = new GameObject("DiamondCrossSkillCluster", typeof(RectTransform));
        clusterGo.transform.SetParent(hudRoot.transform, false);
        _clusterRoot = clusterGo;
        var crt = (RectTransform)clusterGo.transform;
        crt.anchorMin = crt.anchorMax = crt.pivot = new Vector2(0.5f, 0.5f);
        crt.anchoredPosition = new Vector2(0f, -2f);
        crt.sizeDelta = new Vector2(260f, 240f);

        // 1. เงาเรเดียนท์จางด้านหลังคลัสเตอร์ + เส้นแกนเชื่อมคลัสเตอร์ 5 ช่องอย่างสมมาตร
        var shadowBackdrop = MakeImage(crt, "AmbientShadow", new Color(0.02f, 0.018f, 0.015f, 0.44f));
        shadowBackdrop.sprite = _radialGlowSprite;
        shadowBackdrop.raycastTarget = false;
        PlaceCenter(shadowBackdrop.rectTransform, 0f, 2f, 258f, 246f);

        var spokeH = MakeImage(crt, "CrossSpokeH", new Color(0.84f, 0.70f, 0.42f, 0.34f));
        spokeH.raycastTarget = false;
        PlaceCenter(spokeH.rectTransform, 0f, 18f, 146f, 1.5f);

        var spokeVTop = MakeImage(crt, "CrossSpokeVTop", new Color(0.84f, 0.70f, 0.42f, 0.34f));
        spokeVTop.raycastTarget = false;
        PlaceCenter(spokeVTop.rectTransform, 0f, 48f, 1.5f, 64f);

        var spokeStemDown = MakeImage(crt, "CrossSpokeStemDown", new Color(0.84f, 0.70f, 0.42f, 0.28f));
        spokeStemDown.raycastTarget = false;
        PlaceCenter(spokeStemDown.rectTransform, 0f, -28f, 1.5f, 90f);

        var spokeBottomRail = MakeImage(crt, "CrossSpokeBottomRail", new Color(0.84f, 0.70f, 0.42f, 0.30f));
        spokeBottomRail.raycastTarget = false;
        PlaceCenter(spokeBottomRail.rectTransform, 0f, -74f, 92f, 1.5f);

        var centerCore = MakeImage(crt, "CenterFiligreeCore", new Color(0.07f, 0.06f, 0.05f, 0.94f));
        centerCore.sprite = _diamondFillSprite;
        centerCore.raycastTarget = false;
        PlaceCenter(centerCore.rectTransform, 0f, 18f, 20f, 20f);
        centerCore.rectTransform.localRotation = Quaternion.Euler(0f, 0f, 45f);

        var centerBorder = MakeImage(centerCore.transform, "CoreBorder", GoldAntique);
        centerBorder.sprite = _diamondBorderSprite;
        centerBorder.raycastTarget = false;
        Stretch(centerBorder.rectTransform, 0f);

        var centerPip = MakeImage(centerCore.transform, "CorePip", GoldBright);
        centerPip.sprite = _circleFillSprite;
        centerPip.raycastTarget = false;
        PlaceCenter(centerPip.rectTransform, 0f, 0f, 5f, 5f);

        // 2. ▲ TOP NODE: วงกลมเกจ Passive (Aegis Valor / Astral Resonance 0..100) + Radial 360° Ring
        BuildTopGaugeNode(crt);

        // 3. ◄ LEFT NODE: เพชรเอียง 45° สกิล [Q]
        _leftNode = BuildDiamondSkillNode(crt, "SkillLeft_Q", new Vector2(-86f, 18f), new Vector2(-26f, -26f), "Q", 1);

        // 4. ► RIGHT NODE: เพชรเอียง 45° สกิล [X]
        _rightNode = BuildDiamondSkillNode(crt, "SkillRight_X", new Vector2(86f, 18f), new Vector2(26f, -26f), "X", 2);

        // 5. ▼ BOTTOM ROW (สมมาตร 2 ช่อง): สกิลเสริม [Z] ซ้ายล่าง + Guard & Parry [F] ขวาล่าง
        _skill3Node = BuildDiamondSkillNode(crt, "SkillUtility_Z", new Vector2(-46f, -74f), new Vector2(-26f, -26f), "Z", 4);
        BuildBottomUltimateSocket(crt);

        // 6. Hover Tooltip (สร้างบน Canvas แม่และชิดขวาเหนือคลัสเตอร์ ไม่ล้นขอบจอ)
        BuildSkillTooltip(hudRoot.transform.parent);
    }

    private void BuildTopGaugeNode(RectTransform parent)
    {
        var nodeGo = new GameObject("TopPassiveGaugeNode", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        nodeGo.transform.SetParent(parent, false);
        var nrt = (RectTransform)nodeGo.transform;
        PlaceCenter(nrt, 0f, 82f, 76f, 76f);
        var hitImg = nodeGo.GetComponent<Image>();
        hitImg.color = new Color(0f, 0f, 0f, 0.004f);
        hitImg.raycastTarget = true;
        AttachHoverRelay(nodeGo, 0);

        // แสงเรืองรอบวงเมื่อ Empowered 100% หรือ Poise 50+
        _topEmpoweredHalo = MakeImage(nrt, "EmpoweredHalo", new Color(1f, 0.84f, 0.34f, 0f));
        _topEmpoweredHalo.sprite = _radialGlowSprite;
        _topEmpoweredHalo.raycastTarget = false;
        PlaceCenter(_topEmpoweredHalo.rectTransform, 0f, 0f, 112f, 112f);

        // รางวงแหวนสีเข้มด้านหลัง
        var trackImg = MakeImage(nrt, "RingTrack", new Color(0.18f, 0.15f, 0.12f, 0.78f));
        trackImg.sprite = _ringArcSprite;
        trackImg.raycastTarget = false;
        PlaceCenter(trackImg.rectTransform, 0f, 0f, 76f, 76f);

        // วงแหวนเกจ Radial 360° (วิ่งตามเข็มนาฬิกาจากด้านบน 0 -> 100%)
        _topGaugeRing = MakeImage(nrt, "GaugeFillRing", ValorCrimson);
        _topGaugeRing.sprite = _ringArcSprite;
        _topGaugeRing.type = Image.Type.Filled;
        _topGaugeRing.fillMethod = Image.FillMethod.Radial360;
        _topGaugeRing.fillOrigin = (int)Image.Origin360.Top;
        _topGaugeRing.fillClockwise = true;
        _topGaugeRing.fillAmount = 0f;
        _topGaugeRing.raycastTarget = false;
        PlaceCenter(_topGaugeRing.rectTransform, 0f, 0f, 76f, 76f);

        // วงกลมด้านในพร้อม Mask วงกลมสำหรับไอคอน Passive
        var maskGo = new GameObject("InnerMaskCircle", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Mask));
        maskGo.transform.SetParent(nrt, false);
        var mImg = maskGo.GetComponent<Image>();
        mImg.sprite = _circleFillSprite;
        mImg.color = new Color(0.065f, 0.055f, 0.048f, 0.95f);
        mImg.raycastTarget = false;
        maskGo.GetComponent<Mask>().showMaskGraphic = true;
        PlaceCenter((RectTransform)maskGo.transform, 0f, 0f, 60f, 60f);

        _topPassiveIcon = MakeImage(maskGo.transform, "PassiveIcon", Color.white);
        _topPassiveIcon.preserveAspect = true;
        _topPassiveIcon.raycastTarget = false;
        PlaceCenter(_topPassiveIcon.rectTransform, 0f, 2f, 36f, 36f);

        // ขอบทองบางคมกริบรอบวงกลมด้านใน
        _topInnerBezel = MakeImage(nrt, "InnerBezel", GoldAntique);
        _topInnerBezel.sprite = _thinCircleRingSprite;
        _topInnerBezel.raycastTarget = false;
        PlaceCenter(_topInnerBezel.rectTransform, 0f, 0f, 62f, 62f);

        // ป้ายตัวเลขค่าเกจ (0..100) พาดขอบล่างของวงกลม
        var valPill = MakeImage(nrt, "ValuePill", new Color(0.055f, 0.045f, 0.038f, 0.96f));
        valPill.raycastTarget = false;
        PlaceCenter(valPill.rectTransform, 0f, -31f, 40f, 16f);
        _topValPillOutline = valPill.gameObject.AddComponent<Outline>();
        _topValPillOutline.effectColor = GoldAntique;
        _topValPillOutline.effectDistance = new Vector2(1f, -1f);

        _topValText = MakeText(valPill.transform, "ValTxt", "0", 11, FontStyle.Bold, TextAnchor.MiddleCenter, IvoryText);
        Stretch(_topValText.rectTransform, 0f);

        // แถบสถานะจิ๋วเหนือวงกลม (EMPOWERED! / POISE / DRAW [1] / SAFE ZONE)
        _topStateBadge = MakeText(nrt, "StateBadge", "", 11, FontStyle.Bold, TextAnchor.MiddleCenter, GoldBright);
        PlaceCenter(_topStateBadge.rectTransform, 0f, 49f, 196f, 18f);
        UITheme.AddOutline(_topStateBadge.gameObject);
    }

    private DiamondSkillNode BuildDiamondSkillNode(
        RectTransform parent,
        string name,
        Vector2 pos,
        Vector2 keyBadgeOffset,
        string defaultKey,
        int skillIndex)
    {
        var nodeGo = new GameObject(name, typeof(RectTransform));
        nodeGo.transform.SetParent(parent, false);
        var nrt = (RectTransform)nodeGo.transform;
        PlaceCenter(nrt, pos.x, pos.y, 92f, 92f);

        // 1. แสงเรืองเพชรด้านนอกตอน Empowered พร้อมใช้
        var glowImg = MakeImage(nrt, "EmpoweredGlow", new Color(1f, 0.84f, 0.34f, 0f));
        glowImg.sprite = _radialGlowSprite;
        glowImg.raycastTarget = false;
        PlaceCenter(glowImg.rectTransform, 0f, 0f, 96f, 96f);

        // 2. ตัวเพชรเอียง 45° + Mask เพื่อตัดไอคอนและ Cooldown Sweep ให้คมกริบตามทรงเพชรเป๊ะ!
        var bodyGo = new GameObject("DiamondBody", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Mask));
        bodyGo.transform.SetParent(nrt, false);
        var bodyImg = bodyGo.GetComponent<Image>();
        bodyImg.sprite = _diamondFillSprite;
        bodyImg.color = new Color(0.16f, 0.12f, 0.09f, 0.90f);
        bodyImg.raycastTarget = true;
        bodyGo.GetComponent<Mask>().showMaskGraphic = true;
        var brt = (RectTransform)bodyGo.transform;
        PlaceCenter(brt, 0f, 0f, 60f, 60f);
        brt.localRotation = Quaternion.Euler(0f, 0f, 45f);
        AttachHoverRelay(bodyGo, skillIndex);

        // 3. ไอคอนสกิลตั้งตรง (หมุนกลับ -45°) ภายใน Mask เพชร
        var iconImg = MakeImage(brt, "SkillIcon", Color.white);
        iconImg.preserveAspect = true;
        iconImg.raycastTarget = false;
        PlaceCenter(iconImg.rectTransform, 0f, 0f, 38f, 38f);
        iconImg.rectTransform.localRotation = Quaternion.Euler(0f, 0f, -45f);

        // 4. Radial Cooldown Sweep ตั้งตรงภายใน Mask เพชร (หมุนกวาดตามเข็มนาฬิกาสวยคม!)
        var cdImg = MakeImage(brt, "CooldownSweep", new Color(0.03f, 0.03f, 0.05f, 0.80f));
        cdImg.sprite = _circleFillSprite;
        cdImg.type = Image.Type.Filled;
        cdImg.fillMethod = Image.FillMethod.Radial360;
        cdImg.fillOrigin = (int)Image.Origin360.Top;
        cdImg.fillClockwise = true;
        cdImg.fillAmount = 0f;
        cdImg.raycastTarget = false;
        PlaceCenter(cdImg.rectTransform, 0f, 0f, 92f, 92f);
        cdImg.rectTransform.localRotation = Quaternion.Euler(0f, 0f, -45f);

        // 5. ขอบเพชรโลหะสองชั้นคมกริบ (หมุน 45° ทับด้านนอก Mask)
        var borderImg = MakeImage(nrt, "DiamondBorder", GoldAntique);
        borderImg.sprite = _diamondBorderSprite;
        borderImg.raycastTarget = false;
        PlaceCenter(borderImg.rectTransform, 0f, 0f, 63f, 63f);
        borderImg.rectTransform.localRotation = Quaternion.Euler(0f, 0f, 45f);

        // 6. ตัวเลขคูลดาวน์ตั้งตรงกลางเพชร
        var cdTxt = MakeText(nrt, "CooldownTxt", "", 17, FontStyle.Bold, TextAnchor.MiddleCenter, IvoryText);
        PlaceCenter(cdTxt.rectTransform, 0f, 1f, 64f, 26f);
        UITheme.AddOutline(cdTxt.gameObject);
        cdTxt.gameObject.SetActive(false);

        // 7. ป้ายคีย์ [Q] / [X] ตั้งตรงมุมล่างนอกของเพชร อ่านง่ายไม่บังไอคอน
        var keyPill = MakeImage(nrt, "KeyBadge", new Color(0.055f, 0.045f, 0.038f, 0.96f));
        keyPill.raycastTarget = false;
        PlaceCenter(keyPill.rectTransform, keyBadgeOffset.x, keyBadgeOffset.y, 24f, 20f);
        var keyOutline = keyPill.gameObject.AddComponent<Outline>();
        keyOutline.effectColor = GoldAntique;
        keyOutline.effectDistance = new Vector2(1f, -1f);

        var keyTxt = MakeText(keyPill.transform, "KeyTxt", defaultKey, 11, FontStyle.Bold, TextAnchor.MiddleCenter, GoldBright);
        Stretch(keyTxt.rectTransform, 0f);

        // 8. ค่าร่ายสตามิน่าจิ๋ว (โชว์ชัดเจนใต้เพชร เปลี่ยนสีแดงเมื่อสตามิน่าไม่พอ)
        var costTxt = MakeText(nrt, "CostTxt", "", 10, FontStyle.Bold, TextAnchor.MiddleCenter, StaminaReadyCol);
        PlaceCenter(costTxt.rectTransform, 0f, -40f, 52f, 15f);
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
        var sockGo = new GameObject("BottomGuardParrySocket", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        sockGo.transform.SetParent(parent, false);
        var srt = (RectTransform)sockGo.transform;
        PlaceCenter(srt, 46f, -74f, 56f, 56f);

        _guardBackImg = sockGo.GetComponent<Image>();
        _guardBackImg.sprite = _circleFillSprite;
        _guardBackImg.color = new Color(0.06f, 0.08f, 0.11f, 0.88f);
        _guardBackImg.raycastTarget = true;
        AttachHoverRelay(sockGo, 3);

        _guardRingImg = MakeImage(srt, "SocketRing", GoldAntique);
        _guardRingImg.sprite = _thinCircleRingSprite;
        _guardRingImg.raycastTarget = false;
        PlaceCenter(_guardRingImg.rectTransform, 0f, 0f, 58f, 58f);

        Sprite shieldSp = GrimoireTheme.GetRpgIcon("Icon_RoyalShield");
        if (shieldSp == null) shieldSp = GrimoireTheme.GetIconShield();
        _guardGlyphImg = MakeImage(srt, "GuardGlyph", new Color(0.84f, 0.90f, 0.96f, 0.90f));
        _guardGlyphImg.sprite = shieldSp;
        _guardGlyphImg.preserveAspect = true;
        _guardGlyphImg.raycastTarget = false;
        PlaceCenter(_guardGlyphImg.rectTransform, 0f, 4f, 24f, 24f);

        string kGuard = GameUserSettings.GetKeyLabel(GameKeyAction.GuardParry);
        _guardKeyText = MakeText(srt, "GuardKeyLbl", kGuard, 10, FontStyle.Bold, TextAnchor.MiddleCenter, GoldBright);
        PlaceCenter(_guardKeyText.rectTransform, 0f, -15f, 44f, 14f);
        UITheme.AddOutline(_guardKeyText.gameObject);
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

        // ยึดมุมขวาล่างเหนือคลัสเตอร์ Diamond Cross พอดี -> ไม่ล้นขอบขวาของจอในทุกความละเอียด!
        _tooltipObj = tipGo;
        _tooltipRect = (RectTransform)tipGo.transform;
        _tooltipRect.anchorMin = _tooltipRect.anchorMax = _tooltipRect.pivot = new Vector2(1f, 0f);
        _tooltipRect.anchoredPosition = new Vector2(-22f, 282f);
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
            if (isElara)
            {
                _tooltipTitle.text = GameLocalization.T("Passive: Astral Resonance (0–100)", "พาสซีฟ: เสียงสะท้อนดวงดาว (0–100)");
                _tooltipBody.text = GameLocalization.T(
                    "Build Resonance from Arcane Bolts & Parries.\n<b>50+ Surge:</b> Enhanced Arcane Flow.\n<color=#8AEBFF>★ 100 Empowered:</color> Next [Q] or [X] unleashes full astral burst!",
                    "สะสม Resonance จากศรเวทย์และปัดป้อง\n<b>50+ คลื่นเวทย์:</b> เสริมโฟลว์อาร์เคน\n<color=#8AEBFF>★ 100 เต็มพิกัด:</color> สกิล [Q] หรือ [X] ครั้งถัดไปจะเสริมพลังขั้นสุด!");
            }
            else
            {
                _tooltipTitle.text = GameLocalization.T("Passive: Aegis Valor (0–100)", "พาสซีฟ: เกจสุริยัน Aegis Valor (0–100)");
                _tooltipBody.text = GameLocalization.T(
                    "Build Valor from GreatSword strikes & Perfect Parries.\n<b>50+ Poise:</b> Stagger resistance & -20% Block STA.\n<color=#FFD166>★ 100 Empowered:</color> Next [Q] or [X] unleashes Sunblade burst!",
                    "สะสม Valor จากการฟันและปัดป้องสมบูรณ์\n<b>50+ เกราะแกร่ง:</b> กันชะงัก & ลดสตามิน่าการ์ด 20%\n<color=#FFD166>★ 100 เต็มพิกัด:</color> สกิล [Q] หรือ [X] ครั้งถัดไปจะเสริมพลังขั้นสุด!");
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
                    "Cost: {0:0} STA  •  Cooldown: {1:0.#}s\nTeleport safely out of danger leaving a Frost Pulse that staggers nearby foes.",
                    "ใช้สตามิน่า: {0:0}  •  คูลดาวน์: {1:0.#} วิ\nเทเลพอร์ตหลบอันตรายอย่างรวดเร็ว พร้อมทิ้งคลื่นน้ำแข็งทำให้ศัตรูรอบตัวชะงัก",
                    spec.StaminaCost, spec.CooldownSeconds);
            }
            else
            {
                var spec = AureliaSkillCatalog.SolarBastion;
                _tooltipTitle.text = GameLocalization.Tf("[{0}] Solar Bastion", "[{0}] ปราการสุริยัน", kS3);
                _tooltipBody.text = GameLocalization.Tf(
                    "Cost: {0:0} STA  •  Cooldown: {1:0.#}s\nUnleash golden shockwave, gain 35% damage reduction for 3.5s and restore +25 STA.",
                    "ใช้สตามิน่า: {0:0}  •  คูลดาวน์: {1:0.#} วิ\nระเบิดคลื่นแสงสุริยันรอบตัว ลดดาเมจที่ได้รับลง 35% นาน 3.5 วิ พร้อมฟื้น +25 STA",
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
        bool enoughSta = player.CurrentStamina + 0.01f >= spec.StaminaCost;
        bool usable = !inSafe && drawn && !dead && !onCd && enoughSta;

        // 1. Cooldown Sweep ภายใน Mask เพชร
        if (node.cdSweep != null)
        {
            if (onCd)
            {
                node.cdSweep.fillAmount = cdNorm;
                node.cdSweep.color = new Color(0.03f, 0.03f, 0.05f, 0.80f);
            }
            else if (inSafe || !drawn || dead)
            {
                node.cdSweep.fillAmount = 1f;
                node.cdSweep.color = new Color(0.04f, 0.04f, 0.05f, 0.56f);
            }
            else if (!enoughSta)
            {
                node.cdSweep.fillAmount = 1f;
                node.cdSweep.color = new Color(0.42f, 0.07f, 0.07f, 0.42f);
            }
            else
            {
                node.cdSweep.fillAmount = 0f;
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
        _radialGlowSprite = CreateRadialGlowSprite();
        _circleFillSprite = CreateCircleFillSprite();
        _ringArcSprite = CreateRingArcSprite(innerR: 0.79f, outerR: 0.98f);
        _thinCircleRingSprite = CreateRingArcSprite(innerR: 0.90f, outerR: 0.99f);
        _diamondFillSprite = CreateDiamondFillSprite();
        _diamondBorderSprite = CreateDiamondBorderSprite();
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
