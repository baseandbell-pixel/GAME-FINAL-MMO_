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
public partial class PlayerCombat : NetworkBehaviour, IClassCombatHandler, IWorldInteractable
{
    // ---- IWorldInteractable (รองรับการกด [G] ค้าง 2.5 วินาทีเพื่อชุบชีวิตเพื่อนที่ล้มกลางไฟต์ในโหมด Co-op) ----
    public InteractionChannel Channel => InteractionChannel.NpcTalk;
    public int PriorityBias => -1; // สำคัญกว่าคุย NPC เพื่อไม่ให้หน้าต่างเควสต์มาแย่งจังหวะชุบเพื่อน
    public float InteractionRange => 3.5f;
    public Vector3 InteractionWorldPosition => transform.position;
    public bool RequiresHold => true;
    public float HoldDurationSeconds => 2.5f;

    public bool CanInteractNow(PlayerCombat rescuer)
    {
        if (!_isSpawned || !IsDead || rescuer == null || rescuer == this || !rescuer.IsSpawned || rescuer.IsDead)
            return false;

        // ชุบชีวิต [G] ได้เฉพาะเพื่อนร่วมปาร์ตี้เท่านั้น (ห้ามชุบศัตรูที่เพิ่งฆ่าในโหมด PvP!)
        return PartyManager.AreSamePartyAllies(rescuer, this);
    }

    public string GetPromptLabel(PlayerCombat rescuer)
    {
        return $"Hold [G] Revive {PartyManager.GetDisplayName(this)} (2.5s)";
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
            if (rescuer == null || rescuer.IsDead || !PartyManager.AreSamePartyAllies(rescuer, this)) return;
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
    // เพดานเลเวลสูงสุดของแพตช์ Endgame (Lv.80 Cap — Lv.1–30 คงเส้นเดิม + Lv.31–80 Soft-Cap ไม่ทำลายสมดุลผู้เล่นใหม่)
    public const int MaxLevel = 80;
    // เพดานค่า Stamina สูงสุดที่สมดุลสำหรับผู้เล่นสาย END + อุปกรณ์ End-Game
    public const float HardMaxStaminaCap = 320f;
    // เพดานโบนัสความเร็วเคลื่อนที่และโจมตีจากค่า AGI
    private const float MaxAgiMoveSpeedBonus = 2.40f;
    private const float MaxAgiAttackSpeedBonus = 0.45f;
    public const int StatPointsPerLevel = 3;
    // เพดานค่าเงินและค่าสเตตัสต่อช่องสูงสุดที่ระบบเซฟอนุญาต (ตรงกับ firestore.rules 100%)
    public const int MaxSafeGold = 200000000;
    public const int MaxSingleStatValue = 50;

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
    [Min(0.1f)] [SerializeField] private float dodgeDuration = 0.45f;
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
        _dodgeInvulnerableUntil = Mathf.Max(_dodgeInvulnerableUntil, Time.time + Mathf.Clamp(durationSeconds, 0.10f, 0.75f));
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
            float classMult = IsMageCaster ? 0.78f : 1.25f;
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
    public float TotalStaminaRegenRate => staminaRegenRate * (1f + (_isSpawned ? Mathf.Min(StatPointsEND, MaxSingleStatValue) * 0.04f : 0f));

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
    /// โบนัสความเร็วเคลื่อนที่จากค่า AGI (+0.10/แต้ม สูงสุด +2.40) รวมกับกางเกง/รองเท้าที่สวมใส่
    /// </summary>
    public float TotalMoveSpeedBonus => _isSpawned
        ? (Mathf.Min(MaxAgiMoveSpeedBonus, StatPointsAGI * 0.10f) + NetworkGearMoveSpeedBonus)
        : 0f;

    /// <summary>
    /// ตัวคูณความเร็วโจมตีจากค่า AGI (+1.5% ต่อแต้ม สูงสุด +45%) เพื่อให้อัพ AGI แล้วออกอาวุธไวขึ้นจริงทั้งแอนิเมชันและคูลดาวน์
    /// </summary>
    public float TotalAttackSpeedMultiplier => _isSpawned
        ? Mathf.Clamp(1f + Mathf.Min(MaxAgiAttackSpeedBonus, StatPointsAGI * 0.015f), 1f, 1.45f)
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
    public float MinAttackStaminaCost => IsMageCaster ? 14f : 18f;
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
        _ => 14f
    };

    public float EffectiveBlockDamageReduction => ComputeShieldMitigation(EquippedShieldTier);

    public string GuardTierDisplayName => EquippedShieldTier switch
    {
        0 => GameLocalization.T("T1 COMMON SHIELD", "โล่ระดับ 1 (ธรรมดา)"),
        1 => GameLocalization.T("T2 RARE SHIELD", "โล่ระดับ 2 (หายาก)"),
        2 => GameLocalization.T("T3 EPIC SHIELD", "โล่ระดับ 3 (มหากาพย์)"),
        3 => GameLocalization.T("T4 LEGENDARY SHIELD", "โล่ระดับ 4 (ตำนาน)"),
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
            if (isHeavy) return 26f;
            if (kind == PlayerAttackKind.RunAttack || kind == PlayerAttackKind.JumpAttack) return 18f;
            return comboStep >= 3 ? 22f : (comboStep == 2 ? 16f : 14f);
        }
        else
        {
            if (isHeavy) return 32f;
            if (kind == PlayerAttackKind.RunAttack || kind == PlayerAttackKind.JumpAttack) return 22f;
            return comboStep >= 3 ? 25f : (comboStep == 2 ? 20f : 18f);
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
        }

        ApplyHealthState(forceNotify: true);
        UpdateBlockVfxVisual(IsBlocking && !IsDead);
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

    // ------------------------------------------------------------------ EXP, Gold, Leveling, Scaled Stat Allocation & Persistence

    public int GetStatPointValue(PlayerStatType statType)
    {
        if (!_isSpawned) return 0;
        return statType switch
        {
            PlayerStatType.STR => StatPointsSTR,
            PlayerStatType.VIT => StatPointsVIT,
            PlayerStatType.END => StatPointsEND,
            PlayerStatType.AGI => StatPointsAGI,
            _ => 0
        };
    }

    public static int GetAttributeUpgradePointCost(int currentStatValue)
    {
        return currentStatValue >= 10 ? 2 : 1;
    }

    /// <summary>
    /// คำนวณแต้มสเตตัสสะสมทั้งหมดที่ใช้เพื่ออัปเกรดค่าสเตตัส 1 ช่องจาก 0 จนถึง statValue
    /// (ช่วง 0->10 ใช้ 1 แต้ม/ขั้น, ตั้งแต่ 10 ขึ้นไปใช้ 2 แต้ม/ขั้น ตรงกับ GetAttributeUpgradePointCost)
    /// </summary>
    public static int GetCumulativePointsForStatValue(int statValue)
    {
        int v = Mathf.Max(0, statValue);
        int tier1 = Mathf.Min(v, 10);
        int tier2 = Mathf.Max(0, v - 10);
        return tier1 + tier2 * 2;
    }

    public static int GetAttributeUpgradeGoldCost(int currentStatValue)
    {
        // ปรับสมดุลค่าทองอัป Stat ให้สมเหตุสมผลและไม่แย่งเงินตีบวก Blacksmith ช่วงกลาง-ปลายเกม
        if (currentStatValue < 5) return 0;
        if (currentStatValue < 10) return 45;
        if (currentStatValue < 15) return 120;
        return 220 + (currentStatValue - 15) * 40;
    }

    public void AddGold(int amount, string source = "Reward")
    {
        if (!_isSpawned || amount <= 0) return;
        if (Object.HasStateAuthority)
        {
            long nextGold = (long)NetworkGold + amount;
            NetworkGold = (int)Math.Min(MaxSafeGold, Math.Max(0L, nextGold));
            ProgressionChanged?.Invoke();
            if (IsLocallyControlled) CombatHud.NotifyGoldGained(amount, source);
            PlayerSaveManager.RequestAutoSave($"AddGold_{source}");
            Debug.Log($"[PlayerCombat] +{amount} Gold from {source} (total={NetworkGold}).");
        }
        else if (IsLocallyControlled)
        {
            string safeSource = string.IsNullOrEmpty(source) ? "World" : (source.Length > 32 ? source.Substring(0, 32) : source);
            RPC_AddGold(amount, safeSource);
        }
    }

    [Rpc(RpcSources.InputAuthority, RpcTargets.StateAuthority)]
    public void RPC_AddGold(int amount, NetworkString<_32> source)
    {
        if (!Object.HasStateAuthority || amount <= 0) return;
        int clamped = Mathf.Min(amount, MaxSafeGold);
        AddGold(clamped, source.ToString());
    }

    public bool TrySpendGold(int amount)
    {
        if (!_isSpawned || amount < 0) return false;
        if (amount == 0) return true;
        if (NetworkGold < amount) return false;

        if (Object.HasStateAuthority)
        {
            NetworkGold = Mathf.Max(0, NetworkGold - amount);
            ProgressionChanged?.Invoke();
            PlayerSaveManager.RequestAutoSave("SpendGold");
            return true;
        }
        if (IsLocallyControlled)
        {
            RPC_SpendGold(amount);
            return true;
        }
        return false;
    }

    [Rpc(RpcSources.InputAuthority, RpcTargets.StateAuthority)]
    public void RPC_SpendGold(int amount)
    {
        if (!Object.HasStateAuthority || amount <= 0 || NetworkGold < amount) return;
        NetworkGold = Mathf.Max(0, NetworkGold - amount);
        ProgressionChanged?.Invoke();
        PlayerSaveManager.RequestAutoSave("SpendGold");
    }

    /// <summary>Awards EXP and automatically processes Level-Ups (+3 Stat Points per level).</summary>
    public void AddExperience(int amount)
    {
        if (!_isSpawned || amount <= 0) return;
        if (Object.HasStateAuthority)
        {
            ApplyExperienceAuthority(amount);
        }
        else if (IsLocallyControlled)
        {
            RPC_AddExperience(amount);
        }
    }

    [Rpc(RpcSources.InputAuthority, RpcTargets.StateAuthority)]
    public void RPC_AddExperience(int amount)
    {
        if (!Object.HasStateAuthority || amount <= 0) return;
        ApplyExperienceAuthority(amount);
    }

    /// <summary>
    /// คำนวณ EXP และการอัปเลเวลฝั่ง State Authority โดยล็อกเพดานสูงสุดที่ MaxLevel = 30
    /// เมื่อถึง Lv.30 จะหยุดสะสม EXP ทันที (NetworkExperience = 0) เพื่อแสดงสถานะ MAX
    /// </summary>
    private void ApplyExperienceAuthority(int amount)
    {
        int currentLvl = Mathf.Clamp(NetworkLevel, 1, MaxLevel);
        if (currentLvl >= MaxLevel)
        {
            // ถึงเพดาน Lv.30 แล้ว: คงเลเวลไว้ที่ 30 และล้าง EXP ส่วนเกินให้เป็น 0
            NetworkLevel = MaxLevel;
            NetworkExperience = 0;
            ProgressionChanged?.Invoke();
            return;
        }

        int exp = Mathf.Max(0, NetworkExperience) + amount;
        int lvl = currentLvl;
        int pointsGained = 0;

        while (lvl < MaxLevel && exp >= GetExpRequiredForNextLevel(lvl))
        {
            exp -= GetExpRequiredForNextLevel(lvl);
            lvl++;
            pointsGained += StatPointsPerLevel;
        }

        if (lvl >= MaxLevel)
        {
            lvl = MaxLevel;
            exp = 0;
        }

        bool leveledUp = lvl > NetworkLevel;
        NetworkExperience = exp;
        if (leveledUp)
        {
            NetworkLevel = lvl;
            NetworkUnspentStatPoints += pointsGained;
            NetworkHealth = MaxHealth;
            NetworkStamina = MaxStamina;
            Debug.Log($"[PlayerCombat] LEVEL UP! {name} reached Level {NetworkLevel}{(NetworkLevel >= MaxLevel ? " (MAX)" : "")} (+{pointsGained} Stat Points, total unspent={NetworkUnspentStatPoints}).");
        }
        ProgressionChanged?.Invoke();
        PlayerSaveManager.RequestAutoSave(leveledUp ? "LevelUp" : "AddExperience");
    }

    /// <summary>Allocates Stat Points + scaled Gold cost into STR, VIT, END, or AGI.</summary>
    public bool AllocateStatPoint(PlayerStatType statType)
    {
        if (!_isSpawned) return false;
        int curVal = GetStatPointValue(statType);
        int ptCost = GetAttributeUpgradePointCost(curVal);
        int goldCost = GetAttributeUpgradeGoldCost(curVal);
        if (NetworkUnspentStatPoints < ptCost || NetworkGold < goldCost) return false;

        if (Object.HasStateAuthority)
        {
            return ApplyAllocateStatAuthority(statType);
        }
        if (IsLocallyControlled)
        {
            RPC_AllocateStatPoint((int)statType);
            return true;
        }
        return false;
    }

    [Rpc(RpcSources.InputAuthority, RpcTargets.StateAuthority)]
    public void RPC_AllocateStatPoint(int statTypeInt)
    {
        if (!Object.HasStateAuthority) return;
        ApplyAllocateStatAuthority((PlayerStatType)statTypeInt);
    }

    private bool ApplyAllocateStatAuthority(PlayerStatType statType)
    {
        int curVal = GetStatPointValue(statType);
        int ptCost = GetAttributeUpgradePointCost(curVal);
        int goldCost = GetAttributeUpgradeGoldCost(curVal);

        if (NetworkUnspentStatPoints < ptCost || NetworkGold < goldCost) return false;

        int prevMaxHp = MaxHealth;
        float prevMaxSta = MaxStamina;

        NetworkUnspentStatPoints -= ptCost;
        NetworkGold -= goldCost;

        switch (statType)
        {
            case PlayerStatType.STR: StatPointsSTR++; break;
            case PlayerStatType.VIT: StatPointsVIT++; break;
            case PlayerStatType.END: StatPointsEND++; break;
            case PlayerStatType.AGI: StatPointsAGI++; break;
            default:
                NetworkUnspentStatPoints += ptCost;
                NetworkGold += goldCost;
                return false;
        }

        int hpDelta = MaxHealth - prevMaxHp;
        if (hpDelta > 0 && !IsDead) NetworkHealth = Mathf.Min(MaxHealth, NetworkHealth + hpDelta);

        float staDelta = MaxStamina - prevMaxSta;
        if (staDelta > 0f && !IsDead) NetworkStamina = Mathf.Min(MaxStamina, NetworkStamina + staDelta);

        Debug.Log($"[PlayerCombat] Allocated +1 {statType} (cost {ptCost}pt + {goldCost}g). STR={StatPointsSTR}, VIT={StatPointsVIT}, END={StatPointsEND}, AGI={StatPointsAGI}.");
        ProgressionChanged?.Invoke();
        PlayerSaveManager.RequestAutoSave($"Allocate_{statType}");
        return true;
    }

    /// <summary>
    /// ส่งออกข้อมูลตัวละครลงไฟล์เซฟ โดยควบคุมเลเวลไม่เกิน MaxLevel (30) และ Stamina ไม่เกินเพดาน 150
    /// </summary>
    public void ExportSaveData(PlayerSaveData data)
    {
        if (data == null || !_isSpawned) return;
        int clampedLvl = Mathf.Clamp(NetworkLevel, 1, MaxLevel);
        data.level = clampedLvl;
        data.experience = clampedLvl >= MaxLevel ? 0 : Mathf.Max(0, NetworkExperience);
        data.unspentStatPoints = Mathf.Max(0, NetworkUnspentStatPoints);
        data.statSTR = StatPointsSTR;
        data.statVIT = StatPointsVIT;
        data.statEND = StatPointsEND;
        data.statAGI = StatPointsAGI;
        data.gold = Mathf.Max(0, NetworkGold);
        data.currentHealth = Mathf.Clamp(NetworkHealth, 0, MaxHealth);
        data.currentStamina = Mathf.Clamp(NetworkStamina, 0f, MaxStamina);
    }

    /// <summary>
    /// นำข้อมูลจากไฟล์เซฟกลับมาใช้ โดยบังคับ Clamp เลเวลไม่เกิน MaxLevel = 30, ตรวจสอบงบแต้มสเตตัสไม่เกินแต้มจริงของเลเวลนั้น,
    /// และจำกัดเพดาน Gold / HP / Stamina เพื่อป้องกันการแก้ไขไฟล์เซฟโกงค่า
    /// </summary>
    public void ApplySaveData(PlayerSaveData data)
    {
        if (data == null || !_isSpawned) return;
        if (!Object.HasStateAuthority) return;

        int clampedLvl = Mathf.Clamp(data.level, 1, MaxLevel);
        int maxEarnedPoints = Mathf.Max(0, clampedLvl - 1) * StatPointsPerLevel;

        int str = Mathf.Clamp(data.statSTR, 0, MaxSingleStatValue);
        int vit = Mathf.Clamp(data.statVIT, 0, MaxSingleStatValue);
        int end = Mathf.Clamp(data.statEND, 0, MaxSingleStatValue);
        int agi = Mathf.Clamp(data.statAGI, 0, MaxSingleStatValue);

        int spent = GetCumulativePointsForStatValue(str)
                  + GetCumulativePointsForStatValue(vit)
                  + GetCumulativePointsForStatValue(end)
                  + GetCumulativePointsForStatValue(agi);

        if (spent > maxEarnedPoints)
        {
            int rawSpent = spent;
            while (spent > maxEarnedPoints && (str > 0 || vit > 0 || end > 0 || agi > 0))
            {
                if (str >= vit && str >= end && str >= agi) str--;
                else if (vit >= str && vit >= end && vit >= agi) vit--;
                else if (end >= str && end >= vit && end >= agi) end--;
                else agi--;

                spent = GetCumulativePointsForStatValue(str)
                      + GetCumulativePointsForStatValue(vit)
                      + GetCumulativePointsForStatValue(end)
                      + GetCumulativePointsForStatValue(agi);
            }
            Debug.LogWarning($"[PlayerCombat] Save stat budget sanitized for Lv.{clampedLvl} (spent {rawSpent} > max {maxEarnedPoints}) -> STR={str}, VIT={vit}, END={end}, AGI={agi} (spent={spent}).");
        }

        int remainingBudget = Mathf.Max(0, maxEarnedPoints - spent);
        int clampedUnspent = Mathf.Clamp(data.unspentStatPoints, 0, remainingBudget);
        if (data.unspentStatPoints > remainingBudget)
        {
            Debug.LogWarning($"[PlayerCombat] Save unspentStatPoints sanitized for Lv.{clampedLvl}: {data.unspentStatPoints} -> {clampedUnspent}.");
        }

        NetworkLevel = clampedLvl;
        NetworkExperience = clampedLvl >= MaxLevel
            ? 0
            : Mathf.Clamp(data.experience, 0, Mathf.Max(0, GetExpRequiredForNextLevel(clampedLvl) - 1));
        NetworkUnspentStatPoints = clampedUnspent;
        StatPointsSTR = str;
        StatPointsVIT = vit;
        StatPointsEND = end;
        StatPointsAGI = agi;
        NetworkGold = Mathf.Clamp(data.gold, 0, MaxSafeGold);
        NetworkHealth = Mathf.Clamp(NetworkHealth, 1, MaxHealth);
        NetworkStamina = Mathf.Clamp(NetworkStamina, 1f, MaxStamina);
        ProgressionChanged?.Invoke();
    }

