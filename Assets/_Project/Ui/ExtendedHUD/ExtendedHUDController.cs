using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

public class ExtendedHUDController : MonoBehaviour
{
    public static ExtendedHUDController Instance { get; private set; }

    /// <summary>คืนค่า true ตลอดเวลาที่ผู้เล่นกำลังพิมพ์อยู่ในช่องแชทโลก</summary>
    public static bool IsChatTyping => Instance != null && Instance._isChatFocused;

    [Serializable]
    public class BossPanelRefs
    {
        public GameObject root;
        public TMP_Text infoTagText;
        public TMP_Text bossNameText;
        public TMP_Text hpValueText;
        public TMP_Text rewardTagText;
        public Image hpFillImage;
    }

    [Serializable]
    public class PartyMemberView
    {
        public GameObject root;
        public TMP_Text nameText;
        public Image hpFillImage;
        public TMP_Text hpValueText;
    }

    [Serializable]
    public class PartyPanelRefs
    {
        public GameObject root;
        public PartyMemberView[] members = new PartyMemberView[4];
    }

    [Serializable]
    public class ChatPanelRefs
    {
        public GameObject root;
        public ScrollRect scrollRect;
        public RectTransform contentRoot;
        public TMP_InputField inputField;
        public Button sendButton;
    }

    [Serializable]
    public class QuestRowView
    {
        public GameObject root;
        public TMP_Text titleText;
        public TMP_Text progressText;
        public TMP_Text rewardText;
    }

    [Serializable]
    public class QuestPanelRefs
    {
        public GameObject root;
        public GameObject listBody;
        public Button toggleCollapseButton;
        public TMP_Text toggleButtonText;
        public QuestRowView[] rows = new QuestRowView[3];
    }

    [Serializable]
    public class ControlsPanelRefs
    {
        public GameObject miniBarRoot;
        public Button openGuideButton;
        public GameObject fullGuideModal;
        public Button closeGuideButton;
    }

    [Serializable]
    public class ZoneBannerRefs
    {
        public GameObject root;
        public Image borderImage;
        public Image bgImage;
        public TMP_Text statusText;
    }

    [Serializable]
    public class InteractionPromptRefs
    {
        public GameObject root;
        public Image borderImage;
        public Image bgImage;
        public Image keyBadgeImage;
        public TMP_Text keyText;
        public TMP_Text messageText;
    }

    public struct PartyMemberData
    {
        public bool isLeader;
        public int level;
        public string name;
        public string distanceTag;
        public int currentHp;
        public int maxHp;
    }

    public struct QuestData
    {
        public string title;
        public string progress;
        public string reward;
        public bool isCompleted;
    }

    [Header("Panel References (ผูกอัตโนมัติโดย Builder)")]
    [SerializeField] private BossPanelRefs bossPanel = new BossPanelRefs();
    [SerializeField] private PartyPanelRefs partyPanel = new PartyPanelRefs();
    [SerializeField] private ChatPanelRefs chatPanel = new ChatPanelRefs();
    [SerializeField] private QuestPanelRefs questPanel = new QuestPanelRefs();
    [SerializeField] private ControlsPanelRefs controlsPanel = new ControlsPanelRefs();
    [SerializeField] private ZoneBannerRefs zoneBanner = new ZoneBannerRefs();
    [SerializeField] private InteractionPromptRefs interactPrompt = new InteractionPromptRefs();

    [Header("Chat Settings")]
    [SerializeField] private int maxChatMessages = 40;
    [SerializeField] private TMP_FontAsset chatMessageFont;

    public event Action<string> OnWorldChatSubmitted;

    private readonly Queue<GameObject> _chatLines = new Queue<GameObject>();
    private bool _isChatFocused;
    private bool _isControlsOpen;
    private bool _isQuestCollapsed;

    private void Awake()
    {
        Instance = this;
        WireEvents();

        if (controlsPanel.fullGuideModal != null)
            controlsPanel.fullGuideModal.SetActive(false);
    }

