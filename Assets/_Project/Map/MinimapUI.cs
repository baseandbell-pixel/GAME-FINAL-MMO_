using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

/// <summary>
/// ระบบเรดาร์ Minimap มุมซ้ายบน และหน้าต่าง World Map ขนาดใหญ่แบบโต้ตอบได้:
///   - สไตล์ Dark Obsidian + Brushed Gold + Jade Accent เข้าชุดกับ UI ทั้งหมด
///   - World Map ขนาดใหญ่ (1080x840) รองรับการซูมเข้า-ออกด้วยลูกกลิ้งเมาส์ (Scroll Wheel Zoom) และคลิกลากเลื่อนแผนที่ (Drag Pan)
///   - จัดเรียงป้ายชื่อหมุดบนแผนที่อัตโนมัติไม่ให้ซ้อนทับกัน (Non-Overlapping Label Decluttering)
///   - คลิกซ้ายเพื่อปักหมุด Waypoint 3D และคลิกขวาเพื่อลบหมุด
/// </summary>
public class MinimapUI : MonoBehaviour
{
    public static MinimapUI Instance { get; private set; }

    private const float MiniSize = 196f;
    private const float WorldModalWidth = 1080f;
    private const float WorldMapAreaSize = 720f;
    private const float SideBarWidth = 324f;
    private const float HeaderHeight = 52f;
    private const float FooterHeight = 56f;
    private const float Border = 4f;

    public bool IsWorldMode => _worldMode;

    private MapManager _map;
    private RectTransform _frameRect, _innerRect, _viewRect;
    private Image _frameImg;
    private Image _innerImg;
    private RectTransform _circleMaskRect;
    private Mask _circleMask;
    private RectMask2D _viewRectMask;
    private Image _bezelOverlay;
    private Text _northBadge;
    private bool _hasCircleBezel;
    private GameObject _topNavBar;
    private GameObject _footerBar;
    private GameObject _sidePanel;
    private GameObject _miniFooter;
    private RawImage _view;
    private Text _waypointText;
    private Text _miniFooterText;
    private Text _zoomLabel;
    private Button _clearPinBtn;
    private bool _worldMode;
    private Font _font;

    // สถานะการลากเลื่อนแผนที่
    private bool _isDraggingMap;
    private bool _dragMovedEnough;
    private Vector2 _lastDragScreenPos;

    private readonly List<MapMarker> _markers = new List<MapMarker>(96);
    private readonly List<MarkerWidget> _pool = new List<MarkerWidget>(96);
    private readonly List<Rect> _placedLabelRects = new List<Rect>(32);
    // วงสีโปร่งแสงแสดงอาณาเขตโซนต่างๆ บน World Map (Comfort Zone, Starter Camps 1–2, Frontier Camps 3–4, Boss Citadel)
    private readonly List<Image> _zoneOverlayPool = new List<Image>(8);
    private Transform _zoneOverlayContainer;

    private class MarkerWidget
    {
        public GameObject root;
        public RectTransform rect;
        public Image icon;
        public Text label;
    }

    // แคชค่าเดิมสำหรับ Zero-GC Dirty Check
    private int _lastZoomHundredths = -1;
    private int _lastRadiusInt = -1;
    private bool _waypointUiInitialized;
    private bool _lastHasWaypoint;
    private int _lastWpX = int.MinValue;
    private int _lastWpZ = int.MinValue;
    private int _lastWpDistInt = -1;
    private int _lastWpDistTenths = -1;
    private GameLanguage _lastLanguage = (GameLanguage)(-1);

