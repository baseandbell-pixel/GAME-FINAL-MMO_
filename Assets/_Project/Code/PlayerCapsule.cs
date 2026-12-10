using Fusion;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// ระบบควบคุมการเคลื่อนที่ของตัวละครผู้เล่นหลัก (GreatSword Character Controller) สำหรับ Photon Fusion Shared Mode:
///   - รองรับการทำงานกับ CharacterController โดยตรงบน GreatSwordGirl.prefab (และรองรับโหมด Rigidbody สำรอง)
///   - ปรับจูนความเร็วเดิน ย่อง วิ่ง และการออกตัว/เบรกให้มีน้ำหนักสมจริงสไตล์เกมกำลังภายใน (Where Winds Meet) ไม่ลื่นไถล
///   - รองรับการเดิน 8 ทิศทาง (8-Directional Locomotion), การก้มย่องลอบสังหาร (Crouch ปุ่ม C), การกระโดด (ปุ่ม Spacebar) และการกลิ้งหลบ (Left Ctrl)
///   - ซิงก์ AvatarIndex จากหน้า Lobby และระบบเซฟ เพื่อแสดงรูปโปรไฟล์มุมขวาบนและสีชื่อผู้เล่นตรงกันทุกเครื่อง
/// </summary>
[RequireComponent(typeof(Rigidbody))]
[DefaultExecutionOrder(-50)]
public class PlayerCapsule : NetworkBehaviour
{
    // เรนเดอเรอร์สำรอง (ปิดอัตโนมัติเมื่อใช้โมเดล GreatSword)
    public Renderer bodyRenderer;
    // ป้ายชื่อและเลเวลที่ลอยเหนือศีรษะตัวละคร
    public TMP_Text nameLabel;

    [Header("Character visual (โมเดลตัวละครหลัก GreatSword)")]
    [Tooltip("Rigged character transform (root itself for GreatSwordGirl.prefab, or child visual).")]
    [SerializeField] private Transform characterVisual;

    [Header("Optional animation & network sync")]
    [SerializeField] private Animator animator;
    [SerializeField] private NetworkMecanimAnimator networkAnimator;
    [SerializeField] private string moveXParameter = "MoveX";
    [SerializeField] private string moveYParameter = "MoveY";
    [SerializeField] private string sprintParameter = "IsSprinting";

    [Header("Overhead nameplate (ป้ายชื่อเหนือศีรษะ)")]
    [SerializeField] private float overheadNameFontSize = 2.6f;
    [SerializeField] private float overheadNameScale = 0.70f;
    [SerializeField] private Vector3 overheadNameOffset = new Vector3(0f, 2.05f, 0f);
    [Tooltip("ซ่อนป้ายชื่อบนหัวตัวเอง (สไตล์ Where Winds Meet เพื่อไม่ให้ชื่อบังเป้ากลางจอ; ชื่อเพื่อนคนอื่นยังแสดงปกติ)")]
    [SerializeField] private bool showLocalPlayerNameplate = false;
    [Tooltip("ระยะสูงสุดที่จะแสดงป้ายชื่อเพื่อนบนหัวตัวละคร (เมตร) ป้องกันตัวอักษรลอยข้ามภูเขา")]
    [SerializeField] private float remoteNameplateMaxDistance = 75f;

    [Header("Where Winds Meet Grounded Martial-Arts Movement (ความเร็วและน้ำหนักการเคลื่อนที่)")]
    // ความเร็วเดินย่องลอบเร้น / เดินช้า (m/s)
    public float walkSpeed = 2.2f;
    // ความเร็วเคลื่อนที่มาตรฐานขณะสำรวจและต่อสู้ (m/s) - สมดุลกับจังหวะก้าวเท้า
    public float moveSpeed = 3.8f;
    // ตัวคูณความเร็วขณะกดวิ่ง Sprint (Shift) -> ~5.89 m/s สมจริงมีน้ำหนัก
    public float runSpeed = 1.55f;
    // อัตราเร่งตอนออกตัว (ให้ความรู้สึกถ่ายน้ำหนักก่อนพุ่งตัว)
    public float acceleration = 18f;
    // อัตราหน่วงตอนหยุดเดิน (หยุดเท้ามั่นคง ไม่ลื่นไถล)
    public float deceleration = 22f;
    // ความเร็วในการหมุนตัวละคร
    public float rotationSpeed = 11f;

    [Header("Jump & Crouch Settings (การกระโดดปุ่ม Spacebar และก้มย่องปุ่ม C)")]
    // ผูกปุ่มกระโดดเป็น Spacebar แทนปุ่ม F (ปุ่ม F ย้ายไปใช้สำหรับตั้งการ์ด Block/Parry เท่านั้น)
    public Key jumpKey = Key.Space;
    public Key crouchKey = Key.C;
    public float jumpVelocity = 5.8f;
    public float gravity = -20f;

    public bool detachNameLabel = true;
    public bool rotateTowardsMovement = true;
    [Tooltip("When true and an action camera (MovementReference) is active, the character faces the camera yaw while moving.")]
    public bool strafeInActionCamera = true;
    // โหมดควบคุมสไตล์ Souls-like / Action RPG:
    // - ขณะเดินอิสระ (ไม่ล็อกเป้าและไม่ตั้งการ์ด) ตัวละครจะหันหน้าไปตามทิศทางการเดินจริง (กด S จะหันหลังวิ่งกลับมา ไม่เดินถอยหลังแข็งๆ)
    // - ขณะล็อกเป้า (Target Lock) หรือตั้งการ์ด (กด F) จะล็อกหน้าหันเข้าหาศัตรู/กล้องและเดิน Strafe โดยลดความเร็วตอนถอยหลังให้สมจริง
    [Header("Souls-Like Free-Look Rotation & Strafe (หันตามทิศเดินอิสระ + ลดความเร็วถอยหลังตอนล็อกเป้า)")]
    public bool freeLookRotateToMove = true;
    [Range(0.45f, 1.0f)] public float backwardSpeedMultiplier = 0.68f;

    // ---- ข้อมูลซิงก์ผ่าน Photon Fusion Shared Mode ----
    [Networked] public int AvatarIndex { get; set; }
    [Networked] public NetworkString<_16> Nick { get; set; }
    [Networked] public Vector2 NetworkMove { get; set; }
    [Networked] public NetworkBool NetworkSprinting { get; set; }
    [Networked] public NetworkBool NetworkGrounded { get; set; } = true;
    [Networked] public NetworkBool NetworkCrouching { get; set; }

    // ตัวละครของผู้เล่นเครื่องนี้ (Local Player)
    public static PlayerCapsule Local { get; private set; }

    // ล็อกการเคลื่อนที่ชั่วคราว (เช่น ขณะตาย หรือขณะกำลังร่ายสกิล / ออกท่าโจมตีจนกว่าอนิเมชันจะจบ)
    public bool MovementLocked { get; set; }
    public bool IsMovementFrozen => MovementLocked || (_combat != null && (_combat.IsAttackLocked || _combat.IsDead));

    // แกนอ้างอิงทิศทางจากกล้อง (PlayerFollowCamera)
    public Transform MovementReference { get; set; }

    // เป้าหมายที่กำลังล็อกเป้าอยู่ (TargetLockSystem)
    public Transform FacingTarget { get; set; }

