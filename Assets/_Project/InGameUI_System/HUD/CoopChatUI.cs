using System.Collections.Generic;
using Fusion;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

/// <summary>
/// ระบบแชทและส่งสัญญาณด่วน Co-op ในเกม (In-Game Co-op Chat & Quick Ping):
///   - กด [Enter] เพื่อเปิดช่องพิมพ์แชท (รองรับภาษาไทย/อังกฤษครบถ้วน) ส่งถึงผู้เล่นทุกคนในห้องผ่าน Photon Fusion 2 RPC
///   - กด [T] เพื่อเปิดแถบ Quick Ping 4 ปุ่มด่วน (ช่วยด้วย / บอสอยู่ตรงนี้ / ชุบฉันที / ตามมา) กดส่งได้ทันที
///   - ซ่อนจางอัตโนมัติเมื่อไม่มีข้อความใหม่ เพื่อไม่ให้บังจอขณะต่อสู้ วางมุมซ้ายล่างเหนือแถบ FPS & Save Badge
/// </summary>
[DisallowMultipleComponent]
public sealed class CoopChatUI : MonoBehaviour
{
    public static CoopChatUI Instance { get; private set; }
    public bool IsTyping { get; private set; }
    public bool IsQuickPingOpen { get; private set; }

    private const int MaxMessages = 40;
    private const float AutoFadeAfterSeconds = 9.0f;

    private struct ChatLine
    {
        public string sender;
        public string body;
        public int channel; // 0 = Room Chat, 1 = Quick Ping, 2 = System, 3 = Party Chat
    }

    private readonly List<ChatLine> _messages = new List<ChatLine>(MaxMessages);
    private readonly System.Collections.Generic.HashSet<string> _mutedSenders =
        new System.Collections.Generic.HashSet<string>(System.StringComparer.OrdinalIgnoreCase);
    private Font _font;

    private GameObject _root;
    private CanvasGroup _feedGroup;
    private Text _feedText;
    private GameObject _chatToggleBtnObj;
    private CanvasGroup _chatToggleGroup;
    private bool _chatToggleHovered;
    private Text _chatToggleBtnText;
    private GameObject _inputBar;
    private Button _channelBtn;
    private Text _channelBtnText;
    private bool _partyChannelOnly;
    private InputField _inputField;
    private Text _inputPlaceholder;
    private Text _sendBtnText;
    private GameObject _quickPingBar;
    private Text[] _pingBtnLabels = new Text[4];

