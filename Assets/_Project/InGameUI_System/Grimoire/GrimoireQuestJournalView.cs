using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// หน้าบันทึกภารกิจ (Grimoire Quest Journal Spread) ฝังอยู่ในสมุด [I / K]:
///   - หน้าซ้าย (480x602): รายการเควสต์ทั้งหมดจาก QuestNPC ในโลก เรียงตามสถานะ (พร้อมส่ง -> กำลังทำ -> รับได้ -> สำเร็จแล้ว)
///   - หน้าขวา (480x602): รายละเอียดเควสต์, เป้าหมายและหลอดความคืบหน้า, ไอคอนของรางวัล + EXP, ปุ่มปักหมุดบนแผนที่, ปุ่มยกเลิกเควสต์
///   - รองรับการสลับภาษา ไทย/อังกฤษ แบบเรียลไทม์ทั้งหน้า
/// </summary>
public sealed class GrimoireQuestJournalView : MonoBehaviour
{
    private Font _font;
    private GameObject _leftContent;
    private GameObject _rightContent;
    private System.Action _onOpenWorldMap;

    private Text _leftTitleText;
    private Text _leftSummaryText;
    private Transform _listContent;
    private readonly List<GameObject> _listRows = new List<GameObject>();

    private Text _rightTitleText;
    private Text _rightStatusBadge;
    private Text _detailQuestName;
    private Text _detailNpcLine;
    private Text _detailObjectiveHeader;
    private Text _detailObjectiveBody;
    private Image _progressFill;
    private Text _progressText;
    private Text _detailStoryText;
    private Text _detailRewardHeader;
    private Image _rewardIcon;
    private Text _rewardNameText;
    private Text _rewardSubText;
    private Button _trackMapBtn;
    private Text _trackMapBtnText;
    private Button _abandonBtn;
    private Text _abandonBtnText;
    private Text _feedbackText;

    private struct QuestEntry
    {
        public QuestNPC npc;
        public NpcQuestConfig config;
        public int chainIndex;
    }

    private QuestNPC _selectedNpc;
    private NpcQuestConfig _selectedQuest;

    public static GrimoireQuestJournalView Create(Transform leftPage, Transform rightPage, Font font, System.Action onOpenWorldMap)
    {
        var hostGo = new GameObject("GrimoireQuestJournalHost");
        hostGo.transform.SetParent(leftPage.parent, false);
        var view = hostGo.AddComponent<GrimoireQuestJournalView>();
        view.Build(leftPage, rightPage, font, onOpenWorldMap);
        return view;
    }

    private void Build(Transform leftPage, Transform rightPage, Font font, System.Action onOpenWorldMap)
    {
        _font = font != null ? font : UITheme.GetFont();
        _onOpenWorldMap = onOpenWorldMap;

        BuildLeftListPage(leftPage);
        BuildRightDetailPage(rightPage);

        GameLocalization.LanguageChanged += OnLanguageChanged;
        SetVisible(false);
    }

    private void OnDestroy()
    {
        GameLocalization.LanguageChanged -= OnLanguageChanged;
    }

    private void OnLanguageChanged()
    {
        if (_leftContent != null && _leftContent.activeInHierarchy)
            Refresh();
    }

    public void SetVisible(bool visible)
    {
        if (_leftContent != null) _leftContent.SetActive(visible);
        if (_rightContent != null) _rightContent.SetActive(visible);
        if (visible) Refresh();
    }

    public void Refresh()
    {
        if (_leftTitleText != null)
            _leftTitleText.text = GameLocalization.T("QUEST JOURNAL", "บันทึกภารกิจ");
        if (_rightTitleText != null)
            _rightTitleText.text = GameLocalization.T("QUEST DETAILS", "รายละเอียดภารกิจ");
        if (_detailObjectiveHeader != null)
            _detailObjectiveHeader.text = GameLocalization.T("OBJECTIVE & PROGRESS", "เป้าหมายและความคืบหน้า");
        if (_detailRewardHeader != null)
            _detailRewardHeader.text = GameLocalization.T("COMPLETION REWARDS", "ของรางวัลเมื่อสำเร็จ");
        if (_trackMapBtnText != null)
            _trackMapBtnText.text = GameLocalization.T("Track NPC on Map  [M]", "ปักหมุดหา NPC บนแผนที่");
        if (_abandonBtnText != null)
            _abandonBtnText.text = GameLocalization.T("Abandon Quest", "ยกเลิกภารกิจ");

        RebuildQuestList();
        RefreshSelectedDetail();
    }

