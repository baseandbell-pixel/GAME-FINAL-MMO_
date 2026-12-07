using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.AI;

public enum TownNpcRole
{
    Merchant = 0,
    Blacksmith = 1
}

/// <summary>
/// NPC ประจำเมือง/Safe Zone สำหรับร้านค้า (NPC Merchant) และช่างตีเหล็ก (NPC Blacksmith):
///   - ใช้ช่อง InteractionChannel.NpcTalk (ปุ่ม [G]) ผ่าน InteractionManager กลาง เพื่อไม่ชน [E] เก็บของ/เปิดหีบ
///   - PriorityBias = 0 (ต่ำกว่า [Hold G] ชุบเพื่อนที่มี -1 เสมอ)
///   - ทำงานแบบ Local-Only (ไม่ใส่ NetworkObject, ไม่สร้าง Point Light หรือ Particle หนัก เพื่อคง FPS 4–10 คน)
///   - รองรับการวางเองใน Scene (ลาก customVisualRoot เปลี่ยนโมเดล 3D ในอนาคตได้ทันที) หรือให้ SafeZone สร้างให้อัตโนมัติ
/// </summary>
[DisallowMultipleComponent]
public class TownNpcInteractable : MonoBehaviour, IWorldInteractable
{
    public static readonly List<TownNpcInteractable> All = new List<TownNpcInteractable>();

    [Header("NPC Role & Identity")]
    [SerializeField] private TownNpcRole role = TownNpcRole.Merchant;
    [SerializeField] private string npcName = "Town Merchant";
    [SerializeField] private string subtitle = "Buy & Sell Gear";

    [Header("Interaction")]
    [Min(1.5f)] [SerializeField] private float interactRadius = 3.6f;
    [Min(3.5f)] [SerializeField] private float autoCloseDistance = 5.5f;
    [SerializeField] private bool snapToGroundOnStart = true;

    [Header("Visuals (Optional Custom 3D Model Override)")]
    [Tooltip("ลากโมเดล 3D NPC ที่ต้องการมาใส่ที่นี่ (ระบบจะซ่อนหุ่นจำลองตัวคน แต่ยังคงแผงร้านค้า/ทั่งตีเหล็กไว้ด้านหน้า!)")]
    [SerializeField] private GameObject customVisualRoot;
    [Tooltip("ติ๊กถูกหากต้องการซ่อนแผงร้านค้า/ทั่งตีเหล็กด้านหน้าด้วย")]
    [SerializeField] private bool hideStationProps;
    [SerializeField] private bool showOverheadLabel = true;
    [SerializeField] private float overheadLabelHeight = 2.55f;
    [SerializeField] private float overheadCullDistance = 75f;

    public TownNpcRole Role => role;
    public GameObject CustomVisualRoot => customVisualRoot;
    public string NpcName => string.IsNullOrEmpty(npcName)
        ? (role == TownNpcRole.Merchant ? "Town Merchant" : "Master Blacksmith")
        : npcName;
    public float AutoCloseDistance => autoCloseDistance;

    // ---- IWorldInteractable ----
    public InteractionChannel Channel => InteractionChannel.NpcTalk;
    public int PriorityBias => 0;
    public float InteractionRange => interactRadius;
    public Vector3 InteractionWorldPosition
    {
        get
        {
            if (customVisualRoot != null && customVisualRoot.transform != transform)
                return customVisualRoot.transform.position;
            return transform.position;
        }
    }

    public bool CanInteractNow(PlayerCombat player)
    {
        return isActiveAndEnabled && player != null && player.IsSpawned && !player.IsDead && !GameplayInput.IsBlocked;
    }

    public string GetPromptLabel(PlayerCombat player)
    {
        return role == TownNpcRole.Merchant
            ? $"Open Shop  •  {NpcName}"
            : $"Enhance Gear  •  {NpcName}";
    }

    public Color GetPromptAccentColor(PlayerCombat player)
    {
        return role == TownNpcRole.Merchant
            ? new Color(0.24f, 0.94f, 0.72f, 1f)
            : new Color(1.00f, 0.68f, 0.24f, 1f);
    }

