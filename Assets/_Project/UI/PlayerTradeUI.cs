using System.Collections.Generic;
using Fusion;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

/// <summary>
/// ระบบ UI เทรดไอเทมและทองระหว่างผู้เล่น Co-op (ต่อยอด 2 + Critical Security Patch):
/// - ส่งข้อมูลทีละช่อง (<160 bytes/RPC) ไม่เกินเพดาน 512 bytes ของ Fusion 2
/// - ระบบป้องกันโกง 2-Phase Commit-Ack + offerVersion:
///   1) ทั้งสองฝั่งกด Lock Offer (ถ้าฝ่ายใดแก้ข้อเสนอ offerVersion เพิ่มและปลดล็อกทั้งสองฝั่งทันที)
///   2) กด Confirm Trade -> ตรวจสอบกระเป๋า/ทองฝั่งตนแล้วส่ง CommitAck(offerVersion, ok)
///   3) ตัด/รับไอเทมเฉพาะเมื่อได้รับ CommitAck=true จากทั้งสองฝั่งใน offerVersion เดียวกันเท่านั้น!
/// - เช็กระยะห่าง (<=12ม.), ห้ามเทรดขณะตาย และยกเลิกอัตโนมัติหากฝ่ายใดตาย/หลุด
/// </summary>
public class PlayerTradeUI : MonoBehaviour
{
    public struct OfferSlot
    {
        public int localBagIndex; // >=0 ฝั่งเรา, -1 ฝั่งเพื่อน
        public string itemId;
        public int quantity;
        public int enhancementLevel;

        public bool IsValid => !string.IsNullOrEmpty(itemId) && quantity > 0;
    }

    public static PlayerTradeUI Instance { get; private set; }
    public static bool IsTradeOpen => Instance != null && Instance._tradeOpen;
    private const string BlockerKey = "PlayerTradeUI";
    private const int MaxOfferSlots = 4;
    private const float MaxTradeDistance = 12f;

    private static int s_nextSessionId = 1001;

    private int _sessionId;
    private int _myOfferSeq;
    private int _partnerOfferSeq;
    private int _lockedDigest;
    private PlayerRef _partnerRef = PlayerRef.None;
    private string _partnerName = string.Empty;
    private bool _tradeOpen;

    private int _pendingSessionId;
    private PlayerRef _pendingSenderRef = PlayerRef.None;
    private string _pendingSenderName = string.Empty;
    private float _pendingExpiresAt;
    private float _lastRequestReceivedAt = -10f;

    private readonly OfferSlot[] _myOffers = new OfferSlot[MaxOfferSlots];
    private readonly OfferSlot[] _partnerOffers = new OfferSlot[MaxOfferSlots];
    private int _myGold;
    private int _partnerGold;
    private bool _myLocked;
    private bool _partnerLocked;
    private bool _myCommitAck;
    private bool _partnerCommitAck;
    private bool _tradeExecuted;

