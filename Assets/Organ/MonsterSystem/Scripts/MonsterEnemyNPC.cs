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
    private int _lastValidArenaHp;
    private Transform _strikeBone;
    private TrailRenderer _weaponTrail;
    private ParticleSystem _championAuraPs;
    private GameObject _activeArenaGimmickGo;
    private Coroutine _arenaGimmickRoutine;
    private float _nextFootstepDustAt;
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

        ApplySpeciesStatMultipliers();
        AlignHybridWorldUiAndRings();

        float spawnPivotH = GetGroundPivotHeight();
        animatorBridge?.SetExpectedGroundPivotHeight(spawnPivotH);

        if (Object.HasStateAuthority)
        {
            // Preserve CampId when spawned inside SandboxWorldSpawner (e.g. Camp 1) so Camp Clear Chest & Minimap work!
            // (MonsterSpawnZone explicitly sets CampId = 0 for standalone solo-pull zones.)
            // Always prefer the HIGHEST walkable arena deck (e.g. Colosseum slab Y=6.20 over hidden grass Y=5.00 underneath!)
            Vector3 grounded = transform.position;
            float approxFloor = grounded.y - Mathf.Min(1.2f, spawnPivotH);
            grounded.y = approxFloor + spawnPivotH;
            if (SnapToGround(ref grounded, searchUp: 6.5f, searchDown: 12.0f, preferHighestDeck: true))
            {
                transform.position = grounded;
            }
            else
            {
                float floorY = SandboxWorldSpawner.SampleGroundY(grounded, approxFloor);
                transform.position = new Vector3(grounded.x, floorY + spawnPivotH, grounded.z);
            }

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
            if (!IsBoss && !IsChampionNet && Random.value < 0.15f)
            {
                IsChampionNet = true;
            }
            if (IsBoss)
            {
                BossSkillKit k = GetBossSkillKit();
                bool isTrio = k == BossSkillKit.UnknownFrostVoid || k == BossSkillKit.ThreeDemonsElite;
                BossPoiseMax = isTrio ? 100f : 145f;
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

        _localDeathElapsed = 0f;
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
            animatorBridge?.SetHoverAltitudeWorld(IsEnragedNet ? 2.45f : 1.65f);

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
        float heroicHpMult = bossTier >= 2 ? 2.45f : (bossTier == 1 ? 1.55f : 1.0f);
        float heroicDmgMult = bossTier >= 2 ? 1.45f : (bossTier == 1 ? 1.25f : 1.0f);
        float softenFactor = (IsBoss && (kitForCoop == BossSkillKit.UnknownFrostVoid || kitForCoop == BossSkillKit.ThreeDemonsElite)) ? 0.45f : 1.0f;
        SetBossDifficultyMultipliers(heroicHpMult, heroicDmgMult, softenFactor);

        MythicAffixKind mythicAffix = (IsBoss && bossTier >= 2)
            ? GetMythicAffix(IsSpawned ? ZoneSignature : 0, bossTier)
            : MythicAffixKind.None;
        float affixAtkMult = mythicAffix == MythicAffixKind.Molten ? 1.12f : 1.0f;
        float affixDefMult = mythicAffix == MythicAffixKind.Ironclad ? 1.18f : 1.0f;

        MaxHealth = Mathf.Max(20, Mathf.RoundToInt(baseHp * hpMult * coopHp * championHpMult * heroicHpMult));
        AttackDamage = Mathf.Max(2, Mathf.RoundToInt(baseAtk * dmgMult * coopAtk * championDmgMult * heroicDmgMult * affixAtkMult));
        int rawDef = Mathf.RoundToInt(baseDef * coopDef) + defBonus + ((!IsBoss && IsChampionNet) ? 2 : 0);
        Defense = Mathf.Max(0, Mathf.RoundToInt(rawDef * affixDefMult));

        // Co-op Boss Poise Scaling so 3-4 players cannot stunlock a Boss endlessly!
        if (IsBoss && Object != null && Object.HasStateAuthority)
        {
            float basePoise = (kitForCoop == BossSkillKit.UnknownFrostVoid || kitForCoop == BossSkillKit.ThreeDemonsElite) ? 100f : 145f;
            float tierPoiseMult = bossTier >= 2 ? 1.50f : (bossTier == 1 ? 1.25f : 1.0f);
            float scaledPoise = basePoise * (1f + 0.45f * Mathf.Max(0, coopCount - 1)) * tierPoiseMult;
            float prevMax = BossPoiseMax > 0.1f ? BossPoiseMax : scaledPoise;
            float ratio = Mathf.Clamp01(BossPoiseCurrent / prevMax);
            BossPoiseMax = scaledPoise;
            BossPoiseCurrent = Mathf.Clamp(scaledPoise * ratio, 1f, scaledPoise);
        }

        if (cfg != null)
        {
            if (cfg.attackRange >= 1.0f) AttackRange = cfg.attackRange;
            if (cfg.attackImpactDelay >= 0.05f) attackImpactDelay = cfg.attackImpactDelay;
            if (cfg.counterImpactDelay >= 0.05f) counterImpactDelay = cfg.counterImpactDelay;
        }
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

        // Smooth corpse sink into ground during final 0.9s before despawn (no abrupt pop-out!)
        if (State == NpcState.Dead)
        {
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
            animatorBridge?.SetHoverAltitudeWorld(IsEnragedNet ? 2.45f : 1.65f);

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

        bool dead = State == NpcState.Dead;
        bool parriedStagger = !dead && State == NpcState.Staggered;
        bool stunnedOrParried = !dead && (IsStunnedNet || parriedStagger);
        bool inCombat = !dead && (State == NpcState.Chasing || State == NpcState.Attacking || IsGuarding || parriedStagger);

        SetStunVfxVisible(stunnedOrParried);
        animatorBridge.SetCombat(inCombat);
        animatorBridge.SetStunned(stunnedOrParried);
        if (dead && !animatorBridge.IsDead)
            animatorBridge.SetDead(true);

        if (dead || IsGuarding || stunnedOrParried || _isSwinging)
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
        if (target == null || target.IsDead || SafeZone.IsPlayerInAnySafeZone(target))
        {
            // สำหรับบอสในโหมด Co-op: หากเป้าหมายหลักตายหรือเข้า Safe Zone ให้สลับไปหาผู้ร่วมสู้คนถัดไปที่ยังมีชีวิตก่อน (ไม่ยกเลิกไฟต์และไม่รีเซ็ตเลือด)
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

        // True Phase 2 Ultimate Skill (unlocked at <= 50% HP / Enraged!)
        if (IsBoss && IsEnragedNet && !IsGuarding && !IsStunnedNet && !_isBossSlamming &&
            Time.time >= _nextBossPhase2UltAt && dist <= 22.0f)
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
            if ((kit == BossSkillKit.UnknownFrostVoid && dist >= 3.0f && dist <= 15.0f) ||
                (kit == BossSkillKit.DragonFlyInferno && dist <= 18.0f) ||
                (kit == BossSkillKit.ThreeDemonsElite && dist <= 16.0f) ||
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

        float chaseSpd = arch == MonsterArchetype.Skirmisher ? runMoveSpeed * 1.22f
                       : (arch == MonsterArchetype.Brute ? runMoveSpeed * 0.85f : runMoveSpeed);
        if (IsEnragedNet) chaseSpd *= 1.18f;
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
        if (target == null || target.IsDead || SafeZone.IsPlayerInAnySafeZone(target))
        {
            // สำหรับบอสในโหมด Co-op: สลับเป้าหมายไปยังผู้ร่วมสู้คนอื่นที่ยังมีชีวิตในลานบอสแทนการยกเลิกไฟต์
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

    private void BeginReturnAuthority()
    {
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
        float cdScale = IsEnragedNet ? 0.78f : 1.0f;
        _attackLockUntil = Time.time + (minAttackAnimLock * cdScale);
        _nextAttackAt = Time.time + ((AttackCooldown + (isHeavyBrute ? 0.55f : 0f)) * cdScale);
        // Only lock un-interruptible hyper-armor during Counter-Attack so Brutes/Boss can still raise Guard after hitsBeforeGuard hits!
        if (isCounter)
            _hyperArmorUntil = Time.time + 1.15f;

        RPC_MonsterPlayAttack(attackIndex, isCounter);
        _swingRoutine = StartCoroutine(MeleeSwingImpactRoutine(target, isCounter, isHeavyBrute));
    }

    // ------------------------------------------------------------------ Unique Multi-Boss Skill Kits (All 6 Boss Archetypes!)

    public BossSkillKit GetBossSkillKit()
    {
        return animatorBridge != null && animatorBridge.Config != null
            ? animatorBridge.Config.bossSkillKit
            : BossSkillKit.DefaultOgre;
    }

    public Color GetBossSkillVfxColor()
    {
        if (animatorBridge != null && animatorBridge.Config != null)
            return animatorBridge.Config.bossSkillVfxColor;
        return new Color(1.0f, 0.22f, 0.12f, 1f);
    }

    private float GetBossPrimarySkillTriggerRange()
    {
        switch (GetBossSkillKit())
        {
            case BossSkillKit.SoulEaterDragon: return 19.0f;
            case BossSkillKit.UnknownFrostVoid: return 16.5f;
            case BossSkillKit.MinotaurWarbull: return 16.0f;
            case BossSkillKit.DragonFlyInferno: return 15.0f;
            case BossSkillKit.LordOfDeathNecro: return 19.0f;
            default: return bossSlamRadius + 3.0f;
        }
    }

    private float GetBossSecondarySkillTriggerRange()
    {
        switch (GetBossSkillKit())
        {
            case BossSkillKit.SoulEaterDragon: return 8.2f;
            case BossSkillKit.UnknownFrostVoid: return 15.0f;
            case BossSkillKit.MinotaurWarbull: return 8.0f;
            case BossSkillKit.DragonFlyInferno: return 18.0f;
            case BossSkillKit.LordOfDeathNecro: return 8.2f;
            default: return bossCleaveRadius;
        }
    }

    private void StartBossPrimarySkillAuthority(PlayerCombat target)
    {
        switch (GetBossSkillKit())
        {
            case BossSkillKit.SoulEaterDragon:
                StartMultiPointBossSkillAuthority(target, skillCode: 1, maxTargets: 4, impactRadius: 4.6f, telegraphSec: 1.15f, dmgMult: 1.45f, healPctPerHit: 0.03f, castName: "SOUL FIREBALL VOLLEY", popupTag: "SOUL FIREBALL!");
                break;
            case BossSkillKit.UnknownFrostVoid:
            {
                string nm = animatorBridge?.Config != null ? animatorBridge.Config.monsterName : gameObject.name;
                if (nm.IndexOf("Small", System.StringComparison.OrdinalIgnoreCase) >= 0)
                    StartUnknownBlinkStrikeAuthority(target); // Small = Agile Dash Assassin!
                else if (nm.IndexOf("Large", System.StringComparison.OrdinalIgnoreCase) >= 0)
                    StartThemedRadialCleaveAuthority(radius: 7.4f, telegraphSec: 1.05f, dmgMult: 1.18f, castName: "GLACIAL TITAN SLAM", popupTag: "FROST SLAM!"); // Large = Juggernaut Tank!
                else
                    StartMultiPointBossSkillAuthority(target, skillCode: 2, maxTargets: 3, impactRadius: 3.3f, telegraphSec: 1.25f, dmgMult: 1.08f, healPctPerHit: 0f, castName: "VOID RIFT NOVA", popupTag: "VOID RIFT!"); // Medium = Archmage Caster!
                break;
            }
            case BossSkillKit.MinotaurWarbull:
                StartMinotaurChargeAuthority(target);
                break;
            case BossSkillKit.DragonFlyInferno:
                StartDragonFlameBreathAuthority(target);
                break;
            case BossSkillKit.LordOfDeathNecro:
                StartMultiPointBossSkillAuthority(target, skillCode: 4, maxTargets: 4, impactRadius: 4.6f, telegraphSec: 1.15f, dmgMult: 1.48f, healPctPerHit: 0.04f, castName: "SOUL REAPER CURSE", popupTag: "SOUL REAPER!");
                break;
            case BossSkillKit.ThreeDemonsElite:
            {
                string nm = animatorBridge?.Config != null ? animatorBridge.Config.monsterName : gameObject.name;
                if (nm.IndexOf("Blue", System.StringComparison.OrdinalIgnoreCase) >= 0)
                    StartMultiPointBossSkillAuthority(target, skillCode: 2, maxTargets: 3, impactRadius: 3.4f, telegraphSec: 1.15f, dmgMult: 1.18f, healPctPerHit: 0f, castName: "FROST SHARD VOLLEY", popupTag: "FROST SHARDS!");
                else if (nm.IndexOf("Brown", System.StringComparison.OrdinalIgnoreCase) >= 0)
                    StartBossLaneChargeAuthority(target, chargeLength: 12.0f, laneWidth: 3.8f, telegraphSec: 1.05f, castName: "BOULDER RAM CHARGE", popupTag: "EARTH RAM!", slamRadius: 5.5f);
                else
                    StartMultiPointBossSkillAuthority(target, skillCode: 3, maxTargets: 3, impactRadius: 3.5f, telegraphSec: 1.10f, dmgMult: 1.24f, healPctPerHit: 0f, castName: "HELLFIRE VOLLEY", popupTag: "HELLFIRE!");
                break;
            }
            case BossSkillKit.AncientGolemElite:
                StartThemedRadialCleaveAuthority(radius: 7.5f, telegraphSec: 1.05f, dmgMult: 1.42f, castName: "ANCIENT STONE QUAKE", popupTag: "STONE QUAKE!");
                break;
            default:
                StartBossSlamAuthority(target);
                break;
        }
    }

    private void StartBossSecondarySkillAuthority(PlayerCombat target)
    {
        switch (GetBossSkillKit())
        {
            case BossSkillKit.SoulEaterDragon:
                StartThemedRadialCleaveAuthority(radius: 8.2f, telegraphSec: 0.92f, dmgMult: 1.40f, castName: "TAIL SWEEP VORTEX", popupTag: "TAIL VORTEX!");
                break;
            case BossSkillKit.UnknownFrostVoid:
            {
                string nm = animatorBridge?.Config != null ? animatorBridge.Config.monsterName : gameObject.name;
                if (nm.IndexOf("Small", System.StringComparison.OrdinalIgnoreCase) >= 0)
                    StartMultiPointBossSkillAuthority(target, skillCode: 2, maxTargets: 2, impactRadius: 3.0f, telegraphSec: 1.20f, dmgMult: 1.02f, healPctPerHit: 0f, castName: "VOID RIFT NOVA", popupTag: "VOID RIFT!");
                else if (nm.IndexOf("Large", System.StringComparison.OrdinalIgnoreCase) >= 0)
                    StartBossLaneChargeAuthority(target, chargeLength: 13.0f, laneWidth: 4.2f, telegraphSec: 1.10f, castName: "GLACIAL BULLRUSH", popupTag: "FROST RUSH!", slamRadius: 5.8f);
                else
                    StartUnknownBlinkStrikeAuthority(target);
                break;
            }
            case BossSkillKit.MinotaurWarbull:
                StartThemedRadialCleaveAuthority(radius: 8.0f, telegraphSec: 0.92f, dmgMult: 1.45f, castName: "EARTHSHAKER STOMP", popupTag: "EARTHSHAKER!");
                break;
            case BossSkillKit.DragonFlyInferno:
                StartMultiPointBossSkillAuthority(target, skillCode: 3, maxTargets: 4, impactRadius: 4.8f, telegraphSec: 1.15f, dmgMult: 1.50f, healPctPerHit: 0f, castName: "SKYFIRE METEOR BARRAGE", popupTag: "METEOR RAIN!");
                break;
            case BossSkillKit.LordOfDeathNecro:
                StartThemedRadialCleaveAuthority(radius: 8.2f, telegraphSec: 0.92f, dmgMult: 1.45f, castName: "DEATH SCYTHE CLEAVE", popupTag: "SCYTHE HARVEST!");
                break;
            case BossSkillKit.ThreeDemonsElite:
            {
                string nm = animatorBridge?.Config != null ? animatorBridge.Config.monsterName : gameObject.name;
                if (nm.IndexOf("Blue", System.StringComparison.OrdinalIgnoreCase) >= 0)
                    StartThemedRadialCleaveAuthority(radius: 6.0f, telegraphSec: 0.98f, dmgMult: 1.18f, castName: "FROST NOVA", popupTag: "FROST NOVA!");
                else if (nm.IndexOf("Brown", System.StringComparison.OrdinalIgnoreCase) >= 0)
                    StartThemedRadialCleaveAuthority(radius: 6.4f, telegraphSec: 1.00f, dmgMult: 1.28f, castName: "EARTH CRUSH STOMP", popupTag: "EARTH CRUSH!");
                else
                    StartDragonFlameBreathAuthority(target); // Red Demon = Fiery Breath Cone!
                break;
            }
            case BossSkillKit.AncientGolemElite:
                StartBossLaneChargeAuthority(target, chargeLength: 14.0f, laneWidth: 4.4f, telegraphSec: 1.05f, castName: "TITAN RAM CHARGE", popupTag: "RAM CHARGE!", slamRadius: 6.2f);
                break;
            default:
                StartBossCleaveAuthority();
                break;
        }
    }

    // ---- Shared Multi-Point Boss Skill (Soul Fireball Volley / Void Rift Nova / Skyfire Meteor Barrage / Soul Reaper Curse) ----

    private void StartMultiPointBossSkillAuthority(
        PlayerCombat target, byte skillCode, int maxTargets, float impactRadius,
        float telegraphSec, float dmgMult, float healPctPerHit, string castName, string popupTag)
    {
        if (!IsAlive || !IsBoss || _isBossSlamming || target == null) return;
        if (_swingRoutine != null) { StopCoroutine(_swingRoutine); _swingRoutine = null; _isSwinging = false; }
        if (_bossSlamRoutine != null) StopCoroutine(_bossSlamRoutine);

        _isBossSlamming = true;
        float baseCd = Mathf.Max(4.5f, bossSlamCooldown);
        float cd = IsEnragedNet ? Mathf.Max(3.8f, baseCd * 0.72f) : baseCd;
        if (skillCode == 3)
        {
            _nextBossCleaveAt = Time.time + cd;
            _nextBossSlamAt = Mathf.Max(_nextBossSlamAt, Time.time + 2.2f);
        }
        else
        {
            _nextBossSlamAt = Time.time + cd;
            _nextBossCleaveAt = Mathf.Max(_nextBossCleaveAt, Time.time + 2.2f);
        }
        _nextAttackAt = Time.time + telegraphSec + 0.65f;
        _hyperArmorUntil = Time.time + telegraphSec + 0.65f;

        FaceInstant(target.transform.position);

        // Gather up to maxTargets living players in 18m, and pad remaining impact zones around primary target so even solo fights look epic!
        var centers = new List<Vector3>(maxTargets);
        float floorRefY = transform.position.y - GetGroundPivotHeight();
        for (int i = 0; i < PlayerCombat.All.Count && centers.Count < maxTargets; i++)
        {
            PlayerCombat p = PlayerCombat.All[i];
            if (p == null || !p.IsSpawned || p.IsDead || SafeZone.IsPlayerInAnySafeZone(p)) continue;
            if (PlanarDistance(transform.position, p.transform.position) <= 18.5f)
            {
                Vector3 pt = p.transform.position;
                pt.y = SandboxWorldSpawner.SampleGroundY(pt, floorRefY);
                centers.Add(pt);
            }
        }
        if (centers.Count == 0)
        {
            Vector3 pt = target.transform.position;
            pt.y = SandboxWorldSpawner.SampleGroundY(pt, floorRefY);
            centers.Add(pt);
        }

        Vector3 anchor = centers[0];
        int extraIdx = 0;
        while (centers.Count < maxTargets)
        {
            float ang = (extraIdx * 2.15f) + Random.Range(0f, 0.7f);
            float r = Random.Range(3.4f, 5.8f);
            Vector3 pt = new Vector3(anchor.x + Mathf.Cos(ang) * r, anchor.y, anchor.z + Mathf.Sin(ang) * r);
            pt.y = SandboxWorldSpawner.SampleGroundY(pt, floorRefY);
            centers.Add(pt);
            extraIdx++;
        }

        _bossSlamRoutine = StartCoroutine(MultiPointBossSkillRoutine(
            centers, skillCode, impactRadius, telegraphSec, dmgMult, healPctPerHit, castName, popupTag));
    }

    private IEnumerator MultiPointBossSkillRoutine(
        List<Vector3> centers, byte skillCode, float impactRadius, float telegraphSec,
        float dmgMult, float healPctPerHit, string castName, string popupTag)
    {
        float dur = IsEnragedNet ? Mathf.Max(0.85f, telegraphSec * 0.85f) : telegraphSec;
        Vector3 p0 = centers.Count > 0 ? centers[0] : transform.position;
        Vector3 p1 = centers.Count > 1 ? centers[1] : p0;
        Vector3 p2 = centers.Count > 2 ? centers[2] : p0;
        Vector3 p3 = centers.Count > 3 ? centers[3] : p0;
        RPC_BossMultiPointTelegraph(skillCode, centers.Count, p0, p1, p2, p3, impactRadius, dur, castName, popupTag);

        float endAt = Time.time + dur;
        while (Time.time < endAt && IsAlive && !IsStunnedNet && State != NpcState.Staggered)
            yield return null;

        if (IsAlive && !IsStunnedNet && State != NpcState.Staggered && Object != null && Object.IsValid && Object.HasStateAuthority)
        {
            RPC_BossMultiPointImpact(skillCode, centers.Count, p0, p1, p2, p3, impactRadius);

            int rawDmg = Mathf.RoundToInt(AttackDamage * dmgMult);
            int finalDmg = Mathf.Min(rawDmg, AttackDamage * 2);
            _lastDamageDealtToPlayerStamp = Time.time;

            int playersHit = 0;
            for (int i = 0; i < PlayerCombat.All.Count; i++)
            {
                PlayerCombat p = PlayerCombat.All[i];
                if (p == null || !p.IsSpawned || p.IsDead || SafeZone.IsPlayerInAnySafeZone(p)) continue;

                bool hitAny = false;
                for (int c = 0; c < centers.Count; c++)
                {
                    if (PlanarDistance(centers[c], p.transform.position) <= impactRadius)
                    {
                        hitAny = true;
                        break;
                    }
                }
                if (hitAny)
                {
                    p.RPC_ReceiveNpcDamage(Object.Id, finalDmg);
                    ApplyKitElementalStatusAuthority(p, skillCode);
                    playersHit++;
                }
            }

            if (healPctPerHit > 0f && playersHit > 0 && MaxHealth > 0 && CurrentHealth < MaxHealth)
            {
                int healAmt = Mathf.Clamp(Mathf.RoundToInt(MaxHealth * healPctPerHit * playersHit), 15, 350 * playersHit);
                CurrentHealth = Mathf.Min(MaxHealth, CurrentHealth + healAmt);
                RPC_BossHealPopup(healAmt);
            }
        }

        yield return new WaitForSeconds(0.55f);
        _isBossSlamming = false;
        _bossSlamRoutine = null;
    }

    // ---- Minotaur & AncientGolem Signature Skill: BULLDOZER / TITAN RAM CHARGE (Telegraphed Lane Rush + Trample!) ----

    private void StartMinotaurChargeAuthority(PlayerCombat target)
    {
        StartBossLaneChargeAuthority(target, chargeLength: 16.0f, laneWidth: 4.8f, telegraphSec: 1.05f, castName: "BULLDOZER CHARGE", popupTag: "CHARGE!", slamRadius: 6.5f);
    }

    private void StartBossLaneChargeAuthority(
        PlayerCombat target, float chargeLength, float laneWidth, float telegraphSec,
        string castName, string popupTag, float slamRadius)
    {
        if (!IsAlive || !IsBoss || _isBossSlamming || target == null) return;
        if (_swingRoutine != null) { StopCoroutine(_swingRoutine); _swingRoutine = null; _isSwinging = false; }
        if (_bossSlamRoutine != null) StopCoroutine(_bossSlamRoutine);

        _isBossSlamming = true;
        float cd = IsEnragedNet ? 4.4f : Mathf.Min(bossSlamCooldown, 6.2f);
        _nextBossSlamAt = Time.time + cd;
        _nextBossCleaveAt = Mathf.Max(_nextBossCleaveAt, Time.time + 2.4f);
        _nextAttackAt = Time.time + 2.1f;
        _hyperArmorUntil = Time.time + 2.4f;

        FaceInstant(target.transform.position);
        Vector3 dir = target.transform.position - transform.position;
        dir.y = 0f;
        if (dir.sqrMagnitude < 0.01f) dir = transform.forward;
        dir.Normalize();

        float floorRefY = transform.position.y - GetGroundPivotHeight();
        Vector3 startFloor = new Vector3(transform.position.x, SandboxWorldSpawner.SampleGroundY(transform.position, floorRefY), transform.position.z);
        _bossSlamRoutine = StartCoroutine(MinotaurChargeAuthorityRoutine(startFloor, dir, chargeLength, laneWidth, telegraphSec, castName, popupTag, slamRadius));
    }

    private IEnumerator MinotaurChargeAuthorityRoutine(
        Vector3 startFloor, Vector3 dir, float chargeLength, float laneWidth, float telegraphSec,
        string castName, string popupTag, float slamRadius)
    {
        float dur = IsEnragedNet ? Mathf.Max(0.82f, telegraphSec * 0.85f) : telegraphSec;
        RPC_BossLaneTelegraph(startFloor, dir, chargeLength, laneWidth, dur, castName, popupTag);

        float endAt = Time.time + dur;
        while (Time.time < endAt && IsAlive && !IsStunnedNet && State != NpcState.Staggered)
        {
            FaceDirection(dir, Time.deltaTime * 8f);
            yield return null;
        }

        if (IsAlive && !IsStunnedNet && State != NpcState.Staggered && Object != null && Object.IsValid && Object.HasStateAuthority)
        {
            animatorBridge?.ReleaseSkill();
            int trampleDmg = Mathf.Min(Mathf.RoundToInt(AttackDamage * 1.65f), AttackDamage * 2);
            var alreadyHit = new HashSet<PlayerCombat>();

            const float rushDur = 0.68f;
            float speed = chargeLength / rushDur;
            float elapsed = 0f;
            float nextTrailAt = 0f;
            float maxArenaRad = Mathf.Max(16f, personalLeashRadius * 0.88f);

            while (elapsed < rushDur && IsAlive && !IsStunnedNet && State != NpcState.Staggered)
            {
                float stepDt = Mathf.Min(Time.deltaTime, 0.05f);
                elapsed += stepDt;
                float stepDist = speed * stepDt;
                Vector3 nextPos = transform.position + dir * stepDist;
                nextPos.y = transform.position.y;

                // Only stop on REAL vertical walls/pillars (probe high enough to clear the Colosseum center disc!), SafeZone, or Arena Barrier!
                if (SafeZone.IsPointInAnySafeZone(nextPos, 1.0f)) break;
                if (HomePosition != Vector3.zero && PlanarDistance(nextPos, HomePosition) > maxArenaRad) break;
                if (ProbeObstacleLocal(transform.position, dir, Mathf.Max(1.6f, stepDist + 0.9f), out RaycastHit pillarHit, probeHeightOffset: 1.75f))
                {
                    // ARENA 3 GIMMICK — MINOTAUR WALL-SLAM COUNTER! Baiting Bulldozer Charge into a Colosseum Pillar STUNS Minotaur for 3.2s!
                    if (GetBossSkillKit() == BossSkillKit.MinotaurWarbull)
                    {
                        _currentMoveSpeed = 0f;
                        animatorBridge?.SetWorldSpeed(0f);
                        _isBossSlamming = false;
                        _bossSlamRoutine = null;
                        State = NpcState.Staggered;
                        BaseStaggerEndTimeField?.SetValue(this, Time.time + 3.2f);
                        RPC_MinotaurPillarWallSlam(pillarHit.point);
                        yield break;
                    }
                    break;
                }

                ResolveObstaclePenetrationLocal(ref nextPos);
                nextPos.y = transform.position.y;
                SnapToGround(ref nextPos, searchUp: 3.0f, searchDown: 4.5f);
                transform.position = nextPos;
                transform.rotation = Quaternion.LookRotation(dir, Vector3.up);
                _currentMoveSpeed = speed;
                animatorBridge?.SetWorldSpeed(Mathf.Max(9.5f, speed * 0.55f));

                if (elapsed >= nextTrailAt)
                {
                    nextTrailAt = elapsed + 0.11f;
                    Vector3 trailFloor = new Vector3(nextPos.x, nextPos.y - GetGroundPivotHeight() + 0.15f, nextPos.z);
                    RPC_BossChargeTrailBurst(trailFloor);
                }

                for (int i = 0; i < PlayerCombat.All.Count; i++)
                {
                    PlayerCombat p = PlayerCombat.All[i];
                    if (p == null || !p.IsSpawned || p.IsDead || alreadyHit.Contains(p) || SafeZone.IsPlayerInAnySafeZone(p)) continue;
                    if (IsWithin3DSkillHit(nextPos - Vector3.up * GetGroundPivotHeight(), p.transform.position, laneWidth * 0.62f + 1.15f, 3.2f))
                    {
                        alreadyHit.Add(p);
                        _lastDamageDealtToPlayerStamp = Time.time;
                        p.RPC_ReceiveNpcDamage(Object.Id, trampleDmg);
                        SendPlayerStatusOrImpulseAuthority(p, BossStatusType.None, 0f, 0, p.transform.position - transform.position, 4.0f, 1);
                    }
                }
                yield return null;
            }
            _currentMoveSpeed = 0f;
            animatorBridge?.SetWorldSpeed(0f);
            RPC_MonsterPlayAttack(2, isCounter: false);
            Vector3 impactFloor = new Vector3(transform.position.x, transform.position.y - GetGroundPivotHeight(), transform.position.z);
            RPC_BossThemedWaveImpact(impactFloor, slamRadius, spinBoss: false);
            for (int i = 0; i < PlayerCombat.All.Count; i++)
            {
                PlayerCombat p = PlayerCombat.All[i];
                if (p == null || !p.IsSpawned || p.IsDead || alreadyHit.Contains(p) || SafeZone.IsPlayerInAnySafeZone(p)) continue;
                if (IsWithin3DSkillHit(impactFloor, p.transform.position, slamRadius, 2.2f))
                {
                    p.RPC_ReceiveNpcDamage(Object.Id, Mathf.RoundToInt(trampleDmg * 0.85f));
                    SendPlayerStatusOrImpulseAuthority(p, BossStatusType.None, 0f, 0, p.transform.position - impactFloor, 3.4f, 1);
                }
            }
        }

        yield return new WaitForSeconds(0.50f);
        _isBossSlamming = false;
        _bossSlamRoutine = null;
    }

    // ---- The Unknown Signature Skill 2: PHANTOM BLINK STRIKE (Shadow Dash + Parryable Void Slash!) ----

    private void StartUnknownBlinkStrikeAuthority(PlayerCombat target)
    {
        if (!IsAlive || !IsBoss || _isBossSlamming || target == null) return;
        if (_swingRoutine != null) { StopCoroutine(_swingRoutine); _swingRoutine = null; _isSwinging = false; }
        if (_bossSlamRoutine != null) StopCoroutine(_bossSlamRoutine);

        _isBossSlamming = true;
        float baseCd = Mathf.Max(10.5f, bossCleaveCooldown);
        float cd = IsEnragedNet ? Mathf.Max(7.8f, baseCd * 0.74f) : baseCd;
        _nextBossCleaveAt = Time.time + cd;
        _nextBossSlamAt = Mathf.Max(_nextBossSlamAt, Time.time + 3.2f);
        _nextAttackAt = Time.time + 1.85f;
        _hyperArmorUntil = Time.time + 1.45f;

        FaceInstant(target.transform.position);
        Vector3 toT = target.transform.position - transform.position;
        toT.y = 0f;
        float dist = Mathf.Clamp(toT.magnitude, 2.5f, 13.0f);
        Vector3 dir = toT.sqrMagnitude > 0.01f ? toT.normalized : transform.forward;
        float floorRefY = transform.position.y - GetGroundPivotHeight();
        Vector3 startFloor = new Vector3(transform.position.x, SandboxWorldSpawner.SampleGroundY(transform.position, floorRefY), transform.position.z);

        _bossSlamRoutine = StartCoroutine(UnknownBlinkStrikeRoutine(target, startFloor, dir, dist));
    }

    private IEnumerator UnknownBlinkStrikeRoutine(PlayerCombat target, Vector3 startFloor, Vector3 dir, float dist)
    {
        float telegraphSec = IsEnragedNet ? 0.92f : 1.10f;
        RPC_BossLaneTelegraph(startFloor, dir, dist, 2.4f, telegraphSec, "PHANTOM BLINK STRIKE", "BLINK!");

        float glintLead = Mathf.Clamp(parryTelegraphLeadTime, 0.16f, 0.28f);
        float glintAt = Time.time + Mathf.Max(0f, telegraphSec - glintLead);
        bool glintSent = false;
        float endAt = Time.time + telegraphSec;
        while (Time.time < endAt && IsAlive && !IsStunnedNet && State != NpcState.Staggered)
        {
            if (!glintSent && Time.time >= glintAt)
            {
                glintSent = true;
                RPC_MonsterParryTelegraph(glintLead, isHeavyBrute: true);
            }
            yield return null;
        }

        if (IsAlive && !IsStunnedNet && State != NpcState.Staggered && Object != null && Object.IsValid && Object.HasStateAuthority)
        {
            if (target != null && target.IsSpawned && !target.IsDead && !SafeZone.IsPlayerInAnySafeZone(target))
            {
                // Lock dash endpoint to the telegraphed lane destination so dodging sideways actually evades the blink strike.
                Vector3 laneEnd = startFloor + dir * dist;
                Vector3 endPos = new Vector3(laneEnd.x, SandboxWorldSpawner.SampleGroundY(laneEnd, transform.position.y - GetGroundPivotHeight()) + GetGroundPivotHeight(), laneEnd.z);
                if (!SafeZone.IsPointInAnySafeZone(endPos, 1.0f))
                {
                    // Visible high-speed 0.18s Phantom Dash down the rectangular lane (with frost burst trail!)
                    Vector3 dashStart = transform.position;
                    const float dashDur = 0.18f;
                    float dashT = 0f;
                    animatorBridge?.ReleaseSkill();
                    while (dashT < dashDur && IsAlive && !IsStunnedNet && State != NpcState.Staggered)
                    {
                        dashT += Time.deltaTime;
                        float u = Mathf.Clamp01(dashT / dashDur);
                        Vector3 cur = Vector3.Lerp(dashStart, endPos, u);
                        cur.y = transform.position.y;
                        ResolveObstaclePenetrationLocal(ref cur);
                        cur.y = transform.position.y;
                        SnapToGround(ref cur, searchUp: 3.5f, searchDown: 4.5f);
                        transform.position = cur;
                        animatorBridge?.SetWorldSpeed(10f);
                        yield return null;
                    }
                    animatorBridge?.SetWorldSpeed(0f);
                    Vector3 trailFloor = new Vector3(transform.position.x, transform.position.y - GetGroundPivotHeight() + 0.15f, transform.position.z);
                    RPC_BossChargeTrailBurst(trailFloor);
                }
                FaceInstant(target.transform.position);
            }

            Vector3 slashFloor = new Vector3(transform.position.x, transform.position.y - GetGroundPivotHeight(), transform.position.z);
            RPC_BossThemedWaveImpact(slashFloor, 4.2f, spinBoss: false);
            int blinkDmg = Mathf.Min(Mathf.RoundToInt(AttackDamage * 1.12f), AttackDamage * 2);
            _lastDamageDealtToPlayerStamp = Time.time;

            for (int i = 0; i < PlayerCombat.All.Count; i++)
            {
                PlayerCombat p = PlayerCombat.All[i];
                if (p == null || !p.IsSpawned || p.IsDead || SafeZone.IsPlayerInAnySafeZone(p)) continue;
                if (PlanarDistance(transform.position, p.transform.position) <= 4.2f)
                {
                    p.RPC_ReceiveNpcDamage(Object.Id, blinkDmg);
                    SendPlayerStatusOrImpulseAuthority(p, BossStatusType.Chill, 3.5f, 0, Vector3.zero, 0f, 0);
                }
            }
        }

        yield return new WaitForSeconds(0.45f);
        _isBossSlamming = false;
        _bossSlamRoutine = null;
    }

    // ---- DragonFly Signature Skill 1: INFERNO FLAME BREATH (90° Cone Telegraph + 3 Scorching Waves!) ----

    private void StartDragonFlameBreathAuthority(PlayerCombat target)
    {
        if (!IsAlive || !IsBoss || _isBossSlamming || target == null) return;
        if (_swingRoutine != null) { StopCoroutine(_swingRoutine); _swingRoutine = null; _isSwinging = false; }
        if (_bossSlamRoutine != null) StopCoroutine(_bossSlamRoutine);

        _isBossSlamming = true;
        float cd = IsEnragedNet ? 4.4f : 6.0f;
        _nextBossSlamAt = Time.time + cd;
        _nextBossCleaveAt = Mathf.Max(_nextBossCleaveAt, Time.time + 2.2f);
        _nextAttackAt = Time.time + 2.1f;
        _hyperArmorUntil = Time.time + 2.1f;

        FaceInstant(target.transform.position);
        Vector3 dir = target.transform.position - transform.position;
        dir.y = 0f;
        if (dir.sqrMagnitude < 0.01f) dir = transform.forward;
        dir.Normalize();

        float floorRefY = transform.position.y - GetGroundPivotHeight();
        Vector3 originFloor = new Vector3(transform.position.x, SandboxWorldSpawner.SampleGroundY(transform.position, floorRefY), transform.position.z);
        _bossSlamRoutine = StartCoroutine(DragonFlameBreathRoutine(originFloor, dir, coneRange: 15.0f, halfAngleDeg: 50f, telegraphSec: 1.05f));
    }

    private IEnumerator DragonFlameBreathRoutine(Vector3 originFloor, Vector3 dir, float coneRange, float halfAngleDeg, float telegraphSec)
    {
        float dur = IsEnragedNet ? Mathf.Max(0.85f, telegraphSec * 0.85f) : telegraphSec;
        RPC_BossConeTelegraph(originFloor, dir, coneRange, halfAngleDeg, dur, "INFERNO FLAME BREATH", "FLAME BREATH!");

        float endAt = Time.time + dur;
        while (Time.time < endAt && IsAlive && !IsStunnedNet && State != NpcState.Staggered)
            yield return null;

        if (IsAlive && !IsStunnedNet && State != NpcState.Staggered && Object != null && Object.IsValid && Object.HasStateAuthority)
        {
            RPC_BossConeBreathBurst(originFloor, dir, coneRange, halfAngleDeg);
            int tickDmg = Mathf.Max(8, Mathf.RoundToInt(AttackDamage * 0.62f));
            float cosLimit = Mathf.Cos(halfAngleDeg * Mathf.Deg2Rad);

            for (int wave = 0; wave < 3 && IsAlive && !IsStunnedNet && State != NpcState.Staggered; wave++)
            {
                _lastDamageDealtToPlayerStamp = Time.time;
                for (int i = 0; i < PlayerCombat.All.Count; i++)
                {
                    PlayerCombat p = PlayerCombat.All[i];
                    if (p == null || !p.IsSpawned || p.IsDead || SafeZone.IsPlayerInAnySafeZone(p)) continue;
                    Vector3 toP = p.transform.position - transform.position;
                    toP.y = 0f;
                    float d = toP.magnitude;
                    if (d <= coneRange && (d < 1.2f || Vector3.Dot(dir, toP / d) >= cosLimit))
                    {
                        p.RPC_ReceiveNpcDamage(Object.Id, tickDmg);
                        if (wave == 0)
                            SendPlayerStatusOrImpulseAuthority(p, BossStatusType.Burn, 4.0f, Mathf.Max(6, AttackDamage / 4), Vector3.zero, 0f, 0);
                    }
                }
                yield return new WaitForSeconds(0.24f);
            }
        }

        yield return new WaitForSeconds(0.45f);
        _isBossSlamming = false;
        _bossSlamRoutine = null;
    }

    // ---- Themed Radial Cleave (Tail Sweep Vortex / Earthshaker Stomp / Death Scythe Cleave — Parryable!) ----

    private void StartThemedRadialCleaveAuthority(float radius, float telegraphSec, float dmgMult, string castName, string popupTag)
    {
        if (!IsAlive || !IsBoss || _isBossSlamming) return;
        if (_swingRoutine != null) { StopCoroutine(_swingRoutine); _swingRoutine = null; _isSwinging = false; }
        if (_bossSlamRoutine != null) StopCoroutine(_bossSlamRoutine);

        _isBossSlamming = true;
        float cd = IsEnragedNet ? 4.4f : Mathf.Min(bossCleaveCooldown, 6.2f);
        _nextBossCleaveAt = Time.time + cd;
        _nextBossSlamAt = Mathf.Max(_nextBossSlamAt, Time.time + 2.2f);
        _nextAttackAt = Time.time + telegraphSec + 0.65f;
        _hyperArmorUntil = Time.time + telegraphSec + 0.50f;

        Vector3 groundCenter = transform.position;
        float floorRefY = transform.position.y - GetGroundPivotHeight();
        groundCenter.y = SandboxWorldSpawner.SampleGroundY(groundCenter, floorRefY);
        _bossSlamRoutine = StartCoroutine(ThemedRadialCleaveRoutine(groundCenter, radius, telegraphSec, dmgMult, castName, popupTag));
    }

    private IEnumerator ThemedRadialCleaveRoutine(Vector3 groundCenter, float radius, float telegraphSec, float dmgMult, string castName, string popupTag)
    {
        float dur = IsEnragedNet ? Mathf.Max(0.72f, telegraphSec * 0.88f) : telegraphSec;
        RPC_BossThemedCleaveTelegraph(groundCenter, radius, dur, castName, popupTag);

        float glintLead = Mathf.Clamp(parryTelegraphLeadTime, 0.16f, Mathf.Max(0.16f, dur - 0.15f));
        float glintAt = Time.time + Mathf.Max(0f, dur - glintLead);
        bool glintSent = false;

        float endAt = Time.time + dur;
        while (Time.time < endAt && IsAlive && !IsStunnedNet && State != NpcState.Staggered)
        {
            if (!glintSent && Time.time >= glintAt)
            {
                glintSent = true;
                RPC_MonsterParryTelegraph(glintLead, isHeavyBrute: true);
            }
            yield return null;
        }

        if (IsAlive && !IsStunnedNet && State != NpcState.Staggered && Object != null && Object.IsValid && Object.HasStateAuthority)
        {
            RPC_BossThemedWaveImpact(groundCenter, radius, spinBoss: true);
            int finalDmg = Mathf.Min(Mathf.RoundToInt(AttackDamage * dmgMult), AttackDamage * 2);
            _lastDamageDealtToPlayerStamp = Time.time;

            for (int i = 0; i < PlayerCombat.All.Count; i++)
            {
                PlayerCombat p = PlayerCombat.All[i];
                if (p == null || !p.IsSpawned || p.IsDead || SafeZone.IsPlayerInAnySafeZone(p)) continue;
                if (IsWithin3DSkillHit(groundCenter, p.transform.position, radius, maxHeightDiff: IsGroundJumpableWaveKit() ? 1.35f : 3.6f))
                {
                    p.RPC_ReceiveNpcDamage(Object.Id, finalDmg);
                    ApplyRadialCleaveStatusAuthority(p);
                }
            }
        }

        yield return new WaitForSeconds(0.50f);
        _isBossSlamming = false;
        _bossSlamRoutine = null;
    }

    // ---- True Phase 2 Boss Ultimate Skills (Unlocked at <= 50% HP!) ----

    private void StartBossPhase2UltimateAuthority(PlayerCombat target)
    {
        if (!IsAlive || !IsBoss || !IsEnragedNet || _isBossSlamming || target == null) return;
        if (_swingRoutine != null) { StopCoroutine(_swingRoutine); _swingRoutine = null; _isSwinging = false; }
        if (_bossSlamRoutine != null) StopCoroutine(_bossSlamRoutine);

        _isBossSlamming = true;
        BossSkillKit kit = GetBossSkillKit();
        _nextBossPhase2UltAt = Time.time + (kit == BossSkillKit.UnknownFrostVoid ? 18.0f : 13.5f);
        _nextBossSlamAt = Mathf.Max(_nextBossSlamAt, Time.time + 3.8f);
        _nextBossCleaveAt = Mathf.Max(_nextBossCleaveAt, Time.time + 3.8f);
        _nextAttackAt = Time.time + 2.8f;
        _hyperArmorUntil = Time.time + 3.2f;

        FaceInstant(target.transform.position);

        switch (kit)
        {
            case BossSkillKit.MinotaurWarbull:
                _bossSlamRoutine = StartCoroutine(MinotaurTripleSeismicPhase2Routine());
                break;
            case BossSkillKit.SoulEaterDragon:
                _bossSlamRoutine = StartCoroutine(PurpleEaterSingularityPhase2Routine());
                break;
            case BossSkillKit.UnknownFrostVoid:
            {
                string nm = animatorBridge?.Config != null ? animatorBridge.Config.monsterName : gameObject.name;
                if (nm.IndexOf("Large", System.StringComparison.OrdinalIgnoreCase) >= 0)
                    _bossSlamRoutine = StartCoroutine(MinotaurTripleSeismicPhase2Routine()); // Large Unknown = 3-wave Glacial Tremor!
                else
                    _bossSlamRoutine = StartCoroutine(UnknownCrossRiftPhase2Routine(target));
                break;
            }
            case BossSkillKit.DragonFlyInferno:
                _bossSlamRoutine = StartCoroutine(DragonFlyDiveBombPhase2Routine(target));
                break;
            case BossSkillKit.LordOfDeathNecro:
                _bossSlamRoutine = StartCoroutine(LordOfDeathSummonNovaPhase2Routine());
                break;
            default:
                _bossSlamRoutine = StartCoroutine(MinotaurTripleSeismicPhase2Routine());
                break;
        }
    }

    /// <summary>Minotaur / Ogre / Ancient Golem Phase 2 Ultimate: 3 expanding seismic shockwaves (5.5m -> 9.5m -> 13.5m) with heavy knockback!</summary>
    private IEnumerator MinotaurTripleSeismicPhase2Routine()
    {
        Vector3 center = new Vector3(transform.position.x, transform.position.y - GetGroundPivotHeight(), transform.position.z);
        RPC_BossThemedCleaveTelegraph(center, 13.5f, 1.15f, "TITAN TREMOR (PHASE II)", "SEISMIC NOVA!");
        yield return new WaitForSeconds(1.15f);

        float[] radii = { 5.5f, 9.5f, 13.5f };
        int dmg = Mathf.Min(Mathf.RoundToInt(AttackDamage * 1.15f), AttackDamage * 2);
        for (int w = 0; w < radii.Length && IsAlive && !IsStunnedNet && State != NpcState.Staggered; w++)
        {
            if (Object == null || !Object.IsValid || !Object.HasStateAuthority) break;
            float r = radii[w];
            RPC_BossThemedWaveImpact(center, r, spinBoss: false);
            _lastDamageDealtToPlayerStamp = Time.time;

            float innerR = w == 0 ? 0f : radii[w - 1] - 1.5f;
            for (int i = 0; i < PlayerCombat.All.Count; i++)
            {
                PlayerCombat p = PlayerCombat.All[i];
                if (p == null || !p.IsSpawned || p.IsDead || SafeZone.IsPlayerInAnySafeZone(p)) continue;
                float d = PlanarDistance(center, p.transform.position);
                // Jumpable Ground Shockwave! Jumping above +1.35m over the ground clears the seismic ring cleanly!
                if (d >= innerR && d <= r && IsPlayerGroundedForWave(center.y, p.transform.position.y))
                {
                    p.RPC_ReceiveNpcDamage(Object.Id, dmg);
                    SendPlayerStatusOrImpulseAuthority(p, BossStatusType.None, 0f, 0, p.transform.position - center, 3.2f, 1);
                }
            }
            yield return new WaitForSeconds(0.55f);
        }

        yield return new WaitForSeconds(0.45f);
        _isBossSlamming = false;
        _bossSlamRoutine = null;
    }

    /// <summary>Purple Eater Phase 2 Ultimate: Swirling Soul Singularity pulls players inward for 1.35s, then explodes in a Parryable Soul Nova!</summary>
    private IEnumerator PurpleEaterSingularityPhase2Routine()
    {
        Vector3 center = new Vector3(transform.position.x, transform.position.y - GetGroundPivotHeight(), transform.position.z);
        const float pullDur = 1.35f;
        RPC_BossSingularityPullVfx(center, 11.5f, pullDur);

        for (int i = 0; i < PlayerCombat.All.Count; i++)
        {
            PlayerCombat p = PlayerCombat.All[i];
            if (p == null || !p.IsSpawned || p.IsDead || SafeZone.IsPlayerInAnySafeZone(p)) continue;
            if (PlanarDistance(center, p.transform.position) <= 15.0f)
                SendPlayerStatusOrImpulseAuthority(p, BossStatusType.SoulDrain, 3.2f, 0, center, 4.4f, 2);
        }

        float glintLead = 0.24f;
        yield return new WaitForSeconds(Mathf.Max(0.1f, pullDur - glintLead));
        if (IsAlive && !IsStunnedNet && State != NpcState.Staggered)
            RPC_MonsterParryTelegraph(glintLead, isHeavyBrute: true);
        yield return new WaitForSeconds(glintLead);

        if (IsAlive && !IsStunnedNet && State != NpcState.Staggered && Object != null && Object.IsValid && Object.HasStateAuthority)
        {
            RPC_BossThemedWaveImpact(center, 9.5f, spinBoss: true);
            int novaDmg = Mathf.Min(Mathf.RoundToInt(AttackDamage * 1.55f), AttackDamage * 2);
            _lastDamageDealtToPlayerStamp = Time.time;
            int hits = 0;
            for (int i = 0; i < PlayerCombat.All.Count; i++)
            {
                PlayerCombat p = PlayerCombat.All[i];
                if (p == null || !p.IsSpawned || p.IsDead || SafeZone.IsPlayerInAnySafeZone(p)) continue;
                if (PlanarDistance(center, p.transform.position) <= 9.5f)
                {
                    p.RPC_ReceiveNpcDamage(Object.Id, novaDmg);
                    SendPlayerStatusOrImpulseAuthority(p, BossStatusType.SoulDrain, 3.5f, 0, p.transform.position - center, 3.2f, 1);
                    hits++;
                }
            }
            if (hits > 0 && MaxHealth > 0 && CurrentHealth < MaxHealth)
            {
                int heal = Mathf.Clamp(Mathf.RoundToInt(MaxHealth * 0.04f * hits), 25, 400 * hits);
                CurrentHealth = Mathf.Min(MaxHealth, CurrentHealth + heal);
                RPC_BossHealPopup(heal);
            }

            // ARENA 1 GIMMICK — PURPLE EATER SOUL SIPHON CRYSTAL! Stand in the violet ring for 1.2s to shatter it before it heals Purple Eater!
            if (_arenaGimmickRoutine == null)
            {
                float ang = Random.Range(0f, Mathf.PI * 2f);
                Vector3 crystalFloor = center + new Vector3(Mathf.Cos(ang) * 7.2f, 0f, Mathf.Sin(ang) * 7.2f);
                crystalFloor.y = SandboxWorldSpawner.SampleGroundY(crystalFloor, center.y);
                _arenaGimmickRoutine = StartCoroutine(PurpleEaterSoulCrystalGimmickRoutine(crystalFloor));
            }
        }

        yield return new WaitForSeconds(0.50f);
        _isBossSlamming = false;
        _bossSlamRoutine = null;
    }

    /// <summary>The Unknown Phase 2 Ultimate: 4-way Abyssal Cross-Rift burst applying Chill!</summary>
    private IEnumerator UnknownCrossRiftPhase2Routine(PlayerCombat target)
    {
        float floorRefY = transform.position.y - GetGroundPivotHeight();
        Vector3 anchor = target != null ? target.transform.position : transform.position;
        anchor.y = SandboxWorldSpawner.SampleGroundY(anchor, floorRefY);
        Vector3 p0 = anchor + new Vector3(4.2f, 0f, 4.2f); p0.y = anchor.y;
        Vector3 p1 = anchor + new Vector3(-4.2f, 0f, 4.2f); p1.y = anchor.y;
        Vector3 p2 = anchor + new Vector3(4.2f, 0f, -4.2f); p2.y = anchor.y;
        Vector3 p3 = anchor + new Vector3(-4.2f, 0f, -4.2f); p3.y = anchor.y;

        RPC_BossMultiPointTelegraph(2, 4, p0, p1, p2, p3, 3.4f, 1.30f, "ABYSSAL CROSS-RIFT (PHASE II)", "CROSS RIFT!");
        yield return new WaitForSeconds(1.30f);

        if (IsAlive && !IsStunnedNet && State != NpcState.Staggered && Object != null && Object.IsValid && Object.HasStateAuthority)
        {
            RPC_BossMultiPointImpact(2, 4, p0, p1, p2, p3, 3.4f);
            int dmg = Mathf.Min(Mathf.RoundToInt(AttackDamage * 1.18f), AttackDamage * 2);
            _lastDamageDealtToPlayerStamp = Time.time;
            Vector3[] pts = { p0, p1, p2, p3 };
            for (int i = 0; i < PlayerCombat.All.Count; i++)
            {
                PlayerCombat p = PlayerCombat.All[i];
                if (p == null || !p.IsSpawned || p.IsDead || SafeZone.IsPlayerInAnySafeZone(p)) continue;
                for (int k = 0; k < pts.Length; k++)
                {
                    if (PlanarDistance(pts[k], p.transform.position) <= 3.4f)
                    {
                        p.RPC_ReceiveNpcDamage(Object.Id, dmg);
                        SendPlayerStatusOrImpulseAuthority(p, BossStatusType.Chill, 3.5f, 0, Vector3.zero, 0f, 0);
                        break;
                    }
                }
            }
        }

        yield return new WaitForSeconds(0.50f);
        _isBossSlamming = false;
        _bossSlamRoutine = null;
    }

    /// <summary>DragonFly Phase 2 Ultimate: Ascends +5.2m into the sky, locks onto target with blazing telegraph, then dive-bombs down!</summary>
    private IEnumerator DragonFlyDiveBombPhase2Routine(PlayerCombat target)
    {
        float floorRefY = transform.position.y - GetGroundPivotHeight();
        Vector3 dropCenter = target != null ? target.transform.position : transform.position;
        dropCenter.y = SandboxWorldSpawner.SampleGroundY(dropCenter, floorRefY);
        const float hoverSec = 1.45f;
        RPC_BossSkyDiveVisual(dropCenter, 8.5f, hoverSec);

        yield return new WaitForSeconds(hoverSec);

        if (IsAlive && !IsStunnedNet && State != NpcState.Staggered && Object != null && Object.IsValid && Object.HasStateAuthority)
        {
            Vector3 landPos = dropCenter;
            landPos.y = transform.position.y;
            if (!SafeZone.IsPointInAnySafeZone(landPos, 1.0f) && PlanarDistance(landPos, HomePosition) <= personalLeashRadius * 0.88f)
            {
                ResolveObstaclePenetrationLocal(ref landPos);
                SnapToGround(ref landPos, searchUp: 4.0f, searchDown: 6.0f);
                transform.position = landPos;
            }

            RPC_BossThemedWaveImpact(dropCenter, 8.5f, spinBoss: false);
            // ARENA 4 GIMMICK — DRAGONFLY PHASE 2 PERSISTENT MAGMA POOL (controls arena space for 6.5s!)
            RPC_BossPersistentHazardPool(dropCenter, 5.2f, 6.5f, isLava: true);
            StartCoroutine(BossLavaPoolDamageAuthorityRoutine(dropCenter, 5.2f, 6.5f));
            int dmg = Mathf.Min(Mathf.RoundToInt(AttackDamage * 1.65f), AttackDamage * 2);
            _lastDamageDealtToPlayerStamp = Time.time;

            for (int i = 0; i < PlayerCombat.All.Count; i++)
            {
                PlayerCombat p = PlayerCombat.All[i];
                if (p == null || !p.IsSpawned || p.IsDead || SafeZone.IsPlayerInAnySafeZone(p)) continue;
                if (PlanarDistance(dropCenter, p.transform.position) <= 8.5f)
                {
                    p.RPC_ReceiveNpcDamage(Object.Id, dmg);
                    SendPlayerStatusOrImpulseAuthority(p, BossStatusType.Burn, 4.5f, Mathf.Max(8, AttackDamage / 4), p.transform.position - dropCenter, 4.0f, 1);
                }
            }
        }

        yield return new WaitForSeconds(0.55f);
        _isBossSlamming = false;
        _bossSlamRoutine = null;
    }

    /// <summary>Lord of the Death Phase 2 Ultimate: Emerald Death Nova + Summons up to 2 Spectral Minions (despawned on Lord's death)!</summary>
    private IEnumerator LordOfDeathSummonNovaPhase2Routine()
    {
        Vector3 center = new Vector3(transform.position.x, transform.position.y - GetGroundPivotHeight(), transform.position.z);
        RPC_BossThemedCleaveTelegraph(center, 8.2f, 1.25f, "NECROMANCER'S HARVEST (PHASE II)", "RISE, UNDEAD!");
        yield return new WaitForSeconds(1.25f);

        if (IsAlive && !IsStunnedNet && State != NpcState.Staggered && Object != null && Object.IsValid && Object.HasStateAuthority)
        {
            RPC_BossThemedWaveImpact(center, 8.2f, spinBoss: true);
            int dmg = Mathf.Min(Mathf.RoundToInt(AttackDamage * 1.45f), AttackDamage * 2);
            _lastDamageDealtToPlayerStamp = Time.time;
            for (int i = 0; i < PlayerCombat.All.Count; i++)
            {
                PlayerCombat p = PlayerCombat.All[i];
                if (p == null || !p.IsSpawned || p.IsDead || SafeZone.IsPlayerInAnySafeZone(p)) continue;
                if (PlanarDistance(center, p.transform.position) <= 8.2f)
                {
                    p.RPC_ReceiveNpcDamage(Object.Id, dmg);
                    SendPlayerStatusOrImpulseAuthority(p, BossStatusType.Curse, 5.0f, Mathf.Max(8, AttackDamage / 4), Vector3.zero, 0f, 0);
                }
            }

            // Summon up to 2 Spectral Minions if currently below cap
            PruneDeadSummonedMinions();
            int needed = Mathf.Max(0, 2 - _summonedMinions.Count);
            if (needed > 0 && Runner != null && Runner.IsRunning)
            {
                EnemyNPC minionPrefab = FindSummonMinionPrefab();
                if (minionPrefab != null)
                {
                    int minionLvl = Mathf.Clamp(ScaledLevel - 6, 1, PlayerCombat.MaxLevel);
                    for (int m = 0; m < needed; m++)
                    {
                        float ang = (m == 0 ? 1.2f : -1.2f) + Random.Range(-0.35f, 0.35f);
                        Vector3 sp = transform.position + new Vector3(Mathf.Cos(ang) * 4.5f, 0f, Mathf.Sin(ang) * 4.5f);
                        sp.y = center.y + 1.2f;
                        EnemyNPC summoned = Runner.Spawn(minionPrefab, sp, Quaternion.identity, null, (r, obj) =>
                        {
                            var e = obj.GetComponent<EnemyNPC>();
                            if (e != null) { e.IsBoss = false; e.ApplyZoneLevel(minionLvl); }
                        });
                        if (summoned != null) _summonedMinions.Add(summoned);
                    }
                }
            }

            // ARENA 5 GIMMICK — LORD OF THE DEATH NECRO SUMMONING TOTEM! Step into emerald ring for 1.3s to purify totem & execute all minions!
            if (_arenaGimmickRoutine == null)
            {
                float ang = Random.Range(0f, Mathf.PI * 2f);
                Vector3 totemFloor = center + new Vector3(Mathf.Cos(ang) * 7.5f, 0f, Mathf.Sin(ang) * 7.5f);
                totemFloor.y = SandboxWorldSpawner.SampleGroundY(totemFloor, center.y);
                _arenaGimmickRoutine = StartCoroutine(LordOfDeathNecroTotemGimmickRoutine(totemFloor));
            }
        }

        yield return new WaitForSeconds(0.55f);
        _isBossSlamming = false;
        _bossSlamRoutine = null;
    }

    private void PruneDeadSummonedMinions()
    {
        for (int i = _summonedMinions.Count - 1; i >= 0; i--)
        {
            var m = _summonedMinions[i];
            if (m == null || !m.IsSpawned || !m.IsAlive)
                _summonedMinions.RemoveAt(i);
        }
    }

    private void DespawnSummonedMinionsAuthority()
    {
        if (Runner == null || !Runner.IsRunning) { _summonedMinions.Clear(); return; }
        for (int i = 0; i < _summonedMinions.Count; i++)
        {
            var m = _summonedMinions[i];
            if (m != null && m.IsSpawned && m.Object != null && m.Object.IsValid && m.Object.HasStateAuthority)
                Runner.Despawn(m.Object);
        }
        _summonedMinions.Clear();
    }

    private static EnemyNPC FindSummonMinionPrefab()
    {
        for (int i = 0; i < MonsterSpawnZone.All.Count; i++)
        {
            var z = MonsterSpawnZone.All[i];
            if (z == null || z.IsBossZone || z.MonsterPrefab == null) continue;
            if (z.MonsterPrefab.name.IndexOf("Goblin", System.StringComparison.OrdinalIgnoreCase) >= 0)
                return z.MonsterPrefab;
        }
        for (int i = 0; i < MonsterSpawnZone.All.Count; i++)
        {
            var z = MonsterSpawnZone.All[i];
            if (z != null && !z.IsBossZone && z.MonsterPrefab != null)
                return z.MonsterPrefab;
        }
        return null;
    }

    // ---- Elemental Status & Impulse Dispatch Helpers ----

    private void ApplyKitElementalStatusAuthority(PlayerCombat p, byte skillCode)
    {
        switch (skillCode)
        {
            case 1: // Soul Fireball (Purple Eater)
                SendPlayerStatusOrImpulseAuthority(p, BossStatusType.SoulDrain, 3.0f, 0, Vector3.zero, 0f, 0);
                break;
            case 2: // Void Rift (The Unknown)
                SendPlayerStatusOrImpulseAuthority(p, BossStatusType.Chill, 3.5f, 0, Vector3.zero, 0f, 0);
                break;
            case 3: // Skyfire Meteor / Demon Elemental Volley
                SendPlayerStatusOrImpulseAuthority(p, BossStatusType.Burn, 4.0f, Mathf.Max(6, AttackDamage / 4), Vector3.zero, 0f, 0);
                break;
            case 4: // Soul Reaper Curse (Lord of the Death)
                SendPlayerStatusOrImpulseAuthority(p, BossStatusType.Curse, 5.0f, Mathf.Max(7, AttackDamage / 4), Vector3.zero, 0f, 0);
                break;
        }
    }

    private void ApplyRadialCleaveStatusAuthority(PlayerCombat p)
    {
        switch (GetBossSkillKit())
        {
            case BossSkillKit.MinotaurWarbull:
            case BossSkillKit.AncientGolemElite:
            case BossSkillKit.DefaultOgre:
                SendPlayerStatusOrImpulseAuthority(p, BossStatusType.None, 0f, 0, p.transform.position - transform.position, 3.4f, 1);
                break;
            case BossSkillKit.SoulEaterDragon:
                SendPlayerStatusOrImpulseAuthority(p, BossStatusType.SoulDrain, 3.0f, 0, p.transform.position - transform.position, 2.2f, 1);
                break;
            case BossSkillKit.LordOfDeathNecro:
                SendPlayerStatusOrImpulseAuthority(p, BossStatusType.Curse, 4.5f, Mathf.Max(7, AttackDamage / 4), Vector3.zero, 0f, 0);
                break;
            case BossSkillKit.ThreeDemonsElite:
            {
                string nm = animatorBridge?.Config != null ? animatorBridge.Config.monsterName : gameObject.name;
                if (nm.IndexOf("Blue", System.StringComparison.OrdinalIgnoreCase) >= 0)
                    SendPlayerStatusOrImpulseAuthority(p, BossStatusType.Chill, 3.5f, 0, Vector3.zero, 0f, 0);
                else if (nm.IndexOf("Brown", System.StringComparison.OrdinalIgnoreCase) >= 0)
                    SendPlayerStatusOrImpulseAuthority(p, BossStatusType.None, 0f, 0, p.transform.position - transform.position, 3.4f, 1);
                else
                    SendPlayerStatusOrImpulseAuthority(p, BossStatusType.Burn, 3.5f, Mathf.Max(5, AttackDamage / 5), Vector3.zero, 0f, 0);
                break;
            }
            case BossSkillKit.UnknownFrostVoid:
            {
                string nm = animatorBridge?.Config != null ? animatorBridge.Config.monsterName : gameObject.name;
                bool isLarge = nm.IndexOf("Large", System.StringComparison.OrdinalIgnoreCase) >= 0;
                SendPlayerStatusOrImpulseAuthority(p, BossStatusType.Chill, 3.5f, 0,
                    isLarge ? (p.transform.position - transform.position) : Vector3.zero, isLarge ? 3.2f : 0f, (byte)(isLarge ? 1 : 0));
                break;
            }
        }
    }

    private void SendPlayerStatusOrImpulseAuthority(
        PlayerCombat target, BossStatusType statusType, float duration, int dmgPerTick,
        Vector3 impulseVec, float impulseStrength, byte impulseMode)
    {
        if (target == null || !target.IsSpawned || target.IsDead || target.IsDodging || target.Object == null || !target.Object.IsValid) return;
        PlayerRef pRef = target.Object.InputAuthority;
        if (pRef == PlayerRef.None) pRef = target.Object.StateAuthority;
        if (pRef == PlayerRef.None) return;
        RPC_ApplyBossStatusOrImpulse(pRef, (byte)statusType, duration, dmgPerTick, impulseVec, impulseStrength, impulseMode);
    }

    // ---- Normal Camp Ranged Caster & Support Shaman AI ----

    public MonsterCombatRole GetEffectiveCombatRole()
    {
        if (IsBoss) return MonsterCombatRole.Melee;
        if (CombatRoleOverride == 1) return MonsterCombatRole.Melee;
        if (CombatRoleOverride == 2) return MonsterCombatRole.RangedCaster;
        if (CombatRoleOverride == 3) return MonsterCombatRole.SupportShaman;
        return animatorBridge != null && animatorBridge.Config != null
            ? animatorBridge.Config.combatRole
            : MonsterCombatRole.Melee;
    }

    private float GetRangedAttackRange()
    {
        return animatorBridge != null && animatorBridge.Config != null
            ? Mathf.Max(6.0f, animatorBridge.Config.rangedAttackRange)
            : 11.5f;
    }

    private void StartRangedProjectileAuthority(PlayerCombat target)
    {
        if (target == null || !IsAlive || _isSwinging) return;
        _isSwinging = true;
        _nextRangedOrSupportAt = Time.time + Random.Range(2.8f, 3.8f);
        _nextAttackAt = Time.time + 1.4f;
        _attackLockUntil = Time.time + 0.85f;
        FaceInstant(target.transform.position);
        _swingRoutine = StartCoroutine(RangedProjectileAuthorityRoutine(target));
    }

    private const float RangedProjectileSpeed = 13.5f;
    private const float RangedProjectileArcHeight = 0.75f;
    private const float RangedProjectileHitRadius = 1.15f;

    public static float ComputeRangedProjectileDuration(Vector3 origin, Vector3 aimPos)
    {
        float dist = Mathf.Max(0.5f, Vector3.Distance(origin, aimPos));
        return Mathf.Clamp(dist / RangedProjectileSpeed, 0.18f, 1.45f);
    }

    public static Vector3 EvaluateRangedProjectilePosition(Vector3 origin, Vector3 aimPos, float u)
    {
        float clampedU = Mathf.Clamp01(u);
        Vector3 pos = Vector3.Lerp(origin, aimPos, clampedU);
        pos.y += Mathf.Sin(clampedU * Mathf.PI) * RangedProjectileArcHeight;
        return pos;
    }

    public static bool DoesProjectileHitBody(Vector3 projPos, Vector3 playerPosition, float hitRadius = RangedProjectileHitRadius)
    {
        Vector3 bodyCenter = playerPosition + Vector3.up * 0.9f;
        float dx = projPos.x - bodyCenter.x;
        float dz = projPos.z - bodyCenter.z;
        float planarSq = dx * dx + dz * dz;
        float dy = Mathf.Abs(projPos.y - bodyCenter.y);
        return planarSq <= hitRadius * hitRadius && dy <= 1.35f;
    }

    private IEnumerator RangedProjectileAuthorityRoutine(PlayerCombat target)
    {
        Vector3 origin = _strikeBone != null
            ? new Vector3(_strikeBone.position.x, Mathf.Max(transform.position.y + 0.7f, _strikeBone.position.y), _strikeBone.position.z)
            : transform.position + Vector3.up * 1.1f;
        Vector3 aimPos = target != null ? target.transform.position + Vector3.up * 0.9f : (origin + transform.forward * 7f);
        Color col = animatorBridge != null && animatorBridge.Config != null
            ? animatorBridge.Config.rangedProjectileColor
            : new Color(0.45f, 1.0f, 0.30f, 1f);

        RPC_MonsterRangedShot(origin, aimPos, col);
        float flightSec = ComputeRangedProjectileDuration(origin, aimPos);
        int dmg = Mathf.Max(3, Mathf.RoundToInt(AttackDamage * 0.88f));
        bool hitLanded = false;
        bool blockedByWall = false;
        float elapsed = 0f;
        Vector3 prevProjPos = origin;

        while (elapsed < flightSec)
        {
            elapsed += Time.deltaTime;
            float u = Mathf.Clamp01(elapsed / flightSec);
            Vector3 projPos = EvaluateRangedProjectilePosition(origin, aimPos, u);

            Vector3 seg = projPos - prevProjPos;
            float segLen = seg.magnitude;
            if (segLen > 0.01f && Physics.Raycast(prevProjPos, seg / segLen, out RaycastHit wallHit, segLen, ~0, QueryTriggerInteraction.Ignore))
            {
                if (wallHit.collider != null &&
                    wallHit.collider.GetComponentInParent<PlayerCombat>() == null &&
                    wallHit.collider.GetComponentInParent<EnemyNPC>() == null)
                {
                    blockedByWall = true;
                    break;
                }
            }
            prevProjPos = projPos;

            if (Object != null && Object.IsValid && Object.HasStateAuthority)
            {
                for (int i = 0; i < PlayerCombat.All.Count; i++)
                {
                    PlayerCombat p = PlayerCombat.All[i];
                    if (p == null || !p.IsSpawned || p.IsDead || SafeZone.IsPlayerInAnySafeZone(p)) continue;
                    if (DoesProjectileHitBody(projPos, p.transform.position))
                    {
                        p.RPC_ReceiveNpcDamage(Object.Id, dmg);
                        hitLanded = true;
                        break;
                    }
                }
            }

            if (hitLanded) break;
            yield return null;
        }

        if (!hitLanded && !blockedByWall && Object != null && Object.IsValid && Object.HasStateAuthority)
        {
            for (int i = 0; i < PlayerCombat.All.Count; i++)
            {
                PlayerCombat p = PlayerCombat.All[i];
                if (p == null || !p.IsSpawned || p.IsDead || SafeZone.IsPlayerInAnySafeZone(p)) continue;
                if (DoesProjectileHitBody(aimPos, p.transform.position, 1.45f))
                {
                    p.RPC_ReceiveNpcDamage(Object.Id, dmg);
                    break;
                }
            }
        }
        _isSwinging = false;
        _swingRoutine = null;
    }

    private bool TryStartSupportHealAuthority()
    {
        EnemyNPC injuredAlly = null;
        float lowestFrac = 0.74f;
        for (int i = 0; i < All.Count; i++)
        {
            EnemyNPC e = All[i];
            if (e == null || e == this || !e.IsSpawned || !e.IsAlive || e.IsBoss) continue;
            if (PlanarDistance(transform.position, e.transform.position) > 14.5f) continue;
            float frac = e.CurrentHealth / (float)Mathf.Max(1, e.MaxHealth);
            if (frac < lowestFrac)
            {
                lowestFrac = frac;
                injuredAlly = e;
            }
        }
        if (injuredAlly == null) return false;

        _isSwinging = true;
        _nextRangedOrSupportAt = Time.time + 8.5f;
        _attackLockUntil = Time.time + 1.55f;
        FaceInstant(injuredAlly.transform.position);
        _swingRoutine = StartCoroutine(SupportShamanHealRoutine(injuredAlly));
        return true;
    }

    private IEnumerator SupportShamanHealRoutine(EnemyNPC ally)
    {
        if (ally == null || ally.Object == null || !ally.Object.IsValid)
        {
            _isSwinging = false;
            _swingRoutine = null;
            yield break;
        }
        RPC_MonsterSupportHealBeam(ally.Object.Id, 1.35f);
        float endAt = Time.time + 1.35f;
        // Interruptible! If the player hits/flinches/stuns the Shaman mid-channel, heal is cancelled!
        while (Time.time < endAt && IsAlive && !IsStunnedNet && State != NpcState.Staggered && Time.time >= _hitFlinchUntil)
            yield return null;

        if (Time.time >= endAt && IsAlive && !IsStunnedNet && ally != null && ally.IsSpawned && ally.IsAlive && ally.Object.HasStateAuthority)
        {
            int healAmt = Mathf.Max(12, Mathf.RoundToInt(ally.MaxHealth * 0.22f));
            ally.CurrentHealth = Mathf.Min(ally.MaxHealth, ally.CurrentHealth + healAmt);
        }
        _isSwinging = false;
        _swingRoutine = null;
    }

    // ------------------------------------------------------------------ Boss AoE Ground Slam (Telegraphed & Dodgeable)

    private void StartBossSlamAuthority(PlayerCombat target)
    {
        if (!IsAlive || !IsBoss || _isBossSlamming || target == null) return;
        if (_swingRoutine != null) { StopCoroutine(_swingRoutine); _swingRoutine = null; _isSwinging = false; }
        if (_bossSlamRoutine != null) StopCoroutine(_bossSlamRoutine);

        _isBossSlamming = true;
        float cd = IsEnragedNet ? Mathf.Max(5.5f, bossSlamCooldown * 0.72f) : bossSlamCooldown;
        _nextBossSlamAt = Time.time + cd;
        _nextAttackAt = Time.time + bossSlamTelegraphSeconds + 0.9f;
        _hyperArmorUntil = Time.time + bossSlamTelegraphSeconds + 0.65f;

        FaceInstant(target.transform.position);
        Vector3 slamCenter = Vector3.Lerp(transform.position, target.transform.position, 0.35f);
        // แปลงความสูงเป็นระดับพื้นดินจริง (หัก GetGroundPivotHeight ออก) เพื่อให้วงแดงเตือนทาบพื้นพอดีไม่ลอยกลางอากาศระดับหัวคน
        float floorRefY = transform.position.y - GetGroundPivotHeight();
        slamCenter.y = SandboxWorldSpawner.SampleGroundY(slamCenter, floorRefY);

        _bossSlamRoutine = StartCoroutine(BossSlamAuthorityRoutine(slamCenter));
    }

    private IEnumerator BossSlamAuthorityRoutine(Vector3 groundCenter)
    {
        float telegraphDur = IsEnragedNet ? Mathf.Max(0.85f, bossSlamTelegraphSeconds * 0.85f) : bossSlamTelegraphSeconds;
        RPC_BossSlamTelegraph(groundCenter, bossSlamRadius, telegraphDur);

        float endAt = Time.time + telegraphDur;
        while (Time.time < endAt && IsAlive && !IsStunnedNet && State != NpcState.Staggered)
            yield return null;

        if (IsAlive && !IsStunnedNet && State != NpcState.Staggered && Object != null && Object.IsValid && Object.HasStateAuthority)
        {
            RPC_BossSlamImpact(groundCenter, bossSlamRadius);

            int rawSlam = Mathf.RoundToInt(AttackDamage * bossSlamDamageMultiplier);
            int slamDmg = Mathf.Min(rawSlam, AttackDamage * 2);
            _lastDamageDealtToPlayerStamp = Time.time;

            for (int i = 0; i < PlayerCombat.All.Count; i++)
            {
                PlayerCombat p = PlayerCombat.All[i];
                if (p == null || !p.IsSpawned || p.IsDead) continue;
                if (SafeZone.IsPlayerInAnySafeZone(p)) continue;

                float dist = PlanarDistance(groundCenter, p.transform.position);
                if (dist <= bossSlamRadius)
                {
                    p.RPC_ReceiveNpcDamage(Object.Id, slamDmg);
                }
            }
        }

        yield return new WaitForSeconds(0.55f);
        _isBossSlamming = false;
        _bossSlamRoutine = null;
    }

    // ------------------------------------------------------------------ Boss Stationary 360° Cleave (Phase 2 / Anti-Backhug, Parryable & Zero Wall-Clip)

    private bool HasPlayerFlankingBehind(float maxRadius)
    {
        for (int i = 0; i < PlayerCombat.All.Count; i++)
        {
            var p = PlayerCombat.All[i];
            if (p == null || !p.IsSpawned || p.IsDead || SafeZone.IsPlayerInAnySafeZone(p)) continue;
            Vector3 toP = p.transform.position - transform.position;
            toP.y = 0f;
            float d = toP.magnitude;
            if (d > 0.2f && d <= maxRadius)
            {
                if (Vector3.Dot(transform.forward, toP / d) < -0.15f)
                    return true;
            }
        }
        return false;
    }

    /// <summary>ตัวช่วยทดสอบใน Play Mode: สั่งให้บอสออกท่า 360° Cleave ทันทีบน State Authority</summary>
    public bool TryTriggerBossCleaveForTest()
    {
        if (!IsSpawned || !Object.HasStateAuthority || !IsAlive || !IsBoss || _isBossSlamming) return false;
        StartBossCleaveAuthority();
        return true;
    }

    private void StartBossCleaveAuthority()
    {
        if (!IsAlive || !IsBoss || _isBossSlamming) return;
        if (_swingRoutine != null) { StopCoroutine(_swingRoutine); _swingRoutine = null; _isSwinging = false; }
        if (_bossSlamRoutine != null) StopCoroutine(_bossSlamRoutine);

        _isBossSlamming = true;
        float cd = IsEnragedNet ? Mathf.Max(6.5f, bossCleaveCooldown * 0.78f) : bossCleaveCooldown;
        _nextBossCleaveAt = Time.time + cd;
        // เว้นระยะห่างจาก Slam อย่างน้อย 3.8 วินาที เพื่อไม่ให้บอสออกท่าใหญ่ 2 ท่าติดกันจนผู้เล่นหนีไม่ทัน
        _nextBossSlamAt = Mathf.Max(_nextBossSlamAt, Time.time + 3.8f);
        _nextAttackAt = Time.time + bossCleaveTelegraphSeconds + 0.85f;
        _hyperArmorUntil = Time.time + bossCleaveTelegraphSeconds + 0.50f;

        Vector3 groundCenter = transform.position;
        float floorRefY = transform.position.y - GetGroundPivotHeight();
        groundCenter.y = SandboxWorldSpawner.SampleGroundY(groundCenter, floorRefY);
        _bossSlamRoutine = StartCoroutine(BossCleaveAuthorityRoutine(groundCenter));
    }

    private IEnumerator BossCleaveAuthorityRoutine(Vector3 groundCenter)
    {
        float telegraphDur = IsEnragedNet ? Mathf.Max(0.70f, bossCleaveTelegraphSeconds * 0.90f) : bossCleaveTelegraphSeconds;
        RPC_BossCleaveTelegraph(groundCenter, bossCleaveRadius, telegraphDur);

        // ยิงแสงเตือน Parry Glint ช่วง 0.22 วินาทีสุดท้ายก่อนฟาดกวาด เพื่อให้ผู้เล่นกด [F] Perfect Parry สวนได้จริง
        float glintLead = Mathf.Clamp(parryTelegraphLeadTime, 0.16f, Mathf.Max(0.16f, telegraphDur - 0.15f));
        float glintAt = Time.time + Mathf.Max(0f, telegraphDur - glintLead);
        bool glintSent = false;

        float endAt = Time.time + telegraphDur;
        while (Time.time < endAt && IsAlive && !IsStunnedNet && State != NpcState.Staggered)
        {
            if (!glintSent && Time.time >= glintAt)
            {
                glintSent = true;
                RPC_MonsterParryTelegraph(glintLead, isHeavyBrute: true);
            }
            yield return null;
        }

        if (IsAlive && !IsStunnedNet && State != NpcState.Staggered && Object != null && Object.IsValid && Object.HasStateAuthority)
        {
            RPC_BossCleaveImpact(groundCenter, bossCleaveRadius);

            int rawCleave = Mathf.RoundToInt(AttackDamage * bossCleaveDamageMultiplier);
            int cleaveDmg = Mathf.Min(rawCleave, AttackDamage * 2);
            _lastDamageDealtToPlayerStamp = Time.time;

            for (int i = 0; i < PlayerCombat.All.Count; i++)
            {
                PlayerCombat p = PlayerCombat.All[i];
                if (p == null || !p.IsSpawned || p.IsDead) continue;
                if (SafeZone.IsPlayerInAnySafeZone(p)) continue;

                // ฟาดกวาดรอบตัว 360° ภายในรัศมี bossCleaveRadius (หลบด้วย Ctrl, บล็อก หรือ Perfect Parry ด้วย [F] ได้!)
                float dist = PlanarDistance(transform.position, p.transform.position);
                if (dist <= bossCleaveRadius)
                {
                    p.RPC_ReceiveNpcDamage(Object.Id, cleaveDmg);
                }
            }
        }

        yield return new WaitForSeconds(0.50f);
        _isBossSlamming = false;
        _bossSlamRoutine = null;
    }

    private IEnumerator MeleeSwingImpactRoutine(PlayerCombat target, bool isCounter, bool isHeavyBrute)
    {
        // Enforce human-reactable minimum impact delay (>= 0.48s) so players have a crisp ~0.34s Where Winds Meet Parry Flash window!
        float baseImpactDelay = Mathf.Max(0.48f, attackImpactDelay);
        float baseCounterDelay = Mathf.Max(0.42f, counterImpactDelay);
        float delay = isCounter ? baseCounterDelay : (isHeavyBrute ? baseImpactDelay + 0.24f : baseImpactDelay);

        // Ensure Counter impact never lands inside PlayerCombat's 0.4 * AttackCooldown anti-spam rejection window!
        if (isCounter)
        {
            float safeTime = _lastDamageDealtToPlayerStamp + (AttackCooldown * 0.42f) + 0.06f;
            float neededDelay = safeTime - Time.time;
            if (neededDelay > delay)
                delay = Mathf.Min(neededDelay, 0.72f);
        }

        // Fire Parry Telegraph Glint (~0.34s before impact for crisp readable Perfect Parry timing across all mobs!)
        float glintLead = Mathf.Clamp(Mathf.Max(parryTelegraphLeadTime, 0.32f), 0.24f, Mathf.Max(0.24f, delay - 0.10f));
        float preGlintWait = Mathf.Max(0f, delay - glintLead);
        if (preGlintWait > 0.01f)
            yield return new WaitForSeconds(preGlintWait);

        if (IsAlive && !IsStunnedNet && State != NpcState.Staggered && (enableParryTelegraphGlint || isHeavyBrute))
        {
            RPC_MonsterParryTelegraph(glintLead, isHeavyBrute);
        }

        yield return new WaitForSeconds(glintLead);

        // Active Multi-Frame Bone / Weapon-Tip Directional Sweep Window (0.18s across real frames — sidestepping behind shoulder cleanly dodges!)
        if (IsAlive && !IsStunnedNet && State != NpcState.Staggered)
        {
            float mult = isCounter ? counterDamageMultiplier : (isHeavyBrute ? 1.35f : 1.0f);
            int rawDmg = Mathf.RoundToInt(AttackDamage * mult);
            int maxAccepted = IsBoss ? AttackDamage * 2 : AttackDamage + 4;
            int dmg = (isCounter || isHeavyBrute) ? Mathf.Min(rawDmg, maxAccepted) : AttackDamage;
            float baseReach = AttackRange + Mathf.Max(0.45f, impactReachSlack * 0.55f) + (isHeavyBrute ? 0.35f : 0f);
            float boneHitRadius = IsBoss ? 2.15f : 1.35f;
            float minFrontDot = isHeavyBrute ? 0.15f : 0.37f; // ~±68° crisp forward weapon sweep arc (no phantom back hits!)

            var hitThisSwing = new HashSet<PlayerCombat>();
            const float sweepDuration = 0.18f;
            float sweepEnd = Time.time + sweepDuration;
            while (Time.time <= sweepEnd && IsAlive && !IsStunnedNet && State != NpcState.Staggered)
            {
                Vector3 strikePos = _strikeBone != null ? _strikeBone.position : (transform.position + transform.forward * (AttackRange * 0.65f));
                for (int i = 0; i < PlayerCombat.All.Count; i++)
                {
                    PlayerCombat p = PlayerCombat.All[i];
                    if (p == null || !p.IsSpawned || p.IsDead || hitThisSwing.Contains(p) || SafeZone.IsPlayerInAnySafeZone(p)) continue;

                    Vector3 toP = p.transform.position - transform.position;
                    float dy = Mathf.Abs(toP.y);
                    if (dy > 2.65f) continue;
                    toP.y = 0f;
                    float dist = toP.magnitude;

                    bool inCone = dist < 0.70f || Vector3.Dot(transform.forward, toP / dist) >= minFrontDot;
                    bool boneSwept = Vector3.Distance(strikePos, p.transform.position + Vector3.up * 0.9f) <= boneHitRadius;
                    if ((dist <= baseReach && inCone) || (boneSwept && inCone))
                    {
                        hitThisSwing.Add(p);
                        _lastDamageDealtToPlayerStamp = Time.time;
                        p.RPC_ReceiveNpcDamage(Object.Id, dmg);
                        if (IsBoss && IsSpawned && Object != null && Object.HasStateAuthority
                            && GetMythicAffix(ZoneSignature, BossDifficultyTierNet) == MythicAffixKind.Vampiric
                            && MaxHealth > 0 && CurrentHealth > 0 && CurrentHealth < MaxHealth)
                        {
                            int leech = ComputeVampiricHealAmount(MaxHealth);
                            if (leech > 0)
                            {
                                CurrentHealth = Mathf.Min(MaxHealth, CurrentHealth + leech);
                                _lastValidArenaHp = CurrentHealth;
                            }
                        }
                        if (isHeavyBrute || isCounter || IsBoss)
                            RPC_WeaponClashSparkAndHitStop(p.transform.position + Vector3.up * 1.0f, isHeavyBrute || IsBoss);
                    }
                }
                yield return null;
            }
        }

        // Keep feet planted until the Animator finishes the Attack state (safety cap 1.35s)
        float waitEnd = Time.time + 1.35f;
        while (Time.time < waitEnd && IsAlive && !IsStunnedNet && State != NpcState.Staggered)
        {
            if (Time.time >= _attackLockUntil && (animatorBridge == null || !animatorBridge.IsInAttackState))
                break;
            yield return null;
        }

        _isSwinging = false;
        _swingRoutine = null;
    }

    // ------------------------------------------------------------------ Anti-Stunlock Poise, Guard, Counter & Guard Break

    private float _nextOutsideArenaCalloutAt;

    /// <summary>เรียกจาก EnemyNPC ก่อนหัก HP ทันทีเมื่อผู้เล่นยิงบอสจากนอกกำแพงหมอก (กันทั้งฮิตปิดชีพและกันคืนเลือดผิดคนใน Co-op!)</summary>
    protected override void OnBossOutsideArenaBlocked(PlayerCombat attacker)
    {
        if (!IsSpawned || !Object.HasStateAuthority) return;
        if (Time.time >= _nextOutsideArenaCalloutAt)
        {
            _nextOutsideArenaCalloutAt = Time.time + 1.15f;
            RPC_MonsterSpeciesCallout("ENTER ARENA!", new Color(1.0f, 0.35f, 0.25f, 1f));
        }
    }

    private void HandleBaseOnHit()
    {
        if (!IsSpawned || !IsAlive) return;

        // Only State Authority decides Guard / Counter / Guard Break / Poise; RPCs sync visuals to all peers
        if (!Object.HasStateAuthority) return;

        PlayerCombat attacker = FindLikelyAttacker(7.5f);
        if (attacker == null && IsBoss) attacker = FindLikelyAttacker(38.0f);
        if (attacker != null)
            _lastKnownAttacker = attacker;

        // หมายเหตุ: การบล็อกดาเมจจากนอกกำแพงหมอก (BossArenaBarrier) ถูกตรวจแบบ Pre-Damage ใน EnemyNPC
        // ด้วยตัวตนผู้โจมตีจริง (info.Source) แล้ว จึงไม่ทำ Post-Damage Rollback ที่อาจคืนเลือดบอสผิดจังหวะใน Co-op!
        int hpBeforeThisHit = _lastValidArenaHp;
        _lastValidArenaHp = CurrentHealth;

        // Visual Hit-Stop + Metallic Clash Sparks on Heavy / Guard-Break hits against Bosses!
        if (IsBoss && IsGuardBreakingAttack(attacker) && attacker != null)
            RPC_WeaponClashSparkAndHitStop(Vector3.Lerp(transform.position, attacker.transform.position, 0.45f) + Vector3.up * 1.2f, true);
        if (attacker != null && !TargetId.IsValid)
        {
            TargetId = attacker.Object.Id;
            if (State == NpcState.Idle || State == NpcState.Patrol)
                State = NpcState.Chasing;
        }

        // Case 1: Player hit the monster while Guarding!
        if (IsGuarding)
        {
            bool isGuardBreaker = IsGuardBreakingAttack(attacker);
            if (isGuardBreaker)
            {
                // GUARD BREAK! Heavy Attack / Stealth Backstab / Combo 3 shatters Guard -> Stun 1.5s + Knockback!
                ExitGuardAuthority();
                IsStunnedNet = true;
                _stunUntil = Time.time + guardBreakStunDuration;
                _consecutiveHits = 0;
                ApplyMicroKnockbackAuthority(attacker, microKnockbackDistance * 1.35f);
                RPC_MonsterGuardFeedback((byte)MonsterGuardFeedback.GuardBreak);
                if (verboseLogs) Debug.Log($"[MonsterEnemyNPC] {name} GUARD BROKEN by Heavy/Combo3/Stealth! Stunned for {guardBreakStunDuration:0.0}s.");
            }
            else
            {
                // BLOCKED! Spamming Light Combo 1/2 into Guard triggers immediate Counter-Attack!
                ExitGuardAuthority();
                RPC_MonsterGuardFeedback((byte)MonsterGuardFeedback.Blocked);
                if (attacker != null && !attacker.IsDead && !SafeZone.IsPlayerInAnySafeZone(attacker))
                {
                    // TurtleShell Species Mechanic: Shell Thorns reflects 25% damage back at light spammers!
                    string spName = animatorBridge?.Config != null ? animatorBridge.Config.monsterName : gameObject.name;
                    if (!IsBoss && spName.IndexOf("Turtle", System.StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        int thornsDmg = Mathf.Max(5, Mathf.RoundToInt(AttackDamage * 0.45f));
                        attacker.RPC_ReceiveNpcDamage(Object.Id, thornsDmg);
                        RPC_MonsterSpeciesCallout("SHELL THORNS!", new Color(0.28f, 0.90f, 0.78f, 1f));
                    }

                    FaceInstant(attacker.transform.position);
                    int counterIdx = animatorBridge != null && animatorBridge.AttackVariantCount >= 2 ? 1 : 0;
                    StartMeleeSwingAuthority(attacker, counterIdx, isCounter: true, isHeavyBrute: false);
                    if (verboseLogs) Debug.Log($"[MonsterEnemyNPC] {name} BLOCKED hit and launched COUNTER-ATTACK!");
                }
            }
            return;
        }

        // Species Mechanics on Non-Guard Hit: Golem Heavy Weakness + Goblin Pack Rally!
        {
            string spName = animatorBridge?.Config != null ? animatorBridge.Config.monsterName : gameObject.name;
            if (!IsBoss && spName.IndexOf("Golem", System.StringComparison.OrdinalIgnoreCase) >= 0 && IsGuardBreakingAttack(attacker) && CurrentHealth > 1)
            {
                int bonusCrack = Mathf.Max(12, Mathf.RoundToInt(MaxHealth * 0.06f));
                CurrentHealth = Mathf.Max(1, CurrentHealth - bonusCrack);
                RPC_MonsterSpeciesCallout("ARMOR CRACK!", new Color(1.0f, 0.78f, 0.28f, 1f));
            }
            else if (!IsBoss && !_goblinFledOnce && spName.IndexOf("Goblin", System.StringComparison.OrdinalIgnoreCase) >= 0 &&
                     CurrentHealth > 0 && CurrentHealth <= Mathf.RoundToInt(MaxHealth * 0.24f))
            {
                _goblinFledOnce = true;
                _goblinFleeUntil = Time.time + 1.85f;
                RPC_MonsterSpeciesCallout("FLEEING!", new Color(1.0f, 0.85f, 0.30f, 1f));
            }
            else if (!IsBoss && !_goblinRallied && spName.IndexOf("Goblin", System.StringComparison.OrdinalIgnoreCase) >= 0 &&
                     CurrentHealth > 0 && CurrentHealth <= Mathf.RoundToInt(MaxHealth * 0.55f))
            {
                _goblinRallied = true;
                RallyNearbyAlliesAuthority(attacker, 11.5f);
                RPC_MonsterSpeciesCallout("RALLY!", new Color(1.0f, 0.65f, 0.20f, 1f));
            }
        }

        // Boss Exposed Stagger Crit (+45% bonus damage while Poise-Broken!) & Elemental/Class Weakness Matrix (+20%)
        if (IsBoss && CurrentHealth > 1 && attacker != null)
        {
            int rawHit = Mathf.Max(1, hpBeforeThisHit - CurrentHealth);
            if (State == NpcState.Staggered)
            {
                int exposedBonus = Mathf.Max(10, Mathf.RoundToInt(rawHit * BossExposedStaggerBonusRatio));
                CurrentHealth = Mathf.Max(1, CurrentHealth - exposedBonus);
                RPC_WeaponClashSparkAndHitStop(transform.position + Vector3.up * 1.4f, true);
                RPC_MonsterSpeciesCallout($"EXPOSED +{exposedBonus}!", new Color(1.0f, 0.88f, 0.24f, 1f));
            }
            else
            {
                BossSkillKit kit = GetBossSkillKit();
                bool hitWeakness =
                    (kit == BossSkillKit.UnknownFrostVoid && attacker.IsMageCaster) ||
                    (kit == BossSkillKit.MinotaurWarbull && IsGuardBreakingAttack(attacker)) ||
                    (kit == BossSkillKit.DragonFlyInferno && attacker.IsMageCaster) ||
                    (kit == BossSkillKit.SoulEaterDragon && attacker.ComboStep >= 3) ||
                    (kit == BossSkillKit.LordOfDeathNecro && IsGuardBreakingAttack(attacker));
                if (hitWeakness)
                {
                    int weakBonus = Mathf.Max(6, Mathf.RoundToInt(rawHit * 0.20f));
                    CurrentHealth = Mathf.Max(1, CurrentHealth - weakBonus);
                    RPC_MonsterSpeciesCallout($"WEAKNESS +{weakBonus}!", new Color(0.42f, 0.96f, 1.0f, 1f));
                }
            }
        }

        // Boss Live Poise / Posture Gauge Damage -> Triggers 4.0s Stagger on Poise Break!
        if (IsBoss && BossPoiseMax > 0f && State != NpcState.Staggered)
        {
            float poiseDmg = IsGuardBreakingAttack(attacker) ? 28f : 10f;
            if (ApplyBossPoiseDamageAuthority(poiseDmg))
                return;
        }

        // Boss Phase 2 Enrage check (< 50% HP while alive)
        if (IsBoss && !IsEnragedNet && CurrentHealth > 0 &&
            CurrentHealth <= Mathf.RoundToInt(MaxHealth * bossEnrageHpFraction))
        {
            IsEnragedNet = true;
            _nextBossSlamAt = Mathf.Min(_nextBossSlamAt, Time.time + 4.5f);
            _nextBossCleaveAt = Mathf.Min(_nextBossCleaveAt, Time.time + 5.5f);
            _nextBossPhase2UltAt = Time.time + 2.4f;
            RPC_BossEnrageFeedback();
        }

        // Case 2: Hit while Stunned or Parried-Staggered -> always flinch, flash & micro-knockback
        if (IsStunnedNet || State == NpcState.Staggered)
        {
            ApplyMicroKnockbackAuthority(attacker, microKnockbackDistance * 0.75f);
            RPC_MonsterHitFeedback(flinch: true);
            return;
        }

        // Track consecutive hits for Anti-Stunlock Poise
        if (Time.time - _lastHitStamp > comboResetWindow)
            _consecutiveHits = 0;
        _lastHitStamp = Time.time;
        _consecutiveHits++;

        // Species-tuned Anti-Stunlock & Optional Low-HP Emergency Guard (ALL 7 species supported with distinct personalities!)
        int guardThreshold = Mathf.Max(1, hitsBeforeGuard);
        bool lowHpEmergencyGuard = allowLowHpEmergencyGuard &&
                                   _consecutiveHits >= 1 &&
                                   CurrentHealth > 0 &&
                                   CurrentHealth <= Mathf.RoundToInt(MaxHealth * 0.55f);
        if ((_consecutiveHits >= guardThreshold || lowHpEmergencyGuard) &&
            Time.time >= _nextGuardAllowedAt &&
            Time.time >= _hyperArmorUntil &&
            !_isBossSlamming)
        {
            _consecutiveHits = 0;
            CancelActiveMeleeSwing();
            if (attacker != null) FaceInstant(attacker.transform.position);
            EnterGuardAuthority(guardDuration);
            RPC_MonsterHitFeedback(flinch: false);
            return;
        }

        // Hyper Armor (mid-counter, Boss, or Brute Archetype) -> no flinch on single hits, just hit flash
        if (Time.time < _hyperArmorUntil || (animatorBridge != null && !animatorBridge.CanFlinch))
        {
            RPC_MonsterHitFeedback(flinch: false);
            return;
        }

        // Micro Knockback on Heavy / Combo 3 / Stealth Backstab hits for tactile impact feel!
        if (IsGuardBreakingAttack(attacker))
            ApplyMicroKnockbackAuthority(attacker, microKnockbackDistance);

        // Standard Hit_React flinch (cancel any unfinished normal melee swing so it never deals phantom damage while flinching!)
        CancelActiveMeleeSwing();
        _hitFlinchUntil = Time.time + hitFlinchPause;
        RPC_MonsterHitFeedback(flinch: true);
    }

    private static bool IsGuardBreakingAttack(PlayerCombat attacker)
    {
        if (attacker == null) return false;
        if (attacker.ComboStep >= 3) return true;
        PlayerAttackKind kind = attacker.CurrentAttackKind;
        return kind == PlayerAttackKind.HeavyCombo ||
               kind == PlayerAttackKind.RunHeavyAttack ||
               kind == PlayerAttackKind.JumpHeavyAttack ||
               kind == PlayerAttackKind.RunJumpHeavyAttack ||
               kind == PlayerAttackKind.StealthAssassination;
    }

    private void ApplyMicroKnockbackAuthority(PlayerCombat attacker, float distance)
    {
        if (!Object.HasStateAuthority || attacker == null || distance <= 0.01f) return;
        Vector3 pushDir = transform.position - attacker.transform.position;
        pushDir.y = 0f;
        if (pushDir.sqrMagnitude < 0.001f) pushDir = -transform.forward;
        pushDir.Normalize();

        Vector3 candidate = transform.position + pushDir * distance;
        ResolveObstaclePenetrationLocal(ref candidate);
        EnforceSafeZoneLocal(ref candidate);
        SnapToGround(ref candidate, searchUp: 2.5f, searchDown: 10.0f);
        transform.position = candidate;
    }

    private void HandleBaseOnDeath()
    {
        _deathStamp = Time.time;
        StopAllCombatRoutines();

        // ลบ FindLikelyAttacker(12f) ทิ้ง เพื่อป้องกันคนยืนดูเฉยๆ (Bystander) ได้สิทธิ์ของดรอปหรือทองฟรี
        PlayerCombat killer = _lastKnownAttacker ?? ResolveCurrentTarget();

        // รวมตารางดาเมจของมอนตัวนี้เข้า Zone Ledger บนทุกเครื่อง (Host-Migration Safe: หาก Host หลุดกลางแคมป์ MasterClient คนใหม่จะยังมีข้อมูลครบ)
        MergeMonsterDamageIntoZoneLedgerOnce(killer);

        if (Object != null && Object.IsValid && Object.HasStateAuthority)
        {
            if (IsGuarding) ExitGuardAuthority();
            IsStunnedNet = false;
            IsEnragedNet = false;
            DespawnSummonedMinionsAuthority();
            RollAndSpawnConfiguredLoot();
            RecordAndCheckZoneClearOnAuthority(killer);
            if (IsBoss) BroadcastPostBossMvpSummaryAuthority(killer);
        }

        SetGuardVfxVisible(false);
        SetStunVfxVisible(false);
        SetParryGlintVisible(false);
        SetBruteRingVisible(false);
        animatorBridge?.SetDead(true);
        PlayClip(animatorBridge?.Config?.deathClip);

        // Trigger Death Blood + Boss Defeat Cinematic Banner & Golden Dissolve Particles!
        if (CombatHud.IsWithinCombatVisualRange(transform.position, IsBoss))
        {
            float modelHeight = animatorBridge?.Config != null ? Mathf.Max(0.8f, animatorBridge.Config.targetWorldHeight) : 2.15f;
            float bloodScale = Mathf.Clamp(modelHeight / 2.15f, 0.55f, 1.55f);
            Vector3 bloodPos = new Vector3(transform.position.x, transform.position.y - GetGroundPivotHeight() + 0.05f, transform.position.z);
            MMOMonsterDeathBloodVFX.SpawnDeathBlood(bloodPos, bloodScale);

            if (IsBoss)
            {
                Color accent = GetBossSkillVfxColor();
                BossVfxFactory.SpawnBossDefeatDissolve(transform.position, accent, modelHeight);
                string bName = animatorBridge?.Config != null && !string.IsNullOrWhiteSpace(animatorBridge.Config.monsterName)
                    ? animatorBridge.Config.monsterName : gameObject.name;
                BossStatusEffectController.ShowCinematicBannerLocal(
                    GameLocalization.T("BOSS DEFEATED", "พิชิตบอสสำเร็จ!"),
                    bName, new Color(1.0f, 0.84f, 0.28f, 1f), 3.6f);
                if (PlayerFollowCamera.Active != null)
                    PlayerFollowCamera.Active.TriggerDirectionalShake(Vector3.up, 0.42f, 0.35f, 3.0f);
            }
        }

        // ARENA 2 GIMMICK — THE UNKNOWN TRIO SIBLING ENRAGE LINK! When one Unknown sibling dies, surviving siblings enter Brotherhood Fury!
        if (IsBoss && Object != null && Object.IsValid && Object.HasStateAuthority)
        {
            ClearActiveArenaGimmick();
            if (GetBossSkillKit() == BossSkillKit.UnknownFrostVoid)
                TriggerUnknownSiblingEnrageLinkAuthority();
        }

        // Slime Species Mechanic: Toxic Acid Pool on death!
        string deadSpecies = animatorBridge?.Config != null && !string.IsNullOrWhiteSpace(animatorBridge.Config.monsterName)
            ? animatorBridge.Config.monsterName : gameObject.name;
        if (!IsBoss && Object != null && Object.IsValid && Object.HasStateAuthority &&
            deadSpecies.IndexOf("Slime", System.StringComparison.OrdinalIgnoreCase) >= 0)
        {
            Vector3 poolPos = new Vector3(transform.position.x, transform.position.y - GetGroundPivotHeight() + 0.04f, transform.position.z);
            RPC_SlimeDeathAcidPool(poolPos, 2.8f, 3.5f);
            StartCoroutine(SlimeAcidPoolDamageAuthorityRoutine(poolPos, 2.8f, 3.5f));
        }

        // Bestiary & First-Clear Boss Bonus (+500G) ONLY if local player dealt damage or is in killer's party (fixes #10 non-party gold leak)
        if (CombatHud.IsWithinCombatVisualRange(transform.position, IsBoss))
        {
            PlayerRef localRef = Runner != null ? Runner.LocalPlayer : PlayerRef.None;
            PlayerRef killerRef = ResolveKillerPlayerRefStrict();
            bool localDealtDamage = localRef != PlayerRef.None && GetPlayerDamageShare(localRef) > 0f;
            bool inKillerParty = PartyManager.IsSelfOrPartyMember(killerRef, localRef);
            if (localDealtDamage || inKillerParty)
            {
                float clearDur = (_bossFightStartStamp > 0.1f) ? (Time.time - _bossFightStartStamp) : 0f;
                BossBestiaryTracker.NotifyLocalKill(deadSpecies, IsBoss, clearDur);
            }
        }

        MonsterSystemManager.NotifyMonsterKilled(this, killer);
    }

    /// <summary>
    /// รวมยอดดาเมจของมอนสเตอร์ที่เพิ่งตายเข้าตาราง Zone Ledger เพียงครั้งเดียวต่อเครื่อง (รองรับทั้ง Authority และ Remote Peer เพื่อกัน Host Migration)
    /// </summary>
    private void MergeMonsterDamageIntoZoneLedgerOnce(PlayerCombat fallbackKiller)
    {
        if (_zoneLedgerMerged) return;
        int sig = ZoneSignature;
        if (sig == 0) return;
        _zoneLedgerMerged = true;

        bool recordedAny = false;
        IReadOnlyDictionary<PlayerRef, float> dmgMap = DamageDealtMap;
        if (dmgMap != null && dmgMap.Count > 0)
        {
            foreach (var kv in dmgMap)
            {
                if (kv.Key != PlayerRef.None && kv.Value > 0f)
                {
                    MonsterSpawnZone.RecordZoneDamageFromAuthority(sig, kv.Key, kv.Value);
                    recordedAny = true;
                }
            }
        }

        // เฉพาะกรณีพิเศษที่ไม่มีบันทึกใน DamageDealtMap จริงๆ (เช่น สั่งฆ่าในการทดสอบ) และรู้ตัวผู้โจมตีชัดเจนเท่านั้น
        if (!recordedAny && fallbackKiller != null && fallbackKiller.IsSpawned)
        {
            PlayerRef killerRef = PlayerRef.None;
            if (fallbackKiller.Object != null && fallbackKiller.Object.IsValid && fallbackKiller.Object.StateAuthority != PlayerRef.None)
                killerRef = fallbackKiller.Object.StateAuthority;
            else if (Runner != null && Runner.IsRunning)
                killerRef = Runner.LocalPlayer;

            if (killerRef != PlayerRef.None)
                MonsterSpawnZone.RecordZoneDamageFromAuthority(sig, killerRef, Mathf.Max(1f, ScaledMaxHealth));
        }
    }

    /// <summary>
    /// On State Authority, merges this dying monster's <see cref="EnemyNPC.DamageDealtMap"/> into its
    /// <see cref="MonsterSpawnZone"/> damage ledger and, if this was the last living monster in the zone,
    /// broadcasts the compact contributor payload to all peers so their LootChest unlocks for real participants!
    /// </summary>
    private void RecordAndCheckZoneClearOnAuthority(PlayerCombat fallbackKiller)
    {
        int sig = ZoneSignature;
        if (sig == 0) return;

        MergeMonsterDamageIntoZoneLedgerOnce(fallbackKiller);

        // Check if any other monster in this same MonsterSpawnZone is still alive
        for (int i = 0; i < EnemyNPC.All.Count; i++)
        {
            MonsterEnemyNPC other = EnemyNPC.All[i] as MonsterEnemyNPC;
            if (other == null || other == this || !other.IsSpawned || !other.IsAlive) continue;
            if (other.ZoneSignature == sig)
                return;
        }

        string payload = MonsterSpawnZone.BuildZoneContributorPayload(sig, IsBoss);
        RPC_NotifyMonsterZoneCleared(sig, payload);
    }

    /// <summary>
    /// Rolls this monster's loose-coupled <see cref="MonsterAnimationConfig.lootDrops"/> table on State Authority,
    /// supporting IndependentPerItem / SinglePickTable modes, genuine "No Drop" rolls, Raycasted ground placement
    /// (never sinks under hills/terrain), and optional Gold drops.
    /// </summary>
    private void RollAndSpawnConfiguredLoot()
    {
        if (_lootDropped || Runner == null || !Runner.IsRunning) return;
        _lootDropped = true;

        MonsterAnimationConfig cfg = animatorBridge != null ? animatorBridge.Config : null;
        if (cfg == null) return;

        MonsterSystemManager mgr = MonsterSystemManager.Active;
        float dropRateMult = mgr != null ? Mathf.Max(0f, mgr.globalDropRateMultiplier) : 1.0f;

        // 1. แจก Gold รายตัวจากมอนสเตอร์ผ่าน Targeted RPC ให้ผู้เล่นที่มีส่วนร่วมทำดาเมจจริงทุกคน (แก้บั๊ก Remote Client ไม่ได้รับทองใน Shared Mode)
        if (cfg.goldDropChancePercent > 0f && dropRateMult > 0f)
        {
            float effectiveGoldChance = Mathf.Clamp(cfg.goldDropChancePercent * dropRateMult, 0f, 100f);
            if (Random.value * 100f < effectiveGoldChance)
            {
                int minG = Mathf.Min(cfg.minGold, cfg.maxGold);
                int maxG = Mathf.Max(cfg.minGold, cfg.maxGold);
                int baseGoldAmount = Random.Range(minG, maxG + 1);
                if (baseGoldAmount > 0)
                {
                    PlayerRef fallbackKillerRef = ResolveKillerPlayerRefStrict();
                    LootDropSystem.AnalyzeDamageContribution(
                        DamageDealtMap,
                        fallbackKillerRef,
                        IsBoss,
                        out float totalDmg,
                        out _,
                        out List<PlayerRef> eligiblePlayers);

                    string cleanSource = string.IsNullOrWhiteSpace(cfg.monsterName) ? name : cfg.monsterName;
                    if (cleanSource.Length > 28) cleanSource = cleanSource.Substring(0, 28);

                    for (int pIdx = 0; pIdx < eligiblePlayers.Count; pIdx++)
                    {
                        PlayerRef targetRef = eligiblePlayers[pIdx];
                        if (targetRef == PlayerRef.None) continue;

                        float dealt = (DamageDealtMap != null && DamageDealtMap.TryGetValue(targetRef, out float d)) ? d : totalDmg;
                        float share = totalDmg > 0f ? Mathf.Clamp01(dealt / totalDmg) : 1f;
                        // ผู้ร่วมตีทุกคนที่ผ่านเกณฑ์ได้รับ Gold อย่างน้อย 65% ถึง 100% ตามสัดส่วนดาเมจ (Solo = 100%)
                        int bTier = IsBoss ? Mathf.Max(BossDifficultyTierNet, IsHeroicNet ? 1 : 0) : 0;
                        float goldBonusMult = (!IsBoss && IsChampionNet) ? 3.0f : (bTier >= 2 ? 2.20f : (bTier == 1 ? 1.5f : 1.0f));
                        int award = Mathf.Max(1, Mathf.RoundToInt(baseGoldAmount * goldBonusMult * Mathf.Lerp(0.65f, 1.0f, share)));
                        RPC_GrantMonsterGold(targetRef, award, cleanSource, fallbackKillerRef, IsBoss);
                        if (verboseLogs) Debug.Log($"[MonsterEnemyNPC] {name} sent Targeted Gold RPC ({award}G) to {targetRef} (share={share * 100f:0}%).");
                    }
                }
            }
        }

        // 2. Item Loot Table (ItemData chosen in Config_<Monster>.asset)
        int dropTier = IsBoss ? Mathf.Max(BossDifficultyTierNet, IsHeroicNet ? 1 : 0) : 0;
        if (!IsBoss && IsChampionNet) dropRateMult *= 2.0f;
        else if (dropTier >= 2) dropRateMult *= 2.0f;
        else if (dropTier == 1) dropRateMult *= 1.5f;
        if (cfg.lootDrops == null || cfg.lootDrops.Count == 0 || dropRateMult <= 0f)
            return;

        // Fair Co-op Personal Loot for Bosses: EVERY eligible contributor rolls their OWN personal Boss Signature Drops!
        if (IsBoss)
        {
            LootDropSystem.AnalyzeDamageContribution(
                DamageDealtMap, ResolveKillerPlayerRefStrict(), IsBoss,
                out _, out _, out List<PlayerRef> eligibleLooters);
            if (eligibleLooters.Count == 0 && _lastKnownAttacker != null && _lastKnownAttacker.Object != null)
            {
                PlayerRef pr = _lastKnownAttacker.Object.InputAuthority;
                if (pr == PlayerRef.None) pr = _lastKnownAttacker.Object.StateAuthority;
                if (pr != PlayerRef.None) eligibleLooters.Add(pr);
            }

            string cleanSrc = string.IsNullOrWhiteSpace(cfg.monsterName) ? name : cfg.monsterName;
            if (cleanSrc.Length > 28) cleanSrc = cleanSrc.Substring(0, 28);
            int maxCap = cfg.maxDropsPerKill > 0 ? cfg.maxDropsPerKill : int.MaxValue;

            for (int pIdx = 0; pIdx < eligibleLooters.Count; pIdx++)
            {
                PlayerRef looter = eligibleLooters[pIdx];
                if (looter == PlayerRef.None) continue;
                int droppedForPlayer = 0;

                for (int i = 0; i < cfg.lootDrops.Count && droppedForPlayer < maxCap; i++)
                {
                    MonsterLootDropEntry entry = cfg.lootDrops[i];
                    if (entry == null || entry.item == null || string.IsNullOrEmpty(entry.item.itemId) || entry.dropRatePercent <= 0f) continue;
                    float rate = Mathf.Clamp(entry.dropRatePercent * dropRateMult, 0f, 100f);
                    if (Random.value * 100f < rate)
                    {
                        int qty = Random.Range(Mathf.Max(1, entry.minAmount), Mathf.Max(1, entry.maxAmount) + 1);
                        float ang = (droppedForPlayer * 2.1f) + Random.Range(0f, 1.0f);
                        float rad = 1.0f + droppedForPlayer * 0.45f;
                        Vector3 dropPt = ResolveLootGroundPoint(new Vector3(transform.position.x + Mathf.Cos(ang) * rad, transform.position.y, transform.position.z + Mathf.Sin(ang) * rad));
                        RPC_GrantPersonalBossLoot(looter, dropPt, entry.item.itemId, qty, cleanSrc);
                        droppedForPlayer++;
                    }
                }
            }
            return;
        }

        WorldItem worldItemPrefab = (mgr != null && mgr.sharedWorldItemPrefab != null)
            ? mgr.sharedWorldItemPrefab
            : BaseLootPrefabField?.GetValue(this) as WorldItem;

        if (worldItemPrefab == null)
        {
            if (verboseLogs) Debug.LogWarning($"[MonsterEnemyNPC] {name} has loot configured but no WorldItem prefab assigned.");
            return;
        }

        int spawnedCount = 0;

        if (cfg.lootRollMode == MonsterLootRollMode.SinglePickTable)
        {
            float roll = Random.Range(0f, 100f);
            float cursor = 0f;
            for (int i = 0; i < cfg.lootDrops.Count; i++)
            {
                MonsterLootDropEntry entry = cfg.lootDrops[i];
                if (entry == null || entry.item == null || entry.dropRatePercent <= 0f) continue;

                float effectiveRate = Mathf.Max(0f, entry.dropRatePercent * dropRateMult);
                cursor += effectiveRate;
                if (roll < cursor)
                {
                    SpawnSingleLootDrop(worldItemPrefab, entry, spawnedCount);
                    spawnedCount++;
                    break;
                }
            }
        }
        else
        {
            int maxCap = cfg.maxDropsPerKill > 0 ? cfg.maxDropsPerKill : int.MaxValue;
            for (int i = 0; i < cfg.lootDrops.Count; i++)
            {
                if (spawnedCount >= maxCap) break;
                MonsterLootDropEntry entry = cfg.lootDrops[i];
                if (entry == null || entry.item == null || entry.dropRatePercent <= 0f) continue;

                float effectiveRate = Mathf.Clamp(entry.dropRatePercent * dropRateMult, 0f, 100f);
                if (Random.value * 100f < effectiveRate)
                {
                    SpawnSingleLootDrop(worldItemPrefab, entry, spawnedCount);
                    spawnedCount++;
                }
            }
        }

        if (verboseLogs)
            Debug.Log($"[MonsterEnemyNPC] {name} loot roll finished -> {spawnedCount} item(s) dropped.");
    }

    private void SpawnSingleLootDrop(WorldItem worldItemPrefab, MonsterLootDropEntry entry, int dropIndex)
    {
        int minQty = Mathf.Max(1, Mathf.Min(entry.minAmount, entry.maxAmount));
        int maxQty = Mathf.Max(minQty, Mathf.Max(entry.minAmount, entry.maxAmount));
        int qty = Random.Range(minQty, maxQty + 1);

        // Gentle radial scatter so multiple drops never stack directly on top of each other
        float angle = (dropIndex * 2.1f) + Random.Range(0f, 1.2f);
        float radius = 0.65f + (dropIndex * 0.22f) + Random.Range(0f, 0.35f);
        Vector3 candidate = new Vector3(
            transform.position.x + Mathf.Cos(angle) * radius,
            transform.position.y,
            transform.position.z + Mathf.Sin(angle) * radius);

        Vector3 dropPos = ResolveLootGroundPoint(candidate);
        // ผูกสิทธิ์เจ้าของไอเทม (AllowedLooter) ให้ Top DPS จาก DamageDealtMap (ไม่ใช้ FindLikelyAttacker 12m เพื่อกันคนยืนดูได้ของฟรี)
        PlayerRef killerRef = ResolveTopDpsPlayerRefStrict();

        WorldItem.Spawn(Runner, worldItemPrefab, dropPos, entry.item, qty, allowedLooter: killerRef);
    }

    private PlayerRef ResolveKillerPlayerRefStrict()
    {
        PlayerCombat killer = _lastKnownAttacker ?? ResolveCurrentTarget();
        if (killer != null && killer.IsSpawned && killer.Object != null && killer.Object.IsValid)
            return killer.Object.StateAuthority != PlayerRef.None ? killer.Object.StateAuthority : killer.Object.InputAuthority;
        return PlayerRef.None;
    }

    private PlayerRef ResolveTopDpsPlayerRefStrict()
    {
        PlayerRef fallback = ResolveKillerPlayerRefStrict();
        LootDropSystem.AnalyzeDamageContribution(DamageDealtMap, fallback, IsBoss, out _, out PlayerRef topDps, out _);
        return topDps != PlayerRef.None ? topDps : fallback;
    }

    private Vector3 ResolveLootGroundPoint(Vector3 candidate)
    {
        float footY = SandboxWorldSpawner.SampleGroundY(candidate, transform.position.y - GetGroundPivotHeight());
        return new Vector3(candidate.x, footY + 0.45f, candidate.z);
    }

    private void EnterGuardAuthority(float duration)
    {
        if (!Object.HasStateAuthority || !IsAlive || IsGuarding) return;
        CancelActiveMeleeSwing();
        _monsterBaseDefense = GetCanonicalBaseDefense();
        // High flat Guard defense absorbs the blocked blow (1 scratch dmg) so low-level monsters never die through an active Guard Shield!
        int scaledGuardDef = Mathf.Max(guardBonusDefense, 999, Mathf.RoundToInt(AttackDamage * 4.0f));
        Defense = _monsterBaseDefense + scaledGuardDef;
        IsGuarding = true;
        _guardUntil = Time.time + duration;
        _nextGuardAllowedAt = Time.time + duration + guardCooldown;
        _hyperArmorUntil = Time.time + duration;
        animatorBridge?.SetGuarding(true);
        RPC_MonsterGuardFeedback((byte)MonsterGuardFeedback.GuardRaised);
    }

    private void ExitGuardAuthority()
    {
        if (!Object.HasStateAuthority) return;
        if (IsGuarding)
        {
            IsGuarding = false;
            // Always restore canonical Defense so Host Migration mid-Guard never resets Defense to 0!
            Defense = GetCanonicalBaseDefense();
            animatorBridge?.SetGuarding(false);
        }
    }

    private Vector3 GetOverheadPopupPosition()
    {
        float modelHeight = animatorBridge?.Config != null ? Mathf.Max(0.8f, animatorBridge.Config.targetWorldHeight) : 2.15f;
        float footY = transform.position.y - GetGroundPivotHeight();
        return new Vector3(transform.position.x, footY + modelHeight + 0.35f, transform.position.z);
    }

    // ------------------------------------------------------------------ RPCs (All Peers)

    [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
    public void RPC_MonsterPlayAttack(int attackIndex, NetworkBool isCounter)
    {
        animatorBridge?.SetGuarding(false);
        animatorBridge?.TriggerAttack(attackIndex);
        if (IsBoss) PulseWeaponTrailBrief(0.42f);
        PlayRandomClip(animatorBridge?.Config?.attackSwingClips);
        if (isCounter)
        {
            FloatingDamagePopup.SpawnWarning(GetOverheadPopupPosition(), "COUNTER!", new Color(1.0f, 0.42f, 0.12f, 1f));
        }
    }

    [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
    public void RPC_MonsterParryTelegraph(float duration, NetworkBool isHeavyBrute)
    {
        if (!gameObject.activeInHierarchy || !IsAlive) return;
        if (_parryGlintRoutine != null) StopCoroutine(_parryGlintRoutine);
        _parryGlintRoutine = StartCoroutine(ParryGlintRoutine(Mathf.Clamp(duration, 0.12f, 0.50f), isHeavyBrute));
    }

    private IEnumerator ParryGlintRoutine(float duration, bool showBruteRing)
    {
        SetParryGlintVisible(true);
        // แสดงวงเตือนพื้นจางๆ ทั้งมอนปกติและตัวใหญ่ เพื่อให้อ่านจังหวะกด [F] Perfect Parry ได้ชัดเจนทั้งแมป
        SetBruteRingVisible(true);
        animatorBridge?.PlayBlockFlash();

        // สร้างดาวประกายทอง-แดงสไตล์ Where Winds Meet / Sekiro เหนืออาวุธ/ตัวมอนเพื่อชูจังหวะปัดป้อง [F]
        Vector3 glintPos = _parryGlintRoot != null
            ? _parryGlintRoot.transform.position
            : (transform.position + Vector3.up * 1.45f + transform.forward * 0.6f);
        if (MultiplayerPerformanceManager.ShouldSpawnWorldVfx(glintPos, false, isBoss: IsBoss))
            EnemyNPC.SpawnParryGlintBurst(glintPos, duration, isHeavy: showBruteRing || IsBoss);

        float elapsed = 0f;
        while (elapsed < duration && IsAlive && !IsStunnedNet && State != NpcState.Staggered)
        {
            elapsed += Time.deltaTime;
            float t = Mathf.Clamp01(elapsed / Mathf.Max(0.05f, duration));
            if (_parryGlintRoot != null)
            {
                float s = Mathf.Lerp(0.32f, showBruteRing ? 1.15f : 0.92f, Mathf.Sin(t * Mathf.PI));
                _parryGlintRoot.transform.localScale = new Vector3(s, s * 1.45f, s);
                _parryGlintRoot.transform.Rotate(0f, 420f * Time.deltaTime, 200f * Time.deltaTime, Space.Self);
            }
            if (_bruteRingRoot != null)
            {
                float ringMax = showBruteRing ? (AttackRange * 1.75f) : (AttackRange * 1.25f);
                float r = Mathf.Lerp(0.65f, ringMax, t);
                _bruteRingRoot.transform.localScale = new Vector3(r, 0.02f, r);
            }
            yield return null;
        }

        SetParryGlintVisible(false);
        SetBruteRingVisible(false);
        _parryGlintRoutine = null;
    }

    [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
    public void RPC_MonsterHitFeedback(NetworkBool flinch)
    {
        if (animatorBridge == null) return;
        if (flinch) animatorBridge.TriggerHit();
        animatorBridge.PlayHitFlash();
        PlayRandomClip(animatorBridge.Config?.hitReactClips);
    }

    [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
    public void RPC_MonsterGuardFeedback(byte feedbackByte)
    {
        var kind = (MonsterGuardFeedback)feedbackByte;
        Vector3 topPos = GetOverheadPopupPosition();

        switch (kind)
        {
            case MonsterGuardFeedback.GuardRaised:
                SetGuardVfxVisible(true);
                animatorBridge?.SetGuarding(true);
                PlayClip(animatorBridge?.Config?.guardRaiseClip);
                FloatingDamagePopup.SpawnWarning(topPos, "GUARD!", new Color(1.0f, 0.78f, 0.22f, 1f));
                break;

            case MonsterGuardFeedback.Blocked:
                animatorBridge?.SetGuarding(false);
                animatorBridge?.PlayBlockFlash();
                animatorBridge?.TriggerVisualHitStop(0.048f);
                BossVfxFactory.SpawnWeaponClashSparks(transform.position + transform.forward * 1.1f + Vector3.up * 1.35f, new Color(1.0f, 0.92f, 0.42f, 1f), sparkCount: 28);
                PlayClip(animatorBridge?.Config?.guardBlockClip);
                FloatingDamagePopup.SpawnWarning(topPos, "BLOCKED!", new Color(0.95f, 0.85f, 0.25f, 1f));
                break;

            case MonsterGuardFeedback.GuardBreak:
                SetGuardVfxVisible(false);
                SetStunVfxVisible(true);
                animatorBridge?.SetGuarding(false);
                animatorBridge?.PlayHitFlash();
                animatorBridge?.TriggerVisualHitStop(0.065f);
                BossVfxFactory.SpawnWeaponClashSparks(transform.position + transform.forward * 1.1f + Vector3.up * 1.45f, new Color(1.0f, 0.45f, 0.14f, 1f), sparkCount: 42);
                animatorBridge?.SetStunned(true);
                PlayClip(animatorBridge?.Config?.guardBreakClip);
                FloatingDamagePopup.SpawnWarning(topPos, "GUARD BREAK!", new Color(1.0f, 0.30f, 0.15f, 1f));
                break;
        }
    }

    [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
    public void RPC_BossSlamTelegraph(Vector3 groundCenter, float radius, float duration)
    {
        animatorBridge?.StartSkillCast(0);
        // Sync with teammate's BossHudUI Cast Bar so "GROUND SLAM" fills live on the top Boss HUD!
        float safeDur = Mathf.Max(0.10f, duration);
        BaseTelegraphNameProp?.SetValue(this, "GROUND SLAM");
        BaseTelegraphDurationProp?.SetValue(this, safeDur);
        BaseTelegraphEndTimeProp?.SetValue(this, Time.time + safeDur);
        FloatingDamagePopup.SpawnWarning(GetOverheadPopupPosition(), "SLAM!", new Color(1.0f, 0.22f, 0.12f, 1f), isBoss: IsBoss);
        if (_slamVfxRoutine != null) StopCoroutine(_slamVfxRoutine);
        _slamVfxRoutine = StartCoroutine(BossSlamTelegraphRoutine(groundCenter, radius, duration));
    }

    [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
    public void RPC_BossSlamImpact(Vector3 groundCenter, float radius)
    {
        ClearActiveSlamTelegraph();
        animatorBridge?.ReleaseSkill();
        PlayRandomClip(animatorBridge?.Config?.attackSwingClips);
        if (_slamVfxRoutine != null) StopCoroutine(_slamVfxRoutine);
        _slamVfxRoutine = StartCoroutine(BossSlamShockwaveRoutine(groundCenter, radius));
    }

    [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
    public void RPC_BossCleaveTelegraph(Vector3 groundCenter, float radius, float duration)
    {
        animatorBridge?.StartSkillCast(0);
        // ซิงก์ขึ้น BossHudUI Cast Bar ให้ผู้เล่นทุกคนเห็นคำว่า "360° CLEAVE" บนหัวจอแบบเรียลไทม์
        float safeDur = Mathf.Max(0.10f, duration);
        BaseTelegraphNameProp?.SetValue(this, "360° CLEAVE");
        BaseTelegraphDurationProp?.SetValue(this, safeDur);
        BaseTelegraphEndTimeProp?.SetValue(this, Time.time + safeDur);
        FloatingDamagePopup.SpawnWarning(GetOverheadPopupPosition() + Vector3.up * 0.65f, "CLEAVE!", new Color(1.0f, 0.32f, 0.12f, 1f), isBoss: IsBoss);
        if (_slamVfxRoutine != null) StopCoroutine(_slamVfxRoutine);
        _slamVfxRoutine = StartCoroutine(BossSlamTelegraphRoutine(groundCenter, radius, duration));
    }

    [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
    public void RPC_BossCleaveImpact(Vector3 groundCenter, float radius)
    {
        ClearActiveSlamTelegraph();
        animatorBridge?.ReleaseSkill();
        int swingIdx = animatorBridge != null && animatorBridge.AttackVariantCount >= 2 ? 1 : 0;
        animatorBridge?.TriggerAttack(swingIdx);
        PlayRandomClip(animatorBridge?.Config?.attackSwingClips);
        if (_slamVfxRoutine != null) StopCoroutine(_slamVfxRoutine);
        _slamVfxRoutine = StartCoroutine(BossCleaveSpinAndWaveRoutine(groundCenter, radius));
    }

    // ---- Unique Multi-Boss Skill RPCs & URP-Safe Colored VFX ----

    private void PushBossCastBarUi(string castName, float duration)
    {
        float safeDur = Mathf.Max(0.10f, duration);
        BaseTelegraphNameProp?.SetValue(this, castName);
        BaseTelegraphDurationProp?.SetValue(this, safeDur);
        BaseTelegraphEndTimeProp?.SetValue(this, Time.time + safeDur);
    }

    [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
    public void RPC_BossMultiPointTelegraph(
        byte skillCode, int count, Vector3 p0, Vector3 p1, Vector3 p2, Vector3 p3,
        float radius, float duration, NetworkString<_32> castName, NetworkString<_16> popupTag)
    {
        animatorBridge?.StartSkillCast(0);
        Color accent = GetBossSkillVfxColor();
        PushBossCastBarUi(castName.ToString(), duration);
        FloatingDamagePopup.SpawnWarning(GetOverheadPopupPosition() + Vector3.up * 0.5f, popupTag.ToString(), accent, isBoss: IsBoss);
        if (_slamVfxRoutine != null) StopCoroutine(_slamVfxRoutine);
        _slamVfxRoutine = StartCoroutine(BossMultiPointTelegraphVfxRoutine(count, p0, p1, p2, p3, radius, duration, accent));
    }

    [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
    public void RPC_BossMultiPointImpact(byte skillCode, int count, Vector3 p0, Vector3 p1, Vector3 p2, Vector3 p3, float radius)
    {
        ClearActiveSlamTelegraph();
        animatorBridge?.ReleaseSkill();
        PlayRandomClip(animatorBridge?.Config?.attackSwingClips);
        Color accent = GetBossSkillVfxColor();
        Color sec = skillCode == 3 ? new Color(1f, 0.85f, 0.25f, 1f) : Color.Lerp(accent, Color.white, 0.35f);
        Vector3[] pts = { p0, p1, p2, p3 };
        int n = Mathf.Clamp(count, 1, 4);
        for (int i = 0; i < n; i++)
        {
            BossVfxFactory.SpawnImpactBurst(pts[i], radius, accent, sec, particleCount: 44);
            BossVfxFactory.SpawnGroundDecal(pts[i], radius * 0.85f, accent, lingerSeconds: 4.4f);
        }
        TriggerLocalBossCameraShake(0.32f, 0.26f, 1.8f);
        if (_slamVfxRoutine != null) StopCoroutine(_slamVfxRoutine);
        _slamVfxRoutine = StartCoroutine(BossMultiPointImpactVfxRoutine(skillCode, count, p0, p1, p2, p3, radius, accent));
    }

    [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
    public void RPC_BossLaneTelegraph(
        Vector3 startFloor, Vector3 dir, float length, float width, float duration,
        NetworkString<_32> castName, NetworkString<_16> popupTag)
    {
        animatorBridge?.StartSkillCast(0);
        Color accent = GetBossSkillVfxColor();
        PushBossCastBarUi(castName.ToString(), duration);
        FloatingDamagePopup.SpawnWarning(GetOverheadPopupPosition() + Vector3.up * 0.5f, popupTag.ToString(), accent, isBoss: IsBoss);
        if (_slamVfxRoutine != null) StopCoroutine(_slamVfxRoutine);
        _slamVfxRoutine = StartCoroutine(BossLaneTelegraphVfxRoutine(startFloor, dir, length, width, duration, accent));
    }

    [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
    public void RPC_BossConeTelegraph(
        Vector3 originFloor, Vector3 dir, float range, float halfAngleDeg, float duration,
        NetworkString<_32> castName, NetworkString<_16> popupTag)
    {
        animatorBridge?.StartSkillCast(0);
        Color accent = GetBossSkillVfxColor();
        PushBossCastBarUi(castName.ToString(), duration);
        FloatingDamagePopup.SpawnWarning(GetOverheadPopupPosition() + Vector3.up * 0.5f, popupTag.ToString(), accent, isBoss: IsBoss);
        if (_slamVfxRoutine != null) StopCoroutine(_slamVfxRoutine);
        _slamVfxRoutine = StartCoroutine(BossConeTelegraphVfxRoutine(originFloor, dir, range, halfAngleDeg, duration, accent));
    }

    [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
    public void RPC_BossConeBreathBurst(Vector3 originFloor, Vector3 dir, float range, float halfAngleDeg)
    {
        ClearActiveSlamTelegraph();
        animatorBridge?.ReleaseSkill();
        PlayRandomClip(animatorBridge?.Config?.attackSwingClips);
        Color accent = GetBossSkillVfxColor();
        Vector3 mouthPos = transform.position + Vector3.up * 1.45f + dir.normalized * 1.6f;
        BossVfxFactory.SpawnFlameBreathParticles(mouthPos, dir, range, halfAngleDeg, 0.90f);
        TriggerLocalBossCameraShake(0.30f, 0.40f, 2.2f);
        if (_slamVfxRoutine != null) StopCoroutine(_slamVfxRoutine);
        _slamVfxRoutine = StartCoroutine(BossConeBreathBurstVfxRoutine(originFloor, dir, range, halfAngleDeg, accent));
    }

    [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
    public void RPC_BossThemedCleaveTelegraph(
        Vector3 groundCenter, float radius, float duration,
        NetworkString<_32> castName, NetworkString<_16> popupTag)
    {
        animatorBridge?.StartSkillCast(0);
        Color accent = GetBossSkillVfxColor();
        PushBossCastBarUi(castName.ToString(), duration);
        FloatingDamagePopup.SpawnWarning(GetOverheadPopupPosition() + Vector3.up * 0.6f, popupTag.ToString(), accent, isBoss: IsBoss);
        if (_slamVfxRoutine != null) StopCoroutine(_slamVfxRoutine);
        _slamVfxRoutine = StartCoroutine(BossColoredDiscTelegraphVfxRoutine(groundCenter, radius, duration, accent));
    }

    [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
    public void RPC_BossThemedWaveImpact(Vector3 groundCenter, float radius, NetworkBool spinBoss)
    {
        ClearActiveSlamTelegraph();
        animatorBridge?.ReleaseSkill();
        int swingIdx = animatorBridge != null && animatorBridge.AttackVariantCount >= 2 ? 1 : 0;
        animatorBridge?.TriggerAttack(swingIdx);
        PlayRandomClip(animatorBridge?.Config?.attackSwingClips);
        Color accent = GetBossSkillVfxColor();
        BossVfxFactory.SpawnSlashArcParticles(groundCenter, transform.forward, radius, accent);
        BossVfxFactory.SpawnImpactBurst(groundCenter, radius * 0.72f, accent, Color.white, particleCount: 38);
        BossVfxFactory.SpawnGroundDecal(groundCenter, radius * 0.78f, accent, lingerSeconds: 4.8f);
        PulseWeaponTrailBrief(0.45f);
        TriggerLocalBossCameraShake(0.36f, 0.28f, 2.2f);
        if (_slamVfxRoutine != null) StopCoroutine(_slamVfxRoutine);
        _slamVfxRoutine = StartCoroutine(BossColoredWaveVfxRoutine(groundCenter, radius, accent, spinBoss));
    }

    [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
    public void RPC_BossHealPopup(int healAmount)
    {
        if (healAmount <= 0) return;
        FloatingDamagePopup.SpawnWarning(GetOverheadPopupPosition() + Vector3.up * 0.9f, $"+{healAmount:N0} SOUL DRAIN", new Color(0.45f, 1.0f, 0.62f, 1f), isBoss: IsBoss);
    }

    private static void AlignTelegraphToGroundSlope(Transform t, Vector3 floorCenter)
    {
        if (t == null) return;
        if (Physics.Raycast(new Vector3(floorCenter.x, floorCenter.y + 2.5f, floorCenter.z), Vector3.down, out RaycastHit hit, 5.5f, ~0, QueryTriggerInteraction.Ignore))
        {
            if (hit.collider != null && hit.normal.y >= 0.65f)
            {
                t.position = hit.point + hit.normal * 0.08f;
                t.rotation = Quaternion.FromToRotation(Vector3.up, hit.normal);
            }
        }
    }

    private static GameObject SpawnUrpColoredPrimitive(PrimitiveType type, string name, Transform parent, Color color)
    {
        GameObject go = GameObject.CreatePrimitive(type);
        go.name = name;
        var col = go.GetComponent<Collider>();
        if (col != null) Destroy(col);
        if (parent != null) go.transform.SetParent(parent, false);
        var r = go.GetComponent<Renderer>();
        if (r != null)
            UrpMaterialHelper.ApplyTransparentColor(r, color, disableShadows: true);
        return go;
    }

    private static readonly Color TelegraphDangerRingRed = new Color(1.00f, 0.12f, 0.10f, 0.96f);
    private static readonly Color TelegraphDangerOuterRed = new Color(0.95f, 0.14f, 0.12f, 0.28f);
    private static readonly Color TelegraphDangerInnerRed = new Color(1.00f, 0.26f, 0.14f, 0.56f);

    private static void AttachRedDangerRingOutline(Transform parent, Vector3 localCenter, float radius, float lineWidth = 0.22f)
    {
        if (parent == null || radius <= 0.05f) return;
        var ringGo = new GameObject("RedDangerBorderRing");
        ringGo.transform.SetParent(parent, false);
        ringGo.transform.localPosition = localCenter + new Vector3(0f, 0.045f, 0f);
        ringGo.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);

        var lr = ringGo.AddComponent<LineRenderer>();
        lr.useWorldSpace = false;
        lr.loop = true;
        lr.alignment = LineAlignment.TransformZ;
        lr.startWidth = lineWidth;
        lr.endWidth = lineWidth;
        lr.numCornerVertices = 2;
        lr.shadowCastingMode = ShadowCastingMode.Off;
        lr.receiveShadows = false;
        Material ringMat = UrpMaterialHelper.GetUnlitTransparentMaterial();
        if (ringMat != null) lr.sharedMaterial = ringMat;
        lr.startColor = TelegraphDangerRingRed;
        lr.endColor = TelegraphDangerRingRed;

        const int segs = 48;
        lr.positionCount = segs;
        for (int i = 0; i < segs; i++)
        {
            float a = (i / (float)segs) * Mathf.PI * 2f;
            lr.SetPosition(i, new Vector3(Mathf.Cos(a) * radius, Mathf.Sin(a) * radius, 0f));
        }
    }

    private static void AttachRedDangerRectOutline(Transform parent, Vector3 localCenter, float width, float length, float lineWidth = 0.20f)
    {
        if (parent == null || width <= 0.05f || length <= 0.05f) return;
        var outlineGo = new GameObject("RedDangerBorderRect");
        outlineGo.transform.SetParent(parent, false);
        outlineGo.transform.localPosition = localCenter + new Vector3(0f, 0.045f, 0f);
        outlineGo.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);

        var lr = outlineGo.AddComponent<LineRenderer>();
        lr.useWorldSpace = false;
        lr.loop = true;
        lr.alignment = LineAlignment.TransformZ;
        lr.startWidth = lineWidth;
        lr.endWidth = lineWidth;
        lr.numCornerVertices = 2;
        lr.shadowCastingMode = ShadowCastingMode.Off;
        lr.receiveShadows = false;
        Material ringMat = UrpMaterialHelper.GetUnlitTransparentMaterial();
        if (ringMat != null) lr.sharedMaterial = ringMat;
        lr.startColor = TelegraphDangerRingRed;
        lr.endColor = TelegraphDangerRingRed;

        float hw = width * 0.5f;
        float hl = length * 0.5f;
        lr.positionCount = 4;
        lr.SetPosition(0, new Vector3(-hw, -hl, 0f));
        lr.SetPosition(1, new Vector3(hw, -hl, 0f));
        lr.SetPosition(2, new Vector3(hw, hl, 0f));
        lr.SetPosition(3, new Vector3(-hw, hl, 0f));
    }

    private IEnumerator BossColoredDiscTelegraphVfxRoutine(Vector3 groundCenter, float radius, float duration, Color accent)
    {
        ClearActiveSlamTelegraph();
        GameObject root = new GameObject("BossThemedDiscTelegraphVFX");
        root.transform.position = new Vector3(groundCenter.x, groundCenter.y + 0.08f, groundCenter.z);
        AlignTelegraphToGroundSlope(root.transform, groundCenter);
        _activeSlamTelegraphGo = root;

        Color outerCol = Color.Lerp(TelegraphDangerOuterRed, accent, 0.22f);
        outerCol.a = 0.30f;
        Color innerCol = Color.Lerp(TelegraphDangerInnerRed, new Color(1.0f, 0.22f, 0.14f, 0.58f), 0.45f);
        innerCol.a = 0.58f;
        GameObject outer = SpawnUrpColoredPrimitive(PrimitiveType.Cylinder, "Outer", root.transform, outerCol);
        outer.transform.localScale = new Vector3(radius * 2f, 0.015f, radius * 2f);
        GameObject inner = SpawnUrpColoredPrimitive(PrimitiveType.Cylinder, "Inner", root.transform, innerCol);
        inner.transform.localPosition = new Vector3(0f, 0.02f, 0f);
        inner.transform.localScale = new Vector3(0.3f, 0.02f, 0.3f);
        AttachRedDangerRingOutline(root.transform, Vector3.zero, radius, 0.24f);
        BossVfxFactory.NotifyLegacyBossVfxCreated(root);

        float start = Time.time;
        float safeDur = Mathf.Max(0.1f, duration);
        while (Time.time - start < safeDur && _activeSlamTelegraphGo != null && IsAlive)
        {
            float t = Mathf.Clamp01((Time.time - start) / safeDur);
            float d = Mathf.Lerp(0.35f, radius * 2f, t);
            inner.transform.localScale = new Vector3(d, 0.02f, d);
            yield return null;
        }
        ClearActiveSlamTelegraph();
        _slamVfxRoutine = null;
    }

    private IEnumerator BossMultiPointTelegraphVfxRoutine(
        int count, Vector3 p0, Vector3 p1, Vector3 p2, Vector3 p3, float radius, float duration, Color accent)
    {
        ClearActiveSlamTelegraph();
        GameObject root = new GameObject("BossMultiPointTelegraphVFX");
        _activeSlamTelegraphGo = root;

        Vector3[] pts = { p0, p1, p2, p3 };
        int n = Mathf.Clamp(count, 1, 4);
        var inners = new Transform[n];
        Color outerCol = Color.Lerp(TelegraphDangerOuterRed, accent, 0.22f);
        outerCol.a = 0.30f;
        Color innerCol = Color.Lerp(TelegraphDangerInnerRed, new Color(1.0f, 0.22f, 0.14f, 0.58f), 0.45f);
        innerCol.a = 0.58f;

        for (int i = 0; i < n; i++)
        {
            GameObject slot = new GameObject($"Point_{i}");
            slot.transform.SetParent(root.transform, false);
            slot.transform.position = new Vector3(pts[i].x, pts[i].y + 0.06f, pts[i].z);
            AlignTelegraphToGroundSlope(slot.transform, pts[i]);

            GameObject outer = SpawnUrpColoredPrimitive(PrimitiveType.Cylinder, "Outer", slot.transform, outerCol);
            outer.transform.localScale = new Vector3(radius * 2f, 0.015f, radius * 2f);
            GameObject inner = SpawnUrpColoredPrimitive(PrimitiveType.Cylinder, "Inner", slot.transform, innerCol);
            inner.transform.localPosition = new Vector3(0f, 0.02f, 0f);
            inner.transform.localScale = new Vector3(0.3f, 0.02f, 0.3f);
            AttachRedDangerRingOutline(slot.transform, Vector3.zero, radius, 0.24f);
            inners[i] = inner.transform;
        }
        BossVfxFactory.NotifyLegacyBossVfxCreated(root);

        float start = Time.time;
        float safeDur = Mathf.Max(0.1f, duration);
        while (Time.time - start < safeDur && _activeSlamTelegraphGo != null && IsAlive)
        {
            float t = Mathf.Clamp01((Time.time - start) / safeDur);
            float d = Mathf.Lerp(0.35f, radius * 2f, t);
            for (int i = 0; i < n; i++)
                if (inners[i] != null) inners[i].localScale = new Vector3(d, 0.02f, d);
            yield return null;
        }
        ClearActiveSlamTelegraph();
        _slamVfxRoutine = null;
    }

    private IEnumerator BossMultiPointImpactVfxRoutine(
        byte skillCode, int count, Vector3 p0, Vector3 p1, Vector3 p2, Vector3 p3, float radius, Color accent)
    {
        GameObject root = new GameObject("BossMultiPointImpactVFX");
        Vector3[] pts = { p0, p1, p2, p3 };
        int n = Mathf.Clamp(count, 1, 4);
        Color bright = new Color(Mathf.Min(1f, accent.r + 0.25f), Mathf.Min(1f, accent.g + 0.25f), Mathf.Min(1f, accent.b + 0.25f), 0.78f);

        // skillCode 1 = Soul Fireballs (arc from mouth), 3 = Skyfire Meteors (drop from sky), 2 & 4 = Void/Necrotic Pillars (erupt from floor)
        var projectiles = new Transform[n];
        var starts = new Vector3[n];
        var waves = new Transform[n];
        Vector3 mouthOrigin = transform.position + Vector3.up * 2.2f + transform.forward * 1.1f;

        for (int i = 0; i < n; i++)
        {
            if (skillCode == 1 || skillCode == 3)
            {
                GameObject orb = SpawnUrpColoredPrimitive(PrimitiveType.Sphere, $"Proj_{i}", root.transform, bright);
                orb.transform.localScale = Vector3.one * (skillCode == 3 ? 2.15f : 1.55f);
                starts[i] = skillCode == 3 ? (pts[i] + new Vector3(Random.Range(-2.0f, 2.0f), 15.0f, Random.Range(-2.0f, 2.0f))) : mouthOrigin;
                orb.transform.position = starts[i];
                projectiles[i] = orb.transform;
            }
            else
            {
                GameObject pillar = SpawnUrpColoredPrimitive(PrimitiveType.Cylinder, $"Pillar_{i}", root.transform, bright);
                pillar.transform.position = new Vector3(pts[i].x, pts[i].y + 3.2f, pts[i].z);
                pillar.transform.localScale = new Vector3(radius * 1.25f, 3.2f, radius * 1.25f);
                projectiles[i] = pillar.transform;
            }

            GameObject wave = SpawnUrpColoredPrimitive(PrimitiveType.Cylinder, $"Wave_{i}", root.transform, new Color(accent.r, accent.g, accent.b, 0.52f));
            wave.transform.position = new Vector3(pts[i].x, pts[i].y + 0.10f, pts[i].z);
            wave.transform.localScale = new Vector3(0.4f, 0.06f, 0.4f);
            waves[i] = wave.transform;
        }
        BossVfxFactory.NotifyLegacyBossVfxCreated(root);

        const float animDur = 0.42f;
        float elapsed = 0f;
        while (elapsed < animDur && root != null)
        {
            elapsed += Time.deltaTime;
            float t = Mathf.Clamp01(elapsed / animDur);
            for (int i = 0; i < n; i++)
            {
                if (projectiles[i] != null)
                {
                    if (skillCode == 1 || skillCode == 3)
                    {
                        float arc = skillCode == 1 ? Mathf.Sin(t * Mathf.PI) * 2.4f : 0f;
                        projectiles[i].position = Vector3.Lerp(starts[i], pts[i] + Vector3.up * 0.4f, t) + Vector3.up * arc;
                    }
                    else
                    {
                        float sx = Mathf.Lerp(radius * 1.25f, 0.25f, t);
                        float sy = Mathf.Lerp(0.4f, 3.6f, Mathf.Sin(t * Mathf.PI));
                        projectiles[i].localScale = new Vector3(sx, Mathf.Max(0.1f, sy), sx);
                        projectiles[i].position = new Vector3(pts[i].x, pts[i].y + sy, pts[i].z);
                    }
                }
                if (waves[i] != null)
                {
                    float d = Mathf.Lerp(radius * 0.4f, radius * 2.2f, t);
                    waves[i].localScale = new Vector3(d, Mathf.Lerp(0.18f, 0.01f, t), d);
                }
            }
            yield return null;
        }

        if (root != null) Destroy(root);
        _slamVfxRoutine = null;
    }

    private IEnumerator BossLaneTelegraphVfxRoutine(Vector3 startFloor, Vector3 dir, float length, float width, float duration, Color accent)
    {
        ClearActiveSlamTelegraph();
        GameObject root = new GameObject("BossLaneTelegraphVFX");
        Vector3 flatDir = new Vector3(dir.x, 0f, dir.z);
        if (flatDir.sqrMagnitude < 0.001f) flatDir = transform.forward;
        flatDir.Normalize();
        root.transform.position = new Vector3(startFloor.x, startFloor.y + 0.08f, startFloor.z);
        root.transform.rotation = Quaternion.LookRotation(flatDir, Vector3.up);
        _activeSlamTelegraphGo = root;

        GameObject outer = SpawnUrpColoredPrimitive(PrimitiveType.Cube, "LaneOuter", root.transform, new Color(0.95f, 0.14f, 0.12f, 0.30f));
        outer.transform.localPosition = new Vector3(0f, 0f, length * 0.5f);
        outer.transform.localScale = new Vector3(width, 0.03f, length);

        GameObject inner = SpawnUrpColoredPrimitive(PrimitiveType.Cube, "LaneInner", root.transform, new Color(1.0f, 0.24f, 0.14f, 0.58f));
        inner.transform.localPosition = new Vector3(0f, 0.02f, 0.2f);
        inner.transform.localScale = new Vector3(width * 0.90f, 0.03f, 0.4f);
        AttachRedDangerRectOutline(root.transform, new Vector3(0f, 0f, length * 0.5f), width, length, 0.20f);
        BossVfxFactory.NotifyLegacyBossVfxCreated(root);

        float start = Time.time;
        float safeDur = Mathf.Max(0.1f, duration);
        while (Time.time - start < safeDur && _activeSlamTelegraphGo != null && IsAlive)
        {
            float t = Mathf.Clamp01((Time.time - start) / safeDur);
            float curLen = Mathf.Lerp(0.4f, length, t);
            inner.transform.localPosition = new Vector3(0f, 0.02f, curLen * 0.5f);
            inner.transform.localScale = new Vector3(width * 0.90f, 0.03f, curLen);
            yield return null;
        }
        ClearActiveSlamTelegraph();
        _slamVfxRoutine = null;
    }

    private IEnumerator BossConeTelegraphVfxRoutine(Vector3 originFloor, Vector3 dir, float range, float halfAngleDeg, float duration, Color accent)
    {
        ClearActiveSlamTelegraph();
        GameObject root = new GameObject("BossConeTelegraphVFX");
        Vector3 flatDir = new Vector3(dir.x, 0f, dir.z);
        if (flatDir.sqrMagnitude < 0.001f) flatDir = transform.forward;
        flatDir.Normalize();
        root.transform.position = new Vector3(originFloor.x, originFloor.y + 0.08f, originFloor.z);
        root.transform.rotation = Quaternion.LookRotation(flatDir, Vector3.up);
        _activeSlamTelegraphGo = root;

        // Build a crisp 5-ray fan cone out of flat URP bars so players immediately read the 90° breath zone!
        const int rays = 5;
        var fills = new Transform[rays];
        Color outerCol = new Color(0.95f, 0.14f, 0.12f, 0.32f);
        Color innerCol = new Color(1.0f, 0.28f, 0.14f, 0.60f);
        for (int i = 0; i < rays; i++)
        {
            float frac = (i / (float)(rays - 1)) * 2f - 1f;
            float ang = frac * halfAngleDeg;
            GameObject rayPivot = new GameObject($"Ray_{i}");
            rayPivot.transform.SetParent(root.transform, false);
            rayPivot.transform.localRotation = Quaternion.Euler(0f, ang, 0f);

            GameObject outer = SpawnUrpColoredPrimitive(PrimitiveType.Cube, "Outer", rayPivot.transform, outerCol);
            outer.transform.localPosition = new Vector3(0f, 0f, range * 0.5f);
            outer.transform.localScale = new Vector3(2.4f, 0.03f, range);

            GameObject inner = SpawnUrpColoredPrimitive(PrimitiveType.Cube, "Inner", rayPivot.transform, innerCol);
            inner.transform.localPosition = new Vector3(0f, 0.02f, 0.25f);
            inner.transform.localScale = new Vector3(1.9f, 0.03f, 0.5f);
            AttachRedDangerRectOutline(rayPivot.transform, new Vector3(0f, 0f, range * 0.5f), 2.4f, range, 0.16f);
            fills[i] = inner.transform;
        }
        BossVfxFactory.NotifyLegacyBossVfxCreated(root);

        float start = Time.time;
        float safeDur = Mathf.Max(0.1f, duration);
        while (Time.time - start < safeDur && _activeSlamTelegraphGo != null && IsAlive)
        {
            float t = Mathf.Clamp01((Time.time - start) / safeDur);
            float curLen = Mathf.Lerp(0.5f, range, t);
            for (int i = 0; i < rays; i++)
            {
                if (fills[i] == null) continue;
                fills[i].localPosition = new Vector3(0f, 0.02f, curLen * 0.5f);
                fills[i].localScale = new Vector3(1.9f, 0.03f, curLen);
            }
            yield return null;
        }
        ClearActiveSlamTelegraph();
        _slamVfxRoutine = null;
    }

    private IEnumerator BossConeBreathBurstVfxRoutine(Vector3 originFloor, Vector3 dir, float range, float halfAngleDeg, Color accent)
    {
        GameObject root = new GameObject("BossFlameBreathVFX");
        Vector3 flatDir = new Vector3(dir.x, 0f, dir.z);
        if (flatDir.sqrMagnitude < 0.001f) flatDir = transform.forward;
        flatDir.Normalize();
        Vector3 mouth = originFloor + Vector3.up * 2.1f + flatDir * 1.4f;

        const int flameCount = 22;
        var flames = new Transform[flameCount];
        var flameDirs = new Vector3[flameCount];
        for (int i = 0; i < flameCount; i++)
        {
            float ang = Random.Range(-halfAngleDeg, halfAngleDeg);
            flameDirs[i] = Quaternion.Euler(0f, ang, 0f) * flatDir;
            Color c = i % 2 == 0 ? new Color(1.0f, 0.38f, 0.06f, 0.85f) : new Color(1.0f, 0.78f, 0.14f, 0.80f);
            GameObject f = SpawnUrpColoredPrimitive(PrimitiveType.Sphere, $"Flame_{i}", root.transform, c);
            f.transform.position = mouth;
            f.transform.localScale = Vector3.one * 0.95f;
            flames[i] = f.transform;
        }
        BossVfxFactory.NotifyLegacyBossVfxCreated(root);

        const float burstDur = 0.85f;
        float elapsed = 0f;
        while (elapsed < burstDur && root != null)
        {
            elapsed += Time.deltaTime;
            float t = Mathf.Clamp01(elapsed / burstDur);
            for (int i = 0; i < flameCount; i++)
            {
                if (flames[i] == null) continue;
                float phase = Mathf.Repeat(t * 2.2f + (i / (float)flameCount), 1f);
                flames[i].position = mouth + flameDirs[i] * (range * phase) + Vector3.down * (phase * 1.2f);
                float s = Mathf.Lerp(0.6f, 2.2f, phase) * (1f - t * 0.35f);
                flames[i].localScale = Vector3.one * Mathf.Max(0.15f, s);
            }
            yield return null;
        }

        if (root != null) Destroy(root);
        _slamVfxRoutine = null;
    }

    private IEnumerator BossColoredWaveVfxRoutine(Vector3 groundCenter, float radius, Color accent, bool spinBoss)
    {
        GameObject ring = SpawnUrpColoredPrimitive(PrimitiveType.Cylinder, "BossThemedWaveVFX", null, new Color(accent.r, accent.g, accent.b, 0.62f));
        ring.transform.position = new Vector3(groundCenter.x, groundCenter.y + 0.55f, groundCenter.z);

        Quaternion startRot = transform.rotation;
        const float waveDur = 0.30f;
        float elapsed = 0f;
        while (elapsed < waveDur && ring != null)
        {
            elapsed += Time.deltaTime;
            float t = Mathf.Clamp01(elapsed / waveDur);
            if (spinBoss && Object != null && Object.IsValid && Object.HasStateAuthority && IsAlive)
                transform.rotation = startRot * Quaternion.Euler(0f, 360f * t, 0f);

            float diam = Mathf.Lerp(radius * 0.45f, radius * 2.15f, t);
            float h = Mathf.Lerp(0.24f, 0.02f, t);
            ring.transform.localScale = new Vector3(diam, h, diam);
            yield return null;
        }

        if (spinBoss && Object != null && Object.IsValid && Object.HasStateAuthority && IsAlive)
            transform.rotation = startRot;
        if (ring != null) Destroy(ring);
        _slamVfxRoutine = null;
    }

    private IEnumerator BossCleaveSpinAndWaveRoutine(Vector3 groundCenter, float radius)
    {
        EnsureSharedVfxMaterials();
        GameObject ring = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        ring.name = "BossCleave360WaveVFX";
        var col = ring.GetComponent<Collider>();
        if (col != null) Destroy(col);
        ring.transform.position = new Vector3(groundCenter.x, groundCenter.y + 0.85f, groundCenter.z);
        var wr = ring.GetComponent<Renderer>();
        if (wr != null)
        {
            wr.shadowCastingMode = ShadowCastingMode.Off;
            wr.receiveShadows = false;
            if (s_slamInnerFillMat != null) wr.sharedMaterial = s_slamInnerFillMat;
        }

        // หมุนตัวบอสอยู่กับที่ 360° (ไม่เคลื่อนที่ จึงไม่ทะลุกำแพงและไม่กระตุกข้ามเน็ต) พร้อมวงคลื่นดาบกวาดรอบตัว
        Quaternion startRot = transform.rotation;
        const float spinDur = 0.28f;
        float elapsed = 0f;
        while (elapsed < spinDur && ring != null)
        {
            elapsed += Time.deltaTime;
            float t = Mathf.Clamp01(elapsed / spinDur);
            if (Object != null && Object.IsValid && Object.HasStateAuthority && IsAlive)
                transform.rotation = startRot * Quaternion.Euler(0f, 360f * t, 0f);

            float diam = Mathf.Lerp(radius * 0.45f, radius * 2.15f, t);
            float h = Mathf.Lerp(0.18f, 0.02f, t);
            ring.transform.localScale = new Vector3(diam, h, diam);
            yield return null;
        }

        if (Object != null && Object.IsValid && Object.HasStateAuthority && IsAlive)
            transform.rotation = startRot;
        if (ring != null) Destroy(ring);
        _slamVfxRoutine = null;
    }

    // (Boss Enrage, Intro Roar, Singularity, SkyDive, Status & Support RPCs ถูกแยกไปที่ MonsterEnemyNPC.BossVfxRpcs.cs)

    // ---- 3D Height-Aware Hitboxes, Co-op Threat Table, Role Signifiers, Personal Boss Loot & Species RPCs ----

    private bool IsGroundJumpableWaveKit()
    {
        BossSkillKit k = GetBossSkillKit();
        return k == BossSkillKit.MinotaurWarbull || k == BossSkillKit.AncientGolemElite || k == BossSkillKit.DefaultOgre;
    }

    private static bool IsPlayerGroundedForWave(float groundY, float playerY)
    {
        // Jumping clears ground shockwaves cleanly (player jump height ~1.5-2.0m above floor)!
        return playerY <= groundY + 1.35f && playerY >= groundY - 2.2f;
    }

    private static bool IsWithin3DSkillHit(Vector3 centerFloor, Vector3 playerPos, float radius, float maxHeightDiff = 3.6f)
    {
        if (PlanarDistance(centerFloor, playerPos) > radius) return false;
        return playerPos.y <= centerFloor.y + maxHeightDiff && playerPos.y >= centerFloor.y - 2.8f;
    }

    private void TickBossThreatTableAuthority()
    {
        if (!IsBoss || !IsAlive || DamageDealtMap == null || DamageDealtMap.Count < 2) return;

        PlayerCombat currentTarget = ResolveCurrentTarget();
        PlayerCombat bestThreatPlayer = null;
        float bestThreatScore = -1f;
        float currentTargetScore = -1f;

        float maxRange = personalLeashRadius + 6.0f;
        for (int i = 0; i < PlayerCombat.All.Count; i++)
        {
            PlayerCombat p = PlayerCombat.All[i];
            if (p == null || !p.IsSpawned || p.IsDead || SafeZone.IsPlayerInAnySafeZone(p)) continue;
            float dist = PlanarDistance(transform.position, p.transform.position);
            if (dist > maxRange) continue;

            PlayerRef pRef = p.Object != null ? (p.Object.InputAuthority != PlayerRef.None ? p.Object.InputAuthority : p.Object.StateAuthority) : PlayerRef.None;
            float dealt = (pRef != PlayerRef.None && DamageDealtMap.TryGetValue(pRef, out float d)) ? d : 0f;
            // Threat = Damage Dealt + Melee Tank Proximity Bonus (encourages tanks up close & pulls off eternal kiters!)
            float proxBonus = Mathf.Clamp(12f - dist, 0f, 12f) * 18f;
            float score = dealt + proxBonus;

            if (p == currentTarget) currentTargetScore = score;
            if (score > bestThreatScore)
            {
                bestThreatScore = score;
                bestThreatPlayer = p;
            }
        }

        if (bestThreatPlayer != null && bestThreatPlayer != currentTarget && bestThreatPlayer.Object != null &&
            (currentTarget == null || bestThreatScore >= currentTargetScore * 1.15f))
        {
            TargetId = bestThreatPlayer.Object.Id;
            RPC_MonsterSpeciesCallout(GameLocalization.T("AGGRO SHIFT!", "บอสเปลี่ยนเป้าหมาย!"), GetBossSkillVfxColor());
        }
    }

    private void RallyNearbyAlliesAuthority(PlayerCombat target, float radius)
    {
        if (target == null || target.Object == null) return;
        for (int i = 0; i < All.Count; i++)
        {
            if (All[i] is MonsterEnemyNPC ally && ally != this && ally.IsSpawned && ally.IsAlive && !ally.IsBoss)
            {
                if ((ally.State == NpcState.Idle || ally.State == NpcState.Patrol) &&
                    PlanarDistance(transform.position, ally.transform.position) <= radius)
                {
                    ally.TargetId = target.Object.Id;
                    ally.State = NpcState.Chasing;
                }
            }
        }
    }

    private void OnCombatRoleVisualChanged()
    {
        RefreshRoleSignifierVisual();
    }

    private void RefreshRoleSignifierVisual()
    {
        // ปิดลูกกลมสีเขียว/วงแหวนลอยรอบมอนสเตอร์ออกทั้งหมดตามฟีดแบ็ก (#14)
        if (_roleSignifierRoot != null && _roleSignifierRoot.activeSelf)
            _roleSignifierRoot.SetActive(false);
    }

    private IEnumerator SlimeAcidPoolDamageAuthorityRoutine(Vector3 poolPos, float radius, float duration)
    {
        float endAt = Time.time + duration;
        int tickDmg = Mathf.Max(4, Mathf.RoundToInt(AttackDamage * 0.45f));
        while (Time.time < endAt && Object != null && Object.IsValid && Object.HasStateAuthority)
        {
            for (int i = 0; i < PlayerCombat.All.Count; i++)
            {
                PlayerCombat p = PlayerCombat.All[i];
                if (p == null || !p.IsSpawned || p.IsDead || SafeZone.IsPlayerInAnySafeZone(p)) continue;
                if (PlanarDistance(poolPos, p.transform.position) <= radius && IsPlayerGroundedForWave(poolPos.y, p.transform.position.y))
                    p.RPC_ReceiveNpcDamage(Object.Id, tickDmg);
            }
            yield return new WaitForSeconds(0.85f);
        }
    }

    [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
    public void RPC_SlimeDeathAcidPool(Vector3 poolPos, float radius, float duration)
    {
        if (!CombatHud.IsWithinCombatVisualRange(poolPos, false)) return;
        StartCoroutine(SlimeAcidPoolVisualRoutine(poolPos, radius, duration));
    }

    private IEnumerator SlimeAcidPoolVisualRoutine(Vector3 poolPos, float radius, float duration)
    {
        BossVfxFactory.SpawnGroundDecal(poolPos, radius, new Color(0.28f, 0.96f, 0.22f, 0.92f), duration);
        BossVfxFactory.SpawnImpactBurst(poolPos, radius * 0.8f, new Color(0.35f, 1f, 0.25f, 1f), new Color(0.15f, 0.65f, 0.12f, 1f), 20);
        yield return new WaitForSeconds(duration);
    }

    [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
    public void RPC_BossPoiseBreakFeedback()
    {
        ClearActiveSlamTelegraph();
        animatorBridge?.SetStunned(true);
        Color gold = new Color(1.0f, 0.86f, 0.22f, 1f);
        FloatingDamagePopup.SpawnWarning(GetOverheadPopupPosition() + Vector3.up * 0.6f, "POISE BROKEN! +45%", gold, isBoss: true);
        BossVfxFactory.SpawnImpactBurst(transform.position, 4.2f, gold, Color.white, 36);
        // Visual-Only Hit-Stop + Clash Sparks on Poise Break!
        animatorBridge?.TriggerVisualHitStop(0.065f);
        BossVfxFactory.SpawnWeaponClashSparks(transform.position + Vector3.up * 1.4f, gold, 34);
        TriggerLocalBossCameraShake(0.42f, 0.32f, 2.8f);
        if (CombatHud.IsWithinCombatVisualRange(transform.position, true))
        {
            BossStatusEffectController.ShowCinematicBannerLocal(
                GameLocalization.T("⚡ POISE BROKEN  —  +45% TEAM DMG!", "⚡ บอสเสียหลัก!  ทั้งทีมตีแรงขึ้น +45%"),
                GameLocalization.T("4.0s Burst Window — Unleash team skills now!", "ช่วงรุมโจมตี 4.0 วิ — ระดมสกิลพร้อมกันได้เลย!"),
                gold, 2.4f);
        }
    }

    [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
    public void RPC_WeaponClashSparkAndHitStop(Vector3 impactPoint, NetworkBool triggerHitStop)
    {
        if (!CombatHud.IsWithinCombatVisualRange(impactPoint, IsBoss)) return;
        Color sparkCol = IsBoss ? Color.Lerp(GetBossSkillVfxColor(), new Color(1f, 0.88f, 0.35f), 0.65f) : new Color(1f, 0.86f, 0.38f);
        BossVfxFactory.SpawnWeaponClashSparks(impactPoint, sparkCol, triggerHitStop ? 28 : 16);
        if (triggerHitStop)
            animatorBridge?.TriggerVisualHitStop(0.052f);
    }

    private void CacheStrikeWeaponBone()
    {
        _strikeBone = null;
        if (animatorBridge == null || animatorBridge.VisualRoot == null) return;
        if (animatorBridge.Animator != null && animatorBridge.Animator.isHuman)
        {
            _strikeBone = animatorBridge.Animator.GetBoneTransform(HumanBodyBones.RightHand)
                       ?? animatorBridge.Animator.GetBoneTransform(HumanBodyBones.LeftHand);
            if (_strikeBone != null) return;
        }
        Transform[] bones = animatorBridge.VisualRoot.GetComponentsInChildren<Transform>(true);
        for (int i = 0; i < bones.Length; i++)
        {
            string n = bones[i].name;
            if (n.IndexOf("axe", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                n.IndexOf("weapon", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                n.IndexOf("scythe", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                n.IndexOf("hand_r", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                n.IndexOf("RightHand", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                n.IndexOf("Jaw", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                n.IndexOf("hand.R", System.StringComparison.OrdinalIgnoreCase) >= 0)
            {
                _strikeBone = bones[i];
                return;
            }
        }
    }

    [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
    public void RPC_MonsterSpeciesCallout(NetworkString<_16> label, Color color)
    {
        // ปิดป๊อปอัปแจ้งเตือนสถานะมอนสเตอร์ที่รกสายตา (BOSS RESET, GUARD, FLEEING, AGGRO SHIFT ฯลฯ) ตามฟีดแบ็ก (#14)
    }

    [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
    public void RPC_BossChargeTrailBurst(Vector3 floorPos)
    {
        if (!CombatHud.IsWithinCombatVisualRange(floorPos, true)) return;
        Color accent = GetBossSkillVfxColor();
        BossVfxFactory.SpawnImpactBurst(floorPos, 2.2f, accent, Color.white, 16);
        TriggerLocalBossCameraShake(0.18f, 0.12f, 0.8f);
    }

    [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
    public void RPC_GrantPersonalBossLoot([RpcTarget] PlayerRef targetPlayer, Vector3 dropPos, NetworkString<_32> itemId, int quantity, NetworkString<_32> source)
    {
        if (Runner == null) return;
        if (targetPlayer != PlayerRef.None && Runner.LocalPlayer != targetPlayer) return;
        LocalPersonalLoot.SpawnLocalById(dropPos, itemId.ToString(), Mathf.Max(1, quantity), 0, LocalPersonalLoot.DefaultLifetimeSeconds, source.ToString());
    }

    private void TriggerLocalBossCameraShake(float intensity, float duration, float fovPunch)
    {
        if (PlayerFollowCamera.Active == null) return;
        var local = PlayerCombat.Local;
        if (local == null || !local.IsSpawned) return;
        float dist = PlanarDistance(transform.position, local.transform.position);
        if (dist > 45f) return;
        float falloff = Mathf.Clamp01(1f - (dist / 45f) * 0.65f);
        PlayerFollowCamera.Active.TriggerDirectionalShake(local.transform.position - transform.position, intensity * falloff, duration, fovPunch * falloff);
    }

    /// <summary>
    /// Targeted RPC ส่ง Gold รายตัวของมอนสเตอร์ตรงไปยังผู้เล่นที่มีส่วนร่วมทำดาเมจ และกันคนนอกปาร์ตี้ได้เงินจากมอนธรรมดา (#10)
    /// </summary>
    [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
    public void RPC_GrantMonsterGold([RpcTarget] PlayerRef targetPlayer, int amount, NetworkString<_32> source, PlayerRef killerRef, NetworkBool isBossMonster)
    {
        if (amount <= 0 || Runner == null) return;
        if (targetPlayer == PlayerRef.None || Runner.LocalPlayer != targetPlayer) return;

        // สำหรับมอนสเตอร์ทั่วไป: ให้เงินเฉพาะผู้สังหารหรือเพื่อนที่อยู่ในปาร์ตี้เดียวกันเท่านั้น!
        if (!isBossMonster && killerRef != PlayerRef.None &&
            !PartyManager.IsSelfOrPartyMember(killerRef, Runner.LocalPlayer))
        {
            return;
        }

        var local = PlayerCombat.Local;
        if (local != null && local.IsSpawned)
        {
            string src = source.ToString();
            local.AddGold(amount, string.IsNullOrEmpty(src) ? "Monster" : src);
        }
    }

    [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
    public void RPC_NotifyMonsterZoneCleared(int clearedZoneSignature, NetworkString<_64> contributorPayload)
    {
        MonsterSpawnZone.HandleAuthoritativeZoneCleared(clearedZoneSignature, contributorPayload.ToString());
    }

    [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
    public void RPC_NotifyMonsterZoneReset(int resetZoneSignature)
    {
        MonsterSpawnZone.HandleAuthoritativeZoneReset(resetZoneSignature);
    }

    protected override void OnRemoteDamageContributionSynced(PlayerRef attacker, float delta)
    {
        // ซิงก์ดาเมจสะสมรายโซนบนทุกเครื่องแบบเรียลไทม์ (ป้องกันข้อมูลขาดตอนหากเกิด Host Migration หรือ RPC แคมป์เคลียร์ล่าช้า)
        if (ZoneSignature != 0 && attacker != PlayerRef.None && delta > 0f)
        {
            MonsterSpawnZone.RecordZoneDamageFromAuthority(ZoneSignature, attacker, delta);
        }
    }

    public override void StateAuthorityChanged()
    {
        base.StateAuthorityChanged();
        if (!IsSpawned || Object == null || !Object.IsValid) return;
        CancelCoopSoakLocalAndRoutine();
        ResetCoopSoakCooldown(CoopSoakInitialDelaySeconds);

        // ปิด NavMeshAgent เสมอสำหรับ MonsterEnemyNPC (ป้องกันสไลด์/จมพื้นหลังรับช่วง StateAuthority)
        var nav = GetComponent<UnityEngine.AI.NavMeshAgent>();
        if (nav != null && nav.enabled) nav.enabled = false;

        if (Object.HasStateAuthority)
        {
            // คำนวณตัวคูณสายพันธุ์ซ้ำโดยคงเลือดปัจจุบันไว้ (แก้บั๊ก MaxHealth/Defense เพี้ยนหลัง Host ออกจากห้อง)
            _speciesStatsApplied = false;
            ApplySpeciesStatMultipliers();
            if (IsBoss)
            {
                int mult = Mathf.Max(1, CoopPeakPlayerCount);
                NetworkMaxHealth = Mathf.Max(NetworkMaxHealth, MaxHealth);
                MaxHealth = NetworkMaxHealth;
                if (CurrentHealth > MaxHealth) CurrentHealth = MaxHealth;
            }
            _monsterBaseDefense = GetCanonicalBaseDefense();
            if (State == NpcState.Dead && _deathStamp <= 0f)
                _deathStamp = Time.time;
        }
    }

    private void OnGuardVisualStateChanged()
    {
        bool guarding = IsGuarding && IsAlive;
        SetGuardVfxVisible(guarding);
        animatorBridge?.SetGuarding(guarding);
    }

    private void OnStunVisualStateChanged()
    {
        bool stunned = IsStunnedNet && IsAlive;
        animatorBridge?.SetStunned(stunned);
        SetStunVfxVisible(stunned);
    }

    private void OnEnrageVisualStateChanged()
    {
        bool enraged = IsEnragedNet && IsAlive;
        animatorBridge?.SetPersistentEnrageGlow(enraged);
        animatorBridge?.SetSpeedScale(enraged ? 1.18f : 1.0f);
    }

    // ------------------------------------------------------------------ Shared-Material Combat VFX (Guard + Stun + Parry + Boss Slam)

    private static void EnsureSharedVfxMaterials()
    {
        if (s_guardBarrierMat != null && s_guardRingMat != null && s_stunOrbMat != null &&
            s_parryGlintMat != null && s_bruteTelegraphMat != null &&
            s_slamOuterRingMat != null && s_slamInnerFillMat != null) return;

        // Use teammate's Resources-backed URP Transparent Material so Unity NEVER strips the shader in Standalone (.exe) Builds!
        Material urpTransparentTemplate = UrpMaterialHelper.GetUnlitTransparentMaterial();
        Shader fallbackShader = urpTransparentTemplate == null
            ? (Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Sprites/Default") ?? Shader.Find("Unlit/Color"))
            : null;
        if (urpTransparentTemplate == null && fallbackShader == null) return;

        if (s_guardBarrierMat == null)
            s_guardBarrierMat = CreateSharedTransparentVfxMaterial(urpTransparentTemplate, fallbackShader, "Mat_MonsterGuardBarrier_Shared", new Color(1.0f, 0.68f, 0.16f, 0.30f));
        if (s_guardRingMat == null)
            s_guardRingMat = CreateSharedTransparentVfxMaterial(urpTransparentTemplate, fallbackShader, "Mat_MonsterGuardRing_Shared", new Color(1.0f, 0.78f, 0.22f, 0.55f));
        if (s_stunOrbMat == null)
            s_stunOrbMat = CreateSharedTransparentVfxMaterial(urpTransparentTemplate, fallbackShader, "Mat_MonsterStunOrb_Shared", new Color(1.0f, 0.90f, 0.25f, 0.95f));
        if (s_parryGlintMat == null)
            s_parryGlintMat = CreateSharedTransparentVfxMaterial(urpTransparentTemplate, fallbackShader, "Mat_MonsterParryGlint_Shared", new Color(1.0f, 0.34f, 0.12f, 0.92f));
        if (s_bruteTelegraphMat == null)
            s_bruteTelegraphMat = CreateSharedTransparentVfxMaterial(urpTransparentTemplate, fallbackShader, "Mat_MonsterBruteRing_Shared", new Color(0.95f, 0.16f, 0.10f, 0.45f));
        if (s_slamOuterRingMat == null)
            s_slamOuterRingMat = CreateSharedTransparentVfxMaterial(urpTransparentTemplate, fallbackShader, "Mat_BossSlamOuter_Shared", new Color(1.0f, 0.15f, 0.10f, 0.42f));
        if (s_slamInnerFillMat == null)
            s_slamInnerFillMat = CreateSharedTransparentVfxMaterial(urpTransparentTemplate, fallbackShader, "Mat_BossSlamInner_Shared", new Color(1.0f, 0.32f, 0.10f, 0.55f));
    }

    private static Material CreateSharedTransparentVfxMaterial(Material urpTemplate, Shader fallbackShader, string matName, Color col)
    {
        Material mat = urpTemplate != null ? new Material(urpTemplate) : new Material(fallbackShader);
        mat.name = matName;
        if (urpTemplate != null)
            UrpMaterialHelper.ConfigureUrpTransparent(mat);
        if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", col);
        if (mat.HasProperty("_Color")) mat.SetColor("_Color", col);
        return mat;
    }

    private void ClearActiveSlamTelegraph()
    {
        if (_activeSlamTelegraphGo != null)
        {
            Destroy(_activeSlamTelegraphGo);
            _activeSlamTelegraphGo = null;
        }
    }

    private IEnumerator BossSlamTelegraphRoutine(Vector3 groundCenter, float radius, float duration)
    {
        EnsureSharedVfxMaterials();
        ClearActiveSlamTelegraph();

        GameObject root = new GameObject("BossSlamTelegraphVFX");
        root.transform.position = new Vector3(groundCenter.x, groundCenter.y + 0.06f, groundCenter.z);
        _activeSlamTelegraphGo = root;

        GameObject outerDisc = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        outerDisc.name = "OuterBoundary";
        var oc = outerDisc.GetComponent<Collider>();
        if (oc != null) Destroy(oc);
        outerDisc.transform.SetParent(root.transform, false);
        outerDisc.transform.localScale = new Vector3(radius * 2f, 0.015f, radius * 2f);
        var or = outerDisc.GetComponent<Renderer>();
        if (or != null)
        {
            or.shadowCastingMode = ShadowCastingMode.Off;
            or.receiveShadows = false;
            if (s_slamOuterRingMat != null) or.sharedMaterial = s_slamOuterRingMat;
        }

        GameObject innerFill = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        innerFill.name = "InnerFill";
        var ic = innerFill.GetComponent<Collider>();
        if (ic != null) Destroy(ic);
        innerFill.transform.SetParent(root.transform, false);
        innerFill.transform.localPosition = new Vector3(0f, 0.02f, 0f);
        innerFill.transform.localScale = new Vector3(0.2f, 0.02f, 0.2f);
        var ir = innerFill.GetComponent<Renderer>();
        if (ir != null)
        {
            ir.shadowCastingMode = ShadowCastingMode.Off;
            ir.receiveShadows = false;
            if (s_slamInnerFillMat != null) ir.sharedMaterial = s_slamInnerFillMat;
        }
        AttachRedDangerRingOutline(root.transform, Vector3.zero, radius, 0.24f);
        BossVfxFactory.NotifyLegacyBossVfxCreated(root);

        float start = Time.time;
        float safeDur = Mathf.Max(0.1f, duration);
        while (Time.time - start < safeDur && _activeSlamTelegraphGo != null && IsAlive)
        {
            float t = Mathf.Clamp01((Time.time - start) / safeDur);
            float d = Mathf.Lerp(0.3f, radius * 2f, t);
            innerFill.transform.localScale = new Vector3(d, 0.02f, d);
            yield return null;
        }

        ClearActiveSlamTelegraph();
        _slamVfxRoutine = null;
    }

    private IEnumerator BossSlamShockwaveRoutine(Vector3 groundCenter, float radius)
    {
        EnsureSharedVfxMaterials();
        GameObject wave = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        wave.name = "BossSlamShockwaveVFX";
        var wc = wave.GetComponent<Collider>();
        if (wc != null) Destroy(wc);
        wave.transform.position = new Vector3(groundCenter.x, groundCenter.y + 0.12f, groundCenter.z);
        var wr = wave.GetComponent<Renderer>();
        if (wr != null)
        {
            wr.shadowCastingMode = ShadowCastingMode.Off;
            wr.receiveShadows = false;
            if (s_slamInnerFillMat != null) wr.sharedMaterial = s_slamInnerFillMat;
        }

        float start = Time.time;
        const float waveDur = 0.28f;
        while (Time.time - start < waveDur && wave != null)
        {
            float t = (Time.time - start) / waveDur;
            float diam = Mathf.Lerp(radius * 0.6f, radius * 2.25f, t);
            float h = Mathf.Lerp(0.28f, 0.01f, t);
            wave.transform.localScale = new Vector3(diam, h, diam);
            yield return null;
        }

        if (wave != null) Destroy(wave);
        _slamVfxRoutine = null;
    }

    private void BuildCombatVfx()
    {
        EnsureSharedVfxMaterials();

        // Dynamically calibrate VFX height & size to this monster's real world height (Slime 1.1m .. BossOgre 3.2m!)
        float modelHeight = animatorBridge?.Config != null ? Mathf.Max(0.8f, animatorBridge.Config.targetWorldHeight) : 2.15f;
        float rootScaleY = Mathf.Max(0.1f, transform.localScale.y);
        float groundLocalY = -GetGroundPivotHeight() / rootScaleY;
        float heightScale = Mathf.Clamp(modelHeight / 2.15f, 0.55f, 1.45f);
        _vfxHeightScale = heightScale;
        float chestLocalY = groundLocalY + (modelHeight * 0.50f / rootScaleY);
        float headLocalY = groundLocalY + (modelHeight / rootScaleY) + (0.22f / rootScaleY);

        // 1. Guard Shield VFX
        if (_guardVfxRoot == null)
        {
            Transform existing = transform.Find("MonsterGuardVFX");
            if (existing != null)
            {
                _guardVfxRoot = existing.gameObject;
                _guardShieldMesh = existing.Find("GuardBarrier");
                _guardRingMesh = existing.Find("GuardRing");
                _guardVfxRoot.SetActive(false);
            }
            else
            {
                // ปิดลูกกลมสีส้ม GuardBarrier ตามฟีดแบ็ก (#14) — คงโครง _guardVfxRoot เปล่าไว้ไม่ให้ NullRef
                _guardVfxRoot = new GameObject("MonsterGuardVFX");
                _guardVfxRoot.transform.SetParent(transform, false);
                _guardVfxRoot.transform.localPosition = Vector3.zero;
                _guardVfxRoot.SetActive(false);
            }
        }

        // 2. Orbiting Stun Halo VFX (ปิดลูกกลมสีเหลือง StunStar_0..2 บนหัวมอนตามฟีดแบ็ก #14)
        if (_stunVfxRoot == null)
        {
            Transform existingStun = transform.Find("MonsterStunVFX");
            if (existingStun != null)
            {
                _stunVfxRoot = existingStun.gameObject;
                _stunOrbitPivot = existingStun.Find("OrbitPivot") ?? existingStun;
                _stunVfxRoot.SetActive(false);
            }
            else
            {
                _stunVfxRoot = new GameObject("MonsterStunVFX");
                _stunVfxRoot.transform.SetParent(transform, false);
                _stunVfxRoot.transform.localPosition = new Vector3(0f, headLocalY, 0f);
                _stunOrbitPivot = _stunVfxRoot.transform;
                _stunVfxRoot.SetActive(false);
            }
        }

        // 3. Parry Telegraph Glint VFX (bright flash 0.22s before swing lands -> tells player "PARRY NOW!")
        if (_parryGlintRoot == null)
        {
            Transform existingGlint = transform.Find("MonsterParryGlintVFX");
            if (existingGlint != null)
            {
                _parryGlintRoot = existingGlint.gameObject;
                _parryGlintRoot.SetActive(false);
            }
            else
            {
                GameObject glint = GameObject.CreatePrimitive(PrimitiveType.Cube);
                glint.name = "MonsterParryGlintVFX";
                var gcol = glint.GetComponent<Collider>();
                if (gcol != null) Destroy(gcol);
                glint.transform.SetParent(transform, false);
                glint.transform.localPosition = new Vector3(0.15f * heightScale, chestLocalY + 0.20f, 0.65f * heightScale);
                glint.transform.localRotation = Quaternion.Euler(45f, 45f, 0f);
                glint.transform.localScale = Vector3.one * (0.30f * heightScale);
                var gr = glint.GetComponent<Renderer>();
                if (gr != null)
                {
                    gr.shadowCastingMode = ShadowCastingMode.Off;
                    gr.receiveShadows = false;
                    if (s_parryGlintMat != null) gr.sharedMaterial = s_parryGlintMat;
                }
                _parryGlintRoot = glint;
                _parryGlintRoot.SetActive(false);
            }
        }

        // 4. Brute Ground Telegraph Ring (only activated for Brute archetype heavy slams)
        if (_bruteRingRoot == null)
        {
            Transform existingBrute = transform.Find("MonsterBruteRingVFX");
            if (existingBrute != null)
            {
                _bruteRingRoot = existingBrute.gameObject;
                _bruteRingRoot.SetActive(false);
            }
            else
            {
                GameObject ring = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                ring.name = "MonsterBruteRingVFX";
                var bcol = ring.GetComponent<Collider>();
                if (bcol != null) Destroy(bcol);
                ring.transform.SetParent(transform, false);
                ring.transform.localPosition = new Vector3(0f, groundLocalY + 0.05f, 0.65f * heightScale);
                ring.transform.localScale = new Vector3(1.5f * heightScale, 0.02f, 1.5f * heightScale);
                var br = ring.GetComponent<Renderer>();
                if (br != null)
                {
                    br.shadowCastingMode = ShadowCastingMode.Off;
                    br.receiveShadows = false;
                    if (s_bruteTelegraphMat != null) br.sharedMaterial = s_bruteTelegraphMat;
                }
                _bruteRingRoot = ring;
                _bruteRingRoot.SetActive(false);
            }
        }
    }

    private void SetGuardVfxVisible(bool visible)
    {
        if (_guardVfxRoot != null && _guardVfxRoot.activeSelf != visible)
            _guardVfxRoot.SetActive(visible);
    }

    private void SetStunVfxVisible(bool visible)
    {
        if (_stunVfxRoot != null && _stunVfxRoot.activeSelf != visible)
            _stunVfxRoot.SetActive(visible);
    }

    private void SetParryGlintVisible(bool visible)
    {
        if (_parryGlintRoot != null && _parryGlintRoot.activeSelf != visible)
            _parryGlintRoot.SetActive(visible);
    }

    private void SetBruteRingVisible(bool visible)
    {
        if (_bruteRingRoot != null && _bruteRingRoot.activeSelf != visible)
            _bruteRingRoot.SetActive(visible);
    }

    // ------------------------------------------------------------------ Optional 3D Spatial Audio

    private void EnsureAudioSource()
    {
        if (_audioSource != null) return;
        _audioSource = GetComponent<AudioSource>();
        if (_audioSource == null)
        {
            _audioSource = gameObject.AddComponent<AudioSource>();
            _audioSource.playOnAwake = false;
            _audioSource.spatialBlend = 1.0f;
            _audioSource.minDistance = 3.0f;
            _audioSource.maxDistance = 22.0f;
            _audioSource.rolloffMode = AudioRolloffMode.Linear;
        }
    }

    private void PlayClip(AudioClip clip)
    {
        if (clip == null || _audioSource == null) return;
        float vol = animatorBridge?.Config != null ? animatorBridge.Config.audioVolume : 0.85f;
        _audioSource.pitch = Random.Range(0.94f, 1.06f);
        _audioSource.PlayOneShot(clip, vol);
    }

    private void PlayRandomClip(AudioClip[] clips)
    {
        if (clips == null || clips.Length == 0) return;
        AudioClip pick = clips[Random.Range(0, clips.Length)];
        PlayClip(pick);
    }

    // ------------------------------------------------------------------ Targeting, Movement & Terrain-Safe Grounding

    private bool TryAcquireSoloTarget()
    {
        PlayerCombat best = null;
        float bestDist = personalAggroRadius;
        float cosHalfCone = Mathf.Cos(Mathf.Clamp(hybridVisionConeAngle, 45f, 180f) * 0.5f * Mathf.Deg2Rad);

        for (int i = 0; i < PlayerCombat.All.Count; i++)
        {
            var p = PlayerCombat.All[i];
            if (p == null || !p.IsSpawned || p.IsDead) continue;
            if (SafeZone.IsPlayerInAnySafeZone(p)) continue;

            Vector3 toPlayer = p.transform.position - transform.position;
            toPlayer.y = 0f;
            float d = toPlayer.magnitude;
            if (d > bestDist) continue;

            // Stealth Vision Cone (110° front) + Back Hearing Radius (1.15m) so players can Stealth Assassinate (3.0x) from behind!
            bool heardBehind = d <= hybridBackHearingRadius;
            bool seenInFront = d < 0.05f || Vector3.Dot(transform.forward, toPlayer / d) >= cosHalfCone;
            if (!heardBehind && !seenInFront) continue;

            bestDist = d;
            best = p;
        }
        if (best == null) return false;

        TargetId = best.Object.Id;
        State = NpcState.Chasing;
        return true;
    }

    private PlayerCombat ResolveCurrentTarget()
    {
        if (!TargetId.IsValid) return null;
        for (int i = 0; i < PlayerCombat.All.Count; i++)
        {
            var p = PlayerCombat.All[i];
            if (p != null && p.IsSpawned && p.Object.Id == TargetId) return p;
        }
        return null;
    }

    /// <summary>
    /// Co-op accurate attacker resolver: prioritizes players currently in their active melee hit window
    /// or facing this monster with a chained combo, falling back to nearest living player.
    /// </summary>
    private PlayerCombat FindLikelyAttacker(float maxDist)
    {
        PlayerCombat bestSwing = null;
        float bestSwingScore = float.MinValue;

        PlayerCombat nearest = null;
        float nearestDist = maxDist;

        for (int i = 0; i < PlayerCombat.All.Count; i++)
        {
            var p = PlayerCombat.All[i];
            if (p == null || !p.IsSpawned || p.IsDead) continue;

            float d = PlanarDistance(transform.position, p.transform.position);
            if (d > maxDist) continue;

            if (d < nearestDist)
            {
                nearestDist = d;
                nearest = p;
            }

            Vector3 toMe = transform.position - p.transform.position;
            toMe.y = 0f;
            float facingDot = toMe.sqrMagnitude > 0.01f ? Vector3.Dot(p.transform.forward, toMe.normalized) : 1f;

            float score = 0f;
            if (p.IsHitWindowOpen) score += 100f;
            if (p.ComboStep >= 3) score += 25f;
            else if (p.ComboStep == 2) score += 10f;
            if (facingDot > 0.25f) score += 15f * facingDot;
            score -= d * 2f;

            if (p.IsHitWindowOpen && score > bestSwingScore)
            {
                bestSwingScore = score;
                bestSwing = p;
            }
        }

        if (bestSwing != null) return bestSwing;
        return nearest ?? ResolveCurrentTarget();
    }

    private float MoveTowardsLocal(Vector3 destination, float speed, float dt)
    {
        Vector3 pos = transform.position;
        Vector3 navTarget = destination;

        // Zero-Sink NavMesh A* Pathfinding (used automatically on arenas with baked NavMeshSurface like Arena 5 Swamp & Arena 3 Colosseum!)
        // Routes intelligently around ponds, ribcages, bridges, and pillars WITHOUT enabling NavMeshAgent (zero Y-pivot sinking!).
        float straightDist = PlanarDistance(pos, destination);
        if (straightDist > 2.2f)
        {
            if (Time.time >= _nextNavPathAt)
            {
                _nextNavPathAt = Time.time + 0.38f;
                if (_navPath == null) _navPath = new UnityEngine.AI.NavMeshPath();
                float pivotH = GetGroundPivotHeight();
                Vector3 startFloor = new Vector3(pos.x, pos.y - pivotH, pos.z);
                Vector3 endFloor = new Vector3(destination.x, destination.y - pivotH, destination.z);
                if (UnityEngine.AI.NavMesh.SamplePosition(startFloor, out UnityEngine.AI.NavMeshHit sHit, 3.0f, UnityEngine.AI.NavMesh.AllAreas) &&
                    UnityEngine.AI.NavMesh.SamplePosition(endFloor, out UnityEngine.AI.NavMeshHit eHit, 4.5f, UnityEngine.AI.NavMesh.AllAreas) &&
                    UnityEngine.AI.NavMesh.CalculatePath(sHit.position, eHit.position, UnityEngine.AI.NavMesh.AllAreas, _navPath) &&
                    _navPath.corners != null && _navPath.corners.Length >= 2)
                {
                    _navNextCorner = _navPath.corners[1];
                    _hasNavCorner = true;
                }
                else
                {
                    _hasNavCorner = false;
                }
            }
            if (_hasNavCorner && PlanarDistance(pos, _navNextCorner) > 0.65f)
                navTarget = _navNextCorner;
        }
        else
        {
            _hasNavCorner = false;
        }

        Vector3 delta = navTarget - pos;
        delta.y = 0f;
        float dist = delta.magnitude;
        if (dist < 0.0001f) return 0f;

        Vector3 desiredDir = delta / dist;
        Vector3 steered = ComputeAvoidanceDir(pos, desiredDir, Mathf.Min(dist, obstacleProbeDist));
        Vector3 sep = ComputeSeparation(pos);
        Vector3 finalDir = steered + sep * 0.55f;
        finalDir.y = 0f;
        finalDir = finalDir.sqrMagnitude > 0.0001f ? finalDir.normalized : steered;

        float step = Mathf.Min(speed * dt, dist);
        Vector3 nextPos = pos + finalDir * step;

        // Anti-Cheese Boss Arena Boundary Clamp: keep active bosses cleanly inside their arena Fog Barrier!
        if (IsBoss && (State == NpcState.Chasing || State == NpcState.Attacking) && HomePosition != Vector3.zero)
        {
            float maxArenaRad = Mathf.Max(14f, personalLeashRadius * 0.85f);
            Vector3 fromHome = nextPos - HomePosition;
            fromHome.y = 0f;
            if (fromHome.magnitude > maxArenaRad)
            {
                Vector3 clamped = HomePosition + fromHome.normalized * maxArenaRad;
                nextPos.x = clamped.x;
                nextPos.z = clamped.z;
            }
        }

        // Dense-obstacle stuck recovery (Swamp ribcages / Colosseum pillars): flip sidestep bias if pinned > 0.75s
        if (PlanarDistance(pos, _moveStuckRefPos) < 0.25f && step > 0.02f)
        {
            _moveStuckAccum += dt;
            if (_moveStuckAccum >= 0.75f)
            {
                _avoidDirSign = _avoidDirSign == 0 ? 1 : -_avoidDirSign;
                _monsterAvoidSignUntil = Time.time + 1.4f;
                Vector3 sidestep = new Vector3(-finalDir.z, 0f, finalDir.x) * (_avoidDirSign * step * 1.15f);
                nextPos = pos + sidestep;
                _moveStuckAccum = 0f;
            }
        }
        else
        {
            _moveStuckRefPos = pos;
            _moveStuckAccum = 0f;
        }

        ResolveObstaclePenetrationLocal(ref nextPos);
        EnforceSafeZoneLocal(ref nextPos);
        nextPos.y = pos.y;
        SnapToGround(ref nextPos, searchUp: 3.0f, searchDown: 12.0f);

        transform.position = nextPos;
        if (dt > 0.0001f)
            _currentMoveSpeed = PlanarDistance(pos, nextPos) / dt;

        FaceDirection(finalDir, dt);
        return PlanarDistance(nextPos, destination);
    }

    private float GetGroundPivotHeight()
    {
        if (BodyCollider is CapsuleCollider cap)
            return Mathf.Max(0.2f, (cap.height * 0.5f - cap.center.y) * Mathf.Abs(transform.lossyScale.y));
        return Mathf.Max(0.2f, 1.0f * Mathf.Abs(transform.lossyScale.y));
    }

    private bool SnapToGround(ref Vector3 pos, float searchUp = 3.0f, float searchDown = 12.0f, bool preferHighestDeck = false)
    {
        // เลือกพื้นผิวที่เดินได้ที่ "สูงที่สุด" ภายในระยะก้าวขึ้น-ลงที่ปลอดภัย [currentFootY - minDrop .. currentFootY + maxStepUp]
        // ป้องกันบอสบนลานหินยกสูง (เช่น โคลอสเซียม Minotaur Y=6.20 ที่มีหญ้า Y=5.00 ซ่อนอยู่ข้างใต้!) ตกทะลุลงไปเดินบนหญ้าใต้พื้นหินจนจมถึงเข่า!
        float pivotH = GetGroundPivotHeight();
        float currentFootY = pos.y - pivotH;
        float maxStepUp = preferHighestDeck ? 3.2f : 2.15f;
        float maxStepDown = preferHighestDeck ? 8.0f : (searchDown < 18f ? 2.6f : 12.0f);

        Vector3 origin = new Vector3(pos.x, pos.y + searchUp, pos.z);
        int count = Physics.RaycastNonAlloc(origin, Vector3.down, s_monsterCastBuf, searchUp + searchDown, ~0, QueryTriggerInteraction.Ignore);

        bool foundBand = false;
        float highestBandY = float.MinValue;

        bool foundFallback = false;
        float bestFallbackY = currentFootY;
        float bestFallbackDelta = float.MaxValue;

        for (int i = 0; i < count; i++)
        {
            RaycastHit h = s_monsterCastBuf[i];
            if (h.collider == null || h.collider == BodyCollider || h.normal.y < 0.45f) continue;
            if (h.collider.attachedRigidbody != null) continue;
            if (h.collider.GetComponentInParent<EnemyNPC>() != null) continue;
            if (h.collider.GetComponentInParent<PlayerCombat>() != null) continue;
            if (h.collider.name.IndexOf("Water", System.StringComparison.OrdinalIgnoreCase) >= 0) continue;

            float y = h.point.y;
            if (y >= currentFootY - maxStepDown && y <= currentFootY + maxStepUp)
            {
                if (!foundBand || y > highestBandY)
                {
                    highestBandY = y;
                    foundBand = true;
                }
            }
            else if (preferHighestDeck || searchDown >= 18f)
            {
                float delta = Mathf.Abs(y - currentFootY);
                if (!foundFallback || delta < bestFallbackDelta)
                {
                    bestFallbackDelta = delta;
                    bestFallbackY = y;
                    foundFallback = true;
                }
            }
        }

        if (foundBand)
        {
            pos.y = highestBandY + pivotH;
            return true;
        }
        if (foundFallback)
        {
            pos.y = bestFallbackY + pivotH;
            return true;
        }
        return false;
    }

    private static void EnforceSafeZoneLocal(ref Vector3 candidatePos)
    {
        var zone = SafeZone.Instance;
        if (zone == null) return;
        Vector3 diff = candidatePos - zone.Center;
        diff.y = 0f;
        float minDist = zone.Radius + 0.6f;
        float d = diff.magnitude;
        if (d < minDist)
        {
            Vector3 pushDir = d > 0.001f ? diff / d : Vector3.forward;
            candidatePos.x = zone.Center.x + pushDir.x * minDist;
            candidatePos.z = zone.Center.z + pushDir.z * minDist;
        }
    }

    private Vector3 ComputeAvoidanceDir(Vector3 pos, Vector3 desiredDir, float checkDist)
    {
        if (!ProbeObstacleLocal(pos, desiredDir, checkDist, out RaycastHit directHit))
            return desiredDir;

        if (Time.time > _monsterAvoidSignUntil || _avoidDirSign == 0)
        {
            Vector3 right = new Vector3(desiredDir.z, 0f, -desiredDir.x);
            _avoidDirSign = Vector3.Dot(directHit.normal, right) >= 0f ? 1 : -1;
            _monsterAvoidSignUntil = Time.time + 1.15f;
        }

        float[] angles = { 22f, 45f, 70f, 98f, 130f };
        int[] signs = { _avoidDirSign, -_avoidDirSign };

        for (int s = 0; s < signs.Length; s++)
        {
            for (int a = 0; a < angles.Length; a++)
            {
                Vector3 candidate = Quaternion.Euler(0f, angles[a] * signs[s], 0f) * desiredDir;
                candidate.y = 0f;
                candidate.Normalize();
                if (!ProbeObstacleLocal(pos, candidate, checkDist, out _))
                {
                    _avoidDirSign = signs[s];
                    _monsterAvoidSignUntil = Time.time + 0.9f;
                    return candidate;
                }
            }
        }
        return desiredDir;
    }

    private bool ProbeObstacleLocal(Vector3 pos, Vector3 dir, float distance, out RaycastHit closest, float probeHeightOffset = 0.95f)
    {
        closest = default;
        float footY = pos.y - GetGroundPivotHeight();
        Vector3 origin = new Vector3(pos.x, footY + probeHeightOffset, pos.z);
        int count = Physics.SphereCastNonAlloc(origin, obstacleProbeRad, dir, s_monsterCastBuf, distance, ~0, QueryTriggerInteraction.Ignore);
        float bestDist = float.MaxValue;
        bool found = false;
        for (int i = 0; i < count; i++)
        {
            RaycastHit h = s_monsterCastBuf[i];
            // CRITICAL: NEVER treat walkable floors, ramps, or the Colosseum center disc (normal.y >= 0.55) as a solid wall!
            if (h.normal.y >= 0.55f) continue;
            if (!IsObstacleCollider(h.collider, footY)) continue;
            if (h.distance < bestDist) { bestDist = h.distance; closest = h; found = true; }
        }
        return found;
    }

    private bool HasClearLineLocal(Vector3 targetPos)
    {
        float footY = transform.position.y - GetGroundPivotHeight();
        Vector3 origin = new Vector3(transform.position.x, footY + 1.0f, transform.position.z);
        Vector3 end = new Vector3(targetPos.x, targetPos.y + 0.1f, targetPos.z);
        Vector3 delta = end - origin;
        float dist = delta.magnitude;
        if (dist < 0.05f) return true;

        int count = Physics.RaycastNonAlloc(origin, delta / dist, s_monsterCastBuf, dist, ~0, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < count; i++)
        {
            if (IsObstacleCollider(s_monsterCastBuf[i].collider, footY))
                return false;
        }
        return true;
    }

    private Vector3 ComputeSeparation(Vector3 pos)
    {
        Vector3 push = Vector3.zero;
        for (int i = 0; i < All.Count; i++)
        {
            EnemyNPC other = All[i];
            if (other == null || other == this || !other.IsAlive) continue;
            Vector3 diff = pos - other.transform.position;
            diff.y = 0f;
            float d = diff.magnitude;
            if (d > 0.001f && d < allySepRadius)
                push += (diff / d) * ((allySepRadius - d) / allySepRadius);
        }
        return push;
    }

    private bool ResolveObstaclePenetrationLocal(ref Vector3 candidatePos)
    {
        if (BodyCollider == null) return false;
        float footY = candidatePos.y - GetGroundPivotHeight();
        Vector3 center = new Vector3(candidatePos.x, footY + 1.0f, candidatePos.z);
        int count = Physics.OverlapSphereNonAlloc(center, 1.4f, s_monsterOverlapBuf, ~0, QueryTriggerInteraction.Ignore);
        bool pushed = false;

        for (int i = 0; i < count; i++)
        {
            Collider col = s_monsterOverlapBuf[i];
            if (!IsObstacleCollider(col, footY)) continue;

            if (Physics.ComputePenetration(
                BodyCollider, candidatePos, transform.rotation,
                col, col.transform.position, col.transform.rotation,
                out Vector3 penDir, out float penDist))
            {
                penDir.y = 0f;
                if (penDir.sqrMagnitude > 0.0001f)
                {
                    candidatePos += penDir.normalized * (penDist + 0.02f);
                    pushed = true;
                }
            }
        }
        return pushed;
    }

    /// <summary>
    /// Elevation-safe obstacle check: ignores TerrainCollider and any floor slab at/below step height
    /// relative to the monster's current foot position (works on hills, bridges, and upper floors!).
    /// </summary>
    private bool IsObstacleCollider(Collider col, float referenceFootY)
    {
        if (col == null || col.isTrigger || col == BodyCollider) return false;
        if (col is TerrainCollider) return false;
        if (col.GetComponentInParent<EnemyNPC>() != null) return false;
        if (col.GetComponentInParent<PlayerCombat>() != null) return false;
        return col.bounds.max.y > referenceFootY + walkableStepHeight;
    }

    private void FaceTowards(Vector3 worldPoint, float dt)
    {
        Vector3 d = worldPoint - transform.position;
        d.y = 0f;
        if (d.sqrMagnitude > 0.0001f) FaceDirection(d.normalized, dt);
    }

    private void FaceInstant(Vector3 worldPoint)
    {
        Vector3 d = worldPoint - transform.position;
        d.y = 0f;
        if (d.sqrMagnitude > 0.0001f)
            transform.rotation = Quaternion.LookRotation(d.normalized, Vector3.up);
    }

    private void FaceDirection(Vector3 dir, float dt)
    {
        transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(dir, Vector3.up), 1f - Mathf.Exp(-rotationSpeed * dt));
    }

    private static float PlanarDistance(Vector3 a, Vector3 b)
    {
        a.y = 0f; b.y = 0f;
        return Vector3.Distance(a, b);
    }

    private void EnsureBridgeAndListeners()
    {
        if (animatorBridge == null) animatorBridge = GetComponent<MonsterAnimatorBridge>();
        if (animatorBridge == null) animatorBridge = GetComponentInChildren<MonsterAnimatorBridge>();

        if (!_listenersWired)
        {
            _listenersWired = true;
            onHit.RemoveListener(HandleBaseOnHit);
            onHit.AddListener(HandleBaseOnHit);
            onDeath.RemoveListener(HandleBaseOnDeath);
            onDeath.AddListener(HandleBaseOnDeath);
        }
    }

    private void RemoveListeners()
    {
        if (!_listenersWired) return;
        _listenersWired = false;
        onHit.RemoveListener(HandleBaseOnHit);
        onDeath.RemoveListener(HandleBaseOnDeath);
    }

    // ------------------------------------------------------------------ Group 1/2/4: Arena Gimmicks, Champion Visuals & Weapon Trails

    private string GetBossIntroSubtitleHint()
    {
        return GetBossSkillKit() switch
        {
            BossSkillKit.MinotaurWarbull => GameLocalization.T(
                "Colosseum Warbull  •  Bait Charge into Pillars to STUN!  •  Weak: Heavy/Parry",
                "กระทิงยักษ์โคลอสเซียม  •  ล่อพุ่งชนเสาเพื่อ Stun!  •  แพ้ทาง: ตีหนัก/Parry"),
            BossSkillKit.UnknownFrostVoid => GameLocalization.T(
                "Frost Void Trio  •  Killing 1 Enrages Siblings!  •  Weak: Magic",
                "บอสปริศนา 3 ร่าง  •  ฆ่า 1 ตัวปลุกความโกรธร่างที่เหลือ!  •  แพ้ทาง: เวทมนตร์"),
            BossSkillKit.SoulEaterDragon => GameLocalization.T(
                "Soul-Devouring Dragon  •  Step in Violet Crystal Ring to Stop Heal!  •  Weak: Combo 3+",
                "มังกรกินวิญญาณ  •  เหยียบวงคริสตัลม่วงเพื่อหยุดฮีล!  •  แพ้ทาง: คอมโบ 3+"),
            BossSkillKit.DragonFlyInferno => GameLocalization.T(
                "Inferno Sky Dragon  •  Roll 2x to Extinguish Burn • Avoid Lava!  •  Weak: Magic",
                "มังกรเพลิงเวหา  •  กลิ้ง 2 ครั้งดับไฟ • หลบบ่อลาวา!  •  แพ้ทาง: เวท/ระยะไกล"),
            BossSkillKit.LordOfDeathNecro => GameLocalization.T(
                "Sovereign of the Boneyard  •  Purify Emerald Totem to Execute Undead!  •  Weak: Heavy",
                "จ้าวแห่งความตาย  •  เหยียบวงเสาเขียวทำลายสมุน!  •  แพ้ทาง: ตีหนัก/Purify"),
            _ => BossDisplayTitle
        };
    }

    private void PulseWeaponTrailBrief(float duration)
    {
        if (_weaponTrail == null || !gameObject.activeInHierarchy) return;
        StartCoroutine(WeaponTrailPulseRoutine(duration));
    }

    private IEnumerator WeaponTrailPulseRoutine(float duration)
    {
        if (_weaponTrail != null) _weaponTrail.emitting = true;
        yield return new WaitForSeconds(Mathf.Clamp(duration, 0.15f, 0.8f));
        if (_weaponTrail != null) _weaponTrail.emitting = false;
    }

    private void OnChampionVisualChanged()
    {
        RefreshChampionVisual();
    }

    private void RefreshChampionVisual()
    {
        if (IsBoss) return;
        if (IsChampionNet)
        {
            if (_capturedInitialScale)
                transform.localScale = _initialPrefabScale * 1.24f;
            if (!gameObject.name.Contains("[CHAMPION]"))
                gameObject.name = "[CHAMPION] " + gameObject.name;
            if (_championAuraPs == null)
                _championAuraPs = BossVfxFactory.AttachChampionGoldenAura(transform, 0.65f);
        }
        else if (_championAuraPs != null)
        {
            Destroy(_championAuraPs.gameObject);
            _championAuraPs = null;
        }
    }

    private void ClearActiveArenaGimmick()
    {
        if (_arenaGimmickRoutine != null) { StopCoroutine(_arenaGimmickRoutine); _arenaGimmickRoutine = null; }
        if (_activeArenaGimmickGo != null) { Destroy(_activeArenaGimmickGo); _activeArenaGimmickGo = null; }
        if (Object != null && Object.IsValid && Object.HasStateAuthority)
            RPC_BossArenaGimmickState(0, Vector3.zero, 0f);
    }

    [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
    public void RPC_MinotaurPillarWallSlam(Vector3 wallPos)
    {
        ClearActiveSlamTelegraph();
        animatorBridge?.ReleaseSkill();
        animatorBridge?.SetStunned(true);
        animatorBridge?.TriggerVisualHitStop(0.07f);
        BossVfxFactory.SpawnWeaponClashSparks(wallPos + Vector3.up * 1.2f, new Color(1.0f, 0.78f, 0.22f, 1f), 46);
        BossVfxFactory.SpawnFootstepDust(wallPos, 1.8f, new Color(0.95f, 0.82f, 0.65f, 0.85f));
        BossVfxFactory.SpawnGroundDecal(wallPos, 3.8f, new Color(1.0f, 0.56f, 0.18f, 0.9f), 5.0f);
        TriggerLocalBossCameraShake(0.48f, 0.42f, 2.8f);
        FloatingDamagePopup.SpawnWarning(GetOverheadPopupPosition() + Vector3.up * 0.7f,
            GameLocalization.T("WALL SLAM! STUNNED!", "ชนเสามึนงง!"), new Color(1.0f, 0.88f, 0.20f, 1f), isBoss: true);
    }

    private void TriggerUnknownSiblingEnrageLinkAuthority()
    {
        for (int i = 0; i < All.Count; i++)
        {
            if (All[i] is MonsterEnemyNPC sib && sib != this && sib.IsSpawned && sib.IsAlive && sib.IsBoss &&
                sib.GetBossSkillKit() == BossSkillKit.UnknownFrostVoid &&
                PlanarDistance(transform.position, sib.transform.position) <= 55f)
            {
                if (sib.Object != null && sib.Object.HasStateAuthority)
                {
                    sib.IsEnragedNet = true;
                    sib.AttackDamage = Mathf.RoundToInt(sib.AttackDamage * 1.15f);
                    sib._nextBossSlamAt = Mathf.Min(sib._nextBossSlamAt, Time.time + 2.0f);
                    sib.RPC_BossEnrageFeedback();
                    sib.RPC_MonsterSpeciesCallout(GameLocalization.T("SIBLING ENRAGE LINK!", "บอสเชื่อมพลังคลั่ง!"), new Color(0.28f, 0.92f, 1.0f, 1f));
                }
            }
        }
    }

    private IEnumerator PurpleEaterSoulCrystalGimmickRoutine(Vector3 crystalFloor)
    {
        const float disruptRadius = 2.9f;
        RPC_BossArenaGimmickState(1, crystalFloor, disruptRadius);
        float endAt = Time.time + 9.0f;
        float nextHealAt = Time.time + 2.4f;
        float disruptAccum = 0f;

        while (Time.time < endAt && IsAlive && Object != null && Object.IsValid && Object.HasStateAuthority)
        {
            bool playerInside = false;
            for (int i = 0; i < PlayerCombat.All.Count; i++)
            {
                PlayerCombat p = PlayerCombat.All[i];
                if (p != null && p.IsSpawned && !p.IsDead && PlanarDistance(crystalFloor, p.transform.position) <= disruptRadius)
                {
                    playerInside = true;
                    break;
                }
            }

            if (playerInside)
            {
                disruptAccum += Time.deltaTime;
                if (disruptAccum >= 1.15f)
                {
                    RPC_BossArenaGimmickState(0, crystalFloor, 0f);
                    BossPoiseCurrent = Mathf.Max(1f, BossPoiseCurrent - 30f);
                    RPC_WeaponClashSparkAndHitStop(crystalFloor + Vector3.up * 1.3f, true);
                    RPC_MonsterSpeciesCallout("CRYSTAL SHATTERED!", new Color(0.85f, 0.45f, 1.0f, 1f));
                    _arenaGimmickRoutine = null;
                    yield break;
                }
            }
            else
            {
                disruptAccum = Mathf.Max(0f, disruptAccum - Time.deltaTime * 0.5f);
            }

            if (Time.time >= nextHealAt)
            {
                nextHealAt = Time.time + 2.4f;
                int heal = Mathf.Max(30, Mathf.RoundToInt(MaxHealth * 0.03f));
                CurrentHealth = Mathf.Min(MaxHealth, CurrentHealth + heal);
                RPC_BossHealPopup(heal);
            }
            yield return null;
        }

        RPC_BossArenaGimmickState(0, crystalFloor, 0f);
        _arenaGimmickRoutine = null;
    }

    private IEnumerator LordOfDeathNecroTotemGimmickRoutine(Vector3 totemFloor)
    {
        const float disruptRadius = 2.9f;
        RPC_BossArenaGimmickState(2, totemFloor, disruptRadius);
        float endAt = Time.time + 11.0f;
        float disruptAccum = 0f;

        while (Time.time < endAt && IsAlive && Object != null && Object.IsValid && Object.HasStateAuthority)
        {
            bool playerInside = false;
            for (int i = 0; i < PlayerCombat.All.Count; i++)
            {
                PlayerCombat p = PlayerCombat.All[i];
                if (p != null && p.IsSpawned && !p.IsDead && PlanarDistance(totemFloor, p.transform.position) <= disruptRadius)
                {
                    playerInside = true;
                    break;
                }
            }

            if (playerInside)
            {
                disruptAccum += Time.deltaTime;
                if (disruptAccum >= 1.25f)
                {
                    RPC_BossArenaGimmickState(0, totemFloor, 0f);
                    DespawnSummonedMinionsAuthority();
                    BossPoiseCurrent = Mathf.Max(1f, BossPoiseCurrent - 38f);
                    RPC_WeaponClashSparkAndHitStop(totemFloor + Vector3.up * 1.4f, true);
                    RPC_MonsterSpeciesCallout("TOTEM PURIFIED! UNDEAD BANISHED!", new Color(0.32f, 1.0f, 0.68f, 1f));
                    _arenaGimmickRoutine = null;
                    yield break;
                }
            }
            else
            {
                disruptAccum = Mathf.Max(0f, disruptAccum - Time.deltaTime * 0.5f);
            }
            yield return null;
        }

        RPC_BossArenaGimmickState(0, totemFloor, 0f);
        _arenaGimmickRoutine = null;
    }

    [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
    public void RPC_BossArenaGimmickState(byte kind, Vector3 floorPos, float radius)
    {
        if (_activeArenaGimmickGo != null) { Destroy(_activeArenaGimmickGo); _activeArenaGimmickGo = null; }
        if (kind == 0) return;

        Color c = kind == 1 ? new Color(0.76f, 0.24f, 1.0f, 1f) : new Color(0.24f, 0.96f, 0.56f, 1f);
        string tag = kind == 1
            ? GameLocalization.T("STAND IN CRYSTAL RING TO SHATTER!", "เหยียบวงคริสตัลม่วงเพื่อทำลาย!")
            : GameLocalization.T("PURIFY EMERALD TOTEM!", "เหยียบวงเสาเขียวทำลายสมุน!");
        _activeArenaGimmickGo = BossVfxFactory.SpawnArenaGimmickObject(floorPos, Mathf.Max(2.2f, radius), c, kind == 1 ? "SoulSiphonCrystal" : "NecroSummonTotem");
        FloatingDamagePopup.SpawnWarning(floorPos + Vector3.up * 2.5f, tag, c, isBoss: true);
    }

    [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
    public void RPC_BossPersistentHazardPool(Vector3 poolFloor, float radius, float duration, NetworkBool isLava)
    {
        if (!CombatHud.IsWithinCombatVisualRange(poolFloor, true)) return;
        Color col = isLava ? new Color(1.0f, 0.32f, 0.06f, 0.94f) : new Color(0.24f, 0.84f, 1.0f, 0.90f);
        BossVfxFactory.SpawnGroundDecal(poolFloor, radius, col, duration);
        BossVfxFactory.SpawnImpactBurst(poolFloor, radius * 0.65f, col, new Color(1.0f, 0.85f, 0.20f, 1f), 26);
    }

    private IEnumerator BossLavaPoolDamageAuthorityRoutine(Vector3 poolFloor, float radius, float duration)
    {
        float endAt = Time.time + duration;
        int tickDmg = Mathf.Max(10, Mathf.RoundToInt(AttackDamage * 0.32f));
        while (Time.time < endAt && IsAlive && Object != null && Object.IsValid && Object.HasStateAuthority)
        {
            for (int i = 0; i < PlayerCombat.All.Count; i++)
            {
                PlayerCombat p = PlayerCombat.All[i];
                if (p == null || !p.IsSpawned || p.IsDead || SafeZone.IsPlayerInAnySafeZone(p)) continue;
                if (PlanarDistance(poolFloor, p.transform.position) <= radius && IsPlayerGroundedForWave(poolFloor.y, p.transform.position.y))
                {
                    p.RPC_ReceiveNpcDamage(Object.Id, tickDmg);
                    SendPlayerStatusOrImpulseAuthority(p, BossStatusType.Burn, 2.5f, Mathf.Max(6, AttackDamage / 5), Vector3.zero, 0f, 0);
                }
            }
            yield return new WaitForSeconds(0.95f);
        }
    }

    private void OnDrawGizmosSelected()
    {
        Gizmos.color = new Color(1f, 0.35f, 0.15f, 0.7f);
        Gizmos.DrawWireSphere(transform.position, personalAggroRadius);
        Gizmos.color = new Color(1f, 0.85f, 0.15f, 0.65f);
        Gizmos.DrawWireSphere(transform.position, AttackRange);
    }
}
