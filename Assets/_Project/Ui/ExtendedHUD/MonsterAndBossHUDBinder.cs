using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

public class MonsterAndBossHUDBinder : MonoBehaviour
{
    [Header("1. ซ่อน HUD ตัวเก่าไม่ให้ซ้อนทับ")]
    [SerializeField] private bool hideLegacyPlayerStatus = true;
    [SerializeField] private bool hideLegacyMinimap = true;
    [SerializeField] private bool hideLegacyHotbar = true;
    [SerializeField] private bool hideLegacyBossHud = true;
    [SerializeField] private bool hideLegacyQuestTracker = true;
    [SerializeField] private bool replaceLegacyMonsterBars = true;

    [Header("2. หลอดเลือดบนหัวมอนสเตอร์ปกติ")]
    [SerializeField] private MonsterOverheadHPBar monsterOverheadPrefab;
    [SerializeField] private float monsterHeightOffset = 1.45f;
    [SerializeField] private float riggedEnemyHeightOffset = 3.20f;
    [SerializeField] private float capsuleEnemyHeightOffset = 1.65f;

    [Header("3. ระยะแสดงหลอดเลือดบอสและป้าย Boss Zone")]
    [SerializeField] private float bossHudShowDistance = 45f;

    private readonly Dictionary<EnemyNPC, MonsterOverheadHPBar> _overheadBars = new Dictionary<EnemyNPC, MonsterOverheadHPBar>();
    private readonly List<EnemyNPC> _cleanupKeys = new List<EnemyNPC>();
    private readonly HashSet<EnemyNPC> _suppressedLegacyBars = new HashSet<EnemyNPC>();

    private readonly Dictionary<string, List<Canvas>> _legacyCanvasCache = new Dictionary<string, List<Canvas>>();
    private readonly List<ExtendedHUDController.QuestData> _questBuffer = new List<ExtendedHUDController.QuestData>(4);

    private QuestSystemManager _subscribedQuestMgr;
    private GameObject _legacyQuestTrackerObj;
    private bool _questDirty = true;
    private float _nextLegacyScanTime;

    private void Update()
    {
        if (Time.unscaledTime >= _nextLegacyScanTime)
        {
            _nextLegacyScanTime = Time.unscaledTime + 0.5f;
            ScanLegacyCanvases();
            SyncQuestManagerSubscription();
        }

        ApplyLegacyCanvasVisibility();
        UpdateBossHudLive();
        UpdateZoneBannerLive();
        UpdateInteractionPromptLive();
        UpdateNormalMonsterBarsLive();

        if (_questDirty)
            RefreshQuestHudLive();
    }

    private void LateUpdate()
    {
        if (hideLegacyQuestTracker)
            SuppressLegacyQuestTrackerBox();
    }

    private void OnDestroy()
    {
        if (_subscribedQuestMgr != null)
            _subscribedQuestMgr.QuestStateChanged -= HandleQuestStateChanged;

        foreach (var kv in _overheadBars)
        {
            if (kv.Value != null) Destroy(kv.Value.gameObject);
        }
        _overheadBars.Clear();
    }

    private void ScanLegacyCanvases()
    {
        CacheCanvasesForTypeName("PlayerStatusHud");
        CacheCanvasesForTypeName("MinimapUI");
        CacheCanvasesForTypeName("HotbarUI");
        CacheCanvasesForTypeName("BossHudUI");
    }

    private void CacheCanvasesForTypeName(string typeName)
    {
        if (!_legacyCanvasCache.TryGetValue(typeName, out var list))
        {
            list = new List<Canvas>();
            _legacyCanvasCache[typeName] = list;
        }
        list.RemoveAll(c => c == null);
        if (list.Count > 0) return;

        var behaviours = FindObjectsByType<MonoBehaviour>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        for (int i = 0; i < behaviours.Length; i++)
        {
            var mb = behaviours[i];
            if (mb == null || mb.GetType().Name != typeName) continue;
            CollectCanvasesFromBehaviour(mb, list);
        }
    }

    private static void CollectCanvasesFromBehaviour(MonoBehaviour mb, List<Canvas> targetList)
    {
        var childCanvases = mb.GetComponentsInChildren<Canvas>(true);
        for (int i = 0; i < childCanvases.Length; i++)
        {
            if (childCanvases[i] != null && !targetList.Contains(childCanvases[i]))
                targetList.Add(childCanvases[i]);
        }

        const BindingFlags flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        var fields = mb.GetType().GetFields(flags);
        for (int i = 0; i < fields.Length; i++)
        {
            object val = null;
            try { val = fields[i].GetValue(mb); } catch { continue; }
            if (val == null) continue;

            Canvas found = null;
            if (val is Canvas c) found = c;
            else if (val is GameObject go) found = go.GetComponentInParent<Canvas>(true) ?? go.GetComponentInChildren<Canvas>(true);
            else if (val is Component comp) found = comp.GetComponentInParent<Canvas>(true);

            if (found != null && !targetList.Contains(found))
                targetList.Add(found);
        }
    }

