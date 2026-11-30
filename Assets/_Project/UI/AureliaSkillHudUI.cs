using TMPro;
using UnityEngine;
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

    public bool IsHudVisible => hudRoot != null && hudRoot.activeSelf;

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;
        if (hudRoot != null) hudRoot.SetActive(false);
    }

    private void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    private void Update()
    {
        var player = PlayerCombat.Local;
        var skills = PlayerSkillController.Local;
        bool shouldShow = player != null && player.IsSpawned && skills != null;

        if (hudRoot != null && hudRoot.activeSelf != shouldShow)
            hudRoot.SetActive(shouldShow);

        if (!shouldShow) return;

        bool inSafe = player.IsInSafeZone || SafeZone.IsPointInAnySafeZone(player.transform.position);
        bool drawn = player.IsWeaponDrawn;
        bool dead = player.IsDead;
        float valor = skills.CurrentValor;
        float maxValor = Mathf.Max(1f, skills.MaxValor);
        bool empowered = skills.IsEmpoweredReady && !inSafe && !dead;
        bool poiseActive = skills.IsValorPoiseActive && !inSafe && !dead;

        // 1. Header & Aegis Valor Bar
        if (characterHeaderText != null)
            characterHeaderText.text = $"{skills.CharacterName.ToUpperInvariant()}  •  VALOR";

        if (valorValueText != null)
            valorValueText.text = $"{Mathf.RoundToInt(valor)}/{Mathf.RoundToInt(maxValor)}";

        if (valorFillImage != null)
        {
            valorFillImage.fillAmount = Mathf.Clamp01(valor / maxValor);
            valorFillImage.color = empowered ? ValorGold : (poiseActive ? ValorAmber : ValorCrimson);
        }

        if (valorStateBadgeText != null)
        {
            if (inSafe)
            {
                valorStateBadgeText.text = "SAFE ZONE";
                valorStateBadgeText.color = new Color(0.32f, 0.96f, 0.72f, 1f);
            }
            else if (!drawn)
            {
                valorStateBadgeText.text = "PRESS [1] DRAW";
                valorStateBadgeText.color = new Color(1f, 0.68f, 0.30f, 1f);
            }
            else if (empowered)
            {
                valorStateBadgeText.text = "EMPOWERED READY!";
                valorStateBadgeText.color = ValorGold;
            }
            else if (poiseActive)
            {
                valorStateBadgeText.text = "POISE  •  BLK -20%";
                valorStateBadgeText.color = ValorAmber;
            }
            else
            {
                valorStateBadgeText.text = "OATH OF SUNBLADE";
                valorStateBadgeText.color = new Color(0.75f, 0.78f, 0.84f, 1f);
            }
        }

        if (panelBorderImage != null)
        {
            if (empowered)
            {
                float pulse = 0.75f + 0.25f * Mathf.Sin(Time.unscaledTime * 6f);
                panelBorderImage.color = Color.Lerp(BorderNormal, BorderEmpowered, pulse);
            }
            else
            {
                panelBorderImage.color = inSafe || !drawn ? BorderMuted : BorderNormal;
            }
        }

        // 2. Skill 1 ([Q] Crimson Cyclone)
        UpdateSkillSlot(
            skills,
            player,
            SkillSlotIndex.Skill1,
            AureliaSkillCatalog.CrimsonCyclone,
            skills.Skill1Key.ToString().ToUpperInvariant(),
            "Cyclone",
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

        // 3. Skill 2 ([X] Sovereign Breaker)
        UpdateSkillSlot(
            skills,
            player,
            SkillSlotIndex.Skill2,
            AureliaSkillCatalog.SovereignBreaker,
            skills.Skill2Key.ToString().ToUpperInvariant(),
            "Breaker",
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
                cdTxt.text = "SAFE";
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
