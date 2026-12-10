using System.Collections;
using Fusion;
using UnityEngine;

/// <summary>
/// ตัวขับเคลื่อนอนิเมชันของผู้เล่น (Player Animation Driver) สำหรับ Photon Fusion Shared Mode
/// เชื่อมต่อพารามิเตอร์และสถานะทั้งหมดใน PlayerAnimator (ครบ 100% ทุกคลิปอนิเมชัน) ทั้งฝั่ง Host และ Client ผ่าน NetworkMecanimAnimator:
///   - การเคลื่อนที่ 8 ทิศทางและ Sprint (Locomotion / Great Sword Locomotion): MoveX, MoveY, Speed, Direction, Moving, IsMoving, IsSprinting
///   - การก้มย่องลอบสังหาร (Crouch Idle / Crouch Move): IsCrouching
///   - ท่ายืนสุ่ม (Idle Variations): Unarmed Look 1..5 และ Great Sword Look 1..5
///   - การชักดาบ/เก็บดาบ (Weapon Action Layer): Draw A Great Sword, Sheath A Great Sword พร้อมสลับโมเดลดาบในมือและกลางหลัง
///   - การกระโดดและกลางอากาศ: Jump Start (JumpX, JumpY), Fall, Land (Grounded)
///   - การโจมตีครบทุกชุด: Light Attack 1..3, Heavy Attack, Heavy Slash 1..3, Run Attack, Run Heavy Attack, Jump Attack, Jump Heavy Attack, Run Jump Heavy Attack
///   - ท่าลอบสังหารจากด้านหลัง: Stealth Assassination (Assassinate)
///   - การป้องกันและเสียหลัก: Block (IsBlocking), Block Hit (รับดาเมจขณะตั้งการ์ด), Guard Break (การ์ดแตก Stunned)
///   - การกลิ้งหลบ 4 ทิศทาง (Roll / Great Sword Roll), การถูกโจมตี (Hit Reaction), การตาย (Death), การใช้ยา/บัฟ (Buff) และท่าร่ายเวท (Spell Cast)
/// </summary>
[DisallowMultipleComponent]
public class PlayerAnimationDriver : MonoBehaviour
{
    [Header("References (การอ้างอิงคอมโพเนนต์)")]
    // ตัวควบคุม Animator ของโมเดลตัวละคร GreatSword
    [SerializeField] private Animator animator;
    // ตัวซิงก์อนิเมชันผ่านเครือข่าย Photon Fusion (ซิงก์ทั้งพารามิเตอร์และ Trigger ข้ามเครื่องอัตโนมัติ)
    [SerializeField] private NetworkMecanimAnimator networkAnimator;
    // โมเดลดาบในมือขวา (Sword_Hand)
    [SerializeField] private GameObject swordHand;
    // โมเดลดาบที่สะพายอยู่กลางหลัง (Sword_Back)
    [SerializeField] private GameObject swordBack;

    [Header("Locomotion & Combat Stance Settings (ตั้งค่าความนุ่มนวลและสถานะถือดาบ)")]
    // เวลาหน่วงการเกลี่ยค่า Blend Tree ให้การออกตัว การกลับตัว และการหยุดเดินลื่นไหลไร้รอยต่อ
    [SerializeField] private float locomotionDampTime = 0.145f;
    // ค่าสำรองกรณีทดสอบแบบ Offline ที่ไม่มี PlayerCombat (หากมี PlayerCombat จะอิงค่า Networked IsWeaponDrawn เสมอ)
    [SerializeField] private bool alwaysArmedInSandbox = false;
    // จังหวะหน่วงสลับโมเดลดาบจากกลางหลัง -> มือขวา ให้ตรงกับท่าจับด้ามดาบในคลิป Draw A Great Sword
    [SerializeField] private float drawSocketSwapDelay = 0.18f;
    // จังหวะหน่วงสลับโมเดลดาบจากมือขวา -> กลางหลัง ให้ตรงกับท่าวางดาบลงฝักในคลิป Sheath A Great Sword
    [SerializeField] private float sheatheSocketSwapDelay = 0.30f;
    // เวลารอขั้นต่ำและสูงสุดในการสุ่มเล่นท่า Idle Look Variation
    [SerializeField] private float minIdleVariationWait = 7f;
    [SerializeField] private float maxIdleVariationWait = 13f;

    // คืนค่า Animator ที่ใช้งานอยู่
    public Animator Animator => animator;
    // คืนค่า NetworkMecanimAnimator ที่ใช้งานอยู่
    public NetworkMecanimAnimator NetworkAnimator => networkAnimator;
    // ชื่อสถานะอนิเมชันที่เพิ่งสั่งเล่นล่าสุด (ใช้ตรวจสอบและดีบัก)
    public string LastPlayedActionState { get; private set; } = "Unarmed Idle";
    // สถานะว่ากำลังอยู่ในช่วง Micro Hit-Stop (ชะลอภาพอนิเมชันชั่วคราวตอนฟันโดน) หรือไม่
    public bool IsInHitStop { get; private set; }
    // ตรวจสอบตำแหน่งปัจจุบันของโมเดลดาบ (อยู่ในมือขวา หรือสะพายอยู่กลางหลัง)
    public bool IsSwordInHand => swordHand != null && swordHand.activeSelf;
    public bool IsSwordOnBack => swordBack != null && swordBack.activeSelf;

    private PlayerCapsule _capsule;
    private PlayerCombat _combat;
    private PlayerEquipmentVisuals _equipmentVisuals;
    private float _idleVariationTimer;
    private int _lastIdleVariant;
    private float _hitStopEndRealtime = -1f;
    private float _ultSlowEndRealtime = -1f;
    private float _ultSurgeEndRealtime = -1f;
    private float _ultSlowSpeed = 0.45f;
    private float _ultSurgeSpeed = 1.18f;
    private const float NormalAnimatorSpeed = 1f;
    // สถานะติดตามการสลับโมเดลดาบในมือ vs กลางหลังให้สัมพันธ์กับคลิป Draw/Sheath
    private bool _lastArmedStance;
    private bool _swordCurrentlyInHand;
    private float _swordSwapAtTime = -1f;
    private bool _pendingSwordInHand;

    // แคชค่า Hash ของพารามิเตอร์ทั้งหมดใน playerAnimator เพื่อประสิทธิภาพสูงสุด
    private static readonly int HashMoveX = Animator.StringToHash("MoveX");
    private static readonly int HashMoveY = Animator.StringToHash("MoveY");
    private static readonly int HashSpeed = Animator.StringToHash("Speed");
    private static readonly int HashDirection = Animator.StringToHash("Direction");
    private static readonly int HashMoving = Animator.StringToHash("Moving");
    private static readonly int HashIsMoving = Animator.StringToHash("IsMoving");
    private static readonly int HashIsSprinting = Animator.StringToHash("IsSprinting");
    private static readonly int HashIsCrouching = Animator.StringToHash("IsCrouching");
    private static readonly int HashGrounded = Animator.StringToHash("Grounded");
    private static readonly int HashInCombat = Animator.StringToHash("InCombat");
    private static readonly int HashSkipDraw = Animator.StringToHash("SkipDraw");
    private static readonly int HashIsBlocking = Animator.StringToHash("IsBlocking");
    private static readonly int HashBlock = Animator.StringToHash("Block");
    private static readonly int HashBlockHit = Animator.StringToHash("BlockHit");
    private static readonly int HashGuardBreak = Animator.StringToHash("GuardBreak");
    private static readonly int HashAttack = Animator.StringToHash("Attack");
    private static readonly int HashHeavyAttack = Animator.StringToHash("HeavyAttack");
    private static readonly int HashRunAttack = Animator.StringToHash("RunAttack");
    private static readonly int HashRunHeavyAttack = Animator.StringToHash("RunHeavyAttack");
    private static readonly int HashJumpAttack = Animator.StringToHash("JumpAttack");
    private static readonly int HashJumpHeavyAttack = Animator.StringToHash("JumpHeavyAttack");
    private static readonly int HashRunJumpHeavyAttack = Animator.StringToHash("RunJumpHeavyAttack");
    private static readonly int HashAssassinate = Animator.StringToHash("Assassinate");
    private static readonly int HashRoll = Animator.StringToHash("Roll");
    private static readonly int HashDodge = Animator.StringToHash("Dodge");
    private static readonly int HashRollX = Animator.StringToHash("RollX");
    private static readonly int HashRollY = Animator.StringToHash("RollY");
    private static readonly int HashJump = Animator.StringToHash("Jump");
    private static readonly int HashJumpX = Animator.StringToHash("JumpX");
    private static readonly int HashJumpY = Animator.StringToHash("JumpY");
    private static readonly int HashHit = Animator.StringToHash("Hit");
    private static readonly int HashDead = Animator.StringToHash("Dead");
    private static readonly int HashBuff = Animator.StringToHash("Buff");
    private static readonly int HashSpellCast = Animator.StringToHash("SpellCast");
    private static readonly int HashIdleVariant = Animator.StringToHash("IdleVariant");
    private static readonly int HashIdleVariation = Animator.StringToHash("IdleVariation");
    private static readonly int HashSkillCyclone = Animator.StringToHash("SkillCyclone");
    private static readonly int HashSkillBreaker = Animator.StringToHash("SkillBreaker");

