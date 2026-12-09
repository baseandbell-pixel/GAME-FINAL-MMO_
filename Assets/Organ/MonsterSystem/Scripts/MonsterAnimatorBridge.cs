using System.Collections;
using UnityEngine;

/// <summary>
/// Bridges Monster AI/Network scripts (<see cref="MonsterEnemyNPC"/>) to a 3D monster's
/// <see cref="Animator"/> driven by <c>AC_Monster_Base</c> and <c>AOC_&lt;MonsterName&gt;</c>.
///
/// Features:
///   - Cached <see cref="Animator.StringToHash"/> IDs exclusively (zero string calls in Update).
///   - Enforces <c>applyRootMotion = false</c> + pins <c>mixamorig:Hips</c> local XZ in LateUpdate while alive.
///   - Exposes <see cref="IsInAttackState"/> / <see cref="IsInHitState"/> so AI never slides during animations.
///   - PBR-safe Emission hit-flash & block-flash via MaterialPropertyBlock.
/// </summary>
[DisallowMultipleComponent]
public class MonsterAnimatorBridge : MonoBehaviour
{
    // ---- Cached Animator parameter hashes (exact 11 parameters of AC_Monster_Base) ----
    public static readonly int HashSpeed = Animator.StringToHash("Speed");
    public static readonly int HashIsCombat = Animator.StringToHash("IsCombat");
    public static readonly int HashIsGuarding = Animator.StringToHash("IsGuarding");
    public static readonly int HashAttack = Animator.StringToHash("Attack");
    public static readonly int HashAttackIndex = Animator.StringToHash("AttackIndex");
    public static readonly int HashSkill = Animator.StringToHash("Skill");
    public static readonly int HashSkillIndex = Animator.StringToHash("SkillIndex");
    public static readonly int HashIsCasting = Animator.StringToHash("IsCasting");
    public static readonly int HashHit = Animator.StringToHash("Hit");
    public static readonly int HashIsStunned = Animator.StringToHash("IsStunned");
    public static readonly int HashIsDead = Animator.StringToHash("IsDead");

    private static readonly int StateLocomotion = Animator.StringToHash("Base Layer.Locomotion");
    private static readonly int StateSpawn = Animator.StringToHash("Base Layer.Spawn");
    private static readonly int StateDeath = Animator.StringToHash("Base Layer.Death");
    private static readonly int HashDeathShort = Animator.StringToHash("Death");
    private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");

    [Header("References")]
    [SerializeField] private Animator animator;
    [SerializeField] private MonsterAnimationConfig config;
    [SerializeField] private Transform visualRoot;
    [SerializeField] private Renderer[] visualRenderers;

    // ---- Public API ----
    public Animator Animator => animator;
    public MonsterAnimationConfig Config => config;
    public Transform VisualRoot => visualRoot;
    public Renderer[] VisualRenderers => visualRenderers;
    public Renderer PrimaryVisualRenderer => (visualRenderers != null && visualRenderers.Length > 0) ? visualRenderers[0] : null;

    public bool IsDead => _isDead;
    public bool IsCombat => _isCombat;
    public bool IsGuarding => _isGuarding;
    public bool IsStunned => _isStunned;
    public bool IsCasting => _isCasting;
    public float CurrentSpeed => _smoothedSpeed;

    public bool CanFlinch
    {
        get
        {
            if (_superArmorOverride) return false;
            return config == null || config.EffectiveCanFlinch;
        }
    }

    public int AttackVariantCount => config != null ? Mathf.Clamp(config.attackVariantCount, 1, 3) : 2;
    public int SkillVariantCount => config != null ? Mathf.Clamp(config.skillVariantCount, 1, 3) : 1;

    /// <summary>True while Base Layer is currently in (or transitioning into) an Attack state.</summary>
    public bool IsInAttackState => IsBaseLayerInTag("Attack");

    /// <summary>True while Base Layer is in an Attack or Skill casting/release state (used to unstick disengaged bosses).</summary>
    public bool IsInAttackOrSkillState
    {
        get
        {
            if (IsBaseLayerInTag("Attack") || IsBaseLayerInTag("Skill")) return true;
            if (animator == null || !animator.isActiveAndEnabled || animator.runtimeAnimatorController == null) return false;
            AnimatorStateInfo cur = animator.GetCurrentAnimatorStateInfo(0);
            if (cur.IsName("Skill_Cast") || cur.IsName("Skill_Release") ||
                cur.IsName("Skills.Skill_Cast") || cur.IsName("Skills.Skill_Release") ||
                cur.IsName("Base Layer.Skills.Skill_Cast") || cur.IsName("Base Layer.Skills.Skill_Release"))
                return true;
            if (animator.IsInTransition(0))
            {
                AnimatorStateInfo next = animator.GetNextAnimatorStateInfo(0);
                if (next.IsName("Skill_Cast") || next.IsName("Skill_Release") ||
                    next.IsName("Skills.Skill_Cast") || next.IsName("Skills.Skill_Release") ||
                    next.IsName("Base Layer.Skills.Skill_Cast") || next.IsName("Base Layer.Skills.Skill_Release"))
                    return true;
            }
            return false;
        }
    }