    private void BuildLeftListPage(Transform leftPage)
    {
        var root = new GameObject("QuestJournalLeftPage", typeof(RectTransform));
        root.transform.SetParent(leftPage, false);
        FillWithPadding((RectTransform)root.transform, 0f);
        _leftContent = root;

        _leftTitleText = MakeLabel(root.transform, "Title", "QUEST JOURNAL", 18, FontStyle.Bold, TextAnchor.MiddleLeft,
            GrimoireTheme.InkCrimson, 6f, 8f, 240f, 26f);
        _leftSummaryText = MakeLabel(root.transform, "Summary", "", 11, FontStyle.Bold, TextAnchor.MiddleRight,
            GrimoireTheme.InkSecondary, 246f, 10f, 228f, 22f);

        MakeParchmentDivider(root.transform, 6f, 40f, 468f);

        var listCard = MakeParchmentCard(root.transform, "QuestListCard", 6f, 48f, 468f, 540f, Color.white);

        var scrollGo = new GameObject("ScrollView", typeof(RectTransform), typeof(ScrollRect), typeof(Image), typeof(RectMask2D));
        scrollGo.transform.SetParent(listCard.transform, false);
        var sRt = (RectTransform)scrollGo.transform;
        sRt.anchorMin = Vector2.zero;
        sRt.anchorMax = Vector2.one;
        sRt.offsetMin = new Vector2(8f, 8f);
        sRt.offsetMax = new Vector2(-22f, -8f);
        var maskImg = scrollGo.GetComponent<Image>();
        maskImg.color = new Color(1f, 1f, 1f, 0.004f);

        var contentGo = new GameObject("Content", typeof(RectTransform), typeof(VerticalLayoutGroup), typeof(ContentSizeFitter));
        contentGo.transform.SetParent(scrollGo.transform, false);
        var crt = (RectTransform)contentGo.transform;
        crt.anchorMin = new Vector2(0f, 1f);
        crt.anchorMax = new Vector2(1f, 1f);
        crt.pivot = new Vector2(0.5f, 1f);
        crt.anchoredPosition = Vector2.zero;
        crt.sizeDelta = Vector2.zero;

        var vlg = contentGo.GetComponent<VerticalLayoutGroup>();
        vlg.spacing = 8f;
        vlg.padding = new RectOffset(4, 4, 4, 4);
        vlg.childControlWidth = true;
        vlg.childControlHeight = false;
        vlg.childForceExpandWidth = true;
        vlg.childForceExpandHeight = false;

        var csf = contentGo.GetComponent<ContentSizeFitter>();
        csf.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

        // แถบสไลด์ Scrollbar สีทองเหลืองสำหรับเลื่อนดูเควสต์ต่อเนื่อง 11+ เควสต์
        var sbGo = new GameObject("VerticalScrollbar", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Scrollbar));
        sbGo.transform.SetParent(listCard.transform, false);
        var sbRt = (RectTransform)sbGo.transform;
        sbRt.anchorMin = new Vector2(1f, 0f);
        sbRt.anchorMax = new Vector2(1f, 1f);
        sbRt.pivot = new Vector2(1f, 0.5f);
        sbRt.offsetMin = new Vector2(-16f, 10f);
        sbRt.offsetMax = new Vector2(-6f, -10f);
        UITheme.ApplySlicedStyle(sbGo.GetComponent<Image>(), new Color(0.24f, 0.17f, 0.11f, 0.52f));

        var slideArea = new GameObject("SlidingArea", typeof(RectTransform));
        slideArea.transform.SetParent(sbRt, false);
        FillWithPadding((RectTransform)slideArea.transform, 1f);

