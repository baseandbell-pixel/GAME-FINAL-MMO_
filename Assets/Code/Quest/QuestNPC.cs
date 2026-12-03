using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading.Tasks;
using Firebase.Firestore;
using Fusion;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

// ============================================================================
// 1. โครงสร้างข้อมูลเควสต์ที่ปรับแต่งได้บนตัว NPC ในหน้า Inspector (ครบทั้ง 6 ข้อ)
// ============================================================================
[Serializable]
public class NpcQuestConfig
{
    [Header("1. ข้อมูลพื้นฐาน & การเซฟ Firebase")]
    [Tooltip("รหัสเควสต์ห้ามซ้ำกัน เช่น quest_camp1_01 (ใช้บันทึกลง Firebase Firestore)")]
    public string questId = "quest_01";
    public string questTitle = "กำจัดมอนสเตอร์";
    [Tooltip("รหัสเควสต์ก่อนหน้าที่ต้องส่งให้สำเร็จก่อนจึงจะปลดล็อกเควสต์นี้ (ปล่อยว่าง = รับได้ทันที)")]
    public string prerequisiteQuestId = "";
    [Min(1)]
    public int recommendedLevel = 1;
    public string targetZoneHint = "";
    [Tooltip("ติ๊กถูกหากต้องการให้รับเควสต์นี้ทำซ้ำได้เรื่อยๆ หลังส่งเควสต์แล้ว")]
    public bool isRepeatable = false;

    [Header("2. มอนสเตอร์เป้าหมาย & จำนวนที่ต้องสู้")]
    [Tooltip("ลาก Prefab ของ EnemyNPC ที่ต้องการให้ล่ามาใส่ (หรือปล่อยว่างเพื่อใช้ชื่อด้านล่าง / นับทุกตัว)")]
    public EnemyNPC targetMonsterPrefab;
    [Tooltip("คำค้นหาชื่อมอนสเตอร์ (รองรับหลายตัวคั่นด้วยเครื่องหมายจุลภาค เช่น Troll,Golem) — ปล่อยว่างทั้งคู่ = นับทุกตัว")]
    public string targetMonsterNameContains = "";
    [Min(1)]
    public int requiredKillCount = 3;

    [Header("3. ไอเทมรางวัล & จำนวนที่ได้รับ (เข้ากระเป๋าทันที)")]
    [Tooltip("ลากไฟล์ ItemData จากโฟลเดอร์ Resources/Items มาใส่")]
    public ItemData rewardItem;
    [Min(1)]
    public int rewardItemAmount = 1;
    [Min(0)]
    public int rewardExp = 100;
    [Min(0)]
    public int rewardGold = 0;

    [Header("4. อนิเมชั่นของ NPC หลังกดรับ/ส่งเควสต์")]
    [Tooltip("ชื่อ Parameter (Trigger) ใน Animator ของ NPC ที่จะเล่นตอนกดรับเควสต์")]
    public string acceptAnimationTrigger = "AcceptQuest";
    [Tooltip("ชื่อ Parameter (Trigger) ใน Animator ของ NPC ตอนส่งเควสต์สำเร็จ (ปล่อยว่างได้)")]
    public string completeAnimationTrigger = "";

    [Header("5. คำพูด (Dialog) ของ NPC แยกตามช่วงเวลา")]
    [TextArea(2, 4)]
    public string[] offerDialogLines =
    {
        "เจ้ามาได้จังหวะพอดี! แถวนี้มีมอนสเตอร์อาละวาดหนักมาก",
        "ช่วยไปจัดการพวกมันให้ข้าหน่อย แล้วกลับมาเอาของรางวัลได้เลย"
    };

    [TextArea(2, 4)]
    public string[] inProgressDialogLines =
    {
        "เจ้ายังจัดการพวกมันไม่ครบตามจำนวนเลย รีบไปจัดการให้เรียบร้อยก่อนนะ!"
    };

    [TextArea(2, 4)]
    public string[] readyToTurnInDialogLines =
    {
        "ยอดเยี่ยมมาก! เจ้าจัดการพวกมันได้หมดจริงๆ",
        "นี่คือของรางวัลที่ข้าสัญญาไว้ รับไปได้เลย!"
    };

    [TextArea(2, 4)]
    public string[] completedDialogLines =
    {
        "ขอบคุณที่ช่วยเหลือหมู่บ้านของเราอีกครั้งนะนักรบ!"
    };

    public bool MatchesEnemy(EnemyNPC enemy)
    {
        if (enemy == null) return false;

        string cleanSceneName = enemy.gameObject.name.Replace("(Clone)", "").Trim();
        string lockName = (enemy.Object != null && enemy.Object.IsValid) ? (enemy.LockName ?? "") : "";
        // ดึงชื่อสายพันธุ์จริงจาก MonsterAnimatorBridge (กรณีใช้มอนสเตอร์จากระบบ MonsterSystem_Manager)
        var bridge = enemy.GetComponent<MonsterAnimatorBridge>();
        string speciesName = (bridge != null && bridge.Config != null && !string.IsNullOrWhiteSpace(bridge.Config.monsterName))
            ? bridge.Config.monsterName.Trim()
            : "";

        if (targetMonsterPrefab != null)
        {
            string prefabName = targetMonsterPrefab.gameObject.name.Trim();
            // ตัดคำนำหน้า Enemy_ / Boss_ ออกเพื่อเทียบกับชื่อจริงหลังเกิดของ MonsterEnemyNPC (เช่น Enemy_Orc -> Orc)
            string strippedPrefab = prefabName;
            if (strippedPrefab.StartsWith("Enemy_", StringComparison.OrdinalIgnoreCase))
                strippedPrefab = strippedPrefab.Substring(6);
            else if (strippedPrefab.StartsWith("Boss_", StringComparison.OrdinalIgnoreCase))
                strippedPrefab = strippedPrefab.Substring(5);

            if (cleanSceneName.StartsWith(prefabName, StringComparison.OrdinalIgnoreCase) ||
                cleanSceneName.StartsWith(strippedPrefab, StringComparison.OrdinalIgnoreCase) ||
                (!string.IsNullOrEmpty(speciesName) && (speciesName.Equals(prefabName, StringComparison.OrdinalIgnoreCase) || speciesName.Equals(strippedPrefab, StringComparison.OrdinalIgnoreCase))) ||
                (!string.IsNullOrEmpty(lockName) && (lockName.IndexOf(prefabName, StringComparison.OrdinalIgnoreCase) >= 0 || lockName.IndexOf(strippedPrefab, StringComparison.OrdinalIgnoreCase) >= 0)))
            {
                return true;
            }
        }

        if (!string.IsNullOrWhiteSpace(targetMonsterNameContains))
        {
            string[] tokens = targetMonsterNameContains.Split(',');
            for (int i = 0; i < tokens.Length; i++)
            {
                string filter = tokens[i].Trim();
                if (string.IsNullOrEmpty(filter)) continue;
                if (cleanSceneName.IndexOf(filter, StringComparison.OrdinalIgnoreCase) >= 0 ||
                    (!string.IsNullOrEmpty(speciesName) && speciesName.IndexOf(filter, StringComparison.OrdinalIgnoreCase) >= 0) ||
                    lockName.IndexOf(filter, StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    return true;
                }
            }
            return false;
        }

        return targetMonsterPrefab == null;
    }

    public string GetTargetDisplayName()
    {
        if (!string.IsNullOrWhiteSpace(targetMonsterNameContains))
            return targetMonsterNameContains.Trim();
        if (targetMonsterPrefab != null)
            return targetMonsterPrefab.gameObject.name.Trim();
        return "Monster";
    }
}

// ============================================================================
// 2. คอมโพเนนต์หลักสำหรับแปะบนตัว NPC ในฉาก (QuestNPC)
// ============================================================================
public class QuestNPC : MonoBehaviour, IWorldInteractable
{
    public InteractionChannel Channel => InteractionChannel.NpcTalk;
    public int PriorityBias => 0;
    public float InteractionRange => interactRadius;
    public Vector3 InteractionWorldPosition => transform.position;
    public bool CanInteractNow(PlayerCombat player) => isActiveAndEnabled && player != null && player.IsSpawned && !player.IsDead;
    public void ExecuteInteraction(PlayerCombat player) => BeginInteraction();

    public string GetPromptLabel(PlayerCombat player)
    {
        if (quest == null) return GameLocalization.Tf("Talk to {0}", "คุยกับ {0}", npcName);
        var qm = QuestSystemManager.EnsureExists();
        var prog = qm.GetProgress(quest);
        bool hasOtherActive = prog.status == QuestStatus.NotStarted && qm.HasActiveQuest(out _);
        return prog.status switch
        {
            QuestStatus.NotStarted => hasOtherActive
                ? GameLocalization.Tf("Talk to {0} (Active Quest)", "คุยกับ {0} (มีภารกิจอื่นค้างอยู่)", npcName)
                : GameLocalization.Tf("Accept Quest  •  {0}", "รับภารกิจ  •  {0}", npcName),
            QuestStatus.InProgress => GameLocalization.Tf("Talk to {0} (In Progress)", "คุยกับ {0} (กำลังทำภารกิจ)", npcName),
            QuestStatus.ReadyToTurnIn => GameLocalization.Tf("Turn In Quest  •  {0} (Ready!)", "ส่งภารกิจ  •  {0} (พร้อมส่ง!)", npcName),
            _ => GameLocalization.Tf("Talk to {0}", "คุยกับ {0}", npcName)
        };
    }