    /// <summary>True while Base Layer is currently in (or transitioning into) a Hit_React state.</summary>
    public bool IsInHitState => IsBaseLayerInTag("Hit");

    /// <summary>True while Base Layer is currently in (or transitioning into) a Stun state.</summary>
    public bool IsInStunState => IsBaseLayerInTag("Stun");

    /// <summary>True while Base Layer is currently in (or transitioning into) the Death state.</summary>
    public bool IsInDeathState
    {
        get
        {
            if (animator == null || !animator.isActiveAndEnabled || animator.runtimeAnimatorController == null) return false;
            AnimatorStateInfo cur = animator.GetCurrentAnimatorStateInfo(0);
            if (cur.shortNameHash == HashDeathShort || cur.IsTag("Dead")) return true;
            if (animator.IsInTransition(0))
            {
                AnimatorStateInfo next = animator.GetNextAnimatorStateInfo(0);
                if (next.shortNameHash == HashDeathShort || next.IsTag("Dead")) return true;
            }
            return false;
        }
    }

    // ---- Runtime state ----
    private bool _isDead;
    private bool _deathClipApplied;
    private bool _isCombat;
    private bool _isGuarding;
    private bool _isStunned;
    private bool _isCasting;
    private bool _isEnragedGlow;
    private bool _superArmorOverride;
    private float _smoothedSpeed;
    private float _speedVelocity;
    private float _lastHitReactTime = -100f;
    private int _lastAttackIndex = -1;
    private Vector3 _lastWorldPos;
    private bool _hasLastWorldPos;
    private bool _speedInjectedThisFrame;
    private Color _enrageGlowColor = new Color(0.42f, 0.05f, 0.03f, 1f);

    private Transform _hipsBone;
    private Vector3 _hipsBaseLocalPos;
    private bool _hasHipsBase;

    private Transform _leftFootBone;
    private Transform _rightFootBone;
    private Vector3 _visualBaseLocalPos;
    private bool _hasVisualBase;
    private float _expectedPivotH;
    private float _footLiftWorld;
    private float _targetHoverWorld;
    private float _currentHoverWorld;
    private float _baseSpeedScale = 1f;
    private float _hitStopUntil;
    private int _instantFootSnapFrames = 4;

    private Coroutine _flashRoutine;
    private MaterialPropertyBlock _flashMpb;
    private bool _parametersValid;
    private EnemyNPC _ownerEnemy;
    private CapsuleCollider _ownerCapsule;
    private bool _isBossCached;
    private bool _bossFlagResolved;
    private bool _animatorDistancePaused;

    public void SetExpectedGroundPivotHeight(float pivotH)
    {
        if (pivotH > 0.1f)
            _expectedPivotH = pivotH;
    }

    /// <summary>Sets smooth hovering altitude for flying bosses (e.g. DragonFly) without fighting the anti-sink floor guard.</summary>
    public void SetHoverAltitudeWorld(float worldHeight)
    {
        _targetHoverWorld = Mathf.Clamp(worldHeight, 0f, 6.5f);
    }

    /// <summary>Visual-only Hit-Stop (0.045-0.07s animator freeze) for visceral impact — 100% Fusion multiplayer safe!</summary>
    public void TriggerVisualHitStop(float duration = 0.055f)
    {
        if (animator == null || _isDead) return;
        _hitStopUntil = Mathf.Max(_hitStopUntil, Time.unscaledTime + Mathf.Clamp(duration, 0.025f, 0.10f));
        animator.speed = 0f;
    }

    private void Awake()
    {
        ResolveReferences();
        ConfigureAnimator();
        _lastWorldPos = transform.position;
        _hasLastWorldPos = true;
    }

    private void OnEnable()
    {
        ConfigureAnimator();
        _lastWorldPos = transform.position;
        _hasLastWorldPos = true;
    }

    private void OnDisable()
    {
        if (_flashRoutine != null)
        {
            StopCoroutine(_flashRoutine);
            _flashRoutine = null;
        }
        ClearHitFlash();
    }

    public void BindReferences(Animator targetAnimator, MonsterAnimationConfig targetConfig, Transform targetVisualRoot, Renderer[] renderers)
    {
        animator = targetAnimator;
        config = targetConfig;
        visualRoot = targetVisualRoot;
        visualRenderers = renderers;
        ConfigureAnimator();
    }

