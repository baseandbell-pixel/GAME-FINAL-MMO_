using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

/// <summary>
/// Interactive Grimoire Boss Altar Pedestal placed outside each World Boss Arena entrance!
///   - Implements native IWorldInteractable (integrates with InteractionManager's [E] prompt cleanly!)
///   - Opens a native Grimoire-styled Boss Altar Modal (using GrimoireTheme sprites, wood buttons,
///     parchment cards, crown/coin icons, and UIModalAnimator) to:
///       1. Toggle Normal / HEROIC Mode (x1.55 HP, x1.25 ATK, +50% Gold &amp; Legendary Drop Rate)
///       2. View live Respawn Timer and Instant Summon (150G) when the Boss is respawning
/// </summary>
[DisallowMultipleComponent]
public class BossSummonPedestal : MonoBehaviour, IWorldInteractable
{
    private const string BlockerKey = "BossSummonPedestalUI";

    [SerializeField] private string targetZoneName = "";
    [SerializeField] private string bossDisplayName = "World Boss";
    [SerializeField] private Color accentColor = new Color(1.0f, 0.78f, 0.25f, 1f);
    [SerializeField] private int instantSummonGoldCost = 150;
    [SerializeField] private float interactRadius = 4.2f;

    private MonsterSpawnZone _cachedZone;
    private Transform _crystalOuter;
    private Transform _crystalHalo;
    private Renderer _crystalOuterRenderer;
    private Renderer _crystalCoreRenderer;
    private Canvas _worldPlaqueCanvas;
    private Text _worldPlaqueTitle;
    private Text _worldPlaqueStatus;
    private Image _worldPlaqueStatusDot;
    private float _nextZoneLookupAt;
    private float _nextFarDistCheckAt;
    private bool _isFarCulled;

