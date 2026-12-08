using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

public enum MarkerKind
{
    LocalPlayer,
    RemotePlayer,
    DownedAlly,
    Enemy,
    Loot,
    Boss,
    EnemyCamp,
    LootChest,
    Waypoint,
    SafeZone,
    WaystoneLocked,
    WaystoneUnlocked,
    NpcMerchant,
    NpcBlacksmith,
    NpcAngler,
    NpcQuestAvailable,
    NpcQuestTurnIn,
    MysticFishingEvent
}

public struct MapMarker
{
    public Vector3 position;
    public MarkerKind kind;
    public string label;
}

/// <summary>
/// Owns the top-down map camera, gathers world marker data (Players, Enemies, Boss, Camps, Loot Chests, Waypoint),
/// and manages the Waypoint coordinate &amp; distance backend.
/// </summary>
public class MapManager : MonoBehaviour
{
    public static MapManager Instance { get; private set; }

    [Header("Camera")]
    [SerializeField] private int textureSize = 512;
    [SerializeField] private float cameraHeight = 165f;
    [SerializeField] private float refreshInterval = 0.25f;
    [SerializeField] private float minMoveDistanceToRerender = 1.5f;
    [SerializeField] private Color backgroundColor = new Color(0.07f, 0.09f, 0.11f, 1f);

    [Header("Ranges (ขอบเขตแผนที่โลกขยาย 220x220 เมตร)")]
    [Min(5f)] [SerializeField] private float minimapRadius = 38f;
    [Min(10f)] [SerializeField] private float worldMapRadius = 112f;
    [SerializeField] private Vector3 worldMapCenter = new Vector3(0f, 0f, 6f);

    [Header("Waypoint")]
    [SerializeField] private float waypointAutoClearRadius = 2.5f;

    // รองรับการซูมละเอียดบนแผนที่ขนาดใหญ่ (FinalTestv1 3600x3600m) ตั้งแต่ 0.08x จนถึง 2.40x
    public const float MinWorldZoom = 0.08f;
    public const float MaxWorldZoom = 2.40f;

    public bool IsWorldMapOpen { get; private set; }
    public RenderTexture MapTexture => _texture;
    // รัศมีแผนที่โลกจริงคำนวณร่วมกับระดับการซูม (WorldMapZoom)
    public float CurrentRadius => IsWorldMapOpen ? worldMapRadius * WorldMapZoom : minimapRadius;
    public float MinimapRadius => minimapRadius;
    public float WorldMapRadius => worldMapRadius;
    public float WorldMapZoom { get; private set; } = 1.0f;
    public Vector2 WorldMapPanOffset { get; private set; }

    // ---- Waypoint Backend ----
    public bool HasActiveWaypoint { get; private set; }
    public Vector3 ActiveWaypointPosition { get; private set; }
    public event Action<bool, Vector3> WaypointChanged;