    private void ApplyLegacyCanvasVisibility()
    {
        if (hideLegacyPlayerStatus) SetCachedCanvasEnabled("PlayerStatusHud", false);
        if (hideLegacyHotbar) SetCachedCanvasEnabled("HotbarUI", false);
        if (hideLegacyBossHud) SetCachedCanvasEnabled("BossHudUI", false);

        if (hideLegacyMinimap)
        {
            bool worldMapOpen = MapManager.Instance != null && MapManager.Instance.IsWorldMapOpen;
            SetCachedCanvasEnabled("MinimapUI", worldMapOpen);
        }
    }

    private void SetCachedCanvasEnabled(string typeName, bool enabled)
    {
        if (!_legacyCanvasCache.TryGetValue(typeName, out var list)) return;
        for (int i = 0; i < list.Count; i++)
        {
            if (list[i] != null && list[i].enabled != enabled)
                list[i].enabled = enabled;
        }
    }

    private void SuppressLegacyQuestTrackerBox()
    {
        if (_legacyQuestTrackerObj == null && QuestDialogAndTrackerUI.Instance != null)
        {
            Transform trackerTf = QuestDialogAndTrackerUI.Instance.transform.Find("QuestUICanvas/QuestTrackerBorder");
            if (trackerTf != null)
            {
                _legacyQuestTrackerObj = trackerTf.gameObject;
                var cg = _legacyQuestTrackerObj.GetComponent<CanvasGroup>();
                if (cg == null) cg = _legacyQuestTrackerObj.AddComponent<CanvasGroup>();
                cg.alpha = 0f;
                cg.interactable = false;
                cg.blocksRaycasts = false;
                _legacyQuestTrackerObj.transform.localScale = Vector3.zero;
            }
        }

        if (_legacyQuestTrackerObj != null && _legacyQuestTrackerObj.activeSelf)
            _legacyQuestTrackerObj.SetActive(false);
    }

    private void SyncQuestManagerSubscription()
    {
        var qm = QuestSystemManager.Instance;
        if (qm == _subscribedQuestMgr) return;

        if (_subscribedQuestMgr != null)
            _subscribedQuestMgr.QuestStateChanged -= HandleQuestStateChanged;

        _subscribedQuestMgr = qm;
        if (_subscribedQuestMgr != null)
        {
            _subscribedQuestMgr.QuestStateChanged += HandleQuestStateChanged;
            _questDirty = true;
        }
    }

    private void HandleQuestStateChanged() => _questDirty = true;

    private void RefreshQuestHudLive()
    {
        var hud = ExtendedHUDController.Instance;
        if (hud == null) return;

        _questDirty = false;
        _questBuffer.Clear();

        var qm = QuestSystemManager.Instance;
        if (qm != null)
        {
            var activeList = qm.GetActiveTrackedQuests();
            for (int i = 0; i < activeList.Count; i++)
            {
                var (config, prog) = activeList[i];
                if (config == null || prog == null) continue;

                bool ready = prog.status == QuestStatus.ReadyToTurnIn;
                string progressStr = ready
                    ? $"• กำจัดครบแล้ว ({prog.currentKills} / {config.requiredKillCount}) — กลับไปส่งเควสต์!"
                    : $"• กำจัด {config.GetTargetDisplayName()}: {prog.currentKills} / {config.requiredKillCount}";

                _questBuffer.Add(new ExtendedHUDController.QuestData
                {
                    title = config.questTitle,
                    progress = progressStr,
                    reward = BuildQuestRewardString(config),
                    isCompleted = ready
                });
            }
        }

        if (_questBuffer.Count == 0)
        {
            _questBuffer.Add(new ExtendedHUDController.QuestData
            {
                title = "ยังไม่มีเควสต์ที่กำลังทำ",
                progress = "• คุยกับ NPC ที่มีเครื่องหมาย ! เพื่อรับเควสต์",
                reward = "รับได้ทีละ 1 เควสต์",
                isCompleted = false
            });
        }

        hud.SetQuests(_questBuffer);
    }

