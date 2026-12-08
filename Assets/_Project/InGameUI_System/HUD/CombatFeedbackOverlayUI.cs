using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// เอฟเฟกต์ HUD ช่วยการต่อสู้กลางจอ (Combat Feedback Overlay):
///   1. Damage Direction Indicator (แถบชี้ทิศสีแดงรอบกลางจอเมื่อโดนโจมตีจากซ้าย/ขวา/หลัง)
///   2. Combat Micro-Notice (ข้อความเตือนสั้นกลางจอเมื่อสตามิน่าหมด / สกิลติดคูลดาวน์ / ต้องชักดาบก่อน)
///   - Zero Raycast Overhead และซ่อนอัตโนมัติเมื่อเปิดหน้าต่าง Modal
///   - เป้าล็อกศัตรูใช้ของ TargetLockSystem เพียงชั้นเดียวเพื่อไม่ให้เป้าซ้อนกัน
/// </summary>
[DisallowMultipleComponent]
public sealed class CombatFeedbackOverlayUI : MonoBehaviour
{
    public static CombatFeedbackOverlayUI Instance { get; private set; }

    private const int ArcPoolSize = 4;
    private const float ArcRadius = 132f;
    private const float ArcDuration = 1.0f;

    private struct DamageArc
    {
        public GameObject root;
        public RectTransform pivotRt;
        public Image arrowImg;
        public Vector3 attackerWorldPos;
        public float remaining;
    }

    private readonly DamageArc[] _arcs = new DamageArc[ArcPoolSize];
    private int _arcCursor;

    private RectTransform _canvasRect;

    // ข้อความเตือนสั้นๆ กลางจอ (สตามิน่าหมด / สกิลติดคูลดาวน์ / ต้องชักดาบก่อน)
    private GameObject _noticeRoot;
    private CanvasGroup _noticeGroup;
    private Text _noticeText;
    private float _noticeTimer;
    private const float NoticeDuration = 1.15f;

    private int _lastHealth = int.MinValue;
    private PlayerCombat _cachedCombat;
    private Sprite _arcSprite;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatic()
    {
        Instance = null;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Bootstrap()
    {
        if (Instance != null) return;
        var existing = FindAnyObjectByType<CombatFeedbackOverlayUI>();
        if (existing != null)
        {
            Instance = existing;
            return;
        }
        var go = new GameObject("[CombatFeedbackOverlayUI]");
        DontDestroyOnLoad(go);
        Instance = go.AddComponent<CombatFeedbackOverlayUI>();
    }

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;
        _arcSprite = BuildHitArcSprite();
        BuildUi();
    }

