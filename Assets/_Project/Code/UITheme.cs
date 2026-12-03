using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// ลำดับชั้น SortingOrder มาตรฐานกลางของ Canvas ทั้งโปรเจกต์ TMRKKxOG:
/// HUD &lt; Prompt &lt; Party &lt; Modal &lt; Hotbar (รับ Drag-Drop บนกระเป๋า) &lt; NPC Modal &lt; Tooltip &lt; System Menu &lt; Toast &lt; Overlay
/// </summary>
public static class UISortOrder
{
    public const int WorldHealthBar = 12;
    public const int CombatHud = 30;
    public const int PlayerStatusHud = 35;
    public const int BossHud = 36;
    public const int Minimap = 45;
    public const int InteractionPrompt = 48;
    public const int PartyHud = 49;
    public const int InventoryModal = 55;
    // ตั้งสูงกว่า InventoryModal 1 ชั้นเพื่อให้ลากไอเทมจากกระเป๋ามาวางบน Hotbar ได้โดยไม่โดนบัง
    public const int HotbarOverlay = 56;
    public const int NpcModal = 60;
    public const int WaystoneModal = 62;
    public const int ControlsGuideModal = 65;
    public const int Tooltip = 75;
    public const int SystemMenu = 85;
    public const int Toast = 95;
    public const int PerformanceSettings = 120;
    public const int GmModal = 130;
    public const int ConfirmModal = 140;
    public const int LoadingScreen = 200;
}

/// <summary>
/// ธีมสีและสไปรต์มาตรฐานสำหรับ UI สไตล์ Action-MMORPG (Where Winds Meet Aesthetic):
///   - โทนสีหลัก: Dark Obsidian + Brushed Gold + Jade Accent
///   - สร้าง 9-Sliced Procedural Sprites คุณภาพสูง (Bevel / Double Gold Frame / Satin Fill / Tapered Divider) โดยไม่ต้องพึ่งไฟล์ภายนอก
///   - รองรับฟอนต์ภาษาไทย + ละตินคมชัดทั้งใน Unity Editor และ Standalone .exe (OS Font Fallback → LegacyRuntime)
///   - ปลอดภัยต่อ Domain Reload Disabled ด้วย SubsystemRegistration ResetStatics
/// </summary>
public static class UITheme
{
    // ชุดสีหลักของระบบ UI (Dark Obsidian + Brushed Gold + Jade Accent)
    public static readonly Color ObsidianDeep = new Color(0.042f, 0.048f, 0.070f, 0.97f);
    public static readonly Color ObsidianPanel = new Color(0.068f, 0.078f, 0.110f, 0.98f);
    public static readonly Color ObsidianHeader = new Color(0.085f, 0.098f, 0.140f, 1.00f);
    public static readonly Color ObsidianSlot = new Color(0.095f, 0.108f, 0.148f, 1.00f);
    public static readonly Color ObsidianSlotEmpty = new Color(0.078f, 0.090f, 0.125f, 0.95f);

    public static readonly Color BrushedGold = new Color(0.76f, 0.61f, 0.28f, 1.00f);
    public static readonly Color BrushedGoldDark = new Color(0.45f, 0.36f, 0.17f, 0.96f);
    public static readonly Color BrushedGoldBright = new Color(0.99f, 0.86f, 0.44f, 1.00f);

    public static readonly Color JadeAccent = new Color(0.18f, 0.84f, 0.64f, 1.00f);
    public static readonly Color JadeButton = new Color(0.12f, 0.44f, 0.34f, 1.00f);

    public static readonly Color TextPrimary = new Color(0.95f, 0.96f, 0.98f, 1.00f);
    public static readonly Color TextSecondary = new Color(0.74f, 0.79f, 0.87f, 1.00f);
    public static readonly Color TextMuted = new Color(0.52f, 0.57f, 0.65f, 1.00f);
    public static readonly Color DropShadowColor = new Color(0f, 0f, 0f, 0.65f);