    // UI References
    private GameObject _inviteBanner;
    private Text _inviteBannerText;
    private Text _acceptBtnText;
    private Text _declineBtnText;
    private GameObject _modalRoot;
    private Text _titleText;
    private Text _myHeaderText;
    private Text _partnerHeaderText;
    private Text _myGoldText;
    private Text _partnerGoldText;
    private Text _statusText;
    private readonly Text[] _mySlotTexts = new Text[MaxOfferSlots];
    private readonly Text[] _partnerSlotTexts = new Text[MaxOfferSlots];
    private Transform _bagPickerContent;
    private Button _lockBtn;
    private Text _lockBtnText;
    private Button _confirmBtn;
    private Text _confirmBtnText;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Bootstrap()
    {
        if (Instance != null) return;
        var go = new GameObject("PlayerTradeUI");
        DontDestroyOnLoad(go);
        Instance = go.AddComponent<PlayerTradeUI>();
    }

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;
        BuildUi();
        GameLocalization.LanguageChanged += OnLanguageChanged;
    }

    private void OnDestroy()
    {
        GameLocalization.LanguageChanged -= OnLanguageChanged;
        GameplayInput.PopBlocker(BlockerKey);
        if (Instance == this) Instance = null;
    }

    private void OnLanguageChanged()
    {
        if (_acceptBtnText != null) _acceptBtnText.text = GameLocalization.T("Accept", "ยอมรับ");
        if (_declineBtnText != null) _declineBtnText.text = GameLocalization.T("Decline", "ปฏิเสธ");
        if (_inviteBanner != null && _inviteBanner.activeSelf && _inviteBannerText != null)
            _inviteBannerText.text = GameLocalization.Tf("{0} wants to Trade with you!", "{0} ต้องการขอแลกเปลี่ยน (Trade) กับคุณ!", _pendingSenderName);
        if (_tradeOpen) RefreshUi();
    }

    private void Update()
    {
        if (_inviteBanner != null && _inviteBanner.activeSelf)
        {
            if (Time.unscaledTime >= _pendingExpiresAt)
                DeclinePendingRequest();
        }

        if (_tradeOpen)
        {
            var local = PlayerCombat.Local;
            var partner = FindPlayerByRef(_partnerRef);
            var kb = Keyboard.current;
            if (kb != null && kb.escapeKey.wasPressedThisFrame)
            {
                GameplayInput.MarkEscapeConsumed();
                CancelTrade(GameLocalization.T("Trade cancelled.", "ยกเลิกการเทรดแล้ว"));
            }
            else if (local == null || local.IsDead)
            {
                CancelTrade(GameLocalization.T("Trade cancelled (player downed).", "ยกเลิกการเทรด (ผู้เล่นล้มลง)"));
            }
            else if (partner == null || partner.IsDead)
            {
                CloseTradeLocal(GameLocalization.T("Trade partner unavailable.", "คู่เทรดไม่อยู่หรือไม่พร้อมแลกเปลี่ยน"));
            }
            else if (Vector3.Distance(local.transform.position, partner.transform.position) > MaxTradeDistance + 2f)
            {
                CancelTrade(GameLocalization.T("Trade cancelled (too far away).", "ยกเลิกการเทรด (อยู่ห่างกันเกินไป)"));
            }
        }
    }

    public bool InitiateTradeWith(PlayerCombat target)
    {
        // ระบบ Trade ถูกนำออกตามคำขอ (ปิดทั้งฝั่ง UI และ Network RPC)
        return false;
    }

    private bool LegacyInitiateTradeDisabled(PlayerCombat target)
    {
        var local = PlayerCombat.Local;
        if (local == null || !local.IsSpawned || local.IsDead || target == null || !target.IsSpawned || target.IsDead || target == local)
            return false;

        if (_tradeOpen)
        {
            PlayerStatusHud.Instance?.ShowToast(
                GameLocalization.T("Already in an active trade.", "กำลังอยู่ในหน้าต่างเทรดอยู่แล้ว"),
                new Color(1f, 0.72f, 0.30f), 2.2f);
            return false;
        }

        if (Vector3.Distance(local.transform.position, target.transform.position) > MaxTradeDistance)
        {
            PlayerStatusHud.Instance?.ShowToast(
                GameLocalization.T("Move closer to the player to Trade (within 12m).", "เดินเข้าไปใกล้ผู้เล่นอีกนิดเพื่อเทรด (ภายใน 12 เมตร)"),
                new Color(1f, 0.72f, 0.30f), 2.4f);
            return false;
        }

        int sid = s_nextSessionId++;
        _sessionId = sid;
        _partnerRef = target.Object.InputAuthority;
        _partnerName = PartyManager.GetDisplayName(target);
        ResetOfferState();

        target.RPC_TradeRequest(sid, local.Object.InputAuthority, PartyManager.GetDisplayName(local));
        PlayerStatusHud.Instance?.ShowToast(
            GameLocalization.Tf("Sent trade request to {0}...", "ส่งคำขอเทรดไปยัง {0} แล้ว...", _partnerName),
            GrimoireTheme.BrassGoldBright, 2.5f);
        return true;
    }

    public void OnReceiveTradeRequest(int sessionId, PlayerRef senderRef, string senderName)
    {
        var local = PlayerCombat.Local;
        if (_tradeOpen || local == null || local.IsDead || Time.unscaledTime - _lastRequestReceivedAt < 2.0f)
        {
            var senderPc = FindPlayerByRef(senderRef);
            if (senderPc != null && local != null)
                senderPc.RPC_TradeResponse(sessionId, local.Object.InputAuthority, PartyManager.GetDisplayName(local), false);
            return;
        }

        if (_inviteBanner != null && _inviteBanner.activeSelf && _pendingSenderRef != PlayerRef.None)
            DeclinePendingRequest();

        _lastRequestReceivedAt = Time.unscaledTime;
        _pendingSessionId = sessionId;
        _pendingSenderRef = senderRef;
        _pendingSenderName = string.IsNullOrEmpty(senderName) ? "Player" : senderName;
        _pendingExpiresAt = Time.unscaledTime + 15f;

        if (_inviteBanner != null)
        {
            _inviteBanner.SetActive(true);
            if (_inviteBannerText != null)
                _inviteBannerText.text = GameLocalization.Tf("{0} wants to Trade with you!", "{0} ต้องการขอแลกเปลี่ยน (Trade) กับคุณ!", _pendingSenderName);
        }
        GameAudioManager.Play(GameSfxCue.UiOpen);
    }

    public void OnReceiveTradeResponse(int sessionId, PlayerRef responderRef, string responderName, bool accepted)
    {
        if (sessionId != _sessionId || responderRef != _partnerRef) return;
        if (!accepted)
        {
            PlayerStatusHud.Instance?.ShowToast(
                GameLocalization.Tf("{0} declined the trade.", "{0} ปฏิเสธการเทรด", responderName),
                new Color(1f, 0.56f, 0.38f), 2.4f);
            _partnerRef = PlayerRef.None;
            _sessionId = 0;
            return;
        }

        _partnerName = string.IsNullOrEmpty(responderName) ? _partnerName : responderName;
        OpenTradeModal();
    }

    public static OfferSlot SanitizeIncomingOfferSlot(string itemId, int qty, int enh)
    {
        if (string.IsNullOrWhiteSpace(itemId) || qty <= 0) return default;
        var itemData = ItemRegistry.Get(itemId.Trim());
        if (itemData == null || !itemData.droppable || itemData.type == ItemType.QuestItem)
            return default;
        int safeQty = Mathf.Clamp(qty, 1, Mathf.Max(1, itemData.MaxStackSize));
        int maxEnh = itemData.IsEquippable ? EnhancementSystem.MaxEnhancementLevel : 0;
        int safeEnh = Mathf.Clamp(enh, 0, maxEnh);
        return new OfferSlot
        {
            localBagIndex = -1,
            itemId = itemData.itemId,
            quantity = safeQty,
            enhancementLevel = safeEnh
        };
    }

    public static int SanitizeIncomingGold(int offerGold, int partnerKnownMaxGold)
    {
        int cap = Mathf.Max(0, partnerKnownMaxGold);
        return Mathf.Clamp(offerGold, 0, cap);
    }

    /// <summary>
    /// คำนวณ FNV-1a Digest แบบ Canonical จากข้อเสนอของทั้ง 2 ฝั่ง (เรียงตาม PlayerRef.RawEncoded)
    /// เพื่อให้ฝั่ง A และ B ได้ค่าเดียวกันเป๊ะ 100% — ป้องกันเลข _offerVersion ชนกันเมื่อแก้ข้อเสนอพร้อมกัน!
    /// </summary>
    public static int ComputeCanonicalOfferDigest(
        int playerAEncoded, OfferSlot[] offersA, int goldA,
        int playerBEncoded, OfferSlot[] offersB, int goldB)
    {
        bool swap = playerAEncoded > playerBEncoded;
        int firstId = swap ? playerBEncoded : playerAEncoded;
        OfferSlot[] firstOffers = swap ? offersB : offersA;
        int firstGold = swap ? goldB : goldA;
        int secondId = swap ? playerAEncoded : playerBEncoded;
        OfferSlot[] secondOffers = swap ? offersA : offersB;
        int secondGold = swap ? goldA : goldB;

        unchecked
        {
            uint h = 2166136261u;
            HashSide(ref h, firstId, firstOffers, firstGold);
            HashSide(ref h, secondId, secondOffers, secondGold);
            return (int)h;
        }
    }

    private static void HashSide(ref uint h, int playerEncoded, OfferSlot[] slots, int gold)
    {
        unchecked
        {
            h = (h ^ (uint)playerEncoded) * 16777619u;
            h = (h ^ (uint)Mathf.Max(0, gold)) * 16777619u;
            if (slots == null) return;
            for (int i = 0; i < slots.Length; i++)
            {
                var s = slots[i];
                h = (h ^ (uint)i) * 16777619u;
                if (!s.IsValid)
                {
                    h = (h ^ 0xFFu) * 16777619u;
                    continue;
                }
                string id = s.itemId ?? string.Empty;
                for (int c = 0; c < id.Length; c++)
                    h = (h ^ id[c]) * 16777619u;
                h = (h ^ (uint)s.quantity) * 16777619u;
                h = (h ^ (uint)s.enhancementLevel) * 16777619u;
            }
        }
    }

    private int GetCurrentOfferDigest()
    {
        var local = PlayerCombat.Local;
        int localEnc = (local != null && local.Object != null && local.Object.IsValid) ? local.Object.InputAuthority.RawEncoded : 0;
        return ComputeCanonicalOfferDigest(localEnc, _myOffers, _myGold, _partnerRef.RawEncoded, _partnerOffers, _partnerGold);
    }

    public void OnReceivePartnerSlot(int sessionId, PlayerRef senderRef, int offerSeq, byte slotIndex, string itemId, int qty, int enh)
    {
        if (!_tradeOpen || sessionId != _sessionId || senderRef != _partnerRef || slotIndex >= MaxOfferSlots) return;
        if (offerSeq < _partnerOfferSeq) return; // ป้องกันแพ็กเก็ตเก่าย้อนทับข้อเสนอล่าสุด
        _partnerOfferSeq = offerSeq;
        _partnerOffers[slotIndex] = SanitizeIncomingOfferSlot(itemId, qty, enh);
        ResetLocksForVersionChange();
        RefreshUi();
    }

    public void OnReceivePartnerGold(int sessionId, PlayerRef senderRef, int offerSeq, int offerGold)
    {
        if (!_tradeOpen || sessionId != _sessionId || senderRef != _partnerRef) return;
        if (offerSeq < _partnerOfferSeq) return;
        _partnerOfferSeq = offerSeq;
        var partner = FindPlayerByRef(_partnerRef);
        int partnerMaxGold = (partner != null && partner.IsSpawned) ? Mathf.Max(0, partner.NetworkGold) : 0;
        _partnerGold = SanitizeIncomingGold(offerGold, partnerMaxGold);
        ResetLocksForVersionChange();
        RefreshUi();
    }

    public void OnReceivePartnerLock(int sessionId, PlayerRef senderRef, int offerDigest, bool isLocked)
    {
        if (!_tradeOpen || sessionId != _sessionId || senderRef != _partnerRef) return;
        int currentDigest = GetCurrentOfferDigest();
        if (isLocked && offerDigest != currentDigest) return; // ป้องกัน Lock จากข้อเสนอที่ไม่ตรงกันทั้งสองฝั่ง
        _partnerLocked = isLocked;
        if (isLocked)
            _lockedDigest = currentDigest;
        else
        {
            _myCommitAck = false;
            _partnerCommitAck = false;
        }
        RefreshUi();
    }

    public void OnReceivePartnerCommitAck(int sessionId, PlayerRef senderRef, int offerDigest, bool validatedOk)
    {
        if (!_tradeOpen || sessionId != _sessionId || senderRef != _partnerRef) return;
        if (!validatedOk)
        {
            CloseTradeLocal(GameLocalization.T("Trade aborted: partner validation failed.", "ยกเลิกการเทรด: ฝั่งเพื่อนตรวจสอบกระเป๋าไม่ผ่าน"));
            return;
        }
        int currentDigest = GetCurrentOfferDigest();
        if (offerDigest != currentDigest || !_myLocked || !_partnerLocked || _lockedDigest != currentDigest) return;

        _partnerCommitAck = true;
        if (_myCommitAck && _partnerCommitAck && !_tradeExecuted)
        {
            ExecuteLocalTradeTransfer();
            return;
        }
        RefreshUi();
    }

    public void OnReceiveTradeCancel(int sessionId, PlayerRef senderRef, string reason)
    {
        if (!_tradeOpen || sessionId != _sessionId || senderRef != _partnerRef) return;
        CloseTradeLocal(string.IsNullOrEmpty(reason) ? GameLocalization.T("Trade cancelled.", "การเทรดถูกยกเลิก") : reason);
    }

    private void ResetLocksForVersionChange()
    {
        _myLocked = false;
        _partnerLocked = false;
        _myCommitAck = false;
        _partnerCommitAck = false;
        _lockedDigest = 0;
    }

    private void AcceptPendingRequest()
    {
        if (_inviteBanner != null) _inviteBanner.SetActive(false);
        var sender = FindPlayerByRef(_pendingSenderRef);
        var local = PlayerCombat.Local;
        if (sender == null || sender.IsDead || local == null || !local.IsSpawned || local.IsDead)
        {
            PlayerStatusHud.Instance?.ShowToast(
                GameLocalization.T("Trade partner is no longer available.", "ไม่พบผู้เล่นที่ขอเทรดแล้ว"),
                new Color(1f, 0.56f, 0.38f), 2.2f);
            return;
        }

        if (Vector3.Distance(local.transform.position, sender.transform.position) > MaxTradeDistance)
        {
            PlayerStatusHud.Instance?.ShowToast(
                GameLocalization.T("Too far away to accept Trade (within 12m).", "อยู่ห่างกันเกินไปสำหรับการเทรด (ภายใน 12 เมตร)"),
                new Color(1f, 0.56f, 0.38f), 2.4f);
            sender.RPC_TradeResponse(_pendingSessionId, local.Object.InputAuthority, PartyManager.GetDisplayName(local), false);
            return;
        }

        _sessionId = _pendingSessionId;
        _partnerRef = _pendingSenderRef;
        _partnerName = _pendingSenderName;
        ResetOfferState();

        sender.RPC_TradeResponse(_sessionId, local.Object.InputAuthority, PartyManager.GetDisplayName(local), true);
        OpenTradeModal();
    }

    private void DeclinePendingRequest()
    {
        if (_inviteBanner != null) _inviteBanner.SetActive(false);
        var sender = FindPlayerByRef(_pendingSenderRef);
        var local = PlayerCombat.Local;
        if (sender != null && local != null && local.IsSpawned)
            sender.RPC_TradeResponse(_pendingSessionId, local.Object.InputAuthority, PartyManager.GetDisplayName(local), false);
        _pendingSessionId = 0;
        _pendingSenderRef = PlayerRef.None;
    }

    private void OpenTradeModal()
    {
        _tradeOpen = true;
        _tradeExecuted = false;
        GameplayInput.PushBlocker(BlockerKey);
        if (_modalRoot != null) _modalRoot.SetActive(true);
        GameAudioManager.Play(GameSfxCue.UiOpen);
        RefreshUi();
    }

    private void CancelTrade(string reason)
    {
        var partner = FindPlayerByRef(_partnerRef);
        var local = PlayerCombat.Local;
        if (partner != null && local != null && local.IsSpawned && _sessionId > 0)
            partner.RPC_TradeCancel(_sessionId, local.Object.InputAuthority, reason);
        CloseTradeLocal(reason);
    }

    private void CloseTradeLocal(string toastMessage)
    {
        _tradeOpen = false;
        _sessionId = 0;
        _partnerRef = PlayerRef.None;
        ResetOfferState();
        GameplayInput.PopBlocker(BlockerKey);
        if (_modalRoot != null) _modalRoot.SetActive(false);
        if (!string.IsNullOrEmpty(toastMessage))
            PlayerStatusHud.Instance?.ShowToast(toastMessage, new Color(1f, 0.78f, 0.36f), 2.5f);
    }

    private void ResetOfferState()
    {
        _myOfferSeq = 0;
        _partnerOfferSeq = 0;
        _lockedDigest = 0;
        for (int i = 0; i < MaxOfferSlots; i++)
        {
            _myOffers[i] = default;
            _partnerOffers[i] = default;
        }
        _myGold = 0;
        _partnerGold = 0;
        _myLocked = false;
        _partnerLocked = false;
        _myCommitAck = false;
        _partnerCommitAck = false;
        _tradeExecuted = false;
    }

    private void ToggleBagSlotInOffer(int bagIndex)
    {
        if (_myCommitAck) return; // ห้ามแก้ข้อเสนอหลังกดยืนยันแล้ว
        var inv = InventoryManager.Local;
        if (inv == null) return;
        var slot = inv.GetSlot(bagIndex);
        if (slot == null || slot.item == null || slot.quantity <= 0) return;
        if (inv.IsSlotEquipped(bagIndex) || inv.IsSlotLocked(bagIndex) || !slot.item.droppable || slot.item.type == ItemType.QuestItem)
            return;

        for (int i = 0; i < MaxOfferSlots; i++)
        {
            if (_myOffers[i].IsValid && _myOffers[i].localBagIndex == bagIndex)
            {
                _myOffers[i] = default;
                SendSlotUpdate((byte)i);
                return;
            }
        }

        for (int i = 0; i < MaxOfferSlots; i++)
        {
            if (!_myOffers[i].IsValid)
            {
                _myOffers[i] = new OfferSlot
                {
                    localBagIndex = bagIndex,
                    itemId = slot.item.itemId,
                    quantity = slot.quantity,
                    enhancementLevel = slot.enhancementLevel
                };
                SendSlotUpdate((byte)i);
                return;
            }
        }
    }

    private void RemoveMyOfferSlot(int offerIdx)
    {
        if (_myCommitAck || offerIdx < 0 || offerIdx >= MaxOfferSlots) return;
        if (!_myOffers[offerIdx].IsValid) return;
        _myOffers[offerIdx] = default;
        SendSlotUpdate((byte)offerIdx);
    }

    private void AdjustMyGold(int delta)
    {
        if (_myCommitAck) return;
        var inv = InventoryManager.Local;
        int maxGold = inv != null ? Mathf.Max(0, inv.Gold) : 0;
        long sum = (long)_myGold + delta;
        int next = delta == int.MinValue ? 0 : (int)System.Math.Clamp(sum, 0L, maxGold);
        if (next == _myGold) return;
        _myGold = next;
        _myOfferSeq++;
        ResetLocksForVersionChange();
        var partner = FindPlayerByRef(_partnerRef);
        var local = PlayerCombat.Local;
        if (partner != null && local != null && local.IsSpawned)
            partner.RPC_TradeSetGold(_sessionId, local.Object.InputAuthority, _myOfferSeq, _myGold);
        RefreshUi();
    }

    private void SendSlotUpdate(byte slotIdx)
    {
        _myOfferSeq++;
        ResetLocksForVersionChange();
        var partner = FindPlayerByRef(_partnerRef);
        var local = PlayerCombat.Local;
        if (partner != null && local != null && local.IsSpawned)
        {
            var o = _myOffers[slotIdx];
            partner.RPC_TradeSetSlot(_sessionId, local.Object.InputAuthority, _myOfferSeq, slotIdx, o.itemId ?? "", o.quantity, o.enhancementLevel);
        }
        RefreshUi();
    }

    private void OnClickLock()
    {
        if (!_tradeOpen || _myCommitAck) return;
        _myLocked = !_myLocked;
        int digest = GetCurrentOfferDigest();
        if (_myLocked) _lockedDigest = digest;
        var partner = FindPlayerByRef(_partnerRef);
        var local = PlayerCombat.Local;
        if (partner != null && local != null && local.IsSpawned)
            partner.RPC_TradeSetLock(_sessionId, local.Object.InputAuthority, digest, _myLocked);
        RefreshUi();
    }

    private void OnClickConfirm()
    {
        if (!_tradeOpen || !_myLocked || !_partnerLocked || _myCommitAck) return;
        var partner = FindPlayerByRef(_partnerRef);
        var local = PlayerCombat.Local;
        if (partner == null || local == null || !local.IsSpawned) return;

        int digest = GetCurrentOfferDigest();
        if (digest != _lockedDigest)
        {
            ResetLocksForVersionChange();
            RefreshUi();
            return;
        }

        if (!ValidateLocalSideBeforeTrade(out string err))
        {
            partner.RPC_TradeCommitAck(_sessionId, local.Object.InputAuthority, digest, false);
            CloseTradeLocal(err);
            return;
        }

        _myCommitAck = true;
        partner.RPC_TradeCommitAck(_sessionId, local.Object.InputAuthority, digest, true);
        if (_myCommitAck && _partnerCommitAck && !_tradeExecuted)
        {
            ExecuteLocalTradeTransfer();
            return;
        }
        RefreshUi();
    }

    private bool ValidateLocalSideBeforeTrade(out string error)
    {
        error = null;
        var inv = InventoryManager.Local;
        var local = PlayerCombat.Local;
        if (inv == null || local == null || local.IsDead)
        {
            error = GameLocalization.T("Inventory not ready.", "กระเป๋ายังไม่พร้อมใช้งาน");
            return false;
        }
        var partner = FindPlayerByRef(_partnerRef);
        if (partner == null || !partner.IsSpawned || partner.IsDead)
        {
            error = GameLocalization.T("Trade partner unavailable.", "คู่เทรดไม่อยู่หรือไม่พร้อมแลกเปลี่ยน");
            return false;
        }
        if (Vector3.Distance(local.transform.position, partner.transform.position) > MaxTradeDistance + 2f)
        {
            error = GameLocalization.T("Trade partner is too far away.", "คู่เทรดอยู่ห่างเกินไป");
            return false;
        }
        if (_myGold < 0 || _myGold > inv.Gold)
        {
            error = GameLocalization.T("Not enough Gold.", "ทองไม่เพียงพอ");
            return false;
        }
        if (_partnerGold < 0 || _partnerGold > partner.NetworkGold)
        {
            error = GameLocalization.T("Partner does not have enough Gold.", "คู่เทรดมีทองไม่เพียงพอ");
            return false;
        }

        int incomingSlotsNeeded = 0;
        for (int i = 0; i < MaxOfferSlots; i++)
        {
            var po = _partnerOffers[i];
            if (po.IsValid)
            {
                var pItem = ItemRegistry.Get(po.itemId);
                if (pItem == null || !pItem.droppable || pItem.type == ItemType.QuestItem)
                {
                    error = GameLocalization.T("Invalid item in trade offer.", "พบไอเทมไม่ถูกต้องในข้อเสนอเทรด");
                    return false;
                }
                int maxEnh = pItem.IsEquippable ? EnhancementSystem.MaxEnhancementLevel : 0;
                if (po.quantity <= 0 || po.quantity > Mathf.Max(1, pItem.MaxStackSize) || po.enhancementLevel < 0 || po.enhancementLevel > maxEnh)
                {
                    error = GameLocalization.T("Invalid item stack or enhancement level in trade.", "จำนวนหรือระดับตีบวกของไอเทมไม่ถูกต้อง");
                    return false;
                }
                incomingSlotsNeeded++;
            }
        }

        int outgoingSlotsFreed = 0;
        var seenBagIndices = new HashSet<int>();
        for (int i = 0; i < MaxOfferSlots; i++)
        {
            var o = _myOffers[i];
            if (!o.IsValid) continue;
            if (!seenBagIndices.Add(o.localBagIndex))
            {
                error = GameLocalization.T("Duplicate bag slot in trade offer.", "พบช่องกระเป๋าซ้ำในข้อเสนอเทรด");
                return false;
            }
            var slot = inv.GetSlot(o.localBagIndex);
            if (slot == null || slot.item == null || slot.item.itemId != o.itemId ||
                slot.quantity < o.quantity || slot.enhancementLevel != o.enhancementLevel ||
                inv.IsSlotEquipped(o.localBagIndex) || inv.IsSlotLocked(o.localBagIndex))
            {
                error = GameLocalization.T("One of your offered items changed or is locked.", "ไอเทมที่เสนอมีการเปลี่ยนแปลงหรือถูกล็อกอยู่");
                return false;
            }
            // นับเป็นช่องว่างคืนเฉพาะกรณีที่เทรดออกหมดทั้งกองเท่านั้น!
            if (slot.quantity == o.quantity)
                outgoingSlotsFreed++;
        }

        if (inv.FreeBagSlotCount + outgoingSlotsFreed < incomingSlotsNeeded)
        {
            error = GameLocalization.T("Not enough free bag space for incoming trade items!", "ช่องกระเป๋าไม่พอรับไอเทมที่แลกเปลี่ยน!");
            return false;
        }
        return true;
    }

    private void ExecuteLocalTradeTransfer()
    {
        if (_tradeExecuted) return;
        if (!ValidateLocalSideBeforeTrade(out string err))
        {
            CancelTrade(err);
            return;
        }

        _tradeExecuted = true;
        var inv = InventoryManager.Local;
        var local = PlayerCombat.Local;

        if (_myGold > 0 && !local.TrySpendGold(_myGold))
        {
            _tradeExecuted = false;
            CancelTrade(GameLocalization.T("Not enough Gold.", "ทองไม่เพียงพอ"));
            return;
        }

        var indices = new List<OfferSlot>();
        for (int i = 0; i < MaxOfferSlots; i++)
            if (_myOffers[i].IsValid) indices.Add(_myOffers[i]);
        indices.Sort((a, b) => b.localBagIndex.CompareTo(a.localBagIndex));

        var consumed = new List<OfferSlot>(indices.Count);
        for (int i = 0; i < indices.Count; i++)
        {
            int taken = inv.ConsumeSlotAtExactIndex(indices[i].localBagIndex, indices[i].quantity);
            if (taken < indices[i].quantity)
            {
                // Rollback partially consumed items and gold safely
                if (taken > 0)
                {
                    var partialData = ItemRegistry.Get(indices[i].itemId);
                    if (partialData != null) inv.AddItem(partialData, taken, indices[i].enhancementLevel);
                }
                for (int r = 0; r < consumed.Count; r++)
                {
                    var rd = ItemRegistry.Get(consumed[r].itemId);
                    if (rd != null) inv.AddItem(rd, consumed[r].quantity, consumed[r].enhancementLevel);
                }
                if (_myGold > 0) local.AddGold(_myGold, "TradeRollback");
                _tradeExecuted = false;
                CancelTrade(GameLocalization.T("Trade aborted: item state changed.", "ยกเลิกการเทรด: สถานะไอเทมเปลี่ยนแปลง"));
                return;
            }
            consumed.Add(indices[i]);
        }

        if (_partnerGold > 0)
            local.AddGold(_partnerGold, "Trade");

        for (int i = 0; i < MaxOfferSlots; i++)
        {
            var po = SanitizeIncomingOfferSlot(_partnerOffers[i].itemId, _partnerOffers[i].quantity, _partnerOffers[i].enhancementLevel);
            if (!po.IsValid) continue;
            var itemData = ItemRegistry.Get(po.itemId);
            if (itemData != null)
                inv.AddItem(itemData, po.quantity, po.enhancementLevel);
        }

        GameAudioManager.Play(GameSfxCue.ShopBuy);
        // บันทึกลงดิสก์ + คิว Cloud ทันทีแบบ Synchronous เพื่อกันการกด Alt+F4 หลังจบเทรดแล้วเซฟย้อนกลับ
        if (PlayerSaveManager.Instance != null)
            PlayerSaveManager.Instance.SaveNow("PlayerTradeCompleted");
        else
            PlayerSaveManager.RequestAutoSave("PlayerTradeCompleted");
        CloseTradeLocal(GameLocalization.Tf("Trade with {0} completed!", "แลกเปลี่ยนกับ {0} สำเร็จแล้ว!", _partnerName));
    }

    private static PlayerCombat FindPlayerByRef(PlayerRef pref)
    {
        if (pref == PlayerRef.None) return null;
        for (int i = 0; i < PlayerCombat.All.Count; i++)
        {
            var p = PlayerCombat.All[i];
            if (p != null && p.IsSpawned && p.Object != null && p.Object.InputAuthority == pref)
                return p;
        }
        return null;
    }

    private void RefreshUi()
    {
        if (!_tradeOpen || _modalRoot == null) return;

        if (_titleText != null)
            _titleText.text = GameLocalization.Tf("PLAYER TRADE  —  {0}", "แลกเปลี่ยนไอเทม (TRADE)  —  {0}", _partnerName);
        if (_myHeaderText != null)
            _myHeaderText.text = GameLocalization.T("YOUR OFFER", "ข้อเสนอของคุณ") + (_myLocked ? GameLocalization.T(" [LOCKED]", " [ล็อกแล้ว]") : "");
        if (_partnerHeaderText != null)
            _partnerHeaderText.text = GameLocalization.Tf("{0}'s OFFER", "ข้อเสนอของ {0}", _partnerName) + (_partnerLocked ? GameLocalization.T(" [LOCKED]", " [ล็อกแล้ว]") : "");

        if (_myGoldText != null)
            _myGoldText.text = GameLocalization.Tf("Gold: {0:N0} G", "ทอง: {0:N0} G", _myGold);
        if (_partnerGoldText != null)
            _partnerGoldText.text = GameLocalization.Tf("Gold: {0:N0} G", "ทอง: {0:N0} G", _partnerGold);

        for (int i = 0; i < MaxOfferSlots; i++)
        {
            if (_mySlotTexts[i] != null)
                _mySlotTexts[i].text = FormatOfferSlot(_myOffers[i], isMine: true);
            if (_partnerSlotTexts[i] != null)
                _partnerSlotTexts[i].text = FormatOfferSlot(_partnerOffers[i], isMine: false);
        }

        if (_lockBtn != null) _lockBtn.interactable = !_myCommitAck;
        if (_lockBtnText != null)
            _lockBtnText.text = _myLocked ? GameLocalization.T("UNLOCK OFFER", "ปลดล็อกข้อเสนอ") : GameLocalization.T("LOCK OFFER", "ล็อกข้อเสนอ");
        if (_confirmBtn != null)
            _confirmBtn.interactable = _myLocked && _partnerLocked && !_myCommitAck;
        if (_confirmBtnText != null)
            _confirmBtnText.text = _myCommitAck ? GameLocalization.T("WAITING PARTNER...", "รอเพื่อนยืนยัน...") : GameLocalization.T("CONFIRM TRADE", "ยืนยันแลกเปลี่ยน");

        if (_statusText != null)
        {
            if (_myCommitAck && !_partnerCommitAck)
                _statusText.text = GameLocalization.T("Confirmed! Waiting for partner to confirm...", "คุณยืนยันแล้ว! กำลังรอเพื่อนกดยืนยัน...");
            else if (_myLocked && _partnerLocked)
                _statusText.text = GameLocalization.T("Both sides locked! Click CONFIRM TRADE to exchange.", "ล็อกข้อเสนอครบทั้งสองฝั่งแล้ว! กดปุ่มยืนยันแลกเปลี่ยนได้เลย");
            else
                _statusText.text = GameLocalization.T("Select items from your bag below, then click LOCK OFFER.", "เลือกไอเทมจากกระเป๋าด้านล่าง จากนั้นกดล็อกข้อเสนอทั้งสองฝั่ง");
        }

        RebuildBagPicker();
    }

    private string FormatOfferSlot(OfferSlot slot, bool isMine)
    {
        if (!slot.IsValid)
            return isMine ? GameLocalization.T("- Empty Slot -", "- ช่องว่าง -") : "-";
        var data = ItemRegistry.Get(slot.itemId);
        string name = data != null ? data.displayName : slot.itemId;
        string enh = slot.enhancementLevel > 0 ? $" +{slot.enhancementLevel}" : "";
        string qty = slot.quantity > 1 ? $" x{slot.quantity}" : "";
        return $"{name}{enh}{qty}";
    }

    private void RebuildBagPicker()
    {
        if (_bagPickerContent == null) return;
        for (int i = _bagPickerContent.childCount - 1; i >= 0; i--)
            Destroy(_bagPickerContent.GetChild(i).gameObject);

        var inv = InventoryManager.Local;
        if (inv == null) return;

        int shown = 0;
        for (int idx = 0; idx < inv.Capacity; idx++)
        {
            var slot = inv.GetSlot(idx);
            if (slot == null || slot.item == null || slot.quantity <= 0) continue;
            if (inv.IsSlotEquipped(idx) || inv.IsSlotLocked(idx) || !slot.item.droppable || slot.item.type == ItemType.QuestItem)
                continue;

            bool selected = false;
            for (int k = 0; k < MaxOfferSlots; k++)
                if (_myOffers[k].IsValid && _myOffers[k].localBagIndex == idx) selected = true;

            int capturedIdx = idx;
            var btn = CreateSimpleButton(_bagPickerContent, $"BagItem_{idx}",
                $"{(selected ? "✓ " : "")}{slot.item.displayName}{(slot.enhancementLevel > 0 ? $" +{slot.enhancementLevel}" : "")}{(slot.quantity > 1 ? $" x{slot.quantity}" : "")}",
                selected ? new Color(0.22f, 0.56f, 0.34f, 0.95f) : new Color(0.16f, 0.14f, 0.12f, 0.92f),
                () => ToggleBagSlotInOffer(capturedIdx));
            btn.interactable = !_myCommitAck;
            var le = btn.gameObject.AddComponent<LayoutElement>();
            le.preferredHeight = 28f;
            shown++;
        }

        if (shown == 0)
        {
            var emptyTxt = CreateSimpleText(_bagPickerContent, "EmptyBag",
                GameLocalization.T("No tradable items in bag (unequip & unlock first).", "ไม่มีไอเทมที่เทรดได้ในกระเป๋า (ต้องถอดออกและปลดล็อกก่อน)"),
                12, new Color(0.75f, 0.72f, 0.66f), TextAnchor.MiddleCenter);
            var le = emptyTxt.gameObject.AddComponent<LayoutElement>();
            le.preferredHeight = 30f;
        }
    }

    private void BuildUi()
    {
        var canvasGo = new GameObject("PlayerTradeCanvas");
        canvasGo.transform.SetParent(transform, false);
        UITheme.ConfigureCanvas(canvasGo, UISortOrder.SystemMenu - 2, addRaycaster: true);

        // 1. Incoming Trade Request Banner (เลื่อนลงใต้ BossHudUI เพื่อไม่ให้ชนหลอดเลือดบอส)
        _inviteBanner = new GameObject("TradeInviteBanner");
        _inviteBanner.transform.SetParent(canvasGo.transform, false);
        var bImg = _inviteBanner.AddComponent<Image>();
        Sprite woodPlaque = GrimoireTheme.GetWoodPlaqueSprite();
        if (woodPlaque != null) GrimoireTheme.ApplySliced(bImg, woodPlaque, Color.white);
        else bImg.color = new Color(0.10f, 0.08f, 0.06f, 0.94f);
        var brt = bImg.rectTransform;
        brt.anchorMin = brt.anchorMax = brt.pivot = new Vector2(0.5f, 1f);
        brt.anchoredPosition = new Vector2(0f, -210f);
        brt.sizeDelta = new Vector2(460f, 78f);

        _inviteBannerText = CreateSimpleText(_inviteBanner.transform, "InviteText", "", 14, GrimoireTheme.BrassGoldBright, TextAnchor.MiddleCenter);
        _inviteBannerText.rectTransform.anchorMin = new Vector2(0.03f, 0.50f);
        _inviteBannerText.rectTransform.anchorMax = new Vector2(0.97f, 0.96f);
        _inviteBannerText.rectTransform.offsetMin = _inviteBannerText.rectTransform.offsetMax = Vector2.zero;

        var acceptBtn = CreateSimpleButton(_inviteBanner.transform, "AcceptBtn", GameLocalization.T("Accept", "ยอมรับ"), new Color(0.18f, 0.52f, 0.28f), AcceptPendingRequest);
        var art = acceptBtn.GetComponent<RectTransform>();
        art.anchorMin = new Vector2(0.14f, 0.08f); art.anchorMax = new Vector2(0.48f, 0.46f);
        art.offsetMin = art.offsetMax = Vector2.zero;
        _acceptBtnText = acceptBtn.GetComponentInChildren<Text>();

        var declineBtn = CreateSimpleButton(_inviteBanner.transform, "DeclineBtn", GameLocalization.T("Decline", "ปฏิเสธ"), new Color(0.54f, 0.18f, 0.18f), DeclinePendingRequest);
        var drt = declineBtn.GetComponent<RectTransform>();
        drt.anchorMin = new Vector2(0.52f, 0.08f); drt.anchorMax = new Vector2(0.86f, 0.46f);
        drt.offsetMin = drt.offsetMax = Vector2.zero;
        _declineBtnText = declineBtn.GetComponentInChildren<Text>();

        _inviteBanner.SetActive(false);

        // 2. Main Trade Modal (ใช้ธีม GrimoireTheme)
        _modalRoot = new GameObject("TradeModalRoot");
        _modalRoot.transform.SetParent(canvasGo.transform, false);
        var bg = _modalRoot.AddComponent<Image>();
        Sprite dialogSp = GrimoireTheme.GetDialogBoxSprite() ?? GrimoireTheme.GetWoodFrameSprite();
        if (dialogSp != null) GrimoireTheme.ApplySliced(bg, dialogSp, new Color(0.20f, 0.17f, 0.15f, 0.97f));
        else bg.color = new Color(0.08f, 0.07f, 0.06f, 0.96f);
        var mrt = bg.rectTransform;
        mrt.anchorMin = mrt.anchorMax = mrt.pivot = new Vector2(0.5f, 0.5f);
        mrt.sizeDelta = new Vector2(720f, 520f);

        _titleText = CreateSimpleText(_modalRoot.transform, "Title", "TRADE", 18, GrimoireTheme.BrassGoldBright, TextAnchor.MiddleCenter);
        _titleText.rectTransform.anchorMin = new Vector2(0.04f, 0.90f);
        _titleText.rectTransform.anchorMax = new Vector2(0.90f, 0.98f);
        _titleText.rectTransform.offsetMin = _titleText.rectTransform.offsetMax = Vector2.zero;

        var closeBtn = CreateSimpleButton(_modalRoot.transform, "CloseBtn", "X", new Color(0.55f, 0.16f, 0.16f),
            () => CancelTrade(GameLocalization.T("Trade cancelled.", "ยกเลิกการเทรดแล้ว")));
        var crt = closeBtn.GetComponent<RectTransform>();
        crt.anchorMin = new Vector2(0.92f, 0.91f); crt.anchorMax = new Vector2(0.98f, 0.97f);
        crt.offsetMin = crt.offsetMax = Vector2.zero;

        _myHeaderText = CreateSimpleText(_modalRoot.transform, "MyHeader", "YOUR OFFER", 14, new Color(0.42f, 0.92f, 0.64f), TextAnchor.MiddleLeft);
        _myHeaderText.rectTransform.anchorMin = new Vector2(0.04f, 0.82f); _myHeaderText.rectTransform.anchorMax = new Vector2(0.48f, 0.88f);
        _myHeaderText.rectTransform.offsetMin = _myHeaderText.rectTransform.offsetMax = Vector2.zero;

        _partnerHeaderText = CreateSimpleText(_modalRoot.transform, "PartnerHeader", "PARTNER OFFER", 14, new Color(0.45f, 0.82f, 1f), TextAnchor.MiddleLeft);
        _partnerHeaderText.rectTransform.anchorMin = new Vector2(0.52f, 0.82f); _partnerHeaderText.rectTransform.anchorMax = new Vector2(0.96f, 0.88f);
        _partnerHeaderText.rectTransform.offsetMin = _partnerHeaderText.rectTransform.offsetMax = Vector2.zero;

        for (int i = 0; i < MaxOfferSlots; i++)
        {
            float yTop = 0.80f - i * 0.08f;
            float yBot = yTop - 0.07f;
            int idx = i;
            var myBtn = CreateSimpleButton(_modalRoot.transform, $"MySlot_{i}", "-", new Color(0.14f, 0.13f, 0.11f), () => RemoveMyOfferSlot(idx));
            var myRt = myBtn.GetComponent<RectTransform>();
            myRt.anchorMin = new Vector2(0.04f, yBot); myRt.anchorMax = new Vector2(0.48f, yTop);
            myRt.offsetMin = myRt.offsetMax = Vector2.zero;
            _mySlotTexts[i] = myBtn.GetComponentInChildren<Text>();

            var pBox = new GameObject($"PartnerSlot_{i}");
            pBox.transform.SetParent(_modalRoot.transform, false);
            var pImg = pBox.AddComponent<Image>();
            pImg.color = new Color(0.12f, 0.13f, 0.16f, 0.95f);
            pImg.rectTransform.anchorMin = new Vector2(0.52f, yBot); pImg.rectTransform.anchorMax = new Vector2(0.96f, yTop);
            pImg.rectTransform.offsetMin = pImg.rectTransform.offsetMax = Vector2.zero;
            _partnerSlotTexts[i] = CreateSimpleText(pBox.transform, "Txt", "-", 13, Color.white, TextAnchor.MiddleCenter);
            _partnerSlotTexts[i].rectTransform.anchorMin = Vector2.zero; _partnerSlotTexts[i].rectTransform.anchorMax = Vector2.one;
            _partnerSlotTexts[i].rectTransform.offsetMin = _partnerSlotTexts[i].rectTransform.offsetMax = Vector2.zero;
        }

        _myGoldText = CreateSimpleText(_modalRoot.transform, "MyGold", "Gold: 0 G", 14, GrimoireTheme.BrassGoldBright, TextAnchor.MiddleLeft);
        _myGoldText.rectTransform.anchorMin = new Vector2(0.04f, 0.42f); _myGoldText.rectTransform.anchorMax = new Vector2(0.24f, 0.47f);
        _myGoldText.rectTransform.offsetMin = _myGoldText.rectTransform.offsetMax = Vector2.zero;

        CreateGoldAdjustBtn(_modalRoot.transform, "+50", 0.24f, 0.30f, 50);
        CreateGoldAdjustBtn(_modalRoot.transform, "+200", 0.31f, 0.37f, 200);
        CreateGoldAdjustBtn(_modalRoot.transform, "+1K", 0.38f, 0.43f, 1000);
        CreateGoldAdjustBtn(_modalRoot.transform, "0", 0.44f, 0.48f, int.MinValue);

        _partnerGoldText = CreateSimpleText(_modalRoot.transform, "PartnerGold", "Gold: 0 G", 14, GrimoireTheme.BrassGoldBright, TextAnchor.MiddleLeft);
        _partnerGoldText.rectTransform.anchorMin = new Vector2(0.52f, 0.42f); _partnerGoldText.rectTransform.anchorMax = new Vector2(0.96f, 0.47f);
        _partnerGoldText.rectTransform.offsetMin = _partnerGoldText.rectTransform.offsetMax = Vector2.zero;

        var scrollGo = new GameObject("BagPickerScroll");
        scrollGo.transform.SetParent(_modalRoot.transform, false);
        var sImg = scrollGo.AddComponent<Image>();
        sImg.color = new Color(0.05f, 0.05f, 0.05f, 0.85f);
        sImg.rectTransform.anchorMin = new Vector2(0.04f, 0.16f); sImg.rectTransform.anchorMax = new Vector2(0.96f, 0.40f);
        sImg.rectTransform.offsetMin = sImg.rectTransform.offsetMax = Vector2.zero;
        scrollGo.AddComponent<RectMask2D>();
        var sr = scrollGo.AddComponent<ScrollRect>();
        sr.horizontal = false;

        var contentGo = new GameObject("Content");
        contentGo.transform.SetParent(scrollGo.transform, false);
        var crt2 = contentGo.AddComponent<RectTransform>();
        crt2.anchorMin = new Vector2(0f, 1f); crt2.anchorMax = new Vector2(1f, 1f); crt2.pivot = new Vector2(0.5f, 1f);
        crt2.offsetMin = crt2.offsetMax = Vector2.zero;
        var vlg = contentGo.AddComponent<VerticalLayoutGroup>();
        vlg.spacing = 4f; vlg.padding = new RectOffset(6, 6, 6, 6);
        vlg.childControlWidth = true; vlg.childForceExpandWidth = true;
        vlg.childControlHeight = true; vlg.childForceExpandHeight = false;
        contentGo.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
        sr.content = crt2;
        _bagPickerContent = contentGo.transform;

        _statusText = CreateSimpleText(_modalRoot.transform, "Status", "", 12, new Color(0.92f, 0.88f, 0.76f), TextAnchor.MiddleCenter);
        _statusText.rectTransform.anchorMin = new Vector2(0.04f, 0.10f); _statusText.rectTransform.anchorMax = new Vector2(0.96f, 0.15f);
        _statusText.rectTransform.offsetMin = _statusText.rectTransform.offsetMax = Vector2.zero;

        _lockBtn = CreateSimpleButton(_modalRoot.transform, "LockBtn", "LOCK OFFER", new Color(0.24f, 0.36f, 0.56f), OnClickLock);
        var lrt = _lockBtn.GetComponent<RectTransform>();
        lrt.anchorMin = new Vector2(0.06f, 0.02f); lrt.anchorMax = new Vector2(0.48f, 0.09f);
        lrt.offsetMin = lrt.offsetMax = Vector2.zero;
        _lockBtnText = _lockBtn.GetComponentInChildren<Text>();

        _confirmBtn = CreateSimpleButton(_modalRoot.transform, "ConfirmBtn", "CONFIRM TRADE", new Color(0.18f, 0.56f, 0.30f), OnClickConfirm);
        var cfrt = _confirmBtn.GetComponent<RectTransform>();
        cfrt.anchorMin = new Vector2(0.52f, 0.02f); cfrt.anchorMax = new Vector2(0.94f, 0.09f);
        cfrt.offsetMin = cfrt.offsetMax = Vector2.zero;
        _confirmBtnText = _confirmBtn.GetComponentInChildren<Text>();

        _modalRoot.SetActive(false);
    }

    private void CreateGoldAdjustBtn(Transform parent, string label, float xMin, float xMax, int delta)
    {
        var btn = CreateSimpleButton(parent, "Gold_" + label, label, new Color(0.32f, 0.24f, 0.12f), () => AdjustMyGold(delta));
        var rt = btn.GetComponent<RectTransform>();
        rt.anchorMin = new Vector2(xMin, 0.42f); rt.anchorMax = new Vector2(xMax, 0.47f);
        rt.offsetMin = rt.offsetMax = Vector2.zero;
    }

    private static Text CreateSimpleText(Transform parent, string name, string text, int fontSize, Color color, TextAnchor align)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        var t = go.AddComponent<Text>();
        t.font = UITheme.GetFont();
        t.text = text;
        t.fontSize = fontSize;
        t.color = color;
        t.alignment = align;
        t.raycastTarget = false;
        GameLocalization.EnsureThaiVerticalSafe(t);
        return t;
    }

    private static Button CreateSimpleButton(Transform parent, string name, string label, Color bgColor, UnityEngine.Events.UnityAction onClick)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        var img = go.AddComponent<Image>();
        img.color = bgColor;
        var btn = go.AddComponent<Button>();
        btn.onClick.AddListener(onClick);
        var txt = CreateSimpleText(go.transform, "Label", label, 13, Color.white, TextAnchor.MiddleCenter);
        txt.rectTransform.anchorMin = Vector2.zero; txt.rectTransform.anchorMax = Vector2.one;
        txt.rectTransform.offsetMin = txt.rectTransform.offsetMax = Vector2.zero;
        return btn;
    }
}
