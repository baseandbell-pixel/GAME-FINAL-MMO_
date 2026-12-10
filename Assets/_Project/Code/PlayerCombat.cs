using System;
using System.Collections;
using System.Collections.Generic;
using Fusion;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;

public enum PlayerStatType
{
    STR = 0, // +1 Attack Damage ต่อแต้ม (Flat Integer)
    VIT = 1, // +6 Max HP ต่อแต้ม (Flat Integer)
    END = 2, // +2 Max Stamina ต่อแต้ม (จำกัดเพดานรวมไม่เกิน 150 STA)
    AGI = 3  // +0.08 Move Speed ต่อแต้ม (ยกเลิก % CRIT สุ่ม — ใช้ Skill-Based Crit แทน)
}

/// <summary>
/// ระบบต่อสู้ระยะประชิดและจัดการค่าพลังผู้เล่นผ่าน Photon Fusion Shared Mode (MMORPG Combat Core - Lv.1–30 Rebalance):
///   - เพดานเลเวลสูงสุด MaxLevel = 30 พร้อมการเติบโตแบบ Flat Integer คงที่และเพดาน MaxStamina = 150
///   - ระบบ Critical Hit แบบเน้นฝีมือ (Skill-Based): ไม่สุ่ม % และไม่คริอัตโนมัติในฮิต 1–2
///     ติดคริติคอล (1.55x–1.75x) เฉพาะ Combo Finisher (ฮิตสุดท้าย), Parry Counter-Slash และ Stealth Backstab (2.5x)
///   - รองรับ IClassCombatHandler เพื่อขยายคลาส Magic ในอนาคตโดยไม่ต้องรื้อโค้ดหลัก
///   - ขับเคลื่อนท่าโจมตีครบทุกชุดของ GreatSword (Light Combo 1..3, Heavy Slash 1..3, Run Attack, Jump Attack, Stealth Assassination)
/// </summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(Rigidbody))]
public partial class PlayerCombat : NetworkBehaviour, IClassCombatHandler, IWorldInteractable, ILockTarget
{
    // ---- ILockTarget (รองรับการล็อกเป้าผู้เล่นฝั่งตรงข้ามในโหมด PvP ด้วยคลิกเมาส์กลางเหมือนมอนสเตอร์!) ----
    private Transform _pvpLockPoint;
    public Transform LockPoint
    {
        get
        {
            if (_pvpLockPoint == null)
            {
                Transform existing = transform.Find("PvpLockPoint");
                if (existing != null) _pvpLockPoint = existing;
                else
                {
                    var go = new GameObject("PvpLockPoint");
                    go.transform.SetParent(transform, false);
                    go.transform.localPosition = new Vector3(0f, 1.25f, 0f);
                    _pvpLockPoint = go.transform;
                }
            }
            return _pvpLockPoint;
        }
    }
    public bool IsLockable => _isSpawned && !IsDead && Local != null && Local != this && CanPvpDamage(Local, this);
    public string LockName => PartyManager.GetDisplayName(this);

    /// <summary>
    /// ตรวจสิทธิ์ชุบชีวิต [G]: ชุบเพื่อนร่วมทีม/เพื่อนร่วมห้อง Co-op ที่ไม่ใช่ศัตรู PvP ได้ทันที (ไม่บังคับต้องเข้าปาร์ตี้ก่อน)
    /// แต่ห้ามชุบคู่ต่อสู้ที่กำลังเปิด PvP สู้กันอยู่!
    /// </summary>
    public static bool CanAllyRevive(PlayerCombat rescuer, PlayerCombat downed)
    {
        if (rescuer == null || downed == null || rescuer == downed) return false;
        if (!rescuer.IsSpawned || !downed.IsSpawned || rescuer.IsDead || !downed.IsDead) return false;
        if (PartyManager.AreSamePartyAllies(rescuer, downed)) return true;
        // หากไม่ได้อยู่ปาร์ตี้เดียวกันแต่ทั้งคู่เปิด PvP อยู่ (กำลังสู้ PvP กัน) ห้ามชุบ
        if (rescuer.IsPvpFlagged && downed.IsPvpFlagged) return false;
        return true;
    }

    // ---- IWorldInteractable (รองรับการกด [G] ค้าง 2.5 วินาทีเพื่อชุบชีวิตเพื่อนที่ล้มกลางไฟต์ในโหมด Co-op) ----
    public InteractionChannel Channel => InteractionChannel.NpcTalk;
    public int PriorityBias => -1; // สำคัญกว่าคุย NPC เพื่อไม่ให้หน้าต่างเควสต์มาแย่งจังหวะชุบเพื่อน
    public float InteractionRange => 4.2f;
    public Vector3 InteractionWorldPosition => transform.position;
    public bool RequiresHold => true;
    public float HoldDurationSeconds => 2.5f;

    public bool CanInteractNow(PlayerCombat rescuer)
    {
        return CanAllyRevive(rescuer, this);
    }

    public string GetPromptLabel(PlayerCombat rescuer)
    {
        return GameLocalization.Tf(
            "Hold [G] Revive {0} (2.5s)",
            "กด [G] ค้าง ชุบชีวิต {0} (2.5 วิ)",
            PartyManager.GetDisplayName(this));
    }

    public Color GetPromptAccentColor(PlayerCombat rescuer)
    {
        return new Color(0.32f, 0.98f, 0.72f, 1f);
    }

    public string ActiveReviverName { get; private set; }
    public float ActiveReviveProgress01 { get; private set; }
    private float _activeReviveProgressExpiresAt;

    public bool IsBeingRevivedNow => IsDead && !string.IsNullOrEmpty(ActiveReviverName) && Time.unscaledTime < _activeReviveProgressExpiresAt;

    [Rpc(RpcSources.All, RpcTargets.StateAuthority)]
    public void RPC_NotifyReviveProgress(NetworkString<_32> rescuerName, float progress01, RpcInfo info = default)
    {
        if (!_isSpawned || !Object.HasStateAuthority || !IsDead) return;
        if (info.Source != PlayerRef.None)
        {
            PlayerCombat rescuer = PartyManager.FindCombatByRef(info.Source);
            if (!CanAllyRevive(rescuer, this)) return;
        }
        float clamped = Mathf.Clamp01(progress01);
        if (clamped <= 0.001f)
        {
            ActiveReviverName = null;
            ActiveReviveProgress01 = 0f;
            _activeReviveProgressExpiresAt = 0f;
            return;
        }
        string n = rescuerName.ToString();
        ActiveReviverName = string.IsNullOrWhiteSpace(n) ? "Ally" : n;
        ActiveReviveProgress01 = clamped;
        _activeReviveProgressExpiresAt = Time.unscaledTime + 0.65f;
    }

    [Networked]
    public ushort NetworkSupportActions { get; set; }

    public void RecordLocalSupportAction(int delta)
    {
        if (!_isSpawned || Object == null || !Object.HasStateAuthority || delta == 0) return;
        NetworkSupportActions = (ushort)Mathf.Clamp(NetworkSupportActions + delta, 0, 65000);
    }

    public void ExecuteInteraction(PlayerCombat rescuer)
    {
        if (!CanInteractNow(rescuer)) return;
        string rescuerName = PartyManager.GetDisplayName(rescuer);
        RPC_ReviveByAlly(rescuerName);
        rescuer.RecordLocalSupportAction(1);
        PlayerStatusHud.Instance?.ShowToast($"Revived {PartyManager.GetDisplayName(this)}!", new Color(0.32f, 0.98f, 0.72f), 2.5f);
    }
    private const int DefaultMaxHealth = 100;
    private const float DefaultMaxStamina = 100f;
    // เพดานเลเวลสูงสุดของแพตช์ Endgame (Lv.99 Cap — Lv.1–30 คงเส้นเดิม + Lv.31–99 Soft-Cap ไม่ทำลายสมดุลผู้เล่นใหม่)
    public const int MaxLevel = 99;
    // เพดานค่า Stamina สูงสุด (ตันที่ 400 STA — หากเต็มแล้วจะบล็อกไม่ให้อัป END ต่อ)
    public const float HardMaxStaminaCap = 400f;
    // เพดานโบนัสความเร็วเคลื่อนที่และโจมตีจากค่า AGI (ตันที่ 20 แต้ม: +1.60 m/s และ +30% ASPD อัพเกินไม่ได้!)
    private const float MaxAgiMoveSpeedBonus = 1.60f;
    private const float MaxAgiAttackSpeedBonus = 0.30f;
    public const int StatPointsPerLevel = 3;
    // เพดานค่าเงินและค่าสเตตัสต่อช่องสูงสุด (AGI ตันที่ 20 เพื่อไม่ให้เร็วเกินไป, STR/VIT ตันที่ 65 รองรับ Lv.99, END ตันที่ 75/400 STA)
    public const int MaxSafeGold = 200000000;
    public const int MaxSingleStatValue = 65;
    public const int MaxEndStatValue = 75;
    public const int MaxAgiStatValue = 20;

