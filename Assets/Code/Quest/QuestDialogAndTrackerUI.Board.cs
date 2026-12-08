using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

/// <summary>
/// หน้าต่างกระดานภารกิจ NPC แบบเลือกหลายเควสพร้อมกัน (Illuminated Grimoire — อิงธีมของ baseandbell-pixel 100%):
///   - ใช้ LeatherCover + ParchmentPage + Center Spine Gutter Shadow + WoodPlaque + WaxSeal + DividerGold + Wood SpriteSwap Buttons
///   - แบ่ง 2 หน้าแบบสมุดกางออก (Left Page: รายการภารกิจพร้อมตัวกรอง All / Available / Daily / Done + Brass Scrollbar,
///     Right Page: รายละเอียดภารกิจ + บทสนทนา NPC + หลอดความคืบหน้า + กรอบทองของรางวัล Item/EXP/Gold + ปุ่มรับ/ส่ง/ยกเลิกทันที)
///   - รับหรือส่งภารกิจหลายอันต่อเนื่องได้ในครั้งเดียวโดยไม่ต้องปิด-เปิดหน้าต่างใหม่ (รองรับสูงสุด 4 ภารกิจพร้อมกัน!)
///   - รองรับคีย์บอร์ดเต็มรูปแบบ: [↑/↓] เลือกแถว, [G/Space/Enter] รับหรือส่งภารกิจ, [Esc] ปิดหน้าต่าง
/// </summary>
public partial class QuestDialogAndTrackerUI
{
    private enum BoardFilterMode
    {
        All = 0,
        Actionable = 1,
        Daily = 2,
        Completed = 3
    }

    private static readonly Color DailyInkColor = new Color(0.32f, 0.16f, 0.54f, 1.0f);
    private static readonly Color DailyChipBg = new Color(0.89f, 0.84f, 0.96f, 0.96f);
    private static readonly Color MainChipBg = new Color(0.96f, 0.85f, 0.82f, 0.96f);
    private static readonly Color SideChipBg = new Color(0.96f, 0.91f, 0.78f, 0.96f);

    private GameObject _boardRoot;
    private Text _boardNpcNameText;
    private Text _boardSlotBadgeText;
    private Text _boardLeftHeaderText;
    private Text _boardLeftCountText;
    private Transform _boardListContent;
    private ScrollRect _boardScrollRect;
    private readonly List<GameObject> _boardRowObjects = new List<GameObject>(16);
    private readonly List<NpcQuestConfig> _boardFilteredQuests = new List<NpcQuestConfig>(16);

    private BoardFilterMode _boardFilter = BoardFilterMode.All;
    private readonly Button[] _filterButtons = new Button[4];
    private readonly Image[] _filterButtonBgs = new Image[4];
    private readonly Text[] _filterButtonTexts = new Text[4];

    private Text _boardRightHeaderText;
    private Text _boardRightStatusBadge;
    private Text _boardDetailCategoryText;
    private Image _boardDetailCategoryBg;
    private Text _boardDetailTitleText;
    private Text _boardDetailMetaText;
    private Text _boardDetailDialogText;
    private Text _boardDetailObjectiveHeader;
    private Text _boardDetailObjectiveText;
    private Image _boardDetailProgFill;
    private Text _boardDetailProgText;
    private Text _boardDetailRewardHeader;
    private Image _boardDetailRewardIcon;
    private Text _boardDetailRewardName;
    private Text _boardDetailRewardSub;
    private Text _boardFeedbackText;

    private Button _boardPrimaryBtn;
    private Image _boardPrimaryBtnBg;
    private Text _boardPrimaryBtnText;
    private Button _boardAbandonBtn;
    private Text _boardAbandonBtnText;
    private Button _boardCloseBtn;
    private Text _boardCloseBtnText;

    private NpcQuestConfig _boardSelectedQuest;
    private bool IsBoardOpen => _boardRoot != null && _boardRoot.activeSelf;

    /// <summary>เปิดหน้าต่างคุยกับ NPC: ถ้ามีหลายภารกิจเปิด Grimoire Multi-Quest Board, ถ้ามีภารกิจเดียวใช้ Dialog เดิม</summary>
    public void OpenNpc(QuestNPC npc)
    {
        if (npc == null) return;
        var all = npc.GetAllQuests();
        if (all.Count == 0) return;

        if (all.Count == 1)
        {
            OpenDialog(npc, all[0]);
            return;
        }

        OpenMultiQuestBoard(npc);
    }

    public void OpenMultiQuestBoard(QuestNPC npc)
    {
        if (npc == null || _boardRoot == null) return;

        bool wasOpen = IsDialogOpen;
        if (_dialogPanel != null && _dialogPanel.activeSelf)
            _dialogPanel.SetActive(false);

        _activeNpc = npc;
        _activeQuest = npc.quest;
        _boardSelectedQuest = null;
        _boardFilter = BoardFilterMode.All;
        _openedAtTime = Time.unscaledTime;

        if (_boardFeedbackText != null)
            _boardFeedbackText.text = "";

        _boardRoot.SetActive(true);
        if (!wasOpen)
            GameplayInput.PushBlocker("QuestDialog");

        GameAudioManager.Play(GameSfxCue.UiOpen);
        RefreshBoardView();
        if (_boardScrollRect != null)
            _boardScrollRect.verticalNormalizedPosition = 1f;
    }

    private void CloseBoardInternal()
    {
        if (_boardRoot != null && _boardRoot.activeSelf)
            _boardRoot.SetActive(false);
        _boardSelectedQuest = null;
    }

    private void HandleBoardKeyboardInput()
    {
        var kb = Keyboard.current;
        if (kb == null) return;

        if (kb.escapeKey.wasPressedThisFrame)
        {
            GameplayInput.MarkEscapeConsumed();
            CloseDialog();
            return;
        }

        if (_boardFilteredQuests.Count > 0)
        {
            int curIdx = _boardSelectedQuest != null ? _boardFilteredQuests.IndexOf(_boardSelectedQuest) : 0;
            if (curIdx < 0) curIdx = 0;

            if (kb.downArrowKey.wasPressedThisFrame)
            {
                int next = (curIdx + 1) % _boardFilteredQuests.Count;
                SelectBoardQuest(_boardFilteredQuests[next]);
                return;
            }
            if (kb.upArrowKey.wasPressedThisFrame)
            {
                int prev = (curIdx - 1 + _boardFilteredQuests.Count) % _boardFilteredQuests.Count;
                SelectBoardQuest(_boardFilteredQuests[prev]);
                return;
            }
        }

        if (kb[InteractionManager.NpcTalkKey].wasPressedThisFrame ||
            kb.spaceKey.wasPressedThisFrame ||
            kb.enterKey.wasPressedThisFrame ||
            kb.numpadEnterKey.wasPressedThisFrame)
        {
            OnClickBoardPrimaryAction();
        }
    }

    private void SelectBoardQuest(NpcQuestConfig cfg)
    {
        if (cfg == null) return;
        _boardSelectedQuest = cfg;
        _activeQuest = cfg;
        if (_boardFeedbackText != null) _boardFeedbackText.text = "";
        GameAudioManager.Play(GameSfxCue.UiClick);
        RefreshBoardView();
    }

    private void SetBoardFilter(BoardFilterMode mode)
    {
        if (_boardFilter == mode) return;
        _boardFilter = mode;
        GameAudioManager.Play(GameSfxCue.UiClick);
        RefreshBoardView();
        if (_boardScrollRect != null)
            _boardScrollRect.verticalNormalizedPosition = 1f;
    }

