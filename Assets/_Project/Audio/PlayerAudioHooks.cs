using UnityEngine;

/// <summary>
/// Component เสียงแอคชันสำหรับตัวละครผู้เล่น (ติดแยกอิสระบน Greek9.prefab โดยไม่แก้ไข Logic ของ PlayerCombat):
///   - เชื่อม Event ที่มีอยู่แล้วของ Local Player เท่านั้น (AttackPerformed, HitLanded, BlockImpacted, ParrySucceeded, ProgressionChanged, DeathStateChanged, Dodge)
///   - ทำงานเฉพาะ Local Player (0 CPU และไม่รั่วเสียงข้ามเครื่องบน Remote Players 4–10 คน!)
///   - เชื่อมระดับเสียงตรงกับแถบ Setting (SFX Volume × Master Volume) ผ่าน GameAudioManager.VolumeChanged
///   - สามารถลากคลิปเสียงมาใส่ใน GameAudioLibrary.asset (ส่วนกลาง) หรือใส่ Override เฉพาะตัวละครใน Inspector ได้ทันที
/// </summary>
[DisallowMultipleComponent]
public sealed class PlayerAudioHooks : MonoBehaviour
{
    [Header("Player 3D AudioSource (เชื่อมกับ SFX Volume × Master อัตโนมัติ)")]
    [SerializeField] private AudioSource playerSfxSource;

    [Header("Optional Per-Character Clip Overrides (ปล่อยว่างเพื่อใช้ไฟล์จาก GameAudioLibrary.asset)")]
    [SerializeField] private AudioClip overrideSwordSwing;
    [SerializeField] private AudioClip overrideSwordHit;
    [SerializeField] private AudioClip overrideBlockHit;
    [SerializeField] private AudioClip overridePerfectParry;
    [SerializeField] private AudioClip overrideDodgeRoll;
    [SerializeField] private AudioClip overrideLevelUp;
    [SerializeField] private AudioClip overridePlayerDeath;

    [Header("Optional Aurelia Skill Clip Overrides (ปล่อยว่างเพื่อใช้ไฟล์จาก GameAudioLibrary.asset)")]
    [SerializeField] private AudioClip overrideSkill1Swing;
    [SerializeField] private AudioClip overrideSkill2Slam;
    [SerializeField] private AudioClip overrideSkillEmpoweredCast;
    [SerializeField] private AudioClip overrideValorFullReady;
    [SerializeField] private AudioClip overrideSunderApply;

    public AudioSource PlayerSfxSource => playerSfxSource;

    private PlayerCombat _combat;
    private PlayerCapsule _capsule;
    private PlayerSkillController _skills;
    private PlayerAnimationDriver _animDriver;
    private Animator _cachedAnimator;
    private Transform _leftFootBone;
    private Transform _rightFootBone;
    private bool _hasFootBones;
    private bool _leftFootInAir;
    private bool _rightFootInAir;
    private float _restFootY = -1f;
    private float _observedMaxLift = 0.08f;
    private float _prevLeftY;
    private float _prevRightY;
    private float _prevLeftVelY;
    private float _prevRightVelY;
    private bool _hasPrevFootSamples;
    private int _lastSteppedSide; // -1 = left, +1 = right, 0 = none
    private float _lastSurfaceSampleAt = -10f;
    private bool _cachedOnGrass;
    private bool _pendingSurfaceGrass;
    private int _surfaceConfirmCount;
    private bool _boundToLocal;
    private bool _wasDodging;
    private int _lastKnownLevel = -1;
    private float _nextFootstepAt;
    private float _lastAnimCyclePhase = -1f;
    private int _lastAnimStateHash;
    private float _nextHeartbeatAt;
    private Vector3 _lastFootPos;
    private bool _hasFootPos;
    private float _lastPlanarSpeed;
    private readonly RaycastHit[] _groundHitBuffer = new RaycastHit[8];

    private void Awake()
    {
        _combat = GetComponent<PlayerCombat>();
        _capsule = GetComponent<PlayerCapsule>();
        _skills = GetComponent<PlayerSkillController>();
        _animDriver = GetComponent<PlayerAnimationDriver>();
        EnsureAudioSource();
        SyncVolumeFromSettings();
    }

    private void OnEnable()
    {
        GameAudioManager.VolumeChanged += SyncVolumeFromSettings;
        SyncVolumeFromSettings();
    }

    private void OnDisable()
    {
        GameAudioManager.VolumeChanged -= SyncVolumeFromSettings;
        UnbindCombatEvents();
    }