    public static int GetStatPointCap(PlayerStatType statType)
    {
        if (statType == PlayerStatType.END) return MaxEndStatValue;
        if (statType == PlayerStatType.AGI) return MaxAgiStatValue;
        return MaxSingleStatValue;
    }

    public static bool CanAllocateStat(PlayerStatType statType, int currentStatValue, float currentMaxStamina, float hardStaminaCap = HardMaxStaminaCap)
    {
        if (statType == PlayerStatType.END)
        {
            if (currentMaxStamina >= hardStaminaCap - 0.01f) return false;
            return currentStatValue < MaxEndStatValue;
        }
        if (statType == PlayerStatType.AGI)
        {
            return currentStatValue < MaxAgiStatValue;
        }
        return currentStatValue < MaxSingleStatValue;
    }

    public bool IsStatCapped(PlayerStatType statType)
    {
        return !CanAllocateStat(statType, GetStatPointValue(statType), MaxStamina, HardMaxStaminaCap);
    }

    // ------------------------------------------------------------------ inspector

    [Header("References")]
    [Tooltip("Trigger collider on the weapon blade (Sword_Hand/WeaponHitbox), enabled only during the active attack window.")]
    [SerializeField] private Collider weaponHitbox;
    [Tooltip("Optional. Receives the attack trigger on every peer.")]
    [SerializeField] private Animator animator;
    [SerializeField] private string attackTriggerName = "Attack";
    [Tooltip("Optional. Played on every peer when an attack starts.")]
    [SerializeField] private ParticleSystem attackVfx;
    [Tooltip("Deprecated debug renderer. Always kept hidden during Play Mode so the swing hitbox is invisible.")]
    [SerializeField] private Renderer hitboxDebugVisual;

    [Header("Attack & Skill-Based Criticals (ระบบคริติคอลเน้นฝีมือ)")]
    [Min(0.05f)] [SerializeField] private float attackCooldown = 0.6f;
    [Tooltip("A click made this early during the cooldown is remembered and fired when it ends.")]
    [Min(0f)] [SerializeField] private float inputBufferSeconds = 0.2f;
    [Tooltip("The authority accepts requests this much earlier than the cooldown (jitter tolerance).")]
    [Min(0f)] [SerializeField] private float cooldownTolerance = 0.1f;
    // ค่าพลังโจมตีพื้นฐานที่ Lv.1 (ปรับเป็น 14 เพื่อรวมกับ Iron GreatSword +5 = 19 ATK โจมตีมอนโซนเริ่มต้นตายใน 4–5 ฮิต)
    [Min(1)] [SerializeField] private int attackDamage = 14;
    [Tooltip("Time window after a swing to chain into the next combo step (1 -> 2 -> 3).")]
    [Min(0.2f)] [SerializeField] private float comboResetSeconds = 1.45f;
    // ตัวคูณดาเมจปกติสำหรับ Combo ฮิต 2 (ไม่ติด Critical Hit เพื่อตัดอาการสแปมคริ)
    [Min(1f)] [SerializeField] private float comboStep2NormalMultiplier = 1.05f;
    // ตัวคูณ Critical Hit สำหรับ Combo Finisher ฮิตสุดท้าย (Light Combo ฮิต 3 = 1.55x)
    [Range(1.50f, 1.75f)] [SerializeField] private float lightFinisherCritMultiplier = 1.55f;
    // ตัวคูณ Critical Hit สำหรับ Heavy Slash Combo Finisher ฮิตสุดท้าย (1.75x)
    [Range(1.50f, 1.75f)] [SerializeField] private float heavyFinisherCritMultiplier = 1.75f;
    // ตัวคูณ Critical Hit สำหรับการฟันสวนกลับทันทีหลัง Perfect Parry (1.75x)
    [Range(1.50f, 1.75f)] [SerializeField] private float parryCounterCritMultiplier = 1.75f;
    // ระยะเวลาที่บัฟ Parry Counter-Slash CRIT พร้อมใช้งานหลังจากทำ Perfect Parry สำเร็จ (วินาที)
    [Min(0.5f)] [SerializeField] private float parryCounterWindowSeconds = 3.5f;
    // ตัวคูณ Critical Hit สำหรับท่าลอบสังหารจากด้านหลัง (Stealth Assassination Backstab)
    [Min(1.5f)] [SerializeField] private float stealthBackstabCritMultiplier = 2.50f;

    [Header("Block & Dodge (ตั้งการ์ดป้องกันและกลิ้งหลบ)")]
    [Range(0.1f, 1f)] [SerializeField] private float blockMoveSpeedMultiplier = 0.45f;
    // ลดดาเมจที่ได้รับลง 75% ขณะตั้งการ์ดป้องกันด้วยดาบใหญ่
    [Range(0f, 0.95f)] [SerializeField] private float blockDamageReduction = 0.75f;
    [Min(0.1f)] [SerializeField] private float dodgeCooldown = 0.75f;
    [Min(0.1f)] [SerializeField] private float dodgeDuration = 0.54f;
    [Min(0.5f)] [SerializeField] private float dodgeDistance = 4.2f;

    [Header("Timed Parry (ปัดป้องสมบูรณ์ / Perfect Block)")]
    // หน้าต่างเวลาหลังจากกดเริ่มตั้งการ์ดที่จะนับเป็น Perfect Parry (รับดาเมจ 0 + ศัตรูติด Stagger)
    [Range(0.05f, 0.50f)] [SerializeField] private float parryWindowSeconds = 0.25f;
    // คูลดาวน์ขั้นต่ำระหว่างการเปิดหน้าต่าง Parry แต่ละครั้ง เพื่อป้องกันการกดย้ำปุ่มบล็อกรัวๆ
    [Range(0.10f, 1.50f)] [SerializeField] private float parryCooldownSeconds = 0.45f;
    // ระยะเวลาที่มอนสเตอร์ทั่วไปจะติดสถานะ Stagger เมื่อถูก Perfect Parry
    [Range(0.3f, 3.0f)] [SerializeField] private float parryEnemyStaggerDuration = 1.45f;
    // ระยะเวลาที่บอสจะติดสถานะ Stagger เมื่อถูก Perfect Parry ในระยะประชิด
    [Range(0.2f, 2.0f)] [SerializeField] private float parryBossStaggerDuration = 0.70f;
    // โบนัส Stamina ที่คืนให้เมื่อปัดป้องสมบูรณ์สำเร็จ
    [Min(0f)] [SerializeField] private float parryStaminaReward = 12f;

    [Header("Combat Feel (Hit-Stop & Camera Shake)")]
    // เปิด/ปิดการชะลอภาพอนิเมชันชั่วคราว (Micro Hit-Stop) เฉพาะฝั่งผู้เล่นเมื่อฟันโดนหรือ Parry สำเร็จ
    [SerializeField] private bool enableCombatHitStop = true;
    // เปิด/ปิดแรงสั่นกล้องตามน้ำหนักการปะทะ
    [SerializeField] private bool enableCameraShake = true;

    [Header("Stamina")]
    [Min(10f)] [SerializeField] private float maxStamina = DefaultMaxStamina;
    [Min(1f)] [SerializeField] private float sprintStaminaPerSecond = 15f;
    [Min(1f)] [SerializeField] private float attackStaminaCost = 15f;
    [Min(1f)] [SerializeField] private float dodgeStaminaCost = 25f;
    [Min(1f)] [SerializeField] private float blockHitStaminaCost = 18f;
    [Min(1f)] [SerializeField] private float staminaRegenRate = 22f;
    [Min(0f)] [SerializeField] private float staminaRegenDelay = 1.1f;

    [Header("Hit window")]
    [Tooltip("ON: Animation Events call AnimEvent_OpenHitWindow / AnimEvent_CloseHitWindow. OFF: timed coroutine.")]
    [SerializeField] private bool useAnimationEvents;
    [Min(0f)] [SerializeField] private float hitWindowDelay = 0.08f;
    [Min(0.01f)] [SerializeField] private float hitWindowDuration = 0.30f;
    [Tooltip("Hard cap: the window is force-closed after this long, even if an animation event never arrives.")]
    [Min(0.05f)] [SerializeField] private float hitWindowSafetyTimeout = 1f;

