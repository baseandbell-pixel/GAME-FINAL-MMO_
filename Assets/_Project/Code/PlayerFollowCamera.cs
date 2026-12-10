using UnityEngine;
using UnityEngine.InputSystem;

public enum CameraMode
{
    /// <summary>Original fixed-offset follow camera.</summary>
    Legacy,
    /// <summary>Smooth Wuxia third-person orbit camera (Where Winds Meet style).</summary>
    FreeLook,
    /// <summary>Camera keeps both the player and the locked target smoothly framed.</summary>
    TargetLock
}

/// <summary>
/// กล้องมุมมองบุคคลที่ 3 สไตล์ Action-RPG กำลังภายใน (Where Winds Meet Style):
///   - นำโหมดมุมมองสูง (Top-Down / Tactical [V]) ออกถาวร เพื่อคงมุมกล้องแอ็กชันที่สมจริงและลื่นไหลตลอดการเล่น
///   - หมุนกล้องด้วยเมาส์แบบ Smooth Exponential Damping (ตอบสนองไวแต่เนียนตา ไม่มีอาการสั่นกระตุก)
///   - ซูมระยะกล้องเข้า-ออกได้อย่างอิสระด้วยลูกกลิ้งเมาส์ (Scroll Wheel: 3.2m – 7.6m)
///   - เอฟเฟกต์กล้องถอยและเปิดมุมมอง FOV กว้างขึ้นอย่างนุ่มนวลขณะวิ่ง Sprint เพื่อให้ความรู้สึกพุ่งทะยานเหมือน Where Winds Meet
///   - แยกความนุ่มนวลแกนราบ/แกนตั้ง (Steadicam) พร้อมระบบกันทะลุกำแพงและพื้นเนิน (SphereCast Anti-Clip)
/// </summary>
public class PlayerFollowCamera : MonoBehaviour
{
    // ---------------- legacy (kept for non-action fallback only) ----------------
    public Transform target;
    public Vector3 offset = new Vector3(0f, 8f, -8f);
    public float smoothing = 8f;

    // ---------------- Wukong / Where Winds Meet / Sekiro action camera ----------------
    [Header("Action Combat Camera (Black Myth: Wukong / Where Winds Meet / Sekiro)")]
    public bool useActionCamera = true;
    [Min(1.5f)] public float distance = 4.65f;
    [Min(1.5f)] public float minDistance = 2.65f;
    [Min(3.5f)] public float maxDistance = 7.4f;
    [Tooltip("ความเร็วในการซูมระยะกล้องด้วยลูกกลิ้งเมาส์ (Scroll Wheel)")]
    public float scrollZoomSpeed = 0.55f;
    public float zoomSmoothSpeed = 10f;
    [Tooltip("ความสูงจุดศูนย์กลางกล้องฐาน (จะปรับตามส่วนสูงจริงของตัวละครอัตโนมัติทั้ง Aurelia และ Elara)")]
    public float pivotHeight = 1.42f;
    [Tooltip("เยื้องไหล่ขวาตอนสำรวจปกติ เพื่อให้เห็นเส้นทางข้างหน้าชัดเจน")]
    public float shoulderOffset = 0.30f;
    public float pivotSmoothTime = 0.062f;
    public float verticalSmoothTime = 0.10f;

    [Header("Combat Framing (ดึงมุมกล้องแอ็กชันชูจังหวะต่อสู้)")]
    [Tooltip("เยื้องไหล่ขวาขณะต่อสู้สไตล์ Wukong / Sekiro (ตัวละครอยู่ด้านซ้าย-ล่าง เปิดทางเห็นท่าโจมตีศัตรูชัด)")]
    public float combatShoulderOffset = 0.56f;
    [Tooltip("เยื้องไหล่ขวาตอนล็อกเป้า Target Lock เพื่อให้ตัวละครไม่บังศัตรู/บอส")]
    public float lockShoulderOffset = 0.68f;
    [Tooltip("ดึงกล้องเข้าใกล้ขึ้นขณะต่อสู้ประชิด (Aurelia ดาบใหญ่) เพื่อเพิ่มน้ำหนักและความดุดัน")]
    public float meleeCombatPullIn = 0.72f;
    [Tooltip("ดึงกล้องเข้าใกล้ขึ้นเล็กน้อยขณะต่อสู้สายเวท (Elara) โดยยังเห็นพื้นที่ AoE ชัด")]
    public float mageCombatPullIn = 0.42f;
    [Tooltip("ลดระดับความสูงกล้องลงเล็กน้อยขณะต่อสู้ เพื่อให้มุมมองดู Heroic และเห็นวงสวิงชัด")]
    public float combatPivotDip = 0.12f;
    public float combatStanceBlendSpeed = 4.2f;

    [Header("Free Look Orbit")]
    public float mouseSensitivity = 0.11f;
    public bool invertY = false;
    public float minPitch = -18f;
    public float maxPitch = 56f;
    public float defaultPitch = 11.5f;
    [Tooltip("ความเนียนในการหมุนกล้องตามเมาส์ (ค่าสูง = ไวและคม แต่นุ่มนวลไม่มีไมโครกระตุก)")]
    public float rotationSmoothSpeed = 24f;
    [Tooltip("Optional ARPG style: rotate only while Right Mouse is held. Off keeps continuous free-look after cursor capture.")]
    public bool holdRightMouseToLook = false;

    [Header("Dynamic Sprint Framing (ถอยกล้อง + เปิด FOV ตอนวิ่ง)")]
    [Tooltip("ระยะถอยกล้องเพิ่มขณะวิ่ง Sprint (เมตร)")]
    public float sprintDistanceBonus = 0.85f;
    [Tooltip("มุมมอง FOV พื้นฐานขณะเดินปกติ")]
    public float baseFov = 60f;
    [Tooltip("มุมมอง FOV ที่เปิดกว้างขึ้นขณะวิ่ง Sprint (องศา)")]
    public float sprintFovBonus = 5.5f;
    public float sprintFramingSpeed = 5.5f;

    [Header("Target Lock (Sekiro / Wukong Boss Framing)")]
    public float lockRotateSpeed = 8.2f;
    public float lockPitch = 10.5f;
    [Tooltip("Extra camera distance per metre between player and target so both stay cleanly framed.")]
    public float lockDistancePerMetre = 0.24f;

    [Header("Collision & Ground Clearance")]
    public float collisionRadius = 0.28f;
    public LayerMask collisionMask = ~0;
    public float zoomOutSpeed = 6.5f;

    [Header("Combat Camera Shake (แรงสั่นกล้องขณะต่อสู้)")]
    [SerializeField] private float shakeFrequency = 32f;
    [SerializeField] private float maxShakeOffset = 0.58f;
    [SerializeField] private float maxShakeRollDegrees = 3.4f;
    [SerializeField] private float maxDirectionalKickOffset = 0.34f;

    public static PlayerFollowCamera Active { get; private set; }

    public bool LookEnabled { get; set; } = true;

    public CameraMode Mode
    {
        get
        {
            if (!useActionCamera) return CameraMode.Legacy;
            return _lockTarget != null ? CameraMode.TargetLock : CameraMode.FreeLook;
        }
    }

    private Camera _camera;
    private Transform _lockTarget;
    private float _yaw, _pitch;
    private float _targetYaw, _targetPitch;
    private float _desiredZoomDistance;
    private float _smoothedZoomDistance;
    private float _currentDistance;
    private float _sprintBlend;
    private Vector3 _smoothPivot;
    private float _pivotVelX, _pivotVelY, _pivotVelZ;
    private bool _initialised;
    private bool _cursorLocked, _manualUnlock;
    private CameraMode _loggedMode = CameraMode.Legacy;
    private PlayerCapsule _boundCapsule;
    private PlayerCombat _boundCombat;
    private Transform _boundTarget;
    private float _characterWorldHeight = 1.75f;
    private readonly RaycastHit[] _hits = new RaycastHit[12];

