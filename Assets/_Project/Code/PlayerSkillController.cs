using System;
using System.Collections;
using System.Collections.Generic;
using Fusion;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;

public enum SkillCastRejectReason
{
    None = 0,
    NotReady = 1,
    Dead = 2,
    UiBlocked = 3,
    TextFieldFocused = 4,
    InSafeZone = 5,
    WeaponSheathed = 6,
    AlreadyCasting = 7,
    Dodging = 8,
    CooldownActive = 9,
    InsufficientStamina = 10
}

/// <summary>
/// ตัวควบคุมระบบสกิลประจำตัวละคร (Character #1: Aurelia — "The Crimson Vanguard") สำหรับ Photon Fusion Shared Mode:
///   - Skill 1 ([Q]): Crimson Cyclone (พายุคมดาบสีชาด — 360° 2-Hit AoE Cleave + Stagger + Empowered Crit & 6% Lifesteal on hit)
///   - Skill 2 ([X]): Sovereign Breaker (ทัณฑ์ผ่าปฐพี — CapsuleCast-Guarded Leap Slam + Co-op Sundered +15% DMG + Empowered Crit/Wave/Boss Stagger)
///   - Unique Resource: Aegis Valor (0..100) + Passive: Oath of the Sunblade (Valor >= 50: Light Poise & -20% Block STA; Valor 100: Empowered Skill)
///   - ออกแบบป้องกันช่องโหว่ครบถ้วน: SafeZone Lock, Drawn Lock, Cast Lock + Safety Timeout, CapsuleCast กันทะลุกำแพง, Owner-Scoped VFX ไม่รั่วข้าม Peer
/// </summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(PlayerCombat))]
public sealed class PlayerSkillController : NetworkBehaviour
{
    public static PlayerSkillController Local { get; private set; }

    [Header("Character Identity (ตัวละคร #1: Aurelia)")]
    [SerializeField] private CharacterIdentityId characterIdentity = CharacterIdentityId.Aurelia;
    [SerializeField] private string characterName = AureliaSkillCatalog.CharacterName;
    [SerializeField] private string characterTitle = AureliaSkillCatalog.CharacterTitle;

    [Header("Skill Keybinds (ไม่ชน [1-7], [E], [G], [R], [F], [C], [Ctrl], [Esc])")]
    [SerializeField] private Key skill1Key = Key.Q;
    [SerializeField] private Key skill2Key = Key.X;

    [Header("Wall-Clip & Obstacle Mask (สำหรับ Skill 2 Leap Sweep)")]
    [SerializeField] private LayerMask leapObstacleMask = ~0;

    // ------------------------------------------------------------------ Networked State (Lightweight for 4-10P FPS)

    [Networked, OnChangedRender(nameof(OnNetworkValorChanged))]
    public float NetworkValor { get; set; }

    [Networked]
    public NetworkBool NetworkIsCastingSkill { get; set; }

    // ------------------------------------------------------------------ Public Read-Only Properties & Events

    public CharacterIdentityId CharacterIdentity => characterIdentity;
    public string CharacterName => string.IsNullOrWhiteSpace(characterName) ? AureliaSkillCatalog.CharacterName : characterName;
    public string CharacterTitle => string.IsNullOrWhiteSpace(characterTitle) ? AureliaSkillCatalog.CharacterTitle : characterTitle;
    public Key Skill1Key => skill1Key;
    public Key Skill2Key => skill2Key;

    public float CurrentValor => _isSpawned ? Mathf.Clamp(NetworkValor, 0f, AureliaSkillCatalog.MaxValor) : 0f;
    public float MaxValor => AureliaSkillCatalog.MaxValor;
    public bool IsValorPoiseActive => CurrentValor >= AureliaSkillCatalog.ValorPoiseThreshold;
    public bool IsEmpoweredReady => CurrentValor >= AureliaSkillCatalog.MaxValor - 0.01f;
    public bool IsCastingSkill => _localCasting || (_isSpawned && NetworkIsCastingSkill);
    public SkillCastRejectReason LastRejectReason { get; private set; } = SkillCastRejectReason.None;

    public event Action<float, float> ValorChanged;
    public event Action<SkillSlotIndex, bool> SkillCastStarted;
    public event Action ValorOverdriveReady;
    public event Action<EnemyNPC> SunderApplied;

    // ------------------------------------------------------------------ Private State

    private PlayerCombat _combat;
    private PlayerCapsule _capsule;
    private PlayerAnimationDriver _animDriver;
    private TargetLockSystem _targetLock;
    private Rigidbody _rb;

    private bool _isSpawned;
    private bool _boundToCombat;
    private bool _localCasting;
    private float _castSafetyDeadline = -1f;
    private Coroutine _activeCastRoutine;

    private readonly float[] _skillReadyTime = new float[2];
    private readonly float[] _skillCooldownTotal = new float[2] { 7f, 11f };
    private float _lastValorCombatTime = -100f;
    private float _lastPromptTime = -10f;
    private bool _wasOverdriveReady;

    // Owner-scoped Overdrive ground halo (active strictly on this player when Valor == 100 outside SafeZone)
    private GameObject _overdriveAuraRoot;
    private Transform _overdriveAuraRing;
    private float _overdriveSpinAngle;

    // Cached shared procedural materials for lightweight URP VFX (zero material leaks!)
    private static Material _sCrimsonMat;
    private static Material _sGoldMat;
    private static Material _sShockwaveMat;
    private static readonly List<EnemyNPC> _sTargetBuffer = new List<EnemyNPC>(16);

    // ------------------------------------------------------------------ Lifecycle

    private void Awake()
    {
        _combat = GetComponent<PlayerCombat>();
        _capsule = GetComponent<PlayerCapsule>();
        _animDriver = GetComponent<PlayerAnimationDriver>();
        _targetLock = GetComponent<TargetLockSystem>();
        _rb = GetComponent<Rigidbody>();
    }