    // ตัวคูณความเร็วเคลื่อนที่ (เช่น ลดความเร็วขณะตั้งการ์ดบล็อก)
    public float SpeedMultiplier { get; set; } = 1f;
    // ตัวคูณความเร็วจากดีบัฟธาตุ (เช่น ถูกแช่แข็ง/หน่วงความเร็วจากบอส)
    public float StatusSpeedMultiplier { get; set; } = 1f;

    // ---- GM System Hooks (ควบคุมจาก GMSystemManager เท่านั้น) ----
    public float GmSpeedMultiplier { get; set; } = 1f;
    public bool GmFlyEnabled { get; set; }
    public float GmFlySpeed { get; set; } = 18f;
    public bool GmNoClip { get; set; }

    // ทรานส์ฟอร์มของโมเดลตัวละคร
    public Transform CharacterVisual => characterVisual;

    public void RebindVisualRig(Transform newVisual, Animator newAnimator)
    {
        if (newVisual != null) characterVisual = newVisual;
        if (newAnimator != null) animator = newAnimator;
        if (networkAnimator != null && newAnimator != null)
            networkAnimator.Animator = newAnimator;
    }

    // สถานะพุ่งกลิ้งหลบ, แตะพื้น, ก้มย่อง, วิ่งเร็ว
    public bool IsDashing => Time.time < _dashUntil;
    public bool IsGrounded => Object != null && Object.IsValid ? (bool)NetworkGrounded : _localGrounded;
    public bool IsCrouching => Object != null && Object.IsValid ? (bool)NetworkCrouching : _crouchToggle;
    public bool IsSprinting => Object != null && Object.IsValid ? (bool)NetworkSprinting : false;

    // ---- คุณสมบัติเชื่อมต่อระบบ Stamina, Level & Stat Allocation ----
    public float CurrentStamina => (_combat != null && _combat.IsSpawned) ? _combat.NetworkStamina : 100f;
    public float MaxStamina => _combat != null ? _combat.MaxStamina : 100f;
    public int Level => _combat != null && _combat.IsSpawned ? _combat.NetworkLevel : 1;
    public int Experience => _combat != null && _combat.IsSpawned ? _combat.NetworkExperience : 0;
    public int ExpToNextLevel => _combat != null ? _combat.ExpToNextLevel : 100;
    public int UnspentStatPoints => _combat != null && _combat.IsSpawned ? _combat.NetworkUnspentStatPoints : 0;
    public int StatSTR => _combat != null && _combat.IsSpawned ? _combat.StatPointsSTR : 0;
    public int StatVIT => _combat != null && _combat.IsSpawned ? _combat.StatPointsVIT : 0;
    public int StatEND => _combat != null && _combat.IsSpawned ? _combat.StatPointsEND : 0;
    public int StatAGI => _combat != null && _combat.IsSpawned ? _combat.StatPointsAGI : 0;
    // ความเร็วพื้นฐานแยกตามอัตลักษณ์คลาส: Aurelia ดาบใหญ่เกราะหนัก (0.90x หนักแน่นมั่นคง) / Elara จอมเวทผ้าคลุมเบา (1.04x คล่องตัวจัดตำแหน่ง)
    public float ClassMoveWeightMultiplier => (_combat != null && _combat.IsMageCaster) ? 1.04f : 0.90f;
    public float TotalMoveSpeed => (moveSpeed * ClassMoveWeightMultiplier) + (_combat != null ? _combat.TotalMoveSpeedBonus : 0f);

    public void AddExperience(int amount) => _combat?.AddExperience(amount);
    public bool AllocateStatPoint(PlayerStatType stat) => _combat != null && _combat.AllocateStatPoint(stat);

    private Rigidbody rb;
    private CharacterController _cc;
    private CapsuleCollider collider;
    private PlayerInput _playerInput;
    private PlayerCombat _combat;
    private PlayerAnimationDriver _animationDriver;
    private NetworkTransform _networkTransform;

    private Vector3 _dashVelocity;
    private Vector3 _dashDir;
    private float _dashStartTime;
    private float _dashDuration = 0.54f;
    private float _dashUntil;
    private Vector3 _ccHorizontalVel;
    private float _ccVerticalVel;
    private bool _localGrounded = true;
    private float _lastJumpTime = -10f;
    private bool _crouchToggle;

    private Vector2 moveInput;
    private bool sprintHeld;
    private float _flyVerticalInput;
    private bool _wasGmFlyEnabled;
    private bool _jumpQueued;
    private float _overrideMoveUntil;
    // คิววาร์ปสำหรับซิงก์ผ่าน FixedUpdateNetwork ของ Photon Fusion 2 (ป้องกันการเด้งกลับเมื่อเรียกจาก Coroutine/Respawn)
    private bool _hasPendingTeleport;
    private Vector3 _pendingTeleportPos;
    private float _lastTeleportAppliedTime = -10f;
    private float _teleportLockUntil = -10f;
    private float _postTeleportGuardUntil = -10f;
    private Vector3 _teleportAnchorSafePos;
    private int _teleportGuardRetries;
    private int _skipUpdateMoveUntilFrame = -1;
    private Vector2 _pendingNetworkMove;
    private bool _pendingNetworkSprint;

    public bool IsTeleportInFlight => _hasPendingTeleport || Time.unscaledTime < _teleportLockUntil;
    public float LastTeleportAppliedTime => _lastTeleportAppliedTime;

    private bool isOwner;
    private MaterialPropertyBlock _mpb;
    private Transform _labelTransform;
    private Vector3 _labelOffset = new Vector3(0f, 2.05f, 0f);
    private int _appliedAvatar = -1;
    private int _appliedLevel = -1;
    private string _appliedNick;

    private void Awake()
    {
        // ป้องกันค่าค้างจาก Prefab เก่าที่ยังผูกปุ่มกระโดดเป็น F -> บังคับย้ายเป็น Spacebar เสมอ
        if (jumpKey == Key.F)
            jumpKey = Key.Space;

        rb = GetComponent<Rigidbody>();
        _cc = GetComponent<CharacterController>();
        collider = GetComponent<CapsuleCollider>();
        _playerInput = GetComponent<PlayerInput>();
        _combat = GetComponent<PlayerCombat>();
        _networkTransform = GetComponent<NetworkTransform>();

        // ปิด PlayerInput ชั่วคราวก่อน Spawned() เพื่อป้องกันตัวละครของเพื่อนใน Co-op แย่งรับอินพุตจากคีย์บอร์ด/เมาส์เครื่องนี้
        if (_playerInput != null)
            _playerInput.enabled = false;

        if (characterVisual == null)
        {
            var cv = transform.Find("CharacterVisual");
            characterVisual = cv != null ? cv : transform;
        }

        if (animator == null)
        {
            animator = characterVisual != null
                ? characterVisual.GetComponentInChildren<Animator>()
                : GetComponentInChildren<Animator>();
        }
        if (networkAnimator == null)
            networkAnimator = GetComponentInChildren<NetworkMecanimAnimator>();

        _animationDriver = GetComponent<PlayerAnimationDriver>();

        // ซ่อน Capsule Mesh ชั่วคราวเสมอ หากติดอยู่บน Root
        var rootMeshRenderer = GetComponent<MeshRenderer>();
        if (rootMeshRenderer != null) rootMeshRenderer.enabled = false;
        if (bodyRenderer != null && bodyRenderer.gameObject == gameObject)
            bodyRenderer.enabled = false;

        // ปิด Shared Mode Interpolation บน State Authority ของตัวละครผู้เล่น เพื่อไม่ให้ NetworkTransform.Render() ดึง transform.position ย้อนหลังตีกับ CharacterController ตอนวาร์ปข้ามแมพ! (Remote Proxy ยัง Interpolate ลื่นปกติ)
        if (_networkTransform != null)
            _networkTransform.ConfigFlags |= NetworkTransform.NetworkTransformFlags.DisableSharedModeInterpolation;

        // หากมี CharacterController ให้ใช้โหมด Kinematic Rigidbody เพื่อป้องกันการชนซ้อนกันใน PhysX
        if (_cc != null)
        {
            CalibrateCharacterControllerGrounding();
            if (rb != null)
            {
                rb.isKinematic = true;
                rb.useGravity = false;
            }
        }
        if (rb != null) rb.freezeRotation = true;
    }