    public void ExecuteInteraction(PlayerCombat player)
    {
        if (player == null || !player.IsSpawned || player.IsDead) return;
        var inv = InventoryManager.Local;
        if (inv == null || !inv.IsActivated) return;

        if (role == TownNpcRole.Merchant)
        {
            ShopPanelUI.OpenForNpc(this, inv);
        }
        else
        {
            BlacksmithPanelUI.OpenForNpc(this, inv);
        }
    }

    // ---- Runtime State ----
    private TextMeshPro _overheadLabel;
    private Transform _labelTransform;
    private NpcAmbientAnimator _ambientAnimator;
    private float _cullDistSq;

    public void NotifyConversationState(bool talking, Transform playerTransform)
    {
        if (_ambientAnimator == null)
            _ambientAnimator = GetComponent<NpcAmbientAnimator>();
        _ambientAnimator?.SetTalking(talking, playerTransform);
    }

    private void OnEnable()
    {
        if (!All.Contains(this)) All.Add(this);
        InteractionManager.Register(this);
    }

    private void OnDisable()
    {
        All.Remove(this);
        InteractionManager.Unregister(this);
    }

    private void Start()
    {
        // หากผู้ใช้ย้ายโมเดล NPC (customVisualRoot) ใน Scene View ให้ดึงตัวร้านค้า + ป้ายชื่อ + จุดกด [G] ตามไปตรงตำแหน่งใหม่ด้วย!
        if (customVisualRoot != null && customVisualRoot.transform != transform)
        {
            Vector3 diff = customVisualRoot.transform.position - transform.position;
            if (new Vector2(diff.x, diff.z).sqrMagnitude > 0.25f)
            {
                Vector3 targetPos = customVisualRoot.transform.position;
                Quaternion targetRot = customVisualRoot.transform.rotation;
                transform.position = targetPos;
                transform.rotation = targetRot;
                if (customVisualRoot.transform.IsChildOf(transform))
                {
                    customVisualRoot.transform.localPosition = Vector3.zero;
                    customVisualRoot.transform.localRotation = Quaternion.identity;
                }
            }
        }

        // ยกระดับระยะมองเห็นป้าย Merchant/Blacksmith อย่างน้อย 75m (กันค่าที่ Serialize ไว้เดิม 24m ในฉาก)
        if (overheadCullDistance < 75f) overheadCullDistance = 75f;
        _cullDistSq = overheadCullDistance * overheadCullDistance;
        _ambientAnimator = GetComponent<NpcAmbientAnimator>();

        if (snapToGroundOnStart)
        {
            SnapToGround();
        }

        // สร้าง Collider พื้นฐานกันเดินทะลุตัว NPC เสมอ
        EnsureBodyCollider();

        // หากยังไม่มีโมเดล 3D จริง ให้สร้างหุ่นจำลองตัวคนเบื้องต้น
        if (customVisualRoot == null && transform.Find("ProceduralNpcBody") == null)
        {
            BuildProceduralHumanoidBody();
        }

        // แผงร้านค้า (Merchant) และทั่งตีเหล็ก+เตาหลอม (Blacksmith) สร้างไว้ด้านหน้าเสมอ (เว้นแต่ตั้ง hideStationProps=true)
        if (!hideStationProps && transform.Find("NpcStationProps") == null)
        {
            BuildStationProps();
        }

        if (showOverheadLabel && _overheadLabel == null)
        {
            BuildOverheadLabel();
        }
    }

