using System;
using System.Collections.Generic;
using System.Reflection;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

/// <summary>
/// ตัวเชื่อมข้อมูลระหว่าง Prefab HUD (Minimap มุมซ้ายบน + Player Status มุมขวาบน + Hotbar 1-7 ล่างกลาง)
/// กับระบบหลังบ้าน PlayerCombat, InventoryManager และ MapManager โดยไม่แก้ไขไฟล์ [Networked]
/// </summary>
public class GameHUDBinder : MonoBehaviour
{
    [Serializable]
    public class HotbarSlotView
    {
        public Button button;
        public Image borderImage;
        public Image backgroundImage;
        public Image iconImage;
        public TMP_Text keyText;
        public TMP_Text qtyText;
    }

    [Header("Legacy UI Handling")]
    [Tooltip("ซ่อน HotbarUI ที่โค้ดเดิมสร้างตอนรันเกม เพื่อไม่ให้ซ้อนกับ Hotbar Prefab ใหม่")]
    [SerializeField] private bool hideLegacyHotbar = true;
    [Tooltip("ซ่อนแผนที่มุมซ้ายบนของ MinimapUI เดิมตอนเดินปกติ (และเปิดคืนอัตโนมัติเมื่อกด [M] เปิด World Map)")]
    [SerializeField] private bool hideLegacyMinimap = true;

    [Header("Minimap HUD (มุมซ้ายบน)")]
    [SerializeField] private GameObject minimapPanelRoot;
    [SerializeField] private RawImage minimapRawImage;
    [SerializeField] private RectTransform minimapMarkerContainer;
    [SerializeField] private Button worldMapButton;
    [SerializeField] private GameObject waypointBanner;
    [SerializeField] private TMP_Text waypointDistanceText;

    [Header("Player Status HUD (มุมขวาบน)")]
    [SerializeField] private Image portraitImage;
    [SerializeField] private TMP_Text playerNameText;
    [SerializeField] private TMP_Text levelText;
    [SerializeField] private Image hpFillImage;
    [SerializeField] private TMP_Text hpValueText;
    [SerializeField] private Image staFillImage;
    [SerializeField] private TMP_Text staValueText;
    [SerializeField] private Image expFillImage;
    [SerializeField] private TMP_Text expValueText;
    [SerializeField] private TMP_Text goldText;
    [SerializeField] private GameObject statPointsBanner;
    [SerializeField] private TMP_Text statPointsText;
    [SerializeField] private GameObject safeZonePill;
    [SerializeField] private TMP_Text safeZonePillText;
    [SerializeField] private GameObject safeZoneBanner;
    [SerializeField] private TMP_Text safeZoneBannerText;

    [Header("Hotbar (ล่างกลาง: ช่อง 1 อาวุธ + ช่อง 2-7 ไอเทม)")]
    [SerializeField] private Image weaponBorderImage;
    [SerializeField] private Image weaponIconImage;
    [SerializeField] private TMP_Text weaponStatusText;
    [SerializeField] private HotbarSlotView[] itemSlots = new HotbarSlotView[InventoryManager.HotbarCapacity];

    private static readonly Color ColBorderIdle = new Color32(158, 126, 56, 255);
    private static readonly Color ColSlotEmpty = new Color32(20, 24, 32, 240);
    private static readonly Color ColSlotFilled = new Color32(28, 34, 46, 250);
    private static readonly Color ColSafeGreen = new Color32(110, 231, 183, 255);
    private static readonly Color ColCombatAmber = new Color32(245, 196, 82, 255);

    private PlayerCombat _combat;
    private InventoryManager _inv;
    private bool _legacyHotbarHidden;
    private Canvas _legacyMinimapCanvas;

    // Cache สำหรับวาดหมุดบน Minimap (ไม่สร้าง/ลบ Object ทุกเฟรม)
    private readonly List<MapMarker> _markerBuffer = new List<MapMarker>(64);
    private readonly List<Image> _markerDotPool = new List<Image>(64);
    private float _nextMinimapRefresh;

    // Cache reflection สำหรับฟิลด์เสริมบน PlayerCombat
    private bool _reflectionReady;
    private MemberInfo _staminaMember;
    private MemberInfo _safeZoneMember;
    private MemberInfo _playerNameMember;
    private MemberInfo _weaponDrawnMember;

