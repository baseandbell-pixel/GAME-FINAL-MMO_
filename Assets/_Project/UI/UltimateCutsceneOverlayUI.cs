using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// หน้าจอ Cinematic Overlay สำหรับคัตซีนสกิลอันติ [X] แบบ Hybrid (Local-Only 100% ปลอดภัยสำหรับ Co-op 8 คน):
///   - แถบหนังโรงสีดำบน-ล่าง (Letterbox) พร้อมเส้นขอบเรืองแสงตามธีมเซ็ต (Mystic Light / Mystic Dark / Arcane / Crimson)
///   - ขอบจอ Vignette สีออร่าและแฟลชจังหวะเปิด-จังหวะฟาดระเบิด (ไม่แสบตา ไม่บังตัวละคร)
///   - ป้ายชื่อสกิลอันติสไลด์เข้ามุมขวาแบบ Anime / Action-RPG (จัดคู่กับช็อตซูมหน้าฮีโร่ด้านซ้าย-กลาง)
///   - ไม่รับ Raycast ใดๆ (blocksRaycasts = false) และไม่มี GC Allocation ต่อเฟรม (0 FPS Drop)
/// </summary>
public class UltimateCutsceneOverlayUI : MonoBehaviour
{
    public static UltimateCutsceneOverlayUI Instance { get; private set; }

    private Canvas _canvas;
    private CanvasGroup _rootGroup;
    private RectTransform _topBar;
    private RectTransform _bottomBar;
    private Image _topTrim;
    private Image _bottomTrim;
    private Image _topGlow;
    private Image _bottomGlow;
    private Image _vignetteImg;
    private Image _speedLinesImg;
    private RectTransform _speedLinesRect;
    private Image _flashImg;

    private RectTransform _bannerRoot;
    private CanvasGroup _bannerGroup;
    private Image _bannerBackdrop;
    private RectTransform _bannerSheenRect;
    private Image _bannerSheenImg;
    private RectTransform _crestOuterRect;
    private Image _crestOuterImg;
    private RectTransform _crestInnerRect;
    private Image _crestInnerImg;
    private RectTransform _slashLineRect;
    private Image _slashLineImg;
    private Image _bannerTopRule;
    private Image _bannerBottomRule;
    private Text _eyebrowText;
    private Text _titleText;
    private Text _subtitleText;

    private Sprite _vignetteSprite;
    private Sprite _speedLinesSprite;
    private Sprite _bannerGradSprite;

    private bool _active;
    private bool _cancelling;
    private bool _empowered;
    private float _elapsed;
    private float _totalDuration;
    private float _barMaxHeight;
    private float _flashAlpha;
    private float _impactPulse;
    private float _cancelElapsed;
    private Color _themeAccent = new Color(1.00f, 0.78f, 0.24f, 1f);
    private Color _themeGlow = new Color(1.00f, 0.92f, 0.56f, 1f);
    private Color _themeVignette = new Color(0.95f, 0.65f, 0.14f, 1f);

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatic()
    {
        Instance = null;
    }

    public static void Play(
        bool empowered,
        bool isMage,
        MysticVisualTheme theme,
        string skillTitle,
        string subtitle)
    {
        GameUserSettings.EnsureLoaded();
        if (!GameUserSettings.UltimateCutsceneEnabled) return;

        EnsureInstance();
        if (Instance != null)
            Instance.BeginOverlay(empowered, isMage, theme, skillTitle, subtitle);
    }

    public static void TriggerImpactFlash()
    {
        if (Instance != null)
            Instance.PulseImpactFlash();
    }

    public static void Cancel()
    {
        if (Instance != null)
            Instance.BeginCancel();
    }