    private void Start()
    {
        Instance = this;
        _map = MapManager.Instance;
        if (_map == null) { Debug.LogWarning("[MinimapUI] No MapManager - UI disabled."); enabled = false; return; }

        EnsureEventSystem();
        _font = UITheme.GetFont();

        var canvasGo = new GameObject("MapCanvas");
        canvasGo.transform.SetParent(transform, false);
        UITheme.ConfigureCanvas(canvasGo, UISortOrder.Minimap, addRaycaster: true);

        // กรอบหลักสี Brushed Gold + เงา (ซ่อนเป็นใสอัตโนมัติในโหมดมินิแมปวงกลมเมื่อมี MinimapBezel ทองเหลือง)
        var frame = NewImage(canvasGo.transform, "MapFrame", UITheme.BrushedGold);
        UITheme.ApplySlicedStyle(frame, UITheme.BrushedGold);
        UITheme.AddShadow(frame.gameObject, 2.5f);
        frame.raycastTarget = false;
        _frameImg = frame;
        _frameRect = frame.rectTransform;

        // พื้นหลังด้านในสี Dark Obsidian
        var inner = NewImage(frame.transform, "MapInner", UITheme.ObsidianDeep);
        UITheme.ApplySlicedStyle(inner, UITheme.ObsidianDeep);
        inner.raycastTarget = false;
        _innerImg = inner;
        _innerRect = inner.rectTransform;
        _innerRect.anchorMin = Vector2.zero;
        _innerRect.anchorMax = Vector2.one;
        _innerRect.offsetMin = new Vector2(Border, Border);
        _innerRect.offsetMax = new Vector2(-Border, -Border);

        // ============================================================
        // แถบแท็บด้านบน (แสดงเฉพาะตอนเปิด World Map)
        // ============================================================
        _topNavBar = new GameObject("TopNavigationTabs", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        _topNavBar.transform.SetParent(_innerRect, false);
        _topNavBar.GetComponent<Image>().color = UITheme.ObsidianHeader;
        var navRt = (RectTransform)_topNavBar.transform;
        navRt.anchorMin = new Vector2(0f, 1f);
        navRt.anchorMax = new Vector2(1f, 1f);
        navRt.pivot = new Vector2(0.5f, 1f);
        navRt.anchoredPosition = Vector2.zero;
        navRt.sizeDelta = new Vector2(0f, HeaderHeight);

        MakeTabButton(_topNavBar.transform, "TabWorldMap", "[ World Map ]", 14f, 154f, true, () => { });
        MakeTabButton(_topNavBar.transform, "TabCharacter", "[ Character & Bag ]", 176f, 184f, false, () =>
        {
            if (_map != null) _map.SwitchToCharacterTab();
        });
        MakeTabButton(_topNavBar.transform, "TabCompendium", "[ Item Guide ]", 368f, 164f, false, () =>
        {
            if (_map != null) _map.SwitchToCharacterTab();
            InventoryUI.Instance?.OpenToCompendiumTab();
        });
        MakeTabButton(_topNavBar.transform, "CloseMapBtn", "Close [M / Esc]", 926f, 134f, false, () =>
        {
            if (_map != null) _map.SetWorldMapOpen(false);
        });

        // ============================================================
        // ช่องแสดงแผนที่ + หน้ากากวงกลม 128x128 & กรอบวงแหวนทองเหลือง (MinimapBezel จากชุดที่ 3)
        // ============================================================
        Sprite bezelSp = GrimoireTheme.GetMinimapBezelSprite();
        _hasCircleBezel = bezelSp != null;

        var maskGo = new GameObject("MapCircleMask", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Mask));
        maskGo.transform.SetParent(_innerRect, false);
        _circleMaskRect = (RectTransform)maskGo.transform;
        var maskImg = maskGo.GetComponent<Image>();
        maskImg.sprite = GrimoireTheme.GetCircleMaskSprite();
        maskImg.color = Color.white;
        maskImg.raycastTarget = false;
        _circleMask = maskGo.GetComponent<Mask>();
        _circleMask.showMaskGraphic = false;

        var viewGo = new GameObject("MapView", typeof(RectTransform), typeof(CanvasRenderer), typeof(RawImage), typeof(RectMask2D));
        viewGo.transform.SetParent(_circleMaskRect, false);
        _viewRect = (RectTransform)viewGo.transform;
        _viewRect.anchorMin = Vector2.zero;
        _viewRect.anchorMax = Vector2.one;
        _viewRect.offsetMin = Vector2.zero;
        _viewRect.offsetMax = Vector2.zero;
        _viewRectMask = viewGo.GetComponent<RectMask2D>();
        _view = viewGo.GetComponent<RawImage>();
        _view.texture = _map.MapTexture;
        _view.raycastTarget = false;

        var relay = viewGo.AddComponent<MapClickRelay>();
        relay.owner = this;

        // คอนเทนเนอร์วงสีขอบเขตโซน (วางใต้หมุดเพื่อไม่บังไอคอนผู้เล่นหรือศัตรู)
        var overlayRoot = new GameObject("ZoneOverlays", typeof(RectTransform));
        overlayRoot.transform.SetParent(_viewRect, false);
        var ort = (RectTransform)overlayRoot.transform;
        ort.anchorMin = Vector2.zero;
        ort.anchorMax = Vector2.one;
        ort.offsetMin = Vector2.zero;
        ort.offsetMax = Vector2.zero;
        _zoneOverlayContainer = overlayRoot.transform;

        if (_hasCircleBezel)
        {
            _bezelOverlay = NewImage(_frameRect, "MinimapBrassBezel", Color.white);
            _bezelOverlay.sprite = bezelSp;
            _bezelOverlay.preserveAspect = true;
            _bezelOverlay.raycastTarget = false;
            UITheme.AddShadow(_bezelOverlay.gameObject, 2.5f);
            var brz = _bezelOverlay.rectTransform;
            brz.anchorMin = brz.anchorMax = brz.pivot = new Vector2(0.5f, 1f);
            brz.anchoredPosition = Vector2.zero;
            brz.sizeDelta = new Vector2(204f, 204f);
        }

        _northBadge = MakeText(_hasCircleBezel ? (Transform)_bezelOverlay.rectTransform : _viewRect, "North", "N", 13, FontStyle.Bold, TextAnchor.MiddleCenter,
            GrimoireTheme.BrassGoldBright, new Vector2(0.5f, 1f), new Vector2(0f, _hasCircleBezel ? -8f : -6f), new Vector2(26f, 20f));
        UITheme.AddOutline(_northBadge.gameObject, new Color(0.05f, 0.03f, 0.01f, 0.96f), 1.1f);

        // ============================================================
        // แผงด้านขวาในโหมด World Map (ปุ่มซูม +/-, Reset View, คำอธิบายหมุด)
        // ============================================================
        _sidePanel = NewImage(_innerRect, "WorldSidePanel", UITheme.ObsidianPanel).gameObject;
        UITheme.ApplySlicedStyle(_sidePanel.GetComponent<Image>(), UITheme.ObsidianPanel);
        var srt = (RectTransform)_sidePanel.transform;
        srt.anchorMin = new Vector2(1f, 0f);
        srt.anchorMax = new Vector2(1f, 1f);
        srt.pivot = new Vector2(1f, 0.5f);
        srt.offsetMin = new Vector2(-(SideBarWidth + 12f), FooterHeight + 8f);
        srt.offsetMax = new Vector2(-12f, -(HeaderHeight + 8f));

        MakeText(_sidePanel.transform, "ControlsHeader", GameLocalization.T("MAP CONTROLS & ZOOM", "ควบคุมแผนที่และการซูม"), 14, FontStyle.Bold, TextAnchor.UpperLeft,
            UITheme.BrushedGoldBright, new Vector2(0f, 1f), new Vector2(16f, -14f), new Vector2(290f, 24f));

        _zoomLabel = MakeText(_sidePanel.transform, "ZoomLabel", GameLocalization.T("Zoom: 1.0x", "ซูม: 1.0x"), 14, FontStyle.Bold, TextAnchor.UpperLeft,
            UITheme.JadeAccent, new Vector2(0f, 1f), new Vector2(16f, -44f), new Vector2(290f, 24f));

        var zoomInBtn = MakeTabButton(_sidePanel.transform, "ZoomInBtn", GameLocalization.T("Zoom In (+)", "ซูมเข้า (+)"), 16f, 138f, false, () => _map?.AdjustWorldMapZoom(-0.18f));
        ((RectTransform)zoomInBtn.transform).anchoredPosition = new Vector2(16f, -74f);

        var zoomOutBtn = MakeTabButton(_sidePanel.transform, "ZoomOutBtn", GameLocalization.T("Zoom Out (-)", "ซูมออก (-)"), 164f, 138f, false, () => _map?.AdjustWorldMapZoom(0.18f));
        ((RectTransform)zoomOutBtn.transform).anchoredPosition = new Vector2(164f, -74f);

        var resetBtn = MakeTabButton(_sidePanel.transform, "ResetViewBtn", GameLocalization.T("Reset Center & Zoom", "รีเซ็ตมุมมองแผนที่"), 16f, 286f, false, () => _map?.ResetWorldMapView());
        ((RectTransform)resetBtn.transform).anchoredPosition = new Vector2(16f, -112f);

        var clearGo = MakeTabButton(_sidePanel.transform, "ClearPinBtn", GameLocalization.T("Clear Waypoint Pin", "ลบหมุดนำทาง"), 16f, 286f, false, () => _map?.ClearWaypoint());
        ((RectTransform)clearGo.transform).anchoredPosition = new Vector2(16f, -150f);
        _clearPinBtn = clearGo.GetComponent<Button>();

        MakeText(_sidePanel.transform, "UsageTips",
            GameLocalization.T(
                "• Mouse Wheel: Zoom In / Out\n• Left-Click & Drag: Pan Map\n• Left-Click: Pin 3D Waypoint\n• Right-Click: Clear Waypoint",
                "• ลูกกลิ้งเมาส์: ซูมเข้า / ออก\n• คลิกซ้ายค้างลาก: เลื่อนแผนที่\n• คลิกซ้าย: ปักหมุดนำทาง 3D\n• คลิกขวา: ลบหมุดนำทาง"),
            13, FontStyle.Normal, TextAnchor.UpperLeft, UITheme.TextSecondary,
            new Vector2(0f, 1f), new Vector2(16f, -200f), new Vector2(290f, 96f));

        MakeText(_sidePanel.transform, "LegendHeader", GameLocalization.T("MAP LEGEND", "สัญลักษณ์บนแผนที่"), 14, FontStyle.Bold, TextAnchor.UpperLeft,
            UITheme.BrushedGoldBright, new Vector2(0f, 1f), new Vector2(16f, -312f), new Vector2(290f, 24f));

        MakeText(_sidePanel.transform, "LegendBody",
            GameLocalization.T(
                "White Arrow : You (Local Player)\nCyan Circle : Other Players\nEmerald Shield : Comfort Safe Zone\nGold-Jade Chest : NPC Merchant Shop\nAmber Sword : NPC Blacksmith Forge\nOrange Flame : Enemy Camps\nCrimson Crown : Boss Arena\nGold Chest : Camp / Boss Rewards\nGold Diamond : Your Personal Loot\nMint Beacon : Active Waypoint",
                "ลูกศรขาว : ตัวคุณ\nวงกลมฟ้า : เพื่อนในห้อง Co-op\nโล่มรกต : โซนปลอดภัย (Safe Zone)\nหีบทองหยก : ร้านค้า NPC\nดาบทองเหลือง : ช่างตีเหล็ก NPC\nเปลวไฟส้ม : แคมป์มอนสเตอร์\nมงกุฎแดง : ลานเวิลด์บอส\nหีบทอง : หีบรางวัลแคมป์ / บอส\nเพชรทอง : ไอเทมดรอปส่วนตัว\nเสาแสงมิ้นต์ : หมุดนำทางที่ปักไว้"),
            13, FontStyle.Normal, TextAnchor.UpperLeft, UITheme.TextPrimary,
            new Vector2(0f, 1f), new Vector2(16f, -342f), new Vector2(290f, 250f));

        // ============================================================
        // แถบด้านล่างของ Minimap (โหมดย่อ — ใช้ป้ายไม้ขอบทองเข้ากับกรอบวงแหวนทองเหลือง) และ World Map (โหมดเต็ม)
        // ============================================================
        _miniFooter = new GameObject("MiniFooter", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        _miniFooter.transform.SetParent(_frameRect, false);
        var mfImg = _miniFooter.GetComponent<Image>();
        if (_hasCircleBezel)
            GrimoireTheme.ApplySliced(mfImg, GrimoireTheme.GetBtnWoodNormal(), Color.white);
        else
            mfImg.color = UITheme.ObsidianHeader;
        mfImg.raycastTarget = false;
        var mfrt = (RectTransform)_miniFooter.transform;
        mfrt.anchorMin = new Vector2(0.5f, 0f);
        mfrt.anchorMax = new Vector2(0.5f, 0f);
        mfrt.pivot = new Vector2(0.5f, 0f);
        mfrt.anchoredPosition = Vector2.zero;
        mfrt.sizeDelta = new Vector2(204f, 24f);
        _miniFooterText = MakeText(_miniFooter.transform, "MiniLabel", GameLocalization.T("[M] World Map", "[M] แผนที่โลก"), 11, FontStyle.Bold,
            TextAnchor.MiddleCenter, _hasCircleBezel ? GrimoireTheme.BrassGoldBright : UITheme.TextSecondary,
            new Vector2(0.5f, 0.5f), new Vector2(0f, 1.5f), new Vector2(190f, 22f));
        if (_hasCircleBezel) UITheme.AddOutline(_miniFooterText.gameObject);

        _footerBar = new GameObject("WorldFooter", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        _footerBar.transform.SetParent(_innerRect, false);
        _footerBar.GetComponent<Image>().color = UITheme.ObsidianHeader;
        var frt = (RectTransform)_footerBar.transform;
        frt.anchorMin = new Vector2(0f, 0f);
        frt.anchorMax = new Vector2(1f, 0f);
        frt.pivot = new Vector2(0.5f, 0f);
        frt.anchoredPosition = Vector2.zero;
        frt.sizeDelta = new Vector2(0f, FooterHeight);

        _waypointText = MakeText(_footerBar.transform, "WaypointInfo",
            GameLocalization.T("Left-Click on map to pin Waypoint  |  Drag to Pan  |  Scroll Wheel to Zoom", "คลิกซ้ายบนแผนที่เพื่อปักหมุด  |  ลากเพื่อเลื่อน  |  ลูกกลิ้งเมาส์เพื่อซูม"),
            14, FontStyle.Bold, TextAnchor.MiddleLeft, UITheme.JadeAccent,
            new Vector2(0f, 0.5f), new Vector2(16f, 0f), new Vector2(1020f, 30f));

        ApplyMode(false);
        Debug.Log("[MinimapUI] Upgraded Large Interactive Zoom & Pan World Map built.");
    }

    private static void EnsureEventSystem()
    {
        if (EventSystem.current != null || FindAnyObjectByType<EventSystem>() != null) return;
        var es = new GameObject("EventSystem");
        es.AddComponent<EventSystem>();
        var module = es.AddComponent<InputSystemUIInputModule>();
        module.AssignDefaultActions();
    }

    // ------------------------------------------------------------------ การโต้ตอบ Zoom / Pan / Pin บนแผนที่

    public void OnMapScroll(PointerEventData eventData)
    {
        if (!_worldMode || _map == null) return;
        float delta = -Mathf.Sign(eventData.scrollDelta.y) * 0.14f;
        _map.AdjustWorldMapZoom(delta);
    }

    public void OnMapBeginDrag(PointerEventData eventData)
    {
        if (!_worldMode || eventData.button != PointerEventData.InputButton.Left) return;
        _isDraggingMap = true;
        _dragMovedEnough = false;
        _lastDragScreenPos = eventData.position;
    }

    public void OnMapDrag(PointerEventData eventData)
    {
        if (!_worldMode || !_isDraggingMap || _map == null || _viewRect == null) return;

        Vector2 screenDelta = eventData.position - _lastDragScreenPos;
        _lastDragScreenPos = eventData.position;
        if (screenDelta.sqrMagnitude > 2f) _dragMovedEnough = true;

        float canvasScale = (_view != null && _view.canvas != null && _view.canvas.scaleFactor > 0.01f) ? _view.canvas.scaleFactor : 1f;
        Vector2 localDelta = screenDelta / canvasScale;
        float halfW = Mathf.Max(1f, _viewRect.rect.width * 0.5f);
        float halfH = Mathf.Max(1f, _viewRect.rect.height * 0.5f);
        float scaleX = halfW / Mathf.Max(1f, _map.CurrentRadius);
        float scaleY = halfH / Mathf.Max(1f, _map.CurrentRadius);
        Vector2 worldDelta = new Vector2(-localDelta.x / scaleX, -localDelta.y / scaleY);
        _map.PanWorldMap(worldDelta);
    }

    public void OnMapEndDrag()
    {
        _isDraggingMap = false;
    }

    public void OnPointerClick(PointerEventData eventData)
    {
        if (!_worldMode || _map == null || _viewRect == null) return;
        if (_dragMovedEnough)
        {
            _dragMovedEnough = false;
            return;
        }

        if (eventData.button == PointerEventData.InputButton.Right)
        {
            _map.ClearWaypoint();
            return;
        }

        if (eventData.button == PointerEventData.InputButton.Left)
        {
            if (RectTransformUtility.ScreenPointToLocalPointInRectangle(_viewRect, eventData.position, eventData.pressEventCamera, out Vector2 localPt))
            {
                float halfW = Mathf.Max(1f, _viewRect.rect.width * 0.5f);
                float halfH = Mathf.Max(1f, _viewRect.rect.height * 0.5f);
                Vector2 norm = new Vector2(localPt.x / halfW, localPt.y / halfH);

                // ตรวจสอบว่าคลิกโดนไอคอนหินเทเลพอร์ต (Waystone) บน World Map หรือไม่ -> ถ้าปลดล็อกแล้ววาร์ปทันที!
                Vector3 clickedWorld = new Vector3(
                    _map.Focus.x + Mathf.Clamp(norm.x, -1f, 1f) * _map.CurrentRadius,
                    0f,
                    _map.Focus.z + Mathf.Clamp(norm.y, -1f, 1f) * _map.CurrentRadius);
                float hitRadius = Mathf.Max(32f, _map.CurrentRadius * 0.055f);
                TeleportWaystone hitWaystone = TeleportWaystone.FindNearestToWorldPoint(clickedWorld, hitRadius);
                if (hitWaystone != null)
                {
                    if (hitWaystone.IsUnlocked)
                    {
                        TeleportWaystone.TryFastTravelTo(hitWaystone, out _);
                    }
                    else
                    {
                        _map.SetWaypoint(hitWaystone.transform.position);
                        PlayerStatusHud.Instance?.ShowToast(
                            $"Waystone '{hitWaystone.DisplayName}' is locked — Waypoint pinned! Walk there and press [E] to attune.",
                            new Color(1f, 0.82f, 0.30f),
                            3.0f);
                    }
                    return;
                }

                _map.SetWaypointFromNormalizedMapClick(norm);
            }
        }
    }

    private void Update()
    {
        if (_map == null) return;

        // เมื่อสมุด Grimoire (InventoryUI) เป็นตัวโฮสต์ World Map:
        //   - ซ่อนมินิแมปมุมจอชั่วคราวขณะที่สมุดเปิดอยู่ เพื่อไม่ให้รกสายตา
        //   - คงมินิแมปมุมจอไว้โหมดขนาดเล็กเสมอ ไม่ขยายเป็นหน้าต่างแยก
        bool grimoireHostsMap = InventoryUI.Instance != null;
        if (grimoireHostsMap)
        {
            bool hideCorner = InventoryUI.Instance.IsOpen || GameplayInput.IsBlocked;
            if (_frameRect != null && _frameRect.gameObject.activeSelf == hideCorner)
                _frameRect.gameObject.SetActive(!hideCorner);
            if (_worldMode) ApplyMode(false);
            if (hideCorner) return;
        }
        else
        {
            bool hideCorner = GameplayInput.IsBlocked && !_map.IsWorldMapOpen;
            if (_frameRect != null && _frameRect.gameObject.activeSelf == hideCorner)
                _frameRect.gameObject.SetActive(!hideCorner);
            if (hideCorner) return;
            if (_worldMode != _map.IsWorldMapOpen) ApplyMode(_map.IsWorldMapOpen);
        }

        if (_view != null && _view.texture != _map.MapTexture) _view.texture = _map.MapTexture;

        if (_lastLanguage != GameLocalization.Current)
        {
            _lastLanguage = GameLocalization.Current;
            _lastZoomHundredths = -1;
            _waypointUiInitialized = false;
        }

        if (_zoomLabel != null && _worldMode)
        {
            float displayZoom = 1f / Mathf.Max(0.1f, _map.WorldMapZoom);
            int zoomHundredths = Mathf.RoundToInt(displayZoom * 100f);
            int radiusInt = Mathf.RoundToInt(_map.CurrentRadius);
            if (zoomHundredths != _lastZoomHundredths || radiusInt != _lastRadiusInt)
            {
                _lastZoomHundredths = zoomHundredths;
                _lastRadiusInt = radiusInt;
                _zoomLabel.text = GameLocalization.Tf(
                    "Zoom: {0:0.00}x  (Radius {1}m)",
                    "ซูม: {0:0.00}x  (รัศมี {1} ม.)",
                    zoomHundredths * 0.01f, radiusInt);
            }
        }

        bool hasWp = _map.HasActiveWaypoint;
        if (hasWp)
        {
            float dist = _map.GetLocalPlayerDistanceToWaypoint();
            int distInt = Mathf.RoundToInt(dist);
            int distTenths = Mathf.RoundToInt(dist * 10f);
            int wpX = Mathf.RoundToInt(_map.ActiveWaypointPosition.x);
            int wpZ = Mathf.RoundToInt(_map.ActiveWaypointPosition.z);

            if (!_waypointUiInitialized || !_lastHasWaypoint || distInt != _lastWpDistInt)
            {
                _lastWpDistInt = distInt;
                if (_miniFooterText != null)
                {
                    _miniFooterText.text = GameLocalization.Tf("PIN: {0}m  |  [M] Map", "หมุด: {0}ม.  |  [M] แผนที่", distInt);
                    _miniFooterText.color = UITheme.JadeAccent;
                }
            }
            if (!_waypointUiInitialized || !_lastHasWaypoint || wpX != _lastWpX || wpZ != _lastWpZ || distTenths != _lastWpDistTenths)
            {
                _lastWpX = wpX;
                _lastWpZ = wpZ;
                _lastWpDistTenths = distTenths;
                if (_waypointText != null)
                {
                    _waypointText.text = GameLocalization.Tf(
                        "Waypoint Pinned: ({0}, {1}) — {2:0.0}m away  (Right-Click to Clear)",
                        "ปักหมุดแล้ว: ({0}, {1}) — ห่าง {2:0.0} ม.  (คลิกขวาเพื่อล้าง)",
                        wpX, wpZ, distTenths * 0.1f);
                    _waypointText.color = UITheme.JadeAccent;
                }
            }
            if (!_waypointUiInitialized || !_lastHasWaypoint)
            {
                if (_clearPinBtn != null) _clearPinBtn.interactable = true;
            }
            _waypointUiInitialized = true;
            _lastHasWaypoint = true;
        }
        else if (!_waypointUiInitialized || _lastHasWaypoint)
        {
            _waypointUiInitialized = true;
            _lastHasWaypoint = false;
            _lastWpDistInt = -1;
            _lastWpDistTenths = -1;
            if (_miniFooterText != null)
            {
                _miniFooterText.text = GameLocalization.T("[M] World Map", "[M] แผนที่โลก");
                _miniFooterText.color = UITheme.TextSecondary;
            }
            if (_waypointText != null)
            {
                _waypointText.text = GameLocalization.T(
                    "Left-Click to Pin Waypoint  •  Drag to Pan  •  Scroll Wheel to Zoom",
                    "คลิกซ้ายปักหมุด  •  ลากเพื่อเลื่อนแผนที่  •  ลูกกลิ้งเมาส์เพื่อซูม");
                _waypointText.color = UITheme.TextSecondary;
            }
            if (_clearPinBtn != null) _clearPinBtn.interactable = false;
        }

        _map.CollectMarkers(_markers);

        float halfW = _viewRect.rect.width * 0.5f;
        float halfH = _viewRect.rect.height * 0.5f;
        float radius = Mathf.Max(1f, _map.CurrentRadius);
        float scale = Mathf.Min(halfW, halfH) / radius;
        Vector3 focus = _map.Focus;
        float limitX = halfW - 12f;
        float limitY = halfH - 12f;
        bool circularClamp = !_worldMode && _hasCircleBezel;
        float circleLimit = Mathf.Min(halfW, halfH) - 10f;

        _placedLabelRects.Clear();
        UpdateWorldZoneOverlays(focus, scale);
        int used = 0;

        for (int i = 0; i < _markers.Count; i++)
        {
            var m = _markers[i];
            float x = (m.position.x - focus.x) * scale;
            float y = (m.position.z - focus.z) * scale;

            if (circularClamp)
            {
                float distSq = x * x + y * y;
                if (distSq > circleLimit * circleLimit)
                {
                    if (m.kind == MarkerKind.Enemy || m.kind == MarkerKind.Loot) continue;
                    float inv = circleLimit / Mathf.Sqrt(distSq);
                    x *= inv;
                    y *= inv;
                }
            }
            else
            {
                bool outside = Mathf.Abs(x) > limitX || Mathf.Abs(y) > limitY;
                if (outside)
                {
                    if (m.kind == MarkerKind.Enemy || m.kind == MarkerKind.Loot) continue;
                    x = Mathf.Clamp(x, -limitX, limitX);
                    y = Mathf.Clamp(y, -limitY, limitY);
                }
            }

            var widget = GetWidget(used++);
            Style(widget, m, _worldMode);
            widget.rect.anchoredPosition = new Vector2(x, y);

            // ป้องกันป้ายข้อความบนแผนที่ซ้อนทับกันในโหมด World Map
            if (_worldMode && widget.label.gameObject.activeSelf)
            {
                var lrt = widget.label.rectTransform;
                Vector2 center = new Vector2(x, y) + lrt.anchoredPosition;
                Rect candidate = new Rect(center.x - 58f, center.y - 10f, 116f, 20f);
                if (OverlapsAnyLabel(candidate))
                {
                    // ลองเลื่อนขึ้นด้านบนหนึ่งจังหวะก่อน หากยังทับอยู่ให้ซ่อนป้ายที่มีความสำคัญรองลงมา
                    Vector2 nudgedPos = lrt.anchoredPosition + new Vector2(0f, 22f);
                    Rect nudgedRect = new Rect((new Vector2(x, y) + nudgedPos).x - 58f, (new Vector2(x, y) + nudgedPos).y - 10f, 116f, 20f);
                    if (!OverlapsAnyLabel(nudgedRect))
                    {
                        lrt.anchoredPosition = nudgedPos;
                        _placedLabelRects.Add(nudgedRect);
                    }
                    else if (m.kind != MarkerKind.LocalPlayer && m.kind != MarkerKind.Boss && m.kind != MarkerKind.Waypoint)
                    {
                        widget.label.gameObject.SetActive(false);
                    }
                    else
                    {
                        _placedLabelRects.Add(candidate);
                    }
                }
                else
                {
                    _placedLabelRects.Add(candidate);
                }
            }
        }

        for (int i = used; i < _pool.Count; i++)
        {
            if (_pool[i].root.activeSelf) _pool[i].root.SetActive(false);
        }
    }

    /// <summary>
    /// วาดวงโปร่งแสงแสดงอาณาเขตโซนหลักทั้งหมดบน World Map (Comfort Zone, Starter Camps 1–2, Mid-Field Camps 3–4, Boss Citadel)
    /// ย่อ-ขยายและเลื่อนตำแหน่งสัมพันธ์กับ Zoom และ Pan ของแผนที่แบบเรียลไทม์
    /// </summary>
    private void UpdateWorldZoneOverlays(Vector3 focus, float scale)
    {
        if (_zoneOverlayContainer == null) return;
        if (!_worldMode)
        {
            for (int i = 0; i < _zoneOverlayPool.Count; i++)
                if (_zoneOverlayPool[i].gameObject.activeSelf) _zoneOverlayPool[i].gameObject.SetActive(false);
            return;
        }

        int idx = 0;
        if (SafeZone.Instance != null)
        {
            PlaceZoneOverlay(idx++, SafeZone.Instance.Center, SafeZone.Instance.Radius + 2f, focus, scale, new Color(0.14f, 0.90f, 0.64f, 0.16f));
        }

        if (SandboxWorldSpawner.Instance != null)
        {
            var camps = SandboxWorldSpawner.Instance.Camps;
            for (int i = 0; i < camps.Count; i++)
            {
                var c = camps[i];
                Color col = c.MaxLevel <= 10
                    ? new Color(0.98f, 0.64f, 0.18f, 0.14f)  // โซน Tier 1 Starter (Lv.1–10)
                    : new Color(0.95f, 0.30f, 0.22f, 0.15f); // โซน Tier 2 Mid-Field Frontier (Lv.11–22)
                PlaceZoneOverlay(idx++, c.Center, Mathf.Max(14f, c.CampAreaRadius), focus, scale, col);
            }

            PlaceZoneOverlay(idx++, SandboxWorldSpawner.Instance.BossArenaCenter, SandboxWorldSpawner.Instance.BossArenaProximityRadius, focus, scale, new Color(0.92f, 0.14f, 0.18f, 0.18f));
        }

        // วาดวงขอบเขตของแคมป์ที่ผู้เล่นวาง MonsterSpawnZone เองบน World Map (M)
        for (int i = 0; i < MonsterSpawnZone.All.Count; i++)
        {
            var z = MonsterSpawnZone.All[i];
            if (z == null || !z.isActiveAndEnabled || !z.ShowOnWorldMap) continue;
            Color col = z.IsBossZone
                ? new Color(0.92f, 0.14f, 0.18f, 0.18f)
                : (z.ZoneMaxLevel <= 10
                    ? new Color(0.98f, 0.64f, 0.18f, 0.14f)
                    : new Color(0.95f, 0.30f, 0.22f, 0.15f));
            PlaceZoneOverlay(idx++, z.transform.position, Mathf.Max(11f, z.TerritoryRadius), focus, scale, col);
        }

        for (int i = idx; i < _zoneOverlayPool.Count; i++)
        {
            if (_zoneOverlayPool[i].gameObject.activeSelf) _zoneOverlayPool[i].gameObject.SetActive(false);
        }
    }

    private void PlaceZoneOverlay(int index, Vector3 worldPos, float worldRadius, Vector3 focus, float scale, Color color)
    {
        while (_zoneOverlayPool.Count <= index)
        {
            var img = NewImage(_zoneOverlayContainer, $"ZoneOverlay_{_zoneOverlayPool.Count}", color);
            img.sprite = HudIcons.GetSprite("circle");
            img.raycastTarget = false;
            var rt = img.rectTransform;
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
            _zoneOverlayPool.Add(img);
        }

        var overlay = _zoneOverlayPool[index];
        overlay.color = color;
        float x = (worldPos.x - focus.x) * scale;
        float y = (worldPos.z - focus.z) * scale;
        float diam = Mathf.Max(20f, worldRadius * 2f * scale);
        overlay.rectTransform.anchoredPosition = new Vector2(x, y);
        overlay.rectTransform.sizeDelta = new Vector2(diam, diam);
        if (!overlay.gameObject.activeSelf) overlay.gameObject.SetActive(true);
    }

    private bool OverlapsAnyLabel(Rect candidate)
    {
        for (int i = 0; i < _placedLabelRects.Count; i++)
        {
            if (_placedLabelRects[i].Overlaps(candidate)) return true;
        }
        return false;
    }

    /// <summary>
    /// ซิงก์โหมดการแสดงผล World Map / Minimap ทันทีเมื่อ MapManager สั่งเปิดปิด
    /// </summary>
    public void SyncWorldModeImmediate(bool world)
    {
        if (InventoryUI.Instance != null) world = false;
        if (_worldMode != world) ApplyMode(world);
    }

    private void ApplyMode(bool world)
    {
        _worldMode = world;
        if (_topNavBar != null) _topNavBar.SetActive(world);
        if (_footerBar != null) _footerBar.SetActive(world);
        if (_sidePanel != null) _sidePanel.SetActive(world);
        if (_miniFooter != null) _miniFooter.SetActive(!world);
        if (_view != null) _view.raycastTarget = world;

        if (world)
        {
            if (_frameImg != null) _frameImg.color = UITheme.BrushedGold;
            if (_innerImg != null) _innerImg.color = UITheme.ObsidianDeep;
            if (_bezelOverlay != null) _bezelOverlay.gameObject.SetActive(false);
            if (_circleMask != null) _circleMask.enabled = false;
            if (_viewRectMask != null) _viewRectMask.enabled = true;

            _frameRect.anchorMin = _frameRect.anchorMax = _frameRect.pivot = new Vector2(0.5f, 0.5f);
            _frameRect.anchoredPosition = new Vector2(0f, 18f);
            float totalH = HeaderHeight + WorldMapAreaSize + FooterHeight + Border * 2f;
            _frameRect.sizeDelta = new Vector2(WorldModalWidth + Border * 2f, totalH);

            _circleMaskRect.anchorMin = Vector2.zero;
            _circleMaskRect.anchorMax = Vector2.one;
            _circleMaskRect.pivot = new Vector2(0.5f, 0.5f);
            _circleMaskRect.offsetMin = new Vector2(12f, FooterHeight + 8f);
            _circleMaskRect.offsetMax = new Vector2(-(SideBarWidth + 24f), -(HeaderHeight + 8f));
        }
        else if (_hasCircleBezel)
        {
            // โหมดมินิแมปวงกลมทองเหลืองโบราณ: 204x230 (x=18..222, bottom=-246 ตรงแนว Quest Scroll พอดีเป๊ะ!)
            if (_frameImg != null) _frameImg.color = Color.clear;
            if (_innerImg != null) _innerImg.color = Color.clear;
            if (_bezelOverlay != null) _bezelOverlay.gameObject.SetActive(true);
            if (_circleMask != null) _circleMask.enabled = true;
            if (_viewRectMask != null) _viewRectMask.enabled = false;

            _frameRect.anchorMin = _frameRect.anchorMax = _frameRect.pivot = new Vector2(0f, 1f);
            _frameRect.anchoredPosition = new Vector2(18f, -16f);
            _frameRect.sizeDelta = new Vector2(204f, 230f);

            // วงกลมแผนที่ขนาด 168x168 ซ่อนขอบพอดีใต้กรอบวงแหวนทองเหลือง 204x204
            _circleMaskRect.anchorMin = _circleMaskRect.anchorMax = _circleMaskRect.pivot = new Vector2(0.5f, 1f);
            _circleMaskRect.anchoredPosition = new Vector2(0f, -14f);
            _circleMaskRect.sizeDelta = new Vector2(168f, 168f);
        }
        else
        {
            if (_frameImg != null) _frameImg.color = UITheme.BrushedGold;
            if (_innerImg != null) _innerImg.color = UITheme.ObsidianDeep;
            if (_circleMask != null) _circleMask.enabled = false;
            if (_viewRectMask != null) _viewRectMask.enabled = true;

            _frameRect.anchorMin = _frameRect.anchorMax = _frameRect.pivot = new Vector2(0f, 1f);
            _frameRect.anchoredPosition = new Vector2(18f, -18f);
            _frameRect.sizeDelta = new Vector2(MiniSize + Border * 2f, MiniSize + 24f + Border * 2f);

            _circleMaskRect.anchorMin = Vector2.zero;
            _circleMaskRect.anchorMax = Vector2.one;
            _circleMaskRect.pivot = new Vector2(0.5f, 0.5f);
            _circleMaskRect.offsetMin = new Vector2(0f, 24f);
            _circleMaskRect.offsetMax = Vector2.zero;
        }
    }

    // ------------------------------------------------------------------ พูลของหมุดแผนที่

    private MarkerWidget GetWidget(int index)
    {
        while (_pool.Count <= index)
        {
            var go = new GameObject("Marker" + _pool.Count, typeof(RectTransform));
            go.transform.SetParent(_viewRect, false);
            var rt = (RectTransform)go.transform;
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);

            var imgGo = new GameObject("Icon", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            imgGo.transform.SetParent(go.transform, false);
            var img = imgGo.GetComponent<Image>();
            img.raycastTarget = false;
            var irt = img.rectTransform;
            irt.anchorMin = irt.anchorMax = irt.pivot = new Vector2(0.5f, 0.5f);
            irt.anchoredPosition = Vector2.zero;

            var lbl = MakeText(go.transform, "Label", "", 12, FontStyle.Bold, TextAnchor.UpperCenter,
                Color.white, new Vector2(0.5f, 0.5f), new Vector2(0f, -16f), new Vector2(180f, 22f));
            lbl.horizontalOverflow = HorizontalWrapMode.Overflow;
            UITheme.AddShadow(lbl.gameObject, 1f);

            _pool.Add(new MarkerWidget { root = go, rect = rt, icon = img, label = lbl });
        }

        var w = _pool[index];
        if (!w.root.activeSelf) w.root.SetActive(true);
        return w;
    }

    private static void Style(MarkerWidget w, MapMarker m, bool worldMode)
    {
        var irt = w.icon.rectTransform;
        var lrt = w.label.rectTransform;
        irt.localRotation = Quaternion.identity;
        lrt.anchoredPosition = new Vector2(0f, -16f);
        bool showLabel = worldMode;

        switch (m.kind)
        {
            case MarkerKind.LocalPlayer:
                w.icon.sprite = HudIcons.GetSprite("player_arrow");
                w.icon.color = Color.white;
                irt.sizeDelta = worldMode ? new Vector2(20f, 20f) : new Vector2(14f, 14f);
                if (PlayerCombat.Local != null)
                {
                    float yaw = PlayerCombat.Local.transform.eulerAngles.y;
                    irt.localRotation = Quaternion.Euler(0f, 0f, -yaw);
                }
                w.label.color = Color.white;
                lrt.anchoredPosition = new Vector2(24f, 6f);
                break;

            case MarkerKind.RemotePlayer:
                w.icon.sprite = HudIcons.GetSprite("circle");
                w.icon.color = new Color(0.25f, 0.92f, 1f);
                irt.sizeDelta = new Vector2(12f, 12f);
                w.label.color = new Color(0.55f, 0.95f, 1f);
                break;

            case MarkerKind.DownedAlly:
            {
                // หมุดเพื่อนล้มกะพริบแดง-ทองโดดเด่น เกาะขอบมินิแมปบอกทิศวิ่งไปชุบได้ทันที
                float pulse = 0.55f + 0.45f * Mathf.Sin(Time.unscaledTime * 8.5f);
                Sprite heartSp = GrimoireTheme.GetIconHeart();
                w.icon.sprite = heartSp != null ? heartSp : HudIcons.GetSprite("diamond");
                w.icon.color = Color.Lerp(new Color(1f, 0.18f, 0.18f, 1f), new Color(1f, 0.86f, 0.30f, 1f), pulse);
                w.icon.preserveAspect = true;
                float sz = (worldMode ? 24f : 17f) * (0.94f + pulse * 0.18f);
                irt.sizeDelta = new Vector2(sz, sz);
                w.label.color = new Color(1f, 0.38f, 0.28f, 1f);
                lrt.anchoredPosition = new Vector2(0f, -18f);
                showLabel = true;
                break;
            }

            case MarkerKind.Boss:
                w.icon.sprite = HudIcons.GetSprite("boss");
                w.icon.color = new Color(1f, 0.35f, 0.18f);
                irt.sizeDelta = worldMode ? new Vector2(28f, 28f) : new Vector2(21f, 21f);
                w.label.color = new Color(1f, 0.72f, 0.25f);
                lrt.anchoredPosition = new Vector2(0f, -18f);
                break;

            case MarkerKind.EnemyCamp:
                w.icon.sprite = HudIcons.GetSprite("camp");
                w.icon.color = new Color(1f, 0.58f, 0.15f, 0.92f);
                irt.sizeDelta = worldMode ? new Vector2(22f, 22f) : new Vector2(17f, 17f);
                w.label.color = new Color(1f, 0.78f, 0.40f);
                lrt.anchoredPosition = new Vector2(0f, -16f);
                break;

            case MarkerKind.LootChest:
                w.icon.sprite = HudIcons.GetSprite("chest");
                w.icon.color = UITheme.BrushedGoldBright;
                irt.sizeDelta = worldMode ? new Vector2(20f, 20f) : new Vector2(16f, 16f);
                w.label.color = UITheme.BrushedGoldBright;
                lrt.anchoredPosition = new Vector2(0f, 24f);
                break;

            case MarkerKind.SafeZone:
                w.icon.sprite = HudIcons.GetSprite("shield");
                w.icon.color = UITheme.JadeAccent;
                irt.sizeDelta = worldMode ? new Vector2(26f, 26f) : new Vector2(18f, 18f);
                w.label.color = UITheme.JadeAccent;
                lrt.anchoredPosition = new Vector2(0f, 26f);
                break;

            case MarkerKind.NpcMerchant:
                w.icon.sprite = HudIcons.GetSprite("chest");
                w.icon.color = new Color(0.28f, 0.98f, 0.72f, 1f);
                irt.sizeDelta = worldMode ? new Vector2(21f, 21f) : new Vector2(16f, 16f);
                w.label.color = new Color(0.36f, 1.00f, 0.78f, 1f);
                lrt.anchoredPosition = new Vector2(0f, -17f);
                break;

            case MarkerKind.NpcBlacksmith:
                w.icon.sprite = HudIcons.GetSprite("sword");
                w.icon.color = new Color(1.00f, 0.68f, 0.22f, 1f);
                irt.sizeDelta = worldMode ? new Vector2(21f, 21f) : new Vector2(16f, 16f);
                w.label.color = new Color(1.00f, 0.76f, 0.34f, 1f);
                lrt.anchoredPosition = new Vector2(0f, -17f);
                break;

            case MarkerKind.NpcAngler:
                w.icon.sprite = HudIcons.GetSprite("diamond");
                w.icon.color = new Color(0.24f, 0.90f, 0.98f, 1f);
                irt.sizeDelta = worldMode ? new Vector2(21f, 21f) : new Vector2(16f, 16f);
                w.label.color = new Color(0.42f, 0.95f, 1.00f, 1f);
                lrt.anchoredPosition = new Vector2(0f, -17f);
                break;

            case MarkerKind.MysticFishingEvent:
            {
                float pulse = 0.55f + 0.45f * Mathf.Sin(Time.unscaledTime * 6.5f);
                w.icon.sprite = HudIcons.GetSprite("diamond");
                w.icon.color = Color.Lerp(new Color(0.76f, 0.34f, 1.00f, 1f), new Color(1.00f, 0.86f, 0.28f, 1f), pulse);
                float sz = (worldMode ? 26f : 19f) * (0.94f + pulse * 0.18f);
                irt.sizeDelta = new Vector2(sz, sz);
                w.label.color = new Color(0.95f, 0.82f, 1.00f, 1f);
                lrt.anchoredPosition = new Vector2(0f, 22f);
                showLabel = true;
                break;
            }

            case MarkerKind.NpcQuestAvailable:
            {
                Sprite qPin = GrimoireTheme.GetPinQuest();
                w.icon.sprite = qPin != null ? qPin : HudIcons.GetSprite("diamond");
                w.icon.color = qPin != null ? Color.white : GrimoireTheme.BrassGoldBright;
                w.icon.preserveAspect = true;
                irt.sizeDelta = worldMode ? new Vector2(26f, 36f) : new Vector2(19f, 26f);
                w.label.color = GrimoireTheme.BrassGoldBright;
                lrt.anchoredPosition = new Vector2(0f, -20f);
                break;
            }

            case MarkerKind.NpcQuestTurnIn:
            {
                Sprite tPin = GrimoireTheme.GetPinTurnIn();
                w.icon.sprite = tPin != null ? tPin : HudIcons.GetSprite("diamond");
                w.icon.color = tPin != null ? Color.white : new Color(0.32f, 0.98f, 0.68f, 1f);
                w.icon.preserveAspect = true;
                irt.sizeDelta = worldMode ? new Vector2(28f, 38f) : new Vector2(21f, 28f);
                w.label.color = new Color(0.42f, 1f, 0.72f, 1f);
                lrt.anchoredPosition = new Vector2(0f, -22f);
                break;
            }

            case MarkerKind.WaystoneUnlocked:
                w.icon.sprite = HudIcons.GetSprite("diamond");
                w.icon.color = new Color(0.24f, 0.98f, 0.80f, 1f);
                irt.sizeDelta = worldMode ? new Vector2(24f, 24f) : new Vector2(17f, 17f);
                w.label.color = new Color(0.38f, 1.00f, 0.84f, 1f);
                lrt.anchoredPosition = new Vector2(0f, 22f);
                showLabel = worldMode;
                break;

            case MarkerKind.WaystoneLocked:
                w.icon.sprite = HudIcons.GetSprite("diamond");
                w.icon.color = new Color(0.62f, 0.68f, 0.78f, 0.85f);
                irt.sizeDelta = worldMode ? new Vector2(19f, 19f) : new Vector2(14f, 14f);
                w.label.color = new Color(0.75f, 0.80f, 0.88f, 0.9f);
                lrt.anchoredPosition = new Vector2(0f, 20f);
                showLabel = worldMode;
                break;

            case MarkerKind.Waypoint:
                w.icon.sprite = HudIcons.GetSprite("waypoint");
                w.icon.color = new Color(0.20f, 1.0f, 0.68f);
                irt.sizeDelta = worldMode ? new Vector2(24f, 24f) : new Vector2(18f, 18f);
                w.label.color = new Color(0.35f, 1.0f, 0.75f);
                lrt.anchoredPosition = new Vector2(0f, 26f);
                showLabel = true;
                break;

            case MarkerKind.Enemy:
                w.icon.sprite = HudIcons.GetSprite("circle");
                w.icon.color = new Color(1f, 0.18f, 0.18f);
                irt.sizeDelta = new Vector2(8f, 8f);
                showLabel = false;
                break;

            default:
                w.icon.sprite = HudIcons.GetSprite("diamond");
                w.icon.color = UITheme.BrushedGoldBright;
                irt.sizeDelta = new Vector2(9f, 9f);
                showLabel = false;
                break;
        }

        w.label.gameObject.SetActive(showLabel && !string.IsNullOrEmpty(m.label));
        if (showLabel) w.label.text = m.label;
    }

    // ------------------------------------------------------------------ ฟังก์ชันสร้าง UI

    private GameObject MakeTabButton(Transform parent, string name, string label, float x, float w, bool active, UnityEngine.Events.UnityAction onClick)
    {
        Color bg = active ? UITheme.BrushedGold : new Color(0.14f, 0.17f, 0.24f, 1f);
        var img = NewImage(parent, name, bg);
        UITheme.ApplySlicedStyle(img, bg);
        var rt = img.rectTransform;
        rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0f, 1f);
        rt.anchoredPosition = new Vector2(x, -9f);
        rt.sizeDelta = new Vector2(w, 34f);

        var btn = img.gameObject.AddComponent<Button>();
        btn.targetGraphic = img;
        btn.onClick.AddListener(onClick);

        MakeText(img.transform, "Text", label, 13, FontStyle.Bold, TextAnchor.MiddleCenter,
            active ? new Color(0.08f, 0.06f, 0.02f) : Color.white, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(w - 8f, 28f));
        return img.gameObject;
    }

    private static Image NewImage(Transform parent, string name, Color color)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        go.transform.SetParent(parent, false);
        var img = go.GetComponent<Image>();
        img.color = color;
        return img;
    }