    private void ResolveReferences()
    {
        if (animator == null)
        {
            animator = visualRoot != null
                ? visualRoot.GetComponentInChildren<Animator>(true)
                : GetComponentInChildren<Animator>(true);
        }

        if (visualRoot == null && animator != null && animator.transform != transform)
            visualRoot = animator.transform;

        if (visualRenderers == null || visualRenderers.Length == 0)
        {
            if (visualRoot != null)
            {
                visualRenderers = visualRoot.GetComponentsInChildren<SkinnedMeshRenderer>(true);
                if (visualRenderers.Length == 0)
                    visualRenderers = visualRoot.GetComponentsInChildren<Renderer>(true);
            }
        }

        if (visualRoot != null && !_hasVisualBase)
        {
            _visualBaseLocalPos = visualRoot.localPosition;
            _hasVisualBase = true;
        }

        if (_expectedPivotH <= 0.1f)
        {
            CapsuleCollider cap = GetComponent<CapsuleCollider>();
            if (cap != null)
                _expectedPivotH = Mathf.Max(0.2f, (cap.height * 0.5f - cap.center.y) * Mathf.Abs(transform.lossyScale.y));
        }

        if (visualRoot != null && (_hipsBone == null || (_leftFootBone == null && _rightFootBone == null)))
        {
            if (animator != null && animator.isHuman)
            {
                _leftFootBone = animator.GetBoneTransform(HumanBodyBones.LeftToes) ?? animator.GetBoneTransform(HumanBodyBones.LeftFoot);
                _rightFootBone = animator.GetBoneTransform(HumanBodyBones.RightToes) ?? animator.GetBoneTransform(HumanBodyBones.RightFoot);
            }

            Transform fallbackRoot = null;
            foreach (Transform t in visualRoot.GetComponentsInChildren<Transform>(true))
            {
                string n = t.name;
                if (_hipsBone == null)
                {
                    if (n == "mixamorig:Hips" ||
                        n.EndsWith(":Hips", System.StringComparison.OrdinalIgnoreCase) ||
                        n.Equals("Hips", System.StringComparison.OrdinalIgnoreCase) ||
                        n.Equals("Pelvis", System.StringComparison.OrdinalIgnoreCase) ||
                        n.EndsWith("Pelvis", System.StringComparison.OrdinalIgnoreCase) ||
                        n.Equals("Root_Pelvis", System.StringComparison.OrdinalIgnoreCase) ||
                        n.Equals("root.x", System.StringComparison.OrdinalIgnoreCase) ||
                        n.Equals("cave_troll_Hub001", System.StringComparison.OrdinalIgnoreCase) ||
                        n.Equals("COG", System.StringComparison.OrdinalIgnoreCase) ||
                        n.Equals("DEF-hips", System.StringComparison.OrdinalIgnoreCase) ||
                        n.Equals("Root_M", System.StringComparison.OrdinalIgnoreCase))
                    {
                        _hipsBone = t;
                        _hipsBaseLocalPos = t.localPosition;
                        _hasHipsBase = true;
                    }
                    else if (fallbackRoot == null &&
                             (n.Equals("spine", System.StringComparison.Ordinal) ||
                              n.Equals("Body", System.StringComparison.Ordinal) ||
                              n.Equals("Root", System.StringComparison.Ordinal)))
                    {
                        fallbackRoot = t;
                    }
                }

                bool isLeftToe =
                    n.Equals("ball_l", System.StringComparison.OrdinalIgnoreCase) ||
                    n.Equals("Toe_Left", System.StringComparison.OrdinalIgnoreCase) ||
                    n.Equals("MiddleToe02_L", System.StringComparison.OrdinalIgnoreCase) ||
                    n.Equals("MiddleToe03_L", System.StringComparison.OrdinalIgnoreCase) ||
                    n.Equals("mixamorig:LeftToeBase", System.StringComparison.OrdinalIgnoreCase) ||
                    n.EndsWith(":LeftToeBase", System.StringComparison.OrdinalIgnoreCase) ||
                    n.Equals("Toes.L", System.StringComparison.OrdinalIgnoreCase) ||
                    n.Equals("toes_01.l", System.StringComparison.OrdinalIgnoreCase) ||
                    n.Equals("toe.L_end", System.StringComparison.OrdinalIgnoreCase) ||
                    n.Equals("cave_troll_LLegPlatform", System.StringComparison.OrdinalIgnoreCase);
                bool isLeftFoot = !isLeftToe && (
                    n.Equals("foot_l", System.StringComparison.OrdinalIgnoreCase) ||
                    n.Equals("Foot.L", System.StringComparison.OrdinalIgnoreCase) ||
                    n.Equals("mixamorig:LeftFoot", System.StringComparison.OrdinalIgnoreCase) ||
                    n.EndsWith(":LeftFoot", System.StringComparison.OrdinalIgnoreCase));

                bool isRightToe =
                    n.Equals("ball_r", System.StringComparison.OrdinalIgnoreCase) ||
                    n.Equals("Toe_Right", System.StringComparison.OrdinalIgnoreCase) ||
                    n.Equals("MiddleToe02_R", System.StringComparison.OrdinalIgnoreCase) ||
                    n.Equals("MiddleToe03_R", System.StringComparison.OrdinalIgnoreCase) ||
                    n.Equals("mixamorig:RightToeBase", System.StringComparison.OrdinalIgnoreCase) ||
                    n.EndsWith(":RightToeBase", System.StringComparison.OrdinalIgnoreCase) ||
                    n.Equals("Toes.R", System.StringComparison.OrdinalIgnoreCase) ||
                    n.Equals("toes_01.r", System.StringComparison.OrdinalIgnoreCase) ||
                    n.Equals("toe.R_end", System.StringComparison.OrdinalIgnoreCase) ||
                    n.Equals("cave_troll_RLegPlatform", System.StringComparison.OrdinalIgnoreCase);
                bool isRightFoot = !isRightToe && (
                    n.Equals("foot_r", System.StringComparison.OrdinalIgnoreCase) ||
                    n.Equals("Foot.R", System.StringComparison.OrdinalIgnoreCase) ||
                    n.Equals("mixamorig:RightFoot", System.StringComparison.OrdinalIgnoreCase) ||
                    n.EndsWith(":RightFoot", System.StringComparison.OrdinalIgnoreCase));

                if (isLeftToe || (isLeftFoot && _leftFootBone == null))
                    _leftFootBone = t;
                else if (isRightToe || (isRightFoot && _rightFootBone == null))
                    _rightFootBone = t;
            }
            if (_hipsBone == null && fallbackRoot != null)
            {
                _hipsBone = fallbackRoot;
                _hipsBaseLocalPos = fallbackRoot.localPosition;
                _hasHipsBase = true;
            }
        }
    }