    private void OnDestroy()
    {
        if (Instance == this) Instance = null;
        ReleaseChatInputLock();
        if (_isControlsOpen)
        {
            GameplayInput.PopBlocker("ControlsGuideUI");
            _isControlsOpen = false;
        }
    }

    private void Update()
    {
        SyncChatFocusLock();

        var kb = Keyboard.current;
        if (kb == null) return;

        if (_isChatFocused)
        {
            if (kb.escapeKey.wasPressedThisFrame)
                ExitChatInput(clearText: false);
            return;
        }

        if (kb.enterKey.wasPressedThisFrame || kb.numpadEnterKey.wasPressedThisFrame)
        {
            if (!GameplayInput.IsBlocked && chatPanel.inputField != null && chatPanel.root != null && chatPanel.root.activeInHierarchy)
            {
                chatPanel.inputField.ActivateInputField();
                chatPanel.inputField.Select();
                AcquireChatInputLock();
                return;
            }
        }

        if (kb.escapeKey.wasPressedThisFrame && _isControlsOpen)
        {
            SetControlsGuideOpen(false);
            return;
        }

        if (kb.hKey.wasPressedThisFrame)
        {
            SetControlsGuideOpen(!_isControlsOpen);
        }
    }

    private void WireEvents()
    {
        if (chatPanel.sendButton != null)
        {
            chatPanel.sendButton.onClick.RemoveAllListeners();
            chatPanel.sendButton.onClick.AddListener(SubmitCurrentChatInput);
        }

        if (chatPanel.inputField != null)
        {
            chatPanel.inputField.onSelect.RemoveAllListeners();
            chatPanel.inputField.onDeselect.RemoveAllListeners();
            chatPanel.inputField.onSubmit.RemoveAllListeners();

            chatPanel.inputField.onSelect.AddListener(_ => AcquireChatInputLock());
            chatPanel.inputField.onDeselect.AddListener(_ => ReleaseChatInputLock());
            chatPanel.inputField.onSubmit.AddListener(_ => SubmitCurrentChatInput());
        }

        if (questPanel.toggleCollapseButton != null)
        {
            questPanel.toggleCollapseButton.onClick.RemoveAllListeners();
            questPanel.toggleCollapseButton.onClick.AddListener(ToggleQuestCollapse);
        }

        if (controlsPanel.openGuideButton != null)
        {
            controlsPanel.openGuideButton.onClick.RemoveAllListeners();
            controlsPanel.openGuideButton.onClick.AddListener(() => SetControlsGuideOpen(!_isControlsOpen));
        }

        if (controlsPanel.closeGuideButton != null)
        {
            controlsPanel.closeGuideButton.onClick.RemoveAllListeners();
            controlsPanel.closeGuideButton.onClick.AddListener(() => SetControlsGuideOpen(false));
        }
    }

    public void SetBossData(string bossName, int level, string topInfoTag, string rewardTag, int currentHp, int maxHp)
    {
        if (bossPanel.root != null && !bossPanel.root.activeSelf)
            bossPanel.root.SetActive(true);

        int safeMax = Mathf.Max(1, maxHp);
        int safeCur = Mathf.Clamp(currentHp, 0, safeMax);

        if (bossPanel.infoTagText != null)
            bossPanel.infoTagText.text = string.IsNullOrEmpty(topInfoTag) ? $"Lv.{level} World Boss" : $"Lv.{level} {topInfoTag}";
        if (bossPanel.bossNameText != null)
            bossPanel.bossNameText.text = bossName;
        if (bossPanel.hpValueText != null)
            bossPanel.hpValueText.text = $"{safeCur:N0} / {safeMax:N0}";
        if (bossPanel.rewardTagText != null)
            bossPanel.rewardTagText.text = rewardTag ?? "";
        if (bossPanel.hpFillImage != null)
            bossPanel.hpFillImage.fillAmount = safeCur / (float)safeMax;
    }

    public void HideBossBar()
    {
        if (bossPanel.root != null)
            bossPanel.root.SetActive(false);
    }