    // แคชค่า Hash ของ State ใน Base Layer
    private static readonly int StateLightAttack1 = Animator.StringToHash("Base Layer.Light Attack 1");
    private static readonly int StateLightAttack2 = Animator.StringToHash("Base Layer.Light Attack 2");
    private static readonly int StateLightAttack3 = Animator.StringToHash("Base Layer.Light Attack 3");
    private static readonly int StateHeavyAttack = Animator.StringToHash("Base Layer.Heavy Attack");
    private static readonly int StateHeavySlash1 = Animator.StringToHash("Base Layer.Heavy Slash 1");
    private static readonly int StateHeavySlash2 = Animator.StringToHash("Base Layer.Heavy Slash 2");
    private static readonly int StateHeavySlash3 = Animator.StringToHash("Base Layer.Heavy Slash 3");
    private static readonly int StateRunAttack = Animator.StringToHash("Base Layer.Run Attack");
    private static readonly int StateRunHeavyAttack = Animator.StringToHash("Base Layer.Run Heavy Attack");
    private static readonly int StateJumpAttack = Animator.StringToHash("Base Layer.Jump Attack");
    private static readonly int StateJumpHeavyAttack = Animator.StringToHash("Base Layer.Jump Heavy Attack");
    private static readonly int StateRunJumpHeavyAttack = Animator.StringToHash("Base Layer.Run Jump Heavy Attack");
    private static readonly int StateStealthAssassination = Animator.StringToHash("Base Layer.Stealth Assassination");
    private static readonly int StateBlock = Animator.StringToHash("Base Layer.Block");
    private static readonly int StateBlockHit = Animator.StringToHash("Base Layer.Block Hit");
    private static readonly int StateGuardBreak = Animator.StringToHash("Base Layer.Guard Break");
    private static readonly int StateBuff = Animator.StringToHash("Base Layer.Buff");
    private static readonly int StateSpellCast = Animator.StringToHash("Base Layer.Spell Cast");
    private static readonly int StateSkillCyclone = Animator.StringToHash("Base Layer.Skill_CrimsonCyclone");
    private static readonly int StateSkillBreaker = Animator.StringToHash("Base Layer.Skill_SovereignBreaker");
    private static readonly int StateGreatSwordIdle = Animator.StringToHash("Base Layer.Great Sword Idle");
    private static readonly int StateGreatSwordLocomotion = Animator.StringToHash("Base Layer.Great Sword Locomotion");
    private static readonly int StateUnarmedIdle = Animator.StringToHash("Base Layer.Unarmed Idle");
    private static readonly int StateUnarmedLocomotion = Animator.StringToHash("Base Layer.Locomotion");
    private static readonly int StateCastIdle = Animator.StringToHash("Base Layer.Cast Idle");
    private static readonly int StateGreatSwordRoll = Animator.StringToHash("Base Layer.Great Sword Roll");
    private static readonly int StateUnarmedRoll = Animator.StringToHash("Base Layer.Roll");

    // ตัวแปรตรวจสอบว่ามีพารามิเตอร์นั้นๆ อยู่ใน Animator Controller หรือไม่
    private bool _hasSpeedParam;
    private bool _hasIsMovingParam;
    private bool _hasDirectionParam;
    private bool _hasIsSprintingParam;
    private bool _hasIsCrouchingParam;
    private bool _hasIsBlockingParam;
    private bool _hasBlockParam;
    private bool _hasBlockHitParam;
    private bool _hasGuardBreakParam;
    private bool _hasDodgeParam;
    private bool _hasAssassinateParam;
    private bool _hasBuffParam;
    private bool _hasSpellCastParam;
    private bool _hasIdleVariationParam;
    private bool _hasSkillCycloneParam;
    private bool _hasSkillBreakerParam;
    private bool _parametersChecked;

    // Multiplayer LOD: cache character renderers to toggle shadows/micro-details for distant remote players & disable tiny facial shadow casters
    private Renderer[] _shadowLodRenderers;
    private Renderer[] _remoteCloseDetailRenderers;
    private SkinnedMeshRenderer[] _allSkinnedMeshes;
    private bool _shadowLodInitialized;
    private bool _remoteShadowsEnabled = true;
    private bool _remoteDetailsEnabled = true;
    private bool _remoteSkinQualityApplied;
    private float _nextRemoteLodCheckTime;
    private bool _remoteCullingModeApplied;

    private void Awake()
    {
        _capsule = GetComponent<PlayerCapsule>();
        _combat = GetComponent<PlayerCombat>();

        ResolveReferences();
        CacheParameterAvailability();
        InitializeAnimatorDefaults();
        _idleVariationTimer = Random.Range(minIdleVariationWait, maxIdleVariationWait);
    }

    public void RebindVisualRig(Animator newAnimator, GameObject newSwordHand, GameObject newSwordBack)
    {
        if (newAnimator != null) animator = newAnimator;
        if (networkAnimator != null && newAnimator != null)
            networkAnimator.Animator = newAnimator;
        if (newSwordHand != null) swordHand = newSwordHand;
        if (newSwordBack != null) swordBack = newSwordBack;
        CacheParameterAvailability();
        SyncWeaponDrawnImmediate(_lastArmedStance);
    }

    /// <summary>
    /// ค้นหาและผูกการอ้างอิง Animator, NetworkMecanimAnimator, Sword_Hand และ Sword_Back อัตโนมัติ
    /// </summary>
    public void ResolveReferences()
    {
        if (animator == null)
        {
            if (_capsule != null && _capsule.CharacterVisual != null)
                animator = _capsule.CharacterVisual.GetComponentInChildren<Animator>();
            if (animator == null)
                animator = GetComponentInChildren<Animator>();
        }

        if (networkAnimator == null)
            networkAnimator = GetComponentInChildren<NetworkMecanimAnimator>();

        if (networkAnimator != null && networkAnimator.Animator == null && animator != null)
            networkAnimator.Animator = animator;

        if (_equipmentVisuals == null)
            _equipmentVisuals = GetComponent<PlayerEquipmentVisuals>();
        if (_equipmentVisuals != null)
        {
            _equipmentVisuals.EnsureRigAndSockets();
            if (swordHand == null && _equipmentVisuals.SwordHandSocket != null)
                swordHand = _equipmentVisuals.SwordHandSocket.gameObject;
            if (swordBack == null && _equipmentVisuals.SwordBackSocket != null)
                swordBack = _equipmentVisuals.SwordBackSocket.gameObject;
        }

        if (animator != null && (swordHand == null || swordBack == null))
        {
            foreach (Transform t in animator.GetComponentsInChildren<Transform>(true))
            {
                if (swordHand == null && t.name == "Sword_Hand") swordHand = t.gameObject;
                else if (swordBack == null && t.name == "Sword_Back") swordBack = t.gameObject;
            }
        }
    }

