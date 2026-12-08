using System.Collections.Generic;
using Fusion;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// ตัวเลขความเสียหายและข้อความแจ้งเตือนแบบ 3D ลอยบนโลกเกม (World-space Floating Damage &amp; Combat Warning Popup)
/// แยกออกมาจาก PlayerCombat.cs เพื่อลดการผูกมัดกับระบบต่อสู้หลักและให้ทีม UI ปรับแต่ง/เปลี่ยนแทนได้อิสระ
/// </summary>
public sealed class FloatingDamagePopup : MonoBehaviour
{
    // รายการ Popup ที่กำลังแสดงผลอยู่ทั้งหมดในฉาก
    public static readonly List<FloatingDamagePopup> ActivePopups = new List<FloatingDamagePopup>();

    // ค่าความเสียหายที่แสดงบนป้ายนี้
    public int DamageAmount { get; private set; }
    // เป็นการโจมตีติดคริติคอลหรือไม่
    public bool IsCritical { get; private set; }
    // ลำดับจังหวะคอมโบ (1..3)
    public int ComboStep { get; private set; }

    private TextMeshPro _tmp;
    private Vector3 _startPos;
    private float _spawnTime;
    private const float Lifetime = 1.05f;

    /// <summary>
    /// สร้างตัวเลขดาเมจลอยเหนือจุดปะทะ (ซ่อนอัตโนมัติหากอยู่ไกลเกินระยะมองเห็นของผู้เล่นเครื่องนี้)
    /// </summary>
    public static FloatingDamagePopup Spawn(Vector3 worldPos, int amount, bool isCrit, int comboStep = 1, bool isBoss = false, PlayerRef attacker = default)
    {
        GameUserSettings.EnsureLoaded();
        if (!GameUserSettings.ShowDamageNumbers)
            return null;

        if (!CombatHud.IsWithinCombatVisualRange(worldPos, isBoss, attacker))
            return null;

        var go = new GameObject(isCrit ? $"FloatingCritPopup_{amount}" : $"FloatingDamagePopup_{amount}");
        Vector2 jitter = UnityEngine.Random.insideUnitCircle * 0.25f;
        go.transform.position = worldPos + new Vector3(jitter.x, 0.35f, jitter.y);

        var popup = go.AddComponent<FloatingDamagePopup>();
        popup.Init(amount, isCrit, comboStep);
        return popup;
    }

    /// <summary>
    /// สร้างข้อความแจ้งเตือนพิเศษบนโลก 3D (เช่น PERFECT PARRY!, STAGGERED!, ท่าเตือนของบอส)
    /// ซ่อนอัตโนมัติหากอยู่ไกลเกินระยะมองเห็นของผู้เล่นเครื่องนี้
    /// </summary>
    public static FloatingDamagePopup SpawnWarning(Vector3 worldPos, string text, Color color, bool isBoss = false)
    {
        if (!CombatHud.IsWithinCombatVisualRange(worldPos, isBoss))
            return null;

        var go = new GameObject("FloatingWarningPopup");
        go.transform.position = worldPos;
        var popup = go.AddComponent<FloatingDamagePopup>();
        popup.InitText(text, color, fontSize: 4.5f, isCrit: true);
        return popup;
    }

    private void InitText(string text, Color color, float fontSize, bool isCrit)
    {
        DamageAmount = 0;
        IsCritical = isCrit;
        ComboStep = 1;
        _startPos = transform.position;
        _spawnTime = Time.unscaledTime;

        _tmp = gameObject.AddComponent<TextMeshPro>();
        _tmp.alignment = TextAlignmentOptions.Center;
        _tmp.textWrappingMode = TextWrappingModes.NoWrap;
        _tmp.fontStyle = FontStyles.Bold;
        _tmp.text = text;
        _tmp.fontSize = fontSize;
        _tmp.color = color;

        if (!ActivePopups.Contains(this)) ActivePopups.Add(this);
    }

    private void Init(int amount, bool isCrit, int comboStep)
    {
        DamageAmount = amount;
        IsCritical = isCrit;
        ComboStep = comboStep;
        _startPos = transform.position;
        _spawnTime = Time.unscaledTime;

        _tmp = gameObject.AddComponent<TextMeshPro>();
        _tmp.alignment = TextAlignmentOptions.Center;
        _tmp.textWrappingMode = TextWrappingModes.NoWrap;
        _tmp.fontStyle = FontStyles.Bold;

        if (isCrit)
        {
            _tmp.text = $"CRIT!\n-{amount}";
            _tmp.fontSize = comboStep >= 3 ? 5.2f : 4.4f;
            _tmp.color = comboStep >= 3
                ? new Color(1.0f, 0.38f, 0.08f, 1f)
                : new Color(1.0f, 0.78f, 0.12f, 1f);
        }
        else
        {
            _tmp.text = $"-{amount}";
            _tmp.fontSize = 3.2f;
            _tmp.color = new Color(1.0f, 0.95f, 0.78f, 1f);
        }

        if (!ActivePopups.Contains(this)) ActivePopups.Add(this);
    }

    private void OnDestroy()
    {
        ActivePopups.Remove(this);
    }