    public override void Spawned()
    {
        _isSpawned = true;
        _localCasting = false;
        _castSafetyDeadline = -1f;
        _skillReadyTime[0] = 0f;
        _skillReadyTime[1] = 0f;
        _skillCooldownTotal[0] = AureliaSkillCatalog.CrimsonCyclone.CooldownSeconds;
        _skillCooldownTotal[1] = AureliaSkillCatalog.SovereignBreaker.CooldownSeconds;

        if (Object.HasStateAuthority)
        {
            NetworkValor = 0f;
            NetworkIsCastingSkill = false;
        }

        if (IsLocallyControlled)
        {
            Local = this;
            BindCombatEvents();
        }

        EnsureOverdriveAura();
        UpdateOverdriveAuraVisual();
        ValorChanged?.Invoke(CurrentValor, MaxValor);
    }

    public override void Despawned(NetworkRunner runner, bool hasState)
    {
        ForceCancelActiveCast("despawned");
        UnbindCombatEvents();
        if (Local == this) Local = null;
        _isSpawned = false;
    }

    private void OnDisable()
    {
        ForceCancelActiveCast("disabled");
        UnbindCombatEvents();
        if (Local == this) Local = null;
    }

    private void OnDestroy()
    {
        if (_overdriveAuraRoot != null) Destroy(_overdriveAuraRoot);
        if (Local == this) Local = null;
    }

    private bool IsLocallyControlled =>
        _combat != null && _combat.IsLocallyControlled;

    // ------------------------------------------------------------------ Cooldown Queries (for HUD)

    public float GetCooldownRemaining(SkillSlotIndex slot)
    {
        int idx = (int)slot;
        if (idx < 0 || idx >= _skillReadyTime.Length) return 0f;
        return Mathf.Max(0f, _skillReadyTime[idx] - Time.time);
    }

    public float GetCooldownTotal(SkillSlotIndex slot)
    {
        int idx = (int)slot;
        if (idx < 0 || idx >= _skillCooldownTotal.Length) return 1f;
        return Mathf.Max(0.1f, _skillCooldownTotal[idx]);
    }

    public float GetCooldownNormalized(SkillSlotIndex slot)
    {
        return Mathf.Clamp01(GetCooldownRemaining(slot) / GetCooldownTotal(slot));
    }

    // ------------------------------------------------------------------ Update Loop

    private void Update()
    {
        if (!_isSpawned || _combat == null) return;

        // 1. Update Overdrive Aura visual (owner-scoped strictly to THIS player)
        UpdateOverdriveAuraVisual();

        // 2. Hard safety timeout guard: never allow IsCastingSkill to get stuck
        if (_localCasting && _castSafetyDeadline > 0f && Time.time > _castSafetyDeadline)
        {
            ForceCancelActiveCast("hard safety timeout");
        }

        if (!IsLocallyControlled) return;

        bool inSafe = _combat.IsInSafeZone || SafeZone.IsPointInAnySafeZone(transform.position);
        bool dead = _combat.IsDead;

        // 3. Cancel active skill & reset Valor immediately upon Death or SafeZone entry (Anti-Cheese)
        if (dead || inSafe)
        {
            if (_localCasting)
                ForceCancelActiveCast(dead ? "player died" : "entered safe zone");

            if (Object.HasStateAuthority && NetworkValor > 0f)
                SetAuthorityValor(0f);
        }
        else if (Object.HasStateAuthority && NetworkValor > 0f)
        {
            // Gradual decay after 10s out of combat
            if (Time.time - _lastValorCombatTime > AureliaSkillCatalog.ValorDecayDelaySeconds)
            {
                float next = Mathf.Max(0f, NetworkValor - AureliaSkillCatalog.ValorDecayPerSecond * Time.deltaTime);
                SetAuthorityValor(next);
            }
        }

        // 4. Keep Passive Oath of the Sunblade flags synced on PlayerCombat
        bool poiseActive = !dead && !inSafe && IsValorPoiseActive;
        _combat.HasSkillLightPoise = poiseActive;
        _combat.SkillBlockStaminaMultiplier = poiseActive ? AureliaSkillCatalog.ValorBlockStaminaMultiplier : 1f;

        // 5. Poll Skill Inputs ([Q] = Skill 1, [X] = Skill 2)
        if (!Application.isFocused || GameplayInput.IsBlocked || IsAnyTextFieldFocused())
            return;

        var kb = Keyboard.current;
        if (kb == null) return;

        if (kb[skill1Key].wasPressedThisFrame)
        {
            TryCastSkill(SkillSlotIndex.Skill1);
        }
        else if (kb[skill2Key].wasPressedThisFrame)
        {
            TryCastSkill(SkillSlotIndex.Skill2);
        }
    }

    // ------------------------------------------------------------------ Combat Event Hooks -> Aegis Valor

    private void BindCombatEvents()
    {
        if (_boundToCombat || _combat == null) return;
        _boundToCombat = true;
        _combat.DetailedHitLanded += OnDetailedHitLanded;
        _combat.ParrySucceeded += OnParrySucceeded;
        _combat.DeathStateChanged += OnDeathStateChanged;
    }

    private void UnbindCombatEvents()
    {
        if (!_boundToCombat || _combat == null) return;
        _boundToCombat = false;
        _combat.DetailedHitLanded -= OnDetailedHitLanded;
        _combat.ParrySucceeded -= OnParrySucceeded;
        _combat.DeathStateChanged -= OnDeathStateChanged;
    }

    private void OnDetailedHitLanded(EnemyNPC target, int damage, bool isCrit, int comboStep)
    {
        if (!_isSpawned || !IsLocallyControlled || target == null || damage <= 0) return;
        if (_combat.IsDead || _combat.IsInSafeZone || SafeZone.IsPointInAnySafeZone(transform.position)) return;

        float gain = comboStep >= 3
            ? AureliaSkillCatalog.ValorGainComboFinisher
            : AureliaSkillCatalog.ValorGainNormalHit;
        AddValor(gain);
    }

