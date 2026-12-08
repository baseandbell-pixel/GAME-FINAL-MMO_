using System;
using System.Collections.Generic;
using UnityEngine;

public enum FishingHotspotKind
{
    School = 0,         // วงฝูงปลาสีฟ้า: ตอดไว +28% และเพิ่มโชค +35%
    GoldenTreasure = 1, // วงสมบัติสีทอง: ราคาปลา x1.50 และลุ้นหีบสมบัติ/แร่ตีบวก!
    StormVortex = 2     // วงพายุสายฟ้า: ล่อปลากลางคืน/พายุ & เพิ่มโชคระดับสูง +55%!
}

/// <summary>
/// จัดการโซนน้ำในฉากจริง (เช่น 2_Water_River_Moat_Lake, 2_Water_Swamp_Pools), ตรวจจุดตกทุ่นว่าลงน้ำหรือบก,
/// หาจุดริมฝั่งแห้งสำหรับวาง NPC นักตกปลา, และขับเคลื่อนวงจรเวลา + สภาพอากาศ (Day / Dusk / Night + Clear / Rain)
/// </summary>
[DisallowMultipleComponent]
public sealed class FishingEnvironment : MonoBehaviour
{
    public static FishingEnvironment Instance { get; private set; }

    private struct WaterVolume
    {
        public GameObject go;
        public Collider col;
        public Bounds bounds;
        public FishingZoneKind kind;
    }

    private readonly List<WaterVolume> _waters = new List<WaterVolume>(4);
    private readonly Dictionary<long, float> _shoreDistCache = new Dictionary<long, float>(256);
    private bool _scanned;

    // วงจรเวลา 1 รอบ = 6 นาทีจริง (Day 3m -> Dusk 1m -> Night 2m) ซิงก์ตรงกันทั้งห้อง Co-op ด้วย UTC
    private const float CycleSeconds = 360f;
    private const long WeatherCycleSeconds = 180L;
    private float _cycleOffsetSeconds;

    public FishingTimeOfDay CurrentTimeOfDay { get; private set; } = FishingTimeOfDay.Day;
    public FishingWeatherKind CurrentWeather { get; private set; } = FishingWeatherKind.Clear;
    public int SecondsUntilNextPhase { get; private set; }
    public bool HasAnyWater => _waters.Count > 0;

    // วงน้ำฝูงปลากระโดดสุ่ม (Fishing Hotspot) — ซิงก์ตำแหน่ง + ชนิดวงเดียวกันข้ามเครื่อง Co-op ด้วย UTC Time Slot
    public bool HasActiveHotspot { get; private set; }
    public FishingHotspotKind ActiveHotspotKind { get; private set; } = FishingHotspotKind.School;
    public Vector3 ActiveHotspotPos { get; private set; }
    public float ActiveHotspotRadius { get; private set; } = 4.4f;
    public int HotspotRemainingSeconds { get; private set; }
    private long _activeHotspotSlot = -1;
    private FishingHotspotKind _appliedHotspotVisualKind = (FishingHotspotKind)(-1);
    private float _nextHotspotAttemptAt;
    private GameObject _hotspotMarkerGo;
    private Material _hotspotMat;
    private Texture2D _hotspotTex;
    private readonly List<GameObject> _createdWaterProbeObjects = new List<GameObject>(4);

    // ---- วงอีเว้นปลาระดับลึกลับ (เฉพาะบ่อ/แม่น้ำโซนลุงไคเท่านั้น! นับตามเวลาเซิร์ฟจริงร่วมกันทุกห้อง ทุก 15 นาทีที่ :00/:15/:30/:45 อยู่ 5 นาที ตกได้ 1 ครั้งแล้ววงหายทันที!) ----
    private const long MysticEventDurationSeconds = 300L; // 5 นาทีแรกของทุกรอบ 15 นาที (:00-:05, :15-:20, :30-:35, :45-:50)
    private const long MysticEventCooldownSeconds = 600L; // พัก 10 นาที (:05-:15, :20-:30, :35-:45, :50-:00)
    private const long MysticEventCycleSeconds = MysticEventDurationSeconds + MysticEventCooldownSeconds; // 900 วิ (15 นาที)

    public bool HasActiveMysticEvent { get; private set; }
    public bool IsMysticEventWindowOpen { get; private set; }
    public bool IsMysticEventConsumedThisCycle { get; private set; }
    public Vector3 MysticEventPos { get; private set; }
    public float MysticEventRadius { get; private set; } = 4.2f;
    public long MysticEventCycleIndex { get; private set; } = -1L;
    public int MysticEventRemainingSeconds { get; private set; }
    public int MysticEventNextInSeconds { get; private set; }

    private bool _hasMysticAnchorPos;
    private bool _wasMysticEventActive;
    private long _consumedMysticCycleIndex = -1L;
    private string _loadedConsumedMysticKey = string.Empty;
    private float _nextMysticAnchorRetryAt;
    private GameObject _mysticRingGo;
    private Material _mysticRingMat;
    private Texture2D _mysticRingTex;

    public static long ComputeHotspotUtcSlot(long unixSeconds) => unixSeconds / 75L;
    public static int ComputeHotspotSeed(long slot) => unchecked((int)(slot * 1103515245L + 12345L));

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatic() => Instance = null;

