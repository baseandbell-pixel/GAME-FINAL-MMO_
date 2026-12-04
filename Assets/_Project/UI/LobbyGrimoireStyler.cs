using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

/// <summary>
/// ตัวคุมธีม Dark Fantasy Obsidian &amp; Antique Gold แบบรวมศูนย์สำหรับหน้าจอนอกเกมทั้งหมดในฉาก Lobby.unity:
///   - Login &amp; Register (SignInWindow / RegisterWindow / LoginBG)
///   - Main Menu (ฉาก 3D + เงาสโมคกี้ฝั่งซ้าย + ปุ่มเมนูสไตล์แปรงพู่กันทองคำ คง MenuButtonHoverEffect 100%)
///   - Create &amp; Join Room (กรอบ TooltipDark + ช่องกรอก SlotBronze + ปุ่มไม้ + Scrollbar ทองเหลืองกันห้องล้นจอ)
///   - Room Lobby 4 ที่นั่ง (ปุ่มไม้ 4 สถานะ + แถบสถานะสีทองงาช้าง)
///   - Credit Panel (กรอบ TooltipDark + เงาสโมคกี้โปร่งเห็นฉาก 3D)
///   - ปุ่มสลับภาษา EN ⇄ ไทย มุมขวาบนที่ใช้ได้ทันทีจากทุกหน้าจอนอกเกม
/// ทำงานแบบ Non-Destructive: คงปุ่ม ช่องกรอก และ Inspector Binding เดิมของฉาก Lobby.unity ไว้ครบ 100%
/// </summary>
[DisallowMultipleComponent]
public sealed class LobbyGrimoireStyler : MonoBehaviour
{
    public static readonly Color GoldBright = new Color(0.98f, 0.85f, 0.46f, 1f);
    public static readonly Color GoldAntique = new Color(0.78f, 0.64f, 0.36f, 1f);
    public static readonly Color IvoryText = new Color(0.96f, 0.94f, 0.89f, 1f);
    public static readonly Color MutedGoldText = new Color(0.76f, 0.70f, 0.58f, 0.92f);
    public static readonly Color ObsidianCardTint = new Color(0.84f, 0.78f, 0.70f, 0.96f);
    public static readonly Color ObsidianInputTint = new Color(0.78f, 0.72f, 0.64f, 0.96f);

    private GUIControl _gui;
    private bool _styled;

    private GameObject _langPillRoot;
    private Text _langPillLabel;

    private readonly List<Texture2D> _genTextures = new List<Texture2D>();
    private readonly List<Sprite> _genSprites = new List<Sprite>();
    private Sprite _leftScrimSprite;
    private Sprite _brushHoverSprite;

    public void Initialize(GUIControl gui)
    {
        _gui = gui;
        if (_styled || _gui == null) return;
        _styled = true;

        try
        {
            GameLocalization.EnsureLoaded();
            BuildProceduralSprites();

            StyleLoginAndRegister();
            StyleMainMenu();
            StyleCreateRoomPanel();
            StyleLobbyPanel();
            StyleCreditPanel();
            StyleDebugStatusText();
            BuildFloatingLanguageToggle();

            GameLocalization.LanguageChanged += OnLanguageChanged;
            RefreshLanguageToggle();
        }
        catch (System.Exception ex)
        {
            Debug.LogWarning("[LobbyGrimoireStyler] Non-fatal styling warning: " + ex.Message);
        }
    }

    private void OnDestroy()
    {
        GameLocalization.LanguageChanged -= OnLanguageChanged;
        for (int i = 0; i < _genSprites.Count; i++)
            if (_genSprites[i] != null) Destroy(_genSprites[i]);
        _genSprites.Clear();
        for (int i = 0; i < _genTextures.Count; i++)
            if (_genTextures[i] != null) Destroy(_genTextures[i]);
        _genTextures.Clear();
    }

    private void Update()
    {
        if (_langPillRoot == null || _gui == null) return;

        // ซ่อนปุ่มสลับภาษาชั่วคราวเมื่อหน้า Settings หรือ 3D Character Select เปิดอยู่ (เพราะหน้าเหล่านั้นมีปุ่มสลับภาษาของตัวเอง)
        bool optionsOpen = _gui.optionsPanel != null && _gui.optionsPanel.activeInHierarchy;
        bool charSelectOpen = CharacterSelectPopupUI.Instance != null && CharacterSelectPopupUI.Instance.IsOpen;
        bool shouldShow = !optionsOpen && !charSelectOpen;
        if (_langPillRoot.activeSelf != shouldShow)
            _langPillRoot.SetActive(shouldShow);
    }

    private void OnLanguageChanged()
    {
        RefreshLanguageToggle();
        RefreshLocalizedStaticButtons();
        RefreshMainMenuProfilePill();
    }

    // ------------------------------------------------------------------ 1. Login & Register