    private void ConfigureAnimator()
    {
        if (animator == null) return;
        animator.applyRootMotion = false;
        // คงสถานะ Animator เมื่อถูกพักชั่วคราวระยะไกล (กันมอนตายตอนไกลตื่นมายืนนิ่งแทนเล่นท่าตาย!)
        animator.keepAnimatorStateOnDisable = true;
        if (_ownerEnemy == null) _ownerEnemy = GetComponent<EnemyNPC>();
        if (_ownerCapsule == null) _ownerCapsule = GetComponent<CapsuleCollider>();
        ResolveBossFlagSafe();
        // บอสหรือมอนที่กำลังตายต้อง AlwaysAnimate เพื่อไม่ให้ท่าตายหยุดค้างเมื่อขอบ Bounds หลุดขอบกล้องเล็กน้อย
        animator.cullingMode = (_isBossCached || _isDead)
            ? AnimatorCullingMode.AlwaysAnimate
            : AnimatorCullingMode.CullUpdateTransforms;
        if (animator.gameObject.GetComponent<MonsterAnimationEventReceiver>() == null)
            animator.gameObject.AddComponent<MonsterAnimationEventReceiver>();
        _parametersValid = animator.runtimeAnimatorController != null && animator.isActiveAndEnabled;
    }

    private void ResolveBossFlagSafe()
    {
        if (_bossFlagResolved || _ownerEnemy == null) return;
        if (_ownerEnemy.IsSpawned && _ownerEnemy.Object != null && _ownerEnemy.Object.IsValid)
        {
            _isBossCached = (bool)_ownerEnemy.IsBoss;
            _bossFlagResolved = true;
            if (_isBossCached && animator != null)
                animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
        }
    }