    public void SetPartyMembers(IReadOnlyList<PartyMemberData> members)
    {
        if (partyPanel.members == null) return;
        int count = members != null ? members.Count : 0;

        if (partyPanel.root != null)
            partyPanel.root.SetActive(count > 0);

        for (int i = 0; i < partyPanel.members.Length; i++)
        {
            var view = partyPanel.members[i];
            if (view == null || view.root == null) continue;

            if (i >= count)
            {
                view.root.SetActive(false);
                continue;
            }

            var m = members[i];
            view.root.SetActive(true);
            int safeMax = Mathf.Max(1, m.maxHp);
            int safeCur = Mathf.Clamp(m.currentHp, 0, safeMax);

            string leaderPrefix = m.isLeader ? "<color=#F4D06C>[L]</color> " : "";
            string distSuffix = string.IsNullOrEmpty(m.distanceTag) ? "" : $" <color=#9AA4B8>({m.distanceTag})</color>";

            if (view.nameText != null)
                view.nameText.text = $"{leaderPrefix}Lv.{m.level} {m.name}{distSuffix}";
            if (view.hpFillImage != null)
                view.hpFillImage.fillAmount = safeCur / (float)safeMax;
            if (view.hpValueText != null)
                view.hpValueText.text = $"{safeCur:N0} / {safeMax:N0}";
        }
    }

    private void SyncChatFocusLock()
    {
        bool focusedNow = chatPanel.inputField != null && chatPanel.inputField.isFocused;
        if (focusedNow && !_isChatFocused)
            AcquireChatInputLock();
        else if (!focusedNow && _isChatFocused)
            ReleaseChatInputLock();
    }

    private void AcquireChatInputLock()
    {
        if (_isChatFocused) return;
        _isChatFocused = true;
        GameplayInput.PushBlocker("WorldChatUI");
    }

    private void ReleaseChatInputLock()
    {
        if (!_isChatFocused) return;
        _isChatFocused = false;
        GameplayInput.PopBlocker("WorldChatUI");
    }

    private void ExitChatInput(bool clearText)
    {
        if (chatPanel.inputField != null)
        {
            if (clearText) chatPanel.inputField.text = "";
            chatPanel.inputField.DeactivateInputField();
        }

        if (EventSystem.current != null)
            EventSystem.current.SetSelectedGameObject(null);

        ReleaseChatInputLock();
    }

    public void SubmitCurrentChatInput()
    {
        if (chatPanel.inputField == null) return;
        string msg = chatPanel.inputField.text.Trim();
        ExitChatInput(clearText: true);

        if (string.IsNullOrEmpty(msg)) return;

        if (OnWorldChatSubmitted != null)
            OnWorldChatSubmitted.Invoke(msg);
        else
            AddChatMessage("World", "Player", msg, new Color32(244, 208, 108, 255));
    }

    public void AddChatMessage(string channel, string sender, string message, Color channelColor)
    {
        if (chatPanel.contentRoot == null) return;

        var lineGo = new GameObject("ChatLine", typeof(RectTransform), typeof(CanvasRenderer), typeof(TextMeshProUGUI));
        lineGo.transform.SetParent(chatPanel.contentRoot, false);

        var tmp = lineGo.GetComponent<TextMeshProUGUI>();
        if (chatMessageFont != null) tmp.font = chatMessageFont;
        tmp.fontSize = 12.5f;
        tmp.color = new Color32(235, 240, 248, 255);
        tmp.raycastTarget = false;
        string hex = ColorUtility.ToHtmlStringRGB(channelColor);
        tmp.text = $"<color=#{hex}>[{channel}]</color> <b>{sender}:</b> {message}";

        _chatLines.Enqueue(lineGo);
        while (_chatLines.Count > maxChatMessages)
        {
            var oldest = _chatLines.Dequeue();
            if (oldest != null) Destroy(oldest);
        }

        if (chatPanel.scrollRect != null)
        {
            Canvas.ForceUpdateCanvases();
            chatPanel.scrollRect.verticalNormalizedPosition = 0f;
        }
    }