    private void Update()
    {
        float age = Time.unscaledTime - _spawnTime;
        if (age >= Lifetime)
        {
            Destroy(gameObject);
            return;
        }

        float t = Mathf.Clamp01(age / Lifetime);
        float rise = (IsCritical ? 1.35f : 0.95f) * t;
        transform.position = _startPos + Vector3.up * rise;

        float scale = IsCritical
            ? (t < 0.18f ? Mathf.Lerp(0.6f, 1.35f, t / 0.18f) : Mathf.Lerp(1.35f, 1.0f, (t - 0.18f) / 0.82f))
            : 1.0f;
        transform.localScale = Vector3.one * scale;

        var cam = MultiplayerPerformanceManager.CachedMainCamera;
        if (cam != null)
            transform.rotation = cam.transform.rotation;

        if (_tmp != null && t > 0.6f)
        {
            Color c = _tmp.color;
            c.a = Mathf.Clamp01(1f - (t - 0.6f) / 0.4f);
            _tmp.color = c;
        }
    }
}

/// <summary>
/// หน้าจอ HUD การต่อสู้ฝั่งผู้เล่นแบบ uGUI 100% Zero-OnGUI + Object Pool:
///   1. Tactical Crosshair กลางจอพร้อมแอนิเมชันล็อกเป้าสีทอง (Brushed Gold) และ Hit-Marker Flash
///   2. Pooled Screen-Space Combat Popups (ดาเมจ / CRIT / PERFECT PARRY / GUARD BROKEN / +GOLD)
///   3. แผง Combo Counter พร้อมแถบเวลาและจังหวะ Punch Scale เมื่อต่อคอมโบ
/// </summary>
public sealed class CombatHud : MonoBehaviour
{
    private struct PooledPopup
    {
        public bool active;
        public Transform target;
        public Vector3 fallbackWorldPos;
        public Vector2 screenJitter;
        public Color baseColor;
        public bool isCrit;
        public float startedAt;
        public float maxVisibleDistance;
        public RectTransform rect;
        public Text text;
    }

    public const float NormalDamageVisualRange = 30f;
    public const float BossDamageVisualRange = 65f;

    public static bool SuppressLegacyComboDisplay;

    private const int PopupPoolSize = 24;
    private const float PopupLifetime = 1.05f;
    private const float ComboTimeout = 2.5f;
    private const float HitMarkerDuration = 0.16f;

    private static CombatHud _localHud;

    private PlayerCombat _combat;
    private TargetLockSystem _lock;
    private int _lastHealth = -1;
    private int _combo;
    private int _lastDisplayedCombo = -1;
    private float _lastComboTime = -100f;
    private float _comboPunchTimer;
    private float _hitMarkerTimer;
    private bool _hitMarkerWasCrit;
    private float _currentCrosshairRadius = 10f;

    // องค์ประกอบ uGUI ของ CombatHud (Zero Raycast Overhead)
    private GameObject _canvasGo;
    private RectTransform _canvasRect;
    private GameObject _crosshairRoot;
    private RectTransform _armLeft;
    private RectTransform _armRight;
    private RectTransform _armTop;
    private RectTransform _armBottom;
    private Image[] _crosshairImages;
    private CanvasGroup _hitMarkerGroup;
    private Image[] _hitMarkerArms;

    private GameObject _comboRoot;
    private RectTransform _comboRect;
    private CanvasGroup _comboGroup;
    private Text _comboCountText;
    private Image _comboTimerFill;

    // แถบความคงทนโล่สไตล์ Where Winds Meet (แสดงเฉพาะตอนกด [F] บล็อก หรือตอนโล่กำลังฟื้น/แตก ไม่รกจอ!)
    private GameObject _guardBarRoot;
    private CanvasGroup _guardBarGroup;
    private Image _guardBarFill;
    private Text _guardBarLabel;
    private int _lastGuardVal = -1;
    private int _lastGuardMax = -1;
    private int _lastGuardTier = -99;
    private bool _lastGuardBroken;

    private PooledPopup[] _popupPool;
    private int _popupCursor;

    public static bool IsCrosshairVisible =>
        (MapManager.Instance == null || !MapManager.Instance.IsWorldMapOpen) && !GameplayInput.IsBlocked;

    /// <summary>
    /// ตรวจสอบว่าจุดเกิดดาเมจอยู่ในระยะมองเห็นของผู้เล่นเครื่องนี้หรือไม่ (ป้องกันเห็น UI ดาเมจเพื่อนที่อยู่ห่าง 500–800 เมตร)
    /// </summary>
    public static bool IsWithinCombatVisualRange(Vector3 worldPos, bool isBoss = false, PlayerRef attacker = default)
    {
        float maxDist = isBoss ? BossDamageVisualRange : NormalDamageVisualRange;
        var local = PlayerCombat.Local;
        if (local != null && local.IsSpawned)
        {
            if (attacker != PlayerRef.None && local.Runner != null && local.Runner.IsRunning && local.Runner.LocalPlayer == attacker)
                return true;

            Vector3 diff = worldPos - local.transform.position;
            diff.y = 0f;
            return diff.sqrMagnitude <= maxDist * maxDist;
        }

        var cam = MultiplayerPerformanceManager.CachedMainCamera;
        if (cam != null)
        {
            Vector3 diff = worldPos - cam.transform.position;
            return diff.sqrMagnitude <= maxDist * maxDist;
        }
        return true;
    }