    private void LateUpdate()
    {
        if (_overheadLabel == null || _labelTransform == null) return;

        var cam = MultiplayerPerformanceManager.CachedMainCamera;
        if (cam == null) return;

        Vector3 delta = cam.transform.position - transform.position;
        float distSq = delta.sqrMagnitude;
        bool visible = !GameplayInput.IsBlocked && distSq <= _cullDistSq;
        if (_overheadLabel.enabled != visible)
            _overheadLabel.enabled = visible;

        if (visible)
        {
            float dist = Mathf.Sqrt(distSq);
            // ระยะใกล้ (<= 9m): คงขนาดกะทัดรัดไม่ใหญ่เกินร้านค้า / ระยะกลาง-ไกล: ขยายชัดขึ้นตามระยะและค่อยๆ จางก่อนพ้น 75m
            float scale = dist <= 9f
                ? 0.85f
                : Mathf.Clamp(0.85f + (dist - 9f) * 0.028f, 0.85f, 2.55f);
            float extraLift = dist <= 9f
                ? 0f
                : Mathf.Clamp((dist - 9f) * 0.020f, 0f, 1.35f);

            _labelTransform.localPosition = new Vector3(0f, overheadLabelHeight + extraLift, 0f);
            _labelTransform.localScale = Vector3.one * scale;
            _labelTransform.rotation = cam.transform.rotation;

            float fadeStart = overheadCullDistance * 0.74f;
            float alpha = dist > fadeStart
                ? Mathf.Clamp01(1f - (dist - fadeStart) / Mathf.Max(1f, overheadCullDistance - fadeStart))
                : 1f;
            if (Mathf.Abs(_overheadLabel.alpha - alpha) > 0.01f)
                _overheadLabel.alpha = alpha;
        }
    }

    public void Configure(TownNpcRole newRole, string displayName, string sub)
    {
        role = newRole;
        npcName = displayName;
        subtitle = sub;
        if (_overheadLabel != null) UpdateOverheadLabelText();
    }

    public void SnapToGround()
    {
        Vector3 pos = transform.position;
        float groundY = SandboxWorldSpawner.SampleGroundY(pos, pos.y);
        transform.position = new Vector3(pos.x, groundY, pos.z);
    }

    /// <summary>
    /// ตรวจหา NPC Merchant และ NPC Blacksmith ในฉาก หากยังไม่มีตัวใดตัวหนึ่ง จะสร้างให้อัตโนมัติภายในขอบเขต SafeZone
    /// </summary>
    public static void EnsureDefaultTownNpcsAtSafeZone(SafeZone zone)
    {
        if (zone == null) return;

        bool hasMerchant = false;
        bool hasBlacksmith = false;
        for (int i = 0; i < All.Count; i++)
        {
            var n = All[i];
            if (n == null) continue;
            if (n.role == TownNpcRole.Merchant) hasMerchant = true;
            else if (n.role == TownNpcRole.Blacksmith) hasBlacksmith = true;
        }

        // ใช้ ReconnectSpawnPosition (ลานเกิดกลางเมือง) แทน Center เผื่อตรงกลาง SafeZone เป็นน้ำพุหรืออนุสาวรีย์
        Vector3 anchor = zone.ReconnectSpawnPosition;
        float dist = Mathf.Clamp(zone.Radius * 0.45f, 5.5f, 12.0f);

        if (!hasMerchant)
        {
            Vector3 mPos = anchor + new Vector3(-dist, 0f, 6.0f);
            mPos.y = SandboxWorldSpawner.SampleGroundY(mPos, anchor.y);
            SpawnProceduralNpc("NPC_Merchant", TownNpcRole.Merchant, "Town Merchant", "Potions & Supplies", mPos, anchor);
        }

        if (!hasBlacksmith)
        {
            Vector3 bPos = anchor + new Vector3(dist, 0f, 6.0f);
            bPos.y = SandboxWorldSpawner.SampleGroundY(bPos, anchor.y);
            SpawnProceduralNpc("NPC_Blacksmith", TownNpcRole.Blacksmith, "Master Blacksmith", "5-Bar Gear Forge", bPos, anchor);
        }
    }

    public static TownNpcInteractable SpawnProceduralNpc(
        string objectName,
        TownNpcRole npcRole,
        string displayName,
        string sub,
        Vector3 worldPos,
        Vector3 lookAtPoint)
    {
        var go = new GameObject(objectName);
        go.transform.position = worldPos;

        Vector3 lookDir = lookAtPoint - worldPos;
        lookDir.y = 0f;
        if (lookDir.sqrMagnitude > 0.01f)
            go.transform.rotation = Quaternion.LookRotation(lookDir.normalized, Vector3.up);

        var npc = go.AddComponent<TownNpcInteractable>();
        npc.Configure(npcRole, displayName, sub);
        return npc;
    }

