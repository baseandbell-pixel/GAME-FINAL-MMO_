using System.Collections.Generic;
using Fusion;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// กล่องสมบัติรางวัลประจำแคมป์มอนสเตอร์และบอส (Participation-Locked Personal Treasure Chest):
///   - บันทึกรายชื่อผู้เล่นที่มีส่วนร่วมทำดาเมจในแคมป์นั้น (damage > 0) และล็อกสิทธิ์การเปิดอย่างเคร่งครัด
///   - ผู้เล่นที่ทำดาเมจ 0 (รวมถึง Host ที่ยืนดูเฉยๆ) จะไม่สามารถเปิดกล่องหรือรับรางวัลได้ (Zero-Freeloading Lockout)
///   - เมื่อผู้มีสิทธิ์กดเปิด กล่องจะสุ่มไอเทมตามสัดส่วนดาเมจ (Top DPS ได้โบนัส Epic/Legendary สูงสุด)
///     แล้วสร้างไอเทมตกแบบ Client-Local (LocalPersonalLoot) เฉพาะหน้าจอของคนเปิดเท่านั้น
/// </summary>
[DisallowMultipleComponent]
public class LootChest : MonoBehaviour, IWorldInteractable
{
    public InteractionChannel Channel => InteractionChannel.PickupOrChest;
    public int PriorityBias => 1;
    public float InteractionRange => interactRadius;
    public Vector3 InteractionWorldPosition => transform.position;
    public bool CanInteractNow(PlayerCombat player) => !IsOpened && player != null && player.IsSpawned && !player.IsDead;
    public void ExecuteInteraction(PlayerCombat player) => OpenChest(player);

    public string GetPromptLabel(PlayerCombat player)
    {
        bool eligible = IsLocalPlayerEligible(out ParticipantContribution contrib);
        if (!eligible) return LockedWarningMessage;
        string rankTag = contrib.isTopDps ? "TOP DPS" : $"{contrib.damageShare * 100f:0}% DMG";
        return isBossChest
            ? $"Open Boss Reward Chest ({rankTag})"
            : $"Open Camp Reward Chest ({rankTag})";
    }

    public Color GetPromptAccentColor(PlayerCombat player)
    {
        return IsLocalPlayerEligible(out _)
            ? new Color(1f, 0.85f, 0.25f, 1f)
            : new Color(1f, 0.36f, 0.30f, 1f);
    }
    /// <summary>
    /// โครงสร้างเก็บสัดส่วนการทำดาเมจของผู้เล่นที่มีสิทธิ์เปิดกล่องใบนี้
    /// </summary>
    public struct ParticipantContribution
    {
        public int playerRawEncoded;
        public float damageShare;
        public bool isTopDps;
    }

    // ข้อความแจ้งเตือนมาตรฐานเมื่อผู้เล่นที่ไม่ได้ร่วมสู้พยายามเปิดกล่อง
    public const string LockedWarningMessage = "Locked: You did not participate in this battle";

    // รายการกล่องสมบัติทั้งหมดในฉาก
    public static readonly List<LootChest> All = new List<LootChest>();

    // เวลาสลายตัวของกล่องหลังจากถูกเปิดแล้ว (วินาที) เพื่อให้เห็นอนิเมชัน 5 จังหวะครบก่อนสลาย
    public const float DefaultOpenedDespawnDelay = 4.8f;

    [Header("Chest configuration")]
    [SerializeField] private int campId = 1;
    [SerializeField] private bool isBossChest;
    [SerializeField] private float interactRadius = 3.4f;
    [SerializeField] private int dropsPerChest = 2;
    [SerializeField] private float openedDespawnDelay = DefaultOpenedDespawnDelay;
    [SerializeField] private WorldItem worldItemPrefab;

    // รหัสแคมป์ของกล่องใบนี้
    public int CampId => campId;
    // เป็นกล่องสมบัติของบอสหรือไม่
    public bool IsBossChest => isBossChest;
    // สถานะว่ากล่องถูกเปิดไปแล้วหรือยัง
    public bool IsOpened { get; private set; }
    // เวลาที่เหลือก่อนกล่องที่เปิดแล้วจะสลายไป
    public float DespawnRemainingSeconds => IsOpened ? Mathf.Max(0f, _despawnAtTime - Time.time) : -1f;
    // รายการไอเทมที่สุ่มได้จากการเปิดกล่อง
    public IReadOnlyList<ItemData> DroppedItems => _droppedItems;
    // จำนวนผู้เล่นที่มีส่วนร่วมทำดาเมจและมีสิทธิ์เปิดกล่องนี้
    public int EligibleContributorCount => _eligibleContributors.Count;