    /// <summary>
    /// ตรวจสอบและสร้าง CombatHud พร้อม PlayerStatusHud ให้กับผู้เล่นฝั่งเครื่องนี้
    /// </summary>
    public static void EnsureFor(PlayerCombat combat)
    {
        if (combat == null || !combat.IsLocallyControlled) return;
        if (combat.GetComponent<CombatHud>() == null) combat.gameObject.AddComponent<CombatHud>();
        PlayerStatusHud.EnsureFor(combat);
    }

    /// <summary>
    /// แจ้งเตือนเมื่อผู้เล่นได้รับ Gold เพื่อแสดงตัวเลขลอยและ Toast
    /// </summary>
    public static void NotifyGoldGained(int amount, string source)
    {
        if (_localHud == null || amount <= 0) return;
        var local = PlayerCombat.Local;
        if (local != null)
            _localHud.SpawnPooledPopup(local.transform, GameLocalization.Tf("+{0} GOLD", "+{0} ทอง", amount), new Color(1f, 0.86f, 0.18f), isCrit: true);
        PlayerStatusHud.Instance?.ShowToast(GameLocalization.Tf("+{0} Gold ({1})", "+{0} ทอง ({1})", amount, source), new Color(1f, 0.86f, 0.22f));
    }

    /// <summary>
    /// แจ้งเตือนเมื่อผู้เล่นทำ Perfect Parry สำเร็จ
    /// </summary>
    public static void NotifyParrySuccess(Transform playerTransform)
    {
        if (_localHud == null || playerTransform == null) return;
        _localHud.SpawnPooledPopup(playerTransform, GameLocalization.T("PERFECT PARRY!", "ปัดป้องสมบูรณ์!"), new Color(0.28f, 0.96f, 1.0f), isCrit: true);
    }

    /// <summary>
    /// แจ้งเตือนเมื่อศัตรูได้รับดาเมจเพื่อแสดง Popup และอัปเดตตัวนับ Combo (คัดกรองระยะไกลเพื่อไม่ให้เห็นดาเมจข้ามแมป)
    /// </summary>
    public static void NotifyEnemyDamaged(EnemyNPC enemy, int amount, PlayerRef attacker, bool isCrit = false, int comboStep = 1)
    {
        if (_localHud == null || enemy == null || amount <= 0) return;

        bool isBoss = enemy.IsSpawned && enemy.Object != null && enemy.Object.IsValid && (bool)enemy.IsBoss;
        Transform anchor = enemy.LockPoint != null ? enemy.LockPoint : enemy.transform;
        if (!IsWithinCombatVisualRange(anchor.position, isBoss, attacker))
            return;

        GameUserSettings.EnsureLoaded();
        if (GameUserSettings.ShowDamageNumbers)
        {
            Color c = isCrit
                ? (comboStep >= 3 ? new Color(1f, 0.42f, 0.10f) : new Color(1f, 0.82f, 0.12f))
                : new Color(1f, 0.94f, 0.72f);

            float maxVis = isBoss ? BossDamageVisualRange : NormalDamageVisualRange;
            string critPrefix = GameLocalization.T("CRIT! ", "คริ! ");
            _localHud.SpawnPooledPopup(anchor, isCrit ? $"{critPrefix}-{amount}" : $"-{amount}", c, isCrit, maxVis);
        }

        var local = PlayerCombat.Local;
        if (local != null && local.Runner != null && local.Runner.LocalPlayer == attacker)
        {
            _localHud._combo = Time.unscaledTime - _localHud._lastComboTime <= ComboTimeout ? _localHud._combo + 1 : 1;
            _localHud._lastComboTime = Time.unscaledTime;
            _localHud._comboPunchTimer = 0.18f;
            _localHud._hitMarkerTimer = HitMarkerDuration;
            _localHud._hitMarkerWasCrit = isCrit;
            Debug.Log($"[CombatHud] Damage dealt: {amount}{(isCrit ? " (CRIT!)" : "")}; combo {_localHud._combo}.");
        }
    }

    /// <summary>แสดง X-Hitmarker และนับ Combo ตอนโจมตีผู้เล่นโดนในโหมด PvP ให้ลื่นและคมเหมือนตีศัตรู</summary>
    public static void NotifyPvpHitFeedback(bool isCrit)
    {
        if (_localHud == null) return;
        _localHud._combo = Time.unscaledTime - _localHud._lastComboTime <= ComboTimeout ? _localHud._combo + 1 : 1;
        _localHud._lastComboTime = Time.unscaledTime;
        _localHud._comboPunchTimer = 0.18f;
        _localHud._hitMarkerTimer = HitMarkerDuration;
        _localHud._hitMarkerWasCrit = isCrit;
    }

    private void Awake()
    {
        _combat = GetComponent<PlayerCombat>();
        _lock = GetComponent<TargetLockSystem>();
        BuildHud();
    }