    // ตัวแปรภายในสำหรับระบบสั่นกล้องแบบมีทิศทาง + FOV Punch + Action Camera Choreography (Wukong / Sekiro / Where Winds Meet)
    private float _shakeIntensity;
    private float _shakeDuration;
    private float _shakeRemaining;
    private float _shakeSeed;
    private Vector3 _shakeWorldDir;
    private float _fovPunchCurrent;
    private float _fovPunchVelocity;
    private Vector3 _lastAppliedShakeOffset;
    private float _bossLockZoomBonus;
    private float _combatStanceBlend;
    private float _combatHoldUntil;
    private float _actionDistTarget;
    private float _actionDistCurrent;
    private float _actionDistVel;
    private float _actionDistHoldUntil;
    private float _actionFovTarget;
    private float _actionFovCurrent;
    private float _actionFovVel;
    private float _actionFovHoldUntil;
    private float _actionLateralTarget;
    private float _actionLateralCurrent;
    private float _actionLateralVel;
    private float _actionLateralHoldUntil;
    private float _actionRollTarget;
    private float _actionRollCurrent;
    private float _actionRollVel;
    private float _actionRollHoldUntil;
    private float _dodgeBlend;

    // Hybrid Ultimate Cutscene Director (Normal [X] = Wukong Side-Sweep / Empowered [X] = Wuthering Waves Close-Up)
    private bool _ultActive;
    private bool _ultEmpowered;
    private bool _ultIsMage;
    private bool _ultImpactTriggered;
    private bool _ultHasImpactFocus;
    private bool _ultAborting;
    private float _ultElapsed;
    private float _ultPhase1Dur;
    private float _ultPhase2Dur;
    private float _ultReturnDur;
    private float _ultImpactStartTime;
    private float _ultHeroBaseYaw;
    private float _ultSideSign = 1f;
    private float _ultAbortElapsed;
    private Vector3 _ultImpactFocus;
    private Vector3 _ultSavedCutPos;
    private Quaternion _ultSavedCutRot;
    private float _ultSavedCutFov;
    private float _ultImpactBlendStartTime;
    private Vector3 _ultImpactStartPos;
    private Quaternion _ultImpactStartRot;
    private float _ultImpactStartFov;
    private bool _ultCapturedImpactStart;

    public static bool IsUltimateCutsceneActive => Active != null && Active._ultActive;

    // ------------------------------------------------------------------ public API

    /// <summary>
    /// แจ้งกล้องเมื่อตัวละครเริ่มออกท่าโจมตี (Light 1/2/3, Heavy, Run/Jump) เพื่อทำจังหวะซูมดึงอารมณ์ + เหวี่ยงมุมกล้องสไตล์ Wukong / Sekiro
    /// </summary>
    public static void NotifyAttackChoreography(PlayerAttackKind kind, int comboStep, bool isMage)
    {
        if (Active != null)
            Active.ApplyAttackChoreography(kind, comboStep, isMage);
    }

    /// <summary>
    /// แจ้งกล้องเมื่อตัวละครร่ายสกิลใหญ่ ([Q] / [X]) เพื่อเปิดมุมมองกว้างโชว์พลัง AoE / ดาวตก / วงดาบอย่างอลังการ
    /// </summary>
    public static void NotifySkillChoreography(SkillSlotIndex slot, bool empowered, bool isMage)
    {
        if (Active != null)
            Active.ApplySkillChoreography(slot, empowered, isMage);
    }

    /// <summary>
    /// แจ้งกล้องเมื่อปัดป้องสำเร็จ (Perfect Parry สไตล์ Sekiro) เพื่อทำ Zoom-Snap คมกริบแล้วเด้งคืน
    /// </summary>
    public static void NotifyParrySnapActive()
    {
        if (Active != null)
            Active.ApplyParrySnap();
    }

    /// <summary>
    /// เริ่มคัตซีนสกิลอันติ [X] แบบ Hybrid (เฉพาะหน้าจอผู้เล่นคนกด ปลอดภัย 100% ใน Co-op 8 คน):
    ///   - ปกติ (Normal): สไตล์ Black Myth: Wukong โฉบข้างมุมเสยต่ำกระชับแล้วเหวี่ยงมุมกว้างตอนฟาด
    ///   - เกจเต็ม (Empowered): สไตล์ Wuthering Waves / Genshin ซูมหน้าฮีโร่ 3/4 มุมเสย + FOV แคบ แล้วเหวี่ยงรับแรงระเบิด
    /// </summary>
    public static void StartUltimateCutscene(
        bool empowered,
        bool isMage,
        Vector3 heroForward,
        Vector3 impactFocusPoint,
        bool hasImpactFocus)
    {
        if (Active != null)
            Active.BeginUltimateCutscene(empowered, isMage, heroForward, impactFocusPoint, hasImpactFocus);
    }

    public static void NotifyUltimateCutsceneImpact(Vector3 impactWorldPos)
    {
        if (Active != null)
            Active.TriggerUltimateCutsceneImpact(impactWorldPos);
    }

    public static void CancelUltimateCutscene()
    {
        if (Active != null)
            Active.AbortUltimateCutscene();
    }

    private void BeginUltimateCutscene(
        bool empowered,
        bool isMage,
        Vector3 heroForward,
        Vector3 impactFocusPoint,
        bool hasImpactFocus)
    {
        GameUserSettings.EnsureLoaded();
        if (!GameUserSettings.UltimateCutsceneEnabled || !useActionCamera || target == null)
            return;

        Vector3 flatFwd = new Vector3(heroForward.x, 0f, heroForward.z);
        if (flatFwd.sqrMagnitude < 0.001f)
            flatFwd = new Vector3(target.forward.x, 0f, target.forward.z);
        if (flatFwd.sqrMagnitude < 0.001f)
            flatFwd = Vector3.forward;
        flatFwd.Normalize();

        _ultActive = true;
        _ultAborting = false;
        _ultAbortElapsed = 0f;
        _ultEmpowered = empowered;
        _ultIsMage = isMage;
        _ultElapsed = 0f;
        _ultImpactTriggered = false;
        _ultCapturedImpactStart = false;
        _ultHeroBaseYaw = Mathf.Atan2(flatFwd.x, flatFwd.z) * Mathf.Rad2Deg;
        _ultImpactFocus = impactFocusPoint;
        _ultHasImpactFocus = hasImpactFocus;

        // เลือกฝั่งโฉบกล้องตามฝั่งที่โล่งกว่า (ตรวจ SphereCast ซ้าย/ขวา เพื่อไม่ให้หันเข้ากำแพง!)
        Vector3 probeOrigin = target.position + Vector3.up * Mathf.Clamp(_characterWorldHeight * 0.78f, 0.96f, 1.50f);
        float probeYawR = _ultHeroBaseYaw + (empowered ? 156f : 65f);
        float probeYawL = _ultHeroBaseYaw - (empowered ? 156f : 65f);
        Vector3 dirR = Quaternion.Euler(0f, probeYawR, 0f) * Vector3.back;
        Vector3 dirL = Quaternion.Euler(0f, probeYawL, 0f) * Vector3.back;
        float clearR = ResolveDistance(probeOrigin, dirR, empowered ? 2.4f : 3.4f);
        float clearL = ResolveDistance(probeOrigin, dirL, empowered ? 2.4f : 3.4f);
        _ultSideSign = (clearL > clearR + 0.35f) ? -1f : 1f;

        if (empowered)
        {
            _ultPhase1Dur = isMage ? 0.56f : 0.58f;
            _ultPhase2Dur = isMage ? 0.42f : 0.38f;
            _ultReturnDur = 0.34f;
        }
        else
        {
            _ultPhase1Dur = isMage ? 0.42f : 0.46f;
            _ultPhase2Dur = isMage ? 0.34f : 0.30f;
            _ultReturnDur = 0.26f;
        }
        _ultImpactStartTime = _ultPhase1Dur;
        _ultSavedCutPos = transform.position;
        _ultSavedCutRot = transform.rotation;
        _ultSavedCutFov = _camera != null ? _camera.fieldOfView : baseFov;
        _combatHoldUntil = Mathf.Max(_combatHoldUntil, Time.time + 5.0f);
    }