    public void SetQuests(IReadOnlyList<QuestData> quests)
    {
        if (questPanel.rows == null) return;
        int count = quests != null ? quests.Count : 0;

        for (int i = 0; i < questPanel.rows.Length; i++)
        {
            var row = questPanel.rows[i];
            if (row == null || row.root == null) continue;

            if (i >= count)
            {
                row.root.SetActive(false);
                continue;
            }

            var q = quests[i];
            row.root.SetActive(true);
            if (row.titleText != null)
                row.titleText.text = q.isCompleted ? $"<color=#6EE7B7>[สำเร็จ] {q.title}</color>" : q.title;
            if (row.progressText != null)
                row.progressText.text = q.progress;
            if (row.rewardText != null)
                row.rewardText.text = q.reward;
        }
    }

    public void ToggleQuestCollapse()
    {
        _isQuestCollapsed = !_isQuestCollapsed;
        if (questPanel.listBody != null)
            questPanel.listBody.SetActive(!_isQuestCollapsed);
        if (questPanel.toggleButtonText != null)
            questPanel.toggleButtonText.text = _isQuestCollapsed ? "+" : "−";
    }

    public void SetControlsGuideOpen(bool open)
    {
        if (open == _isControlsOpen) return;
        if (open && GameplayInput.IsBlocked) return;

        _isControlsOpen = open;
        if (controlsPanel.fullGuideModal != null)
            controlsPanel.fullGuideModal.SetActive(open);

        if (open) GameplayInput.PushBlocker("ControlsGuideUI");
        else GameplayInput.PopBlocker("ControlsGuideUI");
    }

    public void SetZoneBanner(bool visible, string text, Color borderColor, Color bgColor, Color textColor)
    {
        if (zoneBanner == null || zoneBanner.root == null) return;

        if (zoneBanner.root.activeSelf != visible)
            zoneBanner.root.SetActive(visible);

        if (!visible) return;

        if (zoneBanner.statusText != null)
        {
            zoneBanner.statusText.text = text;
            zoneBanner.statusText.color = textColor;
        }
        if (zoneBanner.borderImage != null) zoneBanner.borderImage.color = borderColor;
        if (zoneBanner.bgImage != null) zoneBanner.bgImage.color = bgColor;
    }

    public void SetInteractionPrompt(bool visible, string keyLabel, string message, bool isWarning = false)
    {
        if (interactPrompt == null || interactPrompt.root == null) return;

        if (interactPrompt.root.activeSelf != visible)
            interactPrompt.root.SetActive(visible);

        if (!visible) return;

        Color borderCol = isWarning ? new Color32(214, 48, 52, 255) : new Color32(200, 162, 72, 255);
        Color bgCol = isWarning ? new Color32(48, 14, 16, 238) : new Color32(16, 20, 28, 238);
        Color badgeCol = isWarning ? new Color32(168, 36, 40, 255) : new Color32(200, 162, 72, 255);
        Color keyCol = isWarning ? Color.white : Color.black;
        Color msgCol = isWarning ? new Color32(255, 130, 120, 255) : new Color32(244, 208, 108, 255);

        if (interactPrompt.borderImage != null) interactPrompt.borderImage.color = borderCol;
        if (interactPrompt.bgImage != null) interactPrompt.bgImage.color = bgCol;
        if (interactPrompt.keyBadgeImage != null) interactPrompt.keyBadgeImage.color = badgeCol;
        if (interactPrompt.keyText != null)
        {
            interactPrompt.keyText.text = keyLabel;
            interactPrompt.keyText.color = keyCol;
        }
        if (interactPrompt.messageText != null)
        {
            interactPrompt.messageText.text = message;
            interactPrompt.messageText.color = msgCol;
        }
    }

#if UNITY_EDITOR
    public void EditorBindAll(
        BossPanelRefs boss,
        PartyPanelRefs party,
        ChatPanelRefs chat,
        QuestPanelRefs quest,
        ControlsPanelRefs controls,
        ZoneBannerRefs zone,
        InteractionPromptRefs interact,
        TMP_FontAsset font)
    {
        bossPanel = boss;
        partyPanel = party;
        chatPanel = chat;
        questPanel = quest;
        controlsPanel = controls;
        zoneBanner = zone;
        interactPrompt = interact;
        chatMessageFont = font;
    }
#endif
}