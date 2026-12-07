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
    private Image _fanfareRewardIcon;
    private RectTransform _fanfareSubTextRt;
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

        // ป้ายคืนชีพ Grimoire_RespawnBanner (418x130) หรือ Fallback CrimsonRibbon
        Sprite respawnBanner = GrimoireTheme.GetRespawnBannerSprite();
        Sprite crimsonBanner = respawnBanner ?? GrimoireTheme.GetBannerCrimsonSprite();
        var ribbon = MakeImage(band.transform, "DefeatedRibbon", crimsonBanner != null ? Color.white : UITheme.CrimsonDanger);
        if (respawnBanner != null)
        {
            GrimoireTheme.ApplySliced(ribbon, respawnBanner, Color.white);
        }
        else if (crimsonBanner != null)
        {
            ribbon.sprite = crimsonBanner;
            ribbon.type = Image.Type.Simple;
            ribbon.preserveAspect = false;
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

        _deathTitleText = MakeText(ribbon.transform, "DefeatedTitle", GameLocalization.T("YOU WERE DEFEATED", "คุณพ่ายแพ้ในการต่อสู้"), 24, FontStyle.Bold,
            TextAnchor.MiddleCenter, GrimoireTheme.BrassGoldBright,
            Vector2.zero, Vector2.one,
            respawnBanner != null ? new Vector2(88f, 22f) : new Vector2(108f, 56f),
            respawnBanner != null ? new Vector2(-88f, -22f) : new Vector2(-108f, -24f));
        _deathTitleText.horizontalOverflow = HorizontalWrapMode.Overflow;
        GameLocalization.EnsureThaiVerticalSafe(_deathTitleText);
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

        // ริบบิ้นทองสัดส่วนแท้ 4.75:1 (520 x 110)
        Sprite goldBanner = GrimoireTheme.GetBannerGoldSprite();
        _fanfareBannerImg = MakeImage(_fanfareRect, "FanfareRibbon", goldBanner != null ? Color.white : UITheme.BrushedGold);
        if (goldBanner != null)
        {
            _fanfareBannerImg.sprite = goldBanner;
            _fanfareBannerImg.type = Image.Type.Simple;
            _fanfareBannerImg.preserveAspect = false;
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

        _fanfareTitleText = MakeText(_fanfareBannerImg.transform, "FanfareTitle", "LEVEL UP!", 20, FontStyle.Bold,
            TextAnchor.MiddleCenter, GrimoireTheme.InkCrimson,
            Vector2.zero, Vector2.one, new Vector2(108f, 38f), new Vector2(-108f, -18f));
        _fanfareTitleText.horizontalOverflow = HorizontalWrapMode.Overflow;

        // ข้อความรองใต้ริบบิ้น (ป้ายสีเข้มขอบทองพร้อมช่องไอคอนรางวัลสำหรับหน้าแสดงความยินดีตอนส่งเควสต์)
        var subPill = MakeImage(_fanfareRect, "SubPill", new Color(0.11f, 0.08f, 0.05f, 0.92f));
        Sprite subPlaque = GrimoireTheme.GetTooltipDarkSprite();
        if (subPlaque != null)
            GrimoireTheme.ApplySliced(subPill, subPlaque, new Color(0.96f, 0.92f, 0.86f, 0.95f));
        else
            UITheme.ApplySlicedStyle(subPill, new Color(0.11f, 0.08f, 0.05f, 0.92f));
        UITheme.AddShadow(subPill.gameObject, 2.5f);
        var sprt = subPill.rectTransform;
        sprt.anchorMin = sprt.anchorMax = sprt.pivot = new Vector2(0.5f, 0f);
        sprt.anchoredPosition = new Vector2(0f, -6f);
        sprt.sizeDelta = new Vector2(500f, 38f);

        _fanfareRewardIcon = MakeImage(subPill.transform, "RewardIcon", Color.white);
        _fanfareRewardIcon.preserveAspect = true;
        var rirt = _fanfareRewardIcon.rectTransform;
        rirt.anchorMin = rirt.anchorMax = rirt.pivot = new Vector2(0f, 0.5f);
        rirt.anchoredPosition = new Vector2(14f, 0f);
        rirt.sizeDelta = new Vector2(26f, 26f);
        _fanfareRewardIcon.gameObject.SetActive(false);

        _fanfareSubText = MakeText(subPill.transform, "FanfareSub", "+1 Stat Point Available  •  Press [I]", 13, FontStyle.Bold,
            TextAnchor.MiddleCenter, GrimoireTheme.BrassGoldBright,
            Vector2.zero, Vector2.one, new Vector2(14f, 0f), new Vector2(-14f, 0f));
        _fanfareSubTextRt = _fanfareSubText.rectTransform;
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
        SetFanfareRewardIcon(null, Color.white);
        if (_fanfareTitleText != null)
        {
            _fanfareTitleText.text = newLevel >= PlayerCombat.MaxLevel
                ? $"MAX LEVEL REACHED  (Lv.{newLevel})"
                : $"LEVEL UP!   Lv.{newLevel}";
            _fanfareTitleText.color = GrimoireTheme.InkCrimson;
        }
        if (_fanfareSubText != null)
        {
            _fanfareSubText.color = GrimoireTheme.BrassGoldBright;
            _fanfareSubText.text = unspentPoints > 0
                ? GameLocalization.Tf("★ {0} Stat Point(s) Available  •  Press [I] to Upgrade", "★ มีแต้มสเตตัส {0} แต้ม  •  กด [I] เพื่ออัปเกรด", unspentPoints)
                : GameLocalization.T("Max HP, Stamina & Combat Power Increased!", "พลังชีวิต สตามิน่า และพลังโจมตีเพิ่มขึ้นแล้ว!");
        }
        TriggerFanfare(3.4f);
    }

    public void ShowBossDefeated(string bossDisplayName, float damageShare01 = -1f, int damageDealt = 0)
    {
        Sprite crown = GrimoireTheme.GetRpgIcon("Icon_Crown");
        if (crown == null) crown = GrimoireTheme.GetPinBoss();
        if (_fanfareEmblemImg != null)
        {
            _fanfareEmblemImg.sprite = crown != null ? crown : HudIcons.GetSprite("boss");
            _fanfareEmblemImg.color = Color.white;
            _fanfareEmblemImg.gameObject.SetActive(true);
        }
        SetFanfareRewardIcon(null, Color.white);
        if (_fanfareTitleText != null)
        {
            _fanfareTitleText.text = GameLocalization.T("WORLD BOSS DEFEATED!", "พิชิตบอสโลกสำเร็จ!");
            _fanfareTitleText.color = GrimoireTheme.InkCrimson;
        }
        if (_fanfareSubText != null)
        {
            string cleanName = string.IsNullOrEmpty(bossDisplayName) ? GameLocalization.T("Boss", "บอส") : bossDisplayName;
            _fanfareSubText.color = GrimoireTheme.BrassGoldBright;
            if (damageShare01 > 0.001f)
            {
                int pct = Mathf.Clamp(Mathf.RoundToInt(damageShare01 * 100f), 1, 100);
                string rank = pct >= 45 ? "S" : (pct >= 25 ? "A" : "B");
                _fanfareSubText.text = damageDealt > 0
                    ? GameLocalization.Tf("{0} Slain!  •  Rank {3}  •  Damage: {1:N0} ({2}%)  •  Loot Boss Chest [E]", "พิชิต {0} แล้ว!  •  แรงก์ {3}  •  ดาเมจ: {1:N0} ({2}%)  •  เปิดหีบรางวัล [E]", cleanName, damageDealt, pct, rank)
                    : GameLocalization.Tf("{0} Slain!  •  Rank {2}  •  Contribution: {1}%  •  Loot Boss Chest [E]", "พิชิต {0} แล้ว!  •  แรงก์ {2}  •  ส่วนร่วม: {1}%  •  เปิดหีบรางวัล [E]", cleanName, pct, rank);
            }
            else
            {
                _fanfareSubText.text = GameLocalization.Tf("{0} has fallen!  •  Approach Boss Chest & Press [E] to Claim Loot", "พิชิต {0} สำเร็จ!  •  เดินไปที่หีบรางวัลแล้วกด [E] เพื่อรับของ", cleanName);
            }
        }
        TriggerFanfare(5.0f);
    }

    /// <summary>
    /// แสดงแบนเนอร์แสดงความยินดีตอนส่งเควสต์สำเร็จพร้อมไอคอนไอเทมรางวัลและ EXP ที่ได้รับ
    /// </summary>
    public void ShowQuestCompleted(string questTitle, ItemData rewardItem, int rewardQty, int rewardExp)
    {
        Sprite emblem = GrimoireTheme.GetRpgIcon("Icon_TreasureChest");
        if (emblem == null) emblem = GrimoireTheme.GetIconLevelStar();
        if (_fanfareEmblemImg != null)
        {
            _fanfareEmblemImg.sprite = emblem != null ? emblem : HudIcons.GetSprite("chest");
            _fanfareEmblemImg.color = Color.white;
            _fanfareEmblemImg.gameObject.SetActive(true);
        }

        if (_fanfareTitleText != null)
        {
            _fanfareTitleText.text = GameLocalization.T("★ QUEST COMPLETED! ★", "★ สำเร็จภารกิจแล้ว! ★");
            _fanfareTitleText.color = GrimoireTheme.InkCrimson;
        }

        Sprite rewardSp = rewardItem != null ? HudIcons.GetForItem(rewardItem) : null;
        Color rewardTint = rewardItem != null ? HudIcons.GetIconTintColor(rewardItem) : Color.white;
        SetFanfareRewardIcon(rewardSp, rewardTint);

        if (_fanfareSubText != null)
        {
            string itemPart = rewardItem != null && rewardQty > 0
                ? GameLocalization.Tf("Received {0} x{1}", "ได้รับ {0} x{1}", rewardItem.displayName, rewardQty)
                : (string.IsNullOrWhiteSpace(questTitle)
                    ? GameLocalization.T("Quest Turned In!", "ส่งภารกิจเรียบร้อยแล้ว!")
                    : GameLocalization.Tf("Completed: {0}", "สำเร็จภารกิจ: {0}", questTitle));
            string expPart = rewardExp > 0 ? $"   •   +{rewardExp:N0} EXP" : string.Empty;
            _fanfareSubText.text = $"{itemPart}{expPart}";
            _fanfareSubText.color = rewardItem != null ? ItemData.GetTierColor(rewardItem.tier) : GrimoireTheme.BrassGoldBright;
        }

        GameAudioManager.Play(GameSfxCue.LevelUp);
        TriggerFanfare(4.4f);
    }

    private void SetFanfareRewardIcon(Sprite icon, Color tint)
    {
        bool hasIcon = icon != null;
        if (_fanfareRewardIcon != null)
        {
            _fanfareRewardIcon.gameObject.SetActive(hasIcon);
            if (hasIcon)
            {
                _fanfareRewardIcon.sprite = icon;
                _fanfareRewardIcon.color = tint;
            }
        }
        if (_fanfareSubText != null && _fanfareSubTextRt != null)
        {
            _fanfareSubText.alignment = hasIcon ? TextAnchor.MiddleLeft : TextAnchor.MiddleCenter;
            _fanfareSubTextRt.offsetMin = new Vector2(hasIcon ? 48f : 14f, 0f);
        }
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
                _deathTitleText.text = _deadCoopMode
                    ? GameLocalization.T("DOWNED IN BATTLE", "บาดเจ็บสาหัส รอเพื่อนช่วย")
                    : GameLocalization.T("YOU WERE DEFEATED", "คุณพ่ายแพ้ในการต่อสู้");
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
        var localDowned = PlayerCombat.Local;
        bool beingRevived = localDowned != null && localDowned.IsBeingRevivedNow;
        float revive01 = beingRevived ? Mathf.Clamp01(localDowned.ActiveReviveProgress01) : 0f;
        int revivePct = beingRevived ? Mathf.RoundToInt(revive01 * 100f) : -1;
        string reviverName = beingRevived ? localDowned.ActiveReviverName : null;

        EnsureDownedReviveProgressBar();
        if (_reviveBarRoot != null)
        {
            if (_reviveBarRoot.activeSelf != beingRevived)
                _reviveBarRoot.SetActive(beingRevived);
            if (beingRevived)
            {
                if (_reviveBarFill != null) _reviveBarFill.fillAmount = revive01;
                if (_reviveBarPctText != null)
                    _reviveBarPctText.text = GameLocalization.Tf("REVIVING... {0}%", "กำลังชุบชีวิต... {0}%", revivePct);
            }
        }
        string nearbyHelper = _deadCoopMode ? FindNearbyLivingAllyName(4.8f) : null;
        string helperKey = beingRevived ? $"REV:{reviverName}:{revivePct}" : nearbyHelper;
        if (_deathSubText != null && (remainSec != _lastDeadCountdownSec || !string.Equals(helperKey, _lastNearbyHelper, System.StringComparison.Ordinal)))
        {
            _lastDeadCountdownSec = remainSec;
            _lastNearbyHelper = helperKey;
            if (_deadCoopMode)
            {
                if (beingRevived)
                {
                    _deathSubText.text = GameLocalization.Tf(
                        "♥ {0} IS REVIVING YOU... {1}%  ({2}s)",
                        "♥ {0} กำลังชุบชีวิตคุณ... {1}%  ({2} วิ)",
                        reviverName, revivePct, remainSec);
                    _deathSubText.color = new Color(0.28f, 1.0f, 0.62f, 1f);
                }
                else if (!string.IsNullOrEmpty(nearbyHelper))
                {
                    _deathSubText.text = GameLocalization.Tf(
                        "♥ {0} is right beside you — Hold on for Revive! ({1}s)  •  [R] Respawn",
                        "♥ {0} อยู่ข้างตัวคุณแล้ว — รอเพื่อนชุบชีวิต! ({1} วิ)  •  [R] กลับเขตปลอดภัย",
                        nearbyHelper, remainSec);
                    _deathSubText.color = new Color(0.45f, 0.98f, 0.72f, 1f);
                }
                else
                {
                    _deathSubText.text = GameLocalization.Tf(
                        "Allies can [Hold G] to Revive you ({0}s)   •   Press [R] to Respawn in Safe Zone",
                        "เพื่อนสามารถกด [G ค้าง] เพื่อชุบชีวิตคุณ ({0}วิ)   •   กด [R] เพื่อกลับเขตปลอดภัย",
                        remainSec);
                    _deathSubText.color = GrimoireTheme.ParchmentLight;
                }
            }
            else
            {
                _deathSubText.text = GameLocalization.Tf("Returning to Safe Zone Sanctuary in {0}s...", "กำลังกลับสู่เขตปลอดภัยในอีก {0} วินาที...", remainSec);
                _deathSubText.color = GrimoireTheme.ParchmentLight;
            }
        }
    }

    private void HideDeathOverlay()
    {
        _wasDead = false;
        _lastDeadCountdownSec = -1;
        if (_deathGroup != null) _deathGroup.alpha = 0f;
        if (_deathRoot != null && _deathRoot.activeSelf)
            _deathRoot.SetActive(false);
        if (_reviveBarRoot != null)
            _reviveBarRoot.SetActive(false);
    }

    private GameObject _reviveBarRoot;
    private Image _reviveBarFill;
    private Text _reviveBarPctText;

    private void EnsureDownedReviveProgressBar()
    {
        if (_reviveBarRoot != null || _deathSubText == null) return;
        Transform parent = _deathSubText.transform.parent;
        if (parent == null) return;

        var barGo = new GameObject("DownedReviveBar", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        barGo.transform.SetParent(parent, false);
        var rt = (RectTransform)barGo.transform;
        rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
        Vector2 subPos = _deathSubText.rectTransform.anchoredPosition;
        rt.anchoredPosition = new Vector2(0f, subPos.y - 44f);
        rt.sizeDelta = new Vector2(380f, 18f);
        var bgImg = barGo.GetComponent<Image>();
        bgImg.color = new Color(0.06f, 0.12f, 0.09f, 0.90f);
        bgImg.raycastTarget = false;
        UITheme.AddOutline(barGo);

        var fillGo = new GameObject("Fill", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        fillGo.transform.SetParent(rt, false);
        var frt = (RectTransform)fillGo.transform;
        frt.anchorMin = Vector2.zero;
        frt.anchorMax = Vector2.one;
        frt.offsetMin = new Vector2(2f, 2f);
        frt.offsetMax = new Vector2(-2f, -2f);
        _reviveBarFill = fillGo.GetComponent<Image>();
        Texture2D wTex = Texture2D.whiteTexture;
        _reviveBarFill.sprite = Sprite.Create(wTex, new Rect(0f, 0f, wTex.width, wTex.height), new Vector2(0.5f, 0.5f));
        _reviveBarFill.type = Image.Type.Filled;
        _reviveBarFill.fillMethod = Image.FillMethod.Horizontal;
        _reviveBarFill.fillOrigin = (int)Image.OriginHorizontal.Left;
        _reviveBarFill.fillAmount = 0f;
        _reviveBarFill.color = new Color(0.26f, 0.96f, 0.62f, 1f);
        _reviveBarFill.raycastTarget = false;

        _reviveBarPctText = MakeText(rt, "PctLabel", "0%", 11, FontStyle.Bold, TextAnchor.MiddleCenter,
            Color.white, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
        UITheme.AddOutline(_reviveBarPctText.gameObject);

        _reviveBarRoot = barGo;
        _reviveBarRoot.SetActive(false);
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
            if (e != null && e.IsSpawned && e.Object != null && e.Object.IsValid && e.IsBoss && !_subscribedBosses.Contains(e))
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

        float share = _combat.Runner != null ? boss.GetPlayerDamageShare(_combat.Runner.LocalPlayer) : 0f;
        bool participated = share > 0f;
        float dist = Vector3.Distance(_combat.transform.position, boss.transform.position);
        if (!participated && dist > 95f) return;

        string bossName = !string.IsNullOrEmpty(boss.LockName)
            ? boss.LockName
            : boss.name.Replace("(Clone)", string.Empty).Replace("Boss_", string.Empty).Replace('_', ' ').Trim();
        int approxDmg = participated ? Mathf.RoundToInt(share * Mathf.Max(1, boss.ScaledMaxHealth)) : 0;
        ShowBossDefeated(bossName, share, approxDmg);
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

    private string _lastNearbyHelper;

    private string FindNearbyLivingAllyName(float maxDistance)
    {
        if (_combat == null) return null;
        Vector3 myPos = _combat.transform.position;
        float bestSqr = maxDistance * maxDistance;
        PlayerCombat best = null;
        for (int i = 0; i < PlayerCombat.All.Count; i++)
        {
            var other = PlayerCombat.All[i];
            if (other == null || other == _combat || !other.IsSpawned || other.IsDead) continue;
            float sqr = (other.transform.position - myPos).sqrMagnitude;
            if (sqr <= bestSqr)
            {
                bestSqr = sqr;
                best = other;
            }
        }
        return best != null ? PartyManager.GetDisplayName(best) : null;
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