    public static FishingEnvironment EnsureExists()
    {
        if (Instance != null) return Instance;
        var existing = FindAnyObjectByType<FishingEnvironment>();
        if (existing != null)
        {
            Instance = existing;
            return existing;
        }
        var go = new GameObject("FishingEnvironment");
        return go.AddComponent<FishingEnvironment>();
    }

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;
        _cycleOffsetSeconds = 0f;
    }

    private void OnDestroy()
    {
        if (_hotspotMarkerGo != null) Destroy(_hotspotMarkerGo);
        if (_hotspotMat != null) Destroy(_hotspotMat);
        if (_hotspotTex != null) Destroy(_hotspotTex);
        if (_mysticRingGo != null) Destroy(_mysticRingGo);
        if (_mysticRingMat != null) Destroy(_mysticRingMat);
        if (_mysticRingTex != null) Destroy(_mysticRingTex);
        for (int i = 0; i < _createdWaterProbeObjects.Count; i++)
        {
            if (_createdWaterProbeObjects[i] != null)
                Destroy(_createdWaterProbeObjects[i]);
        }
        _createdWaterProbeObjects.Clear();
        _shoreDistCache.Clear();
        if (Instance == this) Instance = null;
    }

    private void Start()
    {
        ScanSceneWaterMeshes();
        AnglerNpcInteractable.EnsureAnglerAtWaterfront(SafeZone.Instance != null ? SafeZone.Instance.Center : Vector3.zero);
        TrySpawnNextHotspot();
    }

    private float _rescanCooldown;
    private int _rescanAttempts;

    private static int ComputeDeterministicStringHash(string s)
    {
        if (string.IsNullOrEmpty(s)) return 0;
        unchecked
        {
            uint hash = 2166136261u;
            for (int i = 0; i < s.Length; i++)
            {
                hash ^= s[i];
                hash *= 16777619u;
            }
            return (int)(hash & 0x7FFFFFFFu);
        }
    }

    private long GetSyncedClockSeconds(out long weatherSeconds)
    {
        var combat = PlayerCombat.Local;
        if (combat != null && combat.Runner != null && combat.Runner.IsRunning && !combat.Runner.IsSinglePlayer)
        {
            string sessionName = combat.Runner.SessionInfo.IsValid ? combat.Runner.SessionInfo.Name : "CoopRoom";
            int sessionSeed = ComputeDeterministicStringHash(sessionName) % 10000;
            long simSec = Math.Max(0L, (long)Math.Floor(combat.Runner.SimulationTime));
            long synced = simSec + sessionSeed * 60L;
            weatherSeconds = synced;
            return synced;
        }

        long utc = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        weatherSeconds = utc;
        return Math.Max(0L, utc + (long)_cycleOffsetSeconds);
    }

    private void Update()
    {
        if ((!_scanned || _waters.Count == 0) && _rescanAttempts < 4)
        {
            _rescanCooldown -= Time.deltaTime;
            if (_rescanCooldown <= 0f)
            {
                _rescanAttempts++;
                _rescanCooldown = 2.0f;
                ScanSceneWaterMeshes();
                if (_waters.Count > 0 && !AnglerNpcInteractable.HasPlacedWaterfrontOutposts)
                    AnglerNpcInteractable.EnsureAnglerAtWaterfront(SafeZone.Instance != null ? SafeZone.Instance.Center : Vector3.zero);
            }
        }

        // ซิงก์ช่วงเวลา & สภาพอากาศด้วย Fusion SimulationTime เมื่อเล่น Co-op ออนไลน์ (ไม่เพี้ยนตามนาฬิกา OS เครื่อง)
        long totalSec = GetSyncedClockSeconds(out long weatherSec);
        float cyc = (float)(totalSec % (long)CycleSeconds);
        if (cyc < 180f)
        {
            CurrentTimeOfDay = FishingTimeOfDay.Day;
            SecondsUntilNextPhase = Mathf.CeilToInt(180f - cyc);
        }
        else if (cyc < 240f)
        {
            CurrentTimeOfDay = FishingTimeOfDay.Dusk;
            SecondsUntilNextPhase = Mathf.CeilToInt(240f - cyc);
        }
        else
        {
            CurrentTimeOfDay = FishingTimeOfDay.Night;
            SecondsUntilNextPhase = Mathf.CeilToInt(CycleSeconds - cyc);
        }

        // สภาพอากาศละอองฝน (~33% ของรอบเวลาทุก 3 นาที) ปราศจากพายุหิมะบังตา แต่เพิ่มปลาฝน/ปลากลางคืนให้ออกจริง
        long wSlot = weatherSec / WeatherCycleSeconds;
        int wHash = (ComputeHotspotSeed(wSlot ^ 0x5A17) & 0x7FFFFFFF) % 9;
        CurrentWeather = wHash < 3 ? FishingWeatherKind.Rain : FishingWeatherKind.Clear;

        UpdateHotspotVisualAndLifecycle(weatherSec);
        // วงอีเว้นลุงไคใช้เวลาเซิร์ฟจริงร่วมกันทุกคนทุกห้อง (ไม่นับแยกต่อห้องหรือต่อผู้เล่น!)
        UpdateMysticEventRingAndLifecycle(PlayerSaveManager.GetRealServerUtcUnixSeconds());
    }

    private void EnsureMysticConsumedLoaded()
    {
        string key = PlayerSaveManager.ResolveActivePlayerKey();
        if (string.IsNullOrEmpty(key)) key = "LocalSandboxPlayer";
        if (string.Equals(_loadedConsumedMysticKey, key, StringComparison.Ordinal)) return;
        _loadedConsumedMysticKey = key;
        string saved = PlayerPrefs.GetString($"KOT_MysticEventConsumed_{key}", string.Empty);
        _consumedMysticCycleIndex = long.TryParse(saved, out long parsed) ? parsed : -1L;
    }

    /// <summary>เรียกทันทีเมื่อผู้เล่นตกปลาจากวงอีเวนต์ลุงไคสำเร็จ -> ล็อกรอบนี้และซ่อนวงทันทีจนกว่าจะถึงรอบเวลาเซิร์ฟจริงถัดไป!</summary>
    public void NotifyMysticEventCatchCompleted()
    {
        EnsureMysticConsumedLoaded();
        if (MysticEventCycleIndex < 0L) return;
        _consumedMysticCycleIndex = MysticEventCycleIndex;
        IsMysticEventConsumedThisCycle = true;
        HasActiveMysticEvent = false;
        _wasMysticEventActive = false;

        long nowOffset = PlayerSaveManager.GetRealServerUtcUnixSeconds() % MysticEventCycleSeconds;
        MysticEventRemainingSeconds = 0;
        MysticEventNextInSeconds = (int)(MysticEventCycleSeconds - nowOffset);

        if (!string.IsNullOrEmpty(_loadedConsumedMysticKey))
        {
            PlayerPrefs.SetString($"KOT_MysticEventConsumed_{_loadedConsumedMysticKey}", _consumedMysticCycleIndex.ToString());
            PlayerPrefs.Save();
        }

        if (_mysticRingGo != null && _mysticRingGo.activeSelf)
            _mysticRingGo.SetActive(false);
    }

    /// <summary>ล้างสถานะล็อกรอบอีเวนต์ตกปลาลึกลับเมื่อลบสล็อตตัวละคร ไม่ให้รั่วไปยังตัวละครใหม่ในสล็อตเดิม</summary>
    public static void ClearMysticConsumedForSaveKey(string saveKey)
    {
        if (string.IsNullOrWhiteSpace(saveKey)) return;
        string prefKey = $"KOT_MysticEventConsumed_{saveKey}";
        if (PlayerPrefs.HasKey(prefKey))
        {
            PlayerPrefs.DeleteKey(prefKey);
            PlayerPrefs.Save();
        }
        if (Instance != null && string.Equals(Instance._loadedConsumedMysticKey, saveKey, StringComparison.Ordinal))
        {
            Instance._loadedConsumedMysticKey = null;
            Instance._consumedMysticCycleIndex = -1L;
            Instance.IsMysticEventConsumedThisCycle = false;
        }
    }

    public bool IsPointInMysticEvent(Vector3 worldPos)
    {
        if (!HasActiveMysticEvent || IsMysticEventConsumedThisCycle || !_hasMysticAnchorPos) return false;
        float dx = worldPos.x - MysticEventPos.x;
        float dz = worldPos.z - MysticEventPos.z;
        return (dx * dx + dz * dz) <= (MysticEventRadius * MysticEventRadius);
    }

    private void UpdateMysticEventRingAndLifecycle(long realServerUtcSec)
    {
        if (_waters.Count == 0)
        {
            HasActiveMysticEvent = false;
            IsMysticEventWindowOpen = false;
            return;
        }

        EnsureMysticConsumedLoaded();

        // หากมีตัวกำหนดจุดอีเวนต์ในฉาก (MysticFishingEventAnchor) ให้ใช้ตำแหน่งและรัศมีจาก Scene โดยตรง (ขยับได้ทั้งใน Edit Mode และ Play Mode)
        if (MysticFishingEventAnchor.Active != null)
        {
            ApplySceneMysticAnchor(MysticFishingEventAnchor.Active);
        }
        else if (!_hasMysticAnchorPos && Time.time >= _nextMysticAnchorRetryAt)
        {
            _nextMysticAnchorRetryAt = Time.time + 2.0f;
            ResolveUncleKaiPondEventPos();
        }

        // รอบเวลาเซิร์ฟจริงทุก 15 นาที: นาที 0..5 เปิดอีเวนต์, นาที 5..15 นับถอยหลังรอบถัดไป (ตรงกันทุกเครื่องทุกห้อง 100%)
        long cycleIdx = realServerUtcSec / MysticEventCycleSeconds;
        long offset = realServerUtcSec % MysticEventCycleSeconds;
        bool windowOpen = _hasMysticAnchorPos && offset < MysticEventDurationSeconds;
        bool consumed = _consumedMysticCycleIndex == cycleIdx;
        bool activeNow = windowOpen && !consumed;

        MysticEventCycleIndex = cycleIdx;
        IsMysticEventWindowOpen = windowOpen;
        IsMysticEventConsumedThisCycle = consumed;
        HasActiveMysticEvent = activeNow;

        if (activeNow)
        {
            MysticEventRemainingSeconds = (int)(MysticEventDurationSeconds - offset);
            MysticEventNextInSeconds = 0;
        }
        else
        {
            MysticEventRemainingSeconds = 0;
            MysticEventNextInSeconds = (int)(MysticEventCycleSeconds - offset);
        }

        if (activeNow && !_wasMysticEventActive)
        {
            string msg = GameLocalization.T(
                "MYSTIC FISHING EVENT is LIVE at Uncle Kai's pond! (1 catch per cycle, 5 min — check World Map [M]!)",
                "อีเวนต์ตกปลาลึกลับเปิดแล้วที่บ่อลุงไค! (ตกได้ 1 ครั้ง/รอบ, อยู่ 5 นาที — ดูตำแหน่งได้ในแผนที่ [M]!)");
            FishingController.LocalInstance?.ShowToast(msg, new Color(0.88f, 0.72f, 1.00f, 1f), 5.5f);
            PlayerStatusHud.Instance?.ShowToast(msg, new Color(0.90f, 0.74f, 1.00f, 1f), 5.5f);
        }
        _wasMysticEventActive = activeNow;

        if (!activeNow)
        {
            if (_mysticRingGo != null && _mysticRingGo.activeSelf)
                _mysticRingGo.SetActive(false);
            return;
        }

        if (_mysticRingGo == null)
            BuildMysticEventRingMarker();

        if (_mysticRingGo != null)
        {
            if (!_mysticRingGo.activeSelf) _mysticRingGo.SetActive(true);
            _mysticRingGo.transform.position = MysticEventPos + Vector3.up * 0.08f;
            float pulse = MysticEventRadius * 2.05f + Mathf.Sin(Time.time * 4.2f) * 0.55f;
            _mysticRingGo.transform.localScale = new Vector3(pulse, pulse, pulse);
            _mysticRingGo.transform.Rotate(Vector3.forward, -Time.deltaTime * 42f, Space.Self);
        }
    }

    private void ApplySceneMysticAnchor(MysticFishingEventAnchor anchor)
    {
        if (anchor == null) return;
        Vector3 pos = anchor.transform.position;
        if (IsPointOverWaterRaw(pos, out float waterY, out _))
            pos.y = waterY;
        MysticEventPos = pos;
        MysticEventRadius = Mathf.Clamp(anchor.eventRadius, 2.0f, 12.0f);
        _hasMysticAnchorPos = true;
    }

    private void ResolveUncleKaiPondEventPos()
    {
        MysticFishingEventAnchor sceneAnchor = MysticFishingEventAnchor.Active != null
            ? MysticFishingEventAnchor.Active
            : FindAnyObjectByType<MysticFishingEventAnchor>();
        if (sceneAnchor != null)
        {
            ApplySceneMysticAnchor(sceneAnchor);
            return;
        }

        AnglerNpcInteractable kai = AnglerNpcInteractable.All.Count > 0 ? AnglerNpcInteractable.All[0] : FindAnyObjectByType<AnglerNpcInteractable>();
        if (kai == null) return;

        Vector3 kaiPos = kai.transform.position;
        Vector3 kaiFwd = kai.transform.forward;
        kaiFwd.y = 0f;
        if (kaiFwd.sqrMagnitude < 0.01f) kaiFwd = Vector3.forward;
        kaiFwd.Normalize();

        float bestScore = float.MinValue;
        Vector3 bestPos = Vector3.zero;
        bool found = false;

        float[] radii = { 8.5f, 11.5f, 14.5f, 17.5f };
        for (int r = 0; r < radii.Length; r++)
        {
            float dist = radii[r];
            for (int a = 0; a < 24; a++)
            {
                float ang = (a / 24f) * Mathf.PI * 2f;
                Vector3 dir = new Vector3(Mathf.Cos(ang), 0f, Mathf.Sin(ang));
                Vector3 cand = kaiPos + dir * dist;
                if (!IsPointOverWaterRaw(cand, out float waterY, out WaterVolume vol))
                    continue;
                if (vol.kind == FishingZoneKind.Swamp)
                    continue;

                // ให้คะแนนจุดที่อยู่ด้านหน้าลุงไคและห่างกำลังดี (~10-14m) เพื่อให้โยนเบ็ดจากท่าเรือถึงได้ทุกคัน!
                float fwdDot = Vector3.Dot(dir, kaiFwd);
                float distPref = 1f - Mathf.Abs(dist - 11.5f) * 0.08f;
                float score = fwdDot * 2.2f + distPref;
                if (score > bestScore)
                {
                    bestScore = score;
                    bestPos = new Vector3(cand.x, waterY, cand.z);
                    found = true;
                }
            }
        }

        if (found)
        {
            MysticEventPos = bestPos;
            _hasMysticAnchorPos = true;
        }
    }

    private void BuildMysticEventRingMarker()
    {
        _mysticRingGo = GameObject.CreatePrimitive(PrimitiveType.Quad);
        _mysticRingGo.name = "MysticFishingEventRing";
        var col = _mysticRingGo.GetComponent<Collider>();
        if (col != null) Destroy(col);
        _mysticRingGo.transform.rotation = Quaternion.Euler(90f, 0f, 0f);

        const int sz = 128;
        _mysticRingTex = new Texture2D(sz, sz, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
        var px = new Color[sz * sz];
        for (int y = 0; y < sz; y++)
        {
            for (int x = 0; x < sz; x++)
            {
                float u = (x / (sz - 1f)) * 2f - 1f;
                float v = (y / (sz - 1f)) * 2f - 1f;
                float d = Mathf.Sqrt(u * u + v * v);
                float ang = Mathf.Atan2(v, u);
                float runeWave = 0.85f + 0.15f * Mathf.Sin(ang * 8f);
                float outerGold = Mathf.Exp(-Mathf.Pow((d - 0.86f * runeWave) * 16f, 2f));
                float midVoid = Mathf.Exp(-Mathf.Pow((d - 0.64f) * 12f, 2f));
                float innerViolet = Mathf.Exp(-Mathf.Pow((d - 0.42f) * 14f, 2f)) * 0.78f;

                Color c = Color.Lerp(new Color(0.10f, 0.06f, 0.18f, 1f), new Color(1.00f, 0.84f, 0.28f, 1f), outerGold);
                c = Color.Lerp(c, new Color(0.76f, 0.34f, 1.00f, 1f), innerViolet * 0.75f);
                float a = Mathf.Clamp01(outerGold + midVoid * 0.72f + innerViolet);
                px[y * sz + x] = new Color(c.r, c.g, c.b, a * 0.92f);
            }
        }
        _mysticRingTex.SetPixels(px);
        _mysticRingTex.Apply(false, true);

        Material baseUnlit = UrpMaterialHelper.GetUnlitTransparentMaterial();
        if (baseUnlit != null)
        {
            _mysticRingMat = new Material(baseUnlit) { mainTexture = _mysticRingTex, color = Color.white };
            UrpMaterialHelper.ConfigureUrpTransparent(_mysticRingMat);
            _mysticRingMat.renderQueue = 3025;
            var rend = _mysticRingGo.GetComponent<Renderer>();
            rend.sharedMaterial = _mysticRingMat;
            rend.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            rend.receiveShadows = false;
        }
    }

    private static bool IsOnlineMultiplayerSession()
    {
        var combat = PlayerCombat.Local;
        return combat != null && combat.Runner != null && combat.Runner.IsRunning && !combat.Runner.IsSinglePlayer;
    }

    public bool IsPointInHotspot(Vector3 worldPos)
    {
        if (!HasActiveHotspot) return false;
        float dx = worldPos.x - ActiveHotspotPos.x;
        float dz = worldPos.z - ActiveHotspotPos.z;
        return (dx * dx + dz * dz) <= (ActiveHotspotRadius * ActiveHotspotRadius);
    }

    public void NotifyHotspotCatchUsed()
    {
        // คงตำแหน่ง Hotspot ตาม UTC Slot เพื่อให้เพื่อนทุกคนในห้อง Co-op เห็นวงฝูงปลาตำแหน่งเดียวกันเสมอ
    }

    private void UpdateHotspotVisualAndLifecycle(long clockSec)
    {
        if (_waters.Count == 0) return;

        long curSlot = ComputeHotspotUtcSlot(clockSec);
        HotspotRemainingSeconds = (int)(75L - (clockSec % 75L));
        if ((!HasActiveHotspot && Time.time >= _nextHotspotAttemptAt) ||
            (HasActiveHotspot && curSlot != _activeHotspotSlot && Time.time >= _nextHotspotAttemptAt))
        {
            TrySpawnNextHotspot(curSlot);
        }

        if (!HasActiveHotspot)
        {
            if (_hotspotMarkerGo != null && _hotspotMarkerGo.activeSelf)
                _hotspotMarkerGo.SetActive(false);
            return;
        }

        if (_hotspotMarkerGo == null)
            BuildHotspotRingMarker();

        if (_hotspotMarkerGo != null)
        {
            if (_hotspotMat != null && _appliedHotspotVisualKind != ActiveHotspotKind)
            {
                _appliedHotspotVisualKind = ActiveHotspotKind;
                _hotspotMat.color = GetHotspotColor(ActiveHotspotKind);
            }
            if (!_hotspotMarkerGo.activeSelf) _hotspotMarkerGo.SetActive(true);
            _hotspotMarkerGo.transform.position = ActiveHotspotPos + Vector3.up * 0.06f;
            float pulse = ActiveHotspotRadius * 2.0f + Mathf.Sin(Time.time * 3.4f) * 0.45f;
            _hotspotMarkerGo.transform.localScale = new Vector3(pulse, pulse, pulse);
            _hotspotMarkerGo.transform.Rotate(Vector3.forward, Time.deltaTime * 28f, Space.Self);
        }
    }

    public static Color GetHotspotColor(FishingHotspotKind kind) => kind switch
    {
        FishingHotspotKind.GoldenTreasure => new Color(1.00f, 0.84f, 0.22f, 0.90f),
        FishingHotspotKind.StormVortex => new Color(0.76f, 0.44f, 1.00f, 0.88f),
        _ => new Color(0.32f, 0.98f, 0.90f, 0.85f)
    };

    public static string GetHotspotLabel(FishingHotspotKind kind) => kind switch
    {
        FishingHotspotKind.GoldenTreasure => GameLocalization.T("Golden Treasure Ripple (1.5x Gold + Chests)", "วงสมบัติสีทอง (ราคา x1.5 + ลุ้นไอเทม)"),
        FishingHotspotKind.StormVortex => GameLocalization.T("Storm Surge Vortex (High Rare & Night Fish!)", "วงพายุสายฟ้า (โชคหายาก + ล่อปลากลางคืน!)"),
        _ => GameLocalization.T("Blue Fish School (+35% Luck, Fast Bite)", "วงฝูงปลาสีฟ้า (ตอดไว + โชค +35%)")
    };

    private void TrySpawnNextHotspot(long utcSlot = -1)
    {
        if (_waters.Count == 0) return;
        if (utcSlot < 0)
        {
            GetSyncedClockSeconds(out long wSec);
            utcSlot = ComputeHotspotUtcSlot(wSec);
        }
        var detRng = new System.Random(ComputeHotspotSeed(utcSlot));

        double kindRoll = detRng.NextDouble();
        FishingHotspotKind nextKind = kindRoll < 0.55
            ? FishingHotspotKind.School
            : (kindRoll < 0.80 ? FishingHotspotKind.GoldenTreasure : FishingHotspotKind.StormVortex);

        // เลือกบ่อน้ำกระจายตามพื้นที่ผิวน้ำจริง (ไม่กระจุกอยู่แค่ _waters[0])
        float totalArea = 0f;
        for (int i = 0; i < _waters.Count; i++)
        {
            if (_waters[i].go == null) continue;
            Bounds wb = _waters[i].bounds;
            totalArea += Mathf.Max(4f, wb.size.x * wb.size.z);
        }

        for (int attempt = 0; attempt < 36; attempt++)
        {
            WaterVolume chosen = _waters[0];
            if (totalArea > 0.1f && _waters.Count > 1)
            {
                float pick = (float)detRng.NextDouble() * totalArea;
                float accum = 0f;
                for (int i = 0; i < _waters.Count; i++)
                {
                    if (_waters[i].go == null) continue;
                    accum += Mathf.Max(4f, _waters[i].bounds.size.x * _waters[i].bounds.size.z);
                    if (pick <= accum)
                    {
                        chosen = _waters[i];
                        break;
                    }
                }
            }

            Bounds b = chosen.bounds;
            float rx = Mathf.Lerp(b.min.x + 2.5f, b.max.x - 2.5f, (float)detRng.NextDouble());
            float rz = Mathf.Lerp(b.min.z + 2.5f, b.max.z - 2.5f, (float)detRng.NextDouble());
            Vector3 cand = new Vector3(rx, b.center.y, rz);
            if (IsPointOverWaterRaw(cand, out float waterY, out _))
            {
                ActiveHotspotPos = new Vector3(rx, waterY, rz);
                ActiveHotspotKind = nextKind;
                ActiveHotspotRadius = nextKind == FishingHotspotKind.GoldenTreasure ? 4.2f : 4.6f;
                HasActiveHotspot = true;
                _activeHotspotSlot = utcSlot;
                return;
            }
        }
        // ล้างสถานะ Hotspot เก่าออกเพื่อไม่ให้วนยิง Raycast 36 เส้นทุกเฟรมเมื่อหาจุดไม่เจอ
        HasActiveHotspot = false;
        _activeHotspotSlot = utcSlot;
        _nextHotspotAttemptAt = Time.time + 5.0f;
    }

    public bool IsWaterCollider(Collider col)
    {
        if (col == null) return false;
        for (int i = 0; i < _waters.Count; i++)
        {
            if (_waters[i].col == col) return true;
        }
        return false;
    }

    private void BuildHotspotRingMarker()
    {
        _hotspotMarkerGo = GameObject.CreatePrimitive(PrimitiveType.Quad);
        _hotspotMarkerGo.name = "FishingHotspotRing";
        var col = _hotspotMarkerGo.GetComponent<Collider>();
        if (col != null) Destroy(col);
        _hotspotMarkerGo.transform.rotation = Quaternion.Euler(90f, 0f, 0f);

        const int sz = 128;
        _hotspotTex = new Texture2D(sz, sz, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
        var px = new Color[sz * sz];
        for (int y = 0; y < sz; y++)
        {
            for (int x = 0; x < sz; x++)
            {
                float u = (x / (sz - 1f)) * 2f - 1f;
                float v = (y / (sz - 1f)) * 2f - 1f;
                float d = Mathf.Sqrt(u * u + v * v);
                float outer = Mathf.Exp(-Mathf.Pow((d - 0.84f) * 14f, 2f));
                float inner = Mathf.Exp(-Mathf.Pow((d - 0.54f) * 12f, 2f)) * 0.65f;
                float a = Mathf.Clamp01(outer + inner);
                px[y * sz + x] = new Color(1f, 0.96f, 0.86f, a * 0.78f);
            }
        }
        _hotspotTex.SetPixels(px);
        _hotspotTex.Apply(false, true);

        Material baseUnlit = UrpMaterialHelper.GetUnlitTransparentMaterial();
        if (baseUnlit != null)
        {
            _hotspotMat = new Material(baseUnlit) { mainTexture = _hotspotTex, color = GetHotspotColor(ActiveHotspotKind) };
            UrpMaterialHelper.ConfigureUrpTransparent(_hotspotMat);
            _hotspotMat.color = GetHotspotColor(ActiveHotspotKind);
            _hotspotMat.renderQueue = 3020;
            _hotspotMarkerGo.GetComponent<Renderer>().sharedMaterial = _hotspotMat;
        }
    }

    public void CycleTimeForPreview()
    {
        // จำกัดเฉพาะโหมดเล่นคนเดียวเท่านั้น เพื่อป้องกันเวลาเพี้ยนไม่ตรงกับเพื่อนในห้อง Co-op
        if (IsOnlineMultiplayerSession()) return;
        long cur = (DateTimeOffset.UtcNow.ToUnixTimeSeconds() + (long)_cycleOffsetSeconds) % (long)CycleSeconds;
        if (cur < 180) _cycleOffsetSeconds += (185 - cur);
        else if (cur < 240) _cycleOffsetSeconds += (245 - cur);
        else _cycleOffsetSeconds += ((long)CycleSeconds - cur + 10);
    }

    public string GetTimeWeatherDisplayLabel()
    {
        string tLabel = CurrentTimeOfDay switch
        {
            FishingTimeOfDay.Dusk => GameLocalization.T("Dusk", "โพล้เพล้"),
            FishingTimeOfDay.Night => GameLocalization.T("Night", "กลางคืน"),
            _ => GameLocalization.T("Day", "กลางวัน")
        };
        string wLabel = CurrentWeather == FishingWeatherKind.Rain
            ? GameLocalization.T("Drizzle", "ละอองฝน")
            : GameLocalization.T("Clear", "ฟ้าใส");
        return $"{tLabel} • {wLabel}";
    }

    public string GetNextPhaseCountdownLabel()
    {
        string nextPhase = CurrentTimeOfDay switch
        {
            FishingTimeOfDay.Day => GameLocalization.T("Dusk", "โพล้เพล้"),
            FishingTimeOfDay.Dusk => GameLocalization.T("Night", "กลางคืน"),
            _ => GameLocalization.T("Day", "กลางวัน")
        };
        int mins = SecondsUntilNextPhase / 60;
        int secs = SecondsUntilNextPhase % 60;
        return GameLocalization.Tf("{0} in {1:00}:{2:00}", "{0} ใน {1:00}:{2:00}", nextPhase, mins, secs);
    }

    public void ScanSceneWaterMeshes()
    {
        _scanned = true;
        _waters.Clear();
        _shoreDistCache.Clear();
        for (int i = 0; i < _createdWaterProbeObjects.Count; i++)
        {
            if (_createdWaterProbeObjects[i] != null) Destroy(_createdWaterProbeObjects[i]);
        }
        _createdWaterProbeObjects.Clear();

        RegisterWaterObjectByName("Water_Unified_Plane", FishingZoneKind.Lake);
        RegisterWaterObjectByName("Water_Swamp_Unified", FishingZoneKind.Swamp);
        RegisterWaterObjectByName("GRP_02_Water", FishingZoneKind.Lake);
        RegisterWaterObjectByName("2_Water_River_Moat_Lake", FishingZoneKind.Lake);
        RegisterWaterObjectByName("2_Water_Swamp_Pools", FishingZoneKind.Swamp);
        RegisterWaterObjectByName("SwampWater", FishingZoneKind.Swamp);
        RegisterWaterObjectByName("MarshWater", FishingZoneKind.Swamp);

        // Plug-and-play fallback: หากเอาไปใส่ในแมพใหม่ที่ตั้งชื่อกลุ่มน้ำต่างออกไป ให้สแกนหาน้ำจาก Layer Water (4) หรือชื่อ Mesh อัตโนมัติ
        if (_waters.Count == 0)
            ScanFallbackWaterRenderers();
    }

    private void ScanFallbackWaterRenderers()
    {
        var allRenderers = FindObjectsByType<MeshRenderer>(FindObjectsInactive.Exclude);
        for (int i = 0; i < allRenderers.Length; i++)
        {
            MeshRenderer r = allRenderers[i];
            if (r == null || !r.enabled) continue;
            Bounds b = r.bounds;
            if (b.size.x < 4f || b.size.z < 4f) continue; // ข้ามน้ำพุเล็กๆ หรือ prop จิ๋ว

            string n = r.name.ToLowerInvariant();
            string p = r.transform.parent != null ? r.transform.parent.name.ToLowerInvariant() : string.Empty;
            if (n.Contains("fountain") || n.Contains("vfx") || n.Contains("particle") || n.Contains("splash") || n.Contains("probe"))
                continue;

            bool isWaterLayer = r.gameObject.layer == 4;
            bool isWaterName = n.Contains("water") || n.Contains("lake") || n.Contains("river") || n.Contains("pond")
                || n.Contains("swamp") || n.Contains("marsh") || n.Contains("ocean") || n.Contains("coast")
                || p.Contains("water") || p.Contains("lake") || p.Contains("river") || p.Contains("swamp");

            if (!isWaterLayer && !isWaterName) continue;

            FishingZoneKind kind = FishingZoneKind.Lake;
            if (n.Contains("swamp") || n.Contains("marsh") || p.Contains("swamp") || p.Contains("marsh"))
                kind = FishingZoneKind.Swamp;
            else if (n.Contains("deep") || p.Contains("deep"))
                kind = FishingZoneKind.Deep;
            else if (n.Contains("coast") || n.Contains("ocean") || n.Contains("sea") || p.Contains("coast") || p.Contains("ocean"))
                kind = FishingZoneKind.Coast;

            AddWaterRenderer(r, kind);
        }
    }

    private void RegisterWaterObjectByName(string objectName, FishingZoneKind kind)
    {
        GameObject go = GameObject.Find(objectName);
        if (go == null) return;
        var renderers = go.GetComponentsInChildren<MeshRenderer>(true);
        for (int i = 0; i < renderers.Length; i++)
        {
            if (renderers[i] != null)
                AddWaterRenderer(renderers[i], kind);
        }
    }

    private void AddWaterRenderer(Renderer r, FishingZoneKind kind)
    {
        if (r == null || r.gameObject == null) return;
        for (int i = 0; i < _waters.Count; i++)
        {
            if (_waters[i].go == r.gameObject) return;
        }

        var col = r.GetComponent<Collider>();
        if (col == null)
        {
            var mf = r.GetComponent<MeshFilter>();
            if (mf != null && mf.sharedMesh != null)
            {
                // สร้าง WaterProbeCollider บน Layer Water (4) + excludeLayers = ~0 เพื่อไม่ให้กลายเป็นพื้นแข็งขวางตัวละคร/กล้อง!
                var probeGo = new GameObject($"{r.name}_WaterProbeCollider");
                probeGo.layer = 4; // Water layer
                probeGo.transform.SetParent(r.transform, false);
                var mcProbe = probeGo.AddComponent<MeshCollider>();
                mcProbe.sharedMesh = mf.sharedMesh;
                mcProbe.excludeLayers = ~0;
                col = mcProbe;
                _createdWaterProbeObjects.Add(probeGo);
            }
        }
        else
        {
            if (col is BoxCollider || col is SphereCollider || col is CapsuleCollider || (col is MeshCollider mc && mc.convex))
                col.isTrigger = true;
            else
                col.excludeLayers = ~0;
        }
        _waters.Add(new WaterVolume
        {
            go = r.gameObject,
            col = col,
            bounds = r.bounds,
            kind = kind
        });
    }

    private bool IsPointOverWaterRaw(Vector3 worldPos, out float waterSurfaceY, out WaterVolume matchedWater)
    {
        if (!_scanned) ScanSceneWaterMeshes();

        for (int i = 0; i < _waters.Count; i++)
        {
            var w = _waters[i];
            if (w.go == null) continue;
            Bounds b = w.bounds;
            if (worldPos.x < b.min.x || worldPos.x > b.max.x || worldPos.z < b.min.z || worldPos.z > b.max.z)
                continue;

            Vector3 rayOrigin = new Vector3(worldPos.x, b.max.y + 8f, worldPos.z);
            float rayLen = Mathf.Max(24f, b.size.y + 18f);

            bool hitWater = false;
            float hitWaterY = b.center.y;

            if (w.col != null && w.col.Raycast(new Ray(rayOrigin, Vector3.down), out RaycastHit wHit, rayLen))
            {
                hitWater = true;
                hitWaterY = wHit.point.y;
            }
            else if (Physics.Raycast(rayOrigin, Vector3.down, out RaycastHit anyHit, rayLen, ~0, QueryTriggerInteraction.Collide))
            {
                if (anyHit.collider == w.col || anyHit.collider.transform.IsChildOf(w.go.transform))
                {
                    hitWater = true;
                    hitWaterY = anyHit.point.y;
                }
            }

            // Fallback สำหรับผืนน้ำแบบ Plane ชิ้นเดียว (เช่น Water_Unified_Plane) ที่ MeshCollider อาจหันหน้าเดียวหรือบางมาก
            if (!hitWater)
            {
                float fallbackGroundY = SandboxWorldSpawner.SampleGroundY(worldPos, b.center.y - 4f);
                if (fallbackGroundY < b.center.y - 0.05f)
                {
                    hitWater = true;
                    hitWaterY = b.center.y;
                }
            }

            if (!hitWater) continue;

            // เช็คว่าผิวน้ำสูงกว่าพื้นดินจริงตรงจุดนั้น (กันกรณีมุมฉาก Mesh Bounds กว้างคลุมชายหาดบนบก!)
            float groundY = SandboxWorldSpawner.SampleGroundY(worldPos, hitWaterY - 3f);
            if (groundY > hitWaterY + 0.25f)
                continue;

            waterSurfaceY = hitWaterY;
            matchedWater = w;
            return true;
        }

        waterSurfaceY = worldPos.y;
        matchedWater = default;
        return false;
    }

    /// <summary>
    /// ตรวจสอบว่าจุดที่ทุ่นลอยตกลงไปอยู่บนผิวน้ำจริงหรือไม่ และแยกแยะโซน Coast / Swamp / Lake / Deep
    /// </summary>
    public bool IsPointOverWater(Vector3 worldPos, out float waterSurfaceY, out FishingZoneKind zone)
    {
        if (!IsPointOverWaterRaw(worldPos, out float hitWaterY, out WaterVolume w))
        {
            waterSurfaceY = worldPos.y;
            zone = FishingZoneKind.Lake;
            return false;
        }

        waterSurfaceY = hitWaterY;
        float shoreDist = GetCachedShoreProximity(worldPos, hitWaterY);
        if (w.kind == FishingZoneKind.Swamp)
        {
            zone = shoreDist >= 13.5f ? FishingZoneKind.Deep : FishingZoneKind.Swamp;
            return true;
        }

        if (shoreDist >= 13.5f)
        {
            zone = FishingZoneKind.Deep;
        }
        else if (shoreDist <= 3.2f)
        {
            // แบ่งแนวริมฝั่งด้านตะวันตก/ใต้ (ใกล้พุ่มกกและแอ่งตื้น) เป็น Swamp เพื่อให้ปลาสายหนองน้ำออกได้จริงในฉาก
            bool isMarshyBank = worldPos.x < w.bounds.center.x || worldPos.z < w.bounds.center.z - w.bounds.extents.z * 0.25f;
            zone = isMarshyBank ? FishingZoneKind.Swamp : FishingZoneKind.Coast;
        }
        else
        {
            zone = w.kind;
        }
        return true;
    }

    private float GetCachedShoreProximity(Vector3 p, float waterY)
    {
        // แคชระยะห่างจากฝั่งเป็นกริด 2x2m เพื่อลด Raycast ระหว่างเล็งเบ็ดลง >90%
        int qx = Mathf.RoundToInt(p.x * 0.5f);
        int qz = Mathf.RoundToInt(p.z * 0.5f);
        long key = ((long)qx << 32) ^ (uint)qz;
        if (_shoreDistCache.TryGetValue(key, out float cached))
            return cached;

        if (_shoreDistCache.Count >= 768)
            _shoreDistCache.Clear();

        float bestShore = 20f;
        const int directions = 6;
        float stepDeg = (Mathf.PI * 2f) / directions;
        for (int a = 0; a < directions; a++)
        {
            float ang = a * stepDeg;
            Vector3 dir = new Vector3(Mathf.Cos(ang), 0f, Mathf.Sin(ang));
            // ตรวจ 4 ระยะ (2.8, 6.0, 10.0, 14.0m) -> สูงสุด 24 Raycasts ครั้งแรกแล้วจำแคชไว้
            for (int stepIdx = 0; stepIdx < 4; stepIdx++)
            {
                float d = stepIdx switch { 0 => 2.8f, 1 => 6.0f, 2 => 10.0f, _ => 14.0f };
                if (d >= bestShore) break;
                Vector3 sample = p + dir * d;
                float g = SandboxWorldSpawner.SampleGroundY(sample, waterY);
                if (g > waterY + 0.12f)
                {
                    bestShore = d;
                    break;
                }
            }
        }
        _shoreDistCache[key] = bestShore;
        return bestShore;
    }

    public Vector3 GetPrimaryLakeCenter()
    {
        if (!_scanned) ScanSceneWaterMeshes();
        for (int i = 0; i < _waters.Count; i++)
        {
            if (_waters[i].kind == FishingZoneKind.Lake && _waters[i].go != null)
                return _waters[i].bounds.center;
        }
        return _waters.Count > 0 && _waters[0].go != null ? _waters[0].bounds.center : new Vector3(18f, 0f, -35f);
    }

    /// <summary>
    /// หาจุดริมขอบน้ำฝั่งตะวันออก (ติดถนนดิน 2A_Continent_Dirt_Roads ตรงทางเข้าด้านขวาของทะเลสาบ 2_Water_River_Moat_Lake ตามรูปที่ 3) เพื่อวาง NPC คนเดียว
    /// </summary>
    public bool TryFindBestShorelineForNpc(Vector3 preferredAnchor, out Vector3 dryPos, out Vector3 lookAtWaterPos)
    {
        if (!_scanned) ScanSceneWaterMeshes();

        if (_waters.Count > 0 && _waters[0].go != null)
        {
            Bounds b = _waters[0].bounds;
            float waterY = b.center.y;

            Vector3 roadAnchor = new Vector3(b.max.x + 2f, waterY, b.center.z - b.extents.z * 0.15f);
            GameObject roadGo = GameObject.Find("2A_Continent_Dirt_Roads");
            Collider roadCol = roadGo != null ? (roadGo.GetComponent<Collider>() ?? roadGo.GetComponentInChildren<Collider>(true)) : null;

            Vector3 bestDry = Vector3.zero;
            Vector3 bestWater = b.center;
            float bestScore = float.MinValue;
            bool found = false;

            const int gridSteps = 22;
            float stepX = Mathf.Max(1.2f, b.size.x / gridSteps);
            float stepZ = Mathf.Max(1.2f, b.size.z / gridSteps);

            for (int gx = gridSteps / 2; gx <= gridSteps; gx++)
            {
                for (int gz = 0; gz <= gridSteps; gz++)
                {
                    Vector3 waterSample = new Vector3(b.min.x + gx * stepX, waterY, b.min.z + gz * stepZ);
                    if (!IsPointOverWaterRaw(waterSample, out float wy, out _)) continue;

                    for (int a = 0; a < 8; a++)
                    {
                        float ang = a * (Mathf.PI * 0.25f);
                        Vector3 toDry = new Vector3(Mathf.Cos(ang), 0f, Mathf.Sin(ang));
                        for (float d = 3.5f; d <= 16f; d += 3.0f)
                        {
                            Vector3 probe = new Vector3(waterSample.x + toDry.x * d, wy, waterSample.z + toDry.z * d);
                            if (IsPointOverWaterRaw(probe, out _, out _)) continue;

                            Vector3 dryCand = probe + toDry * 2.4f;
                            if (IsPointOverWaterRaw(dryCand, out _, out _)) break;

                            float gy = SandboxWorldSpawner.SampleGroundY(dryCand, wy + 0.6f);
                            if (gy >= wy + 0.05f && gy <= wy + 3.4f)
                            {
                                dryCand.y = gy;
                                float eastFactor = (dryCand.x - b.center.x);
                                float roadProximity;
                                if (roadCol != null)
                                {
                                    bool canExactClosest = roadCol is BoxCollider || roadCol is SphereCollider || roadCol is CapsuleCollider || (roadCol is MeshCollider rmc && rmc.convex);
                                    Vector3 nearestRoadPt = canExactClosest ? roadCol.ClosestPoint(dryCand) : roadCol.bounds.ClosestPoint(dryCand);
                                    roadProximity = -Mathf.Abs(Vector3.Distance(dryCand, nearestRoadPt) - 7.5f) * 2.2f;
                                }
                                else
                                {
                                    roadProximity = -Mathf.Abs(dryCand.z - roadAnchor.z) * 1.4f;
                                }
                                float southSideBias = dryCand.z <= b.center.z + 6f ? 18f : -22f;
                                float score = eastFactor * 1.5f + roadProximity + southSideBias;

                                if (score > bestScore)
                                {
                                    bestScore = score;
                                    bestDry = dryCand;
                                    bestWater = new Vector3(waterSample.x - toDry.x * 4f, wy, waterSample.z - toDry.z * 4f);
                                    found = true;
                                }
                            }
                            break;
                        }
                    }
                }
            }

            if (found)
            {
                dryPos = bestDry;
                lookAtWaterPos = bestWater;
                return true;
            }

            Vector3 eastFallback = new Vector3(b.max.x + 2.5f, waterY, b.center.z - b.extents.z * 0.25f);
            eastFallback.y = SandboxWorldSpawner.SampleGroundY(eastFallback, waterY);
            dryPos = eastFallback;
            lookAtWaterPos = b.center;
            return !IsPointOverWaterRaw(eastFallback, out _, out _);
        }

        dryPos = preferredAnchor + new Vector3(14f, 0f, -4f);
        dryPos.y = SandboxWorldSpawner.SampleGroundY(dryPos, preferredAnchor.y);
        lookAtWaterPos = dryPos + Vector3.right * 6f;
        return false;
    }
}

/// <summary>
/// จุดวางอีเวนต์ตกปลาลึกลับของลุงไคที่สามารถลากย้ายและปรับรัศมีได้ใน Scene View
/// </summary>
[ExecuteAlways]
public sealed class MysticFishingEventAnchor : MonoBehaviour
{
    public static MysticFishingEventAnchor Active { get; private set; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStaticState()
    {
        Active = null;
    }

    [Tooltip("รัศมีวงอีเวนต์ตกปลาลึกลับ (เมตร)")]
    [Range(2.0f, 12.0f)]
    public float eventRadius = 4.2f;

    private void OnEnable()
    {
        Active = this;
    }

    private void OnDisable()
    {
        if (Active == this)
            Active = null;
    }

    private void OnDrawGizmos()
    {
        float r = Mathf.Clamp(eventRadius, 2.0f, 12.0f);
        Vector3 c = transform.position;

        // วาดวงแหวนสีทอง-ม่วงแสดงขอบเขตอีเวนต์ตกปลาลึกลับใน Scene View
        const int segs = 48;
        Gizmos.color = new Color(0.95f, 0.72f, 0.25f, 0.95f);
        Vector3 prev = c + new Vector3(r, 0.08f, 0f);
        for (int i = 1; i <= segs; i++)
        {
            float ang = (i / (float)segs) * Mathf.PI * 2f;
            Vector3 next = c + new Vector3(Mathf.Cos(ang) * r, 0.08f, Mathf.Sin(ang) * r);
            Gizmos.DrawLine(prev, next);
            prev = next;
        }

        Gizmos.color = new Color(0.75f, 0.42f, 1.0f, 0.85f);
        float innerR = r * 0.65f;
        prev = c + new Vector3(innerR, 0.08f, 0f);
        for (int i = 1; i <= segs; i++)
        {
            float ang = (i / (float)segs) * Mathf.PI * 2f;
            Vector3 next = c + new Vector3(Mathf.Cos(ang) * innerR, 0.08f, Mathf.Sin(ang) * innerR);
            Gizmos.DrawLine(prev, next);
            prev = next;
        }

        Gizmos.color = new Color(1.0f, 0.82f, 0.30f, 0.95f);
        Gizmos.DrawSphere(c + Vector3.up * 0.25f, 0.35f);
        Gizmos.DrawLine(c, c + Vector3.up * 2.2f);
    }
}