    private readonly List<ItemData> _droppedItems = new List<ItemData>();
    private readonly Dictionary<int, ParticipantContribution> _eligibleContributors = new Dictionary<int, ParticipantContribution>();
    // เปิดระบบล็อกสิทธิ์ตามสัดส่วนดาเมจเป็นค่าเริ่มต้นเสมอ (ป้องกันการยืนชุบมือเปิบทุกกรณี)
    private bool _hasParticipationLock = true;
    private float _lastLockedToastAt = -10f;
    private Transform _lidPivot;
    private Transform _visualModelRoot;
    private Transform _padlockPivot;
    private Transform _padlockShackle;
    private Renderer _innerGlowRenderer;
    private Vector3 _padlockStartLocalPos;
    private Quaternion _padlockStartLocalRot;
    private Vector3 _visualBaseScale = Vector3.one;
    private bool _usingStylizedModel;
    private float _openAnimElapsed = -1f;
    private bool _stage3BurstSpawned;
    private bool _stage4CoinsSpawned;
    private readonly List<(Transform tr, Vector3 vel, float spin)> _flyingCoins = new List<(Transform, Vector3, float)>(10);
    private Transform _beaconRing;
    private Light _chestLight;
    private TextMeshPro _worldLabel;
    private float _lidAngle;
    private float _despawnAtTime = -1f;
    private float _bannerUntil = -1f;
    private string _bannerText = "";
    private Color _bannerColor = Color.white;

    /// <summary>
    /// สร้างกล่องสมบัติประจำแคมป์หรือบอสลงในฉาก
    /// </summary>
    public static LootChest SpawnAt(Vector3 position, int campId, WorldItem itemPrefab, bool isBossChest = false, bool replaceExisting = true)
    {
        for (int i = All.Count - 1; i >= 0; i--)
        {
            if (All[i] != null && All[i].campId == campId)
            {
                if (replaceExisting)
                {
                    Destroy(All[i].gameObject);
                    All.RemoveAt(i);
                }
                else
                {
                    return All[i];
                }
            }
        }

        var go = new GameObject(isBossChest ? $"BossTreasureChest_{campId}" : $"CampTreasureChest_{campId}");
        // วางกล่องสมบัติแนบพื้นผิวจริงของแผนที่ (Terrain / Mesh Collider) เพื่อไม่ให้จมใต้เนินหรือลอยกลางอากาศ
        float groundY = SandboxWorldSpawner.SampleGroundY(position, position.y);
        go.transform.position = new Vector3(position.x, groundY, position.z);
        if (isBossChest) go.transform.localScale = new Vector3(1.35f, 1.35f, 1.35f);

        var chest = go.AddComponent<LootChest>();
        chest.campId = campId;
        chest.isBossChest = isBossChest;
        chest.dropsPerChest = isBossChest ? 3 : 2;
        chest.worldItemPrefab = itemPrefab;
        chest.BuildVisuals();
        chest.RefreshParticipationLabel();
        Debug.Log($"[LootChest] Spawned {(isBossChest ? "BOSS " : "")}Camp {campId} Reward Treasure Chest at {go.transform.position}.");
        return chest;
    }

    /// <summary>
    /// กำหนดรายชื่อผู้เล่นที่มีสิทธิ์เปิดกล่องนี้จากสถิติดาเมจสะสมของแคมป์ (ผู้ที่ทำดาเมจ 0 จะถูกล็อกทันที)
    /// </summary>
    public void ConfigureParticipation(IReadOnlyDictionary<int, ParticipantContribution> contributors)
    {
        _eligibleContributors.Clear();
        _hasParticipationLock = true;
        if (contributors != null)
        {
            foreach (var kv in contributors)
            {
                if (kv.Value.damageShare > 0f)
                    _eligibleContributors[kv.Key] = kv.Value;
            }
        }
        RefreshParticipationLabel();
    }

    public int bossDifficultyTier;

    /// <summary>
    /// ตรวจสอบว่าผู้เล่นที่ระบุ (PlayerRef) มีส่วนร่วมทำดาเมจและมีสิทธิ์เปิดกล่องนี้หรือไม่
    /// </summary>
    public bool IsPlayerEligible(PlayerRef playerRef, out ParticipantContribution contribution)
    {
        contribution = default;
        if (!_hasParticipationLock)
        {
            contribution = new ParticipantContribution { playerRawEncoded = playerRef.RawEncoded, damageShare = 1f, isTopDps = false };
            return false;
        }
        if (playerRef == PlayerRef.None) return false;
        return _eligibleContributors.TryGetValue(playerRef.RawEncoded, out contribution) && contribution.damageShare > 0f;
    }

    /// <summary>
    /// ตรวจสอบสิทธิ์ของผู้เล่นเครื่องปัจจุบัน (Local Player)
    /// </summary>
    public bool IsLocalPlayerEligible(out ParticipantContribution contribution)
    {
        contribution = default;
        var local = PlayerCombat.Local;
        PlayerRef localRef = ResolvePlayerRef(local);
        return IsPlayerEligible(localRef, out contribution);
    }

    public bool IsLocalPlayerEligible() => IsLocalPlayerEligible(out _);

    private static PlayerRef ResolvePlayerRef(PlayerCombat player)
    {
        if (player != null)
        {
            if (player.Object != null && player.Object.IsValid && player.Object.StateAuthority != PlayerRef.None)
                return player.Object.StateAuthority;
            if (player.Runner != null && player.Runner.IsRunning && player.Runner.LocalPlayer != PlayerRef.None)
                return player.Runner.LocalPlayer;
        }
        return PlayerRef.None;
    }

