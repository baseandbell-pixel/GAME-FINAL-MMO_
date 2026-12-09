using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Fusion;
using UnityEngine;
using UnityEngine.Rendering;

public enum MonsterGuardFeedback : byte
{
    GuardRaised = 0,
    Blocked = 1,
    GuardBreak = 2,
    CounterSwing = 3
}

/// <summary>
/// Production-hardened, self-contained Tactical Monster AI inheriting from <see cref="EnemyNPC"/> so it works
/// seamlessly with the project's existing <see cref="PlayerCombat"/>, <see cref="TargetLockSystem"/>,
/// <see cref="SafeZone"/>, and Photon Fusion 2 Shared Mode with ZERO edits to any existing scripts!
///
/// Key Production Safeguards:
///   1. Zero-Hijack Isolation: cleanly disconnects base EnemyNPC's private animator/bodyRenderer after Awake()
///      so base RPCs never bypass Hyper Armor/Guard or tint PBR materials.
///   2. Terrain & Elevation Safe: all obstacle/line-of-sight/penetration checks operate relative to foot height
///      and explicitly ignore TerrainCollider & walkable ground slabs, plus stuck-recovery when returning home.
///   3. Host-Migration Safe: tracks networked ZoneSignature & ZoneSlotIndex so new Master Clients adopt living
///      monsters without double-spawning.
///   4. Species Stat Scaling: applies MonsterAnimationConfig multipliers on top of level scaling and strips "(Clone)".
///   5. Reliable Counter & Co-op Guard Break: respects PlayerCombat's hit cooldown gate and prioritizes active
///      swinging players in Co-op.
///   6. Shared Static VFX Materials + Orbiting Stun Halo + Optional 3D Spatial Audio (zero material memory leaks).
/// </summary>
public partial class MonsterEnemyNPC : EnemyNPC
{
    [Header("1. ตัวเชื่อมระบบมอนสเตอร์")]
    [SerializeField] private MonsterAnimatorBridge animatorBridge;

    [Header("2. การลากตีทีละตัว & การเคลื่อนที่")]
    [Min(1f)] [SerializeField] private float personalAggroRadius = 5.5f;
    [Min(2f)] [SerializeField] private float personalLeashRadius = 20f;
    [Min(0.5f)] [SerializeField] private float personalPatrolRadius = 2.0f;
    [SerializeField] private Vector2 personalIdleWait = new Vector2(2.0f, 4.5f);
    [Min(0.5f)] [SerializeField] private float walkMoveSpeed = 1.6f;
    [Min(1f)] [SerializeField] private float runMoveSpeed = 4.2f;
    [Min(1f)] [SerializeField] private float returnMoveSpeed = 4.4f;
    [Min(1f)] [SerializeField] private float rotationSpeed = 10f;
    [Min(1f)] [SerializeField] private float corpseDespawnDelay = 4.0f;

    [Header("3. จังหวะฟันประชิด (กันสไลด์ & หลบ/Parry ได้)")]
    [Tooltip("เวลานับจากเริ่มง้างจนแขนฟันโดน (วินาที) ช่วงนี้ผู้เล่นกลิ้งหลบหรือกด Parry ได้")]
    [Min(0.05f)] [SerializeField] private float attackImpactDelay = 0.40f;
    [Min(0.05f)] [SerializeField] private float counterImpactDelay = 0.36f;
    [Tooltip("ระยะเผื่อตอนแขนฟันโดน (เมตร)")]
    [Min(0f)] [SerializeField] private float impactReachSlack = 0.85f;
    [Tooltip("เวลาล็อกขาขั้นต่ำระหว่างรอ Animator เข้าท่าโจมตี (วินาที)")]
    [Min(0.1f)] [SerializeField] private float minAttackAnimLock = 0.55f;

    [Header("4. ระบบกันสแปมตี ยกการ์ด สวนกลับ & การ์ดแตก")]
    [Tooltip("โดนตีสะดุ้งครบกี่ครั้งแล้วมอนสเตอร์จะยกการ์ดอัตโนมัติ (ทำงานครบทั้ง 7 สายพันธุ์)")]
    [Min(1)] [SerializeField] private int hitsBeforeGuard = 2;
    [Min(0.5f)] [SerializeField] private float comboResetWindow = 3.2f;
    [Min(0.4f)] [SerializeField] private float guardDuration = 1.75f;
    [Min(0.5f)] [SerializeField] private float guardCooldown = 2.8f;
    [Range(0f, 1f)] [SerializeField] private float reactiveGuardChanceOnCooldown = 0.40f;
    [Tooltip("เปิดให้มอนยกการ์ดฉุกเฉินเมื่อเลือดลดต่ำกว่า 55% หลังโดนฮิตแรก (เหมาะกับสาย Warrior / Brute / Boss; ปิดไว้สำหรับ Slime / Goblin เพื่อฟาร์มลื่น)")]
    [SerializeField] private bool allowLowHpEmergencyGuard = true;
    [Tooltip("พลังป้องกันเพิ่มขณะยกการ์ด (ป้องกันการถูกตีทะลุการ์ดตายในฮิตเดียว เพื่อให้เกิด BLOCKED! / COUNTER! หรือ GUARD BREAK! จริงเสมอ)")]
    [Min(5)] [SerializeField] private int guardBonusDefense = 999;
    [Tooltip("ตัวคูณดาเมจท่าสวนกลับ (COUNTER!) เมื่อผู้เล่นสแปมตีใส่การ์ด")]
    [Min(1f)] [SerializeField] private float counterDamageMultiplier = 1.25f;
    [Tooltip("ระยะเวลาติด Stun เมื่อผู้เล่นใช้ท่าตีหนัก / Combo 3 ตีการ์ดแตก (GUARD BREAK!)")]
    [Min(0.5f)] [SerializeField] private float guardBreakStunDuration = 1.5f;
    [Min(0.1f)] [SerializeField] private float hitFlinchPause = 0.35f;

    [Header("4.5 ฟีลลิ่งการต่อสู้: เดินคุมเชิง, แสงเตือน Parry & แรงกระแทก")]
    [Tooltip("เปิดการเดินคุมเชิงวนข้างระหว่างรอคูลดาวน์ฟัน (ไม่ยืนจ้องแข็งทื่อ)")]
    [SerializeField] private bool enableCombatStrafe = true;
    [Range(0.2f, 1.5f)] [SerializeField] private float combatStrafeSpeedFactor = 0.72f;
    [Tooltip("เปิดประกายแสงสีแดง-ทองเตือนก่อนดาเมจลง 0.22 วินาที เพื่อให้ผู้เล่นกะจังหวะ Perfect Parry ได้สนุก")]
    [SerializeField] private bool enableParryTelegraphGlint = true;
    [Tooltip("ระยะเวลาเปิดแสงเตือนก่อนดาเมจลง (วินาที — 0.34 วิ อ่านจังหวะกด [F] Perfect Parry ได้ชัดเจนสไตล์ Where Winds Meet)")]
    [Range(0.18f, 0.48f)] [SerializeField] private float parryTelegraphLeadTime = 0.34f;
    [Tooltip("ระยะผงะถอยหลังเล็กน้อยเมื่อโดนตีหนักหรือการ์ดแตก (เมตร)")]
    [Range(0f, 0.8f)] [SerializeField] private float microKnockbackDistance = 0.32f;

    [Header("5. การหลบสิ่งกีดขวาง พื้นเนิน & เว้นระยะเพื่อน")]
    [SerializeField] private float obstacleProbeDist = 2.2f;
    [SerializeField] private float obstacleProbeRad = 0.55f;
    [SerializeField] private float allySepRadius = 1.6f;
    [Tooltip("ความสูงขั้นบันได/เนินสูงสุดที่ถือว่าเดินขึ้นได้ ไม่ใช่กำแพง (เมตร)")]
    [Min(0.1f)] [SerializeField] private float walkableStepHeight = 0.40f;

    [Header("6. เชื่อมต่อระบบเพื่อน (Stealth / Parry / หลอดเลือด)")]
    [Tooltip("เปิดมุมมองสายตาด้านหน้า (องศา) เพื่อให้ผู้เล่นย่องเข้าด้านหลังกด Stealth Assassinate (3.0x) ของเพื่อนได้จริง")]
    [Range(45f, 180f)] [SerializeField] private float hybridVisionConeAngle = 110f;
    [Tooltip("ระยะได้ยินเสียงฝีเท้าด้านหลัง (เข้าใกล้กว่านี้จะรู้ตัว)")]
    [Min(0.5f)] [SerializeField] private float hybridBackHearingRadius = 1.15f;
    [Tooltip("ซ่อนวงสีส้มบนพื้นของ EnemyNPC เดิม (ปล่อยปิดเพื่อให้พื้นแมปเนียนแบบ MMO)")]
    [SerializeField] private bool showPersonalZoneGroundRing = false;
    [Tooltip("ความสูง Local Y ของหลอดเลือด World-Space (EnemyWorldHealthBar) เหนือหัวมอนสเตอร์")]
    [SerializeField] private float worldHealthBarLocalY = 1.18f;
    [Tooltip("ความสูง Local Y ของจุดล็อกเป้า (LockPoint) กลางอกมอนสเตอร์")]
    [SerializeField] private float lockPointLocalY = 0.45f;

