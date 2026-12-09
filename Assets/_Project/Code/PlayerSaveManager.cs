using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;
using Firebase.Firestore;
using UnityEngine;

public enum CloudSaveState
{
    Idle = 0,
    Saving = 1,
    CloudSaved = 2,
    LocalBackupOnly = 3
}

// โครงสร้างข้อมูลช่องกระเป๋าแต่ละช่องสำหรับบันทึกลงไฟล์ JSON / Firestore
[Serializable]
public class SavedInventorySlotData
{
    public int slotIndex;         // ตำแหน่งช่องกระเป๋าที่แน่นอน (0..47)
    public string instanceId;     // รหัสอ้างอิงเฉพาะชิ้น
    public string itemId;         // รหัสไอเทม
    public int quantity;          // จำนวนในช่อง
    public int enhancementLevel;  // ระดับการตีบวก (+0..+10)
    public int enhanceFailStacks; // แต้ม Pity (Failstack) สะสมเมื่อตีบวกพลาด
    public bool isLocked;         // ล็อกไอเทมป้องกันเผลอขาย/ทิ้ง/ย่อยตีบวก
}

// โครงสร้างข้อมูลอุปกรณ์ที่สวมใส่อยู่ใน 4 ช่องหลัก (Sword, Shield, Armor, Pants)
[Serializable]
public class SavedEquippedSlotData
{
    public int slotType;         // ประเภทช่องอุปกรณ์ ((int)EquipmentSlotType)
    public string instanceId;    // รหัสอ้างอิงเฉพาะชิ้น
    public string itemId;        // รหัสไอเทม
    public int enhancementLevel; // ระดับการตีบวก (+0..+10)
}

// โครงสร้างข้อมูลการผูกปุ่มลัด Hotbar (ช่อง 1 ถึง 6) สำหรับบันทึกลงไฟล์ JSON
[Serializable]
public class SavedHotbarBindingData
{
    public int hotbarIndex;        // ตำแหน่งปุ่มลัด 0..5 (ตรงกับปุ่ม 1..6)
    public int inventorySlotIndex; // ตำแหน่งช่องกระเป๋าที่ผูกไว้
    public string instanceId;      // รหัสอ้างอิงเฉพาะชิ้น
    public string itemId;          // รหัสไอเทม
}

// โครงสร้างข้อมูลสถิติการล่ามอนสเตอร์/บอสในสารานุกรม (Bestiary Cloud Persistence)
[Serializable]
public class SavedBestiaryEntryData
{
    public string speciesId;
    public int killCount;
    public float bestClearSeconds;
}

// โครงสร้างข้อมูลเซฟผู้เล่นทั้งหมด (Player Save Data Schema v2 — รองรับ Firestore Cloud Sync + Anti-Rollback Revision)
[Serializable]
public class PlayerSaveData
{
    public int schemaVersion = 8;
    public int saveRevision = 0; // เลขเวอร์ชันเซฟแบบเพิ่มทางเดียว (ป้องกันการย้อนเซฟ / Rollback)
    public string playerKey;
    public string playerName;
    public int avatarId = 0; // รหัสรูปโปรไฟล์จากหน้า Lobby (0..3)
    public int characterIdentityId = 0; // รหัสตัวละครที่ล็อกผูกขาดกับ Profile นี้ (0=Aurelia, 1=Elara)
    public long profileCreatedUtcTicks; // เวลาสร้าง Profile นี้ (กันเซฟเก่าบน Cloud จาก Profile ที่ถูกลบมาทับ Profile ใหม่)
    public long lastSavedUtcTicks;
    public bool hasInitializedOnce;

    // ข้อมูลเลเวล ค่าประสบการณ์ แต้มสเตตัส และเงิน Gold
    public int level = 1;
    public int experience = 0;
    public int unspentStatPoints = 0;
    public int statSTR = 0;
    public int statVIT = 0;
    public int statEND = 0;
    public int statAGI = 0;
    public int gold = 0;
    public int currentHealth = 100;
    public float currentStamina = 100f;

    // รายการไอเทมในกระเป๋า, อุปกรณ์ที่สวมใส่, ปุ่มลัด Hotbar 1-6, หินเทเลพอร์ต และสารานุกรมบอส (Bestiary)
    public List<SavedInventorySlotData> inventorySlots = new List<SavedInventorySlotData>();
    public List<SavedEquippedSlotData> equippedSlots = new List<SavedEquippedSlotData>();
    public List<SavedHotbarBindingData> hotbarBindings = new List<SavedHotbarBindingData>();
    public List<string> unlockedWaystones = new List<string>();
    public List<SavedBestiaryEntryData> bestiaryEntries = new List<SavedBestiaryEntryData>();
    public List<string> discoveredBossDrops = new List<string>();

    // ข้อมูล Side Quests & Daily Bounties (ซิงก์ขึ้น Firestore พร้อมตรวจสอบวันที่จาก Server Timestamp!)
    public string dailyBountyUtcDate = "";
    public List<string> completedDailyBountyIds = new List<string>();
    public List<string> completedSideQuestIds = new List<string>();

    // ข้อมูลกิจกรรมเช็คอิน 7 วัน และของขวัญผู้เล่นใหม่ (ซิงก์ Cloud/Local ป้องกันรับซ้ำข้ามเครื่อง)
    public bool newbieGiftClaimed = false;
    public string dailyCheckInStartDate = "";
    public int dailyCheckInMask = 0;
    public string dailyCheckInLastClaimDate = "";
    public int dailyCheckInCycles = 0;

    // ข้อมูลระบบตกปลา (Schema v5-v6 + EquippedRodTier / CatchStreak)
    public int fishingRodTier = -1;
    public int fishingEquippedRodTier = -1;
    public int fishingReelTier = 0;
    public string fishingEquippedBaitId = "";
    public int fishingMilestonesMask = 0;
    public int fishingBountiesCompleted = 0;
    public int fishingCatchStreak = 0;
    public int fishingBestCatchStreak = 0;
    public List<SavedFishingBaitCount> fishingBaits = new List<SavedFishingBaitCount>();
    public List<CaughtFishRecord> fishingBag = new List<CaughtFishRecord>();
    public List<FishpediaEntryData> fishingPedia = new List<FishpediaEntryData>();

    // ข้อมูลตู้กาชาปองและเอฟเฟคคันเบ็ด (Schema v7)
    public string fishingEquippedRodVfxId = "";
    public int fishingGachaTickets = 0;
    public int fishingGachaPullCount = 0;
    public int fishingGachaEpicPity = 0;
    public int fishingGachaLegendPity = 0;
    public int fishingVfxMilestonesMask = 0;
    public List<string> fishingOwnedRodVfxIds = new List<string>();

    // ค่าแฮช SHA-256 สำหรับตรวจสอบความสมบูรณ์ของไฟล์เซฟ (ป้องกันการเปิดไฟล์ JSON แก้ค่าสเตตัส/เงิน/ตีบวก)
    public string integrityHash = "";
}

/// <summary>
/// ระบบบันทึกและกู้คืนข้อมูลผู้เล่นแบบป้องกันข้อมูลสูญหาย 100% (Crash-Safe Atomic JSON Player Persistence System)
///   - บันทึกแบบ Atomic (.tmp -> .json พร้อมสำรอง .bak) ป้องกันไฟล์เสียเมื่อเกมหลุดหรือปิดกะทันหัน
///   - บันทึกข้อมูลครบถ้วน: เลเวล, EXP, สเตตัส, Gold, รูปโปรไฟล์ Lobby Avatar, ช่องกระเป๋า และอุปกรณ์สวมใส่ 4 ชิ้น
///   - ผู้เล่นที่กลับเข้าเกมใหม่หลังหลุด (Returning Player) จะถูกส่งไปเกิดใน Safe / Comfort Zone เสมอ
/// </summary>
[DisallowMultipleComponent]
public class PlayerSaveManager : MonoBehaviour
{
    public static PlayerSaveManager Instance { get; private set; }

    public const float PeriodicAutoSaveSeconds = 15f;

    // ตัวแปรสำหรับสลับคีย์ผู้เล่นในการจำลองทดสอบ
    public static string OverridePlayerKeyForTesting { get; set; }

    public bool HasLoadedOrInitialized { get; private set; }
    public bool LastLoadWasReturningPlayer { get; private set; }
    // ระบุว่าไฟล์เซฟล่าสุดที่โหลดถูกตรวจพบความไม่ตรงกันของลายเซ็น SHA-256 หรือไม่
    public bool LastLoadWasTampered { get; private set; }
    // ระบุว่าซิงก์ข้อมูลจาก Firebase Firestore สำเร็จในรอบนี้หรือไม่
    public bool LastSyncUsedFirestore { get; private set; }
    public int CurrentSaveRevision => _currentSaveRevision;
    public string ActiveSavePath => GetSavePath(ResolveActivePlayerKey());
    public string LastSaveReason { get; private set; }
    private float _lastCloudFallbackToastAt = -999f;
    private bool _wasCloudSaveDeferred;
    private const float CloudFallbackToastCooldownSeconds = 90f;

