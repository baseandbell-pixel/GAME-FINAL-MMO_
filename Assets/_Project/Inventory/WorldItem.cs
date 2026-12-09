using System.Collections.Generic;
using Fusion;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// ไอเทมที่ดรอปอยู่บนพื้นโลก (World Item) สำหรับ Photon Fusion Shared Mode:
///   1. รองรับระบบ Personal Instanced Loot (AllowedLooter):
///      - เมื่อมอนสเตอร์/บอสตาย จะสร้างไอเทมที่ผูกสิทธิ์เฉพาะผู้เล่นคนนั้น (AllowedLooter = PlayerRef)
///      - เครื่องของผู้เล่นคนอื่นจะมองไม่เห็นและไม่สามารถกดแย่งเก็บไอเทมชิ้นนี้ได้ (แก้ปัญหา Host/Client แย่งของ 100%)
///   2. รองรับระบบลบไอเทมอัตโนมัติใน 30 วินาที (30-Second Dropped Item Despawn):
///      - เมื่อผู้เล่นกดทิ้งไอเทมลงพื้น (IsPlayerDropped = true) จะเริ่มนับถอยหลัง 30 วินาที
///      - ในช่วง 5 วินาทีสุดท้าย ไอเทมจะกะพริบเตือนก่อนสลายหายไปจากฉากอัตโนมัติ
/// </summary>
public class WorldItem : NetworkBehaviour, IWorldInteractable
{
    public InteractionChannel Channel => InteractionChannel.PickupOrChest;
    public int PriorityBias => 0;
    public float InteractionRange => pickupRadius;
    public Vector3 InteractionWorldPosition => transform.position;
    public bool CanInteractNow(PlayerCombat player) => IsVisibleAndLootableByLocalPlayer();
    public void ExecuteInteraction(PlayerCombat player) => RequestPickup();

    public string GetPromptLabel(PlayerCombat player)
    {
        var data = Data;
        string enhTag = EnhancementLevel > 0 ? $" +{EnhancementLevel}" : "";
        string timerTag = (IsSpawned && Object != null && Object.IsValid && IsPlayerDropped) ? $"  ({Mathf.CeilToInt(_despawnTimerRemaining)}s)" : "";
        string personalTag = AllowedLooter != PlayerRef.None ? " [Personal]" : "";
        return $"Pick up  {(data != null ? data.displayName : ItemId.ToString())}{enhTag}  x{Quantity}{personalTag}{timerTag}";
    }

    public Color GetPromptAccentColor(PlayerCombat player)
    {
        var data = Data;
        return data != null ? ItemData.GetItemTierColor(data) : Color.white;
    }
    // รายการไอเทมบนพื้นทั้งหมดที่กำลังทำงานอยู่ในฉาก
    public static readonly List<WorldItem> All = new List<WorldItem>();

    // ค่าคงที่เวลาสลายตัวของไอเทมที่ผู้เล่นทิ้งลงพื้น (30 วินาที) และเวลาเริ่มกะพริบเตือน (5 วินาทีสุดท้าย)
    public const float DefaultDroppedDespawnSeconds = 30f;
    public const float BlinkWarningThresholdSeconds = 5f;

    // รหัสไอเทมที่ซิงก์ผ่าน Network
    [Networked] public NetworkString<_32> ItemId { get; set; }

    // จำนวนไอเทมในกองนี้
    [Networked] public int Quantity { get; set; } = 1;

    // ระดับตีบวกของอุปกรณ์ที่ถูกทิ้งลงพื้น (+0..+10)
    [Networked] public int EnhancementLevel { get; set; } = 0;

    // สถานะว่าถูกเก็บไปแล้วหรือยัง
    [Networked, OnChangedRender(nameof(OnClaimedChanged))] public NetworkBool Claimed { get; set; }

