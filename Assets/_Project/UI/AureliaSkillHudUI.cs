using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>
/// แถบแสดงผลสกิลประจำตัวละคร Aurelia ([Q] Crimson Cyclone, [X] Sovereign Breaker) + เกจ Aegis Valor (0..100)
/// สร้างเป็น uGUI Canvas Prefab แยกชัดเจน (Assets/_Project/Prefabs/UI/UI_AureliaSkillHUD.prefab)
/// เพื่อให้ทีม UI ปรับตำแหน่ง สี ไอคอน และฟอนต์ใน Unity Editor ได้โดยตรงโดยไม่ต้องแก้โค้ด
/// </summary>
[DisallowMultipleComponent]
public sealed class AureliaSkillHudUI : MonoBehaviour
{
    public static AureliaSkillHudUI Instance { get; private set; }

    [Header("Editable Unity Canvas References")]
    [SerializeField] private GameObject hudRoot;
    [SerializeField] private TMP_Text characterHeaderText;
    [SerializeField] private TMP_Text valorValueText;
    [SerializeField] private TMP_Text valorStateBadgeText;
    [SerializeField] private Image valorFillImage;
    [SerializeField] private Image panelBorderImage;

    [Header("Skill 1 Slot ([Q] Crimson Cyclone)")]
    [SerializeField] private Image skill1BorderImage;
    [SerializeField] private Image skill1CooldownOverlay;
    [SerializeField] private TMP_Text skill1KeyText;
    [SerializeField] private TMP_Text skill1NameText;
    [SerializeField] private TMP_Text skill1CooldownText;
    [SerializeField] private TMP_Text skill1CostText;

    [Header("Skill 2 Slot ([X] Sovereign Breaker)")]
    [SerializeField] private Image skill2BorderImage;
    [SerializeField] private Image skill2CooldownOverlay;
    [SerializeField] private TMP_Text skill2KeyText;
    [SerializeField] private TMP_Text skill2NameText;
    [SerializeField] private TMP_Text skill2CooldownText;
    [SerializeField] private TMP_Text skill2CostText;

    private static readonly Color BorderNormal = new Color(0.55f, 0.44f, 0.24f, 0.95f);
    private static readonly Color BorderEmpowered = new Color(1f, 0.80f, 0.22f, 1f);
    private static readonly Color BorderMuted = new Color(0.32f, 0.34f, 0.38f, 0.85f);
    private static readonly Color ValorCrimson = new Color(0.88f, 0.22f, 0.28f, 1f);
    private static readonly Color ValorAmber = new Color(0.98f, 0.62f, 0.16f, 1f);
    private static readonly Color ValorGold = new Color(1f, 0.85f, 0.26f, 1f);
    private static readonly Color ArcaneCyan = new Color(0.26f, 0.78f, 1.00f, 1f);
    private static readonly Color ArcaneViolet = new Color(0.68f, 0.42f, 1.00f, 1f);
    private static readonly Color ArcaneStarlight = new Color(0.86f, 0.78f, 1.00f, 1f);

    private Image _skill1IconImg;
    private Image _skill2IconImg;
    private CharacterIdentityId _lastIconHero = (CharacterIdentityId)255;
    private GameObject _tooltipObj;
    private RectTransform _tooltipRect;
    private Text _tooltipTitle;
    private Text _tooltipBody;
    private int _hoveredSkillIdx;