    private void OnParrySucceeded(EnemyNPC attacker)
    {
        if (!_isSpawned || !IsLocallyControlled) return;
        if (_combat.IsDead || _combat.IsInSafeZone || SafeZone.IsPointInAnySafeZone(transform.position)) return;

        AddValor(AureliaSkillCatalog.ValorGainPerfectParry);
    }

    private void OnDeathStateChanged(bool dead)
    {
        if (!dead) return;
        ForceCancelActiveCast("death event");
        if (Object.HasStateAuthority)
            SetAuthorityValor(0f);
    }

    public void AddValor(float amount)
    {
        if (!_isSpawned || !Object.HasStateAuthority || amount <= 0f) return;
        if (_combat == null || _combat.IsDead || _combat.IsInSafeZone || SafeZone.IsPointInAnySafeZone(transform.position))
            return;

        _lastValorCombatTime = Time.time;
        SetAuthorityValor(Mathf.Min(AureliaSkillCatalog.MaxValor, NetworkValor + amount));
    }

    /// <summary>สำหรับชุดทดสอบอัตโนมัติ (Test Hook — อนุญาตเฉพาะ StateAuthority นอก SafeZone)</summary>
    public void SetValorForTest(float value)
    {
        if (!_isSpawned || !Object.HasStateAuthority) return;
        _lastValorCombatTime = Time.time;
        SetAuthorityValor(Mathf.Clamp(value, 0f, AureliaSkillCatalog.MaxValor));
    }

    /// <summary>รีเซ็ตคูลดาวน์สำหรับชุดทดสอบอัตโนมัติเท่านั้น</summary>
    public void ResetCooldownsForTest()
    {
        _skillReadyTime[0] = 0f;
        _skillReadyTime[1] = 0f;
    }

    private void SetAuthorityValor(float newVal)
    {
        float clamped = Mathf.Clamp(newVal, 0f, AureliaSkillCatalog.MaxValor);
        bool changed = Mathf.Abs(NetworkValor - clamped) > 0.01f;
        NetworkValor = clamped;

        if (changed)
        {
            HandleValorUpdated(clamped);
        }
    }

    private void OnNetworkValorChanged()
    {
        HandleValorUpdated(CurrentValor);
    }

    private void HandleValorUpdated(float val)
    {
        ValorChanged?.Invoke(val, MaxValor);

        bool nowOverdrive = val >= AureliaSkillCatalog.MaxValor - 0.01f;
        if (nowOverdrive && !_wasOverdriveReady && IsLocallyControlled)
        {
            ValorOverdriveReady?.Invoke();
            PlayerStatusHud.Instance?.ShowToast(
                $"{AureliaSkillCatalog.ResourceName} FULL! Next Skill EMPOWERED!",
                new Color(1f, 0.78f, 0.22f, 1f),
                2.0f);
        }
        _wasOverdriveReady = nowOverdrive;
    }

    // ------------------------------------------------------------------ Main Cast Entrypoint + Anti-Exploit Gate

    public bool TryCastSkill(SkillSlotIndex slot)
    {
        LastRejectReason = EvaluateCastGate(slot);
        if (LastRejectReason != SkillCastRejectReason.None)
        {
            NotifyRejectFeedback(LastRejectReason, slot);
            return false;
        }

        CharacterSkillSpec spec = AureliaSkillCatalog.GetSpec(slot);

        // Consume Stamina authoritatively (rejects cleanly if insufficient)
        if (!_combat.TryConsumeStaminaForSkill(spec.StaminaCost))
        {
            LastRejectReason = SkillCastRejectReason.InsufficientStamina;
            NotifyRejectFeedback(LastRejectReason, slot);
            return false;
        }

        // Check & consume Aegis Valor 100 -> Empowered Skill
        bool empowered = IsEmpoweredReady;
        if (empowered && Object.HasStateAuthority)
        {
            SetAuthorityValor(0f);
        }

        // Lock cast state immediately (prevents double-trigger / animation cancel exploits)
        int idx = (int)slot;
        _skillCooldownTotal[idx] = spec.CooldownSeconds;
        _skillReadyTime[idx] = Time.time + spec.CooldownSeconds;
        _lastValorCombatTime = Time.time;

        _localCasting = true;
        _combat.IsSkillCasting = true;
        _combat.SetBlockingInput(false);
        _combat.MarkCombatActivity();
        _castSafetyDeadline = Time.time + spec.CastLockDuration + 0.55f;

        if (Object.HasStateAuthority)
            NetworkIsCastingSkill = true;

        // Orient toward locked target if target lock is active
        if (_targetLock != null && _targetLock.IsLocked && _targetLock.CurrentTarget != null && _targetLock.CurrentTarget.LockPoint != null)
        {
            Vector3 toTarget = _targetLock.CurrentTarget.LockPoint.position - transform.position;
            toTarget.y = 0f;
            if (toTarget.sqrMagnitude > 0.04f)
            {
                transform.rotation = Quaternion.LookRotation(toTarget.normalized, Vector3.up);
            }
        }

        SkillCastStarted?.Invoke(slot, empowered);

        // Broadcast animation & owner-bound VFX to all peers
        RPC_BroadcastSkillCast((byte)slot, empowered, transform.position, transform.forward);

        if (_activeCastRoutine != null) StopCoroutine(_activeCastRoutine);
        _activeCastRoutine = StartCoroutine(slot == SkillSlotIndex.Skill1
            ? RunCrimsonCycloneRoutine(empowered)
            : RunSovereignBreakerRoutine(empowered));

        Debug.Log($"[PlayerSkillController] {CharacterName} cast {spec.SkillName} (Empowered={empowered}, STA=-{spec.StaminaCost:0}, CD={spec.CooldownSeconds:0.0}s).");
        return true;
    }