    public Color GetPromptAccentColor(PlayerCombat player)
    {
        return new Color(0.32f, 0.96f, 0.72f, 1f);
    }

    public static readonly List<QuestNPC> All = new List<QuestNPC>();

    [Header("ข้อมูลตัวละคร NPC")]
    public string npcName = "Village Elder";

    [Header("ตั้งค่าเควสต์ของ NPC ตัวนี้ (ปรับแต่งได้ครบทุกส่วน)")]
    public NpcQuestConfig quest = new NpcQuestConfig();

    [Header("สายเควสต์ต่อเนื่อง (Main Quest Chain — ปลดล็อกทีละขั้นอัตโนมัติ)")]
    public List<NpcQuestConfig> questChain = new List<NpcQuestConfig>();

    [Header("ระยะกดคุย & อนิเมชั่น")]
    [Min(1f)] public float interactRadius = 3.2f;
    // แยกปุ่มคุยกับ NPC เป็น [G] เพื่อไม่ให้ชนกับปุ่มเก็บของ [E] หรือปุ่มสกิลในอนาคต [Q]/[E]
    public Key interactKey = InteractionManager.NpcTalkKey;
    [Tooltip("Animator ของตัว NPC (จะค้นหาให้อัตโนมัติถ้าปล่อยว่าง)")]
    public Animator npcAnimator;
    [Tooltip("หาก NPC มี NetworkObject ให้ลาก NetworkMecanimAnimator มาใส่เพื่อให้เพื่อนเห็นท่าทางพร้อมกัน (ไม่บังคับ)")]
    public NetworkMecanimAnimator networkAnimator;
    public bool showOverheadMarker = true;
    public float overheadMarkerHeight = 2.35f;

    public bool IsPlayerInRange { get; private set; }
    public float DistanceToLocalPlayer { get; private set; } = float.MaxValue;

    private TextMeshPro _overheadMarker;

    private void Awake()
    {
        if (npcAnimator == null) npcAnimator = GetComponentInChildren<Animator>();
        if (networkAnimator == null) networkAnimator = GetComponent<NetworkMecanimAnimator>();
        // อัปเกรด NPC ในฉากที่ยังค้างค่าปุ่มเก่า E ให้ย้ายมาใช้ปุ่ม G (ผ่าน InteractionManager กลาง) อัตโนมัติ
        if (interactKey == Key.E || interactKey == Key.Q)
            interactKey = InteractionManager.NpcTalkKey;
    }

    private void Start()
    {
        var qm = QuestSystemManager.EnsureExists();
        if (questChain != null && questChain.Count > 0)
        {
            for (int i = 0; i < questChain.Count; i++)
            {
                if (questChain[i] != null) qm.RegisterQuest(questChain[i]);
            }
            SyncActiveQuestFromChain();
        }
        else if (quest != null)
        {
            qm.RegisterQuest(quest);
        }

        qm.QuestStateChanged -= OnQuestStateUpdated;
        qm.QuestStateChanged += OnQuestStateUpdated;

        if (showOverheadMarker)
            BuildOverheadMarker();
    }

    private void OnQuestStateUpdated()
    {
        SyncActiveQuestFromChain();
        RefreshOverheadMarker();
    }

    private bool _isSyncingChain;

    /// <summary>
    /// เลือกเควสต์ปัจจุบันจาก questChain โดยอัตโนมัติ (พร้อมส่ง -> กำลังทำ -> เควสต์แรกที่ปลดล็อกและยังไม่เสร็จ -> เควสต์สุดท้าย)
    /// เพื่อให้ GrimoireQuestJournalView และป้าย !/? อัปเดตเองทันทีโดยไม่ต้องแก้โค้ด UI ของทีม
    /// </summary>
    public void SyncActiveQuestFromChain()
    {
        if (_isSyncingChain || questChain == null || questChain.Count == 0) return;
        _isSyncingChain = true;
        try
        {
            var qm = QuestSystemManager.Instance;
            if (qm == null)
            {
                quest = questChain[0];
                return;
            }

            // 1) เควสต์ที่พร้อมส่งหรือกำลังทำอยู่
            for (int i = 0; i < questChain.Count; i++)
            {
                var c = questChain[i];
                if (c == null) continue;
                var p = qm.GetProgress(c);
                if (p.status == QuestStatus.ReadyToTurnIn || p.status == QuestStatus.InProgress)
                {
                    quest = c;
                    return;
                }
            }

            // 2) เควสต์ถัดไปที่ยังไม่สำเร็จและปลดล็อกแล้ว
            for (int i = 0; i < questChain.Count; i++)
            {
                var c = questChain[i];
                if (c == null) continue;
                var p = qm.GetProgress(c);
                if (p.status != QuestStatus.Completed && qm.IsQuestUnlocked(c))
                {
                    quest = c;
                    return;
                }
            }

            // 3) เควสต์ทั้งหมดในสายนี้สำเร็จครบแล้ว -> แสดงเควสต์สุดท้าย
            quest = questChain[questChain.Count - 1];
        }
        finally
        {
            _isSyncingChain = false;
        }
    }

    private void OnEnable()
    {
        if (!All.Contains(this)) All.Add(this);
        InteractionManager.Register(this);
        if (QuestSystemManager.Instance != null)
            QuestSystemManager.Instance.QuestStateChanged += OnQuestStateUpdated;
    }

    private void OnDisable()
    {
        All.Remove(this);
        InteractionManager.Unregister(this);
        if (QuestSystemManager.Instance != null)
            QuestSystemManager.Instance.QuestStateChanged -= OnQuestStateUpdated;
    }

    private void Update()
    {
        RefreshOverheadMarker();

        var localPlayer = PlayerCombat.Local;
        if (localPlayer == null || !localPlayer.IsSpawned || localPlayer.IsDead)
        {
            IsPlayerInRange = false;
            DistanceToLocalPlayer = float.MaxValue;
            return;
        }

        Vector3 a = transform.position;
        Vector3 b = localPlayer.transform.position;
        a.y = 0f;
        b.y = 0f;
        DistanceToLocalPlayer = Vector3.Distance(a, b);
        IsPlayerInRange = DistanceToLocalPlayer <= interactRadius;

        var cam = MultiplayerPerformanceManager.CachedMainCamera;
        if (_overheadMarker != null && cam != null)
        {
            UpdateDistanceScaledOverheadMarker(cam);
        }

        // การรับปุ่มคุยกับ NPC ([G]) ถูกรวมศูนย์ไว้ที่ InteractionManager แล้ว เพื่อป้องกันการทับซ้อนกับ [E] และสกิล [Q]/[E]
    }

    private const float QuestMarkerMaxVisibleDist = 95f;
    private const float QuestMarkerFadeStartDist = 72f;

    /// <summary>
    /// ปรับขนาดและความโปร่งใสของ Marker เหนือหัว NPC ตามระยะกล้อง:
    ///   - ระยะใกล้ (&lt;= 10m): กะทัดรัด (0.85x) ไม่ใหญ่เกินตัว NPC
    ///   - ระยะกลาง–ไกล (10m..95m): ขยายชัดขึ้นตามระยะ (สูงสุด 3.05x) ให้มองเห็นได้ชัดเจนตั้งแต่ไกล
    ///   - เกิน 95m: ค่อยๆ จางหายและปิดการเรนเดอร์ (ไม่รกจอทุกระยะทั่วแผนที่)
    /// </summary>
    private void UpdateDistanceScaledOverheadMarker(Camera cam)
    {
        float dist = Vector3.Distance(cam.transform.position, transform.position);
        bool visible = !GameplayInput.IsBlocked && dist <= QuestMarkerMaxVisibleDist;
        if (_overheadMarker.enabled != visible)
            _overheadMarker.enabled = visible;
        if (!visible) return;

        float scale = dist <= 10f
            ? 0.85f
            : Mathf.Clamp(0.85f + (dist - 10f) * 0.032f, 0.85f, 3.05f);
        float extraLift = dist <= 10f
            ? 0f
            : Mathf.Clamp((dist - 10f) * 0.022f, 0f, 1.75f);

        Transform mt = _overheadMarker.transform;
        mt.localPosition = new Vector3(0f, overheadMarkerHeight + extraLift, 0f);
        mt.localScale = Vector3.one * scale;
        mt.rotation = cam.transform.rotation;

        float alpha = dist > QuestMarkerFadeStartDist
            ? Mathf.Clamp01(1f - (dist - QuestMarkerFadeStartDist) / (QuestMarkerMaxVisibleDist - QuestMarkerFadeStartDist))
            : 1f;
        if (Mathf.Abs(_overheadMarker.alpha - alpha) > 0.01f)
            _overheadMarker.alpha = alpha;
    }

