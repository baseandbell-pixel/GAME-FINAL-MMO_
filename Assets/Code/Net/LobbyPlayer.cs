using System;
using System.Collections.Generic;
using Fusion;
using UnityEngine;

public class LobbyPlayer : NetworkBehaviour
{
    public static readonly List<LobbyPlayer> All = new List<LobbyPlayer>();
    public static LobbyPlayer Local { get; private set; }

    public static event Action<string, string> OnLobbyChatReceived;
    public static event Action<string> OnLocalKicked;

    [Networked] public NetworkString<_16> Nick { get; set; }
    [Networked] public int AvatarIndex { get; set; }
    [Networked] public NetworkBool IsReady { get; set; }
    [Networked] public int HeroCharacterId { get; set; }
    [Networked] public NetworkBool HasCharacterCreated { get; set; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        All.Clear();
        Local = null;
        OnLobbyChatReceived = null;
        OnLocalKicked = null;
    }

    public override void Spawned()
    {
        if (!All.Contains(this))
            All.Add(this);

        if (Object.HasStateAuthority)
        {
            Local = this;

            var api = GoogleAPI.instance;
            string initialNick = api != null && !string.IsNullOrWhiteSpace(api.username) ? api.username : "Adventurer";
            int initialAvatar = api != null ? api.avatarId : 0;

            ApplyProfile(initialNick, initialAvatar);
            SyncActiveHeroFromProfileManager();
            IsReady = false;

            Runner.SetPlayerObject(Runner.LocalPlayer, Object);
        }
    }

    public override void Despawned(NetworkRunner runner, bool hasState)
    {
        All.Remove(this);
        if (Local == this) Local = null;
    }

    public void ApplyProfile(string nick, int avatarIndex)
    {
        if (Object == null || !Object.IsValid || !Object.HasStateAuthority) return;
        Nick = GoogleAPI.ClampName(nick);
        AvatarIndex = Mathf.Clamp(avatarIndex, 0, LobbyNetwork.AvatarCount - 1);
    }

    public void SetHeroCharacter(CharacterIdentityId heroId)
    {
        if (Object == null || !Object.IsValid || !Object.HasStateAuthority) return;
        HasCharacterCreated = true;
        HeroCharacterId = heroId == CharacterIdentityId.Elara ? 1 : 0;
    }

    public void SyncActiveHeroFromProfileManager()
    {
        if (Object == null || !Object.IsValid || !Object.HasStateAuthority) return;
        if (!CharacterProfileManager.HasAnyCreatedProfile())
        {
            HasCharacterCreated = false;
            HeroCharacterId = -1;
            IsReady = false;
            return;
        }
        int slot = CharacterProfileManager.EnsureActiveOrDefaultProfileSlot();
        CharacterProfileManager.SetPendingLobbyProfileSlot(slot);
        var summary = CharacterProfileManager.GetSlotSummary(slot);
        HasCharacterCreated = summary.IsCreated;
        HeroCharacterId = summary.IsCreated
            ? (summary.CharacterId == CharacterIdentityId.Elara ? 1 : 0)
            : -1;
    }

    public void ToggleReady()
    {
        if (Object == null || !Object.IsValid || !Object.HasStateAuthority) return;
        if (!HasCharacterCreated)
        {
            IsReady = false;
            return;
        }
        IsReady = !IsReady;
    }

    private float _nextLobbyChatAllowedAt;

    public void SendLobbyChat(string message)
    {
        if (Object == null || !Object.IsValid || !Object.HasStateAuthority || string.IsNullOrWhiteSpace(message)) return;
        if (Time.unscaledTime < _nextLobbyChatAllowedAt) return;
        _nextLobbyChatAllowedAt = Time.unscaledTime + 0.75f;
        string clean = message.Trim().Replace("<", "[").Replace(">", "]");
        if (clean.Length > 64) clean = clean.Substring(0, 64);
        string sender = (!string.IsNullOrWhiteSpace(Nick.Value) ? Nick.Value : "Adventurer").Replace("<", "").Replace(">", "");
        if (sender.Length > 32) sender = sender.Substring(0, 32);
        RPC_BroadcastLobbyChat(sender, clean);
    }

    public void RequestKickFromHost(LobbyPlayer target)
    {
        if (Object == null || !Object.IsValid) return;
        if (target == null || target == this || target.Object == null || !target.Object.IsValid) return;
        var net = LobbyNetwork.Instance;
        if (net == null || !net.IsFirstPlayer) return;
        string hostName = !string.IsNullOrWhiteSpace(Nick.Value) ? Nick.Value : "Host";
        if (hostName.Length > 32) hostName = hostName.Substring(0, 32);
        target.RPC_ReceiveKick(hostName);
    }

    [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
    private void RPC_BroadcastLobbyChat(NetworkString<_32> sender, NetworkString<_64> message)
    {
        OnLobbyChatReceived?.Invoke(sender.ToString(), message.ToString());
    }

    [Rpc(RpcSources.All, RpcTargets.StateAuthority)]
    private void RPC_ReceiveKick(NetworkString<_32> hostName, RpcInfo info = default)
    {
        var net = LobbyNetwork.Instance;
        if (net == null) return;
        if (net.MasterClient.IsRealPlayer && info.Source.IsRealPlayer && info.Source != net.MasterClient)
            return;

        OnLocalKicked?.Invoke(hostName.ToString());
        net.LeaveLobby();
    }
}