    // ผู้เล่นเจ้าของสิทธิ์เก็บไอเทมชิ้นนี้ (PlayerRef.None = เก็บได้ทุกคน, หากระบุ PlayerRef = เห็นและเก็บได้เฉพาะคนนั้น)
    [Networked, OnChangedRender(nameof(OnOwnerChanged))] public PlayerRef AllowedLooter { get; set; }

    // ระบุว่าเป็นไอเทมที่ผู้เล่นกดทิ้งลงพื้นเองหรือไม่ (ใช้เปิดระบบนับถอยหลัง 30 วินาที)
    [Networked] public NetworkBool IsPlayerDropped { get; set; }

    // เวลาหมดอายุ (Runner.SimulationTime) ที่ซิงก์ข้ามเครือข่ายให้ทุกคนเห็นเวลากะพริบ/สลายตัวตรงกัน
    [Networked] public float DespawnAtSimTime { get; set; }

    // พิกัดโลกจุดที่ไอเทมตกจริง (ซิงก์ข้ามเครื่องเพื่อไม่ให้ WorldItem ที่ไม่มี NetworkTransform ไปโผล่ที่ (0,0,0) บ่อน้ำพุกลางเมือง!)
    [Networked] public Vector3 SpawnPosition { get; set; }

    [Header("Interaction")]
    // ระยะกดเก็บไอเทมด้วยปุ่ม E
    [Min(0.5f)] [SerializeField] private float pickupRadius = 2.6f;
    // ระยะเผื่อความหน่วงของเครือข่าย (Lag Compensation Slack)
    [SerializeField] private float validationSlack = 2.5f;
    // เวลาหน่วงก่อนลบ Object หลังเก็บสำเร็จ (0.6s เพื่อกันผู้เล่น Ping สูงรับ RPC_ConfirmPickup ไม่ทัน)
    [SerializeField] private float despawnDelay = 0.6f;
    // เวลาสลายตัวอัตโนมัติเมื่อผู้เล่นทิ้งลงพื้น (30 วินาที)
    [SerializeField] private float droppedDespawnSeconds = DefaultDroppedDespawnSeconds;

    [Header("Visuals")]
    [SerializeField] private Transform visual;
    [SerializeField] private Renderer visualRenderer;
    [SerializeField] private float bobHeight = 0.15f;
    [SerializeField] private float spinSpeed = 90f;

    // สถานะว่า Spawn ในระบบสมบูรณ์แล้วหรือยัง
    public bool IsSpawned { get; private set; }

    // ข้อมูล ItemData ที่อ้างอิงจาก ItemRegistry
    public ItemData Data => ItemRegistry.Get(ItemId.ToString());

    // เวลาที่เหลือก่อนไอเทมที่ทิ้งลงพื้นจะสลายไป (วินาที)
    public float DespawnRemainingSeconds => Mathf.Max(0f, _despawnTimerRemaining);

    // ตรวจสอบว่าอยู่ในช่วง 5 วินาทีสุดท้ายที่กำลังกะพริบเตือนหรือไม่ (ป้องกันเข้าถึง [Networked] ก่อน Spawned / หลัง Despawned)
    public bool IsBlinkingWarning => IsSpawned && Object != null && Object.IsValid && !_localCollected && IsPlayerDropped && !Claimed && _despawnTimerRemaining > 0f && _despawnTimerRemaining <= BlinkWarningThresholdSeconds;

    private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
    private static readonly int ColorId = Shader.PropertyToID("_Color");
    private MaterialPropertyBlock _mpb;
    private Vector3 _visualBase;
    private bool _localCollected;
    private float _claimedAt = -1f;
    private float _nextOrphanClaimAt = -1f;
    private float _lastRequestTime = -10f;
    private float _despawnTimerRemaining = DefaultDroppedDespawnSeconds;

    // ตัวแปรคำนวณหาไอเทมที่อยู่ใกล้ผู้เล่นที่สุดต่อเฟรม
    private static int s_frame = -1;
    private static WorldItem s_promptItem;
    private static float s_promptDistance = float.MaxValue;

