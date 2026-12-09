using System.Collections.Generic;
using Fusion;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

/// <summary>
/// UI ระบบปาร์ตี้ Co-op แบบ Editable uGUI Canvas Prefab (UI_PartyHUD):
///   1. แถบสมาชิกปาร์ตี้ด้านซ้ายจอ (Party HUD): แสดงชื่อ, เลเวล, หลอด HP สด, ระยะห่าง, และสถานะ DOWNED [Hold G]
///   2. หน้าต่างจัดการปาร์ตี้ ([P]): แสดงผู้เล่นทั้งหมดในห้องพร้อมปุ่ม Invite และปุ่ม Leave Party
///   3. กล่องแจ้งเตือนคำเชิญเข้าปาร์ตี้ (Accept [Y] / Decline [N])
/// </summary>
[DisallowMultipleComponent]
public sealed class PartyHudUI : MonoBehaviour
{
    public static PartyHudUI Instance { get; private set; }

    [Header("1. Live Left-Side Party HUD")]
    [SerializeField] private GameObject partyListRoot;
    [SerializeField] private Transform memberContainer;
    [SerializeField] private GameObject memberRowTemplate;

    [Header("2. Party Invite & Roster Modal ([P])")]
    [SerializeField] private Key togglePartyKey = Key.P;
    [SerializeField] private GameObject partyModalRoot;
    [SerializeField] private TMP_Text modalStatusText;
    [SerializeField] private Transform roomPlayerContainer;
    [SerializeField] private GameObject roomPlayerRowTemplate;
    [SerializeField] private Button leavePartyButton;
    [SerializeField] private Button closeModalButton;

    [Header("3. Incoming Party Invite Popup")]
    [SerializeField] private GameObject invitePopupRoot;
    [SerializeField] private TMP_Text inviteMessageText;
    [SerializeField] private Button acceptInviteButton;
    [SerializeField] private Button declineInviteButton;

    public bool IsModalOpen { get; private set; }

    private struct MemberRowBinding
    {
        public GameObject root;
        public PlayerRef playerRef;
        public Image avatarImage;
        public Image avatarFrame;
        public TMP_Text nameText;
        public TMP_Text hpText;
        public Image hpFill;
        // แคชค่าเดิมสำหรับ Zero-GC Dirty Check
        public bool initialized;
        public bool lastDead;
        public bool lastLeader;
        public int lastLevel;
        public int lastDistInt;
        public int lastHp;
        public int lastMaxHp;
        public int lastAvatarIdx;
        public string lastNick;
        public GameLanguage lastLang;
    }

    private readonly List<MemberRowBinding> _memberRows = new List<MemberRowBinding>();
    private readonly List<GameObject> _roomRows = new List<GameObject>();
    private float _nextRefreshAt;
    private string _lastInviteSender;

    private Button _readyCheckModalBtn;
    private GameObject _readyPopupRoot;
    private Text _readyPopupTitle;
    private Text _readyPopupBody;
    private GameObject _readyBtnRow;
    private Text _readyYesBtnText;
    private Text _readyNoBtnText;
    private ScrollRect _roomListScrollRect;

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;
        ApplyGrimoireTheme();
        BuildReadyCheckUi();

        if (memberRowTemplate != null) memberRowTemplate.SetActive(false);
        if (roomPlayerRowTemplate != null) roomPlayerRowTemplate.SetActive(false);
        if (roomPlayerContainer != null)
            _roomListScrollRect = GrimoireScrollHelper.WrapVerticalScroll(roomPlayerContainer);
        if (partyListRoot != null) partyListRoot.SetActive(false);
        if (partyModalRoot != null) partyModalRoot.SetActive(false);
        if (invitePopupRoot != null) invitePopupRoot.SetActive(false);