    /// <summary>
    /// กำหนดค่า HP และ Stamina จากไฟล์เซฟหลังสวมใส่อุปกรณ์ครบแล้ว โดย Clamp ตาม MaxHealth และ MaxStamina (<= 150) ใหม่เสมอ
    /// </summary>
    public void ApplySaveHealthAndStamina(int savedHp, float savedStamina)
    {
        if (!_isSpawned || !Object.HasStateAuthority) return;
        NetworkHealth = savedHp > 0 ? Mathf.Clamp(savedHp, 1, MaxHealth) : MaxHealth;
        NetworkStamina = savedStamina > 0f ? Mathf.Clamp(savedStamina, 1f, MaxStamina) : MaxStamina;
        HealthChanged?.Invoke(NetworkHealth, MaxHealth);
        StaminaChanged?.Invoke(NetworkStamina, MaxStamina);
    }

    /// <summary>Syncs total equipped gear bonuses (Sword + Shield + Armor + Pants) and Shield Tier over Photon Fusion.</summary>
    public void ApplyEquipmentBonuses(int dmgBonus, int maxHpBonus, int maxStaBonus, int defBonus, float moveSpeedBonus, float critBonus, int shieldTier = -1, int shieldEnhancement = 0)
    {
        if (!_isSpawned) return;
        if (Object.HasStateAuthority)
        {
            SetEquipmentBonusesAuthority(dmgBonus, maxHpBonus, maxStaBonus, defBonus, moveSpeedBonus, critBonus, shieldTier, shieldEnhancement);
        }
        else if (IsLocallyControlled)
        {
            RPC_SyncEquipmentBonuses(dmgBonus, maxHpBonus, maxStaBonus, defBonus, moveSpeedBonus, critBonus, shieldTier, shieldEnhancement);
        }
    }

    [Rpc(RpcSources.InputAuthority, RpcTargets.StateAuthority)]
    public void RPC_SyncEquipmentBonuses(int dmgBonus, int maxHpBonus, int maxStaBonus, int defBonus, float moveSpeedBonus, float critBonus, int shieldTier, int shieldEnhancement)
    {
        if (!Object.HasStateAuthority) return;
        SetEquipmentBonusesAuthority(dmgBonus, maxHpBonus, maxStaBonus, defBonus, moveSpeedBonus, critBonus, shieldTier, shieldEnhancement);
    }

    private void SetEquipmentBonusesAuthority(int dmgBonus, int maxHpBonus, int maxStaBonus, int defBonus, float moveSpeedBonus, float critBonus, int shieldTier, int shieldEnhancement)
    {
        int prevMaxHp = MaxHealth;
        float prevMaxSta = MaxStamina;
        float prevMaxGuard = MaxGuardDurability;

        // บีบเพดานโบนัสอุปกรณ์ฝั่ง State Authority (ขยายรองรับ Mythic + Set Bonus + Awakening +15)
        NetworkGearDamageBonus = Mathf.Clamp(dmgBonus, 0, 450);
        NetworkGearMaxHealthBonus = Mathf.Clamp(maxHpBonus, 0, 3000);
        NetworkGearMaxStaminaBonus = Mathf.Clamp(maxStaBonus, 0, 180);
        NetworkGearDefenseBonus = Mathf.Clamp(defBonus, 0, 450);
        NetworkGearMoveSpeedBonus = Mathf.Clamp(moveSpeedBonus, 0f, 5f);
        NetworkGearCritBonus = Mathf.Clamp(critBonus, 0f, 1f);
        NetworkShieldTier = Mathf.Clamp(shieldTier, -1, 4);
        NetworkShieldEnhancement = Mathf.Clamp(shieldEnhancement, 0, EnhancementSystem.MaxEnhancementLevel);

        float guardDiff = MaxGuardDurability - prevMaxGuard;
        if (guardDiff > 0f && !IsDead && !IsGuardBroken)
            NetworkGuardDurability = Mathf.Min(MaxGuardDurability, NetworkGuardDurability + guardDiff);
        else if (NetworkGuardDurability > MaxGuardDurability)
            NetworkGuardDurability = MaxGuardDurability;

        int hpDiff = MaxHealth - prevMaxHp;
        if (hpDiff > 0 && !IsDead)
            NetworkHealth = Mathf.Min(MaxHealth, NetworkHealth + hpDiff);
        else if (NetworkHealth > MaxHealth)
            NetworkHealth = MaxHealth;

        float staDiff = MaxStamina - prevMaxSta;
        if (staDiff > 0f && !IsDead)
            NetworkStamina = Mathf.Min(MaxStamina, NetworkStamina + staDiff);
        else if (NetworkStamina > MaxStamina)
            NetworkStamina = MaxStamina;

        ProgressionChanged?.Invoke();
    }

    private void OnProgressionNetChanged()
    {
        if (!_isSpawned) return;
        ProgressionChanged?.Invoke();
        HealthChanged?.Invoke(NetworkHealth, MaxHealth);
        StaminaChanged?.Invoke(NetworkStamina, MaxStamina);
    }

    // ------------------------------------------------------------------ 1. local input & stamina tick

    // แฟล็กแจ้งผู้ฟัง (เช่น YeenVFXAutoIntegrator) ว่าการเพิ่ม HP รอบนี้มาจากการพักฟื้นอัตโนมัติใน SafeZone ไม่ใช่การดื่มยาเลือด
    public bool IsSafeZoneRegenTick { get; private set; }
    private float _safeZoneHpRegenCarry;

    public bool IsLocallyControlled =>
        Object != null && Object.IsValid &&
        (Object.HasInputAuthority || (Runner != null && Runner.GameMode == GameMode.Shared && Object.HasStateAuthority));

    public override void FixedUpdateNetwork()
    {
        if (!_isSpawned || !Object.HasStateAuthority) return;
        bool inSafe = SafeZone.IsPointInAnySafeZone(transform.position);
        IsInSafeZone = inSafe;

        // ระบบนับถอยหลัง 5 วินาทีเมื่อกดปิดโหมด PvP (ใช้ CurrentSyncedTime ให้ซิงก์ตรงกันทุกเครื่อง!)
        if (IsPvpFlagged && PvpDisableReadyAt > 0.1f && CurrentSyncedTime >= PvpDisableReadyAt)
        {
            IsPvpFlagged = false;
            PvpDisableReadyAt = 0f;
            if (IsLocallyControlled)
                PlayerStatusHud.Instance?.ShowToast(
                    GameLocalization.T("PvP Mode DISABLED (Safe from Players)", "ปิดโหมด PvP แล้ว (ปลอดภัยจากการโจมตีของผู้เล่น)"),
                    UITheme.JadeAccent, 2.8f);
        }

        // เมื่อเดินเข้าสู่เขตปลอดภัย (Comfort Zone) ให้เก็บดาบและปิดสถานะต่อสู้อัตโนมัติทันที
        if (inSafe && (IsWeaponDrawn || IsBlocking))
        {
            SetAuthorityWeaponDrawn(false);
        }

        // ฟื้นฟู HP อัตโนมัติอย่างนุ่มนวลขณะพักอยู่ในเขตปลอดภัย (SafeZone Sanctuary Regen: +15% MaxHP/วิ)
        if (inSafe && !IsDead && NetworkHealth < MaxHealth)
        {
            float healPerSec = Mathf.Max(10f, MaxHealth * 0.15f);
            _safeZoneHpRegenCarry += healPerSec * Runner.DeltaTime;
            int wholeHeal = Mathf.FloorToInt(_safeZoneHpRegenCarry);
            if (wholeHeal > 0)
            {
                _safeZoneHpRegenCarry -= wholeHeal;
                IsSafeZoneRegenTick = true;
                try
                {
                    NetworkHealth = Mathf.Min(MaxHealth, NetworkHealth + wholeHeal);
                    HealthChanged?.Invoke(NetworkHealth, MaxHealth);
                }
                finally
                {
                    IsSafeZoneRegenTick = false;
                }
            }
        }
        else
        {
            _safeZoneHpRegenCarry = 0f;
        }

        TickStaminaRegen(Runner.DeltaTime);
        TickGuardDurabilityRegen(Runner.DeltaTime);
    }

    private void Update()
    {
        if (_blockVfxRoot != null && _blockVfxRoot.activeSelf)
        {
            bool parryFlash = Time.time < _parryFlashUntil;
            if (_blockDome != null)
            {
                float s = parryFlash ? 1.22f : (1f + Mathf.Sin(Time.time * 6f) * 0.035f);
                _blockDome.localScale = new Vector3(1.35f * s, 1.65f * s, 1.15f * s);
                if (_blockDomeRenderer == null) _blockDomeRenderer = _blockDome.GetComponent<Renderer>();
                if (_blockDomeRenderer != null)
                {
                    _blockDomeMpb ??= new MaterialPropertyBlock();
                    Color shieldColor = parryFlash
                        ? new Color(1.0f, 0.92f, 0.35f, 0.55f)
                        : (IsInParryWindow ? new Color(0.32f, 0.98f, 1.0f, 0.34f) : new Color(0.18f, 0.72f, 1.0f, 0.24f));
                    _blockDomeMpb.SetColor("_BaseColor", shieldColor);
                    _blockDomeMpb.SetColor("_Color", shieldColor);
                    _blockDomeRenderer.SetPropertyBlock(_blockDomeMpb);
                }
            }
            if (_blockRing != null)
            {
                float r = parryFlash ? 2.25f : (1.65f + Mathf.Sin(Time.time * 4.5f) * 0.08f);
                _blockRing.localScale = new Vector3(r, 0.02f, r);
            }
        }

        if (!_isSpawned) return;

        if (Object.HasStateAuthority)
        {
            int curBuff = Time.time < _attackBuffUntil ? _attackBuffBonus : 0;
            if (NetworkAttackBuffBonus != curBuff) NetworkAttackBuffBonus = curBuff;
            bool parryReady = Time.time <= _parryCounterReadyUntil;
            if ((bool)NetworkParryCounterReady != parryReady) NetworkParryCounterReady = parryReady;
        }

        if (Object.HasStateAuthority && IsHitWindowOpen && !IsDead)
        {
            PollActiveWeaponHits();
        }

        if (!IsLocallyControlled) return;

        if (IsDead)
        {
            _bufferedUntil = -1f;
            _attackActionLockUntil = -100f;
            SetBlockingInput(false);
            return;
        }

        // ตรวจจับปุ่ม [1] สำหรับชักดาบ / เก็บดาบด้วยตนเองนอกเขตปลอดภัย
        if (PollWeaponTogglePressed())
        {
            TryToggleWeaponDraw();
        }

        if (PollDodgePressed())
        {
            TryRequestDodge();
        }

        bool inSafeNow = IsInSafeZone || SafeZone.IsPointInAnySafeZone(transform.position);
        if (inSafeNow && IsAttackLocked)
            _attackActionLockUntil = -100f;

        if (Application.isFocused && Time.time >= _overrideBlockUntil)
        {
            bool blockPressedNow = PollBlockJustPressed();
            if (blockPressedNow && !inSafeNow && !IsWeaponDrawn && IsMageCaster && !IsAttackLocked)
                TrySetWeaponDrawn(true);
            // กด [F] ตั้งการ์ดใช้ระบบความคงทนโล่ตาม Tier (Where Winds Meet) — ไม่ใช้ Stamina และไม่ถูกบล็อกเมื่อ Stamina หมด!
            bool hasGuardIntegrity = !IsGuardBrokenNow && CurrentGuardDurability > 0.5f;
            bool wantBlock = !IsDodging && !IsSkillCasting && !IsAttackLocked &&
                             !inSafeNow && (IsWeaponDrawn || IsMageCaster) && hasGuardIntegrity && PollBlockHeld();
            if (blockPressedNow && !inSafeNow && !IsWeaponDrawn && !IsMageCaster)
            {
                NotifyWeaponMustBeDrawn();
            }
            else if (blockPressedNow && !inSafeNow && IsGuardBrokenNow)
            {
                FloatingDamagePopup.SpawnWarning(
                    transform.position + Vector3.up * 2.15f,
                    GameLocalization.T("GUARD RECOVERING!", "โล่กำลังฟื้นความคงทน!"),
                    new Color(1f, 0.52f, 0.24f, 1f));
            }
            SetBlockingInput(wantBlock);
        }

        // ระบบจับจังหวะคอมโบแบบ Action-RPG (Precision Rhythm Window):
        //   - รับบัฟเฟอร์เฉพาะช่วง 0.16 วินาทีท้ายท่า หรือเมื่อจบอนิเมชันแล้ว (กดรัวมั่วตั้งแต่ต้นท่าจะไม่ต่อให้!)
        //   - ตรวจ Stamina จริง + สถานะ Exhausted ไม่ให้สแปมตีตอน Stamina หมด
        const float rhythmBufferWindow = 0.16f;
        if (PollAttackPressed())
        {
            if (inSafeNow)
            {
                NotifySafeZoneWeaponsDisabled();
            }
            else if (!IsWeaponDrawn && !IsMageCaster)
            {
                NotifyWeaponMustBeDrawn();
            }
            else if (IsExhausted || (!GmInfiniteStamina && CurrentStamina + 0.01f < MinAttackStaminaCost))
            {
                NotifyExhaustedStamina();
            }
            else if (Time.time >= _nextLocalAttackTime - rhythmBufferWindow)
            {
                if (!IsWeaponDrawn && IsMageCaster) TrySetWeaponDrawn(true);
                _bufferedUntil = Time.time + rhythmBufferWindow;
                _bufferedHeavy = false;
            }
        }
        else if (PollHeavyAttackPressed())
        {
            if (inSafeNow)
            {
                NotifySafeZoneWeaponsDisabled();
            }
            else if (!IsWeaponDrawn && !IsMageCaster)
            {
                NotifyWeaponMustBeDrawn();
            }
            else if (IsExhausted || (!GmInfiniteStamina && CurrentStamina + 0.01f < GetAttackStaminaCost(PlayerAttackKind.HeavyCombo, 1)))
            {
                NotifyExhaustedStamina();
            }
            else if (Time.time >= _nextLocalAttackTime - rhythmBufferWindow)
            {
                if (!IsWeaponDrawn && IsMageCaster) TrySetWeaponDrawn(true);
                _bufferedUntil = Time.time + rhythmBufferWindow;
                _bufferedHeavy = true;
            }
        }

        if (_bufferedUntil >= Time.time && Time.time >= _nextLocalAttackTime && !IsDodging && !IsSkillCasting && !IsAttackLocked)
        {
            _bufferedUntil = -1f;
            if (CanAttack)
            {
                if (_localBlockingSent) SetBlockingInput(false);
                if (_bufferedHeavy)
                    TryRequestAttackKind(ResolveContextualHeavyAttackKind());
                else
                    TryRequestAttack();
            }
        }
    }

    private void TickStaminaRegen(float dt)
    {
        if (IsDead) return;

        // ภายในเขตปลอดภัย (SafeZone): วิ่ง/กระโดด/กลิ้งหลบฟรี 100% — ล้างอาการหอบและคง Stamina เต็มทันที
        if (IsInSafeZoneNow)
        {
            IsStaminaExhausted = false;
            _sprintExhaustedCooldown = false;
            float safeCap = MaxStamina;
            if (NetworkStamina < safeCap)
                NetworkStamina = Mathf.Min(safeCap, NetworkStamina + Mathf.Max(45f, TotalStaminaRegenRate * 2.5f) * dt);
            return;
        }

        bool sprinting = _capsule != null && _capsule.NetworkSprinting;
        bool freeSprint = IsFreeExplorationSprintActive;
        // หยุดการฟื้น Stamina เฉพาะระหว่างออกท่าโจมตี/ร่ายสกิล/กลิ้ง/วิ่งสู้จริง (การกด [F] บล็อกไม่กินและไม่แช่ Stamina!)
        if ((sprinting && !freeSprint) || IsDodging || IsHitWindowOpen || IsAttackLocked || IsSkillCasting) return;
        // สำคัญ: ห้ามข้าม staminaRegenDelay แม้จะอยู่นอกการต่อสู้ (กันบั๊กตีหุ่นซ้อมหรือมอนก่อน Aggro แล้ว Stamina เด้งกลับในเฟรมถัดไป!)
        if (Time.time < _nextStaminaRegenTime) return;

        float cap = MaxStamina;
        if (NetworkStamina < cap)
        {
            // หากติดหอบ (Exhausted) ฟื้นตัวช้าลงเล็กน้อยในจังหวะพักหายใจ ก่อนปลดล็อกเมื่อฟื้นถึง 30%
            float regenRate = IsStaminaExhausted ? (TotalStaminaRegenRate * 0.85f) : TotalStaminaRegenRate;
            NetworkStamina = Mathf.Min(cap, NetworkStamina + regenRate * dt);
            float recoverThreshold = Mathf.Max(24f, cap * 0.30f);
            if (IsStaminaExhausted && NetworkStamina >= recoverThreshold)
            {
                IsStaminaExhausted = false;
                _sprintExhaustedCooldown = false;
            }
            else if (!IsStaminaExhausted && _sprintExhaustedCooldown && NetworkStamina >= 18f)
            {
                _sprintExhaustedCooldown = false;
            }
        }
        else if (IsStaminaExhausted)
        {
            IsStaminaExhausted = false;
            _sprintExhaustedCooldown = false;
        }
    }

