using System.Collections.Generic;
using Fusion;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Elemental Status Effects applied by World Boss skills (Burn / Chill / Necro Curse / Soul Drain),
/// safe physical Knockback/Pull, live Debuff HUD Pills, and non-blocking Cinematic Boss Banners
/// ("PHASE II — AWAKENED" &amp; "BOSS DEFEATED") — 100% Photon Fusion Shared Mode safe!
/// </summary>
public enum BossStatusType : byte
{
    None = 0,
    Burn = 1,       // DragonFly: fire DoT ticks + flame aura
    Chill = 2,      // The Unknown: -28% move speed + frost aura
    Curse = 3,      // Lord of the Death: necrotic DoT + emerald curse aura
    SoulDrain = 4   // Purple Eater: -16% move speed + purple soul siphon aura
}

[DisallowMultipleComponent]
public class BossStatusEffectController : MonoBehaviour
{
    public static BossStatusEffectController LocalInstance { get; private set; }

    private struct ActiveStatus
    {
        public BossStatusType type;
        public float expiresAt;
        public float nextTickAt;
        public int dmgPerTick;
        public NetworkId sourceNpcId;
        public ParticleSystem auraPs;
    }

    private PlayerCombat _combat;
    private PlayerCapsule _capsule;
    private CharacterController _cc;
    private readonly List<ActiveStatus> _statuses = new List<ActiveStatus>(4);
    private bool _wasDashing;

    public bool HasActiveDebuffs => _statuses.Count > 0;
    public bool IsCursed
    {
        get
        {
            for (int i = 0; i < _statuses.Count; i++)
                if (_statuses[i].type == BossStatusType.Curse) return true;
            return false;
        }
    }
    public float HealingEfficiencyMultiplier => IsCursed ? 0.50f : 1.0f;

    public bool CleanseAllStatuses()
    {
        if (_statuses.Count == 0) return false;
        ClearAllStatuses();
        FloatingDamagePopup.SpawnWarning(transform.position + Vector3.up * 2.1f,
            GameLocalization.T("PURIFIED!", "ล้างคำสาปแล้ว!"), new Color(0.45f, 1.0f, 0.78f, 1f), isBoss: false);
        BossVfxFactory.SpawnImpactBurst(transform.position, 1.8f, Color.white, new Color(0.35f, 1.0f, 0.75f, 1f), 22);
        return true;
    }

    // Gentle Pull / Knockback impulse state (applied smoothly in Update without breaking CC/SafeZone)
    private Vector3 _pullCenter;
    private float _pullSpeed;
    private float _pullUntil;

    // UI elements (Debuff pills + Cinematic Phase 2 / Boss Defeated Banner)
    private Canvas _canvas;
    private RectTransform _debuffBarRoot;
    private readonly List<DebuffPillUI> _debuffPills = new List<DebuffPillUI>(4);
    private CanvasGroup _bannerGroup;
    private Text _bannerTitleText;
    private Text _bannerSubText;
    private Image _bannerAccentLine;
    private float _bannerTimer;
    private float _bannerTotal;
    private GameObject _aggroPillRoot;
    private Text _aggroPillText;
    private GameObject _coopAggroBeacon;
    private float _nextAggroScanAt;

    private struct DebuffPillUI
    {
        public GameObject root;
        public Image bg;
        public Text label;
    }

    public static BossStatusEffectController EnsureFor(PlayerCombat combat)
    {
        if (combat == null || !combat.IsLocallyControlled) return null;
        var existing = combat.GetComponent<BossStatusEffectController>();
        if (existing != null) return existing;
        return combat.gameObject.AddComponent<BossStatusEffectController>();
    }

    public static void ShowCinematicBannerLocal(string title, string subtitle, Color accentColor, float duration = 3.2f)
    {
        if (LocalInstance == null && PlayerCombat.Local != null)
            EnsureFor(PlayerCombat.Local);
        LocalInstance?.ShowBannerInternal(title, subtitle, accentColor, duration);
    }

    private void Awake()
    {
        _combat = GetComponent<PlayerCombat>();
        _capsule = GetComponent<PlayerCapsule>();
        _cc = GetComponent<CharacterController>();
        if (_combat != null && _combat.IsLocallyControlled)
        {
            LocalInstance = this;
            BuildOverlayUI();
        }
    }

    private void OnDestroy()
    {
        if (LocalInstance == this) LocalInstance = null;
        ClearAllStatuses();
        if (_canvas != null) Destroy(_canvas.gameObject);
        if (_coopAggroBeacon != null) Destroy(_coopAggroBeacon);
    }