    [Header("6.5 ระบบบอส (ทำงานเมื่อ Config.isBoss = true)")]
    [Tooltip("คูลดาวน์ท่าทุบพื้น AoE Ground Slam ของบอส (วินาที)")]
    [SerializeField] private float bossSlamCooldown = 11.0f;
    [Tooltip("เวลาแสดงวงแดงเตือนบนพื้นก่อนบอสทุบลงมา (ให้ผู้เล่นกลิ้งหลบได้)")]
    [SerializeField] private float bossSlamTelegraphSeconds = 1.20f;
    [Tooltip("รัศมีวงแดงท่าทุบพื้น AoE ของบอส (เมตร)")]
    [SerializeField] private float bossSlamRadius = 4.60f;
    [Tooltip("ตัวคูณดาเมจท่าทุบพื้น AoE ของบอส")]
    [SerializeField] private float bossSlamDamageMultiplier = 1.55f;
    [Tooltip("สัดส่วนเลือดที่จะกระตุ้น Phase 2 Enrage (0.50 = ต่ำกว่า 50%)")]
    [Range(0.15f, 0.80f)] [SerializeField] private float bossEnrageHpFraction = 0.50f;
    [Tooltip("คูลดาวน์ท่าฟาดกวาดรอบตัว 360° Cleave ของบอส (อยู่กับที่ ทำงานใน Phase 2 หรือเมื่อมีผู้เล่นอ้อมตีด้านหลัง)")]
    [SerializeField] private float bossCleaveCooldown = 10.5f;
    [Tooltip("เวลาแสดงวงแดงเตือนก่อนบอสฟาดกวาด 360° (วินาที — กลิ้งหลบหรือกด [F] Perfect Parry ได้)")]
    [SerializeField] private float bossCleaveTelegraphSeconds = 0.85f;
    [Tooltip("รัศมีวงกวาดรอบตัว 360° Cleave ของบอส (เมตร)")]
    [SerializeField] private float bossCleaveRadius = 5.20f;
    [Tooltip("ตัวคูณดาเมจท่าฟาดกวาดรอบตัว 360° Cleave ของบอส")]
    [SerializeField] private float bossCleaveDamageMultiplier = 1.30f;

    [Header("7. การตรวจสอบ (Debug)")]
    [SerializeField] private bool verboseLogs = false;

    // ---- Networked Tactical & Zone Ownership State (all peers) ----
    [Networked, OnChangedRender(nameof(OnGuardVisualStateChanged))]
    public NetworkBool IsGuarding { get; set; }

    [Networked, OnChangedRender(nameof(OnStunVisualStateChanged))]
    public NetworkBool IsStunnedNet { get; set; }

    [Networked, OnChangedRender(nameof(OnEnrageVisualStateChanged))]
    public NetworkBool IsEnragedNet { get; set; }

    [Networked]
    public int ZoneSignature { get; set; }

    [Networked]
    public int ZoneSlotIndex { get; set; } = -1;

    /// <summary>0 = use Config default, 1 = Melee, 2 = RangedCaster, 3 = SupportShaman (set by MonsterSpawnZone for mixed camps!).</summary>
    [Networked, OnChangedRender(nameof(OnCombatRoleVisualChanged))]
    public byte CombatRoleOverride { get; set; }

    [Networked]
    public float BossPoiseCurrent { get; set; }

    [Networked]
    public float BossPoiseMax { get; set; }

    [Networked, OnChangedRender(nameof(OnChampionVisualChanged))]
    public NetworkBool IsChampionNet { get; set; }

    [Networked]
    public NetworkBool IsHeroicNet { get; set; }

    [Networked]
    public byte BossDifficultyTierNet { get; set; } // 0=Normal, 1=Heroic, 2=Mythic+ Endgame (Lv.65-80)

    /// <summary>Deterministic mechanical affix active on Mythic+ (Tier 2) World Bosses.</summary>
    public enum MythicAffixKind
    {
        None = 0,
        Molten = 1,   // +12% ATK
        Ironclad = 2, // +18% DEF
        Vampiric = 3  // Melee hits leech min(120, 2% MaxHP)
    }

    public static MythicAffixKind GetMythicAffix(int zoneSignature, int bossTier)
    {
        if (bossTier < 2) return MythicAffixKind.None;
        uint bucket = unchecked((uint)zoneSignature) % 3u;
        return bucket switch
        {
            0u => MythicAffixKind.Molten,
            1u => MythicAffixKind.Ironclad,
            _ => MythicAffixKind.Vampiric
        };
    }

    public static string GetMythicAffixLabel(MythicAffixKind affix)
    {
        return affix switch
        {
            MythicAffixKind.Molten => GameLocalization.T("MOLTEN (+12% ATK)", "หลอมละลาย (+12% ATK)"),
            MythicAffixKind.Ironclad => GameLocalization.T("IRONCLAD (+18% DEF)", "เกราะเหล็ก (+18% DEF)"),
            MythicAffixKind.Vampiric => GameLocalization.T("VAMPIRIC (Leech)", "ดูดเลือด (Leech)"),
            _ => string.Empty
        };
    }

    public static void GetBossDifficultyMultipliers(int bossTier, out float hpMult, out float dmgMult, out float poiseMult)
    {
        if (bossTier >= 2) { hpMult = 3.85f; dmgMult = 2.05f; poiseMult = 2.00f; }      // Mythic+ (Lv.75-99 Endgame)
        else if (bossTier == 1) { hpMult = 2.15f; dmgMult = 1.55f; poiseMult = 1.50f; } // Heroic (Mid-High Lv.50-75)
        else { hpMult = 1.25f; dmgMult = 1.20f; poiseMult = 1.15f; }                    // Normal (Beginner-friendly)
    }

    public static int ComputeVampiricHealAmount(int maxHealth)
    {
        if (maxHealth <= 0) return 0;
        return Mathf.Clamp(Mathf.RoundToInt(maxHealth * 0.02f), 1, 120);
    }

    public MythicAffixKind ActiveMythicAffix =>
        (IsBoss && IsSpawned) ? GetMythicAffix(ZoneSignature, BossDifficultyTierNet) : MythicAffixKind.None;

    // ---- Cached Base Field Reflection (isolates EnemyNPC private fields without editing EnemyNPC.cs) ----
    private static readonly FieldInfo BaseAnimatorField =
        typeof(EnemyNPC).GetField("animator", BindingFlags.Instance | BindingFlags.NonPublic);
    private static readonly FieldInfo BaseBodyRendererField =
        typeof(EnemyNPC).GetField("bodyRenderer", BindingFlags.Instance | BindingFlags.NonPublic);
    private static readonly FieldInfo BaseLootPrefabField =
        typeof(EnemyNPC).GetField("lootPrefab", BindingFlags.Instance | BindingFlags.NonPublic);
    private static readonly FieldInfo BaseStaggerEndTimeField =
        typeof(EnemyNPC).GetField("_staggerEndTime", BindingFlags.Instance | BindingFlags.NonPublic);
    private static readonly FieldInfo BasePersonalZoneRingField =
        typeof(EnemyNPC).GetField("_personalZoneRing", BindingFlags.Instance | BindingFlags.NonPublic);
    private static readonly FieldInfo BaseUseNavMeshField =
        typeof(EnemyNPC).GetField("useNavMeshWhenAvailable", BindingFlags.Instance | BindingFlags.NonPublic);
    private static readonly MethodInfo BaseTickBossCombatAndRegenMethod =
        typeof(EnemyNPC).GetMethod("TickBossCombatAndRegen", BindingFlags.Instance | BindingFlags.NonPublic);
    private static readonly PropertyInfo BaseTelegraphNameProp =
        typeof(EnemyNPC).GetProperty("ActiveTelegraphName", BindingFlags.Instance | BindingFlags.Public);
    private static readonly PropertyInfo BaseTelegraphDurationProp =
        typeof(EnemyNPC).GetProperty("ActiveTelegraphDuration", BindingFlags.Instance | BindingFlags.Public);
    private static readonly PropertyInfo BaseTelegraphEndTimeProp =
        typeof(EnemyNPC).GetProperty("ActiveTelegraphEndTime", BindingFlags.Instance | BindingFlags.Public);

    // ---- Shared Static VFX Materials (zero material leaks across infinite respawns) ----
    private static Material s_guardBarrierMat;
    private static Material s_guardRingMat;
    private static Material s_stunOrbMat;
    private static Material s_parryGlintMat;
    private static Material s_bruteTelegraphMat;
    private static Material s_slamOuterRingMat;
    private static Material s_slamInnerFillMat;

    // ---- Runtime Private State ----
    [System.NonSerialized] private int _monsterBaseDefense;
    private int _consecutiveHits;
    private float _lastHitStamp = -100f;
    private float _lastDamageDealtToPlayerStamp = -100f;
    private float _nextAttackAt;
    private float _nextBossSlamAt;
    private float _nextBossCleaveAt;
    private float _nextBossPhase2UltAt;
    private float _nextRangedOrSupportAt;
    private float _nextLungeAllowedAt;
    private bool _bossIntroPlayed;
    private bool _goblinRallied;
    private float _nextThreatEvalAt;
    private float _bossFightStartStamp;
    private float _localDeathElapsed;
    private float _stuckNonCombatAnimTimer;
    private int _lastValidArenaHp;
    private Transform _strikeBone;
    private TrailRenderer _weaponTrail;
    private ParticleSystem _championAuraPs;
    private GameObject _activeArenaGimmickGo;
    private Coroutine _arenaGimmickRoutine;
    private float _nextFootstepDustAt;
    private float _nextBossAntiKiteSurgeAt;
    private float _bossAntiKiteSurgeUntil;
    private float _goblinFleeUntil;
    private bool _goblinFledOnce;
    private UnityEngine.AI.NavMeshPath _navPath;
    private float _nextNavPathAt;
    private Vector3 _navNextCorner;
    private bool _hasNavCorner;
    private GameObject _roleSignifierRoot;
    private readonly List<EnemyNPC> _summonedMinions = new List<EnemyNPC>(3);
    private Vector3 _moveStuckRefPos;
    private float _moveStuckAccum;
    private float _attackLockUntil;
    private float _hitFlinchUntil;
    private float _hyperArmorUntil;
    private float _guardUntil;
    private float _nextGuardAllowedAt;
    private float _stunUntil;
    private float _idleTimer;
    private float _deathStamp;
    private float _currentMoveSpeed;
    private float _returnStuckTimer;
    private Vector3 _lastReturnCheckPos;
    private bool _hasPatrolDest;
    private Vector3 _patrolDest;
    private bool _isSwinging;
    private bool _isBossSlamming;
    private bool _listenersWired;
    private bool _speciesStatsApplied;
    private bool _lootDropped;
    private bool _zoneLedgerMerged;
    private bool _capturedInitialScale;
    private Vector3 _initialPrefabScale = Vector3.one;
    private int _avoidDirSign;
    [System.NonSerialized] private float _monsterAvoidSignUntil;
    private int _strafeDirSign = 1;
    private float _nextStrafeFlipAt;
    private int _lastReactiveGuardSwingSeq = -1;
    private float _vfxHeightScale = 1.0f;
    private readonly object[] _bossTickArgs = new object[1];
    private PlayerCombat _lastKnownAttacker;

