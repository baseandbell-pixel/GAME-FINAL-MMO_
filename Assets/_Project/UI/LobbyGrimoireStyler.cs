using System.Collections.Generic;
using TMPro;
using UnityEngine;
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

        // ปรับปุ่ม BackButton เดิม (กล่องแดงใหญ่ 360x75) ให้เป็นปุ่มไม้วาดมือขนาดกะทัดรัด (158x44) เข้าธีมหนังสือ 100%
        Transform backTr = _gui.createRoomPanel.transform.Find("BackButton");
        Button backBtn = backTr != null ? backTr.GetComponent<Button>() : cr.backButton;
        if (backBtn != null)
        {
            var brt = backBtn.GetComponent<RectTransform>();
            if (brt != null)
            {
                brt.anchorMin = brt.anchorMax = brt.pivot = new Vector2(0f, 1f);
                brt.anchoredPosition = new Vector2(88f, -54f);
                brt.sizeDelta = new Vector2(158f, 44f);
            }
            StyleWoodButton(backBtn, GoldBright);
            var bLbl = backBtn.GetComponentInChildren<TMP_Text>(true);
            if (bLbl != null)
            {
                GameLocalization.EnsureTmpThaiSupport(bLbl);
                bLbl.fontSize = 18f;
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
        Sprite insetSp = GrimoireTheme.GetParchmentInsetSprite();
        if (bg != null && insetSp != null)
            GrimoireTheme.ApplySliced(bg, insetSp, new Color(0.95f, 0.89f, 0.77f, 0.94f));
        else if (bg != null)
            bg.color = new Color(0.86f, 0.78f, 0.64f, 0.88f);

        if (input.textComponent != null)
        {
            GameLocalization.EnsureTmpThaiSupport(input.textComponent);
            input.textComponent.color = GrimoireTheme.InkPrimary;
        }
        if (input.placeholder is TMP_Text ph)
        {
            GameLocalization.EnsureTmpThaiSupport(ph);
            ph.color = GrimoireTheme.InkMuted;
        }
    }

    private static void EnsureRoomListScrollable(Transform roomListContainer)
    {
        if (roomListContainer == null) return;
        var existingScroll = roomListContainer.GetComponentInParent<ScrollRect>();
        if (existingScroll != null)
        {
            // ปรับแต่ง Scrollbar ที่มีอยู่ให้เป็นโทนทองเหลือง
            existingScroll.scrollSensitivity = 28f;
            if (existingScroll.verticalScrollbar != null)
            {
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

    private void StyleCreditPanel()
    {
        if (_gui.creditPanel == null) return;

        StyleModalCard(_gui.creditPanel, addTopDivider: true);
        EnsureAllTmpThai(_gui.creditPanel);
        TintReadableTexts(_gui.creditPanel);

        var btns = _gui.creditPanel.GetComponentsInChildren<Button>(true);
        for (int i = 0; i < btns.Length; i++)
            StyleWoodButton(btns[i], GoldBright);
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
        rt.sizeDelta = new Vector2(158f, 44f);

        var img = go.GetComponent<Image>();
        var btn = go.GetComponent<Button>();
        GrimoireTheme.ApplySpriteSwapWoodButton(btn, img);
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

        if (input.textComponent != null)
        {
            GameLocalization.EnsureTmpThaiSupport(input.textComponent);
            input.textComponent.color = IvoryText;
        }
        if (input.placeholder is TMP_Text ph)
        {
            GameLocalization.EnsureTmpThaiSupport(ph);
            ph.color = new Color(0.68f, 0.62f, 0.52f, 0.72f);
        }
    }

    public static void StyleWoodButton(Button btn, Color labelColor)
    {
        if (btn == null) return;
        var img = btn.GetComponent<Image>();
        if (img != null)
            GrimoireTheme.ApplySpriteSwapWoodButton(btn, img);

        var tmps = btn.GetComponentsInChildren<TMP_Text>(true);
        for (int i = 0; i < tmps.Length; i++)
        {
            if (tmps[i] == null) continue;
            // กันกรณี TMP_InputField ซ้อนอยู่ใต้ปุ่ม (เช่น roomNameInput ใต้ปุ่ม CreateRoom ใน Lobby.unity)
            if (tmps[i].GetComponentInParent<TMP_InputField>(true) != null) continue;
            GameLocalization.EnsureTmpThaiSupport(tmps[i]);
            tmps[i].color = labelColor;
        }

        var legs = btn.GetComponentsInChildren<Text>(true);
        for (int i = 0; i < legs.Length; i++)
        {
            if (legs[i] == null) continue;
            if (legs[i].GetComponentInParent<InputField>(true) != null) continue;
            legs[i].color = labelColor;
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