    /// <summary>
    /// ปรับแนวขอบล่างของ CharacterController (center.y + skinWidth + radius) ให้พอดีระดับพื้นเท้า Y=0 เป๊ะตาม Scale จริงของตัวละคร
    /// แก้ปัญหาตัวละครที่ถูกปรับ Scale (เช่น Elf6 scale 1.6x) มีขอบ CC ยื่นต่ำกว่าเท้าทำให้ตัวลอยขึ้นเหนือพื้น ~10 ซม.
    /// </summary>
    private void CalibrateCharacterControllerGrounding()
    {
        if (_cc == null) return;
        float scaleY = Mathf.Max(0.1f, Mathf.Abs(transform.lossyScale.y));

        // ลด skinWidth และรัศมีโลกไม่ให้ใหญ่เกินตัวบนตัวละครที่ถูก Scale สูง (เช่น Elf6 scale 1.6x -> worldRadius เดิม 0.48m เหลือ 0.34m)
        if (scaleY > 1.15f)
        {
            if (_cc.skinWidth > 0.035f)
                _cc.skinWidth = 0.03f;
            float maxLocalRadius = 0.34f / scaleY;
            if (_cc.radius > maxLocalRadius)
                _cc.radius = maxLocalRadius;
        }

        // สูตรให้ขอบล่างสุดของ CC (รวม skinWidth) แตะระดับ Y = 0 ของเท้าตัวละครพอดีไม่ลอยและไม่จมพื้น
        float localHalfHeight = Mathf.Max(_cc.height * 0.5f, _cc.radius);
        float exactGroundCenterY = localHalfHeight + (_cc.skinWidth / scaleY);
        if (Mathf.Abs(_cc.center.y - exactGroundCenterY) > 0.002f)
        {
            Vector3 c = _cc.center;
            c.y = exactGroundCenterY;
            _cc.center = c;
        }
    }

    public override void Spawned()
    {
        isOwner = IsLocallyControlled;

        // เปิดใช้งาน PlayerInput เฉพาะตัวละครของผู้เล่นเครื่องนี้เท่านั้น (ป้องกัน Co-op แย่ง Input กัน)
        if (_playerInput != null)
            _playerInput.enabled = isOwner;

        if (isOwner)
        {
            Local = this;

            int avatar = 0;
            string nick = "Player";
            if (GoogleAPI.instance != null && !string.IsNullOrWhiteSpace(GoogleAPI.instance.username))
            {
                avatar = GoogleAPI.instance.avatarId;
                nick = GoogleAPI.ClampName(GoogleAPI.instance.username);
            }
            else if (CharacterProfileManager.ActiveProfileSlot >= 0)
            {
                var summary = CharacterProfileManager.GetSlotSummary(CharacterProfileManager.ActiveProfileSlot);
                if (summary.IsCreated && !string.IsNullOrWhiteSpace(summary.ProfileName))
                    nick = GoogleAPI.ClampName(summary.ProfileName);
                if (GoogleAPI.instance != null) avatar = GoogleAPI.instance.avatarId;
            }
            else if (PlayerSaveManager.Instance != null)
            {
                var saved = PlayerSaveManager.Instance.LoadFromDisk();
                if (saved != null)
                {
                    avatar = saved.avatarId;
                    if (!string.IsNullOrWhiteSpace(saved.playerName))
                        nick = GoogleAPI.ClampName(saved.playerName);
                }
            }

            AvatarIndex = Mathf.Clamp(avatar, 0, LobbyNetwork.AvatarCount - 1);
            Nick = nick;
            NetworkGrounded = true;
            NetworkCrouching = false;

            Runner.SetPlayerObject(Runner.LocalPlayer, Object);
        }

        if (_networkTransform != null)
            _networkTransform.ConfigFlags |= NetworkTransform.NetworkTransformFlags.DisableSharedModeInterpolation;

        if (_cc != null)
        {
            // เปิด CharacterController บนเครื่องเจ้าของ และใช้เป็น Collider สำหรับตรวจ Hit ฝั่ง Remote
            _cc.enabled = isOwner;
            if (rb != null)
            {
                rb.isKinematic = true;
                rb.useGravity = false;
            }
        }
        else if (rb != null)
        {
            rb.isKinematic = !isOwner;
            rb.interpolation = isOwner ? RigidbodyInterpolation.Interpolate : RigidbodyInterpolation.None;
        }

        Debug.Log($"[PlayerCapsule] Spawned {name}; local={isOwner}, useCC={_cc != null}, avatar={AvatarIndex}, moveSpeed={moveSpeed}, runMult={runSpeed}.");

        SetUpNameLabel();
        ApplyLook(force: true);
    }

    /// <summary>
    /// อัปเดตรหัสโปรไฟล์ Avatar จากระบบเซฟหรือหน้า Lobby
    /// </summary>
    public void SetAvatarIndex(int index)
    {
        int clamped = Mathf.Clamp(index, 0, LobbyNetwork.AvatarCount - 1);
        if (Object != null && Object.IsValid && Object.HasStateAuthority)
            AvatarIndex = clamped;
        if (GoogleAPI.instance != null)
            GoogleAPI.instance.avatarId = clamped;
        ApplyLook(force: true);
    }

    /// <summary>
    /// วาร์ปตัวละครไปยังตำแหน่งเป้าหมายอย่างปลอดภัย (รองรับทั้ง CharacterController, Rigidbody และ Photon Fusion 2 FixedUpdateNetwork)
    /// คืนค่า true เมื่อรับคำสั่งวาร์ปสำเร็จ และ false หากกำลังอยู่ระหว่างวาร์ป/คูลดาวน์ (ยกเว้น bypassCooldown = true สำหรับระบบกันตกแมพ/เกิดใหม่/โหลดเซฟ)
    /// </summary>
    public bool TeleportCharacter(Vector3 targetPosition, bool bypassCooldown = false)
    {
        if (float.IsNaN(targetPosition.x) || float.IsNaN(targetPosition.y) || float.IsNaN(targetPosition.z))
            return false;

        // ป้องกันการกดวาร์ปรัวๆ ซ้อนกันก่อนรอบแรกจะลงพื้นและซิงก์ Fusion เสร็จสนิท
        if (!bypassCooldown && IsTeleportInFlight)
            return false;

        // ล้างสถานะล็อกการเดินและความเร็วค้างทั้งหมดทันที แล้วคิวให้ FixedUpdateNetwork ดำเนินการวาร์ปเพียงครั้งเดียวอย่างถูกต้องตามกฎ Fusion 2
        MovementLocked = false;
        _ccHorizontalVel = Vector3.zero;
        _ccVerticalVel = -2.0f;
        _dashUntil = -1f;
        _lastJumpTime = -10f;
        _jumpQueued = false;
        _skipUpdateMoveUntilFrame = Time.frameCount + 2;

        if (isOwner && Runner != null && Runner.IsRunning)
        {
            _hasPendingTeleport = true;
            _pendingTeleportPos = targetPosition;
            return true;
        }

        ApplyTeleportInSimulation(targetPosition, allowNetworkTeleport: false);
        return true;
    }

