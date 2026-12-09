using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Fusion;
using TMPro;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Events;

// สถานะพฤติกรรม AI ของมอนสเตอร์และบอส
public enum NpcState : byte
{
    Idle = 0,      // ยืนรอก่อนเดินลาดตระเวนรอบถัดไป
    Patrol = 1,    // เดินลาดตระเวนอัตโนมัติในอาณาเขตแคมป์
    Chasing = 2,   // ไล่ล่าผู้เล่นที่ตรวจพบ
    Attacking = 3, // โจมตีผู้เล่นในระยะ
    Returning = 4, // วิ่งกลับจุดเกิดเมื่อผู้เล่นออกนอกระยะหรือเข้า Safe Zone
    Dead = 5,      // ตายและรอเวลาสลายตัว
    Staggered = 6  // สถานะชะงัก/เสียหลักจากการถูกผู้เล่นปัดป้องสมบูรณ์ (Perfect Parry)
}

// รูปแบบท่าโจมตีพิเศษทั้ง 3 ท่าของบอส (Sovereign Golem)
public enum BossAttackPattern : byte
{
    None = 0,
    HeavyCleave = 1,         // ท่าที่ 1: ฟาดหนักด้านหน้า 1.5x ดาเมจ
    ShockwaveSpinAoE = 2,    // ท่าที่ 2: กระแทกคลื่นพลัง 360 องศา รอบตัว
    DarkVolleyAndCharge = 3  // ท่าที่ 3: ยิงกระสุนพลังงานมืด 3 ลูก + พุ่งชาร์จระยะไกล
}

// โครงสร้างตารางไอเทมดรอปเพิ่มเติมบน Inspector
[Serializable]
public class LootEntry
{
    public ItemData item;
    [Min(1)] public int minAmount = 1;
    [Min(1)] public int maxAmount = 1;
    [Range(0f, 1f)] public float chance = 1f;
}

/// <summary>
/// ระบบ AI ของมอนสเตอร์ประจำแคมป์และบอสใหญ่ (EnemyNPC &amp; Multi-Pattern Boss) สำหรับ Photon Fusion Shared Mode:
///   1. ระบบเดินลาดตระเวนอัตโนมัติในอาณาเขตแคมป์ (Autonomous Territory Patrol) ไม่ยืนนิ่งเป็นหุ่นปั้น
///   2. ระบบลอบสังหารจากด้านหลัง (Stealth Assassination &amp; Vision Cone 110 องศา):
///      - หากผู้เล่นย่องเข้าทางด้านหลังนอกมุมมองสายตา จะไม่ถูกตรวจพบทันทีและสามารถกดโจมตีลอบสังหารทำดาเมจ 3.0x ได้
///   3. ระบบดรอปไอเทมส่วนตัวและคำนวณโอกาสออกของตามสัดส่วนดาเมจ (Personal Instanced Loot &amp; Damage-Contribution Weighted Drops):
///      - เก็บสถิติดาเมจของผู้เล่นแต่ละคนใน Dictionary&lt;PlayerRef, float&gt;
///      - เมื่อตาย ผู้เล่นทุกคนที่ร่วมสู้จะได้ไอเทมดรอปส่วนตัวแยกกัน (คนอื่นมองไม่เห็นและแย่งเก็บไม่ได้)
///      - ผู้ทำดาเมจสูงสุด (Top DPS) ได้โบนัสโอกาสออกไอเทม Epic / Legendary สูงสุด ส่วนผู้ทำดาเมจรองลงมายังมีโอกาสได้ลุ้นจริงตามสัดส่วน
/// </summary>
[RequireComponent(typeof(Collider))]
public partial class EnemyNPC : NetworkBehaviour, ILockTarget, IStateAuthorityChanged
{
    // รายการมอนสเตอร์และบอสทั้งหมดที่เกิดอยู่ในฉาก
    public static readonly List<EnemyNPC> All = new List<EnemyNPC>();

    [Header("Base Combat Stats (ค่าพลังพื้นฐานที่เลเวล 1)")]
    public int MaxHealth = 120;
    public int AttackDamage = 8;
    public int Defense = 0;
    public float AttackCooldown = 2.1f;
    public float AttackRange = 2.4f;

    [Header("AI & Territory Patrol (ระบบเดินลาดตระเวนโซนส่วนตัวและมุมมองสายตา)")]
    [Min(1f)] [SerializeField] private float aggroRadius = 6.8f;
    [Min(2f)] [SerializeField] private float leashRadius = 22f;
    // รัศมีเดินลาดตระเวนประจำตัวของมอนสเตอร์แต่ละตัว (ตั้งให้เล็กกว่าครึ่งหนึ่งของระยะห่างระหว่างจุดเกิด เพื่อไม่ให้โซนทับซ้อนและเดินกระจุกรวมกัน)
    [SerializeField] private float patrolRadius = 3.4f;
    // ระยะเรียกเพื่อนร่วมแคมป์เมื่อถูกโจมตี (เรียกเฉพาะตัวที่อยู่ใกล้ในระยะ 8 เมตร ไม่ดึงทั้งแคมป์จากระยะไกล)
    [Min(2f)] [SerializeField] private float campAllyAlertRadius = 8.0f;
    // เวลารอที่จุดลาดตระเวนก่อนเดินไปยังจุดถัดไป
    [SerializeField] private Vector2 idleWaitRange = new Vector2(0.8f, 2.2f);
    [SerializeField] private float patrolSpeed = 1.85f;
    [SerializeField] private float chaseSpeed = 3.4f;
    [SerializeField] private float returnSpeed = 4.0f;
    [SerializeField] private float turnSpeed = 10f;
    [Min(0f)] [SerializeField] private float despawnDelayAfterDeath = 2.5f;

    [Header("Stealth & Vision Cone (มุมมองสายตาและการลอบสังหาร)")]
    // มุมมองสายตาด้านหน้า (องศา) หากผู้เล่นอยู่ด้านหลังนอกมุมนี้จะสามารถย่องเข้าลอบสังหารได้
    [Range(45f, 180f)] [SerializeField] private float visionConeAngle = 110f;
    // ระยะได้ยินเสียงฝีเท้าด้านหลัง (หากเข้าใกล้เกินระยะนี้แม้จะอยู่ด้านหลังก็จะรู้ตัว)
    [SerializeField] private float backHearingRadius = 1.15f;
    // ระยะที่ผู้เล่นสามารถกดโจมตีลอบสังหารจากด้านหลังได้
    [SerializeField] private float stealthAssassinateRange = 3.3f;

    [Header("Obstacle navigation (ระบบหลบหลีกสิ่งกีดขวาง)")]
    [SerializeField] private float obstacleCheckDistance = 2.4f;
    [SerializeField] private float obstacleProbeRadius = 0.55f;
    [SerializeField] private float allySeparationRadius = 1.55f;

    [Header("Damage validation (การตรวจสอบความถูกต้องของดาเมจ)")]
    [SerializeField] private int maxDamagePerHit = 800;
    [SerializeField] private float maxHitDistance = 6.5f;
    [SerializeField] private float minSecondsBetweenHitsPerPlayer = 0.14f;

    [Header("Rewards (รางวัล EXP และไอเทมดรอป)")]
    [SerializeField] private int experienceReward = 50;
    [SerializeField] private WorldItem lootPrefab;
    [SerializeField] private LootEntry[] lootTable;

    [Header("Optional feedback")]
    [SerializeField] private Animator animator;
    [SerializeField] private Renderer bodyRenderer;
    public UnityEvent onHit;
    public UnityEvent onDeath;

    [Header("Visual & Rigged Model (โมเดล 3D และแอนิเมชัน)")]
    // เปิดอัตโนมัติเมื่อ Prefab มี SkinnedMeshRenderer (เช่น Boss Golem) เพื่อไม่ให้ทับ Scale/สี หรือสร้างมงกุฎ Primitive
    [SerializeField] private bool hasRiggedModel = false;
    // ความสูงจุด Lock-on สำหรับโมเดล 3D ที่มีจุดหมุนอยู่ที่เท้า (Feet Pivot)
    [SerializeField] private float riggedLockPointHeight = 1.85f;
    // ความสูงหลอดเลือดลอยเหนือศีรษะสำหรับโมเดล 3D
    [SerializeField] private float riggedOverheadBarHeight = 3.75f;
    public float RiggedOverheadBarHeight => riggedOverheadBarHeight;

    [Header("Hybrid Navigation (NavMesh + ระบบหลบสิ่งกีดขวางสำรอง)")]
    // เปิดใช้งาน NavMeshAgent อัตโนมัติหากฉากมีการ Bake NavMesh ไว้แล้ว (หากยังไม่ Bake จะใช้ระบบเดิมโดยไม่เกิด Warning)
    [SerializeField] private bool useNavMeshWhenAvailable = true;
    // ปรับความสูงตามพื้น/ทางลาด/สะพานอัตโนมัติในโหมด Fallback
    [SerializeField] private bool snapToGround = true;
    [SerializeField] private LayerMask groundSnapMask = ~0;

    // ---- อีเวนต์สำหรับทีม UI / Audio / VFX มาเชื่อมต่อโดยไม่ต้องแก้โค้ด AI ----
    // แจ้งเตือนทุก Peer เมื่อศัตรูได้รับดาเมจ (enemy, appliedDamage, isCrit)
    public event Action<EnemyNPC, int, bool> Damaged;
    // แจ้งเตือนทุก Peer เมื่อศัตรูถูก Perfect Parry จนติดสถานะชะงัก (enemy, durationSeconds)
    public event Action<EnemyNPC, float> Staggered;
    // แจ้งเตือนทุก Peer เมื่อศัตรูตาย
    public event Action<EnemyNPC> Died;

    // ---- ข้อมูลที่ซิงก์ผ่าน Network (Networked State) ----
    [Networked, OnChangedRender(nameof(OnHealthChanged))]
    public int CurrentHealth { get; set; } = 120;

    // ค่าพลังชีวิตสูงสุดที่ซิงก์ผ่าน Photon Fusion (จำเป็นสำหรับบอสที่มีระบบสเกลพลังชีวิตแบบ Co-op +1x ต่อผู้เล่น)
    [Networked]
    public int NetworkMaxHealth { get; set; } = 120;

    // จำนวนผู้เล่นสูงสุดที่เคยทำดาเมจใส่บอสในรอบการต่อสู้ปัจจุบัน (1 = 1x, 2 = 2x, 3 = 3x, 4 = 4x — สเกลเมื่อตีโดนเท่านั้น และห้ามลดกลางคัน)
    [Networked, OnChangedRender(nameof(OnCoopScaleChanged))]
    public int CoopPeakPlayerCount { get; set; } = 1;

    // จำนวนผู้เล่นที่ยังมีชีวิตและยืนอยู่ในลานบอส ณ ปัจจุบัน (ใช้แสดงผลเท่านั้น ไม่ใช้ทริกเกอร์สเกลพลังบอส)
    [Networked]
    public int ActivePlayersInBossZone { get; set; } = 0;

    // จำนวนผู้เล่นไม่ซ้ำหน้า (Unique Attackers) ที่ตีโดนบอสจริงในรอบการต่อสู้ปัจจุบัน
    [Networked]
    public int UniqueBossAttackerCount { get; set; } = 0;

    // เวลานับถอยหลัง 10 วินาทีหลังผู้เล่นทั้งหมดตาย/ออกจากการต่อสู้ ก่อนที่บอสจะเริ่มฟื้นฟูเลือดทีละ 25% (< 0 หมายถึงไม่ได้นับถอยหลัง)
    [Networked]
    public float BossResetCooldownRemaining { get; set; } = -1f;

    // สถานะว่าบอสกำลังค่อยๆ ฟื้นฟูเลือดทีละ 25% ของ MaxHP ทุก 3 วินาทีอยู่หรือไม่
    [Networked]
    public NetworkBool IsBossRegenerating { get; set; } = false;

