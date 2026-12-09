using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// คู่มือแนะนำผู้เล่นใหม่แบบ Interactive 4 ขั้นตอน (First-Time Onboarding Checklist):
///   - แสดงเฉพาะผู้เล่นที่ยังไม่เคยผ่าน (บันทึกใน GameUserSettings.OnboardingTutorialCompleted)
///   - ไม่บล็อกการเล่น (Non-blocking) และติ๊กถูกแต่ละขั้นอัตโนมัติเมื่อผู้เล่นกดทำจริง:
///     1. ชักอาวุธด้วย [1]
///     2. โจมตี [คลิกซ้าย] หรือใช้สกิล [Q] / [X]
///     3. ตั้งการ์ด/ปัดป้อง [F] หรือกลิ้งหลบ [Shift]
///     4. เปิดสมุด Grimoire [I] หรือคุยกับ NPC [E / G]
///   - มีปุ่มข้าม (Skip) และสามารถกดดูซ้ำได้ทุกเมื่อจากหน้า Settings → Combat &amp; HUD
/// </summary>
[DisallowMultipleComponent]
public sealed class OnboardingTutorialUI : MonoBehaviour
{
    public static OnboardingTutorialUI Instance { get; private set; }

    private static readonly Color GoldBright = new Color(0.98f, 0.85f, 0.46f, 1f);
    private static readonly Color IvoryText = new Color(0.96f, 0.94f, 0.89f, 1f);
    private static readonly Color DoneGreen = new Color(0.45f, 0.94f, 0.58f, 1f);

    private GameObject _panelRoot;
    private RectTransform _cardRect;
    private CanvasGroup _group;
    private Text _headerText;
    private Text _skipBtnText;
    private readonly Text[] _stepTexts = new Text[4];
    private readonly bool[] _stepDone = new bool[4];

    private bool _completedAll;
    private float _hideAfterAt = -1f;
    private Font _font;
    private bool _lastInPartyOffset;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        Instance = null;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Bootstrap()
    {
        if (Instance != null) return;
        var existing = FindAnyObjectByType<OnboardingTutorialUI>();
        if (existing != null)
        {
            Instance = existing;
            return;
        }
        var go = new GameObject("[OnboardingTutorialUI]");
        DontDestroyOnLoad(go);
        Instance = go.AddComponent<OnboardingTutorialUI>();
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
        GameUserSettings.EnsureLoaded();
        BuildUi();

        GameLocalization.LanguageChanged += RefreshTexts;
        GameUserSettings.SettingsChanged += RefreshTexts;
        GameUserSettings.OnboardingResetRequested += OnResetRequested;
        RefreshTexts();
    }

    private void OnDestroy()
    {
        GameLocalization.LanguageChanged -= RefreshTexts;
        GameUserSettings.SettingsChanged -= RefreshTexts;
        GameUserSettings.OnboardingResetRequested -= OnResetRequested;
        if (Instance == this) Instance = null;
    }

    private void OnResetRequested()
    {
        for (int i = 0; i < _stepDone.Length; i++) _stepDone[i] = false;
        _completedAll = false;
        _hideAfterAt = -1f;
        if (_group != null) _group.alpha = 1f;
        RefreshTexts();
    }

