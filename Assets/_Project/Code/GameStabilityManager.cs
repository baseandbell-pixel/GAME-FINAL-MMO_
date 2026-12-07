using System;
using System.Threading.Tasks;
using Fusion;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// ผู้ดูแลความเสถียรภาพระดับระบบของเกม (DontDestroyOnLoad, Auto-Bootstrap):
///   1. Fall-Out-Of-World &amp; World-Bounds Watchdog (ตรวจทุก 0.5 วินาที Zero-GC): วาร์ปกลับ Safe Zone อัตโนมัติหากตกใต้พื้นหรือหลุดขอบแผนที่
///   2. Safe Unstuck Command: วาร์ปกลับ Safe Zone ได้จากเมนู [Esc] (ติด Cooldown 60 วิ และล็อกตอนติด Combat เพื่อกันโกงหนีบอส)
///   3. Scene Transition Cleaner: ล้าง GameplayInput, ปิดหน้าต่างค้าง และกำจัด null ใน Static Lists ทุกครั้งที่สลับฉาก Lobby &lt;-&gt; Game
///   4. Disconnect Recovery Bridge: รับสัญญาณหลุดจาก LobbyNetwork, บังคับ Save ทันที และเปิดหน้าต่างแจ้งเตือนพร้อมปุ่มกลับ Lobby
/// </summary>
public sealed class GameStabilityManager : MonoBehaviour
{
    public static GameStabilityManager Instance { get; private set; }

    public const float FallOutMinY = -25f;
    public const float WorldBoundsMaxRadius = 2200f;
    public const float OutOfBoundsGraceSeconds = 1.0f;
    public const float UnstuckCooldownSeconds = 60f;
    private const float WatchdogIntervalSeconds = 0.5f;

    private float _nextWatchdogTime;
    private float _outOfBoundsTimer;
    private float _unstuckReadyRealtime;
    private bool _returningToLobby;

    public float UnstuckCooldownRemaining => Mathf.Max(0f, _unstuckReadyRealtime - Time.realtimeSinceStartup);
    public bool IsReturningToLobby => _returningToLobby;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        Instance = null;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Bootstrap()
    {
        EnsureExists();
    }

    public static GameStabilityManager EnsureExists()
    {
        if (Instance != null) return Instance;
        var existing = FindAnyObjectByType<GameStabilityManager>();
        if (existing != null)
        {
            Instance = existing;
            return existing;
        }

        var go = new GameObject("[GameStabilityManager]");
        DontDestroyOnLoad(go);
        Instance = go.AddComponent<GameStabilityManager>();
        return Instance;
    }

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;
        DontDestroyOnLoad(gameObject);

