using System;
using System.Collections.Generic;
using Fusion;
using UnityEngine;

public enum PartySignalAction
{
    Invite = 1,
    Accept = 2,
    Decline = 3,
    Leave = 4,
    SyncMember = 5,
    Kick = 6,
    PromoteLeader = 7,
    ReadyCheckStart = 8,
    ReadyCheckYes = 9,
    ReadyCheckNo = 10
}

/// <summary>
/// ระบบปาร์ตี้ Co-op สำหรับ Photon Fusion Shared Mode:
///   - เชิญเพื่อนในห้องเข้าปาร์ตี้ได้สูงสุด 4 คน (ตรงกับขนาดห้อง MaxPlayers = 4) ผ่าน RPC_PartySignal + [Networked] PartyId Sync
///   - ซิงก์รายชื่อสมาชิกเข้า PartyHudUI (แสดงชื่อ, เลเวล, หลอด HP สด, สถานะ Downed, และระยะห่างแบบเรียลไทม์)
///   - รองรับระบบชุบชีวิตเพื่อนกลางไฟต์ ([Hold G] 2.5 วินาที) ร่วมกับ PlayerCombat และฟื้นรายชื่ออัตโนมัติเมื่อ Reconnect
/// </summary>
[DisallowMultipleComponent]
public sealed class PartyManager : MonoBehaviour
{
    public const int MaxPartySize = 8;
    public const float InviteTimeoutSeconds = 25f;

    public static PartyManager Instance { get; private set; }
    public static event Action PartyChanged;

    public int LocalPartyId { get; private set; }
    public PlayerRef PartyLeader { get; private set; }
    public bool IsInParty => LocalPartyId != 0 && _members.Count > 0;
    public IReadOnlyList<PlayerRef> Members => _members;

    public bool IsMember(PlayerRef playerRef)
    {
        if (playerRef == PlayerRef.None || !IsInParty) return false;
        for (int i = 0; i < _members.Count; i++)
        {
            if (_members[i] == playerRef) return true;
        }
        return false;
    }

    public static bool IsSelfOrPartyMember(PlayerRef candidateRef, PlayerRef localRef)
    {
        if (candidateRef == PlayerRef.None || localRef == PlayerRef.None) return false;
        if (candidateRef == localRef) return true;
        return Instance != null && Instance.IsMember(candidateRef);
    }

    /// <summary>คืน true เฉพาะเมื่อผู้เล่น 2 คนอยู่ปาร์ตี้เดียวกันจริง (ใช้กันชุบชีวิต [G] ใส่ศัตรู PvP)</summary>
    public static bool AreSamePartyAllies(PlayerCombat a, PlayerCombat b)
    {
        if (a == null || b == null || a == b) return false;
        if (a.IsSpawned && b.IsSpawned && a.NetworkPartyId != 0 && a.NetworkPartyId == b.NetworkPartyId) return true;
        if (Instance == null || !Instance.IsInParty) return false;
        PlayerRef refA = GetPlayerRef(a);
        PlayerRef refB = GetPlayerRef(b);
        return Instance.IsMember(refA) && Instance.IsMember(refB);
    }

    // สถานะคำเชิญเข้าปาร์ตี้ที่กำลังรอการตอบรับ
    public bool HasPendingInvite => PendingInvitePartyId != 0 && Time.unscaledTime < _pendingInviteExpiresAt;
    public int PendingInvitePartyId { get; private set; }
    public PlayerRef PendingInviteSender { get; private set; }
    public string PendingInviteSenderName { get; private set; } = string.Empty;

    // สถานะ Party Ready Check (เช็คความพร้อมก่อนลุยบอส Co-op)
    public const float ReadyCheckDuration = 15f;
    public bool IsReadyCheckActive => _readyCheckExpiresAt > Time.unscaledTime && IsInParty;
    public float ReadyCheckRemaining => Mathf.Max(0f, _readyCheckExpiresAt - Time.unscaledTime);
    public bool HasLocalRespondedReadyCheck { get; private set; }
    public string ReadyCheckInitiatorName { get; private set; } = string.Empty;
    public int ReadyYesCount => _readyYes.Count;
    public int ReadyNoCount => _readyNo.Count;

    private readonly List<PlayerRef> _members = new List<PlayerRef>(MaxPartySize);
    private readonly HashSet<PlayerRef> _readyYes = new HashSet<PlayerRef>();
    private readonly HashSet<PlayerRef> _readyNo = new HashSet<PlayerRef>();
    private float _readyCheckExpiresAt;
    private float _pendingInviteExpiresAt;
    private float _nextCleanupAt;

