using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

/// <summary>Anything the player can lock onto.</summary>
public interface ILockTarget
{
    Transform LockPoint { get; }
    bool IsLockable { get; }
    string LockName { get; }
}

/// <summary>
/// ระบบล็อกเป้าหมายสำหรับผู้เล่น Local (ใช้คลิกเมาส์กลาง Middle Mouse Button เท่านั้น — ตัดปุ่ม Q ออกทั้งหมด):
///   - ค้นหาศัตรูที่เหมาะสมที่สุดในระยะและมุมกล้องที่มีเส้นสายตาชัดเจน
///   - สั่ง PlayerFollowCamera เข้าสู่โหมดล็อกเป้า และให้ PlayerCapsule หันหน้าเข้าหาเป้าหมายพร้อมเดิน Strafe
///   - ปลดล็อกอัตโนมัติเมื่อเป้าหมายตาย, หลุดระยะ, เก็บดาบ, เข้าเขตปลอดภัย หรือผู้เล่นตาย
/// </summary>
[RequireComponent(typeof(PlayerCombat))]
[RequireComponent(typeof(PlayerCapsule))]
public class TargetLockSystem : MonoBehaviour
{
    [Header("Acquisition")]
    [Min(1f)] [SerializeField] private float lockRange = 20f;
    [Tooltip("Lose the lock beyond this distance (must be larger than lockRange to avoid flicker).")]
    [Min(1f)] [SerializeField] private float breakRange = 28f;
    [Tooltip("Full cone angle in degrees, measured around the camera's forward direction.")]
    [Range(10f, 360f)] [SerializeField] private float coneAngle = 110f;
    [SerializeField] private bool requireLineOfSight = true;
    [SerializeField] private LayerMask lineOfSightMask = ~0;
    [SerializeField] private float eyeHeight = 1.4f;

    [Header("Indicator")]
    [SerializeField] private Color indicatorColor = new Color(1f, 0.85f, 0.1f, 1f);

    public ILockTarget CurrentTarget { get; private set; }
    public bool IsLocked => CurrentTarget != null;

    private PlayerCombat _combat;
    private PlayerCapsule _capsule;
    private PlayerFollowCamera _camera;
    private bool _subscribed;

    // องค์ประกอบ uGUI ของเป้าล็อกศัตรู (Zero-OnGUI, Zero-GC)
    private GameObject _reticleCanvasGo;
    private RectTransform _reticleCanvasRt;
    private RectTransform _reticleRoot;
    private RectTransform _reticleDiamond;
    private Image _reticleCoreDot;

    private void Awake()
    {
        _combat = GetComponent<PlayerCombat>();
        _capsule = GetComponent<PlayerCapsule>();
    }

    private void OnDestroy()
    {
        if (_combat != null && _subscribed) _combat.DeathStateChanged -= OnDeathStateChanged;
        if (IsLocked) Release("component destroyed");
        if (_reticleCanvasGo != null) Destroy(_reticleCanvasGo);
    }

    private void Update()
    {
        if (_combat == null || !_combat.IsSpawned || !_combat.IsLocallyControlled) return;

        if (!_subscribed)
        {
            _combat.DeathStateChanged += OnDeathStateChanged;
            _subscribed = true;
        }

        if (IsLocked)
        {
            if (!_combat.IsWeaponDrawn || _combat.IsInSafeZone)
                Release("weapon sheathed or entered safe zone");
            else
                ValidateTarget();
        }

        if (_combat.IsDead || GameplayInput.IsBlocked) return;

        if (PollTogglePressed())
        {
            if (IsLocked) Release("manual toggle");
            else TryAcquire();
        }
    }

    /// <summary>
    /// ตรวจจับการกดคลิกเมาส์กลาง (Middle Mouse Button / Mouse2) เท่านั้นสำหรับล็อก/ปลดล็อกเป้าหมาย (ตัดปุ่ม Q ออกถาวร)
    /// </summary>
    private static bool PollTogglePressed()
    {
        if (!Application.isFocused) return false;
        var mouse = Mouse.current;
        return mouse != null && mouse.middleButton.wasPressedThisFrame;
    }

    // ------------------------------------------------------------------ acquire / release

