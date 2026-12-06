using Fusion;
using UnityEngine;

/// <summary>
/// ส่วนขยายของ PlayerCombat สำหรับระบบเทรดของและทองระหว่างผู้เล่น (ต่อยอด 2 + Critical Patch):
/// - แยก RPC ส่งทีละช่อง (RPC_TradeSetSlot ~160 bytes) + ส่งทอง (RPC_TradeSetGold ~20 bytes) ไม่เกินลิมิต 512 bytes ของ Fusion 2
/// - รองรับ offerVersion + 2-Phase Commit-Ack (RPC_TradeCommitAck) ป้องกัน Dupe / ของหาย / Bait-and-Switch
/// - ตรวจสอบ info.Source ฝั่ง StateAuthority ทุกครั้ง
/// </summary>
public partial class PlayerCombat
{
    [Rpc(RpcSources.All, RpcTargets.StateAuthority)]
    public void RPC_TradeRequest(int sessionId, PlayerRef senderRef, NetworkString<_32> senderName, RpcInfo info = default)
    {
        if (info.Source != PlayerRef.None && info.Source != senderRef) return;
        if (!IsLocallyControlled) return;
        PlayerTradeUI.Instance?.OnReceiveTradeRequest(sessionId, senderRef, senderName.ToString());
    }

    [Rpc(RpcSources.All, RpcTargets.StateAuthority)]
    public void RPC_TradeResponse(int sessionId, PlayerRef responderRef, NetworkString<_32> responderName, NetworkBool accepted, RpcInfo info = default)
    {
        if (info.Source != PlayerRef.None && info.Source != responderRef) return;
        if (!IsLocallyControlled) return;
        PlayerTradeUI.Instance?.OnReceiveTradeResponse(sessionId, responderRef, responderName.ToString(), accepted);
    }

    [Rpc(RpcSources.All, RpcTargets.StateAuthority)]
    public void RPC_TradeSetSlot(int sessionId, PlayerRef senderRef, int offerVersion, byte slotIndex, NetworkString<_32> itemId, int qty, int enh, RpcInfo info = default)
    {
        if (info.Source != PlayerRef.None && info.Source != senderRef) return;
        if (!IsLocallyControlled) return;
        PlayerTradeUI.Instance?.OnReceivePartnerSlot(sessionId, senderRef, offerVersion, slotIndex, itemId.ToString(), qty, enh);
    }

    [Rpc(RpcSources.All, RpcTargets.StateAuthority)]
    public void RPC_TradeSetGold(int sessionId, PlayerRef senderRef, int offerVersion, int offerGold, RpcInfo info = default)
    {
        if (info.Source != PlayerRef.None && info.Source != senderRef) return;
        if (!IsLocallyControlled) return;
        PlayerTradeUI.Instance?.OnReceivePartnerGold(sessionId, senderRef, offerVersion, Mathf.Max(0, offerGold));
    }

    [Rpc(RpcSources.All, RpcTargets.StateAuthority)]
    public void RPC_TradeSetLock(int sessionId, PlayerRef senderRef, int offerVersion, NetworkBool isLocked, RpcInfo info = default)
    {
        if (info.Source != PlayerRef.None && info.Source != senderRef) return;
        if (!IsLocallyControlled) return;
        PlayerTradeUI.Instance?.OnReceivePartnerLock(sessionId, senderRef, offerVersion, isLocked);
    }

    [Rpc(RpcSources.All, RpcTargets.StateAuthority)]
    public void RPC_TradeCommitAck(int sessionId, PlayerRef senderRef, int offerVersion, NetworkBool validatedOk, RpcInfo info = default)
    {
        if (info.Source != PlayerRef.None && info.Source != senderRef) return;
        if (!IsLocallyControlled) return;
        PlayerTradeUI.Instance?.OnReceivePartnerCommitAck(sessionId, senderRef, offerVersion, validatedOk);
    }

    [Rpc(RpcSources.All, RpcTargets.StateAuthority)]
    public void RPC_TradeCancel(int sessionId, PlayerRef senderRef, NetworkString<_32> reason, RpcInfo info = default)
    {
        if (info.Source != PlayerRef.None && info.Source != senderRef) return;
        if (!IsLocallyControlled) return;
        PlayerTradeUI.Instance?.OnReceiveTradeCancel(sessionId, senderRef, reason.ToString());
    }
}