    public static PartyManager EnsureExists()
    {
        if (Instance != null) return Instance;
        var existing = FindAnyObjectByType<PartyManager>();
        if (existing != null)
        {
            Instance = existing;
            return existing;
        }

        var go = new GameObject("PartyManager");
        return go.AddComponent<PartyManager>();
    }

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;
    }

    private void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    private void Update()
    {
        if (PendingInvitePartyId != 0 && Time.unscaledTime >= _pendingInviteExpiresAt)
        {
            ClearPendingInvite();
            PartyChanged?.Invoke();
        }

        if (Time.unscaledTime >= _nextCleanupAt)
        {
            _nextCleanupAt = Time.unscaledTime + 1.5f;
            PruneDisconnectedMembers();
            SyncLocalPlayerNetworkParty();
        }
    }

    private void SyncLocalPlayerNetworkParty()
    {
        var local = PlayerCombat.Local;
        if (local == null || !local.IsSpawned) return;
        int leaderRaw = (LocalPartyId != 0 && PartyLeader != PlayerRef.None) ? PartyLeader.RawEncoded : 0;
        local.SetLocalPartyState(LocalPartyId, leaderRaw);
    }

    public static PlayerRef GetPlayerRef(PlayerCombat pc)
    {
        if (pc == null || !pc.IsSpawned) return PlayerRef.None;
        if (pc.Object != null && pc.Object.IsValid)
        {
            if (pc.Object.StateAuthority != PlayerRef.None) return pc.Object.StateAuthority;
            if (pc.Object.InputAuthority != PlayerRef.None) return pc.Object.InputAuthority;
        }
        if (pc.IsLocallyControlled && pc.Runner != null && pc.Runner.IsRunning)
            return pc.Runner.LocalPlayer;
        return PlayerRef.None;
    }

    public static string GetDisplayName(PlayerCombat pc)
    {
        if (pc == null) return "Player";
        var cap = pc.GetComponent<PlayerCapsule>();
        if (cap != null && cap.Object != null && cap.Object.IsValid && !string.IsNullOrEmpty(cap.Nick.Value))
            return cap.Nick.Value;
        PlayerRef pRef = GetPlayerRef(pc);
        return pRef != PlayerRef.None ? $"Player {pRef.PlayerId}" : pc.name;
    }

    public static PlayerCombat FindCombatByRef(PlayerRef playerRef)
    {
        if (playerRef == PlayerRef.None) return null;
        for (int i = 0; i < PlayerCombat.All.Count; i++)
        {
            var pc = PlayerCombat.All[i];
            if (pc == null || !pc.IsSpawned) continue;
            if (GetPlayerRef(pc) == playerRef) return pc;
        }
        return null;
    }

    public bool IsPartyMember(PlayerRef playerRef)
    {
        return playerRef != PlayerRef.None && _members.Contains(playerRef);
    }

    public bool IsPartyMember(PlayerCombat pc)
    {
        return IsPartyMember(GetPlayerRef(pc));
    }

    /// <summary>
    /// ส่งคำเชิญเข้าปาร์ตี้ไปยังผู้เล่นคนอื่นในห้องเดียวกัน
    /// </summary>
    public bool SendInvite(PlayerCombat target)
    {
        var local = PlayerCombat.Local;
        if (local == null || !local.IsSpawned || target == null || !target.IsSpawned || target == local)
            return false;

        PlayerRef localRef = GetPlayerRef(local);
        PlayerRef targetRef = GetPlayerRef(target);
        if (localRef == PlayerRef.None || targetRef == PlayerRef.None) return false;

        if (LocalPartyId != 0 && !IsLocalLeader)
        {
            PlayerStatusHud.Instance?.ShowToast(
                GameLocalization.T("Only the Party Leader can invite new members.", "เฉพาะหัวหน้าปาร์ตี้เท่านั้นที่เชิญสมาชิกเพิ่มได้"),
                new Color(1f, 0.65f, 0.30f), 2.2f);
            return false;
        }

        if (_members.Count >= MaxPartySize)
        {
            PlayerStatusHud.Instance?.ShowToast(
                GameLocalization.Tf("Party is full ({0}/{1})!", "ปาร์ตี้เต็มแล้ว ({0}/{1})!", MaxPartySize, MaxPartySize),
                new Color(1f, 0.55f, 0.30f), 2.2f);
            return false;
        }

        if (_members.Contains(targetRef))
        {
            PlayerStatusHud.Instance?.ShowToast(
                GameLocalization.Tf("{0} is already in your party.", "{0} อยู่ในปาร์ตี้ของคุณอยู่แล้ว", GetDisplayName(target)),
                new Color(0.85f, 0.85f, 0.85f), 2.0f);
            return false;
        }

        // หากยังไม่ได้ตั้งปาร์ตี้ ให้สร้าง PartyId ใหม่โดยให้เราเป็นหัวหน้า
        if (LocalPartyId == 0)
        {
            LocalPartyId = (Mathf.Abs(localRef.RawEncoded) * 10000) + UnityEngine.Random.Range(100, 9999);
            PartyLeader = localRef;
            _optedOutOfAutoParty = false;
            _members.Clear();
            _members.Add(localRef);
            SyncLocalPlayerNetworkParty();
            PartyChanged?.Invoke();
        }

        string myName = GetDisplayName(local);
        target.RPC_PartySignal((int)PartySignalAction.Invite, LocalPartyId, localRef, myName);
        PlayerStatusHud.Instance?.ShowToast(
            GameLocalization.Tf("Sent party invite to {0}.", "ส่งคำเชิญเข้าปาร์ตี้ถึง {0} แล้ว", GetDisplayName(target)),
            new Color(0.35f, 0.90f, 1f), 2.2f);
        return true;
    }

    /// <summary>ตอบรับคำเชิญเข้าปาร์ตี้ที่ค้างอยู่</summary>
    public bool AcceptPendingInvite()
    {
        if (!HasPendingInvite) return false;
        var local = PlayerCombat.Local;
        if (local == null || !local.IsSpawned) return false;

        PlayerRef localRef = GetPlayerRef(local);
        int partyId = PendingInvitePartyId;
        PlayerRef senderRef = PendingInviteSender;
        string senderName = PendingInviteSenderName;
        ClearPendingInvite();

        if (LocalPartyId != 0 && LocalPartyId != partyId)
            LeaveParty();

        LocalPartyId = partyId;
        PartyLeader = senderRef;
        _optedOutOfAutoParty = false;
        _members.Clear();
        if (senderRef != PlayerRef.None) _members.Add(senderRef);
        if (localRef != PlayerRef.None && !_members.Contains(localRef)) _members.Add(localRef);

        var senderCombat = FindCombatByRef(senderRef);
        if (senderCombat != null)
            senderCombat.RPC_PartySignal((int)PartySignalAction.Accept, partyId, localRef, GetDisplayName(local));

        PlayerStatusHud.Instance?.ShowToast(
            GameLocalization.Tf("Joined {0}'s Party!", "เข้าร่วมปาร์ตี้ของ {0} แล้ว!", senderName),
            new Color(0.30f, 0.96f, 0.72f), 2.4f);
        SyncLocalPlayerNetworkParty();
        PartyChanged?.Invoke();
        return true;
    }

    /// <summary>ปฏิเสธคำเชิญเข้าปาร์ตี้</summary>
    public void DeclinePendingInvite()
    {
        if (!HasPendingInvite) return;
        var local = PlayerCombat.Local;
        PlayerRef localRef = GetPlayerRef(local);
        var senderCombat = FindCombatByRef(PendingInviteSender);
        if (senderCombat != null && local != null)
            senderCombat.RPC_PartySignal((int)PartySignalAction.Decline, PendingInvitePartyId, localRef, GetDisplayName(local));
        ClearPendingInvite();
        PartyChanged?.Invoke();
    }

    public bool IsLocalLeader
    {
        get
        {
            var local = PlayerCombat.Local;
            if (local == null || !IsInParty) return false;
            return PartyLeader == GetPlayerRef(local);
        }
    }

    /// <summary>หัวหน้าปาร์ตี้เชิญสมาชิกออกจากปาร์ตี้ (Kick)</summary>
    public bool KickMember(PlayerRef targetRef)
    {
        if (!IsLocalLeader || targetRef == PlayerRef.None || targetRef == PartyLeader) return false;
        if (!_members.Contains(targetRef)) return false;

        var local = PlayerCombat.Local;
        string myName = local != null ? GetDisplayName(local) : "Leader";
        int partyId = LocalPartyId;

        for (int i = 0; i < _members.Count; i++)
        {
            PlayerRef mRef = _members[i];
            if (mRef == PartyLeader) continue;
            var mc = FindCombatByRef(mRef);
            if (mc != null)
                mc.RPC_PartySignal((int)PartySignalAction.Kick, partyId, targetRef, myName);
        }

        _members.Remove(targetRef);
        _readyYes.Remove(targetRef);
        _readyNo.Remove(targetRef);
        CheckReadyCheckCompletion();
        var kickedCombat = FindCombatByRef(targetRef);
        string kickedName = kickedCombat != null ? GetDisplayName(kickedCombat) : $"Player {targetRef.PlayerId}";
        PlayerStatusHud.Instance?.ShowToast(
            GameLocalization.Tf("Removed {0} from the party.", "นำ {0} ออกจากปาร์ตี้แล้ว", kickedName),
            new Color(1f, 0.65f, 0.35f), 2.2f);
        if (_members.Count <= 1)
        {
            LocalPartyId = 0;
            PartyLeader = PlayerRef.None;
            _members.Clear();
        }
        SyncLocalPlayerNetworkParty();
        PartyChanged?.Invoke();
        return true;
    }

    /// <summary>หัวหน้าปาร์ตี้เริ่มการเช็คความพร้อม (Ready Check) ก่อนเปิดบอส Co-op</summary>
    public bool StartReadyCheck()
    {
        if (!IsLocalLeader || _members.Count < 2) return false;
        var local = PlayerCombat.Local;
        PlayerRef localRef = GetPlayerRef(local);
        string myName = local != null ? GetDisplayName(local) : "Leader";

        _readyYes.Clear();
        _readyNo.Clear();
        if (localRef != PlayerRef.None) _readyYes.Add(localRef);
        HasLocalRespondedReadyCheck = true;
        ReadyCheckInitiatorName = myName;
        _readyCheckExpiresAt = Time.unscaledTime + ReadyCheckDuration;

        for (int i = 0; i < _members.Count; i++)
        {
            PlayerRef mRef = _members[i];
            if (mRef == localRef) continue;
            var mc = FindCombatByRef(mRef);
            if (mc != null)
                mc.RPC_PartySignal((int)PartySignalAction.ReadyCheckStart, LocalPartyId, localRef, myName);
        }

        PlayerStatusHud.Instance?.ShowToast(
            GameLocalization.T("Ready Check started! Waiting for party...", "เริ่มเช็คความพร้อมปาร์ตี้แล้ว! รอเพื่อนตอบรับ..."),
            GrimoireTheme.BrassGoldBright, 2.5f);
        PartyChanged?.Invoke();
        return true;
    }

    /// <summary>สมาชิกปาร์ตี้ตอบรับ Ready Check (พร้อม / ยังไม่พร้อม)</summary>
    public void RespondReadyCheck(bool ready)
    {
        if (!IsReadyCheckActive || HasLocalRespondedReadyCheck) return;
        var local = PlayerCombat.Local;
        PlayerRef localRef = GetPlayerRef(local);
        string myName = local != null ? GetDisplayName(local) : "Player";
        HasLocalRespondedReadyCheck = true;

        if (ready) { _readyYes.Add(localRef); _readyNo.Remove(localRef); }
        else { _readyNo.Add(localRef); _readyYes.Remove(localRef); }

        PartySignalAction act = ready ? PartySignalAction.ReadyCheckYes : PartySignalAction.ReadyCheckNo;
        for (int i = 0; i < _members.Count; i++)
        {
            PlayerRef mRef = _members[i];
            if (mRef == localRef) continue;
            var mc = FindCombatByRef(mRef);
            if (mc != null)
                mc.RPC_PartySignal((int)act, LocalPartyId, localRef, myName);
        }
        CheckReadyCheckCompletion();
        PartyChanged?.Invoke();
    }

    private void CheckReadyCheckCompletion()
    {
        if (!IsReadyCheckActive) return;
        if (_readyYes.Count + _readyNo.Count >= _members.Count)
        {
            bool allReady = _readyNo.Count == 0 && _readyYes.Count >= _members.Count;
            _readyCheckExpiresAt = 0f;
            PlayerStatusHud.Instance?.ShowToast(
                allReady
                    ? GameLocalization.T("★ ALL PARTY MEMBERS READY! Let's fight!", "★ สมาชิกปาร์ตี้พร้อมทุกคนแล้ว! ลุยเลย!")
                    : GameLocalization.Tf("Ready Check complete: {0}/{1} Ready.", "ผลเช็คความพร้อม: พร้อม {0}/{1} คน", _readyYes.Count, _members.Count),
                allReady ? new Color(0.32f, 0.96f, 0.66f) : new Color(1f, 0.72f, 0.32f), 3.2f);
            GameAudioManager.Play(allReady ? GameSfxCue.LevelUp : GameSfxCue.Warning);
        }
    }

    /// <summary>หัวหน้าปาร์ตี้โอนตำแหน่งหัวหน้าให้สมาชิกคนอื่น (Promote)</summary>
    public bool PromoteMemberToLeader(PlayerRef targetRef)
    {
        if (!IsLocalLeader || targetRef == PlayerRef.None || targetRef == PartyLeader) return false;
        if (!_members.Contains(targetRef)) return false;

        var targetCombat = FindCombatByRef(targetRef);
        string newLeaderName = targetCombat != null ? GetDisplayName(targetCombat) : $"Player {targetRef.PlayerId}";
        int partyId = LocalPartyId;

        for (int i = 0; i < _members.Count; i++)
        {
            PlayerRef mRef = _members[i];
            if (mRef == PartyLeader) continue;
            var mc = FindCombatByRef(mRef);
            if (mc != null)
                mc.RPC_PartySignal((int)PartySignalAction.PromoteLeader, partyId, targetRef, newLeaderName);
        }

        PartyLeader = targetRef;
        PlayerStatusHud.Instance?.ShowToast(
            GameLocalization.Tf("Promoted {0} to Party Leader.", "โอนตำแหน่งหัวหน้าปาร์ตี้ให้ {0} แล้ว", newLeaderName),
            new Color(0.95f, 0.84f, 0.32f), 2.4f);
        PartyChanged?.Invoke();
        return true;
    }

    /// <summary>ออกจากปาร์ตี้ปัจจุบันและแจ้งสมาชิกทุกคน</summary>
    public void LeaveParty()
    {
        if (LocalPartyId == 0) return;
        var local = PlayerCombat.Local;
        PlayerRef localRef = GetPlayerRef(local);
        string myName = local != null ? GetDisplayName(local) : "Player";
        int oldPartyId = LocalPartyId;

        for (int i = 0; i < _members.Count; i++)
        {
            PlayerRef memberRef = _members[i];
            if (memberRef == localRef) continue;
            var memberCombat = FindCombatByRef(memberRef);
            if (memberCombat != null)
                memberCombat.RPC_PartySignal((int)PartySignalAction.Leave, oldPartyId, localRef, myName);
        }

        LocalPartyId = 0;
        PartyLeader = PlayerRef.None;
        _optedOutOfAutoParty = true;
        _members.Clear();
        SyncLocalPlayerNetworkParty();
        PlayerStatusHud.Instance?.ShowToast(GameLocalization.T("Left the party.", "ออกจากปาร์ตี้แล้ว"), new Color(0.95f, 0.78f, 0.35f), 2.0f);
        PartyChanged?.Invoke();
    }

    /// <summary>รับสัญญาณปาร์ตี้จากผู้เล่นคนอื่นผ่าน PlayerCombat.RPC_PartySignal</summary>
    public void HandleNetworkSignal(PartySignalAction action, int partyId, PlayerRef senderRef, string senderName)
    {
        var local = PlayerCombat.Local;
        PlayerRef localRef = GetPlayerRef(local);
        if (local == null || localRef == PlayerRef.None) return;

        switch (action)
        {
            case PartySignalAction.Invite:
                if (partyId == 0 || senderRef == PlayerRef.None || senderRef == localRef) return;
                PendingInvitePartyId = partyId;
                PendingInviteSender = senderRef;
                PendingInviteSenderName = string.IsNullOrWhiteSpace(senderName) ? $"Player {senderRef.PlayerId}" : senderName;
                _pendingInviteExpiresAt = Time.unscaledTime + InviteTimeoutSeconds;
                PlayerStatusHud.Instance?.ShowToast(
                    GameLocalization.Tf("{0} invited you to a Party! (Press [P] or Accept)", "{0} เชิญคุณเข้าร่วมปาร์ตี้! (กด [P] หรือตอบรับ)", PendingInviteSenderName),
                    new Color(0.35f, 0.92f, 1f), 4.0f);
                PartyChanged?.Invoke();
                break;

            case PartySignalAction.Accept:
                if (senderRef == PlayerRef.None) return;
                if (partyId != LocalPartyId || LocalPartyId == 0 || !IsLocalLeader)
                {
                    // ปาร์ตี้ถูกยุบ/เปลี่ยนไปแล้ว — แจ้งกลับให้ผู้กดรับคำเชิญหลุดจากปาร์ตี้ผี (Phantom Party) ทันที
                    var staleJoiner = FindCombatByRef(senderRef);
                    if (staleJoiner != null && staleJoiner.IsSpawned)
                        staleJoiner.RPC_PartySignal((int)PartySignalAction.Decline, partyId, localRef, GetDisplayName(local));
                    return;
                }
                if (!_members.Contains(senderRef))
                {
                    if (_members.Count >= MaxPartySize)
                    {
                        var fullJoiner = FindCombatByRef(senderRef);
                        if (fullJoiner != null && fullJoiner.IsSpawned)
                            fullJoiner.RPC_PartySignal((int)PartySignalAction.Decline, partyId, localRef, GetDisplayName(local));
                        return;
                    }
                    _members.Add(senderRef);
                }

                // ซิงก์แบบ O(N): ส่งรายชื่อคนใหม่ให้สมาชิกเดิม และส่งรายชื่อสมาชิกเดิมให้คนใหม่ (ลดจาก 49 เหลือ 12 RPC ในห้อง 8 คน)
                var newJoinerCombat = FindCombatByRef(senderRef);
                string newJoinerName = newJoinerCombat != null ? GetDisplayName(newJoinerCombat) : senderName;
                for (int i = 0; i < _members.Count; i++)
                {
                    PlayerRef mRef = _members[i];
                    if (mRef == senderRef) continue;
                    var mCombat = FindCombatByRef(mRef);
                    if (newJoinerCombat != null && newJoinerCombat.IsSpawned)
                        newJoinerCombat.RPC_PartySignal((int)PartySignalAction.SyncMember, LocalPartyId, mRef, mCombat != null ? GetDisplayName(mCombat) : "");
                    if (mRef != localRef && mCombat != null && mCombat.IsSpawned)
                        mCombat.RPC_PartySignal((int)PartySignalAction.SyncMember, LocalPartyId, senderRef, newJoinerName);
                }
                PlayerStatusHud.Instance?.ShowToast(
                    GameLocalization.Tf("{0} joined the party!", "{0} เข้าร่วมปาร์ตี้แล้ว!", senderName),
                    new Color(0.32f, 0.96f, 0.72f), 2.5f);
                SyncLocalPlayerNetworkParty();
                PartyChanged?.Invoke();
                break;

            case PartySignalAction.Decline:
                if (partyId != LocalPartyId) return;
                if (!IsLocalLeader && senderRef == PartyLeader)
                {
                    // หัวหน้าแจ้งกลับว่าปาร์ตี้เดิมถูกยุบไปแล้วตอนกดรับคำเชิญ -> ยุบปาร์ตี้ผีทันที
                    LocalPartyId = 0;
                    PartyLeader = PlayerRef.None;
                    _members.Clear();
                    _leaderPartyMismatchTicks = 0;
                    SyncLocalPlayerNetworkParty();
                    PlayerStatusHud.Instance?.ShowToast(
                        GameLocalization.T("That party is no longer active.", "ปาร์ตี้นี้ถูกยุบไปแล้ว"),
                        new Color(1f, 0.65f, 0.35f), 2.4f);
                    PartyChanged?.Invoke();
                    break;
                }
                PlayerStatusHud.Instance?.ShowToast(
                    GameLocalization.Tf("{0} declined your party invite.", "{0} ปฏิเสธคำเชิญปาร์ตี้", senderName),
                    new Color(1f, 0.65f, 0.35f), 2.2f);
                // หากยังไม่มีสมาชิกคนอื่นอยู่ในปาร์ตี้เลย ให้ยุบปาร์ตี้ชั่วคราวทันทีเพื่อไม่ให้ค้างกล่องปาร์ตี้ 1 คนบนหน้าจอ
                if (_members.Count <= 1)
                {
                    LocalPartyId = 0;
                    PartyLeader = PlayerRef.None;
                    _members.Clear();
                    SyncLocalPlayerNetworkParty();
                    PartyChanged?.Invoke();
                }
                break;

            case PartySignalAction.SyncMember:
                if (partyId != LocalPartyId || senderRef == PlayerRef.None) return;
                if (!_members.Contains(senderRef) && _members.Count < MaxPartySize)
                {
                    _members.Add(senderRef);
                    PartyChanged?.Invoke();
                }
                break;

            case PartySignalAction.Leave:
                if (partyId != LocalPartyId || senderRef == PlayerRef.None) return;
                if (_members.Remove(senderRef))
                {
                    _readyYes.Remove(senderRef);
                    _readyNo.Remove(senderRef);
                    PlayerStatusHud.Instance?.ShowToast(
                        GameLocalization.Tf("{0} left the party.", "{0} ออกจากปาร์ตี้แล้ว", senderName),
                        new Color(0.95f, 0.75f, 0.35f), 2.2f);
                    if (_members.Count <= 1)
                    {
                        LocalPartyId = 0;
                        PartyLeader = PlayerRef.None;
                        _members.Clear();
                    }
                    else if (PartyLeader == senderRef)
                    {
                        PlayerRef nextLeader = _members[0];
                        for (int m = 1; m < _members.Count; m++)
                            if (_members[m].RawEncoded < nextLeader.RawEncoded) nextLeader = _members[m];
                        PartyLeader = nextLeader;
                    }
                    CheckReadyCheckCompletion();
                    SyncLocalPlayerNetworkParty();
                    PartyChanged?.Invoke();
                }
                break;

            case PartySignalAction.Kick:
                if (partyId != LocalPartyId || senderRef == PlayerRef.None) return;
                if (senderRef == localRef)
                {
                    LocalPartyId = 0;
                    PartyLeader = PlayerRef.None;
                    _optedOutOfAutoParty = true;
                    _members.Clear();
                    SyncLocalPlayerNetworkParty();
                    PlayerStatusHud.Instance?.ShowToast(
                        GameLocalization.T("You were removed from the party.", "คุณถูกเชิญออกจากปาร์ตี้"),
                        new Color(1f, 0.45f, 0.35f), 2.8f);
                    PartyChanged?.Invoke();
                }
                else if (_members.Remove(senderRef))
                {
                    _readyYes.Remove(senderRef);
                    _readyNo.Remove(senderRef);
                    if (_members.Count <= 1)
                    {
                        LocalPartyId = 0;
                        PartyLeader = PlayerRef.None;
                        _members.Clear();
                    }
                    CheckReadyCheckCompletion();
                    SyncLocalPlayerNetworkParty();
                    PartyChanged?.Invoke();
                }
                break;

            case PartySignalAction.PromoteLeader:
                if (partyId != LocalPartyId || senderRef == PlayerRef.None) return;
                if (_members.Contains(senderRef))
                {
                    PartyLeader = senderRef;
                    SyncLocalPlayerNetworkParty();
                    PlayerStatusHud.Instance?.ShowToast(
                        GameLocalization.Tf("{0} is now the Party Leader.", "{0} เป็นหัวหน้าปาร์ตี้คนใหม่แล้ว", senderName),
                        new Color(0.95f, 0.84f, 0.32f), 2.4f);
                    PartyChanged?.Invoke();
                }
                break;

            case PartySignalAction.ReadyCheckStart:
                if (partyId != LocalPartyId) return;
                _readyYes.Clear();
                _readyNo.Clear();
                if (senderRef != PlayerRef.None) _readyYes.Add(senderRef);
                HasLocalRespondedReadyCheck = false;
                ReadyCheckInitiatorName = string.IsNullOrWhiteSpace(senderName) ? "Leader" : senderName;
                _readyCheckExpiresAt = Time.unscaledTime + ReadyCheckDuration;
                GameAudioManager.Play(GameSfxCue.UiOpen);
                PartyChanged?.Invoke();
                break;

            case PartySignalAction.ReadyCheckYes:
                if (partyId != LocalPartyId || !IsReadyCheckActive || senderRef == PlayerRef.None) return;
                _readyYes.Add(senderRef);
                _readyNo.Remove(senderRef);
                CheckReadyCheckCompletion();
                PartyChanged?.Invoke();
                break;

            case PartySignalAction.ReadyCheckNo:
                if (partyId != LocalPartyId || !IsReadyCheckActive || senderRef == PlayerRef.None) return;
                _readyNo.Add(senderRef);
                _readyYes.Remove(senderRef);
                CheckReadyCheckCompletion();
                PartyChanged?.Invoke();
                break;
        }
    }

    /// <summary>สำหรับทดสอบใน Play Mode: จำลองสถานะคำเชิญหรือสมาชิกปาร์ตี้</summary>
    public void SimulateInviteForTest(int partyId, PlayerRef sender, string senderName)
    {
        HandleNetworkSignal(PartySignalAction.Invite, partyId, sender, senderName);
    }

    private void ClearPendingInvite()
    {
        PendingInvitePartyId = 0;
        PendingInviteSender = PlayerRef.None;
        PendingInviteSenderName = string.Empty;
        _pendingInviteExpiresAt = 0f;
    }

    private int _leaderPartyMismatchTicks;

    private bool _optedOutOfAutoParty;

    private void TryAutoFormRoomParty()
    {
        if (_optedOutOfAutoParty || LocalPartyId != 0 || HasPendingInvite) return;
        var local = PlayerCombat.Local;
        if (local == null || !local.IsSpawned || local.Runner == null || !local.Runner.IsRunning) return;
        if (PlayerCombat.All.Count < 2) return;

        PlayerRef localRef = GetPlayerRef(local);
        if (localRef == PlayerRef.None) return;

        // 1) หากเพื่อนในห้องตั้งปาร์ตี้ห้องไว้แล้ว (มี NetworkPartyId != 0 และยังไม่เต็ม) ให้เข้าร่วมอัตโนมัติ
        int existingPartyId = 0;
        for (int i = 0; i < PlayerCombat.All.Count; i++)
        {
            var pc = PlayerCombat.All[i];
            if (pc == null || pc == local || !pc.IsSpawned || pc.NetworkPartyId == 0) continue;
            existingPartyId = pc.NetworkPartyId;
            break;
        }

        int roomPartyId = existingPartyId != 0
            ? existingPartyId
            : ComputeDeterministicRoomPartyId(local.Runner.SessionInfo.IsValid ? local.Runner.SessionInfo.Name : "CoopRoom");

        LocalPartyId = roomPartyId;
        _members.Clear();
        PlayerRef lowestRef = localRef;
        for (int i = 0; i < PlayerCombat.All.Count && _members.Count < MaxPartySize; i++)
        {
            var pc = PlayerCombat.All[i];
            if (pc == null || !pc.IsSpawned) continue;
            // หากห้องมีปาร์ตี้เดิมอยู่แล้ว ให้ดึงเฉพาะคนที่อยู่ในปาร์ตี้นั้นจริง (ไม่ดึงคนที่กดออก NetworkPartyId == 0 มาสร้าง Ghost Party)
            if (existingPartyId != 0 && pc != local && pc.NetworkPartyId != existingPartyId) continue;
            PlayerRef r = GetPlayerRef(pc);
            if (r == PlayerRef.None || _members.Contains(r)) continue;
            _members.Add(r);
            if (r.RawEncoded < lowestRef.RawEncoded) lowestRef = r;
        }

        if (_members.Count < 2)
        {
            LocalPartyId = 0;
            _members.Clear();
            return;
        }

        PlayerRef master = local.Runner.GetMasterClient();
        PartyLeader = (master != PlayerRef.None && _members.Contains(master)) ? master : lowestRef;
        SyncLocalPlayerNetworkParty();
        PartyChanged?.Invoke();
    }

    private void PruneDisconnectedMembers()
    {
        // ปิดการดึงเข้าปาร์ตี้อัตโนมัติตอนเข้าห้อง — ผู้เล่นต้องชวน/กดยอมรับผ่านหน้าปาร์ตี้ [P] เท่านั้น
        if (LocalPartyId == 0)
            return;
        if (_members.Count == 0) return;
        bool changed = false;
        for (int i = _members.Count - 1; i >= 0; i--)
        {
            if (FindCombatByRef(_members[i]) == null)
            {
                PlayerRef dropped = _members[i];
                _members.RemoveAt(i);
                _readyYes.Remove(dropped);
                _readyNo.Remove(dropped);
                changed = true;
            }
        }
        if (changed)
        {
            CheckReadyCheckCompletion();
            if (_members.Count <= 1)
            {
                LocalPartyId = 0;
                PartyLeader = PlayerRef.None;
                _members.Clear();
            }
            else if (!_members.Contains(PartyLeader))
            {
                // โอนตำแหน่งหัวหน้าปาร์ตี้ให้สมาชิกที่มี RawEncoded ต่ำสุดแบบ Deterministic เพื่อให้ทุกเครื่องเห็นหัวหน้าคนเดียวกันทันที
                PlayerRef nextLeader = _members[0];
                for (int i = 1; i < _members.Count; i++)
                {
                    if (_members[i].RawEncoded < nextLeader.RawEncoded)
                        nextLeader = _members[i];
                }
                PartyLeader = nextLeader;
                var newLeaderCombat = FindCombatByRef(nextLeader);
                string newLeaderName = newLeaderCombat != null ? GetDisplayName(newLeaderCombat) : $"Player {nextLeader.PlayerId}";
                PlayerStatusHud.Instance?.ShowToast(
                    GameLocalization.Tf("Party Leader transferred to {0}.", "โอนตำแหน่งหัวหน้าปาร์ตี้ให้ {0} แล้ว", newLeaderName),
                    new Color(0.95f, 0.82f, 0.32f), 2.5f);
            }
            SyncLocalPlayerNetworkParty();
            PartyChanged?.Invoke();
        }

        // กัน Phantom Party: หากเราไม่ใช่หัวหน้า และหัวหน้าที่ยังออนไลน์อยู่ไม่ได้อยู่ใน LocalPartyId เดียวกันต่อเนื่อง >= 4.5 วิ (3 รอบ) ให้หลุดอัตโนมัติ
        if (LocalPartyId != 0 && !IsLocalLeader && PartyLeader != PlayerRef.None)
        {
            var leaderCombat = FindCombatByRef(PartyLeader);
            if (leaderCombat != null && leaderCombat.IsSpawned && leaderCombat.NetworkPartyId != LocalPartyId)
            {
                _leaderPartyMismatchTicks++;
                if (_leaderPartyMismatchTicks >= 3)
                {
                    LocalPartyId = 0;
                    PartyLeader = PlayerRef.None;
                    _members.Clear();
                    _leaderPartyMismatchTicks = 0;
                    SyncLocalPlayerNetworkParty();
                    PlayerStatusHud.Instance?.ShowToast(
                        GameLocalization.T("Left inactive party.", "ออกจากปาร์ตี้ที่ถูกยุบไปแล้ว"),
                        new Color(0.95f, 0.78f, 0.35f), 2.2f);
                    PartyChanged?.Invoke();
                    return;
                }
            }
            else
            {
                _leaderPartyMismatchTicks = 0;
            }
        }
        else
        {
            _leaderPartyMismatchTicks = 0;
        }

        // ฟื้นฟูรายชื่อสมาชิกอัตโนมัติจาก [Networked] NetworkPartyId เมื่อเพื่อน Late-Join หรือ Reconnect กลับเข้าห้อง
        if (LocalPartyId != 0 && _members.Count < MaxPartySize)
        {
            bool recovered = false;
            for (int i = 0; i < PlayerCombat.All.Count; i++)
            {
                var pc = PlayerCombat.All[i];
                if (pc == null || !pc.IsSpawned) continue;
                if (pc.NetworkPartyId != LocalPartyId) continue;
                PlayerRef pRef = GetPlayerRef(pc);
                if (pRef == PlayerRef.None || _members.Contains(pRef)) continue;
                _members.Add(pRef);
                recovered = true;
                if (_members.Count >= MaxPartySize) break;
            }
            if (recovered) PartyChanged?.Invoke();
        }
    }

    /// <summary>แฮชชื่อห้องแบบ Deterministic (FNV-1a 32-bit) ให้ทุกเครื่องคำนวณ roomPartyId ตรงกัน 100% แทน string.GetHashCode()</summary>
    private static int ComputeDeterministicRoomPartyId(string roomName)
    {
        if (string.IsNullOrEmpty(roomName)) roomName = "CoopRoom";
        unchecked
        {
            uint hash = 2166136261u;
            for (int i = 0; i < roomName.Length; i++)
            {
                hash ^= roomName[i];
                hash *= 16777619u;
            }
            return (int)(hash % 899999u) + 100000;
        }
    }
}
