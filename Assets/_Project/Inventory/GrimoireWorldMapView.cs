using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>
/// หน้าแผนที่โลกแบบสมุดนักสำรวจ (Illuminated Cartography Atlas Spread) ที่ฝังอยู่ภายในสมุด Grimoire [I / M]:
///   - กางแผนที่ขนาดใหญ่ข้ามหน้าซ้าย-กลางในกรอบไม้และทองเหลือง พร้อมทิศ N/E/S/W และแถบควบคุม+คำอธิบายบนหน้าขวา
///   - รองรับทุกการโต้ตอบจริง: คลิกลากเลื่อนแผนที่ (Pan), หมุนลูกกลิ้งเมาส์ซูม (Scroll Zoom), คลิกซ้ายปักหมุด Waypoint 3D,
///     คลิกโดน Waystone ที่ปลดล็อกเพื่อวาร์ปทันที (Fast Travel), และคลิกขวาเพื่อล้างหมุด
///   - ใช้ Pooled Markers + Zone Overlays + Zero-GC Dirty Checks สำหรับข้อความซูมและระยะหมุด
/// </summary>
public sealed class GrimoireWorldMapView : MonoBehaviour
{
    private const float SpreadWidth = 1076f;
    private const float SpreadHeight = 602f;
    private const float MapFrameW = 706f;
    private const float MapFrameH = 524f;

    private struct MarkerWidget
    {
        public GameObject root;
        public RectTransform rect;
        public Image icon;
        public Text label;
    }

    private Font _font;
    private RawImage _mapView;
    private RectTransform _mapViewRect;
    private RectTransform _zoneOverlayContainer;
    private Text _zoomLabel;
    private Text _waypointStatusText;
    private Button _clearPinBtn;

    private readonly List<MapMarker> _markers = new List<MapMarker>(64);
    private readonly List<MarkerWidget> _markerPool = new List<MarkerWidget>(64);
    private readonly List<Image> _zoneOverlayPool = new List<Image>(16);
    private readonly List<Rect> _placedLabelRects = new List<Rect>(48);

    // สถานะการลากเลื่อนแผนที่ (Pan)
    private bool _isDraggingMap;
    private bool _dragMovedEnough;
    private Vector2 _lastDragScreenPos;

    // แคชค่าเดิมสำหรับ Zero-GC Dirty Check
    private int _lastZoomHundredths = -1;
    private int _lastRadiusInt = -1;
    private bool _wpUiInit;
    private bool _lastHasWp;
    private int _lastWpX = int.MinValue;
    private int _lastWpZ = int.MinValue;
    private int _lastWpDistTenths = -1;

    public static GrimoireWorldMapView Create(Transform bookRoot, Font font)
    {
        var go = new GameObject("WorldMapAtlasSpread", typeof(RectTransform));
        go.transform.SetParent(bookRoot, false);
        var rt = (RectTransform)go.transform;
        rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
        // จัดให้อยู่พอดีภายในกรอบทองประดับมุมของ OpenBookBase (y = 56..658 จาก 760 -> center +23px)
        rt.anchoredPosition = new Vector2(0f, 23f);
        rt.sizeDelta = new Vector2(SpreadWidth, SpreadHeight);

        var view = go.AddComponent<GrimoireWorldMapView>();
        view.Build(font);
        go.SetActive(false);
        return view;
    }