    private void ApplyTeleportInSimulation(Vector3 targetPosition, bool allowNetworkTeleport, bool resetGuardAnchor = true)
    {
        bool wantCcEnabled = _cc != null && isOwner && !(GmFlyEnabled && GmNoClip);
        if (_cc != null && _cc.enabled) _cc.enabled = false;

        // ยืนยันความสูงพื้นแข็งจริงเหนือจุดวาร์ปก่อนวางตัวละคร เพื่อกันทะลุพื้น/ตกแมพ 100%
        if (SandboxWorldSpawner.TrySampleGroundY(targetPosition, targetPosition.y + 0.5f, out float verifiedGroundY) &&
            Mathf.Abs(verifiedGroundY - targetPosition.y) <= 6f)
        {
            targetPosition.y = Mathf.Max(targetPosition.y, verifiedGroundY + 0.15f);
        }

        _ccHorizontalVel = Vector3.zero;
        _ccVerticalVel = -2.0f;
        _dashUntil = -1f;
        _lastJumpTime = -10f;
        _jumpQueued = false;
        MovementLocked = false;

        transform.position = targetPosition;
        if (rb != null && !rb.isKinematic)
        {
            rb.position = targetPosition;
            rb.linearVelocity = Vector3.zero;
            rb.angularVelocity = Vector3.zero;
        }
        Physics.SyncTransforms();

        // เรียก NetworkTransform.Teleport ขณะที่ CharacterController ปิดอยู่ และไม่เรียก _cc.Move() ซ้ำในติ๊กวาร์ป
        // เพื่อไม่ให้ PhysX ดีดตัวละครหรือทำให้ TeleportKey ของ Fusion 2 ขัดแย้งกัน
        if (allowNetworkTeleport && _networkTransform != null && Object != null && Object.IsValid && Object.HasStateAuthority)
            _networkTransform.Teleport(targetPosition, transform.rotation);

        if (_cc != null && wantCcEnabled)
        {
            _cc.enabled = true;
            Physics.SyncTransforms();
        }

        _lastTeleportAppliedTime = Time.unscaledTime;
        _teleportLockUntil = Time.unscaledTime + 0.85f;
        _skipUpdateMoveUntilFrame = Time.frameCount + 1;
        if (resetGuardAnchor)
        {
            _teleportAnchorSafePos = targetPosition;
            _teleportGuardRetries = 0;
            _postTeleportGuardUntil = Time.unscaledTime + 2.5f;
        }

        _localGrounded = CheckGrounded();
        if (Object != null && Object.IsValid && Object.HasStateAuthority)
            NetworkGrounded = _localGrounded;
    }

    public override void Despawned(NetworkRunner runner, bool hasState)
    {
        isOwner = false;
        if (Local == this) Local = null;
        DestroyDetachedLabel();
    }

    private void OnDestroy()
    {
        DestroyDetachedLabel();
    }

    // ---------------------------------------------------------------- การรับค่า Input

    public void OnMove(InputValue value)
    {
        moveInput = value.Get<Vector2>();
    }

    public void OnSprint(InputValue value)
    {
        sprintHeld = value.isPressed;
    }

    /// <summary>
    /// จำลองการส่งคำสั่งเดิน/วิ่ง (ใช้สำหรับระบบทดสอบอัตโนมัติหรือ AI)
    /// </summary>
    public void SetMoveInput(Vector2 move, bool sprint = false, float holdSeconds = 0.25f)
    {
        moveInput = Vector2.ClampMagnitude(move, 1f);
        sprintHeld = sprint;
        _overrideMoveUntil = holdSeconds > 0f ? Time.time + holdSeconds : 0f;
    }

    public void SetCrouch(bool crouching)
    {
        _crouchToggle = crouching;
        if (Object != null && Object.IsValid && Object.HasStateAuthority)
            NetworkCrouching = crouching;
    }

    public bool IsLocallyControlled => Object != null && (Object.HasInputAuthority || (Runner != null && Runner.GameMode == GameMode.Shared && Object.HasStateAuthority));

    private void Update()
    {
        if (!isOwner) return;

        bool canReadManualInput = Time.time >= _overrideMoveUntil;
        if (canReadManualInput)
        {
            if (!Application.isFocused || GameplayInput.IsBlocked || (_combat != null && _combat.IsDead) || IsMovementFrozen)
            {
                // รีเซ็ตอินพุตการเดินทันทีเมื่อหลุดโฟกัส เปิดเมนู หรือเสียชีวิต เพื่อไม่ให้ตัวละครเดินค้าง
                moveInput = Vector2.zero;
                sprintHeld = false;
                _flyVerticalInput = 0f;
                _jumpQueued = false;
            }
            else
            {
                var keyboard = Keyboard.current;
                if (keyboard != null)
                {
                    Vector2 direct = new Vector2(
                        (keyboard.dKey.isPressed || keyboard.rightArrowKey.isPressed ? 1f : 0f) - (keyboard.aKey.isPressed || keyboard.leftArrowKey.isPressed ? 1f : 0f),
                        (keyboard.wKey.isPressed || keyboard.upArrowKey.isPressed ? 1f : 0f) - (keyboard.sKey.isPressed || keyboard.downArrowKey.isPressed ? 1f : 0f));
                    moveInput = direct;
                    sprintHeld = keyboard.leftShiftKey.isPressed || keyboard.rightShiftKey.isPressed;

                    if (GmFlyEnabled)
                    {
                        float up = keyboard.spaceKey.isPressed ? 1f : 0f;
                        float down = (keyboard.leftCtrlKey.isPressed || keyboard.rightCtrlKey.isPressed || keyboard[crouchKey].isPressed) ? 1f : 0f;
                        _flyVerticalInput = up - down;
                        if (_crouchToggle) SetCrouch(false);
                    }
                    else
                    {
                        _flyVerticalInput = 0f;

                        if (sprintHeld && _crouchToggle)
                            SetCrouch(false);

                        // กด C เพื่อสลับท่าย่อง (Crouch / Stealth) — ห้ามกดระหว่างออกท่าโจมตี/สกิล
                        if (keyboard[crouchKey].wasPressedThisFrame && !IsMovementFrozen && !IsDashing)
                            SetCrouch(!_crouchToggle);

                        // กด Spacebar เพื่อกระโดด — ห้ามกระโดดแคนเซิลระหว่างออกท่าโจมตี/สกิล หรือกำลังเหวี่ยง/เย่อเบ็ด (Space ไม่ใช้ตกปลาแล้ว)
                        if (keyboard[jumpKey].wasPressedThisFrame && !IsMovementFrozen && !IsDashing && !FishingController.IsActivelyFishing)
                            _jumpQueued = true;
                    }
                }

                var gamepad = Gamepad.current;
                if (gamepad != null && gamepad.leftStick.ReadValue().sqrMagnitude > 0.01f)
                    moveInput = gamepad.leftStick.ReadValue();
            }
        }

        // ใน Photon Fusion Shared Mode เมื่อปิด DisableSharedModeInterpolation บน State Authority แล้ว
        // ให้เคลื่อน CharacterController ใน Update() เพื่อความลื่นไหล 60-144 FPS เต็มเฟรม (รวมแรงโน้มถ่วงขณะหยุด/เปิดเมนู)
        // และให้ NetworkTransform ซิงก์เข้า Buffer ใน FixedUpdateNetwork()
        if (_cc != null && !_hasPendingTeleport && Time.frameCount >= _skipUpdateMoveUntilFrame)
        {
            StepLocalCharacterController(Mathf.Min(Time.deltaTime, 0.05f));
        }
    }