    private void Awake()
    {
        SetupHotbarInteractions();
        SetupMinimapInteractions();
    }

    private void OnDestroy()
    {
        Unsubscribe();
    }

    private void Update()
    {
        if (hideLegacyHotbar && !_legacyHotbarHidden)
            TryHideLegacyHotbar();

        SyncReferences();
        RefreshCombatVitals();
        RefreshMinimap();

        if (hideLegacyHotbar)
            HandleHotbarKeyShortcuts();
    }

    private void TryHideLegacyHotbar()
    {
        var legacyHotbar = FindAnyObjectByType<HotbarUI>();
        if (legacyHotbar != null && legacyHotbar.gameObject.activeSelf)
        {
            legacyHotbar.gameObject.SetActive(false);
            _legacyHotbarHidden = true;
        }
    }

    private void SetupMinimapInteractions()
    {
        if (worldMapButton == null) return;
        worldMapButton.onClick.RemoveAllListeners();
        worldMapButton.onClick.AddListener(() =>
        {
            if (MapManager.Instance != null)
                MapManager.Instance.ToggleWorldMap();
        });
    }

    private void SyncReferences()
    {
        if (_combat != PlayerCombat.Local)
        {
            if (_combat != null) _combat.ProgressionChanged -= RefreshAll;
            _combat = PlayerCombat.Local;
            _reflectionReady = false;
            if (_combat != null)
            {
                CacheCombatMembers(_combat.GetType());
                _combat.ProgressionChanged += RefreshAll;
                RefreshAll();
            }
        }

        if (_inv != InventoryManager.Local)
        {
            if (_inv != null) _inv.Changed -= RefreshHotbar;
            _inv = InventoryManager.Local;
            if (_inv != null)
            {
                _inv.Changed += RefreshHotbar;
                RefreshHotbar();
            }
        }
    }

    private void Unsubscribe()
    {
        if (_combat != null) _combat.ProgressionChanged -= RefreshAll;
        if (_inv != null) _inv.Changed -= RefreshHotbar;
    }

    private void SetupHotbarInteractions()
    {
        if (itemSlots == null) return;
        for (int i = 0; i < itemSlots.Length; i++)
        {
            var slotView = itemSlots[i];
            if (slotView == null || slotView.button == null) continue;

            int capturedIdx = i;
            slotView.button.onClick.RemoveAllListeners();
            slotView.button.onClick.AddListener(() => UseSlot(capturedIdx));

            var relay = slotView.button.gameObject.GetComponent<HotbarSlotRelay>();
            if (relay == null) relay = slotView.button.gameObject.AddComponent<HotbarSlotRelay>();
            relay.owner = this;
            relay.hotbarIndex = capturedIdx;
        }
    }

    private void HandleHotbarKeyShortcuts()
    {
        if (_inv == null || GameplayInput.IsBlocked) return;
        var kb = Keyboard.current;
        if (kb == null) return;

        if (kb.digit2Key.wasPressedThisFrame) UseSlot(0);
        else if (kb.digit3Key.wasPressedThisFrame) UseSlot(1);
        else if (kb.digit4Key.wasPressedThisFrame) UseSlot(2);
        else if (kb.digit5Key.wasPressedThisFrame) UseSlot(3);
        else if (kb.digit6Key.wasPressedThisFrame) UseSlot(4);
        else if (kb.digit7Key.wasPressedThisFrame) UseSlot(5);
    }

    private void UseSlot(int hotbarIndex)
    {
        if (_inv == null) return;
        _inv.UseHotbarSlot(hotbarIndex);
    }

    internal void OnHotbarDrop(int hotbarIndex)
    {
        if (_inv == null || InventoryUI.Instance == null) return;
        int dragInvSlot = InventoryUI.Instance.ActiveDragInventorySlotIndex;
        if (dragInvSlot >= 0)
            _inv.AssignHotbarSlot(hotbarIndex, dragInvSlot);
    }

    internal void OnHotbarRightClick(int hotbarIndex)
    {
        if (_inv == null) return;
        _inv.ClearHotbarSlot(hotbarIndex);
    }

    // ------------------------------------------------------------------ อัปเดต Minimap มุมซ้ายบน