    [Header("Validation (applied by the victim's State Authority)")]
    [Tooltip("Upper bound for any single damage application.")]
    [Min(1)] [SerializeField] private int maxDamagePerHit = 400;
    [Tooltip("Attacker and victim must be at most this far apart (generous: remote proxies lag).")]
    [Min(0.5f)] [SerializeField] private float maxHitDistance = 5f;

    [Header("PvP & Co-op Safety (ความปลอดภัยโหมด Co-op)")]
    [Tooltip("เปิดเพื่อให้ผู้เล่นฟันทำดาเมจกันเองได้ (ค่าเริ่มต้นปิด เพื่อป้องกันการฟันเพื่อนร่วมทีมโดยไม่ตั้งใจขณะช่วยกันตีบอส/แคมป์)")]
    [SerializeField] private bool allowFriendlyFirePvp = false;

    public bool AllowFriendlyFirePvp => allowFriendlyFirePvp;

    [Header("Health")]
    [Min(1)] [SerializeField] private int maxHealth = DefaultMaxHealth;
    [Tooltip("Seconds until a dead player is restored at its spawn point. 0 or less = stay dead.")]
    [SerializeField] private float respawnDelaySeconds = 3f;

    [Header("Debug")]
#pragma warning disable CS0414
    [SerializeField] private bool showDebugHud = false;
#pragma warning restore CS0414

    [Header("Events (all peers)")]
    public UnityEvent onAttackStarted;

    // ------------------------------------------------------------------ networked state

    /// <summary>Replicated current health.</summary>
    [Networked, OnChangedRender(nameof(OnHealthChanged))]
    public int NetworkHealth { get; set; } = DefaultMaxHealth;

    /// <summary>Replicated player stamina (0..MaxStamina).</summary>
    [Networked, OnChangedRender(nameof(OnStaminaChanged))]
    public float NetworkStamina { get; set; } = DefaultMaxStamina;

    /// <summary>Replicated blocking stance.</summary>
    [Networked, OnChangedRender(nameof(OnBlockingChanged))]
    public NetworkBool IsBlocking { get; set; }

    /// <summary>
    /// สถานะชักดาบ/เก็บดาบที่ซิงก์ผ่าน Photon Fusion ไปยังทุกเครื่องในห้อง (true = ถือดาบพร้อมสู้, false = เก็บดาบไว้กลางหลังในโหมดสำรวจ)
    /// </summary>
    [Networked, OnChangedRender(nameof(OnWeaponDrawnChanged))]
    public NetworkBool IsWeaponDrawn { get; set; }

    /// <summary>Replicated current combo step (1..3).</summary>
    [Networked]
    public int ComboStep { get; set; } = 1;

    // ---- Networked Progression & Stat Allocation ----
    [Networked, OnChangedRender(nameof(OnProgressionNetChanged))]
    public int NetworkLevel { get; set; } = 1;

    [Networked, OnChangedRender(nameof(OnProgressionNetChanged))]
    public int NetworkExperience { get; set; } = 0;

    [Networked, OnChangedRender(nameof(OnProgressionNetChanged))]
    public int NetworkUnspentStatPoints { get; set; } = 0;

    [Networked, OnChangedRender(nameof(OnProgressionNetChanged))]
    public int StatPointsSTR { get; set; } = 0;

    [Networked, OnChangedRender(nameof(OnProgressionNetChanged))]
    public int StatPointsVIT { get; set; } = 0;

    [Networked, OnChangedRender(nameof(OnProgressionNetChanged))]
    public int StatPointsEND { get; set; } = 0;

    [Networked, OnChangedRender(nameof(OnProgressionNetChanged))]
    public int StatPointsAGI { get; set; } = 0;

    // ---- Networked Economy, Safe Zone & Stamina Exhaustion ----
    [Networked, OnChangedRender(nameof(OnProgressionNetChanged))]
    public int NetworkGold { get; set; } = 0;

    [Networked]
    public NetworkBool IsInSafeZone { get; set; }

    [Networked]
    public NetworkBool IsStaminaExhausted { get; set; }

    // ---- Networked Where Winds Meet Tiered Shield Guard Durability System (กด [F] ไม่ใช้ Stamina!) ----
    [Networked]
    public float NetworkGuardDurability { get; set; } = 80f;

    [Networked]
    public int NetworkShieldTier { get; set; } = -1; // -1=Bare/Weapon Guard, 0=Normal, 1=Rare, 2=Epic, 3=Legendary

    [Networked]
    public int NetworkShieldEnhancement { get; set; } = 0;

    [Networked]
    public NetworkBool IsGuardBroken { get; set; }

    private float _nextGuardRegenTime;

    // ---- Networked Action-MMORPG PvP System ----
    [Networked]
    public NetworkBool IsPvpFlagged { get; set; }

    [Networked]
    public int PvpKills { get; set; }

    [Networked]
    public int PvpDeaths { get; set; }

    [Networked]
    public float PvpDisableReadyAt { get; set; }

    public float LastPvpCombatTime { get; private set; } = -100f;
    private readonly Dictionary<NetworkId, int> _lastPvpSwingHitSeq = new Dictionary<NetworkId, int>();

    // ---- Networked Equipped Gear Aggregated Bonuses ----
    [Networked, OnChangedRender(nameof(OnProgressionNetChanged))]
    public int NetworkGearDamageBonus { get; set; } = 0;

    [Networked, OnChangedRender(nameof(OnProgressionNetChanged))]
    public int NetworkGearMaxHealthBonus { get; set; } = 0;

    [Networked, OnChangedRender(nameof(OnProgressionNetChanged))]
    public int NetworkGearMaxStaminaBonus { get; set; } = 0;

    [Networked, OnChangedRender(nameof(OnProgressionNetChanged))]
    public int NetworkGearDefenseBonus { get; set; } = 0;

    [Networked, OnChangedRender(nameof(OnProgressionNetChanged))]
    public float NetworkGearMoveSpeedBonus { get; set; } = 0f;

    [Networked, OnChangedRender(nameof(OnProgressionNetChanged))]
    public float NetworkGearCritBonus { get; set; } = 0f;

    // ---- Networked Equipped Visual Loadout (ซิงก์โมเดลดาบ โล่ เกราะ กางเกง และออร่าตีบวกให้เพื่อน 8 คนเห็นตรงกัน!) ----
    [Networked, OnChangedRender(nameof(OnEquippedVisualsNetChanged))]
    public NetworkString<_32> NetworkEquippedWeaponId { get; set; }

    [Networked, OnChangedRender(nameof(OnEquippedVisualsNetChanged))]
    public NetworkString<_32> NetworkEquippedShieldId { get; set; }

    [Networked, OnChangedRender(nameof(OnEquippedVisualsNetChanged))]
    public NetworkString<_32> NetworkEquippedArmorId { get; set; }

    [Networked, OnChangedRender(nameof(OnEquippedVisualsNetChanged))]
    public NetworkString<_32> NetworkEquippedPantsId { get; set; }

    [Networked, OnChangedRender(nameof(OnEquippedVisualsNetChanged))]
    public byte NetworkWeaponEnhanceLevel { get; set; }

    [Networked, OnChangedRender(nameof(OnEquippedVisualsNetChanged))]
    public int NetworkAppearanceCode { get; set; }

    private PlayerEquipmentVisuals _equipmentVisuals;
    public MysticVisualTheme ActiveMysticTheme => _equipmentVisuals != null ? _equipmentVisuals.ActiveMysticTheme : MysticVisualTheme.None;

    public void RebindVisualRig(Animator newAnimator)
    {
        if (newAnimator != null) animator = newAnimator;
        _bladeSweep?.ResolveBladeAnchors();
    }

    // ---- Networked Authoritative Buff & Parry Crit State (ซิงก์จริงข้ามเครื่องเพื่อไม่ให้ EnemyNPC เดา +12 หรือเชื่อ isCrit ลอยๆ) ----
    [Networked]
    public int NetworkAttackBuffBonus { get; set; } = 0;

    [Networked]
    public NetworkBool NetworkParryCounterReady { get; set; }

    // ---- Networked Party Identity Sync (ซิงก์รหัสปาร์ตี้และหัวหน้าปาร์ตี้เพื่อรองรับ Late-Join / Reconnect) ----
    [Networked]
    public int NetworkPartyId { get; set; } = 0;