    public static QuestNPC GetClosestInteractableNPC()
    {
        QuestNPC best = null;
        float bestDist = float.MaxValue;

        for (int i = 0; i < All.Count; i++)
        {
            var npc = All[i];
            if (npc == null || !npc.isActiveAndEnabled || !npc.IsPlayerInRange) continue;
            if (npc.DistanceToLocalPlayer < bestDist)
            {
                bestDist = npc.DistanceToLocalPlayer;
                best = npc;
            }
        }
        return best;
    }

    public void BeginInteraction()
    {
        if (quest == null || string.IsNullOrWhiteSpace(quest.questId))
        {
            Debug.LogWarning($"[QuestNPC] '{npcName}' ยังไม่ได้ตั้งค่า Quest Id!");
            return;
        }
        QuestDialogAndTrackerUI.EnsureExists().OpenDialog(this, quest);
    }

    public void PlayNpcAnimation(string triggerName)
    {
        if (string.IsNullOrWhiteSpace(triggerName)) return;
        string cleanTrigger = triggerName.Trim();

        var netObj = GetComponent<NetworkObject>();
        if (networkAnimator != null && netObj != null && netObj.IsValid && netObj.HasStateAuthority)
        {
            networkAnimator.SetTrigger(cleanTrigger);
            return;
        }

        if (npcAnimator != null && npcAnimator.isActiveAndEnabled)
        {
            npcAnimator.ResetTrigger(cleanTrigger);
            npcAnimator.SetTrigger(cleanTrigger);
        }
    }

    private void BuildOverheadMarker()
    {
        var go = new GameObject("QuestOverheadMarker");
        go.transform.SetParent(transform, false);
        go.transform.localPosition = new Vector3(0f, overheadMarkerHeight, 0f);

        _overheadMarker = go.AddComponent<TextMeshPro>();
        _overheadMarker.fontSize = 4.6f;
        _overheadMarker.fontStyle = FontStyles.Bold;
        _overheadMarker.alignment = TextAlignmentOptions.Center;
        _overheadMarker.textWrappingMode = TextWrappingModes.NoWrap;
        _overheadMarker.outlineWidth = 0.24f;
        _overheadMarker.outlineColor = new Color32(10, 8, 6, 235);
        RefreshOverheadMarker();
    }

    private void RefreshOverheadMarker()
    {
        if (_overheadMarker == null) return;
        if (quest == null || QuestSystemManager.Instance == null)
        {
            _overheadMarker.text = "";
            return;
        }

        var prog = QuestSystemManager.Instance.GetProgress(quest);
        switch (prog.status)
        {
            case QuestStatus.NotStarted:
                // ถ้ากำลังติดเควสต์อื่นอยู่ ให้เครื่องหมาย ! เป็นสีเทาเพื่อบอกว่ายังรับซ้อนไม่ได้
                bool busyWithOther = QuestSystemManager.Instance.HasActiveQuest(out _);
                string bangColor = busyWithOther ? "#8892A0" : "#FFD166";
                _overheadMarker.text = $"<color={bangColor}>!</color>\n<size=45%>{npcName}</size>";
                break;
            case QuestStatus.InProgress:
                _overheadMarker.text = $"<color=#A0AAB8>?</color>\n<size=45%>{npcName}</size>";
                break;
            case QuestStatus.ReadyToTurnIn:
                _overheadMarker.text = $"<color=#38E59E>?</color>\n<size=45%>{npcName}</size>";
                break;
            case QuestStatus.Completed:
                _overheadMarker.text = $"<size=45%>{npcName}</size>";
                break;
        }
    }

    private void OnDrawGizmosSelected()
    {
        Gizmos.color = new Color(0.2f, 0.9f, 0.65f, 0.8f);
        Gizmos.DrawWireSphere(transform.position, interactRadius);
    }
}

// ============================================================================
// 3. ระบบจัดการเควสต์ + นับมอนสเตอร์ + ส่งไอเทมเข้ากระเป๋า + Firebase Firestore
// ============================================================================
public enum QuestStatus
{
    NotStarted = 0,
    InProgress = 1,
    ReadyToTurnIn = 2,
    Completed = 3
}

[Serializable]
public class QuestProgress
{
    public string questId;
    public QuestStatus status = QuestStatus.NotStarted;
    public int currentKills = 0;
    public int completedCount = 0;
}

[FirestoreData]
public class FirestoreQuestRecord
{
    [FirestoreProperty] public string questId { get; set; }
    [FirestoreProperty] public int status { get; set; }
    [FirestoreProperty] public int currentKills { get; set; }
    [FirestoreProperty] public int completedCount { get; set; }
    [FirestoreProperty] public long updatedAtUnix { get; set; }
}

public class QuestSystemManager : MonoBehaviour
{
    public static QuestSystemManager Instance { get; private set; }

    public event Action QuestStateChanged;

    private readonly Dictionary<string, QuestProgress> _progressById = new Dictionary<string, QuestProgress>();
    private readonly Dictionary<string, NpcQuestConfig> _questConfigById = new Dictionary<string, NpcQuestConfig>();
    private readonly HashSet<EnemyNPC> _subscribedEnemies = new HashSet<EnemyNPC>();

    private string _loadedForUuid;
    private int _loadedProfileSlot = -999;
    private long _loadedProfileTicks = -1;
    private bool _isLoadingFirestore;

    [Serializable]
    private class LocalQuestSaveEnvelope
    {
        public int profileSlot;
        public long profileCreatedUtcTicks;
        public List<QuestProgress> quests = new List<QuestProgress>();
    }

    public static QuestSystemManager EnsureExists()
    {
        if (Instance != null) return Instance;
        var existing = FindAnyObjectByType<QuestSystemManager>();
        if (existing != null)
        {
            Instance = existing;
            return existing;
        }
        var go = new GameObject("QuestSystemManager");
        return go.AddComponent<QuestSystemManager>();
    }

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;
        QuestDialogAndTrackerUI.EnsureExists();
    }

    private void OnDestroy()
    {
        foreach (var enemy in _subscribedEnemies)
        {
            if (enemy != null) enemy.Died -= OnEnemyDied;
        }
        _subscribedEnemies.Clear();
        if (Instance == this) Instance = null;
    }

    private void Update()
    {
        for (int i = 0; i < EnemyNPC.All.Count; i++)
        {
            var enemy = EnemyNPC.All[i];
            if (enemy != null && !_subscribedEnemies.Contains(enemy))
            {
                enemy.Died += OnEnemyDied;
                _subscribedEnemies.Add(enemy);
            }
        }

        // แยกเซฟเควสต์ตาม Profile Slot อัตโนมัติ (Profile #1 Aurelia กับ Profile #2 Elara แยกกัน 100%)
        int activeSlot = CharacterProfileManager.ActiveProfileSlot;
        long activeTicks = CharacterProfileManager.ActiveProfileCreatedUtcTicks;
        if (activeSlot >= 0 && (activeSlot != _loadedProfileSlot || activeTicks != _loadedProfileTicks))
        {
            _loadedProfileSlot = activeSlot;
            _loadedProfileTicks = activeTicks;
            _loadedForUuid = null;
            LoadLocalQuestProgressForActiveProfile();
        }

        if (!_isLoadingFirestore && activeSlot >= 0 && GoogleAPI.instance != null && !string.IsNullOrEmpty(GoogleAPI.instance.uuid))
        {
            string scopedKey = $"{GoogleAPI.instance.uuid}_p{activeSlot}_{activeTicks}";
            if (_loadedForUuid != scopedKey)
            {
                _ = LoadFromFirestoreAsync(GoogleAPI.instance.uuid, scopedKey);
            }
        }
    }

    public bool IsQuestUnlocked(NpcQuestConfig config)
    {
        if (config == null) return false;
        if (string.IsNullOrWhiteSpace(config.prerequisiteQuestId)) return true;
        if (_progressById.TryGetValue(config.prerequisiteQuestId.Trim(), out var pre))
            return pre != null && (pre.status == QuestStatus.Completed || pre.completedCount > 0);
        return false;
    }

    private static string GetLocalQuestSavePath(int slotIndex)
    {
        int safeSlot = Mathf.Clamp(slotIndex, 0, CharacterProfileManager.MaxProfileSlots - 1);
        return Path.Combine(Application.persistentDataPath, $"LocalQuestProgress_p{safeSlot + 1}.json");
    }

    private static string GetFirestoreQuestCollectionName(int slotIndex)
    {
        return slotIndex <= 0 ? "quests" : $"quests_p{slotIndex + 1}";
    }