    public bool LastLoadRecoveredFromBackup { get; private set; }

    private void NotifyCloudFallbackToastIfDue()
    {
        _wasCloudSaveDeferred = true;
        float now = Time.unscaledTime;
        if (now - _lastCloudFallbackToastAt < CloudFallbackToastCooldownSeconds) return;
        _lastCloudFallbackToastAt = now;
        PlayerStatusHud.Instance?.ShowToast(
            GameLocalization.T(
                "⚠ Cloud Save offline — saved safely to local backup (auto-retrying).",
                "⚠ Cloud Save ขัดข้องชั่วคราว — บันทึกลงเครื่องไว้แล้ว (จะลองซิงก์ใหม่อัตโนมัติ)"),
            new Color(1f, 0.78f, 0.30f), 3.6f);
    }

    private void NotifyCloudRecoveredIfNeeded()
    {
        if (!_wasCloudSaveDeferred) return;
        _wasCloudSaveDeferred = false;
        PlayerStatusHud.Instance?.ShowToast(
            GameLocalization.T("☁ Cloud Save reconnected & synced!", "☁ เชื่อมต่อและซิงก์ Cloud Save สำเร็จแล้ว!"),
            new Color(0.40f, 0.94f, 0.68f), 2.8f);
    }

    public CloudSaveState CurrentSaveState { get; private set; } = CloudSaveState.Idle;
    public string LastSaveStatusText { get; private set; } = string.Empty;
    public static event Action<CloudSaveState, string> SaveStateChanged;

    private const string SaveIntegritySalt = "GMMO_V1_SAVE_SEAL_94A7";
    private const int CurrentSchemaVersion = 8;
    private const float FirestoreRetryCooldownSeconds = 30f;

    // พิกัด Safe Zone สำรองให้ตรงกับเมืองหลักของแผนที่ FinalTestv1 เสมอ
    private static readonly Vector3 DefaultSafeZoneCenter = new Vector3(0f, 6.0f, 0f);
    private const float DefaultSafeZoneRadius = 310.0f;
    private static readonly Vector3 DefaultSafeZoneReconnectOffset = new Vector3(0f, 0.15f, 34.0f);

    public bool IsRestoring => _restoringNow;
    private bool _dirty;
    private float _nextPeriodicSaveTime;
    private bool _restoringNow;
    private int _currentSaveRevision;
    private bool _cloudSyncInFlight;
    private bool _hasCompletedInitialCloudReconcile;
    private bool _needsInitialCloudReconcileRetry;
    private float _nextFirestoreRetryRealtime;
    private bool _hasPendingCloudUpload;
    private string _pendingCloudUid;
    private PlayerSaveData _pendingCloudData;
    private string _pendingCloudJson;
    private FirebaseFirestore _cachedFirestoreDb;

    // Session Lock (1 บัญชี = 1 หน้าต่างหลัก ป้องกันเปิด 2 จอบัญชีเดียวกันแล้วเซฟทับกัน) + วันที่จริงจาก Server Timestamp
    private static string s_sessionInstanceId;
    public static string SessionInstanceId => string.IsNullOrEmpty(s_sessionInstanceId) ? (s_sessionInstanceId = Guid.NewGuid().ToString("N")) : s_sessionInstanceId;
    public static string CloudServerUtcDate { get; private set; } = string.Empty;
    public static double CloudServerUtcOffsetSeconds { get; private set; } = 0d;
    public static bool HasVerifiedServerClock => !string.IsNullOrEmpty(CloudServerUtcDate);

    /// <summary>เวลาเซิร์ฟเวอร์จริงแบบ Unix Seconds (UTC) ใช้ร่วมกันทุกคนทุกห้อง (ชดเชยความคลาดเคลื่อนนาฬิกาเครื่องด้วย Firestore Server Timestamp อัตโนมัติ)</summary>
    public static long GetRealServerUtcUnixSeconds()
    {
        return DateTimeOffset.UtcNow.ToUnixTimeSeconds() + (long)Math.Round(CloudServerUtcOffsetSeconds);
    }
    private bool _sessionSupersededByAnotherClient;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStaticEvents()
    {
        SaveStateChanged = null;
        Instance = null;
        s_sessionInstanceId = Guid.NewGuid().ToString("N");
        CloudServerUtcDate = string.Empty;
        CloudServerUtcOffsetSeconds = 0d;
        s_legacySaveMigrated = false;
    }

    private void NotifySaveState(CloudSaveState state, string statusText)
    {
        CurrentSaveState = state;
        LastSaveStatusText = statusText;
        SaveStateChanged?.Invoke(state, statusText);
    }