    public void ApplyStatus(BossStatusType type, float duration, int damagePerTick, NetworkId sourceNpcId)
    {
        if (type == BossStatusType.None || duration <= 0.1f) return;
        if (_combat == null || !_combat.IsSpawned || _combat.IsDead) return;
        if (SafeZone.IsPlayerInAnySafeZone(_combat)) return;

        float now = Time.time;
        for (int i = 0; i < _statuses.Count; i++)
        {
            if (_statuses[i].type == type)
            {
                var st = _statuses[i];
                st.expiresAt = Mathf.Max(st.expiresAt, now + duration);
                if (damagePerTick > st.dmgPerTick) st.dmgPerTick = damagePerTick;
                st.sourceNpcId = sourceNpcId;
                _statuses[i] = st;
                return;
            }
        }

        Color c1, c2;
        GetStatusColors(type, out c1, out c2);
        ParticleSystem aura = BossVfxFactory.SpawnLoopingStatusAura(transform, c1, c2, $"StatusAura_{type}");

        _statuses.Add(new ActiveStatus
        {
            type = type,
            expiresAt = now + duration,
            nextTickAt = now + 1.0f,
            dmgPerTick = Mathf.Max(0, damagePerTick),
            sourceNpcId = sourceNpcId,
            auraPs = aura
        });
    }

    /// <summary>Safely knocks the local player backward (e.g. Minotaur Charge / Earthshaker / Dragon Dive) with wall &amp; SafeZone guards.</summary>
    public void ApplySafeKnockback(Vector3 awayDir, float distance)
    {
        if (_combat == null || !_combat.IsSpawned || _combat.IsDead) return;
        if (SafeZone.IsPlayerInAnySafeZone(_combat)) return;
        Vector3 dir = new Vector3(awayDir.x, 0f, awayDir.z);
        if (dir.sqrMagnitude < 0.001f) dir = -transform.forward;
        dir.Normalize();

        float safeDist = Mathf.Clamp(distance, 0.5f, 5.5f);
        if (Physics.Raycast(transform.position + Vector3.up * 0.9f, dir, out RaycastHit hit, safeDist + 0.55f, ~0, QueryTriggerInteraction.Ignore))
        {
            if (!hit.collider.transform.IsChildOf(transform) && hit.collider.GetComponentInParent<EnemyNPC>() == null)
                safeDist = Mathf.Max(0f, hit.distance - 0.55f);
        }
        if (safeDist <= 0.1f) return;

        Vector3 dest = transform.position + dir * safeDist;
        if (SafeZone.IsPointInAnySafeZone(dest, 0.4f)) return;

        if (_cc != null && _cc.enabled)
            _cc.Move(dir * safeDist);
        else
            transform.position = dest;

        if (PlayerFollowCamera.Active != null)
            PlayerFollowCamera.Active.TriggerDirectionalShake(dir, 0.36f, 0.22f, 2.2f);
    }

    /// <summary>Gently pulls the local player toward a boss vortex (e.g. Purple Eater Phase 2 Soul Singularity).</summary>
    public void ApplyGentleVortexPull(Vector3 center, float pullSpeed, float duration)
    {
        if (_combat == null || !_combat.IsSpawned || _combat.IsDead) return;
        if (SafeZone.IsPlayerInAnySafeZone(_combat)) return;
        _pullCenter = center;
        _pullSpeed = Mathf.Clamp(pullSpeed, 1.0f, 6.5f);
        _pullUntil = Mathf.Max(_pullUntil, Time.time + Mathf.Clamp(duration, 0.2f, 2.5f));
    }