    private void StepLocalCharacterController(float dt)
    {
        if (_cc == null || dt <= 0f) return;

        bool wantNoClip = GmFlyEnabled && GmNoClip;
        bool shouldCcEnable = isOwner && !wantNoClip;
        if (_cc.enabled != shouldCcEnable)
            _cc.enabled = shouldCcEnable;

        if (GmFlyEnabled)
        {
            _wasGmFlyEnabled = true;
            _jumpQueued = false;
            TickGmFlyStep(dt);
            return;
        }

        if (_wasGmFlyEnabled)
        {
            _wasGmFlyEnabled = false;
            _ccVerticalVel = 0f;
            _ccHorizontalVel = Vector3.zero;
        }

        if (_cc.enabled)
        {
            if (_jumpQueued)
            {
                _jumpQueued = false;
                TryJump();
            }
            TickCharacterControllerStep(dt);
        }
    }

    /// <summary>
    /// ประมวลผลการวาร์ป, AOI และซิงก์ค่า Networked ภายใน FixedUpdateNetwork ของ Photon Fusion 2
    /// </summary>
    public override void FixedUpdateNetwork()
    {
        if (!isOwner) return;

        // อัปเดต Area of Interest (AOI) สำหรับโหมด Shared Mode เมื่อเปิด Interest Management ใน NetworkProjectConfig
        if (Runner != null && Runner.IsRunning && Runner.GameMode == GameMode.Shared &&
            Runner.Config != null && Runner.Config.Simulation.AreaOfInterestEnabled)
        {
            Runner.AddPlayerAreaOfInterest(Runner.LocalPlayer, transform.position, 95f);
        }

        // ประมวลผลการวาร์ปในรอบ FixedUpdateNetwork ของ Fusion ขณะที่ CC ปิดอยู่ แล้วจบติ๊กนี้ทันทีไม่เคลื่อนที่ซ้ำ
        if (_hasPendingTeleport)
        {
            _hasPendingTeleport = false;
            ApplyTeleportInSimulation(_pendingTeleportPos, allowNetworkTeleport: true, resetGuardAnchor: true);
            return;
        }

        // ตาข่ายกันตกแมพหลังวาร์ป 2.5 วินาที: ดึงกลับเฉพาะเมื่อร่วงต่ำกว่าจุดลง >4.5m และไม่มีพื้นรองรับจริงใต้เท้า (จำกัดไม่เกิน 2 ครั้งกันดีดวน)
        if (Time.unscaledTime < _postTeleportGuardUntil && !GmFlyEnabled && _teleportGuardRetries < 2 &&
            transform.position.y < _teleportAnchorSafePos.y - 4.5f &&
            !RaycastGroundIgnoringSelf(transform.position + Vector3.up * 0.5f, 3.0f))
        {
            _teleportGuardRetries++;
            ApplyTeleportInSimulation(_teleportAnchorSafePos + Vector3.up * 0.35f, allowNetworkTeleport: true, resetGuardAnchor: false);
            return;
        }

        if (_cc != null)
        {
            // ซิงก์สถานะการเคลื่อนที่เข้าสู่ Networked properties ในติ๊กของ Fusion 2
            if (Object != null && Object.IsValid && Object.HasStateAuthority)
            {
                NetworkMove = _pendingNetworkMove;
                NetworkSprinting = _pendingNetworkSprint;
                NetworkGrounded = _localGrounded;
                NetworkCrouching = _crouchToggle;
            }
        }
        else if (GmFlyEnabled)
        {
            _wasGmFlyEnabled = true;
            _jumpQueued = false;
            TickGmFlyStep(Runner != null ? Runner.DeltaTime : Time.fixedDeltaTime);
        }
        else if (_wasGmFlyEnabled)
        {
            _wasGmFlyEnabled = false;
            if (rb != null)
            {
                rb.useGravity = true;
                rb.linearVelocity = Vector3.zero;
            }
        }
    }

    /// <summary>
    /// โหมดบินอิสระของ GM (WASD บินตามมุมกล้อง, Space บินขึ้น, Ctrl/C บินลง, Shift เร่งความเร็ว, รองรับ NoClip ทะลุกำแพง)
    /// </summary>
    private void TickGmFlyStep(float dt)
    {
        if (dt <= 0f) return;

        Transform refCam = MovementReference != null
            ? MovementReference
            : (MultiplayerPerformanceManager.CachedMainCamera != null ? MultiplayerPerformanceManager.CachedMainCamera.transform : transform);

        Vector3 forward = refCam != null ? refCam.forward : transform.forward;
        Vector3 right = refCam != null ? refCam.right : transform.right;
        forward.y = 0f;
        right.y = 0f;
        if (forward.sqrMagnitude > 0.0001f) forward.Normalize();
        else forward = transform.forward;
        if (right.sqrMagnitude > 0.0001f) right.Normalize();
        else right = transform.right;

        Vector3 moveDir = IsMovementFrozen
            ? Vector3.zero
            : (forward * moveInput.y + right * moveInput.x + Vector3.up * _flyVerticalInput);
        if (moveDir.sqrMagnitude > 1f) moveDir.Normalize();

        float flySpeed = Mathf.Clamp(GmFlySpeed, 2f, 120f) * (sprintHeld ? 2.2f : 1f);
        Vector3 step = moveDir * (flySpeed * dt);

        _ccVerticalVel = 0f;
        _ccHorizontalVel = new Vector3(moveDir.x, 0f, moveDir.z) * flySpeed;

        if (_cc != null && _cc.enabled && !GmNoClip)
        {
            _cc.Move(step);
        }
        else
        {
            Vector3 nextPos = transform.position + step;
            transform.position = nextPos;
            if (rb != null && !rb.isKinematic)
            {
                rb.useGravity = false;
                rb.linearVelocity = Vector3.zero;
                rb.angularVelocity = Vector3.zero;
                rb.position = nextPos;
            }
            Physics.SyncTransforms();
        }

        _localGrounded = true;
        Vector3 flatWanted = new Vector3(moveDir.x, 0f, moveDir.z);
        if (flatWanted.sqrMagnitude > 1f) flatWanted.Normalize();
        UpdateFacingAndNetworkParams(flatWanted, sprintHeld && flatWanted.sqrMagnitude > 0.01f, dt);
    }

