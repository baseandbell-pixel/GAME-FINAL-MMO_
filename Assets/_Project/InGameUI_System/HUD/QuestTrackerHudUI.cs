using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// แผงติดตามภารกิจกะทัดรัดบนหน้าจอหลัก (Mini Quest Tracker HUD):
///   - แสดงเฉพาะภารกิจที่กำลังทำ (InProgress) และพร้อมส่ง (ReadyToTurnIn) สูงสุด 2 ภารกิจ
///   - วางฝั่งขวาใต้การ์ดสถานะ/บัฟ ไม่ทับ Minimap, Party, Chat หรือคลัสเตอร์สกิล และซ่อนอัตโนมัติขณะสู้บอส
///   - เปิด/ปิดได้จาก Settings → Combat &amp; HUD (GameUserSettings.ShowQuestTracker)
///   - ย่อขยายตาม HUD Scale อัตโนมัติผ่าน UITheme.ConfigureCanvas
/// </summary>
[DisallowMultipleComponent]
public sealed class QuestTrackerHudUI : MonoBehaviour
{
    public static QuestTrackerHudUI Instance { get; private set; }

    private const int MaxTrackedRows = 4;
    private static readonly Color GoldBright = new Color(0.98f, 0.85f, 0.46f, 1f);
    private static readonly Color IvoryText = new Color(0.96f, 0.94f, 0.89f, 1f);
    private static readonly Color EmeraldReady = new Color(0.45f, 0.96f, 0.62f, 1f);

    private struct TrackerRowUI
    {
        public GameObject root;
        public Text titleText;
        public Text objectiveText;
        public Image barFill;
    }

    private struct ActiveQuestEntry
    {
        public QuestNPC npc;
        public NpcQuestConfig config;
        public QuestStatus status;
        public int currentKills;
    }

    private GameObject _panelRoot;
    private RectTransform _panelRect;
    private Text _headerText;
    private readonly TrackerRowUI[] _rows = new TrackerRowUI[MaxTrackedRows];
    private readonly List<ActiveQuestEntry> _activeBuffer = new List<ActiveQuestEntry>(8);
    private readonly HashSet<string> _seenIds = new HashSet<string>(System.StringComparer.OrdinalIgnoreCase);

    private float _nextRefreshTime;

    public bool IsVisible => _panelRoot != null && _panelRoot.activeSelf;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        Instance = null;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Bootstrap()
    {
        if (Instance != null) return;
        var existing = FindAnyObjectByType<QuestTrackerHudUI>();
        if (existing != null)
        {
            Instance = existing;
            return;
        }
        var go = new GameObject("[QuestTrackerHudUI]");
        DontDestroyOnLoad(go);
        Instance = go.AddComponent<QuestTrackerHudUI>();
    }

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;
        GameUserSettings.EnsureLoaded();
        BuildUi();
        if (_panelRoot != null) _panelRoot.SetActive(false);