    /// <summary>
    /// ฟื้นฟูความคงทนโล่ (Where Winds Meet Guard Durability) เมื่อลดการ์ด [F] ลงแล้วครบเวลาหน่วง
    /// เมื่อโล่แตก (IsGuardBroken) จะต้องฟื้นความคงทนถึง 35% ก่อนจึงจะยกบล็อกใหม่ได้
    /// </summary>
    private void TickGuardDurabilityRegen(float dt)
    {
        if (IsDead) return;
        float cap = MaxGuardDurability;

        if (IsInSafeZoneNow)
        {
            IsGuardBroken = false;
            if (NetworkGuardDurability < cap)
                NetworkGuardDurability = cap;
            return;
        }

        if (IsBlocking) return;
        if (Time.time < _nextGuardRegenTime) return;

        if (NetworkGuardDurability < cap)
        {
            float rate = GuardRegenRate * (IsGuardBroken ? 0.85f : 1f);
            NetworkGuardDurability = Mathf.Min(cap, NetworkGuardDurability + rate * dt);
            if (IsGuardBroken && NetworkGuardDurability >= cap * 0.35f)
            {
                IsGuardBroken = false;
            }
        }
        else if (IsGuardBroken)
        {
            IsGuardBroken = false;
        }
    }

    public bool ConsumeSprintStamina(float dt)
    {
        if (!_isSpawned || IsDead) return false;

        if (GmInfiniteStamina)
        {
            _sprintExhaustedCooldown = false;
            if (Object.HasStateAuthority) NetworkStamina = MaxStamina;
            return true;
        }

        // วิ่ง Sprint ฟรีเมื่ออยู่ใน SafeZone หรืออยู่นอกการต่อสู้ (Out-of-Combat) เพื่อสำรวจแผนที่ FinalTestv1 ได้ไม่เหนื่อย
        if (IsFreeExplorationSprintActive)
        {
            _sprintExhaustedCooldown = false;
            return true;
        }

        if (_sprintExhaustedCooldown || NetworkStamina <= 0f)
        {
            _sprintExhaustedCooldown = true;
            return false;
        }

        if (Object.HasStateAuthority)
        {
            float cost = sprintStaminaPerSecond * dt;
            NetworkStamina = Mathf.Max(0f, NetworkStamina - cost);
            _nextStaminaRegenTime = Time.time + staminaRegenDelay;
            if (NetworkStamina <= 0.01f)
            {
                NetworkStamina = 0f;
                _sprintExhaustedCooldown = true;
                return false;
            }
        }
        return NetworkStamina > 0f;
    }

    private bool TryConsumeAuthorityStamina(float cost, bool requireFullCost = true)
    {
        if (!Object.HasStateAuthority) return false;
        if (GmInfiniteStamina)
        {
            NetworkStamina = MaxStamina;
            IsStaminaExhausted = false;
            _sprintExhaustedCooldown = false;
            return true;
        }
        if (IsStaminaExhausted || NetworkStamina <= 0.01f) return false;
        if (requireFullCost && NetworkStamina + 0.01f < cost) return false;

        NetworkStamina = Mathf.Max(0f, NetworkStamina - cost);
        // หลังใช้ Stamina ทุกครั้งต้องรอหน่วงเวลาฟื้นฟูจริง; หากหมดเกลี้ยงจะติดสถานะ Exhausted (หอบ 2.0 วิ + ต้องฟื้นถึง 30%)!
        if (NetworkStamina <= 0.5f)
        {
            NetworkStamina = 0f;
            IsStaminaExhausted = true;
            _sprintExhaustedCooldown = true;
            _nextStaminaRegenTime = Time.time + 2.0f;
            if (IsLocallyControlled) NotifyExhaustedStamina();
        }
        else
        {
            _nextStaminaRegenTime = Time.time + Mathf.Max(1.30f, staminaRegenDelay);
        }
        return true;
    }

    public bool TryConsumeStaminaForSkill(float cost)
    {
        if (!_isSpawned || !Object.HasStateAuthority || IsDead) return false;
        if (GmInfiniteStamina)
        {
            NetworkStamina = MaxStamina;
            IsStaminaExhausted = false;
            _sprintExhaustedCooldown = false;
            return true;
        }
        if (cost <= 0f) return true;
        if (IsStaminaExhausted || NetworkStamina + 0.01f < cost) return false;
        return TryConsumeAuthorityStamina(cost, requireFullCost: true);
    }

    public void MarkCombatActivity()
    {
        _lastCombatActivityTime = Time.time;
    }

    public void TriggerLocalHitFeedback(float hitStopDur, float shakeAmp, float shakeDur)
    {
        TriggerLocalDirectionalHitFeedback(Vector3.zero, hitStopDur, shakeAmp, shakeDur, 0f);
    }

    public void TriggerLocalDirectionalHitFeedback(Vector3 worldImpulseDir, float hitStopDur, float shakeAmp, float shakeDur, float fovPunchDegrees = 0f)
    {
        if (!IsLocallyControlled) return;
        if (enableCombatHitStop && hitStopDur > 0f)
            _animationDriver?.TriggerHitStop(hitStopDur, 0.06f);
        if (enableCameraShake && shakeAmp > 0f)
            PlayerFollowCamera.ShakeActiveDirectional(worldImpulseDir, shakeAmp, shakeDur, fovPunchDegrees);
    }

    public void SetStamina(float value)
    {
        if (!_isSpawned || !Object.HasStateAuthority) return;
        NetworkStamina = Mathf.Clamp(value, 0f, MaxStamina);
        if (NetworkStamina <= 0.5f)
        {
            IsStaminaExhausted = true;
            _sprintExhaustedCooldown = true;
            _nextStaminaRegenTime = Time.time + 2.0f;
        }
        else if (NetworkStamina >= Mathf.Max(24f, MaxStamina * 0.30f))
        {
            IsStaminaExhausted = false;
            _sprintExhaustedCooldown = false;
        }
    }

    public void RestoreStamina(float amount)
    {
        if (!_isSpawned || !Object.HasStateAuthority || IsDead || amount <= 0f) return;
        float before = NetworkStamina;
        NetworkStamina = Mathf.Min(MaxStamina, NetworkStamina + amount);
        IsStaminaExhausted = false;
        _sprintExhaustedCooldown = false;
        Debug.Log($"[PlayerCombat] Restored {NetworkStamina - before:0} Stamina ({before:0} -> {NetworkStamina:0}/{MaxStamina:0}).");
    }

    public void ApplyAttackBuff(int bonusDamage, float durationSeconds)
    {
        if (bonusDamage <= 0 || durationSeconds <= 0f) return;
        _attackBuffBonus = Mathf.Clamp(bonusDamage, 1, 35);
        _attackBuffUntil = Time.time + Mathf.Clamp(durationSeconds, 1f, 300f);
        if (_isSpawned && Object.HasStateAuthority)
            NetworkAttackBuffBonus = _attackBuffBonus;
        ProgressionChanged?.Invoke();
        GameDebug.Log($"[PlayerCombat] Applied +{_attackBuffBonus} Attack Buff for {durationSeconds:0}s.");
    }

    /// <summary>
    /// ตรวจจับการกดปุ่มโจมตีปกติ (คลิกซ้าย Mouse Left Button)
    /// </summary>
    private static bool PollAttackPressed()
    {
        if (!Application.isFocused || GameplayInput.IsBlocked) return false;

        var mouse = Mouse.current;
        if (mouse == null || !mouse.leftButton.wasPressedThisFrame) return false;

        if (EventSystem.current != null && EventSystem.current.IsPointerOverGameObject()) return false;

        return true;
    }

    /// <summary>
    /// ตรวจจับการกดปุ่มโจมตีหนัก (ปุ่ม R) เพื่อสั่งท่า Heavy Slash / Run Heavy / Jump Heavy
    /// </summary>
    private static bool PollHeavyAttackPressed()
    {
        if (!Application.isFocused || GameplayInput.IsBlocked) return false;

        var kb = Keyboard.current;
        if (kb == null || !kb.rKey.wasPressedThisFrame) return false;

        if (EventSystem.current != null && EventSystem.current.IsPointerOverGameObject()) return false;

        return true;
    }

    // ปุ่มควบคุมมาตรฐานของระบบต่อสู้ (Block/Parry = F เท่านั้น ตัด Alt ออก, Dodge = Left Ctrl เพื่อไม่ชนกับ Spacebar กระโดด)
    public const Key BlockParryKey = Key.F;
    public const Key DodgeKey = Key.LeftCtrl;

    /// <summary>
    /// ตรวจจับการกดค้างปุ่มตั้งการ์ด/ปัดป้อง (ปุ่ม F เท่านั้น — ตัด LeftAlt / RightAlt และปุ่มเมาส์ออกทั้งหมด)
    /// </summary>
    private static bool PollBlockHeld()
    {
        if (!Application.isFocused || GameplayInput.IsBlocked || IsAnyTextFieldFocused()) return false;

        return GameUserSettings.IsPressed(GameKeyAction.GuardParry);
    }

    /// <summary>
    /// ตรวจจับปุ่มกลิ้งหลบ (Left Ctrl เท่านั้น — ยกเลิก Spacebar เพราะย้าย Spacebar ไปเป็นปุ่มกระโดด Jump แล้ว)
    /// </summary>
    private static bool PollDodgePressed()
    {
        if (!Application.isFocused || GameplayInput.IsBlocked || IsAnyTextFieldFocused()) return false;

        var kb = Keyboard.current;
        return kb != null && kb.leftCtrlKey.wasPressedThisFrame;
    }

    /// <summary>
    /// ตรวจจับปุ่มสลับชักดาบ / เก็บดาบ (ค่าเริ่มต้น [1] — ปรับปุ่มได้ใน Settings → Keybinds)
    /// </summary>
    private static bool PollWeaponTogglePressed()
    {
        if (!Application.isFocused || GameplayInput.IsBlocked || IsAnyTextFieldFocused()) return false;
        if (InventoryUI.Instance != null && InventoryUI.Instance.IsOpen) return false;
        if (MapManager.Instance != null && MapManager.Instance.IsWorldMapOpen) return false;

        if (GameUserSettings.WasPressedThisFrame(GameKeyAction.DrawWeapon)) return true;
        var kb = Keyboard.current;
        return kb != null && GameUserSettings.GetKey(GameKeyAction.DrawWeapon) == Key.Digit1 && kb.numpad1Key.wasPressedThisFrame;
    }

    /// <summary>
    /// ตรวจจับจังหวะกดปุ่มบล็อกครั้งแรกในเฟรมนี้ (ค่าเริ่มต้น [F] — ปรับปุ่มได้ใน Settings → Keybinds)
    /// </summary>
    private static bool PollBlockJustPressed()
    {
        if (!Application.isFocused || GameplayInput.IsBlocked || IsAnyTextFieldFocused()) return false;
        return GameUserSettings.WasPressedThisFrame(GameKeyAction.GuardParry);
    }

    /// <summary>
    /// ตรวจสอบว่าผู้เล่นกำลังพิมพ์ในช่อง InputField หรือไม่ เพื่อไม่ให้ปุ่มลัดทำงานชนกับการพิมพ์
    /// </summary>
    private static bool IsAnyTextFieldFocused()
    {
        if (EventSystem.current == null) return false;
        var selected = EventSystem.current.currentSelectedGameObject;
        if (selected == null) return false;
        return selected.GetComponent<TMP_InputField>() != null || selected.GetComponent<UnityEngine.UI.InputField>() != null;
    }

    /// <summary>
    /// แสดงข้อความแจ้งเตือนแบบหน่วงเวลาให้กด [1] ชักดาบก่อนโจมตีหรือตั้งการ์ด
    /// </summary>
    public void NotifyWeaponMustBeDrawn()
    {
        if (Time.unscaledTime - _lastSheathedPromptTime < 1.4f) return;
        _lastSheathedPromptTime = Time.unscaledTime;
        PlayerStatusHud.Instance?.ShowToast(DrawWeaponPromptMessage, new Color(1f, 0.84f, 0.25f), 2.2f);
        Debug.Log($"[PlayerCombat] Combat action blocked while sheathed: {DrawWeaponPromptMessage}");
    }

    public void NotifySafeZoneWeaponsDisabled()
    {
        if (Time.unscaledTime - _lastSafeZonePromptTime < 1.4f) return;
        _lastSafeZonePromptTime = Time.unscaledTime;
        PlayerStatusHud.Instance?.ShowToast("Comfort Zone: Weapons Disabled", new Color(0.32f, 0.96f, 0.72f), 2.0f);
    }

    /// <summary>
    /// สลับสถานะชักดาบ / เก็บดาบด้วยตนเอง (เรียกจากปุ่ม [1] หรือสคริปต์ทดสอบ)
    /// </summary>
    public bool TryToggleWeaponDraw()
    {
        return TrySetWeaponDrawn(!IsWeaponDrawn);
    }

    /// <summary>
    /// สั่งเปลี่ยนสถานะชักดาบ (true) หรือเก็บดาบ (false) พร้อมซิงก์ผ่าน Photon Fusion ไปยังทุกเครื่อง
    /// </summary>
    public bool TrySetWeaponDrawn(bool drawn)
    {
        if (!_isSpawned || !IsLocallyControlled || IsDead || IsSkillCasting) return false;
        if (Time.time < _nextWeaponToggleTime) return false;

        bool inSafe = IsInSafeZone || SafeZone.IsPointInAnySafeZone(transform.position);
        if (drawn && inSafe)
        {
            NotifySafeZoneWeaponsDisabled();
            return false;
        }

        if (IsWeaponDrawn == drawn) return false;

        _nextWeaponToggleTime = Time.time + 0.32f;
        _bufferedUntil = -1f;
        if (!drawn && _localBlockingSent) SetBlockingInput(false);

        if (Object.HasStateAuthority)
            SetAuthorityWeaponDrawn(drawn);
        else
            RPC_SetWeaponDrawn(drawn);

        return true;
    }

    [Rpc(RpcSources.InputAuthority, RpcTargets.StateAuthority)]
    public void RPC_SetWeaponDrawn(NetworkBool drawn)
    {
        if (!Object.HasStateAuthority) return;
        SetAuthorityWeaponDrawn(drawn);
    }

    /// <summary>
    /// อัปเดตสถานะการชักดาบฝั่ง State Authority (บังคับเก็บดาบเสมอหากอยู่ในเขตปลอดภัยหรือตาย)
    /// </summary>
    private void SetAuthorityWeaponDrawn(bool wantDrawn)
    {
        if (!Object.HasStateAuthority) return;

        bool inSafe = IsInSafeZone || SafeZone.IsPointInAnySafeZone(transform.position);
        bool effectiveDrawn = !IsDead && !inSafe && wantDrawn;

        if (!effectiveDrawn)
        {
            if (IsBlocking) SetAuthorityBlockingState(false);
            if (IsHitWindowOpen) CloseHitWindow();
        }

        if (IsWeaponDrawn == effectiveDrawn) return;

        IsWeaponDrawn = effectiveDrawn;
        Debug.Log($"[PlayerCombat] Weapon stance changed -> {(effectiveDrawn ? "DRAWN (Combat Ready)" : "SHEATHED (Exploration Mode)")}.");
    }

    /// <summary>
    /// Callback บนทุกเครื่องเมื่อค่า Networked IsWeaponDrawn เปลี่ยนแปลง (อัปเดตแอนิเมชันและแจ้ง Event ให้ทีม UI/Audio)
    /// </summary>
    private void OnWeaponDrawnChanged()
    {
        if (!_isSpawned) return;
        bool drawn = IsWeaponDrawn && !IsInSafeZone && !IsDead;
        _animationDriver?.NotifyWeaponDrawnChanged(drawn);
        WeaponDrawnChanged?.Invoke(drawn);
    }

    /// <summary>
    /// สั่งโจมตีปกติแบบฉลาดตามบริบท (Stealth Assassination / Jump Attack / Run Attack / Light Combo)
    /// </summary>
    public bool TryRequestAttack()
    {
        return TryRequestAttackKind(ResolveContextualLightAttackKind());
    }

    /// <summary>
    /// คำนวณระยะเวลา Cooldown, ระยะล็อกการเคลื่อนที่ (ActionLock) และช่วงเปิด Hitbox แยกตามอัตลักษณ์ของแต่ละอาชีพ:
    ///   - Aurelia (ดาบใหญ่หนักแน่น): ฟันช้าลงมีน้ำหนักชัดเจน (0.78s -> 0.86s -> 1.08s + พักเปิดช่อง 0.32s)
    ///   - Elara (จอมเวท 3 จังหวะ ซ้าย -> ขวา -> 2 มือ): ร่ายเป็นจังหวะไม่รัวเป็นปืนกล (0.58s -> 0.62s -> 0.92s + พักเปิดช่อง 0.26s)
    /// </summary>
    public void GetAttackTiming(PlayerAttackKind kind, int comboStep, out float cooldown, out float hitDelay, out float hitDuration)
    {
        GetAttackTimingDetailed(kind, comboStep, out float actionLock, out float postRecovery, out hitDelay, out hitDuration);
        cooldown = actionLock + postRecovery;
    }