    private void LateUpdate()
    {
        ResolveBossFlagSafe();

        // Visual-Only Hit-Stop release (ต้องทำงานก่อน distance cull เพื่อไม่ให้มอนค้าง speed=0 ถาวรเมื่อวิ่งออกห่าง!)
        if (_hitStopUntil > 0f && Time.unscaledTime >= _hitStopUntil)
        {
            _hitStopUntil = 0f;
            if (animator != null)
                animator.speed = _isDead ? 1f : _baseSpeedScale;
        }

        // Distance LOD Culling สำหรับมอนสเตอร์ที่อยู่ไกลข้ามแมป: ลดภาระ Animator + Hips Pinning + Foot Anti-Sink
        float distSqr = MultiplayerPerformanceManager.GetDistanceSqrToFocus(transform.position);
        float cullRigSqr = _isBossCached ? (95f * 95f) : (52f * 52f);
        if (!_isBossCached && _bossFlagResolved && !_isDead && !_isCombat)
        {
            if (!_animatorDistancePaused && distSqr > (72f * 72f))
            {
                _animatorDistancePaused = true;
                if (animator != null && animator.enabled) animator.enabled = false;
                _speedInjectedThisFrame = false;
                _lastWorldPos = transform.position;
                return;
            }
            else if (_animatorDistancePaused)
            {
                if (distSqr <= (66f * 66f))
                {
                    _animatorDistancePaused = false;
                    if (animator != null && !animator.enabled)
                    {
                        animator.enabled = true;
                        ResyncAnimatorParameters();
                    }
                }
                else
                {
                    _speedInjectedThisFrame = false;
                    _lastWorldPos = transform.position;
                    return;
                }
            }
        }
        else if (_animatorDistancePaused)
        {
            _animatorDistancePaused = false;
            if (animator != null && !animator.enabled)
            {
                animator.enabled = true;
                ResyncAnimatorParameters();
            }
        }

        if (distSqr > cullRigSqr && !_isDead)
        {
            _speedInjectedThisFrame = false;
            _lastWorldPos = transform.position;
            _hasLastWorldPos = true;
            return;
        }

        if (!_speedInjectedThisFrame)
            UpdateSpeedFromTransform(Time.deltaTime);

        _speedInjectedThisFrame = false;
        _lastWorldPos = transform.position;
        _hasLastWorldPos = true;

        // Axis-agnostic Hips pinning along real world-up (works cleanly for BOTH Y-up Mixamo/Unity rigs AND Z-up Blender/Unreal rigs like Minotaur!)
        // ขยายขอบล่างเป็น -0.85f เพื่อไม่ให้ rig ที่ bind pose สูงกว่าท่าเดิน/วิ่ง (เช่น troll.fbx CAT rig) ถูกดึงสะโพกขึ้นจนเท้าลอยจากพื้น!
        bool pinHips = config == null || config.lockHipsXZInPlace;
        if (pinHips && !_isDead && _hipsBone != null && _hasHipsBase)
        {
            Vector3 upInParent = _hipsBone.parent != null
                ? _hipsBone.parent.InverseTransformDirection(transform.up)
                : Vector3.up;
            if (upInParent.sqrMagnitude > 0.0001f)
            {
                upInParent.Normalize();
                Vector3 delta = _hipsBone.localPosition - _hipsBaseLocalPos;
                float vertDelta = Mathf.Clamp(Vector3.Dot(delta, upInParent), -0.85f, 0.70f);
                _hipsBone.localPosition = _hipsBaseLocalPos + upInParent * vertDelta;
            }
        }

        // Visual-Only Hit-Stop release (restores animator speed cleanly after 0.05s impact freeze!)
        if (_hitStopUntil > 0f && Time.unscaledTime >= _hitStopUntil)
        {
            _hitStopUntil = 0f;
            if (animator != null)
                animator.speed = _isDead ? 1f : _baseSpeedScale;
        }

        // Zero-allocation Runtime Foot-vs-Floor Anti-Sink Guard + Flying Boss Hover Altitude!
        float scaleY = Mathf.Max(0.01f, Mathf.Abs(transform.lossyScale.y));
        float livePivotH = _ownerCapsule != null
            ? Mathf.Max(0.2f, (_ownerCapsule.height * 0.5f - _ownerCapsule.center.y) * scaleY)
            : _expectedPivotH;
        if (visualRoot != null && _hasVisualBase && livePivotH > 0.1f)
        {
            float wantedHover = _isDead ? 0f : _targetHoverWorld;
            _currentHoverWorld = Mathf.MoveTowards(_currentHoverWorld, wantedHover, (_isDead ? 5.5f : 3.2f) * Time.deltaTime);
            float hoverBob = (!_isDead && _currentHoverWorld > 0.25f) ? Mathf.Sin(Time.time * 4.2f) * 0.28f : 0f;
            float totalHover = _currentHoverWorld + hoverBob;

            if (_isDead)
            {
                if (_footLiftWorld > 0.001f || _currentHoverWorld > 0.001f)
                {
                    _footLiftWorld = Mathf.MoveTowards(_footLiftWorld, 0f, 4.5f * Time.deltaTime);
                    visualRoot.localPosition = new Vector3(_visualBaseLocalPos.x, _visualBaseLocalPos.y + ((_footLiftWorld + totalHover) / scaleY), _visualBaseLocalPos.z);
                }
            }
            else
            {
                // ตรวจจุดต่ำสุดจริงจากกระดูกเท้า/ปลายเท้าเท่านั้น (ห้ามใช้ SkinnedMeshRenderer.bounds.min.y เพราะ AABB โป่งต่ำกว่าเท้า 0.3–1.4m ทำให้มอนธรรมดาและ PurpleEater ลอยกลางอากาศ!)
                float lowestWorldY = float.MaxValue;
                if (_leftFootBone != null && _leftFootBone.position.y < lowestWorldY) lowestWorldY = _leftFootBone.position.y;
                if (_rightFootBone != null && _rightFootBone.position.y < lowestWorldY) lowestWorldY = _rightFootBone.position.y;

                if (lowestWorldY < float.MaxValue)
                {
                    // ถอดค่า lift + hover เดิมออกเพื่อหาความสูงฐานจริง (กันสั่น/ดีดขึ้นเรื่อยๆ) และใช้ livePivotH ตาม Scale จริงเสมอ
                    float rawBottomY = lowestWorldY - _footLiftWorld - totalHover;
                    float floorY = transform.position.y - livePivotH;
                    float maxLift = Mathf.Max(2.2f, livePivotH * 0.65f);
                    float neededLiftWorld = Mathf.Clamp((floorY + 0.02f) - rawBottomY, 0f, maxLift);

                    if (_instantFootSnapFrames > 0)
                    {
                        _instantFootSnapFrames--;
                        _footLiftWorld = neededLiftWorld;
                    }
                    else
                    {
                        float rate = neededLiftWorld > _footLiftWorld ? 18f : 4.0f;
                        _footLiftWorld = Mathf.MoveTowards(_footLiftWorld, neededLiftWorld, rate * Time.deltaTime);
                    }

                    visualRoot.localPosition = new Vector3(_visualBaseLocalPos.x, _visualBaseLocalPos.y + ((_footLiftWorld + totalHover) / scaleY), _visualBaseLocalPos.z);
                }
                else
                {
                    _footLiftWorld = 0f;
                    visualRoot.localPosition = new Vector3(_visualBaseLocalPos.x, _visualBaseLocalPos.y + (totalHover / scaleY), _visualBaseLocalPos.z);
                }
            }
        }
    }