    private void Update()
    {
        if (_combat == null || !_combat.IsSpawned) return;

        if (_combat.IsDead || SafeZone.IsPlayerInAnySafeZone(_combat))
        {
            if (_statuses.Count > 0) ClearAllStatuses();
            _pullUntil = 0f;
        }

        // 1. Gentle Vortex Pull (if active)
        if (Time.time < _pullUntil && !_combat.IsDead)
        {
            Vector3 toCenter = _pullCenter - transform.position;
            toCenter.y = 0f;
            float dist = toCenter.magnitude;
            if (dist > 2.2f && dist < 18f)
            {
                Vector3 step = (toCenter / dist) * (_pullSpeed * Time.deltaTime);
                if (_cc != null && _cc.enabled) _cc.Move(step);
                else transform.position += step;
            }
        }

        // 1.5 Active Counter-Play: Dodging / Rolling shaves -2.0s off Burn (2 quick rolls extinguish flames!)
        bool dashingNow = _capsule != null && _capsule.IsDashing;
        if (dashingNow && !_wasDashing && _statuses.Count > 0)
        {
            for (int i = _statuses.Count - 1; i >= 0; i--)
            {
                if (_statuses[i].type == BossStatusType.Burn)
                {
                    var st = _statuses[i];
                    st.expiresAt -= 2.0f;
                    if (st.expiresAt <= Time.time)
                    {
                        if (st.auraPs != null) Destroy(st.auraPs.gameObject);
                        _statuses.RemoveAt(i);
                        FloatingDamagePopup.SpawnWarning(transform.position + Vector3.up * 2.0f,
                            GameLocalization.T("FLAMES EXTINGUISHED!", "ดับไฟสำเร็จ!"), new Color(0.75f, 0.92f, 1.0f, 1f), isBoss: false);
                    }
                    else
                    {
                        _statuses[i] = st;
                    }
                }
            }
        }
        _wasDashing = dashingNow;

        // 2. Tick active status effects & compute movement speed penalty
        float speedMult = 1f;
        float now = Time.time;
        for (int i = _statuses.Count - 1; i >= 0; i--)
        {
            var st = _statuses[i];
            if (now >= st.expiresAt)
            {
                if (st.auraPs != null) Destroy(st.auraPs.gameObject);
                _statuses.RemoveAt(i);
                continue;
            }

            if (st.type == BossStatusType.Chill) speedMult = Mathf.Min(speedMult, 0.72f);
            else if (st.type == BossStatusType.SoulDrain) speedMult = Mathf.Min(speedMult, 0.84f);

            if (st.dmgPerTick > 0 && now >= st.nextTickAt)
            {
                st.nextTickAt = now + 1.0f;
                _statuses[i] = st;
                // Apply real damage through standard PlayerCombat RPC (respects invulnerability/death safely)
                _combat.RPC_ReceiveNpcDamage(st.sourceNpcId, st.dmgPerTick);
            }
        }

        if (_capsule != null)
            _capsule.StatusSpeedMultiplier = speedMult;

        UpdateBossAggroIndicator();

        RefreshDebuffPillsUI();
        UpdateCinematicBanner(Time.unscaledDeltaTime);
    }

    private void ClearAllStatuses()
    {
        for (int i = 0; i < _statuses.Count; i++)
        {
            if (_statuses[i].auraPs != null)
                Destroy(_statuses[i].auraPs.gameObject);
        }
        _statuses.Clear();
        if (_capsule != null) _capsule.StatusSpeedMultiplier = 1f;
    }

    private void ShowBannerInternal(string title, string subtitle, Color accentColor, float duration)
    {
        if (_bannerGroup == null) return;
        _bannerTitleText.text = title;
        _bannerTitleText.color = Color.Lerp(accentColor, Color.white, 0.45f);
        _bannerSubText.text = subtitle;
        if (_bannerAccentLine != null) _bannerAccentLine.color = accentColor;
        _bannerTotal = Mathf.Max(1.6f, duration);
        _bannerTimer = _bannerTotal;
        _bannerGroup.gameObject.SetActive(true);
        _bannerGroup.alpha = 0f;
    }

    private void UpdateCinematicBanner(float dt)
    {
        if (_bannerGroup == null || _bannerTimer <= 0f) return;
        _bannerTimer -= dt;
        if (_bannerTimer <= 0f)
        {
            _bannerGroup.alpha = 0f;
            _bannerGroup.gameObject.SetActive(false);
            return;
        }

        float elapsed = _bannerTotal - _bannerTimer;
        float alpha;
        if (elapsed < 0.35f) alpha = elapsed / 0.35f;
        else if (_bannerTimer < 0.65f) alpha = _bannerTimer / 0.65f;
        else alpha = 1f;
        _bannerGroup.alpha = Mathf.Clamp01(alpha);
    }

