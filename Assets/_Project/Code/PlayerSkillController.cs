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
    public EnemyNPC LastAutoLockedTarget { get; private set; }
    public float LastSkill2PlannedDashDistance { get; private set; }
    public int LastAnimEventReceivedCount { get; private set; }

    public event Action<float, float> ValorChanged;
    public event Action<SkillSlotIndex, bool> SkillCastStarted;
    public event Action ValorOverdriveReady;
    public event Action<EnemyNPC> SunderApplied;

    /// <summary>เมื่อ YeenVFXAutoIntegrator ทำงาน จะตั้ง true เพื่อปิดภาพสกิลชั่วคราวเดิมของ Elara ตั้งแต่ต้นทาง (0 FindObjectsByType/Frame!)</summary>
    public static bool SuppressBuiltinMageSkillVfx;

    /// <summary>Event ยิงบนทุกเครื่อง (ทั้ง Local และ Remote Co-op) เมื่อ Elara ร่าย [Q] หรือ [X] พร้อมพิกัดเป้าหมายจริง</summary>
    public static event Action<PlayerCombat, PlayerSkillController, SkillSlotIndex, bool, Vector3> ElaraSkillVfxTriggered;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetSkillVfxStatics()
    {
        SuppressBuiltinMageSkillVfx = false;
        ElaraSkillVfxTriggered = null;
    }

    // ------------------------------------------------------------------ Private State

    private PlayerCombat _combat;
    private PlayerCapsule _capsule;
    private PlayerAnimationDriver _animDriver;
    private TargetLockSystem _targetLock;
    private BladeSweepDetector _bladeSweep;
    private SkillRangeIndicator _rangeIndicator;
    private CharacterController _cc;
    private Rigidbody _rb;

    private bool _isSpawned;
    private bool _boundToCombat;
    private bool _localCasting;
    private float _castSafetyDeadline = -1f;
    private Coroutine _activeCastRoutine;
    private int _skillSweepSequence = 10000;

    // Animation Event Sync Flags (รับสัญญาณเฉพาะ StateAuthority + มี Fallback Timeout กันค้าง)
    private bool _evSkillHit1;
    private bool _evSkillHit2;
    private bool _evSkillHit3;
    private bool _evDashStart;
    private bool _evDashEnd;
    private bool _evRecover;
    private bool _savedGravityState;
    private bool _gravitySuppressedByDash;

    private readonly List<BladeHitResult> _skillBladeHits = new List<BladeHitResult>(8);
    private readonly HashSet<EnemyNPC> _breakerPrimaryHits = new HashSet<EnemyNPC>();

    private readonly float[] _skillReadyTime = new float[3];
    private readonly float[] _skillCooldownTotal = new float[3] { 7f, 11f, 13f };
    private float _lastValorCombatTime = -100f;
    private float _lastPromptTime = -10f;
    private bool _wasOverdriveReady;
    // บัฟเสริมพลัง AoE ของจอมเวท Elara เมื่อตีคอมโบ 1(ซ้าย)->2(ขวา)->3(2มือ) ติด! ทำให้สกิล [X] ระเบิดหมู่แรงขึ้นและกว้างขึ้นมหาศาล
    private float _elaraComboOverchargeUntil = -100f;
    public bool HasElaraComboOvercharge => characterIdentity == CharacterIdentityId.Elara && Time.time < _elaraComboOverchargeUntil;

    /// <summary>เปิดเงื่อนไข Combo Overcharge (6.5 วิ) เมื่อจอมเวท Elara จบคอมโบ 3 ฮิต (2 มือ) เพื่อปลดล็อกพลังทำลายล้างหมู่ของ Skill [X]!</summary>
    public void TriggerElaraComboOvercharge()
    {
        if (characterIdentity != CharacterIdentityId.Elara || !_isSpawned) return;
        _elaraComboOverchargeUntil = Time.time + ElaraSkillCatalog.ComboOverchargeDurationSeconds;
        if (IsLocallyControlled)
        {
            FloatingDamagePopup.SpawnWarning(
                transform.position + Vector3.up * 2.25f,
                GameLocalization.T("COMBO READY -> [X] MEGA AOE!", "คอมโบติด! กด [X] ระเบิดหมู่แรงสุด!"),
                new Color(1.0f, 0.72f, 0.24f, 1f), isBoss: false);
        }
    }

    // Owner-scoped Overdrive ground halo (active strictly on this player when Valor == 100 outside SafeZone)
    private GameObject _overdriveAuraRoot;
    private Transform _overdriveAuraRing;
    private float _overdriveSpinAngle;

    // Cached shared procedural materials for lightweight URP VFX (zero material leaks!)
    private static Material _sCrimsonMat;
    private static Material _sGoldMat;
    private static Material _sShockwaveMat;
    private static Material _sArcaneCyanMat;
    private static Material _sArcaneVioletMat;
    private static readonly List<EnemyNPC> _sTargetBuffer = new List<EnemyNPC>(16);
    private readonly HashSet<PlayerCombat> _breakerPrimaryPvpHits = new HashSet<PlayerCombat>();

    // ------------------------------------------------------------------ Lifecycle

    private void Awake()
    {
        _combat = GetComponent<PlayerCombat>();
        _capsule = GetComponent<PlayerCapsule>();
        _animDriver = GetComponent<PlayerAnimationDriver>();
        _targetLock = GetComponent<TargetLockSystem>();
        _bladeSweep = GetComponent<BladeSweepDetector>();
        if (_bladeSweep == null) _bladeSweep = gameObject.AddComponent<BladeSweepDetector>();
        _rangeIndicator = GetComponent<SkillRangeIndicator>();
        if (_rangeIndicator == null) _rangeIndicator = gameObject.AddComponent<SkillRangeIndicator>();
        _cc = GetComponent<CharacterController>();
        _rb = GetComponent<Rigidbody>();
    }

    public override void Spawned()
    {
        _isSpawned = true;
        _localCasting = false;
        _castSafetyDeadline = -1f;
        _skillReadyTime[0] = 0f;
        _skillReadyTime[1] = 0f;
        _skillReadyTime[2] = 0f;
        _skillCooldownTotal[0] = CharacterSkillCatalog.GetSpec(characterIdentity, SkillSlotIndex.Skill1).CooldownSeconds;
        _skillCooldownTotal[1] = CharacterSkillCatalog.GetSpec(characterIdentity, SkillSlotIndex.Skill2).CooldownSeconds;
        _skillCooldownTotal[2] = CharacterSkillCatalog.GetSpec(characterIdentity, SkillSlotIndex.Skill3).CooldownSeconds;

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

        bool isElara = characterIdentity == CharacterIdentityId.Elara;
        if (characterIdentity != CharacterIdentityId.Aurelia && !isElara)
        {
            if (_overdriveAuraRoot != null && _overdriveAuraRoot.activeSelf)
                _overdriveAuraRoot.SetActive(false);
            return;
        }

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

        // 3. Cancel active skill & reset Valor/Resonance immediately upon Death or SafeZone entry (Anti-Cheese)
        if (dead || inSafe)
        {
            if (_localCasting)
                ForceCancelActiveCast(dead ? "player died" : "entered safe zone");

            if (Object.HasStateAuthority && NetworkValor > 0f)
                SetAuthorityValor(0f);
        }
        else if (Object.HasStateAuthority && NetworkValor > 0f)
        {
            float decayDelay = isElara ? ElaraSkillCatalog.ResonanceDecayDelaySeconds : AureliaSkillCatalog.ValorDecayDelaySeconds;
            float decayRate = isElara ? ElaraSkillCatalog.ResonanceDecayPerSecond : AureliaSkillCatalog.ValorDecayPerSecond;
            if (Time.time - _lastValorCombatTime > decayDelay)
            {
                float next = Mathf.Max(0f, NetworkValor - decayRate * Time.deltaTime);
                SetAuthorityValor(next);
            }
        }

        // 4. Keep Passive flags synced on PlayerCombat (Aurelia Oath of the Sunblade only — never leak onto Elara)
        bool poiseActive = !dead && !inSafe && !isElara && IsValorPoiseActive;
        _combat.HasSkillLightPoise = poiseActive;
        _combat.SkillBlockStaminaMultiplier = poiseActive ? AureliaSkillCatalog.ValorBlockStaminaMultiplier : 1f;

        // 5. Poll Skill Inputs (ค่าเริ่มต้น [Q] = Skill 1, [X] = Skill 2, [Z] = Skill 3 — ปรับปุ่มได้ใน Settings → Keybinds)
        if (!Application.isFocused || GameplayInput.IsBlocked || IsAnyTextFieldFocused() || FishingController.IsFishingModeActive)
            return;

        if (GameUserSettings.WasPressedThisFrame(GameKeyAction.Skill1))
        {
            TryCastSkill(SkillSlotIndex.Skill1);
        }
        else if (GameUserSettings.WasPressedThisFrame(GameKeyAction.Skill2))
        {
            TryCastSkill(SkillSlotIndex.Skill2);
        }
        else if (GameUserSettings.WasPressedThisFrame(GameKeyAction.Skill3))
        {
            TryCastSkill(SkillSlotIndex.Skill3);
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

        // ป้องกันช่องโหว่ตีหุ่นซ้อมในลานฝึกเพื่อฟาร์มเกจ Empowered 100% ระหว่างเปิดโหมด PvP!
        if (_combat.IsPvpFlagged && target is TrainingDummyNPC)
            return;

        float gain;
        if (characterIdentity == CharacterIdentityId.Elara)
        {
            PlayerAttackKind kind = _combat.CurrentAttackKind;
            bool isHeavy = kind == PlayerAttackKind.HeavyCombo ||
                           kind == PlayerAttackKind.RunHeavyAttack ||
                           kind == PlayerAttackKind.JumpHeavyAttack ||
                           kind == PlayerAttackKind.RunJumpHeavyAttack;
            gain = isHeavy
                ? ElaraSkillCatalog.ResonanceGainHeavyBolt
                : (comboStep >= 3
                    ? ElaraSkillCatalog.ResonanceGainFinisherBolt
                    : (comboStep == 2 ? ElaraSkillCatalog.ResonanceGainStep2Bolt : ElaraSkillCatalog.ResonanceGainBasicBolt));
        }
        else
        {
            gain = comboStep >= 3 ? AureliaSkillCatalog.ValorGainComboFinisher : AureliaSkillCatalog.ValorGainNormalHit;
        }
        AddValor(gain);
    }

    /// <summary>รีเซ็ตเกจ Valor/Resonance เป็น 0 เมื่อเปิดโหมด PvP ในลานฝึก เพื่อป้องกันการฟาร์มเกจจากหุ่นซ้อมก่อนประลอง</summary>
    public void ResetValorForFairPvp()
    {
        if (!_isSpawned || !Object.HasStateAuthority) return;
        if (NetworkValor > 0f)
            SetAuthorityValor(0f);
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
            string resName = CharacterSkillCatalog.GetResourceName(characterIdentity);
            Color toastColor = characterIdentity == CharacterIdentityId.Elara
                ? new Color(0.45f, 0.88f, 1f, 1f)
                : new Color(1f, 0.78f, 0.22f, 1f);
            PlayerStatusHud.Instance?.ShowToast(
                $"{resName} FULL! Next Skill EMPOWERED!",
                toastColor,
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

        CharacterSkillSpec spec = CharacterSkillCatalog.GetSpec(characterIdentity, slot);

        // นักเวทย์ (Elara) เข้าท่าต่อสู้ทันทีเมื่อกดสกิลนอกเขตปลอดภัยโดยไม่ต้องชักดาบ
        if (characterIdentity == CharacterIdentityId.Elara && !_combat.IsWeaponDrawn)
            _combat.TrySetWeaponDrawn(true);

        // Consume Stamina authoritatively (rejects cleanly if insufficient)
        if (!_combat.TryConsumeStaminaForSkill(spec.StaminaCost))
        {
            LastRejectReason = SkillCastRejectReason.InsufficientStamina;
            NotifyRejectFeedback(LastRejectReason, slot);
            return false;
        }

        // Check & consume Aegis Valor / Astral Resonance 100 -> Empowered Skill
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
        if (_capsule != null) _capsule.MovementLocked = true;
        _combat.SetBlockingInput(false);
        _combat.MarkCombatActivity();
        _castSafetyDeadline = Time.time + spec.CastLockDuration + 1.25f;
        ResetAnimationEventFlags();

        if (Object.HasStateAuthority)
            NetworkIsCastingSkill = true;

        EnemyNPC skill2AutoTarget = null;
        PlayerCombat skill2PvpTarget = null;
        if (slot == SkillSlotIndex.Skill2)
        {
            skill2AutoTarget = FindAutoLockTargetForSkill2();
            LastAutoLockedTarget = skill2AutoTarget;
            if (skill2AutoTarget == null && _combat.IsPvpFlagged)
                skill2PvpTarget = FindAutoLockPvpTargetForSkill2();

            Transform lockTr = skill2AutoTarget != null
                ? skill2AutoTarget.transform
                : (skill2PvpTarget != null ? skill2PvpTarget.transform : null);
            if (lockTr != null)
            {
                Vector3 toTarget = lockTr.position - transform.position;
                toTarget.y = 0f;
                if (toTarget.sqrMagnitude > 0.04f)
                    transform.rotation = Quaternion.LookRotation(toTarget.normalized, Vector3.up);
            }
        }
        else if (_targetLock != null && _targetLock.IsLocked && _targetLock.CurrentTarget != null && _targetLock.CurrentTarget.LockPoint != null)
        {
            Vector3 toTarget = _targetLock.CurrentTarget.LockPoint.position - transform.position;
            toTarget.y = 0f;
            if (toTarget.sqrMagnitude > 0.04f)
                transform.rotation = Quaternion.LookRotation(toTarget.normalized, Vector3.up);
        }

        SkillCastStarted?.Invoke(slot, empowered);

        // Broadcast animation & owner-bound VFX to all peers
        RPC_BroadcastSkillCast((byte)slot, empowered, transform.position, transform.forward);

        if (_activeCastRoutine != null) StopCoroutine(_activeCastRoutine);
        if (characterIdentity == CharacterIdentityId.Elara)
        {
            _activeCastRoutine = slot switch
            {
                SkillSlotIndex.Skill1 => StartCoroutine(RunAstralNovaRoutine(empowered)),
                SkillSlotIndex.Skill2 => StartCoroutine(RunArcaneCometRoutine(empowered, skill2AutoTarget, skill2PvpTarget)),
                _ => StartCoroutine(RunAstralBlinkRoutine(empowered))
            };
        }
        else
        {
            _activeCastRoutine = slot switch
            {
                SkillSlotIndex.Skill1 => StartCoroutine(RunCrimsonCycloneRoutine(empowered)),
                SkillSlotIndex.Skill2 => StartCoroutine(RunSovereignBreakerRoutine(empowered, skill2AutoTarget, skill2PvpTarget)),
                _ => StartCoroutine(RunSolarBastionRoutine(empowered))
            };
        }

        Debug.Log($"[PlayerSkillController] {CharacterName} cast {spec.SkillName} (Empowered={empowered}, STA=-{spec.StaminaCost:0}, CD={spec.CooldownSeconds:0.0}s, AutoTarget={(skill2AutoTarget != null ? skill2AutoTarget.name : "None")}).");
        return true;
    }

    public SkillCastRejectReason EvaluateCastGate(SkillSlotIndex slot)
    {
        if (characterIdentity != CharacterIdentityId.Aurelia && characterIdentity != CharacterIdentityId.Elara)
            return SkillCastRejectReason.NotReady;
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
        if (!_combat.IsWeaponDrawn && characterIdentity != CharacterIdentityId.Elara)
            return SkillCastRejectReason.WeaponSheathed;
        if (IsCastingSkill || _combat.IsAttackLocked)
            return SkillCastRejectReason.AlreadyCasting;
        if (_combat.IsDodging)
            return SkillCastRejectReason.Dodging;

        CharacterSkillSpec spec = CharacterSkillCatalog.GetSpec(characterIdentity, slot);
        if (GetCooldownRemaining(slot) > 0.01f)
            return SkillCastRejectReason.CooldownActive;
        if (_combat.IsExhausted || (!_combat.GmInfiniteStamina && _combat.CurrentStamina + 0.01f < spec.StaminaCost))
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
            CharacterSkillSpec spec = CharacterSkillCatalog.GetSpec(characterIdentity, slot);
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
        RestoreDashGravityIfNeeded();
        _bladeSweep?.EndSweep();
        _rangeIndicator?.Hide();
        if (_capsule != null) _capsule.MovementLocked = _combat != null && _combat.IsDead;
        if (_combat != null) _combat.IsSkillCasting = false;
        if (_isSpawned && Object != null && Object.IsValid && Object.HasStateAuthority)
            NetworkIsCastingSkill = false;

        if (wasCasting)
            Debug.Log($"[PlayerSkillController] Cancelled active skill cast ({reason}).");
    }

    // ------------------------------------------------------------------ Animation Event Receivers (Authority-Guarded)

    private void ResetAnimationEventFlags()
    {
        _evSkillHit1 = false;
        _evSkillHit2 = false;
        _evSkillHit3 = false;
        _evDashStart = false;
        _evDashEnd = false;
        _evRecover = false;
    }

    private bool ShouldAcceptAnimationEvent()
    {
        return _isSpawned && Object != null && Object.IsValid && Object.HasStateAuthority && _localCasting;
    }

    public void AnimEvent_SkillHit(int hitIndex)
    {
        if (!ShouldAcceptAnimationEvent()) return;
        LastAnimEventReceivedCount++;
        if (hitIndex == 1) _evSkillHit1 = true;
        else if (hitIndex == 2) _evSkillHit2 = true;
        else if (hitIndex == 3) _evSkillHit3 = true;
    }

    public void AnimEvent_SkillDashStart(int slotCode)
    {
        if (!ShouldAcceptAnimationEvent()) return;
        LastAnimEventReceivedCount++;
        _evDashStart = true;
    }

    public void AnimEvent_SkillDashEnd(int slotCode)
    {
        if (!ShouldAcceptAnimationEvent()) return;
        LastAnimEventReceivedCount++;
        _evDashEnd = true;
    }

    public void AnimEvent_SkillRecover(int slotCode)
    {
        if (!ShouldAcceptAnimationEvent()) return;
        LastAnimEventReceivedCount++;
        _evRecover = true;
    }

    private void RestoreDashGravityIfNeeded()
    {
        if (_gravitySuppressedByDash && _rb != null)
        {
            _rb.useGravity = _savedGravityState;
        }
        _gravitySuppressedByDash = false;
    }

    // ------------------------------------------------------------------ Skill 2 Auto Target Lock Selection

    /// <summary>
    /// เลือกเป้าหมายอัตโนมัติสำหรับสกิล [X] Sovereign Breaker:
    ///   1) เป้าที่ TargetLockSystem ล็อคอยู่ (ถ้ามีชีวิต อยู่ในระยะ ≤ 9m และมองเห็น)
    ///   2) ศัตรูที่มีชีวิตในมุมมองด้านหน้า ระยะ ≤ 9m ที่มีเส้นสายตาชัดเจน (คะแนน = ระยะ + มุม)
    ///   3) ไม่มีเป้าเลย -> คืนค่า null (ระบบจะพุ่งสั้น 3m ไปข้างหน้าแล้วฟาดพื้น)
    /// </summary>
    public EnemyNPC FindAutoLockTargetForSkill2()
    {
        Vector3 origin = transform.position;
        Vector3 eye = origin + Vector3.up * (characterIdentity == CharacterIdentityId.Elara ? 0.95f : 1.35f);
        float maxRange = characterIdentity == CharacterIdentityId.Elara
            ? ElaraSkillCatalog.Skill2AutoLockRange
            : AureliaSkillCatalog.Skill2AutoLockRange;

        // 1) ใช้เป้าจาก TargetLockSystem ก่อนหากยังอยู่ในระยะ
        if (_targetLock != null && _targetLock.IsLocked && _targetLock.CurrentTarget is EnemyNPC lockedNpc)
        {
            if (IsValidAutoLockCandidate(lockedNpc, origin, eye, maxRange))
                return lockedNpc;
        }

        // 2) คำนวณทิศทางการเล็งจากทั้งกล้องและหน้าตัวละคร (เลือกมุมที่แคบกว่า เพื่อให้ล็อคเป้าติดแม่นทั้งตอนหันกล้องและตอนหันตัว)
        Vector3 charForward = transform.forward;
        charForward.y = 0f;
        if (charForward.sqrMagnitude < 0.001f) charForward = Vector3.forward;
        charForward.Normalize();

        Vector3 camForward = charForward;
        if (PlayerFollowCamera.Active != null)
        {
            Vector3 cf = PlayerFollowCamera.Active.transform.forward;
            cf.y = 0f;
            if (cf.sqrMagnitude > 0.001f) camForward = cf.normalized;
        }

        float baseHalfCone = (characterIdentity == CharacterIdentityId.Elara
            ? ElaraSkillCatalog.Skill2AutoLockConeAngle
            : AureliaSkillCatalog.Skill2AutoLockConeAngle) * 0.5f;
        EnemyNPC best = null;
        float bestScore = float.MaxValue;

        for (int i = 0; i < EnemyNPC.All.Count; i++)
        {
            EnemyNPC npc = EnemyNPC.All[i];
            if (!IsValidAutoLockCandidate(npc, origin, eye, maxRange)) continue;

            Vector3 toNpc = npc.transform.position - origin;
            toNpc.y = 0f;
            float dist = GetPlanarDistanceToEnemyEdge(origin, npc);
            float angle = 0f;
            if (toNpc.sqrMagnitude > 0.0001f)
            {
                Vector3 dirToNpc = toNpc.normalized;
                angle = Mathf.Min(Vector3.Angle(camForward, dirToNpc), Vector3.Angle(charForward, dirToNpc));
            }

            // ศัตรูระยะประชิด (<= 3.5m) เปิดมุมรับกว้างขึ้นเป็น 85° กันพลาดตอนประชิดตัว
            float allowedHalfCone = dist <= 3.5f ? 85f : Mathf.Max(baseHalfCone, 58f);
            if (angle > allowedHalfCone) continue;

            float score = dist + angle * 0.12f;
            if (score < bestScore)
            {
                bestScore = score;
                best = npc;
            }
        }

        return best;
    }

    /// <summary>ล็อคเป้าผู้เล่นคู่ต่อสู้ที่เปิด PvP สำหรับสกิล [X] (รองรับทั้ง Aurelia Sovereign Breaker และ Elara Arcane Comet)</summary>
    public PlayerCombat FindAutoLockPvpTargetForSkill2()
    {
        if (_combat == null || !_combat.IsPvpFlagged) return null;

        Vector3 origin = transform.position;
        float maxRange = characterIdentity == CharacterIdentityId.Elara
            ? ElaraSkillCatalog.Skill2AutoLockRange
            : AureliaSkillCatalog.Skill2AutoLockRange;
        float baseHalfCone = (characterIdentity == CharacterIdentityId.Elara
            ? ElaraSkillCatalog.Skill2AutoLockConeAngle
            : AureliaSkillCatalog.Skill2AutoLockConeAngle) * 0.5f;

        Vector3 charForward = transform.forward;
        charForward.y = 0f;
        if (charForward.sqrMagnitude < 0.001f) charForward = Vector3.forward;
        charForward.Normalize();

        Vector3 camForward = charForward;
        if (PlayerFollowCamera.Active != null)
        {
            Vector3 cf = PlayerFollowCamera.Active.transform.forward;
            cf.y = 0f;
            if (cf.sqrMagnitude > 0.001f) camForward = cf.normalized;
        }

        PlayerCombat best = null;
        float bestScore = float.MaxValue;
        for (int i = 0; i < PlayerCombat.All.Count; i++)
        {
            PlayerCombat p = PlayerCombat.All[i];
            if (!PlayerCombat.CanPvpDamage(_combat, p)) continue;
            if (Mathf.Abs(p.transform.position.y - origin.y) > 3.2f) continue;

            Vector3 toP = p.transform.position - origin;
            toP.y = 0f;
            float dist = toP.magnitude;
            if (dist > maxRange) continue;

            float angle = dist > 0.05f
                ? Mathf.Min(Vector3.Angle(camForward, toP / dist), Vector3.Angle(charForward, toP / dist))
                : 0f;
            float allowedHalfCone = dist <= 3.5f ? 85f : Mathf.Max(baseHalfCone, 58f);
            if (angle > allowedHalfCone) continue;

            float score = dist + angle * 0.12f;
            if (score < bestScore)
            {
                bestScore = score;
                best = p;
            }
        }
        return best;
    }

    private bool IsValidAutoLockCandidate(EnemyNPC npc, Vector3 origin, Vector3 eye, float maxRange)
    {
        if (npc == null || !npc.IsSpawned || !npc.IsAlive) return false;
        if (SafeZone.IsPointInAnySafeZone(npc.transform.position)) return false;

        float edgeDist = GetPlanarDistanceToEnemyEdge(origin, npc);
        if (edgeDist > maxRange) return false;

        if (Mathf.Abs(npc.transform.position.y - origin.y) > 3.2f) return false;

        // ตรวจ Line of Sight กันล็อคเป้าทะลุกำแพง
        Vector3 targetPoint = npc.LockPoint != null ? npc.LockPoint.position : npc.transform.position + Vector3.up * 1.2f;
        Vector3 toTarget = targetPoint - eye;
        float losDist = toTarget.magnitude;
        if (losDist > 0.5f)
        {
            RaycastHit[] hits = Physics.RaycastAll(eye, toTarget / losDist, losDist, leapObstacleMask, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < hits.Length; i++)
            {
                Collider col = hits[i].collider;
                if (col == null) continue;
                if (col.transform.IsChildOf(transform) || col.transform == transform) continue;
                if (col.transform.IsChildOf(npc.transform) || col.transform == npc.transform) continue;
                if (col.GetComponentInParent<PlayerCombat>() != null) continue;
                if (col.GetComponentInParent<EnemyNPC>() != null) continue;
                return false;
            }
        }

        return true;
    }

    private static float GetEnemyHorizontalRadius(EnemyNPC npc)
    {
        if (npc == null) return 0.5f;
        if (npc.BodyCollider != null)
        {
            Vector3 ext = npc.BodyCollider.bounds.extents;
            return Mathf.Clamp(Mathf.Max(ext.x, ext.z), 0.35f, 2.8f);
        }
        return (npc.IsSpawned && npc.Object != null && npc.Object.IsValid && npc.IsBoss) ? 1.35f : 0.55f;
    }

    private static float GetPlanarDistanceToEnemyEdge(Vector3 origin, EnemyNPC npc)
    {
        if (npc == null) return float.MaxValue;
        Vector3 targetPos = npc.BodyCollider != null ? npc.BodyCollider.ClosestPoint(origin) : npc.transform.position;
        Vector3 delta = targetPos - origin;
        delta.y = 0f;
        return delta.magnitude;
    }

    // ------------------------------------------------------------------ Skill 1: Crimson Cyclone ([Q])

    private IEnumerator RunCrimsonCycloneRoutine(bool empowered)
    {
        try
        {
            CharacterSkillSpec spec = AureliaSkillCatalog.CrimsonCyclone;
            float radius = empowered ? spec.EmpoweredRadius : spec.BaseRadius;
            float castStart = Time.time;
            int totalHitsLanded = 0;

            Vector3 stepDir = transform.forward;
            stepDir.y = 0f;
            if (stepDir.sqrMagnitude < 0.001f) stepDir = Vector3.forward;
            stepDir.Normalize();

            float stepMoved = 0f;
            float targetStep = AureliaSkillCatalog.Skill1ForwardStepDistance;
            float hit1Deadline = castStart + AureliaSkillCatalog.Skill1Hit1Time + 0.08f;

            // ช่วงง้างก่อนฮิต 1 + ก้าวเดินหน้าเล็กน้อย 0.60m ให้ท่าหมุนมีน้ำหนัก
            while (!_evSkillHit1 && Time.time < hit1Deadline)
            {
                if (!CanContinueSkillExecution()) yield break;
                if (stepMoved < targetStep)
                {
                    float deltaStep = Mathf.Min(targetStep - stepMoved, (targetStep / 0.35f) * Time.deltaTime);
                    if (TryAdvanceLeapSafely(stepDir, deltaStep, ignoreTarget: null))
                        stepMoved += deltaStep;
                    else
                        stepMoved = targetStep;
                }
                yield return null;
            }
            if (!CanContinueSkillExecution()) yield break;

            // ยิง VFX พายุหมุนให้ตรงเฟรมที่ดาบเหวี่ยงรอบ 1 จริง
            RPC_BroadcastCycloneVfx(empowered);

            // Wave 1 (ซิงก์ AnimEvent_SkillHit(1) @ ~0.41s)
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
                allowBossStagger: false,
                excludeSet: null);
            totalHitsLanded += wave1Hits;

            if (wave1Hits > 0)
            {
                _combat.TriggerLocalDirectionalHitFeedback(transform.right, 0.052f, 0.25f, 0.12f, -1.5f);
            }

            // รอ AnimEvent_SkillHit(2) @ ~0.74s (มี Timeout สำรอง)
            float hit2Deadline = castStart + AureliaSkillCatalog.Skill1Hit2Time + 0.10f;
            while (!_evSkillHit2 && Time.time < hit2Deadline)
            {
                if (!CanContinueSkillExecution()) yield break;
                yield return null;
            }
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
                allowBossStagger: false,
                excludeSet: null);
            totalHitsLanded += wave2Hits;

            if (wave2Hits > 0)
            {
                _combat.TriggerLocalDirectionalHitFeedback(-transform.right, empowered ? 0.075f : 0.058f, empowered ? 0.36f : 0.27f, empowered ? 0.16f : 0.13f, empowered ? -3.0f : -1.8f);
            }

            // Empowered Lifesteal (6% Max HP — strictly ONLY when >= 1 living enemy was actually hit!)
            if (empowered && totalHitsLanded > 0)
            {
                int healAmount = Mathf.Max(1, Mathf.RoundToInt(_combat.MaxHealth * AureliaSkillCatalog.Skill1EmpoweredLifestealRatio));
                _combat.HealSelf(healAmount);
                PlayerStatusHud.Instance?.ShowToast($"Crimson Cyclone Lifesteal +{healAmount} HP", new Color(0.45f, 1f, 0.65f, 1f), 1.4f);
            }

            float recoverDeadline = castStart + spec.CastLockDuration;
            while (!_evRecover && Time.time < recoverDeadline)
            {
                if (!CanContinueSkillExecution()) yield break;
                yield return null;
            }
        }
        finally
        {
            FinishSkillCast();
        }
    }

    // ------------------------------------------------------------------ Skill 2: Sovereign Breaker ([X]) — Auto Lock-On Dash Strike

    private IEnumerator RunSovereignBreakerRoutine(bool empowered, EnemyNPC lockedTarget, PlayerCombat lockedPvpTarget = null)
    {
        try
        {
            CharacterSkillSpec spec = AureliaSkillCatalog.SovereignBreaker;
            float castStart = Time.time;
            _breakerPrimaryHits.Clear();
            _breakerPrimaryPvpHits.Clear();

            Vector3 fallbackForward = transform.forward;
            fallbackForward.y = 0f;
            if (fallbackForward.sqrMagnitude < 0.001f) fallbackForward = Vector3.forward;
            fallbackForward.Normalize();

            bool usingPvpLock = lockedTarget == null && lockedPvpTarget != null && PlayerCombat.CanPvpDamage(_combat, lockedPvpTarget);
            float targetEdgeRadius = usingPvpLock ? 0.55f : GetEnemyHorizontalRadius(lockedTarget);
            float initialPlannedDist = usingPvpLock
                ? ComputePlannedSkill2DashDistanceToPoint(lockedPvpTarget.transform.position, targetEdgeRadius)
                : ComputePlannedSkill2DashDistance(lockedTarget, targetEdgeRadius);
            LastSkill2PlannedDashDistance = initialPlannedDist;

            // แสดงเส้นระยะพุ่ง + วงแดงล็อคเป้าเฉพาะเจ้าของเครื่อง (Owner-only)
            if (usingPvpLock)
                UpdateSkill2IndicatorToPoint(lockedPvpTarget.transform.position, fallbackForward, initialPlannedDist, targetEdgeRadius, empowered);
            else
                UpdateSkill2Indicator(lockedTarget, fallbackForward, initialPlannedDist, targetEdgeRadius, empowered);

            // 1) ช่วง Wind-up (~0.16s) รอ AnimEvent_SkillDashStart + หันหน้าตามเป้าและอัปเดตเส้นระยะพุ่ง
            float dashStartDeadline = castStart + AureliaSkillCatalog.Skill2LeapStartTime + 0.06f;
            while (!_evDashStart && Time.time < dashStartDeadline)
            {
                if (!CanContinueSkillExecution()) yield break;
                if (usingPvpLock && PlayerCombat.CanPvpDamage(_combat, lockedPvpTarget))
                {
                    RotateTowardPoint(lockedPvpTarget.transform.position, fallbackForward, 720f, Time.deltaTime);
                    UpdateSkill2IndicatorToPoint(lockedPvpTarget.transform.position, transform.forward, initialPlannedDist, targetEdgeRadius, empowered);
                }
                else
                {
                    RotateTowardSkill2Target(lockedTarget, fallbackForward, 720f, Time.deltaTime);
                    UpdateSkill2Indicator(lockedTarget, transform.forward, initialPlannedDist, targetEdgeRadius, empowered);
                }
                yield return null;
            }
            if (!CanContinueSkillExecution()) yield break;

            // 2) ช่วง Airborne Leap-Dash (~0.16s -> ~0.71s) ติดตามเป้าหมายแม้ศัตรูขยับ + ปิด Gravity ชั่วคราวแล้วคืนใน finally
            if (_rb != null && !_rb.isKinematic)
            {
                _savedGravityState = _rb.useGravity;
                _rb.useGravity = false;
                _gravitySuppressedByDash = true;
            }

            float dashStartTime = Time.time;
            float dashDuration = AureliaSkillCatalog.Skill2LeapDuration;
            float dashEndDeadline = dashStartTime + dashDuration + 0.06f;
            float maxTotalDash = (lockedTarget != null || usingPvpLock)
                ? AureliaSkillCatalog.Skill2MaxLeapDistance
                : AureliaSkillCatalog.Skill2NoTargetDashDistance;
            float traveled = 0f;
            float prevCurveT = 0f;

            while (!_evDashEnd && Time.time < dashEndDeadline)
            {
                if (!CanContinueSkillExecution()) yield break;

                float dt = Time.deltaTime;
                bool enemyAlive = lockedTarget != null && lockedTarget.IsSpawned && lockedTarget.IsAlive;
                bool pvpAlive = usingPvpLock && lockedPvpTarget != null && PlayerCombat.CanPvpDamage(_combat, lockedPvpTarget);
                bool targetAlive = enemyAlive || pvpAlive;

                Vector3 moveDir = fallbackForward;
                float remainingAllowed = Mathf.Max(0f, maxTotalDash - traveled);
                float desiredRemainDist = remainingAllowed;

                if (targetAlive)
                {
                    Vector3 targetWorldPos = enemyAlive ? lockedTarget.transform.position : lockedPvpTarget.transform.position;
                    RotateTowardPoint(targetWorldPos, fallbackForward, 720f, dt);
                    Vector3 toTarget = targetWorldPos - transform.position;
                    toTarget.y = 0f;
                    float centerDist = toTarget.magnitude;
                    if (centerDist > 0.05f) moveDir = toTarget / centerDist;

                    float desiredStop = targetEdgeRadius + AureliaSkillCatalog.Skill2StopOffsetFromTargetEdge;
                    desiredRemainDist = Mathf.Max(0f, centerDist - desiredStop);
                }
                else
                {
                    if (lockedTarget != null || usingPvpLock) break;
                }

                float normT = Mathf.Clamp01((Time.time - dashStartTime) / Mathf.Max(0.05f, dashDuration));
                float curveT = Mathf.SmoothStep(0f, 1f, normT);
                float deltaCurve = Mathf.Max(0f, curveT - prevCurveT);
                prevCurveT = curveT;

                float remainingCurve = Mathf.Max(0.05f, 1f - curveT + deltaCurve);
                float stepDist = targetAlive
                    ? Mathf.Min(desiredRemainDist, Mathf.Min(remainingAllowed, (desiredRemainDist / remainingCurve) * deltaCurve + desiredRemainDist * dt * 2.2f))
                    : Mathf.Min(remainingAllowed, maxTotalDash * deltaCurve);
                stepDist = Mathf.Min(stepDist, 0.55f);

                if (stepDist > 0.002f)
                {
                    if (TryAdvanceLeapSafely(moveDir, stepDist, ignoreTarget: enemyAlive ? lockedTarget : null))
                        traveled += stepDist;
                    else
                        break; // ชนกำแพง/ขอบ SafeZone/ขอบเหว -> หยุดอย่างปลอดภัย
                }

                if (pvpAlive)
                    UpdateSkill2IndicatorToPoint(lockedPvpTarget.transform.position, moveDir, Mathf.Max(0.8f, desiredRemainDist), targetEdgeRadius, empowered);
                else
                    UpdateSkill2Indicator(enemyAlive ? lockedTarget : null, moveDir, Mathf.Max(0.8f, desiredRemainDist), targetEdgeRadius, empowered);
                yield return null;
            }

            RestoreDashGravityIfNeeded();
            _rangeIndicator?.Hide();

            if (!CanContinueSkillExecution()) yield break;

        // 3) ช่วงดาบฟาดลงพื้น (DashEnd ~0.71s -> AnimEvent_SkillHit(3) ~0.83s): เปิด BladeSweep ตรวจโดนที่ใบดาบจริง!
            _skillSweepSequence++;
            _bladeSweep?.BeginSweep(_skillSweepSequence);

            float impactMult = empowered
                ? spec.BaseDamageMultiplier * spec.EmpoweredCritMultiplier
                : spec.BaseDamageMultiplier;
            float staggerDur = empowered
                ? AureliaSkillCatalog.Skill2EmpoweredBossStaggerSeconds
                : AureliaSkillCatalog.Skill2MobStaggerSeconds;

            // เผื่อหน้าต่างตรวจหลัง AnimEvent_SkillHit(3) อย่างน้อย 0.06s กรณีเฟรมกระแทกตรงกับจังหวะสลับท่า
            float impactDeadline = castStart + AureliaSkillCatalog.Skill2ImpactTime + 0.08f;
            int bladeHitsTotal = 0;

            while (!_evSkillHit3 && Time.time < impactDeadline)
            {
                if (!CanContinueSkillExecution()) yield break;
                if (usingPvpLock && PlayerCombat.CanPvpDamage(_combat, lockedPvpTarget))
                    RotateTowardPoint(lockedPvpTarget.transform.position, transform.forward, 540f, Time.deltaTime);
                else
                    RotateTowardSkill2Target(lockedTarget, transform.forward, 540f, Time.deltaTime);
                bladeHitsTotal += ProcessSkill2BladeSweepHits(impactMult, empowered, staggerDur);
                yield return null;
            }
            if (!CanContinueSkillExecution()) yield break;

            // ตรวจใบดาบอีกครั้งตรงเฟรมกระแทกพอดี (AnimEvent_SkillHit(3))
            bladeHitsTotal += ProcessSkill2BladeSweepHits(impactMult, empowered, staggerDur);

            // Impact Assist เฉพาะเป้าหมายหลักที่ล็อคไว้: ตรวจทั้งแนวใบดาบและระยะหน้าตัวผู้เล่นเผื่อจังหวะสวิงหรือบอสขยับถอยตอนง้างท่า
            if (lockedTarget != null && lockedTarget.IsSpawned && lockedTarget.IsAlive && !_breakerPrimaryHits.Contains(lockedTarget))
            {
                Vector3 bladeBase = _bladeSweep != null ? _bladeSweep.BladeBaseWorld : transform.position + Vector3.up * 0.9f;
                Vector3 bladeTip = _bladeSweep != null ? _bladeSweep.BladeTipWorld : transform.position + transform.forward * 1.45f;
                Vector3 closestOnBody = lockedTarget.BodyCollider != null
                    ? BladeSweepDetector.ClosestPointOnColliderToSegment(lockedTarget.BodyCollider, bladeBase, bladeTip)
                    : lockedTarget.transform.position + Vector3.up * 1.0f;
                Vector3 closestOnBlade = BladeSweepDetector.ClosestPointOnSegment(bladeBase, bladeTip, closestOnBody);
                float distToBlade = Vector3.Distance(closestOnBody, closestOnBlade);
                float planarEdgeDist = GetPlanarDistanceToEnemyEdge(transform.position, lockedTarget);
                Vector3 toTarget = closestOnBody - transform.position;
                toTarget.y = 0f;
                bool inFrontOrClose = planarEdgeDist <= 1.85f || toTarget.sqrMagnitude < 0.01f || Vector3.Dot(toTarget.normalized, transform.forward) > -0.25f;

                if (inFrontOrClose && (distToBlade <= Mathf.Max(2.35f, AureliaSkillCatalog.Skill2ImpactAssistRadius) || planarEdgeDist <= 3.05f))
                {
                    ApplySingleSkill2BladeHit(lockedTarget, closestOnBody, transform.forward, impactMult, empowered, staggerDur);
                    bladeHitsTotal++;
                }
            }

            _bladeSweep?.EndSweep();

            // จุดกระแทก VFX และคลื่นช็อกเวฟรอง: ยึดด้านหน้าของตัวละคร 1.1..2.3m (อิงปลายดาบจริงเมื่ออยู่หน้าตัว) เพื่อไม่ให้จุดกระแทกเลยเป้าตัวเล็ก
            Vector3 rawBladeImpact = _bladeSweep != null ? _bladeSweep.BladeTipWorld : transform.position + transform.forward * 1.45f;
            Vector3 flatBladeOffset = new Vector3(rawBladeImpact.x - transform.position.x, 0f, rawBladeImpact.z - transform.position.z);
            float forwardProj = Mathf.Clamp(Vector3.Dot(flatBladeOffset, transform.forward), 1.05f, 2.30f);
            Vector3 clampedImpactXZ = transform.position + transform.forward * forwardProj;
            float groundY = SandboxWorldSpawner.SampleGroundY(clampedImpactXZ, transform.position.y);
            Vector3 impactOrigin = new Vector3(clampedImpactXZ.x, groundY, clampedImpactXZ.z);

            // PvP Parity: ดาบหลักของ Aurelia [X] ทำดาเมจเต็ม (2.20x–3.63x * 0.55 PvP scaling) ใส่ผู้เล่น PvP ในระยะใบดาบ (และกันโดน Shockwave ซ้ำ!)
            bladeHitsTotal += ApplyPrimarySkill2PvpHits(impactOrigin, impactMult, empowered);

            RPC_BroadcastBreakerImpact(impactOrigin, empowered, isSecondaryWave: false);

            // Shockwave รองรอบปลายดาบ (65% ATK) ให้ศัตรูรอบข้าง — เป้าที่โดนดาบหลักแล้วไม่โดนซ้ำ!
            float shockRadius = empowered ? spec.EmpoweredRadius : AureliaSkillCatalog.Skill2SecondaryShockwaveRadius;
            int shockHits = ApplyAoESkillHits(
                origin: impactOrigin,
                radius: shockRadius,
                maxTargets: spec.MaxTargets,
                damageMultiplier: AureliaSkillCatalog.Skill2SecondaryShockwaveMultiplier,
                isCrit: false,
                slot: SkillSlotIndex.Skill2,
                empowered: empowered,
                applySunder: true,
                staggerDuration: AureliaSkillCatalog.Skill2MobStaggerSeconds * 0.7f,
                allowBossStagger: false,
                excludeSet: _breakerPrimaryHits,
                excludePvpSet: _breakerPrimaryPvpHits);

            int totalImpactHits = bladeHitsTotal + shockHits;
            if (totalImpactHits > 0)
            {
                _combat.TriggerLocalDirectionalHitFeedback(
                    Vector3.down,
                    empowered ? 0.095f : 0.072f,
                    empowered ? 0.65f : 0.50f,
                    empowered ? 0.28f : 0.22f,
                    empowered ? -6.0f : -4.0f);
            }
            else
            {
                _combat.TriggerLocalDirectionalHitFeedback(Vector3.down, 0f, 0.22f, 0.14f, -1.8f);
            }

            // Empowered Secondary Ground Shockwave Pulse (+45% ATK)
            if (empowered)
            {
                yield return new WaitForSeconds(AureliaSkillCatalog.Skill2EmpoweredPulseDelay);
                if (!CanContinueSkillExecution()) yield break;

                RPC_BroadcastBreakerImpact(impactOrigin, true, isSecondaryWave: true);

                int pulseHits = ApplyAoESkillHits(
                    origin: impactOrigin,
                    radius: shockRadius + 0.65f,
                    maxTargets: spec.MaxTargets,
                    damageMultiplier: AureliaSkillCatalog.Skill2EmpoweredPulseMultiplier,
                    isCrit: false,
                    slot: SkillSlotIndex.Skill2,
                    empowered: true,
                    applySunder: false,
                    staggerDuration: 0f,
                    allowBossStagger: false,
                    excludeSet: null);

                if (pulseHits > 0)
                    _combat.TriggerLocalDirectionalHitFeedback(Vector3.down, 0.045f, 0.28f, 0.16f, -2.5f);
            }

            float recoverDeadline = castStart + spec.CastLockDuration;
            while (!_evRecover && Time.time < recoverDeadline)
            {
                if (!CanContinueSkillExecution()) yield break;
                yield return null;
            }
        }
        finally
        {
            RestoreDashGravityIfNeeded();
            _bladeSweep?.EndSweep();
            _rangeIndicator?.Hide();
            FinishSkillCast();
        }
    }

    private float ComputePlannedSkill2DashDistance(EnemyNPC lockedTarget, float targetEdgeRadius)
    {
        if (lockedTarget == null || !lockedTarget.IsSpawned || !lockedTarget.IsAlive)
            return AureliaSkillCatalog.Skill2NoTargetDashDistance;
        return ComputePlannedSkill2DashDistanceToPoint(lockedTarget.transform.position, targetEdgeRadius);
    }

    private float ComputePlannedSkill2DashDistanceToPoint(Vector3 targetPos, float targetEdgeRadius)
    {
        Vector3 toTarget = targetPos - transform.position;
        toTarget.y = 0f;
        float desired = toTarget.magnitude - (targetEdgeRadius + AureliaSkillCatalog.Skill2StopOffsetFromTargetEdge);
        return Mathf.Clamp(desired, 0f, AureliaSkillCatalog.Skill2MaxLeapDistance);
    }

    private void RotateTowardSkill2Target(EnemyNPC target, Vector3 fallbackForward, float degPerSec, float dt)
    {
        if (target != null && target.IsSpawned && target.IsAlive)
            RotateTowardPoint(target.transform.position, fallbackForward, degPerSec, dt);
        else
            RotateTowardPoint(transform.position + fallbackForward, fallbackForward, degPerSec, dt);
    }

    private void RotateTowardPoint(Vector3 targetPos, Vector3 fallbackForward, float degPerSec, float dt)
    {
        Vector3 dir = fallbackForward;
        Vector3 to = targetPos - transform.position;
        to.y = 0f;
        if (to.sqrMagnitude > 0.01f) dir = to.normalized;
        if (dir.sqrMagnitude > 0.001f)
        {
            Quaternion wanted = Quaternion.LookRotation(dir, Vector3.up);
            transform.rotation = Quaternion.RotateTowards(transform.rotation, wanted, degPerSec * dt);
        }
    }

    private void UpdateSkill2Indicator(EnemyNPC lockedTarget, Vector3 dir, float plannedDist, float targetEdgeRadius, bool empowered)
    {
        if (!IsLocallyControlled || _rangeIndicator == null) return;
        bool hasTarget = lockedTarget != null && lockedTarget.IsSpawned && lockedTarget.IsAlive;
        Vector3 endPos = hasTarget
            ? lockedTarget.transform.position
            : transform.position + dir.normalized * Mathf.Max(1f, plannedDist);
        float ringRadius = hasTarget ? Mathf.Clamp(targetEdgeRadius + 0.45f, 0.85f, 3.0f) : 1.15f;
        _rangeIndicator.Show(transform.position, endPos, hasTarget, ringRadius, empowered, autoHideSeconds: 0.45f);
    }

    private void UpdateSkill2IndicatorToPoint(Vector3 targetPos, Vector3 dir, float plannedDist, float targetEdgeRadius, bool empowered)
    {
        if (!IsLocallyControlled || _rangeIndicator == null) return;
        float ringRadius = Mathf.Clamp(targetEdgeRadius + 0.45f, 0.85f, 3.0f);
        _rangeIndicator.Show(transform.position, targetPos, true, ringRadius, empowered, autoHideSeconds: 0.45f);
    }

    private int ApplyPrimarySkill2PvpHits(Vector3 impactOrigin, float impactMult, bool empowered)
    {
        if (_combat == null || !_combat.IsPvpFlagged || _combat.Object == null || !_combat.Object.IsValid) return 0;

        int baseAtk = Mathf.Max(1, _combat.TotalAttackDamage);
        int pvpDmg = Mathf.Max(1, Mathf.RoundToInt(baseAtk * impactMult * 0.55f));
        float bladeReach = empowered ? 2.45f : 2.10f;
        int hits = 0;

        for (int i = 0; i < PlayerCombat.All.Count; i++)
        {
            PlayerCombat target = PlayerCombat.All[i];
            if (!PlayerCombat.CanPvpDamage(_combat, target)) continue;
            if (_breakerPrimaryPvpHits.Contains(target)) continue;

            Vector3 diff = target.transform.position - impactOrigin;
            if (Mathf.Abs(diff.y) > 3.2f) continue;
            diff.y = 0f;
            if (diff.magnitude > bladeReach) continue;

            _breakerPrimaryPvpHits.Add(target);
            Vector3 hitDir = diff.sqrMagnitude > 0.001f ? diff.normalized : transform.forward;
            target.RPC_ReceivePvpDamage(_combat.Object.Id, pvpDmg, empowered, target.transform.position + Vector3.up * 1.1f, hitDir);
            hits++;
        }

        if (hits > 0)
        {
            _combat.MarkCombatActivity();
            _lastValorCombatTime = Time.time;
        }
        return hits;
    }

    private int ProcessSkill2BladeSweepHits(float impactMult, bool empowered, float staggerDur)
    {
        if (_bladeSweep == null || !_bladeSweep.IsSweepActive) return 0;
        int count = _bladeSweep.SampleSweep(_skillBladeHits, radiusOverride: 0.34f, edgeGraceOverride: 0.35f);
        int applied = 0;
        for (int i = 0; i < count; i++)
        {
            BladeHitResult hit = _skillBladeHits[i];
            if (hit.Target == null || !hit.Target.IsSpawned || !hit.Target.IsAlive) continue;
            if (_breakerPrimaryHits.Contains(hit.Target)) continue;

            ApplySingleSkill2BladeHit(hit.Target, hit.HitPoint, hit.HitDirection, impactMult, empowered, staggerDur);
            applied++;
        }
        return applied;
    }

    private void ApplySingleSkill2BladeHit(EnemyNPC npc, Vector3 hitPoint, Vector3 hitDir, float impactMult, bool empowered, float staggerDur)
    {
        if (npc == null || !_breakerPrimaryHits.Add(npc)) return;

        int baseAtk = Mathf.Max(1, _combat.TotalAttackDamage);
        int rawDamage = Mathf.Max(1, Mathf.RoundToInt(baseAtk * impactMult));

        npc.RPC_ApplySunder(AureliaSkillCatalog.Skill2SunderDurationSeconds);
        SunderApplied?.Invoke(npc);
        if (_combat != null && _combat.GmOneHitKill)
            npc.RPC_GmInstantKill();
        else
            npc.RPC_TakeSkillDamage(
                (npc != null && npc.IsBoss && FishingInventoryState.HasDeepSetMastery && _combat != null && _combat.IsLocallyControlled)
                    ? Mathf.Max(1, Mathf.RoundToInt(rawDamage * 1.06f))
                    : rawDamage,
                isCrit: empowered, (byte)SkillSlotIndex.Skill2, empowered, hitPoint, hitDir);

        if (staggerDur > 0.05f)
            npc.RPC_ApplySkillStagger(staggerDur, allowBossStagger: empowered);

        _combat.MarkCombatActivity();
        _lastValorCombatTime = Time.time;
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
        RestoreDashGravityIfNeeded();
        _bladeSweep?.EndSweep();
        _rangeIndicator?.Hide();
        if (_capsule != null) _capsule.MovementLocked = _combat != null && _combat.IsDead;
        if (_combat != null) _combat.IsSkillCasting = false;
        if (_isSpawned && Object != null && Object.IsValid && Object.HasStateAuthority)
            NetworkIsCastingSkill = false;
    }

    /// <summary>
    /// ตรวจ CapsuleCast + Ground Raycast + SafeZone Boundary + Max Vertical Climb ก่อนเคลื่อนที่ระหว่างพุ่ง
    /// ยกเว้น Collider ของเป้าหมายที่ล็อคไว้เพื่อไม่ให้หยุดค้างก่อนถึงระยะฟาดดาบ แต่ยังกันทะลุกำแพง/รั้ว/เหว 100%
    /// </summary>
    private bool TryAdvanceLeapSafely(Vector3 dir, float stepDist, EnemyNPC ignoreTarget, bool ignoreAllEnemies = false)
    {
        if (stepDist <= 0.0001f) return true;

        Vector3 current = transform.position;
        Vector3 next = current + dir * stepDist;

        // ห้ามพุ่งทะลุเข้าไปใน Safe Zone
        if (SafeZone.IsPointInAnySafeZone(next))
            return false;

        // CapsuleCast ตรวจสิ่งกีดขวางแข็ง (กำแพง/รั้ว/เสา) — ยกเว้นตัวเป้าหมายที่ล็อค ผู้เล่นคนอื่น พื้น/ทางลาด และไอเทมดรอป
        float capsuleRadius = 0.34f;
        Vector3 p1 = current + Vector3.up * 0.65f;
        Vector3 p2 = current + Vector3.up * 1.65f;
        RaycastHit[] hits = Physics.CapsuleCastAll(p1, p2, capsuleRadius, dir, stepDist + 0.12f, leapObstacleMask, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < hits.Length; i++)
        {
            Collider col = hits[i].collider;
            if (col == null) continue;
            if (col.transform.IsChildOf(transform) || col.transform == transform) continue;
            if (ignoreTarget != null && (col.transform.IsChildOf(ignoreTarget.transform) || col.transform == ignoreTarget.transform)) continue;
            if (col.GetComponentInParent<PlayerCombat>() != null) continue;
            if (hits[i].normal.y >= 0.55f) continue; // ทางลาด/พื้นเดินได้ไม่ถือเป็นกำแพง
            if (col.GetComponentInParent<EnemyNPC>() != null && (ignoreAllEnemies || ignoreTarget != null)) continue; // มอนสเตอร์ไม่หยุดท่าพุ่ง/วาร์ป
            return false;
        }

        // Ground Raycast กันพุ่งตกเหว/ออกนอกพื้นที่เดินได้ และกันใช้สกิลปีนที่สูงเกิน 1.25m
        if (!Physics.Raycast(next + Vector3.up * 1.4f, Vector3.down, out RaycastHit groundHit, 3.6f, leapObstacleMask, QueryTriggerInteraction.Ignore))
            return false;
        if (groundHit.point.y - current.y > AureliaSkillCatalog.Skill2MaxVerticalClimbMeters)
            return false;

        Vector3 targetPos = new Vector3(next.x, Mathf.Lerp(current.y, groundHit.point.y, 0.65f), next.z);
        if (_cc != null && _cc.enabled)
        {
            _cc.Move(targetPos - current);
            if (_rb != null) _rb.position = transform.position;
        }
        else if (_rb != null && !_rb.isKinematic)
        {
            _rb.MovePosition(targetPos);
        }
        else
        {
            transform.position = targetPos;
        }

        return true;
    }

    // ------------------------------------------------------------------ Authoritative AoE Target Evaluation (Collider-Edge Accurate)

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
        bool allowBossStagger,
        HashSet<EnemyNPC> excludeSet,
        HashSet<PlayerCombat> excludePvpSet = null)
    {
        if (_combat == null || _combat.IsDead) return 0;
        if (_combat.IsInSafeZone || SafeZone.IsPointInAnySafeZone(transform.position)) return 0;

        _sTargetBuffer.Clear();

        for (int i = 0; i < EnemyNPC.All.Count; i++)
        {
            EnemyNPC npc = EnemyNPC.All[i];
            if (npc == null || !npc.IsSpawned || !npc.IsAlive) continue;
            if (excludeSet != null && excludeSet.Contains(npc)) continue;

            // วัดระยะแนวราบถึง "ผิว Collider" ของศัตรูจริง (ไม่ใช่แค่ Pivot)
            float edgeDist = GetPlanarDistanceToEnemyEdge(origin, npc);
            if (edgeDist > radius) continue;

            // กันตีทะลุกำแพงสูงหรือต่างระดับชั้นมากเกินไป (วัดจากจุดที่ใกล้สุดบน Collider เพื่อรองรับบอสบิน/ตัวสูง)
            float closestY = npc.BodyCollider != null
                ? npc.BodyCollider.ClosestPoint(origin + Vector3.up * 1.0f).y
                : npc.transform.position.y;
            if (Mathf.Abs(closestY - (origin.y + 1.0f)) > 4.5f) continue;

            _sTargetBuffer.Add(npc);
        }

        if (_sTargetBuffer.Count == 0)
            return ApplyPvpSkillAreaDamage(origin, radius, damageMultiplier, isCrit, excludePvpSet);

        _sTargetBuffer.Sort((a, b) =>
        {
            float da = GetPlanarDistanceToEnemyEdge(origin, a);
            float db = GetPlanarDistanceToEnemyEdge(origin, b);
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

            Vector3 hitPoint = npc.BodyCollider != null
                ? npc.BodyCollider.ClosestPoint(origin + Vector3.up * 1.0f)
                : npc.transform.position + Vector3.up * 1.0f;
            Vector3 hitDir = npc.transform.position - origin;
            hitDir.y = 0f;
            hitDir = hitDir.sqrMagnitude > 0.001f ? hitDir.normalized : transform.forward;

            if (applySunder)
            {
                npc.RPC_ApplySunder(AureliaSkillCatalog.Skill2SunderDurationSeconds);
                SunderApplied?.Invoke(npc);
            }

            if (_combat != null && _combat.GmOneHitKill)
                npc.RPC_GmInstantKill();
            else
                npc.RPC_TakeSkillDamage(
                    (npc != null && npc.IsBoss && FishingInventoryState.HasDeepSetMastery && _combat != null && _combat.IsLocallyControlled)
                        ? Mathf.Max(1, Mathf.RoundToInt(rawDamage * 1.06f))
                        : rawDamage,
                    isCrit, (byte)slot, empowered, hitPoint, hitDir);

            if (staggerDuration > 0.05f)
            {
                npc.RPC_ApplySkillStagger(staggerDuration, allowBossStagger);
            }

            appliedHits++;
        }

        appliedHits += ApplyPvpSkillAreaDamage(origin, radius, damageMultiplier, isCrit, excludePvpSet);

        if (appliedHits > 0)
        {
            _combat.MarkCombatActivity();
            _lastValorCombatTime = Time.time;
        }

        return appliedHits;
    }

    private int ApplyPvpSkillAreaDamage(Vector3 origin, float radius, float damageMultiplier, bool isCrit, HashSet<PlayerCombat> excludePvpSet = null)
    {
        if (_combat == null || !_combat.IsPvpFlagged || _combat.Object == null || !_combat.Object.IsValid) return 0;
        int baseAtk = Mathf.Max(1, _combat.TotalAttackDamage);
        int pvpDmg = Mathf.Max(1, Mathf.RoundToInt(baseAtk * damageMultiplier * 0.55f));
        int hits = 0;
        for (int i = 0; i < PlayerCombat.All.Count; i++)
        {
            PlayerCombat target = PlayerCombat.All[i];
            if (!PlayerCombat.CanPvpDamage(_combat, target)) continue;
            if (excludePvpSet != null && excludePvpSet.Contains(target)) continue;
            Vector3 diff = target.transform.position - origin;
            if (Mathf.Abs(diff.y) > 3.5f) continue;
            diff.y = 0f;
            if (diff.magnitude > radius + 0.7f) continue;

            Vector3 hitDir = diff.sqrMagnitude > 0.001f ? diff.normalized : transform.forward;
            target.RPC_ReceivePvpDamage(_combat.Object.Id, pvpDmg, isCrit, target.transform.position + Vector3.up * 1.1f, hitDir);
            hits++;
        }
        return hits;
    }

    // ------------------------------------------------------------------ Networked Animation & Owner-Bound VFX RPCs

    [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
    private void RPC_BroadcastSkillCast(byte slotByte, NetworkBool empowered, Vector3 origin, Vector3 forward)
    {
        SkillSlotIndex slot = (SkillSlotIndex)slotByte;

        // Play synced skill animation on this player's Animator
        _animDriver?.PlaySkillAnimation(slot);

        // ชูมุมกล้อง Action Camera สไตล์ Wukong / Where Winds Meet ตอนปล่อยสกิลใหญ่ [Q] / [X]
        if (IsLocallyControlled)
        {
            bool isMage = characterIdentity == CharacterIdentityId.Elara;
            PlayerFollowCamera.NotifySkillChoreography(slot, (bool)empowered || HasElaraComboOvercharge, isMage);
        }

        // Skill 1 VFX ถูกยิงตรงจังหวะ AnimEvent_SkillHit(1) ผ่าน RPC_BroadcastCycloneVfx
        if (slot == SkillSlotIndex.Skill2 && characterIdentity == CharacterIdentityId.Aurelia)
        {
            bool lightweightRemote = !IsLocallyControlled;
            SpawnSovereignLeapTrailVfx(empowered, lightweightRemote);
        }
        else if (slot == SkillSlotIndex.Skill3)
        {
            bool lightweightRemote = !IsLocallyControlled;
            if (characterIdentity == CharacterIdentityId.Elara)
                SpawnAstralBlinkVfx(origin, empowered, lightweightRemote);
            else
                SpawnSolarBastionVfx(empowered, lightweightRemote);
        }
    }

    // ------------------------------------------------------------------ Aurelia Skill 3: Solar Bastion ([Z])

    private IEnumerator RunSolarBastionRoutine(bool empowered)
    {
        try
        {
            CharacterSkillSpec spec = AureliaSkillCatalog.SolarBastion;
            float castStart = Time.time;

            if (Object != null && Object.HasStateAuthority)
            {
                float bastionDur = empowered ? 5.2f : 4.0f;
                _combat.ActivateSolarBastionBuff(bastionDur);
                _combat.RestoreStamina(empowered ? 38f : 28f);
                int heal = Mathf.Max(8, Mathf.RoundToInt(_combat.MaxHealth * (empowered ? 0.12f : 0.06f)));
                _combat.HealSelf(heal);
                if (!empowered)
                    AddValor(12f);
                BossStatusEffectController.EnsureFor(_combat)?.CleanseAllStatuses(grantBonusHeal: false, silentIfEmpty: true);
            }

            if (IsLocallyControlled)
            {
                GameAudioManager.Play(empowered ? GameSfxCue.SkillEmpoweredCast : GameSfxCue.Skill3Cast);
                PlayerFollowCamera.ShakeActiveDirectional(Vector3.up, empowered ? 0.45f : 0.30f, 0.22f, empowered ? 2.6f : 1.6f);
                PlayerStatusHud.Instance?.ShowToast(
                    GameLocalization.T(
                        empowered ? "★ EMPOWERED SOLAR SANCTUARY! (-35% DMG 5.2s • Cleanse • +12% HP)" : "SOLAR BASTION! (-35% DMG 4s • Cleanse • +6% HP & +28 STA)",
                        empowered ? "★ ปราการสุริยันขั้นสุดยอด! (ลดดาเมจ 35% 5.2วิ • ล้างคำสาป • ฮีล 12%)" : "ปราการสุริยัน! (ลดดาเมจ 35% 4วิ • ล้างคำสาป • ฮีล 6% & +28 STA)"),
                    new Color(1f, 0.86f, 0.32f, 1f), 2.3f);
            }

            // จังหวะกระแทกโล่สุริยันปล่อยคลื่นกระแทกรอบตัว 360°
            float triggerAt = castStart + 0.14f;
            while (Time.time < triggerAt)
            {
                if (!CanContinueSkillExecution()) yield break;
                yield return null;
            }
            if (!CanContinueSkillExecution()) yield break;

            float radius = empowered ? Mathf.Max(5.6f, spec.EmpoweredRadius) : Mathf.Max(4.5f, spec.BaseRadius);
            float dmgMult = Mathf.Max(1.35f, spec.BaseDamageMultiplier) * (empowered ? 1.38f : 1f);
            int hits = ApplyAoESkillHits(
                origin: transform.position,
                radius: radius,
                maxTargets: spec.MaxTargets,
                damageMultiplier: dmgMult,
                isCrit: empowered,
                slot: SkillSlotIndex.Skill3,
                empowered: empowered,
                applySunder: empowered,
                staggerDuration: empowered ? 1.30f : 1.00f,
                allowBossStagger: empowered,
                excludeSet: null);

            if (hits > 0 && IsLocallyControlled)
            {
                _combat.TriggerLocalDirectionalHitFeedback(Vector3.up, empowered ? 0.055f : 0.036f, empowered ? 0.32f : 0.22f, 0.16f, -1.8f);
            }

            float recoverDeadline = castStart + spec.CastLockDuration;
            while (Time.time < recoverDeadline)
            {
                if (!CanContinueSkillExecution()) yield break;
                yield return null;
            }
        }
        finally
        {
            FinishSkillCast();
        }
    }

    // ------------------------------------------------------------------ Elara Skill 3: Astral Blink ([Z])

    private IEnumerator RunAstralBlinkRoutine(bool empowered)
    {
        try
        {
            CharacterSkillSpec spec = ElaraSkillCatalog.AstralBlink;
            float castStart = Time.time;
            Vector3 departPos = transform.position;

            if (Object != null && Object.HasStateAuthority)
            {
                // True 0.42s phase invulnerability (i-Frames) + Cleanse Chill/Burn + Stamina/Resonance sustain!
                _combat.GrantSkillInvulnerability(empowered ? 0.50f : 0.42f);
                _combat.RestoreStamina(empowered ? 30f : 20f);
                if (empowered)
                {
                    int heal = Mathf.Max(8, Mathf.RoundToInt(_combat.MaxHealth * 0.08f));
                    _combat.HealSelf(heal);
                }
                else
                {
                    AddValor(12f);
                }
                BossStatusEffectController.EnsureFor(_combat)?.CleanseAllStatuses(grantBonusHeal: false, silentIfEmpty: true);
            }
            if (IsLocallyControlled)
                GameAudioManager.Play(empowered ? GameSfxCue.SkillEmpoweredCast : GameSfxCue.Skill3Cast);

            // ระเบิด Astral Singularity ณ จุดเดิมก่อนวาร์ปออก (ชะงักมอนระยะประชิด + ดาเมจสมดุล)
            float radius = empowered ? Mathf.Max(5.4f, spec.EmpoweredRadius) : Mathf.Max(4.2f, spec.BaseRadius);
            float dmgMult = Mathf.Max(1.40f, spec.BaseDamageMultiplier) * (empowered ? 1.38f : 1f);
            ApplyAoESkillHits(
                origin: departPos,
                radius: radius,
                maxTargets: spec.MaxTargets,
                damageMultiplier: dmgMult,
                isCrit: empowered,
                slot: SkillSlotIndex.Skill3,
                empowered: empowered,
                applySunder: false,
                staggerDuration: empowered ? 1.45f : 1.10f,
                allowBossStagger: empowered,
                excludeSet: null);

            // พุ่งเทเลพอร์ตระยะกลางแบบ Frame-Rate Independent (0.14s) ตามทิศกดเดิน (หรือถอยฉากออกจากศัตรู)
            Vector3 blinkDir = Vector3.zero;
            if (_capsule != null && PlayerFollowCamera.Active != null)
            {
                var kb = UnityEngine.InputSystem.Keyboard.current;
                float h = 0f, v = 0f;
                if (kb != null)
                {
                    if (kb.dKey.isPressed) h += 1f;
                    if (kb.aKey.isPressed) h -= 1f;
                    if (kb.wKey.isPressed) v += 1f;
                    if (kb.sKey.isPressed) v -= 1f;
                }
                if (Mathf.Abs(h) > 0.1f || Mathf.Abs(v) > 0.1f)
                {
                    Vector3 camFwd = PlayerFollowCamera.Active.transform.forward; camFwd.y = 0f; camFwd.Normalize();
                    Vector3 camRight = PlayerFollowCamera.Active.transform.right; camRight.y = 0f; camRight.Normalize();
                    blinkDir = (camFwd * v + camRight * h).normalized;
                }
            }
            if (blinkDir.sqrMagnitude < 0.01f)
            {
                blinkDir = -transform.forward;
                blinkDir.y = 0f;
                blinkDir = blinkDir.sqrMagnitude > 0.01f ? blinkDir.normalized : Vector3.back;
            }

            float totalDist = empowered ? 9.0f : 7.5f;
            const float warpDuration = 0.14f;
            float warped = 0f;
            float warpElapsed = 0f;
            while (warpElapsed < warpDuration && warped < totalDist)
            {
                if (!CanContinueSkillExecution()) yield break;
                float dt = Time.deltaTime;
                warpElapsed += dt;
                float targetDist = Mathf.Min(totalDist, totalDist * Mathf.Clamp01(warpElapsed / warpDuration));
                float remainStep = targetDist - warped;
                // แบ่งเดินทีละ <= 0.50m และ ignoreAllEnemies = true เพื่อให้วาร์ปผ่านมอนได้ลื่นไม่ติด 0m และไม่ทะลุกำแพงแม้ FPS ตก!
                bool blocked = false;
                while (remainStep > 0.01f)
                {
                    float sub = Mathf.Min(0.50f, remainStep);
                    if (!TryAdvanceLeapSafely(blinkDir, sub, ignoreTarget: null, ignoreAllEnemies: true))
                    {
                        blocked = true;
                        break;
                    }
                    warped += sub;
                    remainStep -= sub;
                }
                if (blocked) break;
                yield return null;
            }

            Vector3 arrivePos = transform.position;
            RPC_BroadcastElaraBlinkArrival(departPos, arrivePos, empowered);
            if (IsLocallyControlled)
            {
                PlayerFollowCamera.ShakeActiveDirectional(blinkDir, empowered ? 0.38f : 0.25f, 0.18f, empowered ? 3.0f : 2.0f);
                PlayerStatusHud.Instance?.ShowToast(
                    GameLocalization.T(
                        empowered ? "★ EMPOWERED ASTRAL BLINK! (Phase i-Frame • Cleanse • +8% HP)" : "ASTRAL BLINK! (Phase i-Frame • Cleanse • +20 STA)",
                        empowered ? "★ พริบตาแอสทรัลขั้นสุดยอด! (อมตะชั่วขณะ • ล้างสถานะ • ฮีล 8%)" : "พริบตาแอสทรัล! (อมตะชั่วขณะ • ล้างสถานะ • +20 STA)"),
                    new Color(0.52f, 0.92f, 1.00f, 1f), 2.0f);
            }

            float recoverDeadline = castStart + spec.CastLockDuration;
            while (Time.time < recoverDeadline)
            {
                if (!CanContinueSkillExecution()) yield break;
                yield return null;
            }
        }
        finally
        {
            FinishSkillCast();
        }
    }

    [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
    private void RPC_BroadcastElaraBlinkArrival(Vector3 departPos, Vector3 arrivePos, NetworkBool empowered)
    {
        SpawnAstralBlinkArrivalAndBeamVfx(departPos, arrivePos, empowered, !IsLocallyControlled);
    }

    private void SpawnSolarBastionVfx(bool empowered, bool lightweightRemote)
    {
        float radius = empowered ? Mathf.Max(5.6f, AureliaSkillCatalog.SolarBastion.EmpoweredRadius) : Mathf.Max(4.5f, AureliaSkillCatalog.SolarBastion.BaseRadius);
        float sanctuaryDur = empowered ? 5.2f : 4.0f;

        // 1) วงคลื่นระเบิดสุริยัน + เสารัศมีทอง 6 ต้นตอนกดใช้
        var burstRoot = new GameObject("VFX_Aurelia_SolarBastionBurst");
        burstRoot.transform.position = new Vector3(transform.position.x, transform.position.y + 0.12f, transform.position.z);

        var outerRing = BuildFlatRingMesh("SolarBastionOuter", radius * 0.74f, radius, lightweightRemote ? 16 : 32, GetVfxMaterial(goldAccent: true, shockwave: false));
        outerRing.transform.SetParent(burstRoot.transform, false);

        var innerRing = BuildFlatRingMesh("SolarBastionInner", radius * 0.36f, radius * 0.54f, lightweightRemote ? 14 : 24, GetVfxMaterial(goldAccent: false, shockwave: true));
        innerRing.transform.SetParent(burstRoot.transform, false);
        innerRing.transform.localPosition = new Vector3(0f, 0.08f, 0f);

        Light flashLight = null;
        if (!lightweightRemote)
        {
            Color goldCol = empowered ? new Color(1.00f, 0.88f, 0.28f, 0.78f) : new Color(1.00f, 0.76f, 0.22f, 0.68f);
            for (int i = 0; i < 6; i++)
            {
                float ang = i * 60f * Mathf.Deg2Rad;
                Vector3 pPos = new Vector3(Mathf.Cos(ang) * radius * 0.62f, 2.2f, Mathf.Sin(ang) * radius * 0.62f);
                CreateUltimatePrimitive(burstRoot.transform, $"BastionLightPillar_{i}", PrimitiveType.Cylinder,
                    pPos, new Vector3(0.24f, 2.2f, 0.24f), goldCol);
            }
            var lGo = new GameObject("BastionFlashLight");
            lGo.transform.SetParent(burstRoot.transform, false);
            lGo.transform.localPosition = new Vector3(0f, 2.2f, 0f);
            flashLight = lGo.AddComponent<Light>();
            flashLight.type = LightType.Point;
            flashLight.color = new Color(1.00f, 0.84f, 0.30f);
            flashLight.intensity = empowered ? 8.5f : 6.0f;
            flashLight.range = radius * 2.4f;
        }

        SpawnPlayerSkillSparkBurst(transform.position + Vector3.up * 0.6f, radius * 0.85f,
            new Color(1.00f, 0.84f, 0.26f, 1f), new Color(1.00f, 0.98f, 0.78f, 1f), lightweightRemote ? 14 : (empowered ? 36 : 24));

        var burstAnim = burstRoot.AddComponent<UltimateCataclysmVfxRunner>();
        burstAnim.Init(duration: 0.78f, spinDegreesPerSec: 260f, startScale: 0.30f, endScale: 1.08f, riseSpeed: 0.10f, fadePointLight: flashLight);

        // 2) โล่โดมสุริยันติดตัว Aurelia ตลอดระยะเวลาบัฟ (-35% DMG) เพื่อให้ทั้งตัวเองและเพื่อนเห็นชัดว่ากำลังมีเกราะสุริยัน!
        var shieldRoot = new GameObject("VFX_Aurelia_SolarSanctuaryDome");
        shieldRoot.transform.SetParent(transform, false);
        float invY = 1f / Mathf.Max(0.1f, Mathf.Abs(transform.lossyScale.y));
        shieldRoot.transform.localPosition = Vector3.zero;
        shieldRoot.transform.localScale = Vector3.one * invY;

        CreateUltimatePrimitive(shieldRoot.transform, "SanctuarySphere", PrimitiveType.Sphere,
            new Vector3(0f, 1.05f, 0f), new Vector3(2.35f, 2.35f, 2.35f),
            empowered ? new Color(1.00f, 0.86f, 0.26f, 0.20f) : new Color(1.00f, 0.74f, 0.20f, 0.16f));

        var auraHalo = BuildFlatRingMesh("SanctuaryHalo", 1.05f, 1.35f, lightweightRemote ? 16 : 28, GetVfxMaterial(goldAccent: true, shockwave: false));
        auraHalo.transform.SetParent(shieldRoot.transform, false);
        auraHalo.transform.localPosition = new Vector3(0f, 0.09f, 0f);

        var shieldRunner = shieldRoot.AddComponent<UltimateAnchoredAuraRunner>();
        shieldRunner.Init(duration: sanctuaryDur, spinDegreesPerSec: 95f, baseScale: invY, ownerCombat: _combat);
    }

    private void SpawnAstralBlinkVfx(Vector3 atPos, bool empowered, bool lightweightRemote)
    {
        float radius = empowered ? Mathf.Max(5.4f, ElaraSkillCatalog.AstralBlink.EmpoweredRadius) : Mathf.Max(4.2f, ElaraSkillCatalog.AstralBlink.BaseRadius);
        var root = new GameObject("VFX_Elara_AstralBlinkDepart");
        root.transform.position = new Vector3(atPos.x, atPos.y + 0.12f, atPos.z);

        var outerRing = BuildFlatRingMesh("BlinkDepartOuter", radius * 0.64f, radius, lightweightRemote ? 16 : 28, GetArcaneVfxMaterial(violetAccent: true));
        outerRing.transform.SetParent(root.transform, false);

        var innerRing = BuildFlatRingMesh("BlinkDepartInner", radius * 0.28f, radius * 0.46f, lightweightRemote ? 12 : 20, GetArcaneVfxMaterial(violetAccent: false));
        innerRing.transform.SetParent(root.transform, false);
        innerRing.transform.localPosition = new Vector3(0f, 0.08f, 0f);

        // ร่างแสง Astral Afterimage เสารัศมี ณ จุดเดิมก่อนแตกเป็นสะเก็ดดาว
        CreateUltimatePrimitive(root.transform, "AstralAfterimageCore", PrimitiveType.Cylinder,
            new Vector3(0f, 1.15f, 0f), new Vector3(0.68f, 1.15f, 0.68f),
            new Color(0.55f, 0.86f, 1.00f, 0.52f));

        SpawnPlayerSkillSparkBurst(atPos + Vector3.up * 0.9f, radius * 0.78f,
            new Color(0.66f, 0.34f, 1.00f, 1f), new Color(0.38f, 0.95f, 1.00f, 1f), lightweightRemote ? 14 : (empowered ? 34 : 24));

        var anim = root.AddComponent<UltimateCataclysmVfxRunner>();
        anim.Init(duration: 0.62f, spinDegreesPerSec: -380f, startScale: 0.28f, endScale: 1.08f, riseSpeed: 0.14f, fadePointLight: null);
    }

    private void SpawnAstralBlinkArrivalAndBeamVfx(Vector3 departPos, Vector3 arrivePos, bool empowered, bool lightweightRemote)
    {
        // 1) ลำแสง Astral Warp Beam เชื่อมจุดออกตัว -> จุดโผล่ข้ามสนามรบ!
        Vector3 p0 = departPos + Vector3.up * 1.05f;
        Vector3 p1 = arrivePos + Vector3.up * 1.05f;
        Vector3 delta = p1 - p0;
        float dist = delta.magnitude;
        if (dist > 0.6f)
        {
            var beamRoot = new GameObject("VFX_Elara_AstralWarpBeam");
            beamRoot.transform.position = (p0 + p1) * 0.5f;
            beamRoot.transform.rotation = Quaternion.LookRotation(delta / dist, Vector3.up);

            CreateUltimatePrimitive(beamRoot.transform, "WarpRibbonOuter", PrimitiveType.Cube,
                Vector3.zero, new Vector3(empowered ? 0.52f : 0.36f, empowered ? 0.52f : 0.36f, dist),
                new Color(0.64f, 0.32f, 1.00f, 0.44f));
            CreateUltimatePrimitive(beamRoot.transform, "WarpRibbonCore", PrimitiveType.Cube,
                Vector3.zero, new Vector3(0.16f, 0.16f, dist),
                new Color(0.52f, 0.96f, 1.00f, 0.86f));

            var beamRunner = beamRoot.AddComponent<UltimateStaticPillarVfxRunner>();
            beamRunner.Init(duration: 0.42f, dropFromHeight: 0f, shrinkXZOnly: false, fadePointLight: null);
        }

        // 2) วงแสง Dimensional Arrival Flash ณ จุดที่ Elara วาร์ปมาถึง
        var arrRoot = new GameObject("VFX_Elara_AstralBlinkArrive");
        arrRoot.transform.position = new Vector3(arrivePos.x, arrivePos.y + 0.14f, arrivePos.z);

        var arrRing = BuildFlatRingMesh("BlinkArriveRing", 0.55f, empowered ? 2.45f : 1.95f, lightweightRemote ? 14 : 24, GetArcaneVfxMaterial(violetAccent: false));
        arrRing.transform.SetParent(arrRoot.transform, false);

        Light flashLight = null;
        if (!lightweightRemote)
        {
            var lGo = new GameObject("BlinkArriveLight");
            lGo.transform.SetParent(arrRoot.transform, false);
            lGo.transform.localPosition = new Vector3(0f, 1.5f, 0f);
            flashLight = lGo.AddComponent<Light>();
            flashLight.type = LightType.Point;
            flashLight.color = new Color(0.42f, 0.92f, 1.00f);
            flashLight.intensity = empowered ? 7.5f : 5.5f;
            flashLight.range = 8.5f;
        }

        SpawnPlayerSkillSparkBurst(arrivePos + Vector3.up * 0.9f, 2.4f,
            new Color(0.38f, 0.94f, 1.00f, 1f), new Color(0.92f, 0.96f, 1.00f, 1f), lightweightRemote ? 12 : 24);

        var arrAnim = arrRoot.AddComponent<UltimateCataclysmVfxRunner>();
        arrAnim.Init(duration: 0.50f, spinDegreesPerSec: 440f, startScale: 0.35f, endScale: 1.15f, riseSpeed: 0.25f, fadePointLight: flashLight);
    }

    // ------------------------------------------------------------------ Elara Skill 1: Astral Nova ([Q])

    private IEnumerator RunAstralNovaRoutine(bool empowered)
    {
        try
        {
            var spec = ElaraSkillCatalog.AstralNova;
            float castStart = Time.time;
            float triggerDeadline = castStart + ElaraSkillCatalog.Skill1TriggerFallbackDelay;
            while (!_evSkillHit1 && Time.time < triggerDeadline)
            {
                if (!CanContinueSkillExecution()) yield break;
                yield return null;
            }

            if (!CanContinueSkillExecution()) yield break;

            RPC_BroadcastElaraNovaVfx(empowered);
            if (IsLocallyControlled)
                GameAudioManager.Play(empowered ? GameSfxCue.SkillEmpoweredCast : GameSfxCue.MageNovaCast);

            float radius = empowered ? spec.EmpoweredRadius : spec.BaseRadius;
            float dmgMult = spec.BaseDamageMultiplier * (empowered ? spec.EmpoweredCritMultiplier : 1f);
            float staggerDur = empowered ? ElaraSkillCatalog.Skill1EmpoweredStaggerSeconds : ElaraSkillCatalog.Skill1NormalStaggerSeconds;

            int hits = ApplyAoESkillHits(
                transform.position,
                radius,
                spec.MaxTargets,
                dmgMult,
                isCrit: empowered,
                SkillSlotIndex.Skill1,
                empowered,
                applySunder: false,
                staggerDuration: staggerDur,
                allowBossStagger: empowered,
                excludeSet: null);

            if (hits > 0)
            {
                // แรงกระแทกวงเวทย์ผลักมอนสเตอร์ที่ประชิดตัวถอยหลัง + ดูดพลังฟื้นฟูเลือดเมื่อ Empowered
                if (empowered && Object.HasStateAuthority)
                {
                    int heal = Mathf.Max(5, Mathf.RoundToInt(_combat.MaxHealth * ElaraSkillCatalog.Skill1EmpoweredHealRatio));
                    _combat.HealSelf(heal);
                    PlayerStatusHud.Instance?.ShowToast($"Astral Nova Barrier +{heal} HP", new Color(0.45f, 0.92f, 1f, 1f), 1.4f);
                }

                if (IsLocallyControlled)
                {
                    GameAudioManager.Play(empowered ? GameSfxCue.SkillEmpoweredCast : GameSfxCue.SwordHit);
                    _combat.TriggerLocalDirectionalHitFeedback(Vector3.up, empowered ? 0.045f : 0.025f, empowered ? 0.28f : 0.17f, 0.16f, empowered ? -2.2f : -1.0f);
                }
            }

            float recoverDeadline = castStart + spec.CastLockDuration;
            while (!_evRecover && Time.time < recoverDeadline)
            {
                if (!CanContinueSkillExecution()) yield break;
                yield return null;
            }
        }
        finally
        {
            FinishSkillCast();
        }
    }

    // ------------------------------------------------------------------ Elara Skill 2: Arcane Comet ([X])

    private IEnumerator RunArcaneCometRoutine(bool empowered, EnemyNPC autoTarget, PlayerCombat autoPvpTarget = null)
    {
        try
        {
            var spec = ElaraSkillCatalog.ArcaneComet;
            float castStart = Time.time;

            // เช็กเงื่อนไข Combo Overcharge จากการจบคอมโบ 3 ฮิต (ซ้าย->ขวา->2มือ): ขยายวงระเบิด +30% และเพิ่มดาเมจหมู่ +35%!
            bool comboOvercharged = HasElaraComboOvercharge;
            if (comboOvercharged)
            {
                _elaraComboOverchargeUntil = -100f;
                if (IsLocallyControlled)
                {
                    FloatingDamagePopup.SpawnWarning(
                        transform.position + Vector3.up * 2.35f,
                        GameLocalization.T("COMBO CATACLYSM!", "คอมโบมหาประลัย!"),
                        new Color(1.0f, 0.56f, 0.16f, 1f), isBoss: true);
                }
            }

            bool hasEnemyTarget = autoTarget != null && autoTarget.IsSpawned && autoTarget.IsAlive;
            bool hasPvpTarget = !hasEnemyTarget && autoPvpTarget != null && PlayerCombat.CanPvpDamage(_combat, autoPvpTarget);
            bool hasTarget = hasEnemyTarget || hasPvpTarget;
            Vector3 impactOrigin;
            if (hasEnemyTarget)
            {
                impactOrigin = autoTarget.transform.position;
            }
            else if (hasPvpTarget)
            {
                impactOrigin = autoPvpTarget.transform.position;
            }
            else
            {
                Vector3 fwd = transform.forward; fwd.y = 0f;
                if (fwd.sqrMagnitude < 0.001f) fwd = Vector3.forward;
                fwd.Normalize();
                impactOrigin = transform.position + fwd * ElaraSkillCatalog.Skill2NoTargetDistance;
            }
            impactOrigin.y = SandboxWorldSpawner.SampleGroundY(impactOrigin, impactOrigin.y);
            LastSkill2PlannedDashDistance = Vector3.Distance(transform.position, impactOrigin);

            float baseRadius = empowered ? spec.EmpoweredRadius : spec.BaseRadius;
            float radius = comboOvercharged ? (baseRadius * ElaraSkillCatalog.ComboOverchargeSkill2RadiusBonus) : baseRadius;
            bool superShower = empowered || comboOvercharged;
            int meteorCount = superShower ? ElaraSkillCatalog.Skill2EmpoweredMeteorCount : ElaraSkillCatalog.Skill2NormalMeteorCount; // 4 ก้อนปกติ / 6 ก้อนเมื่อ Empowered หรือ Combo Overcharge!
            float meteorStagger = superShower ? ElaraSkillCatalog.Skill2EmpoweredMeteorStaggerSeconds : ElaraSkillCatalog.Skill2MeteorStaggerSeconds;
            float fallDuration = SuppressBuiltinMageSkillVfx ? 0.92f : ElaraSkillCatalog.Skill2CometFallDuration;
            if (SuppressBuiltinMageSkillVfx) meteorStagger = superShower ? 0.06f : 0.08f;
            float totalRainDuration = (meteorCount - 1) * meteorStagger + fallDuration;
            int showerSeed = UnityEngine.Random.Range(1, 65535);

            if (IsLocallyControlled && _rangeIndicator != null)
            {
                _rangeIndicator.Show(
                    transform.position,
                    impactOrigin,
                    hasTarget,
                    radius,
                    superShower,
                    autoHideSeconds: totalRainDuration + 0.25f,
                    arcaneTheme: true);
            }

            // ส่งสัญญาณเรียกสายฝนอุกกาบาต (4–6 ก้อน) พุ่งลงทั่ววงเป้าหมายบนทุกเครื่องในห้อง Co-op ด้วย RPC เดียว!
            RPC_BroadcastElaraMeteorShowerCast(impactOrigin, radius, meteorCount, showerSeed, superShower);
            if (IsLocallyControlled)
                GameAudioManager.Play(superShower ? GameSfxCue.SkillEmpoweredCast : GameSfxCue.Skill1Swing);

            float mainMult = spec.BaseDamageMultiplier * (empowered ? spec.EmpoweredCritMultiplier : 1f);
            if (comboOvercharged) mainMult *= ElaraSkillCatalog.ComboOverchargeSkill2DamageBonus;

            // ประมวลผลดาเมจทีละก้อนตามเวลาตกกระทบจริงของอุกกาบาตแต่ละลูก (ก้อน 1..N-1 กระจายรอบวง + ก้อนสุดท้ายถล่มกลางวง!)
            int totalHits = 0;
            for (int m = 0; m < meteorCount; m++)
            {
                bool isFinal = (m == meteorCount - 1);
                float dropDelay = m * meteorStagger;
                // Strictly monotonic impact schedule so no meteor overtakes a previous one and gets dropped by 0.06s rate-limit
                float mFallDur = isFinal ? fallDuration * 1.08f : fallDuration;
                float impactAt = castStart + dropDelay + mFallDur;
                while (Time.time < impactAt)
                {
                    if (!CanContinueSkillExecution()) yield break;
                    yield return null;
                }
                if (!CanContinueSkillExecution()) yield break;

                Vector3 dropPos = ArcaneProjectile.ComputeMeteorImpactPoint(impactOrigin, radius, m, meteorCount, showerSeed);
                float blastRadius = isFinal ? radius : Mathf.Max(2.35f, radius * 0.64f);
                // Balanced boss burst (~4.6x-5.2x total instead of 11.2x) while keeping the final Supernova hit punchy
                float meteorDamageMult = isFinal
                    ? (mainMult * (superShower ? 0.44f : 0.48f))
                    : (mainMult * (superShower ? 0.18f : 0.24f));

                RPC_BroadcastElaraCometImpact(dropPos, superShower, isSecondaryWave: !isFinal);

                int hits = ApplyAoESkillHits(
                    dropPos,
                    blastRadius,
                    comboOvercharged ? spec.MaxTargets + 4 : spec.MaxTargets,
                    meteorDamageMult,
                    isCrit: isFinal && superShower,
                    SkillSlotIndex.Skill2,
                    superShower,
                    applySunder: (m == 0 || isFinal),
                    staggerDuration: isFinal ? ElaraSkillCatalog.Skill2MobStaggerSeconds : 0.35f,
                    allowBossStagger: isFinal && superShower,
                    excludeSet: null);
                totalHits += hits;

                if (IsLocallyControlled)
                {
                    if (isFinal)
                    {
                        GameAudioManager.Play(totalHits > 0 ? GameSfxCue.Skill2Slam : GameSfxCue.Skill1Swing);
                        _combat.TriggerLocalDirectionalHitFeedback(
                            Vector3.down,
                            hits > 0 ? (superShower ? 0.065f : 0.035f) : 0f,
                            superShower ? 0.44f : 0.28f,
                            0.22f,
                            superShower ? -3.4f : -2.0f);
                    }
                    else
                    {
                        GameAudioManager.Play(GameSfxCue.Skill1Swing);
                        _combat.TriggerLocalDirectionalHitFeedback(
                            Vector3.down,
                            0f,
                            superShower ? 0.16f : 0.11f,
                            0.11f,
                            -0.75f);
                    }
                }
            }

            // เมื่อ Empowered (100 Astral Resonance) หรือติด Combo Overcharge: ระเบิดคลื่นช็อกเวฟรอบสุดท้ายหลังฝนอุกกาบาต!
            if (superShower)
            {
                yield return new WaitForSeconds(ElaraSkillCatalog.Skill2EmpoweredAftershockDelay);
                if (!CanContinueSkillExecution()) yield break;

                RPC_BroadcastElaraCometImpact(impactOrigin, true, isSecondaryWave: true);
                int waveHits = ApplyAoESkillHits(
                    impactOrigin,
                    radius + 0.85f,
                    spec.MaxTargets + 4,
                    spec.BaseDamageMultiplier * ElaraSkillCatalog.Skill2EmpoweredAftershockMultiplier * (comboOvercharged ? 1.20f : 1f),
                    isCrit: true,
                    SkillSlotIndex.Skill2,
                    empowered: true,
                    applySunder: false,
                    staggerDuration: ElaraSkillCatalog.Skill2EmpoweredBossStaggerSeconds,
                    allowBossStagger: true,
                    excludeSet: null);

                if (waveHits > 0 && IsLocallyControlled)
                    _combat.TriggerLocalDirectionalHitFeedback(Vector3.down, 0.04f, 0.28f, 0.16f, -2.2f);
            }

            float recoverDeadline = Mathf.Max(castStart + spec.CastLockDuration, castStart + totalRainDuration + 0.12f);
            while (!_evRecover && Time.time < recoverDeadline)
            {
                if (!CanContinueSkillExecution()) yield break;
                yield return null;
            }
        }
        finally
        {
            _rangeIndicator?.Hide();
            FinishSkillCast();
        }
    }

    [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
    private void RPC_BroadcastElaraNovaVfx(NetworkBool empowered)
    {
        ElaraSkillVfxTriggered?.Invoke(_combat, this, SkillSlotIndex.Skill1, empowered, transform.position);
        if (SuppressBuiltinMageSkillVfx) return;

        bool lightweightRemote = !IsLocallyControlled;
        float radius = empowered ? ElaraSkillCatalog.AstralNova.EmpoweredRadius : ElaraSkillCatalog.AstralNova.BaseRadius;
        var root = new GameObject("VFX_Elara_AstralNova");
        root.transform.SetParent(transform, false);
        root.transform.localPosition = new Vector3(0f, 0.45f, 0f);

        var outerRing = BuildFlatRingMesh("NovaOuter", radius * 0.72f, radius, lightweightRemote ? 16 : 28,
            GetArcaneVfxMaterial(violetAccent: empowered));
        outerRing.transform.SetParent(root.transform, false);

        if (!lightweightRemote)
        {
            var innerRing = BuildFlatRingMesh("NovaInner", radius * 0.34f, radius * 0.56f, 22,
                GetArcaneVfxMaterial(violetAccent: !empowered));
            innerRing.transform.SetParent(root.transform, false);
            innerRing.transform.localPosition = new Vector3(0f, 0.18f, 0f);
            ArcaneProjectile.SpawnBurstVisual(transform.position + Vector3.up * 0.65f, empowered ? 1.85f : 1.35f, empowered);
        }

        var anim = root.AddComponent<SkillRingVfxRunner>();
        anim.Init(duration: 0.58f, spinDegreesPerSec: -480f, startScale: 0.22f, endScale: 1.08f, riseSpeed: 0.30f);
    }

    [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
    private void RPC_BroadcastElaraCometCast(Vector3 impactOrigin, NetworkBool empowered)
    {
        if (SuppressBuiltinMageSkillVfx) return;
        ArcaneProjectile.SpawnFallingCometVisual(impactOrigin, ElaraSkillCatalog.Skill2CometFallDuration, empowered);
    }

    [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
    private void RPC_BroadcastElaraMeteorShowerCast(Vector3 impactOrigin, float areaRadius, int meteorCount, int seed, NetworkBool empowered)
    {
        ElaraSkillVfxTriggered?.Invoke(_combat, this, SkillSlotIndex.Skill2, empowered, impactOrigin);

        bool lightweightRemote = !IsLocallyControlled;
        float stagger = (bool)empowered
            ? ElaraSkillCatalog.Skill2EmpoweredMeteorStaggerSeconds
            : ElaraSkillCatalog.Skill2MeteorStaggerSeconds;
        float circleDur = Mathf.Max(1.35f, (meteorCount - 1) * stagger + (SuppressBuiltinMageSkillVfx ? 0.95f : ElaraSkillCatalog.Skill2CometFallDuration) + 0.35f);

        // AAA MMO Ultimate Magic Circle + Dimensional Sky-Rift Portal (แสดงเสมอเพื่อให้ท่าอันติ [X] ของ Elara อลังการสมเป็น Ultimate!)
        SpawnElaraUltimateMagicCircleAndRift(impactOrigin, areaRadius, circleDur, empowered, lightweightRemote);

        if (SuppressBuiltinMageSkillVfx) return;

        ArcaneProjectile.SpawnMeteorShowerVisual(
            impactOrigin,
            areaRadius,
            meteorCount,
            ElaraSkillCatalog.Skill2CometFallDuration,
            stagger,
            empowered,
            seed,
            lightweightRemote);
    }

    [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
    private void RPC_BroadcastElaraCometImpact(Vector3 impactOrigin, NetworkBool empowered, NetworkBool isSecondaryWave)
    {
        bool lightweightRemote = !IsLocallyControlled;
        float radius = (bool)isSecondaryWave
            ? (empowered ? 3.15f : 2.45f)
            : (empowered ? ElaraSkillCatalog.ArcaneComet.EmpoweredRadius : ElaraSkillCatalog.ArcaneComet.BaseRadius);

        // จังหวะ Climax ลูกสุดท้ายของอันติ Elara: ปลดปล่อย Astral Supernova Pillar + Singularity Dome + Starburst + Camera Shake เสมอ!
        if (!isSecondaryWave)
        {
            SpawnElaraUltimateSupernovaBurst(impactOrigin, radius, empowered, lightweightRemote);
            if (IsLocallyControlled)
                PlayerFollowCamera.ShakeActiveDirectional(Vector3.down, empowered ? 0.88f : 0.68f, empowered ? 0.44f : 0.32f, empowered ? 6.0f : 4.2f);
        }

        if (SuppressBuiltinMageSkillVfx) return;

        var root = new GameObject(isSecondaryWave ? "VFX_Elara_CometAftershock" : "VFX_Elara_CometImpact");
        root.transform.position = new Vector3(impactOrigin.x, impactOrigin.y + 0.08f, impactOrigin.z);

        var ring = BuildFlatRingMesh("CometShockwave", radius * 0.68f, radius, lightweightRemote ? 16 : 28,
            GetArcaneVfxMaterial(violetAccent: !isSecondaryWave));
        ring.transform.SetParent(root.transform, false);

        if (!lightweightRemote)
        {
            var core = BuildFlatRingMesh("CometCoreRing", radius * 0.22f, radius * 0.48f, 20,
                GetArcaneVfxMaterial(violetAccent: isSecondaryWave));
            core.transform.SetParent(root.transform, false);
            core.transform.localPosition = new Vector3(0f, 0.06f, 0f);
            ArcaneProjectile.SpawnBurstVisual(impactOrigin + Vector3.up * 0.35f, isSecondaryWave ? 1.6f : (empowered ? 2.4f : 1.9f), empowered);
        }

        var anim = root.AddComponent<SkillRingVfxRunner>();
        anim.Init(duration: isSecondaryWave ? 0.50f : 0.68f, spinDegreesPerSec: 260f, startScale: 0.22f, endScale: 1.16f, riseSpeed: 0.08f);
    }

    private static Material GetArcaneVfxMaterial(bool violetAccent)
    {
        if (violetAccent)
        {
            if (_sArcaneVioletMat == null)
                _sArcaneVioletMat = CreateUnlitVfxMat(new Color(0.72f, 0.36f, 1.00f, 0.62f));
            return _sArcaneVioletMat;
        }
        if (_sArcaneCyanMat == null)
            _sArcaneCyanMat = CreateUnlitVfxMat(new Color(0.28f, 0.86f, 1.00f, 0.58f));
        return _sArcaneCyanMat;
    }

    [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
    private void RPC_BroadcastCycloneVfx(NetworkBool empowered)
    {
        bool lightweightRemote = !IsLocallyControlled;
        SpawnCrimsonCycloneVfx(empowered, lightweightRemote);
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
        Shader shader = Shader.Find("Universal Render Pipeline/Unlit")
                        ?? Shader.Find("Sprites/Default");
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
        mat.SetOverrideTag("RenderType", "Transparent");
        mat.renderQueue = 3100;
        return mat;
    }

    private void EnsureOverdriveAura()
    {
        if (_overdriveAuraRoot != null) return;

        _overdriveAuraRoot = new GameObject("Aurelia_ValorOverdriveAura");
        _overdriveAuraRoot.transform.SetParent(transform, false);
        float invScaleY = 1f / Mathf.Max(0.25f, Mathf.Abs(transform.lossyScale.y));
        _overdriveAuraRoot.transform.localPosition = new Vector3(0f, 0.035f * invScaleY, 0f);
        _overdriveAuraRoot.transform.localScale = Vector3.one * invScaleY;

        Material auraMat = characterIdentity == CharacterIdentityId.Elara
            ? GetArcaneVfxMaterial(violetAccent: true)
            : GetVfxMaterial(goldAccent: true, shockwave: false);
        float innerR = characterIdentity == CharacterIdentityId.Elara ? 0.52f : 0.78f;
        float outerR = characterIdentity == CharacterIdentityId.Elara ? 0.68f : 0.96f;
        GameObject ring = BuildFlatRingMesh("OverdriveRing", innerR, outerR, 24, auraMat);
        ring.transform.SetParent(_overdriveAuraRoot.transform, false);
        _overdriveAuraRing = ring.transform;

        _overdriveAuraRoot.SetActive(false);
    }

    private void UpdateOverdriveAuraVisual()
    {
        if (_overdriveAuraRoot == null) return;

        bool readyStance = _combat.IsWeaponDrawn || characterIdentity == CharacterIdentityId.Elara;
        bool show = _isSpawned && _combat != null && !_combat.IsDead && readyStance &&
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

        var aura = BuildFlatRingMesh("LeapRing", 0.55f, 1.45f, lightweightRemote ? 14 : 24,
            GetVfxMaterial(goldAccent: true, shockwave: false));
        aura.transform.SetParent(root.transform, false);

        if (!lightweightRemote)
        {
            var innerFire = BuildFlatRingMesh("LeapInnerFire", 0.25f, 0.92f, 20,
                GetVfxMaterial(goldAccent: false, shockwave: true));
            innerFire.transform.SetParent(root.transform, false);
            innerFire.transform.localPosition = new Vector3(0f, 0.35f, 0f);

            var chargePillar = CreateUltimatePrimitive(root.transform, "LeapSolarBeam", PrimitiveType.Cylinder,
                new Vector3(0f, 2.2f, 0f), new Vector3(empowered ? 0.72f : 0.52f, 2.6f, empowered ? 0.72f : 0.52f),
                empowered ? new Color(1.00f, 0.86f, 0.30f, 0.48f) : new Color(1.00f, 0.52f, 0.16f, 0.42f));
            chargePillar.transform.localRotation = Quaternion.identity;
        }

        var anim = root.AddComponent<UltimateCataclysmVfxRunner>();
        anim.Init(duration: 0.45f, spinDegreesPerSec: 520f, startScale: 0.72f, endScale: 1.42f, riseSpeed: 0.9f, fadePointLight: null);
    }

    private void SpawnSovereignImpactVfx(Vector3 impactOrigin, bool empowered, bool isSecondaryWave, bool lightweightRemote)
    {
        float radius = empowered
            ? (isSecondaryWave ? AureliaSkillCatalog.SovereignBreaker.EmpoweredRadius + 0.95f : AureliaSkillCatalog.SovereignBreaker.EmpoweredRadius + 0.45f)
            : AureliaSkillCatalog.SovereignBreaker.BaseRadius + 0.35f;

        if (IsLocallyControlled)
        {
            PlayerFollowCamera.ShakeActiveDirectional(
                Vector3.down,
                isSecondaryWave ? 0.62f : (empowered ? 0.95f : 0.76f),
                isSecondaryWave ? 0.28f : (empowered ? 0.46f : 0.34f),
                isSecondaryWave ? 3.5f : (empowered ? 6.8f : 4.8f));
        }

        var root = new GameObject(isSecondaryWave ? "VFX_Aurelia_BreakerWave2" : "VFX_Aurelia_BreakerUltimate");
        root.transform.position = new Vector3(impactOrigin.x, impactOrigin.y + 0.08f, impactOrigin.z);

        Color primaryCol = empowered ? new Color(1.00f, 0.84f, 0.24f, 0.85f) : new Color(1.00f, 0.54f, 0.16f, 0.82f);
        Color accentCol = empowered ? new Color(1.00f, 0.96f, 0.72f, 0.92f) : new Color(0.98f, 0.26f, 0.12f, 0.80f);

        // 1) Triple Concentric Ground Crater Rings (วงคลื่นกระแทก 3 ชั้น)
        var ringOuter = BuildFlatRingMesh("GroundShockwaveOuter", radius * 0.76f, radius, lightweightRemote ? 18 : 32,
            GetVfxMaterial(goldAccent: true, shockwave: false));
        ringOuter.transform.SetParent(root.transform, false);

        var ringMid = BuildFlatRingMesh("GroundShockwaveMid", radius * 0.44f, radius * 0.62f, lightweightRemote ? 14 : 24,
            GetVfxMaterial(goldAccent: false, shockwave: true));
        ringMid.transform.SetParent(root.transform, false);
        ringMid.transform.localPosition = new Vector3(0f, 0.05f, 0f);

        Light flashLight = null;
        if (!isSecondaryWave)
        {
            // 2) Colossal Sky-Piercing Golden Execution Pillar (เสาแสงสุริยันยักษ์ผ่าฟ้าลงกลางจุดกระแทก!)
            float pillarH = empowered ? 15.5f : 12.0f;
            float pillarW = empowered ? 2.15f : 1.55f;
            CreateUltimatePrimitive(root.transform, "SolarExecutionPillarOuter", PrimitiveType.Cylinder,
                new Vector3(0f, pillarH * 0.5f, 0f), new Vector3(pillarW, pillarH * 0.5f, pillarW),
                new Color(primaryCol.r, primaryCol.g, primaryCol.b, 0.42f));
            CreateUltimatePrimitive(root.transform, "SolarExecutionPillarCore", PrimitiveType.Cylinder,
                new Vector3(0f, pillarH * 0.5f, 0f), new Vector3(pillarW * 0.44f, pillarH * 0.52f, pillarW * 0.44f),
                new Color(1.00f, 0.98f, 0.86f, 0.82f));

            // 3) Colossal Spectral GreatSword Silhouette (ดาบใหญ่แสงสุริยันยักษ์ปักลงจากฟ้า — แยก Root อิสระ ไม่หมุนเป็นใบพัด!)
            if (!lightweightRemote)
            {
                var swordRoot = new GameObject("VFX_Aurelia_SpectralColossalGreatSword");
                swordRoot.transform.position = new Vector3(impactOrigin.x, impactOrigin.y + 0.2f, impactOrigin.z);
                swordRoot.transform.rotation = Quaternion.Euler(0f, transform.eulerAngles.y, 0f);
                // ใบดาบยักษ์ตั้งตระหง่าน 8.5m + การ์ดดาบขวาง + ด้ามดาบ
                CreateUltimatePrimitive(swordRoot.transform, "SpectralBlade", PrimitiveType.Cube,
                    new Vector3(0f, 4.4f, 0f), new Vector3(0.95f, 8.6f, 0.22f),
                    new Color(1.00f, 0.88f, 0.36f, 0.76f));
                CreateUltimatePrimitive(swordRoot.transform, "SpectralBladeCore", PrimitiveType.Cube,
                    new Vector3(0f, 4.5f, 0f), new Vector3(0.36f, 8.9f, 0.28f),
                    new Color(1.00f, 0.99f, 0.90f, 0.94f));
                CreateUltimatePrimitive(swordRoot.transform, "SpectralCrossguard", PrimitiveType.Cube,
                    new Vector3(0f, 8.6f, 0f), new Vector3(3.4f, 0.42f, 0.42f),
                    new Color(1.00f, 0.74f, 0.20f, 0.88f));
                CreateUltimatePrimitive(swordRoot.transform, "SpectralHilt", PrimitiveType.Cylinder,
                    new Vector3(0f, 9.75f, 0f), new Vector3(0.28f, 1.15f, 0.28f),
                    new Color(0.96f, 0.42f, 0.14f, 0.84f));

                var swordAnim = swordRoot.AddComponent<UltimateStaticPillarVfxRunner>();
                swordAnim.Init(duration: empowered ? 1.18f : 0.94f, dropFromHeight: 4.5f, shrinkXZOnly: true, fadePointLight: null);

                // 4) 8 Radial Molten Ground Fissure Rays (รอยแยกเปลวเพลิง 8 แฉกรอบจุดกระแทก)
                for (int r = 0; r < 8; r++)
                {
                    float ang = r * 45f;
                    var ray = CreateUltimatePrimitive(root.transform, $"MoltenFissure_{r}", PrimitiveType.Cube,
                        Quaternion.Euler(0f, ang, 0f) * new Vector3(0f, 0.08f, radius * 0.56f),
                        new Vector3(0.24f, 0.12f, radius * 0.95f),
                        r % 2 == 0 ? primaryCol : accentCol);
                    ray.transform.localRotation = Quaternion.Euler(0f, ang, 0f);
                }

                // 5) Dynamic Point Light Flash
                var lightGo = new GameObject("SolarUltimateFlashLight");
                lightGo.transform.SetParent(root.transform, false);
                lightGo.transform.localPosition = new Vector3(0f, 2.8f, 0f);
                flashLight = lightGo.AddComponent<Light>();
                flashLight.type = LightType.Point;
                flashLight.color = empowered ? new Color(1.00f, 0.86f, 0.34f) : new Color(1.00f, 0.56f, 0.18f);
                flashLight.intensity = empowered ? 11f : 8f;
                flashLight.range = radius * 3.2f;
            }

            // 6) Expanding Molten Shockwave Dome
            CreateUltimatePrimitive(root.transform, "SolarShockwaveDome", PrimitiveType.Sphere,
                new Vector3(0f, 0.35f, 0f), Vector3.one * (radius * 1.45f),
                new Color(primaryCol.r, primaryCol.g, primaryCol.b, 0.28f));

            // 7) High-Energy Golden-Crimson Particle Detonation (ใช้ Player Burst เฉพาะ ไม่โดน YeenBossLegacyVFXReplacer ดัก!)
            SpawnPlayerSkillSparkBurst(
                impactOrigin + Vector3.up * 0.45f,
                radius * (empowered ? 1.35f : 1.10f),
                empowered ? new Color(1.00f, 0.82f, 0.22f, 1f) : new Color(1.00f, 0.44f, 0.12f, 1f),
                new Color(1.00f, 0.96f, 0.72f, 1f),
                lightweightRemote ? 18 : (empowered ? 52 : 36));
        }
        else
        {
            // Secondary Empowered Cataclysm Shockwave Dome
            CreateUltimatePrimitive(root.transform, "CataclysmDomeWave2", PrimitiveType.Sphere,
                new Vector3(0f, 0.25f, 0f), Vector3.one * (radius * 1.35f),
                new Color(1.00f, 0.68f, 0.18f, 0.24f));
            SpawnPlayerSkillSparkBurst(
                impactOrigin + Vector3.up * 0.35f,
                radius * 1.15f,
                new Color(1.00f, 0.58f, 0.14f, 1f),
                new Color(1.00f, 0.92f, 0.50f, 1f),
                lightweightRemote ? 14 : 30);
        }

        var anim = root.AddComponent<UltimateCataclysmVfxRunner>();
        anim.Init(
            duration: isSecondaryWave ? 0.62f : (empowered ? 1.15f : 0.92f),
            spinDegreesPerSec: empowered ? 180f : 110f,
            startScale: 0.32f,
            endScale: 1.16f,
            riseSpeed: 0.04f,
            fadePointLight: flashLight);
    }

    private void SpawnElaraUltimateMagicCircleAndRift(Vector3 center, float radius, float duration, bool empowered, bool lightweightRemote)
    {
        var root = new GameObject("VFX_Elara_UltimateConstellation");
        root.transform.position = new Vector3(center.x, center.y + 0.09f, center.z);

        Color violetCol = empowered ? new Color(0.76f, 0.34f, 1.00f, 0.82f) : new Color(0.58f, 0.32f, 1.00f, 0.74f);
        Color cyanCol = new Color(0.32f, 0.92f, 1.00f, 0.86f);

        // 1) Giant Ground Constellation Circle (วงเวทจักรราศี 2 ชั้น + ดาวหกแฉก Hexagram!)
        var outerRing = BuildFlatRingMesh("AstralOuterCircle", radius * 0.88f, radius, lightweightRemote ? 24 : 40,
            GetArcaneVfxMaterial(violetAccent: true));
        outerRing.transform.SetParent(root.transform, false);

        var innerRing = BuildFlatRingMesh("AstralInnerCircle", radius * 0.52f, radius * 0.62f, lightweightRemote ? 18 : 30,
            GetArcaneVfxMaterial(violetAccent: false));
        innerRing.transform.SetParent(root.transform, false);
        innerRing.transform.localPosition = new Vector3(0f, 0.04f, 0f);

        if (!lightweightRemote)
        {
            // 6-Pointed Astral Hexagram Star Beams (2 overlapping equilateral triangles)
            for (int t = 0; t < 2; t++)
            {
                float baseRot = t * 60f;
                for (int edge = 0; edge < 3; edge++)
                {
                    float a0 = (baseRot + edge * 120f) * Mathf.Deg2Rad;
                    float a1 = (baseRot + (edge + 1) * 120f) * Mathf.Deg2Rad;
                    Vector3 p0 = new Vector3(Mathf.Cos(a0), 0f, Mathf.Sin(a0)) * (radius * 0.88f);
                    Vector3 p1 = new Vector3(Mathf.Cos(a1), 0f, Mathf.Sin(a1)) * (radius * 0.88f);
                    Vector3 mid = (p0 + p1) * 0.5f + Vector3.up * 0.06f;
                    float edgeLen = Vector3.Distance(p0, p1);
                    var beam = CreateUltimatePrimitive(root.transform, $"HexagramBeam_{t}_{edge}", PrimitiveType.Cube,
                        mid, new Vector3(0.14f, 0.06f, edgeLen), t == 0 ? cyanCol : violetCol);
                    beam.transform.localRotation = Quaternion.LookRotation((p1 - p0).normalized, Vector3.up);
                }
            }

            // 2) Dimensional Sky-Rift Portal 13m overhead (แยก Root อิสระบนฟ้า ไม่ให้โดน yScale ยุบร่วงลงมาทับหัวผู้เล่น!)
            var riftRoot = new GameObject("VFX_Elara_DimensionalSkyRift");
            riftRoot.transform.position = new Vector3(center.x, center.y + 13.0f, center.z);

            var riftOuter = BuildFlatRingMesh("SkyRiftOuter", radius * 0.65f, radius * 1.05f, 32,
                GetArcaneVfxMaterial(violetAccent: true));
            riftOuter.transform.SetParent(riftRoot.transform, false);

            var riftCore = CreateUltimatePrimitive(riftRoot.transform, "SkyRiftCore", PrimitiveType.Sphere,
                Vector3.zero, new Vector3(radius * 1.1f, 0.35f, radius * 1.1f),
                new Color(0.18f, 0.05f, 0.38f, 0.82f));
            riftCore.transform.localRotation = Quaternion.identity;

            var riftAnim = riftRoot.AddComponent<UltimateCataclysmVfxRunner>();
            riftAnim.Init(duration: duration, spinDegreesPerSec: empowered ? -95f : -68f, startScale: 0.25f, endScale: 1.08f, riseSpeed: 0f, fadePointLight: null);

            // 6 Perimeter Rising Arcane Pillars
            for (int p = 0; p < 6; p++)
            {
                float ang = p * 60f * Mathf.Deg2Rad;
                Vector3 pos = new Vector3(Mathf.Cos(ang) * radius * 0.88f, 2.4f, Mathf.Sin(ang) * radius * 0.88f);
                CreateUltimatePrimitive(root.transform, $"RunePillar_{p}", PrimitiveType.Cylinder,
                    pos, new Vector3(0.18f, 2.4f, 0.18f), p % 2 == 0 ? cyanCol : violetCol);
            }
        }

        var anim = root.AddComponent<UltimateCataclysmVfxRunner>();
        anim.Init(duration: duration, spinDegreesPerSec: empowered ? 58f : 38f, startScale: 0.78f, endScale: 1.04f, riseSpeed: 0f, fadePointLight: null);
    }

    private void SpawnElaraUltimateSupernovaBurst(Vector3 impactOrigin, float radius, bool empowered, bool lightweightRemote)
    {
        var root = new GameObject("VFX_Elara_AstralSupernova");
        root.transform.position = new Vector3(impactOrigin.x, impactOrigin.y + 0.08f, impactOrigin.z);

        Color violetGlow = new Color(0.72f, 0.32f, 1.00f, 0.52f);
        Color cyanCore = new Color(0.42f, 0.96f, 1.00f, 0.86f);
        Color starWhite = new Color(0.94f, 0.96f, 1.00f, 0.94f);

        // 1) Towering 16m Astral Supernova Pillar (ลำแสงซูเปอร์โนวาสูงเสียดฟ้า!)
        float pillarH = empowered ? 17.0f : 13.5f;
        float pillarW = empowered ? 2.4f : 1.75f;
        CreateUltimatePrimitive(root.transform, "SupernovaPillarOuter", PrimitiveType.Cylinder,
            new Vector3(0f, pillarH * 0.5f, 0f), new Vector3(pillarW, pillarH * 0.5f, pillarW), violetGlow);
        CreateUltimatePrimitive(root.transform, "SupernovaPillarMid", PrimitiveType.Cylinder,
            new Vector3(0f, pillarH * 0.5f, 0f), new Vector3(pillarW * 0.55f, pillarH * 0.52f, pillarW * 0.55f), cyanCore);
        CreateUltimatePrimitive(root.transform, "SupernovaPillarCore", PrimitiveType.Cylinder,
            new Vector3(0f, pillarH * 0.5f, 0f), new Vector3(pillarW * 0.24f, pillarH * 0.54f, pillarW * 0.24f), starWhite);

        // 2) Expanding Starlight Singularity Dome
        CreateUltimatePrimitive(root.transform, "SupernovaDome", PrimitiveType.Sphere,
            new Vector3(0f, 0.45f, 0f), Vector3.one * (radius * 1.55f),
            new Color(0.56f, 0.38f, 1.00f, 0.30f));

        // 3) Shockwave Rings + 6-Ray Celestial Starburst
        var ring1 = BuildFlatRingMesh("SupernovaRingOuter", radius * 0.72f, radius * 1.12f, lightweightRemote ? 18 : 32,
            GetArcaneVfxMaterial(violetAccent: true));
        ring1.transform.SetParent(root.transform, false);

        Light flashLight = null;
        if (!lightweightRemote)
        {
            var ring2 = BuildFlatRingMesh("SupernovaRingInner", radius * 0.34f, radius * 0.56f, 24,
                GetArcaneVfxMaterial(violetAccent: false));
            ring2.transform.SetParent(root.transform, false);
            ring2.transform.localPosition = new Vector3(0f, 0.08f, 0f);

            for (int r = 0; r < 6; r++)
            {
                float ang = r * 60f;
                var ray = CreateUltimatePrimitive(root.transform, $"StarburstRay_{r}", PrimitiveType.Cube,
                    Quaternion.Euler(0f, ang, 0f) * new Vector3(0f, 0.14f, radius * 0.58f),
                    new Vector3(0.22f, 0.14f, radius * 1.05f), r % 2 == 0 ? cyanCore : violetGlow);
                ray.transform.localRotation = Quaternion.Euler(0f, ang, 0f);
            }

            var lightGo = new GameObject("SupernovaFlashLight");
            lightGo.transform.SetParent(root.transform, false);
            lightGo.transform.localPosition = new Vector3(0f, 3.2f, 0f);
            flashLight = lightGo.AddComponent<Light>();
            flashLight.type = LightType.Point;
            flashLight.color = empowered ? new Color(0.74f, 0.48f, 1.00f) : new Color(0.36f, 0.88f, 1.00f);
            flashLight.intensity = empowered ? 12f : 9f;
            flashLight.range = radius * 3.5f;
        }

        // 4) Explosive Starlight Particle Burst (ใช้ Player Burst เฉพาะ ไม่โดน YeenBossLegacyVFXReplacer ดักเปลี่ยนเป็นหินน้ำตาล!)
        SpawnPlayerSkillSparkBurst(
            impactOrigin + Vector3.up * 0.45f,
            radius * (empowered ? 1.45f : 1.18f),
            new Color(0.68f, 0.30f, 1.00f, 1f),
            new Color(0.45f, 0.96f, 1.00f, 1f),
            lightweightRemote ? 20 : (empowered ? 56 : 40));

        var anim = root.AddComponent<UltimateCataclysmVfxRunner>();
        anim.Init(
            duration: empowered ? 1.25f : 0.98f,
            spinDegreesPerSec: empowered ? 220f : 150f,
            startScale: 0.30f,
            endScale: 1.22f,
            riseSpeed: 0.06f,
            fadePointLight: flashLight);
    }

    private static GameObject CreateUltimatePrimitive(Transform parent, string name, PrimitiveType type, Vector3 localPos, Vector3 localScale, Color color)
    {
        var go = GameObject.CreatePrimitive(type);
        go.name = name;
        go.transform.SetParent(parent, false);
        go.transform.localPosition = localPos;
        go.transform.localScale = localScale;
        var col = go.GetComponent<Collider>();
        if (col != null) Destroy(col);
        var rend = go.GetComponent<Renderer>();
        if (rend != null) UrpMaterialHelper.ApplyTransparentColor(rend, color, disableShadows: true);
        return go;
    }

    private static Material _sPlayerSparkParticleMat;
    private static Texture2D _sPlayerSparkSoftCircleTex;

    private static Material GetPlayerSparkParticleMaterial()
    {
        if (_sPlayerSparkParticleMat != null) return _sPlayerSparkParticleMat;

        if (_sPlayerSparkSoftCircleTex == null)
        {
            const int sz = 32;
            var tex = new Texture2D(sz, sz, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp
            };
            var px = new Color[sz * sz];
            float half = (sz - 1) * 0.5f;
            for (int y = 0; y < sz; y++)
            {
                float ny = (y - half) / half;
                for (int x = 0; x < sz; x++)
                {
                    float nx = (x - half) / half;
                    float d = Mathf.Sqrt(nx * nx + ny * ny);
                    float a = Mathf.Pow(Mathf.Clamp01(1f - d), 1.85f);
                    px[y * sz + x] = new Color(1f, 1f, 1f, a);
                }
            }
            tex.SetPixels(px);
            tex.Apply();
            _sPlayerSparkSoftCircleTex = tex;
        }

        // Sprites/Default รองรับ Vertex Color (ParticleSystem.main.startColor) ใน URP 100% โดยไม่เกิด Keyword mismatch!
        Shader sh = Shader.Find("Sprites/Default");
        if (sh == null) sh = Shader.Find("Universal Render Pipeline/Particles/Unlit");
        var mat = new Material(sh);
        mat.mainTexture = _sPlayerSparkSoftCircleTex;
        if (mat.HasProperty("_BaseMap")) mat.SetTexture("_BaseMap", _sPlayerSparkSoftCircleTex);
        mat.color = Color.white;
        _sPlayerSparkParticleMat = mat;
        return _sPlayerSparkParticleMat;
    }

    /// <summary>
    /// ระเบิดพาร์ติเคิลเฉพาะสกิลผู้เล่น (ชื่อ VFX_PlayerSkillBurst และใช้ Soft Circle Sprite Material ที่รับสี startColor จริง ไม่ใช่สี่เหลี่ยมขาว!)
    /// </summary>
    private static void SpawnPlayerSkillSparkBurst(Vector3 pos, float radius, Color primaryColor, Color coreColor, int count)
    {
        var go = new GameObject("VFX_PlayerSkillBurst");
        go.transform.position = pos;
        var ps = go.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

        var main = ps.main;
        main.duration = 0.25f;
        main.loop = false;
        main.startLifetime = new ParticleSystem.MinMaxCurve(0.42f, 0.82f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(radius * 1.15f, radius * 2.55f);
        main.startSize = new ParticleSystem.MinMaxCurve(0.24f, 0.56f);
        main.startColor = new ParticleSystem.MinMaxGradient(primaryColor, coreColor);
        main.gravityModifier = 0.55f;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.stopAction = ParticleSystemStopAction.Destroy;

        var em = ps.emission;
        em.rateOverTime = 0f;
        em.SetBursts(new[] { new ParticleSystem.Burst(0f, (short)Mathf.Clamp(count, 8, 80)) });

        var shape = ps.shape;
        shape.shapeType = ParticleSystemShapeType.Hemisphere;
        shape.radius = Mathf.Max(0.35f, radius * 0.28f);

        var sizeOverLife = ps.sizeOverLifetime;
        sizeOverLife.enabled = true;
        sizeOverLife.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(
            new Keyframe(0f, 1.0f), new Keyframe(0.7f, 0.55f), new Keyframe(1f, 0f)));

        var rend = go.GetComponent<ParticleSystemRenderer>();
        if (rend != null)
        {
            rend.renderMode = ParticleSystemRenderMode.Billboard;
            rend.sharedMaterial = GetPlayerSparkParticleMaterial();
            rend.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            rend.receiveShadows = false;
        }

        ps.Play();
        Destroy(go, 1.5f);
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

/// <summary>
/// ตัวขับแอนิเมชัน Ultimate VFX ระดับ AAA (ขยายตัว + หมุน + หรี่ไฟ PointLight + ทำลายเฉพาะ procedural RingMesh ไม่ทำลาย Unity primitive sharedMesh!)
/// </summary>
public sealed class UltimateCataclysmVfxRunner : MonoBehaviour
{
    private float _duration;
    private float _elapsed;
    private float _spinSpeed;
    private float _startScale;
    private float _endScale;
    private float _riseSpeed;
    private Light _flashLight;
    private float _initialLightIntensity;

    public void Init(float duration, float spinDegreesPerSec, float startScale, float endScale, float riseSpeed, Light fadePointLight)
    {
        _duration = Mathf.Max(0.15f, duration);
        _spinSpeed = spinDegreesPerSec;
        _startScale = startScale;
        _endScale = endScale;
        _riseSpeed = riseSpeed;
        _flashLight = fadePointLight;
        _initialLightIntensity = fadePointLight != null ? fadePointLight.intensity : 0f;
        transform.localScale = new Vector3(_startScale, 1f, _startScale);
    }

    private void Update()
    {
        _elapsed += Time.deltaTime;
        float t = Mathf.Clamp01(_elapsed / _duration);
        float easeOut = 1f - (1f - t) * (1f - t);

        float xzScale = Mathf.Lerp(_startScale, _endScale, easeOut);
        // คงความสูงแกน Y ไว้ช่วง Climax แล้วค่อยๆ ยุบ/จางลงอย่างสวยงามช่วง 30% สุดท้าย
        float yScale = t > 0.70f ? Mathf.Lerp(1f, 0.05f, (t - 0.70f) / 0.30f) : Mathf.Lerp(0.85f, 1.08f, Mathf.Clamp01(t / 0.22f));
        transform.localScale = new Vector3(xzScale, yScale, xzScale);
        transform.Rotate(0f, _spinSpeed * Time.deltaTime, 0f, Space.Self);
        if (_riseSpeed > 0.001f)
            transform.localPosition += Vector3.up * (_riseSpeed * Time.deltaTime);

        if (_flashLight != null)
            _flashLight.intensity = _initialLightIntensity * (1f - t) * (1f - t);

        if (_elapsed >= _duration)
        {
            var filters = GetComponentsInChildren<MeshFilter>(true);
            for (int i = 0; i < filters.Length; i++)
            {
                if (filters[i] != null && filters[i].sharedMesh != null &&
                    filters[i].sharedMesh.name.EndsWith("_Mesh", System.StringComparison.Ordinal))
                {
                    Destroy(filters[i].sharedMesh);
                }
            }
            Destroy(gameObject);
        }
    }
}

/// <summary>
/// ตัวขับดาบยักษ์แสงสุริยัน / ลำแสงวาร์ปที่ไม่หมุนเป็นใบพัด (พุ่งปักลงพื้นแล้วค่อยๆ สลายอย่างสง่างาม!)
/// </summary>
public sealed class UltimateStaticPillarVfxRunner : MonoBehaviour
{
    private float _duration;
    private float _elapsed;
    private float _dropHeight;
    private bool _shrinkXZOnly;
    private Vector3 _targetPos;
    private Light _flashLight;
    private float _initialIntensity;

    public void Init(float duration, float dropFromHeight, bool shrinkXZOnly, Light fadePointLight)
    {
        _duration = Mathf.Max(0.15f, duration);
        _dropHeight = dropFromHeight;
        _shrinkXZOnly = shrinkXZOnly;
        _targetPos = transform.position;
        _flashLight = fadePointLight;
        _initialIntensity = fadePointLight != null ? fadePointLight.intensity : 0f;
        if (_dropHeight > 0.01f)
            transform.position = _targetPos + Vector3.up * _dropHeight;
    }

    private void Update()
    {
        _elapsed += Time.deltaTime;
        float t = Mathf.Clamp01(_elapsed / _duration);

        if (_dropHeight > 0.01f)
        {
            float slamT = Mathf.Clamp01(t / 0.12f);
            float slamEase = 1f - (1f - slamT) * (1f - slamT);
            transform.position = Vector3.Lerp(_targetPos + Vector3.up * _dropHeight, _targetPos, slamEase);
        }

        if (t > 0.68f)
        {
            float fadeU = (t - 0.68f) / 0.32f;
            float s = Mathf.Lerp(1f, 0.04f, fadeU * fadeU);
            transform.localScale = _shrinkXZOnly ? new Vector3(s, 1f + fadeU * 0.15f, s) : new Vector3(s, s, 1f);
        }

        if (_flashLight != null)
            _flashLight.intensity = _initialIntensity * (1f - t) * (1f - t);

        if (_elapsed >= _duration)
            Destroy(gameObject);
    }
}

/// <summary>
/// ตัวขับโดมโล่สุริยันติดตัวผู้เล่นตลอดระยะเวลาบัฟ (หมุนนุ่มนวล + ยุบตัวหายอย่างสวยงามเมื่อหมดเวลา + ล้าง Procedural _Mesh)
/// </summary>
public sealed class UltimateAnchoredAuraRunner : MonoBehaviour
{
    private float _duration;
    private float _elapsed;
    private float _spinSpeed;
    private float _baseScale;
    private PlayerCombat _ownerCombat;

    public void Init(float duration, float spinDegreesPerSec, float baseScale, PlayerCombat ownerCombat = null)
    {
        _duration = Mathf.Max(0.25f, duration);
        _spinSpeed = spinDegreesPerSec;
        _baseScale = baseScale;
        _ownerCombat = ownerCombat;
        transform.localScale = Vector3.one * (_baseScale * 0.25f);
    }

    private void Update()
    {
        if (_ownerCombat != null && (!_ownerCombat.IsSpawned || _ownerCombat.IsDead || _ownerCombat.IsInSafeZone))
        {
            CleanupAndDestroy();
            return;
        }

        _elapsed += Time.deltaTime;
        float t = Mathf.Clamp01(_elapsed / _duration);
        float mult = t < 0.08f
            ? Mathf.Lerp(0.25f, 1.0f, t / 0.08f)
            : (t > 0.88f ? Mathf.Lerp(1.0f, 0.05f, (t - 0.88f) / 0.12f) : (1.0f + Mathf.Sin(_elapsed * 5.0f) * 0.03f));
        transform.localScale = Vector3.one * (_baseScale * mult);
        transform.Rotate(0f, _spinSpeed * Time.deltaTime, 0f, Space.Self);

        if (_elapsed >= _duration)
            CleanupAndDestroy();
    }

    private void CleanupAndDestroy()
    {
        var filters = GetComponentsInChildren<MeshFilter>(true);
        for (int i = 0; i < filters.Length; i++)
        {
            if (filters[i] != null && filters[i].sharedMesh != null &&
                filters[i].sharedMesh.name.EndsWith("_Mesh", System.StringComparison.Ordinal))
            {
                Destroy(filters[i].sharedMesh);
            }
        }
        Destroy(gameObject);
    }
}
