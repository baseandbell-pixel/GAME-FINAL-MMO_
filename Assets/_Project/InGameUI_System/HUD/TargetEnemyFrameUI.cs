using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// กรอบเป้าหมายศัตรูทั่วไป (Non-Boss Target Frame) ตรงด้านบนกลางจอ:
///   - แสดงเฉพาะตอนล็อกเป้าศัตรูธรรมดา / มินิบอส (ที่ไม่ใช่ World Boss) และไม่มี BossHudUI แสดงทับอยู่
///   - แสดงชื่อศัตรู, เลเวล, หลอดเลือด + Damage Trail, ตัวเลข HP/MaxHP, ระยะ (m) และสถานะดีบัฟ (Sundered / Staggered)
///   - Zero-GC dirty check + ย่อขยายตาม GameUserSettings.HudScale อัตโนมัติผ่าน UITheme.ConfigureCanvas
/// </summary>
[DisallowMultipleComponent]
public sealed class TargetEnemyFrameUI : MonoBehaviour
{
    public static TargetEnemyFrameUI Instance { get; private set; }

    private static readonly Color GoldBright = new Color(0.98f, 0.85f, 0.46f, 1f);
    private static readonly Color IvoryText = new Color(0.96f, 0.94f, 0.89f, 1f);
    private static readonly Color CrimsonFill = new Color(0.78f, 0.16f, 0.14f, 1f);
    private static readonly Color TrailAmber = new Color(0.96f, 0.68f, 0.24f, 0.92f);
    private static readonly Color SunderOrange = new Color(1f, 0.62f, 0.20f, 1f);
    private static readonly Color StaggerGold = new Color(0.98f, 0.88f, 0.36f, 1f);

    private GameObject _root;
    private Text _nameText;
    private Text _statusText;
    private Text _hpText;
    private Image _hpFill;
    private Image _hpTrail;
    private float _trailFrac = 1f;

    private PlayerCombat _cachedPlayer;
    private TargetLockSystem _cachedLock;
    private EnemyNPC _lastTarget;

    // Zero-GC dirty caches
    private int _lastHp = -1;
    private int _lastMaxHp = -1;
    private int _lastLevel = -1;
    private string _lastName;
    private int _lastDistTenths = -1;
    private int _lastStatusKey = -1;

    public bool IsVisible => _root != null && _root.activeSelf;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        Instance = null;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Bootstrap()
    {
        if (Instance != null) return;
        var existing = FindAnyObjectByType<TargetEnemyFrameUI>();
        if (existing != null)
        {
            Instance = existing;
            return;
        }
        var go = new GameObject("[TargetEnemyFrameUI]");
        DontDestroyOnLoad(go);
        Instance = go.AddComponent<TargetEnemyFrameUI>();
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
        if (_root != null) _root.SetActive(false);
    }

    private void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    private void Update()
    {
        if (_root == null) return;

        EnemyNPC target = ResolveNonBossLockedTarget();
        bool show = target != null;
        if (_root.activeSelf != show)
            _root.SetActive(show);

        if (!show)
        {
            _lastTarget = null;
            return;
        }

        int curHp = Mathf.Max(0, target.CurrentHealth);
        int maxHp = Mathf.Max(1, target.ScaledMaxHealth);
        float hpFrac = Mathf.Clamp01((float)curHp / maxHp);

        if (_lastTarget != target)
        {
            _lastTarget = target;
            _trailFrac = hpFrac;
            _lastHp = -1;
            _lastMaxHp = -1;
            _lastLevel = -1;
            _lastName = null;
            _lastDistTenths = -1;
            _lastStatusKey = -1;
        }

        if (_hpFill != null)
            _hpFill.fillAmount = hpFrac;

        if (_trailFrac > hpFrac)
            _trailFrac = Mathf.MoveTowards(_trailFrac, hpFrac, Time.deltaTime * 0.65f);
        else
            _trailFrac = hpFrac;

        if (_hpTrail != null)
            _hpTrail.fillAmount = _trailFrac;

        int lvl = Mathf.Max(1, target.ScaledLevel);
        string eName = string.IsNullOrEmpty(target.LockName) ? target.name : target.LockName;
        if (lvl != _lastLevel || !string.Equals(eName, _lastName, System.StringComparison.Ordinal))
        {
            _lastLevel = lvl;
            _lastName = eName;
            if (_nameText != null)
                _nameText.text = $"Lv.{lvl}  {eName}";
        }

        if (curHp != _lastHp || maxHp != _lastMaxHp)
        {
            _lastHp = curHp;
            _lastMaxHp = maxHp;
            if (_hpText != null)
                _hpText.text = $"{curHp:N0} / {maxHp:N0}";
        }

        float dist = _cachedPlayer != null
            ? Vector3.Distance(_cachedPlayer.transform.position, target.transform.position)
            : 0f;
        int distTenths = Mathf.RoundToInt(dist * 10f);
        bool staggered = target.IsStaggered;
        bool sundered = target.IsSundered;
        int statusKey = (staggered ? 2 : 0) | (sundered ? 1 : 0);

        if (distTenths != _lastDistTenths || statusKey != _lastStatusKey)
        {
            _lastDistTenths = distTenths;
            _lastStatusKey = statusKey;
            if (_statusText != null)
            {
                if (staggered)
                {
                    _statusText.color = StaggerGold;
                    _statusText.text = GameLocalization.Tf("STAGGERED  •  {0:0.0}m", "เสียหลัก  •  {0:0.0} ม.", dist);
                }
                else if (sundered)
                {
                    _statusText.color = SunderOrange;
                    _statusText.text = GameLocalization.Tf("SUNDERED +15%  •  {0:0.0}m", "เกราะแตก +15%  •  {0:0.0} ม.", dist);
                }
                else
                {
                    _statusText.color = new Color(0.84f, 0.78f, 0.66f, 0.90f);
                    _statusText.text = GameLocalization.Tf("LOCKED  •  {0:0.0}m", "ล็อกเป้า  •  {0:0.0} ม.", dist);
                }
            }
        }
    }

