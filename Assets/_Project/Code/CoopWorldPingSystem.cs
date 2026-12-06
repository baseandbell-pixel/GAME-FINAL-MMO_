using UnityEngine;

/// <summary>
/// ตัวขับเคลื่อนการซิงก์สถานะคูลดาวน์บอสและระดับ Mythic+ ของห้อง Co-op (รองรับ Late-Join Sync)
/// หมายเหตุ: นำระบบเสาแสง 3D World Ping และป้ายสัญญาณออกแล้วตามความต้องการของผู้ใช้
/// </summary>
public class CoopWorldPingSystem : MonoBehaviour
{
    public static CoopWorldPingSystem Instance { get; private set; }

    private const float WorldStateSyncInterval = 5.0f;
    private float _nextWorldStateSyncAt;
    private bool _requestedInitialSync;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Bootstrap()
    {
        if (Instance != null) return;
        var go = new GameObject("CoopWorldStateSync");
        DontDestroyOnLoad(go);
        Instance = go.AddComponent<CoopWorldPingSystem>();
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
        TickCoopWorldStateSync();
    }

    /// <summary>
    /// ซิงก์สถานะคูลดาวน์บอสและระดับ Mythic+ ของทุกโซนจาก Master Client ไปยัง Client (รวมถึงคนที่เพิ่งเข้าห้องทีหลัง)
    /// </summary>
    private void TickCoopWorldStateSync()
    {
        var local = PlayerCombat.Local;
        if (local == null || !local.IsSpawned || local.Runner == null || !local.Runner.IsRunning)
        {
            _requestedInitialSync = false;
            return;
        }

        bool isMaster = local.Runner.IsSharedModeMasterClient || local.Runner.GetMasterClient() == local.Runner.LocalPlayer;
        if (!isMaster)
        {
            if (!_requestedInitialSync && Time.unscaledTime >= _nextWorldStateSyncAt)
            {
                _nextWorldStateSyncAt = Time.unscaledTime + 1.5f;
                if (local.RequestWorldStateSnapshotFromMaster())
                    _requestedInitialSync = true;
            }
            return;
        }

        if (Time.unscaledTime < _nextWorldStateSyncAt) return;
        _nextWorldStateSyncAt = Time.unscaledTime + WorldStateSyncInterval;
        local.BroadcastAllBossZoneStatesIfMaster();
    }
}
