using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Fusion;
using UnityEngine;

public enum MonsterZoneRespawnMode
{
    /// <summary>MMO standard for open-world mobs: each monster slot tracks its own randomized respawn timer.</summary>
    IndividualStaggered = 0,
    /// <summary>Wave / Camp style: respawns the entire cluster together once all monsters in the zone are dead.</summary>
    CampClearWave = 1
}

/// <summary>
/// Production-hardened Plug-and-Play MMO Monster Spawn Zone (100% self-contained in Assets/MonsterSystem).
/// Drop <c>Zone_Orc.prefab</c> (or any custom monster zone) into ANY scene without modifying
/// the scene's existing spawner or scripts!
///
/// Production Safeguards:
///   - Diegetic / Invisible in Game View (zero floor discs or floating signs; clean Gizmos in Scene View only).
///   - Terrain & Slope Conforming: raycasts every spawn slot onto the real ground surface (works on hills/valleys).
///   - Shared Mode Host-Migration Safe: adopts existing live monsters matching ZoneSignature before spawning
///     so changing Master Client NEVER double-spawns monsters!
///   - Staggered Individual Respawn (default 35-50s per slot) + Anti-Pop-In player proximity check.
///   - Wide default spacing so solo players can pull 1 monster at a time cleanly.
/// </summary>
public class MonsterSpawnZone : MonoBehaviour
{
    /// <summary>All active MonsterSpawnZones currently loaded in the scene (read by MapManager & MinimapUI).</summary>
    public static readonly List<MonsterSpawnZone> All = new List<MonsterSpawnZone>();

    /// <summary>Authoritative per-zone damage ledgers keyed by ZoneSignature (for participation-locked LootChest &amp; zero-freeloading Gold).</summary>
    private static readonly Dictionary<int, Dictionary<PlayerRef, float>> s_zoneDamageLedgers =
        new Dictionary<int, Dictionary<PlayerRef, float>>();

    private class SpawnSlotState
    {
        public int SlotIndex;
        public Vector3 AnchorPosition;
        public EnemyNPC ActiveInstance;
        public bool WaitingRespawn;
        public float RespawnAt;
    }

    [Header("1. มอนสเตอร์และจำนวนที่เกิดในโซนนี้")]
    [Tooltip("Prefab มอนสเตอร์ของโซนนี้ (เช่น Enemy_Orc.prefab)")]
    [SerializeField] private EnemyNPC monsterPrefab = null;
    [Tooltip("ไม่บังคับ: รายชื่อ Prefab แยกตามแต่ละสล็อต (เช่น บอส The Unknown 3 ขนาด เล็ก/กลาง/ใหญ่ ให้เกิดรวมกันในแคมป์เดียว!)")]
    [SerializeField] private EnemyNPC[] slotVariantPrefabs = null;
    [Tooltip("จำนวนมอนสเตอร์สูงสุดในโซนนี้")]
    [Min(1)] [SerializeField] private int spawnCount = 5;
    [Tooltip("จุดเกิดแบบกำหนดเอง (ถ้าเว้นว่าง ระบบจะกระจายจุดเกิดรอบโซนตามระยะห่างให้อัตโนมัติ)")]
    [SerializeField] private Transform[] customSpawnPoints = null;
    [Tooltip("ระยะห่างระหว่างแต่ละตัว (เมตร) — ค่ากว้างจะช่วยให้ลากตีทีละตัวได้ง่าย")]
    [Min(4f)] [SerializeField] private float slotSpacing = 11.5f;
    [Tooltip("รัศมีเขตโซนที่แสดงเป็นวงสีเขียวใน Scene View และวงเขตบน World Map (เมตร)")]
    [Min(4f)] [SerializeField] private float territoryRadius = 18f;

    [Header("2. กติกาการเกิดใหม่ & เลเวลประจำโซน (MMO Respawn)")]
    [Tooltip("เปิดใช้เลเวลคงที่ประจำโซนแบบ MMORPG (เหมือนระบบโซนของเพื่อนบน TMRKKxOG) — ถ้าติ๊กออกจะสเกลตามผู้เล่นเลเวลสูงสุด")]
    [SerializeField] private bool useFixedZoneLevel = true;
    [Min(1)] [SerializeField] private int zoneMinLevel = 1;
    [Min(1)] [SerializeField] private int zoneMaxLevel = 2;
    [Tooltip("CampClearWave = ตายยกแคมป์ -> ดรอปกล่องสมบัติ -> เกิดใหม่พร้อมกันทั้งแคมป์ (แนะนำ) | IndividualStaggered = ตายตัวไหนเกิดตัวนั้น")]
    [SerializeField] private MonsterZoneRespawnMode respawnMode = MonsterZoneRespawnMode.CampClearWave;
    [Tooltip("เวลาเกิดใหม่ต่ำสุด (วินาที)")]
    [Min(5f)] [SerializeField] private float respawnMinSeconds = 35f;
    [Tooltip("เวลาเกิดใหม่สูงสุด (วินาที)")]
    [Min(5f)] [SerializeField] private float respawnMaxSeconds = 50f;
    [Tooltip("กันเกิดทับหัวผู้เล่น: ถ้าผู้เล่นยืนใกล้จุดเกิดกว่านี้จะรอจนผู้เล่นเดินออกห่างก่อน")]
    [Min(1f)] [SerializeField] private float antiPopInPlayerRadius = 6.0f;
    [Min(0.5f)] [SerializeField] private float antiPopInRetryDelay = 2.0f;

    [Header("2.5 แผนที่ (World Map) & กล่องสมบัติเมื่อเคลียร์แคมป์")]
    [Tooltip("หมายเลขแคมป์ที่จะโชว์บนแผนที่ (0 = รันเลขต่อจากแคมป์ที่มีให้อัตโนมัติ เช่น Camp 5, Camp 6, Camp 7...)")]
    [Min(0)] [SerializeField] private int campNumber = 0;
    [Tooltip("ชื่อแคมป์ที่โชว์บนแผนที่ (ถ้าเว้นว่างจะใช้ชื่อมอนสเตอร์อัตโนมัติ เช่น Slime, TurtleShell)")]
    [SerializeField] private string campDisplayName = "";
    [Tooltip("แสดงหมุด Camp + วงกลมขอบเขต + เวลานับถอยหลังเกิดใหม่บนหน้าต่าง World Map (M)")]
    [SerializeField] private bool showOnWorldMap = true;
    [Tooltip("เสกกล่องสมบัติ (LootChest) ตรงกลางโซนทันทีเมื่อเคลียร์มอนครบทุกตัวในโซนนี้ (พร้อมขึ้นไอคอนหีบบนแผนที่)")]
    [SerializeField] private bool spawnRewardChestOnZoneClear = true;
    [Tooltip("แจกโบนัส Gold เมื่อเคลียร์โซนนี้ครบทุกตัว (สเกลตามเลเวลของโซน)")]
    [SerializeField] private bool awardClearGold = true;

    [Header("3. สีเส้นเขตใน Scene View & Log")]
    [SerializeField] private Color gizmoTerritoryColor = new Color(0.35f, 0.85f, 0.35f, 0.75f);
    [SerializeField] private Color gizmoAnchorColor = new Color(1.0f, 0.55f, 0.15f, 0.85f);
    [Tooltip("ปิดไว้ (แนะนำสำหรับ Multiplayer): ให้เฉพาะ MasterClient เสกมอน เพื่อกันไม่ให้เพื่อนที่เข้าห้องตอนแคมป์เพิ่งถูกเคลียร์เสกมอนเบิ้ลซ้อนกัน")]
    [SerializeField] private bool allowNonMasterFallbackSpawn = false;
    [Tooltip("ติ๊กเมื่ออยากดูข้อความแจ้งเตือน Spawn/Respawn ใน Console")]
    [SerializeField] private bool verboseLogs = false;

    private readonly List<SpawnSlotState> _slots = new List<SpawnSlotState>();

    private int _zoneSignature;
    private bool _initialized;
    private bool _initialSpawnDone;
    private bool _wasMasterLastFrame;
    private bool _seenNonMasterFrame;
    private float _masterTakeoverReadyAt = -1f;
    private float _nextInitialSpawnRetryAt = -1f;
    private bool _campWaveWaiting;
    private float _campWaveRespawnAt;
    private float _nonMasterWaitStart = -1f;
    private bool _actingAsFallbackSpawner;
    private bool _everSawLivingMonster;
    private bool _zoneClearRewarded;
    private float _authoritativeClearAt = -10f;
    private float _zeroLivingDetectedAt = -1f;
    private float _clientEstimatedRespawnAt = -1f;
    private LootChest _activeRewardChest;
    private MonsterSystemManager _parentManager;
    private int _difficultyTier; // 0 = Normal, 1 = Heroic (x1.55 HP), 2 = Mythic+ Endgame Lv.65-80 (x2.45 HP, +120% Gold)
    public const float PartialClearResetSeconds = 180f;

    private float _firstMasterSeenAt = -1f;
    private float _nextDuplicateAuditAt = -1f;
    private float _partialClearIdleSeconds;
    private float _nextZoneUpdateAt;
    private static readonly Dictionary<int, float> s_zoneLastDamageAt = new Dictionary<int, float>();

    public static bool ShouldResetPartiallyClearedCamp(int livingCount, int targetCount, bool anyEngaged, float idleSeconds, float thresholdSeconds = PartialClearResetSeconds)
    {
        if (targetCount <= 1 || livingCount <= 0 || livingCount >= targetCount) return false;
        if (anyEngaged) return false;
        return idleSeconds >= thresholdSeconds;
    }

    public int ZoneSignature => _zoneSignature;

    public int DifficultyTier
    {
        get
        {
            if (_zoneSignature != 0)
            {
                for (int i = 0; i < EnemyNPC.All.Count; i++)
                {
                    if (EnemyNPC.All[i] is MonsterEnemyNPC m && m.IsSpawned && m.IsAlive && m.IsBoss && m.ZoneSignature == _zoneSignature)
                    {
                        _difficultyTier = Mathf.Clamp(m.BossDifficultyTierNet, 0, 2);
                        break;
                    }
                }
            }
            return _difficultyTier;
        }
    }

    public bool HeroicModeEnabled => DifficultyTier >= 1;
    public bool MythicModeEnabled => DifficultyTier >= 2;

    public void SetHeroicMode(bool enabled) => SetDifficultyTier(enabled ? 1 : 0);