    private void Update()
    {
        if (_combat == null) return;
        if (!_combat.IsSpawned) return;

        // ทำงานเฉพาะ Local Player เท่านั้น เพื่อป้องกันเสียงซ้ำซ้อนและประหยัด CPU สำหรับห้อง 4–10 คน
        if (!_combat.IsLocallyControlled)
        {
            if (_boundToLocal) UnbindCombatEvents();
            return;
        }

        if (!_boundToLocal)
        {
            BindCombatEvents();
        }

        // ตรวจขอบขาขึ้นของ Dodge Roll แบบ Read-Only
        bool dodging = _combat.IsDodging;
        if (dodging && !_wasDodging)
        {
            PlayActionClip(overrideDodgeRoll, GameSfxCue.DodgeRoll);
        }
        _wasDodging = dodging;

        // คำนวณความเร็วการเดินแนวราบ (ใช้ร่วมกับ LateUpdate ตัวจับกระดูกเท้า)
        Vector3 curPos = transform.position;
        float dt = Mathf.Max(0.001f, Time.deltaTime);
        float planarSpeed = 0f;
        if (_hasFootPos)
        {
            Vector3 d = curPos - _lastFootPos;
            d.y = 0f;
            float dist = d.magnitude;
            if (dist < 3.0f) // ข้ามกรณีเทเลพอร์ต/วาร์ป
                planarSpeed = dist / dt;
        }
        _lastFootPos = curPos;
        _hasFootPos = true;
        _lastPlanarSpeed = planarSpeed;

        // เสียงหัวใจเต้นเตือนเมื่อพลังชีวิตต่ำกว่า 28%
        if (!_combat.IsDead && _combat.MaxHealth > 0 && ((float)_combat.NetworkHealth / _combat.MaxHealth) <= 0.28f && Time.time >= _nextHeartbeatAt)
        {
            _nextHeartbeatAt = Time.time + 0.95f;
            GameAudioManager.PlayLowHpHeartbeat();
        }
    }