    // ------------------------------------------------------------------ Locomotion

    public void SetWorldSpeed(float worldSpeed)
    {
        _speedInjectedThisFrame = true;
        if (!EnsureAnimatorReady()) return;

        float target = (_isDead || _isStunned || IsInAttackState || IsInHitState) ? 0f : Mathf.Max(0f, worldSpeed);
        float stopEps = config != null ? config.moveStopEpsilon : 0.05f;
        if (target < stopEps) target = 0f;

        float damp = config != null ? config.speedDampTime : 0.14f;
        _smoothedSpeed = Mathf.SmoothDamp(_smoothedSpeed, target, ref _speedVelocity, Mathf.Max(0.02f, damp), Mathf.Infinity, Time.deltaTime);
        if (target == 0f && _smoothedSpeed < stopEps)
        {
            _smoothedSpeed = 0f;
            _speedVelocity = 0f;
        }

        animator.SetFloat(HashSpeed, _smoothedSpeed);
    }

    public void UpdateSpeedFromTransform(float dt)
    {
        if (!_hasLastWorldPos || dt <= 0.0001f)
        {
            SetWorldSpeed(0f);
            return;
        }

        Vector3 delta = transform.position - _lastWorldPos;
        delta.y = 0f;
        float speed = delta.magnitude / dt;
        if (speed > 15f) speed = 0f;
        SetWorldSpeed(speed);
    }

    // ------------------------------------------------------------------ Combat & Actions

    public void SetCombat(bool inCombat)
    {
        if (_isDead) inCombat = false;
        _isCombat = inCombat;
        if (!EnsureAnimatorReady()) return;
        animator.SetBool(HashIsCombat, inCombat);
    }

    public void SetGuarding(bool guarding)
    {
        if (_isDead || _isStunned) guarding = false;
        _isGuarding = guarding;
        if (!EnsureAnimatorReady()) return;
        if (guarding)
        {
            _smoothedSpeed = 0f;
            _speedVelocity = 0f;
            animator.SetFloat(HashSpeed, 0f);
        }
        animator.SetBool(HashIsGuarding, guarding);
    }

    public void SetSpeedScale(float speedMultiplier)
    {
        _baseSpeedScale = Mathf.Clamp(speedMultiplier, 0.5f, 2.0f);
        if (!EnsureAnimatorReady()) return;
        if (_hitStopUntil <= 0f)
            animator.speed = _baseSpeedScale;
    }

    public void SetPersistentEnrageGlow(bool enraged)
    {
        _isEnragedGlow = enraged;
        if (_flashRoutine == null)
        {
            if (enraged) ApplyEmissionOverride(_enrageGlowColor);
            else ClearHitFlash();
        }
    }

    public int PickNextAttackIndex()
    {
        int count = AttackVariantCount;
        if (count <= 1)
        {
            _lastAttackIndex = 0;
            return 0;
        }

        int pick = Random.Range(0, count);
        if (pick == _lastAttackIndex)
            pick = (pick + 1) % count;

        _lastAttackIndex = pick;
        return pick;
    }

    public int TriggerRandomAttack()
    {
        int idx = PickNextAttackIndex();
        TriggerAttack(idx);
        return idx;
    }

    public void TriggerAttack(int attackIndex)
    {
        if (_isDead || _isStunned || !EnsureAnimatorReady()) return;

        int clamped = Mathf.Clamp(attackIndex, 0, Mathf.Max(0, AttackVariantCount - 1));
        _lastAttackIndex = clamped;

        // Snap speed to 0 immediately when launching an attack so the blend tree doesn't fight the swing
        _smoothedSpeed = 0f;
        _speedVelocity = 0f;
        animator.SetFloat(HashSpeed, 0f);

        animator.SetInteger(HashAttackIndex, clamped);
        animator.ResetTrigger(HashHit);
        animator.ResetTrigger(HashAttack);
        animator.SetTrigger(HashAttack);
    }

    public void StartSkillCast(int skillIndex = 0)
    {
        if (_isDead || _isStunned || !EnsureAnimatorReady()) return;

        int clamped = Mathf.Clamp(skillIndex, 0, Mathf.Max(0, SkillVariantCount - 1));
        _isCasting = true;

        animator.SetInteger(HashSkillIndex, clamped);
        animator.SetBool(HashIsCasting, true);
        animator.ResetTrigger(HashSkill);
        animator.SetTrigger(HashSkill);
    }

