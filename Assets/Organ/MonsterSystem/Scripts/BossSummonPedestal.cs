using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

/// <summary>
/// Interactive Boss Summon &amp; Respawn Pedestal placed right outside each World Boss Arena entrance!
///   - Displays a crisp live status prompt when approached:
///       * Boss Alive: "[E] Toggle HEROIC MODE (x1.55 HP, +50% Gold &amp; Drops)"
///       * Boss Dead : "Respawns in MM:SS — [E] Instant Summon (150G)"
///   - Allows immediate boss farming without waiting 3 minutes between kills!
/// </summary>
[DisallowMultipleComponent]
public class BossSummonPedestal : MonoBehaviour
{
    [SerializeField] private string targetZoneName = "";
    [SerializeField] private string bossDisplayName = "World Boss";
    [SerializeField] private Color accentColor = new Color(1.0f, 0.78f, 0.25f, 1f);
    [SerializeField] private int instantSummonGoldCost = 150;
    [SerializeField] private float interactRadius = 4.6f;

    private MonsterSpawnZone _cachedZone;
    private Transform _crystalTransform;
    private Renderer _crystalRenderer;
    private Canvas _promptCanvas;
    private Text _promptText;
    private float _nextZoneLookupAt;
    private float _feedbackUntil;
    private string _feedbackMsg = "";

    public void Configure(string zoneName, string displayName, Color accent)
    {
        targetZoneName = zoneName;
        bossDisplayName = displayName;
        accentColor = accent;
    }

    private void Start()
    {
        EnsureVisuals();
        ResolveZone();
    }

    private void ResolveZone()
    {
        if (_cachedZone != null) return;
        for (int i = 0; i < MonsterSpawnZone.All.Count; i++)
        {
            var z = MonsterSpawnZone.All[i];
            if (z != null && !string.IsNullOrEmpty(targetZoneName) &&
                z.gameObject.name.Equals(targetZoneName, System.StringComparison.OrdinalIgnoreCase))
            {
                _cachedZone = z;
                return;
            }
        }
        // Fallback: closest Boss Zone within 95m
        float best = 95f;
        for (int i = 0; i < MonsterSpawnZone.All.Count; i++)
        {
            var z = MonsterSpawnZone.All[i];
            if (z == null || !z.IsBossZone) continue;
            float d = Vector3.Distance(transform.position, z.transform.position);
            if (d < best) { best = d; _cachedZone = z; }
        }
    }