    private void Build(Font font)
    {
        _font = font != null ? font : UITheme.GetFont();

        // ============================================================
        // 1. โซนแผนที่ขนาดใหญ่ (ซ้าย + กลางของสมุด 706 x 524 ภายในกรอบทอง)
        // ============================================================
        var mapTitle = MakeLabel(transform, "AtlasTitle", "CARTOGRAPHY ATLAS  •  WORLD MAP", 17, FontStyle.Bold,
            TextAnchor.MiddleLeft, GrimoireTheme.InkCrimson, 8f, 4f, 540f, 26f);
        UITheme.AddShadow(mapTitle.gameObject, 0.6f);

        var mapFrame = MakeImage(transform, "AtlasMapFrame", Color.white);
        GrimoireTheme.ApplySliced(mapFrame, GrimoireTheme.GetWoodFrameSprite(), Color.white);
        mapFrame.raycastTarget = false;
        Place(mapFrame.rectTransform, 6f, 34f, MapFrameW, MapFrameH);

        // พื้นหลังแผนที่โทนพาร์ชเมนต์อบอุ่น + Mask กันหมุดล้นกรอบ
        var viewGo = new GameObject("MapViewport", typeof(RectTransform), typeof(CanvasRenderer), typeof(RawImage), typeof(RectMask2D));
        viewGo.transform.SetParent(mapFrame.transform, false);
        _mapViewRect = (RectTransform)viewGo.transform;
        FillWithPadding(_mapViewRect, 10f);
        _mapView = viewGo.GetComponent<RawImage>();
        _mapView.color = new Color(1.00f, 0.96f, 0.88f, 1f);
        _mapView.raycastTarget = true;

        var relay = viewGo.AddComponent<AtlasMapInteractionRelay>();
        relay.owner = this;

        var zoneGo = new GameObject("ZoneOverlays", typeof(RectTransform));
        zoneGo.transform.SetParent(_mapViewRect, false);
        _zoneOverlayContainer = (RectTransform)zoneGo.transform;
        FillWithPadding(_zoneOverlayContainer, 0f);

        // เข็มทิศ 4 ทิศ (N / S / E / W) + เข็มทิศทองเหลืองโบราณ (Compass Rose จากชุดที่ 3)
        MakeCompassBadge(mapFrame.transform, "N", new Vector2(0.5f, 1f), new Vector2(0f, -14f));
        MakeCompassBadge(mapFrame.transform, "S", new Vector2(0.5f, 0f), new Vector2(0f, 14f));
        MakeCompassBadge(mapFrame.transform, "W", new Vector2(0f, 0.5f), new Vector2(16f, 0f));
        MakeCompassBadge(mapFrame.transform, "E", new Vector2(1f, 0.5f), new Vector2(-16f, 0f));

        Sprite compassSp = GrimoireTheme.GetCompassRoseSprite();
        if (compassSp != null)
        {
            var compassImg = MakeImage(mapFrame.transform, "AntiqueCompassRose", new Color(1f, 1f, 1f, 0.90f));
            compassImg.sprite = compassSp;
            compassImg.preserveAspect = true;
            compassImg.raycastTarget = false;
            var crt = compassImg.rectTransform;
            crt.anchorMin = crt.anchorMax = crt.pivot = new Vector2(1f, 1f);
            crt.anchoredPosition = new Vector2(-18f, -18f);
            crt.sizeDelta = new Vector2(68f, 68f);
        }

        // แถบสถานะหมุด Waypoint ด้านล่างแผนที่ (พาร์ชเมนต์สว่างอ่านชัด 100%)
        var wpStrip = MakeImage(transform, "WaypointStrip", Color.white);
        GrimoireTheme.ApplySliced(wpStrip, GrimoireTheme.GetParchmentInsetSprite(), Color.white);
        wpStrip.raycastTarget = false;
        Place(wpStrip.rectTransform, 6f, 564f, MapFrameW, 32f);

        _waypointStatusText = MakeLabel(wpStrip.transform, "WaypointInfo",
            GameLocalization.T(
                "Left-Click: Pin Waypoint or Warp Waystone  •  Drag: Pan  •  Scroll: Zoom  •  Right-Click: Clear Pin",
                "คลิกซ้าย: ปักหมุดหรือวาร์ป  •  ลาก: เลื่อนแผนที่  •  ลูกกลิ้ง: ซูม  •  คลิกขวา: ลบหมุด"),
            11, FontStyle.Bold, TextAnchor.MiddleLeft, GrimoireTheme.InkPrimary, 12f, 4f, MapFrameW - 24f, 24f);

        // ============================================================
        // 2. คอลัมน์ควบคุมและคำอธิบายสัญลักษณ์บนหน้าขวา (344 x 596)
        // ============================================================
        float rx = 726f;
        float rw = 344f;

        MakeLabel(transform, "ControlsHeader", GameLocalization.T("NAVIGATION & ZOOM", "การนำทางและซูมแผนที่"), 15, FontStyle.Bold, TextAnchor.MiddleLeft,
            GrimoireTheme.InkCrimson, rx, 6f, rw, 22f);

        _zoomLabel = MakeLabel(transform, "ZoomStatus", "Zoom: 1.00x  (Radius 110m)", 12, FontStyle.Bold, TextAnchor.MiddleLeft,
            GrimoireTheme.InkSecondary, rx, 30f, rw, 20f);

        MakeWoodButton(transform, "ZoomInBtn", GameLocalization.T("Zoom In (+)", "ซูมเข้า (+)"), rx, 56f, 168f, 34f, () => MapManager.Instance?.AdjustWorldMapZoom(-0.18f));
        MakeWoodButton(transform, "ZoomOutBtn", GameLocalization.T("Zoom Out (-)", "ซูมออก (-)"), rx + 176f, 56f, 168f, 34f, () => MapManager.Instance?.AdjustWorldMapZoom(0.18f));
        MakeWoodButton(transform, "ResetViewBtn", GameLocalization.T("Center & Reset Zoom", "กลับกึ่งกลางและรีเซ็ตซูม"), rx, 96f, rw, 34f, () => MapManager.Instance?.ResetWorldMapView());
        _clearPinBtn = MakeWoodButton(transform, "ClearPinBtn", GameLocalization.T("Clear Waypoint Pin", "ลบหมุดนำทาง"), rx, 136f, rw, 34f, () => MapManager.Instance?.ClearWaypoint());

        MakeParchmentDivider(transform, rx, 178f, rw);

        MakeLabel(transform, "ControlsTipHeader", GameLocalization.T("MAP CONTROLS", "วิธีใช้งานแผนที่"), 13, FontStyle.Bold, TextAnchor.MiddleLeft,
            GrimoireTheme.InkCrimson, rx, 188f, rw, 20f);

        MakeLabel(transform, "ControlsTipBody",
            GameLocalization.T(
                "• Left-Click & Drag : Pan across the world\n" +
                "• Mouse Scroll Wheel : Zoom In / Out\n" +
                "• Click Cyan Diamond : Fast Travel to Waystone\n" +
                "• Left-Click Terrain : Pin 3D Waypoint Beacon\n" +
                "• Right-Click Map : Clear Active Waypoint",
                "• คลิกซ้ายค้างและลาก : เลื่อนดูแผนที่รอบโลก\n" +
                "• ลูกกลิ้งเมาส์ : ซูมเข้า / ซูมออก\n" +
                "• คลิกเพชรสีฟ้า : วาร์ปไปยังแท่นเทเลพอร์ต\n" +
                "• คลิกซ้ายบนพื้น : ปักหมุดนำทางและลูกศรชี้ทิศ\n" +
                "• คลิกขวาบนแผนที่ : ลบหมุดนำทางปัจจุบัน"),
            11, FontStyle.Normal, TextAnchor.UpperLeft, GrimoireTheme.InkPrimary, rx, 210f, rw, 94f);

        MakeParchmentDivider(transform, rx, 310f, rw);

        MakeLabel(transform, "LegendHeader", GameLocalization.T("ATLAS LEGEND", "คำอธิบายสัญลักษณ์"), 13, FontStyle.Bold, TextAnchor.MiddleLeft,
            GrimoireTheme.InkCrimson, rx, 320f, rw, 20f);

        var legendWell = MakeImage(transform, "LegendBox", Color.white);
        GrimoireTheme.ApplySliced(legendWell, GrimoireTheme.GetParchmentInsetSprite(), Color.white);
        legendWell.raycastTarget = false;
        Place(legendWell.rectTransform, rx, 344f, rw, 252f);

        MakeLabel(legendWell.transform, "LegendBody",
            GameLocalization.T(
                "• White Arrow : You (Local Player)\n" +
                "• Cyan Circle : Party / Other Players\n" +
                "• Emerald Shield : Comfort Safe Zone\n" +
                "• Cyan Diamond : Unlocked Waystone (Click Warp)\n" +
                "• Slate Diamond : Locked Waystone (Pin Guide)\n" +
                "• Gold-Jade Chest : Town Merchant Shop\n" +
                "• Amber Sword : Master Blacksmith Forge\n" +
                "• Gold ! / ? Pin : Quest NPC / Turn-In\n" +
                "• Orange Flame : Monster Camps\n" +
                "• Crimson Crown : World Boss Arena\n" +
                "• Gold Chest / Diamond : Rewards & Loot\n" +
                "• Mint Beacon : Your Active Waypoint",
                "• ลูกศรขาว : ตำแหน่งของคุณ\n" +
                "• วงกลมฟ้า : เพื่อนร่วมปาร์ตี้ / ผู้เล่นอื่น\n" +
                "• โล่มรกต : เขตปลอดภัย (Safe Zone)\n" +
                "• เพชรสีฟ้า : แท่นวาร์ปที่ปลดล็อก (คลิกวาร์ปได้)\n" +
                "• เพชรสีเทา : แท่นวาร์ปที่ยังไม่ปลดล็อก\n" +
                "• หีบทอง-หยก : ร้านค้าเขตปลอดภัย\n" +
                "• ดาบอำพัน : ช่างตีเหล็ก (ตีบวก)\n" +
                "• เครื่องหมาย ! / ? : NPC รับและส่งภารกิจ\n" +
                "• เปลวไฟส้ม : แคมป์มอนสเตอร์\n" +
                "• มงกุฎแดง : ลานบอสโลก\n" +
                "• หีบทอง / เพชร : รางวัลและไอเทมดรอป\n" +
                "• หมุดเขียวมิ้นต์ : หมุดนำทางที่คุณปักไว้"),
            11, FontStyle.Bold, TextAnchor.UpperLeft, GrimoireTheme.InkPrimary, 12f, 10f, rw - 24f, 232f);
        GameLocalization.LanguageChanged += RefreshLocalizedStaticTexts;
    }