        var handleGo = new GameObject("Handle", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        handleGo.transform.SetParent(slideArea.transform, false);
        FillWithPadding((RectTransform)handleGo.transform, 0f);
        var handleImg = handleGo.GetComponent<Image>();
        UITheme.ApplySlicedStyle(handleImg, GrimoireTheme.BrassGold);

        var scrollbar = sbGo.GetComponent<Scrollbar>();
        scrollbar.direction = Scrollbar.Direction.BottomToTop;
        scrollbar.handleRect = (RectTransform)handleGo.transform;
        scrollbar.targetGraphic = handleImg;

        var sr = scrollGo.GetComponent<ScrollRect>();
        sr.content = crt;
        sr.viewport = (RectTransform)scrollGo.transform;
        sr.horizontal = false;
        sr.vertical = true;
        sr.movementType = ScrollRect.MovementType.Clamped;
        sr.scrollSensitivity = 34f;
        sr.verticalScrollbar = scrollbar;
        sr.verticalScrollbarVisibility = ScrollRect.ScrollbarVisibility.AutoHide;

        _listContent = contentGo.transform;
    }

    private void BuildRightDetailPage(Transform rightPage)
    {
        var root = new GameObject("QuestJournalRightPage", typeof(RectTransform));
        root.transform.SetParent(rightPage, false);
        FillWithPadding((RectTransform)root.transform, 0f);
        _rightContent = root;

        _rightTitleText = MakeLabel(root.transform, "RightTitle", "QUEST DETAILS", 18, FontStyle.Bold, TextAnchor.MiddleLeft,
            GrimoireTheme.InkCrimson, 6f, 8f, 260f, 26f);
        _rightStatusBadge = MakeLabel(root.transform, "StatusBadge", "", 11, FontStyle.Bold, TextAnchor.MiddleRight,
            GrimoireTheme.InkEmerald, 268f, 10f, 206f, 22f);

        MakeParchmentDivider(root.transform, 6f, 40f, 468f);

        // การ์ด 1: ชื่อเควสต์ & NPC ผู้มอบหมาย (468 x 78)
        var headerCard = MakeParchmentCard(root.transform, "QuestHeaderCard", 6f, 48f, 468f, 78f, Color.white);
        _detailQuestName = MakeLabel(headerCard.transform, "QuestName", "", 16, FontStyle.Bold, TextAnchor.MiddleLeft,
            GrimoireTheme.InkPrimary, 14f, 10f, 440f, 28f);
        _detailNpcLine = MakeLabel(headerCard.transform, "NpcLine", "", 12, FontStyle.Bold, TextAnchor.MiddleLeft,
            GrimoireTheme.InkSecondary, 14f, 42f, 440f, 24f);

        // การ์ด 2: เป้าหมาย + หลอดความคืบหน้า + คำบอกเล่า NPC (468 x 192)
        var objCard = MakeParchmentCard(root.transform, "QuestObjectiveCard", 6f, 136f, 468f, 192f, Color.white);
        _detailObjectiveHeader = MakeLabel(objCard.transform, "ObjHeader", "OBJECTIVE & PROGRESS", 12, FontStyle.Bold, TextAnchor.MiddleLeft,
            GrimoireTheme.InkCrimson, 14f, 10f, 440f, 20f);
        _detailObjectiveBody = MakeLabel(objCard.transform, "ObjBody", "", 13, FontStyle.Bold, TextAnchor.MiddleLeft,
            GrimoireTheme.InkPrimary, 14f, 34f, 440f, 24f);

        var progBg = MakeImage(objCard.transform, "ProgBg", new Color(0.24f, 0.17f, 0.11f, 0.92f));
        UITheme.ApplySlicedStyle(progBg, new Color(0.24f, 0.17f, 0.11f, 0.92f));
        progBg.raycastTarget = false;
        Place(progBg.rectTransform, 14f, 64f, 440f, 22f);

        _progressFill = MakeImage(progBg.transform, "ProgFill", GrimoireTheme.InkEmerald);
        _progressFill.sprite = UITheme.GetFillSprite();
        _progressFill.raycastTarget = false;
        _progressFill.rectTransform.anchorMin = Vector2.zero;
        _progressFill.rectTransform.anchorMax = new Vector2(0f, 1f);
        _progressFill.rectTransform.offsetMin = new Vector2(2f, 2f);
        _progressFill.rectTransform.offsetMax = new Vector2(-2f, -2f);

        _progressText = MakeLabel(progBg.transform, "ProgTxt", "0 / 1", 12, FontStyle.Bold, TextAnchor.MiddleCenter,
            Color.white, 0f, 0f, 440f, 22f);
        UITheme.AddOutline(_progressText.gameObject);

        _detailStoryText = MakeLabel(objCard.transform, "StoryTxt", "", 12, FontStyle.Italic, TextAnchor.UpperLeft,
            GrimoireTheme.InkSecondary, 14f, 96f, 440f, 86f);

        // การ์ด 3: รางวัลเมื่อทำสำเร็จ (468 x 116)
        var rewCard = MakeParchmentCard(root.transform, "QuestRewardCard", 6f, 338f, 468f, 116f, Color.white);
        _detailRewardHeader = MakeLabel(rewCard.transform, "RewHeader", "COMPLETION REWARDS", 12, FontStyle.Bold, TextAnchor.MiddleLeft,
            GrimoireTheme.InkCrimson, 14f, 10f, 440f, 20f);

        var iconBox = MakeImage(rewCard.transform, "RewIconFrame", Color.white);
        GrimoireTheme.ApplySliced(iconBox, GrimoireTheme.GetSlotGoldSprite(), Color.white);
        iconBox.raycastTarget = false;
        Place(iconBox.rectTransform, 16f, 38f, 64f, 64f);

        _rewardIcon = MakeImage(iconBox.transform, "RewIcon", Color.white);
        _rewardIcon.preserveAspect = true;
        _rewardIcon.raycastTarget = false;
        FillWithPadding(_rewardIcon.rectTransform, 6f);

        _rewardNameText = MakeLabel(rewCard.transform, "RewName", "", 14, FontStyle.Bold, TextAnchor.MiddleLeft,
            GrimoireTheme.InkPrimary, 92f, 42f, 362f, 26f);
        _rewardSubText = MakeLabel(rewCard.transform, "RewSub", "", 12, FontStyle.Bold, TextAnchor.MiddleLeft,
            GrimoireTheme.InkEmerald, 92f, 70f, 362f, 24f);

        // ปุ่มดำเนินการด้านล่าง (ปักหมุดแผนที่ + ยกเลิกเควสต์)
        _trackMapBtn = MakeWoodButton(root.transform, "TrackMapBtn", "Track NPC on Map  [M]", 6f, 466f, 276f, 44f, OnTrackNpcOnMap, out _trackMapBtnText);
        _trackMapBtnText.fontSize = 12;
        _trackMapBtnText.color = GrimoireTheme.BrassGoldBright;

        _abandonBtn = MakeWoodButton(root.transform, "AbandonBtn", "Abandon Quest", 292f, 466f, 182f, 44f, OnAbandonSelectedQuest, out _abandonBtnText);
        _abandonBtnText.fontSize = 12;
        _abandonBtnText.color = new Color(1.0f, 0.72f, 0.66f, 1f);

        var fbCard = MakeParchmentCard(root.transform, "FeedbackCard", 6f, 522f, 468f, 66f, Color.white);
        _feedbackText = MakeLabel(fbCard.transform, "FeedbackTxt", "", 12, FontStyle.Italic, TextAnchor.MiddleCenter,
            GrimoireTheme.InkSecondary, 14f, 8f, 440f, 50f);
    }