    public bool IsConfiguredAsBoss => animatorBridge != null && animatorBridge.Config != null && animatorBridge.Config.isBoss;

    public string BossDisplayTitle =>
        animatorBridge != null && animatorBridge.Config != null && !string.IsNullOrWhiteSpace(animatorBridge.Config.bossTitleEn)
            ? animatorBridge.Config.bossTitleEn
            : (animatorBridge != null && animatorBridge.Config != null && !string.IsNullOrWhiteSpace(animatorBridge.Config.monsterName)
                ? animatorBridge.Config.monsterName
                : gameObject.name);

    private Coroutine _swingRoutine;
    private Coroutine _parryGlintRoutine;
    private Coroutine _bossSlamRoutine;
    private Coroutine _slamVfxRoutine;
    private GameObject _activeSlamTelegraphGo;
    private AudioSource _audioSource;
    private GameObject _guardVfxRoot;
    private Transform _guardShieldMesh;
    private Transform _guardRingMesh;
    private GameObject _stunVfxRoot;
    private Transform _stunOrbitPivot;
    private GameObject _parryGlintRoot;
    private GameObject _bruteRingRoot;

    private static readonly Collider[] s_monsterOverlapBuf = new Collider[24];
    private static readonly RaycastHit[] s_monsterCastBuf = new RaycastHit[16];

    // NOTE: Do NOT define Awake() here so Unity executes EnemyNPC's private Awake() cleanly!

    private void OnEnable()
    {
        if (!_capturedInitialScale)
        {
            _initialPrefabScale = transform.localScale;
            _capturedInitialScale = true;
        }
        DisconnectBaseAnimatorAndRenderer();
        EnsureBridgeAndListeners();
        EnsureAudioSource();
        ResetCoopSoakCooldown(CoopSoakInitialDelaySeconds);
        BuildCombatVfx();
    }

    private void OnDisable()
    {
        RemoveListeners();
        StopAllCombatRoutines();
        SetGuardVfxVisible(false);
        SetStunVfxVisible(false);
        SetParryGlintVisible(false);
        SetBruteRingVisible(false);
    }

    public override void Spawned()
    {
        DisconnectBaseAnimatorAndRenderer();
        EnsureBridgeAndListeners();
        EnsureAudioSource();
        ResetCoopSoakCooldown(CoopSoakInitialDelaySeconds);
        BuildCombatVfx();

        _speciesStatsApplied = false;
        _lootDropped = false;
        _zoneLedgerMerged = false;
        _lastKnownAttacker = null;

        if (Object.HasStateAuthority && IsConfiguredAsBoss)
            IsBoss = true;

        // Disable NavMeshAgent on center-pivoted MonsterEnemyNPC before base.Spawned() so it never warps pivot into floor
        BaseUseNavMeshField?.SetValue(this, false);
        base.Spawned();

        // Prevent base EnemyNPC.ApplyBossVisualAndCore() from inflating our rigged 3D Boss or spawning primitive crown cubes
        SuppressBaseBossPrimitives();

        // Disable any NavMeshAgent if already attached
        var nav = GetComponent<UnityEngine.AI.NavMeshAgent>();
        if (nav != null) nav.enabled = false;

        // Clean display name (removes "(Clone)" so Lock-On, QuestNPC & EnemyWorldHealthBar display e.g. "Orc" or "BossOgre")
        if (animatorBridge != null && animatorBridge.Config != null && !string.IsNullOrWhiteSpace(animatorBridge.Config.monsterName))
            gameObject.name = animatorBridge.Config.monsterName;
        else if (gameObject.name.EndsWith("(Clone)"))
            gameObject.name = gameObject.name.Replace("(Clone)", string.Empty).Trim();

        if (Object.HasStateAuthority && !IsBoss && !IsChampionNet && Random.value < 0.15f)
        {
            IsChampionNet = true;
        }
        ApplySpeciesStatMultipliers();
        // ปรับ Scale ของ Champion (1.24x) ก่อนคำนวณ spawnPivotH และ SnapToGround เพื่อไม่ให้ _expectedPivotH คลาดเคลื่อนจน Champion ลอย +0.38m!
        RefreshChampionVisual();
        AlignHybridWorldUiAndRings();

        float spawnPivotH = GetGroundPivotHeight();
        animatorBridge?.SetExpectedGroundPivotHeight(spawnPivotH);

        if (Object.HasStateAuthority)
        {
            // Preserve CampId when spawned inside SandboxWorldSpawner (e.g. Camp 1) so Camp Clear Chest & Minimap work!
            // (MonsterSpawnZone explicitly sets CampId = 0 for standalone solo-pull zones.)
            // ใช้ preferHighestDeck เฉพาะบอส (เช่น ลานหิน Colosseum / Red Dragon Arena) ส่วนมอนธรรมดาไม่ให้ดีดขึ้นไปยืนบนหลังคา/รั้ว/พร็อพแคมป์!
            Vector3 grounded = transform.position;
            float approxFloor = grounded.y - spawnPivotH;
            float upSpan = Mathf.Max(6.5f, spawnPivotH + 4.0f);
            float downSpan = Mathf.Max(14.0f, spawnPivotH + 10.0f);
            if (SnapToGround(ref grounded, searchUp: upSpan, searchDown: downSpan, preferHighestDeck: IsBoss))
            {
                transform.position = grounded;
            }
            else
            {
                float floorY = SandboxWorldSpawner.SampleGroundY(grounded, approxFloor);
                transform.position = new Vector3(grounded.x, floorY + spawnPivotH, grounded.z);
            }

            // ซิงก์ตำแหน่งหลัง Snap ผ่าน NetworkTransform.Teleport เพื่อไม่ให้ Photon Fusion 2 ดีดบอสกลับลงใต้พื้น!
            NetworkTransform netTransform = GetComponent<NetworkTransform>();
            if (netTransform != null)
                netTransform.Teleport(transform.position, transform.rotation);

            HomePosition = transform.position;
            NetworkMaxHealth = MaxHealth;
            CurrentHealth = MaxHealth;
            _monsterBaseDefense = Defense;
            IsGuarding = false;
            IsStunnedNet = false;
            IsEnragedNet = false;
            _consecutiveHits = 0;
            _isSwinging = false;
            _isBossSlamming = false;
            if (GetBossSkillKit() == BossSkillKit.UnknownFrostVoid)
            {
                // Stagger The Unknown Trio so all 3 bosses don't cast Void Rift / Blink on the exact same frame!
                _nextBossSlamAt = Time.time + Random.Range(3.5f, 9.5f);
                _nextBossCleaveAt = Time.time + Random.Range(6.5f, 12.5f);
                _nextBossPhase2UltAt = Time.time + Random.Range(12.0f, 18.0f);
            }
            else
            {
                _nextBossSlamAt = Time.time + Random.Range(2.2f, 3.8f);
                _nextBossCleaveAt = Time.time + Random.Range(4.0f, 6.0f);
                _nextBossPhase2UltAt = Time.time + 10.0f;
            }
            _nextRangedOrSupportAt = Time.time + Random.Range(1.4f, 2.8f);
            _bossIntroPlayed = false;
            _goblinRallied = false;
            _goblinFledOnce = false;
            _goblinFleeUntil = 0f;
            _nextThreatEvalAt = Time.time + 3.5f;
            _bossFightStartStamp = 0f;
            _moveStuckAccum = 0f;
            _moveStuckRefPos = transform.position;
            if (IsBoss)
            {
                if (BossPoiseMax <= 0f)
                {
                    BossSkillKit k = GetBossSkillKit();
                    bool isTrio = k == BossSkillKit.UnknownFrostVoid || k == BossSkillKit.ThreeDemonsElite;
                    BossPoiseMax = isTrio ? 100f : 145f;
                }
                BossPoiseCurrent = BossPoiseMax;
            }
            else
            {
                BossPoiseMax = 0f;
                BossPoiseCurrent = 0f;
            }
            _returnStuckTimer = 0f;
            _lastReturnCheckPos = transform.position;
            _idleTimer = Random.Range(personalIdleWait.x, personalIdleWait.y);
        }

        _deathStamp = 0f;
        _localDeathElapsed = 0f;
        _stuckNonCombatAnimTimer = 0f;
        _lastValidArenaHp = CurrentHealth;
        _hasNavCorner = false;
        CacheStrikeWeaponBone();
        if (IsBoss && _strikeBone != null && _weaponTrail == null)
            _weaponTrail = BossVfxFactory.AttachWeaponTrail(_strikeBone, GetBossSkillVfxColor(), 0.28f);
        if (_weaponTrail != null) _weaponTrail.emitting = false;
        BossBestiaryTracker.EnsureExists();
        RefreshRoleSignifierVisual();
        RefreshChampionVisual();
        if (IsBoss && GetBossSkillKit() == BossSkillKit.DragonFlyInferno)
            animatorBridge?.SetHoverAltitudeWorld(IsEnragedNet ? 1.05f : 0.65f);

        if (animatorBridge != null)
        {
            animatorBridge.ResetForPoolSpawn();
            MonsterArchetype arch = GetArchetype();
            animatorBridge.SetSuperArmor(IsBoss || arch == MonsterArchetype.Brute);
            animatorBridge.SetPersistentEnrageGlow(IsEnragedNet);
            animatorBridge.SetSpeedScale(IsEnragedNet ? 1.18f : 1.0f);
        }
        _strafeDirSign = Random.value < 0.5f ? -1 : 1;
        _nextStrafeFlipAt = Time.time + Random.Range(1.8f, 3.2f);
        SetGuardVfxVisible(false);
        SetStunVfxVisible(false);
        SetParryGlintVisible(false);
        SetBruteRingVisible(false);
        ClearActiveSlamTelegraph();
        MonsterSystemManager.NotifyMonsterSpawned(this);
    }