    private void OnEnable()
    {
        if (_combat != null)
        {
            _combat.HealthChanged += OnHealthChanged;
            _combat.ParrySucceeded += OnParrySucceeded;
            _combat.GuardBroken += OnGuardBroken;
        }
    }

    private void Start()
    {
        _localHud = this;
        if (_combat != null && _combat.IsSpawned) _lastHealth = _combat.NetworkHealth;
        Debug.Log("[CombatHud] Local uGUI tactical crosshair, pooled damage popups, and combo HUD enabled.");
    }

    private void OnDisable()
    {
        if (_combat != null)
        {
            _combat.HealthChanged -= OnHealthChanged;
            _combat.ParrySucceeded -= OnParrySucceeded;
            _combat.GuardBroken -= OnGuardBroken;
        }
        if (_localHud == this) _localHud = null;
    }

    private void OnDestroy()
    {
        if (_localHud == this) _localHud = null;
        if (_canvasGo != null) Destroy(_canvasGo);
    }

    private void LateUpdate()
    {
        if (_localHud != this) return;

        float dt = Time.unscaledDeltaTime;
        float now = Time.unscaledTime;

        if (_combo > 0 && now - _lastComboTime > ComboTimeout)
            _combo = 0;

        UpdateCrosshair(dt);
        UpdateComboWidget(dt, now);
        UpdateGuardDurabilityWidget(dt);
        UpdatePooledPopups(now);
    }

    private void OnHealthChanged(int current, int max)
    {
        if (_lastHealth >= 0 && current < _lastHealth)
        {
            int damage = _lastHealth - current;
            SpawnPooledPopup(transform, $"-{damage}", new Color(1f, 0.25f, 0.25f), isCrit: false);
            Debug.Log($"[CombatHud] Local player received {damage} damage ({current}/{max}).");
        }
        _lastHealth = current;
    }

    private void OnParrySucceeded(EnemyNPC attacker)
    {
        SpawnPooledPopup(transform, GameLocalization.T("PERFECT PARRY!", "ปัดป้องสมบูรณ์!"), new Color(0.28f, 0.96f, 1.0f), isCrit: true);
        _hitMarkerTimer = HitMarkerDuration;
        _hitMarkerWasCrit = true;
    }

    private void OnGuardBroken()
    {
        SpawnPooledPopup(transform, GameLocalization.T("GUARD BROKEN!", "เกราะป้องกันแตก!"), new Color(1f, 0.28f, 0.14f), isCrit: true);
    }

    private void SpawnPooledPopup(Transform target, string label, Color color, bool isCrit, float maxVisibleDistance = NormalDamageVisualRange)
    {
        if (_popupPool == null || _popupPool.Length == 0) return;

        // หาช่องว่างใน Pool ก่อน หากเต็มให้วนทับช่องเก่าที่สุด (Zero-Allocation)
        int chosen = -1;
        for (int i = 0; i < _popupPool.Length; i++)
        {
            int idx = (_popupCursor + i) % _popupPool.Length;
            if (!_popupPool[idx].active)
            {
                chosen = idx;
                break;
            }
        }
        if (chosen < 0) chosen = _popupCursor;
        _popupCursor = (chosen + 1) % _popupPool.Length;

        ref PooledPopup slot = ref _popupPool[chosen];
        slot.active = true;
        slot.target = target;
        slot.fallbackWorldPos = target != null ? target.position : Vector3.zero;
        slot.screenJitter = new Vector2(Random.Range(-28f, 28f), Random.Range(-8f, 16f));
        slot.baseColor = color;
        slot.isCrit = isCrit;
        slot.startedAt = Time.unscaledTime;
        slot.maxVisibleDistance = maxVisibleDistance;

        slot.text.text = label;
        slot.text.fontSize = isCrit ? 26 : 20;
        slot.text.color = color;
        slot.rect.localScale = Vector3.one;
        if (!slot.rect.gameObject.activeSelf)
            slot.rect.gameObject.SetActive(true);
    }

    // ------------------------------------------------------------------ uGUI Update Loops (Zero-GC)