    private EnemyNPC ResolveNonBossLockedTarget()
    {
        if (GameplayInput.IsBlocked) return null;
        if (BossHudUI.Instance != null && BossHudUI.Instance.IsVisible) return null;

        string scene = SceneManager.GetActiveScene().name;
        if (string.IsNullOrEmpty(scene) || scene.StartsWith("Lobby", System.StringComparison.OrdinalIgnoreCase))
            return null;

        if (_cachedPlayer == null || !_cachedPlayer.IsSpawned)
        {
            _cachedPlayer = PlayerCombat.Local;
            _cachedLock = _cachedPlayer != null ? _cachedPlayer.GetComponent<TargetLockSystem>() : null;
        }
        if (_cachedPlayer == null || _cachedLock == null || !_cachedLock.IsLocked)
            return null;

        EnemyNPC enemy = _cachedLock.CurrentTarget as EnemyNPC;
        if (enemy == null || !enemy.IsAlive || enemy.IsBoss)
            return null;

        return enemy;
    }

    private void BuildUi()
    {
        Font font = UITheme.GetFont();
        var canvasGo = new GameObject("TargetEnemyFrameCanvas");
        canvasGo.transform.SetParent(transform, false);
        UITheme.ConfigureCanvas(canvasGo, UISortOrder.BossHud, addRaycaster: false);

        var plaqueGo = new GameObject("TargetEnemyPlaque", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        plaqueGo.transform.SetParent(canvasGo.transform, false);
        _root = plaqueGo;

        var rt = (RectTransform)plaqueGo.transform;
        rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 1f);
        rt.anchoredPosition = new Vector2(0f, -18f);
        rt.sizeDelta = new Vector2(436f, 68f);

        var bg = plaqueGo.GetComponent<Image>();
        Sprite plaqueSp = GrimoireTheme.GetWoodCardDarkSprite() ?? GrimoireTheme.GetTooltipDarkSprite();
        if (plaqueSp != null)
            GrimoireTheme.ApplySliced(bg, plaqueSp, Color.white);
        else
            bg.color = new Color(0.06f, 0.05f, 0.042f, 0.92f);
        bg.raycastTarget = false;
        UITheme.AddShadow(plaqueGo, 3.5f);

        // Top-left: Lv + Name
        var nameGo = new GameObject("TargetName", typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
        nameGo.transform.SetParent(rt, false);
        var nrt = (RectTransform)nameGo.transform;
        nrt.anchorMin = nrt.anchorMax = nrt.pivot = new Vector2(0f, 1f);
        nrt.anchoredPosition = new Vector2(18f, -6f);
        nrt.sizeDelta = new Vector2(236f, 22f);
        _nameText = nameGo.GetComponent<Text>();
        _nameText.font = font;
        _nameText.fontSize = 14;
        _nameText.fontStyle = FontStyle.Bold;
        _nameText.alignment = TextAnchor.MiddleLeft;
        _nameText.color = GoldBright;
        _nameText.raycastTarget = false;
        GameLocalization.EnsureThaiVerticalSafe(_nameText);
        UITheme.AddOutline(nameGo);

        // Top-right: Status + Distance
        var stGo = new GameObject("TargetStatus", typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
        stGo.transform.SetParent(rt, false);
        var srt = (RectTransform)stGo.transform;
        srt.anchorMin = srt.anchorMax = srt.pivot = new Vector2(1f, 1f);
        srt.anchoredPosition = new Vector2(-18f, -6f);
        srt.sizeDelta = new Vector2(170f, 22f);
        _statusText = stGo.GetComponent<Text>();
        _statusText.font = font;
        _statusText.fontSize = 11;
        _statusText.fontStyle = FontStyle.Bold;
        _statusText.alignment = TextAnchor.MiddleRight;
        _statusText.color = IvoryText;
        _statusText.raycastTarget = false;
        GameLocalization.EnsureThaiVerticalSafe(_statusText);
        UITheme.AddOutline(stGo);

        // HP Bar Frame (Grimoire_TargetFrame)
        var trackGo = new GameObject("HpTrack", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        trackGo.transform.SetParent(rt, false);
        var trt = (RectTransform)trackGo.transform;
        trt.anchorMin = trt.anchorMax = trt.pivot = new Vector2(0.5f, 0f);
        trt.anchoredPosition = new Vector2(0f, 4f);
        trt.sizeDelta = new Vector2(416f, 42f);
        var trackImg = trackGo.GetComponent<Image>();
        Sprite targetFrameSp = GrimoireTheme.GetTargetFrameSprite();
        if (targetFrameSp != null)
        {
            trackImg.sprite = targetFrameSp;
            trackImg.type = Image.Type.Simple;
            trackImg.preserveAspect = false;
            trackImg.color = Color.white;
        }
        else
        {
            trackImg.color = new Color(0.08f, 0.06f, 0.05f, 0.94f);
        }
        trackImg.raycastTarget = false;

        var innerTrackGo = new GameObject("HpInnerWindow", typeof(RectTransform));
        innerTrackGo.transform.SetParent(trt, false);
        var itrt = (RectTransform)innerTrackGo.transform;
        if (targetFrameSp != null)
        {
            itrt.anchorMin = new Vector2(0.155f, 0.29f);
            itrt.anchorMax = new Vector2(0.845f, 0.71f);
            itrt.offsetMin = Vector2.zero;
            itrt.offsetMax = Vector2.zero;
        }
        else
        {
            itrt.anchorMin = Vector2.zero;
            itrt.anchorMax = Vector2.one;
            itrt.offsetMin = new Vector2(2f, 2f);
            itrt.offsetMax = new Vector2(-2f, -2f);
        }

        Sprite barSp = UITheme.GetFillSprite();

        // Trail Fill
        var trailGo = new GameObject("HpTrail", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        trailGo.transform.SetParent(itrt, false);
        var trailRt = (RectTransform)trailGo.transform;
        trailRt.anchorMin = Vector2.zero;
        trailRt.anchorMax = Vector2.one;
        trailRt.offsetMin = Vector2.zero;
        trailRt.offsetMax = Vector2.zero;
        _hpTrail = trailGo.GetComponent<Image>();
        _hpTrail.sprite = barSp;
        _hpTrail.type = Image.Type.Filled;
        _hpTrail.fillMethod = Image.FillMethod.Horizontal;
        _hpTrail.fillOrigin = (int)Image.OriginHorizontal.Left;
        _hpTrail.color = TrailAmber;
        _hpTrail.raycastTarget = false;

        // HP Fill
        var fillGo = new GameObject("HpFill", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        fillGo.transform.SetParent(itrt, false);
        var fillRt = (RectTransform)fillGo.transform;
        fillRt.anchorMin = Vector2.zero;
        fillRt.anchorMax = Vector2.one;
        fillRt.offsetMin = Vector2.zero;
        fillRt.offsetMax = Vector2.zero;
        _hpFill = fillGo.GetComponent<Image>();
        _hpFill.sprite = barSp;
        _hpFill.type = Image.Type.Filled;
        _hpFill.fillMethod = Image.FillMethod.Horizontal;
        _hpFill.fillOrigin = (int)Image.OriginHorizontal.Left;
        _hpFill.color = CrimsonFill;
        _hpFill.raycastTarget = false;

        // HP Numeric Label
        var hpGo = new GameObject("HpValue", typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
        hpGo.transform.SetParent(itrt, false);
        var hrt = (RectTransform)hpGo.transform;
        hrt.anchorMin = Vector2.zero;
        hrt.anchorMax = Vector2.one;
        hrt.offsetMin = Vector2.zero;
        hrt.offsetMax = Vector2.zero;
        _hpText = hpGo.GetComponent<Text>();
        _hpText.font = font;
        _hpText.fontSize = 12;
        _hpText.fontStyle = FontStyle.Bold;
        _hpText.alignment = TextAnchor.MiddleCenter;
        _hpText.color = IvoryText;
        _hpText.raycastTarget = false;
        UITheme.AddOutline(hpGo);
    }
}
