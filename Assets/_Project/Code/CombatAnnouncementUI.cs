using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// ระบบแบนเนอร์ประกาศเหตุการณ์สำคัญและหน้าจอตอนพ่ายแพ้ (AAA Non-Blocking Combat Announcements):
///   1. Death / Respawn Overlay: ขอบจอมืดแดง + ริบบิ้นแดง DEFEATED + นับถอยหลังเกิดใหม่ / ชุบชีวิต Co-op (ไม่บล็อก Input การชุบชีวิตหรือกด [R])
///   2. Level-Up Fanfare: ริบบิ้นทอง + ดาวเลเวลอัป (★ LEVEL UP! Lv.X ★) หน่วงเวลาเช็คหลังโหลดเซฟเพื่อไม่ให้เด้งตอนเข้าเกม
///   3. Boss Defeated Banner: ริบบิ้นทอง + มงกุฎ (★ WORLD BOSS DEFEATED ★) เมื่อบอสในระยะหรือบอสที่เราช่วยตีถูกกำจัด
///   - Zero-GC, ใช้ Time.unscaledDeltaTime, raycastTarget = false ทั้งหมด
/// </summary>
[DisallowMultipleComponent]
public sealed class CombatAnnouncementUI : MonoBehaviour
{
    public static CombatAnnouncementUI Instance { get; private set; }

    private PlayerCombat _combat;
    private Font _font;

    // 1. Death / Respawn Overlay
    private GameObject _deathRoot;
    private CanvasGroup _deathGroup;
    private Text _deathTitleText;
    private Text _deathSubText;
    private bool _wasDead;
    private float _deadElapsed;
    private float _deadDuration;
    private bool _deadCoopMode;
    private int _lastDeadCountdownSec = -1;

    // 2. Center Top-Mid Fanfare Banner (ใช้ร่วมกันอย่างมีคิวระหว่าง Level-Up และ Boss Defeated)
    private GameObject _fanfareRoot;
    private CanvasGroup _fanfareGroup;
    private RectTransform _fanfareRect;
    private Image _fanfareBannerImg;
    private Image _fanfareEmblemImg;
    private Text _fanfareTitleText;
    private Text _fanfareSubText;
    private float _fanfareTimer;
    private float _fanfareTotalDur;

    // ติดตามการเลเวลอัป (หน่วง 1.8 วินาทีหลัง Spawn เพื่อข้ามจังหวะ Cloud Save โหลดเลเวลเดิมเข้ามา)
    private bool _levelBaselineReady;
    private float _levelBaselineAt;
    private int _observedLevel = -1;

    // ติดตามการตายของบอสในฉาก
    private readonly HashSet<EnemyNPC> _subscribedBosses = new HashSet<EnemyNPC>();
    private float _nextBossScanAt;

