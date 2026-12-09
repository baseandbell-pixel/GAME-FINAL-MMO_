using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

/// <summary>
/// แผงแนะนำปุ่มควบคุมสำหรับผู้เล่นใหม่ (Controls Hint มุมขวาล่าง + หน้าต่างคู่มือปุ่มทั้งหมด [H])
/// สร้างเป็น uGUI Canvas Prefab ที่แก้ไขข้อความ ตำแหน่ง ฟอนต์ และสีได้โดยตรงใน Unity Editor
/// </summary>
[DisallowMultipleComponent]
public sealed class ControlsGuideUI : MonoBehaviour
{
    public static ControlsGuideUI Instance { get; private set; }

    [Header("Editable Unity Canvas References")]
    [SerializeField] private Key toggleKey = Key.H;
    [SerializeField] private GameObject cornerHintRoot;
    [SerializeField] private TMP_Text cornerHintText;
    [SerializeField] private GameObject fullGuideModalRoot;
    [SerializeField] private Button closeButton;

    public bool IsModalOpen { get; private set; }
    public bool IsCornerHintExpanded => cornerHintRoot != null && cornerHintRoot.activeInHierarchy;

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;
        ApplyGrimoireTheme();

        if (closeButton != null)
            closeButton.onClick.AddListener(() => SetModalOpen(false));
        if (fullGuideModalRoot != null)
            fullGuideModalRoot.SetActive(false);
    }

    private Button _cornerCloseBtn;
    private Text _cornerKeyHintBadge;
    private GameObject _collapsedHelpPill;
    private CanvasGroup _collapsedHelpGroup;
    private Text _collapsedHelpText;
    private Button _modalToggleCornerBtn;
    private Text _modalToggleCornerLabel;

    private void ApplyGrimoireTheme()
    {
        if (cornerHintRoot != null)
        {
            var hintImg = cornerHintRoot.GetComponent<Image>();
            Sprite plaque = GrimoireTheme.GetTooltipDarkSprite();
            if (hintImg != null && plaque != null)
                GrimoireTheme.ApplySliced(hintImg, plaque, new Color(0.95f, 0.91f, 0.85f, 0.94f));

            // ซ่อนเส้นขอบสีเหลืองลอยเก่า (TopAccent) เพราะ TooltipDark มีกรอบทองเหลืองวาดมือครบอยู่แล้ว
            var topAccent = cornerHintRoot.transform.Find("TopAccent");
            if (topAccent != null) topAccent.gameObject.SetActive(false);

            // จัดตำแหน่งป้ายคำใบ้ให้อยู่เหนือคลัสเตอร์สกิล Diamond Cross มุมขวาล่างเมื่อกางออก (ไม่ซ้อนทับสกิลเด็ดขาด)
            var rootRt = cornerHintRoot.GetComponent<RectTransform>();
            if (rootRt != null)
            {
                rootRt.anchorMin = rootRt.anchorMax = new Vector2(1f, 0f);
                rootRt.pivot = new Vector2(1f, 0f);
                rootRt.anchoredPosition = new Vector2(-22f, 186f);
                rootRt.sizeDelta = new Vector2(512f, 88f);
            }

            // เพิ่มป้ายคีย์ลัด [F1] + ปุ่มกากบาท [x] มุมขวาบนของป้าย (กด [F1] เปิด/ปิดได้ทันทีไม่ต้องใช้เมาส์!)
            if (_cornerCloseBtn == null)
            {
                var keyTagGo = new GameObject("ToggleF1Tag", typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
                keyTagGo.transform.SetParent(cornerHintRoot.transform, false);
                var krt = (RectTransform)keyTagGo.transform;
                krt.anchorMin = krt.anchorMax = krt.pivot = new Vector2(1f, 1f);
                krt.anchoredPosition = new Vector2(-34f, -8f);
                krt.sizeDelta = new Vector2(72f, 20f);
                _cornerKeyHintBadge = keyTagGo.GetComponent<Text>();
                _cornerKeyHintBadge.font = UITheme.GetFont();
                _cornerKeyHintBadge.fontSize = 10;
                _cornerKeyHintBadge.fontStyle = FontStyle.Bold;
                _cornerKeyHintBadge.alignment = TextAnchor.MiddleRight;
                _cornerKeyHintBadge.color = new Color(0.98f, 0.85f, 0.46f, 0.85f);
                _cornerKeyHintBadge.raycastTarget = false;
                GameLocalization.EnsureThaiVerticalSafe(_cornerKeyHintBadge);

                var closeGo = new GameObject("DismissHintBtn", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Button));
                closeGo.transform.SetParent(cornerHintRoot.transform, false);
                var crt = (RectTransform)closeGo.transform;
                crt.anchorMin = crt.anchorMax = crt.pivot = new Vector2(1f, 1f);
                crt.anchoredPosition = new Vector2(-8f, -8f);
                crt.sizeDelta = new Vector2(22f, 22f);

                var cImg = closeGo.GetComponent<Image>();
                var cBtn = closeGo.GetComponent<Button>();
                GrimoireTheme.ApplyCloseIconButton(cBtn, cImg);
                cBtn.onClick.AddListener(() =>
                {
                    GameAudioManager.Play(GameSfxCue.UiClick);
                    GameUserSettings.SetShowControlsHint(false);
                });
                _cornerCloseBtn = cBtn;
            }

            // สร้างปุ่มจิ๋ว [F1] ปุ่มลัด ข้างซ้ายคลัสเตอร์สกิล (ค่าเริ่มต้นพับเก็บกะทัดรัด ไม่บังจอ)
            if (_collapsedHelpPill == null && cornerHintRoot.transform.parent != null)
            {
                var pillGo = new GameObject("CollapsedHelpPill", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Button));
                pillGo.transform.SetParent(cornerHintRoot.transform.parent, false);
                var prt = (RectTransform)pillGo.transform;
                prt.anchorMin = prt.anchorMax = prt.pivot = new Vector2(1f, 0f);
                prt.anchoredPosition = new Vector2(-364f, 22f);
                prt.sizeDelta = new Vector2(120f, 28f);

                var pImg = pillGo.GetComponent<Image>();
                var pBtn = pillGo.GetComponent<Button>();
                GrimoireTheme.ApplySpriteSwapWoodButton(pBtn, pImg);
                pBtn.onClick.AddListener(() =>
                {
                    GameAudioManager.Play(GameSfxCue.UiClick);
                    GameUserSettings.SetShowControlsHint(true);
                });

                var txtGo = new GameObject("Label", typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
                txtGo.transform.SetParent(prt, false);
                var lrt = (RectTransform)txtGo.transform;
                lrt.anchorMin = Vector2.zero; lrt.anchorMax = Vector2.one;
                lrt.offsetMin = new Vector2(6f, 2f); lrt.offsetMax = new Vector2(-6f, -2f);
                _collapsedHelpText = txtGo.GetComponent<Text>();
                _collapsedHelpText.font = UITheme.GetFont();
                _collapsedHelpText.fontSize = 11;
                _collapsedHelpText.fontStyle = FontStyle.Bold;
                _collapsedHelpText.alignment = TextAnchor.MiddleCenter;
                _collapsedHelpText.color = GrimoireTheme.BrassGoldBright;
                _collapsedHelpText.raycastTarget = false;
                GameLocalization.EnsureThaiVerticalSafe(_collapsedHelpText);

                pillGo.SetActive(false);
                _collapsedHelpGroup = pillGo.AddComponent<CanvasGroup>();
                _collapsedHelpGroup.alpha = 0.48f;
                _collapsedHelpPill = pillGo;
            }
        }

        if (cornerHintText != null)
        {
            GameLocalization.EnsureTmpThaiSupport(cornerHintText);
            var trt = cornerHintText.rectTransform;
            trt.anchorMin = Vector2.zero;
            trt.anchorMax = Vector2.one;
            trt.offsetMin = new Vector2(16f, 10f);
            trt.offsetMax = new Vector2(-108f, -10f);
            cornerHintText.alignment = TextAlignmentOptions.MidlineLeft;
            cornerHintText.fontSize = 11.5f;
            cornerHintText.lineSpacing = 6f;
        }

        if (fullGuideModalRoot != null)
        {
            var modalImg = fullGuideModalRoot.GetComponent<Image>();
            Sprite leather = GrimoireTheme.GetLeatherCoverSprite();
            if (modalImg != null && leather != null)
                GrimoireTheme.ApplySliced(modalImg, leather, Color.white);

            Transform headerTr = fullGuideModalRoot.transform.Find("HeaderBar");
            Image headerBar = headerTr != null ? headerTr.GetComponent<Image>() : null;
            if (headerBar != null)
                headerBar.color = new Color(0.16f, 0.11f, 0.07f, 0.95f);

            Transform titleTr = fullGuideModalRoot.transform.Find("HeaderBar/TitleText");
            TMP_Text titleTmp = titleTr != null ? titleTr.GetComponent<TMP_Text>() : null;
            if (titleTmp != null)
            {
                GameLocalization.EnsureTmpThaiSupport(titleTmp);
                titleTmp.color = GrimoireTheme.BrassGoldBright;
            }

            Transform bodyTr = fullGuideModalRoot.transform.Find("BodyText");
            TMP_Text bodyTmp = bodyTr != null ? bodyTr.GetComponent<TMP_Text>() : null;
            if (bodyTmp != null)
            {
                GameLocalization.EnsureTmpThaiSupport(bodyTmp);
                bodyTmp.color = GrimoireTheme.ParchmentLight;
                bodyTmp.lineSpacing = 6f;
                bodyTmp.enableAutoSizing = true;
                bodyTmp.fontSizeMin = 11f;
                bodyTmp.fontSizeMax = Mathf.Max(14f, bodyTmp.fontSize);
            }

            // เพิ่มปุ่มเปิด/ปิดแถบคำใบ้มุมจอ [F1] ในหน้าต่างคู่มือ [H] (กดด้วยเมาส์ได้สะดวกเพราะเคอร์เซอร์ปลดล็อกอยู่!)
            if (_modalToggleCornerBtn == null)
            {
                var togGo = new GameObject("ToggleCornerHintBtn", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Button));
                togGo.transform.SetParent(fullGuideModalRoot.transform, false);
                var trt = (RectTransform)togGo.transform;
                trt.anchorMin = trt.anchorMax = trt.pivot = new Vector2(0f, 0f);
                trt.anchoredPosition = new Vector2(24f, 18f);
                trt.sizeDelta = new Vector2(248f, 38f);
                _modalToggleCornerBtn = togGo.GetComponent<Button>();
                GrimoireTheme.ApplySpriteSwapWoodButton(_modalToggleCornerBtn, togGo.GetComponent<Image>());
                _modalToggleCornerBtn.onClick.AddListener(() =>
                {
                    GameAudioManager.Play(GameSfxCue.UiClick);
                    GameUserSettings.SetShowControlsHint(!GameUserSettings.ShowControlsHint);
                    RefreshFullGuideLocalizedText();
                });

                var lblGo = new GameObject("Lbl", typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
                lblGo.transform.SetParent(trt, false);
                var lrt = (RectTransform)lblGo.transform;
                lrt.anchorMin = Vector2.zero; lrt.anchorMax = Vector2.one;
                lrt.offsetMin = new Vector2(8f, 2f); lrt.offsetMax = new Vector2(-8f, -2f);
                _modalToggleCornerLabel = lblGo.GetComponent<Text>();
                _modalToggleCornerLabel.font = UITheme.GetFont();
                _modalToggleCornerLabel.fontSize = 12;
                _modalToggleCornerLabel.fontStyle = FontStyle.Bold;
                _modalToggleCornerLabel.alignment = TextAnchor.MiddleCenter;
                _modalToggleCornerLabel.color = GrimoireTheme.BrassGoldBright;
                _modalToggleCornerLabel.raycastTarget = false;
                GameLocalization.EnsureThaiVerticalSafe(_modalToggleCornerLabel);
                UITheme.AddOutline(lblGo);
            }
        }

        if (closeButton != null)
        {
            var closeImg = closeButton.GetComponent<Image>();
            if (closeImg != null) GrimoireTheme.ApplySpriteSwapWoodButton(closeButton, closeImg);
            var closeLbl = closeButton.GetComponentInChildren<TMP_Text>();
            if (closeLbl != null)
            {
                GameLocalization.EnsureTmpThaiSupport(closeLbl);
                closeLbl.color = GrimoireTheme.WaxSealText;
            }
        }

        RefreshFullGuideLocalizedText();
    }

    private void OnEnable()
    {
        GameLocalization.LanguageChanged += OnLanguageChanged;
        OnLanguageChanged();
    }

    private void OnDisable()
    {
        GameLocalization.LanguageChanged -= OnLanguageChanged;
        if (IsModalOpen) SetModalOpen(false);
    }

    private void OnLanguageChanged()
    {
        _lastCornerHintState = -1;
        RefreshFullGuideLocalizedText();
    }

    private void RefreshFullGuideLocalizedText()
    {
        if (fullGuideModalRoot == null) return;
        Transform titleTr = fullGuideModalRoot.transform.Find("HeaderBar/TitleText");
        TMP_Text titleTmp = titleTr != null ? titleTr.GetComponent<TMP_Text>() : null;
        if (titleTmp != null)
            titleTmp.text = GameLocalization.T("ADVENTURER'S CONTROLS GUIDE  [H]", "คู่มือการควบคุมนักผจญภัย  [H]");

        string kDraw = GameUserSettings.GetKeyLabel(GameKeyAction.DrawWeapon);
        string kS1 = GameUserSettings.GetKeyLabel(GameKeyAction.Skill1);
        string kS2 = GameUserSettings.GetKeyLabel(GameKeyAction.Skill2);
        string kS3 = GameUserSettings.GetKeyLabel(GameKeyAction.Skill3);
        string kGuard = GameUserSettings.GetKeyLabel(GameKeyAction.GuardParry);
        string kParty = GameUserSettings.GetKeyLabel(GameKeyAction.PartyMenu);
        string kPvp = GameUserSettings.GetKeyLabel(GameKeyAction.PvpToggle);
        string kPing = GameUserSettings.GetKeyLabel(GameKeyAction.QuickPing);
        string kHint = GameUserSettings.GetKeyLabel(GameKeyAction.CornerHints);

        string kHeavyEn = GameUserSettings.HoldRightMouseToLook ? "R" : "RMB";
        string kHeavyTh = GameUserSettings.HoldRightMouseToLook ? "R" : "คลิกขวา";

        Transform bodyTr = fullGuideModalRoot.transform.Find("BodyText");
        TMP_Text bodyTmp = bodyTr != null ? bodyTr.GetComponent<TMP_Text>() : null;
        if (bodyTmp != null)
        {
            bodyTmp.text = GameLocalization.T(
                "<color=#F5D06B><b>COMBAT & HERO SKILLS (AURELIA / ELARA)</b></color>\n" +
                $"  •  <b>[{kDraw}]</b> Draw / Sheathe Weapon    •    <b>[LMB / {kHeavyEn}]</b> Light Combo / Heavy Attack\n" +
                $"  •  <b>[{kS1}]</b> Cyclone (Aurelia) / Astral Nova (Elara)    •    <b>[{kS2}]</b> Breaker / Arcane Comet\n" +
                $"  •  <b>[{kS3}]</b> Solar Bastion (Aurelia) / Astral Blink (Elara)    •    <b>[{kGuard}]</b> Guard / Perfect Parry    •    <b>[Shift / Ctrl]</b> Sprint / Roll (2x Roll Extinguishes Burn!)\n" +
                "  •  <b>[Space]</b> Jump (Avoids Ground Waves)    •    <b>[Middle Click]</b> Target Lock-On\n\n" +
                "<color=#F5D06B><b>WORLD, BOSSES & INTERACTION</b></color>\n" +
                "  •  <b>[E]</b> Loot / Chest / Waystone / Boss Summon Pedestal    •    <b>[G]</b> Talk NPC / Hold Revive\n" +
                "  •  <b>[2–7]</b> Hotbar Quick-Slots (Potions, Purify Elixir — Hover Tooltip, Right-Click Clear)\n\n" +
                "<color=#F5D06B><b>GRIMOIRE, BESTIARY & CO-OP</b></color>\n" +
                "  •  <b>[I / Tab]</b> Grimoire (Bag, Quests, Guide, Map, Settings)    •    <b>[M]</b> World Map\n" +
                $"  •  <b>[B]</b> Bestiary Codex    •    <b>[{kParty}]</b> Party Roster    •    <b>[{kPvp}]</b> Toggle PvP Flag\n" +
                $"  •  <b>[Enter]</b> Chat    •    <b>[{kPing}]</b> Quick Ping    •    <b>[{kHint}]</b> Toggle Corner Hints    •    <b>[Esc]</b> Menu",

                "<color=#F5D06B><b>การต่อสู้และสกิลฮีโร่ (AURELIA / ELARA)</b></color>\n" +
                $"  •  <b>[{kDraw}]</b> ชัก / เก็บอาวุธ    •    <b>[คลิกซ้าย / {kHeavyTh}]</b> ฟันคอมโบ / โจมตีหนัก\n" +
                $"  •  <b>[{kS1}]</b> พายุเพลิง (Aurelia) / แอสทรัลโนวา (Elara)    •    <b>[{kS2}]</b> ทลายเกราะ / ดาวตกอาร์เคน\n" +
                $"  •  <b>[{kS3}]</b> ปราการสุริยัน (Aurelia) / พริบตาแอสทรัล (Elara)    •    <b>[{kGuard}]</b> ตั้งการ์ด / ปัดป้องสมบูรณ์    •    <b>[Shift / Ctrl]</b> วิ่งเร็ว / กลิ้ง (กลิ้ง 2 ครั้งดับไฟไหม้ได้!)\n" +
                "  •  <b>[Space]</b> กระโดด (หลบคลื่นพื้นบอสได้)    •    <b>[คลิกกลาง]</b> ล็อกเป้าหมาย\n\n" +
                "<color=#F5D06B><b>การสำรวจ บอสโลก และการโต้ตอบ</b></color>\n" +
                "  •  <b>[E]</b> เก็บของ / หีบ / แท่นวาร์ป / แท่นอัญเชิญบอส    •    <b>[G]</b> คุย NPC / กดค้างชุบชีวิตเพื่อน\n" +
                "  •  <b>[2–7]</b> ช่องลัดไอเทม (ยาฮีล, ยาล้างคำสาป — ชี้ดูข้อมูล, คลิกขวาล้างช่อง)\n\n" +
                "<color=#F5D06B><b>คัมภีร์ สารานุกรมบอส และปาร์ตี้</b></color>\n" +
                "  •  <b>[I / Tab]</b> สมุด Grimoire (กระเป๋า, ภารกิจ, คู่มือ, แผนที่, ตั้งค่า)    •    <b>[M]</b> แผนที่โลก\n" +
                $"  •  <b>[B]</b> สารานุกรมบอส    •    <b>[{kParty}]</b> ปาร์ตี้    •    <b>[{kPvp}]</b> เปิด/ปิดโหมด PvP\n" +
                $"  •  <b>[Enter]</b> แชท    •    <b>[{kPing}]</b> ส่งสัญญาณ    •    <b>[{kHint}]</b> ซ่อน/แสดงป้ายปุ่มมุมจอ    •    <b>[Esc]</b> เมนู"
            );
        }

        if (_modalToggleCornerLabel != null)
        {
            _modalToggleCornerLabel.text = GameUserSettings.ShowControlsHint
                ? GameLocalization.Tf("Corner Hints [{0}]: ON", "ป้ายปุ่มลัดมุมจอ [{0}]: เปิด", kHint)
                : GameLocalization.Tf("Corner Hints [{0}]: OFF", "ป้ายปุ่มลัดมุมจอ [{0}]: ปิด", kHint);
        }

        if (_cornerKeyHintBadge != null)
            _cornerKeyHintBadge.text = GameLocalization.Tf("[{0}] Hide", "[{0}] ซ่อน", kHint);

        if (closeButton != null)
        {
            var closeLbl = closeButton.GetComponentInChildren<TMP_Text>();
            if (closeLbl != null)
                closeLbl.text = GameLocalization.T("Close  [H / Esc]", "ปิดหน้าต่าง  [H / Esc]");
        }
        _lastCornerHintState = -1;
    }

    private void OnDestroy()
    {
        if (IsModalOpen) GameplayInput.PopBlocker("ControlsGuideUI");
        if (Instance == this) Instance = null;
    }

    private int _lastCornerHintState = -1;

    private void Update()
    {
        var local = PlayerCombat.Local;
        bool localDead = local != null && local.IsSpawned && local.IsDead;
        if (IsModalOpen && localDead)
            SetModalOpen(false);

        var kb = Keyboard.current;
        if (kb != null)
        {
            // กดเปิด/ปิดป้ายคำใบ้มุมขวาล่างได้ทันทีตลอดเวลา (ค่าเริ่มต้น [F1] — ปรับปุ่มได้ใน Settings → Keybinds)
            if (GameUserSettings.WasPressedThisFrame(GameKeyAction.CornerHints) && !IsModalOpen && !GameplayInput.IsBlocked && !localDead)
            {
                GameAudioManager.Play(GameSfxCue.UiClick);
                GameUserSettings.SetShowControlsHint(!GameUserSettings.ShowControlsHint);
                RefreshFullGuideLocalizedText();
            }
            else if (kb[toggleKey].wasPressedThisFrame)
            {
                if (IsModalOpen)
                    SetModalOpen(false);
                else if (!GameplayInput.IsBlocked && !localDead)
                    SetModalOpen(true);
            }
            else if (IsModalOpen && kb.escapeKey.wasPressedThisFrame)
            {
                GameplayInput.MarkEscapeConsumed();
                SetModalOpen(false);
            }
        }

        // อัปเดตป้ายมุมจอแบบเรียลไทม์: ซิงก์ปุ่มที่ผู้เล่นปรับเองจาก GameUserSettings อัตโนมัติ และซ่อนขณะสู้บอส
        if (cornerHintRoot != null && cornerHintText != null)
        {
            GameUserSettings.EnsureLoaded();
            var player = PlayerCombat.Local;
            bool canShowHud = player != null && player.IsSpawned && !IsModalOpen && !GameplayInput.IsBlocked;
            bool inBossFight = BossHudUI.Instance != null && BossHudUI.Instance.IsVisible;
            bool showHint = canShowHud && GameUserSettings.ShowControlsHint && !inBossFight;
            if (cornerHintRoot.activeSelf != showHint)
                cornerHintRoot.SetActive(showHint);

            bool showCollapsed = canShowHud && (!GameUserSettings.ShowControlsHint || inBossFight);
            if (_collapsedHelpPill != null && _collapsedHelpPill.activeSelf != showCollapsed)
                _collapsedHelpPill.SetActive(showCollapsed);
            if (showCollapsed && _collapsedHelpGroup != null)
            {
                float wantAlpha = inBossFight ? 0.20f : 0.48f;
                _collapsedHelpGroup.alpha = Mathf.MoveTowards(_collapsedHelpGroup.alpha, wantAlpha, Time.unscaledDeltaTime * 5f);
            }
            if (showCollapsed && _collapsedHelpText != null)
            {
                string kHint = GameUserSettings.GetKeyLabel(GameKeyAction.CornerHints);
                string wantPill = GameLocalization.Tf("[{0}] Keys ▲", "[{0}] ปุ่มลัด ▲", kHint);
                if (!string.Equals(_collapsedHelpText.text, wantPill, System.StringComparison.Ordinal))
                    _collapsedHelpText.text = wantPill;
            }

            if (showHint)
            {
                bool inSafe = player.IsInSafeZone || SafeZone.IsPointInAnySafeZone(player.transform.position);
                var skills = PlayerSkillController.Local;
                bool isElara = skills != null && skills.CharacterIdentity == CharacterIdentityId.Elara;
                int keyHash = ((int)GameUserSettings.GetKey(GameKeyAction.DrawWeapon) * 3)
                    ^ ((int)GameUserSettings.GetKey(GameKeyAction.Skill1) * 7)
                    ^ ((int)GameUserSettings.GetKey(GameKeyAction.Skill2) * 13)
                    ^ ((int)GameUserSettings.GetKey(GameKeyAction.GuardParry) * 17)
                    ^ ((int)GameUserSettings.GetKey(GameKeyAction.PartyMenu) * 23)
                    ^ ((int)GameUserSettings.GetKey(GameKeyAction.QuickPing) * 29)
                    ^ ((int)GameUserSettings.GetKey(GameKeyAction.CornerHints) * 31)
                    ^ ((int)GameUserSettings.GetKey(GameKeyAction.Skill3) * 37);
                int hintState = (inSafe ? 2 : (player.IsWeaponDrawn ? 1 : 0))
                    + (GameLocalization.IsThai ? 10 : 0)
                    + (isElara ? 100 : 0)
                    + (keyHash << 8);
                if (hintState != _lastCornerHintState)
                {
                    _lastCornerHintState = hintState;
                    string kDraw = GameUserSettings.GetKeyLabel(GameKeyAction.DrawWeapon);
                    string kS1 = GameUserSettings.GetKeyLabel(GameKeyAction.Skill1);
                    string kS2 = GameUserSettings.GetKeyLabel(GameKeyAction.Skill2);
                    string kS3 = GameUserSettings.GetKeyLabel(GameKeyAction.Skill3);
                    string kGuard = GameUserSettings.GetKeyLabel(GameKeyAction.GuardParry);
                    string kParty = GameUserSettings.GetKeyLabel(GameKeyAction.PartyMenu);
                    string kPing = GameUserSettings.GetKeyLabel(GameKeyAction.QuickPing);
                    string kHint = GameUserSettings.GetKeyLabel(GameKeyAction.CornerHints);

                    if (_cornerKeyHintBadge != null)
                        _cornerKeyHintBadge.text = GameLocalization.Tf("[{0}] Hide", "[{0}] ซ่อน", kHint);

                    string kHeavyShort = GameUserSettings.HoldRightMouseToLook ? "R" : "RMB";
                    GameLocalization.EnsureTmpThaiSupport(cornerHintText);
                    if (GameLocalization.IsThai)
                    {
                        string weaponHint = inSafe
                            ? "<color=#42F5C8>[เขตปลอดภัย]</color> วิ่งฟรี  |  <color=#FFD166>[G]</color> ร้านค้า/ตีบวก"
                            : (player.IsWeaponDrawn
                                ? (isElara
                                    ? $"<color=#FFD166>[{kDraw}]</color> เก็บคทา  <color=#8AEBFF>[LMB/{kHeavyShort}]</color> ยิงเวท  <color=#D6A8FF>[{kS1}/{kS2}/{kS3}]</color> สกิล  <color=#FFD166>[{kGuard}]</color> การ์ด"
                                    : $"<color=#FFD166>[{kDraw}]</color> เก็บดาบ  <color=#FFD166>[LMB/{kHeavyShort}]</color> ฟัน  <color=#FF6B6B>[{kS1}/{kS2}/{kS3}]</color> สกิล  <color=#FFD166>[{kGuard}]</color> การ์ด")
                                : (isElara
                                    ? $"<color=#8AEBFF>[{kDraw}] ชักคทาเวทเพื่อเข้าสู่การต่อสู้!</color>"
                                    : $"<color=#FF9F43>[{kDraw}] ชักดาบใหญ่เพื่อเข้าสู่การต่อสู้!</color>"));
                        cornerHintText.text =
                            $"{weaponHint}\n" +
                            $"<color=#D0DCE8>[E]</color> เก็บ/วาร์ป/บอส  <color=#D0DCE8>[G]</color> NPC/ชุบ  <color=#D0DCE8>[Enter]</color> แชท  <color=#D0DCE8>[{kPing}]</color> เรียก\n" +
                            $"<color=#D0DCE8>[I]</color> สมุด  <color=#FFD166>[B]</color> สมุดบอส  <color=#D0DCE8>[M]</color> แผนที่  <color=#D0DCE8>[{kParty}]</color> ตี้  <color=#FFD166>[H]</color> คู่มือ";
                    }
                    else
                    {
                        string weaponHint = inSafe
                            ? "<color=#42F5C8>[Safe Zone]</color> Free Sprint  |  <color=#FFD166>[G]</color> Shop & Forge"
                            : (player.IsWeaponDrawn
                                ? (isElara
                                    ? $"<color=#FFD166>[{kDraw}]</color> Sheathe  <color=#8AEBFF>[LMB/{kHeavyShort}]</color> Bolt  <color=#D6A8FF>[{kS1}/{kS2}/{kS3}]</color> Spells  <color=#FFD166>[{kGuard}]</color> Guard"
                                    : $"<color=#FFD166>[{kDraw}]</color> Sheathe  <color=#FFD166>[LMB/{kHeavyShort}]</color> Hit  <color=#FF6B6B>[{kS1}/{kS2}/{kS3}]</color> Skills  <color=#FFD166>[{kGuard}]</color> Guard")
                                : (isElara
                                    ? $"<color=#8AEBFF>[{kDraw}] Draw Arcane Staff to Fight!</color>"
                                    : $"<color=#FF9F43>[{kDraw}] Draw GreatSword to Fight!</color>"));
                        cornerHintText.text =
                            $"{weaponHint}\n" +
                            $"<color=#D0DCE8>[E]</color> Loot/Warp/Boss  <color=#D0DCE8>[G]</color> NPC/Revive  <color=#D0DCE8>[Enter]</color> Chat  <color=#D0DCE8>[{kPing}]</color> Ping\n" +
                            $"<color=#D0DCE8>[I]</color> Grimoire  <color=#FFD166>[B]</color> Bestiary  <color=#D0DCE8>[M]</color> Map  <color=#D0DCE8>[{kParty}]</color> Party  <color=#FFD166>[H]</color> Help";
                    }
                }
            }
        }
    }

    public void SetModalOpen(bool open)
    {
        if (open == IsModalOpen) return;
        if (open && GameplayInput.IsBlocked) return;

        IsModalOpen = open;
        if (fullGuideModalRoot != null)
        {
            fullGuideModalRoot.SetActive(open);
            if (open) UIModalAnimator.PlayOpen(fullGuideModalRoot);
        }

        if (open) GameplayInput.PushBlocker("ControlsGuideUI");
        else GameplayInput.PopBlocker("ControlsGuideUI");
    }
}