    private void LoadLocalQuestProgressForActiveProfile()
    {
        // รีเซ็ตสถานะทุกเควสต์ที่ลงทะเบียนไว้เป็น NotStarted ก่อนโหลดของ Profile นี้
        foreach (var kv in _questConfigById)
        {
            _progressById[kv.Key] = new QuestProgress
            {
                questId = kv.Key,
                status = QuestStatus.NotStarted,
                currentKills = 0,
                completedCount = 0
            };
        }

        string path = GetLocalQuestSavePath(_loadedProfileSlot);
        if (File.Exists(path))
        {
            try
            {
                var env = JsonUtility.FromJson<LocalQuestSaveEnvelope>(File.ReadAllText(path));
                bool ticksMatch = env != null &&
                                  (_loadedProfileTicks <= 0 || env.profileCreatedUtcTicks <= 0 || env.profileCreatedUtcTicks == _loadedProfileTicks);
                if (ticksMatch && env.quests != null)
                {
                    for (int i = 0; i < env.quests.Count; i++)
                    {
                        var q = env.quests[i];
                        if (q == null || string.IsNullOrEmpty(q.questId)) continue;
                        _progressById[q.questId] = q;
                    }
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[Quest] Local quest load skipped: {ex.Message}");
            }
        }

        QuestStateChanged?.Invoke();
    }

    private void SaveLocalQuestProgress()
    {
        if (_loadedProfileSlot < 0) return;
        try
        {
            var env = new LocalQuestSaveEnvelope
            {
                profileSlot = _loadedProfileSlot,
                profileCreatedUtcTicks = _loadedProfileTicks
            };
            foreach (var kv in _progressById)
            {
                if (kv.Value != null && !string.IsNullOrEmpty(kv.Value.questId))
                    env.quests.Add(kv.Value);
            }
            string path = GetLocalQuestSavePath(_loadedProfileSlot);
            string tmp = path + ".tmp";
            File.WriteAllText(tmp, JsonUtility.ToJson(env, true));
            if (File.Exists(path)) File.Delete(path);
            File.Move(tmp, path);
        }
        catch (Exception ex)
        {
            Debug.LogWarning($"[Quest] Local quest save skipped: {ex.Message}");
        }
    }

    public void RegisterQuest(NpcQuestConfig config)
    {
        if (config == null || string.IsNullOrWhiteSpace(config.questId)) return;
        bool isNew = !_questConfigById.ContainsKey(config.questId);
        _questConfigById[config.questId] = config;

        if (!_progressById.ContainsKey(config.questId))
        {
            isNew = true;
            _progressById[config.questId] = new QuestProgress
            {
                questId = config.questId,
                status = QuestStatus.NotStarted,
                currentKills = 0,
                completedCount = 0
            };
        }
        if (isNew)
            QuestStateChanged?.Invoke();
    }

    public QuestProgress GetProgress(NpcQuestConfig config)
    {
        if (config == null || string.IsNullOrWhiteSpace(config.questId))
            return new QuestProgress();

        RegisterQuest(config);
        var prog = _progressById[config.questId];

        if (prog.status == QuestStatus.Completed && config.isRepeatable)
        {
            prog.status = QuestStatus.NotStarted;
            prog.currentKills = 0;
            _ = SaveQuestToFirestoreAsync(prog);
        }

        return prog;
    }

    /// <summary>ตรวจสอบว่าผู้เล่นมีเควสต์ที่กำลังทำหรือรอส่งค้างอยู่หรือไม่ (จำกัดได้สูงสุด 1 เควสต์)</summary>
    public bool HasActiveQuest(out NpcQuestConfig activeConfig)
    {
        activeConfig = null;
        foreach (var kv in _progressById)
        {
            var prog = kv.Value;
            if (prog.status == QuestStatus.InProgress || prog.status == QuestStatus.ReadyToTurnIn)
            {
                _questConfigById.TryGetValue(kv.Key, out activeConfig);
                return true;
            }
        }
        return false;
    }

    public bool TryAcceptQuest(NpcQuestConfig config, out string failReason)
    {
        failReason = "";
        if (config == null)
        {
            failReason = GameLocalization.T("Quest data not found.", "ไม่พบข้อมูลเควสต์");
            return false;
        }

        if (!IsQuestUnlocked(config))
        {
            failReason = GameLocalization.T("Complete the previous main quest first.", "กรุณาทำภารกิจหลักก่อนหน้าให้สำเร็จก่อน");
            return false;
        }

        // บังคับรับเควสต์ได้ทีละ 1 เควสต์เท่านั้น
        if (HasActiveQuest(out var existingQuest))
        {
            string existingTitle = existingQuest != null ? existingQuest.questTitle : GameLocalization.T("another quest", "ภารกิจอื่น");
            failReason = GameLocalization.Tf(
                "Only 1 active quest allowed (Current: {0})",
                "คุณรับเควสต์ได้ทีละ 1 เควสต์ (กำลังทำ: {0})", existingTitle);
            return false;
        }

        var prog = GetProgress(config);
        if (prog.status != QuestStatus.NotStarted && !(prog.status == QuestStatus.Completed && config.isRepeatable))
        {
            failReason = GameLocalization.T("Cannot accept this quest right now.", "ไม่สามารถรับเควสต์นี้ได้ในขณะนี้");
            return false;
        }

        prog.status = QuestStatus.InProgress;
        prog.currentKills = 0;

        SaveLocalQuestProgress();
        GameAudioManager.Play(GameSfxCue.UiOpen);
        QuestStateChanged?.Invoke();
        _ = SaveQuestToFirestoreAsync(prog);
        return true;
    }

    /// <summary>ยกเลิกเควสต์ที่กำลังทำอยู่เพื่อให้ผู้เล่นสามารถรับเควสต์อื่นได้ทันที (รีเซ็ตเป็น NotStarted และบันทึก Firestore)</summary>
    public bool TryAbandonQuest(NpcQuestConfig config, out string failReason)
    {
        failReason = "";
        if (config == null || string.IsNullOrWhiteSpace(config.questId))
        {
            failReason = GameLocalization.T("Quest data not found.", "ไม่พบข้อมูลเควสต์");
            return false;
        }

        var prog = GetProgress(config);
        if (prog.status != QuestStatus.InProgress && prog.status != QuestStatus.ReadyToTurnIn)
        {
            failReason = GameLocalization.T("This quest is not active.", "เควสต์นี้ไม่ได้กำลังทำอยู่");
            return false;
        }

        prog.status = QuestStatus.NotStarted;
        prog.currentKills = 0;

        SaveLocalQuestProgress();
        QuestStateChanged?.Invoke();
        _ = SaveQuestToFirestoreAsync(prog);
        PlayerStatusHud.Instance?.ShowToast(
            GameLocalization.Tf("Quest abandoned: {0}", "ยกเลิกเควสต์: {0}", config.questTitle),
            new Color(1f, 0.70f, 0.36f), 2.8f);
        return true;
    }

    /// <summary>ยกเลิกเควสต์ที่กำลังทำอยู่ปัจจุบัน (เรียกจากหน้าเมนู [Esc] ได้ทุกที่ในโลก)</summary>
    public bool TryAbandonActiveQuest(out string abandonedTitle)
    {
        abandonedTitle = "";
        if (!HasActiveQuest(out var activeConfig) || activeConfig == null)
            return false;
        abandonedTitle = activeConfig.questTitle;
        return TryAbandonQuest(activeConfig, out _);
    }

    /// <summary>ค้นหาชื่อ NPC เจ้าของเควสต์จากฉากเพื่อแสดงบนม้วนกระดาษ Tracker</summary>
    public static string FindNpcNameForQuest(string questId)
    {
        if (string.IsNullOrWhiteSpace(questId)) return "";
        for (int i = 0; i < QuestNPC.All.Count; i++)
        {
            var npc = QuestNPC.All[i];
            if (npc == null) continue;
            if (npc.quest != null && string.Equals(npc.quest.questId, questId, StringComparison.Ordinal))
                return string.IsNullOrWhiteSpace(npc.npcName) ? "Quest NPC" : npc.npcName;
            if (npc.questChain != null)
            {
                for (int k = 0; k < npc.questChain.Count; k++)
                {
                    if (npc.questChain[k] != null && string.Equals(npc.questChain[k].questId, questId, StringComparison.Ordinal))
                        return string.IsNullOrWhiteSpace(npc.npcName) ? "Quest NPC" : npc.npcName;
                }
            }
        }
        return "";
    }

    public bool TryTurnInQuest(NpcQuestConfig config, out string failReason)
    {
        failReason = "";
        if (config == null)
        {
            failReason = "Invalid quest.";
            return false;
        }

        var prog = GetProgress(config);
        if (prog.status != QuestStatus.ReadyToTurnIn)
        {
            failReason = "Quest is not ready to turn in.";
            return false;
        }

        if (config.rewardItem != null && config.rewardItemAmount > 0)
        {
            var inv = InventoryManager.Local;
            if (inv == null || !inv.IsActivated)
            {
                failReason = "Inventory is not ready yet.";
                return false;
            }

            if (!inv.CanAdd(config.rewardItem, config.rewardItemAmount))
            {
                failReason = GameLocalization.T("Bag full! Clear space before claiming reward.", "กระเป๋าเต็ม! กรุณาเคลียร์ช่องว่างก่อนรับรางวัล");
                return false;
            }

            int leftover = inv.AddItem(config.rewardItem, config.rewardItemAmount);
            if (leftover > 0)
            {
                failReason = GameLocalization.T("Bag full! Could not add all reward items.", "กระเป๋าเต็ม! ไม่สามารถรับไอเทมได้ครบ");
                return false;
            }
        }

        if (config.rewardExp > 0 && PlayerCombat.Local != null && PlayerCombat.Local.IsSpawned)
        {
            PlayerCombat.Local.AddExperience(config.rewardExp);
        }

        if (config.rewardGold > 0 && InventoryManager.Local != null && InventoryManager.Local.IsActivated)
        {
            InventoryManager.Local.AddGold(config.rewardGold);
            PlayerStatusHud.Instance?.ShowToast(
                GameLocalization.Tf("Quest Reward: +{0:N0} Gold", "รางวัลภารกิจ: +{0:N0} Gold", config.rewardGold),
                new Color(1f, 0.84f, 0.28f, 1f), 2.4f);
        }

        prog.completedCount++;
        prog.status = config.isRepeatable ? QuestStatus.NotStarted : QuestStatus.Completed;
        prog.currentKills = 0;

        SaveLocalQuestProgress();
        GameAudioManager.Play(GameSfxCue.ForgeSuccess);
        PlayerSaveManager.Instance?.SaveNow("QuestRewardClaimed");
        QuestStateChanged?.Invoke();
        _ = SaveQuestToFirestoreAsync(prog);

        // แสดงแบนเนอร์แสดงความยินดีตอนส่งเควสต์สำเร็จพร้อมไอคอนไอเทมรางวัล + EXP!
        CombatAnnouncementUI.Instance?.ShowQuestCompleted(
            config.questTitle,
            config.rewardItem,
            config.rewardItemAmount,
            config.rewardExp);
        return true;
    }

    private void OnEnemyDied(EnemyNPC enemy)
    {
        _subscribedEnemies.Remove(enemy);
        if (enemy == null) return;

        var localPlayer = PlayerCombat.Local;
        if (localPlayer == null || !localPlayer.IsSpawned || localPlayer.IsDead) return;

        // เช็คว่าผู้เล่นต้องอยู่ใกล้จุดมอนตาย (<= 30m) หรือช่วยทำดาเมจใส่มอนตัวนี้จริง (กันคนยืน AFK ใน Safe Zone ผ่านเควสต์ฟรี)
        var runner = localPlayer.Runner;
        bool dealtDamage = runner != null && enemy.GetPlayerDamageShare(runner.LocalPlayer) > 0f;
        float dist = Vector3.Distance(localPlayer.transform.position, enemy.transform.position);
        if (!dealtDamage && dist > 30f) return;

        bool anyUpdated = false;

        foreach (var kv in _progressById)
        {
            var prog = kv.Value;
            if (prog.status != QuestStatus.InProgress) continue;
            if (!_questConfigById.TryGetValue(kv.Key, out var config) || config == null) continue;

            if (config.MatchesEnemy(enemy))
            {
                prog.currentKills = Mathf.Min(config.requiredKillCount, prog.currentKills + 1);
                if (prog.currentKills >= config.requiredKillCount)
                {
                    prog.status = QuestStatus.ReadyToTurnIn;
                }

                anyUpdated = true;
                SaveLocalQuestProgress();
                _ = SaveQuestToFirestoreAsync(prog);
            }
        }

        if (anyUpdated)
            QuestStateChanged?.Invoke();
    }

    public List<(NpcQuestConfig config, QuestProgress progress)> GetActiveTrackedQuests()
    {
        var list = new List<(NpcQuestConfig, QuestProgress)>();
        foreach (var kv in _progressById)
        {
            var prog = kv.Value;
            if (prog.status == QuestStatus.InProgress || prog.status == QuestStatus.ReadyToTurnIn)
            {
                if (_questConfigById.TryGetValue(kv.Key, out var config) && config != null)
                    list.Add((config, prog));
            }
        }
        return list;
    }

    private static FirebaseFirestore GetFirestore()
    {
        var db = FirebaseFirestore.DefaultInstance;
        db.Settings.PersistenceEnabled = false;
        return db;
    }

    public async Task LoadFromFirestoreAsync(string uid, string scopedKey = null)
    {
        if (string.IsNullOrEmpty(uid)) return;
        string finalKey = string.IsNullOrEmpty(scopedKey) ? uid : scopedKey;
        string colName = GetFirestoreQuestCollectionName(_loadedProfileSlot);
        _isLoadingFirestore = true;
        try
        {
            var db = GetFirestore();
            var snapshot = await db.Collection("players").Document(uid).Collection(colName).GetSnapshotAsync();
            foreach (var doc in snapshot.Documents)
            {
                if (!doc.Exists) continue;
                var rec = doc.ConvertTo<FirestoreQuestRecord>();
                if (rec == null || string.IsNullOrEmpty(rec.questId)) continue;

                var loadedStatus = (QuestStatus)Mathf.Clamp(rec.status, 0, 3);
                int loadedKills = Mathf.Max(0, rec.currentKills);

                if (_questConfigById.TryGetValue(rec.questId, out var cfg) && cfg != null &&
                    cfg.isRepeatable && loadedStatus == QuestStatus.Completed)
                {
                    loadedStatus = QuestStatus.NotStarted;
                    loadedKills = 0;
                }

                _progressById[rec.questId] = new QuestProgress
                {
                    questId = rec.questId,
                    status = loadedStatus,
                    currentKills = loadedKills,
                    completedCount = Mathf.Max(0, rec.completedCount)
                };
            }

            _loadedForUuid = finalKey;
            SaveLocalQuestProgress();
            QuestStateChanged?.Invoke();
        }
        catch (Exception ex)
        {
            Debug.LogWarning("[Quest] Firestore load skipped: " + ex.Message);
            _loadedForUuid = finalKey;
        }
        finally
        {
            _isLoadingFirestore = false;
        }
    }

    public async Task SaveQuestToFirestoreAsync(QuestProgress prog)
    {
        if (prog == null || string.IsNullOrEmpty(prog.questId)) return;
        if (GoogleAPI.instance == null || string.IsNullOrEmpty(GoogleAPI.instance.uuid)) return;

        try
        {
            var db = GetFirestore();
            string colName = GetFirestoreQuestCollectionName(_loadedProfileSlot);
            var docRef = db.Collection("players")
                .Document(GoogleAPI.instance.uuid)
                .Collection(colName)
                .Document(prog.questId);

            var record = new FirestoreQuestRecord
            {
                questId = prog.questId,
                status = (int)prog.status,
                currentKills = prog.currentKills,
                completedCount = prog.completedCount,
                updatedAtUnix = DateTimeOffset.UtcNow.ToUnixTimeSeconds()
            };

            await docRef.SetAsync(record, SetOptions.MergeAll);
        }
        catch (Exception ex)
        {
            Debug.LogWarning($"[Quest] Failed to save quest '{prog.questId}' to Firestore: {ex.Message}");
        }
    }
}

// ============================================================================
// 4. ระบบ UI บทสนทนา NPC, ป้าย [E] และแถบติดตามเควสต์ด้านซ้ายจอ
// ============================================================================
public class QuestDialogAndTrackerUI : MonoBehaviour
{
    public static QuestDialogAndTrackerUI Instance { get; private set; }