    /// <summary>
    /// สั่งให้ตัวละครกระโดดขึ้นจากพื้น พร้อมส่งทิศทางเข้าสู่ Animator และ Network
    /// </summary>
    public bool TryJump()
    {
        if (!isOwner || IsMovementFrozen || IsDashing) return false;
        if (Time.time - _lastJumpTime < 0.55f || !_localGrounded) return false;

        _lastJumpTime = Time.time;
        _localGrounded = false;
        SetCrouch(false);
        if (Object != null && Object.IsValid && Object.HasStateAuthority)
            NetworkGrounded = false;

        if (_cc != null && _cc.enabled)
        {
            _ccVerticalVel = jumpVelocity;
        }
        else if (rb != null)
        {
            Vector3 v = rb.linearVelocity;
            rb.linearVelocity = new Vector3(v.x, jumpVelocity, v.z);
        }

        Vector2 jDir = moveInput.sqrMagnitude > 0.01f ? moveInput.normalized : Vector2.zero;
        _animationDriver?.PlayJump(jDir.x, jDir.y);
        return true;
    }

    // ------------------------------------------------------------- การคำนวณการเคลื่อนที่ (CharacterController & Rigidbody)

    private void TickCharacterControllerStep(float dt)
    {
        if (dt <= 0f) return;

        bool wasGrounded = _cc.isGrounded && (Time.time - _lastJumpTime >= 0.16f);
        if (wasGrounded && _ccVerticalVel < 0f)
            _ccVerticalVel = -4.5f;
        else
            _ccVerticalVel += gravity * dt;

        bool frozen = IsMovementFrozen;
        if (frozen && IsDashing)
        {
            _dashUntil = -100f;
            _dashVelocity = Vector3.zero;
        }
        var wanted = frozen ? Vector3.zero : DesiredMoveWorld();
        bool isMoving = !frozen && wanted.sqrMagnitude > 0.001f;

        bool canSprint = !frozen && (_combat == null || !_combat.IsSpawned || (_combat.CanSprint && !_combat.IsBlocking));
        bool effectiveSprint = sprintHeld && isMoving && canSprint && !_crouchToggle;
        if (effectiveSprint && _combat != null)
            effectiveSprint = _combat.ConsumeSprintStamina(dt);

        if (IsDashing && !frozen)
        {
            // ความเร็วกลิ้งหลบแบบ Smooth Ease-Out (พุ่งออกเร็วแล้วค่อยๆ ผ่อนนุ่มนวลลงตอนลงเท้า ไม่หยุดกึกกลางอากาศ!)
            float progress = Mathf.Clamp01((Time.time - _dashStartTime) / Mathf.Max(0.05f, _dashDuration));
            float curveMult = 1.5f * (1f - progress * progress); // Integral 0..1 = 1.0 -> ระยะทางรวมตรงเป๊ะ!
            Vector3 curDashVel = _dashVelocity * curveMult;
            _ccHorizontalVel = curDashVel;
            Vector3 dashStep = (curDashVel + Vector3.up * _ccVerticalVel) * dt;
            _cc.Move(dashStep);
            _localGrounded = _cc.isGrounded && (Time.time - _lastJumpTime >= 0.16f);
            return;
        }

        // เมื่อกดโจมตี/ร่ายสกิล ให้หยุดความเร็วแนวราบทันที 100% (ไม่มีสไลด์เท้า!) คงไว้เฉพาะแรงโน้มถ่วงแกน Y
        if (frozen)
        {
            _ccHorizontalVel = Vector3.zero;
            _cc.Move(Vector3.up * (_ccVerticalVel * dt));
            _localGrounded = CheckGrounded();
            UpdateFacingAndNetworkParams(Vector3.zero, false, dt);
            return;
        }

        // ความเร็วสไตล์ Where Winds Meet: ย่อง (2.2) / เดินสำรวจ (3.8) / วิ่งเต็มสปีด (~5.9)
        // และลดความเร็วตอนเดินถอยหลังเฉพาะโหมด Strafe (ล็อกเป้าหรือตั้งการ์ด) เพื่อไม่ให้วิ่งถอยหลังเร็วผิดธรรมชาติ
        float basePlusGearSpeed = Mathf.Min(TotalMoveSpeed, 7.2f);
        float sprintFactor = Mathf.Clamp(runSpeed, 1.35f, 1.75f);
        float stanceMult = _crouchToggle ? (walkSpeed / Mathf.Max(0.1f, moveSpeed)) : (effectiveSprint ? sprintFactor : 1f);
        float backMult = ComputeBackwardSpeedFactor(wanted);
        float gmMult = Mathf.Clamp(GmSpeedMultiplier, 0.1f, 20f);
        float statusMult = Mathf.Clamp(StatusSpeedMultiplier, 0.35f, 1.5f);
        float speed = basePlusGearSpeed * stanceMult * backMult * Mathf.Max(0f, SpeedMultiplier) * statusMult * gmMult;

        Vector3 wantedHorizontal = wanted * speed;
        float accelRate = (isMoving ? acceleration : deceleration) * Mathf.Max(1f, gmMult);
        _ccHorizontalVel = Vector3.MoveTowards(_ccHorizontalVel, wantedHorizontal, accelRate * dt);

        _cc.Move((_ccHorizontalVel + Vector3.up * _ccVerticalVel) * dt);
        _localGrounded = CheckGrounded();

        UpdateFacingAndNetworkParams(wanted, effectiveSprint, dt);
    }

    private void FixedUpdate()
    {
        // หากใช้ CharacterController หรือกำลังเปิดโหมดบิน GM การเคลื่อนที่ทำงานใน FixedUpdateNetwork แล้ว
        if (!isOwner || GmFlyEnabled || (_cc != null && _cc.enabled)) return;

        _localGrounded = CheckGrounded();

        bool frozen = IsMovementFrozen;
        if (frozen && IsDashing)
        {
            _dashUntil = -100f;
            _dashVelocity = Vector3.zero;
        }
        if (IsDashing && !frozen)
        {
            float progress = Mathf.Clamp01((Time.time - _dashStartTime) / Mathf.Max(0.05f, _dashDuration));
            float curveMult = 1.5f * (1f - progress * progress);
            Vector3 curDashVel = _dashVelocity * curveMult;
            Vector3 v = rb.linearVelocity;
            rb.linearVelocity = new Vector3(curDashVel.x, v.y, curDashVel.z);
            if (Object != null && Object.IsValid && Object.HasStateAuthority) NetworkGrounded = _localGrounded;
            return;
        }

        var wanted = frozen ? Vector3.zero : DesiredMoveWorld();
        bool isMoving = !frozen && wanted.sqrMagnitude > 0.001f;

        bool canSprint = !frozen && (_combat == null || !_combat.IsSpawned || (_combat.CanSprint && !_combat.IsBlocking));
        bool effectiveSprint = sprintHeld && isMoving && canSprint && !_crouchToggle;
        if (effectiveSprint && _combat != null)
            effectiveSprint = _combat.ConsumeSprintStamina(Time.fixedDeltaTime);

        if (frozen)
        {
            Vector3 curVel = rb.linearVelocity;
            rb.linearVelocity = new Vector3(0f, curVel.y, 0f);
            UpdateFacingAndNetworkParams(Vector3.zero, false, Time.fixedDeltaTime);
            return;
        }

        float basePlusGearSpeed = Mathf.Min(TotalMoveSpeed, 7.2f);
        float sprintFactor = Mathf.Clamp(runSpeed, 1.35f, 1.75f);
        float stanceMult = _crouchToggle ? (walkSpeed / Mathf.Max(0.1f, moveSpeed)) : (effectiveSprint ? sprintFactor : 1f);
        float backMult = ComputeBackwardSpeedFactor(wanted);
        float gmMult = Mathf.Clamp(GmSpeedMultiplier, 0.1f, 20f);
        float statusMult = Mathf.Clamp(StatusSpeedMultiplier, 0.35f, 1.5f);
        float speed = basePlusGearSpeed * stanceMult * backMult * Mathf.Max(0f, SpeedMultiplier) * statusMult * gmMult;

        Vector3 wantedVelocity = wanted * speed;
        Vector3 velocity = rb.linearVelocity;
        Vector3 horizontal = new Vector3(velocity.x, 0f, velocity.z);

        float accelRate = (isMoving ? acceleration : deceleration) * Mathf.Max(1f, gmMult);
        horizontal = Vector3.MoveTowards(horizontal, wantedVelocity, accelRate * Time.fixedDeltaTime);
        rb.linearVelocity = new Vector3(horizontal.x, velocity.y, horizontal.z);

        UpdateFacingAndNetworkParams(wanted, effectiveSprint, Time.fixedDeltaTime);
    }