    private void OnDestroy()
    {
        GameLocalization.LanguageChanged -= RefreshLocalizedStaticTexts;
    }

    private void RefreshLocalizedStaticTexts()
    {
        _lastZoomHundredths = -1;
        _wpUiInit = false;
        SetChildText("AtlasTitle", GameLocalization.T("WORLD ATLAS  •  CARTOGRAPHY", "แผนที่โลก  •  การสำรวจ"));
        SetChildText("ControlsHeader", GameLocalization.T("NAVIGATION & ZOOM", "การนำทางและซูมแผนที่"));
        SetChildText("ZoomInBtn/Text", GameLocalization.T("Zoom In (+)", "ซูมเข้า (+)"));
        SetChildText("ZoomOutBtn/Text", GameLocalization.T("Zoom Out (-)", "ซูมออก (-)"));
        SetChildText("ResetViewBtn/Text", GameLocalization.T("Center & Reset Zoom", "กลับกึ่งกลางและรีเซ็ตซูม"));
        SetChildText("ClearPinBtn/Text", GameLocalization.T("Clear Waypoint Pin", "ลบหมุดนำทาง"));
        SetChildText("ControlsTipHeader", GameLocalization.T("MAP CONTROLS", "วิธีใช้งานแผนที่"));
        SetChildText("ControlsTipBody", GameLocalization.T(
            "• Left-Click & Drag : Pan across the world\n• Mouse Scroll Wheel : Zoom In / Out\n• Click Cyan Diamond : Fast Travel to Waystone\n• Left-Click Terrain : Pin 3D Waypoint Beacon\n• Right-Click Map : Clear Active Waypoint",
            "• คลิกซ้ายค้างและลาก : เลื่อนดูแผนที่รอบโลก\n• ลูกกลิ้งเมาส์ : ซูมเข้า / ซูมออก\n• คลิกเพชรสีฟ้า : วาร์ปไปยังแท่นเทเลพอร์ต\n• คลิกซ้ายบนพื้น : ปักหมุดนำทางและลูกศรชี้ทิศ\n• คลิกขวาบนแผนที่ : ลบหมุดนำทางปัจจุบัน"));
        SetChildText("LegendHeader", GameLocalization.T("ATLAS LEGEND", "คำอธิบายสัญลักษณ์"));
        SetChildText("LegendBox/LegendBody", GameLocalization.T(
            "• White Arrow : You (Local Player)\n• Cyan Circle : Party / Other Players\n• Emerald Shield : Comfort Safe Zone\n• Cyan Diamond : Unlocked Waystone (Click Warp)\n• Slate Diamond : Locked Waystone (Pin Guide)\n• Gold-Jade Chest : Town Merchant Shop\n• Amber Sword : Master Blacksmith Forge\n• Gold ! / ? Pin : Quest NPC / Turn-In\n• Violet-Gold Pulse : Mystic Fishing Event\n• Orange Flame : Monster Camps\n• Crimson Crown : World Boss Arena\n• Mint Beacon : Your Active Waypoint",
            "• ลูกศรขาว : ตำแหน่งของคุณ\n• วงกลมฟ้า : เพื่อนร่วมปาร์ตี้ / ผู้เล่นอื่น\n• โล่มรกต : เขตปลอดภัย (Safe Zone)\n• เพชรสีฟ้า : แท่นวาร์ปที่ปลดล็อก (คลิกวาร์ปได้)\n• เพชรสีเทา : แท่นวาร์ปที่ยังไม่ปลดล็อก\n• หีบทอง-หยก : ร้านค้าเขตปลอดภัย\n• ดาบอำพัน : ช่างตีเหล็ก (ตีบวก)\n• เครื่องหมาย ! / ? : NPC รับและส่งภารกิจ\n• เพชรม่วง-ทองกะพริบ : อีเวนต์ตกปลาลึกลับลุงไค\n• เปลวไฟส้ม : แคมป์มอนสเตอร์\n• มงกุฎแดง : ลานบอสโลก\n• หมุดเขียวมิ้นต์ : หมุดนำทางที่คุณปักไว้"));
    }

