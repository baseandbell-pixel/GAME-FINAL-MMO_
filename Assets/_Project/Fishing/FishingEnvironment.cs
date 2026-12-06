using System;
using System.Collections.Generic;
using UnityEngine;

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
    private bool _scanned;

    // วงจรเวลา 1 รอบ = 6 นาทีจริง (Day 3m -> Dusk 1m -> Night 2m) — ปิดฝน/หิมะถาวรเพื่อความสบายตา
    private const float CycleSeconds = 360f;
    private float _cycleOffsetSeconds;

    public FishingTimeOfDay CurrentTimeOfDay { get; private set; } = FishingTimeOfDay.Day;
    public FishingWeatherKind CurrentWeather { get; private set; } = FishingWeatherKind.Clear;
    public bool HasAnyWater => _waters.Count > 0;

    // วงน้ำฝูงปลากระโดดสุ่ม (Fishing Hotspot) — ซิงก์ตำแหน่งเดียวกันข้ามเครื่อง Co-op ด้วย UTC Time Slot
    public bool HasActiveHotspot { get; private set; }
    public Vector3 ActiveHotspotPos { get; private set; }
    public float ActiveHotspotRadius { get; private set; } = 4.2f;
    private long _activeHotspotSlot = -1;
    private GameObject _hotspotMarkerGo;
    private Material _hotspotMat;
    private Texture2D _hotspotTex;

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
        _cycleOffsetSeconds = 40f; // เริ่มต้นตอนกลางวันสว่างสดใส
    }

    private void OnDestroy()
    {
        if (_hotspotMarkerGo != null) Destroy(_hotspotMarkerGo);
        if (_hotspotMat != null) Destroy(_hotspotMat);
        if (_hotspotTex != null) Destroy(_hotspotTex);
        if (Instance == this) Instance = null;
    }

    private void Start()
    {
        ScanSceneWaterMeshes();
        AnglerNpcInteractable.EnsureAnglerAtWaterfront(SafeZone.Instance != null ? SafeZone.Instance.Center : Vector3.zero);
        TrySpawnNextHotspot();
    }

    private float _rescanCooldown;

    private void Update()
    {
        if (!_scanned || _waters.Count == 0)
        {
            _rescanCooldown -= Time.deltaTime;
            if (_rescanCooldown <= 0f)
            {
                _rescanCooldown = 2.0f;
                ScanSceneWaterMeshes();
                if (_waters.Count > 0 && !AnglerNpcInteractable.HasPlacedWaterfrontOutposts)
                    AnglerNpcInteractable.EnsureAnglerAtWaterfront(SafeZone.Instance != null ? SafeZone.Instance.Center : Vector3.zero);
            }
        }

        // คำนวณเวลาในโลกเกมซิงก์ตามนาฬิกา UTC (ปิดสภาพอากาศฝน/หิมะถาวรตามที่ผู้เล่นสั่ง)
        long unixSec = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        float cyc = (float)((unixSec + (long)_cycleOffsetSeconds) % (long)CycleSeconds);
        CurrentTimeOfDay = cyc < 180f
            ? FishingTimeOfDay.Day
            : (cyc < 240f ? FishingTimeOfDay.Dusk : FishingTimeOfDay.Night);
        CurrentWeather = FishingWeatherKind.Clear;

        UpdateHotspotVisualAndLifecycle();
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

    private void UpdateHotspotVisualAndLifecycle()
    {
        if (_waters.Count == 0) return;

        long curSlot = ComputeHotspotUtcSlot(DateTimeOffset.UtcNow.ToUnixTimeSeconds());
        if (!HasActiveHotspot || curSlot != _activeHotspotSlot)
            TrySpawnNextHotspot(curSlot);

        if (!HasActiveHotspot) return;

        if (_hotspotMarkerGo == null)
            BuildHotspotRingMarker();

        if (_hotspotMarkerGo != null)
        {
            if (!_hotspotMarkerGo.activeSelf) _hotspotMarkerGo.SetActive(true);
            _hotspotMarkerGo.transform.position = ActiveHotspotPos + Vector3.up * 0.06f;
            float pulse = ActiveHotspotRadius * 2.0f + Mathf.Sin(Time.time * 3.4f) * 0.45f;
            _hotspotMarkerGo.transform.localScale = new Vector3(pulse, pulse, pulse);
            _hotspotMarkerGo.transform.Rotate(Vector3.forward, Time.deltaTime * 28f, Space.Self);
        }
    }

    private void TrySpawnNextHotspot(long utcSlot = -1)
    {
        if (_waters.Count == 0) return;
        Bounds b = _waters[0].bounds;
        if (utcSlot < 0) utcSlot = ComputeHotspotUtcSlot(DateTimeOffset.UtcNow.ToUnixTimeSeconds());
        var detRng = new System.Random(ComputeHotspotSeed(utcSlot));

        for (int attempt = 0; attempt < 32; attempt++)
        {
            float rx = Mathf.Lerp(b.min.x + 4f, b.max.x - 4f, (float)detRng.NextDouble());
            float rz = Mathf.Lerp(b.min.z + 4f, b.max.z - 4f, (float)detRng.NextDouble());
            Vector3 cand = new Vector3(rx, b.center.y, rz);
            if (IsPointOverWater(cand, out float waterY, out _))
            {
                ActiveHotspotPos = new Vector3(rx, waterY, rz);
                ActiveHotspotRadius = 4.2f;
                HasActiveHotspot = true;
                _activeHotspotSlot = utcSlot;
                return;
            }
        }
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
                px[y * sz + x] = new Color(1f, 0.90f, 0.38f, a * 0.72f);
            }
        }
        _hotspotTex.SetPixels(px);
        _hotspotTex.Apply(false, true);

        Shader s = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Sprites/Default");
        _hotspotMat = new Material(s) { mainTexture = _hotspotTex, color = new Color(0.32f, 0.98f, 0.90f, 0.85f) };
        if (_hotspotMat.HasProperty("_Surface")) _hotspotMat.SetFloat("_Surface", 1f);
        if (_hotspotMat.HasProperty("_SrcBlend")) _hotspotMat.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
        if (_hotspotMat.HasProperty("_DstBlend")) _hotspotMat.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
        if (_hotspotMat.HasProperty("_ZWrite")) _hotspotMat.SetInt("_ZWrite", 0);
        _hotspotMat.renderQueue = 3000;

        _hotspotMarkerGo.GetComponent<Renderer>().sharedMaterial = _hotspotMat;
    }

    public void SetWeather(FishingWeatherKind weather, float duration = 95f)
    {
        CurrentWeather = FishingWeatherKind.Clear;
    }

    /// <summary>สลับช่วงเวลาในบ่อ (ใช้ทดสอบหรือใช้จากเมนู/ปุ่มจำลองอากาศ)</summary>
    public void CycleTimeForPreview()
    {
        long unixSec = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        float cur = (float)((unixSec + (long)_cycleOffsetSeconds) % (long)CycleSeconds);
        if (cur < 180f) _cycleOffsetSeconds += (185f - cur);
        else if (cur < 240f) _cycleOffsetSeconds += (245f - cur);
        else _cycleOffsetSeconds += (CycleSeconds - cur + 10f);
    }

    public string GetTimeWeatherDisplayLabel()
    {
        string tLabel = CurrentTimeOfDay switch
        {
            FishingTimeOfDay.Dusk => GameLocalization.T("Dusk", "โพล้เพล้"),
            FishingTimeOfDay.Night => GameLocalization.T("Night", "กลางคืน"),
            _ => GameLocalization.T("Day", "กลางวัน")
        };
        return $"{tLabel} • {GameLocalization.T("Clear", "ฟ้าใส")}";
    }

    public void ScanSceneWaterMeshes()
    {
        _scanned = true;
        _waters.Clear();

        // ตกปลาได้เฉพาะทะเลสาบ 2_Water_River_Moat_Lake (รูปที่ 2) เท่านั้น! ที่อื่นห้ามตก
        RegisterWaterObjectByName("2_Water_River_Moat_Lake", FishingZoneKind.Lake);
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
        var col = r.GetComponent<Collider>();
        if (col == null) col = r.gameObject.AddComponent<MeshCollider>();
        // Unity PhysX ไม่อนุญาตให้ตั้ง isTrigger=true บน non-convex MeshCollider
        if (col is BoxCollider || col is SphereCollider || col is CapsuleCollider || (col is MeshCollider mc && mc.convex))
            col.isTrigger = true;
        _waters.Add(new WaterVolume
        {
            go = r.gameObject,
            col = col,
            bounds = r.bounds,
            kind = kind
        });
    }

    /// <summary>
    /// ตรวจสอบว่าจุดที่ทุ่นลอยตกลงไปอยู่บนผิวน้ำจริงหรือไม่ (เทียบกับ 2_Water_River_Moat_Lake / 2_Water_Swamp_Pools + พื้นดิน)
    /// </summary>
    public bool IsPointOverWater(Vector3 worldPos, out float waterSurfaceY, out FishingZoneKind zone)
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

            if (!hitWater) continue;

            // เช็คว่าผิวน้ำสูงกว่าพื้นดินจริงตรงจุดนั้น (กันกรณีมุมฉาก Mesh Bounds กว้างคลุมชายหาดบนบก!)
            float groundY = SandboxWorldSpawner.SampleGroundY(worldPos, hitWaterY - 3f);
            if (groundY > hitWaterY + 0.15f)
                continue;

            waterSurfaceY = hitWaterY;
            // ถ้าระยะห่างจากฝั่ง/ขอบน้ำมาก (> 14m จากขอบบ่อ) จัดเป็นโซน Deep!
            float shoreDist = EstimateShoreProximity(w, worldPos, hitWaterY);
            zone = shoreDist >= 13.5f
                ? FishingZoneKind.Deep
                : (shoreDist <= 2.8f && w.kind == FishingZoneKind.Lake ? FishingZoneKind.Coast : w.kind);
            return true;
        }

        waterSurfaceY = worldPos.y;
        zone = FishingZoneKind.Lake;
        return false;
    }

    private static float EstimateShoreProximity(WaterVolume w, Vector3 p, float waterY)
    {
        float bestShore = 20f;
        for (int a = 0; a < 8; a++)
        {
            float ang = a * (Mathf.PI * 0.25f);
            Vector3 dir = new Vector3(Mathf.Cos(ang), 0f, Mathf.Sin(ang));
            for (float d = 2.5f; d <= 16f; d += 2.5f)
            {
                Vector3 sample = p + dir * d;
                float g = SandboxWorldSpawner.SampleGroundY(sample, waterY);
                if (g > waterY + 0.12f)
                {
                    if (d < bestShore) bestShore = d;
                    break;
                }
            }
        }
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

            // จุดอ้างอิงถนนดินที่เชื่อมกับปลายฝั่งขวา (+X) ของทะเลสาบตามรูปที่ 3
            Vector3 roadAnchor = new Vector3(b.max.x + 2f, waterY, b.center.z - b.extents.z * 0.15f);
            GameObject roadGo = GameObject.Find("2A_Continent_Dirt_Roads");
            Collider roadCol = roadGo != null ? (roadGo.GetComponent<Collider>() ?? roadGo.GetComponentInChildren<Collider>(true)) : null;

            Vector3 bestDry = Vector3.zero;
            Vector3 bestWater = b.center;
            float bestScore = float.MinValue;
            bool found = false;

            const int gridSteps = 22;
            float stepX = Mathf.Max(4f, b.size.x / gridSteps);
            float stepZ = Mathf.Max(4f, b.size.z / gridSteps);

            for (int gx = gridSteps / 2; gx <= gridSteps; gx++)
            {
                for (int gz = 0; gz <= gridSteps; gz++)
                {
                    Vector3 waterSample = new Vector3(b.min.x + gx * stepX, waterY, b.min.z + gz * stepZ);
                    if (!IsPointOverWater(waterSample, out float wy, out _)) continue;

                    // มองหาฝั่งแห้งทางด้านขวา/ล่างขวา (+X, -Z) ตรงขอบหญ้าสีเขียวติดถนนและหาดทรายตามรูปที่ 3
                    for (int a = 0; a < 8; a++)
                    {
                        float ang = a * (Mathf.PI * 0.25f);
                        Vector3 toDry = new Vector3(Mathf.Cos(ang), 0f, Mathf.Sin(ang));
                        for (float d = 3.5f; d <= 16f; d += 3.0f)
                        {
                            Vector3 probe = new Vector3(waterSample.x + toDry.x * d, wy, waterSample.z + toDry.z * d);
                            if (IsPointOverWater(probe, out _, out _)) continue;

                            Vector3 dryCand = probe + toDry * 2.4f;
                            if (IsPointOverWater(dryCand, out _, out _)) break;

                            float gy = SandboxWorldSpawner.SampleGroundY(dryCand, wy + 0.6f);
                            if (gy >= wy + 0.05f && gy <= wy + 3.4f)
                            {
                                dryCand.y = gy;
                                // ให้คะแนนสูงสุดกับขอบหญ้าฝั่งตะวันออก (+X) ที่ใกล้หัวถนนเชื่อมฝั่งขวาและอยู่ขอบล่างของหัวถนน (ตรงกับรูปที่ 3)
                                float eastFactor = (dryCand.x - b.center.x);
                                float roadProximity = roadCol != null
                                    ? -Mathf.Abs(Vector3.Distance(dryCand, roadCol.ClosestPoint(dryCand)) - 7.5f) * 2.2f
                                    : -Mathf.Abs(dryCand.z - roadAnchor.z) * 1.4f;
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
            return false;
        }

        dryPos = preferredAnchor + new Vector3(14f, 0f, -4f);
        dryPos.y = SandboxWorldSpawner.SampleGroundY(dryPos, preferredAnchor.y);
        lookAtWaterPos = dryPos + Vector3.right * 6f;
        return false;
    }
}