    public SkillCastRejectReason EvaluateCastGate(SkillSlotIndex slot)
    {
        if (!_isSpawned || _combat == null || !IsLocallyControlled)
            return SkillCastRejectReason.NotReady;
        if (_combat.IsDead)
            return SkillCastRejectReason.Dead;
        if (GameplayInput.IsBlocked)
            return SkillCastRejectReason.UiBlocked;
        if (IsAnyTextFieldFocused())
            return SkillCastRejectReason.TextFieldFocused;
        if (_combat.IsInSafeZone || SafeZone.IsPointInAnySafeZone(transform.position))
            return SkillCastRejectReason.InSafeZone;
        if (!_combat.IsWeaponDrawn)
            return SkillCastRejectReason.WeaponSheathed;
        if (IsCastingSkill)
            return SkillCastRejectReason.AlreadyCasting;
        if (_combat.IsDodging)
            return SkillCastRejectReason.Dodging;

        CharacterSkillSpec spec = AureliaSkillCatalog.GetSpec(slot);
        if (GetCooldownRemaining(slot) > 0.01f)
            return SkillCastRejectReason.CooldownActive;
        if (_combat.CurrentStamina + 0.01f < spec.StaminaCost)
            return SkillCastRejectReason.InsufficientStamina;

        return SkillCastRejectReason.None;
    }

    private void NotifyRejectFeedback(SkillCastRejectReason reason, SkillSlotIndex slot)
    {
        if (reason == SkillCastRejectReason.InSafeZone)
        {
            _combat?.NotifySafeZoneWeaponsDisabled();
            CombatFeedbackOverlayUI.ShowCombatNotice(
                GameLocalization.T("Skills Disabled in Safe Zone", "ไม่สามารถใช้สกิลในเขตปลอดภัย"),
                new Color(0.45f, 0.96f, 0.74f, 1f));
            return;
        }
        if (reason == SkillCastRejectReason.WeaponSheathed)
        {
            _combat?.NotifyWeaponMustBeDrawn();
            CombatFeedbackOverlayUI.ShowCombatNotice(
                GameLocalization.T("Press [1] to Draw GreatSword First!", "กด [1] ชักดาบใหญ่ก่อนใช้สกิล!"),
                new Color(1f, 0.76f, 0.34f, 1f));
            return;
        }

        if (Time.unscaledTime - _lastPromptTime < 0.85f) return;
        _lastPromptTime = Time.unscaledTime;

        if (reason == SkillCastRejectReason.InsufficientStamina)
        {
            CharacterSkillSpec spec = AureliaSkillCatalog.GetSpec(slot);
            GameAudioManager.Play(GameSfxCue.Warning);
            CombatFeedbackOverlayUI.ShowCombatNotice(
                GameLocalization.Tf("Not Enough Stamina! ({0:0} STA)", "สตามิน่าไม่พอ! (ต้องการ {0:0})", spec.StaminaCost),
                new Color(1f, 0.42f, 0.32f, 1f));
        }
        else if (reason == SkillCastRejectReason.CooldownActive)
        {
            float rem = GetCooldownRemaining(slot);
            GameAudioManager.Play(GameSfxCue.Warning);
            CombatFeedbackOverlayUI.ShowCombatNotice(
                GameLocalization.Tf("Skill Recharging ({0:0.0}s)", "สกิลกำลังคูลดาวน์ ({0:0.0} วิ)", rem),
                new Color(1f, 0.82f, 0.36f, 1f));
        }
    }

    public void ForceCancelActiveCast(string reason)
    {
        if (_activeCastRoutine != null)
        {
            StopCoroutine(_activeCastRoutine);
            _activeCastRoutine = null;
        }
        bool wasCasting = _localCasting;
        _localCasting = false;
        _castSafetyDeadline = -1f;
        if (_combat != null) _combat.IsSkillCasting = false;
        if (_isSpawned && Object != null && Object.IsValid && Object.HasStateAuthority)
            NetworkIsCastingSkill = false;

        if (wasCasting)
            Debug.Log($"[PlayerSkillController] Cancelled active skill cast ({reason}).");
    }

    // ------------------------------------------------------------------ Skill 1: Crimson Cyclone ([Q])

    private IEnumerator RunCrimsonCycloneRoutine(bool empowered)
    {
        try
        {
            CharacterSkillSpec spec = AureliaSkillCatalog.CrimsonCyclone;
            float radius = empowered ? spec.EmpoweredRadius : spec.BaseRadius;
            int totalHitsLanded = 0;

            // Wave 1 (t = 0.20s)
            yield return new WaitForSeconds(AureliaSkillCatalog.Skill1Hit1Time);
            if (!CanContinueSkillExecution()) yield break;

            int wave1Hits = ApplyAoESkillHits(
                origin: transform.position,
                radius: radius,
                maxTargets: spec.MaxTargets,
                damageMultiplier: spec.BaseDamageMultiplier,
                isCrit: false,
                slot: SkillSlotIndex.Skill1,
                empowered: empowered,
                applySunder: false,
                staggerDuration: 0f,
                allowBossStagger: false);
            totalHitsLanded += wave1Hits;

            if (wave1Hits > 0)
                _combat.TriggerLocalHitFeedback(0.032f, 0.09f, 0.11f);

            // Wave 2 (t = 0.48s)
            float wait2 = Mathf.Max(0.05f, AureliaSkillCatalog.Skill1Hit2Time - AureliaSkillCatalog.Skill1Hit1Time);
            yield return new WaitForSeconds(wait2);
            if (!CanContinueSkillExecution()) yield break;

            float wave2Mult = empowered
                ? spec.BaseDamageMultiplier * spec.EmpoweredCritMultiplier
                : spec.BaseDamageMultiplier;

            int wave2Hits = ApplyAoESkillHits(
                origin: transform.position,
                radius: radius,
                maxTargets: spec.MaxTargets,
                damageMultiplier: wave2Mult,
                isCrit: empowered,
                slot: SkillSlotIndex.Skill1,
                empowered: empowered,
                applySunder: false,
                staggerDuration: AureliaSkillCatalog.Skill1NormalStaggerSeconds,
                allowBossStagger: false);
            totalHitsLanded += wave2Hits;

            if (wave2Hits > 0)
                _combat.TriggerLocalHitFeedback(empowered ? 0.06f : 0.04f, empowered ? 0.17f : 0.12f, 0.14f);

            // Empowered Lifesteal (6% Max HP — strictly ONLY when >= 1 living enemy was actually hit!)
            if (empowered && totalHitsLanded > 0)
            {
                int healAmount = Mathf.Max(1, Mathf.RoundToInt(_combat.MaxHealth * AureliaSkillCatalog.Skill1EmpoweredLifestealRatio));
                _combat.HealSelf(healAmount);
                PlayerStatusHud.Instance?.ShowToast($"Crimson Cyclone Lifesteal +{healAmount} HP", new Color(0.45f, 1f, 0.65f, 1f), 1.4f);
            }

            float remaining = Mathf.Max(0.05f, spec.CastLockDuration - AureliaSkillCatalog.Skill1Hit2Time);
            yield return new WaitForSeconds(remaining);
        }
        finally
        {
            FinishSkillCast();
        }
    }