    /// <summary>
    /// ตรวจสอบว่าตัวละครควรอยู่ในโหมดหันหน้าสู้ (Strafe) หรือโหมดหันตัวตามทิศทางเดินอิสระ (Souls-Like Free-Look)
    /// </summary>
    private bool IsStrafeFacingActive()
    {
        if (FacingTarget != null) return true;
        if (_combat != null && _combat.IsSpawned && _combat.IsBlocking) return true;
        return !freeLookRotateToMove && MovementReference != null && strafeInActionCamera;
    }

    /// <summary>
    /// ลดความเร็วขณะเดินถอยหลังในโหมด Strafe (ล็อกเป้าหรือตั้งการ์ด) เพื่อให้จังหวะการต่อสู้สมจริงสไตล์ Souls-Like
    /// </summary>
    private float ComputeBackwardSpeedFactor(Vector3 wanted)
    {
        if (wanted.sqrMagnitude <= 0.0001f || !IsStrafeFacingActive()) return 1f;
        Vector3 facingForward = FacingTarget != null
            ? (FacingTarget.position - transform.position)
            : (MovementReference != null ? Quaternion.Euler(0f, MovementReference.eulerAngles.y, 0f) * Vector3.forward : transform.forward);
        facingForward.y = 0f;
        if (facingForward.sqrMagnitude <= 0.0001f) return 1f;

        float dot = Vector3.Dot(facingForward.normalized, wanted.normalized);
        if (dot >= -0.15f) return 1f;
        float t = Mathf.InverseLerp(-0.15f, -0.85f, dot);
        return Mathf.Lerp(1f, Mathf.Clamp(backwardSpeedMultiplier, 0.45f, 1f), t);
    }

    private void UpdateFacingAndNetworkParams(Vector3 wanted, bool effectiveSprint, float dt)
    {
        Quaternion targetRotation = transform.rotation;
        bool rotateApplied = false;
        bool blocking = _combat != null && _combat.IsSpawned && _combat.IsBlocking;
        bool strafeMode = IsStrafeFacingActive();

        if (FacingTarget != null && !IsMovementFrozen)
        {
            Vector3 toTarget = FacingTarget.position - transform.position;
            toTarget.y = 0f;
            if (toTarget.sqrMagnitude > 0.0001f)
            {
                targetRotation = Quaternion.LookRotation(toTarget, Vector3.up);
                rotateApplied = true;
            }
        }
        else if (MovementReference != null && blocking && !IsMovementFrozen)
        {
            // ขณะตั้งการ์ด (กด F) ให้หันหน้าเข้าหาทิศกล้องเสมอเพื่อให้ยกโล่/ดาบรับการโจมตีได้แม่นยำ
            targetRotation = Quaternion.Euler(0f, MovementReference.eulerAngles.y, 0f);
            rotateApplied = true;
        }
        else if (MovementReference != null && strafeInActionCamera && !freeLookRotateToMove && !IsMovementFrozen && wanted.sqrMagnitude > 0.0001f)
        {
            targetRotation = Quaternion.Euler(0f, MovementReference.eulerAngles.y, 0f);
            rotateApplied = true;
        }
        else if ((rotateTowardsMovement || freeLookRotateToMove) && !IsMovementFrozen && wanted.sqrMagnitude > 0.0001f)
        {
            // โหมดสำรวจอิสระสไตล์ Souls-Like: หันตัวละครไปตามทิศทางปุ่ม WASD จริง (กด S จะหมุนตัววิ่งกลับมาอย่างเป็นธรรมชาติ)
            targetRotation = Quaternion.LookRotation(wanted, Vector3.up);
            rotateApplied = true;
        }

        if (rotateApplied)
        {
            float rotT = 1f - Mathf.Exp(-rotationSpeed * dt);
            Quaternion slerped = Quaternion.Slerp(transform.rotation, targetRotation, rotT);
            if (_cc != null && _cc.enabled)
            {
                transform.rotation = slerped;
            }
            else if (rb != null)
            {
                rb.MoveRotation(slerped);
            }
        }

        Vector3 refSpace;
        if (!strafeMode && wanted.sqrMagnitude > 0.0001f)
        {
            // ในโหมด Free-Look ตัวละครหมุนตามทิศทางเดินแล้ว จึงส่งค่าเดินไปข้างหน้า (0, magnitude) ให้ Blend Tree เล่นท่าวิ่งไปข้างหน้าอย่างลื่นไหล
            refSpace = new Vector3(0f, 0f, Mathf.Clamp01(wanted.magnitude));
        }
        else if (MovementReference != null && strafeMode && FacingTarget == null)
        {
            refSpace = Quaternion.Inverse(Quaternion.Euler(0f, MovementReference.eulerAngles.y, 0f)) * wanted;
        }
        else
        {
            refSpace = Quaternion.Inverse(transform.rotation) * wanted;
        }
        _pendingNetworkMove = new Vector2(refSpace.x, refSpace.z);
        _pendingNetworkSprint = effectiveSprint;

        // สำหรับโหมด Rigidbody สำรอง (ไม่มี CC) ซิงก์เข้า Networked โดยตรงเหมือนเดิม
        if (_cc == null && Object != null && Object.IsValid && Object.HasStateAuthority)
        {
            NetworkMove = _pendingNetworkMove;
            NetworkSprinting = _pendingNetworkSprint;
            NetworkGrounded = _localGrounded;
            NetworkCrouching = _crouchToggle;
        }
    }

    private readonly RaycastHit[] _groundHits = new RaycastHit[8];

    private bool RaycastGroundIgnoringSelf(Vector3 origin, float maxDist)
    {
        int count = Physics.RaycastNonAlloc(origin, Vector3.down, _groundHits, maxDist, ~0, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < count; i++)
        {
            var c = _groundHits[i].collider;
            if (c == null || c.transform == transform || c.transform.IsChildOf(transform)) continue;
            return true;
        }
        return false;
    }

    private bool CheckGrounded()
    {
        if (Time.time - _lastJumpTime < 0.18f) return false;
        if (_cc != null && _cc.enabled)
        {
            if (_cc.isGrounded) return true;
            Vector3 origin = transform.position + Vector3.up * 0.25f;
            return RaycastGroundIgnoringSelf(origin, 0.42f);
        }

        Vector3 legacyOrigin = transform.position + Vector3.up * 0.2f;
        float dist = collider != null ? (collider.height * 0.5f + 0.22f) : 1.25f;
        return RaycastGroundIgnoringSelf(legacyOrigin, dist);
    }