    private void LateUpdate()
    {
        if (_combat == null || !_combat.IsSpawned || !_combat.IsLocallyControlled) return;
        if (_capsule == null) return;

        EnsureFootBonesResolved();

        float rootY = transform.position.y;
        bool grounded = _capsule.IsGrounded && !_combat.IsDead;

        // คาลิเบรตความสูงเท้าขณะยืนนิ่ง (Idle) อัตโนมัติ แม่นยำทั้ง Aurelia ตัวสูงและ Elara ตัวเล็ก!
        if (grounded && _lastPlanarSpeed < 0.08f && !_combat.IsDodging && !_combat.IsAttackLocked && _hasFootBones && _leftFootBone != null && _rightFootBone != null)
        {
            float idleFootY = Mathf.Min(_leftFootBone.position.y - rootY, _rightFootBone.position.y - rootY);
            _restFootY = _restFootY < 0f ? idleFootY : Mathf.Lerp(_restFootY, idleFootY, Mathf.Clamp01(Time.deltaTime * 6f));
        }

        bool isLocomoting = grounded && _lastPlanarSpeed > 0.65f && !_combat.IsDodging && !_combat.IsAttackLocked && IsInLocomotionAnimatorState();
        if (!isLocomoting)
        {
            _leftFootInAir = false;
            _rightFootInAir = false;
            _hasPrevFootSamples = false;
            _lastSteppedSide = 0;
            _lastAnimCyclePhase = -1f;
            return;
        }

        bool isSprinting = _capsule.IsSprinting;
        bool isCrouching = _capsule.IsCrouching;
        float minGap = isSprinting ? 0.19f : (isCrouching ? 0.34f : 0.25f);
        int steppedSide = 0;

        // 1) โหมดหลัก: จับกระดูกข้อเท้า LeftFoot / RightFoot จริงหลัง Animator ประมวลผล + บังคับสลับ ซ้าย <-> ขวา 100%
        if (_hasFootBones && _leftFootBone != null && _rightFootBone != null)
        {
            float dt = Mathf.Max(0.001f, Time.deltaTime);
            float leftY = _leftFootBone.position.y - rootY;
            float rightY = _rightFootBone.position.y - rootY;

            float lowFoot = Mathf.Min(leftY, rightY);
            if (_restFootY < 0f)
                _restFootY = lowFoot;
            else if (lowFoot < _restFootY)
                _restFootY = Mathf.Lerp(_restFootY, lowFoot, 0.35f);

            float leftLift = Mathf.Max(0f, leftY - _restFootY);
            float rightLift = Mathf.Max(0f, rightY - _restFootY);
            float curMaxLift = Mathf.Max(leftLift, rightLift);
            if (curMaxLift > _observedMaxLift)
                _observedMaxLift = Mathf.Lerp(_observedMaxLift, Mathf.Min(curMaxLift, 0.55f), Mathf.Clamp01(dt * 8f));
            else
                _observedMaxLift = Mathf.Lerp(_observedMaxLift, Mathf.Max(curMaxLift, 0.045f), Mathf.Clamp01(dt * 0.8f));

            // เกณฑ์ยกเท้า/วางเท้าปรับตามความสูงการยกจริงของทั้ง Aurelia และ Elara (เดินช้ายกต่ำ, วิ่งเร็วยกสูง)
            float liftThreshold = Mathf.Max(0.026f, _observedMaxLift * 0.44f);
            float plantThreshold = Mathf.Max(0.012f, _observedMaxLift * 0.20f);

            float leftVelY = _hasPrevFootSamples ? (leftY - _prevLeftY) / dt : 0f;
            float rightVelY = _hasPrevFootSamples ? (rightY - _prevRightY) / dt : 0f;

            if (_hasPrevFootSamples)
            {
                // เท้าซ้าย: ยกขึ้นพ้นเกณฑ์ -> วางลงแตะพื้นหรือถึงจุดต่ำสุดของวงสวิงขาลง
                if (!_leftFootInAir && leftLift >= liftThreshold && leftY > rightY + 0.005f)
                {
                    _leftFootInAir = true;
                }
                else if (_leftFootInAir)
                {
                    bool touchedFloor = leftLift <= plantThreshold && leftVelY <= 0.08f;
                    bool hitBottomTrough = _prevLeftVelY < -0.08f && leftVelY >= -0.01f && leftLift <= plantThreshold * 2.1f;
                    if (touchedFloor || hitBottomTrough)
                    {
                        _leftFootInAir = false;
                        if (_lastSteppedSide != -1 && Time.time >= _nextFootstepAt)
                        {
                            steppedSide = -1;
                            _lastSteppedSide = -1;
                            _nextFootstepAt = Time.time + minGap;
                        }
                    }
                }

                // เท้าขวา: ยกขึ้นพ้นเกณฑ์ -> วางลงแตะพื้นหรือถึงจุดต่ำสุดของวงสวิงขาลง
                if (!_rightFootInAir && rightLift >= liftThreshold && rightY > leftY + 0.005f)
                {
                    _rightFootInAir = true;
                }
                else if (_rightFootInAir)
                {
                    bool touchedFloor = rightLift <= plantThreshold && rightVelY <= 0.08f;
                    bool hitBottomTrough = _prevRightVelY < -0.08f && rightVelY >= -0.01f && rightLift <= plantThreshold * 2.1f;
                    if (touchedFloor || hitBottomTrough)
                    {
                        _rightFootInAir = false;
                        if (steppedSide == 0 && _lastSteppedSide != 1 && Time.time >= _nextFootstepAt)
                        {
                            steppedSide = 1;
                            _lastSteppedSide = 1;
                            _nextFootstepAt = Time.time + minGap;
                        }
                    }
                }
            }

            _prevLeftY = leftY;
            _prevRightY = rightY;
            _prevLeftVelY = leftVelY;
            _prevRightVelY = rightVelY;
            _hasPrevFootSamples = true;
        }
        // 2) โหมดสำรองเฉพาะกรณีโมเดลไม่มีกระดูกเท้าเลย: ซิงก์จาก Animator.normalizedTime อย่างเดียว
        else if (_cachedAnimator != null && _cachedAnimator.isActiveAndEnabled && _cachedAnimator.runtimeAnimatorController != null)
        {
            AnimatorStateInfo st = _cachedAnimator.GetCurrentAnimatorStateInfo(0);
            if (st.length > 0.15f)
            {
                float phase = st.normalizedTime - Mathf.Floor(st.normalizedTime);
                if (_lastAnimStateHash != st.fullPathHash || _lastAnimCyclePhase < 0f)
                {
                    _lastAnimStateHash = st.fullPathHash;
                    _lastAnimCyclePhase = phase;
                }
                else
                {
                    bool crossedLeft = CrossedPhase(_lastAnimCyclePhase, phase, 0.20f);
                    bool crossedRight = CrossedPhase(_lastAnimCyclePhase, phase, 0.70f);
                    _lastAnimCyclePhase = phase;
                    if ((crossedLeft || crossedRight) && Time.time >= _nextFootstepAt)
                    {
                        steppedSide = crossedLeft ? -1 : 1;
                        _lastSteppedSide = steppedSide;
                        _nextFootstepAt = Time.time + minGap;
                    }
                }
            }
        }

        if (steppedSide != 0)
        {
            Vector3 samplePos = (steppedSide < 0 && _leftFootBone != null)
                ? new Vector3(_leftFootBone.position.x, rootY, _leftFootBone.position.z)
                : ((steppedSide > 0 && _rightFootBone != null)
                    ? new Vector3(_rightFootBone.position.x, rootY, _rightFootBone.position.z)
                    : transform.position);
            bool onGrass = SampleStableIsOnGrass(samplePos);
            GameAudioManager.PlayFootstep(isSprinting, onGrass, steppedSide, isCrouching);
        }
    }