    public void SetDifficultyTier(int tier)
    {
        _difficultyTier = Mathf.Clamp(tier, 0, 2);
        for (int i = 0; i < _slots.Count; i++)
        {
            if (_slots[i].ActiveInstance is MonsterEnemyNPC m && m.IsSpawned && m.IsAlive && m.IsBoss &&
                m.Object != null && m.Object.HasStateAuthority &&
                m.State != NpcState.Chasing && m.State != NpcState.Attacking &&
                m.State != NpcState.Staggered && m.State != NpcState.Returning)
            {
                m.BossDifficultyTierNet = (byte)_difficultyTier;
                m.IsHeroicNet = _difficultyTier >= 1;
                MonsterEnemyNPC.GetBossDifficultyMultipliers(_difficultyTier, out float hpMult, out float dmgMult, out _);
                m.SetBossDifficultyMultipliers(hpMult, dmgMult);
                int targetLv = _difficultyTier >= 2 ? Mathf.Clamp(Mathf.Max(75, zoneMaxLevel + 55), 75, PlayerCombat.MaxLevel) : ResolveSpawnLevel();
                m.ApplyZoneLevel(targetLv, preserveCurrentHealth: false, forceReapply: true);
                m.ReapplyDifficultyAndSpeciesStats();
            }
        }
    }

    /// <summary>ซิงก์สถานะโหมด Heroic จากหัวห้อง (Host RPC) มายังทุกเครื่องในห้อง Co-op</summary>
    public static void ApplyNetworkedHeroicState(int zoneSignature, bool enabled)
        => ApplyNetworkedDifficultyTier(zoneSignature, enabled ? 1 : 0);

    /// <summary>ซิงก์ระดับความยากบอส 3 ขั้น (Normal/Heroic/Mythic+) จากหัวห้องไปยังทุกเครื่องในห้อง Co-op</summary>
    public static void ApplyNetworkedDifficultyTier(int zoneSignature, int tier)
    {
        if (zoneSignature == 0) return;
        int clamped = Mathf.Clamp(tier, 0, 2);
        for (int i = 0; i < All.Count; i++)
        {
            MonsterSpawnZone z = All[i];
            if (z != null && z._zoneSignature == zoneSignature)
            {
                z._difficultyTier = clamped;
                BossSummonPedestal.NotifyActiveModalRefreshIfMatches(zoneSignature);
            }
        }
    }

    /// <summary>ซิงก์คำสั่งอัญเชิญบอสด่วน (150G) จากหัวห้อง เพื่อรีเซ็ตตัวนับถอยหลังฝั่ง Client ทุกเครื่องทันที</summary>
    public static void ApplyNetworkedInstantSummon(int zoneSignature)
    {
        if (zoneSignature == 0) return;
        for (int i = 0; i < All.Count; i++)
        {
            MonsterSpawnZone z = All[i];
            if (z != null && z._zoneSignature == zoneSignature)
            {
                z._clientEstimatedRespawnAt = Time.time;
                BossSummonPedestal.NotifyActiveModalRefreshIfMatches(zoneSignature);
            }
        }
    }

    /// <summary>คืนเวลาคูลดาวน์เกิดใหม่ของบอสที่เหลืออยู่ (วินาที) เพื่อซิงก์จากหัวห้องไปยังเครื่อง Client ทั้งหมด</summary>
    public float GetRespawnRemainingSeconds() => Mathf.Max(0f, NextRespawnRemainingSeconds);

    /// <summary>รับ Snapshot คูลดาวน์บอสและระดับความยากจากหัวห้อง (รองรับ Late-Join และ Co-op Sync)</summary>
    public static void ApplyNetworkedRespawnState(int zoneSignature, int difficultyTier, float respawnRemainingSeconds)
    {
        if (zoneSignature == 0) return;
        int clamped = Mathf.Clamp(difficultyTier, 0, 2);
        for (int i = 0; i < All.Count; i++)
        {
            MonsterSpawnZone z = All[i];
            if (z != null && z._zoneSignature == zoneSignature)
            {
                z._difficultyTier = clamped;
                if (respawnRemainingSeconds > 0.5f)
                {
                    z._everSawLivingMonster = true;
                    z._zoneClearRewarded = true;
                    z._clientEstimatedRespawnAt = Time.time + respawnRemainingSeconds;
                }
                else
                {
                    z._clientEstimatedRespawnAt = -1f;
                }
                BossSummonPedestal.NotifyActiveModalRefreshIfMatches(zoneSignature);
            }
        }
    }

    public const float MinRemainingSecondsForInstantSummon = 1.5f;

    public static bool CanTriggerInstantBossRespawn(int livingCount, float remainingRespawnSeconds)
    {
        return livingCount <= 0 && remainingRespawnSeconds > MinRemainingSecondsForInstantSummon;
    }

    public bool TryForceInstantRespawn()
    {
        if (!CanTriggerInstantBossRespawn(GetNetworkLivingCount(), GetRespawnRemainingSeconds()))
            return false;

        _campWaveRespawnAt = Time.time;
        _clientEstimatedRespawnAt = Time.time;
        for (int i = 0; i < _slots.Count; i++)
            _slots[i].RespawnAt = Time.time;
        return true;
    }

    public EnemyNPC MonsterPrefab => monsterPrefab;
    public int EffectiveSpawnCount => IsBossZone
        ? Mathf.Max(1, spawnCount)
        : Mathf.Clamp(Mathf.Max(spawnCount, 5), 5, 6);
    public int SpawnCount => EffectiveSpawnCount;
    public int TotalSlotCount => _slots.Count > 0 ? _slots.Count : EffectiveSpawnCount;
    public float TerritoryRadius => territoryRadius;
    public int ZoneMinLevel => Mathf.Max(1, Mathf.Min(zoneMinLevel, zoneMaxLevel));
    public int ZoneMaxLevel => Mathf.Max(ZoneMinLevel, Mathf.Max(zoneMinLevel, zoneMaxLevel));
    public bool ShowOnWorldMap => showOnWorldMap;
    public bool IsBossZone
    {
        get
        {
            if (monsterPrefab is MonsterEnemyNPC mNpc && mNpc.IsConfiguredAsBoss)
                return true;
            if (slotVariantPrefabs != null)
            {
                for (int i = 0; i < slotVariantPrefabs.Length; i++)
                {
                    if (slotVariantPrefabs[i] is MonsterEnemyNPC vNpc && vNpc.IsConfiguredAsBoss)
                        return true;
                }
            }
            return false;
        }
    }

    private EnemyNPC ResolvePrefabForSlot(int slotIndex)
    {
        if (slotVariantPrefabs != null && slotVariantPrefabs.Length > 0)
        {
            int idx = Mathf.Abs(slotIndex) % slotVariantPrefabs.Length;
            if (slotVariantPrefabs[idx] != null)
                return slotVariantPrefabs[idx];
        }
        return monsterPrefab;
    }
    public bool IsZoneCleared => (_everSawLivingMonster || _campWaveWaiting || _zoneClearRewarded) && GetNetworkLivingCount() == 0;

    /// <summary>
    /// Deterministic Camp number resolution: uses explicit <see cref="campNumber"/> if > 0;
    /// otherwise sorts all auto-numbered zones deterministically by (X, Z, Name) so Host &amp; Clients always match 100%,
    /// starting right after <see cref="SandboxWorldSpawner"/>'s camps (or from Camp 1 if SandboxWorldSpawner is removed!).
    /// </summary>
    public int ResolvedCampNumber
    {
        get
        {
            if (campNumber > 0) return campNumber;
            int baseCount = (SandboxWorldSpawner.Instance != null && SandboxWorldSpawner.Instance.Camps != null)
                ? SandboxWorldSpawner.Instance.Camps.Count
                : 0;

            int rankBeforeMe = 0;
            for (int i = 0; i < All.Count; i++)
            {
                MonsterSpawnZone other = All[i];
                if (other == null || other == this || other.campNumber != 0) continue;
                if (CompareZoneOrder(other, this) < 0)
                    rankBeforeMe++;
            }

            int candidate = baseCount + 1 + rankBeforeMe;
            bool collision = true;
            while (collision)
            {
                collision = false;
                for (int i = 0; i < All.Count; i++)
                {
                    if (All[i] != null && All[i] != this && All[i].campNumber == candidate)
                    {
                        candidate++;
                        collision = true;
                        break;
                    }
                }
            }
            return candidate;
        }
    }

    private static int CompareZoneOrder(MonsterSpawnZone a, MonsterSpawnZone b)
    {
        int cmpX = Mathf.RoundToInt(a.transform.position.x * 10f).CompareTo(Mathf.RoundToInt(b.transform.position.x * 10f));
        if (cmpX != 0) return cmpX;
        int cmpZ = Mathf.RoundToInt(a.transform.position.z * 10f).CompareTo(Mathf.RoundToInt(b.transform.position.z * 10f));
        if (cmpZ != 0) return cmpZ;
        return string.CompareOrdinal(a.gameObject.name, b.gameObject.name);
    }

    public string ResolvedDisplayName
    {
        get
        {
            if (!string.IsNullOrWhiteSpace(campDisplayName))
                return campDisplayName.Trim();
            if (monsterPrefab != null)
            {
                string n = monsterPrefab.name;
                if (n.StartsWith("Enemy_")) n = n.Substring(6);
                return n;
            }
            string zn = gameObject.name;
            if (zn.StartsWith("Zone_")) zn = zn.Substring(5);
            return zn;
        }
    }

    public float NextRespawnRemainingSeconds
    {
        get
        {
            float now = Time.time;
            if (respawnMode == MonsterZoneRespawnMode.CampClearWave && _campWaveWaiting)
                return Mathf.Max(0f, _campWaveRespawnAt - now);

            float shortest = float.MaxValue;
            for (int i = 0; i < _slots.Count; i++)
            {
                if (_slots[i].WaitingRespawn)
                {
                    float rem = Mathf.Max(0f, _slots[i].RespawnAt - now);
                    if (rem < shortest) shortest = rem;
                }
            }
            if (shortest < float.MaxValue) return shortest;

            // Non-Master client live countdown estimate when the zone is cleared!
            if (IsZoneCleared && _clientEstimatedRespawnAt > now)
                return Mathf.Max(0f, _clientEstimatedRespawnAt - now);

            return 0f;
        }
    }

    public string GetFormattedRespawnTime()
    {
        int totalSec = Mathf.CeilToInt(Mathf.Max(0f, NextRespawnRemainingSeconds));
        int mins = totalSec / 60;
        int secs = totalSec % 60;
        return $"{mins:00}:{secs:00}";
    }

    /// <summary>
    /// Returns the world position for the World Map / Minimap marker.
    /// For Boss zones with a living boss, tracks the boss's real live position (matching SandboxWorldSpawner);
    /// otherwise returns the zone center.
    /// </summary>
    public Vector3 GetMapMarkerPosition()
    {
        if (IsBossZone && _zoneSignature != 0)
        {
            for (int i = 0; i < EnemyNPC.All.Count; i++)
            {
                MonsterEnemyNPC m = EnemyNPC.All[i] as MonsterEnemyNPC;
                if (m != null && m.IsSpawned && m.IsAlive && m.ZoneSignature == _zoneSignature)
                    return m.transform.position;
            }
        }
        return transform.position;
    }