    // ------------------------------------------------------------------ ป้ายชื่อลอยเหนือหัว (Zero-GC + Distance Culling)

    private void BuildOverheadLabel()
    {
        var signGo = new GameObject("OverheadSign");
        signGo.transform.SetParent(transform, false);
        _overheadLabel = signGo.AddComponent<TextMeshPro>();
        // ต้องเก็บ transform หลัง AddComponent<TextMeshPro>() เพราะ TMP จะเปลี่ยน Transform เป็น RectTransform!
        _labelTransform = _overheadLabel.transform;
        _labelTransform.localPosition = new Vector3(0f, overheadLabelHeight, 0f);
        _overheadLabel.fontSize = 2.8f;
        _overheadLabel.fontStyle = FontStyles.Bold;
        _overheadLabel.alignment = TextAlignmentOptions.Center;
        _overheadLabel.textWrappingMode = TextWrappingModes.NoWrap;
        _overheadLabel.outlineWidth = 0.22f;
        _overheadLabel.outlineColor = new Color32(10, 8, 6, 235);
        _overheadLabel.color = role == TownNpcRole.Merchant
            ? new Color(0.32f, 0.98f, 0.74f, 1f)
            : new Color(1.00f, 0.74f, 0.28f, 1f);
        UpdateOverheadLabelText();
    }

    private void UpdateOverheadLabelText()
    {
        if (_overheadLabel == null) return;
        string tag = role == TownNpcRole.Merchant ? "MERCHANT" : "BLACKSMITH";
        string subText = string.IsNullOrEmpty(subtitle)
            ? (role == TownNpcRole.Merchant ? "Buy & Sell" : "Enhance Gear")
            : subtitle;
        _overheadLabel.text = $"{tag}\n<size=68%>{NpcName} • {subText}</size>\n<size=62%>[G] Interact</size>";
    }

    // ------------------------------------------------------------------ โมเดลเบื้องต้น & แผงร้าน/ทั่งตีเหล็ก (URP-Safe, Zero Lights)

    private void EnsureBodyCollider()
    {
        var bodyCol = gameObject.GetComponent<CapsuleCollider>();
        if (bodyCol == null)
        {
            bodyCol = gameObject.AddComponent<CapsuleCollider>();
            bodyCol.center = new Vector3(0f, 0.95f, 0f);
            bodyCol.radius = 0.45f;
            bodyCol.height = 1.90f;
        }
    }

