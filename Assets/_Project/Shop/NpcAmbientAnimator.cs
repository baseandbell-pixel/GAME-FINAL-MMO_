using UnityEngine;

/// <summary>
/// ตัวขับเคลื่อนอนิเมชัน NPC เมืองให้เคลื่อนไหวอย่างเป็นธรรมชาติและประหยัด CPU สำหรับห้อง 4–10 คน:
///   - สุ่มเฟสเริ่มต้น + ความเร็วหายใจเล็กน้อย (0.94x–1.05x) เพื่อไม่ให้ NPC 4 ตัวขยับพร้อมกันแบบหุ่นยนต์
///   - สลับ Idle <-> Idle_Look อัตโนมัติทุก 5–10 วินาที
///   - หันตัวหาผู้เล่นอย่างนุ่มนวลและเล่นท่า Talk_A / Talk_B เมื่อเปิดหน้าต่างร้านค้า/ตีบวก/รับเควสต์ แล้วหันกลับท่ายืนเดิมเมื่อจบ
///   - บังคับ CullUpdateTransforms + SkinQuality.Bone2 และหยุดคำนวณเมื่อผู้เล่นอยู่ไกลเกิน 28m
/// </summary>
[DisallowMultipleComponent]
public sealed class NpcAmbientAnimator : MonoBehaviour
{
    private static readonly int HashIdleBase = Animator.StringToHash("Idle_Base");
    private static readonly int HashIdleLook = Animator.StringToHash("IdleLook");
    private static readonly int HashTalk = Animator.StringToHash("Talk");
    private static readonly int HashIsTalking = Animator.StringToHash("IsTalking");
    private static readonly int HashTalkVariant = Animator.StringToHash("TalkVariant");

    [Header("Animator & Natural Cadence")]
    [SerializeField] private Animator targetAnimator;
    [SerializeField] private Transform turnRoot;
    [Min(2f)] [SerializeField] private float minLookInterval = 5.0f;
    [Min(3f)] [SerializeField] private float maxLookInterval = 10.5f;
    [Min(10f)] [SerializeField] private float activeDistance = 28f;
    [Range(0.5f, 12f)] [SerializeField] private float turnSmoothSpeed = 4.5f;
    [Tooltip("เปิดเพื่อให้ NPC ค่อยๆ หันหน้าเข้าหาผู้เล่นตอนคุย (ปิดได้หากมีแผงร้านอยู่ด้านหน้าแล้วต้องการให้ยืนหันตรง)")]
    [SerializeField] private bool gentlyFacePlayerWhenTalking = true;
    [Range(10f, 80f)] [SerializeField] private float maxTalkYawOffsetDegrees = 42f;

    public Animator TargetAnimator => targetAnimator;
    public bool IsTalking => _isTalking;

    private Quaternion _homeLocalRotation;
    private Transform _talkTarget;
    private bool _isTalking;
    private float _nextLookAt;
    private float _activeDistSq;
    private int _talkCounter;
    private bool _hasHomeRot;

    private void Awake()
    {
        if (targetAnimator == null)
            targetAnimator = GetComponentInChildren<Animator>(true);
        if (turnRoot == null)
            turnRoot = targetAnimator != null ? targetAnimator.transform : transform;

        _activeDistSq = activeDistance * activeDistance;
        ConfigurePerformanceSettings();
    }

    private void Start()
    {
        if (turnRoot != null)
        {
            _homeLocalRotation = turnRoot.localRotation;
            _hasHomeRot = true;
        }

        // สุ่มจังหวะเริ่มต้นและสปีดเล็กน้อยเพื่อให้ NPC ทั้ง 4 ตัวดูมีชีวิตชีวาไม่ซ้ำกัน
        if (targetAnimator != null && targetAnimator.runtimeAnimatorController != null)
        {
            targetAnimator.speed = Random.Range(0.94f, 1.05f);
            targetAnimator.Play(HashIdleBase, 0, Random.value);
        }

        ScheduleNextLook();
    }

