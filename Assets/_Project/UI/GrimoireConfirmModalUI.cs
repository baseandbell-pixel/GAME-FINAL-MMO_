using System;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

/// <summary>
/// กล่องยืนยันกลางสไตล์ Dark-Fantasy Grimoire (Shared Confirmation Modal):
///   - ใช้ร่วมกันทุกจุดที่มีความเสี่ยง (Delete Profile, Leave Lobby, Kick Player, Return to Lobby, Quit Game)
///   - รองรับ [Esc] ยกเลิก, ล็อกอินพุตผ่าน GameplayInput Blocker, 2 ภาษา EN/TH, Zero OnGUI()
/// </summary>
[DisallowMultipleComponent]
public sealed class GrimoireConfirmModalUI : MonoBehaviour
{
    public static GrimoireConfirmModalUI Instance { get; private set; }
    public static bool IsAnyOpen => Instance != null && Instance._isOpen;

    private const string BlockerName = "GrimoireConfirmModal";

    private static readonly Color GoldBright = new Color(0.98f, 0.85f, 0.46f, 1f);
    private static readonly Color IvoryText = new Color(0.96f, 0.94f, 0.89f, 1f);
    private static readonly Color DangerText = new Color(1.00f, 0.78f, 0.72f, 1f);

    private GameObject _root;
    private CanvasGroup _group;
    private Text _titleText;
    private Text _bodyText;
    private Image _iconImg;
    private Image _confirmBtnImg;
    private Text _confirmBtnLabel;
    private Text _cancelBtnLabel;