    private void EnsureVisuals()
    {
        if (_crystalTransform != null) return;

        // Clean stone pedestal base (only built once at runtime if no mesh children exist)
        if (transform.childCount == 0)
        {
            var baseCol = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            baseCol.name = "PedestalBase";
            baseCol.transform.SetParent(transform, false);
            baseCol.transform.localPosition = new Vector3(0f, 0.55f, 0f);
            baseCol.transform.localScale = new Vector3(1.15f, 0.55f, 1.15f);
            var bMr = baseCol.GetComponent<Renderer>();
            if (bMr != null) UrpMaterialHelper.ApplyTransparentColor(bMr, new Color(0.24f, 0.22f, 0.26f, 1f), disableShadows: false);

            var crystal = GameObject.CreatePrimitive(PrimitiveType.Cube);
            crystal.name = "SummonCrystal";
            var cCol = crystal.GetComponent<Collider>();
            if (cCol != null) Destroy(cCol);
            crystal.transform.SetParent(transform, false);
            crystal.transform.localPosition = new Vector3(0f, 1.65f, 0f);
            crystal.transform.localRotation = Quaternion.Euler(45f, 45f, 0f);
            crystal.transform.localScale = new Vector3(0.46f, 0.72f, 0.46f);
            _crystalTransform = crystal.transform;
            _crystalRenderer = crystal.GetComponent<Renderer>();
            if (_crystalRenderer != null)
                UrpMaterialHelper.ApplyTransparentColor(_crystalRenderer, new Color(accentColor.r, accentColor.g, accentColor.b, 0.92f), disableShadows: true);
        }
        else
        {
            _crystalTransform = transform.Find("SummonCrystal");
            if (_crystalTransform != null) _crystalRenderer = _crystalTransform.GetComponent<Renderer>();
        }

        // World-space floating prompt billboard
        var cGo = new GameObject("PedestalPromptCanvas", typeof(Canvas), typeof(CanvasScaler));
        cGo.transform.SetParent(transform, false);
        cGo.transform.localPosition = new Vector3(0f, 2.65f, 0f);
        cGo.transform.localScale = Vector3.one * 0.0085f;
        _promptCanvas = cGo.GetComponent<Canvas>();
        _promptCanvas.renderMode = RenderMode.WorldSpace;
        var crt = (RectTransform)cGo.transform;
        crt.sizeDelta = new Vector2(460f, 92f);

        var bgGo = new GameObject("Bg", typeof(RectTransform), typeof(Image));
        bgGo.transform.SetParent(cGo.transform, false);
        var brt = (RectTransform)bgGo.transform;
        brt.anchorMin = Vector2.zero;
        brt.anchorMax = Vector2.one;
        brt.offsetMin = Vector2.zero;
        brt.offsetMax = Vector2.zero;
        bgGo.GetComponent<Image>().color = new Color(0.06f, 0.05f, 0.08f, 0.84f);

        var txtGo = new GameObject("Label", typeof(RectTransform), typeof(Text));
        txtGo.transform.SetParent(bgGo.transform, false);
        var trt = (RectTransform)txtGo.transform;
        trt.anchorMin = Vector2.zero;
        trt.anchorMax = Vector2.one;
        trt.offsetMin = new Vector2(10f, 4f);
        trt.offsetMax = new Vector2(-10f, -4f);
        _promptText = txtGo.GetComponent<Text>();
        _promptText.font = UITheme.GetFont();
        _promptText.fontSize = 21;
        _promptText.fontStyle = FontStyle.Bold;
        _promptText.alignment = TextAnchor.MiddleCenter;
        _promptText.color = Color.white;
        UITheme.AddOutline(txtGo);
    }

    private void Update()
    {
        if (_cachedZone == null && Time.time >= _nextZoneLookupAt)
        {
            _nextZoneLookupAt = Time.time + 1.5f;
            ResolveZone();
        }

        if (_crystalTransform != null)
        {
            _crystalTransform.localPosition = new Vector3(0f, 1.65f + Mathf.Sin(Time.time * 2.8f) * 0.12f, 0f);
            _crystalTransform.Rotate(0f, 55f * Time.deltaTime, 0f, Space.World);
        }

        PlayerCombat local = PlayerCombat.Local;
        Camera cam = Camera.main;
        if (_promptCanvas != null && cam != null)
            _promptCanvas.transform.rotation = Quaternion.LookRotation(_promptCanvas.transform.position - cam.transform.position, Vector3.up);

        if (local == null || !local.IsSpawned || _cachedZone == null)
        {
            if (_promptCanvas != null) _promptCanvas.gameObject.SetActive(false);
            return;
        }

        float dist = Vector3.Distance(local.transform.position, transform.position);
        bool show = dist <= 18f;
        if (_promptCanvas != null) _promptCanvas.gameObject.SetActive(show);
        if (!show) return;

        bool bossAlive = _cachedZone.GetNetworkLivingCount() > 0;
        bool heroic = _cachedZone.HeroicModeEnabled;
        string display = string.IsNullOrWhiteSpace(bossDisplayName) ? _cachedZone.ResolvedDisplayName : bossDisplayName;

        if (_promptText != null)
        {
            if (Time.time < _feedbackUntil && !string.IsNullOrEmpty(_feedbackMsg))
            {
                _promptText.text = _feedbackMsg;
                _promptText.color = new Color(0.45f, 1.0f, 0.65f, 1f);
            }
            else if (bossAlive)
            {
                string modeLabel = heroic
                    ? GameLocalization.T("HEROIC ON (x1.55 HP, +50% Loot)", "โหมด HEROIC เปิดอยู่ (+50% ดรอป)")
                    : GameLocalization.T("NORMAL MODE", "โหมดปกติ");
                _promptText.text = dist <= interactRadius
                    ? $"{display}\n{modeLabel}  •  " + GameLocalization.T("[E] Toggle Heroic", "กด [E] สลับ Heroic")
                    : $"{display} — {GameLocalization.T("READY", "พร้อมสู้")} ({modeLabel})";
                _promptText.color = heroic ? new Color(1.0f, 0.48f, 0.20f, 1f) : new Color(1.0f, 0.88f, 0.45f, 1f);
            }
            else
            {
                string timer = _cachedZone.GetFormattedRespawnTime();
                _promptText.text = dist <= interactRadius
                    ? $"{display} — {GameLocalization.T("Respawns in", "เกิดใหม่ใน")} {timer}\n" +
                      GameLocalization.Tf("[E] Instant Summon ({0}G)", "กด [E] อัญเชิญทันที ({0}G)", instantSummonGoldCost)
                    : $"{display} — {GameLocalization.T("Respawns in", "เกิดใหม่ใน")} {timer}";
                _promptText.color = new Color(0.55f, 0.90f, 1.0f, 1f);
            }
        }

        if (dist <= interactRadius && !local.IsDead && !GameplayInput.IsBlocked)
        {
            var kb = Keyboard.current;
            if (kb != null && kb.eKey.wasPressedThisFrame)
            {
                HandleInteract(local, bossAlive);
            }
        }
    }

