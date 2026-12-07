using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// ตัวเชื่อมระบบเอฟเฟกต์อัตโนมัติ (Zero-Edit Runtime VFX Auto-Integrator)
/// - ทำงานทั้งหมดจากในโฟลเดอร์ Assets/yeen VFX โดยไม่ต้องแก้ไขโค้ดเกมหลักของเพื่อนแม้แต่บรรทัดเดียว
/// - เชื่อมเอฟเฟกต์ครบทั้ง 13 ระบบเข้ากับ PlayerCombat, CombatHud, EnemyNPC/MonsterEnemyNPC, InventoryManager, LootChest และ LocalPersonalLoot:
///   1) ฟันดาบสายลม (SwordWindSlashVFX — ออโต้จาก VfxPlayerAutoBinder)
///   2) วิ่งลมระดับขา (RunWindSlipstream — ซิงก์ 3-Player Co-op)
///   3) กลิ้งหลบลมระดับขา (MMODodgeSmokeController — ซิงก์ 3-Player Co-op)
///   4) บล็อคโล่พลังงานวงกลม 3 มิติ (MMOBlockParryController — ซิงก์ 3-Player Co-op)
///   5) ตีบล็อคแตกโล่กระจาย 4 เลเยอร์ (MMOGuardBreakVFX — ผูก PlayerCombat.GuardBroken ทุกผู้เล่น)
///   6) ยาฮีลหิ้งห้อยเขียว (MMOHealingPotionVFX — กรอง SafeZone Regen)
///   7) ยาสเตมิน่าผีเสื้อฟ้า (MMOStaminaPotionVFX)
///   8) เลเวลอัพเสาแสงทองลอยหาย (MMOLevelUpController)
///   9) ตัวเลขคอมโบไร้กรอบจังหวะหัวใจ (MMOHeartbeatComboUI — ไม่มีแรงก์ C-SSS)
///  10) โจมตีโดนมอนสเตอร์ 4 เลเยอร์ + มอนกระพริบสีแดง-ส้ม 0.09s (MMOWeaponHitImpactVFX)
///  11) คริติคอลฟันสีแดงขนาดใหญ่ + มอนกระพริบแสง (MMOCriticalHitVFX)
///  12) เลือดมอนสเตอร์/บอสตาย (MMOMonsterDeathBloodVFX — ไม่ซ้ำกับ MonsterEnemyNPC + ตัดระยะไกล)
///  13) เปิดหีบสมบัติแสงทอง 4 เลเยอร์ + เส้นแสงไอเทมลอยโค้งตามระดับความหายากแล้วจางหายเมื่อตกพื้น (MMOTreasureChestController)
/// - ปิดปุ่มทดสอบที่อาจชนกับปุ่มเกมจริงทั้งหมด (เช่น 1, 2, B, Y, H, V, L, Space, คลิกซ้าย/ขวา) เพื่อไม่รบกวนการควบคุมของเพื่อน
/// </summary>
[AddComponentMenu("yeen VFX/00. [Auto System] ตัวเชื่อมเอฟเฟกต์อัตโนมัติทั้งหมด (Yeen VFX Auto Integrator)")]
[DisallowMultipleComponent]
public sealed class YeenVFXAutoIntegrator : MonoBehaviour
{
    private static YeenVFXAutoIntegrator _instance;

    // Reflection cache สำหรับซ่อนข้อความ COMBO แบบเก่ากลางจอของ CombatHud (ไม่แก้ไฟล์ CombatHud.cs ของเพื่อน)
    private static readonly FieldInfo CombatHudComboField =
        typeof(CombatHud).GetField("_combo", BindingFlags.Instance | BindingFlags.NonPublic);

    // State ติดตาม Local Player
    private PlayerCombat _boundLocalPlayer;
    private CombatHud _cachedLocalCombatHud;
    private float _localPlayerBoundAtTime = -10f;
    private int _lastHealth = -1;
    private int _lastMaxHealth = -1;
    private float _lastStamina = -1f;
    private float _lastMaxStamina = -1f;
    private int _lastKnownLevel = -1;
    private float _suppressPotionVfxUntil = -10f;

    // State ติดตามตัวละครทั้งหมด มอนสเตอร์ หีบสมบัติ ไอเทมจากหีบ และดาเมจคริติคอล
    private readonly HashSet<PlayerCombat> _configuredPlayers = new HashSet<PlayerCombat>();
    private readonly HashSet<GameObject> _hiddenLegacyBlockDomes = new HashSet<GameObject>();
    private readonly Dictionary<PlayerCombat, Action> _guardBreakHandlers = new Dictionary<PlayerCombat, Action>();
    private readonly Dictionary<PlayerCombat, Action<PlayerAttackKind, int>> _mageAttackHandlers = new Dictionary<PlayerCombat, Action<PlayerAttackKind, int>>();
    private readonly Dictionary<PlayerSkillController, Action<SkillSlotIndex, bool>> _mageSkillQHandlers = new Dictionary<PlayerSkillController, Action<SkillSlotIndex, bool>>();
    private readonly List<PlayerCombat> _playerCleanupBuffer = new List<PlayerCombat>(8);
    private readonly List<PlayerSkillController> _skillCtrlCleanupBuffer = new List<PlayerSkillController>(8);

    private readonly HashSet<EnemyNPC> _trackedAliveEnemies = new HashSet<EnemyNPC>();
    private readonly HashSet<EnemyNPC> _configuredAttackVfxEnemies = new HashSet<EnemyNPC>();
    private readonly HashSet<Animator> _configuredBossSpecialAnimators = new HashSet<Animator>();
    private readonly HashSet<MonsterEnemyNPC> _trackedGuardingMonsters = new HashSet<MonsterEnemyNPC>();
    private readonly List<EnemyNPC> _enemyCleanupBuffer = new List<EnemyNPC>(32);
    private readonly List<MonsterEnemyNPC> _monsterGuardCleanupBuffer = new List<MonsterEnemyNPC>(16);

    private readonly HashSet<FloatingDamagePopup> _processedPopups = new HashSet<FloatingDamagePopup>();
    private readonly List<FloatingDamagePopup> _popupCleanupBuffer = new List<FloatingDamagePopup>(32);

    private readonly Dictionary<LootChest, ChestTrackState> _trackedChests = new Dictionary<LootChest, ChestTrackState>();
    private readonly List<LootChest> _chestCleanupBuffer = new List<LootChest>(16);

    private readonly HashSet<LocalPersonalLoot> _seenPersonalLoot = new HashSet<LocalPersonalLoot>();
    private readonly List<LocalPersonalLoot> _lootCleanupBuffer = new List<LocalPersonalLoot>(32);
    private readonly List<RecentOpenedChestWindow> _recentOpenedChests = new List<RecentOpenedChestWindow>(4);
    private readonly HashSet<ArcaneProjectile> _skinnedArcaneProjectiles = new HashSet<ArcaneProjectile>();

    private float _nextSlowScanTime = 0f;
    private bool _sceneAnimatorScanDoneForCurrentScene;
    internal static bool IsAppQuittingOrSceneUnloading { get; private set; }

    private sealed class ChestTrackState
    {
        public MMOTreasureChestController vfx;
        public bool wasOpened;
    }

    private sealed class RecentOpenedChestWindow
    {
        public Vector3 mouthPosition;
        public float expiresAt;
        public int launchedCount;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStaticInstance()
    {
        _instance = null;
        IsAppQuittingOrSceneUnloading = false;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Bootstrap()
    {
        if (_instance != null) return;

        GameObject go = new GameObject("[YeenVFX_AutoIntegrator]");
        DontDestroyOnLoad(go);
        _instance = go.AddComponent<YeenVFXAutoIntegrator>();
    }

    private void Awake()
    {
        if (_instance != null && _instance != this)
        {
            Destroy(gameObject);
            return;
        }
        _instance = this;
        IsAppQuittingOrSceneUnloading = false;
        CombatHud.SuppressLegacyComboDisplay = true;
        ArcaneProjectile.SuppressBuiltinVisuals = true;
        ArcaneProjectile.ProjectileSpawned += HandleArcaneProjectileSpawned;
        PlayerSkillController.SuppressBuiltinMageSkillVfx = true;
        PlayerSkillController.ElaraSkillVfxTriggered += HandleElaraSkillVfxBroadcasted;
        BossVfxFactory.LegacyBossVfxCreated += YeenBossLegacyVFXReplacer.HandleBossVfxCreatedEvent;
        SceneManager.sceneLoaded += OnSceneLoaded;
        SceneManager.sceneUnloaded += OnSceneUnloaded;
    }

    private void OnApplicationQuit()
    {
        IsAppQuittingOrSceneUnloading = true;
    }

    private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        IsAppQuittingOrSceneUnloading = false;
        _sceneAnimatorScanDoneForCurrentScene = false;
    }

    private void OnSceneUnloaded(Scene scene)
    {
        IsAppQuittingOrSceneUnloading = true;
        _scannedBossSpecialEnemies.Clear();
    }

    private void OnDestroy()
    {
        ArcaneProjectile.ProjectileSpawned -= HandleArcaneProjectileSpawned;
        ArcaneProjectile.SuppressBuiltinVisuals = false;
        PlayerSkillController.ElaraSkillVfxTriggered -= HandleElaraSkillVfxBroadcasted;
        PlayerSkillController.SuppressBuiltinMageSkillVfx = false;
        BossVfxFactory.LegacyBossVfxCreated -= YeenBossLegacyVFXReplacer.HandleBossVfxCreatedEvent;
        SceneManager.sceneLoaded -= OnSceneLoaded;
        SceneManager.sceneUnloaded -= OnSceneUnloaded;
        UnbindLocalPlayer();
        UnbindAllSharedGuardBreakHandlers();
        if (_instance == this) _instance = null;
    }