    public void ReleaseSkill()
    {
        _isCasting = false;
        if (_isDead || !EnsureAnimatorReady()) return;
        animator.SetBool(HashIsCasting, false);
    }

    /// <summary>
    /// บังคับยกเลิกท่า Attack/Skill ที่ค้างลูป (เช่น Skill_Cast ของ DragonFly เมื่อผู้เล่นหนีออกจากลาน) แล้วกลับสู่ Locomotion ทันที
    /// </summary>
    public void ForceReturnToLocomotion(float crossFadeDuration = 0.15f)
    {
        _isCasting = false;
        _isGuarding = false;
        _isCombat = false;
        if (_isDead || !EnsureAnimatorReady()) return;

        animator.SetBool(HashIsCasting, false);
        animator.SetBool(HashIsGuarding, false);
        animator.SetBool(HashIsCombat, false);
        animator.ResetTrigger(HashAttack);
        animator.ResetTrigger(HashSkill);
        animator.ResetTrigger(HashHit);

        if (IsInAttackOrSkillState && animator.HasState(0, StateLocomotion))
        {
            animator.CrossFadeInFixedTime(StateLocomotion, Mathf.Max(0.04f, crossFadeDuration), 0, 0f);
        }
    }

    // ------------------------------------------------------------------ Hit / Stun / Death / Pool Reset

    public void TriggerHit()
    {
        if (_isDead || !CanFlinch || !EnsureAnimatorReady()) return;

        float cooldown = config != null ? config.hitReactCooldown : 0.25f;
        if (Time.time - _lastHitReactTime < cooldown) return;
        _lastHitReactTime = Time.time;

        animator.ResetTrigger(HashHit);
        animator.SetTrigger(HashHit);
    }

    public void SetSuperArmor(bool superArmor)
    {
        _superArmorOverride = superArmor;
    }

    public void SetStunned(bool stunned)
    {
        if (_isDead) stunned = false;
        _isStunned = stunned;
        if (!EnsureAnimatorReady()) return;

        if (stunned)
        {
            _isCasting = false;
            _isGuarding = false;
            _smoothedSpeed = 0f;
            _speedVelocity = 0f;
            animator.SetFloat(HashSpeed, 0f);
            animator.SetBool(HashIsCasting, false);
            animator.SetBool(HashIsGuarding, false);
            animator.ResetTrigger(HashAttack);
            animator.ResetTrigger(HashSkill);
        }
        animator.SetBool(HashIsStunned, stunned);
    }

    public void SetDead(bool dead)
    {
        if (!dead)
        {
            if (!_isDead && !_deathClipApplied) return;
            _isDead = false;
            _deathClipApplied = false;
            if (EnsureAnimatorReady())
                animator.SetBool(HashIsDead, false);
            return;
        }

        _isDead = true;
        _hitStopUntil = 0f;
        _animatorDistancePaused = false;
        if (animator != null && !animator.enabled)
            animator.enabled = true;
        if (!EnsureAnimatorReady()) return;

        _isCombat = false;
        _isGuarding = false;
        _isStunned = false;
        _isCasting = false;
        _isEnragedGlow = false;
        _smoothedSpeed = 0f;
        _speedVelocity = 0f;

        animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
        animator.speed = 1f;
        animator.SetFloat(HashSpeed, 0f);
        animator.SetBool(HashIsCombat, false);
        animator.SetBool(HashIsGuarding, false);
        animator.SetBool(HashIsStunned, false);
        animator.SetBool(HashIsCasting, false);
        animator.ResetTrigger(HashAttack);
        animator.ResetTrigger(HashSkill);
        animator.ResetTrigger(HashHit);
        animator.SetBool(HashIsDead, true);
        ClearHitFlash();

        // บังคับตัดเข้า State Death ทันที (ป้องกัน AnyState->Death ถูกบล็อกระหว่าง Transition หรือสกิลบอสค้าง)
        if (!_deathClipApplied && !IsInDeathState && animator.HasState(0, StateDeath))
        {
            animator.CrossFadeInFixedTime(StateDeath, 0.08f, 0, 0f);
        }
        _deathClipApplied = true;
    }

    private void ResyncAnimatorParameters()
    {
        if (animator == null || !animator.isActiveAndEnabled || animator.runtimeAnimatorController == null) return;
        animator.speed = _hitStopUntil > 0f ? 0f : (_isDead ? 1f : _baseSpeedScale);
        animator.SetFloat(HashSpeed, _smoothedSpeed);
        animator.SetBool(HashIsCombat, _isCombat);
        animator.SetBool(HashIsGuarding, _isGuarding);
        animator.SetBool(HashIsCasting, _isCasting);
        animator.SetBool(HashIsStunned, _isStunned);
        animator.SetBool(HashIsDead, _isDead);
    }

