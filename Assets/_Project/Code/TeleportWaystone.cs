using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;

/// <summary>
/// ระบบหินเทเลพอร์ต (Where Winds Meet–style Teleport Waystone):
///   - วางกระจายไว้ตามจุดสำคัญทั่วแผนที่ FinalTestv1 โดยเริ่มต้นยังไม่ปลดล็อก
///   - ผู้เล่นต้องเดินไปค้นพบแล้วกด [E] เพื่อบันทึก/ปลดล็อกหิน (Attune) -> เซฟลง PlayerSaveManager &amp; Firestore อัตโนมัติ
///   - เมื่อปลดล็อกแล้ว สามารถวาร์ปข้ามจุดได้ 2 ช่องทาง:
///       1. คลิกที่ไอคอนหินบนแผนที่ใหญ่ [M] (World Map)
///       2. กด [E] ที่หินที่ปลดล็อกแล้วเพื่อเปิดหน้าต่าง Fast Travel UI
///   - เมื่อผู้เล่นตาย สามารถใช้หินที่ปลดล็อกแล้วใกล้ที่สุดเป็นจุดเกิดใหม่แทนการเดินไกลจากเมือง
/// </summary>
[DisallowMultipleComponent]
public sealed class TeleportWaystone : MonoBehaviour, IWorldInteractable
{
    public static readonly List<TeleportWaystone> All = new List<TeleportWaystone>();
    private static readonly HashSet<string> s_unlockedIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

    public static event Action<TeleportWaystone> WaystoneUnlocked;
    public static event Action WaystoneStateChanged;

    private static float s_lastFastTravelTime = -100f;
    private static float s_lastCooldownToastTime = -100f;
    public const float FastTravelCooldownSeconds = 4.0f;
    public static float FastTravelCooldownRemaining => Mathf.Max(0f, (s_lastFastTravelTime + FastTravelCooldownSeconds) - Time.unscaledTime);
    public static bool IsFastTravelOnCooldown => FastTravelCooldownRemaining > 0.05f;
    private static readonly int s_baseColorId = Shader.PropertyToID("_BaseColor");
    private static readonly int s_colorId = Shader.PropertyToID("_Color");
    private static MaterialPropertyBlock s_mpb;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStaticFastTravelState()
    {
        s_lastFastTravelTime = -100f;
        s_lastCooldownToastTime = -100f;
    }

    [Header("Waystone Identity")]
    [Tooltip("รหัสเฉพาะของหินเทเลพอร์ต (ใช้บันทึกในไฟล์เซฟและ Firestore ห้ามซ้ำกัน)")]
    [SerializeField] private string waystoneId = "waystone_city_plaza";
    [Tooltip("ชื่อจุดวาร์ปที่แสดงบนแผนที่และหน้าต่าง Fast Travel")]
    [SerializeField] private string displayName = "City Plaza Waystone";
    [Tooltip("คำอธิบายพื้นที่ใกล้เคียง เช่น Lv.1-3 Slimes หรือ Boss Citadel")]
    [SerializeField] private string regionSubtitle = "Safe Haven";

    [Header("Interaction & Arrival")]
    [Min(1.5f)] [SerializeField] private float interactRadius = 3.8f;
    [Tooltip("ระยะห่างหน้าหินเวลาวาร์ปมาลง เพื่อไม่ให้ติดอยู่ในเสาหิน")]
    [SerializeField] private Vector3 arrivalLocalOffset = new Vector3(0f, 0.1f, 2.6f);
    [Tooltip("จุด Spawn เฉพาะของ Waypoint 3D ในแผนที่ใหม่ (หากมีจะใช้พิกัดนี้แทน arrivalLocalOffset)")]
    [SerializeField] private Transform customArrivalPoint;

    [Header("Optional Visual References (Auto-Wired in Prefab)")]
    [SerializeField] private Renderer crystalRenderer;
    [SerializeField] private Renderer ringRenderer;
    [SerializeField] private Light waystoneLight;
    [SerializeField] private TextMeshPro worldLabel;
    [SerializeField] private Transform floatingCrystal;
    [Tooltip("คง Material เดิมของโมเดล 3D Waypoint (ไม่แทนที่ด้วย Unlit สีเดียวเมื่อเป็นโมเดลหลาย Submesh)")]
    [SerializeField] private bool preserveMeshMaterials;

    public string WaystoneId => waystoneId;
    public string DisplayName => string.IsNullOrWhiteSpace(displayName) ? waystoneId : displayName;
    public string RegionSubtitle => regionSubtitle ?? string.Empty;
    public bool IsUnlocked => IsWaystoneUnlocked(waystoneId);

    // ---- IWorldInteractable ----
    public InteractionChannel Channel => InteractionChannel.PickupOrChest;
    public int PriorityBias => 2; // ต่ำกว่าของตก (0) และหีบสมบัติ (1) เพื่อไม่ให้หินวาร์ปแย่งปุ่มเก็บของ
    public float InteractionRange => interactRadius;
    public Vector3 InteractionWorldPosition => floatingCrystal != null
        ? new Vector3(floatingCrystal.position.x, transform.position.y, floatingCrystal.position.z)
        : transform.position;

    public bool CanInteractNow(PlayerCombat player)
    {
        return isActiveAndEnabled && player != null && player.IsSpawned && !player.IsDead;
    }