    public string GetMapMarkerLabel()
    {
        int num = ResolvedCampNumber;
        string custom = !string.IsNullOrWhiteSpace(campDisplayName) ? campDisplayName.Trim() : string.Empty;
        string mob = ResolvedDisplayName;
        bool customHasPrefix = !string.IsNullOrEmpty(custom) &&
                               (custom.StartsWith("Camp", System.StringComparison.OrdinalIgnoreCase) ||
                                custom.StartsWith("Boss", System.StringComparison.OrdinalIgnoreCase) ||
                                custom.StartsWith("แคมป์") ||
                                custom.StartsWith("บอส"));

        string bossTitle = mob.StartsWith("Boss", System.StringComparison.OrdinalIgnoreCase)
            ? mob
            : $"Boss {mob}";

        string title = customHasPrefix
            ? custom
            : (IsBossZone ? bossTitle : $"Camp {num} {mob}");

        if (IsZoneCleared && NextRespawnRemainingSeconds > 0.5f)
            return customHasPrefix
                ? $"{custom} ({GetFormattedRespawnTime()})"
                : (IsBossZone ? $"{bossTitle} ({GetFormattedRespawnTime()})" : $"Camp {num} ({GetFormattedRespawnTime()})");

        string lvlTag = ZoneMinLevel == ZoneMaxLevel ? $"Lv.{ZoneMinLevel}" : $"Lv.{ZoneMinLevel}-{ZoneMaxLevel}";
        return $"{title} ({lvlTag})";
    }

    /// <summary>
    /// Allows <see cref="PlayerStatusHud"/> to display the Boss Respawn Countdown Banner even when
    /// <see cref="SandboxWorldSpawner"/> is deleted from the scene and Bosses are spawned via <c>Zone_Boss*</c>!
    /// </summary>
    public static bool TryGetNearbyRespawningBossBanner(Vector3 playerPos, out string bannerText)
    {
        for (int i = 0; i < All.Count; i++)
        {
            MonsterSpawnZone z = All[i];
            if (z == null || !z.isActiveAndEnabled || !z.IsBossZone) continue;
            if (z.GetNetworkLivingCount() > 0 || z.NextRespawnRemainingSeconds <= 0.5f) continue;

            float dist = Vector2.Distance(
                new Vector2(playerPos.x, playerPos.z),
                new Vector2(z.transform.position.x, z.transform.position.z));
            // ขยายระยะตรวจจับแบนเนอร์นับถอยหลังบอสให้ครอบคลุมลานบอสขนาดใหญ่บนแผนที่ FinalTestv1
            if (dist <= Mathf.Max(60f, z.TerritoryRadius + 10f))
            {
                string displayName = z.ResolvedDisplayName;
                string title = displayName.StartsWith("Boss", System.StringComparison.OrdinalIgnoreCase)
                    ? displayName
                    : $"Boss {displayName}";
                bannerText = $"{title} respawns in {z.GetFormattedRespawnTime()}";
                return true;
            }
        }
        bannerText = string.Empty;
        return false;
    }

    public int AliveCount
    {
        get
        {
            int count = 0;
            for (int i = 0; i < _slots.Count; i++)
            {
                var inst = _slots[i].ActiveInstance;
                if (inst != null && inst.IsSpawned && inst.IsAlive) count++;
            }
            return count;
        }
    }

    public int RespawningCount
    {
        get
        {
            int count = 0;
            for (int i = 0; i < _slots.Count; i++)
                if (_slots[i].WaitingRespawn) count++;
            return count;
        }
    }

    private void OnEnable()
    {
        if (!All.Contains(this)) All.Add(this);
    }

    private void OnDisable()
    {
        All.Remove(this);
        RemoveZoneStaticTracking(_zoneSignature);
    }

    private void OnDestroy()
    {
        All.Remove(this);
        RemoveZoneStaticTracking(_zoneSignature);
    }

    private static void RemoveZoneStaticTracking(int zoneSignature)
    {
        if (zoneSignature == 0) return;
        s_zoneDamageLedgers.Remove(zoneSignature);
        s_zoneLastDamageAt.Remove(zoneSignature);
    }

    public static bool TryGetZoneLastDamageTime(int zoneSignature, out float timestamp)
    {
        return s_zoneLastDamageAt.TryGetValue(zoneSignature, out timestamp);
    }

    public static void HandleAuthoritativeZoneReset(int resetZoneSignature)
    {
        if (resetZoneSignature == 0) return;
        ClearZoneDamageLedger(resetZoneSignature);
        for (int i = 0; i < All.Count; i++)
        {
            var z = All[i];
            if (z != null && z._zoneSignature == resetZoneSignature)
            {
                z._partialClearIdleSeconds = 0f;
                break;
            }
        }
    }

    private void Awake()
    {
        // Standalone drop-in guarantee: ensure PlayerSaveManager exists even if SandboxWorldSpawner is removed!
        PlayerSaveManager.EnsureExists();
        _parentManager = GetComponentInParent<MonsterSystemManager>();
        _zoneSignature = ComputeZoneSignature();
        BuildSlots();
        if (IsBossZone && GetComponent<BossArenaBarrier>() == null)
            gameObject.AddComponent<BossArenaBarrier>();
    }

    private void Start()
    {
        // Standalone drop-in guarantee: if user deleted SandboxWorldSpawner from Dev_Kulpat (or a custom map) and no SafeZone exists,
        // automatically create the Comfort Safe Zone at (0, 0, -60) so player respawn/safe haven/map work 100% identically!
        if (SandboxWorldSpawner.Instance == null && SafeZone.Instance == null)
        {
            MonsterSystemManager mgr = _parentManager != null ? _parentManager : MonsterSystemManager.Active;
            Vector3 center = mgr != null ? mgr.fallbackSafeZoneCenter : new Vector3(0f, 0f, -60f);
            float radius = mgr != null ? mgr.fallbackSafeZoneRadius : 12f;
            Vector3? reconnectOffset = mgr != null ? mgr.fallbackSafeZoneReconnectOffset : (Vector3?)null;
            bool showVisuals = mgr != null && mgr.showProceduralSafeZoneVisuals;
            SafeZone.EnsureAt(center, radius, reconnectOffset, showVisuals);
        }
    }

    private int ComputeZoneSignature()
    {
        unchecked
        {
            int hash = (int)2166136261;
            string key = $"{gameObject.scene.name}|{gameObject.name}|{Mathf.RoundToInt(transform.position.x * 2f)}|{Mathf.RoundToInt(transform.position.z * 2f)}";
            for (int i = 0; i < key.Length; i++)
            {
                hash ^= key[i];
                hash *= 16777619;
            }
            return hash == 0 ? 1 : hash;
        }
    }

    private void BuildSlots()
    {
        if (_initialized) return;
        _initialized = true;
        _slots.Clear();

        int desiredCount = EffectiveSpawnCount;
        float minDist = Mathf.Max(9.5f, slotSpacing * 0.85f);
        var anchors = new List<Vector3>(desiredCount);

        if (customSpawnPoints != null && customSpawnPoints.Length > 0)
        {
            for (int i = 0; i < customSpawnPoints.Length && anchors.Count < desiredCount; i++)
            {
                if (customSpawnPoints[i] == null) continue;
                Vector3 candidate = customSpawnPoints[i].position;
                bool tooClose = false;
                for (int j = 0; j < anchors.Count; j++)
                {
                    Vector2 d = new Vector2(candidate.x - anchors[j].x, candidate.z - anchors[j].z);
                    if (d.sqrMagnitude < minDist * minDist)
                    {
                        tooClose = true;
                        break;
                    }
                }
                if (!tooClose) anchors.Add(candidate);
            }
        }

        if (anchors.Count < desiredCount)
        {
            Vector3[] ring = GenerateSpacedPositions(transform.position, desiredCount, Mathf.Max(10.5f, slotSpacing));
            for (int i = 0; i < ring.Length && anchors.Count < desiredCount; i++)
            {
                Vector3 candidate = ring[i];
                bool tooClose = false;
                for (int j = 0; j < anchors.Count; j++)
                {
                    Vector2 d = new Vector2(candidate.x - anchors[j].x, candidate.z - anchors[j].z);
                    if (d.sqrMagnitude < minDist * minDist)
                    {
                        tooClose = true;
                        break;
                    }
                }
                if (!tooClose) anchors.Add(candidate);
            }

            // Fallback: เพิ่มรัศมีวงกว้างขึ้นถ้าจุดในฉากบังมุมเดิมอยู่
            if (anchors.Count < desiredCount)
            {
                Vector3[] wideRing = GenerateSpacedPositions(transform.position, desiredCount * 2, Mathf.Max(13f, slotSpacing + 3f));
                for (int i = 0; i < wideRing.Length && anchors.Count < desiredCount; i++)
                    anchors.Add(wideRing[i]);
            }
        }

        var accepted = new List<Vector3>(anchors.Count);
        for (int i = 0; i < anchors.Count; i++)
        {
            Vector3 candidate = anchors[i];
            if (!IsBossZone && !IsDryNonBossPoint(candidate))
                candidate = FindNearbyDryNonBossPoint(transform.position, candidate, Mathf.Max(16f, territoryRadius), accepted, minDist * 0.72f);

            accepted.Add(candidate);
            float slotPivotH = ComputePrefabGroundPivotHeight(ResolvePrefabForSlot(i));
            Vector3 grounded = ProjectPointOntoGround(candidate, IsBossZone, slotPivotH);
            _slots.Add(new SpawnSlotState { SlotIndex = i, AnchorPosition = grounded });
        }
    }

    private static readonly RaycastHit[] s_waterCheckHits = new RaycastHit[16];
    private static bool s_cachedWaterPlaneChecked;
    private static float s_cachedWaterPlaneY = -0.25f;