    public void GetAttackTimingDetailed(PlayerAttackKind kind, int comboStep, out float actionLock, out float postRecovery, out float hitDelay, out float hitDuration)
    {
        if (IsMageCaster)
        {
            switch (kind)
            {
                case PlayerAttackKind.HeavyCombo:
                case PlayerAttackKind.RunHeavyAttack:
                case PlayerAttackKind.JumpHeavyAttack:
                case PlayerAttackKind.RunJumpHeavyAttack:
                    actionLock = 0.92f;
                    postRecovery = 0.28f;
                    hitDelay = 0.24f;
                    hitDuration = 0.22f;
                    ApplyAttackSpeedToTimings(ref actionLock, ref postRecovery, ref hitDelay, ref hitDuration);
                    return;

                case PlayerAttackKind.RunAttack:
                case PlayerAttackKind.JumpAttack:
                    actionLock = 0.64f;
                    postRecovery = 0.10f;
                    hitDelay = 0.22f;
                    hitDuration = 0.18f;
                    ApplyAttackSpeedToTimings(ref actionLock, ref postRecovery, ref hitDelay, ref hitDuration);
                    return;

                default:
                    // คอมโบจอมเวทซิงก์ตรงกับความยาวจริงของอนิเมชัน (exitTime) เป๊ะ:
                    // ฮิต 1 มือซ้าย (0.65s) -> ฮิต 2 มือขวา (0.67s) -> ฮิต 3 สองมือ AoE (0.80s + พักเปิดช่อง)
                    if (comboStep >= 3)
                    {
                        actionLock = 0.80f;
                        postRecovery = 0.24f;
                        hitDelay = 0.20f;
                        hitDuration = 0.24f;
                    }
                    else if (comboStep == 2)
                    {
                        actionLock = 0.66f;
                        postRecovery = 0.04f;
                        hitDelay = 0.24f;
                        hitDuration = 0.18f;
                    }
                    else
                    {
                        actionLock = 0.64f;
                        postRecovery = 0.04f;
                        hitDelay = 0.23f;
                        hitDuration = 0.18f;
                    }
                    ApplyAttackSpeedToTimings(ref actionLock, ref postRecovery, ref hitDelay, ref hitDuration);
                    return;
            }
        }

        // Aurelia (GreatSword Juggernaut): ซิงก์ความเร็ว + exitTime ให้ตรงช่วงฟันจริงของคลิป 100% (ตัดหางท่ายืนรอทิ้ง ไม่ค้าง ไม่เดินสไลด์!)
        switch (kind)
        {
            case PlayerAttackKind.HeavyCombo:
                actionLock = 1.18f;
                postRecovery = 0.32f;
                hitDelay = 0.56f;
                hitDuration = 0.40f;
                break;

            case PlayerAttackKind.RunAttack:
                actionLock = 0.82f;
                postRecovery = 0.14f;
                hitDelay = 0.28f;
                hitDuration = 0.38f;
                break;

            case PlayerAttackKind.RunHeavyAttack:
                actionLock = 1.22f;
                postRecovery = 0.30f;
                hitDelay = 0.44f;
                hitDuration = 0.44f;
                break;

            case PlayerAttackKind.JumpAttack:
                actionLock = 0.74f;
                postRecovery = 0.12f;
                hitDelay = 0.20f;
                hitDuration = 0.34f;
                break;

            case PlayerAttackKind.JumpHeavyAttack:
            case PlayerAttackKind.RunJumpHeavyAttack:
                actionLock = 1.08f;
                postRecovery = 0.28f;
                hitDelay = 0.32f;
                hitDuration = 0.40f;
                break;

            case PlayerAttackKind.StealthAssassination:
                actionLock = 1.10f;
                postRecovery = 0.20f;
                hitDelay = 0.24f;
                hitDuration = 0.36f;
                break;

                default:
                    // LightCombo ดาบใหญ่: ซิงก์เฟรมฟันจริงของ 1Hand_Up_Attack_B_1..3 และปลดล็อกตรงจังหวะ exitTime พอดี
                    if (comboStep >= 3)
                    {
                        actionLock = 1.10f;
                        postRecovery = 0.28f;
                        hitDelay = 0.44f;
                        hitDuration = 0.48f;
                    }
                    else if (comboStep == 2)
                    {
                        actionLock = 0.88f;
                        postRecovery = 0.06f;
                        hitDelay = 0.32f;
                        hitDuration = 0.40f;
                    }
                    else
                    {
                        actionLock = 0.90f;
                        postRecovery = 0.06f;
                        hitDelay = 0.40f;
                        hitDuration = 0.42f;
                    }
                    break;
            }

            ApplyAttackSpeedToTimings(ref actionLock, ref postRecovery, ref hitDelay, ref hitDuration);
        }

        private void ApplyAttackSpeedToTimings(ref float actionLock, ref float postRecovery, ref float hitDelay, ref float hitDuration)
        {
            float spd = TotalAttackSpeedMultiplier;
            if (spd <= 1.001f) return;
            float inv = 1f / spd;
            actionLock *= inv;
            postRecovery *= inv;
            hitDelay *= inv;
            hitDuration *= inv;
        }

    private const float ComboLinkWindowDuration = 0.75f;

    /// <summary>
    /// หันหน้าหาเป้าหมาย (TargetLock -> ศัตรูที่อยู่ด้านหน้า -> ทิศกล้อง) 1 จังหวะตอนเริ่มกดโจมตี
    /// จากนั้นล็อกเท้าอยู่กับที่ 100% ตลอดอนิเมชันโจมตีเพื่อไม่ให้เดินสไลด์!
    /// </summary>
    private void SnapFacingOnAttackStart()
    {
        if (!IsLocallyControlled) return;

        Vector3 aimDir = Vector3.zero;
        if (_cachedTargetLock == null) _cachedTargetLock = GetComponent<TargetLockSystem>();
        if (_cachedTargetLock != null && _cachedTargetLock.IsLocked && _cachedTargetLock.CurrentTarget != null && _cachedTargetLock.CurrentTarget.LockPoint != null)
        {
            aimDir = _cachedTargetLock.CurrentTarget.LockPoint.position - transform.position;
        }
        else if (IsMageCaster)
        {
            EnemyNPC softNpc = FindSoftAimEnemyForBolt();
            if (softNpc != null) aimDir = softNpc.transform.position - transform.position;
            else
            {
                PlayerCombat softPvp = FindSoftAimPvpPlayerForBolt();
                if (softPvp != null) aimDir = softPvp.transform.position - transform.position;
            }
        }
        else
        {
            // ดาบใหญ่ Aurelia: ช่วยหันหาศัตรูใกล้สุดในระยะ 4.2m ด้านหน้าเพื่อให้ฟันตรงเป้าเป็นธรรมชาติ
            EnemyNPC nearNpc = FindNearestMeleeEnemyInFront(4.2f, 95f);
            if (nearNpc != null) aimDir = nearNpc.transform.position - transform.position;
        }

        if (aimDir.sqrMagnitude < 0.04f && _capsule != null && _capsule.MovementReference != null)
            aimDir = _capsule.MovementReference.forward;

        aimDir.y = 0f;
        if (aimDir.sqrMagnitude > 0.01f)
            transform.rotation = Quaternion.LookRotation(aimDir.normalized, Vector3.up);
    }

    private EnemyNPC FindNearestMeleeEnemyInFront(float maxDist, float maxAngle)
    {
        Vector3 origin = transform.position;
        Vector3 refFwd = (_capsule != null && _capsule.MovementReference != null) ? _capsule.MovementReference.forward : transform.forward;
        refFwd.y = 0f;
        if (refFwd.sqrMagnitude < 0.001f) refFwd = transform.forward;
        refFwd.Normalize();

        EnemyNPC best = null;
        float bestScore = float.MaxValue;
        for (int i = 0; i < EnemyNPC.All.Count; i++)
        {
            var npc = EnemyNPC.All[i];
            if (npc == null || !npc.IsSpawned || !npc.IsAlive) continue;
            Vector3 to = npc.transform.position - origin;
            if (Mathf.Abs(to.y) > 2.8f) continue;
            to.y = 0f;
            float dist = to.magnitude;
            if (dist < 0.1f || dist > maxDist) continue;
            float ang = Vector3.Angle(refFwd, to / dist);
            if (ang > maxAngle) continue;
            float score = dist + ang * 0.04f;
            if (score < bestScore)
            {
                bestScore = score;
                best = npc;
            }
        }
        return best;
    }

    /// <summary>
    /// สั่งโจมตีตามรูปแบบท่าที่ระบุ (ส่งผ่าน Photon Fusion RPC เพื่อซิงก์ทุกเครื่อง)
    /// </summary>
    public bool TryRequestAttackKind(PlayerAttackKind kind)
    {
        if (!_isSpawned || !IsLocallyControlled || IsDead || IsSkillCasting || IsAttackLocked) return false;
        if (IsInSafeZone || SafeZone.IsPointInAnySafeZone(transform.position))
        {
            Debug.Log("[PlayerCombat] Attack prevented: Inside Comfort Zone (Safe Haven).");
            return false;
        }
        if (!IsWeaponDrawn)
        {
            if (IsMageCaster)
            {
                TrySetWeaponDrawn(true);
            }
            else
            {
                NotifyWeaponMustBeDrawn();
                return false;
            }
        }

        bool isChainableKind = kind == PlayerAttackKind.LightCombo || kind == PlayerAttackKind.HeavyCombo;
        int predictedStep = (isChainableKind && _localPredictedComboStep < 3 && Time.time <= _localComboWindowExpiresAt)
            ? (_localPredictedComboStep + 1)
            : 1;

        float requiredStamina = GetAttackStaminaCost(kind, predictedStep);
        if (IsExhausted || (!GmInfiniteStamina && CurrentStamina + 0.01f < requiredStamina))
        {
            NotifyExhaustedStamina();
            return false;
        }
        if (Time.time < _nextLocalAttackTime) return false;

        _localPredictedComboStep = predictedStep;
        _lastLocalAttackTime = Time.time;

        GetAttackTimingDetailed(kind, predictedStep, out float actionLock, out float postRecovery, out _, out _);
        _attackActionLockUntil = Time.time + actionLock;
        _nextLocalAttackTime = Time.time + actionLock + postRecovery;
        _localComboWindowExpiresAt = (isChainableKind && predictedStep < 3)
            ? (_nextLocalAttackTime + ComboLinkWindowDuration)
            : -100f;
        _lastCombatActivityTime = Time.time;

        // หันหน้า 1 จังหวะตามเป้า/กล้องก่อนล็อกเท้าอยู่กับที่ตลอดอนิเมชันโจมตี!
        SnapFacingOnAttackStart();

        if (kind == PlayerAttackKind.LightCombo)
            RPC_RequestAttack();
        else
            RPC_RequestAttackKind((byte)kind);
        return true;
    }

    /// <summary>
    /// วิเคราะห์บริบทการโจมตีเบา (LMB): ลอบสังหารด้านหลัง -> กลางอากาศ -> วิ่งโจมตี -> คอมโบปกติ
    /// รองรับทั้ง Aurelia (GreatSword) และ Elara (Mage — ใช้ท่า Light Attack 1..3 / Run Attack / Jump Attack ของ Organ ครบทุกท่า!)
    /// </summary>
    public PlayerAttackKind ResolveContextualLightAttackKind()
    {
        if (IsMageCaster || ActiveWeaponArchetype != WeaponArchetype.GreatSword)
        {
            if (_capsule != null && !_capsule.IsGrounded)
                return PlayerAttackKind.JumpAttack;
            if (_capsule != null && _capsule.NetworkSprinting)
                return PlayerAttackKind.RunAttack;
            return PlayerAttackKind.LightCombo;
        }

        for (int i = 0; i < EnemyNPC.All.Count; i++)
        {
            var npc = EnemyNPC.All[i];
            if (npc != null && npc.IsSpawned && npc.IsAlive && npc.CanBeAssassinatedBy(transform))
                return PlayerAttackKind.StealthAssassination;
        }

        if (_capsule != null && !_capsule.IsGrounded)
            return PlayerAttackKind.JumpAttack;

        if (_capsule != null && _capsule.NetworkSprinting)
            return PlayerAttackKind.RunAttack;

        return PlayerAttackKind.LightCombo;
    }

    /// <summary>
    /// วิเคราะห์บริบทการโจมตีหนัก (ปุ่ม R): วิ่งกระโดดตีหนัก -> กระโดดตีหนัก -> วิ่งตีหนัก -> ตีหนักปกติ
    /// สำหรับ Elara จะใช้ท่า Heavy Attack / Run Heavy Attack / Jump Heavy Attack ของ Organ เพื่อยิง Charged Heavy Arcane Orb (ทำลายเกราะได้!)
    /// </summary>
    public PlayerAttackKind ResolveContextualHeavyAttackKind()
    {
        bool sprinting = _capsule != null && _capsule.NetworkSprinting;
        bool airborne = _capsule != null && !_capsule.IsGrounded;

        if (airborne && sprinting) return PlayerAttackKind.RunJumpHeavyAttack;
        if (airborne) return PlayerAttackKind.JumpHeavyAttack;
        if (sprinting) return PlayerAttackKind.RunHeavyAttack;
        return PlayerAttackKind.HeavyCombo;
    }

    /// <summary>
    /// สั่งเล่นอนิเมชัน Buff เมื่อผู้เล่นใช้ไอเทมยาฟื้นฟูหรือยาเพิ่มพลังโจมตี
    /// </summary>
    public void PlayConsumableBuffEffect()
    {
        if (!_isSpawned || IsDead) return;
        if (Object.HasStateAuthority)
            RPC_BroadcastConsumableBuff();
        else if (IsLocallyControlled)
            RPC_RequestConsumableBuff();
    }

    public bool TryRequestDodge()
    {
        // ห้ามแดช/กลิ้งหลบแคนเซิลกลางช่วงฟันโดนหรือร่ายสกิล — แต่ยอมให้ Dodge-Cancel ช่วงปลาย Recovery (0.28s สุดท้าย) เพื่อให้คอมแบตคมขึ้น!
        if (!_isSpawned || !IsLocallyControlled || IsDead || IsSkillCasting || (IsAttackLocked && !IsInDodgeCancelRecoveryWindow)) return false;
        if (IsInDodgeCancelRecoveryWindow) _attackActionLockUntil = -100f;
        bool freeSafeDodge = IsInSafeZoneNow;
        if (!freeSafeDodge && (IsExhausted || (!GmInfiniteStamina && CurrentStamina + 0.01f < EffectiveDodgeStaminaCost)))
        {
            NotifyExhaustedStamina();
            return false;
        }
        if (Time.time < _nextLocalDodgeTime) return false;

        _nextLocalDodgeTime = Time.time + dodgeCooldown;
        SetBlockingInput(false);

        Vector3 worldDir = _capsule != null ? _capsule.DesiredMoveWorld() : Vector3.zero;
        if (worldDir.sqrMagnitude < 0.001f)
            worldDir = transform.forward;
        worldDir.Normalize();

        if (_capsule != null)
            _capsule.StartDash(worldDir, dodgeDistance, dodgeDuration);

        Vector3 localDir = Quaternion.Inverse(transform.rotation) * worldDir;
        Vector2 roll2D = new Vector2(localDir.x, localDir.z);
        if (roll2D.sqrMagnitude < 0.001f) roll2D = Vector2.up;
        else roll2D.Normalize();

        RPC_RequestDodge(roll2D.x, roll2D.y);
        return true;
    }

    public void SetBlockingInput(bool blocking, float holdSeconds = 0f)
    {
        if (!_isSpawned || !IsLocallyControlled) return;
        bool inSafe = IsInSafeZoneNow;
        if (IsDead || inSafe || (!IsWeaponDrawn && !IsMageCaster) || IsGuardBrokenNow || CurrentGuardDurability <= 0.5f)
            blocking = false;
        if (holdSeconds > 0f) _overrideBlockUntil = Time.time + holdSeconds;

        if (_capsule != null)
            _capsule.SpeedMultiplier = blocking ? blockMoveSpeedMultiplier : 1f;

        if (_localBlockingSent == blocking) return;
        _localBlockingSent = blocking;
        if (Object.HasStateAuthority)
        {
            SetAuthorityBlockingState(!IsDead && blocking);
        }
        else
        {
            RPC_SetBlocking(blocking);
        }
    }

    /// <summary>
    /// อัปเดตสถานะการตั้งการ์ดฝั่ง State Authority พร้อมบันทึกเวลาเริ่มตั้งการ์ดสำหรับหน้าต่าง Perfect Parry (ใช้ความคงทนโล่ตาม Tier ไม่กิน Stamina!)
    /// </summary>
    private void SetAuthorityBlockingState(bool wantBlock)
    {
        if (!Object.HasStateAuthority) return;

        bool inSafe = IsInSafeZoneNow;
        bool effectiveBlock = !IsDead && !inSafe && (IsWeaponDrawn || IsMageCaster) &&
                              !IsGuardBroken && NetworkGuardDurability > 0.5f && wantBlock;
        bool wasBlocking = IsBlocking;
        IsBlocking = effectiveBlock;

        if (effectiveBlock && !wasBlocking)
        {
            // เปิดหน้าต่าง Perfect Parry เฉพาะเมื่อพ้นคูลดาวน์ Parry แล้ว (ป้องกันการกดบล็อกรัวๆ เพื่อโกง Parry)
            if (Time.time >= _nextParryReadyTime)
            {
                _blockStartedTime = Time.time;
                _nextParryReadyTime = Time.time + parryCooldownSeconds;
            }
            else
            {
                _blockStartedTime = -100f;
            }
        }
        else if (!effectiveBlock)
        {
            _blockStartedTime = -100f;
            if (wasBlocking)
                _nextGuardRegenTime = Mathf.Max(_nextGuardRegenTime, Time.time + 0.85f);
        }

        UpdateBlockVfxVisual(IsBlocking);
        RPC_BroadcastBlocking(IsBlocking);
    }

    // ------------------------------------------------------------------ 2. RPC pipeline

    [Rpc(RpcSources.InputAuthority, RpcTargets.StateAuthority)]
    public void RPC_RequestAttack()
    {
        ExecuteAuthorityAttack(PlayerAttackKind.LightCombo);
    }

    /// <summary>
    /// รับคำขอโจมตีระบุประเภทท่าทางจาก Input Authority ไปยัง State Authority เพื่อซิงก์ทุกเครื่อง
    /// </summary>
    [Rpc(RpcSources.InputAuthority, RpcTargets.StateAuthority)]
    public void RPC_RequestAttackKind(byte attackKindByte)
    {
        ExecuteAuthorityAttack((PlayerAttackKind)attackKindByte);
    }