    // สีเสริมเชิงความหมาย (Semantic Accents & Interactive States)
    public static readonly Color CrimsonDanger = new Color(0.86f, 0.22f, 0.20f, 1.00f);
    public static readonly Color CrimsonBar = new Color(0.78f, 0.16f, 0.18f, 1.00f);
    public static readonly Color StaminaCyan = new Color(0.18f, 0.78f, 0.98f, 1.00f);
    public static readonly Color ExpAmber = new Color(0.92f, 0.72f, 0.22f, 1.00f);
    public static readonly Color ModalScrim = new Color(0.015f, 0.020f, 0.032f, 0.72f);
    public static readonly Color DividerGold = new Color(0.76f, 0.61f, 0.28f, 0.55f);

    public static readonly Vector2 ReferenceResolution = new Vector2(1920f, 1080f);

    private static readonly string[] PreferredOsFonts =
    {
        "Segoe UI",
        "Leelawadee UI",
        "Tahoma",
        "Noto Sans Thai",
        "Sarabun",
        "Arial"
    };

    private static Sprite _slicedFrameSprite;
    private static Sprite _doubleGoldBorderSprite;
    private static Sprite _slicedFillSprite;
    private static Sprite _dividerSprite;
    private static Sprite _headerGradientSprite;
    private static Font _uiFont;
    private static readonly List<CanvasScaler> _hudScalers = new List<CanvasScaler>();
    private static bool _hudScaleHooked;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        _slicedFrameSprite = null;
        _doubleGoldBorderSprite = null;
        _slicedFillSprite = null;
        _dividerSprite = null;
        _headerGradientSprite = null;
        _uiFont = null;
        _hudScalers.Clear();
        _hudScaleHooked = false;
    }

    /// <summary>
    /// คืนค่าฟอนต์หลักสำหรับ UI ที่คมชัดและรองรับภาษาไทย + ละติน + ตัวเลขในทั้ง Editor และ Standalone .exe
    /// </summary>
    public static Font GetFont()
    {
        if (_uiFont != null) return _uiFont;

        try
        {
            string[] installed = Font.GetOSInstalledFontNames();
            if (installed != null && installed.Length > 0)
            {
                var installedSet = new HashSet<string>(installed, StringComparer.OrdinalIgnoreCase);
                var matched = new List<string>(PreferredOsFonts.Length);
                for (int i = 0; i < PreferredOsFonts.Length; i++)
                {
                    if (installedSet.Contains(PreferredOsFonts[i]))
                        matched.Add(PreferredOsFonts[i]);
                }

                if (matched.Count > 0)
                {
                    _uiFont = Font.CreateDynamicFontFromOSFont(matched.ToArray(), 16);
                    if (_uiFont != null)
                        return _uiFont;
                }
            }
        }
        catch (Exception)
        {
            // หากแพลตฟอร์มไม่รองรับ OS Font ให้สลับไปใช้ LegacyRuntime.ttf อย่างปลอดภัย
        }

        _uiFont = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        return _uiFont;
    }

    /// <summary>
    /// ตั้งค่า Canvas + CanvasScaler มาตรฐานของโปรเจกต์ (1920x1080, match=0.5) ให้สเกลสวยทุกอัตราส่วนจอ
    /// </summary>
    public static Canvas ConfigureCanvas(GameObject canvasGo, int sortingOrder, bool addRaycaster = true)
    {
        if (canvasGo == null) return null;
        canvasGo.layer = 5; // UI

        var canvas = canvasGo.GetComponent<Canvas>();
        if (canvas == null) canvas = canvasGo.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = sortingOrder;

        var scaler = canvasGo.GetComponent<CanvasScaler>();
        if (scaler == null) scaler = canvasGo.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.matchWidthOrHeight = 0.5f;

        if (sortingOrder < UISortOrder.InventoryModal)
        {
            GameUserSettings.EnsureLoaded();
            scaler.referenceResolution = ReferenceResolution / Mathf.Clamp(GameUserSettings.HudScale, GameUserSettings.MinHudScale, GameUserSettings.MaxHudScale);
            RegisterHudScaler(scaler);
        }
        else
        {
            scaler.referenceResolution = ReferenceResolution;
        }

        if (addRaycaster && canvasGo.GetComponent<GraphicRaycaster>() == null)
            canvasGo.AddComponent<GraphicRaycaster>();

        return canvas;
    }

    public static void RegisterHudScaler(CanvasScaler scaler)
    {
        if (scaler == null) return;
        GameUserSettings.EnsureLoaded();
        float scale = Mathf.Clamp(GameUserSettings.HudScale, GameUserSettings.MinHudScale, GameUserSettings.MaxHudScale);
        scaler.referenceResolution = ReferenceResolution / scale;

        if (!_hudScaleHooked)
        {
            _hudScaleHooked = true;
            GameUserSettings.SettingsChanged += RefreshRegisteredHudScalers;
        }
        for (int i = _hudScalers.Count - 1; i >= 0; i--)
        {
            if (_hudScalers[i] == null) _hudScalers.RemoveAt(i);
            else if (_hudScalers[i] == scaler) return;
        }
        _hudScalers.Add(scaler);
    }

    private static void RefreshRegisteredHudScalers()
    {
        float scale = Mathf.Clamp(GameUserSettings.HudScale, GameUserSettings.MinHudScale, GameUserSettings.MaxHudScale);
        Vector2 targetRes = ReferenceResolution / scale;
        for (int i = _hudScalers.Count - 1; i >= 0; i--)
        {
            if (_hudScalers[i] == null)
            {
                _hudScalers.RemoveAt(i);
                continue;
            }
            _hudScalers[i].referenceResolution = targetRes;
        }
    }

    /// <summary>
    /// สร้างและแคชสไปรต์กรอบ 9-Sliced ขอบตัดเฉียงเล็กน้อยแบบโลหะขัดเงา พร้อมไฮไลต์ขอบบนและมิติเงาด้านล่าง
    /// </summary>
    public static Sprite GetSlicedPanelSprite()
    {
        if (_slicedFrameSprite != null) return _slicedFrameSprite;

        const int size = 64;
        const float cornerCut = 4.5f;
        var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
        {
            name = "UITheme_SlicedPanel64",
            filterMode = FilterMode.Bilinear,
            wrapMode = TextureWrapMode.Clamp
        };

        for (int y = 0; y < size; y++)
        {
            float vNorm = y / (float)(size - 1);
            // ไล่ระดับความสว่างด้านบนเล็กน้อยแบบแผ่นโลหะขัดเงา
            float verticalShade = Mathf.Lerp(0.86f, 1.00f, vNorm);
            bool topBevel = y == size - 2 || y == size - 3;
            bool bottomRim = y == 1;

            for (int x = 0; x < size; x++)
            {
                int dx = Mathf.Min(x, size - 1 - x);
                int dy = Mathf.Min(y, size - 1 - y);
                float chamferDist = dx + dy;

                float alpha;
                if (chamferDist < cornerCut - 0.75f)
                    alpha = 0f;
                else if (chamferDist < cornerCut + 0.75f)
                    alpha = Mathf.InverseLerp(cornerCut - 0.75f, cornerCut + 0.75f, chamferDist);
                else
                    alpha = 1f;

                if (alpha <= 0.001f)
                {
                    tex.SetPixel(x, y, Color.clear);
                    continue;
                }

                float lum = verticalShade;
                if (topBevel && dx >= 3) lum = Mathf.Min(1.0f, lum + 0.08f);
                else if (bottomRim && dx >= 3) lum *= 0.88f;

                tex.SetPixel(x, y, new Color(lum, lum, lum, alpha));
            }
        }

        tex.Apply(false, true);
        _slicedFrameSprite = Sprite.Create(
            tex,
            new Rect(0, 0, size, size),
            new Vector2(0.5f, 0.5f),
            100f,
            0,
            SpriteMeshType.FullRect,
            new Vector4(12, 12, 12, 12));
        return _slicedFrameSprite;
    }

    /// <summary>
    /// สไปรต์กรอบเส้นคู่สไตล์ Brushed Gold (พื้นกลางโปร่งใส มีมุมประดับทอง 4 มุม) สำหรับวางทับขอบหน้าต่างหลัก
    /// </summary>
    public static Sprite GetDoubleGoldBorderSprite()
    {
        if (_doubleGoldBorderSprite != null) return _doubleGoldBorderSprite;

        const int size = 64;
        var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
        {
            name = "UITheme_DoubleGoldBorder64",
            filterMode = FilterMode.Bilinear,
            wrapMode = TextureWrapMode.Clamp
        };

        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                int dx = Mathf.Min(x, size - 1 - x);
                int dy = Mathf.Min(y, size - 1 - y);
                int edge = Mathf.Min(dx, dy);
                int cornerSum = dx + dy;

                if (cornerSum < 3)
                {
                    tex.SetPixel(x, y, Color.clear);
                    continue;
                }

                bool outerLine = edge == 0 || edge == 1;
                bool innerLine = edge == 4 && dx >= 4 && dy >= 4;
                bool cornerAccent = dx <= 10 && dy <= 10 && (edge == 2 || edge == 3) && (dx <= 7 || dy <= 7);

                if (outerLine)
                {
                    float grad = Mathf.Lerp(0.82f, 1.00f, y / (float)(size - 1));
                    tex.SetPixel(x, y, new Color(grad, grad, grad, 1.0f));
                }
                else if (cornerAccent)
                {
                    tex.SetPixel(x, y, new Color(1.0f, 1.0f, 1.0f, 0.78f));
                }
                else if (innerLine)
                {
                    tex.SetPixel(x, y, new Color(0.92f, 0.92f, 0.92f, 0.42f));
                }
                else
                {
                    tex.SetPixel(x, y, Color.clear);
                }
            }
        }

        tex.Apply(false, true);
        _doubleGoldBorderSprite = Sprite.Create(
            tex,
            new Rect(0, 0, size, size),
            new Vector2(0.5f, 0.5f),
            100f,
            0,
            SpriteMeshType.FullRect,
            new Vector4(14, 14, 14, 14));
        return _doubleGoldBorderSprite;
    }

    /// <summary>
    /// สร้างสไปรต์สำหรับแถบ Progress Bar / Fill แบบ Satin Gloss (ไฮไลต์บน + เงาล่างเพิ่มมิติ)
    /// </summary>
    public static Sprite GetFillSprite()
    {
        if (_slicedFillSprite != null) return _slicedFillSprite;

        const int w = 8;
        const int h = 16;
        var tex = new Texture2D(w, h, TextureFormat.RGBA32, false)
        {
            name = "UITheme_SatinFill16",
            filterMode = FilterMode.Bilinear,
            wrapMode = TextureWrapMode.Clamp
        };

        for (int y = 0; y < h; y++)
        {
            float t = y / (float)(h - 1);
            // เงาด้านล่าง 0.78 → กลางเข้ม 0.94 → ไฮไลต์เงาด้านบน 1.00
            float v = t > 0.65f
                ? Mathf.Lerp(0.95f, 1.00f, (t - 0.65f) / 0.35f)
                : Mathf.Lerp(0.78f, 0.95f, t / 0.65f);
            Color c = new Color(v, v, v, 1f);
            for (int x = 0; x < w; x++)
                tex.SetPixel(x, y, c);
        }

        tex.Apply(false, true);
        _slicedFillSprite = Sprite.Create(tex, new Rect(0, 0, w, h), new Vector2(0.5f, 0.5f));
        return _slicedFillSprite;
    }

    /// <summary>
    /// สไปรต์เส้นแบ่งแนวนอนหัวท้ายจาง (Tapered Divider) สำหรับคั่นโซน Header / Section
    /// </summary>
    public static Sprite GetHorizontalDividerSprite()
    {
        if (_dividerSprite != null) return _dividerSprite;

        const int w = 64;
        const int h = 4;
        var tex = new Texture2D(w, h, TextureFormat.RGBA32, false)
        {
            name = "UITheme_Divider64",
            filterMode = FilterMode.Bilinear,
            wrapMode = TextureWrapMode.Clamp
        };

        for (int x = 0; x < w; x++)
        {
            float u = (x / (float)(w - 1)) * 2f - 1f;
            float edgeFade = Mathf.Clamp01(1f - u * u);
            for (int y = 0; y < h; y++)
            {
                float rowAlpha = (y == 1 || y == 2) ? 1f : 0.35f;
                tex.SetPixel(x, y, new Color(1f, 1f, 1f, edgeFade * rowAlpha));
            }
        }

        tex.Apply(false, true);
        _dividerSprite = Sprite.Create(tex, new Rect(0, 0, w, h), new Vector2(0.5f, 0.5f));
        return _dividerSprite;
    }

    /// <summary>
    /// สไปรต์ไล่ระดับความโปร่งใสจากบนลงล่าง สำหรับพื้นหลัง Header หรือแถบแสงด้านบนหน้าต่าง
    /// </summary>
    public static Sprite GetHeaderGradientSprite()
    {
        if (_headerGradientSprite != null) return _headerGradientSprite;

        const int w = 4;
        const int h = 32;
        var tex = new Texture2D(w, h, TextureFormat.RGBA32, false)
        {
            name = "UITheme_HeaderGrad32",
            filterMode = FilterMode.Bilinear,
            wrapMode = TextureWrapMode.Clamp
        };

        for (int y = 0; y < h; y++)
        {
            float a = Mathf.Pow(y / (float)(h - 1), 1.35f);
            Color c = new Color(1f, 1f, 1f, a);
            for (int x = 0; x < w; x++)
                tex.SetPixel(x, y, c);
        }

        tex.Apply(false, true);
        _headerGradientSprite = Sprite.Create(tex, new Rect(0, 0, w, h), new Vector2(0.5f, 0.5f));
        return _headerGradientSprite;
    }

    /// <summary>
    /// ตกแต่ง Image ให้ใช้สไปรต์ 9-Sliced ของธีม
    /// </summary>
    public static void ApplySlicedStyle(Image img, Color color)
    {
        if (img == null) return;
        img.sprite = GetSlicedPanelSprite();
        img.type = Image.Type.Sliced;
        img.color = color;
    }

    /// <summary>
    /// ตกแต่ง Image ให้เป็นกรอบเส้นคู่สีทอง (ปิด raycastTarget อัตโนมัติเพื่อไม่ให้บังการคลิก)
    /// </summary>
    public static void ApplyDoubleGoldBorder(Image img, Color? tint = null)
    {
        if (img == null) return;
        img.sprite = GetDoubleGoldBorderSprite();
        img.type = Image.Type.Sliced;
        img.color = tint ?? BrushedGold;
        img.raycastTarget = false;
    }

    /// <summary>
    /// กำหนดสีปุ่มมาตรฐานครบ 4 สถานะ (Normal / Hover / Pressed / Disabled) เพื่อให้ตอบสนองทันทีที่วางเมาส์หรือกด
    /// </summary>
    public static void ApplyButtonColors(Selectable selectable, Color normal, Color hover, Color pressed, Color disabled, float fadeDuration = 0.08f)
    {
        if (selectable == null) return;
        var cb = selectable.colors;
        cb.normalColor = normal;
        cb.highlightedColor = hover;
        cb.selectedColor = hover;
        cb.pressedColor = pressed;
        cb.disabledColor = disabled;
        cb.colorMultiplier = 1f;
        cb.fadeDuration = fadeDuration;
        selectable.colors = cb;
    }

    public static void ApplyJadeButtonStyle(Button btn)
    {
        if (btn == null) return;
        ApplyButtonColors(
            btn,
            normal: JadeButton,
            hover: new Color(0.16f, 0.58f, 0.45f, 1f),
            pressed: new Color(0.08f, 0.34f, 0.26f, 1f),
            disabled: new Color(0.14f, 0.18f, 0.20f, 0.55f));
    }

    public static void ApplyGoldButtonStyle(Button btn)
    {
        if (btn == null) return;
        ApplyButtonColors(
            btn,
            normal: BrushedGoldDark,
            hover: BrushedGold,
            pressed: new Color(0.34f, 0.27f, 0.12f, 1f),
            disabled: new Color(0.20f, 0.18f, 0.14f, 0.50f));
    }

    public static void ApplyObsidianButtonStyle(Button btn)
    {
        if (btn == null) return;
        ApplyButtonColors(
            btn,
            normal: ObsidianSlot,
            hover: new Color(0.15f, 0.17f, 0.23f, 1f),
            pressed: new Color(0.06f, 0.07f, 0.10f, 1f),
            disabled: new Color(0.07f, 0.08f, 0.11f, 0.45f));
    }

    /// <summary>
    /// เพิ่มเงา Drop Shadow ให้ข้อความหรือกรอบเพื่อให้โดดเด่นบนพื้นหลังสีเข้ม
    /// </summary>
    public static void AddShadow(GameObject go, float offset = 1.5f)
    {
        if (go == null) return;
        var sh = go.GetComponent<Shadow>();
        if (sh == null) sh = go.AddComponent<Shadow>();
        sh.effectColor = DropShadowColor;
        sh.effectDistance = new Vector2(offset, -offset);
    }

    /// <summary>
    /// เพิ่มเส้นขอบตัวอักษร (Outline) สำหรับตัวเลขสำคัญบน HUD ให้อ่านขาดภายใน 0.3 วินาที
    /// </summary>
    public static void AddOutline(GameObject go, Color? color = null, float thickness = 1f)
    {
        if (go == null) return;
        var ol = go.GetComponent<Outline>();
        if (ol == null) ol = go.AddComponent<Outline>();
        ol.effectColor = color ?? new Color(0f, 0f, 0f, 0.85f);
        ol.effectDistance = new Vector2(thickness, -thickness);
    }
}