    private float _lastActivityTime = -100f;
    private bool _pushedBlocker;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatic()
    {
        Instance = null;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Bootstrap()
    {
        if (Instance != null) return;
        var existing = FindAnyObjectByType<CoopChatUI>();
        if (existing != null)
        {
            Instance = existing;
            return;
        }
        var go = new GameObject("[CoopChatUI]");
        DontDestroyOnLoad(go);
        Instance = go.AddComponent<CoopChatUI>();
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
        BuildUi();
        GameLocalization.LanguageChanged += RefreshLocalizedLabels;
        GameUserSettings.SettingsChanged += RefreshLocalizedLabels;
        RefreshLocalizedLabels();
    }

    private void OnDestroy()
    {
        GameLocalization.LanguageChanged -= RefreshLocalizedLabels;
        GameUserSettings.SettingsChanged -= RefreshLocalizedLabels;
        SetTyping(false);
        if (Instance == this) Instance = null;
    }

    public static void ReceiveNetworkMessage(string sender, string body, int channelType, PlayerRef senderRef)
    {
        if (Instance == null || string.IsNullOrWhiteSpace(body)) return;
        if (!string.IsNullOrEmpty(sender) && Instance._mutedSenders.Contains(sender.Trim()))
            return;

        // ช่องแชทเฉพาะปาร์ตี้ (channelType == 3): แสดงเฉพาะสมาชิกในปาร์ตี้เดียวกัน
        if (channelType == 3)
        {
            var pm = PartyManager.Instance;
            var local = PlayerCombat.Local;
            PlayerRef localRef = PartyManager.GetPlayerRef(local);
            if (senderRef != localRef && (pm == null || !pm.IsInParty || !pm.IsPartyMember(senderRef)))
                return;
        }

        Instance.AppendMessage(sender, body, channelType);

        if (channelType == 1)
        {
            GameAudioManager.Play(GameSfxCue.UiClick);
            PlayerStatusHud.Instance?.ShowToast($"[{sender}] {body}", new Color(1f, 0.88f, 0.36f), 2.8f);
        }
    }

    private void AppendMessage(string sender, string body, int channel)
    {
        if (_messages.Count >= MaxMessages)
            _messages.RemoveAt(0);

        _messages.Add(new ChatLine
        {
            sender = string.IsNullOrWhiteSpace(sender) ? "Adventurer" : sender,
            body = body.Trim(),
            channel = channel
        });

        _lastActivityTime = Time.unscaledTime;
        RebuildFeedText();
    }

    private void RebuildFeedText()
    {
        if (_feedText == null) return;
        var sb = new System.Text.StringBuilder(512);
        int start = Mathf.Max(0, _messages.Count - (IsTyping ? 10 : 6));
        for (int i = start; i < _messages.Count; i++)
        {
            if (i > start) sb.Append('\n');
            var m = _messages[i];
            string safeSender = (m.sender ?? string.Empty).Replace("<", "[").Replace(">", "]");
            string safeBody = (m.body ?? string.Empty).Replace("<", "[").Replace(">", "]");
            if (m.channel == 1)
                sb.Append($"<color=#FFD45C><b>✦ [{safeSender}]</b> {safeBody}</color>");
            else if (m.channel == 2)
                sb.Append($"<color=#7CE8B4><i>• {safeBody}</i></color>");
            else if (m.channel == 3)
            {
                string pTag = GameLocalization.T("[Party]", "[ปาร์ตี้]");
                sb.Append($"<color=#6CE0FF><b>{pTag} {safeSender}:</b></color> <color=#E8F8FF>{safeBody}</color>");
            }
            else
                sb.Append($"<color=#E6C98A><b>{safeSender}:</b></color> <color=#F5EFE0>{safeBody}</color>");
        }
        _feedText.text = sb.ToString();
    }

    private void Update()
    {
        var local = PlayerCombat.Local;
        bool inGameplay = local != null && local.IsSpawned;
        if (_root != null && _root.activeSelf != inGameplay)
        {
            _root.SetActive(inGameplay);
            if (!inGameplay)
            {
                SetTyping(false);
                SetQuickPingOpen(false);
                _messages.Clear();
                _lastActivityTime = -100f;
                if (_feedText != null) _feedText.text = string.Empty;
            }
        }
        if (!inGameplay) return;

        var kb = Keyboard.current;
        if (kb != null)
        {
            if (IsTyping)
            {
                if (kb.escapeKey.wasPressedThisFrame)
                {
                    GameplayInput.MarkEscapeConsumed();
                    SetTyping(false);
                }
                else if ((kb.enterKey.wasPressedThisFrame || kb.numpadEnterKey.wasPressedThisFrame) && Time.frameCount > _typingOpenedFrame)
                {
                    SubmitCurrentInput();
                }
            }
            else if (!GameplayInput.IsBlocked)
            {
                if ((kb.enterKey.wasPressedThisFrame || kb.numpadEnterKey.wasPressedThisFrame) && !FishingController.IsActivelyFishing && !FishingController.WasCatchDismissedThisFrame)
                {
                    SetQuickPingOpen(false);
                    SetTyping(true);
                }
                else if (GameUserSettings.WasPressedThisFrame(GameKeyAction.QuickPing) && !FishingController.IsActivelyFishing)
                {
                    SetQuickPingOpen(!IsQuickPingOpen);
                }
                else if (IsQuickPingOpen)
                {
                    if (kb.escapeKey.wasPressedThisFrame)
                    {
                        GameplayInput.MarkEscapeConsumed();
                        SetQuickPingOpen(false);
                    }
                    else if (kb.digit1Key.wasPressedThisFrame) SendQuickPing(0);
                    else if (kb.digit2Key.wasPressedThisFrame) SendQuickPing(1);
                    else if (kb.digit3Key.wasPressedThisFrame) SendQuickPing(2);
                    else if (kb.digit4Key.wasPressedThisFrame) SendQuickPing(3);
                }
            }
        }

        // ปุ่มเปิดแชทขนาดกะทัดรัดด้านซ้ายล่าง (จางลงเมื่อไม่ได้ชี้ และหรี่แสงพิเศษขณะสู้เวิลด์บอสไม่ให้กวนสายตา)
        if (_chatToggleBtnObj != null)
        {
            bool showToggle = !IsTyping && !GameplayInput.IsBlocked;
            if (_chatToggleBtnObj.activeSelf != showToggle)
            {
                _chatToggleBtnObj.SetActive(showToggle);
                if (!showToggle) _chatToggleHovered = false;
            }
            if (showToggle && _chatToggleGroup != null)
            {
                bool inBossFight = BossHudUI.Instance != null && BossHudUI.Instance.IsVisible;
                float targetToggleAlpha = (_chatToggleHovered || IsQuickPingOpen)
                    ? 1f
                    : (inBossFight ? 0.18f : 0.48f);
                _chatToggleGroup.alpha = Mathf.MoveTowards(_chatToggleGroup.alpha, targetToggleAlpha, Time.unscaledDeltaTime * 5f);
            }
        }

        // จางกล่องข้อความอัตโนมัติหลังไม่มีความเคลื่อนไหว เพื่อไม่ให้รกจอเวลาต่อสู้
        if (_feedGroup != null)
        {
            bool keepVisible = IsTyping || IsQuickPingOpen || (_messages.Count > 0 && (Time.unscaledTime - _lastActivityTime) < AutoFadeAfterSeconds);
            float targetAlpha = keepVisible ? 1f : 0f;
            _feedGroup.alpha = Mathf.MoveTowards(_feedGroup.alpha, targetAlpha, Time.unscaledDeltaTime * (keepVisible ? 6f : 1.6f));
        }
    }

    private int _typingOpenedFrame = -1;

    private static void EnsureEventSystemExists()
    {
        if (EventSystem.current != null) return;
        var esGo = new GameObject("EventSystem", typeof(EventSystem));
        esGo.AddComponent<UnityEngine.InputSystem.UI.InputSystemUIInputModule>();
    }

    private System.Collections.IEnumerator FocusInputNextFrame()
    {
        yield return null;
        if (!IsTyping || _inputField == null) yield break;
        EnsureEventSystemExists();
        if (EventSystem.current != null)
            EventSystem.current.SetSelectedGameObject(_inputField.gameObject);
        _inputField.Select();
        _inputField.ActivateInputField();
        _inputField.MoveTextEnd(false);
    }

    private void SetTyping(bool typing)
    {
        if (typing == IsTyping) return;
        IsTyping = typing;

        if (_inputBar != null) _inputBar.SetActive(typing);
        if (typing)
        {
            _typingOpenedFrame = Time.frameCount;
            EnsureEventSystemExists();
            var pm = PartyManager.Instance;
            if (_partyChannelOnly && (pm == null || !pm.IsInParty))
                _partyChannelOnly = false;
            RefreshChannelButton();
            _lastActivityTime = Time.unscaledTime;
            if (!_pushedBlocker)
            {
                _pushedBlocker = true;
                GameplayInput.PushBlocker("CoopChatUI");
            }
            if (_inputField != null)
            {
                _inputField.text = string.Empty;
                _inputField.interactable = true;
                if (EventSystem.current != null)
                    EventSystem.current.SetSelectedGameObject(_inputField.gameObject);
                _inputField.Select();
                _inputField.ActivateInputField();
                StartCoroutine(FocusInputNextFrame());
            }
        }
        else
        {
            if (_pushedBlocker)
            {
                _pushedBlocker = false;
                GameplayInput.PopBlocker("CoopChatUI");
            }
            if (EventSystem.current != null && _inputField != null && EventSystem.current.currentSelectedGameObject == _inputField.gameObject)
                EventSystem.current.SetSelectedGameObject(null);
        }
    }

    private void SetQuickPingOpen(bool open)
    {
        IsQuickPingOpen = open;
        if (_quickPingBar != null) _quickPingBar.SetActive(open);
        if (open) _lastActivityTime = Time.unscaledTime;
    }

    private void ToggleChatChannel()
    {
        var pm = PartyManager.Instance;
        if (!_partyChannelOnly && (pm == null || !pm.IsInParty))
        {
            PlayerStatusHud.Instance?.ShowToast(
                GameLocalization.T("Join a Party [P] to use Party Chat.", "เข้าร่วมปาร์ตี้ [P] ก่อนเพื่อใช้ช่องแชทปาร์ตี้"),
                new Color(1f, 0.72f, 0.36f), 2.2f);
            return;
        }
        _partyChannelOnly = !_partyChannelOnly;
        RefreshChannelButton();
        if (_inputField != null) _inputField.ActivateInputField();
    }

    private void RefreshChannelButton()
    {
        if (_channelBtnText == null) return;
        _channelBtnText.text = _partyChannelOnly
            ? GameLocalization.T("Party", "ปาร์ตี้")
            : GameLocalization.T("Room", "ห้องรวม");
        _channelBtnText.color = _partyChannelOnly
            ? new Color(0.42f, 0.90f, 1f, 1f)
            : GrimoireTheme.BrassGoldBright;
    }

    private void SubmitCurrentInput()
    {
        string msg = _inputField != null ? _inputField.text.Trim() : string.Empty;
        SetTyping(false);
        if (string.IsNullOrEmpty(msg)) return;

        if (HandleLocalSlashCommand(msg))
            return;

        BroadcastMessage(msg, channel: _partyChannelOnly ? 3 : 0);
    }

    private bool HandleLocalSlashCommand(string raw)
    {
        if (!raw.StartsWith("/")) return false;
        if (raw.StartsWith("/mute ", System.StringComparison.OrdinalIgnoreCase))
        {
            string target = raw.Substring(6).Trim();
            if (!string.IsNullOrEmpty(target))
            {
                _mutedSenders.Add(target);
                AppendMessage("System", GameLocalization.Tf("Muted chat from '{0}'. Type /unmute {0} to unmute.", "ปิดเสียงแชทจาก '{0}' แล้ว พิมพ์ /unmute {0} เพื่อปลดบล็อก", target), 2);
            }
            return true;
        }
        if (raw.StartsWith("/unmute ", System.StringComparison.OrdinalIgnoreCase))
        {
            string target = raw.Substring(8).Trim();
            if (!string.IsNullOrEmpty(target) && _mutedSenders.Remove(target))
            {
                AppendMessage("System", GameLocalization.Tf("Unmuted '{0}'.", "ปลดบล็อกแชทของ '{0}' แล้ว", target), 2);
            }
            return true;
        }
        if (raw.Equals("/help", System.StringComparison.OrdinalIgnoreCase))
        {
            AppendMessage("System", GameLocalization.T("Chat commands: /mute <name>, /unmute <name>", "คำสั่งแชท: /mute <ชื่อ>, /unmute <ชื่อ>"), 2);
            return true;
        }
        return false;
    }

    private void SendQuickPing(int index)
    {
        SetQuickPingOpen(false);
        string text = index switch
        {
            0 => GameLocalization.T("Need Help Here!", "ช่วยด้วย! มาตรงนี้ที!"),
            1 => GameLocalization.T("World Boss Here — Group Up!", "บอสอยู่ตรงนี้ — รวมพลเลย!"),
            2 => GameLocalization.T("Downed! Please Revive Me!", "ล้มแล้ว! ชุบฉันที!"),
            _ => GameLocalization.T("Follow Me!", "ตามฉันมาเลย!")
        };
        BroadcastMessage(text, channel: 1);
    }

    private float _nextBroadcastAllowedAt;

    private void BroadcastMessage(string message, int channel)
    {
        var local = PlayerCombat.Local;
        if (local == null || !local.IsSpawned) return;
        float cd = channel == 1 ? 1.5f : 0.65f;
        if (Time.unscaledTime < _nextBroadcastAllowedAt) return;
        _nextBroadcastAllowedAt = Time.unscaledTime + cd;

        string sender = PartyManager.GetDisplayName(local);
        if (message.Length > 60) message = message.Substring(0, 60);

        if (local.Runner != null && local.Runner.IsRunning)
        {
            local.RPC_BroadcastCoopChat(message, channel);
        }
        else
        {
            AppendMessage(sender, message, channel);
        }
    }

    private void RefreshLocalizedLabels()
    {
        if (_chatToggleBtnText != null)
        {
            string pingKey = GameUserSettings.GetKeyLabel(GameKeyAction.QuickPing);
            _chatToggleBtnText.text = GameLocalization.Tf("[Enter] Chat  •  [{0}] Ping", "[Enter] แชท  •  [{0}] เรียก", pingKey);
        }
        RefreshChannelButton();
        if (_inputPlaceholder != null)
            _inputPlaceholder.text = GameLocalization.T("Type message... [Enter Send, Esc Cancel]", "พิมพ์ข้อความ... [Enter ส่ง, Esc ยกเลิก]");
        if (_sendBtnText != null)
            _sendBtnText.text = GameLocalization.T("Send", "ส่ง");

        if (_pingBtnLabels != null && _pingBtnLabels.Length == 4)
        {
            if (_pingBtnLabels[0] != null) _pingBtnLabels[0].text = GameLocalization.T("[1] Help!", "[1] ช่วยด้วย!");
            if (_pingBtnLabels[1] != null) _pingBtnLabels[1].text = GameLocalization.T("[2] Boss!", "[2] บอส!");
            if (_pingBtnLabels[2] != null) _pingBtnLabels[2].text = GameLocalization.T("[3] Revive!", "[3] ชุบที!");
            if (_pingBtnLabels[3] != null) _pingBtnLabels[3].text = GameLocalization.T("[4] Follow", "[4] ตามมา");
        }
    }

    private void BuildUi()
    {
        var canvasGo = new GameObject("CoopChatCanvas");
        canvasGo.transform.SetParent(transform, false);
        UITheme.ConfigureCanvas(canvasGo, UISortOrder.PartyHud + 1, addRaycaster: true);

        _root = new GameObject("CoopChatRoot", typeof(RectTransform));
        _root.transform.SetParent(canvasGo.transform, false);
        var rrt = (RectTransform)_root.transform;
        rrt.anchorMin = rrt.anchorMax = rrt.pivot = Vector2.zero;
        rrt.anchoredPosition = new Vector2(18f, 88f); // เหนือแถบ FPS+Ping (y=18..44) และ Save Badge (y=52..82) ไม่ให้ซ้อนทับกัน
        rrt.sizeDelta = new Vector2(404f, 224f);

        // 0. ปุ่มเปิดแชทขนาดกะทัดรัดด้านซ้ายล่าง (กดคลิกเปิดช่องพิมพ์ได้ทันทีโดยไม่ต้องเดาปุ่ม)
        var toggleGo = new GameObject("ChatTogglePill", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Button));
        toggleGo.transform.SetParent(rrt, false);
        var trt = (RectTransform)toggleGo.transform;
        trt.anchorMin = trt.anchorMax = trt.pivot = Vector2.zero;
        trt.anchoredPosition = Vector2.zero;
        trt.sizeDelta = new Vector2(184f, 28f);
        var tImg = toggleGo.GetComponent<Image>();
        var tBtn = toggleGo.GetComponent<Button>();
        GrimoireTheme.ApplySpriteSwapWoodButton(tBtn, tImg);
        tImg.color = new Color(0.92f, 0.88f, 0.82f, 0.82f);
        tBtn.onClick.AddListener(() =>
        {
            if (FishingController.IsActivelyFishing || GameplayInput.IsBlocked) return;
            SetQuickPingOpen(false);
            SetTyping(true);
        });
        var tLblGo = new GameObject("Label", typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
        tLblGo.transform.SetParent(trt, false);
        var tlrt = (RectTransform)tLblGo.transform;
        tlrt.anchorMin = Vector2.zero; tlrt.anchorMax = Vector2.one;
        tlrt.offsetMin = new Vector2(6f, 2f); tlrt.offsetMax = new Vector2(-6f, -2f);
        _chatToggleBtnText = tLblGo.GetComponent<Text>();
        _chatToggleBtnText.font = _font;
        _chatToggleBtnText.fontSize = 11;
        _chatToggleBtnText.fontStyle = FontStyle.Bold;
        _chatToggleBtnText.alignment = TextAnchor.MiddleCenter;
        _chatToggleBtnText.color = GrimoireTheme.BrassGoldBright;
        _chatToggleBtnText.raycastTarget = false;
        GameLocalization.EnsureThaiVerticalSafe(_chatToggleBtnText);
        _chatToggleBtnObj = toggleGo;
        _chatToggleGroup = toggleGo.AddComponent<CanvasGroup>();
        _chatToggleGroup.alpha = 0.48f;
        var hoverTrigger = toggleGo.AddComponent<EventTrigger>();
        var enterEntry = new EventTrigger.Entry { eventID = EventTriggerType.PointerEnter };
        enterEntry.callback.AddListener(_ => _chatToggleHovered = true);
        hoverTrigger.triggers.Add(enterEntry);
        var exitEntry = new EventTrigger.Entry { eventID = EventTriggerType.PointerExit };
        exitEntry.callback.AddListener(_ => _chatToggleHovered = false);
        hoverTrigger.triggers.Add(exitEntry);

        // 1. กล่องข้อความแชท (Auto-Fade เมื่อไม่มีข้อความใหม่)
        var feedGo = new GameObject("ChatFeedPanel", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        feedGo.transform.SetParent(rrt, false);
        var feedImg = feedGo.GetComponent<Image>();
        Sprite plaque = GrimoireTheme.GetTooltipDarkSprite();
        if (plaque != null)
            GrimoireTheme.ApplySliced(feedImg, plaque, new Color(0.92f, 0.88f, 0.82f, 0.84f));
        else
            UITheme.ApplySlicedStyle(feedImg, new Color(0.08f, 0.06f, 0.05f, 0.82f));
        feedImg.raycastTarget = false;

        _feedGroup = feedGo.AddComponent<CanvasGroup>();
        _feedGroup.alpha = 0f;
        _feedGroup.blocksRaycasts = false;
        _feedGroup.interactable = false;

        var frt = (RectTransform)feedGo.transform;
        frt.anchorMin = frt.anchorMax = frt.pivot = Vector2.zero;
        frt.anchoredPosition = new Vector2(0f, 44f);
        frt.sizeDelta = new Vector2(404f, 134f);

        var feedTxtGo = new GameObject("FeedText", typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
        feedTxtGo.transform.SetParent(frt, false);
        var ftrt = (RectTransform)feedTxtGo.transform;
        ftrt.anchorMin = Vector2.zero;
        ftrt.anchorMax = Vector2.one;
        ftrt.offsetMin = new Vector2(14f, 10f);
        ftrt.offsetMax = new Vector2(-14f, -10f);
        if (frt.GetComponent<RectMask2D>() == null)
            frt.gameObject.AddComponent<RectMask2D>();
        _feedText = feedTxtGo.GetComponent<Text>();
        _feedText.font = _font;
        _feedText.fontSize = 13;
        _feedText.alignment = TextAnchor.LowerLeft;
        _feedText.supportRichText = true;
        _feedText.horizontalOverflow = HorizontalWrapMode.Wrap;
        _feedText.verticalOverflow = VerticalWrapMode.Overflow;
        _feedText.raycastTarget = false;
        UITheme.AddOutline(_feedText.gameObject);

        // 2. แถบปุ่ม Quick Ping ด่วน [T] (อยู่เหนือช่องแชท)
        _quickPingBar = new GameObject("QuickPingBar", typeof(RectTransform));
        _quickPingBar.transform.SetParent(rrt, false);
        var qrt = (RectTransform)_quickPingBar.transform;
        qrt.anchorMin = qrt.anchorMax = qrt.pivot = Vector2.zero;
        qrt.anchoredPosition = new Vector2(0f, 184f);
        qrt.sizeDelta = new Vector2(404f, 34f);

        float btnW = 96f;
        float gap = 6f;
        for (int i = 0; i < 4; i++)
        {
            int idx = i;
            var bGo = new GameObject($"PingBtn_{i}", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Button));
            bGo.transform.SetParent(qrt, false);
            var brt = (RectTransform)bGo.transform;
            brt.anchorMin = brt.anchorMax = brt.pivot = Vector2.zero;
            brt.anchoredPosition = new Vector2(i * (btnW + gap), 0f);
            brt.sizeDelta = new Vector2(btnW, 34f);

            var bImg = bGo.GetComponent<Image>();
            var btn = bGo.GetComponent<Button>();
            GrimoireTheme.ApplySpriteSwapWoodButton(btn, bImg);
            btn.onClick.AddListener(() => SendQuickPing(idx));

            var lblGo = new GameObject("Text", typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
            lblGo.transform.SetParent(brt, false);
            var lrt = (RectTransform)lblGo.transform;
            lrt.anchorMin = Vector2.zero;
            lrt.anchorMax = Vector2.one;
            lrt.offsetMin = new Vector2(4f, 2f);
            lrt.offsetMax = new Vector2(-4f, -2f);
            var lbl = lblGo.GetComponent<Text>();
            lbl.font = _font;
            lbl.fontSize = 11;
            lbl.fontStyle = FontStyle.Bold;
            lbl.alignment = TextAnchor.MiddleCenter;
            lbl.color = GrimoireTheme.BrassGoldBright;
            lbl.raycastTarget = false;
            GameLocalization.EnsureThaiVerticalSafe(lbl);
            _pingBtnLabels[i] = lbl;
        }
        _quickPingBar.SetActive(false);

        // 3. ช่องพิมพ์แชท [Enter] + ปุ่มสลับช่อง Room/Party
        _inputBar = new GameObject("ChatInputBar", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        _inputBar.transform.SetParent(rrt, false);
        var inImg = _inputBar.GetComponent<Image>();
        if (plaque != null)
            GrimoireTheme.ApplySliced(inImg, plaque, Color.white);
        else
            UITheme.ApplySlicedStyle(inImg, UITheme.ObsidianPanel);
        var irt = (RectTransform)_inputBar.transform;
        irt.anchorMin = irt.anchorMax = irt.pivot = Vector2.zero;
        irt.anchoredPosition = Vector2.zero;
        irt.sizeDelta = new Vector2(404f, 44f);

        var chGo = new GameObject("ChannelBtn", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Button));
        chGo.transform.SetParent(irt, false);
        var chRt = (RectTransform)chGo.transform;
        chRt.anchorMin = new Vector2(0f, 0.5f); chRt.anchorMax = new Vector2(0f, 0.5f); chRt.pivot = new Vector2(0f, 0.5f);
        chRt.anchoredPosition = new Vector2(8f, 0f); chRt.sizeDelta = new Vector2(66f, 28f);
        var chImg = chGo.GetComponent<Image>();
        _channelBtn = chGo.GetComponent<Button>();
        GrimoireTheme.ApplySpriteSwapWoodButton(_channelBtn, chImg);
        _channelBtn.onClick.AddListener(ToggleChatChannel);
        var chLblGo = new GameObject("Text", typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
        chLblGo.transform.SetParent(chRt, false);
        var chlrt = (RectTransform)chLblGo.transform;
        chlrt.anchorMin = Vector2.zero; chlrt.anchorMax = Vector2.one;
        chlrt.offsetMin = Vector2.zero; chlrt.offsetMax = Vector2.zero;
        _channelBtnText = chLblGo.GetComponent<Text>();
        _channelBtnText.font = _font;
        _channelBtnText.fontSize = 11;
        _channelBtnText.fontStyle = FontStyle.Bold;
        _channelBtnText.alignment = TextAnchor.MiddleCenter;
        _channelBtnText.raycastTarget = false;
        GameLocalization.EnsureThaiVerticalSafe(_channelBtnText);

        var fieldGo = new GameObject("InputField", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(InputField));
        fieldGo.transform.SetParent(irt, false);
        var fieldImg = fieldGo.GetComponent<Image>();
        fieldImg.color = new Color(0.08f, 0.06f, 0.05f, 0.85f);
        var fieldRt = (RectTransform)fieldGo.transform;
        fieldRt.anchorMin = Vector2.zero;
        fieldRt.anchorMax = Vector2.one;
        fieldRt.offsetMin = new Vector2(78f, 5f);
        fieldRt.offsetMax = new Vector2(-74f, -5f);

        var phGo = new GameObject("Placeholder", typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
        phGo.transform.SetParent(fieldRt, false);
        var phRt = (RectTransform)phGo.transform;
        phRt.anchorMin = Vector2.zero; phRt.anchorMax = Vector2.one;
        phRt.offsetMin = new Vector2(8f, 2f); phRt.offsetMax = new Vector2(-8f, -2f);
        _inputPlaceholder = phGo.GetComponent<Text>();
        _inputPlaceholder.font = _font;
        _inputPlaceholder.fontSize = 12;
        _inputPlaceholder.fontStyle = FontStyle.Italic;
        _inputPlaceholder.alignment = TextAnchor.MiddleLeft;
        _inputPlaceholder.color = new Color(0.72f, 0.66f, 0.56f, 0.78f);
        _inputPlaceholder.raycastTarget = false;
        GameLocalization.EnsureThaiVerticalSafe(_inputPlaceholder);

        var txtGo = new GameObject("Text", typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
        txtGo.transform.SetParent(fieldRt, false);
        var txtRt = (RectTransform)txtGo.transform;
        txtRt.anchorMin = Vector2.zero; txtRt.anchorMax = Vector2.one;
        txtRt.offsetMin = new Vector2(8f, 0f); txtRt.offsetMax = new Vector2(-8f, 0f);
        var inTxt = txtGo.GetComponent<Text>();
        inTxt.font = _font;
        inTxt.fontSize = 14;
        inTxt.alignment = TextAnchor.MiddleLeft;
        inTxt.color = Color.white;
        inTxt.supportRichText = false;
        inTxt.horizontalOverflow = HorizontalWrapMode.Overflow;
        GameLocalization.EnsureThaiVerticalSafe(inTxt);

        _inputField = fieldGo.GetComponent<InputField>();
        _inputField.targetGraphic = fieldImg;
        _inputField.textComponent = inTxt;
        _inputField.placeholder = _inputPlaceholder;
        _inputField.caretColor = GrimoireTheme.BrassGoldBright;
        _inputField.caretWidth = 2;
        _inputField.customCaretColor = true;
        _inputField.selectionColor = new Color(0.88f, 0.68f, 0.24f, 0.35f);
        _inputField.lineType = InputField.LineType.SingleLine;
        _inputField.characterLimit = 60;
        _inputField.onSubmit.AddListener(_ =>
        {
            if (IsTyping && Time.frameCount > _typingOpenedFrame)
                SubmitCurrentInput();
        });

        var sendGo = new GameObject("SendBtn", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Button));
        sendGo.transform.SetParent(irt, false);
        var srt = (RectTransform)sendGo.transform;
        srt.anchorMin = new Vector2(1f, 0.5f);
        srt.anchorMax = new Vector2(1f, 0.5f);
        srt.pivot = new Vector2(1f, 0.5f);
        srt.anchoredPosition = new Vector2(-8f, 0f);
        srt.sizeDelta = new Vector2(64f, 28f);
        var sendImg = sendGo.GetComponent<Image>();
        var sendBtn = sendGo.GetComponent<Button>();
        GrimoireTheme.ApplySpriteSwapWoodButton(sendBtn, sendImg);
        sendBtn.onClick.AddListener(SubmitCurrentInput);

        var sendLblGo = new GameObject("Text", typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
        sendLblGo.transform.SetParent(srt, false);
        var slrt = (RectTransform)sendLblGo.transform;
        slrt.anchorMin = Vector2.zero; slrt.anchorMax = Vector2.one;
        slrt.offsetMin = Vector2.zero; slrt.offsetMax = Vector2.zero;
        _sendBtnText = sendLblGo.GetComponent<Text>();
        _sendBtnText.font = _font;
        _sendBtnText.fontSize = 12;
        _sendBtnText.fontStyle = FontStyle.Bold;
        _sendBtnText.alignment = TextAnchor.MiddleCenter;
        _sendBtnText.color = GrimoireTheme.BrassGoldBright;
        _sendBtnText.raycastTarget = false;

        _inputBar.SetActive(false);
        _root.SetActive(false);
    }
}