    private void RebuildQuestList()
    {
        for (int i = 0; i < _listRows.Count; i++)
            if (_listRows[i] != null) Destroy(_listRows[i]);
        _listRows.Clear();

        var qm = QuestSystemManager.EnsureExists();
        var entries = new List<QuestEntry>();
        var seenQuestIds = new HashSet<string>(System.StringComparer.OrdinalIgnoreCase);

        for (int i = 0; i < QuestNPC.All.Count; i++)
        {
            var n = QuestNPC.All[i];
            if (n == null || !n.isActiveAndEnabled) continue;

            if (n.questChain != null && n.questChain.Count > 0)
            {
                for (int c = 0; c < n.questChain.Count; c++)
                {
                    var cfg = n.questChain[c];
                    if (cfg == null || string.IsNullOrWhiteSpace(cfg.questId)) continue;
                    if (seenQuestIds.Add(cfg.questId))
                        entries.Add(new QuestEntry { npc = n, config = cfg, chainIndex = c });
                }
            }
            else if (n.quest != null && !string.IsNullOrWhiteSpace(n.quest.questId))
            {
                if (seenQuestIds.Add(n.quest.questId))
                    entries.Add(new QuestEntry { npc = n, config = n.quest, chainIndex = 0 });
            }
        }

        int activeCount = 0;
        int doneCount = 0;
        for (int i = 0; i < entries.Count; i++)
        {
            var st = qm.GetProgress(entries[i].config).status;
            if (st == QuestStatus.InProgress || st == QuestStatus.ReadyToTurnIn) activeCount++;
            else if (st == QuestStatus.Completed) doneCount++;
        }
        if (_leftSummaryText != null)
            _leftSummaryText.text = GameLocalization.Tf(
                "Active: {0}  •  Done: {1}/{2}",
                "กำลังทำ: {0}  •  สำเร็จ: {1}/{2}",
                activeCount, doneCount, entries.Count);

        entries.Sort((a, b) =>
        {
            var stA = qm.GetProgress(a.config).status;
            var stB = qm.GetProgress(b.config).status;
            int pa = GetStatusSortOrder(stA, qm.IsQuestUnlocked(a.config));
            int pb = GetStatusSortOrder(stB, qm.IsQuestUnlocked(b.config));
            if (pa != pb) return pa.CompareTo(pb);
            if (a.npc == b.npc) return a.chainIndex.CompareTo(b.chainIndex);
            return string.Compare(a.config.questTitle, b.config.questTitle, System.StringComparison.OrdinalIgnoreCase);
        });

        bool selectedStillValid = false;
        if (_selectedNpc != null && _selectedQuest != null)
        {
            for (int i = 0; i < entries.Count; i++)
            {
                if (entries[i].npc == _selectedNpc && entries[i].config == _selectedQuest)
                {
                    selectedStillValid = true;
                    break;
                }
            }
        }
        if (!selectedStillValid)
        {
            _selectedNpc = entries.Count > 0 ? entries[0].npc : null;
            _selectedQuest = entries.Count > 0 ? entries[0].config : null;
        }

        if (entries.Count == 0)
        {
            var empty = new GameObject("EmptyRow", typeof(RectTransform), typeof(LayoutElement));
            empty.transform.SetParent(_listContent, false);
            empty.GetComponent<LayoutElement>().preferredHeight = 76f;
            _listRows.Add(empty);
            MakeLabel(empty.transform, "EmptyTxt",
                GameLocalization.T("No Quest NPCs found in this region yet.", "ยังไม่พบผู้มอบหมายภารกิจในพื้นที่นี้"),
                13, FontStyle.Italic, TextAnchor.MiddleCenter, GrimoireTheme.InkMuted, 10f, 12f, 410f, 52f);
            return;
        }

        for (int i = 0; i < entries.Count; i++)
        {
            var entry = entries[i];
            var npc = entry.npc;
            var q = entry.config;
            var prog = qm.GetProgress(q);
            bool unlocked = qm.IsQuestUnlocked(q);
            bool selected = npc == _selectedNpc && q == _selectedQuest;

            var rowGo = new GameObject($"QuestRow_{i}", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Button), typeof(LayoutElement));
            rowGo.transform.SetParent(_listContent, false);
            rowGo.GetComponent<LayoutElement>().preferredHeight = 72f;
            _listRows.Add(rowGo);

            var bg = rowGo.GetComponent<Image>();
            Color tint = selected
                ? new Color(1.00f, 0.95f, 0.80f, 1f)
                : (unlocked ? new Color(0.95f, 0.91f, 0.84f, 0.92f) : new Color(0.86f, 0.82f, 0.76f, 0.78f));
            GrimoireTheme.ApplySliced(bg, GrimoireTheme.GetParchmentInsetSprite(), tint);

            var btn = rowGo.GetComponent<Button>();
            btn.targetGraphic = bg;
            QuestNPC capturedNpc = npc;
            NpcQuestConfig capturedQuest = q;
            btn.onClick.AddListener(() =>
            {
                GameAudioManager.Play(GameSfxCue.UiClick);
                _selectedNpc = capturedNpc;
                _selectedQuest = capturedQuest;
                RebuildQuestList();
                RefreshSelectedDetail();
            });

            string badge = FormatStatusBadge(prog.status, unlocked, out Color badgeCol);
            MakeLabel(rowGo.transform, "Title", q.questTitle, 13, FontStyle.Bold, TextAnchor.MiddleLeft,
                selected ? GrimoireTheme.InkCrimson : (unlocked ? GrimoireTheme.InkPrimary : GrimoireTheme.InkMuted), 12f, 8f, 286f, 24f);
            MakeLabel(rowGo.transform, "Badge", badge, 11, FontStyle.Bold, TextAnchor.MiddleRight,
                badgeCol, 300f, 8f, 116f, 24f);

            string progStr = prog.status == QuestStatus.Completed
                ? GameLocalization.T("Completed", "สำเร็จแล้ว")
                : (!unlocked
                    ? GameLocalization.T("Complete previous quest to unlock", "จบภารกิจก่อนหน้าเพื่อปลดล็อก")
                    : $"{q.GetTargetDisplayName()}: {prog.currentKills}/{q.requiredKillCount}");
            MakeLabel(rowGo.transform, "Sub", $"{npc.npcName}   •   {progStr}", 11, FontStyle.Normal, TextAnchor.MiddleLeft,
                GrimoireTheme.InkSecondary, 12f, 38f, 404f, 22f);
        }
    }

    private void RefreshSelectedDetail()
    {
        if (_selectedNpc == null || _selectedQuest == null)
        {
            if (_detailQuestName != null) _detailQuestName.text = GameLocalization.T("Select a quest", "เลือกภารกิจทางด้านซ้าย");
            if (_detailNpcLine != null) _detailNpcLine.text = "";
            if (_detailObjectiveBody != null) _detailObjectiveBody.text = "";
            if (_detailStoryText != null) _detailStoryText.text = "";
            if (_rewardNameText != null) _rewardNameText.text = "";
            if (_rewardSubText != null) _rewardSubText.text = "";
            if (_trackMapBtn != null) _trackMapBtn.interactable = false;
            if (_abandonBtn != null) _abandonBtn.gameObject.SetActive(false);
            return;
        }

        var qm = QuestSystemManager.EnsureExists();
        var q = _selectedQuest;
        var prog = qm.GetProgress(q);
        bool unlocked = qm.IsQuestUnlocked(q);

        if (_rightStatusBadge != null)
        {
            _rightStatusBadge.text = FormatStatusBadge(prog.status, unlocked, out Color col);
            _rightStatusBadge.color = col;
        }
        if (_detailQuestName != null) _detailQuestName.text = q.questTitle;

        string distText = "";
        if (PlayerCombat.Local != null)
        {
            int dist = Mathf.RoundToInt(Vector3.Distance(PlayerCombat.Local.transform.position, _selectedNpc.transform.position));
            distText = GameLocalization.Tf("   •   Distance: {0}m", "   •   ระยะห่าง: {0} ม.", dist);
        }
        if (_detailNpcLine != null)
            _detailNpcLine.text = GameLocalization.Tf("Quest Giver: {0}{1}", "ผู้มอบหมาย: {0}{1}", _selectedNpc.npcName, distText);

        if (_detailObjectiveBody != null)
        {
            _detailObjectiveBody.text = !unlocked
                ? GameLocalization.T("Locked — Complete the previous campaign quest first.", "ยังล็อกอยู่ — จบภารกิจต่อเนื่องก่อนหน้านี้เพื่อปลดล็อก")
                : (prog.status == QuestStatus.ReadyToTurnIn
                    ? GameLocalization.Tf("Return to {0} to claim your reward!", "กลับไปหา {0} เพื่อรับของรางวัล!", _selectedNpc.npcName)
                    : GameLocalization.Tf("Defeat {0} ({1} / {2})", "กำจัด {0} ({1} / {2})", q.GetTargetDisplayName(), prog.currentKills, q.requiredKillCount));
        }

        float frac = q.requiredKillCount > 0 ? Mathf.Clamp01(prog.currentKills / (float)q.requiredKillCount) : 1f;
        if (prog.status == QuestStatus.Completed) frac = 1f;
        if (!unlocked) frac = 0f;
        if (_progressFill != null)
        {
            _progressFill.rectTransform.anchorMax = new Vector2(frac, 1f);
            _progressFill.color = frac >= 1f ? GrimoireTheme.InkEmerald : GrimoireTheme.BrassGold;
        }
        if (_progressText != null)
            _progressText.text = !unlocked
                ? GameLocalization.T("LOCKED", "ล็อกอยู่")
                : (prog.status == QuestStatus.Completed
                    ? GameLocalization.T("COMPLETED", "สำเร็จแล้ว")
                    : $"{prog.currentKills} / {q.requiredKillCount}  ({Mathf.RoundToInt(frac * 100f)}%)");

        if (_detailStoryText != null)
        {
            string[] lines = prog.status switch
            {
                QuestStatus.ReadyToTurnIn => q.readyToTurnInDialogLines,
                QuestStatus.InProgress => q.inProgressDialogLines,
                QuestStatus.Completed => q.completedDialogLines,
                _ => q.offerDialogLines
            };
            _detailStoryText.text = (lines != null && lines.Length > 0) ? $"\"{string.Join(" ", lines)}\"" : "";
        }

        if (_rewardIcon != null)
        {
            if (q.rewardItem != null)
            {
                _rewardIcon.sprite = HudIcons.GetForItem(q.rewardItem);
                _rewardIcon.color = HudIcons.GetIconTintColor(q.rewardItem);
                _rewardIcon.gameObject.SetActive(true);
            }
            else
            {
                _rewardIcon.gameObject.SetActive(false);
            }
        }
        if (_rewardNameText != null)
        {
            _rewardNameText.text = q.rewardItem != null
                ? $"{q.rewardItem.displayName}  x{q.rewardItemAmount}  [{GameLocalization.TierName(q.rewardItem.tier)}]"
                : GameLocalization.T("Gold & Experience Reward", "รางวัลเงินทองและค่าประสบการณ์");
            _rewardNameText.color = q.rewardItem != null ? GrimoireTheme.GetInkTierColor(q.rewardItem.tier) : GrimoireTheme.InkPrimary;
        }
        if (_rewardSubText != null)
        {
            var parts = new List<string>(2);
            if (q.rewardExp > 0) parts.Add($"+{q.rewardExp:N0} EXP");
            if (q.rewardGold > 0) parts.Add(GameLocalization.Tf("+{0:N0} Gold", "+{0:N0} ทอง", q.rewardGold));
            _rewardSubText.text = parts.Count > 0 ? string.Join("   •   ", parts) : GameLocalization.T("Special Quest Reward", "ของรางวัลภารกิจพิเศษ");
        }

        if (_trackMapBtn != null) _trackMapBtn.interactable = true;
        bool canAbandon = prog.status == QuestStatus.InProgress || prog.status == QuestStatus.ReadyToTurnIn;
        if (_abandonBtn != null) _abandonBtn.gameObject.SetActive(canAbandon);

        if (_feedbackText != null)
        {
            _feedbackText.text = !unlocked
                ? GameLocalization.T("Finish the previous quest in this NPC's chain to unlock.", "ทำภารกิจก่อนหน้าของ NPC คนนี้ให้เสร็จก่อนเพื่อปลดล็อก")
                : (prog.status == QuestStatus.NotStarted
                    ? GameLocalization.T("Walk to the NPC and press [G] to accept this quest.", "เดินไปหา NPC แล้วกด [G] เพื่อรับภารกิจนี้")
                    : (prog.status == QuestStatus.ReadyToTurnIn
                        ? GameLocalization.T("Objective complete! Return to the NPC and press [G] to turn in.", "ทำเป้าหมายครบแล้ว! กลับไปหา NPC แล้วกด [G] เพื่อส่งภารกิจ")
                        : GameLocalization.T("Use 'Track NPC on Map' to place a glowing directional pin.", "กด 'ปักหมุดหา NPC' เพื่อสร้างหมุดนำทางบนหน้าจอและแผนที่")));
        }
    }

    private void OnTrackNpcOnMap()
    {
        if (_selectedNpc == null) return;
        var mm = MapManager.Instance;
        if (mm != null)
            mm.SetWaypoint(_selectedNpc.transform.position);
        PlayerStatusHud.Instance?.ShowToast(
            GameLocalization.Tf("Tracking {0} on Map & Compass!", "ปักหมุดนำทางไปยัง {0} แล้ว!", _selectedNpc.npcName),
            GrimoireTheme.BrassGoldBright, 2.5f);
        _onOpenWorldMap?.Invoke();
    }

    private void OnAbandonSelectedQuest()
    {
        var qm = QuestSystemManager.Instance;
        if (qm != null && qm.TryAbandonActiveQuest(out string title))
        {
            PlayerStatusHud.Instance?.ShowToast(
                GameLocalization.Tf("Abandoned quest: {0}", "ยกเลิกภารกิจ: {0}", title),
                new Color(1f, 0.55f, 0.45f), 2.5f);
            Refresh();
        }
    }

    private static int GetStatusSortOrder(QuestStatus st, bool unlocked)
    {
        if (st == QuestStatus.ReadyToTurnIn) return 0;
        if (st == QuestStatus.InProgress) return 1;
        if (st == QuestStatus.NotStarted) return unlocked ? 2 : 3;
        return 4;
    }

    private static string FormatStatusBadge(QuestStatus st, bool unlocked, out Color col)
    {
        if (st == QuestStatus.NotStarted && !unlocked)
        {
            col = GrimoireTheme.InkMuted;
            return GameLocalization.T("LOCKED", "ล็อกอยู่");
        }
        switch (st)
        {
            case QuestStatus.ReadyToTurnIn:
                col = GrimoireTheme.InkEmerald;
                return GameLocalization.T("READY TO TURN IN", "พร้อมส่งแล้ว");
            case QuestStatus.InProgress:
                col = GrimoireTheme.InkCrimson;
                return GameLocalization.T("IN PROGRESS", "กำลังดำเนินการ");
            case QuestStatus.Completed:
                col = GrimoireTheme.InkMuted;
                return GameLocalization.T("COMPLETED", "สำเร็จแล้ว");
            default:
                col = GrimoireTheme.InkGoldAccent;
                return GameLocalization.T("AVAILABLE", "รับภารกิจได้");
        }
    }

    // ------------------------------------------------------------------ Helpers

    private static Image MakeParchmentCard(Transform parent, string name, float x, float y, float w, float h, Color tint)
    {
        var img = MakeImage(parent, name, tint);
        GrimoireTheme.ApplySliced(img, GrimoireTheme.GetParchmentInsetSprite(), tint);
        img.raycastTarget = false;
        Place(img.rectTransform, x, y, w, h);
        return img;
    }

    private static void FillWithPadding(RectTransform rt, float pad)
    {
        rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one;
        rt.offsetMin = new Vector2(pad, pad); rt.offsetMax = new Vector2(-pad, -pad);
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
        GameLocalization.EnsureThaiVerticalSafe(t);
        return t;
    }

    private Button MakeWoodButton(Transform parent, string name, string label, float x, float y, float w, float h,
        UnityEngine.Events.UnityAction onClick, out Text labelOut)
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

        labelOut = MakeLabel(img.transform, "Text", label, 13, FontStyle.Bold, TextAnchor.MiddleCenter,
            GrimoireTheme.WaxSealText, 6f, 2f, w - 12f, h - 4f);
        UITheme.AddShadow(labelOut.gameObject, 1f);
        return btn;
    }
}