    /// <summary>
    /// แคชว่าพารามิเตอร์ตัวใดมีอยู่จริงใน Animator Controller เพื่อความปลอดภัยไม่ให้เกิด Warning
    /// </summary>
    private void CacheParameterAvailability()
    {
        if (animator == null || animator.runtimeAnimatorController == null) return;

        _hasSpeedParam = HasParam(HashSpeed);
        _hasIsMovingParam = HasParam(HashIsMoving);
        _hasDirectionParam = HasParam(HashDirection);
        _hasIsSprintingParam = HasParam(HashIsSprinting);
        _hasIsCrouchingParam = HasParam(HashIsCrouching);
        _hasIsBlockingParam = HasParam(HashIsBlocking);
        _hasBlockParam = HasParam(HashBlock);
        _hasBlockHitParam = HasParam(HashBlockHit);
        _hasGuardBreakParam = HasParam(HashGuardBreak);
        _hasDodgeParam = HasParam(HashDodge);
        _hasAssassinateParam = HasParam(HashAssassinate);
        _hasBuffParam = HasParam(HashBuff);
        _hasSpellCastParam = HasParam(HashSpellCast);
        _hasIdleVariationParam = HasParam(HashIdleVariation);
        _hasSkillCycloneParam = HasParam(HashSkillCyclone);
        _hasSkillBreakerParam = HasParam(HashSkillBreaker);
        _parametersChecked = true;
    }

    private bool HasParam(int nameHash)
    {
        foreach (var p in animator.parameters)
        {
            if (p.nameHash == nameHash) return true;
        }
        return false;
    }

    /// <summary>
    /// กำหนดค่าเริ่มต้นของ Animator เมื่อผู้เล่นเกิดในฉาก (เริ่มต้นเก็บดาบไว้กลางหลังจนกว่าจะกด [1])
    /// </summary>
    private void InitializeAnimatorDefaults()
    {
        if (animator == null || animator.runtimeAnimatorController == null) return;

        // หากเป็นตัวละครหน้าแรก (Title Screen): ถือดาบพาดไหล่เมื่อสวมอาวุธอยู่จริง, ถอดอาวุธ/ตัวเปล่าให้ยืนท่าผ่อนคลายมือเปล่า
        bool isMenuShowcase = _combat == null || !_combat.IsSpawned;
        bool menuHasWeapon = _equipmentVisuals == null || _equipmentVisuals.HasEquippedWeapon;
        bool initialArmed = isMenuShowcase
            ? menuHasWeapon
            : (_combat.IsWeaponDrawn && !_combat.IsInSafeZone);

        animator.applyRootMotion = false;
        animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
        animator.SetBool(HashGrounded, true);
        animator.SetBool(HashSkipDraw, true);
        animator.SetBool(HashInCombat, initialArmed);

        SyncWeaponDrawnImmediate(initialArmed);
        if (isMenuShowcase && initialArmed && animator.HasState(0, Animator.StringToHash("Great Sword Idle")))
            animator.Play("Great Sword Idle", 0, 0.25f);
    }

    /// <summary>
    /// สลับตำแหน่งโมเดลดาบและสถานะตั้งต้นทันทีโดยไม่ต้องรอคลิป Draw/Sheath (ใช้ตอน Spawn หรือ Reset)
    /// </summary>
    public void SyncWeaponDrawnImmediate(bool drawn)
    {
        _lastArmedStance = drawn;
        _swordCurrentlyInHand = drawn;
        _pendingSwordInHand = drawn;
        _swordSwapAtTime = -1f;
        UpdateSwordVisuals(drawn);
        if (animator != null && animator.runtimeAnimatorController != null)
        {
            animator.SetBool(HashSkipDraw, true);
            animator.SetBool(HashInCombat, drawn);
        }
        LastPlayedActionState = drawn ? "Great Sword Idle" : "Unarmed Idle";
    }

    /// <summary>
    /// รับสัญญาณเมื่อค่า Networked IsWeaponDrawn เปลี่ยนแปลง เพื่อเริ่มเล่นคลิปชักดาบ/เก็บดาบและตั้งเวลาสลับตำแหน่งโมเดลดาบ
    /// </summary>
    public void NotifyWeaponDrawnChanged(bool drawn)
    {
        _lastArmedStance = drawn;
        _pendingSwordInHand = drawn;
        float delay = drawn ? Mathf.Max(0f, drawSocketSwapDelay) : Mathf.Max(0f, sheatheSocketSwapDelay);
        _swordSwapAtTime = Time.time + delay;

        if (animator != null && animator.runtimeAnimatorController != null)
        {
            // เปิด SkipDraw = false เพื่อให้เลเยอร์ Weapon Action เล่นท่า Draw A Great Sword / Sheath A Great Sword อย่างสมบูรณ์
            animator.SetBool(HashSkipDraw, false);
            animator.SetBool(HashInCombat, drawn);
        }
        LastPlayedActionState = drawn ? "Draw A Great Sword" : "Sheath A Great Sword";
    }

    /// <summary>
    /// สั่งยิง Trigger ให้ทั้ง Animator ในเครื่องและซิงก์ผ่าน NetworkMecanimAnimator ข้ามเครือข่าย (ถ้าเราเป็นเจ้าของ State Authority)
    /// </summary>
    private void FireSyncedTrigger(int triggerHash)
    {
        if (animator == null) return;
        animator.ResetTrigger(triggerHash);

        bool canUseNma = networkAnimator != null && _combat != null && _combat.Object != null &&
                         _combat.Object.IsValid && _combat.Object.HasStateAuthority;
        if (canUseNma)
        {
            networkAnimator.SetTrigger(triggerHash, passThroughOnInputAuthority: true);
        }
        else
        {
            animator.SetTrigger(triggerHash);
        }
    }

