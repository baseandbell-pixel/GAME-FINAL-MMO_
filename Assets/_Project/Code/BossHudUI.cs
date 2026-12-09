using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// แผงสถานะบอสกลางด้านบนหน้าจอ (Top-Center Boss HUD) และตารางอันดับดาเมจผู้มีส่วนร่วมด้านล่างขวาของหลอดเลือดบอส:
///   - แสดงอัตโนมัติเมื่อผู้เล่นอยู่ในลานบอส (Boss Arena) หรือกำลังต่อสู้กับบอส และซ่อนทันทีเมื่อออกจากลานหรือหลังบอสตาย
///   - แสดงป้ายชื่อบอสพร้อมไอคอนด้านซ้าย, ตัวเลขเลือด (CurrentHP / MaxHP), แถบ Cast Skill/Telegraph ของบอส,
///     หลอดเลือดสีแดงเข้มแบบแบ่งช่อง (Segmented Crimson Bar) พร้อมแถบเลือดลดตาม (Damage Trail),
///     และตาราง Damage Contribution เรียลไทม์มุมขวาล่างใต้หลอดเลือด (ชื่อผู้เล่น | ดาเมจ | %) ที่ซิงก์ระหว่าง Host และ Client
/// </summary>
[DisallowMultipleComponent]
public class BossHudUI : MonoBehaviour
{
    public static BossHudUI Instance { get; private set; }

    // จำนวนแถวสูงสุดของตารางอันดับผู้ทำดาเมจใส่บอส
    private const int MaxDamageRows = 8;
    private const float BarWidth = 840f;
    private const float BarHeight = 29f;

    // คุณสมบัติสำหรับให้สคริปต์อื่นและการทดสอบอัตโนมัติตรวจสอบสถานะ HUD
    public bool IsVisible => _root != null && _root.activeSelf;
    public EnemyNPC ActiveBossTarget => _currentBoss;
    public string DisplayedBossName => _bossNameText != null ? _bossNameText.text : string.Empty;
    public string DisplayedBossSubtitle => _bossSubtitleText != null ? _bossSubtitleText.text : string.Empty;
    public string DisplayedHpText => _hpValueText != null ? _hpValueText.text : string.Empty;
    public string DisplayedBadgeText => _rightBadgeText != null ? _rightBadgeText.text : string.Empty;
    public int VisibleDamageRowCount { get; private set; }

    private struct DamageRowUI
    {
        public GameObject root;
        public Image shareFill;
        public Image accentBar;
        public Text nameText;
        public Text statsText;
        // แคชค่าเดิมสำหรับ Zero-GC Dirty Check
        public bool initialized;
        public string lastName;
        public int lastDamage;
        public int lastPct;
        public bool lastIsTop;
        public bool lastIsLocal;
    }

    private PlayerCombat _localPlayer;
    private TargetLockSystem _targetLock;
    private EnemyNPC _currentBoss;
    private Font _font;

    // องค์ประกอบ uGUI ของ Top-Center Boss HUD
    private GameObject _root;
    private Image _badgeRingImage;
    private Color _activeBossAccent = new Color(0.86f, 0.24f, 0.18f, 1f);
    private Color _activeCastColor = new Color(0.95f, 0.28f, 0.16f, 0.95f);
    private Text _bossSubtitleText;
    private Text _bossNameText;
    private Text _hpValueText;
    private Text _rightBadgeText;
    private Image _hpFill;
    private Image _hpTrailFill;
    private float _displayedTrailFrac = 1f;
    private GameObject _poiseRoot;
    private Image _poiseFill;
    private Text _poiseLabelText;
    private Text _aggroTargetText;
    private string _lastAggroSummary;
    private int _lastDiffTier = -1;
    private MonsterEnemyNPC.MythicAffixKind _lastMythicAffix = MonsterEnemyNPC.MythicAffixKind.None;
    private bool _lastPhase2;

    // แคชค่าเดิมสำหรับ Zero-GC Dirty Check
    private string _lastBossName;
    private int _lastScaledLevel = -1;
    private int _lastCoopMult = -1;
    private bool _lastStaggered;
    private bool _lastRegen;
    private int _lastResetSec = -1;
    private int _lastCurHp = -1;
    private int _lastMaxHp = -1;
    private string _lastCastName;
    private int _lastCastTenths = -1;

    // แถบแสดงท่าโจมตีพิเศษ (Telegraph / Skill Cast Bar) เหนือหลอดเลือดบอส
    private GameObject _castRoot;
    private Image _castFill;
    private Text _castLabelText;

    // ป้ายดีบัฟเกราะแตก Sundered (+15% DMG จากสกิล [X] Aurelia) ใต้ปลายซ้ายของหลอดเลือดบอส
    private GameObject _sunderedRoot;
    private Text _sunderedText;
    private int _lastSunderSec = -1;

    // ตารางอันดับผู้ทำดาเมจด้านขวาล่างใต้หลอดเลือดบอส
    private GameObject _damagePanel;
    private readonly DamageRowUI[] _damageRows = new DamageRowUI[MaxDamageRows];

    // แถบย่อยสำหรับลานบอสหลายตัวพร้อมกัน (เช่น The Unknown Trio / 3Demon Trio) ด้านซ้ายล่างใต้หลอดบอสหลัก
    private const int MaxTrioRows = 3;
    private GameObject _trioPanel;
    private readonly TrioBossRowUI[] _trioRows = new TrioBossRowUI[MaxTrioRows];
    private readonly List<EnemyNPC> _nearbyBossBuffer = new List<EnemyNPC>(6);

    private struct TrioBossRowUI
    {
        public GameObject root;
        public Image border;
        public Image hpFill;
        public Text nameText;
        public Text hpPctText;
    }

    /// <summary>
    /// สร้างหรือคืนค่าอินสแตนซ์ของ BossHudUI สำหรับผู้เล่น Local
    /// </summary>
    public static BossHudUI EnsureFor(PlayerCombat combat)
    {
        if (combat == null || !combat.IsLocallyControlled) return null;
        if (Instance != null) return Instance;
        return combat.gameObject.AddComponent<BossHudUI>();
    }

    /// <summary>
    /// ตรวจสอบว่า BossHudUI กำลังแสดงผลให้กับบอสตัวที่ระบุอยู่หรือไม่ (ใช้ปิด OnGUI หลอดเลือดบนหัวบอสไม่ให้ซ้อนทับ)
    /// </summary>
    public static bool IsDisplayingBoss(EnemyNPC boss)
    {
        return Instance != null && Instance.IsVisible && Instance._currentBoss == boss;
    }