    /// <summary>
    /// ประมวลผลการโจมตีฝั่ง State Authority: หัก Stamina, คำนวณ Combo และกระจาย RPC ไปยังผู้เล่นทุกคน
    /// </summary>
    private void ExecuteAuthorityAttack(PlayerAttackKind kind)
    {
        if (!Object.HasStateAuthority) return;
        if (IsDead) return;
        if (IsInSafeZone || SafeZone.IsPointInAnySafeZone(transform.position)) return;
        if (!IsWeaponDrawn)
        {
            if (IsMageCaster)
                SetAuthorityWeaponDrawn(true);
            else
                return;
        }
        if (IsStaminaExhausted || NetworkStamina <= 0.01f) return;

        float now = Time.time;
        if (now < _nextAuthorityAttackTime - cooldownTolerance) return;

        bool canChainKind = kind == PlayerAttackKind.LightCombo || kind == PlayerAttackKind.HeavyCombo;
        int nextStep = (canChainKind && _authorityComboStep < 3 && now <= _authorityComboWindowExpiresAt)
            ? (_authorityComboStep + 1)
            : 1;

        float staminaCost = GetAttackStaminaCost(kind, nextStep);
        if (!TryConsumeAuthorityStamina(staminaCost, requireFullCost: true)) return;

        _authorityComboStep = nextStep;
        GetAttackTimingDetailed(kind, _authorityComboStep, out float actionLock, out float postRecovery, out _, out _);
        _attackActionLockUntil = Mathf.Max(_attackActionLockUntil, now + actionLock);
        _nextAuthorityAttackTime = now + actionLock + postRecovery;
        _authorityComboWindowExpiresAt = (canChainKind && _authorityComboStep < 3)
            ? (_nextAuthorityAttackTime + ComboLinkWindowDuration)
            : -100f;
        _lastCombatActivityTime = now;

        if (IsBlocking)
        {
            IsBlocking = false;
            _blockStartedTime = -100f;
            UpdateBlockVfxVisual(false);
        }

        _lastAuthorityAttackTime = now;
        ComboStep = _authorityComboStep;

        _sequenceCounter++;
        if (kind == PlayerAttackKind.LightCombo)
            RPC_BroadcastAttack(_sequenceCounter, _authorityComboStep);
        else
            RPC_BroadcastAttackKind(_sequenceCounter, _authorityComboStep, (byte)kind);
    }