    private void TriggerUltimateCutsceneImpact(Vector3 impactWorldPos)
    {
        if (!_ultActive || _ultAborting) return;
        _ultImpactFocus = impactWorldPos;
        _ultHasImpactFocus = true;

        // หากกำลังอยู่ใน Phase 3 (Return) แล้ว ให้ข้ามการย้อนกลับเข้า Phase 2 เพื่อกันกล้องกระชาก (เช่น อุกกาบาต Elara ตกช้า)
        if (_ultElapsed >= _ultImpactStartTime + _ultPhase2Dur)
            return;

        if (!_ultImpactTriggered)
        {
            _ultImpactTriggered = true;
            // ถ้าจังหวะฟาดจริงมาถึงก่อนหรือหลังเล็กน้อย ให้ซิงก์ช่วง Impact Climax ตรงเป๊ะ!
            _ultImpactStartTime = Mathf.Max(_ultElapsed, _ultEmpowered ? 0.34f : 0.24f);
            _ultCapturedImpactStart = false;
        }
    }

    private void AbortUltimateCutscene()
    {
        if (!_ultActive) return;
        if (!_ultAborting)
        {
            _ultAborting = true;
            _ultAbortElapsed = 0f;
            _ultSavedCutPos = transform.position;
            _ultSavedCutRot = transform.rotation;
            _ultSavedCutFov = _camera != null ? _camera.fieldOfView : baseFov;
        }
    }

    public void ApplyAttackChoreography(PlayerAttackKind kind, int comboStep, bool isMage)
    {
        _combatHoldUntil = Mathf.Max(_combatHoldUntil, Time.time + 4.2f);
        GameUserSettings.EnsureLoaded();
        float fxScale = Mathf.Clamp(GameUserSettings.CameraShakeStrength, 0.25f, 1.4f);

        bool isHeavy = kind == PlayerAttackKind.HeavyCombo ||
                       kind == PlayerAttackKind.RunHeavyAttack ||
                       kind == PlayerAttackKind.JumpHeavyAttack ||
                       kind == PlayerAttackKind.RunJumpHeavyAttack;

        if (isHeavy)
        {
            // โจมตีหนัก: ซูมเก็บแรงช่วงง้าง -> ขยายจังหวะทุบ/ระเบิด
            SetActionCameraAccent(
                distOffset: isMage ? -0.22f : -0.45f,
                fovOffset: (isMage ? -2.8f : -4.2f) * fxScale,
                lateralOffset: 0.12f,
                rollDeg: (isMage ? 0.8f : 1.7f) * fxScale,
                holdSeconds: isMage ? 0.34f : 0.48f);
        }
        else if (comboStep >= 3)
        {
            // คอมโบฮิต 3 ปิดฉาก: เปิดจังหวะ Heroic Push-Out เพื่อชูท่าใหญ่/AoE สองมือ
            SetActionCameraAccent(
                distOffset: isMage ? 0.38f : 0.42f,
                fovOffset: (isMage ? 4.2f : 4.8f) * fxScale,
                lateralOffset: 0.08f,
                rollDeg: (isMage ? 0f : -1.8f) * fxScale,
                holdSeconds: 0.36f);
        }
        else if (comboStep == 2)
        {
            // คอมโบฮิต 2: เอนจังหวะตามมือขวา/ฟันสวน
            SetActionCameraAccent(
                distOffset: isMage ? -0.10f : -0.22f,
                fovOffset: (isMage ? -1.4f : -2.0f) * fxScale,
                lateralOffset: isMage ? 0.15f : 0.18f,
                rollDeg: (isMage ? 0.65f : 1.25f) * fxScale,
                holdSeconds: 0.24f);
        }
        else
        {
            // คอมโบฮิต 1: เอนรับมือซ้าย/ฟันเปิดจังหวะ
            SetActionCameraAccent(
                distOffset: isMage ? -0.08f : -0.20f,
                fovOffset: (isMage ? -1.2f : -1.8f) * fxScale,
                lateralOffset: isMage ? -0.14f : -0.12f,
                rollDeg: (isMage ? -0.65f : -1.15f) * fxScale,
                holdSeconds: 0.22f);
        }
    }

    public void ApplySkillChoreography(SkillSlotIndex slot, bool empowered, bool isMage)
    {
        _combatHoldUntil = Mathf.Max(_combatHoldUntil, Time.time + 5.0f);
        GameUserSettings.EnsureLoaded();
        float fxScale = Mathf.Clamp(GameUserSettings.CameraShakeStrength, 0.25f, 1.4f);

        if (slot == SkillSlotIndex.Skill1)
        {
            // [Q] Crimson Cyclone / Astral Nova: ถอยเปิดมุมกว้างเห็นเอฟเฟกต์รอบตัว 360 องศา
            float dist = (empowered ? 1.15f : 0.90f);
            float fov = (empowered ? 7.2f : 5.5f) * fxScale;
            SetActionCameraAccent(dist, fov, 0f, 0f, holdSeconds: isMage ? 0.52f : 0.78f);
        }
        else if (slot == SkillSlotIndex.Skill3)
        {
            // [Z] Solar Bastion / Astral Blink: ดึงมุมกล้องฉับไวคล่องตัว (ไม่แย่งซีน)
            float dist = isMage ? 0.85f : 0.55f;
            float fov = (empowered ? 4.8f : 3.2f) * fxScale;
            SetActionCameraAccent(dist, fov, 0f, 0f, holdSeconds: 0.36f);
        }
        else
        {
            // [X] Sovereign Breaker / Arcane Comet (Combo Cataclysm!): มุมกล้อง Cinematic กว้างพิเศษโชว์ท่าไม้ตาย!
            float dist = empowered ? 1.45f : 1.15f;
            float fov = (empowered ? 8.5f : 6.5f) * fxScale;
            SetActionCameraAccent(dist, fov, 0.18f, (empowered ? -1.4f : -0.9f) * fxScale, holdSeconds: isMage ? 0.68f : 0.92f);
        }
    }

    public void ApplyParrySnap()
    {
        _combatHoldUntil = Mathf.Max(_combatHoldUntil, Time.time + 4.5f);
        GameUserSettings.EnsureLoaded();
        float fxScale = Mathf.Clamp(GameUserSettings.CameraShakeStrength, 0.25f, 1.4f);
        // Sekiro Perfect Parry Snap: ดึงซูมเข้าคมกริบแล้วดีดคืนอย่างเร้าใจ!
        SetActionCameraAccent(-0.55f, -5.2f * fxScale, 0.14f, 1.9f * fxScale, holdSeconds: 0.16f);
    }

    private void SetActionCameraAccent(float distOffset, float fovOffset, float lateralOffset, float rollDeg, float holdSeconds)
    {
        float now = Time.time;
        _actionDistTarget = Mathf.Clamp(distOffset, -0.85f, 1.65f);
        _actionDistHoldUntil = now + holdSeconds;

        _actionFovTarget = Mathf.Clamp(fovOffset, -7f, 10f);
        _actionFovHoldUntil = now + holdSeconds;

        _actionLateralTarget = Mathf.Clamp(lateralOffset, -0.35f, 0.35f);
        _actionLateralHoldUntil = now + holdSeconds;

        _actionRollTarget = Mathf.Clamp(rollDeg, -2.4f, 2.4f);
        _actionRollHoldUntil = now + holdSeconds;
    }

    /// <summary>
    /// สั่งสั่นกล้องบนกล้องที่ใช้งานอยู่ปัจจุบัน (ใช้เรียกจากระบบต่อสู้, Parry หรือบอส)
    /// </summary>
    public static void ShakeActive(float intensity, float duration)
    {
        if (Active != null)
            Active.TriggerShake(intensity, duration);
    }

    /// <summary>
    /// สั่งสั่นกล้องแบบมีทิศทาง (Directional Impact Kick + Perlin Jitter + FOV Punch)
    /// คุมเพดานความแรงสูงสุดที่ 1.0 เพื่อไม่ให้ตีโดนหลายตัวพร้อมกันแล้วสั่นทวีคูณ
    /// </summary>
    public static void ShakeActiveDirectional(Vector3 worldImpulseDir, float intensity, float duration, float fovPunchDegrees = 0f)
    {
        if (Active != null)
            Active.TriggerDirectionalShake(worldImpulseDir, intensity, duration, fovPunchDegrees);
    }

