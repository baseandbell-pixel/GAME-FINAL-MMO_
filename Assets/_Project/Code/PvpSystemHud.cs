using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

/// <summary>
/// Native Grimoire PvP Flag HUD &amp; Hostile Player Overhead Signifier!
///   - Compact clickable [P] PvP Toggle Button tucked cleanly beneath [B] Bestiary (top-left).
///   - Displays current PvP Flag state (OFF / ON + Kill Count / 5s Disable Countdown).
///   - Renders a sleek Grimoire Crimson Ribbon [PVP] badge ONLY above OTHER PvP-flagged players (never on yourself!).
/// </summary>
[DisallowMultipleComponent]
public class PvpSystemHud : MonoBehaviour
{
    public static PvpSystemHud Instance { get; private set; }

    private Canvas _canvas;
    private GameObject _toggleBtnRoot;
    private Image _toggleBg;
    private Image _toggleIcon;
    private Text _toggleLabel;
    private readonly Dictionary<PlayerCombat, GameObject> _enemyPvpBadges = new Dictionary<PlayerCombat, GameObject>();
    private float _nextBadgeScanAt;

    public static PvpSystemHud EnsureExists()
    {
        if (Instance != null) return Instance;
        var go = new GameObject("PvpSystemHud");
        DontDestroyOnLoad(go);
        return go.AddComponent<PvpSystemHud>();
    }

    private void Awake()
    {
        if (Instance != null && Instance != this) { Destroy(gameObject); return; }
        Instance = this;
        BuildHudButton();
    }

    private void OnDestroy()
    {
        if (Instance == this) Instance = null;
        foreach (var kv in _enemyPvpBadges)
            if (kv.Value != null) Destroy(kv.Value);
        _enemyPvpBadges.Clear();
    }

