using System.Collections.Generic;
using System.Reflection;
using Fusion;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Interactive Networked Practice Dummy (using Blink DummyTarget 3D model) inheriting from EnemyNPC.
///   - Works 100% natively with ALL GreatSword combos, heavy attacks, skills, Elara Mage bolts, Mage skills, and TargetLock!
///   - Never moves, never attacks, never dies (auto-refills HP so you can practice infinitely!).
///   - Tactile spring-wobble recoil on hit + wood/spark burst VFX + live Grimoire World-Space DPS Meter overhead!
/// </summary>
public class TrainingDummyNPC : EnemyNPC
{
    private const int DummyMaxHp = 999999;

    private static readonly FieldInfo BasePersonalRingField =
        typeof(EnemyNPC).GetField("_personalZoneRing", BindingFlags.Instance | BindingFlags.NonPublic);
    private static readonly FieldInfo BaseBodyRendererField =
        typeof(EnemyNPC).GetField("bodyRenderer", BindingFlags.Instance | BindingFlags.NonPublic);
    private static readonly FieldInfo BaseAnimatorField =
        typeof(EnemyNPC).GetField("animator", BindingFlags.Instance | BindingFlags.NonPublic);

    [SerializeField] private Transform visualPivot;

    public bool IsLocalFallback { get; private set; }
    public override bool IsLocalDummyFallback => IsLocalFallback;
    protected override bool ShouldCreateWorldHealthBar => false;
    protected override bool ShouldCreatePersonalZoneRing => false;

    private Vector3 _anchorPos;
    private Quaternion _anchorRot;
    private int _prevHpSnapshot = DummyMaxHp;
    private bool _listenersWired;

    // Tactile spring-damped hit wobble
    private Vector2 _wobbleAngle;
    private Vector2 _wobbleVel;

    // Live DPS Meter tracking (client-side visual readout)
    private readonly List<(float time, int dmg)> _recentHits = new List<(float, int)>(32);
    private int _sessionTotalDmg;
    private int _sessionHitCount;
    private int _lastHitDmg;
    private float _lastHitTime = -100f;
    private Canvas _dpsCanvas;
    private Text _dpsTopText;
    private Text _dpsSubText;
    private CanvasGroup _dpsGroup;

    public void InitializeAsLocalFallback()
    {
        IsLocalFallback = true;
        IsSpawned = true;
        BaseAnimatorField?.SetValue(this, null);
        BaseBodyRendererField?.SetValue(this, null);
        MaxHealth = DummyMaxHp;
        AttackDamage = 0;
        Defense = 0;
        _anchorPos = transform.position;
        _anchorRot = transform.rotation;

        if (visualPivot == null)
        {
            Transform vr = transform.Find("VisualRoot");
            visualPivot = vr != null ? vr : (transform.childCount > 0 ? transform.GetChild(0) : null);
        }

        if (!EnemyNPC.All.Contains(this))
            EnemyNPC.All.Add(this);

        DestroyStrayEnemyWorldHealthBar();

        EnsureDpsMeterUI();
    }

    private void DestroyStrayEnemyWorldHealthBar()
    {
        var strayBar = GetComponent<EnemyWorldHealthBar>();
        if (strayBar != null) Destroy(strayBar);
        Transform hpCanvas = transform.Find("EnemyWorldHealthBarCanvas");
        if (hpCanvas != null) Destroy(hpCanvas.gameObject);
    }

    private void OnDestroy()
    {
        if (IsLocalFallback)
            EnemyNPC.All.Remove(this);
    }

    public void ApplyLocalFallbackHit(int damage, bool isCrit, Vector3 hitPoint, Vector3 hitDir)
    {
        int dmg = Mathf.Max(1, damage);
        Color popCol = isCrit ? new Color(1f, 0.85f, 0.22f, 1f) : Color.white;
        FloatingDamagePopup.SpawnWarning(hitPoint + Vector3.up * 0.45f, isCrit ? $"{dmg}!" : dmg.ToString(), popCol, isBoss: false);
        ApplyDummyHitVisual(dmg, hitDir.sqrMagnitude > 0.01f ? hitDir.normalized : transform.forward);
    }