    private void RefreshDebuffPillsUI()
    {
        if (_debuffBarRoot == null) return;
        bool hide = GameplayInput.IsBlocked || _combat.IsDead || _statuses.Count == 0;
        _debuffBarRoot.gameObject.SetActive(!hide);
        if (hide) return;

        float now = Time.time;
        for (int i = 0; i < _debuffPills.Count; i++)
        {
            if (i >= _statuses.Count)
            {
                _debuffPills[i].root.SetActive(false);
                continue;
            }
            var st = _statuses[i];
            float rem = Mathf.Max(0f, st.expiresAt - now);
            Color c1, c2;
            GetStatusColors(st.type, out c1, out c2);
            _debuffPills[i].root.SetActive(true);
            _debuffPills[i].bg.color = new Color(c1.r * 0.28f, c1.g * 0.28f, c1.b * 0.28f, 0.88f);
            _debuffPills[i].label.color = Color.Lerp(c1, Color.white, 0.35f);
            _debuffPills[i].label.text = $"{GetStatusLabel(st.type)}  {rem:0.0}s";
        }
    }

    private static string GetStatusLabel(BossStatusType t)
    {
        return t switch
        {
            BossStatusType.Burn => GameLocalization.T("BURN", "เผาไหม้"),
            BossStatusType.Chill => GameLocalization.T("CHILL -28%", "หนาวสั่น -28%"),
            BossStatusType.Curse => GameLocalization.T("CURSE -50% HEAL", "คำสาป -50% ฮีล"),
            BossStatusType.SoulDrain => GameLocalization.T("SOUL DRAIN", "สูบวิญญาณ"),
            _ => ""
        };
    }

    private static void GetStatusColors(BossStatusType t, out Color primary, out Color secondary)
    {
        switch (t)
        {
            case BossStatusType.Burn:
                primary = new Color(1.0f, 0.42f, 0.10f, 1f);
                secondary = new Color(1.0f, 0.82f, 0.20f, 1f);
                break;
            case BossStatusType.Chill:
                primary = new Color(0.24f, 0.86f, 1.0f, 1f);
                secondary = new Color(0.65f, 0.96f, 1.0f, 1f);
                break;
            case BossStatusType.Curse:
                primary = new Color(0.22f, 0.96f, 0.48f, 1f);
                secondary = new Color(0.10f, 0.48f, 0.24f, 1f);
                break;
            default:
                primary = new Color(0.76f, 0.28f, 1.0f, 1f);
                secondary = new Color(0.42f, 0.12f, 0.72f, 1f);
                break;
        }
    }