    private void RefreshBoardView()
    {
        if (_activeNpc == null || _boardRoot == null || !_boardRoot.activeSelf) return;

        var qm = QuestSystemManager.EnsureExists();
        var allQuests = _activeNpc.GetAllQuests();

        // อัปเดตหัวป้ายไม้และจำนวนช่องเควสต์ที่เปิดรับอยู่
        int activeTotal = qm.GetActiveQuestCount();
        if (_boardNpcNameText != null)
            _boardNpcNameText.text = string.IsNullOrWhiteSpace(_activeNpc.npcName) ? "Quest Giver" : _activeNpc.npcName;
        if (_boardSlotBadgeText != null)
        {
            _boardSlotBadgeText.text = GameLocalization.Tf(
                "ACTIVE QUESTS: {0} / {1}",
                "ภารกิจที่รับไว้: {0} / {1}",
                activeTotal, QuestSystemManager.MaxActiveQuests);
            _boardSlotBadgeText.color = activeTotal >= QuestSystemManager.MaxActiveQuests
                ? new Color(1.0f, 0.68f, 0.56f, 1f)
                : GrimoireTheme.BrassGoldBright;
        }

        if (_boardLeftHeaderText != null)
            _boardLeftHeaderText.text = GameLocalization.T("QUEST BOARD", "กระดานภารกิจ");
        if (_boardRightHeaderText != null)
            _boardRightHeaderText.text = GameLocalization.T("QUEST DETAILS", "รายละเอียดภารกิจ");
        if (_boardDetailObjectiveHeader != null)
            _boardDetailObjectiveHeader.text = GameLocalization.T("OBJECTIVE & PROGRESS", "เป้าหมายและความคืบหน้า");
        if (_boardDetailRewardHeader != null)
            _boardDetailRewardHeader.text = GameLocalization.T("COMPLETION REWARDS", "ของรางวัลเมื่อสำเร็จ");
        if (_boardCloseBtnText != null)
            _boardCloseBtnText.text = GameLocalization.T("Close  [Esc]", "ปิด  [Esc]");
        if (_boardAbandonBtnText != null)
            _boardAbandonBtnText.text = GameLocalization.T("Abandon", "ยกเลิกเควส");

        // อัปเดตป้ายตัวกรองทั้ง 4 หมวด
        RefreshFilterChips(qm, allQuests);

        // คัดกรองและเรียงลำดับ: พร้อมส่ง -> กำลังทำ -> รับได้ (Daily / Main / Side) -> Daily ทำแล้ววันนี้ -> ล็อก -> สำเร็จแล้ว
        _boardFilteredQuests.Clear();
        for (int i = 0; i < allQuests.Count; i++)
        {
            var cfg = allQuests[i];
            if (cfg == null) continue;
            if (!MatchesBoardFilter(qm, cfg, _boardFilter)) continue;
            _boardFilteredQuests.Add(cfg);
        }

        _boardFilteredQuests.Sort((a, b) =>
        {
            int pa = GetBoardQuestSortOrder(qm, a);
            int pb = GetBoardQuestSortOrder(qm, b);
            if (pa != pb) return pa.CompareTo(pb);
            int idxA = allQuests.IndexOf(a);
            int idxB = allQuests.IndexOf(b);
            return idxA.CompareTo(idxB);
        });

        _activeNpc.CountQuestStates(out int readyCnt, out int availCnt, out int activeCnt);
        if (_boardLeftCountText != null)
        {
            _boardLeftCountText.text = readyCnt > 0
                ? GameLocalization.Tf("{0} Ready  •  {1} Avail", "พร้อมส่ง {0}  •  รับได้ {1}", readyCnt, availCnt)
                : GameLocalization.Tf("{0} Available  •  {1} Active", "รับได้ {0}  •  กำลังทำ {1}", availCnt, activeCnt);
        }

        // คงเควสต์ที่เลือกไว้เดิมถ้ายังอยู่ในรายการหลังกรอง มิฉะนั้นเลือกเควสต์แรก
        if (_boardSelectedQuest == null || !_boardFilteredQuests.Contains(_boardSelectedQuest))
        {
            _boardSelectedQuest = _boardFilteredQuests.Count > 0 ? _boardFilteredQuests[0] : null;
        }
        _activeQuest = _boardSelectedQuest;

        RebuildBoardRows(qm);
        RefreshBoardDetailPane(qm);
    }

    private void RefreshFilterChips(QuestSystemManager qm, List<NpcQuestConfig> allQuests)
    {
        int actionableCnt = 0;
        int dailyCnt = 0;
        int doneCnt = 0;
        for (int i = 0; i < allQuests.Count; i++)
        {
            var c = allQuests[i];
            if (c == null) continue;
            if (MatchesBoardFilter(qm, c, BoardFilterMode.Actionable)) actionableCnt++;
            if (MatchesBoardFilter(qm, c, BoardFilterMode.Daily)) dailyCnt++;
            if (MatchesBoardFilter(qm, c, BoardFilterMode.Completed)) doneCnt++;
        }

        string[] labels =
        {
            GameLocalization.Tf("All ({0})", "ทั้งหมด ({0})", allQuests.Count),
            GameLocalization.Tf("Open ({0})", "รับ/ส่ง ({0})", actionableCnt),
            GameLocalization.Tf("Daily ({0})", "รายวัน ({0})", dailyCnt),
            GameLocalization.Tf("Done ({0})", "สำเร็จ ({0})", doneCnt)
        };

        for (int i = 0; i < 4; i++)
        {
            bool active = (int)_boardFilter == i;
            if (_filterButtonTexts[i] != null)
            {
                _filterButtonTexts[i].text = labels[i];
                _filterButtonTexts[i].color = active ? GrimoireTheme.InkCrimson : GrimoireTheme.InkSecondary;
            }
            if (_filterButtonBgs[i] != null)
            {
                _filterButtonBgs[i].color = active
                    ? new Color(1.00f, 0.94f, 0.76f, 1f)
                    : new Color(0.90f, 0.85f, 0.76f, 0.88f);
            }
        }
    }

    private static bool MatchesBoardFilter(QuestSystemManager qm, NpcQuestConfig cfg, BoardFilterMode mode)
    {
        if (mode == BoardFilterMode.All) return true;
        var prog = qm.GetProgress(cfg);
        bool unlocked = qm.IsQuestUnlocked(cfg);
        bool dailyDoneToday = cfg.isDailyBounty && qm.IsDailyBountyCompletedToday(cfg);

        switch (mode)
        {
            case BoardFilterMode.Actionable:
                return prog.status == QuestStatus.ReadyToTurnIn
                    || prog.status == QuestStatus.InProgress
                    || (prog.status == QuestStatus.NotStarted && unlocked && !dailyDoneToday);
            case BoardFilterMode.Daily:
                return cfg.isDailyBounty;
            case BoardFilterMode.Completed:
                return prog.status == QuestStatus.Completed || dailyDoneToday;
            default:
                return true;
        }
    }

    private static int GetBoardQuestSortOrder(QuestSystemManager qm, NpcQuestConfig cfg)
    {
        var prog = qm.GetProgress(cfg);
        bool unlocked = qm.IsQuestUnlocked(cfg);
        bool dailyDoneToday = cfg.isDailyBounty && qm.IsDailyBountyCompletedToday(cfg);

        if (prog.status == QuestStatus.ReadyToTurnIn) return 0;
        if (prog.status == QuestStatus.InProgress) return 1;
        if (prog.status == QuestStatus.NotStarted && unlocked && !dailyDoneToday)
        {
            // จัดให้ Daily Bounty ที่ยังไม่ได้ทำเด่นขึ้นมาพร้อม Main/Side ที่รับได้
            return cfg.isDailyBounty ? 2 : 3;
        }
        if (dailyDoneToday) return 4;
        if (!unlocked) return 5;
        return 6;
    }