    // ------------------------------------------------------------------ Skill 2: Sovereign Breaker ([X])

    private IEnumerator RunSovereignBreakerRoutine(bool empowered)
    {
        try
        {
            CharacterSkillSpec spec = AureliaSkillCatalog.SovereignBreaker;
            float radius = empowered ? spec.EmpoweredRadius : spec.BaseRadius;

            yield return new WaitForSeconds(AureliaSkillCatalog.Skill2LeapStartTime);
            if (!CanContinueSkillExecution()) yield break;

            // CapsuleCast-Guarded Forward Leap (cannot clip walls, fences, or jump into SafeZones/void!)
            Vector3 leapDir = transform.forward;
            leapDir.y = 0f;
            if (leapDir.sqrMagnitude < 0.001f) leapDir = Vector3.forward;
            leapDir.Normalize();

            float leapDuration = AureliaSkillCatalog.Skill2LeapDuration;
            float leapSpeed = AureliaSkillCatalog.Skill2MaxLeapDistance / Mathf.Max(0.05f, leapDuration);
            float elapsed = 0f;

            while (elapsed < leapDuration)
            {
                if (!CanContinueSkillExecution()) yield break;

                float dt = Time.deltaTime;
                float stepDist = Mathf.Min(leapSpeed * dt, 0.45f);
                if (!TryAdvanceLeapSafely(leapDir, stepDist))
                    break; // Hit a wall/obstacle/safezone boundary — stop cleanly without clipping!

                elapsed += dt;
                yield return null;
            }

            float preImpactWait = Mathf.Max(0f, AureliaSkillCatalog.Skill2ImpactTime - (AureliaSkillCatalog.Skill2LeapStartTime + elapsed));
            if (preImpactWait > 0.005f)
                yield return new WaitForSeconds(preImpactWait);
            if (!CanContinueSkillExecution()) yield break;

            // Primary Ground Slam Impact
            Vector3 impactOrigin = transform.position + leapDir * 1.15f;
            RPC_BroadcastBreakerImpact(impactOrigin, empowered, isSecondaryWave: false);

            float impactMult = empowered
                ? spec.BaseDamageMultiplier * spec.EmpoweredCritMultiplier
                : spec.BaseDamageMultiplier;

            int impactHits = ApplyAoESkillHits(
                origin: impactOrigin,
                radius: radius,
                maxTargets: spec.MaxTargets,
                damageMultiplier: impactMult,
                isCrit: empowered,
                slot: SkillSlotIndex.Skill2,
                empowered: empowered,
                applySunder: true,
                staggerDuration: empowered ? AureliaSkillCatalog.Skill2EmpoweredBossStaggerSeconds : AureliaSkillCatalog.Skill2MobStaggerSeconds,
                allowBossStagger: empowered);

            if (impactHits > 0)
                _combat.TriggerLocalHitFeedback(empowered ? 0.075f : 0.05f, empowered ? 0.24f : 0.16f, 0.18f);
            else
                _combat.TriggerLocalHitFeedback(0f, 0.09f, 0.12f);

            // Empowered Secondary Ground Shockwave Pulse (+45% ATK)
            if (empowered)
            {
                yield return new WaitForSeconds(AureliaSkillCatalog.Skill2EmpoweredPulseDelay);
                if (!CanContinueSkillExecution()) yield break;

                RPC_BroadcastBreakerImpact(impactOrigin, true, isSecondaryWave: true);

                int pulseHits = ApplyAoESkillHits(
                    origin: impactOrigin,
                    radius: radius + 0.65f,
                    maxTargets: spec.MaxTargets,
                    damageMultiplier: AureliaSkillCatalog.Skill2EmpoweredPulseMultiplier,
                    isCrit: false,
                    slot: SkillSlotIndex.Skill2,
                    empowered: true,
                    applySunder: false,
                    staggerDuration: 0f,
                    allowBossStagger: false);

                if (pulseHits > 0)
                    _combat.TriggerLocalHitFeedback(0.035f, 0.13f, 0.13f);
            }

            float usedTime = AureliaSkillCatalog.Skill2ImpactTime + (empowered ? AureliaSkillCatalog.Skill2EmpoweredPulseDelay : 0f);
            float remaining = Mathf.Max(0.06f, spec.CastLockDuration - usedTime);
            yield return new WaitForSeconds(remaining);
        }
        finally
        {
            FinishSkillCast();
        }
    }

    private bool CanContinueSkillExecution()
    {
        if (!_isSpawned || _combat == null || _combat.IsDead) return false;
        if (_combat.IsInSafeZone || SafeZone.IsPointInAnySafeZone(transform.position)) return false;
        return true;
    }

    private void FinishSkillCast()
    {
        _activeCastRoutine = null;
        _localCasting = false;
        _castSafetyDeadline = -1f;
        if (_combat != null) _combat.IsSkillCasting = false;
        if (_isSpawned && Object != null && Object.IsValid && Object.HasStateAuthority)
            NetworkIsCastingSkill = false;
    }