    public bool TryAcquire()
    {
        // ห้ามล็อกเป้าหมายเมื่ออยู่ในเขตปลอดภัยหรือยังไม่ได้ชักดาบ (โหมดสำรวจ)
        if (_combat != null && (_combat.IsInSafeZone || SafeZone.IsPointInAnySafeZone(transform.position)))
            return false;
        if (_combat != null && !_combat.IsWeaponDrawn)
        {
            _combat.NotifyWeaponMustBeDrawn();
            return false;
        }

        // คำนวณจุดระดับสายตาให้แม่นยำทั้งกรณี Pivot อยู่ที่เท้า (GreatSwordGirl) และกรณี Pivot อยู่กลางตัว
        bool isFeetPivot = _capsule != null && _capsule.CharacterVisual == transform;
        Vector3 eye = transform.position + Vector3.up * (isFeetPivot ? eyeHeight : Mathf.Max(0.4f, eyeHeight - 1f));
        Vector3 forward = ReferenceForward();
        float halfCone = coneAngle * 0.5f;

        ILockTarget best = null;
        float bestScore = float.MaxValue;

        for (int i = 0; i < EnemyNPC.All.Count; i++)
        {
            var npc = EnemyNPC.All[i];
            if (npc == null || !npc.IsLockable) continue;

            Vector3 to = npc.LockPoint.position - eye;
            float dist = to.magnitude;
            if (dist > lockRange || dist < 0.01f) continue;

            Vector3 flat = new Vector3(to.x, 0f, to.z);
            float angle = flat.sqrMagnitude < 0.0001f ? 0f : Vector3.Angle(forward, flat);
            if (angle > halfCone) continue;

            if (requireLineOfSight && !HasLineOfSight(eye, npc.transform, npc.LockPoint.position)) continue;

            // Prefer targets near the centre of the view, then closer ones.
            float score = dist + angle * 0.15f;
            if (score < bestScore) { bestScore = score; best = npc; }
        }

        // รองรับการล็อกเป้าหมายผู้เล่นฝั่งตรงข้ามในโหมด PvP ด้วยคลิกเมาส์กลางเหมือนมอนสเตอร์
        for (int i = 0; i < PlayerCombat.All.Count; i++)
        {
            var pc = PlayerCombat.All[i];
            if (pc == null || pc == _combat || !pc.IsLockable) continue;

            Vector3 lockPos = pc.LockPoint.position;
            Vector3 to = lockPos - eye;
            float dist = to.magnitude;
            if (dist > lockRange || dist < 0.01f) continue;

            Vector3 flat = new Vector3(to.x, 0f, to.z);
            float angle = flat.sqrMagnitude < 0.0001f ? 0f : Vector3.Angle(forward, flat);
            if (angle > halfCone) continue;

            if (requireLineOfSight && !HasLineOfSight(eye, pc.transform, lockPos)) continue;

            float score = dist + angle * 0.14f;
            if (score < bestScore) { bestScore = score; best = pc; }
        }

        if (best == null)
        {
            Debug.LogWarning($"[TargetLock] No valid target (range {lockRange}m, cone {coneAngle} deg, LOS {requireLineOfSight}).");
            return false;
        }

        Lock(best);
        return true;
    }

    private void Lock(ILockTarget target)
    {
        CurrentTarget = target;
        if (_capsule != null) _capsule.FacingTarget = target.LockPoint;

        var cam = GetCamera();
        if (cam != null) cam.SetLockTarget(target.LockPoint);

        float d = Vector3.Distance(transform.position, target.LockPoint.position);
        Debug.Log($"[TargetLock] LOCKED on {target.LockName} at {d:0.0}m.");
    }

    public void Release(string reason)
    {
        if (CurrentTarget == null) return;

        Debug.Log($"[TargetLock] Released {CurrentTarget.LockName} ({reason}).");
        CurrentTarget = null;
        if (_capsule != null) _capsule.FacingTarget = null;

        var cam = GetCamera();
        if (cam != null) cam.SetLockTarget(null);
    }

    private void ValidateTarget()
    {
        // Unity-null check: the target may have been destroyed (despawned) since we locked it.
        var comp = CurrentTarget as Component;
        if (comp == null) { Release("target destroyed"); return; }
        if (!CurrentTarget.IsLockable) { Release("target no longer lockable (dead)"); return; }

        float d = Vector3.Distance(transform.position, CurrentTarget.LockPoint.position);
        if (d > breakRange) Release($"target out of range ({d:0.0}m)");
    }

    private void OnDeathStateChanged(bool dead)
    {
        if (dead) Release("player died");
    }

    // ------------------------------------------------------------------ helpers

    private bool HasLineOfSight(Vector3 eye, Transform targetTransform, Vector3 targetPos)
    {
        if (!Physics.Linecast(eye, targetPos, out RaycastHit hit, lineOfSightMask, QueryTriggerInteraction.Ignore))
            return true;
        // Hitting the target itself (or something of ours) does not block.
        return hit.transform.IsChildOf(targetTransform) || hit.transform.IsChildOf(transform);
    }

    private Vector3 ReferenceForward()
    {
        var cam = MultiplayerPerformanceManager.CachedMainCamera;
        Vector3 f = cam != null ? cam.transform.forward : transform.forward;
        f.y = 0f;
        return f.sqrMagnitude < 0.0001f ? transform.forward : f.normalized;
    }

    private PlayerFollowCamera GetCamera()
    {
        if (_camera == null) _camera = FindAnyObjectByType<PlayerFollowCamera>();
        return _camera;
    }

    // ------------------------------------------------------------------ uGUI Target Lock Reticle (Zero-OnGUI)