    private Camera _cam;
    private RenderTexture _texture;
    private float _nextRender;
    private Vector3 _focus;
    private Vector3 _lastRenderedFocus = new Vector3(float.NaN, 0f, 0f);
    private float _lastRenderedRadius = -1f;
    private bool _lastRenderedWorldMode;
    private GameObject _worldWaypointBeacon;
    private bool _fogWasEnabledBeforeRender;
    private bool _renderHooked;
    private float _groundLevelY;
    private float _worldMaxY = 120f;
    private float _worldMinY = -40f;
    private bool _terrainScanned;
    private GameObject _mapGroundUnderlay;

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Debug.LogWarning("[MapManager] A second MapManager was found - destroying this one.");
            Destroy(gameObject);
            return;
        }
        Instance = this;

        _texture = new RenderTexture(textureSize, textureSize, 24, RenderTextureFormat.ARGB32) { name = "MinimapRT" };
        _texture.Create();

        var camGo = new GameObject("MinimapCamera");
        camGo.transform.SetParent(transform, false);
        _cam = camGo.AddComponent<Camera>();
        // ใช้กล้อง Orthographic จากมุมสูงจริง (คมชัดตรงสเกล 1:1 และหลีกเลี่ยงระยะ Perspective 17km ที่ทำให้วัตถุหายทั้งแมป)
        _cam.orthographic = true;
        _cam.orthographicSize = minimapRadius;
        _cam.clearFlags = CameraClearFlags.SolidColor;
        _cam.backgroundColor = new Color(0.11f, 0.25f, 0.29f, 1f);
        _cam.nearClipPlane = 0.5f;
        _cam.farClipPlane = 1400f;
        _cam.depth = -50f;
        _cam.targetTexture = _texture;
        _cam.allowHDR = false;
        _cam.allowMSAA = false;
        _cam.useOcclusionCulling = false;
        // รวมทุก Layer ของฉาก ยกเว้น UI (5), หญ้า (28), พร็อพจิ๋ว (29), ต้นไม้กระจายหลายพันต้น (30) และ Character Preview (31)
        // เพื่อลดภาระเรนเดอร์ซ้ำของกล้อง Minimap โดยไม่กระทบภาพหลัก 3D แม้แต่นิดเดียว!
        _cam.cullingMask = ~((1 << 5) | (1 << 28) | (1 << 29) | (1 << 30) | (1 << 31));
        _cam.transform.rotation = Quaternion.Euler(90f, 0f, 0f);

        var urp = _cam.GetUniversalAdditionalCameraData();
        if (urp != null)
        {
            urp.renderShadows = false;
            urp.renderPostProcessing = false;
            urp.requiresColorOption = CameraOverrideOption.Off;
            urp.requiresDepthOption = CameraOverrideOption.Off;
        }

        if (!_renderHooked)
        {
            _renderHooked = true;
            RenderPipelineManager.beginCameraRendering += OnBeginMapCameraRender;
            RenderPipelineManager.endCameraRendering += OnEndMapCameraRender;
        }
        EnsureWorldTerrainVisibleForMap();

        _cam.enabled = false;

        gameObject.AddComponent<MinimapUI>();
        Debug.Log($"[MapManager] Ready (RT {textureSize}px, minimap {minimapRadius}m, world map {worldMapRadius}m, {1f / refreshInterval:0} Hz).");
    }

    private bool _pushedMapBlocker;

    private void OnDisable()
    {
        if (IsWorldMapOpen)
        {
            IsWorldMapOpen = false;
            if (_pushedMapBlocker)
            {
                _pushedMapBlocker = false;
                GameplayInput.PopBlocker("MapManager");
            }
        }
    }

    private void OnDestroy()
    {
        if (_renderHooked)
        {
            _renderHooked = false;
            RenderPipelineManager.beginCameraRendering -= OnBeginMapCameraRender;
            RenderPipelineManager.endCameraRendering -= OnEndMapCameraRender;
        }
        if (Instance == this) Instance = null;
        if (_pushedMapBlocker)
        {
            _pushedMapBlocker = false;
            GameplayInput.PopBlocker("MapManager");
        }
        if (_mapGroundUnderlay != null) Destroy(_mapGroundUnderlay);
        if (_texture != null) { _texture.Release(); Destroy(_texture); }
    }

    private void Update()
    {
        var local = PlayerCombat.Local;
        bool localDead = local != null && local.IsSpawned && local.IsDead;
        if (IsWorldMapOpen && localDead)
        {
            SetWorldMapOpen(false);
        }

        var kb = Keyboard.current;
        if (kb != null)
        {
            if (kb.mKey.wasPressedThisFrame && !GrimoireConfirmModalUI.IsAnyOpen)
            {
                bool typingInInput = CoopChatUI.Instance != null && CoopChatUI.Instance.IsTyping;
                if (!typingInInput && UnityEngine.EventSystems.EventSystem.current != null &&
                    UnityEngine.EventSystems.EventSystem.current.currentSelectedGameObject != null)
                {
                    var sel = UnityEngine.EventSystems.EventSystem.current.currentSelectedGameObject;
                    if (sel.GetComponent<UnityEngine.UI.InputField>() != null || sel.GetComponent<TMPro.TMP_InputField>() != null)
                        typingInInput = true;
                }
                if (typingInInput) return;

                if (InventoryUI.Instance != null)
                {
                    if (InventoryUI.Instance.IsOpen && InventoryUI.Instance.IsWorldMapTabActive)
                    {
                        InventoryUI.Instance.SetOpen(false);
                    }
                    else if (InventoryUI.Instance.IsOpen)
                    {
                        InventoryUI.Instance.SetActiveTab(InventoryUI.HubTab.WorldMap);
                    }
                    else if (!localDead && !GameplayInput.IsBlocked && !FishingController.IsActivelyFishing)
                    {
                        InventoryUI.Instance.OpenToWorldMapTab();
                    }
                }
                else
                {
                    if (!IsWorldMapOpen && (localDead || GameplayInput.IsBlocked || FishingController.IsActivelyFishing))
                        return;
                    ToggleWorldMap();
                }
            }
            else if (IsWorldMapOpen && _pushedMapBlocker && kb.escapeKey.wasPressedThisFrame)
            {
                GameplayInput.MarkEscapeConsumed();
                SetWorldMapOpen(false);
            }
        }

        if (HasActiveWaypoint && PlayerCombat.Local != null && PlayerCombat.Local.IsSpawned)
        {
            float wpDist = GetLocalPlayerDistanceToWaypoint();
            if (wpDist <= waypointAutoClearRadius)
            {
                Debug.Log("[MapManager] Reached active waypoint - clearing pin.");
                ClearWaypoint();
            }
            else if (_worldWaypointBeacon != null && _worldWaypointBeacon.activeSelf)
            {
                // ปรับขนาดลำแสง Waypoint 3D ตามระยะ: กะทัดรัดเมื่อเข้าใกล้ และกว้าง/สูงพอให้เห็นชัดจากระยะไกล (สูงสุด 220m)
                bool showBeacon = wpDist <= 220f;
                var beamTr = _worldWaypointBeacon.transform.childCount > 0 ? _worldWaypointBeacon.transform.GetChild(0) : null;
                if (beamTr != null)
                {
                    if (beamTr.gameObject.activeSelf != showBeacon) beamTr.gameObject.SetActive(showBeacon);
                    if (showBeacon)
                    {
                        float w = wpDist <= 14f ? 0.36f : Mathf.Clamp(0.36f + (wpDist - 14f) * 0.009f, 0.36f, 1.25f);
                        float h = wpDist <= 14f ? 12f : Mathf.Clamp(12f + (wpDist - 14f) * 0.14f, 12f, 28f);
                        beamTr.localScale = new Vector3(w, h, w);
                        beamTr.localPosition = new Vector3(0f, h, 0f);
                    }
                }
            }
        }
    }

    // ------------------------------------------------------------------ Waypoint API

    /// <summary>Pins a world-space waypoint coordinate on the map and displays a 3D beacon.</summary>
    public void SetWaypoint(Vector3 worldPos)
    {
        // ยิง Raycast แนบเสา Waypoint 3D ลงพื้นผิวจริงของแผนที่ (ไม่จมใต้เนินหรือลอยกลางอากาศ)
        float groundY = SandboxWorldSpawner.SampleGroundY(worldPos, worldPos.y);
        ActiveWaypointPosition = new Vector3(worldPos.x, groundY, worldPos.z);
        HasActiveWaypoint = true;
        UpdateWorldWaypointBeacon(true);
        Debug.Log($"[MapManager] Waypoint pinned at {ActiveWaypointPosition} (distance={GetLocalPlayerDistanceToWaypoint():0.0}m).");
        WaypointChanged?.Invoke(true, ActiveWaypointPosition);
    }

    /// <summary>
    /// Converts a normalized click offset inside the map view (-1..+1 from map center) into a world coordinate and pins the waypoint.
    /// </summary>
    public void SetWaypointFromNormalizedMapClick(Vector2 normalizedOffsetFromCenter)
    {
        float r = CurrentRadius;
        Vector3 worldPos = new Vector3(
            _focus.x + Mathf.Clamp(normalizedOffsetFromCenter.x, -1f, 1f) * r,
            0f,
            _focus.z + Mathf.Clamp(normalizedOffsetFromCenter.y, -1f, 1f) * r);
        SetWaypoint(worldPos);
    }

    /// <summary>Removes the active waypoint marker.</summary>
    public void ClearWaypoint()
    {
        if (!HasActiveWaypoint) return;
        HasActiveWaypoint = false;
        ActiveWaypointPosition = Vector3.zero;
        UpdateWorldWaypointBeacon(false);
        Debug.Log("[MapManager] Waypoint cleared.");
        WaypointChanged?.Invoke(false, Vector3.zero);
    }

    private void UpdateWorldWaypointBeacon(bool active)
    {
        if (!active)
        {
            if (_worldWaypointBeacon != null) _worldWaypointBeacon.SetActive(false);
            return;
        }

        if (_worldWaypointBeacon == null)
        {
            _worldWaypointBeacon = new GameObject("WaypointBeacon3D");
            var beam = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            beam.name = "Beam";
            var col = beam.GetComponent<Collider>();
            if (col != null) Destroy(col);
            beam.transform.SetParent(_worldWaypointBeacon.transform, false);
            beam.transform.localPosition = new Vector3(0f, 12f, 0f);
            beam.transform.localScale = new Vector3(0.45f, 12f, 0.45f);
            // ใช้ URP Unlit Transparent ถาวรสำหรับลำแสง Waypoint (ป้องกันการถูก Strip Shader ใน Standalone Build)
            UrpMaterialHelper.ApplyTransparentColor(beam.GetComponent<Renderer>(), new Color(0.18f, 0.96f, 0.65f, 0.35f), disableShadows: true);
        }

        _worldWaypointBeacon.transform.position = ActiveWaypointPosition;
        _worldWaypointBeacon.SetActive(true);
    }

    /// <summary>Calculates planar XZ distance in meters from any world position to the active waypoint.</summary>
    public float GetDistanceToWaypoint(Vector3 fromWorldPos)
    {
        if (!HasActiveWaypoint) return 0f;
        Vector3 a = new Vector3(fromWorldPos.x, 0f, fromWorldPos.z);
        Vector3 b = new Vector3(ActiveWaypointPosition.x, 0f, ActiveWaypointPosition.z);
        return Vector3.Distance(a, b);
    }

    /// <summary>Calculates planar XZ distance in meters from the local player to the active waypoint.</summary>
    public float GetLocalPlayerDistanceToWaypoint()
    {
        if (!HasActiveWaypoint) return 0f;
        var local = PlayerCombat.Local;
        if (local == null || !local.IsSpawned) return Vector3.Distance(new Vector3(_focus.x, 0f, _focus.z), ActiveWaypointPosition);
        return GetDistanceToWaypoint(local.transform.position);
    }

    // ------------------------------------------------------------------ Map Camera & Markers

    public void ToggleWorldMap()
    {
        SetWorldMapOpen(!IsWorldMapOpen);
    }

    public void SetWorldMapOpen(bool open)
    {
        // หากมีสมุด Grimoire (InventoryUI) ให้เปิด/ปิดหน้า World Map ภายในสมุดเล่มเดียวกันแทนการเปิดหน้าต่างแยก
        if (InventoryUI.Instance != null)
        {
            if (open)
            {
                if (!InventoryUI.Instance.IsOpen)
                    InventoryUI.Instance.OpenToWorldMapTab();
                else if (!InventoryUI.Instance.IsWorldMapTabActive)
                    InventoryUI.Instance.SetActiveTab(InventoryUI.HubTab.WorldMap);
            }
            else
            {
                if (InventoryUI.Instance.IsOpen && InventoryUI.Instance.IsWorldMapTabActive)
                    InventoryUI.Instance.SetOpen(false);
                else
                    SetEmbeddedWorldMapCameraMode(false);
            }
            return;
        }

        if (open == IsWorldMapOpen) return;

        if (open && GameplayInput.IsBlocked)
        {
            Debug.LogWarning("[MapManager] Another UI is open - world map not opened.");
            return;
        }

        IsWorldMapOpen = open;
        if (IsWorldMapOpen)
        {
            _pushedMapBlocker = true;
            GameplayInput.PushBlocker("MapManager");
        }
        else if (_pushedMapBlocker)
        {
            _pushedMapBlocker = false;
            GameplayInput.PopBlocker("MapManager");
        }

        ApplyMapCameraModeImmediate();
        MinimapUI.Instance?.SyncWorldModeImmediate(IsWorldMapOpen);
        Debug.Log($"[MapManager] World map {(IsWorldMapOpen ? "opened" : "closed")} (radius {CurrentRadius}m).");
    }

    /// <summary>
    /// ซิงก์โหมดกล้องแผนที่ (World Map / Minimap) โดยตรงเมื่อหน้าแผนที่ฝังอยู่ในสมุด Grimoire (InventoryUI เป็นผู้ถือ Blocker)
    /// </summary>
    public void SetEmbeddedWorldMapCameraMode(bool worldActive)
    {
        if (IsWorldMapOpen == worldActive) return;
        IsWorldMapOpen = worldActive;
        ApplyMapCameraModeImmediate();
        Debug.Log($"[MapManager] Embedded Grimoire World Map {(IsWorldMapOpen ? "active" : "inactive")} (radius {CurrentRadius}m).");
    }

    private void ApplyMapCameraModeImmediate()
    {
        UpdateFocus();
        PositionMapCameraForRadius(CurrentRadius);
        _nextRender = 0f;
    }

    private void PositionMapCameraForRadius(float targetRadius)
    {
        if (_cam == null) return;
        if (!_terrainScanned) EnsureWorldTerrainVisibleForMap();

        float safeTopY = Mathf.Max(_groundLevelY + Mathf.Max(220f, cameraHeight), _worldMaxY + 120f);
        float depthSpan = Mathf.Max(1200f, safeTopY - _worldMinY + 350f);

        _cam.orthographic = true;
        _cam.orthographicSize = Mathf.Max(5f, targetRadius);
        _cam.nearClipPlane = 0.5f;
        _cam.farClipPlane = depthSpan;
        _cam.transform.position = new Vector3(_focus.x, safeTopY, _focus.z);
    }

    private void EnsureWorldTerrainVisibleForMap()
    {
        _groundLevelY = 0f;
        GameObject terrainRoot = GameObject.Find("MMORPG_Map_V4_Final") ?? GameObject.Find("FinalTestv1");
        if (terrainRoot == null) return;

        _terrainScanned = true;
        float minY = float.MaxValue;
        float maxY = float.MinValue;
        Bounds combinedTerrainBounds = new Bounds(worldMapCenter, new Vector3(worldMapRadius * 2f, 20f, worldMapRadius * 2f));
        bool hasTerrainBounds = false;
        bool sampledCenterGround = false;

        var mrs = terrainRoot.GetComponentsInChildren<MeshRenderer>(true);
        for (int i = 0; i < mrs.Length; i++)
        {
            var mr = mrs[i];
            if (mr == null) continue;
            if (!hasTerrainBounds) { combinedTerrainBounds = mr.bounds; hasTerrainBounds = true; }
            else combinedTerrainBounds.Encapsulate(mr.bounds);

            if (mr.bounds.min.y < minY) minY = mr.bounds.min.y;
            if (mr.bounds.max.y > maxY) maxY = mr.bounds.max.y;

            string n = mr.gameObject.name;
            bool isWater = n.IndexOf("Water", StringComparison.OrdinalIgnoreCase) >= 0;
            if (!isWater &&
                (n.IndexOf("Terrain", StringComparison.OrdinalIgnoreCase) >= 0 ||
                 n.IndexOf("Hunting", StringComparison.OrdinalIgnoreCase) >= 0 ||
                 n.IndexOf("Ground", StringComparison.OrdinalIgnoreCase) >= 0))
            {
                if (!mr.enabled) mr.enabled = true;
                mr.forceRenderingOff = false;
                if (mr.gameObject.layer == 1 || mr.gameObject.layer == 2 || mr.gameObject.layer == 5 || mr.gameObject.layer == 31)
                    mr.gameObject.layer = 0;
                UrpMaterialHelper.EnsureValidUrpMaterial(mr);
                if (!sampledCenterGround &&
                    (n.IndexOf("1_Terrain_Base", StringComparison.OrdinalIgnoreCase) >= 0 ||
                     n.IndexOf("MMO_Terrain", StringComparison.OrdinalIgnoreCase) >= 0 ||
                     n.IndexOf("GRP_01_Terrain", StringComparison.OrdinalIgnoreCase) >= 0))
                {
                    _groundLevelY = SandboxWorldSpawner.SampleGroundY(Vector3.zero, mr.bounds.center.y);
                    sampledCenterGround = true;
                }
            }
        }
        if (!sampledCenterGround && hasTerrainBounds)
            _groundLevelY = SandboxWorldSpawner.SampleGroundY(Vector3.zero, 6.0f);

        if (minY < float.MaxValue) _worldMinY = minY;
        if (maxY > float.MinValue) _worldMaxY = maxY;

        // สร้างแผ่นรองพื้นสีเขียวหญ้าเฉพาะตอนกล้อง Minimap/World Map เรนเดอร์ เพื่อป้องกันช่องว่างสีดำหากพื้น 1_Terrain_Base ถูกคัดทิ้งในบางมุม
        if (_mapGroundUnderlay == null && hasTerrainBounds)
        {
            _mapGroundUnderlay = GameObject.CreatePrimitive(PrimitiveType.Quad);
            _mapGroundUnderlay.name = "MinimapTerrainGroundUnderlay";
            var col = _mapGroundUnderlay.GetComponent<Collider>();
            if (col != null) Destroy(col);
            _mapGroundUnderlay.transform.SetParent(transform, false);
            _mapGroundUnderlay.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
            _mapGroundUnderlay.transform.position = new Vector3(
                combinedTerrainBounds.center.x,
                _groundLevelY - 1.25f,
                combinedTerrainBounds.center.z);
            float span = Mathf.Clamp(Mathf.Max(combinedTerrainBounds.size.x, combinedTerrainBounds.size.z), 600f, 4200f);
            _mapGroundUnderlay.transform.localScale = new Vector3(span, span, 1f);
            UrpMaterialHelper.ApplyUnlitColor(_mapGroundUnderlay.GetComponent<Renderer>(), new Color(0.24f, 0.45f, 0.23f, 1f), disableShadows: true);
            _mapGroundUnderlay.SetActive(false);
        }
    }

    private void OnBeginMapCameraRender(ScriptableRenderContext ctx, Camera cam)
    {
        if (cam != _cam) return;
        _fogWasEnabledBeforeRender = RenderSettings.fog;
        if (_fogWasEnabledBeforeRender) RenderSettings.fog = false;
        if (_mapGroundUnderlay != null && !_mapGroundUnderlay.activeSelf)
            _mapGroundUnderlay.SetActive(true);
    }

    private void OnEndMapCameraRender(ScriptableRenderContext ctx, Camera cam)
    {
        if (cam != _cam) return;
        if (_mapGroundUnderlay != null && _mapGroundUnderlay.activeSelf)
            _mapGroundUnderlay.SetActive(false);
        if (_fogWasEnabledBeforeRender) RenderSettings.fog = true;
    }

    /// <summary>Switches from World Map to the Character &amp; Bag page inside the same Grimoire.</summary>
    public void SwitchToCharacterTab()
    {
        if (InventoryUI.Instance != null)
        {
            if (!InventoryUI.Instance.IsOpen)
                InventoryUI.Instance.SetOpen(true);
            InventoryUI.Instance.SetActiveTab(InventoryUI.HubTab.Character);
            return;
        }
        SetWorldMapOpen(false);
    }

    /// <summary>
    /// ปรับระดับการซูมของ World Map (ค่าบวก = ซูมออกเห็นกว้างขึ้น, ค่าลบ = ซูมเข้าเห็นละเอียดขึ้น)
    /// </summary>
    public void AdjustWorldMapZoom(float delta)
    {
        SetWorldMapZoom(WorldMapZoom + delta);
    }

    /// <summary>
    /// กำหนดระดับการซูมของ World Map ให้อยู่ในช่วงที่กำหนด
    /// </summary>
    public void SetWorldMapZoom(float zoom)
    {
        WorldMapZoom = Mathf.Clamp(zoom, MinWorldZoom, MaxWorldZoom);
        _nextRender = 0f;
    }

    /// <summary>
    /// เลื่อนมุมมอง World Map ตามระยะทางในโลก (เมตร) เมื่อผู้เล่นคลิกลาก
    /// </summary>
    public void PanWorldMap(Vector2 deltaWorldXZ)
    {
        // ปรับขอบเขตการลากแผนที่ตามขนาด worldMapRadius จริง (รองรับแผนที่ขนาดใหญ่ FinalTestv1)
        float panLimit = Mathf.Max(110f, worldMapRadius);
        Vector2 next = WorldMapPanOffset + deltaWorldXZ;
        next.x = Mathf.Clamp(next.x, -panLimit, panLimit);
        next.y = Mathf.Clamp(next.y, -panLimit, panLimit);
        WorldMapPanOffset = next;
        UpdateFocus();
        _nextRender = 0f;
    }

    /// <summary>
    /// รีเซ็ตมุมมองและการซูมของ World Map กลับสู่ค่าเริ่มต้น
    /// </summary>
    public void ResetWorldMapView()
    {
        WorldMapZoom = 1.0f;
        WorldMapPanOffset = Vector2.zero;
        UpdateFocus();
        _nextRender = 0f;
    }

    private void UpdateFocus()
    {
        if (IsWorldMapOpen)
        {
            _focus = new Vector3(worldMapCenter.x + WorldMapPanOffset.x, 0f, worldMapCenter.z + WorldMapPanOffset.y);
            return;
        }
        var local = PlayerCombat.Local;
        if (local != null && local.IsSpawned) _focus = local.transform.position;
    }

    private void LateUpdate()
    {
        if (_cam == null) return;

        if (_cam.enabled) { _cam.enabled = false; return; }

        UpdateFocus();

        if (Time.unscaledTime < _nextRender) return;

        // ข้ามการเรนเดอร์ซ้ำหากผู้เล่นยังไม่ขยับเกินระยะที่กำหนดตามสเกลซูม (กันมาร์กเกอร์ไหลหลุดพื้นและลดจังหวะกระตุก!)
        float targetRadius = CurrentRadius;
        bool modeOrZoomChanged = _lastRenderedWorldMode != IsWorldMapOpen || Mathf.Abs(_lastRenderedRadius - targetRadius) > 0.05f;
        float effectiveMoveThreshold = IsWorldMapOpen
            ? Mathf.Clamp(targetRadius * 0.015f, 0.2f, 1.5f)
            : Mathf.Min(minMoveDistanceToRerender, 0.75f);
        bool movedEnough = float.IsNaN(_lastRenderedFocus.x) ||
            ((_focus.x - _lastRenderedFocus.x) * (_focus.x - _lastRenderedFocus.x) +
             (_focus.z - _lastRenderedFocus.z) * (_focus.z - _lastRenderedFocus.z)) >= (effectiveMoveThreshold * effectiveMoveThreshold);

        float interval = IsWorldMapOpen
            ? Mathf.Max(0.35f, MultiplayerPerformanceManager.MinimapRefreshInterval)
            : Mathf.Max(refreshInterval, MultiplayerPerformanceManager.MinimapRefreshInterval);

        if (!modeOrZoomChanged && !movedEnough)
        {
            _nextRender = Time.unscaledTime + interval;
            return;
        }

        _nextRender = Time.unscaledTime + interval;
        _lastRenderedFocus = _focus;
        _lastRenderedRadius = targetRadius;
        _lastRenderedWorldMode = IsWorldMapOpen;

        PositionMapCameraForRadius(targetRadius);
        if (_texture != null) _texture.DiscardContents(true, true);
        _cam.Render();
    }

    public Vector3 Focus => _focus;

    /// <summary>Fills 'into' (cleared first) with every marker that should be visible right now.</summary>
    public void CollectMarkers(List<MapMarker> into)
    {
        into.Clear();

        for (int i = 0; i < PlayerCombat.All.Count; i++)
        {
            var p = PlayerCombat.All[i];
            if (p == null || !p.IsSpawned) continue;
            bool isLocal = p == PlayerCombat.Local;
            if (p.IsDead)
            {
                if (isLocal) continue;
                string allyNick = PartyManager.GetDisplayName(p);
                into.Add(new MapMarker
                {
                    position = p.transform.position,
                    kind = MarkerKind.DownedAlly,
                    label = $"DOWNED! ({allyNick})"
                });
                continue;
            }
            into.Add(new MapMarker
            {
                position = p.transform.position,
                kind = isLocal ? MarkerKind.LocalPlayer : MarkerKind.RemotePlayer,
                label = isLocal ? "You" : PartyManager.GetDisplayName(p)
            });
        }

        if (SafeZone.Instance != null)
        {
            into.Add(new MapMarker
            {
                position = SafeZone.Instance.Center,
                kind = MarkerKind.SafeZone,
                label = "Comfort Zone (Safe)"
            });
        }

        // แสดงหมุด NPC ร้านค้า (Merchant) และ NPC ช่างตีเหล็ก (Blacksmith) บน Minimap และ World Map
        for (int i = 0; i < TownNpcInteractable.All.Count; i++)
        {
            var npc = TownNpcInteractable.All[i];
            if (npc == null || !npc.isActiveAndEnabled) continue;
            bool isMerchant = npc.Role == TownNpcRole.Merchant;
            into.Add(new MapMarker
            {
                position = npc.transform.position,
                kind = isMerchant ? MarkerKind.NpcMerchant : MarkerKind.NpcBlacksmith,
                label = isMerchant ? "Shop (Merchant)" : "Blacksmith"
            });
        }

        // แสดงหมุด NPC ชาวประมงริมบึง (Angler Kai) + สถานะอีเวนต์ตกปลาลึกลับตามเวลาเซิร์ฟจริง
        var fishEnv = FishingEnvironment.Instance;
        for (int i = 0; i < AnglerNpcInteractable.All.Count; i++)
        {
            var angler = AnglerNpcInteractable.All[i];
            if (angler == null || !angler.isActiveAndEnabled) continue;
            string anglerLabel = GameLocalization.T("Angler Kai (Fishing)", "ลุงไค (ตกปลา)");
            if (fishEnv != null && !fishEnv.HasActiveMysticEvent && fishEnv.MysticEventNextInSeconds > 0)
            {
                int nm = fishEnv.MysticEventNextInSeconds / 60;
                int ns = fishEnv.MysticEventNextInSeconds % 60;
                anglerLabel = GameLocalization.Tf(
                    "Angler Kai (Event {0:00}:{1:00})",
                    "ลุงไค (อีเวนต์ใน {0:00}:{1:00})",
                    nm, ns);
            }
            into.Add(new MapMarker
            {
                position = angler.transform.position,
                kind = MarkerKind.NpcAngler,
                label = anglerLabel
            });
        }

        // แสดงหมุดอีเวนต์ตกปลาลึกลับบน Minimap และ World Map ทันทีเมื่อวงเกิดที่บ่อลุงไค!
        if (fishEnv != null && fishEnv.HasActiveMysticEvent)
        {
            int rm = fishEnv.MysticEventRemainingSeconds / 60;
            int rs = fishEnv.MysticEventRemainingSeconds % 60;
            into.Add(new MapMarker
            {
                position = fishEnv.MysticEventPos,
                kind = MarkerKind.MysticFishingEvent,
                label = GameLocalization.Tf(
                    "EVENT: Mystic Fish ({0:00}:{1:00})",
                    "อีเวนต์: ปลาลึกลับ ({0:00}:{1:00})",
                    rm, rs)
            });
        }

        // แสดงหมุด NPC เควสต์ (? พร้อมส่งเควสต์ > ! พร้อมรับเควสต์ที่ปลดล็อกแล้ว) บน Minimap และแผนที่ในสมุด
        for (int i = 0; i < QuestNPC.All.Count; i++)
        {
            var qNpc = QuestNPC.All[i];
            if (qNpc == null || !qNpc.isActiveAndEnabled) continue;
            qNpc.CountQuestStates(out int readyCount, out int availableCount, out int inProgressCount);
            if (readyCount <= 0 && availableCount <= 0) continue;

            bool readyTurnIn = readyCount > 0;
            string npcTitle = string.IsNullOrWhiteSpace(qNpc.npcName) ? "Quest NPC" : qNpc.npcName;
            into.Add(new MapMarker
            {
                position = qNpc.transform.position,
                kind = readyTurnIn ? MarkerKind.NpcQuestTurnIn : MarkerKind.NpcQuestAvailable,
                label = readyTurnIn ? $"{npcTitle} [Turn In!]" : $"{npcTitle} (Quest)"
            });
        }

        if (SandboxWorldSpawner.Instance != null)
        {
            var camps = SandboxWorldSpawner.Instance.Camps;
            for (int i = 0; i < camps.Count; i++)
            {
                var c = camps[i];
                string levelTag = c.MinLevel == c.MaxLevel ? $"Lv.{c.MinLevel}" : $"Lv.{c.MinLevel}-{c.MaxLevel}";
                // แยกป้ายชื่อโซนตามระดับความยาก 3-Tier (Starter <= Lv.10, Frontier >= Lv.11)
                string tierShort = c.MaxLevel <= 10 ? "Starter" : "Frontier";
                string shortName = $"Camp {c.CampId} {tierShort} ({levelTag})";
                into.Add(new MapMarker
                {
                    position = c.Center,
                    kind = MarkerKind.EnemyCamp,
                    label = c.IsCleared ? $"Camp {c.CampId} ({c.GetFormattedRespawnTime()})" : shortName
                });
            }

            // แสดงหมุด Boss Arena เพียง 1 หมุด (ติดตามตำแหน่งบอสจริงเมื่อยังมีชีวิต เพื่อไม่ให้ชื่อบอสซ้อนกัน 2 บรรทัด)
            var activeBoss = SandboxWorldSpawner.Instance.ActiveBoss;
            Vector3 bossMarkerPos = (activeBoss != null && activeBoss.IsAlive)
                ? activeBoss.transform.position
                : SandboxWorldSpawner.Instance.BossArenaCenter;

            into.Add(new MapMarker
            {
                position = bossMarkerPos,
                kind = MarkerKind.Boss,
                label = SandboxWorldSpawner.Instance.IsBossRespawning
                    ? $"Boss Citadel ({SandboxWorldSpawner.Instance.GetBossRespawnCountdownText().Replace("Boss respawns in ", "")})"
                    : $"Boss Citadel (Lv.{SandboxWorldSpawner.Instance.BossArenaZoneLevel})"
            });
        }

        // แสดงแคมป์ที่ผู้เล่นวางโซน MonsterSpawnZone เองในแมป (รันเลข Camp 5, 6, 7... อัตโนมัติหรือตามเลขที่ตั้งเอง + ติดตามตำแหน่งบอสจริง)
        for (int i = 0; i < MonsterSpawnZone.All.Count; i++)
        {
            var z = MonsterSpawnZone.All[i];
            if (z == null || !z.isActiveAndEnabled || !z.ShowOnWorldMap) continue;
            into.Add(new MapMarker
            {
                position = z.GetMapMarkerPosition(),
                kind = z.IsBossZone ? MarkerKind.Boss : MarkerKind.EnemyCamp,
                label = z.GetMapMarkerLabel()
            });
        }

        for (int i = 0; i < EnemyNPC.All.Count; i++)
        {
            var e = EnemyNPC.All[i];
            if (e == null || !e.HasValidNetState || !e.IsAlive) continue;
            // บอสถูกเพิ่มเป็นหมุดหลักของ Boss Citadel แล้วด้านบน ข้ามเพื่อไม่ให้ซ้อนทับ
            if (e.IsBoss) continue;
            into.Add(new MapMarker
            {
                position = e.transform.position,
                kind = MarkerKind.Enemy,
                label = ""
            });
        }

        for (int i = 0; i < LootChest.All.Count; i++)
        {
            var ch = LootChest.All[i];
            if (ch == null || ch.IsOpened) continue;
            bool eligible = ch.IsLocalPlayerEligible();
            into.Add(new MapMarker
            {
                position = ch.transform.position,
                kind = MarkerKind.LootChest,
                label = eligible ? (ch.IsBossChest ? "Boss Chest" : "Chest") : "Locked Chest"
            });
        }

        // แสดงจุดดรอปของไอเทมส่วนตัวแบบ Client-Local เฉพาะบนแผนที่ของเจ้าของสิทธิ์
        for (int i = 0; i < LocalPersonalLoot.All.Count; i++)
        {
            var localDrop = LocalPersonalLoot.All[i];
            if (localDrop == null || localDrop.IsCollected) continue;
            into.Add(new MapMarker
            {
                position = localDrop.transform.position,
                kind = MarkerKind.Loot,
                label = localDrop.Data != null ? localDrop.Data.displayName : "Personal Loot"
            });
        }

        for (int i = 0; i < WorldItem.All.Count; i++)
        {
            var w = WorldItem.All[i];
            // แสดงจุดดรอปบนแผนที่เฉพาะไอเทมที่ผู้เล่นเครื่องนี้มีสิทธิ์เห็นและเก็บ (Personal Instanced Loot)
            if (w == null || !w.IsVisibleAndLootableByLocalPlayer()) continue;
            into.Add(new MapMarker
            {
                position = w.transform.position,
                kind = MarkerKind.Loot,
                label = w.Data != null ? w.Data.displayName : "Loot"
            });
        }

        // แสดงหมุดหินเทเลพอร์ต (Teleport Waystones) ทั้งที่ปลดล็อกแล้วและยังไม่ปลดล็อกบนแผนที่
        for (int i = 0; i < TeleportWaystone.All.Count; i++)
        {
            var ws = TeleportWaystone.All[i];
            if (ws == null || !ws.isActiveAndEnabled) continue;
            bool unlocked = ws.IsUnlocked;
            into.Add(new MapMarker
            {
                position = ws.InteractionWorldPosition,
                kind = unlocked ? MarkerKind.WaystoneUnlocked : MarkerKind.WaystoneLocked,
                label = unlocked ? $"{ws.DisplayName} [Warp]" : $"{ws.DisplayName} (Locked)"
            });
        }

        if (HasActiveWaypoint)
        {
            into.Add(new MapMarker
            {
                position = ActiveWaypointPosition,
                kind = MarkerKind.Waypoint,
                label = $"Waypoint ({GetLocalPlayerDistanceToWaypoint():0}m)"
            });
        }
    }
}