    private void BuildOverlayUI()
    {
        Font font = UITheme.GetFont();
        var cGo = new GameObject("BossStatusAndBannerCanvas");
        cGo.transform.SetParent(transform, false);
        _canvas = cGo.AddComponent<Canvas>();
        _canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        _canvas.sortingOrder = UISortOrder.BossHud + 2;

        var scaler = cGo.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;

        // 1. Debuff Pills Strip (above bottom-center hotbar)
        var stripGo = new GameObject("DebuffStrip", typeof(RectTransform), typeof(HorizontalLayoutGroup));
        stripGo.transform.SetParent(cGo.transform, false);
        _debuffBarRoot = (RectTransform)stripGo.transform;
        _debuffBarRoot.anchorMin = _debuffBarRoot.anchorMax = _debuffBarRoot.pivot = new Vector2(0.5f, 0f);
        _debuffBarRoot.anchoredPosition = new Vector2(0f, 138f);
        _debuffBarRoot.sizeDelta = new Vector2(560f, 34f);

        var hlg = stripGo.GetComponent<HorizontalLayoutGroup>();
        hlg.spacing = 10f;
        hlg.childAlignment = TextAnchor.MiddleCenter;
        hlg.childControlWidth = false;
        hlg.childControlHeight = false;

        for (int i = 0; i < 4; i++)
        {
            var pillGo = new GameObject($"DebuffPill_{i}", typeof(RectTransform), typeof(Image));
            pillGo.transform.SetParent(_debuffBarRoot, false);
            var prt = (RectTransform)pillGo.transform;
            prt.sizeDelta = new Vector2(138f, 28f);
            var bg = pillGo.GetComponent<Image>();
            bg.raycastTarget = false;
            UITheme.ApplySlicedStyle(bg, new Color(0.15f, 0.08f, 0.08f, 0.88f));

            var txtGo = new GameObject("Label", typeof(RectTransform), typeof(Text));
            txtGo.transform.SetParent(pillGo.transform, false);
            var trt = (RectTransform)txtGo.transform;
            trt.anchorMin = Vector2.zero;
            trt.anchorMax = Vector2.one;
            trt.offsetMin = Vector2.zero;
            trt.offsetMax = Vector2.zero;
            var txt = txtGo.GetComponent<Text>();
            txt.font = font;
            txt.fontSize = 13;
            txt.fontStyle = FontStyle.Bold;
            txt.alignment = TextAnchor.MiddleCenter;
            txt.raycastTarget = false;
            UITheme.AddOutline(txtGo);

            pillGo.SetActive(false);
            _debuffPills.Add(new DebuffPillUI { root = pillGo, bg = bg, label = txt });
        }
        stripGo.SetActive(false);

        // 2. Cinematic Banner ("PHASE II — AWAKENED" / "BOSS DEFEATED")
        var bGo = new GameObject("BossCinematicBanner", typeof(RectTransform), typeof(CanvasGroup));
        bGo.transform.SetParent(cGo.transform, false);
        _bannerGroup = bGo.GetComponent<CanvasGroup>();
        _bannerGroup.blocksRaycasts = false;
        _bannerGroup.interactable = false;
        var brt = (RectTransform)bGo.transform;
        brt.anchorMin = brt.anchorMax = brt.pivot = new Vector2(0.5f, 0.5f);
        brt.anchoredPosition = new Vector2(0f, 155f);
        brt.sizeDelta = new Vector2(780f, 118f);

        var bgImg = bGo.AddComponent<Image>();
        bgImg.color = new Color(0.04f, 0.03f, 0.05f, 0.72f);
        bgImg.raycastTarget = false;

        var lineGo = new GameObject("AccentLine", typeof(RectTransform), typeof(Image));
        lineGo.transform.SetParent(bGo.transform, false);
        var lrt = (RectTransform)lineGo.transform;
        lrt.anchorMin = new Vector2(0.12f, 0.48f);
        lrt.anchorMax = new Vector2(0.88f, 0.50f);
        lrt.offsetMin = Vector2.zero;
        lrt.offsetMax = Vector2.zero;
        _bannerAccentLine = lineGo.GetComponent<Image>();
        _bannerAccentLine.raycastTarget = false;

        var titleGo = new GameObject("Title", typeof(RectTransform), typeof(Text));
        titleGo.transform.SetParent(bGo.transform, false);
        var t1 = (RectTransform)titleGo.transform;
        t1.anchorMin = new Vector2(0f, 0.52f);
        t1.anchorMax = new Vector2(1f, 0.98f);
        t1.offsetMin = Vector2.zero;
        t1.offsetMax = Vector2.zero;
        _bannerTitleText = titleGo.GetComponent<Text>();
        _bannerTitleText.font = font;
        _bannerTitleText.fontSize = 38;
        _bannerTitleText.fontStyle = FontStyle.Bold;
        _bannerTitleText.alignment = TextAnchor.MiddleCenter;
        _bannerTitleText.raycastTarget = false;
        UITheme.AddShadow(titleGo, 2.5f);

        var subGo = new GameObject("Subtitle", typeof(RectTransform), typeof(Text));
        subGo.transform.SetParent(bGo.transform, false);
        var t2 = (RectTransform)subGo.transform;
        t2.anchorMin = new Vector2(0f, 0.04f);
        t2.anchorMax = new Vector2(1f, 0.46f);
        t2.offsetMin = Vector2.zero;
        t2.offsetMax = Vector2.zero;
        _bannerSubText = subGo.GetComponent<Text>();
        _bannerSubText.font = font;
        _bannerSubText.fontSize = 20;
        _bannerSubText.fontStyle = FontStyle.Bold;
        _bannerSubText.color = new Color(0.95f, 0.90f, 0.78f, 1f);
        _bannerSubText.alignment = TextAnchor.MiddleCenter;
        _bannerSubText.raycastTarget = false;
        UITheme.AddShadow(subGo, 1.5f);

        bGo.SetActive(false);

        // 3. Co-op Boss Aggro Warning Pill (shows when a World Boss is actively locking onto YOU!)
        var agGo = new GameObject("BossAggroPill", typeof(RectTransform), typeof(Image));
        agGo.transform.SetParent(cGo.transform, false);
        var agrt = (RectTransform)agGo.transform;
        agrt.anchorMin = agrt.anchorMax = agrt.pivot = new Vector2(0.5f, 0f);
        agrt.anchoredPosition = new Vector2(0f, 178f);
        agrt.sizeDelta = new Vector2(280f, 28f);
        var agBg = agGo.GetComponent<Image>();
        agBg.raycastTarget = false;
        UITheme.ApplySlicedStyle(agBg, new Color(0.58f, 0.08f, 0.08f, 0.90f));

        var agTxtGo = new GameObject("AggroLabel", typeof(RectTransform), typeof(Text));
        agTxtGo.transform.SetParent(agGo.transform, false);
        var agTrt = (RectTransform)agTxtGo.transform;
        agTrt.anchorMin = Vector2.zero;
        agTrt.anchorMax = Vector2.one;
        agTrt.offsetMin = Vector2.zero;
        agTrt.offsetMax = Vector2.zero;
        _aggroPillText = agTxtGo.GetComponent<Text>();
        _aggroPillText.font = font;
        _aggroPillText.fontSize = 13;
        _aggroPillText.fontStyle = FontStyle.Bold;
        _aggroPillText.color = new Color(1.0f, 0.88f, 0.35f, 1f);
        _aggroPillText.alignment = TextAnchor.MiddleCenter;
        _aggroPillText.raycastTarget = false;
        UITheme.AddOutline(agTxtGo);
        agGo.SetActive(false);
        _aggroPillRoot = agGo;
    }