    private void UpdateCrosshair(float dt)
    {
        if (_crosshairRoot == null) return;
        bool hudVisible = IsCrosshairVisible;
        bool locked = _lock != null && _lock.IsLocked;

        // ซ่อนเป้าเล็งกึ่งกลางจออัตโนมัติขณะล็อกเป้าหมาย เพื่อให้เหลือเพียงเป้าเพชรสีทองของ TargetLockSystem ชั้นเดียวไม่ซ้อนกัน
        bool showCrosshairArms = hudVisible && !locked;
        if (_crosshairRoot.activeSelf != showCrosshairArms)
            _crosshairRoot.SetActive(showCrosshairArms);

        if (showCrosshairArms)
        {
            const float targetRadius = 10f;
            const float thickness = 2f;
            const float armLen = 7f;
            _currentCrosshairRadius = Mathf.Lerp(_currentCrosshairRadius, targetRadius, Mathf.Clamp01(dt * 18f));

            Color color = new Color(0.92f, 0.96f, 1.0f, 0.90f);
            for (int i = 0; i < _crosshairImages.Length; i++)
                _crosshairImages[i].color = color;

            float offset = _currentCrosshairRadius + armLen * 0.5f;
            _armLeft.anchoredPosition = new Vector2(-offset, 0f);
            _armLeft.sizeDelta = new Vector2(armLen, thickness);
            _armRight.anchoredPosition = new Vector2(offset, 0f);
            _armRight.sizeDelta = new Vector2(armLen, thickness);
            _armTop.anchoredPosition = new Vector2(0f, offset);
            _armTop.sizeDelta = new Vector2(thickness, armLen);
            _armBottom.anchoredPosition = new Vector2(0f, -offset);
            _armBottom.sizeDelta = new Vector2(thickness, armLen);
        }

        if (_hitMarkerGroup != null)
        {
            if (hudVisible && _hitMarkerTimer > 0f)
            {
                _hitMarkerTimer = Mathf.Max(0f, _hitMarkerTimer - dt);
                float alpha = Mathf.Clamp01(_hitMarkerTimer / HitMarkerDuration);
                _hitMarkerGroup.alpha = alpha;
                Color hmColor = _hitMarkerWasCrit ? UITheme.BrushedGoldBright : new Color(1f, 0.36f, 0.24f, 1f);
                for (int i = 0; i < _hitMarkerArms.Length; i++)
                    _hitMarkerArms[i].color = hmColor;
            }
            else if (_hitMarkerGroup.alpha > 0.001f)
            {
                _hitMarkerGroup.alpha = 0f;
            }
        }
    }

    private void UpdateComboWidget(float dt, float now)
    {
        if (_comboRoot == null) return;
        bool show = !SuppressLegacyComboDisplay && !GameplayInput.IsBlocked && _combo > 1;
        if (_comboRoot.activeSelf != show)
            _comboRoot.SetActive(show);
        if (!show) return;

        if (_combo != _lastDisplayedCombo)
        {
            _lastDisplayedCombo = _combo;
            _comboCountText.text = $"x{_combo}";
            _comboCountText.color = _combo >= 10
                ? new Color(1.0f, 0.48f, 0.16f, 1f)
                : (_combo >= 5 ? UITheme.BrushedGoldBright : UITheme.TextPrimary);
        }

        float remainFrac = Mathf.Clamp01(1f - (now - _lastComboTime) / ComboTimeout);
        if (_comboTimerFill != null)
            _comboTimerFill.rectTransform.anchorMax = new Vector2(remainFrac, 1f);

        if (_comboGroup != null)
            _comboGroup.alpha = remainFrac < 0.25f ? Mathf.Clamp01(remainFrac / 0.25f) : 1f;

        if (_comboPunchTimer > 0f)
        {
            _comboPunchTimer = Mathf.Max(0f, _comboPunchTimer - dt);
            float punchT = _comboPunchTimer / 0.18f;
            float s = Mathf.Lerp(1f, 1.24f, punchT);
            _comboRect.localScale = new Vector3(s, s, 1f);
        }
        else if (_comboRect.localScale.x != 1f)
        {
            _comboRect.localScale = Vector3.one;
        }
    }

    private void UpdateGuardDurabilityWidget(float dt)
    {
        if (_guardBarRoot == null || _combat == null || !_combat.IsSpawned) return;

        float maxG = Mathf.Max(1f, _combat.MaxGuardDurability);
        float curG = Mathf.Clamp(_combat.CurrentGuardDurability, 0f, maxG);
        bool broken = _combat.IsGuardBrokenNow;
        bool blocking = _combat.IsBlocking;
        bool show = !GameplayInput.IsBlocked && !_combat.IsDead && !_combat.IsInSafeZoneNow &&
                    (blocking || broken || curG < maxG - 0.5f);

        float targetAlpha = show ? 1f : 0f;
        if (_guardBarGroup != null)
        {
            _guardBarGroup.alpha = Mathf.MoveTowards(_guardBarGroup.alpha, targetAlpha, dt * (show ? 10f : 3.5f));
            bool active = _guardBarGroup.alpha > 0.01f;
            if (_guardBarRoot.activeSelf != active)
                _guardBarRoot.SetActive(active);
            if (!active) return;
        }

        float frac = Mathf.Clamp01(curG / maxG);
        if (_guardBarFill != null)
        {
            _guardBarFill.rectTransform.anchorMax = new Vector2(frac, 1f);
            Color tierCol = _combat.EquippedShieldTier switch
            {
                0 => new Color(0.86f, 0.89f, 0.94f, 1f), // T1 Common Steel
                1 => new Color(0.32f, 0.78f, 1.00f, 1f), // T2 Rare Azure
                2 => new Color(0.78f, 0.45f, 1.00f, 1f), // T3 Epic Amethyst
                3 => new Color(1.00f, 0.80f, 0.24f, 1f), // T4 Legendary Gold
                _ => new Color(0.66f, 0.76f, 0.86f, 1f)  // No Shield Bare Guard
            };
            if (broken)
            {
                float flash = 0.55f + 0.45f * Mathf.Sin(Time.unscaledTime * 11f);
                _guardBarFill.color = Color.Lerp(new Color(0.88f, 0.16f, 0.14f, 1f), new Color(1f, 0.48f, 0.20f, 1f), flash);
            }
            else if (frac < 0.28f)
            {
                _guardBarFill.color = new Color(1.0f, 0.36f, 0.20f, 1f);
            }
            else if (blocking && _combat.IsInParryWindow)
            {
                _guardBarFill.color = new Color(0.35f, 1.0f, 1.0f, 1f);
            }
            else
            {
                _guardBarFill.color = tierCol;
            }
        }

        int curInt = Mathf.RoundToInt(curG);
        int maxInt = Mathf.RoundToInt(maxG);
        int tierInt = _combat.EquippedShieldTier;
        if (_guardBarLabel != null && (curInt != _lastGuardVal || maxInt != _lastGuardMax || tierInt != _lastGuardTier || broken != _lastGuardBroken))
        {
            _lastGuardVal = curInt;
            _lastGuardMax = maxInt;
            _lastGuardTier = tierInt;
            _lastGuardBroken = broken;

            if (broken)
            {
                _guardBarLabel.text = GameLocalization.Tf("GUARD BROKEN  ({0}/{1})", "โล่แตก! กำลังฟื้น ({0}/{1})", curInt, maxInt);
                _guardBarLabel.color = new Color(1.0f, 0.42f, 0.30f, 1f);
            }
            else
            {
                _guardBarLabel.text = $"{_combat.GuardTierDisplayName}  •  {curInt} / {maxInt}";
                _guardBarLabel.color = UITheme.TextPrimary;
            }
        }
    }