    public void ResetForPoolSpawn()
    {
        _animatorDistancePaused = false;
        if (animator != null && !animator.enabled) animator.enabled = true;
        _isDead = false;
        _deathClipApplied = false;
        _isCombat = false;
        _isGuarding = false;
        _isStunned = false;
        _isCasting = false;
        _isEnragedGlow = false;
        _smoothedSpeed = 0f;
        _speedVelocity = 0f;
        _lastHitReactTime = -100f;
        _lastWorldPos = transform.position;
        _hasLastWorldPos = true;
        _footLiftWorld = 0f;
        _targetHoverWorld = 0f;
        _currentHoverWorld = 0f;
        _hitStopUntil = 0f;
        _baseSpeedScale = 1f;
        _instantFootSnapFrames = 4;
        if (visualRoot != null && _hasVisualBase)
            visualRoot.localPosition = _visualBaseLocalPos;

        ClearHitFlash();

        if (!EnsureAnimatorReady()) return;

        animator.speed = 1f;
        animator.applyRootMotion = false;
        animator.SetFloat(HashSpeed, 0f);
        animator.SetBool(HashIsCombat, false);
        animator.SetBool(HashIsGuarding, false);
        animator.SetBool(HashIsCasting, false);
        animator.SetBool(HashIsStunned, false);
        animator.SetBool(HashIsDead, false);
        animator.ResetTrigger(HashAttack);
        animator.ResetTrigger(HashSkill);
        animator.ResetTrigger(HashHit);

        if (animator.HasState(0, StateSpawn))
            animator.Play(StateSpawn, 0, 0f);
        else if (animator.HasState(0, StateLocomotion))
            animator.Play(StateLocomotion, 0, 0f);
    }

    // ------------------------------------------------------------------ PBR-safe Hit & Block Flash

    public void PlayHitFlash()
    {
        Color col = config != null ? config.hitFlashEmissionColor : new Color(0.85f, 0.25f, 0.20f, 1f);
        PlayFlash(col);
    }

    public void PlayBlockFlash()
    {
        Color col = config != null ? config.blockFlashEmissionColor : new Color(1.0f, 0.72f, 0.18f, 1f);
        PlayFlash(col);
    }

    private void PlayFlash(Color flashCol)
    {
        if (config != null && !config.enableHitFlash) return;
        if (!gameObject.activeInHierarchy || visualRenderers == null || visualRenderers.Length == 0) return;

        if (_flashRoutine != null) StopCoroutine(_flashRoutine);
        _flashRoutine = StartCoroutine(FlashRoutine(flashCol));
    }

    private IEnumerator FlashRoutine(Color flashCol)
    {
        float dur = config != null ? config.hitFlashDuration : 0.11f;
        ApplyEmissionOverride(flashCol);
        yield return new WaitForSeconds(dur);
        if (_isEnragedGlow && !_isDead)
            ApplyEmissionOverride(_enrageGlowColor);
        else
            ClearHitFlash();
        _flashRoutine = null;
    }

    private void ApplyEmissionOverride(Color emission)
    {
        if (visualRenderers == null) return;
        _flashMpb ??= new MaterialPropertyBlock();
        for (int i = 0; i < visualRenderers.Length; i++)
        {
            Renderer r = visualRenderers[i];
            if (r == null) continue;
            r.GetPropertyBlock(_flashMpb);
            _flashMpb.SetColor(EmissionColorId, emission);
            r.SetPropertyBlock(_flashMpb);
        }
    }

    private void ClearHitFlash()
    {
        if (visualRenderers == null) return;
        for (int i = 0; i < visualRenderers.Length; i++)
        {
            Renderer r = visualRenderers[i];
            if (r == null) continue;
            r.SetPropertyBlock(null);
        }
    }

    private bool IsBaseLayerInTag(string tagName)
    {
        if (!EnsureAnimatorReady()) return false;
        AnimatorStateInfo cur = animator.GetCurrentAnimatorStateInfo(0);
        if (cur.IsTag(tagName)) return true;
        return animator.IsInTransition(0) && animator.GetNextAnimatorStateInfo(0).IsTag(tagName);
    }

    private bool EnsureAnimatorReady()
    {
        if (animator == null) ResolveReferences();
        if (animator == null) return false;
        if (!_parametersValid)
            _parametersValid = animator.runtimeAnimatorController != null && animator.isActiveAndEnabled;
        return _parametersValid && animator.isActiveAndEnabled && animator.runtimeAnimatorController != null;
    }
}

/// <summary>
/// Lightweight receiver auto-attached to monster/boss VisualRoot Animators so baked FBX AnimationEvents
/// (FootL, FootR, FootStep, Hit, Land, AttackHit, Shoot, etc.) never spam "has no receiver!" Console errors!
/// </summary>
[DisallowMultipleComponent]
public sealed class MonsterAnimationEventReceiver : MonoBehaviour
{
    public void FootL() { }
    public void FootR() { }
    public void FootStep() { }
    public void Footstep() { }
    public void Hit() { }
    public void AttackHit() { }
    public void EndAttack() { }
    public void Shoot() { }
    public void Land() { }
    public void Roar() { }
    public void Scream() { }
    public void NewEvent() { }
}