    /// <summary>
    /// ตรวจสอบว่ามีไอเทม Networked WorldItem อยู่ใกล้ผู้เล่นมากกว่าระยะที่ระบุหรือไม่ (ใช้ประสานงานกับ LocalPersonalLoot)
    /// </summary>
    public static bool IsAnyNetworkedItemCloserThan(float otherDistance)
    {
        RefreshPromptTarget();
        return s_promptItem != null && s_promptDistance < otherDistance;
    }

    // ------------------------------------------------------------------ ฟังก์ชันสร้างไอเทมลงพื้น (Spawn Helpers)

    /// <summary>
    /// สร้างไอเทมดรอปส่วนตัวแบบ Client-Local แท้จริง (ไม่มี NetworkObject และผู้เล่นอื่นมองไม่เห็น 100%)
    /// </summary>
    public static LocalPersonalLoot SpawnLocal(
        Vector3 position,
        ItemData item,
        int quantity = 1,
        int enhancementLevel = 0,
        string sourceTag = "Personal Loot")
    {
        return LocalPersonalLoot.SpawnLocal(position, item, quantity, enhancementLevel, LocalPersonalLoot.DefaultLifetimeSeconds, sourceTag);
    }

    /// <summary>
    /// สร้างไอเทมลงพื้นโลก (รองรับทั้งไอเทมส่วนกลาง, ไอเทมส่วนตัว Personal Instanced Loot, และไอเทมที่ผู้เล่นทิ้งเอง 30s)
    /// </summary>
    public static WorldItem Spawn(
        NetworkRunner runner,
        WorldItem prefab,
        Vector3 position,
        ItemData item,
        int quantity,
        PlayerRef allowedLooter = default,
        bool isPlayerDropped = false,
        int enhancementLevel = 0)
    {
        if (runner == null || !runner.IsRunning) { Debug.LogWarning("[WorldItem] Spawn failed: runner not running."); return null; }
        if (prefab == null) { Debug.LogWarning("[WorldItem] Spawn failed: no prefab."); return null; }
        if (item == null || ItemRegistry.IsRemovedJunkItem(item.itemId)) return null;

        string id = item.itemId;
        int qty = Mathf.Max(1, quantity);
        return runner.Spawn(prefab, position, Quaternion.identity, null, (r, o) =>
        {
            var wi = o.GetComponent<WorldItem>();
            wi.ItemId = id;
            wi.Quantity = qty;
            wi.EnhancementLevel = Mathf.Max(0, enhancementLevel);
            wi.AllowedLooter = allowedLooter;
            wi.IsPlayerDropped = isPlayerDropped;
            wi.SpawnPosition = position;
            wi._despawnTimerRemaining = wi.droppedDespawnSeconds;
            wi.DespawnAtSimTime = isPlayerDropped ? (r.SimulationTime + wi.droppedDespawnSeconds) : 0f;
        });
    }

    // ------------------------------------------------------------------ วงจรการทำงาน (Lifecycle)

    private void Awake()
    {
        _mpb = new MaterialPropertyBlock();
        if (visual == null && visualRenderer != null) visual = visualRenderer.transform;
        if (visualRenderer == null) visualRenderer = GetComponentInChildren<Renderer>();
        if (visual == null && visualRenderer != null) visual = visualRenderer.transform;
        if (visual != null) _visualBase = visual.localPosition;
        _despawnTimerRemaining = droppedDespawnSeconds;
    }