    public bool IsDialogOpen => _dialogPanel != null && _dialogPanel.activeSelf;

    private Font _font;
    private GameObject _promptRoot;
    private Text _promptText;

    private GameObject _dialogPanel;
    private Text _npcNameText;
    private Text _questTitleText;
    private Text _dialogBodyText;
    private GameObject _rewardBox;
    private Image _rewardIcon;
    private Text _rewardLabelText;
    private Text _errorNoticeText;
    private Button _primaryBtn;
    private Image _primaryBtnBg;
    private Text _primaryBtnText;
    private Button _closeBtn;
    private Text _closeBtnText;
    private Button _abandonBtn;

    private GameObject _trackerRoot;
    private Text _trackerBodyText;
    private bool _hasQuestScrollArt;
    private bool _hasTrackedQuests;

    private QuestNPC _activeNpc;
    private NpcQuestConfig _activeQuest;
    private QuestStatus _dialogStageStatus;
    private string[] _currentLines;
    private int _lineIndex;
    private float _openedAtTime;

    public static QuestDialogAndTrackerUI EnsureExists()
    {
        if (Instance != null) return Instance;
        var existing = FindAnyObjectByType<QuestDialogAndTrackerUI>();
        if (existing != null)
        {
            Instance = existing;
            return existing;
        }
        var go = new GameObject("QuestDialogAndTrackerUI");
        return go.AddComponent<QuestDialogAndTrackerUI>();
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
        BuildAllUI();
    }

    private void OnEnable()
    {
        if (QuestSystemManager.Instance != null)
            QuestSystemManager.Instance.QuestStateChanged += RefreshQuestTracker;
        GameLocalization.LanguageChanged += RefreshQuestTracker;
    }

    private void OnDisable()
    {
        if (QuestSystemManager.Instance != null)
            QuestSystemManager.Instance.QuestStateChanged -= RefreshQuestTracker;
        GameLocalization.LanguageChanged -= RefreshQuestTracker;
        if (IsDialogOpen)
            CloseDialog();
    }

    private void OnDestroy()
    {
        if (IsDialogOpen)
            GameplayInput.PopBlocker("QuestDialog");
        if (Instance == this) Instance = null;
    }