    private void BuildProceduralHumanoidBody()
    {
        var root = new GameObject("ProceduralNpcBody");
        root.transform.SetParent(transform, false);

        Color skin = new Color(0.86f, 0.72f, 0.58f, 1f);
        Color darkWood = new Color(0.28f, 0.18f, 0.11f, 1f);
        Color ironDark = new Color(0.22f, 0.25f, 0.30f, 1f);

        bool isMerchant = role == TownNpcRole.Merchant;
        Color primaryCoat = isMerchant ? new Color(0.11f, 0.42f, 0.34f, 1f) : new Color(0.30f, 0.18f, 0.14f, 1f);
        Color accentTrim = isMerchant ? new Color(0.92f, 0.76f, 0.28f, 1f) : new Color(0.96f, 0.50f, 0.14f, 1f);

        CreatePart(root.transform, "BaseRing", PrimitiveType.Cylinder,
            new Vector3(0f, 0.03f, 0f), new Vector3(1.5f, 0.03f, 1.5f), Quaternion.identity,
            accentTrim, unlit: true);

        CreatePart(root.transform, "Torso", PrimitiveType.Capsule,
            new Vector3(0f, 0.95f, 0f), new Vector3(0.62f, 0.78f, 0.52f), Quaternion.identity, primaryCoat);

        CreatePart(root.transform, "Mantle", PrimitiveType.Cube,
            new Vector3(0f, 1.32f, 0f), new Vector3(0.74f, 0.18f, 0.44f), Quaternion.identity, accentTrim);

        CreatePart(root.transform, "Head", PrimitiveType.Sphere,
            new Vector3(0f, 1.66f, 0f), new Vector3(0.38f, 0.40f, 0.38f), Quaternion.identity, skin);

        if (isMerchant)
        {
            CreatePart(root.transform, "MerchantHatBrim", PrimitiveType.Cylinder,
                new Vector3(0f, 1.84f, 0f), new Vector3(0.64f, 0.03f, 0.64f), Quaternion.identity, primaryCoat);
            CreatePart(root.transform, "MerchantHatTop", PrimitiveType.Cylinder,
                new Vector3(0f, 1.96f, 0f), new Vector3(0.36f, 0.12f, 0.36f), Quaternion.identity, accentTrim);
        }
        else
        {
            CreatePart(root.transform, "SmithBand", PrimitiveType.Cylinder,
                new Vector3(0f, 1.76f, 0f), new Vector3(0.42f, 0.06f, 0.42f), Quaternion.identity, accentTrim);
            CreatePart(root.transform, "HammerHandle", PrimitiveType.Cube,
                new Vector3(0.46f, 1.04f, 0.34f), new Vector3(0.08f, 0.65f, 0.08f), Quaternion.Euler(35f, 0f, -18f), darkWood);
            CreatePart(root.transform, "HammerHead", PrimitiveType.Cube,
                new Vector3(0.55f, 1.30f, 0.50f), new Vector3(0.24f, 0.18f, 0.34f), Quaternion.Euler(35f, 0f, -18f), ironDark);
        }
    }