    /// <summary>
    /// ตรวจ CapsuleCast + Ground Raycast + SafeZone Boundary ก่อนเคลื่อนที่ระหว่างพุ่ง Skill 2
    /// ป้องกันการพุ่งทะลุกำแพง รั้วเมือง ขอบสนามบอส หรือตกแมพ
    /// </summary>
    private bool TryAdvanceLeapSafely(Vector3 dir, float stepDist)
    {
        if (stepDist <= 0.0001f) return true;

        Vector3 current = transform.position;
        Vector3 next = current + dir * stepDist;

        // ห้ามพุ่งทะลุเข้าไปใน Safe Zone
        if (SafeZone.IsPointInAnySafeZone(next))
            return false;

        // CapsuleCast ตรวจสิ่งกีดขวางแข็ง (กำแพง/รั้ว/เสา/บอส)
        float capsuleRadius = 0.38f;
        Vector3 p1 = current + Vector3.up * 0.45f;
        Vector3 p2 = current + Vector3.up * 1.55f;
        RaycastHit[] hits = Physics.CapsuleCastAll(p1, p2, capsuleRadius, dir, stepDist + 0.12f, leapObstacleMask, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < hits.Length; i++)
        {
            Collider col = hits[i].collider;
            if (col == null) continue;
            if (col.transform.IsChildOf(transform) || col.transform == transform) continue;
            // หยุดหน้าศัตรู/กำแพงแทนที่จะทะลุไปด้านหลัง
            return false;
        }

        // Ground Raycast กันพุ่งตกเหว/ออกนอกพื้นที่เดินได้
        if (!Physics.Raycast(next + Vector3.up * 1.4f, Vector3.down, out RaycastHit groundHit, 3.6f, leapObstacleMask, QueryTriggerInteraction.Ignore))
            return false;

        Vector3 targetPos = new Vector3(next.x, Mathf.Lerp(current.y, groundHit.point.y, 0.55f), next.z);
        if (_rb != null && !_rb.isKinematic)
            _rb.MovePosition(targetPos);
        else
            transform.position = targetPos;

        return true;
    }

    // ------------------------------------------------------------------ Authoritative AoE Target Evaluation

    private int ApplyAoESkillHits(
        Vector3 origin,
        float radius,
        int maxTargets,
        float damageMultiplier,
        bool isCrit,
        SkillSlotIndex slot,
        bool empowered,
        bool applySunder,
        float staggerDuration,
        bool allowBossStagger)
    {
        if (_combat == null || _combat.IsDead) return 0;
        if (_combat.IsInSafeZone || SafeZone.IsPointInAnySafeZone(transform.position)) return 0;

        _sTargetBuffer.Clear();

        for (int i = 0; i < EnemyNPC.All.Count; i++)
        {
            EnemyNPC npc = EnemyNPC.All[i];
            if (npc == null || !npc.IsSpawned || !npc.IsAlive) continue;

            // ตรวจระยะแนวราบ (เพิ่มระยะเผื่อเล็กน้อยสำหรับตัวบอสขนาดใหญ่)
            Vector3 delta = npc.transform.position - origin;
            delta.y = 0f;
            float effectiveRadius = npc.IsBoss ? radius + 1.15f : radius;
            if (delta.sqrMagnitude > effectiveRadius * effectiveRadius) continue;

            // กันตีทะลุกำแพงสูงหรือต่างระดับชั้นมากเกินไป
            if (Mathf.Abs(npc.transform.position.y - origin.y) > 3.5f) continue;

            _sTargetBuffer.Add(npc);
        }

        if (_sTargetBuffer.Count == 0) return 0;

        // เรียงเป้าหมายจากใกล้ไปไกลแล้วจำกัดไม่เกิน maxTargets (ป้องกัน lag spike หากมีมอนเยอะ)
        _sTargetBuffer.Sort((a, b) =>
        {
            float da = (a.transform.position - origin).sqrMagnitude;
            float db = (b.transform.position - origin).sqrMagnitude;
            return da.CompareTo(db);
        });

        int count = Mathf.Min(maxTargets, _sTargetBuffer.Count);
        int baseAtk = Mathf.Max(1, _combat.TotalAttackDamage);
        int rawDamage = Mathf.Max(1, Mathf.RoundToInt(baseAtk * damageMultiplier));

        var hitSet = new HashSet<EnemyNPC>();
        int appliedHits = 0;

        for (int i = 0; i < count; i++)
        {
            EnemyNPC npc = _sTargetBuffer[i];
            if (npc == null || !hitSet.Add(npc)) continue;

            if (applySunder)
            {
                npc.RPC_ApplySunder(AureliaSkillCatalog.Skill2SunderDurationSeconds);
                SunderApplied?.Invoke(npc);
            }

            npc.RPC_TakeSkillDamage(rawDamage, isCrit, (byte)slot, empowered);

            if (staggerDuration > 0.05f)
            {
                npc.RPC_ApplySkillStagger(staggerDuration, allowBossStagger);
            }

            appliedHits++;
        }

        if (appliedHits > 0)
        {
            _combat.MarkCombatActivity();
            _lastValorCombatTime = Time.time;
        }

        return appliedHits;
    }

    // ------------------------------------------------------------------ Networked Animation & Owner-Bound VFX RPCs