    private bool IsInLocomotionAnimatorState()
    {
        if (_cachedAnimator == null || !_cachedAnimator.isActiveAndEnabled || _cachedAnimator.runtimeAnimatorController == null)
            return true;

        AnimatorStateInfo st = _cachedAnimator.GetCurrentAnimatorStateInfo(0);
        // อนุญาตเฉพาะสถานะเดิน/วิ่ง/ย่อง (ข้ามท่าโจมตี, ร่ายเวท, กระโดด, ตก, เสียหลัก, ตาย)
        if (st.IsName("Locomotion") || st.IsName("Great Sword Locomotion") || st.IsName("Cast Locomotion") ||
            st.IsName("Crouch Move") || st.IsName("Crouch Locomotion") || st.IsName("Walk") || st.IsName("Run"))
            return true;
        if (st.IsName("Unarmed Idle") || st.IsName("Great Sword Idle") || st.IsName("Crouch Idle") ||
            st.IsName("Jump Start") || st.IsName("Fall") || st.IsName("Death") || st.IsName("Guard Break"))
            return false;
        return !_combat.IsAttackLocked;
    }

    private void EnsureFootBonesResolved()
    {
        Animator liveAnim = FindBestRiggedAnimator();
        if (liveAnim == _cachedAnimator && (_hasFootBones || _cachedAnimator != null))
            return;

        _cachedAnimator = liveAnim;
        _leftFootBone = null;
        _rightFootBone = null;
        _hasFootBones = false;
        _restFootY = -1f;
        _observedMaxLift = 0.08f;
        _leftFootInAir = false;
        _rightFootInAir = false;
        _hasPrevFootSamples = false;
        _lastSteppedSide = 0;

        if (_cachedAnimator == null) return;

        // ใช้ข้อเท้า/ส้นเท้า (LeftFoot / RightFoot) แทน Toes เพื่อไม่ให้เกิดจังหวะแตะซ้ำตอนเหยียบส้น+ดีดปลายเท้า!
        if (_cachedAnimator.isHuman)
        {
            _leftFootBone = _cachedAnimator.GetBoneTransform(HumanBodyBones.LeftFoot)
                            ?? _cachedAnimator.GetBoneTransform(HumanBodyBones.LeftToes);
            _rightFootBone = _cachedAnimator.GetBoneTransform(HumanBodyBones.RightFoot)
                             ?? _cachedAnimator.GetBoneTransform(HumanBodyBones.RightToes);
        }

        if (_leftFootBone == null || _rightFootBone == null)
        {
            Transform[] allBones = _cachedAnimator.GetComponentsInChildren<Transform>(true);
            for (int i = 0; i < allBones.Length; i++)
            {
                string n = allBones[i].name;
                if (_leftFootBone == null && IsLeftFootName(n)) _leftFootBone = allBones[i];
                else if (_rightFootBone == null && IsRightFootName(n)) _rightFootBone = allBones[i];
            }
        }

        _hasFootBones = _leftFootBone != null && _rightFootBone != null;
    }

    private Animator FindBestRiggedAnimator()
    {
        if (_animDriver != null && _animDriver.Animator != null &&
            _animDriver.Animator.isActiveAndEnabled &&
            _animDriver.Animator.runtimeAnimatorController != null &&
            _animDriver.Animator.isHuman)
        {
            return _animDriver.Animator;
        }

        Animator[] all = GetComponentsInChildren<Animator>(true);
        Animator best = null;
        int bestScore = -1;
        for (int i = 0; i < all.Length; i++)
        {
            Animator a = all[i];
            if (a == null || !a.gameObject.activeInHierarchy || !a.enabled) continue;
            int score = 0;
            if (a.runtimeAnimatorController != null) score += 4;
            if (a.avatar != null && a.avatar.isValid) score += 4;
            if (a.isHuman) score += 8;
            if (score > bestScore)
            {
                bestScore = score;
                best = a;
            }
        }
        return best;
    }