    private void BuildGuardDurabilityWidget(Transform parent, Font font)
    {
        var go = new GameObject("GuardDurabilityGauge", typeof(RectTransform), typeof(CanvasGroup));
        go.transform.SetParent(parent, false);
        _guardBarRoot = go;
        _guardBarGroup = go.GetComponent<CanvasGroup>();
        _guardBarGroup.alpha = 0f;

        var rt = (RectTransform)go.transform;
        rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
        rt.anchoredPosition = new Vector2(0f, -148f);
        rt.sizeDelta = new Vector2(246f, 34f);

        var bg = MakeHudImage(rt, "Bg", new Color(0.05f, 0.055f, 0.08f, 0.80f), Vector2.zero, Vector2.zero);
        UITheme.ApplySlicedStyle(bg, new Color(0.05f, 0.055f, 0.08f, 0.80f));
        StretchFull(bg.rectTransform);

        var border = MakeHudImage(rt, "Border", new Color(0.84f, 0.72f, 0.42f, 0.72f), Vector2.zero, Vector2.zero);
        UITheme.ApplyDoubleGoldBorder(border, new Color(0.84f, 0.72f, 0.42f, 0.72f));
        StretchFull(border.rectTransform);

        _guardBarLabel = MakeHudText(rt, "Label", "GUARD", font, 11, FontStyle.Bold, TextAnchor.MiddleCenter,
            UITheme.TextPrimary, new Vector2(0f, 6f), new Vector2(236f, 16f), new Vector2(0.5f, 0.5f));
        UITheme.AddOutline(_guardBarLabel.gameObject);

        var barTrack = MakeHudImage(rt, "Track", new Color(0.11f, 0.13f, 0.19f, 0.94f), Vector2.zero, Vector2.zero);
        barTrack.rectTransform.anchorMin = new Vector2(0f, 0f);
        barTrack.rectTransform.anchorMax = new Vector2(1f, 0f);
        barTrack.rectTransform.pivot = new Vector2(0.5f, 0f);
        barTrack.rectTransform.offsetMin = new Vector2(10f, 6f);
        barTrack.rectTransform.offsetMax = new Vector2(-10f, 13f);

        _guardBarFill = MakeHudImage(barTrack.rectTransform, "Fill", Color.white, Vector2.zero, Vector2.zero);
        _guardBarFill.sprite = UITheme.GetFillSprite();
        StretchFull(_guardBarFill.rectTransform);

        _guardBarRoot.SetActive(false);
    }

    private void UpdatePooledPopups(float now)
    {
        if (_popupPool == null) return;
        bool blocked = GameplayInput.IsBlocked;
        var cam = MultiplayerPerformanceManager.CachedMainCamera;

        for (int i = 0; i < _popupPool.Length; i++)
        {
            ref PooledPopup slot = ref _popupPool[i];
            if (!slot.active) continue;

            float age = now - slot.startedAt;
            if (age >= PopupLifetime)
            {
                slot.active = false;
                slot.target = null;
                slot.rect.gameObject.SetActive(false);
                continue;
            }

            if (blocked || cam == null)
            {
                if (slot.rect.gameObject.activeSelf) slot.rect.gameObject.SetActive(false);
                continue;
            }

            Vector3 worldBase = slot.target != null ? slot.target.position : slot.fallbackWorldPos;
            if (slot.target != null) slot.fallbackWorldPos = worldBase;

            float t = Mathf.Clamp01(age / PopupLifetime);
            Vector3 screen = cam.WorldToScreenPoint(worldBase + Vector3.up * (1.55f + t * 0.95f));
            float maxVis = slot.maxVisibleDistance > 0f ? slot.maxVisibleDistance : NormalDamageVisualRange;
            if (screen.z <= 0f || screen.z > maxVis)
            {
                if (slot.rect.gameObject.activeSelf) slot.rect.gameObject.SetActive(false);
                continue;
            }

            if (!slot.rect.gameObject.activeSelf) slot.rect.gameObject.SetActive(true);

            RectTransformUtility.ScreenPointToLocalPointInRectangle(_canvasRect, screen, null, out Vector2 localPt);
            slot.rect.anchoredPosition = localPt + slot.screenJitter + new Vector2(0f, t * 24f);

            float scale = slot.isCrit
                ? (t < 0.16f ? Mathf.Lerp(0.65f, 1.32f, t / 0.16f) : Mathf.Lerp(1.32f, 1.0f, (t - 0.16f) / 0.84f))
                : (t < 0.12f ? Mathf.Lerp(0.85f, 1.08f, t / 0.12f) : 1.0f);
            slot.rect.localScale = new Vector3(scale, scale, 1f);

            float alpha = t > 0.62f ? Mathf.Clamp01(1f - (t - 0.62f) / 0.38f) : 1f;
            Color c = slot.baseColor;
            c.a = alpha;
            slot.text.color = c;
        }
    }

