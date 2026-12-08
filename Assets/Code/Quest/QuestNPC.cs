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
    [Tooltip("เลเวลขั้นต่ำที่บังคับก่อนกดรับเควสต์นี้ได้ (0 = ไม่บังคับเลเวล)")]
    [Min(0)]
    public int minAcceptLevel = 0;
    [Tooltip("ระดับความยากบอสขั้นต่ำที่ต้องกำจัด (0 = ทุกระดับ, 1 = Heroic+, 2 = Mythic+ เท่านั้น)")]
    [Range(0, 2)]
    public int minBossDifficultyTier = 0;
    public string targetZoneHint = "";
    [Tooltip("ติ๊กถูกหากต้องการให้รับเควสต์นี้ทำซ้ำได้เรื่อยๆ หลังส่งเควสต์แล้ว")]
    public bool isRepeatable = false;
    [Tooltip("ติ๊กถูกสำหรับเควสล่าค่าหัวรายวัน (จำกัด 1 ครั้ง/วัน ตรวจเวลาผ่าน Firestore Server Timestamp กันโกงเปลี่ยนนาฬิกา)")]
    public bool isDailyBounty = false;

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

    [HideInInspector] public string[] offerDialogLinesEn;
    [HideInInspector] public string[] inProgressDialogLinesEn;
    [HideInInspector] public string[] readyToTurnInDialogLinesEn;
    [HideInInspector] public string[] completedDialogLinesEn;

    private static bool ContainsThaiCharacters(string[] lines)
    {
        if (lines == null) return false;
        for (int i = 0; i < lines.Length; i++)
        {
            string s = lines[i];
            if (string.IsNullOrEmpty(s)) continue;
            for (int c = 0; c < s.Length; c++)
            {
                if (s[c] >= '\u0E00' && s[c] <= '\u0E7F')
                    return true;
            }
        }
        return false;
    }

    /// <summary>
    /// คืนข้อความบทสนทนาของเควสต์ตรงตามภาษาที่เลือก (ป้องกันภาษาไทยหลุดเมื่อตั้งเป็นภาษาอังกฤษ 100%)
    /// </summary>
    public string[] GetLocalizedDialogLines(QuestStatus status)
    {
        if (GameLocalization.IsThai)
        {
            return status switch
            {
                QuestStatus.ReadyToTurnIn => readyToTurnInDialogLines,
                QuestStatus.InProgress => inProgressDialogLines,
                QuestStatus.Completed => completedDialogLines,
                _ => offerDialogLines
            };
        }

        string[] enLines = status switch
        {
            QuestStatus.ReadyToTurnIn => readyToTurnInDialogLinesEn,
            QuestStatus.InProgress => inProgressDialogLinesEn,
            QuestStatus.Completed => completedDialogLinesEn,
            _ => offerDialogLinesEn
        };
        if (enLines != null && enLines.Length > 0)
            return enLines;

        string[] raw = status switch
        {
            QuestStatus.ReadyToTurnIn => readyToTurnInDialogLines,
            QuestStatus.InProgress => inProgressDialogLines,
            QuestStatus.Completed => completedDialogLines,
            _ => offerDialogLines
        };
        if (raw != null && raw.Length > 0 && !ContainsThaiCharacters(raw))
            return raw;

        // Auto-generate clean English dialog if scene-placed quest only authored Thai text
        string targetName = GetTargetDisplayName();
        string zonePart = !string.IsNullOrWhiteSpace(targetZoneHint) ? $" in {targetZoneHint}" : string.Empty;
        return status switch
        {
            QuestStatus.ReadyToTurnIn => new[] { "Excellent work, adventurer! Claim your quest reward below." },
            QuestStatus.InProgress => new[] { $"You still need to defeat {requiredKillCount} {targetName}{zonePart}. Come back when finished!" },
            QuestStatus.Completed => new[] { "Thank you for protecting the realm, brave adventurer!" },
            _ => new[] { $"Defeat {requiredKillCount} {targetName}{zonePart}, then return here to claim your reward." }
        };
    }

    public static bool MatchesBossDifficultyRequirement(int requiredTier, bool isBoss, int actualBossTier)
    {
        if (requiredTier <= 0) return true;
        return isBoss && actualBossTier >= requiredTier;
    }

    public static bool MeetsAcceptLevelRequirement(int requiredMinLevel, int playerLevel)
    {
        if (requiredMinLevel <= 0) return true;
        return playerLevel >= requiredMinLevel;
    }

    public bool MatchesEnemy(EnemyNPC enemy)
    {
        if (enemy == null) return false;

        if (minBossDifficultyTier > 0)
        {
            bool spawned = enemy.IsSpawned && enemy.Object != null && enemy.Object.IsValid;
            bool isBoss = spawned && enemy.IsBoss;
            int tier = (spawned && enemy is MonsterEnemyNPC mn)
                ? Mathf.Max(mn.BossDifficultyTierNet, mn.IsHeroicNet ? 1 : 0)
                : 0;
            if (!MatchesBossDifficultyRequirement(minBossDifficultyTier, isBoss, tier))
                return false;
        }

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
        var allQuests = GetAllQuests();
        if (allQuests.Count == 0) return GameLocalization.Tf("Talk to {0}", "คุยกับ {0}", npcName);

        var qm = QuestSystemManager.EnsureExists();
        CountQuestStates(out int readyCount, out int availableCount, out int inProgressCount);

        if (readyCount > 0)
            return readyCount > 1
                ? GameLocalization.Tf("Turn In Quests ({0})  •  {1}", "ส่งภารกิจ ({0})  •  {1}", readyCount, npcName)
                : GameLocalization.Tf("Turn In Quest  •  {0} (Ready!)", "ส่งภารกิจ  •  {0} (พร้อมส่ง!)", npcName);

        if (availableCount > 0)
        {
            if (!qm.CanAcceptMoreQuests)
                return GameLocalization.Tf("Quest Board  •  {0} (Log Full {1}/{2})", "กระดานภารกิจ  •  {0} (เควสเต็ม {1}/{2})", npcName, qm.GetActiveQuestCount(), QuestSystemManager.MaxActiveQuests);

            return allQuests.Count > 1
                ? GameLocalization.Tf("Quest Board ({0} Available)  •  {1}", "กระดานภารกิจ (รับได้ {0})  •  {1}", availableCount, npcName)
                : GameLocalization.Tf("Accept Quest  •  {0}", "รับภารกิจ  •  {0}", npcName);
        }

        if (inProgressCount > 0)
            return GameLocalization.Tf("Quest Board  •  {0} ({1} Active)", "กระดานภารกิจ  •  {0} (กำลังทำ {1})", npcName, inProgressCount);

        return GameLocalization.Tf("Talk to {0}", "คุยกับ {0}", npcName);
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
        // หากผู้ใช้ลากย้ายโมเดลตัวละครลูก (Animator/Model) ใน Scene View ให้ดึง root ของ QuestNPC + ป้ายชื่อ + ระยะคุยตามไปด้วยอัตโนมัติ!
        if (npcAnimator != null && npcAnimator.transform != transform)
        {
            Vector3 offset = npcAnimator.transform.position - transform.position;
            if (new Vector2(offset.x, offset.z).sqrMagnitude > 0.25f)
            {
                Vector3 targetWorld = npcAnimator.transform.position;
                Quaternion targetRot = npcAnimator.transform.rotation;
                transform.position = targetWorld;
                npcAnimator.transform.position = targetWorld;
                npcAnimator.transform.rotation = targetRot;
            }
        }
        EnsureRuntimeSideAndDailyQuestsAttached();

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

    /// <summary>
    /// แนบ Side Quests (5 เควส) และ Daily Bounties (3 เควสรายวัน) เข้ากับ Village Elder และ Frontier Warden อัตโนมัติตอนเริ่มฉาก
    /// (ไม่ต้องแก้ไขไฟล์ Dev_Kulpat.unity เพื่อป้องกัน Merge Conflict กับทีม!)
    /// </summary>
    private void EnsureRuntimeSideAndDailyQuestsAttached()
    {
        if (questChain == null) questChain = new List<NpcQuestConfig>();
        if (quest != null && questChain.Count == 0) questChain.Add(quest);

        string n = (npcName ?? gameObject.name ?? "").ToLowerInvariant();
        bool isElder = n.Contains("elder") || n.Contains("village");
        bool isWarden = n.Contains("warden") || n.Contains("frontier");
        if (!isElder && !isWarden) return;

        void AddIfMissing(NpcQuestConfig cfg)
        {
            for (int i = 0; i < questChain.Count; i++)
                if (questChain[i] != null && questChain[i].questId == cfg.questId) return;
            questChain.Add(cfg);
        }

        if (isElder)
        {
            AddIfMissing(new NpcQuestConfig
            {
                questId = "sq_01_slime_alchemy",
                questTitle = "[Side] Slime Alchemy Harvest (Lv.3+)",
                prerequisiteQuestId = "mq_01_slime",
                recommendedLevel = 3,
                targetZoneHint = "Slime Meadow",
                targetMonsterNameContains = "Slime",
                requiredKillCount = 6,
                rewardItem = ItemRegistry.Get("health_potion"),
                rewardItemAmount = 4,
                rewardExp = 320,
                rewardGold = 180,
                offerDialogLines = new[] { "นักปรุงยาในเมืองกำลังขาดเจลสไลม์อย่างหนัก ช่วยไปจัดการ Slime เพิ่มอีก 6 ตัวให้ข้าหน่อยได้ไหม?" },
                readyToTurnInDialogLines = new[] { "ยอดเยี่ยม! เอายาเลือดและทองนี่ไปใช้ระหว่างเดินทางได้เลย" },
                offerDialogLinesEn = new[] { "The town alchemist is running low on slime gel. Could you defeat 6 more Slimes for us?" },
                readyToTurnInDialogLinesEn = new[] { "Splendid work! Take these Healing Potions and Gold for your travels." }
            });
            AddIfMissing(new NpcQuestConfig
            {
                questId = "sq_02_goblin_raiders",
                questTitle = "[Side] Goblin Caravan Ambush (Lv.6+)",
                prerequisiteQuestId = "mq_02_goblin",
                recommendedLevel = 6,
                targetZoneHint = "Goblin Road",
                targetMonsterNameContains = "Goblin",
                requiredKillCount = 8,
                rewardItem = ItemRegistry.Get("stamina_elixir"),
                rewardItemAmount = 4,
                rewardExp = 620,
                rewardGold = 320,
                offerDialogLines = new[] { "พวก Goblin เริ่มดักปล้นกองคาราวานรอบเมืองแล้ว ช่วยไปกวาดล้างพวกมัน 8 ตัวที!" },
                readyToTurnInDialogLines = new[] { "เส้นทางค้าขายปลอดภัยขึ้นเยอะ นี่คือรางวัลของเจ้า!" },
                offerDialogLinesEn = new[] { "Goblin raiders have started ambushing supply caravans outside town. Please clear out 8 Goblins!" },
                readyToTurnInDialogLinesEn = new[] { "The trade road is much safer now. Here is your reward!" }
            });
            AddIfMissing(new NpcQuestConfig
            {
                questId = "sq_03_turtle_shells",
                questTitle = "[Side] River Shell Defense (Lv.9+)",
                prerequisiteQuestId = "mq_03_turtle",
                recommendedLevel = 9,
                targetZoneHint = "River / Colosseum",
                targetMonsterNameContains = "Turtle",
                requiredKillCount = 8,
                rewardItem = ItemRegistry.Get("purify_elixir"),
                rewardItemAmount = 3,
                rewardExp = 980,
                rewardGold = 480,
                offerDialogLines = new[] { "เต่าเกราะริมน้ำเริ่มบุกขึ้นฝั่ง ช่วยจัดการพวกมัน 8 ตัว ข้าจะมอบ Purify Elixir ไว้ใช้รับมือคำสาปบอสให้!" },
                readyToTurnInDialogLines = new[] { "พก Purify Elixir นี้ไว้บนช่องด่วนเวลาไปสู้บอสโลก มันจะช่วยชีวิตเจ้าได้!" },
                offerDialogLinesEn = new[] { "Armored river turtles are encroaching on the shore. Defeat 8 Turtles and I will reward you with Purify Elixirs for boss curses!" },
                readyToTurnInDialogLinesEn = new[] { "Keep these Purify Elixirs on your hotbar during World Boss fights — they can save your life!" }
            });
            AddIfMissing(new NpcQuestConfig
            {
                questId = "sq_03a_turtle_fortress",
                questTitle = "[Side] River Watch Outpost (Lv.10+)",
                prerequisiteQuestId = "sq_03_turtle_shells",
                recommendedLevel = 10,
                targetZoneHint = "River / Colosseum Road",
                targetMonsterNameContains = "Turtle,Goblin",
                requiredKillCount = 10,
                rewardItem = ItemRegistry.Get("purify_elixir"),
                rewardItemAmount = 4,
                rewardExp = 1250,
                rewardGold = 540,
                offerDialogLines = new[] { "เหล่า Turtle และ Goblin กำลังบุกรวมตัวหน้าป้อมริมแม่น้ำ ก่อนข้ามไปแดนชายแดน ช่วยกวาดล้างพวกมัน 10 ตัวที!" },
                readyToTurnInDialogLines = new[] { "เส้นทางสู่แนวหน้าเปิดกว้างแล้ว พร้อมไปพบ Frontier Warden ได้เลย!" },
                offerDialogLinesEn = new[] { "Turtles and Goblins are gathering outside the river outpost. Clear 10 of them to secure the road to the frontier!" },
                readyToTurnInDialogLinesEn = new[] { "The road to the frontier is open. You are ready to report to the Frontier Warden!" }
            });
            AddIfMissing(new NpcQuestConfig
            {
                questId = "daily_01_field_patrol",
                questTitle = "[DAILY] Frontier Field Patrol (Lv.5+)",
                prerequisiteQuestId = "mq_01_slime",
                recommendedLevel = 5,
                targetZoneHint = "Any Field Zone",
                isRepeatable = true,
                isDailyBounty = true,
                targetMonsterNameContains = "",
                requiredKillCount = 10,
                rewardItem = ItemRegistry.Get("forge_catalyst"),
                rewardItemAmount = 1,
                rewardExp = 1200,
                rewardGold = 450,
                offerDialogLines = new[] { "[ภารกิจรายวัน] ออกลาดตระเวนกำจัดมอนสเตอร์ใดก็ได้ 10 ตัว เพื่อรับหิน Forge Catalyst (+10% ตีบวก) และ EXP จำนวนมาก!" },
                readyToTurnInDialogLines = new[] { "ภารกิจรายวันสำเร็จ! กลับมาพบข้าได้ใหม่ในวันพรุ่งนี้ (รีเซ็ต 00:00 UTC)" },
                offerDialogLinesEn = new[] { "[Daily Bounty] Patrol the fields and defeat any 10 monsters to earn a Forge Catalyst (+10% Enhance Rate) and bonus EXP!" },
                readyToTurnInDialogLinesEn = new[] { "Daily Bounty complete! Come back tomorrow for a fresh patrol (resets at 00:00 UTC)." }
            });
        }

        if (isWarden)
        {
            AddIfMissing(new NpcQuestConfig
            {
                questId = "sq_03b_orc_patrol",
                questTitle = "[Side] Ember Road Skirmish (Lv.12+)",
                prerequisiteQuestId = "mq_03_turtle",
                recommendedLevel = 12,
                targetZoneHint = "Ember Road Orcs",
                targetMonsterNameContains = "Orc",
                requiredKillCount = 8,
                rewardItem = ItemRegistry.Get("health_potion"),
                rewardItemAmount = 5,
                rewardExp = 1450,
                rewardGold = 620,
                offerDialogLines = new[] { "กองลาดตระเวน Orc เริ่มบุกใกล้ป้อมชายแดน ช่วยออกไปกวาดล้างพวกมัน 8 ตัวเพื่อเปิดทางสู่ซากปรักหักพัง!" },
                readyToTurnInDialogLines = new[] { "ฝีมือเฉียบขาดมาก! รับเสบียงและทองรางวัลไปเตรียมตัวต่อได้เลย" },
                offerDialogLinesEn = new[] { "Orc patrols are closing in on the frontier post. Defeat 8 Orcs to clear the path to the ancient ruins!" },
                readyToTurnInDialogLinesEn = new[] { "Sharp work! Take these supplies and Gold to prepare for what lies ahead." }
            });
            AddIfMissing(new NpcQuestConfig
            {
                questId = "sq_03c_ruins_giants",
                questTitle = "[Side] Ruins Colossus Hunt (Lv.15+)",
                prerequisiteQuestId = "mq_04_orc",
                recommendedLevel = 15,
                targetZoneHint = "Ancient Ruins",
                targetMonsterNameContains = "Troll,Golem",
                requiredKillCount = 6,
                rewardItem = ItemRegistry.Get("forge_catalyst"),
                rewardItemAmount = 2,
                rewardExp = 1950,
                rewardGold = 820,
                offerDialogLines = new[] { "โทรลล์และโกเลมยักษ์ในซากโบราณกำลังคลุ้มคลั่ง ช่วยจัดการพวกมัน 6 ตัวก่อนที่ขุนศึก Ogre จะตื่น!" },
                readyToTurnInDialogLines = new[] { "เยี่ยมมาก! เอาหิน Forge Catalyst นี้ไปตีบวกอาวุธรับมือขุนศึก Ogre ได้เลย" },
                offerDialogLinesEn = new[] { "Trolls and giant Golems in the ancient ruins are rampaging. Defeat 6 of them before the Ogre Warlord awakens!" },
                readyToTurnInDialogLinesEn = new[] { "Well done! Use these Forge Catalysts to upgrade your gear for the Ogre Warlord." }
            });
            AddIfMissing(new NpcQuestConfig
            {
                questId = "sq_04_orc_vanguard",
                questTitle = "[Side] Orc Vanguard Purge (Lv.18+)",
                prerequisiteQuestId = "mq_05_giants",
                recommendedLevel = 18,
                targetZoneHint = "Ember Road Orcs",
                targetMonsterNameContains = "Orc",
                requiredKillCount = 10,
                rewardItem = ItemRegistry.Get("forge_catalyst"),
                rewardItemAmount = 2,
                rewardExp = 2600,
                rewardGold = 900,
                offerDialogLines = new[] { "กองทัพแนวหน้าของ Orc กำลังรวมพลที่แนวชายแดน จัดการพวกมัน 10 ตัวเพื่อรับ Forge Catalyst และ EXP!" },
                readyToTurnInDialogLines = new[] { "ฝีมือไม่ธรรมดาเลย เอา Forge Catalyst ไปช่วยตีบวกอุปกรณ์ได้เลย!" },
                offerDialogLinesEn = new[] { "The Orc vanguard is massing along the frontier. Defeat 10 Orcs to earn Forge Catalysts and EXP!" },
                readyToTurnInDialogLinesEn = new[] { "Impressive combat skill! Put these Forge Catalysts to good use at the Blacksmith." }
            });
            AddIfMissing(new NpcQuestConfig
            {
                questId = "sq_04b_iron_golem_breach",
                questTitle = "[Side] Watch Golem Sweep (Lv.20+)",
                prerequisiteQuestId = "sq_04_orc_vanguard",
                recommendedLevel = 20,
                targetZoneHint = "Highland Watch / Golem Ruins",
                targetMonsterNameContains = "Golem",
                requiredKillCount = 8,
                rewardItem = ItemRegistry.Get("forge_catalyst"),
                rewardItemAmount = 2,
                rewardExp = 3100,
                rewardGold = 1120,
                offerDialogLines = new[] { "โกเลมเฝ้าซากศิลาเริ่มเคลื่อนพลใกล้ถนนสายใต้ ช่วยออกไปทำลายพวกมัน 8 ตัวเพื่อเปิดทางสู่ปราสาทเหมันต์!" },
                readyToTurnInDialogLines = new[] { "แกร่งมาก! เอาหิน Forge Catalyst เหล่านี้ไปเสริมพลังอาวุธขั้นสูงได้เลย" },
                offerDialogLinesEn = new[] { "Stone Golems guarding the ruins have marched toward the south road. Destroy 8 Golems to open the way to Frost Sanctum!" },
                readyToTurnInDialogLinesEn = new[] { "Formidable strength! Use these Forge Catalysts to empower your high-tier weapons." }
            });
            AddIfMissing(new NpcQuestConfig
            {
                questId = "sq_05_troll_golem_crusade",
                questTitle = "[Side] Titan Stone & Blood (Lv.22+)",
                prerequisiteQuestId = "sq_04_orc_vanguard",
                recommendedLevel = 22,
                targetZoneHint = "Frontier Highlands",
                targetMonsterNameContains = "Troll,Golem",
                requiredKillCount = 8,
                rewardItem = ItemRegistry.Get("sovereign_forge_catalyst"),
                rewardItemAmount = 1,
                rewardExp = 3600,
                rewardGold = 1350,
                offerDialogLines = new[] { "พวก Troll และ Golem กำลังขยายอาณาเขตอย่างหนัก ปราบพวกมันรวม 8 ตัวเพื่อรับ Sovereign Catalyst (+15% ตีบวก)!" },
                readyToTurnInDialogLines = new[] { "ยอดนักรบแห่งชายแดน! รับ Sovereign Catalyst และทองก้อนโตนี้ไปได้เลย!" },
                offerDialogLinesEn = new[] { "Trolls and Golems are aggressively expanding across the highlands. Defeat 8 of them to earn a Sovereign Catalyst (+15% Enhance Rate)!" },
                readyToTurnInDialogLinesEn = new[] { "Champion of the frontier! Claim this Sovereign Catalyst and bounty of Gold!" }
            });
            AddIfMissing(new NpcQuestConfig
            {
                questId = "sq_05b_frost_sanctum_purge",
                questTitle = "[Side] Frost Sanctum Vanguard (Lv.24+)",
                prerequisiteQuestId = "sq_05_troll_golem_crusade",
                recommendedLevel = 24,
                targetZoneHint = "Frost Sanctum / Highland Giants",
                targetMonsterNameContains = "Golem,Troll",
                requiredKillCount = 10,
                rewardItem = ItemRegistry.Get("sovereign_forge_catalyst"),
                rewardItemAmount = 2,
                rewardExp = 4400,
                rewardGold = 1650,
                offerDialogLines = new[] { "เหล่ายักษ์ศิลาและโทรลล์กำลังปิดทางขึ้น Frost Sanctum ช่วยกำจัดพวกมันรวม 10 ตัวเพื่อรับ Sovereign Catalyst เพิ่ม 2 ชิ้น!" },
                readyToTurnInDialogLines = new[] { "ทางสู่ Frost Sanctum ปลอดภัยแล้ว เจ้าพร้อมเผชิญหน้าบอสระดับสูง!" },
                offerDialogLinesEn = new[] { "Highland Giants and Trolls are blocking the ascent to Frost Sanctum. Defeat 10 of them for 2 Sovereign Catalysts!" },
                readyToTurnInDialogLinesEn = new[] { "The path to Frost Sanctum is clear. You are ready to face the high-tier bosses!" }
            });
            AddIfMissing(new NpcQuestConfig
            {
                questId = "sq_06_sovereign_trial",
                questTitle = "[Side] Endgame Sovereign Trial (Lv.27+)",
                prerequisiteQuestId = "sq_05b_frost_sanctum_purge",
                recommendedLevel = 27,
                targetZoneHint = "World Boss Altars (Lv.21-30)",
                targetMonsterNameContains = "Boss,Ogre,Minotaur,Unknown,PurpleEater,DragonFly,LordOfDeath,Demon",
                requiredKillCount = 2,
                rewardItem = ItemRegistry.Get("sovereign_forge_catalyst"),
                rewardItemAmount = 3,
                rewardExp = 6500,
                rewardGold = 2400,
                offerDialogLines = new[] { "บททดสอบสูงสุดแห่งแนวหน้า! ออกล่าสังหาร World Boss ตัวใดก็ได้ 2 ตน (ชวนเพื่อนในปาร์ตี้ช่วยกันปราบได้เลย) เพื่อคว้ารางวัลระดับตำนาน!" },
                readyToTurnInDialogLines = new[] { "ตำนานที่แท้จริง! ทั้งชายแดนแห่งนี้จะจารึกนามของเจ้าไว้ตลอดไป!" },
                offerDialogLinesEn = new[] { "The ultimate frontier trial! Hunt down any 2 World Bosses (Co-op party allies welcome) to earn legendary rewards!" },
                readyToTurnInDialogLinesEn = new[] { "A true legend! Your name will be remembered across the entire frontier!" }
            });
            AddIfMissing(new NpcQuestConfig
            {
                questId = "daily_02_elite_hunt",
                questTitle = "[DAILY] Elite Frontier Extermination (Lv.14+)",
                prerequisiteQuestId = "mq_04_orc",
                recommendedLevel = 14,
                targetZoneHint = "Orc / Troll / Golem Zones",
                isRepeatable = true,
                isDailyBounty = true,
                targetMonsterNameContains = "Orc,Troll,Golem",
                requiredKillCount = 10,
                rewardItem = ItemRegistry.Get("forge_catalyst"),
                rewardItemAmount = 1,
                rewardExp = 2400,
                rewardGold = 880,
                offerDialogLines = new[] { "[ภารกิจรายวัน] กวาดล้างมอนสเตอร์ระดับสูง (Orc / Troll / Golem) รวม 10 ตัว เพื่อปั้นเลเวลสู่ Lv.30!" },
                readyToTurnInDialogLines = new[] { "ยอดเยี่ยมมาก! กลับมาล่าค่าหัวรายวันรอบใหม่ได้พรุ่งนี้นะ" },
                offerDialogLinesEn = new[] { "[Daily Bounty] Eliminate 10 high-tier frontier monsters (Orc / Troll / Golem) for heavy EXP and a Forge Catalyst!" },
                readyToTurnInDialogLinesEn = new[] { "Outstanding! Return tomorrow for another daily frontier hunt." }
            });
            AddIfMissing(new NpcQuestConfig
            {
                questId = "daily_03_world_boss_slayer",
                questTitle = "[DAILY] World Boss Slayer Bounty (Lv.20+)",
                prerequisiteQuestId = "mq_06_boss_ogre",
                recommendedLevel = 20,
                targetZoneHint = "Any World Boss Altar (Normal / Heroic / Mythic+)",
                isRepeatable = true,
                isDailyBounty = true,
                targetMonsterNameContains = "Boss,Ogre,Minotaur,Unknown,PurpleEater,DragonFly,LordOfDeath,Demon",
                requiredKillCount = 1,
                rewardItem = ItemRegistry.Get("sovereign_forge_catalyst"),
                rewardItemAmount = 1,
                rewardExp = 4800,
                rewardGold = 1800,
                offerDialogLines = new[] { "[ล่าค่าหัวบอสรายวัน] ปราบเวิลด์บอสตัวใดก็ได้ 1 ตัว (รองรับทั้ง Normal / Heroic / Mythic+) รับ EXP มหาศาล + Sovereign Catalyst!" },
                readyToTurnInDialogLines = new[] { "ตำนานแห่งชายแดน! รับรางวัลล่าบอสรายวันไปเลย (รีเซ็ตพรุ่งนี้ 00:00 UTC)" },
                offerDialogLinesEn = new[] { "[Daily Boss Bounty] Defeat any 1 World Boss (Normal / Heroic / Mythic+) for massive EXP and a Sovereign Catalyst!" },
                readyToTurnInDialogLinesEn = new[] { "Frontier legend! Claim your daily World Boss bounty (resets tomorrow at 00:00 UTC)." }
            });
            AddIfMissing(new NpcQuestConfig
            {
                questId = "daily_04_mythic_titan_hunt",
                questTitle = "[DAILY] Mythic+ Titan Hunt (Lv.50+)",
                prerequisiteQuestId = "mq_06_boss_ogre",
                recommendedLevel = 50,
                minAcceptLevel = 50,
                minBossDifficultyTier = 2,
                targetZoneHint = "Mythic+ World Boss Altar (Lv.75-99)",
                isRepeatable = true,
                isDailyBounty = true,
                targetMonsterNameContains = "Boss,Ogre,Minotaur,Unknown,PurpleEater,DragonFly,LordOfDeath,Demon",
                requiredKillCount = 2,
                rewardItem = ItemRegistry.Get("sovereign_forge_catalyst"),
                rewardItemAmount = 2,
                rewardExp = 12000,
                rewardGold = 3500,
                offerDialogLines = new[] { "[ล่าไททันรายวัน — Endgame Lv.50+] โค่นเวิลด์บอสครบ 2 ตัว รับ EXP 12,000 + 3,500 G + Sovereign Catalyst x2 สำหรับหลอมเซ็ต Mythic และตีบวก +15!" },
                readyToTurnInDialogLines = new[] { "ยอดนักรบแห่งยุค! รับ Sovereign Catalyst x2 และรางวัล Endgame ไปได้เลย!" },
                offerDialogLinesEn = new[] { "[Daily Titan Hunt — Endgame Lv.50+] Slay 2 Mythic+ World Bosses for 12,000 EXP, 3,500 G, and Sovereign Catalyst x2!" },
                readyToTurnInDialogLinesEn = new[] { "Hero of the realm! Claim your 2 Sovereign Catalysts and Endgame bounty!" }
            });
        }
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

            // 1a) เควสต์ที่พร้อมส่งมาก่อนเสมอ
            for (int i = 0; i < questChain.Count; i++)
            {
                var c = questChain[i];
                if (c == null) continue;
                if (qm.GetProgress(c).status == QuestStatus.ReadyToTurnIn)
                {
                    quest = c;
                    return;
                }
            }
            // 1b) เควสต์ที่กำลังทำอยู่
            for (int i = 0; i < questChain.Count; i++)
            {
                var c = questChain[i];
                if (c == null) continue;
                var p = qm.GetProgress(c);
                if (p.status == QuestStatus.InProgress)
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

    /// <summary>คืนรายการเควสต์ทั้งหมดของ NPC ตัวนี้ (เรียงตาม questChain ไม่ซ้ำ questId)</summary>
    public List<NpcQuestConfig> GetAllQuests()
    {
        var result = new List<NpcQuestConfig>(questChain != null ? questChain.Count + 1 : 1);
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        if (questChain != null && questChain.Count > 0)
        {
            for (int i = 0; i < questChain.Count; i++)
            {
                var c = questChain[i];
                if (c != null && !string.IsNullOrWhiteSpace(c.questId) && seen.Add(c.questId))
                    result.Add(c);
            }
        }

        if (quest != null && !string.IsNullOrWhiteSpace(quest.questId) && seen.Add(quest.questId))
            result.Add(quest);

        return result;
    }

    public bool OwnsQuestId(string questId)
    {
        if (string.IsNullOrWhiteSpace(questId)) return false;
        if (quest != null && string.Equals(quest.questId, questId, StringComparison.OrdinalIgnoreCase))
            return true;
        if (questChain != null)
        {
            for (int i = 0; i < questChain.Count; i++)
            {
                if (questChain[i] != null && string.Equals(questChain[i].questId, questId, StringComparison.OrdinalIgnoreCase))
                    return true;
            }
        }
        return false;
    }

    public void CountQuestStates(out int readyCount, out int availableCount, out int inProgressCount)
    {
        readyCount = 0;
        availableCount = 0;
        inProgressCount = 0;

        var qm = QuestSystemManager.Instance;
        if (qm == null) return;

        var list = GetAllQuests();
        for (int i = 0; i < list.Count; i++)
        {
            var cfg = list[i];
            var prog = qm.GetProgress(cfg);
            if (prog.status == QuestStatus.ReadyToTurnIn)
            {
                readyCount++;
            }
            else if (prog.status == QuestStatus.InProgress)
            {
                inProgressCount++;
            }
            else if (prog.status == QuestStatus.NotStarted && qm.IsQuestUnlocked(cfg))
            {
                if (!cfg.isDailyBounty || !qm.IsDailyBountyCompletedToday(cfg))
                    availableCount++;
            }
        }
    }

    public void BeginInteraction()
    {
        SyncActiveQuestFromChain();
        var allQuests = GetAllQuests();
        if (allQuests.Count == 0)
        {
            Debug.LogWarning($"[QuestNPC] '{npcName}' ยังไม่ได้ตั้งค่า Quest Id!");
            return;
        }
        QuestDialogAndTrackerUI.EnsureExists().OpenNpc(this);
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
        if (QuestSystemManager.Instance == null || GetAllQuests().Count == 0)
        {
            _overheadMarker.text = "";
            return;
        }

        CountQuestStates(out int readyCount, out int availableCount, out int inProgressCount);
        if (readyCount > 0)
        {
            _overheadMarker.text = $"<color=#38E59E>?</color>\n<size=45%>{npcName}</size>";
        }
        else if (availableCount > 0)
        {
            string bangColor = QuestSystemManager.Instance.CanAcceptMoreQuests ? "#FFD166" : "#8892A0";
            _overheadMarker.text = $"<color={bangColor}>!</color>\n<size=45%>{npcName}</size>";
        }
        else if (inProgressCount > 0)
        {
            _overheadMarker.text = $"<color=#A0AAB8>?</color>\n<size=45%>{npcName}</size>";
        }
        else
        {
            _overheadMarker.text = $"<size=45%>{npcName}</size>";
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

public enum QuestCategory
{
    Main = 0,
    Side = 1,
    Daily = 2
}

[Serializable]
public class QuestProgress
{
    public string questId;
    public QuestStatus status = QuestStatus.NotStarted;
    public int currentKills = 0;
    public int completedCount = 0;
    public string lastCompletedUtcDate = ""; // ป้องกันทำ Daily Bounty ซ้ำในวันเดียวกัน (เทียบกับ Firestore Server Timestamp)
}

[FirestoreData]
public class FirestoreQuestRecord
{
    [FirestoreProperty] public string questId { get; set; }
    [FirestoreProperty] public int status { get; set; }
    [FirestoreProperty] public int currentKills { get; set; }
    [FirestoreProperty] public int completedCount { get; set; }
    [FirestoreProperty] public string lastCompletedUtcDate { get; set; }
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
    public class LocalQuestSaveEnvelope
    {
        // Default 0 so legacy JSON files missing "schemaVersion" deserialize as legacy (< 2)
        public int schemaVersion = 0;
        public int profileSlot;
        public long profileCreatedUtcTicks;
        public List<QuestProgress> quests = new List<QuestProgress>();
        public string integrityHash;
    }

    private const string QuestIntegritySalt = "TWS_QuestSig_v2_9f3c";

    public static string ComputeQuestSaveHash(LocalQuestSaveEnvelope env)
    {
        if (env == null) return string.Empty;
        var sb = new System.Text.StringBuilder(256);
        sb.Append(QuestIntegritySalt).Append('|')
          .Append(env.schemaVersion).Append('|')
          .Append(env.profileSlot).Append('|')
          .Append(env.profileCreatedUtcTicks).Append('|');
        if (env.quests != null)
        {
            var sorted = new List<QuestProgress>(env.quests);
            sorted.Sort((a, b) => string.CompareOrdinal(a?.questId ?? "", b?.questId ?? ""));
            for (int i = 0; i < sorted.Count; i++)
            {
                var q = sorted[i];
                if (q == null || string.IsNullOrEmpty(q.questId)) continue;
                sb.Append(q.questId).Append(':')
                  .Append((int)q.status).Append(':')
                  .Append(q.currentKills).Append(':')
                  .Append(q.completedCount).Append(':')
                  .Append(q.lastCompletedUtcDate ?? "").Append(';');
            }
        }
        using var sha = System.Security.Cryptography.SHA256.Create();
        byte[] bytes = sha.ComputeHash(System.Text.Encoding.UTF8.GetBytes(sb.ToString()));
        return Convert.ToBase64String(bytes);
    }

    public static bool VerifyQuestSaveIntegrity(LocalQuestSaveEnvelope env, out bool isLegacyUnsigned)
    {
        isLegacyUnsigned = false;
        if (env == null) return false;
        if (string.IsNullOrEmpty(env.integrityHash))
        {
            if (env.schemaVersion < 2)
            {
                isLegacyUnsigned = true;
                return true;
            }
            return false;
        }
        return string.Equals(env.integrityHash, ComputeQuestSaveHash(env), StringComparison.Ordinal);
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

    private float _nextEnemySubScanAt;
    private float _nextEnemySubPruneAt;

    public int PruneDestroyedSubscribedEnemies()
    {
        return _subscribedEnemies.RemoveWhere(e => e == null);
    }

    private void Update()
    {
        float unscaledNow = Time.unscaledTime;
        if (unscaledNow >= _nextEnemySubScanAt)
        {
            _nextEnemySubScanAt = unscaledNow + 0.5f;
            for (int i = 0; i < EnemyNPC.All.Count; i++)
            {
                var enemy = EnemyNPC.All[i];
                if (enemy != null && !_subscribedEnemies.Contains(enemy))
                {
                    enemy.Died += OnEnemyDied;
                    _subscribedEnemies.Add(enemy);
                }
            }
        }
        if (unscaledNow >= _nextEnemySubPruneAt)
        {
            _nextEnemySubPruneAt = unscaledNow + 5.0f;
            PruneDestroyedSubscribedEnemies();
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

        string preId = config.prerequisiteQuestId.Trim();
        if (IsQuestIdCompleted(preId)) return true;

        // รองรับกรณี ID เอกพจน์/พหูพจน์เก่าที่ค้างอยู่ในข้อมูลฉาก (mq_01_slimes -> mq_01_slime ฯลฯ)
        string normalized = preId switch
        {
            "mq_01_slimes" => "mq_01_slime",
            "mq_02_goblins" => "mq_02_goblin",
            "mq_03_turtles" => "mq_03_turtle",
            _ => null
        };
        if (normalized != null && IsQuestIdCompleted(normalized)) return true;

        // สำหรับ Side Quest / Daily Bounty: ถ้าผู้เล่นเลเวลถึงเกณฑ์แนะนำแล้ว ให้ปลดล็อกรับได้ทันที ไม่ติดค้าง (#11)
        bool isSideOrDaily = config.isDailyBounty ||
                             (!string.IsNullOrEmpty(config.questId) &&
                              config.questId.StartsWith("sq_", StringComparison.OrdinalIgnoreCase));
        if (isSideOrDaily && config.recommendedLevel > 0)
        {
            var local = PlayerCombat.Local;
            if (local != null && local.IsSpawned && local.NetworkLevel >= config.recommendedLevel)
                return true;
        }

        return false;
    }

    private bool IsQuestIdCompleted(string questId)
    {
        if (string.IsNullOrEmpty(questId)) return false;
        return _progressById.TryGetValue(questId, out var pre) &&
               pre != null && (pre.status == QuestStatus.Completed || pre.completedCount > 0);
    }

    public static string GetLocalQuestSavePath(int slotIndex, string baseAccountKey = null)
    {
        int safeSlot = Mathf.Clamp(slotIndex, 0, CharacterProfileManager.MaxProfileSlots - 1);
        string accountKey = string.IsNullOrEmpty(baseAccountKey)
            ? PlayerSaveManager.ResolveBaseAccountKey()
            : baseAccountKey;
        string safeKey = string.IsNullOrWhiteSpace(accountKey) ? "default" : accountKey;
        foreach (char c in Path.GetInvalidFileNameChars())
            safeKey = safeKey.Replace(c, '_');
        return Path.Combine(Application.persistentDataPath, $"LocalQuestProgress_{safeKey}_p{safeSlot + 1}.json");
    }

    private static string GetFirestoreQuestCollectionName(int slotIndex)
    {
        return slotIndex <= 0 ? "quests" : $"quests_p{slotIndex + 1}";
    }

    public static string GetLegacyLocalQuestSavePath(int slotIndex)
    {
        int safeSlot = Mathf.Clamp(slotIndex, 0, CharacterProfileManager.MaxProfileSlots - 1);
        return Path.Combine(Application.persistentDataPath, $"LocalQuestProgress_p{safeSlot + 1}.json");
    }

    public static string ResolveReadableLocalQuestSavePath(int slotIndex, string baseAccountKey = null, bool autoMigrateLegacy = true)
    {
        string scopedPath = GetLocalQuestSavePath(slotIndex, baseAccountKey);
        if (File.Exists(scopedPath)) return scopedPath;

        string legacyPath = GetLegacyLocalQuestSavePath(slotIndex);
        if (File.Exists(legacyPath))
        {
            if (autoMigrateLegacy)
            {
                try
                {
                    File.Copy(legacyPath, scopedPath, overwrite: false);
                    Debug.Log($"[Quest] Migrated legacy local quest save -> {Path.GetFileName(scopedPath)}");
                    return scopedPath;
                }
                catch (Exception ex)
                {
                    Debug.LogWarning($"[Quest] Legacy quest migration fallback read: {ex.Message}");
                }
            }
            return legacyPath;
        }
        return scopedPath;
    }

    private void LoadLocalQuestProgressForActiveProfile()
    {
        // รีเซ็ตสถานะทุกเควสต์ที่ลงทะเบียนไว้เป็น NotStarted ก่อนโหลดของ Profile นี้ (ล้างคีย์เก่าออกก่อนกันข้อมูลข้ามตัวละคร)
        _progressById.Clear();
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

        string path = ResolveReadableLocalQuestSavePath(_loadedProfileSlot);
        if (File.Exists(path))
        {
            try
            {
                var env = JsonUtility.FromJson<LocalQuestSaveEnvelope>(File.ReadAllText(path));
                if (env != null && !VerifyQuestSaveIntegrity(env, out bool isLegacyUnsigned))
                {
                    Debug.LogWarning($"[Quest] Local quest save rejected due to integrity hash mismatch: {Path.GetFileName(path)}");
                    env = null;
                }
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
                schemaVersion = 2,
                profileSlot = _loadedProfileSlot,
                profileCreatedUtcTicks = _loadedProfileTicks
            };
            foreach (var kv in _progressById)
            {
                if (kv.Value != null && !string.IsNullOrEmpty(kv.Value.questId))
                    env.quests.Add(kv.Value);
            }
            env.integrityHash = ComputeQuestSaveHash(env);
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
            bool dailyLockedToday = config.isDailyBounty
                && !string.IsNullOrEmpty(prog.lastCompletedUtcDate)
                && string.Equals(prog.lastCompletedUtcDate, ResolveVerifiedUtcDate(), StringComparison.Ordinal);
            if (!dailyLockedToday)
            {
                prog.status = QuestStatus.NotStarted;
                prog.currentKills = 0;
                _ = SaveQuestToFirestoreAsync(prog);
            }
        }

        return prog;
    }

    /// <summary>จำนวนภารกิจสูงสุดที่รับพร้อมกันได้ (รองรับ Main + Side + Daily Bounties พร้อมกันสูงสุด 4 เควส)</summary>
    public const int MaxActiveQuests = 4;

    public int GetActiveQuestCount()
    {
        int count = 0;
        foreach (var kv in _progressById)
        {
            var prog = kv.Value;
            if (prog != null && (prog.status == QuestStatus.InProgress || prog.status == QuestStatus.ReadyToTurnIn))
                count++;
        }
        return count;
    }

    public bool CanAcceptMoreQuests => GetActiveQuestCount() < MaxActiveQuests;

    public static QuestCategory ResolveQuestCategory(NpcQuestConfig cfg)
    {
        if (cfg == null) return QuestCategory.Main;
        if (cfg.isDailyBounty) return QuestCategory.Daily;
        if (!string.IsNullOrEmpty(cfg.questId) && cfg.questId.StartsWith("sq_", StringComparison.OrdinalIgnoreCase))
            return QuestCategory.Side;
        if (!string.IsNullOrEmpty(cfg.questTitle) && cfg.questTitle.IndexOf("[Side]", StringComparison.OrdinalIgnoreCase) >= 0)
            return QuestCategory.Side;
        return QuestCategory.Main;
    }

    /// <summary>ตรวจสอบว่าผู้เล่นมีเควสต์ที่กำลังทำหรือรอส่งอยู่หรือไม่ (ให้ลำดับความสำคัญกับเควสต์ที่พร้อมส่งก่อน)</summary>
    public bool HasActiveQuest(out NpcQuestConfig activeConfig)
    {
        activeConfig = null;
        NpcQuestConfig firstInProgress = null;
        foreach (var kv in _progressById)
        {
            var prog = kv.Value;
            if (prog == null) continue;
            if (prog.status == QuestStatus.ReadyToTurnIn)
            {
                _questConfigById.TryGetValue(kv.Key, out activeConfig);
                return true;
            }
            if (prog.status == QuestStatus.InProgress && firstInProgress == null)
            {
                _questConfigById.TryGetValue(kv.Key, out firstInProgress);
            }
        }
        if (firstInProgress != null)
        {
            activeConfig = firstInProgress;
            return true;
        }
        return false;
    }

    /// <summary>
    /// คืนวันที่ UTC ปัจจุบันสำหรับตรวจ Daily Bounty Reset:
    /// หากล็อกอิน Firebase จะยึดวันที่จาก Firestore Server Timestamp (PlayerSaveManager.CloudServerUtcDate) ป้องกันโกงเปลี่ยนนาฬิกาเครื่อง Windows!
    /// </summary>
    public static string ResolveVerifiedUtcDate()
    {
        if (PlayerSaveManager.HasVerifiedServerClock)
            return PlayerSaveManager.CloudServerUtcDate;
        return DateTime.UtcNow.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
    }

    public bool IsDailyBountyCompletedToday(NpcQuestConfig config)
    {
        if (config == null || !config.isDailyBounty) return false;
        var prog = GetProgress(config);
        if (prog == null || string.IsNullOrEmpty(prog.lastCompletedUtcDate)) return false;
        return string.Equals(prog.lastCompletedUtcDate, ResolveVerifiedUtcDate(), StringComparison.Ordinal);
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

        if (config.minAcceptLevel > 0)
        {
            int curLvl = (PlayerCombat.Local != null && PlayerCombat.Local.IsSpawned)
                ? PlayerCombat.Local.ClampedLevel
                : 1;
            if (!NpcQuestConfig.MeetsAcceptLevelRequirement(config.minAcceptLevel, curLvl))
            {
                failReason = GameLocalization.Tf(
                    "Requires Lv.{0} to accept this quest (current: Lv.{1}).",
                    "ต้องมีเลเวล {0} ขึ้นไปจึงจะรับเควสต์นี้ได้ (ปัจจุบัน Lv.{1})",
                    config.minAcceptLevel, curLvl);
                return false;
            }
        }

        if (config.isDailyBounty && IsDailyBountyCompletedToday(config))
        {
            failReason = PlayerSaveManager.HasVerifiedServerClock
                ? GameLocalization.T(
                    "Daily Bounty already completed today! Resets at 00:00 UTC.",
                    "ทำภารกิจรายวันนี้ครบแล้ว! รีเซ็ตใหม่เวลา 00:00 UTC (07:00 น. เวลาไทย)")
                : GameLocalization.T(
                    "Daily Bounty completed today (Local Guest Clock — resets at 00:00 UTC). Sign in for cloud time sync.",
                    "ทำภารกิจรายวันนี้ครบแล้ว (ใช้นาฬิกาเครื่องแบบ Guest — รีเซ็ต 00:00 UTC)");
            return false;
        }

        var prog = GetProgress(config);
        if (prog.status == QuestStatus.InProgress || prog.status == QuestStatus.ReadyToTurnIn)
        {
            failReason = GameLocalization.T("You already accepted this quest.", "คุณรับภารกิจนี้ไว้แล้ว");
            return false;
        }

        if (prog.status != QuestStatus.NotStarted && !(prog.status == QuestStatus.Completed && config.isRepeatable))
        {
            failReason = GameLocalization.T("Cannot accept this quest right now.", "ไม่สามารถรับเควสต์นี้ได้ในขณะนี้");
            return false;
        }

        // รองรับการรับภารกิจพร้อมกันได้สูงสุด MaxActiveQuests (4 เควส: Main + Side + Daily Bounties)
        int activeCount = GetActiveQuestCount();
        if (activeCount >= MaxActiveQuests)
        {
            failReason = GameLocalization.Tf(
                "Quest log full ({0}/{1} active). Complete or abandon a quest first.",
                "รับภารกิจเต็มแล้ว ({0}/{1} เควส) กรุณาส่งหรือยกเลิกภารกิจเดิมก่อน",
                activeCount, MaxActiveQuests);
            return false;
        }

        prog.status = QuestStatus.InProgress;
        prog.currentKills = 0;

        SaveLocalQuestProgress();
        if (Application.isPlaying) GameAudioManager.Play(GameSfxCue.UiOpen);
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

        ItemData resolvedReward = ItemRegistry.ResolveClassMatchedReward(config.rewardItem);
        if (resolvedReward != null && config.rewardItemAmount > 0)
        {
            var inv = InventoryManager.Local;
            if (inv == null || !inv.IsActivated)
            {
                failReason = "Inventory is not ready yet.";
                return false;
            }

            if (!inv.CanAdd(resolvedReward, config.rewardItemAmount))
            {
                failReason = GameLocalization.T("Bag full! Clear space before claiming reward.", "กระเป๋าเต็ม! กรุณาเคลียร์ช่องว่างก่อนรับรางวัล");
                return false;
            }

            int leftover = inv.AddItem(resolvedReward, config.rewardItemAmount);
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
        if (config.isDailyBounty)
            prog.lastCompletedUtcDate = ResolveVerifiedUtcDate();
        prog.status = (config.isRepeatable && !config.isDailyBounty) ? QuestStatus.NotStarted : QuestStatus.Completed;
        prog.currentKills = 0;

        SaveLocalQuestProgress();
        if (Application.isPlaying) GameAudioManager.Play(GameSfxCue.ForgeSuccess);
        PlayerSaveManager.Instance?.SaveNow("QuestRewardClaimed");
        QuestStateChanged?.Invoke();
        _ = SaveQuestToFirestoreAsync(prog);

        // แสดงแบนเนอร์แสดงความยินดีตอนส่งเควสต์สำเร็จพร้อมไอคอนไอเทมรางวัลที่ตรงคลาส + EXP! (#5)
        CombatAnnouncementUI.Instance?.ShowQuestCompleted(
            config.questTitle,
            resolvedReward,
            config.rewardItemAmount,
            config.rewardExp);
        return true;
    }

    private void OnEnemyDied(EnemyNPC enemy)
    {
        _subscribedEnemies.Remove(enemy);
        if (enemy == null) return;

        var localPlayer = PlayerCombat.Local;
        if (localPlayer == null || !localPlayer.IsSpawned) return;

        // เช็คว่าผู้เล่นต้องช่วยทำดาเมจจริง หรืออยู่ในปาร์ตี้เดียวกับผู้สังหารในระยะ 40m (นับให้แม้ผู้เล่นเพิ่งล้มระหว่างสู้!)
        var runner = localPlayer.Runner;
        PlayerRef localRef = runner != null ? runner.LocalPlayer : PlayerRef.None;
        bool dealtDamage = localRef != PlayerRef.None && enemy.GetPlayerDamageShare(localRef) > 0f;
        float dist = Vector3.Distance(localPlayer.transform.position, enemy.transform.position);
        bool inPartyWithParticipant = false;
        if (!dealtDamage && dist <= 40f && PartyManager.Instance != null && PartyManager.Instance.IsInParty)
        {
            if (enemy.DamageDealtMap != null && enemy.DamageDealtMap.Count > 0)
            {
                foreach (var kv in enemy.DamageDealtMap)
                {
                    if (kv.Value > 0f && PartyManager.Instance.IsMember(kv.Key))
                    {
                        inPartyWithParticipant = true;
                        break;
                    }
                }
            }
            else
            {
                // กันกรณี RPC_SyncDamageContribution มาถึงช้ากว่า State=Dead บนเครื่อง Client เมื่อมอนตายไวใน 1-2 ฮิต
                inPartyWithParticipant = true;
            }
        }
        else if (!dealtDamage && dist <= 22f && (enemy.DamageDealtMap == null || enemy.DamageDealtMap.Count == 0) && localPlayer.IsInCombat)
        {
            dealtDamage = true;
        }
        if (!dealtDamage && !inPartyWithParticipant) return;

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

                string recDailyDate = rec.lastCompletedUtcDate ?? "";
                if (_questConfigById.TryGetValue(rec.questId, out var cfg) && cfg != null &&
                    cfg.isRepeatable && loadedStatus == QuestStatus.Completed)
                {
                    if (!cfg.isDailyBounty || !string.Equals(recDailyDate, ResolveVerifiedUtcDate(), StringComparison.Ordinal))
                    {
                        loadedStatus = QuestStatus.NotStarted;
                        loadedKills = 0;
                    }
                }

                _progressById[rec.questId] = new QuestProgress
                {
                    questId = rec.questId,
                    status = loadedStatus,
                    currentKills = loadedKills,
                    completedCount = Mathf.Max(0, rec.completedCount),
                    lastCompletedUtcDate = recDailyDate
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
                lastCompletedUtcDate = prog.lastCompletedUtcDate ?? "",
                updatedAtUnix = DateTimeOffset.UtcNow.ToUnixTimeSeconds()
            };

            await docRef.SetAsync(record, SetOptions.MergeAll);
        }
        catch (Exception ex)
        {
            Debug.LogWarning($"[Quest] Failed to save quest '{prog.questId}' to Firestore: {ex.Message}");
        }
    }

    public static void RequestDeleteCloudQuestsForSlot(int slotIndex)
    {
        _ = DeleteCloudQuestsForSlotAsync(slotIndex);
    }

    private static async Task DeleteCloudQuestsForSlotAsync(int slotIndex)
    {
        if (GoogleAPI.instance == null || string.IsNullOrEmpty(GoogleAPI.instance.uuid)) return;
        try
        {
            var db = FirebaseFirestore.DefaultInstance;
            if (db == null) return;
            string colName = GetFirestoreQuestCollectionName(slotIndex);
            var colRef = db.Collection("players")
                .Document(GoogleAPI.instance.uuid)
                .Collection(colName);
            QuerySnapshot snap = await colRef.GetSnapshotAsync();
            if (snap == null) return;
            foreach (DocumentSnapshot doc in snap.Documents)
            {
                await doc.Reference.DeleteAsync();
            }
            Debug.Log($"[Quest] Deleted cloud quest collection '{colName}' for deleted profile slot {slotIndex + 1}.");
        }
        catch (Exception ex)
        {
            Debug.LogWarning($"[Quest] Cloud quest cleanup for slot {slotIndex + 1} skipped: {ex.Message}");
        }
    }
}

// ============================================================================
// 4. ระบบ UI บทสนทนา NPC, ป้าย [E] และแถบติดตามเควสต์ด้านซ้ายจอ
// ============================================================================
public partial class QuestDialogAndTrackerUI : MonoBehaviour
{
    public static QuestDialogAndTrackerUI Instance { get; private set; }

    public bool IsDialogOpen => (_dialogPanel != null && _dialogPanel.activeSelf) || IsBoardOpen;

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
            QuestSystemManager.Instance.QuestStateChanged += HandleQuestStateOrLanguageChanged;
        GameLocalization.LanguageChanged += HandleQuestStateOrLanguageChanged;
    }

    private void OnDisable()
    {
        if (QuestSystemManager.Instance != null)
            QuestSystemManager.Instance.QuestStateChanged -= HandleQuestStateOrLanguageChanged;
        GameLocalization.LanguageChanged -= HandleQuestStateOrLanguageChanged;
        if (IsDialogOpen)
            CloseDialog();
    }

    private void HandleQuestStateOrLanguageChanged()
    {
        RefreshQuestTracker();
        if (IsBoardOpen)
            RefreshBoardView();
        else if (_dialogPanel != null && _dialogPanel.activeSelf)
            RefreshDialogView();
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

        if (IsBoardOpen)
        {
            HandleBoardKeyboardInput();
            return;
        }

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

        string[] localizedLines = quest.GetLocalizedDialogLines(_dialogStageStatus);
        if (localizedLines != null && localizedLines.Length > 0)
        {
            _currentLines = localizedLines;
        }
        else
        {
            _currentLines = _dialogStageStatus switch
            {
                QuestStatus.NotStarted => new[] { GameLocalization.Tf("Help defeat {0} ({1} total)!", "ช่วยข้ากำจัด {0} จำนวน {1} ตัวที!", quest.GetTargetDisplayName(), quest.requiredKillCount) },
                QuestStatus.InProgress => new[] { GameLocalization.Tf("Progress: {0}/{1}. Keep going!", "ความคืบหน้า: {0}/{1} ตัว รีบไปจัดการให้ครบนะ!", prog.currentKills, quest.requiredKillCount) },
                QuestStatus.ReadyToTurnIn => new[] { GameLocalization.T("Excellent work! Here is your reward.", "ยอดเยี่ยมมาก! นี่คือรางวัลของเจ้า") },
                _ => new[] { GameLocalization.T("Thank you for your help!", "ขอบคุณที่ช่วยเหลือ!") }
            };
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
        if (_dialogPanel != null) _dialogPanel.SetActive(false);
        CloseBoardInternal();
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

        ItemData resolvedReward = ItemRegistry.ResolveClassMatchedReward(_activeQuest.rewardItem);
        bool showReward = resolvedReward != null &&
                          (_dialogStageStatus == QuestStatus.NotStarted || _dialogStageStatus == QuestStatus.ReadyToTurnIn);
        _rewardBox.SetActive(showReward);
        if (showReward)
        {
            _rewardIcon.sprite = HudIcons.GetForItem(resolvedReward);
            string expPart = _activeQuest.rewardExp > 0 ? $"  |  +{_activeQuest.rewardExp:N0} EXP" : "";
            string goldPart = _activeQuest.rewardGold > 0 ? $"  |  +{_activeQuest.rewardGold:N0}G" : "";
            _rewardLabelText.text = GameLocalization.Tf(
                "Reward: {0} x{1}{2}{3}",
                "รางวัล: {0} x{1}{2}{3}",
                resolvedReward.displayName, _activeQuest.rewardItemAmount, expPart, goldPart);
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
                    var qmSingle = QuestSystemManager.EnsureExists();
                    if (!qmSingle.CanAcceptMoreQuests)
                    {
                        _primaryBtn.interactable = false;
                        _primaryBtnText.text = GameLocalization.T("Quest Log Full", "ภารกิจเต็มแล้ว");
                        _primaryBtnText.color = GrimoireTheme.ParchmentMid;
                        _primaryBtnBg.color = Color.white;
                        _closeBtnText.text = GameLocalization.T("Close  [Esc]", "ปิด  [Esc]");
                        if (_errorNoticeText)
                            _errorNoticeText.text = GameLocalization.Tf(
                                "Quest log full ({0}/{1}). Complete or abandon one first.",
                                "รับภารกิจเต็มแล้ว ({0}/{1}) กรุณาส่งหรือยกเลิกภารกิจเดิมก่อน",
                                qmSingle.GetActiveQuestCount(), QuestSystemManager.MaxActiveQuests);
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

        if (show)
        {
            _promptText.text = $"[G]  {closestNpc.GetPromptLabel(PlayerCombat.Local)}";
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
        BuildMultiQuestBoardUI(canvasGo.transform);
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