    private void Update()
    {
        if (_panelRoot == null) return;

        bool canShow = ShouldShow();
        if (_panelRoot.activeSelf != canShow)
            _panelRoot.SetActive(canShow);
        if (!canShow) return;

        // ปรับตำแหน่งอัตโนมัติเมื่ออยู่ในปาร์ตี้ เพื่อไม่ให้ทับกับแถบ Party HUD ฝั่งซ้ายบนจอ 1366x768
        bool inParty = PartyManager.Instance != null && PartyManager.Instance.IsInParty;
        if (_cardRect != null && inParty != _lastInPartyOffset)
        {
            _lastInPartyOffset = inParty;
            _cardRect.anchoredPosition = inParty
                ? new Vector2(308f, -148f)
                : new Vector2(18f, -296f);
        }

        if (_completedAll)
        {
            if (_hideAfterAt > 0f && Time.unscaledTime >= _hideAfterAt && _group != null)
            {
                _group.alpha = Mathf.MoveTowards(_group.alpha, 0f, Time.unscaledDeltaTime * 1.6f);
                if (_group.alpha <= 0.01f)
                {
                    GameUserSettings.MarkOnboardingTutorialCompleted(true);
                    _panelRoot.SetActive(false);
                }
            }
            return;
        }

        // ตรวจจับการกระทำจริงของผู้เล่นเพื่อติ๊กถูกทีละขั้น
        var combat = PlayerCombat.Local;
        var kb = Keyboard.current;
        var mouse = Mouse.current;

        if (!_stepDone[0] && ((combat != null && combat.IsSpawned && combat.IsWeaponDrawn) || GameUserSettings.WasPressedThisFrame(GameKeyAction.DrawWeapon)))
            CompleteStep(0);

        if (!_stepDone[1] && !GameplayInput.IsBlocked)
        {
            bool pressedAttack = (mouse != null && (mouse.leftButton.wasPressedThisFrame || mouse.rightButton.wasPressedThisFrame))
                || GameUserSettings.WasPressedThisFrame(GameKeyAction.Skill1)
                || GameUserSettings.WasPressedThisFrame(GameKeyAction.Skill2)
                || GameUserSettings.WasPressedThisFrame(GameKeyAction.Skill3);
            if (pressedAttack) CompleteStep(1);
        }

        if (!_stepDone[2] && !GameplayInput.IsBlocked)
        {
            bool pressedDef = (combat != null && combat.IsSpawned && (combat.IsBlocking || combat.IsDodging))
                || GameUserSettings.WasPressedThisFrame(GameKeyAction.GuardParry)
                || (kb != null && (kb.leftCtrlKey.wasPressedThisFrame || kb.rightCtrlKey.wasPressedThisFrame));
            if (pressedDef) CompleteStep(2);
        }

        if (!_stepDone[3])
        {
            bool openedMenuOrNpc = (InventoryUI.Instance != null && InventoryUI.Instance.IsOpen)
                || (kb != null && (kb.eKey.wasPressedThisFrame || kb.gKey.wasPressedThisFrame || kb.iKey.wasPressedThisFrame));
            if (openedMenuOrNpc) CompleteStep(3);
        }
    }

    private bool ShouldShow()
    {
        if (GameUserSettings.OnboardingTutorialCompleted && !_completedAll) return false;
        if (GrimoireLoadingScreenUI.IsVisible) return false;
        if (CharacterSelectPopupUI.Instance != null && CharacterSelectPopupUI.Instance.IsOpen) return false;

        string scene = SceneManager.GetActiveScene().name;
        if (string.IsNullOrEmpty(scene) || scene.StartsWith("Lobby", System.StringComparison.OrdinalIgnoreCase))
            return false;

        var combat = PlayerCombat.Local;
        if (combat == null || !combat.IsSpawned) return false;

        // ซ่อนชั่วคราวขณะเปิด Modal เต็มจอ (เช่น Grimoire / Shop / Settings) หรือกำลังสู้บอส
        if (GameplayInput.IsBlocked) return false;
        if (BossHudUI.Instance != null && BossHudUI.Instance.IsVisible) return false;

        return true;
    }

    private void CompleteStep(int idx)
    {
        if (idx < 0 || idx >= _stepDone.Length || _stepDone[idx]) return;
        _stepDone[idx] = true;
        GameAudioManager.Play(GameSfxCue.UiClick);

        bool all = true;
        for (int i = 0; i < _stepDone.Length; i++)
        {
            if (!_stepDone[i]) { all = false; break; }
        }
        if (all)
        {
            _completedAll = true;
            _hideAfterAt = Time.unscaledTime + 2.6f;
            GameAudioManager.Play(GameSfxCue.UiOpen);
        }
        RefreshTexts();
    }

    private void OnClickSkip()
    {
        GameAudioManager.Play(GameSfxCue.UiClose);
        _completedAll = false;
        GameUserSettings.MarkOnboardingTutorialCompleted(true);
        if (_panelRoot != null) _panelRoot.SetActive(false);
    }

    private void RefreshTexts()
    {
        if (_headerText != null)
        {
            _headerText.text = _completedAll
                ? GameLocalization.T("★ READY FOR ADVENTURE!", "★ พร้อมออกผจญภัยแล้ว!")
                : GameLocalization.T("ADVENTURER BASICS", "คู่มือเริ่มต้นนักผจญภัย");
            _headerText.color = _completedAll ? DoneGreen : GoldBright;
        }
        if (_skipBtnText != null)
            _skipBtnText.text = GameLocalization.T("Skip", "ข้าม");

        string kDraw = GameUserSettings.GetKeyLabel(GameKeyAction.DrawWeapon);
        string kS1 = GameUserSettings.GetKeyLabel(GameKeyAction.Skill1);
        string kS2 = GameUserSettings.GetKeyLabel(GameKeyAction.Skill2);
        string kS3 = GameUserSettings.GetKeyLabel(GameKeyAction.Skill3);
        string kGuard = GameUserSettings.GetKeyLabel(GameKeyAction.GuardParry);

        string[] en =
        {
            $"Press [{kDraw}] to draw your weapon",
            $"Attack [LMB] or cast skill [{kS1}] / [{kS2}] / [{kS3}]",
            $"Guard [{kGuard}] or Dodge Roll [Ctrl]",
            "Open Grimoire [I] or interact [E / G]"
        };
        string[] th =
        {
            $"กด [{kDraw}] เพื่อชักอาวุธประจำตัว",
            $"โจมตี [คลิกซ้าย] หรือใช้สกิล [{kS1}] / [{kS2}]",
            $"ตั้งการ์ด [{kGuard}] หรือกลิ้งหลบ [Ctrl]",
            "เปิดสมุด [I] หรือคุยกับ NPC [E / G]"
        };

        for (int i = 0; i < _stepTexts.Length; i++)
        {
            if (_stepTexts[i] == null) continue;
            string mark = _stepDone[i] ? "✓  " : "○  ";
            _stepTexts[i].text = mark + GameLocalization.T(en[i], th[i]);
            _stepTexts[i].color = _stepDone[i] ? DoneGreen : IvoryText;
        }
    }