    private Action _onConfirm;
    private Action _onCancel;
    private bool _isOpen;
    private bool _pushedBlocker;
    private Font _font;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        Instance = null;
    }

    public static GrimoireConfirmModalUI EnsureExists()
    {
        if (Instance != null) return Instance;
        var existing = FindAnyObjectByType<GrimoireConfirmModalUI>();
        if (existing != null)
        {
            Instance = existing;
            return existing;
        }
        var go = new GameObject("[GrimoireConfirmModalUI]");
        DontDestroyOnLoad(go);
        return go.AddComponent<GrimoireConfirmModalUI>();
    }

    public static void Show(
        string title,
        string body,
        string confirmLabel,
        string cancelLabel,
        Action onConfirm,
        bool isDanger = false,
        Action onCancel = null)
    {
        EnsureExists().OpenInternal(title, body, confirmLabel, cancelLabel, onConfirm, isDanger, onCancel);
    }

    public static void CloseIfOpen()
    {
        if (Instance != null && Instance._isOpen)
            Instance.Dismiss(invokeCancel: false);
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
        BuildUi();
    }

    private void OnDestroy()
    {
        if (_pushedBlocker)
        {
            GameplayInput.PopBlocker(BlockerName);
            _pushedBlocker = false;
        }
        if (Instance == this) Instance = null;
    }

    private void Update()
    {
        if (!_isOpen) return;

        if (Cursor.lockState != CursorLockMode.None || !Cursor.visible)
        {
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }

        if (_group != null && _group.alpha < 1f)
            _group.alpha = Mathf.MoveTowards(_group.alpha, 1f, Time.unscaledDeltaTime * 7.5f);

        var kb = Keyboard.current;
        if (kb != null && kb.escapeKey.wasPressedThisFrame)
        {
            GameplayInput.MarkEscapeConsumed();
            GameAudioManager.Play(GameSfxCue.UiClose);
            Dismiss(invokeCancel: true);
        }
    }

    private void OpenInternal(
        string title,
        string body,
        string confirmLabel,
        string cancelLabel,
        Action onConfirm,
        bool isDanger,
        Action onCancel)
    {
        if (_root == null) BuildUi();

        _onConfirm = onConfirm;
        _onCancel = onCancel;
        _isOpen = true;

        if (!_pushedBlocker)
        {
            GameplayInput.PushBlocker(BlockerName);
            _pushedBlocker = true;
        }

        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;

        if (_titleText != null)
        {
            _titleText.text = title ?? string.Empty;
            _titleText.color = isDanger ? new Color(1f, 0.56f, 0.44f, 1f) : GoldBright;
        }
        if (_bodyText != null) _bodyText.text = body ?? string.Empty;
        if (_confirmBtnLabel != null)
        {
            _confirmBtnLabel.text = string.IsNullOrEmpty(confirmLabel)
                ? GameLocalization.T("Confirm", "ยืนยัน")
                : confirmLabel;
            _confirmBtnLabel.color = isDanger ? DangerText : GoldBright;
        }
        if (_cancelBtnLabel != null)
        {
            _cancelBtnLabel.text = string.IsNullOrEmpty(cancelLabel)
                ? GameLocalization.T("Cancel", "ยกเลิก")
                : cancelLabel;
        }
        if (_confirmBtnImg != null)
            _confirmBtnImg.color = isDanger ? new Color(1.18f, 0.70f, 0.66f, 1f) : Color.white;
        if (_iconImg != null)
        {
            Sprite icon = isDanger ? GrimoireTheme.GetWaxSealSprite() : GrimoireTheme.GetIconLevelStar();
            _iconImg.sprite = icon;
            _iconImg.gameObject.SetActive(icon != null);
        }

        if (_group != null) _group.alpha = 0f;
        _root.SetActive(true);
        GameAudioManager.Play(isDanger ? GameSfxCue.Warning : GameSfxCue.UiOpen);
    }

    private void Dismiss(bool invokeCancel)
    {
        _isOpen = false;
        if (_root != null) _root.SetActive(false);

        if (_pushedBlocker)
        {
            GameplayInput.PopBlocker(BlockerName);
            _pushedBlocker = false;
        }

        Action cancelCb = _onCancel;
        _onConfirm = null;
        _onCancel = null;

        if (invokeCancel) cancelCb?.Invoke();
    }

    private void OnClickConfirm()
    {
        if (!_isOpen) return;
        GameAudioManager.Play(GameSfxCue.UiClick);
        Action cb = _onConfirm;
        Dismiss(invokeCancel: false);
        cb?.Invoke();
    }

    private void OnClickCancel()
    {
        if (!_isOpen) return;
        GameAudioManager.Play(GameSfxCue.UiClose);
        Dismiss(invokeCancel: true);
    }

    private void BuildUi()
    {
        var canvasGo = new GameObject("GrimoireConfirmCanvas");
        canvasGo.transform.SetParent(transform, false);
        // บังคับ sortingOrder = 950 (อยู่บนสุดเหนือ CharacterSelectPopupUI และทุกหน้าต่าง Modal ในเกม)
        var confirmCanvas = UITheme.ConfigureCanvas(canvasGo, 950, addRaycaster: true);
        if (confirmCanvas != null)
        {
            confirmCanvas.renderMode = RenderMode.ScreenSpaceOverlay;
            confirmCanvas.overrideSorting = true;
            confirmCanvas.sortingOrder = 950;
        }

        _root = new GameObject("ConfirmScrim", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(CanvasGroup));
        _root.transform.SetParent(canvasGo.transform, false);
        var scrimRt = (RectTransform)_root.transform;
        scrimRt.anchorMin = Vector2.zero;
        scrimRt.anchorMax = Vector2.one;
        scrimRt.offsetMin = Vector2.zero;
        scrimRt.offsetMax = Vector2.zero;

        var scrimImg = _root.GetComponent<Image>();
        scrimImg.color = new Color(0.015f, 0.012f, 0.010f, 0.76f);
        scrimImg.raycastTarget = true;

        _group = _root.GetComponent<CanvasGroup>();
        _group.alpha = 1f;

        // กล่องคำยืนยัน Grimoire_TooltipDark
        var cardGo = new GameObject("ConfirmCard", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        cardGo.transform.SetParent(_root.transform, false);
        var crt = (RectTransform)cardGo.transform;
        crt.anchorMin = crt.anchorMax = crt.pivot = new Vector2(0.5f, 0.5f);
        crt.anchoredPosition = Vector2.zero;
        crt.sizeDelta = new Vector2(540f, 290f);

        var cardImg = cardGo.GetComponent<Image>();
        Sprite plaque = GrimoireTheme.GetTooltipDarkSprite();
        if (plaque != null)
            GrimoireTheme.ApplySliced(cardImg, plaque, new Color(0.92f, 0.86f, 0.78f, 0.99f));
        else
            UITheme.ApplySlicedStyle(cardImg, new Color(0.08f, 0.065f, 0.052f, 0.98f));
        UITheme.AddShadow(cardGo, 8f);

        // ตราประดับด้านบน
        var icGo = new GameObject("HeaderCrest", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        icGo.transform.SetParent(crt, false);
        var irt = (RectTransform)icGo.transform;
        irt.anchorMin = irt.anchorMax = irt.pivot = new Vector2(0.5f, 1f);
        irt.anchoredPosition = new Vector2(0f, -20f);
        irt.sizeDelta = new Vector2(38f, 38f);
        _iconImg = icGo.GetComponent<Image>();
        _iconImg.preserveAspect = true;
        _iconImg.raycastTarget = false;

        _titleText = MakeText(crt, "Title", "CONFIRM ACTION", 22, FontStyle.Bold, TextAnchor.MiddleCenter, GoldBright);
        var trt = _titleText.rectTransform;
        trt.anchorMin = trt.anchorMax = trt.pivot = new Vector2(0.5f, 1f);
        trt.anchoredPosition = new Vector2(0f, -66f);
        trt.sizeDelta = new Vector2(476f, 34f);
        UITheme.AddOutline(_titleText.gameObject);

        // เส้นคั่นลายทอง
        Sprite divSp = GrimoireTheme.GetDividerGoldSprite();
        var divGo = new GameObject("Divider", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        divGo.transform.SetParent(crt, false);
        var divImg = divGo.GetComponent<Image>();
        divImg.raycastTarget = false;
        var drt = divImg.rectTransform;
        drt.anchorMin = drt.anchorMax = drt.pivot = new Vector2(0.5f, 1f);
        if (divSp != null)
        {
            divImg.sprite = divSp;
            divImg.preserveAspect = true;
            divImg.color = new Color(0.95f, 0.84f, 0.58f, 0.82f);
            drt.anchoredPosition = new Vector2(0f, -104f);
            drt.sizeDelta = new Vector2(360f, 18f);
        }
        else
        {
            divImg.color = new Color(0.80f, 0.66f, 0.36f, 0.32f);
            drt.anchoredPosition = new Vector2(0f, -110f);
            drt.sizeDelta = new Vector2(420f, 1.5f);
        }

        _bodyText = MakeText(crt, "Body", "", 15, FontStyle.Normal, TextAnchor.MiddleCenter, IvoryText);
        _bodyText.horizontalOverflow = HorizontalWrapMode.Wrap;
        _bodyText.lineSpacing = 1.22f;
        var brt = _bodyText.rectTransform;
        brt.anchorMin = brt.anchorMax = brt.pivot = new Vector2(0.5f, 1f);
        brt.anchoredPosition = new Vector2(0f, -126f);
        brt.sizeDelta = new Vector2(464f, 82f);

        // ปุ่ม Cancel (ซ้าย) + Confirm (ขวา)
        var cancelGo = new GameObject("CancelBtn", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Button));
        cancelGo.transform.SetParent(crt, false);
        var clRt = (RectTransform)cancelGo.transform;
        clRt.anchorMin = clRt.anchorMax = clRt.pivot = new Vector2(0.5f, 0f);
        clRt.anchoredPosition = new Vector2(-116f, 26f);
        clRt.sizeDelta = new Vector2(204f, 46f);
        var cancelBtn = cancelGo.GetComponent<Button>();
        GrimoireTheme.ApplySpriteSwapWoodButton(cancelBtn, cancelGo.GetComponent<Image>());
        cancelBtn.onClick.AddListener(OnClickCancel);

        _cancelBtnLabel = MakeText(clRt, "Label", "Cancel", 14, FontStyle.Bold, TextAnchor.MiddleCenter, IvoryText);
        Stretch(_cancelBtnLabel.rectTransform, 6f);
        UITheme.AddOutline(_cancelBtnLabel.gameObject);

        var confirmGo = new GameObject("ConfirmBtn", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Button));
        confirmGo.transform.SetParent(crt, false);
        var cfRt = (RectTransform)confirmGo.transform;
        cfRt.anchorMin = cfRt.anchorMax = cfRt.pivot = new Vector2(0.5f, 0f);
        cfRt.anchoredPosition = new Vector2(116f, 26f);
        cfRt.sizeDelta = new Vector2(204f, 46f);
        _confirmBtnImg = confirmGo.GetComponent<Image>();
        var confirmBtn = confirmGo.GetComponent<Button>();
        GrimoireTheme.ApplySpriteSwapWoodButton(confirmBtn, _confirmBtnImg);
        confirmBtn.onClick.AddListener(OnClickConfirm);

        _confirmBtnLabel = MakeText(cfRt, "Label", "Confirm", 14, FontStyle.Bold, TextAnchor.MiddleCenter, GoldBright);
        Stretch(_confirmBtnLabel.rectTransform, 6f);
        UITheme.AddOutline(_confirmBtnLabel.gameObject);

        _root.SetActive(false);
    }

    private Text MakeText(Transform parent, string name, string content, int size, FontStyle style, TextAnchor align, Color color)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
        go.transform.SetParent(parent, false);
        var t = go.GetComponent<Text>();
        t.font = _font != null ? _font : UITheme.GetFont();
        t.text = content;
        t.fontSize = size;
        t.fontStyle = style;
        t.alignment = align;
        t.color = color;
        t.raycastTarget = false;
        GameLocalization.EnsureThaiVerticalSafe(t);
        return t;
    }

    private static void Stretch(RectTransform rt, float pad)
    {
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = new Vector2(pad, pad);
        rt.offsetMax = new Vector2(-pad, -pad);
    }
}