    // ---- Shared Native Grimoire Modal UI (singleton overlay opened by whichever Pedestal player interacts with) ----
    private static BossSummonPedestal s_activeModalPedestal;
    private static Canvas s_modalCanvas;
    private static GameObject s_modalRoot;
    private static GameObject s_modalCard;
    private static Image s_headerBannerImg;
    private static Text s_headerTitleText;
    private static Text s_statusBadgeText;
    private static Text s_playerGoldText;
    private static Image s_normalCardBg;
    private static Image s_heroicCardBg;
    private static Image s_mythicCardBg;
    private static Text s_normalCardTitle;
    private static Text s_normalCardBody;
    private static Text s_heroicCardTitle;
    private static Text s_heroicCardBody;
    private static Text s_mythicCardTitle;
    private static Text s_mythicCardBody;
    private static bool s_langSubscribed;
    private static Text s_heroicBtnLabel;
    private static Button s_summonBtn;
    private static Text s_summonBtnLabel;
    private static Text s_modalFeedbackText;
    private static float s_modalFeedbackUntil;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        s_activeModalPedestal = null;
        s_modalCanvas = null;
        s_modalRoot = null;
        s_modalCard = null;
    }

    public void Configure(string zoneName, string displayName, Color accent)
    {
        targetZoneName = zoneName;
        bossDisplayName = displayName;
        accentColor = accent;
    }

    // ---- IWorldInteractable (Native [E] Prompt Integration!) ----
    public InteractionChannel Channel => InteractionChannel.PickupOrChest;
    public int PriorityBias => 1;
    public float InteractionRange => interactRadius;
    public Vector3 InteractionWorldPosition => transform.position;

    public bool CanInteractNow(PlayerCombat player)
    {
        return isActiveAndEnabled && player != null && player.IsSpawned && !player.IsDead && s_activeModalPedestal == null;
    }

    public string GetPromptLabel(PlayerCombat player)
    {
        ResolveZone();
        string nameLabel = string.IsNullOrWhiteSpace(bossDisplayName) ? (_cachedZone != null ? _cachedZone.ResolvedDisplayName : "Boss") : bossDisplayName;
        bool alive = _cachedZone == null || _cachedZone.GetNetworkLivingCount() > 0;
        if (!alive && _cachedZone != null)
            return GameLocalization.Tf("Boss Altar ({0})  •  Respawns {1}", "แท่นอัญเชิญบอส ({0})  •  เกิดใน {1}", nameLabel, _cachedZone.GetFormattedRespawnTime());
        return GameLocalization.Tf("Boss Altar  •  {0}", "แท่นบูชาบอส  •  {0}", nameLabel);
    }

    public Color GetPromptAccentColor(PlayerCombat player)
    {
        return (_cachedZone != null && _cachedZone.HeroicModeEnabled)
            ? new Color(1.0f, 0.45f, 0.18f, 1f)
            : GrimoireTheme.BrassGoldBright;
    }

    public void ExecuteInteraction(PlayerCombat player)
    {
        if (player == null || !player.IsSpawned || player.IsDead) return;
        ResolveZone();
        OpenModalFor(this);
    }

    private void OnEnable()
    {
        InteractionManager.Register(this);
    }

    private void OnDisable()
    {
        InteractionManager.Unregister(this);
        if (s_activeModalPedestal == this) CloseModal();
    }

    private void Start()
    {
        EnsureAltarVisuals();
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
        float best = 95f;
        for (int i = 0; i < MonsterSpawnZone.All.Count; i++)
        {
            var z = MonsterSpawnZone.All[i];
            if (z == null || !z.IsBossZone) continue;
            float d = Vector3.Distance(transform.position, z.transform.position);
            if (d < best) { best = d; _cachedZone = z; }
        }
    }

    // ---- 3D Carved Stone Altar + Compact Grimoire World Plaque ----

    private void EnsureAltarVisuals()
    {
        if (_crystalOuter != null) return;

        // Destroy any legacy plain cylinder/cube if present, unless user replaced it with a custom 3D mesh prefab
        if (transform.Find("PedestalBase") != null)
        {
            var oldBase = transform.Find("PedestalBase");
            if (oldBase != null) Destroy(oldBase.gameObject);
            var oldCry = transform.Find("SummonCrystal");
            if (oldCry != null) Destroy(oldCry.gameObject);
        }

        if (transform.Find("AltarVisualRoot") == null)
        {
            var root = new GameObject("AltarVisualRoot");
            root.transform.SetParent(transform, false);

            // Tier 1: Wide carved stone base slab
            CreateAltarPart(root.transform, "StoneBaseStep", PrimitiveType.Cylinder,
                new Vector3(0f, 0.14f, 0f), new Vector3(1.55f, 0.14f, 1.55f), Quaternion.identity,
                new Color(0.22f, 0.21f, 0.25f, 1f), keepCollider: true);

            // Tier 2: Dark obsidian octagonal pillar
            CreateAltarPart(root.transform, "ObsidianPillar", PrimitiveType.Cylinder,
                new Vector3(0f, 0.62f, 0f), new Vector3(0.88f, 0.42f, 0.88f), Quaternion.identity,
                new Color(0.14f, 0.13f, 0.17f, 1f), keepCollider: true);

            // Tier 3: Brushed brass-gold top collar trim
            CreateAltarPart(root.transform, "BrassTopCollar", PrimitiveType.Cylinder,
                new Vector3(0f, 1.06f, 0f), new Vector3(1.06f, 0.08f, 1.06f), Quaternion.identity,
                new Color(0.76f, 0.58f, 0.24f, 1f), keepCollider: false);

            // Floating faceted dual-layer Rune Obelisk
            var outer = CreateAltarPart(root.transform, "RuneCrystalOuter", PrimitiveType.Cube,
                new Vector3(0f, 1.78f, 0f), new Vector3(0.36f, 0.62f, 0.36f), Quaternion.Euler(45f, 45f, 0f),
                new Color(accentColor.r, accentColor.g, accentColor.b, 0.85f), keepCollider: false);
            _crystalOuter = outer.transform;
            _crystalOuterRenderer = outer.GetComponent<Renderer>();

            var core = CreateAltarPart(outer.transform, "RuneCrystalCore", PrimitiveType.Cube,
                Vector3.zero, Vector3.one * 0.58f, Quaternion.Euler(0f, 45f, 0f),
                Color.Lerp(accentColor, Color.white, 0.65f), keepCollider: false);
            _crystalCoreRenderer = core.GetComponent<Renderer>();

            // Orbiting golden brass halo ring
            var halo = CreateAltarPart(root.transform, "GoldOrbitHalo", PrimitiveType.Cylinder,
                new Vector3(0f, 1.78f, 0f), new Vector3(0.95f, 0.018f, 0.95f), Quaternion.Euler(18f, 0f, 14f),
                new Color(0.95f, 0.76f, 0.30f, 0.72f), keepCollider: false);
            _crystalHalo = halo.transform;

            // Subtle rising ambient glow particles
            BossVfxFactory.SpawnLoopingStatusAura(root.transform, Color.Lerp(accentColor, Color.white, 0.35f), accentColor, "AltarAmbientGlow");
        }

        // Compact Grimoire World Plaque (only visible at mid-range 4m..16m, never giant or blurry!)
        var cGo = new GameObject("AltarWorldPlaqueCanvas", typeof(Canvas), typeof(CanvasScaler));
        cGo.transform.SetParent(transform, false);
        cGo.transform.localPosition = new Vector3(0f, 2.55f, 0f);
        cGo.transform.localScale = Vector3.one * 0.0062f;
        _worldPlaqueCanvas = cGo.GetComponent<Canvas>();
        _worldPlaqueCanvas.renderMode = RenderMode.WorldSpace;
        var crt = (RectTransform)cGo.transform;
        crt.sizeDelta = new Vector2(360f, 76f);

        var bgGo = new GameObject("PlaqueBg", typeof(RectTransform), typeof(Image));
        bgGo.transform.SetParent(cGo.transform, false);
        StretchFull((RectTransform)bgGo.transform);
        var bgImg = bgGo.GetComponent<Image>();
        Sprite woodPlaque = GrimoireTheme.GetWoodPlaqueSprite();
        if (woodPlaque != null)
        {
            bgImg.sprite = woodPlaque;
            bgImg.type = Image.Type.Sliced;
            bgImg.color = Color.white;
        }
        else
        {
            UITheme.ApplySlicedStyle(bgImg, new Color(0.12f, 0.09f, 0.08f, 0.90f));
        }

        // Boss Crest Icon on left of plaque
        var iconGo = new GameObject("CrestIcon", typeof(RectTransform), typeof(Image));
        iconGo.transform.SetParent(bgGo.transform, false);
        var irt = (RectTransform)iconGo.transform;
        irt.anchorMin = irt.anchorMax = irt.pivot = new Vector2(0f, 0.5f);
        irt.anchoredPosition = new Vector2(16f, 0f);
        irt.sizeDelta = new Vector2(40f, 40f);
        var iconImg = iconGo.GetComponent<Image>();
        iconImg.sprite = GrimoireTheme.GetPinBoss() ?? GrimoireTheme.GetRpgIcon("Icon_Crown");
        iconImg.preserveAspect = true;
        _worldPlaqueStatusDot = iconImg;

        Font font = UITheme.GetFont();

        var t1Go = new GameObject("Title", typeof(RectTransform), typeof(Text));
        t1Go.transform.SetParent(bgGo.transform, false);
        var t1rt = (RectTransform)t1Go.transform;
        t1rt.anchorMin = new Vector2(0f, 0.48f);
        t1rt.anchorMax = new Vector2(1f, 0.92f);
        t1rt.offsetMin = new Vector2(64f, 0f);
        t1rt.offsetMax = new Vector2(-14f, 0f);
        _worldPlaqueTitle = t1Go.GetComponent<Text>();
        _worldPlaqueTitle.font = font;
        _worldPlaqueTitle.fontSize = 22;
        _worldPlaqueTitle.fontStyle = FontStyle.Bold;
        _worldPlaqueTitle.alignment = TextAnchor.MiddleLeft;
        _worldPlaqueTitle.color = GrimoireTheme.BrassGoldBright;
        GameLocalization.EnsureThaiVerticalSafe(_worldPlaqueTitle);
        UITheme.AddOutline(t1Go);

        var t2Go = new GameObject("Status", typeof(RectTransform), typeof(Text));
        t2Go.transform.SetParent(bgGo.transform, false);
        var t2rt = (RectTransform)t2Go.transform;
        t2rt.anchorMin = new Vector2(0f, 0.08f);
        t2rt.anchorMax = new Vector2(1f, 0.50f);
        t2rt.offsetMin = new Vector2(64f, 0f);
        t2rt.offsetMax = new Vector2(-14f, 0f);
        _worldPlaqueStatus = t2Go.GetComponent<Text>();
        _worldPlaqueStatus.font = font;
        _worldPlaqueStatus.fontSize = 18;
        _worldPlaqueStatus.fontStyle = FontStyle.Bold;
        _worldPlaqueStatus.alignment = TextAnchor.MiddleLeft;
        _worldPlaqueStatus.color = Color.white;
        GameLocalization.EnsureThaiVerticalSafe(_worldPlaqueStatus);
        UITheme.AddOutline(t2Go);
    }

    private static GameObject CreateAltarPart(
        Transform parent, string name, PrimitiveType type, Vector3 localPos, Vector3 localScale, Quaternion localRot, Color col, bool keepCollider)
    {
        var go = GameObject.CreatePrimitive(type);
        go.name = name;
        if (!keepCollider)
        {
            var c = go.GetComponent<Collider>();
            if (c != null) Destroy(c);
        }
        go.transform.SetParent(parent, false);
        go.transform.localPosition = localPos;
        go.transform.localScale = localScale;
        go.transform.localRotation = localRot;
        var mr = go.GetComponent<Renderer>();
        if (mr != null)
            UrpMaterialHelper.ApplyTransparentColor(mr, col, disableShadows: !keepCollider);
        return go;
    }

    private void Update()
    {
        if (_cachedZone == null && Time.time >= _nextZoneLookupAt)
        {
            _nextZoneLookupAt = Time.time + 1.5f;
            ResolveZone();
        }

        // Distance cull idle crystal spin & billboard plaque when player is > 40m away (4 Hz poll)
        if (s_activeModalPedestal != this)
        {
            if (_isFarCulled && Time.unscaledTime < _nextFarDistCheckAt)
                return;

            float distSqrFocus = MultiplayerPerformanceManager.GetDistanceSqrToFocus(transform.position);
            if (distSqrFocus > 40f * 40f)
            {
                _isFarCulled = true;
                _nextFarDistCheckAt = Time.unscaledTime + 0.30f;
                if (_worldPlaqueCanvas != null && _worldPlaqueCanvas.gameObject.activeSelf)
                    _worldPlaqueCanvas.gameObject.SetActive(false);
                return;
            }
            _isFarCulled = false;
        }

        // Smooth crystal & halo animation
        bool heroic = _cachedZone != null && _cachedZone.HeroicModeEnabled;
        if (_crystalOuter != null)
        {
            float bob = Mathf.Sin(Time.time * (heroic ? 3.8f : 2.3f)) * 0.11f;
            _crystalOuter.localPosition = new Vector3(0f, 1.78f + bob, 0f);
            _crystalOuter.Rotate(0f, (heroic ? 90f : 48f) * Time.deltaTime, 0f, Space.World);
        }
        if (_crystalHalo != null)
        {
            _crystalHalo.localPosition = new Vector3(0f, 1.78f + Mathf.Sin(Time.time * 2.3f) * 0.06f, 0f);
            _crystalHalo.Rotate(0f, -65f * Time.deltaTime, 0f, Space.Self);
        }

        // Modal ESC handling & live refresh while open
        if (s_activeModalPedestal == this)
        {
            var kb = Keyboard.current;
            if (kb != null && kb.escapeKey.wasPressedThisFrame)
            {
                GameplayInput.MarkEscapeConsumed();
                CloseModal();
                return;
            }
            PlayerCombat lp = PlayerCombat.Local;
            if (lp == null || !lp.IsSpawned || lp.IsDead || Vector3.Distance(lp.transform.position, transform.position) > interactRadius + 3.5f)
            {
                CloseModal();
                return;
            }
            RefreshModalContents();
        }

        // World plaque billboard & visibility
        Camera cam = MultiplayerPerformanceManager.CachedMainCamera;
        if (_worldPlaqueCanvas != null && cam != null)
            _worldPlaqueCanvas.transform.rotation = Quaternion.LookRotation(_worldPlaqueCanvas.transform.position - cam.transform.position, Vector3.up);

        PlayerCombat local = PlayerCombat.Local;
        if (local == null || !local.IsSpawned || _cachedZone == null || s_activeModalPedestal == this)
        {
            if (_worldPlaqueCanvas != null && _worldPlaqueCanvas.gameObject.activeSelf)
                _worldPlaqueCanvas.gameObject.SetActive(false);
            return;
        }

        float dist = Vector3.Distance(local.transform.position, transform.position);
        bool showPlaque = dist <= 16f;
        if (_worldPlaqueCanvas != null && _worldPlaqueCanvas.gameObject.activeSelf != showPlaque)
            _worldPlaqueCanvas.gameObject.SetActive(showPlaque);

        if (showPlaque)
        {
            bool bossAlive = _cachedZone.GetNetworkLivingCount() > 0;
            string title = string.IsNullOrWhiteSpace(bossDisplayName) ? _cachedZone.ResolvedDisplayName : bossDisplayName;
            if (_worldPlaqueTitle != null) _worldPlaqueTitle.text = title;
            if (_worldPlaqueStatus != null)
            {
                if (!bossAlive)
                {
                    _worldPlaqueStatus.text = GameLocalization.Tf("Respawns in {0}", "เกิดใหม่ใน {0}", _cachedZone.GetFormattedRespawnTime());
                    _worldPlaqueStatus.color = new Color(0.55f, 0.92f, 1.0f, 1f);
                }
                else if (_cachedZone.MythicModeEnabled)
                {
                    _worldPlaqueStatus.text = GameLocalization.T("MYTHIC+ Lv.99 (+120% Gold • 2x Drops)", "โหมด MYTHIC+ Lv.99 (ทอง+120% • ดรอป x2)");
                    _worldPlaqueStatus.color = new Color(0.88f, 0.44f, 1.0f, 1f);
                }
                else if (heroic)
                {
                    _worldPlaqueStatus.text = GameLocalization.T("HEROIC (+50% Rewards)", "โหมด HEROIC (+50% รางวัล)");
                    _worldPlaqueStatus.color = new Color(1.0f, 0.52f, 0.22f, 1f);
                }
                else
                {
                    _worldPlaqueStatus.text = GameLocalization.T("NORMAL  •  [E] Altar", "โหมดปกติ  •  กด [E] แท่นบอส");
                    _worldPlaqueStatus.color = new Color(0.55f, 0.98f, 0.68f, 1f);
                }
            }
            if (_worldPlaqueStatusDot != null)
                _worldPlaqueStatusDot.color = _cachedZone.MythicModeEnabled
                    ? new Color(0.86f, 0.36f, 1.0f, 1f)
                    : (heroic ? new Color(1.0f, 0.58f, 0.28f, 1f) : Color.white);
        }
    }

    // ---- Native Grimoire Boss Altar Modal ----

    private static void OpenModalFor(BossSummonPedestal ped)
    {
        if (ped == null) return;
        if (s_activeModalPedestal == null && GameplayInput.IsBlocked) return;

        EnsureModalBuilt();
        bool wasClosed = s_activeModalPedestal == null;
        s_activeModalPedestal = ped;
        s_modalFeedbackUntil = 0f;

        if (wasClosed)
        {
            GameplayInput.PushBlocker(BlockerKey);
            GameAudioManager.Play(GameSfxCue.UiOpen);
        }

        if (s_modalRoot != null) s_modalRoot.SetActive(true);
        if (s_modalCard != null) UIModalAnimator.PlayOpen(s_modalCard);
        ped.RefreshModalContents();
    }

    public static void CloseModal()
    {
        if (s_activeModalPedestal == null) return;
        s_activeModalPedestal = null;
        if (s_modalRoot != null) s_modalRoot.SetActive(false);
        GameplayInput.PopBlocker(BlockerKey);
        GameAudioManager.Play(GameSfxCue.UiClose);
    }

    /// <summary>รีเฟรชหน้าต่างแท่นบูชาที่เปิดค้างอยู่ฝั่ง Client ทันทีเมื่อ Host สั่งสลับโหมด Heroic หรืออัญเชิญบอส</summary>
    public static void NotifyActiveModalRefreshIfMatches(int zoneSignature)
    {
        if (s_activeModalPedestal == null || s_activeModalPedestal._cachedZone == null) return;
        if (s_activeModalPedestal._cachedZone.ZoneSignature == zoneSignature)
            s_activeModalPedestal.RefreshModalContents();
    }

    private void RefreshModalContents()
    {
        if (_cachedZone == null) ResolveZone();
        if (_cachedZone == null || s_modalRoot == null) return;

        bool alive = _cachedZone.GetNetworkLivingCount() > 0;
        int diffTier = _cachedZone.DifficultyTier; // 0=Normal, 1=Heroic, 2=Mythic+ (Lv.65-80)
        bool heroic = diffTier >= 1;
        bool mythic = diffTier >= 2;
        PlayerCombat local = PlayerCombat.Local;
        int gold = local != null && local.IsSpawned ? local.NetworkGold : 0;
        string display = string.IsNullOrWhiteSpace(bossDisplayName) ? _cachedZone.ResolvedDisplayName : bossDisplayName;

        if (s_headerBannerImg != null)
        {
            Sprite bSp = heroic ? GrimoireTheme.GetBannerCrimsonSprite() : GrimoireTheme.GetBannerGoldSprite();
            if (bSp != null) s_headerBannerImg.sprite = bSp;
        }
        if (s_headerTitleText != null)
            s_headerTitleText.text = GameLocalization.Tf("BOSS ALTAR — {0}", "แท่นบูชาบอส — {0}", display.ToUpperInvariant());

        if (s_statusBadgeText != null)
        {
            if (alive)
            {
                s_statusBadgeText.text = mythic
                    ? GameLocalization.T("STATUS: READY IN ARENA  •  MYTHIC+ (Lv.75-99) ACTIVE!", "สถานะ: บอสพร้อมสู้ในลาน  •  เปิดโหมด MYTHIC+ (Lv.75-99) อยู่!")
                    : (heroic
                        ? GameLocalization.T("STATUS: READY IN ARENA  •  HEROIC MODE ACTIVE", "สถานะ: บอสพร้อมสู้ในลาน  •  เปิดโหมด HEROIC อยู่")
                        : GameLocalization.T("STATUS: READY IN ARENA  •  NORMAL MODE", "สถานะ: บอสพร้อมสู้ในลาน  •  โหมดปกติ"));
                s_statusBadgeText.color = mythic
                    ? new Color(0.58f, 0.14f, 0.72f, 1f)
                    : (heroic ? new Color(0.72f, 0.16f, 0.08f, 1f) : new Color(0.10f, 0.45f, 0.24f, 1f));
            }
            else
            {
                s_statusBadgeText.text = GameLocalization.Tf(
                    "STATUS: DEFEATED  •  RESPAWNS IN {0}",
                    "สถานะ: ถูกพิชิตแล้ว  •  เกิดใหม่อัตโนมัติใน {0}",
                    _cachedZone.GetFormattedRespawnTime());
                s_statusBadgeText.color = new Color(0.12f, 0.34f, 0.62f, 1f);
            }
        }

        if (s_playerGoldText != null)
            s_playerGoldText.text = $"{gold:N0} G";

        if (s_normalCardBg != null)
            s_normalCardBg.color = diffTier == 0 ? new Color(1.0f, 0.98f, 0.88f, 1f) : new Color(0.84f, 0.80f, 0.72f, 0.72f);
        if (s_heroicCardBg != null)
            s_heroicCardBg.color = diffTier == 1 ? new Color(1.0f, 0.88f, 0.78f, 1f) : new Color(0.84f, 0.80f, 0.72f, 0.72f);
        if (s_mythicCardBg != null)
            s_mythicCardBg.color = diffTier == 2 ? new Color(0.94f, 0.82f, 1.0f, 1f) : new Color(0.84f, 0.80f, 0.72f, 0.72f);

        RefreshLocalizedModeCards();

        int effectiveSummonCost = GetEffectiveSummonCost(diffTier);
        bool isHostOrSolo = IsLocalAllowedToControlAltar(local);
        if (s_heroicBtnLabel != null)
        {
            Button heroicBtn = s_heroicBtnLabel.GetComponentInParent<Button>();
            if (heroicBtn != null) heroicBtn.interactable = isHostOrSolo;
            s_heroicBtnLabel.text = diffTier switch
            {
                0 => GameLocalization.T("Activate HEROIC (+50% Loot)", "เปิดโหมด HEROIC (+50% รางวัล)"),
                1 => GameLocalization.T("Escalate to MYTHIC+ Lv.99 (2x Loot)", "อัปเป็น MYTHIC+ Lv.99 (ทอง+120%/ดรอปx2)"),
                _ => GameLocalization.T("Return to NORMAL Mode", "สลับกลับโหมดปกติ (Normal)")
            };
        }

        if (s_summonBtn != null && s_summonBtnLabel != null)
        {
            bool canSummon = !alive && isHostOrSolo;
            s_summonBtn.interactable = canSummon;
            s_summonBtnLabel.text = !isHostOrSolo
                ? GameLocalization.T("Host Only (Locked)", "เฉพาะหัวห้อง (ล็อก)")
                : (!alive
                    ? GameLocalization.Tf("Instant Summon ({0} G)", "อัญเชิญบอสทันที ({0} G)", effectiveSummonCost)
                    : GameLocalization.T("Boss Already Alive", "บอสอยู่ในลานแล้ว"));
        }

        if (s_modalFeedbackText != null)
        {
            bool showFb = Time.unscaledTime < s_modalFeedbackUntil;
            s_modalFeedbackText.gameObject.SetActive(showFb);
        }
    }

    private void OnClickToggleHeroic()
    {
        GameAudioManager.Play(GameSfxCue.UiClick);
        PlayerCombat local = PlayerCombat.Local;
        if (local == null || !local.IsSpawned || _cachedZone == null) return;
        if (!IsLocalAllowedToControlAltar(local))
        {
            ShowModalFeedback(GameLocalization.T("Only the Host can change difficulty.", "เฉพาะหัวห้องเท่านั้นที่เปลี่ยนความยากได้"), UITheme.CrimsonDanger);
            return;
        }

        // ห้ามเปลี่ยนโหมดระหว่างที่บอสกำลังต่อสู้อยู่ (ป้องกันประกาศหลอกแต่บอสไม่เปลี่ยน)
        for (int i = 0; i < EnemyNPC.All.Count; i++)
        {
            if (EnemyNPC.All[i] is MonsterEnemyNPC m && m.IsSpawned && m.IsAlive && m.IsBoss &&
                m.ZoneSignature == _cachedZone.ZoneSignature &&
                (m.State == NpcState.Chasing || m.State == NpcState.Attacking || m.State == NpcState.Staggered || m.State == NpcState.Returning || m.CurrentHealth < m.MaxHealth))
            {
                ShowModalFeedback(
                    GameLocalization.T("Cannot change difficulty while Boss is in combat!", "ไม่สามารถเปลี่ยนความยากขณะบอสกำลังต่อสู้ได้!"),
                    UITheme.CrimsonDanger);
                return;
            }
        }

        int nextTier = (_cachedZone.DifficultyTier + 1) % 3; // 0=Normal -> 1=Heroic -> 2=Mythic+ (Lv.65-80) -> 0
        _cachedZone.SetDifficultyTier(nextTier);
        if (local.Object != null && local.Object.IsValid && local.Object.HasStateAuthority)
            local.RPC_BroadcastBossZoneDifficultyTier(_cachedZone.ZoneSignature, (byte)nextTier, bossDisplayName);

        Color vfxCol = nextTier == 2 ? new Color(0.78f, 0.25f, 1.0f, 1f) : (nextTier == 1 ? new Color(1.0f, 0.35f, 0.12f, 1f) : new Color(0.42f, 0.88f, 1.0f, 1f));
        BossVfxFactory.SpawnImpactBurst(transform.position + Vector3.up * 1.7f, 2.2f, vfxCol, Color.white, 24);
        string msg = nextTier switch
        {
            2 => GameLocalization.T("MYTHIC+ ENDGAME (Lv.75-99) ACTIVATED! (x3.85 HP, +120% Gold, 2x Drops)", "เปิดโหมด MYTHIC+ (Lv.75-99) แล้ว! (เลือด x3.85, ทอง +120%, ดรอป x2)"),
            1 => GameLocalization.T("HEROIC MODE ACTIVATED! (x2.15 HP, +50% Gold & Drops)", "เปิดโหมด HEROIC แล้ว! (เลือด x2.15, รางวัล +50%)"),
            _ => GameLocalization.T("Normal Mode Restored.", "กลับสู่โหมดปกติเรียบร้อย")
        };
        ShowModalFeedback(msg, vfxCol);
        if (local.Runner == null || !local.Runner.IsRunning)
            PlayerStatusHud.Instance?.ShowToast(msg, vfxCol, 2.8f);
        RefreshModalContents();
    }

    private float _nextInstantSummonClickAt;

    private void OnClickInstantSummon()
    {
        if (Time.unscaledTime < _nextInstantSummonClickAt) return;
        GameAudioManager.Play(GameSfxCue.UiClick);
        PlayerCombat local = PlayerCombat.Local;
        if (local == null || !local.IsSpawned || _cachedZone == null) return;
        if (!MonsterSpawnZone.CanTriggerInstantBossRespawn(_cachedZone.GetNetworkLivingCount(), _cachedZone.GetRespawnRemainingSeconds()))
        {
            ShowModalFeedback(
                GameLocalization.T("Boss is already active or about to spawn!", "บอสอยู่ในลานแล้วหรือกำลังจะเกิดในอีกสักครู่!"),
                UITheme.CrimsonDanger);
            return;
        }
        if (!CheckHostPermission(local)) return;

        int effectiveCost = GetEffectiveSummonCost(_cachedZone.DifficultyTier);
        if (local.NetworkGold < effectiveCost)
        {
            ShowModalFeedback(
                GameLocalization.Tf("Not enough Gold! Need {0} G.", "เงินไม่พอ! ต้องใช้ {0} G ในการอัญเชิญ", effectiveCost),
                UITheme.CrimsonDanger);
            return;
        }

        _nextInstantSummonClickAt = Time.unscaledTime + 2.0f;
        if (local.TrySpendGold(effectiveCost))
        {
            if (!_cachedZone.TryForceInstantRespawn())
            {
                // คืนเงินทันทีหากบอสเพิ่งเกิดพอดีหรือสั่งเกิดไม่สำเร็จ
                local.AddGold(effectiveCost, "SummonRefund");
                ShowModalFeedback(
                    GameLocalization.T("Boss is already spawning — Gold refunded.", "บอสกำลังเกิดพอดี — คืนเงินเรียบร้อยแล้ว"),
                    GrimoireTheme.BrassGoldBright);
                return;
            }
            if (local.Object != null && local.Object.IsValid && local.Object.HasStateAuthority)
                local.RPC_BroadcastBossZoneInstantSummon(_cachedZone.ZoneSignature, bossDisplayName, _cachedZone.transform.position + Vector3.up * 0.6f);
            BossVfxFactory.SpawnImpactBurst(_cachedZone.transform.position + Vector3.up * 0.6f, 6.5f, accentColor, Color.white, 42);
            BossVfxFactory.SpawnImpactBurst(transform.position + Vector3.up * 1.7f, 2.4f, accentColor, Color.white, 24);
            if (local.Runner == null || !local.Runner.IsRunning)
            {
                PlayerStatusHud.Instance?.ShowToast(
                    GameLocalization.Tf("{0} has been summoned into the Arena!", "อัญเชิญ {0} เข้าสู่ลานประลองแล้ว!", bossDisplayName),
                    GrimoireTheme.BrassGoldBright, 3.0f);
            }
            CloseModal();
        }
    }

    public static bool IsLocalAllowedToControlAltar(PlayerCombat local)
    {
        if (local == null) return false;
        var runner = local.Runner;
        if (runner == null || !runner.IsRunning || runner.IsSinglePlayer) return true;
        return runner.IsSharedModeMasterClient || runner.IsServer;
    }

    private bool CheckHostPermission(PlayerCombat local)
    {
        if (!IsLocalAllowedToControlAltar(local))
        {
            ShowModalFeedback(
                GameLocalization.T("Only Room Host can summon or change Boss difficulty!", "เฉพาะหัวห้อง (Host) เท่านั้นที่สั่งอัญเชิญหรือปรับระดับบอสได้!"),
                UITheme.CrimsonDanger);
            return false;
        }
        return true;
    }

    private static void ShowModalFeedback(string msg, Color col)
    {
        if (s_modalFeedbackText == null) return;
        s_modalFeedbackText.text = msg;
        s_modalFeedbackText.color = col;
        s_modalFeedbackText.gameObject.SetActive(true);
        s_modalFeedbackUntil = Time.unscaledTime + 3.0f;
    }

    private static void EnsureModalBuilt()
    {
        if (s_modalRoot != null) return;
        Font font = UITheme.GetFont();

        var cGo = new GameObject("BossAltarModalCanvas");
        DontDestroyOnLoad(cGo);
        s_modalCanvas = UITheme.ConfigureCanvas(cGo, UISortOrder.WaystoneModal, addRaycaster: true);

        // Fullscreen dim scrim (click outside to close)
        var scrimGo = new GameObject("Scrim", typeof(RectTransform), typeof(Image), typeof(Button));
        scrimGo.transform.SetParent(cGo.transform, false);
        StretchFull((RectTransform)scrimGo.transform);
        scrimGo.GetComponent<Image>().color = UITheme.ModalScrim;
        scrimGo.GetComponent<Button>().onClick.AddListener(CloseModal);
        s_modalRoot = scrimGo;

        // Main Grimoire Dialog Card
        var cardGo = new GameObject("AltarDialogCard", typeof(RectTransform), typeof(Image));
        cardGo.transform.SetParent(scrimGo.transform, false);
        s_modalCard = cardGo;
        var crt = (RectTransform)cardGo.transform;
        crt.anchorMin = crt.anchorMax = crt.pivot = new Vector2(0.5f, 0.5f);
        crt.sizeDelta = new Vector2(820f, 455f);
        var cardImg = cardGo.GetComponent<Image>();
        Sprite dialogSp = GrimoireTheme.GetDialogBoxSprite() ?? GrimoireTheme.GetWoodFrameSprite();
        if (dialogSp != null)
        {
            cardImg.sprite = dialogSp;
            cardImg.type = Image.Type.Sliced;
            cardImg.color = Color.white;
        }
        else
        {
            UITheme.ApplySlicedStyle(cardImg, UITheme.ObsidianPanel);
        }

        // Top Ribbon Banner
        var bannerGo = new GameObject("HeaderBanner", typeof(RectTransform), typeof(Image));
        bannerGo.transform.SetParent(cardGo.transform, false);
        var brt = (RectTransform)bannerGo.transform;
        brt.anchorMin = brt.anchorMax = brt.pivot = new Vector2(0.5f, 1f);
        brt.anchoredPosition = new Vector2(0f, 18f);
        brt.sizeDelta = new Vector2(540f, 68f);
        s_headerBannerImg = bannerGo.GetComponent<Image>();
        s_headerBannerImg.sprite = GrimoireTheme.GetBannerGoldSprite() ?? GrimoireTheme.GetWoodPlaqueSprite();
        s_headerBannerImg.preserveAspect = false;

        var titleGo = new GameObject("Title", typeof(RectTransform), typeof(Text));
        titleGo.transform.SetParent(bannerGo.transform, false);
        StretchFull((RectTransform)titleGo.transform);
        s_headerTitleText = titleGo.GetComponent<Text>();
        s_headerTitleText.font = font;
        s_headerTitleText.fontSize = 21;
        s_headerTitleText.fontStyle = FontStyle.Bold;
        s_headerTitleText.alignment = TextAnchor.MiddleCenter;
        s_headerTitleText.color = Color.white;
        GameLocalization.EnsureThaiVerticalSafe(s_headerTitleText);
        UITheme.AddShadow(titleGo, 2f);

        // Close Button (top-right Grimoire Gold X)
        var closeGo = new GameObject("CloseBtn", typeof(RectTransform), typeof(Image), typeof(Button));
        closeGo.transform.SetParent(cardGo.transform, false);
        var clrt = (RectTransform)closeGo.transform;
        clrt.anchorMin = clrt.anchorMax = clrt.pivot = new Vector2(1f, 1f);
        clrt.anchoredPosition = new Vector2(-14f, -14f);
        clrt.sizeDelta = new Vector2(40f, 40f);
        var clImg = closeGo.GetComponent<Image>();
        clImg.sprite = GrimoireTheme.GetBtnCloseGold();
        clImg.preserveAspect = true;
        closeGo.GetComponent<Button>().onClick.AddListener(CloseModal);

        // Status & Gold Strip (Parchment Inset)
        var stripGo = new GameObject("StatusStrip", typeof(RectTransform), typeof(Image));
        stripGo.transform.SetParent(cardGo.transform, false);
        var srt = (RectTransform)stripGo.transform;
        srt.anchorMin = srt.anchorMax = srt.pivot = new Vector2(0.5f, 1f);
        srt.anchoredPosition = new Vector2(0f, -66f);
        srt.sizeDelta = new Vector2(604f, 44f);
        var sImg = stripGo.GetComponent<Image>();
        sImg.sprite = GrimoireTheme.GetParchmentInsetSprite();
        sImg.type = Image.Type.Sliced;

        var stTxtGo = new GameObject("StatusText", typeof(RectTransform), typeof(Text));
        stTxtGo.transform.SetParent(stripGo.transform, false);
        var stRt = (RectTransform)stTxtGo.transform;
        stRt.anchorMin = new Vector2(0f, 0f);
        stRt.anchorMax = new Vector2(0.76f, 1f);
        stRt.offsetMin = new Vector2(16f, 0f);
        stRt.offsetMax = Vector2.zero;
        s_statusBadgeText = stTxtGo.GetComponent<Text>();
        s_statusBadgeText.font = font;
        s_statusBadgeText.fontSize = 15;
        s_statusBadgeText.fontStyle = FontStyle.Bold;
        s_statusBadgeText.alignment = TextAnchor.MiddleLeft;
        GameLocalization.EnsureThaiVerticalSafe(s_statusBadgeText);

        // Coin icon + Player Gold
        var coinGo = new GameObject("CoinIcon", typeof(RectTransform), typeof(Image));
        coinGo.transform.SetParent(stripGo.transform, false);
        var coinRt = (RectTransform)coinGo.transform;
        coinRt.anchorMin = coinRt.anchorMax = coinRt.pivot = new Vector2(1f, 0.5f);
        coinRt.anchoredPosition = new Vector2(-116f, 0f);
        coinRt.sizeDelta = new Vector2(24f, 24f);
        var coinImg = coinGo.GetComponent<Image>();
        coinImg.sprite = GrimoireTheme.GetIconCoinGold();
        coinImg.preserveAspect = true;

        var gTxtGo = new GameObject("GoldText", typeof(RectTransform), typeof(Text));
        gTxtGo.transform.SetParent(stripGo.transform, false);
        var gRt = (RectTransform)gTxtGo.transform;
        gRt.anchorMin = new Vector2(0.76f, 0f);
        gRt.anchorMax = new Vector2(1f, 1f);
        gRt.offsetMin = Vector2.zero;
        gRt.offsetMax = new Vector2(-16f, 0f);
        s_playerGoldText = gTxtGo.GetComponent<Text>();
        s_playerGoldText.font = font;
        s_playerGoldText.fontSize = 16;
        s_playerGoldText.fontStyle = FontStyle.Bold;
        s_playerGoldText.alignment = TextAnchor.MiddleRight;
        s_playerGoldText.color = new Color(0.54f, 0.34f, 0.04f, 1f);

        // Three Mode Comparison Cards (Normal vs Heroic vs Mythic+ Lv.65-80)
        s_normalCardBg = CreateModeInfoCard(cardGo.transform, font, new Vector2(-254f, -196f), 242f,
            GrimoireTheme.GetIconShield(),
            GameLocalization.T("NORMAL MODE", "โหมดปกติ (Normal)"),
            GameLocalization.T("• Boss HP: 1.0x\n• Boss ATK: 1.0x\n• Standard Boss Loot & Gold", "• พลังชีวิตบอส: 1.0x\n• พลังโจมตีบอส: 1.0x\n• เงินและของดรอปมาตรฐาน"),
            new Color(0.16f, 0.34f, 0.22f, 1f), out s_normalCardTitle, out s_normalCardBody);

        s_heroicCardBg = CreateModeInfoCard(cardGo.transform, font, new Vector2(0f, -196f), 242f,
            GrimoireTheme.GetRpgIcon("Icon_Crown") ?? GrimoireTheme.GetPinBoss(),
            GameLocalization.T("HEROIC MODE", "โหมดฮีโรอิค (HEROIC)"),
            GameLocalization.T("• Boss HP: 2.15x | ATK: 1.55x\n• +50% Gold | Poise: 1.50x\n• Chest: 1x Gold + 5% Red!", "• เลือดบอส: ×2.15 | ตีแรง: ×1.55\n• +50% Gold | ทรงตัว ×1.50\n• กล่องการันตีทอง 1 + แดง 5%!"),
            new Color(0.68f, 0.18f, 0.08f, 1f), out s_heroicCardTitle, out s_heroicCardBody);

        s_mythicCardBg = CreateModeInfoCard(cardGo.transform, font, new Vector2(254f, -196f), 242f,
            GrimoireTheme.GetRpgIcon("Icon_Crown") ?? GrimoireTheme.GetPinBoss(),
            GameLocalization.T("MYTHIC+ (Lv.75-99)", "มายา+ (Lv.75-99)"),
            GameLocalization.T("• Boss HP: 3.85x | ATK: 2.05x\n• +120% Gold & 2x Drops\n• Chest: 1x Gold + 5% Red!", "• เลือดบอส: ×3.85 | ตีแรง: ×2.05\n• +120% Gold & ดรอป x2\n• กล่องการันตีทอง 1 + แดง 5%!"),
            new Color(0.48f, 0.10f, 0.64f, 1f), out s_mythicCardTitle, out s_mythicCardBody);

        if (!s_langSubscribed)
        {
            s_langSubscribed = true;
            GameLocalization.LanguageChanged += () =>
            {
                RefreshLocalizedModeCards();
                s_activeModalPedestal?.RefreshModalContents();
            };
        }

        // Action Buttons Row (Grimoire Wood Buttons)
        var heroicBtn = CreateGrimoireWoodButton(cardGo.transform, font, new Vector2(-182f, -346f), new Vector2(340f, 54f),
            out s_heroicBtnLabel, () => s_activeModalPedestal?.OnClickToggleHeroic());

        s_summonBtn = CreateGrimoireWoodButton(cardGo.transform, font, new Vector2(182f, -346f), new Vector2(340f, 54f),
            out s_summonBtnLabel, () => s_activeModalPedestal?.OnClickInstantSummon());

        // Feedback Toast Line at bottom of modal
        var fbGo = new GameObject("FeedbackText", typeof(RectTransform), typeof(Text));
        fbGo.transform.SetParent(cardGo.transform, false);
        var fbrt = (RectTransform)fbGo.transform;
        fbrt.anchorMin = new Vector2(0f, 0f);
        fbrt.anchorMax = new Vector2(1f, 0f);
        fbrt.pivot = new Vector2(0.5f, 0f);
        fbrt.anchoredPosition = new Vector2(0f, 16f);
        fbrt.sizeDelta = new Vector2(-40f, 28f);
        s_modalFeedbackText = fbGo.GetComponent<Text>();
        s_modalFeedbackText.font = font;
        s_modalFeedbackText.fontSize = 14;
        s_modalFeedbackText.fontStyle = FontStyle.Bold;
        s_modalFeedbackText.alignment = TextAnchor.MiddleCenter;
        UITheme.AddShadow(fbGo, 1.5f);
        fbGo.SetActive(false);

        scrimGo.SetActive(false);
    }

    private int GetEffectiveSummonCost(int diffTier)
    {
        return diffTier switch
        {
            2 => Mathf.Max(instantSummonGoldCost * 5, 750),
            1 => Mathf.Max(Mathf.RoundToInt(instantSummonGoldCost * 2.33f), 350),
            _ => instantSummonGoldCost
        };
    }

    private static void RefreshLocalizedModeCards()
    {
        if (s_normalCardTitle != null) s_normalCardTitle.text = "   " + GameLocalization.T("NORMAL MODE", "โหมดปกติ (Normal)");
        if (s_normalCardBody != null) s_normalCardBody.text = GameLocalization.T("• Boss HP: 1.0x\n• Boss ATK: 1.0x\n• Standard Boss Loot & Gold", "• พลังชีวิตบอส: 1.0x\n• พลังโจมตีบอส: 1.0x\n• เงินและของดรอปมาตรฐาน");
        if (s_heroicCardTitle != null) s_heroicCardTitle.text = "   " + GameLocalization.T("HEROIC MODE", "โหมดฮีโรอิค (HEROIC)");
        if (s_heroicCardBody != null) s_heroicCardBody.text = GameLocalization.T("• Boss HP: 2.15x | ATK: 1.55x\n• +50% Gold | Poise: 1.50x\n• Chest: 1x Gold + 5% Red!", "• เลือดบอส: ×2.15 | ตีแรง: ×1.55\n• +50% Gold | ทรงตัว ×1.50\n• กล่องการันตีทอง 1 + แดง 5%!");
        if (s_mythicCardTitle != null) s_mythicCardTitle.text = "   " + GameLocalization.T("MYTHIC+ (Lv.75-99)", "มายา+ (Lv.75-99)");
        if (s_mythicCardBody != null) s_mythicCardBody.text = GameLocalization.T("• Boss HP: 3.85x | ATK: 2.05x\n• +120% Gold & 2x Drops\n• Chest: 1x Gold + 5% Red!", "• เลือดบอส: ×3.85 | ตีแรง: ×2.05\n• +120% Gold & ดรอป x2\n• กล่องการันตีทอง 1 + แดง 5%!");
    }

    private static Image CreateModeInfoCard(
        Transform parent, Font font, Vector2 pos, float width, Sprite iconSp, string heading, string body, Color titleColor, out Text titleOut, out Text bodyOut)
    {
        var go = new GameObject($"Card_{heading}", typeof(RectTransform), typeof(Image));
        go.transform.SetParent(parent, false);
        var rt = (RectTransform)go.transform;
        rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 1f);
        rt.anchoredPosition = pos;
        rt.sizeDelta = new Vector2(width, 148f);
        var bg = go.GetComponent<Image>();
        bg.sprite = GrimoireTheme.GetParchmentInsetSprite();
        bg.type = Image.Type.Sliced;

        var icGo = new GameObject("Icon", typeof(RectTransform), typeof(Image));
        icGo.transform.SetParent(go.transform, false);
        var irt = (RectTransform)icGo.transform;
        irt.anchorMin = irt.anchorMax = irt.pivot = new Vector2(0f, 1f);
        irt.anchoredPosition = new Vector2(16f, -14f);
        irt.sizeDelta = new Vector2(30f, 30f);
        var icImg = icGo.GetComponent<Image>();
        icImg.sprite = iconSp;
        icImg.preserveAspect = true;

        var hGo = new GameObject("Heading", typeof(RectTransform), typeof(Text));
        hGo.transform.SetParent(go.transform, false);
        var hrt = (RectTransform)hGo.transform;
        hrt.anchorMin = new Vector2(0f, 1f);
        hrt.anchorMax = new Vector2(1f, 1f);
        hrt.pivot = new Vector2(0.5f, 1f);
        hrt.anchoredPosition = new Vector2(0f, -14f);
        hrt.sizeDelta = new Vector2(-16f, 30f);
        var hTxt = hGo.GetComponent<Text>();
        hTxt.font = font;
        hTxt.fontSize = 16;
        hTxt.fontStyle = FontStyle.Bold;
        hTxt.alignment = TextAnchor.MiddleCenter;
        hTxt.color = titleColor;
        hTxt.text = "   " + heading;
        GameLocalization.EnsureThaiVerticalSafe(hTxt);
        titleOut = hTxt;

        var divGo = new GameObject("Divider", typeof(RectTransform), typeof(Image));
        divGo.transform.SetParent(go.transform, false);
        var drt = (RectTransform)divGo.transform;
        drt.anchorMin = drt.anchorMax = drt.pivot = new Vector2(0.5f, 1f);
        drt.anchoredPosition = new Vector2(0f, -48f);
        drt.sizeDelta = new Vector2(width - 36f, 6f);
        var dImg = divGo.GetComponent<Image>();
        dImg.sprite = GrimoireTheme.GetDividerGoldSprite();

        var bGo = new GameObject("Body", typeof(RectTransform), typeof(Text));
        bGo.transform.SetParent(go.transform, false);
        var brt = (RectTransform)bGo.transform;
        brt.anchorMin = new Vector2(0f, 0f);
        brt.anchorMax = new Vector2(1f, 1f);
        brt.offsetMin = new Vector2(18f, 12f);
        brt.offsetMax = new Vector2(-16f, -56f);
        var bTxt = bGo.GetComponent<Text>();
        bTxt.font = font;
        bTxt.fontSize = 13;
        bodyOut = bTxt;
        bTxt.fontStyle = FontStyle.Bold;
        bTxt.lineSpacing = 1.25f;
        bTxt.alignment = TextAnchor.UpperLeft;
        bTxt.color = new Color(0.22f, 0.16f, 0.11f, 1f);
        bTxt.text = body;
        GameLocalization.EnsureThaiVerticalSafe(bTxt);

        return bg;
    }

    private static Button CreateGrimoireWoodButton(
        Transform parent, Font font, Vector2 pos, Vector2 size, out Text label, UnityEngine.Events.UnityAction onClick)
    {
        var go = new GameObject("GrimoireActionBtn", typeof(RectTransform), typeof(Image), typeof(Button));
        go.transform.SetParent(parent, false);
        var rt = (RectTransform)go.transform;
        rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 1f);
        rt.anchoredPosition = pos;
        rt.sizeDelta = size;

        var img = go.GetComponent<Image>();
        Sprite woodNormal = GrimoireTheme.GetBtnWoodNormal();
        if (woodNormal != null)
        {
            img.sprite = woodNormal;
            img.type = Image.Type.Sliced;
            img.color = Color.white;
        }
        else
        {
            UITheme.ApplySlicedStyle(img, UITheme.JadeButton);
        }

        var btn = go.GetComponent<Button>();
        Sprite woodHover = GrimoireTheme.GetBtnWoodHover();
        Sprite woodPressed = GrimoireTheme.GetBtnWoodPressed();
        Sprite woodDisabled = GrimoireTheme.GetBtnWoodDisabled();
        if (woodHover != null && woodPressed != null)
        {
            btn.transition = Selectable.Transition.SpriteSwap;
            btn.spriteState = new SpriteState
            {
                highlightedSprite = woodHover,
                pressedSprite = woodPressed,
                selectedSprite = woodHover,
                disabledSprite = woodDisabled != null ? woodDisabled : woodNormal
            };
        }
        btn.onClick.AddListener(onClick);

        var tGo = new GameObject("Label", typeof(RectTransform), typeof(Text));
        tGo.transform.SetParent(go.transform, false);
        StretchFull((RectTransform)tGo.transform);
        label = tGo.GetComponent<Text>();
        label.font = font;
        label.fontSize = 15;
        label.fontStyle = FontStyle.Bold;
        label.alignment = TextAnchor.MiddleCenter;
        label.color = GrimoireTheme.BrassGoldBright;
        GameLocalization.EnsureThaiVerticalSafe(label);
        UITheme.AddShadow(tGo, 1.5f);

        return btn;
    }

    private static void StretchFull(RectTransform rt)
    {
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = Vector2.zero;
        rt.offsetMax = Vector2.zero;
    }
}