    public override void Despawned(NetworkRunner runner, bool hasState)
    {
        StopAllCombatRoutines();
        if (_arenaGimmickRoutine != null) { StopCoroutine(_arenaGimmickRoutine); _arenaGimmickRoutine = null; }
        if (_activeArenaGimmickGo != null) { Destroy(_activeArenaGimmickGo); _activeArenaGimmickGo = null; }
        if (_weaponTrail != null) _weaponTrail.emitting = false;
        SetGuardVfxVisible(false);
        SetStunVfxVisible(false);
        SetParryGlintVisible(false);
        SetBruteRingVisible(false);
        base.Despawned(runner, hasState);
    }

    private Vector3 _skyDiveVisualStartLocalPos;
    private bool _hasSkyDiveVisualStart;

    private void StopAllCombatRoutines()
    {
        if (_swingRoutine != null) { StopCoroutine(_swingRoutine); _swingRoutine = null; }
        if (_parryGlintRoutine != null) { StopCoroutine(_parryGlintRoutine); _parryGlintRoutine = null; }
        if (_bossSlamRoutine != null) { StopCoroutine(_bossSlamRoutine); _bossSlamRoutine = null; }
        if (_slamVfxRoutine != null) { StopCoroutine(_slamVfxRoutine); _slamVfxRoutine = null; }
        if (_hasSkyDiveVisualStart && animatorBridge != null && animatorBridge.VisualRoot != null)
        {
            animatorBridge.VisualRoot.localPosition = _skyDiveVisualStartLocalPos;
            _hasSkyDiveVisualStart = false;
        }
        _isSwinging = false;
        _isBossSlamming = false;
        ClearActiveSlamTelegraph();
        ClearAllTrackedTransientBossVfx();
        CancelCoopSoakLocalAndRoutine();
    }

    /// <summary>
    /// Nulls base EnemyNPC's private animator & bodyRenderer after EnemyNPC.Awake() runs so
    /// base RPC_HitFeedback/RPC_Died never fire rogue triggers bypassing Hyper Armor/Guard
    /// and base RefreshVisuals never tints PBR meshes.
    /// </summary>
    private void DisconnectBaseAnimatorAndRenderer()
    {
        BaseAnimatorField?.SetValue(this, null);
        BaseBodyRendererField?.SetValue(this, null);
    }

    public void SuppressBaseBossPrimitives()
    {
        if (_capturedInitialScale && transform.localScale != _initialPrefabScale)
            transform.localScale = _initialPrefabScale;

        Transform baseCrown = transform.Find("BossVisualCrown");
        if (baseCrown != null && baseCrown.gameObject.activeSelf)
            baseCrown.gameObject.SetActive(false);

        if (animatorBridge != null && animatorBridge.Config != null && !string.IsNullOrWhiteSpace(animatorBridge.Config.monsterName))
            gameObject.name = animatorBridge.Config.monsterName;
    }

    private void LateUpdate()
    {
        if (IsSpawned && IsBoss && _capturedInitialScale && transform.localScale != _initialPrefabScale)
            SuppressBaseBossPrimitives();
    }

    public void ReapplyDifficultyAndSpeciesStats()
    {
        _speciesStatsApplied = false;
        ApplySpeciesStatMultipliers();
        if (Object != null && Object.IsValid && Object.HasStateAuthority)
        {
            NetworkMaxHealth = MaxHealth;
            CurrentHealth = MaxHealth;
            if (IsBoss && BossPoiseMax > 0f)
                BossPoiseCurrent = BossPoiseMax;
        }
    }

    private void ApplySpeciesStatMultipliers()
    {
        if (_speciesStatsApplied) return;
        _speciesStatsApplied = true;

        MonsterAnimationConfig cfg = animatorBridge != null ? animatorBridge.Config : null;
        MonsterSystemManager mgr = MonsterSystemManager.Active;
        float globalHpMult = mgr != null ? Mathf.Max(0.1f, mgr.globalHealthMultiplier) : 1.0f;
        float globalDmgMult = mgr != null ? Mathf.Max(0.1f, mgr.globalDamageMultiplier) : 1.0f;

        float hpMult = (cfg != null ? cfg.healthMultiplier : 1.0f) * globalHpMult;
        float dmgMult = (cfg != null ? cfg.damageMultiplier : 1.0f) * globalDmgMult;
        int defBonus = cfg != null ? cfg.defenseBonus : 0;

        // บันทึกตัวคูณประจำสายพันธุ์ลงบน EnemyNPC ฐาน เพื่อไม่ให้สูญหายเวลาบอสสเกล Co-op หรือ Reset กลับ 1x
        _speciesHealthMultiplier = hpMult;
        _speciesDamageMultiplier = dmgMult;
        _speciesDefenseBonus = defBonus;

        int coopCount = (IsBoss && IsSpawned) ? Mathf.Max(1, CoopPeakPlayerCount) : 1;
        int lvl = Mathf.Clamp(ScaledLevel > 0 ? ScaledLevel : (IsBoss ? 25 : 2), 1, PlayerCombat.MaxLevel);
        int baseHp, baseAtk, baseDef;
        if (IsBoss)
            ComputeBossBaseStats(lvl, out baseHp, out baseAtk, out baseDef, out _);
        else
            ComputeNormalEnemyBaseStats(lvl, out baseHp, out baseAtk, out baseDef, out _);

        float coopHp = IsBoss ? ComputeCoopBossHealthMultiplier(coopCount) : 1f;
        // Soften Co-op HP scaling on multi-boss arenas (The Unknown Trio / 3Demon) so 3 simultaneous bosses don't become an HP wall!
        BossSkillKit kitForCoop = GetBossSkillKit();
        if (IsBoss && coopHp > 1f && (kitForCoop == BossSkillKit.UnknownFrostVoid || kitForCoop == BossSkillKit.ThreeDemonsElite))
            coopHp = 1f + (coopHp - 1f) * 0.45f;
        float coopAtk = IsBoss ? ComputeCoopBossAttackMultiplier(coopCount) : 1f;
        float coopDef = IsBoss ? ComputeCoopBossDefenseMultiplier(coopCount) : 1f;
        float championHpMult = (!IsBoss && IsChampionNet) ? 1.55f : 1.0f;
        float championDmgMult = (!IsBoss && IsChampionNet) ? 1.20f : 1.0f;
        int bossTier = IsBoss ? Mathf.Max(BossDifficultyTierNet, IsHeroicNet ? 1 : 0) : 0;
        // ปรับสมดุลบอสให้ท้าทายขึ้นทุกระดับ (Normal / Heroic / Mythic+) ป้องกันผู้เล่นจับทางแล้ววิ่งยิง/ตีตายง่ายเกินไป
        GetBossDifficultyMultipliers(bossTier, out float heroicHpMult, out float heroicDmgMult, out float tierPoiseMult);
        float softenFactor = (IsBoss && (kitForCoop == BossSkillKit.UnknownFrostVoid || kitForCoop == BossSkillKit.ThreeDemonsElite)) ? 0.45f : 1.0f;

        MythicAffixKind mythicAffix = (IsBoss && bossTier >= 2)
            ? GetMythicAffix(IsSpawned ? ZoneSignature : 0, bossTier)
            : MythicAffixKind.None;
        float affixAtkMult = mythicAffix == MythicAffixKind.Molten ? 1.12f : 1.0f;
        float affixDefMult = mythicAffix == MythicAffixKind.Ironclad ? 1.18f : 1.0f;
        SetBossDifficultyMultipliers(heroicHpMult, heroicDmgMult * affixAtkMult, softenFactor, affixDefMult);

        MaxHealth = Mathf.Max(20, Mathf.RoundToInt(baseHp * hpMult * coopHp * championHpMult * heroicHpMult));
        AttackDamage = Mathf.Max(2, Mathf.RoundToInt(baseAtk * dmgMult * coopAtk * championDmgMult * heroicDmgMult * affixAtkMult));
        int rawDef = Mathf.RoundToInt(baseDef * coopDef) + defBonus + ((!IsBoss && IsChampionNet) ? 2 : 0);
        Defense = Mathf.Max(0, Mathf.RoundToInt(rawDef * affixDefMult));

        // Co-op Boss Poise Scaling (คนที่ 1–4 เพิ่ม +48%/คน, คนที่ 5–8 เพิ่ม +24%/คน เพื่อไม่ให้บอสไม่ยอม Stagger เลย)
        if (IsBoss && Object != null && Object.HasStateAuthority)
        {
            RescaleBossPoiseForCoopCount(coopCount, tierPoiseMult);
        }

        if (cfg != null)
        {
            if (cfg.attackRange >= 1.0f)
            {
                float range = cfg.attackRange;
                // เมื่อขยายขนาดบอส (เช่น 1.2x -> 2x-3x) ให้ขยายระยะตีประชิดตามรัศมีลำตัวที่ใหญ่ขึ้น เพื่อไม่ให้บอสเดินชนดันตัวผู้เล่นก่อนจะง้างตี!
                float scaleFactor = Mathf.Abs(transform.lossyScale.x) / 1.2f;
                if (IsBoss && scaleFactor > 1.08f)
                {
                    float baseRadius = (BodyCollider is CapsuleCollider cap) ? cap.radius : 0.85f;
                    range += (scaleFactor - 1f) * baseRadius * 0.90f;
                }
                AttackRange = range;
            }
            if (cfg.attackImpactDelay >= 0.05f) attackImpactDelay = cfg.attackImpactDelay;
            if (cfg.counterImpactDelay >= 0.05f) counterImpactDelay = cfg.counterImpactDelay;
        }
    }