        SceneManager.sceneLoaded += OnSceneLoaded;
        LobbyNetwork.UnexpectedGameDisconnect += OnUnexpectedGameDisconnect;
        GameSystemMenuUI.EnsureExists();
    }

    private void OnDestroy()
    {
        SceneManager.sceneLoaded -= OnSceneLoaded;
        LobbyNetwork.UnexpectedGameDisconnect -= OnUnexpectedGameDisconnect;
        if (Instance == this) Instance = null;
    }

    private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        if (mode != LoadSceneMode.Single) return;

        _returningToLobby = false;
        _outOfBoundsTimer = 0f;

        // ป้องกัน Softlock: ปิด UI ค้าง ล้าง Blocker และกำจัด null ที่อาจหลงเหลือใน Static Lists ตอนเปลี่ยนฉาก
        ShopPanelUI.CloseIfOpen();
        BlacksmithPanelUI.CloseIfOpen();
        GameSystemMenuUI.Instance?.ResetForNewScene();
        GameplayInput.ClearAllBlockers($"StabilitySceneLoad:{scene.name}");
        FishingController.ResetRoomStateOnSceneLoad();
        AnglerNpcInteractable.ResetOutpostPlacementStatic();
        if (!string.IsNullOrEmpty(scene.name) && scene.name.StartsWith("Lobby", StringComparison.OrdinalIgnoreCase))
            FishingInventoryState.ResetToDefaults(notify: false);
        PruneStaticRegistries();
    }

    private static void PruneStaticRegistries()
    {
        PruneNulls(TownNpcInteractable.All);
        PruneNulls(QuestNPC.All);
        PruneNulls(LootChest.All);
        PruneNulls(PlayerCombat.All);
        PruneNulls(EnemyNPC.All);
    }

    private static void PruneNulls<T>(System.Collections.Generic.List<T> list) where T : UnityEngine.Object
    {
        if (list == null) return;
        for (int i = list.Count - 1; i >= 0; i--)
        {
            if (list[i] == null) list.RemoveAt(i);
        }
    }

    private void Update()
    {
        if (Time.unscaledTime < _nextWatchdogTime) return;
        _nextWatchdogTime = Time.unscaledTime + WatchdogIntervalSeconds;

        RunWorldBoundsWatchdog();
    }

    private void RunWorldBoundsWatchdog()
    {
        var player = PlayerCombat.Local;
        if (player == null || !player.IsSpawned || player.IsDead)
        {
            _outOfBoundsTimer = 0f;
            return;
        }

        Vector3 pos = player.transform.position;
        float horizSqr = pos.x * pos.x + pos.z * pos.z;
        bool fellThrough = pos.y < FallOutMinY;
        bool outsideWorld = horizSqr > WorldBoundsMaxRadius * WorldBoundsMaxRadius;

        if (fellThrough || outsideWorld)
        {
            _outOfBoundsTimer += WatchdogIntervalSeconds;
            if (_outOfBoundsTimer >= OutOfBoundsGraceSeconds)
            {
                _outOfBoundsTimer = 0f;
                WarpPlayerToSafeZone(player, fellThrough ? "Fell out of world — returned safely to Town!" : "Outside map bounds — returned safely to Town!");
            }
        }
        else
        {
            _outOfBoundsTimer = 0f;
        }
    }

    /// <summary>
    /// ฟังก์ชัน Unstuck จากเมนู [Esc]: วาร์ปกลับ Safe Zone (ห้ามใช้ขณะติด Combat เพื่อกันโกงหนีบอส และมี Cooldown 60 วินาที)
    /// </summary>
    public bool TryUnstuckToSafeZone(out string message)
    {
        var player = PlayerCombat.Local;
        if (player == null || !player.IsSpawned)
        {
            message = "Player is not ready.";
            return false;
        }
        if (player.IsDead)
        {
            message = "Cannot Unstuck while dead — wait for revive or respawn.";
            return false;
        }
        if (player.IsInCombat)
        {
            message = "Cannot Unstuck during combat! Leave combat for 6 seconds first.";
            GameAudioManager.Play(GameSfxCue.Warning);
            return false;
        }

        float rem = UnstuckCooldownRemaining;
        if (rem > 0.1f)
        {
            message = $"Unstuck is on cooldown ({Mathf.CeilToInt(rem)}s remaining).";
            GameAudioManager.Play(GameSfxCue.Warning);
            return false;
        }

        _unstuckReadyRealtime = Time.realtimeSinceStartup + UnstuckCooldownSeconds;
        WarpPlayerToSafeZone(player, "Unstuck: Warped safely back to Safe Zone!");
        message = "Warped safely to Safe Zone!";
        return true;
    }

    /// <summary>
    /// สำหรับการทดสอบอัตโนมัติ (รีเซ็ต Cooldown ของ Unstuck)
    /// </summary>
    public void ResetUnstuckCooldownForTesting()
    {
        _unstuckReadyRealtime = 0f;
    }

    public static void WarpPlayerToSafeZone(PlayerCombat player, string toastMessage)
    {
        if (player == null || !player.IsSpawned) return;

        Vector3 dest = SafeZone.Instance != null
            ? SafeZone.Instance.ReconnectSpawnPosition
            : new Vector3(0f, 6.2f, 34f);

        dest.y = SandboxWorldSpawner.SampleGroundY(dest, dest.y) + 0.15f;

        // ใช้ PlayerCombat.TeleportTo เพื่อรีเซ็ตความเร็วตก + ซิงก์ NetworkTransform / CharacterController ใน Photon Fusion 2 อย่างถูกต้อง
        player.TeleportTo(dest);

        GameAudioManager.Play(GameSfxCue.SafeZoneWarp);
        PlayerStatusHud.Instance?.ShowToast(toastMessage, UITheme.JadeAccent, 3.0f);
        Debug.Log($"[GameStabilityManager] Warped local player to Safe Zone {dest}: {toastMessage}");
    }

    private void OnUnexpectedGameDisconnect(string reason)
    {
        if (_returningToLobby) return;
        Debug.LogWarning($"[GameStabilityManager] Unexpected disconnect detected: {reason}");
        PlayerSaveManager.Instance?.SaveNow("UnexpectedDisconnect");
        ShopPanelUI.CloseIfOpen();
        BlacksmithPanelUI.CloseIfOpen();
        if (InventoryUI.Instance != null && InventoryUI.Instance.IsOpen)
            InventoryUI.Instance.SetOpen(false);
        if (MapManager.Instance != null && MapManager.Instance.IsWorldMapOpen)
            MapManager.Instance.SetWorldMapOpen(false);

        GameSystemMenuUI.EnsureExists().ShowDisconnectModal(reason);
    }

    public void TriggerSimulatedDisconnectForTesting(string reason)
    {
        OnUnexpectedGameDisconnect(reason);
    }

    public async Task<(bool ok, string statusMessage)> TryReconnectAfterDisconnectAsync(bool allowCreateFallbackRoom = false)
    {
        if (PlayerSaveManager.Instance != null)
            PlayerSaveManager.Instance.SaveNow("PreReconnect");

        if (LobbyNetwork.Instance != null)
            return await LobbyNetwork.Instance.TryReconnectInGameAsync(SceneManager.GetActiveScene().name, allowCreateFallbackRoom);

        if (Application.internetReachability == NetworkReachability.NotReachable)
        {
            return (false, GameLocalization.T(
                "No internet connection detected yet. Please check your connection and try again.",
                "ยังไม่พบสัญญาณอินเทอร์เน็ต กรุณาตรวจสอบการเชื่อมต่อแล้วกดลองใหม่"));
        }

        var runners = FindObjectsByType<NetworkRunner>();
        for (int i = 0; i < runners.Length; i++)
        {
            if (runners[i] != null && runners[i].IsRunning)
                await runners[i].Shutdown();
        }

        if (GameSystemMenuUI.Instance != null)
            GameSystemMenuUI.Instance.HideDisconnectModal();
        GameplayInput.ClearAllBlockers("ReconnectFallback");
        string activeScene = SceneManager.GetActiveScene().name;
        if (string.IsNullOrEmpty(activeScene) || activeScene.StartsWith("Lobby", StringComparison.OrdinalIgnoreCase))
            activeScene = "MMORPG_WorldMap";
        GrimoireLoadingScreenUI.Show(
            GameLocalization.T("RECONNECTING TO REALM", "กำลังเชื่อมต่อกลับเข้าสู่เกม"),
            GameLocalization.T("Reloading world...", "กำลังโหลดโลกเกม..."));
        SceneManager.LoadScene(activeScene, LoadSceneMode.Single);
        return (true, GameLocalization.T("Reconnected!", "เชื่อมต่อสำเร็จ!"));
    }

    public void SaveAndReturnToLobby()
    {
        if (_returningToLobby) return;
        _ = SaveAndReturnToLobbyAsync();
    }

    private async Task SaveAndReturnToLobbyAsync()
    {
        _returningToLobby = true;
        try
        {
            if (PlayerSaveManager.Instance != null)
            {
                PlayerSaveManager.Instance.SaveNow("ReturnToLobby");
                await PlayerSaveManager.Instance.FlushPendingCloudSaveAsync(1200);
            }
            await Task.Delay(80);

            if (LobbyNetwork.Instance != null)
            {
                await LobbyNetwork.Instance.LeaveGameAndReturnToLobbyAsync("Lobby");
                return;
            }

            // กรณีเปิดฉาก Dev_Kulpat โดยตรง (ไม่ได้เข้าผ่าน LobbyNetwork) ให้ปิด Runner ที่ค้างและโหลดหน้า Lobby อย่างสะอาด
            var runners = FindObjectsByType<NetworkRunner>();
            for (int i = 0; i < runners.Length; i++)
            {
                if (runners[i] != null && runners[i].IsRunning)
                {
                    await runners[i].Shutdown();
                }
            }

            GameplayInput.ClearAllBlockers("ReturnToLobbyFallback");
            SceneManager.LoadScene("Lobby", LoadSceneMode.Single);
        }
        catch (Exception ex)
        {
            Debug.LogError($"[GameStabilityManager] Return to Lobby failed: {ex.Message}");
            _returningToLobby = false;
        }
    }

    private bool _quittingGame;

    public async void SaveAndQuitGame()
    {
        if (_quittingGame) return;
        _quittingGame = true;

        try
        {
            if (PlayerSaveManager.Instance != null)
            {
                PlayerSaveManager.Instance.SaveNow("QuitGame");
                await PlayerSaveManager.Instance.FlushPendingCloudSaveAsync(800);
            }
        }
        catch (Exception ex)
        {
            Debug.LogWarning($"[GameStabilityManager] Cloud flush before quit skipped: {ex.Message}");
        }

        Debug.Log("[GameStabilityManager] Progress saved — quitting game.");
#if UNITY_EDITOR
        UnityEditor.EditorApplication.isPlaying = false;
#else
        Application.Quit();
#endif
    }
}
