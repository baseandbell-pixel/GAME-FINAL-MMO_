using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// หน้าจอโหลดและเปลี่ยนฉากเต็มจอสไตล์ Dark-Fantasy Grimoire (Scene Transition &amp; Network Loading Overlay):
///   - ใช้พื้นหลังเรเดียนท์บรอนซ์เข้ม + ลายหนัง + วงแหวนเข็มทิศเวทหมุนนุ่มนวล + หลอดความคืบหน้า + คำแนะนำเกม 2 ภาษา EN/TH
///   - คงอยู่ข้ามฉาก (DontDestroyOnLoad) ซ่อนอัตโนมัติหลังฉากใหม่โหลดเสร็จ พร้อมตัวกันค้าง (Failsafe Timeout)
///   - Zero OnGUI(), ใช้ Time.unscaledDeltaTime ทั้งหมด
/// </summary>
[DisallowMultipleComponent]
public sealed class GrimoireLoadingScreenUI : MonoBehaviour
{
    public static GrimoireLoadingScreenUI Instance { get; private set; }
    public static bool IsVisible => Instance != null && Instance._active;

    private static readonly Color GoldBright = new Color(0.98f, 0.85f, 0.46f, 1f);
    private static readonly Color GoldAntique = new Color(0.78f, 0.64f, 0.36f, 1f);
    private static readonly Color IvoryText = new Color(0.96f, 0.94f, 0.89f, 1f);
    private static readonly Color MutedGold = new Color(0.78f, 0.72f, 0.58f, 0.92f);

    private static readonly string[] TipsEn =
    {
        "Tip: Press [1] to draw or sheathe your weapon before engaging in combat.",
        "Tip: Press [F] right before an enemy strike lands to trigger a Perfect Parry!",
        "Tip: Catching fire? Dodge Roll [Shift] twice quickly to extinguish Burn!",
        "Tip: Fill your Passive Gauge (Valor / Resonance) to 100 to Empower [Q] or [X].",
        "Tip: Visit the Blacksmith in Safe Zone — Safe Forge never breaks your gear!",
        "Tip: Press [P] to manage your Co-op Party, [V] to toggle PvP, and [T] for Quick Pings."
    };

    private static readonly string[] TipsTh =
    {
        "เคล็ดลับ: กด [1] เพื่อชักหรือเก็บอาวุธประจำตัวก่อนเริ่มโจมตีศัตรู",
        "เคล็ดลับ: กด [F] ให้ตรงจังหวะก่อนศัตรูฟาดโดน เพื่อทำ Perfect Parry สวนกลับ!",
        "เคล็ดลับ: หากติดไฟไหม้ (Burn) ให้กลิ้ง [Shift] ติดต่อกัน 2 ครั้งเพื่อดับไฟทันที!",
        "เคล็ดลับ: สะสมเกจพาสซีฟ (Valor / Resonance) ให้เต็ม 100 เพื่อเสริมพลังสกิล [Q] หรือ [X]",
        "เคล็ดลับ: แวะหาช่างตีเหล็กในเขตปลอดภัย — ตีบวกพลาดไม่แตกและสะสมแต้ม Pity เพิ่มโอกาสติด!",
        "เคล็ดลับ: กด [P] จัดการปาร์ตี้, กด [V] เปิด/ปิดโหมด PvP และกด [T] ส่งสัญญาณด่วนให้เพื่อน"
    };

    private GameObject _root;
    private CanvasGroup _group;
    private RectTransform _wheelRect;
    private RectTransform _compassRect;
    private Text _titleText;
    private Text _subtitleText;
    private Text _tipText;
    private Image _progressFill;

    private bool _active;
    private bool _fadingOut;
    private bool _autoHideOnSceneLoad;
    private float _shownAt;
    private float _hideAfterTime;
    private float _failsafeHideAt;
    private float _displayedProgress;
    private float _targetProgress;
    private int _tipIndex;
    private float _nextTipRotateAt;
    private Font _font;