    public void ConfigureReferences(Animator anim, Transform visualRoot)
    {
        targetAnimator = anim;
        turnRoot = visualRoot != null ? visualRoot : (anim != null ? anim.transform : transform);
        ConfigurePerformanceSettings();
    }

    private void ConfigurePerformanceSettings()
    {
        if (targetAnimator != null)
        {
            targetAnimator.applyRootMotion = false;
            targetAnimator.cullingMode = AnimatorCullingMode.CullUpdateTransforms;
            targetAnimator.updateMode = AnimatorUpdateMode.Normal;
        }

        var smrs = GetComponentsInChildren<SkinnedMeshRenderer>(true);
        for (int i = 0; i < smrs.Length; i++)
        {
            if (smrs[i] == null) continue;
            smrs[i].quality = SkinQuality.Bone2;
            smrs[i].updateWhenOffscreen = false;
        }
    }

    /// <summary>
    /// สลับสถานะการสนทนา (เรียกจาก TownNpcInteractable เมื่อเปิด/ปิด Shop หรือ Blacksmith)
    /// </summary>
    public void SetTalking(bool talking, Transform playerTransform = null)
    {
        _isTalking = talking;
        _talkTarget = talking ? playerTransform : null;

        if (targetAnimator == null || !targetAnimator.isActiveAndEnabled || targetAnimator.runtimeAnimatorController == null)
            return;

        targetAnimator.SetBool(HashIsTalking, talking);
        if (talking)
        {
            _talkCounter++;
            targetAnimator.SetInteger(HashTalkVariant, _talkCounter & 1);
            targetAnimator.ResetTrigger(HashIdleLook);
            targetAnimator.SetTrigger(HashTalk);
        }
        else
        {
            ScheduleNextLook();
        }
    }

    private void Update()
    {
        if (targetAnimator == null || !targetAnimator.isActiveAndEnabled) return;

        var cam = MultiplayerPerformanceManager.CachedMainCamera;
        if (cam != null)
        {
            Vector3 d = cam.transform.position - transform.position;
            if (d.sqrMagnitude > _activeDistSq)
            {
                if (_isTalking) SetTalking(false);
                return;
            }
        }

        // สลับท่า Idle_Look เป็นระยะอย่างเป็นธรรมชาติขณะไม่ได้คุย
        if (!_isTalking && Time.time >= _nextLookAt)
        {
            if (targetAnimator.runtimeAnimatorController != null)
            {
                targetAnimator.SetTrigger(HashIdleLook);
            }
            ScheduleNextLook();
        }

        // หมุนตัวหันหาผู้เล่นอย่างนุ่มนวลภายในมุมที่จำกัด (ไม่ให้หันหลังให้แผงร้านค้า) แล้วค่อยๆ หันกลับมุมเดิม
        if (gentlyFacePlayerWhenTalking && turnRoot != null && _hasHomeRot)
        {
            Quaternion desiredLocal = _homeLocalRotation;
            if (_isTalking && _talkTarget != null)
            {
                Vector3 worldDir = _talkTarget.position - turnRoot.position;
                worldDir.y = 0f;
                if (worldDir.sqrMagnitude > 0.04f)
                {
                    Quaternion parentInv = turnRoot.parent != null ? Quaternion.Inverse(turnRoot.parent.rotation) : Quaternion.identity;
                    Quaternion targetLocal = parentInv * Quaternion.LookRotation(worldDir.normalized, Vector3.up);
                    float angle = Quaternion.Angle(_homeLocalRotation, targetLocal);
                    if (angle > maxTalkYawOffsetDegrees && angle > 0.01f)
                    {
                        desiredLocal = Quaternion.Slerp(_homeLocalRotation, targetLocal, maxTalkYawOffsetDegrees / angle);
                    }
                    else
                    {
                        desiredLocal = targetLocal;
                    }
                }
            }

            turnRoot.localRotation = Quaternion.Slerp(turnRoot.localRotation, desiredLocal, Time.deltaTime * turnSmoothSpeed);
        }
    }

    private void ScheduleNextLook()
    {
        _nextLookAt = Time.time + Random.Range(minLookInterval, maxLookInterval);
    }
}