    [Networked, OnChangedRender(nameof(OnStateChanged))]
    public NpcState State { get; set; }

    [Networked] public NetworkId TargetId { get; set; }
    [Networked] public Vector3 HomePosition { get; set; }
    // รัศมีโซนลาดตระเวนส่วนตัวของมอนสเตอร์ตัวนี้ (ซิงก์ผ่าน Network เพื่อให้ตรวจสอบและแสดงผลได้ตรงกันทุกเครื่อง)
    [Networked] public float PersonalPatrolRadius { get; set; } = 3.4f;
    // ลำดับโซนย่อยภายในแคมป์ (0..3) เพื่อแยกพื้นที่เดินของแต่ละตัวออกจากกันอย่างชัดเจน
    [Networked] public int PersonalZoneIndex { get; set; } = 0;
    [Networked] public int CampId { get; set; }
    [Networked, OnChangedRender(nameof(OnBossFlagChanged))]
    public NetworkBool IsBoss { get; set; }
    [Networked] public int ScaledLevel { get; set; } = 1;

    // ---- คุณสมบัติเปิดอ่านจากภายนอก (Public API) ----
    public bool IsSpawned { get; protected set; }
    public virtual bool IsLocalDummyFallback => false;
    /// <summary>จริงเมื่อ NetworkObject ถูก Spawn บน Fusion และพร้อมอ่าน [Networked] property อย่างปลอดภัย (false สำหรับ Local Fallback Dummy)</summary>
    public bool HasValidNetState => IsSpawned && Object != null && Object.IsValid && !IsLocalDummyFallback;
    public bool IsAlive => IsLocalDummyFallback || (HasValidNetState && State != NpcState.Dead && CurrentHealth > 0);
    // ตรวจสอบว่ามอนสเตอร์กำลังติดสถานะชะงักจาก Perfect Parry หรือไม่
    public bool IsStaggered => HasValidNetState && State == NpcState.Staggered;
    // ตรวจสอบว่า Prefab นี้ใช้โมเดล 3D จริงหรือไม่
    public bool HasRiggedModel => hasRiggedModel;
    // ตรวจสอบว่ากำลังใช้ NavMeshAgent นำทางอยู่ในฉากนี้หรือไม่
    public bool IsUsingNavMesh => _navAgent != null && _navAgent.enabled && _navAgent.isOnNavMesh;
    // ตรวจสอบว่ามอนสเตอร์รู้ตัวและกำลังต่อสู้อยู่หรือไม่ (ใช้เช็คเงื่อนไขลอบสังหาร)
    public bool IsAlerted => HasValidNetState && (State == NpcState.Chasing || State == NpcState.Attacking || State == NpcState.Staggered);
    public Collider BodyCollider { get; private set; }
    public float AggroRadius => aggroRadius;
    public float ChaseSpeed => chaseSpeed;
    public float PatrolSpeed => patrolSpeed;
    // รัศมีลาดตระเวนจริงที่ใช้ในปัจจุบัน (อ้างอิงจากโซนส่วนตัวของมอนสเตอร์ตัวนี้)
    public float PatrolRadius => (HasValidNetState && PersonalPatrolRadius > 0.25f) ? PersonalPatrolRadius : patrolRadius;
    // จุดศูนย์กลางโซนลาดตระเวนส่วนตัว (ใช้ทั้งเป็นจุดเดินลาดตระเวนและจุด Leash กลับบ้านของมอนสเตอร์ตัวนี้)
    public Vector3 PersonalZoneAnchor => HasValidNetState ? HomePosition : transform.position;
    public Vector3 CurrentPatrolWaypoint => _patrolPoint;
    public int ScaledMaxHealth => (HasValidNetState && NetworkMaxHealth > 0) ? NetworkMaxHealth : MaxHealth;
    public int ScaledAttackDamage => AttackDamage;
    public int ScaledDefense => Defense;
    // ค่าตัวคูณ Co-op ปัจจุบันของบอส (1.0x สำหรับ 1 คนที่ตีโดน, +1.0x ต่อผู้เล่นคนใหม่ที่ตีโดนเพิ่ม)
    public float CoopStatMultiplier => (HasValidNetState && IsBoss) ? Mathf.Max(1f, CoopPeakPlayerCount) : 1f;
    // จำนวนผู้เล่นไม่ซ้ำหน้าที่ตีโดนบอสจริงในรอบการต่อสู้ปัจจุบัน
    public int UniqueAttackerCount => IsSpawned ? Mathf.Max(_uniqueDamageDealers.Count, UniqueBossAttackerCount) : _uniqueDamageDealers.Count;
    // จำนวนผู้เล่นที่ร่วมตีบอสและยังมีชีวิตสู้ต่ออยู่ในลานบอส ณ ปัจจุบัน
    public int ActiveBossParticipantCount => IsBoss ? CountActiveBossParticipants() : 0;
    // ค่าคงที่เวลาคูลดาวน์และอัตราฟื้นฟูเลือดบอสหลังผู้เล่นทั้งหมดตายหรือออกจากการต่อสู้
    // (ปรับลดจาก 25%/3วิ ซึ่งรีหลักพัน เป็น 3%/3วิ และจำกัดเพดานไม่เกิน 220 HP/3วิ ต่อผู้เล่น เพื่อให้ผู้เล่นที่ตีหลักร้อยสู้ต่อได้อย่างยุติธรรม)
    public const float BossResetCooldownDuration = 10.0f;
    public const float BossRegenIntervalSeconds = 3.0f;
    public const float BossRegenFractionPerTick = 0.03f;
    public const int BossRegenMaxHealPerTickSolo = 220;

    /// <summary>คำนวณจำนวนเลือดที่บอสฟื้นฟูต่อ 1 รอบ (ทุก 3 วิ) หลังหมดคูลดาวน์ 10 วิ — นุ่มนวลและมีเพดานไม่รีหลักพัน</summary>
    public static int ComputeBossRegenHealPerTick(int maxHealth, int coopPeakPlayers = 1)
    {
        int safeMaxHp = Mathf.Max(1, maxHealth);
        int players = Mathf.Max(1, coopPeakPlayers);
        int pctHeal = Mathf.CeilToInt(safeMaxHp * BossRegenFractionPerTick);
        int cap = BossRegenMaxHealPerTickSolo * players;
        return Mathf.Clamp(pctHeal, 1, cap);
    }
    // ค่าพลังพื้นฐานที่ 1.0x ของบอสก่อนคูณ Co-op (สำหรับตรวจสอบและรีเซ็ตหลังจบการต่อสู้)
    public int BaseMaxHealth => _baseMaxHealth > 0 ? _baseMaxHealth : MaxHealth;
    public int BaseAttackDamage => _baseAttackDamage > 0 ? _baseAttackDamage : AttackDamage;
    public int BaseDefense => _baseDefense;
    // ข้อมูลท่าโจมตีที่บอสกำลังร่ายอยู่ (ใช้แสดง Cast Bar บน Top-Center Boss HUD)
    public string ActiveTelegraphName { get; private set; } = string.Empty;
    public float ActiveTelegraphEndTime { get; private set; } = -1f;
    public float ActiveTelegraphDuration { get; private set; } = 0f;
    public int ExperienceReward => experienceReward;
    public int CurrentAttackDamage => AttackDamage;

    public BossAttackPattern LastBossPattern { get; private set; }
    public int BossAttackExecutions { get; private set; }
    public int DistinctBossPatternsUsed => _usedPatterns.Count;
    public bool IsTelegraphing => _isTelegraphing;

    // โครงสร้างข้อมูลอันดับดาเมจผู้เล่นที่ซิงก์ข้ามเครื่องสำหรับแสดงผลบน Top-Center Boss HUD (Damage Meter)
    public struct BossDamageEntry
    {
        public int playerRawEncoded;
        public string playerName;
        public int damageDealt;
        public float damageShare;
        public bool isLocalPlayer;
    }

    // ตารางเก็บสถิติดาเมจสะสมของผู้เล่นแต่ละคน (ใช้คำนวณ Personal Loot & Damage-Weighted Drop Rate)
    public IReadOnlyDictionary<PlayerRef, float> DamageDealtMap => _damageDealtMap;
    // รายชื่ออันดับดาเมจของบอสที่ซิงก์ไปยังทุกเครื่องแล้ว (เรียงจากดาเมจมากไปน้อย)
    public IReadOnlyList<BossDamageEntry> SyncedBossDamageBoard => _syncedBossDamageBoard;

    public Transform LockPoint => _lockPoint != null ? _lockPoint : transform;
    public bool IsLockable => IsAlive;
    public string LockName
    {
        get
        {
            if (!HasValidNetState) return name;
            if (!IsBoss) return $"[Lv.{ScaledLevel}] {name}";
            string cleanBoss = string.IsNullOrWhiteSpace(name) || name == "Boss_SovereignGolem"
                ? "Sovereign Golem"
                : name.Replace("(Clone)", "").Replace("Enemy_", "").Replace("Boss_", "").Replace("_", " ").Trim();
            return $"[Lv.{ScaledLevel} BOSS] {cleanBoss}";
        }
    }

    // ---- ตัวแปรภายใน (Private State) ----
    private Transform _lockPoint;
    private GameObject _bossCrownRoot;
    private NavMeshAgent _navAgent;
    private MaterialPropertyBlock _mpb;
    private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
    private static readonly int ColorId = Shader.PropertyToID("_Color");

    // แคช Hash ของพารามิเตอร์ Animator สำหรับมอนสเตอร์และบอส Golem
    private static readonly int SpeedParam = Animator.StringToHash("Speed");
    private static readonly int IsMovingParam = Animator.StringToHash("IsMoving");
    private static readonly int IsDeadParam = Animator.StringToHash("IsDead");
    private static readonly int IsStaggeredParam = Animator.StringToHash("IsStaggered");
    private static readonly int HitTrigger = Animator.StringToHash("Hit");
    private static readonly int AttackTrigger = Animator.StringToHash("Attack");
    private static readonly int HeavyCleaveTrigger = Animator.StringToHash("HeavyCleave");
    private static readonly int ShockwaveSpinTrigger = Animator.StringToHash("ShockwaveSpin");
    private static readonly int DarkVolleyTrigger = Animator.StringToHash("DarkVolley");
    private static readonly int TelegraphTrigger = Animator.StringToHash("Telegraph");
    private static readonly int StaggerTrigger = Animator.StringToHash("Stagger");
    private static readonly int DieTrigger = Animator.StringToHash("Die");

    private bool _hasSpeedParam;
    private bool _hasIsMovingParam;
    private bool _hasIsDeadParam;
    private bool _hasIsStaggeredParam;
    private bool _hasHitParam;
    private bool _hasAttackParam;
    private bool _hasHeavyCleaveParam;
    private bool _hasShockwaveSpinParam;
    private bool _hasDarkVolleyParam;
    private bool _hasTelegraphParam;
    private bool _hasStaggerParam;
    private bool _hasDieParam;
    private bool _deathAnimPlayed;

    private float _nextAttackTime;
    private float _stateTimer;
    private float _staggerEndTime;
    // ป้องกันการสแปม RPC_ApplyParryStagger รัวๆ เพื่อขังบอส/มอนสเตอร์ให้อยู่ในสถานะ Stagger ตลอดเวลา
    private float _nextParryStaggerAllowedTime;
    // ป้องกันการสแปม Skill Stagger รัวๆ ในห้อง Co-op 4-10 คน (แยกคูลดาวน์จาก Parry)
    private float _nextSkillStaggerAllowedTime;
    // สถานะ Sundered (เกราะแตก +15% ดาเมจขาเข้า — รีเฟรชเวลาเท่านั้น ไม่ Stack % ทับซ้อน)
    private float _sunderedUntilTime = -100f;
    private float _localSunderFxUntil = -100f;
    // สถานะ Co-op Elemental Synergy (Aurelia Vanguard Mark + Elara Arcane Mark -> โบนัส Resonance Burst)
    private float _vanguardMarkedUntilTime = -100f;
    private float _arcaneMarkedUntilTime = -100f;
    private float _nextCoopResonanceAt = -100f;
    private readonly List<GameObject> _activeTelegraphObjects = new List<GameObject>(4);
    private readonly Dictionary<PlayerRef, float> _lastSkillDamageTime = new Dictionary<PlayerRef, float>();
    private readonly Dictionary<PlayerRef, float> _lastEmpoweredSkillTime = new Dictionary<PlayerRef, float>();

