using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// ป้ายประกาศชื่อพื้นที่แบบ Souls / Where Winds Meet (Zone Discovery Banner):
///   - เฟดขึ้นนุ่มๆ กลางบนจอเมื่อเดินเข้าสู่เขตปลอดภัย, แท่นวาร์ป, หรือเขตลานบอสโลก
///   - มีคูลดาวน์รายพื้นที่ 35 วินาที เพื่อไม่ให้เด้งซ้ำไปมาและซ่อนอัตโนมัติเมื่อ BossHudUI แสดงอยู่
///   - รองรับ 2 ภาษา (ไทย / อังกฤษ) เต็มรูปแบบ และ Zero Raycast Overhead
/// </summary>
[DisallowMultipleComponent]
public sealed class ZoneDiscoveryBannerUI : MonoBehaviour
{
    public static ZoneDiscoveryBannerUI Instance { get; private set; }

    private const float ZoneCooldownSeconds = 35f;
    private const float DisplayDuration = 3.2f;

    private readonly Dictionary<string, float> _lastShownAt = new Dictionary<string, float>(16);
    private string _currentZoneId = string.Empty;
    private float _nextScanAt;

    private GameObject _bannerRoot;
    private CanvasGroup _group;
    private Text _titleText;
    private Text _subText;
    private float _timer;
    private Font _font;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatic()
    {
        Instance = null;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Bootstrap()
    {
        if (Instance != null) return;
        var existing = FindAnyObjectByType<ZoneDiscoveryBannerUI>();
        if (existing != null)
        {
            Instance = existing;
            return;
        }
        var go = new GameObject("[ZoneDiscoveryBannerUI]");
        DontDestroyOnLoad(go);
        Instance = go.AddComponent<ZoneDiscoveryBannerUI>();
    }

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;
        _font = UITheme.GetFont();
        BuildUi();
    }

    private void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    private void BuildUi()
    {
        var canvasGo = new GameObject("ZoneDiscoveryCanvas");
        canvasGo.transform.SetParent(transform, false);
        UITheme.ConfigureCanvas(canvasGo, UISortOrder.Toast - 6, addRaycaster: false);

        _bannerRoot = new GameObject("ZoneBannerRoot", typeof(RectTransform));
        _bannerRoot.transform.SetParent(canvasGo.transform, false);
        _group = _bannerRoot.AddComponent<CanvasGroup>();
        _group.alpha = 0f;
        _group.blocksRaycasts = false;
        _group.interactable = false;

        var rt = (RectTransform)_bannerRoot.transform;
        rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 1f);
        rt.anchoredPosition = new Vector2(0f, -118f);
        rt.sizeDelta = new Vector2(560f, 82f);