    private void LateUpdate()
    {
        // 1. ตรวจสอบ Local Player และผู้เล่นทั้งหมดในห้อง Co-op (สแกนทุก 0.25 วินาทีเพื่อประหยัด CPU)
        if (Time.unscaledTime >= _nextSlowScanTime)
        {
            _nextSlowScanTime = Time.unscaledTime + 0.25f;
            SyncAllPlayersVFX();
            SyncAllEnemiesAttackVFX();
            SyncAllBossSpecialVFX();
            SyncLocalPlayerBinding();
            CleanupDestroyedTrackingEntries();
        }

        // 2. ซ่อนโดมบล็อคเดิมของ PlayerCombat เพื่อให้เห็นโล่พลังงานวงกลม 3 มิติของเราชัดเจนเพียงอันเดียว
        HideLegacyBlockDomeRenderers();

        // 3. ตรวจจับเลเวลอัพ (สำรองกรณี NetworkLevel ซิงก์ผ่าน OnChangedRender)
        CheckLocalLevelUp();

        // 4. ตรวจจับคริติคอล (Giant Red Slash) และซ่อนข้อความ COMBO เก่าไม่ให้ซ้อนทับคอมโบไร้กรอบใหม่
        PollCriticalPopups();
        SuppressLegacyCombatHudComboText();

        // 5. ตรวจจับมอนสเตอร์และบอสตาย (รองรับทั้ง EnemyNPC เดิม และ MonsterEnemyNPC Orc ใหม่)
        PollEnemyDeaths();

        // 6. ตรวจจับการเปิดหีบสมบัติ (LootChest -> แสงทอง 4 เลเยอร์ + เส้นแสงไอเทมลอยโค้งตามระดับความหายาก)
        PollLootChests();
        PollRecentChestLootArcs();

        // 7. เก็บตกกระสุนเวท (ArcaneProjectile.All — Zero-GC) — ลบ SuppressLegacyElaraMageVFX() ที่ยิง FindObjectsByType<MeshRenderer> ทุกเฟรมออก 100%!
        if (ArcaneProjectile.All.Count > 0)
            PollMageArcaneProjectilesToFireballVFX();

        // 8. จัดการเอฟเฟกต์บอสเก่าแบบ Event-Driven + Throttled fallback (แทน FindObjectsByType ทุกเฟรม)
        YeenBossLegacyVFXReplacer.TickReplaceLegacyBossVFX();
    }

    // ================================================================================================
    // 1. ติดตั้งเอฟเฟกต์พื้นฐานให้ผู้เล่นทุกคน (วิ่งระดับขา / โล่วงกลม / กลิ้งระดับขา / ตีบล็อคแตก 4 เลเยอร์)
    // ================================================================================================
    private void SyncAllPlayersVFX()
    {
        var allPlayers = PlayerCombat.All;
        for (int i = 0; i < allPlayers.Count; i++)
        {
            PlayerCombat p = allPlayers[i];
            if (p == null || !p.IsSpawned) continue;

            if (_configuredPlayers.Contains(p)) continue;
            _configuredPlayers.Add(p);

            AttachSharedPlayerVFX(p);
        }
    }

    private void AttachSharedPlayerVFX(PlayerCombat player)
    {
        try
        {
            // A. เอฟเฟกต์วิ่งลมระดับขา (RunWindSlipstream — ซิงก์ Co-op 3 ผู้เล่น)
            if (player.GetComponent<RunWindSlipstream>() == null)
            {
                player.gameObject.AddComponent<RunWindSlipstream>();
            }

            // B. เอฟเฟกต์บล็อคโล่พลังงานวงกลม 3 มิติ (ซิงก์เฉพาะกับ PlayerCombat.IsBlocking เพื่อไม่ขัดกับ SafeZone / Stamina / ชักดาบ)
            MMOBlockParryController blockVfx = player.GetComponent<MMOBlockParryController>();
            if (blockVfx == null)
            {
                blockVfx = player.gameObject.AddComponent<MMOBlockParryController>();
            }
            blockVfx.syncWithPlayerCombat = true;
            blockVfx.allowRightMouseGuard = false;
            blockVfx.showDebugHUD = false;

            // C. เอฟเฟกต์กลิ้งหลบสายลมระดับขา (ซิงก์เฉพาะกับสถานะ Dash/Dodge/Roll จริง ไม่ลั่นตอนกระโดดหรือพิมพ์แชท)
            MMODodgeSmokeController dodgeVfx = player.GetComponent<MMODodgeSmokeController>();
            if (dodgeVfx == null)
            {
                dodgeVfx = player.gameObject.AddComponent<MMODodgeSmokeController>();
            }
            dodgeVfx.syncWithCharacterRollAndDash = true;
            dodgeVfx.autoDetectAnimatorRollState = true;
            dodgeVfx.enableDirectKeyTrigger = false;
            dodgeVfx.showDebugHUD = false;

            // D. เอฟเฟกต์ตีบล็อคแตกโล่กระจาย 4 เลเยอร์ (MMOGuardBreakVFX — ผูก Event PlayerCombat.GuardBroken)
            MMOGuardBreakVFX guardBreakVfx = player.GetComponent<MMOGuardBreakVFX>();
            if (guardBreakVfx == null)
            {
                guardBreakVfx = player.gameObject.AddComponent<MMOGuardBreakVFX>();
            }
            guardBreakVfx.enableTestHotkey = false;
            guardBreakVfx.showDebugHUD = false;
            guardBreakVfx.enableCameraShake = false; // PlayerCombat.RPC_BroadcastGuardBreak สั่น PlayerFollowCamera ให้อยู่แล้ว
            guardBreakVfx.isLocalPlayerOwner = player.IsLocallyControlled;
            if (player.IsLocallyControlled)
            {
                guardBreakVfx.SetAsPrimaryLocalController();
            }

            if (!_guardBreakHandlers.ContainsKey(player))
            {
                PlayerCombat capturedPlayer = player;
                Action handler = () => HandlePlayerGuardBroken(capturedPlayer);
                capturedPlayer.GuardBroken += handler;
                _guardBreakHandlers.Add(capturedPlayer, handler);
            }

            // E. เอฟเฟกต์ลูกไฟโจมตีปกติของจอมเวท (MMOMageFireballVFX — ซิงก์ผ่าน PlayerCombat.AttackPerformed, คูลดาวน์ 1.25s)
            MMOMageFireballVFX mageFireball = player.GetComponent<MMOMageFireballVFX>();
            if (mageFireball == null)
            {
                mageFireball = player.gameObject.AddComponent<MMOMageFireballVFX>();
            }
            mageFireball.ConfigureForLiveMageNormalAttack(player.IsLocallyControlled, 1.25f);

            if (!_mageAttackHandlers.ContainsKey(player))
            {
                PlayerCombat capturedPlayer = player;
                Action<PlayerAttackKind, int> atkHandler = (kind, comboStep) => HandleMageNormalAttackPerformed(capturedPlayer, kind, comboStep);
                capturedPlayer.AttackPerformed += atkHandler;
                _mageAttackHandlers.Add(capturedPlayer, atkHandler);
            }

            // F. ติดตั้งคอมโพเนนต์เอฟเฟกต์จอมเวทย์สกิล Q (แท่นน้ำแข็ง 4 เลเยอร์) และสกิล X (อุกกาบาตหิน 1+4 ลูก) ล่วงหน้า
            // (การยิงเอฟเฟกต์จริงซิงก์ผ่าน Event PlayerSkillController.ElaraSkillVfxTriggered ครบทั้ง Local + Remote Co-op!)
            PlayerSkillController skillCtrl = player.GetComponent<PlayerSkillController>();
            if (skillCtrl != null && (skillCtrl.CharacterIdentity == CharacterIdentityId.Elara || player.ActiveClass == CombatClassType.Magic))
            {
                MMOMageIceSpikesSkillVFX iceQ = player.GetComponent<MMOMageIceSpikesSkillVFX>() ?? player.gameObject.AddComponent<MMOMageIceSpikesSkillVFX>();
                iceQ.ConfigureForLiveMageSkillQ(player.IsLocallyControlled);

                MMOMageSkillXStoneMeteorVFX meteorX = player.GetComponent<MMOMageSkillXStoneMeteorVFX>() ?? player.gameObject.AddComponent<MMOMageSkillXStoneMeteorVFX>();
                meteorX.ConfigureForLiveMageSkillX(player.IsLocallyControlled);
            }

            // G. Pre-warm ไฟล์เท็กซ์เจอร์/Shader/Prefab VFX ทีละ 1 รายการต่อเฟรมตอนเกิด เพื่อไม่ให้กระตุกในจังหวะตีครั้งแรก!
            if (player.IsLocallyControlled && !_didPrewarmCombatVfx)
            {
                _didPrewarmCombatVfx = true;
                player.StartCoroutine(PrewarmCombatVfxStaggered(player));
            }
        }
        catch (Exception ex)
        {
            Debug.LogWarning($"[YeenVFXAutoIntegrator] Skipped shared VFX on {player.name}: {ex.Message}");
        }
    }

    private static bool _didPrewarmCombatVfx;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetPrewarmFlag() { _didPrewarmCombatVfx = false; }

    private static System.Collections.IEnumerator PrewarmCombatVfxStaggered(PlayerCombat player)
    {
        yield return null;
        const System.Reflection.BindingFlags BF = System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Static;
        // 1. Pre-load Sword wind slash prefab
        try { Resources.Load<GameObject>("VFX/VFX_WindBladeSlash"); } catch { }
        yield return null;
        // 2. Pre-warm MMOWeaponHitImpactVFX fallback textures/materials
        try
        {
            var hitVfx = FindAnyObjectByType<MMOWeaponHitImpactVFX>();
            if (hitVfx != null)
                typeof(MMOWeaponHitImpactVFX).GetMethod("EnsureFallbackAssets", BF)?.Invoke(hitVfx, null);
        }
        catch { }
        yield return null;
        // 3. Pre-warm MMOCriticalHitVFX runtime host & fallback textures/materials
        try
        {
            var critVfx = FindAnyObjectByType<MMOCriticalHitVFX>();
            if (critVfx == null)
            {
                var host = new GameObject("MMOCriticalHitVFX_RuntimeHost");
                critVfx = host.AddComponent<MMOCriticalHitVFX>();
            }
            typeof(MMOCriticalHitVFX).GetMethod("EnsureRuntimeAssets", BF)?.Invoke(critVfx, null);
        }
        catch { }
        yield return null;
        // 4. Pre-warm Mage VFX textures/materials (Elara)
        if (player != null)
        {
            var fb = player.GetComponent<MMOMageFireballVFX>();
            if (fb != null) { try { typeof(MMOMageFireballVFX).GetMethod("EnsureRuntimeAssets", BF)?.Invoke(fb, null); } catch { } yield return null; }
            var ice = player.GetComponent<MMOMageIceSpikesSkillVFX>();
            if (ice != null) { try { typeof(MMOMageIceSpikesSkillVFX).GetMethod("EnsureRuntimeAssets", BF)?.Invoke(ice, null); } catch { } yield return null; }
            var met = player.GetComponent<MMOMageSkillXStoneMeteorVFX>();
            if (met != null) { try { typeof(MMOMageSkillXStoneMeteorVFX).GetMethod("EnsureRuntimeAssets", BF)?.Invoke(met, null); } catch { } }
        }
    }