    private void RefreshMinimap()
    {
        var map = MapManager.Instance;
        if (map == null) return;

        bool worldOpen = map.IsWorldMapOpen;
        SyncLegacyMinimapVisibility(worldOpen);

        if (minimapPanelRoot != null && minimapPanelRoot.activeSelf == worldOpen)
            minimapPanelRoot.SetActive(!worldOpen);

        if (worldOpen) return;

        // ผูก RenderTexture จริงจาก MapManager ลง RawImage
        if (minimapRawImage != null && map.MapTexture != null)
        {
            if (minimapRawImage.texture != map.MapTexture)
                minimapRawImage.texture = map.MapTexture;
            if (minimapRawImage.color != Color.white)
                minimapRawImage.color = Color.white;
        }

        // แสดงระยะ Waypoint หากมีการปักหมุด
        if (waypointBanner != null)
        {
            bool hasWp = map.HasActiveWaypoint;
            if (waypointBanner.activeSelf != hasWp)
                waypointBanner.SetActive(hasWp);
            if (hasWp && waypointDistanceText != null)
                waypointDistanceText.text = $"Waypoint: {map.GetLocalPlayerDistanceToWaypoint():0} m";
        }

        if (Time.unscaledTime < _nextMinimapRefresh) return;
        _nextMinimapRefresh = Time.unscaledTime + 0.1f;

        RefreshMinimapMarkers(map);
    }

    private void RefreshMinimapMarkers(MapManager map)
    {
        if (minimapMarkerContainer == null) return;

        map.CollectMarkers(_markerBuffer);
        float radius = Mathf.Max(1f, map.MinimapRadius);
        Vector3 focus = map.Focus;
        Rect rect = minimapMarkerContainer.rect;
        float halfW = rect.width * 0.5f;
        float halfH = rect.height * 0.5f;

        int usedDots = 0;

        // วาดหมุดอื่นๆ ก่อน แล้วค่อยวาด LocalPlayer ทับบนสุดเพื่อให้เห็นตำแหน่งตัวเองชัดเสมอ
        for (int pass = 0; pass < 2; pass++)
        {
            for (int i = 0; i < _markerBuffer.Count; i++)
            {
                var m = _markerBuffer[i];
                bool isLocal = m.kind == MarkerKind.LocalPlayer;
                if ((pass == 0 && isLocal) || (pass == 1 && !isLocal)) continue;

                float nx = (m.position.x - focus.x) / radius;
                float nz = (m.position.z - focus.z) / radius;

                // หมุดสำคัญ (Waypoint / Boss) ยึดติดขอบแผนที่ให้เห็นทิศทาง ส่วนหมุดทั่วไปตัดทิ้งเมื่อพ้นระยะ
                bool clampToEdge = m.kind == MarkerKind.Waypoint || m.kind == MarkerKind.Boss;
                if (clampToEdge)
                {
                    nx = Mathf.Clamp(nx, -0.94f, 0.94f);
                    nz = Mathf.Clamp(nz, -0.94f, 0.94f);
                }
                else if (Mathf.Abs(nx) > 1.02f || Mathf.Abs(nz) > 1.02f)
                {
                    continue;
                }

                Image dot = GetOrCreateMarkerDot(usedDots++);
                dot.gameObject.SetActive(true);
                GetMarkerVisual(m.kind, out Color col, out float size);
                dot.color = col;
                var rt = dot.rectTransform;
                rt.sizeDelta = new Vector2(size, size);
                rt.anchoredPosition = new Vector2(nx * halfW, nz * halfH);
            }
        }

        for (int i = usedDots; i < _markerDotPool.Count; i++)
        {
            if (_markerDotPool[i].gameObject.activeSelf)
                _markerDotPool[i].gameObject.SetActive(false);
        }
    }