    /// <summary>
    /// สั่งสั่นกล้องด้วยความแรงและระยะเวลาที่กำหนด พร้อมลดทอนความแรงลงอย่างนุ่มนวล
    /// </summary>
    public void TriggerShake(float intensity, float duration)
    {
        TriggerDirectionalShake(Vector3.zero, intensity, duration, 0f);
    }

    public void TriggerDirectionalShake(Vector3 worldImpulseDir, float intensity, float duration, float fovPunchDegrees = 0f)
    {
        GameUserSettings.EnsureLoaded();
        float userScale = GameUserSettings.CameraShakeStrength;
        if (userScale <= 0.001f) return;

        intensity = Mathf.Clamp01(intensity * userScale);
        if (intensity <= 0f || duration <= 0f) return;

        float currentEffective = _shakeRemaining > 0f && _shakeDuration > 0.001f
            ? _shakeIntensity * (_shakeRemaining / _shakeDuration)
            : 0f;

        if (intensity >= currentEffective)
        {
            _shakeIntensity = Mathf.Clamp01(intensity);
            _shakeDuration = Mathf.Max(0.04f, duration);
            _shakeRemaining = _shakeDuration;
            _shakeSeed = Random.Range(0f, 999f);
            _shakeWorldDir = worldImpulseDir.sqrMagnitude > 0.001f ? worldImpulseDir.normalized : Vector3.zero;
        }
        else
        {
            // กันการสั่นคูณซ้ำเมื่อโดนหลายเป้าพร้อมกัน: แค่ต่ออายุแรงสั่นเล็กน้อยโดยไม่เพิ่มเพดานเกิน 1.0
            _shakeIntensity = Mathf.Clamp01(Mathf.Max(_shakeIntensity, intensity));
            _shakeRemaining = Mathf.Max(_shakeRemaining, duration * 0.65f);
        }

        if (Mathf.Abs(fovPunchDegrees) > 0.05f)
        {
            float scaledPunch = Mathf.Clamp(fovPunchDegrees * userScale, -8f, 8f);
            if (Mathf.Abs(scaledPunch) > Mathf.Abs(_fovPunchCurrent))
                _fovPunchCurrent = scaledPunch;
        }
    }

    /// <summary>ซิงก์ค่าตั้งค่ากล้องจาก GameUserSettings (ความไวเมาส์, Invert Y, FOV, Hold RMB)</summary>
    public void ApplyUserSettings()
    {
        GameUserSettings.EnsureLoaded();
        mouseSensitivity = GameUserSettings.DefaultMouseSensitivity * GameUserSettings.MouseSensitivityMultiplier;
        invertY = GameUserSettings.InvertCameraY;
        baseFov = GameUserSettings.CameraFov;
        holdRightMouseToLook = GameUserSettings.HoldRightMouseToLook;
    }

    /// <summary>Enter (non-null) or leave (null) Target-Lock mode.</summary>
    public void SetLockTarget(Transform lockTarget)
    {
        _lockTarget = lockTarget;
        if (_lockTarget == null)
        {
            _targetYaw = _yaw;
            _targetPitch = Mathf.Clamp(_pitch, minPitch, maxPitch);
        }
        LogModeIfChanged();
    }

    // ------------------------------------------------------------------ unity

    private void Awake()
    {
        _camera = GetComponent<Camera>();
    }

    private void OnEnable()
    {
        Active = this;
        if (_camera == null) _camera = GetComponent<Camera>();
        ApplyUserSettings();
    }

    private void OnDisable()
    {
        if (Active == this) Active = null;
        if (_lastAppliedShakeOffset != Vector3.zero)
        {
            transform.position -= _lastAppliedShakeOffset;
            _lastAppliedShakeOffset = Vector3.zero;
        }
        _shakeRemaining = 0f;
        _ultActive = false;
        _ultAborting = false;
        ReleaseCursor();
        UnbindCapsule();
    }

    private void LateUpdate()
    {
        if (target == null)
        {
            _ultActive = false;
            _ultAborting = false;
            ReleaseCursor();
            return;
        }

        // ล้างค่าเยื้องจากแรงสั่นเฟรมก่อนออกก่อนคำนวณตำแหน่งกล้องใหม่ (ป้องกันกล้องไหล)
        if (_lastAppliedShakeOffset != Vector3.zero)
        {
            transform.position -= _lastAppliedShakeOffset;
            _lastAppliedShakeOffset = Vector3.zero;
        }

        if (!useActionCamera)
        {
            ReleaseCursor();
            UnbindCapsule();
            LegacyUpdate();
            ApplyCameraShake(Time.unscaledDeltaTime);
            return;
        }

        BindCapsule();
        UpdateCursor();
        ActionUpdate();
        ApplyCameraShake(Time.unscaledDeltaTime);
        LogModeIfChanged();
    }

    /// <summary>
    /// ประมวลผลแรงสั่นของกล้องแบบ Directional Kick + Perlin Noise + FOV Punch (ลดแรงตามเวลาจริง unscaledDeltaTime)
    /// </summary>
    private void ApplyCameraShake(float dt)
    {
        // คืนค่า FOV Punch กลับ 0 อย่างนุ่มนวล
        if (Mathf.Abs(_fovPunchCurrent) > 0.01f)
        {
            _fovPunchCurrent = Mathf.SmoothDamp(_fovPunchCurrent, 0f, ref _fovPunchVelocity, 0.09f, Mathf.Infinity, Mathf.Max(0.0001f, dt));
        }
        else
        {
            _fovPunchCurrent = 0f;
            _fovPunchVelocity = 0f;
        }

        if (_shakeRemaining <= 0f || _shakeDuration <= 0.001f) return;

        _shakeRemaining = Mathf.Max(0f, _shakeRemaining - dt);
        float progress = _shakeRemaining / _shakeDuration; // 1 -> 0
        float damper = progress * progress;
        float strength = _shakeIntensity * damper;

        float t = Time.unscaledTime * shakeFrequency + _shakeSeed;
        float nx = (Mathf.PerlinNoise(t, 0.37f) - 0.5f) * 2f;
        float ny = (Mathf.PerlinNoise(0.73f, t) - 0.5f) * 2f;
        float nz = (Mathf.PerlinNoise(t * 0.7f, t * 0.7f) - 0.5f) * 2f;

        Vector3 offsetLocal = new Vector3(nx, ny, 0f) * (strength * maxShakeOffset);
        Vector3 worldOffset = transform.rotation * offsetLocal;

        // เพิ่มแรงกระแทกตามทิศทางการฟัน/ทุบในช่วงต้นของการชน (Snap Kick)
        if (_shakeWorldDir.sqrMagnitude > 0.001f)
        {
            float kickWeight = Mathf.Pow(progress, 3f);
            worldOffset += _shakeWorldDir * (_shakeIntensity * kickWeight * maxDirectionalKickOffset);
        }

        transform.position += worldOffset;
        _lastAppliedShakeOffset = worldOffset;

        float roll = nz * strength * maxShakeRollDegrees;
        transform.rotation = transform.rotation * Quaternion.Euler(0f, 0f, roll);
    }

    // ------------------------------------------------------------------ legacy

    private void LegacyUpdate()
    {
        Vector3 wanted = target.position + offset;
        transform.position = Vector3.Lerp(transform.position, wanted, 1f - Mathf.Exp(-smoothing * Time.deltaTime));
        transform.LookAt(target.position + Vector3.up);
    }

    // ------------------------------------------------------------------ Wukong / Where Winds Meet / Sekiro action camera

