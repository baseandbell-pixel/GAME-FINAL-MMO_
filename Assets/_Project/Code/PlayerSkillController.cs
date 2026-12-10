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
public sealed partial class PlayerSkillController : NetworkBehaviour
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
        _sCrimsonMat = null;
        _sGoldMat = null;
        _sShockwaveMat = null;
        _sMysticLightMat = null;
        _sMysticLightCoreMat = null;
        _sMysticDarkMat = null;
        _sMysticDarkCoreMat = null;
        _sArcaneCyanMat = null;
        _sArcaneVioletMat = null;
        _sPlayerSparkParticleMat = null;
        _sPlayerSparkSoftCircleTex = null;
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
    private static Material _sMysticLightMat;
    private static Material _sMysticLightCoreMat;
    private static Material _sMysticDarkMat;
    private static Material _sMysticDarkCoreMat;
    private static Material _sArcaneCyanMat;
    private static Material _sArcaneVioletMat;
    private Renderer _overdriveAuraRenderer;
    private MysticVisualTheme _appliedOverdriveTheme = (MysticVisualTheme)(-1);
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
            else if (PlayerFollowCamera.IsUltimateCutsceneActive)
            {
                PlayerFollowCamera.CancelUltimateCutscene();
                UltimateCutsceneOverlayUI.Cancel();
                _animDriver?.CancelUltimateDramaticSlowMo();
            }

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
        if (IsLocallyControlled || Local == this)
        {
            PlayerFollowCamera.CancelUltimateCutscene();
            UltimateCutsceneOverlayUI.Cancel();
            _animDriver?.CancelUltimateDramaticSlowMo();
        }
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