    public override void Spawned()
    {
        // Prevent base EnemyNPC from auto-driving primitive visuals or health bars on the wooden dummy
        BaseAnimatorField?.SetValue(this, null);
        BaseBodyRendererField?.SetValue(this, null);

        MaxHealth = DummyMaxHp;
        AttackDamage = 0;
        Defense = 0;
        IsBoss = false;

        base.Spawned();

        if (visualPivot == null)
        {
            Transform vr = transform.Find("VisualRoot");
            visualPivot = vr != null ? vr : (transform.childCount > 0 ? transform.GetChild(0) : null);
        }

        _anchorPos = transform.position;
        _anchorRot = transform.rotation;

        if (Object != null && Object.HasStateAuthority)
        {
            HomePosition = _anchorPos;
            CurrentHealth = DummyMaxHp;
            State = NpcState.Idle;
            TargetId = default;
            _prevHpSnapshot = DummyMaxHp;
        }

        // ทำลายหลอดเลือดมอนสเตอร์และวงกลมพื้นหากหลงเหลือ (หุ่นซ้อมใช้เฉพาะป้ายเหนือหัวของตัวเอง ไม่ให้ตีกันจนกระพริบ!)
        DestroyStrayEnemyWorldHealthBar();
        if (BasePersonalRingField != null && BasePersonalRingField.GetValue(this) is LineRenderer lr)
            lr.enabled = false;

        if (!_listenersWired)
        {
            _listenersWired = true;
            onHit.RemoveListener(HandleDummyOnHit);
            onHit.AddListener(HandleDummyOnHit);
            onDeath.RemoveListener(HandleDummyOnDeath);
            onDeath.AddListener(HandleDummyOnDeath);
        }

        EnsureDpsMeterUI();
    }

    public override void FixedUpdateNetwork()
    {
        if (Object == null || !Object.IsValid || !Object.HasStateAuthority) return;

        // Keep dummy pinned cleanly in place, immortal, and never running combat AI
        transform.position = _anchorPos;
        transform.rotation = _anchorRot;
        TargetId = default;
        if (State != NpcState.Idle) State = NpcState.Idle;

        if (CurrentHealth < DummyMaxHp - 80000 || (CurrentHealth < DummyMaxHp && Time.time - _lastHitTime >= 5.0f))
        {
            CurrentHealth = DummyMaxHp;
            _prevHpSnapshot = DummyMaxHp;
        }
    }

    private void LateUpdate()
    {
        // Damped spring wobble on VisualRoot
        if (visualPivot != null && (_wobbleAngle.sqrMagnitude > 0.0001f || _wobbleVel.sqrMagnitude > 0.0001f))
        {
            float dt = Mathf.Min(Time.deltaTime, 0.05f);
            const float stiffness = 195f;
            const float damping = 13.5f;
            Vector2 accel = -stiffness * _wobbleAngle - damping * _wobbleVel;
            _wobbleVel += accel * dt;
            _wobbleAngle += _wobbleVel * dt;
            visualPivot.localRotation = Quaternion.Euler(_wobbleAngle.x, 0f, _wobbleAngle.y);
        }

        UpdateDpsMeterVisual();
    }

    private void HandleDummyOnHit()
    {
        if (Object == null || !Object.IsValid || !Object.HasStateAuthority) return;

        int delta = Mathf.Max(1, _prevHpSnapshot - CurrentHealth);
        if (CurrentHealth < DummyMaxHp - 80000)
            CurrentHealth = DummyMaxHp;
        _prevHpSnapshot = CurrentHealth;

        Vector3 pushDir = transform.forward;
        PlayerCombat nearest = null;
        float best = 18f;
        for (int i = 0; i < PlayerCombat.All.Count; i++)
        {
            var p = PlayerCombat.All[i];
            if (p == null || !p.IsSpawned || p.IsDead) continue;
            float d = Vector3.Distance(transform.position, p.transform.position);
            if (d < best) { best = d; nearest = p; }
        }
        if (nearest != null)
        {
            Vector3 d = transform.position - nearest.transform.position;
            d.y = 0f;
            if (d.sqrMagnitude > 0.01f) pushDir = d.normalized;
        }

        RPC_DummyHitReaction(delta, pushDir);
    }