    /// <summary>
    /// ค่าปลดล็อกแท่นวาร์ปตามระยะทางจากเมืองหลัก: ใกล้ (<=150m) = 1,000 G, กลาง (<=330m) = 3,000 G, ไกล (>330m) = 5,000 G
    /// </summary>
    public int GetUnlockGoldCost()
    {
        Vector3 hubPos = SafeZone.Instance != null ? SafeZone.Instance.Center : Vector3.zero;
        for (int i = 0; i < All.Count; i++)
        {
            var w = All[i];
            if (w == null) continue;
            string idLow = w.waystoneId != null ? w.waystoneId.ToLowerInvariant() : string.Empty;
            if (idLow.Contains("capital") || idLow.Contains("city") || idLow.Contains("plaza"))
            {
                hubPos = w.transform.position;
                break;
            }
        }

        Vector3 diff = transform.position - hubPos;
        diff.y = 0f;
        float dist = diff.magnitude;
        if (dist <= 150f) return 1000;
        if (dist <= 330f) return 3000;
        return 5000;
    }

    public string GetPromptLabel(PlayerCombat player)
    {
        if (IsUnlocked)
            return GameLocalization.Tf("Fast Travel  •  {0}", "วาร์ปเดินทาง  •  {0}", DisplayName);
        int cost = GetUnlockGoldCost();
        return GameLocalization.Tf(
            "Unlock Waystone  •  {0}  ({1:N0} G)",
            "ปลดล็อกจุดวาร์ป  •  {0}  ({1:N0} G)",
            DisplayName, cost);
    }

    public Color GetPromptAccentColor(PlayerCombat player)
    {
        return IsUnlocked
            ? new Color(0.28f, 0.96f, 0.78f, 1f)
            : new Color(1.00f, 0.84f, 0.32f, 1f);
    }

    public void ExecuteInteraction(PlayerCombat player)
    {
        if (player == null || !player.IsSpawned || player.IsDead) return;

        if (!IsUnlocked)
        {
            int cost = GetUnlockGoldCost();
            if (player.NetworkGold < cost)
            {
                PlayerStatusHud.Instance?.ShowToast(
                    GameLocalization.Tf(
                        "Not enough Gold! Need {0:N0} G to unlock {1}.",
                        "เงินไม่พอ! ต้องใช้ {0:N0} G เพื่อปลดล็อกจุดวาร์ป {1}",
                        cost, DisplayName),
                    new Color(1f, 0.36f, 0.30f),
                    3.0f);
                return;
            }

            if (!player.TrySpendGold(cost))
                return;

            UnlockWaystone(waystoneId, saveImmediately: true);
            PlayerStatusHud.Instance?.ShowToast(
                GameLocalization.Tf(
                    "Waystone Unlocked: {0}! (-{1:N0} G • Fast Travel via [M] Map or [E])",
                    "ปลดล็อกจุดวาร์ป {0} แล้ว! (-{1:N0} G • วาร์ปได้จากแผนที่ [M] หรือกด [E])",
                    DisplayName, cost),
                new Color(0.32f, 0.98f, 0.76f),
                3.4f);
            FloatingDamagePopup.SpawnWarning(
                transform.position + Vector3.up * 3.1f,
                $"WAYSTONE UNLOCKED! (-{cost:N0} G)",
                new Color(0.30f, 0.98f, 0.78f, 1f));
        }
        else
        {
            // เปิดหน้าต่าง Fast Travel uGUI เพื่อเลือกวาร์ปไปยังหินอื่นที่ปลดล็อกไว้แล้ว
            WaystoneFastTravelUI.OpenFromWaystone(this);
        }
    }

    private Vector3 _crystalBaseLocalPos;
    private bool _capturedCrystalPos;
    private Vector3 _labelBaseLocalPos;
    private Vector3 _labelBaseLocalScale = Vector3.one;
    private bool _capturedLabelBase;
    private const float WaystoneMarkerMaxDist = 110f;
    private const float WaystoneMarkerFadeStart = 84f;

    private void Awake()
    {
        AutoBindVisualReferences();
        SyncTransformToDetachedModelIfNeeded();
    }

    private void OnEnable()
    {
        if (!All.Contains(this)) All.Add(this);
        InteractionManager.Register(this);
        WaystoneStateChanged += RefreshVisualState;
        AutoBindVisualReferences();
        SyncTransformToDetachedModelIfNeeded();
        RefreshVisualState();
    }