    private void BuildHudButton()
    {
        Font font = UITheme.GetFont();
        var cGo = new GameObject("PvpHudCanvas");
        cGo.transform.SetParent(transform, false);
        _canvas = UITheme.ConfigureCanvas(cGo, UISortOrder.BossHud + 1, addRaycaster: true);

        var btnGo = new GameObject("PvpToggleButton", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Button));
        btnGo.transform.SetParent(cGo.transform, false);
        var rt = (RectTransform)btnGo.transform;
        rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0f, 1f);
        rt.anchoredPosition = new Vector2(18f, -250f);
        rt.sizeDelta = new Vector2(184f, 34f);
        _toggleBg = btnGo.GetComponent<Image>();
        Sprite plaque = GrimoireTheme.GetWoodPlaqueSprite();
        if (plaque != null) GrimoireTheme.ApplySliced(_toggleBg, plaque, Color.white);
        else UITheme.ApplySlicedStyle(_toggleBg, new Color(0.11f, 0.08f, 0.09f, 0.90f));
        UITheme.AddShadow(btnGo, 2f);

        var icGo = new GameObject("PvpIcon", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        icGo.transform.SetParent(btnGo.transform, false);
        var irt = (RectTransform)icGo.transform;
        irt.anchorMin = irt.anchorMax = irt.pivot = new Vector2(0f, 0.5f);
        irt.anchoredPosition = new Vector2(10f, 0f);
        irt.sizeDelta = new Vector2(20f, 20f);
        _toggleIcon = icGo.GetComponent<Image>();
        _toggleIcon.sprite = GrimoireTheme.GetIconShield();
        _toggleIcon.preserveAspect = true;
        _toggleIcon.raycastTarget = false;

        var txtGo = new GameObject("PvpLabel", typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
        txtGo.transform.SetParent(btnGo.transform, false);
        var trt = (RectTransform)txtGo.transform;
        trt.anchorMin = Vector2.zero;
        trt.anchorMax = Vector2.one;
        trt.offsetMin = new Vector2(34f, 2f);
        trt.offsetMax = new Vector2(-8f, -2f);
        _toggleLabel = txtGo.GetComponent<Text>();
        _toggleLabel.font = font;
        _toggleLabel.fontSize = 13;
        _toggleLabel.fontStyle = FontStyle.Bold;
        _toggleLabel.alignment = TextAnchor.MiddleCenter;
        _toggleLabel.resizeTextForBestFit = true;
        _toggleLabel.resizeTextMinSize = 10;
        _toggleLabel.resizeTextMaxSize = 13;
        _toggleLabel.raycastTarget = false;
        GameLocalization.EnsureThaiVerticalSafe(_toggleLabel);
        UITheme.AddOutline(txtGo);

        btnGo.GetComponent<Button>().onClick.AddListener(() =>
        {
            if (PlayerCombat.Local != null)
                PlayerCombat.Local.RequestTogglePvpFlag();
        });
        btnGo.SetActive(false);
        _toggleBtnRoot = btnGo;
    }

    private void Update()
    {
        PlayerCombat local = PlayerCombat.Local;
        bool inWorld = local != null && local.IsSpawned;
        if (_toggleBtnRoot != null && _toggleBtnRoot.activeSelf != inWorld)
            _toggleBtnRoot.SetActive(inWorld);
        if (!inWorld) return;

        if (GameUserSettings.WasPressedThisFrame(GameKeyAction.PvpToggle) && !GameplayInput.IsBlocked)
        {
            local.RequestTogglePvpFlag();
        }

        // Refresh button visual state
        bool pvpOn = local.IsPvpFlagged;
        float cdRemain = local.PvpDisableReadyAt > 0.1f ? Mathf.Max(0f, local.PvpDisableReadyAt - Time.time) : 0f;
        if (_toggleBg != null)
        {
            if (pvpOn)
            {
                Sprite redRib = GrimoireTheme.GetRibbonRedSprite();
                if (redRib == null) redRib = GrimoireTheme.GetWoodPlaqueSprite();
                if (redRib != null && _toggleBg.sprite != redRib)
                    GrimoireTheme.ApplySliced(_toggleBg, redRib, Color.white);
                float pulse = 0.88f + Mathf.Sin(Time.unscaledTime * 5.5f) * 0.12f;
                _toggleBg.color = new Color(1f, pulse, pulse, 1f);
            }
            else
            {
                Sprite plaque = GrimoireTheme.GetWoodPlaqueSprite();
                if (plaque != null && _toggleBg.sprite != plaque)
                    GrimoireTheme.ApplySliced(_toggleBg, plaque, Color.white);
                _toggleBg.color = Color.white;
            }
        }
        if (_toggleIcon != null)
        {
            _toggleIcon.sprite = pvpOn ? GrimoireTheme.GetIconSword() : GrimoireTheme.GetIconShield();
            _toggleIcon.color = pvpOn ? GrimoireTheme.BrassGoldBright : new Color(0.55f, 0.96f, 0.72f, 1f);
        }
        if (_toggleLabel != null)
        {
            string kPvp = GameUserSettings.GetKeyLabel(GameKeyAction.PvpToggle);
            if (pvpOn && cdRemain > 0.1f)
            {
                _toggleLabel.text = GameLocalization.Tf("[{0}] PvP OFF ({1}s)", "[{0}] ปิด PvP ({1}วิ)", kPvp, Mathf.CeilToInt(cdRemain));
                _toggleLabel.color = GrimoireTheme.BrassGoldBright;
            }
            else if (pvpOn)
            {
                string kTag = local.PvpKills > 0 ? $" ({local.PvpKills}K)" : "";
                _toggleLabel.text = GameLocalization.Tf("[{0}] PvP: ON", "[{0}] PvP: เปิด", kPvp) + kTag;
                _toggleLabel.color = GrimoireTheme.BrassGoldBright;
            }
            else
            {
                _toggleLabel.text = GameLocalization.Tf("[{0}] PvP: OFF", "[{0}] PvP: ปิด", kPvp);
                _toggleLabel.color = new Color(0.75f, 0.96f, 0.82f, 1f);
            }
        }

        UpdateEnemyPvpOverheadBadges(local);
    }

    private void UpdateEnemyPvpOverheadBadges(PlayerCombat local)
    {
        Camera cam = MultiplayerPerformanceManager.CachedMainCamera;
        if (cam != null)
        {
            foreach (var kv in _enemyPvpBadges)
            {
                if (kv.Key != null && kv.Value != null && kv.Value.activeSelf)
                {
                    kv.Value.transform.position = kv.Key.transform.position + Vector3.up * 2.38f;
                    kv.Value.transform.rotation = Quaternion.LookRotation(kv.Value.transform.position - cam.transform.position, Vector3.up);
                }
            }
        }

        if (Time.unscaledTime < _nextBadgeScanAt) return;
        _nextBadgeScanAt = Time.unscaledTime + 0.30f;

        // Prune despawned players
        var toRemove = new List<PlayerCombat>();
        foreach (var kv in _enemyPvpBadges)
        {
            if (kv.Key == null || !kv.Key.IsSpawned)
            {
                if (kv.Value != null) Destroy(kv.Value);
                toRemove.Add(kv.Key);
            }
        }
        for (int i = 0; i < toRemove.Count; i++) _enemyPvpBadges.Remove(toRemove[i]);

        for (int i = 0; i < PlayerCombat.All.Count; i++)
        {
            PlayerCombat other = PlayerCombat.All[i];
            if (other == null || other == local || !other.IsSpawned) continue;

            bool show = other.IsPvpFlagged && !other.IsDead && Vector3.Distance(local.transform.position, other.transform.position) <= 45f;
            if (show)
            {
                if (!_enemyPvpBadges.TryGetValue(other, out GameObject badge) || badge == null)
                {
                    badge = CreateEnemyPvpRibbonBadge();
                    _enemyPvpBadges[other] = badge;
                }
                if (!badge.activeSelf) badge.SetActive(true);
            }
            else if (_enemyPvpBadges.TryGetValue(other, out GameObject existing) && existing != null && existing.activeSelf)
            {
                existing.SetActive(false);
            }
        }
    }

    private static GameObject CreateEnemyPvpRibbonBadge()
    {
        var cGo = new GameObject("EnemyPvpRibbonCanvas", typeof(Canvas), typeof(CanvasScaler));
        var canvas = cGo.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.WorldSpace;
        cGo.transform.localScale = Vector3.one * 0.0052f;
        var crt = (RectTransform)cGo.transform;
        crt.sizeDelta = new Vector2(150f, 40f);

        var bgGo = new GameObject("Bg", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        bgGo.transform.SetParent(cGo.transform, false);
        var brt = (RectTransform)bgGo.transform;
        brt.anchorMin = Vector2.zero; brt.anchorMax = Vector2.one;
        brt.offsetMin = Vector2.zero; brt.offsetMax = Vector2.zero;
        var bg = bgGo.GetComponent<Image>();
        Sprite rib = GrimoireTheme.GetRibbonRedSprite();
        if (rib == null) rib = GrimoireTheme.GetBannerRedSprite();
        if (rib != null) GrimoireTheme.ApplySliced(bg, rib, Color.white);
        else UITheme.ApplySlicedStyle(bg, new Color(0.72f, 0.12f, 0.12f, 0.92f));

        var icGo = new GameObject("SwordIcon", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        icGo.transform.SetParent(bgGo.transform, false);
        var irt = (RectTransform)icGo.transform;
        irt.anchorMin = irt.anchorMax = irt.pivot = new Vector2(0f, 0.5f);
        irt.anchoredPosition = new Vector2(14f, 0f);
        irt.sizeDelta = new Vector2(22f, 22f);
        var icImg = icGo.GetComponent<Image>();
        icImg.sprite = GrimoireTheme.GetIconSword();
        icImg.preserveAspect = true;

        var tGo = new GameObject("Label", typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
        tGo.transform.SetParent(bgGo.transform, false);
        var trt = (RectTransform)tGo.transform;
        trt.anchorMin = Vector2.zero; trt.anchorMax = Vector2.one;
        trt.offsetMin = new Vector2(36f, 2f); trt.offsetMax = new Vector2(-10f, -2f);
        var txt = tGo.GetComponent<Text>();
        txt.font = UITheme.GetFont();
        txt.fontSize = 18;
        txt.fontStyle = FontStyle.Bold;
        txt.alignment = TextAnchor.MiddleCenter;
        txt.resizeTextForBestFit = true;
        txt.resizeTextMinSize = 12;
        txt.resizeTextMaxSize = 19;
        txt.color = GrimoireTheme.BrassGoldBright;
        txt.text = "PVP";
        GameLocalization.EnsureThaiVerticalSafe(txt);
        UITheme.AddOutline(tGo);

        return cGo;
    }
}