    private static bool IsLeftFootName(string n)
    {
        if (string.IsNullOrEmpty(n)) return false;
        bool isFoot = ContainsAny(n, "foot", "ankle");
        bool isLeft = ContainsAny(n, "left", "_l", ".l", "l_", " l ");
        return isFoot && isLeft;
    }

    private static bool IsRightFootName(string n)
    {
        if (string.IsNullOrEmpty(n)) return false;
        bool isFoot = ContainsAny(n, "foot", "ankle");
        bool isRight = ContainsAny(n, "right", "_r", ".r", "r_", " r ");
        return isFoot && isRight;
    }

    private static bool CrossedPhase(float prev, float curr, float target)
    {
        if (curr >= prev)
            return prev < target && curr >= target;
        return prev < target || curr >= target;
    }

    private bool SampleStableIsOnGrass(Vector3 footOrigin)
    {
        bool rawGrass = DetectIsStandingOnGrass(footOrigin);
        if (Time.time - _lastSurfaceSampleAt > 1.2f)
        {
            // เริ่มเดินใหม่ ใช้ค่าจริงทันที
            _cachedOnGrass = rawGrass;
            _pendingSurfaceGrass = rawGrass;
            _surfaceConfirmCount = 0;
        }
        else if (rawGrass == _cachedOnGrass)
        {
            _surfaceConfirmCount = 0;
        }
        else if (rawGrass == _pendingSurfaceGrass)
        {
            _surfaceConfirmCount++;
            if (_surfaceConfirmCount >= 1)
            {
                _cachedOnGrass = rawGrass;
                _surfaceConfirmCount = 0;
            }
        }
        else
        {
            _pendingSurfaceGrass = rawGrass;
            _surfaceConfirmCount = 0;
            // หากก้าวขึ้นถนนแข็งในเมืองให้สลับเป็น Ground ทันทีไม่ค้างเสียงหญ้า
            if (!rawGrass) _cachedOnGrass = false;
        }
        _lastSurfaceSampleAt = Time.time;
        return _cachedOnGrass;
    }

    /// <summary>
    /// ตรวจสอบพื้นผิวใต้เท้าแบบแม่นยำระดับ Submesh/Triangle (รองรับ FinalTestv1.fbx ที่มีหลาย Material ใน Mesh เดียว):
    /// - หากมีแผ่นถนน/หินซ้อนทับเหนือพื้นหญ้าในระยะ 0.15 ม. จะให้สิทธิ์พื้นแข็ง (Ground) ก่อนเสมอ
    /// - ตรวจทั้งชื่อ Object/Parent, Terrain Splatmap, Material ประจำ Submesh (triangleIndex), Texture2D (ถ้าอ่านได้) และสี _BaseColor
    /// </summary>
    private bool DetectIsStandingOnGrass(Vector3 footOrigin)
    {
        int count = Physics.RaycastNonAlloc(footOrigin + Vector3.up * 0.60f, Vector3.down, _groundHitBuffer, 2.2f, ~0, QueryTriggerInteraction.Ignore);
        float highestY = float.NegativeInfinity;
        int bestIdx = -1;

        for (int i = 0; i < count; i++)
        {
            Collider col = _groundHitBuffer[i].collider;
            if (col == null || col.transform.IsChildOf(transform)) continue;
            Renderer r = col.GetComponent<Renderer>();
            if (r != null && !r.enabled) continue;
            if (_groundHitBuffer[i].point.y > highestY)
            {
                highestY = _groundHitBuffer[i].point.y;
                bestIdx = i;
            }
        }

        if (bestIdx < 0) return false;

        // หากมีหลาย Collider ซ้อนกันใกล้ระดับเท้า (เช่น ถนนปูทับหญ้าในระยะ 0.15 ม.) ถ้ามีชิ้นใดเป็นพื้นแข็ง/ถนน ให้ถือเป็น Ground ทันที
        for (int i = 0; i < count; i++)
        {
            Collider col = _groundHitBuffer[i].collider;
            if (col == null || col.transform.IsChildOf(transform)) continue;
            if (highestY - _groundHitBuffer[i].point.y > 0.15f) continue;
            int classify = ClassifyHitSurface(_groundHitBuffer[i]);
            if (classify == 0) return false; // ระบุชัดเจนว่าเป็นถนน/หิน/พื้นแข็ง
        }

        return ClassifyHitSurface(_groundHitBuffer[bestIdx]) == 1;
    }