    private Image GetOrCreateMarkerDot(int index)
    {
        while (_markerDotPool.Count <= index)
        {
            var go = new GameObject("MapDot_" + _markerDotPool.Count, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            go.transform.SetParent(minimapMarkerContainer, false);
            var img = go.GetComponent<Image>();
            img.raycastTarget = false;
            var rt = img.rectTransform;
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
            _markerDotPool.Add(img);
        }
        return _markerDotPool[index];
    }

    private static void GetMarkerVisual(MarkerKind kind, out Color color, out float size)
    {
        switch (kind)
        {
            case MarkerKind.LocalPlayer:
                color = new Color32(255, 255, 255, 255);
                size = 9f;
                break;
            case MarkerKind.RemotePlayer:
                color = new Color32(76, 196, 255, 255);
                size = 8f;
                break;
            case MarkerKind.Boss:
                color = new Color32(215, 72, 255, 255);
                size = 11f;
                break;
            case MarkerKind.EnemyCamp:
                color = new Color32(245, 148, 56, 235);
                size = 8f;
                break;
            case MarkerKind.Enemy:
                color = new Color32(242, 74, 74, 240);
                size = 6f;
                break;
            case MarkerKind.LootChest:
                color = new Color32(245, 206, 72, 255);
                size = 8f;
                break;
            case MarkerKind.Loot:
                color = new Color32(255, 230, 128, 220);
                size = 5f;
                break;
            case MarkerKind.Waypoint:
                color = new Color32(52, 245, 170, 255);
                size = 10f;
                break;
            case MarkerKind.SafeZone:
                color = new Color32(56, 204, 140, 140);
                size = 12f;
                break;
            default:
                color = Color.white;
                size = 6f;
                break;
        }
    }

    private void SyncLegacyMinimapVisibility(bool isWorldMapOpen)
    {
        if (!hideLegacyMinimap) return;
        if (_legacyMinimapCanvas == null)
            _legacyMinimapCanvas = FindLegacyMinimapCanvas();

        if (_legacyMinimapCanvas != null && _legacyMinimapCanvas.enabled != isWorldMapOpen)
            _legacyMinimapCanvas.enabled = isWorldMapOpen;
    }

    private static Canvas FindLegacyMinimapCanvas()
    {
        var legacyUi = MinimapUI.Instance;
        if (legacyUi == null) return null;

        var childCanvas = legacyUi.GetComponentInChildren<Canvas>(true);
        if (childCanvas != null) return childCanvas;

        const BindingFlags flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        var fields = legacyUi.GetType().GetFields(flags);
        for (int i = 0; i < fields.Length; i++)
        {
            if (typeof(Canvas).IsAssignableFrom(fields[i].FieldType))
            {
                var c = fields[i].GetValue(legacyUi) as Canvas;
                if (c != null) return c;
            }
            if (typeof(GameObject).IsAssignableFrom(fields[i].FieldType))
            {
                var go = fields[i].GetValue(legacyUi) as GameObject;
                if (go != null)
                {
                    var c = go.GetComponentInParent<Canvas>(true) ?? go.GetComponentInChildren<Canvas>(true);
                    if (c != null) return c;
                }
            }
        }
        return null;
    }

    // ------------------------------------------------------------------ อัปเดต Player Status & Hotbar

    public void RefreshAll()
    {
        RefreshCombatVitals();
        RefreshHotbar();
    }

    private void RefreshCombatVitals()
    {
        if (_combat == null || !_combat.IsSpawned) return;

        if (playerNameText != null)
        {
            string pName = ReadStringMember(_combat, _playerNameMember);
            playerNameText.text = string.IsNullOrEmpty(pName) ? "Player" : pName;
        }

        if (levelText != null)
            levelText.text = _combat.IsMaxLevel ? $"Lv.{PlayerCombat.MaxLevel}" : $"Lv.{_combat.NetworkLevel}";

        int curHp = Mathf.Max(0, _combat.NetworkHealth);
        int maxHp = Mathf.Max(1, _combat.MaxHealth);
        if (hpFillImage != null) hpFillImage.fillAmount = Mathf.Clamp01(curHp / (float)maxHp);
        if (hpValueText != null) hpValueText.text = $"HP  {curHp} / {maxHp}";

        float maxSta = Mathf.Max(1f, _combat.MaxStamina);
        float curSta = _staminaMember != null ? Mathf.Clamp(ReadFloatMember(_combat, _staminaMember, maxSta), 0f, maxSta) : maxSta;
        if (staFillImage != null) staFillImage.fillAmount = Mathf.Clamp01(curSta / maxSta);
        if (staValueText != null) staValueText.text = $"STA  {curSta:0} / {maxSta:0}";

        if (_combat.IsMaxLevel)
        {
            if (expFillImage != null) expFillImage.fillAmount = 1f;
            if (expValueText != null) expValueText.text = "EXP  MAX";
        }
        else
        {
            int curExp = Mathf.Max(0, _combat.NetworkExperience);
            int nextExp = Mathf.Max(1, _combat.ExpToNextLevel);
            if (expFillImage != null) expFillImage.fillAmount = Mathf.Clamp01(curExp / (float)nextExp);
            if (expValueText != null) expValueText.text = $"EXP  {curExp} / {nextExp}";
        }

        if (goldText != null)
            goldText.text = $"{_combat.NetworkGold:N0} G";

        int unspent = _combat.NetworkUnspentStatPoints;
        if (statPointsBanner != null) statPointsBanner.SetActive(unspent > 0);
        if (statPointsText != null && unspent > 0)
            statPointsText.text = $"+{unspent} Stat Point(s) Available! Press [I] to Upgrade";

        bool inSafeZone = _safeZoneMember != null && ReadBoolMember(_combat, _safeZoneMember, false);
        bool weaponDrawn = _weaponDrawnMember != null && ReadBoolMember(_combat, _weaponDrawnMember, false);

        if (safeZonePill != null) safeZonePill.SetActive(inSafeZone);
        if (safeZoneBanner != null) safeZoneBanner.SetActive(inSafeZone);
        if (safeZonePillText != null) safeZonePillText.text = "● SAFE ZONE";
        if (safeZoneBannerText != null) safeZoneBannerText.text = "SAFE ZONE  •  Combat Disabled";

        if (weaponStatusText != null)
        {
            if (inSafeZone)
            {
                weaponStatusText.text = "SAFE";
                weaponStatusText.color = ColSafeGreen;
            }
            else
            {
                weaponStatusText.text = weaponDrawn ? "DRAWN" : "READY";
                weaponStatusText.color = weaponDrawn ? ColCombatAmber : Color.white;
            }
        }
    }

    public void RefreshHotbar()
    {
        if (_inv == null) return;

        var sword = _inv.GetEquippedItem(EquipmentSlotType.Sword);
        if (weaponIconImage != null)
        {
            weaponIconImage.sprite = sword != null
                ? HudIcons.GetForItem(sword)
                : HudIcons.GetForEquipmentSlot(EquipmentSlotType.Sword);
            weaponIconImage.color = sword != null ? ItemData.GetTierColor(sword.tier) : new Color(0.55f, 0.58f, 0.66f, 0.8f);
        }
        if (weaponBorderImage != null)
            weaponBorderImage.color = sword != null ? ItemData.GetTierColor(sword.tier) : ColBorderIdle;

        if (itemSlots == null) return;
        for (int i = 0; i < itemSlots.Length; i++)
        {
            var view = itemSlots[i];
            if (view == null) continue;

            var slot = _inv.GetHotbarBoundSlot(i);
            bool hasItem = slot != null && !slot.IsEmpty && slot.item != null;

            if (view.keyText != null) view.keyText.text = (i + 2).ToString();

            if (!hasItem)
            {
                if (view.borderImage != null) view.borderImage.color = ColBorderIdle;
                if (view.backgroundImage != null) view.backgroundImage.color = ColSlotEmpty;
                if (view.iconImage != null) view.iconImage.gameObject.SetActive(false);
                if (view.qtyText != null) view.qtyText.text = "";
                continue;
            }

            Color tierCol = ItemData.GetTierColor(slot.item.tier);
            if (view.borderImage != null) view.borderImage.color = tierCol;
            if (view.backgroundImage != null) view.backgroundImage.color = Color.Lerp(ColSlotFilled, tierCol, 0.16f);
            if (view.iconImage != null)
            {
                view.iconImage.gameObject.SetActive(true);
                view.iconImage.sprite = HudIcons.GetForItem(slot.item);
                view.iconImage.color = tierCol;
            }
            if (view.qtyText != null)
            {
                if (slot.enhancementLevel > 0)
                    view.qtyText.text = $"+{slot.enhancementLevel}";
                else
                    view.qtyText.text = slot.quantity > 1 ? $"x{slot.quantity}" : "";
            }
        }
    }

    // ------------------------------------------------------------------ Helpers

    private void CacheCombatMembers(Type t)
    {
        if (_reflectionReady) return;
        _reflectionReady = true;

        _staminaMember = FindMember(t, "CurrentStamina", "NetworkStamina", "Stamina", "stamina");
        _safeZoneMember = FindMember(t, "IsInSafeZone", "InSafeZone", "IsInComfortZone", "InComfortZone");
        _playerNameMember = FindMember(t, "PlayerName", "DisplayName", "NetworkPlayerName", "Nickname");
        _weaponDrawnMember = FindMember(t, "IsWeaponDrawn", "WeaponDrawn", "IsArmed");
    }

    private static MemberInfo FindMember(Type t, params string[] names)
    {
        const BindingFlags flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        for (int i = 0; i < names.Length; i++)
        {
            var p = t.GetProperty(names[i], flags);
            if (p != null && p.CanRead) return p;
            var f = t.GetField(names[i], flags);
            if (f != null) return f;
        }
        return null;
    }

    private static float ReadFloatMember(object target, MemberInfo member, float fallback)
    {
        if (target == null || member == null) return fallback;
        try
        {
            object val = member is PropertyInfo p ? p.GetValue(target) : ((FieldInfo)member).GetValue(target);
            return val != null ? Convert.ToSingle(val) : fallback;
        }
        catch { return fallback; }
    }

    private static bool ReadBoolMember(object target, MemberInfo member, bool fallback)
    {
        if (target == null || member == null) return fallback;
        try
        {
            object val = member is PropertyInfo p ? p.GetValue(target) : ((FieldInfo)member).GetValue(target);
            return val is bool b ? b : fallback;
        }
        catch { return fallback; }
    }

    private static string ReadStringMember(object target, MemberInfo member)
    {
        if (target == null || member == null) return null;
        try
        {
            object val = member is PropertyInfo p ? p.GetValue(target) : ((FieldInfo)member).GetValue(target);
            return val?.ToString();
        }
        catch { return null; }
    }

#if UNITY_EDITOR
    public void EditorBindReferences(
        Image portrait, TMP_Text playerName, TMP_Text level,
        Image hpFill, TMP_Text hpTxt,
        Image staFill, TMP_Text staTxt,
        Image expFill, TMP_Text expTxt,
        TMP_Text gold,
        GameObject statBanner, TMP_Text statTxt,
        GameObject safePill, TMP_Text safePillTxt,
        GameObject safeBanner, TMP_Text safeBannerTxt,
        Image wpnBorder, Image wpnIcon, TMP_Text wpnStatus,
        HotbarSlotView[] slots,
        GameObject minimapPanel, RawImage minimapRaw, RectTransform markerRoot,
        Button worldMapBtn, GameObject wpBanner, TMP_Text wpTxt)
    {
        portraitImage = portrait;
        playerNameText = playerName;
        levelText = level;
        hpFillImage = hpFill;
        hpValueText = hpTxt;
        staFillImage = staFill;
        staValueText = staTxt;
        expFillImage = expFill;
        expValueText = expTxt;
        goldText = gold;
        statPointsBanner = statBanner;
        statPointsText = statTxt;
        safeZonePill = safePill;
        safeZonePillText = safePillTxt;
        safeZoneBanner = safeBanner;
        safeZoneBannerText = safeBannerTxt;
        weaponBorderImage = wpnBorder;
        weaponIconImage = wpnIcon;
        weaponStatusText = wpnStatus;
        itemSlots = slots;

        minimapPanelRoot = minimapPanel;
        minimapRawImage = minimapRaw;
        minimapMarkerContainer = markerRoot;
        worldMapButton = worldMapBtn;
        waypointBanner = wpBanner;
        waypointDistanceText = wpTxt;
    }
#endif

    private class HotbarSlotRelay : MonoBehaviour, IDropHandler, IPointerClickHandler
    {
        public GameHUDBinder owner;
        public int hotbarIndex;

        public void OnDrop(PointerEventData eventData) => owner?.OnHotbarDrop(hotbarIndex);

        public void OnPointerClick(PointerEventData eventData)
        {
            if (eventData.button == PointerEventData.InputButton.Right)
                owner?.OnHotbarRightClick(hotbarIndex);
        }
    }
}