    private void ActionUpdate()
    {
        float dt = Time.deltaTime;
        if (dt <= 0.00001f) return;

        bool combatValid = _boundCombat != null && _boundCombat.IsSpawned;
        bool isMage = combatValid && _boundCombat.IsMageCaster;
        bool inActiveCombat = _lockTarget != null
            || Time.time < _combatHoldUntil
            || (combatValid && (_boundCombat.IsAttackLocked || _boundCombat.IsSkillCasting || _boundCombat.IsBlocking || _boundCombat.IsInCombat));

        float combatTarget = inActiveCombat ? 1f : 0f;
        _combatStanceBlend = Mathf.Lerp(_combatStanceBlend, combatTarget, 1f - Mathf.Exp(-combatStanceBlendSpeed * dt));

        // อัปเดตจังหวะ Action Camera Choreography (ซูมเก็บแรง / เปิดมุมกว้างตอนปิดคอมโบหรือสกิล / เอนรับแรงเหวี่ยง)
        float now = Time.time;
        float distTargetNow = now < _actionDistHoldUntil ? _actionDistTarget : 0f;
        float fovTargetNow = now < _actionFovHoldUntil ? _actionFovTarget : 0f;
        float latTargetNow = now < _actionLateralHoldUntil ? _actionLateralTarget : 0f;
        float rollTargetNow = now < _actionRollHoldUntil ? _actionRollTarget : 0f;

        _actionDistCurrent = Mathf.SmoothDamp(_actionDistCurrent, distTargetNow, ref _actionDistVel, now < _actionDistHoldUntil ? 0.08f : 0.22f, Mathf.Infinity, dt);
        _actionFovCurrent = Mathf.SmoothDamp(_actionFovCurrent, fovTargetNow, ref _actionFovVel, now < _actionFovHoldUntil ? 0.07f : 0.20f, Mathf.Infinity, dt);
        _actionLateralCurrent = Mathf.SmoothDamp(_actionLateralCurrent, latTargetNow, ref _actionLateralVel, now < _actionLateralHoldUntil ? 0.09f : 0.22f, Mathf.Infinity, dt);
        _actionRollCurrent = Mathf.SmoothDamp(_actionRollCurrent, rollTargetNow, ref _actionRollVel, now < _actionRollHoldUntil ? 0.07f : 0.18f, Mathf.Infinity, dt);

        // เอฟเฟกต์ความยืดหยุ่นขณะกลิ้งหลบ (Dodge Roll) สไตล์ Wukong / Where Winds Meet
        bool isDodgingNow = _boundCapsule != null && _boundCapsule.IsDashing;
        _dodgeBlend = Mathf.Lerp(_dodgeBlend, isDodgingNow ? 1f : 0f, 1f - Mathf.Exp(-(isDodgingNow ? 14f : 7f) * dt));

        // ปรับความสูงจุดศูนย์กลางกล้องตามส่วนสูงจริงของตัวละคร (Aurelia ~1.37m / Elara ~0.98m) และลดต่ำลงเล็กน้อยตอนสู้ให้ดู Heroic
        float smartPivotHeight = Mathf.Clamp(_characterWorldHeight * 0.78f, 0.96f, pivotHeight);
        float dynamicPivotHeight = smartPivotHeight - (combatPivotDip * _combatStanceBlend);
        Vector3 rawPivot = target.position + Vector3.up * dynamicPivotHeight;

        if (!_initialised)
        {
            _yaw = _targetYaw = target.eulerAngles.y;
            _pitch = _targetPitch = Mathf.Clamp(defaultPitch, minPitch, maxPitch);
            _smoothPivot = rawPivot;
            _desiredZoomDistance = Mathf.Clamp(distance, minDistance, maxDistance);
            _smoothedZoomDistance = _desiredZoomDistance;
            _currentDistance = _desiredZoomDistance;
            _sprintBlend = 0f;
            _initialised = true;
            Debug.Log($"[ActionCamera] Initialised Wukong/Sekiro action camera (charH={_characterWorldHeight:F2}m, pivot={smartPivotHeight:F2}m).");
        }

        // หากตัวละครวาร์ป (ระยะ > 6 เมตร หรือเพิ่งวาร์ปในเฟรมนี้) ให้ย้ายจุดหมุนกล้องตามทันทีไม่บินทะลุภูเขาหรือดึงช้า
        bool recentlyTeleported = PlayerCapsule.Local != null && (Time.unscaledTime - PlayerCapsule.Local.LastTeleportAppliedTime < 0.2f);
        if (recentlyTeleported || (rawPivot - _smoothPivot).sqrMagnitude > 6f * 6f)
        {
            _smoothPivot = rawPivot;
            _pivotVelX = _pivotVelY = _pivotVelZ = 0f;
            _currentDistance = _smoothedZoomDistance;
            if (_ultActive)
            {
                _ultActive = false;
                _ultAborting = false;
                UltimateCutsceneOverlayUI.Cancel();
            }
        }

        // แยกความนุ่มนวลแกนราบ (ยืดหยุ่นตอนแดชให้ดูพุ่งไว) กับแกนตั้ง (ลดแรงกระแทกตอนขึ้นเนิน/กระโดด)
        float effectiveHorizSmooth = pivotSmoothTime * (1f + _dodgeBlend * 0.85f);
        float sx = Mathf.SmoothDamp(_smoothPivot.x, rawPivot.x, ref _pivotVelX, effectiveHorizSmooth);
        float sy = Mathf.SmoothDamp(_smoothPivot.y, rawPivot.y, ref _pivotVelY, verticalSmoothTime);
        float sz = Mathf.SmoothDamp(_smoothPivot.z, rawPivot.z, ref _pivotVelZ, effectiveHorizSmooth);
        _smoothPivot = new Vector3(sx, sy, sz);

        // ซูมเข้า-ออกด้วยลูกกลิ้งเมาส์ (Scroll Wheel) เมื่อไม่ได้เปิดหน้าต่าง UI
        var mouse = Mouse.current;
        if (mouse != null && LookEnabled && !GameplayInput.IsBlocked)
        {
            float scrollY = mouse.scroll.ReadValue().y;
            if (Mathf.Abs(scrollY) > 0.01f)
            {
                float step = Mathf.Sign(scrollY) * scrollZoomSpeed;
                _desiredZoomDistance = Mathf.Clamp(_desiredZoomDistance - step, minDistance, maxDistance);
            }
        }
        _smoothedZoomDistance = Mathf.Lerp(_smoothedZoomDistance, _desiredZoomDistance, 1f - Mathf.Exp(-zoomSmoothSpeed * dt));

        // ตรวจจับการวิ่ง Sprint เพื่อถอยกล้องและเปิด FOV กว้างขึ้นอย่างนุ่มนวลสไตล์ Where Winds Meet
        bool isSprintingNow = _boundCapsule != null
            && _boundCapsule.IsSprinting
            && _boundCapsule.NetworkMove.sqrMagnitude > 0.01f
            && _lockTarget == null;
        float sprintTarget = isSprintingNow ? 1f : 0f;
        _sprintBlend = Mathf.Lerp(_sprintBlend, sprintTarget, 1f - Mathf.Exp(-sprintFramingSpeed * dt));

        float gameplayFov = baseFov;
        if (_camera != null)
        {
            // FOV ไดนามิก: วิ่ง Sprint (+5.5°) + กลิ้งหลบ (+2.8°) + จังหวะฟัน/สกิล/Parry + แรงกระแทก Hit Impact
            float combatBaseFovOffset = -1.5f * _combatStanceBlend * (1f - _sprintBlend);
            gameplayFov = Mathf.Clamp(
                baseFov + combatBaseFovOffset + sprintFovBonus * _sprintBlend + 2.8f * _dodgeBlend + _actionFovCurrent + _fovPunchCurrent,
                42f, 96f);
            if (!_ultActive)
                _camera.fieldOfView = Mathf.Lerp(_camera.fieldOfView, gameplayFov, 1f - Mathf.Exp(-14f * dt));
        }

        float bossZoomTarget = 0f;
        float lockedBossHeight = 0f;
        if (_lockTarget != null)
        {
            EnemyNPC lockedEnemy = _lockTarget.GetComponentInParent<EnemyNPC>();
            if (lockedEnemy != null && lockedEnemy.IsSpawned && lockedEnemy.Object != null && lockedEnemy.Object.IsValid && lockedEnemy.IsBoss)
            {
                var br = lockedEnemy.GetComponent<MonsterAnimatorBridge>();
                lockedBossHeight = (br != null && br.Config != null) ? br.Config.targetWorldHeight : 3.5f;
                // บอสยักษ์ (4.2m–5.2m) ถอยมุมกล้องอัตโนมัติพร้อมปรับมุมเงยให้เห็นท่าง้างโจมตีจากด้านบนครบถ้วน
                bossZoomTarget = Mathf.Clamp((lockedBossHeight - 2.2f) * 1.05f, 1.2f, 3.2f);
            }
        }
        _bossLockZoomBonus = Mathf.Lerp(_bossLockZoomBonus, bossZoomTarget, 1f - Mathf.Exp(-6.0f * dt));

        // ดึงระยะกล้องให้กระชับขึ้นขณะต่อสู้ (ชูอาวุธและจังหวะปะทะสไตล์ Wukong / Sekiro) + บวกระยะ Choreography สกิล/คอมโบ
        float combatPullIn = (isMage ? mageCombatPullIn : meleeCombatPullIn) * _combatStanceBlend * (1f - _sprintBlend);
        float desiredDistance = Mathf.Clamp(
            _smoothedZoomDistance - combatPullIn + sprintDistanceBonus * _sprintBlend + 0.35f * _dodgeBlend + _bossLockZoomBonus + _actionDistCurrent,
            minDistance - 0.45f,
            maxDistance + 3.4f);

        if (_lockTarget != null)
        {
            Vector3 toTarget = _lockTarget.position - rawPivot;
            Vector3 flat = new Vector3(toTarget.x, 0f, toTarget.z);
            float t = 1f - Mathf.Exp(-lockRotateSpeed * dt);

            if (flat.sqrMagnitude > 0.01f)
            {
                float wantedYaw = Mathf.Atan2(flat.x, flat.z) * Mathf.Rad2Deg;
                _yaw = Mathf.LerpAngle(_yaw, wantedYaw, t);
                _targetYaw = _yaw;
            }
            // ล็อกเป้ามอนทั่วไปใช้มุมต่ำ Heroic (10.5°) ส่วนบอสตัวสูงลดมุมก้มลงเหลือ 4°–6° เพื่อเงยรับความยิ่งใหญ่ของบอส!
            float wantedLockPitch = lockedBossHeight > 2.8f
                ? Mathf.Clamp(lockPitch - (lockedBossHeight - 2.6f) * 2.4f, 3.5f, lockPitch)
                : lockPitch;
            _pitch = Mathf.Lerp(_pitch, wantedLockPitch, t);
            _targetPitch = _pitch;
            desiredDistance = Mathf.Clamp(
                (_smoothedZoomDistance - combatPullIn * 0.7f) + toTarget.magnitude * lockDistancePerMetre + _bossLockZoomBonus + _actionDistCurrent,
                minDistance - 0.35f,
                maxDistance + 3.4f);
        }
        else
        {
            if (_cursorLocked && LookEnabled && !GameplayInput.IsBlocked && mouse != null && (!holdRightMouseToLook || mouse.rightButton.isPressed))
            {
                Vector2 delta = mouse.delta.ReadValue();
                _targetYaw += delta.x * mouseSensitivity;
                _targetPitch += (invertY ? delta.y : -delta.y) * mouseSensitivity;
                _targetPitch = Mathf.Clamp(_targetPitch, minPitch, maxPitch);
            }

            float rotT = 1f - Mathf.Exp(-rotationSmoothSpeed * dt);
            _yaw = Mathf.LerpAngle(_yaw, _targetYaw, rotT);
            _pitch = Mathf.Lerp(_pitch, _targetPitch, rotT);
        }

        Quaternion rot = Quaternion.Euler(_pitch, _yaw, 0f);
        Vector3 right = rot * Vector3.right;
        Vector3 back = rot * Vector3.back;

        // เยื้องไหล่ขวาแบบไดนามิก: สำรวจ (0.30m) -> ต่อสู้สไตล์ Wukong/Sekiro (0.56m) -> ล็อกเป้า (0.68m) + จังหวะเอนซ้ายขวาตอนร่าย/ฟัน
        float baseShoulder = _lockTarget != null
            ? lockShoulderOffset
            : Mathf.Lerp(shoulderOffset, combatShoulderOffset, _combatStanceBlend);
        float activeShoulder = baseShoulder + _actionLateralCurrent;

        // เมื่อเงยกล้องต่ำกว่าแนวระนาบ ให้ยกจุดหมุนขึ้นเล็กน้อยเพื่อให้เงยชมภูเขา/บอสได้ลื่นโดยกล้องไม่จมพื้นหญ้า
        float lowPitchLift = _pitch < 2f ? Mathf.InverseLerp(2f, minPitch, _pitch) * 0.18f : 0f;
        Vector3 basePivot = _smoothPivot + Vector3.up * lowPitchLift;
        float safeShoulder = activeShoulder;
        if (Mathf.Abs(activeShoulder) > 0.02f)
        {
            Vector3 shoulderDir = activeShoulder > 0f ? right : -right;
            float shoulderDist = ResolveDistance(basePivot, shoulderDir, Mathf.Abs(activeShoulder));
            safeShoulder = Mathf.Sign(activeShoulder) * Mathf.Min(Mathf.Abs(activeShoulder), shoulderDist);
        }
        Vector3 origin = basePivot + right * safeShoulder;

        float resolved = ResolveDistance(origin, back, desiredDistance);

        // ดึงเข้าทันทีเมื่อติดกำแพง/เนิน (กันทะลุ 100%) และค่อยๆ คืนระยะอย่างนุ่มนวลเมื่อโล่ง
        if (resolved < _currentDistance) _currentDistance = resolved;
        else _currentDistance = Mathf.Lerp(_currentDistance, resolved, 1f - Mathf.Exp(-zoomOutSpeed * dt));

        Vector3 position = origin + back * _currentDistance;
        transform.position = position;

        Quaternion finalRot;
        if (_lockTarget != null)
        {
            // จัดจุดโฟกัสให้ผู้เล่นอยู่ด้านซ้าย-ล่าง ศัตรู/บอสอยู่กลาง-ขวา ชัดเจนทุกท่าง้างโจมตี!
            Vector3 targetFocus = _lockTarget.position + Vector3.up * Mathf.Clamp(lockedBossHeight * 0.30f, 0.25f, 1.45f);
            Vector3 lookAt = Vector3.Lerp(_smoothPivot + right * (activeShoulder * 0.35f), targetFocus, 0.44f);
            Vector3 dir = lookAt - position;
            finalRot = dir.sqrMagnitude > 0.0001f ? Quaternion.LookRotation(dir, Vector3.up) : rot;
        }
        else
        {
            finalRot = rot;
        }

        // เติมมุมเอียง Dutch Roll นุ่มๆ เล็กน้อยตามทิศวงสวิงดาบ/สกิล (ไม่เวียนหัว คืนกลับ 0° อัตโนมัติ)
        if (Mathf.Abs(_actionRollCurrent) > 0.01f)
            finalRot = finalRot * Quaternion.Euler(0f, 0f, _actionRollCurrent);

        if (_ultActive)
        {
            ApplyUltimateCutsceneOverride(Time.unscaledDeltaTime, position, finalRot, gameplayFov);
            return;
        }

        transform.rotation = finalRot;
    }

