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
    private bool _boundToLocal;
    private bool _wasDodging;
    private int _lastKnownLevel = -1;
    private float _nextFootstepAt;
    private float _nextHeartbeatAt;
    private Vector3 _lastFootPos;
    private bool _hasFootPos;

    private void Awake()
    {
        _combat = GetComponent<PlayerCombat>();
        _capsule = GetComponent<PlayerCapsule>();
        _skills = GetComponent<PlayerSkillController>();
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

        // เสียงฝีเท้าตามจังหวะเดิน/วิ่งเมื่อยืนบนพื้น (0 Allocation)
        Vector3 curPos = transform.position;
        float dt = Mathf.Max(0.001f, Time.deltaTime);
        float planarSpeed = 0f;
        if (_hasFootPos)
        {
            Vector3 d = curPos - _lastFootPos;
            d.y = 0f;
            planarSpeed = d.magnitude / dt;
        }
        _lastFootPos = curPos;
        _hasFootPos = true;

        if (_capsule != null && _capsule.IsGrounded && planarSpeed > 1.4f && !_combat.IsDead && !dodging && Time.time >= _nextFootstepAt)
        {
            _nextFootstepAt = Time.time + (_capsule.IsSprinting ? 0.33f : 0.46f);
            GameAudioManager.PlayFootstep(_capsule.IsSprinting);
        }

        // เสียงหัวใจเต้นเตือนเมื่อพลังชีวิตต่ำกว่า 28%
        if (!_combat.IsDead && _combat.MaxHealth > 0 && ((float)_combat.NetworkHealth / _combat.MaxHealth) <= 0.28f && Time.time >= _nextHeartbeatAt)
        {
            _nextHeartbeatAt = Time.time + 0.95f;
            GameAudioManager.PlayLowHpHeartbeat();
        }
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