    [Networked]
    public int NetworkPartyLeaderRaw { get; set; } = 0;

    [Networked]
    public float NetworkBastionUntil { get; set; } = -100f;

    // ---- Networked Fishing Visual Sync (ซิงก์เบ็ด ทุ่น แรงตึงสาย และปลาที่ตกได้ให้เพื่อนเห็นในโหมด Co-op) ----
    [Networked]
    public byte NetworkFishingState { get; set; }

    [Networked]
    public byte NetworkFishingRodTier { get; set; }

    [Networked]
    public byte NetworkFishingRodVfxIdx { get; set; }

    [Networked]
    public Vector3 NetworkFishingBobberPos { get; set; }

    [Networked]
    public float NetworkFishingTension { get; set; }

    [Networked]
    public int NetworkCaughtFishIndex { get; set; } = -1;

    public float PvpDisableRemainingSeconds => (_isSpawned && PvpDisableReadyAt > 0.1f) ? Mathf.Max(0f, PvpDisableReadyAt - CurrentSyncedTime) : 0f;

    private float CurrentSyncedTime => (Runner != null && Runner.IsRunning) ? (float)Runner.SimulationTime : Time.time;

    public bool IsSolarBastionActive => _isSpawned && CurrentSyncedTime < NetworkBastionUntil;

    public void ActivateSolarBastionBuff(float durationSeconds)
    {
        if (!_isSpawned || Object == null || !Object.IsValid || !Object.HasStateAuthority) return;
        float now = CurrentSyncedTime;
        NetworkBastionUntil = Mathf.Max(NetworkBastionUntil, now + Mathf.Clamp(durationSeconds, 1.0f, 6.0f));
    }

    public void GrantSkillInvulnerability(float durationSeconds)
    {
        if (!_isSpawned || Object == null || !Object.IsValid || !Object.HasStateAuthority) return;
        _skillInvulnerableUntil = Mathf.Max(_skillInvulnerableUntil, Time.time + Mathf.Clamp(durationSeconds, 0.10f, 1.35f));
    }

    public void SetLocalPartyState(int partyId, int leaderRawEncoded)
    {
        if (!_isSpawned || Object == null || !Object.IsValid || !Object.HasStateAuthority) return;
        NetworkPartyId = partyId;
        NetworkPartyLeaderRaw = leaderRawEncoded;
    }

    // ------------------------------------------------------------------ public API (Aggregated Stats)

    public int BaseMaxHealth => maxHealth;
    public float BaseMaxStamina => maxStamina;
    public int BaseAttackDamage => attackDamage;
    // เลเวลที่ถูกจำกัดให้อยู่ในช่วง 1..MaxLevel (30) เสมอ
    public int ClampedLevel => _isSpawned ? Mathf.Clamp(NetworkLevel, 1, MaxLevel) : 1;
    // ตรวจสอบว่าผู้เล่นถึงเพดานเลเวลสูงสุด (Lv.30) แล้วหรือไม่
    public bool IsMaxLevel => _isSpawned && NetworkLevel >= MaxLevel;
    // ตรวจสอบว่าผู้เล่นเพิ่งทำ Perfect Parry สำเร็จและพร้อมฟันสวนกลับแบบการันตี Critical Hit หรือไม่ (ซิงก์ข้ามเครื่องจริง!)
    public bool IsParryCounterReady => (_isSpawned && NetworkParryCounterReady) || Time.time <= _parryCounterReadyUntil;

    /// <summary>
    /// ค่า Max HP รวมแยกตามอัตลักษณ์คลาส:
    ///   - Aurelia (GreatSword Juggernaut): แกร่งและอึด (+25% Max HP)
    ///   - Elara (Glass-Cannon AoE Mage): เปราะบาง เอาตัวรอดยาก (0.78x Max HP)
    /// </summary>
    /// <summary>โบนัส HP ตามเลเวลแบบ Soft-Cap (Lv.1–30 = +10 HP/lv, Lv.31–80 = +5 HP/lv เพื่อไม่ให้ห่างชั้นผู้เล่นใหม่เกินไป)</summary>
    public static int GetLevelHealthBonus(int level)
    {
        int lv = Mathf.Clamp(level, 1, MaxLevel);
        int baseTier = Mathf.Min(lv - 1, 29) * 10;
        int endgameTier = Mathf.Max(0, lv - 30) * 5;
        return baseTier + endgameTier;
    }

    /// <summary>โบนัส ATK ตามเลเวลแบบ Soft-Cap (Lv.1–30 = +1 ต่อ 2 เลเวล, Lv.31–80 = +1 ต่อ 4 เลเวล กัน Lv.80 ตบมอน/บอส Lv.30 ตายทีเดียว)</summary>
    public static int GetLevelAttackBonus(int level)
    {
        int lv = Mathf.Clamp(level, 1, MaxLevel);
        int baseTier = Mathf.Min(lv - 1, 29) / 2;
        int endgameTier = Mathf.Max(0, lv - 30) / 4;
        return baseTier + endgameTier;
    }

    /// <summary>โบนัส DEF ตามเลเวลแบบ Soft-Cap (Lv.1–30 = +1 ต่อ 3 เลเวล, Lv.31–80 = +1 ต่อ 6 เลเวล)</summary>
    public static int GetLevelDefenseBonus(int level)
    {
        int lv = Mathf.Clamp(level, 1, MaxLevel);
        int baseTier = Mathf.Min(lv - 1, 29) / 3;
        int endgameTier = Mathf.Max(0, lv - 30) / 6;
        return baseTier + endgameTier;
    }

    public int MaxHealth
    {
        get
        {
            int raw = _isSpawned
                ? maxHealth + GetLevelHealthBonus(ClampedLevel) + StatPointsVIT * 6 + NetworkGearMaxHealthBonus
                : maxHealth;
            float classMult = IsMageCaster ? 0.84f : 1.25f;
            return Mathf.Max(50, Mathf.RoundToInt(raw * classMult));
        }
    }

    /// <summary>
    /// ค่า Max Stamina รวม = Base (100) + โบนัสเลเวล (สูงสุด +30 STA) + END (+4 STA/แต้ม) + อุปกรณ์สวมใส่
    /// สูงสุดไม่เกิน HardMaxStaminaCap (320 STA) และ END ยังเพิ่ม Regen (+4%/แต้ม) + ลดค่าใช้กลิ้ง/บล็อก (-1.5%/แต้ม)
    /// </summary>
    public float MaxStamina => _isSpawned
        ? Mathf.Min(HardMaxStaminaCap, maxStamina + Mathf.Min(30f, (ClampedLevel - 1) * 1.5f) + StatPointsEND * 4f + NetworkGearMaxStaminaBonus)
        : Mathf.Min(HardMaxStaminaCap, maxStamina);

    /// <summary>
    /// อัตราฟื้นฟู Stamina ต่อวินาทีรวมโบนัสจากค่า END (+4% ต่อแต้ม END ทำให้ค่า END คุ้มค่าเสมอแม้ MaxStamina ชนเพดาน 150)
    /// </summary>
    public float TotalStaminaRegenRate => staminaRegenRate
        * (1f + (_isSpawned ? Mathf.Min(StatPointsEND, MaxEndStatValue) * 0.04f : 0f))
        * (IsLocallyControlled && FishingInventoryState.HasCoastSetMastery ? 1.10f : 1f);

    /// <summary>
    /// ตัวคูณลดการใช้ Stamina ตอนกลิ้งหลบและรับแรงปะทะขณะตั้งการ์ดจากค่า END (-1.5% ต่อแต้ม END สูงสุดลด 30% ที่ END 20)
    /// </summary>
    public float EndStaminaCostMultiplier => 1f - (_isSpawned ? Mathf.Min(StatPointsEND, 20) * 0.015f : 0f);

    /// <summary>
    /// ค่า ATK รวม = Base (14) + โบนัสเลเวลแบบ Soft-Cap + STR (+1 ATK/แต้ม) + อาวุธ/อุปกรณ์ + บัฟ
    /// </summary>
    public int TotalAttackDamage => _isSpawned
        ? attackDamage + GetLevelAttackBonus(ClampedLevel) + StatPointsSTR * 1 + NetworkGearDamageBonus + ActiveBuffDamageBonus
        : attackDamage;