    private static void HandlePlayerGuardBroken(PlayerCombat player)
    {
        if (player == null || !player.IsSpawned) return;
        if (!CombatHud.IsWithinCombatVisualRange(player.transform.position, false)) return;

        try
        {
            MMOBlockParryController blockVfx = player.GetComponent<MMOBlockParryController>();
            Vector3 shieldPos = (blockVfx != null && blockVfx.guardVfxMount != null)
                ? blockVfx.guardVfxMount.position
                : player.transform.position + Vector3.up * 1.18f + player.transform.forward * 0.90f;

            // ปิดม่านโล่วงกลมทันทีแล้วระเบิดเศษผลึก 3D 4 เลเยอร์
            if (blockVfx != null)
            {
                blockVfx.SetGuardStanceActive(false);
            }

            MMOGuardBreakVFX.SpawnGuardBreak(shieldPos, player.transform.forward, -1f, triggerCameraShake: false);
        }
        catch (Exception ex)
        {
            Debug.LogWarning($"[YeenVFXAutoIntegrator] Guard break VFX skipped: {ex.Message}");
        }
    }

    private static void HandleMageNormalAttackPerformed(PlayerCombat player, PlayerAttackKind attackKind, int comboStep)
    {
        if (player == null || !player.IsSpawned) return;
        if (!IsMageNormalAttack(player, attackKind)) return;
        if (!MultiplayerPerformanceManager.ShouldSpawnWorldVfx(player.transform.position, player.IsLocallyControlled, isBoss: false)) return;

        // สำหรับ Elara ที่ยิง ArcaneProjectile อยู่แล้ว ระบบ HandleArcaneProjectileSpawned
        // จะสวมทับภาพลูกไฟ 4 เลเยอร์ให้ตรงกับวิถีกระสุนจริงทันทีตั้งแต่เฟรมแรก (ไม่ยิงซ้ำ 2 ลูก และไม่กระพริบ)
        // ส่วนตรงนี้เสกเฉพาะวงเวทย์หน้ามือตอนเริ่มร่ายขนาดพอดีตัวจอมเวท (คงสีส้ม-ทองต้นฉบับของ Yeen 100%)
        try
        {
            bool isHeavyOrFinisher = comboStep >= 3 ||
                                     attackKind == PlayerAttackKind.HeavyCombo ||
                                     attackKind == PlayerAttackKind.RunHeavyAttack ||
                                     attackKind == PlayerAttackKind.JumpHeavyAttack ||
                                     attackKind == PlayerAttackKind.RunJumpHeavyAttack;
            float mageScale = ComputeMageProportionalFireballScale(player.transform, isHeavyOrFinisher);
            Vector3 handPos = player.transform.position + Vector3.up * (1.22f * Mathf.Max(0.6f, player.transform.lossyScale.y)) + player.transform.forward * 0.65f;
            MMOMageFireballVFX.SpawnCastCircleVisual(handPos, Quaternion.LookRotation(player.transform.forward, Vector3.up), mageScale);
        }
        catch (Exception ex)
        {
            Debug.LogWarning($"[YeenVFXAutoIntegrator] Mage cast circle VFX skipped: {ex.Message}");
        }
    }

    private void HandleArcaneProjectileSpawned(ArcaneProjectile proj)
    {
        TryAttachFireballSkinToProjectile(proj);
    }

    private void PollMageArcaneProjectilesToFireballVFX()
    {
        var projectiles = ArcaneProjectile.All;
        for (int i = 0; i < projectiles.Count; i++)
        {
            TryAttachFireballSkinToProjectile(projectiles[i]);
        }
    }

    private void TryAttachFireballSkinToProjectile(ArcaneProjectile proj)
    {
        if (proj == null || _skinnedArcaneProjectiles.Contains(proj)) return;
        _skinnedArcaneProjectiles.Add(proj);

        try
        {
            PlayerCombat owner = proj.OwnerPlayer;
            bool isLocalOwner = owner != null && owner.IsLocallyControlled;
            // คัดกรองระยะ/งบ VFX บน Remote Player ระยะไกลในห้อง Co-op (Local Player แสดงเต็ม 100% เสมอ!)
            if (!isLocalOwner && !MultiplayerPerformanceManager.ShouldSpawnWorldVfx(proj.transform.position, false, isBoss: false, maxDistanceOverride: 34f))
                return;

            bool isFinisher = proj.IsEmpoweredFinisher || proj.gameObject.name.IndexOf("Surge", StringComparison.OrdinalIgnoreCase) >= 0;

            // 1) ปิดภาพเดิมหากถูกสร้างไว้ (เมื่อ SuppressBuiltinVisuals = true จะไม่มีภาพเดิมให้เสียเวลาสร้างเลย)
            MeshRenderer[] oldMeshes = proj.GetComponentsInChildren<MeshRenderer>(true);
            for (int m = 0; m < oldMeshes.Length; m++)
            {
                if (oldMeshes[m] != null) oldMeshes[m].enabled = false;
            }

            TrailRenderer[] oldTrails = proj.GetComponentsInChildren<TrailRenderer>(true);
            for (int t = 0; t < oldTrails.Length; t++)
            {
                if (oldTrails[t] == null) continue;
                oldTrails[t].emitting = false;
                oldTrails[t].Clear();
                oldTrails[t].enabled = false;
            }

            // 2) คำนวณขนาดลูกไฟให้พอดีกับสัดส่วนตัวจอมเวท (อ้างอิง OwnerPlayer ตรงๆ ไม่ต้องวนหา!)
            Transform mageTr = owner != null ? owner.transform : FindNearestMageTransform(proj.transform.position);
            float fireballScale = ComputeMageProportionalFireballScale(mageTr, isFinisher);

            // 3) สวมทับภาพลูกไฟพลาสมา + หางไฟ + สะเก็ดถ่านไฟจาก yeen VFX ลงบนตัว ArcaneProjectile โดยตรง (สีส้ม-ทองต้นฉบับ Yeen 100%)
            GameObject skin = MMOMageFireballVFX.AttachProjectileVisualTo(proj.transform, fireballScale);
            proj.HasExternalVfxSkin = true;

            // 4) ผูกตัวเชื่อมระเบิด (Layer 4) ให้ทำงานเฉพาะเมื่อกระสุนชน/หมดระยะจริง (ไม่ลั่นตอนเปลี่ยนฉากหรือปิดเกม!)
            YeenArcaneToFireballBridge bridge = proj.gameObject.AddComponent<YeenArcaneToFireballBridge>();
            bridge.Initialize(proj, skin, fireballScale, isLocalOwner);
        }
        catch (Exception ex)
        {
            Debug.LogWarning($"[YeenVFXAutoIntegrator] Skinned ArcaneProjectile failed: {ex.Message}");
        }
    }

    /// <summary>
    /// รับ Event จาก PlayerSkillController (RPC ทุกเครื่อง Local + Remote) เพื่อปล่อย Yeen Mage VFX สกิล [Q] น้ำแข็ง และ [X] อุกกาบาตหิน 1+4 ลูก
    /// </summary>
    private static void HandleElaraSkillVfxBroadcasted(PlayerCombat player, PlayerSkillController skillCtrl, SkillSlotIndex slot, bool empowered, Vector3 impactOrigin)
    {
        if (player == null || !player.IsSpawned) return;
        if (skillCtrl != null && skillCtrl.CharacterIdentity != CharacterIdentityId.Elara && player.ActiveClass != CombatClassType.Magic) return;
        if (!MultiplayerPerformanceManager.ShouldSpawnWorldVfx(impactOrigin, player.IsLocallyControlled, isBoss: false, maxDistanceOverride: 44f))
            return;

        try
        {
            if (slot == SkillSlotIndex.Skill1)
            {
                MMOMageIceSpikesSkillVFX iceQ = player.GetComponent<MMOMageIceSpikesSkillVFX>() ?? player.gameObject.AddComponent<MMOMageIceSpikesSkillVFX>();
                iceQ.ConfigureForLiveMageSkillQ(player.IsLocallyControlled);
                iceQ.CastIceSpikesSkillQ(empowered ? 1.18f : 1.0f);
            }
            else if (slot == SkillSlotIndex.Skill2)
            {
                MMOMageSkillXStoneMeteorVFX meteorX = player.GetComponent<MMOMageSkillXStoneMeteorVFX>() ?? player.gameObject.AddComponent<MMOMageSkillXStoneMeteorVFX>();
                meteorX.ConfigureForLiveMageSkillX(player.IsLocallyControlled);
                meteorX.CastStoneMeteorSkillX(impactOrigin, empowered ? 1.22f : 1.0f);
            }
        }
        catch (Exception ex)
        {
            Debug.LogWarning($"[YeenVFXAutoIntegrator] Elara Q/X Yeen VFX skipped: {ex.Message}");
        }
    }

    private static void SuppressLegacyElaraMageVFX()
    {
        // ปิด Comet Fall เดิมเฉพาะในโหนดลูกของผู้เล่นที่มีอยู่แทนการสแกนทั้งฉาก 3 รอบด้วย FindObjectsByType
        for (int i = 0; i < PlayerCombat.All.Count; i++)
        {
            var pc = PlayerCombat.All[i];
            if (pc == null) continue;
            var comets = pc.GetComponentsInChildren<ArcaneCometFallRunner>(true);
            for (int c = 0; c < comets.Length; c++)
            {
                if (comets[c] != null) DisableAllRenderersOnHierarchy(comets[c].gameObject);
            }
        }
    }

    private static Transform FindLegacyElaraVfxRoot(Transform t)
    {
        Transform cur = t;
        int depth = 0;
        while (cur != null && depth < 4)
        {
            string n = cur.name;
            if (n == "VFX_Elara_ArcaneBurst"
                || n == "VFX_Elara_AstralNova"
                || n == "VFX_Elara_ArcaneCometFall"
                || n == "VFX_Elara_CometImpact"
                || n == "VFX_Elara_CometAftershock")
            {
                return cur;
            }
            cur = cur.parent;
            depth++;
        }
        return null;
    }