    public bool IsHudVisible => hudRoot != null && hudRoot.activeSelf;

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;
        ApplyGrimoireTheme();
        if (hudRoot != null) hudRoot.SetActive(false);
    }

    private void ApplyGrimoireTheme()
    {
        if (hudRoot == null) return;
        // ขยับซ้ายเล็กน้อยให้เว้นช่องว่าง 24px จากขอบปลายทองเหลืองของ Hotbar กลางล่าง ไม่ให้ชนกัน
        var rt = hudRoot.GetComponent<RectTransform>();
        if (rt != null)
            rt.anchoredPosition = new Vector2(-458f, 18f);

        var bg = hudRoot.GetComponent<Image>();
        Sprite plaque = GrimoireTheme.GetTooltipDarkSprite();
        if (bg != null && plaque != null)
            GrimoireTheme.ApplySliced(bg, plaque, new Color(0.95f, 0.90f, 0.84f, 0.94f));

        // ติดตั้งฟอนต์ TMP ภาษาไทยครบทุกช่อง
        GameLocalization.EnsureTmpThaiSupport(characterHeaderText);
        GameLocalization.EnsureTmpThaiSupport(valorValueText);
        GameLocalization.EnsureTmpThaiSupport(valorStateBadgeText);
        GameLocalization.EnsureTmpThaiSupport(skill1KeyText);
        GameLocalization.EnsureTmpThaiSupport(skill1NameText);
        GameLocalization.EnsureTmpThaiSupport(skill1CooldownText);
        GameLocalization.EnsureTmpThaiSupport(skill1CostText);
        GameLocalization.EnsureTmpThaiSupport(skill2KeyText);
        GameLocalization.EnsureTmpThaiSupport(skill2NameText);
        GameLocalization.EnsureTmpThaiSupport(skill2CooldownText);
        GameLocalization.EnsureTmpThaiSupport(skill2CostText);

        // เสียบไอคอนวาดมือ (Icon_Fireball / Icon_Battleaxe) และ Hover Tooltip ให้ทั้ง 2 สกิล
        _skill1IconImg = AttachSkillIconAndHover(skill1BorderImage, "Icon_Fireball", 1);
        _skill2IconImg = AttachSkillIconAndHover(skill2BorderImage, "Icon_Battleaxe", 2);
        BuildSkillTooltip(hudRoot.transform.parent);
    }

    private Image AttachSkillIconAndHover(Image borderImg, string iconName, int skillIdx)
    {
        if (borderImg == null) return null;
        borderImg.raycastTarget = true;
        var relay = borderImg.gameObject.GetComponent<AureliaSkillHoverRelay>();
        if (relay == null) relay = borderImg.gameObject.AddComponent<AureliaSkillHoverRelay>();
        relay.owner = this;
        relay.skillIndex = skillIdx;

        Sprite sp = GrimoireTheme.GetRpgIcon(iconName);
        if (sp == null) return null;

        var existing = borderImg.transform.Find("SkillArtIcon");
        if (existing != null) return existing.GetComponent<Image>();

        var go = new GameObject("SkillArtIcon", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        go.transform.SetParent(borderImg.transform, false);
        go.transform.SetAsFirstSibling();
        var img = go.GetComponent<Image>();
        img.sprite = sp;
        img.preserveAspect = true;
        img.raycastTarget = false;
        img.color = new Color(1f, 1f, 1f, 0.42f);
        var irt = (RectTransform)go.transform;
        irt.anchorMin = Vector2.zero;
        irt.anchorMax = Vector2.one;
        irt.offsetMin = new Vector2(8f, 10f);
        irt.offsetMax = new Vector2(-8f, -10f);
        return img;
    }

    private void BuildSkillTooltip(Transform canvasParent)
    {
        if (canvasParent == null || _tooltipObj != null) return;
        Font font = UITheme.GetFont();

        var tipGo = new GameObject("AureliaSkillTooltip", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        tipGo.transform.SetParent(canvasParent, false);
        var tipImg = tipGo.GetComponent<Image>();
        Sprite plaque = GrimoireTheme.GetTooltipDarkSprite();
        if (plaque != null)
            GrimoireTheme.ApplySliced(tipImg, plaque, new Color(0.96f, 0.92f, 0.86f, 0.97f));
        else
            UITheme.ApplySlicedStyle(tipImg, UITheme.ObsidianPanel);
        tipImg.raycastTarget = false;
        UITheme.AddShadow(tipGo, 3.5f);

        _tooltipObj = tipGo;
        _tooltipRect = (RectTransform)tipGo.transform;
        _tooltipRect.anchorMin = _tooltipRect.anchorMax = new Vector2(0.5f, 0f);
        _tooltipRect.pivot = new Vector2(0.5f, 0f);
        _tooltipRect.sizeDelta = new Vector2(332f, 118f);

        var tGo = new GameObject("Title", typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
        tGo.transform.SetParent(_tooltipRect, false);
        var trt = (RectTransform)tGo.transform;
        trt.anchorMin = new Vector2(0f, 1f); trt.anchorMax = new Vector2(1f, 1f); trt.pivot = new Vector2(0.5f, 1f);
        trt.anchoredPosition = new Vector2(0f, -10f); trt.sizeDelta = new Vector2(-28f, 22f);
        _tooltipTitle = tGo.GetComponent<Text>();
        _tooltipTitle.font = font;
        _tooltipTitle.fontSize = 13;
        _tooltipTitle.fontStyle = FontStyle.Bold;
        _tooltipTitle.color = GrimoireTheme.BrassGoldBright;
        _tooltipTitle.raycastTarget = false;
        GameLocalization.EnsureThaiVerticalSafe(_tooltipTitle);
        UITheme.AddOutline(tGo);

        var bGo = new GameObject("Body", typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
        bGo.transform.SetParent(_tooltipRect, false);
        var brt = (RectTransform)bGo.transform;
        brt.anchorMin = Vector2.zero; brt.anchorMax = Vector2.one;
        brt.offsetMin = new Vector2(14f, 10f); brt.offsetMax = new Vector2(-14f, -34f);
        _tooltipBody = bGo.GetComponent<Text>();
        _tooltipBody.font = font;
        _tooltipBody.fontSize = 11;
        _tooltipBody.color = GrimoireTheme.ParchmentLight;
        _tooltipBody.supportRichText = true;
        _tooltipBody.horizontalOverflow = HorizontalWrapMode.Wrap;
        _tooltipBody.raycastTarget = false;

        tipGo.SetActive(false);
    }

    internal void OnSkillHoverEnter(int skillIndex, RectTransform slotRt)
    {
        if (_tooltipObj == null) return;
        _hoveredSkillIdx = skillIndex;

        var skills = PlayerSkillController.Local;
        bool isElara = skills != null && skills.CharacterIdentity == CharacterIdentityId.Elara;

        if (isElara)
        {
            if (skillIndex == 1)
            {
                var spec = ElaraSkillCatalog.AstralNova;
                _tooltipTitle.text = GameLocalization.T("[Q] Astral Nova", "[Q] แอสทรัลโนวา");
                _tooltipBody.text = GameLocalization.Tf(
                    "Cost: {0:0} STA  •  Cooldown: {1:0.#}s\n360° Frost-Arcane shockwave around Elara that staggers nearby foes.\n<color=#8AEBFF>★ Empowered (100 Resonance):</color> Wider blast + restores 6% Max HP!",
                    "ใช้สตามิน่า: {0:0}  •  คูลดาวน์: {1:0.#} วิ\nระเบิดคลื่นเวทย์รอบตัว 360° ทำให้มอนสเตอร์ระยะใกล้ชะงัก\n<color=#8AEBFF>★ พลังเต็มพิกัด (100 Resonance):</color> วงกว้างขึ้นและฟื้นเลือด 6% Max HP!",
                    spec.StaminaCost, spec.CooldownSeconds);
            }
            else
            {
                var spec = ElaraSkillCatalog.ArcaneComet;
                _tooltipTitle.text = GameLocalization.T("[X] Arcane Comet", "[X] ดาวตกอาร์เคน");
                _tooltipBody.text = GameLocalization.Tf(
                    "Cost: {0:0} STA  •  Cooldown: {1:0.#}s\nAuto lock-on ranged starfall (12.5m) applying <b>Sundered (+15% DMG)</b>.\n<color=#D6A8FF>★ Empowered (100 Resonance):</color> Double starfall aftershock + boss stagger!",
                    "ใช้สตามิน่า: {0:0}  •  คูลดาวน์: {1:0.#} วิ\nล็อคเป้าระยะไกล (12.5m) เรียกดาวตกเวทย์พร้อมติด <b>เกราะแตก (+15% DMG)</b>\n<color=#D6A8FF>★ พลังเต็มพิกัด (100 Resonance):</color> ระเบิดดาวตกซ้ำรอบสองและหยุดบอสได้!",
                    spec.StaminaCost, spec.CooldownSeconds);
            }
        }
        else if (skillIndex == 1)
        {
            var spec = AureliaSkillCatalog.CrimsonCyclone;
            _tooltipTitle.text = GameLocalization.T("[Q] Crimson Cyclone", "[Q] พายุเพลิงสีชาด");
            _tooltipBody.text = GameLocalization.Tf(
                "Cost: {0:0} STA  •  Cooldown: {1:0.#}s\nSpinning multi-hit slash around Aurelia.\n<color=#FFD166>★ Empowered (100 Valor):</color> Massive AoE burst + lifesteal!",
                "ใช้สตามิน่า: {0:0}  •  คูลดาวน์: {1:0.#} วิ\nหมุนตัวฟาดฟันรอบทิศทางต่อเนื่องหลายจังหวะ\n<color=#FFD166>★ พลังเต็มพิกัด (100 Valor):</color> ระเบิดวงกว้างแรงขึ้นพร้อมดูดเลือด!",
                spec.StaminaCost, spec.CooldownSeconds);
        }
        else
        {
            var spec = AureliaSkillCatalog.SovereignBreaker;
            _tooltipTitle.text = GameLocalization.T("[X] Sovereign Breaker", "[X] ทัณฑ์ทลายเกราะ");
            _tooltipBody.text = GameLocalization.Tf(
                "Cost: {0:0} STA  •  Cooldown: {1:0.#}s\nHeavy overhead cleave that applies <b>Sundered (+15% DMG)</b>.\n<color=#FFD166>★ Empowered (100 Valor):</color> Shockwave stun + bonus armor shred!",
                "ใช้สตามิน่า: {0:0}  •  คูลดาวน์: {1:0.#} วิ\nฟาดดาบหนักทำให้เป้าหมายติดสถานะ <b>เกราะแตก (รับดาเมจ +15%)</b>\n<color=#FFD166>★ พลังเต็มพิกัด (100 Valor):</color> คลื่นกระแทกสตั๊นและทลายเกราะรุนแรงขึ้น!",
                spec.StaminaCost, spec.CooldownSeconds);
        }

        if (slotRt != null)
            _tooltipRect.position = slotRt.TransformPoint(new Vector3(0f, slotRt.rect.height * 0.5f + 14f, 0f));
        _tooltipObj.SetActive(true);
    }

    internal void OnSkillHoverExit(int skillIndex)
    {
        if (_hoveredSkillIdx == skillIndex)
        {
            _hoveredSkillIdx = 0;
            if (_tooltipObj != null && _tooltipObj.activeSelf)
                _tooltipObj.SetActive(false);
        }
    }

    private void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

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
            hudRoot.SetActive(shouldShow);

        if (!shouldShow) return;

        bool isElara = skills.CharacterIdentity == CharacterIdentityId.Elara;
        if (_lastIconHero != skills.CharacterIdentity)
        {
            _lastIconHero = skills.CharacterIdentity;
            if (_skill1IconImg != null)
                _skill1IconImg.sprite = GrimoireTheme.GetRpgIcon(isElara ? "Icon_IceShard" : "Icon_Fireball");
            if (_skill2IconImg != null)
                _skill2IconImg.sprite = GrimoireTheme.GetRpgIcon(isElara ? "Icon_Fireball" : "Icon_Battleaxe");
        }

        bool inSafe = player.IsInSafeZone || SafeZone.IsPointInAnySafeZone(player.transform.position);
        bool drawn = player.IsWeaponDrawn || isElara;
        bool dead = player.IsDead;
        float valor = skills.CurrentValor;
        float maxValor = Mathf.Max(1f, skills.MaxValor);
        bool empowered = skills.IsEmpoweredReady && !inSafe && !dead;
        bool poiseActive = skills.IsValorPoiseActive && !inSafe && !dead;

        // 1. Header & Resource Bar (Aegis Valor / Astral Resonance)
        if (characterHeaderText != null)
            characterHeaderText.text = $"{skills.CharacterName.ToUpperInvariant()}  •  {CharacterSkillCatalog.GetResourceShortTag(skills.CharacterIdentity)}";

        if (valorValueText != null)
            valorValueText.text = $"{Mathf.RoundToInt(valor)}/{Mathf.RoundToInt(maxValor)}";

        if (valorFillImage != null)
        {
            valorFillImage.fillAmount = Mathf.Clamp01(valor / maxValor);
            valorFillImage.color = isElara
                ? (empowered ? ArcaneStarlight : (poiseActive ? ArcaneViolet : ArcaneCyan))
                : (empowered ? ValorGold : (poiseActive ? ValorAmber : ValorCrimson));
        }

        if (valorStateBadgeText != null)
        {
            if (inSafe)
            {
                valorStateBadgeText.text = GameLocalization.T("SAFE ZONE", "เขตปลอดภัย");
                valorStateBadgeText.color = new Color(0.32f, 0.96f, 0.72f, 1f);
            }
            else if (!drawn)
            {
                valorStateBadgeText.text = GameLocalization.T("PRESS [1] DRAW", "กด [1] ชักดาบ");
                valorStateBadgeText.color = new Color(1f, 0.68f, 0.30f, 1f);
            }
            else if (empowered)
            {
                valorStateBadgeText.text = GameLocalization.T("EMPOWERED READY!", "พลังเต็มพิกัดพร้อมใช้!");
                valorStateBadgeText.color = isElara ? ArcaneStarlight : ValorGold;
            }
            else if (poiseActive)
            {
                valorStateBadgeText.text = isElara
                    ? GameLocalization.T("SURGE  •  ARCANE FLOW", "คลื่นเวทย์  •  โฟลว์อาร์เคน")
                    : GameLocalization.T("POISE  •  BLK -20%", "เกราะแกร่ง  •  กัน -20%");
                valorStateBadgeText.color = isElara ? ArcaneViolet : ValorAmber;
            }
            else
            {
                valorStateBadgeText.text = isElara
                    ? GameLocalization.T("LEYLINE ATTUNEMENT", "ผสานพลังเลย์ไลน์")
                    : GameLocalization.T("OATH OF SUNBLADE", "คำสัตย์ดาบตะวัน");
                valorStateBadgeText.color = new Color(0.75f, 0.78f, 0.84f, 1f);
            }
        }

        if (panelBorderImage != null)
        {
            if (empowered)
            {
                float pulse = 0.75f + 0.25f * Mathf.Sin(Time.unscaledTime * 6f);
                panelBorderImage.color = Color.Lerp(BorderNormal, isElara ? ArcaneStarlight : BorderEmpowered, pulse);
            }
            else
            {
                panelBorderImage.color = inSafe || !drawn ? BorderMuted : BorderNormal;
            }
        }

        // 2. Skill 1 ([Q])
        var spec1 = CharacterSkillCatalog.GetSpec(skills.CharacterIdentity, SkillSlotIndex.Skill1);
        UpdateSkillSlot(
            skills,
            player,
            SkillSlotIndex.Skill1,
            spec1,
            skills.Skill1Key.ToString().ToUpperInvariant(),
            isElara ? GameLocalization.T("Nova", "โนวา") : GameLocalization.T("Cyclone", "พายุเพลิง"),
            inSafe,
            drawn,
            dead,
            empowered,
            skill1BorderImage,
            skill1CooldownOverlay,
            skill1KeyText,
            skill1NameText,
            skill1CooldownText,
            skill1CostText);

        // 3. Skill 2 ([X])
        var spec2 = CharacterSkillCatalog.GetSpec(skills.CharacterIdentity, SkillSlotIndex.Skill2);
        UpdateSkillSlot(
            skills,
            player,
            SkillSlotIndex.Skill2,
            spec2,
            skills.Skill2Key.ToString().ToUpperInvariant(),
            isElara ? GameLocalization.T("Comet", "ดาวตก") : GameLocalization.T("Breaker", "ทลายเกราะ"),
            inSafe,
            drawn,
            dead,
            empowered,
            skill2BorderImage,
            skill2CooldownOverlay,
            skill2KeyText,
            skill2NameText,
            skill2CooldownText,
            skill2CostText);

        if (_skill1IconImg != null)
            _skill1IconImg.color = (!inSafe && drawn && !dead) ? new Color(1f, 1f, 1f, 0.56f) : new Color(0.6f, 0.6f, 0.6f, 0.24f);
        if (_skill2IconImg != null)
            _skill2IconImg.color = (!inSafe && drawn && !dead) ? new Color(1f, 1f, 1f, 0.56f) : new Color(0.6f, 0.6f, 0.6f, 0.24f);
    }

    private static void UpdateSkillSlot(
        PlayerSkillController skills,
        PlayerCombat player,
        SkillSlotIndex slot,
        CharacterSkillSpec spec,
        string keyLabel,
        string shortName,
        bool inSafe,
        bool drawn,
        bool dead,
        bool empowered,
        Image borderImg,
        Image cdOverlay,
        TMP_Text keyTxt,
        TMP_Text nameTxt,
        TMP_Text cdTxt,
        TMP_Text costTxt)
    {
        float cdRemain = skills.GetCooldownRemaining(slot);
        float cdNorm = skills.GetCooldownNormalized(slot);
        bool onCd = cdRemain > 0.02f;
        bool enoughSta = player.CurrentStamina + 0.01f >= spec.StaminaCost;
        bool usable = !inSafe && drawn && !dead && !onCd && enoughSta;

        if (keyTxt != null)
            keyTxt.text = $"[{keyLabel}]";

        if (nameTxt != null)
        {
            nameTxt.text = shortName;
            bool centerBadgeShown = onCd || inSafe;
            Color c = usable ? Color.white : new Color(0.62f, 0.65f, 0.70f, 1f);
            if (centerBadgeShown) c.a = 0.18f;
            nameTxt.color = c;
        }

        if (costTxt != null)
        {
            costTxt.text = $"{spec.StaminaCost:0} STA";
            costTxt.color = enoughSta
                ? new Color(0.56f, 0.90f, 1f, 1f)
                : new Color(1f, 0.36f, 0.32f, 1f);
        }

        if (cdOverlay != null)
        {
            if (onCd)
            {
                cdOverlay.fillAmount = cdNorm;
                cdOverlay.color = new Color(0.05f, 0.06f, 0.10f, 0.78f);
            }
            else if (inSafe || !drawn || dead)
            {
                cdOverlay.fillAmount = 1f;
                cdOverlay.color = new Color(0.06f, 0.07f, 0.10f, 0.56f);
            }
            else if (!enoughSta)
            {
                cdOverlay.fillAmount = 1f;
                cdOverlay.color = new Color(0.45f, 0.08f, 0.08f, 0.42f);
            }
            else
            {
                cdOverlay.fillAmount = 0f;
            }
        }

        if (cdTxt != null)
        {
            if (onCd)
            {
                cdTxt.text = cdRemain >= 10f ? $"{cdRemain:0}" : $"{cdRemain:0.0}";
                cdTxt.gameObject.SetActive(true);
            }
            else if (inSafe)
            {
                cdTxt.text = GameLocalization.T("SAFE", "ปลอดภัย");
                cdTxt.gameObject.SetActive(true);
            }
            else
            {
                cdTxt.gameObject.SetActive(false);
            }
        }

        if (borderImg != null)
        {
            if (empowered && usable)
                borderImg.color = BorderEmpowered;
            else if (usable)
                borderImg.color = spec.AccentColor;
            else
                borderImg.color = BorderMuted;
        }
    }
}

public sealed class AureliaSkillHoverRelay : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
{
    public AureliaSkillHudUI owner;
    public int skillIndex;

    public void OnPointerEnter(PointerEventData eventData)
    {
        owner?.OnSkillHoverEnter(skillIndex, transform as RectTransform);
    }

    public void OnPointerExit(PointerEventData eventData)
    {
        owner?.OnSkillHoverExit(skillIndex);
    }
}