    [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
    private void RPC_BroadcastSkillCast(byte slotByte, NetworkBool empowered, Vector3 origin, Vector3 forward)
    {
        SkillSlotIndex slot = (SkillSlotIndex)slotByte;

        // Play synced skill animation on this player's Animator
        _animDriver?.PlaySkillAnimation(slot);

        // Spawn owner-bound VFX strictly anchored to THIS player (zero cross-peer leak!)
        bool lightweightRemote = !IsLocallyControlled;
        if (slot == SkillSlotIndex.Skill1)
        {
            SpawnCrimsonCycloneVfx(empowered, lightweightRemote);
        }
        else
        {
            SpawnSovereignLeapTrailVfx(empowered, lightweightRemote);
        }
    }

    [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
    private void RPC_BroadcastBreakerImpact(Vector3 impactOrigin, NetworkBool empowered, NetworkBool isSecondaryWave)
    {
        bool lightweightRemote = !IsLocallyControlled;
        SpawnSovereignImpactVfx(impactOrigin, empowered, isSecondaryWave, lightweightRemote);
    }

    // ------------------------------------------------------------------ Lightweight Owner-Bound URP VFX

    private static Material GetVfxMaterial(bool goldAccent, bool shockwave)
    {
        if (shockwave)
        {
            if (_sShockwaveMat == null)
                _sShockwaveMat = CreateUnlitVfxMat(new Color(1f, 0.46f, 0.12f, 0.52f));
            return _sShockwaveMat;
        }
        if (goldAccent)
        {
            if (_sGoldMat == null)
                _sGoldMat = CreateUnlitVfxMat(new Color(1f, 0.76f, 0.20f, 0.55f));
            return _sGoldMat;
        }
        if (_sCrimsonMat == null)
            _sCrimsonMat = CreateUnlitVfxMat(new Color(0.95f, 0.14f, 0.22f, 0.52f));
        return _sCrimsonMat;
    }

    private static Material CreateUnlitVfxMat(Color color)
    {
        Shader shader = Shader.Find("Universal Render Pipeline/Particles/Unlit");
        if (shader == null) shader = Shader.Find("Universal Render Pipeline/Unlit");
        if (shader == null) shader = Shader.Find("Sprites/Default");
        var mat = new Material(shader);
        if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", color);
        if (mat.HasProperty("_Color")) mat.SetColor("_Color", color);
        if (mat.HasProperty("_Surface")) mat.SetFloat("_Surface", 1f); // Transparent
        if (mat.HasProperty("_Blend")) mat.SetFloat("_Blend", 2f); // Additive glow
        if (mat.HasProperty("_SrcBlend")) mat.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
        if (mat.HasProperty("_DstBlend")) mat.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.One);
        if (mat.HasProperty("_ZWrite")) mat.SetFloat("_ZWrite", 0f);
        if (mat.HasProperty("_Cull")) mat.SetFloat("_Cull", 0f); // Double-sided
        mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        mat.EnableKeyword("_ALPHAPREMULTIPLY_ON");
        mat.SetOverrideTag("RenderType", "Transparent");
        mat.renderQueue = 3100;
        return mat;
    }

    private void EnsureOverdriveAura()
    {
        if (_overdriveAuraRoot != null) return;

        _overdriveAuraRoot = new GameObject("Aurelia_ValorOverdriveAura");
        _overdriveAuraRoot.transform.SetParent(transform, false);
        _overdriveAuraRoot.transform.localPosition = new Vector3(0f, 0.06f, 0f);

        GameObject ring = BuildFlatRingMesh("OverdriveRing", 0.78f, 0.96f, 24, GetVfxMaterial(goldAccent: true, shockwave: false));
        ring.transform.SetParent(_overdriveAuraRoot.transform, false);
        _overdriveAuraRing = ring.transform;

        _overdriveAuraRoot.SetActive(false);
    }

    private void UpdateOverdriveAuraVisual()
    {
        if (_overdriveAuraRoot == null) return;

        bool show = _isSpawned && _combat != null && !_combat.IsDead && _combat.IsWeaponDrawn &&
                    !_combat.IsInSafeZone && IsEmpoweredReady;

        if (_overdriveAuraRoot.activeSelf != show)
            _overdriveAuraRoot.SetActive(show);

        if (show && _overdriveAuraRing != null)
        {
            _overdriveSpinAngle = (_overdriveSpinAngle + 85f * Time.deltaTime) % 360f;
            float pulse = 1f + Mathf.Sin(Time.time * 5.2f) * 0.06f;
            _overdriveAuraRing.localRotation = Quaternion.Euler(0f, _overdriveSpinAngle, 0f);
            _overdriveAuraRing.localScale = new Vector3(pulse, 1f, pulse);
        }
    }

    private void SpawnCrimsonCycloneVfx(bool empowered, bool lightweightRemote)
    {
        float radius = empowered ? AureliaSkillCatalog.CrimsonCyclone.EmpoweredRadius : AureliaSkillCatalog.CrimsonCyclone.BaseRadius;
        var root = new GameObject("VFX_Aurelia_CrimsonCyclone");
        // ผูกติดเฉพาะตัวเจ้าของสกิลนี้เท่านั้น (ป้องกัน VFX รั่วข้ามตัวละคร!)
        root.transform.SetParent(transform, false);
        root.transform.localPosition = new Vector3(0f, 1.05f, 0f);

        var outerRing = BuildFlatRingMesh("CycloneSlashOuter", radius * 0.78f, radius, lightweightRemote ? 16 : 28,
            GetVfxMaterial(goldAccent: empowered, shockwave: false));
        outerRing.transform.SetParent(root.transform, false);

        if (!lightweightRemote)
        {
            var innerRing = BuildFlatRingMesh("CycloneSlashInner", radius * 0.48f, radius * 0.64f, 22,
                GetVfxMaterial(goldAccent: !empowered, shockwave: false));
            innerRing.transform.SetParent(root.transform, false);
            innerRing.transform.localPosition = new Vector3(0f, -0.22f, 0f);
        }

        var anim = root.AddComponent<SkillRingVfxRunner>();
        anim.Init(duration: 0.68f, spinDegreesPerSec: 760f, startScale: 0.45f, endScale: 1.08f, riseSpeed: 0.25f);
    }

    private void SpawnSovereignLeapTrailVfx(bool empowered, bool lightweightRemote)
    {
        var root = new GameObject("VFX_Aurelia_BreakerLeap");
        root.transform.SetParent(transform, false);
        root.transform.localPosition = new Vector3(0f, 0.9f, 0f);

        var aura = BuildFlatRingMesh("LeapRing", 0.45f, 1.15f, lightweightRemote ? 12 : 20,
            GetVfxMaterial(goldAccent: empowered, shockwave: !empowered));
        aura.transform.SetParent(root.transform, false);

        var anim = root.AddComponent<SkillRingVfxRunner>();
        anim.Init(duration: 0.34f, spinDegreesPerSec: 420f, startScale: 0.7f, endScale: 1.35f, riseSpeed: 0.8f);
    }

    private void SpawnSovereignImpactVfx(Vector3 impactOrigin, bool empowered, bool isSecondaryWave, bool lightweightRemote)
    {
        float radius = empowered
            ? (isSecondaryWave ? AureliaSkillCatalog.SovereignBreaker.EmpoweredRadius + 0.65f : AureliaSkillCatalog.SovereignBreaker.EmpoweredRadius)
            : AureliaSkillCatalog.SovereignBreaker.BaseRadius;

        var root = new GameObject(isSecondaryWave ? "VFX_Aurelia_BreakerWave2" : "VFX_Aurelia_BreakerImpact");
        root.transform.position = new Vector3(impactOrigin.x, impactOrigin.y + 0.08f, impactOrigin.z);

        var ring = BuildFlatRingMesh("GroundShockwave", radius * 0.76f, radius, lightweightRemote ? 16 : 28,
            GetVfxMaterial(goldAccent: empowered, shockwave: !empowered));
        ring.transform.SetParent(root.transform, false);

        if (!lightweightRemote && !isSecondaryWave)
        {
            var core = BuildFlatRingMesh("ImpactCore", radius * 0.34f, radius * 0.52f, 20,
                GetVfxMaterial(goldAccent: true, shockwave: false));
            core.transform.SetParent(root.transform, false);
            core.transform.localPosition = new Vector3(0f, 0.04f, 0f);
        }

        var anim = root.AddComponent<SkillRingVfxRunner>();
        anim.Init(duration: isSecondaryWave ? 0.48f : 0.62f, spinDegreesPerSec: empowered ? 220f : 120f, startScale: 0.25f, endScale: 1.12f, riseSpeed: 0.05f);
    }

    private static GameObject BuildFlatRingMesh(string objName, float innerRadius, float outerRadius, int segments, Material mat)
    {
        var go = new GameObject(objName);
        var mf = go.AddComponent<MeshFilter>();
        var mr = go.AddComponent<MeshRenderer>();
        mr.sharedMaterial = mat;
        mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        mr.receiveShadows = false;

        int seg = Mathf.Max(8, segments);
        var verts = new Vector3[seg * 2];
        var tris = new int[seg * 12]; // double-sided for clear camera readability

        for (int i = 0; i < seg; i++)
        {
            float a = (i / (float)seg) * Mathf.PI * 2f;
            float c = Mathf.Cos(a);
            float s = Mathf.Sin(a);
            verts[i * 2] = new Vector3(c * innerRadius, 0f, s * innerRadius);
            verts[i * 2 + 1] = new Vector3(c * outerRadius, 0f, s * outerRadius);

            int next = (i + 1) % seg;
            int i0 = i * 2;
            int i1 = i * 2 + 1;
            int n0 = next * 2;
            int n1 = next * 2 + 1;

            int t = i * 12;
            // Top face
            tris[t] = i0; tris[t + 1] = i1; tris[t + 2] = n1;
            tris[t + 3] = i0; tris[t + 4] = n1; tris[t + 5] = n0;
            // Bottom face
            tris[t + 6] = i0; tris[t + 7] = n1; tris[t + 8] = i1;
            tris[t + 9] = i0; tris[t + 10] = n0; tris[t + 11] = n1;
        }

        var mesh = new Mesh { name = objName + "_Mesh" };
        mesh.vertices = verts;
        mesh.triangles = tris;
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        mf.sharedMesh = mesh;
        return go;
    }

    private static bool IsAnyTextFieldFocused()
    {
        if (EventSystem.current == null) return false;
        var selected = EventSystem.current.currentSelectedGameObject;
        if (selected == null) return false;
        return selected.GetComponent<TMP_InputField>() != null || selected.GetComponent<UnityEngine.UI.InputField>() != null;
    }
}

/// <summary>
/// ตัวขับแอนิเมชันวงแหวน VFX น้ำหนักเบาและทำลายตัวเองอัตโนมัติเมื่อครบเวลา (Zero Memory/Mesh Leak)
/// </summary>
public sealed class SkillRingVfxRunner : MonoBehaviour
{
    private float _duration;
    private float _elapsed;
    private float _spinSpeed;
    private float _startScale;
    private float _endScale;
    private float _riseSpeed;