    private void HandleDummyOnDeath()
    {
        if (Object == null || !Object.IsValid || !Object.HasStateAuthority) return;
        // Immortal training dummy: bounce back immediately if hit by GM One-Hit Kill!
        CurrentHealth = DummyMaxHp;
        _prevHpSnapshot = DummyMaxHp;
        State = NpcState.Idle;
        RPC_DummyHitReaction(9999, transform.forward);
    }

    [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
    public void RPC_DummyHitReaction(int damage, Vector3 pushDir)
    {
        ApplyDummyHitVisual(damage, pushDir);
    }

    private void ApplyDummyHitVisual(int damage, Vector3 pushDir)
    {
        float now = Time.time;
        if (now - _lastHitTime > 5.5f)
        {
            _recentHits.Clear();
            _sessionTotalDmg = 0;
            _sessionHitCount = 0;
        }
        _lastHitTime = now;
        _lastHitDmg = Mathf.Max(1, damage);
        _sessionTotalDmg += _lastHitDmg;
        _sessionHitCount++;
        _recentHits.Add((now, _lastHitDmg));

        // Convert world push direction into local tilt impulse for juicy wooden recoil!
        Vector3 localDir = transform.InverseTransformDirection(pushDir);
        _wobbleVel += new Vector2(localDir.z * 260f, -localDir.x * 260f);

        BossVfxFactory.SpawnWeaponClashSparks(transform.position + Vector3.up * 1.15f, new Color(1.0f, 0.86f, 0.42f, 1f), 16);
    }

    private float ComputeDummyOverheadLocalY()
    {
        float localTopY = 2.15f;
        if (BodyCollider != null)
            localTopY = Mathf.Max(localTopY, BodyCollider.bounds.max.y - transform.position.y);
        if (visualPivot != null)
        {
            var rends = visualPivot.GetComponentsInChildren<Renderer>(false);
            for (int i = 0; i < rends.Length; i++)
            {
                var r = rends[i];
                if (r == null || r is ParticleSystemRenderer || r is LineRenderer || r is TrailRenderer) continue;
                float top = r.bounds.max.y - transform.position.y;
                if (top > localTopY && top < 4.5f) localTopY = top;
            }
        }
        float scaleY = Mathf.Max(0.25f, Mathf.Abs(transform.lossyScale.y));
        return (localTopY + 0.48f) / scaleY;
    }

    private void EnsureDpsMeterUI()
    {
        if (_dpsCanvas != null) return;
        Font font = UITheme.GetFont();

        var cGo = new GameObject("DummyDpsMeterCanvas", typeof(Canvas), typeof(CanvasScaler));
        cGo.transform.SetParent(transform, false);
        cGo.transform.localPosition = new Vector3(0f, ComputeDummyOverheadLocalY(), 0f);
        cGo.transform.localScale = Vector3.one * 0.0056f;
        _dpsCanvas = cGo.GetComponent<Canvas>();
        _dpsCanvas.renderMode = RenderMode.WorldSpace;
        _dpsCanvas.sortingOrder = UISortOrder.WorldHealthBar;
        var crt = (RectTransform)cGo.transform;
        crt.sizeDelta = new Vector2(310f, 74f);

        var bgGo = new GameObject("DpsBg", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(CanvasGroup));
        bgGo.transform.SetParent(cGo.transform, false);
        var brt = (RectTransform)bgGo.transform;
        brt.anchorMin = Vector2.zero;
        brt.anchorMax = Vector2.one;
        brt.offsetMin = Vector2.zero;
        brt.offsetMax = Vector2.zero;
        var bgImg = bgGo.GetComponent<Image>();
        Sprite plaque = GrimoireTheme.GetTooltipDarkSprite() ?? GrimoireTheme.GetWoodPlaqueSprite();
        if (plaque != null) GrimoireTheme.ApplySliced(bgImg, plaque, new Color(0.95f, 0.92f, 0.86f, 0.94f));
        else UITheme.ApplySlicedStyle(bgImg, new Color(0.08f, 0.06f, 0.07f, 0.90f));
        _dpsGroup = bgGo.GetComponent<CanvasGroup>();
        _dpsGroup.alpha = 0f;

        var topGo = new GameObject("DpsTop", typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
        topGo.transform.SetParent(bgGo.transform, false);
        var trt = (RectTransform)topGo.transform;
        trt.anchorMin = new Vector2(0f, 0.46f);
        trt.anchorMax = new Vector2(1f, 0.96f);
        trt.offsetMin = new Vector2(12f, 0f);
        trt.offsetMax = new Vector2(-12f, 0f);
        _dpsTopText = topGo.GetComponent<Text>();
        _dpsTopText.font = font;
        _dpsTopText.fontSize = 23;
        _dpsTopText.fontStyle = FontStyle.Bold;
        _dpsTopText.alignment = TextAnchor.MiddleCenter;
        _dpsTopText.color = GrimoireTheme.BrassGoldBright;
        GameLocalization.EnsureThaiVerticalSafe(_dpsTopText);
        UITheme.AddOutline(topGo);

        var subGo = new GameObject("DpsSub", typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
        subGo.transform.SetParent(bgGo.transform, false);
        var srt = (RectTransform)subGo.transform;
        srt.anchorMin = new Vector2(0f, 0.06f);
        srt.anchorMax = new Vector2(1f, 0.48f);
        srt.offsetMin = new Vector2(12f, 0f);
        srt.offsetMax = new Vector2(-12f, 0f);
        _dpsSubText = subGo.GetComponent<Text>();
        _dpsSubText.font = font;
        _dpsSubText.fontSize = 16;
        _dpsSubText.fontStyle = FontStyle.Bold;
        _dpsSubText.alignment = TextAnchor.MiddleCenter;
        _dpsSubText.color = Color.white;
        GameLocalization.EnsureThaiVerticalSafe(_dpsSubText);
        UITheme.AddOutline(subGo);

        cGo.SetActive(false);
    }

    private void UpdateDpsMeterVisual()
    {
        if (_dpsCanvas == null) return;

        Camera cam = MultiplayerPerformanceManager.CachedMainCamera;
        bool inCombatWindow = _sessionHitCount > 0 && (Time.time - _lastHitTime) <= 5.5f;
        bool nearPlayer = cam != null && (cam.transform.position - transform.position).sqrMagnitude <= 18f * 18f;
        bool visible = inCombatWindow || nearPlayer;

        if (_dpsCanvas.gameObject.activeSelf != visible)
            _dpsCanvas.gameObject.SetActive(visible);
        if (!visible) return;

        if (cam != null)
            _dpsCanvas.transform.rotation = cam.transform.rotation;

        if (!inCombatWindow)
        {
            if (_dpsTopText != null)
                _dpsTopText.text = GameLocalization.T("Training Dummy", "หุ่นซ้อมดาเมจ");
            if (_dpsSubText != null)
                _dpsSubText.text = GameLocalization.T("Attack to test DPS", "โจมตีเพื่อวัดดาเมจ");
            if (_dpsGroup != null)
                _dpsGroup.alpha = 0.86f;
            return;
        }

        // Compute 5-second rolling DPS
        float cutoff = Time.time - 5.0f;
        int windowDmg = 0;
        float oldest = Time.time;
        for (int i = _recentHits.Count - 1; i >= 0; i--)
        {
            if (_recentHits[i].time < cutoff) { _recentHits.RemoveAt(i); continue; }
            windowDmg += _recentHits[i].dmg;
            if (_recentHits[i].time < oldest) oldest = _recentHits[i].time;
        }
        float span = Mathf.Max(1.0f, Time.time - oldest);
        int dps = Mathf.RoundToInt(windowDmg / span);

        if (_dpsTopText != null) _dpsTopText.text = $"DPS: {dps:N0} /s";
        if (_dpsSubText != null) _dpsSubText.text = $"Last: {_lastHitDmg:N0}  •  Total: {_sessionTotalDmg:N0} ({_sessionHitCount})";
        if (_dpsGroup != null)
            _dpsGroup.alpha = 1f;
    }
}