    public static void ShowBossIntroBanner(string bossName, string subtitle, Color accent)
    {
        var inst = LocalInstance ?? (PlayerCombat.Local != null ? EnsureFor(PlayerCombat.Local) : null);
        if (inst == null) return;
        inst.ShowBannerInternal(bossName.ToUpperInvariant(), subtitle, accent, duration: 2.35f);
    }

    private void UpdateBossAggroIndicator()
    {
        if (Time.unscaledTime < _nextAggroScanAt) return;
        _nextAggroScanAt = Time.unscaledTime + 0.20f;

        MonsterEnemyNPC activeBoss = null;
        float bestDist = 48f;
        for (int i = 0; i < EnemyNPC.All.Count; i++)
        {
            if (EnemyNPC.All[i] is MonsterEnemyNPC m && m.IsSpawned && m.IsAlive && m.IsBoss && m.TargetId.IsValid)
            {
                float d = Vector3.Distance(transform.position, m.transform.position);
                if (d < bestDist)
                {
                    bestDist = d;
                    activeBoss = m;
                }
            }
        }

        bool targetingLocal = activeBoss != null && _combat != null && _combat.Object != null && activeBoss.TargetId == _combat.Object.Id;
        if (_aggroPillRoot != null)
        {
            _aggroPillRoot.SetActive(targetingLocal && !_combat.IsDead);
            if (targetingLocal && _aggroPillText != null)
            {
                string bn = string.IsNullOrWhiteSpace(activeBoss.BossDisplayTitle) ? activeBoss.gameObject.name : activeBoss.BossDisplayTitle;
                _aggroPillText.text = GameLocalization.T($"! BOSS AGGRO: {bn} !", $"! บอสกำลังเล็งคุณ: {bn} !");
            }
        }

        // 3D Crimson Diamond Marker above whichever Co-op teammate holds Boss Aggro
        Transform targetTr = null;
        if (activeBoss != null)
        {
            for (int i = 0; i < PlayerCombat.All.Count; i++)
            {
                var p = PlayerCombat.All[i];
                if (p != null && p.IsSpawned && !p.IsDead && p.Object != null && p.Object.Id == activeBoss.TargetId)
                {
                    targetTr = p.transform;
                    break;
                }
            }
        }

        if (targetTr != null)
        {
            if (_coopAggroBeacon == null)
            {
                _coopAggroBeacon = GameObject.CreatePrimitive(PrimitiveType.Cube);
                _coopAggroBeacon.name = "BossAggroTargetBeacon";
                var c = _coopAggroBeacon.GetComponent<Collider>();
                if (c != null) Destroy(c);
                _coopAggroBeacon.transform.localScale = new Vector3(0.28f, 0.28f, 0.28f);
                var mr = _coopAggroBeacon.GetComponent<Renderer>();
                if (mr != null) UrpMaterialHelper.ApplyTransparentColor(mr, new Color(1.0f, 0.16f, 0.14f, 0.92f), disableShadows: true);
            }
            _coopAggroBeacon.SetActive(true);
            float bob = Mathf.Sin(Time.time * 6.5f) * 0.14f;
            _coopAggroBeacon.transform.position = targetTr.position + Vector3.up * (2.65f + bob);
            _coopAggroBeacon.transform.rotation = Quaternion.Euler(45f, Time.time * 140f, 45f);
        }
        else if (_coopAggroBeacon != null && _coopAggroBeacon.activeSelf)
        {
            _coopAggroBeacon.SetActive(false);
        }
    }
}