    public override void Spawned()
    {
        IsSpawned = true;
        // วางตำแหน่งไอเทมบนเครื่องลูกให้ตรงจุดที่มอนสเตอร์ดรอปจริง (แก้บัค WorldItem ไปกองที่ (0,0,0) ในบ่อน้ำพุกลางเมือง)
        if (SpawnPosition.sqrMagnitude > 0.01f)
            transform.position = SpawnPosition;
        if (!All.Contains(this)) All.Add(this);
        InteractionManager.Register(this);
        _despawnTimerRemaining = (IsPlayerDropped && DespawnAtSimTime > 0.01f && Runner != null && Runner.IsRunning)
            ? Mathf.Max(0f, DespawnAtSimTime - Runner.SimulationTime)
            : droppedDespawnSeconds;

        var data = Data;
        // หากเป็นไอเทมขยะที่ถูกตัดออก ให้ลบออกจากฉากทันที
        if (data == null || ItemRegistry.IsRemovedJunkItem(ItemId.ToString()))
        {
            if (Object.HasStateAuthority) Runner.Despawn(Object);
            else gameObject.SetActive(false);
            return;
        }

        Debug.Log($"[WorldItem] Spawned {Quantity}x {data.displayName} at {transform.position} (AllowedLooter={AllowedLooter}, PlayerDropped={IsPlayerDropped}).");
        ApplyVisual();
    }

    public override void Despawned(NetworkRunner runner, bool hasState)
    {
        IsSpawned = false;
        All.Remove(this);
        InteractionManager.Unregister(this);
        if (s_promptItem == this) s_promptItem = null;
    }

    /// <summary>
    /// ตรวจสอบว่าผู้เล่นเครื่องนี้ (Local Player) มีสิทธิ์มองเห็นและเก็บไอเทมชิ้นนี้หรือไม่
    /// </summary>
    public bool IsVisibleAndLootableByLocalPlayer()
    {
        if (!IsSpawned || Object == null || !Object.IsValid || _localCollected || Claimed) return false;
        if (AllowedLooter == PlayerRef.None) return true;
        if (Runner != null && Runner.LocalPlayer != PlayerRef.None)
            return Runner.LocalPlayer == AllowedLooter;
        return true;
    }

    /// <summary>
    /// ตรวจสอบว่าผู้เล่นที่ระบุ (PlayerRef) มีสิทธิ์เก็บไอเทมชิ้นนี้หรือไม่
    /// </summary>
    public bool CanPlayerLoot(PlayerRef player)
    {
        if (Claimed) return false;
        if (AllowedLooter == PlayerRef.None) return true;
        return AllowedLooter == player;
    }

    /// <summary>
    /// อัปเดตการแสดงผลสีและซ่อนไอเทมทั้งหมดหากไม่ใช่ของเครื่องผู้เล่นคนนี้
    /// </summary>
    private void ApplyVisual()
    {
        bool visible = IsVisibleAndLootableByLocalPlayer();
        var data = Data;
        Color c = data != null ? data.worldColor : new Color(0.95f, 0.82f, 0.28f, 1f);

        if (visualRenderer != null)
        {
            // ซ่อมแซม Material ให้เป็น URP เสมอหาก Prefab สูญเสียการอ้างอิง Shader
            UrpMaterialHelper.EnsureValidUrpMaterial(visualRenderer);
            visualRenderer.GetPropertyBlock(_mpb);
            _mpb.SetColor(BaseColorId, c);
            _mpb.SetColor(ColorId, c);
            visualRenderer.SetPropertyBlock(_mpb);
            visualRenderer.enabled = visible;
        }

        // ซ่อน Renderer ย่อยทุกตัวเพื่อป้องกันไม่ให้เห็นชิ้นส่วนค้างหากไม่ใช่เจ้าของสิทธิ์
        foreach (var r in GetComponentsInChildren<Renderer>(true))
        {
            if (r != null)
            {
                UrpMaterialHelper.EnsureValidUrpMaterial(r);
                r.enabled = visible;
            }
        }
        EnsureRarityGroundRing(data != null ? ItemData.GetItemTierColor(data) : c, visible);
    }

    private Renderer _rarityRingRenderer;
    private bool _lastAppliedVisible = true;