    private void SetChildText(string path, string value)
    {
        var tr = transform.Find(path);
        if (tr == null) return;
        var t = tr.GetComponent<Text>();
        if (t != null) t.text = value;
    }

    private void OnDisable()
    {
        _isDraggingMap = false;
        _dragMovedEnough = false;
    }

    private void Update()
    {
        var map = MapManager.Instance;
        if (map == null || _mapViewRect == null) return;

        if (_mapView != null && _mapView.texture != map.MapTexture)
            _mapView.texture = map.MapTexture;

        // อัปเดตข้อความ Zoom (Zero-GC Dirty Check)
        if (_zoomLabel != null)
        {
            float displayZoom = 1f / Mathf.Max(0.1f, map.WorldMapZoom);
            int zoomHundredths = Mathf.RoundToInt(displayZoom * 100f);
            int radiusInt = Mathf.RoundToInt(map.CurrentRadius);
            if (zoomHundredths != _lastZoomHundredths || radiusInt != _lastRadiusInt)
            {
                _lastZoomHundredths = zoomHundredths;
                _lastRadiusInt = radiusInt;
                _zoomLabel.text = GameLocalization.Tf(
                    "Zoom: {0:0.00}x   •   View Radius: {1}m",
                    "ซูม: {0:0.00}x   •   รัศมีมองเห็น: {1} ม.",
                    zoomHundredths * 0.01f, radiusInt);
            }
        }

        // อัปเดตแถบ Waypoint (Zero-GC Dirty Check)
        bool hasWp = map.HasActiveWaypoint;
        if (hasWp)
        {
            float dist = map.GetLocalPlayerDistanceToWaypoint();
            int distTenths = Mathf.RoundToInt(dist * 10f);
            int wpX = Mathf.RoundToInt(map.ActiveWaypointPosition.x);
            int wpZ = Mathf.RoundToInt(map.ActiveWaypointPosition.z);

            if (!_wpUiInit || !_lastHasWp || wpX != _lastWpX || wpZ != _lastWpZ || distTenths != _lastWpDistTenths)
            {
                _lastWpX = wpX;
                _lastWpZ = wpZ;
                _lastWpDistTenths = distTenths;
                if (_waypointStatusText != null)
                {
                    _waypointStatusText.text = GameLocalization.Tf(
                        "Active Waypoint: ({0}, {1})  •  {2:0.0}m away   (Right-Click to Clear)",
                        "หมุดนำทางปัจจุบัน: ({0}, {1})  •  ห่าง {2:0.0} ม.   (คลิกขวาเพื่อล้าง)",
                        wpX, wpZ, distTenths * 0.1f);
                    _waypointStatusText.color = GrimoireTheme.InkEmerald;
                }
            }
            if (!_wpUiInit || !_lastHasWp)
            {
                if (_clearPinBtn != null) _clearPinBtn.interactable = true;
            }
            _wpUiInit = true;
            _lastHasWp = true;
        }
        else if (!_wpUiInit || _lastHasWp)
        {
            _wpUiInit = true;
            _lastHasWp = false;
            _lastWpDistTenths = -1;
            if (_waypointStatusText != null)
            {
                _waypointStatusText.text = GameLocalization.T(
                    "Left-Click: Pin Waypoint or Warp Waystone  •  Drag: Pan  •  Scroll: Zoom  •  Right-Click: Clear Pin",
                    "คลิกซ้าย: ปักหมุดหรือวาร์ปแท่นเทเลพอร์ต  •  ลาก: เลื่อนแผนที่  •  ลูกกลิ้ง: ซูม  •  คลิกขวา: ลบหมุด");
                _waypointStatusText.color = GrimoireTheme.InkPrimary;
            }
            if (_clearPinBtn != null) _clearPinBtn.interactable = false;
        }

        RefreshZonesAndMarkers(map);
    }

    // ------------------------------------------------------------------ Interactive Pan / Zoom / Pin / Waystone Warp

    public void OnMapScroll(PointerEventData eventData)
    {
        var map = MapManager.Instance;
        if (map == null) return;
        float delta = -Mathf.Sign(eventData.scrollDelta.y) * 0.14f;
        map.AdjustWorldMapZoom(delta);
    }

    public void OnMapBeginDrag(PointerEventData eventData)
    {
        if (eventData.button != PointerEventData.InputButton.Left) return;
        _isDraggingMap = true;
        _dragMovedEnough = false;
        _lastDragScreenPos = eventData.position;
    }

    public void OnMapDrag(PointerEventData eventData)
    {
        var map = MapManager.Instance;
        if (!_isDraggingMap || map == null || _mapViewRect == null) return;

        Vector2 screenDelta = eventData.position - _lastDragScreenPos;
        _lastDragScreenPos = eventData.position;
        if (screenDelta.sqrMagnitude > 2f) _dragMovedEnough = true;

        float canvasScale = (_mapView != null && _mapView.canvas != null && _mapView.canvas.scaleFactor > 0.01f) ? _mapView.canvas.scaleFactor : 1f;
        Vector2 localDelta = screenDelta / canvasScale;
        float halfW = Mathf.Max(1f, _mapViewRect.rect.width * 0.5f);
        float halfH = Mathf.Max(1f, _mapViewRect.rect.height * 0.5f);
        float scaleX = halfW / Mathf.Max(1f, map.CurrentRadius);
        float scaleY = halfH / Mathf.Max(1f, map.CurrentRadius);
        Vector2 worldDelta = new Vector2(-localDelta.x / scaleX, -localDelta.y / scaleY);
        map.PanWorldMap(worldDelta);
    }

    public void OnMapEndDrag()
    {
        _isDraggingMap = false;
    }