    /// <summary>
    /// ค่า DEF รวมแยกตามคลาส: Aurelia ได้เกราะพื้นฐาน +4 (แกร่งสมสายดาบใหญ่) / Elara เปราะบางกว่า (0.80x DEF)
    /// </summary>
    public int TotalDefense
    {
        get
        {
            int baseDef = _isSpawned ? GetLevelDefenseBonus(ClampedLevel) + NetworkGearDefenseBonus : 0;
            return IsMageCaster ? Mathf.Max(0, Mathf.FloorToInt(baseDef * 0.80f)) : (baseDef + 4);
        }
    }

    /// <summary>
    /// โบนัสความเร็วเคลื่อนที่จากค่า AGI (+0.08/แต้ม สูงสุด +1.60 ที่ AGI 20) รวมกับกางเกง/รองเท้าที่สวมใส่
    /// </summary>
    public float TotalMoveSpeedBonus => _isSpawned
        ? (Mathf.Min(MaxAgiMoveSpeedBonus, Mathf.Min(StatPointsAGI, MaxAgiStatValue) * 0.08f) + NetworkGearMoveSpeedBonus)
        : 0f;

    /// <summary>
    /// ตัวคูณความเร็วโจมตีจากค่า AGI (+1.5% ต่อแต้ม สูงสุด +30% ที่ AGI 20) เพื่อให้อัพ AGI แล้วออกอาวุธไวขึ้นจริงแต่ไม่เร็วเกินไป
    /// </summary>
    public float TotalAttackSpeedMultiplier => _isSpawned
        ? Mathf.Clamp(1f + Mathf.Min(MaxAgiAttackSpeedBonus, Mathf.Min(StatPointsAGI, MaxAgiStatValue) * 0.015f), 1f, 1.30f)
        : 1f;

    /// <summary>
    /// ยกเลิกโอกาสสุ่ม Critical % ทั้งหมด (คืนค่า 0%) — คริติคอลเกิดจากฝีมือเท่านั้น (Combo Finisher / Parry Counter / Stealth Backstab)
    /// </summary>
    public float TotalCritChance => 0f;

    public int ExpToNextLevel => IsMaxLevel ? 0 : GetExpRequiredForNextLevel(ClampedLevel);
    public bool IsInCombat => _isSpawned && (Time.time - _lastCombatActivityTime < 6f);

    /// <summary>
    /// จริงเมื่อสามารถวิ่ง Sprint ได้ฟรีโดยไม่เสีย Stamina (อยู่ในเขตปลอดภัย SafeZone หรือไม่ได้อยู่ในสถานะต่อสู้และไม่มีมอนกำลังไล่ล่าใกล้ตัว)
    /// </summary>
    public bool IsFreeExplorationSprintActive
    {
        get
        {
            if (!_isSpawned || IsDead) return false;
            if (IsInSafeZone || SafeZone.IsPointInAnySafeZone(transform.position)) return true;
            if (IsInCombat) return false;
            for (int i = 0; i < EnemyNPC.All.Count; i++)
            {
                var e = EnemyNPC.All[i];
                if (e == null || !e.IsAlive) continue;
                if (e.State == NpcState.Chasing || e.State == NpcState.Attacking)
                {
                    Vector3 diff = e.transform.position - transform.position;
                    diff.y = 0f;
                    if (diff.sqrMagnitude <= 16f * 16f) return false;
                }
            }
            return true;
        }
    }

    public bool IsInSafeZoneNow => IsInSafeZone || SafeZone.IsPointInAnySafeZone(transform.position);
    public float CurrentStamina => _isSpawned ? NetworkStamina : maxStamina;
    public float MinAttackStaminaCost => IsMageCaster ? 4f : 6f;
    public float EffectiveDodgeStaminaCost => dodgeStaminaCost * EndStaminaCostMultiplier;
    public bool IsExhausted => _isSpawned && (bool)IsStaminaExhausted;
    /// <summary>True ขณะตัวละครกำลังออกท่าโจมตี (ล็อกเท้าไม่ให้เดิน/วิ่ง/กระโดด/แดชจนกว่าอนิเมชันโจมตีจะจบ!)</summary>
    public bool IsAttackLocked => Time.time < _attackActionLockUntil;

    // ---- Where Winds Meet Tiered Shield Guard System (ความคงทนโล่แยกตาม Tier ไม่กิน Stamina!) ----
    public float CurrentGuardDurability => _isSpawned ? NetworkGuardDurability : MaxGuardDurability;
    public bool IsGuardBrokenNow => _isSpawned && (bool)IsGuardBroken;
    public int EquippedShieldTier => _isSpawned ? NetworkShieldTier : -1;
    public int EquippedShieldEnhancement => _isSpawned ? NetworkShieldEnhancement : 0;

    /// <summary>
    /// ความคงทนสูงสุดของโล่/การตั้งการ์ด [F] แยกตาม Tier โล่ที่สวมใส่ + ระดับตีบวก (+0..+10) + โบนัส END:
    ///   - ไม่ใส่โล่ (Bare Guard): Aurelia 80 / Elara 60
    ///   - T1 Common Shield: 100 (+5/ตีบวก)
    ///   - T2 Rare Shield: 145 (+7/ตีบวก)
    ///   - T3 Epic Shield: 200 (+10/ตีบวก)
    ///   - T4 Legendary Shield: 270 (+14/ตีบวก)
    /// </summary>
    public static float ComputeShieldBaseGuardDurability(int tier, int enhancementLevel, bool isMage = false)
    {
        int enh = Mathf.Clamp(enhancementLevel, 0, EnhancementSystem.MaxEnhancementLevel);
        return tier switch
        {
            0 => 100f + enh * 5f,
            1 => 145f + enh * 7f,
            2 => 200f + enh * 10f,
            3 => 270f + enh * 14f,
            4 => 360f + enh * 18f, // T5 Mythic Shield
            >= 5 => 430f + enh * 22f, // T6 Mystic Shield
            _ => isMage ? 60f : 80f
        };
    }

    public static float ComputeShieldMitigation(int tier)
    {
        return tier switch
        {
            0 => 0.72f,
            1 => 0.78f,
            2 => 0.84f,
            3 => 0.90f,
            4 => 0.94f, // T5 Mythic Shield
            >= 5 => 0.96f, // T6 Mystic Shield
            _ => 0.65f
        };
    }

    public float MaxGuardDurability
    {
        get
        {
            float baseCap = ComputeShieldBaseGuardDurability(EquippedShieldTier, EquippedShieldEnhancement, IsMageCaster);
            float endBonus = _isSpawned ? Mathf.Min(StatPointsEND, 20) * 2f : 0f;
            return baseCap + endBonus;
        }
    }

    public float GuardRegenRate => EquippedShieldTier switch
    {
        0 => 18f,
        1 => 22f,
        2 => 27f,
        3 => 34f,
        4 => 42f,
        >= 5 => 50f,
        _ => 14f
    };

    public float EffectiveBlockDamageReduction => ComputeShieldMitigation(EquippedShieldTier);

    public string GuardTierDisplayName => EquippedShieldTier switch
    {
        0 => GameLocalization.T("T1 COMMON SHIELD", "โล่ระดับ 1 (ธรรมดา)"),
        1 => GameLocalization.T("T2 RARE SHIELD", "โล่ระดับ 2 (หายาก)"),
        2 => GameLocalization.T("T3 EPIC SHIELD", "โล่ระดับ 3 (มหากาพย์)"),
        3 => GameLocalization.T("T4 LEGENDARY SHIELD", "โล่ระดับ 4 (ตำนาน)"),
        4 => GameLocalization.T("T5 MYTHIC SHIELD", "โล่ระดับ 5 (เทพตำนาน)"),
        >= 5 => GameLocalization.T("T6 MYSTIC SHIELD", "โล่ระดับ 6 (ลึกลับ)"),
        _ => IsMageCaster
            ? GameLocalization.T("ARCANE WARD (NO SHIELD)", "ม่านเวทพื้นฐาน (ไม่ใส่โล่)")
            : GameLocalization.T("WEAPON GUARD (NO SHIELD)", "การ์ดดาบ (ไม่ใส่โล่)")
    };

    public bool CanBlock => !IsDead && !IsInSafeZoneNow && !IsGuardBrokenNow &&
                            CurrentGuardDurability > 0.5f && (IsWeaponDrawn || IsMageCaster);