    private void ApplyUltimateCutsceneOverride(float unscaledDt, Vector3 gameplayPos, Quaternion gameplayRot, float gameplayFov)
    {
        if (target == null)
        {
            _ultActive = false;
            transform.position = gameplayPos;
            transform.rotation = gameplayRot;
            return;
        }

        if (_ultAborting)
        {
            _ultAbortElapsed += Mathf.Max(0.0001f, unscaledDt);
            float t = Mathf.Clamp01(_ultAbortElapsed / 0.20f);
            float smooth = t * t * (3f - 2f * t);
            transform.position = Vector3.Lerp(_ultSavedCutPos, gameplayPos, smooth);
            transform.rotation = Quaternion.Slerp(_ultSavedCutRot, gameplayRot, smooth);
            if (_camera != null)
                _camera.fieldOfView = Mathf.Lerp(_ultSavedCutFov, gameplayFov, smooth);
            if (t >= 1f) _ultActive = false;
            return;
        }

        _ultElapsed += Mathf.Max(0.0001f, unscaledDt);

        // ติดตามการหมุนของตัวละครเบาๆ ระหว่างช่วง Wind-Up เพื่อให้ช็อตซูมหน้ายังหันเข้าหาใบหน้าจริงเสมอ
        Vector3 curFwd = new Vector3(target.forward.x, 0f, target.forward.z);
        if (curFwd.sqrMagnitude > 0.001f)
        {
            float liveHeroYaw = Mathf.Atan2(curFwd.x, curFwd.z) * Mathf.Rad2Deg;
            float trackRate = _ultElapsed < _ultImpactStartTime ? 6.5f : 2.5f;
            _ultHeroBaseYaw = Mathf.LerpAngle(_ultHeroBaseYaw, liveHeroYaw, 1f - Mathf.Exp(-trackRate * unscaledDt));
        }

        float impactEndTime = _ultImpactStartTime + _ultPhase2Dur;
        float totalEndTime = impactEndTime + _ultReturnDur;

        if (_ultElapsed >= totalEndTime)
        {
            _ultActive = false;
            transform.position = gameplayPos;
            transform.rotation = gameplayRot;
            if (_camera != null) _camera.fieldOfView = gameplayFov;
            return;
        }

        float charH = Mathf.Clamp(_characterWorldHeight, 1.05f, 2.10f);
        float faceHeight = _ultIsMage ? (charH * 0.78f) : (charH * 0.80f);
        float chestHeight = charH * 0.64f;

        Vector3 desiredCutPos;
        Quaternion desiredCutRot;
        float desiredCutFov;

        if (_ultElapsed < _ultImpactStartTime)
        {
            // PHASE 1: Empowered = Wuthering Waves / Genshin Hero Close-Up | Normal = Black Myth: Wukong Low Side-Sweep
            float p = Mathf.Clamp01(_ultElapsed / Mathf.Max(0.05f, _ultImpactStartTime));
            float ease = 1f - Mathf.Pow(1f - p, 3f);

            if (_ultEmpowered)
            {
                // กล้องอยู่ด้านหน้า-เฉียง 3/4 มุมเสยต่ำ + Dolly Push-In ซูมเข้าหาใบหน้าและอาวุธเรืองแสงอย่างดราม่า
                float yawOffset = Mathf.Lerp(148f, 174f, ease) * _ultSideSign;
                float cutYaw = _ultHeroBaseYaw + yawOffset;
                float cutPitch = Mathf.Lerp(-3.5f, -8.5f, ease);
                float cutDist = _ultIsMage ? Mathf.Lerp(1.92f, 1.44f, ease) : Mathf.Lerp(2.18f, 1.62f, ease);
                float cutRoll = -6.8f * _ultSideSign * Mathf.Lerp(0.60f, 1f, ease);
                desiredCutFov = Mathf.Lerp(49f, 37f, ease);

                Quaternion orbitRot = Quaternion.Euler(cutPitch, cutYaw, 0f);
                Vector3 orbitBack = orbitRot * Vector3.back;
                Vector3 orbitRight = orbitRot * Vector3.right;

                Vector3 facePivot = target.position + Vector3.up * faceHeight;
                // จัดองค์ประกอบ Rule of Thirds ให้หน้าตัวละครอยู่ซ้าย-กลาง เพื่อเปิดพื้นที่ด้านขวาให้ชื่อสกิลอันติ
                Vector3 framedPivot = facePivot + orbitRight * (0.24f * _ultSideSign);

                float safeDist = ResolveDistance(facePivot, orbitBack, cutDist);
                desiredCutPos = framedPivot + orbitBack * Mathf.Max(0.85f, safeDist);
                EnsureCutsceneGroundClearance(ref desiredCutPos, target.position.y + 0.35f);

                Vector3 lookDir = framedPivot - desiredCutPos;
                desiredCutRot = (lookDir.sqrMagnitude > 0.0001f ? Quaternion.LookRotation(lookDir, Vector3.up) : orbitRot)
                    * Quaternion.Euler(0f, 0f, cutRoll);
            }
            else
            {
                // Normal [X]: สไตล์ Wukong โฉบข้าง 52° -> 82° มุมเสยต่ำกระชับ เห็นท่าง้างดาบ/ร่ายเวทและทิศพุ่ง
                float yawOffset = Mathf.Lerp(50f, 82f, ease) * _ultSideSign;
                float cutYaw = _ultHeroBaseYaw + yawOffset;
                float cutPitch = Mathf.Lerp(-3.5f, 4.5f, ease);
                float cutDist = _ultIsMage ? Mathf.Lerp(2.95f, 3.35f, ease) : Mathf.Lerp(2.85f, 3.30f, ease);
                float cutRoll = -4.2f * _ultSideSign * (1f - p * 0.35f);
                desiredCutFov = Mathf.Lerp(54f, 49f, ease);

                Quaternion orbitRot = Quaternion.Euler(cutPitch, cutYaw, 0f);
                Vector3 orbitBack = orbitRot * Vector3.back;
                Vector3 pivot = target.position + Vector3.up * chestHeight;
                float safeDist = ResolveDistance(pivot, orbitBack, cutDist);
                desiredCutPos = pivot + orbitBack * Mathf.Max(1.10f, safeDist);
                EnsureCutsceneGroundClearance(ref desiredCutPos, target.position.y + 0.40f);

                Vector3 lookDir = (pivot + Vector3.up * 0.14f) - desiredCutPos;
                desiredCutRot = (lookDir.sqrMagnitude > 0.0001f ? Quaternion.LookRotation(lookDir, Vector3.up) : orbitRot)
                    * Quaternion.Euler(0f, 0f, cutRoll);
            }

            // เบลนด์เข้าเนียนมากในช่วง 0.12 วิแรก ไม่กระชากเฟรมแรก
            float enterBlend = Mathf.Clamp01(_ultElapsed / (_ultEmpowered ? 0.14f : 0.12f));
            float enterSmooth = enterBlend * enterBlend * (3f - 2f * enterBlend);
            Vector3 finalPos = Vector3.Lerp(gameplayPos, desiredCutPos, enterSmooth);
            Quaternion finalRot = Quaternion.Slerp(gameplayRot, desiredCutRot, enterSmooth);
            float finalFov = Mathf.Lerp(gameplayFov, desiredCutFov, enterSmooth);

            transform.position = finalPos;
            transform.rotation = finalRot;
            if (_camera != null) _camera.fieldOfView = finalFov;

            _ultSavedCutPos = finalPos;
            _ultSavedCutRot = finalRot;
            _ultSavedCutFov = finalFov;
            return;
        }

        // PHASE 2: Action Climax Wide Impact Angle (เหวี่ยงกลับมุมกว้างรับแรงฟาด/อุกกาบาตระเบิด!)
        if (!_ultCapturedImpactStart)
        {
            _ultCapturedImpactStart = true;
            _ultImpactBlendStartTime = _ultElapsed;
            _ultImpactStartPos = _ultSavedCutPos;
            _ultImpactStartRot = _ultSavedCutRot;
            _ultImpactStartFov = _ultSavedCutFov;
        }

        float p2 = Mathf.Clamp01((_ultElapsed - _ultImpactStartTime) / Mathf.Max(0.05f, _ultPhase2Dur));
        float ease2 = 1f - Mathf.Pow(1f - p2, 3f);

        float climaxYaw = _ultHeroBaseYaw - (26f * _ultSideSign);
        float climaxPitch = _ultEmpowered ? 21.0f : 16.5f;
        float shockBounce = _ultEmpowered ? Mathf.Sin(Mathf.Clamp01(p2 * 2.2f) * Mathf.PI) * 0.42f : 0f;
        float climaxDist = (_ultEmpowered ? (_ultIsMage ? 6.2f : 5.8f) : (_ultIsMage ? 5.3f : 5.0f)) + shockBounce;
        float climaxFov = _ultEmpowered ? Mathf.Lerp(75f, 64f, p2) : Mathf.Lerp(68f, 62f, p2);
        float climaxRoll = (_ultEmpowered ? 3.8f : 2.2f) * _ultSideSign * (1f - p2);

        Vector3 heroAnchor = target.position + Vector3.up * chestHeight;
        Vector3 climaxFocus = _ultHasImpactFocus
            ? Vector3.Lerp(heroAnchor, _ultImpactFocus + Vector3.up * 0.75f, _ultIsMage ? 0.52f : 0.42f)
            : heroAnchor + Quaternion.Euler(0f, _ultHeroBaseYaw, 0f) * Vector3.forward * 1.4f;

        Quaternion climaxOrbit = Quaternion.Euler(climaxPitch, climaxYaw, 0f);
        Vector3 climaxBack = climaxOrbit * Vector3.back;
        float safeClimaxDist = ResolveDistance(climaxFocus, climaxBack, climaxDist);
        Vector3 climaxPos = climaxFocus + climaxBack * Mathf.Max(1.65f, safeClimaxDist);
        EnsureCutsceneGroundClearance(ref climaxPos, target.position.y + 0.65f);

        Vector3 climaxDir = climaxFocus - climaxPos;
        Quaternion climaxRot = (climaxDir.sqrMagnitude > 0.0001f ? Quaternion.LookRotation(climaxDir, Vector3.up) : climaxOrbit)
            * Quaternion.Euler(0f, 0f, climaxRoll);

        // เหวี่ยงจากช็อตโคลสอัพไปช็อตมุมกว้างแบบคมเร็ว (0.14 วิ) สไตล์อนิเมะแอ็กชัน
        float whipT = Mathf.Clamp01((_ultElapsed - _ultImpactBlendStartTime) / 0.14f);
        float whipSmooth = 1f - Mathf.Pow(1f - whipT, 3f);
        Vector3 phase2Pos = Vector3.Lerp(_ultImpactStartPos, climaxPos, whipSmooth);
        Quaternion phase2Rot = Quaternion.Slerp(_ultImpactStartRot, climaxRot, whipSmooth);
        float phase2Fov = Mathf.Lerp(_ultImpactStartFov, climaxFov, whipSmooth);

        if (_ultElapsed < impactEndTime)
        {
            transform.position = phase2Pos;
            transform.rotation = phase2Rot;
            if (_camera != null) _camera.fieldOfView = phase2Fov;
            _ultSavedCutPos = phase2Pos;
            _ultSavedCutRot = phase2Rot;
            _ultSavedCutFov = phase2Fov;
            return;
        }

        // PHASE 3: Seamless Return back to live gameplay camera (ไร้รอยต่อ 100%)
        float p3 = Mathf.Clamp01((_ultElapsed - impactEndTime) / Mathf.Max(0.05f, _ultReturnDur));
        float retSmooth = p3 * p3 * (3f - 2f * p3);
        Vector3 retPos = Vector3.Lerp(phase2Pos, gameplayPos, retSmooth);
        Quaternion retRot = Quaternion.Slerp(phase2Rot, gameplayRot, retSmooth);
        float retFov = Mathf.Lerp(phase2Fov, gameplayFov, retSmooth);
        transform.position = retPos;
        transform.rotation = retRot;
        if (_camera != null)
            _camera.fieldOfView = retFov;
        _ultSavedCutPos = retPos;
        _ultSavedCutRot = retRot;
        _ultSavedCutFov = retFov;
    }