    private void RebuildBoardRows(QuestSystemManager qm)
    {
        for (int i = 0; i < _boardRowObjects.Count; i++)
        {
            if (_boardRowObjects[i] != null) Destroy(_boardRowObjects[i]);
        }
        _boardRowObjects.Clear();

        if (_boardListContent == null) return;

        if (_boardFilteredQuests.Count == 0)
        {
            var emptyGo = new GameObject("EmptyRow", typeof(RectTransform), typeof(LayoutElement));
            emptyGo.transform.SetParent(_boardListContent, false);
            emptyGo.GetComponent<LayoutElement>().preferredHeight = 84f;
            _boardRowObjects.Add(emptyGo);

            MakeBoardInkText(emptyGo.transform, "EmptyTxt",
                GameLocalization.T("No quests in this category.", "ไม่มีภารกิจในหมวดนี้"),
                13, FontStyle.Italic, TextAnchor.MiddleCenter, GrimoireTheme.InkMuted, 12f, 16f, 384f, 52f);
            return;
        }

        for (int i = 0; i < _boardFilteredQuests.Count; i++)
        {
            var cfg = _boardFilteredQuests[i];
            var prog = qm.GetProgress(cfg);
            bool unlocked = qm.IsQuestUnlocked(cfg);
            bool dailyDoneToday = cfg.isDailyBounty && qm.IsDailyBountyCompletedToday(cfg);
            bool selected = cfg == _boardSelectedQuest;

            var rowGo = new GameObject($"NpcQuestRow_{i}", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Button), typeof(LayoutElement));
            rowGo.transform.SetParent(_boardListContent, false);
            rowGo.GetComponent<LayoutElement>().preferredHeight = 76f;
            _boardRowObjects.Add(rowGo);

            var bg = rowGo.GetComponent<Image>();
            Color rowTint = selected
                ? new Color(1.00f, 0.94f, 0.76f, 1f)
                : ((unlocked && !dailyDoneToday && prog.status != QuestStatus.Completed)
                    ? new Color(0.95f, 0.91f, 0.84f, 0.94f)
                    : new Color(0.86f, 0.82f, 0.76f, 0.80f));
            GrimoireTheme.ApplySliced(bg, GrimoireTheme.GetParchmentInsetSprite(), rowTint);

            var btn = rowGo.GetComponent<Button>();
            btn.targetGraphic = bg;
            NpcQuestConfig captured = cfg;
            btn.onClick.AddListener(() => SelectBoardQuest(captured));

            // แถบหมวดหมู่ด้านซ้ายบน ([MAIN] / [SIDE] / [DAILY])
            var cat = QuestSystemManager.ResolveQuestCategory(cfg);
            FormatCategoryTag(cat, out string catLabel, out Color catInk, out Color catBg);
            var tagImg = MakeImage(rowGo.transform, "CatTag", catBg);
            GrimoireTheme.ApplySliced(tagImg, GrimoireTheme.GetParchmentInsetSprite(), catBg);
            tagImg.raycastTarget = false;
            PlaceTopLeft(tagImg.rectTransform, 10f, 9f, 54f, 20f);
            MakeBoardInkText(tagImg.transform, "CatTxt", catLabel, 10, FontStyle.Bold, TextAnchor.MiddleCenter, catInk, 0f, -1f, 54f, 20f);

            // ชื่อภารกิจ (ตัดแท็กซ้ำเช่น [Side]/[DAILY] ออกเพื่อความสะอาดอ่านง่าย)
            string cleanTitle = StripPrefixTag(cfg.questTitle);
            MakeBoardInkText(rowGo.transform, "Title", cleanTitle, 15, FontStyle.Bold, TextAnchor.MiddleLeft,
                selected ? GrimoireTheme.InkCrimson : (unlocked ? GrimoireTheme.InkPrimary : GrimoireTheme.InkMuted),
                70f, 6f, 206f, 26f);

            // ป้ายสถานะมุมขวาบน (ยึดขอบขวาของแถวเพื่อให้มีระยะหายใจ 12px ไม่ตกขอบเด็ดขาด)
            string statusLabel = FormatBoardStatusBadge(prog.status, unlocked, dailyDoneToday, out Color statusCol);
            var badgeTxt = MakeText(rowGo.transform, "Badge", statusLabel, 13, FontStyle.Bold, TextAnchor.MiddleRight, statusCol);
            RemoveShadowForInk(badgeTxt.gameObject);
            GameLocalization.EnsureThaiVerticalSafe(badgeTxt);
            PlaceTopRight(badgeTxt.rectTransform, 12f, 6f, 108f, 26f);

            // บรรทัดล่าง: เป้าหมาย/ความคืบหน้า + รางวัล EXP/Gold ย่อ
            string subLeft;
            if (!unlocked)
                subLeft = GameLocalization.T("Complete prior quest", "จบภารกิจก่อนหน้า");
            else if (dailyDoneToday)
                subLeft = GameLocalization.T("Resets 00:00 UTC", "รีเซ็ต 07:00 น.");
            else if (prog.status == QuestStatus.Completed)
                subLeft = GameLocalization.T("Completed", "สำเร็จแล้ว");
            else if (prog.status == QuestStatus.ReadyToTurnIn)
                subLeft = GameLocalization.Tf("Ready! ({0}/{1})", "ครบแล้ว! ({0}/{1})", prog.currentKills, cfg.requiredKillCount);
            else if (prog.status == QuestStatus.InProgress)
                subLeft = $"{cfg.GetTargetDisplayName()}: {prog.currentKills}/{cfg.requiredKillCount}";
            else
                subLeft = $"Lv.{Mathf.Max(1, cfg.recommendedLevel)}+  •  {cfg.GetTargetDisplayName()} x{cfg.requiredKillCount}";

            MakeBoardInkText(rowGo.transform, "SubLeft", subLeft, 13, FontStyle.Bold, TextAnchor.MiddleLeft,
                GrimoireTheme.InkPrimary, 12f, 40f, 224f, 26f);

            string rewPreview = FormatCompactReward(cfg);
            var rewTxt = MakeText(rowGo.transform, "SubRight", rewPreview, 13, FontStyle.Bold, TextAnchor.MiddleRight, GrimoireTheme.InkGoldAccent);
            RemoveShadowForInk(rewTxt.gameObject);
            GameLocalization.EnsureThaiVerticalSafe(rewTxt);
            PlaceTopRight(rewTxt.rectTransform, 12f, 40f, 146f, 26f);
        }
    }

    private void RefreshBoardDetailPane(QuestSystemManager qm)
    {
        var cfg = _boardSelectedQuest;
        if (cfg == null)
        {
            if (_boardRightStatusBadge != null) _boardRightStatusBadge.text = "";
            if (_boardDetailTitleText != null) _boardDetailTitleText.text = GameLocalization.T("Select a quest on the left", "เลือกภารกิจจากรายการด้านซ้าย");
            if (_boardDetailMetaText != null) _boardDetailMetaText.text = "";
            if (_boardDetailDialogText != null) _boardDetailDialogText.text = "";
            if (_boardDetailObjectiveText != null) _boardDetailObjectiveText.text = "";
            if (_boardDetailProgFill != null) _boardDetailProgFill.rectTransform.anchorMax = new Vector2(0f, 1f);
            if (_boardDetailProgText != null) _boardDetailProgText.text = "";
            if (_boardDetailRewardIcon != null) _boardDetailRewardIcon.gameObject.SetActive(false);
            if (_boardDetailRewardName != null) _boardDetailRewardName.text = "";
            if (_boardDetailRewardSub != null) _boardDetailRewardSub.text = "";
            if (_boardPrimaryBtn != null) _boardPrimaryBtn.interactable = false;
            if (_boardPrimaryBtnText != null) _boardPrimaryBtnText.text = "-";
            if (_boardAbandonBtn != null) _boardAbandonBtn.gameObject.SetActive(false);
            return;
        }

        var prog = qm.GetProgress(cfg);
        bool unlocked = qm.IsQuestUnlocked(cfg);
        bool dailyDoneToday = cfg.isDailyBounty && qm.IsDailyBountyCompletedToday(cfg);

        // สถานะมุมขวาบน
        if (_boardRightStatusBadge != null)
        {
            _boardRightStatusBadge.text = FormatBoardStatusBadge(prog.status, unlocked, dailyDoneToday, out Color stCol);
            _boardRightStatusBadge.color = stCol;
        }

        // หมวดหมู่ & ชื่อภารกิจ
        var cat = QuestSystemManager.ResolveQuestCategory(cfg);
        FormatCategoryTag(cat, out string catLabel, out Color catInk, out Color catBg);
        if (_boardDetailCategoryBg != null) _boardDetailCategoryBg.color = catBg;
        if (_boardDetailCategoryText != null)
        {
            _boardDetailCategoryText.text = catLabel;
            _boardDetailCategoryText.color = catInk;
        }
        if (_boardDetailTitleText != null)
            _boardDetailTitleText.text = StripPrefixTag(cfg.questTitle);

        string zonePart = !string.IsNullOrWhiteSpace(cfg.targetZoneHint) ? $"   •   {cfg.targetZoneHint}" : "";
        string dailyHint = cfg.isDailyBounty ? GameLocalization.T("   •   Resets 00:00 UTC", "   •   รีเซ็ตรายวัน 07:00 น.") : "";
        if (_boardDetailMetaText != null)
            _boardDetailMetaText.text = $"Lv.{Mathf.Max(1, cfg.recommendedLevel)}+{zonePart}{dailyHint}";

        // บทสนทนา NPC ตามสถานะปัจจุบัน (แยก EN/TH 100% ไม่มีภาษาไทยหลุดเมื่อตั้งเป็นอังกฤษ!)
        string[] lines = cfg.GetLocalizedDialogLines(prog.status);
        string dialogLine = (lines != null && lines.Length > 0)
            ? string.Join("\n", lines)
            : (prog.status == QuestStatus.ReadyToTurnIn
                ? GameLocalization.T("Excellent work! Claim your reward below.", "ยอดเยี่ยมมาก! กดรับของรางวัลได้เลย")
                : GameLocalization.Tf("Help defeat {0} ({1} total) in this frontier.", "ช่วยข้ากำจัด {0} จำนวน {1} ตัวที!", cfg.GetTargetDisplayName(), cfg.requiredKillCount));
        if (_boardDetailDialogText != null)
        {
            _boardDetailDialogText.fontSize = 15;
            _boardDetailDialogText.fontStyle = FontStyle.Normal;
            _boardDetailDialogText.color = GrimoireTheme.InkPrimary;
            _boardDetailDialogText.text = $"\"{dialogLine}\"";
        }

        // เป้าหมาย + หลอดความคืบหน้า
        if (_boardDetailObjectiveText != null)
        {
            if (!unlocked)
            {
                _boardDetailObjectiveText.text = GameLocalization.T(
                    "Locked — Complete the previous campaign quest first.",
                    "ยังล็อกอยู่ — กรุณาทำภารกิจหลักก่อนหน้าให้สำเร็จก่อน");
                _boardDetailObjectiveText.color = GrimoireTheme.InkMuted;
            }
            else if (dailyDoneToday)
            {
                _boardDetailObjectiveText.text = GameLocalization.T(
                    "Daily Bounty completed today! Come back after 00:00 UTC.",
                    "ทำภารกิจรายวันนี้ครบแล้ว! กลับมาทำรอบใหม่หลัง 07:00 น. พรุ่งนี้");
                _boardDetailObjectiveText.color = GrimoireTheme.InkEmerald;
            }
            else if (prog.status == QuestStatus.ReadyToTurnIn)
            {
                _boardDetailObjectiveText.text = GameLocalization.Tf(
                    "Objective Complete! Defeated {0} ({1} / {2})",
                    "ทำภารกิจครบแล้ว! กำจัด {0} ({1} / {2})",
                    cfg.GetTargetDisplayName(), prog.currentKills, cfg.requiredKillCount);
                _boardDetailObjectiveText.color = GrimoireTheme.InkEmerald;
            }
            else
            {
                _boardDetailObjectiveText.text = GameLocalization.Tf(
                    "Defeat {0}:  {1} / {2}",
                    "กำจัด {0}:  {1} / {2}",
                    cfg.GetTargetDisplayName(), prog.currentKills, cfg.requiredKillCount);
                _boardDetailObjectiveText.color = GrimoireTheme.InkPrimary;
            }
        }

        float frac = cfg.requiredKillCount > 0 ? Mathf.Clamp01(prog.currentKills / (float)cfg.requiredKillCount) : 1f;
        if (prog.status == QuestStatus.Completed || dailyDoneToday) frac = 1f;
        if (!unlocked) frac = 0f;
        if (_boardDetailProgFill != null)
        {
            _boardDetailProgFill.rectTransform.anchorMax = new Vector2(frac, 1f);
            _boardDetailProgFill.color = frac >= 1f ? GrimoireTheme.InkEmerald : GrimoireTheme.BrassGold;
        }
        if (_boardDetailProgText != null)
        {
            _boardDetailProgText.text = !unlocked
                ? GameLocalization.T("LOCKED", "ล็อกอยู่")
                : (dailyDoneToday
                    ? GameLocalization.T("DONE TODAY", "ครบแล้ววันนี้")
                    : (prog.status == QuestStatus.Completed
                        ? GameLocalization.T("COMPLETED", "สำเร็จแล้ว")
                        : $"{prog.currentKills} / {cfg.requiredKillCount}   ({Mathf.RoundToInt(frac * 100f)}%)"));
        }

        // กล่องของรางวัล (ไอเทมตรงคลาส + EXP + Gold #5)
        ItemData displayReward = ItemRegistry.ResolveClassMatchedReward(cfg.rewardItem);
        if (_boardDetailRewardIcon != null)
        {
            if (displayReward != null)
            {
                _boardDetailRewardIcon.sprite = HudIcons.GetForItem(displayReward);
                _boardDetailRewardIcon.color = HudIcons.GetIconTintColor(displayReward);
                _boardDetailRewardIcon.gameObject.SetActive(true);
            }
            else
            {
                _boardDetailRewardIcon.gameObject.SetActive(false);
            }
        }

        if (_boardDetailRewardName != null)
        {
            _boardDetailRewardName.text = displayReward != null
                ? $"{displayReward.displayName}  x{cfg.rewardItemAmount}  [{GameLocalization.TierName(displayReward.tier)}]"
                : GameLocalization.T("Gold & Experience Bounty", "รางวัลเงินทองและค่าประสบการณ์");
            _boardDetailRewardName.color = displayReward != null
                ? GrimoireTheme.GetInkTierColor(displayReward.tier)
                : GrimoireTheme.InkPrimary;
        }

        if (_boardDetailRewardSub != null)
        {
            var parts = new List<string>(2);
            if (cfg.rewardExp > 0) parts.Add($"+{cfg.rewardExp:N0} EXP");
            if (cfg.rewardGold > 0) parts.Add(GameLocalization.Tf("+{0:N0} Gold", "+{0:N0} ทอง", cfg.rewardGold));
            _boardDetailRewardSub.text = parts.Count > 0
                ? string.Join("   •   ", parts)
                : GameLocalization.T("Special Frontier Reward", "ของรางวัลภารกิจพิเศษ");
        }

        // ปุ่มดำเนินการด้านล่าง
        bool canAbandon = prog.status == QuestStatus.InProgress || prog.status == QuestStatus.ReadyToTurnIn;
        if (_boardAbandonBtn != null) _boardAbandonBtn.gameObject.SetActive(canAbandon);

        if (_boardPrimaryBtn != null && _boardPrimaryBtnText != null)
        {
            if (prog.status == QuestStatus.ReadyToTurnIn)
            {
                _boardPrimaryBtn.interactable = true;
                _boardPrimaryBtnText.text = GameLocalization.T("Claim Reward  [G]", "รับของรางวัล  [G]");
                _boardPrimaryBtnText.color = new Color(0.55f, 1.0f, 0.72f, 1f);
            }
            else if (prog.status == QuestStatus.InProgress)
            {
                _boardPrimaryBtn.interactable = false;
                _boardPrimaryBtnText.text = GameLocalization.T("In Progress", "กำลังดำเนินการ");
                _boardPrimaryBtnText.color = GrimoireTheme.ParchmentMid;
            }
            else if (!unlocked)
            {
                _boardPrimaryBtn.interactable = false;
                _boardPrimaryBtnText.text = GameLocalization.T("Locked", "ยังไม่ปลดล็อก");
                _boardPrimaryBtnText.color = GrimoireTheme.ParchmentMid;
            }
            else if (dailyDoneToday)
            {
                _boardPrimaryBtn.interactable = false;
                _boardPrimaryBtnText.text = GameLocalization.T("Done Today", "ครบแล้ววันนี้");
                _boardPrimaryBtnText.color = GrimoireTheme.ParchmentMid;
            }
            else if (prog.status == QuestStatus.Completed && !cfg.isRepeatable)
            {
                _boardPrimaryBtn.interactable = false;
                _boardPrimaryBtnText.text = GameLocalization.T("Completed", "สำเร็จแล้ว");
                _boardPrimaryBtnText.color = GrimoireTheme.ParchmentMid;
            }
            else if (!qm.CanAcceptMoreQuests)
            {
                _boardPrimaryBtn.interactable = false;
                _boardPrimaryBtnText.text = GameLocalization.Tf(
                    "Quest Log Full ({0}/{1})",
                    "ภารกิจเต็ม ({0}/{1})",
                    qm.GetActiveQuestCount(), QuestSystemManager.MaxActiveQuests);
                _boardPrimaryBtnText.color = new Color(1.0f, 0.72f, 0.64f, 1f);
            }
            else
            {
                _boardPrimaryBtn.interactable = true;
                _boardPrimaryBtnText.text = GameLocalization.T("Accept Quest  [G]", "รับภารกิจนี้  [G]");
                _boardPrimaryBtnText.color = GrimoireTheme.BrassGoldBright;
            }
        }
    }

    private void OnClickBoardPrimaryAction()
    {
        if (_activeNpc == null || _boardSelectedQuest == null) return;
        var qm = QuestSystemManager.EnsureExists();
        var cfg = _boardSelectedQuest;
        var prog = qm.GetProgress(cfg);

        if (prog.status == QuestStatus.ReadyToTurnIn)
        {
            if (qm.TryTurnInQuest(cfg, out string err))
            {
                _activeNpc.PlayNpcAnimation(cfg.completeAnimationTrigger);
                SetBoardFeedback(
                    GameLocalization.Tf("Completed: {0}!", "ส่งภารกิจสำเร็จ: {0}!", StripPrefixTag(cfg.questTitle)),
                    GrimoireTheme.InkEmerald);
                // คงหน้าต่างไว้ให้รับเควสต์ถัดไปหรือส่งเควสต์อื่นต่อได้ทันที!
                RefreshBoardView();
            }
            else
            {
                SetBoardFeedback(err, GrimoireTheme.InkCrimson);
            }
        }
        else if (prog.status == QuestStatus.NotStarted || (prog.status == QuestStatus.Completed && cfg.isRepeatable))
        {
            if (qm.TryAcceptQuest(cfg, out string err))
            {
                _activeNpc.PlayNpcAnimation(cfg.acceptAnimationTrigger);
                SetBoardFeedback(
                    GameLocalization.Tf("Accepted: {0} ({1}/{2})", "รับภารกิจแล้ว: {0} ({1}/{2})",
                        StripPrefixTag(cfg.questTitle), qm.GetActiveQuestCount(), QuestSystemManager.MaxActiveQuests),
                    GrimoireTheme.InkEmerald);
                // เลือกเควสต์ถัดไปที่รับได้อัตโนมัติ หรือคงหน้าต่างไว้ให้กดรับ Daily/Side เพิ่มได้ทันที!
                RefreshBoardView();
            }
            else
            {
                SetBoardFeedback(err, GrimoireTheme.InkCrimson);
            }
        }
    }

    private void OnClickBoardAbandon()
    {
        if (_boardSelectedQuest == null) return;
        var qm = QuestSystemManager.EnsureExists();
        string title = StripPrefixTag(_boardSelectedQuest.questTitle);
        if (qm.TryAbandonQuest(_boardSelectedQuest, out string err))
        {
            SetBoardFeedback(
                GameLocalization.Tf("Abandoned: {0}", "ยกเลิกภารกิจแล้ว: {0}", title),
                GrimoireTheme.InkCrimson);
            RefreshBoardView();
        }
        else if (!string.IsNullOrEmpty(err))
        {
            SetBoardFeedback(err, GrimoireTheme.InkCrimson);
        }
    }

    private void SetBoardFeedback(string message, Color color)
    {
        if (_boardFeedbackText == null) return;
        _boardFeedbackText.text = message ?? "";
        _boardFeedbackText.color = color;
    }

    // ------------------------------------------------------------------ Build Grimoire Multi-Quest Board UI (baseandbell Theme)

    private void BuildMultiQuestBoardUI(Transform parent)
    {
        // ฉากหลังมืดโปร่งแสงแบบโต๊ะสมุด Grimoire (กดพื้นที่ว่างด้านนอกเพื่อปิดได้)
        var scrim = MakeImage(parent, "NpcQuestBoardScrim", GrimoireTheme.DeskScrim);
        Stretch(scrim.rectTransform, 0f);
        var scrimBtn = scrim.gameObject.AddComponent<Button>();
        scrimBtn.transition = Selectable.Transition.None;
        scrimBtn.onClick.AddListener(CloseDialog);
        _boardRoot = scrim.gameObject;

        // ปกหนังกรอบนอกขนาด 1048x636 กลางจอ (ธีม Illuminated Grimoire ของ baseandbell)
        var cover = MakeImage(scrim.transform, "GrimoireBoardCover", Color.white);
        GrimoireTheme.ApplySliced(cover, GrimoireTheme.GetLeatherCoverSprite(), Color.white);
        UITheme.AddShadow(cover.gameObject, 6f);
        var coverRt = cover.rectTransform;
        coverRt.anchorMin = coverRt.anchorMax = coverRt.pivot = new Vector2(0.5f, 0.5f);
        coverRt.anchoredPosition = new Vector2(0f, -6f);
        coverRt.sizeDelta = new Vector2(1048f, 636f);

        // หน้ากระดาษพาร์ชเมนต์กางคู่ด้านใน
        var page = MakeImage(coverRt, "GrimoireBoardParchment", Color.white);
        GrimoireTheme.ApplySliced(page, GrimoireTheme.GetParchmentPageSprite(), Color.white);
        Stretch(page.rectTransform, 22f);

        // เงาสันพับกลางสมุด (แบ่งหน้าซ้าย 452px และหน้าขวา 504px)
        var spine = MakeImage(page.rectTransform, "CenterSpineShadow", Color.white);
        spine.sprite = GrimoireTheme.GetBookSpineShadowSprite();
        spine.raycastTarget = false;
        var spineRt = spine.rectTransform;
        spineRt.anchorMin = new Vector2(0f, 0f);
        spineRt.anchorMax = new Vector2(0f, 1f);
        spineRt.pivot = new Vector2(0.5f, 0.5f);
        spineRt.anchoredPosition = new Vector2(466f, 0f);
        spineRt.sizeDelta = new Vector2(42f, -16f);

        // ป้ายชื่อไม้ขอบทองด้านบน (NPC Name + ช่องรับภารกิจ)
        var plaque = MakeImage(coverRt, "NpcNameWoodPlaque", Color.white);
        GrimoireTheme.ApplySliced(plaque, GrimoireTheme.GetWoodPlaqueSprite(), Color.white);
        plaque.raycastTarget = false;
        UITheme.AddShadow(plaque.gameObject, 3f);
        var pRt = plaque.rectTransform;
        pRt.anchorMin = pRt.anchorMax = pRt.pivot = new Vector2(0.5f, 1f);
        pRt.anchoredPosition = new Vector2(0f, 14f);
        pRt.sizeDelta = new Vector2(580f, 54f);

        _boardNpcNameText = MakeText(pRt, "BoardNpcName", "Village Elder", 21, FontStyle.Bold, TextAnchor.MiddleLeft, GrimoireTheme.BrassGoldBright);
        GameLocalization.EnsureThaiVerticalSafe(_boardNpcNameText);
        PlaceTopLeft(_boardNpcNameText.rectTransform, 28f, 6f, 300f, 38f);

        _boardSlotBadgeText = MakeText(pRt, "BoardSlotBadge", "ACTIVE QUESTS: 0 / 4", 13, FontStyle.Bold, TextAnchor.MiddleRight, GrimoireTheme.BrassGoldBright);
        GameLocalization.EnsureThaiVerticalSafe(_boardSlotBadgeText);
        PlaceTopRight(_boardSlotBadgeText.rectTransform, 28f, 8f, 228f, 38f);

        // ปุ่มปิดวงกลมทอง/แดง มุมขวาบน (Grimoire_BtnCloseGold / Red)
        var closeIconGo = new GameObject("BoardCloseIconBtn", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Button));
        closeIconGo.transform.SetParent(coverRt, false);
        var closeIconImg = closeIconGo.GetComponent<Image>();
        var closeIconBtn = closeIconGo.GetComponent<Button>();
        PlaceTopRight((RectTransform)closeIconGo.transform, -10f, -10f, 44f, 44f);
        GrimoireTheme.ApplyCloseIconButton(closeIconBtn, closeIconImg);
        closeIconBtn.onClick.AddListener(CloseDialog);

        // ตราประทับครั่งประดับมุมขวาบนบนหน้าพาร์ชเมนต์
        Sprite wax = GrimoireTheme.GetWaxSealSprite();
        if (wax != null)
        {
            var waxImg = MakeImage(page.rectTransform, "BoardWaxSeal", Color.white);
            waxImg.sprite = wax;
            waxImg.preserveAspect = true;
            waxImg.raycastTarget = false;
            PlaceTopRight(waxImg.rectTransform, 18f, 16f, 42f, 42f);
        }

        // ---------------- LEFT PAGE (x = 22, width = 426) ----------------
        var leftRoot = new GameObject("LeftQuestListPage", typeof(RectTransform));
        leftRoot.transform.SetParent(page.rectTransform, false);
        PlaceTopLeft((RectTransform)leftRoot.transform, 22f, 34f, 426f, 540f);

        _boardLeftHeaderText = MakeBoardInkText(leftRoot.transform, "LeftTitle", "QUEST BOARD", 17, FontStyle.Bold, TextAnchor.MiddleLeft,
            GrimoireTheme.InkCrimson, 4f, 2f, 200f, 26f);
        _boardLeftCountText = MakeBoardInkText(leftRoot.transform, "LeftCount", "", 11, FontStyle.Bold, TextAnchor.MiddleRight,
            GrimoireTheme.InkSecondary, 206f, 4f, 216f, 22f);

        // แถบตัวกรอง 4 ปุ่ม (All / Open / Daily / Done)
        float chipW = 102f;
        float chipGap = 6f;
        for (int i = 0; i < 4; i++)
        {
            var chipGo = new GameObject($"FilterChip_{i}", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Button));
            chipGo.transform.SetParent(leftRoot.transform, false);
            PlaceTopLeft((RectTransform)chipGo.transform, i * (chipW + chipGap), 32f, chipW, 28f);

            var chipImg = chipGo.GetComponent<Image>();
            GrimoireTheme.ApplySliced(chipImg, GrimoireTheme.GetParchmentInsetSprite(), new Color(0.95f, 0.91f, 0.84f, 0.94f));
            var chipBtn = chipGo.GetComponent<Button>();
            chipBtn.targetGraphic = chipImg;
            BoardFilterMode capturedMode = (BoardFilterMode)i;
            chipBtn.onClick.AddListener(() => SetBoardFilter(capturedMode));

            var chipTxt = MakeBoardInkText(chipGo.transform, "Label", "", 11, FontStyle.Bold, TextAnchor.MiddleCenter,
                GrimoireTheme.InkSecondary, 2f, 0f, chipW - 4f, 24f);

            _filterButtons[i] = chipBtn;
            _filterButtonBgs[i] = chipImg;
            _filterButtonTexts[i] = chipTxt;
        }

        MakeBoardDivider(leftRoot.transform, 0f, 66f, 426f);

        // กล่องรายการ ScrollView + Scrollbar สีทองเหลือง (อิงสไตล์ GrimoireQuestJournalView เป๊ะ)
        var listCard = MakeBoardParchmentCard(leftRoot.transform, "QuestListCard", 0f, 78f, 426f, 456f);

        var scrollGo = new GameObject("ScrollView", typeof(RectTransform), typeof(ScrollRect), typeof(Image), typeof(RectMask2D));
        scrollGo.transform.SetParent(listCard.transform, false);
        var sRt = (RectTransform)scrollGo.transform;
        sRt.anchorMin = Vector2.zero;
        sRt.anchorMax = Vector2.one;
        sRt.offsetMin = new Vector2(8f, 8f);
        sRt.offsetMax = new Vector2(-20f, -8f);
        scrollGo.GetComponent<Image>().color = new Color(1f, 1f, 1f, 0.004f);

        var contentGo = new GameObject("Content", typeof(RectTransform), typeof(VerticalLayoutGroup), typeof(ContentSizeFitter));
        contentGo.transform.SetParent(scrollGo.transform, false);
        var crt = (RectTransform)contentGo.transform;
        crt.anchorMin = new Vector2(0f, 1f);
        crt.anchorMax = new Vector2(1f, 1f);
        crt.pivot = new Vector2(0.5f, 1f);
        crt.anchoredPosition = Vector2.zero;
        crt.sizeDelta = Vector2.zero;

        var vlg = contentGo.GetComponent<VerticalLayoutGroup>();
        vlg.spacing = 7f;
        vlg.padding = new RectOffset(2, 2, 2, 4);
        vlg.childControlWidth = true;
        vlg.childControlHeight = false;
        vlg.childForceExpandWidth = true;
        vlg.childForceExpandHeight = false;

        contentGo.GetComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;

        // Scrollbar สีทองเหลือง
        var sbGo = new GameObject("VerticalScrollbar", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Scrollbar));
        sbGo.transform.SetParent(listCard.transform, false);
        var sbRt = (RectTransform)sbGo.transform;
        sbRt.anchorMin = new Vector2(1f, 0f);
        sbRt.anchorMax = new Vector2(1f, 1f);
        sbRt.pivot = new Vector2(1f, 0.5f);
        sbRt.offsetMin = new Vector2(-15f, 10f);
        sbRt.offsetMax = new Vector2(-5f, -10f);
        UITheme.ApplySlicedStyle(sbGo.GetComponent<Image>(), new Color(0.24f, 0.17f, 0.11f, 0.52f));

        var slideArea = new GameObject("SlidingArea", typeof(RectTransform));
        slideArea.transform.SetParent(sbRt, false);
        Stretch((RectTransform)slideArea.transform, 1f);

        var handleGo = new GameObject("Handle", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        handleGo.transform.SetParent(slideArea.transform, false);
        Stretch((RectTransform)handleGo.transform, 0f);
        var handleImg = handleGo.GetComponent<Image>();
        UITheme.ApplySlicedStyle(handleImg, GrimoireTheme.BrassGold);

        var scrollbar = sbGo.GetComponent<Scrollbar>();
        scrollbar.direction = Scrollbar.Direction.BottomToTop;
        scrollbar.handleRect = (RectTransform)handleGo.transform;
        scrollbar.targetGraphic = handleImg;

        _boardScrollRect = scrollGo.GetComponent<ScrollRect>();
        _boardScrollRect.content = crt;
        _boardScrollRect.viewport = sRt;
        _boardScrollRect.horizontal = false;
        _boardScrollRect.vertical = true;
        _boardScrollRect.movementType = ScrollRect.MovementType.Clamped;
        _boardScrollRect.scrollSensitivity = 36f;
        _boardScrollRect.verticalScrollbar = scrollbar;
        _boardScrollRect.verticalScrollbarVisibility = ScrollRect.ScrollbarVisibility.AutoHide;

        _boardListContent = contentGo.transform;

        // ---------------- RIGHT PAGE (x = 492, width = 490) ----------------
        var rightRoot = new GameObject("RightQuestDetailPage", typeof(RectTransform));
        rightRoot.transform.SetParent(page.rectTransform, false);
        PlaceTopLeft((RectTransform)rightRoot.transform, 492f, 34f, 490f, 540f);

        _boardRightHeaderText = MakeBoardInkText(rightRoot.transform, "RightTitle", "QUEST DETAILS", 17, FontStyle.Bold, TextAnchor.MiddleLeft,
            GrimoireTheme.InkCrimson, 4f, 2f, 220f, 26f);
        _boardRightStatusBadge = MakeBoardInkText(rightRoot.transform, "RightStatus", "", 12, FontStyle.Bold, TextAnchor.MiddleRight,
            GrimoireTheme.InkEmerald, 224f, 4f, 220f, 22f);

        MakeBoardDivider(rightRoot.transform, 0f, 34f, 490f);

        // การ์ด 1: ชื่อภารกิจ + แท็กหมวดหมู่ + เลเวล/โซนแนะนำ (490 x 76)
        var headCard = MakeBoardParchmentCard(rightRoot.transform, "DetailHeaderCard", 0f, 46f, 490f, 76f);
        _boardDetailCategoryBg = MakeImage(headCard.transform, "CatBg", MainChipBg);
        GrimoireTheme.ApplySliced(_boardDetailCategoryBg, GrimoireTheme.GetParchmentInsetSprite(), MainChipBg);
        _boardDetailCategoryBg.raycastTarget = false;
        PlaceTopLeft(_boardDetailCategoryBg.rectTransform, 14f, 12f, 62f, 22f);
        _boardDetailCategoryText = MakeBoardInkText(_boardDetailCategoryBg.transform, "CatTxt", "MAIN", 11, FontStyle.Bold, TextAnchor.MiddleCenter,
            GrimoireTheme.InkCrimson, 0f, 0f, 62f, 22f);

        _boardDetailTitleText = MakeBoardInkText(headCard.transform, "DetailTitle", "", 16, FontStyle.Bold, TextAnchor.MiddleLeft,
            GrimoireTheme.InkPrimary, 84f, 9f, 392f, 28f);
        _boardDetailMetaText = MakeBoardInkText(headCard.transform, "DetailMeta", "", 12, FontStyle.Bold, TextAnchor.MiddleLeft,
            GrimoireTheme.InkSecondary, 14f, 42f, 462f, 24f);

        // การ์ด 2: บทสนทนา NPC + เป้าหมาย + หลอดความคืบหน้า (490 x 192)
        var objCard = MakeBoardParchmentCard(rightRoot.transform, "DetailObjectiveCard", 0f, 132f, 490f, 192f);
        _boardDetailDialogText = MakeBoardInkText(objCard.transform, "DialogQuote", "", 14, FontStyle.Italic, TextAnchor.UpperLeft,
            GrimoireTheme.InkPrimary, 14f, 12f, 462f, 82f);

        _boardDetailObjectiveHeader = MakeBoardInkText(objCard.transform, "ObjHeader", "OBJECTIVE & PROGRESS", 11, FontStyle.Bold, TextAnchor.MiddleLeft,
            GrimoireTheme.InkCrimson, 14f, 100f, 462f, 20f);
        _boardDetailObjectiveText = MakeBoardInkText(objCard.transform, "ObjBody", "", 13, FontStyle.Bold, TextAnchor.MiddleLeft,
            GrimoireTheme.InkPrimary, 14f, 122f, 462f, 24f);

        var progBg = MakeImage(objCard.transform, "ProgTrack", new Color(0.24f, 0.17f, 0.11f, 0.92f));
        UITheme.ApplySlicedStyle(progBg, new Color(0.24f, 0.17f, 0.11f, 0.92f));
        progBg.raycastTarget = false;
        PlaceTopLeft(progBg.rectTransform, 14f, 154f, 462f, 24f);

        _boardDetailProgFill = MakeImage(progBg.transform, "ProgFill", GrimoireTheme.BrassGold);
        _boardDetailProgFill.sprite = UITheme.GetFillSprite();
        _boardDetailProgFill.raycastTarget = false;
        _boardDetailProgFill.rectTransform.anchorMin = Vector2.zero;
        _boardDetailProgFill.rectTransform.anchorMax = new Vector2(0f, 1f);
        _boardDetailProgFill.rectTransform.offsetMin = new Vector2(2f, 2f);
        _boardDetailProgFill.rectTransform.offsetMax = new Vector2(-2f, -2f);

        _boardDetailProgText = MakeText(progBg.transform, "ProgTxt", "0 / 1", 12, FontStyle.Bold, TextAnchor.MiddleCenter, Color.white);
        GameLocalization.EnsureThaiVerticalSafe(_boardDetailProgText);
        UITheme.AddOutline(_boardDetailProgText.gameObject);
        _boardDetailProgText.rectTransform.anchorMin = Vector2.zero;
        _boardDetailProgText.rectTransform.anchorMax = Vector2.one;
        _boardDetailProgText.rectTransform.offsetMin = new Vector2(4f, 2f);
        _boardDetailProgText.rectTransform.offsetMax = new Vector2(-4f, 0f);

        // การ์ด 3: รางวัลเมื่อทำสำเร็จ (490 x 110)
        var rewCard = MakeBoardParchmentCard(rightRoot.transform, "DetailRewardCard", 0f, 334f, 490f, 110f);
        _boardDetailRewardHeader = MakeBoardInkText(rewCard.transform, "RewHeader", "COMPLETION REWARDS", 11, FontStyle.Bold, TextAnchor.MiddleLeft,
            GrimoireTheme.InkCrimson, 14f, 8f, 462f, 20f);

        var iconFrame = MakeImage(rewCard.transform, "RewIconFrame", Color.white);
        GrimoireTheme.ApplySliced(iconFrame, GrimoireTheme.GetSlotGoldSprite(), Color.white);
        iconFrame.raycastTarget = false;
        PlaceTopLeft(iconFrame.rectTransform, 16f, 34f, 62f, 62f);

        _boardDetailRewardIcon = MakeImage(iconFrame.transform, "RewIcon", Color.white);
        _boardDetailRewardIcon.preserveAspect = true;
        _boardDetailRewardIcon.raycastTarget = false;
        Stretch(_boardDetailRewardIcon.rectTransform, 6f);

        _boardDetailRewardName = MakeBoardInkText(rewCard.transform, "RewName", "", 14, FontStyle.Bold, TextAnchor.MiddleLeft,
            GrimoireTheme.InkPrimary, 90f, 38f, 386f, 26f);
        _boardDetailRewardSub = MakeBoardInkText(rewCard.transform, "RewSub", "", 13, FontStyle.Bold, TextAnchor.MiddleLeft,
            GrimoireTheme.InkEmerald, 90f, 66f, 386f, 24f);

        // แถบข้อความแจ้งเตือนผลการกดรับ/ส่งภารกิจ
        _boardFeedbackText = MakeBoardInkText(rightRoot.transform, "BoardFeedback", "", 12, FontStyle.Bold, TextAnchor.MiddleLeft,
            GrimoireTheme.InkEmerald, 6f, 452f, 478f, 28f);

        // แถบปุ่มไม้ 4 สถานะด้านล่าง (Primary Accept/Claim + Abandon + Close)
        _boardPrimaryBtn = MakeBoardWoodButton(rightRoot.transform, "BoardPrimaryBtn", "Accept Quest  [G]",
            0f, 486f, 218f, 48f, GrimoireTheme.BrassGoldBright, OnClickBoardPrimaryAction, out _boardPrimaryBtnBg, out _boardPrimaryBtnText);

        _boardAbandonBtn = MakeBoardWoodButton(rightRoot.transform, "BoardAbandonBtn", "Abandon",
            228f, 486f, 130f, 48f, new Color(1.0f, 0.72f, 0.66f, 1f), OnClickBoardAbandon, out _, out _boardAbandonBtnText);
        _boardAbandonBtn.gameObject.SetActive(false);

        _boardCloseBtn = MakeBoardWoodButton(rightRoot.transform, "BoardCloseBtn", "Close  [Esc]",
            368f, 486f, 122f, 48f, GrimoireTheme.WaxSealText, CloseDialog, out _, out _boardCloseBtnText);

        _boardRoot.SetActive(false);
    }

    // ------------------------------------------------------------------ Helpers

    private static void FormatCategoryTag(QuestCategory cat, out string label, out Color ink, out Color bg)
    {
        switch (cat)
        {
            case QuestCategory.Daily:
                label = "DAILY";
                ink = DailyInkColor;
                bg = DailyChipBg;
                break;
            case QuestCategory.Side:
                label = "SIDE";
                ink = GrimoireTheme.InkGoldAccent;
                bg = SideChipBg;
                break;
            default:
                label = "MAIN";
                ink = GrimoireTheme.InkCrimson;
                bg = MainChipBg;
                break;
        }
    }

    private static string FormatBoardStatusBadge(QuestStatus st, bool unlocked, bool dailyDoneToday, out Color col)
    {
        if (st == QuestStatus.ReadyToTurnIn)
        {
            col = GrimoireTheme.InkEmerald;
            return GameLocalization.T("★ TURN IN", "★ พร้อมส่ง");
        }
        if (st == QuestStatus.InProgress)
        {
            col = GrimoireTheme.InkCrimson;
            return GameLocalization.T("◆ ACTIVE", "◆ กำลังทำ");
        }
        if (dailyDoneToday)
        {
            col = GrimoireTheme.InkEmerald;
            return GameLocalization.T("✔ TODAY", "✔ วันนี้ครบ");
        }
        if (!unlocked)
        {
            col = GrimoireTheme.InkMuted;
            return GameLocalization.T("LOCKED", "ล็อกอยู่");
        }
        if (st == QuestStatus.Completed)
        {
            col = GrimoireTheme.InkMuted;
            return GameLocalization.T("DONE", "สำเร็จแล้ว");
        }
        col = GrimoireTheme.InkGoldAccent;
        return GameLocalization.T("! ACCEPT", "! รับได้");
    }

    private static string StripPrefixTag(string title)
    {
        if (string.IsNullOrWhiteSpace(title)) return "";
        string s = title.Trim();
        if (s.StartsWith("[DAILY]", StringComparison.OrdinalIgnoreCase)) s = s.Substring(7).Trim();
        else if (s.StartsWith("[Side]", StringComparison.OrdinalIgnoreCase)) s = s.Substring(6).Trim();
        else if (s.StartsWith("[Main]", StringComparison.OrdinalIgnoreCase)) s = s.Substring(6).Trim();
        return s;
    }

    private static string FormatCompactReward(NpcQuestConfig cfg)
    {
        if (cfg == null) return "";
        if (cfg.rewardExp > 0 && cfg.rewardGold > 0) return $"+{cfg.rewardExp:N0} EXP • +{cfg.rewardGold:N0}G";
        if (cfg.rewardExp > 0) return $"+{cfg.rewardExp:N0} EXP";
        if (cfg.rewardGold > 0) return $"+{cfg.rewardGold:N0}G";
        return cfg.rewardItem != null ? cfg.rewardItem.displayName : "";
    }

    private Image MakeBoardParchmentCard(Transform parent, string name, float x, float y, float w, float h)
    {
        var img = MakeImage(parent, name, Color.white);
        GrimoireTheme.ApplySliced(img, GrimoireTheme.GetParchmentInsetSprite(), Color.white);
        img.raycastTarget = false;
        PlaceTopLeft(img.rectTransform, x, y, w, h);
        return img;
    }

    private void MakeBoardDivider(Transform parent, float x, float y, float w)
    {
        var div = MakeImage(parent, "BoardDivider", Color.white);
        div.sprite = GrimoireTheme.GetParchmentDividerSprite();
        div.raycastTarget = false;
        PlaceTopLeft(div.rectTransform, x, y + 2f, w, 3f);
    }

    private Text MakeBoardInkText(Transform parent, string name, string content, int size, FontStyle style,
        TextAnchor align, Color color, float x, float y, float w, float h)
    {
        var txt = MakeText(parent, name, content, size, style, align, color);
        RemoveShadowForInk(txt.gameObject);
        txt.horizontalOverflow = HorizontalWrapMode.Wrap;
        txt.verticalOverflow = VerticalWrapMode.Truncate;
        GameLocalization.EnsureThaiVerticalSafe(txt);
        PlaceTopLeft(txt.rectTransform, x, y, w, h);
        return txt;
    }

    private Button MakeBoardWoodButton(Transform parent, string name, string label, float x, float y, float w, float h,
        Color textColor, UnityEngine.Events.UnityAction onClick, out Image bgOut, out Text txtOut)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Button));
        go.transform.SetParent(parent, false);
        bgOut = go.GetComponent<Image>();
        PlaceTopLeft((RectTransform)go.transform, x, y, w, h);

        var btn = go.GetComponent<Button>();
        GrimoireTheme.ApplySpriteSwapWoodButton(btn, bgOut);
        btn.onClick.AddListener(() =>
        {
            GameAudioManager.Play(GameSfxCue.UiClick);
            onClick?.Invoke();
        });

        txtOut = MakeText(go.transform, "Label", label, 14, FontStyle.Bold, TextAnchor.MiddleCenter, textColor);
        GameLocalization.EnsureThaiVerticalSafe(txtOut);
        txtOut.rectTransform.anchorMin = Vector2.zero;
        txtOut.rectTransform.anchorMax = Vector2.one;
        txtOut.rectTransform.offsetMin = new Vector2(6f, 6f);
        txtOut.rectTransform.offsetMax = new Vector2(-6f, -2f);
        return btn;
    }
}