    public bool CanSprint => !IsDead && !IsAttackLocked && !IsSkillCasting &&
                             (IsInSafeZoneNow || (!IsExhausted && (IsFreeExplorationSprintActive || (CurrentStamina > 0.5f && !_sprintExhaustedCooldown))));
    // ต้องมี Stamina พอจริงตามต้นทุนท่า, ไม่ติดหอบ (Exhausted), ไม่ค้างท่าโจมตี/สกิล และอยู่นอก SafeZone
    public bool CanAttack => !IsDead && !IsAttackLocked && !IsSkillCasting && !IsExhausted &&
                             (IsWeaponDrawn || IsMageCaster) &&
                             !IsInSafeZoneNow &&
                             (GmInfiniteStamina || CurrentStamina + 0.01f >= MinAttackStaminaCost);
    public bool IsInDodgeCancelRecoveryWindow => IsAttackLocked && !IsHitWindowOpen && (_attackActionLockUntil - Time.time) <= 0.28f;
    public bool CanDodge => !IsDead && (!IsAttackLocked || IsInDodgeCancelRecoveryWindow) && !IsSkillCasting &&
                            (IsInSafeZoneNow || (!IsExhausted && (GmInfiniteStamina || CurrentStamina + 0.01f >= EffectiveDodgeStaminaCost)));
    // ข้อความแจ้งเตือนเมื่อผู้เล่นพยายามโจมตีหรือป้องกันขณะยังเก็บดาบอยู่กลางหลัง
    public const string DrawWeaponPromptMessage = "Press [1] to Draw GreatSword before attacking! (กด [1] ชักดาบก่อนโจมตี)";
    public bool IsDead => _isSpawned && NetworkHealth <= 0;
    public bool IsHitWindowOpen { get; private set; }
    public bool IsDodging => Time.time < _dodgeInvulnerableUntil;
    public bool IsSkillInvulnerable => Time.time < _skillInvulnerableUntil;
    /// <summary>True ขณะที่กำลังร่าย/ออกท่าสกิลประจำตัวละคร (ล็อกป้องกันการแคนเซิลท่าเพื่อยิงดาเมจเบิ้ล)</summary>
    public bool IsSkillCasting { get; set; }
    /// <summary>ตัวคูณลดการใช้ Stamina ขณะตั้งการ์ดจาก Passive (เช่น Oath of the Sunblade: 0.80f เมื่อ Valor ≥ 50)</summary>
    public float SkillBlockStaminaMultiplier { get; set; } = 1f;
    /// <summary>True เมื่อตัวละครได้รับ Light Poise จาก Passive (ไม่เสียจังหวะสกิลจากฮิตเบาของมอนสเตอร์ทั่วไป)</summary>
    public bool HasSkillLightPoise { get; set; }

    private float _attackActionLockUntil = -100f;
    private float _localComboWindowExpiresAt = -100f;
    private float _authorityComboWindowExpiresAt = -100f;
    private float _lastExhaustedPromptTime = -100f;

    public float GetAttackStaminaCost(PlayerAttackKind kind, int comboStep)
    {
        bool isHeavy = kind == PlayerAttackKind.HeavyCombo ||
                       kind == PlayerAttackKind.RunHeavyAttack ||
                       kind == PlayerAttackKind.JumpHeavyAttack ||
                       kind == PlayerAttackKind.RunJumpHeavyAttack;
        if (IsMageCaster)
        {
            if (isHeavy) return 10f;
            if (kind == PlayerAttackKind.RunAttack || kind == PlayerAttackKind.JumpAttack) return 6f;
            return comboStep >= 3 ? 7f : (comboStep == 2 ? 5f : 4f);
        }
        else
        {
            if (isHeavy) return 13f;
            if (kind == PlayerAttackKind.RunAttack || kind == PlayerAttackKind.JumpAttack) return 8f;
            return comboStep >= 3 ? 9f : (comboStep == 2 ? 7f : 6f);
        }
    }

    private void NotifyExhaustedStamina()
    {
        if (!IsLocallyControlled) return;
        if (Time.unscaledTime - _lastExhaustedPromptTime < 1.3f) return;
        _lastExhaustedPromptTime = Time.unscaledTime;
        FloatingDamagePopup.SpawnWarning(
            transform.position + Vector3.up * 2.15f,
            GameLocalization.T("EXHAUSTED!", "สตามิน่าหมด!"),
            new Color(1.0f, 0.42f, 0.24f, 1f), isBoss: false);
        PlayerStatusHud.Instance?.ShowToast(
            GameLocalization.T("Stamina Exhausted — Catch your breath (30% STA)!", "สตามิน่าหมด — รอฟื้นถึง 30% ก่อนโจมตีหรือหลบ!"),
            new Color(1.0f, 0.48f, 0.28f), 1.8f);
    }

    // ---- GM System Hooks (เปิดใช้เฉพาะ Editor / Development Build เท่านั้น — ถูกปิดถาวรใน Release Build!) ----
#if UNITY_EDITOR || DEVELOPMENT_BUILD
    public bool GmGodMode { get; set; }
    public bool GmInfiniteStamina { get; set; }
    public bool GmOneHitKill { get; set; }
#else
    public bool GmGodMode { get => false; set { } }
    public bool GmInfiniteStamina { get => false; set { } }
    public bool GmOneHitKill { get => false; set { } }
#endif

    public Collider WeaponHitbox => weaponHitbox;
    public BladeSweepDetector BladeSweep => _bladeSweep;

    private BladeSweepDetector _bladeSweep;
    private readonly List<BladeHitResult> _bladeHitBuffer = new List<BladeHitResult>(8);
    public GameObject BlockVfxObject => _blockVfxRoot;
    public bool IsBlockVfxActive => _blockVfxRoot != null && _blockVfxRoot.activeSelf;
    // อัตราการลดดาเมจขณะตั้งการ์ดปกติ (เช่น 0.75 = 75%)
    public float BlockDamageReduction => blockDamageReduction;
    // ช่วงเวลาหน้าต่างปัดป้องสมบูรณ์ (วินาที)
    public float ParryWindowSeconds => parryWindowSeconds;
    // ตรวจสอบว่าผู้เล่นกำลังอยู่ในหน้าต่างเวลา Perfect Parry หรือไม่
    public bool IsInParryWindow => IsBlocking && (Time.time - _blockStartedTime <= parryWindowSeconds);

    // อ้างอิงรูปแบบโจมตีปัจจุบัน (สำหรับสั่งเล่นอนิเมชันและคำนวณตัวคูณดาเมจ)
    public PlayerAttackKind CurrentAttackKind { get; private set; } = PlayerAttackKind.LightCombo;

    // ------------------------------------------------------------------ IClassCombatHandler (รองรับการเพิ่มคลาส Magic ในอนาคต)

    // คลาสต่อสู้ปัจจุบันของผู้เล่น (GreatSword สำหรับ Aurelia / Magic สำหรับ Elara)
    private PlayerSkillController _cachedSkillCtrl;
    private TargetLockSystem _cachedTargetLock;

    public bool IsMageCaster
    {
        get
        {
            if (_cachedSkillCtrl == null) _cachedSkillCtrl = GetComponent<PlayerSkillController>();
            return _cachedSkillCtrl != null && _cachedSkillCtrl.CharacterIdentity == CharacterIdentityId.Elara;
        }
    }

    public CombatClassType ActiveClass => IsMageCaster ? CombatClassType.Magic : CombatClassType.GreatSword;

    // ประเภทอาวุธที่สวมใส่อยู่ปัจจุบัน
    public WeaponArchetype ActiveWeaponArchetype
    {
        get
        {
            if (IsMageCaster)
            {
                var inv = InventoryManager.Local;
                if (inv != null && IsLocallyControlled)
                {
                    var eqWeapon = inv.GetEquippedItem(EquipmentSlotType.Sword);
                    if (eqWeapon != null && eqWeapon.weaponArchetype != WeaponArchetype.GreatSword)
                        return eqWeapon.weaponArchetype;
                }
                return WeaponArchetype.MagicStaff;
            }
            var localInv = InventoryManager.Local;
            if (localInv != null && IsLocallyControlled)
            {
                var eqWeapon = localInv.GetEquippedItem(EquipmentSlotType.Sword);
                if (eqWeapon != null) return eqWeapon.weaponArchetype;
            }
            return WeaponArchetype.GreatSword;
        }
    }

    public bool CanPerformPrimaryAttack() => CanAttack;
    public bool TryPerformPrimaryAttack() => TryRequestAttack();
    public bool TryPerformSecondaryAction() => TryRequestAttackKind(ResolveContextualHeavyAttackKind());

    /// <summary>Sequence number of the swing this peer last saw start (identifies a swing for de-duplication).</summary>
    public int CurrentSequence { get; private set; }

    /// <summary>(current, max) - raised on every peer when health changes.</summary>
    public event Action<int, int> HealthChanged;

