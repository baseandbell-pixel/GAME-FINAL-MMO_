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
    private GameObject _collapsedHelpPill;
    private CanvasGroup _collapsedHelpGroup;
    private Text _collapsedHelpText;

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

            // จัดขนาดให้กระชับไม่ชนปลายหอกขวาของแถบ Hotbar กลางล่าง (496x86 ยึดมุมขวาล่าง -18, 16)
            var rootRt = cornerHintRoot.GetComponent<RectTransform>();
            if (rootRt != null)
            {
                rootRt.anchorMin = rootRt.anchorMax = new Vector2(1f, 0f);
                rootRt.pivot = new Vector2(1f, 0f);
                rootRt.anchoredPosition = new Vector2(-18f, 16f);
                rootRt.sizeDelta = new Vector2(496f, 88f);
            }

            // เพิ่มปุ่มกากบาท [x] มุมขวาบนของป้าย เพื่อให้ผู้เล่นกดปิดซ่อนป้ายนี้ได้ทันทีไม่รกตา!
            if (_cornerCloseBtn == null)
            {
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

            // สร้างปุ่มจิ๋ว [H] คู่มือ มุมขวาล่างเมื่อพับป้ายเก็บ (กดคลิกเพื่อกางกลับ หรือเปิดคู่มือ)
            if (_collapsedHelpPill == null && cornerHintRoot.transform.parent != null)
            {
                var pillGo = new GameObject("CollapsedHelpPill", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Button));
                pillGo.transform.SetParent(cornerHintRoot.transform.parent, false);
                var prt = (RectTransform)pillGo.transform;
                prt.anchorMin = prt.anchorMax = prt.pivot = new Vector2(1f, 0f);
                prt.anchoredPosition = new Vector2(-18f, 16f);
                prt.sizeDelta = new Vector2(112f, 28f);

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
                _collapsedHelpGroup.alpha = 0.62f;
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
            trt.offsetMax = new Vector2(-36f, -10f); // เว้นมุมขวาให้ปุ่ม [x] 22px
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

            var headerBar = fullGuideModalRoot.transform.Find("HeaderBar")?.GetComponent<Image>();
            if (headerBar != null)
                headerBar.color = new Color(0.16f, 0.11f, 0.07f, 0.95f);

            var titleTmp = fullGuideModalRoot.transform.Find("HeaderBar/TitleText")?.GetComponent<TMP_Text>();
            if (titleTmp != null)
            {
                GameLocalization.EnsureTmpThaiSupport(titleTmp);
                titleTmp.color = GrimoireTheme.BrassGoldBright;
            }

            var bodyTmp = fullGuideModalRoot.transform.Find("BodyText")?.GetComponent<TMP_Text>();
            if (bodyTmp != null)
            {
                GameLocalization.EnsureTmpThaiSupport(bodyTmp);
                bodyTmp.color = GrimoireTheme.ParchmentLight;
                bodyTmp.lineSpacing = 8f;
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
        var titleTmp = fullGuideModalRoot.transform.Find("HeaderBar/TitleText")?.GetComponent<TMP_Text>();
        if (titleTmp != null)
            titleTmp.text = GameLocalization.T("ADVENTURER'S CONTROLS GUIDE  [H]", "คู่มือการควบคุมนักผจญภัย  [H]");

        var bodyTmp = fullGuideModalRoot.transform.Find("BodyText")?.GetComponent<TMP_Text>();
        if (bodyTmp != null)
        {
            bodyTmp.text = GameLocalization.T(
                "<color=#F5D06B><b>COMBAT & SKILLS</b></color>\n" +
                "  •  <b>[1]</b> Draw / Sheathe GreatSword    •    <b>[LMB / R]</b> Light & Combo Attack\n" +
                "  •  <b>[Q]</b> Cyclone Skill    •    <b>[X]</b> Armor Breaker    •    <b>[F]</b> Guard / Perfect Parry\n" +
                "  •  <b>[Shift]</b> Sprint    •    <b>[Space]</b> Jump    •    <b>[Middle Click]</b> Target Lock-On\n\n" +
                "<color=#F5D06B><b>WORLD & INTERACTION</b></color>\n" +
                "  •  <b>[E]</b> Pick Up Loot / Open Chest / Waystone    •    <b>[G]</b> Talk NPC / Hold to Revive Ally\n" +
                "  •  <b>[2–7]</b> Hotbar Quick-Slots (Hover for Tooltip, Right-Click to Clear)\n\n" +
                "<color=#F5D06B><b>GRIMOIRE & CO-OP</b></color>\n" +
                "  •  <b>[I / Tab]</b> Character & Bag    •    <b>[J]</b> Item Guide    •    <b>[M]</b> World Map\n" +
                "  •  <b>[P]</b> Party Roster    •    <b>[Enter]</b> Co-op Chat    •    <b>[T]</b> Quick Ping\n" +
                "  •  <b>[F8]</b> Graphics Settings    •    <b>[Esc]</b> Grimoire Settings & Session",

                "<color=#F5D06B><b>การต่อสู้และสกิล</b></color>\n" +
                "  •  <b>[1]</b> ชัก / เก็บดาบใหญ่    •    <b>[คลิกซ้าย / R]</b> โจมตีคอมโบ\n" +
                "  •  <b>[Q]</b> สกิลพายุหมุน    •    <b>[X]</b> สกิลทลายเกราะ    •    <b>[F]</b> ตั้งการ์ด / ปัดป้องสมบูรณ์\n" +
                "  •  <b>[Shift]</b> วิ่งเร็ว    •    <b>[Space]</b> กระโดด    •    <b>[คลิกกลาง]</b> ล็อกเป้าหมาย\n\n" +
                "<color=#F5D06B><b>การสำรวจและโต้ตอบ</b></color>\n" +
                "  •  <b>[E]</b> เก็บไอเทม / เปิดหีบ / แท่นวาร์ป    •    <b>[G]</b> คุยกับ NPC / กดค้างเพื่อชุบชีวิตเพื่อน\n" +
                "  •  <b>[2–7]</b> ช่องลัดไอเทม (เอาเมาส์ชี้ดูข้อมูล, คลิกขวาเพื่อล้างช่อง)\n\n" +
                "<color=#F5D06B><b>คัมภีร์และปาร์ตี้</b></color>\n" +
                "  •  <b>[I / Tab]</b> ตัวละครและกระเป๋า    •    <b>[J]</b> คู่มือไอเทม    •    <b>[M]</b> แผนที่โลก\n" +
                "  •  <b>[P]</b> จัดการปาร์ตี้    •    <b>[Enter]</b> แชทในห้อง    •    <b>[T]</b> ส่งสัญญาณด่วน\n" +
                "  •  <b>[F8]</b> ตั้งค่ากราฟิก    •    <b>[Esc]</b> เมนูตั้งค่าและออกจากเกม"
            );
        }

        if (closeButton != null)
        {
            var closeLbl = closeButton.GetComponentInChildren<TMP_Text>();
            if (closeLbl != null)
                closeLbl.text = GameLocalization.T("Close  [H / Esc]", "ปิดหน้าต่าง  [H / Esc]");
        }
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
            if (kb[toggleKey].wasPressedThisFrame)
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

        // อัปเดตป้ายมุมจอแบบเรียลไทม์: พับเก็บอัตโนมัติขณะสู้เวิลด์บอส (หรือเมื่อกด [x]) และซ่อนเมื่อเปิด Modal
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
                float wantAlpha = inBossFight ? 0.24f : 0.62f;
                _collapsedHelpGroup.alpha = Mathf.MoveTowards(_collapsedHelpGroup.alpha, wantAlpha, Time.unscaledDeltaTime * 5f);
            }
            if (showCollapsed && _collapsedHelpText != null)
            {
                string wantPill = GameLocalization.T("[H] Keys ▲", "[H] ปุ่มลัด ▲");
                if (!string.Equals(_collapsedHelpText.text, wantPill, System.StringComparison.Ordinal))
                    _collapsedHelpText.text = wantPill;
            }

            if (showHint)
            {
                bool inSafe = player.IsInSafeZone || SafeZone.IsPointInAnySafeZone(player.transform.position);
                int hintState = (inSafe ? 2 : (player.IsWeaponDrawn ? 1 : 0)) + (GameLocalization.IsThai ? 10 : 0);
                if (hintState != _lastCornerHintState)
                {
                    _lastCornerHintState = hintState;
                    GameLocalization.EnsureTmpThaiSupport(cornerHintText);
                    if (GameLocalization.IsThai)
                    {
                        string weaponHint = inSafe
                            ? "<color=#42F5C8>[เขตปลอดภัย]</color> วิ่งฟรี  |  <color=#FFD166>[G]</color> ร้านค้า/ตีบวก"
                            : (player.IsWeaponDrawn
                                ? "<color=#FFD166>[1]</color> เก็บดาบ  <color=#FFD166>[LMB/R]</color> ฟัน  <color=#FF6B6B>[Q/X]</color> สกิล  <color=#FFD166>[F]</color> การ์ด"
                                : "<color=#FF9F43>[1] ชักดาบใหญ่เพื่อเข้าสู่การต่อสู้!</color>");
                        cornerHintText.text =
                            $"{weaponHint}\n" +
                            "<color=#D0DCE8>[E]</color> เก็บ/วาร์ป  <color=#D0DCE8>[G]</color> NPC/ชุบ  <color=#D0DCE8>[Enter]</color> แชท  <color=#D0DCE8>[T]</color> เรียก\n" +
                            "<color=#D0DCE8>[I]</color> กระเป๋า  <color=#D0DCE8>[M]</color> แผนที่  <color=#D0DCE8>[P]</color> ตี้  <color=#FFD166>[H]</color> คู่มือ  <color=#D0DCE8>[Esc]</color> ตั้งค่า";
                    }
                    else
                    {
                        string weaponHint = inSafe
                            ? "<color=#42F5C8>[Safe Zone]</color> Free Sprint  |  <color=#FFD166>[G]</color> Shop & Forge"
                            : (player.IsWeaponDrawn
                                ? "<color=#FFD166>[1]</color> Sheathe  <color=#FFD166>[LMB/R]</color> Hit  <color=#FF6B6B>[Q/X]</color> Skills  <color=#FFD166>[F]</color> Guard"
                                : "<color=#FF9F43>[1] Draw GreatSword to Fight!</color>");
                        cornerHintText.text =
                            $"{weaponHint}\n" +
                            "<color=#D0DCE8>[E]</color> Loot/Warp  <color=#D0DCE8>[G]</color> NPC/Revive  <color=#D0DCE8>[Enter]</color> Chat  <color=#D0DCE8>[T]</color> Ping\n" +
                            "<color=#D0DCE8>[I]</color> Bag  <color=#D0DCE8>[M]</color> Map  <color=#D0DCE8>[P]</color> Party  <color=#FFD166>[H]</color> Help  <color=#D0DCE8>[Esc]</color> Menu";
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