    public void OnMapClick(PointerEventData eventData)
    {
        var map = MapManager.Instance;
        if (map == null || _mapViewRect == null) return;

        if (_dragMovedEnough)
        {
            _dragMovedEnough = false;
            return;
        }

        if (eventData.button == PointerEventData.InputButton.Right)
        {
            map.ClearWaypoint();
            return;
        }

        if (eventData.button == PointerEventData.InputButton.Left)
        {
            if (RectTransformUtility.ScreenPointToLocalPointInRectangle(_mapViewRect, eventData.position, eventData.pressEventCamera, out Vector2 localPt))
            {
                float halfW = Mathf.Max(1f, _mapViewRect.rect.width * 0.5f);
                float halfH = Mathf.Max(1f, _mapViewRect.rect.height * 0.5f);
                float radius = Mathf.Max(1f, map.CurrentRadius);
                float scaleX = halfW / radius;
                float scaleY = halfH / radius;

                // แปลงตำแหน่งคลิกจริงแยกแกน X/Y ให้ตรงกับพื้นผิว RawImage (686x504) 100%
                Vector3 clickedWorld = new Vector3(
                    map.Focus.x + (localPt.x / scaleX),
                    0f,
                    map.Focus.z + (localPt.y / scaleY));

                float hitRadius = Mathf.Clamp(22f / Mathf.Min(scaleX, scaleY), 3.0f, 36f);
                TeleportWaystone hitWaystone = TeleportWaystone.FindNearestToWorldPoint(clickedWorld, hitRadius);
                if (hitWaystone != null)
                {
                    if (hitWaystone.IsUnlocked)
                    {
                        TeleportWaystone.TryFastTravelTo(hitWaystone, out _);
                    }
                    else
                    {
                        map.SetWaypoint(hitWaystone.transform.position);
                        PlayerStatusHud.Instance?.ShowToast(
                            $"Waystone '{hitWaystone.DisplayName}' is locked — Waypoint pinned! Walk there and press [E] to attune.",
                            new Color(1f, 0.82f, 0.30f),
                            3.0f);
                    }
                    return;
                }

                map.SetWaypoint(clickedWorld);
            }
        }
    }

    // ------------------------------------------------------------------ Zone Overlays & Pooled Markers