    /// <summary>(current, max) - raised on every peer when stamina changes.</summary>
    public event Action<float, float> StaminaChanged;

    /// <summary>Raised when Level, EXP, Stat Points, or Equipped Gear stats change.</summary>
    public event Action ProgressionChanged;

    /// <summary>true = died, false = revived. Raised on every peer.</summary>
    public event Action<bool> DeathStateChanged;

    // ---- อีเวนต์การต่อสู้สำหรับทีม Audio / VFX / UI (Team Handoff Contract) ----
    // ยิงบนทุก Peer เมื่อตัวละครเริ่มออกท่าโจมตี (รูปแบบท่า, จังหวะคอมโบ 1..3)
    public event Action<PlayerAttackKind, int> AttackPerformed;
    // ยิงเมื่อดาบฟันโดนมอนสเตอร์/บอส (เป้าหมาย, ดาเมจสุทธิ, ติดคริหรือไม่)
    public event Action<EnemyNPC, int, bool> HitLanded;
    /// <summary>เหมือน HitLanded แต่ส่ง ComboStep ไปด้วย เพื่อให้ระบบ Aegis Valor แยกฮิตปกติ (+8) กับ Combo Finisher (+20) ได้แม่นยำ</summary>
    public event Action<EnemyNPC, int, bool, int> DetailedHitLanded;
    // ยิงบนทุก Peer เมื่อทำ Perfect Parry สำเร็จ (ส่งศัตรูผู้โจมตีมาด้วยถ้ามี)
    public event Action<EnemyNPC> ParrySucceeded;
    // ยิงบนทุก Peer เมื่อตั้งการ์ดรับดาเมจปกติสำเร็จ (ดาเมจหลังหักลดแล้ว)
    public event Action<int> BlockImpacted;
    // ยิงบนทุก Peer เมื่อ Stamina หมดขณะตั้งการ์ดจนการ์ดแตก
    public event Action GuardBroken;
    // ยิงบนทุก Peer เมื่อผู้เล่นชักดาบ (true) หรือเก็บดาบ (false)
    public event Action<bool> WeaponDrawnChanged;

    /// <summary>Every spawned player on this peer (local + remote proxies). Used by NPC AI and the map.</summary>
    public static readonly List<PlayerCombat> All = new List<PlayerCombat>();

    /// <summary>The player this peer controls.</summary>
    public static PlayerCombat Local { get; private set; }

    public bool IsSpawned => _isSpawned;

    /// <summary>Legacy setter compatibility for WeaponDamageBonus.</summary>
    public int WeaponDamageBonus
    {
        get => _isSpawned ? NetworkGearDamageBonus : 0;
        set
        {
            if (_isSpawned && Object.HasStateAuthority)
                NetworkGearDamageBonus = value;
        }
    }

    /// <summary>Temporary attack buff from consumables (e.g. Reinforced GreatSword Oil) — ซิงก์ข้ามเครื่องผ่าน NetworkAttackBuffBonus</summary>
    public int ActiveBuffDamageBonus => (_isSpawned && !Object.HasStateAuthority)
        ? NetworkAttackBuffBonus
        : (Time.time < _attackBuffUntil ? _attackBuffBonus : 0);
    public float ActiveBuffRemainingSeconds => Mathf.Max(0f, _attackBuffUntil - Time.time);

    public static int GetExpRequiredForNextLevel(int currentLevel)
    {
        int lv = Mathf.Clamp(currentLevel, 1, MaxLevel);
        if (lv <= 30)
            return 100 + (lv - 1) * 75;
        int over = lv - 30;
        return 2275 + over * 145 + over * over * 3;
    }

    /// <summary>
    /// PvP Equalizer (ระบบปรับสมดุลดวล PvP ข้ามเลเวล):
    /// เมื่อผู้โจมตีและเป้าหมายเลเวลต่างกันตั้งแต่ 5 เลเวลขึ้นไป จะปรับสเกลดาเมจให้ยุติธรรมและจำกัดดาเมจสูงสุดไม่เกิน 38% ของ MaxHP เป้าหมาย
    /// ป้องกัน Lv.80 กดตี Lv.15 ตายในฮิตเดียว (One-Shot)
    /// </summary>
    public static int ComputeEqualizedPvpDamage(int rawDamage, int attackerLevel, int victimLevel, int attackerAtk, int victimAtk, int victimMaxHealth)
    {
        int clampedRaw = Mathf.Max(1, rawDamage);
        int levelDiff = Mathf.Abs(attackerLevel - victimLevel);
        float scaled = clampedRaw;
        if (levelDiff >= 5 && attackerAtk > 0 && victimAtk > 0)
        {
            float ratio = Mathf.Clamp((float)victimAtk / attackerAtk, 0.45f, 1.35f);
            scaled = clampedRaw * ratio;
        }
        int maxHitCap = Mathf.Max(12, Mathf.RoundToInt(Mathf.Max(50, victimMaxHealth) * 0.38f));
        return Mathf.Clamp(Mathf.RoundToInt(scaled), 1, maxHitCap);
    }

    // ------------------------------------------------------------------ private state

    private PlayerCapsule _capsule;
    private PlayerAnimationDriver _animationDriver;
    private Rigidbody _rb;
    private Collider _bodyCollider;
    private NetworkTransform _networkTransform;
    private int _attackTriggerHash;

    private bool _isSpawned;
    private bool _lastDeadState;
    private int _lastHealthValue = DefaultMaxHealth;
    private Vector3 _spawnPosition;

    // Local (input side)
    private float _nextLocalAttackTime;
    private float _lastLocalAttackTime = -100f;
    private int _localPredictedComboStep;
    private float _bufferedUntil = -1f;
    private bool _bufferedHeavy;
    private float _nextLocalDodgeTime;
    private float _overrideBlockUntil;
    private bool _localBlockingSent;
    // ตัวหน่วงคูลดาวน์การสลับชัก/เก็บดาบ (ปุ่ม 1) และเวลาล่าสุดที่แสดงข้อความเตือนแต่ละประเภทแยกกัน
    private float _nextWeaponToggleTime;
    private float _lastSheathedPromptTime = -10f;
    private float _lastSafeZonePromptTime = -10f;
    // เวลาสิ้นสุดของหน้าต่างฟันสวนกลับการันตี Critical Hit หลังจากทำ Perfect Parry สำเร็จ
    private float _parryCounterReadyUntil = -100f;

    // Authority side
    private float _nextAuthorityAttackTime;
    private float _lastAuthorityAttackTime = -100f;
    private float _lastCombatActivityTime = -100f;
    private int _authorityComboStep;
    private int _sequenceCounter;
    private float _dodgeInvulnerableUntil;
    private float _skillInvulnerableUntil;
    private float _blockStartedTime = -100f;
    private float _nextParryReadyTime = -100f;
    private float _parryFlashUntil = -100f;
    private float _nextStaminaRegenTime;
    private bool _sprintExhaustedCooldown;
    private int _attackBuffBonus;
    private float _attackBuffUntil;
    private Coroutine _respawnRoutine;

    // Block VFX
    private GameObject _blockVfxRoot;
    private Transform _blockDome;
    private Transform _blockRing;
    private Renderer _blockDomeRenderer;
    private MaterialPropertyBlock _blockDomeMpb;

    // Shared: running hit window
    private Coroutine _hitWindowRoutine;

    // Victim side: last swing that already damaged us, per attacker.
    private readonly Dictionary<NetworkId, int> _lastHitSequenceByAttacker = new Dictionary<NetworkId, int>();

    // ------------------------------------------------------------------ lifecycle

    private void Awake()
    {
        _capsule = GetComponent<PlayerCapsule>();
        _animationDriver = GetComponent<PlayerAnimationDriver>();
        _rb = GetComponent<Rigidbody>();
        _bodyCollider = GetComponent<Collider>();
        _networkTransform = GetComponent<NetworkTransform>();
        _attackTriggerHash = string.IsNullOrEmpty(attackTriggerName) ? 0 : Animator.StringToHash(attackTriggerName);

        if (animator == null)
        {
            if (_animationDriver != null && _animationDriver.Animator != null)
                animator = _animationDriver.Animator;
            else
                animator = GetComponentInChildren<Animator>();
        }

        EnsureBladeHitboxAlignedAndClean();
        _bladeSweep = GetComponent<BladeSweepDetector>();
        if (_bladeSweep == null) _bladeSweep = gameObject.AddComponent<BladeSweepDetector>();
        _bladeSweep.ResolveBladeAnchors();
        BuildBlockShieldVfx();
    }