    private readonly List<Texture2D> _genTextures = new List<Texture2D>();
    private readonly List<Sprite> _genSprites = new List<Sprite>();

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        Instance = null;
    }

    public static GrimoireLoadingScreenUI EnsureExists()
    {
        if (Instance != null) return Instance;
        var existing = FindAnyObjectByType<GrimoireLoadingScreenUI>();
        if (existing != null)
        {
            Instance = existing;
            return existing;
        }
        var go = new GameObject("[GrimoireLoadingScreenUI]");
        DontDestroyOnLoad(go);
        return go.AddComponent<GrimoireLoadingScreenUI>();
    }

    public static void Show(string title, string subtitle = "", bool autoHideOnSceneLoad = true, float maxTimeoutSec = 14f)
    {
        EnsureExists().ShowInternal(title, subtitle, autoHideOnSceneLoad, maxTimeoutSec);
    }

    public static void UpdateStatus(string subtitle, float progress = -1f)
    {
        if (Instance == null) return;
        if (Instance._subtitleText != null && !string.IsNullOrEmpty(subtitle))
            Instance._subtitleText.text = subtitle;
        if (progress >= 0f)
            Instance._targetProgress = Mathf.Clamp01(progress);
    }

    public static void Hide(float minDisplaySec = 0.35f)
    {
        if (Instance != null)
            Instance.BeginHide(minDisplaySec);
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
        SceneManager.sceneLoaded += OnSceneLoaded;
        BuildUi();
    }

    private void OnDestroy()
    {
        SceneManager.sceneLoaded -= OnSceneLoaded;
        for (int i = 0; i < _genSprites.Count; i++)
            if (_genSprites[i] != null) Destroy(_genSprites[i]);
        _genSprites.Clear();
        for (int i = 0; i < _genTextures.Count; i++)
            if (_genTextures[i] != null) Destroy(_genTextures[i]);
        _genTextures.Clear();
        if (Instance == this) Instance = null;
    }

    private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        if (_active && _autoHideOnSceneLoad)
        {
            _targetProgress = 1f;
            BeginHide(0.45f);
        }
    }

    private void ShowInternal(string title, string subtitle, bool autoHideOnSceneLoad, float maxTimeoutSec)
    {
        if (_root == null) BuildUi();

        _active = true;
        _fadingOut = false;
        _autoHideOnSceneLoad = autoHideOnSceneLoad;
        _shownAt = Time.unscaledTime;
        _hideAfterTime = 0f;
        _failsafeHideAt = Time.unscaledTime + Mathf.Max(3f, maxTimeoutSec);
        _displayedProgress = 0.12f;
        _targetProgress = 0.78f;

        _tipIndex = UnityEngine.Random.Range(0, TipsEn.Length);
        _nextTipRotateAt = Time.unscaledTime + 4.5f;

        if (_titleText != null)
            _titleText.text = string.IsNullOrEmpty(title)
                ? GameLocalization.T("ENTERING THE REALM", "กำลังเข้าสู่โลกแห่งการผจญภัย")
                : title;

        if (_subtitleText != null)
            _subtitleText.text = string.IsNullOrEmpty(subtitle)
                ? GameLocalization.T("Preparing heroes & world state...", "กำลังเตรียมตัวละครและข้อมูลโลก...")
                : subtitle;

        RefreshTipText();
        ApplyProgressBar(_displayedProgress);

        _root.SetActive(true);
        if (_group != null)
        {
            _group.alpha = 1f;
            _group.blocksRaycasts = true;
        }
    }

    private void BeginHide(float minDisplaySec)
    {
        if (!_active) return;
        _targetProgress = 1f;
        _fadingOut = true;
        _hideAfterTime = Mathf.Max(Time.unscaledTime + 0.12f, _shownAt + minDisplaySec);
    }

    private void Update()
    {
        if (!_active || _root == null) return;

        float dt = Time.unscaledDeltaTime;
        float now = Time.unscaledTime;

        if (_wheelRect != null) _wheelRect.Rotate(0f, 0f, -18f * dt);
        if (_compassRect != null) _compassRect.Rotate(0f, 0f, 26f * dt);

        if (now >= _nextTipRotateAt)
        {
            _tipIndex = (_tipIndex + 1) % TipsEn.Length;
            _nextTipRotateAt = now + 4.5f;
            RefreshTipText();
        }

        // ค่อยๆ ไหลหลอดความคืบหน้าอย่างนุ่มนวล
        float speed = _fadingOut ? 2.8f : 0.35f;
        _displayedProgress = Mathf.MoveTowards(_displayedProgress, _targetProgress, dt * speed);
        ApplyProgressBar(_displayedProgress);

        if (!_fadingOut && now >= _failsafeHideAt)
        {
            BeginHide(0f);
        }

        if (_fadingOut && now >= _hideAfterTime)
        {
            if (_group != null)
            {
                _group.alpha = Mathf.MoveTowards(_group.alpha, 0f, dt * 3.2f);
                if (_group.alpha <= 0.01f)
                {
                    _group.alpha = 0f;
                    _group.blocksRaycasts = false;
                    _root.SetActive(false);
                    _active = false;
                    _fadingOut = false;
                }
            }
            else
            {
                _root.SetActive(false);
                _active = false;
                _fadingOut = false;
            }
        }
    }

    private void RefreshTipText()
    {
        if (_tipText == null) return;
        _tipText.text = GameLocalization.IsThai
            ? TipsTh[_tipIndex % TipsTh.Length]
            : TipsEn[_tipIndex % TipsEn.Length];
    }

    private void ApplyProgressBar(float frac)
    {
        if (_progressFill != null)
            _progressFill.rectTransform.anchorMax = new Vector2(Mathf.Clamp(frac, 0.04f, 1f), 1f);
    }

    private void BuildUi()
    {
        var canvasGo = new GameObject("GrimoireLoadingCanvas");
        canvasGo.transform.SetParent(transform, false);
        UITheme.ConfigureCanvas(canvasGo, UISortOrder.LoadingScreen, addRaycaster: true);

        _root = new GameObject("LoadingRoot", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(CanvasGroup));
        _root.transform.SetParent(canvasGo.transform, false);
        var rrt = (RectTransform)_root.transform;
        rrt.anchorMin = Vector2.zero;
        rrt.anchorMax = Vector2.one;
        rrt.offsetMin = Vector2.zero;
        rrt.offsetMax = Vector2.zero;

        var bgImg = _root.GetComponent<Image>();
        bgImg.sprite = CreateBackdropSprite();
        bgImg.color = Color.white;
        bgImg.raycastTarget = true;

        _group = _root.GetComponent<CanvasGroup>();
        _group.alpha = 0f;
        _group.blocksRaycasts = false;

        Sprite leather = GrimoireTheme.GetBgLeatherTileSprite();
        if (leather != null)
        {
            var grain = MakeImage(rrt, "LeatherGrain", new Color(0.55f, 0.44f, 0.34f, 0.16f));
            grain.sprite = leather;
            grain.type = Image.Type.Tiled;
            grain.raycastTarget = false;
            Stretch(grain.rectTransform, 0f);
        }

        // วงแหวนเข็มทิศเวทหมุนตรงกลางจอ
        Sprite wheelSp = GrimoireTheme.GetRadialWheelSprite();
        if (wheelSp != null)
        {
            var wheel = MakeImage(rrt, "LoadingRadialWheel", new Color(0.96f, 0.80f, 0.46f, 0.24f));
            wheel.sprite = wheelSp;
            wheel.preserveAspect = true;
            wheel.raycastTarget = false;
            _wheelRect = wheel.rectTransform;
            _wheelRect.anchorMin = _wheelRect.anchorMax = _wheelRect.pivot = new Vector2(0.5f, 0.5f);
            _wheelRect.anchoredPosition = new Vector2(0f, 44f);
            _wheelRect.sizeDelta = new Vector2(280f, 280f);
        }

        Sprite compSp = GrimoireTheme.GetCompassRoseSprite();
        if (compSp != null)
        {
            var comp = MakeImage(rrt, "LoadingCompass", new Color(1.0f, 0.88f, 0.56f, 0.42f));
            comp.sprite = compSp;
            comp.preserveAspect = true;
            comp.raycastTarget = false;
            _compassRect = comp.rectTransform;
            _compassRect.anchorMin = _compassRect.anchorMax = _compassRect.pivot = new Vector2(0.5f, 0.5f);
            _compassRect.anchoredPosition = new Vector2(0f, 44f);
            _compassRect.sizeDelta = new Vector2(156f, 156f);
        }

        _titleText = MakeText(rrt, "LoadingTitle", "ENTERING THE REALM", 30, FontStyle.Bold, TextAnchor.MiddleCenter, GoldBright);
        var trt = _titleText.rectTransform;
        trt.anchorMin = trt.anchorMax = trt.pivot = new Vector2(0.5f, 0.5f);
        trt.anchoredPosition = new Vector2(0f, -126f);
        trt.sizeDelta = new Vector2(760f, 44f);
        UITheme.AddOutline(_titleText.gameObject);

        _subtitleText = MakeText(rrt, "LoadingSubtitle", "", 15, FontStyle.Italic, TextAnchor.MiddleCenter, IvoryText);
        var srt = _subtitleText.rectTransform;
        srt.anchorMin = srt.anchorMax = srt.pivot = new Vector2(0.5f, 0.5f);
        srt.anchoredPosition = new Vector2(0f, -166f);
        srt.sizeDelta = new Vector2(760f, 28f);

        // หลอดความคืบหน้า Grimoire_CastBarFrame
        var barBox = new GameObject("ProgressBox", typeof(RectTransform));
        barBox.transform.SetParent(rrt, false);
        var bRt = (RectTransform)barBox.transform;
        bRt.anchorMin = bRt.anchorMax = bRt.pivot = new Vector2(0.5f, 0.5f);
        bRt.anchoredPosition = new Vector2(0f, -214f);
        bRt.sizeDelta = new Vector2(620f, 22f);

        var track = MakeImage(bRt, "Track", new Color(0.12f, 0.095f, 0.072f, 0.92f));
        track.raycastTarget = false;
        track.rectTransform.anchorMin = Vector2.zero;
        track.rectTransform.anchorMax = Vector2.one;
        track.rectTransform.offsetMin = new Vector2(10f, 5f);
        track.rectTransform.offsetMax = new Vector2(-10f, -5f);

        _progressFill = MakeImage(track.transform, "Fill", GoldBright);
        _progressFill.sprite = UITheme.GetFillSprite();
        _progressFill.raycastTarget = false;
        _progressFill.rectTransform.anchorMin = Vector2.zero;
        _progressFill.rectTransform.anchorMax = new Vector2(0.12f, 1f);
        _progressFill.rectTransform.offsetMin = Vector2.zero;
        _progressFill.rectTransform.offsetMax = Vector2.zero;

        Sprite castFrame = GrimoireTheme.GetCastBarFrameSprite();
        if (castFrame != null)
        {
            var frame = MakeImage(bRt, "Frame", new Color(0.98f, 0.90f, 0.74f, 0.96f));
            GrimoireTheme.ApplySliced(frame, castFrame, new Color(0.98f, 0.90f, 0.74f, 0.96f));
            frame.raycastTarget = false;
            Stretch(frame.rectTransform, 0f);
        }

        // เส้นคั่น + คำแนะนำเกมด้านล่าง
        Sprite divSp = GrimoireTheme.GetDividerGoldSprite();
        if (divSp != null)
        {
            var div = MakeImage(rrt, "TipDivider", new Color(0.95f, 0.84f, 0.58f, 0.72f));
            div.sprite = divSp;
            div.preserveAspect = true;
            div.raycastTarget = false;
            var drt = div.rectTransform;
            drt.anchorMin = drt.anchorMax = drt.pivot = new Vector2(0.5f, 0f);
            drt.anchoredPosition = new Vector2(0f, 92f);
            drt.sizeDelta = new Vector2(420f, 20f);
        }

        _tipText = MakeText(rrt, "GameplayTip", "", 15, FontStyle.Normal, TextAnchor.MiddleCenter, MutedGold);
        _tipText.horizontalOverflow = HorizontalWrapMode.Wrap;
        var tipRt = _tipText.rectTransform;
        tipRt.anchorMin = tipRt.anchorMax = tipRt.pivot = new Vector2(0.5f, 0f);
        tipRt.anchoredPosition = new Vector2(0f, 44f);
        tipRt.sizeDelta = new Vector2(1020f, 46f);
        UITheme.AddOutline(_tipText.gameObject);

        _root.SetActive(false);
    }

    private Sprite CreateBackdropSprite()
    {
        const int sz = 128;
        var tex = new Texture2D(sz, sz, TextureFormat.RGBA32, false)
        {
            filterMode = FilterMode.Bilinear,
            wrapMode = TextureWrapMode.Clamp
        };
        var px = new Color[sz * sz];
        Color centerCol = new Color(0.22f, 0.165f, 0.10f, 1f);
        Color midCol = new Color(0.10f, 0.078f, 0.052f, 1f);
        Color edgeCol = new Color(0.028f, 0.022f, 0.018f, 1f);

        for (int y = 0; y < sz; y++)
        {
            float dy = (y / (float)(sz - 1) - 0.52f) * 1.7f;
            for (int x = 0; x < sz; x++)
            {
                float dx = (x / (float)(sz - 1) - 0.5f) * 2.0f;
                float r = Mathf.Clamp01(Mathf.Sqrt(dx * dx + dy * dy));
                px[y * sz + x] = r < 0.45f
                    ? Color.Lerp(centerCol, midCol, r / 0.45f)
                    : Color.Lerp(midCol, edgeCol, (r - 0.45f) / 0.55f);
            }
        }
        tex.SetPixels(px);
        tex.Apply();
        var sp = Sprite.Create(tex, new Rect(0, 0, sz, sz), new Vector2(0.5f, 0.5f));
        _genTextures.Add(tex);
        _genSprites.Add(sp);
        return sp;
    }

    private static Image MakeImage(Transform parent, string name, Color color)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        go.transform.SetParent(parent, false);
        var img = go.GetComponent<Image>();
        img.color = color;
        return img;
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