    public bool IsSundered => Time.time < _sunderedUntilTime || Time.time < _localSunderFxUntil;
    public float SunderedRemainingSeconds => Mathf.Max(0f, Mathf.Max(_sunderedUntilTime, _localSunderFxUntil) - Time.time);
    private float _patrolMoveElapsed;
    private float _deathTime;
    private bool _hasPatrolPoint;
    private Vector3 _patrolPoint;
    private Vector3 _lastWorldPos;
    private float _smoothedAnimSpeed;
    private bool _flashing;
    private bool _enemyInHitStop;
    private float _enemyHitStopEndRealtime = -1f;
    private Coroutine _hitRecoilRoutine;
    private bool _bossConfigured;
    // เก็บค่าโซนลาดตระเวนส่วนตัวที่ SandboxWorldSpawner กำหนดมาก่อน Spawned()
    private bool _hasConfiguredPersonalZone;
    private Vector3 _configuredZoneAnchor;
    private float _configuredPatrolRadius;
    private int _configuredZoneIndex;
    private bool _scalingApplied;
    private bool _isTelegraphing;
    // ค่าพลังพื้นฐานระดับ 1.0x (1 ผู้เล่น) ก่อนคูณตัวคูณ Co-op เพื่อป้องกันการคูณซ้ำซ้อน
    private int _baseMaxHealth;
    private int _baseAttackDamage;
    private int _baseDefense;
    // ชุดเก็บรายชื่อผู้เล่นไม่ซ้ำหน้าที่ตีโดนบอสจริงในรอบนี้ (ใช้สเกลพลังบอสแบบ On-Hit และตรวจว่ายังมีผู้ร่วมสู้รอดชีวิตอยู่หรือไม่)
    private readonly HashSet<PlayerRef> _uniqueDamageDealers = new HashSet<PlayerRef>();
    // ชุดผู้เล่นจำลองที่ยังมีชีวิตอยู่ในลานบอสสำหรับใช้ทดสอบ Co-op ใน Play Mode
    private readonly HashSet<PlayerRef> _simulatedAliveParticipants = new HashSet<PlayerRef>();
    // สถานะนับถอยหลัง 10 วินาที และตัวจับเวลาฟื้นเลือดทีละ 25% ทุก 3 วินาที
    private bool _bossResetPending;
    private float _bossRegenTickTimer;
    // ตัวแปรเสริมสำหรับจำลองจำนวนผู้เล่นเพิ่มเติมในลานบอสระหว่างการทดสอบอัตโนมัติ (ค่าปกติ = 0)
    private int _simulatedExtraBossPlayers;
    // ตัวหน่วงเวลาป้องกันการส่ง RequestStateAuthority ซ้ำถี่เกินไปเมื่อ Host เดิมหลุดออกจากห้อง
    private float _nextAuthorityRecoveryAt;
    // จำนวนครั้งที่มอนสเตอร์ตัวนี้โอนย้าย StateAuthority สำเร็จ (ใช้ตรวจสอบในการทดสอบ Host-Leave)
    public int AuthorityTakeoverCount { get; private set; }
    // เส้นขอบเขตวงกลมบนพื้นแสดงอาณาเขตโซนลาดตระเวนส่วนตัวของมอนสเตอร์ตัวนี้ (ใช้ URP Unlit LineRenderer)
    private LineRenderer _personalZoneRing;
    private Vector3 _lastRingAnchor;
    private float _lastRingRadius = -1f;
    // หลอดเลือดแบบ World-Space UI เหนือศีรษะสำหรับมอนสเตอร์ทั่วไป
    private EnemyWorldHealthBar _worldHealthBar;
    // คุณสมบัติตรวจสอบจากภายนอกว่าเส้นวงกลมโซนส่วนตัวและ World-Space HP Bar ถูกสร้างแล้ว
    public LineRenderer PersonalZoneRing => _personalZoneRing;
    public EnemyWorldHealthBar WorldHealthBar => _worldHealthBar;
    private int _bossPatternCycle;
    private bool _bossPhase2Triggered;
    public bool IsBossPhase2 => IsSpawned && Object != null && Object.IsValid && IsBoss && (_bossPhase2Triggered || (MaxHealth > 0 && CurrentHealth <= MaxHealth * 0.5f));
    private int _avoidSign;
    private float _avoidSignUntil;
    private Coroutine _bossAttackRoutine;
    private readonly HashSet<BossAttackPattern> _usedPatterns = new HashSet<BossAttackPattern>();
    private static readonly Collider[] s_overlapBuffer = new Collider[24];
    private static readonly RaycastHit[] s_castBuffer = new RaycastHit[16];
    private static readonly RaycastHit[] s_groundRayBuffer = new RaycastHit[8];
    private readonly Dictionary<PlayerRef, float> _lastDamageTime = new Dictionary<PlayerRef, float>();

    // ตารางบันทึกดาเมจที่ผู้เล่นแต่ละคนทำได้ในการต่อสู้กับมอนสเตอร์/บอสตัวนี้
    private readonly Dictionary<PlayerRef, float> _damageDealtMap = new Dictionary<PlayerRef, float>();
    // รายการอันดับดาเมจที่ซิงก์ไปยังทุกเครื่องแล้วสำหรับ BossHudUI
    private readonly List<BossDamageEntry> _syncedBossDamageBoard = new List<BossDamageEntry>(8);
    // ชื่อจำลองเสริมเฉพาะสำหรับทดสอบ Multi-player Damage Meter ใน Play Mode
    private readonly Dictionary<int, string> _simulatedNameOverrides = new Dictionary<int, string>();
    // ตัวคูณสายพันธุ์ของคลาสลูก (MonsterEnemyNPC) เพื่อคงค่าพลังที่ถูกต้องเมื่อบอสสเกล Co-op หรือ Reset กลับ 1x
    protected float _speciesHealthMultiplier = 1f;
    protected float _speciesDamageMultiplier = 1f;
    protected int _speciesDefenseBonus = 0;

    // ------------------------------------------------------------------ วงจรการทำงาน (Lifecycle)

    private void Awake()
    {
        BodyCollider = GetComponent<Collider>();
        if (bodyRenderer == null) bodyRenderer = GetComponentInChildren<Renderer>();
        if (animator == null) animator = GetComponentInChildren<Animator>();

        // ตรวจจับอัตโนมัติว่าใช้โมเดล 3D ที่มีโครงกระดูกจริงหรือไม่ (เช่น Boss Golem)
        if (!hasRiggedModel && GetComponentInChildren<SkinnedMeshRenderer>() != null)
            hasRiggedModel = true;

        if (animator != null)
        {
            animator.applyRootMotion = false;
            CacheAnimatorParameters();
        }

        _navAgent = GetComponent<NavMeshAgent>();
        if (_navAgent != null) _navAgent.enabled = false;

        _mpb = new MaterialPropertyBlock();

        Transform existingLp = transform.Find("LockPoint");
        if (existingLp != null)
        {
            _lockPoint = existingLp;
        }
        else
        {
            var lp = new GameObject("LockPoint").transform;
            lp.SetParent(transform, false);
            lp.localPosition = new Vector3(0f, hasRiggedModel ? riggedLockPointHeight : 0.6f, 0f);
            _lockPoint = lp;
        }
    }

    protected virtual bool ShouldCreateWorldHealthBar => !IsBoss;
    protected virtual bool ShouldCreatePersonalZoneRing => !IsBoss;

    /// <summary>
    /// ตรวจสอบและแคชพารามิเตอร์ที่มีอยู่จริงใน Animator Controller เพื่อป้องกัน Warning ตอนรัน
    /// </summary>
    private void CacheAnimatorParameters()
    {
        if (animator == null || animator.runtimeAnimatorController == null) return;
        foreach (var p in animator.parameters)
        {
            int h = p.nameHash;
            if (h == SpeedParam) _hasSpeedParam = true;
            else if (h == IsMovingParam) _hasIsMovingParam = true;
            else if (h == IsDeadParam) _hasIsDeadParam = true;
            else if (h == IsStaggeredParam) _hasIsStaggeredParam = true;
            else if (h == HitTrigger) _hasHitParam = true;
            else if (h == AttackTrigger) _hasAttackParam = true;
            else if (h == HeavyCleaveTrigger) _hasHeavyCleaveParam = true;
            else if (h == ShockwaveSpinTrigger) _hasShockwaveSpinParam = true;
            else if (h == DarkVolleyTrigger) _hasDarkVolleyParam = true;
            else if (h == TelegraphTrigger) _hasTelegraphParam = true;
            else if (h == StaggerTrigger) _hasStaggerParam = true;
            else if (h == DieTrigger) _hasDieParam = true;
        }
    }

    public override void Spawned()
    {
        IsSpawned = true;
        if (!All.Contains(this)) All.Add(this);
        _damageDealtMap.Clear();
        ClearDamageSyncThrottles();
        _deathAnimPlayed = false;
        _lastWorldPos = transform.position;
        _smoothedAnimSpeed = 0f;

        if (Object.HasStateAuthority)
        {
            // ใช้เลเวลคงที่ของโซนที่ SandboxWorldSpawner กำหนดมา (ไม่สเกลตามผู้เล่นเลเวลสูงสุดในห้อง)
            if (ScaledLevel < 1) ScaledLevel = ResolveFallbackZoneLevel();
            CoopPeakPlayerCount = 1;
            ActivePlayersInBossZone = 0;
            UniqueBossAttackerCount = 0;
            BossResetCooldownRemaining = -1f;
            IsBossRegenerating = false;
            _bossResetPending = false;
            _bossRegenTickTimer = 0f;
            _uniqueDamageDealers.Clear();
            _simulatedAliveParticipants.Clear();
            _simulatedExtraBossPlayers = 0;
            _bossPatternCycle = 0;
            _bossPhase2Triggered = false;
            ApplyZoneLevel(ScaledLevel);
            NetworkMaxHealth = MaxHealth;
            CurrentHealth = MaxHealth;

            // กำหนดจุดศูนย์กลางและรัศมีโซนลาดตระเวนส่วนตัวของมอนสเตอร์ตัวนี้ (ไม่ใช้จุดกลางแคมป์ร่วมกับตัวอื่น)
            HomePosition = _hasConfiguredPersonalZone ? _configuredZoneAnchor : transform.position;
            PersonalPatrolRadius = _hasConfiguredPersonalZone && _configuredPatrolRadius > 0.25f
                ? _configuredPatrolRadius
                : patrolRadius;
            PersonalZoneIndex = _hasConfiguredPersonalZone ? _configuredZoneIndex : 0;
            TargetId = default;

            // เชื่อมต่อ NavMeshAgent อัตโนมัติเฉพาะเมื่อฉากมีการ Bake NavMesh แล้วเท่านั้น
            TryInitNavMeshAgent();

            // ให้มอนสเตอร์แต่ละตัวเริ่มเดินลาดตระเวนทันทีแบบเหลื่อมเวลากันเล็กน้อย เพื่อไม่ให้ยืนนิ่งเป็นหุ่นปั้น
            _stateTimer = UnityEngine.Random.Range(0.15f, 0.85f);
            State = NpcState.Idle;
            Debug.Log($"[EnemyNPC] {name} Lv.{ScaledLevel} (Boss={IsBoss}, Rigged={hasRiggedModel}, NavMesh={IsUsingNavMesh}, Camp={CampId}, ZoneIdx={PersonalZoneIndex}, ZoneR={PersonalPatrolRadius:0.0}m) spawned at {HomePosition}. HP={CurrentHealth}/{MaxHealth}, ATK={AttackDamage}, DEF={Defense}.");
        }
        else
        {
            // เครื่อง Remote Proxy ต้องปิด NavMeshAgent เพื่อไม่ให้ชนกับการซิงก์ตำแหน่งของ NetworkTransform
            if (_navAgent != null) _navAgent.enabled = false;
            // หากตำแหน่งเริ่มต้นบนเครื่องลูกค้างอยู่ที่ (0,0,0) ในเขต SafeZone ก่อน NetworkTransform ซิงก์ ให้ย้ายไป HomePosition จริงทันที
            if (HomePosition.sqrMagnitude > 1f && SafeZone.IsPointInAnySafeZone(transform.position) && !SafeZone.IsPointInAnySafeZone(HomePosition))
                transform.position = HomePosition;
            ApplyZoneLevel(Mathf.Max(1, ScaledLevel));
            ApplyCoopStatsFromPeak();
        }

        RefreshVisuals();

        // สร้างหลอดเลือด World-Space UI และเส้นขอบเขตวงกลมบนพื้นสำหรับมอนสเตอร์ทั่วไป (บอสและหุ่นซ้อมไม่ใช้หลอดเลือดนี้)
        if (ShouldCreateWorldHealthBar)
            _worldHealthBar = EnemyWorldHealthBar.AttachTo(this);
        if (ShouldCreatePersonalZoneRing)
            EnsurePersonalZoneGroundRing();
    }