    protected override void OnBossCoopScaleUpdated(int newCoopPeakCount)
    {
        if (!IsBoss || Object == null || !Object.IsValid || !Object.HasStateAuthority) return;
        int bossTier = Mathf.Max(BossDifficultyTierNet, IsHeroicNet ? 1 : 0);
        GetBossDifficultyMultipliers(bossTier, out _, out _, out float tierPoiseMult);
        RescaleBossPoiseForCoopCount(Mathf.Max(1, newCoopPeakCount), tierPoiseMult);
    }

    private void RescaleBossPoiseForCoopCount(int coopCount, float tierPoiseMult)
    {
        BossSkillKit kitForCoop = GetBossSkillKit();
        float basePoise = (kitForCoop == BossSkillKit.UnknownFrostVoid || kitForCoop == BossSkillKit.ThreeDemonsElite) ? 105f : 155f;
        int extraCoop = Mathf.Max(0, coopCount - 1);
        float poiseCoopMult = 1f + 0.48f * Mathf.Min(3, extraCoop) + 0.24f * Mathf.Max(0, extraCoop - 3);
        float scaledPoise = basePoise * poiseCoopMult * tierPoiseMult;
        float prevMax = BossPoiseMax > 0.1f ? BossPoiseMax : scaledPoise;
        float ratio = Mathf.Clamp01(BossPoiseCurrent / prevMax);
        BossPoiseMax = scaledPoise;
        BossPoiseCurrent = Mathf.Clamp(scaledPoise * ratio, 1f, scaledPoise);
    }

    /// <summary>
    /// Aligns TMRKKxOG's World-Space Health Bar (EnemyWorldHealthBar) &amp; LockPoint to match
    /// center-pivoted rigged monster proportions, and hides the neon personal-zone floor ring unless enabled.
    /// </summary>
    private void AlignHybridWorldUiAndRings()
    {
        Transform hpCanvas = transform.Find("EnemyWorldHealthBarCanvas");
        if (hpCanvas != null)
            hpCanvas.localPosition = new Vector3(0f, worldHealthBarLocalY, 0f);

        if (LockPoint != null && LockPoint != transform)
            LockPoint.localPosition = new Vector3(0f, lockPointLocalY, 0f);

        SyncPersonalZoneRingVisibility();
    }

    /// <summary>
    /// Disables the LineRenderer instead of destroying it so EnemyNPC.Update() never re-creates it every frame!
    /// </summary>
    private void SyncPersonalZoneRingVisibility()
    {
        if (BasePersonalZoneRingField == null) return;
        var ring = BasePersonalZoneRingField.GetValue(this) as LineRenderer;
        if (ring != null && ring.enabled != showPersonalZoneGroundRing)
            ring.enabled = showPersonalZoneGroundRing;
    }

    private MonsterArchetype GetArchetype()
    {
        return animatorBridge != null && animatorBridge.Config != null
            ? animatorBridge.Config.archetype
            : MonsterArchetype.Warrior;
    }

    /// <summary>
    /// Host-Migration safe canonical Defense calculation matching TMRKKxOG's 3-Tier Zone Scaling so StateAuthority transfer mid-Guard never resets Defense to 0.
    /// </summary>
    private int GetCanonicalBaseDefense()
    {
        int lvl = Mathf.Max(1, ScaledLevel);
        int baseDef;
        if (IsBoss)
        {
            ComputeBossBaseStats(lvl, out _, out _, out baseDef, out _);
            baseDef = Mathf.RoundToInt(baseDef * ComputeCoopBossDefenseMultiplier(Mathf.Max(1, CoopPeakPlayerCount)));
        }
        else
        {
            ComputeNormalEnemyBaseStats(lvl, out _, out _, out baseDef, out _);
        }
        int speciesDef = animatorBridge != null && animatorBridge.Config != null ? animatorBridge.Config.defenseBonus : 0;
        return Mathf.Max(0, baseDef + speciesDef);
    }

    private void CancelActiveMeleeSwing()
    {
        if (_swingRoutine != null)
        {
            StopCoroutine(_swingRoutine);
            _swingRoutine = null;
        }
        if (_parryGlintRoutine != null)
        {
            StopCoroutine(_parryGlintRoutine);
            _parryGlintRoutine = null;
        }
        _isSwinging = false;
        SetParryGlintVisible(false);
        SetBruteRingVisible(false);
    }

    /// <summary>
    /// Allows ALL 7 monster species to reactively raise Guard once per incoming player swing when Guard is off cooldown.
    /// </summary>
    private bool TryReactiveGuardAgainstIncomingSwing(PlayerCombat target, float dist)
    {
        if (target == null || target.IsDead || !target.IsHitWindowOpen) return false;
        if (IsGuarding || IsStunnedNet || _isSwinging || _isBossSlamming) return false;
        if (Time.time < _nextGuardAllowedAt) return false;
        if (dist > AttackRange + 1.85f) return false;

        int swingSeq = target.CurrentSequence;
        if (swingSeq == _lastReactiveGuardSwingSeq) return false;
        _lastReactiveGuardSwingSeq = swingSeq;

        if (Random.value < reactiveGuardChanceOnCooldown)
        {
            FaceInstant(target.transform.position);
            EnterGuardAuthority(guardDuration * 0.90f);
            return true;
        }
        return false;
    }

    // ------------------------------------------------------------------ Tactical AI Loop (State Authority)

    public override void FixedUpdateNetwork()
    {
        if (!IsSpawned || !Object.HasStateAuthority) return;

        float dt = Runner.DeltaTime;
        _currentMoveSpeed = 0f;

        if (State == NpcState.Dead)
        {
            if (_deathStamp <= 0f) _deathStamp = Time.time;
            if (IsGuarding) ExitGuardAuthority();
            if (IsStunnedNet) IsStunnedNet = false;

            if (Time.time - _deathStamp >= corpseDespawnDelay)
                Runner.Despawn(Object);
            return;
        }

        // Run base EnemyNPC's Boss Wipe 10s Cooldown & +25%/3s Regen lifecycle so BossOgre supports full Co-op Boss HUD!
        if (IsBoss && BaseTickBossCombatAndRegenMethod != null)
        {
            _bossTickArgs[0] = dt;
            BaseTickBossCombatAndRegenMethod.Invoke(this, _bossTickArgs);
            // เมื่อบอสฟื้นฟูเลือดกลับเต็ม 100% หลังจบไฟต์ ให้ปลดสถานะ Enrage และ Poise กลับเป็นปกติ
            if (CurrentHealth >= MaxHealth && State != NpcState.Chasing && State != NpcState.Attacking)
            {
                if (IsEnragedNet) IsEnragedNet = false;
                if (BossPoiseMax > 0f && BossPoiseCurrent < BossPoiseMax) BossPoiseCurrent = BossPoiseMax;
                CancelCoopSoakLocalAndRoutine(broadcastCancelIfAuthority: true);
                ResetCoopSoakCooldown(CoopSoakInitialDelaySeconds);
                ResetBossMvpSupportBaseline();
            }
        }

        // Boss Poise regeneration (refills +7/sec if boss hasn't been hit for 4.5s), Anti-Cheese HP Snapshot & Co-op Threat Table
        if (IsBoss && IsAlive)
        {
            _lastValidArenaHp = CurrentHealth;
            if (BossPoiseMax > 0f && BossPoiseCurrent < BossPoiseMax && Time.time - _lastHitStamp >= 4.5f && State != NpcState.Staggered)
                BossPoiseCurrent = Mathf.Min(BossPoiseMax, BossPoiseCurrent + 7.5f * dt);

            if ((State == NpcState.Chasing || State == NpcState.Attacking) && Time.time >= _nextThreatEvalAt)
            {
                _nextThreatEvalAt = Time.time + 3.5f;
                TickBossThreatTableAuthority();
            }

            if ((State == NpcState.Chasing || State == NpcState.Attacking))
                CaptureBossSupportBaselineIfNeeded();
            TickCoopSoakMechanicAuthority();
        }

        // 1. Staggered (from Friend's Perfect Parry -> NpcState.Staggered)
        if (State == NpcState.Staggered)
        {
            TickParryStaggeredAuthority();
            return;
        }

        // 2. Stunned (from Combo 3 Guard Break)
        if (IsStunnedNet)
        {
            if (Time.time >= _stunUntil)
                IsStunnedNet = false;
            return;
        }

        // 3. Active Guard Stance
        if (IsGuarding)
        {
            PlayerCombat guardTarget = ResolveCurrentTarget();
            if (guardTarget != null && !guardTarget.IsDead)
                FaceTowards(guardTarget.transform.position, dt);

            if (Time.time >= _guardUntil || guardTarget == null || guardTarget.IsDead || SafeZone.IsPlayerInAnySafeZone(guardTarget))
                ExitGuardAuthority();
            return;
        }

        // 3.5 Hibernation (Sleep) เมื่อไม่มีผู้เล่นใดอยู่ในรัศมี 65m ช่วยลด CPU/Raycast ของเครื่อง Host ตอน 5-10 คน
        if (CheckShouldHibernate())
        {
            return;
        }

        // 4. Normal States
        switch (State)
        {
            case NpcState.Idle: TickIdleAuthority(dt); break;
            case NpcState.Patrol: TickPatrolAuthority(dt); break;
            case NpcState.Chasing: TickChasingAuthority(dt); break;
            case NpcState.Attacking: TickAttackingAuthority(dt); break;
            case NpcState.Returning: TickReturningAuthority(dt); break;
        }

        if (IsSpawned && Object != null && Object.IsValid && State != NpcState.Dead)
        {
            Vector3 pos = transform.position;
            if (ResolveObstaclePenetrationLocal(ref pos))
            {
                SnapToGround(ref pos, searchUp: 2.5f, searchDown: 10.0f);
                transform.position = pos;
            }
        }
    }