    private void Update()
    {
        UpdateInteractionPrompt();

        // ซ่อนม้วนกระดาษ Quest Tracker ฝั่งซ้ายอัตโนมัติเมื่อ QuestTrackerHudUI (ฝั่งขวา) ทำงานอยู่ เพื่อไม่ให้มีกล่องเควสต์ซ้ำซ้อน 2 ฝั่ง
        if (_trackerRoot != null)
        {
            bool unifiedRightTrackerActive = QuestTrackerHudUI.Instance != null;
            bool inBossFight = BossHudUI.Instance != null && BossHudUI.Instance.IsVisible;
            bool showTracker = !unifiedRightTrackerActive && GameUserSettings.ShowQuestTracker && _hasTrackedQuests && !GameplayInput.IsBlocked && !inBossFight;
            if (_trackerRoot.activeSelf != showTracker)
                _trackerRoot.SetActive(showTracker);
        }

        if (!IsDialogOpen) return;

        var local = PlayerCombat.Local;
        if (local == null || !local.IsSpawned || local.IsDead)
        {
            CloseDialog();
            return;
        }

        if (Time.unscaledTime - _openedAtTime < 0.15f) return;

        var kb = Keyboard.current;
        if (kb != null)
        {
            if (kb.escapeKey.wasPressedThisFrame)
            {
                GameplayInput.MarkEscapeConsumed();
                CloseDialog();
            }
            else if (kb[InteractionManager.NpcTalkKey].wasPressedThisFrame || kb.spaceKey.wasPressedThisFrame)
            {
                OnClickPrimaryAction();
            }
        }
    }

    public void OpenDialog(QuestNPC npc, NpcQuestConfig quest)
    {
        if (npc == null || quest == null) return;

        _activeNpc = npc;
        _activeQuest = quest;
        _openedAtTime = Time.unscaledTime;

        var prog = QuestSystemManager.EnsureExists().GetProgress(quest);
        _dialogStageStatus = prog.status;
        _lineIndex = 0;

        switch (_dialogStageStatus)
        {
            case QuestStatus.NotStarted:
                _currentLines = (quest.offerDialogLines != null && quest.offerDialogLines.Length > 0)
                    ? quest.offerDialogLines
                    : new[] { $"ช่วยข้ากำจัด {quest.GetTargetDisplayName()} จำนวน {quest.requiredKillCount} ตัวที!" };
                break;

            case QuestStatus.InProgress:
                _currentLines = (quest.inProgressDialogLines != null && quest.inProgressDialogLines.Length > 0)
                    ? quest.inProgressDialogLines
                    : new[] { $"ความคืบหน้า: {prog.currentKills}/{quest.requiredKillCount} ตัว รีบไปจัดการให้ครบนะ!" };
                break;

            case QuestStatus.ReadyToTurnIn:
                _currentLines = (quest.readyToTurnInDialogLines != null && quest.readyToTurnInDialogLines.Length > 0)
                    ? quest.readyToTurnInDialogLines
                    : new[] { "ยอดเยี่ยมมาก! นี่คือรางวัลของเจ้า" };
                break;

            default:
                _currentLines = (quest.completedDialogLines != null && quest.completedDialogLines.Length > 0)
                    ? quest.completedDialogLines
                    : new[] { "ขอบคุณที่ช่วยเหลือ!" };
                break;
        }

        if (_errorNoticeText) _errorNoticeText.text = "";

        if (!IsDialogOpen)
        {
            _dialogPanel.SetActive(true);
            GameplayInput.PushBlocker("QuestDialog");
        }

        RefreshDialogView();
    }

    public void CloseDialog()
    {
        if (!IsDialogOpen) return;
        _dialogPanel.SetActive(false);
        _activeNpc = null;
        _activeQuest = null;
        GameplayInput.PopBlocker("QuestDialog");
    }

    private void RefreshDialogView()
    {
        if (_activeNpc == null || _activeQuest == null) return;

        _npcNameText.text = _activeNpc.npcName;
        string qTag = GameLocalization.T("[Quest]", "[ภารกิจ]");
        _questTitleText.text = $"{qTag} {_activeQuest.questTitle}  ({_activeQuest.GetTargetDisplayName()} x{_activeQuest.requiredKillCount})";

        int clampedIdx = Mathf.Clamp(_lineIndex, 0, _currentLines.Length - 1);
        _dialogBodyText.text = _currentLines[clampedIdx];

        bool isLastLine = clampedIdx >= _currentLines.Length - 1;

        bool showReward = _activeQuest.rewardItem != null &&
                          (_dialogStageStatus == QuestStatus.NotStarted || _dialogStageStatus == QuestStatus.ReadyToTurnIn);
        _rewardBox.SetActive(showReward);
        if (showReward)
        {
            _rewardIcon.sprite = HudIcons.GetForItem(_activeQuest.rewardItem);
            string expPart = _activeQuest.rewardExp > 0 ? $"  |  +{_activeQuest.rewardExp} EXP" : "";
            _rewardLabelText.text = GameLocalization.Tf(
                "Reward: {0} x{1}{2}",
                "รางวัล: {0} x{1}{2}",
                _activeQuest.rewardItem.displayName, _activeQuest.rewardItemAmount, expPart);
        }

        // แสดงปุ่มยกเลิกเควสต์เมื่อกำลังทำหรือรอส่ง
        if (_abandonBtn != null)
        {
            bool canAbandon = _dialogStageStatus == QuestStatus.InProgress || _dialogStageStatus == QuestStatus.ReadyToTurnIn;
            _abandonBtn.gameObject.SetActive(canAbandon);
            var abLbl = _abandonBtn.GetComponentInChildren<Text>();
            if (abLbl != null) abLbl.text = GameLocalization.T("Abandon Quest", "ยกเลิกภารกิจ");
        }

        if (!isLastLine)
        {
            _primaryBtn.interactable = true;
            _primaryBtnText.text = GameLocalization.T("Next  [G]", "ถัดไป  [G]");
            _primaryBtnText.color = GrimoireTheme.BrassGoldBright;
            _primaryBtnBg.color = Color.white;
            _closeBtnText.text = GameLocalization.T("Close  [Esc]", "ปิด  [Esc]");
        }
        else
        {
            switch (_dialogStageStatus)
            {
                case QuestStatus.NotStarted:
                    if (QuestSystemManager.EnsureExists().HasActiveQuest(out var activeQuest))
                    {
                        string activeName = activeQuest != null ? activeQuest.questTitle : GameLocalization.T("another quest", "ภารกิจอื่น");
                        _primaryBtn.interactable = false;
                        _primaryBtnText.text = GameLocalization.T("Quest Active", "ติดภารกิจอื่นอยู่");
                        _primaryBtnText.color = GrimoireTheme.ParchmentMid;
                        _primaryBtnBg.color = Color.white;
                        _closeBtnText.text = GameLocalization.T("Close  [Esc]", "ปิด  [Esc]");
                        if (_errorNoticeText)
                            _errorNoticeText.text = GameLocalization.Tf(
                                "Only 1 active quest allowed (Current: {0})",
                                "รับได้ทีละ 1 ภารกิจ (กำลังทำ: {0})", activeName);
                    }
                    else
                    {
                        _primaryBtn.interactable = true;
                        _primaryBtnText.text = GameLocalization.T("Accept Quest  [G]", "รับภารกิจ  [G]");
                        _primaryBtnText.color = GrimoireTheme.BrassGoldBright;
                        _primaryBtnBg.color = Color.white;
                        _closeBtnText.text = GameLocalization.T("Decline  [Esc]", "ปฏิเสธ  [Esc]");
                        if (_errorNoticeText) _errorNoticeText.text = "";
                    }
                    break;

                case QuestStatus.ReadyToTurnIn:
                    _primaryBtn.interactable = true;
                    _primaryBtnText.text = GameLocalization.T("Claim Reward  [G]", "รับรางวัล  [G]");
                    _primaryBtnText.color = GrimoireTheme.BrassGoldBright;
                    _primaryBtnBg.color = Color.white;
                    _closeBtnText.text = GameLocalization.T("Later  [Esc]", "ไว้ทีหลัง  [Esc]");
                    break;

                default:
                    _primaryBtn.interactable = true;
                    _primaryBtnText.text = GameLocalization.T("OK  [G]", "ตกลง  [G]");
                    _primaryBtnText.color = GrimoireTheme.WaxSealText;
                    _primaryBtnBg.color = Color.white;
                    _closeBtnText.text = GameLocalization.T("Close  [Esc]", "ปิด  [Esc]");
                    break;
            }
        }
    }

    private void OnClickPrimaryAction()
    {
        if (_activeQuest == null || _activeNpc == null) return;

        if (_lineIndex < _currentLines.Length - 1)
        {
            _lineIndex++;
            RefreshDialogView();
            return;
        }

        if (_dialogStageStatus == QuestStatus.NotStarted)
        {
            if (QuestSystemManager.EnsureExists().TryAcceptQuest(_activeQuest, out string err))
            {
                _activeNpc.PlayNpcAnimation(_activeQuest.acceptAnimationTrigger);
                CloseDialog();
            }
            else
            {
                if (_errorNoticeText) _errorNoticeText.text = err;
            }
        }
        else if (_dialogStageStatus == QuestStatus.ReadyToTurnIn)
        {
            if (QuestSystemManager.EnsureExists().TryTurnInQuest(_activeQuest, out string err))
            {
                _activeNpc.PlayNpcAnimation(_activeQuest.completeAnimationTrigger);
                CloseDialog();
            }
            else
            {
                if (_errorNoticeText) _errorNoticeText.text = err;
            }
        }
        else
        {
            CloseDialog();
        }
    }