    private void StyleLoginAndRegister()
    {
        if (_gui.loginBG != null)
        {
            // เติมเลเยอร์สโมคกี้บรอนซ์เข้มและลายหนังบางๆ ทับภาพพื้นหลัง Login เพื่อให้เข้าโทน Dark Fantasy
            EnsureOverlayLayer(_gui.loginBG.transform, "DarkFantasyVignette", new Color(0.05f, 0.04f, 0.032f, 0.56f), null, tiled: false);
            Sprite leatherTile = GrimoireTheme.GetBgLeatherTileSprite();
            if (leatherTile != null)
                EnsureOverlayLayer(_gui.loginBG.transform, "DarkFantasyLeatherGrain", new Color(0.55f, 0.44f, 0.34f, 0.11f), leatherTile, tiled: true);
        }

        StyleModalCard(_gui.signInWindow, addTopDivider: true);
        StyleModalCard(_gui.registerWindow, addTopDivider: true);

        StyleTmpInput(_gui.loginEmailInput);
        StyleTmpInput(_gui.loginPassInput);
        StyleTmpInput(_gui.regAccountInput);
        StyleTmpInput(_gui.regEmailInput);
        StyleTmpInput(_gui.regPassInput);

        StyleWoodButton(_gui.emailLoginButton, GoldBright);
        StyleWoodButton(_gui.guestLoginButton, IvoryText);
        StyleWoodButton(_gui.goToRegisterButton, MutedGoldText);
        StyleWoodButton(_gui.registerOkButton, GoldBright);
        StyleWoodButton(_gui.registerCancelButton, IvoryText);

        // ปุ่ม Google Sign-In: ถ้าใช้ภาพโลโก้ Google เดิมอยู่ให้เติมแค่ขอบทองบางๆ + ฟอนต์ไทย เพื่อไม่บังโลโก้ Google
        if (_gui.signInbutton != null)
        {
            EnsureAllTmpThai(_gui.signInbutton.gameObject);
            var img = _gui.signInbutton.GetComponent<Image>();
            bool looksLikeGoogleBrand = img != null && img.sprite != null &&
                (img.sprite.name.IndexOf("google", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                 img.sprite.name.IndexOf("android_", System.StringComparison.OrdinalIgnoreCase) >= 0);
            if (!looksLikeGoogleBrand)
                StyleWoodButton(_gui.signInbutton, IvoryText);
        }

        BuildOutOfGameVersionBadge(_gui.loginBG != null ? _gui.loginBG.transform : _gui.transform);
        BuildForgotPasswordLink();
        BuildRegisterConfirmPasswordField();
        AttachPasswordRevealButton(_gui.loginPassInput);
        AttachPasswordRevealButton(_gui.regPassInput);
        AttachPasswordRevealButton(_gui.regConfirmPassInput);
        BuildMainMenuProfilePill();
    }

    private GameObject _menuProfilePillRoot;
    private Image _menuProfileAvatar;
    private Text _menuProfileNameText;
    private Text _menuProfileSubText;
    private Text _menuSignOutBtnText;
    private Text _forgotPassBtnText;
    private Text _regConfirmLblText;

    private void BuildForgotPasswordLink()
    {
        if (_gui == null || _gui.signInWindow == null) return;
        if (_gui.signInWindow.transform.Find("Btn_ForgotPassword") != null) return;

        var go = new GameObject("Btn_ForgotPassword", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Button));
        go.transform.SetParent(_gui.signInWindow.transform, false);
        var rt = (RectTransform)go.transform;
        rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
        rt.anchoredPosition = new Vector2(88f, -14f);
        rt.sizeDelta = new Vector2(174f, 26f);

        var bg = go.GetComponent<Image>();
        bg.color = new Color(0f, 0f, 0f, 0.004f);
        var btn = go.GetComponent<Button>();
        btn.targetGraphic = bg;
        btn.onClick.AddListener(() =>
        {
            if (_gui != null)
            {
                _gui.PlayButtonClickSound();
                _gui.OnClickForgotPassword();
            }
        });

        var lblGo = new GameObject("Lbl", typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
        lblGo.transform.SetParent(rt, false);
        _forgotPassBtnText = lblGo.GetComponent<Text>();
        _forgotPassBtnText.font = UITheme.GetFont();
        _forgotPassBtnText.fontSize = 12;
        _forgotPassBtnText.fontStyle = FontStyle.Italic;
        _forgotPassBtnText.alignment = TextAnchor.MiddleRight;
        _forgotPassBtnText.color = GoldBright;
        _forgotPassBtnText.raycastTarget = false;
        GameLocalization.EnsureThaiVerticalSafe(_forgotPassBtnText);
        UITheme.AddOutline(lblGo);
        Stretch(_forgotPassBtnText.rectTransform, 2f);
        RefreshForgotPassLabel();
    }

    private void RefreshForgotPassLabel()
    {
        if (_forgotPassBtnText != null)
            _forgotPassBtnText.text = GameLocalization.T("Forgot Password?", "ลืมรหัสผ่าน?");
        if (_regConfirmLblText != null)
            _regConfirmLblText.text = GameLocalization.T("Confirm", "ยืนยันรหัส");
    }

    private void BuildRegisterConfirmPasswordField()
    {
        if (_gui == null || _gui.registerWindow == null || _gui.regPassInput == null) return;
        if (_gui.regConfirmPassInput != null) return;

        Transform regParent = _gui.regPassInput.transform.parent;
        var cloneGo = Instantiate(_gui.regPassInput.gameObject, regParent);
        cloneGo.name = "Input_RegConfirmPass";

        // ลบปุ่ม Reveal เดิมถ้าติดมากับการโคลน
        Transform oldRev = cloneGo.transform.Find("PasswordRevealBtn");
        if (oldRev != null) Destroy(oldRev.gameObject);

        var passRt = _gui.regPassInput.GetComponent<RectTransform>();
        var cloneRt = cloneGo.GetComponent<RectTransform>();
        if (passRt != null && cloneRt != null)
        {
            cloneRt.anchorMin = passRt.anchorMin;
            cloneRt.anchorMax = passRt.anchorMax;
            cloneRt.pivot = passRt.pivot;
            cloneRt.sizeDelta = new Vector2(passRt.sizeDelta.x, Mathf.Min(passRt.sizeDelta.y, 46f));
            cloneRt.anchoredPosition = new Vector2(passRt.anchoredPosition.x, passRt.anchoredPosition.y - 62f);
        }

        var confirmInput = cloneGo.GetComponent<TMP_InputField>();
        if (confirmInput != null)
        {
            confirmInput.text = "";
            confirmInput.contentType = TMP_InputField.ContentType.Password;
            confirmInput.characterValidation = TMP_InputField.CharacterValidation.None;
            confirmInput.lineType = TMP_InputField.LineType.SingleLine;
            confirmInput.customCaretColor = true;
            confirmInput.caretColor = GoldBright;
            confirmInput.onSubmit.RemoveAllListeners();
            confirmInput.onSubmit.AddListener(_ => { if (_gui != null) _gui.OnClickRegisterOK(); });
            if (confirmInput.placeholder is TMP_Text ph)
            {
                GameLocalization.EnsureTmpThaiSupport(ph);
                ph.text = GameLocalization.T("Confirm password...", "ยืนยันรหัสผ่านอีกครั้ง...");
            }
            StyleTmpInput(confirmInput);
            _gui.regConfirmPassInput = confirmInput;
        }

        // ป้ายชื่อ Confirm ฝั่งซ้ายให้แนวตรงกับ Email / Password
        var lblGo = new GameObject("ConfirmPassLabel", typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
        lblGo.transform.SetParent(regParent, false);
        var lrt = (RectTransform)lblGo.transform;
        lrt.anchorMin = lrt.anchorMax = lrt.pivot = new Vector2(0.5f, 0.5f);
        float lblY = passRt != null ? (passRt.anchoredPosition.y - 62f) : -112f;
        lrt.anchoredPosition = new Vector2(-141f, lblY);
        lrt.sizeDelta = new Vector2(146f, 42f);
        _regConfirmLblText = lblGo.GetComponent<Text>();
        _regConfirmLblText.font = UITheme.GetFont();
        _regConfirmLblText.fontSize = 18;
        _regConfirmLblText.fontStyle = FontStyle.Bold;
        _regConfirmLblText.alignment = TextAnchor.MiddleCenter;
        _regConfirmLblText.color = IvoryText;
        _regConfirmLblText.raycastTarget = false;
        GameLocalization.EnsureThaiVerticalSafe(_regConfirmLblText);
        UITheme.AddOutline(lblGo);

        // เลื่อนปุ่ม Register OK / Cancel ลงเล็กน้อยเพื่อเว้นระยะหายใจไม่ทับช่อง Confirm Password
        NudgeButtonY(_gui.registerOkButton, -32f);
        NudgeButtonY(_gui.registerCancelButton, -32f);
        RefreshForgotPassLabel();
    }

    private static void NudgeButtonY(Button btn, float deltaY)
    {
        if (btn == null) return;
        var rt = btn.GetComponent<RectTransform>();
        if (rt != null)
            rt.anchoredPosition = new Vector2(rt.anchoredPosition.x, rt.anchoredPosition.y + deltaY);
    }

    private void AttachPasswordRevealButton(TMP_InputField passInput)
    {
        if (passInput == null) return;
        if (passInput.transform.Find("PasswordRevealBtn") != null) return;

        var btnGo = new GameObject("PasswordRevealBtn", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Button));
        btnGo.transform.SetParent(passInput.transform, false);
        var rt = (RectTransform)btnGo.transform;
        rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(1f, 0.5f);
        rt.anchoredPosition = new Vector2(-8f, 0f);
        rt.sizeDelta = new Vector2(58f, 28f);

        if (passInput.textViewport != null)
        {
            Vector2 om = passInput.textViewport.offsetMax;
            if (om.x > -70f) passInput.textViewport.offsetMax = new Vector2(-72f, om.y);
        }

        var bg = btnGo.GetComponent<Image>();
        bg.color = new Color(0.16f, 0.12f, 0.09f, 0.88f);
        var btn = btnGo.GetComponent<Button>();
        btn.targetGraphic = bg;

        var lblGo = new GameObject("Lbl", typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
        lblGo.transform.SetParent(rt, false);
        var lbl = lblGo.GetComponent<Text>();
        lbl.font = UITheme.GetFont();
        lbl.fontSize = 10;
        lbl.fontStyle = FontStyle.Bold;
        lbl.alignment = TextAnchor.MiddleCenter;
        lbl.color = GoldBright;
        lbl.text = "SHOW";
        lbl.raycastTarget = false;
        Stretch(lbl.rectTransform, 2f);

        bool revealed = false;
        btn.onClick.AddListener(() =>
        {
            revealed = !revealed;
            passInput.contentType = revealed
                ? TMP_InputField.ContentType.Standard
                : TMP_InputField.ContentType.Password;
            passInput.ForceLabelUpdate();
            lbl.text = revealed
                ? GameLocalization.T("HIDE", "ซ่อน")
                : GameLocalization.T("SHOW", "ดู");
            if (GUIControl.Instance != null) GUIControl.Instance.PlayButtonClickSound();
        });
    }

    private void BuildMainMenuProfilePill()
    {
        if (_gui == null || _gui.menuPanel == null) return;
        if (_gui.menuPanel.transform.Find("MainMenuProfilePill") != null) return;

        var pillGo = new GameObject("MainMenuProfilePill", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        pillGo.transform.SetParent(_gui.menuPanel.transform, false);
        _menuProfilePillRoot = pillGo;

        var rt = (RectTransform)pillGo.transform;
        rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0f, 1f);
        rt.anchoredPosition = new Vector2(24f, -20f);
        rt.sizeDelta = new Vector2(340f, 54f);

        var bg = pillGo.GetComponent<Image>();
        Sprite plaque = GrimoireTheme.GetTooltipDarkSprite();
        if (plaque != null) GrimoireTheme.ApplySliced(bg, plaque, new Color(0.90f, 0.84f, 0.76f, 0.94f));
        else bg.color = new Color(0.06f, 0.05f, 0.042f, 0.90f);
        bg.raycastTarget = false;
        UITheme.AddShadow(pillGo, 3f);

        var avGo = new GameObject("Avatar", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        avGo.transform.SetParent(rt, false);
        var avRt = (RectTransform)avGo.transform;
        avRt.anchorMin = avRt.anchorMax = avRt.pivot = new Vector2(0f, 0.5f);
        avRt.anchoredPosition = new Vector2(10f, 0f);
        avRt.sizeDelta = new Vector2(36f, 36f);
        _menuProfileAvatar = avGo.GetComponent<Image>();
        _menuProfileAvatar.preserveAspect = true;
        _menuProfileAvatar.raycastTarget = false;

        var nameGo = new GameObject("ProfileName", typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
        nameGo.transform.SetParent(rt, false);
        var nrt = (RectTransform)nameGo.transform;
        nrt.anchorMin = nrt.anchorMax = nrt.pivot = new Vector2(0f, 1f);
        nrt.anchoredPosition = new Vector2(56f, -7f);
        nrt.sizeDelta = new Vector2(184f, 22f);
        _menuProfileNameText = nameGo.GetComponent<Text>();
        _menuProfileNameText.font = UITheme.GetFont();
        _menuProfileNameText.fontSize = 14;
        _menuProfileNameText.fontStyle = FontStyle.Bold;
        _menuProfileNameText.alignment = TextAnchor.MiddleLeft;
        _menuProfileNameText.color = GoldBright;
        _menuProfileNameText.raycastTarget = false;
        GameLocalization.EnsureThaiVerticalSafe(_menuProfileNameText);
        UITheme.AddOutline(nameGo);

        var subGo = new GameObject("ProfileSub", typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
        subGo.transform.SetParent(rt, false);
        var srt = (RectTransform)subGo.transform;
        srt.anchorMin = srt.anchorMax = srt.pivot = new Vector2(0f, 1f);
        srt.anchoredPosition = new Vector2(56f, -29f);
        srt.sizeDelta = new Vector2(184f, 18f);
        _menuProfileSubText = subGo.GetComponent<Text>();
        _menuProfileSubText.font = UITheme.GetFont();
        _menuProfileSubText.fontSize = 11;
        _menuProfileSubText.fontStyle = FontStyle.Normal;
        _menuProfileSubText.alignment = TextAnchor.MiddleLeft;
        _menuProfileSubText.color = new Color(0.55f, 0.92f, 0.68f, 0.92f);
        _menuProfileSubText.raycastTarget = false;
        GameLocalization.EnsureThaiVerticalSafe(_menuProfileSubText);

        // ปุ่ม Sign Out / สลับบัญชี มุมขวาของป้ายโปรไฟล์ (D1)
        var outGo = new GameObject("BtnSignOut", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Button));
        outGo.transform.SetParent(rt, false);
        var ort = (RectTransform)outGo.transform;
        ort.anchorMin = ort.anchorMax = ort.pivot = new Vector2(1f, 0.5f);
        ort.anchoredPosition = new Vector2(-10f, 0f);
        ort.sizeDelta = new Vector2(82f, 32f);
        var outBtn = outGo.GetComponent<Button>();
        GrimoireTheme.ApplySpriteSwapWoodButton(outBtn, outGo.GetComponent<Image>());
        outBtn.onClick.AddListener(() =>
        {
            if (_gui != null)
            {
                _gui.PlayButtonClickSound();
                _gui.OnClickSignOut();
            }
        });

        var outLblGo = new GameObject("Lbl", typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
        outLblGo.transform.SetParent(ort, false);
        _menuSignOutBtnText = outLblGo.GetComponent<Text>();
        _menuSignOutBtnText.font = UITheme.GetFont();
        _menuSignOutBtnText.fontSize = 11;
        _menuSignOutBtnText.fontStyle = FontStyle.Bold;
        _menuSignOutBtnText.alignment = TextAnchor.MiddleCenter;
        _menuSignOutBtnText.color = IvoryText;
        _menuSignOutBtnText.raycastTarget = false;
        GameLocalization.EnsureThaiVerticalSafe(_menuSignOutBtnText);
        UITheme.AddOutline(outLblGo);
        Stretch(_menuSignOutBtnText.rectTransform, 2f);

        RefreshMainMenuProfilePill();
    }

    public void RefreshMainMenuProfilePill()
    {
        RefreshForgotPassLabel();
        if (_menuProfilePillRoot == null) return;
        var api = GoogleAPI.instance;
        string displayName = api != null && !string.IsNullOrWhiteSpace(api.username) ? api.username : "Adventurer";
        int avIdx = api != null ? Mathf.Clamp(api.avatarId, 0, LobbyNetwork.AvatarCount - 1) : 0;

        if (_menuProfileAvatar != null)
            _menuProfileAvatar.sprite = HudIcons.GetLobbyAvatarSprite(avIdx);
        if (_menuProfileNameText != null)
            _menuProfileNameText.text = displayName;
        if (_menuProfileSubText != null)
            _menuProfileSubText.text = GameLocalization.T("● Signed In  •  Ready", "● เข้าสู่ระบบแล้ว  •  พร้อมเล่น");
        if (_menuSignOutBtnText != null)
            _menuSignOutBtnText.text = GameLocalization.T("SIGN OUT", "สลับบัญชี");
    }

    private void BuildOutOfGameVersionBadge(Transform parent)
    {
        if (parent == null || parent.Find("GrimoireVersionBadge") != null) return;
        var go = new GameObject("GrimoireVersionBadge", typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
        go.transform.SetParent(parent, false);
        var rt = (RectTransform)go.transform;
        rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0f, 0f);
        rt.anchoredPosition = new Vector2(24f, 16f);
        rt.sizeDelta = new Vector2(460f, 24f);
        var txt = go.GetComponent<Text>();
        txt.font = UITheme.GetFont();
        txt.fontSize = 12;
        txt.fontStyle = FontStyle.Normal;
        txt.alignment = TextAnchor.MiddleLeft;
        txt.color = new Color(0.76f, 0.70f, 0.56f, 0.74f);
        txt.text = $"TMRKKxOG  •  v{Application.version}  •  Photon Fusion 2 Co-op";
        txt.raycastTarget = false;
        UITheme.AddOutline(go);
    }

    // ------------------------------------------------------------------ 2. Main Menu

    private void StyleMainMenu()
    {
        if (_gui.menuPanel == null) return;

        // เพิ่มเงาสโมคกี้ไล่ระดับฝั่งซ้าย (ขวาใสปล่อยให้ฉาก 3D สว่างสวยงามเหมือนเรฟ!)
        var existingScrim = _gui.menuPanel.transform.Find("DarkFantasyMenuScrim");
        if (existingScrim == null && _leftScrimSprite != null)
        {
            var go = new GameObject("DarkFantasyMenuScrim", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            go.transform.SetParent(_gui.menuPanel.transform, false);
            go.transform.SetAsFirstSibling();
            var img = go.GetComponent<Image>();
            img.sprite = _leftScrimSprite;
            img.color = new Color(1f, 1f, 1f, 0.86f);
            img.raycastTarget = false;
            Stretch((RectTransform)go.transform, 0f);
        }

        EnsureAllTmpThai(_gui.menuPanel);

        // ปรับปุ่มที่มี MenuButtonHoverEffect ให้ใช้แถบแปรงพู่กันขอบทองตอนโฮเวอร์ และคงการเลื่อน Slide ไว้ 100%
        var hoverBtns = _gui.menuPanel.GetComponentsInChildren<MenuButtonHoverEffect>(true);
        for (int i = 0; i < hoverBtns.Length; i++)
        {
            var hb = hoverBtns[i];
            if (hb == null) continue;
            var img = hb.GetComponent<Image>();
            if (img != null && _brushHoverSprite != null)
            {
                img.sprite = _brushHoverSprite;
                img.type = Image.Type.Simple;
                img.color = new Color(0.95f, 0.84f, 0.56f, 0f); // MenuButtonHoverEffect จะปรับ alpha ตอนชี้เมาส์
            }

            var tmps = hb.GetComponentsInChildren<TMP_Text>(true);
            for (int t = 0; t < tmps.Length; t++)
            {
                if (tmps[t] == null) continue;
                GameLocalization.EnsureTmpThaiSupport(tmps[t]);
                tmps[t].color = IvoryText;
                tmps[t].outlineColor = new Color(0.05f, 0.04f, 0.03f, 0.88f);
                tmps[t].outlineWidth = 0.18f;
                tmps[t].enableAutoSizing = true;
                tmps[t].fontSizeMin = 14f;
                tmps[t].fontSizeMax = Mathf.Clamp(tmps[t].fontSize, 16f, 28f);
                tmps[t].margin = new Vector4(8f, 2f, 8f, 2f);
            }
        }

        // ปุ่มอื่นใน MenuPanel ที่ไม่ได้ใช้ MenuButtonHoverEffect
        var allBtns = _gui.menuPanel.GetComponentsInChildren<Button>(true);
        for (int i = 0; i < allBtns.Length; i++)
        {
            if (allBtns[i] == null || allBtns[i].GetComponent<MenuButtonHoverEffect>() != null) continue;
            StyleWoodButton(allBtns[i], GoldBright);
        }
    }

    // ------------------------------------------------------------------ 3. Create & Join Room (Open-Book Parchment Grimoire)

    private void StyleCreateRoomPanel()
    {
        if (_gui.createRoomPanel == null) return;

        // คงภาพหนังสือเปิดหน้าคู่ (Grimoire_OpenBookBase) ของฉาก Lobby ไว้ 100% — ไม่ทับด้วยพื้นดำและไม่ย้อมตัวหนังสือเป็นสีขาว!
        EnsureAllTmpThai(_gui.createRoomPanel);

        // Auto-Recovery: หาก Unity ยังไม่ได้ Reload ซีนหลังซ่อม YAML แล้วสคริปต์ CreateRoomPanelUI หลุดหายในหน่วยความจำ ให้ติดตั้งและเชื่อมฟิลด์คืนให้อัตโนมัติทันที!
        var cr = _gui.createRoomPanel.GetComponent<CreateRoomPanelUI>();
        if (cr == null) cr = _gui.createRoomPanel.GetComponentInChildren<CreateRoomPanelUI>(true);
        if (cr == null)
        {
            cr = _gui.createRoomPanel.AddComponent<CreateRoomPanelUI>();
            Debug.Log("[LobbyGrimoireStyler] Auto-recovered missing CreateRoomPanelUI on CreateRoomPanel.");
        }
        EnsureCreateRoomBindings(cr, _gui.createRoomPanel);

        // ปรับสีข้อความบนหน้ากระดาษพาร์ชเมนต์ให้เป็นหมึกน้ำตาลเข้ม / แดงเลือดหมูอ่านชัด 100% (ข้ามปุ่มด้วย includeInactive: true!)
        Transform popupRoot = cr.passwordPopup != null ? cr.passwordPopup.transform : null;
        var allTmps = _gui.createRoomPanel.GetComponentsInChildren<TMP_Text>(true);
        for (int i = 0; i < allTmps.Length; i++)
        {
            var t = allTmps[i];
            if (t == null) continue;
            if (popupRoot != null && t.transform.IsChildOf(popupRoot)) continue;
            // ต้องเช็กทั้งปุ่ม (includeInactive: true!) และ InputField ใต้ปุ่ม
            bool insideInput = t.GetComponentInParent<TMP_InputField>(true) != null;
            bool insideButton = !insideInput && t.GetComponentInParent<Button>(true) != null;
            if (insideButton) continue;

            bool isHeading = !insideInput && (t.fontSize >= 36f || t.name.IndexOf("Title", System.StringComparison.OrdinalIgnoreCase) >= 0);
            t.color = isHeading ? GrimoireTheme.InkCrimson : GrimoireTheme.InkPrimary;
        }

        // ปรับปุ่ม BackButton เดิมให้เป็นปุ่มไม้วาดมือขนาดพอดีและ AutoFit ไม่ให้ภาษาไทยล้นกรอบ (#2)
        Transform backTr = _gui.createRoomPanel.transform.Find("BackButton");
        Button backBtn = backTr != null ? backTr.GetComponent<Button>() : cr.backButton;
        if (backBtn != null)
        {
            var brt = backBtn.GetComponent<RectTransform>();
            if (brt != null)
            {
                brt.anchorMin = brt.anchorMax = brt.pivot = new Vector2(0f, 1f);
                brt.anchoredPosition = new Vector2(84f, -52f);
                brt.sizeDelta = new Vector2(186f, 46f);
            }
            StyleWoodButton(backBtn, GoldBright);
            var bLbl = backBtn.GetComponentInChildren<TMP_Text>(true);
            if (bLbl != null)
            {
                GameLocalization.EnsureTmpThaiSupport(bLbl);
                bLbl.enableAutoSizing = true;
                bLbl.fontSizeMin = 12f;
                bLbl.fontSizeMax = 17f;
                bLbl.margin = new Vector4(12f, 4f, 12f, 4f);
                bLbl.alignment = TextAlignmentOptions.Center;
                bLbl.color = GoldBright;
                bLbl.text = GameLocalization.T("← BACK", "← ย้อนกลับ");
            }
        }

        StyleWoodButton(cr.createRoomButton, GoldBright);
        StyleParchmentInput(cr.roomNameInput);
        StyleParchmentInput(cr.passwordInput);

        if (cr.warningText != null)
        {
            GameLocalization.EnsureTmpThaiSupport(cr.warningText);
            cr.warningText.color = GrimoireTheme.InkCrimson;
        }

        // ตกแต่ง Toggle Private ให้เป็นโทนทองเหลืองเข้มคมชัดบนหน้ากระดาษ
        if (cr.privateToggle != null)
        {
            var bg = cr.privateToggle.targetGraphic as Image;
            Sprite slotBr = GrimoireTheme.GetSlotBronzeSprite();
            if (bg != null && slotBr != null)
                GrimoireTheme.ApplySliced(bg, slotBr, Color.white);
            var check = cr.privateToggle.graphic as Image;
            if (check != null) check.color = GoldBright;
        }

        EnsureRoomListScrollable(cr.roomListContainer);
    }

    private void EnsureCreateRoomBindings(CreateRoomPanelUI cr, GameObject panel)
    {
        if (cr == null || panel == null) return;
        if (cr.guiControl == null) cr.guiControl = _gui;

        if (cr.createRoomButton == null)
        {
            Transform tr = panel.transform.Find("CreateRoom");
            if (tr != null) cr.createRoomButton = tr.GetComponent<Button>();
        }

        if (cr.privateToggle == null)
            cr.privateToggle = panel.GetComponentInChildren<Toggle>(true);

        if (cr.passwordPopup == null)
            cr.passwordPopup = panel.GetComponentInChildren<PasswordPopupUI>(true);

        if (cr.roomListContainer == null)
        {
            var sr = panel.GetComponentInChildren<ScrollRect>(true);
            if (sr != null) cr.roomListContainer = sr.content;
        }

        if (cr.roomNameInput == null || cr.passwordInput == null)
        {
            var inputs = panel.GetComponentsInChildren<TMP_InputField>(true);
            for (int i = 0; i < inputs.Length; i++)
            {
                var inp = inputs[i];
                if (inp == null) continue;
                if (cr.passwordPopup != null && inp.transform.IsChildOf(cr.passwordPopup.transform)) continue;
                bool isPass = inp.name.IndexOf("Pass", System.StringComparison.OrdinalIgnoreCase) >= 0;
                if (isPass && cr.passwordInput == null) cr.passwordInput = inp;
                else if (!isPass && cr.roomNameInput == null) cr.roomNameInput = inp;
            }
        }
    }

    private static void StyleParchmentInput(TMP_InputField input)
    {
        if (input == null) return;
        var bg = input.GetComponent<Image>();
        Sprite slotBr = GrimoireTheme.GetParchmentInsetSprite();
        if (bg != null && slotBr != null)
            GrimoireTheme.ApplySliced(bg, slotBr, new Color(0.95f, 0.89f, 0.77f, 0.94f));
        else if (bg != null)
            bg.color = new Color(0.86f, 0.78f, 0.64f, 0.88f);

        NormalizeTmpInputLayout(input, GrimoireTheme.InkPrimary, GrimoireTheme.InkMuted, 14f, 20f);
    }

    private static void EnsureRoomListScrollable(Transform roomListContainer)
    {
        if (roomListContainer == null) return;
        // สำคัญ: ต้องส่ง includeInactive: true เพราะ CreateRoomPanel เริ่มต้นปิดอยู่ (active=false)
        // ถ้าไม่ส่ง true ตัว GetComponentInParent จะคืน null แล้วไปซ้อน ScrollView 0x0 ทับข้างในอีกชั้นจนมองไม่เห็นห้อง!
        var existingScroll = roomListContainer.GetComponentInParent<ScrollRect>(true);
        if (existingScroll != null)
        {
            // จัดตำแหน่ง Scroll View ให้อยู่ใต้แถบ Search + Filter Pills บนหน้ากระดาษฝั่งซ้ายพอดี
            var scrollRt = existingScroll.GetComponent<RectTransform>();
            if (scrollRt != null)
            {
                scrollRt.anchorMin = new Vector2(0.085f, 0.11f);
                scrollRt.anchorMax = new Vector2(0.465f, 0.765f);
                scrollRt.offsetMin = Vector2.zero;
                scrollRt.offsetMax = Vector2.zero;
            }

            // แก้บัค Viewport ที่ anchorMin=0,0 / anchorMax=0,0 / sizeDelta=0,0 ในซีน (ทำให้ Mask ตัดเหลือ 0x0 มองไม่เห็นห้อง!)
            RectTransform vp = existingScroll.viewport;
            if (vp == null && roomListContainer.parent != null)
                vp = roomListContainer.parent as RectTransform;
            if (vp != null)
            {
                vp.anchorMin = Vector2.zero;
                vp.anchorMax = Vector2.one;
                vp.pivot = new Vector2(0.5f, 0.5f);
                vp.offsetMin = Vector2.zero;
                vp.offsetMax = existingScroll.verticalScrollbar != null ? new Vector2(-18f, 0f) : Vector2.zero;

                // ใช้ RectMask2D แทน Mask เดิมที่มี Sprite ว่าง/เพี้ยน เพื่อให้แสดงแถวห้องครบ 100%
                var oldMask = vp.GetComponent<Mask>();
                if (oldMask != null) oldMask.enabled = false;
                var vpImg = vp.GetComponent<Image>();
                if (vpImg != null) vpImg.enabled = false;
                if (vp.GetComponent<RectMask2D>() == null)
                    vp.gameObject.AddComponent<RectMask2D>();
            }

            var contentRt = roomListContainer as RectTransform;
            if (contentRt != null)
            {
                contentRt.anchorMin = new Vector2(0f, 1f);
                contentRt.anchorMax = new Vector2(1f, 1f);
                contentRt.pivot = new Vector2(0.5f, 1f);
                contentRt.anchoredPosition = Vector2.zero;
                contentRt.sizeDelta = new Vector2(0f, contentRt.sizeDelta.y);
            }

            // ปรับแต่ง Scrollbar ที่มีอยู่ให้เป็นโทนทองเหลือง
            existingScroll.scrollSensitivity = 28f;
            if (existingScroll.verticalScrollbar != null)
            {
                var sbRt = existingScroll.verticalScrollbar.GetComponent<RectTransform>();
                if (sbRt != null)
                {
                    sbRt.anchorMin = new Vector2(1f, 0f);
                    sbRt.anchorMax = new Vector2(1f, 1f);
                    sbRt.pivot = new Vector2(1f, 0.5f);
                    sbRt.offsetMin = new Vector2(-12f, 4f);
                    sbRt.offsetMax = new Vector2(0f, -4f);
                }
                var handleImg = existingScroll.verticalScrollbar.targetGraphic as Image;
                if (handleImg != null) handleImg.color = GoldAntique;
            }
            return;
        }

        // ถ้ายังไม่มี ScrollRect ให้ครอบด้วย GrimoireScrollHelper อัตโนมัติ (เฉพาะกรณีมี VerticalLayoutGroup)
        var containerRt = roomListContainer as RectTransform;
        if (containerRt == null) return;
        var vlg = roomListContainer.GetComponent<VerticalLayoutGroup>();
        if (vlg != null && containerRt.parent != null)
        {
            GrimoireScrollHelper.WrapVerticalScroll(containerRt, 6f);
        }
    }

    // ------------------------------------------------------------------ 4. Room Lobby (4 Seats - Managed by LobbyPanelUI Campfire HUD)

    private void StyleLobbyPanel()
    {
        if (_gui.lobbyPanel == null) return;
        EnsureAllTmpThai(_gui.lobbyPanel);
    }

    // ------------------------------------------------------------------ 5. Credit Panel & Status Text

    public void EnsureCreditPanelReady()
    {
        if (_gui == null) return;
        if (_gui.creditPanel == null)
        {
            Canvas canvas = _gui.GetComponentInParent<Canvas>();
            Transform host = canvas != null ? canvas.transform : _gui.transform;
            Transform existing = host.Find("CreditPanel");
            if (existing != null)
            {
                _gui.creditPanel = existing.gameObject;
            }
            else
            {
                var panelGo = new GameObject("CreditPanel", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
                panelGo.transform.SetParent(host, false);
                var rt = (RectTransform)panelGo.transform;
                rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
                rt.anchoredPosition = Vector2.zero;
                rt.sizeDelta = new Vector2(680f, 520f);
                panelGo.SetActive(false);
                _gui.creditPanel = panelGo;
            }
        }
        StyleCreditPanel();
    }

    private Text _creditTitleText;
    private Text _creditBodyText;
    private Text _creditCloseText;

    private sealed class CreditPanelEscCloser : MonoBehaviour
    {
        public GUIControl gui;
        private void Update()
        {
            if (Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame && gui != null)
            {
                if (GUIControl.Instance != null) GUIControl.Instance.PlayButtonClickSound();
                gui.CloseSubPanels();
            }
        }
    }

    private void StyleCreditPanel()
    {
        if (_gui.creditPanel == null) return;

        StyleModalCard(_gui.creditPanel, addTopDivider: true);
        EnsureAllTmpThai(_gui.creditPanel);
        TintReadableTexts(_gui.creditPanel);

        var btns = _gui.creditPanel.GetComponentsInChildren<Button>(true);
        for (int i = 0; i < btns.Length; i++)
            StyleWoodButton(btns[i], GoldBright);

        if (_gui.creditPanel.GetComponent<CreditPanelEscCloser>() == null)
            _gui.creditPanel.AddComponent<CreditPanelEscCloser>().gui = _gui;

        if (_gui.creditPanel.transform.Find("GrimoireCreditsBody") == null && btns.Length == 0)
        {
            Font font = UITheme.GetFont();
            var cRt = _gui.creditPanel.transform;

            var titleGo = new GameObject("GrimoireCreditsTitle", typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
            titleGo.transform.SetParent(cRt, false);
            var trt = (RectTransform)titleGo.transform;
            trt.anchorMin = trt.anchorMax = trt.pivot = new Vector2(0.5f, 1f);
            trt.anchoredPosition = new Vector2(0f, -24f);
            trt.sizeDelta = new Vector2(580f, 34f);
            _creditTitleText = titleGo.GetComponent<Text>();
            _creditTitleText.font = font;
            _creditTitleText.fontSize = 22;
            _creditTitleText.fontStyle = FontStyle.Bold;
            _creditTitleText.alignment = TextAnchor.MiddleCenter;
            _creditTitleText.color = GoldBright;
            _creditTitleText.raycastTarget = false;
            GameLocalization.EnsureThaiVerticalSafe(_creditTitleText);
            UITheme.AddOutline(titleGo);

            var bodyGo = new GameObject("GrimoireCreditsBody", typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
            bodyGo.transform.SetParent(cRt, false);
            var brt = (RectTransform)bodyGo.transform;
            brt.anchorMin = Vector2.zero;
            brt.anchorMax = Vector2.one;
            brt.offsetMin = new Vector2(40f, 88f);
            brt.offsetMax = new Vector2(-40f, -84f);
            _creditBodyText = bodyGo.GetComponent<Text>();
            _creditBodyText.font = font;
            _creditBodyText.fontSize = 15;
            _creditBodyText.fontStyle = FontStyle.Normal;
            _creditBodyText.alignment = TextAnchor.UpperCenter;
            _creditBodyText.horizontalOverflow = HorizontalWrapMode.Wrap;
            _creditBodyText.lineSpacing = 1.32f;
            _creditBodyText.color = IvoryText;
            _creditBodyText.raycastTarget = false;
            GameLocalization.EnsureThaiVerticalSafe(_creditBodyText);
            UITheme.AddOutline(bodyGo);

            var closeGo = new GameObject("CreditsCloseBtn", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Button));
            closeGo.transform.SetParent(cRt, false);
            var clrt = (RectTransform)closeGo.transform;
            clrt.anchorMin = clrt.anchorMax = clrt.pivot = new Vector2(0.5f, 0f);
            clrt.anchoredPosition = new Vector2(0f, 26f);
            clrt.sizeDelta = new Vector2(210f, 44f);
            var closeBtn = closeGo.GetComponent<Button>();
            StyleWoodButton(closeBtn, GoldBright);
            closeBtn.onClick.AddListener(() =>
            {
                if (_gui != null)
                {
                    _gui.PlayButtonClickSound();
                    _gui.CloseSubPanels();
                }
            });

            var clTxtGo = new GameObject("Label", typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
            clTxtGo.transform.SetParent(clrt, false);
            _creditCloseText = clTxtGo.GetComponent<Text>();
            _creditCloseText.font = font;
            _creditCloseText.fontSize = 14;
            _creditCloseText.fontStyle = FontStyle.Bold;
            _creditCloseText.alignment = TextAnchor.MiddleCenter;
            _creditCloseText.color = GoldBright;
            _creditCloseText.resizeTextForBestFit = true;
            _creditCloseText.resizeTextMinSize = 11;
            _creditCloseText.resizeTextMaxSize = 15;
            _creditCloseText.raycastTarget = false;
            GameLocalization.EnsureThaiVerticalSafe(_creditCloseText);
            UITheme.AddOutline(clTxtGo);
            Stretch(_creditCloseText.rectTransform, 8f);
        }

        RefreshCreditTexts();
    }

    private void RefreshCreditTexts()
    {
        if (_creditTitleText != null)
            _creditTitleText.text = GameLocalization.T("CREDITS  •  TMRKKxOG", "ผู้พัฒนาเกม  •  TMRKKxOG");
        if (_creditBodyText != null)
            _creditBodyText.text = GameLocalization.T(
                "TMRKKxOG: REALM OF THE SUNBLADE\n3D Co-op Dark-Fantasy Action MMORPG\n\n" +
                "• Game Design, Gameplay, Boss AI & Networking •\nTMRKKxOG Development Team\n\n" +
                "• Heroes & World Systems •\nAurelia (Sunblade Vanguard) & Elara (Astral Mage)\nGrimoire UI, Blacksmith Forge & Quest Chronicle\n\n" +
                "• Powered By •\nUnity 6 (URP Forward+)  •  Photon Fusion 2  •  Firebase\n\nThank you for adventuring with us!",
                "TMRKKxOG: REALM OF THE SUNBLADE\nเกม 3D Co-op Action MMORPG แนว Dark Fantasy\n\n" +
                "• ออกแบบเกม ระบบต่อสู้ บอส AI และระบบเครือข่าย •\nทีมพัฒนา TMRKKxOG\n\n" +
                "• ตัวละครและระบบโลก •\nAurelia (นักรบดาบสุริยัน) และ Elara (จอมเวทอาร์เคน)\nสมุด Grimoire  •  ระบบตีบวกโรงตีเหล็ก  •  สมุดภารกิจ\n\n" +
                "• ขับเคลื่อนด้วย •\nUnity 6 (URP Forward+)  •  Photon Fusion 2  •  Firebase\n\nขอบคุณที่ร่วมออกผจญภัยไปกับเรา!");
        if (_creditCloseText != null)
            _creditCloseText.text = GameLocalization.T("← BACK  [Esc]", "← ย้อนกลับ  [Esc]");
    }

    private void StyleDebugStatusText()
    {
        if (_gui.debug == null) return;
        GameLocalization.EnsureTmpThaiSupport(_gui.debug);
        _gui.debug.color = MutedGoldText;
        _gui.debug.outlineColor = new Color(0.04f, 0.03f, 0.02f, 0.85f);
        _gui.debug.outlineWidth = 0.15f;
    }

    // ------------------------------------------------------------------ 6. Floating Language Toggle (Top-Right)

    private void BuildFloatingLanguageToggle()
    {
        Canvas parentCanvas = _gui.GetComponentInParent<Canvas>();
        Transform host = parentCanvas != null ? parentCanvas.transform : _gui.transform;

        var go = new GameObject("LobbyLangTogglePill", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Button));
        go.transform.SetParent(host, false);
        var rt = (RectTransform)go.transform;
        rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(1f, 1f);
        rt.anchoredPosition = new Vector2(-24f, -20f);
        rt.sizeDelta = new Vector2(174f, 44f);

        var img = go.GetComponent<Image>();
        var btn = go.GetComponent<Button>();
        GrimoireTheme.ApplySpriteSwapWoodButton(btn, img);
        AttachHoverSound(btn);
        btn.onClick.AddListener(() =>
        {
            if (GUIControl.Instance != null) GUIControl.Instance.PlayButtonClickSound();
            else GameAudioManager.Play(GameSfxCue.UiClick);
            GameLocalization.SetLanguage(GameLocalization.IsThai ? GameLanguage.English : GameLanguage.Thai);
        });

        var txtGo = new GameObject("Label", typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
        txtGo.transform.SetParent(rt, false);
        var txt = txtGo.GetComponent<Text>();
        txt.font = UITheme.GetFont();
        txt.fontSize = 14;
        txt.fontStyle = FontStyle.Bold;
        txt.alignment = TextAnchor.MiddleCenter;
        txt.resizeTextForBestFit = true;
        txt.resizeTextMinSize = 10;
        txt.resizeTextMaxSize = 14;
        txt.color = GoldBright;
        txt.raycastTarget = false;
        GameLocalization.EnsureThaiVerticalSafe(txt);
        UITheme.AddOutline(txtGo);
        Stretch(txt.rectTransform, 6f);

        _langPillRoot = go;
        _langPillLabel = txt;
    }

    private void RefreshLanguageToggle()
    {
        if (_langPillLabel != null)
            _langPillLabel.text = GameLocalization.IsThai ? "ภาษา: ไทย ⇄ EN" : "Lang: EN ⇄ ไทย";
    }

    private void RefreshLocalizedStaticButtons()
    {
        // แปลป้ายปุ่มหลักใน Login / Register ตามภาษาที่ผู้เล่นเลือก
        SetButtonLabel(_gui.emailLoginButton, GameLocalization.T("SIGN IN", "เข้าสู่ระบบ"));
        SetButtonLabel(_gui.guestLoginButton, GameLocalization.T("PLAY AS GUEST", "เล่นแบบผู้เยี่ยมชม"));
        SetButtonLabel(_gui.goToRegisterButton, GameLocalization.T("CREATE ACCOUNT", "สมัครสมาชิก"));
        SetButtonLabel(_gui.registerOkButton, GameLocalization.T("REGISTER", "ยืนยันสมัคร"));
        SetButtonLabel(_gui.registerCancelButton, GameLocalization.T("BACK", "ย้อนกลับ"));

        if (_gui.createRoomPanel != null)
        {
            Transform backTr = _gui.createRoomPanel.transform.Find("BackButton");
            if (backTr != null)
                SetButtonLabel(backTr.GetComponent<Button>(), GameLocalization.T("← BACK", "← ย้อนกลับ"));
        }
        RefreshCreditTexts();
    }

    private static void SetButtonLabel(Button btn, string label)
    {
        if (btn == null) return;
        var tmp = btn.GetComponentInChildren<TMP_Text>(true);
        if (tmp != null)
        {
            GameLocalization.EnsureTmpThaiSupport(tmp);
            tmp.text = label;
            return;
        }
        var leg = btn.GetComponentInChildren<Text>(true);
        if (leg != null) leg.text = label;
    }

    // ------------------------------------------------------------------ Shared Reusable Theme Helpers

    public static void StyleModalCard(GameObject panel, bool addTopDivider = false)
    {
        if (panel == null) return;
        var img = panel.GetComponent<Image>();
        if (img != null)
        {
            Sprite plaque = GrimoireTheme.GetTooltipDarkSprite();
            if (plaque != null)
                GrimoireTheme.ApplySliced(img, plaque, ObsidianCardTint);
            else
                img.color = new Color(0.075f, 0.062f, 0.050f, 0.96f);
        }
        UITheme.AddShadow(panel, 5f);
        EnsureAllTmpThai(panel);
        TintReadableTexts(panel);

        if (addTopDivider && panel.transform.Find("GrimoireTopDivider") == null)
        {
            Sprite divSp = GrimoireTheme.GetDividerGoldSprite();
            if (divSp != null)
            {
                var divGo = new GameObject("GrimoireTopDivider", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
                divGo.transform.SetParent(panel.transform, false);
                var dImg = divGo.GetComponent<Image>();
                dImg.sprite = divSp;
                dImg.preserveAspect = true;
                dImg.color = new Color(0.95f, 0.84f, 0.56f, 0.72f);
                dImg.raycastTarget = false;
                var drt = dImg.rectTransform;
                drt.anchorMin = drt.anchorMax = drt.pivot = new Vector2(0.5f, 1f);
                drt.anchoredPosition = new Vector2(0f, -54f);
                drt.sizeDelta = new Vector2(280f, 20f);
            }
        }
    }

    public static void StyleTmpInput(TMP_InputField input)
    {
        if (input == null) return;
        var bg = input.GetComponent<Image>();
        Sprite slotBr = GrimoireTheme.GetSlotBronzeSprite();
        if (bg != null && slotBr != null)
            GrimoireTheme.ApplySliced(bg, slotBr, ObsidianInputTint);
        else if (bg != null)
            bg.color = new Color(0.05f, 0.042f, 0.036f, 0.96f);

        NormalizeTmpInputLayout(input, IvoryText, new Color(0.68f, 0.62f, 0.52f, 0.72f), 14f, 20f);
    }

    private static void NormalizeTmpInputLayout(TMP_InputField input, Color textCol, Color placeholderCol, float minFont, float maxFont)
    {
        if (input == null) return;
        input.lineType = TMP_InputField.LineType.SingleLine;
        input.pointSize = maxFont;

        var rt = input.GetComponent<RectTransform>();
        if (rt != null && rt.rect.height > 1f && rt.rect.height < 48f)
            rt.sizeDelta = new Vector2(rt.sizeDelta.x, 50f);

        RectTransform vp = input.textViewport;
        if (vp == null && input.textComponent != null)
            vp = input.textComponent.rectTransform.parent as RectTransform;

        if (vp != null && vp != rt)
        {
            vp.anchorMin = Vector2.zero;
            vp.anchorMax = Vector2.one;
            vp.pivot = new Vector2(0.5f, 0.5f);
            vp.offsetMin = new Vector2(14f, 6f);
            vp.offsetMax = new Vector2(-14f, -6f);
            vp.localScale = Vector3.one;
            if (vp.GetComponent<RectMask2D>() == null)
                vp.gameObject.AddComponent<RectMask2D>();
            input.textViewport = vp;
        }

        if (input.textComponent != null)
        {
            GameLocalization.EnsureTmpThaiSupport(input.textComponent);
            input.textComponent.color = textCol;
            input.textComponent.alignment = TextAlignmentOptions.MidlineLeft;
            input.textComponent.enableAutoSizing = true;
            input.textComponent.fontSizeMin = minFont;
            input.textComponent.fontSizeMax = maxFont;
            input.textComponent.textWrappingMode = TextWrappingModes.NoWrap;
            input.textComponent.overflowMode = TextOverflowModes.Masking;
            input.textComponent.extraPadding = true;
            var trt = input.textComponent.rectTransform;
            trt.anchorMin = Vector2.zero;
            trt.anchorMax = Vector2.one;
            trt.pivot = new Vector2(0.5f, 0.5f);
            trt.offsetMin = Vector2.zero;
            trt.offsetMax = Vector2.zero;
        }
        if (input.placeholder is TMP_Text ph)
        {
            GameLocalization.EnsureTmpThaiSupport(ph);
            ph.color = placeholderCol;
            ph.alignment = TextAlignmentOptions.MidlineLeft;
            ph.enableAutoSizing = true;
            ph.fontSizeMin = minFont;
            ph.fontSizeMax = maxFont;
            ph.textWrappingMode = TextWrappingModes.NoWrap;
            ph.overflowMode = TextOverflowModes.Ellipsis;
            ph.extraPadding = true;
            var prt = ph.rectTransform;
            prt.anchorMin = Vector2.zero;
            prt.anchorMax = Vector2.one;
            prt.pivot = new Vector2(0.5f, 0.5f);
            prt.offsetMin = Vector2.zero;
            prt.offsetMax = Vector2.zero;
        }
    }

    private sealed class DynamicWoodButtonHoverSfx : MonoBehaviour, IPointerEnterHandler
    {
        public Button target;
        public void OnPointerEnter(PointerEventData eventData)
        {
            if (target != null && target.interactable)
            {
                if (GUIControl.Instance != null) GUIControl.Instance.PlayButtonHoverSound();
                else GameAudioManager.PlayUiHover();
            }
        }
    }

    public static void AttachHoverSound(Button btn)
    {
        if (btn == null) return;
        var h = btn.gameObject.GetComponent<DynamicWoodButtonHoverSfx>();
        if (h == null) h = btn.gameObject.AddComponent<DynamicWoodButtonHoverSfx>();
        h.target = btn;
    }

    public static void StyleWoodButton(Button btn, Color labelColor)
    {
        if (btn == null) return;
        var img = btn.GetComponent<Image>();
        if (img != null)
            GrimoireTheme.ApplySpriteSwapWoodButton(btn, img);
        AttachHoverSound(btn);

        var tmps = btn.GetComponentsInChildren<TMP_Text>(true);
        for (int i = 0; i < tmps.Length; i++)
        {
            if (tmps[i] == null) continue;
            // กันกรณี TMP_InputField ซ้อนอยู่ใต้ปุ่ม (เช่น roomNameInput ใต้ปุ่ม CreateRoom ใน Lobby.unity)
            if (tmps[i].GetComponentInParent<TMP_InputField>(true) != null) continue;
            GameLocalization.EnsureTmpThaiSupport(tmps[i]);
            tmps[i].color = labelColor;
            tmps[i].raycastTarget = false;
            tmps[i].enableAutoSizing = true;
            tmps[i].fontSizeMin = 11f;
            tmps[i].fontSizeMax = Mathf.Clamp(tmps[i].fontSize, 13f, 20f);
            tmps[i].margin = new Vector4(10f, 3f, 10f, 3f);
            tmps[i].alignment = TextAlignmentOptions.Center;
        }

        var legs = btn.GetComponentsInChildren<Text>(true);
        for (int i = 0; i < legs.Length; i++)
        {
            if (legs[i] == null) continue;
            if (legs[i].GetComponentInParent<InputField>(true) != null) continue;
            legs[i].color = labelColor;
            legs[i].raycastTarget = false;
            legs[i].resizeTextForBestFit = true;
            legs[i].resizeTextMinSize = 10;
            legs[i].resizeTextMaxSize = Mathf.Clamp(legs[i].fontSize > 0 ? legs[i].fontSize : 14, 12, 18);
            GameLocalization.EnsureThaiVerticalSafe(legs[i]);
        }
    }

    public static void EnsureAllTmpThai(GameObject root)
    {
        if (root == null) return;
        var tmps = root.GetComponentsInChildren<TMP_Text>(true);
        for (int i = 0; i < tmps.Length; i++)
            GameLocalization.EnsureTmpThaiSupport(tmps[i]);
    }

    private static void TintReadableTexts(GameObject root)
    {
        if (root == null) return;
        var tmps = root.GetComponentsInChildren<TMP_Text>(true);
        for (int i = 0; i < tmps.Length; i++)
        {
            var t = tmps[i];
            if (t == null) continue;
            // ถ้าน้ำหนักสีเดิมมืดมาก (เช่น สีดำที่ออกแบบมาบนกล่องขาว) ให้ยกเป็นสีงาช้างอ่านชัดบนพื้น Obsidian
            float lum = t.color.r * 0.299f + t.color.g * 0.587f + t.color.b * 0.114f;
            if (lum < 0.35f)
                t.color = IvoryText;
        }
    }

    private static void EnsureOverlayLayer(Transform parent, string name, Color color, Sprite sp, bool tiled)
    {
        if (parent == null || parent.Find(name) != null) return;
        var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        go.transform.SetParent(parent, false);
        var img = go.GetComponent<Image>();
        img.sprite = sp;
        img.color = color;
        img.type = tiled && sp != null ? Image.Type.Tiled : Image.Type.Simple;
        img.raycastTarget = false;
        Stretch((RectTransform)go.transform, 0f);
    }

    // ------------------------------------------------------------------ Procedural Gradients & Brush Highlight

    private void BuildProceduralSprites()
    {
        _leftScrimSprite = CreateLeftSmokyScrimSprite();
        _brushHoverSprite = CreateBrushStrokeHighlightSprite();
    }

    private Sprite CreateLeftSmokyScrimSprite()
    {
        const int w = 128;
        const int h = 8;
        var tex = new Texture2D(w, h, TextureFormat.RGBA32, false)
        {
            filterMode = FilterMode.Bilinear,
            wrapMode = TextureWrapMode.Clamp
        };
        var px = new Color[w * h];
        for (int x = 0; x < w; x++)
        {
            float t = x / (float)(w - 1);
            // ฝั่งซ้ายเข้มสโมคกี้บรอนซ์ -> ค่อยๆ จางใสทางขวาปล่อยให้ฉาก 3D ส่องสว่าง
            float a = Mathf.Pow(Mathf.Clamp01(1f - t * 1.35f), 1.45f) * 0.92f;
            Color c = new Color(0.045f, 0.036f, 0.028f, a);
            for (int y = 0; y < h; y++) px[y * w + x] = c;
        }
        tex.SetPixels(px);
        tex.Apply();
        var sp = Sprite.Create(tex, new Rect(0, 0, w, h), new Vector2(0.5f, 0.5f));
        _genTextures.Add(tex);
        _genSprites.Add(sp);
        return sp;
    }

    private Sprite CreateBrushStrokeHighlightSprite()
    {
        const int w = 256;
        const int h = 48;
        var tex = new Texture2D(w, h, TextureFormat.RGBA32, false)
        {
            filterMode = FilterMode.Bilinear,
            wrapMode = TextureWrapMode.Clamp
        };
        var px = new Color[w * h];
        for (int y = 0; y < h; y++)
        {
            float ny = (y / (float)(h - 1)) * 2f - 1f;
            float yAbs = Mathf.Abs(ny);
            float brushNoise = Mathf.Sin(y * 1.15f) * 0.08f + Mathf.Cos(y * 0.55f) * 0.05f;
            for (int x = 0; x < w; x++)
            {
                float nx = x / (float)(w - 1);
                float tailFade = Mathf.Clamp01((0.92f + brushNoise - nx) / 0.24f);
                float leftCap = Mathf.Clamp01(nx / 0.03f);
                float bodyAlpha = Mathf.Clamp01((0.92f - yAbs) / 0.16f) * 0.26f;
                float edgeGold = Mathf.Clamp01(1f - Mathf.Abs(yAbs - 0.86f) / 0.09f) * 0.72f;
                float a = Mathf.Clamp01((bodyAlpha + edgeGold) * tailFade * leftCap);
                px[y * w + x] = new Color(1f, 0.94f, 0.78f, a);
            }
        }
        tex.SetPixels(px);
        tex.Apply();
        var sp = Sprite.Create(tex, new Rect(0, 0, w, h), new Vector2(0.5f, 0.5f));
        _genTextures.Add(tex);
        _genSprites.Add(sp);
        return sp;
    }

    private static void Stretch(RectTransform rt, float pad)
    {
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = new Vector2(pad, pad);
        rt.offsetMax = new Vector2(-pad, -pad);
    }
}