    private void EnsureBladeHitboxAlignedAndClean()
    {
        if (hitboxDebugVisual != null)
        {
            hitboxDebugVisual.enabled = false;
            hitboxDebugVisual.gameObject.SetActive(false);
            hitboxDebugVisual = null;
        }

        Transform swordHand = null;
        foreach (Transform t in GetComponentsInChildren<Transform>(true))
        {
            if (t.name == "Sword_Hand")
            {
                swordHand = t;
                break;
            }
            if (t.name == "WeaponHitboxVisual")
            {
                var r = t.GetComponent<Renderer>();
                if (r != null) r.enabled = false;
                t.gameObject.SetActive(false);
            }
        }

        if (weaponHitbox == null)
        {
            Transform existingWh = null;
            foreach (Transform t in GetComponentsInChildren<Transform>(true))
            {
                if (t.name == "WeaponHitbox") { existingWh = t; break; }
            }
            if (existingWh != null) weaponHitbox = existingWh.GetComponent<Collider>();
        }

        if (swordHand != null && weaponHitbox != null)
        {
            Transform whTransform = weaponHitbox.transform;
            foreach (Renderer r in whTransform.GetComponentsInChildren<Renderer>(true))
            {
                r.enabled = false;
                if (r.gameObject != whTransform.gameObject)
                    r.gameObject.SetActive(false);
            }

            if (whTransform.parent != swordHand)
            {
                whTransform.SetParent(swordHand, false);
                whTransform.localPosition = Vector3.zero;
                whTransform.localRotation = Quaternion.identity;
                whTransform.localScale = Vector3.one;
            }

            if (weaponHitbox is SphereCollider oldSphere)
            {
                Destroy(oldSphere);
                var box = whTransform.GetComponent<BoxCollider>();
                if (box == null) box = whTransform.gameObject.AddComponent<BoxCollider>();
                box.center = Vector3.zero;
                box.size = new Vector3(1.6f, 0.5f, 8.6f);
                box.isTrigger = true;
                weaponHitbox = box;
            }
            else if (weaponHitbox is BoxCollider box)
            {
                box.center = Vector3.zero;
                box.size = new Vector3(1.6f, 0.5f, 8.6f);
                box.isTrigger = true;
            }
        }

        if (weaponHitbox == null && swordHand != null)
        {
            // สร้าง BoxCollider สำหรับใบดาบอัตโนมัติบน Sword_Hand หากยังไม่ได้ผูกไว้ใน Prefab
            var hitboxObj = new GameObject("WeaponHitbox");
            hitboxObj.transform.SetParent(swordHand, false);
            hitboxObj.transform.localPosition = Vector3.zero;
            hitboxObj.transform.localRotation = Quaternion.identity;
            hitboxObj.transform.localScale = Vector3.one;
            var autoBox = hitboxObj.AddComponent<BoxCollider>();
            autoBox.center = Vector3.zero;
            autoBox.size = new Vector3(1.6f, 0.5f, 8.6f);
            autoBox.isTrigger = true;
            autoBox.enabled = false;
            weaponHitbox = autoBox;
        }

        if (weaponHitbox == null)
        {
            Debug.LogError($"[PlayerCombat] '{name}': weaponHitbox is not assigned - attacks will never hit.", this);
            return;
        }

        weaponHitbox.isTrigger = true;
        SetHitbox(false);
    }

    private void BuildBlockShieldVfx()
    {
        Transform existing = transform.Find("BlockShieldVFX");
        if (existing != null)
        {
            _blockVfxRoot = existing.gameObject;
            _blockDome = existing.Find("ShieldDome");
            _blockRing = existing.Find("ShieldRing");
            _blockVfxRoot.SetActive(false);
            return;
        }

        _blockVfxRoot = new GameObject("BlockShieldVFX");
        _blockVfxRoot.transform.SetParent(transform, false);
        _blockVfxRoot.transform.localPosition = Vector3.zero;

        // ปรับระดับความสูงของโล่พลังงาน Block VFX ให้ตรงกับตัวละครที่มีจุดหมุนอยู่ที่เท้า (GreatSwordGirl) vs กึ่งกลางตัว
        float yOffset = (_capsule != null && _capsule.CharacterVisual == transform) ? 1.0f : 0f;

        GameObject dome = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        dome.name = "ShieldDome";
        var domeCol = dome.GetComponent<Collider>();
        if (domeCol != null) Destroy(domeCol);
        dome.transform.SetParent(_blockVfxRoot.transform, false);
        dome.transform.localPosition = new Vector3(0f, 0.15f + yOffset, 0.25f);
        dome.transform.localScale = new Vector3(1.35f, 1.65f, 1.15f);
        // ใช้ URP Unlit Transparent ถาวรแทน Shader.Find("Sprites/Default") เพื่อป้องกันการถูก Strip ใน Standalone Build
        UrpMaterialHelper.ApplyTransparentColor(dome.GetComponent<Renderer>(), new Color(0.18f, 0.78f, 1.0f, 0.26f), disableShadows: true);
        _blockDome = dome.transform;

        GameObject ring = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        ring.name = "ShieldRing";
        var ringCol = ring.GetComponent<Collider>();
        if (ringCol != null) Destroy(ringCol);
        ring.transform.SetParent(_blockVfxRoot.transform, false);
        ring.transform.localPosition = new Vector3(0f, -0.92f + yOffset, 0f);
        ring.transform.localScale = new Vector3(1.65f, 0.02f, 1.65f);
        UrpMaterialHelper.ApplyTransparentColor(ring.GetComponent<Renderer>(), new Color(0.25f, 0.90f, 1.0f, 0.58f), disableShadows: true);
        _blockRing = ring.transform;

        _blockVfxRoot.SetActive(false);
    }

    public override void Spawned()
    {
        _isSpawned = true;
        _spawnPosition = transform.position;

        if (!All.Contains(this)) All.Add(this);
        InteractionManager.Register(this);
        if (IsLocallyControlled)
        {
            Local = this;
            Debug.Log($"[PlayerCombat] Local player registered ({name}, id={Object.Id}).");
            CombatHud.EnsureFor(this);
            BossHudUI.EnsureFor(this);
            PartyManager.EnsureExists();
            PvpSystemHud.EnsureExists();
        }
        FishingController.EnsureForPlayer(this);

        if (Object.HasStateAuthority)
        {
            // บังคับเลเวลเริ่มต้นให้อยู่ในช่วง 1..MaxLevel (30) และจำกัด HP/Stamina ไม่เกินเพดานใหม่
            NetworkLevel = Mathf.Clamp(NetworkLevel, 1, MaxLevel);
            if (NetworkLevel >= MaxLevel) NetworkExperience = 0;
            NetworkHealth = MaxHealth;
            NetworkStamina = MaxStamina;
            NetworkGuardDurability = MaxGuardDurability;
            IsGuardBroken = false;
            bool startInSafeZone = SafeZone.IsPointInAnySafeZone(transform.position);
            IsInSafeZone = startInSafeZone;
            // เริ่มต้นแบบเก็บดาบไว้กลางหลังเสมอ (โหมดสำรวจ/เขตปลอดภัย) ผู้เล่นกด [1] นอกเขตปลอดภัยเพื่อชักดาบ
            IsWeaponDrawn = false;
            NetworkAppearanceCode = CharacterProfileManager.GetActiveHeroAppearanceCode(CharacterIdentityId.Aurelia);
        }

        ApplyHealthState(forceNotify: true);
        UpdateBlockVfxVisual(IsBlocking && !IsDead);
        if (IsLocallyControlled)
        {
            FlushPendingEquippedVisuals();
            var localInv = GetComponent<InventoryManager>();
            if (localInv != null) localInv.RecomputeBonus();
        }
        RefreshEquippedVisualsFromNetwork(force: true);
        _animationDriver?.SyncWeaponDrawnImmediate(IsWeaponDrawn && !IsInSafeZone);
    }

    public override void Despawned(NetworkRunner runner, bool hasState)
    {
        if (IsLocallyControlled && PlayerSaveManager.Instance != null)
            PlayerSaveManager.Instance.SaveNow("OnNetworkDespawn");

        _isSpawned = false;
        All.Remove(this);
        InteractionManager.Unregister(this);
        if (Local == this) Local = null;
        StopAllCoroutines();
        _hitWindowRoutine = null;
        _respawnRoutine = null;
        CloseHitWindow();
        UpdateBlockVfxVisual(false);
        _lastHitSequenceByAttacker.Clear();
    }
}