    private void EnsureRarityGroundRing(Color col, bool visible)
    {
        if (_rarityRingRenderer == null)
        {
            Transform existing = transform.Find("RarityRing");
            if (existing != null)
            {
                _rarityRingRenderer = existing.GetComponent<Renderer>();
            }
            else
            {
                GameObject ring = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                ring.name = "RarityRing";
                var c = ring.GetComponent<Collider>();
                if (c != null) Destroy(c);
                ring.transform.SetParent(transform, false);
                ring.transform.localPosition = new Vector3(0f, -0.34f, 0f);
                ring.transform.localScale = new Vector3(0.72f, 0.014f, 0.72f);
                _rarityRingRenderer = ring.GetComponent<Renderer>();
                if (_rarityRingRenderer != null)
                {
                    _rarityRingRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                    _rarityRingRenderer.receiveShadows = false;
                }
            }
        }
        if (_rarityRingRenderer != null)
        {
            UrpMaterialHelper.ApplyUnlitColor(_rarityRingRenderer, new Color(col.r, col.g, col.b, 0.85f));
            _rarityRingRenderer.enabled = visible;
        }
        _lastAppliedVisible = visible;
    }

    private void OnClaimedChanged()
    {
        if (!IsSpawned) return;
        ApplyVisual();
    }

    private void OnOwnerChanged()
    {
        if (!IsSpawned) return;
        ApplyVisual();
    }

    /// <summary>
    /// สำหรับการจำลองทดสอบ (Testing Helper): ปรับค่าเวลาที่เหลือก่อนไอเทมที่ทิ้งลงพื้นจะสลายตัว
    /// </summary>
    public void SetDespawnTimerForTesting(float remainingSeconds)
    {
        IsPlayerDropped = true;
        _despawnTimerRemaining = Mathf.Max(0f, remainingSeconds);
    }

    // ------------------------------------------------------------------ ระบบจัดการฝั่ง Authority (FixedUpdateNetwork)

    public override void FixedUpdateNetwork()
    {
        if (!IsSpawned || !Object.HasStateAuthority) return;

        // 1. กรณีถูกเก็บไปแล้ว รอเวลาสั้นๆ แล้วลบออกจาก Network
        if (Claimed)
        {
            if (_claimedAt < 0f) _claimedAt = Time.time;
            if (Time.time - _claimedAt >= despawnDelay)
            {
                Runner.Despawn(Object);
            }
            return;
        }

        // 2. กรณีเป็นไอเทมที่ผู้เล่นกดทิ้งลงพื้น นับถอยหลัง 30 วินาทีแล้วลบอัตโนมัติ (อิง DespawnAtSimTime ข้ามเครื่อง)
        if (IsPlayerDropped)
        {
            if (DespawnAtSimTime <= 0.01f)
                DespawnAtSimTime = Runner.SimulationTime + Mathf.Max(0.1f, _despawnTimerRemaining);
            _despawnTimerRemaining = Mathf.Max(0f, DespawnAtSimTime - Runner.SimulationTime);
            if (_despawnTimerRemaining <= 0f)
            {
                Debug.Log($"[WorldItem] Player-dropped item '{ItemId}' expired after {droppedDespawnSeconds:0}s - despawning.");
                Runner.Despawn(Object);
            }
        }
    }

    // ------------------------------------------------------------------ การโต้ตอบฝั่งผู้เล่น (Local Update)