    private static void DisableAllRenderersOnHierarchy(GameObject root)
    {
        if (root == null) return;

        ParticleSystem[] pss = root.GetComponentsInChildren<ParticleSystem>(true);
        for (int i = 0; i < pss.Length; i++)
        {
            if (pss[i] == null) continue;
            pss[i].Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var ren = pss[i].GetComponent<ParticleSystemRenderer>();
            if (ren != null) ren.enabled = false;
        }

        MeshRenderer[] mrs = root.GetComponentsInChildren<MeshRenderer>(true);
        for (int i = 0; i < mrs.Length; i++)
        {
            if (mrs[i] != null) mrs[i].enabled = false;
        }

        TrailRenderer[] trs = root.GetComponentsInChildren<TrailRenderer>(true);
        for (int i = 0; i < trs.Length; i++)
        {
            if (trs[i] == null) continue;
            trs[i].emitting = false;
            trs[i].Clear();
            trs[i].enabled = false;
        }
    }

    private static Transform FindNearestMageTransform(Vector3 worldPos)
    {
        Transform best = null;
        float bestSqr = 9f; // รัศมี 3 เมตรจากจุดปล่อย
        var players = PlayerCombat.All;
        for (int i = 0; i < players.Count; i++)
        {
            PlayerCombat p = players[i];
            if (p == null || !p.IsSpawned) continue;
            float sqr = (p.transform.position - worldPos).sqrMagnitude;
            if (sqr < bestSqr)
            {
                bestSqr = sqr;
                best = p.transform;
            }
        }
        return best;
    }

    private static float ComputeMageProportionalFireballScale(Transform mageTr, bool isFinisher)
    {
        float bodyHeightFactor = 1.0f;
        if (mageTr != null)
        {
            bodyHeightFactor = Mathf.Clamp(Mathf.Abs(mageTr.lossyScale.y), 0.65f, 1.45f);
        }
        // ขนาดพอดีสัดส่วนตัวจอมเวท Elara (ปกติ 0.42x, จังหวะปิดคอมโบ 0.55x)
        float baseRatio = isFinisher ? 0.55f : 0.42f;
        return baseRatio * bodyHeightFactor;
    }

    private static bool IsMageNormalAttack(PlayerCombat player, PlayerAttackKind attackKind)
    {
        if (attackKind == PlayerAttackKind.SpellCast) return true;
        if (attackKind == PlayerAttackKind.StealthAssassination) return false;

        if (player.ActiveClass == CombatClassType.Magic || player.IsMageCaster) return true;

        WeaponArchetype weapon = player.ActiveWeaponArchetype;
        if (weapon == WeaponArchetype.MagicStaff ||
            weapon == WeaponArchetype.Grimoire ||
            weapon == WeaponArchetype.SpiritOrb ||
            weapon == WeaponArchetype.JadeTalisman)
        {
            return true;
        }

        string lowerName = player.gameObject.name.ToLowerInvariant();
        return lowerName.Contains("mage") || lowerName.Contains("wizard") || lowerName.Contains("sorcerer");
    }

    private static void HandleMageSkillQCast(PlayerCombat player, PlayerSkillController skillCtrl, SkillSlotIndex slot, bool empowered)
    {
        if (player == null || !player.IsSpawned || skillCtrl == null) return;
        if (skillCtrl.CharacterIdentity != CharacterIdentityId.Elara && player.ActiveClass != CombatClassType.Magic) return;
        if (!CombatHud.IsWithinCombatVisualRange(player.transform.position, false)) return;

        try
        {
            if (slot == SkillSlotIndex.Skill1)
            {
                MMOMageIceSpikesSkillVFX iceQ = player.GetComponent<MMOMageIceSpikesSkillVFX>() ?? player.gameObject.AddComponent<MMOMageIceSpikesSkillVFX>();
                iceQ.ConfigureForLiveMageSkillQ(player.IsLocallyControlled);
                iceQ.CastIceSpikesSkillQ(empowered ? 1.18f : 1.0f);
            }
            else if (slot == SkillSlotIndex.Skill2)
            {
                MMOMageSkillXStoneMeteorVFX meteorX = player.GetComponent<MMOMageSkillXStoneMeteorVFX>() ?? player.gameObject.AddComponent<MMOMageSkillXStoneMeteorVFX>();
                meteorX.ConfigureForLiveMageSkillX(player.IsLocallyControlled);

                Vector3 targetPos;
                if (skillCtrl.LastAutoLockedTarget != null && skillCtrl.LastAutoLockedTarget.IsAlive)
                {
                    targetPos = skillCtrl.LastAutoLockedTarget.transform.position;
                }
                else
                {
                    Vector3 flatFwd = player.transform.forward;
                    flatFwd.y = 0f;
                    if (flatFwd.sqrMagnitude < 0.0001f) flatFwd = Vector3.forward;
                    targetPos = player.transform.position + flatFwd.normalized * meteorX.forwardCastDistance;
                }

                meteorX.CastStoneMeteorSkillX(targetPos, empowered ? 1.18f : 1.0f);
            }
        }
        catch (Exception ex)
        {
            Debug.LogWarning($"[YeenVFXAutoIntegrator] Mage Skill Q/X VFX skipped: {ex.Message}");
        }
    }

    private void UnbindAllSharedGuardBreakHandlers()
    {
        foreach (var kv in _guardBreakHandlers)
        {
            if (kv.Key != null && kv.Value != null)
            {
                kv.Key.GuardBroken -= kv.Value;
            }
        }
        _guardBreakHandlers.Clear();

        foreach (var kv in _mageAttackHandlers)
        {
            if (kv.Key != null && kv.Value != null)
            {
                kv.Key.AttackPerformed -= kv.Value;
            }
        }
        _mageAttackHandlers.Clear();

        foreach (var kv in _mageSkillQHandlers)
        {
            if (kv.Key != null && kv.Value != null)
            {
                kv.Key.SkillCastStarted -= kv.Value;
            }
        }
        _mageSkillQHandlers.Clear();
    }

    private void HideLegacyBlockDomeRenderers()
    {
        var allPlayers = PlayerCombat.All;
        for (int i = 0; i < allPlayers.Count; i++)
        {
            PlayerCombat p = allPlayers[i];
            if (p == null) continue;
            GameObject dome = p.BlockVfxObject;
            if (dome == null || !dome.activeSelf || _hiddenLegacyBlockDomes.Contains(dome)) continue;

            // ปิดเฉพาะ Renderer ของโดมวงกลมเก่าเพียงครั้งเดียวต่อโดม (ไม่เรียก GetComponentsInChildren ทุกเฟรม)
            Renderer[] renderers = dome.GetComponentsInChildren<Renderer>(true);
            for (int r = 0; r < renderers.Length; r++)
            {
                if (renderers[r] != null && renderers[r].enabled)
                {
                    renderers[r].enabled = false;
                }
            }
            _hiddenLegacyBlockDomes.Add(dome);
        }
    }

    // ================================================================================================
    // 2. เชื่อมต่อ Local Player (ยาฮีล / ยาสเตมิน่า / เลเวลอัพ / คอมโบไร้กรอบ / โจมตีโดนมอน + กระพริบแสง / เลือดมอนตาย)
    // ================================================================================================
    private void SyncLocalPlayerBinding()
    {
        PlayerCombat local = PlayerCombat.Local;
        if (local == _boundLocalPlayer) return;

        UnbindLocalPlayer();
        if (local == null || !local.IsSpawned) return;

        _boundLocalPlayer = local;
        _cachedLocalCombatHud = local.GetComponent<CombatHud>();
        _localPlayerBoundAtTime = Time.unscaledTime;
        _lastHealth = local.NetworkHealth;
        _lastMaxHealth = local.MaxHealth;
        _lastStamina = local.CurrentStamina;
        _lastMaxStamina = local.MaxStamina;
        _lastKnownLevel = local.NetworkLevel;

        try
        {
            // ยาฮีลหิ้งห้อยสีเขียว (ปิดปุ่มเทส 1/H เพื่อไม่ให้ชนกับปุ่มชักดาบ [1] และ Hotbar ของเพื่อน)
            MMOHealingPotionVFX healVfx = local.GetComponent<MMOHealingPotionVFX>();
            if (healVfx == null) healVfx = local.gameObject.AddComponent<MMOHealingPotionVFX>();
            healVfx.enableTestHotkeys = false;
            healVfx.showDebugHUD = false;

            // ยาสเตมิน่าผีเสื้อสีฟ้า (ปิดปุ่มเทส 2/V เพื่อไม่ให้ชนกับปุ่ม Hotbar [2] ของเพื่อน)
            MMOStaminaPotionVFX staminaVfx = local.GetComponent<MMOStaminaPotionVFX>();
            if (staminaVfx == null) staminaVfx = local.gameObject.AddComponent<MMOStaminaPotionVFX>();
            staminaVfx.enableTestHotkeys = false;
            staminaVfx.showDebugHUD = false;

            // เลเวลอัพเสาแสงทองลอยขึ้นแล้วจางหาย
            MMOLevelUpController levelUpVfx = local.GetComponent<MMOLevelUpController>();
            if (levelUpVfx == null) levelUpVfx = local.gameObject.AddComponent<MMOLevelUpController>();
            levelUpVfx.enableTestHotkey = false;
            levelUpVfx.allowLeftClick = false;

            // ตัวเลขคอมโบไร้กรอบเต้นจังหวะหัวใจ (ไม่มี C-SSS, นับเฉพาะตอนตีโดนศัตรูจริง ปิดคลิกฟันลม)
            MMOHeartbeatComboUI comboUi = local.GetComponent<MMOHeartbeatComboUI>();
            if (comboUi == null) comboUi = local.gameObject.AddComponent<MMOHeartbeatComboUI>();
            comboUi.countOnAttackInputForTest = false;

            // ตัวจัดการโจมตีโดนมอนสเตอร์ 4 เลเยอร์ + มอนกระพริบแสง 0.09s (ปิดปุ่มเทส Y และ Trigger บนลำตัว)
            MMOWeaponHitImpactVFX weaponHitVfx = local.GetComponent<MMOWeaponHitImpactVFX>();
            if (weaponHitVfx == null) weaponHitVfx = local.gameObject.AddComponent<MMOWeaponHitImpactVFX>();
            weaponHitVfx.enableTriggerDetection = false;
            weaponHitVfx.enableTestHotkey = false;
            weaponHitVfx.showDebugHUD = false;
            weaponHitVfx.autoRegisterCombo = false;

            // ตัวจัดการเลือดมอนสเตอร์ตาย
            MMOMonsterDeathBloodVFX bloodVfx = local.GetComponent<MMOMonsterDeathBloodVFX>();
            if (bloodVfx == null) bloodVfx = local.gameObject.AddComponent<MMOMonsterDeathBloodVFX>();
            bloodVfx.enableTestHotkey = false;
            bloodVfx.showTestHUD = false;
        }
        catch (Exception ex)
        {
            Debug.LogWarning($"[YeenVFXAutoIntegrator] Local VFX setup skipped: {ex.Message}");
        }

        local.HealthChanged += OnLocalHealthChanged;
        local.StaminaChanged += OnLocalStaminaChanged;
        local.ProgressionChanged += OnLocalProgressionChanged;
        local.HitLanded += OnLocalHitLanded;
        local.BlockImpacted += OnLocalBlockImpacted;
        local.ParrySucceeded += OnLocalParrySucceeded;
    }