    /// <summary>คืนค่า: 0 = พื้นแข็ง/ถนน/หิน (Ground), 1 = หญ้า (Grass), -1 = ไม่แน่ใจ</summary>
    private static int ClassifyHitSurface(RaycastHit hit)
    {
        Collider col = hit.collider;
        if (col == null) return -1;

        // 1) เช็กชื่อ Object และ Parent (พื้นแข็ง/ถนน/หิน/สะพาน/ท่าเรือ/ลานบอส)
        string objName = col.name;
        string parentName = col.transform.parent != null ? col.transform.parent.name : string.Empty;
        if (ContainsAny(objName, "road", "path", "street", "stone", "cobble", "brick", "tile", "floor", "wood", "bridge", "plaza", "pave", "sidewalk", "stair", "concrete", "castle", "courtyard", "gate", "wall", "pier", "dock", "keep", "arena", "temple", "altar", "house", "tent", "palisade", "camp"))
            return 0;
        if (ContainsAny(parentName, "road", "path", "street", "bridge", "plaza", "sidewalk", "stair", "building", "house", "castle", "keep", "arena", "fishing_pier", "bandit_camp"))
            return 0;
        if (ContainsAny(objName, "grass", "lawn", "meadow", "turf"))
            return 1;

        // 2) เช็ก Unity Terrain Splatmap
        if (col is TerrainCollider)
        {
            Terrain terrain = col.GetComponent<Terrain>();
            if (terrain != null && terrain.terrainData != null && terrain.terrainData.alphamapLayers > 0)
            {
                TerrainData td = terrain.terrainData;
                Vector3 rel = hit.point - terrain.transform.position;
                int mapX = Mathf.Clamp(Mathf.RoundToInt((rel.x / td.size.x) * (td.alphamapWidth - 1)), 0, td.alphamapWidth - 1);
                int mapZ = Mathf.Clamp(Mathf.RoundToInt((rel.z / td.size.z) * (td.alphamapHeight - 1)), 0, td.alphamapHeight - 1);
                float[,,] alpha = td.GetAlphamaps(mapX, mapZ, 1, 1);
                int dominant = 0;
                float maxW = -1f;
                for (int l = 0; l < td.alphamapLayers; l++)
                {
                    if (alpha[0, 0, l] > maxW) { maxW = alpha[0, 0, l]; dominant = l; }
                }
                if (td.terrainLayers != null && dominant < td.terrainLayers.Length && td.terrainLayers[dominant] != null)
                {
                    return ContainsAny(td.terrainLayers[dominant].name, "grass", "lawn", "meadow", "green") ? 1 : 0;
                }
            }
        }

        // 3) เช็ก Material ประจำ Submesh จาก triangleIndex + GPU Grass Instancer (รองรับแผนที่ V4 ที่พื้นเป็น Baked Texture เดียว!)
        Material mat = ResolveMaterialAtHit(hit);
        if (mat != null)
        {
            if (ContainsAny(mat.name, "road", "path", "stone", "concrete", "brick", "wood", "sand", "dirt", "rock", "pave", "floor", "grey", "gray", "asphalt", "cobble", "plaza", "marble", "carpet"))
                return 0;
            if (ContainsAny(mat.name, "grass", "lawn", "meadow", "turf", "foliage", "green"))
                return 1;

            // ตรวจว่ามีกอหญ้าจริงจาก GrassGPUInstancer ใต้เท้าหรือไม่ (แม่นยำ 100% บน MMORPG_WorldMap V4 แม้ Texture ไม่เปิด Read/Write!)
            if (GrassGPUInstancer.IsNearAnyGrass(hit.point, 1.85f))
                return 1;

            // ตรวจสีจาก _BaseColor / _Color + พิกเซลจริงจาก _BaseMap / mainTexture (เช่น Terrain_BaseColor 2.png)
            Color c = mat.HasProperty("_BaseColor") ? mat.GetColor("_BaseColor")
                    : (mat.HasProperty("_Color") ? mat.GetColor("_Color") : Color.gray);

            Texture tex = mat.HasProperty("_BaseMap") ? mat.GetTexture("_BaseMap") : mat.mainTexture;
            if (tex is Texture2D t2d && t2d.isReadable && !IsCrunchCompressed(t2d.format))
            {
                Vector2 uv = hit.textureCoord;
                c *= t2d.GetPixelBilinear(uv.x, uv.y);
            }

            // V4 หญ้าเขียวสดมีค่า G สูงกว่า R และสูงกว่า B ชัดเจน (ส่วนถนน/ทราย/ดินจะมี R >= G หรือใกล้เคียง B)
            if (c.g > 0.22f && c.g > c.r * 1.08f && c.g > c.b * 1.25f)
                return 1;
            return 0;
        }

        if (GrassGPUInstancer.IsNearAnyGrass(hit.point, 1.75f))
            return 1;

        return -1;
    }