    public Vector3 DesiredMoveWorld()
    {
        var wanted = new Vector3(moveInput.x, 0f, moveInput.y);
        if (MovementReference != null) wanted = Quaternion.Euler(0f, MovementReference.eulerAngles.y, 0f) * wanted;
        if (wanted.sqrMagnitude > 1f) wanted.Normalize();
        return wanted;
    }

    /// <summary>
    /// สั่งพุ่งตัวเมื่อกดกลิ้งหลบ (Dodge Roll)
    /// </summary>
    public void StartDash(Vector3 worldDirection, float distance, float duration)
    {
        if (!isOwner || duration <= 0f || IsMovementFrozen) return;
        worldDirection.y = 0f;
        if (worldDirection.sqrMagnitude < 0.0001f) worldDirection = transform.forward;
        _dashDir = worldDirection.normalized;
        _dashStartTime = Time.time;
        _dashDuration = Mathf.Max(0.1f, duration);
        _dashVelocity = _dashDir * (distance / _dashDuration);
        _dashUntil = _dashStartTime + _dashDuration;
    }

    public void SetBodyVisible(bool visible)
    {
        if (characterVisual != null && characterVisual != transform) return;
        if (bodyRenderer != null && bodyRenderer.gameObject == gameObject) bodyRenderer.enabled = visible;
    }

    public override void Render()
    {
        ApplyLook(force: false);
        if (_animationDriver == null && networkAnimator == null)
            ApplyAnimator(NetworkMove, NetworkSprinting);
    }

    private void ApplyAnimator(Vector2 move, bool sprint)
    {
        if (animator == null || animator.runtimeAnimatorController == null) return;
        animator.SetFloat(moveXParameter, move.x, 0.1f, Time.deltaTime);
        animator.SetFloat(moveYParameter, move.y, 0.1f, Time.deltaTime);
        animator.SetBool(sprintParameter, sprint);
    }

    private void SetUpNameLabel()
    {
        // Auto-create overhead TMP nameLabel if missing on hero prefab (e.g. Elf6 / Elara)
        if (nameLabel == null)
        {
            var lblGo = new GameObject("NameLabel");
            lblGo.transform.SetParent(transform, false);
            var tmp = lblGo.AddComponent<TextMeshPro>();
            tmp.alignment = TextAlignmentOptions.Center;
            tmp.fontSize = overheadNameFontSize;
            tmp.color = Color.white;
            tmp.textWrappingMode = TextWrappingModes.NoWrap;
            tmp.sortingOrder = 20;
            nameLabel = tmp;
        }

        GameLocalization.EnsureTmpThaiSupport(nameLabel);
        nameLabel.fontSize = overheadNameFontSize;
        _labelTransform = nameLabel.transform;
        _labelTransform.localScale = Vector3.one * overheadNameScale;

        // คำนวณความสูงเหนือหัวตามขอบเขตโมเดลจริง (รองรับทั้ง Aurelia สูง ~2.2m และ Elara สูง ~1.1m)
        float headY = 2.15f;
        var rends = GetComponentsInChildren<Renderer>(true);
        float maxLocalY = float.NegativeInfinity;
        for (int i = 0; i < rends.Length; i++)
        {
            var r = rends[i];
            if (r == null || r is ParticleSystemRenderer || r is TrailRenderer || r is LineRenderer) continue;
            if (r.GetComponent<TMP_Text>() != null) continue;
            float topY = r.bounds.max.y - transform.position.y;
            if (topY > 0.4f && topY < 3.5f && topY > maxLocalY)
                maxLocalY = topY;
        }
        if (!float.IsNegativeInfinity(maxLocalY))
            headY = maxLocalY + 0.32f;

        _labelOffset = characterVisual != null && characterVisual == transform
            ? new Vector3(0f, headY, 0f)
            : new Vector3(overheadNameOffset.x, Mathf.Max(overheadNameOffset.y, headY), overheadNameOffset.z);

        if (detachNameLabel) _labelTransform.SetParent(null, worldPositionStays: true);

        // แสดงชื่อเหนือหัวผู้เล่นทุกคน (รวมชื่อบัญชี Email และภาษาไทย) — ซ่อนของตัวเองเฉพาะเมื่อปิด showLocalPlayerNameplate
        if (isOwner && !showLocalPlayerNameplate)
            _labelTransform.gameObject.SetActive(false);
    }

    private void LateUpdate()
    {
        if (_labelTransform == null) return;
        if (isOwner && !showLocalPlayerNameplate)
        {
            if (_labelTransform.gameObject.activeSelf)
                _labelTransform.gameObject.SetActive(false);
            return;
        }

        _labelTransform.position = transform.position + _labelOffset;
        var cam = MultiplayerPerformanceManager.CachedMainCamera;
        if (cam != null)
        {
            _labelTransform.rotation = cam.transform.rotation;
            if (!isOwner && remoteNameplateMaxDistance > 0f)
            {
                float sqrDist = (transform.position - cam.transform.position).sqrMagnitude;
                bool visible = sqrDist <= remoteNameplateMaxDistance * remoteNameplateMaxDistance;
                if (_labelTransform.gameObject.activeSelf != visible)
                    _labelTransform.gameObject.SetActive(visible);
            }
        }
    }

    private void DestroyDetachedLabel()
    {
        if (detachNameLabel && _labelTransform != null) Destroy(_labelTransform.gameObject);
        _labelTransform = null;
    }

    private void ApplyLook(bool force)
    {
        if (Object == null || !Object.IsValid) return;
        if (force || _appliedAvatar != AvatarIndex)
        {
            _appliedAvatar = AvatarIndex;
            var color = AvatarPalette.Get(AvatarIndex);

            if (bodyRenderer != null && (characterVisual == null || characterVisual == transform))
            {
                if (bodyRenderer is MeshRenderer)
                {
                    _mpb ??= new MaterialPropertyBlock();
                    bodyRenderer.GetPropertyBlock(_mpb);
                    _mpb.SetColor("_BaseColor", color);
                    _mpb.SetColor("_Color", color);
                    bodyRenderer.SetPropertyBlock(_mpb);
                }
            }
            if (nameLabel != null) nameLabel.color = color;
        }

        string nick = Nick.Value;
        if (string.IsNullOrWhiteSpace(nick))
            nick = isOwner && GoogleAPI.instance != null && !string.IsNullOrWhiteSpace(GoogleAPI.instance.username)
                ? GoogleAPI.ClampName(GoogleAPI.instance.username)
                : "Adventurer";
        int lvl = Mathf.Clamp(Level, 1, PlayerCombat.MaxLevel);
        if (nameLabel != null && (force || _appliedNick != nick || _appliedLevel != lvl))
        {
            _appliedNick = nick;
            _appliedLevel = lvl;
            GameLocalization.EnsureTmpThaiSupport(nameLabel);
            nameLabel.fontSize = overheadNameFontSize;
            // แสดงป้าย [MAX] บนชื่อเหนือหัวเมื่อตัวละครถึงเพดาน Lv.30
            nameLabel.text = lvl >= PlayerCombat.MaxLevel
                ? $"Lv.{PlayerCombat.MaxLevel} [MAX] {nick}"
                : $"Lv.{lvl} {nick}";
        }
    }
}
