using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

/// <summary>
/// ตัวควบคุมป้ายแจ้งเตือนปุ่มโต้ตอบกลาง ([E] เก็บของ/เปิดกล่อง/หินเทเลพอร์ต, [G] คุย NPC, [Hold G] ชุบเพื่อน)
/// ใช้ uGUI Canvas Prefab ที่แก้ไขหน้าตา ตำแหน่ง สี ฟอนต์ได้โดยตรงใน Unity Inspector/Scene (แทน OnGUI เก่าทั้งหมด)
/// </summary>
[DisallowMultipleComponent]
public sealed class InteractionPromptUI : MonoBehaviour
{
    public static InteractionPromptUI Instance { get; private set; }

    [Header("Editable Unity Canvas References (แก้ไขหน้าตาใน Prefab/Scene ได้โดยตรง)")]
    [SerializeField] private GameObject promptRoot;
    [SerializeField] private Image borderImage;
    [SerializeField] private Image keyBadgeBackground;
    [SerializeField] private TMP_Text keyBadgeText;
    [SerializeField] private TMP_Text actionLabelText;
    [SerializeField] private GameObject holdProgressRoot;
    [SerializeField] private Image holdProgressFill;

    // แคชค่าเดิมสำหรับ Zero-GC Dirty Check
    private IWorldInteractable _lastTarget;
    private Key _lastKey = Key.None;
    private bool _lastRequiresHold;
    private GameLanguage _lastLanguage = (GameLanguage)(-1);
    private string _lastLabel;
    private Color _lastAccent;

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;
        ApplyGrimoireTheme();
        if (promptRoot != null)
        {
            foreach (Graphic g in promptRoot.GetComponentsInChildren<Graphic>(true))
            {
                if (g != null) g.raycastTarget = false;
            }
            promptRoot.SetActive(false);
        }
        if (holdProgressRoot != null) holdProgressRoot.SetActive(false);
    }

    private static Sprite s_solidWhiteSprite;

    private static Sprite GetSolidWhiteSprite()
    {
        if (s_solidWhiteSprite != null) return s_solidWhiteSprite;
        Texture2D tex = Texture2D.whiteTexture;
        s_solidWhiteSprite = Sprite.Create(tex, new Rect(0f, 0f, tex.width, tex.height), new Vector2(0.5f, 0.5f));
        return s_solidWhiteSprite;
    }

    private void EnsureHoldBarSprite()
    {
        if (holdProgressFill != null)
        {
            if (holdProgressFill.sprite == null)
                holdProgressFill.sprite = GetSolidWhiteSprite();
            holdProgressFill.type = Image.Type.Filled;
            holdProgressFill.fillMethod = Image.FillMethod.Horizontal;
            holdProgressFill.fillOrigin = (int)Image.OriginHorizontal.Left;
        }
        if (holdProgressRoot != null)
        {
            var rt = holdProgressRoot.GetComponent<RectTransform>();
            if (rt != null && rt.sizeDelta.y < 12f)
                rt.sizeDelta = new Vector2(rt.sizeDelta.x, 12f);
        }
    }

    private void ApplyGrimoireTheme()
    {
        EnsureHoldBarSprite();
        if (promptRoot != null)
        {
            var bg = promptRoot.GetComponent<Image>();
            Sprite plaque = GrimoireTheme.GetTooltipDarkSprite();
            if (bg != null && plaque != null)
                GrimoireTheme.ApplySliced(bg, plaque, new Color(0.96f, 0.92f, 0.86f, 0.96f));
        }
        if (keyBadgeBackground != null)
        {
            Sprite slotSp = GrimoireTheme.GetSlotGoldSprite();
            if (slotSp != null)
                GrimoireTheme.ApplySliced(keyBadgeBackground, slotSp, Color.white);
        }
        if (keyBadgeText != null)
        {
            GameLocalization.EnsureTmpThaiSupport(keyBadgeText);
            keyBadgeText.color = GrimoireTheme.BrassGoldBright;
        }
        if (actionLabelText != null)
            GameLocalization.EnsureTmpThaiSupport(actionLabelText);
    }

    private bool _capturedDefaultBadge;
    private Sprite _defaultKeySprite;
    private Image.Type _defaultKeyType;
    private Vector2 _defaultKeySize;

    private void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    private void LateUpdate()
    {
        if (promptRoot == null) return;

        if (!_capturedDefaultBadge && keyBadgeBackground != null)
        {
            _capturedDefaultBadge = true;
            _defaultKeySprite = keyBadgeBackground.sprite;
            _defaultKeyType = keyBadgeBackground.type;
            _defaultKeySize = keyBadgeBackground.rectTransform.sizeDelta;
        }

        var player = PlayerCombat.Local;
        if (player == null || !player.IsSpawned || player.IsDead || GameplayInput.IsBlocked)
        {
            if (promptRoot.activeSelf)
            {
                promptRoot.SetActive(false);
                _lastTarget = null;
            }
            return;
        }

        IWorldInteractable target = InteractionManager.GetPrimaryDisplayTarget(out Key key);
        if (target == null)
        {
            if (promptRoot.activeSelf)
            {
                promptRoot.SetActive(false);
                _lastTarget = null;
            }
            return;
        }

        if (!promptRoot.activeSelf) promptRoot.SetActive(true);

        bool requiresHold = target.RequiresHold;
        GameLanguage curLang = GameLocalization.Current;
        bool langChanged = curLang != _lastLanguage;
        bool targetOrKeyChanged = !ReferenceEquals(target, _lastTarget) || key != _lastKey || requiresHold != _lastRequiresHold || langChanged;
        if (targetOrKeyChanged)
        {
            _lastTarget = target;
            _lastKey = key;
            _lastRequiresHold = requiresHold;
            _lastLanguage = curLang;

            Sprite keyCapSp = !requiresHold ? GrimoireTheme.GetKeyPromptSprite(key.ToString()) : null;
            if (keyBadgeBackground != null && _capturedDefaultBadge)
            {
                if (keyCapSp != null)
                {
                    keyBadgeBackground.sprite = keyCapSp;
                    keyBadgeBackground.type = Image.Type.Simple;
                    keyBadgeBackground.preserveAspect = true;
                    float targetW = key == Key.Space ? 86f : (key == Key.Tab ? 62f : _defaultKeySize.x);
                    keyBadgeBackground.rectTransform.sizeDelta = new Vector2(targetW, _defaultKeySize.y);
                }
                else
                {
                    keyBadgeBackground.sprite = _defaultKeySprite;
                    keyBadgeBackground.type = _defaultKeyType;
                    keyBadgeBackground.preserveAspect = false;
                    keyBadgeBackground.rectTransform.sizeDelta = _defaultKeySize;
                }
            }

            if (keyBadgeText != null)
            {
                bool showTxt = keyCapSp == null;
                keyBadgeText.gameObject.SetActive(showTxt);
                if (showTxt)
                {
                    keyBadgeText.text = requiresHold
                        ? GameLocalization.Tf("Hold {0}", "กดค้าง {0}", key)
                        : key.ToString();
                }
            }
        }

        string label = target.GetPromptLabel(player);
        if (actionLabelText != null && !string.Equals(label, _lastLabel, System.StringComparison.Ordinal))
        {
            _lastLabel = label;
            actionLabelText.text = label;
        }

        Color accent = target.GetPromptAccentColor(player);
        if (targetOrKeyChanged || accent != _lastAccent)
        {
            _lastAccent = accent;
            if (actionLabelText != null) actionLabelText.color = Color.Lerp(GrimoireTheme.ParchmentLight, accent, 0.55f);
            if (borderImage != null) borderImage.color = accent;
            if (keyBadgeBackground != null) keyBadgeBackground.color = Color.Lerp(Color.white, accent, 0.25f);
        }

        if (holdProgressRoot != null && holdProgressRoot.activeSelf != requiresHold)
            holdProgressRoot.SetActive(requiresHold);

        if (requiresHold && holdProgressFill != null)
        {
            if (holdProgressFill.sprite == null) EnsureHoldBarSprite();
            bool isHoldingThis = ReferenceEquals(InteractionManager.HoldingTarget, target);
            float progress = isHoldingThis ? InteractionManager.CurrentHoldProgress01 : 0f;
            holdProgressFill.fillAmount = progress;
            holdProgressFill.color = isHoldingThis
                ? Color.Lerp(accent, new Color(0.55f, 1.0f, 0.78f, 1f), progress * 0.5f)
                : new Color(accent.r, accent.g, accent.b, 0.35f);
            if (isHoldingThis && progress > 0.01f && actionLabelText != null && target is PlayerCombat downedAlly)
            {
                int pct = Mathf.Clamp(Mathf.RoundToInt(progress * 100f), 1, 100);
                string holdLbl = GameLocalization.Tf(
                    "♥ Reviving {0}... {1}%",
                    "♥ กำลังชุบชีวิต {0}... {1}%",
                    PartyManager.GetDisplayName(downedAlly), pct);
                _lastLabel = holdLbl;
                actionLabelText.text = holdLbl;
            }
        }
    }
}