    /// <summary>
    /// สร้างหรืออัปเดตเส้นวงกลมขอบเขตบนพื้น (LineRenderer + URP Unlit Material) รอบจุดศูนย์กลางโซนลาดตระเวนส่วนตัวของมอนสเตอร์
    /// </summary>
    private void EnsurePersonalZoneGroundRing()
    {
        if (IsBoss || !IsSpawned) return;
        Vector3 anchor = PersonalZoneAnchor;
        float radius = Mathf.Max(1.0f, PatrolRadius);

        if (_personalZoneRing == null)
        {
            Color ringColor = ScaledLevel <= 10
                ? new Color(0.98f, 0.56f, 0.18f, 0.58f)   // สีส้มอำพันสำหรับโซน Starter (Tier 1: Lv.1–10)
                : new Color(0.95f, 0.24f, 0.22f, 0.65f);  // สีแดงส้มสำหรับโซน Mid-Field Frontier (Tier 2: Lv.11–22)

            Transform ringParent = SandboxWorldSpawner.Instance != null ? SandboxWorldSpawner.Instance.transform : null;
            _personalZoneRing = UrpMaterialHelper.CreateGroundCircleRing(
                ringParent,
                $"EnemyZoneRing_C{CampId}_Z{PersonalZoneIndex}",
                anchor,
                radius,
                lineWidth: 0.13f,
                color: ringColor,
                segments: 56,
                yHeight: 0.06f);
            _lastRingAnchor = anchor;
            _lastRingRadius = radius;
        }
        else if ((anchor - _lastRingAnchor).sqrMagnitude > 0.04f || Mathf.Abs(radius - _lastRingRadius) > 0.05f)
        {
            UrpMaterialHelper.UpdateGroundCircleRing(_personalZoneRing, anchor, radius, segments: 56, yHeight: 0.06f);
            _lastRingAnchor = anchor;
            _lastRingRadius = radius;
        }

        if (_personalZoneRing != null)
            _personalZoneRing.gameObject.SetActive(IsAlive);
    }

    /// <summary>
    /// ลบเส้นขอบเขตวงกลมบนพื้นเมื่อมอนสเตอร์ตายหรือถูก Despawn
    /// </summary>
    private void DestroyPersonalZoneGroundRing()
    {
        if (_personalZoneRing != null)
        {
            Destroy(_personalZoneRing.gameObject);
            _personalZoneRing = null;
        }
    }

    /// <summary>
    /// ตรวจสอบว่ามีพื้นที่ NavMesh ใต้ตัวมอนสเตอร์หรือไม่ หากมีจะเปิดใช้งาน NavMeshAgent แบบ Hybrid
    /// </summary>
    private void TryInitNavMeshAgent()
    {
        if (!useNavMeshWhenAvailable)
        {
            if (_navAgent != null) _navAgent.enabled = false;
            return;
        }

        if (NavMesh.SamplePosition(transform.position, out NavMeshHit hit, 3.0f, NavMesh.AllAreas))
        {
            if (_navAgent == null) _navAgent = gameObject.AddComponent<NavMeshAgent>();
            _navAgent.updateRotation = false;
            _navAgent.stoppingDistance = 0.25f;
            _navAgent.acceleration = 24f;
            _navAgent.angularSpeed = 360f;
            _navAgent.radius = IsBoss ? 1.0f : 0.45f;
            _navAgent.height = IsBoss ? 3.2f : 1.9f;
            _navAgent.obstacleAvoidanceType = ObstacleAvoidanceType.HighQualityObstacleAvoidance;
            _navAgent.enabled = true;
            _navAgent.Warp(hit.position);
        }
        else if (_navAgent != null)
        {
            _navAgent.enabled = false;
        }
    }

    private void StopNavAgent()
    {
        if (IsUsingNavMesh)
        {
            _navAgent.isStopped = true;
            if (_navAgent.hasPath) _navAgent.ResetPath();
        }
    }

    /// <summary>
    /// คืนค่าเลเวลพื้นฐานประจำโซนกรณีไม่ได้เกิดผ่าน SandboxWorldSpawner (มอนทั่วไป Lv.2, บอส Endgame Lv.25)
    /// ยกเลิกระบบสเกลตามผู้เล่นเลเวลสูงสุดในห้องเพื่อรองรับโครงสร้าง Central Server MMORPG
    /// </summary>
    private int ResolveFallbackZoneLevel()
    {
        return IsBoss ? 25 : 2;
    }

    private void OnBossFlagChanged()
    {
        if (IsSpawned && IsBoss)
        {
            ApplyBossConfiguration();
            RefreshVisuals();
        }
    }

    /// <summary>
    /// คำนวณค่าพลังฐาน (Base Stats 1.0x) ของบอสตามเลเวลโซน:
    ///   - Lv.20–30 (Normal/Heroic): คงสูตรเดิม 100% (Lv.22 = HP 2,160 / ATK 52, Lv.25 = HP 2,700 / ATK 58, Lv.30 = HP 3,600 / ATK 68)
    ///   - Lv.31–80 (Mythic+ Endgame): ใช้ Soft-Cap สอดคล้องกับ PlayerCombat เพื่อไม่ให้คูณซ้อนกับ x2.45 HP / x1.45 ATK จนกลายเป็นฟองน้ำ 160k HP หรือ One-shot
    /// </summary>
    public static void ComputeBossBaseStats(int zoneLevel, out int baseHp, out int baseAtk, out int baseDef, out int expReward)
    {
        int lvl = Mathf.Clamp(zoneLevel, 20, PlayerCombat.MaxLevel);
        int over20 = Mathf.Max(0, lvl - 20);
        int baseOver20 = Mathf.Min(over20, 10);
        int endgameOver30 = Mathf.Max(0, lvl - 30);
        baseHp = 1800 + baseOver20 * 180 + endgameOver30 * 40;
        baseAtk = 48 + baseOver20 * 2 + Mathf.RoundToInt(endgameOver30 * 0.50f);
        baseDef = 12 + (baseOver20 / 2) + (endgameOver30 / 5);
        expReward = 1100 + baseOver20 * 100 + endgameOver30 * 140;
    }

    /// <summary>
    /// คำนวณค่าพลังมอนสเตอร์ทั่วไปด้วยเส้นโค้งเรียบเนียน:
    ///   - Lv.1–30: คงสูตรเดิม 100% (Lv.1 HP 75/ATK 10, Lv.10 HP 277/ATK 23, Lv.20 HP 597/ATK 38)
    ///   - Lv.31–80: Soft-Cap เชิงเส้น ป้องกันพหุนามกำลังสองพุ่งเกินพลังผู้เล่น
    /// </summary>
    public static void ComputeNormalEnemyBaseStats(int zoneLevel, out int baseHp, out int baseAtk, out int baseDef, out int expReward)
    {
        int lvl = Mathf.Clamp(zoneLevel, 1, PlayerCombat.MaxLevel);
        int step = lvl - 1;
        int baseStep = Mathf.Min(step, 29);
        int endgameOver30 = Mathf.Max(0, lvl - 30);
        baseHp = 75 + baseStep * 18 + (baseStep * baseStep) / 2 + endgameOver30 * 22;
        baseAtk = 10 + Mathf.RoundToInt(baseStep * 1.45f) + Mathf.RoundToInt(endgameOver30 * 0.65f);
        baseDef = (baseStep / 2) + (endgameOver30 / 5);
        expReward = 50 + baseStep * 18 + endgameOver30 * 28;
    }

    /// <summary>
    /// ตัวคูณ Co-op สำหรับบอสแบบสมดุล MMORPG (ปรับตาม Uptime จริงของปาร์ตี้ 2–4 คนที่ต้องชุบเพื่อน/หลบ AoE/แชร์วง Soak):
    ///   - HP: คนที่ 1–4 เพิ่ม +70%/คน (1.00x..3.10x), คนที่ 5–8 เพิ่ม +45%/คน (3.55x..4.90x) — สนุกท้าทายไม่เป็นฟองน้ำ
    ///   - ATK: +10% ต่อคน เพดานสูงสุด 1.40x — ป้องกันบอส Mythic+ One-shot สายเวทย์เมื่อเล่น 5–8 คน
    ///   - DEF: +8% ต่อคน เพดานสูงสุด 1.30x — ให้เพื่อนเลเวลน้อยยังตีเข้าจริงและได้สิทธิ์เปิดกล่อง
    /// </summary>
    public static float ComputeCoopBossHealthMultiplier(int coopPlayerCount)
    {
        int extra = Mathf.Max(0, coopPlayerCount - 1);
        int tier1 = Mathf.Min(3, extra);
        int tier2 = Mathf.Max(0, extra - 3);
        return 1f + tier1 * 0.70f + tier2 * 0.45f;
    }

    public static float ComputeCoopBossAttackMultiplier(int coopPlayerCount)
        => Mathf.Min(1.40f, 1f + Mathf.Max(0, coopPlayerCount - 1) * 0.10f);

    public static float ComputeCoopBossDefenseMultiplier(int coopPlayerCount)
        => Mathf.Min(1.30f, 1f + Mathf.Max(0, coopPlayerCount - 1) * 0.08f);

    /// <summary>
    /// กำหนดค่าพลังของมอนสเตอร์และบอสตามเลเวลคงที่ประจำพื้นที่ (3-Tier Zone-Based Level สำหรับ Lv.1–30)
    /// พารามิเตอร์ preserveCurrentHealth ใช้เมื่อโอนย้าย StateAuthority เพื่อไม่ให้เลือดเดิมถูกรีเซ็ตกลับเต็ม 100%
    /// </summary>
    protected float _bossDifficultyHpMult = 1f;
    protected float _bossDifficultyDmgMult = 1f;
    protected float _bossDifficultyDefMult = 1f;
    protected float _bossCoopHpSoftenFactor = 1f;

    public void SetBossDifficultyMultipliers(float hpMult, float dmgMult, float coopSoftenFactor = -1f, float defMult = 1f)
    {
        _bossDifficultyHpMult = Mathf.Max(0.5f, hpMult);
        _bossDifficultyDmgMult = Mathf.Max(0.5f, dmgMult);
        _bossDifficultyDefMult = Mathf.Max(0.5f, defMult);
        if (coopSoftenFactor > 0f) _bossCoopHpSoftenFactor = Mathf.Clamp01(coopSoftenFactor);
    }