    private void Update()
    {
        if (!IsSpawned || Object == null || !Object.IsValid) return;

        // นับเวลาถอยหลังฝั่ง Client ด้วย SimulationTime ที่ซิงก์มาจาก Authority เพื่อให้จังหวะกะพริบ 5 วินาทีสุดท้ายตรงกันทุกเครื่อง
        if (IsPlayerDropped && !Claimed && (Object == null || !Object.HasStateAuthority))
        {
            if (DespawnAtSimTime > 0.01f && Runner != null && Runner.IsRunning)
                _despawnTimerRemaining = Mathf.Max(0f, DespawnAtSimTime - Runner.SimulationTime);
            else
                _despawnTimerRemaining = Mathf.Max(0f, _despawnTimerRemaining - Time.deltaTime);
        }

        // กู้คืน StateAuthority อัตโนมัติ (แบบมีคูลดาวน์ 1.5s) หากเจ้าของที่ดรอปไอเทมหลุดออกจากห้อง
        if (Runner != null && Runner.IsRunning && Runner.IsSharedModeMasterClient && Object != null && Object.IsValid && !Object.HasStateAuthority && Time.time >= _nextOrphanClaimAt)
        {
            _nextOrphanClaimAt = Time.time + 1.5f;
            bool ownerAliveInSession = false;
            PlayerRef ownerAuth = Object.StateAuthority;
            if (ownerAuth != PlayerRef.None)
            {
                foreach (var p in Runner.ActivePlayers)
                {
                    if (p == ownerAuth) { ownerAliveInSession = true; break; }
                }
            }
            if (!ownerAliveInSession)
                Object.RequestStateAuthority();
        }

        bool visibleToLocal = IsVisibleAndLootableByLocalPlayer();
        if (visibleToLocal != _lastAppliedVisible)
        {
            _lastAppliedVisible = visibleToLocal;
            foreach (var r in GetComponentsInChildren<Renderer>(true))
                if (r != null) r.enabled = visibleToLocal;
        }
        if (visualRenderer != null)
        {
            if (!visibleToLocal)
            {
                visualRenderer.enabled = false;
            }
            else if (IsBlinkingWarning)
            {
                // กะพริบเตือนในช่วง 5 วินาทีสุดท้ายก่อนไอเทมหาย
                bool blinkOn = Mathf.FloorToInt(Time.time * 10f) % 2 == 0;
                visualRenderer.enabled = blinkOn;
            }
            else
            {
                visualRenderer.enabled = true;
            }
        }

        if (visual != null && visibleToLocal)
        {
            visual.localPosition = _visualBase + Vector3.up * (Mathf.Sin(Time.time * 2.2f + transform.position.x) * bobHeight);
            visual.Rotate(0f, spinSpeed * Time.deltaTime, 0f, Space.World);
        }

        // การกดปุ่ม [E] ถูกรวมศูนย์ไว้ที่ InteractionManager แล้ว (ป้องกันเก็บของซ้อนเปิดกล่อง)
        RefreshPromptTarget();
    }

    /// <summary>
    /// ค้นหาไอเทมที่อยู่ใกล้ผู้เล่น Local มากที่สุดและผู้เล่นมีสิทธิ์เก็บได้
    /// </summary>
    private static void RefreshPromptTarget()
    {
        if (s_frame == Time.frameCount) return;
        s_frame = Time.frameCount;
        s_promptItem = null;
        s_promptDistance = float.MaxValue;

        var player = PlayerCombat.Local;
        if (player == null || !player.IsSpawned || player.IsDead || GameplayInput.IsBlocked) return;

        Vector3 p = player.transform.position;
        for (int i = 0; i < All.Count; i++)
        {
            var it = All[i];
            if (it == null || !it.IsVisibleAndLootableByLocalPlayer()) continue;
            float d = Planar(it.transform.position, p);
            if (d <= it.pickupRadius && d < s_promptDistance)
            {
                s_promptDistance = d;
                s_promptItem = it;
            }
        }
    }

    /// <summary>
    /// ส่งคำขอเก็บไอเทมชิ้นนี้ไปยัง State Authority
    /// </summary>
    public void RequestPickup()
    {
        if (!IsVisibleAndLootableByLocalPlayer()) return;
        if (Time.time - _lastRequestTime < 0.35f) return;
        _lastRequestTime = Time.time;

        var data = Data;
        var inv = InventoryManager.Local;
        if (data == null || inv == null) return;
        if (!inv.CanAdd(data, Quantity))
        {
            PlayerStatusHud.Instance?.ShowToast("Inventory Full! Cannot pick up item.", new Color(1f, 0.35f, 0.25f));
            return;
        }

        // หากเจ้าของ StateAuthority เดิมหลุดออกจากห้องไปแล้ว ให้ผู้เล่นที่กำลังกดเก็บขอรับสิทธิ์ทันที (ไม่ต้องรอ 1.5s)
        if (Runner != null && Runner.IsRunning && Object != null && Object.IsValid && !Object.HasStateAuthority)
        {
            bool ownerAlive = false;
            PlayerRef auth = Object.StateAuthority;
            if (auth != PlayerRef.None)
            {
                foreach (var p in Runner.ActivePlayers)
                    if (p == auth) { ownerAlive = true; break; }
            }
            if (!ownerAlive)
                Object.RequestStateAuthority();
        }

        RPC_RequestPickup();
    }

