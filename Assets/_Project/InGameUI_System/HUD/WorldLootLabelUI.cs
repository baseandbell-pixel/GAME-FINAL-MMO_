using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// ป้ายชื่อไอเทมดรอปบนพื้นแบบ Pooled uGUI น้ำหนักเบา (World Loot Labels):
///   - แสดงชื่อ + ระดับตีบวก + จำนวน + สีตาม Tier เหนือไอเทมดรอปส่วนตัวในระยะ 14 เมตร (สูงสุด 8 ชิ้นใกล้สุด)
///   - เปิด/ปิดได้จาก Settings > Gameplay และซ่อนอัตโนมัติเมื่อเปิดหน้าต่าง Modal
/// </summary>
[DisallowMultipleComponent]
public sealed class WorldLootLabelUI : MonoBehaviour
{
    public static WorldLootLabelUI Instance { get; private set; }

    private const int PoolSize = 8;
    private const float MaxVisibleDistance = 14.5f;

    private struct LabelSlot
    {
        public GameObject root;
        public RectTransform rect;
        public Image bg;
        public Text text;
        public ItemData lastData;
        public int lastEnh;
        public int lastQty;
    }

    private struct LootEntry
    {
        public Vector3 worldPos;
        public ItemData data;
        public int enh;
        public int qty;
        public float distSqr;
    }

    private readonly LabelSlot[] _pool = new LabelSlot[PoolSize];
    private readonly List<LootEntry> _nearby = new List<LootEntry>(24);
    private RectTransform _canvasRect;
    private Font _font;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatic()
    {
        Instance = null;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Bootstrap()
    {
        if (Instance != null) return;
        var existing = FindAnyObjectByType<WorldLootLabelUI>();
        if (existing != null)
        {
            Instance = existing;
            return;
        }
        var go = new GameObject("[WorldLootLabelUI]");
        DontDestroyOnLoad(go);
        Instance = go.AddComponent<WorldLootLabelUI>();
    }

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;
        _font = UITheme.GetFont();
        BuildPool();
    }