    private void BuildStationProps()
    {
        var root = new GameObject("NpcStationProps");
        root.transform.SetParent(transform, false);

        Color darkWood = new Color(0.28f, 0.18f, 0.11f, 1f);
        Color ironDark = new Color(0.22f, 0.25f, 0.30f, 1f);
        bool isMerchant = role == TownNpcRole.Merchant;
        Color primaryCoat = isMerchant ? new Color(0.11f, 0.42f, 0.34f, 1f) : new Color(0.30f, 0.18f, 0.14f, 1f);
        Color accentTrim = isMerchant ? new Color(0.92f, 0.76f, 0.28f, 1f) : new Color(0.96f, 0.50f, 0.14f, 1f);

        if (isMerchant)
        {
            // แผงขายของด้านหน้า NPC (เว้นระยะ 1.15m ให้ตัวละคร 3D ยืนและขยับแขนคุยได้ไม่ทะลุโต๊ะ)
            var stall = new GameObject("MerchantStall");
            stall.transform.SetParent(root.transform, false);
            stall.transform.localPosition = new Vector3(0f, 0f, 1.15f);

            var counter = CreatePart(stall.transform, "Counter", PrimitiveType.Cube,
                new Vector3(0f, 0.50f, 0f), new Vector3(1.85f, 0.96f, 0.72f), Quaternion.identity, darkWood, keepCollider: true);
            AddNavObstacle(counter, new Vector3(1.85f, 1.0f, 0.72f));

            CreatePart(stall.transform, "CounterCloth", PrimitiveType.Cube,
                new Vector3(0f, 1.00f, 0f), new Vector3(1.90f, 0.05f, 0.76f), Quaternion.identity, primaryCoat);
            CreatePart(stall.transform, "HpPotionProp", PrimitiveType.Cylinder,
                new Vector3(-0.48f, 1.16f, 0.04f), new Vector3(0.16f, 0.16f, 0.16f), Quaternion.identity, new Color(0.95f, 0.22f, 0.26f, 1f), unlit: true);
            CreatePart(stall.transform, "StaPotionProp", PrimitiveType.Cylinder,
                new Vector3(-0.22f, 1.15f, -0.04f), new Vector3(0.15f, 0.15f, 0.15f), Quaternion.identity, new Color(0.20f, 0.76f, 1.00f, 1f), unlit: true);
            CreatePart(stall.transform, "GoldPouchProp", PrimitiveType.Sphere,
                new Vector3(0.42f, 1.14f, 0.02f), new Vector3(0.26f, 0.22f, 0.26f), Quaternion.identity, accentTrim);

            CreatePart(stall.transform, "PostL", PrimitiveType.Cube,
                new Vector3(-0.84f, 1.62f, -0.28f), new Vector3(0.10f, 1.44f, 0.10f), Quaternion.identity, darkWood);
            CreatePart(stall.transform, "PostR", PrimitiveType.Cube,
                new Vector3(0.84f, 1.62f, -0.28f), new Vector3(0.10f, 1.44f, 0.10f), Quaternion.identity, darkWood);
            CreatePart(stall.transform, "Awning", PrimitiveType.Cube,
                new Vector3(0f, 2.34f, -0.05f), new Vector3(2.05f, 0.09f, 0.96f), Quaternion.Euler(12f, 0f, 0f), accentTrim);
        }
        else
        {
            // ทั่งตีเหล็ก (Anvil) + เตาหลอมถ่านเรืองแสงด้านหน้าช่าง (เว้นระยะ 1.18m ไม่ชนมือตอนขยับตัว)
            var station = new GameObject("BlacksmithStation");
            station.transform.SetParent(root.transform, false);
            station.transform.localPosition = new Vector3(0f, 0f, 1.18f);

            var anvilBase = CreatePart(station.transform, "AnvilStump", PrimitiveType.Cylinder,
                new Vector3(-0.38f, 0.34f, 0f), new Vector3(0.62f, 0.34f, 0.62f), Quaternion.identity, darkWood, keepCollider: true);
            AddNavObstacle(anvilBase, new Vector3(0.75f, 0.9f, 0.75f));
            CreatePart(station.transform, "AnvilBody", PrimitiveType.Cube,
                new Vector3(-0.38f, 0.78f, 0f), new Vector3(0.78f, 0.28f, 0.40f), Quaternion.identity, ironDark);
            CreatePart(station.transform, "AnvilHorn", PrimitiveType.Cube,
                new Vector3(-0.85f, 0.80f, 0f), new Vector3(0.32f, 0.16f, 0.22f), Quaternion.Euler(0f, 0f, 8f), ironDark);

            var forge = CreatePart(station.transform, "ForgeHearth", PrimitiveType.Cube,
                new Vector3(0.68f, 0.56f, -0.10f), new Vector3(0.86f, 1.10f, 0.80f), Quaternion.identity, new Color(0.24f, 0.22f, 0.25f, 1f), keepCollider: true);
            AddNavObstacle(forge, new Vector3(0.9f, 1.15f, 0.85f));
            CreatePart(station.transform, "ForgeEmbers", PrimitiveType.Cube,
                new Vector3(0.68f, 1.14f, -0.10f), new Vector3(0.62f, 0.10f, 0.56f), Quaternion.identity, new Color(1.00f, 0.44f, 0.08f, 1f), unlit: true);
        }
    }

    private static GameObject CreatePart(
        Transform parent,
        string name,
        PrimitiveType type,
        Vector3 localPos,
        Vector3 localScale,
        Quaternion localRot,
        Color color,
        bool unlit = false,
        bool keepCollider = false)
    {
        var go = GameObject.CreatePrimitive(type);
        go.name = name;
        go.transform.SetParent(parent, false);
        go.transform.localPosition = localPos;
        go.transform.localRotation = localRot;
        go.transform.localScale = localScale;

        if (!keepCollider)
        {
            var col = go.GetComponent<Collider>();
            if (col != null) Destroy(col);
        }

        var rend = go.GetComponent<Renderer>();
        if (rend != null)
        {
            if (unlit) UrpMaterialHelper.ApplyUnlitColor(rend, color);
            else UrpMaterialHelper.ApplyLitColor(rend, color);
            rend.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }

        return go;
    }

    private static void AddNavObstacle(GameObject go, Vector3 size)
    {
        if (go == null) return;
        var nav = go.AddComponent<NavMeshObstacle>();
        nav.shape = NavMeshObstacleShape.Box;
        nav.size = size;
        nav.carving = true;
    }
}