    public static CombatAnnouncementUI EnsureFor(PlayerCombat combat)
    {
        if (combat == null || !combat.IsLocallyControlled) return null;
        if (Instance != null) return Instance;
        return combat.gameObject.AddComponent<CombatAnnouncementUI>();
    }

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(this);
            return;
        }
        Instance = this;
        _combat = GetComponent<PlayerCombat>();
        _font = UITheme.GetFont();
        _levelBaselineAt = Time.unscaledTime + 1.8f;
        BuildUI();
    }

    private void OnDestroy()
    {
        foreach (var b in _subscribedBosses)
        {
            if (b != null) b.Died -= OnBossDied;
        }
        _subscribedBosses.Clear();
        if (Instance == this) Instance = null;
    }

    private void BuildUI()
    {
        var canvasGo = new GameObject("CombatAnnouncementCanvas");
        canvasGo.transform.SetParent(transform, false);
        UITheme.ConfigureCanvas(canvasGo, UISortOrder.Toast, addRaycaster: false);

        BuildDeathOverlay(canvasGo.transform);
        BuildFanfareBanner(canvasGo.transform);
    }

    private void BuildDeathOverlay(Transform canvasRoot)
    {
        // ฟิล์มมืดอมแดงเต็มจอแบบไม่รับ Raycast (ให้ผู้เล่นกด [Esc] หรือ [R] ได้ปกติ)
        var scrim = MakeImage(canvasRoot, "DeathOverlay", new Color(0.14f, 0.02f, 0.03f, 0.68f));
        FillWithPadding(scrim.rectTransform, 0f);
        _deathRoot = scrim.gameObject;
        _deathGroup = _deathRoot.AddComponent<CanvasGroup>();
        _deathGroup.blocksRaycasts = false;
        _deathGroup.interactable = false;
        _deathGroup.alpha = 0f;

        // แถบคาดกลางจอมืดนุ่มเพิ่มความเด่นชัดให้ริบบิ้นแดง
        var band = MakeImage(scrim.transform, "CenterBand", new Color(0.05f, 0.01f, 0.015f, 0.72f));
        var brt = band.rectTransform;
        brt.anchorMin = new Vector2(0f, 0.5f);
        brt.anchorMax = new Vector2(1f, 0.5f);
        brt.pivot = new Vector2(0.5f, 0.5f);
        brt.anchoredPosition = new Vector2(0f, 12f);
        brt.sizeDelta = new Vector2(0f, 196f);

        // ริบบิ้นแดง DEFEATED สัดส่วน 3.70:1 (520 x 140)
        Sprite crimsonBanner = GrimoireTheme.GetBannerCrimsonSprite();
        var ribbon = MakeImage(band.transform, "DefeatedRibbon", crimsonBanner != null ? Color.white : UITheme.CrimsonDanger);
        if (crimsonBanner != null)
        {
            ribbon.sprite = crimsonBanner;
            ribbon.type = Image.Type.Simple;
            ribbon.preserveAspect = true;
        }
        else
        {
            UITheme.ApplySlicedStyle(ribbon, UITheme.CrimsonDanger);
        }
        UITheme.AddShadow(ribbon.gameObject, 4f);
        var rrt = ribbon.rectTransform;
        rrt.anchorMin = rrt.anchorMax = rrt.pivot = new Vector2(0.5f, 0.5f);
        rrt.anchoredPosition = new Vector2(0f, 22f);
        rrt.sizeDelta = new Vector2(518f, 140f);

        _deathTitleText = MakeText(ribbon.transform, "DefeatedTitle", "YOU WERE DEFEATED", 26, FontStyle.Bold,
            TextAnchor.MiddleCenter, GrimoireTheme.BrassGoldBright,
            Vector2.zero, Vector2.one, new Vector2(110f, 68f), new Vector2(-110f, -14f));
        UITheme.AddOutline(_deathTitleText.gameObject, new Color(0.05f, 0.01f, 0.01f, 0.96f), 1.5f);

        _deathSubText = MakeText(band.transform, "RespawnCountdown", "Respawning in 4s...", 16, FontStyle.Bold,
            TextAnchor.MiddleCenter, GrimoireTheme.ParchmentLight,
            new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 28f), new Vector2(720f, 34f));
        UITheme.AddOutline(_deathSubText.gameObject, new Color(0.05f, 0.02f, 0.02f, 0.96f), 1.2f);

        _deathRoot.SetActive(false);
    }

    private void BuildFanfareBanner(Transform canvasRoot)
    {
        var holder = new GameObject("FanfareBannerRoot", typeof(RectTransform));
        holder.transform.SetParent(canvasRoot, false);
        _fanfareRoot = holder;
        _fanfareGroup = holder.AddComponent<CanvasGroup>();
        _fanfareGroup.blocksRaycasts = false;
        _fanfareGroup.interactable = false;
        _fanfareGroup.alpha = 0f;

        _fanfareRect = (RectTransform)holder.transform;
        _fanfareRect.anchorMin = _fanfareRect.anchorMax = _fanfareRect.pivot = new Vector2(0.5f, 1f);
        _fanfareRect.anchoredPosition = new Vector2(0f, -138f);
        _fanfareRect.sizeDelta = new Vector2(540f, 160f);

        // เหรียญตราดาวเลเวล / มงกุฎบอสด้านบนสุดของริบบิ้นทอง
        _fanfareEmblemImg = MakeImage(_fanfareRect, "FanfareEmblem", Color.white);
        _fanfareEmblemImg.preserveAspect = true;
        UITheme.AddShadow(_fanfareEmblemImg.gameObject, 3f);
        var ert = _fanfareEmblemImg.rectTransform;
        ert.anchorMin = ert.anchorMax = ert.pivot = new Vector2(0.5f, 1f);
        ert.anchoredPosition = new Vector2(0f, 10f);
        ert.sizeDelta = new Vector2(54f, 54f);

        // ริบบิ้นทองสัดส่วน 4.75:1 (520 x 110)
        Sprite goldBanner = GrimoireTheme.GetBannerGoldSprite();
        _fanfareBannerImg = MakeImage(_fanfareRect, "FanfareRibbon", goldBanner != null ? Color.white : UITheme.BrushedGold);
        if (goldBanner != null)
        {
            _fanfareBannerImg.sprite = goldBanner;
            _fanfareBannerImg.type = Image.Type.Simple;
            _fanfareBannerImg.preserveAspect = true;
        }
        else
        {
            UITheme.ApplySlicedStyle(_fanfareBannerImg, UITheme.BrushedGold);
        }
        UITheme.AddShadow(_fanfareBannerImg.gameObject, 4f);
        var brt = _fanfareBannerImg.rectTransform;
        brt.anchorMin = brt.anchorMax = brt.pivot = new Vector2(0.5f, 1f);
        brt.anchoredPosition = new Vector2(0f, -34f);
        brt.sizeDelta = new Vector2(520f, 110f);

        _fanfareTitleText = MakeText(_fanfareBannerImg.transform, "FanfareTitle", "LEVEL UP!", 21, FontStyle.Bold,
            TextAnchor.MiddleCenter, GrimoireTheme.InkCrimson,
            Vector2.zero, Vector2.one, new Vector2(108f, 46f), new Vector2(-108f, -12f));

        // ข้อความรองใต้ริบบิ้น (ป้ายสีเข้มขอบทองบางให้อ่านชัดบนทุกพื้นหลังฉาก)
        var subPill = MakeImage(_fanfareRect, "SubPill", new Color(0.08f, 0.06f, 0.04f, 0.84f));
        UITheme.ApplySlicedStyle(subPill, new Color(0.08f, 0.06f, 0.04f, 0.84f));
        var sprt = subPill.rectTransform;
        sprt.anchorMin = sprt.anchorMax = sprt.pivot = new Vector2(0.5f, 0f);
        sprt.anchoredPosition = new Vector2(0f, 0f);
        sprt.sizeDelta = new Vector2(420f, 28f);

        _fanfareSubText = MakeText(subPill.transform, "FanfareSub", "+1 Stat Point Available  •  Press [I]", 13, FontStyle.Bold,
            TextAnchor.MiddleCenter, GrimoireTheme.BrassGoldBright,
            Vector2.zero, Vector2.one, new Vector2(10f, 0f), new Vector2(-10f, 0f));
        UITheme.AddOutline(_fanfareSubText.gameObject);

        _fanfareRoot.SetActive(false);
    }

    public void ShowLevelUp(int newLevel, int unspentPoints)
    {
        Sprite star = GrimoireTheme.GetIconLevelStar();
        if (_fanfareEmblemImg != null)
        {
            _fanfareEmblemImg.sprite = star != null ? star : HudIcons.GetSprite("diamond");
            _fanfareEmblemImg.color = Color.white;
            _fanfareEmblemImg.gameObject.SetActive(true);
        }
        if (_fanfareTitleText != null)
        {
            _fanfareTitleText.text = newLevel >= PlayerCombat.MaxLevel
                ? $"MAX LEVEL REACHED  (Lv.{newLevel})"
                : $"LEVEL UP!   Lv.{newLevel}";
            _fanfareTitleText.color = GrimoireTheme.InkCrimson;
        }
        if (_fanfareSubText != null)
        {
            _fanfareSubText.text = unspentPoints > 0
                ? $"★ {unspentPoints} Stat Point(s) Available  •  Press [I] to Upgrade"
                : "Max HP, Stamina & Combat Power Increased!";
        }
        TriggerFanfare(3.4f);
    }

    public void ShowBossDefeated(string bossDisplayName)
    {
        Sprite crown = GrimoireTheme.GetRpgIcon("Icon_Crown");
        if (crown == null) crown = GrimoireTheme.GetPinBoss();
        if (_fanfareEmblemImg != null)
        {
            _fanfareEmblemImg.sprite = crown != null ? crown : HudIcons.GetSprite("boss");
            _fanfareEmblemImg.color = Color.white;
            _fanfareEmblemImg.gameObject.SetActive(true);
        }
        if (_fanfareTitleText != null)
        {
            _fanfareTitleText.text = "WORLD BOSS DEFEATED!";
            _fanfareTitleText.color = GrimoireTheme.InkCrimson;
        }
        if (_fanfareSubText != null)
        {
            string cleanName = string.IsNullOrEmpty(bossDisplayName) ? "Boss" : bossDisplayName;
            _fanfareSubText.text = $"{cleanName} has fallen!  •  Boss Reward Chest Spawned";
        }
        TriggerFanfare(4.2f);
    }

    private void TriggerFanfare(float duration)
    {
        if (_fanfareRoot == null) return;
        _fanfareTotalDur = Mathf.Max(1.5f, duration);
        _fanfareTimer = _fanfareTotalDur;
        _fanfareRoot.SetActive(true);
        _fanfareGroup.alpha = 0f;
        _fanfareRect.localScale = new Vector3(0.88f, 0.88f, 1f);
    }

    private void Update()
    {
        float udt = Time.unscaledDeltaTime;

        UpdateFanfareAnimation(udt);

        if (_combat == null || !_combat.IsSpawned)
        {
            HideDeathOverlay();
            return;
        }

        UpdateDeathOverlay(udt);
        TrackLevelUp();
        ScanAndSubscribeBosses();
    }

    private void UpdateDeathOverlay(float udt)
    {
        bool dead = _combat.IsDead;
        if (dead && !_wasDead)
        {
            _wasDead = true;
            _deadElapsed = 0f;
            _deadCoopMode = HasLivingAlly();
            _deadDuration = _deadCoopMode ? 15f : 4f;
            _lastDeadCountdownSec = -1;
            if (_deathRoot != null) _deathRoot.SetActive(true);
            if (_deathTitleText != null)
                _deathTitleText.text = _deadCoopMode ? "DOWNED IN BATTLE" : "YOU WERE DEFEATED";
        }
        else if (!dead && _wasDead)
        {
            HideDeathOverlay();
            return;
        }

        if (!dead || _deathRoot == null) return;

        _deadElapsed += udt;
        if (_deathGroup != null)
            _deathGroup.alpha = Mathf.MoveTowards(_deathGroup.alpha, 1f, udt * 3.5f);

        int remainSec = Mathf.Max(0, Mathf.CeilToInt(_deadDuration - _deadElapsed));
        if (remainSec != _lastDeadCountdownSec && _deathSubText != null)
        {
            _lastDeadCountdownSec = remainSec;
            _deathSubText.text = _deadCoopMode
                ? $"Allies can [Hold G] to Revive you ({remainSec}s)   •   Press [R] to Respawn in Safe Zone"
                : $"Returning to Safe Zone Sanctuary in {remainSec}s...";
        }
    }

    private void HideDeathOverlay()
    {
        _wasDead = false;
        _lastDeadCountdownSec = -1;
        if (_deathGroup != null) _deathGroup.alpha = 0f;
        if (_deathRoot != null && _deathRoot.activeSelf)
            _deathRoot.SetActive(false);
    }

    private void UpdateFanfareAnimation(float udt)
    {
        if (_fanfareTimer <= 0f || _fanfareRoot == null) return;

        _fanfareTimer -= udt;
        if (_fanfareTimer <= 0f)
        {
            _fanfareGroup.alpha = 0f;
            _fanfareRoot.SetActive(false);
            return;
        }

        float elapsed = _fanfareTotalDur - _fanfareTimer;
        float alpha;
        if (elapsed < 0.25f)
        {
            float t = elapsed / 0.25f;
            alpha = t;
            float s = Mathf.Lerp(0.86f, 1.0f, 1f - (1f - t) * (1f - t));
            _fanfareRect.localScale = new Vector3(s, s, 1f);
        }
        else if (_fanfareTimer < 0.55f)
        {
            alpha = Mathf.Clamp01(_fanfareTimer / 0.55f);
            _fanfareRect.localScale = Vector3.one;
        }
        else
        {
            alpha = 1f;
            _fanfareRect.localScale = Vector3.one;
        }

        // ซ่อนชั่วคราวหากเปิดสมุดเต็มจออยู่เพื่อไม่ให้ซ้อนทับ
        _fanfareGroup.alpha = GameplayInput.IsBlocked ? 0f : alpha;
    }

    private void TrackLevelUp()
    {
        int curLvl = Mathf.Clamp(_combat.NetworkLevel, 1, PlayerCombat.MaxLevel);
        if (!_levelBaselineReady)
        {
            _observedLevel = curLvl;
            if (Time.unscaledTime >= _levelBaselineAt)
                _levelBaselineReady = true;
            return;
        }

        if (curLvl > _observedLevel)
        {
            _observedLevel = curLvl;
            ShowLevelUp(curLvl, _combat.NetworkUnspentStatPoints);
        }
        else if (curLvl < _observedLevel)
        {
            _observedLevel = curLvl;
        }
    }

    private void ScanAndSubscribeBosses()
    {
        if (Time.unscaledTime < _nextBossScanAt) return;
        _nextBossScanAt = Time.unscaledTime + 1.0f;

        for (int i = 0; i < EnemyNPC.All.Count; i++)
        {
            var e = EnemyNPC.All[i];
            if (e != null && e.IsBoss && !_subscribedBosses.Contains(e))
            {
                e.Died += OnBossDied;
                _subscribedBosses.Add(e);
            }
        }
    }

    private void OnBossDied(EnemyNPC boss)
    {
        _subscribedBosses.Remove(boss);
        if (boss == null || _combat == null || !_combat.IsSpawned) return;

        bool participated = _combat.Runner != null && boss.GetPlayerDamageShare(_combat.Runner.LocalPlayer) > 0f;
        float dist = Vector3.Distance(_combat.transform.position, boss.transform.position);
        if (!participated && dist > 95f) return;

        string bossName = !string.IsNullOrEmpty(boss.LockName)
            ? boss.LockName
            : boss.name.Replace("(Clone)", string.Empty).Replace("Boss_", string.Empty).Replace('_', ' ').Trim();
        ShowBossDefeated(bossName);
    }

    private bool HasLivingAlly()
    {
        for (int i = 0; i < PlayerCombat.All.Count; i++)
        {
            var other = PlayerCombat.All[i];
            if (other != null && other != _combat && other.IsSpawned && !other.IsDead)
                return true;
        }
        return false;
    }

    // ------------------------------------------------------------------ Helpers

    private static Image MakeImage(Transform parent, string name, Color color)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        go.transform.SetParent(parent, false);
        var img = go.GetComponent<Image>();
        img.color = color;
        img.raycastTarget = false;
        return img;
    }

    private Text MakeText(Transform parent, string name, string text, int size, FontStyle style,
        TextAnchor align, Color color, Vector2 anchorMin, Vector2 anchorMax, Vector2 anchoredOrOffsetMin, Vector2 sizeOrOffsetMax)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
        go.transform.SetParent(parent, false);
        var rt = (RectTransform)go.transform;
        rt.anchorMin = anchorMin;
        rt.anchorMax = anchorMax;
        if (anchorMin == anchorMax)
        {
            rt.pivot = anchorMin;
            rt.anchoredPosition = anchoredOrOffsetMin;
            rt.sizeDelta = sizeOrOffsetMax;
        }
        else
        {
            rt.offsetMin = anchoredOrOffsetMin;
            rt.offsetMax = sizeOrOffsetMax;
        }
        var t = go.GetComponent<Text>();
        t.font = _font;
        t.fontSize = size;
        t.fontStyle = style;
        t.alignment = align;
        t.color = color;
        t.text = text;
        t.raycastTarget = false;
        return t;
    }

    private static void FillWithPadding(RectTransform rt, float pad)
    {
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = new Vector2(pad, pad);
        rt.offsetMax = new Vector2(-pad, -pad);
    }
}