    private void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    private void BuildUi()
    {
        var canvasGo = new GameObject("CombatFeedbackCanvas");
        canvasGo.transform.SetParent(transform, false);
        UITheme.ConfigureCanvas(canvasGo, UISortOrder.CombatHud + 1, addRaycaster: false);
        _canvasRect = canvasGo.GetComponent<RectTransform>();

        // 1. Damage Direction Arcs (4 ชิ้นหมุนรอบกึ่งกลางหน้าจอ)
        for (int i = 0; i < ArcPoolSize; i++)
        {
            var pivot = new GameObject($"DamageArcPivot_{i}", typeof(RectTransform));
            pivot.transform.SetParent(canvasGo.transform, false);
            var prt = (RectTransform)pivot.transform;
            prt.anchorMin = prt.anchorMax = prt.pivot = new Vector2(0.5f, 0.5f);
            prt.anchoredPosition = Vector2.zero;
            prt.sizeDelta = new Vector2(20f, 20f);

            var arcGo = new GameObject("ArcImg", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            arcGo.transform.SetParent(prt, false);
            var img = arcGo.GetComponent<Image>();
            img.sprite = _arcSprite;
            img.color = new Color(0.95f, 0.16f, 0.16f, 0f);
            img.raycastTarget = false;
            var art = img.rectTransform;
            art.anchorMin = art.anchorMax = art.pivot = new Vector2(0.5f, 0.5f);
            art.anchoredPosition = new Vector2(0f, ArcRadius);
            art.sizeDelta = new Vector2(88f, 28f);

            pivot.SetActive(false);
            _arcs[i] = new DamageArc { root = pivot, pivotRt = prt, arrowImg = img };
        }

        // 2. ข้อความเตือนสั้นกลางจอ (เหนือเป้าเล็ง +82px: สตามิน่าไม่พอ / สกิลติดคูลดาวน์)
        _noticeRoot = new GameObject("CombatMicroNotice", typeof(RectTransform));
        _noticeRoot.transform.SetParent(canvasGo.transform, false);
        _noticeGroup = _noticeRoot.AddComponent<CanvasGroup>();
        _noticeGroup.alpha = 0f;
        _noticeGroup.blocksRaycasts = false;
        _noticeGroup.interactable = false;
        var nrt = (RectTransform)_noticeRoot.transform;
        nrt.anchorMin = nrt.anchorMax = nrt.pivot = new Vector2(0.5f, 0.5f);
        nrt.anchoredPosition = new Vector2(0f, 82f);
        nrt.sizeDelta = new Vector2(420f, 34f);

        var nTxtGo = new GameObject("NoticeText", typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
        nTxtGo.transform.SetParent(nrt, false);
        var ntrt = (RectTransform)nTxtGo.transform;
        ntrt.anchorMin = Vector2.zero; ntrt.anchorMax = Vector2.one;
        ntrt.offsetMin = Vector2.zero; ntrt.offsetMax = Vector2.zero;
        _noticeText = nTxtGo.GetComponent<Text>();
        _noticeText.font = UITheme.GetFont();
        _noticeText.fontSize = 15;
        _noticeText.fontStyle = FontStyle.Bold;
        _noticeText.alignment = TextAnchor.MiddleCenter;
        _noticeText.raycastTarget = false;
        GameLocalization.EnsureThaiVerticalSafe(_noticeText);
        UITheme.AddOutline(nTxtGo, new Color(0.05f, 0.02f, 0.02f, 0.95f), 1.4f);
        _noticeRoot.SetActive(false);
    }

    public static void ShowCombatNotice(string message, Color color)
    {
        if (Instance == null || Instance._noticeRoot == null || string.IsNullOrEmpty(message)) return;
        Instance._noticeText.text = message;
        Instance._noticeText.color = color;
        Instance._noticeTimer = NoticeDuration;
        Instance._noticeGroup.alpha = 1f;
        Instance._noticeRoot.SetActive(true);
    }

    private void LateUpdate()
    {
        var local = PlayerCombat.Local;
        var cam = MultiplayerPerformanceManager.CachedMainCamera;

        if (local == null || !local.IsSpawned || cam == null || _canvasRect == null)
        {
            HideAll();
            return;
        }

        if (_cachedCombat != local)
        {
            _cachedCombat = local;
            _lastHealth = local.NetworkHealth;
        }

        // 1. ตรวจจับการเสียเลือดเพื่อยิงแถบชี้ทิศผู้โจมตี
        int curHp = local.NetworkHealth;
        if (_lastHealth != int.MinValue && curHp < _lastHealth && !local.IsDead)
        {
            if (TryFindNearestAttackerPosition(local.transform.position, out Vector3 attackerPos))
                SpawnDamageArc(attackerPos);
        }
        _lastHealth = curHp;

        UpdateDamageArcs(local.transform.position, cam);
        UpdateCombatNotice();
    }

    private void UpdateCombatNotice()
    {
        if (_noticeTimer <= 0f || _noticeRoot == null) return;
        _noticeTimer = Mathf.Max(0f, _noticeTimer - Time.unscaledDeltaTime);
        if (_noticeTimer <= 0f || GameplayInput.IsBlocked)
        {
            _noticeGroup.alpha = 0f;
            _noticeRoot.SetActive(false);
            return;
        }
        _noticeGroup.alpha = _noticeTimer < 0.35f ? Mathf.Clamp01(_noticeTimer / 0.35f) : 1f;
    }

    private static bool TryFindNearestAttackerPosition(Vector3 playerPos, out Vector3 attackerPos)
    {
        attackerPos = Vector3.zero;
        float bestSqr = 18f * 18f;
        bool found = false;

        for (int i = 0; i < EnemyNPC.All.Count; i++)
        {
            var e = EnemyNPC.All[i];
            if (e == null || !e.HasValidNetState || !e.isActiveAndEnabled || e.CurrentHealth <= 0) continue;
            float sqr = (e.transform.position - playerPos).sqrMagnitude;
            if (sqr < bestSqr)
            {
                bestSqr = sqr;
                attackerPos = e.transform.position;
                found = true;
            }
        }
        return found;
    }

    private void SpawnDamageArc(Vector3 attackerWorldPos)
    {
        var arc = _arcs[_arcCursor];
        _arcCursor = (_arcCursor + 1) % ArcPoolSize;
        arc.attackerWorldPos = attackerWorldPos;
        arc.remaining = ArcDuration;
        arc.root.SetActive(true);
        _arcs[(_arcCursor + ArcPoolSize - 1) % ArcPoolSize] = arc;
    }

    private void UpdateDamageArcs(Vector3 playerPos, Camera cam)
    {
        float udt = Time.unscaledDeltaTime;
        Vector3 camFwd = cam.transform.forward;
        camFwd.y = 0f;
        if (camFwd.sqrMagnitude < 0.0001f) camFwd = Vector3.forward;
        camFwd.Normalize();

        Vector3 camRight = cam.transform.right;
        camRight.y = 0f;
        camRight.Normalize();

        bool allowShow = !GameplayInput.IsBlocked && _cachedCombat != null && !_cachedCombat.IsDead;

        for (int i = 0; i < ArcPoolSize; i++)
        {
            var arc = _arcs[i];
            if (arc.remaining <= 0f)
            {
                if (arc.root.activeSelf) arc.root.SetActive(false);
                continue;
            }

            arc.remaining = Mathf.Max(0f, arc.remaining - udt);
            _arcs[i] = arc;

            if (!allowShow || arc.remaining <= 0f)
            {
                if (arc.root.activeSelf) arc.root.SetActive(false);
                continue;
            }

            Vector3 toAttacker = arc.attackerWorldPos - playerPos;
            toAttacker.y = 0f;
            if (toAttacker.sqrMagnitude > 0.001f)
            {
                toAttacker.Normalize();
                float fwdDot = Vector3.Dot(camFwd, toAttacker);
                float rightDot = Vector3.Dot(camRight, toAttacker);
                // angle=0 คือด้านบน (ข้างหน้า), angle=-90 คือขวา, angle=90 คือซ้าย, angle=180 คือข้างหลัง
                float angleDeg = -Mathf.Atan2(rightDot, fwdDot) * Mathf.Rad2Deg;
                arc.pivotRt.localRotation = Quaternion.Euler(0f, 0f, angleDeg);
            }

            float t = Mathf.Clamp01(arc.remaining / ArcDuration);
            arc.arrowImg.color = new Color(0.96f, 0.16f, 0.16f, t * 0.88f);
            if (!arc.root.activeSelf) arc.root.SetActive(true);
        }
    }

    private void HideAll()
    {
        for (int i = 0; i < ArcPoolSize; i++)
        {
            if (_arcs[i].root != null && _arcs[i].root.activeSelf)
                _arcs[i].root.SetActive(false);
            _arcs[i].remaining = 0f;
        }
        if (_noticeRoot != null && _noticeRoot.activeSelf)
            _noticeRoot.SetActive(false);
        _noticeTimer = 0f;
    }

    private static Sprite BuildHitArcSprite()
    {
        const int w = 64;
        const int h = 24;
        var tex = new Texture2D(w, h, TextureFormat.RGBA32, false)
        {
            filterMode = FilterMode.Bilinear,
            wrapMode = TextureWrapMode.Clamp
        };

        var px = new Color[w * h];
        for (int y = 0; y < h; y++)
        {
            float ny = y / (float)(h - 1); // 0=bottom, 1=top
            for (int x = 0; x < w; x++)
            {
                float nx = (x - (w - 1) * 0.5f) / ((w - 1) * 0.5f); // -1..1
                // โค้งเรียวปลายแหลมสองข้าง หนาตรงกลาง
                float archCenter = 0.62f - nx * nx * 0.48f;
                float halfThick = Mathf.Max(0.02f, (1f - nx * nx) * 0.24f);
                float dist = Mathf.Abs(ny - archCenter);
                float alpha = Mathf.Clamp01(1f - dist / halfThick);
                alpha *= Mathf.Clamp01(1f - nx * nx * 0.85f);
                px[y * w + x] = new Color(1f, 1f, 1f, alpha);
            }
        }
        tex.SetPixels(px);
        tex.Apply();
        return Sprite.Create(tex, new Rect(0f, 0f, w, h), new Vector2(0.5f, 0.5f));
    }
}