    [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
    public void RPC_BroadcastAttack(int sequence, int comboStep = 1)
    {
        ApplyBroadcastAttack(sequence, comboStep, PlayerAttackKind.LightCombo);
    }

    /// <summary>
    /// กระจายคำสั่งเล่นท่าโจมตีพิเศษ (Heavy, Run, Jump, Stealth Assassination, SpellCast) ไปยังทุกเครื่อง
    /// </summary>
    [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
    public void RPC_BroadcastAttackKind(int sequence, int comboStep, byte attackKindByte)
    {
        ApplyBroadcastAttack(sequence, comboStep, (PlayerAttackKind)attackKindByte);
    }

    private void ApplyBroadcastAttack(int sequence, int comboStep, PlayerAttackKind kind)
    {
        CurrentSequence = sequence;
        ComboStep = comboStep;
        CurrentAttackKind = kind;
        _lastCombatActivityTime = Time.time;

        // ล็อกการเคลื่อนที่บนทุกเครื่องให้ตรงกับความยาวอนิเมชันโจมตีจริง (ห้ามเดิน/วิ่ง/แดชจนกว่าอนิเมชันจะจบ)
        GetAttackTimingDetailed(kind, comboStep, out float actionLock, out _, out _, out _);
        _attackActionLockUntil = Mathf.Max(_attackActionLockUntil, Time.time + actionLock);

        if (_animationDriver != null)
            _animationDriver.PlayAttackKind(kind, comboStep);
        else if (animator != null && _attackTriggerHash != 0)
            animator.SetTrigger(_attackTriggerHash);

        if (IsLocallyControlled)
            PlayerFollowCamera.NotifyAttackChoreography(kind, comboStep, IsMageCaster);

        if (attackVfx != null) attackVfx.Play();
        onAttackStarted?.Invoke();
        AttackPerformed?.Invoke(kind, comboStep);

        if (_hitWindowRoutine != null) StopCoroutine(_hitWindowRoutine);
        if (IsMageCaster || kind == PlayerAttackKind.SpellCast)
            _hitWindowRoutine = StartCoroutine(FireArcaneBoltRoutine(sequence, comboStep, kind));
        else
            _hitWindowRoutine = StartCoroutine(HitWindowRoutine(kind, comboStep));
    }

    private static bool IsHeavyMageCastKind(PlayerAttackKind kind)
    {
        return kind == PlayerAttackKind.HeavyCombo ||
               kind == PlayerAttackKind.RunHeavyAttack ||
               kind == PlayerAttackKind.JumpHeavyAttack ||
               kind == PlayerAttackKind.RunJumpHeavyAttack;
    }

    private IEnumerator FireArcaneBoltRoutine(int sequence, int comboStep, PlayerAttackKind kind)
    {
        CloseHitWindow();

        // ล็อคหันหน้าหาเป้าหมายระยะไกลเบาๆ (รองรับทั้งมอนสเตอร์และคู่ต่อสู้ PvP) เพื่อให้ยิงเวทย์ตรงเป้าสวยงาม
        EnemyNPC aimTarget = FindSoftAimEnemyForBolt();
        PlayerCombat aimPvpTarget = aimTarget == null ? FindSoftAimPvpPlayerForBolt() : null;
        if (IsLocallyControlled)
        {
            Transform softTr = aimTarget != null ? aimTarget.transform : (aimPvpTarget != null ? aimPvpTarget.transform : null);
            if (softTr != null)
            {
                Vector3 toTarget = softTr.position - transform.position;
                toTarget.y = 0f;
                if (toTarget.sqrMagnitude > 0.04f)
                    transform.rotation = Quaternion.LookRotation(toTarget.normalized, Vector3.up);
            }
        }

        bool isHeavyCast = IsHeavyMageCastKind(kind);
        bool isComboFinisherCast = !isHeavyCast && comboStep >= 3;
        GetAttackTimingDetailed(kind, comboStep, out _, out _, out float releaseDelay, out _);
        yield return new WaitForSeconds(releaseDelay);
        if (!_isSpawned || IsDead || IsInSafeZone)
        {
            _hitWindowRoutine = null;
            yield break;
        }

        Vector3 spawnOrigin = transform.position + Vector3.up * 0.85f + transform.forward * 0.55f;
        Vector3 fireDir = transform.forward;
        if (aimTarget != null && aimTarget.IsSpawned && aimTarget.IsAlive)
        {
            Vector3 toAim = ArcaneProjectile.GetEnemyAimPoint(aimTarget) - spawnOrigin;
            if (toAim.sqrMagnitude > 0.04f)
                fireDir = toAim.normalized;
        }
        else if (aimPvpTarget != null && CanPvpDamage(this, aimPvpTarget))
        {
            Vector3 toAim = (aimPvpTarget.transform.position + Vector3.up * 1.1f) - spawnOrigin;
            if (toAim.sqrMagnitude > 0.04f)
                fireDir = toAim.normalized;
        }

        bool isEmpoweredVisual = isHeavyCast || comboStep >= 3;
        float hitRadius = isHeavyCast ? ElaraSkillCatalog.HeavyBoltHitRadius : ElaraSkillCatalog.BasicBoltHitRadius;
        bool authoritative = Object != null && Object.HasStateAuthority;
        if (IsLocallyControlled)
            GameAudioManager.Play(isEmpoweredVisual ? GameSfxCue.Skill1Swing : GameSfxCue.SwordSwing);

        ArcaneProjectile.Spawn(
            spawnOrigin,
            fireDir,
            ElaraSkillCatalog.BasicBoltSpeed,
            ElaraSkillCatalog.BasicBoltRange,
            hitRadius,
            isEmpoweredVisual,
            authoritative,
            aimTarget,
            (hitNpc, hitPoint, hitDir) => ApplyArcaneBoltHit(hitNpc, hitPoint, hitDir, sequence, comboStep, kind),
            pvpOwner: this,
            onHitPvpPlayer: (hitPlayer, hitPoint, hitDir) => ApplyArcaneBoltPvpHit(hitPlayer, hitPoint, hitDir, sequence, comboStep, kind));

        _hitWindowRoutine = null;
    }

    private PlayerCombat FindSoftAimPvpPlayerForBolt()
    {
        if (!IsPvpFlagged) return null;
        float maxRange = ElaraSkillCatalog.BasicBoltRange;
        float maxCone = ElaraSkillCatalog.BasicBoltAutoAimCone;
        Vector3 origin = transform.position;
        Vector3 fwd = transform.forward; fwd.y = 0f;
        if (fwd.sqrMagnitude < 0.001f) fwd = Vector3.forward;
        fwd.Normalize();

        PlayerCombat best = null;
        float bestScore = float.MaxValue;
        for (int i = 0; i < All.Count; i++)
        {
            PlayerCombat p = All[i];
            if (!CanPvpDamage(this, p)) continue;
            Vector3 toP = p.transform.position - origin;
            if (Mathf.Abs(toP.y) > 4.0f) continue;
            toP.y = 0f;
            float dist = toP.magnitude;
            if (dist < 0.3f || dist > maxRange) continue;
            float angle = Vector3.Angle(fwd, toP / dist);
            if (angle > maxCone) continue;
            float score = dist + angle * 0.14f;
            if (score < bestScore)
            {
                bestScore = score;
                best = p;
            }
        }
        return best;
    }

    private EnemyNPC FindSoftAimEnemyForBolt()
    {
        if (_cachedTargetLock == null) _cachedTargetLock = GetComponent<TargetLockSystem>();
        if (_cachedTargetLock != null && _cachedTargetLock.IsLocked && _cachedTargetLock.CurrentTarget is EnemyNPC lockedNpc)
        {
            if (lockedNpc != null && lockedNpc.IsSpawned && lockedNpc.IsAlive)
            {
                float d = Vector3.Distance(transform.position, lockedNpc.transform.position);
                if (d <= ElaraSkillCatalog.BasicBoltRange + 1.5f)
                    return lockedNpc;
            }
        }

        EnemyNPC best = null;
        float bestScore = float.MaxValue;
        float maxRange = ElaraSkillCatalog.BasicBoltRange;
        float maxCone = ElaraSkillCatalog.BasicBoltAutoAimCone;
        Vector3 origin = transform.position;
        Vector3 fwd = transform.forward; fwd.y = 0f;
        if (fwd.sqrMagnitude < 0.001f) fwd = Vector3.forward;
        fwd.Normalize();

        for (int i = 0; i < EnemyNPC.All.Count; i++)
        {
            var npc = EnemyNPC.All[i];
            if (npc == null || !npc.IsSpawned || !npc.IsAlive) continue;

            Vector3 diff = npc.transform.position - origin;
            Vector3 flat = new Vector3(diff.x, 0f, diff.z);
            float dist = flat.magnitude;
            if (dist > maxRange || dist < 0.1f) continue;

            float angle = Vector3.Angle(fwd, flat / dist);
            if (angle > maxCone) continue;

            float score = dist + angle * 0.14f;
            if (score < bestScore)
            {
                bestScore = score;
                best = npc;
            }
        }
        return best;
    }

    private void ApplyArcaneBoltHit(EnemyNPC npc, Vector3 hitPoint, Vector3 hitDir, int sequence, int comboStep, PlayerAttackKind kind)
    {
        if (!_isSpawned || !Object.HasStateAuthority || IsDead || npc == null || !npc.IsSpawned || !npc.IsAlive) return;
        if (IsInSafeZone || SafeZone.IsPointInAnySafeZone(transform.position)) return;

        NetworkId id = npc.Object.Id;
        if (_lastNpcHitSequence.TryGetValue(id, out int lastSeq) && lastSeq == sequence) return;
        _lastNpcHitSequence[id] = sequence;

        bool isHeavyCast = IsHeavyMageCastKind(kind);
        bool isRunCast = kind == PlayerAttackKind.RunAttack;
        bool isFinisher = !isHeavyCast && comboStep >= 3;
        bool parryWindowReady = Time.time <= _parryCounterReadyUntil;
        bool isCrit = isFinisher || npc.IsStaggered || parryWindowReady;
        float mult;
        if (isHeavyCast)
            mult = ElaraSkillCatalog.HeavyBoltDamageMultiplier;
        else if (isRunCast)
            mult = ElaraSkillCatalog.RunBoltDamageMultiplier;
        else if (isFinisher)
            mult = ElaraSkillCatalog.BasicBoltFinisherMultiplier;
        else
            mult = comboStep == 2 ? ElaraSkillCatalog.BasicBoltStep2Multiplier : ElaraSkillCatalog.BasicBoltDamageMultiplier;

        if (isCrit && !isFinisher) mult = Mathf.Max(mult, isHeavyCast ? 1.65f : 1.40f);
        if (parryWindowReady) _parryCounterReadyUntil = -100f;

        int finalDamage = Mathf.Max(1, Mathf.RoundToInt(TotalAttackDamage * mult));
        _lastCombatActivityTime = Time.time;

        int reportComboStep = isHeavyCast ? 3 : comboStep;
        if (GmOneHitKill)
        {
            int lethal = Mathf.Max(finalDamage, npc.CurrentHealth);
            npc.RPC_GmInstantKill();
            HitLanded?.Invoke(npc, lethal, true);
            DetailedHitLanded?.Invoke(npc, lethal, true, reportComboStep);
        }
        else
        {
            npc.RPC_TakeDamageWithCrit(finalDamage, isCrit, reportComboStep, hitPoint, hitDir);
            HitLanded?.Invoke(npc, finalDamage, isCrit);
            DetailedHitLanded?.Invoke(npc, finalDamage, isCrit, reportComboStep);
        }

        // คอมโบจอมเวทขั้น 3 (2 มือ): ระเบิด AoE รอบจุดปะทะ (3.4m) + เปิดบัฟ Arcane Combo Overcharge เสริมพลังให้สกิล [X]!
        if (isFinisher)
        {
            ApplyElaraComboFinisherAoESplash(npc, hitPoint, sequence);
            if (_cachedSkillCtrl == null) _cachedSkillCtrl = GetComponent<PlayerSkillController>();
            _cachedSkillCtrl?.TriggerElaraComboOvercharge();
        }

        if (IsLocallyControlled)
        {
            GameAudioManager.Play(isCrit ? GameSfxCue.SkillEmpoweredCast : GameSfxCue.SwordHit);
            if (enableCameraShake)
                PlayerFollowCamera.ShakeActiveDirectional(hitDir, (isFinisher || isHeavyCast) ? 0.16f : 0.08f, (isFinisher || isHeavyCast) ? 0.14f : 0.09f);
        }
    }

    /// <summary>ระเบิด AoE รอบจุดปะทะเมื่อ Elara จบคอมโบ 3 ฮิต (ซ้าย -> ขวา -> 2 มือ) เพื่อเน้นจุดเด่นพลังโจมตีหมู่สูง!</summary>
    private void ApplyElaraComboFinisherAoESplash(EnemyNPC primaryTarget, Vector3 impactCenter, int sequence)
    {
        float splashRadius = ElaraSkillCatalog.FinisherSplashRadius;
        int splashDmg = Mathf.Max(1, Mathf.RoundToInt(TotalAttackDamage * ElaraSkillCatalog.FinisherSplashDamageMultiplier));

        for (int i = 0; i < EnemyNPC.All.Count; i++)
        {
            EnemyNPC other = EnemyNPC.All[i];
            if (other == null || other == primaryTarget || !other.IsSpawned || !other.IsAlive) continue;

            Vector3 pt = other.BodyCollider != null ? other.BodyCollider.ClosestPoint(impactCenter) : other.transform.position + Vector3.up * 1.0f;
            Vector3 diff = pt - impactCenter;
            if (Mathf.Abs(diff.y) > 3.2f) continue;
            diff.y = 0f;
            if (diff.magnitude > splashRadius) continue;

            Vector3 dir = diff.sqrMagnitude > 0.001f ? diff.normalized : transform.forward;
            if (GmOneHitKill)
                other.RPC_GmInstantKill();
            else
                other.RPC_TakeDamageWithCrit(splashDmg, false, 3, pt, dir);
        }

        if (IsPvpFlagged && Object != null && Object.IsValid)
        {
            int pvpSplash = Mathf.Max(1, Mathf.RoundToInt(splashDmg * 0.55f));
            for (int i = 0; i < PlayerCombat.All.Count; i++)
            {
                PlayerCombat p = PlayerCombat.All[i];
                if (!CanPvpDamage(this, p)) continue;
                Vector3 diff = p.transform.position - impactCenter;
                if (Mathf.Abs(diff.y) > 3.2f) continue;
                diff.y = 0f;
                if (diff.magnitude > splashRadius) continue;
                Vector3 dir = diff.sqrMagnitude > 0.001f ? diff.normalized : transform.forward;
                p.RPC_ReceivePvpDamage(Object.Id, pvpSplash, false, p.transform.position + Vector3.up * 1.05f, dir);
            }
        }
    }

    /// <summary>
    /// ซิงก์อนิเมชันรับแรงกระแทกขณะตั้งการ์ดปกติ (Block Hit) ข้ามเครือข่ายพร้อมแจ้ง Event
    /// </summary>
    [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
    public void RPC_BroadcastBlockHit(int reducedDamage = 0)
    {
        if (!IsDead) _animationDriver?.PlayBlockImpact();
        if (enableCameraShake && IsLocallyControlled)
            PlayerFollowCamera.ShakeActive(0.10f, 0.10f);
        BlockImpacted?.Invoke(reducedDamage);
    }

    /// <summary>
    /// ซิงก์เอฟเฟกต์ปัดป้องสมบูรณ์ (Perfect Parry) ไปยังทุกเครื่อง พร้อม Hit-Stop, Camera Shake และ Event
    /// </summary>
    [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
    public void RPC_BroadcastParrySuccess(NetworkId attackerNpcId)
    {
        if (IsDead) return;
        _parryFlashUntil = Time.time + 0.25f;
        _animationDriver?.PlayParryImpact();

        EnemyNPC attackerNpc = null;
        if (Runner != null && attackerNpcId.IsValid && Runner.TryFindObject(attackerNpcId, out NetworkObject npcObj) && npcObj != null)
            attackerNpc = npcObj.GetComponent<EnemyNPC>();

        FloatingDamagePopup.SpawnWarning(transform.position + Vector3.up * 2.25f, "PERFECT PARRY!", new Color(0.28f, 0.96f, 1.0f, 1f));

        if (IsLocallyControlled)
        {
            if (enableCombatHitStop) _animationDriver?.TriggerHitStop(0.065f, 0.05f);
            PlayerFollowCamera.NotifyParrySnapActive();
            if (enableCameraShake) PlayerFollowCamera.ShakeActive(0.24f, 0.16f);
        }

        ParrySucceeded?.Invoke(attackerNpc);
    }

    /// <summary>
    /// ซิงก์อนิเมชันการ์ดแตก (Guard Break / Stunned) เมื่อ Stamina หมดขณะตั้งการ์ด
    /// </summary>
    [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
    public void RPC_BroadcastGuardBreak()
    {
        if (!IsDead) _animationDriver?.PlayGuardBreak();
        if (enableCameraShake && IsLocallyControlled)
            PlayerFollowCamera.ShakeActive(0.22f, 0.18f);
        GuardBroken?.Invoke();
    }

    [Rpc(RpcSources.InputAuthority, RpcTargets.StateAuthority)]
    public void RPC_RequestConsumableBuff()
    {
        if (!Object.HasStateAuthority || IsDead) return;
        RPC_BroadcastConsumableBuff();
    }

    /// <summary>
    /// ซิงก์อนิเมชันใช้ยา/บัฟ (Buff) ข้ามเครือข่ายไปยังผู้เล่นทุกคน
    /// </summary>
    [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
    public void RPC_BroadcastConsumableBuff()
    {
        if (!IsDead) _animationDriver?.PlayBuff();
    }

    [Rpc(RpcSources.InputAuthority, RpcTargets.StateAuthority)]
    public void RPC_RequestDodge(float rollX, float rollY)
    {
        if (!Object.HasStateAuthority || IsDead || IsAttackLocked || IsSkillCasting) return;
        // ภายในเขตปลอดภัย (SafeZone) กลิ้งหลบ/แดชฟรี 100% ไม่ลด Stamina และไม่ติดหอบ!
        bool freeSafeDodge = IsInSafeZoneNow;
        if (!freeSafeDodge)
        {
            if (IsStaminaExhausted) return;
            if (!TryConsumeAuthorityStamina(dodgeStaminaCost * EndStaminaCostMultiplier, requireFullCost: true)) return;
        }

        if (IsBlocking)
        {
            IsBlocking = false;
            UpdateBlockVfxVisual(false);
        }
        _dodgeInvulnerableUntil = Time.time + dodgeDuration;
        RPC_BroadcastDodge(rollX, rollY);
    }

    [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
    public void RPC_BroadcastDodge(float rollX, float rollY)
    {
        _dodgeInvulnerableUntil = Time.time + dodgeDuration;
        if (_hitWindowRoutine != null) { StopCoroutine(_hitWindowRoutine); _hitWindowRoutine = null; }
        CloseHitWindow();
        UpdateBlockVfxVisual(false);

        if (_animationDriver != null)
            _animationDriver.PlayDodge(rollX, rollY);
    }

    [Rpc(RpcSources.InputAuthority, RpcTargets.StateAuthority)]
    public void RPC_SetBlocking(NetworkBool blocking)
    {
        SetAuthorityBlockingState(blocking);
    }

    [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
    public void RPC_BroadcastBlocking(NetworkBool blocking)
    {
        UpdateBlockVfxVisual(blocking && !IsDead);
        if (_animationDriver != null)
            _animationDriver.SetBlocking(blocking);
    }

    private void OnBlockingChanged()
    {
        UpdateBlockVfxVisual(IsBlocking && !IsDead);
        if (_animationDriver != null)
            _animationDriver.SetBlocking(IsBlocking);
    }

    private void UpdateBlockVfxVisual(bool active)
    {
        if (_blockVfxRoot == null) BuildBlockShieldVfx();
        if (_blockVfxRoot != null && _blockVfxRoot.activeSelf != active)
            _blockVfxRoot.SetActive(active);
    }

    private void OnStaminaChanged()
    {
        if (!_isSpawned) return;
        StaminaChanged?.Invoke(NetworkStamina, MaxStamina);
    }

    // ------------------------------------------------------------------ 3. hit window

    private IEnumerator HitWindowRoutine(PlayerAttackKind kind, int comboStep)
    {
        CloseHitWindow();

        if (useAnimationEvents)
        {
            yield return new WaitForSeconds(hitWindowSafetyTimeout);
        }
        else
        {
            GetAttackTiming(kind, comboStep, out _, out float delay, out float duration);
            if (delay > 0f) yield return new WaitForSeconds(delay);
            OpenHitWindow();
            yield return new WaitForSeconds(Mathf.Min(duration, hitWindowSafetyTimeout));
        }

        CloseHitWindow();
        _hitWindowRoutine = null;
    }

    public void AnimEvent_OpenHitWindow() { if (useAnimationEvents) OpenHitWindow(); }
    public void AnimEvent_CloseHitWindow() { if (useAnimationEvents) CloseHitWindow(); }

    private void OpenHitWindow()
    {
        if (!_isSpawned || IsDead) return;
        IsHitWindowOpen = true;
        SetHitbox(true);
        _bladeSweep?.BeginSweep(CurrentSequence);
        if (Object.HasStateAuthority) PollActiveWeaponHits();
    }

    private void CloseHitWindow()
    {
        IsHitWindowOpen = false;
        SetHitbox(false);
        _bladeSweep?.EndSweep();
    }

    private void SetHitbox(bool active)
    {
        if (weaponHitbox != null) weaponHitbox.enabled = active;
        if (hitboxDebugVisual != null) hitboxDebugVisual.enabled = false;
    }

    // ------------------------------------------------------------------ 4. hit resolution

    private void OnTriggerEnter(Collider other)
    {
        HandleTriggerOverlap(other);
    }

    private void OnTriggerStay(Collider other)
    {
        HandleTriggerOverlap(other);
    }

    private void HandleTriggerOverlap(Collider other)
    {
        if (!_isSpawned || !Object.HasStateAuthority) return;
        if (IsDead || other == null) return;

        var npc = other.GetComponentInParent<EnemyNPC>();
        if (npc != null)
        {
            TryHitNpc(npc, other);
            return;
        }

        var attacker = other.GetComponentInParent<PlayerCombat>();
        if (attacker == null || attacker == this || !attacker._isSpawned) return;

        // ป้องกันการฟันทำดาเมจเพื่อนร่วมทีมในโหมด Co-op (หากไม่ได้เปิด allowFriendlyFirePvp ทั้งสองฝั่ง)
        if (!allowFriendlyFirePvp || !attacker.allowFriendlyFirePvp) return;

        if (other != attacker.weaponHitbox || !attacker.IsHitWindowOpen || attacker.IsDead) return;
        if (!WeaponOverlapsBody(attacker)) return;
        if ((attacker.transform.position - transform.position).sqrMagnitude > maxHitDistance * maxHitDistance) return;

        NetworkId attackerId = attacker.Object.Id;
        if (_lastHitSequenceByAttacker.TryGetValue(attackerId, out int lastSeq) && lastSeq == attacker.CurrentSequence) return;
        _lastHitSequenceByAttacker[attackerId] = attacker.CurrentSequence;

        RPC_TakeDamage(attacker.TotalAttackDamage);
    }

    private void PollActiveWeaponHits()
    {
        if (!IsHitWindowOpen || weaponHitbox == null) return;
        Physics.SyncTransforms();

        // 1) ตรวจการกวาดของใบดาบจริงแบบ Continuous Sweep (Anti-Tunneling + Exact Contact Point)
        if (_bladeSweep != null && _bladeSweep.IsSweepActive)
        {
            int count = _bladeSweep.SampleSweep(_bladeHitBuffer);
            for (int i = 0; i < count; i++)
            {
                BladeHitResult hit = _bladeHitBuffer[i];
                if (hit.Target != null && hit.Target.BodyCollider != null)
                {
                    TryHitNpc(hit.Target, hit.Target.BodyCollider, hasSweptContact: true, hit.HitPoint, hit.HitDirection);
                }
            }
        }

        // 2) ตรวจวงฟันกว้างของดาบใหญ่ (GreatSword Wide Frontal Cleave Arc: 2.90m–3.25m ถึงผิว Collider ศัตรู)
        //    แก้ปัญหาเก่าที่ต้องเดินชิดตัวศัตรูมากเกินไป ทำให้ดาบใหญ่กวาดโดนสมจริงตามความยาวใบดาบ!
        Vector3 origin = transform.position;
        Vector3 fwd = transform.forward;
        fwd.y = 0f;
        if (fwd.sqrMagnitude < 0.001f) fwd = Vector3.forward;
        fwd.Normalize();
        bool isHeavyOrFinisher = ComboStep >= 3 ||
                                 CurrentAttackKind == PlayerAttackKind.HeavyCombo ||
                                 CurrentAttackKind == PlayerAttackKind.RunHeavyAttack ||
                                 CurrentAttackKind == PlayerAttackKind.JumpHeavyAttack ||
                                 CurrentAttackKind == PlayerAttackKind.RunJumpHeavyAttack;
        float cleaveReach = isHeavyOrFinisher ? 3.25f : 2.90f;
        float cleaveHalfAngle = isHeavyOrFinisher ? 72f : 64f; // กวาดวงหน้า 128°-144°

        for (int i = 0; i < EnemyNPC.All.Count; i++)
        {
            EnemyNPC npc = EnemyNPC.All[i];
            if (npc == null || !npc.IsSpawned || !npc.IsAlive || npc.BodyCollider == null) continue;
            if (_bladeSweep != null && _bladeSweep.HasAlreadyHit(npc)) continue;

            // ตรวจว่าอยู่ในวงฟันดาบใหญ่ด้านหน้า (วัดถึงผิว Collider จริง)
            Vector3 closestEdge = npc.BodyCollider.ClosestPoint(origin + Vector3.up * 1.0f);
            Vector3 toEdge = closestEdge - origin;
            if (Mathf.Abs(toEdge.y) <= 1.75f)
            {
                Vector3 flat = new Vector3(toEdge.x, 0f, toEdge.z);
                float edgeDist = flat.magnitude;
                if (edgeDist <= cleaveReach && (edgeDist <= 0.85f || Vector3.Angle(fwd, flat / edgeDist) <= cleaveHalfAngle))
                {
                    Vector3 hitDir = edgeDist > 0.01f ? (flat / edgeDist) : fwd;
                    TryHitNpc(npc, npc.BodyCollider, hasSweptContact: true, closestEdge, hitDir);
                    continue;
                }
            }

            TryHitNpc(npc, npc.BodyCollider, hasSweptContact: false, Vector3.zero, Vector3.zero);
        }

        // 3) MMO PvP Melee Check: เมื่อเปิดธง PvP ตรงกันทั้งสองฝั่ง (นอกเขตปลอดภัยหรือในลานฝึกซ้อม!)
        if (IsPvpFlagged)
            PollPvpMeleeHitsAuthority();
    }

    private bool WeaponOverlapsBody(PlayerCombat attacker)
    {
        if (_bodyCollider == null || attacker.weaponHitbox == null) return false;

        Transform w = attacker.weaponHitbox.transform;
        Transform b = _bodyCollider.transform;
        return Physics.ComputePenetration(
            attacker.weaponHitbox, w.position, w.rotation,
            _bodyCollider, b.position, b.rotation,
            out _, out _);
    }

    // ------------------------------------------------------------------ NPC interaction

    private readonly Dictionary<NetworkId, int> _lastNpcHitSequence = new Dictionary<NetworkId, int>();
    private readonly Dictionary<NetworkId, float> _lastNpcAttackTime = new Dictionary<NetworkId, float>();
    private const float NpcDamageRangeSlack = 3.5f;

    /// <summary>
    /// คำนวณดาเมจและเงื่อนไข Critical Hit แบบเน้นฝีมือ (Skill-Based Critical Rework):
    ///   - ฮิต 1 และ ฮิต 2 (Light / Heavy): ไม่ติดคริติคอลอัตโนมัติ (ตัด ComboStep == 2 Auto-Crit และตัดสุ่ม % ออกทั้งหมด)
    ///   - ติด Critical Hit เฉพาะ 3 เงื่อนไขฝีมือเท่านั้น:
    ///       1) Combo Finisher (ฮิตสุดท้าย ComboStep >= 3): Light 1.55x / Heavy 1.75x
    ///       2) Timed Parry Counter-Slash (ตีศัตรูที่ติด Stagger หรือฟันสวนภายในหน้าต่างหลัง Perfect Parry): 1.75x
    ///       3) Stealth Assassination Backstab (ลอบสังหารมอนสเตอร์ทั่วไปจากด้านหลัง): 2.50x
    /// </summary>
    public int EvaluateSkillBasedStrike(
        int baseAtk,
        PlayerAttackKind attackKind,
        int comboStep,
        bool targetIsBoss,
        bool targetIsStaggered,
        bool parryCounterWindowActive,
        out bool isCrit,
        out bool isParryCounter,
        out float appliedMultiplier)
    {
        bool isStealthStrike = attackKind == PlayerAttackKind.StealthAssassination && !targetIsBoss;
        bool isHeavyStrike = attackKind == PlayerAttackKind.HeavyCombo ||
                             attackKind == PlayerAttackKind.RunHeavyAttack ||
                             attackKind == PlayerAttackKind.JumpHeavyAttack ||
                             attackKind == PlayerAttackKind.RunJumpHeavyAttack;

        // 1) เฉพาะฮิตสุดท้ายของคอมโบ (ComboStep >= 3) เท่านั้นที่เป็น Combo Finisher CRIT
        bool isComboFinisher = comboStep >= 3 &&
                               (attackKind == PlayerAttackKind.LightCombo || attackKind == PlayerAttackKind.HeavyCombo);

        // 2) ฟันสวนกลับใส่ศัตรูที่ติด Stagger หรือภายในหน้าต่างหลังปัดป้องสมบูรณ์ (Timed Parry Counter-Slash)
        isParryCounter = !isStealthStrike && (targetIsStaggered || parryCounterWindowActive);

        // 3) รวมเงื่อนไข Critical Hit (ไม่มีการสุ่ม % และไม่มีการคริใน Combo ฮิต 1–2)
        isCrit = isStealthStrike || isComboFinisher || isParryCounter;

        if (isStealthStrike)
        {
            appliedMultiplier = stealthBackstabCritMultiplier; // 2.50x Backstab CRIT
        }
        else if (isParryCounter)
        {
            // สวนกลับหลัง Perfect Parry การันตี CRIT 2.15x สมพลังดาบใหญ่!
            appliedMultiplier = Mathf.Max(parryCounterCritMultiplier, 2.15f);
        }
        else if (isComboFinisher)
        {
            // ฮิตปิดคอมโบดาบใหญ่ (ฮิต 3): ฟันหนักและทรงพลังมหาศาลสมความช้าของท่า (Light 3 = 1.95x CRIT, Heavy = 2.25x CRIT)
            appliedMultiplier = isHeavyStrike ? 2.25f : 1.95f;
        }
        else if (isHeavyStrike)
        {
            // ท่าฟันหนักดาบใหญ่: ดาเมจหนักมหาศาล 2.15x (ช้าแต่แรงสะใจ!)
            appliedMultiplier = 2.15f;
        }
        else if (attackKind == PlayerAttackKind.RunAttack || attackKind == PlayerAttackKind.JumpAttack)
        {
            appliedMultiplier = 1.30f;
        }
        else
        {
            // ท่าฟันดาบใหญ่ฮิต 1–2: แรงขึ้นชัดเจน (1.25x -> 1.45x) ชดเชยความช้าและน้ำหนักดาบใหญ่
            appliedMultiplier = comboStep == 2 ? 1.45f : 1.25f;
        }

        return Mathf.Max(1, Mathf.RoundToInt(baseAtk * appliedMultiplier));
    }

    private void TryHitNpc(EnemyNPC npc, Collider other)
    {
        TryHitNpc(npc, other, hasSweptContact: false, Vector3.zero, Vector3.zero);
    }

    private void TryHitNpc(EnemyNPC npc, Collider other, bool hasSweptContact, Vector3 sweptHitPoint, Vector3 sweptHitDir)
    {
        if (!IsHitWindowOpen || weaponHitbox == null) return;
        if (IsInSafeZone || SafeZone.IsPointInAnySafeZone(transform.position)) return;
        if (!npc.IsSpawned || !npc.IsAlive || npc.BodyCollider == null || other != npc.BodyCollider) return;

        Vector3 bladeBase = _bladeSweep != null ? _bladeSweep.BladeBaseWorld : weaponHitbox.transform.position;
        Vector3 bladeTip = _bladeSweep != null ? _bladeSweep.BladeTipWorld : weaponHitbox.transform.position + weaponHitbox.transform.forward * 1.35f;

        Vector3 hitPoint = sweptHitPoint;
        Vector3 hitDir = sweptHitDir;

        if (!hasSweptContact)
        {
            Transform w = weaponHitbox.transform;
            Transform b = npc.BodyCollider.transform;
            bool bladeOverlap = Physics.ComputePenetration(weaponHitbox, w.position, w.rotation, npc.BodyCollider, b.position, b.rotation, out _, out _);

            if (!bladeOverlap)
            {
                // ยอมรับระยะเผื่อวงฟันดาบใหญ่ (0.65m แนวราบ + 1.15m แนวตั้งสำหรับ Slime/Goblin)
                Vector3 closestOnBody = BladeSweepDetector.ClosestPointOnColliderToSegment(npc.BodyCollider, bladeBase, bladeTip);
                Vector3 closestOnBlade = BladeSweepDetector.ClosestPointOnSegment(bladeBase, bladeTip, closestOnBody);
                Vector3 diff = closestOnBody - closestOnBlade;
                const float maxPlanarGrace = 0.65f;
                const float maxVerticalGrace = 1.15f;
                float planarSqr = diff.x * diff.x + diff.z * diff.z;
                if (planarSqr > maxPlanarGrace * maxPlanarGrace || Mathf.Abs(diff.y) > maxVerticalGrace)
                    return;

                hitPoint = closestOnBody;
            }
            else
            {
                hitPoint = BladeSweepDetector.ClosestPointOnColliderToSegment(npc.BodyCollider, bladeBase, bladeTip);
            }
        }

        if (hitDir.sqrMagnitude < 0.001f)
        {
            hitDir = npc.transform.position - transform.position;
            hitDir.y = 0f;
            hitDir = hitDir.sqrMagnitude > 0.001f ? hitDir.normalized : transform.forward;
        }

        NetworkId id = npc.Object.Id;
        if (_lastNpcHitSequence.TryGetValue(id, out int seq) && seq == CurrentSequence) return;
        _lastNpcHitSequence[id] = CurrentSequence;
        _bladeSweep?.MarkTargetHit(npc);

        int totalAtk = TotalAttackDamage;
        bool isStealthStrike = CurrentAttackKind == PlayerAttackKind.StealthAssassination && !npc.IsBoss;
        bool isHeavyStrike = CurrentAttackKind == PlayerAttackKind.HeavyCombo ||
                             CurrentAttackKind == PlayerAttackKind.RunHeavyAttack ||
                             CurrentAttackKind == PlayerAttackKind.JumpHeavyAttack ||
                             CurrentAttackKind == PlayerAttackKind.RunJumpHeavyAttack;

        bool parryWindowReady = Time.time <= _parryCounterReadyUntil;
        int finalDamage = EvaluateSkillBasedStrike(
            totalAtk,
            CurrentAttackKind,
            ComboStep,
            npc.IsBoss,
            npc.IsStaggered,
            parryWindowReady,
            out bool isCrit,
            out bool isParryCounter,
            out float appliedMult);

        // เมื่อใช้โบนัสฟันสวนกลับหลัง Perfect Parry แล้ว ให้ล้างหน้าต่างทันที (1 Perfect Parry = 1 Counter CRIT)
        if (isParryCounter && parryWindowReady)
        {
            _parryCounterReadyUntil = -100f;
        }

        _lastCombatActivityTime = Time.time;

        Debug.Log($"[PlayerCombat] Swing #{CurrentSequence} ({CurrentAttackKind}, Combo {ComboStep}, x{appliedMult:0.00}{(isCrit ? " CRIT!" : "")}{(isParryCounter ? " PARRY-COUNTER!" : "")}) hit NPC {npc.name} (id={id}) for {finalDamage} (TotalATK={totalAtk}) at {hitPoint}.");
        if (GmOneHitKill)
        {
            int lethal = Mathf.Max(finalDamage, npc.CurrentHealth);
            npc.RPC_GmInstantKill();
            HitLanded?.Invoke(npc, lethal, true);
            DetailedHitLanded?.Invoke(npc, lethal, true, ComboStep);
        }
        else
        {
            npc.RPC_TakeDamageWithCrit(finalDamage, isCrit, ComboStep, hitPoint, hitDir);
            HitLanded?.Invoke(npc, finalDamage, isCrit);
            DetailedHitLanded?.Invoke(npc, finalDamage, isCrit, ComboStep);
        }

        // ตอบสนองความหนักแน่นของการฟันฝั่งเครื่องผู้เล่น (Network-Safe Hit-Stop + Directional Camera Shake + FOV Punch)
        if (IsLocallyControlled)
        {
            float hitStopDur = isStealthStrike ? 0.090f
                : (isCrit || isHeavyStrike ? 0.068f : 0.048f);
            float shakeAmp = isStealthStrike ? 0.45f
                : (isCrit ? 0.34f : (isHeavyStrike ? 0.28f : 0.18f));
            float shakeDur = isStealthStrike ? 0.18f
                : (isCrit || isHeavyStrike ? 0.14f : 0.10f);
            float fovPunch = isStealthStrike ? -4.0f
                : (isCrit || isHeavyStrike ? -2.2f : 0f);

            TriggerLocalDirectionalHitFeedback(hitDir, hitStopDur, shakeAmp, shakeDur, fovPunch);
        }
    }

    public const float BossNpcDamageMaxRange = 42f;

    /// <summary>
    /// อนุญาตให้เฉพาะ StateAuthority ของมอนสเตอร์/บอส หรือเครื่องของเหยื่อเอง (สำหรับโปรเจกไทล์ฝั่ง local)
    /// ยิง RPC ดาเมจ/DoT ใส่ผู้เล่นได้เท่านั้น — ป้องกันผู้เล่นคนที่ 3 ยิง RPC ปลอมสังหารเพื่อนในโหมด PvE
    /// </summary>
    public static bool IsValidNpcDamageSource(PlayerRef rpcSource, PlayerRef npcAuthority, PlayerRef victimAuthority)
    {
        if (rpcSource == PlayerRef.None) return true; // local invocation inside same authority
        if (victimAuthority != PlayerRef.None && rpcSource == victimAuthority) return true;
        if (npcAuthority != PlayerRef.None && rpcSource == npcAuthority) return true;
        return npcAuthority == PlayerRef.None;
    }

    [Rpc(RpcSources.All, RpcTargets.StateAuthority)]
    public void RPC_ReceiveNpcDamage(NetworkId npcId, int patternDamageOverride = 0, RpcInfo info = default)
    {
        if (!Object.HasStateAuthority || IsDead) return;
        if (IsInSafeZone || SafeZone.IsPointInAnySafeZone(transform.position))
        {
            Debug.Log("[PlayerCombat] NPC damage blocked: player is inside Comfort Zone.");
            return;
        }

        if (Runner == null || !Runner.TryFindObject(npcId, out NetworkObject npcObject) || npcObject == null)
        {
            Debug.LogWarning($"[PlayerCombat] NPC damage rejected: object {npcId} not found.");
            return;
        }

        if (!IsValidNpcDamageSource(info.Source, npcObject.StateAuthority, Object.StateAuthority))
        {
            Debug.LogWarning($"[PlayerCombat] NPC damage rejected: unauthorized RPC source {info.Source} for NPC owned by {npcObject.StateAuthority}.");
            return;
        }

        var npc = npcObject.GetComponent<EnemyNPC>();
        if (npc == null || !npc.IsAlive)
        {
            Debug.LogWarning($"[PlayerCombat] NPC damage rejected: {npcId} is not a living EnemyNPC.");
            return;
        }

        float limit = npc.IsBoss ? BossNpcDamageMaxRange : Mathf.Max(14f, npc.AttackRange + NpcDamageRangeSlack);
        if ((npc.transform.position - transform.position).sqrMagnitude > limit * limit)
        {
            Debug.LogWarning($"[PlayerCombat] NPC damage rejected: {npc.name} out of range.");
            return;
        }

        float now = Time.time;
        float minInterval = npc.IsBoss ? Mathf.Min(0.18f, npc.AttackCooldown * 0.25f) : (npc.AttackCooldown * 0.4f);
        if (_lastNpcAttackTime.TryGetValue(npcId, out float last) && now - last < minInterval)
        {
            return;
        }
        _lastNpcAttackTime[npcId] = now;
        _lastCombatActivityTime = now;

        int maxAllowed = npc.IsBoss ? npc.ScaledAttackDamage * 2 : npc.ScaledAttackDamage + 4;
        int incoming = patternDamageOverride > 0
            ? Mathf.Clamp(patternDamageOverride, 1, maxAllowed)
            : npc.CurrentAttackDamage;
        Debug.Log($"[PlayerCombat] {npc.name} hits {name} for {incoming}.");
        ApplyIncomingDamageAuthority(incoming, npc);
    }

    public void HealSelf(int amount)
    {
        if (!_isSpawned || !Object.HasStateAuthority || IsDead || amount <= 0) return;
        int effectiveAmount = amount;
        if (IsLocallyControlled && BossStatusEffectController.LocalInstance != null && BossStatusEffectController.LocalInstance.IsCursed)
        {
            effectiveAmount = Mathf.Max(1, Mathf.RoundToInt(amount * BossStatusEffectController.LocalInstance.HealingEfficiencyMultiplier));
            FloatingDamagePopup.SpawnWarning(transform.position + Vector3.up * 2.15f,
                GameLocalization.T("CURSED (-50% HEAL)", "คำสาป (-50% ฮีล)"), new Color(0.28f, 0.96f, 0.52f, 1f), isBoss: false);
        }
        int before = NetworkHealth;
        NetworkHealth = Mathf.Min(MaxHealth, NetworkHealth + effectiveAmount);
        Debug.Log($"[PlayerCombat] Healed {NetworkHealth - before} ({before} -> {NetworkHealth}/{MaxHealth}).");
    }

    /// <summary>GM: ฟื้นฟู HP และ Stamina เต็มทันที</summary>
    public void GmFullRestore()
    {
        if (!_isSpawned || !Object.HasStateAuthority) return;
        if (IsDead)
        {
            GmReviveSelf();
            return;
        }
        NetworkHealth = MaxHealth;
        NetworkStamina = MaxStamina;
        _sprintExhaustedCooldown = false;
        HealthChanged?.Invoke(NetworkHealth, MaxHealth);
        StaminaChanged?.Invoke(NetworkStamina, MaxStamina);
    }

    /// <summary>GM: ชุบชีวิตตัวเองทันที ณ ตำแหน่งปัจจุบันพร้อม HP/Stamina เต็ม</summary>
    public void GmReviveSelf()
    {
        if (!_isSpawned || !Object.HasStateAuthority) return;
        if (_respawnRoutine != null)
        {
            StopCoroutine(_respawnRoutine);
            _respawnRoutine = null;
        }
        _lastHitSequenceByAttacker.Clear();
        NetworkHealth = MaxHealth;
        NetworkStamina = MaxStamina;
        _sprintExhaustedCooldown = false;
        _reviveInvulnerableUntil = Time.time + 2.0f;
        ApplyHealthState(forceNotify: true);
    }

    /// <summary>GM: เพิ่มแต้มสเตตัส (Stat Points) โดยตรง</summary>
    public void GmAddStatPoints(int amount)
    {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        if (!_isSpawned || !Object.HasStateAuthority || amount <= 0) return;
        NetworkUnspentStatPoints = Mathf.Clamp(NetworkUnspentStatPoints + amount, 0, 999);
        ProgressionChanged?.Invoke();
        PlayerSaveManager.RequestAutoSave("GM_AddStatPoints");
#endif
    }

    /// <summary>GM: ปรับเลเวลตัวละครตรงไปยังเป้าหมาย (1..MaxLevel — เปิดเฉพาะ Editor / Development Build เท่านั้น)</summary>
    public void GmSetLevel(int targetLevel)
    {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        if (!_isSpawned || !Object.HasStateAuthority) return;
        int clamped = Mathf.Clamp(targetLevel, 1, MaxLevel);
        int delta = clamped - NetworkLevel;
        NetworkLevel = clamped;
        if (clamped >= MaxLevel) NetworkExperience = 0;
        if (delta > 0) NetworkUnspentStatPoints += delta * StatPointsPerLevel;
        NetworkHealth = MaxHealth;
        NetworkStamina = MaxStamina;
        _sprintExhaustedCooldown = false;
        ProgressionChanged?.Invoke();
        HealthChanged?.Invoke(NetworkHealth, MaxHealth);
        StaminaChanged?.Invoke(NetworkStamina, MaxStamina);
        PlayerSaveManager.RequestAutoSave("GM_SetLevel");
#endif
    }

    // ------------------------------------------------------------------ 5. health, defense, timed parry & block stamina drain

    [Rpc(RpcSources.StateAuthority, RpcTargets.StateAuthority)]
    public void RPC_TakeDamage(int damage)
    {
        ApplyIncomingDamageAuthority(damage, attackerNpc: null);
    }

    // (ระบบ PvP Flag, PvP Equalizer, Kill Feed และ Boss Altar RPCs ถูกแยกไปไว้ที่ PlayerCombat.Pvp.cs เพื่อความเป็นระเบียบ)

    private float _lastStatusDotDamageAt = -100f;

    /// <summary>รับดาเมจต่อเนื่องจากสถานะผิดปกติ (Burn / Curse DoT) โดยตรวจแหล่งที่มา + ระยะ + คูลดาวน์ และไม่ให้กด Parry/Block กันพิษ/ไฟของตัวเอง</summary>
    [Rpc(RpcSources.All, RpcTargets.StateAuthority)]
    public void RPC_ReceiveStatusDotDamage(NetworkId sourceNpcId, int damage, RpcInfo info = default)
    {
        if (!Object.HasStateAuthority || IsDead || damage <= 0) return;
        if (Time.time - _lastStatusDotDamageAt < 0.65f) return;

        // ตรวจสอบว่า sourceNpcId เป็นศัตรูที่ยังมีชีวิตอยู่ เจ้าของถูกต้อง และอยู่ในระยะต่อสู้จริง (กันการยิง RPC หลอกข้ามแมปหรือแกล้งเพื่อน)
        if (!sourceNpcId.IsValid || Runner == null || !Runner.TryFindObject(sourceNpcId, out NetworkObject npcObj) || npcObj == null)
            return;
        if (!IsValidNpcDamageSource(info.Source, npcObj.StateAuthority, Object.StateAuthority))
            return;
        var npc = npcObj.GetComponent<EnemyNPC>();
        if (npc == null || !npc.IsSpawned || !npc.IsAlive) return;
        Vector3 delta = npc.transform.position - transform.position;
        delta.y = 0f;
        float maxRange = npc.IsBoss ? 42f : 22f;
        if (delta.magnitude > maxRange) return;

        int cappedDot = Mathf.Clamp(damage, 1, Mathf.Max(15, Mathf.RoundToInt(npc.AttackDamage * 0.55f)));
        _lastStatusDotDamageAt = Time.time;
        ApplyIncomingDamageAuthority(cappedDot, attackerNpc: null, allowParryAndBlock: false);
    }

    /// <summary>
    /// ประมวลผลดาเมจขาเข้าฝั่ง State Authority: ตรวจสอบ i-frame, Perfect Parry (ด้านหน้าเท่านั้น), Sustained Block, Defense และสถานะตาย
    /// </summary>
    private void ApplyIncomingDamageAuthority(int damage, EnemyNPC attackerNpc, bool allowParryAndBlock = true, Vector3? explicitAttackerPos = null)
    {
        if (!Object.HasStateAuthority) return;
        if (GmGodMode) return;
        if (IsDead || IsDodging || Time.time < _reviveInvulnerableUntil) return;
        if (IsInSafeZone || SafeZone.IsPointInAnySafeZone(transform.position)) return;

        _lastCombatActivityTime = Time.time;
        damage = Mathf.Clamp(damage, 0, maxDamagePerHit);
        int rawIncomingForGuard = damage;

        bool facingAttackerForGuard = true;
        Vector3? attackerPos = attackerNpc != null ? (Vector3?)attackerNpc.transform.position : explicitAttackerPos;
        if (allowParryAndBlock && attackerPos.HasValue)
        {
            Vector3 toAtk = attackerPos.Value - transform.position;
            toAtk.y = 0f;
            Vector3 fwd = transform.forward;
            fwd.y = 0f;
            if (toAtk.sqrMagnitude > 0.25f && fwd.sqrMagnitude > 0.001f)
                facingAttackerForGuard = Vector3.Angle(fwd.normalized, toAtk.normalized) <= 95f;
        }

        // 1. ตรวจสอบ Perfect Parry ก่อน (กด [F] ปัดป้องด้านหน้าทันเวลา -> ดาเมจ 0 + ฟื้นโล่ +25% + Stagger ศัตรู! ห้าม Parry ดาเมจ DoT)
        if (allowParryAndBlock && facingAttackerForGuard && IsBlocking && !IsGuardBroken && NetworkGuardDurability > 0.5f && (Time.time - _blockStartedTime <= parryWindowSeconds))
        {
            // ฟื้นฟูความคงทนโล่ +25% และโบนัส Stamina เล็กน้อยเมื่อปัดป้องสมบูรณ์!
            NetworkGuardDurability = Mathf.Min(MaxGuardDurability, NetworkGuardDurability + MaxGuardDurability * 0.25f);
            if (parryStaminaReward > 0f)
            {
                NetworkStamina = Mathf.Min(MaxStamina, NetworkStamina + parryStaminaReward);
                IsStaminaExhausted = false;
                _sprintExhaustedCooldown = false;
            }
            // รีเซ็ตคูลดาวน์ Parry สั้นลงเมื่อปัดป้องสำเร็จ และเปิดหน้าต่าง Counter-Slash CRIT (3.5 วินาที)
            _nextParryReadyTime = Time.time + 0.15f;
            _parryCounterReadyUntil = Time.time + parryCounterWindowSeconds;

            NetworkId attackerNetId = (attackerNpc != null && attackerNpc.Object != null && attackerNpc.Object.IsValid)
                ? attackerNpc.Object.Id
                : default;
            RPC_BroadcastParrySuccess(attackerNetId);

            if (attackerNpc != null && attackerNpc.IsAlive)
            {
                float distToAttacker = Vector3.Distance(transform.position, attackerNpc.transform.position);
                bool canStagger = !attackerNpc.IsBoss || distToAttacker <= 7.5f;
                if (canStagger)
                {
                    float staggerDur = attackerNpc.IsBoss ? parryBossStaggerDuration : parryEnemyStaggerDuration;
                    attackerNpc.RPC_ApplyParryStagger(staggerDur);
                }
            }

            Debug.Log($"[PlayerCombat] PERFECT PARRY! Blocked {damage} dmg cleanly (0 Guard Durability lost) from {(attackerNpc != null ? attackerNpc.name : "attacker")}.");
            return;
        }

        // 2. หักค่าป้องกันจากอุปกรณ์สวมใส่ (Armor / Shield / Pants) และบัฟ Solar Bastion [C] (-35% DMG)
        if (TotalDefense > 0)
            damage = Mathf.Max(1, damage - TotalDefense);
        if (IsSolarBastionActive)
            damage = Mathf.Max(1, Mathf.RoundToInt(damage * 0.65f));

        // 3. ตั้งการ์ดป้องกันปกติสไตล์ Where Winds Meet (ใช้ความคงทนโล่แยกตาม Tier — ป้องกันเฉพาะด้านหน้าและไม่ใช่ดาเมจ DoT)
        if (allowParryAndBlock && facingAttackerForGuard && IsBlocking && !IsGuardBroken && NetworkGuardDurability > 0.5f)
        {
            float mitigation = EffectiveBlockDamageReduction;
            damage = Mathf.Max(1, Mathf.RoundToInt(damage * (1f - mitigation)));

            // คำนวณแรงกระแทกที่หักความคงทนโล่ตามความแรงท่าโจมตี (บอสตีหนักกว่ามอนปกติ 1.30x)
            float bossImpactMult = (attackerNpc != null && attackerNpc.IsSpawned && attackerNpc.Object != null && attackerNpc.Object.IsValid && attackerNpc.IsBoss) ? 1.30f : 1.0f;
            float blockSkillMult = Mathf.Clamp(SkillBlockStaminaMultiplier, 0.5f, 1f);
            float guardCost = Mathf.Clamp(rawIncomingForGuard * 1.15f, 14f, 68f) * bossImpactMult * EndStaminaCostMultiplier * blockSkillMult;

            NetworkGuardDurability = Mathf.Max(0f, NetworkGuardDurability - guardCost);
            _nextGuardRegenTime = Time.time + 1.15f;

            if (NetworkGuardDurability <= 0.01f)
            {
                IsGuardBroken = true;
                _nextGuardRegenTime = Time.time + 2.20f;
                IsBlocking = false;
                _blockStartedTime = -100f;
                _localBlockingSent = false;
                if (_capsule != null) _capsule.SpeedMultiplier = 1f;
                UpdateBlockVfxVisual(false);
                RPC_BroadcastBlocking(false);
                RPC_BroadcastGuardBreak();
                Debug.Log($"[PlayerCombat] Guard BROKEN! Shield Tier {NetworkShieldTier} durability depleted ({guardCost:0.0} impact).");
            }
            else
            {
                // เล่นอนิเมชันรับแรงปะทะขณะตั้งการ์ด (Block Hit) บนทุกเครื่อง
                RPC_BroadcastBlockHit(damage);
            }
        }
        if (damage <= 0) return;

        NetworkHealth = Mathf.Max(0, NetworkHealth - damage);

        if (NetworkHealth <= 0 && respawnDelaySeconds > 0f && _respawnRoutine == null)
            _respawnRoutine = StartCoroutine(RespawnRoutine());
    }

    private float _reviveInvulnerableUntil = -100f;
    private const float CoopDownedReviveWindowSeconds = 15f;

    private bool HasLivingAllyInRoom()
    {
        for (int i = 0; i < All.Count; i++)
        {
            var other = All[i];
            if (other != null && other != this && other.IsSpawned && !other.IsDead &&
                PartyManager.AreSamePartyAllies(this, other))
                return true;
        }
        return false;
    }

    private IEnumerator RespawnRoutine()
    {
        bool coopMode = HasLivingAllyInRoom();
        float waitDur = coopMode ? CoopDownedReviveWindowSeconds : respawnDelaySeconds;

        if (IsLocallyControlled && coopMode)
        {
            PlayerStatusHud.Instance?.ShowToast(
                $"DOWNED! Allies can [Hold G] to Revive you ({waitDur:0}s)  |  Press [R] to Respawn now",
                new Color(1f, 0.42f, 0.30f),
                5.0f);
        }

        float elapsed = 0f;
        while (elapsed < waitDur)
        {
            // หากเพื่อนชุบชีวิตสำเร็จระหว่างรอ ให้หยุดการเกิดใหม่ทันที
            if (!_isSpawned || !IsDead)
            {
                _respawnRoutine = null;
                yield break;
            }
            if (IsLocallyControlled && coopMode && elapsed >= 1.5f)
            {
                var kb = Keyboard.current;
                if (kb != null && kb.rKey.wasPressedThisFrame && !GameplayInput.IsBlocked)
                    break;
            }
            elapsed += Time.deltaTime;
            yield return null;
        }

        _respawnRoutine = null;
        if (!_isSpawned || !Object.HasStateAuthority || !IsDead) yield break;

        TeleportToSpawn();
        _lastHitSequenceByAttacker.Clear();
        NetworkStamina = MaxStamina;
        IsStaminaExhausted = false;
        _sprintExhaustedCooldown = false;
        NetworkGuardDurability = MaxGuardDurability;
        IsGuardBroken = false;
        _attackActionLockUntil = -100f;
        NetworkBastionUntil = -100f;
        IsPvpFlagged = false;
        PvpDisableReadyAt = 0f;
        _reviveInvulnerableUntil = Time.time + 3.5f;
        NetworkHealth = MaxHealth;
    }

    private void TeleportToSpawn()
    {
        Vector3 fallbackSafe = SafeZone.Instance != null ? SafeZone.Instance.ReconnectSpawnPosition : _spawnPosition;
        // หากผู้เล่นปลดล็อกหินเทเลพอร์ตใกล้จุดตายไว้แล้ว ให้เกิดที่หินใกล้สุดแทนการเดินไกลจากเมือง
        Vector3 dest = TeleportWaystone.ResolveBestRespawnPosition(transform.position, fallbackSafe);
        TeleportTo(dest);
    }

    /// <summary>
    /// รับคำสั่งชุบชีวิตกลางไฟต์จากเพื่อนร่วมห้อง (กด [G] ค้าง 2.5 วินาที) -> ฟื้นตรงจุดเดิม 50% HP + 100% Stamina + อมตะสั้น 2.5 วิ
    /// ตรวจสอบระยะประชิดและสถานะมีชีวิตของผู้ชุบฝั่ง Authority เพื่อป้องกันการยิง RPC ชุบข้ามแมป
    /// </summary>
    [Rpc(RpcSources.All, RpcTargets.StateAuthority)]
    public void RPC_ReviveByAlly(NetworkString<_32> rescuerName, RpcInfo info = default)
    {
        if (!_isSpawned || !Object.HasStateAuthority || !IsDead) return;

        // ตรวจสอบว่าผู้ส่งคำสั่งชุบยังมีชีวิต อยู่ใกล้ตัวจริง (เผื่อ Lag 6.5m) และเป็นเพื่อนร่วมปาร์ตี้เท่านั้น!
        if (info.Source != PlayerRef.None)
        {
            PlayerCombat rescuer = PartyManager.FindCombatByRef(info.Source);
            if (rescuer == null || rescuer.IsDead || !PartyManager.AreSamePartyAllies(rescuer, this)) return;
            Vector3 diff = rescuer.transform.position - transform.position;
            diff.y = 0f;
            if (diff.magnitude > 6.5f) return;
        }

        if (_respawnRoutine != null)
        {
            StopCoroutine(_respawnRoutine);
            _respawnRoutine = null;
        }

        _lastHitSequenceByAttacker.Clear();
        NetworkStamina = MaxStamina;
        IsStaminaExhausted = false;
        _sprintExhaustedCooldown = false;
        NetworkGuardDurability = MaxGuardDurability;
        IsGuardBroken = false;
        _attackActionLockUntil = -100f;
        NetworkBastionUntil = -100f;
        _reviveInvulnerableUntil = Time.time + 2.5f;
        NetworkHealth = Mathf.Max(1, Mathf.RoundToInt(MaxHealth * 0.50f));

        string helper = rescuerName.ToString();
        if (IsLocallyControlled)
        {
            PlayerStatusHud.Instance?.ShowToast(
                $"Revived by {(string.IsNullOrEmpty(helper) ? "Ally" : helper)}! (50% HP restored)",
                new Color(0.32f, 0.98f, 0.72f),
                3.0f);
        }
        Debug.Log($"[PlayerCombat] {name} revived on-spot by '{helper}' at {NetworkHealth}/{MaxHealth} HP.");
    }

    /// <summary>
    /// ส่งสัญญาณระบบปาร์ตี้ (Invite / Accept / Decline / Leave / SyncMember / Kick / Promote) ข้ามเครื่องผ่าน Photon Fusion Shared Mode
    /// </summary>
    [Rpc(RpcSources.All, RpcTargets.StateAuthority)]
    public void RPC_PartySignal(int actionType, int partyId, PlayerRef senderRef, NetworkString<_32> senderName, RpcInfo info = default)
    {
        if (!_isSpawned || !Object.HasStateAuthority) return;
        var action = (PartySignalAction)actionType;
        if (info.Source != PlayerRef.None)
        {
            if (action == PartySignalAction.Kick ||
                action == PartySignalAction.PromoteLeader ||
                action == PartySignalAction.SyncMember)
            {
                if (PartyManager.Instance != null && PartyManager.Instance.IsInParty &&
                    PartyManager.Instance.PartyLeader != PlayerRef.None &&
                    info.Source != PartyManager.Instance.PartyLeader)
                    return;
            }
            else if (senderRef != PlayerRef.None && info.Source != senderRef)
            {
                return;
            }
        }
        PartyManager.EnsureExists().HandleNetworkSignal(action, partyId, senderRef, senderName.ToString());
    }

    /// <summary>
    /// ส่งข้อความแชทหรือ Quick Ping ถึงผู้เล่นทุกคนในห้องผ่าน Photon Fusion Shared Mode
    /// (ใช้ NetworkString&lt;_64&gt; ขนาด 264 ไบต์ เพื่อให้ต่ำกว่าเพดาน RPC 512 ไบต์ของ Fusion 2 เสมอ)
    /// </summary>
    [Rpc(RpcSources.InputAuthority, RpcTargets.All)]
    public void RPC_BroadcastCoopChat(NetworkString<_64> message, int channelType)
    {
        if (!_isSpawned) return;
        string sender = PartyManager.GetDisplayName(this);
        CoopChatUI.ReceiveNetworkMessage(sender, message.ToString(), channelType, Object.StateAuthority);
    }

    public enum SharedPotionRejectReason : byte
    {
        None = 0,
        TargetDead = 1,
        TargetFullHp = 2,
        OutOfRange = 3,
        NotInParty = 4,
        SenderDead = 5
    }

    /// <summary>
    /// รับยาฟื้นพลังชีวิต (Healing Potion) ที่เพื่อนร่วมปาร์ตี้แบ่งปันให้จากระยะใกล้ (<= 20m) บนฝั่ง StateAuthority
    /// หากรับไม่สำเร็จ (เลือดเต็ม / ล้ม / เกินระยะ / หลุดปาร์ตี้) จะยิง RPC คืนยาให้ผู้ส่งอัตโนมัติ
    /// </summary>
    [Rpc(RpcSources.All, RpcTargets.StateAuthority)]
    public void RPC_ReceiveSharedPotion(NetworkString<_32> senderName, int healAmount, RpcInfo info = default)
    {
        if (!_isSpawned || !Object.HasStateAuthority) return;

        PlayerCombat sender = info.Source != PlayerRef.None ? PartyManager.FindCombatByRef(info.Source) : null;
        if (Runner != null && Runner.IsRunning && sender == null) return;

        if (IsDead)
        {
            SendSharedPotionRefund(sender, SharedPotionRejectReason.TargetDead);
            return;
        }
        if (NetworkHealth >= MaxHealth)
        {
            SendSharedPotionRefund(sender, SharedPotionRejectReason.TargetFullHp);
            return;
        }
        if (sender != null)
        {
            if (sender.IsDead)
            {
                SendSharedPotionRefund(sender, SharedPotionRejectReason.SenderDead);
                return;
            }
            Vector3 delta = sender.transform.position - transform.position;
            delta.y = 0f;
            if (delta.magnitude > 20f)
            {
                SendSharedPotionRefund(sender, SharedPotionRejectReason.OutOfRange);
                return;
            }
            bool sameParty = (NetworkPartyId != 0 && sender.NetworkPartyId == NetworkPartyId) ||
                             (PartyManager.Instance != null && PartyManager.Instance.IsInParty && PartyManager.Instance.IsPartyMember(info.Source));
            if (!sameParty)
            {
                SendSharedPotionRefund(sender, SharedPotionRejectReason.NotInParty);
                return;
            }
        }

        int healed = Mathf.Clamp(healAmount, 15, Mathf.Max(40, MaxHealth));
        HealSelf(healed);
        GameAudioManager.Play(GameSfxCue.ShopBuy);
        string from = string.IsNullOrWhiteSpace(senderName.ToString()) ? "Ally" : senderName.ToString();
        PlayerStatusHud.Instance?.ShowToast(
            GameLocalization.Tf("♥ {0} shared a Healing Potion with you! (+{1} HP)", "♥ {0} แบ่งยาฟื้นพลังให้คุณ! (+{1} HP)", from, healed),
            new Color(0.35f, 0.96f, 0.65f), 2.8f);
    }

    private void SendSharedPotionRefund(PlayerCombat sender, SharedPotionRejectReason reason)
    {
        if (sender == null || !sender.IsSpawned) return;
        sender.RPC_RefundSharedPotion(PartyManager.GetDisplayName(this), (byte)reason);
    }

    /// <summary>
    /// คืน Healing Potion 1 ขวดให้ผู้ส่งเมื่อเพื่อนรับยาไม่สำเร็จ (ตรวจตั๋ว pending share เพื่อกันการปั๊มยา)
    /// </summary>
    [Rpc(RpcSources.All, RpcTargets.StateAuthority)]
    public void RPC_RefundSharedPotion(NetworkString<_32> allyName, byte reasonCode, RpcInfo info = default)
    {
        if (!_isSpawned || !Object.HasStateAuthority || !IsLocallyControlled) return;
        if (info.Source == PlayerRef.None) return;

        var inv = InventoryManager.Local;
        if (inv == null || !inv.TryRefundSharedPotionFromAlly(info.Source.RawEncoded))
            return;
        RecordLocalSupportAction(-1);

        string who = string.IsNullOrWhiteSpace(allyName.ToString()) ? GameLocalization.T("your ally", "เพื่อน") : allyName.ToString();
        string reasonText = (SharedPotionRejectReason)reasonCode switch
        {
            SharedPotionRejectReason.TargetFullHp => GameLocalization.Tf("↩ Returned Healing Potion — {0}'s HP is already full.", "↩ คืนยาฟื้นพลังแล้ว — เลือดของ {0} เต็มอยู่แล้ว", who),
            SharedPotionRejectReason.TargetDead => GameLocalization.Tf("↩ Returned Healing Potion — {0} went down.", "↩ คืนยาฟื้นพลังแล้ว — {0} ล้มลงก่อนได้รับยา", who),
            SharedPotionRejectReason.OutOfRange => GameLocalization.Tf("↩ Returned Healing Potion — {0} moved out of range (20m).", "↩ คืนยาฟื้นพลังแล้ว — {0} อยู่นอกระยะ 20 ม.", who),
            SharedPotionRejectReason.NotInParty => GameLocalization.T("↩ Returned Healing Potion — no longer in the same party.", "↩ คืนยาฟื้นพลังแล้ว — ไม่ได้อยู่ในปาร์ตี้เดียวกัน"),
            _ => GameLocalization.T("↩ Returned Healing Potion — share could not complete.", "↩ คืนยาฟื้นพลังแล้ว — ไม่สามารถส่งยาให้เพื่อนได้")
        };
        PlayerStatusHud.Instance?.ShowToast(reasonText, new Color(0.95f, 0.82f, 0.42f), 2.8f);
    }

    public void TeleportTo(Vector3 targetPosition)
    {
        if (_capsule != null)
        {
            _capsule.TeleportCharacter(targetPosition);
            return;
        }
        if (_rb != null && !_rb.isKinematic)
        {
            _rb.position = targetPosition;
            _rb.linearVelocity = Vector3.zero;
            _rb.angularVelocity = Vector3.zero;
        }
        transform.position = targetPosition;
        if (_networkTransform != null) _networkTransform.Teleport(targetPosition, transform.rotation);
    }

    private void OnHealthChanged()
    {
        ApplyHealthState(forceNotify: false);
    }

    private void ApplyHealthState(bool forceNotify)
    {
        if (!_isSpawned) return;

        int health = NetworkHealth;
        bool dead = health <= 0;

        if (!forceNotify && health < _lastHealthValue && !dead)
        {
            if (!(IsSkillCasting && HasSkillLightPoise))
                _animationDriver?.PlayHitReaction();
            if (enableCameraShake && IsLocallyControlled)
                PlayerFollowCamera.ShakeActive(0.13f, 0.11f);
        }
        _lastHealthValue = health;

        HealthChanged?.Invoke(health, MaxHealth);

        if (!forceNotify && dead == _lastDeadState) return;
        _lastDeadState = dead;

        if (_capsule != null)
        {
            _capsule.MovementLocked = dead;
            if (dead) _capsule.SpeedMultiplier = 1f;
        }

        if (dead)
        {
            if (Object.HasStateAuthority)
            {
                if (IsBlocking) IsBlocking = false;
                if (IsWeaponDrawn) IsWeaponDrawn = false;
            }
            _parryCounterReadyUntil = -100f;
            UpdateBlockVfxVisual(false);
            if (_hitWindowRoutine != null) { StopCoroutine(_hitWindowRoutine); _hitWindowRoutine = null; }
            CloseHitWindow();
            _bufferedUntil = -1f;
            GetComponent<PlayerSkillController>()?.ForceCancelActiveCast("Player Died");
        }

        // ในโหมด Co-op คงการมองเห็นตัวละครที่ล้มอยู่กับพื้นไว้เพื่อให้เพื่อนมองเห็นและเดินมากด [G] ค้างชุบชีวิตได้
        if (_capsule != null) _capsule.SetBodyVisible(!dead || HasLivingAllyInRoom());
        _animationDriver?.SetDead(dead);

        DeathStateChanged?.Invoke(dead);
    }

    // ------------------------------------------------------------------ debug

#if UNITY_EDITOR || DEVELOPMENT_BUILD
    private void OnGUI()
    {
        if (!showDebugHud || !_isSpawned || !IsLocallyControlled) return;

        float cd = Mathf.Max(0f, _nextLocalAttackTime - Time.time);
        GUI.Box(new Rect(10f, 10f, 310f, 96f), GUIContent.none);
        string lvDisplay = IsMaxLevel
            ? $"Lv.{MaxLevel} (MAX)"
            : $"Lv.{NetworkLevel} (EXP {NetworkExperience}/{ExpToNextLevel})";
        GUI.Label(new Rect(18f, 14f, 296f, 88f),
            $"{lvDisplay}  StatPts: {NetworkUnspentStatPoints}\n" +
            $"HP {NetworkHealth}/{MaxHealth}   STA {NetworkStamina:0}/{MaxStamina:0}   ATK {TotalAttackDamage}   DEF {TotalDefense}\n" +
            $"STR {StatPointsSTR}  VIT {StatPointsVIT}  END {StatPointsEND}  AGI {StatPointsAGI}  |  {(IsInCombat ? "IN COMBAT" : "COMBAT READY")}\n" +
            $"Cooldown {cd:0.00}s   Combo {ComboStep}   Block {(IsBlocking ? "ON" : "off")}");
    }

    private void OnDrawGizmosSelected()
    {
        if (weaponHitbox == null) return;
        Gizmos.color = IsHitWindowOpen ? Color.red : new Color(1f, 0.6f, 0f, 0.6f);
        Gizmos.matrix = weaponHitbox.transform.localToWorldMatrix;
        if (weaponHitbox is SphereCollider s) Gizmos.DrawWireSphere(s.center, s.radius);
        else if (weaponHitbox is BoxCollider bx) Gizmos.DrawWireCube(bx.center, bx.size);
    }
#endif
}