    private void UpdateInteractionPrompt()
    {
        if (_promptRoot == null) return;

        // หากมี InteractionPromptUI กลาง (uGUI Canvas Prefab) ทำงานอยู่แล้ว ให้ซ่อนป้ายซ้ำของเควสต์เพื่อไม่ให้ป้ายซ้อนกัน
        if (IsDialogOpen || GameplayInput.IsBlocked || InteractionPromptUI.Instance != null)
        {
            if (_promptRoot.activeSelf) _promptRoot.SetActive(false);
            return;
        }

        var closestNpc = QuestNPC.GetClosestInteractableNPC();
        bool show = closestNpc != null;
        if (_promptRoot.activeSelf != show)
            _promptRoot.SetActive(show);

        if (show && closestNpc.quest != null)
        {
            var qm = QuestSystemManager.EnsureExists();
            var prog = qm.GetProgress(closestNpc.quest);
            bool hasOtherActive = prog.status == QuestStatus.NotStarted && qm.HasActiveQuest(out _);

            string actionHint = prog.status switch
            {
                QuestStatus.NotStarted => hasOtherActive
                    ? $"คุยกับ {closestNpc.npcName} (ติดเควสต์อื่นอยู่)"
                    : $"รับเควสต์จาก {closestNpc.npcName}",
                QuestStatus.InProgress => $"คุยกับ {closestNpc.npcName}",
                QuestStatus.ReadyToTurnIn => $"ส่งเควสต์กับ {closestNpc.npcName} (สำเร็จแล้ว!)",
                _ => $"คุยกับ {closestNpc.npcName}"
            };
            _promptText.text = $"[G]  {actionHint}";
        }
    }

    private void RefreshQuestTracker()
    {
        if (_trackerRoot == null || QuestSystemManager.Instance == null) return;

        // รวมศูนย์การแสดงผล Quest Tracker ไว้ที่ QuestTrackerHudUI (ฝั่งขวา มี Progress Bar + บอกระยะเมตร)
        // เพื่อไม่ให้หน้าจอมีกล่องเควสต์ซ้ำ 2 ฝั่ง และไม่ทับปุ่ม [V] PvP / Party HUD ฝั่งซ้าย!
        if (QuestTrackerHudUI.Instance != null)
        {
            _hasTrackedQuests = false;
            if (_trackerRoot.activeSelf) _trackerRoot.SetActive(false);
            return;
        }

        var activeList = QuestSystemManager.Instance.GetActiveTrackedQuests();
        _hasTrackedQuests = activeList.Count > 0;
        if (!_hasTrackedQuests)
        {
            _trackerRoot.SetActive(false);
            return;
        }

        bool inBossFight = BossHudUI.Instance != null && BossHudUI.Instance.IsVisible;
        _trackerRoot.SetActive(GameUserSettings.ShowQuestTracker && !GameplayInput.IsBlocked && !inBossFight);
        // ปรับสีข้อความ RichText ให้ตัดกับพื้นกระดาษม้วนสว่าง (หมึกแดงเข้ม/เขียวมรกตเข้ม) หรือพื้นดำ (ทอง/เขียวมินต์)
        string titleHex = _hasQuestScrollArt ? "#7A1816" : "#FFD166";
        string doneHex = _hasQuestScrollArt ? "#0F6A44" : "#38E59E";
        string npcHex = _hasQuestScrollArt ? "#5C3D18" : "#A6B5C8";
        var sb = new StringBuilder();
        for (int i = 0; i < activeList.Count; i++)
        {
            var (config, prog) = activeList[i];
            if (i > 0) sb.AppendLine();

            string npcName = QuestSystemManager.FindNpcNameForQuest(config.questId);
            sb.AppendLine($"<color={titleHex}>◆ {config.questTitle}</color>");
            if (prog.status == QuestStatus.ReadyToTurnIn)
            {
                string turnInTarget = string.IsNullOrEmpty(npcName) ? "NPC" : npcName;
                sb.AppendLine($"  <color={doneHex}>{GameLocalization.Tf("✔ Ready ({0}/{1}) Turn in: {2}", "✔ ครบแล้ว ({0}/{1}) ส่งที่: {2}", prog.currentKills, config.requiredKillCount, turnInTarget)}</color>");
            }
            else
            {
                sb.AppendLine($"  {GameLocalization.Tf("• Defeat {0}: {1} / {2}", "• กำจัด {0}: {1} / {2}", config.GetTargetDisplayName(), prog.currentKills, config.requiredKillCount)}");
                if (!string.IsNullOrEmpty(npcName))
                    sb.AppendLine($"  <color={npcHex}>{GameLocalization.Tf("Quest NPC: {0}", "ผู้ให้เควสต์: {0}", npcName)}</color>");
            }
        }

        _trackerBodyText.text = sb.ToString().TrimEnd();
    }

    private void BuildAllUI()
    {
        var canvasGo = new GameObject("QuestUICanvas");
        canvasGo.transform.SetParent(transform, false);
        var canvas = canvasGo.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = UISortOrder.NpcModal;

        var scaler = canvasGo.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;
        canvasGo.AddComponent<GraphicRaycaster>();

        BuildPromptUI(canvasGo.transform);
        BuildDialogUI(canvasGo.transform);
        BuildTrackerUI(canvasGo.transform);
    }

    private void BuildPromptUI(Transform parent)
    {
        var border = MakeImage(parent, "NpcPromptBorder", UITheme.BrushedGold);
        UITheme.ApplySlicedStyle(border, UITheme.BrushedGold);
        UITheme.AddShadow(border.gameObject, 2f);
        _promptRoot = border.gameObject;

        var rt = border.rectTransform;
        rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0f);
        rt.anchoredPosition = new Vector2(0f, 125f);
        rt.sizeDelta = new Vector2(400f, 44f);

        var inner = MakeImage(rt, "NpcPromptInner", UITheme.ObsidianDeep);
        UITheme.ApplySlicedStyle(inner, UITheme.ObsidianDeep);
        Stretch(inner.rectTransform, 2f);

        _promptText = MakeText(inner.transform, "PromptText", "[G] Talk", 18, FontStyle.Bold, TextAnchor.MiddleCenter, UITheme.TextPrimary);
        Stretch(_promptText.rectTransform, 4f);

        _promptRoot.SetActive(false);
    }

    private void BuildDialogUI(Transform parent)
    {
        // กล่องบทสนทนาพาร์ชเมนต์พร้อมแถบชื่อไม้ขอบทอง (ใช้ Simple สัดส่วนแท้ 3.4:1 เพื่อไม่ให้ป้ายชื่อไม้กลางบนยืดเบี้ยว!)
        Sprite dialogSp = GrimoireTheme.GetDialogBoxSprite();
        var dialogImg = MakeImage(parent, "NpcDialogParchment", Color.white);
        if (dialogSp != null)
        {
            dialogImg.sprite = dialogSp;
            dialogImg.type = Image.Type.Simple;
        }
        else
        {
            UITheme.ApplySlicedStyle(dialogImg, UITheme.ObsidianDeep);
        }
        UITheme.AddShadow(dialogImg.gameObject, 4f);
        _dialogPanel = dialogImg.gameObject;

        var rt = dialogImg.rectTransform;
        rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0f);
        rt.anchoredPosition = new Vector2(0f, 38f);
        rt.sizeDelta = new Vector2(900f, 272f);

        // ชื่อ NPC วางตรงกลางแถบไม้ด้านบนของกล่อง Dialogue (439x133 -> แถบไม้อยู่ y=4..60)
        _npcNameText = MakeText(rt, "NpcName", "NPC Name", 20, FontStyle.Bold, TextAnchor.MiddleCenter, GrimoireTheme.BrassGoldBright);
        var nameRt = _npcNameText.rectTransform;
        nameRt.anchorMin = nameRt.anchorMax = nameRt.pivot = new Vector2(0.5f, 1f);
        nameRt.anchoredPosition = new Vector2(0f, -14f);
        nameRt.sizeDelta = new Vector2(300f, 36f);

        // ตราประทับครั่งสีแดงประดับมุมขวาบนบนแผ่นพาร์ชเมนต์
        Sprite wax = GrimoireTheme.GetWaxSealSprite();
        if (wax != null)
        {
            var waxImg = MakeImage(rt, "QuestWaxSeal", Color.white);
            waxImg.sprite = wax;
            waxImg.preserveAspect = true;
            waxImg.raycastTarget = false;
            PlaceTopRight(waxImg.rectTransform, 36f, 52f, 44f, 44f);
        }

        _questTitleText = MakeText(rt, "QuestTitle", "[Quest]", 15, FontStyle.Bold, TextAnchor.MiddleLeft, GrimoireTheme.InkCrimson);
        RemoveShadowForInk(_questTitleText.gameObject);
        PlaceTopLeft(_questTitleText.rectTransform, 48f, 64f, 750f, 24f);

        _dialogBodyText = MakeText(rt, "DialogBody", "...", 18, FontStyle.Bold, TextAnchor.UpperLeft, GrimoireTheme.InkPrimary);
        RemoveShadowForInk(_dialogBodyText.gameObject);
        PlaceTopLeft(_dialogBodyText.rectTransform, 48f, 92f, 796f, 82f);