    /// <summary>
    /// คืนข้อความแถวอันดับดาเมจที่ระบุ (0..MaxDamageRows-1) เพื่อใช้ตรวจสอบใน Play Mode Verification
    /// </summary>
    public string GetDamageRowSummary(int index)
    {
        if (index < 0 || index >= _damageRows.Length || _damageRows[index].root == null || !_damageRows[index].root.activeSelf)
            return string.Empty;
        return $"{_damageRows[index].nameText.text}: {_damageRows[index].statsText.text}";
    }

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(this);
            return;
        }
        Instance = this;
        _localPlayer = GetComponent<PlayerCombat>();
        _targetLock = GetComponent<TargetLockSystem>();
        _font = UITheme.GetFont();
        BuildUI();
    }

    private void OnDestroy()
    {
        GameLocalization.LanguageChanged -= OnLanguageChanged;
        if (Instance == this) Instance = null;
    }

    /// <summary>
    /// สร้างโครงสร้าง uGUI ของ Top-Center Boss Health Bar และตาราง Damage Meter ให้ตรงกับภาพอ้างอิง
    /// </summary>
    private void BuildUI()
    {
        var canvasGo = new GameObject("BossHudCanvas");
        canvasGo.transform.SetParent(transform, false);
        var canvas = canvasGo.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = UISortOrder.BossHud;

        var scaler = canvasGo.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;
        UITheme.RegisterHudScaler(scaler);

        // กรอบหลักยึดกลางด้านบนหน้าจอ (Top-Center)
        var rootGo = new GameObject("BossHudRoot", typeof(RectTransform));
        rootGo.transform.SetParent(canvasGo.transform, false);
        _root = rootGo;
        var rootRt = (RectTransform)rootGo.transform;
        rootRt.anchorMin = rootRt.anchorMax = rootRt.pivot = new Vector2(0.5f, 1f);
        rootRt.anchoredPosition = new Vector2(0f, -14f);
        rootRt.sizeDelta = new Vector2(BarWidth, 390f);

        // ============================================================
        // 1. ป้ายหัวเรื่องบอสตรงกลางด้านบน (กระชับสมส่วน 324x52 ไม่เหลือที่ว่างด้านขวาโล่งเกิน และพ้นปลายปีกโล่ด้านล่าง 12px)
        // ============================================================
        Sprite headerPlaque = GrimoireTheme.GetTooltipDarkSprite();
        var headerBorder = MakeImage(rootRt, "BossHeaderBorder", headerPlaque != null ? Color.white : GrimoireTheme.BrassGold);
        if (headerPlaque != null)
            GrimoireTheme.ApplySliced(headerBorder, headerPlaque, new Color(0.95f, 0.90f, 0.84f, 0.96f));
        else
            UITheme.ApplySlicedStyle(headerBorder, GrimoireTheme.BrassGold);
        UITheme.AddShadow(headerBorder.gameObject, 2.5f);
        var hbrt = headerBorder.rectTransform;
        hbrt.anchorMin = hbrt.anchorMax = hbrt.pivot = new Vector2(0.5f, 1f);
        hbrt.anchoredPosition = new Vector2(0f, 0f);
        hbrt.sizeDelta = new Vector2(324f, 52f);

        var headerInner = MakeImage(hbrt, "BossHeaderBg", headerPlaque != null ? new Color(0.10f, 0.06f, 0.05f, 0.45f) : new Color(0.09f, 0.06f, 0.05f, 0.94f));
        UITheme.ApplySlicedStyle(headerInner, headerInner.color);
        FillWithPadding(headerInner.rectTransform, headerPlaque != null ? 5f : 2f);

        // วงกลมไอคอนบอสด้านซ้ายของป้ายหัวเรื่อง
        var badgeRing = MakeImage(headerInner.transform, "BossBadgeRing", new Color(0.86f, 0.24f, 0.18f, 1f));
        _badgeRingImage = badgeRing;
        badgeRing.sprite = HudIcons.GetSprite("circle");
        PlaceTopLeft(badgeRing.rectTransform, 12f, 2f, 38f, 38f);

        var badgeInner = MakeImage(badgeRing.transform, "BossBadgeInner", new Color(0.10f, 0.05f, 0.07f, 1f));
        badgeInner.sprite = HudIcons.GetSprite("circle");
        FillWithPadding(badgeInner.rectTransform, 3f);

        var badgeIcon = MakeImage(badgeInner.transform, "BossIcon", Color.white);
        Sprite bossIconSp = GrimoireTheme.GetPinBoss();
        badgeIcon.sprite = bossIconSp != null ? bossIconSp : HudIcons.GetSprite("boss");
        if (bossIconSp == null) badgeIcon.color = new Color(1f, 0.84f, 0.34f, 1f);
        badgeIcon.preserveAspect = true;
        FillWithPadding(badgeIcon.rectTransform, 3f);

        // คำโปรยด้านบน (เช่น "Lv.5 World Boss  •  2x Co-op")
        _bossSubtitleText = MakeText(headerInner.transform, "BossSubtitle", "Lv.5 World Boss", 12, FontStyle.Bold,
            TextAnchor.MiddleCenter, GrimoireTheme.BrassGoldBright);
        PlaceTopLeft(_bossSubtitleText.rectTransform, 54f, 1f, 246f, 17f);
        _bossSubtitleText.horizontalOverflow = HorizontalWrapMode.Overflow;
        UITheme.AddShadow(_bossSubtitleText.gameObject, 1.2f);

        // ชื่อบอสหลักจัดกึ่งกลางสมดุลในกรอบ
        _bossNameText = MakeText(headerInner.transform, "BossName", "Sovereign Golem", 20, FontStyle.Bold,
            TextAnchor.MiddleCenter, GrimoireTheme.WaxSealText);
        PlaceTopLeft(_bossNameText.rectTransform, 54f, 17f, 246f, 25f);
        _bossNameText.horizontalOverflow = HorizontalWrapMode.Overflow;
        UITheme.AddShadow(_bossNameText.gameObject, 1.5f);

        // ============================================================
        // 2. แถวข้อมูลเหนือหลอดเลือด: [ซ้าย: HP Pill] (เว้นตรงกลางให้โล่ติดปีก) [ขวา: Boss Chest Badge]
        // วางที่ y=-66..-90 พ้นขอบเหล็กบนของหลอดบอส (y=-94) ไม่จมซ้อนขอบกรอบอีกต่อไป
        // ============================================================
        Sprite woodBarSp = GrimoireTheme.GetBtnWoodNormal();
        var hpPill = MakeImage(rootRt, "HpReadoutPill", woodBarSp != null ? Color.white : new Color(0.12f, 0.08f, 0.06f, 0.88f));
        if (woodBarSp != null)
            GrimoireTheme.ApplySliced(hpPill, woodBarSp, new Color(0.92f, 0.88f, 0.84f, 0.96f));
        else
            UITheme.ApplySlicedStyle(hpPill, new Color(0.12f, 0.08f, 0.06f, 0.88f));
        PlaceTopLeft(hpPill.rectTransform, 58f, 66f, 188f, 24f);

        _hpValueText = MakeText(hpPill.transform, "HpValueText", "1,630 / 1,630", 13, FontStyle.Bold,
            TextAnchor.MiddleCenter, GrimoireTheme.WaxSealText);
        FillWithPadding(_hpValueText.rectTransform, 4f);
        _hpValueText.horizontalOverflow = HorizontalWrapMode.Overflow;
        UITheme.AddOutline(_hpValueText.gameObject);

        // ป้ายขวาบนเหนือหลอดเลือด (เช่น "Boss Reward Chest" หรือ "Co-op 2x • Boss Chest")
        var rightBadge = MakeImage(rootRt, "BossRightBadge", woodBarSp != null ? Color.white : new Color(0.12f, 0.08f, 0.06f, 0.88f));
        if (woodBarSp != null)
            GrimoireTheme.ApplySliced(rightBadge, woodBarSp, new Color(0.92f, 0.88f, 0.84f, 0.96f));
        else
            UITheme.ApplySlicedStyle(rightBadge, new Color(0.12f, 0.08f, 0.06f, 0.88f));
        var rbrt = rightBadge.rectTransform;
        rbrt.anchorMin = rbrt.anchorMax = rbrt.pivot = new Vector2(1f, 1f);
        rbrt.anchoredPosition = new Vector2(-58f, -66f);
        rbrt.sizeDelta = new Vector2(214f, 24f);

        var chestIcon = MakeImage(rbrt, "ChestIcon", Color.white);
        Sprite chestSp = GrimoireTheme.GetRpgIcon("Icon_TreasureChest");
        chestIcon.sprite = chestSp != null ? chestSp : HudIcons.GetSprite("chest");
        if (chestSp == null) chestIcon.color = new Color(1f, 0.84f, 0.30f, 1f);
        chestIcon.preserveAspect = true;
        PlaceTopRight(chestIcon.rectTransform, 10f, 3f, 18f, 18f);

        _rightBadgeText = MakeText(rbrt, "RightBadgeText", "Boss Reward Chest", 12, FontStyle.Bold,
            TextAnchor.MiddleRight, GrimoireTheme.BrassGoldBright);
        _rightBadgeText.rectTransform.anchorMin = Vector2.zero;
        _rightBadgeText.rectTransform.anchorMax = Vector2.one;
        _rightBadgeText.rectTransform.offsetMin = new Vector2(8f, 0f);
        _rightBadgeText.rectTransform.offsetMax = new Vector2(-34f, 0f);
        _rightBadgeText.horizontalOverflow = HorizontalWrapMode.Overflow;
        UITheme.AddOutline(_rightBadgeText.gameObject);

        // ============================================================
        // 3. หลอดเลือดบอสสีแดงเข้มสวมกรอบเหล็กติดปีก (Grimoire_BossBarFrame 840x112 วางที่ y=-64 พ้นกล่องชื่อ 12px!)
        // ============================================================
        Sprite bossFrameSp = GrimoireTheme.GetBossBarFrameSprite();
        bool hasBossFrame = bossFrameSp != null;
        float trackW = hasBossFrame ? 740f : 760f;
        float trackH = hasBossFrame ? 29f : 20f;
        float trackY = hasBossFrame ? 116f : 104f;

        var barTrack = MakeImage(rootRt, "BossHpTrack", new Color(0.11f, 0.03f, 0.04f, 0.96f));
        var trackRt = barTrack.rectTransform;
        trackRt.anchorMin = trackRt.anchorMax = trackRt.pivot = new Vector2(0.5f, 1f);
        trackRt.anchoredPosition = new Vector2(0f, -trackY);
        trackRt.sizeDelta = new Vector2(trackW, trackH);

        // แถบเลือดลดตาม (Damage Trail สีส้มทอง) เพื่อความรู้สึกทรงพลังตอนทำดาเมจหนัก
        _hpTrailFill = MakeImage(trackRt, "HpTrailFill", new Color(0.98f, 0.62f, 0.22f, 0.92f));
        _hpTrailFill.sprite = UITheme.GetFillSprite();
        _hpTrailFill.rectTransform.anchorMin = Vector2.zero;
        _hpTrailFill.rectTransform.anchorMax = Vector2.one;
        _hpTrailFill.rectTransform.offsetMin = Vector2.zero;
        _hpTrailFill.rectTransform.offsetMax = Vector2.zero;

        // แถบเลือดบอสหลักสีแดงเข้ม (Crimson)
        _hpFill = MakeImage(trackRt, "HpFill", new Color(0.84f, 0.10f, 0.14f, 1f));
        _hpFill.sprite = UITheme.GetFillSprite();
        _hpFill.rectTransform.anchorMin = Vector2.zero;
        _hpFill.rectTransform.anchorMax = Vector2.one;
        _hpFill.rectTransform.offsetMin = Vector2.zero;
        _hpFill.rectTransform.offsetMax = Vector2.zero;

        // แถบเกจ Poise / Posture สีเหลืองทองใต้หลอดเลือดบอสพร้อมป้ายขนาดจิ๋ว (บอกผู้เล่นว่าอีกกี่ฮิตบอสจะล้ม Stagger!)
        var poiseTrack = MakeImage(rootRt, "BossPoiseTrack", new Color(0.08f, 0.06f, 0.04f, 0.92f));
        _poiseRoot = poiseTrack.gameObject;
        var poiseRt = poiseTrack.rectTransform;
        poiseRt.anchorMin = poiseRt.anchorMax = poiseRt.pivot = new Vector2(0.5f, 1f);
        poiseRt.anchoredPosition = new Vector2(0f, -(trackY + trackH + 4f));
        poiseRt.sizeDelta = new Vector2(540f, 10f);

        _poiseFill = MakeImage(poiseRt, "PoiseFill", new Color(1.0f, 0.82f, 0.22f, 0.96f));
        _poiseFill.sprite = UITheme.GetFillSprite();
        _poiseFill.rectTransform.anchorMin = Vector2.zero;
        _poiseFill.rectTransform.anchorMax = Vector2.one;
        _poiseFill.rectTransform.offsetMin = new Vector2(1f, 1f);
        _poiseFill.rectTransform.offsetMax = new Vector2(-1f, -1f);

        _poiseLabelText = MakeText(poiseRt, "PoiseLbl", GameLocalization.T("POISE", "ค่าทรงตัว"), 8, FontStyle.Bold, TextAnchor.MiddleCenter, new Color(1f, 0.96f, 0.82f, 0.92f));
        FillWithPadding(_poiseLabelText.rectTransform, 0f);
        UITheme.AddOutline(_poiseLabelText.gameObject, new Color(0.05f, 0.03f, 0.02f, 0.95f), 0.9f);
        _poiseRoot.SetActive(false);

        // ป้ายแสดงเป้าหมายที่บอสกำลังเล็ง (Boss Aggro Target HUD - ต่อยอด 2)
        _aggroTargetText = MakeText(rootRt, "BossAggroTarget", string.Empty, 12, FontStyle.Bold, TextAnchor.MiddleCenter, new Color(1f, 0.88f, 0.62f, 0.95f));
        var aggroRt = _aggroTargetText.rectTransform;
        aggroRt.anchorMin = aggroRt.anchorMax = aggroRt.pivot = new Vector2(0.5f, 1f);
        aggroRt.anchoredPosition = new Vector2(0f, -(trackY + trackH + 17f));
        aggroRt.sizeDelta = new Vector2(540f, 18f);
        UITheme.AddOutline(_aggroTargetText.gameObject, new Color(0.06f, 0.02f, 0.02f, 0.96f), 1.1f);
        _aggroTargetText.gameObject.SetActive(false);

        // เส้นแบ่งหลอดเลือด 5 ส่วน (4 ขีด) เพื่ออ่าน % เลือดได้ง่าย
        const int segments = 5;
        for (int s = 1; s < segments; s++)
        {
            float anchorX = s / (float)segments;
            var tick = MakeImage(trackRt, $"SegTick_{s}", new Color(0.05f, 0.02f, 0.03f, 0.72f));
            var trt = tick.rectTransform;
            trt.anchorMin = new Vector2(anchorX, 0f);
            trt.anchorMax = new Vector2(anchorX, 1f);
            trt.pivot = new Vector2(0.5f, 0.5f);
            trt.anchoredPosition = Vector2.zero;
            trt.sizeDelta = new Vector2(2f, 0f);
        }

        if (hasBossFrame)
        {
            // กรอบเหล็กทองเหลืองพร้อมโล่ติดปีกสวมทับพอดีรอบช่องหลอดเลือด (745x99 -> 840x112, พ้นกล่องชื่อ 12px)
            var frameOverlay = MakeImage(rootRt, "BossBarFrameOverlay", Color.white);
            frameOverlay.sprite = bossFrameSp;
            frameOverlay.type = Image.Type.Simple;
            frameOverlay.preserveAspect = false;
            UITheme.AddShadow(frameOverlay.gameObject, 2.5f);
            var frt = frameOverlay.rectTransform;
            frt.anchorMin = frt.anchorMax = frt.pivot = new Vector2(0.5f, 1f);
            frt.anchoredPosition = new Vector2(0f, -64f);
            frt.sizeDelta = new Vector2(840f, 112f);
        }

        // แถบ Cast Skill / Telegraph และสถานะ STAGGERED ตรงกลางใต้หลอดเลือดบอส
        Sprite castFrameSp = GrimoireTheme.GetCastBarFrameSprite();
        var castBg = MakeImage(rootRt, "BossCastBarBg", castFrameSp != null ? Color.white : new Color(0.10f, 0.04f, 0.04f, 0.90f));
        if (castFrameSp != null)
            GrimoireTheme.ApplySliced(castBg, castFrameSp, Color.white);
        else
            UITheme.ApplySlicedStyle(castBg, new Color(0.10f, 0.04f, 0.04f, 0.90f));
        _castRoot = castBg.gameObject;
        var castRt = castBg.rectTransform;
        castRt.anchorMin = castRt.anchorMax = castRt.pivot = new Vector2(0.5f, 1f);
        castRt.anchoredPosition = new Vector2(0f, -156f);
        castRt.sizeDelta = new Vector2(290f, 26f);

        _castFill = MakeImage(castRt, "CastFill", new Color(0.95f, 0.28f, 0.16f, 0.95f));
        _castFill.sprite = UITheme.GetFillSprite();
        _castFill.rectTransform.anchorMin = Vector2.zero;
        _castFill.rectTransform.anchorMax = new Vector2(1f, 1f);
        _castFill.rectTransform.offsetMin = new Vector2(10f, 4f);
        _castFill.rectTransform.offsetMax = new Vector2(-10f, -4f);

        _castLabelText = MakeText(castRt, "CastLabel", "Heavy Cleave  0.5s", 12, FontStyle.Bold,
            TextAnchor.MiddleCenter, Color.white);
        FillWithPadding(_castLabelText.rectTransform, 2f);
        UITheme.AddOutline(_castLabelText.gameObject);
        _castRoot.SetActive(false);

        // ป้ายดีบัฟเกราะแตก Sundered (+15% DMG) ใต้ปลายซ้ายของหลอดเลือดบอส (ไม่ชน Cast Bar ตรงกลาง)
        var sundBg = MakeImage(rootRt, "BossSunderedPill", new Color(0.95f, 0.36f, 0.18f, 0.96f));
        UITheme.ApplySlicedStyle(sundBg, new Color(0.95f, 0.36f, 0.18f, 0.96f));
        UITheme.AddShadow(sundBg.gameObject, 2f);
        _sunderedRoot = sundBg.gameObject;
        PlaceTopLeft(sundBg.rectTransform, 58f, 156f, 226f, 26f);

        var sundInner = MakeImage(sundBg.transform, "Inner", new Color(0.16f, 0.05f, 0.04f, 0.95f));
        UITheme.ApplySlicedStyle(sundInner, new Color(0.16f, 0.05f, 0.04f, 0.95f));
        FillWithPadding(sundInner.rectTransform, 1.5f);

        var sundIcon = MakeImage(sundInner.transform, "Icon", new Color(1f, 0.45f, 0.25f, 1f));
        Sprite defIcon = GrimoireTheme.GetIconBuffDef();
        sundIcon.sprite = defIcon != null ? defIcon : HudIcons.GetSprite("shield");
        sundIcon.preserveAspect = true;
        PlaceTopLeft(sundIcon.rectTransform, 5f, 2f, 18f, 18f);

        _sunderedText = MakeText(sundInner.transform, "SunderText", "SUNDERED +15% DMG (6s)", 11, FontStyle.Bold,
            TextAnchor.MiddleLeft, new Color(1f, 0.78f, 0.38f, 1f));
        _sunderedText.rectTransform.anchorMin = Vector2.zero;
        _sunderedText.rectTransform.anchorMax = Vector2.one;
        _sunderedText.rectTransform.offsetMin = new Vector2(27f, 0f);
        _sunderedText.rectTransform.offsetMax = new Vector2(-6f, 0f);
        _sunderedText.horizontalOverflow = HorizontalWrapMode.Overflow;
        UITheme.AddOutline(_sunderedText.gameObject);
        _sunderedRoot.SetActive(false);

        // ============================================================
        // 4. ตารางอันดับดาเมจผู้มีส่วนร่วม (Bottom-Right ใต้ปลายขวาของหลอดเลือดบอส — ธีมไม้/หนังเข้ม)
        // ============================================================
        var dmgPanelGo = new GameObject("DamageContributionPanel", typeof(RectTransform));
        dmgPanelGo.transform.SetParent(rootRt, false);
        _damagePanel = dmgPanelGo;
        var dprt = (RectTransform)dmgPanelGo.transform;
        dprt.anchorMin = dprt.anchorMax = dprt.pivot = new Vector2(1f, 1f);
        dprt.anchoredPosition = new Vector2(-12f, -158f);
        dprt.sizeDelta = new Vector2(262f, MaxDamageRows * 28f - 4f);

        for (int i = 0; i < MaxDamageRows; i++)
        {
            var rowBg = MakeImage(dprt, $"DamageRow_{i}", new Color(0.11f, 0.08f, 0.06f, 0.86f));
            UITheme.ApplySlicedStyle(rowBg, new Color(0.11f, 0.08f, 0.06f, 0.86f));
            var rrt = rowBg.rectTransform;
            rrt.anchorMin = rrt.anchorMax = rrt.pivot = new Vector2(1f, 1f);
            rrt.anchoredPosition = new Vector2(0f, -i * 28f);
            rrt.sizeDelta = new Vector2(262f, 24f);

            // แถบสีพื้นหลังบอกสัดส่วน % ดาเมจแบบโปร่งแสง
            var shareFill = MakeImage(rrt, "ShareFill", new Color(0.86f, 0.22f, 0.18f, 0.28f));
            shareFill.rectTransform.anchorMin = Vector2.zero;
            shareFill.rectTransform.anchorMax = new Vector2(0f, 1f);
            shareFill.rectTransform.offsetMin = new Vector2(2f, 2f);
            shareFill.rectTransform.offsetMax = new Vector2(-2f, -2f);

            // เส้นสีนำสายตาด้านซ้ายของแถว (สีทองสำหรับ Top DPS, สีฟ้าสำหรับ Local, สีเทาเงินสำหรับเพื่อนร่วมทีม)
            var accent = MakeImage(rrt, "Accent", UITheme.BrushedGoldBright);
            PlaceTopLeft(accent.rectTransform, 0f, 0f, 4f, 24f);

            // ชื่อผู้เล่นด้านซ้าย
            var nameTxt = MakeText(rrt, "PlayerName", "", 13, FontStyle.Bold, TextAnchor.MiddleLeft, UITheme.TextPrimary);
            nameTxt.rectTransform.anchorMin = Vector2.zero;
            nameTxt.rectTransform.anchorMax = Vector2.one;
            nameTxt.rectTransform.offsetMin = new Vector2(10f, 0f);
            nameTxt.rectTransform.offsetMax = new Vector2(-122f, 0f);
            UITheme.AddShadow(nameTxt.gameObject, 1.0f);

            // ดาเมจและเปอร์เซ็นต์ด้านขวา (เช่น "1,420 (68%)")
            var statTxt = MakeText(rrt, "DamageStats", "", 13, FontStyle.Bold, TextAnchor.MiddleRight, new Color(1f, 0.92f, 0.65f, 1f));
            statTxt.rectTransform.anchorMin = Vector2.zero;
            statTxt.rectTransform.anchorMax = Vector2.one;
            statTxt.rectTransform.offsetMin = new Vector2(126f, 0f);
            statTxt.rectTransform.offsetMax = new Vector2(-10f, 0f);
            statTxt.horizontalOverflow = HorizontalWrapMode.Overflow;
            UITheme.AddShadow(statTxt.gameObject, 1.0f);

            rowBg.gameObject.SetActive(false);
            _damageRows[i] = new DamageRowUI
            {
                root = rowBg.gameObject,
                shareFill = shareFill,
                accentBar = accent,
                nameText = nameTxt,
                statsText = statTxt
            };
        }

        // ============================================================
        // 5. แถบหลอดเลือดรวมสำหรับลานบอสหลายตัวพร้อมกัน (Bottom-Left ใต้ปลายซ้ายของหลอดบอสหลัก)
        // ============================================================
        var trioGo = new GameObject("MultiBossTrioPanel", typeof(RectTransform));
        trioGo.transform.SetParent(rootRt, false);
        _trioPanel = trioGo;
        var tprt = (RectTransform)trioGo.transform;
        tprt.anchorMin = tprt.anchorMax = tprt.pivot = new Vector2(0f, 1f);
        tprt.anchoredPosition = new Vector2(12f, -158f);
        tprt.sizeDelta = new Vector2(316f, MaxTrioRows * 28f);

        Sprite trioPlaque = GrimoireTheme.GetTooltipDarkSprite();
        for (int i = 0; i < MaxTrioRows; i++)
        {
            var rBg = MakeImage(tprt, $"TrioBossRow_{i}", new Color(0.08f, 0.07f, 0.10f, 0.88f));
            if (trioPlaque != null)
                GrimoireTheme.ApplySliced(rBg, trioPlaque, new Color(0.92f, 0.88f, 0.82f, 0.92f));
            else
                UITheme.ApplySlicedStyle(rBg, new Color(0.08f, 0.07f, 0.10f, 0.88f));
            var rrt = rBg.rectTransform;
            rrt.anchorMin = rrt.anchorMax = rrt.pivot = new Vector2(0f, 1f);
            rrt.anchoredPosition = new Vector2(0f, -i * 28f);
            rrt.sizeDelta = new Vector2(316f, 24f);

            var fill = MakeImage(rrt, "HpFill", new Color(0.26f, 0.78f, 1.0f, 0.42f));
            fill.rectTransform.anchorMin = Vector2.zero;
            fill.rectTransform.anchorMax = new Vector2(1f, 1f);
            fill.rectTransform.offsetMin = new Vector2(4f, 3f);
            fill.rectTransform.offsetMax = new Vector2(-4f, -3f);

            var nTxt = MakeText(rrt, "Name", "", 12, FontStyle.Bold, TextAnchor.MiddleLeft, UITheme.TextPrimary);
            nTxt.rectTransform.anchorMin = Vector2.zero;
            nTxt.rectTransform.anchorMax = Vector2.one;
            nTxt.rectTransform.offsetMin = new Vector2(10f, 0f);
            nTxt.rectTransform.offsetMax = new Vector2(-84f, 0f);
            GameLocalization.EnsureThaiVerticalSafe(nTxt);
            UITheme.AddShadow(nTxt.gameObject, 1.0f);

            var pTxt = MakeText(rrt, "Pct", "", 12, FontStyle.Bold, TextAnchor.MiddleRight, new Color(0.95f, 0.92f, 0.72f, 1f));
            pTxt.rectTransform.anchorMin = Vector2.zero;
            pTxt.rectTransform.anchorMax = Vector2.one;
            pTxt.rectTransform.offsetMin = new Vector2(220f, 0f);
            pTxt.rectTransform.offsetMax = new Vector2(-10f, 0f);
            GameLocalization.EnsureThaiVerticalSafe(pTxt);
            UITheme.AddShadow(pTxt.gameObject, 1.0f);

            rBg.gameObject.SetActive(false);
            _trioRows[i] = new TrioBossRowUI { root = rBg.gameObject, border = rBg, hpFill = fill, nameText = nTxt, hpPctText = pTxt };
        }
        _trioPanel.SetActive(false);

        _root.SetActive(false);
    }

    private void Update()
    {
        if (_localPlayer == null || !_localPlayer.IsSpawned)
        {
            SetHudVisible(false);
            return;
        }

        // ซ่อน Boss HUD ชั่วคราวเมื่อเปิดหน้าต่าง Modal (Inventory / World Map) เพื่อไม่ให้ซ้อนทับ UI
        if (GameplayInput.IsBlocked || _localPlayer.IsDead)
        {
            SetHudVisible(false);
            return;
        }

        EnemyNPC boss = ResolveVisibleBoss();
        if (boss == null)
        {
            _currentBoss = null;
            SetHudVisible(false);
            return;
        }

        if (_currentBoss != boss)
        {
            _currentBoss = boss;
            int maxInit = Mathf.Max(1, boss.ScaledMaxHealth);
            _displayedTrailFrac = Mathf.Clamp01(boss.CurrentHealth / (float)maxInit);
            InvalidateBossDirtyCaches();
            ApplyBossVisualTheme(boss);
        }

        SetHudVisible(true);
        RefreshBossHeaderAndHp(boss);
        RefreshBossPoiseBar(boss);
        RefreshBossCastBar(boss);
        RefreshDamageContributionList(boss);
        RefreshMultiBossTrioPanel(boss);
    }

    private void RefreshBossPoiseBar(EnemyNPC boss)
    {
        if (_poiseRoot == null || _poiseFill == null) return;
        var mNpc = boss as MonsterEnemyNPC;
        bool hasPoise = mNpc != null && mNpc.BossPoiseMax > 1f;
        if (_poiseRoot.activeSelf != hasPoise) _poiseRoot.SetActive(hasPoise);
        if (!hasPoise) return;

        float frac = Mathf.Clamp01(mNpc.BossPoiseCurrent / Mathf.Max(1f, mNpc.BossPoiseMax));
        _poiseFill.rectTransform.anchorMax = new Vector2(Mathf.Max(0.005f, frac), 1f);
        _poiseFill.color = frac <= 0.28f
            ? new Color(1.0f, 0.48f, 0.14f, 0.98f)
            : new Color(1.0f, 0.84f, 0.24f, 0.95f);
    }

    private readonly System.Collections.Generic.Dictionary<EnemyNPC, MonsterAnimatorBridge> _trioBridgeCache = new System.Collections.Generic.Dictionary<EnemyNPC, MonsterAnimatorBridge>(8);

    private void RefreshMultiBossTrioPanel(EnemyNPC activeBoss)
    {
        if (_trioPanel == null || _localPlayer == null) return;
        _nearbyBossBuffer.Clear();

        Vector3 pPos = _localPlayer.transform.position;
        pPos.y = 0f;
        for (int i = 0; i < EnemyNPC.All.Count; i++)
        {
            var e = EnemyNPC.All[i];
            if (e == null || !e.HasValidNetState || !e.IsBoss || !e.IsAlive) continue;
            Vector3 bPos = e.transform.position;
            bPos.y = 0f;
            if (Vector3.Distance(pPos, bPos) <= 68f)
                _nearbyBossBuffer.Add(e);
        }

        if (_nearbyBossBuffer.Count < 2)
        {
            if (_trioPanel.activeSelf) _trioPanel.SetActive(false);
            return;
        }

        if (!_trioPanel.activeSelf) _trioPanel.SetActive(true);
        // เลื่อนแผง Trio ลงหลบอัตโนมัติเมื่อป้ายเกราะแตก (_sunderedRoot) กำลังแสดงอยู่ ไม่ให้ซ้อนทับกัน!
        var tprt = (RectTransform)_trioPanel.transform;
        float wantTrioY = (_sunderedRoot != null && _sunderedRoot.activeSelf) ? -190f : -158f;
        if (!Mathf.Approximately(tprt.anchoredPosition.y, wantTrioY))
            tprt.anchoredPosition = new Vector2(12f, wantTrioY);

        _nearbyBossBuffer.Sort((a, b) => a.GetHashCode().CompareTo(b.GetHashCode()));

        for (int i = 0; i < MaxTrioRows; i++)
        {
            if (i >= _nearbyBossBuffer.Count)
            {
                if (_trioRows[i].root.activeSelf) _trioRows[i].root.SetActive(false);
                continue;
            }
            EnemyNPC b = _nearbyBossBuffer[i];
            bool isFocused = b == activeBoss;
            float frac = Mathf.Clamp01(b.CurrentHealth / (float)Mathf.Max(1, b.ScaledMaxHealth));
            int pct = Mathf.RoundToInt(frac * 100f);

            Color accent = new Color(0.28f, 0.82f, 1.0f, 1f);
            if (!_trioBridgeCache.TryGetValue(b, out MonsterAnimatorBridge br))
            {
                br = b.GetComponent<MonsterAnimatorBridge>();
                _trioBridgeCache[b] = br;
            }
            if (br != null && br.Config != null) accent = br.Config.bossHudAccentColor;
            var mNpc = b as MonsterEnemyNPC;
            bool p2 = mNpc != null && mNpc.IsEnragedNet;

            if (!_trioRows[i].root.activeSelf) _trioRows[i].root.SetActive(true);
            _trioRows[i].border.color = isFocused
                ? new Color(0.20f, 0.16f, 0.08f, 0.94f)
                : new Color(0.08f, 0.07f, 0.10f, 0.82f);
            _trioRows[i].hpFill.color = new Color(accent.r, accent.g, accent.b, isFocused ? 0.56f : 0.34f);
            _trioRows[i].hpFill.rectTransform.anchorMax = new Vector2(Mathf.Max(0.02f, frac), 1f);
            string wantName = (isFocused ? "▶ " : "") + FormatBossDisplayName(b) + (p2 ? " [P2]" : "");
            if (!string.Equals(_trioRows[i].nameText.text, wantName, System.StringComparison.Ordinal))
                _trioRows[i].nameText.text = wantName;
            _trioRows[i].nameText.color = isFocused ? GrimoireTheme.BrassGoldBright : UITheme.TextPrimary;
            string wantPct = $"{pct}%";
            if (!string.Equals(_trioRows[i].hpPctText.text, wantPct, System.StringComparison.Ordinal))
                _trioRows[i].hpPctText.text = wantPct;
        }
    }

    /// <summary>
    /// ค้นหาบอสที่ยังมีชีวิตอยู่และตรวจสอบว่าผู้เล่นอยู่ในลานบอสหรือกำลังปะทะกับบอสหรือไม่
    /// (รองรับการวางโซนบอสหลายจุดพร้อมกัน โดยเลือกบอสที่อยู่ใกล้ผู้เล่นที่สุดในระยะ 26 เมตร)
    /// </summary>
    private EnemyNPC ResolveVisibleBoss()
    {
        // 0. หากผู้เล่นกำลัง Lock-On บอสตัวใดอยู่ (สำคัญมากสำหรับบอส 3 ตัวพร้อมกันอย่าง The Unknown Trio) ให้โชว์หลอดบอสตัวนั้นทันที!
        if (_targetLock == null && _localPlayer != null)
            _targetLock = _localPlayer.GetComponent<TargetLockSystem>();
        if (_targetLock != null && _targetLock.CurrentTarget is EnemyNPC lockedBoss &&
            lockedBoss != null && lockedBoss.IsSpawned && lockedBoss.IsBoss && lockedBoss.IsAlive)
        {
            Vector3 pA = _localPlayer.transform.position;
            Vector3 pB = lockedBoss.transform.position;
            pA.y = 0f; pB.y = 0f;
            if (Vector3.Distance(pA, pB) <= 72f)
                return lockedBoss;
        }

        // 1. หากผู้เล่นอยู่ใน Boss Arena ของ SandboxWorldSpawner และบอสหลักยังมีชีวิต ให้แสดงบอสหลักทันที
        if (SandboxWorldSpawner.Instance != null && SandboxWorldSpawner.Instance.IsLocalPlayerInBossArena)
        {
            EnemyNPC arenaBoss = SandboxWorldSpawner.Instance.ActiveBoss;
            if (arenaBoss != null && arenaBoss.IsSpawned && arenaBoss.IsAlive)
                return arenaBoss;
        }

        // 2. ค้นหาบอสที่ยังมีชีวิตอยู่และอยู่ใกล้ผู้เล่นที่สุดภายในระยะ 65 เมตร (ครอบคลุมลานบอสขนาดใหญ่เช่น Corrupted Altar บน FinalTestv1)
        Vector3 playerPos = _localPlayer.transform.position;
        playerPos.y = 0f;

        EnemyNPC nearestBoss = null;
        float nearestDist = 65f;
        for (int i = 0; i < EnemyNPC.All.Count; i++)
        {
            var e = EnemyNPC.All[i];
            if (e == null || !e.HasValidNetState || !e.IsBoss || !e.IsAlive) continue;

            Vector3 bPos = e.transform.position;
            bPos.y = 0f;
            float dist = Vector3.Distance(playerPos, bPos);
            if (dist <= nearestDist)
            {
                nearestDist = dist;
                nearestBoss = e;
            }
        }

        return nearestBoss;
    }

    private void InvalidateBossDirtyCaches()
    {
        _lastBossName = null;
        _lastScaledLevel = -1;
        _lastCoopMult = -1;
        _lastResetSec = -1;
        _lastCurHp = -1;
        _lastMaxHp = -1;
        _lastCastName = null;
        _lastCastTenths = -1;
        _lastSunderSec = -1;
        GameLocalization.LanguageChanged -= OnLanguageChanged;
        GameLocalization.LanguageChanged += OnLanguageChanged;
        for (int i = 0; i < _damageRows.Length; i++)
        {
            _damageRows[i].initialized = false;
            _damageRows[i].lastName = null;
            _damageRows[i].lastDamage = -1;
            _damageRows[i].lastPct = -1;
        }
    }

    private void OnLanguageChanged()
    {
        _lastScaledLevel = -1;
        _lastSunderSec = -1;
        _lastCastName = null;
    }

    private void ApplyBossVisualTheme(EnemyNPC boss)
    {
        _activeBossAccent = new Color(0.86f, 0.24f, 0.18f, 1f);
        _activeCastColor = new Color(0.95f, 0.28f, 0.16f, 0.95f);

        if (boss != null)
        {
            var bridge = boss.GetComponent<MonsterAnimatorBridge>();
            if (bridge != null && bridge.Config != null)
            {
                _activeBossAccent = bridge.Config.bossHudAccentColor;
                Color skCol = bridge.Config.bossSkillVfxColor;
                _activeCastColor = new Color(skCol.r, skCol.g, skCol.b, 0.95f);
            }
        }

        if (_badgeRingImage != null)
            _badgeRingImage.color = _activeBossAccent;
        if (_hpFill != null)
            _hpFill.color = Color.Lerp(new Color(0.74f, 0.12f, 0.14f, 1f), _activeBossAccent, 0.55f);
    }

    private static string ResolveBossTitleText(EnemyNPC boss)
    {
        if (boss != null)
        {
            var bridge = boss.GetComponent<MonsterAnimatorBridge>();
            if (bridge != null && bridge.Config != null)
            {
                string en = bridge.Config.bossTitleEn;
                string th = bridge.Config.bossTitleTh;
                if (!string.IsNullOrWhiteSpace(en) || !string.IsNullOrWhiteSpace(th))
                {
                    return GameLocalization.T(
                        string.IsNullOrWhiteSpace(en) ? "World Boss" : en,
                        string.IsNullOrWhiteSpace(th) ? (string.IsNullOrWhiteSpace(en) ? "บอสโลก" : en) : th);
                }
            }
        }
        return GameLocalization.T("World Boss", "บอสโลก");
    }

    private void RefreshBossHeaderAndHp(EnemyNPC boss)
    {
        int curHp = Mathf.Max(0, boss.CurrentHealth);
        int maxHp = Mathf.Max(1, boss.ScaledMaxHealth);
        float hpFrac = Mathf.Clamp01(curHp / (float)maxHp);

        if (_displayedTrailFrac > hpFrac)
            _displayedTrailFrac = Mathf.MoveTowards(_displayedTrailFrac, hpFrac, Time.unscaledDeltaTime * 0.45f);
        else
            _displayedTrailFrac = hpFrac;

        int scaledLevel = boss.ScaledLevel;
        int coopMult = Mathf.Max(1, boss.CoopPeakPlayerCount);
        bool isStaggered = boss.IsStaggered;
        bool isRegen = boss.IsBossRegenerating;
        int resetSec = boss.BossResetCooldownRemaining > 0.05f ? Mathf.RoundToInt(boss.BossResetCooldownRemaining) : 0;
        int diffTier = boss is MonsterEnemyNPC mn ? Mathf.Clamp(mn.BossDifficultyTierNet, 0, 2) : 0;
        var mythicAffix = (boss is MonsterEnemyNPC mnAffix && diffTier == 2)
            ? mnAffix.ActiveMythicAffix
            : MonsterEnemyNPC.MythicAffixKind.None;
        bool isPhase2 = boss.IsBossPhase2;

        if (_poiseLabelText != null)
            _poiseLabelText.text = GameLocalization.T("POISE", "ค่าทรงตัว");

        if (scaledLevel != _lastScaledLevel || coopMult != _lastCoopMult || isStaggered != _lastStaggered
            || isRegen != _lastRegen || resetSec != _lastResetSec || diffTier != _lastDiffTier
            || mythicAffix != _lastMythicAffix || isPhase2 != _lastPhase2)
        {
            _lastScaledLevel = scaledLevel;
            _lastCoopMult = coopMult;
            _lastStaggered = isStaggered;
            _lastRegen = isRegen;
            _lastResetSec = resetSec;
            _lastDiffTier = diffTier;
            _lastMythicAffix = mythicAffix;
            _lastPhase2 = isPhase2;

            int regenPerTick = EnemyNPC.ComputeBossRegenHealPerTick(maxHp, coopMult);
            string diffPrefix = diffTier == 2
                ? GameLocalization.T("[MYTHIC+] ", "[มายา+] ")
                : (diffTier == 1 ? GameLocalization.T("[HEROIC] ", "[วีรบุรุษ] ") : string.Empty);
            string affixLabel = mythicAffix != MonsterEnemyNPC.MythicAffixKind.None
                ? MonsterEnemyNPC.GetMythicAffixLabel(mythicAffix)
                : string.Empty;
            string phaseSuffix = isPhase2 ? GameLocalization.T("  •  PHASE 2", "  •  เฟส 2") : string.Empty;
            string staggerSuffix = isStaggered ? GameLocalization.T("  •  STAGGERED!", "  •  เสียหลัก!") : string.Empty;
            string coopSuffix = coopMult > 1 ? GameLocalization.Tf("  •  Co-op {0}x", "  •  ร่วมสู้ {0}x", coopMult) : string.Empty;
            string regenSuffix = isRegen
                ? GameLocalization.Tf("  •  REGEN +{0}", "  •  ฟื้นฟู +{0}", regenPerTick)
                : (resetSec > 0 ? GameLocalization.Tf("  •  Reset {0}s", "  •  รีเซ็ต {0}วิ", resetSec) : string.Empty);

            string bossRoleTitle = ResolveBossTitleText(boss);
            string affixSuffix = string.IsNullOrEmpty(affixLabel) ? string.Empty : $"  •  {affixLabel}";
            _bossSubtitleText.text = GameLocalization.Tf("{0}Lv.{1} {2}{3}{4}{5}{6}{7}", "{0}เลเวล {1} {2}{3}{4}{5}{6}{7}", diffPrefix, scaledLevel, bossRoleTitle, affixSuffix, phaseSuffix, coopSuffix, staggerSuffix, regenSuffix);
            _bossSubtitleText.color = isStaggered
                ? new Color(1f, 0.90f, 0.25f, 1f)
                : (diffTier == 2
                    ? new Color(0.90f, 0.48f, 1.0f, 1f)
                    : (isRegen
                        ? new Color(0.42f, 0.96f, 0.62f, 1f)
                        : (coopMult > 1 ? new Color(1f, 0.58f, 0.30f, 1f) : new Color(0.95f, 0.78f, 0.42f, 1f))));

            _rightBadgeText.text = isRegen
                ? GameLocalization.Tf("Regenerating (+{0}/3s)", "กำลังฟื้นฟูช้าๆ (+{0}/3วิ)", regenPerTick)
                : (diffTier == 2
                    ? (!string.IsNullOrEmpty(affixLabel)
                        ? GameLocalization.Tf("MYTHIC+  •  {0}", "มายา+  •  {0}", affixLabel)
                        : GameLocalization.T("MYTHIC+  •  2x Drops", "มายา+  •  ดรอป x2"))
                    : (coopMult > 1
                        ? GameLocalization.Tf("Co-op {0}x  •  Boss Chest", "ร่วมสู้ {0}x  •  หีบบอส", coopMult)
                        : GameLocalization.T("Boss Reward Chest", "หีบรางวัลบอส")));
        }

        // อัปเดตป้ายเป้าหมายที่บอสกำลังเล็ง (Boss Aggro HUD)
        if (_aggroTargetText != null)
        {
            PlayerCombat aggroTarget = boss.CurrentAggroTarget;
            if (aggroTarget != null && !aggroTarget.IsDead)
            {
                bool targetingMe = aggroTarget == PlayerCombat.Local;
                string targetName = PartyManager.GetDisplayName(aggroTarget);
                string summary = targetingMe
                    ? GameLocalization.T("⚠ BOSS AGGRO: TARGETING YOU!", "⚠ บอสกำลังเล็งโจมตีคุณ!")
                    : GameLocalization.Tf("◎ Boss Target: {0}", "◎ เป้าหมายบอส: {0}", targetName);
                if (!string.Equals(_lastAggroSummary, summary, System.StringComparison.Ordinal))
                {
                    _lastAggroSummary = summary;
                    _aggroTargetText.text = summary;
                }
                _aggroTargetText.color = targetingMe
                    ? Color.Lerp(new Color(1f, 0.30f, 0.24f, 1f), new Color(1f, 0.88f, 0.32f, 1f), 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * 8f))
                    : new Color(0.96f, 0.86f, 0.64f, 0.95f);
                if (!_aggroTargetText.gameObject.activeSelf) _aggroTargetText.gameObject.SetActive(true);
            }
            else if (_aggroTargetText.gameObject.activeSelf)
            {
                _aggroTargetText.gameObject.SetActive(false);
                _lastAggroSummary = null;
            }
        }

        if (_lastBossName == null)
        {
            _lastBossName = FormatBossDisplayName(boss);
            _bossNameText.text = _lastBossName;
        }

        if (curHp != _lastCurHp || maxHp != _lastMaxHp)
        {
            _lastCurHp = curHp;
            _lastMaxHp = maxHp;
            _hpValueText.text = $"{curHp:N0} / {maxHp:N0}";
        }

        _hpFill.rectTransform.anchorMax = new Vector2(hpFrac, 1f);
        _hpTrailFill.rectTransform.anchorMax = new Vector2(_displayedTrailFrac, 1f);
    }

    private void RefreshBossCastBar(EnemyNPC boss)
    {
        // อัปเดตป้ายดีบัฟเกราะแตก Sundered (+15% DMG จากสกิล [X] Aurelia) ใต้ปลายซ้ายของหลอดบอส
        if (_sunderedRoot != null)
        {
            bool sundered = boss.IsSundered;
            if (_sunderedRoot.activeSelf != sundered)
                _sunderedRoot.SetActive(sundered);
            if (sundered && _sunderedText != null)
            {
                int sec = Mathf.CeilToInt(boss.SunderedRemainingSeconds);
                if (sec != _lastSunderSec)
                {
                    _lastSunderSec = sec;
                    _sunderedText.text = GameLocalization.Tf("▼ SUNDERED +15% DMG ({0}s)", "▼ เกราะแตก ดาเมจ +15% ({0}วิ)", sec);
                }
            }
            else if (!sundered)
            {
                _lastSunderSec = -1;
            }
        }

        // แสดงป้าย STAGGERED กลางใต้หลอดบอสเมื่อถูก Perfect Parry (แทนกล่อง OnGUI เก่าใน EnemyNPC)
        if (boss.IsStaggered)
        {
            if (!_castRoot.activeSelf) _castRoot.SetActive(true);
            _castFill.rectTransform.anchorMax = new Vector2(1f, 1f);
            _castFill.color = new Color(0.95f, 0.72f, 0.14f, 0.92f);
            if (!string.Equals(_lastCastName, "__STAGGERED__", System.StringComparison.Ordinal))
            {
                _lastCastName = "__STAGGERED__";
                _lastCastTenths = -1;
                _castLabelText.text = GameLocalization.T("★ STAGGERED • COUNTER CRIT 1.75x", "★ เสียหลัก • สวนกลับคริติคอล 1.75x");
                _castLabelText.color = new Color(1f, 0.96f, 0.72f, 1f);
            }
            return;
        }

        float remain = boss.ActiveTelegraphEndTime - Time.time;
        string castName = boss.ActiveTelegraphName;
        bool showCast = remain > 0.01f && boss.ActiveTelegraphDuration > 0.01f && !string.IsNullOrEmpty(castName);
        if (_castRoot.activeSelf != showCast) _castRoot.SetActive(showCast);
        if (!showCast)
        {
            _lastCastTenths = -1;
            _lastCastName = null;
            return;
        }

        _castFill.color = _activeCastColor;
        _castLabelText.color = Color.white;
        float frac = Mathf.Clamp01(1f - (remain / boss.ActiveTelegraphDuration));
        _castFill.rectTransform.anchorMax = new Vector2(frac, 1f);

        int tenths = Mathf.Max(0, Mathf.RoundToInt(remain * 10f));
        if (tenths != _lastCastTenths || !string.Equals(castName, _lastCastName, System.StringComparison.Ordinal))
        {
            _lastCastTenths = tenths;
            _lastCastName = castName;
            _castLabelText.text = $"{castName}   {tenths * 0.1f:0.0}s";
        }
    }

    /// <summary>
    /// อัปเดตรายชื่อและสัดส่วนดาเมจผู้มีส่วนร่วมแบบเรียลไทม์ใต้ปลายขวาของหลอดเลือดบอส (Zero-GC Dirty Check)
    /// </summary>
    private void RefreshDamageContributionList(EnemyNPC boss)
    {
        IReadOnlyList<EnemyNPC.BossDamageEntry> entries = boss.SyncedBossDamageBoard;
        int count = entries != null ? Mathf.Min(MaxDamageRows, entries.Count) : 0;
        VisibleDamageRowCount = count;

        if (_damagePanel != null && _damagePanel.activeSelf != (count > 0))
            _damagePanel.SetActive(count > 0);

        for (int i = 0; i < MaxDamageRows; i++)
        {
            ref DamageRowUI row = ref _damageRows[i];
            if (i < count)
            {
                EnemyNPC.BossDamageEntry entry = entries[i];
                if (!row.root.activeSelf) row.root.SetActive(true);
                int pct = Mathf.RoundToInt(entry.damageShare * 100f);

                if (!string.Equals(entry.playerName, row.lastName, System.StringComparison.Ordinal))
                {
                    row.lastName = entry.playerName;
                    row.nameText.text = entry.playerName;
                }

                if (entry.damageDealt != row.lastDamage || pct != row.lastPct)
                {
                    row.lastDamage = entry.damageDealt;
                    row.lastPct = pct;
                    row.statsText.text = $"{entry.damageDealt:N0} ({pct}%)";
                    row.shareFill.rectTransform.anchorMax = new Vector2(Mathf.Clamp01(entry.damageShare), 1f);
                }

                bool isTop = i == 0;
                if (!row.initialized || isTop != row.lastIsTop || entry.isLocalPlayer != row.lastIsLocal)
                {
                    row.initialized = true;
                    row.lastIsTop = isTop;
                    row.lastIsLocal = entry.isLocalPlayer;
                    Color accent = isTop
                        ? UITheme.BrushedGoldBright
                        : (entry.isLocalPlayer ? UITheme.JadeAccent : new Color(0.60f, 0.68f, 0.80f, 0.9f));
                    row.accentBar.color = accent;
                    row.nameText.color = entry.isLocalPlayer ? new Color(0.45f, 0.98f, 0.76f, 1f) : (isTop ? UITheme.BrushedGoldBright : UITheme.TextPrimary);
                    row.shareFill.color = isTop
                        ? new Color(0.95f, 0.68f, 0.16f, 0.28f)
                        : (entry.isLocalPlayer ? new Color(0.18f, 0.84f, 0.64f, 0.26f) : new Color(0.86f, 0.22f, 0.18f, 0.24f));
                }
            }
            else if (row.root.activeSelf)
            {
                row.root.SetActive(false);
            }
        }
    }

    private void SetHudVisible(bool visible)
    {
        if (_root != null && _root.activeSelf != visible)
            _root.SetActive(visible);
        if (!visible) VisibleDamageRowCount = 0;
    }

    // ------------------------------------------------------------------ ฟังก์ชันช่วยสร้าง uGUI

    private static Image MakeImage(Transform parent, string name, Color color)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        go.transform.SetParent(parent, false);
        var img = go.GetComponent<Image>();
        img.color = color;
        img.raycastTarget = false;
        return img;
    }

    private Text MakeText(Transform parent, string name, string content, int fontSize, FontStyle style, TextAnchor align, Color color)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
        go.transform.SetParent(parent, false);
        var txt = go.GetComponent<Text>();
        txt.font = _font;
        txt.text = content;
        txt.fontSize = fontSize;
        txt.fontStyle = style;
        txt.alignment = align;
        txt.color = color;
        txt.raycastTarget = false;
        return txt;
    }

    private static void FillWithPadding(RectTransform rt, float pad)
    {
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = new Vector2(pad, pad);
        rt.offsetMax = new Vector2(-pad, -pad);
    }

    private static void PlaceTopLeft(RectTransform rt, float x, float y, float w, float h)
    {
        rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0f, 1f);
        rt.anchoredPosition = new Vector2(x, -y);
        rt.sizeDelta = new Vector2(w, h);
    }

    private static void PlaceTopRight(RectTransform rt, float xFromRight, float y, float w, float h)
    {
        rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(1f, 1f);
        rt.anchoredPosition = new Vector2(-xFromRight, -y);
        rt.sizeDelta = new Vector2(w, h);
    }

    private static string FormatBossDisplayName(EnemyNPC boss)
    {
        if (boss == null) return "World Boss";

        string raw = null;
        var bridge = boss.GetComponent<MonsterAnimatorBridge>();
        if (bridge != null && bridge.Config != null && !string.IsNullOrWhiteSpace(bridge.Config.monsterName))
            raw = bridge.Config.monsterName;
        else
            raw = boss.name;

        if (string.IsNullOrWhiteSpace(raw)) return "World Boss";

        raw = raw.Replace("(Clone)", string.Empty).Trim();
        if (raw.StartsWith("Enemy_", System.StringComparison.OrdinalIgnoreCase))
            raw = raw.Substring(6);
        else if (raw.StartsWith("Boss_", System.StringComparison.OrdinalIgnoreCase))
            raw = raw.Substring(5);
        raw = raw.Replace('_', ' ').Trim();
        if (string.IsNullOrEmpty(raw)) return "World Boss";

        // Pretty names for multi-size & themed world bosses
        if (raw.Equals("LordOfDeath", System.StringComparison.OrdinalIgnoreCase)) return "Lord of the Death";
        if (raw.Equals("TheUnknownSmall", System.StringComparison.OrdinalIgnoreCase)) return "The Unknown (Small)";
        if (raw.Equals("TheUnknownMedium", System.StringComparison.OrdinalIgnoreCase)) return "The Unknown (Medium)";
        if (raw.Equals("TheUnknownLarge", System.StringComparison.OrdinalIgnoreCase)) return "The Unknown (Large)";
        if (raw.Equals("PurpleEater", System.StringComparison.OrdinalIgnoreCase)) return "Purple Eater";
        if (raw.Equals("DragonFly", System.StringComparison.OrdinalIgnoreCase)) return "Dragon Fly";
        if (raw.Equals("DemonBlue", System.StringComparison.OrdinalIgnoreCase)) return "Frost Imp Fiend (Blue)";
        if (raw.Equals("DemonBrown", System.StringComparison.OrdinalIgnoreCase)) return "Earth Imp Fiend (Brown)";
        if (raw.Equals("DemonRed", System.StringComparison.OrdinalIgnoreCase)) return "Inferno Imp Fiend (Red)";
        if (raw.Equals("AncientGolem", System.StringComparison.OrdinalIgnoreCase)) return "Ancient Stone Golem";

        // Split PascalCase cleanly (e.g. "BossOgre" -> "Boss Ogre", "SovereignGolem" -> "Sovereign Golem")
        var sb = new System.Text.StringBuilder(raw.Length + 6);
        for (int i = 0; i < raw.Length; i++)
        {
            char c = raw[i];
            if (i > 0 && char.IsUpper(c) && raw[i - 1] != ' ' && !char.IsUpper(raw[i - 1]))
                sb.Append(' ');
            sb.Append(c);
        }
        return sb.ToString();
    }
}