    public override void Render()
    {
        if (!IsSpawned) return;

        // Keep base EnemyNPC's orange floor ring hidden every frame unless explicitly enabled
        if (!showPersonalZoneGroundRing)
            SyncPersonalZoneRingVisibility();

        // บังคับเข้าท่าตายเสมอ (ป้องกันทุกกรณีที่ HandleBaseOnDeath พลาดหรือ Animator ถูกพัก) และค่อยๆ จมศพลงพื้นช่วง 0.95 วิสุดท้าย
        if (State == NpcState.Dead)
        {
            if (animatorBridge != null)
            {
                if (!animatorBridge.IsDead || !animatorBridge.IsInDeathState)
                    animatorBridge.SetDead(true);
                animatorBridge.SetWorldSpeed(0f);
                if (IsBoss && GetBossSkillKit() == BossSkillKit.DragonFlyInferno)
                    animatorBridge.SetHoverAltitudeWorld(0f);
            }
            SetGuardVfxVisible(false);
            SetStunVfxVisible(false);
            SetParryGlintVisible(false);
            SetBruteRingVisible(false);

            _localDeathElapsed += Time.deltaTime;
            float sinkStart = Mathf.Max(0.8f, corpseDespawnDelay - 0.95f);
            if (_localDeathElapsed > sinkStart && animatorBridge != null && animatorBridge.VisualRoot != null)
            {
                float sinkStep = 1.65f * Time.deltaTime / Mathf.Max(0.01f, Mathf.Abs(transform.lossyScale.y));
                animatorBridge.VisualRoot.localPosition -= new Vector3(0f, sinkStep, 0f);
            }
            if (_roleSignifierRoot != null && _roleSignifierRoot.activeSelf)
                _roleSignifierRoot.SetActive(false);
            return;
        }

        if (_roleSignifierRoot != null && _roleSignifierRoot.activeSelf)
            _roleSignifierRoot.transform.Rotate(0f, 65f * Time.deltaTime, 0f, Space.Self);

        // DragonFly True Flying Sky Dragon: keeps hovering smoothly aloft (higher in Phase 2!) while alive
        if (IsBoss && GetBossSkillKit() == BossSkillKit.DragonFlyInferno)
            animatorBridge?.SetHoverAltitudeWorld(IsEnragedNet ? 1.05f : 0.65f);

        // ซิงก์สถานะพื้นฐานของ Animator & Stun VFX เสมอ (ต้นทุนต่ำมาก) เพื่อไม่ให้ _isCombat / StunVFX ค้างเมื่อผู้เล่นวิ่งออกเกิน 45m
        bool parriedStaggerNow = State == NpcState.Staggered;
        bool stunnedOrParriedNow = IsStunnedNet || parriedStaggerNow;
        bool inCombatNow = State == NpcState.Chasing || State == NpcState.Attacking || IsGuarding || parriedStaggerNow;
        SetStunVfxVisible(stunnedOrParriedNow);
        if (animatorBridge != null)
        {
            animatorBridge.SetCombat(inCombatNow);
            animatorBridge.SetStunned(stunnedOrParriedNow);
        }

        // Client-side LOD: ข้ามการขยับเอฟเฟกต์โล่/มึนงงสำหรับมอนสเตอร์ที่อยู่ไกลเกิน 45m
        if (!IsBoss && MultiplayerPerformanceManager.GetDistanceSqrToFocus(transform.position) > 45f * 45f)
            return;

        // Animate Guard VFX pulse (properly scaled by _vfxHeightScale so Slime shield stays small and BossOgre shield stays huge!)
        if (_guardVfxRoot != null && _guardVfxRoot.activeSelf)
        {
            float hs = Mathf.Clamp(_vfxHeightScale, 0.50f, 1.50f);
            if (_guardShieldMesh != null)
            {
                float pulse = 1f + Mathf.Sin(Time.time * 7f) * 0.04f;
                _guardShieldMesh.localScale = new Vector3(1.10f * hs * pulse, 1.25f * hs * pulse, 0.35f * hs * pulse);
            }
            if (_guardRingMesh != null)
            {
                float r = (1.60f + Mathf.Sin(Time.time * 5f) * 0.08f) * hs;
                _guardRingMesh.localScale = new Vector3(r, 0.02f, r);
            }
        }

        // Animate Stun halo orbit above head so Guard Break is unmistakably clear
        if (_stunVfxRoot != null && _stunVfxRoot.activeSelf && _stunOrbitPivot != null)
        {
            _stunOrbitPivot.Rotate(0f, 240f * Time.deltaTime, 0f, Space.Self);
        }

        if (animatorBridge == null) return;

        bool parriedStagger = State == NpcState.Staggered;
        bool stunnedOrParried = IsStunnedNet || parriedStagger;
        bool inCombat = State == NpcState.Chasing || State == NpcState.Attacking || IsGuarding || parriedStagger;

        SetStunVfxVisible(stunnedOrParried);
        animatorBridge.SetCombat(inCombat);
        animatorBridge.SetStunned(stunnedOrParried);

        // กันอนิเมชัน Attack/Skill_Cast ค้างลูปบนทั้ง Host และ Remote Clients เมื่อบอสกลับสู่ Idle/Patrol/Returning
        bool passiveState = State == NpcState.Idle || State == NpcState.Returning || State == NpcState.Patrol;
        if (passiveState && !_isSwinging && !_isBossSlamming && animatorBridge.IsInAttackOrSkillState)
        {
            _stuckNonCombatAnimTimer += Time.deltaTime;
            if (_stuckNonCombatAnimTimer >= 0.25f)
            {
                _stuckNonCombatAnimTimer = 0f;
                animatorBridge.ForceReturnToLocomotion(0.15f);
            }
        }
        else
        {
            _stuckNonCombatAnimTimer = 0f;
        }

        if (IsGuarding || stunnedOrParried || _isSwinging)
        {
            animatorBridge.SetWorldSpeed(0f);
            return;
        }

        if (Object.HasStateAuthority)
        {
            // Allow Attacking state to blend Walk animation when Combat Strafe is active!
            bool movingState = State == NpcState.Patrol || State == NpcState.Chasing || State == NpcState.Returning || State == NpcState.Attacking;
            animatorBridge.SetWorldSpeed(movingState ? _currentMoveSpeed : 0f);
        }
        else
        {
            if (State == NpcState.Idle)
                animatorBridge.SetWorldSpeed(0f);
            else
                animatorBridge.UpdateSpeedFromTransform(Time.deltaTime);
        }
    }

    private void TickParryStaggeredAuthority()
    {
        // Cancel any active melee swing immediately when Perfect Parried!
        CancelActiveMeleeSwing();
        if (IsGuarding) ExitGuardAuthority();

        float staggerEnd = BaseStaggerEndTimeField != null ? (float)BaseStaggerEndTimeField.GetValue(this) : 0f;
        if (Time.time < staggerEnd) return;

        PlayerCombat target = ResolveCurrentTarget();
        if (target != null && !target.IsDead && !SafeZone.IsPlayerInAnySafeZone(target))
        {
            State = NpcState.Chasing;
        }
        else
        {
            _idleTimer = 0.5f;
            State = NpcState.Idle;
        }
    }

    private void TickIdleAuthority(float dt)
    {
        if (TryAcquireSoloTarget()) return;

        _idleTimer -= dt;
        if (_idleTimer <= 0f && personalPatrolRadius > 0.4f)
        {
            Vector2 rnd = Random.insideUnitCircle * personalPatrolRadius;
            Vector3 candidate = HomePosition + new Vector3(rnd.x, 0f, rnd.y);
            SnapToGround(ref candidate, searchUp: 3.5f, searchDown: 12.0f);
            if (!SafeZone.IsPointInAnySafeZone(candidate, 0.8f))
            {
                _patrolDest = candidate;
                _hasPatrolDest = true;
                State = NpcState.Patrol;
            }
            else
            {
                _idleTimer = 1.5f;
            }
        }
    }

    private void TickPatrolAuthority(float dt)
    {
        if (TryAcquireSoloTarget()) return;
        if (IsMovementAnimationLocked()) return;

        if (!_hasPatrolDest)
        {
            State = NpcState.Idle;
            return;
        }

        if (MoveTowardsLocal(_patrolDest, walkMoveSpeed, dt) <= 0.35f)
        {
            _hasPatrolDest = false;
            _idleTimer = Random.Range(personalIdleWait.x, personalIdleWait.y);
            State = NpcState.Idle;
        }
    }