    private void EnsureCutsceneGroundClearance(ref Vector3 camPos, float minY)
    {
        float groundY = SandboxWorldSpawner.SampleGroundY(camPos, minY - 0.35f);
        float floorLimit = Mathf.Max(minY, groundY + 0.35f);
        if (camPos.y < floorLimit)
            camPos.y = floorLimit;
    }

    private float ResolveDistance(Vector3 origin, Vector3 direction, float desired)
    {
        int count = Physics.SphereCastNonAlloc(origin, collisionRadius, direction, _hits, desired, collisionMask, QueryTriggerInteraction.Ignore);

        float closest = desired;
        for (int i = 0; i < count; i++)
        {
            var hit = _hits[i];
            if (hit.collider == null) continue;
            if (hit.distance <= 0f) continue;
            if (hit.collider.transform.IsChildOf(target)) continue;
            if (hit.collider.attachedRigidbody != null) continue;
            if (hit.collider.GetComponentInParent<EnemyNPC>() != null) continue;
            if (hit.collider.GetComponentInParent<PlayerCombat>() != null) continue;
            if (FishingEnvironment.Instance != null && FishingEnvironment.Instance.IsWaterCollider(hit.collider)) continue;
            if (hit.distance < closest) closest = hit.distance;
        }

        if (closest < desired) closest = Mathf.Max(closest - 0.06f, 0.45f);
        return closest;
    }