    private void UnbindLocalPlayer()
    {
        if (_boundLocalPlayer != null)
        {
            _boundLocalPlayer.HealthChanged -= OnLocalHealthChanged;
            _boundLocalPlayer.StaminaChanged -= OnLocalStaminaChanged;
            _boundLocalPlayer.ProgressionChanged -= OnLocalProgressionChanged;
            _boundLocalPlayer.HitLanded -= OnLocalHitLanded;
            _boundLocalPlayer.BlockImpacted -= OnLocalBlockImpacted;
            _boundLocalPlayer.ParrySucceeded -= OnLocalParrySucceeded;
        }
        _boundLocalPlayer = null;
        _cachedLocalCombatHud = null;
    }

    // ================================================================================================
    // 3. ตรวจจับยาฮีล ยาสเตมิน่า และเลเวลอัพผ่าน C# Events ของ PlayerCombat
    // ================================================================================================
    private void OnLocalHealthChanged(int current, int max)
    {
        // ยาฮีล (HealSelf): เลือดเพิ่มขณะที่ยังไม่ตาย (prev > 0), MaxHP เท่าเดิม, และไม่ใช่การพักฟื้นอัตโนมัติใน SafeZone
        bool isSafeRegen = _boundLocalPlayer != null && _boundLocalPlayer.IsSafeZoneRegenTick;
        if (!isSafeRegen && _lastHealth > 0 && current > _lastHealth && max == _lastMaxHealth && Time.unscaledTime > _suppressPotionVfxUntil)
        {
            try
            {
                MMOHealingPotionVFX.UseHealPotion();
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[YeenVFXAutoIntegrator] Heal VFX skipped: {ex.Message}");
            }
        }

        _lastHealth = current;
        _lastMaxHealth = max;
    }

    private void OnLocalStaminaChanged(float current, float max)
    {
        // ยาสเตมิน่า (RestoreStamina): สเตมิน่าพุ่งขึ้นทันที >= 8 หน่วยในเฟรมเดียว (แยกจาก Regen ปกติที่ขึ้นทีละ ~0.35/เฟรม)
        if (_lastStamina >= 0f &&
            _lastHealth > 0 &&
            (current - _lastStamina) >= 8.0f &&
            Mathf.Abs(max - _lastMaxStamina) < 0.01f &&
            Time.unscaledTime > _suppressPotionVfxUntil)
        {
            try
            {
                MMOStaminaPotionVFX.UseStaminaPotion();
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[YeenVFXAutoIntegrator] Stamina VFX skipped: {ex.Message}");
            }
        }

        _lastStamina = current;
        _lastMaxStamina = max;
    }

    private void OnLocalProgressionChanged()
    {
        CheckLocalLevelUp();
    }

    private void CheckLocalLevelUp()
    {
        if (_boundLocalPlayer == null || !_boundLocalPlayer.IsSpawned) return;

        int currentLevel = _boundLocalPlayer.NetworkLevel;
        if (currentLevel <= 0) return;

        // ช่วง 1.2 วินาทีแรกหลังเข้าเกม ให้บันทึกเลเวลที่โหลดจากเซฟไว้ก่อน เพื่อไม่ให้เด้งเอฟเฟกต์ตอนเพิ่งล็อกอิน
        if (Time.unscaledTime - _localPlayerBoundAtTime < 1.2f)
        {
            _lastKnownLevel = currentLevel;
            return;
        }

        if (_lastKnownLevel >= 1 && currentLevel > _lastKnownLevel)
        {
            _lastKnownLevel = currentLevel;
            _suppressPotionVfxUntil = Time.unscaledTime + 0.4f;
            try
            {
                MMOLevelUpController.PlayLevelUpVFX(_boundLocalPlayer.transform);
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[YeenVFXAutoIntegrator] LevelUp VFX skipped: {ex.Message}");
            }
        }
        else if (_lastKnownLevel < 1)
        {
            _lastKnownLevel = currentLevel;
        }
    }

    // ================================================================================================
    // 4. ตรวจจับโจมตีโดนมอนสเตอร์ (Weapon Hit Impact + Hit-Flash), คริติคอล และคอมโบไร้กรอบ
    // ================================================================================================
    private void PollCriticalPopups()
    {
        var activePopups = FloatingDamagePopup.ActivePopups;
        for (int i = 0; i < activePopups.Count; i++)
        {
            FloatingDamagePopup popup = activePopups[i];
            if (popup == null || _processedPopups.Contains(popup)) continue;
            _processedPopups.Add(popup);

            if (popup.DamageAmount > 0 && popup.IsCritical)
            {
                if (!CombatHud.IsWithinCombatVisualRange(popup.transform.position, false)) continue;

                try
                {
                    float critScale = popup.ComboStep >= 3 ? 1.2f : -1f;
                    MMOCriticalHitVFX.SpawnCriticalHit(popup.transform.position, critScale);
                }
                catch (Exception ex)
                {
                    Debug.LogWarning($"[YeenVFXAutoIntegrator] Critical VFX skipped: {ex.Message}");
                }
            }
        }
    }

    private void OnLocalHitLanded(EnemyNPC enemy, int damage, bool isCrit)
    {
        if (damage <= 0) return;

        try
        {
            MMOHeartbeatComboUI.RegisterHit(1);
        }
        catch (Exception ex)
        {
            Debug.LogWarning($"[YeenVFXAutoIntegrator] Heartbeat Combo UI skipped: {ex.Message}");
        }

        if (enemy == null) return;

        try
        {
            Vector3 hitPos = enemy.LockPoint != null
                ? enemy.LockPoint.position
                : enemy.transform.position + Vector3.up * 1.2f;

            if (isCrit)
            {
                // คริติคอลเล่น Giant Red Slash จาก PollCriticalPopups + กระพริบแสงบนตัวมอนสเตอร์
                MMOWeaponHitImpactVFX.FlashEnemy(enemy.gameObject);
            }
            else
            {
                // ฟันปกติเล่นเอฟเฟกต์ปะทะ 4 เลเยอร์ + กระพริบแสงสีแดง-ส้ม 0.09s (ไม่นับคอมโบซ้ำ)
                bool isBossHit = enemy.IsSpawned && enemy.Object != null && enemy.Object.IsValid && (bool)enemy.IsBoss;
                MMOWeaponHitImpactVFX.SpawnOnMonster(hitPos, enemy.gameObject, isBossHit ? 1.3f : -1f, registerComboHit: false);
            }
        }
        catch (Exception ex)
        {
            Debug.LogWarning($"[YeenVFXAutoIntegrator] Weapon hit impact VFX skipped: {ex.Message}");
        }
    }

    private void OnLocalBlockImpacted(int reducedDamage)
    {
        if (_boundLocalPlayer == null) return;
        MMOBlockParryController blockVfx = _boundLocalPlayer.GetComponent<MMOBlockParryController>();
        if (blockVfx != null)
        {
            blockVfx.TriggerBlockAbsorb();
        }
    }

    private void OnLocalParrySucceeded(EnemyNPC attacker)
    {
        if (_boundLocalPlayer == null) return;
        MMOBlockParryController blockVfx = _boundLocalPlayer.GetComponent<MMOBlockParryController>();
        if (blockVfx != null)
        {
            blockVfx.TriggerParryDeflect();
        }
    }

    private void SuppressLegacyCombatHudComboText()
    {
        // จัดการผ่าน CombatHud.SuppressLegacyComboDisplay แทนการเรียก Reflection ทุกเฟรม
        if (!CombatHud.SuppressLegacyComboDisplay)
            CombatHud.SuppressLegacyComboDisplay = true;
    }

    // ================================================================================================
    // 5. เชื่อมเอฟเฟกต์มอนสเตอร์โจมตีตามแอนิเมชัน + มอนบล็อคแตก + มอนสเตอร์และบอสตาย (EnemyNPC + MonsterEnemyNPC)
    // ================================================================================================
    private void SyncAllEnemiesAttackVFX()
    {
        var enemies = EnemyNPC.All;
        for (int i = 0; i < enemies.Count; i++)
        {
            EnemyNPC enemy = enemies[i];
            if (enemy == null || !enemy.IsSpawned) continue;

            if (_configuredAttackVfxEnemies.Contains(enemy)) continue;
            _configuredAttackVfxEnemies.Add(enemy);

            try
            {
                Animator anim = enemy.GetComponentInChildren<Animator>(true);
                if (anim == null) anim = enemy.GetComponent<Animator>();

                MMOMonsterAnimAttackVFX attackVfx = enemy.GetComponent<MMOMonsterAnimAttackVFX>();
                if (attackVfx == null)
                {
                    attackVfx = enemy.gameObject.AddComponent<MMOMonsterAnimAttackVFX>();
                }
                bool isBoss = enemy.IsSpawned && enemy.Object != null && enemy.Object.IsValid && (bool)enemy.IsBoss;
                attackVfx.ConfigureForLiveMonster(anim, isBoss, isBoss ? 65f : 32f);
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[YeenVFXAutoIntegrator] Skipped monster attack VFX on {enemy.name}: {ex.Message}");
            }
        }
    }

    // ================================================================================================
    // 5B. เชื่อมเอฟเฟกต์พิเศษของบอสทั้ง 5 ตัวอัตโนมัติ (DragonUsurper / SoulEater / Minotaur / LordOfDeath / UnknownTrio)
    //     - ทำงานร่วมกับบอสที่สปอนด์แบบไดนามิก (Photon Fusion / Zone) โดยไม่แก้ไขสคริปต์บอสของเพื่อนแม้แต่บรรทัดเดียว
    //     - ปิด Debug HUD และปุ่มทดสอบบนบอสในฉากเกมจริงเพื่อไม่ให้ทับหน้าจอหรือชนคีย์บอร์ดของเพื่อน
    // ================================================================================================
    private readonly HashSet<EnemyNPC> _scannedBossSpecialEnemies = new HashSet<EnemyNPC>();