        GameLocalization.LanguageChanged += ForceRefresh;
        GameUserSettings.SettingsChanged += ForceRefresh;
    }

    private void OnDestroy()
    {
        GameLocalization.LanguageChanged -= ForceRefresh;
        GameUserSettings.SettingsChanged -= ForceRefresh;
        if (Instance == this) Instance = null;
    }

    private void ForceRefresh()
    {
        _nextRefreshTime = 0f;
    }

    private void Update()
    {
        if (_panelRoot == null) return;

        if (!CanDisplayTracker())
        {
            if (_panelRoot.activeSelf) _panelRoot.SetActive(false);
            return;
        }

        if (Time.unscaledTime < _nextRefreshTime) return;
        _nextRefreshTime = Time.unscaledTime + 0.45f;

        RefreshTrackedQuests();
    }

    private bool CanDisplayTracker()
    {
        if (!GameUserSettings.ShowQuestTracker) return false;
        if (GameplayInput.IsBlocked) return false;
        if (GrimoireLoadingScreenUI.IsVisible) return false;
        if (BossHudUI.Instance != null && BossHudUI.Instance.IsVisible) return false;

        string scene = SceneManager.GetActiveScene().name;
        if (string.IsNullOrEmpty(scene) || scene.StartsWith("Lobby", System.StringComparison.OrdinalIgnoreCase))
            return false;

        var local = PlayerCombat.Local;
        if (local == null || !local.IsSpawned || local.IsDead) return false;

        return true;
    }

    private void RefreshTrackedQuests()
    {
        _activeBuffer.Clear();
        _seenIds.Clear();

        var qm = QuestSystemManager.Instance;
        if (qm == null)
        {
            if (_panelRoot.activeSelf) _panelRoot.SetActive(false);
            return;
        }

        for (int i = 0; i < QuestNPC.All.Count; i++)
        {
            var npc = QuestNPC.All[i];
            if (npc == null || !npc.isActiveAndEnabled) continue;

            if (npc.questChain != null && npc.questChain.Count > 0)
            {
                for (int c = 0; c < npc.questChain.Count; c++)
                    TryCollectQuest(qm, npc, npc.questChain[c]);
            }
            else if (npc.quest != null)
            {
                TryCollectQuest(qm, npc, npc.quest);
            }
        }

        if (_activeBuffer.Count == 0)
        {
            if (_panelRoot.activeSelf) _panelRoot.SetActive(false);
            return;
        }

        // เรียงให้เควสต์ที่ "พร้อมส่ง (ReadyToTurnIn)" อยู่บนสุดเสมอ
        _activeBuffer.Sort((a, b) =>
        {
            int pa = a.status == QuestStatus.ReadyToTurnIn ? 0 : 1;
            int pb = b.status == QuestStatus.ReadyToTurnIn ? 0 : 1;
            if (pa != pb) return pa.CompareTo(pb);
            return string.Compare(a.config.questTitle, b.config.questTitle, System.StringComparison.OrdinalIgnoreCase);
        });

        int showCount = Mathf.Min(MaxTrackedRows, _activeBuffer.Count);
        if (!_panelRoot.activeSelf) _panelRoot.SetActive(true);

        if (_headerText != null)
        {
            _headerText.text = _activeBuffer.Count > showCount
                ? GameLocalization.Tf("ACTIVE QUESTS ({0})  •  [I]", "ภารกิจที่กำลังทำ ({0})  •  [I]", _activeBuffer.Count)
                : GameLocalization.T("ACTIVE QUESTS  •  [I]", "ภารกิจที่กำลังทำ  •  [I]");
        }

        var local = PlayerCombat.Local;
        for (int i = 0; i < MaxTrackedRows; i++)
        {
            bool visible = i < showCount;
            if (_rows[i].root != null && _rows[i].root.activeSelf != visible)
                _rows[i].root.SetActive(visible);

            if (!visible) continue;

            var entry = _activeBuffer[i];
            var cfg = entry.config;
            bool ready = entry.status == QuestStatus.ReadyToTurnIn;

            if (_rows[i].titleText != null)
            {
                _rows[i].titleText.text = ready ? $"★ {cfg.questTitle}" : $"◆ {cfg.questTitle}";
                _rows[i].titleText.color = ready ? EmeraldReady : GoldBright;
            }

            if (_rows[i].objectiveText != null)
            {
                if (ready)
                {
                    int dist = local != null && entry.npc != null
                        ? Mathf.RoundToInt(Vector3.Distance(local.transform.position, entry.npc.transform.position))
                        : 0;
                    string giver = entry.npc != null ? entry.npc.npcName : "NPC";
                    _rows[i].objectiveText.text = GameLocalization.Tf(
                        "Turn in to {0} ({1}m)",
                        "ส่งภารกิจที่ {0} ({1} ม.)",
                        giver, dist);
                    _rows[i].objectiveText.color = EmeraldReady;
                }
                else
                {
                    _rows[i].objectiveText.text = GameLocalization.Tf(
                        "{0}: {1} / {2}",
                        "กำจัด {0}: {1} / {2}",
                        cfg.GetTargetDisplayName(), entry.currentKills, cfg.requiredKillCount);
                    _rows[i].objectiveText.color = IvoryText;
                }
            }

            if (_rows[i].barFill != null)
            {
                float frac = ready
                    ? 1f
                    : (cfg.requiredKillCount > 0 ? Mathf.Clamp01(entry.currentKills / (float)cfg.requiredKillCount) : 0f);
                _rows[i].barFill.fillAmount = frac;
                _rows[i].barFill.color = ready ? EmeraldReady : GoldBright;
            }
        }

        if (_panelRect != null)
            _panelRect.sizeDelta = new Vector2(310f, 38f + showCount * 54f + 8f);
    }

    private void TryCollectQuest(QuestSystemManager qm, QuestNPC npc, NpcQuestConfig cfg)
    {
        if (cfg == null || string.IsNullOrWhiteSpace(cfg.questId)) return;
        if (!_seenIds.Add(cfg.questId)) return;
        var prog = qm.GetProgress(cfg);
        if (prog.status == QuestStatus.InProgress || prog.status == QuestStatus.ReadyToTurnIn)
        {
            _activeBuffer.Add(new ActiveQuestEntry
            {
                npc = npc,
                config = cfg,
                status = prog.status,
                currentKills = prog.currentKills
            });
        }
    }

    private void BuildUi()
    {
        Font font = UITheme.GetFont();
        var canvasGo = new GameObject("QuestTrackerCanvas");
        canvasGo.transform.SetParent(transform, false);
        UITheme.ConfigureCanvas(canvasGo, UISortOrder.BossHud + 1, addRaycaster: false);

        var cardGo = new GameObject("QuestTrackerCard", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        cardGo.transform.SetParent(canvasGo.transform, false);
        _panelRoot = cardGo;
        _panelRect = (RectTransform)cardGo.transform;
        _panelRect.anchorMin = _panelRect.anchorMax = _panelRect.pivot = new Vector2(1f, 1f);
        _panelRect.anchoredPosition = new Vector2(-18f, -330f);
        _panelRect.sizeDelta = new Vector2(310f, 152f);

        var bg = cardGo.GetComponent<Image>();
        Sprite plaque = GrimoireTheme.GetTooltipDarkSprite();
        if (plaque != null)
            GrimoireTheme.ApplySliced(bg, plaque, new Color(0.90f, 0.84f, 0.76f, 0.90f));
        else
            bg.color = new Color(0.06f, 0.05f, 0.042f, 0.88f);
        bg.raycastTarget = false;
        UITheme.AddShadow(cardGo, 3f);

        var hdrGo = new GameObject("Header", typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
        hdrGo.transform.SetParent(_panelRect, false);
        var hrt = (RectTransform)hdrGo.transform;
        hrt.anchorMin = hrt.anchorMax = hrt.pivot = new Vector2(0f, 1f);
        hrt.anchoredPosition = new Vector2(14f, -8f);
        hrt.sizeDelta = new Vector2(282f, 20f);
        _headerText = hdrGo.GetComponent<Text>();
        _headerText.font = font;
        _headerText.fontSize = 11;
        _headerText.fontStyle = FontStyle.Bold;
        _headerText.alignment = TextAnchor.MiddleLeft;
        _headerText.color = new Color(0.84f, 0.72f, 0.44f, 0.96f);
        _headerText.raycastTarget = false;
        GameLocalization.EnsureThaiVerticalSafe(_headerText);
        UITheme.AddOutline(hdrGo);

        Sprite fillSp = UITheme.GetFillSprite();
        for (int i = 0; i < MaxTrackedRows; i++)
        {
            var rowGo = new GameObject($"QuestRow_{i}", typeof(RectTransform));
            rowGo.transform.SetParent(_panelRect, false);
            var rrt = (RectTransform)rowGo.transform;
            rrt.anchorMin = rrt.anchorMax = rrt.pivot = new Vector2(0f, 1f);
            rrt.anchoredPosition = new Vector2(14f, -(34f + i * 54f));
            rrt.sizeDelta = new Vector2(282f, 48f);

            var titleGo = new GameObject("Title", typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
            titleGo.transform.SetParent(rrt, false);
            var trt = (RectTransform)titleGo.transform;
            trt.anchorMin = trt.anchorMax = trt.pivot = new Vector2(0f, 1f);
            trt.anchoredPosition = Vector2.zero;
            trt.sizeDelta = new Vector2(282f, 20f);
            var tTxt = titleGo.GetComponent<Text>();
            tTxt.font = font;
            tTxt.fontSize = 13;
            tTxt.fontStyle = FontStyle.Bold;
            tTxt.alignment = TextAnchor.MiddleLeft;
            tTxt.color = GoldBright;
            tTxt.raycastTarget = false;
            GameLocalization.EnsureThaiVerticalSafe(tTxt);
            UITheme.AddOutline(titleGo);

            var objGo = new GameObject("Objective", typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
            objGo.transform.SetParent(rrt, false);
            var ort = (RectTransform)objGo.transform;
            ort.anchorMin = ort.anchorMax = ort.pivot = new Vector2(0f, 1f);
            ort.anchoredPosition = new Vector2(10f, -20f);
            ort.sizeDelta = new Vector2(272f, 18f);
            var oTxt = objGo.GetComponent<Text>();
            oTxt.font = font;
            oTxt.fontSize = 11;
            oTxt.fontStyle = FontStyle.Normal;
            oTxt.alignment = TextAnchor.MiddleLeft;
            oTxt.color = IvoryText;
            oTxt.raycastTarget = false;
            GameLocalization.EnsureThaiVerticalSafe(oTxt);

            var trackGo = new GameObject("BarTrack", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            trackGo.transform.SetParent(rrt, false);
            var brt = (RectTransform)trackGo.transform;
            brt.anchorMin = brt.anchorMax = brt.pivot = new Vector2(0f, 0f);
            brt.anchoredPosition = new Vector2(10f, 2f);
            brt.sizeDelta = new Vector2(266f, 5f);
            var trackImg = trackGo.GetComponent<Image>();
            trackImg.color = new Color(0.10f, 0.08f, 0.06f, 0.90f);
            trackImg.raycastTarget = false;

            var fillGo = new GameObject("BarFill", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            fillGo.transform.SetParent(brt, false);
            var frt = (RectTransform)fillGo.transform;
            frt.anchorMin = Vector2.zero;
            frt.anchorMax = Vector2.one;
            frt.offsetMin = Vector2.zero;
            frt.offsetMax = Vector2.zero;
            var fillImg = fillGo.GetComponent<Image>();
            fillImg.sprite = fillSp;
            fillImg.type = Image.Type.Filled;
            fillImg.fillMethod = Image.FillMethod.Horizontal;
            fillImg.fillOrigin = (int)Image.OriginHorizontal.Left;
            fillImg.color = GoldBright;
            fillImg.raycastTarget = false;

            _rows[i] = new TrackerRowUI
            {
                root = rowGo,
                titleText = tTxt,
                objectiveText = oTxt,
                barFill = fillImg
            };
        }
    }
}