    private void TickChasingAuthority(float dt)
    {
        PlayerCombat target = ResolveCurrentTarget();
        if (target == null || target.IsDead || SafeZone.IsPlayerInAnySafeZone(target) || IsBossTargetOutsideArena(target))
        {
            // สำหรับบอสในโหมด Co-op: หากเป้าหมายหลักตาย เข้า Safe Zone หรือหนีออกนอกลานบอส ให้สลับไปหาผู้ร่วมสู้คนอื่นในลานก่อน (ถ้าไม่มีให้รีเซ็ตไฟต์ทันที)
            if (IsBoss && TrySwitchBossTargetLocal(out PlayerCombat nextTarget))
            {
                target = nextTarget;
            }
            else
            {
                BeginReturnAuthority();
                return;
            }
        }

        // First combat engagement Intro Roar for World Bosses!
        if (IsBoss && !_bossIntroPlayed)
        {
            _bossIntroPlayed = true;
            if (_bossFightStartStamp <= 0f) _bossFightStartStamp = Time.time;
            FaceInstant(target.transform.position);
            RPC_BossIntroRoar();
        }

        // Strict Anti-Slide: NEVER move feet while Attack or Hit_React animation is still playing!
        if (IsMovementAnimationLocked())
        {
            FaceTowards(target.transform.position, dt * 0.45f);
            return;
        }

        if (PlanarDistance(transform.position, HomePosition) > personalLeashRadius)
        {
            BeginReturnAuthority();
            return;
        }

        float dist = PlanarDistance(transform.position, target.transform.position);

        // Allow ALL 7 monsters to reactively raise Guard when player swings in close range!
        if (TryReactiveGuardAgainstIncomingSwing(target, dist))
            return;

        // Normal Camp Ranged / Support Shaman AI (non-boss mixed camp roles!)
        if (!IsBoss && !IsGuarding && !IsStunnedNet && !_isSwinging && Time.time >= _nextRangedOrSupportAt)
        {
            MonsterCombatRole role = GetEffectiveCombatRole();
            if (role == MonsterCombatRole.SupportShaman && TryStartSupportHealAuthority())
                return;
            if ((role == MonsterCombatRole.RangedCaster || role == MonsterCombatRole.SupportShaman) &&
                dist >= 3.4f && dist <= GetRangedAttackRange() && HasClearLineLocal(target.transform.position))
            {
                StartRangedProjectileAuthority(target);
                return;
            }
        }

        // Skirmisher Archetype (Goblin / Slime): Gap-Closer Lunge when player kites in mid-range!
        MonsterArchetype arch = GetArchetype();
        if (arch == MonsterArchetype.Skirmisher &&
            GetEffectiveCombatRole() == MonsterCombatRole.Melee &&
            Time.time >= _nextAttackAt &&
            Time.time >= _nextLungeAllowedAt &&
            dist > AttackRange * 1.15f &&
            dist <= AttackRange + 3.2f &&
            HasClearLineLocal(target.transform.position))
        {
            _nextLungeAllowedAt = Time.time + 4.5f;
            StartSkirmisherLungeAuthority(target);
            return;
        }

        if (dist <= AttackRange && HasClearLineLocal(target.transform.position))
        {
            State = NpcState.Attacking;
            return;
        }

        // True Phase 2 Ultimate Skill (unlocked at <= 50% HP / Enraged! ขยายระยะเป็น 30m เพื่อลงโทษสายวิ่งหนี)
        if (IsBoss && IsEnragedNet && !IsGuarding && !IsStunnedNet && !_isBossSlamming &&
            Time.time >= _nextBossPhase2UltAt && dist <= 30.0f)
        {
            StartBossPhase2UltimateAuthority(target);
            return;
        }

        if (IsBoss && !IsGuarding && !IsStunnedNet && !_isBossSlamming &&
            Time.time >= _nextBossSlamAt && HasClearLineLocal(target.transform.position))
        {
            float primaryRange = GetBossPrimarySkillTriggerRange();
            if (dist <= primaryRange)
            {
                StartBossPrimarySkillAuthority(target);
                return;
            }
        }

        // Secondary boss skills also fire proactively during Chasing so ALL 5 bosses feel active and dangerous!
        if (IsBoss && !IsGuarding && !IsStunnedNet && !_isBossSlamming &&
            Time.time >= _nextBossCleaveAt && HasClearLineLocal(target.transform.position))
        {
            BossSkillKit kit = GetBossSkillKit();
            if ((kit == BossSkillKit.UnknownFrostVoid && dist >= 3.0f && dist <= 24.0f) ||
                (kit == BossSkillKit.DragonFlyInferno && dist <= 28.0f) ||
                (kit == BossSkillKit.ThreeDemonsElite && dist <= 24.0f) ||
                (kit != BossSkillKit.DefaultOgre && dist <= GetBossSecondarySkillTriggerRange()))
            {
                StartBossSecondarySkillAuthority(target);
                return;
            }
        }

        // Goblin Living World Ecology: briefly flee away when critically injured (< 24% HP) to regroup!
        if (!IsBoss && Time.time < _goblinFleeUntil)
        {
            Vector3 away = transform.position - target.transform.position;
            away.y = 0f;
            if (away.sqrMagnitude > 0.01f)
            {
                Vector3 fleeGoal = transform.position + away.normalized * 6.5f;
                MoveTowardsLocal(fleeGoal, runMoveSpeed * 1.28f, dt);
                return;
            }
        }

        // Hold preferred spacing for Ranged Casters so they actually kite/cast instead of face-tanking!
        if (!IsBoss && GetEffectiveCombatRole() == MonsterCombatRole.RangedCaster && dist <= GetRangedAttackRange() * 0.78f && dist >= 4.2f)
        {
            FaceTowards(target.transform.position, dt);
            return;
        }

        float chaseSpd;
        if (IsBoss)
        {
            // บอสไม่โดนลดความเร็วแบบ Brute ทั่วไป + มี Anti-Kite Surge เร่งพุ่งไล่เมื่อผู้เล่นวิ่งทิ้งระยะ 10–30m เพื่อดื่มยา
            chaseSpd = runMoveSpeed * 1.15f;
            if (IsEnragedNet) chaseSpd *= 1.22f;
            if (dist >= 10.0f && dist <= 30.0f && Time.time >= _nextBossAntiKiteSurgeAt)
            {
                _bossAntiKiteSurgeUntil = Time.time + 1.40f;
                _nextBossAntiKiteSurgeAt = Time.time + (IsEnragedNet ? 3.8f : 5.2f);
                RPC_MonsterSpeciesCallout("RELENTLESS!", new Color(1.0f, 0.42f, 0.18f, 1f));
            }
            if (Time.time < _bossAntiKiteSurgeUntil)
                chaseSpd *= 1.40f;
        }
        else
        {
            chaseSpd = arch == MonsterArchetype.Skirmisher ? runMoveSpeed * 1.22f
                     : (arch == MonsterArchetype.Brute ? runMoveSpeed * 0.85f : runMoveSpeed);
            if (IsEnragedNet) chaseSpd *= 1.18f;
        }
        MoveTowardsLocal(target.transform.position, chaseSpd, dt);
        // Heavy Footstep Dust for giant bosses / golems while running
        if (Time.time >= _nextFootstepDustAt && (IsBoss || (animatorBridge?.Config != null && animatorBridge.Config.targetWorldHeight >= 3.2f)))
        {
            _nextFootstepDustAt = Time.time + 0.42f;
            Vector3 dustPos = new Vector3(transform.position.x, transform.position.y - GetGroundPivotHeight(), transform.position.z);
            BossVfxFactory.SpawnFootstepDust(dustPos, IsBoss ? 1.15f : 0.8f);
        }
    }

    private void TickAttackingAuthority(float dt)
    {
        PlayerCombat target = ResolveCurrentTarget();
        if (target == null || target.IsDead || SafeZone.IsPlayerInAnySafeZone(target) || IsBossTargetOutsideArena(target))
        {
            // สำหรับบอสในโหมด Co-op: สลับเป้าหมายไปยังผู้ร่วมสู้คนอื่นที่ยังมีชีวิตในลานบอสแทนการยกเลิกไฟต์ (ถ้าไม่มีผู้เล่นในลานให้หยุดโจมตีและกลับจุดเกิด)
            if (IsBoss && TrySwitchBossTargetLocal(out PlayerCombat nextTarget))
            {
                target = nextTarget;
            }
            else
            {
                BeginReturnAuthority();
                return;
            }
        }

        // Strict Anti-Slide: plant feet until Attack, Boss Slam & Hit_React finish completely!
        if (IsMovementAnimationLocked())
        {
            FaceTowards(target.transform.position, dt * 0.40f);
            return;
        }

        float dist = PlanarDistance(transform.position, target.transform.position);
        if (dist > AttackRange * 1.28f || !HasClearLineLocal(target.transform.position))
        {
            State = NpcState.Chasing;
            return;
        }

        // All 7 monsters can reactively raise Guard when the player swings (even during attack cooldown!)
        if (TryReactiveGuardAgainstIncomingSwing(target, dist))
            return;

        MonsterArchetype arch = GetArchetype();

        // True Phase 2 Ultimate Skill at close range too!
        if (IsBoss && IsEnragedNet && !IsGuarding && !IsStunnedNet && !_isBossSlamming &&
            Time.time >= _nextBossPhase2UltAt)
        {
            StartBossPhase2UltimateAuthority(target);
            return;
        }

        if (IsBoss && !IsGuarding && !IsStunnedNet && !_isBossSlamming &&
            Time.time >= _nextBossCleaveAt &&
            ((IsEnragedNet && dist <= GetBossSecondarySkillTriggerRange()) ||
             HasPlayerFlankingBehind(bossCleaveRadius) ||
             (GetBossSkillKit() != BossSkillKit.DefaultOgre && dist <= GetBossSecondarySkillTriggerRange())))
        {
            StartBossSecondarySkillAuthority(target);
            return;
        }

        if (IsBoss && !IsGuarding && !IsStunnedNet && !_isBossSlamming && Time.time >= _nextBossSlamAt)
        {
            StartBossPrimarySkillAuthority(target);
            return;
        }

        if (Time.time >= _nextAttackAt)
        {
            FaceInstant(target.transform.position);
            int idx = animatorBridge != null ? animatorBridge.PickNextAttackIndex() : 0;
            StartMeleeSwingAuthority(target, idx, isCounter: false, isHeavyBrute: arch == MonsterArchetype.Brute);
            return;
        }

        // Combat Strafe / Footwork during Attack Cooldown (feels alive instead of staring robotically!)
        if (enableCombatStrafe)
        {
            TickCombatStrafeAuthority(target, dist, arch, dt);
        }
        else
        {
            FaceTowards(target.transform.position, dt);
        }
    }