    private void SyncAllBossSpecialVFX()
    {
        bool isLiveGameSession = PlayerCombat.All.Count > 0 || EnemyNPC.All.Count > 0;

        // 1) สแกนจาก EnemyNPC ทั้งหมดที่สปอนด์แล้ว (ข้ามตัวที่เคยตรวจไปแล้วเพื่อลด GetComponentInChildren ทุก 0.25s)
        var enemies = EnemyNPC.All;
        for (int i = 0; i < enemies.Count; i++)
        {
            EnemyNPC enemy = enemies[i];
            if (enemy == null || !enemy.IsSpawned) continue;
            if (_scannedBossSpecialEnemies.Contains(enemy)) continue;

            Animator anim = enemy.GetComponentInChildren<Animator>(true) ?? enemy.GetComponent<Animator>();
            if (anim != null)
            {
                _scannedBossSpecialEnemies.Add(enemy);
                TryWireBossVFXOnAnimator(anim, enemy.gameObject, true);
            }
        }

        // 2) สแกน Animator ในฉากเฉพาะ "ครั้งเดียวหลังโหลดฉาก" สำหรับฉากทดสอบที่ยังไม่มี EnemyNPC/PlayerCombat
        //    (ตัด FindObjectsByType<Animator>() ทุก 0.25 วินาทีออกทั้งหมด เพื่อลด CPU/GC Spike ในฉาก Open World!)
        if (!_sceneAnimatorScanDoneForCurrentScene)
        {
            _sceneAnimatorScanDoneForCurrentScene = true;
            if (!isLiveGameSession)
            {
                Animator[] sceneAnims = FindObjectsByType<Animator>();
                for (int i = 0; i < sceneAnims.Length; i++)
                {
                    Animator anim = sceneAnims[i];
                    if (anim == null || !anim.gameObject.activeInHierarchy) continue;
                    if (_configuredBossSpecialAnimators.Contains(anim)) continue;

                    bool hasEnemyComp = anim.GetComponentInParent<EnemyNPC>() != null;
                    TryWireBossVFXOnAnimator(anim, anim.gameObject, hasEnemyComp);
                }
            }
        }
    }

    private void TryWireBossVFXOnAnimator(Animator anim, GameObject hostGo, bool suppressTestHudAndKeys)
    {
        if (anim == null || hostGo == null || _configuredBossSpecialAnimators.Contains(anim)) return;
        _configuredBossSpecialAnimators.Add(anim);

        // ติดคอมโพเนนต์ไว้บน anim.gameObject (VisualRoot ที่มีกระดูกจริง) เพื่อให้ Awake() เจอ Animator และกระดูกทันที
        GameObject targetGo = anim.gameObject;

        string nameLower = (hostGo.name + " " + anim.gameObject.name).ToLowerInvariant();
        string ctrlLower = anim.runtimeAnimatorController != null
            ? anim.runtimeAnimatorController.name.ToLowerInvariant()
            : string.Empty;
        string combined = nameLower + " " + ctrlLower;

        try
        {
            // 1. Boss Dragon Usurper / Enemy_DragonFly (พ่นไฟ + กระโดดตบหินแตก + ฝนอุกกาบาตลาวา)
            if (combined.Contains("usurper") || combined.Contains("dragonfly"))
            {
                MMODragonBreathVFX breath = targetGo.GetComponent<MMODragonBreathVFX>() ?? targetGo.AddComponent<MMODragonBreathVFX>();
                breath.targetAnimator = anim;
                breath.enableAutoAnimatorSync = true;
                AddUnique(breath.autoSyncRules, r => r.stateName == "Skill_Release", new MMODragonBreathVFX.AutoAnimSyncRule { stateName = "Skill_Release", startNormalizedTime = 0.08f, stopNormalizedTime = 0.88f });
                AddUnique(breath.autoSyncRules, r => r.stateName == "Attack_02", new MMODragonBreathVFX.AutoAnimSyncRule { stateName = "Attack_02", startNormalizedTime = 0.20f, stopNormalizedTime = 0.80f });
                if (suppressTestHudAndKeys) breath.enableTestHotkeys = false;

                MMOLeapClawRockSlamVFX slam = targetGo.GetComponent<MMOLeapClawRockSlamVFX>() ?? targetGo.AddComponent<MMOLeapClawRockSlamVFX>();
                slam.targetAnimator = anim;
                slam.enableAutoAnimatorSync = true;
                AddUnique(slam.autoSyncRules, r => r.stateName == "Attack_01", new MMOLeapClawRockSlamVFX.AutoAnimSyncRule { stateName = "Attack_01", triggerNormalizedTime = 0.40f });
                AddUnique(slam.autoSyncRules, r => r.stateName == "Attack_03", new MMOLeapClawRockSlamVFX.AutoAnimSyncRule { stateName = "Attack_03", triggerNormalizedTime = 0.42f });
                if (suppressTestHudAndKeys) slam.enableTestHotkey = false;

                MMOMeteorShowerVFX meteor = targetGo.GetComponent<MMOMeteorShowerVFX>() ?? targetGo.AddComponent<MMOMeteorShowerVFX>();
                meteor.targetAnimator = anim;
                meteor.enableAutoAnimatorSync = true;
                AddUnique(meteor.meteorSyncRules, r => r.animatorStateName == "Skill_Cast", new MMOMeteorShowerVFX.MeteorAnimSyncRule { animatorStateName = "Skill_Cast", triggerNormalizedTime = 0.30f });
                if (suppressTestHudAndKeys) { meteor.enableTestHotkey = false; meteor.showDebugHUD = false; }
            }

            // 2. Boss Dragon SoulEater / Enemy_PurpleEater (พ่นลูกไฟวิญญาณ 3 ลูก + สะบัดหางคริสตัลหินกระเด้ง)
            if (combined.Contains("souleater") || combined.Contains("purpleeater"))
            {
                MMODragonCrystalWindBreathVFX soulOrbs = targetGo.GetComponent<MMODragonCrystalWindBreathVFX>() ?? targetGo.AddComponent<MMODragonCrystalWindBreathVFX>();
                soulOrbs.targetAnimator = anim;
                soulOrbs.enableAutoAnimatorSync = true;
                AddUnique(soulOrbs.breathSyncRules, r => r.animatorStateName == "Skill_Release", new MMODragonCrystalWindBreathVFX.BreathAnimSyncRule { animatorStateName = "Skill_Release", triggerNormalizedTime = 0.22f });
                AddUnique(soulOrbs.breathSyncRules, r => r.animatorStateName == "Attack_02", new MMODragonCrystalWindBreathVFX.BreathAnimSyncRule { animatorStateName = "Attack_02", triggerNormalizedTime = 0.30f });
                if (suppressTestHudAndKeys) { soulOrbs.enableTestHotkeys = false; soulOrbs.showDebugHUD = false; }

                MMODragonSoulEaterTailVFX tailSwipe = targetGo.GetComponent<MMODragonSoulEaterTailVFX>() ?? targetGo.AddComponent<MMODragonSoulEaterTailVFX>();
                tailSwipe.targetAnimator = anim;
                tailSwipe.enableAutoAnimatorSync = true;
                AddUnique(tailSwipe.tailSyncRules, r => r.animatorStateName == "Attack_01", new MMODragonSoulEaterTailVFX.TailSwipeSyncRule { animatorStateName = "Attack_01", chargeNormalizedTime = 0.12f, slashNormalizedTime = 0.36f });
                AddUnique(tailSwipe.tailSyncRules, r => r.animatorStateName == "Attack_03", new MMODragonSoulEaterTailVFX.TailSwipeSyncRule { animatorStateName = "Attack_03", chargeNormalizedTime = 0.12f, slashNormalizedTime = 0.38f });
                if (suppressTestHudAndKeys) { tailSwipe.enableTestHotkey = false; tailSwipe.showDebugHUD = false; }
            }

            // 3. Boss Minotaur / Enemy_Minotaur (กระทืบเท้าคลื่นทองแดง + วิ่งพุ่งชนสายลม)
            if (combined.Contains("minotaur"))
            {
                MMOMinotaurStompShockwaveVFX stomp = targetGo.GetComponent<MMOMinotaurStompShockwaveVFX>() ?? targetGo.AddComponent<MMOMinotaurStompShockwaveVFX>();
                stomp.targetAnimator = anim;
                stomp.enableAutoAnimatorSync = true;
                AddUnique(stomp.stompSyncRules, r => r.animatorStateName == "Attack_02", new MMOMinotaurStompShockwaveVFX.StompAnimSyncRule { animatorStateName = "Attack_02", triggerNormalizedTime = 0.40f });
                AddUnique(stomp.stompSyncRules, r => r.animatorStateName == "Attack_03", new MMOMinotaurStompShockwaveVFX.StompAnimSyncRule { animatorStateName = "Attack_03", triggerNormalizedTime = 0.40f });
                AddUnique(stomp.stompSyncRules, r => r.animatorStateName == "Skill_Release", new MMOMinotaurStompShockwaveVFX.StompAnimSyncRule { animatorStateName = "Skill_Release", triggerNormalizedTime = 0.30f });
                if (suppressTestHudAndKeys) { stomp.enableTestHotkey = false; stomp.showDebugHUD = false; }

                MMOMinotaurChargeRushVFX rush = targetGo.GetComponent<MMOMinotaurChargeRushVFX>() ?? targetGo.AddComponent<MMOMinotaurChargeRushVFX>();
                rush.targetAnimator = anim;
                rush.enableAutoAnimatorSync = true;
                if (!rush.chargeStateNames.Contains("Skill_Cast")) rush.chargeStateNames.Add("Skill_Cast");
                if (suppressTestHudAndKeys) { rush.enableTestHotkey = false; rush.showDebugHUD = false; }
            }

            // 4. Boss Lord of the Death / Enemy_LordOfDeath (วงเวทย์หัวกะโหลกเขียว + เสาแสงพุ่งขึ้นฟ้า + แสงเคียว + เคียวเขียว 3 เล่มหมุนรอบตัว)
            if (combined.Contains("lord") || combined.Contains("necromancer"))
            {
                MMOLordOfDeathNecroPillarVFX pillar = targetGo.GetComponent<MMOLordOfDeathNecroPillarVFX>() ?? targetGo.AddComponent<MMOLordOfDeathNecroPillarVFX>();
                pillar.targetAnimator = anim;
                pillar.enableAutoAnimatorSync = true;
                AddUnique(pillar.chargeSyncRules, r => r.animatorStateName == "Skill_Release", new MMOLordOfDeathNecroPillarVFX.ChargeAnimSyncRule { animatorStateName = "Skill_Release", triggerNormalizedTime = 0.18f });
                AddUnique(pillar.chargeSyncRules, r => r.animatorStateName == "Attack_03", new MMOLordOfDeathNecroPillarVFX.ChargeAnimSyncRule { animatorStateName = "Attack_03", triggerNormalizedTime = 0.25f });
                if (suppressTestHudAndKeys) { pillar.enableTestHotkey = false; pillar.showDebugHUD = false; }

                MMOOrbitingGreenScythesVFX scythes = targetGo.GetComponent<MMOOrbitingGreenScythesVFX>() ?? targetGo.AddComponent<MMOOrbitingGreenScythesVFX>();
                scythes.targetAnimator = anim;
                scythes.enableAutoAnimatorSync = true;
                scythes.castingStateName = "Skill_Cast";
                scythes.alternateCastingStateName = "Casting Attack";
                if (suppressTestHudAndKeys) { scythes.enableHoldTestKey = false; scythes.showDebugHUD = false; }

                if (suppressTestHudAndKeys)
                {
                    LordOfDeathAnimTester tester = targetGo.GetComponent<LordOfDeathAnimTester>() ?? hostGo.GetComponent<LordOfDeathAnimTester>();
                    if (tester != null) { tester.enableKeyboardTest = false; tester.showHud = false; }
                }
            }

            // 5. Boss The Unknown Trio / Enemy_TheUnknownSmall, Medium, Large (พ่นก้อนพิษสีม่วงเขียว + กรงเล็บข่วนอากาศ 3 นิ้ว)
            if (combined.Contains("unknown") || combined.Contains("demonboss4") || combined.Contains("demonlady"))
            {
                MMOToxicPoisonBreathVFX poison = targetGo.GetComponent<MMOToxicPoisonBreathVFX>() ?? targetGo.AddComponent<MMOToxicPoisonBreathVFX>();
                poison.targetAnimator = anim;
                poison.enableAutoAnimatorSync = true;
                AddUnique(poison.poisonSyncRules, r => r.animatorStateName == "Skill_Cast", new MMOToxicPoisonBreathVFX.PoisonAnimSyncRule { animatorStateName = "Skill_Cast", startNormalizedTime = 0.15f, stopNormalizedTime = 0.90f });
                AddUnique(poison.poisonSyncRules, r => r.animatorStateName == "Skill_Release", new MMOToxicPoisonBreathVFX.PoisonAnimSyncRule { animatorStateName = "Skill_Release", startNormalizedTime = 0.08f, stopNormalizedTime = 0.85f });
                if (suppressTestHudAndKeys) { poison.enableTestHotkeys = false; poison.showDebugHUD = false; }

                MMOUnknownTrioClawBloodVFX claw = targetGo.GetComponent<MMOUnknownTrioClawBloodVFX>() ?? targetGo.AddComponent<MMOUnknownTrioClawBloodVFX>();
                claw.targetAnimator = anim;
                claw.enableAutoAnimatorSync = true;
                AddUnique(claw.attackSyncRules, r => r.animatorStateName == "Attack_01", new MMOUnknownTrioClawBloodVFX.AttackClawSyncRule { animatorStateName = "Attack_01", startNormalizedTime = 0.18f, stopNormalizedTime = 0.65f, useLeftClaw = false, useRightClaw = true });
                AddUnique(claw.attackSyncRules, r => r.animatorStateName == "Attack_02", new MMOUnknownTrioClawBloodVFX.AttackClawSyncRule { animatorStateName = "Attack_02", startNormalizedTime = 0.18f, stopNormalizedTime = 0.65f, useLeftClaw = true, useRightClaw = false });
                AddUnique(claw.attackSyncRules, r => r.animatorStateName == "Attack_03", new MMOUnknownTrioClawBloodVFX.AttackClawSyncRule { animatorStateName = "Attack_03", startNormalizedTime = 0.18f, stopNormalizedTime = 0.68f, useLeftClaw = true, useRightClaw = true });
                if (suppressTestHudAndKeys) { claw.enableTestHotkey = false; claw.showDebugHUD = false; }
            }
        }
        catch (Exception ex)
        {
            Debug.LogWarning($"[YeenVFXAutoIntegrator] Skipped boss special VFX on {hostGo.name}: {ex.Message}");
        }
    }

