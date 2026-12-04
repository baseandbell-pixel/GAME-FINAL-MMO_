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
    [Networked] public ulong PackedGear { get; set; }
    [Networked] public uint PackedFace { get; set; }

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
        if (!Object.HasStateAuthority) return;
        Nick = GoogleAPI.ClampName(nick);
        AvatarIndex = Mathf.Clamp(avatarIndex, 0, LobbyNetwork.AvatarCount - 1);
    }

    public void SetHeroCharacter(CharacterIdentityId heroId)
    {
        if (!Object.HasStateAuthority) return;
        HeroCharacterId = heroId == CharacterIdentityId.Elara ? 1 : 0;
    }

    public void SyncActiveHeroFromProfileManager()
    {
        if (!Object.HasStateAuthority) return;
        var manifest = CharacterProfileManager.LoadOrCreateManifest();
        int slot = CharacterProfileManager.PendingLobbyProfileSlot >= 0
            ? CharacterProfileManager.PendingLobbyProfileSlot
            : manifest.lastSelectedSlot;
        if (slot < 0 || slot >= CharacterProfileManager.MaxProfileSlots || !manifest.slots[slot].isCreated)
        {
            slot = 0;
            for (int i = 0; i < CharacterProfileManager.MaxProfileSlots; i++)
            {
                if (manifest.slots[i].isCreated) { slot = i; break; }
            }
        }
        var summary = CharacterProfileManager.GetSlotSummary(slot);
        if (summary.IsCreated)
            CharacterProfileManager.SetPendingLobbyProfileSlot(slot);
        bool isMage = summary.IsCreated && summary.CharacterId == CharacterIdentityId.Elara;
        HeroCharacterId = isMage ? 1 : 0;

        PackedGear = ModularArmorVisualController.ComputePackedGearFromProfileSlot(slot, isMage);
        PackedFace = CharacterProfileManager.GetProfileFace(slot, isMage);
    }

    public void ToggleReady()
    {
        if (!Object.HasStateAuthority) return;
        IsReady = !IsReady;
    }

    public void SendLobbyChat(string message)
    {
        if (!Object.HasStateAuthority || string.IsNullOrWhiteSpace(message)) return;
        string clean = message.Trim();
        if (clean.Length > 120) clean = clean.Substring(0, 120);
        string sender = !string.IsNullOrWhiteSpace(Nick.Value) ? Nick.Value : "Adventurer";
        RPC_BroadcastLobbyChat(sender, clean);
    }

    public void RequestKickFromHost(LobbyPlayer target)
    {
        if (target == null || target == this || target.Object == null || !target.Object.IsValid) return;
        var net = LobbyNetwork.Instance;
        if (net == null || !net.IsFirstPlayer) return;
        string hostName = !string.IsNullOrWhiteSpace(Nick.Value) ? Nick.Value : "Host";
        target.RPC_ReceiveKick(hostName);
    }

    [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
    private void RPC_BroadcastLobbyChat(string sender, string message)
    {
        OnLobbyChatReceived?.Invoke(sender, message);
    }

    [Rpc(RpcSources.All, RpcTargets.StateAuthority)]
    private void RPC_ReceiveKick(string hostName, RpcInfo info = default)
    {
        var net = LobbyNetwork.Instance;
        if (net == null) return;
        if (net.MasterClient.IsRealPlayer && info.Source.IsRealPlayer && info.Source != net.MasterClient)
            return;

        OnLocalKicked?.Invoke(hostName);
        net.LeaveLobby();
    }
}