    private static void EnsureInstance()
    {
        if (Instance != null) return;
        var go = new GameObject("UltimateCutsceneOverlayUI");
        DontDestroyOnLoad(go);
        Instance = go.AddComponent<UltimateCutsceneOverlayUI>();
    }

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;
        BuildUi();
        SetVisible(false);
        SceneManager.sceneLoaded += OnSceneChangedReset;
        SceneManager.sceneUnloaded += OnSceneUnloadedReset;
    }

    private void OnSceneChangedReset(Scene scene, LoadSceneMode mode) => ForceHideImmediate();
    private void OnSceneUnloadedReset(Scene scene) => ForceHideImmediate();

    private void ForceHideImmediate()
    {
        _active = false;
        _cancelling = false;
        _flashAlpha = 0f;
        _impactPulse = 0f;
        SetVisible(false);
    }

    private void OnDestroy()
    {
        SceneManager.sceneLoaded -= OnSceneChangedReset;
        SceneManager.sceneUnloaded -= OnSceneUnloadedReset;
        if (_vignetteSprite != null)
        {
            if (_vignetteSprite.texture != null) Destroy(_vignetteSprite.texture);
            Destroy(_vignetteSprite);
            _vignetteSprite = null;
        }
        if (_speedLinesSprite != null)
        {
            if (_speedLinesSprite.texture != null) Destroy(_speedLinesSprite.texture);
            Destroy(_speedLinesSprite);
            _speedLinesSprite = null;
        }
        if (_bannerGradSprite != null)
        {
            if (_bannerGradSprite.texture != null) Destroy(_bannerGradSprite.texture);
            Destroy(_bannerGradSprite);
            _bannerGradSprite = null;
        }
        if (Instance == this) Instance = null;
    }

    private void BuildUi()
    {
        _canvas = gameObject.AddComponent<Canvas>();
        _canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        _canvas.sortingOrder = 215;

        var scaler = gameObject.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
        scaler.matchWidthOrHeight = 0.5f;

        var rootGo = new GameObject("Root", typeof(RectTransform), typeof(CanvasGroup));
        rootGo.transform.SetParent(transform, false);
        var rootRt = (RectTransform)rootGo.transform;
        StretchFull(rootRt);
        _rootGroup = rootGo.GetComponent<CanvasGroup>();
        _rootGroup.blocksRaycasts = false;
        _rootGroup.interactable = false;

        // 1) ขอบจอ Vignette สีธีมออร่า + เส้นความเร็วสไตล์อนิเมะ (Radial Speed-Lines รอบขอบจอ — สร้างครั้งเดียว 0 GC)
        _vignetteSprite = CreateRadialVignetteSprite();
        _vignetteImg = CreateImg(rootGo.transform, "ThemeVignette", Color.clear);
        _vignetteImg.sprite = _vignetteSprite;
        StretchFull(_vignetteImg.rectTransform);

        _speedLinesSprite = CreateRadialSpeedLinesSprite();
        _speedLinesImg = CreateImg(rootGo.transform, "AnimeSpeedLines", Color.clear);
        _speedLinesImg.sprite = _speedLinesSprite;
        _speedLinesRect = _speedLinesImg.rectTransform;
        _speedLinesRect.anchorMin = new Vector2(0.5f, 0.5f);
        _speedLinesRect.anchorMax = new Vector2(0.5f, 0.5f);
        _speedLinesRect.pivot = new Vector2(0.5f, 0.5f);
        _speedLinesRect.sizeDelta = new Vector2(2360f, 1420f);
        _speedLinesRect.anchoredPosition = Vector2.zero;

        // 2) แฟลชแสงจังหวะเปิดคัตซีนและจังหวะฟาดระเบิด (นุ่มตา ไม่ขาวโพลน)
        _flashImg = CreateImg(rootGo.transform, "ImpactFlash", Color.clear);
        StretchFull(_flashImg.rectTransform);

        // 3) แถบหนังโรงด้านบน + เส้นขอบเรืองแสง + แสงฟุ้งบางๆ
        var topGo = CreateImg(rootGo.transform, "LetterboxTop", new Color(0.02f, 0.02f, 0.03f, 0.96f));
        _topBar = topGo.rectTransform;
        _topBar.anchorMin = new Vector2(0f, 1f);
        _topBar.anchorMax = new Vector2(1f, 1f);
        _topBar.pivot = new Vector2(0.5f, 1f);
        _topBar.anchoredPosition = Vector2.zero;
        _topBar.sizeDelta = new Vector2(0f, 0f);

        _topTrim = CreateImg(topGo.transform, "TopTrim", Color.white);
        var ttRt = _topTrim.rectTransform;
        ttRt.anchorMin = new Vector2(0f, 0f);
        ttRt.anchorMax = new Vector2(1f, 0f);
        ttRt.pivot = new Vector2(0.5f, 0f);
        ttRt.anchoredPosition = Vector2.zero;
        ttRt.sizeDelta = new Vector2(0f, 2.5f);

        _topGlow = CreateImg(topGo.transform, "TopGlow", Color.clear);
        var tgRt = _topGlow.rectTransform;
        tgRt.anchorMin = new Vector2(0f, 0f);
        tgRt.anchorMax = new Vector2(1f, 0f);
        tgRt.pivot = new Vector2(0.5f, 1f);
        tgRt.anchoredPosition = Vector2.zero;
        tgRt.sizeDelta = new Vector2(0f, 10f);

        // 4) แถบหนังโรงด้านล่าง + เส้นขอบเรืองแสง + แสงฟุ้งบางๆ
        var botGo = CreateImg(rootGo.transform, "LetterboxBottom", new Color(0.02f, 0.02f, 0.03f, 0.96f));
        _bottomBar = botGo.rectTransform;
        _bottomBar.anchorMin = new Vector2(0f, 0f);
        _bottomBar.anchorMax = new Vector2(1f, 0f);
        _bottomBar.pivot = new Vector2(0.5f, 0f);
        _bottomBar.anchoredPosition = Vector2.zero;
        _bottomBar.sizeDelta = new Vector2(0f, 0f);

        _bottomTrim = CreateImg(botGo.transform, "BottomTrim", Color.white);
        var btRt = _bottomTrim.rectTransform;
        btRt.anchorMin = new Vector2(0f, 1f);
        btRt.anchorMax = new Vector2(1f, 1f);
        btRt.pivot = new Vector2(0.5f, 1f);
        btRt.anchoredPosition = Vector2.zero;
        btRt.sizeDelta = new Vector2(0f, 2.5f);

        _bottomGlow = CreateImg(botGo.transform, "BottomGlow", Color.clear);
        var bgRt = _bottomGlow.rectTransform;
        bgRt.anchorMin = new Vector2(0f, 1f);
        bgRt.anchorMax = new Vector2(1f, 1f);
        bgRt.pivot = new Vector2(0.5f, 0f);
        bgRt.anchoredPosition = Vector2.zero;
        bgRt.sizeDelta = new Vector2(0f, 10f);

        // 5) ป้ายชื่อสกิลอันติมุมขวา-กลาง (เปิดทางด้านซ้าย-กลางให้เห็นใบหน้าและอาวุธฮีโร่เต็มตา)
        _bannerGradSprite = CreateHorizontalFadeSprite();
        var bannerGo = new GameObject("SkillTitleBanner", typeof(RectTransform), typeof(CanvasGroup));
        bannerGo.transform.SetParent(rootGo.transform, false);
        _bannerRoot = (RectTransform)bannerGo.transform;
        _bannerRoot.anchorMin = new Vector2(1f, 0.5f);
        _bannerRoot.anchorMax = new Vector2(1f, 0.5f);
        _bannerRoot.pivot = new Vector2(1f, 0.5f);
        _bannerRoot.sizeDelta = new Vector2(680f, 148f);
        _bannerRoot.anchoredPosition = new Vector2(-64f, -44f);
        _bannerGroup = bannerGo.GetComponent<CanvasGroup>();
        _bannerGroup.blocksRaycasts = false;
        _bannerGroup.interactable = false;

        // ตราสัญลักษณ์เพชรหมุนเรืองแสงด้านหลังชื่อสกิล (Crest Emblem)
        _crestOuterImg = CreateImg(bannerGo.transform, "CrestOuter", Color.clear);
        _crestOuterRect = _crestOuterImg.rectTransform;
        _crestOuterRect.anchorMin = new Vector2(1f, 0.5f);
        _crestOuterRect.anchorMax = new Vector2(1f, 0.5f);
        _crestOuterRect.pivot = new Vector2(0.5f, 0.5f);
        _crestOuterRect.anchoredPosition = new Vector2(-110f, 4f);
        _crestOuterRect.sizeDelta = new Vector2(138f, 138f);
        _crestOuterRect.localRotation = Quaternion.Euler(0f, 0f, 45f);

        _crestInnerImg = CreateImg(bannerGo.transform, "CrestInner", Color.clear);
        _crestInnerRect = _crestInnerImg.rectTransform;
        _crestInnerRect.anchorMin = new Vector2(1f, 0.5f);
        _crestInnerRect.anchorMax = new Vector2(1f, 0.5f);
        _crestInnerRect.pivot = new Vector2(0.5f, 0.5f);
        _crestInnerRect.anchoredPosition = new Vector2(-110f, 4f);
        _crestInnerRect.sizeDelta = new Vector2(88f, 88f);
        _crestInnerRect.localRotation = Quaternion.Euler(0f, 0f, 45f);

        _bannerBackdrop = CreateImg(bannerGo.transform, "Backdrop", new Color(0.04f, 0.03f, 0.06f, 0.72f));
        _bannerBackdrop.sprite = _bannerGradSprite;
        StretchFull(_bannerBackdrop.rectTransform);

        // แสงปาดทแยงพาดผ่านป้ายชื่อสกิล (Diagonal Light Shimmer Sweep)
        _bannerSheenImg = CreateImg(bannerGo.transform, "BannerSheen", Color.clear);
        _bannerSheenRect = _bannerSheenImg.rectTransform;
        _bannerSheenRect.anchorMin = new Vector2(0f, 0.5f);
        _bannerSheenRect.anchorMax = new Vector2(0f, 0.5f);
        _bannerSheenRect.pivot = new Vector2(0.5f, 0.5f);
        _bannerSheenRect.sizeDelta = new Vector2(72f, 210f);
        _bannerSheenRect.localRotation = Quaternion.Euler(0f, 0f, -22f);

        _bannerTopRule = CreateImg(bannerGo.transform, "TopRule", Color.white);
        _bannerTopRule.sprite = _bannerGradSprite;
        var btr = _bannerTopRule.rectTransform;
        btr.anchorMin = new Vector2(0.08f, 1f);
        btr.anchorMax = new Vector2(1f, 1f);
        btr.pivot = new Vector2(1f, 1f);
        btr.anchoredPosition = Vector2.zero;
        btr.sizeDelta = new Vector2(0f, 2f);

        _bannerBottomRule = CreateImg(bannerGo.transform, "BottomRule", Color.white);
        _bannerBottomRule.sprite = _bannerGradSprite;
        var bbr = _bannerBottomRule.rectTransform;
        bbr.anchorMin = new Vector2(0.18f, 0f);
        bbr.anchorMax = new Vector2(1f, 0f);
        bbr.pivot = new Vector2(1f, 0f);
        bbr.anchoredPosition = Vector2.zero;
        bbr.sizeDelta = new Vector2(0f, 2f);

        _slashLineImg = CreateImg(bannerGo.transform, "SlashAccent", Color.white);
        _slashLineRect = _slashLineImg.rectTransform;
        _slashLineRect.anchorMin = new Vector2(1f, 0.5f);
        _slashLineRect.anchorMax = new Vector2(1f, 0.5f);
        _slashLineRect.pivot = new Vector2(1f, 0.5f);
        _slashLineRect.anchoredPosition = new Vector2(-24f, -14f);
        _slashLineRect.sizeDelta = new Vector2(460f, 3f);

        Font font = UITheme.GetFont();

        _eyebrowText = CreateText(bannerGo.transform, "Eyebrow", font, 18, FontStyle.Bold, TextAnchor.MiddleRight);
        var er = _eyebrowText.rectTransform;
        er.anchorMin = new Vector2(0f, 1f);
        er.anchorMax = new Vector2(1f, 1f);
        er.pivot = new Vector2(1f, 1f);
        er.anchoredPosition = new Vector2(-28f, -14f);
        er.sizeDelta = new Vector2(-36f, 28f);

        _titleText = CreateText(bannerGo.transform, "SkillTitle", font, 46, FontStyle.Bold, TextAnchor.MiddleRight);
        var tr = _titleText.rectTransform;
        tr.anchorMin = new Vector2(0f, 0.5f);
        tr.anchorMax = new Vector2(1f, 0.5f);
        tr.pivot = new Vector2(1f, 0.5f);
        tr.anchoredPosition = new Vector2(-24f, 10f);
        tr.sizeDelta = new Vector2(-32f, 64f);

        _subtitleText = CreateText(bannerGo.transform, "SkillSubtitle", font, 20, FontStyle.Italic, TextAnchor.MiddleRight);
        var sr = _subtitleText.rectTransform;
        sr.anchorMin = new Vector2(0f, 0f);
        sr.anchorMax = new Vector2(1f, 0f);
        sr.pivot = new Vector2(1f, 0f);
        sr.anchoredPosition = new Vector2(-28f, 16f);
        sr.sizeDelta = new Vector2(-36f, 30f);
    }

    private void BeginOverlay(
        bool empowered,
        bool isMage,
        MysticVisualTheme theme,
        string skillTitle,
        string subtitle)
    {
        ResolveThemePalette(empowered, isMage, theme, out _themeAccent, out _themeGlow, out _themeVignette);

        _active = true;
        _cancelling = false;
        _empowered = empowered;
        _elapsed = 0f;
        _cancelElapsed = 0f;
        _totalDuration = empowered ? (isMage ? 1.36f : 1.32f) : (isMage ? 1.02f : 0.98f);
        _barMaxHeight = empowered ? 106f : 64f;
        _flashAlpha = empowered ? 0.20f : 0.10f;
        _impactPulse = 0f;

        if (_eyebrowText != null)
        {
            _eyebrowText.text = empowered
                ? GameLocalization.T("✦ OVERDRIVE ULTIMATE ✦", "✦ ท่าไม้ตายขั้นสุด ✦")
                : GameLocalization.T("◆ ULTIMATE ART ◆", "◆ ท่าไม้ตาย ◆");
            _eyebrowText.color = _themeGlow;
        }
        if (_titleText != null)
        {
            _titleText.text = string.IsNullOrEmpty(skillTitle) ? "ULTIMATE" : skillTitle;
            _titleText.fontSize = empowered ? 46 : 34;
            _titleText.color = Color.white;
        }
        if (_subtitleText != null)
        {
            _subtitleText.text = subtitle ?? string.Empty;
            _subtitleText.color = new Color(_themeGlow.r, _themeGlow.g, _themeGlow.b, 0.92f);
        }

        if (_bannerRoot != null)
        {
            _bannerRoot.sizeDelta = empowered ? new Vector2(700f, 148f) : new Vector2(540f, 114f);
            _bannerRoot.anchoredPosition = empowered ? new Vector2(-56f, -46f) : new Vector2(-46f, -150f);
        }

        _topTrim.color = new Color(_themeAccent.r, _themeAccent.g, _themeAccent.b, 0.95f);
        _bottomTrim.color = new Color(_themeAccent.r, _themeAccent.g, _themeAccent.b, 0.95f);
        _topGlow.color = new Color(_themeAccent.r, _themeAccent.g, _themeAccent.b, empowered ? 0.24f : 0.14f);
        _bottomGlow.color = new Color(_themeAccent.r, _themeAccent.g, _themeAccent.b, empowered ? 0.24f : 0.14f);
        _bannerTopRule.color = new Color(_themeAccent.r, _themeAccent.g, _themeAccent.b, 0.88f);
        _bannerBottomRule.color = new Color(_themeAccent.r, _themeAccent.g, _themeAccent.b, 0.58f);
        _slashLineImg.color = _themeGlow;

        SetVisible(true);
        _rootGroup.alpha = 1f;
        ApplyFrame(0f);
    }

    private void PulseImpactFlash()
    {
        if (!_active || _cancelling) return;
        _flashAlpha = Mathf.Max(_flashAlpha, _empowered ? 0.28f : 0.17f);
        _impactPulse = 1f;
    }

    private void BeginCancel()
    {
        if (!_active) return;
        _cancelling = true;
        _cancelElapsed = 0f;
    }

    private void Update()
    {
        if (!_active) return;

        float dt = Mathf.Max(0.0001f, Time.unscaledDeltaTime);

        if (_cancelling)
        {
            _cancelElapsed += dt;
            float fade = 1f - Mathf.Clamp01(_cancelElapsed / 0.16f);
            _rootGroup.alpha = fade;
            if (fade <= 0.001f)
            {
                _active = false;
                _cancelling = false;
                SetVisible(false);
            }
            return;
        }

        _elapsed += dt;
        _flashAlpha = Mathf.MoveTowards(_flashAlpha, 0f, dt * 1.45f);
        _impactPulse = Mathf.MoveTowards(_impactPulse, 0f, dt * 3.8f);

        if (_elapsed >= _totalDuration)
        {
            _active = false;
            SetVisible(false);
            return;
        }

        ApplyFrame(_elapsed);
    }

    private void ApplyFrame(float t)
    {
        // แถบหนังโรง: สไลด์เข้าเร็ว (0.14 วิ) -> ค้างไว้ -> สไลด์ออกเนียนช่วง 0.28 วิสุดท้าย
        float inT = Mathf.Clamp01(t / 0.14f);
        float outStart = Mathf.Max(0.20f, _totalDuration - 0.28f);
        float outT = t > outStart ? 1f - Mathf.Clamp01((t - outStart) / 0.28f) : 1f;
        float barFactor = EaseOutCubic(inT) * SmoothStep01(outT);
        float barH = _barMaxHeight * barFactor;

        _topBar.sizeDelta = new Vector2(0f, barH);
        _bottomBar.sizeDelta = new Vector2(0f, barH);

        // ขอบจอ Vignette สีธีมออร่า + เส้นความเร็ว Radial Speed-Lines รอบขอบจอ
        float vigAlpha = (_empowered ? 0.44f : 0.24f) * barFactor;
        _vignetteImg.color = new Color(_themeVignette.r, _themeVignette.g, _themeVignette.b, vigAlpha);

        if (_speedLinesImg != null && _speedLinesRect != null)
        {
            float speedIn = EaseOutCubic(Mathf.Clamp01(t / 0.12f));
            float speedOut = t > outStart ? 1f - Mathf.Clamp01((t - outStart) / 0.26f) : 1f;
            float speedAlpha = (_empowered ? 0.34f : 0.14f) * speedIn * SmoothStep01(speedOut) + (_impactPulse * 0.18f);
            _speedLinesImg.color = new Color(_themeGlow.r, _themeGlow.g, _themeGlow.b, Mathf.Clamp01(speedAlpha));
            float slScale = 1.04f - (0.04f * speedIn) + (_impactPulse * 0.06f);
            _speedLinesRect.localScale = new Vector3(slScale, slScale, 1f);
            _speedLinesRect.localRotation = Quaternion.Euler(0f, 0f, t * (_empowered ? 16f : 9f));
        }

        // แฟลชจังหวะเปิด/จังหวะฟาด
        _flashImg.color = new Color(_themeGlow.r, _themeGlow.g, _themeGlow.b, _flashAlpha);

        // ป้ายชื่อสกิลอันติ: สไลด์เข้าอย่างคมชัด + สะท้อนแสงปาดทแยง + เด้ง Scale เบาๆ ตอนฟาดระเบิด
        float banIn = EaseOutCubic(Mathf.Clamp01((t - 0.04f) / 0.18f));
        float banOutStart = _empowered ? (_totalDuration * 0.66f) : (_totalDuration * 0.56f);
        float banOutDur = _empowered ? 0.26f : 0.22f;
        float banOut = t > banOutStart ? 1f - Mathf.Clamp01((t - banOutStart) / banOutDur) : 1f;
        float banAlpha = banIn * SmoothStep01(banOut);

        _bannerGroup.alpha = banAlpha;
        float baseX = _empowered ? -56f : -46f;
        float baseY = _empowered ? -46f : -150f;
        float slideOffsetX = (1f - banIn) * 155f - (1f - banOut) * 44f;
        _bannerRoot.anchoredPosition = new Vector2(baseX + slideOffsetX, baseY);
        float bannerScale = 1f + (_impactPulse * 0.065f);
        _bannerRoot.localScale = new Vector3(bannerScale, bannerScale, 1f);

        // ตราเพชรหมุนเรืองแสงด้านหลังชื่อสกิล
        if (_crestOuterImg != null && _crestInnerImg != null)
        {
            float crestA = (_empowered ? 0.22f : 0.10f) * banAlpha;
            _crestOuterImg.color = new Color(_themeAccent.r, _themeAccent.g, _themeAccent.b, crestA);
            _crestInnerImg.color = new Color(_themeGlow.r, _themeGlow.g, _themeGlow.b, crestA * 0.85f);
            _crestOuterRect.localRotation = Quaternion.Euler(0f, 0f, 45f + t * 28f);
            _crestInnerRect.localRotation = Quaternion.Euler(0f, 0f, 45f - t * 42f);
        }

        // แสงปาดทแยง (Sheen Sweep) วิ่งผ่านป้ายชื่อสกิลช่วง 0.14s -> 0.56s
        if (_bannerSheenImg != null && _bannerSheenRect != null)
        {
            float sheenT = Mathf.Clamp01((t - 0.14f) / 0.42f);
            float sheenBell = Mathf.Sin(sheenT * Mathf.PI);
            float width = _bannerRoot.sizeDelta.x;
            _bannerSheenRect.anchoredPosition = new Vector2(Mathf.Lerp(40f, width - 20f, sheenT), 0f);
            _bannerSheenImg.color = new Color(_themeGlow.r, _themeGlow.g, _themeGlow.b, (_empowered ? 0.34f : 0.18f) * sheenBell * banAlpha);
        }

        float slashWidth = (_empowered ? 520f : 360f) * EaseOutCubic(Mathf.Clamp01((t - 0.06f) / 0.22f));
        _slashLineRect.sizeDelta = new Vector2(slashWidth, _empowered ? 3f : 2f);
    }

    private void SetVisible(bool visible)
    {
        if (_canvas != null) _canvas.enabled = visible;
    }

    private static void ResolveThemePalette(
        bool empowered,
        bool isMage,
        MysticVisualTheme theme,
        out Color accent,
        out Color glow,
        out Color vignette)
    {
        if (theme == MysticVisualTheme.Light)
        {
            accent = new Color(1.00f, 0.84f, 0.26f, 1f);
            glow = new Color(1.00f, 0.96f, 0.72f, 1f);
            vignette = new Color(0.92f, 0.68f, 0.12f, 1f);
            return;
        }
        if (theme == MysticVisualTheme.Dark)
        {
            accent = new Color(0.72f, 0.32f, 1.00f, 1f);
            glow = new Color(0.88f, 0.66f, 1.00f, 1f);
            vignette = new Color(0.38f, 0.08f, 0.66f, 1f);
            return;
        }
        if (isMage)
        {
            accent = new Color(0.34f, 0.86f, 1.00f, 1f);
            glow = new Color(0.74f, 0.95f, 1.00f, 1f);
            vignette = new Color(0.18f, 0.42f, 0.88f, 1f);
            return;
        }

        accent = empowered ? new Color(1.00f, 0.72f, 0.18f, 1f) : new Color(0.98f, 0.36f, 0.18f, 1f);
        glow = empowered ? new Color(1.00f, 0.92f, 0.56f, 1f) : new Color(1.00f, 0.68f, 0.34f, 1f);
        vignette = empowered ? new Color(0.85f, 0.42f, 0.08f, 1f) : new Color(0.68f, 0.14f, 0.08f, 1f);
    }

    private static float EaseOutCubic(float x)
    {
        float inv = 1f - Mathf.Clamp01(x);
        return 1f - inv * inv * inv;
    }

    private static float SmoothStep01(float x)
    {
        float c = Mathf.Clamp01(x);
        return c * c * (3f - 2f * c);
    }

    private static void StretchFull(RectTransform rt)
    {
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = Vector2.zero;
        rt.offsetMax = Vector2.zero;
    }

    private static Image CreateImg(Transform parent, string name, Color color)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(Image));
        go.transform.SetParent(parent, false);
        var img = go.GetComponent<Image>();
        img.color = color;
        img.raycastTarget = false;
        return img;
    }

    private static Text CreateText(Transform parent, string name, Font font, int fontSize, FontStyle style, TextAnchor align)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(Text));
        go.transform.SetParent(parent, false);
        var txt = go.GetComponent<Text>();
        txt.font = font;
        txt.fontSize = fontSize;
        txt.fontStyle = style;
        txt.alignment = align;
        txt.horizontalOverflow = HorizontalWrapMode.Overflow;
        txt.verticalOverflow = VerticalWrapMode.Overflow;
        txt.raycastTarget = false;

        var outline = go.AddComponent<Outline>();
        outline.effectColor = new Color(0f, 0f, 0f, 0.85f);
        outline.effectDistance = new Vector2(1.8f, -1.8f);

        var shadow = go.AddComponent<Shadow>();
        shadow.effectColor = new Color(0f, 0f, 0f, 0.65f);
        shadow.effectDistance = new Vector2(3f, -3f);
        return txt;
    }

    private static Sprite CreateRadialVignetteSprite()
    {
        const int size = 128;
        var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
        {
            wrapMode = TextureWrapMode.Clamp,
            filterMode = FilterMode.Bilinear
        };
        var pixels = new Color32[size * size];
        float half = (size - 1) * 0.5f;
        for (int y = 0; y < size; y++)
        {
            float ny = (y - half) / half;
            for (int x = 0; x < size; x++)
            {
                float nx = (x - half) / half;
                // วงรีนุ่มๆ โปร่งใสตรงกลาง เข้มเฉพาะขอบจอ
                float d = Mathf.Sqrt(nx * nx * 0.85f + ny * ny * 1.15f);
                float a = Mathf.Clamp01((d - 0.55f) / 0.65f);
                a = a * a;
                pixels[y * size + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(a * 255f));
            }
        }
        tex.SetPixels32(pixels);
        tex.Apply(false, true);
        return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f));
    }

    private static Sprite CreateRadialSpeedLinesSprite()
    {
        const int size = 256;
        var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
        {
            wrapMode = TextureWrapMode.Clamp,
            filterMode = FilterMode.Bilinear
        };
        var pixels = new Color32[size * size];
        float half = (size - 1) * 0.5f;
        for (int y = 0; y < size; y++)
        {
            float ny = (y - half) / half;
            for (int x = 0; x < size; x++)
            {
                float nx = (x - half) / half;
                float r = Mathf.Sqrt(nx * nx + ny * ny);
                float radialMask = Mathf.Clamp01((r - 0.58f) / 0.42f);
                if (radialMask <= 0.001f)
                {
                    pixels[y * size + x] = new Color32(255, 255, 255, 0);
                    continue;
                }
                float ang = Mathf.Atan2(ny, nx);
                // รวมคลื่นมุมความถี่สูงหลายชั้นให้ได้เส้นความเร็วอนิเมะคมชัดแต่ไม่สม่ำเสมอเป็นลายพัดลม
                float wave1 = Mathf.Sin(ang * 36f) * 0.5f + 0.5f;
                float wave2 = Mathf.Sin(ang * 58f + 1.3f) * 0.5f + 0.5f;
                float wave3 = Mathf.Sin(ang * 23f - 0.7f) * 0.5f + 0.5f;
                float streak = Mathf.Pow(wave1 * wave2, 3.2f) * (0.45f + 0.55f * wave3);
                float a = Mathf.Clamp01(streak * radialMask * radialMask * 1.65f);
                pixels[y * size + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(a * 255f));
            }
        }
        tex.SetPixels32(pixels);
        tex.Apply(false, true);
        return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f));
    }

    private static Sprite CreateHorizontalFadeSprite()
    {
        const int w = 64;
        var tex = new Texture2D(w, 2, TextureFormat.RGBA32, false)
        {
            wrapMode = TextureWrapMode.Clamp,
            filterMode = FilterMode.Bilinear
        };
        var pixels = new Color32[w * 2];
        for (int x = 0; x < w; x++)
        {
            float u = x / (float)(w - 1);
            // ซ้ายจางเป็น 0 -> ขวาเข้ม 100%
            float a = Mathf.SmoothStep(0f, 1f, u);
            byte ab = (byte)Mathf.RoundToInt(a * 255f);
            pixels[x] = new Color32(255, 255, 255, ab);
            pixels[w + x] = new Color32(255, 255, 255, ab);
        }
        tex.SetPixels32(pixels);
        tex.Apply(false, true);
        return Sprite.Create(tex, new Rect(0, 0, w, 2), new Vector2(0.5f, 0.5f));
    }
}