    private static void AddUnique<T>(List<T> list, Predicate<T> match, T item)
    {
        if (list == null) return;
        if (!list.Exists(match)) list.Add(item);
    }

    private void PollEnemyDeaths()
    {
        var enemies = EnemyNPC.All;
        for (int i = 0; i < enemies.Count; i++)
        {
            EnemyNPC enemy = enemies[i];
            if (enemy == null || !enemy.IsSpawned) continue;

            // ตรวจจับมอนสเตอร์ที่กำลังยกโล่บล็อคค้าง (MonsterEnemyNPC.IsGuarding) แล้วโดนตีจนเกราะแตก/ติดมึนงง
            if (enemy is MonsterEnemyNPC monster)
            {
                if (monster.IsAlive && monster.IsGuarding)
                {
                    _trackedGuardingMonsters.Add(monster);
                }
                else if (_trackedGuardingMonsters.Contains(monster))
                {
                    _trackedGuardingMonsters.Remove(monster);
                    if (monster.IsAlive && (monster.IsStunnedNet || monster.IsStaggered) &&
                        CombatHud.IsWithinCombatVisualRange(monster.transform.position, monster.IsBoss))
                    {
                        try
                        {
                            Vector3 shieldPos = monster.transform.position + Vector3.up * (monster.IsBoss ? 1.85f : 1.18f) + monster.transform.forward * (monster.IsBoss ? 1.25f : 0.85f);
                            MMOGuardBreakVFX.SpawnGuardBreak(shieldPos, monster.transform.forward, monster.IsBoss ? 1.45f : 1.0f, triggerCameraShake: false);
                        }
                        catch (Exception ex)
                        {
                            Debug.LogWarning($"[YeenVFXAutoIntegrator] Monster guard break VFX skipped: {ex.Message}");
                        }
                    }
                }
            }

            if (enemy.IsAlive)
            {
                _trackedAliveEnemies.Add(enemy);
            }
            else if (_trackedAliveEnemies.Contains(enemy))
            {
                _trackedAliveEnemies.Remove(enemy);
                // MonsterEnemyNPC สร้างบ่อเลือดตามสเกลความสูงเองแล้วใน HandleBaseOnDeath (ไม่สร้างซ้ำซ้อน)
                if (enemy is MonsterEnemyNPC) continue;
                if (!enemy.IsSpawned || enemy.Object == null || !enemy.Object.IsValid) continue;
                // ตัดระยะเอฟเฟกต์เลือดมอนตายที่อยู่ไกลข้ามแมปเพื่อลดภาระ GPU/Particle
                if (!CombatHud.IsWithinCombatVisualRange(enemy.transform.position, enemy.IsBoss)) continue;
                try
                {
                    MMOMonsterDeathBloodVFX.SpawnDeathBlood(enemy.transform.position, enemy.IsBoss ? 1.85f : -1f);
                }
                catch (Exception ex)
                {
                    Debug.LogWarning($"[YeenVFXAutoIntegrator] Death blood VFX skipped: {ex.Message}");
                }
            }
        }
    }

    // ================================================================================================
    // 6. ตรวจจับการเปิดหีบสมบัติ (แสงทอง 4 เลเยอร์ + เส้นแสงไอเทมลอยโค้งตามระดับความหายากแล้วจางหายเมื่อตกพื้น)
    // ================================================================================================
    private void PollLootChests()
    {
        var chests = LootChest.All;
        for (int i = 0; i < chests.Count; i++)
        {
            LootChest chest = chests[i];
            if (chest == null) continue;

            if (!_trackedChests.TryGetValue(chest, out ChestTrackState state))
            {
                MMOTreasureChestController vfx = chest.GetComponent<MMOTreasureChestController>();
                if (vfx == null)
                {
                    vfx = chest.gameObject.AddComponent<MMOTreasureChestController>();
                }

                // ผูกเฉพาะเอฟเฟกต์แสงทอง 4 เลเยอร์ (ปล่อยให้ LootChest หมุนฝาหีบและลบตัวเองตามระบบเดิมของเพื่อน)
                vfx.BindExternalChest(
                    lidPivot: null,
                    originLocalPosition: new Vector3(0f, 0.56f, 0f),
                    dedicatedPointLight: null,
                    enableStandaloneInput: false,
                    enableDebugHud: false);
                vfx.chestLidPivot = null;

                state = new ChestTrackState
                {
                    vfx = vfx,
                    wasOpened = chest.IsOpened
                };
                _trackedChests.Add(chest, state);
            }

            if (!state.wasOpened && chest.IsOpened)
            {
                state.wasOpened = true;
                _recentOpenedChests.Add(new RecentOpenedChestWindow
                {
                    mouthPosition = chest.transform.position + Vector3.up * 0.65f,
                    expiresAt = Time.unscaledTime + 0.45f,
                    launchedCount = 0
                });

                if (state.vfx != null)
                {
                    try
                    {
                        state.vfx.TriggerOpenChest();
                    }
                    catch (Exception ex)
                    {
                        Debug.LogWarning($"[YeenVFXAutoIntegrator] Chest VFX skipped: {ex.Message}");
                    }
                }
            }
        }
    }