    private void RefreshZonesAndMarkers(MapManager map)
    {
        map.CollectMarkers(_markers);

        float halfW = _mapViewRect.rect.width * 0.5f;
        float halfH = _mapViewRect.rect.height * 0.5f;
        float radius = Mathf.Max(1f, map.CurrentRadius);
        float scaleX = halfW / radius;
        float scaleY = halfH / radius;
        Vector3 focus = map.Focus;
        float limitX = halfW - 14f;
        float limitY = halfH - 14f;

        _placedLabelRects.Clear();
        UpdateZoneOverlays(focus, scaleX, scaleY);

        int used = 0;
        for (int i = 0; i < _markers.Count; i++)
        {
            var m = _markers[i];
            float x = (m.position.x - focus.x) * scaleX;
            float y = (m.position.z - focus.z) * scaleY;

            bool outside = Mathf.Abs(x) > limitX || Mathf.Abs(y) > limitY;
            if (outside)
            {
                if (m.kind == MarkerKind.Enemy || m.kind == MarkerKind.Loot) continue;
                x = Mathf.Clamp(x, -limitX, limitX);
                y = Mathf.Clamp(y, -limitY, limitY);
            }

            var widget = GetMarkerWidget(used++);
            StyleMarker(widget, m);
            widget.rect.anchoredPosition = new Vector2(x, y);

            if (widget.label.gameObject.activeSelf)
            {
                var lrt = widget.label.rectTransform;
                Vector2 center = new Vector2(x, y) + lrt.anchoredPosition;
                Rect candidate = new Rect(center.x - 58f, center.y - 10f, 116f, 20f);
                if (OverlapsAnyLabel(candidate))
                {
                    Vector2 nudgedPos = lrt.anchoredPosition + new Vector2(0f, 22f);
                    Rect nudgedRect = new Rect((new Vector2(x, y) + nudgedPos).x - 58f, (new Vector2(x, y) + nudgedPos).y - 10f, 116f, 20f);
                    if (!OverlapsAnyLabel(nudgedRect))
                    {
                        lrt.anchoredPosition = nudgedPos;
                        _placedLabelRects.Add(nudgedRect);
                    }
                    else if (m.kind != MarkerKind.LocalPlayer && m.kind != MarkerKind.Boss && m.kind != MarkerKind.Waypoint && m.kind != MarkerKind.MysticFishingEvent)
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

        for (int i = used; i < _markerPool.Count; i++)
        {
            if (_markerPool[i].root.activeSelf) _markerPool[i].root.SetActive(false);
        }
    }

    private void UpdateZoneOverlays(Vector3 focus, float scaleX, float scaleY)
    {
        if (_zoneOverlayContainer == null) return;
        int idx = 0;

        if (SafeZone.Instance != null)
            PlaceZoneOverlay(idx++, SafeZone.Instance.Center, SafeZone.Instance.Radius + 2f, focus, scaleX, scaleY, new Color(0.14f, 0.90f, 0.64f, 0.18f));

        if (SandboxWorldSpawner.Instance != null)
        {
            var camps = SandboxWorldSpawner.Instance.Camps;
            for (int i = 0; i < camps.Count; i++)
            {
                var c = camps[i];
                Color col = c.MaxLevel <= 10
                    ? new Color(0.98f, 0.64f, 0.18f, 0.15f)
                    : new Color(0.95f, 0.30f, 0.22f, 0.16f);
                PlaceZoneOverlay(idx++, c.Center, Mathf.Max(14f, c.CampAreaRadius), focus, scaleX, scaleY, col);
            }

            PlaceZoneOverlay(idx++, SandboxWorldSpawner.Instance.BossArenaCenter, SandboxWorldSpawner.Instance.BossArenaProximityRadius, focus, scaleX, scaleY, new Color(0.92f, 0.14f, 0.18f, 0.20f));
        }

        for (int i = 0; i < MonsterSpawnZone.All.Count; i++)
        {
            var z = MonsterSpawnZone.All[i];
            if (z == null || !z.isActiveAndEnabled || !z.ShowOnWorldMap) continue;
            Color col = z.IsBossZone
                ? new Color(0.92f, 0.14f, 0.18f, 0.20f)
                : (z.ZoneMaxLevel <= 10
                    ? new Color(0.98f, 0.64f, 0.18f, 0.15f)
                    : new Color(0.95f, 0.30f, 0.22f, 0.16f));
            PlaceZoneOverlay(idx++, z.transform.position, Mathf.Max(11f, z.TerritoryRadius), focus, scaleX, scaleY, col);
        }

        if (FishingEnvironment.Instance != null && FishingEnvironment.Instance.HasActiveMysticEvent)
        {
            float pulseAlpha = 0.22f + 0.14f * Mathf.Sin(Time.unscaledTime * 5.2f);
            PlaceZoneOverlay(idx++, FishingEnvironment.Instance.MysticEventPos, 18f, focus, scaleX, scaleY, new Color(0.76f, 0.36f, 1.00f, pulseAlpha));
        }

        for (int i = idx; i < _zoneOverlayPool.Count; i++)
        {
            if (_zoneOverlayPool[i].gameObject.activeSelf) _zoneOverlayPool[i].gameObject.SetActive(false);
        }
    }

    private void PlaceZoneOverlay(int index, Vector3 worldPos, float worldRadius, Vector3 focus, float scaleX, float scaleY, Color color)
    {
        while (_zoneOverlayPool.Count <= index)
        {
            var img = MakeImage(_zoneOverlayContainer, $"AtlasZone_{_zoneOverlayPool.Count}", color);
            img.sprite = HudIcons.GetSprite("circle");
            img.raycastTarget = false;
            var rt = img.rectTransform;
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
            _zoneOverlayPool.Add(img);
        }

        var overlay = _zoneOverlayPool[index];
        overlay.color = color;
        float x = (worldPos.x - focus.x) * scaleX;
        float y = (worldPos.z - focus.z) * scaleY;
        float diamX = Mathf.Max(20f, worldRadius * 2f * scaleX);
        float diamY = Mathf.Max(20f, worldRadius * 2f * scaleY);
        overlay.rectTransform.anchoredPosition = new Vector2(x, y);
        overlay.rectTransform.sizeDelta = new Vector2(diamX, diamY);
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

    private MarkerWidget GetMarkerWidget(int index)
    {
        while (_markerPool.Count <= index)
        {
            var go = new GameObject("AtlasMarker" + _markerPool.Count, typeof(RectTransform));
            go.transform.SetParent(_mapViewRect, false);
            var rt = (RectTransform)go.transform;
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);

            var img = MakeImage(go.transform, "Icon", Color.white);
            img.raycastTarget = false;
            var irt = img.rectTransform;
            irt.anchorMin = irt.anchorMax = irt.pivot = new Vector2(0.5f, 0.5f);
            irt.anchoredPosition = Vector2.zero;

            var lblGo = new GameObject("Label", typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
            lblGo.transform.SetParent(go.transform, false);
            var lrt = (RectTransform)lblGo.transform;
            lrt.anchorMin = lrt.anchorMax = lrt.pivot = new Vector2(0.5f, 0.5f);
            lrt.anchoredPosition = new Vector2(0f, -16f);
            lrt.sizeDelta = new Vector2(180f, 22f);
            var lbl = lblGo.GetComponent<Text>();
            lbl.font = _font;
            lbl.fontSize = 12;
            lbl.fontStyle = FontStyle.Bold;
            lbl.alignment = TextAnchor.UpperCenter;
            lbl.horizontalOverflow = HorizontalWrapMode.Overflow;
            lbl.raycastTarget = false;
            UITheme.AddOutline(lblGo, new Color(0.05f, 0.03f, 0.02f, 0.92f), 1f);

            _markerPool.Add(new MarkerWidget { root = go, rect = rt, icon = img, label = lbl });
        }

        var w = _markerPool[index];
        if (!w.root.activeSelf) w.root.SetActive(true);
        return w;
    }

    private static void StyleMarker(MarkerWidget w, MapMarker m)
    {
        var irt = w.icon.rectTransform;
        var lrt = w.label.rectTransform;
        irt.localRotation = Quaternion.identity;
        lrt.anchoredPosition = new Vector2(0f, -16f);
        bool showLabel = true;

        switch (m.kind)
        {
            case MarkerKind.LocalPlayer:
                w.icon.sprite = HudIcons.GetSprite("player_arrow");
                w.icon.color = Color.white;
                irt.sizeDelta = new Vector2(21f, 21f);
                if (PlayerCombat.Local != null)
                    irt.localRotation = Quaternion.Euler(0f, 0f, -PlayerCombat.Local.transform.eulerAngles.y);
                w.label.color = Color.white;
                lrt.anchoredPosition = new Vector2(24f, 6f);
                break;

            case MarkerKind.RemotePlayer:
                w.icon.sprite = HudIcons.GetSprite("circle");
                w.icon.color = new Color(0.25f, 0.92f, 1f);
                irt.sizeDelta = new Vector2(13f, 13f);
                w.label.color = new Color(0.55f, 0.95f, 1f);
                break;

            case MarkerKind.DownedAlly:
            {
                float pulse = 0.55f + 0.45f * Mathf.Sin(Time.unscaledTime * 8.5f);
                Sprite heartSp = GrimoireTheme.GetIconHeart();
                w.icon.sprite = heartSp != null ? heartSp : HudIcons.GetSprite("diamond");
                w.icon.color = Color.Lerp(new Color(1f, 0.18f, 0.18f, 1f), new Color(1f, 0.86f, 0.30f, 1f), pulse);
                float sz = 23f * (0.95f + pulse * 0.16f);
                irt.sizeDelta = new Vector2(sz, sz);
                w.label.color = new Color(1f, 0.36f, 0.26f, 1f);
                lrt.anchoredPosition = new Vector2(0f, -18f);
                break;
            }

            case MarkerKind.Boss:
            {
                Sprite pin = GrimoireTheme.GetPinBoss();
                w.icon.sprite = pin != null ? pin : HudIcons.GetSprite("boss");
                w.icon.color = pin != null ? Color.white : new Color(1f, 0.35f, 0.18f);
                irt.sizeDelta = pin != null ? new Vector2(28f, 40f) : new Vector2(26f, 26f);
                w.label.color = new Color(1f, 0.78f, 0.30f);
                lrt.anchoredPosition = new Vector2(0f, -24f);
                break;
            }

            case MarkerKind.EnemyCamp:
            {
                Sprite pin = GrimoireTheme.GetPinCamp();
                w.icon.sprite = pin != null ? pin : HudIcons.GetSprite("camp");
                w.icon.color = pin != null ? Color.white : new Color(1f, 0.58f, 0.15f, 0.95f);
                irt.sizeDelta = pin != null ? new Vector2(23f, 33f) : new Vector2(20f, 20f);
                w.label.color = new Color(1f, 0.82f, 0.44f);
                lrt.anchoredPosition = new Vector2(0f, -20f);
                break;
            }

            case MarkerKind.LootChest:
            {
                Sprite pin = GrimoireTheme.GetPinChest();
                w.icon.sprite = pin != null ? pin : HudIcons.GetSprite("chest");
                w.icon.color = pin != null ? Color.white : UITheme.BrushedGoldBright;
                irt.sizeDelta = pin != null ? new Vector2(22f, 31f) : new Vector2(18f, 18f);
                w.label.color = UITheme.BrushedGoldBright;
                lrt.anchoredPosition = new Vector2(0f, 24f);
                break;
            }

            case MarkerKind.SafeZone:
                w.icon.sprite = HudIcons.GetSprite("shield");
                w.icon.color = UITheme.JadeAccent;
                irt.sizeDelta = new Vector2(24f, 24f);
                w.label.color = UITheme.JadeAccent;
                lrt.anchoredPosition = new Vector2(0f, 26f);
                break;

            case MarkerKind.NpcMerchant:
                w.icon.sprite = HudIcons.GetSprite("chest");
                w.icon.color = new Color(0.28f, 0.98f, 0.72f, 1f);
                irt.sizeDelta = new Vector2(18f, 18f);
                w.label.color = new Color(0.36f, 1.00f, 0.78f, 1f);
                lrt.anchoredPosition = new Vector2(0f, -17f);
                break;

            case MarkerKind.NpcBlacksmith:
                w.icon.sprite = HudIcons.GetSprite("sword");
                w.icon.color = new Color(1.00f, 0.68f, 0.22f, 1f);
                irt.sizeDelta = new Vector2(18f, 18f);
                w.label.color = new Color(1.00f, 0.76f, 0.34f, 1f);
                lrt.anchoredPosition = new Vector2(0f, -17f);
                break;

            case MarkerKind.NpcAngler:
                w.icon.sprite = HudIcons.GetSprite("diamond");
                w.icon.color = new Color(0.24f, 0.90f, 0.98f, 1f);
                irt.sizeDelta = new Vector2(19f, 19f);
                w.label.color = new Color(0.42f, 0.95f, 1.00f, 1f);
                lrt.anchoredPosition = new Vector2(0f, -17f);
                break;

            case MarkerKind.MysticFishingEvent:
            {
                float pulse = 0.55f + 0.45f * Mathf.Sin(Time.unscaledTime * 6.5f);
                w.icon.sprite = HudIcons.GetSprite("diamond");
                w.icon.color = Color.Lerp(new Color(0.76f, 0.34f, 1.00f, 1f), new Color(1.00f, 0.86f, 0.28f, 1f), pulse);
                float sz = 25f * (0.94f + pulse * 0.18f);
                irt.sizeDelta = new Vector2(sz, sz);
                w.label.color = new Color(0.96f, 0.82f, 1.00f, 1f);
                lrt.anchoredPosition = new Vector2(0f, 24f);
                break;
            }

            case MarkerKind.NpcQuestAvailable:
            {
                Sprite pin = GrimoireTheme.GetPinQuest();
                w.icon.sprite = pin != null ? pin : HudIcons.GetSprite("diamond");
                w.icon.color = pin != null ? Color.white : GrimoireTheme.BrassGoldBright;
                irt.sizeDelta = pin != null ? new Vector2(24f, 34f) : new Vector2(18f, 18f);
                w.label.color = GrimoireTheme.BrassGoldBright;
                lrt.anchoredPosition = new Vector2(0f, -21f);
                break;
            }

            case MarkerKind.NpcQuestTurnIn:
            {
                Sprite pin = GrimoireTheme.GetPinTurnIn();
                w.icon.sprite = pin != null ? pin : HudIcons.GetSprite("diamond");
                w.icon.color = pin != null ? Color.white : new Color(0.32f, 0.98f, 0.68f, 1f);
                irt.sizeDelta = pin != null ? new Vector2(26f, 37f) : new Vector2(20f, 20f);
                w.label.color = new Color(0.42f, 1f, 0.72f, 1f);
                lrt.anchoredPosition = new Vector2(0f, -23f);
                break;
            }

            case MarkerKind.WaystoneUnlocked:
                w.icon.sprite = HudIcons.GetSprite("diamond");
                w.icon.color = new Color(0.24f, 0.98f, 0.80f, 1f);
                irt.sizeDelta = new Vector2(22f, 22f);
                w.label.color = new Color(0.38f, 1.00f, 0.84f, 1f);
                lrt.anchoredPosition = new Vector2(0f, 22f);
                break;

            case MarkerKind.WaystoneLocked:
                w.icon.sprite = HudIcons.GetSprite("diamond");
                w.icon.color = new Color(0.62f, 0.68f, 0.78f, 0.88f);
                irt.sizeDelta = new Vector2(17f, 17f);
                w.label.color = new Color(0.80f, 0.84f, 0.90f, 0.95f);
                lrt.anchoredPosition = new Vector2(0f, 20f);
                break;

            case MarkerKind.Waypoint:
            {
                Sprite pin = GrimoireTheme.GetPinWaypoint();
                w.icon.sprite = pin != null ? pin : HudIcons.GetSprite("waypoint");
                w.icon.color = pin != null ? Color.white : new Color(0.20f, 1.0f, 0.68f);
                irt.sizeDelta = pin != null ? new Vector2(28f, 38f) : new Vector2(24f, 24f);
                w.label.color = new Color(0.35f, 1.0f, 0.75f);
                lrt.anchoredPosition = new Vector2(0f, 26f);
                break;
            }

            case MarkerKind.Enemy:
                w.icon.sprite = HudIcons.GetSprite("circle");
                w.icon.color = new Color(0.95f, 0.26f, 0.22f, 0.9f);
                irt.sizeDelta = new Vector2(10f, 10f);
                showLabel = false;
                break;

            case MarkerKind.Loot:
                w.icon.sprite = HudIcons.GetSprite("diamond");
                w.icon.color = UITheme.BrushedGoldBright;
                irt.sizeDelta = new Vector2(12f, 12f);
                showLabel = false;
                break;
        }

        bool hasText = showLabel && !string.IsNullOrEmpty(m.label);
        if (w.label.gameObject.activeSelf != hasText) w.label.gameObject.SetActive(hasText);
        if (hasText) w.label.text = m.label;
    }

    // ------------------------------------------------------------------ Helpers

    private void MakeCompassBadge(Transform parent, string dir, Vector2 anchor, Vector2 offset)
    {
        var bg = MakeImage(parent, "Compass_" + dir, new Color(0.18f, 0.12f, 0.08f, 0.88f));
        bg.raycastTarget = false;
        var rt = bg.rectTransform;
        rt.anchorMin = rt.anchorMax = rt.pivot = anchor;
        rt.anchoredPosition = offset;
        rt.sizeDelta = new Vector2(24f, 22f);

        var go = new GameObject("Txt", typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
        go.transform.SetParent(bg.transform, false);
        FillWithPadding((RectTransform)go.transform, 0f);
        var t = go.GetComponent<Text>();
        t.font = _font;
        t.fontSize = 12;
        t.fontStyle = FontStyle.Bold;
        t.alignment = TextAnchor.MiddleCenter;
        t.color = dir == "N" ? GrimoireTheme.BrassGoldBright : GrimoireTheme.ParchmentLight;
        t.text = dir;
        t.raycastTarget = false;
    }

    private static void FillWithPadding(RectTransform rt, float pad)
    {
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = new Vector2(pad, pad);
        rt.offsetMax = new Vector2(-pad, -pad);
    }

    private static void Place(RectTransform rt, float x, float y, float w, float h)
    {
        rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0f, 1f);
        rt.anchoredPosition = new Vector2(x, -y);
        rt.sizeDelta = new Vector2(w, h);
    }

    private static Image MakeImage(Transform parent, string name, Color color)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        go.transform.SetParent(parent, false);
        var img = go.GetComponent<Image>();
        img.color = color;
        return img;
    }

    private static void MakeParchmentDivider(Transform parent, float x, float y, float w)
    {
        var div = MakeImage(parent, "Divider", Color.white);
        Sprite goldDiv = GrimoireTheme.GetDividerGoldSprite();
        div.sprite = goldDiv != null ? goldDiv : GrimoireTheme.GetParchmentDividerSprite();
        div.raycastTarget = false;
        Place(div.rectTransform, x, goldDiv != null ? y - 6f : y, w, goldDiv != null ? 16f : 3f);
    }

    private Text MakeLabel(Transform parent, string name, string text, int size, FontStyle style, TextAnchor anchor,
        Color color, float x, float y, float w, float h)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
        go.transform.SetParent(parent, false);
        Place((RectTransform)go.transform, x, y, w, h);
        var t = go.GetComponent<Text>();
        t.font = _font;
        t.fontSize = size;
        t.fontStyle = style;
        t.alignment = anchor;
        t.color = color;
        t.text = text;
        t.raycastTarget = false;
        t.horizontalOverflow = HorizontalWrapMode.Wrap;
        t.verticalOverflow = VerticalWrapMode.Truncate;
        return t;
    }

    private Button MakeWoodButton(Transform parent, string name, string label, float x, float y, float w, float h,
        UnityEngine.Events.UnityAction onClick)
    {
        var img = MakeImage(parent, name, Color.white);
        Place(img.rectTransform, x, y, w, h);

        var btn = img.gameObject.AddComponent<Button>();
        GrimoireTheme.ApplySpriteSwapWoodButton(btn, img);
        btn.onClick.AddListener(() =>
        {
            GameAudioManager.Play(GameSfxCue.UiClick);
            onClick?.Invoke();
        });

        var txt = MakeLabel(img.transform, "Text", label, 12, FontStyle.Bold, TextAnchor.MiddleCenter,
            GrimoireTheme.WaxSealText, 4f, 2f, w - 8f, h - 4f);
        UITheme.AddShadow(txt.gameObject, 1f);
        return btn;
    }

    private class AtlasMapInteractionRelay : MonoBehaviour,
        IPointerClickHandler, IScrollHandler, IBeginDragHandler, IDragHandler, IEndDragHandler
    {
        public GrimoireWorldMapView owner;
        public void OnPointerClick(PointerEventData eventData) => owner?.OnMapClick(eventData);
        public void OnScroll(PointerEventData eventData) => owner?.OnMapScroll(eventData);
        public void OnBeginDrag(PointerEventData eventData) => owner?.OnMapBeginDrag(eventData);
        public void OnDrag(PointerEventData eventData) => owner?.OnMapDrag(eventData);
        public void OnEndDrag(PointerEventData eventData) => owner?.OnMapEndDrag();
    }
}