    /// <summary>
    /// อัปเดตป้าย 3 มิติเหนือกล่องให้สะท้อนสิทธิ์ของผู้เล่นเครื่องนี้ (เปิดได้ vs ถูกล็อก)
    /// </summary>
    private void RefreshParticipationLabel()
    {
        if (_worldLabel == null || IsOpened) return;

        if (IsLocalPlayerEligible(out ParticipantContribution contrib))
        {
            string rankTag = contrib.isTopDps ? "TOP DPS" : $"{contrib.damageShare * 100f:0}% DMG";
            _worldLabel.text = isBossChest
                ? $"BOSS TREASURE CHEST\n<size=72%>[E] Open Personal Loot ({rankTag})</size>"
                : $"TREASURE CHEST\n<size=72%>[E] Open Personal Reward ({rankTag})</size>";
            _worldLabel.color = new Color(1f, 0.86f, 0.24f, 1f);
            if (_chestLight != null) _chestLight.color = isBossChest ? new Color(1f, 0.55f, 0.18f) : new Color(1f, 0.82f, 0.28f);
        }
        else
        {
            _worldLabel.text = isBossChest
                ? "LOCKED BOSS CHEST\n<size=68%>You did not participate in this battle</size>"
                : "LOCKED TREASURE CHEST\n<size=68%>You did not participate in this battle</size>";
            _worldLabel.color = new Color(1f, 0.34f, 0.28f, 1f);
            if (_chestLight != null) _chestLight.color = new Color(0.85f, 0.18f, 0.16f);
        }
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

    private void Awake()
    {
        if (_lidPivot == null) BuildVisuals();
    }

    /// <summary>
    /// สร้างโมเดลกล่องสมบัติ 3 มิติ พร้อมฝาเปิด-ปิด แสงไฟ และป้ายชื่อลอยเหนือกล่อง
    /// </summary>
    private void BuildVisuals()
    {
        if (_lidPivot != null) return;

        var box = GetComponent<BoxCollider>();
        if (box == null) box = gameObject.AddComponent<BoxCollider>();
        box.center = new Vector3(0f, 0.45f, 0f);
        box.size = new Vector3(1.25f, 0.9f, 0.85f);
        box.isTrigger = false;

        Color glowGold = new Color(1.0f, 0.85f, 0.25f, 1f);

        // โหลดโมเดล Stylized Treasure Chest 3D ตามแบบอ้างอิง (ไม้โอ๊คมีลาย + แถบเหล็กเทาหมุดทองเหลือง + แม่กุญแจแยกส่วน + ฝาโค้งเปิดจากบานพับหลัง)
        GameObject chestPrefab = Resources.Load<GameObject>("Prefabs/StylizedTreasureChest");
        if (chestPrefab != null)
        {
            GameObject model = Instantiate(chestPrefab, transform);
            model.name = "StylizedChestModel";
            model.transform.localPosition = Vector3.zero;
            model.transform.localRotation = Quaternion.identity;
            model.transform.localScale = Vector3.one;
            _visualModelRoot = model.transform;
            _visualBaseScale = Vector3.one;
            _usingStylizedModel = true;

            _lidPivot = FindChildByName(model.transform, "LidPivot");
            _padlockPivot = FindChildByName(model.transform, "PadlockPivot");
            _padlockShackle = FindChildByName(model.transform, "Padlock_Shackle");
            Transform glowTr = FindChildByName(model.transform, "ChestInner_Glow");
            if (glowTr != null)
            {
                _innerGlowRenderer = glowTr.GetComponent<Renderer>();
                if (_innerGlowRenderer != null) _innerGlowRenderer.enabled = false;
            }
            if (_padlockPivot != null)
            {
                _padlockStartLocalPos = _padlockPivot.localPosition;
                _padlockStartLocalRot = _padlockPivot.localRotation;
            }
            // หีบสมบัติบอสแต่งประกายอบอุ่นทอง-แดงเล็กน้อย
            if (isBossChest)
            {
                model.transform.localScale = Vector3.one * 1.08f;
                _visualBaseScale = model.transform.localScale;
            }
        }

        if (_lidPivot == null)
        {
            _usingStylizedModel = false;
            Color woodDark = isBossChest ? new Color(0.45f, 0.08f, 0.12f, 1f) : new Color(0.36f, 0.21f, 0.09f, 1f);
            Color woodLid = isBossChest ? new Color(0.58f, 0.10f, 0.16f, 1f) : new Color(0.44f, 0.26f, 0.11f, 1f);
            Color goldTrim = new Color(0.95f, 0.76f, 0.18f, 1f);

            // Fallback ตัวถังกล่องสมบัติ
            CreatePart(transform, "ChestBase", PrimitiveType.Cube,
                new Vector3(0f, 0.28f, 0f), new Vector3(1.15f, 0.56f, 0.76f), woodDark);
            CreatePart(transform, "BaseTrimLeft", PrimitiveType.Cube,
                new Vector3(-0.38f, 0.28f, 0f), new Vector3(0.10f, 0.58f, 0.80f), goldTrim);
            CreatePart(transform, "BaseTrimRight", PrimitiveType.Cube,
                new Vector3(0.38f, 0.28f, 0f), new Vector3(0.10f, 0.58f, 0.80f), goldTrim);

            var pivotGo = new GameObject("LidPivot");
            pivotGo.transform.SetParent(transform, false);
            pivotGo.transform.localPosition = new Vector3(0f, 0.56f, -0.38f);
            _lidPivot = pivotGo.transform;

            CreatePart(_lidPivot, "ChestLid", PrimitiveType.Cube,
                new Vector3(0f, 0.15f, 0.38f), new Vector3(1.19f, 0.30f, 0.80f), woodLid);
            CreatePart(_lidPivot, "LidTrimLeft", PrimitiveType.Cube,
                new Vector3(-0.38f, 0.16f, 0.38f), new Vector3(0.11f, 0.32f, 0.83f), goldTrim);
            CreatePart(_lidPivot, "LidTrimRight", PrimitiveType.Cube,
                new Vector3(0.38f, 0.16f, 0.38f), new Vector3(0.11f, 0.32f, 0.83f), goldTrim);
            CreatePart(_lidPivot, "ChestLock", PrimitiveType.Cube,
                new Vector3(0f, 0.04f, 0.79f), new Vector3(0.20f, 0.24f, 0.08f), glowGold);
        }

        // วงแหวนเรืองแสงบนพื้น (ใช้ URP Unlit ถาวรเพื่อไม่ให้เป็นสีชมพูใน Standalone Build)
        var ring = CreatePart(transform, "ChestBeacon", PrimitiveType.Cylinder,
            new Vector3(0f, 0.02f, 0f), new Vector3(1.85f, 0.015f, 1.85f),
            isBossChest ? new Color(1f, 0.45f, 0.12f, 1f) : new Color(1f, 0.82f, 0.22f, 1f),
            unlit: true);
        _beaconRing = ring.transform;

        // แสงไฟส่องสว่างรอบกล่อง
        var lightGo = new GameObject("ChestLight");
        lightGo.transform.SetParent(transform, false);
        lightGo.transform.localPosition = new Vector3(0f, 1.15f, 0f);
        _chestLight = lightGo.AddComponent<Light>();
        _chestLight.type = LightType.Point;
        _chestLight.color = isBossChest ? new Color(1f, 0.55f, 0.18f) : new Color(1f, 0.82f, 0.28f);
        _chestLight.intensity = isBossChest ? 3.4f : 2.5f;
        _chestLight.range = isBossChest ? 7.0f : 5.5f;

        // ป้ายข้อความ 3 มิติเหนือกล่อง
        var labelGo = new GameObject("ChestLabel");
        labelGo.transform.SetParent(transform, false);
        labelGo.transform.localPosition = new Vector3(0f, 1.55f, 0f);
        _worldLabel = labelGo.AddComponent<TextMeshPro>();
        _worldLabel.text = isBossChest
            ? "BOSS TREASURE CHEST\n<size=75%>[E] Open Personal High-Tier Loot</size>"
            : "TREASURE CHEST\n<size=75%>[E] Open Personal Reward</size>";
        _worldLabel.fontSize = 2.6f;
        _worldLabel.alignment = TextAlignmentOptions.Center;
        _worldLabel.color = new Color(1f, 0.86f, 0.24f, 1f);
        _worldLabel.textWrappingMode = TextWrappingModes.NoWrap;
    }

    /// <summary>
    /// สร้างชิ้นส่วนของกล่องสมบัติพร้อมผูก URP Material ถาวรผ่าน UrpMaterialHelper (แก้ปัญหาสีชมพูใน Standalone Build)
    /// </summary>
    private static GameObject CreatePart(Transform parent, string partName, PrimitiveType type, Vector3 localPos, Vector3 localScale, Color color, bool unlit = false)
    {
        GameObject part = GameObject.CreatePrimitive(type);
        part.name = partName;
        var col = part.GetComponent<Collider>();
        if (col != null) Destroy(col);

        part.transform.SetParent(parent, false);
        part.transform.localPosition = localPos;
        part.transform.localScale = localScale;

        var r = part.GetComponent<Renderer>();
        if (unlit)
            UrpMaterialHelper.ApplyUnlitColor(r, color);
        else
            UrpMaterialHelper.ApplyLitColor(r, color);
        return part;
    }

    private static Transform FindChildByName(Transform root, string targetName)
    {
        if (root == null) return null;
        if (root.name == targetName) return root;
        for (int i = 0; i < root.childCount; i++)
        {
            Transform found = FindChildByName(root.GetChild(i), targetName);
            if (found != null) return found;
        }
        return null;
    }

    private void SpawnCelebrationCoins()
    {
        Color goldCol = new Color(1.0f, 0.82f, 0.22f, 1f);
        int count = isBossChest ? 10 : 7;
        for (int i = 0; i < count; i++)
        {
            GameObject coin = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            coin.name = "FlyingGoldCoin";
            var col = coin.GetComponent<Collider>();
            if (col != null) Destroy(col);
            coin.transform.SetParent(transform, false);
            coin.transform.localPosition = new Vector3(Random.Range(-0.28f, 0.28f), 0.50f, Random.Range(-0.14f, 0.14f));
            coin.transform.localScale = new Vector3(0.10f, 0.015f, 0.10f);
            var r = coin.GetComponent<Renderer>();
            if (r != null)
            {
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                UrpMaterialHelper.ApplyUnlitColor(r, goldCol);
            }
            float ang = (i / (float)count) * Mathf.PI * 2f + Random.Range(-0.25f, 0.25f);
            float spd = Random.Range(0.9f, 1.8f);
            Vector3 vel = new Vector3(Mathf.Cos(ang) * spd, Random.Range(2.8f, 4.1f), Mathf.Sin(ang) * spd);
            _flyingCoins.Add((coin.transform, vel, Random.Range(420f, 760f)));
        }
    }

    private void Update()
    {
        // อนิเมชันเปิดหีบ 5 จังหวะตาม Storyboard:
        // 1. Closed Idle -> 2. Unlock & Padlock Pop + Squash -> 3. Fast Open -> 4. Overshoot 98° + Coins/Sparkles -> 5. Settle 75° + Golden Glow
        if (IsOpened)
        {
            if (_openAnimElapsed < 0f) _openAnimElapsed = 0f;
            _openAnimElapsed += Time.deltaTime;
            float t = _openAnimElapsed;

            // ทั้ง ModelRoot ของ FBX (-90°X -> Blender Z-up) และ Fallback ต่างเปิดฝาขึ้น-ไปข้างหลังที่มุม -X
            float targetDeg = 0f;
            Vector3 squash = Vector3.one;

            if (t < 0.24f)
            {
                // Stage 2: Unlock & Anticipation (แม่กุญแจดีดหลุด + ตัวหีบย่อรับแรง)
                float u = t / 0.24f;
                float ease = Mathf.Sin(u * Mathf.PI);
                squash = new Vector3(1f + 0.07f * ease, 1f - 0.10f * ease, 1f + 0.07f * ease);
                targetDeg = 0f;
                if (_padlockShackle != null)
                    _padlockShackle.localPosition = _usingStylizedModel
                        ? new Vector3(0f, 0f, u * 0.045f)
                        : new Vector3(0f, u * 0.045f, 0f);
                if (_padlockPivot != null)
                {
                    // เด้งออกจากตัวล็อกไปด้านหน้า (+Z ใน Unity = -Y ใน Blender local) แล้วตกลงพื้น (-Z ใน Blender local)
                    float arcUp = Mathf.Sin(u * Mathf.PI) * 0.18f - u * u * 0.34f;
                    _padlockPivot.localPosition = _usingStylizedModel
                        ? _padlockStartLocalPos + new Vector3(u * 0.16f, -u * 0.26f, arcUp)
                        : _padlockStartLocalPos + new Vector3(u * 0.16f, arcUp, u * 0.26f);
                    _padlockPivot.localRotation = _padlockStartLocalRot * Quaternion.Euler(u * 82f, u * 25f, -u * 38f);
                }
            }
            else if (t < 0.44f)
            {
                // Stage 3: Opening Fast (ดีดฝาเปิดเร็ว + แสงทองพุ่งครั้งแรก)
                float u = (t - 0.24f) / 0.20f;
                float easeOut = 1f - (1f - u) * (1f - u);
                targetDeg = Mathf.Lerp(0f, 82f, easeOut);
                squash = new Vector3(Mathf.Lerp(1.04f, 0.95f, easeOut), Mathf.Lerp(0.93f, 1.07f, easeOut), Mathf.Lerp(1.04f, 0.95f, easeOut));
                if (!_stage3BurstSpawned)
                {
                    _stage3BurstSpawned = true;
                    if (_innerGlowRenderer != null) _innerGlowRenderer.enabled = true;
                }
            }
            else if (t < 0.62f)
            {
                // Stage 4: Overshoot Wide past 90° (98° + ระเบิดแสง + เหรียญทองกระเด็น!)
                float u = (t - 0.44f) / 0.18f;
                targetDeg = Mathf.Lerp(82f, 98f, Mathf.Sin(u * Mathf.PI * 0.5f));
                squash = Vector3.Lerp(new Vector3(0.95f, 1.07f, 0.95f), new Vector3(1.02f, 0.98f, 1.02f), u);
                if (!_stage4CoinsSpawned)
                {
                    _stage4CoinsSpawned = true;
                    // เอาก้อนหิน/เหรียญที่เด้งออกจากหีบออกทั้งหมด คงไว้เฉพาะอนิเมชันเปิดหีบและแสงทอง
                }
            }
            else if (t < 0.88f)
            {
                // Stage 5a: Settle back from 98° -> 75°
                float u = (t - 0.62f) / 0.26f;
                float smooth = u * u * (3f - 2f * u);
                targetDeg = Mathf.Lerp(98f, 75f, smooth);
                squash = Vector3.Lerp(new Vector3(1.02f, 0.98f, 1.02f), Vector3.one, smooth);
            }
            else
            {
                // Stage 5b: Gentle open settle (75° + golden glow pulse)
                targetDeg = 75f + Mathf.Sin((t - 0.88f) * 3.0f) * 1.2f;
                squash = Vector3.one;
            }

            _lidAngle = -targetDeg;
            if (_lidPivot != null)
                _lidPivot.localRotation = Quaternion.Euler(_lidAngle, 0f, 0f);
            if (_visualModelRoot != null)
                _visualModelRoot.localScale = Vector3.Scale(_visualBaseScale, squash);

            if (_chestLight != null)
            {
                float baseInt = isBossChest ? 3.4f : 2.5f;
                float burst = (t >= 0.24f && t <= 0.95f) ? Mathf.Sin(Mathf.Clamp01((t - 0.24f) / 0.71f) * Mathf.PI) * 5.0f : 0f;
                float glowLoop = t > 0.88f ? (1.2f + Mathf.Sin(Time.time * 4.5f) * 0.45f) : 0f;
                _chestLight.intensity = baseInt + burst + glowLoop;
            }

            // อัปเดตเหรียญทองกระเด็นหมุนกลางอากาศ
            for (int i = _flyingCoins.Count - 1; i >= 0; i--)
            {
                var c = _flyingCoins[i];
                if (c.tr == null) { _flyingCoins.RemoveAt(i); continue; }
                c.vel.y -= 9.2f * Time.deltaTime;
                Vector3 p = c.tr.localPosition + c.vel * Time.deltaTime;
                if (p.y < 0.03f)
                {
                    p.y = 0.03f;
                    c.vel.y = Mathf.Abs(c.vel.y) * 0.35f;
                    c.vel.x *= 0.68f;
                    c.vel.z *= 0.68f;
                }
                c.tr.localPosition = p;
                c.tr.Rotate(c.spin * Time.deltaTime, c.spin * 0.6f * Time.deltaTime, 0f, Space.Self);
                _flyingCoins[i] = c;
            }

            // ย่อขนาดลงอย่างนุ่มนวลในช่วง 0.8 วินาทีสุดท้ายก่อนสลายหายไป
            float remain = _despawnAtTime - Time.time;
            if (remain <= 0.8f && remain > 0f)
            {
                float s = Mathf.Clamp01(remain / 0.8f) * (isBossChest ? 1.35f : 1f);
                transform.localScale = new Vector3(s, s, s);
            }
            else if (remain <= 0f)
            {
                Debug.Log($"[LootChest] Opened chest for Camp {campId} despawned cleanly (ready for next respawn cycle).");
                Destroy(gameObject);
                return;
            }
        }
        else if (_visualModelRoot != null)
        {
            // Stage 1: Closed Idle breathing subtle pulse
            float idleBreath = 1f + Mathf.Sin(Time.time * 2.6f) * 0.012f;
            _visualModelRoot.localScale = new Vector3(_visualBaseScale.x * idleBreath, _visualBaseScale.y * (2f - idleBreath), _visualBaseScale.z * idleBreath);
        }

        if (_beaconRing != null && !IsOpened)
        {
            float pulse = 1.80f + Mathf.Sin(Time.time * 3.2f) * 0.12f;
            _beaconRing.localScale = new Vector3(pulse, 0.015f, pulse);
        }

        var cam = MultiplayerPerformanceManager.CachedMainCamera;
        if (cam != null && _worldLabel != null)
        {
            float dist = Vector3.Distance(cam.transform.position, transform.position);
            bool visible = !GameplayInput.IsBlocked && dist <= 65f;
            if (_worldLabel.enabled != visible) _worldLabel.enabled = visible;
            if (visible)
            {
                float s = dist <= 8f ? 0.85f : Mathf.Clamp(0.85f + (dist - 8f) * 0.028f, 0.85f, 2.35f);
                float lift = dist <= 8f ? 0f : Mathf.Clamp((dist - 8f) * 0.018f, 0f, 1.15f);
                _worldLabel.transform.localPosition = new Vector3(0f, 1.55f + lift, 0f);
                _worldLabel.transform.localScale = Vector3.one * s;
                _worldLabel.transform.rotation = cam.transform.rotation;
                float alpha = dist > 48f ? Mathf.Clamp01(1f - (dist - 48f) / 17f) : 1f;
                if (Mathf.Abs(_worldLabel.alpha - alpha) > 0.01f) _worldLabel.alpha = alpha;
            }
        }

        if (Time.unscaledTime < _bannerUntil && !string.IsNullOrEmpty(_bannerText))
        {
            PlayerStatusHud.Instance?.ShowToast(_bannerText, _bannerColor, Mathf.Clamp(_bannerUntil - Time.unscaledTime, 1.5f, 4f));
            _bannerUntil = -1f;
        }
        // การกดเปิดหีบสมบัติด้วยปุ่ม [E] ถูกรวมศูนย์ไว้ที่ InteractionManager แล้ว (ทำงานทีละ 1 เป้าหมายที่ใกล้ที่สุด)
    }

    public bool IsPlayerInRange(PlayerCombat player)
    {
        if (player == null) return false;
        Vector3 a = transform.position;
        Vector3 b = player.transform.position;
        a.y = 0f;
        b.y = 0f;
        return Vector3.Distance(a, b) <= interactRadius;
    }

    /// <summary>
    /// เปิดกล่องสมบัติสำหรับผู้เล่นที่มีส่วนร่วมทำดาเมจเท่านั้น (บล็อกผู้เล่นที่ทำดาเมจ 0 รวมถึง Host)
    /// สุ่มไอเทมตามสัดส่วนดาเมจและสร้างแบบ Client-Local (LocalPersonalLoot) เฉพาะหน้าจอคนเปิด
    /// </summary>
    public List<ItemData> OpenChest(PlayerCombat opener = null, float? overrideDamageShare = null, bool? overrideIsTopDps = null)
    {
        if (IsOpened) return _droppedItems;
        if (opener == null) opener = PlayerCombat.Local;

        PlayerRef looterRef = ResolvePlayerRef(opener);
        return OpenChestForPlayer(looterRef, overrideDamageShare, overrideIsTopDps);
    }

    /// <summary>
    /// ตรวจสอบสิทธิ์และเปิดกล่องสำหรับ PlayerRef ที่ระบุ (ใช้ได้ทั้งการเล่นจริงและการทดสอบจำลอง Host vs Client)
    /// </summary>
    public List<ItemData> OpenChestForPlayer(PlayerRef looterRef, float? overrideDamageShare = null, bool? overrideIsTopDps = null)
    {
        if (IsOpened) return _droppedItems;

        // ตรวจสอบสิทธิ์การมีส่วนร่วมในการต่อสู้อย่างเคร่งครัด (Zero-Freeloading Lockout)
        if (!IsPlayerEligible(looterRef, out ParticipantContribution contrib))
        {
            if (Time.unscaledTime - _lastLockedToastAt >= 1.2f)
            {
                _lastLockedToastAt = Time.unscaledTime;
                PlayerStatusHud.Instance?.ShowToast(LockedWarningMessage, new Color(1f, 0.30f, 0.25f), 3.0f);
            }
            _bannerText = LockedWarningMessage;
            _bannerColor = new Color(1f, 0.32f, 0.26f, 1f);
            _bannerUntil = Time.unscaledTime + 2.8f;
            Debug.LogWarning($"[LootChest] Access DENIED on Camp {campId} for {looterRef}: {LockedWarningMessage}");
            return _droppedItems;
        }

        IsOpened = true;
        _despawnAtTime = Time.time + Mathf.Max(0.5f, openedDespawnDelay);

        float effectiveShare = overrideDamageShare.HasValue ? Mathf.Clamp01(overrideDamageShare.Value) : contrib.damageShare;
        bool effectiveTopDps = overrideIsTopDps.HasValue ? overrideIsTopDps.Value : contrib.isTopDps;

        _droppedItems.Clear();
        ItemTier highestTier = ItemTier.Normal;
        int count = Mathf.Max(1, dropsPerChest);
        bool highTierBossChest = LootDropSystem.ShouldGuaranteeGoldInBossChest(isBossChest, bossDifficultyTier);

        for (int i = 0; i < count; i++)
        {
            var localLooter = PlayerCombat.Local;
            int looterLvl = (localLooter != null && localLooter.IsSpawned) ? localLooter.NetworkLevel : 0;

            ItemData rolled;
            ItemTier rolledTier;
            if (highTierBossChest && i == 0)
            {
                // กล่องบอสระดับสูง (Heroic / Mythic+): การันตีของระดับทอง (Legendary) อย่างน้อย 1 ชิ้นเสมอ!
                rolledTier = ItemTier.Legendary;
                rolled = ItemRegistry.GetRandomItemOfTier(ItemTier.Legendary);
            }
            else
            {
                rolled = LootDropSystem.RollDamageWeightedLoot(
                    isBossChest,
                    effectiveShare,
                    effectiveTopDps,
                    out rolledTier,
                    out _,
                    isChest: true,
                    bossDifficultyTier: bossDifficultyTier,
                    looterLevel: looterLvl,
                    allowMythicPromotion: !highTierBossChest);
            }

            if (rolled == null) continue;

            _droppedItems.Add(rolled);
            if (rolledTier > highestTier) highestTier = rolledTier;

            float angle = (i / (float)count) * Mathf.PI * 2f + 0.4f;
            Vector3 dropOffset = new Vector3(Mathf.Cos(angle) * 1.45f, 0.45f, Mathf.Sin(angle) * 1.45f);
            Vector3 dropPos = transform.position + dropOffset;

            // สร้างไอเทมดรอปแบบ Client-Local แท้จริง (ผู้เล่นอื่นในห้องจะไม่เห็น Ghost Object บนพื้น)
            string sourceLabel = isBossChest ? "Boss Chest" : "Camp Chest";
            LocalPersonalLoot localDrop = LocalPersonalLoot.SpawnLocal(dropPos, rolled, 1, 0, LocalPersonalLoot.DefaultLifetimeSeconds, sourceLabel);

            if (localDrop == null && InventoryManager.Local != null)
            {
                InventoryManager.Local.AddItem(rolled, 1);
            }

            Debug.Log($"[LootChest] {(isBossChest ? "Boss " : "")}Camp {campId} Chest (DiffTier={bossDifficultyTier}) rolled client-local loot [{ItemData.GetTierDisplayName(rolledTier)}] -> {rolled.displayName} for {looterRef} (Share={effectiveShare * 100f:0}%, TopDPS={effectiveTopDps}).");
        }

        // กล่องบอสระดับสูง (Heroic / Mythic+): โอกาสออกไอเทมระดับแดง (Mythic) 5% คงที่ (ดรอปเพิ่มคู่กับของทองการันตี!)
        if (LootDropSystem.TryRollHighTierBossChestMythic(isBossChest, bossDifficultyTier))
        {
            ItemData mythicItem = ItemRegistry.GetRandomItemOfTier(ItemTier.Mythic);
            if (mythicItem != null)
            {
                _droppedItems.Add(mythicItem);
                if (ItemTier.Mythic > highestTier) highestTier = ItemTier.Mythic;
                Vector3 mythicPos = transform.position + new Vector3(0f, 0.52f, -1.45f);
                LocalPersonalLoot mythicDrop = LocalPersonalLoot.SpawnLocal(mythicPos, mythicItem, 1, 0, LocalPersonalLoot.DefaultLifetimeSeconds, "Mythic Boss Chest");
                if (mythicDrop == null && InventoryManager.Local != null)
                    InventoryManager.Local.AddItem(mythicItem, 1);
                PlayerStatusHud.Instance?.ShowToast(
                    GameLocalization.Tf("★ MYTHIC RED DROP! {0} x1", "★ ดรอปไอเทมระดับแดง (MYTHIC)! {0} x1", mythicItem.displayName),
                    ItemData.GetTierColor(ItemTier.Mythic), 4.6f);
                Debug.Log($"[LootChest] High-Tier Boss Chest (DiffTier={bossDifficultyTier}) hit 5% MYTHIC (Red) drop -> {mythicItem.displayName} for {looterRef}!");
            }
        }

        // ดรอปแร่แสง / แร่มืดระดับลึกลับ (5%) เฉพาะบอสระดับยากขึ้นไป (Heroic / Mythic+)
        if (LootDropSystem.TryRollMysticOreFromBoss(isBossChest, bossDifficultyTier, out string oreId))
        {
            ItemData oreItem = ItemRegistry.Get(oreId);
            if (oreItem != null)
            {
                _droppedItems.Add(oreItem);
                if (oreItem.tier > highestTier) highestTier = oreItem.tier;
                Vector3 orePos = transform.position + new Vector3(0f, 0.50f, 1.55f);
                LocalPersonalLoot oreDrop = LocalPersonalLoot.SpawnLocal(orePos, oreItem, 1, 0, LocalPersonalLoot.DefaultLifetimeSeconds, "Mystic Boss Ore");
                if (oreDrop == null && InventoryManager.Local != null)
                    InventoryManager.Local.AddItem(oreItem, 1);
                PlayerStatusHud.Instance?.ShowToast(
                    GameLocalization.Tf("✦ MYSTIC ORE DROP! {0} x1", "✦ ดรอปแร่ระดับลึกลับ! {0} x1", oreItem.displayName),
                    ItemData.GetTierColor(ItemTier.Mystic), 4.2f);
            }
        }

        if (_beaconRing != null) _beaconRing.gameObject.SetActive(false);
        if (_chestLight != null) _chestLight.color = ItemData.GetTierColor(highestTier);

        string summary = _droppedItems.Count > 0
            ? string.Join("  +  ", _droppedItems.ConvertAll(d => $"[{ItemData.GetTierDisplayName(d.tier)}] {d.displayName}"))
            : "Empty";

        if (_worldLabel != null)
        {
            _worldLabel.text = $"CHEST LOOTED!\n<size=70%>{summary}</size>";
            _worldLabel.color = ItemData.GetTierColor(highestTier);
        }

        _bannerText = $"{(isBossChest ? "BOSS" : "CAMP")} CLEAR REWARD:  {summary}";
        _bannerColor = ItemData.GetTierColor(highestTier);
        _bannerUntil = Time.unscaledTime + 3.8f;

        return _droppedItems;
    }

    /// <summary>
    /// สำหรับการทดสอบ (Testing Helper): สั่งให้กล่องที่เปิดแล้วสลายตัวทันทีเพื่อตรวจสอบวงจร Respawn
    /// </summary>
    public void ForceDespawnNow()
    {
        if (this != null && gameObject != null)
            Destroy(gameObject);
    }
}