    private static bool IsCrunchCompressed(TextureFormat fmt)
    {
        return fmt == TextureFormat.DXT1Crunched
            || fmt == TextureFormat.DXT5Crunched
            || fmt == TextureFormat.ETC_RGB4Crunched
            || fmt == TextureFormat.ETC2_RGBA8Crunched;
    }

    private static Material ResolveMaterialAtHit(RaycastHit hit)
    {
        Renderer rend = hit.collider.GetComponent<Renderer>();
        if (rend == null) return null;
        Material[] mats = rend.sharedMaterials;
        if (mats == null || mats.Length == 0) return null;
        if (mats.Length == 1 || hit.triangleIndex < 0) return mats[0];

        Mesh mesh = null;
        if (hit.collider is MeshCollider mc && mc.sharedMesh != null)
            mesh = mc.sharedMesh;
        else
        {
            var mf = hit.collider.GetComponent<MeshFilter>();
            if (mf != null) mesh = mf.sharedMesh;
        }

        if (mesh != null && mesh.subMeshCount > 1)
        {
            int idxStart = hit.triangleIndex * 3;
            int subCount = Mathf.Min(mesh.subMeshCount, mats.Length);
            for (int s = 0; s < subCount; s++)
            {
                var desc = mesh.GetSubMesh(s);
                if (idxStart >= desc.indexStart && idxStart < desc.indexStart + desc.indexCount)
                    return mats[s];
            }
        }

        return mats[0];
    }

    private static bool ContainsAny(string text, params string[] keywords)
    {
        if (string.IsNullOrEmpty(text)) return false;
        for (int i = 0; i < keywords.Length; i++)
        {
            if (text.IndexOf(keywords[i], System.StringComparison.OrdinalIgnoreCase) >= 0)
                return true;
        }
        return false;
    }

    public void EnsureAudioSource()
    {
        if (playerSfxSource == null)
        {
            playerSfxSource = GetComponent<AudioSource>();
            if (playerSfxSource == null)
            {
                playerSfxSource = gameObject.AddComponent<AudioSource>();
            }
        }

        playerSfxSource.playOnAwake = false;
        playerSfxSource.loop = false;
        playerSfxSource.spatialBlend = 0.35f; // ผสม 2D/3D เล็กน้อยเพื่อให้เสียงชัดทั้งมุมกล้องใกล้และไกล
        playerSfxSource.minDistance = 2f;
        playerSfxSource.maxDistance = 22f;

        if (GameAudioManager.Instance != null && GameAudioManager.Instance.SfxMixerGroup != null)
        {
            playerSfxSource.outputAudioMixerGroup = GameAudioManager.Instance.SfxMixerGroup;
        }
    }

    public void SyncVolumeFromSettings()
    {
        if (playerSfxSource == null) return;
        // AudioListener.volume คุม Master อยู่แล้ว ตัว AudioSource จึงใช้ค่า SfxVolume (ไม่คูณ Master ซ้ำ 2 รอบ!)
        playerSfxSource.volume = GameAudioManager.SfxVolume;
    }

    private void BindCombatEvents()
    {
        if (_combat == null || _boundToLocal) return;
        _boundToLocal = true;
        _lastKnownLevel = _combat.ClampedLevel;

        _combat.AttackPerformed += OnAttackPerformed;
        _combat.HitLanded += OnHitLanded;
        _combat.BlockImpacted += OnBlockImpacted;
        _combat.ParrySucceeded += OnParrySucceeded;
        _combat.ProgressionChanged += OnProgressionChanged;
        _combat.DeathStateChanged += OnDeathStateChanged;

        if (_skills == null) _skills = GetComponent<PlayerSkillController>();
        if (_skills != null)
        {
            _skills.SkillCastStarted += OnSkillCastStarted;
            _skills.ValorOverdriveReady += OnValorOverdriveReady;
            _skills.SunderApplied += OnSunderApplied;
        }
    }