    /// <summary>วัดความสูงผิวน้ำจริงจาก Renderer ของ Water_Unified_Plane (แม่นกว่า Convex MeshCollider ที่โป่งขึ้นเหนือพื้นบก!)</summary>
    private static float GetWorldWaterPlaneY()
    {
        if (s_cachedWaterPlaneChecked) return s_cachedWaterPlaneY;
        s_cachedWaterPlaneChecked = true;
        GameObject waterGo = GameObject.Find("Water_Unified_Plane");
        if (waterGo != null)
        {
            Renderer r = waterGo.GetComponent<Renderer>();
            if (r != null)
            {
                s_cachedWaterPlaneY = r.bounds.max.y;
                return s_cachedWaterPlaneY;
            }
        }
        return s_cachedWaterPlaneY;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetWaterPlaneCache()
    {
        s_cachedWaterPlaneChecked = false;
        s_cachedWaterPlaneY = -0.25f;
    }

    /// <summary>ตรวจว่าพิกัด XZ จมน้ำจริงหรือไม่ (เทียบกับความสูงผิวน้ำจริงของ Water_Unified_Plane ไม่ให้ Convex Trigger หลอกบนพื้นบก!)</summary>
    public static bool IsPointInWater(Vector3 worldXZ)
    {
        float groundY = SandboxWorldSpawner.SampleGroundY(worldXZ, worldXZ.y);
        float waterY = GetWorldWaterPlaneY();
        if (groundY <= waterY + 0.05f)
            return true;

        float originY = Mathf.Max(groundY + 40f, 180f);
        int count = Physics.RaycastNonAlloc(new Vector3(worldXZ.x, originY, worldXZ.z), Vector3.down, s_waterCheckHits, originY + 180f, ~0, QueryTriggerInteraction.Collide);
        for (int i = 0; i < count; i++)
        {
            Collider col = s_waterCheckHits[i].collider;
            if (col == null) continue;
            bool isWater = col.gameObject.layer == 4 || col.name.IndexOf("Water", System.StringComparison.OrdinalIgnoreCase) >= 0;
            if (!isWater) continue;
            // ข้าม Convex MeshCollider ขนาดใหญ่ที่หุ้มข้ามภูเขา (เช็กผ่าน GetWorldWaterPlaneY ด้านบนแล้ว)
            if (col is MeshCollider mc && mc.convex) continue;
            if (s_waterCheckHits[i].point.y >= groundY + 0.05f)
                return true;
        }
        return false;
    }

    private bool IsDryNonBossPoint(Vector3 point)
    {
        if (SafeZone.IsPointInAnySafeZone(point, 2.0f)) return false;
        if (IsPointInWater(point)) return false;

        for (int i = 0; i < All.Count; i++)
        {
            MonsterSpawnZone other = All[i];
            if (other == null || other == this || !other.IsBossZone) continue;
            float excl = Mathf.Max(48f, other.TerritoryRadius + 24f);
            Vector2 d = new Vector2(point.x - other.transform.position.x, point.z - other.transform.position.z);
            if (d.sqrMagnitude < excl * excl)
                return false;
        }
        return true;
    }

    private static bool IsFarEnoughFromAccepted(Vector3 point, List<Vector3> accepted, float minSpacing)
    {
        if (accepted == null || accepted.Count == 0 || minSpacing <= 0.1f) return true;
        float minSq = minSpacing * minSpacing;
        for (int i = 0; i < accepted.Count; i++)
        {
            float dx = point.x - accepted[i].x;
            float dz = point.z - accepted[i].z;
            if (dx * dx + dz * dz < minSq) return false;
        }
        return true;
    }

    private Vector3 FindNearbyDryNonBossPoint(Vector3 zoneCenter, Vector3 preferred, float maxRadius, List<Vector3> accepted, float minSpacing)
    {
        // ลองดึงเข้าหาศูนย์กลางทีละขั้นโดยยังคงระยะห่างจากสล็อตอื่น ไม่ให้มอนไปซ้อนทับกันตรงกลาง!
        for (float t = 0.8f; t >= 0.25f; t -= 0.15f)
        {
            Vector3 lerped = Vector3.Lerp(zoneCenter, preferred, t);
            if (IsDryNonBossPoint(lerped) && IsFarEnoughFromAccepted(lerped, accepted, minSpacing))
                return lerped;
        }

        float[] radii = { Mathf.Max(6f, minSpacing), Mathf.Max(10f, maxRadius * 0.65f), Mathf.Max(14f, maxRadius * 0.9f) };
        for (int r = 0; r < radii.Length; r++)
        {
            for (int a = 0; a < 12; a++)
            {
                float ang = (a / 12f) * Mathf.PI * 2f;
                Vector3 probe = new Vector3(zoneCenter.x + Mathf.Cos(ang) * radii[r], zoneCenter.y, zoneCenter.z + Mathf.Sin(ang) * radii[r]);
                if (IsDryNonBossPoint(probe) && IsFarEnoughFromAccepted(probe, accepted, minSpacing))
                    return probe;
            }
        }
        // หากจำเป็นจริงๆ ยังคงตำแหน่งกระจายรอบ preferred (ไม่ยุบทุกตัวไปรวมกันที่จุดเดียว!)
        return preferred;
    }

    private static readonly RaycastHit[] s_groundSampleHits = new RaycastHit[24];

    /// <summary>
    /// คำนวณพิกัดแกน Y ที่ถูกต้องของ Root มอนสเตอร์/บอสเมื่อยืนบนพื้น floorY ตามสเกลจริงของ CapsuleCollider
    /// </summary>
    public static float ComputeGroundedSpawnY(float floorY, float capsuleHeight, float capsuleCenterY, float lossyScaleY)
    {
        float pivotH = Mathf.Max(0.2f, (capsuleHeight * 0.5f - capsuleCenterY) * Mathf.Abs(lossyScaleY));
        return floorY + pivotH;
    }

    private static float ComputePrefabGroundPivotHeight(EnemyNPC prefab)
    {
        if (prefab == null) return 1.2f;
        CapsuleCollider cap = prefab.GetComponent<CapsuleCollider>();
        if (cap != null)
            return Mathf.Max(0.2f, (cap.height * 0.5f - cap.center.y) * Mathf.Abs(prefab.transform.localScale.y));
        return Mathf.Max(0.2f, 1.0f * Mathf.Abs(prefab.transform.localScale.y));
    }

    private static float SampleWalkableFloorY(Vector3 rawPos, bool preferHighestDeck)
    {
        if (preferHighestDeck)
        {
            Vector3 origin = new Vector3(rawPos.x, rawPos.y + 8.0f, rawPos.z);
            int count = Physics.RaycastNonAlloc(origin, Vector3.down, s_groundSampleHits, 24.0f, ~0, QueryTriggerInteraction.Ignore);
            bool foundDeck = false;
            float highestDeckY = float.MinValue;
            for (int i = 0; i < count; i++)
            {
                RaycastHit h = s_groundSampleHits[i];
                if (h.collider == null || h.normal.y < 0.45f) continue;
                if (h.collider.gameObject.layer == 4) continue;
                if (h.collider.attachedRigidbody != null) continue;
                if (h.collider.GetComponentInParent<EnemyNPC>() != null) continue;
                if (h.collider.GetComponentInParent<PlayerCombat>() != null) continue;
                string colName = h.collider.name;
                if (colName.IndexOf("Water", System.StringComparison.OrdinalIgnoreCase) >= 0) continue;
                if (colName.IndexOf("NoCol", System.StringComparison.OrdinalIgnoreCase) >= 0) continue;

                float y = h.point.y;
                if (y >= rawPos.y - 4.0f && y <= rawPos.y + 6.0f && (!foundDeck || y > highestDeckY))
                {
                    highestDeckY = y;
                    foundDeck = true;
                }
            }
            if (foundDeck) return highestDeckY;
        }
        return SandboxWorldSpawner.SampleGroundY(rawPos, rawPos.y);
    }

    /// <summary>
    /// แนบจุดเกิดของมอนสเตอร์/บอสเข้ากับระดับพื้นผิวจริงพร้อมบวกความสูง Pivot ตามสเกล CapsuleCollider จริง
    /// (สำหรับโซนบอสจะเลือกพื้นลานยกสูงด้านบนสุด เพื่อไม่ให้บอสเกิดใต้แผ่นลานประลองจนจมดิน)
    /// </summary>
    private static Vector3 ProjectPointOntoGround(Vector3 rawPos, bool preferHighestDeck = false, float pivotHeight = 1.2f)
    {
        float groundY = SampleWalkableFloorY(rawPos, preferHighestDeck);
        return new Vector3(rawPos.x, groundY + Mathf.Max(0.2f, pivotHeight), rawPos.z);
    }

    private static Vector3[] GenerateSpacedPositions(Vector3 center, int count, float spacing)
    {
        var pts = new Vector3[Mathf.Max(1, count)];
        if (count == 1)
        {
            pts[0] = new Vector3(center.x, center.y + 1.2f, center.z);
            return pts;
        }

        float half = spacing * 0.5f;
        if (count == 4)
        {
            pts[0] = new Vector3(center.x - half, center.y + 1.2f, center.z + half);
            pts[1] = new Vector3(center.x + half, center.y + 1.2f, center.z + half);
            pts[2] = new Vector3(center.x - half, center.y + 1.2f, center.z - half);
            pts[3] = new Vector3(center.x + half, center.y + 1.2f, center.z - half);
            return pts;
        }

        // General polygon ring ensuring consecutive points are at least ~spacing apart
        float radius = Mathf.Max(half, spacing / (2f * Mathf.Sin(Mathf.PI / count)));
        for (int i = 0; i < count; i++)
        {
            float ang = (i / (float)count) * Mathf.PI * 2f + 0.35f;
            pts[i] = new Vector3(center.x + Mathf.Cos(ang) * radius, center.y + 1.2f, center.z + Mathf.Sin(ang) * radius);
        }
        return pts;
    }

    private void Update()
    {
        if (monsterPrefab == null) return;

        // Throttle per-zone maintenance & EnemyNPC.All scan to ~4 Hz (staggered per zone) — cuts 18x80 per-frame scans by 95%!
        float nowUnscaled = Time.unscaledTime;
        if (nowUnscaled < _nextZoneUpdateAt) return;
        _nextZoneUpdateAt = nowUnscaled + 0.25f + ((_zoneSignature & 0x7) * 0.01f);

        MonsterSystemManager mgr = _parentManager != null ? _parentManager : MonsterSystemManager.Active;
        if (mgr != null && !mgr.enableAllZones) return;

        PlayerCombat local = PlayerCombat.Local;
        if (local == null || !local.IsSpawned) return;

        if (PlayerSaveManager.Instance != null && !PlayerSaveManager.Instance.HasLoadedOrInitialized)
            return;

        NetworkRunner runner = local.Runner;
        if (runner == null || !runner.IsRunning) return;

        // Track living monsters & trigger Zone Clear Reward Chest + Gold across all peers!
        TickZoneClearRewardTracker(local, mgr);

        bool isMaster = runner.IsSharedModeMasterClient;
        bool promotedMidSession = isMaster && !_wasMasterLastFrame && _seenNonMasterFrame;
        if (!isMaster) _seenNonMasterFrame = true;
        _wasMasterLastFrame = isMaster;

        if (!isMaster)
        {
            _firstMasterSeenAt = -1f;
            // ห้ามเครื่องลูก (Non-Master) เสกมอนสเตอร์/บอสเองในห้องที่มีผู้เล่นอื่นอยู่ เพื่อป้องกันบอสเบิ้ล 2 เท่าตอนเข้าตามหลัง!
            if (!allowNonMasterFallbackSpawn || CountActivePlayers(runner) > 1) return;

            if (!_actingAsFallbackSpawner)
            {
                if (_nonMasterWaitStart < 0f)
                    _nonMasterWaitStart = Time.time;

                if (Time.time - _nonMasterWaitStart < 3.0f)
                    return;

                if (AdoptExistingZoneMonsters() > 0)
                {
                    _initialSpawnDone = true;
                    return;
                }

                _actingAsFallbackSpawner = true;
                if (verboseLogs) Debug.Log($"[MonsterSpawnZone] '{name}' single-player fallback enabled.");
            }
        }
        else
        {
            _actingAsFallbackSpawner = false;
            _nonMasterWaitStart = -1f;

            if (_firstMasterSeenAt < 0f)
                _firstMasterSeenAt = Time.time;

            if (promotedMidSession)
            {
                // เว้นจังหวะ 2.25 วินาทีให้ Photon Fusion โอนสิทธิ์และซิงก์ MasterClientObject ที่มีชีวิตอยู่มาครบก่อนตรวจสอบ
                // ป้องกันบอสเกิดซ้ำ (1->2, 3->6) ระหว่างเปลี่ยน Host หรือมีผู้เล่นเข้า/ออกกลางเกม
                _masterTakeoverReadyAt = Time.time + 2.25f;
                _initialSpawnDone = false;
                _nextInitialSpawnRetryAt = -1f;
                Debug.Log($"[MonsterSpawnZone] '{name}' (Boss={IsBossZone}) MasterClient handoff detected -> verifying live monsters & respawn timer in 2.25s.");
            }

            if (_masterTakeoverReadyAt > 0f && Time.time < _masterTakeoverReadyAt)
                return;
            _masterTakeoverReadyAt = -1f;

            // กวาดซ้ำทุกๆ 1.25 วินาทีบน MasterClient: ถ้ามีบอส/มอนสเตอร์ซ้อนทับกันเกินจำนวนจริง ให้ลบตัวซ้ำอัตโนมัติ
            if (_initialSpawnDone && Time.time >= _nextDuplicateAuditAt)
            {
                _nextDuplicateAuditAt = Time.time + 1.25f;
                DeduplicateOverflowZoneMonsters(runner);
            }
        }

        if (!_initialSpawnDone)
        {
            // Host-Migration Safeguard: รับช่วงมอนสเตอร์ที่ยังมีชีวิตอยู่จริงในโซนนี้ก่อนเสมอ (ไม่นับศพที่รอสลาย)
            int adopted = AdoptExistingZoneMonsters();

            if (adopted > 0)
            {
                _initialSpawnDone = true;
                _campWaveWaiting = false;
                if (verboseLogs) Debug.Log($"[MonsterSpawnZone] '{name}' adopted {adopted} living monsters (zero duplicates).");
                return;
            }

            // หากในห้องมีผู้เล่นหลายคนอยู่แล้ว ให้รอ State Snapshot จาก Fusion อย่างน้อย 1.2 วินาทีก่อนเสกครั้งแรก
            if (isMaster && CountActivePlayers(runner) > 1 && _firstMasterSeenAt > 0f && (Time.time - _firstMasterSeenAt < 1.20f))
                return;

            // หากแคมป์/บอสเพิ่งถูกเคลียร์จริงก่อน Host ออกและยังมีเวลานับถอยหลังเหลืออยู่ ให้สืบทอดเวลานับถอยหลังต่อทันทีแทนการรีเซ็ตใหม่
            if (_zoneClearRewarded && _clientEstimatedRespawnAt > Time.time + 1.0f)
            {
                _initialSpawnDone = true;
                _campWaveWaiting = true;
                _campWaveRespawnAt = _clientEstimatedRespawnAt;
                Debug.Log($"[MonsterSpawnZone] '{name}' inherited remaining respawn timer ({_campWaveRespawnAt - Time.time:0.0}s) after MasterClient handoff.");
                return;
            }

            if (_nextInitialSpawnRetryAt > 0f && Time.time < _nextInitialSpawnRetryAt)
                return;

            int spawnedCount = 0;
            for (int i = 0; i < _slots.Count; i++)
            {
                if (_slots[i].ActiveInstance == null && TrySpawnIntoSlot(runner, _slots[i], ignoreAntiPopIn: true))
                    spawnedCount++;
            }

            if (spawnedCount > 0)
            {
                _initialSpawnDone = true;
                _campWaveWaiting = false;
                _nextInitialSpawnRetryAt = -1f;
            }
            else
            {
                // หาก runner.Spawn ยังไม่พร้อมในเฟรมรับช่วงต่อ ให้ลองใหม่ใน 1.0 วินาที (ห้ามข้ามไปรอคูลดาวน์บอส 3-4 นาที!)
                _nextInitialSpawnRetryAt = Time.time + 1.0f;
            }
            return;
        }

        if (respawnMode == MonsterZoneRespawnMode.IndividualStaggered)
            TickIndividualRespawns(runner);
        else
            TickCampWaveRespawn(runner);
    }

    public int GetNetworkLivingCount()
    {
        int living = 0;
        for (int i = 0; i < EnemyNPC.All.Count; i++)
        {
            MonsterEnemyNPC m = EnemyNPC.All[i] as MonsterEnemyNPC;
            if (m == null || !m.IsSpawned || !m.IsAlive) continue;
            if (m.ZoneSignature == _zoneSignature)
                living++;
        }
        return living;
    }

    public static void RecordZoneDamageFromAuthority(int zoneSignature, PlayerRef attacker, float damageAmount)
    {
        if (zoneSignature == 0 || attacker == PlayerRef.None || damageAmount <= 0f) return;
        if (!s_zoneDamageLedgers.TryGetValue(zoneSignature, out var ledger))
        {
            ledger = new Dictionary<PlayerRef, float>();
            s_zoneDamageLedgers[zoneSignature] = ledger;
        }
        if (ledger.TryGetValue(attacker, out float prev))
            ledger[attacker] = prev + damageAmount;
        else
            ledger[attacker] = damageAmount;
        s_zoneLastDamageAt[zoneSignature] = Time.time;
    }

    public static void ClearZoneDamageLedger(int zoneSignature)
    {
        if (zoneSignature != 0 && s_zoneDamageLedgers.TryGetValue(zoneSignature, out var ledger))
            ledger.Clear();
        if (zoneSignature != 0)
            s_zoneLastDamageAt.Remove(zoneSignature);
    }

    public static string BuildZoneContributorPayload(int zoneSignature, bool isBoss = false)
    {
        if (zoneSignature == 0 || !s_zoneDamageLedgers.TryGetValue(zoneSignature, out var ledger) || ledger.Count == 0)
            return string.Empty;

        LootDropSystem.AnalyzeDamageContribution(
            ledger,
            PlayerRef.None,
            isBoss,
            out float totalDamage,
            out PlayerRef topDps,
            out List<PlayerRef> participants);

        if (participants.Count == 0 || totalDamage <= 0f) return string.Empty;

        participants.Sort((a, b) =>
        {
            float da = ledger.TryGetValue(a, out float va) ? va : 0f;
            float db = ledger.TryGetValue(b, out float vb) ? vb : 0f;
            return db.CompareTo(da);
        });

        // ใช้รูปแบบกะทัดรัด "raw:pct:top" สูงสุด 92 ตัวอักษร (ส่งผ่าน NetworkString<_64> + NetworkString<_32> รองรับครบ 8 คนเสมอ)
        var sb = new StringBuilder(96);
        for (int i = 0; i < participants.Count; i++)
        {
            PlayerRef p = participants[i];
            if (!ledger.TryGetValue(p, out float dealt) || dealt <= 0f) continue;

            int pct = Mathf.Clamp(Mathf.RoundToInt(Mathf.Clamp01(dealt / totalDamage) * 100f), 1, 100);
            int topFlag = p == topDps ? 1 : 0;
            string token = $"{p.RawEncoded.ToString(CultureInfo.InvariantCulture)}:{pct.ToString(CultureInfo.InvariantCulture)}:{topFlag}";
            int needed = (sb.Length > 0 ? 1 : 0) + token.Length;
            if (sb.Length + needed > 92) break;

            if (sb.Length > 0) sb.Append(';');
            sb.Append(token);
        }
        return sb.ToString();
    }

    public static void HandleAuthoritativeZoneCleared(int zoneSignature, string contributorPayload, int clearedDifficultyTier = -1)
    {
        if (zoneSignature == 0) return;
        for (int i = 0; i < All.Count; i++)
        {
            MonsterSpawnZone z = All[i];
            if (z != null && z.isActiveAndEnabled && z._zoneSignature == zoneSignature)
            {
                z.HandleZoneClearedInternal(contributorPayload, clearedDifficultyTier);
                break;
            }
        }
    }

    private void TickZoneClearRewardTracker(PlayerCombat localPlayer, MonsterSystemManager mgr)
    {
        int living = GetNetworkLivingCount();
        if (living > 0)
        {
            // Keep a short 2.5s sync grace period right after an authoritative clear RPC so lag never destroys the freshly spawned chest
            if (!_zoneClearRewarded || (Time.unscaledTime - _authoritativeClearAt >= 2.5f))
            {
                _everSawLivingMonster = true;
                if (_zoneClearRewarded)
                {
                    _zoneClearRewarded = false;
                    _zeroLivingDetectedAt = -1f;
                    _clientEstimatedRespawnAt = -1f;
                    ClearZoneDamageLedger(_zoneSignature);

                    // Destroy any leftover unopened reward chest when the camp respawns!
                    if (_activeRewardChest != null)
                    {
                        Destroy(_activeRewardChest.gameObject);
                        _activeRewardChest = null;
                    }
                }
            }
            return;
        }

        if (!_everSawLivingMonster || _zoneClearRewarded) return;

        // Wait briefly (0.65s) for RPC_NotifyMonsterZoneCleared from StateAuthority before using strict fallback
        if (_zeroLivingDetectedAt < 0f)
        {
            _zeroLivingDetectedAt = Time.unscaledTime;
            return;
        }
        if (Time.unscaledTime - _zeroLivingDetectedAt < 0.65f)
            return;

        // ใช้ตารางดาเมจที่ซิงก์มาจาก StateAuthority (ผ่าน RPC_SyncDamageContribution) เป็น Fallback ได้บนทุกเครื่อง
        // เพื่อให้ผู้ร่วมตีไม่ถูกล็อกกล่องแม้ RPC แคมป์เคลียร์ล่าช้าหรือ Host หลุดกลางไฟต์ (ส่วนผู้เล่นที่ตี 0 ดาเมจยังคงถูกล็อก 100%)
        string fallbackPayload = BuildZoneContributorPayload(_zoneSignature, IsBossZone);
        HandleZoneClearedInternal(fallbackPayload);
    }

    private void HandleZoneClearedInternal(string contributorPayload, int clearedDifficultyTier = -1)
    {
        if (_zoneClearRewarded) return;
        _zoneClearRewarded = true;
        _authoritativeClearAt = Time.unscaledTime;
        _zeroLivingDetectedAt = -1f;

        float avgRespawn = ((Mathf.Min(respawnMinSeconds, respawnMaxSeconds) + Mathf.Max(respawnMinSeconds, respawnMaxSeconds)) * 0.5f) / GetRespawnSpeedMultiplier();
        _clientEstimatedRespawnAt = Time.time + Mathf.Max(2f, avgRespawn);

        var contributors = SandboxWorldSpawner.ParseContributorPayload(contributorPayload);
        if (contributors.Count == 0)
        {
            string syncedLocalPayload = BuildZoneContributorPayload(_zoneSignature, IsBossZone);
            if (!string.IsNullOrEmpty(syncedLocalPayload))
                contributors = SandboxWorldSpawner.ParseContributorPayload(syncedLocalPayload);
        }

        PlayerCombat localPlayer = PlayerCombat.Local;
        PlayerRef localRef = PlayerRef.None;
        if (localPlayer != null && localPlayer.IsSpawned)
        {
            if (localPlayer.Object != null && localPlayer.Object.IsValid && localPlayer.Object.StateAuthority != PlayerRef.None)
                localRef = localPlayer.Object.StateAuthority;
            else if (localPlayer.Runner != null && localPlayer.Runner.IsRunning)
                localRef = localPlayer.Runner.LocalPlayer;
        }

        bool localParticipated = localRef != PlayerRef.None &&
                                 contributors.TryGetValue(localRef.RawEncoded, out var localContrib) &&
                                 localContrib.damageShare > 0f;

        // ป้องกันการแจกโบนัส Gold แคมป์ธรรมดาให้ผู้เล่นที่ไม่ได้อยู่ในปาร์ตี้เดียวกับผู้ทำดาเมจหลัก (#10)
        bool eligibleForClearGold = localParticipated;
        if (eligibleForClearGold && !IsBossZone && contributors.Count > 1)
        {
            int topPlayerEncoded = 0;
            float bestShare = -1f;
            foreach (var kv in contributors)
            {
                if (kv.Value.damageShare > bestShare)
                {
                    bestShare = kv.Value.damageShare;
                    topPlayerEncoded = kv.Key;
                }
            }
            if (topPlayerEncoded != 0 && topPlayerEncoded != localRef.RawEncoded)
            {
                PlayerRef topRef = PlayerRef.FromEncoded(topPlayerEncoded);
                if (!PartyManager.IsSelfOrPartyMember(topRef, localRef))
                    eligibleForClearGold = false;
            }
        }

        int campNum = ResolvedCampNumber;
        bool isBoss = IsBossZone;
        MonsterSystemManager mgr = _parentManager != null ? _parentManager : MonsterSystemManager.Active;

        // 1. Spawn teammate's LootChest at zone center & configure real participant permissions (unlocks for fighters, locks out freeloaders!)
        if (spawnRewardChestOnZoneClear)
        {
            Vector3 clearChestPos = ResolveClearChestPosition(transform.position, isBoss);
            WorldItem itemPrefab = mgr != null ? mgr.sharedWorldItemPrefab : null;
            // Use unique per-zone key derived from _zoneSignature (never collides with SandboxWorldSpawner Camps 1-4/99 or duplicate campNumbers!)
            int chestCampKey = 100000 + (_zoneSignature & 0x0FFFFFFF);
            _activeRewardChest = LootChest.SpawnAt(clearChestPos, chestCampKey, itemPrefab, isBossChest: isBoss, replaceExisting: true);
            if (_activeRewardChest != null)
            {
                _activeRewardChest.transform.position = clearChestPos;
                int effectiveTier = clearedDifficultyTier >= 0 ? Mathf.Clamp(clearedDifficultyTier, 0, 2) : Mathf.Clamp(DifficultyTier, 0, 2);
                _activeRewardChest.bossDifficultyTier = effectiveTier;
                _activeRewardChest.ConfigureParticipation(contributors);
            }
        }

        // 2. Award Camp Clear Gold bonus & floating celebration popup to real battle participants in same party (even if downed right before clear!)
        if (eligibleForClearGold && localPlayer != null && localPlayer.IsSpawned)
        {
            if (awardClearGold)
            {
                // ปรับสมดุลโบนัส Gold เคลียร์แคมป์ให้สัมพันธ์กับราคาตีบวกและอัป Stat ใหม่ (Camp 1 ~90G, Camp 4 ~205G, Camp 6 ~330G, Boss 900..1,400G)
                int avgLvl = Mathf.Max(1, (ZoneMinLevel + ZoneMaxLevel) / 2);
                int minGold;
                int maxGold;
                if (isBoss)
                {
                    float bossScale = 1f + Mathf.Max(0, avgLvl - 20) * 0.08f;
                    minGold = Mathf.RoundToInt(900f * bossScale);
                    maxGold = Mathf.RoundToInt(1400f * bossScale);
                }
                else
                {
                    float scale = 1f + (avgLvl - 1) * 0.18f;
                    minGold = Mathf.RoundToInt(55f * scale);
                    maxGold = Mathf.RoundToInt(100f * scale);
                }
                int goldReward = Random.Range(minGold, maxGold + 1);
                localPlayer.AddGold(goldReward, $"Camp {campNum} ({ResolvedDisplayName})");
            }

            string cleanBossName = ResolvedDisplayName.StartsWith("Boss", System.StringComparison.OrdinalIgnoreCase)
                ? ResolvedDisplayName.ToUpper()
                : $"BOSS {ResolvedDisplayName.ToUpper()}";
            string banner = isBoss ? $"{cleanBossName} CLEARED!" : $"CAMP {campNum} CLEARED!";
            FloatingDamagePopup.SpawnWarning(localPlayer.transform.position + Vector3.up * 2.4f, banner, new Color(1.0f, 0.85f, 0.20f, 1f));
        }

        if (verboseLogs)
            Debug.Log($"[MonsterSpawnZone] Camp {campNum} ({ResolvedDisplayName}) CLEARED! EligibleContributors={contributors.Count}, LocalParticipated={localParticipated}.");
    }

    private int AdoptExistingZoneMonsters()
    {
        int adopted = 0;
        float fallbackRadiusSq = Mathf.Pow(Mathf.Max(20f, territoryRadius * 1.35f), 2f);
        for (int i = 0; i < EnemyNPC.All.Count; i++)
        {
            MonsterEnemyNPC m = EnemyNPC.All[i] as MonsterEnemyNPC;
            // รับช่วงเฉพาะมอนสเตอร์ที่ยังมีชีวิตอยู่จริง (ไม่นับศพที่รอเวลาสลาย เพื่อป้องกันบอสไม่เกิดหลัง Host ออก)
            if (m == null || !m.IsSpawned || !m.IsAlive) continue;

            bool sigMatch = m.ZoneSignature == _zoneSignature;
            if (!sigMatch && IsBossZone && m.IsBoss && m.ZoneSignature == 0)
            {
                Vector2 d = new Vector2(m.transform.position.x - transform.position.x, m.transform.position.z - transform.position.z);
                if (d.sqrMagnitude <= fallbackRadiusSq)
                {
                    sigMatch = true;
                    if (m.Object != null && m.Object.HasStateAuthority)
                        m.ZoneSignature = _zoneSignature;
                }
            }
            if (!sigMatch) continue;

            int sIdx = m.ZoneSlotIndex;
            if (sIdx >= 0 && sIdx < _slots.Count && (_slots[sIdx].ActiveInstance == null || !_slots[sIdx].ActiveInstance.IsSpawned || !_slots[sIdx].ActiveInstance.IsAlive))
            {
                _slots[sIdx].ActiveInstance = m;
                _slots[sIdx].WaitingRespawn = false;
                adopted++;
                continue;
            }

            // ตรวจว่าถูกผูกในสล็อตใดแล้วหรือยัง
            bool alreadyTracked = false;
            for (int s = 0; s < _slots.Count; s++)
            {
                if (_slots[s].ActiveInstance == m) { alreadyTracked = true; break; }
            }
            if (alreadyTracked) { adopted++; continue; }

            // Fallback: bind to first unassigned slot
            for (int s = 0; s < _slots.Count; s++)
            {
                if (_slots[s].ActiveInstance == null || !_slots[s].ActiveInstance.IsSpawned || !_slots[s].ActiveInstance.IsAlive)
                {
                    _slots[s].ActiveInstance = m;
                    _slots[s].WaitingRespawn = false;
                    adopted++;
                    break;
                }
            }
        }
        return adopted;
    }

    private static int CountActivePlayers(NetworkRunner runner)
    {
        if (runner == null || !runner.IsRunning) return 0;
        int c = 0;
        foreach (PlayerRef _ in runner.ActivePlayers) c++;
        return c;
    }

    /// <summary>
    /// Authoritative Anti-Duplicate Sweep:
    /// หากพบมอนสเตอร์/บอสที่ยังมีชีวิตในโซนเดียวกันซ้ำสล็อตหรือเกิน EffectiveSpawnCount (เช่น เกิด Race ระหว่างเข้าห้อง/เปลี่ยน Master)
    /// จะเก็บตัวหลักไว้เพียง 1 ตัวต่อสล็อต แล้ว Despawn ตัวเกินทิ้งทันทีเพื่อกันบอสเกิดเบิ้ล (1->2 หรือ 3->6)
    /// </summary>
    private void DeduplicateOverflowZoneMonsters(NetworkRunner runner)
    {
        if (runner == null || !runner.IsRunning || !runner.IsSharedModeMasterClient || _zoneSignature == 0)
            return;

        var matching = new List<MonsterEnemyNPC>(8);
        for (int i = 0; i < EnemyNPC.All.Count; i++)
        {
            if (EnemyNPC.All[i] is MonsterEnemyNPC m && m.IsSpawned && m.IsAlive && m.ZoneSignature == _zoneSignature)
                matching.Add(m);
        }

        int maxAllowed = Mathf.Max(1, EffectiveSpawnCount);
        if (matching.Count <= 1 && maxAllowed >= matching.Count)
            return;

        // เรียงให้ตัวที่กำลังสู้/เลือดลดแล้ว/NetworkId ต่ำกว่าอยู่ก่อน เพื่อไม่ลบตัวที่ผู้เล่นกำลังตีอยู่
        matching.Sort((a, b) =>
        {
            bool aEngaged = a.State == NpcState.Chasing || a.State == NpcState.Attacking || a.CurrentHealth < a.MaxHealth;
            bool bEngaged = b.State == NpcState.Chasing || b.State == NpcState.Attacking || b.CurrentHealth < b.MaxHealth;
            if (aEngaged != bEngaged) return bEngaged.CompareTo(aEngaged);

            uint aId = a.Object != null && a.Object.IsValid ? a.Object.Id.Raw : uint.MaxValue;
            uint bId = b.Object != null && b.Object.IsValid ? b.Object.Id.Raw : uint.MaxValue;
            return aId.CompareTo(bId);
        });

        var seenSlots = new HashSet<int>();
        var kept = new List<MonsterEnemyNPC>(maxAllowed);
        for (int i = 0; i < matching.Count; i++)
        {
            MonsterEnemyNPC candidate = matching[i];
            int slotIdx = candidate.ZoneSlotIndex;
            bool slotDup = slotIdx >= 0 && !seenSlots.Add(slotIdx);
            bool countOverflow = kept.Count >= maxAllowed;

            if (!slotDup && !countOverflow)
            {
                kept.Add(candidate);
                if (slotIdx >= 0 && slotIdx < _slots.Count)
                    _slots[slotIdx].ActiveInstance = candidate;
            }
            else if (candidate.Object != null && candidate.Object.IsValid)
            {
                if (candidate.Object.HasStateAuthority)
                {
                    Debug.LogWarning($"[MonsterSpawnZone] '{name}' detected duplicate living '{candidate.name}' (Slot={slotIdx}, Zone={_zoneSignature}) -> Despawning excess duplicate cleanly.");
                    runner.Despawn(candidate.Object);
                }
                else
                {
                    candidate.Object.RequestStateAuthority();
                }
            }
        }
    }

    private void TickIndividualRespawns(NetworkRunner runner)
    {
        float now = Time.time;

        for (int i = 0; i < _slots.Count; i++)
        {
            SpawnSlotState slot = _slots[i];
            bool aliveOrPresent = slot.ActiveInstance != null && slot.ActiveInstance.IsSpawned && slot.ActiveInstance.IsAlive;

            if (aliveOrPresent)
            {
                slot.WaitingRespawn = false;
                continue;
            }

            // Wait until the corpse has despawned before starting / finishing respawn
            bool corpseStillPresent = slot.ActiveInstance != null && slot.ActiveInstance.IsSpawned;
            if (corpseStillPresent) continue;

            if (!slot.WaitingRespawn)
            {
                slot.ActiveInstance = null;
                slot.WaitingRespawn = true;
                float minS = Mathf.Min(respawnMinSeconds, respawnMaxSeconds);
                float maxS = Mathf.Max(respawnMinSeconds, respawnMaxSeconds);
                float speedMult = GetRespawnSpeedMultiplier();
                float wait = Mathf.Max(2f, Random.Range(minS, maxS) / speedMult);
                slot.RespawnAt = now + wait;
                if (verboseLogs) Debug.Log($"[MonsterSpawnZone] '{name}' slot #{i + 1} cleared -> respawning in {wait:0.0}s.");
            }
            else if (now >= slot.RespawnAt)
            {
                if (IsAnyPlayerTooClose(slot.AnchorPosition, antiPopInPlayerRadius))
                {
                    slot.RespawnAt = now + antiPopInRetryDelay;
                    continue;
                }

                if (TrySpawnIntoSlot(runner, slot, ignoreAntiPopIn: false))
                {
                    slot.WaitingRespawn = false;
                    if (verboseLogs) Debug.Log($"[MonsterSpawnZone] '{name}' slot #{i + 1} respawned '{monsterPrefab.name}'.");
                }
            }
        }
    }

    private void TickCampWaveRespawn(NetworkRunner runner)
    {
        int living = 0;
        for (int i = 0; i < _slots.Count; i++)
        {
            var inst = _slots[i].ActiveInstance;
            if (inst != null && inst.IsSpawned && inst.IsAlive) living++;
        }

        if (living > 0)
        {
            _campWaveWaiting = false;

            // รีเซ็ตแคมป์อัตโนมัติหากผู้เล่นเคลียร์ไม่หมดแล้วทิ้งไว้โดยไม่มีใครสู้ต่อครบ 3 นาที (180 วินาที)
            if (!IsBossZone && living < _slots.Count)
            {
                bool anyEngaged = false;
                for (int i = 0; i < _slots.Count; i++)
                {
                    var inst = _slots[i].ActiveInstance;
                    if (inst == null || !inst.IsSpawned || !inst.IsAlive) continue;
                    if (inst.State == NpcState.Chasing || inst.State == NpcState.Attacking)
                    {
                        anyEngaged = true;
                        break;
                    }
                }
                if (!anyEngaged && s_zoneLastDamageAt.TryGetValue(_zoneSignature, out float lastDmgAt) && (Time.time - lastDmgAt) < 10f)
                    anyEngaged = true;

                if (anyEngaged)
                {
                    _partialClearIdleSeconds = 0f;
                }
                else
                {
                    _partialClearIdleSeconds += 0.25f;
                    if (ShouldResetPartiallyClearedCamp(living, _slots.Count, anyEngaged: false, _partialClearIdleSeconds))
                    {
                        int respawnedMissing = 0;
                        int healedSurvivors = 0;
                        MonsterEnemyNPC rpcCarrier = null;
                        for (int i = 0; i < _slots.Count; i++)
                        {
                            var inst = _slots[i].ActiveInstance;
                            if (inst == null || !inst.IsSpawned || !inst.IsAlive)
                            {
                                _slots[i].ActiveInstance = null;
                                if (TrySpawnIntoSlot(runner, _slots[i], ignoreAntiPopIn: true))
                                {
                                    respawnedMissing++;
                                    if (rpcCarrier == null && _slots[i].ActiveInstance is MonsterEnemyNPC spawnedMn)
                                        rpcCarrier = spawnedMn;
                                }
                            }
                            else
                            {
                                if (inst.Object != null && inst.Object.HasStateAuthority)
                                {
                                    if (inst.CurrentHealth < inst.MaxHealth)
                                    {
                                        inst.CurrentHealth = inst.MaxHealth;
                                        healedSurvivors++;
                                    }
                                    if (rpcCarrier == null && inst is MonsterEnemyNPC livingMn)
                                        rpcCarrier = livingMn;
                                }
                            }
                        }
                        if (respawnedMissing > 0 || healedSurvivors > 0)
                        {
                            ClearZoneDamageLedger(_zoneSignature);
                            if (rpcCarrier != null && rpcCarrier.IsSpawned && rpcCarrier.Object != null && rpcCarrier.Object.HasStateAuthority)
                                rpcCarrier.RPC_NotifyMonsterZoneReset(_zoneSignature);
                            _partialClearIdleSeconds = 0f;
                            Debug.Log($"[MonsterSpawnZone] '{name}' abandoned partial clear for {PartialClearResetSeconds:0}s -> reset camp (+{respawnedMissing} respawned, {healedSurvivors} healed to full, synced ledger clear).");
                        }
                    }
                }
            }
            else
            {
                _partialClearIdleSeconds = 0f;
            }
            return;
        }
        _partialClearIdleSeconds = 0f;

        float now = Time.time;
        if (!_campWaveWaiting)
        {
            _campWaveWaiting = true;
            float minS = Mathf.Min(respawnMinSeconds, respawnMaxSeconds);
            float maxS = Mathf.Max(respawnMinSeconds, respawnMaxSeconds);
            float speedMult = GetRespawnSpeedMultiplier();
            float wait = Mathf.Max(2f, Random.Range(minS, maxS) / speedMult);
            _campWaveRespawnAt = now + wait;
            if (verboseLogs) Debug.Log($"[MonsterSpawnZone] '{name}' wave cleared -> respawning wave in {wait:0.0}s.");
        }
        else if (now >= _campWaveRespawnAt)
        {
            // สำหรับโซนบอส: ห้ามบล็อกการเกิดใหม่ถาวรเมื่อผู้เล่นยืนรอในลานบอส (ให้ขยับจุดเกิดไปด้านข้างอย่างปลอดภัยใน TrySpawnIntoSlot แทน)
            if (!IsBossZone && IsAnyPlayerTooClose(transform.position, antiPopInPlayerRadius))
            {
                _campWaveRespawnAt = now + antiPopInRetryDelay;
                return;
            }

            int spawnedAny = 0;
            for (int i = 0; i < _slots.Count; i++)
            {
                if (TrySpawnIntoSlot(runner, _slots[i], ignoreAntiPopIn: IsBossZone))
                    spawnedAny++;
            }

            if (spawnedAny > 0)
            {
                _campWaveWaiting = false;
            }
            else
            {
                // หากยังเสกไม่ได้ในเฟรมนี้ ให้ลองใหม่อีก 1.5 วินาที (ไม่วนกลับไปนับถอยหลัง 3-4 นาทีใหม่)
                _campWaveRespawnAt = now + Mathf.Max(1.5f, antiPopInRetryDelay);
            }
        }
    }

    private bool TrySpawnIntoSlot(NetworkRunner runner, SpawnSlotState slot, bool ignoreAntiPopIn)
    {
        EnemyNPC prefabToSpawn = ResolvePrefabForSlot(slot.SlotIndex);
        if (runner == null || !runner.IsRunning || prefabToSpawn == null) return false;
        if (!runner.IsSharedModeMasterClient && CountActivePlayers(runner) > 1) return false;

        // Hard Anti-Duplicate Guard: ถ้าบนเครือข่ายมีมอนสเตอร์/บอสของสล็อตนี้หรือครบโควต้าโซนแล้ว ให้รับช่วงทันทีและห้ามเสกเพิ่ม!
        int existingInZone = 0;
        for (int i = 0; i < EnemyNPC.All.Count; i++)
        {
            if (EnemyNPC.All[i] is MonsterEnemyNPC existing && existing.IsSpawned && existing.IsAlive && existing.ZoneSignature == _zoneSignature)
            {
                existingInZone++;
                if (existing.ZoneSlotIndex == slot.SlotIndex)
                {
                    slot.ActiveInstance = existing;
                    slot.WaitingRespawn = false;
                    return false;
                }
            }
        }
        if (existingInZone >= EffectiveSpawnCount)
        {
            AdoptExistingZoneMonsters();
            return false;
        }

        if (!ignoreAntiPopIn && IsAnyPlayerTooClose(slot.AnchorPosition, antiPopInPlayerRadius)) return false;

        float prefabPivotH = ComputePrefabGroundPivotHeight(prefabToSpawn);
        Vector3 spawnPos = slot.AnchorPosition;
        // หากเป็นบอสและมีผู้เล่นยืนทับจุดกลางลานบอสพอดี ให้ขยับจุดเกิดบอสห่างผู้เล่น ~7.5 เมตรภายในลานบอสแทนการยกเลิกการเกิด
        if (IsBossZone && IsAnyPlayerTooClose(spawnPos, antiPopInPlayerRadius))
        {
            spawnPos = ResolveSafeBossPerimeterSpawn(spawnPos);
        }

        // คำนวณความสูงเกิดจริงจากพื้นเดินได้ + Pivot ของ Prefab ช่องนี้ (รองรับบอสขยาย 2x–3x และ TheUnknown 3 ขนาด)
        Vector3 floorProbe = new Vector3(spawnPos.x, transform.position.y, spawnPos.z);
        float spawnFloorY = SampleWalkableFloorY(floorProbe, IsBossZone);
        spawnPos = new Vector3(spawnPos.x, spawnFloorY + prefabPivotH, spawnPos.z);

        if (SafeZone.IsPointInAnySafeZone(spawnPos, 1.0f)) return false;

        int scaleLvl = ResolveSpawnLevel();
        Quaternion rot = Quaternion.Euler(0f, Random.Range(0f, 360f), 0f);
        int sig = _zoneSignature;
        int slotIdx = slot.SlotIndex;

        EnemyNPC spawned = runner.Spawn(prefabToSpawn, spawnPos, rot, null, (r, obj) =>
        {
            var monsterNpc = obj.GetComponent<MonsterEnemyNPC>();
            bool configuredBoss = monsterNpc != null && monsterNpc.IsConfiguredAsBoss;

            var npc = obj.GetComponent<EnemyNPC>();
            int effectiveSpawnLv = (configuredBoss && _difficultyTier >= 2)
                ? Mathf.Clamp(Mathf.Max(75, zoneMaxLevel + 55), 75, PlayerCombat.MaxLevel)
                : scaleLvl;
            if (npc != null)
            {
                npc.CampId = 0; // Individual solo-pull zone (no shared camp aggro)
                npc.IsBoss = configuredBoss;
                npc.ScaledLevel = effectiveSpawnLv;
                npc.ApplyZoneLevel(effectiveSpawnLv);
            }
            if (monsterNpc != null)
            {
                monsterNpc.ZoneSignature = sig;
                monsterNpc.ZoneSlotIndex = slotIdx;
                if (configuredBoss)
                {
                    monsterNpc.BossDifficultyTierNet = (byte)_difficultyTier;
                    monsterNpc.IsHeroicNet = _difficultyTier >= 1;
                    monsterNpc.SuppressBaseBossPrimitives();
                }
                else if (spawnCount >= 3)
                {
                    // Mixed tactical camp roles: keep frontliners Melee, designate last slot as RangedCaster and (4+ camps) second-to-last as SupportShaman!
                    if (slotIdx == spawnCount - 1)
                        monsterNpc.CombatRoleOverride = 2; // RangedCaster
                    else if (spawnCount >= 4 && slotIdx == spawnCount - 2)
                        monsterNpc.CombatRoleOverride = 3; // SupportShaman
                }
            }
        });

        if (spawned != null)
        {
            slot.ActiveInstance = spawned;
            return true;
        }
        return false;
    }

    private float GetRespawnSpeedMultiplier()
    {
        MonsterSystemManager mgr = _parentManager != null ? _parentManager : MonsterSystemManager.Active;
        return mgr != null ? Mathf.Max(0.1f, mgr.globalRespawnSpeedMultiplier) : 1.0f;
    }

    private static bool IsAnyPlayerTooClose(Vector3 point, float minDistance)
    {
        float sqrMin = minDistance * minDistance;
        for (int i = 0; i < PlayerCombat.All.Count; i++)
        {
            PlayerCombat p = PlayerCombat.All[i];
            if (p == null || !p.IsSpawned || p.IsDead) continue;
            Vector3 diff = p.transform.position - point;
            diff.y = 0f;
            if (diff.sqrMagnitude <= sqrMin) return true;
        }
        return false;
    }

    /// <summary>
    /// ค้นหาจุดเกิดที่ปลอดภัยภายในลานบอส (ห่างจากผู้เล่นที่ยืนรอ ~7.5m) เพื่อให้บอสเกิดใหม่ได้เสมอโดยไม่ทับหัวผู้เล่น
    /// </summary>
    private Vector3 ResolveSafeBossPerimeterSpawn(Vector3 centerAnchor)
    {
        float ringRadius = Mathf.Clamp(Mathf.Max(antiPopInPlayerRadius + 2.0f, 7.5f), 6.5f, Mathf.Max(8f, territoryRadius * 0.65f));
        Vector3 bestPos = centerAnchor;
        float bestNearestPlayerSqr = -1f;

        const int candidates = 8;
        for (int i = 0; i < candidates; i++)
        {
            float ang = (i / (float)candidates) * Mathf.PI * 2f;
            Vector3 probe = new Vector3(
                centerAnchor.x + Mathf.Cos(ang) * ringRadius,
                centerAnchor.y,
                centerAnchor.z + Mathf.Sin(ang) * ringRadius);
            probe = ProjectPointOntoGround(probe, IsBossZone, ComputePrefabGroundPivotHeight(monsterPrefab));
            if (SafeZone.IsPointInAnySafeZone(probe, 1.0f)) continue;

            float nearestSqr = float.MaxValue;
            for (int p = 0; p < PlayerCombat.All.Count; p++)
            {
                PlayerCombat player = PlayerCombat.All[p];
                if (player == null || !player.IsSpawned || player.IsDead) continue;
                Vector3 d = player.transform.position - probe;
                d.y = 0f;
                if (d.sqrMagnitude < nearestSqr) nearestSqr = d.sqrMagnitude;
            }

            if (nearestSqr > bestNearestPlayerSqr)
            {
                bestNearestPlayerSqr = nearestSqr;
                bestPos = probe;
            }
        }

        return bestPos;
    }

    private static readonly Collider[] s_chestProbeBuf = new Collider[24];

    /// <summary>
    /// หาจุดวางกล่องสมบัติที่โล่งและไม่ทับกองไฟ/วงหิน/เต็นท์กลางแคมป์ (รองรับทั้ง TerrainCollider และ MeshCollider ขนาดใหญ่แบบ FinalTestv1)
    /// </summary>
    public Vector3 ResolveClearChestPosition(Vector3 center, bool isBoss)
    {
        float centerFloorY = SandboxWorldSpawner.SampleGroundY(center, center.y);
        Vector3 centerFloor = new Vector3(center.x, centerFloorY, center.z);
        if (isBoss || IsSpotClearForChest(centerFloor))
            return centerFloor;

        float[] rings = { 3.5f, 4.8f, 6.2f };
        for (int r = 0; r < rings.Length; r++)
        {
            float rad = rings[r];
            for (int i = 0; i < 8; i++)
            {
                float ang = (i / 8f) * Mathf.PI * 2f + 0.39f;
                Vector3 probe = new Vector3(center.x + Mathf.Cos(ang) * rad, centerFloorY, center.z + Mathf.Sin(ang) * rad);
                float floorY = SandboxWorldSpawner.SampleGroundY(probe, centerFloorY);
                probe.y = floorY;
                if (SafeZone.IsPointInAnySafeZone(probe, 1.0f)) continue;
                if (IsSpotClearForChest(probe))
                    return probe;
            }
        }
        return centerFloor;
    }

    private static bool IsSpotClearForChest(Vector3 floorPos)
    {
        // ยกจุดศูนย์กลางทรงกลมขึ้น +1.05m รัศมี 0.80m (ขอบล่างอยู่ที่ +0.25m เหนือพื้น)
        // เพื่อไม่ให้ไปชนแผ่นพื้น MeshCollider (1_Terrain_Base) ที่แบนราบ แต่จับกองไฟ/หิน/เสา/เต็นท์ที่นูนขึ้นมาจากพื้นได้ 100%
        Vector3 checkCenter = new Vector3(floorPos.x, floorPos.y + 1.05f, floorPos.z);
        int count = Physics.OverlapSphereNonAlloc(checkCenter, 0.80f, s_chestProbeBuf, ~0, QueryTriggerInteraction.Collide);
        for (int i = 0; i < count; i++)
        {
            Collider col = s_chestProbeBuf[i];
            if (col == null) continue;
            if (col is TerrainCollider) continue;
            if (col.GetComponentInParent<PlayerCombat>() != null) continue;
            if (col.GetComponentInParent<EnemyNPC>() != null) continue;
            if (col.GetComponentInParent<LootChest>() != null) continue;
            if (col.GetComponentInParent<WorldItem>() != null) continue;
            if (col.GetComponentInParent<LocalPersonalLoot>() != null) continue;
            return false;
        }

        // เช็กซ้ำระยะกว้าง 2.2m เฉพาะวัตถุกองไฟ (Bonfire / Campfire) เพื่อให้กล่องวางห่างขอบวงหินกองไฟสวยงาม
        int fireCount = Physics.OverlapSphereNonAlloc(new Vector3(floorPos.x, floorPos.y + 0.7f, floorPos.z), 2.2f, s_chestProbeBuf, ~0, QueryTriggerInteraction.Collide);
        for (int i = 0; i < fireCount; i++)
        {
            Collider col = s_chestProbeBuf[i];
            if (col == null) continue;
            string n = col.name;
            if (n.IndexOf("Bonfire", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                n.IndexOf("Campfire", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                n.IndexOf("Fire", System.StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return false;
            }
        }
        return true;
    }

    private int ResolveSpawnLevel()
    {
        if (useFixedZoneLevel)
        {
            int minL = Mathf.Max(1, Mathf.Min(zoneMinLevel, zoneMaxLevel));
            int maxL = Mathf.Max(minL, Mathf.Max(zoneMinLevel, zoneMaxLevel));
            return Random.Range(minL, maxL + 1);
        }
        return GetHighestPlayerLevel();
    }

    private static int GetHighestPlayerLevel()
    {
        int highest = 1;
        for (int i = 0; i < PlayerCombat.All.Count; i++)
        {
            var p = PlayerCombat.All[i];
            if (p != null && p.IsSpawned && p.NetworkLevel > highest)
                highest = p.NetworkLevel;
        }
        return Mathf.Max(1, highest);
    }

    // ------------------------------------------------------------------ Scene-View Gizmos Only (Invisible in Game)

    private void OnDrawGizmos()
    {
        Gizmos.color = gizmoTerritoryColor;
        DrawFlatCircle(transform.position + Vector3.up * 0.08f, territoryRadius, 40);

        Vector3[] anchors = (customSpawnPoints != null && customSpawnPoints.Length > 0)
            ? ExtractValidPoints(customSpawnPoints)
            : GenerateSpacedPositions(transform.position, spawnCount, slotSpacing);

        Gizmos.color = gizmoAnchorColor;
        for (int i = 0; i < anchors.Length; i++)
        {
            Vector3 p = new Vector3(anchors[i].x, transform.position.y + 0.15f, anchors[i].z);
            Gizmos.DrawWireSphere(p, 0.65f);
        }
    }

    private void OnDrawGizmosSelected()
    {
        Vector3[] anchors = (customSpawnPoints != null && customSpawnPoints.Length > 0)
            ? ExtractValidPoints(customSpawnPoints)
            : GenerateSpacedPositions(transform.position, spawnCount, slotSpacing);

        Gizmos.color = new Color(1f, 0.35f, 0.2f, 0.45f);
        for (int i = 0; i < anchors.Length; i++)
        {
            Vector3 p = new Vector3(anchors[i].x, transform.position.y + 0.12f, anchors[i].z);
            DrawFlatCircle(p, 5.5f, 24);
        }
    }

    private static Vector3[] ExtractValidPoints(Transform[] transforms)
    {
        var list = new List<Vector3>(transforms.Length);
        for (int i = 0; i < transforms.Length; i++)
            if (transforms[i] != null) list.Add(transforms[i].position);
        return list.ToArray();
    }

    private static void DrawFlatCircle(Vector3 center, float radius, int segments)
    {
        Vector3 prev = center + new Vector3(radius, 0f, 0f);
        for (int i = 1; i <= segments; i++)
        {
            float ang = (i / (float)segments) * Mathf.PI * 2f;
            Vector3 next = center + new Vector3(Mathf.Cos(ang) * radius, 0f, Mathf.Sin(ang) * radius);
            Gizmos.DrawLine(prev, next);
            prev = next;
        }
    }
}