    private static string BuildQuestRewardString(NpcQuestConfig config)
    {
        bool hasItem = config.rewardItem != null && config.rewardItemAmount > 0;
        bool hasExp = config.rewardExp > 0;

        if (hasItem && hasExp)
            return $"รางวัล: {config.rewardItem.displayName} x{config.rewardItemAmount} • +{config.rewardExp:N0} EXP";
        if (hasItem)
            return $"รางวัล: {config.rewardItem.displayName} x{config.rewardItemAmount}";
        if (hasExp)
            return $"รางวัล: +{config.rewardExp:N0} EXP";
        return "รางวัล: ตามข้อตกลงของ NPC";
    }

    private void UpdateZoneBannerLive()
    {
        var hud = ExtendedHUDController.Instance;
        if (hud == null) return;

        var local = PlayerCombat.Local;
        if (local == null || !local.IsSpawned)
        {
            hud.SetZoneBanner(false, "", Color.clear, Color.clear, Color.clear);
            return;
        }

        if (SafeZone.IsPlayerInAnySafeZone(local))
        {
            hud.SetZoneBanner(
                true,
                "SAFE ZONE  •  Combat Disabled",
                new Color32(52, 196, 118, 255),
                new Color32(14, 46, 32, 235),
                new Color32(154, 255, 196, 255));
            return;
        }

        EnemyNPC boss = FindNearestAliveBoss();
        if (boss != null)
        {
            hud.SetZoneBanner(
                true,
                $"BOSS ZONE  •  {CleanMonsterName(boss.name, true)}",
                new Color32(214, 48, 52, 255),
                new Color32(54, 14, 18, 240),
                new Color32(255, 210, 120, 255));
            return;
        }

        hud.SetZoneBanner(false, "", Color.clear, Color.clear, Color.clear);
    }

    private void UpdateInteractionPromptLive()
    {
        var hud = ExtendedHUDController.Instance;
        if (hud == null) return;

        var local = PlayerCombat.Local;
        if (local == null || !local.IsSpawned || local.IsDead || GameplayInput.IsBlocked)
        {
            hud.SetInteractionPrompt(false, "", "", false);
            return;
        }

        LootChest nearestChest = null;
        float bestDist = float.MaxValue;

        for (int i = 0; i < LootChest.All.Count; i++)
        {
            var chest = LootChest.All[i];
            if (chest == null || chest.IsOpened || !chest.IsPlayerInRange(local)) continue;

            float d = Vector3.Distance(local.transform.position, chest.transform.position);
            if (d < bestDist)
            {
                bestDist = d;
                nearestChest = chest;
            }
        }

        if (nearestChest != null)
        {
            bool eligible = nearestChest.IsLocalPlayerEligible(out var contrib);
            if (!eligible)
            {
                hud.SetInteractionPrompt(true, "E", LootChest.LockedWarningMessage, isWarning: true);
            }
            else
            {
                string rankTag = contrib.isTopDps ? "TOP DPS" : $"{contrib.damageShare * 100f:0}% DMG";
                string msg = nearestChest.IsBossChest
                    ? $"Open Boss Reward Chest ({rankTag})"
                    : $"Open Camp Reward Chest ({rankTag})";
                hud.SetInteractionPrompt(true, "E", msg, isWarning: false);
            }
            return;
        }

        hud.SetInteractionPrompt(false, "", "", false);
    }

    private void UpdateBossHudLive()
    {
        var hud = ExtendedHUDController.Instance;
        if (hud == null) return;

        EnemyNPC activeBoss = FindNearestAliveBoss();
        if (activeBoss == null)
        {
            hud.HideBossBar();
            return;
        }

        string cleanName = CleanMonsterName(activeBoss.name, isBoss: true);
        string statusSuffix = "";
        if (activeBoss.State == NpcState.Staggered)
            statusSuffix = " • STAGGERED!";
        else if (activeBoss.IsTelegraphing && !string.IsNullOrEmpty(activeBoss.ActiveTelegraphName))
            statusSuffix = $" • ร่ายท่า: {activeBoss.ActiveTelegraphName}";
        else if (activeBoss.IsBossRegenerating)
            statusSuffix = " • กำลังฟื้นฟูเลือด";

        string topInfo = $"World Boss • ATK {activeBoss.ScaledAttackDamage} • DEF {activeBoss.ScaledDefense}{statusSuffix}";
        string rewardInfo = $"Co-op {Mathf.Max(1, activeBoss.CoopPeakPlayerCount)}x • EXP {activeBoss.ExperienceReward:N0} • Boss Chest";

        hud.SetBossData(cleanName, activeBoss.ScaledLevel, topInfo, rewardInfo, activeBoss.CurrentHealth, activeBoss.ScaledMaxHealth);
    }