        if (leavePartyButton != null)
            leavePartyButton.onClick.AddListener(() =>
            {
                PartyManager.EnsureExists().LeaveParty();
                RefreshAll();
            });
        if (closeModalButton != null)
            closeModalButton.onClick.AddListener(() => SetModalOpen(false));
        if (acceptInviteButton != null)
            acceptInviteButton.onClick.AddListener(() =>
            {
                PartyManager.EnsureExists().AcceptPendingInvite();
                RefreshAll();
            });
        if (declineInviteButton != null)
            declineInviteButton.onClick.AddListener(() =>
            {
                PartyManager.EnsureExists().DeclinePendingInvite();
                RefreshAll();
            });
    }

    private void ApplyGrimoireTheme()
    {
        Sprite leather = GrimoireTheme.GetLeatherCoverSprite();
        Sprite plaque = GrimoireTheme.GetTooltipDarkSprite();

        if (partyModalRoot != null)
        {
            var modalImg = partyModalRoot.GetComponent<Image>();
            if (modalImg != null && leather != null)
                GrimoireTheme.ApplySliced(modalImg, leather, Color.white);
            var headerBar = partyModalRoot.transform.Find("HeaderBar")?.GetComponent<Image>();
            if (headerBar != null) headerBar.color = new Color(0.16f, 0.11f, 0.07f, 0.95f);
            var titleTmp = partyModalRoot.transform.Find("HeaderBar/TitleText")?.GetComponent<TMP_Text>();
            if (titleTmp != null) titleTmp.color = GrimoireTheme.BrassGoldBright;
        }
        if (modalStatusText != null) modalStatusText.color = GrimoireTheme.ParchmentMid;

        if (invitePopupRoot != null)
        {
            var popImg = invitePopupRoot.GetComponent<Image>();
            if (popImg != null && plaque != null)
                GrimoireTheme.ApplySliced(popImg, plaque, new Color(0.96f, 0.92f, 0.86f, 0.96f));
        }
        if (inviteMessageText != null)
        {
            GameLocalization.EnsureTmpThaiSupport(inviteMessageText);
            inviteMessageText.color = GrimoireTheme.ParchmentLight;
            inviteMessageText.enableAutoSizing = true;
            inviteMessageText.fontSizeMin = 11f;
            inviteMessageText.fontSizeMax = 15f;
        }

        if (partyListRoot != null)
        {
            var headerTmp = partyListRoot.transform.Find("PartyHeader")?.GetComponent<TMP_Text>();
            if (headerTmp != null) headerTmp.color = GrimoireTheme.BrassGoldBright;
        }

        StyleWoodTmpButton(leavePartyButton, new Color(1.0f, 0.80f, 0.76f, 1f));
        StyleWoodTmpButton(closeModalButton, GrimoireTheme.WaxSealText);
        StyleWoodTmpButton(acceptInviteButton, new Color(0.68f, 1f, 0.76f, 1f));
        StyleWoodTmpButton(declineInviteButton, new Color(1f, 0.72f, 0.68f, 1f));
    }

    private static void StyleWoodTmpButton(Button btn, Color textColor)
    {
        if (btn == null) return;
        var img = btn.GetComponent<Image>();
        if (img != null) GrimoireTheme.ApplySpriteSwapWoodButton(btn, img);
        var lbl = btn.GetComponentInChildren<TMP_Text>();
        if (lbl != null)
        {
            GameLocalization.EnsureTmpThaiSupport(lbl);
            lbl.color = textColor;
            lbl.enableAutoSizing = true;
            lbl.fontSizeMin = 11f;
            lbl.fontSizeMax = 16f;
            lbl.margin = new Vector4(8f, 2f, 8f, 2f);
        }
    }

    private void OnEnable()
    {
        PartyManager.PartyChanged += RefreshAll;
    }

    private void OnDisable()
    {
        PartyManager.PartyChanged -= RefreshAll;
        if (IsModalOpen)
            SetModalOpen(false);
    }

    private void OnDestroy()
    {
        if (IsModalOpen) GameplayInput.PopBlocker("PartyHudUI");
        if (Instance == this) Instance = null;
    }

    private void Update()
    {
        var local = PlayerCombat.Local;
        bool localDead = local != null && local.IsSpawned && local.IsDead;
        if (IsModalOpen && localDead)
        {
            SetModalOpen(false);
        }

        var kb = Keyboard.current;
        if (kb != null)
        {
            bool pressedParty = GameUserSettings.WasPressedThisFrame(GameKeyAction.PartyMenu)
                || (GameUserSettings.GetKey(GameKeyAction.PartyMenu) == Key.P && togglePartyKey != Key.P && kb[togglePartyKey].wasPressedThisFrame);
            if (pressedParty)
            {
                if (IsModalOpen)
                    SetModalOpen(false);
                else if (!GameplayInput.IsBlocked && !localDead)
                    SetModalOpen(true);
            }
            else if (IsModalOpen && kb.escapeKey.wasPressedThisFrame)
            {
                GameplayInput.MarkEscapeConsumed();
                SetModalOpen(false);
            }

            var pm = PartyManager.Instance;
            if (pm != null && pm.HasPendingInvite && !IsModalOpen && !GameplayInput.IsBlocked && !localDead)
            {
                if (kb.yKey.wasPressedThisFrame) { pm.AcceptPendingInvite(); RefreshAll(); }
                else if (kb.nKey.wasPressedThisFrame) { pm.DeclinePendingInvite(); RefreshAll(); }
            }
        }

        if (Time.unscaledTime >= _nextRefreshAt)
        {
            _nextRefreshAt = Time.unscaledTime + 0.2f;
            UpdateLiveMemberBars();
            UpdateInvitePopup();
            UpdateReadyCheckPopup();
            if (IsModalOpen) RebuildRoomPlayerListIfDirty();
        }
    }

    public void SetModalOpen(bool open)
    {
        if (open == IsModalOpen) return;
        if (open && GameplayInput.IsBlocked) return;

        IsModalOpen = open;
        if (partyModalRoot != null)
        {
            partyModalRoot.SetActive(open);
            if (open) UIModalAnimator.PlayOpen(partyModalRoot);
        }
        if (open)
        {
            GameplayInput.PushBlocker("PartyHudUI");
            PartyManager.EnsureExists();
            RefreshAll();
        }
        else
        {
            GameplayInput.PopBlocker("PartyHudUI");
        }
    }

    public void RefreshAll()
    {
        RebuildMemberHudRows();
        UpdateLiveMemberBars();
        UpdateInvitePopup();
        UpdateReadyCheckPopup();
        if (IsModalOpen) RebuildRoomPlayerList(force: true);
    }

    private void BuildReadyCheckUi()
    {
        Font font = UITheme.GetFont();

        // 1. ปุ่ม Ready Check สำหรับหัวหน้าปาร์ตี้ในหน้าต่าง [P]
        if (partyModalRoot != null && leavePartyButton != null)
        {
            var btnGo = new GameObject("ReadyCheckBtn", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Button));
            btnGo.transform.SetParent(leavePartyButton.transform.parent, false);
            var brt = (RectTransform)btnGo.transform;
            var lrt = leavePartyButton.GetComponent<RectTransform>();
            if (lrt != null)
            {
                brt.anchorMin = lrt.anchorMin;
                brt.anchorMax = lrt.anchorMax;
                brt.pivot = lrt.pivot;
                brt.sizeDelta = new Vector2(170f, lrt.sizeDelta.y);
                float rcX = lrt.anchorMin.x >= 0.5f
                    ? (lrt.anchoredPosition.x - lrt.sizeDelta.x - 12f)
                    : (lrt.anchoredPosition.x + lrt.sizeDelta.x + 12f);
                brt.anchoredPosition = new Vector2(rcX, lrt.anchoredPosition.y);
            }
            var bImg = btnGo.GetComponent<Image>();
            _readyCheckModalBtn = btnGo.GetComponent<Button>();
            GrimoireTheme.ApplySpriteSwapWoodButton(_readyCheckModalBtn, bImg);
            _readyCheckModalBtn.onClick.AddListener(() =>
            {
                GameAudioManager.Play(GameSfxCue.UiClick);
                if (PartyManager.EnsureExists().StartReadyCheck())
                    SetModalOpen(false);
            });

            var lblGo = new GameObject("Text", typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
            lblGo.transform.SetParent(brt, false);
            var trt = (RectTransform)lblGo.transform;
            trt.anchorMin = Vector2.zero; trt.anchorMax = Vector2.one;
            trt.offsetMin = new Vector2(8f, 2f); trt.offsetMax = new Vector2(-8f, -2f);
            var lbl = lblGo.GetComponent<Text>();
            lbl.font = font;
            lbl.fontSize = 13;
            lbl.fontStyle = FontStyle.Bold;
            lbl.alignment = TextAnchor.MiddleCenter;
            lbl.resizeTextForBestFit = true;
            lbl.resizeTextMinSize = 10;
            lbl.resizeTextMaxSize = 13;
            lbl.color = GrimoireTheme.BrassGoldBright;
            lbl.text = GameLocalization.T("Ready Check", "เช็คความพร้อม");
            lbl.raycastTarget = false;
            GameLocalization.EnsureThaiVerticalSafe(lbl);
            btnGo.SetActive(false);
        }

        // 2. กล่องป๊อปอัป Ready Check กลางบนจอสำหรับสมาชิกทุกคนในปาร์ตี้
        Transform canvasParent = invitePopupRoot != null ? invitePopupRoot.transform.parent : transform;
        var popGo = new GameObject("ReadyCheckPopup", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        popGo.transform.SetParent(canvasParent, false);
        var popImg = popGo.GetComponent<Image>();
        Sprite plaque = GrimoireTheme.GetTooltipDarkSprite();
        if (plaque != null)
            GrimoireTheme.ApplySliced(popImg, plaque, new Color(0.96f, 0.92f, 0.86f, 0.97f));
        else
            UITheme.ApplySlicedStyle(popImg, UITheme.ObsidianPanel);
        UITheme.AddShadow(popGo, 4f);

        var prt = (RectTransform)popGo.transform;
        prt.anchorMin = prt.anchorMax = prt.pivot = new Vector2(0.5f, 1f);
        prt.anchoredPosition = new Vector2(0f, -156f);
        prt.sizeDelta = new Vector2(416f, 124f);

        _readyPopupTitle = MakeLegacyText(prt, font, "Title", 14, FontStyle.Bold, GrimoireTheme.BrassGoldBright,
            new Vector2(14f, -10f), new Vector2(388f, 24f));
        _readyPopupBody = MakeLegacyText(prt, font, "Body", 12, FontStyle.Bold, GrimoireTheme.ParchmentLight,
            new Vector2(14f, -38f), new Vector2(388f, 34f));

        _readyBtnRow = new GameObject("Buttons", typeof(RectTransform));
        _readyBtnRow.transform.SetParent(prt, false);
        var rowRt = (RectTransform)_readyBtnRow.transform;
        rowRt.anchorMin = rowRt.anchorMax = rowRt.pivot = new Vector2(0.5f, 0f);
        rowRt.anchoredPosition = new Vector2(0f, 12f);
        rowRt.sizeDelta = new Vector2(360f, 36f);

        MakeReadyActionBtn(rowRt, font, "ReadyYesBtn", -88f, new Color(0.58f, 1f, 0.72f, 1f),
            () => PartyManager.EnsureExists().RespondReadyCheck(true), out _readyYesBtnText);
        MakeReadyActionBtn(rowRt, font, "ReadyNoBtn", 88f, new Color(1f, 0.68f, 0.64f, 1f),
            () => PartyManager.EnsureExists().RespondReadyCheck(false), out _readyNoBtnText);

        popGo.SetActive(false);
        _readyPopupRoot = popGo;
    }

    private static Text MakeLegacyText(Transform parent, Font font, string name, int size, FontStyle style, Color col, Vector2 topLeftPos, Vector2 sizeDelta)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
        go.transform.SetParent(parent, false);
        var rt = (RectTransform)go.transform;
        rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0f, 1f);
        rt.anchoredPosition = topLeftPos;
        rt.sizeDelta = sizeDelta;
        var t = go.GetComponent<Text>();
        t.font = font;
        t.fontSize = size;
        t.fontStyle = style;
        t.alignment = TextAnchor.MiddleCenter;
        t.color = col;
        t.resizeTextForBestFit = true;
        t.resizeTextMinSize = Mathf.Max(9, size - 3);
        t.resizeTextMaxSize = size;
        t.raycastTarget = false;
        GameLocalization.EnsureThaiVerticalSafe(t);
        UITheme.AddOutline(go);
        return t;
    }

    private static void MakeReadyActionBtn(Transform parent, Font font, string name, float xOffset, Color textCol, UnityEngine.Events.UnityAction onClick, out Text lblOut)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Button));
        go.transform.SetParent(parent, false);
        var rt = (RectTransform)go.transform;
        rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
        rt.anchoredPosition = new Vector2(xOffset, 0f);
        rt.sizeDelta = new Vector2(162f, 34f);

        var img = go.GetComponent<Image>();
        var btn = go.GetComponent<Button>();
        GrimoireTheme.ApplySpriteSwapWoodButton(btn, img);
        btn.onClick.AddListener(() =>
        {
            GameAudioManager.Play(GameSfxCue.UiClick);
            onClick?.Invoke();
        });

        var tGo = new GameObject("Text", typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
        tGo.transform.SetParent(rt, false);
        var trt = (RectTransform)tGo.transform;
        trt.anchorMin = Vector2.zero; trt.anchorMax = Vector2.one;
        trt.offsetMin = new Vector2(4f, 2f); trt.offsetMax = new Vector2(-4f, -2f);
        lblOut = tGo.GetComponent<Text>();
        lblOut.font = font;
        lblOut.fontSize = 12;
        lblOut.fontStyle = FontStyle.Bold;
        lblOut.alignment = TextAnchor.MiddleCenter;
        lblOut.color = textCol;
        lblOut.resizeTextForBestFit = true;
        lblOut.resizeTextMinSize = 9;
        lblOut.resizeTextMaxSize = 12;
        lblOut.raycastTarget = false;
        GameLocalization.EnsureThaiVerticalSafe(lblOut);
    }

    private void UpdateReadyCheckPopup()
    {
        if (_readyPopupRoot == null) return;
        var pm = PartyManager.Instance;
        bool active = pm != null && pm.IsReadyCheckActive;
        if (_readyPopupRoot.activeSelf != active)
            _readyPopupRoot.SetActive(active);
        if (!active) return;

        int secs = Mathf.CeilToInt(pm.ReadyCheckRemaining);
        if (_readyPopupTitle != null)
            _readyPopupTitle.text = GameLocalization.Tf("★ PARTY READY CHECK  ({0}s) ★", "★ เช็คความพร้อมปาร์ตี้  ({0} วิ) ★", secs);
        if (_readyPopupBody != null)
            _readyPopupBody.text = GameLocalization.Tf(
                "{0} started a Ready Check   •   Ready: {1} / {2}",
                "{0} เริ่มเช็คความพร้อม   •   พร้อมแล้ว: {1} / {2}",
                pm.ReadyCheckInitiatorName, pm.ReadyYesCount, pm.Members.Count);
        if (_readyBtnRow != null)
            _readyBtnRow.SetActive(!pm.HasLocalRespondedReadyCheck);
        if (_readyYesBtnText != null)
            _readyYesBtnText.text = GameLocalization.T("READY!", "พร้อมลุย!");
        if (_readyNoBtnText != null)
            _readyNoBtnText.text = GameLocalization.T("NOT READY", "ยังไม่พร้อม");
    }

    private void UpdateInvitePopup()
    {
        if (invitePopupRoot == null) return;
        var pm = PartyManager.Instance;
        bool show = pm != null && pm.HasPendingInvite;
        if (invitePopupRoot.activeSelf != show)
        {
            invitePopupRoot.SetActive(show);
            if (!show) _lastInviteSender = null;
        }

        if (show)
        {
            // หลบหลอดเลือดบอสด้านบนอัตโนมัติถ้ากำลังสู้บอสอยู่ เพื่อไม่ให้ป๊อปอัปคำเชิญทับ BossHudUI
            bool bossHudVisible = BossHudUI.Instance != null && BossHudUI.Instance.IsVisible;
            var popRt = invitePopupRoot.GetComponent<RectTransform>();
            if (popRt != null)
            {
                float targetY = bossHudVisible ? -182f : -92f;
                if (!Mathf.Approximately(popRt.anchoredPosition.y, targetY))
                    popRt.anchoredPosition = new Vector2(popRt.anchoredPosition.x, targetY);
            }
        }

        if (show && inviteMessageText != null)
        {
            GameLocalization.EnsureTmpThaiSupport(inviteMessageText);
            string sender = pm.PendingInviteSenderName;
            string expected = GameLocalization.Tf(
                "{0} invited you to join their Party!\n<size=80%>[Y] Accept   •   [N] Decline</size>",
                "{0} เชิญคุณเข้าร่วมปาร์ตี้!\n<size=80%>[Y] ตอบรับ   •   [N] ปฏิเสธ</size>",
                sender);
            if (!string.Equals(inviteMessageText.text, expected, System.StringComparison.Ordinal))
            {
                _lastInviteSender = sender;
                inviteMessageText.text = expected;
            }
        }
    }

    private void RebuildMemberHudRows()
    {
        for (int i = 0; i < _memberRows.Count; i++)
        {
            if (_memberRows[i].root != null) Destroy(_memberRows[i].root);
        }
        _memberRows.Clear();

        var pm = PartyManager.Instance;
        bool inParty = pm != null && pm.IsInParty;
        bool showList = inParty && !GameplayInput.IsBlocked;
        if (partyListRoot != null)
        {
            partyListRoot.SetActive(showList);
            var headerTmp = partyListRoot.transform.Find("PartyHeader")?.GetComponent<TMP_Text>();
            if (headerTmp != null)
            {
                GameLocalization.EnsureTmpThaiSupport(headerTmp);
                headerTmp.text = GameLocalization.T("PARTY", "ปาร์ตี้");
            }
        }
        if (!inParty || memberContainer == null || memberRowTemplate == null) return;

        Sprite plaque = GrimoireTheme.GetTooltipDarkSprite();
        bool compactRaidMode = pm.Members.Count > 4;
        float rowHeight = compactRaidMode ? 36f : 50f;
        var memberVlg = memberContainer.GetComponent<VerticalLayoutGroup>();
        if (memberVlg != null) memberVlg.childControlHeight = true;
        float avSize = compactRaidMode ? 28f : 38f;
        float textLeftPad = compactRaidMode ? 42f : 52f;
        for (int i = 0; i < pm.Members.Count; i++)
        {
            PlayerRef mRef = pm.Members[i];
            GameObject row = Instantiate(memberRowTemplate, memberContainer);
            row.name = $"PartyMember_{mRef.PlayerId}";
            row.SetActive(true);
            var rowRt = row.GetComponent<RectTransform>();
            if (rowRt != null) rowRt.sizeDelta = new Vector2(rowRt.sizeDelta.x, rowHeight);
            var rowLe = row.GetComponent<LayoutElement>() ?? row.AddComponent<LayoutElement>();
            rowLe.preferredHeight = rowHeight;
            rowLe.minHeight = rowHeight;
            var rowBg = row.GetComponent<Image>();
            if (rowBg != null && plaque != null)
                GrimoireTheme.ApplySliced(rowBg, plaque, new Color(0.95f, 0.90f, 0.84f, 0.94f));

            // เพิ่มกรอบรูปโปรไฟล์ฮีโร่ 10 แบบด้านซ้ายของแถวสมาชิกปาร์ตี้ (ย่ออัตโนมัติเมื่อเกิน 4 คนไม่ให้ทับกล่องแชท)
            var avFrameGo = new GameObject("AvatarFrame", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            avFrameGo.transform.SetParent(row.transform, false);
            var avFrame = avFrameGo.GetComponent<Image>();
            avFrame.color = GrimoireTheme.BrassGold;
            avFrame.raycastTarget = false;
            var avFrt = (RectTransform)avFrameGo.transform;
            avFrt.anchorMin = avFrt.anchorMax = new Vector2(0f, 0.5f);
            avFrt.pivot = new Vector2(0f, 0.5f);
            avFrt.anchoredPosition = new Vector2(8f, 0f);
            avFrt.sizeDelta = new Vector2(avSize, avSize);

            var avImgGo = new GameObject("AvatarArt", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            avImgGo.transform.SetParent(avFrt, false);
            var avImg = avImgGo.GetComponent<Image>();
            avImg.preserveAspect = true;
            avImg.raycastTarget = false;
            var avIrt = (RectTransform)avImgGo.transform;
            avIrt.anchorMin = Vector2.zero;
            avIrt.anchorMax = Vector2.one;
            avIrt.offsetMin = new Vector2(2f, 2f);
            avIrt.offsetMax = new Vector2(-2f, -2f);

            Sprite gemOnlineSp = GrimoireTheme.GetStatusGemSprite(0);
            if (gemOnlineSp != null)
            {
                var gemGo = new GameObject("StatusGem", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
                gemGo.transform.SetParent(avFrt, false);
                var gemImg = gemGo.GetComponent<Image>();
                gemImg.sprite = gemOnlineSp;
                gemImg.preserveAspect = true;
                gemImg.raycastTarget = false;
                var gemRt = (RectTransform)gemGo.transform;
                gemRt.anchorMin = gemRt.anchorMax = new Vector2(1f, 0f);
                gemRt.pivot = new Vector2(0.5f, 0.5f);
                gemRt.anchoredPosition = new Vector2(0f, 0f);
                float gemSz = compactRaidMode ? 11f : 14f;
                gemRt.sizeDelta = new Vector2(gemSz, gemSz);
            }

            // ขยับ NameText และ HpBarBg ไปทางขวาให้พ้นรูปโปรไฟล์และกันฟอนต์ล้นขวา
            var nameTr = row.transform.Find("NameText") as RectTransform;
            if (nameTr != null)
            {
                nameTr.offsetMin = new Vector2(Mathf.Max(nameTr.offsetMin.x, textLeftPad), nameTr.offsetMin.y);
                nameTr.offsetMax = new Vector2(Mathf.Min(nameTr.offsetMax.x, -8f), nameTr.offsetMax.y);
            }
            var hpBarTr = row.transform.Find("HpBarBg") as RectTransform;
            if (hpBarTr != null)
            {
                hpBarTr.offsetMin = new Vector2(Mathf.Max(hpBarTr.offsetMin.x, textLeftPad), hpBarTr.offsetMin.y);
                hpBarTr.offsetMax = new Vector2(Mathf.Min(hpBarTr.offsetMax.x, -8f), hpBarTr.offsetMax.y);
            }
            var hpTextTr = row.transform.Find("HpText") as RectTransform;
            if (hpTextTr != null)
            {
                hpTextTr.offsetMin = new Vector2(Mathf.Max(hpTextTr.offsetMin.x, textLeftPad), hpTextTr.offsetMin.y);
                hpTextTr.offsetMax = new Vector2(Mathf.Min(hpTextTr.offsetMax.x, -8f), hpTextTr.offsetMax.y);
            }

            var nameTmp = nameTr != null ? nameTr.GetComponent<TMP_Text>() : null;
            var hpTmp = hpTextTr != null ? hpTextTr.GetComponent<TMP_Text>() : null;
            GameLocalization.EnsureTmpThaiSupport(nameTmp);
            if (nameTmp != null)
            {
                nameTmp.enableAutoSizing = true;
                nameTmp.fontSizeMin = 10f;
                nameTmp.fontSizeMax = 14f;
                nameTmp.overflowMode = TextOverflowModes.Ellipsis;
            }
            GameLocalization.EnsureTmpThaiSupport(hpTmp);
            if (hpTmp != null)
            {
                hpTmp.enableAutoSizing = true;
                hpTmp.fontSizeMin = 9f;
                hpTmp.fontSizeMax = 13f;
            }

            _memberRows.Add(new MemberRowBinding
            {
                root = row,
                playerRef = mRef,
                avatarImage = avImg,
                avatarFrame = avFrame,
                nameText = nameTmp,
                hpText = hpTmp,
                hpFill = row.transform.Find("HpBarBg/HpBarFill")?.GetComponent<Image>(),
                lastAvatarIdx = -1,
                lastLang = (GameLanguage)(-1)
            });
        }
    }

    private void UpdateLiveMemberBars()
    {
        var pm = PartyManager.Instance;
        if (pm == null || !pm.IsInParty || GameplayInput.IsBlocked)
        {
            if (partyListRoot != null && partyListRoot.activeSelf) partyListRoot.SetActive(false);
            return;
        }
        if (partyListRoot != null && !partyListRoot.activeSelf)
            partyListRoot.SetActive(true);
        if (_memberRows.Count != pm.Members.Count)
            RebuildMemberHudRows();

        Vector3 localPos = PlayerCombat.Local != null ? PlayerCombat.Local.transform.position : Vector3.zero;
        GameLanguage curLang = GameLocalization.Current;
        for (int i = 0; i < _memberRows.Count; i++)
        {
            var binding = _memberRows[i];
            var pc = PartyManager.FindCombatByRef(binding.playerRef);
            if (pc == null) continue;

            var cap = pc.GetComponent<PlayerCapsule>();
            int avatarIdx = cap != null ? Mathf.Clamp(cap.AvatarIndex, 0, LobbyNetwork.AvatarCount - 1) : 0;
            if (binding.avatarImage != null && (!binding.initialized || avatarIdx != binding.lastAvatarIdx))
            {
                binding.lastAvatarIdx = avatarIdx;
                binding.avatarImage.sprite = HudIcons.GetLobbyAvatarSprite(avatarIdx);
                binding.avatarImage.color = Color.white;
                if (binding.avatarFrame != null)
                    binding.avatarFrame.color = AvatarPalette.Get(avatarIdx);
            }

            bool isLeader = pm.PartyLeader == binding.playerRef;
            bool isDead = pc.IsDead;
            int level = pc.NetworkLevel;
            bool isLocal = pc == PlayerCombat.Local;
            int distInt = isLocal ? -1 : Mathf.RoundToInt(Vector3.Distance(localPos, pc.transform.position));
            string nick = PartyManager.GetDisplayName(pc);
            bool langChanged = binding.lastLang != curLang;

            if (!binding.initialized || langChanged || isLeader != binding.lastLeader || isDead != binding.lastDead
                || level != binding.lastLevel || distInt != binding.lastDistInt
                || !string.Equals(nick, binding.lastNick, System.StringComparison.Ordinal))
            {
                binding.lastLeader = isLeader;
                binding.lastLevel = level;
                binding.lastDistInt = distInt;
                binding.lastNick = nick;

                if (binding.nameText != null)
                {
                    string leaderStar = isLeader ? "★ " : "";
                    string distStr = isLocal ? GameLocalization.T("You", "คุณ") : GameLocalization.Tf("{0}m", "{0}ม.", distInt);
                    binding.nameText.text = isDead
                        ? GameLocalization.Tf("<color=#FF5C5C>{0}Lv.{1} {2}  [DOWNED!]</color>", "<color=#FF5C5C>{0}Lv.{1} {2}  [ล้ม!]</color>", leaderStar, level, nick)
                        : $"{leaderStar}Lv.{level} {nick}  <color=#9EB0C4>({distStr})</color>";
                }
            }

            int maxHp = Mathf.Max(1, pc.MaxHealth);
            int curHp = Mathf.Clamp(pc.NetworkHealth, 0, maxHp);

            if (!binding.initialized || langChanged || curHp != binding.lastHp || maxHp != binding.lastMaxHp || isDead != binding.lastDead)
            {
                binding.lastHp = curHp;
                binding.lastMaxHp = maxHp;
                float frac = curHp / (float)maxHp;

                if (binding.hpFill != null)
                {
                    binding.hpFill.fillAmount = frac;
                    binding.hpFill.color = isDead
                        ? new Color(0.85f, 0.20f, 0.20f, 1f)
                        : (frac > 0.35f ? new Color(0.24f, 0.88f, 0.56f, 1f) : new Color(0.95f, 0.55f, 0.18f, 1f));
                }
                if (binding.avatarFrame != null)
                {
                    var gemTr = binding.avatarFrame.transform.Find("StatusGem");
                    if (gemTr != null)
                    {
                        var gemImg = gemTr.GetComponent<Image>();
                        if (gemImg != null)
                        {
                            int gemIdx = isDead ? 2 : (frac < 0.35f ? 1 : 0);
                            Sprite gSp = GrimoireTheme.GetStatusGemSprite(gemIdx);
                            if (gSp != null) gemImg.sprite = gSp;
                        }
                    }
                }
                if (binding.hpText != null)
                {
                    binding.hpText.text = isDead
                        ? GameLocalization.T("HOLD [G] NEARBY TO REVIVE", "กด [G ค้าง] ใกล้ๆ เพื่อชุบชีวิต")
                        : $"{curHp} / {maxHp}";
                }
            }

            binding.lastDead = isDead;
            binding.lastLang = curLang;
            binding.initialized = true;
            _memberRows[i] = binding;
        }
    }

    private string _lastRoomRosterSignature;

    private string BuildRoomRosterSignature(PartyManager pm)
    {
        var sb = new System.Text.StringBuilder(128);
        sb.Append((int)GameLocalization.Current).Append('|')
          .Append(pm.LocalPartyId).Append('|')
          .Append(pm.PartyLeader.RawEncoded).Append('|')
          .Append(pm.Members.Count).Append('|')
          .Append(pm.IsReadyCheckActive ? '1' : '0');
        var local = PlayerCombat.Local;
        for (int i = 0; i < PlayerCombat.All.Count; i++)
        {
            var pc = PlayerCombat.All[i];
            if (pc == null || !pc.IsSpawned || pc == local) continue;
            PlayerRef r = PartyManager.GetPlayerRef(pc);
            sb.Append(';').Append(r.RawEncoded).Append(':').Append(pm.IsPartyMember(pc) ? '1' : '0').Append(':').Append(pc.IsDead ? 'D' : 'A');
        }
        return sb.ToString();
    }

    private void RebuildRoomPlayerListIfDirty()
    {
        var pm = PartyManager.EnsureExists();
        string sig = BuildRoomRosterSignature(pm);
        if (string.Equals(sig, _lastRoomRosterSignature, System.StringComparison.Ordinal))
            return;
        _lastRoomRosterSignature = sig;
        RebuildRoomPlayerList(force: false);
    }

    private void RebuildRoomPlayerList(bool force = true)
    {
        if (force) _lastRoomRosterSignature = null;
        for (int i = 0; i < _roomRows.Count; i++)
        {
            if (_roomRows[i] != null) Destroy(_roomRows[i]);
        }
        _roomRows.Clear();

        var pm = PartyManager.EnsureExists();
        if (leavePartyButton != null)
        {
            leavePartyButton.interactable = pm.IsInParty;
            var leaveLbl = leavePartyButton.GetComponentInChildren<TMP_Text>();
            if (leaveLbl != null)
            {
                GameLocalization.EnsureTmpThaiSupport(leaveLbl);
                leaveLbl.text = GameLocalization.T("Leave Party", "ออกจากปาร์ตี้");
            }
        }
        if (_readyCheckModalBtn != null)
        {
            bool showRc = pm.IsLocalLeader && pm.Members.Count >= 2;
            _readyCheckModalBtn.gameObject.SetActive(showRc);
            _readyCheckModalBtn.interactable = showRc && !pm.IsReadyCheckActive;
            var rcLbl = _readyCheckModalBtn.GetComponentInChildren<Text>();
            if (rcLbl != null)
                rcLbl.text = GameLocalization.T("Ready Check", "เช็คความพร้อม");
        }
        if (closeModalButton != null)
        {
            var closeLbl = closeModalButton.GetComponentInChildren<TMP_Text>();
            if (closeLbl != null)
            {
                GameLocalization.EnsureTmpThaiSupport(closeLbl);
                closeLbl.text = GameLocalization.T("Close  [P / Esc]", "ปิด  [P / Esc]");
            }
        }
        if (partyModalRoot != null)
        {
            var titleTmp = partyModalRoot.transform.Find("HeaderBar/TitleText")?.GetComponent<TMP_Text>();
            if (titleTmp != null)
            {
                GameLocalization.EnsureTmpThaiSupport(titleTmp);
                string kParty = GameUserSettings.GetKeyLabel(GameKeyAction.PartyMenu);
                titleTmp.text = GameLocalization.Tf("CO-OP PARTY & ROOM ROSTER  [{0}]", "ปาร์ตี้และผู้เล่นในห้อง  [{0}]", kParty);
            }
        }

        if (modalStatusText != null)
        {
            GameLocalization.EnsureTmpThaiSupport(modalStatusText);
            modalStatusText.text = pm.IsInParty
                ? GameLocalization.Tf("Party Active ({0}/{1})   •   Hold [G] near downed allies to Revive!", "อยู่ในปาร์ตี้ ({0}/{1})   •   กด [G ค้าง] ใกล้เพื่อนที่ล้มเพื่อชุบชีวิต!", pm.Members.Count, PartyManager.MaxPartySize)
                : GameLocalization.Tf("Solo Mode   •   Invite players in this room to form a Co-op Party (Max {0})", "โหมดลุยเดี่ยว   •   ชวนผู้เล่นในห้องเพื่อสร้างปาร์ตี้ (สูงสุด {0} คน)", PartyManager.MaxPartySize);
        }

        if (roomPlayerContainer == null || roomPlayerRowTemplate == null) return;

        var local = PlayerCombat.Local;
        bool amLeader = pm.IsLocalLeader;
        int shown = 0;
        Sprite plaque = GrimoireTheme.GetTooltipDarkSprite();
        for (int i = 0; i < PlayerCombat.All.Count; i++)
        {
            var pc = PlayerCombat.All[i];
            if (pc == null || !pc.IsSpawned || pc == local) continue;
            shown++;

            GameObject row = Instantiate(roomPlayerRowTemplate, roomPlayerContainer);
            row.name = $"RoomPlayer_{pc.name}";
            row.SetActive(true);
            var rowRt = row.GetComponent<RectTransform>();
            var rowLe = row.GetComponent<LayoutElement>();
            if (rowLe == null) rowLe = row.AddComponent<LayoutElement>();
            if (rowLe.preferredHeight <= 1f)
                rowLe.preferredHeight = (rowRt != null && rowRt.sizeDelta.y > 10f) ? rowRt.sizeDelta.y : 52f;
            _roomRows.Add(row);

            var rowBg = row.GetComponent<Image>();
            if (rowBg != null && plaque != null)
                GrimoireTheme.ApplySliced(rowBg, plaque, new Color(0.95f, 0.90f, 0.84f, 0.95f));

            bool inMyParty = pm.IsPartyMember(pc);
            PlayerRef targetRef = PartyManager.GetPlayerRef(pc);
            var labelTmp = row.transform.Find("PlayerLabel")?.GetComponent<TMP_Text>();
            var inviteBtn = row.transform.Find("InviteButton")?.GetComponent<Button>();
            var inviteBtnTmp = inviteBtn != null ? inviteBtn.GetComponentInChildren<TMP_Text>() : null;

            if (labelTmp != null)
            {
                GameLocalization.EnsureTmpThaiSupport(labelTmp);
                string star = (inMyParty && pm.PartyLeader == targetRef) ? "★ " : "";
                labelTmp.text = $"{star}Lv.{pc.NetworkLevel}  {PartyManager.GetDisplayName(pc)}  ({pc.NetworkHealth}/{pc.MaxHealth} HP)";
                labelTmp.color = GrimoireTheme.ParchmentLight;
                labelTmp.overflowMode = TextOverflowModes.Ellipsis;
                var lrt = labelTmp.rectTransform;

                Sprite rGemSp = GrimoireTheme.GetStatusGemSprite(inMyParty ? 0 : 1);
                if (rGemSp != null)
                {
                    var rgGo = new GameObject("RoomStatusGem", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
                    rgGo.transform.SetParent(row.transform, false);
                    var rgImg = rgGo.GetComponent<Image>();
                    rgImg.sprite = rGemSp;
                    rgImg.preserveAspect = true;
                    rgImg.raycastTarget = false;
                    var rgRt = (RectTransform)rgGo.transform;
                    rgRt.anchorMin = rgRt.anchorMax = new Vector2(0f, 0.5f);
                    rgRt.pivot = new Vector2(0.5f, 0.5f);
                    rgRt.anchoredPosition = new Vector2(16f, 0f);
                    rgRt.sizeDelta = new Vector2(14f, 14f);
                    if (lrt != null)
                        lrt.offsetMin = new Vector2(Mathf.Max(lrt.offsetMin.x, 30f), lrt.offsetMin.y);
                }
                if (lrt != null && lrt.anchorMax.x > lrt.anchorMin.x + 0.1f)
                {
                    float reserveRight = inMyParty ? (amLeader ? -395f : -305f) : -215f;
                    if (lrt.offsetMax.x > reserveRight)
                        lrt.offsetMax = new Vector2(reserveRight, lrt.offsetMax.y);
                }
            }

            if (inviteBtn != null)
            {
                if (inviteBtnTmp != null) GameLocalization.EnsureTmpThaiSupport(inviteBtnTmp);

                if (inMyParty && amLeader)
                {
                    // หัวหน้าปาร์ตี้สามารถกด Kick และเพิ่มปุ่ม Promote โอนหัวหน้าปาร์ตี้ได้
                    StyleWoodTmpButton(inviteBtn, new Color(1f, 0.72f, 0.68f, 1f));
                    inviteBtn.interactable = true;
                    if (inviteBtnTmp != null) inviteBtnTmp.text = GameLocalization.T("KICK", "เตะออก");
                    inviteBtn.onClick.RemoveAllListeners();
                    inviteBtn.onClick.AddListener(() =>
                    {
                        pm.KickMember(targetRef);
                        RebuildRoomPlayerList();
                    });

                    var promoteGo = Instantiate(inviteBtn.gameObject, row.transform);
                    promoteGo.name = "PromoteButton";
                    var prt = promoteGo.GetComponent<RectTransform>();
                    var irt = inviteBtn.GetComponent<RectTransform>();
                    if (prt != null && irt != null)
                        prt.anchoredPosition = new Vector2(irt.anchoredPosition.x - (irt.sizeDelta.x + 8f), irt.anchoredPosition.y);
                    var promoteBtn = promoteGo.GetComponent<Button>();
                    var promoteTmp = promoteGo.GetComponentInChildren<TMP_Text>();
                    StyleWoodTmpButton(promoteBtn, GrimoireTheme.BrassGoldBright);
                    if (promoteTmp != null)
                    {
                        GameLocalization.EnsureTmpThaiSupport(promoteTmp);
                        promoteTmp.text = GameLocalization.T("LEADER", "ตั้งหัวตี้");
                    }
                    promoteBtn.onClick.RemoveAllListeners();
                    promoteBtn.onClick.AddListener(() =>
                    {
                        pm.PromoteMemberToLeader(targetRef);
                        RebuildRoomPlayerList();
                    });
                }
                else
                {
                    StyleWoodTmpButton(inviteBtn, inMyParty ? GrimoireTheme.ParchmentMid : GrimoireTheme.BrassGoldBright);
                    inviteBtn.interactable = !inMyParty && pm.Members.Count < PartyManager.MaxPartySize;
                    if (inviteBtnTmp != null)
                        inviteBtnTmp.text = inMyParty
                            ? GameLocalization.T("IN PARTY", "อยู่ในตี้แล้ว")
                            : GameLocalization.T("INVITE", "ชวนเข้าตี้");

                    PlayerCombat captured = pc;
                    inviteBtn.onClick.RemoveAllListeners();
                    inviteBtn.onClick.AddListener(() =>
                    {
                        pm.SendInvite(captured);
                        RebuildRoomPlayerList();
                    });
                }

                if (inMyParty)
                {
                    var shareGo = Instantiate(inviteBtn.gameObject, row.transform);
                    shareGo.name = "SharePotionButton";
                    var srt = shareGo.GetComponent<RectTransform>();
                    var irt = inviteBtn.GetComponent<RectTransform>();
                    float shift = amLeader ? 2f : 1f;
                    if (srt != null && irt != null)
                        srt.anchoredPosition = new Vector2(irt.anchoredPosition.x - (irt.sizeDelta.x + 8f) * shift, irt.anchoredPosition.y);
                    var shareBtn = shareGo.GetComponent<Button>();
                    var shareTmp = shareGo.GetComponentInChildren<TMP_Text>();
                    StyleWoodTmpButton(shareBtn, new Color(0.36f, 0.94f, 0.66f, 1f));
                    shareBtn.interactable = !pc.IsDead && pc.NetworkHealth < pc.MaxHealth;
                    if (shareTmp != null)
                    {
                        GameLocalization.EnsureTmpThaiSupport(shareTmp);
                        shareTmp.text = GameLocalization.T("♥ POTION", "♥ แบ่งยา");
                    }
                    PlayerCombat capturedAlly = pc;
                    shareBtn.onClick.RemoveAllListeners();
                    shareBtn.onClick.AddListener(() =>
                    {
                        var inv = InventoryManager.Local;
                        string fb = null;
                        if (inv != null && inv.TryShareHealthPotionWithAlly(capturedAlly, out fb))
                        {
                            PlayerStatusHud.Instance?.ShowToast(fb, new Color(0.35f, 0.96f, 0.65f), 2.4f);
                        }
                        else if (!string.IsNullOrEmpty(fb))
                        {
                            PlayerStatusHud.Instance?.ShowToast(fb, new Color(1f, 0.65f, 0.30f), 2.4f);
                        }
                        RebuildRoomPlayerList();
                    });
                }

                // ระบบ Trade ถูกนำออกตามคำขอ (ไม่สร้างปุ่ม Trade ในหน้าปาร์ตี้ [P])
            }
        }

        if (shown == 0)
        {
            GameObject emptyRow = Instantiate(roomPlayerRowTemplate, roomPlayerContainer);
            emptyRow.name = "NoOtherPlayersRow";
            emptyRow.SetActive(true);
            _roomRows.Add(emptyRow);
            var emptyBg = emptyRow.GetComponent<Image>();
            if (emptyBg != null && plaque != null)
                GrimoireTheme.ApplySliced(emptyBg, plaque, new Color(0.92f, 0.88f, 0.82f, 0.88f));
            var labelTmp = emptyRow.transform.Find("PlayerLabel")?.GetComponent<TMP_Text>();
            var inviteBtn = emptyRow.transform.Find("InviteButton")?.GetComponent<Button>();
            if (labelTmp != null)
            {
                GameLocalization.EnsureTmpThaiSupport(labelTmp);
                labelTmp.text = GameLocalization.T(
                    "No other players in this room yet. Friends who join appear here!",
                    "ยังไม่มีผู้เล่นอื่นในห้องนี้ เพื่อนที่เข้ามาจะแสดงที่นี่อัตโนมัติ!");
                labelTmp.color = GrimoireTheme.ParchmentMid;
            }
            if (inviteBtn != null) inviteBtn.gameObject.SetActive(false);
        }
    }
}