    private void UnbindCombatEvents()
    {
        if (_combat == null || !_boundToLocal) return;
        _boundToLocal = false;

        _combat.AttackPerformed -= OnAttackPerformed;
        _combat.HitLanded -= OnHitLanded;
        _combat.BlockImpacted -= OnBlockImpacted;
        _combat.ParrySucceeded -= OnParrySucceeded;
        _combat.ProgressionChanged -= OnProgressionChanged;
        _combat.DeathStateChanged -= OnDeathStateChanged;

        if (_skills != null)
        {
            _skills.SkillCastStarted -= OnSkillCastStarted;
            _skills.ValorOverdriveReady -= OnValorOverdriveReady;
            _skills.SunderApplied -= OnSunderApplied;
        }
    }

    private void OnAttackPerformed(PlayerAttackKind kind, int comboStep)
    {
        if (_combat != null && _combat.IsMageCaster)
        {
            GameAudioManager.Play(GameSfxCue.MageBoltCast);
            return;
        }
        PlayActionClip(overrideSwordSwing, GameSfxCue.SwordSwing);
    }

    private void OnHitLanded(EnemyNPC target, int damage, bool isCrit)
    {
        if (_combat != null && _combat.IsMageCaster)
        {
            GameAudioManager.Play(GameSfxCue.MageBoltHit);
            return;
        }
        if (overrideSwordHit != null && playerSfxSource != null)
        {
            if (GameAudioManager.SfxVolume <= 0.001f) return;
            playerSfxSource.volume = GameAudioManager.SfxVolume;
            playerSfxSource.pitch = isCrit ? Random.Range(0.84f, 0.92f) : Random.Range(0.95f, 1.05f);
            playerSfxSource.PlayOneShot(overrideSwordHit, 1f);
            return;
        }
        GameAudioManager.PlayCombatHit(isCrit);
    }

    private void OnBlockImpacted(int reducedDamage)
    {
        PlayActionClip(overrideBlockHit, GameSfxCue.BlockHit);
    }

    private void OnParrySucceeded(EnemyNPC attacker)
    {
        PlayActionClip(overridePerfectParry, GameSfxCue.PerfectParry);
    }

    private void OnProgressionChanged()
    {
        if (_combat == null || !_combat.IsSpawned) return;
        int cur = _combat.ClampedLevel;
        if (_lastKnownLevel > 0 && cur > _lastKnownLevel)
        {
            PlayActionClip(overrideLevelUp, GameSfxCue.LevelUp);
        }
        _lastKnownLevel = cur;
    }

    private void OnDeathStateChanged(bool dead)
    {
        if (dead)
        {
            PlayActionClip(overridePlayerDeath, GameSfxCue.PlayerDeath);
        }
    }

    private void OnSkillCastStarted(SkillSlotIndex slot, bool empowered)
    {
        if (empowered)
        {
            PlayActionClip(overrideSkillEmpoweredCast, GameSfxCue.SkillEmpoweredCast);
        }
        bool isMage = _combat != null && _combat.IsMageCaster;
        if (slot == SkillSlotIndex.Skill1)
        {
            if (isMage) GameAudioManager.Play(GameSfxCue.MageNovaCast);
            else PlayActionClip(overrideSkill1Swing, GameSfxCue.Skill1Swing);
        }
        else if (slot == SkillSlotIndex.Skill2)
        {
            if (isMage) GameAudioManager.Play(GameSfxCue.MageCometCast);
            else PlayActionClip(overrideSkill2Slam, GameSfxCue.Skill2Slam);
        }
        else
        {
            GameAudioManager.PlaySkill3(isMage);
        }
    }

    private void OnValorOverdriveReady()
    {
        PlayActionClip(overrideValorFullReady, GameSfxCue.ValorFullReady);
    }

    private void OnSunderApplied(EnemyNPC target)
    {
        PlayActionClip(overrideSunderApply, GameSfxCue.SunderApply);
    }

    private void PlayActionClip(AudioClip overrideClip, GameSfxCue fallbackCue)
    {
        if (overrideClip != null && playerSfxSource != null)
        {
            if (GameAudioManager.SfxVolume <= 0.001f) return;
            playerSfxSource.volume = GameAudioManager.SfxVolume;
            playerSfxSource.pitch = Random.Range(0.95f, 1.05f);
            playerSfxSource.PlayOneShot(overrideClip, 1f);
            return;
        }

        // หากไม่ได้ตั้ง Override เฉพาะตัวละคร จะดึงจาก GameAudioLibrary.asset ผ่าน GameAudioManager อัตโนมัติ (เงียบ 0 Error ถ้ายังว่าง)
        GameAudioManager.Play(fallbackCue);
    }
}