    private EnemyNPC FindNearestAliveBoss()
    {
        Vector3 refPos = PlayerCombat.Local != null && PlayerCombat.Local.IsSpawned
            ? PlayerCombat.Local.transform.position
            : Vector3.zero;
        bool hasPlayer = PlayerCombat.Local != null && PlayerCombat.Local.IsSpawned;

        EnemyNPC best = null;
        float bestDist = bossHudShowDistance;

        for (int i = 0; i < EnemyNPC.All.Count; i++)
        {
            var e = EnemyNPC.All[i];
            if (e == null || !e.IsSpawned || !e.IsAlive || !e.IsBoss) continue;
            if (!hasPlayer) return e;

            float d = Vector3.Distance(refPos, e.transform.position);
            if (d <= bestDist)
            {
                bestDist = d;
                best = e;
            }
        }
        return best;
    }

    private void UpdateNormalMonsterBarsLive()
    {
        if (!replaceLegacyMonsterBars) return;

        _cleanupKeys.Clear();
        foreach (var kv in _overheadBars)
        {
            if (kv.Key == null || !kv.Key.IsSpawned || !kv.Key.IsAlive)
                _cleanupKeys.Add(kv.Key);
        }
        for (int i = 0; i < _cleanupKeys.Count; i++)
        {
            var deadEnemy = _cleanupKeys[i];
            if (_overheadBars.TryGetValue(deadEnemy, out var bar) && bar != null)
                Destroy(bar.gameObject);
            _overheadBars.Remove(deadEnemy);
            _suppressedLegacyBars.Remove(deadEnemy);
        }

        if (monsterOverheadPrefab == null) return;

        for (int i = 0; i < EnemyNPC.All.Count; i++)
        {
            var e = EnemyNPC.All[i];
            if (e == null || !e.IsSpawned || !e.IsAlive || e.IsBoss) continue;

            SuppressLegacyEnemyWorldBar(e);

            if (!_overheadBars.TryGetValue(e, out var bar) || bar == null)
            {
                bar = Instantiate(monsterOverheadPrefab, e.transform);
                bar.name = "MonsterOverheadHP_Live";
                float yOffset = e is MonsterEnemyNPC
                    ? monsterHeightOffset
                    : (e.HasRiggedModel ? riggedEnemyHeightOffset : capsuleEnemyHeightOffset);
                bar.transform.localPosition = new Vector3(0f, yOffset, 0f);
                bar.transform.localRotation = Quaternion.identity;
                _overheadBars[e] = bar;
            }

            bar.SetMonsterInfo(CleanMonsterName(e.name, false), e.ScaledLevel, BuildMonsterInfoTag(e), e.CurrentHealth, e.ScaledMaxHealth);
        }
    }

    private void SuppressLegacyEnemyWorldBar(EnemyNPC enemy)
    {
        if (_suppressedLegacyBars.Contains(enemy)) return;

        bool suppressedAny = false;
        if (enemy.WorldHealthBar != null)
        {
            var canvases = enemy.WorldHealthBar.GetComponentsInChildren<Canvas>(true);
            for (int i = 0; i < canvases.Length; i++)
            {
                canvases[i].enabled = false;
                suppressedAny = true;
            }
        }

        Transform legacyCanvasObj = enemy.transform.Find("EnemyWorldHealthBarCanvas");
        if (legacyCanvasObj != null)
        {
            var c = legacyCanvasObj.GetComponent<Canvas>();
            if (c != null)
            {
                c.enabled = false;
                suppressedAny = true;
            }
        }

        if (suppressedAny)
            _suppressedLegacyBars.Add(enemy);
    }

    private static string BuildMonsterInfoTag(EnemyNPC e)
    {
        string stats = $"ATK {e.ScaledAttackDamage} • DEF {e.ScaledDefense}";
        if (e.State == NpcState.Staggered) return stats + " • STAGGER";
        if (e is MonsterEnemyNPC mob)
        {
            if (mob.IsStunnedNet) return stats + " • STUN";
            if (mob.IsGuarding) return stats + " • GUARD";
        }
        return stats;
    }

    private static string CleanMonsterName(string rawName, bool isBoss)
    {
        if (string.IsNullOrWhiteSpace(rawName)) return isBoss ? "World Boss" : "Monster";
        string cleaned = rawName.Replace("(Clone)", string.Empty).Replace("Boss_", string.Empty).Trim();
        if (isBoss && cleaned.Equals("SovereignGolem", StringComparison.OrdinalIgnoreCase))
            return "Sovereign Golem";
        return cleaned;
    }
}