    private Text MakeText(Transform parent, string name, string text, int size, FontStyle style, TextAnchor align, Color color, Vector2 anchor, Vector2 pos, Vector2 dim)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
        go.transform.SetParent(parent, false);
        var rt = (RectTransform)go.transform;
        rt.anchorMin = rt.anchorMax = rt.pivot = anchor;
        rt.anchoredPosition = pos;
        rt.sizeDelta = dim;
        var t = go.GetComponent<Text>();
        t.font = _font;
        t.fontSize = size;
        t.fontStyle = style;
        t.alignment = align;
        t.color = color;
        t.text = text;
        t.raycastTarget = false;
        return t;
    }

    private class MapClickRelay : MonoBehaviour,
        IPointerClickHandler, IScrollHandler, IBeginDragHandler, IDragHandler, IEndDragHandler
    {
        public MinimapUI owner;
        public void OnPointerClick(PointerEventData eventData) => owner?.OnPointerClick(eventData);
        public void OnScroll(PointerEventData eventData) => owner?.OnMapScroll(eventData);
        public void OnBeginDrag(PointerEventData eventData) => owner?.OnMapBeginDrag(eventData);
        public void OnDrag(PointerEventData eventData) => owner?.OnMapDrag(eventData);
        public void OnEndDrag(PointerEventData eventData) => owner?.OnMapEndDrag();
    }
}