        var rewBg = MakeImage(rt, "RewardBox", Color.white);
        GrimoireTheme.ApplySliced(rewBg, GrimoireTheme.GetParchmentInsetSprite(), Color.white);
        rewBg.raycastTarget = false;
        _rewardBox = rewBg.gameObject;
        PlaceBottomLeft(rewBg.rectTransform, 42f, 68f, 480f, 44f);

        _rewardIcon = MakeImage(rewBg.transform, "RewardIcon", Color.white);
        _rewardIcon.preserveAspect = true;
        _rewardIcon.raycastTarget = false;
        PlaceTopLeft(_rewardIcon.rectTransform, 8f, 5f, 34f, 34f);

        _rewardLabelText = MakeText(rewBg.transform, "RewardLabel", "รางวัล:", 15, FontStyle.Bold, TextAnchor.MiddleLeft, GrimoireTheme.InkPrimary);
        RemoveShadowForInk(_rewardLabelText.gameObject);
        PlaceTopLeft(_rewardLabelText.rectTransform, 50f, 4f, 420f, 36f);

        _errorNoticeText = MakeText(rt, "ErrorNotice", "", 14, FontStyle.Bold, TextAnchor.MiddleLeft, GrimoireTheme.InkCrimson);
        RemoveShadowForInk(_errorNoticeText.gameObject);
        PlaceBottomLeft(_errorNoticeText.rectTransform, 42f, 22f, 480f, 34f);

        var abandonGo = new GameObject("AbandonButton", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Button));
        abandonGo.transform.SetParent(rt, false);
        var abandonImg = abandonGo.GetComponent<Image>();
        PlaceBottomRight((RectTransform)abandonGo.transform, 374f, 22f, 152f, 44f);
        _abandonBtn = abandonGo.GetComponent<Button>();
        GrimoireTheme.ApplySpriteSwapWoodButton(_abandonBtn, abandonImg);
        _abandonBtn.onClick.AddListener(() =>
        {
            if (_activeQuest != null && QuestSystemManager.EnsureExists().TryAbandonQuest(_activeQuest, out _))
                CloseDialog();
        });
        var abandonTxt = MakeText(abandonGo.transform, "Label", "ยกเลิกเควสต์", 15, FontStyle.Bold, TextAnchor.MiddleCenter, new Color(1.0f, 0.72f, 0.66f, 1f));
        Stretch(abandonTxt.rectTransform, 2f);
        abandonGo.SetActive(false);

        var closeGo = new GameObject("CloseButton", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Button));
        closeGo.transform.SetParent(rt, false);
        var closeImg = closeGo.GetComponent<Image>();
        PlaceBottomRight((RectTransform)closeGo.transform, 212f, 22f, 152f, 44f);
        _closeBtn = closeGo.GetComponent<Button>();
        GrimoireTheme.ApplySpriteSwapWoodButton(_closeBtn, closeImg);
        _closeBtn.onClick.AddListener(CloseDialog);
        _closeBtnText = MakeText(closeGo.transform, "Label", "ปิด [Esc]", 16, FontStyle.Bold, TextAnchor.MiddleCenter, GrimoireTheme.WaxSealText);
        Stretch(_closeBtnText.rectTransform, 2f);

        var primGo = new GameObject("PrimaryButton", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Button));
        primGo.transform.SetParent(rt, false);
        _primaryBtnBg = primGo.GetComponent<Image>();
        PlaceBottomRight((RectTransform)primGo.transform, 42f, 22f, 160f, 44f);
        _primaryBtn = primGo.GetComponent<Button>();
        GrimoireTheme.ApplySpriteSwapWoodButton(_primaryBtn, _primaryBtnBg);
        _primaryBtn.onClick.AddListener(OnClickPrimaryAction);
        _primaryBtnText = MakeText(primGo.transform, "Label", "รับเควสต์ [G]", 16, FontStyle.Bold, TextAnchor.MiddleCenter, GrimoireTheme.BrassGoldBright);
        Stretch(_primaryBtnText.rectTransform, 2f);

        _dialogPanel.SetActive(false);
    }

    private static void RemoveShadowForInk(GameObject go)
    {
        var sh = go.GetComponent<Shadow>();
        if (sh != null) sh.enabled = false;
    }

    private void BuildTrackerUI(Transform parent)
    {
        // ม้วนกระดาษ Quest Scroll แขวนมุมซ้ายบนใต้ Minimap (ชุดที่ 5)
        Sprite scrollSp = GrimoireTheme.GetQuestScrollSprite();
        _hasQuestScrollArt = scrollSp != null;
        var border = MakeImage(parent, "QuestTrackerBorder", _hasQuestScrollArt ? Color.white : UITheme.BrushedGoldDark);
        if (scrollSp != null)
            GrimoireTheme.ApplySliced(border, scrollSp, Color.white);
        else
            UITheme.ApplySlicedStyle(border, UITheme.BrushedGoldDark);
        border.raycastTarget = false;
        UITheme.AddShadow(border.gameObject, 3f);
        _trackerRoot = border.gameObject;

        // จัดตำแหน่งให้พ้นปุ่ม [V] PvP (y = -250..-282) โดยเว้นช่องว่าง 14px ลงมาที่ y = -296 ไม่ซ้อนทับกันเด็ดขาด
        var rt = border.rectTransform;
        rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0f, 1f);
        rt.anchoredPosition = new Vector2(_hasQuestScrollArt ? 6f : 18f, -296f);
        rt.sizeDelta = new Vector2(_hasQuestScrollArt ? 228f : 204f, _hasQuestScrollArt ? 148f : 96f);

        if (_hasQuestScrollArt)
        {
            _trackerBodyText = MakeText(rt, "TrackerText", "", 12, FontStyle.Bold, TextAnchor.UpperLeft, GrimoireTheme.InkPrimary);
            RemoveShadowForInk(_trackerBodyText.gameObject);
            _trackerBodyText.horizontalOverflow = HorizontalWrapMode.Wrap;
            _trackerBodyText.verticalOverflow = VerticalWrapMode.Truncate;
            _trackerBodyText.lineSpacing = 1.12f;
            _trackerBodyText.rectTransform.anchorMin = Vector2.zero;
            _trackerBodyText.rectTransform.anchorMax = Vector2.one;
            // เว้นพ้นแกนไม้บน/ล่าง (34px) และขอบกระดาษซ้าย/ขวา (28px) ให้ข้อความอยู่บนพื้นกระดาษสว่าง 100%
            _trackerBodyText.rectTransform.offsetMin = new Vector2(28f, 38f);
            _trackerBodyText.rectTransform.offsetMax = new Vector2(-28f, -38f);
        }
        else
        {
            var inner = MakeImage(rt, "QuestTrackerInner", new Color(0.05f, 0.06f, 0.09f, 0.88f));
            UITheme.ApplySlicedStyle(inner, new Color(0.05f, 0.06f, 0.09f, 0.88f));
            Stretch(inner.rectTransform, 2f);

            _trackerBodyText = MakeText(inner.transform, "TrackerText", "", 15, FontStyle.Bold, TextAnchor.UpperLeft, UITheme.TextPrimary);
            Stretch(_trackerBodyText.rectTransform, 10f);
        }

        _trackerRoot.SetActive(false);
    }

    private Image MakeImage(Transform parent, string name, Color color)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        go.transform.SetParent(parent, false);
        var img = go.GetComponent<Image>();
        img.color = color;
        return img;
    }

    private Text MakeText(Transform parent, string name, string content, int size, FontStyle style, TextAnchor align, Color color)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
        go.transform.SetParent(parent, false);
        var txt = go.GetComponent<Text>();
        txt.font = _font;
        txt.text = content;
        txt.fontSize = size;
        txt.fontStyle = style;
        txt.alignment = align;
        txt.color = color;
        txt.raycastTarget = false;
        UITheme.AddShadow(go, 1.2f);
        return txt;
    }

    private static void Stretch(RectTransform rt, float pad)
    {
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = new Vector2(pad, pad);
        rt.offsetMax = new Vector2(-pad, -pad);
    }

    private static void PlaceTopLeft(RectTransform rt, float x, float y, float w, float h)
    {
        rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0f, 1f);
        rt.anchoredPosition = new Vector2(x, -y);
        rt.sizeDelta = new Vector2(w, h);
    }

    private static void PlaceTopRight(RectTransform rt, float x, float y, float w, float h)
    {
        rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(1f, 1f);
        rt.anchoredPosition = new Vector2(-x, -y);
        rt.sizeDelta = new Vector2(w, h);
    }

    private static void PlaceBottomLeft(RectTransform rt, float x, float y, float w, float h)
    {
        rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0f, 0f);
        rt.anchoredPosition = new Vector2(x, y);
        rt.sizeDelta = new Vector2(w, h);
    }

    private static void PlaceBottomRight(RectTransform rt, float x, float y, float w, float h)
    {
        rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(1f, 0f);
        rt.anchoredPosition = new Vector2(-x, y);
        rt.sizeDelta = new Vector2(w, h);
    }
}