    // ------------------------------------------------------------------ Network RPCs

    [Rpc(RpcSources.All, RpcTargets.StateAuthority)]
    public void RPC_RequestPickup(RpcInfo info = default)
    {
        if (!IsSpawned || !Object.HasStateAuthority || Claimed) return;

        PlayerRef requester = info.Source;
        if (requester == PlayerRef.None && Runner != null)
            requester = Runner.LocalPlayer;

        // ตรวจสอบสิทธิ์เจ้าของไอเทม (ป้องกัน Host หรือผู้เล่นอื่นแย่งเก็บของส่วนตัว)
        if (!CanPlayerLoot(requester))
        {
            Debug.LogWarning($"[WorldItem] Pickup rejected: {requester} is not AllowedLooter ({AllowedLooter}).");
            return;
        }

        PlayerCombat picker = null;
        for (int i = 0; i < PlayerCombat.All.Count; i++)
        {
            var p = PlayerCombat.All[i];
            if (p != null && p.IsSpawned && (p.Object.StateAuthority == requester || p.Object.InputAuthority == requester))
            {
                picker = p;
                break;
            }
        }
        if (picker == null && PlayerCombat.Local != null && requester == Runner.LocalPlayer)
            picker = PlayerCombat.Local;

        if (picker == null || picker.IsDead) return;

        float d = Planar(picker.transform.position, transform.position);
        if (d > pickupRadius + Mathf.Max(validationSlack, 3.0f)) return;

        Claimed = true;
        RPC_ConfirmPickup(requester, EnhancementLevel);
    }

    [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
    public void RPC_ConfirmPickup(PlayerRef winner, int enhancementLvl)
    {
        // ซ่อนไอเทมบนหน้าจอทุกคนทันทีที่เก็บสำเร็จ ไม่ค้างลอยรอ despawnDelay!
        _localCollected = true;
        InteractionManager.Unregister(this);
        if (s_promptItem == this) s_promptItem = null;
        ApplyVisual();

        if (Runner == null || Runner.LocalPlayer != winner) return;

        var data = Data;
        var inv = InventoryManager.Local;
        if (data == null || inv == null) return;

        int remainder = inv.AddItem(data, Quantity, enhancementLvl);
        string enhTag = enhancementLvl > 0 ? $" +{enhancementLvl}" : "";
        Debug.Log($"[WorldItem] Local player collected personal/world drop: {Quantity - remainder}x {data.displayName}{enhTag}.");
        PlayerStatusHud.Instance?.ShowToast($"Picked up {data.displayName}{enhTag} x{Quantity - remainder}", ItemData.GetItemTierColor(data), 2.2f);

        if (remainder > 0)
        {
            // คงสิทธิ์เจ้าของไอเทมส่วนตัว (AllowedLooter) และสถานะผู้เล่นโยนทิ้งไว้เสมอเมื่อมีเศษไอเทมเหลือเพราะกระเป๋าเต็ม
            inv.SpawnWorldItem(data, remainder, transform.position, enhancementLvl, allowedLooter: AllowedLooter, isPlayerDropped: IsPlayerDropped);
        }
    }

    // ป้ายแจ้งเตือน [E] ย้ายไปวาดรวมบน uGUI Canvas กลางที่ InteractionPromptUI แล้ว (รองรับ 2K/4K และแก้ไขหน้าตาใน Unity Prefab ได้)

    private static float Planar(Vector3 a, Vector3 b)
    {
        a.y = 0f; b.y = 0f;
        return Vector3.Distance(a, b);
    }
}