    private void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    private void BuildPool()
    {
        var canvasGo = new GameObject("WorldLootLabelCanvas");
        canvasGo.transform.SetParent(transform, false);
        UITheme.ConfigureCanvas(canvasGo, UISortOrder.WorldHealthBar + 2, addRaycaster: false);
        _canvasRect = canvasGo.GetComponent<RectTransform>();

        for (int i = 0; i < PoolSize; i++)
        {
            var go = new GameObject($"LootLabel_{i}", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            go.transform.SetParent(canvasGo.transform, false);
            var bg = go.GetComponent<Image>();
            UITheme.ApplySlicedStyle(bg, new Color(0.08f, 0.06f, 0.05f, 0.84f));
            bg.raycastTarget = false;

            var rt = (RectTransform)go.transform;
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0f);
            rt.sizeDelta = new Vector2(210f, 24f);

            var txtGo = new GameObject("Text", typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
            txtGo.transform.SetParent(rt, false);
            var trt = (RectTransform)txtGo.transform;
            trt.anchorMin = Vector2.zero; trt.anchorMax = Vector2.one;
            trt.offsetMin = new Vector2(8f, 1f); trt.offsetMax = new Vector2(-8f, -1f);
            var txt = txtGo.GetComponent<Text>();
            txt.font = _font;
            txt.fontSize = 12;
            txt.fontStyle = FontStyle.Bold;
            txt.alignment = TextAnchor.MiddleCenter;
            txt.raycastTarget = false;
            txt.horizontalOverflow = HorizontalWrapMode.Overflow;
            GameLocalization.EnsureThaiVerticalSafe(txt);
            UITheme.AddOutline(txt.gameObject);

            go.SetActive(false);
            _pool[i] = new LabelSlot { root = go, rect = rt, bg = bg, text = txt };
        }
    }

    private void LateUpdate()
    {
        GameUserSettings.EnsureLoaded();
        var local = PlayerCombat.Local;
        var cam = MultiplayerPerformanceManager.CachedMainCamera;

        if (!GameUserSettings.ShowWorldLootLabels || local == null || !local.IsSpawned || local.IsDead
            || GameplayInput.IsBlocked || cam == null || _canvasRect == null
            || (LocalPersonalLoot.All.Count == 0 && WorldItem.All.Count == 0))
        {
            HideAll();
            return;
        }

        _nearby.Clear();
        Vector3 pPos = local.transform.position;
        float maxSqr = MaxVisibleDistance * MaxVisibleDistance;

        for (int i = 0; i < LocalPersonalLoot.All.Count; i++)
        {
            var loot = LocalPersonalLoot.All[i];
            if (loot == null || loot.IsCollected || loot.Data == null) continue;
            float dSqr = (loot.transform.position - pPos).sqrMagnitude;
            if (dSqr <= maxSqr)
            {
                _nearby.Add(new LootEntry
                {
                    worldPos = loot.transform.position,
                    data = loot.Data,
                    enh = loot.EnhancementLevel,
                    qty = loot.Quantity,
                    distSqr = dSqr
                });
            }
        }

        // แสดงป้ายชื่อเหนือ WorldItem (ยา/วัตถุดิบดรอปจากมอนสเตอร์) ที่ผู้เล่นเครื่องนี้มีสิทธิ์เก็บด้วย
        for (int i = 0; i < WorldItem.All.Count; i++)
        {
            var wi = WorldItem.All[i];
            if (wi == null || !wi.IsVisibleAndLootableByLocalPlayer() || wi.Data == null) continue;
            float dSqr = (wi.transform.position - pPos).sqrMagnitude;
            if (dSqr <= maxSqr)
            {
                _nearby.Add(new LootEntry
                {
                    worldPos = wi.transform.position,
                    data = wi.Data,
                    enh = wi.EnhancementLevel,
                    qty = wi.Quantity,
                    distSqr = dSqr
                });
            }
        }

        if (_nearby.Count == 0)
        {
            HideAll();
            return;
        }

        if (_nearby.Count > PoolSize)
            _nearby.Sort((a, b) => a.distSqr.CompareTo(b.distSqr));

        Vector2 canvasSize = _canvasRect.rect.size;
        int slotIdx = 0;

        for (int i = 0; i < _nearby.Count && slotIdx < PoolSize; i++)
        {
            var loot = _nearby[i];
            Vector3 vp = cam.WorldToViewportPoint(loot.worldPos + Vector3.up * 0.95f);
            if (vp.z <= 0.2f || vp.x < 0.04f || vp.x > 0.96f || vp.y < 0.08f || vp.y > 0.92f)
                continue;

            ref LabelSlot slot = ref _pool[slotIdx++];
            slot.rect.anchoredPosition = new Vector2((vp.x - 0.5f) * canvasSize.x, (vp.y - 0.5f) * canvasSize.y);

            if (slot.lastData != loot.data || slot.lastEnh != loot.enh || slot.lastQty != loot.qty)
            {
                slot.lastData = loot.data;
                slot.lastEnh = loot.enh;
                slot.lastQty = loot.qty;
                string enh = loot.enh > 0 ? $" +{loot.enh}" : "";
                string qty = loot.qty > 1 ? $" x{loot.qty}" : "";
                string label = $"[E] {loot.data.displayName}{enh}{qty}";
                slot.text.text = label;
                slot.text.color = ItemData.GetTierColor(loot.data.tier);
                slot.rect.sizeDelta = new Vector2(Mathf.Clamp(label.Length * 7.6f + 26f, 128f, 290f), 24f);
            }
            if (!slot.root.activeSelf) slot.root.SetActive(true);
        }

        for (int i = slotIdx; i < PoolSize; i++)
        {
            if (_pool[i].root.activeSelf) _pool[i].root.SetActive(false);
        }
    }

    private void HideAll()
    {
        for (int i = 0; i < PoolSize; i++)
        {
            if (_pool[i].root != null && _pool[i].root.activeSelf)
                _pool[i].root.SetActive(false);
        }
    }
}
