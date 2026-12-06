using Fusion;
using UnityEngine;

/// <summary>
/// ส่วนขยายของ PlayerCombat สำหรับ [ต่อยอด 2: Co-op World State & 3D World Ping]:
/// - ซิงก์คูลดาวน์บอสและระดับความยาก (Normal/Heroic/Mythic+) ของทุก MonsterSpawnZone + SandboxWorldSpawner
/// - รองรับ Late-Join Sync เมื่อเพื่อนเพิ่งเข้าห้อง
/// - ส่งสัญญาณ 3D World Ping พร้อมพิกัดและประเภทปิงให้ทุกคนในห้อง
/// </summary>
public partial class PlayerCombat
{
    public const int SandboxBossZoneSignature = -100;

    private float _nextWorldSyncRpcAllowedAt;
    private float _nextPingRpcAllowedAt;

    /// <summary>Client ขอรับ Snapshot สถานะบอสและคูลดาวน์ล่าสุดจากหัวห้อง (คืนค่า true เมื่อส่งคำขอสำเร็จ)</summary>
    public bool RequestWorldStateSnapshotFromMaster()
    {
        if (!IsSpawned || Runner == null || !Runner.IsRunning) return false;
        PlayerRef master = Runner.GetMasterClient();
        if (master == PlayerRef.None || master == Runner.LocalPlayer) return false;

        for (int i = 0; i < All.Count; i++)
        {
            var p = All[i];
            if (p != null && p.IsSpawned && p.Object != null && p.Object.InputAuthority == master)
            {
                p.RPC_RequestWorldStateSync();
                return true;
            }
        }
        return false;
    }

    [Rpc(RpcSources.All, RpcTargets.StateAuthority)]
    public void RPC_RequestWorldStateSync(RpcInfo info = default)
    {
        if (Time.unscaledTime < _nextWorldSyncRpcAllowedAt) return;
        _nextWorldSyncRpcAllowedAt = Time.unscaledTime + 2.0f;
        BroadcastAllBossZoneStatesIfMaster();
    }

    /// <summary>หัวห้อง Broadcast คูลดาวน์บอสและระดับความยากของทุกโซนบอสไปยังเพื่อนทุกคน</summary>
    public void BroadcastAllBossZoneStatesIfMaster()
    {
        if (!IsSpawned || Object == null || !Object.HasStateAuthority || Runner == null || !Runner.IsRunning)
            return;
        bool isMaster = Runner.IsSharedModeMasterClient || Runner.GetMasterClient() == Runner.LocalPlayer;
        if (!isMaster) return;

        for (int i = 0; i < MonsterSpawnZone.All.Count; i++)
        {
            var z = MonsterSpawnZone.All[i];
            if (z == null || !z.IsBossZone || z.ZoneSignature == 0) continue;
            float remain = z.GetRespawnRemainingSeconds();
            byte tier = (byte)Mathf.Clamp(z.DifficultyTier, 0, 2);
            if (remain > 0.5f || tier > 0)
            {
                RPC_SyncBossZoneState(z.ZoneSignature, tier, remain);
            }
        }

        if (SandboxWorldSpawner.Instance != null && SandboxWorldSpawner.Instance.IsBossRespawning)
        {
            RPC_SyncBossZoneState(SandboxBossZoneSignature, 0, SandboxWorldSpawner.Instance.BossRespawnRemainingSeconds);
        }
    }

    [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
    public void RPC_SyncBossZoneState(int zoneSignature, byte difficultyTier, float respawnRemainingSeconds, RpcInfo info = default)
    {
        if (Runner != null && info.Source != PlayerRef.None && Runner.GetMasterClient() != PlayerRef.None && info.Source != Runner.GetMasterClient())
            return;

        if (zoneSignature == SandboxBossZoneSignature)
        {
            if (SandboxWorldSpawner.Instance != null && !Runner.IsSharedModeMasterClient)
                SandboxWorldSpawner.Instance.SetBossRespawnTimer(Mathf.Max(0f, respawnRemainingSeconds));
            return;
        }

        MonsterSpawnZone.ApplyNetworkedRespawnState(zoneSignature, difficultyTier, Mathf.Max(0f, respawnRemainingSeconds));
    }

    /// <summary>ส่ง 3D World Ping ไปยังเพื่อนทุกคนในห้อง Co-op (จำกัดอัตราฝั่งรับป้องกันสแปม)</summary>
    [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
    public void RPC_BroadcastWorldPing(Vector3 worldPos, byte pingKind, NetworkString<_32> senderName, RpcInfo info = default)
    {
        if (Time.unscaledTime < _nextPingRpcAllowedAt) return;
        _nextPingRpcAllowedAt = Time.unscaledTime + 1.0f;
        int senderId = Object != null ? Object.InputAuthority.PlayerId : 0;
        string nameStr = senderName.ToString();
        if (string.IsNullOrEmpty(nameStr))
            nameStr = PartyManager.GetDisplayName(this);
        CoopWorldPingSystem.Instance?.SpawnOrReplacePing(senderId, nameStr, worldPos, pingKind);
    }
}