    private void BuildUi()
    {
        var canvasGo = new GameObject("OnboardingTutorialCanvas");
        canvasGo.transform.SetParent(transform, false);
        UITheme.ConfigureCanvas(canvasGo, UISortOrder.BossHud + 1, addRaycaster: true);

        var cardGo = new GameObject("OnboardingCard", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(CanvasGroup));
        cardGo.transform.SetParent(canvasGo.transform, false);
        _panelRoot = cardGo;
        _group = cardGo.GetComponent<CanvasGroup>();

        // วางฝั่งซ้ายใต้ปุ่ม PvP [V] (y = -296) ไม่ชน Minimap, Bestiary, Party หรือ Chat
        var rt = (RectTransform)cardGo.transform;
        _cardRect = rt;
        rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0f, 1f);
        rt.anchoredPosition = new Vector2(18f, -296f);
        rt.sizeDelta = new Vector2(288f, 152f);

        var bg = cardGo.GetComponent<Image>();
        Sprite plaque = GrimoireTheme.GetTooltipDarkSprite();
        if (plaque != null)
            GrimoireTheme.ApplySliced(bg, plaque, new Color(0.90f, 0.84f, 0.76f, 0.94f));
        else
            bg.color = new Color(0.06f, 0.05f, 0.042f, 0.90f);
        bg.raycastTarget = false;
        UITheme.AddShadow(cardGo, 3f);

        _headerText = MakeText(rt, "Header", "ADVENTURER BASICS", 12, FontStyle.Bold, TextAnchor.MiddleLeft, GoldBright);
        PlaceTopLeft(_headerText.rectTransform, 14f, 10f, 200f, 20f);
        UITheme.AddOutline(_headerText.gameObject);

        // ปุ่ม Skip เล็กๆ มุมขวาบนของการ์ด
        var skipGo = new GameObject("SkipBtn", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Button));
        skipGo.transform.SetParent(rt, false);
        PlaceTopLeft((RectTransform)skipGo.transform, 224f, 9f, 52f, 22f);
        var skipBg = skipGo.GetComponent<Image>();
        skipBg.color = new Color(0.18f, 0.14f, 0.11f, 0.85f);
        var skipBtn = skipGo.GetComponent<Button>();
        skipBtn.targetGraphic = skipBg;
        skipBtn.onClick.AddListener(OnClickSkip);

        _skipBtnText = MakeText(skipGo.transform, "Lbl", "Skip", 10, FontStyle.Bold, TextAnchor.MiddleCenter, GoldBright);
        _skipBtnText.rectTransform.anchorMin = Vector2.zero;
        _skipBtnText.rectTransform.anchorMax = Vector2.one;
        _skipBtnText.rectTransform.offsetMin = Vector2.zero;
        _skipBtnText.rectTransform.offsetMax = Vector2.zero;

        var line = new GameObject("Line", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        line.transform.SetParent(rt, false);
        var lineImg = line.GetComponent<Image>();
        lineImg.color = new Color(0.84f, 0.70f, 0.42f, 0.30f);
        lineImg.raycastTarget = false;
        PlaceTopLeft(lineImg.rectTransform, 14f, 34f, 260f, 1f);

        for (int i = 0; i < 4; i++)
        {
            var st = MakeText(rt, $"Step_{i}", "", 12, FontStyle.Normal, TextAnchor.MiddleLeft, IvoryText);
            PlaceTopLeft(st.rectTransform, 14f, 42f + i * 25f, 262f, 22f);
            UITheme.AddOutline(st.gameObject);
            _stepTexts[i] = st;
        }

        cardGo.SetActive(false);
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

    private static void PlaceTopLeft(RectTransform rt, float x, float y, float w, float h)
    {
        rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0f, 1f);
        rt.anchoredPosition = new Vector2(x, -y);
        rt.sizeDelta = new Vector2(w, h);
    }
}
