using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// ระบบหมุดชี้ทิศเป้าหมายบนหน้าจอและขอบจอ (On/Off-Screen Directional Markers):
///   - เพื่อนที่ล้ม (Downed Ally — กระพริบแดงเด่นชัดที่สุด)
///   - หมุดปักแผนที่ที่ตั้งไว้ (Map Waypoint [M])
///   - NPC ส่งเควสต์เมื่อล่าครบแล้ว (Quest Ready to Turn In)
///   - บอสโลกในระยะใกล้ (World Boss <= 160m)
///   - เปิด/ปิดได้จาก Settings > Gameplay และซ่อนอัตโนมัติเมื่อเปิดหน้าต่าง Modal
/// </summary>
[DisallowMultipleComponent]
public sealed class DirectionalMarkerUI : MonoBehaviour
{
    public static DirectionalMarkerUI Instance { get; private set; }

    private const int PoolSize = 8;
    private const float EdgeMarginX = 68f;
    private const float EdgeMarginTop = 108f;
    private const float EdgeMarginBottom = 114f;

    private struct TrackedTarget
    {
        public Vector3 worldPos;
        public byte kind; // 1=Revive, 2=Pin, 3=TurnIn, 4=Boss
        public int distMeters;
        public Color color;
        public Sprite icon;
        public bool pulse;
    }

    private struct MarkerSlot
    {
        public GameObject root;
        public RectTransform rect;
        public Image bg;
        public Image arrow;
        public Image icon;
        public Text label;
        public byte lastKind;
        public int lastDistMeters;
        public GameLanguage lastLang;
    }

    private readonly List<TrackedTarget> _targets = new List<TrackedTarget>(PoolSize);
    private readonly MarkerSlot[] _slots = new MarkerSlot[PoolSize];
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
        var existing = FindAnyObjectByType<DirectionalMarkerUI>();
        if (existing != null)
        {
            Instance = existing;
            return;
        }
        var go = new GameObject("[DirectionalMarkerUI]");
        DontDestroyOnLoad(go);
        Instance = go.AddComponent<DirectionalMarkerUI>();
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
        var canvasGo = new GameObject("DirectionalMarkerCanvas");
        canvasGo.transform.SetParent(transform, false);
        UITheme.ConfigureCanvas(canvasGo, UISortOrder.CombatHud + 2, addRaycaster: false);
        _canvasRect = canvasGo.GetComponent<RectTransform>();

        Sprite arrowSp = HudIcons.GetSprite("player_arrow");
        Sprite bgPlaque = GrimoireTheme.GetTooltipDarkSprite();