    public void Init(float duration, float spinDegreesPerSec, float startScale, float endScale, float riseSpeed)
    {
        _duration = Mathf.Max(0.1f, duration);
        _spinSpeed = spinDegreesPerSec;
        _startScale = startScale;
        _endScale = endScale;
        _riseSpeed = riseSpeed;
        transform.localScale = Vector3.one * _startScale;
    }

    private void Update()
    {
        _elapsed += Time.deltaTime;
        float t = Mathf.Clamp01(_elapsed / _duration);
        float easeOut = 1f - (1f - t) * (1f - t);

        float scale = Mathf.Lerp(_startScale, _endScale, easeOut);
        transform.localScale = new Vector3(scale, 1f, scale);
        transform.Rotate(0f, _spinSpeed * Time.deltaTime, 0f, Space.Self);
        if (_riseSpeed > 0.001f)
            transform.localPosition += Vector3.up * (_riseSpeed * Time.deltaTime);

        if (_elapsed >= _duration)
        {
            var filters = GetComponentsInChildren<MeshFilter>(true);
            for (int i = 0; i < filters.Length; i++)
            {
                if (filters[i] != null && filters[i].sharedMesh != null)
                    Destroy(filters[i].sharedMesh);
            }
            Destroy(gameObject);
        }
    }
}