    private float ComputeEffectiveCoopBossHpMult(int coopCount)
    {
        float raw = ComputeCoopBossHealthMultiplier(coopCount);
        if (raw > 1f && _bossCoopHpSoftenFactor < 0.999f)
            return 1f + (raw - 1f) * _bossCoopHpSoftenFactor;
        return raw;
    }

    public void ApplyZoneLevel(int zoneLevel, bool preserveCurrentHealth = false, bool forceReapply = false)
    {
        zoneLevel = Mathf.Clamp(zoneLevel, 1, PlayerCombat.MaxLevel);
        if (_scalingApplied && ScaledLevel == zoneLevel && !preserveCurrentHealth && !forceReapply) return;
        _scalingApplied = true;
        if (Object != null && Object.IsValid && Object.HasStateAuthority)
            ScaledLevel = zoneLevel;

        if (IsBoss)
        {
            ApplyBossVisualAndCore();
            ComputeBossBaseStats(zoneLevel, out _baseMaxHealth, out _baseAttackDamage, out _baseDefense, out experienceReward);
            maxDamagePerHit = 2500;
        }
        else
        {
            ComputeNormalEnemyBaseStats(zoneLevel, out _baseMaxHealth, out _baseAttackDamage, out _baseDefense, out experienceReward);
            maxDamagePerHit = 1600;
        }

        int coopCount = (IsBoss && IsSpawned) ? Mathf.Max(1, CoopPeakPlayerCount) : 1;
        MaxHealth = IsBoss
            ? Mathf.Max(20, Mathf.RoundToInt(_baseMaxHealth * _speciesHealthMultiplier * ComputeEffectiveCoopBossHpMult(coopCount) * _bossDifficultyHpMult))
            : Mathf.Max(20, Mathf.RoundToInt(_baseMaxHealth * _speciesHealthMultiplier));
        AttackDamage = IsBoss
            ? Mathf.Max(2, Mathf.RoundToInt(_baseAttackDamage * _speciesDamageMultiplier * ComputeCoopBossAttackMultiplier(coopCount) * _bossDifficultyDmgMult))
            : Mathf.Max(2, Mathf.RoundToInt(_baseAttackDamage * _speciesDamageMultiplier));
        Defense = IsBoss
            ? Mathf.Max(0, Mathf.RoundToInt((Mathf.RoundToInt(_baseDefense * ComputeCoopBossDefenseMultiplier(coopCount)) + _speciesDefenseBonus) * _bossDifficultyDefMult))
            : Mathf.Max(0, _baseDefense + _speciesDefenseBonus);

        if (Object != null && Object.IsValid && Object.HasStateAuthority)
            NetworkMaxHealth = MaxHealth;

        if (!preserveCurrentHealth && IsSpawned && State != NpcState.Dead && CurrentHealth > 0)
            CurrentHealth = MaxHealth;
    }

    /// <summary>
    /// อัปเดตค่าพลังบอสตามตัวคูณ CoopPeakPlayerCount บนทุกเครื่อง (ซิงก์ทั้ง Host และ Remote Clients)
    /// </summary>
    private void OnCoopScaleChanged()
    {
        if (!IsSpawned || !IsBoss) return;
        ApplyCoopStatsFromPeak();
    }

    private void ApplyCoopStatsFromPeak()
    {
        if (!IsBoss) return;
        if (_baseMaxHealth <= 0)
        {
            int lvl = Mathf.Clamp(ScaledLevel > 0 ? ScaledLevel : 25, 20, PlayerCombat.MaxLevel);
            ComputeBossBaseStats(lvl, out _baseMaxHealth, out _baseAttackDamage, out _baseDefense, out experienceReward);
        }

        int coopCount = Mathf.Max(1, CoopPeakPlayerCount);
        MaxHealth = Mathf.Max(20, Mathf.RoundToInt(_baseMaxHealth * _speciesHealthMultiplier * ComputeEffectiveCoopBossHpMult(coopCount) * _bossDifficultyHpMult));
        AttackDamage = Mathf.Max(2, Mathf.RoundToInt(_baseAttackDamage * _speciesDamageMultiplier * ComputeCoopBossAttackMultiplier(coopCount) * _bossDifficultyDmgMult));
        Defense = Mathf.Max(0, Mathf.RoundToInt((Mathf.RoundToInt(_baseDefense * ComputeCoopBossDefenseMultiplier(coopCount)) + _speciesDefenseBonus) * _bossDifficultyDefMult));
    }

    /// <summary>
    /// ลงทะเบียนผู้เล่นที่โจมตีโดนบอสจริง (On-Hit Scaling):
    ///   - สเกลพลังบอสเฉพาะเมื่อมีผู้เล่นคนใหม่ตีโดนบอสจริง (1 คน = 1x, 2 คน = 2x, 3 คน = 3x, 4 คน = 4x)
    ///     ไม่สเกลจากการแค่เดินเข้ามาในลานบอส
    ///   - ยกเลิกการนับถอยหลัง 10 วินาทีและการฟื้นฟูเลือดบอสทันทีเมื่อถูกตีซ้ำระหว่างพักฟื้น
    /// </summary>
    private void RegisterBossAttackerOnHit(PlayerRef attackerRef)
    {
        if (!IsBoss || !Object.HasStateAuthority || attackerRef == PlayerRef.None) return;

        // หากบอสกำลังนับถอยหลัง 10 วินาที หรือกำลังค่อยๆ ฟื้นเลือดทีละ 25% ให้หยุดทันทีและคงเลือดปัจจุบันไว้
        if (_bossResetPending || BossResetCooldownRemaining >= 0f || IsBossRegenerating)
        {
            CancelBossResetAndRegen($"interrupted by hit from {attackerRef}");
        }

        bool isNewAttacker = _uniqueDamageDealers.Add(attackerRef);
        UniqueBossAttackerCount = _uniqueDamageDealers.Count;

        if (isNewAttacker)
        {
            int desiredMult = Mathf.Max(1, _uniqueDamageDealers.Count);
            if (desiredMult > CoopPeakPlayerCount)
            {
                ScaleBossUpToMultiplier(desiredMult, _uniqueDamageDealers.Count);
            }
        }
    }

    /// <summary>
    /// ยกเลิกสถานะคูลดาวน์ 10 วินาทีและการฟื้นฟูเลือดแบบค่อยเป็นค่อยไปของบอสทันทีโดยไม่รีเซ็ตเลือดหรือตัวคูณ Co-op
    /// </summary>
    private void CancelBossResetAndRegen(string reason)
    {
        bool wasActive = _bossResetPending || BossResetCooldownRemaining >= 0f || IsBossRegenerating;
        _bossResetPending = false;
        _bossRegenTickTimer = 0f;
        if (Object != null && Object.IsValid && Object.HasStateAuthority)
        {
            BossResetCooldownRemaining = -1f;
            IsBossRegenerating = false;
        }
        if (wasActive)
        {
            Debug.Log($"[EnemyNPC] BOSS RESET/REGEN CANCELLED ({reason}) -> Combat resumed at HP={CurrentHealth}/{MaxHealth} ({CoopPeakPlayerCount}x).");
        }
    }

    /// <summary>
    /// คืนค่าจุดศูนย์กลางและรัศมีของลานบอส (รองรับทั้ง SandboxWorldSpawner เดิม และ MonsterSpawnZone บนแผนที่ใหม่ FinalTestv1)
    /// </summary>
    protected void ResolveBossArenaBounds(out Vector3 arenaCenter, out float arenaRadius)
    {
        if (SandboxWorldSpawner.Instance != null)
        {
            arenaCenter = SandboxWorldSpawner.Instance.BossArenaCenter;
            arenaRadius = SandboxWorldSpawner.Instance.BossArenaProximityRadius;
            return;
        }

        // ค้นหา MonsterSpawnZone ที่เป็นโซนบอสใกล้ตัวบอสที่สุด (เพื่อรองรับลานบอสขนาดใหญ่เช่น Corrupted Altar รัศมี 65m)
        MonsterSpawnZone bestZone = null;
        float bestDist = float.MaxValue;
        for (int i = 0; i < MonsterSpawnZone.All.Count; i++)
        {
            MonsterSpawnZone z = MonsterSpawnZone.All[i];
            if (z == null || !z.isActiveAndEnabled || !z.IsBossZone) continue;
            float d = PlanarDistance(HomePosition, z.transform.position);
            if (d < bestDist)
            {
                bestDist = d;
                bestZone = z;
            }
        }

        if (bestZone != null && bestDist <= Mathf.Max(80f, bestZone.TerritoryRadius + 25f))
        {
            arenaCenter = bestZone.transform.position;
            arenaRadius = Mathf.Max(24f, bestZone.TerritoryRadius);
            return;
        }

        arenaCenter = HomePosition;
        arenaRadius = 65f;
    }

    /// <summary>
    /// ตรวจสอบว่าผู้เล่นที่ระบุยังมีชีวิตและอยู่ในระยะการต่อสู้ของลานบอสหรือไม่
    /// </summary>
    private bool IsPlayerActiveBossCombatant(PlayerRef pRef, out PlayerCombat resolvedPlayer)
    {
        resolvedPlayer = null;
        if (pRef == PlayerRef.None) return false;

        // รองรับผู้เล่นจำลองที่ยังมีชีวิตสำหรับการทดสอบ Co-op ใน Play Mode
        if (_simulatedAliveParticipants.Contains(pRef))
            return true;

        PlayerCombat p = FindPlayerBySource(pRef);
        if (p == null || !p.IsSpawned || p.IsDead) return false;
        if (SafeZone.IsPlayerInAnySafeZone(p)) return false;

        ResolveBossArenaBounds(out Vector3 arenaCenter, out float arenaRadius);
        float combatLimit = Mathf.Max(leashRadius, arenaRadius + 4.0f);

        if (PlanarDistance(p.transform.position, arenaCenter) > combatLimit)
            return false;

        resolvedPlayer = p;
        return true;
    }

    /// <summary>
    /// นับจำนวนผู้เล่นที่เคยทำดาเมจใส่บอสและยังคงมีชีวิตสู้ต่ออยู่ในลานบอส
    /// </summary>
    public int CountActiveBossParticipants()
    {
        if (!IsBoss) return 0;
        int count = 0;
        foreach (PlayerRef pRef in _uniqueDamageDealers)
        {
            if (IsPlayerActiveBossCombatant(pRef, out _))
                count++;
        }
        return count;
    }