        // ชื่อพื้นที่ขนาดใหญ่สีทองเหลืองสว่าง
        var titleGo = new GameObject("ZoneTitle", typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
        titleGo.transform.SetParent(rt, false);
        var trt = (RectTransform)titleGo.transform;
        trt.anchorMin = trt.anchorMax = trt.pivot = new Vector2(0.5f, 1f);
        trt.anchoredPosition = new Vector2(0f, 0f);
        trt.sizeDelta = new Vector2(560f, 38f);
        _titleText = titleGo.GetComponent<Text>();
        _titleText.font = _font;
        _titleText.fontSize = 26;
        _titleText.fontStyle = FontStyle.Bold;
        _titleText.alignment = TextAnchor.MiddleCenter;
        _titleText.color = GrimoireTheme.BrassGoldBright;
        _titleText.raycastTarget = false;
        GameLocalization.EnsureThaiVerticalSafe(_titleText);
        UITheme.AddOutline(titleGo, new Color(0.05f, 0.03f, 0.02f, 0.94f), 1.6f);

        // เส้นประดับทองเรียวกลาง
        var divGo = new GameObject("GoldDivider", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        divGo.transform.SetParent(rt, false);
        var divImg = divGo.GetComponent<Image>();
        Sprite goldDiv = GrimoireTheme.GetDividerGoldSprite();
        divImg.sprite = goldDiv != null ? goldDiv : UITheme.GetFillSprite();
        divImg.color = goldDiv != null ? Color.white : GrimoireTheme.BrassGold;
        divImg.raycastTarget = false;
        var drt = divImg.rectTransform;
        drt.anchorMin = drt.anchorMax = drt.pivot = new Vector2(0.5f, 1f);
        drt.anchoredPosition = new Vector2(0f, -38f);
        drt.sizeDelta = new Vector2(360f, goldDiv != null ? 14f : 2f);

        // คำบรรยายย่อยใต้เส้น
        var subGo = new GameObject("ZoneSubtitle", typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
        subGo.transform.SetParent(rt, false);
        var srt = (RectTransform)subGo.transform;
        srt.anchorMin = srt.anchorMax = srt.pivot = new Vector2(0.5f, 1f);
        srt.anchoredPosition = new Vector2(0f, -54f);
        srt.sizeDelta = new Vector2(520f, 24f);
        _subText = subGo.GetComponent<Text>();
        _subText.font = _font;
        _subText.fontSize = 13;
        _subText.fontStyle = FontStyle.Italic;
        _subText.alignment = TextAnchor.MiddleCenter;
        _subText.color = GrimoireTheme.ParchmentLight;
        _subText.raycastTarget = false;
        GameLocalization.EnsureThaiVerticalSafe(_subText);
        UITheme.AddOutline(subGo, new Color(0.05f, 0.03f, 0.02f, 0.92f), 1.1f);

        _bannerRoot.SetActive(false);
    }

    private void Update()
    {
        UpdateFadeAnimation(Time.unscaledDeltaTime);

        if (Time.unscaledTime < _nextScanAt) return;
        _nextScanAt = Time.unscaledTime + 0.55f;

        var local = PlayerCombat.Local;
        if (local == null || !local.IsSpawned || local.IsDead || GameplayInput.IsBlocked) return;
        if (BossHudUI.Instance != null && BossHudUI.Instance.IsVisible) return;

        Vector3 pos = local.transform.position;
        ResolveZoneAtPosition(pos, out string zoneId, out string title, out string subtitle, out Color titleCol);
        if (string.IsNullOrEmpty(zoneId) || zoneId == _currentZoneId) return;

        _currentZoneId = zoneId;
        if (_lastShownAt.TryGetValue(zoneId, out float lastTime) && (Time.unscaledTime - lastTime) < ZoneCooldownSeconds)
            return;

        _lastShownAt[zoneId] = Time.unscaledTime;
        ShowZoneBanner(title, subtitle, titleCol);
    }

    private static void ResolveZoneAtPosition(Vector3 pos, out string zoneId, out string title, out string subtitle, out Color titleCol)
    {
        if (SafeZone.IsPointInAnySafeZone(pos))
        {
            zoneId = "safe_sanctuary";
            title = GameLocalization.T("COMFORT SANCTUARY", "เขตปลอดภัยหมู่บ้าน");
            subtitle = GameLocalization.T("Safe Zone  •  Merchant, Blacksmith & Rest", "เขตปลอดภัย  •  ร้านค้า ช่างตีเหล็ก และจุดพักฟื้น");
            titleCol = new Color(0.45f, 0.96f, 0.74f, 1f);
            return;
        }

        // ตรวจลานบอสโลกในระยะ 46 เมตร (รองรับบอสใหม่ทุกสายพันธุ์พร้อมฉายาและสีประจำตัว!)
        for (int i = 0; i < EnemyNPC.All.Count; i++)
        {
            var e = EnemyNPC.All[i];
            if (e == null || !e.IsBoss || e.CurrentHealth <= 0 || !e.isActiveAndEnabled) continue;
            if ((e.transform.position - pos).sqrMagnitude <= 46f * 46f)
            {
                string bName = !string.IsNullOrEmpty(e.LockName) ? e.LockName : e.name.Replace("(Clone)", "").Replace("Boss_", "").Trim();
                var bridge = e.GetComponent<MonsterAnimatorBridge>();
                string titleEn = bridge != null && bridge.Config != null ? bridge.Config.bossTitleEn : string.Empty;
                string titleTh = bridge != null && bridge.Config != null ? bridge.Config.bossTitleTh : string.Empty;
                Color accent = bridge != null && bridge.Config != null ? bridge.Config.bossHudAccentColor : new Color(1.0f, 0.48f, 0.34f, 1f);

                zoneId = "boss_" + bName;
                title = GameLocalization.Tf("{0} ARENA", "ลานประลอง {0}", bName.ToUpperInvariant());
                subtitle = (!string.IsNullOrWhiteSpace(titleEn) || !string.IsNullOrWhiteSpace(titleTh))
                    ? GameLocalization.T(
                        $"{(string.IsNullOrWhiteSpace(titleEn) ? "World Boss" : titleEn)}  •  Danger!",
                        $"{(string.IsNullOrWhiteSpace(titleTh) ? titleEn : titleTh)}  •  ระวังอันตราย!")
                    : GameLocalization.T("World Boss Territory  •  Danger!", "อาณาเขตบอสโลก  •  ระวังอันตราย!");
                titleCol = Color.Lerp(accent, Color.white, 0.25f);
                return;
            }
        }

        // ตรวจแท่นวาร์ปในระยะ 20 เมตร
        for (int i = 0; i < TeleportWaystone.All.Count; i++)
        {
            var ws = TeleportWaystone.All[i];
            if (ws == null || !ws.isActiveAndEnabled) continue;
            if ((ws.transform.position - pos).sqrMagnitude <= 20f * 20f)
            {
                zoneId = "waystone_" + ws.WaystoneId;
                title = ws.DisplayName.ToUpperInvariant();
                subtitle = string.IsNullOrEmpty(ws.RegionSubtitle)
                    ? GameLocalization.T("Ancient Waystone Shrine", "แท่นวาร์ปโบราณ")
                    : ws.RegionSubtitle;
                titleCol = GrimoireTheme.BrassGoldBright;
                return;
            }
        }

        zoneId = string.Empty;
        title = string.Empty;
        subtitle = string.Empty;
        titleCol = GrimoireTheme.BrassGoldBright;
    }

    public void ShowZoneBanner(string title, string subtitle, Color titleColor)
    {
        if (_bannerRoot == null) return;
        _titleText.text = title;
        _titleText.color = titleColor;
        _subText.text = subtitle;
        _timer = DisplayDuration;
        _group.alpha = 0f;
        _bannerRoot.SetActive(true);
    }

    private void UpdateFadeAnimation(float udt)
    {
        if (_timer <= 0f || _bannerRoot == null) return;

        // ซ่อนทันทีหากหลอดเลือดบอสหรือหน้าต่าง Modal โผล่ขึ้นมาทับตำแหน่งด้านบนกลางจอ
        if (GameplayInput.IsBlocked || (BossHudUI.Instance != null && BossHudUI.Instance.IsVisible))
        {
            _timer = 0f;
            _group.alpha = 0f;
            if (_bannerRoot.activeSelf) _bannerRoot.SetActive(false);
            return;
        }

        _timer -= udt;
        if (_timer <= 0f)
        {
            _group.alpha = 0f;
            _bannerRoot.SetActive(false);
            return;
        }

        float elapsed = DisplayDuration - _timer;
        float alpha = elapsed < 0.45f
            ? Mathf.Clamp01(elapsed / 0.45f)
            : (_timer < 0.75f ? Mathf.Clamp01(_timer / 0.75f) : 1f);
        _group.alpha = alpha;
    }
}