    private void LateUpdate()
    {
        if (_combat == null || !_combat.IsLocallyControlled) return;

        bool shouldShow = IsLocked && !GameplayInput.IsBlocked;
        var cam = MultiplayerPerformanceManager.CachedMainCamera;
        var comp = CurrentTarget as Component;
        if (!shouldShow || cam == null || comp == null)
        {
            if (_reticleRoot != null && _reticleRoot.gameObject.activeSelf)
                _reticleRoot.gameObject.SetActive(false);
            return;
        }

        Vector3 sp = cam.WorldToScreenPoint(CurrentTarget.LockPoint.position + Vector3.up * 0.2f);
        if (sp.z <= 0f)
        {
            if (_reticleRoot != null && _reticleRoot.gameObject.activeSelf)
                _reticleRoot.gameObject.SetActive(false);
            return;
        }

        if (_reticleCanvasGo == null)
            BuildReticleUi();

        if (!_reticleRoot.gameObject.activeSelf)
            _reticleRoot.gameObject.SetActive(true);

        if (RectTransformUtility.ScreenPointToLocalPointInRectangle(_reticleCanvasRt, sp, null, out Vector2 localPt))
            _reticleRoot.anchoredPosition = localPt;

        float t = Time.unscaledTime;
        if (_reticleDiamond != null)
        {
            float pulse = 1f + Mathf.Sin(t * 5.2f) * 0.08f;
            _reticleDiamond.localScale = new Vector3(pulse, pulse, 1f);
            _reticleDiamond.localRotation = Quaternion.Euler(0f, 0f, 45f + t * 28f);
        }
        if (_reticleCoreDot != null)
        {
            float glow = 0.80f + Mathf.Sin(t * 7.5f) * 0.20f;
            _reticleCoreDot.color = new Color(indicatorColor.r, indicatorColor.g, indicatorColor.b, glow);
        }
    }

    private void BuildReticleUi()
    {
        _reticleCanvasGo = new GameObject("TargetLockReticleCanvas");
        _reticleCanvasGo.transform.SetParent(transform, false);
        UITheme.ConfigureCanvas(_reticleCanvasGo, UISortOrder.CombatHud, addRaycaster: false);
        _reticleCanvasRt = (RectTransform)_reticleCanvasGo.transform;

        var rootGo = new GameObject("LockReticle", typeof(RectTransform));
        rootGo.transform.SetParent(_reticleCanvasRt, false);
        _reticleRoot = (RectTransform)rootGo.transform;
        _reticleRoot.anchorMin = _reticleRoot.anchorMax = _reticleRoot.pivot = new Vector2(0.5f, 0.5f);
        _reticleRoot.sizeDelta = new Vector2(48f, 48f);

        // วงเพชรหมุนรอบจุดล็อกเป้าสไตล์ Grimoire Brass Gold
        var diamondGo = new GameObject("OuterDiamond", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        diamondGo.transform.SetParent(_reticleRoot, false);
        var diamondImg = diamondGo.GetComponent<Image>();
        Sprite ringSp = GrimoireTheme.GetSlotRoundGoldSprite();
        diamondImg.sprite = ringSp != null ? ringSp : UITheme.GetSlicedPanelSprite();
        diamondImg.type = Image.Type.Sliced;
        diamondImg.color = new Color(indicatorColor.r, indicatorColor.g, indicatorColor.b, 0.92f);
        diamondImg.raycastTarget = false;
        UITheme.AddShadow(diamondGo, 1.5f);
        _reticleDiamond = diamondImg.rectTransform;
        _reticleDiamond.anchorMin = _reticleDiamond.anchorMax = _reticleDiamond.pivot = new Vector2(0.5f, 0.5f);
        _reticleDiamond.sizeDelta = new Vector2(30f, 30f);

        // จุดศูนย์กลางเรืองแสงทอง
        var dotGo = new GameObject("CoreDot", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        dotGo.transform.SetParent(_reticleRoot, false);
        _reticleCoreDot = dotGo.GetComponent<Image>();
        _reticleCoreDot.sprite = HudIcons.GetSprite("diamond");
        _reticleCoreDot.color = indicatorColor;
        _reticleCoreDot.raycastTarget = false;
        UITheme.AddShadow(dotGo, 1.2f);
        var drt = _reticleCoreDot.rectTransform;
        drt.anchorMin = drt.anchorMax = drt.pivot = new Vector2(0.5f, 0.5f);
        drt.sizeDelta = new Vector2(11f, 11f);

        _reticleRoot.gameObject.SetActive(false);
    }

    private void OnDrawGizmos()
    {
        if (CurrentTarget == null || !(CurrentTarget as Component)) return;
        Gizmos.color = indicatorColor;
        Vector3 p = CurrentTarget.LockPoint.position;
        Gizmos.DrawWireSphere(p, 0.6f);
        Gizmos.DrawLine(transform.position + Vector3.up, p);
    }
}