    private void LateUpdate()
    {
        // คืนความเร็ว Animator กลับเป็นปกติอย่างนุ่มนวลหลัง Micro Hit-Stop และรองรับจังหวะ Ultimate Dramatic Slow-Mo (เฉพาะเครื่อง Local!)
        bool isDeadEarly = _combat != null && _combat.IsSpawned && _combat.IsDead;
        float nowRt = Time.realtimeSinceStartup;
        if (IsInHitStop && (nowRt >= _hitStopEndRealtime || isDeadEarly))
        {
            IsInHitStop = false;
        }
        if (isDeadEarly && _ultSurgeEndRealtime > 0f)
        {
            CancelUltimateDramaticSlowMo();
        }

        if (!IsInHitStop && animator != null)
        {
            float targetSpeed;
            float speedBlendRate;
            if (isDeadEarly)
            {
                targetSpeed = NormalAnimatorSpeed;
                speedBlendRate = 25f;
            }
            else if (nowRt < _ultSlowEndRealtime)
            {
                targetSpeed = _ultSlowSpeed;
                speedBlendRate = 18f;
            }
            else if (nowRt < _ultSurgeEndRealtime)
            {
                targetSpeed = _ultSurgeSpeed;
                speedBlendRate = 22f;
            }
            else
            {
                targetSpeed = (_combat != null && _combat.IsSpawned && _combat.IsAttackLocked)
                    ? NormalAnimatorSpeed * _combat.TotalAttackSpeedMultiplier
                    : NormalAnimatorSpeed;
                speedBlendRate = 14f;
            }

            if (Mathf.Abs(animator.speed - targetSpeed) > 0.004f)
                animator.speed = Mathf.Lerp(animator.speed, targetSpeed, 1f - Mathf.Exp(-speedBlendRate * Time.unscaledDeltaTime));
            else
                animator.speed = targetSpeed;
        }

        if (animator == null || animator.runtimeAnimatorController == null) return;
        if (!_parametersChecked) CacheParameterAvailability();

        bool combatSpawned = _combat != null && _combat.IsSpawned;
        bool isDead = combatSpawned && _combat.IsDead;
        bool isBlocking = combatSpawned && _combat.IsBlocking && !isDead;
        bool inSafeZone = combatSpawned && _combat.IsInSafeZone;
        bool menuHasWeapon = _equipmentVisuals == null || _equipmentVisuals.HasEquippedWeapon;
        bool armedStance = combatSpawned
            ? (_combat.IsWeaponDrawn && !inSafeZone && !isDead)
            : menuHasWeapon;

        bool wantArmedVisual = armedStance || isBlocking;

        // ตรวจจับการเปลี่ยนสถานะถือดาบ/เก็บดาบทั้งบน Local และ Remote Proxies เพื่อสลับโมเดลดาบตรงจังหวะแอนิเมชัน
        if (wantArmedVisual != _lastArmedStance)
        {
            _lastArmedStance = wantArmedVisual;
            _pendingSwordInHand = wantArmedVisual;
            if (isDead)
            {
                _swordSwapAtTime = -1f;
                _swordCurrentlyInHand = false;
                UpdateSwordVisuals(false);
            }
            else
            {
                float delay = wantArmedVisual ? Mathf.Max(0f, drawSocketSwapDelay) : Mathf.Max(0f, sheatheSocketSwapDelay);
                _swordSwapAtTime = Time.time + delay;
                LastPlayedActionState = wantArmedVisual ? "Draw A Great Sword" : "Sheath A Great Sword";
            }
        }

        // สลับโมเดลดาบระหว่างมือขวา (Sword_Hand) และกลางหลัง (Sword_Back) เมื่อถึงจังหวะมือแตะด้ามดาบ
        if (_swordSwapAtTime >= 0f && Time.time >= _swordSwapAtTime)
        {
            _swordSwapAtTime = -1f;
            _swordCurrentlyInHand = _pendingSwordInHand;
            UpdateSwordVisuals(_swordCurrentlyInHand);
        }
        else if (_swordSwapAtTime < 0f && _swordCurrentlyInHand != wantArmedVisual)
        {
            _swordCurrentlyInHand = wantArmedVisual;
            UpdateSwordVisuals(_swordCurrentlyInHand);
        }

        // หากเป็นตัวละครของผู้เล่นคนอื่น (Remote Proxy) และมี NetworkMecanimAnimator คอยซิงก์ให้อยู่แล้ว ไม่ต้องเขียนทับค่าพารามิเตอร์ซ้ำ
        bool isRemoteProxy = _combat != null && _combat.Object != null && _combat.Object.IsValid && !_combat.Object.HasStateAuthority;
        if (!_shadowLodInitialized)
        {
            InitializeCharacterShadowLod(isRemoteProxy);
        }
        if (isRemoteProxy)
        {
            if (!_remoteCullingModeApplied && animator != null)
            {
                animator.cullingMode = AnimatorCullingMode.CullUpdateTransforms;
                _remoteCullingModeApplied = true;
            }
            if (!_remoteSkinQualityApplied && _allSkinnedMeshes != null)
            {
                _remoteSkinQualityApplied = true;
                for (int i = 0; i < _allSkinnedMeshes.Length; i++)
                {
                    var smr = _allSkinnedMeshes[i];
                    if (smr == null) continue;
                    smr.quality = SkinQuality.Bone2;
                    string sn = smr.gameObject.name;
                    if (sn.IndexOf("lower_mouth", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                        sn.IndexOf("upper_mouth", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                        sn.IndexOf("lacrimal", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                        sn.IndexOf("Teeth", System.StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        smr.enabled = false;
                    }
                }
            }
            UpdateRemoteShadowLod();
        }
        if (isRemoteProxy && networkAnimator != null)
        {
            if (isDead)
            {
                SetDeathLayerWeights(true);
                animator.SetBool(HashDead, true);
                var proxyState = animator.GetCurrentAnimatorStateInfo(0);
                bool proxyInDeath = proxyState.IsName("Death") ||
                                    (animator.IsInTransition(0) && animator.GetNextAnimatorStateInfo(0).IsName("Death"));
                if (!proxyInDeath)
                {
                    int deathHash = Animator.StringToHash("Base Layer.Death");
                    if (animator.HasState(0, deathHash))
                        animator.CrossFadeInFixedTime(deathHash, 0.10f, 0, 0f);
                }
            }
            else
            {
                SetDeathLayerWeights(false);
            }
            return;
        }

        bool capsuleSpawned = _capsule != null && _capsule.Object != null && _capsule.Object.IsValid;
        Vector2 netMove = capsuleSpawned ? _capsule.NetworkMove : Vector2.zero;
        bool netSprint = capsuleSpawned && _capsule.NetworkSprinting;
        bool netGrounded = !capsuleSpawned || _capsule.IsGrounded;
        bool netCrouch = capsuleSpawned && _capsule.IsCrouching;

        animator.SetBool(HashGrounded, netGrounded);
        animator.SetBool(HashSkipDraw, !combatSpawned);
        animator.SetBool(HashInCombat, armedStance);
        animator.SetBool(HashDead, isDead);

        if (_hasIsBlockingParam)
            animator.SetBool(HashIsBlocking, isBlocking);
        if (_hasIsCrouchingParam)
            animator.SetBool(HashIsCrouching, netCrouch && !isDead);

        var currentState = animator.GetCurrentAnimatorStateInfo(0);
        SetDeathLayerWeights(isDead);
        if (isDead)
        {
            ClearAllAttackTriggers();
            SetLocomotionImmediate(0f, 0f, false, false);
            bool inOrEnteringDeath = currentState.IsName("Death") ||
                                     (animator.IsInTransition(0) && animator.GetNextAnimatorStateInfo(0).IsName("Death"));
            if (!inOrEnteringDeath)
            {
                int deathHash = Animator.StringToHash("Base Layer.Death");
                if (animator.HasState(0, deathHash))
                    animator.CrossFadeInFixedTime(deathHash, 0.08f, 0, 0f);
            }
            return;
        }

        // หากเพิ่งฟื้นคืนชีพแต่ Animator ยังค้างอยู่ในท่า Death (เช่น ElaraMageAnimator ที่ไม่มี Exit Transition จาก Death) ให้ดีดกลับท่ายืนทันที (#9)
        if (currentState.IsName("Death") && !animator.IsInTransition(0))
        {
            CrossFadeToAliveIdle(armedStance);
        }

        // ขณะอยู่ในท่าโจมตี (Tag = "Attack") หรือระบบล็อกเท้าโจมตี/สกิลทำงานอยู่ ให้หยุดค่า Moving ชั่วคราวเพื่อให้แอนิเมชันฟัน/ร่ายจบครบวงสวิง
        bool inAttackState = currentState.IsTag("Attack") ||
                             (animator.IsInTransition(0) && animator.GetNextAnimatorStateInfo(0).IsTag("Attack"));
        bool combatActionLocked = combatSpawned && (_combat.IsAttackLocked || _combat.IsSkillCasting);

        if (inAttackState || combatActionLocked)
        {
            ClearAllAttackTriggers();

            // เชื่อมจังหวะออกตัวหลังจบคอมโบแบบไร้รอยต่อ: หากผู้เล่นกดเดินบนพื้นขณะอนิเมชันเหลือแค่หางท่า ให้เบลนด์ตรงเข้าท่าวิ่ง (Locomotion) ทันที ไม่หยุดชะงักกลับ Idle!
            bool playerWantsMove = netMove.sqrMagnitude > 0.001f;
            if (!combatActionLocked && inAttackState && playerWantsMove && netGrounded && !isBlocking && !netCrouch && !animator.IsInTransition(0) && currentState.normalizedTime >= 0.42f)
            {
                int locoState = armedStance
                    ? (animator.HasState(0, StateGreatSwordLocomotion)
                        ? StateGreatSwordLocomotion
                        : (animator.HasState(0, StateCastIdle) ? StateCastIdle : StateGreatSwordIdle))
                    : (animator.HasState(0, StateUnarmedLocomotion) ? StateUnarmedLocomotion : StateUnarmedIdle);

                float exitScale = (netSprint && !isBlocking && !netCrouch) ? 2.25f : 1f;
                animator.SetBool(HashMoving, true);
                if (_hasIsMovingParam) animator.SetBool(HashIsMoving, true);
                if (_hasIsSprintingParam) animator.SetBool(HashIsSprinting, netSprint && !isBlocking && !netCrouch);
                animator.SetFloat(HashMoveX, Mathf.Clamp(netMove.x, -1f, 1f) * exitScale, 0.08f, Time.deltaTime);
                animator.SetFloat(HashMoveY, Mathf.Clamp(netMove.y, -1f, 1f) * exitScale, 0.08f, Time.deltaTime);
                if (_hasSpeedParam) animator.SetFloat(HashSpeed, Mathf.Clamp01(netMove.magnitude) * exitScale, 0.08f, Time.deltaTime);

                if (animator.HasState(0, locoState))
                    animator.CrossFadeInFixedTime(locoState, 0.16f, 0);
            }
            else
            {
                animator.SetBool(HashMoving, false);
                if (_hasIsMovingParam) animator.SetBool(HashIsMoving, false);
                animator.SetFloat(HashMoveX, 0f, locomotionDampTime, Time.deltaTime);
                animator.SetFloat(HashMoveY, 0f, locomotionDampTime, Time.deltaTime);
                if (_hasSpeedParam) animator.SetFloat(HashSpeed, 0f, locomotionDampTime, Time.deltaTime);
                return;
            }
        }

        bool moving = netMove.sqrMagnitude > 0.001f;
        // Blend Tree 2D Freeform Directional: 1.0 = เดิน/ก้าวด้านข้าง 8 ทิศทาง, 2.0..2.5 = วิ่ง/สปรินท์เร็ว
        float speedScale = (netSprint && !isBlocking && !netCrouch) ? 2.25f : 1f;
        float targetX = moving ? Mathf.Clamp(netMove.x, -1f, 1f) * speedScale : 0f;
        float targetY = moving ? Mathf.Clamp(netMove.y, -1f, 1f) * speedScale : 0f;
        float speed = moving ? Mathf.Clamp01(netMove.magnitude) * speedScale : 0f;
        float direction = moving ? Mathf.Atan2(netMove.x, netMove.y) * Mathf.Rad2Deg : 0f;

        animator.SetBool(HashMoving, moving);
        if (_hasIsMovingParam) animator.SetBool(HashIsMoving, moving);
        if (_hasIsSprintingParam) animator.SetBool(HashIsSprinting, netSprint && moving && !isBlocking && !netCrouch);

        float damp = moving ? locomotionDampTime : Mathf.Max(0.11f, locomotionDampTime * 0.86f);
        animator.SetFloat(HashMoveX, targetX, damp, Time.deltaTime);
        animator.SetFloat(HashMoveY, targetY, damp, Time.deltaTime);
        if (_hasSpeedParam) animator.SetFloat(HashSpeed, speed, damp, Time.deltaTime);
        if (_hasDirectionParam) animator.SetFloat(HashDirection, direction, damp, Time.deltaTime);

        if (!isRemoteProxy)
        {
            TickIdleVariations(moving, netGrounded, isBlocking, netCrouch, armedStance);
        }
    }

    private void InitializeCharacterShadowLod(bool isRemoteProxy)
    {
        _shadowLodInitialized = true;
        var allRenderers = GetComponentsInChildren<Renderer>(true);
        var shadowList = new System.Collections.Generic.List<Renderer>(allRenderers.Length);
        var detailList = new System.Collections.Generic.List<Renderer>(12);
        var smrList = new System.Collections.Generic.List<SkinnedMeshRenderer>(18);

        for (int i = 0; i < allRenderers.Length; i++)
        {
            Renderer r = allRenderers[i];
            if (r == null) continue;
            if (r is ParticleSystemRenderer || r is TrailRenderer || r is LineRenderer) continue;

            if (r is SkinnedMeshRenderer smr)
                smrList.Add(smr);

            string rn = r.gameObject.name;

            // ชิ้นส่วนด้านในปากและท่อน้ำตา (lower_mouth / upper_mouth / lacrimal ~4,858 tris) ไม่จำเป็นต้องเรนเดอร์บน Remote Player
            bool isInternalMouthPart =
                rn.IndexOf("lower_mouth", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                rn.IndexOf("upper_mouth", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                rn.IndexOf("lacrimal", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                rn.IndexOf("Teeth", System.StringComparison.OrdinalIgnoreCase) >= 0;

            if (isInternalMouthPart)
            {
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                if (isRemoteProxy)
                {
                    r.enabled = false;
                }
                else
                {
                    detailList.Add(r);
                }
                continue;
            }

            // ชิ้นส่วนละเอียดขนาดเล็ก (ขนตา คิ้ว ตา ม่านตา ต่างหู กำไล สร้อยคอ) ปิดการสร้างเงาทุกตัว และซ่อนบน Remote Player เมื่ออยู่ไกลเกิน 14m
            bool isMicroDetail =
                rn.IndexOf("eyelash", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                rn.IndexOf("eye_brows", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                rn.IndexOf("eyebrow", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                rn.IndexOf("eye_iris", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                rn.Equals("eye", System.StringComparison.OrdinalIgnoreCase) ||
                rn.IndexOf("earRing", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                rn.IndexOf("Brasalet", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                rn.IndexOf("collar", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                rn.IndexOf("Name", System.StringComparison.OrdinalIgnoreCase) >= 0;

            if (isMicroDetail)
            {
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                if (!rn.Equals("eye", System.StringComparison.OrdinalIgnoreCase) &&
                    rn.IndexOf("Name", System.StringComparison.OrdinalIgnoreCase) < 0)
                {
                    detailList.Add(r);
                }
                continue;
            }

            if (r.shadowCastingMode != UnityEngine.Rendering.ShadowCastingMode.Off)
            {
                shadowList.Add(r);
            }
        }

        _shadowLodRenderers = shadowList.ToArray();
        _remoteCloseDetailRenderers = detailList.ToArray();
        _allSkinnedMeshes = smrList.ToArray();
        _nextRemoteLodCheckTime = Time.unscaledTime + Random.Range(0.05f, 0.35f);
    }

    private void UpdateRemoteShadowLod()
    {
        if (Time.unscaledTime < _nextRemoteLodCheckTime) return;
        _nextRemoteLodCheckTime = Time.unscaledTime + 0.35f;

        float distSqr = MultiplayerPerformanceManager.GetDistanceSqrToFocus(transform.position);

        // 1. ซ่อนชิ้นส่วนรายละเอียดเล็กๆ (ขนตา/คิ้ว/ต่างหู/สร้อย/กำไล) เมื่อเพื่อนอยู่ไกลเกิน 14m
        if (_remoteCloseDetailRenderers != null && _remoteCloseDetailRenderers.Length > 0)
        {
            bool wantDetails = distSqr <= 14f * 14f;
            if (wantDetails != _remoteDetailsEnabled)
            {
                _remoteDetailsEnabled = wantDetails;
                for (int i = 0; i < _remoteCloseDetailRenderers.Length; i++)
                {
                    if (_remoteCloseDetailRenderers[i] != null)
                        _remoteCloseDetailRenderers[i].enabled = wantDetails;
                }
            }
        }

        // 2. ปิดเงาของ Remote Player เมื่ออยู่ไกลเกินระยะ Shadow LOD
        if (_shadowLodRenderers == null || _shadowLodRenderers.Length == 0) return;

        bool wantShadows = distSqr <= MultiplayerPerformanceManager.RemoteShadowDistanceSqr;
        if (wantShadows == _remoteShadowsEnabled) return;
        _remoteShadowsEnabled = wantShadows;

        var mode = wantShadows
            ? UnityEngine.Rendering.ShadowCastingMode.On
            : UnityEngine.Rendering.ShadowCastingMode.Off;

        for (int i = 0; i < _shadowLodRenderers.Length; i++)
        {
            if (_shadowLodRenderers[i] != null)
                _shadowLodRenderers[i].shadowCastingMode = mode;
        }
    }

    /// <summary>
    /// สุ่มเล่นท่ายืนมองรอบตัว (Idle Look Variations 1..5 ทั้งมือเปล่าและถือดาบ) เมื่อยืนนิ่ง
    /// </summary>
    private void TickIdleVariations(bool moving, bool grounded, bool blocking, bool crouching, bool armed)
    {
        if (!_hasIdleVariationParam) return;
        if (moving || !grounded || blocking || crouching)
        {
            _idleVariationTimer = Random.Range(minIdleVariationWait, maxIdleVariationWait);
            return;
        }

        _idleVariationTimer -= Time.deltaTime;
        if (_idleVariationTimer <= 0f)
        {
            _idleVariationTimer = Random.Range(minIdleVariationWait, maxIdleVariationWait);
            // จอมเวท Elara มีท่า Armed Idle 4 ท่า (Elf Look 1..4) และ Unarmed 5 ท่า (Unarmed Look 1..5) ตามที่ Organ ออกแบบไว้
            int maxVar = (armed && _combat != null && _combat.IsMageCaster) ? 4 : 5;
            int nextVar = Random.Range(1, maxVar + 1);
            if (nextVar == _lastIdleVariant) nextVar = (nextVar % maxVar) + 1;
            _lastIdleVariant = nextVar;

            animator.SetInteger(HashIdleVariant, nextVar);
            FireSyncedTrigger(HashIdleVariation);
        }
    }

    private void SetLocomotionImmediate(float x, float y, bool moving, bool sprinting)
    {
        animator.SetBool(HashMoving, moving);
        if (_hasIsMovingParam) animator.SetBool(HashIsMoving, moving);
        if (_hasIsSprintingParam) animator.SetBool(HashIsSprinting, sprinting);
        animator.SetFloat(HashMoveX, x);
        animator.SetFloat(HashMoveY, y);
        if (_hasSpeedParam) animator.SetFloat(HashSpeed, 0f);
    }

    /// <summary>
    /// สลับการแสดงผลโมเดลดาบในมือ (Sword_Hand) และดาบสะพายหลัง (Sword_Back)
    /// </summary>
    private void UpdateSwordVisuals(bool armed)
    {
        if (FishingController.IsActiveForCombat(_combat))
            armed = false;
        if (swordHand != null && swordHand.activeSelf != armed)
            swordHand.SetActive(armed);
        if (swordBack != null && swordBack.activeSelf == armed)
            swordBack.SetActive(!armed);
        _equipmentVisuals?.SetCombatStance(armed);
    }

    // ------------------------------------------------------------------ ฟังก์ชันสั่งเล่นอนิเมชันต่อสู้และแอ็กชัน (ซิงก์ทุกเครื่อง)

    /// <summary>
    /// สั่งเล่นท่าโจมตีเบาตามจังหวะคอมโบ (1..3)
    /// </summary>
    public void PlayAttack(int comboStep)
    {
        PlayAttackKind(PlayerAttackKind.LightCombo, comboStep);
    }

    /// <summary>
    /// เคลียร์ Trigger โจมตีและสกิลทั้งหมดบน Animator เพื่อป้องกัน NetworkMecanimAnimator หรือ Trigger ค้างสั่งเล่นท่าผีซ้ำหลังจบท่าโจมตี
    /// </summary>
    private void ClearAllAttackTriggers()
    {
        if (animator == null) return;
        animator.ResetTrigger(HashAttack);
        animator.ResetTrigger(HashHeavyAttack);
        animator.ResetTrigger(HashRunAttack);
        animator.ResetTrigger(HashRunHeavyAttack);
        animator.ResetTrigger(HashJumpAttack);
        animator.ResetTrigger(HashJumpHeavyAttack);
        animator.ResetTrigger(HashRunJumpHeavyAttack);
        if (_hasAssassinateParam) animator.ResetTrigger(HashAssassinate);
        if (_hasSpellCastParam) animator.ResetTrigger(HashSpellCast);
        if (_hasSkillCycloneParam) animator.ResetTrigger(HashSkillCyclone);
        if (_hasSkillBreakerParam) animator.ResetTrigger(HashSkillBreaker);
    }

    /// <summary>
    /// สั่งเล่นอนิเมชันโจมตีครบทุกรูปแบบใน PlayerAnimator (Light 1..3, Heavy 1..3, Run, Jump, Stealth Assassination, Spell Cast)
    /// ใช้ CrossFadeInFixedTime โดยตรง (ซิงก์ทุกเครื่องผ่าน RPC_BroadcastAttack / RPC_BroadcastAttackKind อยู่แล้ว)
    /// โดยไม่ยิง NetworkMecanimAnimator.SetTrigger ซ้ำ เพื่อแก้บั๊กท่าโจมตีผีเด้งซ้ำหลังจบอนิเมชัน 0.5–1.0 วินาที
    /// </summary>
    public void PlayAttackKind(PlayerAttackKind kind, int comboStep = 1)
    {
        if (animator == null || animator.runtimeAnimatorController == null) return;
        if (!_parametersChecked) CacheParameterAvailability();

        animator.SetBool(HashSkipDraw, true);
        animator.SetBool(HashInCombat, true);
        _swordSwapAtTime = -1f;
        _swordCurrentlyInHand = true;
        _lastArmedStance = true;
        UpdateSwordVisuals(true);

        animator.ResetTrigger(HashRoll);
        if (_hasDodgeParam) animator.ResetTrigger(HashDodge);
        ClearAllAttackTriggers();

        int targetLayer = 0;
        int targetState;
        switch (kind)
        {
            case PlayerAttackKind.StealthAssassination:
                if (animator.HasState(0, StateStealthAssassination))
                {
                    targetState = StateStealthAssassination;
                    LastPlayedActionState = "Stealth Assassination";
                }
                else if (animator.HasState(0, StateHeavySlash3))
                {
                    targetState = StateHeavySlash3;
                    LastPlayedActionState = "Heavy Slash 3";
                }
                else if (animator.HasState(0, StateHeavyAttack))
                {
                    targetState = StateHeavyAttack;
                    LastPlayedActionState = "Heavy Attack";
                }
                else if (animator.HasState(0, StateLightAttack3))
                {
                    targetState = StateLightAttack3;
                    LastPlayedActionState = "Light Attack 3";
                }
                else if (animator.HasState(0, StateSpellCast))
                {
                    targetState = StateSpellCast;
                    LastPlayedActionState = "Spell Cast";
                }
                else
                {
                    targetState = StateLightAttack1;
                    LastPlayedActionState = "Light Attack 1";
                }
                break;

            case PlayerAttackKind.HeavyCombo:
                targetState = comboStep switch
                {
                    2 => StateHeavySlash2,
                    3 => StateHeavySlash3,
                    _ => StateHeavySlash1
                };
                if (!animator.HasState(0, targetState) && animator.HasState(0, StateHeavyAttack))
                {
                    targetState = StateHeavyAttack;
                    LastPlayedActionState = "Heavy Attack";
                }
                else
                {
                    LastPlayedActionState = $"Heavy Slash {Mathf.Clamp(comboStep, 1, 3)}";
                }
                break;

            case PlayerAttackKind.RunAttack:
                targetState = StateRunAttack;
                LastPlayedActionState = "Run Attack";
                break;

            case PlayerAttackKind.RunHeavyAttack:
                targetState = StateRunHeavyAttack;
                LastPlayedActionState = "Run Heavy Attack";
                break;

            case PlayerAttackKind.JumpAttack:
                targetState = StateJumpAttack;
                LastPlayedActionState = "Jump Attack";
                break;

            case PlayerAttackKind.JumpHeavyAttack:
                targetState = StateJumpHeavyAttack;
                LastPlayedActionState = "Jump Heavy Attack";
                break;

            case PlayerAttackKind.RunJumpHeavyAttack:
                targetState = StateRunJumpHeavyAttack;
                LastPlayedActionState = "Run Jump Heavy Attack";
                break;

            case PlayerAttackKind.SpellCast:
                targetState = animator.HasState(0, StateSpellCast) ? StateSpellCast : StateLightAttack1;
                LastPlayedActionState = "Spell Cast";
                break;

            default:
                targetState = comboStep switch
                {
                    2 => StateLightAttack2,
                    3 => StateLightAttack3,
                    _ => StateLightAttack1
                };
                LastPlayedActionState = $"Light Attack {Mathf.Clamp(comboStep, 1, 3)}";
                break;
        }

        // รองรับ State บน Upperbody Layer พร้อม CrossFade ที่ลื่นไหลตามน้ำหนักท่า (Light 0.11s / Heavy-Run-Jump 0.14s)
        float attackBlend = (kind == PlayerAttackKind.LightCombo || kind == PlayerAttackKind.SpellCast) ? 0.11f : 0.14f;
        if (animator.HasState(0, targetState))
        {
            animator.CrossFadeInFixedTime(targetState, attackBlend, targetLayer, 0f);
        }
        else if (animator.layerCount > 2)
        {
            int upperState = Animator.StringToHash("Upperbody." + LastPlayedActionState);
            if (animator.HasState(2, upperState))
                animator.CrossFadeInFixedTime(upperState, attackBlend, 2, 0f);
        }
        ClearAllAttackTriggers();
    }

    /// <summary>
    /// สั่งเล่นอนิเมชันสกิลประจำตัวละคร ([Q] / [X]) โดยใช้ CrossFadeInFixedTime ตรงทุกเครื่องผ่าน RPC_BroadcastSkillCast
    /// ไม่ยิง Trigger ซ้ำผ่าน NetworkMecanimAnimator เพื่อกันท่าสกิลหรือท่าโจมตีเด้งซ้ำหลังจบอนิเมชัน
    /// </summary>
    public void PlaySkillAnimation(SkillSlotIndex slot)
    {
        if (animator == null || animator.runtimeAnimatorController == null) return;
        if (!_parametersChecked) CacheParameterAvailability();

        animator.SetBool(HashSkipDraw, true);
        animator.SetBool(HashInCombat, true);
        _swordSwapAtTime = -1f;
        _swordCurrentlyInHand = true;
        _lastArmedStance = true;
        UpdateSwordVisuals(true);

        animator.ResetTrigger(HashRoll);
        if (_hasDodgeParam) animator.ResetTrigger(HashDodge);
        ClearAllAttackTriggers();

        if (slot == SkillSlotIndex.Skill1)
        {
            if (animator.HasState(0, StateSkillCyclone))
            {
                LastPlayedActionState = "Skill_CrimsonCyclone";
                animator.CrossFadeInFixedTime(StateSkillCyclone, 0.14f, 0, 0f);
            }
            else if (animator.HasState(0, StateHeavySlash3))
            {
                LastPlayedActionState = "Heavy Slash 3";
                animator.CrossFadeInFixedTime(StateHeavySlash3, 0.14f, 0, 0f);
            }
            else if (animator.HasState(0, StateHeavyAttack))
            {
                LastPlayedActionState = "Heavy Attack";
                animator.CrossFadeInFixedTime(StateHeavyAttack, 0.14f, 0, 0f);
            }
        }
        else if (slot == SkillSlotIndex.Skill3)
        {
            if (animator.HasState(0, StateHeavyAttack))
            {
                LastPlayedActionState = "Heavy Attack";
                animator.CrossFadeInFixedTime(StateHeavyAttack, 0.12f, 0, 0f);
            }
            else if (animator.HasState(0, StateSkillCyclone))
            {
                LastPlayedActionState = "Skill_CrimsonCyclone";
                animator.CrossFadeInFixedTime(StateSkillCyclone, 0.12f, 0, 0f);
            }
        }
        else
        {
            if (animator.HasState(0, StateSkillBreaker))
            {
                LastPlayedActionState = "Skill_SovereignBreaker";
                animator.CrossFadeInFixedTime(StateSkillBreaker, 0.14f, 0, 0f);
            }
            else if (animator.HasState(0, StateRunJumpHeavyAttack))
            {
                LastPlayedActionState = "Run Jump Heavy Attack";
                animator.CrossFadeInFixedTime(StateRunJumpHeavyAttack, 0.14f, 0, 0f);
            }
            else if (animator.HasState(0, StateHeavyAttack))
            {
                LastPlayedActionState = "Heavy Attack";
                animator.CrossFadeInFixedTime(StateHeavyAttack, 0.14f, 0, 0f);
            }
        }
        ClearAllAttackTriggers();
    }

    /// <summary>
    /// สั่งเล่นท่ากระโดด (Jump Start BlendTree) พร้อมทิศทาง JumpX, JumpY
    /// </summary>
    public void PlayJump(float jumpX, float jumpY)
    {
        if (animator == null || animator.runtimeAnimatorController == null) return;
        animator.SetFloat(HashJumpX, Mathf.Clamp(jumpX, -1f, 1f));
        animator.SetFloat(HashJumpY, Mathf.Clamp(jumpY, -1f, 1f));
        FireSyncedTrigger(HashJump);
        LastPlayedActionState = "Jump Start";
    }

    /// <summary>
    /// สั่งเล่นท่ากลิ้งหลบ 4 ทิศทาง (Great Sword Roll)
    /// </summary>
    public void PlayDodge(float rollX, float rollY)
    {
        if (animator == null || animator.runtimeAnimatorController == null) return;

        animator.ResetTrigger(HashAttack);
        animator.ResetTrigger(HashHeavyAttack);
        animator.ResetTrigger(HashRunAttack);

        animator.SetFloat(HashRollX, Mathf.Clamp(rollX, -1f, 1f));
        animator.SetFloat(HashRollY, Mathf.Clamp(rollY, -1f, 1f));

        // เชื่อมท่ากลิ้งหลบแบบ CrossFade 0.09s เข้าได้ทันทีจากทุกท่า (เดิน/ฟัน/ตั้งการ์ด) และรีเซ็ต Trigger ทิ้งเพื่อไม่ให้เบิ้ลกลิ้งซ้ำรอบ 2!
        // (PlayerCombat.RPC_BroadcastDodge ซิงก์ไปทุกเครื่องในห้อง Co-op อยู่แล้ว จึงไม่ต้องยิง FireSyncedTrigger ซ้ำ)
        bool armedNow = _lastArmedStance;
        int rollState = (armedNow && animator.HasState(0, StateGreatSwordRoll))
            ? StateGreatSwordRoll
            : (animator.HasState(0, StateUnarmedRoll) ? StateUnarmedRoll : StateGreatSwordRoll);
        if (animator.HasState(0, rollState))
        {
            animator.ResetTrigger(HashRoll);
            if (_hasDodgeParam) animator.ResetTrigger(HashDodge);
            animator.CrossFadeInFixedTime(rollState, 0.09f, 0, 0f);
        }
        else
        {
            FireSyncedTrigger(HashRoll);
        }
        LastPlayedActionState = armedNow ? "Great Sword Roll" : "Roll";
    }

    /// <summary>
    /// อัปเดตท่าตั้งการ์ดป้องกัน (Block Stance) พร้อมเบลนด์ขาเข้า-ขาออกนุ่มนวลไร้รอยต่อ
    /// </summary>
    public void SetBlocking(bool blocking)
    {
        if (animator == null || animator.runtimeAnimatorController == null) return;

        if (blocking)
        {
            animator.ResetTrigger(HashAttack);
            animator.SetBool(HashSkipDraw, true);
            animator.SetBool(HashInCombat, true);
            _swordSwapAtTime = -1f;
            _swordCurrentlyInHand = true;
            _lastArmedStance = true;
            UpdateSwordVisuals(true);
            if (_hasBlockParam) FireSyncedTrigger(HashBlock);
            if (!animator.GetCurrentAnimatorStateInfo(0).IsName("Block"))
                animator.CrossFadeInFixedTime(StateBlock, 0.11f, 0);
            LastPlayedActionState = "Block";
        }
        else if (animator.GetCurrentAnimatorStateInfo(0).IsName("Block") && !animator.IsInTransition(0))
        {
            bool busyOrInterrupted = _combat != null && _combat.IsSpawned &&
                (_combat.IsDead || _combat.IsGuardBroken || _combat.IsDodging || _combat.IsSkillCasting || _combat.IsAttackLocked);
            if (!busyOrInterrupted)
            {
                bool armedExit = _combat == null || !_combat.IsSpawned || (_combat.IsWeaponDrawn && !_combat.IsInSafeZone);
                bool movingNow = _capsule != null && _capsule.Object != null && _capsule.Object.IsValid && _capsule.NetworkMove.sqrMagnitude > 0.001f;
                int outState = armedExit
                    ? (movingNow && animator.HasState(0, StateGreatSwordLocomotion) ? StateGreatSwordLocomotion : StateGreatSwordIdle)
                    : (movingNow && animator.HasState(0, StateUnarmedLocomotion) ? StateUnarmedLocomotion : StateUnarmedIdle);
                if (animator.HasState(0, outState))
                    animator.CrossFadeInFixedTime(outState, 0.15f, 0);
            }
        }

        if (_hasIsBlockingParam)
            animator.SetBool(HashIsBlocking, blocking);
    }

    /// <summary>
    /// เล่นอนิเมชันรับแรงปะทะขณะตั้งการ์ด (Block Hit / Parry Impact)
    /// </summary>
    public void PlayBlockImpact()
    {
        if (animator == null || animator.runtimeAnimatorController == null) return;
        if (_hasBlockHitParam) FireSyncedTrigger(HashBlockHit);
        animator.CrossFadeInFixedTime(StateBlockHit, 0.06f, 0, 0f);
        LastPlayedActionState = "Block Hit";
    }

    /// <summary>
    /// เล่นอนิเมชันปัดป้องสมบูรณ์ (Perfect Parry Impact) โดยรีเซ็ต Trigger โจมตีค้างและสั่งเล่นท่า Block Hit อย่างคมชัด
    /// </summary>
    public void PlayParryImpact()
    {
        if (animator == null || animator.runtimeAnimatorController == null) return;
        animator.ResetTrigger(HashAttack);
        animator.ResetTrigger(HashHeavyAttack);
        animator.ResetTrigger(HashRunAttack);
        if (_hasBlockHitParam) FireSyncedTrigger(HashBlockHit);
        animator.CrossFadeInFixedTime(StateBlockHit, 0.04f, 0, 0f);
        LastPlayedActionState = "Perfect Parry";
    }

    /// <summary>
    /// สั่งทำ Micro Hit-Stop เฉพาะภาพอนิเมชันในเครื่อง (ไม่แตะ Time.timeScale เพื่อไม่ให้ Photon Fusion Tick เสียจังหวะ)
    /// ใช้เวลาจริงแบบ Deadline เพื่อไม่ให้เกิด Race Condition เมื่อฟันโดนศัตรูหลายตัวในวงสวิงเดียวกัน
    /// </summary>
    public void TriggerHitStop(float durationSeconds, float slowSpeed = 0.06f)
    {
        if (animator == null || !gameObject.activeInHierarchy || durationSeconds <= 0f) return;

        float clampedDuration = Mathf.Clamp(durationSeconds, 0.015f, 0.14f);
        float clampedSlow = Mathf.Clamp(slowSpeed, 0.02f, 0.4f);

        _hitStopEndRealtime = Mathf.Max(_hitStopEndRealtime, Time.realtimeSinceStartup + clampedDuration);
        animator.speed = clampedSlow;
        IsInHitStop = true;
    }

    /// <summary>
    /// ชะลอเฉพาะภาพอนิเมชันฮีโร่ในเครื่องช่วงคัตซีนอันติ Empowered (0.45x ตอนช็อตซูมหน้า -> เร่ง 1.18x ตอนฟาดลง)
    /// ไม่แตะ Time.timeScale เพื่อความปลอดภัย 100% ของ Photon Fusion Co-op 8 คน!
    /// </summary>
    public void TriggerUltimateDramaticSlowMo(float slowSpeed = 0.45f, float slowDuration = 0.28f, float surgeSpeed = 1.18f, float surgeDuration = 0.24f)
    {
        if (animator == null || !gameObject.activeInHierarchy) return;
        float nowRt = Time.realtimeSinceStartup;
        _ultSlowSpeed = Mathf.Clamp(slowSpeed, 0.25f, 0.85f);
        _ultSurgeSpeed = Mathf.Clamp(surgeSpeed, 1.0f, 1.45f);
        _ultSlowEndRealtime = nowRt + Mathf.Clamp(slowDuration, 0.05f, 0.45f);
        _ultSurgeEndRealtime = _ultSlowEndRealtime + Mathf.Clamp(surgeDuration, 0.05f, 0.45f);
    }

    public void CancelUltimateDramaticSlowMo()
    {
        _ultSlowEndRealtime = -1f;
        _ultSurgeEndRealtime = -1f;
    }

    private void OnDisable()
    {
        // คืนความเร็ว Animator กลับเป็นปกติเสมอหากคอมโพเนนต์ถูกปิดหรือ Despawn ระหว่างติด Hit-Stop / Ultimate SlowMo
        if ((IsInHitStop || _ultSurgeEndRealtime > 0f) && animator != null)
            animator.speed = NormalAnimatorSpeed;
        IsInHitStop = false;
        _hitStopEndRealtime = -1f;
        _ultSlowEndRealtime = -1f;
        _ultSurgeEndRealtime = -1f;
    }

    /// <summary>
    /// เล่นอนิเมชันการ์ดแตกเมื่อ Stamina หมดขณะบล็อก (Guard Break / Stunned)
    /// </summary>
    public void PlayGuardBreak()
    {
        if (animator == null || animator.runtimeAnimatorController == null) return;
        if (_hasGuardBreakParam) FireSyncedTrigger(HashGuardBreak);
        animator.CrossFadeInFixedTime(StateGuardBreak, 0.08f, 0, 0f);
        LastPlayedActionState = "Guard Break";
    }

    /// <summary>
    /// เล่นอนิเมชันถูกโจมตี (Hit Reaction)
    /// </summary>
    public void PlayHitReaction()
    {
        if (animator == null || animator.runtimeAnimatorController == null) return;
        FireSyncedTrigger(HashHit);
        LastPlayedActionState = "Hit Reaction";
    }

    /// <summary>
    /// เล่นอนิเมชันใช้ไอเทมฟื้นฟูหรือเคลือบน้ำมันดาบ (Buff)
    /// </summary>
    public void PlayBuff()
    {
        if (animator == null || animator.runtimeAnimatorController == null) return;
        if (_hasBuffParam) FireSyncedTrigger(HashBuff);
        animator.CrossFadeInFixedTime(StateBuff, 0.1f, 0, 0f);
        LastPlayedActionState = "Buff";
    }

    /// <summary>
    /// ตั้งค่าสถานะตาย / ฟื้นคืนชีพ (Death / Respawn — บังคับ CrossFade ทั้ง Aurelia ที่ไม่มี AnyState->Death และ Elara ที่ไม่มี Exit จาก Death #9)
    /// </summary>
    public void SetDead(bool dead)
    {
        if (animator == null || animator.runtimeAnimatorController == null) return;
        SetDeathLayerWeights(dead);
        animator.SetBool(HashDead, dead);
        if (dead)
        {
            CancelUltimateDramaticSlowMo();
            ClearAllAttackTriggers();
            animator.SetBool(HashInCombat, false);
            if (_hasIsBlockingParam) animator.SetBool(HashIsBlocking, false);
            if (_hasIsCrouchingParam) animator.SetBool(HashIsCrouching, false);
            LastPlayedActionState = "Death";
            int deathHash = Animator.StringToHash("Base Layer.Death");
            if (animator.HasState(0, deathHash))
                animator.CrossFadeInFixedTime(deathHash, 0.08f, 0, 0f);
        }
        else
        {
            bool armed = _combat != null && _combat.IsSpawned && (_combat.IsWeaponDrawn || _combat.IsMageCaster);
            CrossFadeToAliveIdle(armed);
        }
    }

    private void SetDeathLayerWeights(bool dead)
    {
        if (animator == null) return;
        float targetWeight = dead ? 0f : 1f;
        for (int i = 1; i < animator.layerCount; i++)
        {
            if (Mathf.Abs(animator.GetLayerWeight(i) - targetWeight) > 0.01f)
                animator.SetLayerWeight(i, targetWeight);
        }
    }

    private void CrossFadeToAliveIdle(bool armedStance)
    {
        if (animator == null || animator.runtimeAnimatorController == null) return;
        int[] candidates = armedStance
            ? new[]
            {
                Animator.StringToHash("Base Layer.Cast Idle"),
                Animator.StringToHash("Base Layer.Great Sword Idle"),
                Animator.StringToHash("Base Layer.Unarmed Idle"),
                Animator.StringToHash("Base Layer.Idle")
            }
            : new[]
            {
                Animator.StringToHash("Base Layer.Unarmed Idle"),
                Animator.StringToHash("Base Layer.Cast Idle"),
                Animator.StringToHash("Base Layer.Great Sword Idle"),
                Animator.StringToHash("Base Layer.Idle")
            };

        for (int i = 0; i < candidates.Length; i++)
        {
            if (animator.HasState(0, candidates[i]))
            {
                animator.CrossFadeInFixedTime(candidates[i], 0.12f, 0, 0f);
                LastPlayedActionState = "Idle";
                return;
            }
        }
    }
}
