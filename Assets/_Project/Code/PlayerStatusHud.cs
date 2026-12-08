using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// แผงสถานะผู้เล่นมุมขวาบน (Top-Right Player Status HUD) และแบนเนอร์นับถอยหลังบอสเกิดใหม่ (Top-Center Boss Respawn Banner):
///   - เชื่อมโยงรูปโปรไฟล์ตัวละครมุมขวาบนเข้ากับรูป Avatar ที่เลือกมาจากหน้า Lobby (Avatar_0..3) โดยรักษาสัดส่วนภาพ (preserveAspect) ไม่ให้ยืดเบี้ยว
///   - แสดงป้ายเลเวล, สถานะพร้อมรบ (Combat Ready / In Combat / Safe Zone), หลอด HP, Stamina, EXP และจำนวน Gold
///   - แสดงแบนเนอร์นับถอยหลังเวลาเกิดของบอสตรงกลางด้านบนเฉพาะเมื่อผู้เล่นอยู่ในรัศมีลานบอส
/// </summary>
public class PlayerStatusHud : MonoBehaviour
{
    public static PlayerStatusHud Instance { get; private set; }

    public bool IsBossBannerVisible => _bossBanner != null && _bossBanner.activeSelf;
    public string BossBannerText => _bossBannerText != null ? _bossBannerText.text : string.Empty;
    public bool IsSafeZoneBannerVisible => _safeZoneBanner != null && _safeZoneBanner.activeSelf;
    public string SafeZoneBannerText => _safeZoneBannerText != null ? _safeZoneBannerText.text : string.Empty;
    public string CombatReadinessText => _readinessText != null ? _readinessText.text : string.Empty;
    public string LevelBadgeText => _levelBadgeText != null ? _levelBadgeText.text : string.Empty;
    public string GoldBadgeText => _goldText != null ? _goldText.text : string.Empty;
    public bool IsToastVisible => _toastBanner != null && _toastBanner.activeSelf;
    public string ToastText => _latestToastText;
    public Sprite CurrentAvatarSprite => _avatarSilhouette != null ? _avatarSilhouette.sprite : null;
    public bool IsAvatarPreserveAspect => _avatarSilhouette != null && _avatarSilhouette.preserveAspect;

    private PlayerCombat _combat;
    private PlayerCapsule _capsule;
    private Font _font;

    // คอมโพเนนต์ของการ์ดสถานะมุมขวาบน
    private GameObject _hudRoot;
    private RectTransform _statusCard;
    private Image _avatarFrameBorder;
    private Image _avatarBg;
    private Image _avatarSilhouette;
    private bool _hasAvatarRing;
    private bool _hasGoldSafeBanner;
    private int _displayedAvatarIndex = -1;
    private Text _levelBadgeText;
    private Text _playerNameText;
    private Image _readinessDot;
    private Text _readinessText;
    private Image _hpBorder;
    private Image _hpTrailFill;
    private Image _hpFill;
    private Text _hpText;
    private Image _staTrailFill;
    private Image _staFill;
    private Text _staText;
    private Image _expFill;
    private Text _expText;
    private Text _goldText;
    private Text _pointsNoticeText;
    private GameObject _statAlertDiamond;
    private float _hpTrailFrac = 1f;
    private float _staTrailFrac = 1f;
    private bool _trailsInitialized;

    // แบนเนอร์แจ้งเตือนเขตปลอดภัย (Safe Zone) และฟีดเก็บของ/แจ้งเตือนแบบซ้อน 4 แถว (Cascading Loot & Toast Feed)
    private const int MaxFeedRows = 4;
    private struct FeedRowUI
    {
        public GameObject root;
        public CanvasGroup group;
        public Image accentBar;
        public Image icon;
        public Text label;
        public RectTransform labelRt;
        public float timer;
        public float duration;
    }

    private GameObject _safeZoneBanner;
    private CanvasGroup _safeZoneBannerGroup;
    private Text _safeZoneBannerText;
    private bool _safeZoneBannerInited;
    private bool _lastSafeZoneBannerState;
    private bool _lastTrainingArenaBannerState;
    private float _safeZoneBannerElapsed = 999f;
    private const float SafeZoneBannerFadeIn = 0.22f;
    private const float SafeZoneBannerHold = 2.05f;
    private const float SafeZoneBannerFadeOut = 0.70f;
    private const float SafeZoneBannerTotal = SafeZoneBannerFadeIn + SafeZoneBannerHold + SafeZoneBannerFadeOut;
    private GameObject _toastBanner;
    private RectTransform _toastRect;
    private readonly FeedRowUI[] _feedRows = new FeedRowUI[MaxFeedRows];
    private string _latestToastText = string.Empty;

    // แบนเนอร์นับถอยหลังบอสเกิดใหม่ตรงกลางด้านบน
    private GameObject _bossBanner;
    private Text _bossBannerText;

    // แถบไอคอนบัฟสดใต้การ์ดสถานะ (Blade Oil ATK / Parry Counter / Guard — แยกอิสระไม่โดน Stat Point ทับ)
    private struct BuffSlotUI
    {
        public GameObject root;
        public Image border;
        public Image icon;
        public Text titleText;
        public Text timerText;
        public int lastKey;
        public int lastValue;
    }
    private RectTransform _buffBarRoot;
    private readonly BuffSlotUI[] _buffSlots = new BuffSlotUI[3];
    private int _lastActiveBuffCount = -1;

    // ขอบจอสีแดงเตือนเลือดวิกฤต (Low-HP Vignette) และแรงกระแทกตอนโดนตี (Hit Flash)
    private GameObject _vignetteCanvasGo;
    private Image _vignetteImage;
    private float _hitFlashAlpha;
    private int _lastVignetteHp = int.MinValue;

    // แคชค่าเดิมสำหรับ Zero-GC Dirty Check (ไม่สร้าง String ใหม่ทุกเฟรมเมื่อค่าไม่เปลี่ยน)
    private int _lastLevel = -1;
    private bool _lastMaxLevel;
    private int _lastGold = int.MinValue;
    private string _lastNick;
    private int _lastReadinessState = -1;
    private int _lastHp = int.MinValue;
    private int _lastMaxHp = int.MinValue;
    private int _lastStaInt = int.MinValue;
    private int _lastMaxStaInt = int.MinValue;
    private int _lastExp = int.MinValue;
    private int _lastNextExp = int.MinValue;
    private bool _lastExpWasMax;
    private int _lastNoticeState = -1;
    private int _lastNoticeArg1 = int.MinValue;
    private int _lastNoticeArg2 = int.MinValue;
    private GameLanguage _lastLanguage = (GameLanguage)(-1);
    private string _lastBossBannerText;