    /// <summary>
    /// สลับเป้าหมายบอสไปยังผู้เล่นร่วมสู้คนถัดไปที่ยังมีชีวิตอยู่ในลานบอส (แก้บัค Player 1 ตายแล้วบอสรีเซ็ตเลือดทั้งที่ Player 2 ยังสู้ต่ออยู่)
    /// คืนค่า true หากยังมีผู้ร่วมสู้เหลืออยู่ (ไม่ให้บอสหลุดจากโหมดต่อสู้หรือรีเซ็ตเลือด)
    /// </summary>
    private bool TrySwitchBossToNextLivingParticipant(out PlayerCombat nextTarget)
    {
        nextTarget = null;
        if (!IsBoss) return false;

        float bestScore = float.NegativeInfinity;
        bool anySimulatedAlive = false;

        foreach (PlayerRef pRef in _uniqueDamageDealers)
        {
            if (!IsPlayerActiveBossCombatant(pRef, out PlayerCombat candidate)) continue;
            if (candidate == null)
            {
                anySimulatedAlive = true;
                continue;
            }

            // ให้ความสำคัญกับผู้ร่วมสู้ที่ทำดาเมจสูงและอยู่ใกล้ตัวบอส
            float dealt = _damageDealtMap.TryGetValue(pRef, out float d) ? d : 0f;
            float dist = PlanarDistance(transform.position, candidate.transform.position);
            float score = dealt - dist * 8f;
            if (score > bestScore)
            {
                bestScore = score;
                nextTarget = candidate;
            }
        }

        if (nextTarget != null)
        {
            SetTarget(nextTarget);
            return true;
        }

        if (anySimulatedAlive)
        {
            // ยังมีผู้เล่นจำลองในชุดผู้ร่วมสู้ที่ยังมีชีวิตอยู่ -> คงสถานะต่อสู้ไว้ ห้ามรีเซ็ตเลือดบอส
            TargetId = default;
            return true;
        }

        // กรณียังไม่มีผู้ทำดาเมจเลย (บอสไล่ตามจากการมองเห็นก่อนโดนตี) ให้ตรวจผู้เล่นที่ยังมีชีวิตในลานบอส
        if (_uniqueDamageDealers.Count == 0)
        {
            ResolveBossArenaBounds(out Vector3 arenaCenter, out float arenaRadius);
            float nearestDist = float.MaxValue;
            for (int i = 0; i < PlayerCombat.All.Count; i++)
            {
                var p = PlayerCombat.All[i];
                if (p == null || !p.IsSpawned || p.IsDead || SafeZone.IsPlayerInAnySafeZone(p)) continue;
                if (PlanarDistance(p.transform.position, arenaCenter) > arenaRadius) continue;
                float d = PlanarDistance(transform.position, p.transform.position);
                if (d < nearestDist)
                {
                    nearestDist = d;
                    nextTarget = p;
                }
            }
            if (nextTarget != null)
            {
                SetTarget(nextTarget);
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// ประมวลผลระบบ Co-op และการฟื้นฟูเลือดแบบหน่วงเวลาของบอสฝั่ง State Authority ทุก Tick:
    ///   - ไม่สเกลพลังบอสจากการแค่เดินเข้าโซน (สเกลเฉพาะตอนโดนตีผ่าน RegisterBossAttackerOnHit เท่านั้น)
    ///   - หากยังมีผู้ร่วมตีบอสรอดชีวิตอย่างน้อย 1 คน จะไม่รีเซ็ตและไม่ฟื้นฟูเลือดเด็ดขาด
    ///   - หากผู้ร่วมสู้ทุกคนตายหรือออกจากลานครบ (0 คน):
    ///       1. รอคูลดาวน์ 10.0 วินาที (คงเลือดปัจจุบันไว้ ไม่เด้งเต็มทันที)
    ///       2. หลังครบ 10 วินาที ค่อยๆ ฟื้นฟูเลือดทีละ 1/4 (25% ของ MaxHP) ทุก 3.0 วินาที
    ///       3. หากถูกตีระหว่างรอ 10 วิหรือระหว่างฟื้นเลือด จะยกเลิกการฟื้นทันทีและสู้ต่อจากเลือดปัจจุบัน
    ///       4. เมื่อฟื้นจนครบ 100% โดยไม่ถูกรบกวน จึงรีเซ็ตสเกลกลับ 1.0x และล้างรายชื่อผู้โจมตี
    /// </summary>
    private void TickBossCombatAndRegen(float dt)
    {
        if (!IsBoss || !IsAlive || !Object.HasStateAuthority) return;

        // อัปเดตจำนวนผู้เล่นในลานเพื่อแสดงผล (ไม่ใช้ทริกเกอร์สเกลพลังบอสแล้ว)
        ActivePlayersInBossZone = CountLivingPlayersInBossZone();

        int activeParticipants = CountActiveBossParticipants();
        if (activeParticipants > 0)
        {
            if (_bossResetPending || BossResetCooldownRemaining >= 0f || IsBossRegenerating)
            {
                CancelBossResetAndRegen("active combat participant still alive");
            }
            return;
        }

        // ไม่มีผู้ร่วมตีบอสที่ยังมีชีวิตเหลืออยู่ (0 active participants)
        bool needsRecovery = CurrentHealth < MaxHealth || CoopPeakPlayerCount > 1 || _uniqueDamageDealers.Count > 0 || _damageDealtMap.Count > 0;
        if (!needsRecovery)
        {
            _bossResetPending = false;
            _bossRegenTickTimer = 0f;
            BossResetCooldownRemaining = -1f;
            IsBossRegenerating = false;
            return;
        }

        // หากบอสยังค้างอยู่ในสถานะไล่ล่าหรือโจมตีแต่ไม่มีผู้ร่วมสู้เหลือแล้ว ให้สั่งเดินกลับจุดเกิด (โดยไม่รีเซ็ตเลือดทันที!)
        if (State == NpcState.Chasing || State == NpcState.Attacking)
        {
            PlayerCombat currentTarget = ResolveTarget();
            bool hasNonParticipantInRange = _uniqueDamageDealers.Count == 0 &&
                                            currentTarget != null && !currentTarget.IsDead &&
                                            !SafeZone.IsPlayerInAnySafeZone(currentTarget);
            if (!hasNonParticipantInRange)
            {
                BeginReturn("all boss participants dead or disengaged");
            }
        }

        // เริ่มนับคูลดาวน์ 10 วินาทีหลังผู้เล่นทั้งหมดตาย/ออกจากการต่อสู้
        if (!_bossResetPending)
        {
            _bossResetPending = true;
            BossResetCooldownRemaining = BossResetCooldownDuration;
            IsBossRegenerating = false;
            _bossRegenTickTimer = 0f;
            Debug.Log($"[EnemyNPC] BOSS WIPE/DISENGAGE -> Starting {BossResetCooldownDuration:0.0}s reset cooldown at HP={CurrentHealth}/{MaxHealth} ({CoopPeakPlayerCount}x).");
            return;
        }

        // ระยะที่ 1: นับถอยหลัง 10 วินาที (คงเลือดและตัวคูณไว้คงที่)
        if (BossResetCooldownRemaining > 0f)
        {
            BossResetCooldownRemaining = Mathf.Max(0f, BossResetCooldownRemaining - dt);
            if (BossResetCooldownRemaining <= 0f)
            {
                if (CurrentHealth >= MaxHealth)
                {
                    ResetBossCoopScalingToBaseline("10s reset cooldown elapsed at full HP");
                }
                else
                {
                    IsBossRegenerating = true;
                    _bossRegenTickTimer = BossRegenIntervalSeconds;
                    int previewHeal = ComputeBossRegenHealPerTick(MaxHealth, CoopPeakPlayerCount);
                    Debug.Log($"[EnemyNPC] BOSS 10s cooldown finished -> Starting gentle regen (+{previewHeal} HP / {BossRegenIntervalSeconds:0.0}s) from {CurrentHealth}/{MaxHealth}.");
                }
            }
            return;
        }

        // ระยะที่ 2: ฟื้นฟูเลือดอย่างนุ่มนวล (3% ของ MaxHP สูงสุดไม่เกิน 220 HP/คน ทุก 3.0 วินาที) จนกว่าจะเต็ม 100%
        if (IsBossRegenerating)
        {
            _bossRegenTickTimer -= dt;
            if (_bossRegenTickTimer <= 0f)
            {
                _bossRegenTickTimer += BossRegenIntervalSeconds;
                int healAmount = ComputeBossRegenHealPerTick(MaxHealth, CoopPeakPlayerCount);
                int before = CurrentHealth;
                CurrentHealth = Mathf.Min(MaxHealth, CurrentHealth + healAmount);
                Debug.Log($"[EnemyNPC] BOSS GENTLE REGEN (+{healAmount} HP): {before} -> {CurrentHealth}/{MaxHealth}.");

                if (CurrentHealth >= MaxHealth)
                {
                    ResetBossCoopScalingToBaseline("gradual regeneration reached 100% HP undisturbed");
                }
            }
        }
    }

    /// <summary>
    /// นับจำนวนผู้เล่นที่ยังมีชีวิตและยืนอยู่ภายในรัศมีลานบอส (ใช้แสดงผลเท่านั้น ไม่ใช้ทริกเกอร์สเกลพลังบอส)
    /// </summary>
    public int CountLivingPlayersInBossZone()
    {
        ResolveBossArenaBounds(out Vector3 arenaCenter, out float arenaRadius);

        int count = 0;
        for (int i = 0; i < PlayerCombat.All.Count; i++)
        {
            var p = PlayerCombat.All[i];
            if (p == null || !p.IsSpawned || p.IsDead) continue;
            if (SafeZone.IsPlayerInAnySafeZone(p)) continue;
            if (PlanarDistance(p.transform.position, arenaCenter) <= arenaRadius)
                count++;
        }
        return Mathf.Max(0, count + _simulatedExtraBossPlayers);
    }

    /// <summary>
    /// ขยายค่าพลังบอสขึ้นเป็นตัวคูณใหม่ (newMultiplier เท่า) โดยคงสัดส่วน % พลังชีวิตปัจจุบันไว้เท่าเดิม
    /// </summary>
    private void ScaleBossUpToMultiplier(int newMultiplier, int uniqueAttackerCount)
    {
        if (!IsBoss || !Object.HasStateAuthority) return;
        newMultiplier = Mathf.Max(1, newMultiplier);
        if (newMultiplier <= CoopPeakPlayerCount) return;

        if (_baseMaxHealth <= 0)
        {
            int lvl = Mathf.Clamp(ScaledLevel > 0 ? ScaledLevel : 25, 20, PlayerCombat.MaxLevel);
            ComputeBossBaseStats(lvl, out _baseMaxHealth, out _baseAttackDamage, out _baseDefense, out experienceReward);
        }

        float prevMax = Mathf.Max(1, MaxHealth);
        float hpFraction = Mathf.Clamp01(CurrentHealth / prevMax);

        CoopPeakPlayerCount = newMultiplier;
        MaxHealth = Mathf.Max(20, Mathf.RoundToInt(_baseMaxHealth * _speciesHealthMultiplier * ComputeEffectiveCoopBossHpMult(newMultiplier) * _bossDifficultyHpMult));
        NetworkMaxHealth = MaxHealth;
        AttackDamage = Mathf.Max(2, Mathf.RoundToInt(_baseAttackDamage * _speciesDamageMultiplier * ComputeCoopBossAttackMultiplier(newMultiplier) * _bossDifficultyDmgMult));
        Defense = Mathf.Max(0, Mathf.RoundToInt((Mathf.RoundToInt(_baseDefense * ComputeCoopBossDefenseMultiplier(newMultiplier)) + _speciesDefenseBonus) * _bossDifficultyDefMult));
        CurrentHealth = Mathf.Clamp(Mathf.RoundToInt(MaxHealth * hpFraction), 1, MaxHealth);
        OnBossCoopScaleUpdated(newMultiplier);

        Debug.Log($"[EnemyNPC] BOSS ON-HIT CO-OP SCALING UP -> {newMultiplier}x (UniqueAttackers={uniqueAttackerCount}): HP={CurrentHealth}/{MaxHealth} ({hpFraction * 100f:0}%), ATK={AttackDamage}, DEF={Defense}.");
    }

    /// <summary>Hook ให้คลาสลูก (MonsterEnemyNPC) สเกลค่า BossPoiseMax ตามจำนวนผู้เล่นแบบ On-Hit และตอน Reset</summary>
    protected virtual void OnBossCoopScaleUpdated(int newCoopPeakCount) { }

    /// <summary>
    /// รีเซ็ตค่าพลังและตัวคูณ Co-op ของบอสกลับสู่ระดับพื้นฐาน 1.0x (เรียกเฉพาะเมื่อฟื้นเลือดครบ 100% โดยไม่ถูกรบกวนหรือเกิดใหม่)
    /// </summary>
    public void ResetBossCoopScalingToBaseline(string reason)
    {
        if (!IsBoss || !Object.HasStateAuthority) return;
        if (_baseMaxHealth <= 0)
        {
            int lvl = Mathf.Clamp(ScaledLevel > 0 ? ScaledLevel : 25, 20, PlayerCombat.MaxLevel);
            ComputeBossBaseStats(lvl, out _baseMaxHealth, out _baseAttackDamage, out _baseDefense, out experienceReward);
        }

        CoopPeakPlayerCount = 1;
        UniqueBossAttackerCount = 0;
        BossResetCooldownRemaining = -1f;
        IsBossRegenerating = false;
        _bossResetPending = false;
        _bossRegenTickTimer = 0f;
        _bossPhase2Triggered = false;
        MaxHealth = Mathf.Max(20, Mathf.RoundToInt(_baseMaxHealth * _speciesHealthMultiplier * _bossDifficultyHpMult));
        NetworkMaxHealth = MaxHealth;
        AttackDamage = Mathf.Max(2, Mathf.RoundToInt(_baseAttackDamage * _speciesDamageMultiplier * _bossDifficultyDmgMult));
        Defense = Mathf.Max(0, Mathf.RoundToInt((_baseDefense + _speciesDefenseBonus) * _bossDifficultyDefMult));
        CurrentHealth = MaxHealth;
        OnBossCoopScaleUpdated(1);
        _uniqueDamageDealers.Clear();
        _simulatedAliveParticipants.Clear();
        _damageDealtMap.Clear();
        ClearDamageSyncThrottles();
        _syncedBossDamageBoard.Clear();
        _simulatedNameOverrides.Clear();
        if (IsSpawned && Object != null && Object.IsValid && Object.HasStateAuthority)
            RPC_SyncBossDamageBoard(default, default);
        Debug.Log($"[EnemyNPC] BOSS CO-OP RESET -> 1x baseline ({reason}): HP={CurrentHealth}/{MaxHealth}, ATK={AttackDamage}, DEF={Defense}.");
    }

    /// <summary>
    /// ตัวช่วยทดสอบสำหรับ Play Mode: จำลองจำนวนผู้เล่นเพิ่มเติมที่เดินเข้ามาในลานบอสโดยยังไม่ตีบอส (เพื่อยืนยันว่าไม่สเกลเมื่อแค่เดินเข้าโซน)
    /// </summary>
    public void SetSimulatedExtraBossPlayersForTest(int extraPlayers)
    {
        if (!IsBoss || !Object.HasStateAuthority) return;
        _simulatedExtraBossPlayers = Mathf.Max(0, extraPlayers);
        ActivePlayersInBossZone = CountLivingPlayersInBossZone();
    }

    /// <summary>
    /// ตัวช่วยทดสอบสำหรับ Play Mode: จำลองการโจมตีบอสจากผู้เล่นหลายคนที่ระบุ PlayerRef พร้อมกำหนดสถานะมีชีวิตอยู่ในลานบอส
    /// ผ่านขั้นตอน RegisterBossAttackerOnHit + คำนวณดาเมจจริงทุกบรรทัดเหมือนการเล่น Co-op จริง
    /// </summary>
    public void SimulateBossHitForTest(PlayerRef simulatedAttacker, string displayName, int rawDamage, bool aliveInArena = true)
    {
        if (!IsBoss || !IsSpawned || !Object.HasStateAuthority || !IsAlive || simulatedAttacker == PlayerRef.None) return;
        if (!string.IsNullOrEmpty(displayName))
            _simulatedNameOverrides[simulatedAttacker.RawEncoded] = displayName;
        if (aliveInArena)
            _simulatedAliveParticipants.Add(simulatedAttacker);
        else
            _simulatedAliveParticipants.Remove(simulatedAttacker);

        // 1. ลงทะเบียน On-Hit Scaling และยกเลิก Reset/Regen ทันทีหากกำลังฟื้นเลือดอยู่
        RegisterBossAttackerOnHit(simulatedAttacker);

        // 2. คำนวณและหักเลือดตาม Defense ปัจจุบันหลังสเกล
        int raw = Mathf.Clamp(rawDamage, 1, maxDamagePerHit);
        int applied = Defense > 0 ? Mathf.Max(1, raw - Defense) : raw;
        RecordPlayerDamage(simulatedAttacker, applied);
        CurrentHealth = Mathf.Max(1, CurrentHealth - applied);
        if (State == NpcState.Returning || State == NpcState.Idle || State == NpcState.Patrol)
            ChangeState(NpcState.Chasing, "simulated co-op boss hit");
    }

    /// <summary>
    /// ตัวช่วยทดสอบสำหรับ Play Mode: อัปเดตสถานะว่าผู้เล่นจำลองยังมีชีวิตอยู่ในลานบอสหรือไม่ (ใช้จำลอง P1 ตาย / P2 ตาย)
    /// </summary>
    public void SetSimulatedBossParticipantAliveForTest(PlayerRef simulatedAttacker, bool aliveInArena)
    {
        if (!IsBoss || !Object.HasStateAuthority || simulatedAttacker == PlayerRef.None) return;
        if (aliveInArena)
            _simulatedAliveParticipants.Add(simulatedAttacker);
        else
            _simulatedAliveParticipants.Remove(simulatedAttacker);
    }

    /// <summary>
    /// ตัวช่วยทดสอบสำหรับ Play Mode: เดินเวลาของระบบ Boss Reset Cooldown (10s) และ Gradual Regen (+25% ทุก 3s) แบบแม่นยำทีละขั้น
    /// </summary>
    public void AdvanceBossCombatRegenForTest(float totalSeconds, float step = 0.25f)
    {
        if (!IsBoss || !Object.HasStateAuthority) return;
        float remaining = Mathf.Max(0f, totalSeconds);
        float dt = Mathf.Clamp(step, 0.05f, 1.0f);
        while (remaining > 0.0001f)
        {
            float slice = Mathf.Min(dt, remaining);
            TickBossCombatAndRegen(slice);
            remaining -= slice;
        }
    }

    /// <summary>
    /// เมธอดเดิมสำหรับความเข้ากันได้ย้อนหลัง (ส่งต่อให้ ApplyZoneLevel โดยตรง)
    /// </summary>
    public void ApplyDynamicScaling(int targetLevel)
    {
        ApplyZoneLevel(targetLevel);
    }

    /// <summary>
    /// กำหนดจุดศูนย์กลางและรัศมีโซนลาดตระเวนส่วนตัว (Individual Patrol Zone) ให้กับมอนสเตอร์แต่ละตัวแยกกัน
    /// เพื่อไม่ให้มอนสเตอร์ในแคมป์เดียวกันเดินกระจุกรวมกัน โดยยังคงสังกัด CampId เดิมสำหรับหีบสมบัติและการเกิดใหม่
    /// </summary>
    public void ConfigurePersonalPatrolZone(Vector3 anchorPosition, float personalRadius, int zoneIndex = 0)
    {
        float clampedRadius = Mathf.Clamp(personalRadius, 1.5f, 8.0f);
        patrolRadius = clampedRadius;
        _hasConfiguredPersonalZone = true;
        _configuredZoneAnchor = anchorPosition;
        _configuredPatrolRadius = clampedRadius;
        _configuredZoneIndex = zoneIndex;

        if (Object != null && Object.IsValid && Object.HasStateAuthority)
        {
            HomePosition = anchorPosition;
            PersonalPatrolRadius = clampedRadius;
            PersonalZoneIndex = zoneIndex;
        }
    }

    public void ApplyBossConfiguration()
    {
        ApplyBossVisualAndCore();
        int bossLvl = Mathf.Clamp(ScaledLevel >= 20 ? ScaledLevel : 25, 20, PlayerCombat.MaxLevel);
        ApplyZoneLevel(bossLvl);
    }

    private void ApplyBossVisualAndCore()
    {
        if (_bossConfigured) return;
        _bossConfigured = true;

        gameObject.name = "Boss_SovereignGolem";
        AttackCooldown = 1.75f;
        AttackRange = 3.2f;
        aggroRadius = 11.5f;
        leashRadius = 21.0f;
        patrolRadius = 4.2f;
        chaseSpeed = 3.4f;
        returnSpeed = 4.5f;
        maxHitDistance = 7.5f;

        transform.localScale = hasRiggedModel ? transform.localScale : new Vector3(2.2f, 2.3f, 2.2f);
        if (_lockPoint != null) _lockPoint.localPosition = new Vector3(0f, hasRiggedModel ? riggedLockPointHeight : 0.85f, 0f);

        // สร้างมงกุฎและไหล่ Primitive เฉพาะกรณีที่ใช้ Capsule สำรองเท่านั้น (หากเป็นโมเดล Golem 3D จริงไม่ต้องสร้างทับ)
        if (!hasRiggedModel && _bossCrownRoot == null)
        {
            _bossCrownRoot = new GameObject("BossVisualCrown");
            _bossCrownRoot.transform.SetParent(transform, false);
            _bossCrownRoot.transform.localPosition = Vector3.zero;

            Color gold = new Color(1.0f, 0.78f, 0.14f, 1f);
            Color darkCrimson = new Color(0.35f, 0.04f, 0.08f, 1f);

            CreateBossPart(_bossCrownRoot.transform, "CrownRing", PrimitiveType.Cylinder,
                new Vector3(0f, 1.05f, 0f), new Vector3(0.68f, 0.08f, 0.68f), gold);
            CreateBossPart(_bossCrownRoot.transform, "ShoulderLeft", PrimitiveType.Cube,
                new Vector3(-0.55f, 0.42f, 0f), new Vector3(0.38f, 0.28f, 0.48f), darkCrimson);
            CreateBossPart(_bossCrownRoot.transform, "ShoulderRight", PrimitiveType.Cube,
                new Vector3(0.55f, 0.42f, 0f), new Vector3(0.38f, 0.28f, 0.48f), darkCrimson);
        }
    }

    private static void CreateBossPart(Transform parent, string partName, PrimitiveType type, Vector3 localPos, Vector3 localScale, Color color)
    {
        var part = GameObject.CreatePrimitive(type);
        part.name = partName;
        var col = part.GetComponent<Collider>();
        if (col != null) Destroy(col);
        part.transform.SetParent(parent, false);
        part.transform.localPosition = localPos;
        part.transform.localScale = localScale;
        UrpMaterialHelper.ApplyLitColor(part.GetComponent<Renderer>(), color);
    }

    public override void Despawned(NetworkRunner runner, bool hasState)
    {
        IsSpawned = false;
        All.Remove(this);
        StopAllCoroutines();
        if (_navAgent != null) _navAgent.enabled = false;
        _bossAttackRoutine = null;
        _isTelegraphing = false;
        DestroyPersonalZoneGroundRing();
    }

    private void OnDestroy()
    {
        DestroyPersonalZoneGroundRing();
    }

    // ------------------------------------------------------------------ ระบบกู้คืนสิทธิ์ StateAuthority เมื่อ Host หลุด (แก้บัค Camp 2 & 4 ค้าง)

    /// <summary>
    /// ทำงานอัตโนมัติเมื่อ Photon Fusion โอนย้าย StateAuthority ของมอนสเตอร์หรือบอสตัวนี้มายังเครื่องปัจจุบัน (หรือโอนออก)
    /// รักษาค่า CurrentHealth, Co-op Scaling และเปิดระบบ AI / NavMesh ต่อได้ทันทีโดยไม่ค้างและไม่รีเซ็ตเลือด
    /// </summary>
    public virtual void StateAuthorityChanged()
    {
        if (!IsSpawned || Object == null || !Object.IsValid) return;

        if (Object.HasStateAuthority)
        {
            AuthorityTakeoverCount++;
            // คงค่าเลือดปัจจุบันไว้ห้ามรีเซ็ตเต็ม 100% เมื่อรับช่วง StateAuthority ต่อจาก Host เดิม
            ApplyZoneLevel(Mathf.Max(1, ScaledLevel), preserveCurrentHealth: true);
            if (IsBoss)
            {
                ApplyCoopStatsFromPeak();
                // กู้คืนรายชื่อผู้กำลังร่วมสู้บอสจาก _damageDealtMap ที่ซิงก์ไว้ (กันบอสเข้าใจผิดว่า 0 คนแล้วเริ่มนับ Reset 10 วิตอน Host หลุดกลางไฟต์)
                foreach (var kv in _damageDealtMap)
                {
                    if (kv.Key != PlayerRef.None && kv.Value > 0f)
                        _uniqueDamageDealers.Add(kv.Key);
                }
                if (_uniqueDamageDealers.Count > UniqueBossAttackerCount)
                    UniqueBossAttackerCount = _uniqueDamageDealers.Count;
                RebuildBossDamageBoardFromMap();
            }

            TryInitNavMeshAgent();
            _hasPatrolPoint = false;
            _stateTimer = UnityEngine.Random.Range(0.15f, 0.55f);

            // หากค้างอยู่กลางการร่ายท่าบอสจากเครื่องเดิม ให้ล้างธงค้างเพื่อเริ่มวงจร AI ต่อได้ทันที
            _isTelegraphing = false;
            if (_bossAttackRoutine != null)
            {
                StopCoroutine(_bossAttackRoutine);
                _bossAttackRoutine = null;
            }

            Debug.Log($"[EnemyNPC] StateAuthority TAKEN OVER -> Camp {CampId} ({name}, Boss={IsBoss}) now owned by {Runner?.LocalPlayer}. HP={CurrentHealth}/{MaxHealth}, State={State}.");
        }
        else
        {
            // เครื่อง Remote Proxy ปิด NavMeshAgent เพื่อไม่ให้ชนกับ NetworkTransform
            if (_navAgent != null) _navAgent.enabled = false;
            if (_bossAttackRoutine != null)
            {
                StopCoroutine(_bossAttackRoutine);
                _bossAttackRoutine = null;
            }
            _isTelegraphing = false;
        }
    }

    /// <summary>
    /// ตรวจสอบว่า PlayerRef ที่ระบุยังคงเชื่อมต่อและอยู่ในห้อง Shared Mode ปัจจุบันจริงหรือไม่
    /// </summary>
    public static bool IsPlayerActiveInRunner(NetworkRunner runner, PlayerRef player)
    {
        if (runner == null || !runner.IsRunning || player == PlayerRef.None) return false;
        if (!runner.IsPlayerValid(player)) return false;
        foreach (PlayerRef active in runner.ActivePlayers)
        {
            if (active == player) return true;
        }
        return false;
    }

    /// <summary>
    /// ตรวจสอบว่าเครื่องปัจจุบันควรเป็นผู้รับช่วง StateAuthority แบบ Deterministic หรือไม่
    /// (ให้สิทธิ์ SharedModeMasterClient เป็นอันดับแรก หรือผู้เล่นที่มี RawEncoded ต่ำสุดที่ยังออนไลน์อยู่เป็นตัวสำรอง)
    /// </summary>
    public static bool ShouldLocalClientTakeOverAuthority(NetworkRunner runner)
    {
        if (runner == null || !runner.IsRunning || runner.LocalPlayer == PlayerRef.None) return false;
        if (runner.IsSharedModeMasterClient) return true;

        int lowestRaw = int.MaxValue;
        foreach (PlayerRef active in runner.ActivePlayers)
        {
            if (active != PlayerRef.None && active.RawEncoded < lowestRaw)
                lowestRaw = active.RawEncoded;
        }
        return runner.LocalPlayer.RawEncoded == lowestRaw;
    }

    /// <summary>
    /// ตรวจสอบว่ามอนสเตอร์ตัวนี้ขาดเจ้าของ StateAuthority (เช่น Host เดิมหลุดออกจากห้อง) หรือไม่
    /// </summary>
    public bool IsAuthorityOrphaned()
    {
        if (!IsSpawned || Object == null || !Object.IsValid || Runner == null || !Runner.IsRunning) return false;
        PlayerRef auth = Object.StateAuthority;
        return auth == PlayerRef.None || !IsPlayerActiveInRunner(Runner, auth);
    }

    /// <summary>
    /// พยายามดึงสิทธิ์ StateAuthority กลับมาที่เครื่อง MasterClient / Lowest Active Player อัตโนมัติเมื่อตรวจพบว่ามอนสเตอร์ขาดเจ้าของ
    /// แก้ปัญหามอนสเตอร์ใน Camp 2 และ Camp 4 ค้างนิ่งและตีไม่เข้าเมื่อ Host ออกจากห้อง
    /// </summary>
    public bool TryRecoverOrphanedAuthority(bool ignoreThrottle = false)
    {
        if (!IsSpawned || Object == null || !Object.IsValid || Runner == null || !Runner.IsRunning) return false;
        if (Object.HasStateAuthority) return false;
        if (!IsAuthorityOrphaned()) return false;
        if (!ShouldLocalClientTakeOverAuthority(Runner)) return false;

        if (!ignoreThrottle && Time.unscaledTime < _nextAuthorityRecoveryAt) return false;
        _nextAuthorityRecoveryAt = Time.unscaledTime + 0.45f;

        Object.RequestStateAuthority();
        Debug.Log($"[EnemyNPC] Orphaned authority detected on Camp {CampId} ({name}) [PrevAuth={Object.StateAuthority}] -> Requesting StateAuthority for {Runner.LocalPlayer}.");
        return true;
    }

    // Enemy Hibernation (Sleep) เมื่อไม่มีผู้เล่นใดอยู่ในรัศมี 65 เมตร เพื่อลดภาระ CPU/NavMesh/Raycast ของ Host ตอนมี 5-10 คน
    private const float EnemyHibernationRadiusSqr = 65f * 65f;
    private const float EnemyClientVisualCullRadiusSqr = 55f * 55f;
    private float _nextHibernationCheckTime;
    protected bool _isHibernating;

    protected bool CheckShouldHibernate()
    {
        if (IsBoss) return false;
        if (State != NpcState.Idle && State != NpcState.Patrol)
        {
            _isHibernating = false;
            return false;
        }

        if (Time.unscaledTime < _nextHibernationCheckTime)
            return _isHibernating;

        _nextHibernationCheckTime = Time.unscaledTime + 0.5f;
        Vector3 myPos = transform.position;
        var players = PlayerCombat.All;
        bool anyPlayerNear = false;
        for (int i = 0; i < players.Count; i++)
        {
            var p = players[i];
            if (p == null || !p.IsSpawned) continue;
            Vector3 d = p.transform.position - myPos;
            if (d.x * d.x + d.z * d.z <= EnemyHibernationRadiusSqr)
            {
                anyPlayerNear = true;
                break;
            }
        }

        _isHibernating = !anyPlayerNear;
        return _isHibernating;
    }

    private void Update()
    {
        if (_enemyInHitStop && Time.realtimeSinceStartup >= _enemyHitStopEndRealtime)
        {
            if (animator != null) animator.speed = 1f;
            _enemyInHitStop = false;
        }

        if (!HasValidNetState) return;

        // ตรวจสอบและกู้คืน StateAuthority อัตโนมัติทันทีหาก Host เดิมหลุดออกจากห้อง
        if (!Object.HasStateAuthority)
        {
            TryRecoverOrphanedAuthority();
        }

        // Client-side LOD: มอนสเตอร์ทั่วไปที่อยู่ไกลเกิน 55m ข้ามการอัปเดตวงกลมพื้นและพารามิเตอร์ Animator ทุกเฟรม
        if (!IsBoss && MultiplayerPerformanceManager.GetDistanceSqrToFocus(transform.position) > EnemyClientVisualCullRadiusSqr)
        {
            return;
        }

        // ซิงก์ตำแหน่ง/รัศมีของเส้นวงกลมโซนส่วนตัวบนพื้น (รองรับทั้ง Host และ Remote Client หลัง Network Sync)
        if (ShouldCreatePersonalZoneRing)
        {
            EnsurePersonalZoneGroundRing();
        }

        if (animator == null || animator.runtimeAnimatorController == null) return;

        float dt = Mathf.Max(0.0001f, Time.deltaTime);
        Vector3 pos = transform.position;
        Vector3 delta = pos - _lastWorldPos;
        delta.y = 0f;
        _lastWorldPos = pos;

        float rawSpeed = State == NpcState.Dead || State == NpcState.Staggered ? 0f : (delta.magnitude / dt);
        _smoothedAnimSpeed = Mathf.Lerp(_smoothedAnimSpeed, rawSpeed, 1f - Mathf.Exp(-10f * dt));

        if (_hasSpeedParam) animator.SetFloat(SpeedParam, _smoothedAnimSpeed);
        if (_hasIsMovingParam) animator.SetBool(IsMovingParam, _smoothedAnimSpeed > 0.15f);
        if (_hasIsDeadParam) animator.SetBool(IsDeadParam, State == NpcState.Dead);
        if (_hasIsStaggeredParam) animator.SetBool(IsStaggeredParam, State == NpcState.Staggered);
    }
}

/// <summary>
/// ลูกไฟพลังงานมืดวิถีโค้งของบอสในท่าที่ 3 (Dark Volley &amp; Charge)
/// </summary>
public sealed class BossDarkProjectile : MonoBehaviour
{
    private EnemyNPC _owner;
    private Vector3 _dir;
    private int _damage;
    private float _speed = 11.5f;
    private float _expireAt;

    public static void Spawn(EnemyNPC owner, Vector3 origin, Vector3 direction, int damage)
    {
        var orb = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        orb.name = "BossDarkVolleyOrb";
        var col = orb.GetComponent<Collider>();
        if (col != null) Destroy(col);
        orb.transform.position = origin;
        orb.transform.localScale = new Vector3(0.58f, 0.58f, 0.58f);

        // ใช้ URP Unlit ถาวรสำหรับลูกไฟพลังงานมืดของบอส (ไม่เป็นสีชมพูใน Standalone Build)
        UrpMaterialHelper.ApplyUnlitColor(orb.GetComponent<Renderer>(), new Color(0.75f, 0.14f, 0.95f, 1f));

        var proj = orb.AddComponent<BossDarkProjectile>();
        proj._owner = owner;
        proj._dir = direction.normalized;
        proj._damage = Mathf.Max(1, damage);
        proj._expireAt = Time.time + 2.2f;
    }

    private void Update()
    {
        if (Time.time >= _expireAt)
        {
            Destroy(gameObject);
            return;
        }

        Vector3 prevPos = transform.position;
        float stepDist = _speed * Time.deltaTime;
        Vector3 nextPos = prevPos + _dir * stepDist;
        if (stepDist > 0.001f && Physics.Raycast(prevPos, _dir, out RaycastHit wallHit, stepDist + 0.12f, ~0, QueryTriggerInteraction.Ignore))
        {
            if (wallHit.collider != null &&
                wallHit.collider.GetComponentInParent<PlayerCombat>() == null &&
                wallHit.collider.GetComponentInParent<EnemyNPC>() == null)
            {
                Destroy(gameObject);
                return;
            }
        }
        transform.position = nextPos;

        if (SafeZone.IsPointInAnySafeZone(transform.position))
        {
            Destroy(gameObject);
            return;
        }

        var local = PlayerCombat.Local;
        if (local != null && local.IsSpawned && !local.IsDead && !SafeZone.IsPlayerInAnySafeZone(local))
        {
            float yDelta = Mathf.Abs((local.transform.position.y + 1.0f) - transform.position.y);
            Vector3 diff = local.transform.position - transform.position;
            diff.y = 0f;
            if (yDelta <= 2.2f && diff.sqrMagnitude <= 1.15f * 1.15f)
            {
                if (_owner != null && _owner.IsSpawned && _owner.Object != null && _owner.Object.IsValid)
                {
                    local.RPC_ReceiveNpcDamage(_owner.Object.Id, _damage);
                }
                Destroy(gameObject);
            }
        }
    }
}