    private void PollRecentChestLootArcs()
    {
        float now = Time.unscaledTime;
        for (int i = _recentOpenedChests.Count - 1; i >= 0; i--)
        {
            if (now > _recentOpenedChests[i].expiresAt)
            {
                _recentOpenedChests.RemoveAt(i);
            }
        }

        var allLoot = LocalPersonalLoot.All;
        for (int i = 0; i < allLoot.Count; i++)
        {
            LocalPersonalLoot loot = allLoot[i];
            if (loot == null || _seenPersonalLoot.Contains(loot)) continue;
            _seenPersonalLoot.Add(loot);

            if (_recentOpenedChests.Count == 0 || loot.Data == null) continue;

            // ค้นหาหีบสมบัติที่เพิ่งเปิดในรัศมี 7.5 เมตร เพื่อปล่อยเส้นแสงโค้งตามระดับไอเทม (ขาวเงิน/ฟ้า/ม่วง/ทอง)
            RecentOpenedChestWindow matchedWindow = null;
            float bestDistSqr = 7.5f * 7.5f;
            Vector3 lootPos = loot.transform.position;

            for (int w = 0; w < _recentOpenedChests.Count; w++)
            {
                Vector3 delta = lootPos - _recentOpenedChests[w].mouthPosition;
                delta.y = 0f;
                float sqr = delta.sqrMagnitude;
                if (sqr <= bestDistSqr)
                {
                    bestDistSqr = sqr;
                    matchedWindow = _recentOpenedChests[w];
                }
            }

            if (matchedWindow != null)
            {
                int idx = matchedWindow.launchedCount++;
                float delay = idx * 0.08f;
                float arcHeight = 1.95f + (idx % 3) * 0.28f;
                var arc = loot.gameObject.AddComponent<YeenChestLootArcRunner>();
                arc.Launch(matchedWindow.mouthPosition, lootPos, loot.Data.tier, delay, 0.72f, arcHeight);
            }
        }
    }

    // ================================================================================================
    // 7. เก็บกวาด Reference ของวัตถุที่ถูกทำลายแล้ว (ป้องกัน Memory Leak)
    // ================================================================================================
    private void CleanupDestroyedTrackingEntries()
    {
        _configuredPlayers.RemoveWhere(p => p == null);
        _hiddenLegacyBlockDomes.RemoveWhere(d => d == null);

        _playerCleanupBuffer.Clear();
        foreach (var kv in _guardBreakHandlers)
        {
            if (kv.Key == null) _playerCleanupBuffer.Add(kv.Key);
        }
        for (int i = 0; i < _playerCleanupBuffer.Count; i++)
        {
            _guardBreakHandlers.Remove(_playerCleanupBuffer[i]);
        }

        _playerCleanupBuffer.Clear();
        foreach (var kv in _mageAttackHandlers)
        {
            if (kv.Key == null) _playerCleanupBuffer.Add(kv.Key);
        }
        for (int i = 0; i < _playerCleanupBuffer.Count; i++)
        {
            _mageAttackHandlers.Remove(_playerCleanupBuffer[i]);
        }

        _skillCtrlCleanupBuffer.Clear();
        foreach (var kv in _mageSkillQHandlers)
        {
            if (kv.Key == null) _skillCtrlCleanupBuffer.Add(kv.Key);
        }
        for (int i = 0; i < _skillCtrlCleanupBuffer.Count; i++)
        {
            _mageSkillQHandlers.Remove(_skillCtrlCleanupBuffer[i]);
        }

        _enemyCleanupBuffer.Clear();
        foreach (EnemyNPC e in _trackedAliveEnemies)
        {
            if (e == null) _enemyCleanupBuffer.Add(e);
        }
        for (int i = 0; i < _enemyCleanupBuffer.Count; i++)
        {
            _trackedAliveEnemies.Remove(_enemyCleanupBuffer[i]);
        }

        _configuredAttackVfxEnemies.RemoveWhere(e => e == null);
        _configuredBossSpecialAnimators.RemoveWhere(a => a == null);
        _skinnedArcaneProjectiles.RemoveWhere(p => p == null);

        _monsterGuardCleanupBuffer.Clear();
        foreach (MonsterEnemyNPC m in _trackedGuardingMonsters)
        {
            if (m == null) _monsterGuardCleanupBuffer.Add(m);
        }
        for (int i = 0; i < _monsterGuardCleanupBuffer.Count; i++)
        {
            _trackedGuardingMonsters.Remove(_monsterGuardCleanupBuffer[i]);
        }

        _popupCleanupBuffer.Clear();
        foreach (FloatingDamagePopup pop in _processedPopups)
        {
            if (pop == null) _popupCleanupBuffer.Add(pop);
        }
        for (int i = 0; i < _popupCleanupBuffer.Count; i++)
        {
            _processedPopups.Remove(_popupCleanupBuffer[i]);
        }

        _chestCleanupBuffer.Clear();
        foreach (var kv in _trackedChests)
        {
            if (kv.Key == null) _chestCleanupBuffer.Add(kv.Key);
        }
        for (int i = 0; i < _chestCleanupBuffer.Count; i++)
        {
            _trackedChests.Remove(_chestCleanupBuffer[i]);
        }

        _lootCleanupBuffer.Clear();
        foreach (LocalPersonalLoot it in _seenPersonalLoot)
        {
            if (it == null) _lootCleanupBuffer.Add(it);
        }
        for (int i = 0; i < _lootCleanupBuffer.Count; i++)
        {
            _seenPersonalLoot.Remove(_lootCleanupBuffer[i]);
        }
    }
}

/// <summary>
/// คอมโพเนนต์ช่วยยิงไอเทมที่ดรอปจากหีบสมบัติให้ลอยเป็นเส้นโค้งพร้อมเส้นแสงสีตามระดับความหายาก
/// แล้วหยุดปล่อยเส้นแสงให้จางหายไปอย่างสะอาดทันทีที่ไอเทมตกลงพื้น (ไม่แก้ไข LocalPersonalLoot.cs ของเพื่อน)
/// </summary>
internal sealed class YeenChestLootArcRunner : MonoBehaviour
{
    private Vector3 _startPos;
    private Vector3 _endPos;
    private float _delay;
    private float _duration;
    private float _arcHeight;
    private float _elapsed;
    private bool _launched;
    private bool _trailStarted;
    private ItemTier _tier;
    private TrailRenderer _trail;

    public void Launch(Vector3 startPos, Vector3 endPos, ItemTier tier, float delay, float duration, float arcHeight)
    {
        _startPos = startPos;
        _endPos = endPos;
        _tier = tier;
        _delay = Mathf.Max(0f, delay);
        _duration = Mathf.Max(0.25f, duration);
        _arcHeight = Mathf.Max(0.8f, arcHeight);
        _elapsed = 0f;
        _trailStarted = false;
        _launched = true;

        transform.position = _startPos;
    }

    private void Update()
    {
        if (!_launched) return;

        _elapsed += Time.deltaTime;
        if (_elapsed < _delay)
        {
            transform.position = _startPos;
            return;
        }

        if (!_trailStarted)
        {
            _trailStarted = true;
            Transform trailAnchor = transform.Find("Visual");
            if (trailAnchor == null) trailAnchor = transform;
            _trail = MMOTreasureChestController.AttachLootArcTrail(trailAnchor, _tier, 0.36f);
            if (_trail != null)
            {
                _trail.Clear();
                _trail.emitting = true;
            }
        }

        float t = Mathf.Clamp01((_elapsed - _delay) / _duration);
        Vector3 pos = Vector3.Lerp(_startPos, _endPos, t);
        pos.y += 4f * _arcHeight * t * (1f - t);
        transform.position = pos;

        if (t >= 1f)
        {
            transform.position = _endPos;
            _launched = false;

            if (_trail != null)
            {
                _trail.emitting = false;
                Destroy(_trail.gameObject, _trail.time + 0.12f);
                _trail = null;
            }

            Destroy(this);
        }
    }

    private void OnDestroy()
    {
        if (_launched)
        {
            transform.position = _endPos;
        }
        if (_trail != null)
        {
            _trail.emitting = false;
            Destroy(_trail.gameObject, _trail.time + 0.12f);
        }
    }
}

/// <summary>
/// ตัวเชื่อมปลดหางไฟ TrailRenderer อย่างนุ่มนวลและเสกแรงระเบิดลูกไฟ (Layer 4 จาก yeen VFX)
/// ทันทีเมื่อ ArcaneProjectile ของจอมเวท Elara ชนศัตรูหรือสิ้นสุดระยะ (ไม่แก้ไข ArcaneProjectile.cs ของเพื่อน)
/// </summary>
internal sealed class YeenArcaneToFireballBridge : MonoBehaviour
{
    private ArcaneProjectile _projectile;
    private GameObject _skinRoot;
    private float _visualScale = 0.42f;
    private bool _isLocalOwner;
    private Vector3 _lastPosition;
    private Vector3 _lastForward = Vector3.forward;
    private bool _initialized;

    public void Initialize(ArcaneProjectile projectile, GameObject skinRoot, float visualScale, bool isLocalOwner)
    {
        _projectile = projectile;
        _skinRoot = skinRoot;
        _visualScale = Mathf.Clamp(visualScale, 0.2f, 2.0f);
        _isLocalOwner = isLocalOwner;
        _lastPosition = transform.position;
        _lastForward = transform.forward;
        _initialized = true;
    }

    private void LateUpdate()
    {
        if (!_initialized) return;
        _lastPosition = transform.position;
        if (transform.forward.sqrMagnitude > 0.001f)
            _lastForward = transform.forward;
    }

    private void OnDestroy()
    {
        if (!_initialized || !Application.isPlaying) return;
        // ป้องกันการเสก Object ระเบิด/หางไฟค้างระหว่างสลับฉากกลับ Lobby หรือปิดเกม!
        if (YeenVFXAutoIntegrator.IsAppQuittingOrSceneUnloading) return;
        if (!gameObject.scene.IsValid() || !gameObject.scene.isLoaded) return;
        if (_projectile != null && !_projectile.HasImpactedOrExpired) return;

        // ปลดหางไฟ TrailRenderer ออกมาให้ค่อยๆ จางเนียนไม่ขาดแหว่ง
        if (_skinRoot != null)
        {
            TrailRenderer[] trails = _skinRoot.GetComponentsInChildren<TrailRenderer>(true);
            for (int i = 0; i < trails.Length; i++)
            {
                if (trails[i] == null) continue;
                trails[i].transform.SetParent(null, true);
                trails[i].emitting = false;
                Destroy(trails[i].gameObject, Mathf.Max(0.25f, trails[i].time + 0.1f));
            }
        }

        // เสกแรงระเบิดลูกไฟ (Layer 4) ขนาดพอดีตัวจอมเวทตรงจุดปะทะ (คุม VFX Budget ใน Co-op สำหรับ Remote Player)
        if (_isLocalOwner || MultiplayerPerformanceManager.ShouldSpawnWorldVfx(_lastPosition, false, isBoss: false, maxDistanceOverride: 34f))
            MMOMageFireballVFX.SpawnExplosionVisual(_lastPosition, -_lastForward, _visualScale);
    }
}
