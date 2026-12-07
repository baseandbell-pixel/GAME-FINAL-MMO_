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
        // ระบบ Trade ถูกปิดใช้งานตามคำขอ
    }

    [Rpc(RpcSources.All, RpcTargets.StateAuthority)]
    public void RPC_TradeResponse(int sessionId, PlayerRef responderRef, NetworkString<_32> responderName, NetworkBool accepted, RpcInfo info = default)
    {
    }

    [Rpc(RpcSources.All, RpcTargets.StateAuthority)]
    public void RPC_TradeSetSlot(int sessionId, PlayerRef senderRef, int offerVersion, byte slotIndex, NetworkString<_32> itemId, int qty, int enh, RpcInfo info = default)
    {
    }

    [Rpc(RpcSources.All, RpcTargets.StateAuthority)]
    public void RPC_TradeSetGold(int sessionId, PlayerRef senderRef, int offerVersion, int offerGold, RpcInfo info = default)
    {
    }

    [Rpc(RpcSources.All, RpcTargets.StateAuthority)]
    public void RPC_TradeSetLock(int sessionId, PlayerRef senderRef, int offerVersion, NetworkBool isLocked, RpcInfo info = default)
    {
    }

    [Rpc(RpcSources.All, RpcTargets.StateAuthority)]
    public void RPC_TradeCommitAck(int sessionId, PlayerRef senderRef, int offerVersion, NetworkBool validatedOk, RpcInfo info = default)
    {
    }

    [Rpc(RpcSources.All, RpcTargets.StateAuthority)]
    public void RPC_TradeCancel(int sessionId, PlayerRef senderRef, NetworkString<_64> reason, RpcInfo info = default)
    {
    }
}