    public static PlayerSaveManager EnsureExists()
    {
        if (Instance != null) return Instance;
        var existing = FindAnyObjectByType<PlayerSaveManager>();
        if (existing != null)
        {
            Instance = existing;
            return existing;
        }

        var go = new GameObject("PlayerSaveManager");
        return go.AddComponent<PlayerSaveManager>();
    }

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;
        _nextPeriodicSaveTime = Time.unscaledTime + PeriodicAutoSaveSeconds;
    }

    private void OnDestroy()
    {
        if (HasLoadedOrInitialized)
            SaveNow("OnDestroy");
        if (Instance == this) Instance = null;
    }

    private void OnApplicationQuit()
    {
        if (HasLoadedOrInitialized)
            SaveNow("OnApplicationQuit");
    }

    private void OnApplicationPause(bool pauseStatus)
    {
        if (pauseStatus && HasLoadedOrInitialized)
            SaveNow("OnApplicationPause");
    }

    private void Update()
    {
        var combat = PlayerCombat.Local;
        var inv = InventoryManager.Local;

        if (!HasLoadedOrInitialized)
        {
            if (combat != null && combat.IsSpawned && combat.IsLocallyControlled && inv != null && inv.IsActivated)
            {
                InitializeOrRestorePlayer(combat, inv);
            }
            return;
        }

        if (Time.unscaledTime >= _nextPeriodicSaveTime)
        {
            _nextPeriodicSaveTime = Time.unscaledTime + PeriodicAutoSaveSeconds;
            if (_dirty)
                SaveNow("Periodic15sAutoSave");
        }

        // ลองซิงก์ขึ้น Firestore ใหม่อัตโนมัติหลังพ้นช่วง Cooldown 30 วินาที (ไม่ปิดถาวรทั้งเซสชันเมื่อเน็ตกระตุกชั่วคราว)
        if (_needsInitialCloudReconcileRetry && !_cloudSyncInFlight && Time.unscaledTime >= _nextFirestoreRetryRealtime)
        {
            string retryUid = ResolveLoggedInFirebaseUid();
            if (!string.IsNullOrEmpty(retryUid) && combat != null && combat.IsSpawned && inv != null && inv.IsActivated)
            {
                _needsInitialCloudReconcileRetry = false;
                PlayerSaveData localNow = LoadFromDisk(ResolveActivePlayerKey());
                _ = ReconcileWithFirestoreAsync(retryUid, localNow, combat, inv);
            }
        }
        else if (_hasPendingCloudUpload && !_cloudSyncInFlight && Time.unscaledTime >= _nextFirestoreRetryRealtime)
        {
            _hasPendingCloudUpload = false;
            if (!string.IsNullOrEmpty(_pendingCloudUid) && _pendingCloudData != null && !string.IsNullOrEmpty(_pendingCloudJson))
            {
                if (_pendingCloudData.saveRevision < _currentSaveRevision)
                    ClearPendingCloudUpload();
                else
                    _ = PushSaveToFirestoreAsync(_pendingCloudUid, _pendingCloudData, _pendingCloudJson);
            }
        }
    }

    // ------------------------------------------------------------------ การระบุตัวตนผู้เล่นและที่อยู่ไฟล์เซฟ

    /// <summary>คืนค่าคีย์ระดับบัญชีหลัก (ก่อนแยกช่อง Profile 1/2/3)</summary>
    public static string ResolveBaseAccountKey()
    {
        if (!string.IsNullOrEmpty(OverridePlayerKeyForTesting))
            return OverridePlayerKeyForTesting;

        if (GoogleAPI.instance != null)
        {
            if (!string.IsNullOrEmpty(GoogleAPI.instance.uuid))
                return "uid_" + GoogleAPI.instance.uuid;
            if (!string.IsNullOrEmpty(GoogleAPI.instance.username))
                return "user_" + GoogleAPI.instance.username;
        }

        // แยกคีย์เซฟออฟไลน์ระหว่าง Unity Editor กับ Standalone Build (.exe) เพื่อไม่ให้เซฟทับกันเมื่อเปิดทดสอบ Co-op 2 จอบนเครื่องเดียว
        return Application.isEditor ? "LocalSandboxPlayer" : "LocalSandboxPlayer_Standalone";
    }

    public static string ResolveActivePlayerKey()
    {
        string baseKey = ResolveBaseAccountKey();
        if (!string.IsNullOrEmpty(OverridePlayerKeyForTesting))
            return baseKey;

        if (CharacterProfileManager.HasSelectedProfileForSession && CharacterProfileManager.ActiveProfileSlot >= 0)
            return CharacterProfileManager.ResolveSaveKeyForSlot(baseKey, CharacterProfileManager.ActiveProfileSlot);

        return baseKey;
    }

    private static bool s_legacySaveMigrated;

    public static string GetSaveDirectory()
    {
        string targetDir = Path.Combine(Application.persistentDataPath, "PlayerSaves");
        if (!s_legacySaveMigrated)
        {
            s_legacySaveMigrated = true;
            TryMigrateLegacyTogetherWeStrongSaves(targetDir);
        }
        return targetDir;
    }

    /// <summary>
    /// ย้ายไฟล์เซฟผู้เล่นและโปรไฟล์ตัวละครเดิมจากชื่อเกมเก่า (TogetherWeStrongTeam/TogetherWeStrong)
    /// มายังชื่อเกมใหม่ (Kingdom of the Titans) อัตโนมัติแบบไม่เขียนทับไฟล์ใหม่ที่มีอยู่แล้ว
    /// </summary>
    private static void TryMigrateLegacyTogetherWeStrongSaves(string targetSaveDir)
    {
        try
        {
            // ใช้ไฟล์ Sentinel เพื่อย้ายเซฟเก่าเพียงครั้งเดียว ป้องกันการคืนชีพตัวละครที่ผู้เล่นตั้งใจลบไปแล้ว!
            string sentinelPath = Path.Combine(targetSaveDir, ".legacy_migrated_v1");
            if (File.Exists(sentinelPath)) return;

            string currentRoot = Application.persistentDataPath;
            if (string.IsNullOrEmpty(currentRoot)) return;
            DirectoryInfo productDir = new DirectoryInfo(currentRoot);
            DirectoryInfo companyDir = productDir.Parent;
            DirectoryInfo localLowDir = companyDir?.Parent;
            if (localLowDir == null || !localLowDir.Exists) return;

            string[] legacyProductPaths =
            {
                Path.Combine(localLowDir.FullName, "TogetherWeStrongTeam", "TogetherWeStrong"),
                Path.Combine(localLowDir.FullName, "Kingdom of the Titans Team", "Kingdom of the Titans ")
            };

            for (int i = 0; i < legacyProductPaths.Length; i++)
            {
                string legacyRoot = legacyProductPaths[i];
                if (string.Equals(legacyRoot.TrimEnd('\\', '/'), currentRoot.TrimEnd('\\', '/'), StringComparison.OrdinalIgnoreCase))
                    continue;
                string legacySaves = Path.Combine(legacyRoot, "PlayerSaves");
                if (!Directory.Exists(legacySaves)) continue;

                Directory.CreateDirectory(targetSaveDir);
                string[] files = Directory.GetFiles(legacySaves);
                int copied = 0;
                for (int f = 0; f < files.Length; f++)
                {
                    string src = files[f];
                    string name = Path.GetFileName(src);
                    if (string.IsNullOrEmpty(name) || name.StartsWith(".", StringComparison.Ordinal)) continue;
                    string dst = Path.Combine(targetSaveDir, name);
                    if (!File.Exists(dst))
                    {
                        File.Copy(src, dst, overwrite: false);
                        copied++;
                    }
                    else if (name.EndsWith(".json", StringComparison.OrdinalIgnoreCase) &&
                             !name.EndsWith("_profiles.json", StringComparison.OrdinalIgnoreCase))
                    {
                        // กรณีผู้เล่นเผลอเข้าเกมชื่อใหม่แล้วสร้างตัว Lv.1 ทับก่อนแพตช์นี้:
                        // ถ้าไฟล์เซฟเก่าจาก TogetherWeStrong มี saveRevision หรือเลเวลสูงกว่าอย่างชัดเจน ให้กู้ของเดิมกลับมาทับอัตโนมัติ!
                        if (ShouldLegacySaveReplaceNewerEmptySave(src, dst))
                        {
                            File.Copy(src, dst, overwrite: true);
                            copied++;
                        }
                    }
                }
                if (copied > 0)
                    Debug.Log($"[PlayerSaveManager] Migrated/restored {copied} legacy save/profile file(s) from '{legacySaves}' to '{targetSaveDir}'.");
            }

            Directory.CreateDirectory(targetSaveDir);
            File.WriteAllText(sentinelPath, DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture));
        }
        catch (Exception ex)
        {
            Debug.LogWarning($"[PlayerSaveManager] Legacy save migration skipped: {ex.Message}");
        }
    }

    private static bool ShouldLegacySaveReplaceNewerEmptySave(string legacyPath, string currentPath)
    {
        try
        {
            string legacyRaw = File.ReadAllText(legacyPath);
            string currentRaw = File.ReadAllText(currentPath);
            if (string.IsNullOrWhiteSpace(legacyRaw) || string.IsNullOrWhiteSpace(currentRaw))
                return !string.IsNullOrWhiteSpace(legacyRaw);

            PlayerSaveData legacy = JsonUtility.FromJson<PlayerSaveData>(legacyRaw);
            PlayerSaveData current = JsonUtility.FromJson<PlayerSaveData>(currentRaw);
            if (legacy == null || !legacy.hasInitializedOnce) return false;
            if (current == null || !current.hasInitializedOnce) return true;

            if (legacy.saveRevision > current.saveRevision) return true;
            if (legacy.level > current.level) return true;
            return false;
        }
        catch
        {
            return false;
        }
    }

    public static string GetSavePath(string playerKey)
    {
        string sanitized = SanitizeFileName(string.IsNullOrEmpty(playerKey) ? "LocalSandboxPlayer" : playerKey);
        return Path.Combine(GetSaveDirectory(), sanitized + ".json");
    }

    private static string SanitizeFileName(string raw)
    {
        var sb = new StringBuilder(raw.Length);
        char[] invalid = Path.GetInvalidFileNameChars();
        for (int i = 0; i < raw.Length; i++)
        {
            char c = raw[i];
            bool bad = Array.IndexOf(invalid, c) >= 0 || c == ' ';
            sb.Append(bad ? '_' : c);
        }
        return sb.Length > 0 ? sb.ToString() : "LocalSandboxPlayer";
    }

    // ------------------------------------------------------------------ การโหลดและกู้คืนข้อมูลผู้เล่น

    public void InitializeOrRestorePlayer(PlayerCombat combat, InventoryManager inv)
    {
        if (combat == null || inv == null) return;
        HasLoadedOrInitialized = true;

        string key = ResolveActivePlayerKey();
        string firebaseUid = ResolveLoggedInFirebaseUid();
        _hasCompletedInitialCloudReconcile = string.IsNullOrEmpty(firebaseUid);

        PlayerSaveData loaded = LoadFromDisk(key);
        if (loaded != null && loaded.hasInitializedOnce && !IsSaveCompatibleWithActiveProfile(loaded, allowAdoptFreshSlot: true))
        {
            Debug.LogWarning($"[PlayerSaveManager] Rejected incompatible local save '{key}' (saveHero={loaded.characterIdentityId}, activeHero={CharacterProfileManager.ActiveCharacterId}) — starting fresh Lv.1 profile.");
            loaded = null;
        }

        if (loaded != null && loaded.hasInitializedOnce)
        {
            if (CharacterProfileManager.HasSelectedProfileForSession &&
                CharacterProfileManager.ActiveProfileSlot >= 0 &&
                (loaded.characterIdentityId != (int)CharacterProfileManager.ActiveCharacterId ||
                 CharacterProfileManager.ActiveProfileDeletedUtcTicks > 0L))
            {
                CharacterProfileManager.AdoptRecoveredSaveMetadata(CharacterProfileManager.ActiveProfileSlot, loaded);
            }
            _currentSaveRevision = Mathf.Max(0, loaded.saveRevision);
            ApplyLoadedDataToPlayer(loaded, combat, inv, sourceLabel: $"Disk '{GetSavePath(key)}'");
        }
        else
        {
            _currentSaveRevision = 0;
            LastLoadWasReturningPlayer = false;
            // ล้าง Static Waystones และ Bestiary ที่อาจค้างมาจาก Profile อื่นในเซสชันเดียวกัน (กันข้อมูลรั่วข้าม Profile!)
            TeleportWaystone.ResetUnlockedForTesting();
            DailyCheckInManager.ResetForFreshCharacter();
            BossBestiaryTracker.ResetSessionCacheForNewProfile();
            FishingInventoryState.ResetToDefaults(notify: false);
            // แจกชุดเริ่มต้นสำหรับผู้เล่นใหม่ (ดาบ Iron GreatSword สวมใส่ในช่อง WEAPON + ยาเลือด Healing Potion x3 ผูกปุ่มลัดช่อง [2])
            GrantFirstTimeStarterKit(inv);
            Debug.Log($"[PlayerSaveManager] FIRST-TIME PLAYER '{key}' -> cleared waystones, granted starter kit, keeping New Player Start Point {combat.transform.position}.");
            // หากล็อกอิน Google/Firebase อยู่ ห้ามเพิ่งเขียนไฟล์ Lv.1 ทับดิสก์ก่อน ReconcileWithFirestoreAsync ตรวจเซฟจริงจาก Cloud เสร็จ!
            // เพื่อป้องกันกรณีเครื่องใหม่/เปลี่ยนโฟลเดอร์เซฟเผลอเขียน Rev.1 ทับข้อมูลเดิมก่อน Cloud โหลดเสร็จ
            if (string.IsNullOrEmpty(firebaseUid))
                SaveNow("InitialNewPlayerProfile");
        }

        // หากผู้เล่นล็อกอินผ่าน Google/Firebase (มี uuid) ให้ซิงก์รวมกับ Firestore (players/{uuid}/profile/save) เพื่อรวมเซฟให้ตรงกับระบบ Quest
        if (!string.IsNullOrEmpty(firebaseUid))
        {
            _ = ReconcileWithFirestoreAsync(firebaseUid, loaded, combat, inv);
        }
    }

    private void ApplyLoadedDataToPlayer(PlayerSaveData loaded, PlayerCombat combat, InventoryManager inv, string sourceLabel)
    {
        if (loaded == null || combat == null || inv == null) return;

        LastLoadWasReturningPlayer = true;
        _currentSaveRevision = Mathf.Max(_currentSaveRevision, loaded.saveRevision);
        ClearPendingCloudUpload();
        _restoringNow = true;
        try
        {
            // ซิงก์รหัสโปรไฟล์ Avatar จากเซฟ (หากไม่ได้เข้าผ่านหน้า Lobby ใหม่)
            var capsule = combat.GetComponent<PlayerCapsule>();
            if (capsule != null && GoogleAPI.instance == null)
            {
                capsule.SetAvatarIndex(loaded.avatarId);
            }

            // ตรวจสอบและ Clamp ข้อมูลเซฟให้เข้ากับเพดาน Lv.30 Cap และเพดาน Stamina 150 เสมอ
            loaded.level = Mathf.Clamp(loaded.level, 1, PlayerCombat.MaxLevel);
            if (loaded.level >= PlayerCombat.MaxLevel) loaded.experience = 0;

            combat.ApplySaveData(loaded);
            FishingInventoryState.RestoreSaveData(loaded, LastLoadWasTampered);
            inv.RestoreSaveData(loaded);
            TeleportWaystone.RestoreSaveData(loaded);
            BossBestiaryTracker.RestoreSaveData(loaded);
            DailyCheckInManager.RestoreSaveData(loaded);
            // เมื่อผู้เล่นกลับเข้าเกมในเขตปลอดภัย (Comfort SafeZone) ให้ฟื้นฟู HP และ Stamina เต็ม 100% ทันที
            // ป้องกันปัญหาผู้เล่นเพิ่งเข้าห้องมายังไม่ทันโดนตีแต่เลือดแหว่งค้างจากเซสชันก่อน (เช่น 415/441)
            combat.ApplySaveHealthAndStamina(combat.MaxHealth, combat.MaxStamina);

            // ส่งผู้เล่นที่กลับเข้ามาเกิดในเขตปลอดภัย (ใช้พิกัดเมืองหลัก FinalTestv1 เป็น Fallback เสมอ)
            SafeZone safe = SafeZone.Instance != null
                ? SafeZone.Instance
                : SafeZone.EnsureAt(
                    DefaultSafeZoneCenter,
                    DefaultSafeZoneRadius,
                    DefaultSafeZoneReconnectOffset,
                    showProceduralVisuals: false);
            Vector3 safePos = safe.ReconnectSpawnPosition;
            combat.TeleportTo(safePos, bypassCooldown: true);
        }
        finally
        {
            _restoringNow = false;
        }

        Debug.Log($"[PlayerSaveManager] RETURNING PLAYER restored from {sourceLabel} -> Rev.{loaded.saveRevision}, Lv.{loaded.level}, Gold={loaded.gold}, Avatar={loaded.avatarId}, Slots={loaded.inventorySlots.Count}, Equipped={loaded.equippedSlots.Count}. Spawned in Comfort Zone {combat.transform.position}.");
    }

    /// <summary>
    /// คืนค่า Firebase UID เฉพาะเมื่อผู้เล่นล็อกอินผ่าน Lobby (Google Sign-In) และไม่ได้ใช้ Override Test Key
    /// </summary>
    public static string ResolveLoggedInFirebaseUid()
    {
        if (!string.IsNullOrEmpty(OverridePlayerKeyForTesting))
            return string.Empty;
        if (GoogleAPI.instance != null && !string.IsNullOrEmpty(GoogleAPI.instance.uuid))
            return GoogleAPI.instance.uuid;
        return string.Empty;
    }

    private FirebaseFirestore TryGetFirestoreDb()
    {
        if (Time.unscaledTime < _nextFirestoreRetryRealtime) return null;
        if (_cachedFirestoreDb != null) return _cachedFirestoreDb;
        try
        {
            var db = FirebaseFirestore.DefaultInstance;
            // ปิด offline persistence (LevelDB) เพื่อไม่ให้เกมแครชเมื่อเปิดทดสอบ 2 จอพร้อมกันบนเครื่องเดียว (เหมือน GoogleAPI และ QuestNPC)
            // หาก Firestore ถูกเริ่มใช้งานไปแล้ว (เช่น จากการลบสล็อตใน Lobby) Settings จะถูกล็อก ให้ข้าม error นี้และยังคืน instance เดิมได้ตามปกติ
            try { db.Settings.PersistenceEnabled = false; } catch (InvalidOperationException) { }
            _cachedFirestoreDb = db;
            return _cachedFirestoreDb;
        }
        catch (Exception ex)
        {
            _nextFirestoreRetryRealtime = Time.unscaledTime + FirestoreRetryCooldownSeconds;
            Debug.LogWarning($"[PlayerSaveManager] Firestore unavailable (Local JSON active, auto-retry in {FirestoreRetryCooldownSeconds:0}s): {ex.Message}");
            return null;
        }
    }

    private async Task ReconcileWithFirestoreAsync(string firebaseUid, PlayerSaveData localData, PlayerCombat combat, InventoryManager inv)
    {
        if (_cloudSyncInFlight || string.IsNullOrEmpty(firebaseUid)) return;
        var db = TryGetFirestoreDb();
        if (db == null)
        {
            // ห้ามตั้ง _hasCompletedInitialCloudReconcile = true เมื่อ Firestore ยังไม่พร้อม!
            // คงสถานะรอ Reconcile ใหม่ใน 30 วิ เพื่อป้องกันเครื่องใหม่เซฟ Lv.1 ทับ Cloud Save!
            _needsInitialCloudReconcileRetry = true;
            _nextFirestoreRetryRealtime = Time.unscaledTime + FirestoreRetryCooldownSeconds;
            NotifySaveState(CloudSaveState.LocalBackupOnly, "Local Backup (Cloud Retry 30s)");
            return;
        }

        _cloudSyncInFlight = true;
        try
        {
            string docName = CharacterProfileManager.ResolveFirestoreDocNameForActiveSlot();
            DocumentReference doc = db.Collection("players").Document(firebaseUid)
                .Collection("profile").Document(docName);
            DocumentSnapshot snap = await doc.GetSnapshotAsync();

            if (this == null || combat == null || inv == null || !combat.IsSpawned)
                return;

            // ไม่ใช้ serverUpdatedAt เก่าจากการเซฟครั้งก่อนมาตั้ง CloudServerUtcOffsetSeconds / CloudServerUtcDate
            // เพราะเวลาเก่าอาจช้ากว่าเวลาจริงหลายนาทีหรือหลายวัน (จะซิงก์จาก FieldValue.ServerTimestamp สดหลังอัปโหลดเท่านั้น)

            bool cloudExistsWithData = false;
            if (snap != null && snap.Exists && snap.TryGetValue("payloadJson", out string cloudJson) && !string.IsNullOrWhiteSpace(cloudJson))
            {
                PlayerSaveData cloudData = JsonUtility.FromJson<PlayerSaveData>(cloudJson);
                cloudExistsWithData = cloudData != null && cloudData.hasInitializedOnce;
                bool localIsFreshStarter = localData == null || !localData.hasInitializedOnce ||
                                           (localData.level <= 1 && localData.saveRevision <= 1);
                if (cloudExistsWithData && IsSaveCompatibleWithActiveProfile(cloudData, allowAdoptFreshSlot: localIsFreshStarter))
                {
                    bool cloudValid = VerifyIntegrity(cloudData, out bool cloudLegacyUnsigned);
                    // Cloud payload ต้องมี SHA-256 ถูกต้องเสมอ (ยกเลิก v1 unsigned บน Cloud)
                    bool cloudTampered = !cloudValid || cloudLegacyUnsigned;

                    int localRev = (localData != null && localData.hasInitializedOnce) ? localData.saveRevision : -1;
                    int localLvl = (localData != null && localData.hasInitializedOnce) ? localData.level : 0;
                    long localTicks = (localData != null && localData.hasInitializedOnce) ? localData.lastSavedUtcTicks : 0L;
                    // Monotonic saveRevision takes precedence over client clock so Windows clock tampering cannot overwrite a higher-revision Cloud save.
                    bool cloudIsNewer;
                    if (localIsFreshStarter && (cloudData.level > 1 || cloudData.saveRevision > 1 || cloudData.gold > 0))
                    {
                        cloudIsNewer = true;
                    }
                    else if (cloudData.saveRevision > localRev)
                    {
                        cloudIsNewer = true;
                    }
                    else if (localRev > cloudData.saveRevision)
                    {
                        cloudIsNewer = cloudData.level > localLvl && localLvl <= 1;
                    }
                    else
                    {
                        bool hasBothTimestamps = localTicks > 0L && cloudData.lastSavedUtcTicks > 0L;
                        cloudIsNewer = hasBothTimestamps && cloudData.lastSavedUtcTicks > localTicks + TimeSpan.TicksPerSecond * 2;
                    }

                    if (cloudIsNewer)
                    {
                        if (cloudTampered)
                        {
                            Debug.LogWarning("[PlayerSaveManager] Cloud save integrity hash mismatch — applying strict stat/gear sanitization.");
                            LastLoadWasTampered = true;
                        }
                        if (CharacterProfileManager.HasSelectedProfileForSession && CharacterProfileManager.ActiveProfileSlot >= 0)
                            CharacterProfileManager.AdoptRecoveredSaveMetadata(CharacterProfileManager.ActiveProfileSlot, cloudData);

                        ClearPendingCloudUpload();
                        LastSyncUsedFirestore = true;
                        _hasCompletedInitialCloudReconcile = true;
                        ApplyLoadedDataToPlayer(cloudData, combat, inv, sourceLabel: $"Firestore (players/{firebaseUid}/profile/{docName})");
                        // แคชสำเนา Cloud ล่าสุดลง Local Disk ด้วยเพื่อความเร็วและความปลอดภัย
                        WriteFileAtomic(GetSavePath(ResolveActivePlayerKey()), JsonUtility.ToJson(cloudData, prettyPrint: true));
                        return;
                    }
                    else if (localData != null && localData.hasInitializedOnce)
                    {
                        // หาก Local Disk ใหม่กว่า (เช่น ออกจากห้องก่อน Cloud Upload รอบก่อนเสร็จ) ให้ยกระดับ Revision เพื่ออัปโหลด Local ขึ้น Cloud แทนโดยไม่ทับของใหม่ทิ้ง!
                        _currentSaveRevision = Mathf.Max(_currentSaveRevision, Mathf.Max(localRev, cloudData.saveRevision));
                    }
                }
                else if (cloudExistsWithData && localIsFreshStarter &&
                         CharacterProfileManager.ActiveProfileDeletedUtcTicks == 0L &&
                         (cloudData.level > 1 || cloudData.saveRevision > 2))
                {
                    // Guard สูงสุด: ห้ามเขียนเซฟ Lv.1 ทับข้อมูลที่ฟาร์มไว้แล้วบน Firestore เด็ดขาด!
                    Debug.LogWarning($"[PlayerSaveManager] Protected progressed Cloud save (Lv.{cloudData.level}, Rev.{cloudData.saveRevision}) from being overwritten by fresh starter.");
                    _hasCompletedInitialCloudReconcile = true;
                    return;
                }
            }

            // กรณีบน Cloud ยังไม่มีข้อมูล หรือเครื่องนี้มีเวอร์ชันเซฟใหม่กว่า ให้ปลดล็อกและซิงก์ขึ้น Firestore ทันที (Auto-Migrate)
            _hasCompletedInitialCloudReconcile = true;
            LastSyncUsedFirestore = true;
            SaveNow("FirestoreInitialSync");
        }
        catch (Exception ex)
        {
            // หากโหลด Cloud รอบแรกไม่สำเร็จ ห้ามปลดล็อกให้ตัว Lv.1 เขียนทับ Cloud! ให้ตั้งเวลาลอง Reconcile ใหม่ใน 30 วิ
            _needsInitialCloudReconcileRetry = true;
            _nextFirestoreRetryRealtime = Time.unscaledTime + FirestoreRetryCooldownSeconds;
            NotifySaveState(CloudSaveState.LocalBackupOnly, "Local Backup (Cloud Retry 30s)");
            Debug.LogWarning($"[PlayerSaveManager] Firestore sync skipped (using Local JSON fallback, retry in {FirestoreRetryCooldownSeconds:0}s): {ex.Message}");
        }
        finally
        {
            _cloudSyncInFlight = false;
        }
    }

    public async Task FlushPendingCloudSaveAsync(int timeoutMs = 1200)
    {
        float deadline = Time.realtimeSinceStartup + (timeoutMs / 1000f);
        while (_cloudSyncInFlight && Time.realtimeSinceStartup < deadline)
            await Task.Yield();

        if (_hasPendingCloudUpload && _hasCompletedInitialCloudReconcile && !_cloudSyncInFlight && !string.IsNullOrEmpty(_pendingCloudUid) && _pendingCloudData != null && !string.IsNullOrEmpty(_pendingCloudJson))
        {
            _hasPendingCloudUpload = false;
            await PushSaveToFirestoreAsync(_pendingCloudUid, _pendingCloudData, _pendingCloudJson);
        }
    }

    private void ClearPendingCloudUpload()
    {
        _hasPendingCloudUpload = false;
        _pendingCloudUid = null;
        _pendingCloudData = null;
        _pendingCloudJson = null;
    }

    private async Task PushSaveToFirestoreAsync(string firebaseUid, PlayerSaveData data, string json)
    {
        if (string.IsNullOrEmpty(firebaseUid) || data == null || string.IsNullOrEmpty(json)) return;
        if (data.saveRevision < _currentSaveRevision) return;
        // รอให้การอ่าน/เทียบเวอร์ชันจาก Cloud ครั้งแรกเสร็จก่อน และเก็บคิวรออัปโหลดไว้แทนการทิ้ง!
        if (!_hasCompletedInitialCloudReconcile)
        {
            _hasPendingCloudUpload = true;
            _pendingCloudUid = firebaseUid;
            _pendingCloudData = data;
            _pendingCloudJson = json;
            return;
        }
        if (_sessionSupersededByAnotherClient)
        {
            NotifySaveState(CloudSaveState.LocalBackupOnly, "Session Superseded (Read-Only)");
            return;
        }
        // ป้องกันการยิง PushSaveToFirestoreAsync ซ้อนกันหลาย Task จนเวอร์ชันเก่าทับเวอร์ชันใหม่
        if (_cloudSyncInFlight)
        {
            if (_pendingCloudData == null || data.saveRevision >= _pendingCloudData.saveRevision)
            {
                _hasPendingCloudUpload = true;
                _pendingCloudUid = firebaseUid;
                _pendingCloudData = data;
                _pendingCloudJson = json;
            }
            return;
        }

        var db = TryGetFirestoreDb();
        if (db == null)
        {
            _nextFirestoreRetryRealtime = Time.unscaledTime + FirestoreRetryCooldownSeconds;
            if (_pendingCloudData == null || data.saveRevision >= _pendingCloudData.saveRevision)
            {
                _hasPendingCloudUpload = true;
                _pendingCloudUid = firebaseUid;
                _pendingCloudData = data;
                _pendingCloudJson = json;
            }
            NotifySaveState(CloudSaveState.LocalBackupOnly, "Local Backup (Retry 30s)");
            return;
        }

        _cloudSyncInFlight = true;
        string currentUid = firebaseUid;
        PlayerSaveData currentData = data;
        string currentJson = json;
        try
        {
            while (this != null && !_sessionSupersededByAnotherClient &&
                   !string.IsNullOrEmpty(currentUid) && currentData != null && !string.IsNullOrEmpty(currentJson))
            {
                NotifySaveState(CloudSaveState.Saving, "Saving Cloud...");
                try
                {
                    string docName = CharacterProfileManager.ResolveFirestoreDocNameForActiveSlot();
                    DocumentReference doc = db.Collection("players").Document(currentUid)
                        .Collection("profile").Document(docName);

                    // ตรวจสอบ Session Lock ก่อนเขียนทับ: ถ้ามีเครื่องอื่น/หน้าต่างอื่นล็อกอินบัญชีเดียวกันและเซฟ Revision สูงกว่าแล้ว ให้หยุดเขียนทับ!
                    DocumentSnapshot existing = await doc.GetSnapshotAsync();
                    if (this == null) return;
                    if (existing != null && existing.Exists)
                    {
                        DateTime remoteSrvUtc = DateTime.MinValue;
                        if (existing.TryGetValue("serverUpdatedAt", out Timestamp srvTs))
                        {
                            remoteSrvUtc = srvTs.ToDateTime().ToUniversalTime();
                            CloudServerUtcDate = remoteSrvUtc.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
                        }

                        // หากช่องนี้เพิ่งถูกลบและสร้างใหม่ (ActiveProfileDeletedUtcTicks > 0) และเอกสารบน Cloud เก่ากว่าเวลาที่ลบ ให้เขียนทับได้โดยไม่ติด Multi-Login!
                        long explicitDeletedAt = CharacterProfileManager.ActiveProfileDeletedUtcTicks;
                        bool remoteIsStaleDeletedDoc = explicitDeletedAt > 0L &&
                                                       remoteSrvUtc != DateTime.MinValue &&
                                                       remoteSrvUtc.Ticks < explicitDeletedAt;

                        if (!remoteIsStaleDeletedDoc
                            && existing.TryGetValue("sessionId", out string remoteSid)
                            && !string.IsNullOrEmpty(remoteSid)
                            && remoteSid != SessionInstanceId
                            && existing.TryGetValue("saveRevision", out long remoteRev)
                            && remoteRev >= currentData.saveRevision)
                        {
                            _sessionSupersededByAnotherClient = true;
                            _hasPendingCloudUpload = false;
                            NotifySaveState(CloudSaveState.LocalBackupOnly, "Multi-Login Detected!");
                            PlayerStatusHud.Instance?.ShowToast(
                                GameLocalization.T("Account active on another device — Cloud Save paused to prevent overwrite.", "ตรวจพบการล็อกอินซ้อนบนเครื่องอื่น — หยุดซิงก์ Cloud ชั่วคราวเพื่อป้องกันเซฟทับกัน"),
                                new Color(1f, 0.45f, 0.25f), 4.5f);
                            return;
                        }
                    }

                    var payload = new Dictionary<string, object>
                    {
                        { "schemaVersion", currentData.schemaVersion },
                        { "saveRevision", currentData.saveRevision },
                        { "level", currentData.level },
                        { "gold", currentData.gold },
                        { "playerName", currentData.playerName ?? "Player" },
                        { "sessionId", SessionInstanceId },
                        { "serverUpdatedAt", FieldValue.ServerTimestamp },
                        { "updatedAtUnix", DateTimeOffset.UtcNow.ToUnixTimeSeconds() },
                        { "payloadJson", currentJson }
                    };
                    await doc.SetAsync(payload, SetOptions.MergeAll);
                    if (this == null) return;

                    // อ่าน Server Timestamp สดกลับมาหลัง SetAsync เพื่อซิงก์วันที่และเวลาเซิร์ฟจริง (ใช้ร่วมกันทั้ง Daily Bounties และวงอีเวนต์ตกปลาลุงไค!)
                    if (string.IsNullOrEmpty(CloudServerUtcDate) || Math.Abs(CloudServerUtcOffsetSeconds) < 0.001d)
                    {
                        DocumentSnapshot afterSnap = await doc.GetSnapshotAsync();
                        if (afterSnap != null && afterSnap.Exists && afterSnap.TryGetValue("serverUpdatedAt", out Timestamp postTs))
                        {
                            DateTime postUtc = postTs.ToDateTime().ToUniversalTime();
                            CloudServerUtcDate = postUtc.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
                            double freshDelta = (postUtc - DateTime.UtcNow).TotalSeconds;
                            if (Math.Abs(freshDelta) <= 86400d)
                                CloudServerUtcOffsetSeconds = freshDelta;
                        }
                    }

                    LastSyncUsedFirestore = true;
                    // ล้างคิวเฉพาะเมื่อเซฟในคิวเก่ากว่าหรือเท่ากับรอบที่เพิ่งอัปโหลดสำเร็จ (กัน Rev เก่าย้อนกลับมาทับ Rev ใหม่!)
                    if (_pendingCloudData == null || _pendingCloudData.saveRevision <= currentData.saveRevision)
                    {
                        _hasPendingCloudUpload = false;
                        _pendingCloudData = null;
                        _pendingCloudJson = null;
                    }
                    NotifySaveState(CloudSaveState.CloudSaved, $"Cloud Saved (Rev.{currentData.saveRevision})");
                    NotifyCloudRecoveredIfNeeded();
                }
                catch (Exception ex)
                {
                    _nextFirestoreRetryRealtime = Time.unscaledTime + FirestoreRetryCooldownSeconds;
                    // ใน catch อย่าเขียนทับเซฟใหม่กว่าที่อาจต่อคิวเข้ามาแล้วระหว่างรอ!
                    if (_pendingCloudData == null || currentData.saveRevision >= _pendingCloudData.saveRevision)
                    {
                        _hasPendingCloudUpload = true;
                        _pendingCloudUid = currentUid;
                        _pendingCloudData = currentData;
                        _pendingCloudJson = currentJson;
                    }
                    NotifySaveState(CloudSaveState.LocalBackupOnly, "Local Backup (Retry 30s)");
                    NotifyCloudFallbackToastIfDue();
                    Debug.LogWarning($"[PlayerSaveManager] Firestore cloud save deferred (Local JSON saved safely, retry in {FirestoreRetryCooldownSeconds:0}s): {ex.Message}");
                    break;
                }

                // วนส่งคิวเซฟใหม่กว่าต่อทันทีแบบ Iterative (ไม่ซ้อน Recursion และไม่หลุด _cloudSyncInFlight)
                if (_hasPendingCloudUpload && !_sessionSupersededByAnotherClient &&
                    !string.IsNullOrEmpty(_pendingCloudUid) && _pendingCloudData != null && !string.IsNullOrEmpty(_pendingCloudJson) &&
                    _pendingCloudData.saveRevision > currentData.saveRevision)
                {
                    currentUid = _pendingCloudUid;
                    currentData = _pendingCloudData;
                    currentJson = _pendingCloudJson;
                    _hasPendingCloudUpload = false;
                }
                else
                {
                    break;
                }
            }
        }
        finally
        {
            _cloudSyncInFlight = false;
        }
    }

    /// <summary>
    /// แจกอุปกรณ์และยาเริ่มต้นสำหรับผู้เล่นที่เข้าเกมครั้งแรก (เมื่อกระเป๋ายังว่างเปล่า):
    ///   - สวมใส่ Iron GreatSword (iron_sword) ลงช่อง [WEAPON] ทันที (+5 ATK รวมเป็น 19 ATK ที่ Lv.1)
    ///   - เพิ่ม Healing Potion (health_potion) x3 และผูกเข้าช่อง Hotbar index 0 (ปุ่มเลข [2])
    /// </summary>
    private void GrantFirstTimeStarterKit(InventoryManager inv)
    {
        if (inv == null) return;

        for (int i = 0; i < inv.Slots.Count; i++)
        {
            if (!inv.Slots[i].IsEmpty) return;
        }

        _restoringNow = true;
        try
        {
            string starterWeaponId = CharacterProfileManager.ActiveCharacterId == CharacterIdentityId.Elara
                ? "apprentice_arcane_staff"
                : "iron_sword";
            ItemData starterWeapon = ItemRegistry.Get(starterWeaponId) ?? ItemRegistry.Get("iron_sword");
            if (starterWeapon != null && inv.AddItemAtSlot(0, starterWeapon, 1, 0))
            {
                inv.EquipItem(0);
            }

            ItemData starterPotion = ItemRegistry.Get("health_potion");
            if (starterPotion != null && inv.AddItemAtSlot(1, starterPotion, 3, 0))
            {
                inv.AssignHotbarSlot(0, 1);
            }
        }
        finally
        {
            _restoringNow = false;
        }
    }

    // ------------------------------------------------------------------ การบันทึกไฟล์แบบ Atomic Write

    public static void RequestAutoSave(string reason)
    {
        if (Instance == null || !Instance.HasLoadedOrInitialized || Instance._restoringNow) return;
        Instance._dirty = true;
        Instance.SaveNow(reason);
    }

    public bool SaveNow(string reason = "Manual")
    {
        if (!HasLoadedOrInitialized || _restoringNow) return false;

        var combat = PlayerCombat.Local;
        var inv = InventoryManager.Local;
        if (combat == null || !combat.IsSpawned || inv == null || !inv.IsActivated)
            return false;

        // หากกำลังรอโหลดเซฟจาก Cloud รอบแรกสำหรับตัวที่ยังไม่มีเซฟในเครื่อง ห้ามเขียน Lv.1 ลงดิสก์ทับของจริง!
        if (!_hasCompletedInitialCloudReconcile && !LastLoadWasReturningPlayer)
            return false;

        var capsule = combat.GetComponent<PlayerCapsule>();
        bool capsuleNetValid = capsule != null && capsule.Object != null && capsule.Object.IsValid;
        int currentAvatar = GoogleAPI.instance != null
            ? GoogleAPI.instance.avatarId
            : (capsuleNetValid ? capsule.AvatarIndex : 0);

        int currentCharacterId = CharacterProfileManager.HasSelectedProfileForSession
            ? (int)CharacterProfileManager.ActiveCharacterId
            : (combat.GetComponent<PlayerSkillController>() != null ? (int)combat.GetComponent<PlayerSkillController>().CharacterIdentity : 0);

        string key = ResolveActivePlayerKey();
        _currentSaveRevision++;
        var data = new PlayerSaveData
        {
            schemaVersion = CurrentSchemaVersion,
            saveRevision = _currentSaveRevision,
            playerKey = key,
            playerName = GoogleAPI.instance != null && !string.IsNullOrEmpty(GoogleAPI.instance.username)
                ? GoogleAPI.instance.username
                : (capsuleNetValid && !string.IsNullOrEmpty(capsule.Nick.Value) ? capsule.Nick.Value : CharacterRosterCatalog.Get((CharacterIdentityId)currentCharacterId).DisplayName),
            avatarId = Mathf.Clamp(currentAvatar, 0, LobbyNetwork.AvatarCount - 1),
            characterIdentityId = currentCharacterId,
            profileCreatedUtcTicks = CharacterProfileManager.HasSelectedProfileForSession ? CharacterProfileManager.ActiveProfileCreatedUtcTicks : 0L,
            lastSavedUtcTicks = DateTime.UtcNow.Ticks,
            hasInitializedOnce = true
        };

        combat.ExportSaveData(data);
        inv.ExportSaveData(data);
        TeleportWaystone.ExportSaveData(data);
        BossBestiaryTracker.ExportSaveData(data);
        FishingInventoryState.ExportSaveData(data);
        DailyCheckInManager.ExportSaveData(data);

        // คำนวณลายเซ็น SHA-256 เพื่อตรวจสอบความถูกต้องของข้อมูลเซฟในครั้งถัดไป
        data.integrityHash = ComputeIntegrityHash(data);

        string json = JsonUtility.ToJson(data, prettyPrint: true);
        string path = GetSavePath(key);

        if (WriteFileAtomic(path, json))
        {
            _dirty = false;
            LastSaveReason = reason;
            _nextPeriodicSaveTime = Time.unscaledTime + PeriodicAutoSaveSeconds;
            Debug.Log($"[PlayerSaveManager] Saved ({reason}, Rev.{data.saveRevision}) -> {path} [Lv.{data.level}, Gold={data.gold}, Avatar={data.avatarId}, Items={data.inventorySlots.Count}]");

            // หากล็อกอินผ่าน Google/Firebase ให้ซิงก์ขึ้น Firestore แบบไม่บล็อกเฟรมเกม (และ Auto-Retry ใน 30 วิหากเน็ตกระตุก)
            string firebaseUid = ResolveLoggedInFirebaseUid();
            if (!string.IsNullOrEmpty(firebaseUid))
            {
                _ = PushSaveToFirestoreAsync(firebaseUid, data, json);
            }
            else
            {
                NotifySaveState(CloudSaveState.LocalBackupOnly, $"Saved Locally (Rev.{data.saveRevision})");
            }
            return true;
        }
        return false;
    }

    public PlayerSaveData LoadFromDisk(string playerKey = null)
    {
        LastLoadWasTampered = false;
        LastLoadRecoveredFromBackup = false;
        string key = string.IsNullOrEmpty(playerKey) ? ResolveActivePlayerKey() : playerKey;
        string path = GetSavePath(key);
        string bakPath = path + ".bak";

        if (TryReadJson(path, out PlayerSaveData primary))
        {
            if (VerifyIntegrity(primary, out bool isLegacy))
            {
                if (isLegacy)
                    Debug.Log($"[PlayerSaveManager] Loaded legacy unsigned save '{path}' (will be sealed with SHA-256 on next save).");
                return primary;
            }

            Debug.LogWarning($"[PlayerSaveManager] Integrity hash mismatch detected in '{path}'! Attempting recovery from clean backup...");
            if (TryReadJson(bakPath, out PlayerSaveData cleanBackup) && VerifyIntegrity(cleanBackup, out _))
            {
                LastLoadRecoveredFromBackup = true;
                Debug.LogWarning($"[PlayerSaveManager] Recovered verified clean save from backup '{bakPath}'.");
                return cleanBackup;
            }

            LastLoadWasTampered = true;
            Debug.LogWarning($"[PlayerSaveManager] No clean backup available for '{path}'; proceeding with strict stat/gear sanitization.");
            return primary;
        }

        if (TryReadJson(bakPath, out PlayerSaveData backup))
        {
            if (!VerifyIntegrity(backup, out _))
            {
                LastLoadWasTampered = true;
                Debug.LogWarning($"[PlayerSaveManager] Backup save '{bakPath}' failed integrity check; proceeding with strict sanitization.");
            }
            else
            {
                LastLoadRecoveredFromBackup = true;
                Debug.LogWarning($"[PlayerSaveManager] Primary save corrupt/missing; recovered from backup '{bakPath}'.");
            }
            return backup;
        }

        return null;
    }

    /// <summary>สร้างลายเซ็น SHA-256 จากข้อมูลสำคัญในไฟล์เซฟ (เลเวล, สเตตัส, เงิน, ช่องกระเป๋า, อุปกรณ์สวมใส่)</summary>
    /// <summary>
    /// ตรวจว่าไฟล์เซฟตรงกับตัวละครและช่อง Profile ปัจจุบันหรือไม่:
    /// - ปฏิเสธตามเวลาเฉพาะกรณีที่ผู้เล่น "กดลบ Profile ช่องนั้นจริง" (ActiveProfileDeletedUtcTicks > 0) เท่านั้น!
    /// - ห้ามปฏิเสธเซฟเก่าเพียงเพราะ _profiles.json เพิ่งถูกสร้างใหม่ (แก้บัคตัวละครโดนรีเซ็ตเมื่ออัปเดตเกม/ย้ายเครื่อง/เปลี่ยนชื่อโฟลเดอร์!)
    /// </summary>
    private static bool IsSaveCompatibleWithActiveProfile(PlayerSaveData data, bool allowAdoptFreshSlot = false)
    {
        if (data == null) return false;
        if (!CharacterProfileManager.HasSelectedProfileForSession) return true;

        long explicitDeletedAt = CharacterProfileManager.ActiveProfileDeletedUtcTicks;
        if (explicitDeletedAt > 0L)
        {
            if (data.profileCreatedUtcTicks > 0L && data.profileCreatedUtcTicks < explicitDeletedAt - TimeSpan.TicksPerSecond * 2)
                return false;
            if (data.lastSavedUtcTicks > 0L && data.lastSavedUtcTicks < explicitDeletedAt - TimeSpan.TicksPerSecond * 2)
                return false;
        }

        if (data.schemaVersion >= 3 && data.characterIdentityId != (int)CharacterProfileManager.ActiveCharacterId)
        {
            // หากช่องนี้ไม่ได้ถูกกดลบและเซฟที่พบมีเลเวล/ความคืบหน้าจริง ให้รับช่วงและซิงก์รหัสตัวละครแทนการรีเซ็ตเป็น Lv.1!
            if (allowAdoptFreshSlot && explicitDeletedAt == 0L &&
                (data.level > 1 || data.saveRevision > 1 || data.gold > 0))
            {
                return true;
            }
            return false;
        }

        return true;
    }

    /// <summary>ลบเอกสารเซฟบน Firestore ของช่อง Profile ที่ถูกลบ (หากล็อกอิน Google/Firebase อยู่)</summary>
    public static void RequestDeleteCloudSlot(int slotIndex)
    {
        string uid = ResolveLoggedInFirebaseUid();
        if (string.IsNullOrEmpty(uid)) return;
        _ = DeleteCloudSlotAsync(uid, slotIndex);
    }

    private static async Task DeleteCloudSlotAsync(string firebaseUid, int slotIndex)
    {
        try
        {
            var db = FirebaseFirestore.DefaultInstance;
            if (db == null) return;
            try { db.Settings.PersistenceEnabled = false; } catch (InvalidOperationException) { }
            string docName = CharacterProfileManager.ResolveFirestoreDocNameForSlot(slotIndex);
            await db.Collection("players").Document(firebaseUid).Collection("profile").Document(docName).DeleteAsync();
            Debug.Log($"[PlayerSaveManager] Deleted cloud save doc 'players/{firebaseUid}/profile/{docName}' for deleted profile slot {slotIndex + 1}.");
        }
        catch (Exception ex)
        {
            Debug.LogWarning($"[PlayerSaveManager] Cloud delete skipped for slot {slotIndex + 1}: {ex.Message}");
        }
    }

    public static string ComputeIntegrityHash(PlayerSaveData data)
    {
        if (data == null) return string.Empty;

        var sb = new StringBuilder(512);
        sb.Append(SaveIntegritySalt).Append('|')
          .Append(data.schemaVersion).Append('|');
        if (data.schemaVersion >= 2)
            sb.Append(data.saveRevision).Append('|');
        if (data.schemaVersion >= 3)
            sb.Append(data.characterIdentityId).Append('|');
        sb.Append(data.playerKey ?? string.Empty).Append('|')
          .Append(data.hasInitializedOnce ? '1' : '0').Append('|')
          .Append(data.level).Append('|')
          .Append(data.experience).Append('|')
          .Append(data.unspentStatPoints).Append('|')
          .Append(data.statSTR).Append('|')
          .Append(data.statVIT).Append('|')
          .Append(data.statEND).Append('|')
          .Append(data.statAGI).Append('|')
          .Append(data.gold).Append('|')
          .Append(data.currentHealth).Append('|')
          .Append(Mathf.RoundToInt(data.currentStamina * 10f).ToString(CultureInfo.InvariantCulture));

        sb.Append("#INV:");
        if (data.inventorySlots != null)
        {
            for (int i = 0; i < data.inventorySlots.Count; i++)
            {
                var s = data.inventorySlots[i];
                if (s == null) continue;
                sb.Append(s.slotIndex).Append(':')
                  .Append(s.itemId ?? string.Empty).Append(':')
                  .Append(s.quantity).Append(':')
                  .Append(s.enhancementLevel);
                if (data.schemaVersion >= 2)
                    sb.Append(':').Append(s.enhanceFailStacks);
                sb.Append(';');
            }
        }

        sb.Append("#EQ:");
        if (data.equippedSlots != null)
        {
            for (int i = 0; i < data.equippedSlots.Count; i++)
            {
                var eq = data.equippedSlots[i];
                if (eq == null) continue;
                sb.Append(eq.slotType).Append(':')
                  .Append(eq.itemId ?? string.Empty).Append(':')
                  .Append(eq.enhancementLevel).Append(';');
            }
        }

        if (data.schemaVersion >= 4)
        {
            sb.Append("#WS:");
            if (data.unlockedWaystones != null)
            {
                for (int i = 0; i < data.unlockedWaystones.Count; i++)
                    sb.Append(data.unlockedWaystones[i] ?? string.Empty).Append(';');
            }
            sb.Append("#BST:");
            if (data.bestiaryEntries != null)
            {
                for (int i = 0; i < data.bestiaryEntries.Count; i++)
                {
                    var be = data.bestiaryEntries[i];
                    if (be == null) continue;
                    sb.Append(be.speciesId ?? string.Empty).Append(':').Append(be.killCount).Append(';');
                }
            }
        }
        if (data.schemaVersion >= 5)
        {
            sb.Append("#FISH:").Append(data.fishingRodTier).Append(':').Append(data.fishingReelTier).Append(';');
            if (data.fishingBag != null)
            {
                for (int i = 0; i < data.fishingBag.Count; i++)
                {
                    var fb = data.fishingBag[i];
                    if (fb == null) continue;
                    sb.Append(fb.fishId ?? string.Empty).Append(':').Append(fb.sellGold);
                    if (fb.isFavorite) sb.Append(":F");
                    sb.Append(';');
                }
            }
            if (data.fishingPedia != null)
            {
                for (int i = 0; i < data.fishingPedia.Count; i++)
                {
                    var fp = data.fishingPedia[i];
                    if (fp == null) continue;
                    sb.Append(fp.fishId ?? string.Empty).Append(':').Append(fp.caughtCount).Append(';');
                }
            }
            if (data.fishingMilestonesMask != 0 || data.fishingBountiesCompleted != 0)
                sb.Append("#FM:").Append(data.fishingMilestonesMask).Append(':').Append(data.fishingBountiesCompleted).Append(';');
        }
        if (data.schemaVersion >= 6)
        {
            sb.Append("#FB6:").Append(data.fishingEquippedBaitId ?? string.Empty).Append(';');
            if (data.fishingBaits != null)
            {
                for (int i = 0; i < data.fishingBaits.Count; i++)
                {
                    var b = data.fishingBaits[i];
                    if (b == null) continue;
                    sb.Append(b.baitId ?? string.Empty).Append(':').Append(b.count).Append(';');
                }
            }
            if (data.fishingBag != null)
            {
                for (int i = 0; i < data.fishingBag.Count; i++)
                {
                    var fb = data.fishingBag[i];
                    if (fb == null) continue;
                    sb.Append(Mathf.RoundToInt(fb.weightKg * 100f)).Append(';');
                }
            }
            if (data.fishingPedia != null)
            {
                for (int i = 0; i < data.fishingPedia.Count; i++)
                {
                    var fp = data.fishingPedia[i];
                    if (fp == null) continue;
                    sb.Append(Mathf.RoundToInt(fp.bestWeightKg * 100f)).Append(';');
                }
            }
        }
        if (data.schemaVersion >= 7)
        {
            sb.Append("#FG7:")
              .Append(data.fishingEquippedRodVfxId ?? string.Empty).Append(':')
              .Append(data.fishingGachaTickets).Append(':')
              .Append(data.fishingGachaPullCount).Append(':')
              .Append(data.fishingGachaEpicPity).Append(':')
              .Append(data.fishingGachaLegendPity).Append(';');
            if (data.fishingOwnedRodVfxIds != null)
            {
                for (int i = 0; i < data.fishingOwnedRodVfxIds.Count; i++)
                    sb.Append(data.fishingOwnedRodVfxIds[i] ?? string.Empty).Append(';');
            }
        }
        if (data.schemaVersion >= 8)
        {
            sb.Append("#FG8:").Append(data.fishingVfxMilestonesMask).Append(';');
        }

        using (var sha = SHA256.Create())
        {
            byte[] bytes = Encoding.UTF8.GetBytes(sb.ToString());
            byte[] hash = sha.ComputeHash(bytes);
            var hex = new StringBuilder(hash.Length * 2);
            for (int i = 0; i < hash.Length; i++)
                hex.Append(hash[i].ToString("x2"));
            return hex.ToString();
        }
    }

    /// <summary>ตรวจสอบความถูกต้องของลายเซ็น SHA-256 (รองรับไฟล์เซฟเวอร์ชันเก่า schemaVersion &lt; 2 แบบ Backwards-Compatible; v2+ ต้องมีลายเซ็นถูกต้องเสมอ)</summary>
    public static bool VerifyIntegrity(PlayerSaveData data, out bool isLegacyUnsigned)
    {
        isLegacyUnsigned = false;
        if (data == null) return false;
        if (string.IsNullOrEmpty(data.integrityHash))
        {
            if (data.schemaVersion < 2)
            {
                bool hasPostV1Fields =
                    data.saveRevision > 0 ||
                    data.characterIdentityId != 0 ||
                    data.profileCreatedUtcTicks > 0L ||
                    data.fishingGachaPullCount > 0 ||
                    data.fishingGachaTickets > 0 ||
                    (data.fishingOwnedRodVfxIds != null && data.fishingOwnedRodVfxIds.Count > 0);
                if (hasPostV1Fields) return false;
                isLegacyUnsigned = true;
                return true;
            }
            return false;
        }

        string expected = ComputeIntegrityHash(data);
        return FixedTimeEqualsIgnoreCase(data.integrityHash, expected);
    }

    private static bool FixedTimeEqualsIgnoreCase(string a, string b)
    {
        if (a == null || b == null || a.Length != b.Length) return false;
        int diff = 0;
        for (int i = 0; i < a.Length; i++)
            diff |= char.ToLowerInvariant(a[i]) ^ char.ToLowerInvariant(b[i]);
        return diff == 0;
    }

    public static bool DeleteSaveForTesting(string playerKey = null)
    {
        string key = string.IsNullOrEmpty(playerKey) ? ResolveActivePlayerKey() : playerKey;
        string path = GetSavePath(key);
        string bak = path + ".bak";
        string tmp = path + ".tmp";
        bool deleted = false;
        if (File.Exists(path)) { File.Delete(path); deleted = true; }
        if (File.Exists(bak)) File.Delete(bak);
        if (File.Exists(tmp)) File.Delete(tmp);
        return deleted;
    }

    private static bool TryReadJson(string path, out PlayerSaveData data)
    {
        data = null;
        if (!File.Exists(path)) return false;
        try
        {
            string raw = File.ReadAllText(path, Encoding.UTF8);
            if (string.IsNullOrWhiteSpace(raw)) return false;
            data = JsonUtility.FromJson<PlayerSaveData>(raw);
            // JsonUtility keeps C# initializer (schemaVersion = 4) when old pre-v2 JSON omits "schemaVersion"
            if (data != null && raw.IndexOf("\"schemaVersion\"", StringComparison.Ordinal) < 0)
                data.schemaVersion = 1;
            return data != null;
        }
        catch (Exception e)
        {
            Debug.LogWarning($"[PlayerSaveManager] Failed reading save file '{path}': {e.Message}");
            return false;
        }
    }

    private static bool WriteFileAtomic(string targetPath, string content)
    {
        try
        {
            string dir = Path.GetDirectoryName(targetPath);
            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                Directory.CreateDirectory(dir);

            string tempPath = targetPath + ".tmp";
            string bakPath = targetPath + ".bak";

            using (var fs = new FileStream(tempPath, FileMode.Create, FileAccess.Write, FileShare.None))
            using (var sw = new StreamWriter(fs, new UTF8Encoding(false)))
            {
                sw.Write(content);
                sw.Flush();
                fs.Flush(true);
            }

            if (File.Exists(targetPath))
            {
                File.Copy(targetPath, bakPath, overwrite: true);
                File.Delete(targetPath);
            }

            File.Move(tempPath, targetPath);
            return true;
        }
        catch (Exception e)
        {
            Debug.LogError($"[PlayerSaveManager] Atomic save failed for '{targetPath}': {e.Message}");
            return false;
        }
    }
}