    /// <summary>
    /// หากแท่นวาร์ปนี้เชื่อมกับโมเดล 3D Waypoint ที่อยู่นอกลูกของตัวเอง (เช่น Waypoint_01..14 ใน MMORPG_Map_V4_Final)
    /// ให้ซิงก์ตำแหน่งฐาน (BeaconRing / WorldLabel / Map Icon / ระยะกด E) ตามโมเดล 3D จริงเสมอแม้ถูกย้ายตำแหน่งในฉาก
    /// </summary>
    private void SyncTransformToDetachedModelIfNeeded()
    {
        if (floatingCrystal == null || floatingCrystal.IsChildOf(transform)) return;
        Transform modelRoot = floatingCrystal.parent;
        if (modelRoot == null) return;

        Transform baseTr = null;
        for (int i = 0; i < modelRoot.childCount; i++)
        {
            Transform ch = modelRoot.GetChild(i);
            if (ch != null && ch.name.IndexOf("_Base", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                baseTr = ch;
                break;
            }
        }
        if (baseTr == null) baseTr = modelRoot;

        Vector3 targetPos = baseTr.position;
        Renderer baseRend = baseTr.GetComponentInChildren<Renderer>(false);
        if (baseRend != null && baseRend.enabled && baseRend.gameObject.activeInHierarchy && baseRend.bounds.size.sqrMagnitude > 0.0001f)
            targetPos = new Vector3(baseRend.bounds.center.x, baseRend.bounds.min.y, baseRend.bounds.center.z);

        if ((transform.position - targetPos).sqrMagnitude > 0.25f)
            transform.position = targetPos;
    }

    private void Start()
    {
        // รีเฟรชราคาปลดล็อกอีกครั้งหลัง Waystone ทั้งฉากและ SafeZone ลงทะเบียนครบแล้ว (ป้องกันคำนวณระยะจาก Vector3.zero)
        RefreshVisualState();
    }

    private void OnDisable()
    {
        All.Remove(this);
        InteractionManager.Unregister(this);
        WaystoneStateChanged -= RefreshVisualState;
    }

    private void Update()
    {
        if (floatingCrystal != null)
        {
            if (!_capturedCrystalPos)
            {
                _crystalBaseLocalPos = floatingCrystal.localPosition;
                _capturedCrystalPos = true;
            }
            float bobSpeed = IsUnlocked ? 2.4f : 1.0f;
            float bobAmp = IsUnlocked ? 0.18f : 0.06f;
            float spinSpeed = IsUnlocked ? 75f : 18f;
            floatingCrystal.localPosition = _crystalBaseLocalPos + Vector3.up * (Mathf.Sin(Time.time * bobSpeed + transform.position.x) * bobAmp);
            floatingCrystal.Rotate(0f, spinSpeed * Time.deltaTime, 0f, Space.World);
        }

        var cam = MultiplayerPerformanceManager.CachedMainCamera;
        if (worldLabel != null && cam != null)
        {
            if (!_capturedLabelBase)
            {
                _labelBaseLocalPos = worldLabel.transform.localPosition;
                _labelBaseLocalScale = worldLabel.transform.localScale;
                worldLabel.outlineWidth = 0.22f;
                worldLabel.outlineColor = new Color32(10, 8, 6, 235);
                _capturedLabelBase = true;
            }

            float dist = Vector3.Distance(cam.transform.position, transform.position);
            bool visible = !GameplayInput.IsBlocked && dist <= WaystoneMarkerMaxDist;
            if (worldLabel.enabled != visible)
                worldLabel.enabled = visible;

            if (visible)
            {
                // ใกล้ (<= 10m): คงขนาดกะทัดรัดไม่ใหญ่เกินเสาหิน / กลาง-ไกล: ขยายชัดขึ้นจนถึง 110m แล้วค่อยจางหาย
                float scaleMult = dist <= 10f
                    ? 0.88f
                    : Mathf.Clamp(0.88f + (dist - 10f) * 0.030f, 0.88f, 3.10f);
                float extraLift = dist <= 10f
                    ? 0f
                    : Mathf.Clamp((dist - 10f) * 0.022f, 0f, 1.85f);

                worldLabel.transform.localPosition = _labelBaseLocalPos + Vector3.up * extraLift;
                worldLabel.transform.localScale = _labelBaseLocalScale * scaleMult;
                worldLabel.transform.rotation = cam.transform.rotation;

                float alpha = dist > WaystoneMarkerFadeStart
                    ? Mathf.Clamp01(1f - (dist - WaystoneMarkerFadeStart) / (WaystoneMarkerMaxDist - WaystoneMarkerFadeStart))
                    : 1f;
                if (Mathf.Abs(worldLabel.alpha - alpha) > 0.01f)
                    worldLabel.alpha = alpha;
            }
        }
    }

    public Vector3 GetSafeArrivalPosition()
    {
        Vector3 baseCenter = InteractionWorldPosition;
        // ใช้ customArrivalPoint เฉพาะเมื่ออยู่ใกล้ตัวเสาวาร์ปจริง (<= 10m) เพื่อกัน SpawnPoint ที่หลุดตำแหน่งดีดผู้เล่นไปที่อื่น
        bool validCustomArrival = customArrivalPoint != null && PlanarDistSq(customArrivalPoint.position, baseCenter) <= 10f * 10f;
        Vector3 primary = validCustomArrival
            ? customArrivalPoint.position
            : baseCenter + transform.TransformDirection(arrivalLocalOffset);

        // ทดลองจุดลงหลักและวงรอบๆ เสาวาร์ป เพื่อไม่ให้วาร์ปไปซ้อนทับผู้เล่นคนอื่นใน Co-op หรือติดขอบฐานหิน/แท่นบอส/ขอบบ่อน้ำ!
        Vector3[] candidates =
        {
            primary,
            baseCenter + transform.forward * 3.4f,
            baseCenter + transform.right * 3.4f,
            baseCenter - transform.right * 3.4f,
            baseCenter - transform.forward * 3.4f,
            baseCenter + (transform.forward + transform.right).normalized * 3.8f,
            baseCenter + (transform.forward - transform.right).normalized * 3.8f,
            baseCenter + (-transform.forward + transform.right).normalized * 3.8f,
            baseCenter + (-transform.forward - transform.right).normalized * 3.8f,
            baseCenter + transform.forward * 4.8f,
            baseCenter + transform.right * 4.8f,
            baseCenter - transform.right * 4.8f,
            baseCenter - transform.forward * 4.8f,
            baseCenter + (transform.forward + transform.right).normalized * 5.2f,
            baseCenter + (transform.forward - transform.right).normalized * 5.2f,
            baseCenter + (-transform.forward + transform.right).normalized * 5.2f,
            baseCenter + (-transform.forward - transform.right).normalized * 5.2f,
            baseCenter + transform.forward * 6.2f,
            baseCenter - transform.forward * 6.2f,
            baseCenter + transform.right * 6.2f,
            baseCenter - transform.right * 6.2f
        };

        PlayerCombat local = PlayerCombat.Local;
        float refY = transform.position.y;

        for (int i = 0; i < candidates.Length; i++)
        {
            Vector3 c = candidates[i];
            // ต้องชนพื้นแข็งจริงเท่านั้น (ห้ามใช้ค่า fallback ที่ไม่มีพื้นรองรับ!)
            if (!SandboxWorldSpawner.TrySampleGroundY(c, refY + 0.5f, out float gy)) continue;
            if (Mathf.Abs(gy - refY) > 6f) continue;
            if (FishingEnvironment.Instance != null && FishingEnvironment.Instance.IsPointOverWater(new Vector3(c.x, gy, c.z), out _, out _))
                continue;
            Vector3 pos = new Vector3(c.x, gy + 0.15f, c.z);

            // ข้ามจุดที่มีผู้เล่นคนอื่นยืนอยู่แล้ว (ป้องกันวาร์ปซ้อนตัวกันแล้วค้างลอยกลางอากาศ!)
            bool occupiedByPlayer = false;
            for (int p = 0; p < PlayerCombat.All.Count; p++)
            {
                var other = PlayerCombat.All[p];
                if (other == null || other == local || !other.IsSpawned) continue;
                Vector3 dp = other.transform.position - pos;
                dp.y = 0f;
                if (dp.sqrMagnitude < 1.5f * 1.5f)
                {
                    occupiedByPlayer = true;
                    break;
                }
            }
            if (occupiedByPlayer) continue;

            // ข้ามจุดที่ทับกับฐานเสาวาร์ป แท่นบอส ขอบบ่อน้ำ หรือหิน/กำแพง (ตรวจตั้งแต่ระดับ gy+0.10m ถึง gy+2.22m ครอบคลุมฐานเตี้ยด้วย!)
            Collider[] hits = Physics.OverlapCapsule(
                new Vector3(c.x, gy + 0.52f, c.z),
                new Vector3(c.x, gy + 1.80f, c.z),
                0.42f,
                ~0,
                QueryTriggerInteraction.Ignore);
            bool blocked = false;
            for (int h = 0; h < hits.Length; h++)
            {
                Collider col = hits[h];
                if (col == null || col is TerrainCollider) continue;
                if (local != null && col.transform.IsChildOf(local.transform)) continue;
                if (MonsterEnemyNPC.IsWalkableGroundMeshName(col.name) && col.GetComponentInParent<TeleportWaystone>() == null) continue;
                blocked = true;
                break;
            }
            if (!blocked)
                return pos;
        }

        if (SandboxWorldSpawner.TrySampleGroundY(primary, refY + 0.8f, out float fallbackY))
            return new Vector3(primary.x, fallbackY + 0.22f, primary.z);

        if (SafeZone.Instance != null)
        {
            Vector3 safePos = SafeZone.Instance.ReconnectSpawnPosition;
            float safeY = SandboxWorldSpawner.SampleGroundY(safePos, safePos.y);
            return new Vector3(safePos.x, safeY + 0.22f, safePos.z);
        }

        return new Vector3(primary.x, refY + 0.25f, primary.z);
    }

    public void ConfigureIdentity(string id, string name, string subtitle)
    {
        waystoneId = id;
        displayName = name;
        regionSubtitle = subtitle;
        RefreshVisualState();
    }

    public void ConfigureCustomVisuals(
        Transform spire,
        Renderer spireRenderer,
        Transform spawnPoint,
        Light lightComp,
        TextMeshPro labelComp,
        Renderer ringRend,
        bool keepOriginalMaterials)
    {
        floatingCrystal = spire;
        crystalRenderer = spireRenderer;
        customArrivalPoint = spawnPoint;
        waystoneLight = lightComp;
        worldLabel = labelComp;
        ringRenderer = ringRend;
        preserveMeshMaterials = keepOriginalMaterials;
        _capturedCrystalPos = false;
        RefreshVisualState();
    }

    private void AutoBindVisualReferences()
    {
        if (floatingCrystal == null)
        {
            floatingCrystal = transform.Find("Crystal");
            if (floatingCrystal == null)
            {
                for (int i = 0; i < transform.childCount; i++)
                {
                    Transform ch = transform.GetChild(i);
                    if (ch != null && ch.name.IndexOf("FloatingSpire", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        floatingCrystal = ch;
                        preserveMeshMaterials = true;
                        break;
                    }
                }
            }
        }
        if (customArrivalPoint == null)
        {
            for (int i = 0; i < transform.childCount; i++)
            {
                Transform ch = transform.GetChild(i);
                if (ch != null && ch.name.IndexOf("SpawnPoint", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    customArrivalPoint = ch;
                    break;
                }
            }
        }
        if (crystalRenderer == null && floatingCrystal != null)
            crystalRenderer = floatingCrystal.GetComponent<Renderer>() ?? floatingCrystal.GetComponentInChildren<Renderer>();
        if (ringRenderer == null)
        {
            Transform r = transform.Find("BeaconRing");
            if (r != null) ringRenderer = r.GetComponent<Renderer>();
        }
        if (waystoneLight == null)
            waystoneLight = GetComponentInChildren<Light>();
        if (worldLabel == null)
            worldLabel = GetComponentInChildren<TextMeshPro>();
    }

    public void RefreshVisualState()
    {
        bool unlocked = IsUnlocked;
        Color crystalColor = unlocked
            ? new Color(0.22f, 0.96f, 0.78f, 1f)
            : new Color(0.36f, 0.44f, 0.54f, 1f);
        Color ringColor = unlocked
            ? new Color(0.24f, 0.96f, 0.78f, 0.95f)
            : new Color(0.45f, 0.52f, 0.62f, 0.45f);

        if (crystalRenderer != null)
        {
            if (preserveMeshMaterials)
                ApplyTintPropertyBlock(crystalRenderer, unlocked ? new Color(0.65f, 1.0f, 0.92f, 1f) : new Color(0.70f, 0.74f, 0.80f, 1f));
            else
                UrpMaterialHelper.ApplyUnlitColor(crystalRenderer, crystalColor);
        }
        if (ringRenderer != null)
            UrpMaterialHelper.ApplyUnlitColor(ringRenderer, ringColor);
        if (waystoneLight != null)
        {
            waystoneLight.color = unlocked ? new Color(0.25f, 0.96f, 0.80f) : new Color(0.42f, 0.58f, 0.78f);
            waystoneLight.intensity = unlocked ? 3.8f : 1.1f;
            waystoneLight.range = unlocked ? 11.5f : 5.5f;
        }
        if (worldLabel != null)
        {
            string sub = string.IsNullOrWhiteSpace(regionSubtitle) ? "" : $"\n<size=62%><color=#C8D6E5>{regionSubtitle}</color></size>";
            int cost = GetUnlockGoldCost();
            worldLabel.text = unlocked
                ? $"<color=#42F5C8>[WAYSTONE] {DisplayName}</color>{sub}\n<size=58%>[E] Fast Travel</size>"
                : $"<color=#FFD166>[LOCKED] {DisplayName}</color>{sub}\n<size=58%>[E] Unlock ({cost:N0} G)</size>";
        }
    }

    private static void ApplyTintPropertyBlock(Renderer r, Color tint)
    {
        if (r == null) return;
        if (s_mpb == null) s_mpb = new MaterialPropertyBlock();
        r.GetPropertyBlock(s_mpb);
        s_mpb.SetColor(s_baseColorId, tint);
        s_mpb.SetColor(s_colorId, tint);
        r.SetPropertyBlock(s_mpb);
    }

    // ------------------------------------------------------------------ Static Registry, Fast Travel & Save API

    public static int UnlockedCount => s_unlockedIds.Count;

    public static bool IsWaystoneUnlocked(string id)
    {
        return !string.IsNullOrEmpty(id) && s_unlockedIds.Contains(id);
    }

    public static bool UnlockWaystone(string id, bool saveImmediately = true)
    {
        if (string.IsNullOrWhiteSpace(id)) return false;
        bool added = s_unlockedIds.Add(id.Trim());
        if (added)
        {
            TeleportWaystone target = FindById(id);
            if (target != null)
            {
                target.RefreshVisualState();
                WaystoneUnlocked?.Invoke(target);
            }
            WaystoneStateChanged?.Invoke();
            if (saveImmediately)
                PlayerSaveManager.RequestAutoSave($"UnlockWaystone_{id}");
            Debug.Log($"[TeleportWaystone] Unlocked '{id}' (Total unlocked: {s_unlockedIds.Count}).");
        }
        return added;
    }

    public static TeleportWaystone FindById(string id)
    {
        if (string.IsNullOrWhiteSpace(id)) return null;
        for (int i = 0; i < All.Count; i++)
        {
            if (All[i] != null && string.Equals(All[i].waystoneId, id, StringComparison.OrdinalIgnoreCase))
                return All[i];
        }
        return null;
    }

    /// <summary>
    /// ค้นหาหินเทเลพอร์ตที่อยู่ใกล้พิกัดโลกที่คลิกบน World Map มากที่สุดภายในรัศมีที่กำหนด
    /// </summary>
    public static TeleportWaystone FindNearestToWorldPoint(Vector3 worldPos, float maxPlanarDistance)
    {
        TeleportWaystone best = null;
        float bestDist = maxPlanarDistance;
        for (int i = 0; i < All.Count; i++)
        {
            var w = All[i];
            if (w == null || !w.isActiveAndEnabled) continue;
            Vector3 diff = w.InteractionWorldPosition - worldPos;
            diff.y = 0f;
            float d = diff.magnitude;
            if (d <= bestDist)
            {
                bestDist = d;
                best = w;
            }
        }
        return best;
    }

    /// <summary>
    /// สั่งวาร์ปผู้เล่น Local ไปยังหินเทเลพอร์ตที่ปลดล็อกแล้ว (ใช้ได้ทั้งจากหน้าต่าง Fast Travel และคลิกบน World Map [M])
    /// </summary>
    public static bool TryFastTravelTo(TeleportWaystone destination, out string message)
    {
        message = string.Empty;
        if (destination == null)
        {
            message = "Invalid destination Waystone.";
            return false;
        }
        if (!destination.IsUnlocked)
        {
            message = $"Waystone '{destination.DisplayName}' is locked! Discover and press [E] to attune it first.";
            PlayerStatusHud.Instance?.ShowToast(message, new Color(1f, 0.72f, 0.28f), 2.8f);
            return false;
        }

        var player = PlayerCombat.Local;
        if (player == null || !player.IsSpawned || player.IsDead)
        {
            message = "Cannot Fast Travel while dead.";
            return false;
        }

        if (player.IsInCombat && !SafeZone.IsPlayerInAnySafeZone(player))
        {
            message = GameLocalization.T(
                "Cannot Fast Travel while in combat! Disengage for 6 seconds first.",
                "ไม่สามารถวาร์ปขณะติดการต่อสู้ได้! กรุณาออกจากการต่อสู้ 6 วินาทีก่อน");
            PlayerStatusHud.Instance?.ShowToast(message, new Color(1f, 0.42f, 0.30f), 2.6f);
            return false;
        }

        if (PlayerTradeUI.IsTradeOpen)
        {
            message = GameLocalization.T(
                "Cannot Fast Travel while trading! Finish or cancel your trade first.",
                "ไม่สามารถวาร์ประหว่างแลกเปลี่ยนได้! กรุณาปิดหน้าต่างแลกเปลี่ยนก่อน");
            PlayerStatusHud.Instance?.ShowToast(message, new Color(1f, 0.58f, 0.28f), 2.6f);
            return false;
        }

        if (BossArenaBarrier.IsPointInsideAnyActiveBarrier(player.transform.position))
        {
            message = GameLocalization.T(
                "Cannot Fast Travel while sealed inside an active Boss Arena!",
                "ไม่สามารถวาร์ประหว่างติดอยู่ในลานประลองบอสได้!");
            PlayerStatusHud.Instance?.ShowToast(message, new Color(1f, 0.42f, 0.30f), 2.6f);
            return false;
        }

        if (IsFastTravelOnCooldown || (PlayerCapsule.Local != null && PlayerCapsule.Local.IsTeleportInFlight))
        {
            float remain = Mathf.Max(FastTravelCooldownRemaining, 0.5f);
            message = GameLocalization.Tf(
                "Fast Travel cooling down ({0:0.0}s)...",
                "กำลังคูลดาวน์วาร์ป กรุณารอ {0:0.0} วินาที...",
                remain);
            if (Time.unscaledTime - s_lastCooldownToastTime >= 0.75f)
            {
                s_lastCooldownToastTime = Time.unscaledTime;
                PlayerStatusHud.Instance?.ShowToast(message, new Color(1f, 0.78f, 0.34f), 1.8f);
            }
            return false;
        }

        // ปิดโหมดตกปลาและหน้าต่างแผนที่/Fast Travel ทั้งหมดก่อนวาร์ป เพื่อไม่ให้ค้าง MovementLocked หรือ GameplayInput Blocker!
        if (FishingController.IsActivelyFishing && FishingController.LocalInstance != null)
            FishingController.LocalInstance.ExitFishingMode();
        MapManager.Instance?.SetWorldMapOpen(false);
        if (InventoryUI.Instance != null && InventoryUI.Instance.IsOpen)
            InventoryUI.Instance.SetOpen(false);
        WaystoneFastTravelUI.Instance?.Close();

        Vector3 arrivalPos = destination.GetSafeArrivalPosition();
        if (!player.TeleportTo(arrivalPos, bypassCooldown: false))
        {
            message = GameLocalization.T("Fast Travel cooling down...", "กำลังวาร์ป กรุณารอสักครู่...");
            return false;
        }

        s_lastFastTravelTime = Time.unscaledTime;
        message = GameLocalization.Tf("Fast Traveled to {0}", "วาร์ปไปยัง {0} แล้ว", destination.DisplayName);
        PlayerStatusHud.Instance?.ShowToast(message, new Color(0.30f, 0.96f, 0.80f), 2.6f);
        Debug.Log($"[TeleportWaystone] {message} -> {arrivalPos}");
        return true;
    }

    /// <summary>
    /// หาจุดเกิดใหม่ที่ใกล้ที่สุดระหว่างหินเทเลพอร์ตที่ปลดล็อกแล้วกับ SafeZone เมืองหลัก (ลดการเดินไกลหลังตาย!)
    /// </summary>
    public static Vector3 ResolveBestRespawnPosition(Vector3 deathPos, Vector3 fallbackSafePos)
    {
        Vector3 bestPos = fallbackSafePos;
        float bestDistSq = PlanarDistSq(deathPos, fallbackSafePos);

        for (int i = 0; i < All.Count; i++)
        {
            var w = All[i];
            if (w == null || !w.isActiveAndEnabled || !w.IsUnlocked) continue;
            Vector3 arrival = w.GetSafeArrivalPosition();
            float dSq = PlanarDistSq(deathPos, arrival);
            if (dSq < bestDistSq)
            {
                bestDistSq = dSq;
                bestPos = arrival;
            }
        }
        return bestPos;
    }

    public static void ExportSaveData(PlayerSaveData data)
    {
        if (data == null) return;
        if (data.unlockedWaystones == null)
            data.unlockedWaystones = new List<string>();
        data.unlockedWaystones.Clear();
        foreach (string id in s_unlockedIds)
        {
            if (!string.IsNullOrEmpty(id))
                data.unlockedWaystones.Add(id);
        }
        data.unlockedWaystones.Sort(StringComparer.OrdinalIgnoreCase);
    }

    public static void RestoreSaveData(PlayerSaveData data)
    {
        s_unlockedIds.Clear();
        if (data != null && data.unlockedWaystones != null)
        {
            for (int i = 0; i < data.unlockedWaystones.Count; i++)
            {
                string id = data.unlockedWaystones[i];
                if (!string.IsNullOrWhiteSpace(id))
                    s_unlockedIds.Add(id.Trim());
            }
        }
        WaystoneStateChanged?.Invoke();
    }

    public static void ResetUnlockedForTesting()
    {
        s_unlockedIds.Clear();
        WaystoneStateChanged?.Invoke();
    }

    /// <summary>
    /// Ensures a runtime TeleportWaystone exists at the requested dry-land position (idempotent by ID and proximity).
    /// Automatically integrates with World Map [M], Minimap, Fast Travel UI, and Save/Cloud Sync.
    /// </summary>
    public static TeleportWaystone EnsureRuntimeWaystone(
        string id,
        string displayName,
        string subtitle,
        Vector3 worldPos,
        Quaternion rotation,
        float dedupeRadius = 18f)
    {
        if (string.IsNullOrWhiteSpace(id)) return null;
        TeleportWaystone existing = FindById(id);
        if (existing != null) return existing;

        TeleportWaystone nearby = FindNearestToWorldPoint(worldPos, dedupeRadius);
        if (nearby != null) return nearby;

        float groundY = SandboxWorldSpawner.SampleGroundY(worldPos, worldPos.y + 2.0f);
        Vector3 snappedPos = new Vector3(worldPos.x, groundY, worldPos.z);

        GameObject container = GameObject.Find("TeleportWaystones");
        if (container == null)
            container = new GameObject("TeleportWaystones");

        GameObject wsGo = new GameObject($"Waystone_{id}");
        wsGo.transform.SetParent(container.transform, false);
        wsGo.transform.SetPositionAndRotation(snappedPos, rotation);

        // คัดลอกโมเดล Waypoint 3D แท้จากเสาในแผนที่ (ฐานกลมสีขาวทอง + คริสตัลฟ้าลอยกลางอากาศ) แทนการสร้างแท่งสี่เหลี่ยม/ทรงกระบอก!
        Transform clonedSpire = null;
        Renderer clonedSpireRend = null;
        bool usedReal3DModel = false;

        GameObject templateFbxRoot = FindSceneWaypoint3DTemplate();
        if (templateFbxRoot != null)
        {
            GameObject modelClone = Instantiate(templateFbxRoot, wsGo.transform, false);
            modelClone.name = "WaystoneModel3D";
            modelClone.transform.localPosition = Vector3.zero;
            modelClone.transform.localRotation = Quaternion.identity;

            // ลบสคริปต์/ป้าย/คอลไลเดอร์/วงแสงซ้ำหากติดมากับเทมเพลต คงเฉพาะโมเดล 3D และ Material แท้
            foreach (var dupWs in modelClone.GetComponentsInChildren<TeleportWaystone>(true))
                DestroyImmediate(dupWs);
            foreach (var dupTmp in modelClone.GetComponentsInChildren<TextMeshPro>(true))
                Destroy(dupTmp.gameObject);
            foreach (var dupLight in modelClone.GetComponentsInChildren<Light>(true))
            {
                if (dupLight == null) continue;
                dupLight.enabled = false;
                dupLight.intensity = 0f;
                dupLight.range = 0f;
                dupLight.cullingMask = 0;
                dupLight.gameObject.SetActive(false);
                Destroy(dupLight.gameObject, 0.1f);
            }
            foreach (var dupCol in modelClone.GetComponentsInChildren<Collider>(true))
                Destroy(dupCol);
            Transform dupRing = modelClone.transform.Find("BeaconRing");
            if (dupRing != null) Destroy(dupRing.gameObject);
            Transform dupSpawn = modelClone.transform.Find("SpawnPoint");
            if (dupSpawn != null) Destroy(dupSpawn.gameObject);

            // จัดฐานโมเดลให้วางแนบพื้นพอดี (min.y == snappedPos.y)
            Renderer[] rends = modelClone.GetComponentsInChildren<Renderer>(true);
            Bounds b = new Bounds(snappedPos, Vector3.zero);
            bool hasBounds = false;
            for (int r = 0; r < rends.Length; r++)
            {
                if (rends[r] == null) continue;
                if (!hasBounds) { b = rends[r].bounds; hasBounds = true; }
                else b.Encapsulate(rends[r].bounds);
            }
            if (hasBounds)
            {
                Vector3 centerShift = new Vector3(snappedPos.x - b.center.x, snappedPos.y - b.min.y, snappedPos.z - b.center.z);
                modelClone.transform.position += centerShift;
            }

            // หาชิ้นส่วน FloatingSpire ที่ลอยหมุนได้
            Transform[] children = modelClone.GetComponentsInChildren<Transform>(true);
            for (int c = 0; c < children.Length; c++)
            {
                if (children[c] != null && children[c].name.IndexOf("FloatingSpire", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    clonedSpire = children[c];
                    clonedSpireRend = clonedSpire.GetComponent<Renderer>() ?? clonedSpire.GetComponentInChildren<Renderer>(true);
                    break;
                }
            }
            usedReal3DModel = hasBounds;
        }

        if (!usedReal3DModel)
        {
            // Fallback กรณีฉากทดสอบเปล่าที่ไม่มีโมเดล Waypoint 3D
            Material stoneMat = null;
            Material litTemplate = UrpMaterialHelper.GetLitMaterial();
            if (litTemplate != null)
            {
                stoneMat = new Material(litTemplate) { name = $"Mat_WaystoneStone_{id}" };
                Color stoneCol = new Color(0.36f, 0.38f, 0.42f, 1f);
                stoneMat.color = stoneCol;
                if (stoneMat.HasProperty("_BaseColor")) stoneMat.SetColor("_BaseColor", stoneCol);
            }
            GameObject plinth = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            plinth.name = "StonePlinth";
            Destroy(plinth.GetComponent<Collider>());
            plinth.transform.SetParent(wsGo.transform, false);
            plinth.transform.localPosition = new Vector3(0f, 0.22f, 0f);
            plinth.transform.localScale = new Vector3(1.65f, 0.22f, 1.65f);
            var plinthRend = plinth.GetComponent<Renderer>();
            if (plinthRend != null && stoneMat != null) plinthRend.sharedMaterial = stoneMat;

            GameObject crystal = GameObject.CreatePrimitive(PrimitiveType.Cube);
            crystal.name = "Crystal";
            Destroy(crystal.GetComponent<Collider>());
            crystal.transform.SetParent(wsGo.transform, false);
            crystal.transform.localPosition = new Vector3(0f, 2.45f, 0f);
            crystal.transform.localRotation = Quaternion.Euler(35f, 45f, 35f);
            crystal.transform.localScale = new Vector3(0.54f, 0.92f, 0.54f);
            clonedSpire = crystal.transform;
            clonedSpireRend = crystal.GetComponent<Renderer>();
        }

        // Solid collider on root so players don't walk through the pedestal
        CapsuleCollider col = wsGo.AddComponent<CapsuleCollider>();
        col.center = new Vector3(0f, 1.25f, 0f);
        col.radius = 0.72f;
        col.height = 2.5f;

        // Glowing beacon ring on the ground
        GameObject ringGo = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        ringGo.name = "BeaconRing";
        Destroy(ringGo.GetComponent<Collider>());
        ringGo.transform.SetParent(wsGo.transform, false);
        ringGo.transform.localPosition = new Vector3(0f, 0.06f, 0f);
        ringGo.transform.localScale = new Vector3(2.8f, 0.04f, 2.8f);
        Renderer ringRend = ringGo.GetComponent<Renderer>();
        if (ringRend != null)
        {
            ringRend.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            ringRend.receiveShadows = false;
        }

        // Point light
        GameObject lightGo = new GameObject("WaystoneLight");
        lightGo.transform.SetParent(wsGo.transform, false);
        lightGo.transform.localPosition = new Vector3(0f, 2.9f, 0f);
        Light ptLight = lightGo.AddComponent<Light>();
        ptLight.type = LightType.Point;
        ptLight.shadows = LightShadows.None;
        ptLight.range = 8f;
        ptLight.intensity = 1.6f;

        // Overhead world label
        GameObject labelGo = new GameObject("WorldLabel");
        labelGo.transform.SetParent(wsGo.transform, false);
        labelGo.transform.localPosition = new Vector3(0f, 4.6f, 0f);
        TextMeshPro tmp = labelGo.AddComponent<TextMeshPro>();
        tmp.fontSize = 4.2f;
        tmp.alignment = TextAlignmentOptions.Center;
        tmp.rectTransform.sizeDelta = new Vector2(12f, 2.5f);
        GameLocalization.EnsureTmpThaiSupport(tmp);

        // Safe arrival point in front of the waystone
        GameObject spawnGo = new GameObject("SpawnPoint");
        spawnGo.transform.SetParent(wsGo.transform, false);
        Vector3 arrivalWorld = snappedPos + (rotation * Vector3.forward) * 2.8f;
        arrivalWorld.y = SandboxWorldSpawner.SampleGroundY(arrivalWorld, snappedPos.y + 1.5f) + 0.1f;
        spawnGo.transform.position = arrivalWorld;

        TeleportWaystone ws = wsGo.AddComponent<TeleportWaystone>();
        ws.interactRadius = 4.5f;
        ws.ConfigureIdentity(id, displayName, subtitle);
        ws.ConfigureCustomVisuals(clonedSpire, clonedSpireRend, spawnGo.transform, ptLight, tmp, ringRend, keepOriginalMaterials: usedReal3DModel);
        Debug.Log($"[TeleportWaystone] Spawned runtime Waystone '{id}' ({displayName}) at {snappedPos:F1} (real3DModel={usedReal3DModel}).");
        return ws;
    }

    private static GameObject FindSceneWaypoint3DTemplate()
    {
        for (int i = 0; i < All.Count; i++)
        {
            var w = All[i];
            if (w == null || w.floatingCrystal == null) continue;
            if (w.floatingCrystal.name.IndexOf("FloatingSpire", StringComparison.OrdinalIgnoreCase) >= 0 &&
                w.floatingCrystal.parent != null &&
                w.floatingCrystal.parent != w.transform)
            {
                return w.floatingCrystal.parent.gameObject;
            }
        }
        // Fallback กรณีถูกเรียกก่อนที่ Waystone ในฉากจะรัน OnEnable() ครบ
        var sceneWaystones = FindObjectsByType<TeleportWaystone>(FindObjectsInactive.Include);
        for (int i = 0; i < sceneWaystones.Length; i++)
        {
            var w = sceneWaystones[i];
            if (w == null || w.floatingCrystal == null) continue;
            if (w.floatingCrystal.name.IndexOf("FloatingSpire", StringComparison.OrdinalIgnoreCase) >= 0 &&
                w.floatingCrystal.parent != null &&
                w.floatingCrystal.parent != w.transform)
            {
                return w.floatingCrystal.parent.gameObject;
            }
        }
        return null;
    }

    private static float PlanarDistSq(Vector3 a, Vector3 b)
    {
        float dx = a.x - b.x;
        float dz = a.z - b.z;
        return dx * dx + dz * dz;
    }
}