    // ------------------------------------------------------------------ uGUI Construction

    private void BuildHud()
    {
        Font font = UITheme.GetFont();

        _canvasGo = new GameObject("CombatHudCanvas");
        _canvasGo.transform.SetParent(transform, false);
        UITheme.ConfigureCanvas(_canvasGo, UISortOrder.CombatHud, addRaycaster: false);
        _canvasRect = (RectTransform)_canvasGo.transform;

        BuildCrosshair(_canvasRect);
        BuildComboWidget(_canvasRect, font);
        BuildGuardDurabilityWidget(_canvasRect, font);
        BuildPopupPool(_canvasRect, font);
    }

    private void BuildCrosshair(Transform parent)
    {
        _crosshairRoot = new GameObject("TacticalCrosshair", typeof(RectTransform));
        _crosshairRoot.transform.SetParent(parent, false);
        var crt = (RectTransform)_crosshairRoot.transform;
        crt.anchorMin = crt.anchorMax = crt.pivot = new Vector2(0.5f, 0.5f);
        crt.anchoredPosition = Vector2.zero;
        crt.sizeDelta = new Vector2(64f, 64f);

        Image left = MakeHudImage(crt, "ArmLeft", Color.white, Vector2.zero, new Vector2(7f, 2f));
        Image right = MakeHudImage(crt, "ArmRight", Color.white, Vector2.zero, new Vector2(7f, 2f));
        Image top = MakeHudImage(crt, "ArmTop", Color.white, Vector2.zero, new Vector2(2f, 7f));
        Image bottom = MakeHudImage(crt, "ArmBottom", Color.white, Vector2.zero, new Vector2(2f, 7f));
        Image dot = MakeHudImage(crt, "CenterDot", Color.white, Vector2.zero, new Vector2(3f, 3f));

        _armLeft = left.rectTransform;
        _armRight = right.rectTransform;
        _armTop = top.rectTransform;
        _armBottom = bottom.rectTransform;
        _crosshairImages = new[] { left, right, top, bottom, dot };

        for (int i = 0; i < _crosshairImages.Length; i++)
            UITheme.AddShadow(_crosshairImages[i].gameObject, 1f);

        // Hit-Marker X-flash (วางบน parent โดยตรงเพื่อให้วาบแจ้งเตือนตอนตีโดนได้แม้ซ่อนกากบาทกลางจอตอนล็อกเป้า)
        var hmGo = new GameObject("HitMarker", typeof(RectTransform), typeof(CanvasGroup));
        hmGo.transform.SetParent(parent, false);
        var hmRt = (RectTransform)hmGo.transform;
        hmRt.anchorMin = hmRt.anchorMax = hmRt.pivot = new Vector2(0.5f, 0.5f);
        hmRt.anchoredPosition = Vector2.zero;
        hmRt.sizeDelta = new Vector2(36f, 36f);
        _hitMarkerGroup = hmGo.GetComponent<CanvasGroup>();
        _hitMarkerGroup.alpha = 0f;

        _hitMarkerArms = new Image[4];
        Vector2[] dirs = { new Vector2(-1f, 1f), new Vector2(1f, 1f), new Vector2(-1f, -1f), new Vector2(1f, -1f) };
        float[] angles = { 45f, -45f, -45f, 45f };
        for (int i = 0; i < 4; i++)
        {
            var arm = MakeHudImage(hmRt, $"HitArm_{i}", UITheme.BrushedGoldBright, dirs[i] * 8f, new Vector2(8f, 2.2f));
            arm.rectTransform.localEulerAngles = new Vector3(0f, 0f, angles[i]);
            _hitMarkerArms[i] = arm;
        }
    }