    public static PlayerStatusHud EnsureFor(PlayerCombat combat)
    {
        if (combat == null || !combat.IsLocallyControlled) return null;
        if (Instance != null) return Instance;
        return combat.gameObject.AddComponent<PlayerStatusHud>();
    }

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(this);
            return;
        }
        Instance = this;
        _combat = GetComponent<PlayerCombat>();
        _capsule = GetComponent<PlayerCapsule>();
        _font = UITheme.GetFont();
        BuildHud();
        CombatAnnouncementUI.EnsureFor(_combat);
    }

    private void OnDestroy()
    {
        if (_vignetteCanvasGo != null) Destroy(_vignetteCanvasGo);
        if (Instance == this) Instance = null;
    }

    /// <summary>
    /// สร้างโครงสร้าง UI ทั้งหมดของการ์ดสถานะมุมขวาบนและแบนเนอร์แจ้งเตือน
    /// </summary>
    private void BuildHud()
    {
        var canvasGo = new GameObject("PlayerStatusHudCanvas");
        canvasGo.transform.SetParent(transform, false);
        UITheme.ConfigureCanvas(canvasGo, UISortOrder.PlayerStatusHud, addRaycaster: false);

        // กล่องแม่สำหรับซ่อน HUD มุมขวาบน/แบนเนอร์อัตโนมัติเมื่อเปิดหน้าต่าง Modal (Grimoire / Forge / Shop / Menu)
        _hudRoot = new GameObject("PlayerStatusHudRoot", typeof(RectTransform));
        _hudRoot.transform.SetParent(canvasGo.transform, false);
        FillParentWithPadding((RectTransform)_hudRoot.transform, 0f);

        // ============================================================
        // 1. การ์ดสถานะผู้เล่นมุมขวาบนสไตล์ Grimoire Leather & Wood Frame (416 x 162)
        // ============================================================
        Sprite cardFrame = GrimoireTheme.GetTooltipDarkSprite();
        var outer = MakeImage(_hudRoot.transform, "TopRightStatusCard", cardFrame != null ? Color.white : GrimoireTheme.BrassGoldDark);
        if (cardFrame != null)
            GrimoireTheme.ApplySliced(outer, cardFrame, new Color(0.96f, 0.91f, 0.84f, 0.98f));
        else
            UITheme.ApplySlicedStyle(outer, GrimoireTheme.BrassGoldDark);
        UITheme.AddShadow(outer.gameObject, 3.5f);
        _statusCard = outer.rectTransform;
        _statusCard.anchorMin = _statusCard.anchorMax = _statusCard.pivot = new Vector2(1f, 1f);
        _statusCard.anchoredPosition = new Vector2(-18f, -18f);
        _statusCard.sizeDelta = new Vector2(416f, 162f);

        var inner = MakeImage(_statusCard, "InnerPanel", new Color(0.11f, 0.075f, 0.055f, cardFrame != null ? 0.86f : 0.96f));
        UITheme.ApplySlicedStyle(inner, inner.color);
        FillParentWithPadding(inner.rectTransform, cardFrame != null ? 6f : 2f);

        // ไล่แสงทองอุ่นด้านบนการ์ดเข้ากับธีมสมุด Grimoire
        var topGlow = MakeImage(inner.transform, "HeaderGlow", new Color(GrimoireTheme.BrassGold.r, GrimoireTheme.BrassGold.g, GrimoireTheme.BrassGold.b, 0.16f));
        topGlow.sprite = UITheme.GetHeaderGradientSprite();
        var glowRt = topGlow.rectTransform;
        glowRt.anchorMin = new Vector2(0f, 1f);
        glowRt.anchorMax = new Vector2(1f, 1f);
        glowRt.pivot = new Vector2(0.5f, 1f);
        glowRt.anchoredPosition = Vector2.zero;
        glowRt.sizeDelta = new Vector2(0f, 38f);

        if (cardFrame == null)
        {
            var goldOverlay = MakeImage(_statusCard, "DoubleGoldBorder", UITheme.BrushedGold);
            UITheme.ApplyDoubleGoldBorder(goldOverlay, new Color(UITheme.BrushedGold.r, UITheme.BrushedGold.g, UITheme.BrushedGold.b, 0.85f));
            FillParentWithPadding(goldOverlay.rectTransform, 0f);
        }

        // กรอบรูปโปรไฟล์ตัวละครจากฉาก Lobby สวมด้วยกรอบวงกลมทองเหลือง+หน้ากากวงกลมเนียน+ช่องเลเวลข้าวหลามตัด (ชุดที่ 3)
        Sprite avatarRing = GrimoireTheme.GetAvatarRingSprite();
        _hasAvatarRing = avatarRing != null;

        if (_hasAvatarRing)
        {
            _avatarFrameBorder = MakeImage(inner.transform, "AvatarFrame", Color.clear);
            PlaceTopLeft(_avatarFrameBorder.rectTransform, 10f, 4f, 86f, 96f);

            // หน้ากากวงกลม 128x128 ตัดขอบรูป Avatar ให้กลมพอดีด้านในกรอบวงแหวนทองเหลือง ไม่มีมุมสี่เหลี่ยมแลบ
            var maskImg = MakeImage(_avatarFrameBorder.transform, "AvatarCircleMask", Color.white);
            maskImg.sprite = GrimoireTheme.GetCircleMaskSprite();
            var circleMask = maskImg.gameObject.AddComponent<Mask>();
            circleMask.showMaskGraphic = false;
            PlaceTopLeft(maskImg.rectTransform, 9f, 5f, 68f, 68f);

            _avatarBg = MakeImage(maskImg.transform, "AvatarBg", UITheme.ObsidianSlot);
            FillParentWithPadding(_avatarBg.rectTransform, 0f);

            _avatarSilhouette = MakeImage(_avatarBg.transform, "AvatarPortrait", Color.white);
            _avatarSilhouette.sprite = HudIcons.GetLobbyAvatarSprite(0);
            _avatarSilhouette.preserveAspect = true;
            FillParentWithPadding(_avatarSilhouette.rectTransform, 0f);

            var ringImg = MakeImage(_avatarFrameBorder.transform, "AvatarRingOverlay", Color.white);
            ringImg.sprite = avatarRing;
            ringImg.preserveAspect = true;
            PlaceTopLeft(ringImg.rectTransform, 3f, 0f, 80f, 94f);

            // ป้ายเลเวลจัดกึ่งกลางทับช่องข้าวหลามตัดด้านล่างของกรอบวงกลมโดยไม่ชนเส้นแบ่งล่าง
            _levelBadgeText = MakeText(ringImg.transform, "LevelText", "Lv.1", 10, FontStyle.Bold, TextAnchor.MiddleCenter,
                UITheme.BrushedGoldBright, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 5f), new Vector2(88f, 18f));
            UITheme.AddOutline(_levelBadgeText.gameObject, new Color(0.05f, 0.03f, 0.02f, 0.96f), 1.15f);
        }
        else
        {
            _avatarFrameBorder = MakeImage(inner.transform, "AvatarFrame", UITheme.BrushedGold);
            UITheme.ApplySlicedStyle(_avatarFrameBorder, new Color(0.08f, 0.09f, 0.14f, 0.96f));
            UITheme.AddShadow(_avatarFrameBorder.gameObject, 2f);
            PlaceTopLeft(_avatarFrameBorder.rectTransform, 12f, 10f, 84f, 84f);

            _avatarBg = MakeImage(_avatarFrameBorder.transform, "AvatarBg", UITheme.ObsidianSlot);
            UITheme.ApplySlicedStyle(_avatarBg, UITheme.ObsidianSlot);
            _avatarBg.gameObject.AddComponent<RectMask2D>();
            FillParentWithPadding(_avatarBg.rectTransform, 6f);

            _avatarSilhouette = MakeImage(_avatarBg.transform, "AvatarPortrait", Color.white);
            _avatarSilhouette.sprite = HudIcons.GetLobbyAvatarSprite(0);
            _avatarSilhouette.preserveAspect = true;
            FillParentWithPadding(_avatarSilhouette.rectTransform, 0f);

            var lvlBg = MakeImage(_avatarFrameBorder.transform, "LevelBadge", new Color(0.11f, 0.09f, 0.04f, 0.98f));
            UITheme.ApplySlicedStyle(lvlBg, new Color(0.11f, 0.09f, 0.04f, 0.98f));
            PlaceTopLeft(lvlBg.rectTransform, 3f, 67f, 78f, 22f);
            _levelBadgeText = MakeText(lvlBg.transform, "LevelText", "Lv.1", 12, FontStyle.Bold, TextAnchor.MiddleCenter,
                UITheme.BrushedGoldBright, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            UITheme.AddOutline(_levelBadgeText.gameObject);
        }

        Sprite diamondSp = GrimoireTheme.GetAlertDiamondGoldSprite();
        if (diamondSp != null && _avatarFrameBorder != null)
        {
            var alertImg = MakeImage(_avatarFrameBorder.transform, "StatPointAlertDiamond", Color.white);
            alertImg.sprite = diamondSp;
            alertImg.preserveAspect = true;
            alertImg.raycastTarget = false;
            PlaceTopLeft(alertImg.rectTransform, 64f, 2f, 22f, 22f);
            _statAlertDiamond = alertImg.gameObject;
            _statAlertDiamond.SetActive(false);
        }

        // ชื่อผู้เล่นและสถานะความพร้อมรบ
        _playerNameText = MakeText(inner.transform, "PlayerName", "Player", 16, FontStyle.Bold, TextAnchor.MiddleLeft,
            UITheme.TextPrimary, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(106f, -10f), new Vector2(142f, 24f));
        UITheme.AddShadow(_playerNameText.gameObject, 1.2f);

        var readyBg = MakeImage(inner.transform, "ReadinessPill", new Color(0.16f, 0.11f, 0.08f, 0.94f));
        UITheme.ApplySlicedStyle(readyBg, new Color(0.16f, 0.11f, 0.08f, 0.94f));
        PlaceTopLeft(readyBg.rectTransform, 246f, 10f, 146f, 22f);

        _readinessDot = MakeImage(readyBg.transform, "Dot", new Color(0.20f, 0.90f, 0.45f, 1f));
        _readinessDot.sprite = HudIcons.GetSprite("circle");
        PlaceTopLeft(_readinessDot.rectTransform, 8f, 7f, 8f, 8f);

        _readinessText = MakeText(readyBg.transform, "ReadinessText", "COMBAT READY", 11, FontStyle.Bold, TextAnchor.MiddleLeft,
            new Color(0.40f, 0.95f, 0.65f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(22f, 0f), new Vector2(120f, 22f));

        // หลอด HP พร้อม Damage Trail และกรอบเตือน Low-HP
        CreateBarWithTrail(inner.transform, "HPBar", 104f, 41f, 288f, 23f,
            new Color(0.20f, 0.09f, 0.08f, 1f),
            new Color(1.00f, 0.88f, 0.70f, 0.82f),
            new Color(0.22f, 0.85f, 0.36f, 1f),
            13, out _hpBorder, out _hpTrailFill, out _hpFill, out _hpText);

        // หลอด Stamina พร้อม Trail
        CreateBarWithTrail(inner.transform, "StaminaBar", 104f, 69f, 288f, 20f,
            new Color(0.12f, 0.14f, 0.16f, 1f),
            new Color(0.95f, 0.84f, 0.46f, 0.65f),
            UITheme.StaminaCyan,
            12, out _, out _staTrailFill, out _staFill, out _staText);

        // เส้นคั่นสีทองสไตล์ Grimoire
        var divider = MakeImage(inner.transform, "SectionDivider", GrimoireTheme.BrassGold);
        Sprite goldDiv = GrimoireTheme.GetDividerGoldSprite();
        divider.sprite = goldDiv != null ? goldDiv : UITheme.GetHorizontalDividerSprite();
        PlaceTopLeft(divider.rectTransform, 10f, goldDiv != null ? 93f : 98f, 384f, goldDiv != null ? 10f : 2f);

        // หลอด EXP และจำนวน Gold
        CreateBar(inner.transform, "ExpBar", 10f, 105f, 264f, 19f, GrimoireTheme.BarTrackBrown,
            UITheme.ExpAmber, 11, out _expFill, out _expText);

        var goldPill = MakeImage(inner.transform, "GoldPill", new Color(0.20f, 0.14f, 0.05f, 0.98f));
        UITheme.ApplySlicedStyle(goldPill, new Color(0.20f, 0.14f, 0.05f, 0.98f));
        PlaceTopLeft(goldPill.rectTransform, 280f, 105f, 112f, 19f);
        var coinDot = MakeImage(goldPill.transform, "CoinIcon", Color.white);
        Sprite coinSp = GrimoireTheme.GetIconCoinGold();
        coinDot.sprite = coinSp != null ? coinSp : HudIcons.GetSprite("circle");
        coinDot.preserveAspect = true;
        if (coinSp == null) coinDot.color = new Color(1f, 0.84f, 0.22f, 1f);
        PlaceTopLeft(coinDot.rectTransform, 5f, 2.5f, 14f, 14f);
        _goldText = MakeText(goldPill.transform, "GoldText", "0 G", 12, FontStyle.Bold, TextAnchor.MiddleRight,
            new Color(1f, 0.88f, 0.35f, 1f), Vector2.zero, Vector2.one, new Vector2(20f, 2f), new Vector2(-8f, 0f));
        UITheme.AddOutline(_goldText.gameObject);

        // ข้อความแนะนำคีย์ลัดและแต้มอัปเกรดด้านล่างการ์ด
        _pointsNoticeText = MakeText(inner.transform, "HudHint", "[I / Tab] Gear & Blacksmith  |  [M] Map  |  [J] Item Guide", 11, FontStyle.Normal,
            TextAnchor.MiddleLeft, UITheme.TextSecondary,
            new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(12f, -133f), new Vector2(388f, 20f));

        // ============================================================
        // 1B. แบนเนอร์แจ้งเตือนเมื่ออยู่ในเขตปลอดภัย (Safe Zone Ribbon Banner สัดส่วนแท้ 4.75:1, Pivot กลางบนเพื่อไม่ให้ข้อความเบี้ยว)
        // ============================================================
        Sprite goldBanner = GrimoireTheme.GetBannerGoldSprite();
        _hasGoldSafeBanner = goldBanner != null;
        var szOuter = MakeImage(_hudRoot.transform, "SafeZoneBanner", _hasGoldSafeBanner ? Color.white : UITheme.JadeAccent);
        if (_hasGoldSafeBanner)
        {
            szOuter.sprite = goldBanner;
            szOuter.type = Image.Type.Simple;
            szOuter.preserveAspect = false;
        }
        else
        {
            UITheme.ApplySlicedStyle(szOuter, UITheme.JadeAccent);
        }
        UITheme.AddShadow(szOuter.gameObject, 2f);
        _safeZoneBanner = szOuter.gameObject;
        _safeZoneBannerGroup = _safeZoneBanner.AddComponent<CanvasGroup>();
        _safeZoneBannerGroup.blocksRaycasts = false;
        _safeZoneBannerGroup.interactable = false;
        _safeZoneBannerGroup.alpha = 0f;
        var szrt = szOuter.rectTransform;
        if (_hasGoldSafeBanner)
        {
            // จัดกึ่งกลางใต้การ์ดสถานะมุมขวาบนพอดี (การ์ดอยู่ที่ x = -18..-434 -> กึ่งกลาง = -226, ขนาด 396x83 สัดส่วน 4.75:1 เป๊ะ)
            szrt.anchorMin = szrt.anchorMax = new Vector2(1f, 1f);
            szrt.pivot = new Vector2(0.5f, 1f);
            szrt.anchoredPosition = new Vector2(-226f, -184f);
            szrt.sizeDelta = new Vector2(396f, 83f);

            _safeZoneBannerText = MakeText(szrt, "SafeZoneText", GameLocalization.T("Safe Zone — Combat Disabled", "เขตปลอดภัย — งดการต่อสู้"), 12, FontStyle.Bold,
                TextAnchor.MiddleCenter, new Color(0.06f, 0.30f, 0.17f, 1f),
                Vector2.zero, Vector2.one, new Vector2(88f, 28f), new Vector2(-88f, -14f));
            _safeZoneBannerText.horizontalOverflow = HorizontalWrapMode.Overflow;
            GameLocalization.EnsureThaiVerticalSafe(_safeZoneBannerText);
        }
        else
        {
            szrt.anchorMin = szrt.anchorMax = szrt.pivot = new Vector2(1f, 1f);
            szrt.anchoredPosition = new Vector2(-18f, -184f);
            szrt.sizeDelta = new Vector2(416f, 32f);

            var szInner = MakeImage(szrt, "Inner", new Color(0.04f, 0.12f, 0.09f, 0.96f));
            UITheme.ApplySlicedStyle(szInner, new Color(0.04f, 0.12f, 0.09f, 0.96f));
            FillParentWithPadding(szInner.rectTransform, 2f);

            var szIcon = MakeImage(szInner.transform, "ShieldIcon", new Color(0.24f, 0.96f, 0.66f, 1f));
            szIcon.sprite = HudIcons.GetSprite("shield");
            PlaceTopLeft(szIcon.rectTransform, 10f, 5f, 18f, 18f);

            _safeZoneBannerText = MakeText(szInner.transform, "SafeZoneText", GameLocalization.T("Safe Zone — Combat Disabled", "เขตปลอดภัย — งดการต่อสู้"), 13, FontStyle.Bold,
                TextAnchor.MiddleLeft, new Color(0.32f, 0.98f, 0.70f, 1f),
                Vector2.zero, Vector2.one, new Vector2(34f, 0f), new Vector2(-10f, 0f));
            GameLocalization.EnsureThaiVerticalSafe(_safeZoneBannerText);
        }
        _safeZoneBanner.SetActive(false);

        // ============================================================
        // 1C. ฟีดเก็บของและแจ้งเตือนแบบซ้อน 4 แถว (Cascading Grimoire Loot & Toast Feed — ไม่ทับของเก่าหาย!)
        // ============================================================
        var feedRootGo = new GameObject("HudLootToastFeed", typeof(RectTransform));
        feedRootGo.transform.SetParent(_hudRoot.transform, false);
        _toastBanner = feedRootGo;
        _toastRect = (RectTransform)feedRootGo.transform;
        _toastRect.anchorMin = _toastRect.anchorMax = _toastRect.pivot = new Vector2(1f, 1f);
        _toastRect.anchoredPosition = new Vector2(-18f, -186f);
        _toastRect.sizeDelta = new Vector2(416f, MaxFeedRows * 38f);

        Sprite feedPlaque = GrimoireTheme.GetTooltipDarkSprite();
        for (int i = 0; i < MaxFeedRows; i++)
        {
            var rowBg = MakeImage(_toastRect, $"FeedRow_{i}", feedPlaque != null ? Color.white : new Color(0.11f, 0.08f, 0.06f, 0.94f));
            if (feedPlaque != null)
                GrimoireTheme.ApplySliced(rowBg, feedPlaque, new Color(0.95f, 0.90f, 0.84f, 0.94f));
            else
                UITheme.ApplySlicedStyle(rowBg, new Color(0.11f, 0.08f, 0.06f, 0.94f));
            UITheme.AddShadow(rowBg.gameObject, 2f);
            var rrt = rowBg.rectTransform;
            rrt.anchorMin = rrt.anchorMax = rrt.pivot = new Vector2(1f, 1f);
            rrt.anchoredPosition = new Vector2(0f, -i * 38f);
            rrt.sizeDelta = new Vector2(416f, 34f);

            var cg = rowBg.gameObject.AddComponent<CanvasGroup>();
            cg.blocksRaycasts = false;
            cg.interactable = false;

            var accent = MakeImage(rrt, "AccentStripe", GrimoireTheme.BrassGoldBright);
            PlaceTopLeft(accent.rectTransform, 4f, 4f, 4f, 26f);

            var iconImg = MakeImage(rrt, "ItemIcon", Color.white);
            iconImg.preserveAspect = true;
            PlaceTopLeft(iconImg.rectTransform, 13f, 5f, 24f, 24f);
            iconImg.gameObject.SetActive(false);

            var lbl = MakeText(rrt, "FeedText", "", 13, FontStyle.Bold,
                TextAnchor.MiddleLeft, new Color(1f, 0.92f, 0.45f, 1f),
                Vector2.zero, Vector2.one, new Vector2(16f, 0f), new Vector2(-10f, 0f));
            lbl.horizontalOverflow = HorizontalWrapMode.Wrap;
            UITheme.AddOutline(lbl.gameObject);

            rowBg.gameObject.SetActive(false);
            _feedRows[i] = new FeedRowUI
            {
                root = rowBg.gameObject,
                group = cg,
                accentBar = accent,
                icon = iconImg,
                label = lbl,
                labelRt = lbl.rectTransform,
                timer = 0f,
                duration = 2.8f
            };
        }
        _toastBanner.SetActive(false);

        // ============================================================
        // 2. แบนเนอร์นับถอยหลังเวลาบอสเกิดใหม่ตรงกลางด้านบน (Crimson Ribbon สัดส่วนแท้ 3.70:1)
        // ============================================================
        Sprite crimsonBanner = GrimoireTheme.GetBannerCrimsonSprite();
        var bannerOuter = MakeImage(_hudRoot.transform, "BossRespawnBanner", crimsonBanner != null ? Color.white : UITheme.CrimsonDanger);
        if (crimsonBanner != null)
        {
            bannerOuter.sprite = crimsonBanner;
            bannerOuter.type = Image.Type.Simple;
            bannerOuter.preserveAspect = false;
        }
        else
        {
            UITheme.ApplySlicedStyle(bannerOuter, UITheme.CrimsonDanger);
        }
        UITheme.AddShadow(bannerOuter.gameObject, 3f);
        _bossBanner = bannerOuter.gameObject;
        var brt = bannerOuter.rectTransform;
        brt.anchorMin = brt.anchorMax = brt.pivot = new Vector2(0.5f, 1f);
        brt.anchoredPosition = new Vector2(0f, -10f);
        brt.sizeDelta = new Vector2(crimsonBanner != null ? 400f : 368f, crimsonBanner != null ? 108f : 44f);

        if (crimsonBanner != null)
        {
            // แบนเนอร์ริบบิ้นแดง 400x108: แถบโค้งสีแดงด้านบนอยู่ที่ 0..47px จากบน (61..108px จากล่าง) -> จัดกึ่งกลางเป๊ะที่ 64..102px จากล่าง!
            _bossBannerText = MakeText(brt, "CountdownText", GameLocalization.T("Boss respawns in 04:00", "บอสจะเกิดใหม่ใน 04:00"), 14, FontStyle.Bold,
                TextAnchor.MiddleCenter, GrimoireTheme.BrassGoldBright,
                Vector2.zero, Vector2.one, new Vector2(88f, 64f), new Vector2(-88f, -6f));
            _bossBannerText.horizontalOverflow = HorizontalWrapMode.Overflow;
            GameLocalization.EnsureThaiVerticalSafe(_bossBannerText);
            UITheme.AddOutline(_bossBannerText.gameObject, new Color(0.05f, 0.02f, 0.01f, 0.96f), 1.2f);
        }
        else
        {
            var bannerInner = MakeImage(brt, "Inner", new Color(0.10f, 0.04f, 0.06f, 0.95f));
            UITheme.ApplySlicedStyle(bannerInner, new Color(0.10f, 0.04f, 0.06f, 0.95f));
            FillParentWithPadding(bannerInner.rectTransform, 2f);

            var skullIcon = MakeImage(bannerInner.transform, "BossIcon", new Color(1f, 0.42f, 0.24f, 1f));
            skullIcon.sprite = HudIcons.GetSprite("boss");
            PlaceTopLeft(skullIcon.rectTransform, 14f, 9f, 22f, 22f);

            _bossBannerText = MakeText(bannerInner.transform, "CountdownText", "Boss respawns in 04:00", 16, FontStyle.Bold,
                TextAnchor.MiddleCenter, UITheme.BrushedGoldBright,
                Vector2.zero, Vector2.one, new Vector2(18f, 0f), new Vector2(-18f, 0f));
            UITheme.AddOutline(_bossBannerText.gameObject);
        }

        _bossBanner.SetActive(false);

        // ============================================================
        // 3. แถบไอคอนบัฟสด (Active Buff Icon Bar — Blade Oil / Parry Counter / Guard)
        // ============================================================
        var buffRootGo = new GameObject("ActiveBuffBar", typeof(RectTransform));
        buffRootGo.transform.SetParent(_hudRoot.transform, false);
        _buffBarRoot = (RectTransform)buffRootGo.transform;
        _buffBarRoot.anchorMin = _buffBarRoot.anchorMax = _buffBarRoot.pivot = new Vector2(1f, 1f);
        _buffBarRoot.anchoredPosition = new Vector2(-18f, -186f);
        _buffBarRoot.sizeDelta = new Vector2(416f, 44f);

        const float pillW = 148f;
        const float pillH = 44f;
        const float pillGap = 8f;
        for (int i = 0; i < _buffSlots.Length; i++)
        {
            var border = MakeImage(_buffBarRoot, $"BuffPill_{i}", GrimoireTheme.BrassGold);
            UITheme.ApplySlicedStyle(border, GrimoireTheme.BrassGold);
            UITheme.AddShadow(border.gameObject, 2f);
            var prt = border.rectTransform;
            prt.anchorMin = prt.anchorMax = prt.pivot = new Vector2(1f, 1f);
            prt.anchoredPosition = new Vector2(-i * (pillW + pillGap), 0f);
            prt.sizeDelta = new Vector2(pillW, pillH);

            var bg = MakeImage(prt, "Bg", new Color(0.11f, 0.08f, 0.06f, 0.94f));
            UITheme.ApplySlicedStyle(bg, new Color(0.11f, 0.08f, 0.06f, 0.94f));
            FillParentWithPadding(bg.rectTransform, 1.5f);

            var iconImg = MakeImage(bg.transform, "Icon", Color.white);
            iconImg.preserveAspect = true;
            PlaceTopLeft(iconImg.rectTransform, 6f, 5f, 30f, 30f);

            var titleTxt = MakeText(bg.transform, "Title", "", 11, FontStyle.Bold, TextAnchor.UpperLeft,
                GrimoireTheme.BrassGoldBright, Vector2.zero, Vector2.one, new Vector2(40f, 18f), new Vector2(-6f, -3f));
            titleTxt.horizontalOverflow = HorizontalWrapMode.Overflow;
            GameLocalization.EnsureThaiVerticalSafe(titleTxt);
            UITheme.AddShadow(titleTxt.gameObject, 1f);

            var timerTxt = MakeText(bg.transform, "Timer", "", 11, FontStyle.Bold, TextAnchor.LowerLeft,
                new Color(0.45f, 0.96f, 0.72f, 1f), Vector2.zero, Vector2.one, new Vector2(40f, 3f), new Vector2(-6f, -19f));
            timerTxt.horizontalOverflow = HorizontalWrapMode.Overflow;
            GameLocalization.EnsureThaiVerticalSafe(timerTxt);
            UITheme.AddShadow(timerTxt.gameObject, 1f);

            border.gameObject.SetActive(false);
            _buffSlots[i] = new BuffSlotUI
            {
                root = border.gameObject,
                border = border,
                icon = iconImg,
                titleText = titleTxt,
                timerText = timerTxt,
                lastKey = -1,
                lastValue = int.MinValue
            };
        }
        _buffBarRoot.gameObject.SetActive(false);

        // ============================================================
        // 4. ขอบจอสีแดงเตือนเลือดต่ำ (Low-HP Heartbeat Vignette) & Hit Flash (อยู่ใต้ HUD ทุกชิ้น ไม่บังตัวหนังสือ)
        // ============================================================
        _vignetteCanvasGo = new GameObject("ScreenVignetteCanvas");
        _vignetteCanvasGo.transform.SetParent(transform, false);
        UITheme.ConfigureCanvas(_vignetteCanvasGo, UISortOrder.CombatHud - 5, addRaycaster: false);

        _vignetteImage = MakeImage(_vignetteCanvasGo.transform, "DamageVignette", new Color(0.78f, 0.06f, 0.08f, 0f));
        _vignetteImage.sprite = GrimoireTheme.GetVignetteSprite();
        _vignetteImage.type = Image.Type.Simple;
        _vignetteImage.raycastTarget = false;
        FillParentWithPadding(_vignetteImage.rectTransform, 0f);
        _vignetteImage.gameObject.SetActive(false);
    }

    /// <summary>
    /// แสดงข้อความแจ้งเตือนชั่วคราวแบบซ้อนสูงสุด 4 แถวใต้การ์ดสถานะมุมขวาบน (ข้อความใหม่ไม่ทับของเก่าหาย)
    /// </summary>
    public void ShowToast(string text, Color color, float duration = 2.8f)
    {
        PushFeedEntry(text, color, icon: null, iconTint: Color.white, duration: duration);
    }

    /// <summary>
    /// แสดงรายการเก็บไอเทม/รางวัลพร้อมไอคอนวาดมือสีแท้และสีระดับ Tier ในฟีดเก็บของ 4 แถว
    /// </summary>
    public void ShowLootFeed(ItemData item, int quantity, int enhancementLevel = 0)
    {
        if (item == null || quantity <= 0) return;
        Color tierCol = ItemData.GetTierColor(item.tier);
        string enhTag = enhancementLevel > 0 ? $" +{enhancementLevel}" : string.Empty;
        string tierTag = item.tier != ItemTier.Normal ? $"  [{ItemData.GetTierDisplayName(item.tier)}]" : string.Empty;
        string text = $"+{quantity}x  {item.displayName}{enhTag}{tierTag}";
        Sprite sp = HudIcons.GetForItem(item);
        Color tint = HudIcons.GetIconTintColor(item);
        PushFeedEntry(text, tierCol, sp, tint, duration: 3.4f);
    }

    private void PushFeedEntry(string text, Color color, Sprite icon, Color iconTint, float duration)
    {
        if (_toastBanner == null || string.IsNullOrEmpty(text)) return;
        _latestToastText = text;

        // เลื่อนรายการเดิมลงไป 1 แถว (0 -> 1 -> 2 -> 3) เพื่อแสดงรายการใหม่สุดไว้บนสุดโดยไม่ลบของเดิมทันที
        for (int i = MaxFeedRows - 1; i >= 1; i--)
        {
            CopyFeedRow(_feedRows[i - 1], ref _feedRows[i]);
        }

        ref FeedRowUI top = ref _feedRows[0];
        if (top.root != null)
        {
            top.root.SetActive(true);
            top.timer = Mathf.Max(0.8f, duration);
            top.duration = top.timer;
            if (top.group != null) top.group.alpha = 1f;
            if (top.accentBar != null) top.accentBar.color = color;
            if (top.label != null)
            {
                top.label.text = text;
                top.label.color = color;
                top.label.alignment = icon != null ? TextAnchor.MiddleLeft : TextAnchor.MiddleCenter;
            }
            if (top.icon != null)
            {
                bool hasIcon = icon != null;
                top.icon.gameObject.SetActive(hasIcon);
                if (hasIcon)
                {
                    top.icon.sprite = icon;
                    top.icon.color = iconTint;
                }
            }
            if (top.labelRt != null)
                top.labelRt.offsetMin = new Vector2(icon != null ? 44f : 14f, 0f);
        }

        _toastBanner.SetActive(true);
    }

    private static void CopyFeedRow(in FeedRowUI src, ref FeedRowUI dst)
    {
        if (dst.root == null || src.root == null) return;
        bool active = src.root.activeSelf && src.timer > 0f;
        dst.root.SetActive(active);
        dst.timer = active ? src.timer : 0f;
        dst.duration = src.duration;
        if (!active) return;

        if (dst.group != null && src.group != null) dst.group.alpha = src.group.alpha;
        if (dst.accentBar != null && src.accentBar != null) dst.accentBar.color = src.accentBar.color;
        if (dst.label != null && src.label != null)
        {
            dst.label.text = src.label.text;
            dst.label.color = src.label.color;
            dst.label.alignment = src.label.alignment;
        }
        if (dst.icon != null && src.icon != null)
        {
            bool hasIcon = src.icon.gameObject.activeSelf;
            dst.icon.gameObject.SetActive(hasIcon);
            if (hasIcon)
            {
                dst.icon.sprite = src.icon.sprite;
                dst.icon.color = src.icon.color;
            }
            if (dst.labelRt != null)
                dst.labelRt.offsetMin = new Vector2(hasIcon ? 44f : 14f, 0f);
        }
    }

    private void Update()
    {
        if (_toastBanner != null && _toastBanner.activeSelf)
        {
            float udt = Time.unscaledDeltaTime;
            bool anyActive = false;
            for (int i = 0; i < MaxFeedRows; i++)
            {
                ref FeedRowUI row = ref _feedRows[i];
                if (row.root == null || !row.root.activeSelf) continue;
                row.timer -= udt;
                if (row.timer <= 0f)
                {
                    row.timer = 0f;
                    row.root.SetActive(false);
                }
                else
                {
                    anyActive = true;
                    if (row.group != null)
                        row.group.alpha = row.timer < 0.45f ? Mathf.Clamp01(row.timer / 0.45f) : 1f;
                }
            }
            if (!anyActive)
                _toastBanner.SetActive(false);
        }

        // ซ่อน HUD มุมขวาบนและแบนเนอร์อัตโนมัติเมื่อเปิดหน้าต่าง Modal เต็มจอ (สมุด Grimoire / โรงตีเหล็ก / ร้านค้า / เมนู) เพื่อไม่ให้ซ้อนทับปุ่ม X
        bool hideForModal = GameplayInput.IsBlocked;
        if (_hudRoot != null && _hudRoot.activeSelf == hideForModal)
            _hudRoot.SetActive(!hideForModal);
        if (hideForModal)
        {
            if (_vignetteImage != null && _vignetteImage.gameObject.activeSelf)
                _vignetteImage.gameObject.SetActive(false);
            return;
        }

        if (_combat == null || !_combat.IsSpawned) return;

        // 1. อัปเดตข้อมูลเลเวล (แสดง MAX เมื่อถึง Lv.30), ชื่อ และรูปโปรไฟล์ Lobby Avatar (Zero-GC Dirty Check)
        int lvl = Mathf.Clamp(_combat.NetworkLevel, 1, PlayerCombat.MaxLevel);
        bool isMaxLevel = _combat.IsMaxLevel;
        if (_levelBadgeText != null && (lvl != _lastLevel || isMaxLevel != _lastMaxLevel))
        {
            _lastLevel = lvl;
            _lastMaxLevel = isMaxLevel;
            _levelBadgeText.text = isMaxLevel ? $"Lv.{PlayerCombat.MaxLevel} MAX" : $"Lv.{lvl}";
            _levelBadgeText.color = isMaxLevel ? new Color(1.0f, 0.88f, 0.28f, 1f) : UITheme.BrushedGoldBright;
        }

        int curGold = _combat.NetworkGold;
        if (_goldText != null && curGold != _lastGold)
        {
            _lastGold = curGold;
            _goldText.text = $"{curGold:N0} G";
        }

        bool capsuleValid = _capsule != null && _capsule.Object != null && _capsule.Object.IsValid;
        if (_playerNameText != null && capsuleValid)
        {
            string nick = _capsule.Nick.Value;
            string resolvedNick = string.IsNullOrEmpty(nick) ? "Player" : nick;
            if (!string.Equals(resolvedNick, _lastNick, System.StringComparison.Ordinal))
            {
                _lastNick = resolvedNick;
                _playerNameText.text = resolvedNick;
            }
        }

        // ซิงก์รูปโปรไฟล์ Avatar จาก Lobby/PlayerCapsule และปรับสีกรอบให้ตรงกับสีประจำตัว
        if (_avatarSilhouette != null && capsuleValid)
        {
            int avatarIdx = Mathf.Clamp(_capsule.AvatarIndex, 0, LobbyNetwork.AvatarCount - 1);
            if (_displayedAvatarIndex != avatarIdx || _avatarSilhouette.sprite == null)
            {
                _displayedAvatarIndex = avatarIdx;
                Sprite lobbySprite = HudIcons.GetLobbyAvatarSprite(avatarIdx);
                _avatarSilhouette.sprite = lobbySprite;
                _avatarSilhouette.preserveAspect = true;
                _avatarSilhouette.color = Color.white;
                if (_avatarFrameBorder != null && !_hasAvatarRing)
                    _avatarFrameBorder.color = AvatarPalette.Get(avatarIdx);
            }
        }

        // 2. อัปเดตสถานะเขตปลอดภัย (Safe Zone) และลานฝึกซ้อม (แสดงแล้วค่อยๆ เฟดหายอัตโนมัติไม่บังจอ!)
        bool inSafeZone = (_combat.IsInSafeZone || SafeZone.IsPlayerInAnySafeZone(_combat)) && !_combat.IsDead;
        bool inTrainingArena = !_combat.IsDead && TrainingArenaZone.IsPointInTrainingArena(_combat.transform.position);
        bool inCombat = _combat.IsInCombat;

        if (!_safeZoneBannerInited)
        {
            _safeZoneBannerInited = true;
            _lastSafeZoneBannerState = inSafeZone;
            _lastTrainingArenaBannerState = inTrainingArena;
            if (inSafeZone || inTrainingArena)
            {
                _safeZoneBannerElapsed = 0f;
                if (_safeZoneBannerText != null)
                {
                    _safeZoneBannerText.text = inTrainingArena
                        ? GameLocalization.T("Training Arena — Practice & PvP", "ลานฝึกซ้อม — ซ้อมสกิล & ประลอง PvP")
                        : GameLocalization.T("Safe Zone — Combat Disabled", "เขตปลอดภัย — งดการต่อสู้");
                }
            }
        }
        else
        {
            if (inSafeZone && !_lastSafeZoneBannerState)
            {
                _safeZoneBannerElapsed = 0f;
                if (_safeZoneBannerText != null)
                    _safeZoneBannerText.text = GameLocalization.T("Safe Zone — Combat Disabled", "เขตปลอดภัย — งดการต่อสู้");
            }
            else if (inTrainingArena && !_lastTrainingArenaBannerState)
            {
                _safeZoneBannerElapsed = 0f;
                if (_safeZoneBannerText != null)
                    _safeZoneBannerText.text = GameLocalization.T("Training Arena — Practice & PvP", "ลานฝึกซ้อม — ซ้อมสกิล & ประลอง PvP");
            }
            else if (!inSafeZone && !inTrainingArena)
            {
                _safeZoneBannerElapsed = SafeZoneBannerTotal + 1f;
            }
            _lastSafeZoneBannerState = inSafeZone;
            _lastTrainingArenaBannerState = inTrainingArena;
        }

        bool bannerVisibleNow = false;
        if (_safeZoneBanner != null)
        {
            if (_safeZoneBannerElapsed < SafeZoneBannerTotal)
            {
                _safeZoneBannerElapsed += Time.unscaledDeltaTime;
                float alpha;
                if (_safeZoneBannerElapsed < SafeZoneBannerFadeIn)
                    alpha = Mathf.Clamp01(_safeZoneBannerElapsed / SafeZoneBannerFadeIn);
                else if (_safeZoneBannerElapsed < SafeZoneBannerFadeIn + SafeZoneBannerHold)
                    alpha = 1f;
                else
                    alpha = 1f - Mathf.Clamp01((_safeZoneBannerElapsed - SafeZoneBannerFadeIn - SafeZoneBannerHold) / SafeZoneBannerFadeOut);

                bannerVisibleNow = alpha > 0.01f;
                if (!_safeZoneBanner.activeSelf && bannerVisibleNow) _safeZoneBanner.SetActive(true);
                if (_safeZoneBannerGroup != null) _safeZoneBannerGroup.alpha = alpha;
                if (!bannerVisibleNow && _safeZoneBanner.activeSelf) _safeZoneBanner.SetActive(false);
            }
            else if (_safeZoneBanner.activeSelf)
            {
                _safeZoneBanner.SetActive(false);
            }
        }

        // อัปเดตแถบไอคอนบัฟสด (Blade Oil / Parry Counter / Guard) และจัดตำแหน่ง Toast ให้เรียงต่อลงมาไม่ทับกัน
        int activeBuffCount = UpdateActiveBuffBar(bannerVisibleNow);
        if (_toastRect != null)
        {
            float baseBelowCard = bannerVisibleNow ? (_hasGoldSafeBanner ? -268f : -224f) : -186f;
            float targetToastY = activeBuffCount > 0 ? baseBelowCard - 50f : baseBelowCard;
            if (!Mathf.Approximately(_toastRect.anchoredPosition.y, targetToastY))
                _toastRect.anchoredPosition = new Vector2(-18f, targetToastY);
        }

        if (_readinessDot != null && _readinessText != null)
        {
            int readinessState = _combat.IsDead ? 0
                : (inSafeZone ? 1
                : (!_combat.IsWeaponDrawn ? 2
                : (inCombat ? 3 : 4)));

            if (readinessState == 1)
            {
                float pulse = 0.75f + Mathf.Sin(Time.unscaledTime * 3.5f) * 0.25f;
                _readinessDot.color = new Color(0.18f, 0.95f, 0.65f, pulse);
            }
            else if (readinessState == 3)
            {
                float pulse = 0.7f + Mathf.Sin(Time.unscaledTime * 8f) * 0.3f;
                _readinessDot.color = new Color(1f, 0.25f, 0.18f, pulse);
            }

            if (readinessState != _lastReadinessState)
            {
                _lastReadinessState = readinessState;
                switch (readinessState)
                {
                    case 0:
                        _readinessDot.color = new Color(0.55f, 0.55f, 0.6f, 1f);
                        _readinessText.color = new Color(0.75f, 0.75f, 0.8f, 1f);
                        _readinessText.text = GameLocalization.T("DEFEATED", "พ่ายแพ้");
                        break;
                    case 1:
                        _readinessText.color = new Color(0.32f, 0.98f, 0.72f, 1f);
                        _readinessText.text = GameLocalization.T("SAFE ZONE", "เขตปลอดภัย");
                        break;
                    case 2:
                        _readinessDot.color = new Color(0.35f, 0.76f, 0.98f, 1f);
                        _readinessText.color = new Color(0.58f, 0.88f, 1f, 1f);
                        _readinessText.text = GameLocalization.T("EXPLORATION", "กำลังสำรวจ");
                        break;
                    case 3:
                        _readinessText.color = new Color(1f, 0.45f, 0.25f, 1f);
                        _readinessText.text = GameLocalization.T("IN COMBAT", "กำลังต่อสู้");
                        break;
                    default:
                        _readinessDot.color = new Color(0.22f, 0.92f, 0.48f, 1f);
                        _readinessText.color = new Color(0.42f, 0.96f, 0.68f, 1f);
                        _readinessText.text = GameLocalization.T("COMBAT READY", "พร้อมต่อสู้");
                        break;
                }
            }
            if (_safeZoneBannerText != null)
            {
                string wantSafe = GameLocalization.T("Safe Zone — Combat Disabled", "เขตปลอดภัย — งดการต่อสู้");
                if (!string.Equals(_safeZoneBannerText.text, wantSafe, System.StringComparison.Ordinal))
                    _safeZoneBannerText.text = wantSafe;
            }
        }

        // 3. อัปเดตหลอด HP, Stamina (พร้อม Damage/Drain Trail) และ EXP (Dirty Check ไม่สร้าง String ทิ้งทุกเฟรม)
        int curHp = _combat.NetworkHealth;
        int maxHp = Mathf.Max(1, _combat.MaxHealth);
        float hpFrac = Mathf.Clamp01(curHp / (float)maxHp);
        UpdateDamageVignette(curHp, maxHp, hpFrac);

        float maxSta = Mathf.Max(1f, _combat.MaxStamina);
        float staFrac = Mathf.Clamp01(_combat.CurrentStamina / maxSta);

        if (!_trailsInitialized)
        {
            _trailsInitialized = true;
            _hpTrailFrac = hpFrac;
            _staTrailFrac = staFrac;
        }
        else
        {
            float udt = Time.unscaledDeltaTime;
            _hpTrailFrac = _hpTrailFrac > hpFrac
                ? Mathf.MoveTowards(_hpTrailFrac, hpFrac, udt * 0.55f)
                : hpFrac;
            _staTrailFrac = _staTrailFrac > staFrac
                ? Mathf.MoveTowards(_staTrailFrac, staFrac, udt * 0.85f)
                : staFrac;
        }

        if (_hpTrailFill != null)
            _hpTrailFill.rectTransform.anchorMax = new Vector2(_hpTrailFrac, 1f);
        if (_hpFill != null)
        {
            _hpFill.rectTransform.anchorMax = new Vector2(hpFrac, 1f);
            _hpFill.color = Color.Lerp(new Color(0.86f, 0.15f, 0.18f), new Color(0.20f, 0.84f, 0.36f), hpFrac);
        }
        if (_hpBorder != null)
        {
            if (!_combat.IsDead && hpFrac <= 0.25f)
            {
                float warn = 0.55f + Mathf.Sin(Time.unscaledTime * 8f) * 0.45f;
                _hpBorder.color = new Color(1.0f, 0.22f, 0.18f, warn);
            }
            else
            {
                _hpBorder.color = new Color(UITheme.BrushedGoldDark.r, UITheme.BrushedGoldDark.g, UITheme.BrushedGoldDark.b, 0.65f);
            }
        }
        if (_hpText != null && (curHp != _lastHp || maxHp != _lastMaxHp))
        {
            _lastHp = curHp;
            _lastMaxHp = maxHp;
            _hpText.text = $"HP   {curHp} / {maxHp}";
        }

        if (_staTrailFill != null)
            _staTrailFill.rectTransform.anchorMax = new Vector2(_staTrailFrac, 1f);
        if (_staFill != null)
        {
            _staFill.rectTransform.anchorMax = new Vector2(staFrac, 1f);
            _staFill.color = _combat.CurrentStamina <= 15f
                ? new Color(1.0f, 0.38f, 0.12f)
                : Color.Lerp(new Color(0.95f, 0.65f, 0.12f), UITheme.StaminaCyan, staFrac);
        }
        int curStaInt = Mathf.RoundToInt(_combat.CurrentStamina);
        int maxStaInt = Mathf.RoundToInt(maxSta);
        if (_staText != null && (curStaInt != _lastStaInt || maxStaInt != _lastMaxStaInt))
        {
            _lastStaInt = curStaInt;
            _lastMaxStaInt = maxStaInt;
            _staText.text = $"STA  {curStaInt} / {maxStaInt}";
        }

        // แสดงแถบ EXP เต็มพร้อมข้อความ MAX เมื่อตัวละครถึงเพดานเลเวลสูงสุด (Lv.30)
        if (isMaxLevel)
        {
            if (!_lastExpWasMax || _lastExp != int.MaxValue)
            {
                _lastExpWasMax = true;
                _lastExp = int.MaxValue;
                _lastNextExp = int.MaxValue;
                if (_expFill != null)
                {
                    _expFill.rectTransform.anchorMax = new Vector2(1f, 1f);
                    _expFill.color = new Color(0.62f, 0.44f, 0.08f, 1f);
                }
                if (_expText != null)
                {
                    _expText.color = Color.white;
                    _expText.text = $"EXP  MAX  (Lv.{PlayerCombat.MaxLevel})";
                }
            }
        }
        else
        {
            int curExp = _combat.NetworkExperience;
            int nextExp = Mathf.Max(1, _combat.ExpToNextLevel);
            if (_lastExpWasMax || curExp != _lastExp || nextExp != _lastNextExp)
            {
                _lastExpWasMax = false;
                _lastExp = curExp;
                _lastNextExp = nextExp;
                float expFrac = Mathf.Clamp01(curExp / (float)nextExp);
                if (_expFill != null)
                {
                    _expFill.rectTransform.anchorMax = new Vector2(expFrac, 1f);
                    _expFill.color = UITheme.BrushedGoldBright;
                }
                if (_expText != null)
                {
                    _expText.color = Color.white;
                    _expText.text = $"EXP  {curExp} / {nextExp}  ({Mathf.RoundToInt(expFrac * 100f)}%)";
                }
            }
        }

        if (_statAlertDiamond != null)
        {
            bool showStatGem = _combat.NetworkUnspentStatPoints > 0;
            if (_statAlertDiamond.activeSelf != showStatGem)
                _statAlertDiamond.SetActive(showStatGem);
        }

        if (_pointsNoticeText != null)
        {
            int noticeState;
            int arg1 = 0;
            int arg2 = 0;
            if (_combat.IsParryCounterReady) noticeState = 0;
            else if (_combat.NetworkUnspentStatPoints > 0) { noticeState = 1; arg1 = _combat.NetworkUnspentStatPoints; }
            else if (inSafeZone) noticeState = 2;
            else if (_combat.IsBlocking) noticeState = 3;
            else if (_combat.ActiveBuffDamageBonus > 0)
            {
                noticeState = 4;
                arg1 = _combat.ActiveBuffDamageBonus;
                arg2 = Mathf.RoundToInt(_combat.ActiveBuffRemainingSeconds);
            }
            else if (!_combat.IsWeaponDrawn) noticeState = 5;
            else noticeState = 6;

            int keyStamp = ((int)GameUserSettings.GetKey(GameKeyAction.DrawWeapon) << 8)
                | (int)GameUserSettings.GetKey(GameKeyAction.GuardParry);
            if (noticeState == 3 || noticeState == 5 || noticeState == 6)
                arg2 = keyStamp;

            if (noticeState != _lastNoticeState || arg1 != _lastNoticeArg1 || arg2 != _lastNoticeArg2 || _lastLanguage != GameLocalization.Current)
            {
                _lastLanguage = GameLocalization.Current;
                _lastReadinessState = -1;
                _lastNoticeState = noticeState;
                _lastNoticeArg1 = arg1;
                _lastNoticeArg2 = arg2;
                string kDraw = GameUserSettings.GetKeyLabel(GameKeyAction.DrawWeapon);
                string kGuard = GameUserSettings.GetKeyLabel(GameKeyAction.GuardParry);
                switch (noticeState)
                {
                    case 0:
                        _pointsNoticeText.text = GameLocalization.T("★ PARRY COUNTER READY!  Next Slash = Guaranteed CRIT!", "★ พร้อมสวนกลับปัดป้อง!  ฟันครั้งถัดไปติดคริติคอลแน่นอน!");
                        _pointsNoticeText.color = new Color(1f, 0.90f, 0.28f, 1f);
                        break;
                    case 1:
                        _pointsNoticeText.text = GameLocalization.Tf("★ {0} Stat Point(s) Available!  Press [I] to Upgrade", "★ มีแต้มสเตตัส {0} แต้ม!  กด [I] เพื่ออัปเกรด", arg1);
                        _pointsNoticeText.color = new Color(1f, 0.84f, 0.22f, 1f);
                        break;
                    case 2:
                        _pointsNoticeText.text = GameLocalization.T("Sanctuary Active • HP/STA safe & Combat Locked", "เขตปลอดภัย • ฟื้นฟูปลอดภัย งดการต่อสู้");
                        _pointsNoticeText.color = new Color(0.32f, 0.96f, 0.68f, 1f);
                        break;
                    case 3:
                        _pointsNoticeText.text = GameLocalization.Tf("GUARD ACTIVE [{0}] (75% Damage Reduction / Parry)", "กำลังตั้งการ์ด [{0}] (ลดดาเมจ 75% / ปัดป้อง)", kGuard);
                        _pointsNoticeText.color = new Color(0.32f, 0.88f, 1f, 1f);
                        break;
                    case 4:
                        _pointsNoticeText.text = GameLocalization.Tf("BLADE BUFF: +{0} ATK ({1}s)", "บัฟคมดาบ: โจมตี +{0} ({1}วิ)", arg1, arg2);
                        _pointsNoticeText.color = new Color(0.35f, 0.95f, 0.72f, 1f);
                        break;
                    case 5:
                        _pointsNoticeText.text = GameLocalization.Tf("Explore • [Space] Jump | [{0}] Draw Weapon | [M] Map", "สำรวจ • [Space] กระโดด | [{0}] ชักอาวุธ | [M] แผนที่", kDraw);
                        _pointsNoticeText.color = new Color(0.62f, 0.88f, 1f, 0.98f);
                        break;
                    default:
                        _pointsNoticeText.text = GameLocalization.Tf("[Space] Jump | [{0}] Guard | [MMB] Lock | [{1}] Sheathe", "[Space] กระโดด | [{0}] ป้องกัน | [คลิกกลาง] ล็อกเป้า | [{1}] เก็บอาวุธ", kGuard, kDraw);
                        _pointsNoticeText.color = new Color(0.76f, 0.80f, 0.88f, 0.95f);
                        break;
                }
            }
        }

        // 4. อัปเดตแบนเนอร์นับถอยหลังเวลาบอสเกิดใหม่ (ซ่อนอัตโนมัติหาก BossHudUI กำลังแสดงอยู่ตรง Top-Center เพื่อไม่ให้ทับกัน)
        bool bossHudActive = BossHudUI.Instance != null && BossHudUI.Instance.IsVisible;
        bool showBoss = false;
        string bossBannerText = null;
        if (!bossHudActive)
        {
            var spawner = SandboxWorldSpawner.Instance;
            showBoss = spawner != null && spawner.ShouldShowBossRespawnBanner;
            bossBannerText = showBoss ? spawner.GetBossRespawnCountdownText() : null;
            if (!showBoss && MonsterSpawnZone.TryGetNearbyRespawningBossBanner(_combat.transform.position, out string zoneBossBanner))
            {
                showBoss = true;
                bossBannerText = zoneBossBanner;
            }
        }

        if (_bossBanner != null)
        {
            if (_bossBanner.activeSelf != showBoss)
                _bossBanner.SetActive(showBoss);

            if (showBoss && _bossBannerText != null && !string.IsNullOrEmpty(bossBannerText))
            {
                string localizedBossBanner = GameLocalization.IsThai
                    ? bossBannerText.Replace("respawns in", "จะเกิดใหม่ใน").Replace("Boss ", "บอส ")
                    : bossBannerText;
                if (!string.Equals(localizedBossBanner, _lastBossBannerText, System.StringComparison.Ordinal))
                {
                    _lastBossBannerText = localizedBossBanner;
                    _bossBannerText.text = localizedBossBanner;
                }
            }
        }
    }

    private int UpdateActiveBuffBar(bool inSafeZone)
    {
        if (_buffBarRoot == null || _combat == null) return 0;

        int slot = 0;
        if (!_combat.IsDead)
        {
            int langMask = GameLocalization.IsThai ? (1 << 30) : 0;

            // 1. บัฟน้ำมันดาบ (Blade Oil +ATK พร้อมเวลานับถอยหลังแยกชัดเจน ไม่โดน Stat Point ทับ)
            int atkBonus = _combat.ActiveBuffDamageBonus;
            if (atkBonus > 0 && slot < _buffSlots.Length)
            {
                int sec = Mathf.CeilToInt(_combat.ActiveBuffRemainingSeconds);
                SetBuffSlot(slot++, key: 1, value: langMask | (atkBonus << 16) | sec,
                    icon: GrimoireTheme.GetIconBuffAtk(),
                    borderColor: new Color(0.95f, 0.36f, 0.24f, 1f),
                    title: GameLocalization.Tf("+{0} ATK", "โจมตี +{0}", atkBonus),
                    timer: GameLocalization.Tf("{0}s", "{0}วิ", sec),
                    timerColor: new Color(1f, 0.84f, 0.34f, 1f));
            }

            // 2. สถานะ Counter Crit พร้อมฟันสวน (หลัง Perfect Parry)
            if (_combat.IsParryCounterReady && slot < _buffSlots.Length)
            {
                SetBuffSlot(slot++, key: 2, value: langMask | 1,
                    icon: GrimoireTheme.GetIconBuffAtk(),
                    borderColor: GrimoireTheme.BrassGoldBright,
                    title: GameLocalization.T("PARRY CRIT", "สวนคริติคอล"),
                    timer: GameLocalization.T("NEXT HIT", "ฟันครั้งถัดไป"),
                    timerColor: new Color(1f, 0.92f, 0.35f, 1f));
            }

            // 3. สถานะตั้งการ์ดบล็อก ([F])
            if (_combat.IsBlocking && slot < _buffSlots.Length)
            {
                SetBuffSlot(slot++, key: 3, value: langMask | 1,
                    icon: GrimoireTheme.GetIconBuffDef(),
                    borderColor: new Color(0.32f, 0.86f, 1f, 1f),
                    title: GameLocalization.T("GUARD", "ตั้งการ์ด"),
                    timer: GameLocalization.T("-75% DMG", "ลดดาเมจ 75%"),
                    timerColor: new Color(0.45f, 0.92f, 1f, 1f));
            }
        }

        for (int i = slot; i < _buffSlots.Length; i++)
        {
            if (_buffSlots[i].root != null && _buffSlots[i].root.activeSelf)
                _buffSlots[i].root.SetActive(false);
            _buffSlots[i].lastKey = -1;
        }

        bool anyBuff = slot > 0;
        if (_buffBarRoot.gameObject.activeSelf != anyBuff)
            _buffBarRoot.gameObject.SetActive(anyBuff);

        if (anyBuff)
        {
            float targetY = inSafeZone ? (_hasGoldSafeBanner ? -268f : -224f) : -186f;
            if (!Mathf.Approximately(_buffBarRoot.anchoredPosition.y, targetY))
                _buffBarRoot.anchoredPosition = new Vector2(-18f, targetY);
        }

        _lastActiveBuffCount = slot;
        return slot;
    }

    private void SetBuffSlot(int idx, int key, int value, Sprite icon, Color borderColor, string title, string timer, Color timerColor)
    {
        ref BuffSlotUI b = ref _buffSlots[idx];
        if (b.root == null) return;
        if (!b.root.activeSelf) b.root.SetActive(true);
        if (b.lastKey == key && b.lastValue == value) return;

        b.lastKey = key;
        b.lastValue = value;
        if (b.border != null) b.border.color = borderColor;
        if (b.icon != null)
        {
            b.icon.sprite = icon != null ? icon : HudIcons.GetSprite("sword");
            b.icon.color = Color.white;
        }
        if (b.titleText != null) b.titleText.text = title;
        if (b.timerText != null)
        {
            b.timerText.text = timer;
            b.timerText.color = timerColor;
        }
    }

    private void UpdateDamageVignette(int curHp, int maxHp, float hpFrac)
    {
        if (_vignetteImage == null || _combat == null) return;

        GameUserSettings.EnsureLoaded();
        if (!GameUserSettings.ShowLowHpVignette)
        {
            _lastVignetteHp = curHp;
            _hitFlashAlpha = 0f;
            if (_vignetteImage.gameObject.activeSelf)
                _vignetteImage.gameObject.SetActive(false);
            return;
        }

        // ตรวจจับการเสียเลือดเพื่อยิง Hit Flash ขอบจอแดงสั้นๆ (ไม่บังกลางจอ)
        if (_lastVignetteHp != int.MinValue && curHp < _lastVignetteHp && !_combat.IsDead)
        {
            float dmgRatio = (_lastVignetteHp - curHp) / (float)Mathf.Max(1, maxHp);
            _hitFlashAlpha = Mathf.Max(_hitFlashAlpha, Mathf.Clamp(0.28f + dmgRatio * 0.55f, 0.28f, 0.68f));
        }
        _lastVignetteHp = curHp;

        if (_hitFlashAlpha > 0f)
            _hitFlashAlpha = Mathf.Max(0f, _hitFlashAlpha - Time.unscaledDeltaTime * 2.6f);

        float lowHpAlpha = 0f;
        if (!_combat.IsDead && hpFrac <= 0.28f)
        {
            float severity = 1f - Mathf.Clamp01(hpFrac / 0.28f);
            float pulse = 0.72f + Mathf.Sin(Time.unscaledTime * 5.8f) * 0.28f;
            lowHpAlpha = (0.16f + severity * 0.34f) * pulse;
        }

        float finalAlpha = _combat.IsDead ? 0f : Mathf.Clamp01(Mathf.Max(lowHpAlpha, _hitFlashAlpha));
        bool visible = finalAlpha > 0.008f;
        if (_vignetteImage.gameObject.activeSelf != visible)
            _vignetteImage.gameObject.SetActive(visible);
        if (visible)
            _vignetteImage.color = new Color(0.76f, 0.05f, 0.07f, finalAlpha);
    }

    // ------------------------------------------------------------------ ฟังก์ชันช่วยสร้าง uGUI

    private void CreateBarWithTrail(Transform parent, string name, float x, float y, float w, float h,
        Color bgColor, Color trailColor, Color fillColor, int fontSize,
        out Image borderImg, out Image trailImg, out Image fillImg, out Text label)
    {
        borderImg = MakeImage(parent, name + "_Border", new Color(UITheme.BrushedGoldDark.r, UITheme.BrushedGoldDark.g, UITheme.BrushedGoldDark.b, 0.65f));
        PlaceTopLeft(borderImg.rectTransform, x, y, w, h);

        var bg = MakeImage(borderImg.transform, name, bgColor);
        FillParentWithPadding(bg.rectTransform, 1.5f);

        trailImg = MakeImage(bg.transform, "Trail", trailColor);
        trailImg.sprite = UITheme.GetFillSprite();
        var trt = trailImg.rectTransform;
        trt.anchorMin = Vector2.zero;
        trt.anchorMax = Vector2.one;
        trt.offsetMin = Vector2.zero;
        trt.offsetMax = Vector2.zero;

        fillImg = MakeImage(bg.transform, "Fill", fillColor);
        fillImg.sprite = UITheme.GetFillSprite();
        var frt = fillImg.rectTransform;
        frt.anchorMin = Vector2.zero;
        frt.anchorMax = Vector2.one;
        frt.offsetMin = Vector2.zero;
        frt.offsetMax = Vector2.zero;

        label = MakeText(bg.transform, "Label", "", fontSize, FontStyle.Bold, TextAnchor.MiddleLeft,
            Color.white, Vector2.zero, Vector2.one, new Vector2(8f, 2f), new Vector2(-8f, 0f));
        UITheme.AddOutline(label.gameObject);
    }

    private void CreateBar(Transform parent, string name, float x, float y, float w, float h,
        Color bgColor, Color fillColor, int fontSize, out Image fillImg, out Text label)
    {
        var border = MakeImage(parent, name + "_Border", new Color(UITheme.BrushedGoldDark.r, UITheme.BrushedGoldDark.g, UITheme.BrushedGoldDark.b, 0.55f));
        PlaceTopLeft(border.rectTransform, x, y, w, h);

        var bg = MakeImage(border.transform, name, bgColor);
        FillParentWithPadding(bg.rectTransform, 1f);

        fillImg = MakeImage(bg.transform, "Fill", fillColor);
        fillImg.sprite = UITheme.GetFillSprite();
        var frt = fillImg.rectTransform;
        frt.anchorMin = Vector2.zero;
        frt.anchorMax = Vector2.one;
        frt.offsetMin = Vector2.zero;
        frt.offsetMax = Vector2.zero;

        label = MakeText(bg.transform, "Label", "", fontSize, FontStyle.Bold, TextAnchor.MiddleLeft,
            Color.white, Vector2.zero, Vector2.one, new Vector2(8f, 2f), new Vector2(-8f, 0f));
        UITheme.AddOutline(label.gameObject);
    }

    private static Image MakeImage(Transform parent, string name, Color color)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        go.transform.SetParent(parent, false);
        var img = go.GetComponent<Image>();
        img.color = color;
        img.raycastTarget = false;
        return img;
    }

    private Text MakeText(Transform parent, string name, string text, int size, FontStyle style,
        TextAnchor align, Color color, Vector2 anchorMin, Vector2 anchorMax, Vector2 anchoredOrOffsetMin, Vector2 sizeOrOffsetMax)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
        go.transform.SetParent(parent, false);
        var rt = (RectTransform)go.transform;
        rt.anchorMin = anchorMin;
        rt.anchorMax = anchorMax;
        if (anchorMin == anchorMax)
        {
            rt.pivot = anchorMin;
            rt.anchoredPosition = anchoredOrOffsetMin;
            rt.sizeDelta = sizeOrOffsetMax;
        }
        else
        {
            rt.offsetMin = anchoredOrOffsetMin;
            rt.offsetMax = sizeOrOffsetMax;
        }
        var t = go.GetComponent<Text>();
        t.font = _font;
        t.fontSize = size;
        t.fontStyle = style;
        t.alignment = align;
        t.color = color;
        t.text = text;
        t.raycastTarget = false;
        return t;
    }

    private static void PlaceTopLeft(RectTransform rt, float x, float y, float w, float h)
    {
        rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0f, 1f);
        rt.anchoredPosition = new Vector2(x, -y);
        rt.sizeDelta = new Vector2(w, h);
    }

    private static void FillParentWithPadding(RectTransform rt, float pad)
    {
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = new Vector2(pad, pad);
        rt.offsetMax = new Vector2(-pad, -pad);
    }
}