    private void TickCombatStrafeAuthority(PlayerCombat target, float currentDist, MonsterArchetype arch, float dt)
    {
        if (Time.time >= _nextStrafeFlipAt)
        {
            _strafeDirSign = -_strafeDirSign;
            _nextStrafeFlipAt = Time.time + Random.Range(1.8f, 3.2f);
        }

        Vector3 toTarget = target.transform.position - transform.position;
        toTarget.y = 0f;
        if (toTarget.sqrMagnitude < 0.01f) return;
        Vector3 dirToTarget = toTarget.normalized;

        // Tangent circle-step + spacing correction well inside player's 2.65m / 3.25m melee reach!
        Vector3 tangent = new Vector3(-dirToTarget.z, 0f, dirToTarget.x) * _strafeDirSign;
        float maxPlayerReach = IsBoss ? 2.55f : 2.05f;
        float idealDist = Mathf.Min(AttackRange * 0.80f, maxPlayerReach);
        float radialAdjust = Mathf.Clamp((currentDist - idealDist) * 0.65f, -0.45f, 0.45f);
        Vector3 moveDir = (tangent + dirToTarget * radialAdjust);
        moveDir.y = 0f;
        if (moveDir.sqrMagnitude < 0.001f) return;
        moveDir.Normalize();

        float strafeSpeed = walkMoveSpeed * combatStrafeSpeedFactor * (arch == MonsterArchetype.Skirmisher ? 1.30f : 1.0f);
        Vector3 pos = transform.position;
        if (ProbeObstacleLocal(pos, moveDir, 1.15f, out _))
        {
            // Flip strafe direction cleanly if hitting a rock/wall
            _strafeDirSign = -_strafeDirSign;
            _nextStrafeFlipAt = Time.time + 1.5f;
            FaceTowards(target.transform.position, dt);
            return;
        }

        Vector3 sep = ComputeSeparation(pos);
        Vector3 finalDir = (moveDir + sep * 0.45f);
        finalDir.y = 0f;
        if (finalDir.sqrMagnitude > 0.001f) finalDir.Normalize();

        Vector3 nextPos = pos + finalDir * (strafeSpeed * dt);
        ResolveObstaclePenetrationLocal(ref nextPos);
        EnforceSafeZoneLocal(ref nextPos);
        nextPos.y = pos.y;
        SnapToGround(ref nextPos, searchUp: 3.0f, searchDown: 12.0f);

        transform.position = nextPos;
        if (dt > 0.0001f)
            _currentMoveSpeed = PlanarDistance(pos, nextPos) / dt;

        // Always keep eyes & chest facing the player while circling!
        FaceTowards(target.transform.position, dt * 1.35f);
    }

    private void StartSkirmisherLungeAuthority(PlayerCombat target)
    {
        if (!IsAlive || target == null) return;
        FaceInstant(target.transform.position);
        State = NpcState.Attacking;

        // Smooth gap-closing lunge stop right inside AttackRange (capped to 1.8m so player can always react and Block/Parry!)
        Vector3 toTarget = target.transform.position - transform.position;
        toTarget.y = 0f;
        float d = toTarget.magnitude;
        if (d > AttackRange * 0.85f)
        {
            Vector3 dir = toTarget / d;
            float lungeDist = Mathf.Min(d - AttackRange * 0.72f, 1.8f);
            Vector3 dest = transform.position + dir * lungeDist;
            if (!SafeZone.IsPointInAnySafeZone(dest, 0.8f))
            {
                ResolveObstaclePenetrationLocal(ref dest);
                SnapToGround(ref dest, searchUp: 3.0f, searchDown: 12.0f);
                transform.position = dest;
            }
        }

        int idx = animatorBridge != null ? animatorBridge.PickNextAttackIndex() : 0;
        StartMeleeSwingAuthority(target, idx, isCounter: false, isHeavyBrute: false);
    }

    private void TickReturningAuthority(float dt)
    {
        // สำหรับบอส: หากระหว่างเดินกลับยังมีผู้ร่วมสู้ที่ยังมีชีวิตอยู่ในลานบอส ให้หันกลับไปสู้ต่อทันที
        if (IsBoss && CountActiveBossParticipants() > 0 && TrySwitchBossTargetLocal(out _))
        {
            State = NpcState.Chasing;
            return;
        }

        if (IsMovementAnimationLocked()) return;

        float remaining = MoveTowardsLocal(HomePosition, returnMoveSpeed, dt);
        if (remaining <= 0.45f)
        {
            FinishReturnHome();
            return;
        }

        // Stuck-recovery: if trapped behind U-shaped geometry on friend's map for > 3.5s, snap home cleanly
        if (PlanarDistance(transform.position, _lastReturnCheckPos) < 0.25f)
        {
            _returnStuckTimer += dt;
            if (_returnStuckTimer >= 3.5f)
            {
                Vector3 homePos = HomePosition;
                SnapToGround(ref homePos, searchUp: 4.0f, searchDown: 15.0f);
                transform.position = homePos;
                FinishReturnHome();
            }
        }
        else
        {
            _returnStuckTimer = 0f;
            _lastReturnCheckPos = transform.position;
        }
    }

    private void FinishReturnHome()
    {
        StopAllCombatRoutines();
        animatorBridge?.ForceReturnToLocomotion(0.15f);
        // มอนสเตอร์ทั่วไปรีเซ็ตเลือดเต็มเมื่อกลับถึงจุดเกิด ส่วนบอสปล่อยให้ระบบ Boss 10s Cooldown + Gradual Regen (+25%/3s) ของ EnemyNPC จัดการ
        if (!IsBoss)
        {
            CurrentHealth = MaxHealth;
            if (IsEnragedNet) IsEnragedNet = false;
        }
        else
        {
            _bossIntroPlayed = false;
            if (BossPoiseMax > 0f) BossPoiseCurrent = BossPoiseMax;
            _lastHitStamp = -100f;
            DespawnSummonedMinionsAuthority();
            ClearActiveArenaGimmick();
            RPC_MonsterSpeciesCallout("BOSS RESET", new Color(0.85f, 0.85f, 0.92f, 1f));
        }
        TargetId = default;
        _consecutiveHits = 0;
        _returnStuckTimer = 0f;
        _idleTimer = Random.Range(personalIdleWait.x, personalIdleWait.y);
        State = NpcState.Idle;
    }

    /// <summary>
    /// ค้นหาผู้เล่นที่ยังมีชีวิตและอยู่นอก Safe Zone ภายในลานบอส เพื่อสลับเป้าหมายในโหมด Co-op โดยไม่รีเซ็ตเลือดบอส
    /// </summary>
    private bool TrySwitchBossTargetLocal(out PlayerCombat nextTarget)
    {
        nextTarget = null;
        if (!IsBoss) return false;

        ResolveBossArenaBounds(out Vector3 arenaCenter, out float arenaRadius);
        float limit = Mathf.Max(personalLeashRadius, arenaRadius + 4.0f);
        float bestScore = float.NegativeInfinity;

        for (int i = 0; i < PlayerCombat.All.Count; i++)
        {
            var p = PlayerCombat.All[i];
            if (p == null || !p.IsSpawned || p.IsDead || SafeZone.IsPlayerInAnySafeZone(p)) continue;
            if (PlanarDistance(p.transform.position, arenaCenter) > limit) continue;

            PlayerRef pRef = p.Object != null && p.Object.IsValid ? p.Object.StateAuthority : PlayerRef.None;
            float share = pRef != PlayerRef.None ? GetPlayerDamageShare(pRef) : 0f;
            float dist = PlanarDistance(transform.position, p.transform.position);
            float score = (share * 500f) - dist;
            if (score > bestScore)
            {
                bestScore = score;
                nextTarget = p;
            }
        }

        if (nextTarget != null)
        {
            TargetId = nextTarget.Object.Id;
            return true;
        }
        return false;
    }

    private bool IsBossTargetOutsideArena(PlayerCombat target)
    {
        if (!IsBoss || target == null) return false;
        ResolveBossArenaBounds(out Vector3 arenaCenter, out float arenaRadius);
        float limit = Mathf.Max(personalLeashRadius, arenaRadius + 5.0f);
        return PlanarDistance(target.transform.position, arenaCenter) > limit;
    }

    private void BeginReturnAuthority()
    {
        StopAllCombatRoutines();
        animatorBridge?.ForceReturnToLocomotion(0.15f);
        if (IsGuarding) ExitGuardAuthority();
        TargetId = default;
        _consecutiveHits = 0;
        _returnStuckTimer = 0f;
        _lastReturnCheckPos = transform.position;
        State = NpcState.Returning;
    }

    private bool IsMovementAnimationLocked()
    {
        if (_isSwinging || _isBossSlamming || Time.time < _attackLockUntil || Time.time < _hitFlinchUntil)
            return true;
        if (animatorBridge != null && (animatorBridge.IsInAttackState || animatorBridge.IsInHitState))
            return true;
        return false;
    }

    // ------------------------------------------------------------------ Melee Swing (Impact-Timed, Dodgeable & Parry Telegraph)

    private void StartMeleeSwingAuthority(PlayerCombat target, int attackIndex, bool isCounter, bool isHeavyBrute = false)
    {
        if (!IsAlive || target == null) return;
        if (_swingRoutine != null) StopCoroutine(_swingRoutine);

        _isSwinging = true;
        float cdScale = IsEnragedNet ? (IsBoss ? 0.70f : 0.78f) : (IsBoss ? 0.86f : 1.0f);
        float heavyExtra = isHeavyBrute ? (IsBoss ? 0.18f : 0.55f) : 0f;
        _attackLockUntil = Time.time + (minAttackAnimLock * cdScale);
        _nextAttackAt = Time.time + ((AttackCooldown + heavyExtra) * cdScale);
        // Only lock un-interruptible hyper-armor during Counter-Attack so Brutes/Boss can still raise Guard after hitsBeforeGuard hits!
        if (isCounter)
            _hyperArmorUntil = Time.time + 1.15f;

        RPC_MonsterPlayAttack(attackIndex, isCounter);
        _swingRoutine = StartCoroutine(MeleeSwingImpactRoutine(target, isCounter, isHeavyBrute));
    }
}