    private void BuildComboWidget(Transform parent, Font font)
    {
        var go = new GameObject("ComboCounter", typeof(RectTransform), typeof(CanvasGroup));
        go.transform.SetParent(parent, false);
        _comboRoot = go;
        _comboRect = (RectTransform)go.transform;
        _comboGroup = go.GetComponent<CanvasGroup>();
        _comboRect.anchorMin = _comboRect.anchorMax = _comboRect.pivot = new Vector2(0.5f, 0.5f);
        _comboRect.anchoredPosition = new Vector2(0f, -72f);
        _comboRect.sizeDelta = new Vector2(168f, 52f);

        var bg = MakeHudImage(_comboRect, "Bg", new Color(0.042f, 0.048f, 0.070f, 0.82f), Vector2.zero, Vector2.zero);
        UITheme.ApplySlicedStyle(bg, new Color(0.042f, 0.048f, 0.070f, 0.82f));
        StretchFull(bg.rectTransform);

        var border = MakeHudImage(_comboRect, "GoldBorder", UITheme.BrushedGold, Vector2.zero, Vector2.zero);
        UITheme.ApplyDoubleGoldBorder(border, new Color(UITheme.BrushedGold.r, UITheme.BrushedGold.g, UITheme.BrushedGold.b, 0.75f));
        StretchFull(border.rectTransform);

        var caption = MakeHudText(_comboRect, "Caption", "COMBO", font, 11, FontStyle.Bold, TextAnchor.MiddleLeft,
            UITheme.BrushedGoldBright, new Vector2(14f, 4f), new Vector2(68f, 24f), new Vector2(0f, 0.5f));
        UITheme.AddShadow(caption.gameObject, 1f);

        _comboCountText = MakeHudText(_comboRect, "Count", "x2", font, 24, FontStyle.Bold, TextAnchor.MiddleRight,
            UITheme.TextPrimary, new Vector2(-14f, 4f), new Vector2(84f, 32f), new Vector2(1f, 0.5f));
        UITheme.AddOutline(_comboCountText.gameObject);

        // แถบเวลาคงเหลือของคอมโบด้านล่างสุด
        var barBg = MakeHudImage(_comboRect, "TimerBg", new Color(0.12f, 0.14f, 0.20f, 0.9f), Vector2.zero, Vector2.zero);
        barBg.rectTransform.anchorMin = new Vector2(0f, 0f);
        barBg.rectTransform.anchorMax = new Vector2(1f, 0f);
        barBg.rectTransform.pivot = new Vector2(0.5f, 0f);
        barBg.rectTransform.offsetMin = new Vector2(10f, 6f);
        barBg.rectTransform.offsetMax = new Vector2(-10f, 10f);

        _comboTimerFill = MakeHudImage(barBg.rectTransform, "TimerFill", UITheme.BrushedGoldBright, Vector2.zero, Vector2.zero);
        _comboTimerFill.sprite = UITheme.GetFillSprite();
        StretchFull(_comboTimerFill.rectTransform);

        _comboRoot.SetActive(false);
    }

    private void BuildPopupPool(Transform parent, Font font)
    {
        var poolRoot = new GameObject("DamagePopupPool", typeof(RectTransform));
        poolRoot.transform.SetParent(parent, false);
        StretchFull((RectTransform)poolRoot.transform);

        _popupPool = new PooledPopup[PopupPoolSize];
        for (int i = 0; i < PopupPoolSize; i++)
        {
            var go = new GameObject($"Popup_{i}", typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
            go.transform.SetParent(poolRoot.transform, false);
            var rt = (RectTransform)go.transform;
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = new Vector2(260f, 42f);

            var txt = go.GetComponent<Text>();
            txt.font = font;
            txt.fontSize = 20;
            txt.fontStyle = FontStyle.Bold;
            txt.alignment = TextAnchor.MiddleCenter;
            txt.horizontalOverflow = HorizontalWrapMode.Overflow;
            txt.verticalOverflow = VerticalWrapMode.Overflow;
            txt.raycastTarget = false;
            UITheme.AddOutline(go, new Color(0f, 0f, 0f, 0.88f), 1.25f);
            UITheme.AddShadow(go, 1.8f);

            go.SetActive(false);
            _popupPool[i] = new PooledPopup
            {
                active = false,
                rect = rt,
                text = txt
            };
        }
    }

    private static Image MakeHudImage(Transform parent, string name, Color color, Vector2 pos, Vector2 size)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        go.transform.SetParent(parent, false);
        var rt = (RectTransform)go.transform;
        rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
        rt.anchoredPosition = pos;
        rt.sizeDelta = size;
        var img = go.GetComponent<Image>();
        img.color = color;
        img.raycastTarget = false;
        return img;
    }

    private static Text MakeHudText(Transform parent, string name, string content, Font font, int size, FontStyle style,
        TextAnchor align, Color color, Vector2 pos, Vector2 sizeDelta, Vector2 anchorPivot)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
        go.transform.SetParent(parent, false);
        var rt = (RectTransform)go.transform;
        rt.anchorMin = rt.anchorMax = rt.pivot = anchorPivot;
        rt.anchoredPosition = pos;
        rt.sizeDelta = sizeDelta;
        var txt = go.GetComponent<Text>();
        txt.font = font;
        txt.fontSize = size;
        txt.fontStyle = style;
        txt.alignment = align;
        txt.color = color;
        txt.text = content;
        txt.raycastTarget = false;
        return txt;
    }

    private static void StretchFull(RectTransform rt)
    {
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = Vector2.zero;
        rt.offsetMax = Vector2.zero;
    }
}