    // ------------------------------------------------------------------ cursor / movement frame

    private void UpdateCursor()
    {
        var kb = Keyboard.current;
        var mouse = Mouse.current;

        // ให้ปุ่ม [Esc] ควบคุมผ่าน GameSystemMenuUI (ซึ่งบล็อกอินพุตและปล่อยเมาส์อัตโนมัติผ่าน GameplayInput.IsBlocked)
        if (_manualUnlock && !GameplayInput.IsBlocked && mouse != null &&
            (mouse.leftButton.wasPressedThisFrame || mouse.rightButton.wasPressedThisFrame))
            _manualUnlock = false;

        bool altHeld = kb != null && (kb.leftAltKey.isPressed || kb.rightAltKey.isPressed);
        bool rightMouseHeld = mouse != null && mouse.rightButton.isPressed;
        bool want = LookEnabled && !GameplayInput.IsBlocked && !_manualUnlock && !altHeld && Application.isFocused && (!holdRightMouseToLook || rightMouseHeld);
        if (want == _cursorLocked) return;

        _cursorLocked = want;
        Cursor.lockState = want ? CursorLockMode.Locked : CursorLockMode.None;
        Cursor.visible = !want;
        Debug.Log($"[ActionCamera] Cursor {(want ? "locked (mouse look on)" : "released")}.");
    }

    private void ReleaseCursor()
    {
        if (!_cursorLocked) return;
        _cursorLocked = false;
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
    }

    private void BindCapsule()
    {
        if (_boundTarget != target)
        {
            UnbindCapsule();
            _boundTarget = target;
            _boundCapsule = target != null ? target.GetComponent<PlayerCapsule>() : null;
            _boundCombat = target != null ? target.GetComponent<PlayerCombat>() : null;
            _characterWorldHeight = MeasureTargetWorldHeight(target);
            if (_boundCapsule == null)
                Debug.LogWarning("[ActionCamera] Target has no PlayerCapsule - movement stays world-relative.");
        }
        if (_boundCapsule != null && _boundCapsule.MovementReference != transform)
        {
            _boundCapsule.MovementReference = transform;
            Debug.Log("[ActionCamera] Movement is now camera-relative.");
        }
    }

    private static float MeasureTargetWorldHeight(Transform t)
    {
        if (t == null) return 1.75f;
        var cc = t.GetComponent<CharacterController>();
        if (cc != null)
            return Mathf.Clamp(cc.height * Mathf.Abs(t.lossyScale.y), 1.05f, 2.20f);
        var cap = t.GetComponent<CapsuleCollider>();
        if (cap != null)
            return Mathf.Clamp(cap.height * Mathf.Abs(t.lossyScale.y), 1.05f, 2.20f);
        return 1.75f;
    }

    private void UnbindCapsule()
    {
        if (_boundCapsule != null && _boundCapsule.MovementReference == transform)
            _boundCapsule.MovementReference = null;
        _boundCapsule = null;
        _boundCombat = null;
        _boundTarget = null;
    }

    private void LogModeIfChanged()
    {
        var m = Mode;
        if (m == _loggedMode) return;
        Debug.Log($"[ActionCamera] Mode {_loggedMode} -> {m}" + (m == CameraMode.TargetLock && _lockTarget != null ? $" (target={_lockTarget.name})" : ""));
        _loggedMode = m;
    }
}