    private void HandleInteract(PlayerCombat local, bool bossAlive)
    {
        if (_cachedZone == null) return;

        // Multiplayer safety: only Room Host / MasterClient spawns boss zones -> never charge a non-host client!
        var runner = local.Runner;
        bool isHostOrSolo = runner == null || !runner.IsRunning || runner.IsSharedModeMasterClient || runner.IsServer || runner.IsSinglePlayer;
        if (!isHostOrSolo)
        {
            _feedbackMsg = GameLocalization.T("Only Room Host can summon / toggle Heroic!", "เฉพาะหัวห้อง (Host) เท่านั้นที่สั่งอัญเชิญ/ปรับโหมดได้!");
            _feedbackUntil = Time.time + 2.4f;
            return;
        }

        if (!bossAlive)
        {
            if (local.NetworkGold < instantSummonGoldCost)
            {
                _feedbackMsg = GameLocalization.Tf("Need {0}G to Summon!", "ต้องใช้ {0}G ในการอัญเชิญ!", instantSummonGoldCost);
                _feedbackUntil = Time.time + 2.2f;
                return;
            }
            if (local.TrySpendGold(instantSummonGoldCost))
            {
                _cachedZone.TryForceInstantRespawn();
                BossVfxFactory.SpawnImpactBurst(_cachedZone.transform.position + Vector3.up * 0.5f, 6.0f, accentColor, Color.white, 42);
                BossVfxFactory.SpawnImpactBurst(transform.position + Vector3.up * 1.4f, 2.2f, accentColor, Color.white, 22);
                _feedbackMsg = GameLocalization.T("BOSS SUMMONED!", "อัญเชิญบอสเรียบร้อย!");
                _feedbackUntil = Time.time + 2.5f;
            }
        }
        else
        {
            bool nextHeroic = !_cachedZone.HeroicModeEnabled;
            _cachedZone.SetHeroicMode(nextHeroic);
            BossVfxFactory.SpawnImpactBurst(transform.position + Vector3.up * 1.5f, 2.0f,
                nextHeroic ? new Color(1.0f, 0.35f, 0.12f, 1f) : new Color(0.45f, 0.85f, 1.0f, 1f), Color.white, 20);
            _feedbackMsg = nextHeroic
                ? GameLocalization.T("HEROIC MODE ACTIVATED! (+50% Rewards)", "เปิดโหมด HEROIC แล้ว! (+50% ของรางวัล)")
                : GameLocalization.T("NORMAL MODE RESTORED", "กลับสู่โหมดปกติแล้ว");
            _feedbackUntil = Time.time + 2.5f;
        }
    }
}