/// <summary>
/// แอนิเมชันเปิดหน้าต่าง Modal แบบ Zero-GC (Fade + Subtle Scale ด้วย Time.unscaledDeltaTime)
/// ใช้แนบกับ Panel หลักเพื่อให้เปิดหน้าต่างแล้วลื่นมือระดับ AAA แม้เกมหยุดเวลา
/// </summary>
[DisallowMultipleComponent]
public sealed class UIModalAnimator : MonoBehaviour
{
    private const float Duration = 0.14f;
    private const float StartScale = 0.96f;

    private CanvasGroup _group;
    private RectTransform _rect;
    private float _elapsed;
    private bool _playing;

    public static void PlayOpen(GameObject panelRoot)
    {
        if (panelRoot == null) return;
        var anim = panelRoot.GetComponent<UIModalAnimator>();
        if (anim == null) anim = panelRoot.AddComponent<UIModalAnimator>();
        anim.TriggerOpen();
    }

    private void Awake()
    {
        _group = GetComponent<CanvasGroup>();
        if (_group == null) _group = gameObject.AddComponent<CanvasGroup>();
        _rect = transform as RectTransform;
    }

    public void TriggerOpen()
    {
        if (_group == null)
        {
            _group = GetComponent<CanvasGroup>();
            if (_group == null) _group = gameObject.AddComponent<CanvasGroup>();
        }
        if (_rect == null) _rect = transform as RectTransform;

        _elapsed = 0f;
        _playing = true;
        _group.alpha = 0f;
        if (_rect != null) _rect.localScale = new Vector3(StartScale, StartScale, 1f);
    }

    private void OnEnable()
    {
        TriggerOpen();
    }

    private void Update()
    {
        if (!_playing) return;
        _elapsed += Time.unscaledDeltaTime;
        float t = Mathf.Clamp01(_elapsed / Duration);
        // EaseOutCubic
        float inv = 1f - t;
        float ease = 1f - inv * inv * inv;

        if (_group != null) _group.alpha = ease;
        if (_rect != null)
        {
            float s = Mathf.Lerp(StartScale, 1f, ease);
            _rect.localScale = new Vector3(s, s, 1f);
        }

        if (t >= 1f)
            _playing = false;
    }
}