        for (int i = 0; i < PoolSize; i++)
        {
            var root = new GameObject($"DirMarker_{i}", typeof(RectTransform));
            root.transform.SetParent(canvasGo.transform, false);
            var rt = (RectTransform)root.transform;
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = new Vector2(124f, 44f);

            var bgGo = new GameObject("Bg", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            bgGo.transform.SetParent(rt, false);
            var bg = bgGo.GetComponent<Image>();
            if (bgPlaque != null)
                GrimoireTheme.ApplySliced(bg, bgPlaque, new Color(0.92f, 0.88f, 0.82f, 0.90f));
            else
                UITheme.ApplySlicedStyle(bg, new Color(0.10f, 0.08f, 0.06f, 0.86f));
            bg.raycastTarget = false;
            var bgRt = bg.rectTransform;
            bgRt.anchorMin = Vector2.zero; bgRt.anchorMax = Vector2.one;
            bgRt.offsetMin = Vector2.zero; bgRt.offsetMax = Vector2.zero;

            var arrowGo = new GameObject("Arrow", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            arrowGo.transform.SetParent(rt, false);
            var arrow = arrowGo.GetComponent<Image>();
            arrow.sprite = arrowSp;
            arrow.raycastTarget = false;
            var arrRt = arrow.rectTransform;
            arrRt.anchorMin = arrRt.anchorMax = new Vector2(0.5f, 1f);
            arrRt.pivot = new Vector2(0.5f, 0.5f);
            arrRt.anchoredPosition = new Vector2(0f, 10f);
            arrRt.sizeDelta = new Vector2(18f, 18f);

            var iconGo = new GameObject("Icon", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            iconGo.transform.SetParent(rt, false);
            var icon = iconGo.GetComponent<Image>();
            icon.preserveAspect = true;
            icon.raycastTarget = false;
            var irt = icon.rectTransform;
            irt.anchorMin = irt.anchorMax = new Vector2(0f, 0.5f);
            irt.pivot = new Vector2(0f, 0.5f);
            irt.anchoredPosition = new Vector2(8f, 0f);
            irt.sizeDelta = new Vector2(22f, 22f);

            var lblGo = new GameObject("Label", typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
            lblGo.transform.SetParent(rt, false);
            var lrt = (RectTransform)lblGo.transform;
            lrt.anchorMin = Vector2.zero; lrt.anchorMax = Vector2.one;
            lrt.offsetMin = new Vector2(34f, 4f); lrt.offsetMax = new Vector2(-8f, -4f);
            var lbl = lblGo.GetComponent<Text>();
            lbl.font = _font;
            lbl.fontSize = 11;
            lbl.fontStyle = FontStyle.Bold;
            lbl.alignment = TextAnchor.MiddleLeft;
            lbl.raycastTarget = false;
            lbl.horizontalOverflow = HorizontalWrapMode.Overflow;
            GameLocalization.EnsureThaiVerticalSafe(lbl);
            UITheme.AddOutline(lbl.gameObject);

            root.SetActive(false);
            _slots[i] = new MarkerSlot
            {
                root = root,
                rect = rt,
                bg = bg,
                arrow = arrow,
                icon = icon,
                label = lbl
            };
        }
    }

    private void LateUpdate()
    {
        GameUserSettings.EnsureLoaded();
        var local = PlayerCombat.Local;
        var cam = MultiplayerPerformanceManager.CachedMainCamera;

        if (!GameUserSettings.ShowDirectionalMarkers || local == null || !local.IsSpawned || local.IsDead
            || GameplayInput.IsBlocked || cam == null || _canvasRect == null)
        {
            HideAll();
            return;
        }

        _targets.Clear();
        Vector3 playerPos = local.transform.position;

        // 1. เพื่อนร่วมทีมในปาร์ตี้ที่ล้มอยู่ (สำคัญสูงสุด — ไม่แสดงเป้าหมายชุบให้ศัตรูที่ถูกฆ่าในโหมด PvP)
        for (int i = 0; i < PlayerCombat.All.Count && _targets.Count < PoolSize; i++)
        {
            var pc = PlayerCombat.All[i];
            if (pc == null || pc == local || !pc.IsSpawned || !pc.IsDead) continue;
            if (!PartyManager.AreSamePartyAllies(local, pc)) continue;
            int dist = Mathf.RoundToInt(Vector3.Distance(playerPos, pc.transform.position));
            _targets.Add(new TrackedTarget
            {
                worldPos = pc.transform.position + Vector3.up * 1.8f,
                kind = 1,
                distMeters = dist,
                color = new Color(1.0f, 0.34f, 0.34f, 1f),
                icon = HudIcons.GetSprite("diamond"),
                pulse = true
            });
        }

        // 2. หมุด Waypoint บนแผนที่ [M]
        var mm = MapManager.Instance;
        if (mm != null && mm.HasActiveWaypoint && _targets.Count < PoolSize)
        {
            int dist = Mathf.RoundToInt(Vector3.Distance(playerPos, mm.ActiveWaypointPosition));
            if (dist >= 6)
            {
                _targets.Add(new TrackedTarget
                {
                    worldPos = mm.ActiveWaypointPosition + Vector3.up * 2.0f,
                    kind = 2,
                    distMeters = dist,
                    color = GrimoireTheme.BrassGoldBright,
                    icon = HudIcons.GetSprite("waypoint"),
                    pulse = false
                });
            }
        }

        // 3. NPC ส่งเควสต์เมื่อล่าครบแล้ว (Ready to Turn In — รองรับครบทุกเควสต์ที่เปิดรับพร้อมกันทั้ง Main / Side / Daily)
        var qm = QuestSystemManager.Instance;
        if (qm != null && _targets.Count < PoolSize)
        {
            var tracked = qm.GetActiveTrackedQuests();
            for (int t = 0; t < tracked.Count && _targets.Count < PoolSize; t++)
            {
                var (activeQuest, prog) = tracked[t];
                if (activeQuest == null || prog == null || prog.status != QuestStatus.ReadyToTurnIn) continue;

                for (int i = 0; i < QuestNPC.All.Count; i++)
                {
                    var npc = QuestNPC.All[i];
                    if (npc == null || !npc.OwnsQuestId(activeQuest.questId)) continue;

                    int dist = Mathf.RoundToInt(Vector3.Distance(playerPos, npc.transform.position));
                    if (dist >= 6)
                    {
                        bool alreadyMarked = false;
                        for (int m = 0; m < _targets.Count; m++)
                        {
                            if (_targets[m].kind == 3 && Vector3.SqrMagnitude(_targets[m].worldPos - (npc.transform.position + Vector3.up * 2.2f)) < 1f)
                            {
                                alreadyMarked = true;
                                break;
                            }
                        }
                        if (!alreadyMarked)
                        {
                            _targets.Add(new TrackedTarget
                            {
                                worldPos = npc.transform.position + Vector3.up * 2.2f,
                                kind = 3,
                                distMeters = dist,
                                color = new Color(0.32f, 0.96f, 0.66f, 1f),
                                icon = HudIcons.GetSprite("diamond"),
                                pulse = true
                            });
                        }
                    }
                    break;
                }
            }
        }

        // 4. บอสโลกที่ยังมีชีวิตในระยะ 160m (ข้ามบอสที่กำลังสู้อยู่และโชว์ BossHudUI แล้ว เพื่อไม่ให้ป้ายลอยเกะกะ)
        EnemyNPC activeBossHudTarget = (BossHudUI.Instance != null && BossHudUI.Instance.IsVisible)
            ? BossHudUI.Instance.ActiveBossTarget
            : null;
        for (int i = 0; i < EnemyNPC.All.Count && _targets.Count < PoolSize; i++)
        {
            var e = EnemyNPC.All[i];
            if (e == null || !e.IsAlive || !e.IsBoss || !e.isActiveAndEnabled) continue;
            if (e == activeBossHudTarget) continue;
            float distF = Vector3.Distance(playerPos, e.transform.position);
            if (distF < 18f || distF > 160f) continue;
            int dist = Mathf.RoundToInt(distF);
            _targets.Add(new TrackedTarget
            {
                worldPos = e.transform.position + Vector3.up * 3.0f,
                kind = 4,
                distMeters = dist,
                color = new Color(1.0f, 0.52f, 0.28f, 1f),
                icon = HudIcons.GetSprite("boss"),
                pulse = false
            });
        }

        // 5. Co-op 3D World Pings (จากเพื่อนในห้อง Co-op)
        for (int i = 0; i < CoopWorldPingSystem.ActivePings.Count && _targets.Count < PoolSize; i++)
        {
            var ping = CoopWorldPingSystem.ActivePings[i];
            int dist = Mathf.RoundToInt(Vector3.Distance(playerPos, ping.worldPos));
            _targets.Add(new TrackedTarget
            {
                worldPos = ping.worldPos + Vector3.up * 2.5f,
                kind = 5,
                distMeters = dist,
                color = CoopWorldPingSystem.GetPingColor(ping.pingKind),
                icon = HudIcons.GetSprite("diamond"),
                pulse = true
            });
        }

        Vector2 canvasSize = _canvasRect.rect.size;
        float halfW = canvasSize.x * 0.5f - EdgeMarginX;
        float halfTop = canvasSize.y * 0.5f - EdgeMarginTop;
        float halfBot = canvasSize.y * 0.5f - EdgeMarginBottom;
        GameLanguage curLang = GameLocalization.Current;

        for (int i = 0; i < PoolSize; i++)
        {
            ref MarkerSlot slot = ref _slots[i];
            if (i >= _targets.Count)
            {
                if (slot.root.activeSelf) slot.root.SetActive(false);
                continue;
            }

            var tgt = _targets[i];
            Vector3 vp = cam.WorldToViewportPoint(tgt.worldPos);
            bool behind = vp.z < 0f;
            if (behind)
            {
                vp.x = 1f - vp.x;
                vp.y = 1f - vp.y;
            }

            // แปลง Viewport (0..1) เป็นพิกัดกึ่งกลาง Canvas
            Vector2 pos = new Vector2((vp.x - 0.5f) * canvasSize.x, (vp.y - 0.5f) * canvasSize.y);
            bool offScreen = behind || pos.x < -halfW || pos.x > halfW || pos.y < -halfBot || pos.y > halfTop;

            if (offScreen)
            {
                Vector2 dir = pos.sqrMagnitude > 0.001f ? pos.normalized : Vector2.up;
                float scaleX = Mathf.Abs(dir.x) > 0.001f ? halfW / Mathf.Abs(dir.x) : float.MaxValue;
                float scaleY = dir.y > 0.001f ? halfTop / dir.y : (dir.y < -0.001f ? halfBot / -dir.y : float.MaxValue);
                float t = Mathf.Min(scaleX, scaleY);
                pos = dir * t;

                float angleDeg = Mathf.Atan2(dir.y, dir.x) * Mathf.Rad2Deg - 90f;
                slot.arrow.gameObject.SetActive(true);
                slot.arrow.rectTransform.localRotation = Quaternion.Euler(0f, 0f, angleDeg);
                slot.arrow.color = tgt.color;
            }
            else
            {
                slot.arrow.gameObject.SetActive(false);
            }

            slot.rect.anchoredPosition = pos;
            slot.icon.sprite = tgt.icon;
            slot.icon.color = tgt.color;
            if (slot.lastKind != tgt.kind || slot.lastDistMeters != tgt.distMeters || slot.lastLang != curLang)
            {
                slot.lastKind = tgt.kind;
                slot.lastDistMeters = tgt.distMeters;
                slot.lastLang = curLang;
                slot.label.text = FormatMarkerLabel(tgt.kind, tgt.distMeters);
            }
            slot.label.color = tgt.color;

            if (tgt.pulse)
            {
                float s = 0.96f + Mathf.Sin(Time.unscaledTime * 7f) * 0.06f;
                slot.rect.localScale = new Vector3(s, s, 1f);
            }
            else
            {
                slot.rect.localScale = Vector3.one;
            }

            if (!slot.root.activeSelf) slot.root.SetActive(true);
        }
    }

    private static string FormatMarkerLabel(byte kind, int dist)
    {
        return kind switch
        {
            1 => GameLocalization.Tf("Revive! {0}m", "ชุบเพื่อน! {0}ม.", dist),
            2 => GameLocalization.Tf("Pin {0}m", "หมุด {0}ม.", dist),
            3 => GameLocalization.Tf("Turn In {0}m", "ส่งเควสต์ {0}ม.", dist),
            5 => GameLocalization.Tf("Ping! {0}m", "สัญญาณ! {0}ม.", dist),
            _ => GameLocalization.Tf("Boss {0}m", "บอส {0}ม.", dist)
        };
    }

    private void HideAll()
    {
        for (int i = 0; i < PoolSize; i++)
        {
            if (_slots[i].root != null && _slots[i].root.activeSelf)
                _slots[i].root.SetActive(false);
        }
    }
}
